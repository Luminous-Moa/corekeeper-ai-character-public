// GMV: 채집 이어 캐기 2026-11-15 (work/2026-11/2026-11-15-채집이어캐기/design.md, impl.md; Core/AIGatherMore.cs,
// Core/AIGatherMore.Script.cs and their wiring AIBrain.GatherMore.cs).
//   GM1  armed: the kind, max_count / a request ceiling, a hand-rule end; step.more's word
//        (사용자 결정 3: a host's /ai goal is armed too — OffWhy has no host input)
//   GM2  the stop table, each threshold on both sides (bag 2/1 and no room, heal 0 with 49/51 %, heal 1 at 20 %, hunger
//        25/24 with food 0/1, a down, 30 s, a fight, a one-hit enemy, a retreat, the script's verdict, upper, max_s)
//   GM3  끊지 않음: a fight, a retreat or eating that runs holds the end
//   GM4  the upper LLM: step.count at or under the progress ends at once (upper), over it the step is ready again; step.stop
//   GM5  the words, the log lines, step JSON (over · more) and recent_ended (over · more_stop)
//   GMS  the gather script's keep-going look (GatherFacts.More): no exploration (R6c~f), no preparation (R6p), no lighting
//        (R6x); a remembered target within 40 tiles of way only; an extra item's target; the left-out rows (hits 8, the
//        pick, a base, another member); none / hits at once, a while-left-out target waited for 10 s; the bag; no request
//        upward. Without More the same rows are the old picks
//   GMT  TargetOut (사용자 결정 1: more than 8 hits with its tool), the other members' marks (4.3), the gain clock
//   RF12 RootPull.Goal gives no count while armed (the root group never holds then); RF9 · RF11 stay in RF
//   GMW  the gather and goal hooks. GMB checks the current prompt and its chunk starts.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

public static class GatherMoreTests
{
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static readonly GatherScriptParams P = GatherScriptParams.Default;

    public static void Run()
    {
        Arm(); Stops(); Hold(); Upper(); Words(); Script(); Targets(); RootGoal(); Wiring(); Brief();
    }

    // ---------------------------------------------------------------- GM1
    static void Arm()
    {
        var cases = new (bool gather, bool measured, int max, int limits, string endWhy, string want)[]
        {
            (true, true, -1, 0, "", null),
            (true, true, 10, 0, "", "max_count"),
            (true, true, -1, 1, "", "max_count"),
            (true, true, -1, 0, "기억한 목표 대상 0곳", "hand_end"),
            (false, true, -1, 0, "", "kind"),
            (true, false, -1, 0, "", "kind"),
            (true, true, 10, 1, "x", "max_count"),
        };
        var bad = cases.Where(c => AIGatherMore.OffWhy(c.gather, c.measured, c.max, c.limits, c.endWhy) != c.want).Select(c => c.want ?? "armed").ToList();
        Program.Check(bad.Count == 0, $"GM1. armed only for a measured gather step without a ceiling or a hand-rule end ({cases.Length} cases){(bad.Count == 0 ? "" : ": wrong " + string.Join(", ", bad))}");
        var off = typeof(AIGatherMore).GetMethod("OffWhy").GetParameters().Select(p => p.Name).ToList();
        Program.Check(!off.Any(n => n.Contains("host") || n.Contains("source")),
            "GM1 사용자 결정 3. a host's /ai goal gather is armed like the upper LLM's (OffWhy has no source input): " + string.Join(",", off));
        Program.Check(AIGatherMore.Word(null, true) == "on" && AIGatherMore.Word(null, false) == "ready" && AIGatherMore.Word("hand_end", false) == "off:hand_end" && AIGatherMore.Word("max_count", true) == "off:max_count"
            && AIGatherMore.OffWhy(true, true, -1, 0, "", true) == "wall_block" && AIGatherMore.Word("wall_block", false) == "off:wall_block"
            && AIGatherMore.OffWhy(true, true, 10, 0, "", true) == "max_count" && AIGatherMore.OffWhy(true, true, -1, 0, "x", true) == "hand_end",
            "GM1. step.more: on (past the count, going on) / ready (armed, not reached) / off:<why> (including wall_block)");
    }

    // ---------------------------------------------------------------- GM2
    static AIGatherMore.Facts Ok() => new AIGatherMore.Facts { BagEmpty = 5, HealFood = 2, Hp = 100, MaxHp = 100, Hunger = 80, HungerFood = 1, SinceGain = 1f };
    static AIGatherMore.Facts With(Action<AIGatherMore.Facts> set) { var f = Ok(); set(f); return f; }
    static void Stops()
    {
        var cases = new (AIGatherMore.Facts f, string want, string what)[]
        {
            (Ok(), null, "all fine: goes on"),
            (With(f => f.BagEmpty = 2), null, "bag: 2 empty slots — goes on"),
            (With(f => f.BagEmpty = 1), "bag", "bag: 1 empty slot (BagKeep 1) — stops"),
            (With(f => f.BagEmpty = 0), "bag", "bag: none"),
            (With(f => f.BagEmpty = -1), null, "bag: not read — goes on"),
            (With(f => f.RoomNone = true), "bag", "no room for the step's item and every extra item"),
            (With(f => { f.HealFood = 0; f.Hp = 49; }), "heal", "no healing food, 49 % (사용자 결정 2: under 50 % stops)"),
            (With(f => { f.HealFood = 0; f.Hp = 50; }), null, "no healing food, 50 % — goes on"),
            (With(f => { f.HealFood = 0; f.Hp = 51; }), null, "no healing food, 51 % — goes on"),
            (With(f => { f.HealFood = 1; f.Hp = 20; }), null, "a healing food, 20 % — goes on (R3 eats it)"),
            (With(f => { f.HealFood = -1; f.Hp = 20; }), null, "healing food not read — not this line"),
            (With(f => { f.Hunger = 24; f.HungerFood = 0; }), "hunger", "hunger 24, no food"),
            (With(f => { f.Hunger = 25; f.HungerFood = 0; }), null, "hunger 25, no food — goes on"),
            (With(f => { f.Hunger = 10; f.HungerFood = 1; }), null, "hunger 10 with a food — goes on (R4 eats)"),
            (With(f => f.Down = true), "down", "a down"),
            (With(f => f.SinceGain = 29.9f), null, "29.9 s without a gain — goes on"),
            (With(f => f.SinceGain = 30f), "slow", "30 s without a gain (HEAD 결정 11)"),
            (With(f => f.Fight = true), "fight", "a fight of fight_end's kind"),
            (With(f => f.OneHit = true), "onehit", "a one-hit enemy near"),
            (With(f => f.Retreated = true), "retreat", "the script retreated"),
            (With(f => f.Done = "none"), "none", "the script's verdict: no target"),
            (With(f => f.Done = "hits"), "hits", "the script's verdict: what is left is too hard"),
            (With(f => f.Upper = true), "upper", "the upper LLM gave a count at or under the progress"),
            (With(f => f.UpperDown = true), "offline", "the bridge / upper LLM is offline"),
            (With(f => { f.Over = 19; f.OverCap = 20; }), null, "over 19 under OverCap 20 — goes on"),
            (With(f => { f.Over = 20; f.OverCap = 20; }), "over_cap", "over 20 reached OverCap 20 — stops"),
            (With(f => f.MaxS = true), "maxs", "a K3 step's max_s (HEAD 결정 4: the 240 s stay)"),
            (With(f => { f.Down = true; f.BagEmpty = 0; }), "down", "a down before the bag"),
        };
        var bad = cases.Where(c => AIGatherMore.StopWhy(c.f) != c.want).Select(c => c.what + " → " + (AIGatherMore.StopWhy(c.f) ?? "goes on")).ToList();
        Program.Check(bad.Count == 0, $"GM2. the stop table ({cases.Length} cases, each threshold on both sides){(bad.Count == 0 ? "" : ": wrong — " + string.Join("; ", bad))}");
        Program.Check(AIGatherMore.OverCapFor(5) == 20 && AIGatherMore.OverCapFor(20) == 20 && AIGatherMore.OverCapFor(50) == 50 && AIGatherMore.OverCapFor(100) == 100 && AIGatherMore.OverCapFor(500) == 100,
            "GM2. OverCapFor clamps count to [20, 100]: 5→20, 20→20, 50→50, 100→100, 500→100");
        Program.Check(AIGatherMore.BagKeep == 1 && AIGatherMore.HpLow == 0.5f && AIGatherMore.HungerLow == 25 && AIGatherMore.MaxHits == 8 && AIGatherMore.SlowSeconds == 30f && AIGatherMore.NearCost == 40f && AIGatherMore.NoTargetWait == 10f
            && AIGatherMore.HungerLow == new StepScriptParams().HungerEatStart && AIGatherMore.HpLow == new StepScriptParams().FleeHpEnd && AIGatherMore.NearCost == P.Q1NearCost && AIGatherMore.SlowSeconds == new MoveScriptParams().StallSeconds,
            "GM2. the thresholds: 빈 칸 1, 체력 50 %, 배고픔 25, 타격 8 (사용자 결정 1), 30 s, 40 tiles, 10 s — the borrowed ones equal their sources (FleeHpEnd, HungerEatStart, Q1NearCost, StallSeconds)");
    }

    // ---------------------------------------------------------------- GM3
    static void Hold()
    {
        Program.Check(AIGatherMore.HoldEnd(true, "", false) && AIGatherMore.HoldEnd(false, StepScriptState.CatRetreat, true) && AIGatherMore.HoldEnd(false, StepScriptState.CatEat, true)
            && !AIGatherMore.HoldEnd(false, StepScriptState.CatRetreat, false) && !AIGatherMore.HoldEnd(false, GatherScriptState.CatTarget, true) && !AIGatherMore.HoldEnd(false, "", true),
            "GM3. 끊지 않음: a fight, a running retreat or eating hold the end; a target being mined does not (the old completion stopped it too)");
    }

    // ---------------------------------------------------------------- GM4
    static void Upper()
    {
        string w = Src("AIBrain.GatherMore.cs"), pl = Src("AIPlanner.cs");
        Program.Check(w.Contains("if (count <= progress) { run.Upper = true; AIGoals.CheckSoon(); }") && w.Contains("else if (run.On && run.StopCode == null) { run.On = false; run.Done = \"\";")
            && pl.IndexOf("g.count = count;\n        AIBrain.GatherMoreCount(server, player, count);", StringComparison.Ordinal) > 0,
            "GM4. step.count at or under the progress ends the step at the next check (upper), over it the step is ready again until the new count (AIPlanner.ApplyStep → GatherMoreCount)");
        Program.Check(AIGatherMore.StopWhy(new AIGatherMore.Facts { Upper = true, BagEmpty = 9 }) == "upper"
            && pl.Contains("EndByStop(server, player, now, g, _reqReport);") && w.Contains("row.MoreStop = run.StopCode ?? (off != null && off != \"kind\" ? off : end == \"completed\" ? AIGatherMore.Upper : end);"),
            "GM4. step.stop ends it as before (EndByStop → EndGoal); its recent_ended row says more_stop upper");
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        Program.Check(brief.Contains("count는 gather·craft 완료 수량 변경(현재 진행 이하이면 즉시 완료, 상한 max_count)"), "GM4. brief step line kept: '현재 진행 이하이면 즉시 완료'");
    }

    // ---------------------------------------------------------------- GM5
    static AIGoalCount.HaveResult Bag(int n) => AIGoalCount.Have(new List<AIGoalCount.BagItem> { new AIGoalCount.BagItem { Amount = n } }, null, null, false);
    static void Words()
    {
        string obs = AIGatherMore.Observation("가방 합계", 8);
        Program.Check(obs.StartsWith("가방 합계 목표 수 8에 닿았고 프로그램이 이어 캐는 중") && !Regex.IsMatch(obs.Replace("8", ""), @"\d") && obs.Contains("멈출 조건"),
            "GM5. the observation while it goes on: no number but the count (RefreshCompletion tells each change upward): " + obs);
        var f = new AIGatherMore.Facts { BagEmpty = 1 };
        string d1 = AIGatherMore.EndDetail("가방 합계", 12, 8, "bag", f), d0 = AIGatherMore.EndDetail("가방 합계", 8, 8, "heal", new AIGatherMore.Facts { HealFood = 0, Hp = 40, MaxHp = 100 });
        Program.Check(d1 == "가방 합계 (12/8). 목표 수 8에 닿은 뒤 4개 더 캠 — 멈춘 까닭: 가방 빈 칸 1(남길 칸 1). 프로그램이 이 단계를 완료함" && d0.Contains("목표 수 8에 닿음, 더 캐지 않음 — 까닭: 회복 음식이 없고 체력 40/100(절반 아래)"),
            "GM5. why_ended: " + d1 + " | " + d0);
        Program.Check(AIGatherMore.OnLine("Wood", 5, 5) == "GOAL more on: item=Wood count=5 have=5"
            && AIGatherMore.StopLine("Wood", 5, 9, "bag", "가방 빈 칸 1") == "GOAL more stop: item=Wood count=5 have=9 over=4 stop=bag why='가방 빈 칸 1'"
            && AIGatherMore.ReadyLine("Wood", 12, 9).StartsWith("GOAL more ready: item=Wood count=12 have=9")
            && AIGatherMore.MetLine("Wood", 5, 30).StartsWith("GOAL more skip: item=Wood count=5 have=30"),
            "GM5. the log lines (logshape-allow-gathermore.txt): " + AIGatherMore.StopLine("Wood", 5, 9, "bag", "가방 빈 칸 1"));
        foreach (var code in new[] { "bag", "heal", "hunger", "down", "slow", "fight", "onehit", "retreat", "none", "hits", "upper", "maxs", "over_cap", "offline" })
            if (AIGatherMore.StopWords(code, new AIGatherMore.Facts()) == code) Program.Check(false, "GM5. stop words for " + code);
        Program.Check(AIGatherMore.StopWords("over_cap", new AIGatherMore.Facts { OverCap = 20 }).Contains("20") && AIGatherMore.StopWords("offline", new AIGatherMore.Facts()).Contains("브리지"),
            "GM5. stop words for over_cap and offline");
        string old = AIGoalCount.StepJson("total", 8, Bag(12), 4, 12);
        Program.Check(AIGoalCount.StepJson("total", 8, Bag(12), 4, 12, null) == old
            && AIGoalCount.StepJson("total", 8, Bag(12), 4, 12, "on") == "{\"count_is\":\"total\",\"count\":8,\"have\":12,\"left\":0,\"close\":false,\"over\":4,\"more\":\"on\"}"
            && AIGoalCount.StepJson("more", 8, Bag(30), 3, 30, "ready") == "{\"count_is\":\"more\",\"count\":8,\"acquired\":3,\"bag\":30,\"left\":5,\"close\":false,\"more\":\"ready\"}"
            && AIGoalCount.StepJson("total", 8, Bag(12), 4, 12, "off:hand_end").EndsWith(",\"more\":\"off:hand_end\"}"),
            "GM5. step JSON: over only while on, more always for a gather step (null: no field, the old bytes): " + AIGoalCount.StepJson("total", 8, Bag(12), 4, 12, "on"));
        Func<string, string> esc = s => s;
        var rows = new List<AIGoalCount.EndedRow> { new AIGoalCount.EndedRow { Do = "gather", Item = "Wood", Count = 5, CountIs = "total", End = "completed", Got = 9, HaveThen = 9, At = 10f, Unix = 10 } };
        string plain = AIGoalCount.RecentJson(rows, 20f, 20, (d, i) => 9, esc);
        rows[0].Over = 4; rows[0].MoreStop = "bag";
        string more = AIGoalCount.RecentJson(rows, 20f, 20, (d, i) => 9, esc);
        Program.Check(!plain.Contains("over") && more == plain.Substring(0, plain.Length - 2) + ",\"over\":4,\"more_stop\":\"bag\"}]",
            "GM5. recent_ended: over and more_stop only on a row that went on past its count (others: the old bytes): " + more);
    }

    // ---------------------------------------------------------------- GMS the script's keep-going look
    static GatherRow Row(string kind, string key, bool progress, float dist, int x, int y, bool more = true)
        => new GatherRow { Kind = kind, Key = key, Progress = progress, More = more, Dist = dist, X = x, Y = y, HasPos = kind != "wait" && kind != "continue", ExKey = GatherScriptState.ExKeyOf(kind, key, "Wood", x, y) };
    static GatherRow Mine(int x, float d, bool progress = true, bool more = true) => Row("mine", $"mine:{x},0", progress, d, x, 0, more);
    static GatherRow Exit(int x) { var r = Row("explore", $"travel:area:1:{x},0", false, 3f, x, 0, false); r.ExitMark = AIExploreJudge.ExitNew; r.Path = 5; return r; }
    static GatherRow DigNew(int x) { var r = Row("dig", $"dig:{x},5", false, 6f, x, 5, false); r.DigMark = AIExploreJudge.DigNew; return r; }
    static GatherRow Prep() => new GatherRow { Kind = "craft", Key = "craft:CopperPick", ExKey = "craft:CopperPick", Progress = true, More = true };
    static GatherRow Rem(int x, int walk) { var r = Row("dig", $"dig:{x},9", true, walk, x, 9); r.Remembered = true; r.Walk = walk; return r; }
    static GatherRow Wait() => new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" };
    static GatherFacts F(float now, bool more, string running = "") => new GatherFacts { Now = now, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, More = more, RunningKey = running };
    static string Pick(List<GatherRow> rows, GatherPick p) => (p.Index < 0 ? "none" : rows[p.Index].Key) + " " + p.Rule;
    static void Script()
    {
        // 1. new ground, a preparation and a visible target: on → the target; and with no target only the end (no exploration)
        var rows = new List<GatherRow> { Exit(9), DigNew(4), Prep(), Mine(3, 3f), Wait() };
        var a = new GatherScriptState(7); var pa = a.Decide(rows, F(1f, true), P);
        var noT = new List<GatherRow> { Exit(9), DigNew(4), Prep(), Wait() };
        var b = new GatherScriptState(7); var pb = b.Decide(noT, F(1f, true), P);
        var b0 = new GatherScriptState(7); var pb0 = b0.Decide(noT, F(1f, false), P);
        Program.Check(Pick(rows, pa) == "mine:3,0 M-보이는대상" && Pick(noT, pb) == "wait M-이어캐기끝" && b.MoreDone == "none" && !pb.Replan && !pb.Nothing
            && pb0.Rule.StartsWith("R6p", StringComparison.Ordinal),
            $"GMS 1. on: the visible target ({Pick(rows, pa)}); with only new ground and a preparation the keep-going ends (none, no request upward: {Pick(noT, pb)}) — before the count: {pb0.Rule}");
        // 2. an extra item's target (Progress false, More true) is taken on, not off
        var ex = new List<GatherRow> { Mine(4, 2f, progress: false), Exit(9), Wait() };
        var c = new GatherScriptState(3); var pc = c.Decide(ex, F(1f, true), P);
        var c0 = new GatherScriptState(3); var pc0 = c0.Decide(ex, F(1f, false), P);
        Program.Check(Pick(ex, pc) == "mine:4,0 M-보이는대상" && pc0.Index != 0, $"GMS 2. an extra item's visible target is taken while going on ({Pick(ex, pc)}); before the count it is not a goal target ({Pick(ex, pc0)})");
        // 3. a remembered target: 40 tiles of way at most (HEAD 결정 5)
        var near = new List<GatherRow> { Rem(1, 30), Wait() }; var far = new List<GatherRow> { Rem(1, 41), Wait() };
        var d = new GatherScriptState(1); var pd = d.Decide(near, F(1f, true), P);
        var e = new GatherScriptState(1); var pe = e.Decide(far, F(1f, true), P);
        Program.Check(Pick(near, pd) == "dig:1,9 M-기억한대상" && Pick(far, pe) == "wait M-이어캐기끝" && e.MoreDone == "none",
            $"GMS 3. a remembered target 30 tiles of way off is taken ({Pick(near, pd)}), one 41 tiles off is not ({Pick(far, pe)})");
        // 4. left-out rows: only too-hard ones → hits; only a base's → none; a left-out one beside a good one: the good one
        var hard = Mine(5, 1f); hard.MoreOut = "hits"; var pickShort = Mine(6, 2f); pickShort.MoreOut = "pick"; var baseRow = Mine(7, 1f); baseRow.MoreOut = "base";
        var h1 = new List<GatherRow> { hard, pickShort, Wait() }; var hs = new GatherScriptState(2); hs.Decide(h1, F(1f, true), P);
        var h2 = new List<GatherRow> { baseRow, Wait() }; var bs = new GatherScriptState(2); bs.Decide(h2, F(1f, true), P);
        var h3 = new List<GatherRow> { hard, Mine(8, 5f), Wait() }; var gs = new GatherScriptState(2); var pg = gs.Decide(h3, F(1f, true), P);
        Program.Check(hs.MoreDone == "hits" && hs.MoreOutText == "hits 1, pick 1" && bs.MoreDone == "none" && Pick(h3, pg) == "mine:8,0 M-보이는대상",
            $"GMS 4. left-out rows: too hard → the verdict hits ({hs.MoreOutText}); a base's → none; beside a good one the good one ({Pick(h3, pg)})");
        // 5. a target left out a while (a failure): waited for 10 s, then none
        var rest = new List<GatherRow> { Mine(3, 2f), Wait() };
        var r = new GatherScriptState(4); r.Leave(rest[0].ExKey, 20f, "실패", 1f);
        var p1 = r.Decide(rest, F(1f, true), P); var p2 = r.Decide(rest, F(6f, true), P); string mid = r.MoreDone; var p3 = r.Decide(rest, F(11f, true), P);
        string done3 = r.MoreDone;
        r.Leave(rest[0].ExKey, 20f, "실패", 40f); var p4 = r.Decide(rest, F(40f, true), P);
        var tool = Mine(5, 1f); tool.MoreOut = "tool"; var ts = new GatherScriptState(2); ts.Decide(new List<GatherRow> { tool, Wait() }, F(1f, true), P);
        Program.Check(p1.Rule == "M-잠시뺀것기다림" && p2.Rule == "M-잠시뺀것기다림" && mid == "" && p3.Rule == "M-이어캐기끝" && done3 == "none" && p4.Rule == "M-잠시뺀것기다림" && r.MoreDone == "" && ts.MoreDone == "hits",
            $"GMS 5. a target left out a while is waited for {AIGatherMore.NoTargetWait:F0} s ({p1.Rule}, {p2.Rule}), then none ({p3.Rule}); after a stretch not going on the wait starts over ({p4.Rule}, the verdict is each look's); a tool-short extra wall counts as too hard");
        // 6. the bag takes no more: the end (bag), no request upward; off as before (R5-가방가득, nothing to do)
        var bag = new List<GatherRow> { Mine(3, 2f), Wait() };
        var fb = F(1f, true); fb.BagFull = true; var s6 = new GatherScriptState(5); var p6 = s6.Decide(bag, fb, P);
        var fb0 = F(1f, false); fb0.BagFull = true; var s60 = new GatherScriptState(5); var p60 = s60.Decide(bag, fb0, P);
        Program.Check(p6.Rule == "M-이어캐기끝" && s6.MoreDone == "bag" && !p6.Replan && !p6.Nothing && p60.Rule == "R5-가방가득" && p60.Nothing,
            $"GMS 6. a full bag while going on ends it (bag, {p6.Rule}, no request upward); before the count: {p60.Rule} as before");
        // 7. the self-recovery used up: no request upward, the verdict slow
        var s7 = new GatherScriptState(6); s7.StallSteps = P.MaxSelfSteps + 1; var p7 = s7.Decide(new List<GatherRow> { Mine(3, 2f), Wait() }, F(1f, true), P);
        var s70 = new GatherScriptState(6); s70.StallSteps = P.MaxSelfSteps + 1; var p70 = s70.Decide(new List<GatherRow> { Mine(3, 2f), Wait() }, F(1f, false), P);
        Program.Check(!p7.Replan && s7.MoreDone == "slow" && p70.Replan, "GMS 7. self-recovery used up while going on: the verdict slow, no request upward (before the count: the request as before)");
        // 8. an explosive way is never a keep-going target (no R6x either)
        var boom = Mine(3, 1f); boom.Explosive = true; boom.Detonate = true; boom.DetonateKey = "detonate:3,1"; boom.ClusterKey = "cluster:3,1";
        var s8 = new GatherScriptState(8); var p8 = s8.Decide(new List<GatherRow> { boom, Wait() }, F(1f, true), P);
        Program.Check(p8.Rule == "M-이어캐기끝" && !p8.Detonate && s8.MoreDone == "none", $"GMS 8. an explosive way is left out while going on ({p8.Rule})");
        // 9. what runs is kept (R6-하던채집계속), and a retreat still interrupts (R1)
        var run = new List<GatherRow> { Mine(3, 2f), Mine(9, 6f) };
        var s9 = new GatherScriptState(9); var q1 = s9.Decide(run, F(1f, true), P);
        var run2 = new List<GatherRow> { Mine(3, 2f), Mine(9, 6f), new GatherRow { Kind = "continue", Key = "mine:3,0", ExKey = "mine:3,0" } };
        var q2 = s9.Decide(run2, F(4f, true, running: "mine:3,0"), P);
        var danger = new List<GatherRow> { Mine(3, 2f), new GatherRow { Kind = "retreat", Key = "retreat", ExKey = "retreat" } };
        var fd = F(1f, true); fd.Hp = 20; fd.EnemyDist = 3f; var s10 = new GatherScriptState(10); var q3 = s10.Decide(danger, fd, P);
        Program.Check(q1.Rule == "M-보이는대상" && q2.Rule == "R6-하던채집계속" && q3.Rule.StartsWith("R1", StringComparison.Ordinal),
            $"GMS 9. what runs is kept ({q2.Rule}); danger still retreats ({q3.Rule}) — the wiring stops the keep-going on R1");
    }

    // ---------------------------------------------------------------- GMT
    static void Targets()
    {
        Program.Check(AIGatherMore.TargetOut(8, -1, true, false, false, false) == null && AIGatherMore.TargetOut(9, -1, true, false, false, false) == "hits"
            && AIGatherMore.TargetOut(9, -1, false, false, false, false) == "hits" && AIGatherMore.TargetOut(-1, -1, true, false, false, false) == null
            && AIGatherMore.TargetOut(5, 4, true, false, false, false) == "pick" && AIGatherMore.TargetOut(5, 4, false, false, false, false) == null && AIGatherMore.TargetOut(5, 5, true, false, false, false) == null
            && AIGatherMore.TargetOut(7, 0, true, false, false, false) == "pick" && AIGatherMore.TargetOut(-1, 0, true, false, false, false) == "pick"
            && AIGatherMore.TargetOut(7, 0, false, false, false, false) == null && AIGatherMore.TargetOut(-1, 0, false, false, false, false) == null
            && AIGatherMore.TargetOut(1, 50, true, true, false, false) == "base" && AIGatherMore.TargetOut(1, 50, true, false, true, false) == "yield" && AIGatherMore.TargetOut(1, 50, true, false, false, true) == "room",
            "GMT 사용자 결정 1. a target is left out over 8 hits with its tool (8 kept, 9 out; the same 8 for an object hit with the weapon), for a broken/short pick (pickDur == 0 or hits > pickDur, not for a weapon's object), a base (HEAD 결정 7), another member, no room");
        AIGatherMore.ClearMarks();
        AIGatherMore.SetMark("gpt", "Wood", true, 10f, 0f, 100f); AIGatherMore.SetMark("grok", "Wood", false, 20f, 0f, 100f); AIGatherMore.SetMark("claude", "Wood", true, 0f, 0f, 100f);
        var wood = new List<string> { "Wood" };
        bool y1 = AIGatherMore.Yields("claude", wood, 13f, 1f, 101f), y2 = AIGatherMore.Yields("claude", wood, 15f, 0f, 101f), y3 = AIGatherMore.Yields("claude", wood, 20f, 0f, 101f),
             y4 = AIGatherMore.Yields("claude", new List<string> { "CopperOre" }, 10f, 0f, 101f), y5 = AIGatherMore.Yields("claude", wood, 10f, 0f, 120f), y6 = AIGatherMore.Yields("gpt", wood, 0f, 0f, 101f);
        AIGatherMore.ClearMarks();
        Program.Check(y1 && !y2 && !y3 && !y4 && !y5 && y6,
            "GMT 4.3. a target within 4 tiles of another member still short of the same item is left to it (not of one past its count, another item, an old mark; oneself never)");
        var run = new GatherMoreRun();
        run.Tick(10, 1f); run.Tick(10, 1.5f); run.Tick(12, 2f); run.Tick(12, 2.5f); float a = run.LastGainAt;
        run.Tick(12, 40f); float b = run.LastGainAt; run.Tick(12, 40.5f);
        Program.Check(a == 2f && b == 2f + (40f - 2.5f) && 40.5f - run.LastGainAt < AIGatherMore.SlowSeconds,
            $"GMT. the gain clock: a rise is a gain; a stretch with no check (a fight: CheckDone does not run) is not counted ({a}, {b})");
    }

    // ---------------------------------------------------------------- RF12
    static void RootGoal()
    {
        string br = Src("AIBreakSkills.cs");
        int g0 = br.IndexOf("internal static bool Goal(World server, Entity player, out long count, out long progress, out long flying)", StringComparison.Ordinal);
        string goal = g0 < 0 ? "" : br.Substring(g0, br.IndexOf("\n    }\n", g0, StringComparison.Ordinal) - g0);
        int wood = goal.IndexOf("if (g == null || !g.IsReal || g.item != ObjectID.Wood || g.count <= 0 || !AIGoals.MeasuredStep(g)) return false;", StringComparison.Ordinal);
        int more = goal.IndexOf("if (AIBrain.GatherMoreArmed) return false;", StringComparison.Ordinal);
        int prog = goal.IndexOf("if (!AIGoals.StepProgress(server, player, out _, out _, out _, out progress)) return false;", StringComparison.Ordinal);
        string w = Src("AIBrain.GatherMore.cs");
        Program.Check(wood > 0 && more > wood && prog > more && w.Contains("internal static bool GatherMoreArmed => GatherMoreOffWhy() == null && MoreRunNow()?.StopCode == null;"),
            "RF12. RootPull.Goal gives no count while the step is armed and not stopped (the group never holds for a step that does not end at its count); with a count ceiling or once stopped, the group can hold (HoldNext as rootfast made it)");
    }

    // ---------------------------------------------------------------- GMW the wiring
    static void Wiring()
    {
        string goals = Src("AIGoals.cs"), gs = Src("AIBrain.GatherScript.cs"), w = Src("AIBrain.GatherMore.cs"), pl = Src("AIPlanner.cs"), rep = Src("AIPlanReport.cs"), sc = Src("Core/AIGatherScript.cs");
        int chk = goals.IndexOf("if (!MeasuredStep(Goal) || !CompletionObserved || AIBrain.InCombatNow) return false;", StringComparison.Ordinal);
        int hold = goals.IndexOf("if (AIBrain.GatherMoreHold(server, player, now, ref detail)) return false;", StringComparison.Ordinal);
        int log = goals.IndexOf("AIPlayerSpikeMod.Log(\"GOAL completed by its observed condition: \" + detail);", StringComparison.Ordinal);
        Program.Check(chk > 0 && hold > chk && log > hold, "GMW. CheckDone: the keep-going is asked after the fight wait and before the old completion line (its EndGoal is the old one, detail = the stop's words)");
        Program.Check(w.Contains("if (!run.On && acquired <= 0) { run.StopCode = AIGatherMore.Met;") && w.Contains("progress >= Goal.count && (MoreRunNow()?.On == true || acquired > 0);"),
            "GMW. a step met with nothing gathered in it (a total already in the bag at its start) is completed as before — no keep-going, the next plan step at once");
        int ob = w.IndexOf("internal static string GatherMoreObserved(World server, Entity player, string observed, string what)", StringComparison.Ordinal);
        string obs = ob < 0 ? "" : w.Substring(ob, w.IndexOf("\n    }\n", ob, StringComparison.Ordinal) - ob);
        Program.Check(obs.Contains("if (!g.IsReal || g.kind != GoalKind.Gather || !GatherMoreOnNow(server, player, out _)) return observed;"),
            "GMW 검수 중1. the '이어 캐는 중' words only for a step that goes on (GatherMoreOnNow: on or something gathered) — a met step's completion (log, why_ended, the execution observation) keeps the old words");
        Program.Check(goals.Contains("string gatherMore = AIBrain.GatherMoreObserved(server, player, \"\", what);")
            && goals.Contains("nextFact = GoalCompletionFact.InventoryCountMet(what, progress, Goal.count, gatherMore);")
            && Src("Core/AIReportObs.cs").Contains("if (!string.IsNullOrEmpty(c.GatherMoreText)) return c.GatherMoreText;")
            && goals.Contains("AIBrain.GatherMoreEnded(S.Ended, g, end);"),
            "GMW. RefreshCompletion's words while going on and the ended row's over / more_stop");
        Program.Check(goals.Contains("if (AIInventory.OwnsGoal(Goal) && observed != \"\") Goal.note = observed;"),
            "GMW. only inventory goals copy the completion observation into Goal.note");
        Program.Check(gs.Contains("GatherMoreFill(server, player, prepared, o, cands, rows, f);") && gs.Contains("GatherMoreAfter(st, d, f);")
            && gs.IndexOf("GatherMoreFill(", StringComparison.Ordinal) < gs.IndexOf("var d = st.Decide(rows, f, P);", StringComparison.Ordinal) && gs.IndexOf("GatherMoreAfter(", StringComparison.Ordinal) > gs.IndexOf("var d = st.Decide(rows, f, P);", StringComparison.Ordinal),
            "GMW. the gather script's pick: the rows filled before Decide, the retreat / one-hit / verdict read after it");
        Program.Check(pl.Contains("AIBrain.GatherMoreFight(f);") && w.Contains("AIFightLog.ShouldReport(f)") && rep.Contains("AIReportFourZone.Render(input)") && Src("Core/AIReportFourZone.cs").Contains("AIGoalCount.StepJson(g.CountIs, g.Count, g.StepHave, g.StepGot, g.StepBag, g.GatherMoreWord)") && Src("AIPlanner.GoalFacts.cs").Contains("StepOk = f.StepOk, StepHave = f.StepHave, StepGot = f.StepGot, StepBag = f.StepBag, GatherMoreWord = f.GatherMoreWord,") && Src("AIReportGather.cs").Contains("if (F.StepOk) F.GatherMoreWord = AIBrain.GatherMoreWord(server, player);"),
            "GMW. a fight of fight_end's kind (AIFightLog.ShouldReport) stops it; the 4-zone report's step carries more / over");
        var files = Directory.GetFiles(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", SearchOption.AllDirectories);
        // 합본 ② (2026-11-17): 기지설계의 AIBaseAreaAsk.cs(PlaceWords a.More: 자리 글의 덧말)·AIBaseAreaFlow.cs(old.More: 보낸 뒤 온 계기로 한 번 더)는 채집과 다른 형의 More라 뺌
        var setMore = files.Where(f => Path.GetFileName(f) != "AIBaseAreaAsk.cs" && Path.GetFileName(f) != "AIBaseAreaFlow.cs")
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"\.More = |\.MoreOut = |\.MoreStop = ")).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToList();
        Program.Check(setMore.SequenceEqual(new[] { "AIBrain.GatherMore.cs" }) && !sc.Contains("f.More = ") ,
            "GMW. GatherFacts.More, GatherRow.More / MoreOut and EndedRow.MoreStop are written only by the wiring: " + string.Join(", ", setMore));
        Program.Check(w.Contains("AIEdge.IsProtectedRoot(t.tile) || AIEdge.IsProtectedGatherWall(t.tile)") && w.Contains("GatherPickDurability(server, player, out int pickDur,")
            && w.Contains("AIBody.PlannedMiningTool(server, player, wall,")
            && w.Contains("AITunnel.PlannedDamage(server, player, out _, out _, wall: false)") && w.Contains("AITunnel.PlannedBreakDamage(server, player, rootDmg, out _)") && w.Contains("planned.plan.totalHits"),
            "GMW. a row's left-out facts: protected base perimeter/door-side/area root or wall, the pick durability (bare hands → 0, infinite tools preserved), hits with the wall / root / object damage, a dig's planned hits");
        string ga = Src("AIGathering.cs");
        Program.Check(pl.Contains("internal static bool IsUpperDown => S._down != null;")
            && w.Contains("f.UpperDown = AIPlanner.IsUpperDown;")
            && w.Contains("OverCap = AIGatherMore.OverCapFor(g.count)")
            && w.Contains("AIBaseWidenSteps.IsWallItem(id)")
            && w.Contains("internal static bool GatherMoreOnActive => GatherMoreOffWhy() == null && MoreRunNow()?.On == true && MoreRunNow()?.StopCode == null;")
            && w.Contains("internal static bool GatherMoreHasWorkingPick(World server, Entity player, bool wall = true)")
            && ga.Contains("AIBrain.GatherMoreOnActive && !AIBrain.GatherMoreHasWorkingPick(server, player, wall: target.Kind == \"mine\")"),
            "GMW. safety guards wired: upper offline (IsUpperDown), OverCapFor, wall block exclusion (IsWallItem), and gather_group active pick check");
    }

    static void Brief()
    {
        string dir = Path.Combine(Repo.Root, "Tools", "ai-bridge");
        string brief = File.ReadAllText(Path.Combine(dir, "brief.md"));
        string[] lines = brief.Replace("\r\n", "\n").Split('\n');
        using var sections = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "brief-sections.json")));
        var starts = sections.RootElement.GetProperty("chunks").EnumerateArray()
            .Select(chunk => chunk.GetProperty("start").GetString()).ToList();
        var missing = starts.Where(start => string.IsNullOrWhiteSpace(start) || !lines.Any(line => line.StartsWith(start, StringComparison.Ordinal))).ToList();
        Program.Check(starts.Count > 30 && missing.Count == 0, "GMB. every configured section starts in the current brief: " + string.Join(", ", missing));

        bool HasLine(params string[] parts) => lines.Any(line => parts.All(part => line.Contains(part)));
        Program.Check(HasLine("\"do\": \"gather\", \"item\": \"CopperOre\"", "\"count\": <다음 단계에 꼭 필요한 최소량>")
            && HasLine("\"do\": \"gather\", \"item\": \"Wood\"", "\"count\": <다음 단계에 꼭 필요한 최소량>")
            && HasLine("\"step\": {\"count\": <새로 꼭 필요해진 최소량>}", "\"extra\": [{\"item\": \"Wood\", \"count\": 30,")
            && HasLine("{\"do\":\"gather\",\"item\":\"Wood\",\"count\":<최소량>}", "\"item\":\"CopperBar\",\"count\":10,"),
            "GMB. gather examples request the minimum needed, including a count update and a smelting plan");
        Program.Check(HasLine("count는 다음 단계 최소량으로 주면 충분하다(중단은 step.stop)")
            && HasLine("  - step(있을 때):", "gather의 more(on 이어 캐는 중 / ready / off:까닭 — max_count·hand_end)와 over")
            && HasLine("- recent.ended(있을 때):", "over·more_stop(이어 캐기 중단 까닭:", "bag/", "/upper/")
            && HasLine("gather는 충족 뒤에도 이어 캐므로 최소량 권장", "이미 충족 시 이어 캐기 생략 즉시 완료", "\"more\"는 이 단계 시작 뒤 추가 확보≥count"),
            "GMB. the prompt explains gather progress, stopping reasons, minimum counts and an already-met total");
    }
}
