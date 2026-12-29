namespace PhoneBox.Agent;

/// <summary>Minimal background services for the A35 desk dashboard. Keep upstream's
/// original browser guard, peer verification and phone authentication intact.</summary>
internal static class A35Profile
{
    private static readonly HashSet<Type> Enabled = [
        typeof(SystemMonitor), typeof(AnbyFrameMonitor), typeof(MediaMonitor), typeof(RuleEngine)
    ];

    // --a35-headless only controls the tray. A PC-only test can separately opt
    // out of USB, including tool discovery and attempts to start an ADB server.
    internal static bool UsbEnabled { get; } =
        !Environment.GetCommandLineArgs().Contains("--a35-no-usb", StringComparer.OrdinalIgnoreCase);

    internal static bool Uses(Type type) =>
        Enabled.Contains(type) || (type == typeof(AdbReverse) && UsbEnabled);

    // Restore the reverse tunnel on cable changes, never the upstream USB
    // boot script, automatic APK install or changes to Android power/home settings.
    internal static void NormalizeConnection(AgentConfig c)
    {
        c.TrustedUsbSerials ??= [];
        c.WifiAdb.AutoConnect = false;
        c.Usb.Reconnect = false;
        c.Updates.Auto = false;
        c.Display.KeepAwake = false;
        c.Display.HomeScreen = false;
        c.Display.OpenOnConnect = false;
        c.Display.WakeOnUnlock = false;
        c.Display.LockPhoneWithShortcut = false;
        c.Display.FollowComputerLock = false;
        c.Display.Standby = "off";
        // The dedicated panel has a single idle clock driven by PC idle time.
        // Do not let the stock phone inactivity timer or its night rules race it.
        c.Display.IdleDimMin = 0;
        c.Display.NightWhenDark = false;
        c.Display.NightWhenUnreachable = false;
        c.Night.Enabled = false;
        c.WindowsSession.Follow = false;
    }

    // Only authenticated phone traffic (including stream heartbeats) can report a route.
    // Do not infer Wi-Fi from the absence of an adb device after unplugging.
    private sealed record PhoneRoute(bool Usb, long LastSeen, string? Device);
    private static PhoneRoute? _last;
    internal static void ReportPhone(bool usb, long now, string? device = null)
    {
        AnbyDemand.Touch();
        Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, now);
        Volatile.Write(ref _last, new PhoneRoute(usb, now, device?.Trim()));
    }
    internal static string? LiveRoute(AdbReverse adb) => LiveRoute(adb, out _);
    internal static string? LiveRoute(AdbReverse adb, out string? device)
    {
        var last = Volatile.Read(ref _last);
        device = last?.Device;
        if (last == null || DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - last.LastSeen is < 0 or >= 5000) return null;
        if (!last.Usb) return "Wi-Fi";
        return adb.DeviceList.Any(adb.TunnelReady) ? "USB" : null;
    }

    internal static string UsbStatus(AdbReverse adb, UsbLink link, string? path)
    {
        if (!UsbEnabled) return "disabled";
        if (AdbReverse.AdbServerPort() is null) return "remote-adb";
        if (path is null) return "adb-not-found";
        if (PanelAdb.Conflict) return "adb-conflict";
        if (adb.DeviceList.Any(d => adb.TunnelReady(d) && link.HasKey(d) && !adb.MissingApp.Contains(d))) return "connected";
        if (adb.Untrusted.Length > 0) return "pending-trust";
        if (adb.Unauthorized.Length > 0) return "unauthorized";
        if (adb.MissingApp.Length > 0) return "app-missing";
        return adb.Connected ? "tunnel-pending" : "waiting";
    }

    // No AI history, quotas, account discovery, hook installation, automatic updates or wireless ADB.
    // Settings probes some of these routes even when their widgets are absent.
    private static readonly string[] Off = [
        "/api/claude", "/api/codex", "/api/cursor", "/api/antigravity", "/api/workbuddy",
        "/api/opencode", "/api/kiro", "/api/pi", "/api/pet/hook", "/api/hooks", "/api/hook",
        "/api/dsh", "/api/mcp", "/api/adb", "/api/wifi-adb", "/api/phone/open", "/api/phone/install", "/api/phone-mic",
        "/api/work/usage", "/api/work/history", "/api/work/show", "/api/work/conversation",
        "/api/github/hosts", "/api/todo-account", "/api/update/check", "/api/update/apply",
        "/api/update/changelog", "/api/app/apk"
    ];

    internal static async Task Filter(HttpContext ctx, Func<Task> next)
    {
        var path = ctx.Request.Path;
        if (path == "/api/quotas")
        {
            await ctx.Response.WriteAsJsonAsync(new { providers = Array.Empty<object>(), overview = (object?)null });
            return;
        }
        if (HttpMethods.IsGet(ctx.Request.Method))
        {
            var empty = Array.Empty<object>();
            object? disabled = path.Value?.TrimEnd('/').ToLowerInvariant() switch
            {
                "/api/claude/remote" => new { enabled = false, lan = false },
                "/api/dsh/plugin" => new { bundleReady = false, bundlePath = "", targets = empty },
                "/api/workbuddy/always" => new { entries = empty },
                "/api/github/hosts" => new { supported = false, hosts = empty, selected = empty, defaultHost = "github.com" },
                string p when p.EndsWith("/hook", StringComparison.Ordinal) => new { installed = false, paths = empty, disabled = true },
                _ => null
            };
            if (disabled != null)
            {
                await ctx.Response.WriteAsJsonAsync(disabled);
                return;
            }
        }
        if (Off.Any(prefix => path.StartsWithSegments(prefix)))
        {
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            await ctx.Response.WriteAsJsonAsync(new { error = "安比副屏助手未启用此功能" });
            return;
        }
        await next();
    }
}
