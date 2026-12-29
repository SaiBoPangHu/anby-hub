using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using AnbyHub;
using AnbyPet;

internal static class VerifyWorkbench
{
    private static void Check(bool ok, string title)
    {
        if (!ok) throw new InvalidOperationException(title);
        Console.WriteLine("PASS " + title);
    }

    internal static void Run()
    {
        var journal = new AiJournal();
        long start = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), now = start;
        const string privateText = "PRIVATE title account project path";
        AiTaskRow Row(string state, int active = 0, int waiting = 0, long at = 0) =>
            new(privateText, privateText, state, active, waiting, at);
        AiTaskUpdate Update(AiTaskRow c, AiTaskRow a, string key = "step") =>
            new(c, a, new[] { privateText }, a.Waiting > 0 ? new[] { new AiTaskWaiting(key, privateText) } :
                Array.Empty<AiTaskWaiting>(), false);
        var q = new QuotaSnapshot { Source = privateText, Captured = DateTimeOffset.FromUnixTimeMilliseconds(start) };
        var reset = DateTimeOffset.FromUnixTimeMilliseconds(start + 120000);
        q.Windows.Add(new QuotaWindow { Name = "Claude & GPT · 周额度", Period = QuotaPeriod.Weekly,
            RemainingPercent = 42.6, Reset = reset });
        q.Windows.Add(new QuotaWindow { Name = "Gemini · 5 小时", Period = QuotaPeriod.FiveHours,
            RemainingAmount = 68 });
        q.Windows.Add(new QuotaWindow { Name = privateText, Period = QuotaPeriod.Other,
            RemainingPercent = double.NaN, RemainingAmount = double.PositiveInfinity });
        AiBoard Step(AiTaskUpdate update, string quotaState = "ok")
        {
            journal.Observe(update, now);
            journal.Publish(null, "unknown", q, quotaState, now);
            now += 5000;
            return journal.Snapshot;
        }
        var working = Row("running", 1);
        var waiting = Row("waiting", 1, 1);
        var both = Update(working, waiting);
        var first = Step(both);
        var second = Step(both);
        Check(first.CheckedAt == start && second.CheckedAt == start + 5000 && first.Revision == second.Revision &&
            first.Revision > 0 && first.Revision < 9007199254740992L && second.History.Length == 0,
            "initial baseline, checked timestamp, stable JS revision");
        var values = second.Services[1].Limits;
        Check(values.Length == 3 && values[0] == new AiLimit("gemini", "5h", null, 68, 0) &&
            values[1] == new AiLimit("claude", "week", 42.6, null, reset.ToUnixTimeMilliseconds()) &&
            values[2] == new AiLimit("other", "other", null, null, 0),
            "model grouping, amount-only, finite numbers");
        Check(!JsonSerializer.Serialize(second).Contains("PRIVATE"), "snapshot has no source text, titles or keys");
        var changed = Step(Update(working, waiting, "another"));
        Check(changed.History.Single().State == "waiting" && changed.Services[1].Since > first.Services[1].Since &&
            changed.Revision > second.Revision && first.History.Length == 0, "waiting identity changed, old DTO stable");
        var resumed = Step(Update(working, working));
        Check(resumed.History[0].State == "running" && resumed.History.Length == 2, "waiting resumed once");
        var finished = Update(Row("completed", at: now - 500), Row("ended", at: now - 400));
        var done = Step(finished);
        Check(done.History[0].State == "ended" && done.History[1].State == "completed" &&
            done.Services[0].Since == done.History[1].At && Step(finished).Revision == done.Revision,
            "terminal statuses, correct event times and no duplicate");
        Step(Update(working, working));
        var failed = Update(Row("failed", at: now), Row("interrupted", at: now));
        var timeout = Step(failed, "timeout");
        Check(timeout.Services[0].State == "failed" && timeout.Services[1].State == "interrupted" &&
            timeout.Services[1].QuotaState == "timeout" && timeout.Services[1].Limits[1].Percent == 42.6 &&
            timeout.History.Any(e => e.State == "quotaTimeout") && Step(failed, "timeout").Revision == timeout.Revision,
            "failed and interrupted separate from stale timeout data");
        Check(Step(failed).History[0].State == "quotaRecovered", "recovery event");
        now = reset.ToUnixTimeMilliseconds();
        var expired = Step(failed);
        Check(expired.Services[1].Limits[1].Percent == null && expired.Services[1].Limits[0].Amount == 68 &&
            first.Services[1].Limits[1].Percent == 42.6, "only expired window loses its value");
        for (int i = 0; i < 26; i++) Step(Update(i % 2 == 0 ? working : Row("idle"), working));
        var history = journal.Snapshot.History;
        Check(history.Length == 20 && history[0].At > history[19].At, "history capped at 20 newest activities");
        now += 86400001;
        var nextDay = Step(Update(Row("idle"), working));
        Check(nextDay.History.Length == 0 && nextDay.Services[1].QuotaState == "cached", "24 hour expiry");
        var current = Step(both);
        journal.Clear();
        Check(journal.Snapshot.History.Length == 0 && journal.Snapshot.Revision > current.Revision &&
            journal.Snapshot.Services[1].State == "waiting", "clear history leaves active waiting unchanged");

        // No live providers, network, USB endpoints or pet assets are used.
        int detects = 0;
        string folder = Path.Combine(AppContext.BaseDirectory, "empty-fixture");
        using var scheduler = new AiScheduler(() => { detects++; return new RunningProviders(); },
            () => new AiTaskMonitor(folder, folder, DateTimeOffset.UtcNow));
        Check(!scheduler.Active && detects == 0 && !PetModule.Running, "no AI polling by default");
        scheduler.View(false, true, false);
        var initial = scheduler.Journal.Snapshot;
        Check(scheduler.Active && detects == 1 && !PetModule.Running && scheduler.Cadence == 180000 &&
            initial.Services.All(s => s.State == "offline" && s.QuotaState == "offline"), "A96 alone");
        scheduler.View(true, true, true);
        for (int i = 0; i < 60; i++)
            scheduler.View(false, true, i % 2 == 0);
        Check(detects == 1 && scheduler.Cadence == 60000 && scheduler.Journal.Snapshot.Revision == initial.Revision,
            "shared desktop + phone, no duplicate probes");
        scheduler.View(false, false, false);
        Check(scheduler.Active && scheduler.Cadence == 60000 && !PetModule.Running, "desktop alone");
        scheduler.View(true, false, false);
        scheduler.ProviderChanged();
        Check(!scheduler.Active && detects == 1 && scheduler.Journal.Snapshot.CheckedAt == 0, "last subscriber pauses all");
        scheduler.View(true, true, false);
        var after = scheduler.Journal.Snapshot;
        Check(detects == 2 && after.History.Length == 0 && after.CheckedAt > 0, "resume without replay");
        Check(Task.Run(() => ReferenceEquals(after, scheduler.Journal.Snapshot)).Result, "USB worker atomic read");

        Workbench.Start();
        Workbench.ClearHistory();
        Check(!PetModule.Running && Workbench.Snapshot.Services.Length == 2, "host startup remains lazy");
        Workbench.Stop();
        Check(Workbench.Snapshot.CheckedAt == 0, "host shutdown clears live view");
    }
}
