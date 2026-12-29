using System.Security.Cryptography;
#if WINDOWS
using AnbyShared;
#endif

namespace PhoneBox.Agent;

/// <summary>Hub owns a single collector for the desktop pet and all paired game views.
/// Observing the summary never renews a game lease.</summary>
internal sealed class AnbyFrameMonitor : BackgroundService
{
    private volatile ConfigStore? store;
    private readonly Dictionary<string,long> _views = new(StringComparer.Ordinal);
    private long _petUntil;
    private volatile object? _petFrame;
    internal object? PetFrame => PetWanted ? _petFrame : null;
    internal bool PetWanted => Interlocked.Read(ref _petUntil) > Environment.TickCount64;
    internal bool PanelWanted => Interlocked.Read(ref _until) > Environment.TickCount64;
    internal string? CurrentGame => Volatile.Read(ref _last)?.App;
    internal void Bind(ConfigStore config) => store = config;
    internal void DetachPanel()
    {
        lock (_sync)
        {
            store = null;
            _views.Clear();
            Interlocked.Exchange(ref _until, 0);
            if (!Wanted) Clear();
        }
    }
    internal void DetachPet()
    {
        lock (_sync)
        {
            Interlocked.Exchange(ref _petUntil, 0);
            _petFrame = null;
            if (!Wanted) Clear();
        }
    }
    internal string? ReadPet()
    {
        lock (_sync)
        {
            bool was = Wanted;
            Interlocked.Exchange(ref _petUntil, Environment.TickCount64 + 3200);
            if (!was && _wake.CurrentCount == 0) _wake.Release();
        }
        var current = Volatile.Read(ref _last);
        if (current == null) { _petFrame = null; return null; }
        var s = _client.ReadLatest(current.Pid);
        _petFrame = new { session = s.Session, updatedAt = s.At, fps = s.Fps, pid = s.Pid, status = s.Status };
        return s.Status == "ok" && s.Fps.HasValue ? $"{s.Fps.Value:0} FPS" : "— FPS";
    }
    private readonly SemaphoreSlim _wake = new(0, 1);
    private long _until;
    private readonly object _sync = new();
#if WINDOWS
    private readonly SharedFrames _client = new(Collector);
    private const string CollectorHash = "B2A706BC6AD475749E3B7E3409263AA1E6906D45BDCF993F6DBC0F660188F1AF";
    private static string Collector()
    {
        string file = Path.Combine(AppPaths.Installation ?? AppContext.BaseDirectory,
            "Runtime", "PresentMon", "PresentMon-2.6.0-x64.exe");
        using var stream = File.OpenRead(file);
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(stream)), CollectorHash, StringComparison.Ordinal))
            throw new InvalidDataException("Unexpected PresentMon executable");
        return file;
    }
    private sealed record Last(string App, int Pid);
    private Last? _last;
#endif
    // Report interval is five seconds. A single late heartbeat need not interrupt a session.
    private bool Wanted => PetWanted || PanelWanted;
    internal void View(string device, bool game)
    {
        lock (_sync)
        {
            bool was = Wanted;
            var now = Environment.TickCount64;
            foreach (var pair in _views) if (pair.Value <= now) _views.Remove(pair.Key);
            if (game) _views[device] = now + 11000;
            else _views.Remove(device);
            Interlocked.Exchange(ref _until, _views.Count == 0 ? 0 : _views.Values.Max());
            if (!Wanted) Clear();
            if (Wanted != was && _wake.CurrentCount == 0) _wake.Release();
        }
    }

    private void Clear()
    {
#if WINDOWS
        if (_last != null)
        {
            _client.Poll(0);
            Volatile.Write(ref _last, null);
        }
#endif
    }

    internal object Snapshot(bool frames = true)
    {
#if WINDOWS
        if (PanelWanted && Volatile.Read(ref _last) is { } current)
        {
            var s = _client.ReadLatest(current.Pid);
            return new
            {
                source = "presentmon", status = s.Status, app = current.App, pid = s.Pid,
                session = s.Session, updatedAt = s.At, fps = s.Fps, owner = s.Owner,
                batches = frames ? s.Batches : Array.Empty<FrameBatch>()
            };
        }
#endif
        return new { source = "presentmon", status = "waiting", batches = Array.Empty<int>() };
    }

    private void Sample()
    {
#if WINDOWS
        var (front,path) = FrontWindow.GameTarget();
        if (front is not null && front.Pid != 0)
        {
            var pid = (int)front.Pid;
            var rule = store?.Get().Rules.FirstOrDefault(r => r.Id == AnbyGames.Id && AnbyApi.IsGameRule(r));
            if (AnbyGames.Matches(front.Process, path, RuleEngine.RuleNames(rule?.Match)))
            {
                lock (_sync)
                {
                    if (!Wanted) return;
                    _client.Poll(pid);
                    if (_last?.Pid != pid) Volatile.Write(ref _last, new Last(front.Process + ".exe", pid));
                }
                return;
            }
        }
#endif
        lock (_sync) Clear();
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                if (!Wanted)
                {
                    lock (_sync) { if (!Wanted) Clear(); }
                    await _wake.WaitAsync(ct);
                    continue;
                }
                try { Sample(); }
                catch (Exception) { lock (_sync) Clear(); }
                await _wake.WaitAsync(1000, ct);
            }
        }
        finally
        {
            DetachPet();
            DetachPanel();
#if WINDOWS
            _client.Dispose();
#endif
        }
    }
}
