// AIBrain — Base-wall counts, dig-fill debt rows, and trapped-walk state.
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

public static partial class AIBrain
{
    internal static List<(int x, int y)> BaseWallBases()
    {
        var l = new List<(int x, int y)>();
        foreach (var b in AIBase.WorldBases()) l.Add((b.x, b.y));
        return l;
    }

    internal static BaseWallCount BaseWallsOf(World server, Entity player, TunnelPlan plan, List<(int x, int y)> bases)
    {
        if (plan == null || plan.walls.Count == 0) return default;
        try
        {
            var classify = AIWayLayer.ClassifyWall(server, player);
            int any = 0, planN = 0, made = 0, mine = 0;
            foreach (var w in AIBaseWalls.WallsToBreak(plan.walls, x => plan.breaks.ContainsKey(x.p)))
            {
                var info = classify(w.p, w.obj);
                if (!info.InScope) continue;
                any++;
                switch (info.Source)
                {
                    case PlacedWallSource.WidenSeal: planN++; break;
                    case PlacedWallSource.Remembered: mine++; break;
                    case PlacedWallSource.Ledger:
                    case PlacedWallSource.Craftable: made++; break;
                }
            }
            return new BaseWallCount(planN + made + mine, any, planN, made, mine);
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("base walls: count failed (0 given)", e); return default; }
    }

    internal static bool StandReachableIn(HashSet<int2> reach, int2 w)
        => reach.Contains(w + new int2(1, 0)) || reach.Contains(w + new int2(-1, 0)) || reach.Contains(w + new int2(0, 1)) || reach.Contains(w + new int2(0, -1));

    private static string MbWho => AIAgent.Cur?.Id ?? "";
    private static readonly Dictionary<string, int2> _judgeViewAt = new Dictionary<string, int2>(StringComparer.Ordinal);
    internal static bool JudgeViewMoved(int2 me)
    {
        string who = MbWho; bool moved = !_judgeViewAt.TryGetValue(who, out var last) || math.cmax(math.abs(last - me)) > 2;
        _judgeViewAt[who] = me;
        return moved;
    }

    // Opens the shared base perimeter when a dig was offered while trapped.
    internal static bool MoveTrappedEdge(World server, Entity player, TunnelSkill sk)
        => sk != null && !sk.UserCommand && AIEdge.AnyPlanActive && _mcTrapped.Open(MbWho, sk.Key, UnityEngine.Time.realtimeSinceStartup);

    // True when a walk matches a trapped-dig key recorded during exploration verdict.
    internal static bool MoveTrappedOpen(TunnelSkill sk)
        => sk != null && !sk.UserCommand && _mcTrapped.Open(MbWho, sk.Key, UnityEngine.Time.realtimeSinceStartup);

    internal static bool IsDebtCandidate(AICandidate c) => c != null && c.kind == "place" && c.placeDebtFill;

    internal static List<AICandidate> DigFillRows(World server, Entity player, List<string> blocks)
    {
        var res = new List<AICandidate>();
        DigFillDebt.SyncWorld(AIPlayerSpikeMod.WorldId);
        var d = DigFillDebt.Of(MbWho);
        if (d.Count == 0) return res;
        int gone = d.Settle(c => AIWallData.TryReadLoadedWall(server, new int2(c.x, c.y), out bool loaded, out bool hasWall, out _) && loaded && hasWall);
        if (gone > 0) AIPlayerSpikeMod.Log($"SKILL 파들어가기: base wall debt — {gone} cell(s) a wall again, dropped; {d.Count} owed");
        if (d.Count == 0) return res;
        var classify = AIWayLayer.ClassifyWall(server, player);
        int outScope = d.Settle(c => !classify(new int2(c.x, c.y), ObjectID.None).InScope);
        if (outScope > 0) AIPlayerSpikeMod.Log($"SKILL 파들어가기: base wall debt — {outScope} cell(s) outside base scope, dropped; {d.Count} owed");
        if (d.Count == 0) return res;
        var bag = AIShare.AvailWallBag(server, player);
        float3 me = AIWallData.BodyPos(server, player);
        var rows = d.Rows(bag, UnityEngine.Time.realtimeSinceStartup, me.x, me.z, DigFillRules.StandOffTiles, DigFillDebt.DebtMaxDist, out var noBlock, out var expired);
        foreach (var it in expired) DigFillDrop(it.X, it.Y, it.Obj, $"{DigFillRules.DebtSeconds:F0}초 안에 메우지 못함", true, it.Placed);
        foreach (var r in rows)
        {
            var id = (ObjectID)r.block; var t = new int2(r.it.X, r.it.Y);
            res.Add(new AICandidate
            {
                kind = "place", key = $"place:{id}@{t.x},{t.y}", itemId = id, tile = t, placeAt = true, placeDebtFill = true, progress = false, targetLabel = DigFillDebt.RowTag,
                desc = DigFillDebt.RowDesc(t.x, t.y, id.ToString(), r.it.Why, r.it.Placed),
            });
        }
        foreach (var it in noBlock)
        {
            if (!it.Told) { it.Told = true; AIPlanner.AddEvent(DigFillDebt.NoBlockEvent(it.X, it.Y, it.Why, it.Placed)); AIPlayerSpikeMod.Log($"SKILL 파들어가기: {DigFillRules.Line("left-open", it.X, it.Y, ((ObjectID)it.Obj).ToString(), "debt: no wall block in the bag — told upward")}"); }
            blocks?.Add($"{DigFillRules.WallWord()} ({it.X},{it.Y}) 메우기: 메울 벽 블록이 없음");
        }
        return res;
    }

    internal static void DigFillDebtStale(int2 tile, string why)
    {
        if (DigFillRules.IsOverlapStale(why)) return;
        var d = DigFillDebt.Of(MbWho);
        if (!d.Has(tile.x, tile.y)) return;
        int obj = 0; bool placed = false;
        foreach (var it in d.Items) if (it.X == tile.x && it.Y == tile.y) { obj = it.Obj; placed = it.Placed; }
        if (d.Failed(tile.x, tile.y, false)) DigFillDrop(tile.x, tile.y, obj, $"{DigFillRules.DebtTries}번 놓지 못함({why})", false, placed);
    }

    internal static void DigFillDebtEnded(AISkill s)
    {
        if (!(s is PlaceSkill ps) || string.IsNullOrEmpty(s.Key) || !s.Key.StartsWith("place:", StringComparison.Ordinal)) return;
        if (!ps.DebtFill) return;
        if (s.Status != SkillStatus.Done && s.Status != SkillStatus.Failed) return;
        int at = s.Key.LastIndexOf('@'); if (at < 0) return;
        var xy = s.Key.Substring(at + 1).Replace(":out", "").Split(',');
        if (xy.Length != 2 || !int.TryParse(xy[0], out int x) || !int.TryParse(xy[1], out int y)) return;
        var d = DigFillDebt.Of(MbWho);
        if (!d.Has(x, y)) return;
        if (s.Status == SkillStatus.Done)
        {
            d.Remove(x, y);
            InvalidateDebtReady();
            AIPlayerSpikeMod.Log($"SKILL 파들어가기: base wall debt ({x},{y}) filled — {d.Count} owed");
            return;
        }
        int obj = 0; bool placed = false; foreach (var it in d.Items) if (it.X == x && it.Y == y) { obj = it.Obj; placed = it.Placed; }
        bool tileFault = ps.TileFault && !DigFillRules.IsOverlapStale(s.Reason);
        if (d.Failed(x, y, tileFault)) DigFillDrop(x, y, obj, tileFault ? $"놓을 수 없음({s.Reason})" : $"{DigFillRules.DebtTries}번 놓지 못함({s.Reason})", false, placed);
    }

    private static void DigFillDrop(int x, int y, int obj, string why, bool remove = true, bool placed = false)
    {
        if (remove) DigFillDebt.Of(MbWho).Remove(x, y);
        AIPlanner.AddEvent(DigFillDebt.DropEvent(x, y, why, placed));
        AIPlayerSpikeMod.Log($"SKILL 파들어가기: {DigFillRules.Line("left-open", x, y, ((ObjectID)obj).ToString(), $"debt dropped: {why} — told upward")}");
    }
}
