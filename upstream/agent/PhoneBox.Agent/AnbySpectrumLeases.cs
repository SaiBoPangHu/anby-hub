namespace PhoneBox.Agent;

// One receiver is an authenticated device on one transport, not a remote IP.
// The same phone switching to another transport has to request again.
internal readonly record struct SpectrumClient(string Device, int Port, string Authorization)
{
    public override string ToString() => "[paired spectrum client]";
}

// Guarded by AnbySpectrum's lock. All times are in milliseconds. Going back
// in time invalidates, rather than extending, a lease.
internal sealed class AnbySpectrumLeases
{
    internal const int Fps = 12;
    internal const int IntervalMs = (1000 + Fps - 1) / Fps;
    internal const int LifetimeMs = 4000;
    private readonly Dictionary<SpectrumClient, long> _leases = [];
    internal bool Any => _leases.Count != 0;

    internal bool Renew(SpectrumClient client, long now)
    {
        if (string.IsNullOrEmpty(client.Device) || client.Port <= 0 || string.IsNullOrEmpty(client.Authorization)) return false;
        if (_leases.Count >= 8 && !_leases.ContainsKey(client)) return false;
        _leases[client] = now;
        return true;
    }

    internal bool Allows(SpectrumClient client, long now) =>
        _leases.TryGetValue(client, out var last) && now - last is >= 0 and < LifetimeMs;

    internal void Remove(SpectrumClient client) => _leases.Remove(client);

    internal void Prune(long now, Func<SpectrumClient, bool> permitted)
    {
        foreach (var client in _leases.Keys)
            if (!Allows(client, now) || !permitted(client)) _leases.Remove(client);
    }

    internal void Clear() => _leases.Clear();
}
