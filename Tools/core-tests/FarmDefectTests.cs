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
        FDM1(); FDM2(); FDM3(); FDR1(); FDR3(); FDR4();
        FDE();
    }

    // FD1: the empty farm step — the fill walk's water order, the harvest wait's seconds, farmwait as a wait (goal refinement,
    // no-progress watch, combat, heading), the leaf fact; the game side's wiring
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
        // farmwait is body work beside a follow (the goal refinement drops the plain wait, keeps it), not a no-progress shape.
        var list = new List<FieldChoice> { new FieldChoice { kind = "farmwait", key = "farmwait:3,0", progress = true }, new FieldChoice { kind = "follow", key = "follow:1" }, new FieldChoice { kind = "wait", key = "wait" } };
        AIFieldChoices.Refine(list, new FieldGoal { kind = GoalKind.Farm });
        bool refine = !list[0].removed && !list[1].removed && list[2].removed;
        bool kinds = !AINoProgress.Counted("farmwait") && !AINoProgress.Counted("continue", "farmwait:3,0");
        Program.Check(refine && kinds, $"FD1d. farmwait under a farm goal with a follow: the plain wait goes, farmwait stays ({refine}); a wait for the no-progress watch ({kinds})");
        // the game side
        string farm = Src("AIFarm.cs"), acts = Src("AIFarm.Acts.cs").Replace("\r\n", "\n"), script = Src("AIBrain.FarmScript.cs"), act = Src("AIActions.cs");
        bool wire = script.Contains("var waters = AIFarm.FillWaterWalkOrder(o.pos, snap);")
            && farm.Contains("return AIFarmPlotOrder.WaterOrder(far, snap.plots > 0 ? FieldCentre(me) : AIBase.BaseTile, me.xz, far.Count);")
            && script.Contains("var fw = AIFarm.HarvestWaitForScript(server, o.pos, snap, request, out int wSec);") && farm.Contains("var c = HarvestWait(w, me, snap, request);")
            && farm.Contains("int sec = AIFarmPlotOrder.FarmWait(next);")
            && farm.Contains("kind = \"farmwait\", key = $\"farmwait:{at.x},{at.y}\", tile = at, waitSeconds = sec, progress = true, life = request.Copy() };")
            && farm.Contains("if (!AIFarmPlotOrder.EmptyStepAsked(request.Mode, request.Item, n)) return false;") && farm.Contains("if (!AIFarmPlotOrder.EmptyVerdict(x, out string code, out hold)) return false;")
            && farm.Contains("if (!request.MatchesGoal || !(request.Goal is AIGoal)) return null;")   // re-review 4: HarvestWait waits for an area step too
            && acts.Contains("NoteEmptyAct(request, snap, me, code ?? \"\", why ?? \"\", actKey);\n        EmptyActWrite(w, p, actKey);")
            && script.Contains("AIFarm.RecordEmptyActNow(server, player, effReq, box.Snap, box.ObsPos, d.EmptyActCode, d.BlockedWhy, f?.EmptyActKey ?? \"\");")
            && act.Contains("[\"farmwait\"] = new AIAction { Make = c => new WaitSkill(c.waitSeconds) { Key = c.key }, Stale = (w, p, c) => AIFarm.WaitStale(w, p, c) },");
        Program.Check(wire, $"FD1e. the game side: fill walk, harvest wait, the empty step's activity record (the farm script records it and writes it once), the farmwait action (wiring {wire})");
        // (f) a can to fill: one rule for every walk to water — the fill walk and the remembered water's tile walk;
        // a full can walks to no water, a can of unknown capacity (max 0) or not full does, no can does not
        bool can = AIFarmPlotOrder.CanWantsWater(true, 50, 100) && AIFarmPlotOrder.CanWantsWater(true, 0, 0) && AIFarmPlotOrder.CanWantsWater(true, 7, 0)
            && !AIFarmPlotOrder.CanWantsWater(true, 100, 100) && !AIFarmPlotOrder.CanWantsWater(true, 120, 100) && !AIFarmPlotOrder.CanWantsWater(false, 0, 100);
        bool oneRule = script.Contains("if (AIFarmPlotOrder.CanWantsWater(box.HasCan, box.CanWater, box.CanMax)")
            && script.Contains("box.HasCan = AIFarm.WaterCan(server, player, out _, out box.CanWater, out box.CanMax, out _);")
            && farm.Contains("if (S.water.ContainsKey(t) && AIFarmPlotOrder.CanWantsWater(WaterCan(w, p, out _, out int cw, out int cm, out _), cw, cm))")
            && farm.Contains("CanFull = snap.can != ObjectID.None && !AIFarmPlotOrder.CanWantsWater(true, snap.water, snap.waterMax),")
            && !farm.Contains("snap.waterMax > 0 && snap.water >= snap.waterMax");
        Program.Check(can && oneRule, $"FD1f. CanWantsWater: a can not full (or of unknown capacity) wants water, a full can or none does not ({can}); the fill walk, the remembered water's tile walk and the empty step's 'can full' fact all ask it, no other fullness check ({oneRule})");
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
        string farm = Src("AIFarm.cs"), farmSkills = Src("AIFarm.Skills.cs");
        bool wire = farm.Contains("return AIFarmPlotOrder.UpperWhere(g != null && g.kind == GoalKind.Farm, g?.mode, g?.where, request.Branch, request.Mode, request.MatchesGoal && request.Goal is AIGoal goal ? goal.where : null);")
            && farm.Contains("string upperWhere = bound ? GoalWhere(request) : null;")
            && farm.Contains("UpperWhere = GoalWhere(request) };") && farm.Contains("string upper = GoalWhere(request);")
            && farmSkills.Contains("InArea = _act == \"hoe\" || _act == \"water\" ? (Func<int2, bool>)(n => AIFarm.InSelectionArea(sel, n)) : null")
            && farm.Contains("if (FieldTiles(me).Contains(t) && InWhere(t, GoalWhere(request)))");
        Program.Check(wire, $"FD2d. the game side: Eligible, FieldOutOfViewForScript, the selections' UpperWhere and the tile walk to a remembered plot (TryTileWalkTarget) use GoalWhere = UpperWhere; PressCtx gives the area to water too (wiring {wire})");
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
        string goals = Src("AIGoals.cs"), farm = Src("AIFarm.cs"), obsCore = Src("Core/AIReportObs.cs"), brief = File.Exists(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")) ? File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")) : "";
        bool wire = goals.Contains("&& !(g.kind == GoalKind.Farm && AILifeGoalForm.FarmAreaStep(g.mode, g.where, g.count));")
            && farm.Contains("if (!AILifeGoalForm.FarmAreaStep(AIBrain.Goal.mode, AIBrain.Goal.where, AIBrain.Goal.count))")
            && farm.Contains("AILife.TryExplicitDone(AIBrain.Goal, out string mode, out int count)")
            && farm.Contains("return end == AIFarmPlotOrder.AreaEnd.Done || end == AIFarmPlotOrder.AreaEnd.DoneHeld;")
            && farm.Contains("var area = hoe ? AreaTiles(g.where) : new List<int2>();")
            && farm.Contains("if (!hoe) foreach (var t in FieldTiles(me)) if (InWhere(t, g.where)) area.Add(t);")
            && farm.Contains("left = Eligible(server, player, me, request, snap, out held).Count;")
            && farm.Contains("var end = AIFarmPlotOrder.AreaDone(false, area.Count, seen, left, held.Count, worked, waitSec, rootLeft.Count);")
            && farm.Contains("fact = FarmGoalDoneFact.Area(")
            && obsCore.Contains("AIFarmPlotOrder.AreaEndText(f.Mode, f.Where, f.Hoe, f.AreaCount, heldText, f.GrowingCount, f.NextRipe, f.OutsideCount);");
        bool words = brief.Contains("mode를 준 farm 단계(count 생략·count>0·fill 포함)는 농사 규칙이 바로 실행하며, 미확인 밭이 없고 60초 안 대기할 작물도 없이 더 할 칸이 0칸이면 프로그램이 즉시 끝낸다:")
            && !brief.Contains("count가 없으면 유지관리 질의다.");
        Program.Check(wire && words, $"FD7c. the game side: the area step is measured and GoalDone ends it by AreaDone (wiring {wire}); brief.md states farm script immediate end contract (words {words})");
    }

    // ---- independent review (farmdefect-review.md) M1 / M2 / M3, L1 / L5 / L7
    // M1: which empty steps are told and which hold: a plant step without an item is no empty step; a tool / way missing and own
    // plots of the area out of view are told without a hold; nothing to do holds
    static void FDM1()
    {
        bool asked = !AIFarmPlotOrder.EmptyStepAsked("plant", "", 3) && !AIFarmPlotOrder.EmptyStepAsked("plant", null, 1) && AIFarmPlotOrder.EmptyStepAsked("plant", "", 0)   // re-review R2: no empty plot left -> told
            && AIFarmPlotOrder.EmptyStepAsked("plant", "HeartBerrySeed", 3) && AIFarmPlotOrder.EmptyStepAsked("water", "", 0) && AIFarmPlotOrder.EmptyStepAsked("harvest", "", 0) && AIFarmPlotOrder.EmptyStepAsked("fill", "", 0);
        bool holds = true;
        foreach (var c in new[] { "0", "0:late", "0:unknown", "nowater", "full", "nocan" }) holds &= AIFarmPlotOrder.EmptyHolds(c, 0) && !AIFarmPlotOrder.EmptyHolds(c, 6);
        foreach (var c in new[] { "tool", "away", "noway", "noplot" }) holds &= !AIFarmPlotOrder.EmptyHolds(c, 0);
        Program.Check(asked && holds, $"FDM1a. EmptyStepAsked: a plant step without an item is no empty step ({asked}); EmptyHolds: only 'nothing to do' and fill's no water / full / no can hold, never with an own plot of the area out of view ({holds})");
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
        bool words = brief.Contains("harvest는 지금 다 자란 칸이 0칸이면 바로 끝난다(범위 안 다음 다 자람이 60초 안이면 곁에서 기다렸다 거둠). 범위 안 공용 밭이 0칸이면(hoe는 일군 칸 0인 채 기지 밭 자리(계획 칸 또는 기지 범위 안 땅)에 일굴 칸이 다 떨어지면) 막힘으로 보고된다.")
            && brief.Contains("farm 단계는 농사 규칙이 맡아 할 칸이 0칸이 되면 프로그램이 끝낸다") && brief.Contains("cook·farm은 프로그램이 끝냄");
        Program.Check(wait && empty && text && words, $"FDM2. area end: harvest within the minute waits {wait}; no plot in the area is Empty (a block) {empty}; the words (growing, next ripe, outside the area) {text}; brief: harvest ends at once and farm script owns end (words {words})");
    }
    // M3: the hoe area end reads the area's tiles only (each once), and EmptyFacts takes what the farm script's build read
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
            && farm.Contains("using (AIFrameProf.S(\"farm.area\")) end = AreaJudge(server, player, null, out fact);")
            && farm.Contains("var read = new ExactRead { snap = snap, eligible = eligibleCount, held = held ?? new List<int2>() };")
            && farm.Contains("if (read != null && read.eligible >= 0) { n = read.eligible; held = read.held ?? new List<int2>(); }")
            && farm.Contains("var snap = read?.snap ?? Take(w, p, me);");
        Program.Check(range && wire, $"FDM3. the hoe area end asks each area tile once and nothing else ({asked.Count} asked, left {left}, held {held}); GoalDone's reads in farm.area, EmptyFacts reuses the script build's snapshot and count (wiring {wire})");
    }

    // ---- re-review (farmdefect-review.md '## 재검수 (c288d90b)') R1 / R2 / R3 and re-review 2 ('## 재검수 2 (31507487)')
    // R1-1 / R1-2 / R1-3, EmptyFacts' code / hold as a table
    static List<int2> Row(int x0, int x1, int y) { var l = new List<int2>(); for (int x = x0; x <= x1; x++) l.Add(new int2(x, y)); return l; }
    static void FDR1()
    {
        // R1 (a) the split field (L8-1 #85: 30 plots, 24 at x 0..23 in view, 6 at x 60..65 by the water; harvest, nothing to do)
        var near = Row(0, 23, 0); var far = Row(60, 65, 0); var all = new List<int2>(near); all.AddRange(far);
        var chk = new FarmChecked(); string rev = FarmChecked.StepKey("harvest", "", "");
        Func<int2, float> unknown = t => -1f;
        // build 1, standing at the 24: they are noted checked, 6 out of view remain unchecked
        chk.Note(rev, near, 0f, unknown);
        int unseen1 = far.FindAll(t => !chk.Has(rev, t, 0f)).Count;
        bool w1 = unseen1 == 6 && chk.Count(rev, 0f) == 24;
        // build 2, standing at the 6: they are checked too; nothing left unchecked -> the verdict holds
        chk.Note(rev, far, 5f, unknown);
        int unseen2 = all.FindAll(t => !chk.Has(rev, t, 5f)).Count;
        bool w2 = unseen2 == 0 && chk.Count(rev, 5f) == 30;
        var empty = new AIFarmPlotOrder.EmptyIn { Mode = "harvest", Item = "", Eligible = 0, Unseen = unseen2, NextRipe = 101f };
        bool h2 = AIFarmPlotOrder.EmptyVerdict(empty, out string c2, out bool hold2) && c2 == "0:late" && hold2;
        // before the walk (build 1) the same facts would not hold: unseen > 0 leaves the step open
        var before = empty; before.Unseen = unseen1;
        bool h1 = AIFarmPlotOrder.EmptyVerdict(before, out _, out bool hold1) && !hold1;
        // a farm step with another key (here another where) starts the checks over
        string other = FarmChecked.StepKey("harvest", "", "rect:0,0,23,0");
        chk.Note(other, near, 6f, unknown);
        bool fresh = far.FindAll(t => !chk.Has(other, t, 6f)).Count == 6 && chk.Count(other, 6f) == 24;
        Program.Check(w1 && w2 && h2 && h1 && fresh, $"FDR1. R1 (a): split field — 24 checked & 6 unseen {w1}, then all 30 checked {w2}, then the empty harvest holds {h2} (not before: {h1}); a new step starts over {fresh}");

        // re-review 2 R1-1 (a): checked with the time its crop is ripe: the 24 (ripe in 20 s) checked at t 0, the 6 checked at t 5;
        // at t 25 the 24 are unchecked again; a check without a known ripe time ends after CheckSeconds
        var ca = new FarmChecked();
        ca.Note("s4", near, 0f, t => t.x < 30 ? 20f : -1f);
        ca.Note("s4", far, 5f, unknown);
        bool at5 = all.FindAll(t => !ca.Has("s4", t, 5f)).Count == 0;
        bool back = near.FindAll(t => !ca.Has("s4", t, 25f)).Count == 24;
        ca.Note("s4", far, 25f, unknown);
        bool cap = ca.Has("s4", new int2(60, 0), 25f + FarmChecked.CheckSeconds - 1f) && !ca.Has("s4", new int2(60, 0), 25f + FarmChecked.CheckSeconds + 1f);
        Program.Check(at5 && back && cap, $"FDR2a. re-review 2 R1-1: once checked, the 24 come back when ripe — all checked at t 5 {at5}, 24 unchecked at t 25 {back}; a check without a ripe time ends after {FarmChecked.CheckSeconds:F0} s {cap}");
        // R1-2: a plot out of view with no way to it is checked as 'no way' -> unseen 0, the empty step holds; it ends in time
        var cn = new FarmChecked();
        var twoFar = new List<int2>(Row(0, 3, 0)); twoFar.AddRange(Row(80, 81, 0));
        cn.Note("s2", Row(0, 3, 0), 0f, unknown);
        foreach (var t in Row(80, 81, 0)) cn.NoteNoWay("s2", t, 0f);
        int unseenNoWay = twoFar.FindAll(t => !cn.Has("s2", t, 1f)).Count;
        bool noWay = unseenNoWay == 0 && cn.NoWay("s2", 1f) == 2
            && AIFarmPlotOrder.EmptyVerdict(new AIFarmPlotOrder.EmptyIn { Mode = "water", Unseen = unseenNoWay }, out string cnc, out bool cnh) && cnc == "0" && cnh
            && cn.NoWay("s2", FarmChecked.CheckSeconds + 1f) == 0;
        // R1-3: hoe where farm, no new ground in view, own plots out of view -> holds (hoe does not count them)
        bool hoe = AIFarmPlotOrder.EmptyVerdict(new AIFarmPlotOrder.EmptyIn { Mode = "hoe", Eligible = 0, Unseen = 6 }, out string hc, out bool hh) && hc == "0" && hh;
        Program.Check(noWay && hoe, $"FDR2b. re-review 2 R1-2: no way to the unchecked plots -> checked 'no way', unseen 0, the empty water holds, released after {FarmChecked.CheckSeconds:F0} s {noWay}; R1-3: hoe where farm with 6 own plots out of view holds {hoe}");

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
        // the game side: the farm script reads the unchecked plots without noting them (the wait before the walk is Core AIFarmScript's
        // pick, FS3), notes the in-view plots checked when a row starts or ends with the same ripe rule, and checks a plot with no way
        // 'no way'; EmptyFacts' unseen is the same checked set
        string farm = Src("AIFarm.cs"), script = Src("AIBrain.FarmScript.cs");
        bool wire = farm.Contains("else if (!S.checkedPlots.Has(step, t, now)) farUnchecked.Add(t);")
            && farm.Contains("AIFarmPlotOrder.CheckRipeIn(request.Mode, InWhere(t, request.Where) && InWhere(t, upper), CropItem(w, request.Item, c), c.ripe, IsFarmHeld(\"harvest\", t, designated), SecondsLeft(c, IsWatered(tr, t)))")
            && script.Contains("AIFarm.UncheckedPlotsReadOnly(server, o.pos, request, snap, out var inViewToNote, out var farUnchecked);") && script.Contains("AIFarm.NoteUncheckedNoWay(ut);")
            && farm.Contains("if (!snap.crops.TryGetValue(t, out var crop) || !StepCropGrowing(w, request, upper, t, crop, now)) continue;")
            && farm.Contains("=> AIFarmPlotOrder.HarvestGrowing(InWhere(t, request.Where) && InWhere(t, upper), CropItem(w, request.Item, crop), crop.ripe, IsFarmHeld(\"harvest\", t, IsDesignatedFarm(request, upper)));")
            && farm.Contains("S.checkedPlots.NoteNoWay(CheckedStep, t, Time.realtimeSinceStartup);")
            && farm.Contains("if (request.Mode != \"fill\" && request.Mode != \"hoe\") foreach (var t in snap.field) if (InWhere(t, request.Where) && InWhere(t, upper) && !AIVision.CanSee(me, t) && !S.checkedPlots.Has(step, t, nowT)) unseen++;");
        Program.Check(wire, $"FDR1d. the game side: the script's unchecked plots read without notes, the in-view plots noted by the ripe rule, no-way notes, EmptyFacts' unseen the same checked set (no hoe / fill) (wiring {wire})");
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
        // CheckSeconds, so after checking the 6 the 24 are still checked
        var near = Row(0, 23, 0); var far = Row(60, 65, 0); var all = new List<int2>(near); all.AddRange(far);
        Func<int2, float> waterRipe = t => AIFarmPlotOrder.CheckRipeIn("water", true, true, true, false, 0f);
        var ck = new FarmChecked();
        ck.Note("s5", near, 0f, waterRipe);
        bool go = far.FindAll(t => !ck.Has("s5", t, 0f)).Count == 6;
        ck.Note("s5", far, 8f, waterRipe);
        bool stay = all.FindAll(t => !ck.Has("s5", t, 8f)).Count == 0
            && ck.Has("s5", new int2(10, 0), 8f + 100f);
        // harvest item=X with another crop ripe there: the same — checked CheckSeconds
        Func<int2, float> otherRipe = t => AIFarmPlotOrder.CheckRipeIn("harvest", true, false, true, false, 0f);
        var ko = new FarmChecked();
        ko.Note("s6", near, 0f, otherRipe);
        ko.Note("s6", far, 8f, otherRipe);
        bool otherStay = all.FindAll(t => !ko.Has("s6", t, 8f)).Count == 0;
        Program.Check(go && stay && otherStay, $"FDR3b. split field with ripe crops that are not the step's: water — 6 unchecked {go}, then 24 stay checked for {FarmChecked.CheckSeconds:F0} s {stay}; harvest item=X with another crop ripe — the same {otherStay}");
    }
    // The checked plots' step is its key (FarmChecked.StepKey: the farm goal's mode, item, where): a goal set again with the
    // same key keeps them (live pulled-1 rev5 -> rev6 no goal -> rev7, the same water step), another key clears them, a read
    // under another key (no goal: null) clears nothing, and each check still ends by ripeIn / CheckSeconds.
    static void FDR4()
    {
        string water = FarmChecked.StepKey("water", "", ""), harvest = FarmChecked.StepKey("harvest", "", "");
        var q = new int2(-170, 145); var p = new int2(-170, 175); var g = new int2(1, 1);
        // the same key: kept across a new farm step (Begin), the no-way check too; a read with no farm goal clears nothing
        var same = new FarmChecked();
        same.Note(water, new[] { q }, 0f);
        same.NoteNoWay(water, p, 0f);
        bool noGoalRead = !same.Has(null, q, 1f) && same.Count(null, 1f) == 0 && same.NoWay(null, 1f) == 0 && same.Begin(null, 1f) == 0;
        int kept = same.Begin(water, 2f);
        bool keep = noGoalRead && kept == 2 && same.Has(water, q, 2f) && same.Has(water, p, 2f) && same.NoWay(water, 2f) == 1 && same.Count(water, 2f) == 2;
        // another key: cleared when the other step begins, and when it notes (no Begin before)
        var diff = new FarmChecked();
        diff.Note(water, new[] { q }, 0f);
        int keptOther = diff.Begin(harvest, 1f);
        bool clearBegin = keptOther == 0 && !diff.Has(water, q, 1f) && !diff.Has(harvest, q, 1f) && diff.Begin(water, 2f) == 0 && !diff.Has(water, q, 2f);
        var diff2 = new FarmChecked();
        diff2.Note(water, new[] { q }, 0f);
        diff2.Note(harvest, new[] { g }, 1f);
        bool clearNote = !diff2.Has(water, q, 1f) && diff2.Count(water, 1f) == 0 && diff2.Has(harvest, g, 1f) && diff2.Count(harvest, 1f) == 1;
        // the ends as before: a check with its ripe time (20 s) and one without (CheckSeconds), the no-way check, after Begin
        var ends = new FarmChecked();
        ends.Note(harvest, new[] { q }, 0f, t => 20f);
        ends.Note(harvest, new[] { g }, 0f);
        ends.NoteNoWay(harvest, p, 0f);
        ends.Begin(harvest, 5f);
        float cs = FarmChecked.CheckSeconds;
        bool expiry = ends.Has(harvest, q, 19f) && !ends.Has(harvest, q, 21f)
            && ends.Has(harvest, g, cs - 1f) && !ends.Has(harvest, g, cs + 1f)
            && ends.NoWay(harvest, cs - 1f) == 1 && ends.NoWay(harvest, cs + 1f) == 0 && ends.Begin(harvest, cs + 1f) == 0;
        Program.Check(keep && clearBegin && clearNote && expiry,
            $"FDR4a. checked plots by step key: the same key kept across a new step (kept {kept}, no-way too, a read with no farm goal clears nothing) {keep}; another key cleared at its Begin {clearBegin} and at its Note {clearNote}; the ends by ripeIn / {cs:F0} s / no-way unchanged {expiry}");

        // StepKey: mode, item and where (Text-normalized: null / "null" = ""); count and second are no part of it
        bool keyRule = FarmChecked.StepKey("water", "", "") == FarmChecked.StepKey("water", null, "null")
            && FarmChecked.StepKey("water", "", "") != FarmChecked.StepKey("harvest", "", "")
            && FarmChecked.StepKey("water", "", "") != FarmChecked.StepKey("water", "HeartBerrySeed", "")
            && FarmChecked.StepKey("water", "", "") != FarmChecked.StepKey("water", "", "rect:-83,30,-77,36");
        // the game side: every checked-plot call passes the step key (CheckedStep from the current farm goal, count and
        // second not in it), none the goal revision; the farm script begins the step when it takes a new revision
        string farm = Src("AIFarm.cs"), brain = Src("AIBrain.FarmScript.cs");
        bool wire = farm.Contains("FarmChecked.StepKey(g.mode, g.item == ObjectID.None ? \"\" : g.item.ToString(), g.where)")
            && farm.Contains("internal static int CheckedStepBegin() => S.checkedPlots.Begin(CheckedStep, Time.realtimeSinceStartup);")
            && !System.Text.RegularExpressions.Regex.IsMatch(farm, @"checkedPlots\.(Has|Note|NoteNoWay|Count|NoWay|Begin)\(\s*(AIGoals\.GoalRevision|rev)\b")
            && brain.Contains("int kept = AIFarm.CheckedStepBegin();")
            && brain.Contains("checked plots kept {kept}");
        Program.Check(keyRule && wire, $"FDR4b. StepKey = mode|item|where (normalized; count / second not in it) {keyRule}; the game passes CheckedStep everywhere and begins it in FsState {wire}");
    }

    // FDE (M · empty field): the empty facts' 'away' — hoeAway, or a step but fill with own plots whose request area (its where and the
    // goal's, FieldTiles' plots) is all out of view by FieldOutOfViewForScript; the plot told is FieldToWalk's centre, never the nearest
    // of those out of view; the checked plots counted are the ones the script wrote; the read-only facts write no record
    static void FDE()
    {
        // Core FieldToWalk over the request area: all out of view -> the plot nearest the area's centre; one in view or none -> no walk
        var area = new List<int2> { new int2(0, 0), new int2(1, 0), new int2(2, 0), new int2(3, 0), new int2(4, 0) };
        var allOut = new List<bool> { false, false, false, false, false };
        bool walk = AIFarmPlotOrder.FieldToWalk(area, allOut, out int2 centre) && centre.Equals(new int2(2, 0));
        var me = new float2(-6f, 0f);
        var nearest = new List<int2>(area); nearest.Sort((a, b) => math.distance(me, (float2)a).CompareTo(math.distance(me, (float2)b)));
        bool notNearest = !nearest[0].Equals(centre) && nearest[0].Equals(new int2(0, 0));
        bool partSeen = !AIFarmPlotOrder.FieldToWalk(area, new List<bool> { false, false, true, false, false }, out _)
            && !AIFarmPlotOrder.FieldToWalk(new List<int2>(), new List<bool>(), out _);
        // the away table: the old Away (FieldOutOfView, the same area and FieldToWalk) and the new one give one answer for every input
        bool same = true, awayRows = true;
        foreach (bool hoeAway in new[] { false, true })
            foreach (string mode in new[] { "water", "fill", "hoe" })
                foreach (int plots in new[] { 0, 5 })
                    foreach (var seen in new[] { allOut, new List<bool> { false, true, false, false, false } })
                    {
                        bool fieldOld = AIFarmPlotOrder.FieldToWalk(area, seen, out int2 fOld);
                        bool oldAway = hoeAway || mode != "fill" && plots > 0 && fieldOld;
                        bool fieldNew = AIFarmPlotOrder.FieldToWalk(area, seen, out int2 fNew);
                        bool newAway = hoeAway || (mode != "fill" && plots > 0 && fieldNew);
                        same &= oldAway == newAway && (!fieldOld || fOld.Equals(fNew));
                        bool expect = hoeAway || mode != "fill" && plots > 0 && ReferenceEquals(seen, allOut);
                        awayRows &= newAway == expect;
                        if (mode == "fill") continue;
                        bool told = AIFarmPlotOrder.EmptyVerdict(new AIFarmPlotOrder.EmptyIn { Mode = mode, Away = newAway }, out string code, out bool hold);
                        awayRows &= !newAway || told && code == "away" && !hold;
                    }
        Program.Check(walk && notNearest && partSeen && same && awayRows,
            $"FDE1. FieldToWalk: all out of view -> the centre plot ({centre.x},{centre.y}) {walk}, not the nearest out of view ({nearest[0].x},{nearest[0].y}) {notNearest}; one in view / no plot -> none {partSeen}; old and new Away agree {same}; Away only with hoeAway or a step but fill, plots > 0 and the whole area out of view, told as 'away' without a hold {awayRows}");
        // the product's call: EmptyFacts asks FieldOutOfViewForScript over FieldTiles x where x GoalWhere, and its 'away' words name that centre
        string farm = Src("AIFarm.cs").Replace("\r\n", "\n"), script = Src("AIBrain.FarmScript.cs");
        int ef = farm.IndexOf("private static bool EmptyFacts(", StringComparison.Ordinal);
        string empty = ef < 0 ? "" : farm.Substring(ef, Math.Max(0, farm.IndexOf("private static List<SeedSlot> SeederSlots(", ef, StringComparison.Ordinal) - ef));
        var farmRoot = RoslynRules.Parse("AIFarm.cs");
        string fov = RoslynRules.FindMethod(farmRoot, "FieldOutOfViewForScript").ToFullString().Replace("\r\n", "\n");
        bool call = empty.Contains("Away = hoeAway || (request.Mode != \"fill\" && snap.plots > 0 && FieldOutOfViewForScript(request, me, out field, out _)),")
            && empty.Contains("bool hoeAway = DesignatedHoeEmpty(request, out string hoeAwayWhy);")
            && empty.Contains("case \"away\": why = hoeAway ? $\"지정한 일굴 칸이 화면 밖이고 이동할 수 없음 — {hoeAwayWhy}\" : $\"범위의 밭이 모두 화면 밖이고 ({field.x},{field.y})로 가는 길을 찾지 못함\"; break;")
            && !farm.Contains("FieldOutOfView(request") && !farm.Contains("bool FieldOutOfView(")
            && fov.Contains("string upper = GoalWhere(request);") && fov.Contains("foreach (var t in FieldTiles(me))")
            && fov.Contains("if (!InWhere(t, request.Where) || !InWhere(t, upper)) continue;") && fov.Contains("bool v = AIVision.CanSee(me, t);")
            && fov.Contains("return AIFarmPlotOrder.FieldToWalk(area, seen, out centre);")
            && script.Contains("if (mode != \"fill\" && snap.plots > 0 && AIFarm.FieldOutOfViewForScript(request, o.pos, out int2 fieldCentre, out var fieldOut))")
            && script.Contains("var fieldTargets = new List<int2> { fieldCentre };");
        Program.Check(call, $"FDE2. the product's empty facts: Away = hoeAway || (not fill && plots > 0 && FieldOutOfViewForScript), the area FieldTiles x where x GoalWhere by the view, the told plot its FieldToWalk centre (the script walks to the same centre first); the designated hoe's reason kept (wiring {call})");
        // the checked plots: the script's writes are the only ones (NotePlotsChecked, the no-way note) and the count told is what they wrote
        var fc = new FarmChecked();
        string step = FarmChecked.StepKey("water", "", "rect:0,0,4,0");
        fc.Begin(step, 0f);
        fc.Note(step, new[] { new int2(0, 0), new int2(1, 0), new int2(2, 0) }, 1f);
        fc.Note(step, new[] { new int2(1, 0), new int2(2, 0) }, 2f);
        fc.NoteNoWay(step, new int2(4, 0), 3f);
        bool counts = fc.Count(step, 4f) == 4 && fc.NoWay(step, 4f) == 1 && fc.Count(FarmChecked.StepKey("harvest", "", ""), 4f) == 0;
        var noteCalls = System.Text.RegularExpressions.Regex.Matches(farm, @"S\.checkedPlots\.Note\(").Count;
        var noWayCalls = System.Text.RegularExpressions.Regex.Matches(farm, @"S\.checkedPlots\.NoteNoWay\(").Count;
        bool writers = noteCalls == 1 && RoslynRules.FindMethod(farmRoot, "NotePlotsChecked").ToFullString().Contains("S.checkedPlots.Note(step, inViewPlots, now,")
            && noWayCalls == 1 && RoslynRules.FindMethod(farmRoot, "NoteUncheckedNoWay").ToFullString().Contains("S.checkedPlots.NoteNoWay(")
            && empty.Contains("int checkedN = S.checkedPlots.Count(step, nowT), noWay = S.checkedPlots.NoWay(step, nowT);")
            && empty.Contains("이 단계에서 확인한 밭 {checkedN}칸 모두 할 칸 없음");
        Program.Check(counts && writers, $"FDE3. the checked plots told equal the plots written: 3 + 2 overlapping + 1 no way -> 4 checked, 1 no way {counts}; one Note (NotePlotsChecked) and one NoteNoWay writer, EmptyFacts reads their count ({noteCalls}, {noWayCalls}) {writers}");
        // read-only: the script's pick reads the facts with recordAct false and the unchecked plots without a note; the one record is
        // RecordEmptyActNow (its note, then its write) at the script's end
        string read = RoslynRules.FindMethod(farmRoot, "ReadEmptyFactsForScript").ToFullString();
        string unchecked_ = RoslynRules.FindMethod(farmRoot, "UncheckedPlotsReadOnly").ToFullString();
        int efCalls = System.Text.RegularExpressions.Regex.Matches(farm, @"[^ ]EmptyFacts\(w, p,").Count;
        bool readOnly = read.Contains("EmptyFacts(w, p, me, effReq, read, out string eKey, out string eText, out _, recordAct: false)") && efCalls == 1
            && !read.Contains("NoteEmptyAct(") && !read.Contains("EmptyActWrite(") && !read.Contains("RecordEmptyActNow(")
            && !unchecked_.Contains(".Note(") && !unchecked_.Contains("NoteNoWay(")
            && empty.Contains("if (recordAct) NoteEmptyAct(") && empty.Contains("if (recordAct && code == \"0\" && request.Mode == \"plant\") NoteEmptyGroundMismatch(")
            && !script.Contains("AIFarm.EmptyActWrite(") && script.Contains("AIFarm.RecordEmptyActNow(server, player, effReq, box.Snap, box.ObsPos, d.EmptyActCode, d.BlockedWhy, f?.EmptyActKey ?? \"\");");
        Program.Check(readOnly, $"FDE4. read-only: ReadEmptyFactsForScript is EmptyFacts' one caller with recordAct false and no note or write, UncheckedPlotsReadOnly notes nothing; the record is the script's RecordEmptyActNow ({efCalls} caller) {readOnly}");
    }
}
