// NPF: the cause-by-cause fixes of the 2026-11-11 live run 07:19 (반복오류 B, C, D, E, A, F; work note
// 2026-11-11-반복오류-진단.md). Each scene is rebuilt from the run's own values (positions, keys, goal texts).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class NoProgressFixTests
{
    public static void Run()
    {
        B();
        C();
        E();
        A();
        F();
    }

    // F (t366~): goal 탐험 (목표 세대 28) while run 24, chosen under "ore:CopperOre@11,-13(으)로 가기" (목표 세대 27), goes on.
    static void F()
    {
        string same = AIExecLabel.Head(27, "ore:CopperOre@11,-13(으)로 가기", 24, 27, "ore:CopperOre@11,-13(으)로 가기");
        Program.Check(same == "[현재 목표 ore:CopperOre@11,-13(으)로 가기, 목표 세대 27, 실행 24]", "F: a run of the goal that holds keeps its head: " + same);
        string kept = AIExecLabel.Head(27, "ore:CopperOre@11,-13(으)로 가기", 24, 28, "탐험");
        Program.Check(kept.StartsWith("[현재 목표 탐험, 목표 세대 28") && !kept.Contains("[이전 목표") && kept.Contains("실행 24은(는) 앞 목표 'ore:CopperOre@11,-13(으)로 가기'(목표 세대 27) 때 시작해 이어지는 중]"),
            "F: after the goal changed, the head names the goal that holds now and says the run was started under the earlier one (was '[이전 목표 ore:…, 목표 세대 27, 실행 24]'): " + kept);
        var active = new[] { new ActiveObsEntry("blocked", "경로 막힘") };
        var previous = new ExecutionObsFact("", "", "", false, 28, "", 0, 0, 28, 27, "ore:CopperOre@11,-13(으)로 가기", 24, "이동", active);
        var current = new ExecutionObsFact("", "", "", false, 28, "", 0, 0, 28, 28, "탐험", 25, "탐험", active);
        Program.Check(AIReportObs.ExecutionField(previous, LifeObsFact.Empty, s => s)
                == "\"execution_observation\":\"앞 목표 'ore:CopperOre@11,-13(으)로 가기'에서 이어 실행 중: 경로 막힘\","
            && AIReportObs.ExecutionField(current, LifeObsFact.Empty, s => s)
                == "\"execution_observation\":\"실행 중 관측: 경로 막힘\",",
            "F: the upper observation distinguishes a carried run from one started under the current goal");
        string loop = Src("AIBrain.Loop.cs"), report = Src("AIPlanReport.cs"), fz = Src("Core/AIReportFourZone.cs");
        Program.Check(loop.Contains("AIExecLabel.Head(S.ExecutionGoalRevision, S.ExecutionGoalRef != null ? S.ExecutionGoalRef.Text : \"\", S.ExecutionRun, AIGoals.GoalRevision, AIGoals.Goal.Text)")
            && loop.Contains("activeGoalRev = running.ObservationGoalRevision;"),
            "F wiring: status and upper execution keep the goal under which the skill started");
        Program.Check(fz.Contains("AIReportObs.SplitExecution(execObs, lifeObs, out string finishedExec, out activeExecText)") && !report.Contains("현재 실행의 원래 목표 '{"),
            "F wiring: the 4-zone report renders execution_observation and state.work.execution via AIReportObs.SplitExecution");
    }

    // A (t210-334, 366-568): the explore goal inside the base, closed by walls on every side; exits offered by bearing.
    static void A()
    {
        // a 5x5 room (0..4), walls around it all observed
        var map = new Dictionary<(int, int), int>();
        for (int x = -1; x <= 5; x++) for (int y = -1; y <= 5; y++) map[(x, y)] = x >= 0 && x <= 4 && y >= 0 && y <= 4 ? 1 : 0;
        Func<AITravelRules.Cell, int> state = c => map.TryGetValue((c.X, c.Y), out int v) ? v : -1;
        Program.Check(AITravelRules.ClosedByWalk(new AITravelRules.Cell(2, 2), state, AITravelRules.ClosedMaxCells, out int cells) && cells == 25, $"A: a room whose walls were all seen is closed on foot ({cells} cells reached)");
        map[(5, 2)] = 1;   // a gap in the east wall; beyond it nothing was observed
        Program.Check(!AITravelRules.ClosedByWalk(new AITravelRules.Cell(2, 2), state, AITravelRules.ClosedMaxCells, out _), "A: a gap that leads to cells never observed: not closed (a walk shows something new)");
        map[(6, 2)] = 0; map[(5, 1)] = 0; map[(5, 3)] = 0; map[(6, 1)] = 0; map[(6, 3)] = 0;
        Program.Check(AITravelRules.ClosedByWalk(new AITravelRules.Cell(2, 2), state, AITravelRules.ClosedMaxCells, out cells) && cells == 26, "A: the gap seen to its end (a one-cell alcove) is closed again");
        Program.Check(!AITravelRules.ClosedByWalk(new AITravelRules.Cell(2, 2), state, 10, out _), "A: a space larger than the limit is not called closed");
        Program.Check(!AITravelRules.ClosedByWalk(new AITravelRules.Cell(-1, -1), state, 100, out _), "A: from a cell at the edge of what was observed it is not closed");
        Program.Check(AITravelRules.ClosedText(40).Contains("걸어서는 새로 볼 곳이 없음") && AITravelRules.ClosedText(40).Contains("40칸"), "A: the fact on the dig-out choice: " + AITravelRules.ClosedText(40));

        // exits: the live run's '공간 8' — 북 1번 감, 서 1번 감, 남서 미탐색, 남동(들어온 길) 1번 감
        var order = AITravelRules.ExitOrder(new List<(int, bool)> { (1, false), (1, false), (0, false), (1, true) });
        Program.Check(string.Join(",", order) == "2,0,1,3", "A: the never-taken exit first, the way in last, equal counts in the map's order: " + string.Join(",", order));
        order = AITravelRules.ExitOrder(new List<(int, bool)> { (67, false), (6, false), (1, false), (0, false) });
        Program.Check(string.Join(",", order) == "3,2,1,0", "A: the most taken exit last: " + string.Join(",", order));
        Program.Check(AITravelRules.ExitOrder(new List<(int, bool)>()).Length == 0 && string.Join(",", AITravelRules.ExitOrder(new List<(int, bool)> { (0, false), (0, false), (0, false) })) == "0,1,2", "A: no records: the map's order as before");

        string travel = Src("AITravel.cs"), explore = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Candidates.Explore.cs"));
        // 탐험 지도 판정 2026-11-11: the three go through JudgedOrder — OrderExits first, then (exploration goals only) the exits that lead to new ground in front
        Program.Check(travel.Contains("var ordered = JudgedOrder(at, area, null);") && travel.Contains("foreach (var e in AITravel.JudgedOrder(_at, asked, x => _askedArea == _visitArea && IsEntrance(map, x)))") && travel.Contains("foreach (var e in AITravel.JudgedOrder(here, area, x => IsEntrance(map, x)))")
            && travel.Contains("var exits = OrderExits(area.Exits, entrance);") && travel.Contains("if (!JudgeExits) return exits;"),
            "A wiring: the start choices, the asked exits and the restarts of a space are ordered by visits (the way in last)");
        // 검수 1 고칠 것 2: "no walk shows anything new" alone offers nothing (it is the ordinary state); the watch does
        int why0 = explore.IndexOf("string digOutWhy = AIBrain.DigOutWanted ?", StringComparison.Ordinal), steps0 = explore.IndexOf("foreach (var step in DigOutSteps(digOutTargetWhy, digOutWhy != null)) yield return step;", StringComparison.Ordinal);
        string between = why0 > 0 && steps0 > why0 ? explore.Substring(why0, steps0 - why0) : "";
        Program.Check(between.Contains("if (digOutWhy != null)") && between.Contains("digOutWhy += \"; \" + AITravelRules.ClosedText(closedCells)") && !between.Contains("digOutWhy = AITravelRules.ClosedText") && !between.Contains("GoalKind.Gather") && explore.Contains("digOut = true"),
            "A wiring: the dig-out choices are built only while the watch wants them; the closed-space fact is added to their reason, it does not offer them");
        Program.Check(explore.Contains("tries >= AINoProgress.DigOutPlanTries"), "A wiring: the route plans spent on dig-out ends per build are bounded");
        // C: the build's hold step as the rule the brain calls (the list a build would have at (0.70,0.38))
        var mem = new InstantDoneMemory(); mem.Note("dig:0,0", 0.7f, 0.38f, 955f);
        var build = new List<string> { "follow:1", "dig:0,0", "eat:Mushroom", "dig:4,-1", "continue|dig:0,0" };
        var heldNow = mem.Hold(build, c => c.StartsWith("dig:"), c => c, 0.7f, 0.38f, 955.4f);
        Program.Check(heldNow.Count == 1 && heldNow[0] == "dig:0,0" && string.Join(" ", build) == "follow:1 eat:Mushroom dig:4,-1 continue|dig:0,0", "C: the build's hold step takes exactly the walk that just ended at once out of the list (other walks and 'continue' stay): " + string.Join(" ", build));
        var later = new List<string> { "dig:0,0" };
        Program.Check(mem.Hold(later, c => true, c => c, 0.7f, 0.38f, 955f + InstantDoneMemory.HoldSeconds + 1f).Count == 0 && later.Count == 1, "C: after HoldSeconds the list is left as it is");
        string npSrc = Src("AIBrain.NoProgress.cs");
        Program.Check(npSrc.Contains("foreach (var c in m.Hold(candidates, c => c.kind == \"dig\", c => c.key, pos.x, pos.z, now))"), "C wiring: the brain's hold step is that rule");
    }

    // E (t334-364): step "goto ore:CopperOre@11,-13", the ore inside the wall: no walkable tile on its four sides, so the
    // step had no choice ('둘레에 아는 걸을 수 있는 칸 없음'), then explored.
    static void E()
    {
        const float oreArrive = 1.5f;   // AIPlaceGoal.Resolve: ore / tile / water places
        Program.Check(AIPlaces.DigInOffered(0, true, oreArrive), "E: a goto to an ore with no stand tile around it gets the dig walk to the ore's own tile (was: no choice)");
        Program.Check(!AIPlaces.DigInOffered(1, true, oreArrive) && !AIPlaces.DigInOffered(3, false, 0f), "E: a place with a stand tile keeps its stand walk");
        Program.Check(AIPlaces.ArrivedAt(AIPlaces.TunnelArrive, oreArrive, float.MaxValue), "E: where the dig walk ends (1.2 tiles from the tile) the goto is 'there' (1.5): it is not offered again");
        Program.Check(!AIPlaces.DigInOffered(0, true, AIPlaces.StandArrive), "E: a goto whose arrive distance the dig walk cannot reach (0.7: base, core) is not given one that would end short");
        Program.Check(AIPlaces.DigInOffered(0, false, 0f), "E: a place step's walk toward its tile (in its area long before 1.2 tiles) gets it too");
        string text = AIPlaces.DigInText("광석 CopperOre (11,-13)", "목표 — 그곳으로 가기", 18.4f, 21, 3, "벽 3개(WallDirtBlock 3)", 14.2f, "", 11, -13);
        Program.Check(text == "광석 CopperOre (11,-13)(으)로 파들어가기 — 목표 — 그곳으로 가기. 둘레(네 옆 칸)에 설 수 있는 칸이 없어 벽을 파며 다가감. 여기서 18칸. 아는 길 21칸, 부술 벽 3개(WallDirtBlock 3), 예상 약 14초. (11,-13)에서 1.2칸 안에 들면 끝.", "E: the choice's words: " + text);
        Program.Check(AIPlaces.NoStandNoWayText("물 (3,4)", "길 없음").Contains("둘레에 아는 걸을 수 있는 칸 없음") && AIPlaces.NoStandNoWayText("물 (3,4)", "길 없음").Contains("파서 다가갈 길도 없음(길 없음)"), "E: with no dig route either, both facts are the reason");
        string places = Src("AIPlaces.cs");
        int go = places.IndexOf("private static void Go(World server, Entity player, string curKey, PlaceTarget t,", StringComparison.Ordinal);
        string goBody = go > 0 ? places.Substring(go, Math.Min(3200, places.Length - go)) : "";
        Program.Check(goBody.Contains("bool isGoto = AIBrain.Goal.kind == GoalKind.Goto;") && goBody.Contains("AIPlaces.DigInOffered(0, isGoto, t.ArriveR)") && goBody.Contains("AIBrain.PlanC(server, player, t.Center, out dwhy)") && goBody.Contains("kind = \"dig\", key = dk, tile = t.Center, digWall = false"),
            "E wiring: the walk to a place (ore, tile, water, the nearest tile of a shape, WalkTo) digs toward the place's tile when it has no stand");
    }

    // C (t955-1094): goal "CopperWorkbench을(를) base에 놓기", the character at (0.698,0.376), the stand (0,0): 0.79 tiles.
    // "기지 (0,0)(으)로 가기 … (0,0)에 서면 끝" (dig:0,0) chosen 343 times, each '목표 (0,0) 도착 · 벽 0개 뚫음' after 0.0 s.
    static void C()
    {
        float d = (float)Math.Sqrt(0.698078871 * 0.698078871 + 0.376481354 * 0.376481354);
        Program.Check(d > AIPlaces.StandArrive && !AIPlaces.ArrivedAt(d, AIPlaces.StandArrive, d), $"C: at {d:F2} tiles from the stand the place goal is not 'there' (the walk is offered)");
        Program.Check(AIPlaces.WalkEndsUnarrived(d, AIPlaces.StandArrive, AIPlaces.TunnelArrive), "C: with the dig walk's own 1.2 tiles the walk ended before it moved while the goal still said 'not there' (the loop)");
        bool never = true;
        for (float x = 0f; x <= 3f; x += 0.01f) never &= !AIPlaces.WalkEndsUnarrived(x, AIPlaces.StandArrive, AIPlaces.WalkArrive(AIPlaces.StandWalkArrive));
        Program.Check(never && AIPlaces.WalkArrive(AIPlaces.StandWalkArrive) == AIPlaces.StandArrive && AIPlaces.WalkArrive(0f) == AIPlaces.TunnelArrive && AIPlaces.TunnelArrive == 1.2f,
            "C: a stand walk ends by the distance it is offered by — at no distance is it both offered and already arrived; other dig targets keep 1.2");

        // the walk that ends at once is not offered again from the same spot
        var m = new InstantDoneMemory();
        Program.Check(!m.Held("dig:0,0", 0.7f, 0.38f, 955f), "C: nothing is held before a walk ended at once");
        m.Note("dig:0,0", 0.7f, 0.38f, 955f);
        Program.Check(m.Held("dig:0,0", 0.7f, 0.38f, 955.4f) && m.Held("dig:0,0", 0.8f, 0.3f, 960f), "C: the walk that ended at once is not offered again while the character stands there");
        Program.Check(!m.Held("dig:4,-1", 0.7f, 0.38f, 955.4f), "C: another walk is offered");
        Program.Check(!m.Held("dig:0,0", 1.2f, 0.38f, 955.4f) && !m.Held("dig:0,0", 0.7f, 0.38f, 955f + InstantDoneMemory.HoldSeconds + 0.1f), "C: after moving away, or after HoldSeconds, it is offered again");
        m.Note("dig:0,0", 0.7f, 0.38f, 990f);
        int twice = m.Count; m.Note("dig:3,3", 5f, 5f, 991f);
        Program.Check(twice == 2 && m.Count == 1, "C: the count goes on for the same walk on the same spot only");
        Program.Check(InstantDoneMemory.Fact("dig:0,0", 0.79f).Contains("'도착'으로 끝남") && InstantDoneMemory.Fact("dig:0,0", 0.79f).Contains("0.8칸"), "C: the fact for the upper LLM's events: " + InstantDoneMemory.Fact("dig:0,0", 0.79f));

        string approach = Src("AIApproach.cs"), actions = Src("AIActions.cs"), tunnel = Src("AITunnelSkill.cs"), aibase = Src("AIBase.cs"), brain = Src("AIBrain.cs"), loop = Src("AIBrain.Loop.cs");
        Program.Check(approach.Contains("digArrive = AIPlaces.StandWalkArrive"), "C wiring: every walk-to-a-stand choice (AIApproach.WalkCandidate) carries the stand arrival distance");
        Program.Check(actions.Contains("Arrive = c.digArrive"), "C wiring: the choice's arrival distance reaches the walk (TunnelSkill.Arrive)");
        int done = tunnel.IndexOf("private bool TargetDone(", StringComparison.Ordinal), next = tunnel.IndexOf("private bool NextStep(", StringComparison.Ordinal);
        string doneBody = done > 0 && next > done ? tunnel.Substring(done, next - done) : "";
        Program.Check(doneBody.Contains("<= ArriveTiles") && !doneBody.Contains("<= 1.2f") && tunnel.Contains("private float ArriveTiles => AIPlaces.WalkArrive(Arrive);"), "C wiring: the walk's 'arrived' is the choice's distance (was a fixed 1.2 tiles)");
        int sites = 0;
        foreach (var f in new[] { "AIBase.cs", "AIBrain.Prep.cs", "AICook.cs", "AICraft.cs", "AIFarm.cs", "AIInventory.cs", "AIMaintenance.cs", "AIMaintenance.Salvage.cs", "AIPlaces.cs", "AISmelt.cs" })
        {
            string t = Src(f); int at = 0;
            while ((at = t.IndexOf("AIApproach.WalkCandidate(", at, StringComparison.Ordinal)) >= 0) { sites++; at++; }
        }
        Program.Check(sites == 15, $"C wiring: the walk-to-a-stand choices include the salvage station and base boundary via AIApproach.WalkCandidate (found {sites})");
        Program.Check(aibase.Contains("objects.Contains(t) && !AIEdge.IsWalkDoorTile(t)"), "C wiring: a tile an object stands on is not chosen as the base stand");
        Program.Check(brain.Contains("InstantDoneNote(s, now);") && loop.Contains("candidates = InstantDoneHold(server, player, candidates);") && tunnel.Contains("if (_steps == 0) { ArrivedAtStart = true;"), "C wiring: a walk ended in its Start is noted and held in the next builds");

        // Multi-key instant-done hold: alternating keys stay held together for HoldSeconds without overwriting each other
        var multi = new InstantDoneMemory();
        multi.Note("dig:55,84", 55f, 85f, 100f);
        multi.Note("dig:55,86", 55f, 85f, 100.5f);
        Program.Check(multi.Held("dig:55,84", 55f, 85f, 101f) && multi.Held("dig:55,86", 55f, 85f, 101f)
            && !multi.Held("dig:55,84", 56f, 85f, 101f) && !multi.Held("dig:55,86", 56f, 85f, 101f)
            && !multi.Held("dig:55,84", 55f, 85f, 130.1f) && multi.Held("dig:55,86", 55f, 85f, 130.1f)
            && !multi.Held("dig:55,86", 55f, 85f, 130.6f),
            "C multi-key: alternating dig:55,84 and dig:55,86 both stay held for 30s, release on move or expiry");

        // BigRoot digWall (DigOutSteps-scoped, MAF-8), TargetDone wall/root guard, and DigStale trapped-escape wiring (MAF-6)
        var exploreTree = RoslynRules.Parse("AIBrain.Candidates.Explore.cs");
        var tunnelTree = RoslynRules.Parse("AITunnelSkill.cs");
        var actionsTree = RoslynRules.Parse("AIActions.cs");
        var digOutSteps = RoslynRules.FindMethod(exploreTree, "DigOutSteps");
        var targetDone = RoslynRules.FindMethod(tunnelTree, "TargetDone");
        var digStale = RoslynRules.FindMethod(actionsTree, "DigStale");
        Program.Check(digOutSteps != null
            && RoslynRules.HasMemberAccess(digOutSteps, ".HasRoot") && RoslynRules.HasMemberAccess(digOutSteps, "AIMapWhy.Root")
            && digOutSteps.ToFullString().Contains("bool digWall = isWall || isRoot;")
            && RoslynRules.HasMemberAccess(targetDone, ".HasRoot") && RoslynRules.HasMemberAccess(targetDone, ".walls")
            && RoslynRules.HasMemberAccess(digStale, ".HasRoot")
            && RoslynRules.HasCall(digStale, "MoveTrappedEdgeKey")
            && RoslynRules.HasCall(digStale, "DigStaleReason"),
            "C root wiring (MAF-6/8): DigOutSteps marks big roots with digWall = isWall || isRoot, TargetDone guards walls and roots, DigStale accepts big roots and trapped escape");

        // MAF-6 unit check: DigStaleReason rejects protected wall/root/placed wall normally, allows trapped escape
        Program.Check(
            AIBaseGuard.DigStaleReason(false, false, false, false, false, false, false) != null
            && AIBaseGuard.DigStaleReason(false, true, false, false, true, false, false) != null
            && AIBaseGuard.DigStaleReason(false, true, false, false, true, true, false) == null
            && AIBaseGuard.DigStaleReason(true, false, false, true, false, false, false) != null
            && AIBaseGuard.DigStaleReason(true, false, false, true, false, true, false) == null
            && AIBaseGuard.DigStaleReason(true, false, true, false, false, false, false) != null
            && AIBaseGuard.DigStaleReason(true, false, true, false, false, false, true) == null,
            "C DigStale trapped escape (MAF-6): normal protected root/wall/placed wall rejected; trapped escape allowed");

        // Blind-dig empty arrived/stale end filters + DigOutSteps pre-tries placement & cache invalidation
        Program.Check(
            MoveBlindRules.IsAlreadyArrivedEmptyEnd(false, 1.2f, AIPlaces.TunnelArrive)
            && MoveBlindRules.IsAlreadyArrivedEmptyEnd(false, 0.4f, AIPlaces.TunnelArrive)
            && !MoveBlindRules.IsAlreadyArrivedEmptyEnd(false, 1.21f, AIPlaces.TunnelArrive)
            && !MoveBlindRules.IsAlreadyArrivedEmptyEnd(true, 0.4f, AIPlaces.TunnelArrive),
            "C blind empty arrived filter: rejects non-wall ends within arrive radius, keeps wall/root and farther ends");
        Program.Check(
            MoveBlindRules.IsStaleKnownFrontierEnd(false, false, false)
            && !MoveBlindRules.IsStaleKnownFrontierEnd(false, false, true)
            && !MoveBlindRules.IsStaleKnownFrontierEnd(true, false, false)
            && !MoveBlindRules.IsStaleKnownFrontierEnd(false, true, false),
            "C blind stale frontier filter: rejects only non-deep empty ends with no unseen neighbor");
        string digOutSrc = digOutSteps.ToFullString();
        int arrivedIdx = digOutSrc.IndexOf("MoveBlindRules.IsAlreadyArrivedEmptyEnd(", StringComparison.Ordinal);
        int staleIdx = digOutSrc.IndexOf("MoveBlindRules.IsStaleKnownFrontierEnd(", StringComparison.Ordinal);
        int unseenIdx = digOutSrc.IndexOf("AIInventory.HasUnseenCardinalNeighbor(", StringComparison.Ordinal);
        int triesIncIdx = digOutSrc.IndexOf("tries++; bq.Planned();", StringComparison.Ordinal);
        var staleInvalidIf = digOutSteps.DescendantNodes().OfType<IfStatementSyntax>()
            .FirstOrDefault(i => RoslynRules.HasIdentifier(i.Condition, "staleSkipped"));
        string staleBody = staleInvalidIf != null ? staleInvalidIf.Statement.ToFullString() : "";
        Program.Check(arrivedIdx > 0 && staleIdx > arrivedIdx && unseenIdx > arrivedIdx && triesIncIdx > staleIdx
            && staleInvalidIf != null
            && staleBody.Contains("st._frontier = null;")
            && staleBody.Contains("st._frontierAt = -99f;")
            && staleBody.Contains("MoveBlindRules.ShouldSetFrontierPending(")
            && staleBody.Contains("st._fPending = true;")
            && staleBody.Contains("st._blindPending = true;"),
            "C DigOutSteps wiring: empty arrived and stale frontier filters run before tries++/Planned and all-stale branch invalidates cache and syncs _fPending/_blindPending");

        // InstantDoneMemory target arrival radius union + per-member AIBrain.Reset removal
        var mr = new InstantDoneMemory();
        mr.Note("dig:0,0", 1.1f, 0f, 100f, targetX: 0f, targetY: 0f, arriveTiles: 1.2f);
        Program.Check(mr.Held("dig:0,0", 0.4f, 0f, 101f)
            && mr.Held("dig:0,0", 1.3f, 0f, 101f)
            && !mr.Held("dig:0,0", 1.5f, 0f, 101f)
            && !mr.Held("dig:0,0", 0.4f, 0f, 100f + InstantDoneMemory.HoldSeconds + 0.1f),
            "C InstantDoneMemory radius: stays held inside start box (0.3) or target arrive radius (1.2), releases when outside both or expired");
        string npNoProg = Src("AIBrain.NoProgress.cs");
        var brainReset = RoslynRules.FindMethod(RoslynRules.Parse("AIBrain.cs"), "Reset");
        string resetSrc = brainReset != null ? brainReset.ToFullString() : "";
        Program.Check(tunnel.Contains("internal float EffectiveArriveTiles => ArriveTiles;")
            && npNoProg.Contains("m.Note(s.Key, t.ArrivedAtStartPos.x, t.ArrivedAtStartPos.z, now, t.Target.x, t.Target.y, t.EffectiveArriveTiles);")
            && resetSrc.Contains("_npInstant.Remove(AIAgent.Cur.Id ?? \"\");")
            && !resetSrc.Contains("_npInstant.Clear()"),
            "C InstantDoneMemory wiring: TunnelSkill exposes EffectiveArriveTiles, InstantDoneNote passes target+arrive, AIBrain.Reset removes only current member from _npInstant");
    }

    static string Src(string name) => NoProgressTests.Src(name);

    static FieldChoice Group(string product, bool progress = false)
        => AIFieldChoices.Describe("gather_group", "gather:mine:4,-2|mine:5,-2", false, false, null, new List<string> { product }, "", progress, false, p => false);

    // B (t1267-1674): goal "기지 상자에 WallDirtBlock 보관 chest:3,0"; the choices c9-c12 were dirt-wall groups ending
    // "(주요 목표 WallDirtBlock 나옴)", c13 the list's open with "목표 품목 WallDirtBlock 보이는 대상 포함".
    static void B()
    {
        Program.Check(AIFieldChoices.GoalItemGathered(GoalKind.Gather) && AIFieldChoices.GoalItemGathered(GoalKind.Craft), "B: a gather / craft step is completed by having its item");
        bool none = true;
        foreach (var k in new[] { GoalKind.Store, GoalKind.Take, GoalKind.Drop, GoalKind.Give, GoalKind.Equip, GoalKind.Unequip, GoalKind.Hold, GoalKind.Place, GoalKind.Maintenance, GoalKind.Smelt, GoalKind.Farm, GoalKind.Cook, GoalKind.Goto, GoalKind.Explore })
            none &= !AIFieldChoices.GoalItemGathered(k) && AIFieldChoices.GoalItemFor(k, "WallDirtBlock") == "";
        Program.Check(none, "B: store, take, drop, give, equip, unequip, hold, place, maintain, smelt, farm, cook steps are not completed by gathering their item");

        var store = new FieldGoal { kind = GoalKind.Store, item = "WallDirtBlock" };
        store.hiddenVisible.Add("WallDirtBlock");
        var list = new List<FieldChoice>
        {
            Group("WallDirtBlock"),
            new FieldChoice { kind = "store", key = "store:WallDirtBlock:chest:3,4", progress = true },
            new FieldChoice { kind = "inventory", key = "inventory:store:12", progress = true },
        };
        string removed = AIFieldChoices.Refine(list, store);
        Program.Check(list[0].removed && removed.Contains("목표와 무관한 채집 gather_group"), "B: under the store step the dirt-wall group is not kept for the step's item: " + removed);
        Program.Check(!list[1].removed && !list[2].removed, "B: the store step's ways (the direct store and inventory rows) stay");
        Program.Check(AIFieldChoices.HiddenGoal(store).Count == 0, "B: an observed dirt wall is no goal target of the store step");

        var gather = new FieldGoal { kind = GoalKind.Gather, item = "WallDirtBlock" }; gather.wanted.Add("WallDirtBlock");
        var gl = new List<FieldChoice> { Group("WallDirtBlock") };
        AIFieldChoices.Refine(gl, gather);
        Program.Check(!gl[0].removed, "B: a gather step still keeps the gathering of its item");

        var smelt = new FieldGoal { kind = GoalKind.Smelt, item = "CopperBar" }; smelt.wanted.Add("CopperOre");
        var sl = new List<FieldChoice> { Group("CopperOre"), Group("CopperBar"), Group("WallDirtBlock") };
        AIFieldChoices.Refine(sl, smelt);
        Program.Check(!sl[0].removed && sl[1].removed && sl[2].removed, "B: a smelt put short of ore keeps the ore as its material (the intended gathering); the step's own item and other walls are not gathered for it");

        var place = new FieldGoal { kind = GoalKind.Place, item = "WallDirtBlock" };
        var pl = new List<FieldChoice> { Group("WallDirtBlock"), Group("WallDirtBlock", progress: true) };
        AIFieldChoices.Refine(pl, place);
        Program.Check(pl[0].removed && !pl[1].removed, "B: a place step does not gather its block; a choice the builder marked as the goal's step stays");

        var extra = new FieldGoal { kind = GoalKind.Store, item = "WallDirtBlock" }; extra.extra.Add(("Wood", 3, 10));
        var el = new List<FieldChoice> { Group("Wood"), Group("WallDirtBlock") };
        AIFieldChoices.Refine(el, extra);
        Program.Check(!el[0].removed && el[1].removed, "B: an unfilled secondary goal's gathering stays under a store step");

        // the store step's way before any gathering that is still offered
        var order = new List<string> { "follow", "eat", "gather_group:Wood", "store:Wood", "continue", "explore", "mine:Wood", "inventory:store:12" };
        int moved = AIFieldChoices.WayBeforeGather(order, c => c.StartsWith("store") || c.StartsWith("take") || c.StartsWith("inventory"), c => c.StartsWith("gather_group") || c.StartsWith("mine"));
        Program.Check(moved == 2 && string.Join(" ", order) == "follow eat store:Wood continue explore inventory:store:12 gather_group:Wood mine:Wood", "B: the store step's direct rows come before the gathering: " + string.Join(" ", order));
        var noWay = new List<string> { "gather_group:Wood", "eat" };
        Program.Check(AIFieldChoices.WayBeforeGather(noWay, c => false, c => c.StartsWith("gather")) == 0 && noWay[0] == "gather_group:Wood", "B: without a direct row of the goal nothing moves");
        Program.Check(AIFieldChoices.ListGoal(GoalKind.Store) && AIFieldChoices.ListGoal(GoalKind.Give) && AIFieldChoices.ListGoal(GoalKind.Equip) && !AIFieldChoices.ListGoal(GoalKind.Gather) && !AIFieldChoices.ListGoal(GoalKind.Place), "B: the store and inventory goals");

        string loop = Src("AIBrain.Loop.cs"), cands = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Candidates.cs"));
        Program.Check(loop.Contains("AIFieldChoices.GoalItemFor(Goal.kind, Goal.item.ToString())") && !loop.Contains("item = Goal.IsReal && Goal.item != ObjectID.None ? Goal.item.ToString() : \"\","),
            "B wiring: the field refinement's goal item goes through GoalItemFor (was Goal.item whatever the goal kind)");
        Program.Check(cands.Contains("Goal.item != ObjectID.None && AIFieldChoices.GoalItemGathered(Goal.kind)) roles[Goal.item.ToString()] = \"목표 품목\""), "B wiring: the expedition query's '목표 품목' role follows the same rule");
        Program.Check(loop.IndexOf("AIFieldChoices.WayBeforeGather(candidates,", StringComparison.Ordinal) > loop.IndexOf("candidates = RefineForGoal(server, player, candidates);", StringComparison.Ordinal)
            && loop.Contains("AIFieldChoices.WayBeforeGather(candidates, c => c.progress && (c.kind == \"store\" || c.kind == \"take\" || c.kind == \"inventory\"),"),
            "B wiring: the store step's direct store / take / inventory rows are ordered before gathering after the refinement");
    }
}
