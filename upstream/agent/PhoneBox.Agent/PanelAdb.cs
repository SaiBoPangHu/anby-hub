using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;

namespace PhoneBox.Agent;

/// <summary>
/// The panel invokes only its own platform-tools files. Inspect the local
/// listener before using the client: some adb clients would otherwise stop
/// another application's incompatible server on an ordinary "devices" call.
/// </summary>
internal static class PanelAdb
{
    private static readonly string Folder = Path.Combine(AppPaths.Installation ?? AppContext.BaseDirectory,
        "Runtime", "platform-tools");
    private static readonly string Adb = Path.Combine(Folder, "adb.exe");
    private static readonly (string File, string Expected)[] Files =
    [
        (Adb, "BAE5CE98846B19CAA74A34900850CAA8B21D01976932B2AD83BAEB5DE5651AEE"),
        (Path.Combine(Folder, "AdbWinApi.dll"), "ED20ABFB8B423029A2278D3947C1A1235774AFD1B0E0E08405591E6F1D237A49"),
        (Path.Combine(Folder, "AdbWinUsbApi.dll"), "AC658211AC7991CE581F4F2EFFF86358ABDCA8EB1BC0F38D7686CBF4215F7C1F")
    ];
    private static readonly Lock Gate = new();
    private static (long Length, long WriteTime)[]? _checked;
    private static bool _verified;

    private static (int Pid, long Started, string Path, long Size, long Modified)? _server;
    private static bool _compatible;
    internal static volatile bool Conflict;

    internal static bool StillValid(string path) =>
        string.Equals(path, Adb, StringComparison.OrdinalIgnoreCase) && FindVerifiedAdb() is not null;

    internal static bool CanShareServer()
    {
        lock (Gate)
        {
            try
            {
                var endpoint = AdbReverse.AdbServerEndpoint();
                if (endpoint is null || !OperatingSystem.IsWindows()) return false;
                bool v6 = endpoint.Address.Equals(IPAddress.IPv6Loopback);
                var table = ListeningPorts.ReadTcpTable(v6 ? ListeningPorts.AfInet6 : ListeningPorts.AfInet);
                if (table.Length < sizeof(int)) { Conflict = true; return false; }
                if (ListeningPorts.OwnerOf(table, v6, endpoint.Address, endpoint.Port) is not { } pid)
                {
                    _server = null;
                    Conflict = false;
                    return true;
                }
                using var owner = Process.GetProcessById(pid);
                if (!owner.ProcessName.Equals("adb", StringComparison.OrdinalIgnoreCase)
                    || owner.MainModule?.FileName is not { } path || !Path.IsPathFullyQualified(path)
                    || path.StartsWith(@"\\", StringComparison.Ordinal))
                {
                    Conflict = true;
                    return false;
                }
                var info = new FileInfo(path);
                var stamp = (pid, owner.StartTime.Ticks, path, info.Length, info.LastWriteTimeUtc.Ticks);
                if (!_server.HasValue || !_server.Value.Equals(stamp))
                {
                    // An identical Google binary is shareable from any installation.
                    // A matching filename alone says nothing about its version.
                    using var stream = File.OpenRead(path);
                    _compatible = Convert.ToHexString(SHA256.HashData(stream)) == Files[0].Expected;
                    _server = stamp;
                }
                Conflict = !_compatible;
                return _compatible;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException
                or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
            {
                _server = null;
                Conflict = true;
                return false;
            }
        }
    }

    internal static void Prepare(ProcessStartInfo psi)
    {
        if (!A35Profile.UsbEnabled || !StillValid(psi.FileName) || !CanShareServer())
            throw new IOException("本机 ADB 不可用或版本不兼容。");
        psi.Environment["ADB_MDNS_AUTO_CONNECT"] = "0";
        if (AppPaths.Deployed)
        {
            psi.Environment["TEMP"] = psi.Environment["TMP"] = AppPaths.AgentTemp;
            psi.WorkingDirectory = AppPaths.AgentTemp;
        }
    }

    internal static string? FindVerifiedAdb()
    {
        lock (Gate)
        {
            try
            {
                var stamps = new (long Length, long WriteTime)[Files.Length];
                for (var i = 0; i < Files.Length; i++)
                {
                    var info = new FileInfo(Files[i].File);
                    if (!info.Exists) { _checked = null; return null; }
                    stamps[i] = (info.Length, info.LastWriteTimeUtc.Ticks);
                }
                if (_checked is null || !_checked.SequenceEqual(stamps))
                {
                    _verified = Files.All(file =>
                    {
                        using var stream = File.OpenRead(file.File);
                        return Convert.ToHexString(SHA256.HashData(stream)) == file.Expected;
                    });
                    _checked = stamps;
                }
                return _verified ? Adb : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
            {
                _checked = null;
                return null;
            }
        }
    }
}
