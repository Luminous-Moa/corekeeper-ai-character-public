// UP3: 사용자 플레이 3 제작·건네기 실행기 결함 (2026-11-12, user-play3-craft-analysis.md 8장 A·B①·D·E·F·G·H·I) — the scenes of the
// two games' logs (2부 evidence-user-play3\Player.log, 1부 Player-prev.log) in Core values and the wiring's source (the brain
// tick itself does not run here):
//   A  2부: the host's chat runs every member with auto off ('PLANNER: auto on' 0) — after a stop no IDLE line, and Grok's
//      decision model picked 25 times out of a fight while the answer was awaited (825~920, 2314.6~2738.7).
//   B① 2부 t=571.2 Grok: a craft with no where read as '레시피 추정' (and every short step: ReadRecipe answers false then), so P2 / C5
//      put no smelt in although ore 6 was in the bag and a furnace in view.
//   I  2부 t=220.9 Grok: craft Torch (hand) blocked with no shortage in its words — the facts counted the estimate.
//   D  2부 2215 Claude: gave the old helm (4/45) of a lower slot instead of the new one it had just made.
//   E  2부 1042.6 / 2982.4 ChatGPT: a hold of what was already in hand ended blocked.
//   F  2부 882.6 ChatGPT: a plan with a recipe the executor cannot make (WaterCan) was taken; the step ended blocked.
//   WC 2026-11-15: that refusal was the output rule (initialAmount 0) read for a non-stackable item — a WaterCan is makeable now.
//   H  2부 560.7 Grok: 'waiting beside the station' 11.3 tiles away from it.
//   G  1부 1215.5 Gemini: plan #12's give-first put down again the sword plan #11 had left on the floor (it came back).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class Play3FixTests
{
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static string Between(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return ""; int j = s.IndexOf(b, i + a.Length, StringComparison.Ordinal); return j < 0 ? "" : s.Substring(i, j - i); }

    public static void Run() { A(); A2(); B(); I(); D(); E(); F(); WC(); H(); G(); }

    // A: the idle work with auto off. 2부 t=571.2 Grok: craft CopperMiningPick blocked → goal_stalled → the plan stopped, report #… sent
    // (plan source llm:grok#…, auto off); the next answer came 27 s later. Before: IdleStart returned on !Auto, no IDLE line.
    static void A()
    {
        string pl = Src("AIPlanner.cs");
        string idle = Between(pl, "private static void IdleStart(World server, Entity player, string why, bool afterDone = false)", "// 사용자 플레이 3 G: the item was left");
        Program.Check(idle.Contains("if (S.Plan.Active || AIBrain.Goal.IsReal) return;") && !idle.Contains("!Auto"),
            "A: the idle work starts after a stop whatever the mode (2부 ran with auto off all game: no IDLE line before)");
        // the stop is reported with auto off (the plan's goals carry its source) — the answer the idle work waits for exists
        Program.Check(pl.Contains("if (!Auto && string.IsNullOrEmpty(source)) return;   // a real goal ended"),
            "A: the stop of a plan step is reported with auto off too (only a goal with no source returns there) — so there is an answer to wait for");
        // 검수 반영 13's worry: with auto off nothing asked again after a keep answer; the idle work is watched now
        Program.Check(!AIPlanRules.Watching(false, false, false, false) && AIPlanRules.Watching(false, false, false, false, true),
            "A: auto off, no goal, no plan — not watched as before; with the idle work running it is watched (the periodic look asks again after a keep)");
        Program.Check(pl.Contains("AIPlanRules.Watching(Auto, AIBrain.Goal.IsReal, S._planNext || S.Plan.Paused != null, S.HeldWatch, S.Idle.Active)"),
            "A wiring: the planner's Watching counts the idle work");
        Program.Check(AIPlanRules.MayRetry(AIPlanRules.Watching(false, false, false, false, true), "goal_stalled", 0) && !AIPlanRules.MayRetry(AIPlanRules.Watching(false, false, false, false), "goal_stalled", 0)
            && PlanInbox.PeriodicDue(140f, 0f, 120f, false, false),
            "A: 2부 Grok's bridge timeouts (2314.6~): a failed stop report is sent again while the idle work runs; the 120 s look comes round");
        // out of a fight the idle work picks from the build: the no-goal gate lets it through, and no model is asked (K9 / csNow)
        Program.Check(!AIRunGate.IdleHold(false, true, false, false, false, true, false, false, true) && AIRunGate.IdleHold(false, true, false, false, false, false, false, false, false),
            "A: an issue trigger with no goal ('새 적 보임 … 목표 없음', '묶음 채집: 새로 보이는') — the idle work's build goes through the gate (and is the idle work's, not the model's)");
        string loop = Src("AIBrain.Loop.cs"), cs = Src("AIBrain.CraftScript.cs");
        Program.Check(loop.Contains("bool ssNow = StepScriptInCharge();") && Src("AIBrain.StepScript.cs").Contains("InCharge = () => CraftScriptInCharge || IdleInCharge || TidyWaitInCharge,")   /* 이동탐험 커밋 1: csNow is the area table's InCharge; 안 쓰는 물건 정리 X2 ⑥ 원문 맞춤 */ && cs.Contains("private static bool CraftScriptDecides(bool prefetch) => !prefetch && (CraftScriptInCharge || IdleInCharge || TidyWaitInCharge);")
            && cs.Contains("internal static bool IdleInCharge => AITestSwitches.CraftScript && !Goal.IsReal && AIPlanner.Idle.Active && !S._cmOn && !S._inCombat"),
            "A: while the idle work is in charge out of a fight the build is decided by code (decision-model calls 0); a fight still goes to the model");
        // 검수 반영 3: outside the base the idle work mines a visible ore; two keeps in a row to the periodic look, or 10 minutes, lower it to standing
        var P = IdleWorkParams.Default; var st = new IdleWorkState(); st.Start("craft CopperMiningPick 1: blocked", 571.2f, null, new[] { "CopperOre" });
        IdleFacts Out(float now, bool running = false) => new IdleFacts { Now = now, InBase = false, Ores = new List<(int, string, bool)> { (3, "CopperOre", false) }, WaitRow = 0, RunningOwn = running, ContRow = running ? 1 : -1 };
        Program.Check(AIIdleWork.Decide(st, Out(600f), P).Action == "gather" && !st.PeriodicAnswer("keep", P) && AIIdleWork.Decide(st, Out(720f), P).Action == "gather"
            && st.PeriodicAnswer("keep", P) && AIIdleWork.Decide(st, Out(840f), P).Action == "wait" && AIIdleWork.Decide(st, Out(840f, true), P).Action == "wait",
            "A (review 3): outside the base — mining the ore; one keep to the periodic look goes on; the second in a row lowers it to standing (an ore being mined is not kept)");
        var st2 = new IdleWorkState(); st2.Start("x", 571.2f, null);
        st2.PeriodicAnswer("keep", P); st2.PeriodicAnswer("ask", P); st2.PeriodicAnswer("keep", P);
        Program.Check(AIIdleWork.Decide(st2, Out(900f), P).Action == "gather" && AIIdleWork.Decide(st2, Out(571.2f + P.LowerAfterSeconds + 1f), P).Action == "wait" && P.LowerKeeps == 2,
            "A (review 3): keeps not in a row (an ask between) do not lower it; 10 minutes after the start it stands anyway");
        var st3 = new IdleWorkState(); st3.Start("x", 0f, new[] { new IdleGive { Item = "CopperSword", Count = 1, Recipient = "host" } }); st3.PeriodicAnswer("keep", P); st3.PeriodicAnswer("keep", P);
        var inBase = new IdleFacts { Now = 10f, InBase = true, RecipientVisible = _ => true, InBag = _ => 1, WaitRow = 0 };
        Program.Check(AIIdleWork.Decide(st3, inBase, P).Action == "give" && st3.Lowered(10f, P),
            "A (review 3): lowered, inside the base a give left still goes (only the ore mining outside is lowered)");
        Program.Check(pl.Contains("if (_reqTrigger == \"periodic\" && S.Idle.PeriodicAnswer(a.decision, IdleWorkParams.Default))") && pl.Contains("if (holdMeaning == HoldMeaning.Refuse && _reqTrigger == \"periodic\") S.Idle.PeriodicAnswer(\"hold\", IdleWorkParams.Default);")
            && pl.Contains("else if (watching && PlanInbox.PeriodicDue(now, S._lastPlanAt, Period, _pendingTrigger != null, S._down != null)) Report(server, player, \"periodic\");"),
            "A wiring (review 3): the answers to the periodic look count (keep / ask, a declining hold); the periodic look itself is unchanged");
        // craftscript.off: IdleStart returns first, so Idle.Active stays false and Watching is as before
        Program.Check(idle.IndexOf("if (!AITestSwitches.CraftScript) return;", StringComparison.Ordinal) >= 0
            && idle.IndexOf("if (!AITestSwitches.CraftScript) return;", StringComparison.Ordinal) < idle.IndexOf("if (S.Plan.Active || AIBrain.Goal.IsReal) return;", StringComparison.Ordinal),
            "A off: with craftscript.off the idle work never starts (S.Idle.Active false), so Watching and every call are as before");
    }

    // A2 (사용자 결정): 2부 Claude plan #49 (host's chat, auto off) ended well at 2218.5 — 'plan of 4 steps done', one plan_done report, and
    // then nobody asked again (Watching false) until the host spoke. Now the idle work starts after a well-ended plan / goal with auto off.
    static void A2()
    {
        Program.Check(AIIdleWork.StartAfterDone(false, true, false, false, false, "llm:claude#49") && AIIdleWork.StartAfterDone(false, true, false, false, false, "host"),
            "A2: auto off, a plan (llm:…) or a host /ai goal (host) ended well, nothing running — the idle work starts");
        Program.Check(!AIIdleWork.StartAfterDone(true, true, false, false, false, "llm:claude#49") && !AIIdleWork.StartAfterDone(false, false, false, false, false, "llm:claude#49")
            && !AIIdleWork.StartAfterDone(false, true, true, false, false, "llm:claude#49") && !AIIdleWork.StartAfterDone(false, true, false, true, false, "llm:claude#49")
            && !AIIdleWork.StartAfterDone(false, true, false, false, true, "llm:claude#49") && !AIIdleWork.StartAfterDone(false, true, false, false, false, ""),
            "A2: not with auto on (watched anyway, unchanged), not for a stop (that path starts it already), not while a plan / goal runs, not twice, not for an end nobody is told");
        // watched: the end report (plan_done) is the first call; the periodic look comes 120 s after it (sent at 2218.5), never at once
        var P = IdleWorkParams.Default; var st = new IdleWorkState(); st.Start("give WoodPantsArmor 1 Luminous: 끝남", 2218.5f, null);
        Program.Check(AIPlanRules.Watching(false, false, false, false, st.Active) && !PlanInbox.PeriodicDue(2219f, 2218.5f, 120f, false, false) && PlanInbox.PeriodicDue(2338.6f, 2218.5f, 120f, false, false),
            "A2: watched while the idle work runs; the first periodic look is due 120 s after the end report (no second call at once)");
        IdleFacts Out(float now) => new IdleFacts { Now = now, InBase = false, Ores = new List<(int, string, bool)> { (2, "CopperOre", false) }, WaitRow = 0 };
        Program.Check(AIIdleWork.Decide(st, Out(2339f), P).Action == "gather" && !st.PeriodicAnswer("keep", P) && st.PeriodicAnswer("keep", P) && AIIdleWork.Decide(st, Out(2580f), P).Action == "wait",
            "A2: outside the base it mines a visible ore; two keeps in a row to the periodic look lower it to standing (as after a stop)");
        string pl = Src("AIPlanner.cs");
        string end = Between(pl, "public static void OnGoalEnded(", "private static bool UpperAskable(");
        int iStart = end.IndexOf("if (AITestSwitches.CraftScript && AIIdleWork.StartAfterDone(Auto, done, S.Plan.Active, AIBrain.Goal.IsReal, S.Idle.Active, source)) IdleStart(server, player, $\"{goalText}: 끝남\", true);", StringComparison.Ordinal);
        Program.Check(iStart >= 0 && iStart < end.IndexOf("Report(server, player, trigger);", StringComparison.Ordinal) && iStart > end.IndexOf("S.Plan.Clear();", StringComparison.Ordinal),
            "A2 wiring: after the plan is cleared (or a host goal ended), before its end report — so the report is the first call and Watching holds after it; craftscript.off: never");
        string idle = Between(pl, "private static void IdleStart(World server, Entity player, string why, bool afterDone = false)", "// 사용자 플레이 3 G: the item was left");
        Program.Check(idle.Contains("if (!afterDone) S._p3StoppedAt = S.Plan.StoppedAt;") && idle.Contains("if (!afterDone) { Add(S.Plan.StoppedAt);"),
            "A2: a well-ended plan is no stop (5-6's O is not touched) and leaves no gives of a stopped plan");
    }

    // B①: 2부 t=571.2 Grok — the C5 recheck of 'craft CopperMiningPick 1' (no where): "CopperBar need 2 have 0 (가방 0, 제작대 곁 상자 0,
    // 레시피 추정) fill=none left=2" while the bag held CopperOre 6 (save 568.4: 8:CopperOrex6), Furnace@-1,-3 in view, and the brain's
    // own preparation (11176) read "제작대 CopperWorkbench (4,1) 5.1칸 실제 레시피 재료 CopperBar 2개 더 필요".
    static readonly List<(string key, bool makes, bool manual, float dist)> View571 = new List<(string, bool, bool, float)>
    {
        ("station:Furnace@-1,-3", false, false, 9.4f),            // makes CopperBar, an auto process station (never a craft station)
        ("station:WoodenWorkBench@2,-1", false, true, 8.2f),
        ("station:CopperWorkbench@4,1", true, true, 5.1f),
        ("station:WoodenWorkBench@3,0", false, true, 7.0f),
    };
    static PlanWorld World571(bool estimated)
    {
        var w = new PlanWorld
        {
            Craft = (i, wh) => i == "CopperMiningPick" ? new PlanCraftCost { Costs = { ("CopperBar", 2) }, OutPerCall = 1, Estimated = estimated } : null,
            Smelt = (o, wh) => o == "CopperBar" ? new PlanSmeltCost { Station = "station:Furnace@-1,-3", Input = "CopperOre", Per = 1, Seconds = 7f } : null,
        };
        w.BagMaterial["CopperOre"] = 6; w.BagTotal["CopperOre"] = 6; w.BagMaterial["CopperBar"] = 0; w.BagMaterial["CopperMiningPick"] = 0;
        w.StationShare["station:Furnace@-1,-3|CopperBar"] = 0;   // the 1 bar Claude took at 567.9
        return w;
    }
    static void B()
    {
        Program.Check(CraftStepRecipe.At(null, false, View571) == "station:CopperWorkbench@4,1",
            "B①: no where — the nearest station in view that makes it with its button (CopperWorkbench 5.1 tiles; the furnace and the wooden benches do not)");
        Program.Check(CraftStepRecipe.At(null, true, View571) == CraftStepRecipe.Hand && CraftStepRecipe.At("hand", false, null) == CraftStepRecipe.Hand,
            "B① · I: no where and the hand makes it (220.9 Torch) — the hand's recipe; where=hand — the hand");
        var anvil = new List<(string, bool, bool, float)> { ("station:CopperAnvil@-4,-1", true, true, 1.9f) };
        Program.Check(CraftStepRecipe.At("station:CopperAnvil@-4,-1", false, anvil) == "station:CopperAnvil@-4,-1" && CraftStepRecipe.At("station:CopperAnvil@-4,-1", false, View571) == null
            && CraftStepRecipe.At(null, false, new List<(string, bool, bool, float)> { ("station:Furnace@-1,-3", true, false, 2f) }) == null,
            "B①: a named station in view is read (2314.5 Grok anvil 1.8 tiles); out of view, or only an auto process station — null (estimated as before)");
        // the walk with the real recipe (what CraftOf now hands over) fills the shortage: smelt put 2 → take 2 before the craft
        PlanStep craft = new PlanStep("craft", "CopperMiningPick", 1), hold = new PlanStep("hold", "CopperMiningPick", 1), gather = new PlanStep("gather", "CopperOre", 12);
        var rest = new List<PlanStep> { craft, hold, gather };
        var f = AIPlanMaterials.Fill(rest, World571(false));
        var ins = AIPlanReceive.C5Inserts(f, craft, out bool filled);
        Program.Check(filled && ins.Count == 2 && ins[0].Do == "smelt" && ins[0].Mode == "put" && ins[0].Count == 2 && ins[0].Where == "station:Furnace@-1,-3" && ins[1].Mode == "take" && ins[1].Count == 2
            && f.Before.Direct.Exists(d => d.Item == "CopperBar" && d.Need == 2 && !d.Estimated),
            "B①: 571.2 with the real recipe — C5 puts 'smelt put CopperBar 2 → smelt take CopperBar 2' (ore 6 in the bag, Furnace@-1,-3 as chosen now) before the craft: " + string.Join(" → ", ins.Select(x => x.Text)));
        var old = AIPlanMaterials.Fill(rest, World571(true));
        AIPlanReceive.C5Inserts(old, craft, out bool oldFilled);
        Program.Check(!oldFilled && AIPlanMaterials.LogLine(old).Contains("레시피 추정) fill=none left=2"),
            "B① (before): the same scene as an estimate is the log's 'no way to fill — … 레시피 추정) fill=none left=2' (검수 반영 15 still holds for a real estimate)");
        // wiring: P1's recipe is AICraft.StepRecipe; a short step's costs are kept (ReadRecipe fills its result before the shortage check)
        string mat = Src("AIPlanner.Materials.cs"), craftSrc = Src("AICraft.cs");
        string craftOf = Between(mat, "PlanCraftCost CraftOf(string item, string where)", "foreach (var s in steps)");
        Program.Check(craftOf.Contains("var sel = AICraft.StepRecipe(server, player, iid, at, out Entity read);") && craftOf.Contains("if (sel != null)") && !craftOf.Contains("AICraft.ReadRecipe(")
            && craftOf.Contains("c.Estimated = true;"),
            "B① wiring: P1 / P2 / C5 read the step's recipe through StepRecipe (no where too); the estimate only when it gives none");
        string step = Between(craftSrc, "public static AICraftSelection StepRecipe(", "\n    }\n");
        Program.Check(step.Contains("string at = CraftStepRecipe.At(where, HandRecipes(server, player).Contains(item), rows);")
            && step.Contains("ReadRecipe(server, player, station, item, 1, out var sel, out _);\n        return sel != null && sel.Costs.Count > 0 ? sel : null;")
            && craftSrc.Contains("result = snap;\n                if (shortages.Count > 0) { why = \"실제 재료 부족: \""),
            "B① wiring: StepRecipe keeps the recipe ReadRecipe read even when it answers false for a shortage (2314.5 / 1293.2: where named, the station 1.8 tiles, short → '레시피 추정' before)");
    }

    // I: 2부 t=220.9 Grok 'craft Torch 1' (no where) — BRAIN "craft exact Torch at hand: no option — 실제 재료 부족: Wood 1/3(가방·파우치 1,
    // 근처 상자 0), 2개 부족", yet DECISION #15 short=- and SCRIPT-BLOCKED why='정확 제작 후보도, 갈 제작대도, 놓을 제작대도 없음', C5 'short: none':
    // the facts and P1 counted the estimate (Wood 1 for one, the bag had 1). The rows of that look: no craft, no walk, no place row.
    static void I()
    {
        var rows = new List<CraftRow> { new CraftRow { Kind = "wait", Key = "wait", ExKey = "wait" }, new CraftRow { Kind = "eat", Key = "eat:FoodRation", ExKey = "eat:FoodRation" },
            new CraftRow { Kind = "gather_group", Key = "gather_group:Wood", ExKey = "gather_group:Wood" } };
        var f = new CraftFacts { Step = GoalKind.Craft, Now = 220.9f, StepKey = "9:craft Torch", Hp = 100, MaxHp = 100, Hunger = 70,
            ChestUnknown = true, MaterialShort = true, ShortText = "Wood 1/3(가방 1, 제작대 곁 상자 0)", ShortItem = "Wood" };
        var d = new CraftScriptState(1).Decide(rows, f, CraftScriptParams.Default);
        Program.Check(d.Blocked && d.BlockedWhy == "정확 제작 후보도, 갈 제작대도, 놓을 제작대도 없음 — 재료 부족: Wood 1/3(가방 1, 제작대 곁 상자 0)",
            "I: with the real hand recipe in the facts the blocked words carry the shortage like any other craft block: " + d.BlockedWhy);
        f.MaterialShort = false; f.ShortText = "";
        Program.Check(new CraftScriptState(1).Decide(rows, f, CraftScriptParams.Default).BlockedWhy == "정확 제작 후보도, 갈 제작대도, 놓을 제작대도 없음",
            "I (before): the estimate (Wood 1, bag 1) said not short — the log's words with no shortage");
        // P1 / C5 with the hand's real recipe: the shortage line the upper LLM gets (the plan's events, the C5 log)
        PlanStep torch = new PlanStep("craft", "Torch", 1);
        var w = new PlanWorld { Craft = (i, wh) => i == "Torch" ? new PlanCraftCost { Costs = { ("Wood", 3) } } : null };
        w.BagMaterial["Wood"] = 1; w.BagTotal["Wood"] = 1; w.BagMaterial["Torch"] = 0;
        var real = AIPlanMaterials.Fill(new List<PlanStep> { torch }, w);
        w.Craft = (i, wh) => i == "Torch" ? new PlanCraftCost { Costs = { ("Wood", 1) }, Estimated = true } : null;
        var est = AIPlanMaterials.Fill(new List<PlanStep> { torch }, w);
        Program.Check(AIPlanMaterials.LogLine(real).StartsWith("short (taken, told): Wood need 3 have 1 (가방 1, 제작대 곁 상자 0)") && AIPlanMaterials.ShortText(real.Before).Contains("Wood 2 모자람")
            && AIPlanMaterials.LogLine(est) == "short: none",
            "I: P1 / C5 with the hand's real recipe say 'Wood need 3 have 1' (the estimate said 'short: none', the log's 220.9 C5 line): " + AIPlanMaterials.LogLine(real));
        // wiring: the facts read the recipe through StepRecipe; the hand counts the chests near the character (the hand button's)
        string cs = Src("AIBrain.CraftScript.cs");
        string facts = Between(cs, "private static void CraftMaterialFacts(", "private static bool CraftScriptPickSafe(");
        Program.Check(facts.Contains("var sel = AICraft.StepRecipe(server, player, Goal.item, AILifeGoalForm.Text(where), out Entity read);")
            && facts.Contains("else m = AICraft.Materials(server, player, Goal.item, 1);") && facts.Contains("if (station != Entity.Null || hand) chest = AICraft.ChestMaterialCount(server, player, station, x.id);")
            && facts.Contains("if (where == \"\") f.ChestUnknown = true;"),
            "I wiring: the craft facts use the real recipe (the estimate only when nothing in view can be read); no where stays 'chests unknown' (no sure shortage), so only the words change");
        Program.Check(cs.Contains("string why = d.BlockedWhy + (string.IsNullOrEmpty(floor) ? \"\" : \" · \" + floor);") && cs.Contains("AIGoals.EndBlocked(server, player, now, why);") && cs.Contains("run.ShortItem = f.MaterialShort ? f.ShortItem : \"\";"),
            "I: the blocked words go up as the step's end (why_ended) and the short item feeds the repeat words (5-4) — AIPlanReport.cs is not touched");
    }

    // D: 2부 Claude plan #49 (2176.7 save: 2:WoodHelmx4 — 4/45 "곧 부서짐", 3:CopperSwordx233 — 233/250) made a new WoodHelm (slot 12,
    // 45/45) and CopperSword (slot 10, 250/250), then gave slots 2 and 3 (44738 · 44620; 2236.7 save still 10:CopperSwordx250,
    // 12:WoodHelmx45); the host: "이거 투구는 쓰던거잖아 깨지기 직전인데?" (45398).
    static void D()
    {
        var helm = AIGearWear.GiveOrder(new List<(int, int, int)> { (2, 4, 45), (12, 45, 45) });
        var sword = AIGearWear.GiveOrder(new List<(int, int, int)> { (3, 233, 250), (10, 250, 250) });
        Program.Check(helm.SequenceEqual(new[] { 12, 2 }) && sword.SequenceEqual(new[] { 10, 3 }),
            "D: the give rows go most durability first — the new helm (slot 12) before the old 4/45 (slot 2), the new sword (10) before 233/250 (3)");
        Program.Check(AIGearWear.GiveOrder(new List<(int, int, int)> { (8, 20, 0), (5, 30, 0) }).SequenceEqual(new[] { 5, 8 })
            && AIGearWear.GiveOrder(new List<(int, int, int)> { (9, 45, 45), (4, 45, 45) }).SequenceEqual(new[] { 4, 9 })
            && AIGearWear.GiveOrder(new List<(int, int, int)> { (7, 90, 90), (1, 60, 45) }).SequenceEqual(new[] { 1, 7 }),
            "D: things with no durability (Wood) and equal ones keep the slot order; a reinforced one (over its max) goes before a full one");
        // the ① rule takes the first give row: in this order, the new helm
        var rows = new List<CraftRow>
        {
            new CraftRow { Kind = "inventory", Key = "inventory:give:12:1:7", ExKey = "inventory:give:12:1:7", Role = CraftRole.Give },
            new CraftRow { Kind = "inventory", Key = "inventory:give:2:1:7", ExKey = "inventory:give:2:1:7", Role = CraftRole.Give },
        };
        var d = new CraftScriptState(1).Decide(rows, new CraftFacts { Step = GoalKind.Give, Now = 2215f, StepKey = "g", Hp = 100, MaxHp = 100, Hunger = 80 }, CraftScriptParams.Default);
        Program.Check(d.Index == 0 && d.Rule == "C7-건네기", "D: C7 takes the first give row — with the rows in durability order, slot 12 (45/45)");
        // 검수 반영 4: a drop (throwing away) of the same items goes the other way — the old helm 4/45 first
        Program.Check(AIGearWear.DropOrder(new List<(int, int, int)> { (12, 45, 45), (2, 4, 45) }).SequenceEqual(new[] { 2, 12 })
            && AIGearWear.DropOrder(new List<(int, int, int)> { (8, 20, 0), (5, 30, 0) }).SequenceEqual(new[] { 5, 8 }),
            "D (review 4): drop goes least durability left first (the 4/45 helm before the new one); things with no durability keep the slot order");
        string inv = Src("AIInventory.cs");
        string slots = Between(inv, "private static IEnumerable<int> GiveSlots(", "private static List<AICandidate> DropCandidates(");
        Program.Check(slots.Contains("if (AITestSwitches.CraftScript)") && slots.Contains("yield break;\n        }\n        for (int i = start; i < end; i++) yield return i;") && slots.Contains("AIGearState.MaxDurability(x)") && slots.Contains("AIGearWear.GiveOrder(slots)")
            && Between(inv, "private static List<AICandidate> DropCandidates(", "public static string CheckGoal(").Contains("foreach (int i in GiveSlots(world, player, goal.item, goal.kind == GoalKind.Drop))")
            && Between(inv, "internal static AICandidate IdleGiveRow(", "internal static List<AICandidate> ScriptDropRows(").Contains("foreach (int i in GiveSlots(world, player, item))"),
            "D wiring: the give / drop rows (a plan step, the give-first, the idle work) go through GiveSlots; with craftscript.off the slot order as before");
    }

    // E: 2부 1042.6 ChatGPT 'hold CopperSword' right after 'craft CopperSword' (1040.7 save: slot 9 — the hand — empty; the new sword
    // went into it) and 2982.4 'hold WoodBow slot=2' after the fight's weapon swap had put the bow in hand (2976.6) — both
    // DECISION SCRIPT rule=C-막힘 '착용·들기 바로 줄 없음' → goal_stalled; the upper LLM answered "이미 충족" each time.
    static void E()
    {
        var none = new List<HandItem>();
        var sword9 = new HandItem(9, "CopperSword", 250, 250);
        Program.Check(HandStepDone.Met(true, "CopperSword", null, -1, sword9, none, new List<HandItem> { sword9 }) == "이미 손에 듦: CopperSword(핫바 9)"
            && HandStepDone.Met(true, "CopperSword", null, -1, new HandItem(9, "", 0, 0), none, none) == null,
            "E: 1042.6 — the hand (slot 9) holds the sword just made (the bag's only one is that slot): met; before the craft the hand was empty: not met");
        var bow2 = new HandItem(2, "WoodBow", 90, 100);
        Program.Check(HandStepDone.Met(true, "WoodBow", null, 2, bow2, none, new List<HandItem> { bow2 }) != null && HandStepDone.Met(true, "WoodBow", "hand", -1, bow2, none, new List<HandItem> { bow2 }) != null
            && HandStepDone.Met(true, "WoodBow", "hotbar:3", -1, bow2, none, none) == null && HandStepDone.Met(true, "WoodBow", null, 3, bow2, none, none) == null
            && HandStepDone.Met(true, "WoodBow", null, -1, new HandItem(2, "WoodSword", 50, 50), none, none) == null,
            "E: 2982.4 'hold WoodBow slot=2' — the bow of slot 2 in hand after the fight: met; another hotbar slot named (where or slot), or another item in hand: not met");
        // 검수 반영 1: 2부 2261.7~2262.3 Claude 'equip CopperHelm' — "equip CopperHelm(새것 90/90) 슬롯 3 → head, 이전 CopperHelm(닳음 12/90, 13%) → 슬롯 3"
        var headOld = new HandItem(51, "CopperHelm", 12, 90, "head", true); var bagNew = new HandItem(3, "CopperHelm", 90, 90);
        Program.Check(HandStepDone.Met(false, "CopperHelm", null, -1, default, new List<HandItem> { headOld }, new List<HandItem> { bagNew }) == null
            && HandStepDone.Met(false, "CopperHelm", null, 3, default, new List<HandItem> { headOld }, new List<HandItem> { bagNew }) == null,
            "E (review 1): 2262.3 — the head wears 12/90, the bag holds 90/90: not met (the step puts the new one on); slot=3 (the bag's new one): not met either");
        var headNew = new HandItem(51, "CopperHelm", 90, 90, "head", true); var bagOld = new HandItem(3, "CopperHelm", 12, 90);
        Program.Check(HandStepDone.Met(false, "CopperHelm", null, -1, default, new List<HandItem> { headNew }, new List<HandItem> { bagOld }) == "이미 착용함: CopperHelm(head)"
            && HandStepDone.Met(false, "CopperHelm", null, -1, default, new List<HandItem> { headNew }, none) != null
            && HandStepDone.Met(false, "CopperHelm", null, 51, default, new List<HandItem> { headOld }, new List<HandItem> { bagNew }) == "이미 착용함: CopperHelm(head, 지정한 칸)",
            "E (review 1): after the swap (head 90/90, bag 12/90) or with none in the bag: met; a slot naming the worn one: met by that slot");
        var worn = new List<HandItem> { new HandItem(51, "WoodHelm", 45, 45, "helm", true), new HandItem(52, "CopperBreastArmor", 80, 80, "breast", false) };
        Program.Check(HandStepDone.Met(false, "CopperBreastArmor", "helm", -1, default, worn, none) == null && HandStepDone.Met(false, "CopperHelm", null, -1, default, worn, none) == null,
            "E: a gear slot the step does not want, or another item worn: not met");
        var heldOld = new HandItem(3, "CopperSword", 233, 250);
        Program.Check(HandStepDone.Met(true, "CopperSword", null, -1, heldOld, none, new List<HandItem> { heldOld, new HandItem(10, "CopperSword", 250, 250) }) == null,
            "E (review 1): hold — the old sword (233/250) in hand and the new one (250/250, slot 10) in the bag: not met (the hold takes the new one)");
        // the ① rules alone still give the blocked candidate there (no direct row) — the completion is judged first (실기 6 K4), and now holds
        var d = new CraftScriptState(1).Decide(new List<CraftRow> { new CraftRow { Kind = "wait", Key = "wait", ExKey = "wait" } },
            new CraftFacts { Step = GoalKind.Hold, Now = 1042.6f, StepKey = "115:hold", Hp = 46, MaxHp = 116, Hunger = 60 }, CraftScriptParams.Default);
        string cs = Src("AIBrain.CraftScript.cs"), inv = Src("AIInventory.cs");
        string blocked = Between(cs, "if (d.Blocked)", "if (c == null)");
        Program.Check(d.Blocked && d.BlockedWhy == "착용·들기 바로 줄 없음" && blocked.IndexOf("AIGoals.CheckDone(server, player, now)", StringComparison.Ordinal) >= 0
            && blocked.IndexOf("AIGoals.CheckDone(server, player, now)", StringComparison.Ordinal) < blocked.IndexOf("AIPlanner.BlockedRecheck(", StringComparison.Ordinal),
            "E: the blocked candidate of 1042.6 meets the completion check first (K4) — which now sees the hold met (completed, the plan goes on)");
        string done = Between(inv, "public static bool GoalDone(World world, Entity player, out string note)", "public static string StallNote(");
        Program.Check(done.Contains("if (!S.done && (g.kind == GoalKind.Hold || g.kind == GoalKind.Equip) && HandAlready(world, player, g.kind, g.item, g.where, g.slot) is string met) { note = met; return true; }")
            && inv.Contains("if (AITestSwitches.CraftScript && item != ObjectID.None && (kind == GoalKind.Hold || kind == GoalKind.Equip))")
            && inv.Contains("if (!found && kind == GoalKind.Equip && HandAlready(world, player, kind, item, where, slot) != null) found = true;")
            && inv.Contains("for (int i = MainStart(world, player); i < MainEnd(world, player); i++) if (Read(world, player, i, out var b) && b.objectID == item) bag.Add(Of(i, b));"),
            "E wiring: hold / equip completion sees the state already held; an equip of what is worn starts (then is done) instead of 'cannot start'; craftscript.off: as before");
    }

    // F: 2부 877.6 ChatGPT report #21 APPLY plan=[smelt CopperBar 4 station:Furnace@-1,-3 mode=take → craft WaterCan 1 → farm …]; 882.6
    // 'craft WaterCan 1' blocked — every workbench "대체 재료 또는 출력 규칙 미확인" (AICraft.ReadRecipe). The cause was the output rule
    // (initialAmount <= 0, read then for a non-stackable item too: a water can is made empty), not tag materials: the tag check comes
    // first in CraftSupport.Why and the 2026-11-15 refusals said '출력 수 규칙을 모름' (물뿌리개제작거절 findings.md). Since WC (below) a
    // WaterCan is makeable. F keeps what is still refused — tag materials, a stackable item with no output rule, no costs — and the
    // plan cut for such a step (877.6's plan with a tag-material why standing in for a recipe the executor still refuses).
    static void F()
    {
        string why = CraftSupport.Why(true, true, 1, 3);
        Program.Check(why != null && why.StartsWith(CraftSupport.Lead + ": 같은 종류 아무 재료나 쓰는(태그 재료) 레시피") && CraftSupport.Why(false, true, 0, 2) != null && CraftSupport.Why(false, true, 1, 0) != null
            && CraftSupport.Why(false, true, 1, 2) == null,
            "F: the recipes ReadRecipe refuses for the item itself (tag materials, a stackable item with no output rule, no costs) are named; a plain recipe is not");
        // the plan check: step 2 cannot be taken — cut there, the rest and why go to last_answer_rejected (the existing path)
        var steps = new List<PlanStep> { new PlanStep("smelt", "CopperBar", 4, "station:Furnace@-1,-3", mode: "take"), new PlanStep("craft", "WaterCan", 1), new PlanStep("farm", "base", 2, mode: "hoe") };
        var errs = new List<string> { null, "craft WaterCan: " + why, null };
        int cut = AIPlanRules.PlanCut(errs);
        string note = AIPlanRules.RefusedNote(steps, cut, errs[cut]);
        Program.Check(cut == 1 && note.StartsWith("계획을 1단계까지만 받음: 2단계 'craft WaterCan 1'부터 받지 않음 — craft WaterCan: 실행기가 만들 수 없는 레시피"),
            "F: 877.6's plan is taken up to step 1; step 2 'craft WaterCan 1' and after go to last_answer_rejected with the why: " + note);
        string pl = Src("AIPlanner.cs"), craft = Src("AICraft.cs");
        Program.Check(pl.Contains("for (int i = 1; i < steps.Count && i < max; i++) errs.Add(StepForm(steps[i]) ?? CraftRefused(server, steps[i]));")
            && pl.Contains("string refused = CraftRefused(server, new PlanStep(d, item, count, where));")
            && Between(pl, "private static string CraftRefused(World server, PlanStep s)", "// A later plan step").Contains("if (!AITestSwitches.CraftScript ||"),
            "F wiring: later steps (form, then the executor's recipe) and the first / next step's check (CheckGoal craft) name it; craftscript.off: as before");
        Program.Check(Between(craft, "public static string ExecutorRefuses(", "\n    }\n").Contains("info.CraftingSettings.canOnlyUseAnyMaterialsWithTag != ObjectCategoryTag.None, info.isStackable, info.initialAmount, costs.Length")
            && craft.Contains("if (info.CraftingSettings.canOnlyUseAnyMaterialsWithTag != ObjectCategoryTag.None || CraftSupport.OutputUnknown(info.isStackable, info.initialAmount)) { why = \"대체 재료 또는 출력 규칙 미확인\"; return false; }"),
            "F wiring: the same item facts ReadRecipe refuses on (it refuses at every station for them)");
    }

    // WC (물뿌리개 제작 거절, 2026-11-15 Player.log 11:31~14:07): 'craft WaterCan 1' was refused 13 times (Grok 3, ChatGPT 10) with
    // "실행기가 만들 수 없는 레시피: 출력 수 규칙을 모름", copper bars and a workbench at hand. A water can is not stackable and its amount
    // is the water in it (made empty: initialAmount 0); the output rule (initialAmount x recipe amount) is a stackable item's only.
    static void WC()
    {
        // CraftSupport.Why(tag materials, stackable, initialAmount, costs)
        Program.Check(CraftSupport.Why(false, false, 0, 1) == null && !CraftSupport.OutputUnknown(false, 0) && !CraftSupport.OutputUnknown(false, -1),
            "WC: a non-stackable item with initialAmount 0 (WaterCan: CopperBar 4, made empty) is makeable as far as the item goes — one per craft");
        string stack0 = CraftSupport.Why(false, true, 0, 2);
        Program.Check(stack0 != null && stack0.StartsWith(CraftSupport.Lead + ": 출력 수 규칙을 모름") && CraftSupport.OutputUnknown(true, 0) && CraftSupport.OutputUnknown(true, -1) && !CraftSupport.OutputUnknown(true, 1),
            "WC: a stackable item with initialAmount 0 is still refused (its output count is initialAmount x amount): " + stack0);
        string tag = CraftSupport.Why(true, false, 0, 1), none = CraftSupport.Why(false, false, 0, 0);
        Program.Check(tag != null && tag.StartsWith(CraftSupport.Lead + ": 같은 종류 아무 재료나 쓰는(태그 재료) 레시피") && none != null && none.StartsWith(CraftSupport.Lead + ": 소비 재료 정보 없음"),
            "WC: the tag material refusal and the no-costs refusal stay, for a non-stackable item with initialAmount 0 too");
        // the plan check (CraftRefused = 'craft <item>: ' + Why) no longer cuts today's plan at the water can
        string wcWhy = CraftSupport.Why(false, false, 0, 1);
        var errs = new List<string> { null, wcWhy == null ? null : "craft WaterCan: " + wcWhy, null };
        Program.Check(AIPlanRules.PlanCut(errs) == -1, "WC: the plan 'smelt CopperBar 4 → craft WaterCan 1 → farm' is taken whole (no cut at the water can)");
        // ReadRecipe and the plan check use the one test; a non-stackable item stays one per craft, one call
        string craft = Src("AICraft.cs"), cs = Src(Path.Combine("Core", "AICraftScript.cs"));
        string read = Between(craft, "public static bool ReadRecipe(", "public const string ShareShortHead");
        Program.Check(read.Contains("CraftSupport.OutputUnknown(info.isStackable, info.initialAmount)") && !read.Contains("info.initialAmount <= 0")
            && read.Contains("int baseOutput = info.isStackable ? checked(info.initialAmount * recipes[index].amount) : 1;")
            && read.Contains("ExpectedOutput = info.isStackable ? checked(baseOutput * calls) : 1")
            && read.Contains("long maxCalls = info.isStackable ? 9999L / baseOutput : 1L;"),
            "WC wiring: ReadRecipe refuses on CraftSupport.OutputUnknown (stackable only) and gives a non-stackable item one per craft, one call");
        Program.Check(Between(cs, "public static class CraftSupport", "\n}\n").Contains("public static bool OutputUnknown(bool stackable, int initialAmount) => stackable && initialAmount <= 0;")
            && Between(cs, "public static string Why(", "\n    }\n").Contains("if (OutputUnknown(stackable, initialAmount)) return Lead + \": 출력 수 규칙을 모름"),
            "WC wiring: Why's output rule is the same OutputUnknown");
        // after the craft: the cursor output, the main receipt and the goal count read a non-stackable item as one whatever its amount
        WCAfterCraft();
        string gcs = Src("AIGoalCountSources.cs");
        Program.Check(craft.Contains("{ cursorAmount = AIInventory.Quantity(output); matchingCursor = true; }")
            && gcs.Contains("Amount = AIInventory.Quantity(x.item)"),
            "WC wiring: the cursor output (CraftSkill) and the goal count read a slot through AIInventory.Quantity (MainCount runs in WCAfterCraft)");
    }

    // 요리·물뿌리개 시험 보강 (2026-11-17, 물뿌리개제작거절 review.md 3절 '제작 뒤 흐름은 문자열로만'): AIInventory.Info / Quantity and
    // AICraft.MainCount run as the brain files have them (cut into obj/srccut.g.cs by srccut/SrcCut.cs, on SrcCutStubs.cs: a stub
    // item database and main bag). What still is source text only (the WC wiring check above): the call sites in CraftSkill (cursor)
    // and AIGoalCountSources (goal count), which read ECS components; ItemIsBroken (the game's PlayerController), AIFarm.ToolTargets →
    // Prep → CraftSkill's cursor → stow → Done, which need the game's world — those are for the live run (impl.md 7절).
    static void WCAfterCraft()
    {
        Program.Check(SrcCut.AIInventory.Missing == null && SrcCut.AICraft.Missing == null, "WC after craft: Info / Quantity / MainCount are cut from AIInventory.cs / AICraft.cs: " + SrcCut.AIInventory.Missing + " " + SrcCut.AICraft.Missing);
        if (SrcCut.AIInventory.Missing != null || SrcCut.AICraft.Missing != null) return;
        var db = SrcCut.PugDatabase.Infos; db.Clear();
        db[SrcCut.ObjectID.WaterCan] = new SrcCut.ObjectInfo { isStackable = false };
        db[SrcCut.ObjectID.CopperBar] = new SrcCut.ObjectInfo { isStackable = true };
        SrcCut.ContainedObjectsBuffer Slot(SrcCut.ObjectID id, int amount, int variation = 0) => new SrcCut.ContainedObjectsBuffer { objectID = id, amount = amount, variation = variation };
        // a slot: the water can as the game makes it (amount = initialAmount, empty), one with water, a stack, nothing, an item the database does not know
        Program.Check(SrcCut.AIInventory.Quantity(Slot(SrcCut.ObjectID.WaterCan, 0)) == 1 && SrcCut.AIInventory.Quantity(Slot(SrcCut.ObjectID.WaterCan, 37)) == 1 && SrcCut.AIInventory.Quantity(Slot(SrcCut.ObjectID.WaterCan, -1)) == 1,
            "WC after craft: a water can is one whatever its amount (made empty: 0; with water: 37; a negative initialAmount: -1)");
        Program.Check(SrcCut.AIInventory.Quantity(Slot(SrcCut.ObjectID.CopperBar, 4)) == 4 && SrcCut.AIInventory.Quantity(Slot(SrcCut.ObjectID.None, 3)) == 0 && SrcCut.AIInventory.Quantity(Slot(SrcCut.ObjectID.Mushroom, 3)) == 3,
            "WC after craft: a stack is its amount, an empty slot 0, an item with no database entry its amount (as before)");
        // the main bag after the craft (MainCount: CraftSkill's main receipt): the empty can stowed beside 4 bars
        var world = new SrcCut.World(); var me = new SrcCut.Entity();
        world.Main.AddRange(new[] { Slot(SrcCut.ObjectID.CopperBar, 4), Slot(SrcCut.ObjectID.None, 0) });
        int before = SrcCut.AICraft.MainCount(world, me, SrcCut.ObjectID.WaterCan);
        world.Main[1] = Slot(SrcCut.ObjectID.WaterCan, 0);
        int after = SrcCut.AICraft.MainCount(world, me, SrcCut.ObjectID.WaterCan);
        Program.Check(before == 0 && after == 1 && after - before == 1 && SrcCut.AICraft.MainCount(world, me, SrcCut.ObjectID.CopperBar) == 4,
            $"WC after craft: the main receipt — an empty water can (amount 0) stowed in the main bag is received as one ({before} → {after}), the bars stay 4");
        world.Main.Add(Slot(SrcCut.ObjectID.WaterCan, 0, variation: 1));
        Program.Check(SrcCut.AICraft.MainCount(world, me, SrcCut.ObjectID.WaterCan) == 1, "WC after craft: MainCount counts variation 0 only (as before)");
        db.Clear();
    }

    // H: 2부 560.7 Grok 'smelt take CopperBar 2 @-1,-3' — C2-곁에서기다림 for 7 s at (10.03,-5.35), 11.3 tiles from Furnace@-1,-3 (Claude
    // waited 1.5 tiles beside it); 567.8 the take walked 20 tiles and Claude, beside it, took the bar first (571.0 "선택 뒤 시설 칸의 물건이
    // 줄거나 바뀜"). Report #8: "입력 CopperOre 8개, 출력 CopperBar 2개, 남은 약 53초, 지금 보임" — output there, but Claude's put still cooking.
    static List<CraftRow> Rows560(float waitDist, bool nearRow)
    {
        var rows = new List<CraftRow>
        {
            new CraftRow { Kind = "wait", Key = "wait", ExKey = "wait" },
            new CraftRow { Kind = "smeltwait", Key = "smeltwait:812:3", ExKey = "smeltwait:812:3", Role = CraftRole.SmeltWait, Dist = waitDist },
        };
        if (nearRow) rows.Add(new CraftRow { Kind = "dig", Key = "dig:-1,-1", ExKey = "dig:-1,-1", Role = CraftRole.StationNear, Loaded = true, Dist = waitDist - 2f });
        return rows;
    }
    static CraftFacts Take560() => new CraftFacts { Step = GoalKind.Smelt, Mode = "take", Now = 560.7f, StepKey = "61:smelt take", Hp = 100, MaxHp = 100, Hunger = 70, SmeltBusy = true, SmeltLeft = 53f };
    static void H()
    {
        var P = CraftScriptParams.Default;
        var far = new CraftScriptState(1).Decide(Rows560(11.3f, true), Take560(), P);
        Program.Check(far.Rule == "C2-시설곁으로" && far.Index == 2 && far.Why.Contains("11.3칸"),
            "H: 560.7 — 11.3 tiles from the furnace the wait walks beside it first (rule C2-시설곁으로): " + far.Why);
        var near = new CraftScriptState(1).Decide(Rows560(1.5f, false), Take560(), P);
        var nopath = new CraftScriptState(1).Decide(Rows560(11.3f, false), Take560(), P);
        Program.Check(near.Rule == "C2-곁에서기다림" && near.Index == 1 && nopath.Rule == "C2-곁에서기다림" && P.StationNearTiles == 3f,
            "H: beside it (Claude's 1.5 tiles) it waits as before; no walk row (no known way to a stand tile) — the wait as before");
        // the walk arrives (a stand tile beside the footprint, within ~2.9 tiles of the station's tile): the next look waits, no second walk
        var st = new CraftScriptState(1); st.Decide(Rows560(11.3f, true), Take560(), P);
        var after = Take560(); after.Now = 565f;
        var arrived = st.Decide(Rows560(2.2f, true), after, P);
        Program.Check(arrived.Rule == "C2-곁에서기다림", "H: arrived beside it (2.2 tiles) — the next look waits there (the walk is offered only when farther than StationNearTiles)");
        // output now and something to take: the take goes first as before (the take skill walks to the station itself)
        var rows = Rows560(11.3f, true); rows.Add(new CraftRow { Kind = "smelt", Key = "smelt:take:812:3:1", ExKey = "smelt:take:812:3:1", Role = CraftRole.SmeltTake, Dist = 11.3f });
        var out1 = Take560(); out1.SmeltOutput = true;
        Program.Check(new CraftScriptState(1).Decide(rows, out1, P).Rule == "C2-꺼내기", "H: an output to take now is taken first (unchanged)");
        string cs = Src("AIBrain.CraftScript.cs");
        Program.Check(cs.Contains("case GoalKind.Smelt: { var near = Goal.mode == \"take\" ? SmeltNearWalk(server, player, o, cands) : null; if (near != null) add.Add(near); break; }")
            && cs.Contains("if (dist <= CraftScriptParams.Default.StationNearTiles ||") && cs.Contains("AICraft.StandTilesFor(server, player, new AIMemory.Station { id = sid, tile = w.tile })")
            && cs.Contains("if (k == \"dig\" && label == SmeltNearLabel && _csLoaded.Contains(c.key ?? \"\")) return CraftRole.StationNear;"),
            "H wiring: the ① rules load the walk beside a far station for a take step (2-6, only while they are in charge: craftscript.off as before); AISmelt.cs untouched");
    }

    // G: 1부 (Player-prev.log 6910~7237) Gemini, recipient Luminous:
    //   1170.1 plan #11 step 7 'give CopperPantsArmor' → floor; 1176.7 its give-first 'give CopperSword' → floor (6943, bag after 0).
    //   1190.9 plan #12 = [gather CopperPantsArmor 1 → give CopperPantsArmor 1 → give CopperSword 1] (P1: CopperSword have 0).
    //   1208.9 the pants it gathered → floor again; 1209.1 the give-first 'give CopperSword' — the sword had come back into the bag —
    //   1215.5 → the same sword on the floor again (7227). Later plan #14 made new pants and a new sword before its gives.
    static void G()
    {
        var log = new FloorLeftLog();
        log.Note("llm:gemini#11", "CopperPantsArmor", 0, 1170.1f);
        log.Note("llm:gemini#11", "CopperSword", 0, 1176.7f);
        Program.Check(log.CameBack("CopperSword", 1, 1209.1f) && !log.CameBack("CopperSword", 0, 1209.1f) && !log.CameBack("CopperSword", 1, 1176.7f + FloorLeftLog.AgainSeconds + 1f)
            && !log.CameBack("CopperHelm", 1, 1209.1f),
            "G: the sword plan #11 left on the floor (bag 0 right after) is in the bag again at 1209.1 — came back; not when the bag has none, not after 10 minutes, not another item");
        Program.Check(log.Has("llm:gemini#11", "CopperSword") && !log.Has("llm:gemini#12", "CopperSword"),
            "G: the records stay bound to their plan (검수 G5: the idle work after plan #12 does not count #11's record as its own)");
        PlanStep gatherPants = new PlanStep("gather", "CopperPantsArmor", 1), givePants = new PlanStep("give", "CopperPantsArmor", 1, "Luminous"), giveSword = new PlanStep("give", "CopperSword", 1, "Luminous");
        var done12 = new List<PlanStep> { gatherPants };
        var done14 = new List<PlanStep> { new PlanStep("craft", "CopperPantsArmor", 1), new PlanStep("craft", "CopperSword", 1) };
        Program.Check(!AIPlanQueue.Produces(done12, "CopperSword") && AIPlanQueue.Produces(done12, "CopperPantsArmor") && AIPlanQueue.Produces(done14, "CopperSword")
            && AIPlanQueue.Produces(new List<PlanStep> { new PlanStep("smelt", "CopperBar", 2, "station:Furnace@0,0", mode: "take") }, "CopperBar") && !AIPlanQueue.Produces(new List<PlanStep> { new PlanStep("smelt", "CopperBar", 2, "station:Furnace@0,0", mode: "put") }, "CopperBar"),
            "G: plan #12 did not take the sword up (only the pants, gathered on purpose); plan #14 made a new sword — its give is its own");
        // 1209.1: the give-first of plan #12 keeps the sword in the bag (before: salvage give CopperSword 1 -> Luminous starts → floor)
        var bag = new Dictionary<string, int> { ["CopperSword"] = 1 };
        var gives = AIPlanQueue.Salvage(new List<PlanStep> { giveSword }, bag, _ => true, null, item => !AIPlanQueue.Produces(done12, item) && log.CameBack(item, bag[item], 1209.1f));
        Program.Check(gives.Count == 1 && gives[0].Outcome == SalvageOutcome.Kept && gives[0].Why == AIGiveLimits.FloorAgainWhy && !AIPlanQueue.AnyToGive(gives)
            && AIPlanQueue.SalvageSummary(gives) == "가방에 둠: CopperSword 1 (Luminous: " + AIGiveLimits.FloorAgainWhy + ")",
            "G: 1209.1 — the give-first keeps the sword (said in the stop's words), not on the floor a second time: " + AIPlanQueue.SalvageSummary(gives));
        var gives14 = AIPlanQueue.Salvage(new List<PlanStep> { giveSword }, bag, _ => true, null, item => !AIPlanQueue.Produces(done14, item) && log.CameBack(item, bag[item], 1300f));
        Program.Check(gives14[0].Outcome == SalvageOutcome.Pending, "G: plan #14's new sword (made in its own steps) is given as before");
        // a plan's give step (the ① rules): the same words; K9b (this step's own floor) comes first
        var row = new List<CraftRow> { new CraftRow { Kind = "inventory", Key = "inventory:give:5:1:9", ExKey = "inventory:give:5:1:9", Role = CraftRole.Give } };
        var fa = new CraftFacts { Step = GoalKind.Give, Now = 1209.1f, StepKey = "35:give", Hp = 100, MaxHp = 100, Hunger = 80, FloorAgain = true };
        var d = new CraftScriptState(1).Decide(row, fa, CraftScriptParams.Default);
        fa.FloorLeft = true; fa.FloorPut = 1; fa.FloorBagAfter = 0; fa.BagNow = 1;
        var d2 = new CraftScriptState(1).Decide(row, fa, CraftScriptParams.Default);
        Program.Check(d.Blocked && d.BlockedWhy == AIGiveLimits.FloorAgainWhy && d2.BlockedWhy == CraftScriptState.FloorAgainWhy,
            "G: a plan's give step of a thing come back ends blocked with the words (K9b's own-step words first when this step put it down)");
        // the stopped plan keeps its done steps for the idle work's check
        var q = new AIPlanQueue(); q.Set("llm:gemini#12", new List<PlanStep> { gatherPants, givePants, giveSword }); q.Advance();
        q.Stop("give pants blocked");
        Program.Check(q.StoppedDone != null && q.StoppedDone.Count == 1 && ReferenceEquals(q.StoppedDone[0], gatherPants) && q.StoppedRest.Count == 1,
            "G: a stopped plan keeps the steps it did (gather pants) — the idle work checks Produces against them");
        q.ForgetStopped();
        Program.Check(q.StoppedDone == null, "G: forgotten with the stopped plan");
        string pl = Src("AIPlanner.cs"), cs = Src("AIBrain.CraftScript.cs"), inv = Src("AIInventory.cs");
        Program.Check(pl.Contains("to => AIPlanQueue.RecipientKey(AIInventory.RecipientName(server, player, to)), item => FloorAgain(server, player, done, item),")
            && pl.Contains("if (FloorAgain(server, player, S.Plan.StoppedDone, st.Item))")
            && Between(pl, "internal static bool FloorAgain(", "internal static List<PlanStep> PlanDoneSteps").Contains("if (!AITestSwitches.CraftScript ||")
            && cs.Contains("f.FloorAgain = Goal.kind == GoalKind.Give && !f.FloorLeft && AIPlanner.PlanOwns(Goal.source) && AIPlanner.FloorAgain(server, player, AIPlanner.PlanDoneSteps, Goal.item.ToString());")
            && inv.Contains("if (g == null || g.kind == GoalKind.Give) S.floorLog.Note(g?.source ?? IdleFloorSource, g != null ? g.item.ToString() : item, bagAfter, now, stackable, variation, amount);")
            && inv.Contains("AIInventory.NoteFloor(_move.goal, words, put, _bagBefore >= 0 ? Math.Max(0, _bagBefore - put) : -1, _move.beforeFrom.objectID.ToString(), now, AIInventory.Info(_move.beforeFrom)?.isStackable != false, _move.beforeFrom.variation, _move.beforeFrom.amount);"),
            "G wiring: the give-first, the idle work and a plan's give step ask FloorAgain (craftscript on only; a host /ai goal give is not held); the give skill's floor note keeps the bag count and when (the idle work's give too)");

        // 검수 반영 2 (impl-4-review 2): 1부 #13 failed to pick the pants up → #14 made new pants and a new sword (its give could not start: the
        // recipient out of view, 1304.9) → #15 'follow → give' gave them. #15's own done steps are only 'follow', so Produces is false.
        var l2 = new FloorLeftLog();
        l2.Note("llm:gemini#12", "CopperPantsArmor", 0, 1208.9f, false, 0, 100);
        l2.Note("llm:gemini#12", "CopperSword", 0, 1215.5f, false, 0, 250);
        var done15 = new List<PlanStep> { new PlanStep("follow", null, -1) };
        Program.Check(!AIPlanQueue.Produces(done15, "CopperPantsArmor") && l2.CameBack("CopperPantsArmor", 1, 1320f),
            "G (review 2, before the fix): #15 made nothing itself — by the count alone the pants #14 made read as come back");
        l2.Obtained("CopperPantsArmor", 1, 1298.0f); l2.Obtained("CopperSword", 1, 1304.9f);   // #14's craft goals ended (acquired 1 each)
        Program.Check(!l2.CameBack("CopperPantsArmor", 1, 1320f) && !l2.CameBack("CopperSword", 1, 1320f) && l2.GotSince("CopperSword", 1215.5f) == 1,
            "G (review 2): what goals got since the record (#14's crafts, another plan) is taken off — #15's give of the new pants and sword is not held");
        Program.Check(l2.CameBack("CopperSword", 2, 1320f),
            "G (review 2): one more than what was got since — came back (the count rule still holds)");
        var l3 = new FloorLeftLog(); l3.Note("llm:gemini#11", "CopperSword", 0, 1176.7f, false, 0, 250);
        Program.Check(l3.CameBack("CopperSword", 1, 1209.1f, FloorLeftLog.AgainSeconds, (v, a) => v == 0 && a == 250)
            && !l3.CameBack("CopperSword", 1, 1209.1f, FloorLeftLog.AgainSeconds, (v, a) => false),
            "G (review 2): a non-stackable thing came back only when the bag holds one with the same variation and durability (1209.1: the same 250/250 sword); another one: not");
        var wood = new FloorLeftLog(); wood.Note("llm:grok#30", "Wood", 25, 100f, true, 0, 15);
        Program.Check(!wood.CameBack("Wood", 40, 200f), "G (review 2): a stackable item (give Wood 15 left on the floor, Wood gathered since) is never held this way");
        Program.Check(AIPlanRules.IsHostTrigger("host_said") && AIPlanRules.IsHostTrigger("host_goal") && !AIPlanRules.IsHostTrigger("goal_stalled")
            && Between(pl, "internal static bool FloorAgain(", "internal static List<PlanStep> PlanDoneSteps").Contains("if (AIPlanRules.IsHostTrigger(S.PlanTrigger)) return false;")
            && pl.Contains("S.Plan.Set(src, steps); S.PlanTrigger = _reqTrigger;"),
            "G (review 2): a plan answering the host's chat (host_said / host_goal) is not held — the host asked again");
        string goals = Src("AIGoals.cs");
        Program.Check(goals.Contains("if (AITestSwitches.CraftScript && real && AIGoalCountSources.Current(out var ow, out var op)) NoteObtained(ow, op, Goal, Time.realtimeSinceStartup);")
            && goals.Contains("if (AITestSwitches.CraftScript && Goal.IsReal) NoteObtained(server, player, Goal, now);")
            && Between(goals, "private static void NoteObtained(", "private static void RecordEnded(").Contains("else if (g.kind == GoalKind.Smelt && g.mode == \"take\") { AISmelt.StepProgress(out _, out int rec); got = rec; }")
            && inv.Contains("return S.floorLog.CameBack(id.ToString(), Available(world, player, id), now, FloorLeftLog.AgainSeconds, Same);"),
            "G wiring (review 2): every goal's end (cleared or overwritten; gather / craft / take / smelt take) notes what it got; the check reads the bag's same thing");
    }
}
