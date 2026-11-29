// chatinc (memsql 읽기 기본 켬 준비, HEAD 2026-11-25; design work/2026-11/2026-11-25-memsql읽기-기본켬-준비/design.md 2.3-2.8): the
// attach snapshot's talk part read on from each member's cursor (AIMemApply.Talk), in chunks (AIMemFeed.TalkAgain on More),
// against the whole read of before. Every scene runs twice: the incremental database (small chunks, the next chunk posted
// from the ACK as the game's Pump does, other batches in between) and the reference database (the cursor taken off the
// member's talk events before each attach, one chunk: the read from the file's start, the code path of before). Their
// utterances (id, file_line, line_json, put in by a talk part or live) and audience rows (id, member, relation, play) must
// be the same — committed_sequence aside (the chunks take other numbers). Real winsqlite3.
//   MDB-TI1 random scenes: file-only lines (a play with memsql off), live lines (W9), attaches, events, writer restarts
//          (a stop in the middle of the chunks), the file cut / its tail line changed / rewritten, duplicate ids, junk lines
//   MDB-TI2 the cursor not to be trusted: the file shorter, the same size with other bytes, larger with other bytes, a BOM,
//          a half line at the attach
//   MDB-TI3 two members with different cursors; MDB-TI4 nothing new: no talk event, no event file read; MDB-TI5 a stop in the
//          middle of the chunks with other batches flowing (the real writer thread): nothing but talk lost, the next attach
//          goes on from the cursor; MDB-TI7 a world change (two databases, each its own cursor)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

public static class MemTalkIncTests
{
    private static void C(bool ok, string what) => Program.Check(ok, what);
    private static AISqlite Ro(string path) => AISqlite.Open(path, create: false, readOnly: true);
    private static string I(double v) => v.ToString(CultureInfo.InvariantCulture);

    public static void Run()
    {
        RandomScenes(); Untrusted(); TwoMembers(); NothingNew(); StopMidway(); WorldChange(); Reader(); LongLines(); HalfWayClosed(); KnownBeforeThrow();
    }

    // ------------------------------------------------------------------ the scene: one world, two databases

    private sealed class Scene
    {
        public readonly string WorldId, Dir, Chat, DbInc, DbRef;
        public AIMemWriter WInc, WRef;
        public AIMemFeed WorldInc, WorldRef;
        public readonly Dictionary<string, AIMemFeed> FInc = new Dictionary<string, AIMemFeed>(), FRef = new Dictionary<string, AIMemFeed>();
        public readonly List<AIMemAck> Acks = new List<AIMemAck>();
        public readonly HashSet<string> Attached = new HashSet<string>();
        public readonly Dictionary<string, long> NextEv = new Dictionary<string, long>();
        public static readonly string[] Members = { "a", "b", "c" };
        public static readonly Dictionary<string, double> Off = new Dictionary<string, double> { ["a"] = 900, ["b"] = 500, ["c"] = 100 };
        public long T = 10000;
        public int Line;
        public readonly List<string> Ids = new List<string>();
        public readonly Random R;
        public int ChunkLines; public long ChunkBytes;
        public int Attaches, Chunks, Restarts;
        public bool Ref = true;   // false: the reference database left out (a count of this writer's own reads)
        public readonly List<string> Trace = new List<string>();

        public Scene(int seed, string worldId = MemDbTests.World, int chunkLines = 3, long chunkBytes = 1 << 20, bool bom = false)
        {
            R = new Random(seed); WorldId = worldId; ChunkLines = chunkLines; ChunkBytes = chunkBytes;
            string root = MemDbTests.TempRoot();
            Dir = Path.Combine(root, "AIPlayers", worldId);
            foreach (var m in Members) { Directory.CreateDirectory(Path.Combine(Dir, m)); NextEv[m] = 1; }
            Chat = Path.Combine(Dir, AIChatFile.FileName);
            if (bom) File.WriteAllBytes(Chat, new byte[] { 0xEF, 0xBB, 0xBF });
            DbInc = Path.Combine(root, "inc", AIMemDb.FileName); DbRef = Path.Combine(root, "ref", AIMemDb.FileName);
            Directory.CreateDirectory(Path.GetDirectoryName(DbInc)); Directory.CreateDirectory(Path.GetDirectoryName(DbRef));
            Writers();
        }

        private void Writers()
        {
            WInc = new AIMemWriter(DbInc, WorldId, sync: true) { RetryDelaysMs = new[] { 20 }, BusyMs = 50, TalkChunkLines = ChunkLines, TalkChunkBytes = ChunkBytes };
            WInc.OnAck = a => { if (a.More) Acks.Add(a); };
            WRef = new AIMemWriter(DbRef, WorldId, sync: true) { RetryDelaysMs = new[] { 20 }, BusyMs = 50, TalkChunkLines = int.MaxValue, TalkChunkBytes = long.MaxValue };
            WorldInc = new AIMemFeed(WInc, null); WorldRef = new AIMemFeed(WRef, null);
            FInc.Clear(); FRef.Clear(); Attached.Clear(); Acks.Clear();
        }

        // a new play: both writers stopped (the incremental one maybe in the middle of its chunks: they are not posted again)
        public void Restart() { Trace.Add("restart"); WInc.Stop(2000); WRef.Stop(2000); Writers(); Restarts++; }
        public void Stop() { WInc.Stop(2000); WRef.Stop(2000); }

        public void Event(string m, string kind = "tick")
        {
            Trace.Add($"event {m} {kind} t {T}");
            File.AppendAllText(Path.Combine(Dir, m, "events.jsonl"), "{\"id\":" + NextEv[m]++ + ",\"sess\":\"s" + m + "\",\"t\":" + T + ",\"play\":" + I(T - Off[m]) + ",\"kind\":\"" + kind + "\",\"d\":{}}\n");
            T += 3;
        }

        public string NewLine(Func<string, bool> inPlays = null, bool again = true)
        {
            T += 2 + R.Next(5);
            string id = "c." + (Line++);
            if (again && Ids.Count > 3 && R.Next(40) == 0) id = Ids[R.Next(Ids.Count)];   // an id again (the whole read keeps the first only)
            else Ids.Add(id);
            var plays = new List<string>();
            foreach (var m in Members)
            {
                if (inPlays != null && !inPlays(m)) continue;
                int k = R.Next(5);
                if (k == 0) continue;                                    // not in the world
                double p = k == 1 ? T - Off[m] + 400 + R.Next(300)        // its clock stopped (/ai off): away
                    : k == 2 ? -1                                         // unknown
                    : T - Off[m] + R.Next(-20, 20);                       // there
                plays.Add("\"" + m + "\":" + I(p));
            }
            bool member = R.Next(3) == 0; string from = member ? Members[R.Next(3)] : "host";
            string to = R.Next(3) == 0 ? "\"" + Members[R.Next(3)] + "\"" : "";
            return "{\"v\":2,\"id\":\"" + id + "\",\"sess\":\"c\",\"seq\":0,\"t\":" + T + ",\"clock\":\"\",\"play\":-1,\"play_of\":\"\",\"plays\":{" + string.Join(",", plays) + "},\"world\":\"w\",\"from_id\":\"" + from
                + "\",\"from\":\"" + from + "\",\"role\":\"" + (member ? "member" : "host") + "\",\"in_talk\":false,\"mention\":false,\"to\":[" + to + "],\"to_names\":[],\"to_all\":" + (R.Next(6) == 0 ? "true" : "false")
                + ",\"text\":\"X말 " + Line + " 한글\",\"tile\":null}";
        }

        // lines written while the database was not taking the world's talk (a play with memsql off): the file only
        public void FileLines(int k)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < k; i++)
            {
                int j = R.Next(30);
                sb.Append(j == 0 ? "not json" : j == 1 ? "" : j == 2 ? "{\"x\":1}" : NewLine()).Append(R.Next(15) == 0 ? "\r\n" : "\n");
            }
            File.AppendAllText(Chat, sb.ToString());
            Trace.Add($"file lines {k}: {sb.ToString().Replace("\n", " \\n ")}");
        }

        // a live line (W9: the world feed, its audience the attached members whose clock runs; then the file's append)
        public void Live()
        {
            string line = NewLine(again: false);   // (a live line never takes an id of the file: the ids are unique — an id again only in the file lines, for the "first only" rule)
            var run = Members.ToDictionary(m => m, m => R.Next(3) != 0);
            AIMemUtterance U() => AIChatReplay.FromFileLine(line, m => Attached.Contains(m), m => null, out _, (id, m) => (run[m], false));
            WorldInc.Utter(U()); WorldRef.Utter(U());
            File.AppendAllText(Chat, line + "\n");
            Trace.Add($"live {string.Join(",", run.Where(x => x.Value).Select(x => x.Key))}: {line}");
        }

        // a member's attach: its session_start (the time line has it), then the talk part up to the file's size now — the
        // reference with its cursor taken off (the read of before: from the file's start, one batch)
        public void Attach(string m, bool pump = true)
        {
            Event(m, "session_start");
            long size = File.Exists(Chat) ? new FileInfo(Chat).Length : 0;
            Attached.Add(m);
            Trace.Add($"attach {m} size {size}{(pump ? "" : " (chunks later)")}");
            FInc[m] = new AIMemFeed(WInc, m); FInc[m].TalkSnapshot(Chat, Path.Combine(Dir, m), T, size);
            Attaches++;
            if (pump) Pump();
            if (!Ref) return;
            WRef.Flush(2000);
            if (File.Exists(DbRef))
                using (var c = AISqlite.Open(DbRef, create: false)) c.Exec("UPDATE events SET payload_json = json_remove(payload_json, '$.cursor') WHERE kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'talk'");
            FRef[m] = new AIMemFeed(WRef, m); FRef[m].TalkSnapshot(Chat, Path.Combine(Dir, m), T, size);
        }

        // the game's Pump: each ACK with More posts that member's next chunk (at the end of the queue)
        // (review-chatinc 중요-1: a read that never ends — at most RunawayChunks a call, then Runaway and the rest left)
        public const int RunawayChunks = 2000;
        public bool Runaway;
        public void Pump(int rounds = int.MaxValue)
        {
            int n = 0;
            for (int r = 0; r < rounds && Acks.Count > 0; r++)
            {
                if (++n > RunawayChunks) { Runaway = true; Acks.Clear(); return; }
                var a = Acks[0]; Acks.RemoveAt(0); Trace.Add($"pump {a.Member}");
                if (FInc.TryGetValue(a.Member, out var f) && f.TalkAgain(a)) Chunks++;
            }
        }

        public bool Pending => Acks.Count > 0;

        // the file changed under the cursors (the ids of before are not used again: an id again AND a file edited is a case
        // the chat file never has — append only, ids unique — and the cursor rule does not cover it)
        public void Cut()
        {
            var b = File.ReadAllBytes(Chat); int n = R.Next(b.Length + 1);
            File.WriteAllBytes(Chat, b.Take(n).ToArray()); Trace.Add($"cut at {n}");
            Ids.Clear();
        }
        // a digit of the last whole line's text changed (the same size): the cursor's tail line when it is at the file's end
        public void TailEdit()
        {
            var b = File.ReadAllBytes(Chat);
            int end = Array.LastIndexOf(b, (byte)'\n'); if (end <= 0) return;
            int start = Array.LastIndexOf(b, (byte)'\n', end - 1) + 1;
            string line = Encoding.UTF8.GetString(b, start, end - start);
            int at = line.IndexOf("\"text\":\"", StringComparison.Ordinal);
            if (at < 0) return;
            int k = start + Encoding.UTF8.GetByteCount(line.Substring(0, at + 8));
            b[k] = (byte)(b[k] == (byte)'X' ? 'Y' : 'X'); Trace.Add($"tail edit at {k}");
            File.WriteAllBytes(Chat, b);
        }
        public void Rewrite()
        {
            int k = File.ReadAllLines(Chat).Length + R.Next(-3, 6);
            Line += 1000; Ids.Clear(); Trace.Add("rewrite");
            File.WriteAllText(Chat, "");
            FileLines(Math.Max(0, k));
        }
    }

    // the rows the talk part makes, committed_sequence aside: utterances (id, file_line, line_json, put in by a talk part or
    // live) and audience rows (id, member, relation, play)
    private static string Dump(string db)
    {
        if (!File.Exists(db)) return "(no database)";
        using (var c = Ro(db))
        {
            var talk = new HashSet<string>(c.Rows("SELECT committed_sequence FROM events WHERE kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'talk'").Select(r => r[0]));
            var sb = new StringBuilder();
            foreach (var r in c.Rows("SELECT utterance_id, file_line, line_json, committed_sequence FROM utterances ORDER BY utterance_id"))
                sb.Append(r[0]).Append('|').Append(r[1] ?? "∅").Append('|').Append(r[2] ?? "∅").Append('|').Append(talk.Contains(r[3]) ? "talk" : "live").Append('\n');
            sb.Append("--\n");
            foreach (var r in c.Rows("SELECT utterance_id, member_id, relation, play FROM utterance_audience ORDER BY utterance_id, member_id"))
                sb.Append(string.Join("|", r.Select(x => x ?? "∅"))).Append('\n');
            return sb.ToString();
        }
    }
    private static int Count(string db, string sql) { using (var c = Ro(db)) return (int)c.ScalarLong(sql, -1); }
    private static string FirstDiff(string a, string b)
    {
        var x = a.Split('\n'); var y = b.Split('\n');
        for (int i = 0; i < Math.Max(x.Length, y.Length); i++) { string p = i < x.Length ? x[i] : "(none)", q = i < y.Length ? y[i] : "(none)"; if (p != q) return $"line {i}: inc [{p}] ref [{q}]"; }
        return "";
    }
    private static bool Same(Scene s, out string diff)
    {
        s.WInc.Flush(2000); s.WRef.Flush(2000);
        string a = Dump(s.DbInc), b = Dump(s.DbRef);
        diff = FirstDiff(a, b);
        return a == b;
    }

    // a failed scene's steps and both databases' rows, kept in the temp folder
    private static string Keep(Scene s)
    {
        string p = Path.Combine(Path.GetTempPath(), "talkinc-trace-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".txt");
        File.WriteAllLines(p, s.Trace); File.WriteAllText(p + ".inc", Dump(s.DbInc)); File.WriteAllText(p + ".ref", Dump(s.DbRef));
        return p;
    }

    // ------------------------------------------------------------------ MDB-TI1

    private static void RandomScenes()
    {
        int scenes = 0, compared = 0, bad = 0, attaches = 0, chunks = 0, restarts = 0, rows = 0; string first = null;
        for (int seed = 1; seed <= 120; seed++)
        {
            var s = new Scene(seed, chunkLines: 1 + seed % 5, chunkBytes: seed % 3 == 0 ? 400 : 1 << 20, bom: seed % 11 == 0);
            var cut = new HashSet<string>();   // members whose chunks a restart stopped: behind until their next attach
            for (int op = 0; op < 40; op++)
            {
                int k = s.R.Next(100);
                string m = Scene.Members[s.R.Next(3)];
                if (k < 25) s.FileLines(1 + s.R.Next(8));
                else if (k < 40) s.Live();
                else if (k < 52) { if (s.Attached.Contains(m)) s.Event(m); }
                else if (k < 72) { s.Attach(m, pump: s.R.Next(3) != 0); cut.Remove(m); }
                else if (k < 84) s.Pump(1 + s.R.Next(3));
                else if (k < 89) { foreach (var a in s.Acks) cut.Add(a.Member); s.Restart(); }
                // (a file edited while a member's read is stopped half way: the lines it never reached are gone from the file, the
                // reference took them at that attach — not a comparison; the chat file is append only)
                else if (k < 92 && File.Exists(s.Chat) && cut.Count == 0) { s.Pump(); s.Cut(); }
                else if (k < 95 && File.Exists(s.Chat) && cut.Count == 0) { s.Pump(); s.TailEdit(); }
                else if (k < 97 && File.Exists(s.Chat) && cut.Count == 0) { s.Pump(); s.Rewrite(); }
                else s.FileLines(1);
                if (!s.Pending && cut.Count == 0)
                {
                    compared++;
                    if (!Same(s, out string d)) { bad++; first = first ?? $"seed {seed} op {op}: {d} (trace {Keep(s)})"; break; }
                }
            }
            // the end: every member attached once more, every chunk read
            s.Pump();
            foreach (var m in Scene.Members) { s.Attach(m); }
            compared++;
            if (!Same(s, out string d2)) { bad++; first = first ?? $"seed {seed} end: {d2} (trace {Keep(s)})"; }
            rows += Count(s.DbInc, "SELECT COUNT(*) FROM utterance_audience");
            attaches += s.Attaches; chunks += s.Chunks; restarts += s.Restarts; scenes++;
            s.Stop();
        }
        C(bad == 0 && chunks > 500 && rows > 1000, $"MDB-TI1 {scenes} random scenes: the incremental talk part (chunks of 1-5 lines / 400 bytes, other batches between, {restarts} restarts in the middle) = the whole read of before at {compared} points ({attaches} attaches, {chunks} chunks posted again, {rows} audience rows){(first != null ? " FIRST: " + first : "")}");
    }

    // ------------------------------------------------------------------ MDB-TI2

    private static string LastTalk(string db, string m)
    {
        using (var c = Ro(db)) return c.Scalar("SELECT json_extract(payload_json, '$.cursor') FROM events WHERE member_id = ? AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'talk' ORDER BY event_id DESC LIMIT 1", m) ?? "";
    }

    // the cursor of the first chunk of a member's last read (the chunks of one read: the same size at the attach)
    private static string LastRead(string db, string m)
    {
        using (var c = Ro(db))
        {
            // newest first: a chunk of the same read has the same size at the attach and starts where the one before it ended
            var r = c.Rows("SELECT json_extract(payload_json, '$.cursor'), json_extract(payload_json, '$.cursor.to'), json_extract(payload_json, '$.cursor.from'), json_extract(payload_json, '$.cursor.bytes') FROM events WHERE member_id = ? AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'talk' ORDER BY event_id DESC", m);
            if (r.Count == 0) return "";
            int i = 0; while (i + 1 < r.Count && r[i + 1][1] == r[i][1] && r[i + 1][3] == r[i][2]) i++;
            return r[i][0];
        }
    }

    private static void Untrusted()
    {
        // the file shorter than the cursor
        var s = new Scene(201); s.FileLines(12); s.Attach("a"); File.WriteAllBytes(s.Chat, File.ReadAllBytes(s.Chat).Take(1500).ToArray());
        bool shorter0 = new FileInfo(s.Chat).Length < long.Parse(System.Text.RegularExpressions.Regex.Match(LastTalk(s.DbInc, "a"), "\"bytes\":(\\d+)").Groups[1].Value);
        s.Attach("a");
        bool ok1 = Same(s, out string d1) && LastRead(s.DbInc, "a").Contains("\"reset\":\"file shorter\"") && LastRead(s.DbInc, "a").StartsWith("{\"from\":0,");
        C(ok1 && shorter0, $"MDB-TI2 the file shorter than the cursor: read again from the start (reset file shorter), the rows = the whole read's {d1}");
        s.Stop();
        // the same size, other bytes (the line before the cursor changed)
        s = new Scene(202); s.FileLines(10); s.Attach("a"); long len = new FileInfo(s.Chat).Length; s.TailEdit(); s.FileLines(3);
        s.Attach("a");
        C(Same(s, out string d2) && LastRead(s.DbInc, "a").Contains("\"reset\":\"file changed\""), $"MDB-TI2 the line before the cursor changed (same bytes up to it in number): from the start again (file changed) {d2}");
        s.Stop();
        s = new Scene(203); s.FileLines(10); File.AppendAllText(s.Chat, s.NewLine() + "\n"); s.Attach("a"); len = new FileInfo(s.Chat).Length;
        var bytes = File.ReadAllBytes(s.Chat); for (int i = 0; i < bytes.Length; i++) if (bytes[i] == (byte)'X') bytes[i] = (byte)'Y';
        File.WriteAllBytes(s.Chat, bytes);
        s.Attach("a");
        bool same3 = Same(s, out string d3);
        C(new FileInfo(s.Chat).Length == len && same3 && LastRead(s.DbInc, "a").Contains("\"reset\":\"file changed\""), $"MDB-TI2 the same size with other bytes: from the start again {d3}");
        s.Stop();
        // larger, other bytes (written again)
        s = new Scene(204); s.FileLines(8); s.Attach("a"); s.Rewrite(); s.FileLines(30);
        s.Attach("a");
        C(Same(s, out string d4) && LastRead(s.DbInc, "a").Contains("\"reset\":\"file changed\""), $"MDB-TI2 the file written again, larger: from the start again {d4}");
        s.Stop();
        // a BOM: the first line read with it taken off, a read on from the cursor never takes 3 bytes off
        s = new Scene(205, bom: true); s.FileLines(6); s.Attach("a"); s.FileLines(6); s.Attach("a"); s.FileLines(3); s.Attach("b");
        string f0 = null; using (var c = Ro(s.DbInc)) f0 = c.Scalar("SELECT utterance_id FROM utterances WHERE file_line = 0");
        C(Same(s, out string d5) && f0 != null && !LastTalk(s.DbInc, "a").Contains("reset"), $"MDB-TI2 a file with a BOM: the first line read without it ({f0}), the next read on from the cursor = the whole read {d5}");
        s.Stop();
        // a half line at the attach: not taken; the next attach takes it whole (the cursor stays before it)
        s = new Scene(206); s.FileLines(5);
        string half = s.NewLine(); File.AppendAllText(s.Chat, half.Substring(0, half.Length / 2));
        s.Attach("a");
        string c1 = LastTalk(s.DbInc, "a");
        File.AppendAllText(s.Chat, half.Substring(half.Length / 2) + "\n"); s.FileLines(2);
        s.Attach("a");
        bool took; using (var c = Ro(s.DbInc)) took = c.ScalarLong("SELECT COUNT(*) FROM utterances WHERE line_json = ?", 0, half) == 1;
        C(Same(s, out string d6) && took && c1.Contains("\"done\":true") && !LastTalk(s.DbInc, "a").Contains("reset"), $"MDB-TI2 a half line at the attach: left for the next read, then taken whole (no reset) {d6}");
        s.Stop();
    }

    // ------------------------------------------------------------------ MDB-TI3

    private static void TwoMembers()
    {
        var s = new Scene(301, chunkLines: 4);
        s.FileLines(20); s.Attach("a");                       // a alone
        s.Restart(); s.FileLines(15);                         // a play with memsql off
        s.Attach("b");                                        // b's first: the whole file
        string cb = LastTalk(s.DbInc, "b");
        s.Attach("a");                                        // a again: only what grew
        string ca = LastTalk(s.DbInc, "a");
        int bFrom = int.Parse(System.Text.RegularExpressions.Regex.Match(FirstTalk(s.DbInc, "b"), "\"from\":(\\d+)").Groups[1].Value);
        int aFrom = int.Parse(System.Text.RegularExpressions.Regex.Match(FirstTalk(s.DbInc, "a", after: 1), "\"from\":(\\d+)").Groups[1].Value);
        C(Same(s, out string d) && bFrom == 0 && aFrom > 0 && cb.Contains("\"done\":true") && ca.Contains("\"done\":true"),
            $"MDB-TI3 two members: b's first attach reads the whole file (from 0), a's second only from its own cursor (byte {aFrom}); the rows = the whole read's {d}");
        s.Stop();
    }
    // the cursor of a member's (after+1)-th talk part read (its first chunk: a new size at the attach)
    private static string FirstTalk(string db, string m, int after = 0)
    {
        using (var c = Ro(db))
        {
            var r = c.Rows("SELECT json_extract(payload_json, '$.cursor') FROM events WHERE member_id = ? AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'talk' ORDER BY event_id", m);
            var firsts = new List<string>(); string prevTo = null;
            foreach (var x in r) { string to = System.Text.RegularExpressions.Regex.Match(x[0], "\"to\":(\\d+)").Groups[1].Value; if (to != prevTo) firsts.Add(x[0]); prevTo = to; }
            return after < firsts.Count ? firsts[after] : "";
        }
    }

    // ------------------------------------------------------------------ MDB-TI4

    private static void NothingNew()
    {
        var s = new Scene(401, chunkLines: 1000);
        s.FileLines(30); s.Attach("a"); s.Attach("b");
        bool same0 = Same(s, out string d0);
        s.Ref = false;   // the reference reads the event files at every attach (from the start): left out here
        int ev0 = Count(s.DbInc, "SELECT COUNT(*) FROM events WHERE kind = 'state_snapshot'"), reads0 = AIChatReplay.TimeLineCache.Reads;
        var notes = new List<string>(); s.WInc.OnNote = n => notes.Add(n);
        s.Attach("a"); s.Attach("b");
        string half = s.NewLine(); File.AppendAllText(s.Chat, half.Substring(0, 10));   // a half line only: still nothing whole
        s.Attach("a");
        int ev1 = Count(s.DbInc, "SELECT COUNT(*) FROM events WHERE kind = 'state_snapshot'"), reads1 = AIChatReplay.TimeLineCache.Reads;
        C(ev1 == ev0 && reads1 == reads0 && notes.Count(n => n.Contains("nothing new")) == 3 && same0,
            $"MDB-TI4 attaches with nothing new (a half line too): no talk event ({ev0} -> {ev1}), no event file read ({reads0} -> {reads1}), one note each [{string.Join(" / ", notes.Take(1))}] {d0}");
        // no chat file at all: nothing, no event
        var s2 = new Scene(402); s2.Attach("a");
        C(Count(s2.DbInc, "SELECT COUNT(*) FROM events WHERE kind = 'state_snapshot'") == 0, "MDB-TI4 no chat file: no talk event, the cursor stays as it was");
        s.Stop(); s2.Stop();
    }

    // ------------------------------------------------------------------ MDB-TI5 (the real writer thread)

    private static void StopMidway()
    {
        var s = new Scene(501);
        s.FileLines(400);
        s.Stop();
        // the incremental database on the writer thread: chunks of 20 lines posted again from the Pump, an observe batch of
        // another member every few ms; stopped (3 s) in the middle
        var w = new AIMemWriter(s.DbInc, s.WorldId) { RetryDelaysMs = new[] { 20 }, BusyMs = 50, TalkChunkLines = 20 };
        var fa = new AIMemFeed(w, "a"); var fb = new AIMemFeed(w, "b");
        fb.Session("sb", 1, 0);
        File.AppendAllText(Path.Combine(s.Dir, "a", "events.jsonl"), "{\"id\":1,\"sess\":\"sa\",\"t\":" + s.T + ",\"play\":1,\"kind\":\"session_start\",\"d\":{}}\n");
        fa.TalkSnapshot(s.Chat, Path.Combine(s.Dir, "a"), s.T, new FileInfo(s.Chat).Length);
        int posted = 0, others = 0; var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 5000)
        {
            w.Pump(null, a => { if (fa.TalkAgain(a)) posted++; });
            fb.ExpEvent(100 + others, "sb", 2 + others, others, "tick", null, null, "game", "{}"); others++;
            if (posted >= 4) break;
            Thread.Sleep(2);
        }
        bool stopped = w.Stop(3000);
        int dropped = w.Dropped;
        string c1 = LastTalk(s.DbInc, "a");
        long bEvents = Count(s.DbInc, "SELECT COUNT(*) FROM events WHERE member_id = 'b' AND kind = 'tick'");
        // the next play: a's attach reads on from the cursor (done false) to the end
        var w2 = new AIMemWriter(s.DbInc, s.WorldId) { RetryDelaysMs = new[] { 20 }, BusyMs = 50, TalkChunkLines = 20 };
        var fa2 = new AIMemFeed(w2, "a");
        fa2.TalkSnapshot(s.Chat, Path.Combine(s.Dir, "a"), s.T, new FileInfo(s.Chat).Length);
        int more = 0; sw.Restart();
        while (sw.ElapsedMilliseconds < 20000 && !LastTalk(s.DbInc, "a").Contains("\"done\":true")) { w2.Pump(null, a => { if (fa2.TalkAgain(a)) more++; }); Thread.Sleep(2); }
        w2.Stop(3000);
        string c2 = LastTalk(s.DbInc, "a");
        // the reference: the whole read at once in a database with b's same ticks (b's rows are not talk rows: only the talk rows compared)
        var wr = new AIMemWriter(s.DbRef, s.WorldId, sync: true) { TalkChunkLines = int.MaxValue, TalkChunkBytes = long.MaxValue };
        new AIMemFeed(wr, "a").TalkSnapshot(s.Chat, Path.Combine(s.Dir, "a"), s.T, new FileInfo(s.Chat).Length);
        wr.Stop(2000);
        string di = FirstDiff(Dump(s.DbInc), Dump(s.DbRef));
        C(stopped && dropped == 0 && bEvents == others && c1.Contains("\"done\":false") && c2.Contains("\"done\":true") && !c2.Contains("reset") && Dump(s.DbInc) == Dump(s.DbRef),
            $"MDB-TI5 a stop in the middle of the chunks ({posted} chunks posted again, {others} other batches between): dropped {dropped}, b's {bEvents} ticks all in; the next attach reads on from the cursor ({more} more chunks) to the whole read's rows {di}");
    }

    // ------------------------------------------------------------------ MDB-TI7

    private static void WorldChange()
    {
        var w1 = new Scene(701, MemDbTests.World); var w2 = new Scene(702, "w-test-0002");
        w1.FileLines(10); w2.FileLines(7);
        w1.Attach("a"); w2.Attach("a"); w1.FileLines(4); w1.Attach("a"); w2.FileLines(3); w2.Attach("a");
        bool from1 = LastTalk(w1.DbInc, "a").Contains("\"from\":0,"), from2 = LastTalk(w2.DbInc, "a").Contains("\"from\":0,");
        bool s1 = Same(w1, out string d1), s2 = Same(w2, out string d2);
        C(s1 && s2 && !from1 && !from2, $"MDB-TI7 a world change: each world's database keeps its own cursor (both read on, not from the start) {d1}{d2}");
        w1.Stop(); w2.Stop();
    }

    // ------------------------------------------------------------------ the reader parts

    private static void Reader()
    {
        string root = MemDbTests.TempRoot(), p = Path.Combine(root, "x.jsonl");
        File.WriteAllBytes(p, Encoding.UTF8.GetBytes("﻿one\r\ntwo\nthree\nhal"));
        var all = AIChatReplay.SharedLineSpans(p, long.MaxValue).ToList();
        var on = AIChatReplay.SharedLineSpans(p, long.MaxValue, all[0].End, 1).ToList();
        var tail = AIChatReplay.TailBefore(p, all[1].End);
        C(all.Count == 3 && all[0].Line == "one" && all[0].End == 8 && on.Count == 2 && on[0].Line == "two" && on[0].N == 1 && on[1].End == all[2].End
            && tail != null && Encoding.UTF8.GetString(tail) == "two" && AIChatReplay.TailBefore(p, all[1].End - 1) == null && AIChatReplay.TailBefore(p, 1 << 20) == null
            && Encoding.UTF8.GetString(AIChatReplay.TailBefore(p, all[0].End)) == "﻿one\r",
            "MDB-TI2 the reader: whole lines with their ends (the BOM and \\r taken off the text), a read on from a line's end keeps the numbers, the tail line's bytes as written (null off a line end or past the file)");
    }

    // ------------------------------------------------------------------ review-chatinc 중요-1, 사소-3, 사소-4

    // a line of the scene with a text of `len` letters (past TailMax: the cursor's window is its end)
    private static string LongLine(Scene s, int len)
    {
        string l = s.NewLine(again: false);
        int at = l.IndexOf("\"text\":\"", StringComparison.Ordinal) + 8, to = l.IndexOf('"', at);
        return l.Substring(0, at) + new string('A', len) + l.Substring(to);
    }
    private static int TalkEvents(string db, string m) => Count(db, $"SELECT COUNT(*) FROM events WHERE member_id = '{m}' AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'talk'");

    // MDB-TI8 (중요-1): a line past 64 KB at a chunk's end and as the attach's last line — the read gets to its end (done) in as many
    // chunks as the lines need, no "file changed"; the next attach reads on from the cursor (no reset); the rows = the whole read's.
    // The review's case: 4 lines, a 70,419-byte line (index 4), 10 lines; chunks of 5 lines (it was read again for ever)
    private static void LongLines()
    {
        var s = new Scene(801, chunkLines: 5);
        var sb = new StringBuilder();
        for (int i = 0; i < 4; i++) sb.Append(s.NewLine(again: false)).Append('\n');
        string big = LongLine(s, 70000); sb.Append(big).Append('\n');
        for (int i = 0; i < 10; i++) sb.Append(s.NewLine(again: false)).Append('\n');
        File.WriteAllText(s.Chat, sb.ToString());
        s.Attach("a", pump: false); s.Pump(50);   // (bounded: the read of before went round for ever here)
        bool ended = !s.Pending;
        int ev1 = TalkEvents(s.DbInc, "a");
        string c1 = LastTalk(s.DbInc, "a"), all = string.Join("", RowsOf(s.DbInc, "a"));
        bool same1 = Same(s, out string d1);
        // the attach again with nothing new, then with lines after: read on, never from the start
        s.Attach("a");
        int ev2 = TalkEvents(s.DbInc, "a");
        s.FileLines(4); s.Attach("a");
        string c3 = LastRead(s.DbInc, "a");
        bool same3 = Same(s, out string d3);
        C(ended && !s.Runaway && Encoding.UTF8.GetByteCount(big) > AIChatReplay.TailMax && ev1 == 3 && c1.Contains("\"done\":true") && !all.Contains("reset") && same1 && ev2 == ev1 && !c3.Contains("reset") && !c3.StartsWith("{\"from\":0,") && same3,
            $"MDB-TI8 a {Encoding.UTF8.GetByteCount(big)}-byte line at a chunk's end: 15 lines in {ev1} chunks to done, no reset; again: nothing new ({ev2}); then read on from the cursor; the rows = the whole read's {d1}{d3}");
        s.Stop();
        // the long line the attach's last line, then the read on after it
        s = new Scene(802, chunkLines: 3);
        s.FileLines(6); File.AppendAllText(s.Chat, LongLine(s, 90000) + "\n");
        s.Attach("a");
        string e1 = LastTalk(s.DbInc, "a");
        s.Attach("b"); s.FileLines(5); s.Attach("a");
        string e2 = LastRead(s.DbInc, "a");
        bool same4 = Same(s, out string d4);
        C(!s.Runaway && e1.Contains("\"done\":true") && !e2.Contains("reset") && !e2.StartsWith("{\"from\":0,") && same4,
            $"MDB-TI8 a long line the attach's last: done, and the next attach reads on after it (no reset), the rows = the whole read's {d4}");
        // the window is the line's end: the same end with another start is not seen (a line rewritten only in its first bytes
        // past the window keeps the cursor — the chat file is append only); another end is "file changed"
        var b = File.ReadAllBytes(s.Chat);
        int lastNl = Array.LastIndexOf(b, (byte)'\n'); b[lastNl - 10] = (byte)(b[lastNl - 10] == (byte)'1' ? '2' : '1');
        File.WriteAllBytes(s.Chat, b); s.FileLines(1); s.Attach("a");
        C(LastRead(s.DbInc, "a").Contains("\"reset\":\"file changed\""), "MDB-TI8 a byte changed inside the window before the cursor: file changed (from the start)");
        s.Stop();
    }
    private static IEnumerable<string> RowsOf(string db, string m)
    {
        using (var c = Ro(db)) return c.Rows("SELECT payload_json FROM events WHERE member_id = ? AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'talk' ORDER BY event_id", m).Select(r => r[0]).ToList();
    }

    // MDB-TI9 (사소-3): a read left half way (done false) is closed when nothing is left to read — the chat file gone, cut to the
    // cursor, cut to no whole line: a short talk event done true (written 0, why), so the bridge's talk_pending ends
    private static void HalfWayClosed()
    {
        string[] Case(int seed, Action<Scene> change, string why)
        {
            var s = new Scene(seed, chunkLines: 2);
            s.FileLines(8); s.Attach("a", pump: false);
            string before = LastTalk(s.DbInc, "a");
            change(s);
            s.Attach("a");
            string after = LastTalk(s.DbInc, "a"), wr; using (var c = Ro(s.DbInc)) wr = c.Scalar("SELECT json_extract(payload_json, '$.written') FROM events WHERE member_id = 'a' AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'talk' ORDER BY event_id DESC LIMIT 1");
            s.Stop();
            return new[] { before, after, wr, why };
        }
        var gone = Case(901, s => File.Move(s.Chat, s.Chat + ".away"), "no file");
        var atCursor = Case(902, s => { long cb = long.Parse(System.Text.RegularExpressions.Regex.Match(LastTalk(s.DbInc, "a"), "\"bytes\":(\\d+)").Groups[1].Value); File.WriteAllBytes(s.Chat, File.ReadAllBytes(s.Chat).Take((int)cb).ToArray()); }, "nothing more");
        var noLine = Case(903, s => File.WriteAllText(s.Chat, "{\"half"), "file shorter");
        bool ok = true; string said = "";
        foreach (var c in new[] { gone, atCursor, noLine })
        {
            ok &= c[0].Contains("\"done\":false") && c[1].Contains("\"done\":true") && c[1].Contains("\"reset\":\"" + c[3] + "\"") && c[2] == "{\"lines\":0,\"new\":0,\"heard\":0}";
            said += $" [{c[3]}: {c[1]}]";
        }
        C(ok, $"MDB-TI9 a half-way read with nothing left to read is closed (done true, written 0, why):{said}");
    }

    // MDB-TI10 (사소-4): KnownBefore whose name throws in the middle — the batch of the times before it posted alone, the feed's
    // batch closed (a record after it is its own batch, committed), the throw goes to the caller
    private static void KnownBeforeThrow()
    {
        string db = Path.Combine(MemDbTests.TempRoot(), "kb", AIMemDb.FileName); Directory.CreateDirectory(Path.GetDirectoryName(db));
        var w = new AIMemWriter(db, MemDbTests.World, sync: true) { RetryDelaysMs = new[] { 20 }, BusyMs = 50 };
        var f = new AIMemFeed(w, "claude"); f.Session("s", 1, 0);
        var kinds = new List<(int id, bool held, long t)> { (11, false, 100), (12, false, 200), (13, true, 200) };
        bool threw = false;
        try { f.KnownBefore(kinds, null, id => id == 13 ? throw new InvalidOperationException("test: no name") : "K" + id, new HashSet<int>(), new HashSet<int>(), new HashSet<string>()); }
        catch (InvalidOperationException) { threw = true; }
        f.ExpEvent(1, "s", 300, 1, "tick", null, null, "game", "{}");
        w.Flush(2000);
        int seen = Count(db, "SELECT COUNT(*) FROM events WHERE kind = 'known_seen'"), ticks = Count(db, "SELECT COUNT(*) FROM events WHERE kind = 'tick'"),
            observe = Count(db, "SELECT COUNT(*) FROM write_batches WHERE kind = 'observe'"), all = Count(db, "SELECT COUNT(*) FROM write_batches");
        w.Stop(2000);
        C(threw && seen == 1 && observe == 1 && ticks == 1 && all == 3,
            $"MDB-TI10 KnownBefore with a name that throws: thrown to the caller, the time before it one batch (known_seen {seen}, observe batches {observe}), the record after it its own batch (tick {ticks}; batches {all}: session, observe, exp)");
    }
}
