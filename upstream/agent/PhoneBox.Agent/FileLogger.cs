namespace PhoneBox.Agent;

/// <summary>A bounded application log and its preceding segment. Device identifiers stay out of both.</summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    public static readonly string LogPath = AppPaths.LogPath;

    private readonly StreamWriter _writer;
    private const long SegmentLimit = 2 * 1024 * 1024;
    private readonly Lock _lock = new();
    private bool _disposed;
    // stack traces already written, by the exception's type and the frame it was thrown from: the host logs one failure
    // two or three times in a row, and an error that repeats (a request failing each time) is traced once per run (#1008)
    private readonly HashSet<string> _traced = [];
    private const int MaxTraced = 64;

    public FileLoggerProvider() : this(LogPath) { }

    internal FileLoggerProvider(string logPath) : this(Open(logPath)) { }

    internal FileLoggerProvider(Stream log) => _writer = new StreamWriter(log) { AutoFlush = true };

    private static FileStream Open(string logPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
        var file = new FileStream(logPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
        file.Seek(0, SeekOrigin.End);
        return file;
    }

    public ILogger CreateLogger(string category) => new FileLogger(this, category);

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            try { _writer.Dispose(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// A line that can't be written (a full disk) is lost and nothing else: the logging infrastructure hands a provider's
    /// exception on to whoever logged, so the request or the background service that only wanted to say something would fail.
    /// </summary>
    private void Write(string line)
    {
        lock (_lock)
        {
            if (_disposed) return;
            try
            {
                if (_writer.BaseStream is FileStream file && file.Length >= SegmentLimit)
                {
                    // AutoFlush has already committed the previous line. Keep the
                    // active file open so a locked archive can't strand the writer.
                    try { File.Copy(file.Name, file.Name + ".1", overwrite: true); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                    file.SetLength(0);
                    file.Position = 0;
                }
                _writer.WriteLine(line);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// What a line says about its exception: the type and message, and from Error up the stack trace too (the failed
    /// background service in #1008 left only its message), once per type and throwing frame and for at most
    /// <see cref="MaxTraced"/> of them, so a repeating error cannot fill the log with traces.
    /// </summary>
    internal string Describe(LogLevel level, Exception ex)
    {
        var brief = $"{ex.GetType().Name}: {ex.Message}";
        if (level < LogLevel.Error) return brief;
        var key = ex.GetType().FullName + " " + (ex.StackTrace ?? "").Split('\n', 2)[0];
        lock (_lock)
        {
            if (_traced.Contains(key)) return brief + " (stack trace logged before)";
            if (_traced.Count >= MaxTraced) return brief;
            _traced.Add(key);
        }
        return ex.ToString();
    }

    private sealed class FileLogger(FileLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel level) =>
            level >= (category.StartsWith("Microsoft", StringComparison.Ordinal) ? LogLevel.Warning : LogLevel.Information);

        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> fmt)
        {
            if (!IsEnabled(level)) return;
            var cat = category[(category.LastIndexOf('.') + 1)..];
            var text = fmt(state, ex);
            var transport = cat.StartsWith("Adb", StringComparison.Ordinal)
                || cat is "UsbTrust" or "PhoneMic" or "UsbLink" or "WindowsSession";
            if (state is IEnumerable<KeyValuePair<string, object?>> fields)
            {
                foreach (var (key, value) in fields)
                {
                    if (key is not ("Serial" or "Serials" or "Device" or "DeviceId" or "HwSerial")) continue;
                    if (value is string { Length: > 0 } deviceValue) text = text.Replace(deviceValue, "[设备]", StringComparison.Ordinal);
                }
            }
            var detail = ex is null ? "" : " | " + (transport ? ex.GetType().Name : owner.Describe(level, ex));
            owner.Write($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level.ToString()[..4].ToLowerInvariant()} {cat}: {text}{detail}");
        }
    }
}
