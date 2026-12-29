using System;
using System.Collections.Generic;
using System.Threading;
using AnbyPet;

namespace AnbyHub
{
    // Only the count and fixed identifiers may leave the desktop.
    public sealed record ReminderOptions(bool Waiting = true, bool Completion = false,
        bool LowQuota = true, bool PhoneFirst = true);
    public sealed record ReminderNotice(long Seq, string Id, string Kind, string Group, string Period, int Threshold);
    public sealed record ReminderFeed(int Waiting, ReminderNotice Notice);

    // One STA owner. Reading the USB snapshot or opening a view never consumes or
    // acknowledges a provider's prompt. Only the next authoritative poll can do so.
    internal sealed class ReminderRouter
    {
        internal static readonly ReminderFeed Empty = new(0, null);
        internal ReminderFeed Feed => Volatile.Read(ref feed);
        internal ReminderOptions Options { get; private set; } = new();
        internal string Scene { get; private set; } = "offline";
        internal bool Listening => Scene != "offline" && (Options.Waiting || Options.Completion || Options.LowQuota);

        private enum Target { None, Muted, Board, Phone, Pet }
        private readonly record struct Window(long Captured, long Reset, int Threshold);
        private readonly Dictionary<(string Id, string Group, string Period), Window> windows = new();
        private readonly long[] terminalAt = new long[2];
        private readonly HashSet<string> claimed = new(StringComparer.Ordinal);
        private AiTaskWaiting[] petWaiting = Array.Empty<AiTaskWaiting>();
        private ReminderFeed feed = Empty;
        private AiBoard previous = AiJournal.Empty;
        private Target target;
        private bool haveWaitingSample;
        private long petNoticeUntil;
        private static long sequence;
        private readonly Func<bool> muted;
        private readonly Action<AiTaskWaiting[], ReminderNotice> display;
        private readonly Action hide;

        internal ReminderRouter(Func<bool> muted, Action<AiTaskWaiting[], ReminderNotice> display, Action hide)
        {
            this.muted = muted;
            this.display = display;
            this.hide = hide;
        }

        private void Publish(int count, ReminderNotice notice)
        {
            if (feed.Waiting != count || feed.Notice != notice)
                Volatile.Write(ref feed, new ReminderFeed(count, notice));
        }

        private void Silence()
        {
            if (target == Target.Pet) hide();
            target = Target.None;
            petNoticeUntil = 0;
            petWaiting = Array.Empty<AiTaskWaiting>();
            Publish(feed.Waiting, null);
        }

        internal void Reset()
        {
            Silence();
            previous = AiJournal.Empty;
            windows.Clear();
            Array.Clear(terminalAt);
            claimed.Clear();
            haveWaitingSample = false;
            Volatile.Write(ref feed, Empty);
        }

        internal void DismissPet()
        {
            // Keep the keys claimed until the provider clears the waits.
            if (target != Target.Pet) return;
            petNoticeUntil = 0;
            petWaiting = Array.Empty<AiTaskWaiting>();
        }

        internal void Configure(ReminderOptions options)
        {
            if (Options == options) return;
            Options = options;
            Silence();
        }

        internal void SetScene(string scene)
        {
            if (scene is not ("home" or "control" or "game" or "quiet" or "workbench")) scene = "offline";
            if (scene == Scene) return;
            Scene = scene;
            Silence();
        }

        private Target Destination(bool hasPet)
        {
            if (Scene is "quiet" or "game" || muted()) return Target.Muted;
            if (Scene == "workbench") return Target.Board;
            if (Scene != "offline" && (Options.PhoneFirst || !hasPet)) return Target.Phone;
            return hasPet ? Target.Pet : Target.None;
        }

        // Don't keep a transient alive after a scene change or a game starting.
        internal void CheckScope(bool hasPet, long now)
        {
            if (target == Target.None) return;
            if (feed.Notice is { } notice && now - notice.Seq >= 15000) Publish(feed.Waiting, null);
            bool petActive = target == Target.Pet && (petWaiting.Length > 0 || petNoticeUntil > now);
            if ((feed.Notice != null || petActive) && Destination(hasPet) != target) Silence();
        }

        private static ReminderNotice Notice(long now, AiService service, string kind, AiLimit limit = null, int threshold = 0)
        {
            sequence = Math.Max(sequence + 1, now);
            return new ReminderNotice(sequence, service.Id, kind, limit?.Group ?? "", limit?.Period ?? "", threshold);
        }

        private ReminderNotice CheckQuota(AiService service, long now)
        {
            if (service.QuotaState != "ok" || service.Captured <= 0) return null;
            ReminderNotice result = null;
            foreach (var limit in service.Limits)
            {
                if (limit.Percent is not double percent || limit.Reset != 0 && limit.Reset <= now) continue;
                var key = (service.Id, limit.Group, limit.Period);
                bool known = windows.TryGetValue(key, out var prior);
                if (known && prior.Captured >= service.Captured) continue;
                int threshold = percent < 5 ? 5 : percent < 20 ? 20 : 0;
                // CLI time estimates may drift by a few seconds between reads.
                bool sameCycle = Math.Abs(prior.Reset - limit.Reset) <= 3000 && (prior.Reset == 0 || prior.Reset > now);
                int already = sameCycle ? prior.Threshold : 0;
                bool crossed = threshold != 0 && (already == 0 || threshold < already);
                windows[key] = new Window(service.Captured, limit.Reset, crossed ? threshold : already);
                // The first valid reading is a baseline, even after a timeout.
                if (known && crossed && Options.LowQuota && (result == null || threshold < result.Threshold))
                    result = Notice(now, service, "low", limit, threshold);
            }
            return result;
        }

        private ReminderNotice Changes(AiBoard board, long now)
        {
            ReminderNotice completion = null, low = null;
            for (int i = 0; i < board.Services.Length; i++)
            {
                var row = board.Services[i];
                var prior = previous.Services[i];
                if (row == prior) continue;
                if (row.State is "completed" or "ended" or "failed" or "interrupted" && row.Since > terminalAt[i])
                {
                    terminalAt[i] = row.Since;
                    if (Options.Completion && prior.State is not ("unknown" or "offline") &&
                        row.Since >= prior.Since - 5000 && now - row.Since <= 30000)
                        completion = Notice(now, row, row.State);
                }
                var next = CheckQuota(row, now);
                if (next != null && (low == null || next.Threshold < low.Threshold)) low = next;
            }
            return low ?? completion;
        }

        // A prompt assigned to the phone must not become a popup on disconnect.
        // A new prompt first seen in a game is deferred until a fresh poll outside
        // the game confirms it still exists. Never replay expired terminal events.
        private void Waiting(AiTaskWaiting[] current, bool baseline)
        {
            if (current.Length == 0)
            {
                claimed.Clear();
                petWaiting = Array.Empty<AiTaskWaiting>();
                return;
            }

            static bool Contains(AiTaskWaiting[] rows, string key)
            {
                foreach (var row in rows) if (row.Key == key) return true;
                return false;
            }

            bool changed = current.Length != claimed.Count;
            if (!changed)
                foreach (var item in current)
                    if (!claimed.Contains(item.Key)) { changed = true; break; }
            if (!changed) return;
            claimed.RemoveWhere(key => !Contains(current, key));
            List<AiTaskWaiting> visible = null;
            foreach (var item in current)
            {
                if (target == Target.Muted && !baseline && Options.Waiting) continue;
                bool first = claimed.Add(item.Key);
                if (target == Target.Pet && !baseline && Options.Waiting && (first || Contains(petWaiting, item.Key)))
                    (visible ??= new()).Add(item);
            }
            petWaiting = visible?.ToArray() ?? Array.Empty<AiTaskWaiting>();
        }

        internal void Observe(AiBoard board, AiTaskUpdate tasks, bool hasPet, long now)
        {
            var candidate = Changes(board, now);
            int count = board.Services[0].Waiting + board.Services[1].Waiting;
            var waiting = tasks?.Rows[1].State != "unknown" ? tasks?.Waiting : null;
            var before = petWaiting;
            if (candidate != null || count > 0 || petWaiting.Length > 0)
            {
                var next = Destination(hasPet);
                if (next != target) Silence();
                target = next;
            }
            if (waiting != null)
            {
                Waiting(waiting, !haveWaitingSample);
                haveWaitingSample = true;
            }
            previous = board;
            var active = target == Target.Phone ? candidate ?? feed.Notice : null;
            Publish(count, active);
            if (target == Target.Pet && (candidate != null || before != petWaiting))
            {
                if (candidate != null) petNoticeUntil = now + 6500;
                display(petWaiting, candidate);
            }
        }
    }
}
