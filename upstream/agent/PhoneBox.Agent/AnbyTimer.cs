using System.Globalization;
using Microsoft.AspNetCore.Http;

namespace PhoneBox.Agent;

// One phone-owned sample. The agent neither advances the value nor schedules
// ticks. TimerAt is the same UTC receipt time used for the report's lastSeen.
internal sealed record AnbyTimer(string ClockMode, string TimerState, int TimerMs, int TimerTotal, long TimerAt)
{
    internal const int MaxMs = 359_999_999;
    internal const int HeartbeatGraceMs = 8_000;
    internal static bool IsField(string field) => field is "clockMode" or "timerState" or "timerMs" or "timerTotal";

    internal static bool TryRead(IQueryCollection query, bool? clock, long receivedAt, out AnbyTimer? value)
    {
        value = null;
        // Older clients and the standard clock contribute no timer information.
        // A partial update must not accidentally keep the previous timer alive.
        if (!query.Keys.Any(IsField)) return true;
        if (clock != true || query["clockMode"].Count != 1 || query["timerState"].Count != 1
            || query["timerMs"].Count != 1 || query["timerTotal"].Count != 1) return false;
        var mode = query["clockMode"].ToString();
        var state = query["timerState"].ToString();
        if (mode is not ("stopwatch" or "countdown") || state is not ("idle" or "running" or "paused" or "done")
            || !Milliseconds(query["timerMs"].ToString(), out int ms)
            || !Milliseconds(query["timerTotal"].ToString(), out int total)
            || (mode == "stopwatch" ? total != 0 : ms > total)) return false;
        value = new AnbyTimer(mode, state, ms, total, receivedAt);
        return true;
    }

    private static bool Milliseconds(string text, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number)
        && text.Length <= 9 && number is >= 0 and <= MaxMs;

    // Don't extrapolate a timer from a previous phone or a stale report. One
    // five-second heartbeat plus network jitter is enough to bridge a slow send.
    internal bool IsLive(long now, bool sameTransport) =>
        sameTransport && now - TimerAt is >= 0 and < HeartbeatGraceMs;
}
