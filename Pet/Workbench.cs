using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using AnbyPet;
using Timer = System.Windows.Forms.Timer;

namespace AnbyHub
{
    // Lifecycle and subscriptions are owned by the Hub STA. Only immutable snapshots are accessed
    // by the USB worker. Loading this type does not create a form, a pet or an HTTP service.
    public static class Workbench
    {
        private static AiScheduler owner;
        public static Action OpenRequested { get; set; }
        public static Func<bool> GameActive { get; set; }
        public static AiBoard Snapshot => Volatile.Read(ref owner)?.Journal.Snapshot ?? AiJournal.Empty;
        public static ReminderFeed Reminders => Volatile.Read(ref owner)?.Router.Feed ?? ReminderRouter.Empty;
        public static void ConfigureReminders(ReminderOptions options) => owner?.Configure(options ?? new());
        public static void PhoneScene(string scene) => owner?.PhoneScene(scene);

        public static void Start()
        {
            if (owner != null) return;
            if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
                throw new InvalidOperationException("Start the workbench on the Hub UI thread.");
            Volatile.Write(ref owner, new AiScheduler());
        }

        public static void Desktop(bool active, bool details = false) => owner?.View(true, active, details);
        public static void Phone(bool active, bool details = false) => owner?.View(false, active, details);
        public static void ClearHistory() => owner?.Journal.Clear();
        public static void Stop()
        {
            Interlocked.Exchange(ref owner, null)?.Dispose();
            OpenRequested = null;
            GameActive = null;
        }

        internal static void Attach(TrayApp pet)
        {
            if (owner == null) Start();
            owner.Attach(pet);
        }

        internal static void Detach(TrayApp pet) => owner?.Detach(pet);
        internal static void CopyTo(PanelData target) => owner?.CopyTo(target);
        internal static void Cancel(DesktopApp app) => owner?.Cancel(app);
        internal static void ProviderChanged() => owner?.ProviderChanged();
        internal static void SetupChanged() => owner?.SetupChanged();
        internal static void DismissPet() => owner?.Router.DismissPet();
    }

    // One polling pipeline for the desktop dashboard, the A96 and the pet. CLI
    // deadlines, cancellation and failure floors survive changes in subscriptions.
    internal sealed class AiScheduler : IDisposable
    {
        private const int QuietInterval = 5000;
        private const int QuotaSpacing = 30000;
        internal readonly AiJournal Journal = new();
        internal readonly ReminderRouter Router;
        private readonly Timer timer = new() { Interval = QuietInterval };
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly LocalStore store = new(Application.ExecutablePath);
        private readonly PanelData readings = new();
        private readonly Func<RunningProviders> detect;
        private readonly Func<AiTaskMonitor> createMonitor;
        private AiTaskMonitor aiTasks;
        private TrayApp pet;
        private int quotaInterval;
        private bool desktop, phone, desktopDetail, phoneDetail, details, quotaNeeded;
        private string codexIssue;
        private AntigravityReadResult antigravityAttempt;
        private bool awaitingInitialCache;
        private QuotaSnapshot initialCache;
        private long nextProcesses, nextAiTasks;
        private bool aiTasksPending, disposed;
        private CodexSnapshots codex;
        private readonly CodexAccount codexAccount = new CodexAccount();
        private readonly AntigravityCli antigravityCli = new AntigravityCli();
        private readonly QuotaPoll codexPoll = new QuotaPoll();
        private readonly QuotaPoll antigravityCachePoll = new QuotaPoll();
        private readonly QuotaPoll antigravityCliPoll = new QuotaPoll();

        internal AiScheduler(Func<RunningProviders> detect = null, Func<AiTaskMonitor> monitor = null)
        {
            this.detect = detect ?? (() => ProviderProcesses.Read(antigravityCli.ActivePid, codexAccount.ActivePid));
            createMonitor = monitor ?? (() => new AiTaskMonitor());
            Router = new ReminderRouter(Muted, (waiting, notice) => pet?.ApplyReminders(waiting, notice),
                () => pet?.HideReminders());
            timer.Tick += (_, _) => Sample();
        }

        private static bool Muted()
        {
            if (Workbench.GameActive?.Invoke() == true) return true;
            using (PetDisplays.PhysicalCoordinates.Enter())
            {
                var primary = PetDisplays.Primary();
                return primary.Handle != IntPtr.Zero && PetDisplays.PrimaryIsFullscreen(primary, Environment.ProcessId);
            }
        }

        internal void Configure(ReminderOptions options)
        {
            Router.Configure(options);
            RefreshDemand();
        }

        internal void PhoneScene(string scene)
        {
            Router.SetScene(scene);
            Router.CheckScope(pet != null, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            RefreshDemand();
        }

        internal bool Active => !disposed && timer.Enabled;
        internal bool QuotaNeeded => quotaNeeded;
        internal int Cadence => quotaInterval;
        internal void View(bool isDesktop, bool active, bool detail)
        {
            if (isDesktop) { desktop = active; desktopDetail = active && detail; }
            else { phone = active; phoneDetail = active && detail; }
            RefreshDemand();
        }

        internal void Attach(TrayApp app)
        {
            bool changed = pet != app;
            pet = app;
            if (changed) Router.CheckScope(true, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            RefreshDemand();
            if (changed) pet.UpdateUi();
        }

        internal void Detach(TrayApp app)
        {
            if (pet != app) return;
            Router.CheckScope(false, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            pet = null;
            RefreshDemand();
        }

        private void RefreshDemand()
        {
            if (disposed) return;
            bool foreground = desktop || phone || pet != null;
            if (!foreground && !Router.Listening)
            {
                if (!Active) return;
                timer.Stop();
                Cancel(DesktopApp.Codex);
                Cancel(DesktopApp.Antigravity);
                aiTasks = null; // drop the rollout buffer while there is no consumer
                codex = null;
                readings.TaskRows = AiTaskMonitor.InitialRows;
                Journal.ResetBaseline();
                Router.Reset();
                quotaInterval = 0;
                quotaNeeded = false;
                nextProcesses = nextAiTasks = 0;
                Publish();
                return;
            }

            details = desktopDetail || phoneDetail || pet?.PanelOpen == true;
            bool readQuota = foreground || (Router.Options.LowQuota && Router.Scene is not ("game" or "quiet"));
            int interval = QuotaInterval(details, desktop || phone || pet?.PetVisible == true);
            if (Active && interval == quotaInterval && readQuota == quotaNeeded) return;
            quotaNeeded = readQuota;
            if (!readQuota && Router.Scene != "game")
            {
                Cancel(DesktopApp.Codex);
                Cancel(DesktopApp.Antigravity);
            }
            if (!Active)
            {
                aiTasks = createMonitor();
                codex = new CodexSnapshots();
                BeginCacheCheck();
                timer.Start();
            }
            quotaInterval = interval;
            codexPoll.Reschedule(clock.ElapsedMilliseconds, interval, details);
            antigravityCliPoll.Reschedule(clock.ElapsedMilliseconds, interval, details);
            Sample();
        }

        internal void ProviderChanged()
        {
            nextProcesses = 0;
            Sample();
        }

        internal void SetupChanged()
        {
            if (antigravityAttempt?.Error != AntigravityReadError.MissingCli) return;
            initialCache = null;
            antigravityCliPoll.Next = 0;
            Sample();
        }

        internal void Cancel(DesktopApp app)
        {
            if (app == DesktopApp.Codex) codexPoll.Request?.Cancel();
            else
            {
                antigravityCliPoll.Request?.Cancel();
                antigravityCachePoll.Request?.Cancel();
            }
        }

        internal void CopyTo(PanelData target)
        {
            target.Providers = readings.Providers;
            target.TaskRows = readings.TaskRows;
            target.Codex = readings.Codex;
            target.Antigravity = readings.Antigravity;
            target.CodexStatus = readings.CodexStatus;
            target.AntigravityStatus = readings.AntigravityStatus;
            target.StorageError = readings.StorageError;
        }

        private void Sample()
        {
            if (!Active) return;
            Router.CheckScope(pet != null, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            long time = clock.ElapsedMilliseconds;
            // WinForms timer jitter must not double the active-task detection delay.
            // Keep the CLI deadlines exact, independent of this small tolerance.
            if (time + 100 >= nextProcesses)
            {
                var previous = readings.Providers;
                try { readings.Providers = detect(); }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    nextProcesses = time + QuietInterval;
                    UnknownTasks();
                    return;
                }
                if (previous == null || previous.Codex != readings.Providers.Codex ||
                    previous.Antigravity != readings.Providers.Antigravity) nextAiTasks = 0;
                codexPoll.Observe(readings.Providers.Codex);
                if (readings.Providers.Antigravity && !antigravityCliPoll.Active) BeginCacheCheck();
                antigravityCachePoll.Observe(readings.Providers.Antigravity);
                antigravityCliPoll.Observe(readings.Providers.Antigravity);
                if (!readings.Providers.Codex) codexIssue = null;
                if (!readings.Providers.Antigravity)
                {
                    initialCache = null;
                    antigravityAttempt = null;
                }
                nextProcesses = time + AiTaskMonitor.ProcessIntervalMs(readings.TaskRows, details);
            }
            if (time + 100 >= nextAiTasks && !aiTasksPending)
            {
                nextAiTasks = !readings.Providers.Codex && !readings.Providers.Antigravity ? nextProcesses : time + QuietInterval;
                SampleAiTasks();
            }
            if ((quotaNeeded || (Router.Scene == "game" && Router.Options.LowQuota)) &&
                pet?.Busy(DesktopApp.Antigravity) != true && antigravityCachePoll.CanRead(time))
                ReadQuota(antigravityCachePoll, time, readings.Providers.AntigravityCli ? QuietInterval : 30000,
                    delegate { return AntigravitySnapshots.Read(store); });
            DispatchQuota(time);
            Publish();
        }

        // Wait for just the first local read before spawning /usage. A later
        // status-line write must not keep moving this subscription's deadline.
        private void BeginCacheCheck()
        {
            initialCache = null;
            awaitingInitialCache = true;
            antigravityCachePoll.Next = 0;
        }

        internal static bool FreshCache(QuotaSnapshot cache, DateTimeOffset now, int interval)
        {
            if (cache == null || cache.Windows.Count == 0 || cache.Captured > now ||
                now - cache.Captured >= TimeSpan.FromMilliseconds(interval)) return false;
            foreach (var window in cache.Windows)
                if (window.Reset <= now) return false;
            return true;
        }

        private void DispatchQuota(long time)
        {
            // Pausing dispatch leaves running workers and their actual attempt,
            // retry and spacing timestamps intact. A visible quota view opts in.
            if (!quotaNeeded || (!details && (Router.Scene == "game" || Workbench.GameActive?.Invoke() == true)))
                return;
            bool allowAgy = pet?.Busy(DesktopApp.Antigravity) != true && !awaitingInitialCache &&
                !FreshCache(initialCache, DateTimeOffset.UtcNow, quotaInterval);
            switch (NextQuota(time, codexPoll, antigravityCliPoll, pet?.Busy(DesktopApp.Codex) != true, allowAgy))
            {
                case 1: ReadCodexQuota(time); break;
                case 2: ReadAntigravityQuota(time); break;
            }
        }

        private void UnknownTasks()
        {
            var update = new AiTaskUpdate(new AiTaskRow("Codex", "任务状态暂不可读", "unknown"),
                new AiTaskRow("反重力", "任务状态暂不可读", "unknown"), Array.Empty<string>(),
                Array.Empty<AiTaskWaiting>(), false);
            readings.TaskRows = update.Rows;
            Journal.Observe(update, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            Publish();
            pet?.UpdateUi();
        }

        private async void SampleAiTasks()
        {
            if (aiTasksPending) return;
            aiTasksPending = true;
            var providers = readings.Providers;
            var monitor = aiTasks;
            AiTaskUpdate result;
            try
            {
                result = providers.Codex || providers.Antigravity
                    ? await Task.Run(() => monitor.Poll(providers.Codex, providers.Antigravity, DateTimeOffset.UtcNow))
                    : monitor.Poll(false, false, DateTimeOffset.UtcNow);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                if (Active && monitor == aiTasks) UnknownTasks();
                return;
            }
            finally { aiTasksPending = false; }
            if (!Active || monitor != aiTasks) return;
            if (readings.Providers.Codex != providers.Codex || readings.Providers.Antigravity != providers.Antigravity)
            {
                nextAiTasks = 0;
                return;
            }
            Journal.Observe(result, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (!readings.TaskRows.SequenceEqual(result.Rows))
            {
                readings.TaskRows = result.Rows;
                nextProcesses = Math.Min(nextProcesses, clock.ElapsedMilliseconds +
                    AiTaskMonitor.ProcessIntervalMs(result.Rows, details));
                pet?.UpdateUi();
            }
            Publish(result);
        }

        private static int QuotaInterval(bool panel, bool petVisible)
        {
            return panel ? 60000 : petVisible ? 180000 : 300000;
        }

        // Local cached status is independent of the two expensive CLI requests.
        // Dispatch one at a time. If a slow provider overruns the 30 s offset,
        // the other waits for it to finish. Prefer the oldest deadline on a tie in demand.
        private static int NextQuota(long now, QuotaPoll codex, QuotaPoll agy, bool allowCodex, bool allowAgy)
        {
            if (codex.Request != null || agy.Request != null) return 0;
            bool first = allowCodex && codex.CanRead(now) &&
                (agy.LastAttempt < 0 || now - agy.LastAttempt >= QuotaSpacing);
            bool second = allowAgy && agy.CanRead(now) &&
                (codex.LastAttempt < 0 || now - codex.LastAttempt >= QuotaSpacing);
            if (first && second && codex.Next == agy.Next)
                return codex.LastAttempt <= agy.LastAttempt ? 1 : 2;
            if (first && (!second || codex.Next < agy.Next)) return 1;
            return second ? 2 : 0;
        }

        private void ReadCodexQuota(long time)
        {
            if (!codexPoll.CanRead(time)) return;
            var executable = readings.Providers.CodexExecutable;
            var previous = codexPoll.Latest;
            var fallback = codex;
            string issue = "账号额度暂不可用";
            ReadQuota(codexPoll, time, quotaInterval,
                delegate(CancellationToken token)
                {
                    return codexAccount.Read(store, executable, token, out issue) ??
                        NewestSnapshot(previous, fallback.Read(token));
                },
                delegate
                {
                    // A local fallback may supply a reading but does not mean the CLI recovered.
                    codexPoll.Finished(issue == null);
                    codexIssue = issue == null ? null : issue + " · " + Board.QuotaTime(DateTimeOffset.UtcNow);
                });
        }

        private void ReadAntigravityQuota(long time)
        {
            var poll = antigravityCliPoll;
            if (!poll.CanRead(time)) return;
            initialCache = null;
            AntigravityReadResult attempt = null;
            ReadQuota(poll, time, quotaInterval,
                delegate(CancellationToken token)
                {
                    attempt = antigravityCli.Query(store, token);
                    return attempt.Snapshot;
                },
                delegate
                {
                    antigravityAttempt = attempt ?? new AntigravityReadResult
                    {
                        Error = AntigravityReadError.Unavailable,
                        Finished = DateTimeOffset.UtcNow
                    };
                    poll.Finished(antigravityAttempt.Snapshot != null);
                });
        }

        private async void ReadQuota(QuotaPoll poll, long time, int interval,
            Func<CancellationToken, QuotaSnapshot> reader, Action onComplete = null)
        {
            if (!poll.CanRead(time)) return;
            var request = new CancellationTokenSource();
            var token = request.Token;
            poll.Request = request;
            poll.Started(time, interval);
            QuotaSnapshot result = null;
            try
            {
                poll.Worker = Task.Run(() => reader(token), token);
                result = await poll.Worker;
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                // A provider fault must not terminate the shared Hub UI.
                Debug.WriteLine("Pet quota unavailable: " + error.GetType().Name);
            }
            finally
            {
                poll.Worker = null;
                poll.Request = null;
                bool canceled = request.IsCancellationRequested;
                request.Dispose();
                if (canceled && poll.Active)
                {
                    if (poll == antigravityCachePoll) poll.Next = 0;
                    else poll.Abandoned();
                }
                if (Active && poll.Active && !canceled)
                {
                    if (result != null) poll.Latest = result;
                    if (onComplete != null) onComplete();
                    if (poll == antigravityCachePoll && awaitingInitialCache)
                    {
                        awaitingInitialCache = false;
                        // Do not slide an existing attempt's deadline by its runtime
                        // or replace a failure backoff with an older cached reading.
                        if (result != null && (antigravityAttempt == null || result.Captured > antigravityAttempt.Finished))
                            initialCache = result;
                        DispatchQuota(clock.ElapsedMilliseconds);
                    }
                    Publish();
                    pet?.UpdateUi();
                }
            }
        }

        private static QuotaSnapshot NewestSnapshot(QuotaSnapshot first, QuotaSnapshot second)
        {
            if (first == null) return second;
            if (second == null) return first;
            return second.Captured >= first.Captured ? second : first;
        }

        private void Publish(AiTaskUpdate tasks = null)
        {
            readings.Codex = codexPoll.Latest;
            readings.CodexStatus = codexIssue;
            if (readings.Codex == null && codexPoll.Request != null && codexIssue == null)
                readings.CodexStatus = "正在查询额度";
            readings.Antigravity = NewestSnapshot(antigravityCachePoll.Latest, antigravityCliPoll.Latest);
            readings.AntigravityStatus = null;
            if (antigravityAttempt != null && antigravityAttempt.Error != AntigravityReadError.None &&
                (readings.Antigravity == null || readings.Antigravity.Captured < antigravityAttempt.Finished))
                readings.AntigravityStatus = antigravityAttempt.Message + " · " + Board.QuotaTime(antigravityAttempt.Finished);
            else if (readings.Antigravity == null && antigravityCliPoll.Request != null)
                readings.AntigravityStatus = "正在获取额度";
            readings.StorageError = store.Error;

            var first = !codexPoll.Active ? "offline" :
                codexIssue?.Contains("超时") == true ? "timeout" :
                codexIssue != null ? readings.Codex == null ? "error" : "cached" :
                readings.Codex != null ? "ok" : "loading";
            var second = !antigravityCliPoll.Active ? "offline" :
                readings.AntigravityStatus != null && antigravityAttempt?.Error == AntigravityReadError.Timeout ? "timeout" :
                readings.AntigravityStatus != null && antigravityAttempt != null ? "error" :
                readings.Antigravity == null ? "loading" :
                readings.Antigravity == antigravityCliPoll.Latest ? "ok" : "cached";
            if (!Active)
            {
                first = readings.Codex == null ? "unknown" : "cached";
                second = readings.Antigravity == null ? "unknown" : "cached";
            }
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            Journal.Publish(readings.Codex, first, readings.Antigravity, second, now);
            if (Active) Router.Observe(Journal.Snapshot, tasks, pet != null, now);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            timer.Dispose();
            Router.Reset();
            pet = null;
            Cancel(DesktopApp.Codex);
            Cancel(DesktopApp.Antigravity);
            // Wait only for the off-thread child cleanup, never for a UI continuation.
            var worker = codexPoll.Worker ?? antigravityCliPoll.Worker;
            try { worker?.Wait(1500); } catch (AggregateException) { }
        }

        private sealed class QuotaPoll
        {
            internal bool Active;
            internal long Next;
            internal long LastAttempt = -1;
            internal CancellationTokenSource Request;
            internal Task<QuotaSnapshot> Worker;
            internal QuotaSnapshot Latest;
            private int failures;
            private long retryAfter;
            private bool abandoned;

            internal bool CanRead(long now) { return Active && Request == null && now >= Next; }

            internal void Started(long now, int interval)
            {
                abandoned = false;
                LastAttempt = now;
                Next = now + interval;
            }

            internal void Abandoned()
            {
                // A quick close/reopen during a command should not wait for the full
                // idle interval or bypass the normal stagger and failure floor.
                abandoned = true;
                Next = Math.Max(retryAfter, LastAttempt + QuotaSpacing);
            }

            // Space attempts by at least 1, 2, 4, then 8 minutes. The normal background
            // cadence can be longer. Never start a second process just to retry.
            internal void Finished(bool success)
            {
                failures = success ? 0 : Math.Min(4, failures + 1);
                retryAfter = success ? 0 : LastAttempt + (60000L << (failures - 1));
                Next = Math.Max(Next, retryAfter);
            }

            internal void Reschedule(long now, int interval, bool refreshOnOpen)
            {
                if (!Active || abandoned) return;
                // Switching pages must never start the same CLI twice in a minute.
                bool dueOnOpen = refreshOnOpen && Request == null && now - LastAttempt >= 60000;
                Next = LastAttempt < 0 || dueOnOpen ? now : LastAttempt + interval;
                Next = Math.Max(Next, retryAfter);
            }

            internal void Observe(bool active)
            {
                if (Active == active) return;
                Active = active;
                if (!active)
                {
                    Latest = null;
                    abandoned = false;
                    LastAttempt = -1;
                    failures = 0;
                    retryAfter = 0;
                    if (Request != null) Request.Cancel();
                }
                Next = 0;
            }
        }

    }
}
