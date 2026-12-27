// maintain reinforce: its form, facility, durability confirmation, progress over one slot and a batch, costs over the bag and chests, the report's options, words and wiring.
using System;
using System.Collections.Generic;
using Stock = AIRepairFacts.CostStock;

public static class ReinforceTests
{
    static void C(bool ok, string what, string got = "") => Program.Check(ok, got == "" ? what : what + " — got " + got);
    const string Bench = "station:SalvageAndRepairStation@-7,-3", Forge = "station:UpgradeForge@3,4";

    public static void Run()
    {
        FormAndFacility();
        Confirmation();
        OneSlotProgress();
        Batch();
        Options();
        CostStock();
        FarChests();
        WordsAndDecisions();
        Wiring();
    }

    static void FormAndFacility()
    {
        PlanStep St(string item, int slot, Action<PlanStep> more = null, int count = -1)
        { var s = new PlanStep("maintain", item, count, null, -1, slot, "reinforce"); more?.Invoke(s); return s; }
        void All(PlanStep s) { s.All = true; s.AllGiven = true; }
        C(AIMaintenanceRules.Check(St("CopperSword", 0)) == null && AIMaintenanceRules.Check(St("CopperSword", 3, count: 1)) == null
            && AIMaintenanceRules.Check(St(null, 3)) == AIMaintenanceRules.ReinforceForm(null, 3) && AIMaintenanceRules.Check(St("CopperSword", -1)) != null
            && AIMaintenanceRules.Check(St("null", 3)) != null
            && AIMaintenanceRules.Check(St(null, -1, s => s.Slots = new[] { 3, 51 })) == null && AIMaintenanceRules.Check(St(null, -1, All)) == null && AIMaintenanceRules.Check(St("CopperSword", -1, All)) == null
            && AIMaintenanceRules.Check(St("CopperSword", -1, s => s.Slots = new[] { 3 })) == AIMaintenanceRules.ReinforceSlotsItemExclusiveWhy && AIMaintenanceRules.Check(St(null, 3, s => s.Slots = new[] { 3 })) != null
            && AIMaintenanceRules.Check(St(null, -1, s => { s.Slots = new[] { 3 }; All(s); })) != null && AIMaintenanceRules.Check(St("CopperSword", 3, All)) != null
            && AIMaintenanceRules.Check(St(null, -1, s => { All(s); s.CountGiven = true; }, 1)) != null
            && AIMaintenanceRules.Check(St("CopperSword", 3, s => s.From = "unused")) != null && AIMaintenanceRules.Check(St("CopperSword", 3, count: 2)) != null,
            "RF1 reinforce takes one item and its slot, or slots, or all (an item beside it); mixed selectors, from and a count over 1 are refused");
        bool one = true;
        foreach (var (mode, facility, act) in new[] { ("repair", "SalvageAndRepairStation", true), ("reinforce", "SalvageAndRepairStation", true), ("salvage", "SalvageAndRepairStation", true), ("upgrade", "UpgradeForge", true), ("recover", "UpgradeForge", false) })
        {
            string where = facility == "UpgradeForge" ? Forge : Bench, other = facility == "UpgradeForge" ? Bench : Forge;
            one &= AIMaintenanceRules.Mode(mode) && AIMaintenanceRules.FacilityName(mode) == facility
                && AIFacilityAct.MaintenanceStation(mode) == (act ? facility : "")
                && AIFacilityNoPath.IsFacilityAct("maintain." + mode) == act && AIFacilityNoPath.IsPlaceAct("maintain." + mode) == act
                && AIFacilityNoPath.TryParseWhere("maintain." + mode, where, out int _, out int _) == act && !AIFacilityNoPath.TryParseWhere("maintain." + mode, other, out int _, out int _);
        }
        var fail = AIFacilityAct.Failure(GoalKind.Maintenance, "reinforce", "CopperSword", "", Bench, "정비 막힘", (63, -7, -3));
        C(one && fail != null && fail.Act == "maintain.reinforce" && fail.WhyCode == "approach_no_path"
            && AIFacilityAct.Failure(GoalKind.Maintenance, "reinforce", "CopperSword", "", Forge, "x", default) == null
            && AIFacilityAct.WorkKey(GoalKind.Maintenance, "reinforce", "CopperSword", "", Bench) == AIFacilityAct.WorkKey(GoalKind.Maintenance, "repair", "", "", Bench),
            "RF2 every mode's facility comes from one table; a reinforcement shares the repair bench's access records");
    }

    static void Confirmation()
    {
        int R(int before, int after, bool same = true) => AIMaintenanceRules.InPlaceConfirmed("reinforce", same, before, after, AIMaintenanceRules.TargetAmount("reinforce", 100));
        C(AIMaintenanceRules.TargetAmount("reinforce", 100) == 200 && AIMaintenanceRules.TargetAmount("repair", 100) == 100
            && R(100, 200) == 1 && R(0, 200) == 1 && R(40, 188) == 1 && R(150, 199) == 1
            && R(40, 100) == 0 && R(150, 150) == 0 && R(150, 140) == 0 && R(100, 201) == 0 && R(100, 200, false) == 0,
            "RF3 reinforced: the same item, above what it had, above the maximum and at most twice it (a little wear since the request is still seen)");
        C(AIMaintenanceRules.InPlaceConfirmed("repair", true, 5, 100, 100) == 1 && AIMaintenanceRules.InPlaceConfirmed("repair", true, 5, 99, 100) == 0,
            "RF4 a repair is confirmed at its maximum exactly, as before");
    }

    sealed class Bag
    {
        public string Item = "CopperSword"; public int Amount = 100, Max = 100; public bool Fail;
        public RepairSlotProbe Probe(int slot) => new RepairSlotProbe
        {
            ReadFailed = Fail, ItemId = Fail ? "" : Item, Eligible = !Fail && Amount < AIMaintenanceRules.TargetAmount("reinforce", Max),
            AlreadyFull = !Fail && Amount >= AIMaintenanceRules.TargetAmount("reinforce", Max),
        };
    }
    static GoalRepairState Goal(Bag bag)
    {
        var rg = new GoalRepairState { GoalRev = 5, Mode = "reinforce" };
        AIMaintenanceScript.InitRepairQueue(rg, null, false, 4, "CopperSword", bag.Probe, () => throw new InvalidOperationException("no automatic pick"));
        return rg;
    }
    static bool Advance(GoalRepairState rg, Bag bag, out bool full, out bool readFailed, out bool limit, out string why)
        => AIMaintenanceScript.AdvanceRepairQueue(rg, null, false, 4, "CopperSword", true, bag.Probe, () => throw new InvalidOperationException("no automatic pick"),
            MaintenanceScriptParams.Default.MaxNoConfirmRetries, out full, out readFailed, out _, out limit, out _, out why, out _);

    static void OneSlotProgress()
    {
        var bag = new Bag(); var rg = Goal(bag);
        bool open = Advance(rg, bag, out _, out _, out _, out _) && !rg.IsCompleted;
        bag.Amount = 200;
        bool done = rg.RecordConfirmed(11, 5, true, 4, "CopperSword"), again = rg.RecordConfirmed(11, 5, true, 4, "CopperSword");
        C(open && done && !again && rg.IsCompleted && rg.DoneItems.Count == 1 && Advance(rg, bag, out _, out _, out _, out _)
            && rg.PartialDoneWords() == "1개 강화 완료(슬롯 4 CopperSword)", "RF5 a piece at its maximum is still to be reinforced; one confirmed run ends the goal once", rg.PartialDoneWords());
        var fullBag = new Bag { Amount = 200 };
        C(!Advance(Goal(fullBag), fullBag, out bool full, out _, out _, out _) && full, "RF6 a piece at twice its maximum has nothing left to reinforce");
        var bad = new Bag { Fail = true };
        C(!Advance(Goal(bad), bad, out _, out bool readFailed, out _, out _) && readFailed, "RF7 an unreadable slot is read again, not taken as done");
        var worn = new Bag(); var retry = Goal(worn);
        retry.NoteUnconfirmedRetry(21, 4);
        bool second = Advance(retry, worn, out _, out _, out _, out _);
        retry.NoteUnconfirmedRetry(22, 4);
        bool third = Advance(retry, worn, out _, out _, out bool limit, out string limitWhy);
        C(second && !third && limit && limitWhy.Contains("강화 요청 뒤"), "RF8 one request again after an unconfirmed one, then blocked", limitWhy);
        var late = new Bag { Fail = true }; var lateGoal = Goal(late);
        late.Fail = false; late.Item = "WoodSword";
        C(!Advance(lateGoal, late, out _, out _, out _, out string lateWhy) && !lateGoal.HasCurrent && lateWhy.Contains("WoodSword") && lateWhy.EndsWith("대상이 바뀌어 강화를 마칠 수 없음", StringComparison.Ordinal),
            "RF8b a slot first read late must still hold the item the goal named", lateWhy);
        var same = new Bag { Fail = true }; var sameGoal = Goal(same); same.Fail = false;
        var any = new Bag { Fail = true, Amount = 5 }; var anyGoal = new GoalRepairState { GoalRev = 5 };
        AIMaintenanceScript.InitRepairQueue(anyGoal, null, false, 4, "", any.Probe, () => throw new InvalidOperationException("no automatic pick"));
        any.Fail = false; any.Item = "WoodSword";
        C(Advance(sameGoal, same, out _, out _, out _, out _) && sameGoal.CurrentPin.ItemId == "CopperSword"
            && AIMaintenanceScript.AdvanceRepairQueue(anyGoal, null, false, 4, "", true, any.Probe, () => throw new InvalidOperationException("no automatic pick"), 2, out _, out _, out _, out _, out _, out _, out _)
            && anyGoal.CurrentPin.ItemId == "WoodSword", "RF8c the named item read late, or a repair of a slot alone, goes on");
        var swapped = new Bag(); var moved = Goal(swapped); swapped.Item = "WoodSword";
        C(!Advance(moved, swapped, out _, out _, out _, out string movedWhy) && movedWhy.EndsWith("대상이 바뀌어 강화를 마칠 수 없음", StringComparison.Ordinal), "RF9 another item in the slot stops the goal", movedWhy);
    }

    static void Batch()
    {
        var ranks = new List<MaintSlotRank>
        {
            new MaintSlotRank { Slot = 6, ItemId = "IronAxe", Amount = 320, MaxDurability = 350 },
            new MaintSlotRank { Slot = 1, ItemId = "FlintlockMusket", Amount = 250, MaxDurability = 250 },
        };
        RepairSlotProbe Probe(int slot) => new RepairSlotProbe { Eligible = true, ItemId = ranks.Find(r => r.Slot == slot).ItemId };
        GoalRepairState All(string mode, string item = "")
        {
            var rg = new GoalRepairState { GoalRev = 5, IsBatch = true, Mode = mode };
            AIMaintenanceScript.InitRepairQueue(rg, null, true, -1, item, Probe, () => (ranks, false));
            return rg;
        }
        bool Go(GoalRepairState rg, Func<int, RepairSlotProbe> probe, out StepWhy kind, out string why, out List<string> items)
            => AIMaintenanceScript.AdvanceRepairQueue(rg, null, true, -1, "", true, probe, () => (ranks, false), 2, out _, out _, out _, out _, out kind, out why, out items);
        var part = All("reinforce");
        C(part.Queue.Count == 2 && part.Queue[0].Slot == 6 && part.Queue[1].Slot == 1 && All("reinforce", "FlintlockMusket").Queue.Count == 1 && All("repair").Queue.Count == 0,
            "RF35 all takes the targets in the order given, an item only narrows them; a repair of all still takes the worn ones");
        part.RecordConfirmed(31, 5, true, 6, "IronAxe");
        bool open = Go(part, Probe, out _, out _, out _) && !part.IsCompleted;
        part.SkipCurrentShort("TinBar 3개 부족(main 0/3)", StepWhy.MaterialShort, new[] { "TinBar" });
        string note = AIMaintenanceScript.FormatRepairDoneNote(part, "끝");
        C(open && Go(part, Probe, out _, out _, out _) && part.IsCompleted
            && note == "1개 강화 완료(슬롯 6 IronAxe), 못 한 것 1개: 슬롯 1 FlintlockMusket(TinBar 3개 부족(main 0/3)). 끝"
            && part.PartialDoneWords() == "1개 강화 완료(슬롯 6 IronAxe), 못 한 것 1개: 슬롯 1 FlintlockMusket(TinBar 3개 부족(main 0/3))",
            "RF36 one piece reinforced is a goal done, the one left out is told with why", note);
        var none = All("reinforce");
        none.SkipCurrentShort("IronBar 3개 부족(main 0/3)", StepWhy.MaterialShort, new[] { "IronBar" });
        none.SkipCurrentShort("TinBar 3개 부족(main 0/3) — 길 없음", StepWhy.ChestNoWay, new[] { "TinBar" });
        C(!Go(none, Probe, out var noneKind, out string noneWhy, out var noneItems) && !none.IsCompleted && noneKind == StepWhy.MaterialShort && string.Join(",", noneItems) == "IronBar,TinBar"
            && noneWhy == "강화한 장비가 없음. 못 한 것 2개: 슬롯 6 IronAxe(IronBar 3개 부족(main 0/3)), 슬롯 1 FlintlockMusket(TinBar 3개 부족(main 0/3) — 길 없음)",
            "RF37 with every piece left out the goal is blocked, with each why", noneWhy);
        // the second piece is another one by now: a reinforcement goes on without it, a repair stops
        RepairSlotProbe Changed(int slot) => slot == 1 ? new RepairSlotProbe { Eligible = true, ItemId = "WoodSword" } : Probe(slot);
        ranks[0].Amount = ranks[1].Amount = 10;
        bool Ends(string mode, out string why)
        {
            var rg = All(mode);
            rg.RecordConfirmed(41, 5, true, rg.CurrentPin.Shown, "");
            if (rg.CurrentPin.Slot != 1) { why = "queue order"; return false; }
            return Go(rg, Changed, out _, out why, out _) && rg.IsCompleted;
        }
        bool repaired = Ends("repair", out string changedWhy);
        C(Ends("reinforce", out _) && !repaired && changedWhy.EndsWith("대상이 바뀌어 수리를 마칠 수 없음", StringComparison.Ordinal), "RF38 a repair of several still ends only when every piece is done", changedWhy);
    }

    static void Options()
    {
        C(string.Join(",", AIReinforceOptions.Order(6, 1, 8, new[] { 50, 51, -1, 53 })) == "6,1,8,50,51,53" && string.Join(",", AIReinforceOptions.Order(8, -1, 8, new[] { 50 })) == "8,50",
            "RF39 weapons, pick, worn gear; a slot named twice is taken once");
        C(AIReinforceOptions.Wanted(0, 350) && AIReinforceOptions.Wanted(350, 350) && !AIReinforceOptions.Wanted(351, 350) && !AIReinforceOptions.Wanted(0, 0)
            && AIReinforceOptions.CanGet(3, 1, 2) && !AIReinforceOptions.CanGet(3, 1, 1), "RF40 gear above its maximum is left out; a material counts over the bag and the chests");
        var lines = AIReinforceOptions.Lines(new List<ReinforcePieceFact>
        {
            new ReinforcePieceFact { ItemId = "IronAxe", Slot = 6, Held = true, Amount = 320, Max = 350, Damage = 191, Costs = { new BuildMatFact { ItemId = "ScrapPart", Need = 1, Shared = 2443 }, new BuildMatFact { ItemId = "IronBar", Need = 3, Bag = 5, Shared = 203 } } },
            new ReinforcePieceFact { ItemId = "IronHelm", Slot = 51, Worn = true, Amount = 0, Max = 200, Costs = { new BuildMatFact { ItemId = "IronBar", Need = 2, Bag = 5, Shared = 203 } } },
        });
        C(lines.Count == 3 && lines[0] == "강화 = 수리 + 내구도 최대의 2배 + 최대를 넘는 동안 무기 피해·장비 효과 +15%. 수리에 드는 폐품 조각에 아래 재료가 더 듦"
            && lines[1] == "IronAxe[슬롯 6, 손] 내구도 320/350→700 · 무기 피해 191→220 · IronBar 3(가방 5·상자 몫 203), ScrapPart 1(가방 0·상자 몫 2443)"
            && lines[2] == "IronHelm[착용 51] 내구도 0/200→400 · IronBar 2(가방 5·상자 몫 203)" && AIReinforceOptions.Lines(new List<ReinforcePieceFact>()).Count == 0,
            "RF41 one line says the rule, one line a piece", string.Join(" | ", lines));
    }

    static string Body(string name, string file) => RoslynRules.FindMethod(RoslynRules.Parse(file), name, "AIMaintenance").ToString();
    static void CostStock()
    {
        var bagOnly = new Stock { Bag = 10 };
        C(bagOnly.Available == 10 && AIRepairFacts.CostWords("CopperBar", 3, bagOnly) == "CopperBar 3(main 10)"
            && AIRepairFacts.LackWords("ScrapPart", 2, new Stock(), out string shape0) == "ScrapPart 2개 부족(main 0/2)" && shape0 == "ScrapPart #개 부족(main #/#)",
            "RF10 costs paid from the bag keep their words");
        var near = new Stock { Bag = 1, Near = 6, NearMine = 1, NearChests = 2 };
        string lack = AIRepairFacts.LackWords("CopperBar", 3, near, out string shape);
        C(near.Available == 2 && near.NearHeld == 5 && AIRepairFacts.CostWords("CopperBar", 3, near) == "CopperBar 3(main 1·시설 10칸 안 상자 6 중 내 몫 1)"
            && lack == "CopperBar 1개 부족(필요 3: main 1·시설 10칸 안 상자 6 중 내 몫 1)" && shape == "CopperBar #개 부족(필요 #: main #·시설 10칸 안 상자 # 중 내 몫 #)",
            "RF11 the station's chests count as far as they are mine", lack);
        string part = AIRepairFacts.LackWords("CopperBar", 5, near, out string partShape, 2);
        C(part == "CopperBar 1개 부족(필요 5: main 1·시설 10칸 안 상자 6 중 내 몫 1·더 먼 공용 상자에서 꺼낼 수 있는 2)"
            && partShape == "CopperBar #개 부족(필요 #: main #·시설 10칸 안 상자 # 중 내 몫 #·더 먼 공용 상자에서 꺼낼 수 있는 #)"
            && AIRepairFacts.LackWords("TinBar", 3, new Stock(), out _, 2) == "TinBar 1개 부족(필요 3: main 0·더 먼 공용 상자에서 꺼낼 수 있는 2)",
            "RF11b a piece left out lacks only what the farther chests cannot give either", part);
        C(Body("ReinforceTargets", "AIMaintenance.Reinforce.cs").Contains("AIInventory.SlotsFor(world, player, SlotAct.Wear)") && !AISlotActs.Takes(SlotAct.Wear, SlotKind.SetSlot, "head"),
            "RF11d a reinforcement of all takes the worn armor only, not that of a gear set not worn");
        C(Body("ScriptLoadCandidates", "AIMaintenance.cs").Contains("ReportMissing(s, request, chosenSel, StillLacking(request, out _), scrapBlock);")
            && Body("LeaveOutShort", "AIMaintenance.Reinforce.cs").Contains("StillLacking(request, out var items)"),
            "RF11c the first piece left out is reported with the same lack as the goal's result");
        var owed = new Stock { Bag = 3, Owed = 3, Near = 6, NearMine = 6, NearChests = 1 };
        C(owed.BagMine == 0 && owed.Available == 6 && AIRepairFacts.CostWords("CopperBar", 3, owed) == "CopperBar 3(main 3 중 남의 몫 3·시설 10칸 안 상자 6)"
            && AIShareRules.MustDepositBeforeUse(3, owed.Bag, owed.Owed) && !AIShareRules.MustDepositBeforeUse(3, 6, 3)
            && AIPlanShare.MaintainDepositFirstText("CopperBar", 3, 3, "reinforce") == "공용: 가방의 CopperBar 3개 중 3개는 남의 몫(맡길 것) — 시설이 가방부터 써서 남의 몫을 쓰게 되니 공용 상자에 먼저 맡긴 뒤 강화함",
            "RF12 others' share in the bag is not mine to spend: with enough beside the station it is deposited first");
        C(AIRepairFacts.KeepFor(true, "reinforce", true, 3) == 3 && AIRepairFacts.KeepFor(true, "reinforce", true, 3, bagMine: 1) == 1 && AIRepairFacts.KeepFor(true, "repair", true, 3, bagMine: 0) == 0
            && AIRepairFacts.KeepFor(false, "reinforce", true, 3) == 0 && AIRepairFacts.KeepFor(true, "reinforce", false, 3) == 0 && AIRepairFacts.KeepFor(true, "upgrade", true, 3) == 0,
            "RF13 tidy keeps the goal's need out of my own part of the bag only, so others' share can still be deposited");
        AIRepairFacts.BatchScrapNeed(new[] { 2, 2 }, new Stock { Bag = 1, Near = 5, NearMine = 5 }.Available, out _, out _, out int first, out int total);
        C(first == 0 && total == 0, "RF14 a repair queue the station's chests can pay sends nobody to a far chest");
    }

    static void FarChests()
    {
        AIRepairFacts.ScrapChest Chest(int x, int seen, int may, bool noWay = false) => new AIRepairFacts.ScrapChest { Key = $"chest:{x},0", X = x, Y = 0, Seen = seen, May = may, OpenedUnix = 90, NoWay = noWay };
        // walk / stock: my share of the chests with a way / of all of them, the station's included; used: what the station gives of it
        (AIRepairFacts.ScrapPlan plan, bool route, ChestBlock block) Far(int first, int walk, int stock, int used, params AIRepairFacts.ScrapChest[] chests)
        {
            var plan = AIRepairFacts.PlanScrap(chests, first, 0, 0, 0, 0, AIRepairFacts.FarShare(walk, stock, used, out int rest));
            bool route = AIRepairFacts.RouteLimited(plan, chests, first, rest);
            return (plan, route, plan.Total >= first ? null : AIRepairFacts.ScrapBlock(plan, chests, first, route, new ChestBlocks(), 100, true, "CopperBar"));
        }
        var part = Far(5, 5, 10, 3, Chest(20, 2, 2), Chest(30, 5, 5, noWay: true));
        var shut = Far(1, 1, 2, 1, Chest(30, 1, 1, noWay: true));
        C(part.plan.Total == 2 && part.plan.Order.Count == 1 && part.block.Kind == StepWhy.ChestNoWay && part.block.MoveBlocked
            && shut.plan.Total == 0 && shut.plan.Take == 0 && shut.block.Kind == StepWhy.ChestNoWay,
            "RF15 a far chest without a way gives nothing: what the rest cannot fill is blocked for the way, nothing is taken in part", part.block.Words);
        var enough = Far(2, 5, 10, 3, Chest(20, 2, 2), Chest(30, 5, 5, noWay: true));
        var nearShut = Far(1, 1, 2, 1, Chest(20, 1, 1));
        C(enough.plan.Total == 2 && enough.plan.TakeKey == "chest:20,0" && nearShut.plan.Total == 1 && nearShut.plan.TakeKey == "chest:20,0",
            "RF15b the chests with a way that hold enough are used, whatever the others and the station's own chests are like");
        // the report adds this to the station's 3; the walk's cap alone (FarShare 5) counts them twice while a chest is shut
        var told = Far(1, 5, 10, 3, Chest(20, 2, 2), Chest(30, 5, 5, noWay: true));
        C(told.plan.Total == 2 && Body("ReinforcePiece", "AIMaintenance.Reinforce.cs")
                .Contains("cost.Stock.NearMine + PlanFetch(world, player, request, cost, 1, f.LiveRepairTile, AIBody.TileOf(f.O.pos)).Plan.Total"),
            "RF15f the report counts the far chests as the errand does: one without a way gives nothing");
        var claimed = Far(1, 0, 1, 1, Chest(20, 1, 0));
        C(claimed.plan.Total == 0 && !claimed.route && claimed.block.Kind == StepWhy.ShareShort, "RF15c my share spent at the station: what others hold is a share lack, not a way", claimed.block.Words);
        var bagOnly = Far(3, 40, 40, 0, Chest(10, 40, 40), Chest(20, 11, 11));
        var bagRoute = Far(3, 0, 8, 0, Chest(10, 8, 0, noWay: true));
        C(bagOnly.plan.Total == 40 && bagOnly.plan.Take == 3 && bagOnly.plan.TakeKey == "chest:10,0" && bagRoute.block.Kind == StepWhy.ChestNoWay && Far(3, 2, 2, 0, Chest(10, 8, 2)).block.Kind == StepWhy.ShareShort,
            "RF15d with no chest beside the station the errand, the route block and the share block are as before");
        C(AIRepairFacts.StillToGet(2, 0, false) && !AIRepairFacts.StillToGet(2, 0, true) && !AIRepairFacts.StillToGet(2, 2, false), "RF15e what the far chests can give is not still to be got");
        ChestBlock Block(int first, int cap, Stock near, params AIRepairFacts.ScrapChest[] chests)
            => AIRepairFacts.ScrapBlock(AIRepairFacts.PlanScrap(chests, first, 0, 0, 0, 0, cap), chests, first, false, new ChestBlocks(), 100, true, "CopperBar", near);
        var held = Block(2, 0, new Stock { Near = 6, NearMine = 1, NearChests = 1 });
        C(held.Kind == StepWhy.ShareShort && !held.MoveBlocked && held.Words == "시설 10칸 안 상자 CopperBar 6개 중 5개는 남의 계획 몫; 시설 10칸 밖의 공용 기지 상자 없음 · CopperBar 부족",
            "RF16 the station's chests hold others' share: a share lack said by itself", held.Words);
        var farHeld = Block(1, 0, new Stock { Near = 1, NearMine = 1, NearChests = 1 }, Chest(20, 1, 0));
        C(farHeld.Kind == StepWhy.ShareShort && !farHeld.MoveBlocked && !farHeld.Words.Contains("길"), "RF17 a far chest under another's plan is a share lack, whatever the way to the station's chests", farHeld.Words);
        var none = Block(3, 0, new Stock { NearChests = 1 }, Chest(20, 1, 1));
        C(none.Kind == StepWhy.MaterialShort && none.Words.Contains("CopperBar") && none.Words.Contains("2개 모자람") && !none.Words.Contains("ScrapPart"), "RF18 a real lack names the item and how many", none.Words);
        var noWay = new ChestBlock(StepWhy.ChestNoWay, "상자까지 길 없음", true);
        var both = AIRepairFacts.ShortBlock(new[] { noWay, none });
        C(both.Kind == StepWhy.MaterialShort && !both.MoveBlocked && both.Words.Contains("길 없음") && AIRepairFacts.ShortBlock(new[] { noWay, held }).Kind == StepWhy.ChestNoWay,
            "RF19 of two lacking items a real lack of material decides the block");
        var after = AIRepairFacts.AfterTried(none, new ChestBlock(StepWhy.NotInChest, "상자 (20,0)에 CopperBar 꺼내러 갔으나 적음"));
        C(after.Kind == StepWhy.MaterialShort && AIRepairFacts.NeedsMaterials(after) && after.Words == none.Words + " · 앞서 상자 (20,0)에 CopperBar 꺼내러 갔으나 적음" && AIRepairFacts.AfterTried(null, none) == null,
            "RF20 what is judged now decides; the errand that failed before is told after it");
        var goal = new object(); var progress = new LifeProgress(); progress.Reset(goal, 5);
        var reinforce = new LifeSelection { Branch = "maintenance", Mode = "reinforce", Item = "CopperSword", Slot = 4, Where = Bench, Goal = goal, GoalRevision = 5, MatchesGoal = true, RequestedCount = 1 };
        var fetch = AIRepairFacts.FetchLife(reinforce, 3, "CopperBar");
        C(fetch.Item == "CopperBar" && fetch.Branch == "inventory" && !fetch.MatchesGoal && fetch.Goal == null && fetch.GoalRevision == 5 && progress.Remaining(reinforce, 1) == 1,
            "RF21 a material errand is no work of the reinforcement");
        C(AIRepairFacts.FetchWords(3, "chest:-79,33", 3, "reinforce", "CopperBar") == "강화에 쓸 CopperBar 3개를 공용 상자 chest:-79,33에서 꺼냄(가방에 3개 더 필요)"
            && AIRepairFacts.FetchWords(2, "chest:-79,33", 2, "reinforce") == "강화에 쓸 폐품 조각 2개를 공용 상자 chest:-79,33에서 꺼냄(가방에 2개 더 필요)", "RF22 the errand's words name the goal and the item");
    }

    static void WordsAndDecisions()
    {
        var full = new MaintenanceItemFact("CopperSword", 0, 250, 250, 1, GearRole.Melee, 0, 0);
        var twice = new MaintenanceItemFact("CopperSword", 0, 500, 250, 1, GearRole.Melee, 0, 0);
        string Result(bool confirmed, bool late, params MaintenanceMaterialDelta[] mats)
            => AIMaintenanceFacts.RenderResult(AIMaintenanceFacts.CopyResult(MaintenanceResultFact.RepairOutcome(confirmed, late, true, full, confirmed ? twice : full, mats, "", true)));
        string bag = Result(true, false, new MaintenanceMaterialDelta("CopperBar", 10, 7, 3));
        C(bag == "실제 내구도 변화 확인; 재료 결과는 별도. 장비 CopperSword(변형 0, 새것(내구도 250/250), 개수 1)→CopperSword(변형 0, 강화됨(내구도 500/최대 250, 강화분 250), 개수 1), 내구도 변화 확인. CopperBar 가방·파우치 10→7, 실제 감소 3, 요청 비용 3",
            "RF23 the result says from what to what and the material spent", bag);
        C(Result(true, true, new MaintenanceMaterialDelta("CopperBar", 1, 0, 3, 6, 4)).EndsWith("CopperBar 가방·파우치 1→0·시설 10칸 안 상자 6→4, 실제 감소 3, 요청 비용 3", StringComparison.Ordinal)
            && Result(true, true, new MaintenanceMaterialDelta("CopperBar", 1, 0, 3, 6, -1)).EndsWith("CopperBar 가방·파우치 1→0·시설 10칸 안 상자 6→못 읽음, 실제 감소는 가방 1까지 확인, 요청 비용 3", StringComparison.Ordinal),
            "RF24 material drawn from the station's chests is told apart, unread ones as unread");
        C(Result(true, true).StartsWith("게시한 강화의 실제 내구도 변화 확인. ", StringComparison.Ordinal) && Result(false, true).StartsWith("게시한 강화 요청 소비 확인; target 변화 미확인. ", StringComparison.Ordinal)
            && Result(false, false).StartsWith("요청 처리 확인, 강화 상태 변화 미확인. ", StringComparison.Ordinal), "RF25 a reinforcement is never called a repair in its result");
        var slot = new MaintenanceSlotFact { Kind = "reinforce", Mode = "reinforce", Where = Bench, SourceSlot = 12, ItemId = "CopperSword", Posted = true, Observation = "정상 정비 요청 게시; 소비/장비 변화 미확인" };
        C(AIReportGear.RenderPending(slot) == $"진행 중 정비(강화, {Bench}, 칸 12): 요청 처리 대기 중. 정상 정비 요청 게시; 소비/장비 변화 미확인", "RF26 a reinforcement under way shows no input, level or take-back", AIReportGear.RenderPending(slot));
        C(AIGearWear.WeaponDamage(20, 250, 250) == 20 && AIGearWear.WeaponDamage(20, 251, 250) == 23 && AIGearWear.WeaponDamage(10, 500, 250) == 12 && AIGearWear.WeaponDamage(30, 500, 250) == 34 && AIGearWear.WeaponDamage(20, 0, 250) == 20,
            "RF27 the weapon damage above the maximum durability: ×1.15, halves to even");
        var P = MaintenanceScriptParams.Default;
        MaintPick Pick(string mode, MaintRole role) => new MaintenanceScriptState(3).Decide(new List<MaintRow> { new MaintRow { Role = role, Key = "k", ExKey = "k", Kind = "maintain", Dist = 1f, EnemyDist = -1f } },
            new MaintScriptFacts { Now = 1f, Mode = mode, StepKey = "rf:" + mode + role, Hp = 100, MaxHp = 100, Hunger = 80 }, P);
        var act = Pick("reinforce", MaintRole.Reinforce); var up = Pick("upgrade", MaintRole.Upgrade); var errand = Pick("reinforce", MaintRole.ScrapFetch); var scrap = Pick("repair", MaintRole.ScrapFetch);
        C(act.Rule == "M-강화" && act.Why.Contains("장비 강화") && up.Rule == "M-업그레이드" && errand.Rule == "M-재료꺼내기" && errand.Why.Contains("강화에 부족한 재료") && scrap.Rule == "M-폐품꺼내기",
            "RF28 the decision names reinforcement, upgrade and their errands apart", $"{act.Rule}, {up.Rule}, {errand.Rule}, {scrap.Rule}");
        var none = new MaintenanceScriptState(3).Decide(new List<MaintRow>(), new MaintScriptFacts { Now = 1f, Mode = "reinforce", StepKey = "rf:full", Hp = 100, MaxHp = 100, Hunger = 80, AllSkippedFull = true }, P);
        C(none.Kind == MaintPickKind.Block && none.BlockedKind == StepWhy.NothingToDo && none.BlockedWhy == "지정한 장비가 이미 최대로 강화됨"
            && AIMaintenanceRules.ReinforcedFull(500, 250) == "지정한 장비가 이미 최대로 강화됨(내구도 500/최대 250, 강화 상한 500)", "RF29 already reinforced to the top is said as such");
        var lack = new MaintenanceShortageFact { GoalRev = 3, Mode = "reinforce", TargetItemId = "CopperSword", TargetSlot = 4, Items = new List<ShortageItemFact> { new ShortageItemFact { ItemId = "CopperBar", Need = 3, Have = 1, Lack = 2 } } };
        C(AIReportGear.MatchesHeldMaintenance(lack, new List<SideStep> { new SideStep { At = "held", Do = "maintain", Mode = "reinforce", Item = "CopperSword", Slot = 4 } })
            && !AIReportGear.MatchesHeldMaintenance(lack, new List<SideStep> { new SideStep { At = "held", Do = "maintain", Mode = "repair", Item = "CopperSword", Slot = 4 } }), "RF30 a held reinforcement keeps its lacking materials");
    }

    static void Wiring()
    {
        var mt = RoslynRules.Parse("AIMaintenance.cs");
        var count = RoslynRules.FindMethod(mt, "CountStock", "AIMaintenance");
        string src = BagTidyTests.Src("AIMaintenance.cs"), usable = RoslynRules.FindMethod(mt, "ReadUsableCosts", "AIMaintenance").ToString();
        string Body(string name) => RoslynRules.FindMethod(mt, name, "AIMaintenance").ToString();
        C(RoslynRules.HasCall(count, "AICraft.CraftChests") && RoslynRules.HasCall(count, "AIShare.PressAvailable") && RoslynRules.HasCall(count, "AIShare.OwedCount")
            && usable.Contains("CountStock(world, station, player, request, cost)")
            && Body("ExactCandidate").Contains("ReadUsableCosts(world, player, atEntity,") && Body("StaleFact").Contains("ReadUsableCosts(world, player, request.Station,") && src.Contains("if (!ReadUsableCosts(world, player, request.Station, request.Mode, item, actual, out why) || !CostsEqual(request, actual))"),
            "RF31 a request's costs count the station's own chests with the craft button's set and share rule, at the same station when chosen and when checked again");
        C(!Body("ReadCosts").Contains("CountStock") && !Body("CopyCosts").Contains("CountStock") && !Body("RepairCostOf").Contains("ReadUsableCosts") && Body("RepairCostOf").Contains("ReadCosts("),
            "RF31b the report's repair cost looks into no chest");
        foreach (string post in new[] { "StaleFact", "Post" })
            C(src.Contains(post == "Post" ? "MissingFact(actual) ?? DepositFirstFact(actual, request.Mode, out _)" : "MissingFact(costs) ?? DepositFirstFact(costs, request.Mode, out _)"),
                $"RF32 {post} looks again at the stock and at others' share in the bag");
        C(RoslynRules.HasCall(RoslynRules.FindMethod(mt, "ConfirmRepair", "AIMaintenance"), "AIBase.NoteButtonChests") && RoslynRules.HasCall(RoslynRules.FindMethod(mt, "ObserveUpgrade", "AIMaintenance"), "AIBase.NoteButtonChests")
            && RoslynRules.HasCall(RoslynRules.FindMethod(RoslynRules.Parse("AIBrain.MaintenanceScript.cs"), "MaintenanceScriptApply", "AIBrain"), "AIPlanner.DepositFirstRecheck"),
            "RF33 chests drawn from are read again, and a block for others' share asks for its deposit first");
        foreach (string name in new[] { "ExactCandidate", "ScriptLoadCandidates" })
        {
            string body = Body(name); int mark = body.IndexOf("DepositFirstFact(", StringComparison.Ordinal), fetch = body.IndexOf("MaterialFetch(", StringComparison.Ordinal);
            C(fetch >= 0 && mark > fetch && body.Contains("== null || scrapBlock?.Kind == StepWhy.BagNoRoom ? DepositFirstFact(") && body.IndexOf("DepositFirstFact(", mark + 1, StringComparison.Ordinal) < 0,
                $"RF33b {name} marks others' share in the bag only when the request would spend it or the errand has no bag slot");
        }
        var step = new PlanStep("maintain", "CopperSword", -1, slot: 4, mode: "reinforce");
        C(AIPlanShare.DepositFirstBefore(true, step, "", false, new List<PlanStep>()) && !AIPlanShare.DepositFirstBefore(true, step, "", false, new List<PlanStep> { step }),
            "RF33c the deposit goes in front of a step once, however often it is marked");
        C(Body("PlanFetch").Contains("cost.FarCovers = p.Plan.Total >= p.First;") && Body("ReportMissing").Contains("c.Item == ObjectID.ScrapPart && c.ToGet")
            && BagTidyTests.Src("AIMaintenance.Facts.cs").Contains("if (!c.ToGet) continue;"), "RF33d the salvage hint and the shortage fact leave out what the far chests can give");
        C(BagTidyTests.Src("AIUnusedGearFacts.cs").Contains("p.Value = AIGearWear.WeaponDamage(dmg, p.Amount, p.Max);"), "RF34b the tidy question's weapon value follows the durability too");
        C(BagTidyTests.Src("AIGearState.cs").Contains("hit = AIGearWear.WeaponDamage(dmg, x.amount, max);"), "RF34 the gear report's weapon damage follows the durability");
    }
}
