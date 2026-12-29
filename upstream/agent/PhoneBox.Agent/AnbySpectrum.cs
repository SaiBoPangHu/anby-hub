namespace PhoneBox.Agent;

// A private subscription is deliberately independent of /api/spectrum.
// The stock visualizer cannot start, read or extend this analyzer.
internal sealed class AnbySpectrum(ConfigStore config, MediaMonitor media, ControlDeck deck, ILogger<SpectrumAnalyzer> log) : IDisposable
{
    private readonly Lock _sync = new();
    private readonly AnbySpectrumLeases _leases = new();
    private SpectrumAnalyzer? _capture;
    private System.Threading.Timer? _watch;
    private RequestGate? _gate;
    private bool _shutdown;
    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    private bool? Playing()
    {
        var shown = deck.EffectiveMedia(media.Peek());
        return shown?.ReadOnly == true ? false : shown?.Playing;
    }

    internal static SpectrumClient Client(HttpContext ctx) => new(
        ctx.Request.Headers["X-PhoneBox-Device"].ToString().Trim(),
        ctx.Connection.LocalPort, ctx.Request.Headers.Authorization.ToString());

    internal void Map(WebApplication app, RequestGate gate)
    {
        _gate = gate;
        app.MapPost(AnbyAccess.SpectrumPath, (HttpContext ctx) => Update(ctx, gate));
    }

    private static bool HasHome(AgentConfig live, string id) =>
        !live.IsPhoneBlocked(id) && live.PagesFor(id).Any(p => p.Id == "a35-home" && p.Enabled && p.SubPage != true);

    private bool Authorized(SpectrumClient client) => _gate is not null &&
        _gate.PhoneAllowed(client.Port, true, "POST", AnbyAccess.SpectrumPath, "",
            client.Authorization, client.Device);

    internal bool Active
    {
        get
        {
            lock (_sync)
                return _capture?.Active == true && _leases.Any && Playing() != false
                    && AnbyApi.SpectrumEnabled(config.Get());
        }
    }

    private static IResult Reply(string reason) => Results.Json(new
    {
        active = reason == "active", reason, fps = AnbySpectrumLeases.Fps, bands = SpectrumAnalyzer.Bands
    });

    private IResult Update(HttpContext ctx, RequestGate gate)
    {
        var req = ctx.Request;
        if (!RequestGate.FromPhone(ctx) || !gate.OnPhonePort(ctx) || req.Path != AnbyAccess.SpectrumPath)
            return Results.StatusCode(403);
        if (req.Query.Count != 1 || req.Query["on"].Count != 1 || req.Query["on"].ToString() is not ("0" or "1")
            || req.ContentLength is > 0 || req.Headers.ContainsKey("Transfer-Encoding"))
            return Results.Json(new { error = "频谱请求只接受 on=1 或 on=0。" }, statusCode: 400);

        var client = Client(ctx);
        if (!PhoneRegistry.IsValidId(client.Device) || !Authorized(client)) return Results.StatusCode(403);
        if (req.Query["on"] == "0")
        {
            Leave(ctx);
            return Reply("off");
        }

        bool wake;
        lock (_sync)
        {
            if (_shutdown || ctx.RequestAborted.IsCancellationRequested) return Reply("unavailable");
            var live = config.Get();
            if (!HasHome(live, client.Device)) return Results.StatusCode(403);
            if (AnbyAccess.SpectrumDenied(AnbyApi.SpectrumEnabled(live), Playing()) is { } denied)
            {
                StopLocked();
                return Reply(denied);
            }
            var now = Now;
            wake = !_leases.Allows(client, now) || _capture?.Active != true;
            if (!_leases.Renew(client, now)) return Results.StatusCode(429);
            if (_capture?.Active != true)
            {
                _capture?.Dispose();
                _capture = new SpectrumAnalyzer(config, log) { Companion = true };
                if (!_capture.StartCompanion()) { StopLocked(); return Reply("unavailable"); }
            }
            // Only live subscriptions have a watchdog. A lost phone stops
            // receiving at 4 s, and the last capture stops within another 250 ms.
            _watch ??= new System.Threading.Timer(_ => Refresh(), null, 250, 250);
        }
        if (wake) StateSignal.Poke();
        return Reply("active");
    }

    internal bool TryFrame(SpectrumClient client, out int[]? bands)
    {
        bands = null;
        if (Volatile.Read(ref _capture) is null) return false;
        lock (_sync)
        {
            if (!_leases.Allows(client, Now) || _capture?.Active != true
                || !AnbyApi.SpectrumEnabled(config.Get())) return false;
            bands = _capture.Frame();
            return true;
        }
    }

    internal void Leave(HttpContext ctx)
    {
        if (Volatile.Read(ref _capture) is null) return;
        lock (_sync)
        {
            _leases.Remove(Client(ctx));
            if (!_leases.Any) StopLocked();
        }
    }

    internal void Refresh()
    {
        if (Volatile.Read(ref _capture) is null) return;
        lock (_sync)
        {
            try
            {
                var live = config.Get();
                if (_capture?.Active != true || Playing() == false || !AnbyApi.SpectrumEnabled(live))
                {
                    StopLocked();
                    return;
                }
                _leases.Prune(Now, c => HasHome(live, c.Device) && Authorized(c));
                if (!_leases.Any) StopLocked();
            }
            catch (Exception)
            {
                // Do not keep listening if configuration or trust cannot be read.
                StopLocked();
            }
        }
    }

    private void StopLocked()
    {
        _watch?.Dispose();
        _watch = null;
        _leases.Clear();
        var capture = _capture;
        _capture = null;
        capture?.Dispose();
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _shutdown = true;
            StopLocked();
        }
    }
}
