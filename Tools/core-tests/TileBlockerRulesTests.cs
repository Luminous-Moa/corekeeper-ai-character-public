// TB: unit tests for Core/AITileBlockerRules.cs generic tile-blocker classification, action-aware deferral, and failure detail formatting.
using System.Collections.Generic;
using Unity.Mathematics;

public static class TileBlockerRulesTests
{
    public static void Run()
    {
        TB1_ClassifyEntityCapabilities();
        TB2_FilterTransientBlockedAndActionRules();
        TB3_FormatFailureDetail();
    }

    static void TB1_ClassifyEntityCapabilities()
    {
        // Crops/growing plants are non-blocking.
        Program.Check(
            AITileBlockerRules.ClassifyEntity(false, true, false, true, false, false, false, false, false) == TileBlockerKind.None,
            "TB1: plant/growing entity is non-blocking");

        // Root has dedicated kind.
        Program.Check(
            AITileBlockerRules.ClassifyEntity(false, false, true, true, false, false, false, false, true) == TileBlockerKind.Root,
            "TB1: RootCD classifies as Root");

        // Any movable entity (player, movable role, physics velocity, non-static faction) classifies as MovableEntity.
        Program.Check(
            AITileBlockerRules.ClassifyEntity(true, false, false, true, false, true, false, false, false) == TileBlockerKind.MovableEntity
            && AITileBlockerRules.ClassifyEntity(false, false, false, true, false, false, true, false, false) == TileBlockerKind.MovableEntity
            && AITileBlockerRules.ClassifyEntity(false, false, false, true, true, false, false, false, false) == TileBlockerKind.MovableEntity
            && AITileBlockerRules.ClassifyEntity(false, false, false, false, false, true, false, false, false) == TileBlockerKind.MovableEntity,
            "TB1: player, movable role, velocity body, and living faction entity classify as MovableEntity");

        // Static objects (placeable prefab, static collider, destructible) classify as StaticObject even with faction.
        Program.Check(
            AITileBlockerRules.ClassifyEntity(false, false, false, false, false, false, false, true, false) == TileBlockerKind.StaticObject
            && AITileBlockerRules.ClassifyEntity(false, false, false, true, false, true, false, true, false) == TileBlockerKind.StaticObject
            && AITileBlockerRules.ClassifyEntity(false, false, false, true, false, false, false, false, true) == TileBlockerKind.StaticObject,
            "TB1: placeable prefab, static collider, and destructible classify as StaticObject");
    }

    static void TB2_FilterTransientBlockedAndActionRules()
    {
        var t1 = new int2(1, -8);
        var t2 = new int2(2, -8);
        var t3 = new int2(3, -8);

        var cow = TileBlockerInfo.Of(TileBlockerKind.MovableEntity, "Cow", isSeederExempt: false);
        var peer = TileBlockerInfo.Of(TileBlockerKind.MovableEntity, "동료/플레이어", isSeederExempt: true);
        var torch = TileBlockerInfo.Of(TileBlockerKind.StaticObject, "Torch");

        // Action-specific rules: water/hoe/harvest/fill never defer on movable entities; hand plant defers on all; seeder skips exempt.
        Program.Check(
            !AITileBlockerRules.TransientBlocksAction(cow, "water", false)
            && !AITileBlockerRules.TransientBlocksAction(cow, "hoe", false)
            && !AITileBlockerRules.TransientBlocksAction(cow, "harvest", false)
            && !AITileBlockerRules.TransientBlocksAction(cow, "fill", false)
            && AITileBlockerRules.TransientBlocksAction(cow, "plant", false)
            && AITileBlockerRules.TransientBlocksAction(peer, "plant", false)
            && AITileBlockerRules.TransientBlocksAction(cow, "plant", true)
            && !AITileBlockerRules.TransientBlocksAction(peer, "plant", true)
            && !AITileBlockerRules.TransientBlocksAction(torch, "plant", false),
            "TB2: action/tool-specific transient blocking matches game handlers");

        var map = new Dictionary<int2, TileBlockerInfo>
        {
            [t1] = cow,
            [t2] = peer,
            [t3] = torch,
        };

        // Hand plant: both cow and peer are deferred; torch (static) stays in open.
        var openHand = AITileBlockerRules.FilterTransientBlocked(
            new List<int2> { t1, t2, t3 },
            t => map.TryGetValue(t, out var info) ? info : TileBlockerInfo.None,
            "plant",
            useSeeder: false,
            out var blockedHand,
            out var summaryHand);
        Program.Check(
            openHand.Count == 1 && math.all(openHand[0] == t3)
            && blockedHand.Count == 2
            && summaryHand.Contains("Cow") && summaryHand.Contains("동료/플레이어") && summaryHand.Contains("2칸"),
            $"TB2: hand plant filter open={openHand.Count}, blocked={blockedHand.Count}, summary='{summaryHand}'");

        // Seeder plant: peer (exempt) stays open, cow is deferred.
        var openSeeder = AITileBlockerRules.FilterTransientBlocked(
            new List<int2> { t1, t2, t3 },
            t => map.TryGetValue(t, out var info) ? info : TileBlockerInfo.None,
            "plant",
            useSeeder: true,
            out var blockedSeeder,
            out var summarySeeder);
        Program.Check(
            openSeeder.Count == 2 && math.all(openSeeder[0] == t2) && math.all(openSeeder[1] == t3)
            && blockedSeeder.Count == 1 && math.all(blockedSeeder[0] == t1)
            && summarySeeder.Contains("Cow") && summarySeeder.Contains("(1,-8)"),
            $"TB2: seeder plant filter open={openSeeder.Count}, blocked={blockedSeeder.Count}, summary='{summarySeeder}'");

        // Watering: nothing deferred even with cow and peer on tiles.
        var openWater = AITileBlockerRules.FilterTransientBlocked(
            new List<int2> { t1, t2 },
            t => map.TryGetValue(t, out var info) ? info : TileBlockerInfo.None,
            "water",
            useSeeder: false,
            out var blockedWater,
            out _);
        Program.Check(openWater.Count == 2 && blockedWater.Count == 0,
            $"TB2: water filter never defers movable entities (open={openWater.Count}, blocked={blockedWater.Count})");
    }

    static void TB3_FormatFailureDetail()
    {
        string plain = AITileBlockerRules.FormatFailureDetail("변화 없음", TileBlockerInfo.None);
        string withCow = AITileBlockerRules.FormatFailureDetail("변화 없음", TileBlockerInfo.Of(TileBlockerKind.MovableEntity, "Cow"));
        string withTerrain = AITileBlockerRules.FormatFailureDetail("변화 없음", TileBlockerInfo.Of(TileBlockerKind.Terrain, "미경작 바닥", "괭이로 일구지 않은 땅"));

        Program.Check(
            plain == "변화 없음"
            && withCow.Contains("변화 없음") && withCow.Contains("Cow(이동 개체) 점유")
            && withTerrain.Contains("괭이로 일구지 않은 땅"),
            $"TB3: format detail plain='{plain}', withCow='{withCow}', withTerrain='{withTerrain}'");
    }
}
