// Compile alongside src/*.cs with /target:exe /main:AnbyPet.VerifyTaskMonitor
// and the normal framework references. All input is synthetic, in a unique
// directory next to this test executable. Never construct the live TrayApp.
using System;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Text;

namespace AnbyPet
{
    internal static class VerifyTaskMonitor
    {
        private static int passed;
        private static void Check(bool ok, string title)
        {
            if (!ok) throw new InvalidOperationException(title);
            Console.WriteLine("PASS " + title);
            passed++;
        }

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open(byte[] path, out IntPtr db);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_exec(IntPtr db, byte[] sql, IntPtr cb, IntPtr state, IntPtr err);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr db);

        private static void Write(string path, string sql)
        {
            IntPtr db;
            if (sqlite3_open(Encoding.UTF8.GetBytes(path + "\0"), out db) != 0) throw new Exception("fixture open");
            try
            {
                if (sqlite3_exec(db, Encoding.UTF8.GetBytes(sql + "\0"), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) != 0)
                    throw new Exception("fixture SQL");
            }
            finally { sqlite3_close(db); }
        }

        private static object Field(object obj, string field)
        {
            return obj.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(obj);
        }

        private static string Event(DateTimeOffset now, string evt, string id)
        {
            return "{\"type\":\"event_msg\",\"timestamp\":\"" + now.ToString("o") +
                "\",\"payload\":{\"type\":\"" + evt + "\",\"turn_id\":\"" + id + "\"}}\n";
        }

        internal static void Main()
        {
            string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tasks-" + Guid.NewGuid().ToString("N"));
            DateTimeOffset now = DateTimeOffset.UtcNow;
            string today = Path.Combine(folder, "sessions", now.LocalDateTime.ToString(@"yyyy\\MM\\dd", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(today);
            string db = Path.Combine(folder, "conversation_summaries.db");
            string index = Path.Combine(folder, "state_99.sqlite");
            string file = Path.Combine(today, "rollout-real.jsonl"), sub = Path.Combine(today, "rollout-sub.jsonl");
            File.WriteAllText(sub, Event(now, "task_complete", "subtask"));
            Write(index, "CREATE TABLE threads(rollout_path,source,archived,updated_at); INSERT INTO threads VALUES('" +
                sub.Replace("'", "''") + "','subagent',0,1);");
            Write(db, "CREATE TABLE conversation_summaries(conversation_id,status,not_fully_idle,killed," +
                "last_user_input_step_index,last_user_input_time,last_modified_time,step_count,title,preview,raw_summary,parent_conversation_id);");
            var monitor = new AiTaskMonitor(folder, folder, now.AddMinutes(-1));
            Func<int, AiTaskUpdate> read = t => monitor.Poll(true, true, now.AddSeconds(t));
            var result = read(0);
            Check(result.Notices.Length == 0, "SQLite subagent filtered");
            Check(AiTaskMonitor.ProcessIntervalMs(result.Rows, false) == 15000 &&
                AiTaskMonitor.ProcessIntervalMs(result.Rows, true) == 5000, "idle and panel cadence");
            object c = Field(monitor, "codex"), a = Field(monitor, "antigravity");
            object c0 = Field(c, "snapshot"), a0 = Field(a, "snapshot");
            read(5);
            Check(c0 != null && c0 == Field(c, "snapshot") && a0 != null && a0 == Field(a, "snapshot"), "unchanged SQLite hints reused");
            File.WriteAllText(file, Event(now, "task_started", "one"));
            result = read(10);
            Check(result.Rows[0].Active && result.Rows[0].State == "running" && result.Rows[0].Running == 1 &&
                AiTaskMonitor.ProcessIntervalMs(result.Rows, false) == 5000, "new rollout found during index reuse");
            File.AppendAllText(file, Event(now, "task_complete", "one"));
            result = read(15);
            Check(!result.Rows[0].Active && result.Rows[0].State == "completed" && result.Rows[0].EventAt == now.ToUnixTimeMilliseconds() &&
                result.Notices.Length == 1 && read(20).Notices.Length == 0, "incremental completion once");
            read(31);
            Check(a0 != Field(a, "snapshot") && c0 != Field(c, "snapshot"), "periodic rescan even with unchanged timestamps");
            string stamp = now.ToString("o");
            Write(db, "INSERT INTO conversation_summaries VALUES('id','CASCADE_RUN_STATUS_IDLE',0,0,0,'" + stamp +
                "','" + stamp + "',3,'Task','',NULL,'');");
            result = read(35);
            Check(result.Notices.Length == 0 && Field(a, "snapshot") == null, "short turn awaits second observation");
            Check(read(40).Notices.Length == 1 && read(45).Notices.Length == 0, "stable short turn reported exactly once");
            Write(db, "UPDATE conversation_summaries SET last_user_input_step_index=4, step_count=6," +
                "raw_summary=x'42021001',status='CASCADE_RUN_STATUS_RUNNING';");
            File.SetLastWriteTimeUtc(db, now.UtcDateTime.AddSeconds(50));
            result = read(50);
            Check(result.Waiting.Length == 1 && result.Rows[1].Attention && result.Rows[1].State == "waiting" &&
                result.Rows[1].Waiting == 1 && result.Rows[1].Running == 0 && read(55).Waiting.Length == 1,
                "waiting prompt remains active and does not count as running");
            Write(db, "UPDATE conversation_summaries SET raw_summary=NULL;");
            result = read(60);
            Check(result.Waiting.Length == 0 && result.Rows[1].Active, "prompt cleared when work resumes");
            Write(db, "UPDATE conversation_summaries SET raw_summary=x'E00101',status='CASCADE_RUN_STATUS_IDLE';");
            result = read(65);
            Check(result.Failed && result.Rows[1].State == "failed" && !read(70).Failed, "failed turn exactly once");
            var stopped = monitor.Poll(false, false, now.AddSeconds(75));
            Check(!stopped.Rows[0].Active && !stopped.Rows[1].Active && Field(a, "snapshot") == null &&
                Field(c, "snapshot") == null, "provider stop invalidates both caches");
            Check(read(80).Notices.Length == 0 && !read(85).Failed, "reopen without replay");
            File.Move(db, db + ".held");
            Check(read(90).Rows[1].Status.Contains("暂不可读"), "missing database detected");
            File.Move(db + ".held", db);
            read(95);
            Check(Field(a, "snapshot") != null, "database recovered");
            object before = Field(c, "snapshot");
            Write(index, "DELETE FROM threads;");
            File.SetLastWriteTimeUtc(index, now.UtcDateTime.AddSeconds(100));
            Check(read(100).Notices.Length == 1 && Field(c, "snapshot") != before, "index update invalidates role hints");
            LongTurns(folder, now);
            Console.WriteLine(passed + " offline task checks passed");
        }

        private static void LongTurns(string root, DateTimeOffset now)
        {
            string folder = Path.Combine(root, "long-turns");
            string today = Path.Combine(folder, "sessions", now.LocalDateTime.ToString(@"yyyy\\MM\\dd", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(today);
            string file = Path.Combine(today, "rollout-long.jsonl");
            const int block = 2 * 1024 * 1024;
            var write = new string('x', block - 1) + "\n";
            string started = Event(now.AddMinutes(-20), "task_started", "root");
            File.WriteAllText(file, started);
            for (int i = 0; i < 4; i++) File.AppendAllText(file, write);
            File.AppendAllText(file, Event(now, "task_complete", "child").Replace("\"turn_id\"", "\"root_turn_id\":\"root\",\"turn_id\""));
            File.AppendAllText(file, write);
            string stale = Path.Combine(today, "rollout-stale.jsonl");
            File.WriteAllText(stale, Event(now.AddDays(-2), "task_started", "stale") + write);
            File.WriteAllText(Path.Combine(today, "rollout-child.jsonl"),
                "{\"type\":\"session_meta\",\"payload\":{\"parent_thread_id\":\"root\"}}\n" + started + write);
            var monitor = new AiTaskMonitor(folder, folder, now);
            var observed = monitor.Poll(true, false, now);
            Check(observed.Rows[0].Running == 1 && observed.Notices.Length == 0,
                "cold restart recovers root start 10 MiB back, excludes stale + child tasks");
            File.AppendAllText(file, Event(now.AddSeconds(1), "task_complete", "root"));
            Check(monitor.Poll(true, false, now.AddSeconds(2)).Rows[0].State == "completed",
                "recovered turn clears on incremental completion");
            File.AppendAllText(file, write + write);
            monitor = new AiTaskMonitor(folder, folder, now);
            observed = monitor.Poll(true, false, now.AddSeconds(3));
            Check(observed.Rows[0].State == "completed" && observed.Notices.Length == 0,
                "latest root completion wins with no replay on restart");
            // The newest transition starts 32 bytes before the first 2 MiB tail.
            File.WriteAllText(file, started + write.Substring(started.Length - 32));
            monitor = new AiTaskMonitor(folder, folder, now);
            Check(monitor.Poll(true, false, now.AddSeconds(5)).Rows[0].Running == 1,
                "split status header at bootstrap boundary");
            File.AppendAllText(file, Event(now, "turn_aborted", "root") + write + write);
            Check(monitor.Poll(true, false, now.AddSeconds(10)).Rows[0].State == "interrupted",
                "missed range finds latest root abort");
            File.Delete(file);
            File.Delete(stale);
            File.Delete(Path.Combine(today, "rollout-child.jsonl"));
        }
    }
}
