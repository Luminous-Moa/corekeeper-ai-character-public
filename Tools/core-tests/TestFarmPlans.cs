// TestFarmPlans — the farm plans the event tests give (BasePlanFarm): a total, crops in order and the seeds left in chests.
using System.Collections.Generic;

public static class TestFarmPlans
{
    // crop: seed, tiles, tiles cut (0: none), the blocks then (-1: not cut for blocks), whether it has a ground to grow on
    public static BasePlanFarm Plan(int total, params (string seed, int tiles, int shortBy, int blocks, bool ground)[] crops)
        => Plan(total, null, crops);

    public static BasePlanFarm Plan(int total, IList<string> keep, params (string seed, int tiles, int shortBy, int blocks, bool ground)[] crops)
    {
        var f = new BasePlanFarm { Total = total };
        foreach (var c in crops)
        {
            var crop = new BasePlanCrop { Seed = c.seed, Tiles = c.tiles, Short = c.shortBy, Blocks = c.blocks };
            if (c.ground) crop.Ground.Add("DugUpGround");
            f.Crops.Add(crop);
        }
        if (keep != null) f.KeepSeeds.AddRange(keep);
        return f;
    }
}
