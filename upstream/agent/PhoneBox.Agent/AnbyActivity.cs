using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Features;

namespace PhoneBox.Agent;

// No timer, history, directory scan or outbound connection. Read the current
// activity only when building an existing state frame or local summary.
internal static class AnbyActivity
{
    internal const string OfficePath = "/api/anby/office";
    internal const string ExperimentPath = AnbyAccess.ExperimentPath;
    private static byte[]? _scriptToken;
    private static object? _experiment;
    private static long _lastPoke;
    private sealed record Update(string Status, string Title = "", string Stage = "", int Current = 0,
        int Total = 100, string Note = "", int? EtaSec = null);
    private static readonly JsonSerializerOptions UpdateJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        MaxDepth = 2
    };

    internal static void Map(WebApplication app, RequestGate gate)
    {
        _scriptToken = LoadToken();
        if (_scriptToken is null)
            app.Logger.LogWarning("实验上报不可用，请检查本机实验令牌及其用户权限。");
        app.MapPost(ExperimentPath, (HttpRequest req, CancellationToken ct) => Receive(req, ct));
        app.MapPost(OfficePath, (HttpContext ctx, ConfigStore cfg) => AnbyOffice.Execute(ctx, cfg, gate));
    }

    // Reuse the existing authenticated five-second reports. Outside the Office
    // card there is no reason to query or open another application's process.
    private static long _officeUntil;
    private static readonly AnbyAccess.CardCadence Cadence = new();
    internal static void ViewChanged(string id, string page, string? card)
    {
        var now = Environment.TickCount64;
        var until = now + 15000;
        Volatile.Write(ref _officeUntil, page == "a35-home" && card == "office" ? until : 0);
        if (Cadence.Report(id, page, card, now)) StateSignal.Poke();
    }

    // No new worker or hook. The next ordinary tick restores the 1 Hz cadence.
    internal static int SampleMs => Cadence.SampleMs(Environment.TickCount64);

    internal static object Snapshot(bool? spectrumActive = null) => new
    {
        spectrumActive,
        idleSec = AnbyOffice.IdleSeconds(),
        office = Environment.TickCount64 < Volatile.Read(ref _officeUntil) ? AnbyOffice.Foreground() : null,
        experiment = Volatile.Read(ref _experiment)
    };

    private static byte[]? LoadToken()
    {
        try
        {
            var file = new FileInfo(Path.Combine(AppPaths.SecurityDir, "experiment.token"));
            if (!file.Exists)
            {
                var key = Encoding.ASCII.GetBytes(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
                using var output = AppPaths.CreateNewPrivate(file.FullName);
                output.Write(key);
                return key;
            }
            if (file.Length != 64 || (file.Attributes & FileAttributes.ReparsePoint) != 0) return null;
            if (OperatingSystem.IsWindows())
            {
                using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
                var acl = file.GetAccessControl();
                var sid = typeof(System.Security.Principal.SecurityIdentifier);
                if (identity.User is not { } owner || !owner.Equals(acl.GetOwner(sid)) || !acl.AreAccessRulesProtected)
                    return null;
                foreach (System.Security.AccessControl.FileSystemAccessRule rule in acl.GetAccessRules(true, true, sid))
                    if (rule.AccessControlType == System.Security.AccessControl.AccessControlType.Allow
                        && !owner.Equals(rule.IdentityReference)) return null;
            }
            else if ((File.GetUnixFileMode(file.FullName) & (UnixFileMode.GroupRead | UnixFileMode.OtherRead)) != 0)
                return null;
            var saved = File.ReadAllBytes(file.FullName);
            return saved.Length == 64 && saved.All(b => char.IsAsciiHexDigit((char)b)) ? saved : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException
            or PlatformNotSupportedException or System.ComponentModel.Win32Exception) { return null; }
    }

    // A distinct loopback-only credential. The desktop editor, a browser and
    // the paired phone cannot publish reports with their ordinary permissions.
    internal static bool ScriptAllowed(HttpContext ctx, int localPort) => AnbyAccess.ScriptAllowed(ctx, localPort, _scriptToken);

    private static IResult Error(string error, int status = 400) => Results.Json(new { error }, statusCode: status);
    private static bool Text(string value, int length) => value.EnumerateRunes().Count() <= length
        && !value.Any(c => char.IsControl(c) || c is '<' or '>' or '\u2028' or '\u2029');

    private static async Task<IResult> Receive(HttpRequest req, CancellationToken ct)
    {
        // Routing tolerates a trailing slash. Require the canonical path that
        // the middleware authenticated, even for a same-origin browser.
        if (req.Path != ExperimentPath) return Results.StatusCode(403);
        if (!req.HasJsonContentType()) return Error("请提交 JSON 格式的实验进度。", 415);
        const int limit = 4096;
        if (req.ContentLength > limit) return Error("实验进度内容过长。", 413);
        if (req.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
            feature.MaxRequestBodySize = limit;
        Update? report;
        try { report = await JsonSerializer.DeserializeAsync<Update>(req.Body, UpdateJson, ct); }
        catch (JsonException) { return Error("实验进度格式有误。"); }
        catch (Microsoft.AspNetCore.Http.BadHttpRequestException e) { return Error("无法读取实验进度。", e.StatusCode); }
        if (report is null || report.Status is not ("running" or "done" or "failed" or "clear")
            || !Text(report.Title, 24) || !Text(report.Stage, 18) || !Text(report.Note, 64)
            || report.Total is < 1 or > 1_000_000_000 || report.Current < 0 || report.Current > report.Total
            || report.EtaSec is < 0 or > 31_536_000)
            return Error("请检查实验状态、进度范围和文本长度。");
        if (report.Status != "clear" && string.IsNullOrWhiteSpace(report.Title))
            return Error("请填写实验名称。");
        if (report.Status == "done" && report.Current != report.Total) return Error("已完成时当前进度应等于总量。");

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        object? value = report.Status == "clear" ? null : new
        {
            report.Title, report.Stage, report.Current, report.Total, report.Note, report.Status,
            progress = Math.Round(100.0 * report.Current / report.Total, 2),
            etaSec = report.Status == "running" ? report.EtaSec : null,
            updatedAt = now
        };
        Volatile.Write(ref _experiment, value);
        // Ordinary frames also carry the latest sample. A tight training loop
        // must not trigger an extra broadcast on every iteration.
        var last = Interlocked.Read(ref _lastPoke);
        if (now - last >= 1000 && Interlocked.CompareExchange(ref _lastPoke, now, last) == last)
            StateSignal.Poke();
        return Results.Json(new { ok = true, updatedAt = now });
    }
}
