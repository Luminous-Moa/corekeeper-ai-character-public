// ReportGearTests — pure value snapshots and report renderers for gear, repair station and maintenance (Core/AIReportGear).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class ReportGearTests
{
    static string Esc(string s) => TestReportInputs.Esc(s);
    static void Check(bool cond, string msg) => Program.Check(cond, msg);

    public static void Run()
    {
        Rg3_0();
        Rg3_1();
        Rg3_2();
        Rg3_3();
        Rg3_4();
        Rg3_5();
        Rg3_6();
        Rg3_7();
        Rg3_8();
        A20FirstRepairAndBagTidyValues();
    }

    static ReportGearFacts SampleFacts()
    {
        var rs = new RepairStationSnapshot
        {
            HasKnown = true, KnownX = -80, KnownY = 33,
            BoardStationInBase = true, MemoryStationInBase = true, StationInMyBag = false,
            ScrapBag = 2, ScrapShared = 4, ScrapGraves = 1, ScrapGraveAt = "tile:-10,5",
            BuildRecipe = new List<BuildMatFact>
            {
                new BuildMatFact { ItemId = "Wood", Need = 5, Bag = 12, Shared = 9 },
                new BuildMatFact { ItemId = "CopperBar", Need = 5, Bag = 5, Shared = 0 },
            },
        };
        var inv = new GearInventorySnapshot
        {
            Items = new List<GearItemFact>
            {
                new GearItemFact { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 0, Max = 90, Held = true, MineDamage = 48, RepairCost = 3 },
                new GearItemFact { Slot = 1, ItemId = "WoodSword", Variation = 0, Role = GearRole.Melee, Amount = 50, Max = 100, Held = false, HitDamage = 15 },
            },
            WornItemIds = new List<string> { "CopperHelm", "TinLantern" },
            BrokenBagSlots = new List<int> { 0 },
        };
        return new ReportGearFacts
        {
            Hand = new HandSnapshot { ItemId = "CopperMiningPick", Slot = 0, Amount = 0, Max = 90, Role = GearRole.Pick, IsHandTool = true },
            Inventory = inv,
            RepairStation = rs,
            MaintainOptions = new MaintainOptionsSnapshot { ShowFull = false },
            Maintenance = new MaintenanceStateSnapshot(),
            FirstRepair = new FirstRepairSnapshot { Form = 'b' },
        };
    }

    // RG3-0: Core/AIReportGear pure renderers match baseline formatting byte-for-byte
    static void Rg3_0()
    {
        var f = SampleFacts();
        Check(AIReportGear.HandText(f.Hand) == "CopperMiningPick — 부서짐(내구도 0/최대 90) — 들고 쳐도 도구 효과 없음(캐기는 맨손 수준)",
            "RG3-0 me.hand broken tool bytes");
        Check(AIReportGear.HandText(new HandSnapshot()) == "맨손", "RG3-0 me.hand empty");
        Check(AIReportGear.HandText(new HandSnapshot { ItemId = "WateringCan", FillAmount = 3, FillMax = 10, IsHandTool = false }) == "WateringCan — 채움 3/10 (무기 아님)",
            "RG3-0 me.hand fillable non-weapon");

        string expectedGear = AIGearWear.Summary(new List<GearItem>
        {
            new GearItem(0, "CopperMiningPick", 0, GearRole.Pick, 0, 90, true, 48, 0)
            {
                Repair = AIRepairFacts.Words(3, AIReportGear.ToRepairCtx(f.RepairStation))
            },
            new GearItem(1, "WoodSword", 0, GearRole.Melee, 50, 100, false, 0, 15),
        });
        Check(AIReportGear.GearSummary(f) == expectedGear, "RG3-0 me.gear matches AIGearWear.Summary");

        Check(AIReportGear.MaintenanceObservationField(f) == "장비 정비: 자기 pending 없음", "RG3-0 maintenance_observation idle");
        f.Maintenance.Pending = new MaintenanceSlotFact
        {
            Kind = "upgrade", Mode = "upgrade", Where = "station:UpgradeForge@2,1", SourceSlot = 12,
            ItemId = "CopperMiningPick", ItemVariation = 0, ItemAmount = 40, ItemMax = 90, ItemQuantity = 1, ItemRole = GearRole.Pick,
            PutConfirmed = true, Upgraded = false, TakeConfirmed = false, Posted = true,
            Observation = "대기 중",
        };
        Check(AIReportGear.RenderPending(f.Maintenance.Pending) == "진행 중 정비(upgrade, station:UpgradeForge@2,1, 원래 슬롯 12): 투입 양쪽 확인, 레벨 변화 미확인, 가방 회수 미확인, 요청 처리 대기 중. 대기 중",
            "RG3-0 RenderPending game-facing format");

        Check(AIReportGear.FirstRepairField(f, Esc) == AIFirstRepairRules.Json(new FirstRepairPick { Form = 'b', Field = AIFirstRepairRules.Field, Text = AIFirstRepairRules.TextFb }, Esc),
            "RG3-0 first_repair_station Fb matches AIFirstRepairRules");
        f.FirstRepair = new FirstRepairSnapshot { Form = 'N' };
        var mats = new List<FirstRepairMat>
        {
            new FirstRepairMat { Item = "Wood", Need = 5, Bag = 12, Shared = 9 },
            new FirstRepairMat { Item = "CopperBar", Need = 5, Bag = 5, Shared = 0 },
        };
        Check(AIReportGear.FirstRepairField(f, Esc) == AIFirstRepairRules.Json(new FirstRepairPick { Form = 'N', Field = AIFirstRepairRules.NoteField, Text = AIFirstRepairRules.TextN(mats) }, Esc),
            "RG3-0 repair_station_note N matches AIFirstRepairRules");
    }

    // RG3-1: gear_alert renders with send-time durability and RepairStationSnapshot; missing items keep event durability + marker; queue merge/Lost/Answered
    static void Rg3_1()
    {
        var q = new GearAlertQueue();
        q.Add(new GearAlertEvent
        {
            Id = 1, Unix = 1000, Trigger = "gear_worn",
            Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = false, AmountAtEvent = 26, MaxAtEvent = 90, HeldAtEvent = true } }
        });
        // Duplicate item merges in-place (latest amount/unix kept, and broken overrides worn)
        q.Add(new GearAlertEvent
        {
            Id = 2, Unix = 1005, Trigger = "gear_worn",
            Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = false, AmountAtEvent = 24, MaxAtEvent = 90, HeldAtEvent = true } }
        });
        Check(q.Pending.Count == 1 && q.Pending[0].Items.Count == 1 && q.Pending[0].Items[0].AmountAtEvent == 24 && q.Pending[0].Unix == 1005,
            "RG3-1 GearAlertQueue merges duplicate (ItemId, Slot, Variation) events");
        var qBreak = new GearAlertQueue();
        qBreak.Add(new GearAlertEvent { Id = 1, Unix = 1000, Trigger = "gear_worn", Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = false, AmountAtEvent = 24, MaxAtEvent = 90, HeldAtEvent = true } } });
        qBreak.Add(new GearAlertEvent { Id = 2, Unix = 1010, Trigger = "gear_broken", Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true } } });
        Check(qBreak.Pending.Count == 1 && qBreak.Pending[0].Trigger == "gear_broken" && qBreak.Pending[0].Items[0].Broken && qBreak.Pending[0].Items[0].AmountAtEvent == 0,
            "RG3-1 GearAlertQueue broken event overrides worn for same item");

        var taken = q.Take();
        Check(taken.Count == 1 && !q.HasPending && q.HasInFlight, "RG3-1 Take moves Pending to InFlight");
        q.Lost();
        Check(q.HasPending && !q.HasInFlight && q.Pending.Count == 1, "RG3-1 Lost restores InFlight back to Pending");
        taken = q.Take();
        q.Answered();
        Check(!q.HasPending && !q.HasInFlight, "RG3-1 Answered clears InFlight");

        // Send-time durability is 19/90 (lower than event-time 24/90): alert matches me.gear and me.hand
        var f = SampleFacts();
        f.AlertEvents = taken;
        f.Hand = new HandSnapshot { ItemId = "CopperMiningPick", Slot = 0, Amount = 19, Max = 90, Role = GearRole.Pick, IsHandTool = true };
        f.Inventory.Items[0].Amount = 19;
        string alert = AIReportGear.GearAlertField(f);
        string gear = AIReportGear.GearSummary(f);
        string hand = AIReportGear.HandText(f.Hand);
        Check(alert.Contains("19/90") && !alert.Contains("24/90") && gear.Contains("19/90") && hand.Contains("19/90"),
            "RG3-1 gear_alert uses send-time durability (19/90) matching me.gear and me.hand: " + alert);

        // Repaired before send (with confirmed Repaired history): renders repaired status without contradiction
        f.Inventory.Items[0].Amount = 90;
        var wornRing = new GearSlotHistoryRing();
        wornRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.Repaired, OtherSlot = -1, Amount = 24, Unix = 1015 });
        f.SlotHistory = wornRing.Snapshot();
        string repairedWorn = AIReportGear.GearAlertField(f);
        Check(repairedWorn.Contains("닳음 감지 뒤 수리됨(새것(내구도 90/90))") && !repairedWorn.Contains("100% 닳음") && !repairedWorn.Contains("곧 부서짐"),
            "RG3-1 worn alert with confirmed repair history renders repaired status without contradiction: " + repairedWorn);

        // Without confirmed history, healthy slot renders observed-only fact (no guessed repair)
        f.SlotHistory = null;
        string observedWorn = AIReportGear.GearAlertField(f);
        Check(observedWorn.Contains("닳음(내구도 24/90, 26%) 감지 뒤 지금은 이 칸 내구도가 새것(내구도 90/90) 상태로 바뀜") && !observedWorn.Contains("수리됨") && !observedWorn.Contains("교체됨"),
            "RG3-1 worn alert without history renders observed durability change only: " + observedWorn);

        var fBreak = SampleFacts();
        fBreak.AlertEvents.Add(new GearAlertEvent
        {
            Id = 3, Unix = 1020, Trigger = "gear_broken",
            Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true, DetectedSeq = 1, Episode = 1 } }
        });
        fBreak.Inventory.Items[0].Amount = 60;
        var breakRing = new GearSlotHistoryRing();
        breakRing.Record(new GearSlotChange { Slot = 5, ItemId = "WoodSword", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 12, Amount = 50, Unix = 1010 });
        breakRing.Record(new GearSlotChange { Slot = 0, ItemId = "CopperMiningPick", Variation = 0, Kind = GearSlotChangeKind.Repaired, OtherSlot = -1, Amount = 0, Unix = 1025 });
        fBreak.SlotHistory = breakRing.Snapshot();
        string repairedBroken = AIReportGear.GearAlertField(fBreak);
        Check(repairedBroken.Contains("부서짐 감지 뒤 수리됨(쓸 만함(내구도 60/90, 66%))") && !repairedBroken.Contains("0% 부서짐"),
            "RG3-1 broken alert with confirmed repair history renders repaired status without 0% contradiction: " + repairedBroken);

        // Item removed from bag before send: falls back to event durability + (지금 가방에 없음)
        f.Inventory.Items.RemoveAt(0);
        string missing = AIReportGear.GearAlertField(f);
        Check(missing.Contains("24/90") && missing.Contains("(지금 가방에 없음)"),
            "RG3-1 removed item shows event durability with (지금 가방에 없음): " + missing);

        // Case 1: Original slot replaced and another slot holds a brand-new duplicate -> must not falsely claim repaired
        var fDupNew = SampleFacts();
        fDupNew.Inventory.Items = new List<GearItemFact>
        {
            new GearItemFact { Slot = 0, ItemId = "WoodSword", Variation = 0, Role = GearRole.Melee, Amount = 80, Max = 80, Held = true },
            new GearItemFact { Slot = 5, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 90, Max = 90, Held = false },
        };
        fDupNew.AlertEvents.Add(new GearAlertEvent
        {
            Id = 10, Unix = 1794320000, Trigger = "gear_broken",
            Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true } }
        });
        string dupNew = AIReportGear.GearAlertField(fDupNew);
        Check(dupNew.Contains("(지금 가방에 없음)") && !dupNew.Contains("수리됨"),
            "RG3-1 replaced slot with full duplicate in another slot falls back to missing-from-bag instead of repaired: " + dupNew);

        // Case 2: Original item moved to another slot while still Worn / Broken -> matches moved slot
        var fMovedWorn = SampleFacts();
        fMovedWorn.Inventory.Items = new List<GearItemFact>
        {
            new GearItemFact { Slot = 7, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 12, Max = 90, Held = false },
        };
        fMovedWorn.AlertEvents.Add(new GearAlertEvent
        {
            Id = 11, Unix = 1794320000, Trigger = "gear_worn",
            Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = false, AmountAtEvent = 24, MaxAtEvent = 90, HeldAtEvent = true } }
        });
        string movedWorn = AIReportGear.GearAlertField(fMovedWorn);
        Check(movedWorn.Contains("[슬롯 7]") && movedWorn.Contains("12/90") && !movedWorn.Contains("(지금 가방에 없음)"),
            "RG3-1 worn item moved to another slot matches the worn item at its new slot: " + movedWorn);

        var fMovedBroken = SampleFacts();
        fMovedBroken.Inventory.Items = new List<GearItemFact>
        {
            new GearItemFact { Slot = 8, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 0, Max = 90, Held = false },
        };
        fMovedBroken.AlertEvents.Add(new GearAlertEvent
        {
            Id = 12, Unix = 1794320000, Trigger = "gear_broken",
            Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true } }
        });
        string movedBroken = AIReportGear.GearAlertField(fMovedBroken);
        Check(movedBroken.Contains("[슬롯 8]") && movedBroken.Contains("부서짐") && !movedBroken.Contains("(지금 가방에 없음)"),
            "RG3-1 broken item moved to another slot matches the broken item at its new slot: " + movedBroken);

        // Case 3: Multiple candidates across other slots (Full + Worn + Broken) -> ignores Full and picks matching Broken/Worn
        var fMulti = SampleFacts();
        fMulti.Inventory.Items = new List<GearItemFact>
        {
            new GearItemFact { Slot = 2, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 90, Max = 90, Held = false },
            new GearItemFact { Slot = 4, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 15, Max = 90, Held = false },
            new GearItemFact { Slot = 6, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 0, Max = 90, Held = false },
        };
        fMulti.AlertEvents.Add(new GearAlertEvent
        {
            Id = 13, Unix = 1794320000, Trigger = "gear_broken",
            Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true } }
        });
        string multiBroken = AIReportGear.GearAlertField(fMulti);
        Check(multiBroken.StartsWith("캐는 도구 CopperMiningPick[슬롯 6] 0% 부서짐", StringComparison.Ordinal) && !multiBroken.Contains("수리됨"),
            "RG3-1 multiple candidates ignore full duplicate and pick matching broken slot: " + multiBroken);

        // Case 4: Negative event slot skips exact-slot match; NoDurability (Max <= 0) in another slot is not matched
        var fNegNoDur = SampleFacts();
        fNegNoDur.Inventory.Items = new List<GearItemFact>
        {
            new GearItemFact { Slot = -1, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 90, Max = 90, Held = false },
            new GearItemFact { Slot = 3, ItemId = "CopperMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 0, Max = 0, Held = false },
        };
        fNegNoDur.AlertEvents.Add(new GearAlertEvent
        {
            Id = 14, Unix = 1794320000, Trigger = "gear_broken",
            Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = -1, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = false } }
        });
        string negNoDur = AIReportGear.GearAlertField(fNegNoDur);
        Check(negNoDur.Contains("(지금 가방에 없음)") && !negNoDur.Contains("수리됨"),
            "RG3-1 negative event slot skips same-slot lookup and ignores NoDurability items: " + negNoDur);
    }

    // RG3-2: single RepairStationSnapshot drives all 5 consumers consistently; FirstRepairSnapshot stores pure values only
    static void Rg3_2()
    {
        var f = SampleFacts();
        f.RepairStation.HasKnown = false;
        f.RepairStation.StationInMyBag = false;
        f.RepairStation.BoardStationInBase = false;
        f.RepairStation.MemoryStationInBase = false;
        f.AlertEvents.Add(new GearAlertEvent
        {
            Id = 1, Unix = 1794320000, Trigger = "gear_broken",
            Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true } }
        });
        f.FirstRepair = new FirstRepairSnapshot { Form = 'N' };
        string alert = AIReportGear.GearAlertField(f);
        string gear = AIReportGear.GearSummary(f);
        string fr = AIReportGear.FirstRepairField(f, Esc);
        Check(alert.Contains("Wood 5(가방 12·상자 몫 9)·CopperBar 5(가방 5·상자 몫 0)")
              && gear.Contains("Wood 5(가방 12·상자 몫 9)·CopperBar 5(가방 5·상자 몫 0)")
              && fr.Contains("Wood 5(가방 12·공용 9)·CopperBar 5(가방 5·공용 0)"),
            "RG3-2 gear_alert, me.gear and repair_station_note share identical BuildRecipe from RepairStationSnapshot");

        f.MaintainOptions.ShowFull = true;
        f.MaintainOptions.Cases.Add(new GearCaseFact { ItemId = "CopperMiningPick", PlaceKind = "hand", Slot = 0, Amount = 0, Max = 90, RepairScrap = 3 });
        string mo = AIReportGear.MaintainOptionsField(f, Esc);
        Check(mo.Contains("⑤수리대 짓기 Wood 5(가방 12·상자 몫 9), CopperBar 5(가방 5·상자 몫 0)"),
            "RG3-2 maintain_options uses the same RepairStationSnapshot BuildRecipe");
        var ugf = new GearFacts { Me = "Claude", Members = new List<string> { "Claude" } };
        var up = new GearPiece { Item = "CopperMiningPick", Kind = "MiningPick", Value = 48, ValueWord = "채굴", Level = 1, Amount = 0, Max = 90, At = GearAt.Bag, Owner = "Claude", Slot = 0 };
        ugf.Pieces.Add(up);
        var udraft = AIReportGear.SelectUnusedGear(ugf, p => p.Owner == "Claude");
        f.UnusedGear = new UnusedGearSnapshot
        {
            Facts = udraft.Facts, KindOrder = udraft.KindOrder, KeptByKind = udraft.KeptByKind,
            CutByKind = udraft.CutByKind, AskedKeys = udraft.AskedKeys,
            BrokenRepairCosts = new Dictionary<string, int>(StringComparer.Ordinal) { [up.Key] = 3 },
        };
        var ulines = AIReportGear.UnusedGearLines(f);
        Check(ulines.Count == 1 && ulines[0].Contains("Wood 5(가방 12·상자 몫 9)·CopperBar 5(가방 5·상자 몫 0)"),
            "RG3-2 tidy_ask.gear uses the same RepairStationSnapshot BuildRecipe");
        Check(typeof(FirstRepairSnapshot).GetField("Text") == null && typeof(FirstRepairSnapshot).GetProperty("Text") == null
              && typeof(FirstRepairSnapshot).GetField("Field") == null && typeof(FirstRepairSnapshot).GetProperty("Field") == null
              && AIReportGear.FirstRepairField(new ReportGearFacts { FirstRepair = new FirstRepairSnapshot { Form = '\0' } }, Esc) == "",
            "RG3-2 FirstRepairSnapshot stores pure values without Text/Field and empty Form renders empty string");
    }

    // RG3-3: me.gear suppresses repair text when maintain_options is shown (ShowFull && Cases.Count > 0), keeps it on empty Cases, and groups identical repair text per role
    static void Rg3_3()
    {
        var f = SampleFacts();
        // ShowFull && Cases.Count > 0 -> no repair text in me.gear
        f.MaintainOptions.ShowFull = true;
        f.MaintainOptions.Cases.Add(new GearCaseFact { ItemId = "CopperMiningPick", PlaceKind = "hand", Slot = 0, Amount = 0, Max = 90, RepairScrap = 3 });
        string suppressed = AIReportGear.GearSummary(f);
        Check(suppressed.Contains("CopperMiningPick[슬롯 0, 손] 부서짐(내구도 0/최대 90)") && !suppressed.Contains("수리:"),
            "RG3-3 me.gear omits repair text when maintain_options is actually shown: " + suppressed);

        // ShowFull == true && Cases.Count == 0 -> keep repair text (guard against empty maintain_options)
        f.MaintainOptions.Cases.Clear();
        string emptyCases = AIReportGear.GearSummary(f);
        Check(emptyCases.Contains("수리: 폐품 조각 3"), "RG3-3 ShowFull with 0 Cases keeps repair text in me.gear");

        // ShowFull == false with 2 broken picks sharing the same repair text -> grouped once at role tail
        f.MaintainOptions.ShowFull = false;
        f.Inventory.Items.Add(new GearItemFact { Slot = 5, ItemId = "WoodMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 0, Max = 88, Held = false, MineDamage = 25, RepairCost = 3 });
        string grouped = AIReportGear.GearSummary(f);
        Check(grouped.Contains("CopperMiningPick[슬롯 0, 손] 부서짐(내구도 0/최대 90)")
              && grouped.Contains("WoodMiningPick[슬롯 5] 부서짐(내구도 0/최대 88)")
              && grouped.Contains("; 부서진 것 수리(하나마다): 폐품 조각 3(가방 2·상자 몫 4·무덤 1) · 수리대 station:SalvageAndRepairStation@-80,33 앎"),
            "RG3-3 two broken picks with identical repair text group once at role tail: " + grouped);

        // Different repair costs -> each keeps its own bracket
        f.Inventory.Items[2].RepairCost = 1;
        string diff = AIReportGear.GearSummary(f);
        Check(!diff.Contains("부서진 것 수리(하나마다):") && diff.Contains("폐품 조각 3") && diff.Contains("폐품 조각 1"),
            "RG3-3 two broken picks with different repair costs keep separate bracket repair texts: " + diff);

        // 3 broken picks (2 identical + 1 different) -> NOT grouped (must all match)
        f.Inventory.Items.Add(new GearItemFact { Slot = 6, ItemId = "TinMiningPick", Variation = 0, Role = GearRole.Pick, Amount = 0, Max = 90, Held = false, MineDamage = 40, RepairCost = 3 });
        string mixed3 = AIReportGear.GearSummary(f);
        Check(!mixed3.Contains("부서진 것 수리(하나마다):") && mixed3.Contains("CopperMiningPick[슬롯 0, 손] 부서짐(내구도 0/최대 90; 수리: 폐품 조각 3")
              && mixed3.Contains("WoodMiningPick[슬롯 5] 부서짐(내구도 0/최대 88; 수리: 폐품 조각 1")
              && mixed3.Contains("TinMiningPick[슬롯 6] 부서짐(내구도 0/최대 90; 수리: 폐품 조각 3"),
            "RG3-3 three broken picks (2 same + 1 different) do not group at role tail: " + mixed3);
    }

    // RG3-4: AIGearCompare.Full uses structured flags and host speech only (no report/goal text regex)
    static void Rg3_4()
    {
        Check(AIGearCompare.Full("gear_broken", false, false, false, "")
              && AIGearCompare.Full("periodic", true, false, false, "")
              && AIGearCompare.Full("periodic", false, true, false, "")
              && AIGearCompare.Full("periodic", false, false, true, "")
              && AIGearCompare.Full("periodic", false, false, false, "곡괭이 수리해 줘")
              && !AIGearCompare.Full("periodic", false, false, false, "나무 10개 캐 와"),
            "RG3-4 AIGearCompare.Full evaluates trigger, stateChanged, hasGearAlert, maintainGoalOrPlan, and hostSpeechText");
        var mf = RoslynRules.Parse("AIMaintenance.Facts.cs");
        var maintainOrPlan = RoslynRules.FindMethod(mf, "MaintainGoalOrPlan");
        var isMaintainStep = RoslynRules.FindMethod(mf, "IsMaintainStep");
        var hostSpeech = RoslynRules.FindMethod(mf, "HostSpeechText");
        Check(RoslynRules.HasCall(maintainOrPlan, "IsMaintainStep")
              && RoslynRules.HasStringLiteral(isMaintainStep, "maintain", false)
              && RoslynRules.HasStringLiteral(isMaintainStep, "SalvageAndRepairStation", false)
              && RoslynRules.HasStringLiteral(isMaintainStep, "ScrapPart", false)
              && hostSpeech != null && !RoslynRules.HasMemberAccess(mf, "o.Note"),
            "RG3-4 MaintainGoalOrPlan covers maintain/SalvageAndRepairStation/ScrapPart and HostSpeechText reads host chat Text only");
    }

    // RG3-5: tidy_ask.gear preserves E14 KeptByKind and u1..uk order without re-cutting LineChars, attaching RepairStationSnapshot repair text
    static void Rg3_5()
    {
        var gf = new GearFacts { Me = "Claude", Members = new List<string> { "Claude" } };
        var p1 = new GearPiece { Item = "CopperSword", Kind = "MeleeWeapon", Value = 20, ValueWord = "피해", Level = 2, Amount = 0, Max = 100, At = GearAt.Bag, Owner = "Claude", Slot = 4 };
        var p2 = new GearPiece { Item = "WoodSword", Kind = "MeleeWeapon", Value = 10, ValueWord = "피해", Level = 1, Amount = 0, Max = 88, At = GearAt.Bag, Owner = "Claude", Slot = 5 };
        gf.Pieces.Add(p1); gf.Pieces.Add(p2);
        var draft = AIReportGear.SelectUnusedGear(gf, p => p.Owner == "Claude");
        Check(draft.KindOrder.Count == 1 && draft.AskedKeys.Count == 2 && draft.AskedKeys[0] == p1.Key && draft.AskedKeys[1] == p2.Key,
            "RG3-5 SelectUnusedGear fixes u1..uk order in draft");

        var f = SampleFacts();
        f.UnusedGear = new UnusedGearSnapshot
        {
            Facts = draft.Facts,
            KindOrder = draft.KindOrder,
            KeptByKind = draft.KeptByKind,
            CutByKind = draft.CutByKind,
            AskedKeys = draft.AskedKeys,
            BrokenRepairCosts = new Dictionary<string, int>(StringComparer.Ordinal) { [p1.Key] = 4, [p2.Key] = 1 },
        };
        var lines = AIReportGear.UnusedGearLines(f);
        Check(lines.Count == 1 && lines[0].Contains("u1 CopperSword") && lines[0].Contains("폐품 조각 4")
              && lines[0].Contains("u2 WoodSword") && lines[0].Contains("폐품 조각 1")
              && lines[0].Contains("station:SalvageAndRepairStation@-80,33 앎") && p1.Repair == "" && p2.Repair == "",
            "RG3-5 UnusedGearLines preserves u1..u2 order and attaches RepairStationSnapshot repair words without mutating pieces");

        // Even when attaching repair text pushes the rendered line over AIUnusedGear.LineChars, UnusedGearLines never re-cuts AskedKeys
        var bigGf = new GearFacts { Me = "Claude", Members = new List<string> { "Claude" } };
        string pad = new string('x', 80);
        for (int i = 0; i < 120; i++)
            bigGf.Pieces.Add(new GearPiece { Item = "CopperSword", Kind = "MeleeWeapon", Value = 200 - i, ValueWord = "피해", Level = 1, Amount = 0, Max = 100, At = GearAt.Bag, Owner = "Claude", Slot = i, Effects = new List<string> { pad } });
        var bigDraft = AIReportGear.SelectUnusedGear(bigGf, p => p.Owner == "Claude");
        int askedN = bigDraft.AskedKeys.Count;
        var bigCosts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var k in bigDraft.AskedKeys) bigCosts[k] = 3;
        var fBig = SampleFacts();
        fBig.UnusedGear = new UnusedGearSnapshot { Facts = bigDraft.Facts, KindOrder = bigDraft.KindOrder, KeptByKind = bigDraft.KeptByKind, CutByKind = bigDraft.CutByKind, AskedKeys = bigDraft.AskedKeys, BrokenRepairCosts = bigCosts };
        var bigLines = AIReportGear.UnusedGearLines(fBig);
        Check(askedN > 10 && bigLines.Count == 1 && bigLines[0].Length > AIUnusedGear.LineChars && bigLines[0].Contains($"u{askedN} CopperSword"),
            $"RG3-5 UnusedGearLines never re-cuts past LineChars (len={bigLines[0].Length}, u1..u{askedN} intact)");
    }

    // RG3-6: A7 salvage hint on repair ScrapPart shortage + s.LastShortage lifecycle rules
    static void Rg3_6()
    {
        Check(AIReportGear.ShortageHint("repair", true) == "상자 꺼내기·장비 분해(maintain salvage)로 폐품 조각 확보 필요"
              && AIReportGear.ShortageHint("upgrade", true) == "상자 꺼내기/준비 필요"
              && AIReportGear.ShortageHint("repair", false) == "상자 꺼내기/준비 필요",
            "RG3-6 ShortageHint adds maintain salvage hint only on repair ScrapPart shortage");
        var mt = RoslynRules.Parse("AIMaintenance.cs");
        var mr = RoslynRules.Parse("AIMaintenance.Results.cs");
        var mf = RoslynRules.Parse("AIMaintenance.Facts.cs");
        var lastResultProp = mt.DescendantNodes().OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == "LastResult");
        var writeResultMethod = mr.DescendantNodes().OfType<MethodDeclarationSyntax>().First(m => m.Identifier.ValueText == "WriteResult" && m.ParameterList.Parameters.Count == 4);
        Check(RoslynRules.HasCall(lastResultProp, "RecordCheckFail")
              && RoslynRules.HasAssignmentTo(writeResultMethod, "LastResultFact") && RoslynRules.HasAssignmentTo(writeResultMethod, "LastResultRev") && RoslynRules.HasAssignmentTo(writeResultMethod, "LastShortage")
              && RoslynRules.CountAssignmentsTo(mt, "s.LastShortage") >= 3
              && RoslynRules.HasCall(mt, "AIReportGear.ShortageHint")
              && RoslynRules.HasCall(mt, "BuildShortageFact")
              && RoslynRules.HasMemberAccess(mf, "s.LastShortage.GoalRev") && RoslynRules.HasMemberAccess(mf, "s.LastResultRev")
              && RoslynRules.HasCall(mf, "AIReportGear.ShouldCarryShortage")
              && typeof(MaintenanceStateSnapshot).GetField("LastResult") == null,
            "RG3-6 LastShortage clears via single WriteResult point and carries for LastShow or matching held maintenance step");

        // Held maintenance step carries matching shortage even when LastResultUse returns LastHide for an unrelated running goal
        var heldSteps = new List<SideStep>
        {
            new SideStep { At = "held", Do = "maintain", Mode = "repair", Item = "CopperMiningPick", Slot = 14 },
            new SideStep { At = "left", Do = "home", Slot = -1 },
        };
        var matchShort = new MaintenanceShortageFact
        {
            GoalRev = 3, Mode = "repair", TargetItemId = "CopperMiningPick", TargetSlot = 14,
            Items = new List<ShortageItemFact> { new ShortageItemFact { ItemId = "ScrapPart", Need = 1, Have = 0, Lack = 1 } },
        };
        var wrongSlotShort = matchShort.Clone(); wrongSlotShort.TargetSlot = 5;
        var wrongModeShort = matchShort.Clone(); wrongModeShort.Mode = "upgrade";
        var wrongItemShort = matchShort.Clone(); wrongItemShort.TargetItemId = "WoodMiningPick";
        var staleRevShort = matchShort.Clone(); staleRevShort.GoalRev = 2;
        int hideUse = AIMaintenanceRules.LastResultUse(3, 5, goalRuns: true, costGoal: false, rechecked: false);
        Check(hideUse == AIMaintenanceRules.LastHide
              && AIReportGear.ShouldCarryShortage(hideUse, matchShort, 3, heldSteps)
              && !AIReportGear.ShouldCarryShortage(hideUse, wrongSlotShort, 3, heldSteps)
              && !AIReportGear.ShouldCarryShortage(hideUse, wrongModeShort, 3, heldSteps)
              && !AIReportGear.ShouldCarryShortage(hideUse, wrongItemShort, 3, heldSteps)
              && !AIReportGear.ShouldCarryShortage(hideUse, staleRevShort, 3, heldSteps)
              && !AIReportGear.ShouldCarryShortage(hideUse, matchShort, 3, new List<SideStep> { new SideStep { At = "next", Do = "maintain", Mode = "repair", Item = "CopperMiningPick", Slot = 14 } }),
            "RG3-6b ShouldCarryShortage carries held maintenance shortage under LastHide only when GoalRev, mode, slot, and item match");
    }

    // RG3-7: D6 removes internal run/PostedKind/PostedTick jargon while keeping slot facts.
    static void Rg3_7()
    {
        var pending = new MaintenanceSlotFact
        {
            Kind = "upgrade", Mode = "upgrade", Where = "station:UpgradeForge@2,1", SourceSlot = 12,
            PutConfirmed = true, Upgraded = false, TakeConfirmed = false, Posted = true,
            Observation = "대기 중",
        };
        var salvage = new MaintenanceSlotFact
        {
            Kind = "salvage", Mode = "salvage", Where = "station:SalvageAndRepairStation@3,4", SourceSlot = 12, InputSlot = 0,
            ItemId = "CopperMiningPick", ItemVariation = 0, ItemAmount = 0, ItemMax = 90, ItemQuantity = 1, ItemRole = GearRole.Pick,
            PutConfirmed = true, Posted = true,
            Observation = "분해 대기",
        };
        string pt = AIReportGear.RenderPending(pending);
        string st = AIReportGear.RenderSalvage(salvage);
        Check(pt.StartsWith("진행 중 정비(upgrade, station:UpgradeForge@2,1, 원래 슬롯 12):", StringComparison.Ordinal)
              && pt.Contains("요청 처리 대기 중. 대기 중")
              && !pt.Contains("run7") && !pt.Contains("게시 ") && !pt.Contains("put"),
            "RG3-7 RenderPending removes internal run/PostedKind jargon: " + pt);
        Check(st.StartsWith("진행 중 분해(station:SalvageAndRepairStation@3,4, 원래 슬롯 12, CopperMiningPick", StringComparison.Ordinal)
              && st.Contains("양쪽 확인(물건은 분해대 칸에 있음)")
              && !st.Contains("프로그램이 자동으로 가방에 되찾음")
              && st.Contains("요청 처리 대기 중. 분해 대기")
              && !st.Contains("run9") && !st.Contains("게시 ")
              && typeof(MaintenanceSlotFact).GetField("PostedTickText") == null
              && typeof(MaintenanceSlotFact).GetField("Run") == null
              && typeof(MaintenanceSlotFact).GetField("PostedKind") == null
              && typeof(MaintainOptionsSnapshot).GetField("StateChanged") == null
              && typeof(ReportGearFacts).GetField("Unix") == null
              && typeof(MaintenanceSlotFact).GetField("RetainRunId") != null,
            "RG3-7 RenderSalvage keeps factual slot confirmation and A-D1 removes 4 unused snapshot fields while keeping RetainRunId: " + st);
        Check(AIMaintenanceRules.ReportText(pt, null, null, "").Contains(pt),
            "RG3-7 pending maintenance keeps the complete slot and processing state");
        var mt = RoslynRules.Parse("AIMaintenance.cs");
        var ms = RoslynRules.Parse("AIMaintenance.Salvage.cs");
        var pendingText = RoslynRules.FindMethod(mt, "PendingText");
        var salvageText = RoslynRules.FindMethod(ms, "SalvageText");
        Check(RoslynRules.HasCall(pendingText, "AIReportGear.RenderPending") && RoslynRules.HasCall(pendingText, "SnapshotOf")
              && RoslynRules.HasCall(salvageText, "AIReportGear.RenderSalvage") && RoslynRules.HasCall(salvageText, "SnapshotOf"),
            "RG3-7 AIMaintenance PendingText/SalvageText delegate to AIReportGear");
    }

    // RG3-8: BridgeJson parses cleanly as v:1 and GoalFacts HeldWhy is computed purely from g.Unix
    static void Rg3_8()
    {
        var f = SampleFacts();
        f.AlertEvents.Add(new GearAlertEvent
        {
            Id = 1, Unix = 1794320000, Trigger = "gear_broken",
            Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true } }
        });
        f.Shortage = new MaintenanceShortageFact
        {
            Unix = 1794320000, GoalRev = 4, Mode = "repair", TargetItemId = "CopperMiningPick", TargetSlot = 0, Where = "station:SalvageAndRepairStation@-80,33",
            Items = new List<ShortageItemFact> { new ShortageItemFact { ItemId = "ScrapPart", Need = 5, Have = 2, Lack = 3 } }
        };
        f.Inventory.HasDamagedGear = true;
        string json = AIReportGear.BridgeJson(f, Esc);
        var doc = JsonDocument.Parse(json).RootElement;
        var shortage = doc.GetProperty("shortages").GetProperty("list")[0];
        Check(doc.GetProperty("v").GetInt32() == 2
              && doc.GetProperty("hand").GetProperty("item").GetString() == "CopperMiningPick"
              && doc.GetProperty("hand").GetProperty("broken").GetBoolean()
              && doc.GetProperty("worn").GetArrayLength() == 2
              && doc.GetProperty("usable_picks").GetInt32() == 0
              && doc.GetProperty("broken_bag_slots")[0].GetInt32() == 0
              && doc.GetProperty("has_damaged_gear").GetBoolean()
              && doc.GetProperty("alert").GetProperty("has").GetBoolean()
              && doc.GetProperty("repair_station").GetProperty("known").GetBoolean()
              && shortage.GetProperty("item").GetString() == "ScrapPart"
              && shortage.GetProperty("need").GetInt32() == 5 && shortage.GetProperty("have").GetInt32() == 2
              && shortage.GetProperty("lack").GetInt32() == 3,
            "RG3-8 BridgeJson parses cleanly with all v:2 fields including has_damaged_gear");
        Check(AIReportGear.BridgeJson(null, Esc) == "{\"v\":0}", "RG3-8 BridgeJson null -> v:0");

        // Expedition repair station outside base: known=true but in_base=false, plus null list guards in Inventory
        var fExp = new ReportGearFacts
        {
            Inventory = new GearInventorySnapshot { Items = null, WornItemIds = null, BrokenBagSlots = null },
            RepairStation = new RepairStationSnapshot { HasKnown = true, KnownX = 120, KnownY = -45, BoardStationInBase = false, MemoryStationInBase = false },
        };
        var expDoc = JsonDocument.Parse(AIReportGear.BridgeJson(fExp, Esc)).RootElement;
        Check(expDoc.GetProperty("repair_station").GetProperty("known").GetBoolean()
              && !expDoc.GetProperty("repair_station").GetProperty("in_base").GetBoolean()
              && expDoc.GetProperty("worn").GetArrayLength() == 0
              && expDoc.GetProperty("broken_bag_slots").GetArrayLength() == 0,
            "RG3-8 BridgeJson keeps in_base false for non-base known station and guards null Inventory lists");

        var plan = new AIPlanQueue();
        plan.Set("llm:a#1", new List<PlanStep> { new PlanStep("gather", "Wood", 5) });
        var res = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "gather Wood 5", Source = "llm:a#1", GoalDo = "gather", Detail = "막힘", At = 10f, Unix = 1000, InPlan = true, PlanAt = 1, PlanOf = 1, DoneN = -1, GroundCut = -1, HeldCut = -1 });
        plan.Hold(res, 10f);
        var g = new GoalFacts { NowT = 20f, Unix = 1300, Plan = plan, Orders = new AIHostOrders(), LastEnd = null };
        string fourZone = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", NowT = 20f, Unix = 1300, Goal = g, Esc = Esc }).ReportJson;
        Check(fourZone.Contains("5분 전"), "RG3-8 4-zone held plan why computes relative time purely from g.Unix");

        // Null Inventory fallback contract: GearSummary fallback, GearAlertField read-failure note, valid BridgeJson v:2
        var fNullInv = new ReportGearFacts
        {
            Inventory = null,
            AlertEvents = new List<GearAlertEvent>
            {
                new GearAlertEvent
                {
                    Id = 2, Unix = 1794320000, Trigger = "gear_broken",
                    Items = new List<GearAlertItemFact> { new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Broken = true, AmountAtEvent = 0, MaxAtEvent = 90, HeldAtEvent = true } }
                }
            }
        };
        var nullDoc = JsonDocument.Parse(AIReportGear.BridgeJson(fNullInv, Esc)).RootElement;
        string nullAlert = AIReportGear.GearAlertField(fNullInv);
        Check(AIReportGear.GearSummary(fNullInv) == "장비 상태를 읽지 못함"
              && nullAlert == "캐는 도구 CopperMiningPick[슬롯 0, 손] 부서짐(내구도 0/최대 90) 감지 (현재 가방 상태를 읽지 못함)"
              && !nullAlert.Contains("(지금 가방에 없음)") && !nullAlert.Contains("지금 그 칸에 없음")
              && nullDoc.GetProperty("v").GetInt32() == 2
              && nullDoc.GetProperty("has_damaged_gear").ValueKind == JsonValueKind.Null
              && nullDoc.GetProperty("worn").GetArrayLength() == 0
              && nullDoc.GetProperty("usable_picks").GetInt32() == 0
              && nullDoc.GetProperty("broken_bag_slots").GetArrayLength() == 0,
            "RG3-8 Inventory == null produces summary fallback, read-failure alert note, and valid v:2 BridgeJson with null has_damaged_gear: " + nullAlert);
        var gather = RoslynRules.Parse("AIReportGather.cs");
        var facts = RoslynRules.Parse("AIMaintenance.Facts.cs");
        var delivery = RoslynRules.Parse("AIPlanner.Delivery.cs");
        var gatherMethod = gather.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(m => RoslynRules.HasCall(m, "AIGearState.TryRead"));
        bool orderOk = RoslynRules.OrderOk(gatherMethod,
            n => RoslynRules.CallSpan(n, "AIGearState.TryRead"),
            n => RoslynRules.CallSpan(n, "AIMaintenance.ReportGather"),
            n => RoslynRules.CallSpan(n, "AIPlanner.SnapshotGearSlotHistory"),
            n => RoslynRules.CallSpan(n, "AIMaintenance.PeekOptionsSigChanged"));
        bool catchClearsGear = gatherMethod.DescendantNodes().OfType<CatchClauseSyntax>().Any(cc =>
            RoslynRules.HasAssignmentTo(cc.Block, "F.GearItems"));
        bool guardsGearItems = gatherMethod.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasMemberAccess(i.Condition, "F.GearItems"));
        bool itemsNullGuard = facts.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasIdentifier(i.Condition, "items") && RoslynRules.HasIdentifier(i.Condition, "server"));
        Check(orderOk && catchClearsGear && guardsGearItems
              && RoslynRules.HasCall(delivery, "AIMaintenance.CommitOptionsSig")
              && itemsNullGuard,
            "RG3-8 gear TryRead, ReportGather, slot history snapshot, and options sig preserve Read -> ReportGather -> SnapshotGearSlotHistory -> PeekOptionsSigChanged order with CommitOptionsSig at settlement");
    }

    // 9b-A20: FirstRepairSnapshot derives report key + BridgeJson field from Form; BagTidyDraft stores copied rows + fallback kind and renders in Core
    static void A20FirstRepairAndBagTidyValues()
    {
        // 1. FirstRepair FieldOf + FirstRepairField + BridgeJson parity across all forms ('F', 'b', 'c', 'N', '\0', unknown)
        Check(AIFirstRepairRules.FieldOf('F') == AIFirstRepairRules.Field
              && AIFirstRepairRules.FieldOf('b') == AIFirstRepairRules.Field
              && AIFirstRepairRules.FieldOf('c') == AIFirstRepairRules.Field
              && AIFirstRepairRules.FieldOf('N') == AIFirstRepairRules.NoteField
              && AIFirstRepairRules.FieldOf('\0') == ""
              && AIFirstRepairRules.FieldOf('?') == "",
            "9b-A20 first_repair 1 FieldOf maps F/b/c -> first_repair_station, N -> repair_station_note, none/unknown -> empty");

        var baseGear = SampleFacts();
        var mats = new List<FirstRepairMat>
        {
            new FirstRepairMat { Item = "Wood", Need = 5, Bag = 12, Shared = 9 },
            new FirstRepairMat { Item = "CopperBar", Need = 5, Bag = 5, Shared = 0 },
        };
        var forms = new (char form, string chestKey, int chestN, bool shown, string field, string expectedFieldJson)[]
        {
            ('F', "", 0, true, AIFirstRepairRules.Field, AIFirstRepairRules.Json(new FirstRepairPick { Form = 'F', Field = AIFirstRepairRules.Field, Text = AIFirstRepairRules.TextF(mats) }, Esc)),
            ('b', "", 0, true, AIFirstRepairRules.Field, AIFirstRepairRules.Json(new FirstRepairPick { Form = 'b', Field = AIFirstRepairRules.Field, Text = AIFirstRepairRules.TextFb }, Esc)),
            ('c', "chest:WoodenChest@-80,30", 2, true, AIFirstRepairRules.Field, AIFirstRepairRules.Json(new FirstRepairPick { Form = 'c', Field = AIFirstRepairRules.Field, Text = AIFirstRepairRules.TextFc("chest:WoodenChest@-80,30", 2) }, Esc)),
            ('N', "", 0, true, AIFirstRepairRules.NoteField, AIFirstRepairRules.Json(new FirstRepairPick { Form = 'N', Field = AIFirstRepairRules.NoteField, Text = AIFirstRepairRules.TextN(mats) }, Esc)),
            ('\0', "", 0, false, "", ""),
            ('?', "", 0, false, "", ""),
        };
        bool allFormsOk = true;
        foreach (var c in forms)
        {
            baseGear.FirstRepair = new FirstRepairSnapshot { Form = c.form, ChestKey = c.chestKey, ChestN = c.chestN };
            string fieldJson = AIReportGear.FirstRepairField(baseGear, Esc);
            var doc = JsonDocument.Parse(AIReportGear.BridgeJson(baseGear, Esc)).RootElement;
            var frEl = doc.GetProperty("first_repair");
            bool shown = frEl.GetProperty("shown").GetBoolean();
            string field = frEl.GetProperty("field").GetString();
            if (fieldJson != c.expectedFieldJson || shown != c.shown || field != c.field)
                allFormsOk = false;
        }
        // DefaultRecipe fallback when BuildRecipe is empty
        var emptyRecipeGear = new ReportGearFacts { FirstRepair = new FirstRepairSnapshot { Form = 'F' } };
        string defaultF = AIReportGear.FirstRepairField(emptyRecipeGear, Esc);
        string expectedDefaultF = AIFirstRepairRules.Json(new FirstRepairPick { Form = 'F', Field = AIFirstRepairRules.Field, Text = AIFirstRepairRules.TextF(AIFirstRepairRules.DefaultRecipe) }, Esc);
        string frSrc = BagTidyTests.Src("AIFirstRepair.cs");
        Check(allFormsOk && defaultF == expectedDefaultF
              && frSrc.Contains("St.Sent(id, reportId, now, p.Carry);")
              && frSrc.Contains("return new FirstRepairSnapshot { Form = p.Form, ChestKey = f.ChestKey ?? \"\", ChestN = f.ChestN };"),
            "9b-A20 first_repair 2 FirstRepairField and BridgeJson derive report key and side field consistently from Form while keeping wait/settlement unchanged");

        // 2. BagTidyDraft removes PutPartJson/KeptJson/FallbackJson and deep-copies PutRows/KeptRows
        Check(typeof(BagTidyDraft).GetField("PutPartJson") == null && typeof(BagTidyDraft).GetProperty("PutPartJson") == null
              && typeof(BagTidyDraft).GetField("KeptJson") == null && typeof(BagTidyDraft).GetProperty("KeptJson") == null
              && typeof(BagTidyDraft).GetField("FallbackJson") == null && typeof(BagTidyDraft).GetProperty("FallbackJson") == null,
            "9b-A20 bagtidy 1 BagTidyDraft removes PutPartJson, KeptJson, and FallbackJson string fields");

        var stash = new AIBagStash();
        stash.Set("llm:a#1", new Dictionary<string, int>
        {
            ["Mushroom"] = 0,
            ["HeartBerrySeed"] = AIBagStash.AllStay,
            ["BombPepperSeed"] = 2,
        }, "set #1", 0f);
        stash.Carry(null, 100f);
        var inBag = new HashSet<string>(StringComparer.Ordinal) { "Mushroom", "HeartBerrySeed", "BombPepperSeed" };
        float now = 100f + 18f * 60f;
        var keptRows = stash.KeptRows(inBag.Contains, now, out string ksigRows);
        string legacyKeptLine = stash.KeptLine(inBag.Contains, now, AIBagTidy.KeptChars, out string ksigLine);
        string renderedKeptLine = AIBagTidy.KeptLine(keptRows, AIBagTidy.KeptChars);
        var putSrc = new List<AIBagTidy.Row>
        {
            new AIBagTidy.Row { Item = "BombPepperSeed", N = 2, To = "[음식] -80,36", Word = "씨앗" },
            new AIBagTidy.Row { Item = "HeartBerrySeed", N = 6, To = "[음식] -80,36", Word = "씨앗" },
        };
        var putCopy = BagTidyDraft.CopyRows(putSrc);
        var keptCopy = BagTidyDraft.CopyKept(keptRows);
        // Mutate sources after snapshot copy
        putSrc[0].Item = "MutatedPut"; putSrc[0].N = 999; putSrc.Clear();
        keptRows[0].Item = "MutatedKept"; keptRows[0].Keep = 99; keptRows[0].LeftMinutes = 1; keptRows.Clear();

        string expectedPutTop = AIBagTidy.PutTopJson(putCopy, Esc);
        string expectedKeptJson = AIBagTidy.KeptJson(legacyKeptLine, Esc);
        string fallbackPutAndKept = AIReportGear.BagTidyJson(new BagTidyDraft { Fallback = BagTidyFallbackKind.PutAndKept, PutRows = putCopy, KeptRows = keptCopy }, null, Esc);
        string fallbackKeptOnly = AIReportGear.BagTidyJson(new BagTidyDraft { Fallback = BagTidyFallbackKind.KeptOnly, KeptRows = keptCopy }, null, Esc);
        string fallbackNone = AIReportGear.BagTidyJson(new BagTidyDraft { Fallback = BagTidyFallbackKind.None, PutRows = putCopy, KeptRows = keptCopy }, null, Esc);
        Check(ksigRows == ksigLine && renderedKeptLine == legacyKeptLine
              && fallbackPutAndKept == expectedPutTop + expectedKeptJson
              && fallbackKeptOnly == expectedKeptJson
              && fallbackNone == "",
            "9b-A20 bagtidy 2 KeptRows/CopyKept/CopyRows stay immutable after source mutation and match PutTopJson+KeptJson/KeptJson/None parity");

        // 3. Empty gear regression on HasTidyAsk=true when bag/soon/put are empty -> falls back to stash_kept only (no empty tidy_ask:{})
        var emptyGearDraft = new BagTidyDraft { HasTidyAsk = true, KeptRows = keptCopy };
        var emptyGearNoKept = new BagTidyDraft { HasTidyAsk = true };
        string emptyGearWithKept = AIReportGear.BagTidyJson(emptyGearDraft, new ReportGearFacts(), Esc);
        string emptyGearNullGear = AIReportGear.BagTidyJson(emptyGearDraft, null, Esc);
        string emptyGearBlank = AIReportGear.BagTidyJson(emptyGearNoKept, new ReportGearFacts(), Esc);
        var bagSrc = new List<AIBagTidy.Row> { new AIBagTidy.Row { Item = "Mushroom", N = 4, To = "[음식] -2,1", Word = "음식" } };
        string askWithPutAndKept = AIReportGear.BagTidyJson(new BagTidyDraft
        {
            HasTidyAsk = true, ShowBag = true, BagRows = BagTidyDraft.CopyRows(bagSrc), PutRows = putCopy, KeptRows = keptCopy,
        }, new ReportGearFacts(), Esc);
        string expectedAsk = $"\"tidy_ask\":{{\"bag\":\"{Esc(AIBagTidy.Line(bagSrc, AIBagTidy.BagChars))}\",{AIBagTidy.PutPart(putCopy, Esc)}}},{expectedKeptJson}";
        Check(emptyGearWithKept == expectedKeptJson && emptyGearNullGear == expectedKeptJson && emptyGearBlank == ""
              && askWithPutAndKept == expectedAsk,
            "9b-A20 bagtidy 3 HasTidyAsk with empty gear/bag/soon/put emits stash_kept only (or empty) without empty tidy_ask; full tidy_ask matches exact bytes");

        // 4. KeptTold throttle wiring: KeptTold is called only via TakeKept on emitted paths, never on null return when !putDue && !KeptAlone
        string btSrc = BagTidyTests.Src("AIPlanner.BagTidy.cs");
        int gStart = btSrc.IndexOf("internal static BagTidyDraft BagTidyGather(", StringComparison.Ordinal);
        int gEnd = gStart > 0 ? btSrc.IndexOf("\n    }\n", gStart, StringComparison.Ordinal) : -1;
        string gatherBody = gStart > 0 && gEnd > gStart ? btSrc.Substring(gStart, gEnd - gStart) : "";
        int keptToldCount = gatherBody.Split(new[] { "led.KeptTold(reportId, ksig);" }, StringSplitOptions.None).Length - 1;
        int takeKeptHelper = gatherBody.IndexOf("IReadOnlyList<AIBagTidy.KeptRow> TakeKept()", StringComparison.Ordinal);
        int notPutDue = gatherBody.IndexOf("if (!putDue)", StringComparison.Ordinal);
        int returnNull = notPutDue > 0 ? gatherBody.IndexOf("return null;", notPutDue, StringComparison.Ordinal) : -1;
        string notPutDueHead = notPutDue > 0 && returnNull > notPutDue ? gatherBody.Substring(notPutDue, returnNull - notPutDue) : "";
        Check(keptToldCount == 1 && takeKeptHelper > 0 && !notPutDueHead.Contains("TakeKept") && !notPutDueHead.Contains("KeptTold")
              && gatherBody.Contains("KeptRows = TakeKept(),")
              && gatherBody.Contains("Fallback = BagTidyFallbackKind.KeptOnly, KeptRows = TakeKept()")
              && gatherBody.Contains("Fallback = BagTidyFallbackKind.PutAndKept, PutRows = BagTidyDraft.CopyRows(put), KeptRows = TakeKept()"),
            "9b-A20 bagtidy 4 KeptTold runs only through TakeKept on the 3 emitted branches and never on the suppressed null branch");
    }

}
