using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

// 기록 쪽 엮기 M2 (2026-11-15, design work/2026-11/2026-11-15-기억앞단-전호출 5-1 L7·L8·L9, 7-1 M2): the record-side links
// that only gather from the day they go in — the world chat file (L9), the blocked exits on goal_end (L7) and the
// avoid_set / avoid_clear events (L8). User decision "시간도 무조건 남겨야 해": every line / entry carries the real clock
// (t unix seconds + clock local ISO time) and the play clock; RL0 fails when any written line misses one.
// The game-side hooks are pinned by their source text (as FoodMemTests / MemRecTests).
public static class RecordLinkTests
{
    const long Now = 1_800_000_000;
    const string Iso = "2027-01-15T17:20:00.000+09:00";
    static readonly Regex IsoRe = new Regex(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{3}[+-]\d\d:\d\d$");

    static Dictionary<string, object> P(string line) => ExpJson.Parse(line) as Dictionary<string, object>;
    static bool IsNum(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v is double;

    // Both clocks and the play clock on one record (the user's rule): t (unix s, > 0), clock (local ISO with its offset,
    // and it parses to the same second as t when the caller gave both from one moment) and play (a number).
    static bool HasTimes(Dictionary<string, object> d, Dictionary<string, object> outer = null)
    {
        var tSrc = outer ?? d;
        if (!IsNum(tSrc, "t") || ExpJson.GetL(tSrc, "t") <= 0) return false;
        if (!IsNum(tSrc, "play")) return false;
        string c = ExpJson.GetS(d, "clock");
        return c != "" && IsoRe.IsMatch(c) && DateTimeOffset.TryParse(c, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    public static void Run()
    {
        string dir = Path.Combine(Path.GetTempPath(), "recordlink-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try { Clock(); Chat(dir); Blocked(dir); Avoid(dir); Pins(); }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    static void Clock()
    {
        var t = new DateTimeOffset(2026, 11, 15, 15, 40, 12, 345, TimeSpan.FromHours(9));
        Program.Check(ExpClock.Iso(t) == "2026-11-15T15:40:12.345+09:00", "RL-C1. ExpClock.Iso: local ISO 8601 with milliseconds and its offset — got " + ExpClock.Iso(t));
        Program.Check(IsoRe.IsMatch(ExpClock.Now()), "RL-C2. ExpClock.Now has the same shape — got " + ExpClock.Now());
        // the time check itself fails a line without one of its times (so RL0a-c cannot pass on missing fields)
        Program.Check(HasTimes(P("{\"t\":5,\"play\":1,\"clock\":\"" + Iso + "\"}")) && !HasTimes(P("{\"play\":1,\"clock\":\"" + Iso + "\"}")) && !HasTimes(P("{\"t\":5,\"clock\":\"" + Iso + "\"}"))
            && !HasTimes(P("{\"t\":5,\"play\":1}")) && !HasTimes(P("{\"t\":5,\"play\":1,\"clock\":\"15:40\"}")) && !HasTimes(P("{\"t\":0,\"play\":1,\"clock\":\"" + Iso + "\"}")),
            "RL0. the time check: a line missing t, play or clock (or with a clock that is no local ISO time) fails it");
    }

    // ------------------------------------------------------------------ L9 the world chat file
    static void Chat(string root)
    {
        string wdir = Path.Combine(root, "AIPlayers", "w1");
        var writer = new AIRecordWriter(true);
        var logs = new List<string>();
        string worldDir = wdir;
        var f = new AIChatFile
        {
            WorldDir = () => worldDir, WorldId = () => "w1", Clock = () => Now, ClockText = () => Iso,
            NameOf = id => id == "gpt" ? "ChatGPT" : id == "gemini" ? "Gemini" : id == "claude" ? "Claude" : id,
            Log = logs.Add,
        };
        f.Append = (p, text) => writer.Append(p, text, AIRecordWriter.Utf8, 0, null, null, f.Failed);
        var log = new AIChatLog { File = f };
        var plays = new List<KeyValuePair<string, double>> { new KeyValuePair<string, double>("claude", 100.04), new KeyValuePair<string, double>("gpt", 250) };
        string longSay = new string('가', 120);
        // a host line to gpt, gpt's say (whole text, longer than the window's 80), a host line to everyone, Claude's say
        log.Add(1f, "host", "Luminous", new List<string> { "gpt" }, false, "@ChatGPT 구리 캐 와", new ChatFileExtra { Tile = new[] { 10, -4 }, Plays = plays });
        log.Add(2f, "gpt", "ChatGPT", null, false, longSay.Substring(0, 80), new ChatFileExtra { Full = longSay, Tile = new[] { 12, -3 }, Plays = plays });
        log.Add(3f, "host", "Luminous", new List<string> { "claude", "gpt" }, true, "@모두 집으로", new ChatFileExtra { Plays = plays });
        log.Add(4f, "claude", "Claude", null, false, "알겠어", null);   // no extra: the line as it is, no member clock known
        string path = Path.Combine(wdir, AIChatFile.FileName);
        var lines = File.Exists(path) ? File.ReadAllLines(path) : new string[0];
        Program.Check(lines.Length == 4 && f.Written == 4 && f.Failures == 0, $"RL9a. every line of the world talk goes to AIPlayers/<world>/chat.jsonl (other members' say, host lines to others) — {lines.Length} lines");
        var d = lines.Select(P).ToList();
        // RL0: no line without its times
        Program.Check(d.Count == 4 && d.All(x => HasTimes(x)), "RL0a. TIME: every chat.jsonl line has t (unix s), clock (local ISO) and play — " + string.Join(" | ", lines.Select(l => l.Length > 140 ? l.Substring(0, 140) : l)));
        Program.Check(d.All(x => ExpJson.GetL(x, "t") == Now && ExpJson.GetS(x, "clock") == Iso), "RL9b. t and clock are the line's moment (the file's clocks)");
        var a = d[0];
        Program.Check(ExpJson.GetI(a, "v") == 2 && ExpJson.GetS(a, "sess") == f.Sess && ExpJson.GetS(a, "id") == f.Sess + ".1" && ExpJson.GetI(a, "seq") == 1 && ExpJson.GetS(a, "world") == "w1"
            && ExpJson.GetS(a, "from_id") == "host" && ExpJson.GetS(a, "from") == "Luminous" && ExpJson.GetS(a, "role") == "host"
            && a["in_talk"] is bool it0 && it0 && a["mention"] is bool mn0 && mn0 && d[1]["in_talk"] is bool it1 && it1 && !d[1].ContainsKey("mention")
            && string.Join(",", ExpJson.GetSA(a, "to")) == "gpt" && string.Join(",", ExpJson.GetSA(a, "to_names")) == "ChatGPT" && a["to_all"] is bool b0 && !b0
            && ExpJson.GetS(a, "text") == "@ChatGPT 구리 캐 와" && ExpEndExtra.TileOf(a) is int[] ta && ta[0] == 10 && ta[1] == -4,
            "RL9c. a host line: v, id = sess.seq, world, from_id host, role host, to ids and names, to_all, text, the host's tile — " + lines[0]);
        Program.Check(ExpJson.GetS(a, "play_of") == "gpt" && Math.Abs(ExpJson.GetD(a, "play") - 250) < 1e-9
            && ExpJson.GetO(a, "plays") is Dictionary<string, object> pl && Math.Abs(ExpJson.GetD(pl, "claude") - 100) < 1e-9 && Math.Abs(ExpJson.GetD(pl, "gpt") - 250) < 1e-9,
            "RL9d. a host line's play is the clock of the first member it named (play_of), plays has every loaded member (0.1 s)");
        Program.Check(ExpJson.GetS(d[1], "text") == longSay && ExpJson.GetS(d[1], "role") == "member" && ExpJson.GetS(d[1], "from_id") == "gpt"
            && ExpJson.GetS(d[1], "play_of") == "gpt" && ExpJson.GetSA(d[1], "to").Count == 0 && log.Lines[1].Text.Length == 80,
            "RL9e. a member's say: the whole text in the file (the window keeps its 80), its own play clock");
        Program.Check(d[2]["to_all"] is bool b2 && b2 && ExpJson.GetS(d[2], "play_of") == "claude" && d[2]["tile"] == null,
            "RL9f. @모두: to_all, play of the first named member; tile null when not known");
        Program.Check(ExpJson.GetS(d[3], "play_of") == "" && ExpJson.GetD(d[3], "play") == -1 && HasTimes(d[3]),
            "RL9g. no member's record loaded: play -1 and play_of \"\" — t and clock are still there");
        var ids = d.Select(x => ExpJson.GetS(x, "id")).ToList();
        // the world closes and opens again (AIChatLog.Clear): a new file session; the line numbers count on
        string sess1 = f.Sess;
        log.Clear();
        log.Add(5f, "host", "Luminous", new List<string> { "gemini" }, false, "@Gemini 안녕", new ChatFileExtra { Plays = new List<KeyValuePair<string, double>> { new KeyValuePair<string, double>("gemini", 7) } });
        lines = File.ReadAllLines(path);
        var e = P(lines.Last());
        Program.Check(lines.Length == 5 && f.Sess != sess1 && f.Sess != "" && ExpJson.GetS(e, "sess") == f.Sess && ExpJson.GetI(e, "seq") == 5 && !ids.Contains(ExpJson.GetS(e, "id")) && log.Lines.Count == 1,
            "RL9h. after Clear (world closed) a new sess; seq counts on; ids stay unique in the file; the memory log was cleared");
        Program.Check(ExpJson.GetS(e, "play_of") == "gemini" && HasTimes(e), "RL9i. a host line to a member whose clock is the only one: that one");
        // not hosting: nothing written, the line stays in memory
        worldDir = null;
        log.Add(6f, "host", "Luminous", new List<string>(), false, "@x", null);
        Program.Check(File.ReadAllLines(path).Length == 5 && log.Lines.Count == 2 && f.Written == 5, "RL9j. no world folder (not hosting): not written, the line is in memory");
        worldDir = wdir;
        // a write that throws: the line stays in memory, counted, said once; the next line is still tried
        var f2 = new AIChatFile { WorldDir = () => wdir, WorldId = () => "w1", Clock = () => Now, ClockText = () => Iso, Log = logs.Add, Append = (p, t) => throw new IOException("locked") };
        var log2 = new AIChatLog { File = f2 };
        int logs0 = logs.Count;
        log2.Add(1f, "host", "Luminous", new List<string> { "gpt" }, false, "a", null);
        log2.Add(2f, "host", "Luminous", new List<string> { "gpt" }, false, "b", null);
        Program.Check(log2.Lines.Count == 2 && f2.Failures == 2 && f2.Written == 0 && logs.Count == logs0 + 1 && logs.Last().Contains("CHATFILE"),
            "RL9k. a failed write never throws: the line is in memory, failures counted, said once");
        f2.Failed("x"); f2.Failed("x");
        Program.Check(logs.Count == logs0 + 1, "RL9l. the writer's onFailed (Failed) is counted and not said again");
        // the report part is the same with or without the file
        var m1 = new AIChatLog(); var m2 = new AIChatLog { File = new AIChatFile { WorldDir = () => wdir, Append = (p, t) => { } } };
        foreach (var m in new[] { m1, m2 }) { m.Add(1f, "host", "H", new List<string> { "gpt" }, false, "x \"y\"", null); m.Add(2f, "gpt", "ChatGPT", null, false, "z", null); }
        Func<string, string> esc = ExpJson.Esc;
        Program.Check(m1.ReportJson(10f, "gpt", 0, esc, id => id) == m2.ReportJson(10f, "gpt", 0, esc, id => id), "RL9m. the report's chat array is the same with the file on");
        // long text capped
        var big = new ChatLine { Seq = 1, FromId = "gpt", From = "ChatGPT", To = new List<string>(), Text = "" };
        string j = AIChatFile.Json(big, new ChatFileExtra { Full = new string('x', AIChatFile.TextMax + 5) }, "s", "w", Now, Iso, null);
        Program.Check(ExpJson.GetS(P(j), "text") == new string('x', AIChatFile.TextMax) + "…(5자 생략)", "RL9n. text past TextMax: the head and …(N자 생략)");

        // ---- (나) 2026-11-15: every host line, the mod's and the game's chat window notices (not /ai commands)
        int talk0 = log.Lines.Count, file0 = File.ReadAllLines(path).Length;
        var pl2 = new List<KeyValuePair<string, double>> { new KeyValuePair<string, double>("gpt", 300) };
        Program.Check(f.WriteHostLine("Luminous", "다들 배고프지 않아?", new ChatFileExtra { Tile = new[] { 3, 4 }, Plays = pl2 }), "RL9o. a host line without @ is written");
        var h = P(File.ReadAllLines(path).Last());
        Program.Check(ExpJson.GetS(h, "role") == "host" && h["mention"] is bool hm && !hm && h["in_talk"] is bool hi && !hi && ExpJson.GetI(h, "seq") == 0
            && ExpJson.GetS(h, "id") == f.Sess + ".n1" && ExpJson.GetS(h, "text") == "다들 배고프지 않아?" && ExpJson.GetSA(h, "to").Count == 0 && ExpJson.GetS(h, "play_of") == "gpt" && log.Lines.Count == talk0,
            "RL9p. host line without @: role host, mention false, in_talk false, seq 0, id <sess>.n<k>; not in the talk (the reports stay as they were) — " + File.ReadAllLines(path).Last());
        // a member's say: its chat window line (Reply as say) is not written again; the next say-kind notice (the blast wall warning) is
        int extraMade = 0;
        Func<ChatFileExtra> mk = () => { extraMade++; return new ChatFileExtra { Tile = new[] { 7, 7 }, Plays = pl2 }; };
        log.Add(7f, "gpt", "ChatGPT", null, false, "철 캐러 감 → 북쪽", new ChatFileExtra { Plays = pl2 });
        int afterSay = File.ReadAllLines(path).Length;
        bool again = f.Shown("gpt", "ChatGPT", ChatPolicy.FontSafe("[ChatGPT] 철 캐러 감 → 북쪽"), "say", "AIPlanner.cs:510", mk);
        Program.Check(!again && File.ReadAllLines(path).Length == afterSay && extraMade == 0, "RL9q. the chat window line of a member's say is not written twice (role member only)");
        Program.Check(f.Shown("gpt", "ChatGPT", "[ChatGPT] (3,4) 폭발 벽 터뜨릴게, 3초 뒤 4칸 안 위험 - 가까이 오지 마", "say", "AIDetonate.cs:1019", mk), "RL9r. a say-kind notice that is no member's say is written");
        var n = P(File.ReadAllLines(path).Last());
        Program.Check(ExpJson.GetS(n, "role") == "notice" && ExpJson.GetS(n, "notice_kind") == "say" && ExpJson.GetS(n, "source") == "AIDetonate.cs:1019" && ExpJson.GetS(n, "from_id") == "gpt"
            && n["in_talk"] is bool ni && !ni && ExpJson.GetI(n, "seq") == 0 && ExpJson.GetS(n, "id") == f.Sess + ".n2" && ExpEndExtra.TileOf(n) is int[] nt && nt[0] == 7 && extraMade == 1,
            "RL9s. a mod notice: role notice, notice_kind (its ChatKind), source File.cs:line, from_id the member, its tile — " + File.ReadAllLines(path).Last());
        f.Shown("mod", "AI", "AI: 월드에 들어와 있는 AI가 없어 말을 전하지 못했습니다.", "command", "AIPlayerSpikeMod.Chat.cs:113", () => new ChatFileExtra());
        var nm = P(File.ReadAllLines(path).Last());
        Program.Check(ExpJson.GetS(nm, "from_id") == "mod" && ExpJson.GetS(nm, "notice_kind") == "command" && ExpJson.GetS(nm, "play_of") == "" && HasTimes(nm),
            "RL9t. a notice out of any member: from_id mod (no member clock in its extra: play -1, the real clock still there)");
        Program.Check(f.GameNotice("GainedItem", new[] { "Copper Ore", "3" }, "Common", new ChatFileExtra { Plays = pl2 }), "RL9u. a game notice is written");
        var g = P(File.ReadAllLines(path).Last());
        var gg = ExpJson.GetO(g, "game");
        Program.Check(ExpJson.GetS(g, "role") == "notice" && ExpJson.GetS(g, "notice_kind") == "game" && ExpJson.GetS(g, "source") == "ChatWindow.AddInfoText" && ExpJson.GetS(g, "from_id") == "game"
            && ExpJson.GetS(g, "text") == "GainedItem: Copper Ore | 3" && ExpJson.GetS(gg, "type") == "GainedItem" && string.Join(",", ExpJson.GetSA(gg, "fields")) == "Copper Ore,3" && ExpJson.GetS(gg, "rarity") == "Common",
            "RL9v. a game notice: role notice, notice_kind game, source, game {type, fields, rarity}, text type: fields — " + File.ReadAllLines(path).Last());
        // not hosting: no notice, its extra not even made
        worldDir = null; extraMade = 0;
        Program.Check(!f.Shown("gpt", "ChatGPT", "[ChatGPT] x", "error", "A.cs:1", mk) && !f.WriteHostLine("H", "x", null) && !f.GameNotice("NewItem", null, "", null) && extraMade == 0,
            "RL9w. not hosting: no host line, notice or game notice (and no extra made)");
        worldDir = wdir;
        var all = File.ReadAllLines(path);
        Program.Check(all.Length == file0 + 5 && all.Select(P).All(x => HasTimes(x)) && all.Select(P).All(x => ExpJson.GetI(x, "v") == 2),
            "RL0d. TIME: every line of the file — talk, host lines without @, mod notices, game notices — has t, clock and play (v 2)");
        var allIds = all.Select(l => ExpJson.GetS(P(l), "id")).ToList();
        Program.Check(allIds.Distinct().Count() == allIds.Count, "RL9x. ids stay unique with the lines out of the talk (<sess>.n<k>)");
    }

    // ------------------------------------------------------------------ L7 blocked exits on goal_end
    static void Blocked(string root)
    {
        Program.Check(ExpBlocked.Outcomes.Contains(AITravelRules.DeadEndHalt) && ExpBlocked.Outcomes.Contains(AITravelRules.LoopHalt)
            && !ExpBlocked.IsBlocked(AITravelRules.DarkHalt) && !ExpBlocked.IsBlocked(AITravelRules.LostHalt) && !ExpBlocked.IsBlocked("공간 3로 이어짐")
            && !ExpBlocked.IsBlocked("갈래에서 멈춤") && !ExpBlocked.IsBlocked("결과 전에 다른 출구를 고름") && !ExpBlocked.IsBlocked(""),
            "RL7a. blocked = the travel outcomes that say the way did not go on (dead end and loop are AITravelRules' words); a way on, a pause, a fork, an aborted exit are not");
        string travel = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AITravel.cs"));
        Program.Check(
            travel.Contains("ExitOutcomes.OutcomeWord(MoveHalt.Gone)")
            && travel.Contains("ExitOutcomes.OutcomeWord(MoveHalt.NavFail)")
            && travel.Contains("ExitOutcomes.OutcomeWord(sideHalt)")
            && ExpBlocked.Outcomes[0] == ExitOutcomes.OutcomeWord(MoveHalt.Gone)
            && ExpBlocked.Outcomes[1] == ExitOutcomes.OutcomeWord(MoveHalt.SideNone)
            && ExpBlocked.Outcomes[2] == ExitOutcomes.OutcomeWord(MoveHalt.SideMany)
            && ExpBlocked.Outcomes[3] == ExitOutcomes.OutcomeWord(MoveHalt.NavFail),
            "RL7b. AITravel writes the blocked outcomes via ExitOutcomes.OutcomeWord matching ExpBlocked.Outcomes");
        // base14g 합본 (2026-11-16): 막힘 말 나누기 (사용자 결정 2026-11-15, 3ce85b54) — the chosen end's two new words stay blocked;
        // RelostHalt (was '고른 출구가 막힘') is its own kind of halt, not blocked; the old words are gone
        Program.Check(ExpBlocked.IsBlocked("고른 쪽 끝에 이어지는 통로 없음") && ExpBlocked.IsBlocked("고른 쪽 끝에서 통로가 여럿")
            && !ExpBlocked.IsBlocked(AITravelRules.RelostHalt) && !ExpBlocked.IsBlocked("고른 쪽 끝이 막힘") && !ExpBlocked.IsBlocked("고른 출구가 막힘"),
            "RL7m. no passage on / several passages at the chosen end are blocked; the exit not found again on a new map (RelostHalt) and the old words are not");

        string cdir = Path.Combine(root, "AIPlayers", "w1", "claude");
        long clock = Now;
        var rec = new ExpRecorder(cdir, "w1", "claude") { Clock = () => clock, ClockText = () => Iso };
        rec.Load();
        rec.Play = 500;
        Program.Check(!rec.NoteBlocked(1, 2, 0, "고른 쪽 끝에 이어지는 통로 없음", ExitOutcomes.Blocked(ExitOutcome.SideNone), 3), "RL7c. no run open: not kept");
        var tok = new object();
        rec.GoalStart(tok, null, "explore", "explore", "", 0, "llm:claude#1", new ExpCond());
        Program.Check(!rec.NoteBlocked(5, 6, 0, "공간 4로 이어짐", ExitOutcomes.Blocked(ExitOutcome.Passed), 9) && rec.Open.blocked.Count == 0, "RL7d. an exit that went on is not kept");
        rec.Play = 512.34;
        Program.Check(rec.NoteBlocked(40, -7, 0, "고른 쪽 끝에 이어지는 통로 없음", ExitOutcomes.Blocked(ExitOutcome.SideNone), 3) && rec.NoteBlocked(41, -7, 2, AITravelRules.DeadEndHalt, ExitOutcomes.Blocked(ExitOutcome.DeadEnd), 12), "RL7e. blocked exits are kept on the open run");
        rec.SaveState();
        string state = File.ReadAllText(rec.StatePath);
        Program.Check(state.Contains("\"blocked\":[{\"key\":\"g:40,-7:E\""), "RL7f. exp_state.json's open run carries them meanwhile (a crash keeps them)");
        clock = Now + 60; rec.Play = 560;
        rec.End("exhausted", "", "nothing left to explore", -1, new ExpCond());
        var ev = File.ReadAllLines(rec.EventsPath).Select(P).Last(x => ExpJson.GetS(x, "kind") == "goal_end");
        var dd = ExpJson.GetO(ev, "d");
        var bl = dd != null && dd.TryGetValue("blocked", out var bo) ? (bo as List<object>)?.Cast<Dictionary<string, object>>().ToList() : null;
        Program.Check(bl != null && bl.Count == 2, "RL7g. goal_end d.blocked has the run's blocked exits");
        var b0 = bl != null && bl.Count > 0 ? bl[0] : null;
        Program.Check(b0 != null && ExpJson.GetS(b0, "key") == "g:40,-7:E" && ExpEndExtra.TileOf(b0) is int[] t0 && t0[0] == 40 && t0[1] == -7 && ExpJson.GetS(b0, "dir") == "E"
            && ExpJson.GetS(b0, "why") == "고른 쪽 끝에 이어지는 통로 없음" && ExpJson.GetI(b0, "steps") == 3 && bl[1] != null && ExpJson.GetS(bl[1], "dir") == "N" && ExpJson.GetS(bl[1], "why") == AITravelRules.DeadEndHalt,
            "RL7h. an entry: key (travel-memory's g:x,y:dir), tile (gate), dir, why (the travel words), steps — " + (b0 == null ? "none" : string.Join(",", b0.Keys)));
        Program.Check(bl != null && bl.All(x => HasTimes(x)) && ExpJson.GetL(b0, "t") == Now && Math.Abs(ExpJson.GetD(b0, "play") - 512.3) < 1e-9 && ExpJson.GetS(b0, "clock") == Iso,
            "RL0b. TIME: every blocked entry has its own t, play and clock (the moment it happened, not the goal's end)");
        var goalsLine = File.ReadAllLines(rec.GoalsPath).Last();
        var back = ExpRun.From(P(goalsLine));
        Program.Check(back != null && back.blocked.Count == 2 && back.blocked[1].key == "g:41,-7:N" && back.blocked[1].play == 512.3 && back.blocked[1].clock == Iso && back.ToJson() == goalsLine,
            "RL7i. goals.jsonl has them too and reads back to the same line (a rebuild of goals.jsonl keeps them)");
        // cap
        rec.GoalStart(new object(), tok, "explore", "explore", "", 0, "llm:claude#2", new ExpCond());
        for (int i = 0; i < ExpBlocked.Max + 3; i++) rec.NoteBlocked(i, 0, 1, "고른 출구가 사라짐", ExitOutcomes.Blocked(ExitOutcome.Gone), 0);
        Program.Check(rec.Open.blocked.Count == ExpBlocked.Max && rec.Open.blockedMore == 3 && rec.Open.ToJson().Contains("\"blocked_more\":3"), "RL7j. at most Max entries a run; the rest counted (blocked_more)");
        // a run without one: its line is as before (no blocked key)
        var plain = new ExpRun { run = "s.1", key = "gather:Wood" };
        Program.Check(!plain.ToJson().Contains("blocked"), "RL7k. a run with no blocked exit writes no blocked key (its line is as before)");
        // a session cut with blocked exits on the open run (saved with exp_state.json: the periodic save / the next event that
        // saves): the next load ends it as unknown with them
        rec.SaveState();
        var rec2 = new ExpRecorder(cdir, "w1", "claude") { Clock = () => Now + 120, ClockText = () => Iso };
        rec2.Load();
        var last = File.ReadAllLines(rec2.EventsPath).Select(P).Last(x => ExpJson.GetS(x, "kind") == "goal_end");
        var lb = ExpJson.GetO(last, "d");
        Program.Check(ExpJson.GetS(lb, "outcome") == "unknown" && lb.TryGetValue("blocked", out var lbo) && (lbo as List<object>)?.Count == ExpBlocked.Max && ExpJson.GetI(lb, "blocked_more") == 3,
            "RL7l. a goal cut by the session's end keeps its blocked exits in its unknown goal_end");
    }

    // ------------------------------------------------------------------ L8 avoid_set / avoid_clear
    static void Avoid(string root)
    {
        AvoidZone Z(string at, int x, int y, int r, string why, long set) => new AvoidZone { At = at, X = x, Y = y, R = r, Why = why, SetUnix = set };
        var before = new List<AvoidZone> { Z("tile:10,10", 10, 10, 5, "용암", Now - 600), Z("tile:20,0", 20, 0, 4, "슬라임 굴", Now - 300), Z("core", 0, 0, 3, "", Now - 100) };
        var after = new List<AvoidZone> { Z("tile:10,10", 10, 10, 5, "용암", Now - 600), Z("tile:20,0", 20, 0, 8, "슬라임 굴 넓게", Now), Z("ore:Copper@5,5", 5, 5, 3, "벌레", Now) };
        var ch = AvoidChange.Diff(before, after);
        Program.Check(ch.Count == 3 && ch[0].Kind == AvoidChange.SetKind && ch[0].Zone.At == "tile:20,0" && ch[0].Was?.R == 4
            && ch[1].Kind == AvoidChange.SetKind && ch[1].Zone.At == "ore:Copper@5,5" && ch[1].Was == null
            && ch[2].Kind == AvoidChange.ClearKind && ch[2].Zone.At == "core",
            "RL8a. Diff: a changed zone is set with was, a new one set, one taken off cleared, the same one nothing — " + string.Join(", ", ch.Select(c => c.Kind + " " + c.Zone.At)));
        Program.Check(AvoidChange.Diff(before, before).Count == 0 && AvoidChange.Diff(before, new List<AvoidZone>()).Count(c => c.Kind == AvoidChange.ClearKind) == 3,
            "RL8b. no change: no event; avoid [] clears every zone, one avoid_clear each");
        // review-M2 L-1: a zone whose why alone changed (same place, same r) is set with was; a list only reordered is no event
        var whyOnly = AvoidChange.Diff(before, new List<AvoidZone> { Z("tile:10,10", 10, 10, 5, "용암 넘침", Now), before[1], before[2] });
        Program.Check(whyOnly.Count == 1 && whyOnly[0].Kind == AvoidChange.SetKind && whyOnly[0].Zone.Why == "용암 넘침" && whyOnly[0].Was?.Why == "용암" && whyOnly[0].Was.R == 5 && whyOnly[0].Zone.R == 5,
            "RL8e. only the why changed: avoid_set with was (r the same)");
        var listR = new AIAvoidList(); listR.Load(before.Select(z => Z(z.At, z.X, z.Y, z.R, z.Why, z.SetUnix)));
        var beforeR = new List<AvoidZone>(listR.Zones);
        string chR = listR.Replace(new List<AvoidZone> { before[2], before[0], before[1] }, Now);
        Program.Check(chR != "" && AvoidChange.Diff(beforeR, new List<AvoidZone>(listR.Zones)).Count == 0 && listR.Zones.All(z => z.SetUnix == before.First(b => b.At == z.At).SetUnix),
            "RL8f. a list only reordered: Replace calls it a change, Diff gives no event (and every zone keeps its set time)");
        string js = AvoidChange.Json(ch[0], 3, 7, Now, Iso), jc = AvoidChange.Json(ch[2], 3, 7, Now, Iso);
        var s = P(js); var c2 = P(jc);
        Program.Check(ExpJson.GetS(s, "at") == "tile:20,0" && ExpEndExtra.TileOf(s) is int[] st && st[0] == 20 && ExpJson.GetI(s, "r") == 8 && ExpJson.GetS(s, "why") == "슬라임 굴 넓게"
            && ExpJson.GetL(s, "set") == Now && ExpJson.GetI(ExpJson.GetO(s, "was"), "r") == 4 && ExpJson.GetS(ExpJson.GetO(s, "was"), "why") == "슬라임 굴"
            && ExpJson.GetI(s, "zones") == 3 && ExpJson.GetI(s, "report") == 7 && ExpJson.GetS(s, "clock") == Iso,
            "RL8c. avoid_set d: at, tile, r, why, set, was, zones after, report, clock — " + js);
        Program.Check(ExpJson.GetS(c2, "at") == "core" && !c2.ContainsKey("tile") && ExpJson.GetL(c2, "set") == Now - 100 && ExpJson.GetL(c2, "held_s") == 100,
            "RL8d. avoid_clear d: the zone as it was (set time), held_s; no tile for core — " + jc);
        // as events: the line has t and play, d has clock
        string cdir = Path.Combine(root, "AIPlayers", "w1", "gpt");
        var rec = new ExpRecorder(cdir, "w1", "gpt") { Clock = () => Now, ClockText = () => Iso };
        rec.Load(); rec.Play = 42;
        foreach (var c in ch) rec.Event(c.Kind, rec.Open?.run, new List<string>(), "llm", AvoidChange.Json(c, 3, 7, Now, rec.ClockText()));
        var evs = File.ReadAllLines(rec.EventsPath).Select(P).Where(x => ExpJson.GetS(x, "kind").StartsWith("avoid_")).ToList();
        Program.Check(evs.Count == 3 && evs.All(x => HasTimes(ExpJson.GetO(x, "d"), x)) && evs.All(x => ExpJson.GetD(x, "play") == 42 && ExpJson.GetS(x, "src") == "llm"),
            "RL0c. TIME: every avoid_set / avoid_clear event has t and play (the event line) and clock (d)");
    }

    // ------------------------------------------------------------------ the game side, pinned by its source text
    static void Pins()
    {
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string R(string f) => File.ReadAllText(Path.Combine(scripts, f));
        string exp = R("AIExperience.cs"), planner = R("AIPlanner.cs"), chat = R("AIPlayerSpikeMod.Chat.cs"), mod = R("AIPlayerSpikeMod.cs"), travel = R("AITravel.cs");
        int iNote = travel.IndexOf("internal static void NoteExitResult(", StringComparison.Ordinal);
        int iHook = iNote < 0 ? -1 : travel.IndexOf("AIExperience.ExitResult(gate.X, gate.Y, dir, outcome, kind, steps, aborted);", iNote, StringComparison.Ordinal);
        int iEnsure = iNote < 0 ? -1 : travel.IndexOf("var s = Ensure();", iNote, StringComparison.Ordinal);
        Program.Check(iNote > 0 && iHook > iNote && iHook < iEnsure, "RL-P1. AITravel.NoteExitResult hands every closed exit to AIExperience.ExitResult first (one line; the travel record as before)");
        int iEx = exp.IndexOf("public static void ExitResult(", StringComparison.Ordinal);
        int iTry = iEx < 0 ? -1 : exp.IndexOf("try", iEx, StringComparison.Ordinal), iNb = iEx < 0 ? -1 : exp.IndexOf("r.NoteBlocked(x, y, dir, outcome, ExitOutcomes.Blocked(kind), steps)", iEx, StringComparison.Ordinal);
        int iCatch = iNb < 0 ? -1 : exp.IndexOf("catch (Exception e)", iNb, StringComparison.Ordinal);
        Program.Check(iEx > 0 && iTry > iEx && iTry < iNb && iCatch > iNb && exp.IndexOf("s.blockedErrLogged = true;", Math.Max(0, iCatch), StringComparison.Ordinal) > iCatch,
            "RL-P2. ExitResult: in its own try, a failure logged once per character (as Ate, 검수 1 F5), no file write");
        int iAv = exp.IndexOf("public static void AvoidChanged(", StringComparison.Ordinal);
        int iLoop = iAv < 0 ? -1 : exp.IndexOf("foreach (var c in changes)", iAv, StringComparison.Ordinal);
        int iTry2 = iLoop < 0 ? -1 : exp.IndexOf("try", iLoop, StringComparison.Ordinal), iEv = iLoop < 0 ? -1 : exp.IndexOf("r.Event(c.Kind, r.Open?.run, ents, \"llm\", AvoidChange.Json(c, zonesAfter, report, nowUnix, r.ClockText(), spot));", iLoop, StringComparison.Ordinal);
        Program.Check(iAv > 0 && iLoop > iAv && iTry2 > iLoop && iTry2 < iEv, "RL-P3. AvoidChanged: one event per zone change, each in its own try (one failing does not keep the others out)");
        int iApply = planner.IndexOf("private static void ApplyAvoid(", StringComparison.Ordinal);
        int iBefore = iApply < 0 ? -1 : planner.IndexOf("var before = new List<AvoidZone>(list.Zones);", iApply, StringComparison.Ordinal);
        int iRep = iApply < 0 ? -1 : planner.IndexOf("string changed = list.Replace(ok, now);", iApply, StringComparison.Ordinal);
        int iDiff = iApply < 0 ? -1 : planner.IndexOf("var changes = AvoidChange.Diff(before, new List<AvoidZone>(list.Zones));", iApply, StringComparison.Ordinal);
        int iCall = iApply < 0 ? -1 : planner.IndexOf("AIExperience.AvoidChanged(changes, list.Count, _reqReport, now);", iApply, StringComparison.Ordinal);
        Program.Check(iApply > 0 && iBefore > iApply && iBefore < iRep && iDiff > iRep && iCall > iDiff, "RL-P4. ApplyAvoid: the zones before, the replace, then the avoid events of what changed");
        Program.Check(planner.Contains("Chat.Add(Time.realtimeSinceStartup, AIAgent.Cur.Id, AIAgent.Cur.Name, null, false, say, AIExperience.ChatExtra(say, AIExperience.TileNow()), unix: UnixNow, timelineSeq: AITimelineSeq.Next());"),
            "RL-P5. a member's say goes to the world talk with the whole say and its tile");
        Program.Check(planner.Contains("AIPlayerSpikeMod.Reply($\"[{AIAgent.Cur.Name}] {say}\", ChatKind.Say);") && !planner.Contains("Trim(say, 80)"),
            "RL-P5b. 채팅-글자수: the chat window shows the whole say (no 80-char cut)");
        Program.Check(chat.Contains("targets.ConvertAll(a => a.Id), all, text, AIExperience.ChatExtra(text, AIExperience.HostTile(server)), unix: DateTimeOffset.UtcNow.ToUnixTimeSeconds(), timelineSeq: AITimelineSeq.Next());"),
            "RL-P6. a host line with a mention goes to the world talk with the host's tile");
        Program.Check(mod.Contains("AIPlanner.Chat.File = chatFile;") && mod.Contains("WorldDir = () => !InHostedGame(out _) || string.IsNullOrEmpty(WorldId) ? null : Path.Combine(Application.persistentDataPath, \"AIPlayers\", WorldId),")
            && mod.Contains("chatFile.Append = (path, text) => AIRecords.Writer.Append(path, text, AIRecordWriter.Utf8, 0, null, null, chatFile.Failed);"),
            "RL-P7. the mod installs the chat file: AIPlayers/<world>, only while hosting, through the shared record writer (no IO on the main thread)");
        string core = File.ReadAllText(Path.Combine(scripts, "Core", "AIChatLog.cs"));
        int iCls = core.IndexOf("public sealed class AIChatFile", StringComparison.Ordinal);
        Program.Check(iCls > 0 && core.IndexOf("File.Append", iCls, StringComparison.Ordinal) < 0 && core.IndexOf("WriteAllText", iCls, StringComparison.Ordinal) < 0,
            "RL-P8. AIChatFile writes only through its Append (the writer), never a file call of its own");

        // (나): every host line, the shown notices, the game's notices; never an /ai command
        int iCmd = chat.IndexOf("internal static bool TryHandleChatCommand(string message)", StringComparison.Ordinal);
        int iNotCmd = iCmd < 0 ? -1 : chat.IndexOf("if (!IsAiCommand(text))", chat.IndexOf("if (!IsAiCommand(text))", iCmd, StringComparison.Ordinal) + 1, StringComparison.Ordinal);
        int iMen = iNotCmd < 0 ? -1 : chat.IndexOf("TryHandleMention(text, message.Substring(0, idx).Trim());", iNotCmd, StringComparison.Ordinal);
        int iRet = iMen < 0 ? -1 : chat.IndexOf("return false;", iMen, StringComparison.Ordinal);
        Program.Check(iCmd > 0 && iNotCmd > iCmd && iMen > iNotCmd && iRet > iMen && chat.Split(new[] { "TryHandleMention(" }, StringSplitOptions.None).Length == 3,
            "RL-P9. host lines reach the file only through TryHandleMention, called for lines that are no /ai command (commands are not written)");
        int iTm = chat.IndexOf("private static void TryHandleMention(", StringComparison.Ordinal);
        Program.Check(iTm > 0 && chat.IndexOf("if (ids.Count == 0) { NoteHostLine(text, speaker); return; }", iTm, StringComparison.Ordinal) > iTm
            && chat.Split(new[] { "NoteHostLine(" }, StringSplitOptions.None).Length == 3, "RL-P10. a host line without @mention: NoteHostLine (the file only), its only call");
        int iReply = chat.IndexOf("internal static void Reply(", StringComparison.Ordinal);
        int iEnq = iReply < 0 ? -1 : chat.IndexOf("_pendingReplies.Enqueue(msg);", iReply, StringComparison.Ordinal);
        int iShown = iEnq < 0 ? -1 : chat.IndexOf("NoteShown(who, msg, kind, file, line);", iEnq, StringComparison.Ordinal);
        int iHide = iReply < 0 ? -1 : chat.IndexOf("if (!ChatPolicy.Show(kind, AIBrain.Verbose))", iReply, StringComparison.Ordinal);
        Program.Check(iReply > 0 && iHide > iReply && iEnq > iHide && iShown > iEnq && chat.Contains("[System.Runtime.CompilerServices.CallerFilePath] string file = \"\", [System.Runtime.CompilerServices.CallerLineNumber] int line = 0"),
            "RL-P11. Reply: a line that passed the hide rules and was queued for the chat window is noted, with its caller's file:line");
        Program.Check(chat.Split(new[] { "_pendingReplies.Enqueue(" }, StringSplitOptions.None).Length == 2,
            "RL-P12. Reply is the mod's only way into the chat window (one enqueue)");
        string patches = R("AIPlayerSpikePatches.cs");
        Program.Check(mod.Contains("TryPatch(AccessTools.Method(typeof(ChatWindow), nameof(ChatWindow.AddInfoText), new[] { typeof(string[]), typeof(Rarity), typeof(ChatWindow.MessageTextType), typeof(bool) }),")
            && mod.Contains("postfix: AccessTools.Method(typeof(AIPlayerSpikePatches), nameof(AIPlayerSpikePatches.InfoTextPostfix)));")
            && patches.Contains("public static void InfoTextPostfix(string[] formatFields, Rarity rarity, ChatWindow.MessageTextType messageTextType)"),
            "RL-P13. the game's notices: a postfix on the 4-argument ChatWindow.AddInfoText (the other overloads call it: one line per notice)");
        string allow = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "core-tests", "logshape-allow-recordlink.txt"));
        Program.Check(allow.Contains("EXP |  | EXP\t") && allow.Contains("ERROR chat file |  | ERROR\t"), "RL-P14. logshape allow list for the new log lines (review-M2 L-10)");
    }
}
