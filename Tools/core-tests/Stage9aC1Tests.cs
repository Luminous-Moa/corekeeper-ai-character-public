using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;

internal static class Stage9aC1Tests
{
    private const long BaseUnix = 1794320000L;
    private static readonly Func<string, string> Esc = TestReportInputs.Esc;

    private static void Check(bool cond, string label) => Program.Check(cond, label);

    public static void Run()
    {
        TestRenderWritePurity();
        TestGearAlertC21AndS12();
        TestGearAlertSlotDepartureN9();
        TestHostOrderChatSeq();
        TestStepHandlingEnum();
        TestDecisionFactsSteps();
        TestStationPlaceReducedAnswerReport();
    }

    private static void TestRenderWritePurity()
    {
        // BrokenWords preserves explicit empty-string repairOverride instead of falling back to p.Repair.
        var piece = new GearPiece
        {
            Item = "CopperMiningPick",
            Kind = "MiningPick",
            Value = 40,
            ValueWord = "캐기",
            Amount = 0,
            Max = 90,
            Repair = "수리: 폐품 조각 1(가방 2·상자 몫 0)",
            At = GearAt.Bag,
            Owner = "claude",
            Slot = 0,
        };
        string defaultBroken = AIUnusedGear.BrokenWords(piece);
        string emptyOverrideBroken = AIUnusedGear.BrokenWords(piece, hasRepairOverride: true, repairOverride: "");
        string customOverrideBroken = AIUnusedGear.BrokenWords(piece, hasRepairOverride: true, repairOverride: "수리: 폐품 조각 2(가방 0·상자 몫 5)");
        Check(defaultBroken == "부서짐(수리: 폐품 조각 1(가방 2·상자 몫 0))"
              && emptyOverrideBroken == "부서짐"
              && customOverrideBroken == "부서짐(수리: 폐품 조각 2(가방 0·상자 몫 5))"
              && piece.Repair == "수리: 폐품 조각 1(가방 2·상자 몫 0)",
            "S9A-C1 P-014 BrokenWords empty repairOverride overrides p.Repair without mutating piece");

        string pieceTextEmpty = AIUnusedGear.PieceText(piece, 1, "claude", false, -1, hasRepairOverride: true, repairOverride: "");
        Check(pieceTextEmpty == "u1 CopperMiningPick 캐기 +40 부서짐 [내 가방 칸 0]"
              && piece.Repair == "수리: 폐품 조각 1(가방 2·상자 몫 0)",
            "S9A-C1 P-014 PieceText forwards empty repairOverride cleanly");

        // UnusedGearLines renders with RepairStationSnapshot without mutating GearPiece.Repair.
        var gf = new GearFacts { Me = "claude", Members = new List<string> { "claude" }, Pieces = new List<GearPiece> { piece } };
        var draft = AIReportGear.SelectUnusedGear(gf, p => p.Slot == 0);
        var gearFacts = new ReportGearFacts
        {
            RepairStation = new RepairStationSnapshot { ScrapBag = 0, ScrapShared = 0 },
            UnusedGear = new UnusedGearSnapshot
            {
                Facts = gf,
                KindOrder = draft.KindOrder,
                KeptByKind = draft.KeptByKind,
                CutByKind = draft.CutByKind,
                AskedKeys = draft.AskedKeys,
                BrokenRepairCosts = new Dictionary<string, int> { [piece.Key] = 0 },
            },
        };
        var lines = AIReportGear.UnusedGearLines(gearFacts);
        Check(lines.Count == 1 && piece.Repair == "수리: 폐품 조각 1(가방 2·상자 몫 0)",
            "S9A-C1 P-014 UnusedGearLines leaves GearPiece.Repair untouched");

        // PlacesFacts.WithChestLines copies all fields without mutating the source snapshot and handles null source.
        var origChests = new List<PlaceLine> { new PlaceLine { Text = "orig" } };
        var newChests = new List<PlaceLine> { new PlaceLine { Text = "next" } };
        var srcPlaces = new PlacesFacts
        {
            MeX = 1.5f, MeZ = -2.5f, BaseText = "main(0,0)", BaseX = 3, BaseY = 4,
            EdgePlanActive = true, StandMain = false, StandX = 5, StandY = 6,
            FarmCount = 9, FarmMinDist = 7.5f, ChestLines = origChests,
        };
        var copiedPlaces = PlacesFacts.WithChestLines(srcPlaces, newChests);
        var fromNullPlaces = PlacesFacts.WithChestLines(null, newChests);
        Check(copiedPlaces != srcPlaces
              && ReferenceEquals(srcPlaces.ChestLines, origChests)
              && ReferenceEquals(copiedPlaces.ChestLines, newChests)
              && copiedPlaces.BaseText == "main(0,0)" && copiedPlaces.BaseX == 3 && copiedPlaces.BaseY == 4
              && copiedPlaces.EdgePlanActive && !copiedPlaces.StandMain && copiedPlaces.StandX == 5 && copiedPlaces.StandY == 6
              && copiedPlaces.FarmCount == 9 && copiedPlaces.FarmMinDist == 7.5f
              && fromNullPlaces.StandMain && fromNullPlaces.BaseText == "" && ReferenceEquals(fromNullPlaces.ChestLines, newChests),
            "S9A-C1 P-014 PlacesFacts.WithChestLines preserves input immutability and null defaults");
    }

    private static void TestGearAlertC21AndS12()
    {
        // AlertText builds missingFromBag directly before "; " and preserves repair text and 3-arg parity.
        var ctx = new RepairCtx { ScrapBag = 2, ScrapShared = 0 };
        var brokenPick = new GearItem(0, "CopperMiningPick", 0, GearRole.Pick, 0, 90, true)
        {
            Repair = AIRepairFacts.Words(1, ctx),
        };
        var sparePick = new GearItem(5, "IronMiningPick", 0, GearRole.Pick, 80, 100, false);
        string brokenMissingNoSpare = AIGearWear.AlertText(brokenPick, true, new List<GearItem>(), missingFromBag: true);
        string brokenMissingWithSpare = AIGearWear.AlertText(brokenPick, true, new List<GearItem> { sparePick }, missingFromBag: true);
        string brokenPresent3Arg = AIGearWear.AlertText(brokenPick, true, new List<GearItem>());
        string brokenPresent4Arg = AIGearWear.AlertText(brokenPick, true, new List<GearItem>(), missingFromBag: false);
        var wornPick = new GearItem(0, "CopperMiningPick", 0, GearRole.Pick, 24, 90, true);
        string wornMissing = AIGearWear.AlertText(wornPick, false, new List<GearItem>(), missingFromBag: true);

        Check(brokenMissingNoSpare == "캐는 도구 CopperMiningPick[슬롯 0, 손] 0% 부서짐 — 효과 없음(내구도 0/최대 90) — 수리: 폐품 조각 1(가방 2·상자 몫 0) (지금 가방에 없음); 가방에 쓸 만한 같은 종류 없음"
              && brokenMissingWithSpare == "캐는 도구 CopperMiningPick[슬롯 0, 손] 0% 부서짐 — 효과 없음(내구도 0/최대 90) — 수리: 폐품 조각 1(가방 2·상자 몫 0) (지금 가방에 없음); 가방에 쓸 수 있는 같은 종류 1개 더(IronMiningPick[슬롯 5] 80%)"
              && wornMissing == "캐는 도구 CopperMiningPick[슬롯 0, 손] 26% 닳음 — 곧 부서짐(내구도 24/90) (지금 가방에 없음); 가방에 쓸 만한 같은 종류 없음"
              && brokenPresent3Arg == brokenPresent4Arg,
            "S9A-C1 C21 AlertText places (지금 가방에 없음) after repair facts and before spare separator");

        // GearWatch.Observe records DetectedUnix, preserves initial DetectedUnix within one episode, resets on new episode, keeps 1-arg compatibility.
        var ring = new GearSlotHistoryRing();
        var watch = new GearWatch(ring);
        watch.Observe(new List<GearItem> { new GearItem(0, "CopperMiningPick", 0, GearRole.Pick, 60, 90, true) }, 1000);
        watch.Observe(new List<GearItem> { new GearItem(0, "CopperMiningPick", 0, GearRole.Pick, 20, 90, true) }, 1010);
        // Same episode escalates to broken while still pending -> keeps initial DetectedUnix (1010).
        watch.Observe(new List<GearItem> { new GearItem(0, "CopperMiningPick", 0, GearRole.Pick, 0, 90, true) }, 1025);
        bool tookEp1 = watch.TryTakeEvents(false, new List<GearItem> { new GearItem(0, "CopperMiningPick", 0, GearRole.Pick, 0, 90, true) }, out string trig1, out var items1);
        // Repair back to full re-arms -> new episode detected at 1200.
        watch.Observe(new List<GearItem> { new GearItem(0, "CopperMiningPick", 0, GearRole.Pick, 90, 90, true) }, 1100);
        watch.Observe(new List<GearItem> { new GearItem(0, "CopperMiningPick", 0, GearRole.Pick, 18, 90, true) }, 1200);
        bool tookEp2 = watch.TryTakeEvents(false, new List<GearItem> { new GearItem(0, "CopperMiningPick", 0, GearRole.Pick, 18, 90, true) }, out string trig2, out var items2);
        // 1-arg Observe compatibility sets DetectedUnix = 0.
        var watchLegacy = new GearWatch();
        watchLegacy.Observe(new List<GearItem> { new GearItem(0, "CopperMiningPick", 0, GearRole.Pick, 60, 90, true) });
        watchLegacy.Observe(new List<GearItem> { new GearItem(0, "CopperMiningPick", 0, GearRole.Pick, 20, 90, true) });
        bool tookLegacy = watchLegacy.TryTakeEvents(false, new List<GearItem> { new GearItem(0, "CopperMiningPick", 0, GearRole.Pick, 20, 90, true) }, out _, out var itemsLegacy);

        Check(tookEp1 && trig1 == "gear_broken" && items1.Count == 1 && items1[0].DetectedUnix == 1010 && items1[0].Episode == 1
              && tookEp2 && trig2 == "gear_worn" && items2.Count == 1 && items2[0].DetectedUnix == 1200 && items2[0].Episode == 2
              && tookLegacy && itemsLegacy.Count == 1 && itemsLegacy[0].DetectedUnix == 0,
            "S9A-C1 GearWatch.Observe tracks DetectedUnix across same-episode escalation, new episode, and 1-arg compatibility");

        // GearAlertQueue.MergeInto 5 cases:
        // Case 1: initial add
        var q = new GearAlertQueue();
        q.Add(new GearAlertEvent
        {
            Id = 10, Unix = 1005, GoalRev = 3, Trigger = "gear_worn",
            Items = new List<GearAlertItemFact>
            {
                new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = false, AmountAtEvent = 20, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 1, Episode = 1, DetectedUnix = 1000 },
            },
        });
        var e1 = q.Pending[0];
        var i1 = e1.Items[0];
        bool case1 = q.Pending.Count == 1 && e1.Id == 10 && e1.FirstId == 10 && e1.LastId == 10 && e1.GoalRev == 3
            && i1.FirstUnix == 1000 && i1.LastUnix == 1000 && i1.DetectedUnix == 1000;

        // Case 2: same-episode update (worn -> broken)
        q.Add(new GearAlertEvent
        {
            Id = 12, Unix = 1020, GoalRev = 4, Trigger = "gear_broken",
            Items = new List<GearAlertItemFact>
            {
                new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 2, Episode = 1, DetectedUnix = 1015 },
            },
        });
        var e2 = q.Pending[0];
        var i2 = e2.Items[0];
        bool case2 = q.Pending.Count == 1 && e2.FirstId == 10 && e2.LastId == 12 && e2.Id == 12 && e2.Unix == 1020 && e2.GoalRev == 4
            && e2.Trigger == "gear_broken" && i2.FirstUnix == 1000 && i2.LastUnix == 1020 && i2.DetectedUnix == 1000;

        // Case 2b: incoming GoalRev == 0 keeps existing GoalRev
        q.Add(new GearAlertEvent
        {
            Id = 13, Unix = 1025, GoalRev = 0, Trigger = "gear_broken",
            Items = new List<GearAlertItemFact>
            {
                new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 2, Episode = 1, DetectedUnix = 1025 },
            },
        });
        case2 &= q.Pending[0].GoalRev == 4 && q.Pending[0].FirstId == 10 && q.Pending[0].LastId == 13 && q.Pending[0].Items[0].FirstUnix == 1000 && q.Pending[0].Items[0].LastUnix == 1025;

        // Case 3: new episode replaces old episode without inheriting old FirstUnix / DetectedUnix
        q.Add(new GearAlertEvent
        {
            Id = 15, Unix = 2005, GoalRev = 6, Trigger = "gear_worn",
            Items = new List<GearAlertItemFact>
            {
                new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = false, AmountAtEvent = 22, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 5, Episode = 2, DetectedUnix = 2000 },
            },
        });
        var e3 = q.Pending[0];
        var i3 = e3.Items[0];
        bool case3 = q.Pending.Count == 1 && e3.Trigger == "gear_worn" && !i3.Broken && i3.Episode == 2
            && i3.FirstUnix == 2000 && i3.LastUnix == 2000 && i3.DetectedUnix == 2000
            && e3.FirstId == 10 && e3.LastId == 15 && e3.Id == 15 && e3.GoalRev == 6;

        // Case 4: mixed items (1 existing + 1 new) preserve incoming metadata on newly added event
        q.Add(new GearAlertEvent
        {
            Id = 18, Unix = 2030, GoalRev = 7, Trigger = "gear_broken",
            Items = new List<GearAlertItemFact>
            {
                new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 6, Episode = 2, DetectedUnix = 2025 },
                new GearAlertItemFact { Slot = 2, ItemId = "WoodSword", Role = GearRole.Melee, Broken = false, AmountAtEvent = 10, MaxAtEvent = 80, HeldAtEvent = false, DetectedSeq = 6, Episode = 1, DetectedUnix = 2028 },
            },
        });
        bool case4 = q.Pending.Count == 2
            && q.Pending[0].LastId == 18 && q.Pending[0].Items[0].Broken && q.Pending[0].Items[0].FirstUnix == 2000 && q.Pending[0].Items[0].LastUnix == 2030
            && q.Pending[1].Id == 18 && q.Pending[1].FirstId == 18 && q.Pending[1].LastId == 18 && q.Pending[1].Unix == 2030 && q.Pending[1].GoalRev == 7
            && q.Pending[1].Trigger == "gear_broken" && q.Pending[1].Items.Count == 1 && q.Pending[1].Items[0].ItemId == "WoodSword"
            && q.Pending[1].Items[0].FirstUnix == 2028 && q.Pending[1].Items[0].LastUnix == 2028;

        // Case 5: Take -> Lost -> re-merge is idempotent
        var beforeLost0 = q.Pending[0].Clone();
        var beforeLost1 = q.Pending[1].Clone();
        q.Take();
        q.Lost();
        var afterLost0 = q.Pending[0];
        var afterLost1 = q.Pending[1];
        bool case5 = q.Pending.Count == 2
            && afterLost0.FirstId == beforeLost0.FirstId && afterLost0.LastId == beforeLost0.LastId && afterLost0.Id == beforeLost0.Id
            && afterLost0.GoalRev == beforeLost0.GoalRev && afterLost0.Unix == beforeLost0.Unix
            && afterLost0.Items[0].FirstUnix == beforeLost0.Items[0].FirstUnix && afterLost0.Items[0].LastUnix == beforeLost0.Items[0].LastUnix
            && afterLost0.Items[0].DetectedUnix == beforeLost0.Items[0].DetectedUnix
            && afterLost1.FirstId == beforeLost1.FirstId && afterLost1.LastId == beforeLost1.LastId && afterLost1.GoalRev == beforeLost1.GoalRev
            && afterLost1.Items[0].FirstUnix == beforeLost1.Items[0].FirstUnix && afterLost1.Items[0].LastUnix == beforeLost1.Items[0].LastUnix;

        Check(case1 && case2 && case3 && case4 && case5,
            "S9A-C1 GearAlertQueue.MergeInto satisfies all 5 merge/episode/mixed/Lost-idempotency cases");

        // Mixed alert trigger preservation across a later episode reset:
        // 1) A worn -> 2) A broken + new B worn (trigger gear_broken) -> 3) A repaired and worn again (new episode).
        var mixQ = new GearAlertQueue();
        mixQ.Add(new GearAlertEvent
        {
            Id = 1, Unix = BaseUnix, Trigger = "gear_worn",
            Items = new List<GearAlertItemFact>
            {
                new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = false, AmountAtEvent = 20, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 1, Episode = 1, DetectedUnix = BaseUnix },
            },
        });
        mixQ.Add(new GearAlertEvent
        {
            Id = 2, Unix = BaseUnix + 5, Trigger = "gear_broken",
            Items = new List<GearAlertItemFact>
            {
                new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 2, Episode = 1, DetectedUnix = BaseUnix + 5 },
                new GearAlertItemFact { Slot = 2, ItemId = "WoodSword", Role = GearRole.Melee, Broken = false, AmountAtEvent = 10, MaxAtEvent = 80, HeldAtEvent = false, DetectedSeq = 2, Episode = 1, DetectedUnix = BaseUnix + 5 },
            },
        });
        mixQ.Add(new GearAlertEvent
        {
            Id = 3, Unix = BaseUnix + 20, Trigger = "gear_worn",
            Items = new List<GearAlertItemFact>
            {
                new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = false, AmountAtEvent = 18, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 5, Episode = 2, DetectedUnix = BaseUnix + 20 },
            },
        });
        string mixBridge = AIReportGear.BridgeJson(new ReportGearFacts { AlertEvents = mixQ.Pending }, Esc);
        const string expectedMixBridge = "{\"v\":2,\"hand\":{\"item\":\"\",\"slot\":-1,\"wear\":\"none\",\"broken\":false,\"worn\":false},\"worn\":[],\"empty_slots\":null,\"usable_picks\":0,\"broken_bag_slots\":[],\"has_damaged_gear\":false,\"alert\":{\"has\":true,\"trigger\":\"gear_broken\",\"items\":[\"CopperMiningPick\",\"WoodSword\"]},\"repair_station\":{\"known\":false,\"x\":0,\"y\":0,\"in_bag\":false,\"in_base\":false},\"maintain_options\":{\"shown\":false,\"count\":0},\"maintenance\":{\"has_pending\":false,\"pending_kind\":\"\",\"has_salvage\":false,\"has_repair\":false},\"shortages\":null,\"first_repair\":{\"shown\":false,\"field\":\"\"}}";
        Check(mixBridge == expectedMixBridge,
            "S9A-C1 mixed gear alert preserves incoming gear_broken trigger in BridgeJson after later episode reset: " + mixBridge);
    }

    private static ReportGearFacts MakeAlertReport(List<GearAlertEvent> events, List<GearItemFact> inv, GearSlotHistorySnapshot history) => new ReportGearFacts
    {
        AlertEvents = events,
        Inventory = new GearInventorySnapshot { Items = inv },
        RepairStation = new RepairStationSnapshot { ScrapBag = 2, ScrapShared = 0 },
        SlotHistory = history,
    };

    private static void TestGearAlertSlotDepartureN9()
    {
        var evSlot0Worn = new GearAlertEvent
        {
            Id = 1, Unix = BaseUnix, Trigger = "gear_worn",
            Items = new List<GearAlertItemFact>
            {
                new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Broken = false, AmountAtEvent = 10, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 1, Episode = 1 },
            },
        };
        var invDupSlot4 = new List<GearItemFact>
        {
            new GearItemFact { Slot = 4, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 15, Max = 90, Held = false },
        };

        const string expectedMissingV5 = "캐는 도구 CopperMiningPick[슬롯 0, 손] 11% 닳음 — 곧 부서짐(내구도 10/90) (지금 가방에 없음); 가방에 쓸 수 있는 같은 종류 1개 더(CopperMiningPick[슬롯 4] 16%)";
        const string expectedFallbackSlot4 = "캐는 도구 CopperMiningPick[슬롯 4] 16% 닳음 — 곧 부서짐(내구도 15/90); 가방에 쓸 만한 같은 종류 없음";

        // 1) Confirmed StoredToChest / Dropped / MovedToStation blocks fallback to another slot's worn duplicate.
        foreach (var kind in new[] { GearSlotChangeKind.StoredToChest, GearSlotChangeKind.Dropped, GearSlotChangeKind.MovedToStation })
        {
            var ring = new GearSlotHistoryRing();
            ring.Record(new GearSlotChange { Slot = 9, ItemId = "WoodSword", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 10, Amount = 50, Unix = BaseUnix - 5 }); // Seq 1
            ring.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = kind, OtherSlot = -1, Amount = 10, Unix = BaseUnix + 1 }); // Seq 2 > DetectedSeq 1
            string rendered = AIReportGear.GearAlertField(MakeAlertReport(new List<GearAlertEvent> { evSlot0Worn.Clone() }, invDupSlot4, ring.Snapshot()));
            Check(rendered == expectedMissingV5,
                $"S9A-C1 V5 confirmed {kind} blocks fallback to slot 4 duplicate: {rendered}");
        }

        // 2) Chained MovedInBag(0 -> 7) followed by StoredToChest(7) also blocks fallback to slot 4 duplicate.
        var chainRing = new GearSlotHistoryRing();
        chainRing.Record(new GearSlotChange { Slot = 9, ItemId = "WoodSword", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 10, Amount = 50, Unix = BaseUnix - 5 }); // Seq 1
        chainRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 7, Amount = 10, Unix = BaseUnix + 1 }); // Seq 2
        chainRing.Record(new GearSlotChange { Slot = 7, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.StoredToChest, OtherSlot = -1, Amount = 10, Unix = BaseUnix + 2 }); // Seq 3
        string chainRendered = AIReportGear.GearAlertField(MakeAlertReport(new List<GearAlertEvent> { evSlot0Worn.Clone() }, invDupSlot4, chainRing.Snapshot()));
        Check(chainRendered == expectedMissingV5,
            "S9A-C1 V5 MovedInBag followed by StoredToChest blocks fallback: " + chainRendered);

        // 3) In-bag move without bag departure keeps baseline inventory-order fallback (slot 3 over slot 7).
        var moveRing = new GearSlotHistoryRing();
        moveRing.Record(new GearSlotChange { Slot = 9, ItemId = "WoodSword", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 10, Amount = 50, Unix = BaseUnix - 5 }); // Seq 1
        moveRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 7, Amount = 10, Unix = BaseUnix + 1 }); // Seq 2
        var invSlot3And7 = new List<GearItemFact>
        {
            new GearItemFact { Slot = 3, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 20, Max = 90, Held = false },
            new GearItemFact { Slot = 7, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 9, Max = 90, Held = false },
        };
        string movedRendered = AIReportGear.GearAlertField(MakeAlertReport(new List<GearAlertEvent> { evSlot0Worn.Clone() }, invSlot3And7, moveRing.Snapshot()));
        Check(movedRendered == "캐는 도구 CopperMiningPick[슬롯 3] 22% 닳음 — 곧 부서짐(내구도 20/90); 가방에 쓸 수 있는 같은 종류 1개 더(CopperMiningPick[슬롯 7] 10%)",
            "S9A-C1 MovedInBag without bag departure keeps baseline slot 3 fallback: " + movedRendered);

        // 3b) Repair/replacement identity break: 10/90 detected -> repaired & stored 90/90 -> another 8/90 taken & dropped.
        var replacedThenDropped = new GearSlotHistorySnapshot
        {
            Entries = new List<GearSlotChange>
            {
                new GearSlotChange { Seq = 2, Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.Repaired, OtherSlot = -1, Amount = 10, Unix = BaseUnix + 1 },
                new GearSlotChange { Seq = 3, Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.StoredToChest, OtherSlot = -1, Amount = 90, Unix = BaseUnix + 2 },
                new GearSlotChange { Seq = 4, Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.TakenFromChest, OtherSlot = -1, Amount = 8, Unix = BaseUnix + 3 },
                new GearSlotChange { Seq = 5, Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.Dropped, OtherSlot = -1, Amount = 8, Unix = BaseUnix + 4 },
            },
        };
        var storedHealthyThenDropped = new GearSlotHistorySnapshot
        {
            Entries = new List<GearSlotChange>
            {
                new GearSlotChange { Seq = 2, Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.StoredToChest, OtherSlot = -1, Amount = 90, Unix = BaseUnix + 2 },
                new GearSlotChange { Seq = 3, Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.TakenFromChest, OtherSlot = -1, Amount = 8, Unix = BaseUnix + 3 },
                new GearSlotChange { Seq = 4, Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.Dropped, OtherSlot = -1, Amount = 8, Unix = BaseUnix + 4 },
            },
        };
        var inflowThenDropped = new GearSlotHistorySnapshot
        {
            Entries = new List<GearSlotChange>
            {
                new GearSlotChange { Seq = 2, Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.TakenFromChest, OtherSlot = -1, Amount = 8, Unix = BaseUnix + 3 },
                new GearSlotChange { Seq = 3, Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.Dropped, OtherSlot = -1, Amount = 8, Unix = BaseUnix + 4 },
            },
        };
        Check(AIGearSlotHistory.ResolveSlotDeparture(evSlot0Worn.Items[0], replacedThenDropped).Kind == SlotDepartureKind.Unknown
              && AIReportGear.GearAlertField(MakeAlertReport(new List<GearAlertEvent> { evSlot0Worn.Clone() }, invDupSlot4, replacedThenDropped)) == expectedFallbackSlot4
              && AIGearSlotHistory.ResolveSlotDeparture(evSlot0Worn.Items[0], storedHealthyThenDropped).Kind == SlotDepartureKind.Unknown
              && AIReportGear.GearAlertField(MakeAlertReport(new List<GearAlertEvent> { evSlot0Worn.Clone() }, invDupSlot4, storedHealthyThenDropped)) == expectedFallbackSlot4
              && AIGearSlotHistory.ResolveSlotDeparture(evSlot0Worn.Items[0], inflowThenDropped).Kind == SlotDepartureKind.Unknown
              && AIReportGear.GearAlertField(MakeAlertReport(new List<GearAlertEvent> { evSlot0Worn.Clone() }, invDupSlot4, inflowThenDropped)) == expectedFallbackSlot4,
            "S9A-C1 repair/replacement before another copy leaves slot does not attribute departure to original alert");

        // 4) Baseline preservation without confirmed departure: two competing alerts (slots 0 & 4) with no history both match slot 4.
        var evSlot4Worn = new GearAlertEvent
        {
            Id = 2, Unix = BaseUnix + 1, Trigger = "gear_worn",
            Items = new List<GearAlertItemFact>
            {
                new GearAlertItemFact { Slot = 4, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Broken = false, AmountAtEvent = 15, MaxAtEvent = 90, HeldAtEvent = false, DetectedSeq = 1, Episode = 1 },
            },
        };
        string competeNoHist = AIReportGear.GearAlertField(MakeAlertReport(
            new List<GearAlertEvent> { evSlot0Worn.Clone(), evSlot4Worn.Clone() },
            invDupSlot4,
            null));
        Check(competeNoHist == expectedFallbackSlot4 + " / " + expectedFallbackSlot4,
            "S9A-C1 N9 two competing alerts without departure history keep baseline duplicate fallback: " + competeNoHist);

        // 5) Evicted history (EvictedMaxSeq >= DetectedSeq) keeps baseline fallback.
        var evictedSnap = new GearSlotHistorySnapshot
        {
            EvictedMaxSeq = 1,
            Entries = new List<GearSlotChange>
            {
                new GearSlotChange { Seq = 2, Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.StoredToChest, OtherSlot = -1, Amount = 10, Unix = BaseUnix + 1 },
            },
        };
        string evictedRendered = AIReportGear.GearAlertField(MakeAlertReport(new List<GearAlertEvent> { evSlot0Worn.Clone() }, invDupSlot4, evictedSnap));
        Check(evictedRendered == expectedFallbackSlot4,
            "S9A-C1 N9 evicted history keeps baseline fallback: " + evictedRendered);

        // 6) Boundary Seq == DetectedSeq does not block fallback.
        var eqSeqSnap = new GearSlotHistorySnapshot
        {
            EvictedMaxSeq = 0,
            Entries = new List<GearSlotChange>
            {
                new GearSlotChange { Seq = 1, Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.StoredToChest, OtherSlot = -1, Amount = 10, Unix = BaseUnix },
            },
        };
        string eqSeqRendered = AIReportGear.GearAlertField(MakeAlertReport(new List<GearAlertEvent> { evSlot0Worn.Clone() }, invDupSlot4, eqSeqSnap));
        Check(eqSeqRendered == expectedFallbackSlot4,
            "S9A-C1 N9 Seq == DetectedSeq keeps baseline fallback: " + eqSeqRendered);

        // 7) Incompatible amount (healthy piece stored) or different variation does not block fallback.
        var healthyOutSnap = new GearSlotHistorySnapshot
        {
            Entries = new List<GearSlotChange>
            {
                new GearSlotChange { Seq = 2, Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.StoredToChest, OtherSlot = -1, Amount = 90, Unix = BaseUnix + 1 },
            },
        };
        var diffVarSnap = new GearSlotHistorySnapshot
        {
            Entries = new List<GearSlotChange>
            {
                new GearSlotChange { Seq = 2, Slot = 0, ItemId = "CopperMiningPick", Variation = 1, Kind = GearSlotChangeKind.StoredToChest, OtherSlot = -1, Amount = 10, Unix = BaseUnix + 1 },
            },
        };
        var laterInflowSnap = new GearSlotHistorySnapshot
        {
            Entries = new List<GearSlotChange>
            {
                new GearSlotChange { Seq = 2, Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.StoredToChest, OtherSlot = -1, Amount = 10, Unix = BaseUnix + 1 },
                new GearSlotChange { Seq = 3, Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.TakenFromChest, OtherSlot = -1, Amount = 10, Unix = BaseUnix + 5 },
            },
        };
        Check(AIReportGear.GearAlertField(MakeAlertReport(new List<GearAlertEvent> { evSlot0Worn.Clone() }, invDupSlot4, healthyOutSnap)) == expectedFallbackSlot4
              && AIReportGear.GearAlertField(MakeAlertReport(new List<GearAlertEvent> { evSlot0Worn.Clone() }, invDupSlot4, diffVarSnap)) == expectedFallbackSlot4
              && AIReportGear.GearAlertField(MakeAlertReport(new List<GearAlertEvent> { evSlot0Worn.Clone() }, invDupSlot4, laterInflowSnap)) == expectedFallbackSlot4,
            "S9A-C1 N9 incompatible amount, mismatched variation, or later non-paired inflow keeps baseline fallback");
    }

    private static void TestHostOrderChatSeq()
    {
        var chatOrder = new HostOrder { Id = 1, Text = "@클로드 나무 캐 와", State = "받음", Line = "chat#42", ChatSeq = 42 };
        var cmdOrder = new HostOrder { Id = 2, Text = "/ai goal gather Wood 5", State = "따름", Line = "cmd#7", IsCmd = true };
        var copy = HostOrder.CopyOf(chatOrder);
        Check(copy.ChatSeq == 42 && copy.Line == "chat#42" && cmdOrder.ChatSeq == 0,
            "S9A-C1 C22 HostOrder.ChatSeq copied by CopyOf and zero for cmd orders");

        var log = new AIChatLog();
        var pinnedLine = log.Add(10f, "host", "Host", new List<string> { "claude" }, false, "옛 지시");
        for (int i = 0; i < 12; i++) log.Add(2500f + i, "gpt", "GPT", null, false, "최근 말 " + i);
        var openOrders = new[] { new HostOrder { Id = 1, ChatSeq = pinnedLine.Seq, Line = "chat#" + pinnedLine.Seq }, cmdOrder };
        var pinSeqs = new List<int>();
        for (int i = 0; i < openOrders.Length; i++) if (openOrders[i].ChatSeq > 0) pinSeqs.Add(openOrders[i].ChatSeq);
        var snap = log.Capture(3000f, "claude", log.LastSeq, slim: true, pinSeqs: pinSeqs);
        Check(snap.Lines.Any(l => l.Seq == pinnedLine.Seq && l.Text == "옛 지시"),
            "S9A-C1 C22 HostOrder.ChatSeq pins open host order lines in slim chat capture");
    }

    private static void TestStepHandlingEnum()
    {
        Check(AIStepResult.HandlingWord(StepHandling.None) == ""
              && AIStepResult.HandlingWord(StepHandling.SoftSkipped) == "건너뜀"
              && AIStepResult.HandlingWord(StepHandling.EmptyPassed) == "빈손 넘김"
              && AIStepResult.HandlingWord(StepHandling.K1PutBack) == "제자리로 되돌림"
              && AIStepResult.HandlingWord(StepHandling.RetriedOtherChest) == "다른 상자로 다시",
            "S9A-C1 S13 HandlingWord maps all 5 StepHandling enum values");

        var baseResult = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked,
            Step = "store Wood 5 base",
            Shown = "store Wood 5 base",
            Source = "llm:claude#1",
            GoalDo = "store",
            InPlan = true,
            PlanAt = 2,
            PlanOf = 4,
            Detail = "상자 가득 참",
            DoneN = -1,
            GroundCut = -1,
            HeldCut = -1,
            Unix = 0,
        });
        Check(baseResult.Handling == StepHandling.None
              && AIStepResult.WhyEnded(baseResult, BaseUnix) == "막힘 — 상자 가득 참"
              && AIStepResult.EventLine(baseResult, false) == "계획 2/4단계 막힘: store Wood 5 base",
            "S9A-C1 S13 StepHandling.None omits separator in WhyEnded and EventLine");

        var rSoft = baseResult.Copy(); rSoft.Handling = StepHandling.SoftSkipped;
        var rEmpty = baseResult.Copy(); rEmpty.Handling = StepHandling.EmptyPassed;
        var rK1 = baseResult.Copy(); rK1.Handling = StepHandling.K1PutBack;
        var rRetry = baseResult.Copy(); rRetry.Handling = StepHandling.RetriedOtherChest;
        var rRetryCopy = StepResult.CopyOf(rRetry);
        Check(AIStepResult.WhyEnded(rSoft, BaseUnix) == "막힘 · 건너뜀 — 상자 가득 참"
              && AIStepResult.EventLine(rSoft, false) == "계획 2/4단계 막힘 · 건너뜀: store Wood 5 base"
              && AIStepResult.WhyEnded(rEmpty, BaseUnix) == "막힘 · 빈손 넘김 — 상자 가득 참"
              && AIStepResult.WhyEnded(rK1, BaseUnix) == "막힘 · 제자리로 되돌림 — 상자 가득 참"
              && AIStepResult.WhyEnded(rRetry, BaseUnix) == "막힘 · 다른 상자로 다시 — 상자 가득 참"
              && rRetryCopy.Handling == StepHandling.RetriedOtherChest,
            "S9A-C1 S13 all non-None StepHandling values render identical literals and survive CopyOf");
    }

    private static void TestDecisionFactsSteps()
    {
        // Exactly one PlanStep.CopyOf declaration exists (reused, not duplicated).
        int copyOfCount = typeof(PlanStep).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Count(m => m.Name == "CopyOf");
        Check(copyOfCount == 1, $"S9A-C1 N1 PlanStep.CopyOf declared once (found {copyOfCount})");

        // Steps == null vs empty list 1-space boundary parity.
        var dNull = new DecisionFacts { Decision = "set", Steps = null, Why = "이유", Report = 5, Unix = BaseUnix - 10 };
        var dEmpty = new DecisionFacts { Decision = "set", Steps = new List<PlanStep>(), Why = "이유", Report = 5, Unix = BaseUnix - 10 };
        Check(dNull.Head == "set" && dNull.Text == "set — 이유"
              && dEmpty.Head == "set " && dEmpty.Text == "set  — 이유",
            "S9A-C1 E5 DecisionFacts distinguishes Steps == null ('set') from empty list ('set ')");

        // Canonical PlanStep.Text formatting and full defensive copy isolation across both capture boundaries.
        var step1 = new PlanStep("maintain", "CopperMiningPick", 0, "station:SalvageAndRepairStation@-10,5", slot: 3, mode: "repair");
        var step2 = new PlanStep("gather", "Wood", 10, maxCount: 20, maxOrder: 2) { CountIs = "total" };
        var srcList = new List<PlanStep> { step1, step2 };

        var decFromApply = new DecisionFacts
        {
            Decision = "set",
            Steps = DecisionFacts.CopySteps(srcList),
            Order = "follow",
            Why = "수리 후 채집",
            Report = 8,
            Unix = BaseUnix - 20,
        };
        var rawGoal = new GoalFacts
        {
            NowT = 100f,
            Unix = BaseUnix,
            Plan = new AIPlanQueue(),
            Orders = new AIHostOrders(),
            LastDecision = decFromApply,
        };
        var snapGoal = GoalFacts.CloneSnapshot(rawGoal);

        const string expectedHead = "set maintain CopperMiningPick station:SalvageAndRepairStation@-10,5 slot=3 mode=repair → gather Wood 10 max_count=20(명시 상한) max_order=2 count_is=total, 호스트 지시 follow";
        const string expectedText = expectedHead + " — 수리 후 채집";
        string reportBefore = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Goal = snapGoal, NowT = snapGoal.NowT, Unix = snapGoal.Unix, Esc = Esc }).ReportJson;
        string sideBefore = AIReportGoal.BridgeJson(snapGoal, Esc, AIReportFourZone.Render(new FourZoneInput { Goal = snapGoal, NowT = snapGoal.NowT, Unix = snapGoal.Unix, Esc = Esc }).Exposure);

        // Mutate original list and step elements after capture.
        step1.Item = "MUTATED_ITEM";
        step1.Slot = 99;
        step1.Mode = "salvage";
        step2.Count = 999;
        step2.CountIs = "more";
        srcList.Add(new PlanStep("home", null, 0));

        bool firstCopyIntact = decFromApply.Head == expectedHead && decFromApply.Text == expectedText;

        // Also mutate the first copy's elements and list to verify second capture boundary isolation.
        decFromApply.Steps[0].Item = "MUTATED_FIRST_COPY";
        decFromApply.Steps[0].Slot = 77;
        decFromApply.Steps[0].Mode = "upgrade";
        decFromApply.Steps[1].Count = 888;
        decFromApply.Steps[1].CountIs = "more";
        if (decFromApply.Steps is List<PlanStep> firstList) firstList.Add(new PlanStep("home", null, 0));

        string reportAfter = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Goal = snapGoal, NowT = snapGoal.NowT, Unix = snapGoal.Unix, Esc = Esc }).ReportJson;
        string sideAfter = AIReportGoal.BridgeJson(snapGoal, Esc, AIReportFourZone.Render(new FourZoneInput { Goal = snapGoal, NowT = snapGoal.NowT, Unix = snapGoal.Unix, Esc = Esc }).Exposure);
        using (var doc = JsonDocument.Parse(sideAfter))
        {
            string headInWire = doc.RootElement.GetProperty("last_decision").GetProperty("head").GetString();
            Check(firstCopyIntact
                  && decFromApply.Head != expectedHead
                  && reportBefore == reportAfter
                  && sideBefore == sideAfter
                  && snapGoal.LastDecision.Text == expectedText
                  && headInWire == expectedHead,
                "S9A-C1 N1 DecisionFacts.Steps uses PlanStep.Text and isolates both source and first-copy mutations");
        }
    }

    private static void TestStationPlaceReducedAnswerReport()
    {
        bool noPayloadReportId = typeof(StationPlaceReducedPayload).GetProperty("ReportId") == null
            && typeof(StationPlaceReducedPayload).GetField("ReportId") == null;
        var idle = new List<(string Kind, int X, int Y)> { ("Furnace", -4, 7) };
        var evPos = EventRecord.StorageStationPlaceReduced("Furnace", 2, 1, 14, idle, "llm:a#14", unix: BaseUnix);
        var evZero = EventRecord.StorageStationPlaceReduced("Furnace", 2, 1, -1, idle, "llm:a#-1", unix: BaseUnix);

        const string expectedRendered = "place Furnace 2개 중 1개 줄임 — 정한 보고 #14 뒤 Furnace@-4,7이(가) 생겨 비어 있음; 1개만 놓음";
        string renderedLine = AIReportEvents.RenderEvent(evPos, 0, 14);

        // PlaceCheck with a non-null snapshot and positive reportId produces identical text and reportId >= 1.
        var nowOfKind = new List<BoardStation> { new BoardStation { Kind = "Furnace", X = -4, Y = 7, Key = "Furnace@-4,7", StateKnown = true } };
        var decision = AIShareBoard.PlaceCheck("Furnace", 2, isStation: true, hostGoal: false, inBase: true, reportId: 14, shown: new List<string>(), nowOfKind: nowOfKind);

        Check(noPayloadReportId
              && evPos.AnswerReport == 14
              && evZero.AnswerReport == 0
              && renderedLine == expectedRendered
              && decision.Go && decision.Count == 1 && decision.ReportId == 14 && decision.Text == expectedRendered,
            "S9A-C1 P-040 StationPlaceReduced uses ev.AnswerReport exclusively with identical rendered text");
    }
}
