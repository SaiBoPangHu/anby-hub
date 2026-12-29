// Compile with src/*.cs and /main:AnbyPet.VerifyQuotaTimeout. Only synthetic CLI
// processes use the isolated fixture folder. No live providers or tray instance.
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using AnbyHub;

namespace AnbyPet
{
    internal static class VerifyQuotaTimeout
    {
        private const string Mode = "ANBYPET_QUOTA_FIXTURE";
        private static string Self { get { return System.Windows.Forms.Application.ExecutablePath; } }

        private static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
            Console.WriteLine("PASS " + name);
        }

        // Each CLI reports its own process id before hanging, so cleanup is observable.
        private static int Respond(bool codex)
        {
            string mode = Environment.GetEnvironmentVariable(Mode);
            if (codex)
            {
                File.AppendAllText(Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME"), "codex-calls.log"), "1");
                if (Console.ReadLine().IndexOf("initialize", StringComparison.Ordinal) < 0) return 1;
                Console.WriteLine("{\"id\":1,\"result\":{}}");
                Console.ReadLine();
                if (Console.ReadLine().IndexOf("account/rateLimits/read", StringComparison.Ordinal) < 0) return 1;
            }
            else File.AppendAllText(Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME"), "agy-calls.log"), "1");
            if (mode == "slow") { Thread.Sleep(500); mode = "ok"; }
            if (mode == "hang")
            {
                using (var current = Process.GetCurrentProcess())
                    File.WriteAllText(Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME"),
                        codex ? "codex.pid" : "agy.pid"), current.Id.ToString());
                Thread.Sleep(35000);
                return 1;
            }
            if (mode == "timeout")
            {
                Console.WriteLine("{\"status\":\"ERROR\",\"error\":\"deadline exceeded\"}");
                return 1;
            }
            if (mode != "ok") return 1;
            Console.WriteLine(codex ?
                "{\"id\":2,\"result\":{\"rateLimits\":{\"primary\":{\"usedPercent\":25,\"windowDurationMins\":300}}}}" :
                "{\"status\":\"SUCCESS\",\"num_turns\":0,\"usage\":{\"total_tokens\":0},\"command\":" +
                "{\"name\":\"usage\",\"data\":{\"groups\":[{\"name\":\"test\",\"buckets\":[{\"id\":\"five_hour\"," +
                "\"name\":\"Five hours\",\"remaining_fraction\":0.75}]}]}}}");
            return 0;
        }

        private static bool Gone(string path)
        {
            int pid = int.Parse(File.ReadAllText(path));
            try { using (var process = Process.GetProcessById(pid)) return process.WaitForExit(1500); }
            catch (ArgumentException) { return true; }
        }

        private static bool Valid(QuotaSnapshot current)
        {
            return current != null && current.Windows.Count == 1 && current.Windows[0].RemainingPercent == 75;
        }

        private static void PumpUntil(Func<bool> ready)
        {
            var clock = Stopwatch.StartNew();
            while (!ready() && clock.ElapsedMilliseconds < 3000)
            {
                Application.DoEvents();
                Thread.Sleep(15);
            }
            if (!ready()) throw new TimeoutException("Synthetic scheduler did not settle");
        }

        private static void SharedScheduler(string folder)
        {
            // Simulate the host STA and two simultaneous workbench views with a fake
            // executable. No desktop applications or external services are consulted.
            using var dispatcher = new Control();
            _ = dispatcher.Handle;
            AiScheduler Build() => new AiScheduler(
                () => new RunningProviders { Codex = true, CodexExecutable = Self },
                () => new AiTaskMonitor(folder, folder, DateTimeOffset.UtcNow));
            string log = Path.Combine(folder, "codex-calls.log");
            int before = File.Exists(log) ? File.ReadAllText(log).Length : 0;
            using (var scheduler = Build())
            {
                scheduler.View(true, true, false);
                scheduler.View(false, true, true);
                scheduler.View(true, false, false);
                PumpUntil(() => scheduler.Journal.Snapshot.Services[0].QuotaState == "ok");
                var target = new PanelData();
                scheduler.CopyTo(target);
                Check(Valid(target.Codex) && scheduler.Journal.Snapshot.Services[0].Limits[0].Percent == 75 &&
                    File.ReadAllText(log).Length == before + 1, "dual views and pet model share one live fixture CLI");
                scheduler.View(false, false, false);
                scheduler.View(true, true, true);
                Check(scheduler.Journal.Snapshot.Services[0].Limits[0].Percent == 75 &&
                    File.ReadAllText(log).Length == before + 1, "reopen reuses completed request");
            }
            Environment.SetEnvironmentVariable(Mode, "hang");
            string marker = Path.Combine(folder, "codex.pid");
            if (File.Exists(marker)) File.Delete(marker);
            using (var scheduler = Build())
            {
                scheduler.View(false, true, false);
                PumpUntil(() => File.Exists(marker));
            }
            Check(Gone(marker), "scheduler shutdown reaps fixture process without a UI continuation");
            Application.DoEvents();
            Environment.SetEnvironmentVariable(Mode, "ok");
        }

        private static void WarmCacheAndGames(LocalStore store, string folder)
        {
            using var dispatcher = new Control();
            _ = dispatcher.Handle;
            int Calls(string name)
            {
                var file = Path.Combine(folder, name + "-calls.log");
                return File.Exists(file) ? File.ReadAllText(file).Length : 0;
            }
            AiScheduler Build(bool codex = false) => new(
                () => new RunningProviders { Antigravity = true, Codex = codex, CodexExecutable = Self },
                () => new AiTaskMonitor(folder, folder, DateTimeOffset.UtcNow));
            DateTimeOffset now = DateTimeOffset.UtcNow;
            void Write(int age, int reset = 3600)
            {
                if (!store.Write(AntigravitySnapshots.FileName, Json.Serialize(new
                {
                    captured = now.AddSeconds(-age).ToString("o"), source = "fixture",
                    quota = new { test = new { remaining_fraction = 0.31, reset_time = now.AddSeconds(reset).ToString("o") } }
                }))) throw new IOException("fixture quota unavailable");
            }

            Write(59);
            var cache = AntigravitySnapshots.Read(store);
            Check(AiScheduler.FreshCache(cache, now, 60000) &&
                !AiScheduler.FreshCache(cache, now.AddSeconds(1), 60000) &&
                !AiScheduler.FreshCache(cache, now.AddSeconds(-60), 60000),
                "P3.3 cache honours absolute age and rejects future readings");
            Write(30, 1);
            Check(!AiScheduler.FreshCache(AntigravitySnapshots.Read(store), now.AddSeconds(1), 180000),
                "P3.3 cache expires at earliest quota reset");
            Write(90);
            int agy = Calls("agy"), codex = Calls("codex");
            using (var scheduler = Build())
            {
                scheduler.View(true, true, false);
                PumpUntil(() => scheduler.Journal.Snapshot.Services[1].QuotaState == "cached");
                scheduler.ProviderChanged();
                var row = scheduler.Journal.Snapshot.Services[1];
                Check(row.Captured == now.AddSeconds(-90).ToUnixTimeMilliseconds() && row.Limits[0].Percent == 31 &&
                    Calls("agy") == agy, "P3.3 warm startup preserves cached timestamp, no agy launch");
                scheduler.View(true, false, false);
                Write(20);
                scheduler.View(false, true, true);
                PumpUntil(() => scheduler.Journal.Snapshot.Services[1].Captured == now.AddSeconds(-20).ToUnixTimeMilliseconds());
                Check(Calls("agy") == agy && scheduler.Journal.Snapshot.Services[1].QuotaState == "cached",
                    "P3.3 resubscribe reads newer cache, no duplicate agy launch");
            }
            Write(90);
            using (var scheduler = Build())
            {
                scheduler.View(false, true, false);
                PumpUntil(() => scheduler.Journal.Snapshot.Services[1].QuotaState == "cached");
                scheduler.View(false, true, true);
                PumpUntil(() => scheduler.Journal.Snapshot.Services[1].QuotaState == "ok");
                Check(Calls("agy") == ++agy, "P3.3 detail shortens warm deadline to 60 seconds");
            }
            Write(400);
            try
            {
                Workbench.GameActive = () => true;
                using (var scheduler = Build(true))
                {
                    scheduler.View(true, true, false);
                    PumpUntil(() => scheduler.Journal.Snapshot.Services[1].QuotaState == "cached");
                    scheduler.ProviderChanged();
                    Check(Calls("agy") == agy && Calls("codex") == codex,
                        "P3.3 game permits local cache without spawning either CLI");
                    Workbench.GameActive = () => false;
                    scheduler.ProviderChanged();
                    PumpUntil(() => scheduler.Journal.Snapshot.Services[0].QuotaState == "ok");
                    scheduler.ProviderChanged();
                    Check(Calls("agy") == agy && Calls("codex") == codex + 1,
                        "P3.3 game exit starts one overdue provider, preserving stagger");
                }
                Workbench.GameActive = () => true;
                using (var scheduler = Build())
                {
                    scheduler.View(true, true, true);
                    PumpUntil(() => scheduler.Journal.Snapshot.Services[1].QuotaState == "ok");
                    Check(Calls("agy") == ++agy, "P3.3 open quota details opt in during a game");
                }
                Workbench.GameActive = null;
                Write(400);
                Environment.SetEnvironmentVariable(Mode, "slow");
                using (var scheduler = Build())
                {
                    scheduler.PhoneScene("home");
                    PumpUntil(() => Calls("agy") > agy);
                    scheduler.PhoneScene("game");
                    PumpUntil(() => scheduler.Journal.Snapshot.Services[1].QuotaState == "ok");
                    Check(Calls("agy") == agy + 1, "P3.3 entering game preserves already running quota query");
                }
            }
            finally
            {
                Workbench.GameActive = null;
                Environment.SetEnvironmentVariable(Mode, "ok");
            }
        }

        private static void Execute(LocalStore store)
        {
            string folder = store.CheckedDirectory(true);
            Environment.SetEnvironmentVariable("CODEX_HOME", folder);
            var cli = new AntigravityCli();
            var account = new CodexAccount();
            string bin = store.CheckedDirectory(true, "agy", "bin");
            string child = Path.Combine(bin, "agy.exe");
            File.Copy(Self, child, true);
            foreach (var path in Directory.EnumerateFiles(AppContext.BaseDirectory, "PetChecks.*"))
                if (path.EndsWith(".dll") || path.EndsWith(".json"))
                    File.Copy(path, Path.Combine(bin, Path.GetFileName(path)), true);
            Environment.SetEnvironmentVariable(Mode, "ok");
            SharedScheduler(folder);
            WarmCacheAndGames(store, folder);
            string issue;
            Check(Valid(account.Read(store, Self, CancellationToken.None, out issue)) && issue == null, "Codex success");
            Check(Valid(cli.Query(store, CancellationToken.None).Snapshot), "Antigravity usage success");
            var cached = AntigravitySnapshots.Read(store);
            Check(Valid(cached), "Antigravity cached value");
            Environment.SetEnvironmentVariable(Mode, "timeout");
            Check(cli.Query(store, CancellationToken.None).Error == AntigravityReadError.Timeout, "CLI-reported timeout");
            Environment.SetEnvironmentVariable(Mode, "hang");
            var stalled = Task.Run(delegate
            {
                var timer = Stopwatch.StartNew();
                string reason;
                var snapshot = account.Read(store, Self, CancellationToken.None, out reason);
                long ms = timer.ElapsedMilliseconds;
                Check(snapshot == null && reason == "账号查询超时" && ms >= 9900 && ms < 13500, "Codex hang " + ms + " ms");
                Check(account.ActivePid == 0 && Gone(Path.Combine(folder, "codex.pid")), "Codex child exited");
            });
            var clock = Stopwatch.StartNew();
            var failed = cli.Query(store, CancellationToken.None);
            long elapsed = clock.ElapsedMilliseconds;
            stalled.GetAwaiter().GetResult();
            Check(failed.Error == AntigravityReadError.Timeout && elapsed >= 19900 && elapsed < 23500,
                "Antigravity hang " + elapsed + " ms");
            Check(cli.ActivePid == 0 && Gone(Path.Combine(folder, "agy.pid")), "Antigravity worker and child exited");
            var after = AntigravitySnapshots.Read(store);
            Check(Valid(after) && after.Captured == cached.Captured, "preserve reading and timestamp through timeouts");
            using (var cancel = new CancellationTokenSource(700))
            {
                clock.Restart();
                try { cli.Query(store, cancel.Token); } catch (OperationCanceledException) { }
                Check(cancel.IsCancellationRequested && clock.ElapsedMilliseconds < 4000 && cli.ActivePid == 0 &&
                    Gone(Path.Combine(folder, "agy.pid")), "Antigravity cancellation");
            }
            using (var cancel = new CancellationTokenSource(700))
            {
                clock.Restart();
                try { account.Read(store, Self, cancel.Token, out issue); } catch (OperationCanceledException) { }
                Check(cancel.IsCancellationRequested && clock.ElapsedMilliseconds < 4000 && account.ActivePid == 0 &&
                    Gone(Path.Combine(folder, "codex.pid")), "Codex cancellation");
            }
            Environment.SetEnvironmentVariable(Mode, "ok");
            Check(Valid(account.Read(store, Self, CancellationToken.None, out issue)) && issue == null, "Codex recovery");
            Check(Valid(cli.Query(store, CancellationToken.None).Snapshot), "Antigravity recovery");
        }

        public static int Main(string[] args)
        {
            try
            {
                string id = Environment.GetEnvironmentVariable("ANBY_TEST_STORE");
                Guid fixture;
                bool worker = args.Length > 0;
                if (worker && !Guid.TryParseExact(id, "N", out fixture)) return 2;
                if (!worker)
                {
                    id = Guid.NewGuid().ToString("N");
                    Environment.SetEnvironmentVariable("ANBY_TEST_STORE", id);
                }
                var store = new LocalStore(Path.Combine(Path.GetDirectoryName(Self), "timeout-" + id + ".exe"));
                if (!worker) { Execute(store); return 0; }
                if (args[0] == "app-server") return Respond(true);
                if (args[0] == "--antigravity-usage-worker") return AnbyHub.PetModule.Dispatch(args) ?? 1;
                if (args[0] == "--disable-slash-commands=false") return Respond(false);
                return 2;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
