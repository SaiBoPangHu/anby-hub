using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace AnbyPhonePanel
{
    internal sealed class LaunchError : Exception
    {
        public readonly int Code;
        public LaunchError(int code, string message) : base(message) { Code = code; }
    }

    internal sealed class Maintenance
    {
        internal int Removed, Skipped;
        internal long Bytes;
        internal string Describe()
        {
            return String.Format("已清理 {0} 个文件，释放 {1:0.##} MB。", Removed, Bytes / 1048576.0) +
                (Skipped == 0 ? "" : "\n有 " + Skipped + " 项被占用或未通过路径检查，已跳过。") +
                "\n配置、设备记录、当前日志和其他未识别文件均保留。";
        }
    }

    internal static class CachePolicy
    {
        // Only these exact, flat directories are eligible. Never descend into a subdirectory or take
        // a runtime root from the environment, user settings, current directory, or command line.
        internal const long Limit = 500L * 1024 * 1024;
        private sealed class Rule
        {
            internal readonly string Relative;
            internal readonly Regex Name;
            internal readonly int Hours;
            internal readonly bool IsCache, IsLog;
            internal Rule(string relative, string name, int hours)
            {
                Relative = relative;
                Name = new Regex(@"\A(?:" + name + @")\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
                Hours = hours;
                IsCache = relative.StartsWith(@"Cache\", StringComparison.Ordinal);
                IsLog = relative.StartsWith(@"Logs\", StringComparison.Ordinal);
            }
        }

        private const string Key = @"anby-[a-z0-9][a-z0-9_-]{0,95}";
        private const string Image = @"\.(?:png|jpg|jpeg|webp|gif|bin)";
        private const string Archive = @"(?:\.log\.[1-9][0-9]{0,2}|-20[0-9]{2}-?[0-9]{2}-?[0-9]{2}\.log)";
        private static readonly Rule[] Rules =
        {
            new Rule(@"Cache\Weather", Key + @"\.(?:json|bin)", 24),
            new Rule(@"Cache\Media", Key + @"\.(?:json|mp3|m4a|ogg)|" + Key + Image, 168),
            new Rule(@"Cache\Images", Key + Image, 168),
            new Rule(@"Cache\Web", Key + @"\.(?:bin|json|cache|html|css|js)", 168),
            new Rule(@"Cache\Agent", @"iss-25544\.json(?:\.[0-9a-f]{32}\.tmp)?", 168),
            new Rule(@"Cache\Agent\game-covers", @"index\.json(?:\.tmp)?|[0-9]{1,19}\.jpg", 168),
            new Rule(@"Cache\Agent\radio-logos", @"[0-9a-f]{24}\.(?:bin|mime)(?:\.[0-9a-f]{8}\.tmp)?", 168),
            new Rule(@"Cache\Agent\photos-cache", @"[0-9a-f]{20}-[0-9a-f]{1,16}-[0-9a-f]{1,16}\.jpg(?:\.[0-9a-f]{8}\.tmp)?", 168),
            new Rule(@"Logs\Application", @"(?:agent|anby|launcher)" + Archive, 168),
            new Rule(@"Logs\Error", @"(?:agent|error|anby|launcher)" + Archive, 720),
            new Rule(@"Logs\USB", @"(?:usb|adb|anby)" + Archive, 72),
            new Rule(@"Temp", Key + @"\.(?:tmp|part)", 0),
            new Rule(@"Temp\Agent", Key + @"\.(?:tmp|part)|phonebox-photo-[0-9a-f]{32}\.jpg|tmp[0-9a-f]{1,8}\.tmp", 0)
        };

        private sealed class Candidate
        {
            internal string Path = "";
            internal long Bytes;
            internal DateTime Time;
            internal bool Expired, ManagedCache;
        }

        // The running Agent has no API for touching Temp, runtime extraction or even expired logs.
        // The storage card and its confirmation dialog count only files eligible for online cleanup.
        internal static long MeasureContent(string root)
        {
            return Sweep(root, true, DateTime.UtcNow, Limit, true, true).Bytes;
        }

        internal static Maintenance CleanContent(string root)
        {
            return Sweep(root, true, DateTime.UtcNow, Limit, true);
        }

#if !NET10_0_OR_GREATER
        internal static Maintenance Maintain(bool manual)
        {
            return Sweep(Launcher.CacheRoot, manual, DateTime.UtcNow, Limit);
        }
#endif

#if VERIFY
        internal static Maintenance Test(string testRoot, bool manual, DateTime now, long max)
        {
            return Sweep(testRoot, manual, now, max);
        }
#endif

        private static Maintenance Sweep(string root, bool manual, DateTime now, long max, bool cacheOnly = false, bool dryRun = false)
        {
            var result = new Maintenance();
            using (var dirs = new LockedTree(root))
            {
                if (!dirs.Open(root, !manual)) return result;
                if (!manual)
                {
                    // Needed before the Agent starts. Unsafe redirection here must prevent launch.
                    dirs.Open(Path.Combine(root, @"Temp\Agent"), true);
                    dirs.Open(Path.Combine(root, @"Cache\DotNet"), true);
                    dirs.Open(Path.Combine(root, @"Logs\Application"), true);
                }
                var candidates = new List<Candidate>();
                long bytes = 0;
                foreach (var rule in Rules)
                {
                    if (cacheOnly && (!rule.IsCache || rule.IsLog)) continue;
                    string folder = Path.Combine(root, rule.Relative);
                    try
                    {
                        if (!dirs.Open(folder, false)) continue;
                        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly))
                        {
                            if (!rule.Name.IsMatch(Path.GetFileName(file))) continue;
                            // Staging files may be open for a later atomic rename by a running worker.
                            if (cacheOnly && file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                            var item = new FileInfo(file);
                            if (!item.Exists || !LockedTree.Regular(item.Attributes)) { result.Skipped++; continue; }
                            var entry = new Candidate {
                                Path = file, Bytes = item.Length, Time = item.LastWriteTimeUtc,
                                Expired = (manual && !rule.IsLog) || item.LastWriteTimeUtc <= now.AddHours(-rule.Hours),
                                ManagedCache = rule.IsCache
                            };
                            if (entry.ManagedCache) bytes += entry.Bytes;
                            candidates.Add(entry);
                        }
                    }
                    catch (LaunchError) { if (!manual) throw; result.Skipped++; }
                    catch (IOException) { result.Skipped++; }
                    catch (UnauthorizedAccessException) { result.Skipped++; }
                }
                // Expire by category first, then evict remaining known cache entries oldest first.
                // Count neither the runtime's extraction directory nor unrecognised user files.
                candidates.Sort(delegate(Candidate x, Candidate y)
                {
                    int order = y.Expired.CompareTo(x.Expired);
                    return order != 0 ? order : x.Time.CompareTo(y.Time);
                });
                foreach (var entry in candidates)
                {
                    if (!entry.Expired && (!entry.ManagedCache || bytes <= max)) continue;
                    if (dryRun)
                    {
                        if (LockedTree.Measurable(entry.Path)) result.Bytes += entry.Bytes;
                        continue;
                    }
                    if (!LockedTree.Remove(entry.Path, entry.Time, entry.Bytes)) { result.Skipped++; continue; }
                    if (entry.ManagedCache) bytes -= entry.Bytes;
                    result.Removed++;
                    result.Bytes += entry.Bytes;
                }
            }
            return result;
        }
    }

    // Pin every existing ancestor against replacement. Open files without following links and delete
    // by the already checked handle only. No recursive removal, wildcards for deletion or ACL changes.
    internal sealed class LockedTree : IDisposable
    {
        private const uint ReadAttributes = 0x80, Delete = 0x10000, OpenExisting = 3;
        private const uint OpenLink = 0x00200000, DirectoryHandle = 0x02000000;
        private readonly string root;
        private readonly Dictionary<string, SafeFileHandle> locks =
            new Dictionary<string, SafeFileHandle>(StringComparer.OrdinalIgnoreCase);

        [StructLayout(LayoutKind.Sequential)]
        private struct Information
        {
            internal FileAttributes Attributes;
            internal System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
            internal uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string path, uint access, FileShare share, IntPtr security,
            uint disposition, uint attributes, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out Information info);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle handle, StringBuilder name, uint size, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int kind, ref int data, uint size);

        internal LockedTree(string path) { root = Path.GetFullPath(path); }

        internal bool Open(string path, bool create)
        {
            path = Path.GetFullPath(path);
            if (!String.Equals(path, root, StringComparison.OrdinalIgnoreCase) &&
                !path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) throw UnsafePath();
            string here = Path.GetPathRoot(path) ?? "";
            if (here.Length == 0) throw UnsafePath();
            foreach (string name in path.Substring(here.Length).Split('\\'))
            {
                here = Path.Combine(here, name);
                if (locks.ContainsKey(here)) continue;
                SafeFileHandle handle = OpenFolder(here);
                if (handle.IsInvalid)
                {
                    int error = Marshal.GetLastWin32Error();
                    handle.Dispose();
                    if (error != 2 && error != 3) throw UnsafePath();
                    if (!create) return false;
                    Directory.CreateDirectory(here);
                    handle = OpenFolder(here);
                }
                Information info;
                if (handle.IsInvalid || !GetFileInformationByHandle(handle, out info) ||
                    (info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != FileAttributes.Directory ||
                    !Matches(handle, here))
                {
                    handle.Dispose();
                    throw UnsafePath();
                }
                locks.Add(here, handle);
            }
            return true;
        }

        private static SafeFileHandle OpenFolder(string path)
        {
            return CreateFile(path, ReadAttributes, FileShare.ReadWrite, IntPtr.Zero, OpenExisting,
                OpenLink | DirectoryHandle, IntPtr.Zero);
        }

        private static LaunchError UnsafePath()
        {
            return new LaunchError(5, "缓存路径中存在链接、权限限制或异常目录，已停止操作。");
        }

        private static bool Matches(SafeFileHandle handle, string path)
        {
            var actual = new StringBuilder(1024);
            uint n = GetFinalPathNameByHandle(handle, actual, (uint)actual.Capacity, 0);
            return n > 0 && n < actual.Capacity && String.Equals(actual.ToString(), @"\\?\" + path, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool Regular(FileAttributes attr)
        {
            return (attr & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.ReadOnly |
                FileAttributes.System | FileAttributes.Hidden | FileAttributes.Offline)) == 0;
        }

        internal static bool Measurable(string path)
        {
            using (var file = CreateFile(path, ReadAttributes, FileShare.None, IntPtr.Zero,
                OpenExisting, OpenLink, IntPtr.Zero))
            {
                Information info;
                return !file.IsInvalid && GetFileInformationByHandle(file, out info) && Regular(info.Attributes)
                    && info.Links == 1 && Matches(file, path);
            }
        }

        internal static bool Remove(string path, DateTime written, long bytes)
        {
            using (var file = CreateFile(path, ReadAttributes | Delete, FileShare.None, IntPtr.Zero,
                OpenExisting, OpenLink, IntPtr.Zero))
            {
                Information info;
                if (file.IsInvalid || !GetFileInformationByHandle(file, out info) || !Regular(info.Attributes)
                    || info.Links != 1 || !Matches(file, path)) return false;
                long size = ((long)info.SizeHigh << 32) | info.SizeLow;
                long time = ((long)info.Written.dwHighDateTime << 32) | (uint)info.Written.dwLowDateTime;
                if (size != bytes || time != written.ToFileTimeUtc()) return false;
                int delete = 1;
                return SetFileInformationByHandle(file, 4 /* FileDispositionInfo */, ref delete, 4);
            }
        }

        public void Dispose() { foreach (var handle in locks.Values) handle.Dispose(); }
    }
}
