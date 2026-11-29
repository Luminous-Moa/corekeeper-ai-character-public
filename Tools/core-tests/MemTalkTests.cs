// 기억 SQLite 단계 B5 (2026-11-23; design work/2026-11/2026-11-16-기억조회이전/design-v3.md 1.1 (U7: the small fix hides
// notices too), 2.1 W9, D2, N1, J9; design-v2.md 2.3, 3.1a, 3.2 W9): the world's talk in the memory database — every line
// the world chat file writes (AIChatFile.Wrote, before its append) as one utterance on the world feed, with who of the
// attached members whose clock ran heard it (utterance_audience: said / addressed / present). Real winsqlite3. The game
// side (AIMemSql.Utter behind WorldOn, AIExperience.ChatExtra's Live) is held by the B5 replay in the 묶음④ result's
// folder (memsql off: the same chat.jsonl bytes) and by compile-check.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

public static class MemTalkTests
{
    private const string World = MemDbTests.World;
    private static void C(bool ok, string what) => Program.Check(ok, what);
    private static AISqlite Ro(string path) => AISqlite.Open(path, create: false, readOnly: true);
    private static long N(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.ScalarLong(sql, -1, a); }
    private static List<string[]> Rows(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.Rows(sql, a); }
    private static string Join(IEnumerable<string[]> rows) => string.Join(" | ", rows.Select(r => string.Join(",", r.Select(x => x ?? "∅"))));

    public static void Run()
    {
        Lines(); SameBytes(); Audience31a(); PreChecks(); LineJson();
    }

    // the members of the scene: claude and gemini attached and running, gpt attached but turned off (/ai off: loaded, its
    // play stopped — not in Live), grok loaded in this world but not attached to the database
    private static readonly string[] Attached = { "claude", "gemini", "gpt" };
    private static string NameOf(string id) => id == "claude" ? "Claude" : id == "gemini" ? "Gemini" : id == "gpt" ? "GPT" : id == "grok" ? "Grok" : id;
    private static ChatFileExtra X(string full = null, int[] tile = null, bool plays = true)
    {
        var x = new ChatFileExtra { Full = full, Tile = tile, Live = new List<string> { "claude", "gemini" } };
        if (plays) { x.Plays.Add(new KeyValuePair<string, double>("claude", 100.5)); x.Plays.Add(new KeyValuePair<string, double>("gemini", 200)); x.Plays.Add(new KeyValuePair<string, double>("gpt", 300)); x.Plays.Add(new KeyValuePair<string, double>("grok", 400)); }
        return x;
    }

    // a chat file of the scene: lines kept in order; wrote: the Wrote handler (null: none)
    private static AIChatFile File(List<string> lines, AIChatFile.WroteLine wrote, List<string> log = null)
    {
        long t = 1763900000;
        return new AIChatFile
        {
            WorldDir = () => "w", WorldId = () => World, Append = (p, text) => lines.Add(text), NameOf = NameOf, Clock = () => t++, ClockText = () => "2026-11-23T20:00:00.000+09:00",
            NewSess = () => "5e550001", Log = m => log?.Add(m), Wrote = wrote,
        };
    }

    // the script every check here writes: host lines with and without a mention, @모두, a member's say (and its chat window
    // line, not written again), a member's error notice, the mod's notice, a game notice, a line longer than the file keeps,
    // a line said before any member was loaded
    private static void Script(AIChatFile f, AIChatLog talk)
    {
        talk.File = f;
        talk.Add(1, "host", "Luminous", new List<string> { "claude" }, false, "@Claude 구리 캐 와", X("@Claude 구리 캐 와", new[] { 10, -4 }));
        var say = talk.Add(2, "claude", "Claude", null, false, "알겠어, 구리 캐러 갈게", X("알겠어, 구리 캐러 갈게", new[] { 12, -3 }));
        f.Shown("claude", "Claude", "[Claude] 알겠어, 구리 캐러 갈게", "say", "AIPlanner.cs:591", () => X(null, new[] { 12, -3 }));   // its chat window line: not written again
        f.Shown("gemini", "Gemini", "[Gemini] 판단 서버 응답 없음(503)", "error", "AIPlanner.cs:900", () => X(null, new[] { 30, 5 }));
        f.Shown("mod", "AI", "AI 참여: 켬", "command", "AIPlayerSpikeMod.cs:120", () => X());
        f.GameNotice("ItemPickedUp", new[] { "CopperOre", "3" }, "Common", X());
        f.WriteHostLine("Luminous", "다들 잘 하고 있네", X("다들 잘 하고 있네", new[] { 10, -4 }));
        talk.Add(3, "host", "Luminous", new List<string> { "claude", "gemini", "gpt", "grok" }, true, "@모두 기지로 모여", X("@모두 기지로 모여", new[] { 10, -4 }));
        string longText = new string('가', 2100);
        talk.Add(4, "gemini", "Gemini", null, false, longText, X(longText));
        f.WriteHostLine("Luminous", "아무도 없을 때", X(null, null, plays: false));
    }

    private static string Field(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v != null ? (v is double n ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : v is bool b ? (b ? "true" : "false") : v.ToString()) : null;

    // MDB-T1 (design-v3 2.1 W9, D2, N1, J9; v2 3.2 W9): one utterance per file line, in the file's order, with the file's id, role,
    // notice kind, text (cut as the file cuts it), speaker and tile; the audience of each: the attached running members only —
    // said for the member's own line, addressed for a host line naming it or to all, present otherwise, never said on a notice;
    // gpt (turned off) and grok (not attached) get no row, grok no member row at all
    private static void Lines()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true);
        var feed = new AIMemFeed(w, null);
        var lines = new List<string>(); int na = 0, nr = 0; var left = new List<string>();
        var f = File(lines, (id, role, nk, l, x, unix, json) =>
        {
            var u = AIChatFile.ToUtterance(id, role, nk, l, x, unix, NameOf, m => Attached.Contains(m), out int a, out int r, left, json);
            na += a; nr += r; feed.Utter(u);
        });
        Script(f, new AIChatLog());
        w.Stop(2000);
        var file = lines.Select(s => (Dictionary<string, object>)AIMemRules.Js.Parse(s)).ToList();
        var rows = Rows(db, "SELECT utterance_id, role, notice_kind, text, from_name, x, y, at_utc, cut, src_session, src_seq, to_name FROM utterances ORDER BY committed_sequence, rowid");
        C(lines.Count == 9 && rows.Count == lines.Count, $"MDB-T1 one utterance per chat file line ({rows.Count} rows, {lines.Count} lines; the say's chat window line written neither)");
        var bad = new List<string>();
        for (int i = 0; i < Math.Min(rows.Count, file.Count); i++)
        {
            var d = file[i]; var r = rows[i];
            var tile = d["tile"] as List<object>;
            string want = string.Join(",", Field(d, "id"), Field(d, "role"), Field(d, "role") == "notice" ? Field(d, "notice_kind") : null, Field(d, "text"), Field(d, "from"),
                tile != null ? Field(new Dictionary<string, object> { ["v"] = tile[0] }, "v") : null, tile != null ? Field(new Dictionary<string, object> { ["v"] = tile[1] }, "v") : null, Field(d, "t"));
            string got = string.Join(",", r[0], r[1], r[2], r[3], r[4], r[5], r[6], r[7]);
            if (want != got) bad.Add($"#{i}: file [{want.Substring(0, Math.Min(120, want.Length))}] db [{got.Substring(0, Math.Min(120, got.Length))}]");
        }
        C(bad.Count == 0, $"MDB-T1 each row = its file line: id, role, notice kind (notices only), the text as written, speaker, tile, t; in the file's order{(bad.Count > 0 ? " BAD " + string.Join(" | ", bad) : "")}");
        C(Join(rows.Where(r => r[1] == "notice").Select(r => new[] { r[2] })) == "error | command | game"
          && rows.Count(r => r[8] == "1") == 1 && rows.First(r => r[8] == "1")[3].EndsWith("…(100자 생략)") && rows.First(r => r[8] == "1")[3].Length == AIChatFile.TextMax + "…(100자 생략)".Length
          && rows[0][9] == "5e550001" && rows[0][10] == "1" && rows[5][10] == null && rows[0][11] == "[\"Claude\"]" && rows[1][11] == null,
            $"MDB-T1 notice kinds as values (error, command, game); the long line cut as the file cuts it (cut 1); the session and the talk's seq (1; none for a line not in the talk); to as names");
        var aud = Join(Rows(db, "SELECT u.rowid, a.member_id, a.relation, a.play FROM utterance_audience a JOIN utterances u ON u.utterance_id = a.utterance_id ORDER BY u.committed_sequence, u.rowid, a.member_id"));
        string wantAud = "1,claude,addressed,100.5 | 1,gemini,present,200.0 | 2,claude,said,100.5 | 2,gemini,present,200.0 | 3,claude,present,100.5 | 3,gemini,present,200.0 | "
            + "4,claude,present,100.5 | 4,gemini,present,200.0 | 5,claude,present,100.5 | 5,gemini,present,200.0 | 6,claude,present,100.5 | 6,gemini,present,200.0 | "
            + "7,claude,addressed,100.5 | 7,gemini,addressed,200.0 | 8,claude,present,100.5 | 8,gemini,said,200.0";
        C(aud == wantAud, $"MDB-T1 the audience: attached and running members only; said = the member's own line, addressed = named / to all, present otherwise; the error notice of gemini is present (a notice is never said); the line said with nobody loaded has none [{aud}]");
        C(N(db, "SELECT COUNT(*) FROM utterance_audience WHERE member_id IN ('gpt','grok')") == 0 && N(db, "SELECT COUNT(*) FROM members WHERE member_id = 'grok'") == 0
          && N(db, "SELECT COUNT(*) FROM utterance_audience a JOIN utterances u ON u.utterance_id = a.utterance_id WHERE u.role = 'notice' AND a.relation = 'said'") == 0
          && na == 8 && nr == 8 && left.Distinct().SequenceEqual(new[] { "grok" }),
            $"MDB-T1 gpt (turned off: not running) and grok (not attached) have no audience row, grok no member row; counted: not attached {na}, not running {nr} (8 lines with plays each)");
    }

    // MDB-T2 (design-v3 2.1 W9 "파일 줄 바이트는 같아야 한다"): the chat file's bytes are the same with Wrote null (as before B5),
    // with a handler (memsql on) and with one that throws (said once, the file goes on)
    private static void SameBytes()
    {
        var none = new List<string>(); Script(File(none, null), new AIChatLog());
        var on = new List<string>(); var handed = new List<string>();
        var handedJson = new List<string>();
        Script(File(on, (id, role, nk, l, x, unix, json) => { handed.Add($"{id} {role} {nk ?? "-"} {unix}"); handedJson.Add(json); }), new AIChatLog());
        var thr = new List<string>(); var log = new List<string>();
        Script(File(thr, (id, role, nk, l, x, unix, json) => throw new InvalidOperationException("db"), log), new AIChatLog());
        C(string.Concat(none) == string.Concat(on) && string.Concat(none) == string.Concat(thr) && none.Count == 9 && log.Count == 1 && log[0].StartsWith("CHATFILE: a line not handed"),
            $"MDB-T2 chat.jsonl the same bytes without Wrote, with it and with a throwing one (said once: {log.Count} line; {Encoding.UTF8.GetByteCount(string.Concat(none))} bytes, {none.Count} lines)");
        var ids = none.Select(s => Field((Dictionary<string, object>)AIMemRules.Js.Parse(s), "id") + " " + Field((Dictionary<string, object>)AIMemRules.Js.Parse(s), "t")).ToList();
        C(handed.Count == 9 && handed.Select(h => h.Split(' ')[0] + " " + h.Split(' ')[3]).SequenceEqual(ids)
          && string.Join(",", handed.Select(h => h.Split(' ')[2])) == "-,-,error,command,game,-,-,-,-",
            $"MDB-T2 Wrote handed every written line once, before its append, with the line's id and t, notice kinds as values [{string.Join(" | ", handed)}]");
        C(handedJson.Count == none.Count && handedJson.Select(j => j + "\n").SequenceEqual(none),
            "MDB-T2 (B11, schema 5) Wrote's json is the file's line itself, byte for byte, without its line break");
    }

    // MDB-T3 (design v2 3.1a-4 ②): an audience naming a member this database never saw (another writer's attach, a test) does not
    // stop the queue — the member row is made first; the same utterance sent again (another batch) adds nothing; the batch
    // after commits
    private static void Audience31a()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db);
        var feed = new AIMemFeed(w, null);
        AIMemUtterance U(string id) { var u = new AIMemUtterance { UtteranceId = id, Role = "host", From = "Luminous", Text = "hi", AtUtc = 1 }; u.Audience.Add(new AIMemUtterance.Hearer { Member = "ghost", Relation = "present", Play = 5 }); u.Audience.Add(new AIMemUtterance.Hearer { Member = "ghost", Relation = "addressed", Play = 5 }); return u; }
        feed.Utter(U("s.1"));
        feed.Utter(U("s.1"));
        new AIMemFeed(w, "claude").ExpEvent(1, "s", 2, 1, "tick", null, null, "game", "{}");
        C(w.Flush(5000) && w.Rejected == 0 && w.FailedBatch == null, $"MDB-T3 every batch resolved, none failing or rejected ({w.StatusLine()})");
        C(N(db, "SELECT COUNT(*) FROM utterances") == 1 && Join(Rows(db, "SELECT member_id, relation FROM utterance_audience")) == "ghost,present"
          && N(db, "SELECT COUNT(*) FROM members WHERE member_id = 'ghost'") == 1 && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'tick'") == 1,
            "MDB-T3 an audience of a member the database never had: its member row made, one row per (line, member) (the first stays), the line sent again adds nothing, the next batch committed");
        w.Stop(2000);
    }

    // MDB-T4 (design v2 3.1a-3): utterances that could only fail when applied are rejected before anything is written; the
    // queue goes on
    private static void PreChecks()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db);
        AIMemBatch B(AIMemUtterance u) { var b = new AIMemBatch(null, "utterance"); b.Add(u); return b; }
        AIMemUtterance U(string role, string member, string rel) { var u = new AIMemUtterance { UtteranceId = "x." + role + member + rel, Role = role, Text = "t" }; if (member != "-") u.Audience.Add(new AIMemUtterance.Hearer { Member = member, Relation = rel }); return u; }
        var cases = new List<(string what, AIMemBatch b, string why)>
        {
            ("a role outside host / member / notice", B(U("narrator", "-", null)), "role narrator"),
            ("an audience row without member", B(U("host", "", "present")), "without member"),
            ("an audience relation outside said / addressed / present", B(U("host", "claude", "overheard")), "relation overheard"),
            ("a chat file line that is not JSON (B11 line_json)", B(new AIMemUtterance { UtteranceId = "x.nj", Role = "host", Text = "t", LineJson = "{\"id\":" }), "not JSON"),
        };
        foreach (var c in cases) w.Post(c.b);
        new AIMemFeed(w, null).Utter(U("member", "claude", "said"));
        C(w.Flush(5000), $"MDB-T4 flushed ({w.StatusLine()})");
        var why = Rows(db, "SELECT reason FROM write_batches WHERE status = 'rejected' ORDER BY committed_sequence").Select(r => r[0]).ToList();
        C(why.Count == cases.Count && cases.Select((c, i) => why[i].Contains(c.why)).All(x => x) && N(db, "SELECT COUNT(*) FROM utterances") == 1 && N(db, "SELECT COUNT(*) FROM utterance_audience") == 1,
            $"MDB-T4 rejected before writing: {string.Join(", ", cases.Select(c => c.what))}; the good line after committed [{string.Join(" | ", why)}]");
        w.Stop(2000);
    }
    // MDB-T5 (기억 SQLite B11, schema 5; design work/2026-11/2026-11-24-B묶음6-LINKS-DB/design.md 2.3, 3.1, 3.3): every utterance
    // keeps its chat file line byte for byte (line_json); a schema-4 database is migrated to 5 with its older rows NULL (no fill:
    // the bridge answers a heard-lines decision of a member with such a row from the files — pre_line) and the lines after
    // the migration carry theirs
    private static void LineJson()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true);
        var feed = new AIMemFeed(w, null);
        var lines = new List<string>();
        var f = File(lines, (id, role, nk, l, x, unix, json) => feed.Utter(AIChatFile.ToUtterance(id, role, nk, l, x, unix, NameOf, m => Attached.Contains(m), out _, out _, null, json)));
        Script(f, new AIChatLog());
        w.Stop(2000);
        var got = Rows(db, "SELECT line_json FROM utterances ORDER BY committed_sequence, rowid").Select(r => r[0] + "\n").ToList();
        C(N(db, "SELECT schema_version FROM database_meta") == AIMemDb.SchemaVersion && AIMemDb.SchemaVersion == 6 && got.SequenceEqual(lines),
            $"MDB-T5 a new database is schema {AIMemDb.SchemaVersion} (5: line_json, 6: file_line); each utterance line_json = its chat.jsonl line, byte for byte ({got.Count}/{lines.Count})");
        // the same database as schema 4: the column gone, then opened by this writer
        using (var c = AISqlite.Open(db, false)) c.Exec("ALTER TABLE utterances DROP COLUMN file_line; ALTER TABLE utterances DROP COLUMN line_json; UPDATE database_meta SET schema_version = 4; PRAGMA wal_checkpoint(TRUNCATE);");
        string gen = S(db, "SELECT generation_id FROM database_meta");
        var w2 = MemProducerTests.W(db, sync: true); var feed2 = new AIMemFeed(w2, null);
        var more = new List<string>();
        var f2 = File(more, (id, role, nk, l, x, unix, json) => feed2.Utter(AIChatFile.ToUtterance(id, role, nk, l, x, unix, NameOf, m => Attached.Contains(m), out _, out _, null, json)));
        f2.NewSess = () => "5e550002";
        f2.WriteHostLine("Luminous", "이전 뒤의 말", X("이전 뒤의 말", new[] { 1, 1 }));
        w2.Stop(2000);
        C(N(db, "SELECT schema_version FROM database_meta") == AIMemDb.SchemaVersion && S(db, "SELECT generation_id FROM database_meta") == gen
          && N(db, "SELECT COUNT(*) FROM utterances WHERE line_json IS NULL") == lines.Count && S(db, "SELECT line_json FROM utterances WHERE utterance_id LIKE '5e550002.%'") + "\n" == more[0],
            $"MDB-T5 a schema-4 database migrated to 5 (same generation): its {lines.Count} older rows keep line_json NULL (no fill), the line after it has its own");
    }
    private static string S(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.Scalar(sql, a); }
}
