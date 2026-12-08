using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;

// farmdefect (2026-11-16, work/2026-11/2026-11-14-밭일구기멈춤/base14g-farm-defects.md): the base14g live run's farm defects
// 7 (a count-less step over a rect never ended), 2 (an unbound life choice watered outside the goal's rect) and 1 (an
// empty farm step walked the life list). The Core rules here; the game side is pinned here by its source text.
// (Tools/life-tests, whose FarmCases F7 / F2 / F1 ran the game side, had not built since the scene replay S0 and the count
// rules — farmflow-c4-impl.md notes it — and was removed on 2026-11-30, gates-out.)
public static class FarmDefectTests
{
    static string Scripts => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
    static string Src(string rel) { string f = Path.Combine(Scripts, rel); return File.Exists(f) ? File.ReadAllText(f) : ""; }
    public static void Run()
    {
        FD7();
        FD2();
        FD1();
        FDM1(); FDM2(); FDM3(); FDR1(); FDR3();
    }

    // FD1: the empty farm step — the fill walk's water order, the harvest wait's seconds, the empty-step hold of the life
    // list, farmwait as a wait (goal refinement, no-progress watch, combat, heading), the leaf fact; the game side's wiring
    static void FD1()
    {
        // (a) the old FillOption weight: distance to the field + half the distance to the body; the first three
        var water = new List<int2> { new int2(-58, 40), new int2(-87, 51), new int2(-70, 30), new int2(0, 0) };
        var order = AIFarmPlotOrder.WaterOrder(water, new int2(-70, 32), new float2(-70f, 32f), 3);
        bool fill = order.Count == 3 && order[0].Equals(new int2(-70, 30)) && order[1].Equals(new int2(-58, 40)) && order[2].Equals(new int2(-87, 51))
            && AIFarmPlotOrder.WaterOrder(new List<int2>(), new int2(0, 0), new float2(0f, 0f), 3).Count == 0;
        Program.Check(fill, $"FD1a. the fill walk's waters: nearest by field + half the body's distance, at most 3 ({string.Join(" ", order.ConvertAll(t => $"({t.x},{t.y})"))}); none known -> none");
        // (b) the harvest wait: next ripe within 60 s -> min(ceil, 5) (at least 1); over 60 s or unknown -> no wait
        bool wait = AIFarmPlotOrder.FarmWait(30f) == 5 && AIFarmPlotOrder.FarmWait(3.2f) == 4 && AIFarmPlotOrder.FarmWait(0f) == 1 && AIFarmPlotOrder.FarmWait(60f) == 5
            && AIFarmPlotOrder.FarmWait(60.5f) == 0 && AIFarmPlotOrder.FarmWait(300f) == 0 && AIFarmPlotOrder.FarmWait(-1f) == 0;
        Program.Check(wait, "FD1b. FarmWait: 30 s -> 5, 3.2 s -> 4, 0 -> 1, 60 -> 5; 60.5 / 300 s / unknown -> no wait");
        // (c) the empty-step hold: held at once and reported once per key; a new key reports again; '' ends it; after the
        // hold's seconds the open comes back and the same key is not reported again
        var h = new EmptyStepHold();
        bool c1 = h.Check("water|||-1|0|0", "water: 범위 안 물 안 준 칸 0", 10f, out string r1) && r1 != null && r1.StartsWith("농사 단계에 지금 할 칸이 없음(바로 고를 실행 없음): water: 범위 안 물 안 준 칸 0.");
        bool c2 = h.Check("water|||-1|0|0", "water: 범위 안 물 안 준 칸 0", 20f, out string r2) && r2 == null;
        bool c3 = h.Check("harvest|||4|0:late|0", "harvest …", 21f, out string r3) && r3 != null;
        bool c4 = !h.Check("", "", 22f, out string r4) && r4 == null && !h.Held;
        bool c5 = h.Check("harvest|||4|0:late|0", "harvest …", 23f, out string r5) && r5 == null;   // back after work came back: held, not reported again within MaxSeconds (review L1)
        bool c6 = !h.Check("harvest|||4|0:late|0", "harvest …", 23f + EmptyStepHold.MaxSeconds + 1f, out string r6) && r6 == null;
        Program.Check(c1 && c2 && c3 && c4 && c5 && c6, $"FD1c. EmptyStepHold: held at once + one report {c1}; same key no second report {c2}; new key reports {c3}; '' ends it {c4}; a new episode reports {c5}; after {EmptyStepHold.MaxSeconds:F0} s the open is offered, no report {c6}");
        // farmwait is body work beside a follow (the goal refinement drops the plain wait, keeps it), not a no-progress shape,
        // left out in combat, waits in place (no heading fact)
        var list = new List<FieldChoice> { new FieldChoice { kind = "farmwait", key = "farmwait:3,0", progress = true }, new FieldChoice { kind = "follow", key = "follow:1" }, new FieldChoice { kind = "wait", key = "wait" } };
        AIFieldChoices.Refine(list, new FieldGoal { kind = GoalKind.Farm });
        bool refine = !list[0].removed && !list[1].removed && list[2].removed;
        bool kinds = !AINoProgress.Counted("farmwait") && !AINoProgress.Counted("continue", "farmwait:3,0") && Array.IndexOf(AICombatMode.SkippedInCombat, "farmwait") >= 0
            && !AICombatMode.Keep("farmwait", false, false, false) && AIPostExit.NotWalkKinds.Contains("farmwait") && !AIPostExit.WalkKind("farmwait");
        Program.Check(refine && kinds, $"FD1d. farmwait under a farm goal with a follow: the plain wait goes, farmwait stays ({refine}); a wait for the no-progress watch, skipped in combat, in place ({kinds})");
        // the game side
        string farm = Src("AIFarm.cs"), life = Src("AILife.cs"), act = Src("AIActions.cs");
        bool wire = farm.Contains("if (request.Mode == \"fill\") return FillWalk(w, p, o.pos, snap, curKey, request);")
            && farm.Contains("var wait = request.Mode == \"harvest\" ? HarvestWait(w, o.pos, snap, request) : null;")
            && farm.Contains("foreach (var t in AIFarmPlotOrder.WaterOrder(far, snap.plots > 0 ? FieldCentre(me) : AIBase.BaseTile, me.xz, FillWalkTries))")
            && farm.Contains("if (!(request.MatchesGoal && request.Goal is AIGoal g && g.mode == \"fill\")) return null;")
            && farm.Contains("int sec = AIFarmPlotOrder.FarmWait(next);")
            && farm.Contains("kind = \"farmwait\", key = $\"farmwait:{at.x},{at.y}\", tile = at, waitSeconds = sec, progress = true, life = request.Copy(),")
            && farm.Contains("if (result.Count > 0) AILife.NoteFarmEmpty(\"\", \"\");")
            && farm.Contains("else if (string.IsNullOrEmpty(curKey)) { string key, text; bool hold; using (AIFrameProf.S(\"farm.empty\")) EmptyFacts(w, p, o.pos, request, read, out key, out text, out hold); AILife.NoteFarmEmpty(key, text, hold); }")
            && farm.Contains("if (!AIFarmPlotOrder.EmptyStepAsked(request.Mode, request.Item, n)) return false;") && farm.Contains("if (!AIFarmPlotOrder.EmptyVerdict(x, out string code, out hold)) return false;")
            && farm.Contains("if (!request.MatchesGoal || !(request.Goal is AIGoal)) return null;")   // re-review 4: HarvestWait waits for an area step too
            && farm.Contains("if (eligible.Count == 0) result.Add(new AILife.Entry { Text = $\"관측한 밭 전체 — {request.Mode} 가능한 0칸(고를 것 없음)\" });")
            && life.Contains("bool emptyHeld = look.Empty.Check(emptyKey, look.EmptyText, Now, out string emptyReport, look.EmptyHold);")
            && life.Contains("if (emptyReport != null && !emptyHeld) { look.Stall.Add(emptyReport);")
            && life.Contains("if (emptyReport != null) { look.Stall.Add(emptyReport); AIPlayerSpikeMod.Log(\"LIFE: list open held — \" + emptyReport); }")
            && act.Contains("[\"farmwait\"] = new AIAction { Make = c => new WaitSkill(c.waitSeconds) { Key = c.key }, Stale = (w, p, c) => AIFarm.WaitStale(w, p, c) },");
        // HEAD 2026-11-16: the menu repeat hold's 'upper answer' release is not changed
        bool keep = Src("Core/AIListBrowse.cs").Contains("string release = (sigNow ?? \"\") != sig ? \"내용 바뀜\" : answered ? \"위쪽 답\" : now - at > MaxSeconds ? MaxSeconds.ToString(\"F0\") + \"초 지남\" : null;");
        Program.Check(wire && keep, $"FD1e. the game side: fill walk, harvest wait, the empty note from Candidates, the 0-tile leaf as a fact, the life list's empty hold and report, the farmwait action (wiring {wire}); the repeat hold's answer rule unchanged ({keep})");
        // (f) a can to fill: one rule for every walk to water — the fill walk, the life list's remembered waters and their tile walk;
        // a full can walks to no water, a can of unknown capacity (max 0) or not full does, no can does not
        bool can = AIFarmPlotOrder.CanWantsWater(true, 50, 100) && AIFarmPlotOrder.CanWantsWater(true, 0, 0) && AIFarmPlotOrder.CanWantsWater(true, 7, 0)
            && !AIFarmPlotOrder.CanWantsWater(true, 100, 100) && !AIFarmPlotOrder.CanWantsWater(true, 120, 100) && !AIFarmPlotOrder.CanWantsWater(false, 0, 100);
        string fillWalk = farm.Substring(Math.Max(0, farm.IndexOf("private static AICandidate FillWalk(", StringComparison.Ordinal)));
        bool oneRule = fillWalk.Contains("if (!AIFarmPlotOrder.CanWantsWater(snap.can != ObjectID.None, snap.water, snap.waterMax) || S.water.Count == 0) return null;")
            && farm.Contains("if (request.Mode == \"fill\" && AIFarmPlotOrder.CanWantsWater(snap.can != ObjectID.None, snap.water, snap.waterMax))")
            && farm.Contains("request.Mode == \"fill\" && S.water.ContainsKey(tile) && AIFarmPlotOrder.CanWantsWater(WaterCan(w, p, out _, out int cw, out int cm, out _), cw, cm)")
            && farm.Contains("CanFull = snap.can != ObjectID.None && !AIFarmPlotOrder.CanWantsWater(true, snap.water, snap.waterMax),")
            && !farm.Contains("snap.waterMax > 0 && snap.water >= snap.waterMax");
        Program.Check(can && oneRule, $"FD1f. CanWantsWater: a can not full (or of unknown capacity) wants water, a full can or none does not ({can}); the fill walk, the life list's remembered waters, their tile walk and the empty step's 'can full' fact all ask it, no other fullness check ({oneRule})");
    }

    // FD2: the goal's area bounds every farm selection but fill (UpperWhere); a water press of size 2 at the rect's edge is
    // refused and the size comes down to 1 (Judge with InArea, AIFarmSizer); the game side by its source text
    static void FD2()
    {
        const string R = "rect:3,0,4,0";
        bool unbound = AIFarmPlotOrder.UpperWhere(true, "water", R, "farm", "water", null) == R            // F4: item=ground, not bound
            && AIFarmPlotOrder.UpperWhere(true, "water", R, "farm", "hoe", null) == R                       // any farm act under the rect
            && AIFarmPlotOrder.UpperWhere(true, "harvest", "tile:3,0", "farm", "water", null) == "tile:3,0";
        bool kept = AIFarmPlotOrder.UpperWhere(true, "water", R, "farm", "fill", null) == null               // fill: water lies outside the field
            && AIFarmPlotOrder.UpperWhere(true, "fill", "tile:9,9", "farm", "water", null) == null           // a fill goal's tile is water
            && AIFarmPlotOrder.UpperWhere(true, "fill", "tile:9,9", "farm", "fill", "tile:9,9") == "tile:9,9" // bound fill: as before
            && AIFarmPlotOrder.UpperWhere(true, "water", "farm", "farm", "water", "farm") == "farm"           // where farm: as before
            && AIFarmPlotOrder.UpperWhere(true, "water", "", "farm", "water", null) == null
            && AIFarmPlotOrder.UpperWhere(false, "", R, "farm", "water", null) == null                       // no farm goal
            && AIFarmPlotOrder.UpperWhere(true, "water", R, "cook", "put", null) == null;
        Program.Check(unbound && kept, $"FD2a. UpperWhere: the farm goal's rect / tile bounds an unbound farm selection {unbound}; fill, a fill goal, where farm / none, no farm goal as before {kept}");
        // Judge water with the area: a 2x2 over (3,0)(3,1)(4,0)(4,1) with (4,*) outside x<=3
        Func<int2, bool> inX3 = t => t.x <= 3;
        var dry = new AIFarmRange.Cell { Dug = true }; var wet = new AIFarmRange.Cell { Dug = true, Watered = true }; var grd = new AIFarmRange.Cell { Ground = true };
        var s = new int2(3, 0);
        var out1 = AIFarmRange.Judge(AIFarmRange.Purpose.Water, new[] { dry, dry, dry, grd }, s, 2, new AIFarmRange.JudgeCtx { Left = -1, HasWater = true, InArea = inX3 });
        var wetOut = AIFarmRange.Judge(AIFarmRange.Purpose.Water, new[] { dry, dry, wet, grd }, s, 2, new AIFarmRange.JudgeCtx { Left = -1, HasWater = true, InArea = inX3 });
        var free = AIFarmRange.Judge(AIFarmRange.Purpose.Water, new[] { dry, dry, dry, grd }, s, 2, new AIFarmRange.JudgeCtx { Left = -1, HasWater = true });
        bool judge = !out1.Ok && out1.Why == "outside the area (4,0)" && wetOut.Ok && wetOut.Gain == 2 && free.Ok && free.Gain == 3;
        Program.Check(judge, $"FD2b. Judge water: a dry dug tile outside the area refuses ({out1.Why}); a watered or ground one outside is fine ({wetOut.Ok}); no area as before ({free.Ok}, gain {free.Gain})");
        // the sizer: a can of max 2 at size 2 aimed at the rect's edge plans size 1 (its area stays inside)
        var sz = new AIFarmSizer(AIFarmRange.Purpose.Water);
        var tool = new AIFarmSizer.Tool { Read = true, Max = 2, Resizable = true, Var = 1, K = 2 };
        Func<int2, int, AIFarmRange.Cell[]> read = (s0, k) => { var c = new AIFarmRange.Cell[k * k]; for (int i = 0; i < c.Length; i++) c[i] = new AIFarmRange.Cell { Dug = true }; return c; };
        var t = new int2(3, 0);
        var st = sz.Size(t, tool, read, () => new AIFarmRange.JudgeCtx { Left = -1, HasWater = true, InArea = u => u.Equals(t) }, () => default);
        var sf = new AIFarmSizer(AIFarmRange.Purpose.Water);
        var sf1 = sf.Size(t, tool, read, () => new AIFarmRange.JudgeCtx { Left = -1, HasWater = true }, () => default);
        bool sizer = sz.HasPlan && sz.Current.K == 1 && st.Size != FarmSize.Ready && st.Size != FarmSize.Skip && sf.HasPlan && sf.Current.K == 2 && sf1.Size == FarmSize.Ready;
        Program.Check(sizer, $"FD2c. AIFarmSizer water: at the area's edge size 2 is refused and 1 planned ({(sz.HasPlan ? sz.Current.Note : "no plan")}); without an area size 2 stays");
        string farm = Src("AIFarm.cs");
        bool wire = farm.Contains("return AIFarmPlotOrder.UpperWhere(g != null && g.kind == GoalKind.Farm, g?.mode, g?.where, request.Branch, request.Mode, request.MatchesGoal && request.Goal is AIGoal goal ? goal.where : null);")
            && farm.Contains("string upperWhere = bound ? GoalWhere(request) : null;")
            && farm.Contains("UpperWhere = GoalWhere(request) };") && farm.Contains("string upper = GoalWhere(request);")
            && farm.Contains("InArea = _act == \"hoe\" || _act == \"water\" ? (Func<int2, bool>)(n => AIFarm.InSelectionArea(sel, n)) : null")
            && farm.Contains("foreach (var tile in FieldTiles(o.pos)) if (!AIVision.CanSee(o.pos, tile) && InWhere(tile, bound)) farPlots.Add(tile);")
            && farm.Contains("(FieldTiles(o.pos).Contains(tile) && InWhere(tile, GoalWhere(request)) || request.Mode == \"fill\" && S.water.ContainsKey(tile) && AIFarmPlotOrder.CanWantsWater(WaterCan(w, p, out _, out int cw, out int cm, out _), cw, cm))");
        Program.Check(wire, $"FD2d. the game side: Eligible, FieldOutOfView, the selections' UpperWhere, the remembered plots and the tile walk use GoalWhere = UpperWhere; PressCtx gives the area to water too (wiring {wire})");
    }

    // FD7: the area step (AILifeGoalForm.FarmAreaStep) and its end (AIFarmPlotOrder.AreaDone), the design's table
    static void FD7()
    {
        bool area = AILifeGoalForm.FarmArea("rect:1,2,3,4") && AILifeGoalForm.FarmArea("tile:1,2") && AILifeGoalForm.FarmArea("region:1,2;1,3")
            && !AILifeGoalForm.FarmArea("farm") && !AILifeGoalForm.FarmArea("") && !AILifeGoalForm.FarmArea(null) && !AILifeGoalForm.FarmArea("null");
        bool step = AILifeGoalForm.FarmAreaStep("hoe", "rect:1,2,3,4", 0) && AILifeGoalForm.FarmAreaStep("plant", "tile:1,2", -1)
            && AILifeGoalForm.FarmAreaStep("water", "rect:1,2,3,4", 0) && AILifeGoalForm.FarmAreaStep("harvest", "region:1,2", 0)
            && !AILifeGoalForm.FarmAreaStep("hoe", "rect:1,2,3,4", 4)     // a count: the count rule (ExplicitDone)
            && !AILifeGoalForm.FarmAreaStep("fill", "tile:1,2", 0)        // fill: a water tile, the upper LLM's
            && !AILifeGoalForm.FarmAreaStep("hoe", "farm", 0) && !AILifeGoalForm.FarmAreaStep("water", "", 0)   // where farm / none: maintenance
            && !AILifeGoalForm.FarmAreaStep("", "rect:1,2,3,4", 0);
        Program.Check(area && step, $"FD7a. an area step is a count-less hoe / plant / water / harvest over rect / tile / region (area {area}, step {step})");
        var E = AIFarmPlotOrder.AreaEnd.No;
        bool all = AIFarmPlotOrder.AreaDone(false, 4, 4, 0, 0) == AIFarmPlotOrder.AreaEnd.Done;            // the whole area seen, nothing left: end
        bool part = AIFarmPlotOrder.AreaDone(false, 4, 3, 0, 0) == E;                                       // part of it out of view: no end
        bool held = AIFarmPlotOrder.AreaDone(false, 4, 4, 0, 2) == AIFarmPlotOrder.AreaEnd.DoneHeld;      // only held tiles left: end, words name them
        bool run = AIFarmPlotOrder.AreaDone(true, 4, 4, 0, 0) == E;                                         // a FarmSkill runs: no end
        bool left = AIFarmPlotOrder.AreaDone(false, 4, 4, 1, 0) == E && AIFarmPlotOrder.AreaDone(false, 4, 4, 1, 3) == E;   // a tile to do: no end
        bool none = AIFarmPlotOrder.AreaDone(false, 0, 0, 0, 0, 0) == AIFarmPlotOrder.AreaEnd.Empty;           // no own plot in the area: nothing to do there
        Program.Check(all && part && held && run && left && none, $"FD7b. AreaDone: all seen + 0 left ends {all}; part out of view {part}; only held ends (named) {held}; running {run}; a tile left {left}; empty area {none}");
        // the game side: AIGoals leaves the area step out of the count-less rule; AIFarm.GoalDone takes the area end before
        // ExplicitDone, over the area's tiles (hoe) / own plots in it, the goal's own Eligible, Core AreaDone; the brief says it
        string goals = Src("AIGoals.cs"), farm = Src("AIFarm.cs"), brief = File.Exists(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")) ? File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")) : "";
        bool wire = goals.Contains("&& !(g.kind == GoalKind.Farm && AILifeGoalForm.FarmAreaStep(g.mode, g.where, g.count));")
            && farm.Contains("if (!AILifeGoalForm.FarmAreaStep(AIBrain.Goal.mode, AIBrain.Goal.where, AIBrain.Goal.count)) return AILife.ExplicitDone(AIBrain.Goal, \"농사\", out text);")
            && farm.Contains("return end == AIFarmPlotOrder.AreaEnd.Done || end == AIFarmPlotOrder.AreaEnd.DoneHeld;")
            && farm.Contains("var area = hoe ? AreaTiles(g.where) : new List<int2>();")
            && farm.Contains("if (!hoe) foreach (var t in FieldTiles(me)) if (InWhere(t, g.where)) area.Add(t);")
            && farm.Contains("left = Eligible(server, player, me, request, snap, out held).Count;")
            && farm.Contains("var end = AIFarmPlotOrder.AreaDone(false, area.Count, seen, left, held.Count, worked, waitSec, rootLeft.Count);")
            && farm.Contains("text = AIFarmPlotOrder.AreaEndText(g.mode, g.where, hoe, area.Count, heldText, growing, next, outside);");
        bool words = brief.Contains("count를 생략하고 where가 farm이거나 생략이면 유지관리 질의다(네가 step.stop이나 새 set으로 끝냄). count를 생략하고 where가 rect·tile인 hoe·plant·water·harvest 단계는 그 범위가 다 보이고 할 칸이 0칸일 때 프로그램이 끝낸다.")
            && !brief.Contains("count가 없으면 유지관리 질의다.");
        Program.Check(wire && words, $"FD7c. the game side: the area step is measured and GoalDone ends it by AreaDone (wiring {wire}); brief.md says where farm is the upper LLM's, rect / tile the program's (words {words})");
    }

    // ---- independent review (farmdefect-review.md) M1 / M2 / M3, L1 / L5 / L7
    // M1: which empty steps are told and which hold the life list — the three scenes: a plant step without an item (never an
    // empty step), a tool / way missing (told once, the list stays), own plots of the area out of view (told, the list stays)
    static void FDM1()
    {
        bool asked = !AIFarmPlotOrder.EmptyStepAsked("plant", "", 3) && !AIFarmPlotOrder.EmptyStepAsked("plant", null, 1) && AIFarmPlotOrder.EmptyStepAsked("plant", "", 0)   // re-review R2: no empty plot left -> told
            && AIFarmPlotOrder.EmptyStepAsked("plant", "HeartBerrySeed", 3) && AIFarmPlotOrder.EmptyStepAsked("water", "", 0) && AIFarmPlotOrder.EmptyStepAsked("harvest", "", 0) && AIFarmPlotOrder.EmptyStepAsked("fill", "", 0);
        bool holds = true;
        foreach (var c in new[] { "0", "0:late", "0:unknown", "nowater", "full", "nocan" }) holds &= AIFarmPlotOrder.EmptyHolds(c, 0) && !AIFarmPlotOrder.EmptyHolds(c, 6);
        foreach (var c in new[] { "tool", "away", "noway", "noplot" }) holds &= !AIFarmPlotOrder.EmptyHolds(c, 0);
        Program.Check(asked && holds, $"FDM1a. EmptyStepAsked: a plant step without an item is no empty step ({asked}); EmptyHolds: only 'nothing to do' and fill's no water / full / no can hold, never with an own plot of the area out of view ({holds})");
        // the scenes through the hold, as Compose runs it: (tool) told once, the open kept; (unseen) the same; (0) held
        var h = new EmptyStepHold();
        bool t1 = !h.Check("plant|SeedA|farm|-1|tool||", "plant SeedA farm: 대상 4칸이 있으나 …", 1f, out string r1, AIFarmPlotOrder.EmptyHolds("tool", 0)) && r1 != null && r1.EndsWith("행동 판단기에 생활 목록 열기는 그대로 냄(행동 판단기가 고칠 수 있는 일)") && !h.Held;
        bool t2 = !h.Check("plant|SeedA|farm|-1|tool||", "plant SeedA farm: 대상 4칸이 있으나 …", 2f, out string r2, false) && r2 == null;
        // re-review R1: own plots out of view are walked to first (UncheckedWalk, FDR1); once every one is checked unseen is 0
        // and the empty harvest holds
        var hu = new EmptyStepHold();
        bool u1 = hu.Check("harvest|||-1|0:late||", "harvest where 없음: 범위 안 다 자란 칸 0, … 이 단계에서 확인한 밭 30칸 모두 할 칸 없음", 1f, out string ur, AIFarmPlotOrder.EmptyHolds("0:late", 0)) && ur != null && hu.Held
            && !AIFarmPlotOrder.EmptyHolds("0:late", 6);
        var h0 = new EmptyStepHold();
        bool z1 = h0.Check("water|||-1|0||", "water: 범위 안 물 안 준 칸 0", 1f, out string zr, AIFarmPlotOrder.EmptyHolds("0", 0)) && zr != null && h0.Held;
        Program.Check(t1 && t2 && u1 && z1, $"FDM1b. scenes: tool missing told once and the list kept ({t1}, {t2}); own plots all checked: the empty harvest holds ({u1}); nothing to do held at once ({z1})");
        // L1: the same key back after a walk off the field ("" between) holds again but is not reported again within MaxSeconds
        var hl = new EmptyStepHold();
        hl.Check("harvest|||-1|0:late||", "x", 0f, out string l1, true); hl.Check("", "", 10f, out _, true);
        bool back = hl.Check("harvest|||-1|0:late||", "x", 20f, out string l2, true) && l1 != null && l2 == null;
        hl.Check("", "", 200f, out _, true);
        bool later = hl.Check("harvest|||-1|0:late||", "x", 201f, out string l3, true) && l3 != null;
        Program.Check(back && later, $"FDM1c (L1). the same facts after a short break: held, not reported again ({back}); after {EmptyStepHold.MaxSeconds:F0} s a new episode is reported ({later})");
    }
    // M2: the area end's forms — a harvest within the wait's minute is no end; nothing of the area ever the AI's is Empty
    // (a block, not done); the end words name the growing crops and the next ripe, and the same work outside the area
    static void FDM2()
    {
        var A = AIFarmPlotOrder.AreaEnd.No;
        bool wait = AIFarmPlotOrder.AreaDone(false, 3, 3, 0, 0, 3, AIFarmPlotOrder.FarmWait(30f)) == A
            && AIFarmPlotOrder.AreaDone(false, 3, 3, 0, 0, 3, AIFarmPlotOrder.FarmWait(101f)) == AIFarmPlotOrder.AreaEnd.Done
            && AIFarmPlotOrder.AreaDone(false, 3, 3, 0, 0, 3, AIFarmPlotOrder.FarmWait(-1f)) == AIFarmPlotOrder.AreaEnd.Done;
        bool empty = AIFarmPlotOrder.AreaDone(false, 0, 0, 0, 0, 0) == AIFarmPlotOrder.AreaEnd.Empty       // no own plot in the area
            && AIFarmPlotOrder.AreaDone(false, 4, 4, 0, 0, 0) == AIFarmPlotOrder.AreaEnd.Empty                 // hoe: none of the rect dug
            && AIFarmPlotOrder.AreaDone(false, 4, 4, 0, 2, 0) == AIFarmPlotOrder.AreaEnd.Empty
            && AIFarmPlotOrder.AreaDone(false, 4, 3, 0, 0, 0) == A && AIFarmPlotOrder.AreaDone(false, 4, 4, 1, 0, 0) == A;
        string hv = AIFarmPlotOrder.AreaEndText("harvest", "rect:3,0,5,0", false, 3, "", 2, 101.2f, 3);
        string hu = AIFarmPlotOrder.AreaEndText("harvest", "rect:3,0,5,0", false, 3, "", 1, -1f, 0);
        string wt = AIFarmPlotOrder.AreaEndText("water", "rect:-83,30,-77,36", false, 8, "", 0, -1f, 2);
        string ho = AIFarmPlotOrder.AreaEndText("hoe", "rect:-78,33,-77,34", true, 4, "잠시 뺀 칸 1((1,1); …)", 0, -1f, 0);
        bool text = hv == "범위 다 봄 — mode harvest, rect:3,0,5,0 지금 할 칸 0(범위 안 밭 3칸 모두 보임), 범위 안 자라는 중 2칸(다음 다 자람 약 102초 뒤; 범위 단계는 60초 넘게 기다리지 않음), 범위 밖 같은 일 3칸(이 단계 밖)"
            && hu.Contains(", 범위 안 자라는 중 1칸(다음 다 자람 모름 — 물 안 줌;") && !hu.Contains("범위 밖")
            && wt == "범위 다 봄 — mode water, rect:-83,30,-77,36 지금 할 칸 0(범위 안 밭 8칸 모두 보임), 범위 밖 같은 일 2칸(이 단계 밖)"
            && ho == "범위 다 봄 — mode hoe, rect:-78,33,-77,34 지금 할 칸 0(범위 4칸 모두 보임), 잠시 뺀 칸 1((1,1); …)";
        string brief = File.Exists(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")) ? File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")) : "";
        bool words = brief.Contains("harvest는 지금 다 자란 칸이 0칸이면 바로 끝난다(범위 안 다음 다 자람이 60초 안이면 곁에서 기다렸다 거둠) — 더 오래 기다려 거두려면 count나 where farm을 쓴다. 범위 안 공용 밭이 0칸이면(hoe는 일군 칸 0인 채 기지 밭 자리(계획 칸 또는 기지 범위 안 땅)에 일굴 칸이 다 떨어지면) 막힘으로 보고된다.")
            && brief.Contains("where가 rect·tile이고 count를 생략한 farm hoe·plant·water·harvest 단계(fill 제외)는 예외로") && brief.Contains("where가 rect·tile이고 count를 생략한 farm hoe·plant·water·harvest 단계(fill 제외)도 범위의");
        Program.Check(wait && empty && text && words, $"FDM2. area end: harvest within the minute waits {wait}; no plot in the area is Empty (a block) {empty}; the words (growing, next ripe, outside the area) {text}; brief: harvest ends at once, fill left out (L5) {words}");
    }
    // M3: the hoe area end reads the area's tiles only (each once), and EmptyFacts takes what ExactCandidate read
    static void FDM3()
    {
        var area = new List<int2> { new int2(-78, 33), new int2(-78, 34), new int2(-77, 33), new int2(-77, 34) };
        var asked = new List<int2>();
        var plotOk = new HashSet<int2> { new int2(-78, 34), new int2(-77, 33), new int2(-77, 34) };
        var avoid = new HashSet<int2> { new int2(-77, 34) };
        AIFarmPlotOrder.AreaHoe(area, t => { asked.Add(t); return plotOk.Contains(t); }, t => avoid.Contains(t), out int left, out int held);
        bool range = asked.Count == 4 && asked.TrueForAll(area.Contains) && left == 2 && held == 1;
        string farm = Src("AIFarm.cs");
        bool wire = farm.Contains("AIFarmPlotOrder.AreaHoe(area, t => NewPlotOk(server, player, tr, blocked, me, t), t => { bool a = IsFarmHeld(\"hoe\", t, designated); if (a) held.Add(t); return a; }, out left, out _);")
            && farm.Contains("AIFarmPlotOrder.AreaEnd end; using (AIFrameProf.S(\"farm.area\")) end = AreaJudge(server, player, null, out text);")
            && farm.Contains("if (read != null) { read.snap = snap; read.eligible = targets.Count; read.held = readHeld; }")
            && farm.Contains("if (read != null && read.eligible >= 0) { n = read.eligible; held = read.held ?? new List<int2>(); }")
            && farm.Contains("var snap = read?.snap ?? Take(w, p, me);");
        Program.Check(range && wire, $"FDM3. the hoe area end asks each area tile once and nothing else ({asked.Count} asked, left {left}, held {held}); GoalDone's reads in farm.area, EmptyFacts reuses ExactCandidate's snapshot and count (wiring {wire})");
    }

    // ---- re-review (farmdefect-review.md '## 재검수 (c288d90b)') R1 / R2 / R3 and re-review 2 ('## 재검수 2 (31507487)')
    // R1-1 / R1-2 / R1-3, EmptyFacts' code / hold as a table
    static List<int2> Row(int x0, int x1, int y) { var l = new List<int2>(); for (int x = x0; x <= x1; x++) l.Add(new int2(x, y)); return l; }
    static void FDR1()
    {
        // R1 (a) the split field (L8-1 #85: 30 plots, 24 at x 0..23 in view, 6 at x 60..65 by the water; harvest, nothing to do)
        var near = Row(0, 23, 0); var far = Row(60, 65, 0); var all = new List<int2>(near); all.AddRange(far);
        var chk = new FarmChecked(); const int rev = 7;
        Func<int2, float> unknown = t => -1f;
        // build 1, standing at the 24: they are checked, the walk goes to the nearest of the 6
        bool w1 = AIFarmPlotOrder.UncheckedWalk(all, t => t.x < 30, chk, rev, 0f, unknown, new float2(10f, 0f), out int2 to1, out var o1) && to1.Equals(new int2(60, 0)) && o1.Count == 6 && o1[5].Equals(new int2(65, 0));
        // build 2, standing at the 6: they are checked too; nothing left unchecked -> no walk, the verdict holds
        bool w2 = !AIFarmPlotOrder.UncheckedWalk(all, t => t.x >= 30, chk, rev, 5f, unknown, new float2(62f, 0f), out _, out var o2) && o2.Count == 0 && chk.Count(rev, 5f) == 30;
        var empty = new AIFarmPlotOrder.EmptyIn { Mode = "harvest", Item = "", Eligible = 0, Unseen = o2.Count, NextRipe = 101f };
        bool h2 = AIFarmPlotOrder.EmptyVerdict(empty, out string c2, out bool hold2) && c2 == "0:late" && hold2;
        // before the walk (build 1) the same facts would not hold: the walk is the step's direct choice
        var before = empty; before.Unseen = o1.Count;
        bool h1 = AIFarmPlotOrder.EmptyVerdict(before, out _, out bool hold1) && !hold1;
        // a new goal step (revision) starts the checks over
        bool fresh = AIFarmPlotOrder.UncheckedWalk(all, t => t.x < 30, chk, rev + 1, 6f, unknown, new float2(10f, 0f), out _, out var o3) && o3.Count == 6 && chk.Count(rev + 1, 6f) == 24;
        // #71: count harvest 6 — 2 ripe in view done, the 6 ripe ones out of view never seen with nothing to do -> walk there;
        // a plot seen while it had work (targets > 0: not noted) is still unchecked
        var c71 = new FarmChecked();
        var field71 = new List<int2>(Row(0, 1, 0)); field71.AddRange(Row(-68, -63, 34));
        bool w71 = AIFarmPlotOrder.UncheckedWalk(field71, t => t.x >= 0, c71, 3, 0f, unknown, new float2(0f, 0f), out int2 to71, out var o71) && o71.Count == 6 && to71.Equals(new int2(-63, 34));
        Program.Check(w1 && w2 && h2 && h1 && fresh && w71, $"FDR1. R1 (a): split field — walk to the nearest unchecked {w1}, then all checked and no walk {w2}, then the empty harvest holds {h2} (not before: {h1}); a new step starts over {fresh}; #71 walks to the ripe plots out of view {w71}");

        // re-review 2 R1-1: (b) the 24 in view ripe in 20 s -> wait first, not the walk to the unchecked 6
        var cw = new FarmChecked();
        bool walkable = AIFarmPlotOrder.UncheckedWalk(all, t => t.x < 30, cw, 9, 0f, t => t.x < 30 ? 20f : -1f, new float2(10f, 0f), out _, out var ow) && ow.Count == 6;
        bool waitFirst = walkable && AIFarmPlotOrder.EmptyOrder(AIFarmPlotOrder.FarmWait(20f), ow.Count) == AIFarmPlotOrder.EmptyNext.Wait
            && AIFarmPlotOrder.EmptyOrder(AIFarmPlotOrder.FarmWait(101f), ow.Count) == AIFarmPlotOrder.EmptyNext.Walk
            && AIFarmPlotOrder.EmptyOrder(0, 0) == AIFarmPlotOrder.EmptyNext.None;
        // (a) checked with the time its crop is ripe: the 24 (ripe in 20 s) checked at t 0, the walk to the 6 at t 5 checks
        // them; at t 25 the 24 are unchecked again -> the walk goes back to them; a check without a known ripe time ends
        // after CheckSeconds
        var ca = new FarmChecked();
        AIFarmPlotOrder.UncheckedWalk(all, t => t.x < 30, ca, 4, 0f, t => t.x < 30 ? 20f : -1f, new float2(10f, 0f), out _, out _);
        bool at5 = !AIFarmPlotOrder.UncheckedWalk(all, t => t.x >= 30, ca, 4, 5f, unknown, new float2(62f, 0f), out _, out _);
        bool back = AIFarmPlotOrder.UncheckedWalk(all, t => t.x >= 30, ca, 4, 25f, unknown, new float2(62f, 0f), out int2 toBack, out var oBack) && oBack.Count == 24 && toBack.Equals(new int2(23, 0));
        bool cap = ca.Has(4, new int2(60, 0), 25f + FarmChecked.CheckSeconds - 1f) && !ca.Has(4, new int2(60, 0), 25f + FarmChecked.CheckSeconds + 1f);   // the 6, seen again at t 25
        Program.Check(waitFirst && at5 && back && cap, $"FDR2a. re-review 2 R1-1: the 24 in view ripe in 20 s wait first (101 s: walk) {waitFirst}; once checked, the 24 come back when ripe — none to walk at t 5 {at5}, the walk back at t 25 {back}; a check without a ripe time ends after {FarmChecked.CheckSeconds:F0} s {cap}");
        // R1-2: a plot out of view with no way to it is checked as 'no way' -> no walk, the empty step holds; it ends in time
        var cn = new FarmChecked();
        var twoFar = new List<int2>(Row(0, 3, 0)); twoFar.AddRange(Row(80, 81, 0));
        AIFarmPlotOrder.UncheckedWalk(twoFar, t => t.x < 30, cn, 2, 0f, unknown, new float2(1f, 0f), out _, out var on0);
        foreach (var t in on0) cn.NoteNoWay(2, t, 0f);   // the game's GoOption found no route to either
        bool noWay = !AIFarmPlotOrder.UncheckedWalk(twoFar, t => t.x < 30, cn, 2, 1f, unknown, new float2(1f, 0f), out _, out var on1) && on1.Count == 0 && cn.NoWay(2, 1f) == 2
            && AIFarmPlotOrder.EmptyVerdict(new AIFarmPlotOrder.EmptyIn { Mode = "water", Unseen = on1.Count }, out string cnc, out bool cnh) && cnc == "0" && cnh
            && cn.NoWay(2, FarmChecked.CheckSeconds + 1f) == 0;
        // R1-3: hoe where farm, no new ground in view, own plots out of view -> holds (hoe does not count them)
        bool hoe = AIFarmPlotOrder.EmptyVerdict(new AIFarmPlotOrder.EmptyIn { Mode = "hoe", Eligible = 0, Unseen = 6 }, out string hc, out bool hh) && hc == "0" && hh;
        Program.Check(noWay && hoe, $"FDR2b. re-review 2 R1-2: no way to the unchecked plots -> checked 'no way', no walk, the empty water holds, released after {FarmChecked.CheckSeconds:F0} s {noWay}; R1-3: hoe where farm with 6 own plots out of view holds {hoe}");

        // EmptyFacts' code / hold (EmptyVerdict): R2 and every code
        string Code(AIFarmPlotOrder.EmptyIn x) { return AIFarmPlotOrder.EmptyVerdict(x, out string c, out bool hd) ? c + (hd ? "+hold" : "") : "-"; }
        var P = new AIFarmPlotOrder.EmptyIn { Mode = "plant", Item = "" };
        bool table = Code(P) == "0+hold"                                                                       // R2: plant, no item, no empty plot: holds
            && Code(new AIFarmPlotOrder.EmptyIn { Mode = "plant", Item = "", Eligible = 4 }) == "-"           // plant, no item, empty plots: the list chooses the seed
            && Code(new AIFarmPlotOrder.EmptyIn { Mode = "plant", Item = "SeedA", Eligible = 4 }) == "tool"   // seeds missing: told, list kept
            && Code(new AIFarmPlotOrder.EmptyIn { Mode = "water", Eligible = 0 }) == "0+hold"
            // re-review 2: the plots with no way are checked 'no way' (FDR2b), so the step reaches the verdict with Unseen 0 and holds;
            // Unseen > 0 left only while a walk is offered (no empty step then), never a hold
            && Code(new AIFarmPlotOrder.EmptyIn { Mode = "water", Eligible = 0, Unseen = 0 }) == "0+hold" && !AIFarmPlotOrder.EmptyHolds("0", 2)
            && Code(new AIFarmPlotOrder.EmptyIn { Mode = "hoe", Eligible = 0, Unseen = 6 }) == "0+hold"       // re-review 2 R1-3
            && Code(new AIFarmPlotOrder.EmptyIn { Mode = "water", Away = true }) == "away"
            && Code(new AIFarmPlotOrder.EmptyIn { Mode = "hoe", NoPlot = true }) == "noplot"
            && Code(new AIFarmPlotOrder.EmptyIn { Mode = "harvest", NextRipe = -1f }) == "0:unknown+hold"
            && Code(new AIFarmPlotOrder.EmptyIn { Mode = "fill", CanNone = true }) == "nocan+hold"
            && Code(new AIFarmPlotOrder.EmptyIn { Mode = "fill", CanFull = true, WaterKnown = true }) == "full+hold"
            && Code(new AIFarmPlotOrder.EmptyIn { Mode = "fill" }) == "nowater+hold"
            && Code(new AIFarmPlotOrder.EmptyIn { Mode = "fill", WaterKnown = true }) == "noway"
            && Code(new AIFarmPlotOrder.EmptyIn { Mode = "fill", WaterKnown = true, Eligible = 1, Unseen = 9 }) == "tool";
        Program.Check(table, "FDR1b. EmptyVerdict (EmptyFacts' code and hold): plant without an item holds only with no empty plot (R2); tool / away / noway / noplot told with the list kept; nothing to do holds (no-way plots checked; hoe and fill ignore the plots)");
        // R3: a key flipping A -> B -> A at the view's edge reports each once
        var e = new EmptyStepHold();
        e.Check("A", "a", 0f, out string ra); e.Check("B", "b", 5f, out string rb); e.Check("A", "a", 10f, out string ra2); e.Check("B", "b", 15f, out string rb2);
        bool flip = ra != null && rb != null && ra2 == null && rb2 == null;
        Program.Check(flip, $"FDR1c. R3: A -> B -> A -> B within {EmptyStepHold.MaxSeconds:F0} s reports A and B once each ({flip})");
        // the game side: the wait / walk order by EmptyOrder, the walk over Core's order with 'no way' notes, EmptyFacts' unseen
        string farm = Src("AIFarm.cs");
        bool wire = farm.Contains("return AIFarmPlotOrder.UncheckedWalk(area, t => AIVision.CanSee(me, t), S.checkedPlots, AIGoals.GoalRevision, now,")
            && farm.Contains("t => snap.crops.TryGetValue(t, out var c) ? AIFarmPlotOrder.CheckRipeIn(request.Mode, InWhere(t, request.Where) && InWhere(t, upper), CropItem(w, request.Item, c), c.ripe, IsFarmHeld(\"harvest\", t, designated), SecondsLeft(c, IsWatered(tr, t))) : -1f,")
            && farm.Contains("if (!snap.crops.TryGetValue(t, out var crop) || !StepCropGrowing(w, request, upper, t, crop, now)) continue;")
            && farm.Contains("=> AIFarmPlotOrder.HarvestGrowing(InWhere(t, request.Where) && InWhere(t, upper), CropItem(w, request.Item, crop), crop.ripe, IsFarmHeld(\"harvest\", t, IsDesignatedFarm(request, upper)));")
            && farm.Contains("var nextAct = AIFarmPlotOrder.EmptyOrder(wait != null ? wait.waitSeconds : 0, far.Count);")
            && farm.Contains("if (nextAct == AIFarmPlotOrder.EmptyNext.Wait) return wait;")
            && farm.Contains("S.checkedPlots.NoteNoWay(AIGoals.GoalRevision, t, Time.realtimeSinceStartup);")
            && farm.Contains("if (request.Mode != \"fill\" && request.Mode != \"hoe\") foreach (var t in snap.field) if (InWhere(t, request.Where) && InWhere(t, upper) && !AIVision.CanSee(me, t) && !S.checkedPlots.Has(AIGoals.GoalRevision, t, nowT)) unseen++;");
        Program.Check(wire, $"FDR1d. the game side: wait or walk by EmptyOrder, the walk over UncheckedWalk's order with no-way notes, EmptyFacts' unseen the same checked set (no hoe / fill) (wiring {wire})");
    }

    // ---- re-review 3 ('## 재검수 3 (c91c9a9b)') R2-1: the end of a check reads the harvest step's own growing crops only
    static void FDR3()
    {
        // HarvestGrowing: the one filter of HarvestNext and CheckRipeIn
        bool grow = AIFarmPlotOrder.HarvestGrowing(true, true, false, false)
            && !AIFarmPlotOrder.HarvestGrowing(false, true, false, false) && !AIFarmPlotOrder.HarvestGrowing(true, false, false, false)
            && !AIFarmPlotOrder.HarvestGrowing(true, true, true, false) && !AIFarmPlotOrder.HarvestGrowing(true, true, false, true);
        // CheckRipeIn: (mode, inArea, itemMatch, ripe, held, secondsLeft)
        bool own = AIFarmPlotOrder.CheckRipeIn("harvest", true, true, false, false, 20f) == 20f;            // the step's own growing crop: its time
        bool ripe = AIFarmPlotOrder.CheckRipeIn("harvest", true, true, true, false, 0f) == -1f;            // already ripe (not this step's: held / other) never 0
        bool water = AIFarmPlotOrder.CheckRipeIn("water", true, true, false, false, 20f) == -1f && AIFarmPlotOrder.CheckRipeIn("water", true, true, true, false, 0f) == -1f
            && AIFarmPlotOrder.CheckRipeIn("plant", true, true, true, false, 0f) == -1f;
        bool other = AIFarmPlotOrder.CheckRipeIn("harvest", true, false, true, false, 0f) == -1f && AIFarmPlotOrder.CheckRipeIn("harvest", true, false, false, false, 20f) == -1f;   // another item
        bool held = AIFarmPlotOrder.CheckRipeIn("harvest", true, true, true, true, 0f) == -1f && AIFarmPlotOrder.CheckRipeIn("harvest", true, true, false, true, 20f) == -1f;
        bool rest = AIFarmPlotOrder.CheckRipeIn("harvest", false, true, false, false, 20f) == -1f && AIFarmPlotOrder.CheckRipeIn("harvest", true, true, false, false, -1f) == -1f
            && AIFarmPlotOrder.CheckRipeIn("harvest", true, true, false, false, 0f) == -1f;
        Program.Check(grow && own && ripe && water && other && held && rest, $"FDR3a. HarvestGrowing / CheckRipeIn table: the harvest step's own growing crop gives its time {own}; ripe never 0 {ripe}; water / plant {water}, another item {other}, held {held}, outside the area / unknown {rest} -> -1 (CheckSeconds); filter {grow}");
        // the scene: the split field under a water step, ripe crops (not this step's) on both sides — the checks last
        // CheckSeconds, so after the walk to the 6 the 24 are still checked: no walk back
        var near = Row(0, 23, 0); var far = Row(60, 65, 0); var all = new List<int2>(near); all.AddRange(far);
        Func<int2, float> waterRipe = t => AIFarmPlotOrder.CheckRipeIn("water", true, true, true, false, 0f);
        var ck = new FarmChecked();
        bool go = AIFarmPlotOrder.UncheckedWalk(all, t => t.x < 30, ck, 5, 0f, waterRipe, new float2(10f, 0f), out _, out var og) && og.Count == 6;
        bool stay = !AIFarmPlotOrder.UncheckedWalk(all, t => t.x >= 30, ck, 5, 8f, waterRipe, new float2(62f, 0f), out _, out var os) && os.Count == 0
            && ck.Has(5, new int2(10, 0), 8f + 100f);
        // harvest item=X with another crop ripe there: the same — checked CheckSeconds
        Func<int2, float> otherRipe = t => AIFarmPlotOrder.CheckRipeIn("harvest", true, false, true, false, 0f);
        var ko = new FarmChecked();
        AIFarmPlotOrder.UncheckedWalk(all, t => t.x < 30, ko, 6, 0f, otherRipe, new float2(10f, 0f), out _, out _);
        bool otherStay = !AIFarmPlotOrder.UncheckedWalk(all, t => t.x >= 30, ko, 6, 8f, otherRipe, new float2(62f, 0f), out _, out _);
        Program.Check(go && stay && otherStay, $"FDR3b. split field with ripe crops that are not the step's: water — walk to the 6 once {go}, then no walk back (24 checked for {FarmChecked.CheckSeconds:F0} s) {stay}; harvest item=X with another crop ripe — the same {otherStay}");
    }
}
