namespace PhoneBox.Agent;

/// <summary>Only the focused executable is classified. No process scan, directory watcher or network lookup.</summary>
internal static class AnbyGames
{
    internal const string Id = "a35-auto-game";
    private const string Library = @"\steamapps\common\";
    private const StringComparison CI = StringComparison.OrdinalIgnoreCase;

    private static readonly HashSet<string> SkipFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "wallpaper_engine", "Wallpaper Engine", "Steamworks Shared", "Steam Controller Configs",
        "_CommonRedist", "Redist", "DXRedist", "VCRedist", "ModTools", "LaunchUtils", "EasyAntiCheat", "BattlEye"
    };
    private static readonly HashSet<string> Helpers = new(StringComparer.OrdinalIgnoreCase)
    {
        "steam", "steamwebhelper", "gameoverlayui", "gameoverlayui64", "EpicWebHelper",
        "crashpad_handler", "createdump", "CheckEnv", "8za_v2", "DXSETUP", "setup", "uninstall",
        "dotNetFx40_Full_x86_x64", "dbxMotionPanel", "gaijin_downloader", "launcher", "mkxp-console",
        "TerrariaServer", "easyanticheat", "easyanticheat_eos", "BEService"
    };
    private static bool SteamClient(string file, string name)
    {
        int start = file.IndexOf(Library, CI);
        if (start < 0) return false;
        var parts = file[(start + Library.Length)..].Split('\\');
        if (parts.Length < 2 || parts.Any(p => p.Length == 0 || p is "." or ".." || SkipFolders.Contains(p))) return false;
        if (parts.Contains("jre", StringComparer.OrdinalIgnoreCase))
            return name.Equals("java", CI) || name.Equals("javaw", CI);
        return !Helpers.Contains(name) && !name.StartsWith("UnityCrashHandler", CI)
            && !name.StartsWith("CrashReporter", CI) && !name.StartsWith("CrashSender", CI)
            && !name.StartsWith("CrashReportClient", CI) && !name.StartsWith("unins0", CI)
            && !name.StartsWith("dotNetFx", CI) && !name.StartsWith("vcredist", CI)
            && !name.Contains("_dedicated_server", CI);
    }

    private static string Stem(string name) => name.EndsWith(".exe", CI) ? name[..^4] : name;
    internal static bool Matches(string? process, string? image, string[] extra)
    {
        if (string.IsNullOrWhiteSpace(process)) return false;
        var name = Stem(process);
        if (name.Equals("wallpaper32", CI) || name.Equals("wallpaper64", CI) || name.Equals("wallpaper_engine", CI)) return false;
        if (!string.IsNullOrEmpty(image))
        {
            var file = image.Replace('/', '\\');
            if (file.StartsWith(@"\\?\", CI)) file = file[4..];
            if (!file.EndsWith(".exe", CI) || !Stem(file[(file.LastIndexOf('\\') + 1)..]).Equals(name, CI)) return false;
            if (file.Contains(Library, CI)) return SteamClient(file, name);
        }
        // Keep the control center's list available for titles installed elsewhere.
        return extra.Any(item => Stem(item.Trim()).Equals(name, CI));
    }
}
