using System.Globalization;
using AnbyHub;

namespace PhoneBox.Agent;

// No extra listener, background stream or credential. Only the existing phone
// report may renew interest. A newer report without ai releases it immediately.
internal static class AiLink
{
    private const int LeaseMs = 15000;
    private static readonly Lock Gate = new();
    private static readonly System.Threading.Timer Deadline = new(_ => Expire());
    private static long expiry, sent, unchanged, delivered, lastNotice;
    private static volatile string? mode;
    private static volatile string scene = "offline";
    internal static string Scene => scene;
    internal static long AlertsSent => Interlocked.Read(ref delivered);
    internal static string? Mode => mode;
    internal static long Sent => Interlocked.Read(ref sent);
    internal static long Unchanged => Interlocked.Read(ref unchanged);

    internal static bool TryRead(IQueryCollection q, string page, bool? clock, out string? view, out long since, out string nextScene)
    {
        view = null;
        since = 0;
        nextScene = "offline";
        if (q.TryGetValue("alertView", out var interest))
        {
            if (interest.Count != 1 || interest[0] is not ("active" or "quiet" or "off")) return false;
            if (interest[0] == "off") return !q.ContainsKey("ai") && !q.ContainsKey("aiSince");
            nextScene = clock != false || interest[0] == "quiet" ? "quiet" : page switch
            {
                "a35-game" => "game",
                "a35-home" => "home",
                "a35-control" => q.ContainsKey("ai") ? "workbench" : "control",
                _ => "quiet"
            };
        }
        if (!q.ContainsKey("ai")) return !q.ContainsKey("aiSince");
        if (page != "a35-control" || clock != false || q["ai"].Count != 1) return false;
        view = q["ai"].ToString();
        return view is "tasks" or "quota" && (!q.ContainsKey("aiSince") ||
            (q["aiSince"].Count == 1 && long.TryParse(q["aiSince"].ToString(),
                NumberStyles.None, CultureInfo.InvariantCulture, out since) && since is > 0 and <= 9007199254740991));
    }

    // Match a single enrolled cable serial via the transport key, never a self-reported
    // model name. A paired Wi-Fi client, browser or second USB phone cannot opt in.
    internal static bool Allowed(HttpContext ctx, UsbLink usb)
    {
        if (ctx.Connection.LocalPort != usb.Port || !ctx.Request.IsHttps || !RequestGate.FromPhone(ctx)
            || Hub.Pref.AiUsbSerial is not { Length: > 0 } pinned || AgentConfig.IsNetworkSerial(pinned)) return false;
        var config = ctx.RequestServices.GetRequiredService<ConfigStore>().Get();
        return config.UsesUsbDevice(pinned) && config.TrustedUsbSerials?.Contains(pinned) == true
            && usb.SerialsOf(ctx.Request.Headers.Authorization) is [var actual] && actual == pinned;
    }

    internal static void View(string? next, string nextScene = "offline")
    {
        lock (Gate)
        {
            var subscribed = next != null || nextScene != "offline";
            if (subscribed) expiry = Environment.TickCount64 + LeaseMs;
            if (mode == next && scene == nextScene) return;
            if (Workbench.Reminders.Notice is { } old) lastNotice = Math.Max(lastNotice, old.Seq);
            mode = next;
            scene = nextScene;
            Deadline.Change(subscribed ? LeaseMs : Timeout.Infinite, Timeout.Infinite);
            Hub.Post(() =>
            {
                string? current;
                string currentScene;
                lock (Gate) { current = mode; currentScene = scene; }
                Workbench.PhoneScene(currentScene);
                Workbench.Phone(current != null, current == "quota");
            });
        }
    }

    private static void Expire()
    {
        lock (Gate)
        {
            if (mode == null && scene == "offline") return;
            var remaining = expiry - Environment.TickCount64;
            if (remaining > 0) Deadline.Change(remaining, Timeout.Infinite);
            else View(null);
        }
    }

    // Allow-list fields independently of the desktop DTO. Neither history nor
    // task text may become part of a heartbeat when desktop views evolve.
    internal static object Response(bool allowed, string? view, long since, string requestedScene = "offline")
    {
        if (!allowed) return new { ok = true, aiCap = false, aiAlerts = false };
        var aiWaiting = 0;
        object? aiNotice = null;
        if (requestedScene != "offline")
        {
            lock (Gate)
            {
                var feed = Workbench.Reminders;
                if (scene == requestedScene && Hub.Reminders.Waiting) aiWaiting = Math.Max(0, feed.Waiting);
                if (scene == requestedScene && feed.Notice is { } note && note.Seq > lastNotice)
                {
                    lastNotice = note.Seq;
                    var age = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - note.Seq;
                    if (scene == "home" && age is >= -1000 and < 15000 &&
                        Workbench.GameActive?.Invoke() != true &&
                        (note.Kind == "low" ? Hub.Reminders.LowQuota : Hub.Reminders.Completion))
                    {
                        aiNotice = new { note.Seq, note.Id, note.Kind, note.Group, note.Period, note.Threshold };
                        Interlocked.Increment(ref delivered);
                    }
                }
            }
        }
        if (view == null) return new { ok = true, aiCap = true, aiAlerts = true, aiWaiting, aiNotice };
        var board = Workbench.Snapshot;
        if (since > 0 && since == board.Revision)
        {
            Interlocked.Increment(ref unchanged);
            return new { ok = true, aiCap = true, aiAlerts = true, aiWaiting, aiNotice, aiCheckedAt = board.CheckedAt, ai = (object?)null };
        }
        Interlocked.Increment(ref sent);
        return new
        {
            ok = true, aiCap = true, aiAlerts = true, aiWaiting, aiNotice, aiCheckedAt = board.CheckedAt,
            ai = new
            {
                board.Revision, board.CheckedAt,
                services = board.Services.Select(s => new
                {
                    s.Id, s.State, s.Active, s.Waiting, s.Since, s.Captured, s.QuotaState,
                    limits = s.Limits.Select(l => new { l.Group, l.Period, l.Percent, l.Amount, l.Reset })
                })
            }
        };
    }
}
