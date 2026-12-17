// Offline checks of the experience memory (AIExpCore.cs) without the game.
//  S1-S6  scenarios from the direction review (work/2026-11/2026-11-04-LLM-기억방향-검토/review.md, "최소 검증 사례")
//  T1-T7  cases from the independent check (work/2026-11/2026-11-04-LLM-기억/2-검수.md) and its notes R3, R6, R8
//  N1-N3  cases from the re-check (2-검수.md "재검수": G1 latest block only, G2 repeats with a growing wait, G3 craft
//         blocks undone only by that item's recipe)
//  S5     a 100-hour synthetic play of one character with the real gather set: file sizes, load time at every
//         restart, report part size and time, and whether the right experience is picked
// dotnet run -c Release -- [work dir]
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

public static class Program
{
    static int _fail;
    static long _clock = 1_800_000_000;
    static string _root;
    static void Check(bool ok, string what) { Console.WriteLine($"  [{(ok ? "OK" : "FAIL")}] {what}"); if (!ok) _fail++; }

    const string TOOL = "모을 방법이 없음 — 보이는 목표 품목 벽 0개 · 보이는 목표 광석 (3,4): 도구 부족(추정 피해 10 ≤ 감소 12)";
    const string NOSRC = "모을 방법이 없음 — 보이는 목표 품목 벽 0개(닿는 것), 파 들어갈 수 있는 목표 광석 0개, 기억한 목표 광석 0곳(갈 길 없음), 탐험할 새 구역 없음";
    const string WAIT = "할 수 있는 행동이 기다리기뿐(5번 연속) · 잠시 뺀 대상: mine:3,4";
    const string CRAFT = "만들 방법이 없음 — 구리 작업대에서만 만들 수 있음, 보이는 곳에 없음";
    const string CRAFT_TOOL = "만들 방법이 없음 — 재료 TinOre: 보이는 목표 광석 (1,2): 도구 부족";

    static ExpRecorder NewRec(string dir, string ch = "claude")
    {
        var r = new ExpRecorder(dir, "w1", ch) { Clock = () => _clock };
        r.Load();
        return r;
    }
    static ExpRecorder Rec(string name) => NewRec(Path.Combine(_root, name));
    static ExpCond C(int lv, string area, int hp = -1) => new ExpCond { toolLv = lv, weaponLv = lv, armorLv = lv, hpMax = hp > 0 ? hp : 100 + 10 * lv, area = area, cell = "0,0", tool = "Pick" + lv, weapon = "Sword" + lv, seen = 100, stations = 2 };
    static ExpCond G(int tool, int wpn, int arm, string area, int hp = 100, int seen = 100, int st = 2) => new ExpCond { toolLv = tool, weaponLv = wpn, armorLv = arm, hpMax = hp, area = area, cell = "0,0", tool = "P" + tool, weapon = "W" + wpn, seen = seen, stations = st };
    static ExpCond With(ExpCond c, int ore) { c.ore = ore; return c; }
    static string Note(string report, string key)
    {
        int i = report.IndexOf($"\"key\":\"{key}\"", StringComparison.Ordinal);
        if (i < 0) return "(key not in report)";
        int n = report.IndexOf("\"note\":\"", i, StringComparison.Ordinal);
        int e = report.IndexOf("\"}", n, StringComparison.Ordinal);
        return report.Substring(n + 8, e - n - 8);
    }
    static void Run(ExpRecorder r, string key, string why, string outcome, string cls, ExpCond c0, ExpCond c1, double secs = 120, int cmiss = -1, int cst = -1, ExpEndExtra extra = null)
    {
        var g = new object(); string kind = key.Split(':')[0]; string item = key.Contains(":") ? key.Split(':')[1] : "";
        r.GoalStart(g, null, key, kind, item, 3, "llm:claude#1", c0); r.Play += secs; _clock += (long)secs;
        r.Open.craftMissing = cmiss; r.Open.craftStation = cst;
        r.GoalEnd(g, why, outcome, cls, 0, c1, c1.area, extra);
    }
    static List<Dictionary<string, object>> Events(string dir) =>
        Directory.GetFiles(dir, "events*.jsonl").SelectMany(f => File.ReadAllLines(f)).Where(l => l.Length > 1).Select(l => (Dictionary<string, object>)ExpJson.Parse(l)).ToList();
    static bool IdsOk(string dir) { var ids = Events(dir).Select(e => ExpJson.GetL(e, "id")).ToList(); return ids.Distinct().Count() == ids.Count && ids.SequenceEqual(ids.OrderBy(x => x)); }

    public static int Main(string[] args)
    {
        // base14g (2026-11-15): the default work dir was one fixed %TEMP%\exp-sim, deleted at start, so two runs at once
        // (gates in two worktrees) deleted each other's files: false FAILs ('(key not in report)', exp_state.json.tmp in use).
        // Now a run without an arg gets its own dir %TEMP%\exp-sim-<pid>-<id> and removes only that dir when all checks
        // pass (kept on a failure, to look at). A dir given as the arg is used as before (deleted at start, left in place).
        // Beside %TEMP%\exp-sim, not inside it: an older exp-sim (a worktree without this fix) still deletes that whole dir.
        bool own = args.Length == 0;
        _root = own ? Path.Combine(Path.GetTempPath(), $"exp-sim-{Environment.ProcessId}-{Guid.NewGuid().ToString("N").Substring(0, 8)}") : args[0];
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
        Directory.CreateDirectory(_root);
        Console.WriteLine($"work dir {_root}");

        Console.WriteLine("S1 one goal, two downs, done");
        {
            string d = Path.Combine(_root, "s1");
            var r = NewRec(d);
            var g = new object();
            r.GoalStart(g, null, "gather:TinOre", "gather", "TinOre", 3, "llm:claude#1", C(2, "Slime"));
            r.Play += 30; r.Down(new[] { "Caveling" }, "적 근처", C(2, "Slime"));
            r.Play += 20; r.Down(new[] { "Caveling", "Slime" }, "적 근처", C(2, "Slime"));
            r.Play += 40;
            Check(r.GoalEnd(g, "goal done", "completed", "", 3, C(2, "Slime")), "goal end accepted");
            Check(r.Book.Rows.Count == 1 && r.Book.Rows[0].outcome == "completed", "1 run, completed");
            Check(r.Book.Rows[0].downs == 2, $"downs inside the run = 2 (got {r.Book.Rows[0].downs})");
            var ev = Events(d);
            Check(ev.Count(e => ExpJson.GetS(e, "kind") == "down" && ExpJson.GetS(e, "run") == r.Book.Rows[0].run) == 2, "2 down events carry the run id");
            Check(ev.Count(e => ExpJson.GetS(e, "kind") == "goal_end") == 1, "1 goal_end event");
            Check(r.Book.Rows[0].downBy.SequenceEqual(new[] { "Caveling", "Caveling" }), "a down without causes: down_by is the first enemy seen, as before");

            // 쓰러진 원인 (2026-11-11): a down with its causes — live down 3 (an explosive wall blew, slimes 10 tiles away)
            Console.WriteLine("S1b a down with its causes");
            {
                string db = Path.Combine(_root, "s1b");
                var rb = NewRec(db);
                var gb = new object();
                rb.GoalStart(gb, null, "gather:CopperOre", "gather", "CopperOre", 25, "llm:gemini#43", C(1, "Slime"));
                var hit = AIDownCause.Classify(new HurtEvidence { MinedName = "WallNaturalExplosiveBlock", MinedAgo = 0.5f, MinedDist = 0.8f }, 100f, 128, 128, 0);
                var hits = new List<HurtHit> { hit };
                string cause = "2026-11-11 23:24:04 (5.8,48.0) " + AIDownCause.Sentence(hits, 100f, "AggressiveSlimeBlob 10.2 hp150, MushroomEnemy 10.7 hp105", 63);
                rb.Play += 30; rb.Down(new[] { "AggressiveSlimeBlob", "MushroomEnemy" }, cause, C(1, "Slime"), AIDownCause.By(hits, 100f), new[] { 6, 48 });
                rb.Play += 5; rb.Down(new[] { "Goat" }, "2026-11-11 23:25:00 (1.0,1.0) x", C(1, "Slime"), AIDownCause.By(new List<HurtHit>(), 200f), new[] { 1, 1 });
                rb.Play += 5; rb.Down(new string[0], "2026-11-11 23:26:00 (1.0,1.0) y", C(1, "Slime"),
                    AIDownCause.By(new List<HurtHit> { AIDownCause.Classify(new HurtEvidence { FoeName = "CavelingBrute", FoeDist = 1.2f }, 300f, 40, 40, 0) }, 300f), null);
                // 검수 1-2: nothing explained it, one enemy kind within reach — d.near, not a cause
                rb.Play += 5; rb.Down(new[] { "CavelingBrute", "Goat" }, "2026-11-12 00:10:00 (1.0,1.0) z", C(1, "Slime"), AIDownCause.By(new List<HurtHit>(), 400f), new[] { 1, 1 }, "CavelingBrute");
                rb.GoalEnd(gb, "goal done", "completed", "", 25, C(1, "Slime"));
                var evb = Events(db).Where(e => ExpJson.GetS(e, "kind") == "down").ToList();
                var d0 = (Dictionary<string, object>)evb[0]["d"]; var ents0 = ExpJson.GetSA(evb[0], "ents");
                var by0 = (Dictionary<string, object>)((List<object>)d0["by"])[0];
                Check(ExpJson.GetS(by0, "kind") == "explosion" && ExpJson.GetS(by0, "name") == "WallNaturalExplosiveBlock" && ExpJson.GetI(by0, "dmg") == 128 && ExpJson.GetI(by0, "n") == 1 && ExpJson.GetS(by0, "src") == "mined",
                    "the down event carries d.by: explosion WallNaturalExplosiveBlock 128 x1 (mined)");
                Check(ExpJson.GetSA(d0, "enemies").SequenceEqual(new[] { "AggressiveSlimeBlob", "MushroomEnemy" }) && ents0.Contains("enemy:AggressiveSlimeBlob") && ents0.Contains("enemy:MushroomEnemy"),
                    "d.enemies and the enemy: ents keep their meaning: the enemies seen at the down");
                Check(ents0.Contains("item:WallNaturalExplosiveBlock") && ents0.Contains("cell:0,0") && ents0.Contains("area:Slime"), "the thing that exploded is an item: ent (the down is found by it)");
                var tile0 = (List<object>)d0["tile"];
                Check(tile0.Count == 2 && Convert.ToInt32(tile0[0]) == 6 && Convert.ToInt32(tile0[1]) == 48 && ExpJson.GetS(d0, "cause").StartsWith("2026-11-11 23:24:04 (5.8,48.0) 폭발:"),
                    "d.tile is the down's tile; d.cause keeps its head '날짜 시각 (x,z) '");
                var d1 = (Dictionary<string, object>)evb[1]["d"];
                Check(ExpJson.GetS((Dictionary<string, object>)((List<object>)d1["by"])[0], "kind") == "unknown" && !ExpJson.GetSA(evb[1], "ents").Any(x => x.StartsWith("item:")),
                    "a down nothing explains: d.by is one unknown cause (the Goat seen is not it)");
                Check(ExpJson.GetSA(evb[2], "ents").Contains("enemy:CavelingBrute") && !((Dictionary<string, object>)evb[2]["d"]).ContainsKey("tile"),
                    "an enemy that did it is an enemy: ent even when none is in view at the down; no tile given, none written");
                Check(rb.Book.Rows[0].downBy.SequenceEqual(new[] { "WallNaturalExplosiveBlock", "원인 모름", "CavelingBrute", "원인 모름" }),
                    $"the run's down_by is each down's first cause, not the nearest enemy seen (got {string.Join(",", rb.Book.Rows[0].downBy)})");
                var d3 = (Dictionary<string, object>)evb[3]["d"];
                Check(ExpJson.GetS(d3, "near") == "CavelingBrute" && ExpJson.GetS((Dictionary<string, object>)((List<object>)d3["by"])[0], "kind") == "unknown" && !d0.ContainsKey("near") && !d1.ContainsKey("near"),
                    "a down nothing explains with one kind within reach: d.near names it, d.by stays unknown (down_by '원인 모름'); other downs have no d.near");
                // 기억 정비 R1 (2026-11-12): what it was doing at the down — 실기 4판: no goal, no skill, the last choice '캐기'
                Check(!d0.ContainsKey("goal") && !d0.ContainsKey("doing") && !d0.ContainsKey("last"), "R1a. a caller that does not give goal/doing/last writes the down as before");
                string dbr = Path.Combine(_root, "s1b-r1");
                var rr = NewRec(dbr);
                rr.Play += 3; rr.Down(new string[0], "2026-11-12 09:15:00 (-33.3,32.0) 폭발", C(1, "Slime"), null, new[] { -33, 32 }, "",
                    AIDownCause.GoalAtDown(false, ""), AIDownCause.DoingAtDown("없음", "'캐기'(mine:-32,32)"), "'캐기'(mine:-32,32)");
                var og1 = new object(); rr.GoalStart(og1, null, "gather:CopperOre", "gather", "CopperOre", 25, "llm:gemini#3", C(1, "Slime"));
                rr.Play += 3; rr.Down(new string[0], "2026-11-12 09:20:00 (1.0,1.0) x", C(1, "Slime"), null, new[] { 1, 1 }, "",
                    AIDownCause.GoalAtDown(true, "구리 광석(CopperOre) 25개 모으기"), AIDownCause.DoingAtDown("TunnelSkill mine:3,49", "'캐기'(mine:3,49)"), "'캐기'(mine:3,49)");
                var evr = Events(dbr).Where(e => ExpJson.GetS(e, "kind") == "down").ToList();
                var dr0 = (Dictionary<string, object>)evr[0]["d"]; var dr1 = (Dictionary<string, object>)evr[1]["d"];
                Check(ExpJson.GetS(dr0, "goal") == "없음" && ExpJson.GetS(dr0, "doing") == "'캐기'(mine:-32,32)" && ExpJson.GetS(dr0, "last") == "'캐기'(mine:-32,32)",
                    "R1b. no goal, no skill: d.goal '없음', d.doing the last choice (실기 4판: it was hitting the wall)");
                Check(ExpJson.GetS(dr1, "goal") == "구리 광석(CopperOre) 25개 모으기" && ExpJson.GetS(dr1, "doing") == "TunnelSkill mine:3,49",
                    "R1c. with a goal and a running skill: d.goal is the goal's text, d.doing the skill");
            }

            // 기억 정비 R2·R4 (2026-11-12): a run's end values for every end — 11-11: 9 of 9 replaced runs ended got -1
            Console.WriteLine("S1c end values: got / took / moved / tile");
            {
                string de = Path.Combine(_root, "s1c");
                var re = NewRec(de);
                var ga = new object(); var gb2 = new object(); var gs = new object(); var gg = new object(); var gx = new object();
                re.GoalStart(ga, null, "gather:CopperOre", "gather", "CopperOre", 25, "llm:gemini#5", C(1, "Slime"), 3);
                re.Play += 60;
                // replaced by a pick: the gather run gets the count the game side read (it was -1)
                re.GoalStart(gb2, ga, "craft:CopperPickaxe", "craft", "CopperPickaxe", 1, "llm:gemini#9", C(1, "Slime"), 0, null,
                    new ExpEndExtra { got = 12, tile = new[] { 5, 49 } });
                re.Play += 20; re.GoalEnd(gb2, "goal done", "completed", "", 1, C(1, "Slime"), null, new ExpEndExtra { got = 1, tile = new[] { 2, 3 } });
                re.GoalStart(gs, null, "smelt:CopperBar", "smelt", "CopperBar", 6, "llm:gemini#12", C(1, "Slime"));
                re.Play += 90; re.GoalEnd(gs, "goal done", "completed", "", -1, C(1, "Slime"), null, new ExpEndExtra { took = 6, tile = new[] { 0, 1 } });
                re.GoalStart(gg, null, "give:CopperHelm", "give", "CopperHelm", 1, "llm:gemini#15", C(1, "Slime"));
                re.Play += 10; re.GoalEnd(gg, "", "blocked", "no_place", -1, C(1, "Slime"), null, new ExpEndExtra { moved = 1 });
                re.GoalStart(gx, null, "gather:TinOre", "gather", "TinOre", 2, "host", C(1, "Slime"));
                re.Play += 5; re.End("unknown", "", "접속 끊김·초기화로 목표의 끝을 보지 못함", -1, C(1, "Slime"), null, new ExpEndExtra());
                var rows = re.Book.Rows;
                Check(rows[0].outcome == "replaced" && rows[0].got == 12 && rows[0].tile != null && rows[0].tile[0] == 5 && rows[0].tile[1] == 49,
                    $"R2a. a replaced gather run keeps the count read at the replace (got {rows[0].got}, was -1) and the tile");
                Check(rows[1].got == 1 && rows[1].tile[0] == 2 && rows[1].took == -1 && rows[1].moved == -1, "R2b. a run's own end: the caller's got stays first; tile written");
                Check(rows[2].took == 6 && rows[2].got == -1, "R2c. smelt: the outputs taken are written as took");
                Check(rows[3].moved == 1 && rows[3].outcome == "blocked" && rows[3].tile == null, "R2d. give: the things moved are written as moved (a blocked end the same way); no tile known, none written");
                Check(rows[4].outcome == "unknown" && rows[4].got == -1 && rows[4].took == -1 && rows[4].moved == -1 && rows[4].tile == null,
                    "R2e. a reset that could read nothing writes the run as before");
                var ge = Events(de).Where(e => ExpJson.GetS(e, "kind") == "goal_end").ToList();
                var ge0 = (Dictionary<string, object>)ge[0]["d"]; var ge4 = (Dictionary<string, object>)ge[4]["d"];
                Check(ExpJson.GetI(ge0, "got") == 12 && ((List<object>)ge0["tile"]).Count == 2 && !ge0.ContainsKey("took") && !ge0.ContainsKey("moved")
                    && !ge4.ContainsKey("tile") && !ge4.ContainsKey("took"), "R4a. the goal_end event carries got / tile only when known; nothing new on a run that read nothing");
                var back = NewRec(de);   // goals.jsonl and the state read back
                var br = back.Book.Rows;
                Check(br.Count == 5 && br[0].got == 12 && br[0].tile[1] == 49 && br[2].took == 6 && br[3].moved == 1 && br[4].tile == null,
                    "R4b. goals.jsonl reads the new fields back; an old-looking line reads the same as before");
                Check(ExpRun.From(new Dictionary<string, object> { ["run"] = "1.2", ["key"] = "gather:X" }).took == -1 && ExpRun.From(new Dictionary<string, object> { ["run"] = "1.2", ["key"] = "gather:X" }).tile == null,
                    "R4c. an old line without the fields: took / moved -1, tile null");
            }

            Console.WriteLine("S2 repeats and restarts");
            Check(!r.GoalEnd(g, "goal done", "completed", "", 3, C(2, "Slime")), "second end of the same goal ignored");
            var g2 = new object();
            r.GoalStart(g2, null, "gather:CopperOre", "gather", "CopperOre", 5, "host", C(2, "Slime"));
            r.Play += 10;
            var r2 = NewRec(d);
            Check(r2.Book.Rows.Count == 2 && r2.Book.Rows[1].outcome == "unknown", "restart: the open run is closed once as unknown");
            var r3 = NewRec(d);
            Check(r3.Book.Rows.Count == 2, "another restart: still 2 runs");
            var g3 = new object();
            r3.GoalStart(g3, null, "craft:WoodPickaxe", "craft", "WoodPickaxe", 1, "llm:claude#2", C(2, "Slime"));
            string stateBefore = File.ReadAllText(r3.StatePath);
            r3.Play += 15; r3.GoalEnd(g3, "goal done", "completed", "", 1, C(2, "Slime"));
            File.WriteAllText(r3.StatePath, stateBefore);
            var lines = File.ReadAllLines(r3.GoalsPath).ToList(); lines.RemoveAt(lines.Count - 1); File.WriteAllLines(r3.GoalsPath, lines);
            var r4 = NewRec(d);
            Check(r4.Book.Rows.Count == 3 && r4.Book.Rows[2].outcome == "completed", "end found in the events after a stop before the state save (no unknown added)");
            Check(IdsOk(d), $"event ids unique and increasing over {Events(d).Select(e => ExpJson.GetS(e, "sess")).Distinct().Count()} sessions");
            File.Delete(r4.GoalsPath);
            var r5 = NewRec(d);
            Check(r5.Book.Rows.Select(x => x.run + x.outcome).SequenceEqual(r4.Book.Rows.Select(x => x.run + x.outcome)), "goals.jsonl deleted: rebuilt from the events, same runs");
        }

        Console.WriteLine("S3 blocked with a weak pick, then a better pick");
        {
            var r = Rec("s3");
            for (int i = 0; i < 2; i++) Run(r, "gather:TinOre", TOOL, "blocked", "tool_weak", C(1, "Slime"), C(1, "Slime"), 60);
            Check(r.Book.ByKey["gather:TinOre"].All(x => x.cls == "tool_weak"), "S3 blocked runs keep explicit tool_weak cls");
            string n1 = Note(r.Report(C(1, "Slime"), "gather:TinOre", new[] { "gather:TinOre" }), "gather:TinOre");
            Check(n1.Contains("아직 풀리지 않은 막힘(도구 부족: 캐는 도구 레벨이 그대로 1; 바뀐 것 없이 연속 2번)"), $"same pick: '{n1}'");
            string n2 = Note(r.Report(C(2, "Slime"), "gather:TinOre", new[] { "gather:TinOre" }), "gather:TinOre");
            Check(!n2.Contains("아직 풀리지") && n2.Contains("다시 해 볼 만함") && n2.Contains("캐는 도구 레벨 1→2"), $"better pick: '{n2}'");
            Run(r, "gather:TinOre", "goal done", "completed", "", C(2, "Slime"), C(2, "Slime"), 90);
            string n3 = Note(r.Report(C(2, "Slime"), "gather:TinOre", new[] { "gather:TinOre" }), "gather:TinOre");
            Check(n3.Contains("막힘 2번 뒤에 완료함") && !n3.Contains("아직 풀리지"), $"done after: '{n3}'");
        }

        Console.WriteLine("S4 not failures, other character");
        {
            var r = Rec("s4");
            var a = new object(); r.GoalStart(a, null, "gather:Wood", "gather", "Wood", 5, "llm:claude#1", C(1, "Slime")); r.Play += 20; r.GoalEnd(a, "/ai stop", "cancelled", "", 1, C(1, "Slime"), null, new ExpEndExtra { by = EndBy.Host });
            var b = new object(); r.GoalStart(b, null, "gather:Wood", "gather", "Wood", 5, "llm:claude#2", C(1, "Slime")); r.Play += 20;
            var c = new object(); r.GoalStart(c, b, "follow", "follow", "", 0, "host", C(1, "Slime")); r.Play += 20; r.GoalEnd(c, "/ai goal 없음", "cancelled", "", -1, C(1, "Slime"), null, new ExpEndExtra { by = EndBy.Host });
            var e = new object(); r.GoalStart(e, null, "gather:Wood", "gather", "Wood", 5, "llm:claude#3", C(1, "Slime")); r.Play += 20; r.GoalEnd(e, "3 consecutive failures: 시간 초과", "system", "", 0, C(1, "Slime"));
            var f = new object(); r.GoalStart(f, null, "gather:Wood", "gather", "Wood", 5, "llm:claude#4", C(1, "Slime")); r.Play += 20;
            var r2 = Rec("s4");
            var outs = r2.Book.ByKey["gather:Wood"].Select(x => x.outcome).ToList();
            Check(outs.SequenceEqual(new[] { "cancelled", "replaced", "system", "unknown" }), $"outcomes {string.Join(",", outs)}");
            string rep = r2.Report(C(1, "Slime"), "gather:Wood", new[] { "gather:Wood" });
            Check(rep.Contains("\"key\":\"gather:Wood\",\"runs\":4,\"done\":0,\"blocked\":0,\"other\":4,\"block\":\"없음\"") && !Note(rep, "gather:Wood").Contains("막힘"), "4 runs, blocked 0");
            var other = NewRec(Path.Combine(_root, "s4-gpt"), "gpt");
            Run(other, "gather:CopperOre", TOOL, "blocked", "tool_weak", C(1, "Slime"), C(1, "Slime"));
            Check(!r2.Report(C(1, "Slime"), "gather:CopperOre", new[] { "gather:CopperOre" }).Contains("CopperOre"), "gpt's CopperOre run is not in Claude's report");
        }

        Console.WriteLine("S6 events file rotation");
        {
            string d = Path.Combine(_root, "s6");
            var r = NewRec(d); r.RotateBytes = 32 * 1024;
            for (int i = 0; i < 300; i++)
            {
                var g = new object(); r.GoalStart(g, null, "gather:Wood", "gather", "Wood", 2, "llm:claude#" + i, C(1, "Slime"));
                for (int k = 0; k < 3; k++) r.Event("fight", r.Open.run, new[] { "enemy:Slime" }, "game", "{\"secs\":5}");
                r.Play += 60; r.GoalEnd(g, i % 5 == 0 ? NOSRC : "goal done", i % 5 == 0 ? "blocked" : "completed", i % 5 == 0 ? "no_source" : "", 2, C(1, "Slime"));
                if (i == 150) { r = NewRec(d); r.RotateBytes = 32 * 1024; }
            }
            int files = Directory.GetFiles(d, "events*.jsonl").Length;
            var ids = Events(d).Select(e => ExpJson.GetL(e, "id")).OrderBy(x => x).ToList();
            Check(files > 3, $"rotated into {files} files");
            Check(ids.Distinct().Count() == ids.Count && ids[ids.Count - 1] == ids.Count, $"ids 1..{ids.Count} once each across files and a restart");
            File.Delete(r.GoalsPath);
            Check(NewRec(d).Book.Rows.Count == 300, $"rebuilt 300 runs from {files} files");
        }

        // ---------------------------------------------------------------- the independent check's cases
        Console.WriteLine("T1 (F1) pick made inside the run, still blocked: judged by the end conditions");
        {
            var r = Rec("t1");
            Run(r, "gather:TinOre", TOOL, "blocked", "tool_weak", G(1, 1, 0, "Slime"), G(2, 1, 0, "Slime"));
            Check(r.Book.ByKey["gather:TinOre"][0].cls == "tool_weak", "T1 blocked run keeps explicit tool_weak cls");
            string n = Note(r.Report(G(2, 1, 0, "Slime"), "", new[] { "gather:TinOre" }), "gather:TinOre");
            Check(n.Contains("아직 풀리지 않은 막힘(도구 부족: 캐는 도구 레벨이 그대로 2)"),$"now = the pick it failed with: '{n}'");
            string n2 = Note(r.Report(G(3, 1, 0, "Slime"), "", new[] { "gather:TinOre" }), "gather:TinOre");
            Check(n2.Contains("다시 해 볼 만함") && n2.Contains("캐는 도구 레벨 2→3"), $"a better pick than at the end: '{n2}'");
        }

        Console.WriteLine("T2 (F2) unrelated changes do not undo a block; the area is where the goal was worked");
        {
            var r = Rec("t2");
            Run(r, "gather:TinOre", TOOL, "blocked", "tool_weak", G(1, 1, 0, "Larva"), G(1, 1, 0, "Larva"));
            Check(r.Book.ByKey["gather:TinOre"][0].cls == "tool_weak", "T2 blocked run keeps explicit tool_weak cls");
            string a = Note(r.Report(G(1, 1, 1, "Larva"), "", new[] { "gather:TinOre" }), "gather:TinOre");
            string b = Note(r.Report(G(1, 1, 0, "Slime", 150), "", new[] { "gather:TinOre" }), "gather:TinOre");
            Check(a.Contains("아직 풀리지 않은 막힘(") && !a.Contains("다시 해 볼"), $"armor 0→1: '{a}'");
            Check(b.Contains("아직 풀리지 않은 막힘(") &&!b.Contains("다시 해 볼") && b.Contains("Larva에서"), $"reported at the core (Slime), more health: '{b}'");
            var g = new object(); r.GoalStart(g, null, "gather:CopperOre", "gather", "CopperOre", 3, "llm:claude#2", G(1, 1, 0, "Larva"));
            r.Play += 60; r.Down(new[] { "Caveling" }, "x", G(1, 1, 0, "Larva")); r.Play += 60; r.GoalEnd(g, "goal done", "completed", "", 3, G(1, 1, 0, "Larva"), "Larva");
            string c = Note(r.Report(G(1, 1, 0, "Slime"), "", new[] { "gather:CopperOre" }), "gather:CopperOre");
            string d = Note(r.Report(G(1, 3, 0, "Slime"), "", new[] { "gather:CopperOre" }), "gather:CopperOre");
            Check(c.Contains("마지막 쓰러짐 때와 무기·방어구·체력 같음"), $"down, same weapon: '{c}'");
            Check(d.Contains("달라짐: 무기 레벨 1→3"), $"down, better weapon: '{d}'");
        }

        Console.WriteLine("T3 (B1) blocks a better pick cannot undo: undone by new finds or by time; explore never stays blocked");
        {
            var r = Rec("t3");
            Run(r, "gather:CopperOre", NOSRC, "blocked", "no_source", G(1, 1, 0, "Slime"), With(G(1, 1, 0, "Slime", seen: 100), 0));
            Run(r, "craft:CopperWorkbench", CRAFT, "blocked", "cannot_craft", G(1, 1, 0, "Slime"), G(1, 1, 0, "Slime"), 120, 0, 0);
            Run(r, "explore", WAIT, "blocked", "only_wait", G(1, 1, 0, "Slime"), G(1, 1, 0, "Slime", seen: 100));
            var g = new object(); r.GoalStart(g, null, "explore", "explore", "", 0, "llm:claude#9", G(1, 1, 0, "Slime")); r.Play += 120; r.GoalEnd(g, "nothing left to explore", "exhausted", "", -1, G(1, 1, 0, "Slime", seen: 100), "Slime");
            Check(r.Book.ByKey["gather:CopperOre"][0].cls == "no_source" && r.Book.ByKey["craft:CopperWorkbench"][0].cls == "cannot_craft"
                && r.Book.ByKey["explore"][0].cls == "only_wait" && r.Book.ByKey["explore"][1].outcome == "exhausted" && r.Book.ByKey["explore"][1].cls == "",
                "T3 blocked/exhausted runs keep explicit cls values before ExpResolve verdicts");
            var cands = new[] { "gather:WallDirtBlock", "gather:CopperOre", "gather:TinOre", "gather:Wood", "craft:CopperWorkbench", "explore", "follow" };
            Func<string, int> ore0 = _ => 0, ore2 = n => n == "CopperOre" ? 2 : 0;
            Func<string, (int, int)> craft00 = _ => (0, 0), craft01 = _ => (0, 1);
            r.Play += 300;
            string rep = r.Report(G(1, 1, 0, "Slime"), "", cands, ore0, craft00);
            Check(Note(rep, "gather:CopperOre").Contains("아직 풀리지 않은 막힘(모을 곳 못 찾음"), $"5 min later, nothing new: {Note(rep, "gather:CopperOre")}");
            Check(Note(rep, "craft:CopperWorkbench").Contains("아직 풀리지 않은 막힘(만들 방법 없음"), $"5 min later: {Note(rep, "craft:CopperWorkbench")}");
            Check(Note(rep, "explore").Contains("아직 풀리지 않은 막힘(탐험할 곳 없음") && Note(rep, "explore").Contains("마지막 완료 뒤 막힘 2번"), $"5 min later: {Note(rep, "explore")}");
            string ns = Note(r.Report(G(1, 1, 0, "Slime", seen: 106), "", cands, ore0, craft00), "gather:CopperOre");
            Check(ns.Contains("아직 풀리지 않은 막힘(모을 곳 못 찾음: 새 땅 6칸을 봤지만 CopperOre은(는) 더 기억하지 못함"), $"an ore, 6 new cells but no more copper remembered (weak hint, P1): '{ns}'");
            Run(r, "gather:Wood", NOSRC, "blocked", "no_source", G(1, 1, 0, "Slime"), G(1, 1, 0, "Slime", seen: 100));   // not an ore: ore unknown (-1)
            Check(r.Book.ByKey["gather:Wood"][0].cls == "no_source", "T3 non-ore gather keeps explicit no_source cls");
            string nw = Note(r.Report(G(1, 1, 0, "Slime", seen: 106), "", new[] { "gather:Wood" }, ore0, craft00), "gather:Wood");
            Check(nw.Contains("다시 해 볼 만함") && nw.Contains("새 땅 6칸"), $"not an ore, 6 new cells explored: '{nw}'");
            string no = Note(r.Report(G(1, 1, 0, "Slime"), "", cands, ore2, craft00), "gather:CopperOre");
            Check(no.Contains("다시 해 볼 만함") && no.Contains("CopperOre을(를) 2곳 더 기억함"), $"2 more copper ores remembered: '{no}'");
            string nc = Note(r.Report(G(1, 1, 0, "Slime"), "", cands, ore0, craft01), "craft:CopperWorkbench");
            Check(nc.Contains("다시 해 볼 만함") && nc.Contains("제작대를 기억함"), $"its station now remembered: '{nc}'");
            string ne = Note(r.Report(G(2, 1, 0, "Slime"), "", cands, ore0, craft00), "explore");
            Check(ne.Contains("다시 해 볼 만함") && ne.Contains("캐는 도구 레벨 1→2"), $"explore after a better pick: '{ne}'");
            Run(r, "gather:Wood", "goal done", "completed", "", G(1, 1, 0, "Slime"), G(1, 1, 0, "Slime"), 20 * 3600);
            rep = r.Report(G(1, 1, 0, "Slime"), "gather:Wood", cands, ore0, craft00);
            foreach (var k in new[] { "gather:CopperOre", "craft:CopperWorkbench", "explore" })
                Check(!Note(rep, k).Contains("아직 풀리지") && !Note(rep, k).Contains("다시 해 볼") && Note(rep, k).Contains("오래돼 지금은 모름"), $"20 h later, nothing measured, {k}: '{Note(rep, k)}'");
        }

        Console.WriteLine("N1 (G1) only the latest block is judged: no note says both");
        {
            var r = Rec("n1");
            Run(r, "gather:TinOre", TOOL, "blocked", "tool_weak", G(1, 1, 0, "Slime"), G(1, 1, 0, "Slime"));
            Run(r, "gather:TinOre", TOOL, "blocked", "tool_weak", G(2, 1, 0, "Slime"), G(2, 1, 0, "Slime"));   // retried with a better pick, blocked again
            Check(r.Book.ByKey["gather:TinOre"].All(x => x.cls == "tool_weak"), "N1 TinOre blocks keep explicit tool_weak cls");
            string a = Note(r.Report(G(2, 1, 0, "Slime"), "", new[] { "gather:TinOre" }), "gather:TinOre");
            Check(a.Contains("아직 풀리지 않은 막힘(도구 부족: 캐는 도구 레벨이 그대로 2)") && !a.Contains("다시 해 볼") && !a.Contains("연속") && a.Contains("마지막 완료 뒤 막힘 2번"), $"pick 1 then pick 2, blocked both: '{a}'");
            Run(r, "gather:CopperOre", NOSRC, "blocked", "no_source", G(1, 1, 0, "Slime"), With(G(1, 1, 0, "Slime"), 0));
            Check(r.Book.ByKey["gather:CopperOre"][0].cls == "no_source", "N1 CopperOre block keeps explicit no_source cls");
            r.Play += 33 * 60;
            string b = Note(r.Report(G(1, 1, 0, "Slime"), "", new[] { "gather:CopperOre" }, _ => 0), "gather:CopperOre");
            Check(b.Contains("오래돼 지금은 모름") && !b.Contains("변화가 있음"), $"33 min, nothing measured: '{b}'");
            Run(r, "gather:CopperOre", NOSRC, "blocked", "no_source", G(1, 1, 0, "Slime"), With(G(1, 1, 0, "Slime"), 0));   // tried again, blocked again
            string c = Note(r.Report(G(1, 1, 0, "Slime"), "", new[] { "gather:CopperOre" }, _ => 0), "gather:CopperOre");
            Check(c.Contains("아직 풀리지 않은 막힘(모을 곳 못 찾음") && c.Contains("연속 2번") && c.Contains("60분 뒤") && !c.Contains("다시 해 볼") && !c.Contains("오래돼"), $"blocked again: wait doubled: '{c}'");
            Run(r, "gather:TinOre", NOSRC, "blocked", "no_source", G(3, 1, 0, "Slime"), With(G(3, 1, 0, "Slime"), 0));   // another cause after the tool blocks
            Check(r.Book.ByKey["gather:TinOre"].Last().cls == "no_source", "N1 latest TinOre block keeps explicit no_source cls");
            string d = Note(r.Report(G(3, 1, 0, "Slime"), "", new[] { "gather:TinOre" }, _ => 0), "gather:TinOre");
            Check(d.Contains("아직 풀리지 않은 막힘(모을 곳 못 찾음") && !d.Contains("도구 부족") && !d.Contains("다시 해 볼"), $"older tool blocks, newer no-source block: '{d}'");
        }

        Console.WriteLine("N2 (G2) nothing changes; the goal is picked whenever it is not standing; 10 play hours");
        {
            int Picks(bool backoff, string name)
            {
                ExpResolve.Backoff = backoff;
                var r = Rec(name);
                int picks = 0;
                var now = G(1, 1, 0, "Slime");
                while (r.Play < 10 * 3600)
                {
                    var v = r.Book.ByKey.ContainsKey("gather:CopperOre") ? ExpReport.BlockState(r.Book.ByKey["gather:CopperOre"], now, r.Play, _ => 0, null) : ExpVerdict.None;
                    if (v != ExpVerdict.Standing) { picks++; Run(r, "gather:CopperOre", NOSRC, "blocked", "no_source", now, With(G(1, 1, 0, "Slime"), 0), 120); }
                    else Run(r, "gather:Wood", "goal done", "completed", "", now, now, 300);
                }
                ExpResolve.Backoff = true;
                return picks;
            }
            int off = Picks(false, "n2-off"), on = Picks(true, "n2-on");
            Check(off >= 15 && on >= 4 && on <= 6, $"the same failure picked {off} times with a fixed 30 min wait, {on} times with the growing wait (30 min, 1 h, 2 h, 4 h, 8 h)");
        }

        Console.WriteLine("N3 (G3) a craft block is undone only by that item's materials or station");
        {
            var r = Rec("n3");
            Run(r, "craft:CopperWorkbench", CRAFT, "blocked", "cannot_craft", G(1, 1, 0, "Slime"), G(1, 1, 0, "Slime"), 120, 2, 0);
            Check(r.Book.ByKey["craft:CopperWorkbench"][0].cls == "cannot_craft", "N3 craft block keeps explicit cannot_craft cls");
            Run(r, "gather:WallDirtBlock", "goal done", "completed", "", G(1, 1, 0, "Slime"), G(1, 1, 0, "Slime"), 120);   // the bag changes, the recipe does not
            var cands = new[] { "craft:CopperWorkbench" };
            string a = Note(r.Report(G(1, 1, 0, "Slime"), "", cands, null, _ => (2, 0)), "craft:CopperWorkbench");
            Check(a.Contains("아직 풀리지 않은 막힘(만들 방법 없음: 모자란 재료 2개·제작대 모름 그대로"), $"dirt gathered, recipe the same: '{a}'");
            string b = Note(r.Report(G(1, 1, 0, "Slime"), "", cands, null, _ => (1, 0)), "craft:CopperWorkbench");
            Check(b.Contains("다시 해 볼 만함") && b.Contains("모자란 재료 2→1개"), $"one material unit less missing: '{b}'");
            string c = Note(r.Report(G(1, 1, 0, "Slime"), "", cands, null, _ => (2, 2)), "craft:CopperWorkbench");
            Check(c.Contains("다시 해 볼 만함") && c.Contains("제작대가 가까이 있음"), $"its station in view: '{c}'");
        }

        // An upper LLM that follows the brief: a "풀리지 않음" goal is not chosen (another 3-minute goal instead), anything
        // else is chosen again and blocked a minute later by why(i). Tries in 10 play hours (the re-check 2's loop).
        int Loop(string name, string key, Func<int, (string why, string outcome, string cls)> end, Func<ExpCond> cond, Func<string, (int, int)> craft = null, Action between = null, int cmiss = -1, int cst = -1)
        {
            var r = Rec(name);
            int tries = 0;
            void Try() { var c = cond(); var e = end(tries); Run(r, key, e.why, e.outcome, e.cls, c, c, 60, cmiss, cst); tries++; }
            Try();
            while (r.Play < 10 * 3600)
            {
                if (ExpReport.BlockState(r.Book.ByKey[key], cond(), r.Play, _ => 0, craft) != ExpVerdict.Standing) Try();
                else { between?.Invoke(); Run(r, "follow", "goal done", "completed", "", cond(), cond(), 180); }
            }
            string n = Note(r.Report(cond(), "", new[] { key }, _ => 0, craft), key);
            Console.WriteLine($"    {name}: {tries} tries; last note: {n}");
            return tries;
        }
        ExpCond OreC(int seen = 100) => With(G(1, 1, 0, "Slime", seen: seen), 0);
        Console.WriteLine("A1-A5 (re-check 2) causes alternating or only new cells, nothing measured changes, 10 play hours");
        {
            int a1 = Loop("a1", "gather:TinOre", i => i % 2 == 0 ? (NOSRC, "blocked", "no_source") : (TOOL, "blocked", "tool_weak"), () => OreC());
            int a2 = Loop("a2", "explore", i => i % 2 == 0 ? ("nothing left to explore", "exhausted", "") : (WAIT, "blocked", "only_wait"), () => G(1, 1, 0, "Slime"));
            int a2x = Loop("a2-exh", "explore", _ => ("nothing left to explore", "exhausted", ""), () => G(1, 1, 0, "Slime"));
            int a2w = Loop("a2-wait", "explore", _ => (WAIT, "blocked", "only_wait"), () => G(1, 1, 0, "Slime"));
            int a3 = Loop("a3", "gather:CopperOre", i => i % 2 == 0 ? (NOSRC, "blocked", "no_source") : (WAIT, "blocked", "only_wait"), () => OreC());
            int seen = 100;
            int a4 = Loop("a4", "gather:CopperOre", _ => (NOSRC, "blocked", "no_source"), () => OreC(seen), null, () => seen += 5);
            int a5 = Loop("a5", "craft:CopperWorkbench", i => i % 2 == 0 ? (CRAFT, "blocked", "cannot_craft") : (WAIT, "blocked", "only_wait"), () => G(1, 1, 0, "Slime"), _ => (2, 0), null, 2, 0);
            Check(a1 <= 2, $"A1 no_source <-> tool_weak: {a1} tries");
            Check(a2 <= 8 && a2x <= 6 && a2w <= 8, $"A2 explore nothing left <-> only wait: {a2} tries (only nothing left {a2x}, only only-wait {a2w}); was 27");
            Check(a3 <= 8, $"A3 gather no_source <-> only_wait: {a3} tries; was 27");
            Check(a4 <= 6, $"A4 ore, other goals see 5 new cells each time, the ore never remembered: {a4} tries; was 150");
            Check(a5 <= 8, $"A5 craft cannot_craft <-> only_wait: {a5} tries; was 27");
        }

        Console.WriteLine("T4 (R2) the running goal and its downs are in the report");
        {
            var r = Rec("t4"); var g = new object();
            r.GoalStart(g, null, "gather:TinOre", "gather", "TinOre", 3, "llm:claude#1", G(1, 1, 0, "Slime"));
            r.Play += 60; r.Down(new[] { "Caveling" }, "x", G(1, 1, 0, "Slime")); r.Play += 60; r.Down(new[] { "Caveling" }, "x", G(1, 1, 0, "Slime"));
            string rep = r.Report(G(1, 1, 0, "Slime"), "gather:TinOre", new[] { "gather:TinOre" });
            Check(rep.Contains("\"running\":\"gather:TinOre×3(LLM) 2분째, 그동안 쓰러짐 2(Caveling)\""), $"running: {rep.Substring(rep.IndexOf("\"running\""), 70)}");
        }

        Console.WriteLine("T5 (F3) exp_state.json cut off after 50 h");
        {
            string d = Path.Combine(_root, "t5");
            var r = NewRec(d);
            r.Items.Add("CopperOre"); r.Event("item_first", null, new[] { "item:CopperOre" }, "game", "{\"item\":\"CopperOre\",\"count\":1}");
            r.Areas.Add("Larva"); r.Event("area_enter", null, new[] { "area:Larva" }, "game", "{\"area\":\"Larva\",\"first\":true}");
            for (int i = 0; i < 50; i++) Run(r, "gather:TinOre", i == 49 ? TOOL : "goal done", i == 49 ? "blocked" : "completed", i == 49 ? "tool_weak" : "", G(1, 1, 0, "Slime"), G(1, 1, 0, "Slime"), 3600);
            double play = r.Play; long next = r.NextId;
            File.WriteAllText(r.StatePath, "{\"v\":1,\"next\":20");
            File.Delete(r.StateBak);
            var r2 = NewRec(d);
            Check(Math.Abs(r2.Play - play) < 1 && r2.NextId > next, $"play {r2.Play / 3600:F1} h (was {play / 3600:F1}), next id {r2.NextId} (was {next})");
            Check(r2.Items.Contains("CopperOre") && r2.Areas.Contains("Larva"), "seen items/areas rebuilt from the events");
            string rep = r2.Report(G(1, 1, 0, "Slime"), "", new[] { "gather:TinOre" });
            Check(rep.Contains("\"recent\":[\"방금 gather:TinOre×3(LLM) → 막힘") && rep.Contains("\"60분 전 gather:TinOre") && rep.Contains("\"2시간 전 gather:TinOre"), "recent lines keep their times: " + rep.Substring(rep.IndexOf("\"recent\""), 160));
            Check(IdsOk(d), "event ids unique");
            // the open run lost with the state
            var g = new object(); r2.GoalStart(g, null, "gather:Wood", "gather", "Wood", 2, "llm:claude#5", G(1, 1, 0, "Slime")); r2.Play += 30;
            File.WriteAllText(r2.StatePath, "{broken"); File.Delete(r2.StateBak);
            var r3 = NewRec(d);
            Check(r3.Book.Rows.Last().key == "gather:Wood" && r3.Book.Rows.Last().outcome == "unknown", "an open run lost with the state is closed as unknown from the events");
            // .bak used when the main file is damaged
            File.WriteAllText(r3.StatePath, "{broken");
            var r4 = NewRec(d);
            Check(r4.LoadNote.Contains(".bak") && IdsOk(d), $"damaged state, .bak used: '{r4.LoadNote}'");
        }

        Console.WriteLine("T6 (F3) exp_state.json locked at load");
        {
            string d = Path.Combine(_root, "t6");
            var r = NewRec(d); for (int i = 0; i < 3; i++) Run(r, "gather:Wood", "goal done", "completed", "", G(1, 1, 0, "Slime"), G(1, 1, 0, "Slime"));
            double playBefore = r.Play;
            var r2 = new ExpRecorder(d, "w1", "claude") { Clock = () => _clock };
            bool threw = false;
            using (var lockf = new FileStream(r.StatePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            { try { r2.Load(); } catch (Exception) { threw = true; } }
            Check(threw && !r2.Loaded, "load throws and the recorder is not loaded (AIExperience turns the memory off for this join)");
            bool wrote = true; try { r2.Event("fight", null, null, "game", "{}"); } catch (InvalidOperationException) { wrote = false; }
            Check(!wrote, "a not-loaded recorder refuses to write");
            var r3 = NewRec(d);
            Run(r3, "gather:Wood", "goal done", "completed", "", G(1, 1, 0, "Slime"), G(1, 1, 0, "Slime"));
            Check(IdsOk(d) && r3.Play >= playBefore && r3.Book.Rows.Count == 4, $"next join: ids unique, play {r3.Play:F0} s (was {playBefore:F0}), runs {r3.Book.Rows.Count}");
            Check(File.Exists(r3.StateBak) && !File.Exists(r3.StatePath + ".tmp"), "state swapped in from a temporary file, previous kept as .bak");
        }

        Console.WriteLine("T7 report length with real key names, 6 recent lines with downs");
        {
            var r = Rec("t7"); var keys = new[] { "craft:CopperMiningPick", "craft:WoodenWorkBench", "gather:WallDirtBlock", "craft:CopperWorkbench", "gather:CopperOre", "gather:TinOre", "craft:Furnace", "craft:TinMiningPick" };
            foreach (var k in keys) for (int j = 0; j < 3; j++)
                {
                    var g = new object(); r.GoalStart(g, null, k, "x", "y", 10, "llm:claude#1", G(1, 1, 0, "Larva"));
                    r.Play += 400; r.Down(new[] { "CavelingShaman" }, "x", null); r.Down(new[] { "MushroomBrute" }, "x", null); r.Down(new[] { "BigLarva" }, "x", null);
                    r.GoalEnd(g, j == 0 ? TOOL : j == 1 ? NOSRC : "goal done", j == 2 ? "completed" : "blocked", j == 0 ? "tool_weak" : j == 1 ? "no_source" : "", 3, G(1, 1, 0, "Larva"), "Larva");
                }
            var og = new object(); r.GoalStart(og, null, "gather:TinOre", "gather", "TinOre", 5, "llm:claude#2", G(1, 1, 0, "Larva")); r.Play += 100; r.Down(new[] { "Caveling" }, "x", null);
            string rep = r.Report(G(2, 2, 2, "Slime", 150), "craft:TinMiningPick", keys.Concat(new[] { "explore", "follow" }).ToList());
            Check(rep.Length > 2200 && rep.Split(new[] { "\"key\":" }, StringSplitOptions.None).Length - 1 == keys.Length, $"full report {rep.Length} chars retains all {keys.Length} goal keys");
        }

        Console.WriteLine("R3 the same goal set again keeps one run; R8 a craft block mentioning a tool stays cannot_craft; R6 a damaged goals.jsonl");
        {
            string d = Path.Combine(_root, "r3");
            var r = NewRec(d);
            var a = new object(); r.GoalStart(a, null, "gather:TinOre", "gather", "TinOre", 3, "llm:claude#1", G(1, 1, 0, "Slime"), 4);
            r.Play += 60; r.Down(new[] { "Caveling" }, "x", G(1, 1, 0, "Slime"));
            var b = new object(); r.GoalStart(b, a, "gather:TinOre", "gather", "TinOre", 3, "llm:claude#2", G(1, 1, 0, "Slime"), 6);
            r.Play += 60; r.GoalEnd(b, "goal done", "completed", "", 3, G(1, 1, 0, "Slime"));
            var row = r.Book.Rows.Single();
            Check(row.resets == 1 && row.downs == 1 && row.start == 4 && row.outcome == "completed", $"one run (resets {row.resets}, downs {row.downs}, start {row.start})");
            var h1 = new object(); r.GoalStart(h1, null, "gather:Wood", "gather", "Wood", 3, "llm:claude#3", G(1, 1, 0, "Slime"), 0);
            var h2 = new object(); r.GoalStart(h2, h1, "gather:Wood", "gather", "Wood", 20, "host", G(1, 1, 0, "Slime"), 0);
            r.Play += 30; r.GoalEnd(h2, "goal done", "completed", "", 20, G(1, 1, 0, "Slime"));
            Check(r.Book.Rows.Last().source == "host" && r.Book.Rows.Last().count == 20, "the host set the same goal again: shown as the host's goal (Q2)");
            Run(r, "craft:TinMiningPick", CRAFT_TOOL, "blocked", "cannot_craft", G(1, 1, 0, "Slime"), G(1, 1, 0, "Slime"));
            Check(r.Book.Rows.Last().cls == "cannot_craft", $"craft block class {r.Book.Rows.Last().cls}");
            var storeEnd = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Why = StepWhy.NoChestRoom }).ToGoalEnd();
            var cS = AIStepResult.ClsOf(StepWhy.NoChestRoom);
            var cH = AIStepResult.ClsOfDo("home");
            Check(storeEnd.Outcome == "blocked" && storeEnd.Cls == "no_place" && cS == "no_place" && cH == "no_place", $"store/home stalls: own class ({cS}, {cH}), not tool_weak");
            File.AppendAllText(r.GoalsPath, "{\"run\":\"cut");   // a line cut off
            Run(r, "gather:Wood", "goal done", "completed", "", G(1, 1, 0, "Slime"), G(1, 1, 0, "Slime"));   // appended after the cut line (unreadable)
            var r2 = NewRec(d);
            Check(r2.Book.Rows.Count == 4 && r2.LoadNote.Contains("rebuilt"), $"bad line: rebuilt, runs {r2.Book.Rows.Count} ('{r2.LoadNote}')");
        }

        Console.WriteLine("U1/N4/N5 ExpCond seenUnit (su:1) reload and ExpResolve unit-aware thresholds");
        {
            string du = Path.Combine(_root, "unit");
            var ru = NewRec(du);
            ExpCond TileC(int seen, int ore = -1) { var c = G(1, 1, 0, "Slime", seen: seen); c.seenUnit = 1; c.ore = ore; return c; }
            ExpCond LegC(int seen, int ore = -1) { var c = G(1, 1, 0, "Slime", seen: seen); c.seenUnit = 0; c.ore = ore; return c; }

            // Record legacy (su omitted) and tile (su:1) runs, then reload from disk to test ExpCond.ToJson + ExpCond.From
            Run(ru, "gather:Wood", NOSRC, "blocked", "no_source", TileC(1000), TileC(1000));
            Run(ru, "store:Wood", "넣을 방법이 없음 — 기지 코어(0,0) 3칸, 기지 상자 0개, 만들 수 있는 상자 없음", "blocked", "no_place", TileC(1000), TileC(1000));
            Run(ru, "explore", WAIT, "blocked", "only_wait", TileC(1000), TileC(1000));
            Run(ru, "explore:deep", "nothing left to explore", "exhausted", "", TileC(1000), TileC(1000));
            Run(ru, "gather:CopperOre", NOSRC, "blocked", "no_source", TileC(1000, 0), TileC(1000, 0));
            Run(ru, "gather:Fiber", NOSRC, "blocked", "no_source", LegC(500), LegC(500));
            Run(ru, "gather:Sand", WAIT, "blocked", "only_wait", LegC(500), LegC(500));

            var reloaded = NewRec(du);
            Check(reloaded.Book.ByKey["gather:Wood"][0].EndCond.seenUnit == 1 && reloaded.Book.ByKey["gather:Fiber"][0].EndCond.seenUnit == 0,
                "ExpCond.From reloads su:1 as seenUnit=1 and legacy omitted su as seenUnit=0");
            Check(reloaded.Book.ByKey["gather:Wood"][0].cls == "no_source"
                && reloaded.Book.ByKey["store:Wood"][0].cls == "no_place"
                && reloaded.Book.ByKey["explore"][0].cls == "only_wait"
                && reloaded.Book.ByKey["explore:deep"][0].outcome == "exhausted" && reloaded.Book.ByKey["explore:deep"][0].cls == ""
                && reloaded.Book.ByKey["gather:CopperOre"][0].cls == "no_source"
                && reloaded.Book.ByKey["gather:Fiber"][0].cls == "no_source"
                && reloaded.Book.ByKey["gather:Sand"][0].cls == "only_wait",
                "unit-aware ExpResolve fixtures keep explicit cls values before 64/16 threshold verdicts");

            // New-new non-ore (no_source, no_place, exhausted): +63 stays Standing, +64 becomes Changed
            string w63 = Note(reloaded.Report(TileC(1063), "", new[] { "gather:Wood" }), "gather:Wood");
            string w64 = Note(reloaded.Report(TileC(1064), "", new[] { "gather:Wood" }), "gather:Wood");
            Check(w63.Contains("아직 풀리지 않은 막힘") && !w63.Contains("다시 해 볼"), $"tile no_source +63 stays Standing: '{w63}'");
            Check(w64.Contains("다시 해 볼 만함") && w64.Contains("그 뒤 새 땅 64칸을 봄"), $"tile no_source +64 becomes Changed: '{w64}'");
            string np63 = Note(reloaded.Report(TileC(1063), "", new[] { "store:Wood" }), "store:Wood");
            string np64 = Note(reloaded.Report(TileC(1064), "", new[] { "store:Wood" }), "store:Wood");
            Check(np63.Contains("아직 풀리지 않은 막힘") && !np63.Contains("다시 해 볼"), $"tile no_place +63 stays Standing: '{np63}'");
            Check(np64.Contains("다시 해 볼 만함") && np64.Contains("그 뒤 새 땅 64칸을 봄"), $"tile no_place +64 becomes Changed: '{np64}'");
            string ex63 = Note(reloaded.Report(TileC(1063), "", new[] { "explore:deep" }), "explore:deep");
            string ex64 = Note(reloaded.Report(TileC(1064), "", new[] { "explore:deep" }), "explore:deep");
            Check(ex63.Contains("아직 풀리지 않은 막힘") && !ex63.Contains("다시 해 볼"), $"tile exhausted +63 stays Standing: '{ex63}'");
            Check(ex64.Contains("다시 해 볼 만함") && ex64.Contains("그 뒤 새 땅 64칸을 봄"), $"tile exhausted +64 becomes Changed: '{ex64}'");

            // New-new standalone only_wait: +15 stays Standing, +16 becomes Changed
            string e15 = Note(reloaded.Report(TileC(1015), "", new[] { "explore" }), "explore");
            string e16 = Note(reloaded.Report(TileC(1016), "", new[] { "explore" }), "explore");
            Check(e15.Contains("아직 풀리지 않은 막힘") && !e15.Contains("다시 해 볼"), $"tile only_wait +15 stays Standing: '{e15}'");
            Check(e16.Contains("다시 해 볼 만함") && e16.Contains("그 뒤 새 땅 16칸을 봄"), $"tile only_wait +16 becomes Changed: '{e16}'");

            // Legacy-legacy: +3/+4 and only_wait +0/+1
            string f3 = Note(reloaded.Report(LegC(503), "", new[] { "gather:Fiber" }), "gather:Fiber");
            string f4 = Note(reloaded.Report(LegC(504), "", new[] { "gather:Fiber" }), "gather:Fiber");
            string s0 = Note(reloaded.Report(LegC(500), "", new[] { "gather:Sand" }), "gather:Sand");
            string s1 = Note(reloaded.Report(LegC(501), "", new[] { "gather:Sand" }), "gather:Sand");
            Check(f3.Contains("아직 풀리지 않은 막힘") && f4.Contains("다시 해 볼 만함") && f4.Contains("새 땅 4칸"), $"legacy non-ore +3/+4: '{f3}' / '{f4}'");
            Check(s0.Contains("아직 풀리지 않은 막힘") && s1.Contains("다시 해 볼 만함") && s1.Contains("새 땅 1칸"), $"legacy only_wait +0/+1: '{s0}' / '{s1}'");

            // Legacy-new mixed: 500 (su:0) vs 30000 (su:1) must NOT trigger false Changed; becomes Stale only after wait
            string mixNow = Note(reloaded.Report(TileC(30000), "", new[] { "gather:Fiber" }), "gather:Fiber");
            Check(mixNow.Contains("아직 풀리지 않은 막힘") && !mixNow.Contains("다시 해 볼"), $"legacy->tile mixed (500->30000) does not falsely unblock: '{mixNow}'");
            reloaded.Play += 31 * 60;
            string mixStale = Note(reloaded.Report(TileC(30000), "", new[] { "gather:Fiber" }), "gather:Fiber");
            Check(mixStale.Contains("오래돼 지금은 모름") && !mixStale.Contains("새 땅"), $"legacy->tile mixed becomes Stale by time alone: '{mixStale}'");

            // Ore invariant: +200 new tiles with ore unchanged stays Standing before wait, and Stale after wait preserves "새 땅 200칸..."
            string oreStale = Note(reloaded.Report(TileC(1200, 0), "", new[] { "gather:CopperOre" }, _ => 0), "gather:CopperOre");
            Check(oreStale.Contains("오래돼 지금은 모름") && oreStale.Contains("새 땅 200칸을 봤지만 CopperOre은(는) 더 기억하지 못함"),
                $"ore +200 tiles without new ore preserves '새 땅' reason on Stale: '{oreStale}'");
        }

        Console.WriteLine("S5 100-hour synthetic play (real gather set)");
        Sim(Path.Combine(_root, "s5"));

        Console.WriteLine(_fail == 0 ? "ALL CHECKS OK" : $"{_fail} CHECK(S) FAILED");
        if (own && _fail == 0) { try { Directory.Delete(_root, true); } catch (Exception e) { Console.WriteLine($"work dir not removed: {e.Message}"); } }
        else if (own) Console.WriteLine($"work dir kept: {_root}");
        return _fail == 0 ? 0 : 1;
    }

    static void Sim(string d)
    {
        var rnd = new Random(42);
        // the upper LLM can gather only these (AIPlanner can_do.gather and its answer check); other ores only as host goals
        string[] llmGather = { "WallDirtBlock", "CopperOre", "TinOre", "Wood" };
        var need = new Dictionary<string, int> { ["WallDirtBlock"] = 0, ["Wood"] = 0, ["CopperOre"] = 1, ["TinOre"] = 2, ["IronOre"] = 3, ["ScarletOre"] = 4, ["OctarineOre"] = 5, ["GalaxiteOre"] = 6, ["AncientOre"] = 3, ["SolariteOre"] = 7 };
        string[] hostOres = { "IronOre", "ScarletOre", "OctarineOre", "GalaxiteOre" };
        string[] areas = { "Slime", "Larva", "Stone", "Nature", "Sea", "Desert" };
        string[] enemies = { "Slime", "Caveling", "Larva", "MushroomBrute", "BigLarva", "CavelingShaman", "Mold", "Crab", "Scarab" };
        var crafts = Enumerable.Range(0, 40).Select(i => $"Item{i:00}").ToList();
        double[] tierAt = { 0, 8, 20, 35, 55, 75 };   // hours
        var ores = need.Keys.ToDictionary(k => k, k => 0);
        int seen = 50, stations = 1;
        Func<string, int> oreNow = n => ores.TryGetValue(n, out int v) ? v : 0;
        var craftSt = crafts.ToDictionary(c => c, c => (1 + int.Parse(c.Substring(4)) % 3, 0));   // (missing units, station)
        Func<string, (int, int)> craftNow = n => craftSt.TryGetValue(n, out var v) ? v : (-1, -1);
        var r = new ExpRecorder(d, "w1", "claude") { Clock = () => _clock };
        var loadMs = new List<double>(); var repMs = new List<double>(); var repChars = new List<int>();
        var sw = Stopwatch.StartNew(); r.Load(); loadMs.Add(sw.Elapsed.TotalMilliseconds);
        double nextRestart = 3 * 3600;
        int Tier(double play) => tierAt.Count(h => play / 3600 >= h);
        string AreaAt(double play) => areas[Math.Min(areas.Length - 1, (int)(play / 3600 / 17))];
        ExpCond Now(double play, bool atCore = false) { int t = Tier(play); return new ExpCond { toolLv = t, weaponLv = t, armorLv = t, hpMax = 100 + 10 * t, area = atCore ? "Slime" : AreaAt(play), cell = "0,0", tool = "Pick" + t, weapon = "Sword" + t, seen = seen, stations = stations }; }
        string lastKey = "";
        object replacing = null;
        int forcedEarly = 0, forcedLate = 0, goals = 0, staleWeak = 0, staleChecks = 0, mixedNotes = 0;
        while (r.Play < 100 * 3600)
        {
            if (r.Play >= nextRestart)
            {
                if (rnd.NextDouble() >= 0.5 && r.Open != null) r.End("unknown", "", "test", -1, Now(r.Play));
                sw.Restart(); r = new ExpRecorder(d, "w1", "claude") { Clock = () => _clock }; r.Load(Now(r.Play)); loadMs.Add(sw.Elapsed.TotalMilliseconds);
                nextRestart += 3 * 3600; replacing = null;
            }
            int tier = Tier(r.Play);
            string key, kind, item = ""; int count = 0; string src = "llm:claude#" + goals;
            if (r.Play > 2 * 3600 && forcedEarly < 3) { item = "AncientOre"; kind = "gather"; count = 3; src = "host"; forcedEarly++; }
            else if (r.Play > 99.5 * 3600 && forcedLate < 2) { item = "SolariteOre"; kind = "gather"; count = 3; src = "host"; forcedLate++; }
            else
            {
                double x = rnd.NextDouble();
                if (x < 0.40) { item = llmGather[rnd.Next(llmGather.Length)]; kind = "gather"; count = 1 + rnd.Next(10); }
                else if (x < 0.45) { item = hostOres[Math.Min(hostOres.Length - 1, rnd.Next(Math.Max(1, tier - 1)))]; kind = "gather"; count = 1 + rnd.Next(10); src = "host"; }
                else if (x < 0.7) { item = crafts[rnd.Next(Math.Min(40, 8 + tier * 6))]; kind = "craft"; count = 1 + rnd.Next(3); }
                else if (x < 0.88) kind = "explore";
                else kind = "follow";
            }
            key = item != "" ? kind + ":" + item : kind;
            var cond = Now(r.Play);
            // the report before choosing; half of them are made at the core (back up after a down, hold recheck)
            var cands = llmGather.Select(o => "gather:" + o).Concat(crafts.Take(16).Select(c => "craft:" + c)).Concat(new[] { "explore", "follow", "gather:AncientOre" }).ToList();
            var repCond = Now(r.Play, rnd.NextDouble() < 0.5);
            sw.Restart(); string rep = r.Report(repCond, lastKey, cands, oreNow, craftNow); repMs.Add(sw.Elapsed.TotalMilliseconds); repChars.Add(rep.Length);
            // invariants: a block that only new finds or time can undo never stands past the longest wait (8 h), and no
            // note carries two verdicts
            if (goals % 5 == 0)
                foreach (var kv in r.Book.ByKey)
                {
                    var bl = ExpReport.BlocksSinceDone(kv.Value);
                    if (bl.Count == 0 || ExpResolve.Cls(bl[bl.Count - 1]) == "tool_weak") continue;
                    staleChecks++;
                    if (ExpResolve.Judge(bl, repCond, r.Play, oreNow, craftNow, out _, out _) == ExpVerdict.Standing && r.Play - bl[bl.Count - 1].play1 > ExpResolve.WeakRetrySec * 16 + 1) staleWeak++;
                }
            foreach (var part in rep.Split(new[] { "\"note\":\"" }, StringSplitOptions.None).Skip(1))
            {
                string nt = part.Substring(0, part.IndexOf('"'));
                int tags = (nt.Contains("아직 풀리지 않은 막힘") ? 1 : 0) + (nt.Contains("다시 해 볼 만함") ? 1 : 0) + (nt.Contains("오래돼 지금은 모름") ? 1 : 0);
                if (tags > 1) mixedNotes++;
            }
            r.Event("plan_result", null, null, "llm", "{\"result\":\"accepted\",\"why\":\"synthetic\"}");
            var g = new object();
            r.GoalStart(g, replacing, key, kind, item, count, src, cond, 0);
            goals++; replacing = null;
            double dur = 60 + rnd.NextDouble() * 420;
            int needLv = need.TryGetValue(item, out int nl) ? nl : 0;
            int fights = rnd.Next(4);
            for (int i = 0; i < fights; i++)
            {
                r.Play += dur / (fights + 1);
                var en = new List<string> { enemies[rnd.Next(enemies.Length)] };
                bool together = rnd.NextDouble() < 0.5;
                r.Event("fight", r.Open?.run, en.Select(e => "enemy:" + e), "game", $"{{\"secs\":{rnd.Next(3, 40)},\"enemies\":{{\"{en[0]}\":{1 + rnd.Next(3)}}},\"with\":{(together ? "[\"호스트(호스트)\"]" : "[]")},\"together\":{(together ? "true" : "false")},\"downs\":0,\"boss\":\"\"}}");
                if (rnd.NextDouble() < (needLv > tier ? 0.25 : 0.06)) r.Down(en, "적 근처", Now(r.Play));
            }
            if (kind == "explore" || rnd.NextDouble() < 0.3) seen += rnd.Next(0, kind == "explore" ? 12 : 3);
            if (rnd.NextDouble() < 0.15) { var o = need.Keys.ElementAt(rnd.Next(need.Count)); if (o != "AncientOre" && o != "SolariteOre") ores[o]++; }
            if (rnd.NextDouble() < 0.02) stations++;
            if (rnd.NextDouble() < 0.1) { var ci = crafts[rnd.Next(crafts.Count)]; var cs = craftSt[ci]; craftSt[ci] = (Math.Max(0, cs.Item1 - 1), cs.Item2); }
            if (rnd.NextDouble() < 0.02) { var ci = crafts[rnd.Next(crafts.Count)]; craftSt[ci] = (craftSt[ci].Item1, 1); }
            if (rnd.NextDouble() < 0.1) { r.Items.Add("New" + goals); r.Event("item_first", r.Open?.run, new[] { "item:New" + goals }, "game", $"{{\"item\":\"New{goals}\",\"count\":1}}"); }
            if (rnd.NextDouble() < 0.005) r.Event("boss_kill", r.Open?.run, new[] { "enemy:Glurch" }, "game", "{\"boss\":\"Glurch\",\"with\":[\"호스트(호스트)\"]}");
            r.Play += dur / (fights + 1);
            _clock += (long)dur;
            string why, outcome = "completed", cls = ""; ExpEndExtra extra = null; int got = count; double y = rnd.NextDouble();
            if (kind == "gather" && needLv > tier) { why = TOOL; outcome = "blocked"; cls = "tool_weak"; got = 0; }
            else if (y < 0.03) { why = "/ai stop"; outcome = "cancelled"; extra = new ExpEndExtra { by = EndBy.Host }; }
            else if (y < 0.04) { why = "3 consecutive failures: 시간 초과"; outcome = "system"; }
            else if (kind == "explore")
            {
                if (y < 0.4) { why = "nothing left to explore"; outcome = "exhausted"; }
                else if (y < 0.45) { why = WAIT; outcome = "blocked"; cls = "only_wait"; }
                else why = "replace";
            }
            else if (kind == "gather" && y < 0.14) { why = NOSRC; outcome = "blocked"; cls = "no_source"; got = rnd.Next(count); }
            else if (kind == "craft" && y < 0.24) { why = CRAFT; outcome = "blocked"; cls = "cannot_craft"; got = 0; }
            else why = "goal done";
            if (why == "replace") { lastKey = key; replacing = g; continue; }
            var end = Now(r.Play); end.ore = item.EndsWith("Ore") ? oreNow(item) : -1;   // as AIExperience: only ores are measured directly
            if (kind == "craft" && r.Open != null) { var cs = craftNow(item); r.Open.craftMissing = cs.Item1; r.Open.craftStation = cs.Item2; }
            r.GoalEnd(g, why, outcome, cls, kind == "explore" || kind == "follow" ? -1 : got, end, AreaAt(r.Play), extra);
            lastKey = key;
        }
        var endCond = Now(r.Play, true);
        var cands2 = llmGather.Select(o => "gather:" + o).Concat(new[] { "gather:AncientOre", "gather:SolariteOre", "explore", "follow" }).ToList();
        sw.Restart(); var r9 = new ExpRecorder(d, "w1", "claude") { Clock = () => _clock }; r9.Load(endCond); double lastLoad = sw.Elapsed.TotalMilliseconds;
        string final = r9.Report(endCond, "gather:SolariteOre", cands2, oreNow, craftNow);
        File.WriteAllText(Path.Combine(d, "final_report_part.json"), final);
        repMs.Sort(); repChars.Sort();
        long evBytes = Directory.GetFiles(d, "events*.jsonl").Sum(f => new FileInfo(f).Length);
        int evCount = Directory.GetFiles(d, "events*.jsonl").Sum(f => File.ReadLines(f).Count());
        Console.WriteLine($"  play {r9.Play / 3600:F1} h, goal runs {r9.Book.Rows.Count}, events {evCount} in {Directory.GetFiles(d, "events*.jsonl").Length} file(s) ({evBytes / 1024 / 1024.0:F1} MB), goals.jsonl {new FileInfo(r9.GoalsPath).Length / 1024} KB, exp_state.json {new FileInfo(r9.StatePath).Length} B");
        Console.WriteLine($"  load at restart: first {loadMs[0]:F1} ms, max {loadMs.Max():F1} ms, at 100 h {lastLoad:F1} ms ({loadMs.Count} restarts)");
        Console.WriteLine($"  report part: chars median {repChars[repChars.Count / 2]}, p95 {repChars[(int)(repChars.Count * 0.95)]}, max {repChars[repChars.Count - 1]}; build ms median {repMs[repMs.Count / 2]:F2}, p95 {repMs[(int)(repMs.Count * 0.95)]:F2}, max {repMs[repMs.Count - 1]:F2}");
        Console.WriteLine($"  outcomes: {string.Join(", ", r9.Book.Rows.GroupBy(x => x.outcome + (x.cls != "" ? "/" + x.cls : "")).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}"))}");
        Console.WriteLine($"  final report part ({final.Length} chars):\n    {final}");
        string na = Note(final, "gather:AncientOre"), ns = Note(final, "gather:SolariteOre");
        Check(na.Contains("다시 해 볼 만함") && na.Contains("캐는 도구 레벨 1→6") && !na.Contains("아직 풀리지"), $"AncientOre blocked at hours 2-3 with a weak pick: retry now: '{na}'");
        Check(ns.Contains("아직 풀리지 않은 막힘(도구 부족: 캐는 도구 레벨이 그대로 6; 바뀐 것 없이 연속 2번)"), $"SolariteOre blocked twice now (report made at the core): '{ns}'");
        Check(staleWeak == 0, $"no block other than tool_weak stood past the longest wait ({staleChecks} checks over the play)");
        Check(mixedNotes == 0, $"no note carries two verdicts (every report of the play, {repChars.Count} reports)");
        Check(repChars[repChars.Count - 1] > 2200, "long history report is no longer truncated at 2200 characters");
        Check(r9.Book.Rows.Count == r9.Book.Rows.Select(x => x.run).Distinct().Count(), "no run twice after all restarts");
        Check(IdsOk(d), "event ids unique and increasing");
    }
}
