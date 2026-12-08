// AISmelt.Facts — front-end gather capture for can_do.smelt and smelt_stations (Core/AIReportWorld).
using System;
using System.Collections.Generic;
using Unity.Entities;

public static partial class AISmelt
{
    internal static List<SmeltCanDoStationFact> CaptureCanDo(World server, Entity player, List<Known> known)
    {
        var res = new List<SmeltCanDoStationFact>();
        if (known == null) return res;
        int limit = Math.Min(6, known.Count);
        for (int i = 0; i < limit; i++)
        {
            var k = known[i];
            try
            {
                var rows = new List<SmeltCanDoRowFact>();
                foreach (var item in StationRecipes(server, k.id))
                {
                    var r = Recipe(server, k.id, item);
                    if (r == null)
                    {
                        string un = UnsupportedWhy(server, k.id, item);
                        if (un != null) rows.Add(new SmeltCanDoRowFact { Output = item.ToString(), UnsupportedWhy = un });
                        continue;
                    }
                    var mat = Id(r.Input);
                    int room = k.live != null ? SlotRoom(server, k.live.entity, 0, Unit(mat)) : AISmeltRules.RememberedInputRoom(k.view, r);
                    Materials(server, player, k, mat, out int bag, out int chests, out string word, out string unseen);
                    float leftNow = k.view == null ? 0f : AISmeltRules.RemainingNow(k.view, r, Now);
                    rows.Add(new SmeltCanDoRowFact
                    {
                        Output = r.Output,
                        Recipe = r,
                        Bag = bag,
                        Chests = chests,
                        ChestWord = word ?? "",
                        InputRoom = room,
                        LeftNow = leftNow,
                        Unseen = unseen ?? "",
                    });
                }
                if (rows.Count > 0) res.Add(new SmeltCanDoStationFact { Key = k.key, Rows = rows });
            }
            catch (Exception e) { AIPlayerSpikeMod.LogError($"planner: smelt station {k?.key} failed", e); }
        }
        return res;
    }

    internal static List<SmeltStationFact> CaptureStations(World server, List<Known> known, long nowUnix)
    {
        var res = new List<SmeltStationFact>();
        if (known == null) return res;
        for (int i = 0; i < known.Count; i++)
        {
            var k = known[i];
            try
            {
                var load = LoadAt(k.key);
                var r = k.view == null
                    ? null
                    : (InputRecipe(server, k.id, k.view) ?? (load != null ? new SmeltRecipe(load.Output, load.Input, load.PerOutput, load.Seconds) : null));
                res.Add(AIReportWorld.MakeStationFact(k.key, k.id.ToString(), k.tile.x, k.tile.y, k.view, r, load, nowUnix, i < 6));
            }
            catch (Exception e) { AIPlayerSpikeMod.LogError($"planner: smelt station {k?.key} failed", e); }
        }
        foreach (var l in S.loads.Values)
        {
            if (!known.Exists(k => k.key == l.Key))
                res.Add(new SmeltStationFact { Key = l.Key, FromLoadOnly = true, Load = l, NowUnix = nowUnix });
        }
        return res;
    }
}
