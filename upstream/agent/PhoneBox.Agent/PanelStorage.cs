#if WINDOWS
using AnbyPhonePanel;
using System.Runtime.InteropServices;
#endif

namespace PhoneBox.Agent;

/// <summary>Mapped behind the local settings-page gate. Never return private paths or file names.</summary>
internal static class PanelStorage
{
    internal static void Map(WebApplication app)
    {
#if WINDOWS
        app.MapGet("/api/anby/storage", () => Guard(Measure));
        app.MapPost("/api/anby/clean", (HttpContext ctx) =>
            ctx.Request.Headers["X-Anby-Action"] == "clean" ? Guard(Clean) : Results.StatusCode(403));
        app.MapGet("/api/anby/startup", () => Guard(() => Results.Json(new { enabled = Startup() })));
        app.MapPost("/api/anby/startup", (HttpContext ctx, StartupRequest request) =>
        {
            if (ctx.Request.Headers["X-Anby-Action"] != "startup") return Results.StatusCode(403);
            if (request.Enabled is not bool enabled) return Results.BadRequest();
            return Guard(() => Results.Json(new { enabled = Startup(enabled) }));
        });
#endif
    }

#if WINDOWS
    internal sealed record StartupRequest(bool? Enabled);
    private static readonly object DiskGate = new(), ShortcutGate = new();
    private static readonly string[] Packages = ["App", "Android", "Resources", "Modules", "Runtime", "Tools"];
    private static readonly string[] RootFiles = ["AnbyHub.exe", "使用说明.txt", "SHA256SUMS.txt"];

    private static IResult Guard(Func<IResult> action)
    {
        try { return action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or
            LaunchError or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            return Results.Json(new { error = "操作未完成，请检查安装位置、路径链接与当前用户权限。" }, statusCode: 409);
        }
    }

    // Never interpret a development config or an arbitrary environment override as a cache tree.
    private static bool Managed(out string root, out string cache)
    {
        root = AppPaths.Installation ?? "";
        cache = AppPaths.CacheRoot;
        if (!AppPaths.Deployed || root.Length == 0) return false;
        return string.Equals(cache, Path.Combine(root, "LocalCache"), StringComparison.OrdinalIgnoreCase);
    }

    private static IResult Measure()
    {
        if (!Managed(out var root, out var cache)) return Results.Json(new { app = 0L, backup = 0L, cache = 0L, logs = 0L });
        lock (DiskGate)
        {
            long app = 0;
            // Count shipped assets and tools without enumerating the private Data directory.
            using (var dirs = new LockedTree(root))
            {
                if (dirs.Open(root, false))
                {
                    foreach (var name in RootFiles)
                    {
                        var info = new FileInfo(Path.Combine(root, name));
                        if (info.Exists && !info.Attributes.HasFlag(FileAttributes.ReparsePoint)) app += info.Length;
                    }
                }
            }
            foreach (string name in Packages) app += FolderBytes(Path.Combine(root, name));
            return Results.Json(new
            {
                app,
                backup = FolderBytes(Path.Combine(root, "Backup")),
                cache = CachePolicy.MeasureContent(cache),
                logs = FolderBytes(Path.Combine(cache, "Logs")) + FolderBytes(Path.Combine(cache, "Diagnostics"))
            });
        }
    }

    // Only metadata is read. Do not enter a linked directory, even if swapped during enumeration.
    private static long FolderBytes(string folder, int depth = 0)
    {
        if (depth >= 32) return 0;
        long bytes = 0;
        try
        {
            using var dirs = new LockedTree(folder);
            if (!dirs.Open(folder, false)) return 0;
            foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions
            {
                RecurseSubdirectories = false, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint
            }))
            {
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                if (entry is DirectoryInfo) bytes += FolderBytes(entry.FullName, depth + 1);
                else if (entry is FileInfo file) bytes += file.Length;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or LaunchError) { }
        return bytes;
    }

    private static IResult Clean()
    {
        if (!Managed(out _, out var cache)) return Results.Json(new { removed = 0, bytes = 0L, skipped = 0 });
        lock (DiskGate)
        {
            var result = CachePolicy.CleanContent(cache);
            return Results.Json(new { removed = result.Removed, bytes = result.Bytes, skipped = result.Skipped });
        }
    }

    internal static bool Startup(bool? requested = null) => Hub.Startup(requested);
#endif
}
