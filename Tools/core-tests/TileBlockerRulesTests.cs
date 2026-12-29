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
            AITileBlockerRules.ClassifyEntity(true, false, true, false, false, false, false, false) == TileBlockerKind.None,
            "TB1: plant/growing entity is non-blocking");

        // Root has dedicated kind.
        Program.Check(
            AITileBlockerRules.ClassifyEntity(false, true, true, false, false, false, false, true) == TileBlockerKind.Root,
            "TB1: RootCD classifies as Root");

        // Any movable entity (movable role, physics velocity, non-static faction) classifies as MovableEntity.
        Program.Check(
            AITileBlockerRules.ClassifyEntity(false, false, true, false, false, true, false, false) == TileBlockerKind.MovableEntity
            && AITileBlockerRules.ClassifyEntity(false, false, true, true, false, false, false, false) == TileBlockerKind.MovableEntity
            && AITileBlockerRules.ClassifyEntity(false, false, false, false, true, false, false, false) == TileBlockerKind.MovableEntity,
            "TB1: movable role, velocity body, and living faction entity classify as MovableEntity");

        // Static objects (placeable prefab, static collider, destructible) classify as StaticObject even with faction.
        Program.Check(
            AITileBlockerRules.ClassifyEntity(false, false, false, false, false, false, true, false) == TileBlockerKind.StaticObject
            && AITileBlockerRules.ClassifyEntity(false, false, true, false, true, false, true, false) == TileBlockerKind.StaticObject
            && AITileBlockerRules.ClassifyEntity(false, false, true, false, false, false, false, true) == TileBlockerKind.StaticObject,
            "TB1: placeable prefab, static collider, and destructible classify as StaticObject");
    }

    static void TB2_FilterTransientBlockedAndActionRules()
    {
        var t1 = new int2(1, -8);
        var t2 = new int2(2, -8);
        var t3 = new int2(3, -8);

        var cow = TileBlockerInfo.Of(TileBlockerKind.MovableEntity, "Cow");
        var torch = TileBlockerInfo.Of(TileBlockerKind.StaticObject, "Torch");

        // Action-specific rules: water/hoe/harvest/fill never defer on movable entities; planting defers on them, never on static objects.
        Program.Check(
            !AITileBlockerRules.TransientBlocksAction(cow, "water")
            && !AITileBlockerRules.TransientBlocksAction(cow, "hoe")
            && !AITileBlockerRules.TransientBlocksAction(cow, "harvest")
            && !AITileBlockerRules.TransientBlocksAction(cow, "fill")
            && AITileBlockerRules.TransientBlocksAction(cow, "plant")
            && !AITileBlockerRules.TransientBlocksAction(torch, "plant"),
            "TB2: action-specific transient blocking matches game handlers");

        // t2: nothing on it that blocks (a player, pet or critter standing there is not in the map).
        var map = new Dictionary<int2, TileBlockerInfo> { [t1] = cow, [t3] = torch };
        TileBlockerInfo At(int2 t) => map.TryGetValue(t, out var info) ? info : TileBlockerInfo.None;

        var open = AITileBlockerRules.FilterTransientBlocked(new List<int2> { t1, t2, t3 }, At, "plant", out var blocked, out var summary);
        Program.Check(
            open.Count == 2 && math.all(open[0] == t2) && math.all(open[1] == t3)
            && blocked.Count == 1 && math.all(blocked[0] == t1)
            && summary.Contains("Cow") && summary.Contains("(1,-8)"),
            $"TB2: plant filter open={open.Count}, blocked={blocked.Count}, summary='{summary}'");

        var openWater = AITileBlockerRules.FilterTransientBlocked(new List<int2> { t1, t2 }, At, "water", out var blockedWater, out _);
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
