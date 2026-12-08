// NP: the no-progress watch and the repeat fixes of the 2026-11-11 live run 07:19 (반복오류; work note
// 2026-11-11-반복오류-진단.md). The decisions of that run are replayed from fixtures/noprogress/scenes-0719.tsv (written
// by Tools/noprogress-scan.mjs --fixture from the scene record): the four repeat scenes are caught, the ordinary
// stretches are not, and the C# rule gives the same stall intervals as the scan tool.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

public static class NoProgressTests
{
    public static void Run()
    {
        Shapes();
        Bag();
        Synthetic();
        Order();
        Report();
        Replay();
        Wiring();
        Review1();
        FightHold();
    }

    static List<(float t, float x, float y, int rev, GoalKind kind, string item, string choice, string key, int seen, Dictionary<string, int> bag)> Fixture()
    {
        var rows = new List<(float, float, float, int, GoalKind, string, string, string, int, Dictionary<string, int>)>();
        string path = Path.Combine(AppContext.BaseDirectory, "fixtures", "noprogress", "scenes-0719.tsv");
        if (!File.Exists(path)) path = Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "noprogress", "scenes-0719.tsv");
        var bag = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var p = line.Split('\t');
            if (!Enum.TryParse(p[4], out GoalKind kind)) kind = GoalKind.Equip;
            if (p[9] != "=") { bag = new Dictionary<string, int>(StringComparer.Ordinal); foreach (var it in p[9].Split(',')) { int c = it.LastIndexOf(':'); if (c > 0) bag[it.Substring(0, c)] = int.Parse(it.Substring(c + 1), CultureInfo.InvariantCulture); } }
            rows.Add((float.Parse(p[0], CultureInfo.InvariantCulture), float.Parse(p[1], CultureInfo.InvariantCulture), float.Parse(p[2], CultureInfo.InvariantCulture), int.Parse(p[3]), kind, p[5], p[6], p[7], int.Parse(p[8]), bag));
        }
        return rows;
    }

    // 검수 1 (review-1.md) 고칠 것 1, 2, 4 and the list-level rules of 고칠 것 3.
    static void Review1()
    {
        // 1: the reports of the live run — what the brain does per answer (Note, Verdict, TakeReport)
        var w = new NoProgressWatch(); var reports = new List<(float t, int rev)>(); var digOut = new List<(float t, GoalKind kind)>();
        foreach (var r in Fixture())
        {
            w.Note(r.t, r.x, r.y, r.choice, r.key, new NoProgressFacts { goalRev = r.rev, goalKind = r.kind, goalItem = r.item, bag = r.bag, seenCells = r.seen });
            var v = w.Verdict(r.t);
            if (w.TakeReport(v, r.t)) reports.Add((r.t, r.rev));
            if (AINoProgress.DigOutWanted(v, r.kind)) digOut.Add((r.t, r.kind));
        }
        float minGap = float.MaxValue; int sameGoalPairs = 0;
        for (int i = 1; i < reports.Count; i++) if (reports[i].rev == reports[i - 1].rev) { sameGoalPairs++; minGap = Math.Min(minGap, reports[i].t - reports[i - 1].t); }
        string times = string.Join(" ", reports.ConvertAll(x => x.t.ToString("F0", CultureInfo.InvariantCulture)));
        Program.Check(reports.Count == 10, $"NP review 1: the live run gives {reports.Count} reports upward (22 with a 60 s gap kept per shape set): {times}");
        Program.Check(sameGoalPairs > 0 && minGap >= AINoProgress.ReportGapSeconds, $"NP review 1: under one goal no two reports are closer than ReportGapSeconds (smallest gap {minGap:F0} s over {sameGoalPairs} pairs)");
        bool In(float a, float b) => reports.Exists(x => x.t >= a && x.t <= b);
        Program.Check(In(230, 334) && In(366, 568) && In(621, 628) && In(955, 1094) && In(1183, 1190) && In(1267, 1674), "NP review 1: each of the repeat scenes (A twice, D twice, C, B) is still reported");
        var w1 = new NoProgressWatch();
        for (int i = 0; i < 12; i++) w1.Note(i * 0.4f, 1f, 1f, "dig", "dig:0,0", F(5, GoalKind.Place, "CopperWorkbench"));
        bool first = w1.TakeReport(w1.Verdict(4.4f), 4.4f);
        for (int i = 0; i < 12; i++) w1.Note(5f + i * 0.4f, 1f, 1f, "explore", "travel:restart:1:2,2", F(5, GoalKind.Place, "CopperWorkbench"));
        var other = w1.Verdict(9.4f);
        Program.Check(first && other.Stalled && other.Repeats("explore", "travel:restart:9:2,2") && !w1.TakeReport(other, 9.4f), "NP review 1: another repeated shape under the same goal a few seconds later is not a new report");
        for (int i = 0; i < 12; i++) w1.Note(10f + i * 0.4f, 1f, 1f, "dig", "dig:0,0", F(6, GoalKind.Goto));
        Program.Check(w1.TakeReport(w1.Verdict(14.4f), 14.4f), "NP review 1: under another goal the stall is a new scene and is reported");

        // 2: the direct dig-out choices only while the watch wants them
        Program.Check(digOut.Count > 0 && digOut.TrueForAll(x => x.t >= 231 && x.t < 695 || x.t >= 1186 && x.t < 1191), $"NP review 2: in the live run the dig-out way is wanted only inside the exploration loops (A, D) — {digOut.Count} of 1014 answers, none elsewhere");
        Program.Check(!digOut.Exists(x => x.t >= 127 && x.t <= 210) && !digOut.Exists(x => x.t >= 700 && x.t < 1186) && !digOut.Exists(x => x.t >= 1191), "NP review 2: never during the gathering, crafting, placing (C) and storing (B) steps");
        Program.Check(!AINoProgress.DigOutWanted(new NoProgressVerdict(), GoalKind.Explore) && !AINoProgress.DigOutWanted(null, GoalKind.Gather), "NP review 2: without a stall nothing is wanted, whatever the goal");
        var wc = new NoProgressWatch();
        for (int i = 0; i < 12; i++) wc.Note(i * 0.4f, 1f, 1f, "dig", "dig:0,0", F(5, GoalKind.Place, "CopperWorkbench"));
        var wg = new NoProgressWatch();
        for (int i = 0; i < 12; i++) wg.Note(i * 0.4f, 1f, 1f, "explore", "travel:restart:1:2,2", F(5, GoalKind.Gather, "CopperOre"));
        var we = new NoProgressWatch();
        for (int i = 0; i < 12; i++) we.Note(i * 0.4f, 1f, 1f, "dig", "dig:3,3", F(5, GoalKind.Explore));
        Program.Check(!AINoProgress.DigOutWanted(wc.Verdict(4.4f), GoalKind.Place) && AINoProgress.DigOutWanted(wg.Verdict(4.4f), GoalKind.Gather) && AINoProgress.DigOutWanted(we.Verdict(4.4f), GoalKind.Explore),
            "NP review 2: a stalled place step does not want it; repeated exploration moves under a gather goal and any stall under an explore goal do");

        // 3: the end of a build as the rule the brain calls
        var wa = new NoProgressWatch();
        for (int i = 0; i < 16; i++) wa.Note(i * 1f, 3f, 3f, i % 2 == 0 ? "travel_turn" : "continue", i % 2 == 0 ? "travel:turn:21:4#21#7:5,1" : "travel:restart:20:6,3", F(2, GoalKind.Explore));
        var va = wa.Verdict(15f);
        var list = new List<Row>
        {
            new Row { kind = "eat", key = "eat:Mushroom" }, new Row { kind = "continue", key = "travel:restart:20:6,3" }, new Row { kind = "travel_turn", key = "travel:turn:21:4#21#9:8,4" },
            new Row { kind = "stop_action", key = "control:stop" }, new Row { kind = "dig", key = "dig:20,3", digOut = true }, new Row { kind = "dig", key = "dig:1,1" },
        };
        var facts = new Dictionary<Row, string>();
        var (marked, dug) = AINoProgress.Surface(list, va, AINoProgress.DigOutWanted(va, GoalKind.Explore), c => c.kind, c => c.key, c => c.digOut, (c, f) => facts[c] = f, c => c.kind == "eat");
        Program.Check(marked == 2 && dug == 1 && list.Count == 6 && string.Join(" | ", list) == "eat eat:Mushroom | dig dig:20,3 | stop_action control:stop | dig dig:1,1 | continue travel:restart:20:6,3 | travel_turn travel:turn:21:4#21#9:8,4",
            "NP review 3: the build's last step marks the 2 repeated choices and the dig-out way, puts the dig-out way after a leading eat and the repeated ones last, and removes nothing: " + string.Join(" | ", list));
        Program.Check(facts.Count == 3 && facts[list[1]].Contains("벽을 파서 나가는 길") && facts[list[4]].Contains("8번 골랐고") && facts[list[5]].Contains("8번 골랐고"), "NP review 3: each carries its fact (the dig-out way: why it is in front; a repeated choice: how often it was picked)");
        var calm = new List<Row> { new Row { kind = "eat", key = "eat:Mushroom" }, new Row { kind = "dig", key = "dig:20,3", digOut = true } };
        Program.Check(AINoProgress.Surface(calm, new NoProgressVerdict(), false, c => c.kind, c => c.key, c => c.digOut, (c, f) => facts[c] = f, c => false) == (0, 0) && calm[0].kind == "eat" && facts.Count == 3, "NP review 3: without a stall the list is not touched");
        var placeStall = new List<Row> { new Row { kind = "dig", key = "dig:0,0" }, new Row { kind = "dig", key = "dig:20,3", digOut = true }, new Row { kind = "eat", key = "eat:Mushroom" } };
        var vc = wc.Verdict(4.4f);
        AINoProgress.Surface(placeStall, vc, AINoProgress.DigOutWanted(vc, GoalKind.Place), c => c.kind, c => c.key, c => c.digOut, (c, f) => { }, c => false);
        Program.Check(string.Join(" | ", placeStall) == "eat eat:Mushroom | dig dig:0,0 | dig dig:20,3", "NP review 3: under a place step a dig-out choice is not brought forward (it is a dig walk like the repeated one and goes last with it): " + string.Join(" | ", placeStall));
        // on the official order [combat…, the goal chest's direct errand, continue, exits…, the rest]: a stall with repeated exploration moves under a store goal
        var ws = new NoProgressWatch();
        for (int i = 0; i < 12; i++) ws.Note(i * 0.4f, 1f, 1f, i % 2 == 0 ? "inventory" : "explore", i % 2 == 0 ? "inventory:store:5:1" : "travel:restart:3:2,2", F(7, GoalKind.Explore));
        var vs = ws.Verdict(4.4f);
        var official = new List<Row> { new Row { kind = "attack", key = "attack:9" }, new Row { kind = "inventory", key = "inventory:store:5:1" }, new Row { kind = "continue", key = "travel:restart:3:2,2" },
            new Row { kind = "explore", key = "travel:restart:3:4,4" }, new Row { kind = "eat", key = "eat:Mushroom" }, new Row { kind = "dig", key = "dig:20,3", digOut = true } };
        var marks = new List<string>();
        AINoProgress.Surface(official, vs, true, c => c.kind, c => c.key, c => c.digOut, (c, f) => marks.Add(c.key), c => c.kind == "attack" || c.key == "inventory:store:5:1", c => c.key == "inventory:store:5:1");
        Program.Check(vs.Stalled && string.Join(" | ", official) == "attack attack:9 | inventory inventory:store:5:1 | dig dig:20,3 | eat eat:Mushroom | continue travel:restart:3:2,2 | explore travel:restart:3:4,4" && marks.Contains("inventory:store:5:1"),
            "NP review 3 (공식 순서): the goal chest's direct errand keeps its place after the combat choices (marked, not sent back); the dig-out way comes after it: " + string.Join(" | ", official));
        string np = Src("AIBrain.NoProgress.cs");
        Program.Check(np.Contains("|| AIInventoryMenu.IsGoalChestDirect(c), AIInventoryMenu.IsGoalChestDirect);"), "NP review 3 wiring (공식 순서): the brain passes the direct errand as staying ahead and keeping its place");
        Program.Check(np.Contains("AINoProgress.Surface(candidates, v, DigOutWanted, c => c.kind, c => c.key, c => c.digOut, (c, fact) => c.desc += fact,") && np.Contains("return AINoProgress.DigOutWanted(NoProgressNow, Goal.kind);"), "NP review 3 wiring: the brain's last build step and its dig-out condition are these rules");

        // 4: a long batch that works without the bag changing (a field tilled or watered tile by tile)
        var wf = new NoProgressWatch(); bool anyF = false;
        for (int i = 0; i < 20; i++)
        {
            wf.Note(i * 3f, 5f + i % 4, 5f, i == 0 ? "farm" : "continue", "farm:till:5,5", new NoProgressFacts { goalRev = 3, goalKind = GoalKind.Farm, bag = new Dictionary<string, int> { ["CopperHoe"] = 1 }, seenCells = 10, run = 77, runWork = i / 2 });
            anyF |= wf.Verdict(i * 3f).Stalled;
        }
        Program.Check(!anyF && wf.LastReset.StartsWith("하던 일의 확인된 작업"), "NP review 4: a farm batch whose confirmed tiles go up is not caught although the bag and the seen cells do not change (" + wf.LastReset + ")");
        var wo = new NoProgressWatch(); int atS = -1;
        for (int i = 0; i < 20; i++)
        {
            wo.Note(i * 3f, 5f, 5f, i == 0 ? "farm" : "continue", "farm:till:5,5", new NoProgressFacts { goalRev = 3, goalKind = GoalKind.Farm, bag = new Dictionary<string, int> { ["CopperHoe"] = 1 }, seenCells = 10, run = 77, runWork = 2 });
            if (atS < 0 && wo.Verdict(i * 3f).Stalled) atS = i + 1;
        }
        Program.Check(atS > 0, $"NP review 4: the same batch confirming nothing more is caught (at answer {atS})");
        var wn = new NoProgressWatch(); bool resetN = false;
        for (int i = 0; i < 12; i++) { wn.Note(i * 0.4f, 1f, 1f, "craft", "craft:Torch", new NoProgressFacts { goalRev = 3, goalKind = GoalKind.Farm, bag = new Dictionary<string, int>(), seenCells = 10, run = 100 + i, runWork = 1 }); resetN |= wn.LastReset.StartsWith("하던 일"); }
        Program.Check(!resetN && wn.Verdict(4.4f).Stalled, "NP review 4: a new run each time (its count starting over) is not that progress");
        Program.Check(np.Contains("cur is ILifeResult lr) { f.run = cur.Run; f.runWork = lr.ConfirmedWork; }"), "NP review 4 wiring: the running action's confirmed work reaches the watch");
        // small: the 'continue' of a running wait is a wait
        Program.Check(!AINoProgress.Counted("continue", "smeltwait:2,1") && !AINoProgress.Counted("continue", "cookwait:3") && !AINoProgress.Counted("continue", "wait") && AINoProgress.Counted("continue", "dig:0,0") && AINoProgress.Counted("continue", "gather:mine:1,1|mine:2,2"),
            "NP review small: 'continue' of a wait is not counted; 'continue' of work is");
    }

    // 단계 2 (설계 5-6, Q4; 검수3 R2·S2): a fight holds the window instead of emptying it — the answers before and after a fight
    // with nothing changed are judged as one window (its time without the fight); a fight in which cells were seen, the bag grew or
    // the goal changed empties it at its end (the facts read during the fight count); answers in a fight are not counted; no
    // verdict while the window is held
    static void FightHold()
    {
        NoProgressFacts At(float t, int rev = 1, GoalKind kind = GoalKind.Explore, Dictionary<string, int> bag = null, int seen = 10, bool combat = false)
        { var f = F(rev, kind, bag: bag, seen: seen, combat: combat); f.at = t; return f; }
        NoProgressVerdict Around(GoalKind kind, float fight, out NoProgressWatch w)
        {
            w = new NoProgressWatch();
            for (int i = 0; i < 6; i++) w.Note(i, 3f, 3f, "explore", "travel:area:1:3,3", At(i, kind: kind));
            if (fight > 0f) { w.Verdict(6f, At(6f, kind: kind, combat: true)); w.Verdict(6f + fight, At(6f + fight, kind: kind, combat: true)); }
            float t0 = 6f + fight;
            for (int i = 0; i < 6; i++) w.Note(t0 + i, 3f, 3f, "explore", "travel:area:1:3,3", At(t0 + i, kind: kind));
            return w.Verdict(t0 + 5f, At(t0 + 5f, kind: kind));
        }
        var held = Around(GoalKind.Explore, 60f, out var w1); var plain = Around(GoalKind.Explore, 0f, out _);
        Program.Check(held.Stalled && plain.Stalled && held.Decisions == plain.Decisions && Math.Abs(held.Seconds - plain.Seconds) < 0.01f && held.ShapesKey == plain.ShapesKey && w1.Count == 12,
            $"NP-F1. six answers, a 60 s fight with nothing changed, six answers = the twelve without the fight: stalled {held.Stalled} ({held.Decisions} in {held.Seconds:F0} s) / {plain.Stalled} ({plain.Decisions} in {plain.Seconds:F0} s)");
        // F2 · F3: what changed during the fight, as the fight's own facts read it (the first facts after it say the same)
        NoProgressWatch Changed(Func<float, bool, NoProgressFacts> facts)
        {
            var w = new NoProgressWatch();
            for (int i = 0; i < 6; i++) w.Note(i, 3f, 3f, "explore", "travel:area:1:3,3", At(i));
            w.Verdict(6f, facts(6f, true)); w.Verdict(30f, facts(30f, true));
            w.Verdict(66f, facts(66f, false));
            return w;
        }
        var seenW = Changed((t, c) => At(t, seen: t > 6f ? 50 : 10, combat: c));
        var bagW = Changed((t, c) => At(t, bag: t > 6f ? new Dictionary<string, int> { ["Wood"] = 5 } : null, combat: c));
        var goalW = Changed((t, c) => At(t, rev: t > 6f ? 2 : 1, combat: c));
        var sameW = Changed((t, c) => At(t, combat: c));
        Program.Check(seenW.Count == 0 && seenW.LastReset == "새로 본 칸 +40", $"NP-F2. cells seen during the fight (+40, read in the fight): the window empties at its end ({seenW.Count}, '{seenW.LastReset}')");
        Program.Check(bagW.Count == 0 && bagW.LastReset == "가방 Wood +5" && goalW.Count == 0 && goalW.LastReset == "목표 바뀜" && sameW.Count == 6 && !sameW.Held,
            $"NP-F3. the bag grown during the fight empties it ('{bagW.LastReset}'), a goal changed during it too ('{goalW.LastReset}'); nothing changed: kept ({sameW.Count})");
        var w4 = new NoProgressWatch();
        for (int i = 0; i < 6; i++) w4.Note(i, 3f, 3f, "explore", "travel:area:1:3,3", At(i));
        for (int i = 0; i < 10; i++) w4.Note(6f + i, 3f, 3f, "attack", "attack:55", At(6f + i, combat: true));
        Program.Check(w4.Count == 6 && w4.Held, $"NP-F4. answers in a fight are not counted ({w4.Count}), the window is held");
        var gather = Around(GoalKind.Gather, 60f, out _); var gatherPlain = Around(GoalKind.Gather, 0f, out _);
        Program.Check(gather.Stalled == gatherPlain.Stalled && gather.Decisions == gatherPlain.Decisions && gather.Stalled, $"NP-F5. the same under a gather goal: {gather.Stalled} / {gatherPlain.Stalled}");
        var w6 = new NoProgressWatch();
        for (int i = 0; i < 12; i++) w6.Note(i, 3f, 3f, "explore", "travel:area:1:3,3", At(i));
        var before = w6.Verdict(12f, At(12f));
        var during = w6.Verdict(13f, At(13f, combat: true)); var during2 = w6.Verdict(14f);
        Program.Check(before.Stalled && !during.Stalled && !during2.Stalled && !w6.TakeReport(during, 13f) && w6.Count == 12,
            $"NP-F6. a window stalled before a fight gives no verdict while the fight holds it (no report, no dig-out, no marks): {before.Stalled} → {during.Stalled} / {during2.Stalled}");
    }

    static NoProgressFacts F(int rev, GoalKind kind, string item = "", Dictionary<string, int> bag = null, int seen = 10, bool combat = false)
        => new NoProgressFacts { goalRev = rev, goalKind = kind, goalItem = item, bag = bag ?? new Dictionary<string, int>(), seenCells = seen, inCombat = combat };

    static void Shapes()
    {
        Program.Check(AINoProgress.Shape("explore", "travel:restart:431:13,-15") == AINoProgress.Shape("explore", "travel:restart:432:13,-15")
            && AINoProgress.Shape("explore", "travel:restart:431:13,-15") == "travel:restart:#:#,#", "NP shape: a restart whose key differs only by the run number is one shape (D)");
        Program.Check(AINoProgress.Shape("continue", "dig:0,0") == AINoProgress.Shape("dig", "dig:12,-3"), "NP shape: starting and continuing an action of one key form are one shape");
        Program.Check(AINoProgress.Shape("gather_group", "gather:mine:-1,-4|mine:-2,-3|mine:9,-9") == AINoProgress.Shape("continue", "gather:mine:4,2|mine:5,2") && AINoProgress.Shape("gather_group", "gather:mine:-1,-4|mine:-2,-3") == "gather:mine:#,#|…",
            "NP shape: gather groups of any size are one shape (B)");
        Program.Check(AINoProgress.Shape("wait", "") == "wait" && AINoProgress.Shape("travel_turn", "travel:turn:21:4#21#7:5,1") == "travel:turn:#:#####:#,#", "NP shape: a choice without a key is its kind; an exit choice");
        Program.Check(!AINoProgress.Counted("wait") && !AINoProgress.Counted("smeltwait") && !AINoProgress.Counted("cookwait") && !AINoProgress.Counted("inventory_menu") && !AINoProgress.Counted("life_nav") && !AINoProgress.Counted("expedition_nav")
            && AINoProgress.Counted("dig") && AINoProgress.Counted("travel_turn") && AINoProgress.Counted("continue"), "NP: waits and list steps are not counted as a repeated choice");
        Program.Check(!AINoProgress.Watched(GoalKind.None) && !AINoProgress.Watched(GoalKind.Follow) && AINoProgress.Watched(GoalKind.Explore) && AINoProgress.Watched(GoalKind.Store), "NP: no goal and a follow goal are not judged");
        Program.Check(AINoProgress.MoveGoal(GoalKind.Explore) && AINoProgress.MoveGoal(GoalKind.Goto) && AINoProgress.MoveGoal(GoalKind.Home) && !AINoProgress.MoveGoal(GoalKind.Place) && !AINoProgress.MoveGoal(GoalKind.Gather), "NP: the exploration / movement goals");
    }

    static void Bag()
    {
        var a = new Dictionary<string, int> { ["WallDirtBlock"] = 41, ["Mushroom"] = 3 };
        var more = new Dictionary<string, int> { ["WallDirtBlock"] = 42, ["Mushroom"] = 3 };
        var less = new Dictionary<string, int> { ["WallDirtBlock"] = 30, ["Mushroom"] = 3 };
        var ate = new Dictionary<string, int> { ["WallDirtBlock"] = 41, ["Mushroom"] = 2 };
        Program.Check(AINoProgress.BagProgress(a, more, GoalKind.Gather, "WallDirtBlock", "continue") != "", "NP bag: a gain is progress under a gather goal");
        Program.Check(AINoProgress.BagProgress(a, more, GoalKind.Store, "WallDirtBlock", "continue") == "", "NP bag (B): under a store goal a gain is not progress (the bag went 41 -> 110+, nothing stored)");
        Program.Check(AINoProgress.BagProgress(a, less, GoalKind.Store, "WallDirtBlock", "continue") != "", "NP bag: under a store goal the goal item leaving the bag is progress");
        Program.Check(AINoProgress.BagProgress(a, ate, GoalKind.Store, "WallDirtBlock", "eat") == "" && AINoProgress.BagProgress(a, ate, GoalKind.Explore, "", "eat") == "", "NP bag: eating is not progress");
        Program.Check(AINoProgress.BagProgress(a, less, GoalKind.Explore, "", "continue") == "" && AINoProgress.BagProgress(a, a, GoalKind.Gather, "Wood", "") == "", "NP bag: a loss under an explore goal and no change are not progress");
        Program.Check(AINoProgress.BagProgress(a, less, GoalKind.Place, "WallDirtBlock", "place") != "" && AINoProgress.BagProgress(a, ate, GoalKind.Place, "WallDirtBlock", "place") == "", "NP bag: a place goal counts its own item leaving the bag only");
    }

    static void Synthetic()
    {
        // C: dig:0,0 every 0.4 s at (0.70,0.38), nothing changes
        var w = new NoProgressWatch(); var bag = new Dictionary<string, int> { ["CopperWorkbench"] = 1 };
        int caughtAt = -1;
        for (int i = 0; i < 20; i++)
        {
            w.Note(955f + i * 0.4f, 0.70f, 0.38f, "dig", "dig:0,0", F(5, GoalKind.Place, "CopperWorkbench", bag));
            if (caughtAt < 0 && w.Verdict(955f + i * 0.4f).Stalled) caughtAt = i + 1;
        }
        var v = w.Verdict(955f + 19 * 0.4f);
        Program.Check(caughtAt == AINoProgress.MinDecisions, $"NP (C): dig:0,0 again and again is caught at the {AINoProgress.MinDecisions}th answer (got {caughtAt})");
        Program.Check(v.Stalled && v.Shapes.Count == 1 && v.Shapes[0].Key == "dig:#,#" && v.Repeats("dig", "dig:0,0") && v.Repeats("continue", "dig:3,4") && !v.Repeats("eat", "eat:Mushroom") && !v.TravelLike, "NP (C): the repeated shape is the dig walk; other choices are not marked");
        string fact = AINoProgress.ChoiceFact(v, "dig", "dig:0,0");
        Program.Check(fact.Contains("번 골랐고") && fact.Contains("변화 없음") && AINoProgress.ChoiceFact(v, "eat", "eat:Mushroom") == "", "NP: the repeated choice says how often it was picked and that nothing changed: " + fact);
        Program.Check(!w.Verdict(955f + 19 * 0.4f + AINoProgress.StaleSeconds + 1f).Stalled, "NP: a window with no answer for StaleSeconds says nothing about now");
        // progress empties the window: a goal change, a new cell seen, a fight
        w.Note(970f, 0.7f, 0.38f, "dig", "dig:0,0", F(6, GoalKind.Place, "CopperWorkbench", bag));
        Program.Check(!w.Verdict(970f).Stalled && w.LastReset == "목표 바뀜" && w.Count == 1, "NP: a goal change empties the window");
        var w2 = new NoProgressWatch();
        for (int i = 0; i < 14; i++) w2.Note(i * 1f, 3f, 3f, "travel_turn", "travel:turn:21:4#21#7:5,1", F(1, GoalKind.Explore, seen: 10 + (i == 13 ? 1 : 0)));
        Program.Check(!w2.Verdict(13f).Stalled && w2.LastReset.StartsWith("새로 본 칸"), "NP: a newly seen cell empties the window");
        var w3 = new NoProgressWatch();
        for (int i = 0; i < 14; i++) w3.Note(i * 1f, 3f, 3f, "attack", "attack:55", F(1, GoalKind.Explore, combat: true));
        Program.Check(!w3.Verdict(13f).Stalled && w3.Count == 0, "NP: a fight is not judged");
        // a long gather whose bag grows is never caught; the same picks without a gain are
        var w4 = new NoProgressWatch(); bool any = false;
        for (int i = 0; i < 40; i++) { w4.Note(i * 3.3f, 2f + i % 5, 1f, "continue", "gather:root:2,1|root:3,1", F(1, GoalKind.Gather, "Wood", new Dictionary<string, int> { ["Wood"] = i / 2 })); any |= w4.Verdict(i * 3.3f).Stalled; }
        Program.Check(!any, "NP: a long gather with a growing bag is not caught");
        // B: the same gather under a store goal (the gain is not its progress) is caught
        var w5 = new NoProgressWatch(); int at5 = -1;
        for (int i = 0; i < 12; i++) { w5.Note(1267f + i * 3.3f, 2f + i % 5, 1f, i == 0 ? "gather_group" : "continue", "gather:mine:4,-2|mine:5,-2", F(1, GoalKind.Store, "WallDirtBlock", new Dictionary<string, int> { ["WallDirtBlock"] = 41 + i })); if (at5 < 0 && w5.Verdict(1267f + i * 3.3f).Stalled) at5 = i + 1; }
        Program.Check(at5 > 0 && at5 <= 12, $"NP (B): mining dirt walls under a store goal is caught although the bag grows (at answer {at5})");
        // waits: a smelt wait is not a loop
        var w6 = new NoProgressWatch(); bool any6 = false;
        for (int i = 0; i < 30; i++) { w6.Note(i * 2f, 1f, 1f, "smeltwait", "smeltwait:2,1", F(1, GoalKind.Smelt, "CopperBar")); any6 |= w6.Verdict(i * 2f).Stalled; }
        Program.Check(!any6 && w6.Count == 0, "NP: waiting beside a station is not caught");
        // A: exit choice and continue in turn inside the base
        var w7 = new NoProgressWatch(); int at7 = -1;
        for (int i = 0; i < 16; i++)
        {
            bool turn = i % 2 == 0;
            w7.Note(238f + i * 1.3f, 3f + i % 6, 1f + i % 4, turn ? "travel_turn" : "continue", turn ? $"travel:turn:21:4#21#{i}:5,1" : "travel:restart:20:6,3", F(2, GoalKind.Explore));
            if (at7 < 0 && w7.Verdict(238f + i * 1.3f).Stalled) at7 = i + 1;
        }
        var v7 = w7.Verdict(238f + 15 * 1.3f);
        Program.Check(at7 > 0 && v7.Stalled && v7.Shapes.Count == 2 && v7.TravelLike, $"NP (A): an exit choice and 'continue' in turn are caught as two exploration shapes (at answer {at7})");
        Program.Check(AINoProgress.DigOutFact(v7).Contains("벽을 파서") && AINoProgress.DigOutHead(3).StartsWith("벽을 파서") && !AINoProgress.DigOutHead(0).StartsWith("벽을 파서"), "NP: the dig-out choice's words");
        // a walk along a known way leaves the box
        var w8 = new NoProgressWatch(); bool any8 = false;
        for (int i = 0; i < 20; i++) { w8.Note(i * 1f, i * 2f, 0f, "continue", "dig:40,0", F(1, GoalKind.Home)); any8 |= w8.Verdict(i * 1f).Stalled; }
        Program.Check(!any8, "NP: 'continue' of a walk that moves on is not caught");
        // many different choices in place are not a repeat
        var w9 = new NoProgressWatch(); bool any9 = false; string[] ks = { "mine:1,1", "dig:2,2", "eat:Mushroom", "travel:area:1:2,2", "craft:Torch", "break:77" }; string[] kn = { "mine", "dig", "eat", "explore", "craft", "break" };
        for (int i = 0; i < 24; i++) { w9.Note(i * 1f, 1f, 1f, kn[i % 6], ks[i % 6], F(1, GoalKind.Explore)); any9 |= w9.Verdict(i * 1f).Stalled; }
        Program.Check(!any9, "NP: six different choices in turn are not a repeat (at most three shapes)");
    }

    sealed class Row { public string kind = "", key = ""; public bool digOut; public override string ToString() => kind + " " + key; }
    static void Order()
    {
        var w = new NoProgressWatch();
        for (int i = 0; i < 16; i++) w.Note(i * 1f, 3f, 3f, i % 2 == 0 ? "travel_turn" : "continue", i % 2 == 0 ? "travel:turn:21:4#21#7:5,1" : "travel:restart:20:6,3", F(2, GoalKind.Explore));
        var v = w.Verdict(15f);
        var list = new List<Row>
        {
            new Row { kind = "retreat", key = "retreat" }, new Row { kind = "continue", key = "travel:restart:20:6,3" }, new Row { kind = "travel_turn", key = "travel:turn:21:4#21#9:8,4" },
            new Row { kind = "travel_turn", key = "travel:turn:21:4#21#9:2,1" }, new Row { kind = "eat", key = "eat:Mushroom" }, new Row { kind = "stop_action", key = "control:stop" },
            new Row { kind = "dig", key = "dig:20,3", digOut = true }, new Row { kind = "expedition_nav", key = "expedition_nav:0:open:" },
        };
        int n = list.Count;
        AINoProgress.Order(list, c => !c.digOut && v.Repeats(c.kind, c.key), c => c.digOut, c => AIFieldChoices.IsCombat(c.kind, c.key));
        string order = string.Join(" | ", list);
        Program.Check(list.Count == n, "NP order: nothing is removed");
        Program.Check(order == "retreat retreat | dig dig:20,3 | eat eat:Mushroom | stop_action control:stop | expedition_nav expedition_nav:0:open: | continue travel:restart:20:6,3 | travel_turn travel:turn:21:4#21#9:8,4 | travel_turn travel:turn:21:4#21#9:2,1",
            "NP order: the dig-out way right after the combat choices, the repeated choices last: " + order);
        var same = new List<Row> { new Row { kind = "eat", key = "eat:Mushroom" }, new Row { kind = "stop_action", key = "control:stop" } };
        AINoProgress.Order(same, c => v.Repeats(c.kind, c.key), c => c.digOut, c => false);
        Program.Check(string.Join(" | ", same) == "eat eat:Mushroom | stop_action control:stop", "NP order: a list without repeated or dig-out choices is left as it is");
    }

    static void Report()
    {
        var w = new NoProgressWatch();
        for (int i = 0; i < 12; i++) w.Note(i * 0.4f, 0.7f, 0.38f, "dig", "dig:0,0", F(5, GoalKind.Place, "CopperWorkbench"));
        var v = w.Verdict(4.4f);
        Program.Check(w.TakeReport(v, 4.4f) && !w.TakeReport(v, 5f) && !w.TakeReport(w.Verdict(4.4f), 4.4f + AINoProgress.ReportGapSeconds - 1f), "NP report: the same facts are reported once, not again within ReportGapSeconds");
        Program.Check(w.TakeReport(v, 4.4f + AINoProgress.ReportGapSeconds + 1f), "NP report: a stall that goes on is reported again after ReportGapSeconds");
        Program.Check(!w.TakeReport(new NoProgressVerdict(), 500f), "NP report: nothing to report without a stall");
        string text = AINoProgress.ReportText(v, "CopperWorkbench을(를) base에 놓기");
        Program.Check(text.Contains("결정 12개") && text.Contains("같은 선택 'dig:#,#' 12번") && text.Contains("위치 범위 x 1~1, y 0~0") && text.Contains("가방 변화 0") && text.Contains("새로 본 칸 0") && text.Contains("CopperWorkbench을(를) base에 놓기"),
            "NP report: the facts for the upper LLM: " + text);
    }

    // The 07:19 run's decisions through the C# watch.
    static void Replay()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fixtures", "noprogress", "scenes-0719.tsv");
        if (!File.Exists(path)) path = Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "noprogress", "scenes-0719.tsv");
        if (!File.Exists(path)) { Program.Check(false, "NP replay: fixture fixtures/noprogress/scenes-0719.tsv is missing"); return; }
        var w = new NoProgressWatch(); var bag = new Dictionary<string, int>(StringComparer.Ordinal);
        var stalled = new List<float>(); var all = new List<float>(); string toolStalls = "";
        var spans = new List<string>(); float spanFrom = -1f, spanLast = -1f;
        foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
        {
            if (line.StartsWith("# stalls: ")) { toolStalls = line.Substring(10).Trim(); continue; }
            if (line.Length == 0 || line[0] == '#') continue;
            var p = line.Split('\t');
            float t = float.Parse(p[0], CultureInfo.InvariantCulture), x = float.Parse(p[1], CultureInfo.InvariantCulture), y = float.Parse(p[2], CultureInfo.InvariantCulture);
            if (!Enum.TryParse(p[4], out GoalKind kind)) kind = GoalKind.Equip;   // "Other": a watched goal that neither gathers nor puts away
            if (p[9] != "=")
            {
                bag = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var it in p[9].Split(',')) { int c = it.LastIndexOf(':'); if (c > 0) bag[it.Substring(0, c)] = int.Parse(it.Substring(c + 1), CultureInfo.InvariantCulture); }
            }
            w.Note(t, x, y, p[6], p[7], new NoProgressFacts { goalRev = int.Parse(p[3]), goalKind = kind, goalItem = p[5], bag = bag, seenCells = int.Parse(p[8]) });
            all.Add(t);
            bool s = w.Verdict(t).Stalled;
            if (s) { stalled.Add(t); if (spanFrom < 0) spanFrom = t; spanLast = t; }
            else if (spanFrom >= 0) { spans.Add($"{spanFrom:F0}-{spanLast:F0}"); spanFrom = -1f; }
        }
        if (spanFrom >= 0) spans.Add($"{spanFrom:F0}-{spanLast:F0}");
        bool In(float a, float b) => stalled.Exists(t => t >= a && t <= b);
        float First(float a, float b) { foreach (var t in stalled) if (t >= a && t <= b) return t; return -1f; }
        Program.Check(all.Count > 1000, $"NP replay: the run's decisions are read ({all.Count})");
        Program.Check(In(238, 334) && First(238, 334) <= 250, $"NP replay (A): the exploration loop inside the closed base 238-334 s is caught, first at {First(238, 334):F0} s");
        Program.Check(In(366, 568) && First(366, 568) <= 385, $"NP replay (A): its second part 366-568 s is caught, first at {First(366, 568):F0} s");
        Program.Check(In(621, 628), $"NP replay (D): the corridor restart dropped 18 times in 621-627 s is caught, first at {First(621, 628):F0} s");
        Program.Check(In(1183, 1190), $"NP replay (D): the corridor restart of 1183-1189 s is caught, first at {First(1183, 1190):F0} s");
        Program.Check(In(955, 1094) && First(955, 1094) <= 962, $"NP replay (C): dig:0,0 in 955-1094 s is caught, first at {First(955, 1094):F0} s");
        Program.Check(In(1267, 1674) && First(1267, 1674) <= 1300, $"NP replay (B): the dirt-wall loop under the store step 1267-1674 s is caught, first at {First(1267, 1674):F0} s");
        Program.Check(!In(127, 210), "NP replay: the wood gathering 127-210 s is not caught");
        Program.Check(!In(1191, 1238), "NP replay: the copper gathering 1191-1238 s is not caught");
        Program.Check(!In(898, 952), "NP replay: the smelt wait 898-952 s is not caught");
        Program.Check(!In(700, 954), "NP replay: the gathering, crafting and smelting steps 700-954 s are not caught");
        Program.Check(toolStalls != "" && string.Join(" ", spans) == toolStalls, $"NP replay: the C# rule and Tools/noprogress-scan.mjs give the same stall intervals ({spans.Count}): {string.Join(" ", spans)}{(string.Join(" ", spans) == toolStalls ? "" : " != " + toolStalls)}");
    }

    internal static string Src(string name) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
    static void Wiring()
    {
        string loop = Src("AIBrain.Loop.cs"), np = Src("AIBrain.NoProgress.cs");
        int note = loop.IndexOf("NoProgressNote(server, player, now, chosen);", StringComparison.Ordinal), answer = loop.IndexOf("SceneEvent(\"answer\", AIScene.F(\"ok\", true)", StringComparison.Ordinal), stale = loop.IndexOf("string stale = StaleReason(server, player, now, chosen, latency, _reqRev);", StringComparison.Ordinal);
        Program.Check(note > 0 && note < answer && note < stale, "NP wiring: every usable answer is noted before it is judged stale or applied");
        int exits = loop.IndexOf("AIFieldChoices.ExitsFirst(candidates,", StringComparison.Ordinal), surface = loop.IndexOf("NoProgressSurface(candidates);", StringComparison.Ordinal), sent = loop.IndexOf("AIExpedition.ChoicesSent(candidates);", StringComparison.Ordinal);
        Program.Check(exits > 0 && surface > exits && sent > surface, "NP wiring: the order and marks are made after the exits were brought forward, before the choices are sent");
        int sf = np.IndexOf("private static void NoProgressSurface(", StringComparison.Ordinal);
        string surfaceBody = sf > 0 ? np.Substring(sf) : "RemoveAll";
        Program.Check(np.Contains("AIPlanner.RequestReplan(server, player, text);") && np.Contains("w.TakeReport(v, now)") && !surfaceBody.Contains("RemoveAll") && !surfaceBody.Contains(".Remove("), "NP wiring: the facts go to the upper LLM once per stall; the watch's ordering removes no choice");
    }
}
