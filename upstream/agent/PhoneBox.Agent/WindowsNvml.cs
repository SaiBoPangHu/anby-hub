#if WINDOWS
using System.Runtime.InteropServices;
using System.Text;

namespace PhoneBox.Agent;

// One instance belongs to the NVIDIA sampling loop for the duration of a visible session.
// No SDK, app-local copy of nvml.dll, write operations or driver setting changes.
internal sealed class WindowsNvml : IDisposable
{
    // NVML uses C unsigned int and unsigned long long even on Windows. The v2 memory
    // request excludes firmware reservations from 'used', matching modern nvidia-smi.
    [StructLayout(LayoutKind.Sequential)]
    private struct Usage { internal uint Gpu, Memory; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Memory { internal uint Version; internal ulong Total, Reserved, Free, Used; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Temperature { internal uint Version, Sensor; internal int Degrees; }

    private delegate int Session();
    private delegate int GetCount(out uint count);
    private delegate int GetDevice(uint index, out nint device);
    private delegate int GetName(nint device, [Out] byte[] buffer, uint size);
    private delegate int GetDriver([Out] byte[] buffer, uint size);
    private delegate int ReadUsage(nint device, out Usage usage);
    private delegate int ReadMemory(nint device, ref Memory memory);
    private delegate int ReadTemp(nint device, ref Temperature temperature);
    private delegate int ReadValue(nint device, out uint value);
    private delegate int ReadClock(nint device, uint type, out uint mhz);

    private nint _module;
    private readonly Session _shutdown;
    private bool _initialized;
    private readonly GetCount _count;
    private readonly ReadUsage _usage;
    private readonly ReadTemp _temp;
    private readonly ReadMemory _memory;
    private readonly ReadValue _power, _limit, _fan;
    private readonly ReadClock _clock;
    private readonly List<(nint Handle, string Name)> _cards = [];
    private readonly string? _driver;
    private GpuInfo[]? _previous;
    private long _detailDue;

    private WindowsNvml(nint module)
    {
        _module = module;
        T Api<T>(string name) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(module, name));
        _shutdown = Api<Session>("nvmlShutdown");
        _count = Api<GetCount>("nvmlDeviceGetCount_v2");
        _usage = Api<ReadUsage>("nvmlDeviceGetUtilizationRates");
        _temp = Api<ReadTemp>("nvmlDeviceGetTemperatureV");
        _memory = Api<ReadMemory>("nvmlDeviceGetMemoryInfo_v2");
        _power = Api<ReadValue>("nvmlDeviceGetPowerUsage");
        _limit = Api<ReadValue>("nvmlDeviceGetPowerManagementLimit");
        _fan = Api<ReadValue>("nvmlDeviceGetFanSpeed");
        _clock = Api<ReadClock>("nvmlDeviceGetClockInfo");
        var getDriver = Api<GetDriver>("nvmlSystemGetDriverVersion");
        var getName = Api<GetName>("nvmlDeviceGetName");
        var getDevice = Api<GetDevice>("nvmlDeviceGetHandleByIndex_v2");
        Check(Api<Session>("nvmlInit_v2")());
        _initialized = true;
        try
        {
            Check(_count(out var count));
            if (count is 0 or > 128) throw new InvalidOperationException("No usable NVML devices.");
            var buffer = new byte[256];
            if (getDriver(buffer, (uint)buffer.Length) == 0) _driver = Decode(buffer);
            for (uint i = 0; i < count; i++)
            {
                Check(getDevice(i, out var device));
                Check(getName(device, buffer, (uint)buffer.Length));
                var name = Decode(buffer);
                if (device == 0 || name.Length == 0) throw new InvalidOperationException("Invalid NVML device.");
                _cards.Add((device, name));
            }
        }
        catch
        {
            _shutdown();
            throw;
        }
    }

    private static string Decode(byte[] buffer) =>
        Encoding.UTF8.GetString(buffer, 0, Math.Max(0, Array.IndexOf(buffer, (byte)0))).Trim();

    private static void Check(int code)
    {
        if (code != 0) throw new InvalidOperationException($"NVML returned {code}.");
    }

    internal static WindowsNvml? Open()
    {
        // Use only the 64-bit driver installed by Windows. Older drivers without the
        // versioned API, or a different installation path, retain the CLI fallback.
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64) return null;
        var dll = Path.Combine(Environment.SystemDirectory, "nvml.dll");
        if (!Path.IsPathFullyQualified(dll) || !NativeLibrary.TryLoad(dll, typeof(WindowsNvml).Assembly,
            DllImportSearchPath.System32, out var module)) return null;
        try { return new WindowsNvml(module); }
        catch { NativeLibrary.Free(module); throw; }
    }

    internal GpuInfo[] Sample(bool dashboardOnly = false)
    {
        ObjectDisposedException.ThrowIf(!_initialized, this);
        Check(_count(out var count));
        if (count != _cards.Count) throw new InvalidOperationException("NVML adapter set changed.");
        // Temperature, utilization, power and VRAM are still read at the normal
        // cadence. A stock dashboard does not display fan, clocks or power limit.
        // Reuse these for up to five seconds, within this NVML session only.
        var now = Environment.TickCount64;
        var details = !dashboardOnly || _previous is null || now >= _detailDue;
        var result = new GpuInfo[_cards.Count];
        for (var i = 0; i < _cards.Count; i++)
        {
            var (device, name) = _cards[i];
            var temp = new Temperature { Version = (1u << 24) | (uint)Marshal.SizeOf<Temperature>() };
            var memory = new Memory { Version = (2u << 24) | (uint)Marshal.SizeOf<Memory>() };
            Check(_usage(device, out var usage));
            Check(_temp(device, ref temp));
            Check(_memory(device, ref memory));
            if (usage.Gpu > 100 || temp.Degrees is < -50 or > 160 || memory.Total == 0 || memory.Used > memory.Total)
                throw new InvalidOperationException("Invalid NVML sensor reading.");
            const double gib = 1024d * 1024 * 1024;
            double? watts = _power(device, out var power) == 0 ? power / 1000d : null;
            if (details)
                result[i] = new GpuInfo(name, usage.Gpu, temp.Degrees, watts,
                    _limit(device, out var limit) == 0 ? limit / 1000d : null,
                    memory.Used / gib, memory.Total / gib,
                    _fan(device, out var fan) == 0 ? fan : null,
                    _clock(device, 0, out var core) == 0 ? core : null,
                    Vendor: "nvidia", Source: "nvml",
                    MemClock: _clock(device, 2, out var mem) == 0 ? mem : null, Driver: _driver);
            else
                result[i] = _previous![i] with
                {
                    Util = usage.Gpu, Temp = temp.Degrees, Power = watts,
                    VramUsed = memory.Used / gib, VramTotal = memory.Total / gib
                };
        }
        if (details) _detailDue = now + 5000;
        _previous = result;
        return result;
    }

    public void Dispose()
    {
        if (!_initialized) return;
        _initialized = false;
        try { _shutdown(); }
        finally { NativeLibrary.Free(_module); _module = 0; }
    }
}
#endif
