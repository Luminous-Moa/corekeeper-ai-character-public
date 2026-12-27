using System;
using System.Collections.Generic;
using System.IO;

public static class BagFix1221Tests
{
    static void Check(bool ok, string what) => Program.Check(ok, "BAGFIX1221 " + what);
    static string Src(string rel) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel));

    public static void Run()
    {
        ObservedTransferSettledTests();
        UseHotbarAndDirectUseTests();
        PlaceAndCattleOverlapTests();
        MainBaseTidyMarginTests();
        AutoBagSortSettleTests();
        WiringChecks();
    }

    static void ObservedTransferSettledTests()
    {
        var stack30 = new InventoryStamp(1, 0, 0, 30, 0, true);
        var stack10 = new InventoryStamp(1, 0, 0, 10, 0, true);
        var stack20 = new InventoryStamp(1, 0, 0, 20, 0, true);
        var stack25 = new InventoryStamp(1, 0, 0, 25, 0, true);
        var gear = new InventoryStamp(8521, 0, 21, 400, 0, false);
        var empty = new InventoryStamp(0, 0, 0, 0, 0, false);

        Check(AIInventoryRules.ObservedTransferSettled(stack30, stack10, 0, 10, 10, sharedSource: true, sharedDestination: false) == 10,
            "1a: settled shared-source take confirms added=10 when removed=20 >= added and added <= requested");
        Check(AIInventoryRules.ObservedTransferSettled(stack30, stack20, 5, 25, 10, sharedSource: false, sharedDestination: true) == 10,
            "1b: settled shared-destination store confirms removed=10 when added=20 >= removed and removed <= requested");
        Check(AIInventoryRules.ObservedTransferSettled(stack30, stack10, 0, 12, 10, sharedSource: true, sharedDestination: false) == 0,
            "1c: added exceeding requested is rejected");
        Check(AIInventoryRules.ObservedTransferSettled(stack30, stack25, 0, 10, 10, sharedSource: true, sharedDestination: false) == 0,
            "1d: source decrease smaller than destination gain is rejected");
        Check(AIInventoryRules.ObservedTransferSettled(gear, gear, 0, 1, 1, sharedSource: true, sharedDestination: false) == 0
            && AIInventoryRules.ObservedTransferSettled(gear, empty, 0, 1, 1, sharedSource: true, sharedDestination: false) == 1,
            "1e: non-stackable item remaining in source is rejected; cleared source confirms 1");
        Check(AIInventoryRules.ObservedTransferSettled(stack30, stack10, 0, 10, 10, sharedSource: false, sharedDestination: false) == 0
            && AIInventoryRules.ObservedTransfer(stack30, stack10, 0, 10, 10) == 0
            && AIInventoryRules.ObservedTransfer(stack30, stack20, 0, 10, 10) == 10,
            "1f: non-shared settled transfer and existing strict ObservedTransfer remain strict");
    }

    static void UseHotbarAndDirectUseTests()
    {
        Check(AIInventoryRules.UseHotbarRank(true, false, true) == 0
            && AIInventoryRules.UseHotbarRank(false, true, false) == 1
            && AIInventoryRules.UseHotbarRank(false, false, false) == 2
            && AIInventoryRules.UseHotbarRank(false, false, true) == 3,
            "2a: use hotbar swap rank prefers same(0) < empty(1) < non-gear/non-tool(2) < gear/tool(3)");
        Check(DirectStepRules.ClassifyUse(true, false, false, 1, 1, 1, false, false) == UseEndOutcome.Succeeded
            && DirectStepRules.ClassifyUse(false, false, true, 1, 1, 1, false, false) == UseEndOutcome.Succeeded
            && DirectStepRules.ClassifyUse(false, true, false, 1, 1, 1, false, false) == UseEndOutcome.Succeeded
            && DirectStepRules.ClassifyUse(false, false, true, 0, 0, 1, true, false) == UseEndOutcome.Unconfirmed
            && DirectStepRules.ClassifyUse(false, false, true, 0, 0, 1, false, false, upperStop: true) == UseEndOutcome.Blocked
            && DirectStepRules.ClassifyUse(false, true, false, 0, 0, 1, true, false) == UseEndOutcome.Blocked,
            "2b: DirectStepRules.ClassifyUse preserves confirmed consumption across done/cancelled/failed during restore");
    }

    static void PlaceAndCattleOverlapTests()
    {
        string note = AIPlaceGrid.CattleOverlapNote("Cow", 3.2f, -4.1f, 3, -4);
        string shape = AIPlaceGrid.CattleOverlapNoteShape("Cow");
        Check(DigFillRules.IsOverlapStale(note) && note.Contains("가축 Cow") && shape.Contains("(#,#)"),
            "3a: cattle overlap note is recognized as a temporary body overlap by DigFillRules.IsOverlapStale");
        var widenDig = new BasePlanDig();
        Check(AIBaseWiden.SealMissOf(note) == SealMiss.Mob
            && AIBaseWiden.SealMissOf(StillBodies.Note(1f, 2f, 1, 2, 5f)) == SealMiss.Mob
            && AIBaseWiden.SealMissOf(AIPlaceGrid.OverlapNote("Mushroom", 3f, 4f, 3, 4)) == SealMiss.ModRefused
            && AIBaseWiden.SealFailed(widenDig, (3, -4), SealMiss.Mob) == 0,
            "3a-widen: cattle/still-person overlap classifies as SealMiss.Mob (0 seal failure count) while static object overlap stays ModRefused");

        var P = CraftScriptParams.Default;
        var st = new CraftScriptState(1);
        var rows = new List<CraftRow>
        {
            new CraftRow { Kind = "place", Key = "place:DirtWall@1,0", ExKey = "place:DirtWall@1,0", Role = CraftRole.PlaceTile, Score = 3f },
            new CraftRow { Kind = "place", Key = "place:DirtWall@2,0", ExKey = "place:DirtWall@2,0", Role = CraftRole.PlaceTile, Score = 2f },
            new CraftRow { Kind = "place", Key = "place:DirtWall@3,0", ExKey = "place:DirtWall@3,0", Role = CraftRole.PlaceTile, Score = 1f },
            new CraftRow { Kind = "place", Key = "place:DirtWall@4,0", ExKey = "place:DirtWall@4,0", Role = CraftRole.PlaceTile, Score = 0f },
        };
        var f0 = new CraftFacts { Step = GoalKind.Place, StepKey = "1:place", Now = 10f, Hp = 100, MaxHp = 100, Hunger = 80 };
        var p0 = st.Decide(rows, f0, P);
        st.NoteEnd(st.CommitRunKey, 1, "고른 칸 (1,0)에 3번 눌렀으나 놓임을 확인하지 못함", true, 12.5f, P);
        bool deferred = st.Excluded("place:DirtWall@1,0", 13f);
        var f1 = new CraftFacts { Step = GoalKind.Place, StepKey = "1:place", Now = 13f, Hp = 100, MaxHp = 100, Hunger = 80 };
        var p1 = st.Decide(rows, f1, P);
        st.NoteEnd(st.CommitRunKey, 1, "고른 칸 (2,0)에 3번 눌렀으나 놓임을 확인하지 못함", true, 15.5f, P);
        var f2 = new CraftFacts { Step = GoalKind.Place, StepKey = "1:place", Now = 16f, Hp = 100, MaxHp = 100, Hunger = 80 };
        var p2 = st.Decide(rows, f2, P);
        st.NoteEnd(st.CommitRunKey, 1, "고른 칸 (3,0)에 3번 눌렀으나 놓임을 확인하지 못함", true, 18.5f, P);
        var f3 = new CraftFacts { Step = GoalKind.Place, StepKey = "1:place", Now = 19f, Hp = 100, MaxHp = 100, Hunger = 80 };
        var p3 = st.Decide(rows, f3, P);
        Check(p0.Index == 0 && deferred && p1.Index == 1 && p2.Index == 2 && p3.Blocked && p3.BlockedKind == StepWhy.NoSpot,
            $"3b: failed place press defers the tile immediately and blocks after 3 tile failures (p0={p0.Index}, def={deferred}, p1={p1.Index}, p2={p2.Index}, p3={p3.Blocked}/{p3.BlockedKind})");

        const string bodyWhy = "고른 칸에 3번 눌렀으나 놓임을 확인하지 못함 (1.2칸 안에 사람·가축·적이 있음)";
        st = new CraftScriptState(1);
        var bodyRows = rows.GetRange(0, 3);
        bool allPicked = true;
        for (int i = 0; i < 3; i++)
        {
            allPicked &= st.Decide(bodyRows, new CraftFacts { Step = GoalKind.Place, StepKey = "1:place", Now = 10f + 3f * i, Hp = 100, MaxHp = 100, Hunger = 80 }, P).Index == i;
            st.NoteEnd(st.CommitRunKey, 1, bodyWhy, false, 12.5f + 3f * i, P);
        }
        var bodyEnd = st.Decide(bodyRows, new CraftFacts { Step = GoalKind.Place, StepKey = "1:place", Now = 19f, Hp = 100, MaxHp = 100, Hunger = 80 }, P);
        Check(allPicked && st.PlaceFails == 0 && bodyEnd.Blocked && bodyEnd.BlockedKind == StepWhy.NoSpot
            && bodyEnd.BlockedWhy.StartsWith("놓을 칸 후보 없음 — ") && bodyEnd.BlockedWhy.Contains("사람·가축·적이 있음"),
            $"3c: tiles blocked by a body are left out without counting as tile failures; no tile left blocks with the reason (fails={st.PlaceFails}, end={bodyEnd.BlockedWhy})");
    }

    static void MainBaseTidyMarginTests()
    {
        var range = new AreaRange();
        for (int x = -5; x <= 5; x++)
            for (int y = -5; y <= 5; y++)
                range.Inside.Add((x, y));
        range.Edge.Add((6, 0));
        var moat = new AreaMoat();
        moat.Tiles.Add((-8, 0));

        Check(AIBaseAreaRules.CoversWithin(range, moat, 0, 0, 15)
            && AIBaseAreaRules.CoversWithin(range, moat, 6, 0, 15)
            && AIBaseAreaRules.CoversWithin(range, moat, -8, 0, 15)
            && AIBaseAreaRules.CoversWithin(range, moat, 21, 0, 15)
            && !AIBaseAreaRules.CoversWithin(range, moat, 22, 0, 15)
            && AIBaseAreaRules.CoversWithin(range, moat, 5 + 9, 5 + 12, 15)
            && !AIBaseAreaRules.CoversWithin(range, moat, 5 + 11, 5 + 11, 15)
            && AIBaseAreaRules.CoversWithin(range, moat, -23, 0, 15)
            && !AIBaseAreaRules.CoversWithin(range, moat, -24, 0, 15)
            && !AIBaseAreaRules.CoversWithin(null, moat, 0, 0, 15),
            "4a: AIBaseAreaRules.CoversWithin honors Inside/Edge/Moat Euclidean distance <= 15 and rejects 16+");

        var main = new ShareBase("base", true, 0, 0);
        var farOutpost = new ShareBase("tile:100,0", false, 100, 0);
        var nearOutpost = new ShareBase("tile:30,0", false, 30, 0);
        var basesFar = new List<ShareBase> { main, farOutpost };
        var basesNear = new List<ShareBase> { main, nearOutpost };

        Func<ShareBase, float, float, bool?> area = (b, x, y) =>
            b.Main ? (bool?)AIBaseAreaRules.Covers(range, moat, (int)Math.Round(x), (int)Math.Round(y)) : null;
        Func<ShareBase, float, float, int, bool?> areaWithin = (b, x, y, m) =>
            b.Main ? (bool?)AIBaseAreaRules.CoversWithin(range, moat, (int)Math.Round(x), (int)Math.Round(y), m) : null;

        Check(AIShareBases.CanTidyAt(basesFar, 0, 0, 15, AIShareBases.R, area, areaWithin)
            && AIShareBases.CanTidyAt(basesFar, 21, 0, 15, AIShareBases.R, area, areaWithin)
            && !AIShareBases.CanTidyAt(basesFar, 22, 0, 15, AIShareBases.R, area, areaWithin)
            && !AIShareBases.CanTidyAt(basesFar, 100, 0, 15, AIShareBases.R, area, areaWithin)
            && !AIShareBases.CanTidyAt(basesNear, 20, 0, 15, AIShareBases.R, area, areaWithin),
            "4b: CanTidyAt with judged range allows inside/<=15, rejects 16+, and rejects standing inside an outpost");

        Check(AIShareBases.CanTidyAt(basesFar, 20, 0, 15, AIShareBases.R, null, null)
            && AIShareBases.CanTidyAt(basesFar, 35, 0, 15, AIShareBases.R, null, null)
            && !AIShareBases.CanTidyAt(basesFar, 36, 0, 15, AIShareBases.R, null, null)
            && !AIShareBases.CanTidyAt(basesNear, 28, 0, 15, AIShareBases.R, null, null),
            "4c: CanTidyAt without judged range falls back to radius 20+15=35 while still rejecting outposts");

        var overlapOutpostChest = new ShareChestSpot { Key = "chest:19,0", X = 19, Y = 0, Known = true, Route = true, Opened = true, Free = 10, Slots = 20 };
        var mainChest = new ShareChestSpot { Key = "chest:5,0", X = 5, Y = 0, Known = true, Route = true, Opened = true, Free = 10, Slots = 20 };
        var onlyOverlap = new List<ShareChestSpot> { overlapOutpostChest };
        var bothChests = new List<ShareChestSpot> { overlapOutpostChest, mainChest };
        Func<int, int, bool> mainOwned = (x, y) => AIShareBases.MainAt(basesNear, x, y, AIShareBases.R, null);
        Check(AIShareBases.InBase(main, 19, 0)
            && !AIShareBases.MainAt(basesNear, 19, 0, AIShareBases.R, null)
            && AIShareBases.MainAt(basesNear, 14, 0, AIShareBases.R, null)
            && AIShareClaims.DepositChest(onlyOverlap, mainOwned, -21, 0) == null
            && AIShareClaims.DepositChest(bothChests, mainOwned, 18, 0)?.Key == "chest:5,0",
            "4d: unjudged main(0,0) + outpost(30,0) excludes overlapping outpost-owned chest(19,0) from main-base tidy/share selection");
    }

    static void AutoBagSortSettleTests()
    {
        Check(!AIInventoryRules.AutoBagSortSettledNoChange(true, true, 0.19f, true)
            && AIInventoryRules.AutoBagSortSettledNoChange(true, true, 0.20f, true)
            && !AIInventoryRules.AutoBagSortSettledNoChange(true, true, 0.50f, false)
            && !AIInventoryRules.AutoBagSortSettledNoChange(true, false, 0.50f, true)
            && !AIInventoryRules.AutoBagSortSettledNoChange(false, true, 0.50f, true),
            "5a: auto bag sort settled no-change completes at >=0.2s only when auto, settled, and unchanged");
    }

    static void WiringChecks()
    {
        string place = Src("AIPlace.cs");
        string mod = Src("AIPlayerSpikeMod.cs");
        string cs = Src("AIBrain.CraftScript.cs");
        string widen = Src("AIBaseWidenSteps.cs");
        string area = Src("AIBaseArea.cs");
        string route = Src("AIPlanner.StoreRoute.cs");
        string unused = Src("AIPlanner.UnusedMove.cs");
        string tidy = Src("AIShare.Tidy.cs");
        string storeRoute = Src("AIShare.StoreRoute.cs");

        Check(place.Contains("AIPlaceSpot.NoteRefused(server, player, _item, _spot.anchor, now);")
            && place.Contains("PressRefused = true;")
            && place.Contains("BodyBlocked = true;")
            && place.Contains("ComponentType.ReadOnly<CattleCD>()")
            && place.Contains("AIPlaceGrid.CattleOverlapNote(")
            && place.Contains("TryResolveLoadedWall(server, out var wallDone)")
            && place.Contains("EnsureRefusedWorld(server);")
            && mod.Contains("AIPlaceSpot.ClearRefused();")
            && cs.Contains("s is PlaceSkill ps && !ps.BodyBlocked && (ps.TileFault || ps.PressRefused)")
            && place.Contains("(bodyNear ? \" (1.2칸 안에 사람·가축·적이 있음)\" : \"\")")
            && widen.Contains("if (ps != null && ps.BodyBlocked) why = SealMiss.Mob;"),
            "6c: PlaceSkill 3-press resolution/refusal/world-reset, CattleCD/BodyBlocked separation, and CraftScript/Widen wiring");

        Check(area.Contains("AIShareBases.AreaWithin = ShareAreaWithin;")
            && route.Contains("가방 정리는 본 기지(또는 본 기지 경계 15칸 이내)에서만 가능 — 본 기지로 귀환한 뒤 다시 시도")
            && unused.Contains("if (!AIShare.CanTidyAt(at.x, at.z)) return none;")
            && tidy.Contains("mainOwnedOnly: true")
            && unused.Contains("mainOwnedOnly: true")
            && storeRoute.Contains("mainOwnedOnly: tidyOnly"),
            "6d: main-base 15-tile tidy margin and mainOwnedOnly chest ownership wiring");
    }
}
