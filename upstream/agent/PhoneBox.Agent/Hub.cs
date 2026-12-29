using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;
using AnbyHub;
using Forms = System.Windows.Forms;

namespace PhoneBox.Agent;

// The WinForms message pump belongs to Hub. Kestrel and the A96 workers have a
// separately cancellable lifetime. No HTTP server is required for pet-only use.
internal static class Hub
{
    internal sealed record Preferences(bool Pet = true, bool Panel = true, bool PetFrames = true,
        string? AiUsbSerial = null, ReminderOptions? Reminders = null);
    private static readonly ReminderOptions DefaultReminders = new();
    internal static ReminderOptions Reminders => Pref.Reminders ?? DefaultReminders;
    internal static void SaveReminders(ReminderOptions options)
    {
        if (options == Reminders) return;
        Save(Pref with { Reminders = options });
        Workbench.ConfigureReminders(options);
    }
    private sealed record LastPhone(string Route, string Page, long Tick);
    private static LastPhone? seen;
    private static readonly string Key = "AnbyHub.2." + WindowsIdentity.GetCurrent().User!.Value + "." + Process.GetCurrentProcess().SessionId;
    private static string PrefFile => Path.Combine(AppContext.BaseDirectory, "Data", "Hub.json");
    internal static volatile Preferences Pref = new();
    internal static volatile bool Ready;
    internal static string? LastError;
    internal static readonly AnbyFrameMonitor Frames = new();
    private static readonly CancellationTokenSource Ending = new();
    private static CancellationTokenSource? panelToken;
    private static Task? panelTask;
    private static Forms.Control ui = null!;
    private static Forms.NotifyIcon tray = null!;
    private static Center? center;
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int mode);
    internal static string Phone => Volatile.Read(ref seen) is { } x && Environment.TickCount64-x.Tick < 13000 && Ready
        ? $"{x.Route}  ·  {(x.Page=="控制" && AiLink.Mode != null ? "AI 工作台" : x.Page)}" : Ready ? "等待连接" : "未连接";
    internal static string PanelText => Ready ? "运行中" : panelTask is { IsCompleted:false } ?
        panelToken?.IsCancellationRequested == true ? "正在停止" : "正在启动" : Pref.Panel ? "启动失败" : "已停用";
    internal static void Report(string route,string page,bool clock) =>
        Volatile.Write(ref seen,new LastPhone(route,clock ? "时钟" : page switch { "a35-game"=>"游戏","a35-control"=>"控制",_=>"首页" },Environment.TickCount64));
    internal static object Status() => new
    {
        version=AppPaths.ProductVersion, pet=PetModule.Running, visible=PetModule.Visible,
        panel=Ready, phone=Phone, sleeping=AnbyDemand.Sleeping,
        petFrame=Frames.PetFrame, petReading=PetModule.LastFrameText,
        game=Frames.CurrentGame, panelDemand=Frames.PanelWanted, petDemand=Frames.PetWanted,
        sampleMs=AnbyActivity.SampleMs, aiPage=AiLink.Mode,
        aiSnapshots=AiLink.Sent, aiUnchanged=AiLink.Unchanged,
        alertScene=AiLink.Scene, alertsSent=AiLink.AlertsSent
    };
    internal static bool Startup(bool? set = null)
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", set.HasValue)
            ?? throw new IOException("无法读取登录启动项");
        var value = key.GetValue("AnbyHub") as string;
        var expected = $"\"{Environment.ProcessPath}\" --startup";
        if (value != null && !value.Equals(expected,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("启动项已指向其他位置");
        if (set is true) key.SetValue("AnbyHub",expected);
        if (set is false) key.DeleteValue("AnbyHub",false);
        return set ?? (value != null);
    }
    internal static void Log(string message)
    {
        try
        {
            var folder = Path.Combine(AppPaths.CacheRoot,"Logs","Application");
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder,"hub.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}{Environment.NewLine}");
        } catch { }
    }
    internal static void Fault(Exception ex)
    {
        LastError = ex.GetBaseException().Message;
        Log(ex.ToString());
    }
    private static void Save(Preferences next)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PrefFile)!);
        File.WriteAllText(PrefFile + ".new",JsonSerializer.Serialize(next));
        File.Move(PrefFile + ".new",PrefFile,true);
        Pref=next;
    }
    internal static void Post(Action action)
    {
        if (Ending.IsCancellationRequested) return;
        try { ui.BeginInvoke(action); } catch (InvalidOperationException) { }
    }
    private static void StartPanel()
    {
        if (panelTask is { IsCompleted:false } || Ending.IsCancellationRequested) return;
        panelToken?.Dispose();
        var cts = panelToken = new CancellationTokenSource();
        panelTask=Task.Factory.StartNew(() =>
        {
            try
            {
                AppRestart.Requested=false;
                Program.RunPanel(["--port","18765","--a35-headless"], cts.Token);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
            catch (Exception e) { Fault(e); }
            finally
            {
                Ready=false;
                AiLink.View(null);
                Frames.DetachPanel();
                Volatile.Write(ref seen,null);
                Log("副屏服务已停止");
            }
        },CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
        _=panelTask.ContinueWith(_=>Post(()=>
        {
            if (panelToken!=cts) return;
            if (Pref.Panel && (cts.IsCancellationRequested || AppRestart.Requested)) StartPanel();
            else if(Pref.Panel && !Ready) tray.ShowBalloonTip(4000,"副屏服务已停止","打开安比助手重试或查看日志。",Forms.ToolTipIcon.Warning);
        }),TaskScheduler.Default);
    }
    internal static void Command(string command)
    {
        try
        {
            switch(command)
            {
                case "--pet-on":
                    if(!PetModule.Running) PetModule.Start();
                    if(!Pref.Pet) Save(Pref with { Pet=true });
                    break;
                case "--pet-off":
                    Save(Pref with { Pet=false });
                    PetModule.Stop(); Frames.DetachPet(); break;
                case "--panel-on":
                    if(!Pref.Panel) Save(Pref with { Panel=true });
                    StartPanel(); break;
                case "--panel-off":
                    Save(Pref with { Panel=false });
                    AiLink.View(null);
                    panelToken?.Cancel(); break;
                case "--toggle-visible":
                    PetModule.ToggleVisible();
                    if(!PetModule.Visible) Frames.DetachPet();
                    break;
                case "--pet-settings": PetModule.OpenSettings(); break;
                case "--panel-settings":
                    if(Ready) Process.Start(new ProcessStartInfo("http://127.0.0.1:18765/"){UseShellExecute=true});
                    break;
                case "--frames":
                    Save(Pref with { PetFrames=!Pref.PetFrames });
                    if(!Pref.PetFrames) Frames.DetachPet();
                    break;
                case "--startup-toggle": Startup(!Startup()); break;
                case "--logs": Process.Start(new ProcessStartInfo(AppPaths.CacheRoot){UseShellExecute=true}); break;
                case "--stop": Ending.Cancel(); panelToken?.Cancel(); Forms.Application.ExitThread(); break;
                case "--show":
                case "--workbench":
                    if(center==null || center.IsDisposed)
                    {
                        center=new Center(tray.Icon!);
                        center.FormClosed+=(sender,_)=>{ if(ReferenceEquals(center,sender)) center=null; };
                    }
                    center.Show();
                    // A background launcher can supply SW_HIDE for the first native
                    // ShowWindow call. Honor this explicit user request on the first click.
                    if (!IsWindowVisible(center.Handle)) ShowWindow(center.Handle, 5 /* SW_SHOW */);
                    if(center.WindowState==Forms.FormWindowState.Minimized) center.WindowState=Forms.FormWindowState.Normal;
                    if(command=="--workbench") center.OpenWorkbench();
                    center.Activate();break;
                case "--close-center": center?.Close();break;
            }
            if(command!="--stop" && command!="--status")center?.UpdateState();
        }
        catch(Exception e){ Fault(e); tray.ShowBalloonTip(3500,"安比助手",e.GetBaseException().Message,Forms.ToolTipIcon.Warning); }
    }
    private static Forms.ContextMenuStrip BuildMenu()
    {
        var menu=new Forms.ContextMenuStrip();
        Forms.ToolStripItem Item(string label,string cmd) => menu.Items.Add(label,null,(_,_)=>Command(cmd));
        Item("打开控制中心","--show");
        Item("AI 工作台","--workbench");
        menu.Items.Add(new Forms.ToolStripSeparator());
        var show=Item("显示桌宠","--toggle-visible");
        var settings=Item("桌宠快捷面板","--pet-settings");
        var pet=menu.Items.Add("桌宠",null,(_,_)=>Command(PetModule.Running?"--pet-off":"--pet-on"));
        menu.Items.Add(new Forms.ToolStripSeparator());
        var details=Item("副屏详细设置","--panel-settings");
        var panel=menu.Items.Add("副屏",null,(_,_)=>Command(Pref.Panel && (Ready || panelTask is { IsCompleted:false })?"--panel-off":"--panel-on"));
        menu.Items.Add(new Forms.ToolStripSeparator());
        Item("退出全部","--stop");
        menu.Opening+=(_,_)=>{
            show.Text=PetModule.Visible?"隐藏桌宠":"显示桌宠";
            show.Enabled=settings.Enabled=PetModule.Running;
            pet.Text=PetModule.Running?"停用桌宠":"启用桌宠";
            details.Enabled=Ready;
            panel.Text=Pref.Panel && (Ready || panelTask is { IsCompleted:false })?"停用副屏":"启用副屏";
        };
        return menu;
    }
    // Command-line control remains local to this user's logon session, even
    // if the entire web / USB module is off. No general command execution.
    private static async Task Listen()
    {
        var token=Ending.Token;
        while(!token.IsCancellationRequested)
        {
            try
            {
                using var server=new NamedPipeServerStream(Key,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                using var limit=CancellationTokenSource.CreateLinkedTokenSource(token);
                limit.CancelAfter(3000);
                var buf=new byte[64];
                int len=await server.ReadAsync(buf,limit.Token).ConfigureAwait(false);
                string command=System.Text.Encoding.ASCII.GetString(buf,0,len);
                var done=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                Post(()=>{if(command!="--stop")Command(command);done.TrySetResult(JsonSerializer.Serialize(Status()));});
                string result=await done.Task.WaitAsync(limit.Token).ConfigureAwait(false);
                await server.WriteAsync(System.Text.Encoding.UTF8.GetBytes(result),limit.Token).ConfigureAwait(false);
                if(command=="--stop") Post(()=>Command(command));
            }
            catch(OperationCanceledException) { }
            catch(IOException) { }
            catch(Exception e){Fault(e); if(!token.IsCancellationRequested) await Task.Delay(1000).ConfigureAwait(false);}
        }
    }
    private static int Forward(string command)
    {
        if(command is "--startup" or "--no-browser") return 0;
        try
        {
            using var pipe=new NamedPipeClientStream(".",Key,PipeDirection.InOut,PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            pipe.Connect(3500);
            pipe.Write(System.Text.Encoding.ASCII.GetBytes(command));
            var bytes=new byte[4096];
            int length=pipe.ReadAsync(bytes).AsTask().WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            if(command=="--status")Console.WriteLine(System.Text.Encoding.UTF8.GetString(bytes,0,length));
            return length>0?0:3;
        }
        catch { return 3; }
    }
    [STAThread]
    public static int Main(string[] args)
    {
        if(PetModule.Dispatch(args) is int code) return code;
        var command=args.FirstOrDefault()??"--show";
        using var gate=new Mutex(true,@"Local\"+Key,out var first);
        if(!first) return Forward(command);
        if(command is not ("--startup" or "--show" or "--workbench" or "--no-browser")) return 2;
        try
        {
            AppPaths.EnsureLayout();
            if(File.Exists(PrefFile)) Pref=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(PrefFile))??new();
            else Save(Pref);
            Forms.Application.SetHighDpiMode(Forms.HighDpiMode.PerMonitorV2);
            Forms.Application.EnableVisualStyles();
            Forms.Application.SetCompatibleTextRenderingDefault(false);
            Forms.Application.ThreadException+=(_,e)=>Fault(e.Exception);
            using var dispatcher=new Forms.Control();
            ui=dispatcher; _=ui.Handle;
            using var iconStream=AppPaths.Resource("phonebox.ico")!;
            using var icon=new System.Drawing.Icon(iconStream,32,32);
            using var menu=BuildMenu();
            using var notify=new Forms.NotifyIcon{Icon=icon,Text="安比助手  ·  Anby Hub",ContextMenuStrip=menu,Visible=true};
            tray=notify;
            notify.DoubleClick+=(_,_)=>Command("--show");
            PetModule.TrayIcon=notify;
            PetModule.FrameProvider=()=>Pref.PetFrames ? Frames.ReadPet() : null;
            PetModule.StopRequested+=()=>Post(()=>Command("--pet-off"));
            Workbench.OpenRequested=()=>Post(()=>Command("--workbench"));
            Workbench.GameActive=()=>Frames.CurrentGame!=null;
            Workbench.Start();
            Workbench.ConfigureReminders(Reminders);
            Frames.StartAsync(Ending.Token).GetAwaiter().GetResult();
            _=Listen();
            Log($"启动 v{AppPaths.ProductVersion} · 桌宠 {Pref.Pet} · 副屏 {Pref.Panel}");
            if(Pref.Panel) Command("--panel-on");
            if(Pref.Pet) Command("--pet-on");
            if(command is "--show" or "--workbench") Command(command);
            Forms.Application.Run();
            Ending.Cancel();
            panelToken?.Cancel();
            PetModule.Stop();
            Workbench.Stop();
            tray.Visible=false;
            panelTask?.Wait(6500);
            Frames.StopAsync(CancellationToken.None).Wait(2000);
            Frames.Dispose();
            Log("正常退出");
            return 0;
        }
        catch(Exception e){ Fault(e);return 1; }
    }
}
