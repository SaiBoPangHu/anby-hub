using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Features;

namespace PhoneBox.Agent;

/// <summary>Local control center. RequestGate checks the transport and Program
/// separates same-origin settings requests from authenticated phone reports.</summary>
internal sealed class AnbyApi(UsbLink usb, int? activeLanPort, bool lanProblem)
{
    internal const string ReportPath = "/api/anby/report";
    private static readonly string[] Pages = ["a35-home", "a35-game", "a35-control"];
    private sealed record Report(string Device, string Route, string? Model, string AppVersion,
        int? Battery, bool? Charging, string Page, string? Card, bool? Clock, AnbyTimer? Timer, string ConfigVersion, long Received);
    // In memory only. Never persist a phone's name, identifier or battery history here.
    private Report? _last;

    internal static void Map(WebApplication app, UsbLink usb, int? activeLanPort, bool lanProblem)
    {
        var api = new AnbyApi(usb, activeLanPort, lanProblem);
        app.MapPost(ReportPath, (HttpContext ctx) => api.Receive(ctx));
        app.MapGet("/api/anby/summary", (HttpContext ctx) =>
        {
            if (ctx.Request.Headers["X-Anby-Preview"] == "1")
            {
                AnbyDemand.Touch();
                ctx.RequestServices.GetRequiredService<SystemMonitor>().GpuPreview();
            }
            return api.Summary(ctx.RequestServices);
        });
        app.MapGet("/api/anby/config", (ConfigStore store) => ReadConfig(store));
        app.MapPost("/api/anby/config", (HttpRequest req, ConfigStore store, CancellationToken ct) =>
            api.SaveConfig(req, store, ct));
    }

    private static IResult Error(string message, int status = StatusCodes.Status400BadRequest) =>
        Results.Json(new { error = message }, statusCode: status);

    private IResult Receive(HttpContext ctx)
    {
        var req = ctx.Request;
        var id = req.Headers["X-PhoneBox-Device"].ToString().Trim();
        var app = PhoneRegistry.CleanAppVersion(req.Headers["X-PhoneBox-App"].ToString());
        if (!RequestGate.FromPhone(ctx) || !PhoneRegistry.IsValidId(id) || app is null)
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        var q = req.Query;
        var page = q["page"].ToString();
        var card = q.ContainsKey("card") ? q["card"].ToString() : null;
        var version = q["configVersion"].ToString();
        bool? clock = q["clock"].ToString() switch { "true" => true, "false" => false, _ => null };
        if (q.Any(p => p.Value.Count != 1 || (!AnbyTimer.IsField(p.Key)
                && p.Key is not ("battery" or "charging" or "page" or "card" or "configVersion" or "clock" or "ai" or "aiSince" or "alertView")))
            || (q.ContainsKey("clock") && clock is null)
            || card is not null && !IsCard(card)
            || !Pages.Contains(page, StringComparer.Ordinal)
            || !long.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) || ticks < 1)
            return Error("无效的页面或配置版本。");
        var received = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (!AnbyTimer.TryRead(q, clock, received, out var timer)) return Error("无效的时钟模式或计时状态。");
        if (!AiLink.TryRead(q, page, clock, out var ai, out var since, out var scene)) return Error("无效的工作台请求。");
        int? battery = null;
        bool? charging = null;
        if (q.ContainsKey("battery") || q.ContainsKey("charging"))
        {
            if (!int.TryParse(q["battery"].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var level)
                || level is < 0 or > 100 || !bool.TryParse(q["charging"].ToString(), out var plugged))
                return Error("无效的电池状态。");
            battery = level;
            charging = plugged;
        }
        var model = req.Headers["X-PhoneBox-Model"].ToString().Trim();
        if (model.Length > 40 || model.Any(c => c is < ' ' or > '~' or '<' or '>')) return Error("无效的设备型号。");
        var canRead = AiLink.Allowed(ctx, usb);
        if (canRead) AiLink.View(ai, scene);
        Volatile.Write(ref _last, new Report(id, ctx.Connection.LocalPort == usb.Port ? "USB" : "Wi-Fi",
            model.Length == 0 ? null : model, app, battery, charging, page, card, clock, timer, version, received));
        AnbyActivity.ViewChanged(id, page, canRead && ai != null ? "workbench" : clock == true ? null : card);
        ctx.RequestServices.GetRequiredService<SystemMonitor>().GpuView(id, page != "a35-control" && clock != true);
        ctx.RequestServices.GetRequiredService<AnbyFrameMonitor>().View(id, page == "a35-game" && clock != true);
        Hub.Report(ctx.Connection.LocalPort == usb.Port ? "USB" : "Wi-Fi", page, clock == true);
        if (clock == true || page != "a35-home" || card != "spectrum")
            ctx.RequestServices.GetRequiredService<AnbySpectrum>().Leave(ctx);
        return Results.Ok(AiLink.Response(canRead, ai, since, scene));
    }

    private IResult Summary(IServiceProvider services)
    {
        var (config, version) = services.GetRequiredService<ConfigStore>().GetLive();
        var revision = version.ToString(CultureInfo.InvariantCulture);
        var adb = services.GetRequiredService<AdbReverse>();
        var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var usbStatus = A35Profile.UsbStatus(adb, usb, adb.ResolveAdb());
        var via = A35Profile.LiveRoute(adb, out var liveDevice);
        var last = Volatile.Read(ref _last);
        // A fresh report bridges the five-second heartbeat boundary. Don't
        // reuse a stale acknowledgement, or mix one phone's data into another route.
        if (last is not null && (ts - last.Received is < 0 or >= 15000 || config.IsPhoneBlocked(last.Device)
            || (via is not null && (via != last.Route || liveDevice != last.Device))
            || (last.Timer is { } timer && !timer.IsLive(ts, via == last.Route && liveDevice == last.Device))
            || (last.Route == "USB" ? usbStatus != "connected" : !config.Lan.Enabled || activeLanPort is null)))
        {
            // A reconnect cannot revive a detached timer before its owner's
            // next report. Never discard a newer report that raced this read.
            if (last.Timer is not null) Interlocked.CompareExchange(ref _last, null, last);
            last = null;
        }
        via ??= last?.Route;
        var online = via is not null;
        var deck = services.GetRequiredService<ControlDeck>();
        var media = StateParts.Read("media", () => deck.EffectiveMedia(services.GetRequiredService<MediaMonitor>().Snapshot()));
        return Results.Json(new
        {
            ts, productName = AppPaths.ProductName, version = AppPaths.ProductVersion, kernelVersion = AppPaths.Version,
            revision, online, via, usbStatus, sleeping = AnbyDemand.Sleeping,
            anby = AnbyActivity.Snapshot(services.GetRequiredService<AnbySpectrum>().Active),
            phone = new
            {
                online, model = last?.Model, appVersion = last?.AppVersion, battery = last?.Battery,
                charging = last?.Charging, page = last?.Page, card = last?.Card, clock = last?.Clock, configVersion = last?.ConfigVersion,
                clockMode = last?.Timer?.ClockMode, timerState = last?.Timer?.TimerState,
                timerMs = last?.Timer?.TimerMs, timerTotal = last?.Timer?.TimerTotal, timerAt = last?.Timer?.TimerAt,
                lastSeen = last?.Received, synced = last?.ConfigVersion == revision
            },
            lan = new
            {
                configured = config.Lan.Enabled, active = activeLanPort.HasValue, port = config.Lan.Port,
                restartNeeded = !lanProblem && (config.Lan.Enabled ? activeLanPort != config.Lan.Port : activeLanPort.HasValue)
            },
            pc = services.GetRequiredService<SystemMonitor>().Read(),
            audio = StateParts.Read("audio", () => services.GetRequiredService<AudioControl>().Snapshot()),
            media,
            gameFrames = services.GetRequiredService<AnbyFrameMonitor>().Snapshot(frames: false)
        });
    }

    private const string GameRule = AnbyGames.Id;
    private const string DefaultGames = "ExampleGame";
    private static readonly string[] Actions = ["a35-snip", "a35-desktop", "a35-files", "a35-browser", "a35-codex"];
    private sealed record Panel(string Theme, int Art, bool Portrait, bool Enabled, string[] Shortcuts, string[] Bindings,
        string Card = "focus", int FocusMin = 25, string FocusTask = "专注时光", string Tone = "daily",
        string Nick = "", string Phrase = "", bool TapReply = true, bool AutoReply = true,
        int PcIdleMin = 15, int ClockBright = 55, bool SpectrumEnabled = false,
        string IssCity = "", double IssLat = 0, double IssLon = 0);
    private static readonly Panel DefaultPanel = new("jade", 100, true, true,
        ["麦克风静音", "截取屏幕", "显示桌面", "文件管理器", "浏览器", "Codex"], Actions);
    private sealed record Edit(string Revision, string Theme, int Art, bool Portrait, bool Enabled,
        string[] Shortcuts, string[] Bindings, string Config, bool Wifi, bool Night, string NightTime, string DayTime,
        int Bright, int Dim, int Shift, bool Auto, int Wait, int Count, int Delay, string App,
        string Card, int FocusMin, string FocusTask, string Tone, string Nick, string Phrase,
        bool TapReply, bool AutoReply, int PcIdleMin, int ClockBright,
        bool SpectrumEnabled, string IssCity, double IssLat, double IssLon,
        string WeatherCity, double WeatherLat, double WeatherLon,
        bool DeskUsbOpen, bool DeskUsbWake, bool DeskUsbExit, int DeskUsbExitSec, bool DeskAutoSleep, int DeskSleepSec)
    {
        public Panel AsPanel() => new(Theme, Art, Portrait, Enabled, Shortcuts, Bindings,
            Card, FocusMin, FocusTask, Tone, Nick, Phrase, TapReply, AutoReply, PcIdleMin, ClockBright,
            SpectrumEnabled, IssCity, IssLat, IssLon);
    }
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        MaxDepth = 4
    };

    private static WidgetConfig? Home(AgentConfig config) =>
        config.Pages.FirstOrDefault(p => p.Id == "a35-home")?.Widgets?.FirstOrDefault();

    private static bool ValidLabel(string? s) => !string.IsNullOrWhiteSpace(s)
        && s.EnumerateRunes().Count() <= 7 && !s.Any(c => char.IsControl(c) || c is '<' or '>');

    private static bool ValidAction(string? id) => Actions.Contains(id, StringComparer.Ordinal);
    private static bool IsCard(string value) => value is "player" or "focus" or "notes" or "lab" or "office" or "spectrum" or "iss";
    // Project legacy defaults without rewriting a config on read. Keep the reported
    // card untouched: older clients can still report the Office and spectrum views.
    private static string DefaultCardKey(string value) => value switch
    {
        "lab" or "office" => "focus",
        "spectrum" => "player",
        _ => value
    };
    internal static bool SpectrumEnabled(AgentConfig config) =>
        Home(config)?.Opt("anbyPanel") is { ValueKind: JsonValueKind.Object } fields
        && fields.TryGetProperty("spectrumEnabled", out var flag) && flag.ValueKind == JsonValueKind.True;
    private static bool IsTone(string value) => value is "daily" or "brief" or "silent";
    private static bool IsIdle(int value) => value is 0 or 5 or 10 or 15 or 30 or 60;
    private static bool IsFocus(int value) => value is 15 or 25 or 45;
    private static bool ShortText(string value, int max) => value.EnumerateRunes().Count() <= max
        && !value.Any(c => char.IsControl(c) || c is '<' or '>');

    private static bool ValidPanel(Panel panel) =>
        (panel.Theme is "jade" or "mist" or "amber") && panel.Art is >= 76 and <= 101
        && panel.Shortcuts is { Length: 6 } && panel.Shortcuts.All(ValidLabel)
        && panel.Bindings is { Length: 5 } && panel.Bindings.All(ValidAction)
        && IsCard(panel.Card) && IsFocus(panel.FocusMin) && IsTone(panel.Tone) && IsIdle(panel.PcIdleMin)
        && panel.ClockBright is >= 20 and <= 100 && ShortText(panel.FocusTask, 8)
        && ShortText(panel.Nick, 4) && ShortText(panel.Phrase, 15);

    private static Dictionary<string, JsonElement>? PanelFields(AgentConfig config)
    {
        if (Home(config)?.Options?.TryGetValue("anbyPanel", out var saved) == true)
        {
            try
            {
                if (saved.ValueKind == JsonValueKind.String)
                    saved = JsonSerializer.Deserialize<JsonElement>(saved.GetString()!, Json);
                if (saved.ValueKind == JsonValueKind.Object)
                    return saved.Deserialize<Dictionary<string, JsonElement>>();
            }
            catch (JsonException) { }
        }
        return null;
    }

    // In-memory migration on config load. No startup rewrite, no change to a
    // different layout, and no removal of options belonging to newer panels.
    internal static void EnsureDefaults(AgentConfig config)
    {
        if (Home(config) is not { Type: "clock" } home) return;
        var fields = PanelFields(config);
        if (fields is null && home.Options?.ContainsKey("anbyPanel") == true) return;
        fields ??= [];
        bool added = false;
        foreach (var property in JsonSerializer.SerializeToElement(DefaultPanel, Json).EnumerateObject())
            added |= fields.TryAdd(property.Name, property.Value);
        if (added || home.Opt("anbyPanel") is { ValueKind: JsonValueKind.String })
            (home.Options ??= [])["anbyPanel"] = JsonSerializer.SerializeToElement(fields);
    }

    private static Panel Look(AgentConfig config)
    {
        if (PanelFields(config) is not { } fields) return DefaultPanel;
        // A field from a newer or hand-edited layout must not reset other fields.
        T Read<T>(string name, T fallback) where T : notnull
        {
            if (fields.TryGetValue(name, out var value))
            {
                try { if (value.Deserialize<T>(Json) is { } parsed) return parsed; }
                catch (JsonException) { }
            }
            return fallback;
        }
        string[] Labels(string name, string[] defaults, Func<string?, bool> valid)
        {
            var labels = Read(name, defaults);
            return defaults.Select((d, i) => i < labels.Length && valid(labels[i]) ? labels[i] : d).ToArray();
        }
        var theme = Read("theme", DefaultPanel.Theme);
        var art = Read("art", DefaultPanel.Art);
        var card = DefaultCardKey(Read("card", DefaultPanel.Card));
        var focus = Read("focusMin", DefaultPanel.FocusMin);
        var task = Read("focusTask", DefaultPanel.FocusTask);
        var tone = Read("tone", DefaultPanel.Tone);
        var nick = Read("nick", "");
        var phrase = Read("phrase", "");
        var idle = Read("pcIdleMin", DefaultPanel.PcIdleMin);
        var clock = Read("clockBright", DefaultPanel.ClockBright);
        var city = Read("issCity", "");
        var lat = Read("issLat", 0d);
        var lon = Read("issLon", 0d);
        return new Panel(theme is "jade" or "mist" or "amber" ? theme : DefaultPanel.Theme,
            art is >= 76 and <= 101 ? art : DefaultPanel.Art,
            Read("portrait", DefaultPanel.Portrait), Read("enabled", DefaultPanel.Enabled),
            Labels("shortcuts", DefaultPanel.Shortcuts, ValidLabel), Labels("bindings", Actions, ValidAction),
            IsCard(card) ? card : DefaultPanel.Card, IsFocus(focus) ? focus : DefaultPanel.FocusMin,
            ShortText(task, 8) ? task : DefaultPanel.FocusTask, IsTone(tone) ? tone : DefaultPanel.Tone,
            ShortText(nick, 4) ? nick : "", ShortText(phrase, 15) ? phrase : "",
            Read("tapReply", true), Read("autoReply", true), IsIdle(idle) ? idle : DefaultPanel.PcIdleMin,
            clock is >= 20 and <= 100 ? clock : DefaultPanel.ClockBright,
            Read("spectrumEnabled", false), ShortText(city, 16) ? city : "",
            lat is >= -90 and <= 90 ? lat : 0, lon is >= -180 and <= 180 ? lon : 0);
    }

    private static IResult ReadConfig(ConfigStore store)
    {
        var (current, version) = store.GetLive();
        return Results.Json(Project(current, version));
    }

    internal static bool IsGameRule(RuleConfig rule) => rule.When == "app-in-front" && rule.Then == "goto"
        && rule.Page == "a35-game" && rule.WhileActive && !rule.Not;

    private static Edit Project(AgentConfig current, long version)
    {
        var panel = Look(current);
        var rule = current.Rules.FirstOrDefault(r => r.Id == GameRule && IsGameRule(r));
        var night = current.Night;
        var display = current.Display;
        return new Edit(version.ToString(CultureInfo.InvariantCulture),
            panel.Theme, panel.Art, panel.Portrait, panel.Enabled, panel.Shortcuts, panel.Bindings,
            display.HomePage switch { "a35-game" => "game", "a35-control" => "control", _ => "home" },
            current.Lan.Enabled, night.Enabled, ValidTime(night.Start) ? night.Start : "00:30",
            ValidTime(night.End) ? night.End : "07:30", Math.Clamp((int)Math.Round(night.Brightness * 100), 1, 100),
            display.IdleDimMin, !display.PixelShift ? 0 : display.PixelShiftDistance is 2 or 4 or 8 ? display.PixelShiftDistance : 4,
            rule?.Enabled ?? false, rule?.ForSec ?? 5, rule?.CountdownSec ?? display.SwitchCountdownSec,
            rule?.HoldSec ?? 20, ValidGames(rule?.Match) ? rule!.Match! : DefaultGames,
            panel.Card, panel.FocusMin, panel.FocusTask, panel.Tone, panel.Nick, panel.Phrase,
            panel.TapReply, panel.AutoReply, panel.PcIdleMin, panel.ClockBright,
            panel.SpectrumEnabled, panel.IssCity, panel.IssLat, panel.IssLon,
            current.Weather.City?.Trim() ?? "", current.Weather.Lat, current.Weather.Lon,
            display.DeskUsbOpen, display.DeskUsbWake, display.DeskUsbExit, display.DeskUsbExitSec,
            display.DeskAutoSleep, display.DeskSleepSec);
    }

    private static bool ValidTime(string? time) =>
        TimeOnly.TryParseExact(time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    // Additional user entries are foreground process names only. Never accept executable
    // paths, launch arguments or commands from the simplified settings page.
    private static bool ValidGames(string? games)
    {
        if (games is not { Length: >= 1 and <= 256 }) return false;
        if (games.Any(char.IsControl)) return false;
        var names = games.Split('|', StringSplitOptions.TrimEntries);
        return names.Length <= 16 && names.All(name =>
            name.Length is >= 1 and <= 64 && name.Any(char.IsLetterOrDigit)
            && name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.' or '(' or ')' or '[' or ']'));
    }

    private async Task<IResult> SaveConfig(HttpRequest req, ConfigStore store, CancellationToken ct)
    {
        if (!req.HasJsonContentType()) return Error("请使用 JSON 格式提交设置。", 415);
        const int limit = 16 * 1024;
        if (req.ContentLength > limit) return Error("设置内容过长。", 413);
        if (req.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
            size.MaxRequestBodySize = limit;
        try
        {
            var fields = await JsonSerializer.DeserializeAsync<Dictionary<string, JsonElement>>(req.Body, Json, ct);
            if (fields is null) return Error("设置内容不能为空。");
            // The two released editors send different complete field sets.
            // Only version-specific fields may be absent. Commit still rejects
            // a stale revision if another writer wins during this conversion.
            var (current, version) = store.GetLive();
            var prior = JsonSerializer.SerializeToElement(Project(current, version), Json);
            foreach (var key in new[] { "card", "focusMin", "focusTask", "tone", "nick", "phrase", "tapReply",
                         "autoReply", "pcIdleMin", "clockBright", "night", "nightTime", "dayTime", "bright", "dim",
                         "spectrumEnabled", "issCity", "issLat", "issLon", "weatherCity", "weatherLat", "weatherLon",
                         "deskUsbOpen", "deskUsbWake", "deskUsbExit", "deskUsbExitSec", "deskAutoSleep", "deskSleepSec" })
                fields.TryAdd(key, prior.GetProperty(key));
            var edit = JsonSerializer.SerializeToElement(fields, Json).Deserialize<Edit>(Json)!;
            var result = Commit(store, edit, req.HttpContext.Connection.LocalPort);
            req.HttpContext.RequestServices.GetRequiredService<AnbySpectrum>().Refresh();
            return result;
        }
        catch (JsonException) { return Error("设置格式有误，请检查字段和数据类型。"); }
        catch (Microsoft.AspNetCore.Http.BadHttpRequestException ex)
        {
            return Error(ex.StatusCode == 413 ? "设置内容过长。" : "无法读取设置请求。", ex.StatusCode);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Error("无法读写设置，请检查文件权限后重试。", 500);
        }
    }

    private IResult Commit(ConfigStore store, Edit input, int localPort)
    {
        const string conflict = "设置已被其他窗口修改，请刷新后重试。";
        input = input with { Card = DefaultCardKey(input.Card) };
        var panel = input.AsPanel();
        if (!ShortText(panel.IssCity, 16) || !AnbyAccess.ValidPosition(panel.IssLat, panel.IssLon))
            return Error("城市名限 16 字，纬度范围为 -90 至 90，经度范围为 -180 至 180。");
        if (!ValidPanel(panel))
            return Error("请检查卡片、时钟与外观设置。按键名限 7 字，任务限 8 字，称呼限 4 字，自定义短句限 15 字。");
        if (input.Config is not ("home" or "game" or "control")) return Error("请选择有效的默认页面。");
        if (!ValidTime(input.NightTime) || !ValidTime(input.DayTime) || input.Night && input.NightTime == input.DayTime)
            return Error("请按 24 小时制填写夜钟起止时间，启用时起止时间不能相同。");
        if (input.Bright is < 1 or > 100 || input.Dim is < 0 or > 1440 || input.Shift is not (0 or 2 or 4 or 8))
            return Error("请检查夜钟亮度、空闲变暗时间和像素偏移距离。");
        if (input.DeskUsbExitSec is < 1 or > 15 || input.DeskSleepSec is < 5 or > 120)
            return Error("拔线等待应为 1 至 15 秒，电脑待机等待应为 5 至 120 秒。");
        if (input.Wait is < 0 or > 3600 || input.Count is < 0 or > 30 || input.Delay is < 0 or > 3600)
            return Error("游戏等待与返回延迟应为 0 至 3600 秒，倒计时应为 0 至 30 秒。");
        if (!ValidGames(input.App))
            return Error("最多可填写 16 个游戏进程名，用 | 分隔。单个名称限 64 个字符，合计限 256 个字符。");

        lock (Program.IconCommit)
        {
            var (current, version) = store.GetLive();
            if (input.Revision != version.ToString(CultureInfo.InvariantCulture)) return Error(conflict, 409);
            if (store.Unreadable || store.Ignored.Count != 0)
                return Error("当前配置文件存在读取错误，请先在高级设置中检查。", 409);
            if (!Pages.All(id => current.Pages.Any(p => p.Id == id && p.Enabled && p.SubPage != true))
                || Home(current) is not { Type: "clock" })
                return Error("当前配置未使用完整的安比三页布局，请在高级设置中编辑。", 409);
            // Compare with exactly what GET showed. Fallbacks in the compact
            // editor (and rounded percentages) are not replacements for the
            // underlying advanced settings when the field was left alone.
            var prior = Project(current, version);
            var weatherChanged = input.WeatherCity != prior.WeatherCity || input.WeatherLat != prior.WeatherLat
                || input.WeatherLon != prior.WeatherLon;
            if (weatherChanged && (!ShortText(input.WeatherCity, 32)
                || !AnbyAccess.ValidPosition(input.WeatherLat, input.WeatherLon)
                || (!string.IsNullOrWhiteSpace(input.WeatherCity) && input.WeatherLat == 0 && input.WeatherLon == 0)))
                return Error("请检查天气城市和坐标。城市名限 32 字，纬度范围为 -90 至 90，经度范围为 -180 至 180。");
            // Legacy inactivity controls are retired. Keep old night schedule
            // and brightness values untouched for profiles shared with 1.1.
            input = input with { Night = prior.Night, NightTime = prior.NightTime, DayTime = prior.DayTime,
                Bright = prior.Bright, Dim = prior.Dim };
            var labelsChanged = !input.Shortcuts.SequenceEqual(prior.Shortcuts);
            var bindingsChanged = !input.Bindings.SequenceEqual(prior.Bindings);
            if (!labelsChanged && !bindingsChanged
                && input == (prior with { Shortcuts = input.Shortcuts, Bindings = input.Bindings }))
                return Results.Json(prior);
            if (bindingsChanged && !input.Bindings.All(id => current.Shortcuts.Any(s => s.Id == id && !string.IsNullOrWhiteSpace(s.Cmd))))
                return Error("当前配置缺少所选快捷动作，请先在高级设置中恢复。", 409);
            if (input.Wifi && !prior.Wifi && (current.Lan.Port is < 1024 or > 65535 || current.Lan.Port == localPort || current.Lan.Port == usb.Port))
                return Error("局域网端口无效或冲突，请先在高级设置中修改端口。");

            // Never edit a live config instance. The versioned commit also keeps
            // trust lists, existing credentials and unrelated plugin settings intact.
            var copy = JsonSerializer.Deserialize<AgentConfig>(
                JsonSerializer.Serialize(current, ConfigStore.WriteOpts), ConfigStore.ReadOpts)!;
            var updatedPanel = JsonSerializer.SerializeToElement(panel, Json);
            var oldPanel = JsonSerializer.SerializeToElement(prior.AsPanel(), Json);
            if (!JsonElement.DeepEquals(updatedPanel, oldPanel))
            {
                var fields = PanelFields(copy);
                var options = Home(copy)!.Options ??= [];
                if (fields is null) options["anbyPanel"] = updatedPanel;
                else
                {
                    foreach (var field in updatedPanel.EnumerateObject())
                        if (!JsonElement.DeepEquals(field.Value, oldPanel.GetProperty(field.Name)))
                            fields[field.Name] = field.Value;
                    options["anbyPanel"] = JsonSerializer.SerializeToElement(fields);
                }
            }
            copy.Display.DeskUsbOpen = input.DeskUsbOpen;
            copy.Display.DeskUsbWake = input.DeskUsbWake;
            copy.Display.DeskUsbExit = input.DeskUsbExit;
            copy.Display.DeskUsbExitSec = input.DeskUsbExitSec;
            copy.Display.DeskAutoSleep = input.DeskAutoSleep;
            copy.Display.DeskSleepSec = input.DeskSleepSec;
            if (input.Config != prior.Config) copy.Display.HomePage = "a35-" + input.Config;
            if (input.Wifi != prior.Wifi) copy.Lan.Enabled = input.Wifi;
            if (weatherChanged)
            {
                copy.Weather.City = input.WeatherCity.Trim();
                copy.Weather.Lat = copy.Weather.City == "" ? 0 : input.WeatherLat;
                copy.Weather.Lon = copy.Weather.City == "" ? 0 : input.WeatherLon;
            }
            if (input.Shift != prior.Shift)
            {
                copy.Display.PixelShift = input.Shift != 0;
                if (input.Shift != 0) copy.Display.PixelShiftDistance = input.Shift;
            }
            if (input.Auto != prior.Auto || input.Wait != prior.Wait || input.Count != prior.Count
                || input.Delay != prior.Delay || input.App != prior.App)
            {
                var rule = copy.Rules.FirstOrDefault(r => r.Id == GameRule);
                if (rule is null)
                {
                    copy.Rules.Add(new RuleConfig { Id = GameRule, When = "app-in-front", Then = "goto",
                        Page = "a35-game", WhileActive = true, Name = "指定游戏在前台时显示游戏页",
                        Enabled = input.Auto, ForSec = input.Wait, CountdownSec = input.Count,
                        HoldSec = input.Delay, Match = input.App });
                }
                else
                {
                    if (!IsGameRule(rule) || (input.App == prior.App && !ValidGames(rule.Match)))
                        return Error("游戏切换规则已在高级设置中自定义，请在那里继续编辑。", 409);
                    if (input.Auto != prior.Auto) rule.Enabled = input.Auto;
                    if (input.Wait != prior.Wait) rule.ForSec = input.Wait;
                    if (input.Count != prior.Count) rule.CountdownSec = input.Count;
                    if (input.Delay != prior.Delay) rule.HoldSec = input.Delay;
                    if (input.App != prior.App) rule.Match = input.App;
                }
            }

            var (err, _, _) = SettingsSave.Commit(store, JsonSerializer.Serialize(copy, ConfigStore.WriteOpts), version);
            if (err == ConfigStore.Conflict) return Error(conflict, 409);
            if (err is not null) return Error("保存失败，请检查高级设置和配置文件权限。");
        }
        StateSignal.Poke();
        return ReadConfig(store);
    }
}
