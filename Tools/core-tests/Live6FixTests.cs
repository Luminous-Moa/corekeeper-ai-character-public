// L6: 실기 6판 제작 쪽 결함 셋 (2026-11-12, live6-craft-analysis.md) — the scenes of the live log, in the Core values and the
// wiring's source order (the brain tick itself does not run here):
//   K4  (seg-k-k4r 2405~2424, t=5178.9): the smelt take completed and in the same tick the craft step started with the bag
//       already holding the count (total, have 3 / 1); the ① rules' first look found no exact craft (nothing left to make)
//       and ended it blocked 0.1 s later, before the 0.5 s completion check came round.
//   K9  (seg-k-k9a 486~499, seg-k-k9b 455~464): after a plan stopped, the idle work never picked (no 'IDLE inbase=' line):
//       the no-goal idle gate held every call.
//   K9b (seg-k-k9b 389~441): one give step left the same sword on the floor four times (it came back into the bag between).
using System;
using System.Collections.Generic;
using System.IO;

public static class Live6FixTests
{
    static readonly CraftScriptParams P = CraftScriptParams.Default;
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static string Between(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return ""; int j = s.IndexOf(b, i + a.Length, StringComparison.Ordinal); return j < 0 ? "" : s.Substring(i, j - i); }

    public static void Run() { K4(); K9(); K9bFloor(); HoldRefuse(); }

    // 검수 G3: a hold that declines the host's new request (order defer / drop while it was still 받음) while the idle work runs is
    // a keep: the idle work goes on (its build on the way stays its own, so no decision-model call out of a fight)
    static void HoldRefuse()
    {
        Program.Check(AIPlanRules.Hold("defer", true, "받음", true) == HoldMeaning.Refuse && AIPlanRules.Hold("defer", true, "받음", false) == HoldMeaning.Stop
            && AIPlanRules.Hold("follow", true, "받음", true) == HoldMeaning.Stop,
            "G3: declining hold = Refuse only while work runs (the idle work now counts as running); other holds stop as before");
        string pl = Src("AIPlanner.cs");
        Program.Check(pl.Contains("AIGoals.Goal.IsReal || S.Plan.Active || S._planNext || S.Idle.Active);")
            && pl.Contains("if (holdMeaning == HoldMeaning.Refuse) { if (S.Idle.Active) AIPlayerSpikeMod.Log(") && pl.Contains("else if (S.Idle.Answer(\"hold\"))"),
            "G3 wiring: the hold meaning counts the idle work as running; a declining hold leaves the idle work going, any other hold ends it");
        var st = new IdleWorkState(); st.Start("x", 0f, null);
        Program.Check(!st.Answer("keep") && st.Active && st.Answer("hold") && !st.Active, "G3: the idle work's own answer rule is unchanged (keep goes on, a stopping hold ends it)");
    }

    static void K4()
    {
        // the facts of 5178.9 / 5179.0: craft total, count 1, have 3; the build has no exact craft row (AICraft: NeedToAdd 0)
        int have = 3, count = 1;
        Program.Check(AIGoalCount.Progress(AIGoalCount.Total, have, 0) >= count,
            "K4: the craft step started already met — total counts the bag (have 3 ≥ count 1), nothing acquired since its start");
        var rows = new List<CraftRow> { new CraftRow { Kind = "wait", Key = "wait", ExKey = "wait" }, new CraftRow { Kind = "eat", Key = "eat:BombPepper", ExKey = "eat:BombPepper" } };
        var f = new CraftFacts { Step = GoalKind.Craft, Now = 5179.0f, StepKey = "104:craft", Hp = 100, MaxHp = 100, Hunger = 58 };
        var d = new CraftScriptState(1).Decide(rows, f, P);
        Program.Check(d.Blocked && d.BlockedWhy.StartsWith("정확 제작 후보도, 갈 제작대도, 놓을 제작대도 없음"),
            "K4: the rules alone give the blocked candidate for that step (no row says 'already met') — so the completion has to be judged before it ends blocked: " + d.BlockedWhy);
        // the same candidate of a smelt take with nothing left to come (TakeDone true with 0 received) and of a store with nothing left
        var take = new CraftScriptState(1).Decide(rows, new CraftFacts { Step = GoalKind.Smelt, Mode = "take", Now = 1f, StepKey = "t", Hp = 100, MaxHp = 100, Hunger = 80 }, P);
        var store = new CraftScriptState(1).Decide(rows, new CraftFacts { Step = GoalKind.Store, Now = 1f, StepKey = "s", Hp = 100, MaxHp = 100, Hunger = 80 }, P);
        Program.Check(take.Blocked && take.BlockedWhy == "꺼낼 것도 기다릴 가공도 없음" && store.Blocked && store.BlockedWhy == "넣을 상자 없음",
            "K4 (same hole, analysis table): a smelt take with nothing to take or wait for and a store with no chest also give the blocked candidate — the same branch of the wiring covers them");
        // the 0.5 s window: the take's completion check at 5178.9 set the last check; the new step's first check was due at 5179.4
        float lastCheck = 5178.9f;
        Program.Check(!AIRunGate.GoalCheckDue(5179.0f, lastCheck) && AIRunGate.GoalCheckDue(5179.0f, AIRunGate.GoalCheckNow),
            "K4: before the fix the completion check of the new step was not due at 5179.0 (0.1 s after the last); pulled forward (GoalCheckNow) it is due at the first tick");

        // wiring: SetGoal pulls the check forward (craftscript on); the brain tick checks completion before the rules' pick is applied;
        // the blocked branch judges the completion first and only then the plan's C5 / the blocked end
        string goals = Src("AIGoals.cs"), loop = Src("AIBrain.Loop.cs"), cs = Src("AIBrain.CraftScript.cs");
        string set = Between(goals, "public static void SetGoal(World server, Entity player, GoalKind kind, ObjectID item, string itemName, int count, string source, string where, int keep, int slot,", "private static ChatKind HostGoalKind");
        Program.Check(set.Contains("_needReason = \"새 목표\";\n        if (AITestSwitches.CraftScript) CheckSoon();"),
            "K4 fix (1): a new step's completion is judged at the next tick (SetGoal → CheckSoon, craftscript on only)");
        Program.Check(loop.IndexOf("goalDone = AIGoals.CheckDone(server, player, now);", StringComparison.Ordinal) >= 0
            && loop.IndexOf("goalDone = AIGoals.CheckDone(server, player, now);", StringComparison.Ordinal) < loop.IndexOf("StepScriptApply(server, player, now);", StringComparison.Ordinal),
            "K4: in the brain tick the completion check comes before the rules' pick is applied (so a pulled-forward check wins)");
        string blocked = Between(cs, "if (d.Blocked)\n", "if (c == null)\n");
        int done = blocked.IndexOf("if (AIGoals.CheckDone(server, player, now))", StringComparison.Ordinal), soon = blocked.IndexOf("AIGoals.CheckSoon();", StringComparison.Ordinal);
        int c5 = blocked.IndexOf("AIPlanner.BlockedRecheck(", StringComparison.Ordinal), end = blocked.IndexOf("AIGoals.EndBlocked(", StringComparison.Ordinal);
        Program.Check(soon >= 0 && done > soon && c5 > done && end > c5 && blocked.Contains("SCRIPT blocked candidate set aside"),
            "K4 fix (2): a blocked candidate first judges the step's completion (now, not 0.5 s later); a met step completes (goal_done), only an unmet one goes to C5 and the blocked end");
        // equip / hold already worn: not changed (CheckGoal refuses at the start → P3), written in impl-3 as left
    }

    static void K9()
    {
        // the no-goal idle gate: nothing running, no goal, nothing pending — held before; the idle work in charge lets it through
        Program.Check(AIRunGate.IdleHold(false, true, false, false, false, false, false, false)
            && AIRunGate.IdleHold(false, true, false, false, false, false, false, false, false)
            && !AIRunGate.IdleHold(false, true, false, false, false, false, false, false, true),
            "K9 fix: the no-goal idle gate holds as before, except while the idle work is in charge (then the build goes and the idle work picks)");
        string loop = Src("AIBrain.Loop.cs"), pl = Src("AIPlanner.cs"), cs = Src("AIBrain.CraftScript.cs");
        Program.Check(loop.Contains("if (AIRunGate.IdleHold(running, Goal.kind == GoalKind.None, _inCombat,\n            S._needEmergency, S._urgentCharge, _issuePending, _treeStepNext, ChoiceViewOpen, IdleInCharge || TidyWaitInCharge))"),   // 안 쓰는 물건 정리 X2 ⑥: 시험 원문 맞춤 (the 정리 전용 대기 too; false off)
            "K9 wiring: the brain's idle gate is given the idle work's state (IdleInCharge: craftscript on, no goal, idle work active, no fight / list / test hold)");
        Program.Check(loop.Contains("bool ssNow = StepScriptInCharge();") && Src("AIBrain.StepScript.cs").Contains("InCharge = () => CraftScriptInCharge || IdleInCharge || TidyWaitInCharge,"),   // 안 쓰는 물건 정리 X2 ⑥ 원문 맞춤   // 이동탐험 커밋 1: csNow is the area table's InCharge
            "K9 wiring: no prefetch and no call cost while the idle work decides (it calls no model)");
        string start = Between(pl, "private static void IdleStart(World server, Entity player, string why, bool afterDone = false)", "\n    }\n");
        Program.Check(start.Contains("AIBrain.IdleWake();") && start.IndexOf("S.Idle.Start(", StringComparison.Ordinal) < start.IndexOf("AIBrain.IdleWake();", StringComparison.Ordinal)
            && cs.Contains("internal static void IdleWake() { _needCall = true; _needReason = IdleWakeReason; }"),
            "K9 wiring: the idle work's start asks the first build at once (the log had no other trigger for 19 s)");
        // what it then picks (design 4장), the two live scenes: K9a inside the base, the sword not in the bag → stand;
        // K9b outside the base, the give step blocked (no short raw material) with a visible ore → that ore
        var st = new IdleWorkState(); st.Start("give CopperSword 1 Luminous: 가방에 그 물품이 없음", 5842.8f, new[] { new IdleGive { Item = "CopperSword", Count = 1, Recipient = "Luminous" } });
        var a = AIIdleWork.Decide(st, new IdleFacts { Now = 5843f, InBase = true, RecipientVisible = n => true, InBag = i => 0, WaitRow = 3 }, IdleWorkParams.Default);
        var rows = K9bRows();
        var fb = new IdleFacts { Now = 6394f, InBase = false, WaitRow = rows.FindIndex(r => r.Kind == "wait") };
        foreach (var x in AIIdleWork.OreRows(rows, st, fb.Now)) fb.Ores.Add(x);
        var b = AIIdleWork.Decide(st, fb, IdleWorkParams.Default);
        Program.Check(a.Line == "IDLE inbase=y by=base action=wait" && a.Row == 3 && b.Line == "IDLE inbase=n by=base action=gather CopperOre" && rows[b.Row].Key == "gather:mine:-77,41|mine:-76,41|mine:-76,42",
            "K9: then inside the base the give left whose item is not in the bag → stand; outside, no short raw material → the visible ore wall group: " + a.Line + " / " + b.Line);
        IdleRowsR1G2();
    }

    // 검수 R1: the rows a no-goal build loads at the K9b spot (AI at -80.8,34.4 inside the test arena's dirt wall rings
    // -88..-72 × 24..40; the 6393.3 build left out 'break 7, gather_group 11' only because a goal ran): gather_group rows of a
    // dirt wall, roots (Wood), mushrooms and one copper ore wall group, a single ore wall, a remembered ore walk, wait
    static List<IdleRow> K9bRows() => new List<IdleRow>
    {
        new IdleRow { Kind = "gather_group", Key = "gather:break:-79,36|break:-78,36|break:-79,37", Item = "Mushroom", Label = "보이는 채집 묶음", Members = 3, OreWalls = 0, Dist = 2.2f },
        new IdleRow { Kind = "gather_group", Key = "gather:root:-83,33|root:-84,33", Item = "Wood", Label = "보이는 채집 묶음", Members = 2, OreWalls = 0, Dist = 2.9f },
        new IdleRow { Kind = "gather_group", Key = "gather:mine:-80,40|mine:-79,40|mine:-81,40|mine:-78,40|mine:-82,40", Item = "WallDirtBlock", Label = "보이는 채집 묶음", Members = 5, OreWalls = 0, Dist = 5.6f },
        new IdleRow { Kind = "gather_group", Key = "gather:mine:-87,34|mine:-87,35|mine:-87,33", Item = "WallDirtBlock", Label = "보이는 채집 묶음", Members = 3, OreWalls = 0, Dist = 6.2f },
        new IdleRow { Kind = "gather_group", Key = "gather:mine:-77,41|mine:-76,41|mine:-76,42", Item = "CopperOre", Label = "보이는 채집 묶음", Members = 3, OreWalls = 3, Dist = 7.6f },
        new IdleRow { Kind = "mine", Key = "mine:-79,33", Item = "CopperOre", Label = "보이는 채집 대상 CopperOre", Members = 0, OreWalls = 0, Dist = 1.9f },
        new IdleRow { Kind = "dig", Key = "dig:-60,20", Item = "TinOre", Label = "기억한 광석 TinOre (-60,20)", Dist = 24f },
        new IdleRow { Kind = "wait", Key = "wait" },
    };

    static void IdleRowsR1G2()
    {
        var P = IdleWorkParams.Default;
        var st = new IdleWorkState(); st.Start("give CopperSword 1 Luminous: 막힘", 6393.3f, new IdleGive[0]);
        var rows = K9bRows();
        var ores = AIIdleWork.OreRows(rows, st, 6394f);
        Program.Check(ores.Count == 1 && rows[ores[0].row].Item == "CopperOre" && rows[ores[0].row].Kind == "gather_group",
            "R1: of the K9b build only the ore wall group is an ore — the nearer mushroom, root and dirt wall groups are not, nor a single row or a remembered walk: " + string.Join(",", ores.ConvertAll(x => rows[x.row].Item)));
        var noOre = rows.FindAll(r => r.Item != "CopperOre");
        var f = new IdleFacts { Now = 6394f, InBase = false, WaitRow = noOre.FindIndex(r => r.Kind == "wait") };
        foreach (var x in AIIdleWork.OreRows(noOre, st, f.Now)) f.Ores.Add(x);
        var d = AIIdleWork.Decide(st, f, P);
        Program.Check(d.Action == "wait" && noOre[d.Row].Kind == "wait", "R1: no ore wall group in view → stand (no dirt wall, mushroom or root): " + d.Line);
        rows.Add(new IdleRow { Kind = "gather_group", Key = "gather:mine:-74,30|mine:-74,29", Item = "TinOre", Label = "보이는 채집 묶음", Members = 2, OreWalls = 2, Dist = 9.0f });
        st.ShortRaw.Add("TinOre");
        f = new IdleFacts { Now = 6394f, InBase = false }; foreach (var x in AIIdleWork.OreRows(rows, st, f.Now)) f.Ores.Add(x);
        Program.Check(rows[AIIdleWork.Decide(st, f, P).Row].Item == "TinOre", "R1: a short raw material's ore group first, though farther (4-3)");
        st.ShortRaw.Clear();
        // 검수 G2: the copper group failed (its skill ended failed) → left out 5 s, the next ore or stand; back after 5 s
        string copper = "gather:mine:-77,41|mine:-76,41|mine:-76,42";
        st.Leave(copper, 6400f, P);
        var o1 = AIIdleWork.OreRows(rows, st, 6402f); var o2 = AIIdleWork.OreRows(rows, st, 6405.1f);
        Program.Check(P.LeaveSeconds == 5f && !o1.Exists(x => rows[x.row].Key == copper) && o1.Count == 1 && o2.Exists(x => rows[x.row].Key == copper),
            "G2: a failed idle row is left out 5 s (the ① rules' stale leave-out), then offered again");
        // a stale pick: its row left out, a give rests 5 s
        var g = new IdleGive { Item = "CopperHelm", Count = 1, Recipient = "Luminous" };
        var st2 = new IdleWorkState(); st2.Start("x", 0f, new[] { g });
        st2.LeavePick(new IdleDecision { Action = "give", Give = g }, "inventory:give:3:1:1", 10f, P);
        var dg = AIIdleWork.Decide(st2, new IdleFacts { Now = 12f, InBase = true, RecipientVisible = n => true, InBag = i => 1, WaitRow = 0 }, P);
        var dg2 = AIIdleWork.Decide(st2, new IdleFacts { Now = 15.1f, InBase = true, RecipientVisible = n => true, InBag = i => 1, WaitRow = 0 }, P);
        Program.Check(dg.Action == "wait" && dg2.Action == "give" && st2.LeftOut("inventory:give:3:1:1", 12f), "G2: a stale give pick rests 5 s, then it is tried again");
        string cs = Src("AIBrain.CraftScript.cs");
        string apply = Between(cs, "private static void IdleApply(", "\n    }\n");
        Program.Check(cs.Contains("foreach (var x in AIIdleWork.OreRows(rows, st, now, P)) f.Ores.Add(x);") && cs.Contains("if (c.kind == \"gather_group\" && c.gather != null)")
            && !cs.Contains("if ((c.kind == \"mine\" || c.kind == \"gather_group\") && c.itemId != ObjectID.None)")
            && apply.Contains("AIPlanner.Idle.LeavePick(d, c.key, now, IdleWorkParams.Default);") && apply.Contains("run.IdleRetryAt = now + IdleWorkParams.Default.LeaveSeconds;") && !apply.Contains(" _retryAt = now + IdleWorkParams")
            && cs.Contains("if (s.Status == SkillStatus.Failed) { AIPlanner.Idle.Leave(orun.IdleRunKey, now, IdleWorkParams.Default);"),
            "R1 · G2 wiring: the build's rows go through OreRows (ore wall members counted from the group's targets); a stale pick is left out and the next look waits 5 s; a failed idle row is left out");
    }

    static void K9bFloor()
    {
        // 6368.3 give from slot 5 → 6374.9 '바닥에 둠' → 6375.0 the sword is back (slot 13) and the give row is picked again
        var rows = new List<CraftRow> { new CraftRow { Kind = "inventory", Key = "inventory:give:13:1:90583", ExKey = "inventory:give:13:1:90583", Role = CraftRole.Give }, new CraftRow { Kind = "wait", Key = "wait", ExKey = "wait" } };
        var f = new CraftFacts { Step = GoalKind.Give, Now = 6375.0f, StepKey = "123:give", Hp = 102, MaxHp = 102, Hunger = 56, InBag = true, RecipientVisible = true };
        var st = new CraftScriptState(1);
        var first = st.Decide(rows, f, P);
        f.FloorLeft = true; f.Now = 6375.1f; f.FloorPut = 1; f.FloorBagAfter = 0; f.BagNow = 1;   // 6374.9: 1 put down (bag 1 → 0), 6375.0: the sword back (bag 1)
        var again = st.Decide(rows, f, P);
        Program.Check(first.Index == 0 && first.Rule == "C7-건네기" && again.Blocked && again.Index < 0 && again.BlockedWhy == CraftScriptState.FloorAgainWhy && CraftScriptState.FloorAgainWhy == "내려놓았으나 수령 확인 안 됨, 지금 가방에 다시 있음",
            "K9b fix: once this give step left its item on the floor unreceived, the item back in the bag is not dropped again — the step ends blocked (P3 / report follow): " + again.BlockedWhy);
        f.InBag = false;
        Program.Check(new CraftScriptState(1).Decide(rows, f, P).BlockedWhy == "가방에 그 물품이 없음",
            "K9b: the item not back in the bag keeps the existing words (the floor words are added by the wiring)");
        Program.Check(new CraftScriptState(1).Decide(new List<CraftRow> { new CraftRow { Kind = "inventory", Key = "drop:x", ExKey = "drop:x", Role = CraftRole.Drop } }, new CraftFacts { Step = GoalKind.Drop, Now = 1f, StepKey = "d", Hp = 1, MaxHp = 1, Hunger = 80, FloorLeft = true }, P).Rule == "C7-내려놓기",
            "K9b: a drop step is not limited (putting it on the floor is the step)");
        string cs = Src("AIBrain.CraftScript.cs"), inv = Src("AIInventory.cs"), pl = Src("AIPlanner.cs");
        Program.Check(cs.Contains("f.FloorLeft = Goal.kind == GoalKind.Give && AIInventory.FloorLeft(Goal) != null;"),
            "K9b wiring: the fact is the give skill's own floor note of this goal (AIInventory.NoteFloor at the 6 s receipt limit)");
        Program.Check(cs.Contains("string floor = d.BlockedWhy == CraftScriptState.FloorAgainWhy ? null : AIInventory.FloorLeft(Goal);"),
            "G1: that block's report reason has no '바닥에 둠' words (the item is in the bag again); other blocks of the step keep them");
        // 반영 확인 G1-a: 'in the bag again' only for what came back — read against the bag right after the put down
        string k4bag = CraftScriptState.FloorWhy(1, 2, 2), part = CraftScriptState.FloorWhy(2, 0, 1), unknown = CraftScriptState.FloorWhy(1, -1, 3);
        Program.Check(CraftScriptState.FloorWhy(1, 0, 1) == CraftScriptState.FloorAgainWhy && CraftScriptState.FloorWhy(2, 0, 2) == CraftScriptState.FloorAgainWhy
            && k4bag != CraftScriptState.FloorAgainWhy && k4bag.Contains("바닥에 둔 수 1") && k4bag.Contains("지금 가방 수 2") && !k4bag.Contains("돌아온")
            && part.Contains("바닥에 둔 수 2(그 가운데 가방에 돌아온 수 1)") && part.Contains("지금 가방 수 1")
            && unknown.Contains("가방에 돌아왔는지 모름") && unknown.Contains("지금 가방 수 3") && CraftScriptState.FloorBack(1, 2, 5) == 1,
            "G1-a: all put down back → 'in the bag again'; the K4 bag (3 swords, 1 put down, 2 left, none back) says 1 on the floor and 2 in the bag (the wiring adds the floor words); part back and unknown said as such: " + k4bag);
        Program.Check(cs.Contains("if (f.FloorLeft && AIInventory.FloorCounts(Goal, out int fput, out int fafter)) { f.FloorPut = fput; f.FloorBagAfter = fafter; f.BagNow = AIInventory.Available(server, player, Goal.item); }")
            && inv.Contains("try { _bagBefore = AIInventory.Available(world, player, _move.beforeFrom.objectID); } catch { _bagBefore = -1; }")
            && inv.Contains("AIInventory.NoteFloor(_move.goal, words, put, _bagBefore >= 0 ? Math.Max(0, _bagBefore - put) : -1, _move.beforeFrom.objectID.ToString(), now, AIInventory.Info(_move.beforeFrom)?.isStackable != false, _move.beforeFrom.variation, _move.beforeFrom.amount);"),
            "G1-a wiring: the give skill keeps the bag count when the drop is sent; the floor note carries the units put down and the bag right after; the rules read the bag now with the same count");
        string loop = Src("AIBrain.Loop.cs");
        Program.Check(loop.Contains("if (!S._needEmergency && !S._urgentCharge && (IdleRetryHold(now) || TidyWaitRetryHold(now))) return;")   // 안 쓰는 물건 정리 X2 ⑥: 원문 맞춤
            && cs.Contains("internal static bool IdleRetryHold(float now) => IdleInCharge && ")
            && loop.IndexOf("if (!S._needEmergency && !S._urgentCharge && (IdleRetryHold(now) || TidyWaitRetryHold(now))) return;", StringComparison.Ordinal) > loop.IndexOf("if (AIRunGate.IdleHold(", StringComparison.Ordinal),
            "G2-a: the wait after a stale idle pick holds only while the idle work is in charge (no fight, no open list, no goal) and never an emergency or a charge — the brain's _retryAt is not touched");
        // the idle work after the stop: the stopped give whose item was left on the floor is not taken up again, and an idle give
        // that leaves it on the floor is off the list (no 45 s rest and again)
        var idle = new IdleWorkState(); var g = new IdleGive { Item = "CopperSword", Count = 1, Recipient = "Luminous" };
        idle.Start("x", 0f, new[] { g }); idle.Running = g; idle.GiveEnded(false, 10f, IdleWorkParams.Default, true);
        var h = new IdleGive { Item = "CopperHelm", Count = 1, Recipient = "Luminous" };
        idle.Gives.Add(h); idle.Running = h; idle.GiveEnded(false, 11f, IdleWorkParams.Default);
        Program.Check(idle.Gives.Count == 1 && idle.Gives[0] == h && h.RestUntil == 11f + IdleWorkParams.Default.GiveFailRestSeconds,
            "K9b idle: an idle give that left the item on the floor is off the list; another failure rests 45 s as before");
        Program.Check(cs.Contains("AIPlanner.Idle.GiveEnded(given, now, IdleWorkParams.Default, !given && (s.Reason ?? \"\").Contains(AIGiveLimits.FloorMark));")
            && inv.Contains("{(onFloor ? \" \" + AIGiveLimits.FloorMark : \"\")}") && AIGiveLimits.FloorMark == "— 바닥에 둠"
            && pl.Contains("if (AIInventory.FloorLeftItem(S.Plan.StoppedSource, st.Item))"),
            "K9b idle wiring: the floor end is read from the give skill's reason mark; the stopped give whose item the plan left on the floor is not added to the idle gives");
        // 검수 G5: the floor record is the plan's (its source), not the last bag goal's
        var log = new FloorLeftLog();
        log.Note("llm:gemini#52", "CopperSword");                              // K9a: plan #52's give left the sword on the floor
        Program.Check(log.Has("llm:gemini#52", "CopperSword") && !log.Has("llm:gemini#58", "CopperSword") && !log.Has("llm:gemini#52", "CopperHelm") && !log.Has(null, "CopperSword"),
            "G5: a later plan (#58) giving the same item is not left out because an earlier plan's give left it on the floor");
        log.Note("llm:gemini#58", "CopperSword"); log.Note("llm:gemini#58", "CopperHelm");   // #58: its step, then a give-first of another item (a new bag goal)
        Program.Check(log.Has("llm:gemini#58", "CopperSword"), "G5: the plan's own floor record stays after its give-first set another bag goal (impl-3 '확인 못 한 것': the idle work gave it once more)");
        for (int i = 0; i < 20; i++) log.Note("llm:x#" + i, "Wood");
        Program.Check(log.Count == FloorLeftLog.Keep && !log.Has("llm:gemini#52", "CopperSword"), "G5: only the last 16 records are kept");
        var plan = new AIPlanQueue(); plan.Set("llm:gemini#58", new List<PlanStep> { new PlanStep("craft", "CopperSword", 1), new PlanStep("give", "CopperSword", 1, "Luminous") });
        plan.Stop("막힘");
        Program.Check(plan.StoppedSource == "llm:gemini#58" && !plan.Active, "G5: a stopped plan keeps its source for the idle work's start (StoppedSource)");
        Program.Check(inv.Contains("if (g == null || g.kind == GoalKind.Give) S.floorLog.Note(g?.source ?? IdleFloorSource, g != null ? g.item.ToString() : item, bagAfter, now, stackable, variation, amount);") && !inv.Contains("S.floorLog.Clear") && !Between(inv, "public static void GoalSet(", "\n").Contains("floorLog"),
            "G5 wiring: every give's floor note is logged with its goal's source (a plan step and its give-first carry the plan's source); GoalSet does not clear it");
    }
}
