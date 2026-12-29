using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AnbyHub;
using AnbyPet;

internal static class VerifyReminders
{
    private static void Check(bool ok, string title)
    {
        if (!ok) throw new InvalidOperationException(title);
        Console.WriteLine("PASS " + title);
    }

    internal static void Run()
    {
        var journal = new AiJournal();
        int petPrompts = 0, petNotices = 0, hidden = 0;
        bool fullscreen = false;
        var router = new ReminderRouter(() => fullscreen, (waits, notice) =>
        {
            if (waits.Length != 0) petPrompts++;
            if (notice != null) petNotices++;
        }, () => hidden++);
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        const string secret = "PRIVATE title account project path";
        AiTaskRow idle = new(secret, secret, "idle"), working = new(secret, secret, "running", 1);
        AiTaskRow Done(string state) => new(secret, secret, state, eventAt: now);
        void Step(AiTaskRow codex, string key = null, bool pet = true, bool unknown = false)
        {
            var agy = unknown ? new AiTaskRow(secret, secret, "unknown") : key == null ? idle :
                new AiTaskRow(secret, secret, "waiting", 0, 1);
            var tasks = new AiTaskUpdate(codex, agy, Array.Empty<string>(), key == null
                ? Array.Empty<AiTaskWaiting>() : new[] { new AiTaskWaiting(key, secret) }, false);
            journal.Observe(tasks, now);
            journal.Publish(null, "unknown", null, "unknown", now);
            router.Observe(journal.Snapshot, tasks, pet, now);
            now += 5000;
        }

        router.Configure(new ReminderOptions(Completion: true));
        Step(Done("completed"), secret);
        Step(working, secret);
        Check(router.Feed.Waiting == 1 && petPrompts == 0 && petNotices == 0,
            "P3.3 startup aligns pending count without replaying prompt or completion");
        Step(working, "next");
        Step(working, "next");
        router.DismissPet();
        Step(working, "next");
        Check(router.Feed.Waiting == 1 && petPrompts == 1, "P3.3 pet independent, one prompt and dismissal keeps badge");
        Step(working, unknown: true);
        Check(router.Feed.Waiting == 1 && journal.Snapshot.Services[1] is { State: "unknown", Waiting: 1 },
            "P3.3 unreadable source retains verified wait count");
        Step(working, "next");
        Step(working);
        Check(petPrompts == 1 && router.Feed.Waiting == 0, "P3.3 only provider resolution clears an outstanding prompt");
        router.SetScene("home");
        Step(working, secret);
        var done = Done("completed");
        Step(done, secret);
        var first = router.Feed;
        Step(done, secret);
        Check(first is { Waiting: 1, Notice: { Id: "codex", Kind: "completed", Seq: > 0 } } &&
            first == router.Feed && petNotices == 0 && petPrompts == 1 &&
            !JsonSerializer.Serialize(first).Contains("PRIVATE") && Task.Run(() => router.Feed).Result == first,
            "P3.3 phone-first delivers immutable sanitized feed once");
        router.SetScene("offline");
        Step(done, secret);
        Check(router.Feed.Notice == null && petNotices == 0 && petPrompts == 1,
            "P3.3 disconnect does not repeat a phone-assigned event");
        Step(working);
        Step(Done("failed"));
        Check(petNotices == 1 && router.Feed.Notice == null, "P3.3 pet takes the next failure while disconnected");
        router.SetScene("workbench");
        Step(working, "board");
        Step(Done("interrupted"));
        Check(petNotices == 1 && petPrompts == 1 && router.Feed.Notice == null &&
            journal.Snapshot.History.Any(e => e.State == "interrupted"), "P3.3 open board updates in place with no popup");
        foreach (var scene in new[] { "game", "quiet" })
        {
            router.SetScene(scene);
            Step(working, scene);
            Step(Done("ended"), scene);
            Check(petNotices == 1 && router.Feed is { Notice: null, Waiting: 1 }, "P3.3 muted " + scene);
            router.SetScene("home");
            Step(working);
            Check(router.Feed == ReminderRouter.Empty, "P3.3 no stale replay after " + scene);
        }
        router.SetScene("control");
        Step(Done("completed"), pet: false);
        Check(router.Feed.Notice?.Seq > first.Notice.Seq, "P3.3 panel alone receives a new completion");
        fullscreen = true;
        router.CheckScope(false, now);
        Check(router.Feed.Notice == null, "P3.3 fullscreen cancels expired phone transient before next poll");
        router.SetScene("offline");
        Step(working, "during-game");
        Step(Done("interrupted"), "during-game");
        fullscreen = false;
        Step(working, "during-game");
        Check(petPrompts == 2 && petNotices == 1, "P3.3 only still-valid waits surface after fullscreen");
        fullscreen = true;
        int before = hidden;
        router.CheckScope(true, now);
        fullscreen = false;
        Step(working, "during-game");
        Check(hidden == before + 1 && petPrompts == 2, "P3.3 entering fullscreen clears a visible pet reminder once");
        router.Configure(new ReminderOptions(PhoneFirst: false, Completion: true));
        router.SetScene("control");
        Step(working);
        Step(Done("completed"));
        Check(petNotices == 2 && router.Feed.Notice == null, "P3.3 explicit pet priority prevents double delivery");
        router.Configure(new ReminderOptions());
        Step(working);
        Step(Done("completed"));
        Check(petNotices == 2 && router.Feed.Notice == null, "P3.3 completion off by default");

        long reset = now + 300000;
        ReminderNotice Quota(double percent, long until, QuotaPeriod period = QuotaPeriod.FiveHours, string status = "ok")
        {
            var snapshot = new QuotaSnapshot { Captured = DateTimeOffset.FromUnixTimeMilliseconds(now), Source = secret };
            snapshot.Windows.Add(new QuotaWindow { Name = secret, RemainingPercent = percent, Period = period,
                Reset = DateTimeOffset.FromUnixTimeMilliseconds(until) });
            journal.Publish(snapshot, status, null, "unknown", now);
            router.Observe(journal.Snapshot, null, false, now);
            now += 5000;
            return router.Feed.Notice;
        }
        Check(Quota(19, reset) == null && Quota(18, reset) == null, "P3.3 low initial quota is a baseline");
        var severe = Quota(4, reset);
        Check(severe is { Threshold: 5, Kind: "low", Group: "codex", Period: "5h" } &&
            Quota(8, reset) == severe && Quota(4, reset + 1000) == severe, "P3.3 five percent once, jitter ignored");
        router.CheckScope(false, now + 15000);
        Check(router.Feed.Notice == null, "P3.3 stale notice expires");
        const QuotaPeriod week = QuotaPeriod.Weekly;
        Check(Quota(20, reset, week) == null && Quota(3, reset, week, "timeout") == null &&
            Quota(19.9, reset, week) is { Threshold: 20, Period: "week" },
            "P3.3 separate weekly window, strict threshold and stale timeout excluded");
        router.SetScene("quiet");
        Quota(3, reset, week);
        router.SetScene("home");
        Check(Quota(2, reset, week) == null, "P3.3 suppressed quota changes are not replayed");
        now = reset + 1;
        Check(Quota(1, reset) == null && Quota(5, reset + 600000) is { Threshold: 20 },
            "P3.3 expired limit ignored and next cycle rearms");
        router.Reset();
        Check(router.Feed == ReminderRouter.Empty, "P3.3 reset clears volatile events");

        string folder = Path.Combine(AppContext.BaseDirectory, "empty-fixture");
        using var scheduler = new AiScheduler(() => new RunningProviders(),
            () => new AiTaskMonitor(folder, folder, DateTimeOffset.UtcNow));
        scheduler.Configure(new ReminderOptions(LowQuota: false));
        scheduler.PhoneScene("home");
        Check(scheduler.Active && !scheduler.QuotaNeeded && scheduler.Cadence == 300000 && !PetModule.Running,
            "P3.3 phone waiting-only subscription avoids CLI and artwork");
        scheduler.Configure(new ReminderOptions());
        Check(scheduler.QuotaNeeded && scheduler.Cadence == 300000, "P3.3 quota subscription uses background cadence");
        scheduler.PhoneScene("game");
        Check(!scheduler.QuotaNeeded && scheduler.Active, "P3.3 panel-only game defers CLI, keeps waits");
        scheduler.Configure(new ReminderOptions(false, false, false));
        Check(!scheduler.Active, "P3.3 disabling all reminders removes background demand");
        scheduler.View(true, true, false);
        scheduler.PhoneScene("offline");
        Check(scheduler.Active && scheduler.QuotaNeeded, "P3.3 independent desktop demand survives USB removal");
        scheduler.View(true, false, false);
        Check(!scheduler.Active && scheduler.Router.Feed == ReminderRouter.Empty,
            "P3.3 last subscriber stops scheduler and clears feed");
        Streaming(folder);
    }

    private static void Streaming(string folder)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "rollout-stream.jsonl");
        const string token = """
        {"type":"event_msg","timestamp":"2026-11-30T16:48:47Z","payload":{"type":"token_count","rate_limits":{"primary":{"used_percent":20,"window_minutes":300}}}}
        """;
        var padding = new string('x', RolloutReader.Block - 32) + "\n";
        File.WriteAllText(path, padding + token + "\n" + new string('x', 4 * RolloutReader.Block) + "\n" +
            token.Replace(":20,", ":48,") + "\n" + padding + "pending");
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var reader = new RolloutReader(head => head.IndexOf("\"token_count\""u8) >= 0);
        double? percent = null;
        int hits = 0;
        bool Visit(ReadOnlySpan<byte> line)
        {
            percent = CodexSnapshots.ScanTail(line, CancellationToken.None)?.Windows[0].RemainingPercent;
            hits++;
            return true;
        }
        long consumed = reader.Forward(stream, 0, stream.Length, false, Visit, out _);
        Check(hits == 2 && percent == 52 && consumed == stream.Length - 7,
            "P3.3 cross-block forward records and partial trailing write");
        hits = 0;
        reader.Backward(stream, 0, stream.Length, stream.Length, Visit);
        Check(hits == 1 && percent == 52 && RolloutReader.Block == 65536,
            "P3.3 latest cross-block token limit, single 64 KiB buffer");
        hits = 0;
        reader.Backward(stream, 0, stream.Length, stream.Length, Visit, new CancellationToken(true));
        Check(hits == 0, "P3.3 canceled reverse scan skips work");
        stream.Dispose();
        File.Delete(path);
    }
}
