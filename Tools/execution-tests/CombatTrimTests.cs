using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;

// Entity-backed breakables and cataloged walls have different effects on which pickups stay direct.
// Compose both populations, with and without the breakables, under the same goal.
public static class CombatTrimTests
{
    // CandBuild.PreparePublishedRoutes' registration (core-tests CMW14e pins the source rule this mirrors)
    static ExpeditionQuery Catalog(List<AICandidate> list)
    {
        var q = AIExpedition.BeginBuild();
        foreach (var c in list)
        {
            if (c.kind == "gather_group" || c.entity != Unity.Entities.Entity.Null) continue;
            bool gather = c.kind == "mine" || c.kind == "root" || c.kind == "break" || c.kind == "pickup" || c.kind == "edgepickup";
            if (gather || c.kind == "dig") q.Add(c.key, gather ? "gather" : "travel", gather ? c.itemId.ToString() : c.kind, c.tile.x, c.tile.y, c.desc, c);
        }
        return q;
    }
    static AICandidate Pick(int x, ObjectID id, bool progress) => new AICandidate { kind = "pickup", key = $"goto:{x},0", tile = new int2(x, 0), itemId = id, progress = progress, desc = $"줍기 — {id} ({x},0)" };
    static AICandidate Break(int x, int index) => new AICandidate { kind = "break", key = "break:" + index, entity = new Unity.Entities.Entity { Index = index }, tile = new int2(x, 0), progress = true, gives = new List<ObjectID> { ObjectID.Wood }, desc = $"부수기 — 뿌리 물체 ({x},0)" };
    static AICandidate Mine(int x, ObjectID id, bool progress) => new AICandidate { kind = "mine", key = $"mine:{x},1", tile = new int2(x, 1), itemId = id, progress = progress, desc = $"캐기 — 벽 ({x},1)" };
    static string Direct(List<AICandidate> composed) => string.Join(",", composed.Where(c => c.kind == "pickup").Select(c => c.key).OrderBy(k => k, StringComparer.Ordinal));

    public static void Run(Action<bool, string> check)
    {
        var w = Harness.World; var p = Harness.Player; var o = new AIObservation();

        // B1 scene: a Wood goal, three goal breakables (a root object / wooden crates) at 2-4 tiles, the dropped Wood at 6 and 8
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.Wood, "나무", 10, "trim-b1");
        AIExpedition.ExtraGoalItems.Clear();
        var full = new List<AICandidate> { Break(2, 901), Break(3, 902), Break(4, 903), Pick(6, ObjectID.Wood, true), Pick(8, ObjectID.Wood, true), Pick(9, ObjectID.TinOre, false) };
        string fullDirect = Direct(AIExpedition.Compose(w, p, o, new List<AICandidate>(full), Catalog(full)));
        var withoutBreaks = full.Where(c => c.kind != "break").ToList();
        string filteredDirect = Direct(AIExpedition.Compose(w, p, o, new List<AICandidate>(withoutBreaks), Catalog(withoutBreaks)));
        check(fullDirect == filteredDirect && fullDirect.Contains("goto:6,0"),
            $"B1 (직접 채집 후보). goal breakables carry their entity and never rank among the goal targets: the same goal pickups stay direct with and without them (full '{fullDirect}', withoutBreaks '{filteredDirect}')");

        // Three goal walls nearer than the pickup move it off the direct surface.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 10, "trim-walls");
        AIExpedition.ExtraGoalItems.Clear();
        var fullW = new List<AICandidate> { Mine(1, ObjectID.CopperOre, true), Mine(2, ObjectID.CopperOre, true), Mine(3, ObjectID.CopperOre, true), Mine(5, ObjectID.TinOre, false),
            Break(4, 904), Pick(6, ObjectID.CopperOre, true) };
        string fullWDirect = Direct(AIExpedition.Compose(w, p, o, new List<AICandidate>(fullW), Catalog(fullW)));
        var filteredW = fullW.Where(c => c.kind != "break").ToList();
        string filteredWDirect = Direct(AIExpedition.Compose(w, p, o, new List<AICandidate>(filteredW), Catalog(filteredW)));
        check(fullWDirect == filteredWDirect && !fullWDirect.Contains("goto:6,0"),
            $"B1 (직접 채집 후보). three goal walls nearer than the goal pickup keep it off the direct surface with or without breakables (full '{fullWDirect}', withoutBreaks '{filteredWDirect}')");

        // a secondary goal's item: the walls that give it rank too (ExtraGoalItems), and the breakables still do not
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.Wood, "나무", 10, "trim-extra");
        AIExpedition.ExtraGoalItems.Clear(); AIExpedition.ExtraGoalItems.Add("TinOre");
        var fullX = new List<AICandidate> { Mine(1, ObjectID.TinOre, false), Mine(2, ObjectID.TinOre, false), Mine(3, ObjectID.TinOre, false), Break(2, 905), Break(3, 906),
            Pick(5, ObjectID.TinOre, false), Pick(7, ObjectID.Wood, true) };
        string fullXDirect = Direct(AIExpedition.Compose(w, p, o, new List<AICandidate>(fullX), Catalog(fullX)));
        var filteredX = fullX.Where(c => c.kind != "break").ToList();
        string filteredXDirect = Direct(AIExpedition.Compose(w, p, o, new List<AICandidate>(filteredX), Catalog(filteredX)));
        check(fullXDirect == filteredXDirect && fullXDirect.Contains("goto:7,0"),
            $"B1 (직접 채집 후보). with a secondary goal the same pickups stay direct with and without the breakables (full '{fullXDirect}', withoutBreaks '{filteredXDirect}')");
        AIExpedition.ExtraGoalItems.Clear();
    }
}
