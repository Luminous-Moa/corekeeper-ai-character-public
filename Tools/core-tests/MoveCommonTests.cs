// MVC: 이동 공용화 (2026-11-15, work/2026-11/2026-11-15-이동공용화/investigate.md; HEAD·채집 대화·사용자 결정) — the move rules'
// walking also while the gather script is in charge, behind its own switch (movecommon.on / movecommon.off, default off):
//   1 the switch: MoveStepRules.SwitchOn with MoveCommonDefaultOn false — movecommon.off wins, read with or without testcmds.on
//   2 the one predicate MoveStepRules.RulesWalk (AIBrain.MoveRulesWalk): move in charge, or movescript && movecommon && gather
//     in charge — its whole truth table
//   3 the four widened (AITravel.cs: the step back while following with its clock, the corner dip while crossing, cameFrom,
//     aheadIn) and someone else's walls (MoveScriptCloseWall, the map verdict's moveOthers; the move rules' one allowed tile
//     theirs only): on and off apart; the door wait (BeginWander) and the exits' verdict (JudgeExits) not widened
//   4 the no-way mark of a gather dig target (MoveStepRules.NoWayWhy → BuildContext.NoWay): othersWall / blocked / a way, the
//     closed search only when the way breaks such a wall (ClosedSearchWanted)
//   5 off = as before: with movecommon or movescript off every gate is MoveScriptInCharge, the gather lines do nothing
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class MoveCommonTests
{
    public static void Run()
    {
        Switch(); Predicate(); Widened(); OthersWalls(); NoWayMark(); Review1(); Review2(); NoWayDiag(); OffAsBefore();
    }

    static string Code(string src, string start)
    {
        int i = src.IndexOf(start, StringComparison.Ordinal); if (i < 0) return "";
        int e = src.IndexOf("\n    }\n", i, StringComparison.Ordinal);
        return e < 0 ? "" : src.Substring(i, e - i);
    }
    static string N(string s) => s.Replace("\r\n", "\n");

    // 1 the switch
    static void Switch()
    {
        string d = N(NoProgressTests.Src("AIDecisions.cs"));
        bool def = MoveStepRules.SwitchOn(false, false, false), onF = MoveStepRules.SwitchOn(false, true, false),
            offF = MoveStepRules.SwitchOn(false, false, true), both = MoveStepRules.SwitchOn(false, true, true);
        Program.Check(!def && onF && !offF && !both,
            $"MVC 1 switch: default off (MoveCommonDefaultOn false), movecommon.on turns it on, movecommon.off turns it off and wins over movecommon.on: {def} {onF} {offF} {both}");
        int test = d.IndexOf("Test = test;", StringComparison.Ordinal), ms = d.IndexOf("msOn = MoveStepRules.SwitchOn(MoveScriptDefaultOn, msOnFile, msOffFile);", StringComparison.Ordinal),
            read = d.IndexOf("try { mcOnFile = File.Exists(Path.Combine(Dir, \"movecommon.on\")); mcOffFile = File.Exists(Path.Combine(Dir, \"movecommon.off\")); } catch { }", StringComparison.Ordinal),
            use = d.IndexOf("mcOn = MoveStepRules.SwitchOn(MoveCommonDefaultOn, mcOnFile, mcOffFile);", StringComparison.Ordinal),
            log = d.IndexOf("if (mcOn != MoveCommon || !_mcLogged) { MoveCommon = mcOn; _mcLogged = true; AIPlayerSpikeMod.Log($\"SWITCH-FILE move common: ", StringComparison.Ordinal);
        Program.Check(d.Contains("public const bool MoveCommonDefaultOn = false;") && d.Contains("public static bool MoveCommon;") && d.Contains("private static bool _mcLogged;")
            && d.Contains("bool mcOn = MoveCommonDefaultOn, mcOnFile = false, mcOffFile = false;")
            && test > 0 && ms > test && read > ms && use > read && log > use && d.Split(new[] { "MoveCommon = " }, StringSplitOptions.None).Length == 2
            && d.Contains("AIPlayers/movecommon.off turns it off)") && d.Contains("\"movecommon.off\" : \"default; AIPlayers/movecommon.on turns it on\""),
            "MVC 1 switch wiring: read every refresh with or without testcmds.on, right after movescript and in its form (off wins, then on, else the default), the one place MoveCommon is set, a SWITCH-FILE line for the first state and each change");
    }

    // 2 the predicate
    static void Predicate()
    {
        int bad = 0; string first = "";
        for (int i = 0; i < 16; i++)
        {
            bool m = (i & 1) != 0, s = (i & 2) != 0, c = (i & 4) != 0, g = (i & 8) != 0;
            bool want = m || (s && c && g);
            if (MoveStepRules.RulesWalk(m, s, c, g) != want) { bad++; if (first == "") first = $"move {m} movescript {s} movecommon {c} gather {g}"; }
        }
        Program.Check(bad == 0, "MVC 2 predicate: RulesWalk = MoveScriptInCharge || MoveScript && MoveCommon && GatherScriptInCharge over all 16 cases" + (bad > 0 ? ": " + first : ""));
        Program.Check(MoveStepRules.RulesWalk(false, true, true, true) && !MoveStepRules.RulesWalk(false, false, true, true) && !MoveStepRules.RulesWalk(false, true, false, true) && !MoveStepRules.RulesWalk(false, true, true, false),
            "MVC 2 predicate: the gather part needs all three — movescript on (movescript.off: every move improvement off), movecommon on, the gather script in charge");
        string ms = N(NoProgressTests.Src("AIBrain.MoveScript.cs"));
        Program.Check(ms.Contains("internal static bool MoveRulesWalk => MoveStepRules.RulesWalk(MoveScriptInCharge, AITestSwitches.MoveScript, AITestSwitches.MoveCommon, GatherScriptInCharge);")
            && ms.Contains("internal static bool MoveRulesGather => MoveStepRules.RulesWalk(false, AITestSwitches.MoveScript, AITestSwitches.MoveCommon, GatherScriptInCharge);")
            && Regex.Matches(ms, @"internal static bool MoveRulesWalk =>").Count == 1,
            "MVC 2 wiring: one predicate AIBrain.MoveRulesWalk (and its gather part MoveRulesGather for the gather build's dig ways), both MoveStepRules.RulesWalk");
    }

    // 3 the four widened: their gates as AITravel.cs computes them, for a gather step the gather script is in charge of
    static void Widened()
    {
        bool Gate(bool moveIn, bool common, bool gatherIn) => MoveStepRules.RulesWalk(moveIn, true, common, gatherIn);
        // the step back while following (the clock is set only behind the same gate: off it stays -1 and FollowReentry says no)
        float Clock(bool gate) => gate ? 0.5f : -1f;
        bool Reentry(bool gate) => gate && AITravelRules.FollowReentry(true, 441, 441, Clock(gate), 1);
        bool Dip(bool gate) => gate && AITravelRules.CrossDip(true, false, 0.3f, 1);
        var here = new AITravelRules.Cell(3, 4); var came = new AITravelRules.Cell(2, 4);
        AITravelRules.Cell? CameFrom(bool gate) => gate && !came.Equals(here) ? came : (AITravelRules.Cell?)null;
        bool AheadIn(bool gate, bool askedAhead) => askedAhead && gate;
        bool gOff = Gate(false, false, true), gOn = Gate(false, true, true), mOff = Gate(true, false, false), mOn = Gate(true, true, false);
        Program.Check(!Reentry(gOff) && Reentry(gOn) && Reentry(mOff) && Reentry(mOn)
            && !Dip(gOff) && Dip(gOn) && Dip(mOff) && Dip(mOn)
            && CameFrom(gOff) == null && CameFrom(gOn).HasValue && CameFrom(gOn).Value.Equals(came) && CameFrom(mOff).HasValue
            && !AheadIn(gOff, true) && AheadIn(gOn, true) && AheadIn(mOff, true) && !AheadIn(gOn, false),
            "MVC 3 the four: at a gather step the step back while following, the corner dip while crossing, the corridor's came-from and the way in of a room asked ahead are the move rules' with movecommon on, as before with it off; at a move step the same on and off");
        Program.Check(!Gate(false, true, false) && !Reentry(Gate(false, true, false)),
            "MVC 3 the four: neither rules in charge (a fight, a list, the model's way) — none of them, with movecommon on too");
        string t = N(NoProgressTests.Src("AITravel.cs"));
        Program.Check(t.Contains("if (!(_mode == Mode.Follow && _leftArea && AIBrain.MoveRulesWalk)) _followLeftAt = -1f; else if (_followLeftAt < 0f) _followLeftAt = now;")
            && t.Contains("if (entering && id == _visitArea && _mode == Mode.Follow && AIBrain.MoveRulesWalk\n            && AITravelRules.FollowReentry(true, id, _visitArea, _followLeftAt < 0f ? -1f : now - _followLeftAt, AIAreaRules.Dist(here, _visitCell)))")
            && t.Contains("if (entering && id != _visitArea && _mode == Mode.Cross && _crossing != null && AIBrain.MoveRulesWalk\n            && AITravelRules.CrossDip(true, CrossLeadsInto(map, area), _visitAt < 0f ? -1f : now - _visitAt, AIAreaRules.Dist(here, _visitCell)))")
            && t.Contains("AITravel.FillExitValues(restarts, 0, map, area, here, x => IsEntrance(map, x), null, AIBrain.MoveRulesWalk && !cameFrom.Equals(here) ? cameFrom : (AITravelRules.Cell?)null);")
            && t.Contains("bool aheadIn = _askedArea != _visitArea && AIBrain.MoveRulesWalk;"),
            "MVC 3 wiring: AITravel.cs's five lines of the four (the step back's clock and test together) read AIBrain.MoveRulesWalk");
        Program.Check(t.Contains("if (AIBrain.MoveScriptInCharge) { _mode = Mode.Wait; _navActive = false; _nav.Dispose(server); return; }")
            && t.Contains("internal static bool JudgeExits => AIBrain.Goal.kind == GoalKind.Explore || AIBrain.MoveScriptInCharge;")
            && t.Split('\n').Select(l => l.Trim()).Count(l => !l.StartsWith("//", StringComparison.Ordinal) && l.Contains("AIBrain.MoveRulesWalk")) == 5,
            "MVC 3 not widened: the wait at a room's door (BeginWander: the gather way walks in and round) and the exits' verdict stay MoveScriptInCharge");
    }

    // 3 someone else's walls (사용자 결정 A): the walk's closing and the map verdict's digs widened together
    static void OthersWalls()
    {
        bool CloseOn(bool moveIn, bool common, bool gatherIn) => MoveStepRules.RulesWalk(moveIn, true, common, gatherIn);   // MoveScriptCloseWall returns a closer
        (int x, int y)? st = (0, 40);
        Program.Check(!CloseOn(false, false, true) && CloseOn(false, true, true) && CloseOn(true, false, false) && CloseOn(true, true, false),
            "MVC 3 others' walls: a walk started while the gather script is in charge keeps someone else's walls closed with movecommon on only; a move step's on and off");
        Program.Check(MoveStepRules.OthersAllowFor(true, st) == st && MoveStepRules.OthersAllowFor(false, st) == null && MoveStepRules.OthersAllowFor(true, null) == null,
            "MVC 3 others' walls: the one tile the move rules break through is theirs only — a gather walk gets none (the move run's state may be a step's before)");
        string ms = N(NoProgressTests.Src("AIBrain.MoveScript.cs")), ex = N(NoProgressTests.Src("AIBrain.Candidates.Explore.cs"));
        string cw = Code(ms, "private static Func<int2, ObjectID, bool> MoveScriptCloseWall(");
        Program.Check(cw.Contains("if (!MoveRulesWalk) return null;")
            && cw.Contains("var allow = MoveStepRules.OthersAllowFor(MoveScriptInCharge, _msRuns.TryGetValue(AIAgent.Cur.Id ?? \"\", out var r) && r.St != null ? r.St.OthersAllow : null);")
            && cw.Contains("return MoveOthersCloser(server, player, allow);")
            && ex.Contains("bool moveOthers = AIBrain.MoveRulesWalk;") && ex.Contains("if (moveOthers && AIBrain.MoveScriptOthersWall(server, player, t, w.tileset)) return 0;"),
            "MVC 3 others' walls wiring: MoveScriptCloseWall and the map verdict's moveOthers read the same predicate (no verdict round them with a walk through them)");
    }

    // 4 the no-way mark
    static void NoWayMark()
    {
        string blocked = MoveStepRules.NoWayWhy(false, false, false), others = MoveStepRules.NoWayWhy(true, true, false), way = MoveStepRules.NoWayWhy(true, true, true),
            plain = MoveStepRules.NoWayWhy(true, false, false);
        Program.Check(blocked == "blocked" && others == "othersWall" && way == null && plain == null && MoveStepRules.NoWayWhy(false, true, true) == "blocked"
            && MoveStepRules.NoWayOthersWall == "othersWall" && MoveStepRules.NoWayBlocked == "blocked",
            $"MVC 4 the mark: no way with the walls open — blocked; a way open but none with someone else's walls closed — othersWall; a way closed, or one that breaks no such wall — none (offered): {blocked} {others} {way ?? "null"} {plain ?? "null"}");
        Program.Check(MoveStepRules.ClosedSearchWanted(true, true) && !MoveStepRules.ClosedSearchWanted(false, false) && !MoveStepRules.ClosedSearchWanted(false, true) && !MoveStepRules.ClosedSearchWanted(true, false),
            "MVC 4 the cost: the closed search only for a way that breaks a wall someone else made (no way open: none closed either; none broken: the same way)");
        string ms = N(NoProgressTests.Src("AIBrain.MoveScript.cs")), ga = N(NoProgressTests.Src("AIBrain.Candidates.Gather.cs")), br = N(NoProgressTests.Src("AIBrain.cs")),
            ex = N(NoProgressTests.Src("AIBrain.Candidates.Explore.cs")), cd = N(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Candidates.cs")));
        string dw = Code(ms, "internal static TunnelPlan MoveCommonDigWay(");
        int want = dw.IndexOf("if (!MoveStepRules.ClosedSearchWanted(plan != null, at != null))", StringComparison.Ordinal), round = dw.IndexOf("rd = MoveOthersRoundOf(server, player, target, true);", StringComparison.Ordinal);
        Program.Check(dw.Length > 0 && want > 0 && round > want && dw.Contains("string tag = MoveStepRules.NoWayWhy(true, true, rp != null, baseOn);") && dw.Contains("try { at = MoveClosedAt(server, player, plan, out baseOn); }")
            && dw.Contains("var pick = MoveStepRules.DigWayOf(true, true, rp != null);") && dw.Contains("var way = pick == MoveStepRules.DigWay.Closed ? rp : pick == MoveStepRules.DigWay.Open ? plan : null;")   // 기지벽 파고메우기 C1: Open (the build's plan) with digfill on only
            && Regex.Matches(dw, @"MoveStepRules\.NoteFirst\(ctx\.NoWay, key, tag0?\); MoveCommonGroupNote\(ctx, group, tag0?, (plan|way) != null\);").Count == 2
            && dw.Contains("ctx.Plans[k] = (pat, pfrom, 0, way, why);") && dw.Contains("return way;")
            && br.Contains("public readonly Dictionary<string, string> NoWay = new Dictionary<string, string>(StringComparer.Ordinal);"),
            "MVC 4 wiring: MoveCommonDigWay asks the closed way only when wanted (the move rules' round, PlanC's keep rule), marks a target left out in BuildContext.NoWay by its dig key (the first mark kept: MoveStepRules.NoteFirst), the group mark, and puts the closed way in the build's plan for the target");
        const string guard = @"^if \(AIBrain\.MoveRulesGather\) (plan|p) = AIBrain\.MoveCommonDigWay\(server, player, (k|\$""dig:\{t\.x\},\{t\.y\}""), [\w.]+, \1, ref (why|pwhy|planWhy)(, AIBrain\.MoveCommonDigOut)?\);$";
        const string steps = @"^if \(AIBrain\.MoveRulesGather\) foreach \(var step in AIBrain\.MoveCommonWaySteps\(server, player, [\w.]+, (plan|p)\)\) yield return step;$";
        const string leftOut = @"^if \(AIBrain\.MoveRulesGather && plan == null\) \{ blocks\.Add\(\$""\{f\.dir\}쪽 기억한 탐색 끝 \(\{f\.t\.x\},\{f\.t\.y\}\): \{planWhy\}""\); continue; \}$";
        List<string> Lines(string src, string name) => src.Split('\n').Select(l => l.Trim()).Where(l => !l.StartsWith("//", StringComparison.Ordinal) && l.Contains(name)).ToList();
        var gw = Lines(ga, "MoveCommonDigWay("); var xw = Lines(ex, "MoveCommonDigWay("); var gs = Lines(ga, "MoveCommonWaySteps("); var xs = Lines(ex, "MoveCommonWaySteps("); var cs = Lines(cd, "MoveCommonWaySteps(");
        var xl = Lines(ex, "AIBrain.MoveRulesGather && plan == null");
        Program.Check(gw.Count == 4 && xw.Count == 2 && gs.Count == 2 && xs.Count == 1 && cs.Count == 1 && xl.Count == 1 && Regex.IsMatch(xl[0], leftOut)
            && gw.Concat(xw).All(l => Regex.IsMatch(l, guard)) && gs.Concat(xs).Concat(cs).All(l => Regex.IsMatch(l, steps)),
            $"MVC 4 the gather side: the dig ways of a gather build the walk keeps closed ask MoveCommonDigWay (the visible ores, the remembered ores deferred and direct, the walled-in items, the watch's way out, the remembered exploration ends) after their closed way's search in steps — one statement each behind MoveRulesGather ({gw.Count}+{xw.Count} / {gs.Count}+{xs.Count}+{cs.Count})");
        Program.Check(ga.Contains("var p = PlanC(server, player, r.p, out string pwhy);\n                        if (AIBrain.MoveRulesGather) foreach (var step in AIBrain.MoveCommonWaySteps(server, player, r.p, p)) yield return step;\n                        if (AIBrain.MoveRulesGather) p = AIBrain.MoveCommonDigWay(server, player, k, r.p, p, ref pwhy);\n                        if (p != null) { direct++;")
            && cd.Contains("foreach (var step in AIBrain.MoveCommonWaySteps(server, player, route.Target, plan)) yield return step;\n                route.Complete(plan, why);")
            && ex.IndexOf("foreach (var step in AIBrain.MoveCommonWaySteps(server, player, f.t, plan)) yield return step;", StringComparison.Ordinal) > ex.IndexOf("bool isWall = tr.HasWall(f.t, out _, out _, out _);", StringComparison.Ordinal),
            "MVC 4 (검수 1 M1) wiring: the search in steps sits right before the read — after the build's own plan, before the deferred route's Complete / the direct ask / the dig-out end's");
    }

    // 검수 1 (review-1.md M1 · M2): the pieces taken out as pure functions, run
    static void Review1()
    {
        // M2 the way handed back and its mark, two asks of one target in one build (the direct remembered ore, then its Complete)
        var marks = new Dictionary<string, string>(StringComparer.Ordinal);
        var w1 = MoveStepRules.DigWayOf(true, true, false); bool n1 = MoveStepRules.NoteFirst(marks, "dig:1,2", MoveStepRules.NoWayWhy(true, true, false));
        var w2 = MoveStepRules.DigWayOf(false, false, false); bool n2 = MoveStepRules.NoteFirst(marks, "dig:1,2", MoveStepRules.NoWayWhy(false, false, false));
        Program.Check(w1 == MoveStepRules.DigWay.None && n1 && w2 == MoveStepRules.DigWay.None && !n2 && marks["dig:1,2"] == "othersWall" && marks.Count == 1,
            $"MVC R1 M2: a target left out for a wall someone else made keeps othersWall when it is asked again with no way (the direct ask, then its Complete): {w1} {n1} {w2} {n2}");
        Program.Check(MoveStepRules.DigWayOf(true, false, false) == MoveStepRules.DigWay.Open && MoveStepRules.DigWayOf(true, true, true) == MoveStepRules.DigWay.Closed
            && MoveStepRules.DigWayOf(false, true, true) == MoveStepRules.DigWay.None && !MoveStepRules.NoteFirst(marks, "dig:3,4", null) && !marks.ContainsKey("dig:3,4"),
            "MVC R1 M2: the way handed back — the build's own when it breaks no wall someone else made, the closed one when there is one, none else; a way (no mark) is noted nowhere");
        // M2 the watch's way out: the group mark while every end asked so far was othersWall and none offered — taken away at an offer
        int asked = 0, others = 0, offered = 0; var seq = new List<bool>();
        foreach (var (tag, off) in new[] { ("othersWall", false), ("othersWall", false), ((string)null, true), ("othersWall", false) })
        { asked++; if (tag == MoveStepRules.NoWayOthersWall) others++; if (off) offered++; seq.Add(MoveStepRules.GroupAllOthers(asked, others, offered)); }
        Program.Check(seq.SequenceEqual(new[] { true, true, false, false }) && !MoveStepRules.GroupAllOthers(0, 0, 0) && !MoveStepRules.GroupAllOthers(2, 1, 0) && MoveStepRules.NoWayDigOut == "digout",
            $"MVC R1 M2: NoWay[digout] — set while every end with a way had one only through someone else's walls and none was offered, gone once one is offered; nothing asked or one with a plain way: none ({string.Join(" ", seq)})");
        // M1 the keep rule: the move rules' round as before (2 tiles); the gather dig ways PlanC's (max(2, tiles / 10))
        bool mv2 = MoveStepRules.RoundKept(true, 4f, 2, 60, 30f, false), mv3 = MoveStepRules.RoundKept(true, 4f, 3, 60, 30f, false),
            g6 = MoveStepRules.RoundKept(true, 4f, 6, 60, 30f, true), g7 = MoveStepRules.RoundKept(true, 4f, 7, 60, 30f, true), gShort = MoveStepRules.RoundKept(true, 4f, 3, 15, 30f, true),
            old = MoveStepRules.RoundKept(true, 5.1f, 0, 60, 30f, true), none = MoveStepRules.RoundKept(false, 9f, 6, 0, 40f, true), noneFar = MoveStepRules.RoundKept(false, 9f, 7, 0, 40f, false),
            noneOld = MoveStepRules.RoundKept(false, 10.5f, 0, 0, 40f, false), noneLong = MoveStepRules.RoundKept(false, 9f, 10, 0, 80f, false);
        Program.Check(mv2 && !mv3 && g6 && !g7 && !gShort && !old && none && !noneFar && !noneOld && noneLong,
            $"MVC R1 M1: a found closed way is kept 5 s and within 2 tiles for the move rules (as before), within max(2, its tiles / 10) for a gather dig way (60 tiles: 6); none kept 10 s within max(6, an eighth of the distance): {mv2} {mv3} {g6} {g7} {gShort} {old} {none} {noneFar} {noneOld} {noneLong}");
        // the move rules' keep rule equals the expression it replaced, over a grid
        int bad = 0;
        for (int moved = 0; moved <= 12; moved++) foreach (float age in new[] { 0f, 4.9f, 5f, 5.1f, 9.9f, 10f, 10.1f }) foreach (float dist in new[] { 0f, 30f, 47.9f, 48f, 100f }) foreach (bool found in new[] { false, true })
                    { bool was = found ? age <= 5f && moved <= 2 : age <= 10f && moved <= Math.Max(6, (int)(dist / 8f)); if (MoveStepRules.RoundKept(found, age, moved, 77, dist, false) != was) bad++; }
        Program.Check(bad == 0, $"MVC R1 M1 off = as before: the move rules' round keeps exactly what the old expression kept ({bad})");
        // M1 wiring (검수 2 N1 · N2): the search is a job of the build's batch stepped by Step(32) (a failure caught, the job abandoned),
        // stored in the build's own Rounds; a round kept outside (validated) taken instead; no batch: nothing (no lone BeginPlan stepped)
        string ms = N(NoProgressTests.Src("AIBrain.MoveScript.cs"));
        string sw = Code(ms, "internal static IEnumerable<int> MoveCommonWaySteps(");
        int noBatch = sw.IndexOf("if (batch == null) yield break;", StringComparison.Ordinal),
            kept = sw.IndexOf("if (_msRounds.TryGetValue(MoveRoundKey(target), out var kept) && MoveRoundKept(kept, now, me, target, true)) { ctx.Rounds.Put(k, (target, kept.Plan, kept.Why)); yield break; }", StringComparison.Ordinal),
            begin = sw.IndexOf("try { job = batch.BeginSinglePlan(target, -1, false, false, false, false, MoveRoundCloser(server, player)); }", StringComparison.Ordinal),
            loop = sw.IndexOf("try { done = job.Step(32); }", StringComparison.Ordinal), store = sw.IndexOf("ctx.Rounds.Put(k, (target, job.Result, job.Reason));", StringComparison.Ordinal);
        Program.Check(sw.Length > 0 && sw.Contains("if (failed || !MoveStepRules.ClosedSearchWanted(true, at != null)) yield break;") && noBatch > 0 && kept > noBatch && begin > kept && loop > begin && store > loop
            && sw.Contains("if (failed) { try { job.Abandon(); } catch (Exception) { } yield break; }") && sw.Contains("if (job.Changed) throw new PreparationChanged(job.Reason);")
            && !sw.Contains("AITunnel.Plan(") && !sw.Contains("AITunnel.BeginPlan(") && !sw.Contains("_msRounds["),
            "MVC R1 M1 wiring (검수 2): the closed way is searched as a job of the build's batch, Step(32) a step, a failure caught and the job abandoned; it goes to the build's own Rounds, never straight to the cache outside; no batch: no stepped lone search");
    }

    // 검수 2 (review-2.md N1 · N2 · N3 · L1 · L2): the build's own closed ways, put off when none, out only after validation; the
    // watch's way out's count per build
    static void Review2()
    {
        // N1 where the closed way comes from: the build's own found one (read as it is), put off in a build with a batch and none, searched only with no batch
        Program.Check(MoveStepRules.DigRoundFrom(true, true) == MoveStepRules.RoundFrom.Build && MoveStepRules.DigRoundFrom(false, true) == MoveStepRules.RoundFrom.Build
            && MoveStepRules.DigRoundFrom(true, false) == MoveStepRules.RoundFrom.Later && MoveStepRules.DigRoundFrom(false, false) == MoveStepRules.RoundFrom.Search,
            "MVC R2 N1: the build's own closed way is read with no keep rule; a build with a batch and none found puts the target off (no search at once); only a build with no batch searches");
        // N1 · N2 the build's store, run: found in the steps, read by the same build, out to the outside cache only when the validation passed
        var outside = new Dictionary<long, string>();
        var ok = new BuildRounds<string>(); ok.Put(7, "way7"); ok.Put(9, null);
        bool read7 = ok.TryRead(7, out var v7) && v7 == "way7", read9 = ok.TryRead(9, out var v9) && v9 == null, none = !ok.TryRead(8, out _);
        bool BuildEnds(BuildRounds<string> r, bool changed)
        {
            try
            {
                if (changed) throw new InvalidOperationException("Changed");   // ValidatePreparation's PreparationChanged
                r.MoveOut((k, w) => outside[k] = w);   // AIBrain.Loop.cs: right after ValidatePreparation
                return true;
            }
            catch (InvalidOperationException) { return false; }
        }
        var thrown = new BuildRounds<string>(); thrown.Put(11, "way11");
        bool t1 = BuildEnds(thrown, true), afterThrown = outside.Count == 0;
        bool t2 = BuildEnds(ok, false), afterOk = outside.Count == 2 && outside[7] == "way7" && outside.ContainsKey(9) && !outside.ContainsKey(11);
        int again = ok.MoveOut((k, w) => outside[k + 100] = w);
        Program.Check(read7 && read9 && none && !t1 && afterThrown && t2 && afterOk && again == 0 && ok.Count == 0,
            $"MVC R2 N2: a build reads its own closed ways (a found way and a none alike); a build thrown away at validation (Changed) leaves nothing outside, a validated one hands its ways out once: {read7} {read9} {none} {t1} {afterThrown} {t2} {afterOk} {again}");
        // N3 two characters' builds interleaved: each count is its own (the old shared one marked A with 'no way out' after A offered one)
        var a = new GroupTally(); var b = new GroupTally();
        bool a1 = a.Note(null, true), b1 = b.Note(MoveStepRules.NoWayOthersWall, false), a2 = a.Note(MoveStepRules.NoWayOthersWall, false), b2 = b.Note(MoveStepRules.NoWayOthersWall, false);
        Program.Check(!a1 && b1 && !a2 && b2 && a.Asked == 2 && a.Offered == 1 && b.Asked == 2 && b.OthersWall == 2,
            $"MVC R2 N3: A offered an end, B none — interleaved, A is never marked and B is: {a1} {b1} {a2} {b2}");
        // N3 a rebuild in the same BuildContext: the second pass does not ask the end left out — the first pass's count keeps the mark
        var c = new GroupTally(); bool c1 = c.Note(MoveStepRules.NoWayOthersWall, false), c2 = c.Note(MoveStepRules.NoWayOthersWall, false);
        Program.Check(c1 && c2 && c.Asked == 2,
            "MVC R2 N3: the count of one build is kept over its rebuilds (nothing clears it per DigOutSteps)");
        // L2: a failure that keeps the plan counts as offered (takes the mark away)
        var d = new GroupTally(); bool d1 = d.Note(MoveStepRules.NoWayOthersWall, false), d2 = d.Note(null, true);
        Program.Check(d1 && !d2, "MVC R2 L2: an end kept on a failure counts as offered — the group mark goes");
        // wiring
        string ms = N(NoProgressTests.Src("AIBrain.MoveScript.cs")), br = N(NoProgressTests.Src("AIBrain.cs")), lp = N(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Loop.cs"))),
            gs = N(NoProgressTests.Src("AIBrain.GatherScript.cs")), ga = N(NoProgressTests.Src("AIBrain.Candidates.Gather.cs"));
        string dw = Code(ms, "internal static TunnelPlan MoveCommonDigWay(");
        int readB = dw.IndexOf("bool have = ctx != null && ctx.Rounds.TryRead(k, out br);", StringComparison.Ordinal), later = dw.IndexOf("if (src == MoveStepRules.RoundFrom.Later)", StringComparison.Ordinal),
            search = dw.IndexOf("try { var rd = MoveOthersRoundOf(server, player, target, true); rp = rd.Plan; rwhy = rd.Why; }", StringComparison.Ordinal);
        Program.Check(readB > 0 && later > readB && search > later && Regex.Matches(dw, @"MoveOthersRoundOf\(").Count == 1
            && dw.Contains("var src = MoveStepRules.DigRoundFrom(ctx?.Batch != null, have);") && dw.Contains("if (src == MoveStepRules.RoundFrom.Build) { rp = br.plan; rwhy = br.why; }")
            && dw.Contains("if (plan == null && ctx != null && ctx.Later.Contains(key)) return null;") && dw.Contains("ctx.Later.Add(key);")
            && !dw.Contains("MoveRoundKept(") && !dw.Contains("AITunnel.Plan("),
            "MVC R2 N1 wiring: MoveCommonDigWay reads the build's own round first, puts the target off when a batch build found none, and searches (the round, once) only with no batch — no keep rule at the read");
        int val = lp.IndexOf("foreach (var step in ValidatePreparation(prepared)) yield return step;", StringComparison.Ordinal), keep = lp.IndexOf("if (MoveRulesGather) MoveCommonKeepRounds(prepared.Context, prepared.Started);", StringComparison.Ordinal);
        string kr = Code(ms, "internal static void MoveCommonKeepRounds(");
        Program.Check(val > 0 && keep > val && lp.IndexOf("\n", val, StringComparison.Ordinal) < keep && keep - lp.IndexOf("\n", val, StringComparison.Ordinal) < 160 && Regex.Matches(lp + ms, @"MoveCommonKeepRounds\(").Count == 2
            && kr.Contains("int2 start = ctx.Batch.Start;") && kr.Contains("ctx.Rounds.MoveOut((k, r) =>") && kr.Contains("_msRounds[MoveRoundKey(r.tile)] = new MoveRound { At = at, From = start, Plan = r.plan, Why = r.why };")
            && Regex.Matches(ms, @"ctx\.Rounds\.MoveOut\(").Count == 1,
            "MVC R2 N2 wiring: the build's closed ways go out to the cache outside only right after ValidatePreparation passed (From = the batch's start), from one place");
        Program.Check(!ms.Contains("_mcGroups") && !ms.Contains("_mcGroupCtx") && ms.Contains("if (ctx.DigOut.Note(tag, offered)) ctx.NoWay[group] = MoveStepRules.NoWayOthersWall; else ctx.NoWay.Remove(group);")
            && br.Contains("public readonly GroupTally DigOut = new GroupTally();") && br.Contains("public readonly HashSet<string> Later = new HashSet<string>(StringComparer.Ordinal);")
            && br.Contains("public readonly BuildRounds<(int2 tile, TunnelPlan plan, string why)> Rounds = new BuildRounds<(int2 tile, TunnelPlan plan, string why)>();"),
            "MVC R2 N3 wiring: the group count is a field of the build (BuildContext.DigOut), no static count shared by the characters");
        Program.Check(gs.Contains("if (MoveRulesGather && MoveCommonLater(key)) return;") && gs.IndexOf("if (MoveRulesGather && MoveCommonLater(key)) return;", StringComparison.Ordinal) < gs.IndexOf("GsRun.DeadOres[key] = Time.realtimeSinceStartup + 120f;", StringComparison.Ordinal)
            && ga.Contains("if (AIBrain.MoveRulesGather && plan != null && plan.Open) {") && ga.Contains("lItem.Add(new AICandidate { kind = \"pickup\", key = $\"goto:{t.x},{t.y}\"")   /* crossfill 검수 I1 */
            && ga.IndexOf("if (AIBrain.MoveRulesGather && plan != null && plan.Open)", StringComparison.Ordinal) is int pk && pk > 0 && pk < ga.IndexOf("if (plan == null || plan.Open || BreaksBesideOpenWay(server, player, t, plan)) continue;", StringComparison.Ordinal)   /* crossfill 검수 I1 · crossfill2: Open */,
            "MVC R2 N1 · L1 wiring: a target put off is no dead ore; a walled-in item whose way round has no wall is offered as a pickup before the dig line's 'open route' drop");
    }

    // 진단 한 줄 (HEAD 결정 2026-11-16): a gather build's end says its NoWay (othersWall / blocked apart), Later and digout counts and
    // frames — once a second at most per character, only when the counts changed; nothing with movecommon off
    static void NoWayDiag()
    {
        var nw = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["dig:1,2"] = MoveStepRules.NoWayOthersWall, ["dig:3,4"] = MoveStepRules.NoWayOthersWall, ["dig:5,6"] = MoveStepRules.NoWayBlocked
        };
        string k1 = MoveNoWayLine.Key(nw, 3), l1 = MoveNoWayLine.Line(k1, 14);
        nw[MoveStepRules.NoWayDigOut] = MoveStepRules.NoWayOthersWall;
        string k2 = MoveNoWayLine.Key(nw, 0), k0 = MoveNoWayLine.Key(new Dictionary<string, string>(), 0), kn = MoveNoWayLine.Key(null, 1);
        Program.Check(l1 == "SCRIPT gather noway: others=2 blocked=1 later=3 digout=no frames=14 area=gather"
            && k2 == "others=2 blocked=1 later=0 digout=yes" && k0 == "others=0 blocked=0 later=0 digout=no" && kn == "others=0 blocked=0 later=1 digout=no",
            $"MVC 진단 1: the line counts the marks apart (othersWall / blocked; the digout group key is the yes / no, not a target), the put-off targets and the frames: '{l1}' / {k2} / {k0} / {kn}");
        // the gate: the first build said, the same counts never again, a change said at once only a second after the last line
        var g = new NoWayLineGate();
        bool a0 = g.Due("A", k0, 10f), a1 = g.Due("A", k0, 20f), a2 = g.Due("A", k1, 10.5f), a3 = g.Due("A", k1, 11.2f), a4 = g.Due("A", k1, 30f),
            b0 = g.Due("B", k1, 11.3f), a5 = g.Due("A", k2, 11.4f), a6 = g.Due("A", k2, 12.3f), nul = g.Due(null, k0, 0f);
        Program.Check(a0 && !a1 && !a2 && a3 && !a4 && b0 && !a5 && a6 && nul,
            $"MVC 진단 2: per character — the first said, the same counts not again, a change within 1 s waits for the first build after it (still different), another character apart: {a0} {a1} {a2} {a3} {a4} {b0} {a5} {a6} {nul}");
        // no flood: a build every 0.1 s for 60 s whose counts change every build — at most one line a second
        var gf = new NoWayLineGate(); int said = 0; float last = -10f; bool gap = true;
        for (int i = 0; i < 600; i++)
        {
            float t = i * 0.1f;
            if (gf.Due("A", MoveNoWayLine.Key(null, i % 2), t)) { said++; if (t - last < MoveNoWayLine.MinSeconds - 1e-4f) gap = false; last = t; }
        }
        Program.Check(said <= 61 && said >= 50 && gap, $"MVC 진단 3: counts changing every 0.1 s for 60 s — {said} lines, never two within {MoveNoWayLine.MinSeconds:F0} s");
        // wiring: one guarded statement at the gather build's end, the gate before the one log
        string ms = N(NoProgressTests.Src("AIBrain.MoveScript.cs")), lp = N(NoProgressTests.Src("AIBrain.Loop.cs"));
        const string call = "if (MoveRulesGather) MoveCommonNoWayLine(prepared.Context, prepared.Frames);";
        string cp = Code(lp, "private static IEnumerable<int> CompletePreparationSteps(");
        int at = cp.IndexOf(call, StringComparison.Ordinal);
        string fn = Code(ms, "internal static void MoveCommonNoWayLine(");
        Program.Check(at > cp.IndexOf("_prepParts.Clear();", StringComparison.Ordinal) && at < cp.IndexOf("if (prefetch && (", StringComparison.Ordinal) && at < cp.IndexOf("StepScriptPickSafe(", StringComparison.Ordinal)
            && Regex.Matches(lp + ms, @"MoveCommonNoWayLine\(").Count == 2
            && fn.Contains("string key = MoveNoWayLine.Key(ctx.NoWay, ctx.Later.Count);")
            && fn.Contains("if (_mcNoWayGate.Due(AIAgent.Cur?.Id, key, Time.realtimeSinceStartup)) AIPlayerSpikeMod.Log(MoveNoWayLine.Line(key, frames));")
            && Regex.Matches(ms, @"MoveNoWayLine\.Line\(").Count == 1,
            "MVC 진단 4 wiring: one statement behind MoveRulesGather at the gather build's end (before the prefetch check and the script's pick, so every finished build is seen), the gate before the one log");
        // off: MoveRulesGather holds only with movescript, movecommon and the gather script in charge — off: no line, the gate untouched
        int on = 0;
        foreach (bool s in new[] { false, true }) foreach (bool c in new[] { false, true }) foreach (bool gi in new[] { false, true })
                    if (MoveStepRules.RulesWalk(false, s, c, gi)) on++;
        Program.Check(on == 1 && ms.Contains("internal static bool MoveRulesGather => MoveStepRules.RulesWalk(false, AITestSwitches.MoveScript, AITestSwitches.MoveCommon, GatherScriptInCharge);"),
            "MVC 진단 5 off = as before: the line's gate MoveRulesGather holds only with movescript, movecommon and the gather script in charge — off: the statement does nothing (no line, the gate untouched)");
    }

    // 5 off = as before
    static void OffAsBefore()
    {
        int bad = 0;
        foreach (bool m in new[] { false, true }) foreach (bool s in new[] { false, true }) foreach (bool g in new[] { false, true })
                if (MoveStepRules.RulesWalk(m, s, false, g) != m || MoveStepRules.RulesWalk(m, false, true, g) != m || MoveStepRules.RulesWalk(false, s, false, g)) bad++;
        Program.Check(bad == 0, $"MVC 5 off = as before: with movecommon off, or movescript off, the predicate is MoveScriptInCharge and its gather part false — every gate as before ({bad})");
        Program.Check(MoveStepRules.OthersAllowFor(true, (5, 6)) == (5, 6),
            "MVC 5 off = as before: while the move rules are in charge their one allowed tile is as it was");
        string ms = N(NoProgressTests.Src("AIBrain.MoveScript.cs"));
        string ro = Code(ms, "private static MoveRound MoveOthersRoundOf(");
        Program.Check(ms.Contains("var rd = MoveOthersRoundOf(server, player, c.tile, r.BandWalls > 0);")
            && ms.Contains("private static string MoveRoundKey(int2 tile) => (AIAgent.Cur.Id ?? \"\") + \"|\" + tile.x + \",\" + tile.y;")
            && ms.Contains("=> rd != null && MoveStepRules.RoundKept(rd.Plan != null, now - rd.At, math.cmax(math.abs(rd.From - me)), rd.Plan != null ? rd.Plan.path.Count : 0, math.distance((float2)me, (float2)tile), planCKeep);")
            && ro.Contains("private static MoveRound MoveOthersRoundOf(World server, Entity player, int2 tile, bool planCKeep = false)")
            && ro.Contains("string key = MoveRoundKey(tile);") && ro.Contains("bool keep = _msRounds.TryGetValue(key, out var rd) && MoveRoundKept(rd, now, me, tile, planCKeep);")
            && ro.Contains("using (AIFrameProf.S(\"move.round\")) rp = AITunnel.Plan(server, player, tile, out rwhy, -1, false, false, false, false, close);")
            && ro.Contains("var close = MoveRoundCloser(server, player);") && ro.Contains("if (_msRounds.Count > 64) MoveRoundsClear();") && ro.Contains("return rd;"),
            "MVC 5 off = as before: the move rules' round with someone else's walls closed keeps its key, search and keep rule (MoveStepRules.RoundKept with planCKeep false: MVC R1 grid) — MoveOthersRound reads it with the default");
    }
}
