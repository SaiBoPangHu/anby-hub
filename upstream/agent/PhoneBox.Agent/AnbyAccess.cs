using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;

namespace PhoneBox.Agent;

// Pure decisions shared by the live endpoints and the offline regression
// harness. No window APIs, key injection, filesystem or network operations.
internal static class AnbyAccess
{
    internal const string ExperimentPath = "/api/anby/experiment";
    internal const string SpectrumPath = "/api/anby/spectrum";
    internal static bool ValidPosition(double lat, double lon) =>
        lat is >= -90 and <= 90 && lon is >= -180 and <= 180;
    // A missing media session is normal for desktop audio. An explicit pause
    // stops capture, even before the phone sends its release request.
    internal static string? SpectrumDenied(bool enabled, bool? playing) =>
        !enabled ? "disabled" : playing == false ? "paused" : null;
    internal readonly record struct Target(nint Window, uint Pid, string App);

    internal static string? AppClass(string name) => name switch
    {
        "OpusApp" => "word",
        "screenClass" => "ppt", // slideshow. PPTFrameClass is the editor.
        _ => null
    };

    internal static bool IsOwner(string app, string name) => app switch
    {
        "word" => string.Equals(name, "WINWORD.EXE", StringComparison.OrdinalIgnoreCase),
        "ppt" => string.Equals(name, "POWERPNT.EXE", StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    internal static string? ActionApp(string action) => action switch
    {
        "prevComment" or "addComment" or "nextComment" => "word",
        "prevSlide" or "blackSlide" or "nextSlide" => "ppt",
        _ => null
    };

    internal static bool MayExecute(string action, Target initial, Target? current, bool permitted) =>
        permitted && initial.Window != 0 && initial.Pid != 0 && initial.App == ActionApp(action)
        && current == initial;

    internal static bool LocalCard(string page, string? card) =>
        (page == "a35-home" && card is "focus" or "notes" or "iss" or "player")
        || (page == "a35-control" && card == "workbench");

    // Only the hardware cards and their state stream use this cadence. The phone
    // clock, timers, input events, game frame collector and media are independent.
    internal sealed class CardCadence
    {
        private readonly Dictionary<string, (bool Local, long Until)> views = new(StringComparer.Ordinal);
        private long slowUntil;

        internal int SampleMs(long now) => now < Volatile.Read(ref slowUntil) ? 2000 : 1000;

        internal bool Report(string id, string page, string? card, long now)
        {
            lock (views)
            {
                var previous = SampleMs(now);
                foreach (var pair in views)
                    if (pair.Value.Until <= now) views.Remove(pair.Key);
                views[id] = (LocalCard(page, card), now + 15000);
                // Any other active phone needing a live view wins.
                long next = 0;
                foreach (var view in views.Values)
                {
                    if (!view.Local) { next = 0; break; }
                    next = Math.Max(next, view.Until);
                }
                Volatile.Write(ref slowUntil, next);
                return previous > SampleMs(now);
            }
        }
    }

    internal static long? IdleSeconds(ulong now, uint tick)
    {
        // GetLastInputInfo and Win32 GetTickCount64 share the same clock.
        var elapsed = unchecked((uint)now - tick);
        return elapsed > now || elapsed > int.MaxValue ? null : elapsed / 1000;
    }

    internal static bool ScriptAllowed(HttpContext ctx, int localPort, byte[]? token)
    {
        var req = ctx.Request;
        if (token is not { Length: 64 } || ctx.Connection.LocalPort != localPort
            || ctx.Connection.RemoteIpAddress is not { } remote || !IPAddress.IsLoopback(remote)
            || !HttpMethods.IsPost(req.Method) || req.Path != ExperimentPath || req.QueryString.HasValue
            || req.Headers.ContainsKey("Origin") || req.Headers.ContainsKey("Sec-Fetch-Site")
            || req.Headers.ContainsKey("Referer")) return false;
        string auth = req.Headers.Authorization.ToString();
        return auth.Length == 71 && auth.StartsWith("Bearer ", StringComparison.Ordinal)
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(auth[7..]), token);
    }
}
