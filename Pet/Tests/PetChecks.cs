using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Drawing;
using System.Threading;
using System.Linq;
using System.Windows.Forms;
using AnbyHub;
using AnbyPet;

internal static class PetChecks
{
    static void Check(bool success, string name)
    {
        if (!success) throw new Exception(name);
        Console.WriteLine("PASS " + name);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0) return VerifyQuotaTimeout.Main(args);
        Check(PetModule.Dispatch(new[] { "--startup" }) == null && !PetModule.Running && !PetModule.Visible,
            "normal entry does not start UI from worker");
        Check(typeof(PetChecks).Assembly.GetManifestResourceNames().Length == 40, "all 40 original assets");
        const string sample = """
        {"type":"event_msg","timestamp":"2026-11-30T16:48:47Z","payload":{"type":"token_count","rate_limits":{"primary":{"used_percent":20,"window_minutes":300}}}}
        """;
        var lines = Encoding.UTF8.GetBytes("\ufeff" + sample + "\n" + new string('X', 8192) + "\n" + sample.Replace(":20,", ":34.5,") + "\n");
        var latest = CodexSnapshots.ScanTail(lines, CancellationToken.None);
        Check(latest?.Windows[0].RemainingPercent == 65.5, "newest UTF-8 fallback");
        Check(CodexSnapshots.ScanTail(Encoding.UTF8.GetBytes("\ufeff" + sample), CancellationToken.None)?.Windows[0].RemainingPercent == 80.0, "BOM and missing final newline");
        Check(CodexSnapshots.ScanTail(lines, new CancellationToken(true)) == null, "cancel fallback");
        Check(Json.Parse("{bad") == null, "malformed local data");
        var store = new LocalStore(Application.ExecutablePath);
        Check(store.Folder == Path.Combine(AppContext.BaseDirectory,"Data","Pet"), "settings isolation");
        Check(store.Write("settings.json", Json.Serialize(new { autoPatrol = true })) && Json.Flag(Json.Parse(store.Read("settings.json")), "autoPatrol"), "settings roundtrip");
        Check(!PetModule.Running && PetModule.LastFrameText == null, "idle API");
        var session = Process.GetCurrentProcess().SessionId;
        var expected = Process.GetProcessesByName("codex").Where(p => p.SessionId == session).Select(p=>p.Id).ToArray();
        var providers = DesktopExit.SessionProviders(session).Where(e=>e.Name=="codex").Select(e=>e.Id).ToArray();
        Check(expected.All(id=>providers.Contains(id)), "ToolHelp matching providers");
        var watch = Stopwatch.StartNew();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0;i<10;++i) ProviderProcesses.Read();
        Console.WriteLine($"Provider check average {watch.Elapsed.TotalMilliseconds/10:0.0} ms, {(GC.GetAllocatedBytesForCurrentThread()-before)/10240.0:0.0} KiB");
        ArtChecks.Run();
        for (int i=0;i<3;i++)
        {
            using var image = PetArtwork.Render(210, 60, PetExpression.Neutral);
            using var body = PetArtwork.RenderFullBody(210, PetFullBodyPose.Stand);
            Check(image != null && body != null && image.Width == body.Width, "render and release layer set " + i);
            using var pet = new DesktopPet(_ => { });
            pet.UpdateReadings(new PanelData { Frames = "60 FPS" });
            using var tray = new TrayApp(Application.ExecutablePath, store);
            Check(!tray.PetVisible, "hidden dashboard initialized without a tray icon " + i);
            PetModule.Stop();
        }
        VerifyCadence.Main();
        VerifyTaskMonitor.Main();
        VerifyWorkbench.Run();
        VerifyReminders.Run();
        return VerifyQuotaTimeout.Main(Array.Empty<string>());
    }
}
