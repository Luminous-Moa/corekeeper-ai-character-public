// CRF: 실행층 정비 ① 구현 2 검수 반영 (impl-2-review.md) — behaviour checks for what the review found: place walks to a far place,
// walking ① steps are progress (only the 'continue' row in the build), a done skill is progress, the idle work keeps what it
// started (a give / an ore to its end), '지금 할 수 있는 일' counted on one bag, the receive / C5 decisions as values (M3 · M4 · M5),
// P2 not counting the same ore / share twice, estimated recipes said and not filled.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class CraftReviewFixTests
{
    static readonly CraftScriptParams P = CraftScriptParams.Default;
    static CraftRow R(string role, string key, string kind = "x") => new CraftRow { Kind = kind, Key = key, ExKey = key, Role = role };
    static CraftRow Cont(string key) => new CraftRow { Kind = "continue", Key = key, ExKey = key };
    static CraftFacts F(GoalKind step, float now, string mode = "", string running = "", float dist = -1f, bool going = false, int done = 0)
        => new CraftFacts { Step = step, Mode = mode, Now = now, RunningKey = running, StepKey = "s1", Hp = 100, MaxHp = 100, Hunger = 80, TargetDist = dist, Going = going, Done = done };
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run()
    {
        // ---- 1: a far place — only the walk to it is offered: walk, never blocked at the first look
        var rows = new List<CraftRow> { R(CraftRole.StationWalk, "dig:30,4", "dig") };
        var p = new CraftScriptState(1).Decide(rows, F(GoalKind.Place, 0), P);
        Program.Check(!p.Blocked && p.Index == 0 && p.Rule == "C5-놓을곳으로", "review 1: place with only the walk to the place → walk there (not '놓을 칸 후보 없음')");
        // ---- 2: a put to an out-of-view furnace — the walk picked, then the build offers only 'continue'; 90 s of walking nearer
        var st = new CraftScriptState(1);
        rows = new List<CraftRow> { R(CraftRole.StationWalk, "dig:80,0", "dig") };
        p = st.Decide(rows, F(GoalKind.Smelt, 0, "put", dist: 80f, going: true), P);
        bool blocked = p.Blocked; string rules = p.Rule;
        for (int t = 5; t <= 90; t += 5)
        {
            var r2 = new List<CraftRow> { Cont("dig:80,0") };
            p = st.Decide(r2, F(GoalKind.Smelt, t, "put", running: "dig:80,0", dist: 80f - t * 0.8f, going: true), P);
            blocked |= p.Blocked; rules += "," + p.Rule;
        }
        Program.Check(!blocked && st.StallSteps == 0 && p.Rule == "C-하던일계속", "review 2: a smelt put walking 90 s to an out-of-view furnace (only 'continue' in the build, nearer each look) is never blocked: " + rules.Split(',').Distinct().Aggregate((a, b) => a + "," + b));
        // standing still on the way: still caught (the clock is not gone)
        st = new CraftScriptState(1);
        p = st.Decide(rows, F(GoalKind.Smelt, 0, "put", dist: 80f, going: true), P);
        for (int t = 5; t <= 40; t += 5) p = st.Decide(new List<CraftRow> { Cont("dig:80,0") }, F(GoalKind.Smelt, t, "put", running: "dig:80,0", dist: 60f, going: true), P);
        Program.Check(st.StallSteps >= 1 || p.Blocked, "review 2: standing at 60 tiles for 30 s is still no progress (the self-recovery step comes)");
        // place: a placed tile (Done) is progress; a skill that ended done is progress (impl-2 #6 now in the code)
        Program.Check(CraftScriptState.Progressed(new CraftFacts { Step = GoalKind.Place, Done = 0 }, new CraftFacts { Step = GoalKind.Place, Done = 1 })
            && CraftScriptState.Progressed(new CraftFacts { Step = GoalKind.Place, TargetDist = 9f }, new CraftFacts { Step = GoalKind.Place, TargetDist = 5f, Going = true })
            && CraftScriptState.Progressed(new CraftFacts { Step = GoalKind.Smelt, Mode = "put", TargetDist = 9f }, new CraftFacts { Step = GoalKind.Smelt, Mode = "put", TargetDist = 5f, Going = true }),
            "review 2: place counts placed tiles and its walk; smelt put its walk");
        // (the done-end scene moved to CRF2: a done end is progress only with the step's own gain — 반영 확인 A)
        // 6: a put whose station must be cleared first / a sent press to confirm
        Program.Check(new CraftScriptState(1).Decide(new List<CraftRow> { R(CraftRole.SmeltTake, "smelt:clear:1", "smelt") }, F(GoalKind.Smelt, 0, "put"), P).Rule == "C2-먼저비우기"
            && new CraftScriptState(1).Decide(new List<CraftRow> { R(CraftRole.SmeltWait, "smeltwait:confirm:1", "smeltwait") }, F(GoalKind.Smelt, 0, "put"), P).Rule == "C2-확인기다림",
            "review 6: smelt put with only a clear row (another material / result in the station) or a confirm wait → that row, not blocked");
        // brain: the running skill's row is its own target, never the continue row
        string cs = Src("AIBrain.CraftScript.cs");
        Program.Check(cs.Contains("if (run.Pick0.Target(cur.Key, o.pos.x, o.pos.z, out float pd))") && cs.Contains("c.key == cur.Key && c.kind != \"continue\"")
            && cs.Contains("f.Done = Goal.mode == \"take\" ? got : put;") && cs.Contains("f.Done = AIPlaceGoal.PlacedSinceStart(Goal.item);") && cs.Contains("errand ? c.inventory.errandTile.x : 0"),
            "review 2 (wiring): the distance is to the started row's own tile (a chest errand: its chest), never the continue row; smelt and place fill Done");

        // ---- 3: the idle work keeps what it started
        var idle = new IdleWorkState(); idle.Start("막힘", 0f, new[] { new IdleGive { Item = "CopperHelm", Count = 1, Recipient = "Luminous" } });
        var f = new IdleFacts { InBase = true, RecipientVisible = n => true, InBag = i => 1, WaitRow = 0, ContRow = 1 };
        var d = AIIdleWork.Decide(idle, f, IdleWorkParams.Default); idle.Running = d.Give;
        var seen = new List<string> { d.Action };
        for (int t = 5; t <= 30; t += 5) { f.Now = t; f.RunningOwn = true; seen.Add(AIIdleWork.Decide(idle, f, IdleWorkParams.Default).Action); }
        idle.GiveEnded(true, 31f, IdleWorkParams.Default); f.RunningOwn = false; f.Now = 32f;
        var last = AIIdleWork.Decide(idle, f, IdleWorkParams.Default);
        Program.Check(seen[0] == "give" && seen.Skip(1).All(a => a == "keep") && idle.Gives.Count == 0 && last.Action == "wait",
            "review 3: an idle give walking to its recipient is kept every heartbeat (keep = continue) until it ends; given → off the list: " + string.Join(",", seen) + "," + last.Action);
        var ore = new IdleWorkState(); ore.Start("막힘", 0f, null);
        var of = new IdleFacts { InBase = false, WaitRow = 0, ContRow = 5 }; of.Ores.Add((3, "CopperOre", false));
        var od = AIIdleWork.Decide(ore, of, IdleWorkParams.Default);
        of.Ores.Clear(); of.Ores.Add((4, "CopperOre", false)); of.RunningOwn = true;   // the build no longer offers the ore being mined; another one is nearer
        var od2 = AIIdleWork.Decide(ore, of, IdleWorkParams.Default);
        Program.Check(od.Action == "gather" && od.Row == 3 && od2.Action == "keep" && od2.Row == 5, "review 3: an ore being mined is kept (no switching to the next nearest every 5 s)");
        Program.Check(cs.Contains("f.RunningOwn = AIIdleWork.RunningOwn(running?.Key, run.IdleRunKey);") && cs.Contains("run.IdleRunKey = AIIdleWork.RunKeyAfter(d.Action, c.kind, c.key, run.IdleRunKey);"),
            "review 3 (wiring): the idle work knows the skill it started and the build's continue row");

        // ---- 5: '지금 할 수 있는 일' on one bag (r#15: bars 10; helm 6, chest 8, pants 7, sword 5)
        var crafts = new List<(string, IList<(string, int)>)> {
            ("craft CopperHelm 1", new List<(string, int)> { ("CopperBar", 6) }), ("craft CopperBreastArmor 1", new List<(string, int)> { ("CopperBar", 8) }),
            ("craft CopperPantsArmor 1", new List<(string, int)> { ("CopperBar", 7) }), ("craft CopperSword 1", new List<(string, int)> { ("CopperBar", 5) }) };
        string can = AIPlanSmeltWait.CanDoText("CopperBar", 10, crafts, new Dictionary<string, int> { ["CopperBar"] = 10 });
        Program.Check(can == "가방 CopperBar 10 — 앞 단계부터 차례로 한 가방에서 셈: craft CopperHelm 1 가능(CopperBar 6)", "review 5: counted in order on one bag — the helm only (4 bars left: none of the rest): " + can);

        // ---- 7: the receive / C5 decisions as values (M3 · M4 · M5)
        Program.Check(AIPlanReceive.Recheck(true, true, false) && AIPlanReceive.Recheck(true, false, true) && !AIPlanReceive.Recheck(true, false, false) && !AIPlanReceive.Recheck(false, true, true),
            "M3: step 1 is checked again when it was short or P2 put a step first (switch on only)");
        Program.Check(AIPlanReceive.After(null) == AIPlanReceive.Branch.Start && AIPlanReceive.After("가방에 없음") == AIPlanReceive.Branch.Salvage && AIPlanReceive.After("모르는 품목") == AIPlanReceive.Branch.Salvage,
            "M3: any error of that check goes to the give-first (P3), short or not (지킬 것 4)");
        var fs1 = AIPlanReceive.FailSteps(true); var fs0 = AIPlanReceive.FailSteps(false);
        Program.Check(string.Join(",", fs1) == "EndGoal,CancelChoices,StopBody,CannotStartNoAdvance,QueueReport" && string.Join(",", fs0) == "CannotStartNoAdvance,QueueReport",
            "M4: the fail branch ends the goal that ran first (ClearGoal + CancelPendingChoices + Stop), then 'cannot start' without Advance, the report queued: " + string.Join(",", fs1));
        string pm = Src("AIPlanner.Materials.cs"), pl = Src("AIPlanner.cs");
        Program.Check(pm.Contains("foreach (var step in AIPlanReceive.FailSteps(AIBrain.Goal.IsReal))") && pm.Contains("case AIPlanReceive.FailStep.EndGoal: AIGoals.ClearGoal(") && pm.Contains("var all = AIPlanReceive.C5Inserts(f, st, out bool filled);")
            && pl.Contains("AIPlanReceive.Recheck(AITestSwitches.CraftScript, firstShort != null, !ReferenceEquals(S.Plan.Current, first)))") && pl.Contains("if (AIPlanReceive.After(recheck) == AIPlanReceive.Branch.Salvage)"),
            "M3 · M4 · M5 (wiring): Apply, ReceiveFailed and C5 carry out these values");
        var w = new PlanWorld { Craft = (i, wh) => i == "CopperSword" ? new PlanCraftCost { Costs = { ("CopperBar", 5) } } : null, Smelt = (o, wh) => o == "CopperBar" ? new PlanSmeltCost { Station = "station:Furnace@0,-2", Input = "CopperOre", Seconds = 7f } : null };
        w.BagMaterial["CopperBar"] = 2; w.BagTotal["CopperBar"] = 2; w.BagMaterial["CopperOre"] = 1; w.BagTotal["CopperOre"] = 1;
        var sword = new PlanStep("craft", "CopperSword", 1, "station:Anvil@1,0");
        var part = AIPlanMaterials.Fill(new List<PlanStep> { sword }, w);
        var ins = AIPlanReceive.C5Inserts(part, sword, out bool filled);
        w.BagMaterial["CopperOre"] = 3; w.BagTotal["CopperOre"] = 3;
        var full = AIPlanMaterials.Fill(new List<PlanStep> { sword }, w);
        var ins2 = AIPlanReceive.C5Inserts(full, sword, out bool filled2);
        Program.Check(part.Inserted && !filled && ins.Count == 0 && filled2 && ins2.Count == 2, "M5: C5 puts preparation in only when it fills the step (ore 1 for 3 short: nothing, P3; ore 3: put + take)");

        // ---- 11 · 15: P2 does not use the same ore / share twice; an estimated recipe is said, not filled
        w = new PlanWorld { Craft = (i, wh) => new PlanCraftCost { Costs = { ("CopperBar", 5) } }, Smelt = (o, wh) => o == "CopperBar" ? new PlanSmeltCost { Station = "station:Furnace@0,-2", Input = "CopperOre", Seconds = 7f } : null };
        w.BagMaterial["CopperBar"] = 0; w.BagMaterial["CopperOre"] = 5;
        var two = AIPlanMaterials.Fill(new List<PlanStep> { new PlanStep("craft", "CopperSword", 1, "station:Anvil@1,0"), new PlanStep("craft", "CopperHelm", 1, "station:Anvil@1,0") }, w);
        int puts = two.Steps.Count(s => s.Do == "smelt" && s.Mode == "put");
        Program.Check(puts == 1 && two.Steps.First(s => s.Mode == "put").Count == 5 && two.After.DirectByItem.ContainsKey("CopperBar"), "review 11: ore 5 for two crafts of 5 bars each — one put of 5, the second craft stays short (no second put with the same ore)");
        w.Craft = (i, wh) => new PlanCraftCost { Costs = { ("CopperBar", 5) }, Estimated = true };
        var est = AIPlanMaterials.Fill(new List<PlanStep> { new PlanStep("craft", "CopperSword", 1, "station:Anvil@1,0") }, w);
        Program.Check(!est.Inserted && est.Before.Short && AIPlanMaterials.ShortText(est.Before).Contains("레시피 추정"), "review 15: an estimated recipe's shortage is said (marked '추정'), never filled by P2");
        // ---- 10 · 12 · 13 · 18 (wiring)
        Program.Check(cs.Contains("|| AIPlanner.SalvagingGoal(Goal);") && pl.Contains("S.PlanDrop.Clear();   // 실행층 정비 ① 검수 반영 12") && pl.Contains("if (S.Plan.Active || AIBrain.Goal.IsReal) return;") && pl.Contains("S.HeldWatch, S.Idle.Active);")
            && cs.Contains("g.kind == GoalKind.Give && CraftScriptInCharge || g == null && AIPlanner.Idle.Running != null"),
            "review 10 · 12 · 13 · 18: the give-first's grace kept; plan_dropped cleared at auto on; the idle work with auto off too, watched (사용자 플레이 3 A replaced 13); the give limits only while the rules run it");
    }
}
