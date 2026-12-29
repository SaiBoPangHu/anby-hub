using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using AnbyPet;

namespace AnbyHub
{
    // This is also the boundary for the USB feed. Only fixed identifiers, timestamps,
    // status codes and amounts may cross it. Do not expose PanelData or raw CLI fields.
    public sealed record AiBoard(long Revision, long CheckedAt, AiService[] Services, AiEvent[] History);
    public sealed record AiService(string Id, string State, int Active, int Waiting, long Since,
        long Captured, string QuotaState, AiLimit[] Limits);
    public sealed record AiLimit(string Group, string Period, double? Percent, double? Amount, long Reset);
    public sealed record AiEvent(long At, string Id, string State);

    // Single writer on the UI thread. Each published DTO graph is read-only for its
    // entire lifetime; later polls replace arrays, never their elements.
    internal sealed class AiJournal
    {
        private const long Day = 86400000;
        private static long revision = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        private static readonly string[] Ids = { "codex", "antigravity" };
        private static long NextRevision() => Interlocked.Increment(ref revision);
        private static AiService Initial(string id) =>
            new(id, "unknown", 0, 0, 0, 0, "unknown", Array.Empty<AiLimit>());
        internal static readonly AiBoard Empty = new(NextRevision(), 0,
            new[] { Initial(Ids[0]), Initial(Ids[1]) }, Array.Empty<AiEvent>());
        private AiBoard current = Empty;
        internal AiBoard Snapshot => Volatile.Read(ref current);

        private readonly List<AiEvent> history = new(20);
        private readonly AiService[] states = { Initial(Ids[0]), Initial(Ids[1]) };
        private readonly string[] quotaIssue = new string[2];
        private readonly QuotaSnapshot[] inputs = new QuotaSnapshot[2];
        private readonly long[] expires = new long[2];
        private readonly long[] lastTerminal = new long[2];
        private string[] waitingIds = Array.Empty<string>();
        private long checkedAt;
        private bool historyChanged;

        // The first known state after a monitoring gap is a baseline, not an event.
        internal void ResetBaseline()
        {
            for (int i = 0; i < states.Length; i++)
            {
                states[i] = Initial(Ids[i]);
                lastTerminal[i] = 0;
                quotaIssue[i] = null;
                inputs[i] = null;
                expires[i] = 0;
            }
            waitingIds = Array.Empty<string>();
            checkedAt = 0;
        }

        private void Remember(long at, int index, string state)
        {
            var item = new AiEvent(at, Ids[index], state);
            if (history.Contains(item)) return;
            int pos = history.FindIndex(e => e.At <= at);
            history.Insert(pos < 0 ? history.Count : pos, item);
            if (history.Count > 20) history.RemoveAt(20);
            historyChanged = true;
        }

        internal void Observe(AiTaskUpdate update, long now)
        {
            checkedAt = now;
            for (int i = 0; i < states.Length; i++)
            {
                var row = update.Rows[i];
                var prev = states[i];
                int waiting = row.State == "unknown" ? prev.Waiting : row.Waiting;
                bool changed = prev.State != row.State || prev.Active != row.Running ||
                    prev.Waiting != waiting || (row.EventAt > 0 && row.EventAt != prev.Since);
                if (i == 1 && row.State != "unknown")
                {
                    var ids = update.Waiting.Length == 0 ? Array.Empty<string>() :
                        update.Waiting.Select(w => w.Key).OrderBy(k => k, StringComparer.Ordinal).ToArray();
                    changed |= !waitingIds.SequenceEqual(ids);
                    waitingIds = ids;
                }
                if (!changed) continue;
                // A prior result can resurface when activity stops. Don't log it as a
                // fresh completion if a provider loses a trace or comes back online.
                var since = row.EventAt > 0 ? Math.Min(row.EventAt, now) : now;
                bool fresh = row.EventAt == 0 || (row.EventAt > lastTerminal[i] &&
                    prev.State != "offline" && row.EventAt >= prev.Since - 5000);
                if (prev.State != "unknown" && fresh)
                    Remember(since, i, row.State);
                lastTerminal[i] = Math.Max(lastTerminal[i], row.EventAt);
                states[i] = prev with { State = row.State, Active = row.Running, Waiting = waiting, Since = since };
            }
        }

        private static string Group(string label)
        {
            // The cache can contain arbitrary model names, account aliases or paths.
            // Only the known group identifiers belong on a phone.
            string group = label == null ? "" : label.Split('·', 2)[0].Trim();
            if (group.Equals("Gemini", StringComparison.OrdinalIgnoreCase)) return "gemini";
            if (group.Equals("Claude & GPT", StringComparison.OrdinalIgnoreCase)) return "claude";
            return "other";
        }

        internal static AiLimit[] Limits(int index, QuotaSnapshot quota, long now)
        {
            if (quota == null) return Array.Empty<AiLimit>();
            var list = new List<AiLimit>(8);
            foreach (var w in quota.Windows)
            {
                var group = index == 0 ? "codex" : Group(w.Name);
                var period = w.Period switch { QuotaPeriod.FiveHours => "5h", QuotaPeriod.Weekly => "week", _ => "other" };
                long reset = w.Reset?.ToUnixTimeMilliseconds() ?? 0;
                double? pct = w.RemainingPercent is >= 0 and <= 100 ? w.RemainingPercent : null;
                double? amount = w.RemainingAmount is >= 0 and <= double.MaxValue ? w.RemainingAmount : null;
                if (reset != 0 && reset <= now) pct = amount = null;
                list.Add(new AiLimit(group, period, pct, amount, reset));
                if (list.Count == 12) break;
            }
            return list.OrderBy(l => l.Group == "gemini" ? 0 : l.Group == "other" ? 2 : 1)
                .ThenBy(l => l.Period == "5h" ? 0 : l.Period == "week" ? 1 : 2).ToArray();
        }

        private AiService Merge(int index, QuotaSnapshot quota, string state, long now)
        {
            var captured = quota?.Captured.ToUnixTimeMilliseconds() ?? 0;
            if (state == "ok" && now - captured > 330000) state = "cached";
            if (state is "timeout" or "error")
            {
                if (quotaIssue[index] != state)
                    Remember(now, index, state == "timeout" ? "quotaTimeout" : "quotaError");
                quotaIssue[index] = state;
            }
            else if (state is "ok" or "offline")
            {
                if (state == "ok" && quotaIssue[index] != null) Remember(now, index, "quotaRecovered");
                quotaIssue[index] = null;
            }
            // Pollers replace complete snapshots. Reusing converted windows until
            // their next expiry avoids re-sorting both providers on every task tick.
            var prior = current.Services[index];
            var limits = prior.Limits;
            if (!ReferenceEquals(inputs[index], quota) || now >= expires[index])
            {
                var updated = Limits(index, quota, now);
                if (!limits.SequenceEqual(updated)) limits = updated;
                inputs[index] = quota;
                expires[index] = long.MaxValue;
                foreach (var limit in updated)
                    if (limit.Reset > now) expires[index] = Math.Min(expires[index], limit.Reset);
            }
            var source = states[index];
            if (prior.State == source.State && prior.Active == source.Active && prior.Waiting == source.Waiting &&
                prior.Since == source.Since && prior.Captured == captured && prior.QuotaState == state &&
                prior.Limits == limits) return prior;
            return source with { Captured = captured, QuotaState = state, Limits = limits };
        }

        internal void Publish(QuotaSnapshot codex, string firstState, QuotaSnapshot agy, string secondState, long now)
        {
            var first = Merge(0, codex, firstState, now);
            var second = Merge(1, agy, secondState, now);
            while (history.Count != 0 && history[^1].At < now - Day)
            {
                history.RemoveAt(history.Count - 1);
                historyChanged = true;
            }
            var rows = first == current.Services[0] && second == current.Services[1] ?
                current.Services : new[] { first, second };
            bool changed = historyChanged || current.Services != rows;
            if (!changed && current.CheckedAt == checkedAt) return;
            Volatile.Write(ref current, new AiBoard(changed ? NextRevision() : current.Revision,
                checkedAt, rows, historyChanged ? history.ToArray() : current.History));
            historyChanged = false;
        }

        internal void Clear()
        {
            if (history.Count == 0 && current.History.Length == 0) return;
            history.Clear();
            historyChanged = false;
            Volatile.Write(ref current, current with { Revision = NextRevision(), History = Array.Empty<AiEvent>() });
        }
    }
}
