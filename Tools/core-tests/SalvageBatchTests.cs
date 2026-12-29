// Unit tests for batch salvage (slots / from:"unused"), ScrapFetch base-chest scope, and autonomous salvage triggers.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class SalvageBatchTests
{
    static void C(bool ok, string what, string detail = "")
        => Program.Check(ok, detail == "" ? what : what + " — " + detail);

    static string Esc(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");
    }

    static string ReadS(params string[] rel)
    {
        var all = new string[rel.Length + 4];
        all[0] = Repo.Root;
        all[1] = "Assets";
        all[2] = "AIPlayerSpike";
        all[3] = "Scripts";
        Array.Copy(rel, 0, all, 4, rel.Length);
        return File.ReadAllText(Path.Combine(all)).Replace("\r\n", "\n");
    }

    public static void Run()
    {
        TestProtocolAndRules();
        TestTextAndReportPropagation();
        TestGoalSalvageStateSlots();
        TestGoalSalvageStateUnused();
        TestUnusedGoesOn();
        TestMaintPickPriorityAndScrapBlock();
        TestMaintainOptionsAndUnusedMove();
        TestUnusedGearPlanUseAndWiring();
    }

    static void TestProtocolAndRules()
    {
        // SB-1: protocol parsing for goal and plan[]
        var p1 = AIPlanProtocol.Read("{\"answer\":{\"goal\":{\"do\":\"maintain\",\"mode\":\"salvage\",\"from\":\"unused\",\"item\":\"CopperSword\",\"count\":5},\"plan\":[{\"do\":\"maintain\",\"mode\":\"salvage\",\"from\":\"unused\",\"item\":\"CopperSword\",\"count\":5}]}}").Answer;
        var p2 = AIPlanProtocol.Read("{\"answer\":{\"goal\":{\"do\":\"maintain\",\"mode\":\"salvage\",\"from\":\"unused\"},\"plan\":[{\"do\":\"maintain\",\"mode\":\"salvage\",\"from\":\"unused\"}]}}").Answer;
        var p3 = AIPlanProtocol.Read("{\"answer\":{\"goal\":{\"do\":\"maintain\",\"mode\":\"salvage\",\"slots\":[10,11,12]},\"plan\":[{\"do\":\"maintain\",\"mode\":\"salvage\",\"slots\":[10,11,12]}]}}").Answer;
        var pBadType = AIPlanProtocol.Read("{\"answer\":{\"goal\":{\"do\":\"maintain\",\"mode\":\"salvage\",\"from\":123},\"plan\":[{\"do\":\"maintain\",\"mode\":\"salvage\",\"from\":123}]}}").Answer;
        var pNullFrom = AIPlanProtocol.Read("{\"answer\":{\"goal\":{\"do\":\"maintain\",\"mode\":\"salvage\",\"item\":\"CopperSword\",\"slot\":4,\"from\":null},\"plan\":[{\"do\":\"maintain\",\"mode\":\"salvage\",\"item\":\"CopperSword\",\"slot\":4,\"from\":null}]}}").Answer;

        C(p1.GoalFrom == "unused" && !p1.GoalFromInvalid && p1.GoalCount == 5 && p1.GoalItem == "CopperSword"
            && p1.Plan.Count == 1 && p1.Plan[0].From == "unused" && !p1.Plan[0].FromInvalid && p1.Plan[0].Count == 5,
            "SB-1a: protocol parses salvage from:'unused' with item and positive count in both goal and plan[]");
        C(p2.GoalFrom == "unused" && p2.GoalCount == -1 && !p2.GoalCountGiven
            && p2.Plan[0].From == "unused" && p2.Plan[0].Count == -1 && !p2.Plan[0].CountGiven,
            "SB-1b: protocol preserves omitted count (-1) for salvage from:'unused'");
        C(p3.GoalSlots != null && p3.GoalSlots.Length == 3 && p3.GoalSlots[0] == 10 && p3.GoalSlots[2] == 12
            && p3.Plan[0].Slots != null && p3.Plan[0].Slots.Length == 3,
            "SB-1c: protocol parses salvage slots array in both goal and plan[]");
        C(pBadType.GoalFrom == null && pBadType.GoalFromInvalid && pBadType.Plan[0].FromInvalid
            && pNullFrom.GoalFrom == null && !pNullFrom.GoalFromInvalid && AILifeGoalForm.Check(pNullFrom.Plan[0]) == null,
            "SB-1d: protocol flags non-string from as invalid and treats JSON null from as omitted");

        // SB-2: AIMaintenanceRules.Check for all 3 salvage forms and exclusions
        PlanStep Salv(string item = null, int slot = -1, int[] slots = null, string from = null, int count = -1, bool countGiven = false, bool all = false, bool allGiven = false, bool slotsInvalid = false, bool fromInvalid = false, string where = null)
            => new PlanStep("maintain", item, count, where, -1, slot, "salvage")
            {
                Slots = slots,
                From = from,
                CountGiven = countGiven,
                All = all,
                AllGiven = allGiven,
                SlotsInvalid = slotsInvalid,
                FromInvalid = fromInvalid,
            };

        C(AIMaintenanceRules.Check(Salv(item: "CopperMiningPick", slot: 12)) == null
            && AIMaintenanceRules.Check(Salv(item: "CopperMiningPick", slot: 0, count: 1, countGiven: true)) == null
            && AIMaintenanceRules.Check(Salv(slots: new[] { 10, 11, 12 })) == null
            && AIMaintenanceRules.Check(Salv(slots: Enumerable.Range(0, 64).ToArray())) == null
            && AIMaintenanceRules.Check(Salv(from: "unused")) == null
            && AIMaintenanceRules.Check(Salv(from: "unused", item: "WoodMiningPick")) == null
            && AIMaintenanceRules.Check(Salv(from: "unused", count: 5, countGiven: true)) == null
            && AIMaintenanceRules.Check(Salv(from: "unused", item: "WoodMiningPick", count: 3, countGiven: true, where: "station:SalvageAndRepairStation@1,2")) == null,
            "SB-2a: AIMaintenanceRules.Check accepts all 3 valid salvage forms (single item+slot, bag slots 1..64, from:'unused' + optional item/count/where)");

        C(AIMaintenanceRules.Check(Salv(slots: new[] { 10 }, item: "CopperSword")) == AIMaintenanceRules.SalvageSlotsItemExclusiveWhy
            && AIMaintenanceRules.Check(Salv(slots: new[] { 10 }, slot: 10)) != null
            && AIMaintenanceRules.Check(Salv(slots: new[] { 10 }, count: 1, countGiven: true)) != null
            && AIMaintenanceRules.Check(Salv(slots: new[] { 10 }, from: "unused")) != null
            && AIMaintenanceRules.Check(Salv(slots: new int[0])) != null
            && AIMaintenanceRules.Check(Salv(slots: new[] { 4, 4 })) != null
            && AIMaintenanceRules.Check(Salv(slots: new[] { -1 })) != null
            && AIMaintenanceRules.Check(Salv(slots: Enumerable.Range(0, 65).ToArray())) != null
            && AIMaintenanceRules.Check(Salv(slotsInvalid: true)) != null
            && AIMaintenanceRules.Check(Salv(from: "unused", slot: 4)) != null
            && AIMaintenanceRules.Check(Salv(from: "unused", count: 0, countGiven: true)) != null
            && AIMaintenanceRules.Check(Salv(from: "unused", count: -2, countGiven: true)) != null
            && AIMaintenanceRules.Check(Salv(from: "bag")) != null
            && AIMaintenanceRules.Check(Salv(from: "")) != null
            && AIMaintenanceRules.Check(Salv(fromInvalid: true)) != null
            && AIMaintenanceRules.Check(Salv(item: "CopperSword", slot: 4, all: true, allGiven: true)) != null
            && AIMaintenanceRules.Check(Salv(item: "CopperSword", slot: 4, all: false, allGiven: true)) != null
            && AIMaintenanceRules.Check(Salv(item: "CopperSword", slot: 4, count: 2, countGiven: true)) != null
            && AIMaintenanceRules.Check(new PlanStep("maintain", null, -1, null, -1, -1, "repair") { From = "unused" }) != null
            && AIMaintenanceRules.Check(new PlanStep("maintain", "IronPick", -1, null, -1, 0, "upgrade") { From = "unused" }) != null
            && AIMaintenanceRules.Check(new PlanStep("maintain", null, -1, null, -1, -1, "recover") { From = "unused" }) != null,
            "SB-2b: AIMaintenanceRules.Check rejects every exclusive/invalid salvage combination and from on non-salvage modes");

        C(AIMaintenanceRules.IsUnusedSalvage("salvage", "unused")
            && !AIMaintenanceRules.IsUnusedSalvage("salvage", null)
            && !AIMaintenanceRules.IsUnusedSalvage("repair", "unused")
            && AIMaintenanceRules.GoalCountFor("salvage", "unused", -1) == -1
            && AIMaintenanceRules.GoalCountFor("salvage", "unused", 4) == 4
            && AIMaintenanceRules.GoalCountFor("salvage", "", -1) == 1
            && AIMaintenanceRules.GoalCountFor("repair", "", -1) == 1,
            "SB-2c: GoalCountFor preserves -1 (all) and positive count for salvage from:'unused', while normalizing other modes to 1");
    }

    static void TestTextAndReportPropagation()
    {
        var st = new PlanStep("maintain", "CopperSword", 3, "station:SalvageAndRepairStation@1,2", -1, -1, "salvage") { From = "unused" };
        var copy = PlanStep.CopyOf(st);
        C(copy.From == "unused" && st.Text.Contains("from=unused") && st.Text.Contains("salvage"),
            "SB-3a: PlanStep.CopyOf preserves From and PlanStep.Text renders from=unused", st.Text);

        var stAll = new PlanStep("maintain", null, -1, null, -1, -1, "salvage") { From = "unused" };
        C(stAll.Text.Contains("from=unused") && !stAll.Text.Contains("count="),
            "SB-3b: itemless salvage from:'unused' PlanStep.Text omits count when -1", stAll.Text);

        var refAll = new GoalRefFact(GoalKind.Maintenance, "", false, "", -1, -1, -1, -1, -1, null, false, "", "salvage", "", false, "unused");
        var refCnt = new GoalRefFact(GoalKind.Maintenance, "CopperSword", true, "구리 검", 4, -1, -1, -1, -1, null, false, "", "salvage", "", false, "unused");
        string tAll = AIGoalText.Format(refAll);
        string tCnt = AIGoalText.Format(refCnt);
        C(tAll.Contains("안 씀") && tAll.Contains("전부") && tCnt.Contains("안 씀") && tCnt.Contains("CopperSword") && tCnt.Contains("4개"),
            "SB-3c: AIGoalText formats salvage from:'unused' both unfiltered (all) and filtered with count", tAll + " | " + tCnt);

        var gf = new GoalFacts
        {
            Real = true,
            Text = tCnt,
            Do = "maintain",
            Mode = "salvage",
            From = "unused",
            Count = 5,
            LastEnd = new StepResult { Ended = new EndedGoal { Do = "maintain", Mode = "salvage", From = "unused" } },
            Steps = new List<SideStep>
            {
                new SideStep { Do = "maintain", Mode = "salvage", From = "unused", Count = 5 },
            },
        };
        var fz = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic",
            Unix = 1000,
            Goal = gf,
            Esc = Esc,
        });
        string bj = AIReportGoal.BridgeJson(gf, Esc, fz.Exposure);
        int fromCount = 0;
        for (int idx = 0; (idx = bj.IndexOf("\"from\":\"unused\"", idx, StringComparison.Ordinal)) >= 0; idx += 15) fromCount++;
        C(fromCount == 3,
            "SB-3d: AIReportGoal.BridgeJson serializes from:'unused' in now, last, and plan[]", $"count={fromCount} {bj}");

        C(fz.ReportJson.Contains("\"from\":\"unused\""),
            "SB-3e: AIReportFourZone emits from:'unused' inside goal_now");
    }

    static void TestGoalSalvageStateSlots()
    {
        var sg = new GoalSalvageState { GoalRev = 7, FromUnused = false };
        var stamp10 = new InventoryStamp(101, 2, 10, 80, 1, false);
        var stamp11 = new InventoryStamp(102, 0, 11, 50, 1, false);
        sg.Queue.Add(new SalvageBatchPin(10, "CopperSword", stamp10));
        sg.Queue.Add(new SalvageBatchPin(11, "WoodMiningPick", stamp11));

        C(sg.HasCurrent && sg.CurrentPin.Slot == 10 && sg.CurrentPin.Stamp.Exact(stamp10) && !sg.CurrentPin.Stamp.Exact(stamp11) && !sg.IsCompleted,
            "SB-4a: slots batch starts pinned on first slot and matches exact InventoryStamp");

        bool firstOk = sg.RecordConfirmed(100, 7, 10, "CopperSword", 4);
        bool dupIgnored = !sg.RecordConfirmed(100, 7, 10, "CopperSword", 4);
        bool wrongRevIgnored = !sg.RecordConfirmed(101, 6, 11, "WoodMiningPick", 2);
        C(firstOk && dupIgnored && wrongRevIgnored && sg.Cursor == 1 && sg.CurrentPin.Slot == 11 && !sg.IsCompleted
            && sg.TotalScrapGained == 4 && sg.PartialDoneWords().Contains("1개 분해 완료") && sg.PartialDoneWords().Contains("폐품 +4"),
            "SB-4b: RecordConfirmed deduplicates runId, checks GoalRev, advances cursor, and formats PartialDoneWords");

        bool secondOk = sg.RecordConfirmed(102, 7, 11, "WoodMiningPick", 2);
        var doneFact = new MaintenanceGoalDoneFact(MaintenanceDoneKind.BatchSalvageDone, sg.DoneSlotItems(), null, "", sg.TotalScrapGained);
        string rendered = AIMaintenanceFacts.RenderGoalDone(doneFact);
        C(secondOk && sg.IsCompleted && !sg.HasCurrent && sg.TotalScrapGained == 6
            && doneFact.IsDone && rendered.Contains("일괄 분해 완료") && rendered.Contains("2개") && rendered.Contains("+6"),
            "SB-4c: completing final slot marks IsCompleted and renders BatchSalvageDone with total scrap", rendered);
    }

    static void TestGoalSalvageStateUnused()
    {
        // TargetCount = 3, MaxCarryBatch = 6, BagReserveEmpty = 2
        var sg = new GoalSalvageState { GoalRev = 9, FromUnused = true, TargetCount = 3 };
        var st1 = new InventoryStamp(201, 0, 1, 50, 1, false);
        var st2 = new InventoryStamp(202, 0, 2, 60, 1, false);
        var st3 = new InventoryStamp(203, 0, 3, 70, 1, false);

        // Carried == 0 and only 1 empty bag slot still allows taking 1 item
        var step0 = sg.AdvanceUnusedPhase(nonHeldEmpty: 1, hasUnusedCandidate: true, StepWhy.None, out _);
        sg.RecordTaken(12, "WoodMiningPick", st1);
        // Now Carried == 1 and nonHeldEmpty == 2 (< BagReserveEmpty + 1 = 3): transitions to Salvaging!
        var step1 = sg.AdvanceUnusedPhase(nonHeldEmpty: 2, hasUnusedCandidate: true, StepWhy.None, out _);
        C(step0 == UnusedSalvageStep.TakeNext && step1 == UnusedSalvageStep.SalvageCarried
            && sg.Phase == UnusedSalvagePhase.Salvaging && sg.HasCurrent && sg.CurrentPin.Slot == 12,
            "SB-5a: from:'unused' takes when Carried==0 & empty==1, then switches to Salvaging once empty < BagReserveEmpty+1");

        // Confirming the carried item empties Carried and returns to Loading
        sg.RecordConfirmed(200, 9, 12, "WoodMiningPick", 2);
        C(sg.Phase == UnusedSalvagePhase.Loading && sg.Carried.Count == 0 && !sg.IsCompleted && sg.DoneItems.Count == 1,
            "SB-5b: emptying Carried before TargetCount returns phase to Loading");

        // With plenty of bag room, takes up to remaining TargetCount (2 more)
        var step2 = sg.AdvanceUnusedPhase(nonHeldEmpty: 10, hasUnusedCandidate: true, StepWhy.None, out _);
        sg.RecordTaken(13, "CopperSword", st2);
        var step3 = sg.AdvanceUnusedPhase(nonHeldEmpty: 9, hasUnusedCandidate: true, StepWhy.None, out _);
        sg.RecordTaken(14, "CopperSword", st3);
        var step4 = sg.AdvanceUnusedPhase(nonHeldEmpty: 8, hasUnusedCandidate: true, StepWhy.None, out _);
        C(step2 == UnusedSalvageStep.TakeNext && step3 == UnusedSalvageStep.TakeNext
            && step4 == UnusedSalvageStep.SalvageCarried && sg.Carried.Count == 2 && sg.Phase == UnusedSalvagePhase.Salvaging,
            "SB-5c: Loading caps takes at TargetCount - DoneItems and switches to Salvaging");

        sg.RecordConfirmed(201, 9, 13, "CopperSword", 3);
        sg.RecordConfirmed(202, 9, 14, "CopperSword", 3);
        var stepDone = sg.AdvanceUnusedPhase(nonHeldEmpty: 10, hasUnusedCandidate: true, StepWhy.None, out _);
        C(sg.TargetReached && sg.IsCompleted && stepDone == UnusedSalvageStep.Done && sg.TotalScrapGained == 8,
            "SB-5d: reaching TargetCount marks IsCompleted and returns Done");

        // Exhausted with >=1 done -> Done; exhausted with 0 done -> Block(NoItem)
        var sgExh = new GoalSalvageState { GoalRev = 10, FromUnused = true, TargetCount = -1 };
        var blkEmpty = sgExh.AdvanceUnusedPhase(nonHeldEmpty: 5, hasUnusedCandidate: false, StepWhy.NoItem, out StepWhy bwEmpty);
        C(blkEmpty == UnusedSalvageStep.Block && bwEmpty == StepWhy.NoItem && !sgExh.IsCompleted,
            "SB-5e: no candidates with 0 done blocks with StepWhy.NoItem");

        sgExh.UnusedExhausted = false;
        sgExh.RecordTaken(15, "CopperSword", st2);
        sgExh.Phase = UnusedSalvagePhase.Salvaging;
        sgExh.RecordConfirmed(301, 10, 15, "CopperSword", 4);
        // SALV-C1: scan unreadable/stale (ChestUnknown) after >=1 confirmed must Block(ChestUnknown), NOT falsely complete!
        var blkUnk = sgExh.AdvanceUnusedPhase(nonHeldEmpty: 5, hasUnusedCandidate: false, StepWhy.ChestUnknown, out StepWhy bwUnk);
        C(blkUnk == UnusedSalvageStep.Block && bwUnk == StepWhy.ChestUnknown && !sgExh.UnusedExhausted && !sgExh.IsCompleted,
            "SB-5f1: SALV-C1 scan failure (ChestUnknown) after >=1 confirmed blocks instead of setting UnusedExhausted");

        var doneExh = sgExh.AdvanceUnusedPhase(nonHeldEmpty: 5, hasUnusedCandidate: false, StepWhy.NoItem, out _);
        C(doneExh == UnusedSalvageStep.Done && sgExh.UnusedExhausted && sgExh.IsCompleted,
            "SB-5f: exhausting [안 씀] candidates after >=1 confirmed completes batch");

        // Bag full with >=1 done -> Block(BagNoRoom) (NOT Done!), keeping partial summary
        var sgRoom = new GoalSalvageState { GoalRev = 11, FromUnused = true, TargetCount = -1 };
        sgRoom.RecordTaken(15, "CopperSword", st2);
        sgRoom.Phase = UnusedSalvagePhase.Salvaging;
        sgRoom.RecordConfirmed(401, 11, 15, "CopperSword", 4);
        var blkRoom = sgRoom.AdvanceUnusedPhase(nonHeldEmpty: 0, hasUnusedCandidate: true, StepWhy.None, out StepWhy bwRoom);
        C(blkRoom == UnusedSalvageStep.Block && bwRoom == StepWhy.BagNoRoom && !sgRoom.IsCompleted
            && sgRoom.PartialDoneWords().Contains("1개 분해 완료"),
            "SB-5g: 0 empty slots with more candidates blocks with BagNoRoom instead of falsely completing");
    }

    // a salvage of the [안 씀] gear with a count, blocked after 2 of 5 and kept, salvages 3 more
    static void TestUnusedGoesOn()
    {
        PlanStep Unused(int count) => new PlanStep("maintain", null, count, mode: "salvage") { From = "unused" };
        PlanStep Kept(int count, int done)
        {
            var q = new AIPlanQueue(); q.Set("llm:grok#1", new[] { Unused(count) });
            q.Hold(new StepResult { Outcome = "blocked", Done = done }, 10f); q.ResumeHeld();
            return q.Current;
        }
        C(Kept(5, 2).UseDone == 2 && Kept(5, 2).Copy().UseDone == 2 && Kept(-1, 2).UseDone == 0 && Unused(5).UseDone == 0,
            "SB-12a: a kept salvage step carries what it salvaged; one without a count and a new plan's step do not");

        var sg = new GoalSalvageState { GoalRev = 12, FromUnused = true, TargetCount = 5, DoneBefore = 2 };
        int took = 0;
        while (sg.AdvanceUnusedPhase(nonHeldEmpty: 20, hasUnusedCandidate: true, StepWhy.None, out _) == UnusedSalvageStep.TakeNext && took < 9)
            sg.RecordTaken(20 + took, "CopperSword", new InventoryStamp(300 + took++, 0, 0, 50, 1, false));
        bool early = sg.IsCompleted;
        for (int i = 0; i < took; i++) sg.RecordConfirmed(500 + i, 12, 20 + i, "CopperSword", 1);
        C(took == 3 && !early && sg.IsCompleted && sg.DoneItems.Count == 3 && sg.DoneInAll == 5 && sg.TotalScrapGained == 3
            && sg.AdvanceUnusedPhase(nonHeldEmpty: 20, hasUnusedCandidate: true, StepWhy.None, out _) == UnusedSalvageStep.Done,
            "SB-12b: 2 of 5 done before: 3 more are taken and salvaged, then it is done", $"took={took} done={sg.DoneItems.Count}");
        string words = AIMaintenanceFacts.RenderGoalDone(new MaintenanceGoalDoneFact(MaintenanceDoneKind.BatchSalvageDone, sg.DoneSlotItems(), null, "", sg.TotalScrapGained, doneBefore: sg.DoneBefore));
        C(new[] { words, sg.PartialDoneWords() }.All(w => w.Contains("3개") && w.Contains("5개")), "SB-12c: the result tells this time's number and the step's whole", words);

        string planner = ReadS("AIPlanner.cs"), goals = ReadS("AIGoals.cs");
        C(planner.Contains("AIMaintenance.CarrySalvageDone(st.UseDone);")
            && planner.Contains("if (st.CarriesDone && st.UseDone >= st.Count) return AIStepRefusal.MetWords(") && goals.Contains("return AIMaintenance.UnusedSalvageDone();"),
            "SB-12d wiring: the goal's end gives what was salvaged, the step started again gives it to its goal, and one with all of it done is met");
    }

    static void TestMaintPickPriorityAndScrapBlock()
    {
        var p = MaintenanceScriptParams.Default;
        var f = new MaintScriptFacts { Now = 0f, Mode = "salvage", StepKey = "maint:1", Hp = 100, MaxHp = 100, Hunger = 80 };
        var rSalvage = new MaintRow { Role = MaintRole.Salvage, Key = "s", ExKey = "s", Kind = "maintain" };
        var rUnused = new MaintRow { Role = MaintRole.UnusedTake, Key = "u", ExKey = "u", Kind = "inventory" };
        var rScrap = new MaintRow { Role = MaintRole.ScrapFetch, Key = "f", ExKey = "f", Kind = "inventory" };
        var rWalk = new MaintRow { Role = MaintRole.StationWalk, Key = "w", ExKey = "w", Kind = "walk" };

        var list1 = new List<MaintRow> { rWalk, rScrap, rUnused, rSalvage };
        var list2 = new List<MaintRow> { rWalk, rScrap, rUnused };
        var pick1 = new MaintenanceScriptState(1).Decide(list1, f, p);
        var pick2 = new MaintenanceScriptState(2).Decide(list2, f, p);
        C(pick1.Kind == MaintPickKind.Action && pick1.Index >= 0 && list1[pick1.Index].Key == "s"
            && pick2.Kind == MaintPickKind.Action && pick2.Index >= 0 && list2[pick2.Index].Key == "u",
            "SB-6: PickMaintAction prioritizes Salvage > UnusedTake > ScrapFetch > StationWalk");

        var noChests = new List<AIRepairFacts.ScrapChest>();
        var emptyPlan = AIRepairFacts.PlanScrap(noChests, 3, 0, 0, 0, 0, 0);
        var blkDefault = AIRepairFacts.ScrapBlock(emptyPlan, noChests, 3, false, new ChestBlocks(), 100);
        var blkConfirmed = AIRepairFacts.ScrapBlock(emptyPlan, noChests, 3, false, new ChestBlocks(), 100, basesConfirmed: true);
        var oneEmptyChest = new List<AIRepairFacts.ScrapChest> { new AIRepairFacts.ScrapChest { Key = "chest:1,0", X = 1, Y = 0, Seen = 0, May = 0, Live = true } };
        var oneEmptyPlan = AIRepairFacts.PlanScrap(oneEmptyChest, 3, 0, 0, 0, 0, 0);
        var blkPartialUnconfirmed = AIRepairFacts.ScrapBlock(oneEmptyPlan, oneEmptyChest, 3, false, new ChestBlocks(), 100, basesConfirmed: false);
        var blkPartialConfirmed = AIRepairFacts.ScrapBlock(oneEmptyPlan, oneEmptyChest, 3, false, new ChestBlocks(), 100, basesConfirmed: true);
        C(blkDefault.Kind == StepWhy.ChestUnknown && !AIRepairFacts.NeedsMaterials(blkDefault)
            && blkConfirmed.Kind == StepWhy.MaterialShort && AIRepairFacts.NeedsMaterials(blkConfirmed)
            && blkConfirmed.Words.Contains("공용 기지 상자 없음")
            && blkPartialUnconfirmed.Kind == StepWhy.ChestUnknown && !AIRepairFacts.NeedsMaterials(blkPartialUnconfirmed)
            && blkPartialConfirmed.Kind == StepWhy.MaterialShort && AIRepairFacts.NeedsMaterials(blkPartialConfirmed),
            "SB-7: ScrapBlock distinguishes confirmed bases (MaterialShort) from unconfirmed bases (ChestUnknown) for both 0 and >0 chests");
    }

    static void TestMaintainOptionsAndUnusedMove()
    {
        var gearWith = new ReportGearFacts
        {
            MaintainOptions = new MaintainOptionsSnapshot
            {
                ShowFull = true,
                Cases = new List<GearCaseFact>
                {
                    new GearCaseFact { ItemId = "CopperMiningPick", PlaceKind = "bag", Slot = 2, Amount = 10, Max = 100, RepairScrap = 4, RepairByGame = true },
                },
                UnusedSalvageCount = 5,
                UnusedSalvageScrap = 12,
                UnusedSalvageSamples = new List<string> { "WoodMiningPick", "CopperSword", "TinHelm" },
            },
        };
        var linesWith = AIReportGear.MaintainOptionsLines(gearWith);
        bool hasLine = linesWith.Count > 0 && linesWith[linesWith.Count - 1] == "본 기지 상자의 안 씀 장비 분해 후보: 5개(예상 ScrapPart +12, WoodMiningPick·CopperSword·TinHelm 등) — maintain salvage from:\"unused\"로 꺼내 분해";

        var gearZero = new ReportGearFacts
        {
            MaintainOptions = new MaintainOptionsSnapshot
            {
                ShowFull = true,
                Cases = new List<GearCaseFact>
                {
                    new GearCaseFact { ItemId = "CopperMiningPick", PlaceKind = "bag", Slot = 2, Amount = 10, Max = 100, RepairScrap = 4, RepairByGame = true },
                },
                UnusedSalvageCount = 0,
            },
        };
        var gearHidden = new ReportGearFacts
        {
            MaintainOptions = new MaintainOptionsSnapshot
            {
                ShowFull = false,
                Cases = new List<GearCaseFact>
                {
                    new GearCaseFact { ItemId = "CopperMiningPick", PlaceKind = "bag", Slot = 2, Amount = 10, Max = 100, RepairScrap = 4, RepairByGame = true },
                },
                UnusedSalvageCount = 5,
                UnusedSalvageScrap = 12,
            },
        };
        var linesZero = AIReportGear.MaintainOptionsLines(gearZero);
        C(hasLine
            && !linesZero.Exists(l => l.StartsWith("본 기지 상자의 안 씀 장비 분해 후보:", StringComparison.Ordinal))
            && AIReportGear.MaintainOptionsLines(gearHidden).Count == 0,
            "SB-8: MaintainOptionsLines appends the 안 씀 gear salvage candidate summary line only when ShowFull && UnusedSalvageCount > 0");

        string bagNoChest = AIUnusedMove.WaitEvent(2, false, inBag: true), bagHasChest = AIUnusedMove.WaitEvent(2, true, inBag: true);
        string boxNoChest = AIUnusedMove.WaitEvent(2, false), boxHasChest = AIUnusedMove.WaitEvent(2, true);
        C(!bagNoChest.Contains("from:\"unused\"")
            && bagHasChest == bagNoChest + ". maintain salvage from:\"unused\"로 [안 씀] 상자의 장비를 분해하면 그 빈칸에 들어감"
            && boxNoChest == boxHasChest
            && boxNoChest.EndsWith("그대로 있음. 옮기지 않아도 maintain salvage from:\"unused\"가 [안 씀]의 것과 함께 분해함(분해 가능한 장비만)", StringComparison.Ordinal)
            && AIReportEvents.RenderEvent(EventRecord.StorageUnusedNoRoom(2, hasUnusedChest: false, inBag: true), 0, 0) == bagNoChest
            && AIReportEvents.RenderEvent(EventRecord.StorageUnusedNoRoom(2, hasUnusedChest: true, inBag: true), 0, 0) == bagHasChest
            && AIReportEvents.RenderEvent(EventRecord.StorageUnusedNoRoom(2, hasUnusedChest: false), 0, 0) == boxNoChest
            && AIReportEvents.RenderEvent(EventRecord.StorageUnusedNoRoom(2, hasUnusedChest: true), 0, 0) == boxHasChest,
            "SB-9: AIUnusedMove.WaitEvent names the batch salvage for pieces waiting in chests always, for those in the bag only when hasUnusedChest == true");
    }

    static void TestUnusedGearPlanUseAndWiring()
    {
        var pick4 = new GearPiece { Item = "WoodMiningPick", Kind = "MiningPick", At = GearAt.Bag, Owner = "Gemini", Slot = 4, Amount = 80, Max = 200 };
        var pick8 = new GearPiece { Item = "WoodMiningPick", Kind = "MiningPick", At = GearAt.Bag, Owner = "Gemini", Slot = 8, Amount = 80, Max = 200 };
        var slotsSalvage = new List<PlanStep> { new PlanStep("maintain", null, -1, null, mode: "salvage") { Slots = new[] { 4 } } };
        var unusedSalvage = new List<PlanStep> { new PlanStep("maintain", "WoodMiningPick", 3, null, mode: "salvage") { From = "unused" } };

        C(AIUnusedGear.PlanUseOf(pick4, slotsSalvage, null, true).Text != ""
            && AIUnusedGear.PlanUseOf(pick8, slotsSalvage, null, true).Text == ""
            && AIUnusedGear.PlanUseOf(pick4, unusedSalvage, null, true).Text == ""
            && AIUnusedGear.PlanUseOf(pick8, unusedSalvage, null, true).Text == "",
            "SB-10: AIUnusedGear protects salvage slots:[...] targets and does not protect bag pieces for salvage from:'unused'");

        // Source wiring checks (SALV-C1..C5 & R-2)
        string maintSrc = ReadS("AIMaintenance.cs");
        string salvageSrc = ReadS("AIMaintenance.Salvage.cs");
        string wfieldsSrc = ReadS("Core", "AIWFields.cs");
        string plannerSrc = ReadS("AIPlanner.cs");
        string depositsSrc = ReadS("AIShare.Deposits.cs");
        string brainMaintSrc = ReadS("AIBrain.MaintenanceScript.cs");
        string chestReportSrc = ReadS("AIShare.ChestReport.cs");
        string errandFastSrc = ReadS("AIInventory.ErrandFast.cs");

        C(maintSrc.Contains("foreach (var m in AIBase.BaseChests())")
            && !maintSrc.Contains("foreach (var m in AIBase.KnownChests())")
            && maintSrc.Contains("salvageGoalRev != s.SalvageGoal.GoalRev")
            && errandFastSrc.Contains("exact.salvageGoalRev = _move.salvageGoalRev;")
            && salvageSrc.Contains("private static UnusedScan ScanUnusedChests(World world, Entity player, ObjectID itemFilter)")
            && maintSrc.Contains("StepWhy noCandWhy = !scan.Ready ? StepWhy.ChestUnknown : scan.Cands.Count == 0 ? StepWhy.NoItem : StepWhy.None;")
            && maintSrc.Contains("takeFailKind = scan.Ready ? StepWhy.NoItem : StepWhy.ChestUnknown;")
            && salvageSrc.Contains("ignoreNoWay: true")
            && chestReportSrc.Contains("if (!e.roles.Roled) return e.roles.IsUnused(key)")
            && wfieldsSrc.Contains(@"AIMaintenance.State.SalvageGoal\tS\t시설·기지")
            && plannerSrc.Contains("from은 maintain salvage에서만 사용 가능")
            && depositsSrc.Contains("bool skipUnusedMark = false")
            && depositsSrc.Contains("toSlot, variation, skipUnusedMark);")
            && brainMaintSrc.Contains("inv.IsSalvageTake")
            && salvageSrc.Contains("static partial void FillUnusedSalvageSummary("),
            "SB-11: source wiring matches ScrapFetch BaseChests, SALV-C1..C5 guards, AIWFields SalvageGoal, non-salvage from guard, skipUnusedMark, IsSalvageTake, and FillUnusedSalvageSummary");
    }
}
