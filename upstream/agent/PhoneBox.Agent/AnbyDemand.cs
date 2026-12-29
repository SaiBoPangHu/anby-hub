namespace PhoneBox.Agent;

// Only authenticated traffic or a visible preview renews this deadline.
// One timer for all collectors, no periodic activity while asleep.
internal static class AnbyDemand
{
    private static readonly object Sync = new();
    private static readonly System.Threading.Timer Deadline = new(_ => { lock (Sync) Evaluate(); });
    private static TaskCompletionSource _change = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static volatile bool _sleeping;
    private static int _timeout;
    private static long? _last;
    internal static bool Sleeping => _sleeping;

    internal static void Configure(AgentConfig config)
    {
        lock (Sync)
        {
            _timeout = config.Display.DeskAutoSleep && !RuleEngine.RequiresBackground(config)
                ? Math.Clamp(config.Display.DeskSleepSec, 5, 120) * 1000 : 0;
            Evaluate();
        }
    }

    internal static void Touch()
    {
        lock (Sync)
        {
            _last = Environment.TickCount64;
            // A pending timer rechecks the latest deadline on expiry.
            if (_sleeping) Evaluate();
        }
    }

    private static void Evaluate()
    {
        var remaining = _last is long last ? _timeout - (Environment.TickCount64 - last) : 0;
        bool sleep = _timeout > 0 && remaining <= 0;
        Deadline.Change(_timeout > 0 && remaining > 0 ? remaining : Timeout.Infinite, Timeout.Infinite);
        if (_sleeping == sleep) return;
        _sleeping = sleep;
        var previous = _change;
        _change = new(TaskCreationOptions.RunContinuationsAsynchronously);
        previous.TrySetResult();
    }

    internal static async Task WaitActiveAsync(CancellationToken ct)
    {
        while (true)
        {
            Task signal;
            lock (Sync)
            {
                if (!_sleeping) return;
                signal = _change.Task;
            }
            await signal.WaitAsync(ct);
        }
    }

    internal static async Task DelayAsync(int ms, CancellationToken ct)
    {
        Task signal;
        lock (Sync)
        {
            if (_sleeping) return;
            signal = _change.Task;
        }
        await Task.WhenAny(signal, Task.Delay(ms, ct));
        ct.ThrowIfCancellationRequested();
    }
}
