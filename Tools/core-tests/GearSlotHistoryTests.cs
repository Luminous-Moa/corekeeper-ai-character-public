// GearSlotHistoryTests — end-to-end and counterexample tests for GearSlotHistoryRing, GearWatch seq/episode,
// GearAlertQueue re-arm merging, InventoryMove endpoint classification, and AIReportGear cleared-alert rendering.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

public static class GearSlotHistoryTests
{
    static void Check(bool cond, string msg) => Program.Check(cond, msg);
    static GearItem Pick(int slot, int amount, int max = 90, bool held = false, string id = "CopperMiningPick")
        => new GearItem(slot, id, 0, GearRole.Pick, amount, max, held);
    static GearItem Helm(int slot, int amount, int max = 100, string id = "CopperHelm")
        => new GearItem(slot, id, 0, GearRole.Armor, amount, max);
    static string Src(string rel)
        => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    static ReportGearFacts BaseReport(List<GearAlertEvent> alerts, List<GearItemFact> inv, GearSlotHistorySnapshot snap)
        => new ReportGearFacts
        {
            AlertEvents = alerts ?? new List<GearAlertEvent>(),
            Inventory = inv == null ? null : new GearInventorySnapshot { Items = inv },
            RepairStation = new RepairStationSnapshot { HasKnown = true, KnownX = -10, KnownY = 5 },
            SlotHistory = snap,
        };

    public static void Run()
    {
        EndToEndFlow();
        ReportGatherRepairSameReport();
        InventoryMoveDirectionCounterexamples();
        MisattributionAndReadFailureCounterexamples();
        SequenceEpisodeAndOverflowCounterexamples();
        MemberIsolationAndReset();
        WiringChecks();
    }

    // End-to-end: baseline Observe -> broken/worn detection -> combat defer -> confirmed move/repair ->
    // post-combat TryTakeEvents -> GearAlertQueue Add/Take/Lost recovery -> AIReportGear.GearAlertField.
    static void EndToEndFlow()
    {
        // 1) Combat defer -> direct swap out to bag slot 12 -> post-combat issue -> Lost recovery -> render
        var ring = new GearSlotHistoryRing();
        var watch = new GearWatch(ring);
        var queue = new GearAlertQueue();

        watch.Observe(new List<GearItem> { Pick(0, 50, held: true), Pick(12, 90) });
        watch.Observe(new List<GearItem> { Pick(0, 0, held: true), Pick(12, 90) });
        Check(!watch.TryTakeEvents(true, new List<GearItem> { Pick(0, 0, held: true), Pick(12, 90) }, out _, out _) && watch.Deferred,
            "GSH-E2E1 combat defers broken pick alert");

        // During combat, code swaps broken pick (slot 0, amount 0) with fresh pick (slot 12, amount 90)
        AIGearSlotHistory.RecordInventoryMove(ring, new InventoryMoveSlotInfo
        {
            UsesSingleSlotQuantity = true,
            FromIsPlayer = true, ToIsPlayer = true, SameEntity = true,
            FromSlot = 0, ToSlot = 12,
            BeforeFromId = "CopperMiningPick", BeforeFromVariation = 0, BeforeFromAmount = 0, BeforeFromHasDurability = true,
            BeforeToId = "CopperMiningPick", BeforeToVariation = 0, BeforeToAmount = 90, BeforeToHasDurability = true,
        }, 1000);

        var afterSwap = new List<GearItem> { Pick(0, 90, held: true), Pick(12, 0) };
        bool took = watch.TryTakeEvents(false, afterSwap, out string trig, out var evItems);
        Check(took && trig == "gear_broken" && evItems.Count == 1 && evItems[0].AmountAtEvent == 0 && evItems[0].Broken && evItems[0].Episode == 1,
            "GSH-E2E1 post-combat TryTakeEvents preserves original broken AmountAtEvent=0 despite slot swap");

        queue.Add(new GearAlertEvent { Id = 1, Unix = 1001, Trigger = trig, Items = evItems });
        var firstTake = queue.Take();
        queue.Lost(); // simulate lost report; queue must preserve DetectedSeq & Episode
        var secondTake = queue.Take();
        var inv = new List<GearItemFact>
        {
            new GearItemFact { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 90, Max = 90, Held = true },
            new GearItemFact { Slot = 12, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 0, Max = 90, Held = false },
        };
        string line = AIReportGear.GearAlertField(BaseReport(secondTake, inv, ring.Snapshot()));
        Check(firstTake.Count == 1 && line == "캐는 도구 CopperMiningPick[슬롯 0, 손] 부서짐 감지 뒤 교체됨(지금 칸 새것(내구도 90/90); 이전 조각은 슬롯 12로 옮김(부서짐(내구도 0/최대 90)))",
            "GSH-E2E1 end-to-end swap + Lost recovery renders exact slot-moved message with 0/최대 90: " + line);

        // 2) Direct chest hold (chest slot 0 -> hotbar slot 0): previous broken pick goes into chest -> StoredToChest
        var ring2 = new GearSlotHistoryRing();
        var watch2 = new GearWatch(ring2);
        watch2.Observe(new List<GearItem> { Pick(0, 50, held: true) });
        watch2.Observe(new List<GearItem> { Pick(0, 0, held: true) });
        Check(watch2.TryTakeEvents(false, new List<GearItem> { Pick(0, 0, held: true) }, out string trig2, out var ev2),
            "GSH-E2E2 broken pick event issued");
        AIGearSlotHistory.RecordInventoryMove(ring2, new InventoryMoveSlotInfo
        {
            UsesSingleSlotQuantity = true,
            FromIsPlayer = false, ToIsPlayer = true, SameEntity = false,
            FromSlot = 0, ToSlot = 0,
            BeforeFromId = "CopperMiningPick", BeforeFromVariation = 0, BeforeFromAmount = 90, BeforeFromHasDurability = true,
            BeforeToId = "CopperMiningPick", BeforeToVariation = 0, BeforeToAmount = 0, BeforeToHasDurability = true,
        }, 1100);
        var inv2 = new List<GearItemFact> { new GearItemFact { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 90, Max = 90, Held = true } };
        string line2 = AIReportGear.GearAlertField(BaseReport(new List<GearAlertEvent> { new GearAlertEvent { Id = 2, Unix = 1100, Trigger = trig2, Items = ev2 } }, inv2, ring2.Snapshot()));
        Check(line2 == "캐는 도구 CopperMiningPick[슬롯 0, 손] 부서짐 감지 뒤 교체됨(지금 칸 새것(내구도 90/90); 이전 조각은 상자에 보관)",
            "GSH-E2E2 direct chest hold into same slot index reports StoredToChest (not bag move): " + line2);

        // 3) Drop / give -> Dropped
        var ring3 = new GearSlotHistoryRing();
        var watch3 = new GearWatch(ring3);
        watch3.Observe(new List<GearItem> { Pick(0, 50, held: true) });
        watch3.Observe(new List<GearItem> { Pick(0, 0, held: true) });
        watch3.TryTakeEvents(false, new List<GearItem> { Pick(0, 0, held: true) }, out string trig3, out var ev3);
        AIGearSlotHistory.RecordInventoryMove(ring3, new InventoryMoveSlotInfo
        {
            IsFloorMove = true, FromIsPlayer = true, ToIsPlayer = false, SameEntity = false,
            FromSlot = 0, ToSlot = -1,
            BeforeFromId = "CopperMiningPick", BeforeFromVariation = 0, BeforeFromAmount = 0, BeforeFromHasDurability = true,
        }, 1200);
        string line3 = AIReportGear.GearAlertField(BaseReport(new List<GearAlertEvent> { new GearAlertEvent { Id = 3, Unix = 1200, Trigger = trig3, Items = ev3 } }, inv2, ring3.Snapshot()));
        Check(line3 == "캐는 도구 CopperMiningPick[슬롯 0, 손] 부서짐 감지 뒤 교체됨(지금 칸 새것(내구도 90/90); 이전 조각은 버림/전달)",
            "GSH-E2E3 drop/give reports Dropped: " + line3);

        // 4) Incoming only: TakenFromChest and TakenFromStation
        var ring4 = new GearSlotHistoryRing();
        ring4.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.TakenFromChest, OtherSlot = -1, Amount = 90, Unix = 1300 });
        var evIn = new List<GearAlertEvent> { new GearAlertEvent { Id = 4, Unix = 1290, Trigger = "gear_broken", Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 0, Episode = 1 } } } };
        string line4 = AIReportGear.GearAlertField(BaseReport(evIn, inv2, ring4.Snapshot()));
        Check(line4 == "캐는 도구 CopperMiningPick[슬롯 0, 손] 부서짐 감지 뒤 교체됨(지금 칸 새것(내구도 90/90); 상자에서 꺼낸 장비로 바뀜)",
            "GSH-E2E4 incoming TakenFromChest reports chest replacement: " + line4);

        var ring5 = new GearSlotHistoryRing();
        ring5.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.TakenFromStation, OtherSlot = -1, Amount = 90, Unix = 1310 });
        string line5 = AIReportGear.GearAlertField(BaseReport(evIn, inv2, ring5.Snapshot()));
        Check(line5 == "캐는 도구 CopperMiningPick[슬롯 0, 손] 부서짐 감지 뒤 교체됨(지금 칸 새것(내구도 90/90); 정비 시설에서 회수한 장비로 바뀜)",
            "GSH-E2E5 incoming TakenFromStation reports station return replacement: " + line5);
    }

    // Repair confirmed during AIMaintenance.ReportGather is captured by the subsequent SnapshotGearSlotHistory
    // so both gear_alert and maintenance_observation reflect the repair in the same report.
    static void ReportGatherRepairSameReport()
    {
        var ring = new GearSlotHistoryRing();
        var watch = new GearWatch(ring);
        var queue = new GearAlertQueue();
        watch.Observe(new List<GearItem> { Pick(0, 50, held: true) });
        watch.Observe(new List<GearItem> { Pick(0, 0, held: true) });
        watch.TryTakeEvents(false, new List<GearItem> { Pick(0, 0, held: true) }, out string trig, out var evItems);
        queue.Add(new GearAlertEvent { Id = 10, Unix = 1500, Trigger = trig, Items = evItems });

        // Simulate report gather sequence: TakeGearAlertEvents -> Read(repaired 90/90) -> ReportGather(ConfirmRepair records Repaired) -> SnapshotGearSlotHistory
        var takenAlerts = queue.Take();
        var invNow = new List<GearItemFact> { new GearItemFact { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 90, Max = 90, Held = true } };
        ring.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.Repaired, OtherSlot = -1, Amount = 0, Unix = 1505 });
        var snapAfterMaint = ring.Snapshot();

        var rf = BaseReport(takenAlerts, invNow, snapAfterMaint);
        rf.Maintenance = new MaintenanceStateSnapshot { Result = new MaintenanceResultFact { Kind = MaintenanceResultKind.Outcome, Text = "수리 완료: 장비 CopperMiningPick[0/90]→CopperMiningPick[90/90], 내구도 변화 확인." } };

        string gearAlert = AIReportGear.GearAlertField(rf);
        string maintObs = AIReportGear.MaintenanceObservationField(rf);
        Check(gearAlert == "캐는 도구 CopperMiningPick[슬롯 0, 손] 부서짐 감지 뒤 수리됨(새것(내구도 90/90))"
              && maintObs.Contains("내구도 변화 확인"),
            "GSH-SYNC repair confirmed during ReportGather appears in both gear_alert and maintenance_observation of the same report: " + gearAlert + " | " + maintObs);
    }

    static void InventoryMoveDirectionCounterexamples()
    {
        // Direct chest equip/hold with identical slot index 0 -> 0 must classify beforeTo as StoredToChest (not MovedInBag)
        AIGearSlotHistory.ClassifyInventoryMove(new InventoryMoveSlotInfo
        {
            UsesSingleSlotQuantity = true,
            FromIsPlayer = false, ToIsPlayer = true, SameEntity = false,
            FromSlot = 0, ToSlot = 0,
            BeforeFromId = "CopperHelm", BeforeFromVariation = 0, BeforeFromAmount = 100, BeforeFromHasDurability = true,
            BeforeToId = "CopperHelm", BeforeToVariation = 0, BeforeToAmount = 10, BeforeToHasDurability = true,
        }, 1600, out var c1, out bool has1, out var c2, out bool has2);
        Check(has1 && c1.Kind == GearSlotChangeKind.StoredToChest && c1.Slot == 0 && c1.Amount == 10 && c1.OtherSlot == -1
              && has2 && c2.Kind == GearSlotChangeKind.TakenFromChest && c2.Slot == 0 && c2.Amount == 100,
            "GSH-DIR1 direct chest equip/hold across same slot number records StoredToChest then TakenFromChest");

        // Use displacing a durability item in hotbar slot 2 -> MovedInBag for beforeTo, consumable beforeFrom ignored
        AIGearSlotHistory.ClassifyInventoryMove(new InventoryMoveSlotInfo
        {
            UsesSingleSlotQuantity = true,
            FromIsPlayer = true, ToIsPlayer = true, SameEntity = true,
            FromSlot = 14, ToSlot = 2,
            BeforeFromId = "Berry", BeforeFromVariation = 0, BeforeFromAmount = 5, BeforeFromHasDurability = false,
            BeforeToId = "CopperMiningPick", BeforeToVariation = 0, BeforeToAmount = 15, BeforeToHasDurability = true,
        }, 1601, out var u1, out bool hasU1, out var u2, out bool hasU2);
        Check(!hasU1 && hasU2 && u2.Kind == GearSlotChangeKind.MovedInBag && u2.Slot == 2 && u2.OtherSlot == 14 && u2.Amount == 15,
            "GSH-DIR2 consumable use displacing hotbar gear records MovedInBag for displaced gear only");

        // General bag-amount store (player -> chest)
        AIGearSlotHistory.ClassifyInventoryMove(new InventoryMoveSlotInfo
        {
            IsBagAmountMove = true,
            FromIsPlayer = true, ToIsPlayer = false, SameEntity = false,
            FromSlot = 4, ToSlot = 1,
            BeforeFromId = "CopperMiningPick", BeforeFromVariation = 0, BeforeFromAmount = 18, BeforeFromHasDurability = true,
        }, 1601, out var st1, out bool hasSt1, out _, out bool hasSt2);
        Check(hasSt1 && !hasSt2 && st1.Kind == GearSlotChangeKind.StoredToChest && st1.Slot == 4 && st1.OtherSlot == -1 && st1.Amount == 18,
            "GSH-DIR5 general bag-amount store classifies player slot as StoredToChest");

        // General bag-amount take (chest -> player)
        AIGearSlotHistory.ClassifyInventoryMove(new InventoryMoveSlotInfo
        {
            IsBagAmountMove = true,
            FromIsPlayer = false, ToIsPlayer = true, SameEntity = false,
            FromSlot = 2, ToSlot = 6,
            BeforeFromId = "CopperSword", BeforeFromVariation = 1, BeforeFromAmount = 90, BeforeFromHasDurability = true,
        }, 1601, out var tk1, out bool hasTk1, out _, out bool hasTk2);
        Check(hasTk1 && !hasTk2 && tk1.Kind == GearSlotChangeKind.TakenFromChest && tk1.Slot == 6 && tk1.OtherSlot == -1 && tk1.Variation == 1 && tk1.Amount == 90,
            "GSH-DIR6 general bag-amount take classifies destination player slot as TakenFromChest");

        // General bag-amount move (player -> player, different slots; same slot produces nothing)
        AIGearSlotHistory.ClassifyInventoryMove(new InventoryMoveSlotInfo
        {
            IsBagAmountMove = true,
            FromIsPlayer = true, ToIsPlayer = true, SameEntity = true,
            FromSlot = 3, ToSlot = 15,
            BeforeFromId = "CopperMiningPick", BeforeFromVariation = 0, BeforeFromAmount = 12, BeforeFromHasDurability = true,
        }, 1601, out var mv1, out bool hasMv1, out _, out bool hasMv2);
        AIGearSlotHistory.ClassifyInventoryMove(new InventoryMoveSlotInfo
        {
            IsBagAmountMove = true,
            FromIsPlayer = true, ToIsPlayer = true, SameEntity = true,
            FromSlot = 3, ToSlot = 3,
            BeforeFromId = "CopperMiningPick", BeforeFromVariation = 0, BeforeFromAmount = 12, BeforeFromHasDurability = true,
        }, 1601, out _, out bool hasMvSame1, out _, out bool hasMvSame2);
        Check(hasMv1 && !hasMv2 && mv1.Kind == GearSlotChangeKind.MovedInBag && mv1.Slot == 3 && mv1.OtherSlot == 15 && mv1.Amount == 12
              && !hasMvSame1 && !hasMvSame2,
            "GSH-DIR7 general bag-amount move classifies source->dest MovedInBag and ignores same-slot move");

        // Whole-slot store swap (player -> chest): player's old piece stored, chest's old piece taken into same player slot
        AIGearSlotHistory.ClassifyInventoryMove(new InventoryMoveSlotInfo
        {
            UsesSingleSlotQuantity = true,
            FromIsPlayer = true, ToIsPlayer = false, SameEntity = false,
            FromSlot = 7, ToSlot = 0,
            BeforeFromId = "CopperMiningPick", BeforeFromVariation = 0, BeforeFromAmount = 5, BeforeFromHasDurability = true,
            BeforeToId = "CopperMiningPick", BeforeToVariation = 0, BeforeToAmount = 90, BeforeToHasDurability = true,
        }, 1601, out var ws1, out bool hasWs1, out var ws2, out bool hasWs2);
        Check(hasWs1 && ws1.Kind == GearSlotChangeKind.StoredToChest && ws1.Slot == 7 && ws1.OtherSlot == -1 && ws1.Amount == 5
              && hasWs2 && ws2.Kind == GearSlotChangeKind.TakenFromChest && ws2.Slot == 7 && ws2.OtherSlot == -1 && ws2.Amount == 90,
            "GSH-DIR8 whole-slot store swap records StoredToChest for beforeFrom and TakenFromChest for beforeTo on player slot");

        // Shared RecordSwap records only durability-bearing endpoints and ignores same-slot swaps
        var swapRing = new GearSlotHistoryRing();
        AIGearSlotHistory.RecordSwap(swapRing, 0, "CopperMiningPick", 0, true, 12, 11, "Torch", 0, false, 4, 1601);
        AIGearSlotHistory.RecordSwap(swapRing, 2, "CopperSword", 0, true, 50, 2, "CopperSword", 0, true, 50, 1601);
        var swapEntries = swapRing.Snapshot().Entries;
        Check(swapEntries.Count == 1 && swapEntries[0].Slot == 0 && swapEntries[0].OtherSlot == 11 && swapEntries[0].Amount == 12 && swapEntries[0].Kind == GearSlotChangeKind.MovedInBag,
            "GSH-DIR9 shared RecordSwap records durability items only and skips same-slot swaps");

        // Salvage put followed by new same-kind item appearing in original slot -> MovedToStation
        var ring = new GearSlotHistoryRing();
        ring.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedToStation, OtherSlot = -1, Amount = 0, Unix = 1602 });
        var ev = new List<GearAlertEvent> { new GearAlertEvent { Id = 1, Unix = 1600, Trigger = "gear_broken", Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 0, Episode = 1 } } } };
        var inv = new List<GearItemFact> { new GearItemFact { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 90, Max = 90, Held = true } };
        string salvLine = AIReportGear.GearAlertField(BaseReport(ev, inv, ring.Snapshot()));
        Check(salvLine == "캐는 도구 CopperMiningPick[슬롯 0, 손] 부서짐 감지 뒤 교체됨(지금 칸 새것(내구도 90/90); 이전 조각은 정비 시설 칸으로 옮김)",
            "GSH-DIR3 salvage put followed by new item in slot reports MovedToStation: " + salvLine);

        // Bulk/preset/unknown modes (none of floor/bagAmount/singleSlot) produce zero records -> observed-only fallback
        AIGearSlotHistory.ClassifyInventoryMove(new InventoryMoveSlotInfo
        {
            IsFloorMove = false, IsBagAmountMove = false, UsesSingleSlotQuantity = false,
            FromIsPlayer = true, ToIsPlayer = true, SameEntity = true,
            FromSlot = 0, ToSlot = 10,
            BeforeFromId = "CopperMiningPick", BeforeFromAmount = 0, BeforeFromHasDurability = true,
            BeforeToId = "CopperMiningPick", BeforeToAmount = 90, BeforeToHasDurability = true,
        }, 1603, out _, out bool b1, out _, out bool b2);
        Check(!b1 && !b2, "GSH-DIR4 bulk/preset/unknown inventory move modes are ignored");
    }

    static void MisattributionAndReadFailureCounterexamples()
    {
        var invFull = new List<GearItemFact> { new GearItemFact { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 90, Max = 90, Held = true } };
        var invUsable = new List<GearItemFact> { new GearItemFact { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 35, Max = 90, Held = true } };

        // 1) Same slot 10/90 -> 90/90 with no confirmed record -> observed-only (no guess / no "까닭 모름")
        var wornEv = new List<GearAlertEvent> { new GearAlertEvent { Id = 1, Unix = 1700, Trigger = "gear_worn", Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = false, AmountAtEvent = 10, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 0, Episode = 1 } } } };
        string obsWorn = AIReportGear.GearAlertField(BaseReport(wornEv, invFull, new GearSlotHistoryRing().Snapshot()));
        Check(obsWorn == "캐는 도구 CopperMiningPick[슬롯 0, 손] 닳음(내구도 10/90, 11%) 감지 뒤 지금은 이 칸 내구도가 새것(내구도 90/90) 상태로 바뀜"
              && !obsWorn.Contains("수리됨") && !obsWorn.Contains("교체됨") && !obsWorn.Contains("회복됨") && !obsWorn.Contains("까닭 모름") && !obsWorn.Contains("기록 없음"),
            "GSH-MIS1 unrecorded 10/90 -> 90/90 renders observed fact only: " + obsWorn);

        string obsUsable = AIReportGear.GearAlertField(BaseReport(wornEv, invUsable, new GearSlotHistoryRing().Snapshot()));
        Check(obsUsable == "캐는 도구 CopperMiningPick[슬롯 0, 손] 닳음(내구도 10/90, 11%) 감지 뒤 지금은 이 칸 내구도가 쓸 만함(내구도 35/90, 38%) 상태로 바뀜",
            "GSH-MIS1b unrecorded 10/90 -> 35/90 renders observed fact only: " + obsUsable);

        // 2) Broken 0/90 -> 90/90 with no record uses 0/최대 90
        var brokenEv = new List<GearAlertEvent> { new GearAlertEvent { Id = 2, Unix = 1700, Trigger = "gear_broken", Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 0, Episode = 1 } } } };
        string obsBroken = AIReportGear.GearAlertField(BaseReport(brokenEv, invFull, new GearSlotHistoryRing().Snapshot()));
        Check(obsBroken == "캐는 도구 CopperMiningPick[슬롯 0, 손] 부서짐(내구도 0/최대 90) 감지 뒤 지금은 이 칸 내구도가 새것(내구도 90/90) 상태로 바뀜",
            "GSH-MIS2 unrecorded broken 0/90 -> 90/90 uses StateFacts 0/최대 90: " + obsBroken);

        // 3) Game auto-swap + code re-swap double swap: MovedInBag has Amount=90 > AmountAtEvent=0 -> must NOT attribute to slot 15
        var ringDouble = new GearSlotHistoryRing();
        ringDouble.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 15, Amount = 90, Unix = 1705 });
        string blockedReswap = AIReportGear.GearAlertField(BaseReport(brokenEv, invFull, ringDouble.Snapshot()));
        Check(blockedReswap == obsBroken && !blockedReswap.Contains("슬롯 15") && !blockedReswap.Contains("교체됨"),
            "GSH-MIS3 healthy re-swap (Amount 90 > 0) does not misattribute broken piece to slot 15: " + blockedReswap);

        // 4) Two recorded swaps (0->12 Amount 0, then 0->15 Amount 90) -> picks earliest compatible 0->12
        var ringTwo = new GearSlotHistoryRing();
        ringTwo.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 12, Amount = 0, Unix = 1705 });
        ringTwo.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 15, Amount = 90, Unix = 1706 });
        string pickFirst = AIReportGear.GearAlertField(BaseReport(brokenEv, invFull, ringTwo.Snapshot()));
        Check(pickFirst == "캐는 도구 CopperMiningPick[슬롯 0, 손] 부서짐 감지 뒤 교체됨(지금 칸 새것(내구도 90/90); 이전 조각은 슬롯 12로 옮겼으나 지금 그 칸에 없음)",
            "GSH-MIS4 double recorded swap selects earliest compatible outgoing (slot 12) and notes absent when slot 12 is empty: " + pickFirst);

        // 5) Armor moved to bag slot 12 (spare armor not included in inv): omits "지금 그 칸에 없음"
        var armorRing = new GearSlotHistoryRing();
        armorRing.Record(new GearSlotChange { Slot = 30, ItemId = "CopperHelm", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 12, Amount = 10, Unix = 1710 });
        var armorEv = new List<GearAlertEvent> { new GearAlertEvent { Id = 3, Unix = 1708, Trigger = "gear_worn", Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 30, ItemId = "CopperHelm", Role = GearRole.Armor, Broken = false, AmountAtEvent = 10, MaxAtEvent = 100, HeldAtEvent = false, DetectedSeq = 0, Episode = 1 } } } };
        var armorInv = new List<GearItemFact> { new GearItemFact { Slot = 30, ItemId = "CopperHelm", Variation = 0, Role = GearRole.Armor, Amount = 100, Max = 100, Held = false } };
        string armorLine = AIReportGear.GearAlertField(BaseReport(armorEv, armorInv, armorRing.Snapshot()));
        Check(armorLine == "방어구 CopperHelm[슬롯 30] 닳음 감지 뒤 교체됨(지금 칸 새것(내구도 100/100); 이전 조각은 슬롯 12로 옮김)",
            "GSH-MIS5 armor moved to bag omits missing-from-slot tail because spare bag armor is not in inv: " + armorLine);

        // 6) Repair followed by later move on same slot -> does not falsely claim repaired
        var ringAfterRepair = new GearSlotHistoryRing();
        ringAfterRepair.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.Repaired, OtherSlot = -1, Amount = 0, Unix = 1720 });
        ringAfterRepair.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 14, Amount = 90, Unix = 1721 });
        string afterRepMoved = AIReportGear.GearAlertField(BaseReport(brokenEv, invFull, ringAfterRepair.Snapshot()));
        Check(afterRepMoved == obsBroken && !afterRepMoved.Contains("수리됨"),
            "GSH-MIS6 non-repair move after repair disqualifies Repaired branch: " + afterRepMoved);

        // 7) Inventory == null read failure defense
        string readFailWorn = AIReportGear.GearAlertField(BaseReport(wornEv, null, null));
        Check(readFailWorn == "캐는 도구 CopperMiningPick[슬롯 0, 손] 닳음(내구도 10/90, 11%) 감지 (현재 가방 상태를 읽지 못함)"
              && !readFailWorn.Contains("(지금 가방에 없음)") && !readFailWorn.Contains("지금 그 칸에 없음") && !readFailWorn.Contains("가방에 쓸 만한"),
            "GSH-MIS7 Inventory == null renders read-failure message without missing-from-bag claim: " + readFailWorn);

        // 8) Outflow followed by return inflow and repair demotes to observed-only instead of claiming replaced
        var ringRoundTrip = new GearSlotHistoryRing();
        ringRoundTrip.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 12, Amount = 0, Unix = 1730 });
        ringRoundTrip.Record(new GearSlotChange { Slot = 12, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 0, Amount = 0, Unix = 1731 });
        ringRoundTrip.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.Repaired, OtherSlot = -1, Amount = 0, Unix = 1732 });
        string roundTripLine = AIReportGear.GearAlertField(BaseReport(brokenEv, invFull, ringRoundTrip.Snapshot()));
        Check(roundTripLine == obsBroken && !roundTripLine.Contains("교체됨") && !roundTripLine.Contains("수리됨"),
            "GSH-MIS8 outflow + return inflow + repair renders observed fact only: " + roundTripLine);

        // Outflow -> repaired at destination slot -> moved back to original slot also demotes to observed-only
        var ringRepBack = new GearSlotHistoryRing();
        ringRepBack.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 12, Amount = 0, Unix = 1735 });
        ringRepBack.Record(new GearSlotChange { Slot = 12, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.Repaired, OtherSlot = -1, Amount = 0, Unix = 1736 });
        ringRepBack.Record(new GearSlotChange { Slot = 12, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 0, Amount = 90, Unix = 1737 });
        string repBackLine = AIReportGear.GearAlertField(BaseReport(brokenEv, invFull, ringRepBack.Snapshot()));
        Check(repBackLine == obsBroken && !repBackLine.Contains("교체됨"),
            "GSH-MIS8b outflow + repair at destination + return inflow renders observed fact only: " + repBackLine);

        // Outflow to station followed by return from station demotes to observed-only
        var ringStationBack = new GearSlotHistoryRing();
        ringStationBack.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedToStation, OtherSlot = -1, Amount = 0, Unix = 1740 });
        ringStationBack.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.TakenFromStation, OtherSlot = -1, Amount = 90, Unix = 1741 });
        string stationBackLine = AIReportGear.GearAlertField(BaseReport(brokenEv, invFull, ringStationBack.Snapshot()));
        Check(stationBackLine == obsBroken && !stationBackLine.Contains("교체됨"),
            "GSH-MIS8c station put followed by station take back renders observed fact only: " + stationBackLine);

        // Outflow to bag slot 12 where slot 12 now holds a healthier item (Amount > AmountAtEvent): omit healthier state
        var ringMovedHealthier = new GearSlotHistoryRing();
        ringMovedHealthier.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 12, Amount = 0, Unix = 1745 });
        var invHealthierDest = new List<GearItemFact>
        {
            new GearItemFact { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 90, Max = 90, Held = true },
            new GearItemFact { Slot = 12, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 90, Max = 90, Held = false },
        };
        string healthierDestLine = AIReportGear.GearAlertField(BaseReport(brokenEv, invHealthierDest, ringMovedHealthier.Snapshot()));
        Check(healthierDestLine == "캐는 도구 CopperMiningPick[슬롯 0, 손] 부서짐 감지 뒤 교체됨(지금 칸 새것(내구도 90/90); 이전 조각은 슬롯 12로 옮김)"
              && !healthierDestLine.Contains("옮김(새것"),
            "GSH-MIS9 destination slot with Amount > AmountAtEvent does not attach healthier item state: " + healthierDestLine);
    }

    static void SequenceEpisodeAndOverflowCounterexamples()
    {
        // 1) TryTakeEvents blocks overwrite by damaged/broken replacement when slot changed after detection,
        //    but allows further wear of the same piece when no slot change occurred.
        var ring = new GearSlotHistoryRing();
        var watch = new GearWatch(ring);
        watch.Observe(new List<GearItem> { Pick(0, 60, max: 100, held: true) });
        watch.Observe(new List<GearItem> { Pick(0, 25, max: 100, held: true) }); // DetectedSeq = 0
        // Combat swap puts a broken same-kind pick (0/100) into slot 0
        ring.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 11, Amount = 25, Unix = 1800 });
        bool tookSwapped = watch.TryTakeEvents(false, new List<GearItem> { Pick(0, 0, max: 100, held: true) }, out string trigSwapped, out var evSwapped);
        Check(tookSwapped && trigSwapped == "gear_worn" && evSwapped.Count == 1 && !evSwapped[0].Broken && evSwapped[0].AmountAtEvent == 25,
            "GSH-SEQ1 HasChangeAfter blocks TryTakeEvents overwrite by broken replacement (keeps AmountAtEvent=25 and gear_worn)");

        // Same piece without any slot change wears further 25 -> 10 (still worn), and 25 -> 0 (upgrades trigger to gear_broken)
        var ringSame = new GearSlotHistoryRing();
        var watchSame = new GearWatch(ringSame);
        watchSame.Observe(new List<GearItem> { Pick(0, 60, max: 100, held: true) });
        watchSame.Observe(new List<GearItem> { Pick(0, 25, max: 100, held: true) });
        bool tookLower = watchSame.TryTakeEvents(false, new List<GearItem> { Pick(0, 10, max: 100, held: true) }, out string trigLower, out var evLower);
        Check(tookLower && trigLower == "gear_worn" && evLower[0].AmountAtEvent == 10 && !evLower[0].Broken,
            "GSH-SEQ2 same piece wearing 25 -> 10 without slot change updates AmountAtEvent=10");

        watchSame.Clear();
        watchSame.Observe(new List<GearItem> { Pick(0, 60, max: 100, held: true) });
        watchSame.Observe(new List<GearItem> { Pick(0, 25, max: 100, held: true) });
        bool tookBroke = watchSame.TryTakeEvents(false, new List<GearItem> { Pick(0, 0, max: 100, held: true) }, out string trigBroke, out var evBroke);
        Check(tookBroke && trigBroke == "gear_broken" && evBroke[0].AmountAtEvent == 0 && evBroke[0].Broken,
            "GSH-SEQ2b same piece breaking 25 -> 0 without slot change recomputes trigger to gear_broken");

        // 2) Same-episode worn -> broken merge vs re-armed separate episode merge (including Lost() recovery)
        var q = new GearAlertQueue();
        var epRing = new GearSlotHistoryRing();
        // Episode 1: worn (DetectedSeq 0), repaired at Seq 1, then re-armed and worn again as Episode 2 (DetectedSeq 1)
        q.Add(new GearAlertEvent { Id = 1, Unix = 1810, Trigger = "gear_worn", Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = false, AmountAtEvent = 20, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 0, Episode = 1 } } });
        // Same episode escalates to broken
        q.Add(new GearAlertEvent { Id = 2, Unix = 1811, Trigger = "gear_broken", Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 0, Episode = 1 } } });
        Check(q.Pending.Count == 1 && q.Pending[0].Trigger == "gear_broken" && q.Pending[0].Items[0].Broken && q.Pending[0].Items[0].Episode == 1,
            "GSH-EP1 same-episode merge escalates worn to broken");

        // Take episode 1 in-flight, record repair (Seq 1), then episode 2 arrives as worn while episode 1 is lost
        q.Take();
        epRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.Repaired, OtherSlot = -1, Amount = 0, Unix = 1812 }); // Seq 1
        q.Add(new GearAlertEvent { Id = 3, Unix = 1815, Trigger = "gear_worn", Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = false, AmountAtEvent = 20, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 1, Episode = 2 } } });
        q.Lost();
        var mergedAfterLost = q.Take();
        Check(mergedAfterLost.Count == 1 && mergedAfterLost[0].Trigger == "gear_worn"
              && !mergedAfterLost[0].Items[0].Broken && mergedAfterLost[0].Items[0].Episode == 2 && mergedAfterLost[0].Items[0].DetectedSeq == 1,
            "GSH-EP2 re-armed new episode replaces old episode across Lost() and resets Broken/Trigger/DetectedSeq");
        var invFull = new List<GearItemFact> { new GearItemFact { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 90, Max = 90, Held = true } };
        string ep2Line = AIReportGear.GearAlertField(BaseReport(mergedAfterLost, invFull, epRing.Snapshot()));
        Check(!ep2Line.Contains("수리됨") && ep2Line.Contains("지금은 이 칸 내구도가"),
            "GSH-EP2 old episode's Repaired(Seq 1) is NOT attributed to new episode (DetectedSeq 1): " + ep2Line);

        // 3) Non-zero DetectedSeq equality boundaries across outgoing, repair, incoming, and HasChangeAfter
        var outBoundRing = new GearSlotHistoryRing();
        outBoundRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.StoredToChest, OtherSlot = -1, Amount = 0, Unix = 1900 }); // Seq 1
        var itOutBound = new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = outBoundRing.CurrentSeq, Episode = 1 };
        var resOutEq = AIGearSlotHistory.ResolveClearedAlert(itOutBound, outBoundRing.Snapshot());
        string outEqLine = AIReportGear.GearAlertField(BaseReport(new List<GearAlertEvent> { new GearAlertEvent { Id = 11, Unix = 1900, Trigger = "gear_broken", Items = new List<GearAlertItemFact> { itOutBound } } }, invFull, outBoundRing.Snapshot()));
        outBoundRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.StoredToChest, OtherSlot = -1, Amount = 0, Unix = 1903 }); // Seq 2
        var resOutGt = AIGearSlotHistory.ResolveClearedAlert(itOutBound, outBoundRing.Snapshot());
        Check(resOutEq.Kind == ClearedAlertKind.ObservedOnly && outEqLine.Contains("지금은 이 칸 내구도가") && !outEqLine.Contains("교체됨")
              && resOutGt.Kind == ClearedAlertKind.ReplacedOut && resOutGt.Change.Seq == 2,
            "GSH-SEC1 outgoing Seq == DetectedSeq yields ObservedOnly while Seq == DetectedSeq + 1 matches");

        var repBoundRing = new GearSlotHistoryRing();
        repBoundRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.Repaired, OtherSlot = -1, Amount = 0, Unix = 1900 }); // Seq 1
        var itRepBound = new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = repBoundRing.CurrentSeq, Episode = 1 };
        var resRepEq = AIGearSlotHistory.ResolveClearedAlert(itRepBound, repBoundRing.Snapshot());
        repBoundRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.Repaired, OtherSlot = -1, Amount = 0, Unix = 1903 }); // Seq 2
        var resRepGt = AIGearSlotHistory.ResolveClearedAlert(itRepBound, repBoundRing.Snapshot());
        Check(resRepEq.Kind == ClearedAlertKind.ObservedOnly && resRepGt.Kind == ClearedAlertKind.Repaired && resRepGt.Change.Seq == 2,
            "GSH-SEC2 repair Seq == DetectedSeq yields ObservedOnly while Seq == DetectedSeq + 1 matches");

        var inBoundRing = new GearSlotHistoryRing();
        inBoundRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.TakenFromChest, OtherSlot = -1, Amount = 90, Unix = 1900 }); // Seq 1
        var itInBound = new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = inBoundRing.CurrentSeq, Episode = 1 };
        var resInEq = AIGearSlotHistory.ResolveClearedAlert(itInBound, inBoundRing.Snapshot());
        inBoundRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.TakenFromChest, OtherSlot = -1, Amount = 90, Unix = 1903 }); // Seq 2
        var resInGt = AIGearSlotHistory.ResolveClearedAlert(itInBound, inBoundRing.Snapshot());
        Check(resInEq.Kind == ClearedAlertKind.ObservedOnly && resInGt.Kind == ClearedAlertKind.ReplacedIn && resInGt.Change.Seq == 2,
            "GSH-SEC3 incoming Seq == DetectedSeq yields ObservedOnly while Seq == DetectedSeq + 1 matches");

        // HasChangeAfter equality boundary: a change at Seq == DetectedSeq does NOT block 25 -> 10 wear refresh
        var eqWearRing = new GearSlotHistoryRing();
        var eqWearWatch = new GearWatch(eqWearRing);
        eqWearWatch.Observe(new List<GearItem> { Pick(0, 60, max: 100, held: true) });
        eqWearRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 11, Amount = 60, Unix = 1910 }); // Seq 1 before detection
        eqWearWatch.Observe(new List<GearItem> { Pick(0, 25, max: 100, held: true) }); // DetectedSeq = 1
        Check(!eqWearRing.HasChangeAfter(0, 1),
            "GSH-SEC4 HasChangeAfter returns false when latest slot change has Seq == DetectedSeq");
        bool tookEqWear = eqWearWatch.TryTakeEvents(false, new List<GearItem> { Pick(0, 10, max: 100, held: true) }, out string trigEqWear, out var evEqWear);
        Check(tookEqWear && trigEqWear == "gear_worn" && evEqWear.Count == 1 && evEqWear[0].DetectedSeq == 1 && evEqWear[0].AmountAtEvent == 10,
            "GSH-SEC4b TryTakeEvents refreshes 25 -> 10 when slot change Seq == DetectedSeq");

        // Same setup with a change at Seq == DetectedSeq + 1 blocks 25 -> 10 refresh
        var gtWearRing = new GearSlotHistoryRing();
        var gtWearWatch = new GearWatch(gtWearRing);
        gtWearWatch.Observe(new List<GearItem> { Pick(0, 60, max: 100, held: true) });
        gtWearRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 11, Amount = 60, Unix = 1910 }); // Seq 1
        gtWearWatch.Observe(new List<GearItem> { Pick(0, 25, max: 100, held: true) }); // DetectedSeq = 1
        gtWearRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 12, Amount = 25, Unix = 1913 }); // Seq 2
        bool tookGtWear = gtWearWatch.TryTakeEvents(false, new List<GearItem> { Pick(0, 10, max: 100, held: true) }, out string trigGtWear, out var evGtWear);
        Check(gtWearRing.HasChangeAfter(0, 1) && tookGtWear && trigGtWear == "gear_worn" && evGtWear[0].DetectedSeq == 1 && evGtWear[0].AmountAtEvent == 25,
            "GSH-SEC4c HasChangeAfter returns true at Seq == DetectedSeq + 1 and blocks TryTakeEvents overwrite");

        // 4) Duplicate suppression key includes OtherSlot (same 5-tuple within 2s suppressed; different OtherSlot preserved)
        var dupRing = new GearSlotHistoryRing();
        dupRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 12, Amount = 0, Unix = 1950 });
        dupRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 12, Amount = 0, Unix = 1952 }); // suppressed
        dupRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 13, Amount = 0, Unix = 1952 }); // kept (OtherSlot differs)
        Check(dupRing.Count == 2 && dupRing.CurrentSeq == 2,
            "GSH-DUP duplicate suppression checks all 5 fields including OtherSlot within 2s window");

        // 5) Ring overflow past Capacity (64): EvictedMaxSeq >= DetectedSeq forces ObservedOnly fallback
        var overRing = new GearSlotHistoryRing();
        overRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.Repaired, OtherSlot = -1, Amount = 0, Unix = 2000 }); // Seq 1
        var itEvict = new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 1, Episode = 1 };
        for (int i = 0; i < GearSlotHistoryRing.Capacity; i++)
            overRing.Record(new GearSlotChange { Slot = 5, ItemId = "WoodSword", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 10 + (i % 5), Amount = 50, Unix = 2010 + i * 3 });
        // Now Seq 1 is evicted (EvictedMaxSeq == 1 >= DetectedSeq == 1); even adding a fresh Repaired cannot overcome possible gap
        overRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.Repaired, OtherSlot = -1, Amount = 0, Unix = 2500 });
        var overSnap = overRing.Snapshot();
        var overRes = AIGearSlotHistory.ResolveClearedAlert(itEvict, overSnap);
        Check(overSnap.EvictedMaxSeq >= itEvict.DetectedSeq && overRes.Kind == ClearedAlertKind.ObservedOnly,
            "GSH-OVER ring overflow (EvictedMaxSeq >= DetectedSeq) falls back to ObservedOnly");
    }

    static void MemberIsolationAndReset()
    {
        // Two members independently observing slot 0 remain completely isolated
        var ringA = new GearSlotHistoryRing();
        var watchA = new GearWatch(ringA);
        var ringB = new GearSlotHistoryRing();
        var watchB = new GearWatch(ringB);

        watchA.Observe(new List<GearItem> { Pick(0, 60, held: true) });
        watchB.Observe(new List<GearItem> { Pick(0, 60, held: true) });
        watchA.Observe(new List<GearItem> { Pick(0, 0, held: true) });
        ringA.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.StoredToChest, OtherSlot = -1, Amount = 0, Unix = 2100 });

        Check(watchA.PendingCount == 1 && watchB.PendingCount == 0 && ringA.Count == 1 && ringB.Count == 0,
            "GSH-ISO two members keep separate GearWatch and GearSlotHistoryRing states for the same slot 0");

        // Reset/rejoin: combat-deferred pending + history cleared -> first world tick silently sets baseline
        Check(!watchA.TryTakeEvents(true, new List<GearItem> { Pick(0, 0, held: true) }, out _, out _) && watchA.Deferred,
            "GSH-RST combat defers alert before disconnect/reset");
        watchA.Clear();
        ringA.Clear();
        watchA.Observe(new List<GearItem> { Pick(0, 0, held: true) }); // first tick in new world with broken pick
        Check(watchA.PendingCount == 0 && !watchA.Deferred && ringA.Count == 0 && ringA.CurrentSeq == 0 && ringA.EvictedMaxSeq == 0,
            "GSH-RST Clear resets GearWatch and GearSlotHistoryRing so new world first tick sets baseline silently");
    }

    static void WiringChecks()
    {
        string planner = Src("AIPlanner.cs");
        string goalFacts = Src("AIPlanner.GoalFacts.cs");
        string gather = Src("AIReportGather.cs");
        string maint = Src("AIMaintenance.cs");
        string maintSalvage = Src("AIMaintenance.Salvage.cs");
        string maintPending = Src("AIMaintenance.Pending.cs");
        string maintFacts = Src("AIMaintenance.Facts.cs");
        string inv = Src("AIInventory.cs");
        string combatArms = Src("AICombatArms.cs");
        string body = Src("AIBody.cs");
        string craft = Src("AICraft.cs");
        string combat = Src("AICombat.cs");
        string farm = Src("AIFarm.Skills.cs");
        string wfields = Src("Core/AIWFields.cs");

        Check(planner.Contains("public readonly GearSlotHistoryRing GearSlotHistory = new GearSlotHistoryRing();")
              && planner.Contains("public readonly GearWatch Gear;")
              && !planner.Contains("public readonly GearWatch Gear = new GearWatch();")
              && planner.Contains("Gear = new GearWatch(GearSlotHistory);")
              && Regex.IsMatch(planner, @"S\.Failures\.Clear\(\);\n\s*S\.Gear\.Clear\(\); S\.GearSlotHistory\.Clear\(\);"),
            "GSH-W1 AIPlanner initializes Gear once with GearSlotHistory in State() and clears both right after S.Failures.Clear() in Reset");

        Check(goalFacts.Contains("internal static void RecordGearSlotHistory(")
              && goalFacts.Contains("internal static GearSlotHistorySnapshot SnapshotGearSlotHistory() => S.GearSlotHistory.Snapshot();")
              && wfields.Contains("\"AIPlanner.State.GearSlotHistory\\tS\\t목표·계획\""),
            "GSH-W2 thin wrappers live in AIPlanner.GoalFacts.cs and GearSlotHistory is registered in AIWFields.cs");

        Check(maint.Contains("int slot = request.Pin == null ? request.SourceSlot : request.Pin.Out ? -1 : request.Pin.Slot;") && maint.Contains("if (confirmed == 1) NoteGearMove(slot, request.BeforeItem, GearSlotChangeKind.Repaired);")
              && maintSalvage.Contains("NoteGearMove(p.TakeMove.to, taken, GearSlotChangeKind.TakenFromStation);")
              && maintPending.Contains("NoteGearMove(Request.SourceSlot, Request.BeforeItem, GearSlotChangeKind.MovedToStation);")
              && maintPending.Contains("NoteGearMove(move.to, received, GearSlotChangeKind.TakenFromStation);")
              && maintFacts.Contains("SlotHistory = f.GearSlotHistory,")
              && maintFacts.Contains("move.ToSlotInfo(")
              && maintFacts.Contains("AIGearSlotHistory.RecordInventoryMove(")
              && maintFacts.Contains("AIGearSlotHistory.RecordSwap(")
              && maintFacts.Contains("AIGearSlotHistory.RecordGearMove("),
            "GSH-W3 maintenance confirmation hooks and shared Core recording adapters are wired");

        Check(inv.Contains("AIMaintenance.NoteInventoryMove(world, player, move);")
              && combatArms.Contains("AIMaintenance.NoteSwap(hot, a, from, b);")
              && Regex.Matches(body, @"AIMaintenance\.NoteSwap\(hot, a, bag, b\);").Count == 3
              && craft.Contains("AIMaintenance.NoteSwap(hot, a, bag, b);")
              && combat.Contains("AIMaintenance.NoteSwap(hot, a, at, b);")
              && farm.Contains("AIMaintenance.NoteSwap(hot, held, _boundSlot, buffer[hot]);"),
            "GSH-W4 all confirmed inventory move and direct hotbar swap sites are wired");
    }
}
