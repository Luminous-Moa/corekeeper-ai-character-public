// AIBrain — 채집 NoWay 읽기's wiring (gathernoway 2026-11-16; the rules are Core/AIGatherNoWay.cs). Called from the gather
// script's pick (AIBrain.GatherScript.cs) only while the move rules walk for the gather script (MoveRulesGather: movecommon.on
// and the gather script in charge); without it GatherFacts.NoWay stays null and the script is as before.
using System;
using System.Collections.Generic;
using Unity.Mathematics;

public static partial class AIBrain
{
    // the build's move-common marks as the gather script reads them: a dig key is a goal ore when its tile is a remembered ore
    // of an item the build wants (S._wantedNow, the step's item) — the keys carry no kind (every dig key is "dig:x,y")
    private static void GatherNoWayFill(Preparation prepared, GatherFacts f)
    {
        var ctx = prepared?.Context;
        if (ctx == null) return;
        var want = new HashSet<int>();
        foreach (var w in S._wantedNow) want.Add((int)w);
        if (Goal.item != ObjectID.None) want.Add((int)Goal.item);
        var goalOre = GatherNoWay.GoalOres((x, y) => AIMemory.OreAt(new int2(x, y), out var ore) ? (true, (int)ore.ore) : (false, 0), want);
        try { f.NoWay = GatherNoWay.Of(ctx.NoWay, ctx.Later, goalOre); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("gather script: reading the move-common marks failed (the script as before)", e); f.NoWay = null; }
    }
}
