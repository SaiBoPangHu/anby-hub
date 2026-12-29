using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Resources;
using System.Windows.Forms;

namespace PhoneBox.Agent;

/// <summary>System tray icon: status, settings, logs, start with Windows, quit.</summary>
public sealed class Tray : IHostedService
{
    private readonly string SettingsUrl;

    private readonly IHostApplicationLifetime _life;
    private readonly AdbReverse _adb;
    private readonly ConfigStore _config;
    private readonly UsbTrust? _trust;
    private readonly ILogger<Tray>? _log;
    private static readonly ResourceManager Strings = new("PhoneBox.Agent.TrayStrings", typeof(Tray).Assembly);
    private Thread? _thread;
    private ApplicationContext? _ctx;
    private Control? _invoker;
    private NotifyIcon? _icon;

    public Tray(IHostApplicationLifetime life, AdbReverse adb, AgentEndpoint endpoint, ConfigStore config, UsbTrust? trust = null,
        ILogger<Tray>? log = null)
    {
        _log = log;
        SettingsUrl = endpoint.SettingsUrl;
        _life = life;
        _adb = adb;
        _config = config;
        _trust = trust;
    }

    public Task StartAsync(CancellationToken ct)
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "tray" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct)
    {
        try { _invoker?.BeginInvoke(() => { if (_icon != null) _icon.Visible = false; _ctx?.ExitThread(); }); } catch { }
        return Task.CompletedTask;
    }

    private CultureInfo UiCulture() => Culture(_config);

    private static CultureInfo Culture(ConfigStore config) => config.Get().Display.Language switch
    {
        "auto" => CultureInfo.CurrentUICulture,
        "zh" => CultureInfo.GetCultureInfo("zh-Hans"),
        var language => CultureInfo.GetCultureInfo(language),
    };

    /// <summary>Says why the agent stops before it starts (#710): its port is taken, by <paramref name="program"/> when known, or reserved.</summary>
    public static void ShowPortProblem(ConfigStore config, int port, string? program, bool reserved)
    {
        var culture = Culture(config);
        var text = program is not null ? string.Format(culture, Text("portTaken", culture), port, program)
            : string.Format(culture, Text(reserved ? "portReserved" : "portTakenUnknown", culture), port);
        var options = culture.TextInfo.IsRightToLeft ? MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading : 0;
        Application.EnableVisualStyles();
        MessageBox.Show(text, AppPaths.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, options);
    }

    private static string Text(string key, CultureInfo culture) =>
        (Strings.GetString(key, culture) ?? throw new MissingManifestResourceException(key))
            .Replace("PhoneBox", AppPaths.ProductName, StringComparison.Ordinal).Replace("电话", "手机", StringComparison.Ordinal);

    // USB or Wi-Fi, like the settings badge (#1161)
    private string? Via() => A35Profile.LiveRoute(_adb);

    private string Tooltip(CultureInfo culture) =>
        Via() is null ? Waiting(culture, "tooltipWaiting") : Text("tooltipConnected", culture);

    private string Waiting(CultureInfo culture, string fallback) =>
        _adb.Unauthorized.Length > 0 ? "安比副屏助手 · 等待 USB 调试授权" :
        _adb.Untrusted.Length > 0 ? "安比副屏助手 · 等待信任设备" :
        AnbyDemand.Sleeping ? "安比副屏助手 · 低功耗待机" : Text(fallback, culture);

    private string Status(CultureInfo culture) => Via() switch
    {
        null => Waiting(culture, "disconnected"),
        "USB" => string.Format(culture, Text("connected", culture), "USB"),
        var via => string.Format(culture, Text("connected", culture), via),
    };

    private void Run()
    {
        // whatever a menu item or a timer here throws is logged, never the WinForms "Unhandled exception" dialog, whose
        // Quit button would end the agent; the items say what failed themselves where it matters
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => _log?.LogWarning("tray: {Msg}", e.Exception.Message);
        Application.EnableVisualStyles();
        // Invisible control used to marshal calls onto this UI thread (its handle is created here).
        var host = new Control();
        _ = host.Handle;
        _invoker = host;
        _ctx = new ApplicationContext();

        using var iconStream = AppPaths.Resource("phonebox.ico");
        var status = new ToolStripMenuItem { Enabled = false };
        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem($"{AppPaths.ProductName} v{AppPaths.ProductVersion}") { Enabled = false });
        menu.Items.Add(status);
        menu.Items.Add(new ToolStripSeparator());
        var settings = new ToolStripMenuItem("", null, (_, _) => OpenUrl(SettingsUrl)) { Font = new Font(menu.Font, FontStyle.Bold) };
        menu.Items.Add(settings);
        // cancelled while Windows is ending the session (no adb is started then, for at most a minute): nothing to show
        var openPanel = menu.Items.Add("", null, (_, _) => OpenUrl(SettingsUrl + "panel/"));
        var startup = new ToolStripMenuItem("开机启动", null, (_, _) => ToggleAutostart(UiCulture()))
        {
            Visible = AppPaths.Deployed
        };
        menu.Items.Add(startup);
        menu.Items.Add(new ToolStripSeparator());
        var editConfig = menu.Items.Add("", null, (_, _) => OpenInEditor(AppPaths.ConfigPath));
        var openLog = menu.Items.Add("", null, (_, _) => OpenInEditor(AppPaths.LogPath));
        menu.Items.Add(new ToolStripSeparator());
        var quit = menu.Items.Add("", null, (_, _) =>
        {
            try { _life.StopApplication(); }
            catch (Exception ex) { _log?.LogWarning("tray: quit: {Msg}", ex.Message); }
        });
        menu.Opening += (_, _) =>
        {
          try
          {
            var culture = UiCulture();
            menu.RightToLeft = culture.TextInfo.IsRightToLeft ? RightToLeft.Yes : RightToLeft.No;
            settings.Text = Text("settings", culture);
            openPanel.Text = "查看实时面板";
            if (AppPaths.Deployed)
            {
                try { startup.Checked = PanelStorage.Startup(); startup.Enabled = true; }
                catch { startup.Enabled = false; }
            }
            editConfig.Text = Text("editConfig", culture);
            openLog.Text = Text("openLog", culture);
            quit.Text = Text("quit", culture);
            status.Text = Status(culture);
            _icon!.Text = Tooltip(culture);
          }
          catch (Exception ex) { _log?.LogWarning("tray: menu: {Msg}", ex.Message); }
        };

        _icon = new NotifyIcon
        {
            Icon = iconStream is null ? SystemIcons.Application : new Icon(iconStream, 32, 32),
            Text = Tooltip(UiCulture()),
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => OpenUrl(SettingsUrl);
        _adb.StateChanged += () =>
        {
            try { host.BeginInvoke(() => _icon.Text = Tooltip(UiCulture())); } catch { }
        };
        // a USB phone that waits for Trust (UsbTrust): said once each time it is plugged in; a click opens the settings
        _icon.BalloonTipClicked += (_, _) => OpenUrl(SettingsUrl);
        void Waiting(string serial)
        {
            try
            {
                host.BeginInvoke(() =>
                {
                    var culture = UiCulture();
                    _icon.ShowBalloonTip(10_000, AppPaths.ProductName, string.Format(culture, Text("usbWaiting", culture), "手机"), ToolTipIcon.Warning);
                });
            }
            catch { }
        }
        if (_trust is not null)
        {
            _trust.Waiting += Waiting;
            // one that started waiting before this thread was up
            if (_trust.Pending.FirstOrDefault() is { } early) Waiting(early);
        }
        // a Wi-Fi phone coming or going raises no adb event: look again every few seconds (#1161)
        using var linkTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        linkTimer.Tick += (_, _) =>
        {
            try
            {
                var text = Tooltip(UiCulture());
                if (_icon.Text != text) _icon.Text = text;
            }
            catch (Exception ex) { _log?.LogDebug("tray: tooltip: {Msg}", ex.Message); }
        };
        linkTimer.Start();

        Application.Run(_ctx);
        _icon.Visible = false;
        _icon.Dispose();
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    /// <summary>
    /// Opens a file in Notepad. On a computer without Notepad (it is an optional Windows feature) the file is opened with
    /// the program Windows has for its type instead, which shows the "Open with" list when there is none.
    /// </summary>
    private static void OpenInEditor(string path)
    {
        try { Process.Start(new ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = true }); return; } catch { }
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }

    /// <summary>Adds/removes a Startup-folder shortcut (only when the user clicks the menu item).</summary>
    private static void ToggleAutostart(CultureInfo culture)
    {
        try
        {
            PanelStorage.Startup(!PanelStorage.Startup());
        }
        catch (Exception ex)
        {
            var options = culture.TextInfo.IsRightToLeft ? MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading : 0;
            MessageBox.Show(string.Format(culture, Text("autostartError", culture), ex.Message), AppPaths.ProductName,
                MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, options);
        }
    }
}

/// <summary>Windows has the tray icon above; the macOS menu bar icon lives in Unix/Tray.cs and Unix/MacMenuBar.cs.</summary>
public static class MenuBarHost
{
    public static bool TryRun(WebApplication app, string[] args, AgentEndpoint endpoint, string configDir) => false;
}
