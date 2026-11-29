// 안 쓰는 물건 정리 X2 (design.md 2-3 · 2-5 · 2-9 · 7-2 X2): the idle work's tidy T3, the deferred defaults, ① the new plan's front and ②
// a step's end, the 정리 전용 대기 ⑥ (open, close, its own pick, the seven gates), the host's stop HostHeld (set two ways, released at six
// places only), the end mark (가), off = as before.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BagTidyTests
{
    static readonly IdleWorkParams IP = IdleWorkParams.Default;
    static IdleWorkState IdleOn(params IdleGive[] gives) { var st = new IdleWorkState(); st.Start("계획 3/5단계에서 막힘", 0f, gives); return st; }
    static string Body(string src, string head)
    {
        int a = src.IndexOf(head, StringComparison.Ordinal); if (a < 0) return "";
        int b = src.IndexOf("\n    }\n", a, StringComparison.Ordinal); return b < 0 ? src.Substring(a) : src.Substring(a, b - a);
    }

    public static void RunX2()
    {
        // 1. the idle work's order inside the base: deposit → give → tidy (T3) → sort → wait; no tidy rows: as before
        var st = IdleOn(new IdleGive { Item = "CopperSword", Count = 1, Recipient = "Luminous" });
        var f = new IdleFacts { InBase = true, RecipientVisible = n => true, InBag = i => 5, WaitRow = 2 };
        f.Deposits.Add(("CopperBar", 2, "chest:1,1"));
        f.Tidy.Add(("BombPepperSeed", 14, "chest:-3,2"));
        f.SortTake = () => new IdleSortPick { Item = "Wood", Count = 3, From = "chest:4,4", To = "chest:5,5" };
        string a1 = AIIdleWork.Decide(st, f, IP).Action; f.Deposits.Clear();
        string a2 = AIIdleWork.Decide(st, f, IP).Action; st.Gives.Clear();
        var dt = AIIdleWork.Decide(st, f, IP); f.Tidy.Clear();
        string a4 = AIIdleWork.Decide(st, f, IP).Action; f.SortTake = null;
        string a5 = AIIdleWork.Decide(st, f, IP).Action;
        Check(a1 == "deposit" && a2 == "give" && dt.Action == "tidy" && dt.Item == "BombPepperSeed" && dt.TidyCount == 5 && dt.TidyWhere == "chest:-3,2" && a4 == "sort" && a5 == "wait"
            && dt.Line == "IDLE inbase=y by=base action=tidy BombPepperSeed",
            $"X2-1 the idle work: deposit → give → tidy → sort → wait ({a1} {a2} {dt.Action} {a4} {a5}); the count is no more than the bag");
        // 2. T3 keeps what the stopped plan took out, a station a later place step uses (even when named) — the rows (Core); a carried station out (wiring)
        var t3 = new List<TidyItem> { On("CopperBar", ShareKind.Material, 6, need: AIShareRules.PlanNeed("CopperBar", 0, new List<PlanStep>(), 6)), On("Furnace", ShareKind.Station, 1, stash: 0, need: AIShareRules.PlanNeed("Furnace", 1, new List<PlanStep> { St("place", "Furnace", 1) })),
            On("BombPepperSeed", ShareKind.Seed, 14, stash: 0) };
        Check(Txt(AIShareRules.TidyPlan(t3, null, AIShareRules.TidyAt.Idle)) == "BombPepperSeed:14/keep0", "X2-2 T3: the stopped plan's take (CopperBar 6) and the later place (Furnace, named true) stay; the named seed goes");
        string bt = Src("AIShare.BagTidy.cs"), rows = Body(bt, "internal static List<(string item, int count, string where)> TidyIdleRows(");
        Check(rows.Contains("var rest = wait ? new List<PlanStep>() : r.T3Rest;") && rows.Contains("var taken = AIShareRules.MergeTaken(wait ? null : r.T3Taken, r.GoalKept.Kept);")   // 기지 선택 실기 결함 1·2 (TIDYGK): ⑥ none of the stopped plan's takes, both the ended goal's
            && rows.Contains("if (step?.Item != null) named.Add(step.Item);") && rows.Contains("keepCarried: true")
            && Body(bt, "internal static void TidyIdleStart(").Contains("r.T3Taken = AIShareRules.MergeTaken(AIShareRules.PlanTaken(done), AIShareRules.T1KeptFor(r.T1KeptSource, r.LastPlanSource) ? r.T1Kept : null);"),   // 가방 남김 실기 D3: and what T1 kept
            "X2-2 wiring: T3's rows keep the stopped plan's rest (snapped at the idle work's start; no walk record: a rest step's name stays), its takes, what is owed and a carried station");
        // 3. not while a report is on the way or a trigger waits; it starts after the answer (busy off)
        var stb = IdleOn(); var fb = new IdleFacts { InBase = true, InBag = i => 3, TidyBusy = AITidyWaitRules.Busy(true, false) }; fb.Tidy.Add(("Mushroom", 3, "chest:0,1"));
        string busy1 = AIIdleWork.Decide(stb, fb, IP).Action; fb.TidyBusy = AITidyWaitRules.Busy(false, true);
        string busy2 = AIIdleWork.Decide(stb, fb, IP).Action; fb.TidyBusy = AITidyWaitRules.Busy(false, false);
        string busy3 = AIIdleWork.Decide(stb, fb, IP).Action;
        string cs = Src("AIBrain.CraftScript.cs"), pl = Src("AIPlanner.BagTidy.cs");
        Check(busy1 == "wait" && busy2 == "wait" && busy3 == "tidy" && pl.Contains("internal static bool ReportBusy => AITidyWaitRules.Busy(_req != null, _pendingTrigger != null);")
            && cs.Contains("if (AITestSwitches.ChestSortActive) { f.Tidy = AIShare.TidyIdleRows(server, player, false); f.TidyBusy = AIPlanner.ReportBusy || AIShare.TidyIdleRunning; }"),
            $"X2-3 no tidy while the report is on the way ({busy1}) or a trigger waits ({busy2}); after the answer it starts ({busy3})");
        // 4. an item whose store failed is not picked again in this wait
        var failed = new HashSet<string> { "BombPepperSeed" };
        Check(Txt(AIShareRules.TidyPlan(new List<TidyItem> { On("BombPepperSeed", ShareKind.Seed, 14, stash: 0), On("Mushroom", ShareKind.Food, 3, stash: 0) }, failed, AIShareRules.TidyAt.Idle)) == "Mushroom:3/keep0"
            && rows.Contains("wait ? (ICollection<string>)pl.TidyWait.Failed : r.T3Failed") && Body(bt, "internal static void TidyErrandEnded(").Contains("if (wait) AIPlanner.Cur.TidyWait.Failed.Add(item); else r.T3Failed.Add(item);"),
            "X2-4 a failed store's item is left out of this wait (T3 and ⑥ each their own set)");
        // 5. ① the new plan's front: the stash and the foretold torch / Special after the deposit, never in a host plan; the new plan's walk
        //    record (ReceiveFill's) keeps its craft materials; no record: the names of its steps (and craft materials) stay; the foretold go after
        Check(Plan(AIShareRules.TidyAt.Front, On("CopperBar", ShareKind.Material, 8, stash: 0, need: 4), On("Torch", ShareKind.Torch, 10, told: true), On("PetDog", ShareKind.Special, 1), On("Wood", ShareKind.Material, 20))
            == "CopperBar:4/keep4,Torch:10/keep0", "X2-5 ①: the named CopperBar over the new plan's craft need (4 kept), the foretold torch; the pet not foretold and Wood (no stash) stay");
        string sh = Src("AIPlanner.Share.cs"), front = Body(sh, "private static void ShareSetFront(");
        string named = Body(bt, "private static List<PlanStep> NamedTidySteps(");
        Check(front.Contains("if (AIPlanRules.IsHostTrigger(S.PlanTrigger) || !AtAnyBase(server, player)) return;") && front.Contains("ShareFrontTidy(server, player, ok.Count);")
            && sh.Contains("S.Plan.InsertBefore(at, ok, AIPlanShare.Tidy);") && sh.Contains("finally { S.BagStash.ClearForetold(); S.BagStash.FrontPending = false; }")
            && named.Contains("var walk = m.Walk != null && m.Walk.PlanSource == source ? m.Walk : null;") && named.Contains("foreach (var mat in AICraft.Materials(w, p, cid, Math.Max(1, s.Count))) named.Add(mat.id.ToString());")
            && !bt.Contains("AIPlanMaterials.Walk(") && !Body(sh, "private static void ShareFrontTidy(").Contains("Walk("),
            "X2-5 wiring: ① after the owed deposit, not for the host's words, the new plan's walk record (no second Walk), the steps' names without it; the foretold cleared after ①");
        string pc = Src("AIPlanner.cs");
        int recv = pc.IndexOf("ReceiveFill(server, player, first, out p2Event, out p1Event); }", StringComparison.Ordinal), setFront = pc.IndexOf("        ShareSetFront(server, player);", StringComparison.Ordinal);
        Check(recv > 0 && setFront > recv && pc.Contains("BagTidyAnswerEnd(answered); }") && pl.Contains("if (led.FrontPending) { led.FrontPending = false; led.ClearForetold(); }"),
            "X2-5 ① reads the record ReceiveFill published before ShareSetFront; a set whose ① did not run clears the foretold at the answer's end");
        // 6. ② a step's end at the main base with a next step: the stash only, after the deposit; the last step has none (T1 does it); not while a report is on the way
        string after = Body(sh, "private static void ShareAfterDone(");
        Check(Plan(AIShareRules.TidyAt.StepEnd, On("Slime", ShareKind.Material, 2, stash: 0), On("Torch", ShareKind.Torch, 10, told: true), On("CopperOre", ShareKind.Material, 16)) == "Slime:2/keep0"
            && after.Contains("if (AITestSwitches.ChestSortActive && hadNext && !AIPlanShare.Soft(kind) && !ReportBusy && AtMainBase(server, player))")
            && after.IndexOf("bool hadNext = S.Plan.HasNext;", StringComparison.Ordinal) < after.IndexOf("AIShare.DepositSteps(false)", StringComparison.Ordinal)
            && after.Contains("while (at < S.Plan.Count && S.Plan.KindOf(S.Plan.Steps()[at]) == AIPlanShare.Deposit) at++;"),
            "X2-6 ②: the stash only (Slime), no default (CopperOre, torch); only when the plan had a next step (read before the deposit), after the deposit, not after a code step, not while a report is on the way");
        // 7. T1 · T2 with the stash; without it the materials as before (T1 · T2 on = the old materials)
        Check(Plan(AIShareRules.TidyAt.T1, On("Wood", ShareKind.Material, 30, need: 4)) == Txt(AIShareRules.TidyPlan(new List<TidyItem> { Off("Wood", ShareKind.Material, 30, need: 4) }, null))
            && Plan(AIShareRules.TidyAt.T1, On("Wood", ShareKind.Material, 30, stash: 10), On("BombPepperSeed", ShareKind.Seed, 4, stash: 0)) == "BombPepperSeed:4/keep0,Wood:20/keep10",
            "X2-7 T1 · T2: no stash = the materials as before; the stash joins (seeds named in, Wood 10 kept)");
        // 8. ⑥ opens (U2 · R3-H): main base, nothing runs, not the host's words, a Stop hold / a keep · ask with no plan, something to put, no host stop
        bool o1 = AITidyWaitRules.OpenNow(true, false, false, false, false, false, "hold", true, false, true);
        bool o2 = AITidyWaitRules.OpenNow(false, false, false, false, false, false, "hold", true, false, true);   // outside the main base: the stash stays in the ledger
        bool o3 = AITidyWaitRules.OpenNow(true, false, false, false, false, false, "hold", false, false, true);   // Refuse
        bool o4 = AITidyWaitRules.OpenNow(true, false, false, false, false, false, "hold", true, false, false);   // nothing to put
        bool o5 = AITidyWaitRules.OpenNow(true, false, false, false, true, false, "keep", false, false, true);    // idle work runs (T3's)
        Check(o1 && !o2 && !o3 && !o4 && !o5, "X2-8 ⑥ opens on a Stop hold at the main base with something to put; not outside, not Refuse, not with nothing, not with the idle work");
        var tw = new TidyWaitState(); tw.Open("hold", "report #3 periodic hold", 10f, 0);
        var fw = new IdleFacts { InBase = true, InBag = i => 6, RecipientVisible = n => true }; fw.Tidy.Add(("Furnace", 1, "chest:-1,4")); fw.Deposits.Add(("CopperBar", 2, "chest:1,1"));
        fw.SortTake = () => new IdleSortPick { Item = "Wood", Count = 3 };
        var dw = AIIdleWork.DecideTidyOnly(tw, fw, IP); var idleAfter = new IdleWorkState();
        Check(dw.Action == "tidy" && dw.Item == "Furnace" && !idleAfter.Active, "X2-8 ⑥ picks the tidy only (the deposit and the sort in the facts are not taken), the idle work stays off");
        // 9. a hold in the base and its periodic: the foretold torch is put, before the foretelling it is not (Idle rule)
        Check(Plan(AIShareRules.TidyAt.Idle, On("Torch", ShareKind.Torch, 10, told: false)) == "" && Plan(AIShareRules.TidyAt.Idle, On("Torch", ShareKind.Torch, 10, told: true)) == "Torch:10/keep0",
            "X2-9 ⑥ / T3: the torch only once foretold");
        // 10. ② and T1 never both for the same step (② only with a next step, T1 only without) — no double put
        Check(AIPlanShare.T1(true, false, true, "craft") && !AIPlanShare.T1(true, true, true, "craft") && after.IndexOf("hadNext &&", StringComparison.Ordinal) > 0,
            "X2-10 ② needs a next step, T1 none: the same item is not put twice at one step's end");
        // 11. (가) widened (M1): T1's condition held (put or not) marks the plan; its end (plan_done, or a one-step goal_done) carries tidy_ask; an LLM plan only
        string t1branch = after.Substring(Math.Max(0, after.IndexOf("if (AIPlanShare.T1(true, S.Plan.HasNext, AtMainBase(server, player), kind))", StringComparison.Ordinal)));
        Check(AITidyWaitRules.EndAsk(true, false) && !AITidyWaitRules.EndAsk(true, true) && !AITidyWaitRules.EndAsk(false, false)
            && t1branch.IndexOf("BagTidyT1Held();", StringComparison.Ordinal) < t1branch.IndexOf("AIShare.TidySteps(new List<PlanStep>(), \"T1\");", StringComparison.Ordinal) && t1branch.IndexOf("BagTidyT1Held();", StringComparison.Ordinal) > 0
            && pc.IndexOf("BagTidyPlanDone(S.Plan.Source);", StringComparison.Ordinal) > 0 && pc.IndexOf("BagTidyPlanDone(S.Plan.Source);", StringComparison.Ordinal) < pc.IndexOf("                S.Plan.Clear();\n            }\n            else", StringComparison.Ordinal)
            && sh.Contains("if (AITestSwitches.ChestSortActive && kind == AIPlanShare.Tidy && OnlyRefillAfter()) S.BagStash.T1Plan = \"\";")   /* crossfill 재검수 R4: no later step but the block refill = the last, as before */,
            "X2-11 (가): T1's condition marks the plan before its tidy is made (nothing put counts too); the done branch marks the end report (LLM plan only); a plan ended by passing over its tidy has none");
        // 12 · 12b. the host's hold: no ⑥, a hold answering the host's words (any order) sets HostHeld; then a periodic hold / keep with a stash opens nothing
        bool h1 = AITidyWaitRules.HeldByHold(true, true), h2 = AITidyWaitRules.HeldByHold(true, false), h3 = AITidyWaitRules.HeldByHold(false, true);
        bool after12 = AITidyWaitRules.OpenNow(true, false, false, false, false, false, "hold", true, true, true) || AITidyWaitRules.OpenNow(true, false, false, false, false, false, "keep", false, true, true);
        bool host12 = AITidyWaitRules.OpenNow(true, false, false, false, false, true, "hold", true, false, true);
        Check(h1 && !h2 && !h3 && !after12 && !host12, "X2-12 · 12b a Stop hold to the host's words sets the host's stop whatever its order (Refuse does not; a periodic hold does not); then no ⑥ from any trigger; a host hold opens none");
        string ab = Body(pl, "private static void BagTidyAfterAnswer(");
        // 고침 1: the after-answer order is Core (AITidyWaitRules.After, value checks in BAGTIDY-FIX1); the game side runs it as it says
        Check(ab.Contains("var step = AITidyWaitRules.After(decision, host, holdStop, S.Plan.Active, AIGoals.Goal.IsReal, S.Idle.Active, S.TidyWait);") && !ab.Contains("a.order"),
            "X2-12 wiring: the order value is not read; the host's stop, ⑥'s stop and close follow AITidyWaitRules.After");
        // 12c. released at six places only: set taken (beside HeldWatch = false), /ai goal, a real goal, the idle work, /ai stop, a reset — not keep / ask / periodic / a down
        var rel = new[] { pc.Contains("        HostHeldRelease(\"set\"); TidyWaitClose(\"새 set 답\"); BagTidySetTaken(src);"), pc.Contains("S.HeldWatch = false;\n        HostHeldRelease(\"host_goal\");"),
            Src("AIGoals.cs").Contains("        Goal = g;\n        if (g.IsReal) AIPlanner.HostHeldRelease(\"goal\");"), Body(pl, "private static void BagTidyIdleStart(").Contains("HostHeldRelease(\"idle\");"),
            pc.Contains("TidyWaitClose(\"/ai stop\"); HostHeldRelease(\"stop\");"), pc.Contains("HostHeldRelease(\"reset\");") };
        int releases = Count(pc + pl + Src("AIGoals.cs"), "HostHeldRelease(\"");
        Check(rel.All(x => x) && releases == 6 && AITidyWaitRules.ReleasedBy.Length == 6,
            $"X2-12c the host's stop is released at the six places only ({string.Join("", rel.Select(x => x ? "1" : "0"))}, {releases} calls): no keep / ask / periodic / down release");
        int setAt = pc.IndexOf("        HostHeldRelease(\"set\");", StringComparison.Ordinal), limit = pc.IndexOf("string limitOwner = AIExpedition.BindPlanLimits(steps, carry);", StringComparison.Ordinal), refused = pc.IndexOf("        if (refusedAll)\n", StringComparison.Ordinal);
        int overlapKeep = pc.IndexOf("BagTidyOverlapKeep();", StringComparison.Ordinal), planSet = pc.IndexOf("        S.Plan.Set(src, steps); S.PlanTrigger = _reqTrigger;", StringComparison.Ordinal);
        Check(setAt > limit && limit > refused && refused > 0 && overlapKeep > limit && setAt > overlapKeep && planSet > setAt, "X2-12c a set not taken (limitOwner), refusedAll, TalkOnly and an overlap answer kept as keep (고침 1 하-2) return before the release line; the release right before the plan is set");
        // 12f. a keep / ask to the host's words while nothing runs sets it; with a plan running it does not
        Check(AITidyWaitRules.HeldByKeep(true, false, false, false) && !AITidyWaitRules.HeldByKeep(true, true, false, false) && !AITidyWaitRules.HeldByKeep(false, false, false, false)
            && !AITidyWaitRules.HeldByKeep(true, false, false, true) && AITidyWaitRules.After("keep", true, false, false, false, false, null).SetHeld && !AITidyWaitRules.After("keep", true, false, true, false, false, null).SetHeld,
            "X2-12f keep / ask to the host while nothing runs stands: the host's stop; not with a plan / the idle work, not periodic");
        // 12d. the seven gates: Loop · CraftScriptDecides · StepScript added; the retry hold, the pick and the apply its own; the ore line not
        string loop = Src("AIBrain.Loop.cs"), step = Src("AIBrain.StepScript.cs"), exp = Src("AIExpedition.cs");
        Check(loop.Contains("ChoiceViewOpen, IdleInCharge || TidyWaitInCharge))") && cs.Contains("private static bool CraftScriptDecides(bool prefetch) => !prefetch && (CraftScriptInCharge || IdleInCharge || TidyWaitInCharge);")
            && loop.Contains("(IdleRetryHold(now) || TidyWaitRetryHold(now))") && cs.Contains("internal static bool TidyWaitRetryHold(float now) => TidyWaitInCharge && _csRuns.TryGetValue(AIAgent.Cur.Id ?? \"\", out var r) && now < r.TidyRetryAt;")
            && cs.Contains("if (IdleInCharge) { IdlePick(server, player, now, prepared, o, cands); return; }\n        if (TidyWaitInCharge) { TidyWaitPick(server, player, now, prepared, o, cands); return; }")
            && cs.Contains("if (run.TidyD != null) { TidyWaitApply(server, player, now, run, c); return; }") && Body(cs, "private static void TidyWaitApply(").Contains("if (run.Rev != Revision || !TidyWaitInCharge)")
            && step.Contains("InCharge = () => CraftScriptInCharge || IdleInCharge || TidyWaitInCharge,") && exp.Contains("if (AITestSwitches.CraftScript && s.Goal.kind == GoalKind.None && AIBrain.IdleInCharge)"),
            "X2-12d the seven gates: Loop, CraftScriptDecides, StepScript take ⑥; its own retry hold, pick and apply; the ore line (AIExpedition) not");
        string twp = Body(cs, "private static void TidyWaitPick(");
        Check(twp.Contains("AIIdleWork.DecideTidyOnly(tw, f, P)") && !twp.Contains("IdleDeposits") && !twp.Contains("SortIdleFacts") && !twp.Contains("NoteHome") && !twp.Contains("OreRows") && !twp.Contains("IdleRetryAt")
            && cs.Contains("internal static bool TidyWaitInCharge => AITestSwitches.ChestSortActive && !Goal.IsReal && !AIPlanner.Idle.Active && AIPlanner.TidyWaitOpen && !AIPlanner.HostHoldOpen"),
            "X2-12d TidyWaitPick reads no deposit, sort, home or ore (no SORT / IDLE line, the idle work untouched); TidyWaitInCharge: bagtidy, no goal, no idle work, open, no host stop");
        // 12e · close: /ai stop, a down, the host's stop, a plan / goal / idle work, out of the base, a fight, 10 minutes, nothing left
        var tc = new TidyWaitState(); tc.Open("keep", "x", 100f, 2);
        Check(AITidyWaitRules.CloseWhy(tc, 101f, true, false, false, false, true, false, false, 3) == "쓰러짐" && AITidyWaitRules.CloseWhy(tc, 101f, true, false, false, false, true, false, true, 2) == "호스트가 멈춤"
            && AITidyWaitRules.CloseWhy(tc, 101f, true, true, false, false, true, false, false, 2) == "계획·목표가 생김" && AITidyWaitRules.CloseWhy(tc, 101f, true, false, false, true, true, false, false, 2) == "대기 작업이 열림"
            && AITidyWaitRules.CloseWhy(tc, 101f, true, false, false, false, false, false, false, 2) == "본 기지를 벗어남" && AITidyWaitRules.CloseWhy(tc, 101f, true, false, false, false, true, true, false, 2) == "싸움"
            && AITidyWaitRules.CloseWhy(tc, 100f + TidyWaitState.OpenSeconds, true, false, false, false, true, false, false, 2) == "10분 지남" && AITidyWaitRules.CloseWhy(tc, 101f, false, false, false, false, true, false, false, 2) == "넣을 것 없음"
            && AITidyWaitRules.CloseWhy(tc, 101f, true, false, false, false, true, false, false, 2) == null
            && pc.Contains("S.Idle.Stop(\"호스트가 멈춤\");   // 실행층 정비 ① 커밋 6: no idle work after /ai stop\n        TidyWaitClose(\"/ai stop\");")
            && Body(pl, "private static void BagTidyTick(").Contains("if (why == \"호스트가 멈춤\" && tw.Running) AIBody.Stop("),
            "X2-12e ⑥ closes: a down (a respawn beside the base too), the host's stop (the walk stopped where it is), a plan / goal, the idle work, out of the base, a fight, 10 minutes, nothing left; /ai stop beside the idle work's stop");
        // 13. ⑥ wakes no deposit, give, chest sort: DecideTidyOnly's none with only those in the facts
        var f13 = new IdleFacts { InBase = true, InBag = i => 6, RecipientVisible = n => true }; f13.Deposits.Add(("CopperBar", 2, "chest:1,1"));
        f13.SortTake = () => new IdleSortPick { Item = "Wood", Count = 3 };
        Check(AIIdleWork.DecideTidyOnly(tw, f13, IP).Action == "none" && AIIdleWork.DecideTidyOnly(new TidyWaitState(), fw, IP).Action == "none", "X2-13 ⑥ with another's share and a sort to do but no tidy row: none; a wait not open: none");
        // 14. a keep / ask with no plan (plan_done's answer) not from the host opens ⑥; the host's keep does not
        Check(AITidyWaitRules.OpenNow(true, false, false, false, false, false, "keep", false, false, true) && AITidyWaitRules.OpenNow(true, false, false, false, false, false, "ask", false, false, true)
            && !AITidyWaitRules.OpenNow(true, false, false, false, false, true, "keep", false, false, true) && !AITidyWaitRules.OpenNow(true, false, true, false, false, false, "keep", false, false, true),
            "X2-14 a keep / ask with no plan opens ⑥ (not the host's, not with a plan running)");
        // With any chest-sorting prerequisite disabled the planner leaves the wait and its inventory alone.
        var hooks = new[] { "BagTidyAfterAnswer", "BagTidyTick", "BagTidyIdleStart", "BagTidyT1Held", "BagTidyPlanDone", "TidyWaitClose" };
        Check(hooks.All(h => Body(pl, "private static void " + h + "(").Contains("if (!AITestSwitches.ChestSortActive) return;"))
            && Body(pl, "internal static void HostHeldRelease(").Contains("if (!AITestSwitches.ChestSortActive || !S.HostHeld) return;")
            && pl.Contains("internal static bool TidyWaitOpen => AITestSwitches.ChestSortActive && S.TidyWait.Active;")
            && Body(bt, "internal static List<(string item, int count, string where)> TidyIdleRows(").Contains("if (!AITestSwitches.ChestSortActive) return res;")
            && Body(bt, "private static List<PlanStep> NamedTidySteps(").Contains("if (!AITestSwitches.ChestSortActive) return res;")
            && Body(sh, "private static void ShareFrontTidy(").Contains("if (!AITestSwitches.ChestSortActive) return;"),
            "X2-15 inactive chest sorting skips the wait, host release, tidy rows and plan front");
        // 16. a host plan's T1 puts the torch and Special too (R3-1); the materials as before
        Check(Src("AIShare.Tidy.cs").Contains("var at = trigger != \"T1\" ? AIShareRules.TidyAt.T2 : AIPlanRules.IsHostTrigger(AIPlanner.Cur.PlanTrigger) ? AIShareRules.TidyAt.T1Host : AIShareRules.TidyAt.T1;")
            && Plan(AIShareRules.TidyAt.T1Host, On("Torch", ShareKind.Torch, 10), On("Wood", ShareKind.Material, 5)) == "Torch:10/keep0,Wood:5/keep0",
            "X2-16 a host plan's T1 puts the torch (its end report carries no tidy_ask to foretell it in); an LLM plan's T1 defers it");
        // the words: T3 / ⑥ rows logged once when they change ('SHARE … tidy T3', 'TIDYWAIT take', 재검수 9-4), me.bag_tidy while an errand runs, 'tidy:' after it
        Check(rows.Contains("AIPlayerSpikeMod.Log($\"TIDYWAIT take {me}: {sig}\");") && rows.Contains("AIPlayerSpikeMod.Log($\"SHARE {me}: tidy T3: {sig}\");")
            && Src("AIPlanReport.cs").Contains("\\\"enemies_in_view\\\":{o.enemies.Count},{AIShare.BagTidyJson(Esc)}{AIShare.StoredSpecialJson(Esc)}\\\"gear\\\"") && Body(bt, "internal static string BagTidyJson(").Contains("if (!AITestSwitches.ChestSortActive) return \"\";")
            && Body(bt, "internal static void TidyErrandEnded(").Contains("AIPlanner.AddEvent($\"tidy: {item} {n} → {(role == \"\" ? \"\" : role + \" \")}{Tile(where)}\", true);"),
            "X2 words: the rows once per change, me.bag_tidy while it runs (\"\" off), the event 'tidy: <item> <n> → [role] x,y' after a confirmed store");
    }
}
