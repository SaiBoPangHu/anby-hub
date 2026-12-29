namespace PhoneBox.Agent;

// One report every five seconds per device. Missing reports (including older clients)
// must not permanently suppress GPU telemetry. A local preview has its own lease.
internal sealed class GpuViews
{
    private readonly Dictionary<string, (long Until, bool Visible)> _phones = new(StringComparer.Ordinal);
    private long _preview;
    private static readonly long Window = (long)NvidiaDemand.ReadWindow.TotalMilliseconds;

    internal void Report(string? device, bool visible, long now)
    {
        lock (_phones)
        {
            if (string.IsNullOrWhiteSpace(device)) { _preview = now + Window; return; }
            foreach (var old in _phones)
                if (old.Value.Until <= now) _phones.Remove(old.Key);
            _phones[device] = (now + Window, visible);
        }
    }

    internal bool Wanted(long now)
    {
        lock (_phones)
        {
            if (_preview > now) return true;
            bool hidden = false;
            foreach (var view in _phones.Values)
            {
                if (view.Until <= now) continue;
                if (view.Visible) return true;
                hidden = true;
            }
            return !hidden;
        }
    }

    internal bool DashboardOnly(long now)
    {
        lock (_phones)
        {
            if (_preview > now) return false;
            foreach (var view in _phones.Values)
                if (view.Until > now && view.Visible) return true;
            return false;
        }
    }

    internal static bool Stock(AgentConfig? cfg) => cfg is not null && cfg.Pages.Count == 3 &&
        cfg.Pages.All(p => p.Id is "a35-home" or "a35-game" or "a35-control");

    // Only suppress the duplicate PDH pass when the stock phone dashboard has all its
    // readings and every Windows adapter can be accounted for, including identical GPUs.
    internal static bool Covered(AgentConfig? cfg, IReadOnlyList<GpuInfo>? primary, IReadOnlyList<GpuInfo>? os)
    {
        if (!Stock(cfg)
            || primary is not { Count: > 0 } || os is null || os.Count != primary.Count) return false;
        foreach (var gpu in primary)
            if (gpu.Vendor != "nvidia" || gpu.Temp is null || gpu.Util is null || gpu.VramUsed is null || gpu.VramTotal is null)
                return false;
        if (os.Any(g => g.Vendor != "nvidia" || g.Integrated)) return false;
        if (primary.Count == 1 && StringComparer.OrdinalIgnoreCase.Equals(primary[0].Name, os[0].Name)) return true;
        return os.Select(g => Gpus.Key(g.Name)).Order(StringComparer.Ordinal)
            .SequenceEqual(primary.Select(g => Gpus.Key(g.Name)).Order(StringComparer.Ordinal));
    }
}
