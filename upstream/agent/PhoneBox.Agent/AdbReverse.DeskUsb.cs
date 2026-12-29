namespace PhoneBox.Agent;

public sealed partial class AdbReverse
{
    // Accessed under the existing round lock. A null value means present. A successful list
    // that no longer contains the serial starts the grace period, with no timer or extra poll.
    private readonly Dictionary<string, long?> _deskHandled = new(StringComparer.Ordinal);
    private readonly HashSet<string> _deskPendingProvider = new(StringComparer.Ordinal);

    private void ObserveDeskUsb((string Serial, string State)[] entries, int exitSeconds)
    {
        if (_deskHandled.Count == 0) return;
        var now = Clock();
        // A one-second phone countdown must not leave the panel closed on a quick reconnect.
        var detachMs = Math.Clamp(exitSeconds, 1, 2) * 1000;
        // .NET allows overwriting a value or removing an entry while enumerating a Dictionary.
        foreach (var (serial, missingSince) in _deskHandled)
        {
            if (missingSince.HasValue && now - missingSince.Value >= detachMs)
            {
                _deskHandled.Remove(serial);
                continue;
            }
            // An "offline" or "unauthorized" transition is still the same physical attachment.
            var present = false;
            foreach (var entry in entries)
                if (entry.Serial == serial) { present = true; break; }
            if (present && missingSince.HasValue) _deskHandled[serial] = null;
            if (!present && !missingSince.HasValue) _deskHandled[serial] = now;
        }
    }

    // This path never runs the upstream standby, keyguard, or system settings helpers.
    // Require a ready local tunnel for a trusted, selected USB phone. ColorOS can withhold
    // the provider's first response until the activity starts, so allow that case only for
    // a previously authenticated phone whose package still owns the USB provider.
    private async Task OpenDeskUsbAsync(string device, string adb, CancellationToken ct)
    {
        if (usb is null || usb.IsSerialBlocked(device)) return;
        var settings = cfg.Get();
        if (!UsbTrust.IsTrusted(settings, device) || !settings.UsesUsbDevice(device)) return;
        if (!settings.Display.DeskUsbOpen || settings.Display.OpenOnConnect ||
            settings.Display.FollowComputerLock || settings.WindowsSession.Follow)
        {
            _deskHandled[device] = null;
            return;
        }
        if (!usb.HasKey(device) &&
            !(_deskPendingProvider.Contains(device) && usb.KnownSerials.Contains(device, StringComparer.Ordinal))) return;

        // A late or ambiguous reply to "am start" must never bring the panel back over
        // another app after the user has deliberately left it on this cable.
        _deskHandled[device] = null;
        try
        {
            var model = await Adb(adb, ["-s", device, "shell", "getprop", "ro.product.model"], ct);
            if (!string.Equals(model.Trim(), "PHA120", StringComparison.OrdinalIgnoreCase)) return;
            bool Allowed()
            {
                var current = cfg.Get();
                return !_stopping && current.Display.DeskUsbOpen && !usb.IsSerialBlocked(device) &&
                    UsbTrust.IsTrusted(current, device) && current.UsesUsbDevice(device);
            }
            if (!Allowed()) return;
            if (settings.Display.DeskUsbWake)
            {
                try { await Adb(adb, ["-s", device, "shell", "input", "keyevent", "KEYCODE_WAKEUP"], ct); }
                catch (Exception ex) when (ex is IOException or TimeoutException)
                {
                    log.LogInformation("A96 未响应唤醒请求，仍尝试打开副屏助手。");
                }
                if (!Allowed()) return;
            }
            var result = await Adb(adb, ["-s", device, "shell", "am", "start", "-n", PanelActivity], ct);
            if (result.Contains("Error:", StringComparison.OrdinalIgnoreCase) ||
                result.Contains("Exception", StringComparison.OrdinalIgnoreCase))
                log.LogWarning("A96 拒绝自动启动，请解锁后手动打开副屏助手。");
            else log.LogInformation("A96 已接入 USB，已请求打开副屏助手。");
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            log.LogWarning("A96 的 USB 启动请求未完成，请在手机上手动打开副屏助手。");
        }
    }
}
