// FARMPLAN: 기지 설계 ①단계 B6 (design.md 2026-11-15-기지설계-1단계 5.2 · 9장 B6; Core/AIFarmPlanRules.cs, Tools/core-tests/BasePlanTool.cs).
// The farm_plan text and its check (a seed not in the facts, tiles 1~200, a seed twice, keep_seeds, a total over 400, ask again
// then None), and the offline tool of the B6 run: the synthetic cases in fixtures/baseplan/b6 are what --base-plan-make-cases
// writes, every case preps, and a hand answer of each synthetic case is read to Accept with the path walked again.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class FarmPlanTests
{
    public static void Run() { Rules(); Text(); ToolCases(); ToolCheck(); Grounds(); Fit(); FitLines(); ApplyFit(); Triggers(); FirstField(); FirstFieldWait(); FarmDone(); CutWhy(); NotKnown(); FailRest(); RiseOnly(); LazySeen(); F6Rest(); StaleLast(); HostRefused(); }

    // ------------------------------------------------------------------ B10 (design 4.2 · 5.2 · 5.4 사실 1′, 9장 B10)

    static FarmGroundTable Table()
    {
        var t = new FarmGroundTable();
        t.Hoeable.AddRange(new[] { "Dirt", "Sand", "Stone" });
        t.Items["Dirt"] = new List<string> { "DugDirt", "WetDirt" }; t.Items["Sand"] = new List<string> { "DugSand" }; t.Items["Stone"] = new List<string> { "DugStone" };
        t.ItemAllows["DugSand"] = new List<string> { "CactusSeed" }; t.ItemAllows["DugDirt"] = new List<string>();
        t.Blocks["Dirt"] = "DirtBlock"; t.Blocks["Stone"] = "StoneBlock";
        return t;
    }

    // 5.4 사실 1′ (H2): the refuse list first, then the seed's own list, then the ground item's list; the hoeable order; no table → none
    static void Grounds()
    {
        var t = Table();
        var heart = AIFarmPlanFacts.Grows("HeartBerrySeed", new string[0], new[] { "WetDirt" }, t);
        var cactus = AIFarmPlanFacts.Grows("CactusSeed", null, null, t);
        var both = AIFarmPlanFacts.Grows("RockSeed", new[] { "DugStone" }, new[] { "DugStone", "DugDirt" }, t);
        var refused = AIFarmPlanFacts.Grows("CactusSeed", new[] { "DugSand" }, null, t);
        var order = AIFarmPlanFacts.Grows("AllSeed", null, new[] { "DugStone", "DugSand", "DugDirt" }, t);
        var unknown = AIFarmPlanFacts.Grows("HeartBerrySeed", null, new[] { "DugDirt" }, new FarmGroundTable());
        Program.Check(heart.SequenceEqual(new[] { "Dirt" }) && cactus.SequenceEqual(new[] { "Sand" }) && both.SequenceEqual(new[] { "Dirt" }) && refused.Count == 0
                      && order.SequenceEqual(new[] { "Dirt", "Sand", "Stone" }) && unknown.Count == 0
                      && AIFarmPlanFacts.ItemsOf(order, t).SequenceEqual(new[] { "DugDirt", "WetDirt", "DugSand", "DugStone" }) && AIFarmPlanFacts.GroundsText(heart) == "일군 Dirt",
            "FARMPLAN grounds (5.4 사실 1′): the seed's list (the watered item too), the ground item's list, the refuse list beats both; the hoeable order; no table → none; the record's items of the tilesets");
    }

    // a zone (one row, x 0..9): Dirt '.'×4 'd'×2, Stone '.'×2 ','×1, Stone '.' next to water; Heart → Dirt, Rock → Stone, Sun → Sand
    // (none here). review-b10 좋음 5 (5.4-2): x3 and x6 are beside the tilled x4 · x5 — never fixed, like x9 next to water
    static FarmFit FitOf(bool groundOn = true, bool digOn = true)
    {
        var f = new FarmFit { Known = true, GroundOn = groundOn, DigOn = digOn };
        f.SeedGrounds["HeartBerrySeed"] = new List<string> { "Dirt" }; f.SeedItems["HeartBerrySeed"] = new List<string> { "DugDirt", "WetDirt" };
        f.SeedGrounds["RockSeed"] = new List<string> { "Stone" }; f.SeedItems["RockSeed"] = new List<string> { "DugStone" };
        f.SeedGrounds["SunSeed"] = new List<string> { "Sand" }; f.SeedItems["SunSeed"] = new List<string> { "DugSand" };
        f.SeedGrounds["NoneSeed"] = new List<string>();
        int x = 0;
        foreach (var (code, ground, water) in new[] { ('.', "Dirt", false), ('.', "Dirt", false), ('.', "Dirt", false), ('.', "Dirt", false), ('d', "Dirt", false), ('d', "Dirt", false),
                                                     ('.', "Stone", false), ('.', "Stone", false), (',', "Stone", false), ('.', "Stone", true) })
            f.Zone.Add(new FarmZoneTile { X = x++, Y = 0, Code = code, Ground = ground, NearWater = water });
        f.Region.Add("Dirt"); f.Region.Add("Stone");
        f.Blocks["Dirt"] = 2; f.Blocks["Stone"] = 0; f.BlockItems["Dirt"] = "DirtBlock"; f.BlockItems["Stone"] = "StoneBlock";
        return f;
    }

    static FarmPlanVerdict Answer(params (string seed, int tiles)[] crops)
    {
        var v = new FarmPlanVerdict { Result = FarmPlanVerdict.Kind.Accept };
        foreach (var c in crops) v.Crops.Add((c.seed, c.tiles, "w"));
        return v;
    }

    // 바닥 붙이기 (5.2): the crops in order take their ground's tiles, then a fixable tile a block; short and widening brings its ground →
    // kept (S-farm widens); else cut with the blocks then (F6). No hoeable ground → 0. Not known → as answered
    static void Fit()
    {
        var a = AIFarmPlanFacts.Attach(Answer(("HeartBerrySeed", 10), ("RockSeed", 3), ("SunSeed", 5), ("NoneSeed", 2)), FitOf());
        // Heart: Dirt x0..x5 then blocks on x7 · x8 (x6 beside a tilled tile); Rock: Stone x6 · x9; Sun: no tile left to fix (room, not blocks)
        Program.Check(a.Count == 4 && a[0].Tiles == 10 && a[0].Short == 0 && a[0].Ground.SequenceEqual(new[] { "DugDirt", "WetDirt" }) && a[1].Tiles == 3 && a[1].Short == 0
                      && a[2].Tiles == 0 && a[2].Short == 5 && a[2].Blocks == -1 && a[2].Warning == "SunSeed: 밭 구역에 그 바닥도 바꿀 칸도 모자라 0칸만(5칸 중, 심는 바닥 Sand)"
                      && a[3].Tiles == 0 && a[3].Short == 2 && a[3].Blocks == -1 && a[3].Warning == "NoneSeed: 괭이로 일굴 수 있는 바닥 없음 — 0칸",
            $"FARMPLAN fit (5.2 바닥 붙이기): short of tiles but its ground is in the region around the farm (digging on) → kept for widening; a ground nowhere and no tile left to fix → cut to 0 with the room words (no F6 blocks); no hoeable ground → 0 — {string.Join(" | ", a.ConvertAll(c => $"{c.Seed} {c.Tiles}/{c.Short}/{c.Blocks} {c.Warning}"))}");
        var noDig = AIFarmPlanFacts.Attach(Answer(("HeartBerrySeed", 10), ("RockSeed", 3)), FitOf(digOn: false));
        // Heart: Dirt 6 + 2 blocks on x7 · x8 = 8 of 10 — the fixable tiles ran out with the blocks (room); Rock: Stone x6 · x9 = 2 of 3
        Program.Check(noDig[0].Tiles == 8 && noDig[0].Short == 2 && noDig[0].Blocks == -1 && noDig[0].Warning == "HeartBerrySeed: 밭 구역에 그 바닥도 바꿀 칸도 모자라 8칸만(10칸 중, 심는 바닥 Dirt)"
                      && noDig[1].Tiles == 2 && noDig[1].Short == 1 && noDig[1].Blocks == -1,
            $"FARMPLAN fit: digging off (baseplan-dig.off) — no widening, cut to the ground tiles and the blocks' tiles (a block a fixable tile, never one next to water or a tilled one; the tiles a crop before took are gone) — {noDig[0].Tiles}/{noDig[1].Tiles}");
        var blk = FitOf(digOn: false); blk.Blocks["Dirt"] = 1;
        var oneBlock = AIFarmPlanFacts.Attach(Answer(("HeartBerrySeed", 10)), blk);
        Program.Check(oneBlock[0].Tiles == 7 && oneBlock[0].Short == 3 && oneBlock[0].Blocks == 1 && oneBlock[0].Warning == "HeartBerrySeed: 바닥 블록 DirtBlock이 없어 7칸만(10칸 중, 심는 바닥 Dirt)",
            $"FARMPLAN fit (review-b10 꼭 1): stopped on a fixable tile with no block left → cut for blocks, the blocks then kept for F6 — {oneBlock[0].Tiles}/{oneBlock[0].Blocks} {oneBlock[0].Warning}");
        var noGround = AIFarmPlanFacts.Attach(Answer(("HeartBerrySeed", 10)), FitOf(groundOn: false, digOn: false));
        var unknown = AIFarmPlanFacts.Attach(Answer(("HeartBerrySeed", 10), ("SunSeed", 5)), new FarmFit { Known = false });
        var none = AIFarmPlanFacts.Attach(Answer(("HeartBerrySeed", 10)), null);
        Program.Check(noGround[0].Tiles == 6 && noGround[0].Short == 4 && noGround[0].Blocks == -1 && noGround[0].Warning == "HeartBerrySeed: 바닥 고르기가 꺼져 있어(baseplan-ground.off) 6칸만(10칸 중, 심는 바닥 Dirt)"
                      && unknown.Count == 2 && unknown[1].Tiles == 5 && unknown[1].Short == 0 && unknown[1].Ground.Count == 0 && unknown[1].Warning == "" && none[0].Tiles == 10,
            "FARMPLAN fit: baseplan-ground.off — blocks change nothing (no fix, no F6 blocks, the words say the switch); grounds not known or no fit → the crops as answered (the plan not shrunk on a missing read)");
        var f = FitOf();
        Program.Check(AIFarmPlanFacts.Ok(f, "HeartBerrySeed") == 6 && AIFarmPlanFacts.Fix(f, "HeartBerrySeed") == 2 && AIFarmPlanFacts.Ok(f, "RockSeed") == 3 && AIFarmPlanFacts.Fix(f, "RockSeed") == 0
                      && AIFarmPlanFacts.Ok(f, "SunSeed") == 0 && AIFarmPlanFacts.Fix(FitOf(groundOn: false), "HeartBerrySeed") == 0 && AIFarmPlanFacts.Ok(new FarmFit(), "HeartBerrySeed") == -1
                      && AIFarmPlanFacts.Room(f, true) == 9 && AIFarmPlanFacts.Room(f, false) == -1,
            "FARMPLAN fit: the fact line's numbers — its ground's tiles (. d p), the fixable tiles (untilled, not its ground, not next to water) at most the blocks, 0 with the ground fix off, -1 not known; the room (. d p), -1 with no farm zone");
        // 5.4 사실 14 (N2) · 5.4-2 (review-b10 좋음 5): a tile next to water and one beside a tilled tile are never fixed, whatever the
        // blocks — Stone x7 and ',' x8 only, not x6 (beside the tilled x5) nor x9 (next to water)
        var many = FitOf(digOn: false); many.Blocks["Dirt"] = 10;
        var fixedAll = AIFarmPlanFacts.Attach(Answer(("HeartBerrySeed", 12)), many);
        Program.Check(AIFarmPlanFacts.Fix(many, "HeartBerrySeed") == 2 && fixedAll[0].Tiles == 8 && fixedAll[0].Short == 4,
            $"FARMPLAN fit (N2 · 5.4-2): with blocks enough the fix stops at the fixable tiles — the tile next to water and the ones beside tilled ground are never one ({AIFarmPlanFacts.Fix(many, "HeartBerrySeed")}, {fixedAll[0].Tiles})");
        // 5.4 사실 7 (좋음 5): ground the shovel cannot dig is not fixed — Rock's fixable tiles x0 · x1 · x2 lose x1
        var hard = FitOf(); hard.Blocks["Stone"] = 9; var z1 = hard.Zone[1]; z1.NoDig = true; hard.Zone[1] = z1;
        var ok = AIFarmPlanFacts.FixOk(FitOf());
        Program.Check(AIFarmPlanFacts.Fix(FitOf(), "RockSeed") == 0 && AIFarmPlanFacts.Fix(hard, "RockSeed") == 2 && ok.Length == 10
                      && ok[0] && ok[1] && ok[2] && !ok[3] && !ok[4] && !ok[5] && !ok[6] && ok[7] && ok[8] && !ok[9],
            $"FARMPLAN fit (좋음 5): the fixable tiles — untilled, not next to water, not beside tilled ground (8 around), not ground the shovel cannot dig — [{string.Join(",", ok)}], Rock {AIFarmPlanFacts.Fix(hard, "RockSeed")}");
    }

    // review-b10 꼭 1: F6 waits for blocks only on a crop cut for blocks — not one cut for room or with the ground fix off; the report
    // says why it was cut; F6 does nothing with the ground fix off now
    static void CutWhy()
    {
        var room = new BasePlanRecord(); AIBasePlanFlow.ApplyFarm(room, Answer(("HeartBerrySeed", 10), ("RockSeed", 3)), "h", 1, FitOf(digOn: false));
        var off = new BasePlanRecord(); AIBasePlanFlow.ApplyFarm(off, Answer(("HeartBerrySeed", 10)), "h", 1, FitOf(groundOn: false, digOn: false));
        var blk = FitOf(digOn: false); blk.Blocks["Dirt"] = 1;
        var forBlocks = new BasePlanRecord(); AIBasePlanFlow.ApplyFarm(forBlocks, Answer(("HeartBerrySeed", 10)), "h", 1, blk);
        var none = new BasePlanRecord(); AIBasePlanFlow.ApplyFarm(none, Answer(("NoneSeed", 2)), "h", 1, FitOf(digOn: false));
        Program.Check(AIFarmPlanFacts.MoreBlocks(room.Farm, s => 99).Count == 0 && AIFarmPlanFacts.MoreBlocks(off.Farm, s => 99).Count == 0
                      && AIFarmPlanFacts.MoreBlocks(forBlocks.Farm, s => 2).SequenceEqual(new[] { "HeartBerrySeed 1→2" }) && AIFarmPlanFacts.MoreBlocks(forBlocks.Farm, s => 1).Count == 0
                      && AIFarmPlanFacts.Report(room.Farm) == "밭 계획 10칸: HeartBerrySeed 8칸(심을 칸이 모자라 2칸 줄임), RockSeed 2칸(심을 칸이 모자라 1칸 줄임)"
                      && AIFarmPlanFacts.Report(off.Farm) == "밭 계획 6칸: HeartBerrySeed 6칸(심을 칸이 모자라 4칸 줄임)"
                      && AIFarmPlanFacts.Report(forBlocks.Farm) == "밭 계획 7칸: HeartBerrySeed 7칸(바닥 블록이 없어 3칸 줄임)"
                      && AIFarmPlanFacts.Report(none.Farm) == "밭 계획 0칸: NoneSeed 0칸(일굴 바닥이 없어 2칸 줄임)",
            $"FARMPLAN cut why (review-b10 꼭 1): more blocks call F6 only for a crop cut for blocks (not for room, not with the ground fix off); the report says the cut's why — {AIFarmPlanFacts.Report(room.Farm)} | {AIFarmPlanFacts.Report(off.Farm)}");
        var set = new AIBasePlanSet(); room.BaseX = 0; room.BaseY = 0; set.Put(room);
        string t = set.Write();
        var back = AIBasePlanSet.TryRead(t, out var read) == AIBasePlanSet.ReadResult.Ok ? read.Find("base")?.Farm : null;
        Program.Check(t.Contains("\"tiles\":8,\"why\":\"w\",\"ground\":[\"DugDirt\",\"WetDirt\"],\"short\":2}") && back != null && back.Crops[0].Short == 2 && back.Crops[0].Blocks == -1 && read.Write() == t,
            "FARMPLAN record (꼭 1): a crop cut for room writes its short and no blocks, read back the same (no F6 after a load)");
        var w = new BasePlanFlowTests.W("llm");
        var r = new BasePlanRecord { BaseX = 0, BaseY = 0 }; var z = new BasePlanZone { Id = "farm1", Kind = "farm" }; z.Rects.Add((0, 0, 3, 3)); r.Zones.Add(z);
        r.Farm = new BasePlanFarm(); r.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 6, Short = 4, Blocks = 1 });
        var seenOff = new FarmSeen { GroundOn = false }; seenOff.Seeds.Add("HeartBerrySeed"); seenOff.BlocksFor = s => 9;
        Program.Check(w.B.FarmLook(r, w.Look, seenOff, w.Now) == null && w.F.Jobs.Count == 0,
            "FARMPLAN F6 (꼭 1): with baseplan-ground.off now more blocks call nothing");
    }

    // review-b10 확인 3 · 좋음 9: what was not read is 'not known' — a seed's lists, every seed empty, the zone not read whole
    static void NotKnown()
    {
        var f = FitOf(digOn: false); f.SeedUnknown.Add("SunSeed");
        var a = AIFarmPlanFacts.Attach(Answer(("HeartBerrySeed", 6), ("SunSeed", 5)), f);
        var s = new FarmSeedFact { Seed = "SunSeed", Bag = 2 }; AIFarmPlanFacts.Fill(s, f);
        Program.Check(a[1].Tiles == 5 && a[1].Short == 0 && a[1].Ground.Count == 0 && a[1].Warning == "" && AIFarmPlanFacts.Ok(f, "SunSeed") == -1 && AIFarmPlanFacts.Fix(f, "SunSeed") == -1
                      && s.Grounds == "" && s.GroundOk == -1 && s.GroundFix == -1 && AIFarmPlanFacts.Ok(f, "HeartBerrySeed") == 6,
            "FARMPLAN not known (확인 3): a seed whose lists were not read — its crop as answered, no ground numbers in its fact line (the others as before)");
        var all = new FarmFit { Known = true }; all.SeedGrounds["HeartBerrySeed"] = new List<string>(); all.SeedGrounds["SunSeed"] = new List<string>();
        all.Zone.Add(new FarmZoneTile { X = 0, Y = 0, Code = '.', Ground = "Dirt" });
        bool settled = AIFarmPlanFacts.Settle(all);
        var b = AIFarmPlanFacts.Attach(Answer(("HeartBerrySeed", 4)), all);
        Program.Check(settled && all.Unknown("HeartBerrySeed") && all.Unknown("SunSeed") && b[0].Tiles == 4 && b[0].Short == 0 && !AIFarmPlanFacts.Settle(FitOf()) && FitOf().SeedUnknown.Count == 0,
            "FARMPLAN not known (확인 3): every seed's ground empty → all taken as not read (as answered); one with a ground → nothing marked");
        var z = FitOf(digOn: false); z.ZoneKnown = false;   // digging off: a known zone would cut Heart to 8
        var c = AIFarmPlanFacts.Attach(Answer(("HeartBerrySeed", 20)), z);
        var input = new FarmPlanInput { Members = 2, FarmRoom = AIFarmPlanFacts.Room(z, true) };
        input.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Bag = 1 });
        Program.Check(AIFarmPlanFacts.Room(z, true) == -2 && AIFarmPlanFacts.Room(z, false) == -1 && c[0].Tiles == 20 && c[0].Short == 0 && AIFarmPlanFacts.Ok(z, "HeartBerrySeed") == -1
                      && AIFarmPlanRules.Prompt(input).Contains("밭 구역 자리 모름") && AIFarmPlanRules.Prompt(new FarmPlanInput { FarmRoom = -1 }).Contains("밭 구역 자리 아직 없음"),
            "FARMPLAN not known (좋음 9): the zone not read whole — the room '모름' (not 0, not '아직 없음'), the crops as answered");
    }

    static BasePlanRecord FarmRec()
    {
        var r = new BasePlanRecord { BaseX = 0, BaseY = 0 };
        var z = new BasePlanZone { Id = "farm1", Kind = "farm" }; z.Rects.Add((0, 0, 3, 3)); r.Zones.Add(z);
        return r;
    }
    static FarmSeen SeenOf(params string[] seeds) { var s = new FarmSeen(); s.Seeds.AddRange(seeds); return s; }

    // review-b10 확인 2: a farm_plan with no plan (two bad answers) holds its facts' seeds from F1 · F2 — a new kind calls, the rest
    // (60 min after it closed) ends it, the host opens them
    static void FailRest()
    {
        BasePlanFlowTests.W Failed(out BasePlanRecord r)
        {
            var w = new BasePlanFlowTests.W("llm");
            r = FarmRec();
            w.B.FarmLook(r, w.Look, SeenOf("CarrockSeed", "HeartBerrySeed"), w.Now);
            var d = BasePlanFlowTests.Judge(w, "not json", "not json");
            var done = w.B.Done(w.Set, d, w.Look, w.Unix);
            Program.Check(d.Act == JudgeAct.StandIn && d.Final && done == null && w.Logged("no plan (final"), $"FARMPLAN fail harness: two bad answers → a final stand-in ({d.Act} {d.Final})");
            return w;
        }
        var w1 = Failed(out var r1);
        w1.Pass(20 * 60_000);
        var same = w1.B.FarmLook(r1, w1.Look, SeenOf("CarrockSeed", "HeartBerrySeed"), w1.Now);
        int jobs = w1.F.Jobs.Count;
        var fresh = w1.B.FarmLook(r1, w1.Look, SeenOf("CarrockSeed", "HeartBerrySeed", "SunSeed"), w1.Now);
        Program.Check(same == null && jobs == 0 && (fresh == JudgeTrig.Queued || fresh == JudgeTrig.Later) && w1.Logged("F1 seeds 1 new kind(s) since the failed judgement: SunSeed"),
            $"FARMPLAN fail (확인 2): after two bad answers the same seeds call F1 no more past the 15 min gap; a new kind calls ({same} {jobs} {fresh})");
        var w2 = Failed(out var r2);
        w2.Pass(20 * 60_000);
        var held = w2.B.FarmLook(r2, w2.Look, SeenOf("CarrockSeed", "HeartBerrySeed"), w2.Now);
        w2.Pass(BasePlanBrain.FarmFailRestMs + 1000);
        var rested = w2.B.FarmLook(r2, w2.Look, SeenOf("CarrockSeed", "HeartBerrySeed"), w2.Now);
        Program.Check(held == null && (rested == JudgeTrig.Queued || rested == JudgeTrig.Later) && w2.Logged("the failed judgement's rest is over"),
            $"FARMPLAN fail (확인 2): the same seeds call again {BasePlanBrain.FarmFailRestMs / 60000} min after it closed ({held} {rested})");
        var w3 = Failed(out var r3);
        w3.Pass(2 * 60_000);
        var host = w3.B.Farm(w3.Look, JudgeWhy.HostAgain, w3.Now, "F5 host");
        Program.Check((host == JudgeTrig.Queued || host == JudgeTrig.Later) && w3.Logged("the host asks again"),
            $"FARMPLAN fail (확인 2): the host (F5) opens the held seeds ({host})");
        // F2: a plan, then a failed judgement for a new kind — that kind is held too
        var w4 = new BasePlanFlowTests.W("llm");
        var r4 = FarmRec(); r4.Farm = new BasePlanFarm(); r4.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 4 });
        w4.B.FarmLook(r4, w4.Look, SeenOf("CarrockSeed", "HeartBerrySeed"), w4.Now);
        var d4 = BasePlanFlowTests.Judge(w4, "not json", "not json");
        w4.B.Done(w4.Set, d4, w4.Look, w4.Unix);
        w4.Pass(20 * 60_000);
        Program.Check(w4.B.FarmLook(r4, w4.Look, SeenOf("CarrockSeed", "HeartBerrySeed"), w4.Now) == null && w4.F.Jobs.Count == 0,
            "FARMPLAN fail (확인 2): F2's new kind with no plan from its judgement is not asked again past the gap");
    }

    // review-b10 좋음 6: F6 releases the farm key's stuck when the blocks rose since the last look — not every look while they are more
    static void RiseOnly()
    {
        var w = new BasePlanFlowTests.W("llm");
        var r = FarmRec(); r.Farm = new BasePlanFarm(); r.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 6, Short = 4, Blocks = 1 });
        r.Signals.Add(new BasePlanSignal { Key = SignalNow.FarmKey, Tries = 2, Stuck = true });
        int blocks = 3;
        var s = SeenOf("HeartBerrySeed"); s.BlocksFor = seed => blocks;
        w.B.FarmLook(r, w.Look, s, w.Now);
        bool first = !r.Signal("farm").Stuck;
        w.F.Bump(AIBasePlanFlow.FarmPlan.Name, "base", "test: the judgement ended with no plan");
        r.Signal("farm").Stuck = true;
        w.Pass(10_000);
        w.B.FarmLook(r, w.Look, s, w.Now);
        bool again = !r.Signal("farm").Stuck;
        w.F.Bump(AIBasePlanFlow.FarmPlan.Name, "base", "test: the second ended with no plan too");
        blocks = 4; w.Pass(10_000);
        w.B.FarmLook(r, w.Look, s, w.Now);
        bool rose = !r.Signal("farm").Stuck;
        Program.Check(first && !again && rose, $"FARMPLAN F6 (좋음 6): the farm key released when the blocks rose (1→3), not again at the same 3, again at 4 ({first} {again} {rose})");
    }

    // review-b10-fix 꼭 1: the runner and the brain run 3 hours (1 s steps, a look every 10 s) with one crop cut for blocks (Short 4,
    // Blocks 1) and 3 blocks of its ground — every farm_plan ends with no plan (two bad answers, or the bridge down). F6 rests like
    // F1 · F2: at most one judgement an hour (not the runner's 8 an hour filled by the farm plan); blocks rising during the rest call once
    static FarmPlanInput F6In()
    {
        var f = new FarmPlanInput { FarmRoom = 40, Members = 3 };
        f.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 9, Chest = 5 });
        return f;
    }
    internal static (int sends, int starts, int maxHour, BasePlanFlowTests.W w) F6Loop(string mode, bool f6, long hours, Func<long, int> blocksAt = null)
    {
        var w = new BasePlanFlowTests.W("llm");
        var r = FarmRec();
        if (f6) { r.Farm = new BasePlanFarm(); r.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 6, Short = 4, Blocks = 1 }); r.Farm.Seen.Add("HeartBerrySeed"); }
        w.Set.Put(r);
        long t0 = w.Now;
        var seen = new FarmSeen(); seen.Seeds.Add("HeartBerrySeed"); seen.BlocksFor = s => blocksAt == null ? 3 : blocksAt(w.Now - t0);
        int sends = 0, starts = 0, maxHour = 0;
        long end = w.Now + hours * 3600_000L, nextLook = w.Now;
        JudgeSend pending = null; long replyAt = 0;
        var sendAt = new List<long>();
        while (w.Now < end)
        {
            if (w.Now >= nextLook)
            {
                var t = w.B.FarmLook(w.Rec, w.Look, seen, w.Now);
                if (t == JudgeTrig.Queued || t == JudgeTrig.Later) starts++;
                nextLook = w.Now + 10_000;
            }
            if (pending != null && w.Now >= replyAt)
            {
                w.F.Replied(pending, mode == "bad" ? BasePlanFlowTests.Ok(pending, "not json") : BasePlanFlowTests.Err(0, "down"), w.Now);
                pending = null;
            }
            var d = w.Tick();
            if (d.Act == JudgeAct.Read) w.F.MapRead(d.Job, AIBasePlanFlow.MapOf(F6In()), w.Now);
            else if (d.Act == JudgeAct.Send)
            {
                sends++; pending = d.Send; replyAt = w.Now + 5000; sendAt.Add(w.Now);
                sendAt.RemoveAll(x => w.Now - x >= 3600_000L);
                maxHour = Math.Max(maxHour, sendAt.Count);
            }
            else if (d.Act == JudgeAct.StandIn || d.Act == JudgeAct.Accept) w.B.Done(w.Set, d, w.Look, w.Unix);
            w.Pass(1000);
        }
        return (sends, starts, maxHour, w);
    }
    static void F6Rest()
    {
        var f1 = F6Loop("bad", false, 3);
        var bad = F6Loop("bad", true, 3);
        Program.Check(bad.starts <= 3 && bad.sends <= 6 && bad.maxHour <= 4 && bad.sends <= f1.sends,
            $"FARMPLAN F6 rest (review-b10-fix 꼭 1): two bad answers each time, 3 hours — F6 judgements {bad.starts} (≤ 3), sends {bad.sends} (≤ 6, F1's {f1.sends}), at most {bad.maxHour} in an hour (≤ 4; the runner's limit 8 not filled by the farm plan)");
        var d1 = F6Loop("down", false, 3);
        var down = F6Loop("down", true, 3);
        Program.Check(down.starts <= 3 && down.sends <= d1.sends + 1 && down.maxHour < 8,
            $"FARMPLAN F6 rest (꼭 1): the bridge down, 3 hours — F6 judgements {down.starts} (≤ 3), sends {down.sends} (F1's {d1.sends}), at most {down.maxHour} in an hour (< 8: no new start the moment it gives up)");
        // blocks rise during the rest (3 → 4 at 30 min): F6 once more, then rests at 4 again
        var rise = F6Loop("bad", true, 1, ms => ms >= 30 * 60_000L ? 4 : 3);
        Program.Check(rise.starts == 2 && rise.w.Logged("F6 ground blocks since the failed judgement HeartBerrySeed 3→4"),
            $"FARMPLAN F6 rest (꼭 1): blocks rising above the failed judgement's (3 → 4) during the rest call F6 once, then it rests at 4 ({rise.starts})");
        // the host's F5 still opens it at once
        var w = F6Loop("bad", true, 0).w;
        var host = w.B.Farm(w.Look, JudgeWhy.HostAgain, w.Now, "F5 host");
        Program.Check(host == JudgeTrig.Queued || host == JudgeTrig.Later, $"FARMPLAN F6 rest (꼭 1): the host's F5 is not held by the rest ({host})");
    }

    // review-b10-fix 좋음 5: the host's F5 refused by the 4 an hour leaves the failed judgement's seeds held (F1 does not call them
    // once the hour frees up); a started F5 opens them
    static void HostRefused()
    {
        var w = new BasePlanFlowTests.W("llm");
        var r = FarmRec();
        var kinds = new List<string> { "CarrockSeed" };
        string[] more = { "SunSeed", "GlowSeed", "IceSeed" };   // not in the harness's facts (HeartBerry · Carrock)
        int failedN = 0;
        for (int i = 0; i < 4; i++)
        {
            if (i > 0) { kinds.Add(more[i - 1]); w.Pass(16 * 60_000); }
            var t = w.B.FarmLook(r, w.Look, SeenOf(kinds.ToArray()), w.Now);
            var d = BasePlanFlowTests.Judge(w, "not json", "not json");
            if ((t == JudgeTrig.Queued || t == JudgeTrig.Later) && d.Act == JudgeAct.StandIn) { w.B.Done(w.Set, d, w.Look, w.Unix); failedN++; }
        }
        w.Pass(2 * 60_000);
        var host = w.B.Farm(w.Look, JudgeWhy.HostAgain, w.Now, "F5 host");
        bool kept = !w.Logged("the host asks again");
        w.Pass(16 * 60_000);
        var auto = w.B.FarmLook(r, w.Look, SeenOf("CarrockSeed", "HeartBerrySeed"), w.Now);   // the failed judgements' facts (the harness's)
        Program.Check(failedN == 4 && host == JudgeTrig.Limited && kept && auto == null && w.F.Jobs.Count == 0,
            $"FARMPLAN fail (review-b10-fix 좋음 5): the host's F5 refused by the 4 an hour ({host}) keeps the seeds held — F1 calls them no more ({failedN} {kept} {auto})");
    }

    // review-b10-fix 좋음 3: the last look's blocks are of the recorded value they were seen with — a new record (Blocks 2) after 10
    // were seen, then 5: the stuck is released (5 > 2, not compared with the old 10)
    static void StaleLast()
    {
        var w = new BasePlanFlowTests.W("llm");
        var r = FarmRec(); r.Farm = new BasePlanFarm(); var c = new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 6, Short = 4, Blocks = 1 }; r.Farm.Crops.Add(c);
        r.Signals.Add(new BasePlanSignal { Key = SignalNow.FarmKey, Tries = 2, Stuck = true });
        int blocks = 10;
        var s = SeenOf("HeartBerrySeed"); s.BlocksFor = seed => blocks;
        w.B.FarmLook(r, w.Look, s, w.Now);
        bool first = !r.Signal("farm").Stuck;
        w.F.Bump(AIBasePlanFlow.FarmPlan.Name, "base", "test: ended");
        c.Blocks = 2; blocks = 2; w.Pass(10_000); w.B.FarmLook(r, w.Look, s, w.Now);
        r.Signal("farm").Stuck = true;
        blocks = 5; w.Pass(10_000); w.B.FarmLook(r, w.Look, s, w.Now);
        Program.Check(first && !r.Signal("farm").Stuck, $"FARMPLAN F6 (review-b10-fix 좋음 3): after a new record (Blocks 2) the rise 2 → 5 releases the stuck (not held by the old 10) ({first})");
    }

    // review-b10 좋음 7: the seeds are read (the Func called) only past the cheap checks
    static void LazySeen()
    {
        var w = new BasePlanFlowTests.W("llm");
        int calls = 0;
        Func<FarmSeen> f = () => { calls++; return SeenOf("HeartBerrySeed"); };
        var noZone = new BasePlanRecord { BaseX = 0, BaseY = 0 };
        var off = new BasePlanLook { On = false, BaseId = "base" };
        var noRange = new BasePlanLook { On = true, BaseId = "base", AreaOn = true };
        w.B.FarmLook(noZone, noRange, f, w.Now); w.B.FarmLook(FarmRec(), off, f, w.Now); w.B.FarmLook(null, w.Look, f, w.Now);
        int cheap = calls;
        var r = FarmRec();
        var t = w.B.FarmLook(r, w.Look, f, w.Now);
        int one = calls;
        w.B.FarmLook(r, w.Look, f, w.Now);   // its farm_plan is open now
        Program.Check(cheap == 0 && one == 1 && calls == 1 && (t == JudgeTrig.Queued || t == JudgeTrig.Later),
            $"FARMPLAN look (좋음 7): range unready before first field, the switch off, no record, a farm_plan open — the bags and chests are not read ({cheap} {one} {calls})");
    }

    // 5.2's fact line with the grounds, the base_plan's farm lines, the report — fixed words
    static void FitLines()
    {
        var f = FitOf();
        var s = new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 9, Chest = 5, GrowSec = 600, Raw = "배고픔 +8", Planted = 1 };
        AIFarmPlanFacts.Fill(s, f);
        var n = new FarmSeedFact { Seed = "NoneSeed", Bag = 2 };
        AIFarmPlanFacts.Fill(n, f);
        var u = new FarmSeedFact { Seed = "HeartBerrySeed", Bag = 1 };
        AIFarmPlanFacts.Fill(u, new FarmFit());
        Program.Check(AIFarmPlanRules.Line(s) == "HeartBerrySeed ×14(가방 9, 상자 5) → HeartBerry, 자람 약 600초, 날로: 배고픔 +8 / 심는 바닥: 일군 Dirt / 밭 구역에 맞는 바닥 6칸, 블록으로 바꿀 수 있는 칸 2(가진 블록 기준) / 지금 심은 칸 1"
                      && AIFarmPlanRules.Line(n) == "NoneSeed ×2(가방 2, 상자 0) → ?, 자람 시간 모름, 날로: 효과 모름 / 심는 바닥: 괭이로 일굴 수 있는 바닥 없음 / 밭 구역에 맞는 바닥 0칸, 블록으로 바꿀 수 있는 칸 0(가진 블록 기준) / 지금 심은 칸 0"
                      && AIFarmPlanRules.Line(u) == "HeartBerrySeed ×1(가방 1, 상자 0) → ?, 자람 시간 모름, 날로: 효과 모름 / 지금 심은 칸 0",
            "FARMPLAN text (B10): the seed line with its grounds and the zone's tiles of them (5.2), a seed with no hoeable ground said so, grounds not known left out");
        var farm = new BasePlanFarm { Total = 13 };
        farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 10 }); farm.Crops[0].Ground.Add("DugDirt");
        farm.Crops.Add(new BasePlanCrop { Seed = "RockSeed", Tiles = 3 });
        farm.Crops.Add(new BasePlanCrop { Seed = "SunSeed", Tiles = 0, Short = 5, Blocks = 0 });
        farm.KeepSeeds.Add("BombPepperSeed");
        Program.Check(AIFarmPlanFacts.PlanLines(farm).SequenceEqual(new[] { "밭 계획 합계 13칸: HeartBerrySeed 10칸(심는 바닥 DugDirt), RockSeed 3칸" }) && AIFarmPlanFacts.PlanLines(null).Count == 0
                      && AIFarmPlanFacts.Report(farm) == "밭 계획 13칸: HeartBerrySeed 10칸, RockSeed 3칸, SunSeed 0칸(바닥 블록이 없어 5칸 줄임) · 상자에 남길 씨앗 BombPepperSeed" && AIFarmPlanFacts.Report(null) == "",
            "FARMPLAN text (B10): the base_plan's farm line (the total, each crop's tiles and ground; a crop cut to 0 left out) and the one-line report (a cut said, the seeds kept)");
        var m = AIBasePlanFlow.MapOf(new FarmPlanInput { FarmRoom = 9 }, f);
        Program.Check(!m.CanJudge && m.Why == "씨앗 없음" && AIBasePlanFlow.MapOf(Input(), f).Payload is FarmPlanJudgeMap jm && jm.Fit == f,
            "FARMPLAN map (B10): facts with no seed are not judged (F1 needs one); the fit goes with the facts to the accept");
    }

    // ApplyFarm: the cut written (total after it), the seen kinds; the record's short · blocks · seen only when set, read back the same
    static void ApplyFit()
    {
        var rec = new BasePlanRecord { BaseX = 0, BaseY = 0 };
        // Heart takes its Dirt x0..x5; Sun stops on the fixable x7 with no Sand block → cut for blocks (blocks 0)
        var warn = AIBasePlanFlow.ApplyFarm(rec, Answer(("HeartBerrySeed", 6), ("SunSeed", 5)), "h", 100, FitOf(), new[] { "HeartBerrySeed", "SunSeed", "BombPepperSeed" });
        var f = rec.Farm;
        Program.Check(f.Total == 6 && f.Crops.Count == 2 && f.Crops[1].Tiles == 0 && f.Crops[1].Short == 5 && f.Crops[1].Blocks == 0 && f.Crops[0].Blocks == -1 && f.Crops[0].Ground.SequenceEqual(new[] { "DugDirt", "WetDirt" })
                      && f.Seen.SequenceEqual(new[] { "HeartBerrySeed", "SunSeed", "BombPepperSeed" }) && warn.Count == 1 && warn[0].StartsWith("SunSeed:"),
            "FARMPLAN apply (B10): the crops after the fit (the total of their tiles), the cut crop's short and blocks, the kinds the judge saw, the warnings back");
        var set = new AIBasePlanSet(); set.Put(rec);
        string t = set.Write();
        var s2 = AIBasePlanSet.TryRead(t, out var read) == AIBasePlanSet.ReadResult.Ok ? read : null;
        var back = s2?.Find("base")?.Farm;
        var plain = new AIBasePlanSet(); var r0 = new BasePlanRecord(); AIBasePlanFlow.ApplyFarm(r0, Answer(("HeartBerrySeed", 4)), "h", 1); plain.Put(r0);
        string t0 = plain.Write();
        Program.Check(t.Contains("{\"seed\":\"SunSeed\",\"tiles\":0,\"why\":\"w\",\"ground\":[\"DugSand\"],\"short\":5,\"blocks\":0}") && t.Contains("\"seen\":[\"HeartBerrySeed\",\"SunSeed\",\"BombPepperSeed\"]")
                      && back != null && back.Crops[1].Short == 5 && back.Crops[1].Blocks == 0 && back.Crops[0].Short == 0 && back.Crops[0].Blocks == -1 && back.Seen.Count == 3 && s2.Write() == t
                      && !t0.Contains("\"short\"") && !t0.Contains("\"blocks\"") && !t0.Contains("\"seen\""),
            "FARMPLAN record (B10): short · blocks only on a cut crop and seen only when there is one (an older file writes the same), read back the same");
    }

    // 4.2 F1 · F2 · F6 (FarmLook) and F5 (Farm, HostAgain)
    static void Triggers()
    {
        BasePlanRecord Rec(bool farmZone = true)
        {
            var r = new BasePlanRecord { BaseX = 0, BaseY = 0 };
            var z = new BasePlanZone { Id = farmZone ? "farm1" : "craft", Kind = farmZone ? "farm" : "craft" }; z.Rects.Add((0, 0, 3, 3)); r.Zones.Add(z);
            return r;
        }
        FarmSeen Seen(params string[] seeds) { var s = new FarmSeen(); s.Seeds.AddRange(seeds); return s; }
        var w = new BasePlanFlowTests.W("llm");
        var off = new BasePlanLook { On = false, BaseId = "base" };
        var away = new BasePlanLook { On = true, BaseId = "base", X = 5, Y = 0 };
        Program.Check(w.B.FarmLook(Rec(false), w.Look, Seen(), w.Now) == null && w.B.FarmLook(Rec(), off, Seen("HeartBerrySeed"), w.Now) == null
                      && w.B.FarmLook(Rec(), away, Seen("HeartBerrySeed"), w.Now) == null && w.B.FarmLook(null, w.Look, Seen("HeartBerrySeed"), w.Now) == null
                      && w.B.FarmLook(Rec(), w.Look, Seen(), w.Now) == null && w.F.Jobs.Count == 0,
            "FARMPLAN F1 (4.2): nothing without demand, with the switch off, a record of another base point, no record, or no seed");
        var r1 = Rec();
        var f1 = w.B.FarmLook(r1, w.Look, Seen("HeartBerrySeed"), w.Now);
        var again = w.B.FarmLook(r1, w.Look, Seen("HeartBerrySeed", "SunSeed"), w.Now);
        Program.Check((f1 == JudgeTrig.Queued || f1 == JudgeTrig.Later) && again == null && w.F.Jobs.Any(j => j.Kind == AIBasePlanFlow.FarmPlan && j.Why == JudgeWhy.First) && w.Logged("F1 seeds 1 kind(s)"),
            $"FARMPLAN F1: a design with a farm zone, no farm plan and a seed → farm_plan First ({f1}); none while it is open");
        var w2 = new BasePlanFlowTests.W("llm");
        var r2 = Rec(); r2.Farm = new BasePlanFarm(); r2.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 4 }); r2.Farm.KeepSeeds.Add("BombPepperSeed"); r2.Farm.Seen.Add("RockSeed");
        var known = w2.B.FarmLook(r2, w2.Look, Seen("BombPepperSeed", "HeartBerrySeed", "RockSeed"), w2.Now);
        var f2 = w2.B.FarmLook(r2, w2.Look, Seen("BombPepperSeed", "HeartBerrySeed", "RockSeed", "SunSeed"), w2.Now);
        Program.Check(known == null && (f2 == JudgeTrig.Queued || f2 == JudgeTrig.Later) && w2.F.Jobs.Any(j => j.Kind == AIBasePlanFlow.FarmPlan && j.Why == JudgeWhy.Changed) && w2.Logged("F2 new seed SunSeed"),
            $"FARMPLAN F2 (review-b0-b6 좋음 5): a kind in crops, keep_seeds or the kinds the judge saw calls nothing; a new kind → farm_plan Changed ({f2})");
        var w3 = new BasePlanFlowTests.W("llm");
        var r3 = Rec(); r3.Farm = new BasePlanFarm(); r3.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 6, Short = 4, Blocks = 1 });
        r3.Signals.Add(new BasePlanSignal { Key = SignalNow.FarmKey, Tries = 2, Stuck = true }); r3.Signals.Add(new BasePlanSignal { Key = "slot:station2x2", Tries = 2, Stuck = true });
        int blocks = 1;
        var s3 = Seen("HeartBerrySeed"); s3.BlocksFor = seed => seed == "HeartBerrySeed" ? blocks : 0;
        var same = w3.B.FarmLook(r3, w3.Look, s3, w3.Now);
        blocks = 3;
        var f6 = w3.B.FarmLook(r3, w3.Look, s3, w3.Now);
        Program.Check(same == null && (f6 == JudgeTrig.Queued || f6 == JudgeTrig.Later) && w3.Logged("F6 ground blocks HeartBerrySeed 1→3") && !r3.Signal("farm").Stuck && r3.Signal("slot:station2x2").Stuck && w3.B.TakeChanged()
                      && w3.B.FarmLook(r3, w3.Look, new FarmSeen { }, w3.Now) == null,
            $"FARMPLAN F6 (4.2 · 4.3): more blocks of a cut crop's ground than when judged → farm_plan Changed and the farm key's stuck released (the record to save); the same blocks → nothing ({f6})");
        var w4 = new BasePlanFlowTests.W("llm");
        var f5 = w4.B.Farm(w4.Look, JudgeWhy.HostAgain, w4.Now, "F5 host");
        Program.Check((f5 == JudgeTrig.Queued || f5 == JudgeTrig.Later) && w4.F.Jobs.Any(j => j.Kind == AIBasePlanFlow.FarmPlan && j.Why == JudgeWhy.HostAgain),
            "FARMPLAN F5 (4.2): the host's '/ai base 밭 다시' → farm_plan HostAgain");
    }

    static void FirstField()
    {
        var w = new BasePlanFlowTests.W("llm");
        var starter = new BasePlanRecord { BaseId = "base", Source = "code" };
        var craft = new BasePlanZone { Id = "craft", Kind = "craft" }; craft.Rects.Add((-9, 2, -2, 7)); starter.Zones.Add(craft);
        var store = new BasePlanZone { Id = "store", Kind = "store" }; store.Rects.Add((2, 2, 9, 7)); starter.Zones.Add(store);
        var path = new BasePlanZone { Id = "path1", Kind = "path" }; path.Rects.Add((-10, 0, 10, 1)); starter.Zones.Add(path);
        w.Set.Put(starter); w.In.Previous = starter; w.In.ForMainBase = true;
        var seeds = SeenOf("HeartBerrySeed");
        var want = w.B.FarmLook(starter, w.Look, seeds, w.Now);
        var repeat = w.B.FarmLook(starter, w.Look, seeds, w.Now);
        var host = w.B.FirstFarmHost(starter, w.Look, w.Now, w.Unix);
        Program.Check(want == JudgeTrig.Queued && repeat == null && host == JudgeTrig.Merged && w.F.Jobs.Count == 1
                      && w.F.Jobs[0].Kind == AIBasePlanFlow.BasePlan && !w.F.Jobs[0].More && w.B.SignalOf("base") == SignalNow.FirstFarmKey,
            "FARMPLAN starter: seeds queue one base_plan for the first field, and auto/host requests during it do not queue another");
        // 3판 2.7: keep:true is the design before as it is — the first field comes as the whole design with the farm added
        var verdict = BasePlanFlowTests.Judge(w, "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-9,2,-2,7]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[2,2,9,7]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[-10,0,10,1]]},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-5,-4,-5,-4]]}],\"slots\":[],\"digs\":[],\"keep\":false,\"why\":\"open soil\"}");
        var rec = w.B.Done(w.Set, verdict, w.Look, w.Unix);
        var next = w.B.FarmLook(rec, w.Look, () => seeds, w.Now, () => true, w.Unix);
        Program.Check(verdict.Act == JudgeAct.Accept && rec?.Zones.Count == 4 && rec.Signal(SignalNow.FirstFarmKey) == null
                      && next == JudgeTrig.Queued && w.F.Jobs.Count == 1 && w.F.Jobs[0].Kind == AIBasePlanFlow.FarmPlan,
            $"FARMPLAN starter: accepted one-tile field keeps the workshop, then queues normal crop planning ({verdict.Act} {verdict.Why}, {next})");

        var intent = new BasePlanFlowTests.W("llm");
        var empty = new BasePlanRecord();
        Program.Check(intent.B.FarmLook(empty, intent.Look, new FarmSeen { WantsField = true }, intent.Now) == JudgeTrig.Queued
                      && intent.F.Jobs.Single().Kind == AIBasePlanFlow.BasePlan,
            "FARMPLAN starter: a farming goal can request the first field before seeds arrive");
    }

    static void FirstFieldWait()
    {
        var w = new BasePlanFlowTests.W("llm");
        var rec = new BasePlanRecord(); w.Set.Put(rec);
        var baseJob = w.B.Host(rec, w.Look, w.Now);
        var host = w.B.FirstFarmHost(rec, w.Look, w.Now, w.Unix);
        Program.Check(baseJob == JudgeTrig.Queued && host == JudgeTrig.Merged && w.F.Jobs.Count == 1 && !w.F.Jobs[0].More,
            "FARMPLAN starter host: waits behind an unrelated base design without adding an untyped extra request");
        var unrelated = BasePlanFlowTests.Judge(w, "bad");
        w.B.Done(w.Set, unrelated, w.Look, w.Unix);
        var follow = w.B.FarmLook(rec, w.Look, new FarmSeen(), w.Now);
        Program.Check(follow == JudgeTrig.Later && w.B.SignalOf("base") == SignalNow.FirstFarmKey && w.F.Jobs[0].NotBefore > w.Now,
            $"FARMPLAN starter host: proceeds without seeds after the earlier design, with the ordinary host gap ({follow})");

        var x = new BasePlanFlowTests.W("llm");
        var field = FarmRec(); x.Set.Put(field);
        var first = new BasePlanSignal { Key = SignalNow.FirstFarmKey, Judged = true, Wait = "d1", Tries = 1 };
        field.Signals.Add(first);
        var dig = new BasePlanDig { Id = "d1", State = BasePlanDig.Doing }; field.Digs.Add(dig);
        var seen = SeenOf("HeartBerrySeed");
        int reads = 0;
        var waiting = x.B.FarmLook(field, x.Look, () => seen, x.Now, () => { reads++; return false; });
        dig.State = BasePlanDig.Stopped; dig.StopWhy = BasePlanDig.AllSkipped;
        var stuck = x.B.FarmLook(field, x.Look, () => seen, x.Now, () => false);
        var held = x.B.FarmLook(field, x.Look, () => seen, x.Now + AIBasePlanFlow.AutoGapMs, () => false);
        Program.Check(waiting == null && reads == 0 && stuck == null && held == null && first.Stuck && x.F.Jobs.Count == 0,
            "FARMPLAN starter: open excavation defers crops; a failed excavation with no open soil counts once and a stuck request stays held");
        var retry = x.B.FirstFarmHost(field, x.Look, x.Now, x.Unix);
        Program.Check(retry == JudgeTrig.Queued && !first.Stuck && first.Tries == 0 && x.F.Jobs.Single().Kind == AIBasePlanFlow.BasePlan,
            "FARMPLAN starter: explicit host retry releases only the first-field failure and requests the base design again");

        var y = new BasePlanFlowTests.W("llm");
        var dugField = FarmRec();
        dugField.Signals.Add(new BasePlanSignal { Key = SignalNow.FirstFarmKey, Judged = true, Wait = "d1" });
        dugField.Digs.Add(new BasePlanDig { Id = "d1", State = BasePlanDig.Done });
        Program.Check(y.B.FarmLook(dugField, y.Look, () => seen, y.Now, () => null) == null
                      && y.B.FarmLook(dugField, y.Look, () => seen, y.Now, () => true) == JudgeTrig.Queued
                      && y.F.Jobs.Single().Kind == AIBasePlanFlow.FarmPlan,
            "FARMPLAN starter: after excavation, unread soil waits and confirmed available soil starts the crop plan");

        var ordinary = FarmRec();
        var ordinaryPlot = ordinary.Zones.Find(z => z.Kind == "farm").Rects[0];
        var ordinaryDig = new BasePlanDig { Id = "d2", State = BasePlanDig.Planned };
        ordinaryDig.Todo.Add((ordinaryPlot.y1, ordinaryPlot.x1, ordinaryPlot.x1));
        ordinary.Digs.Add(ordinaryDig);
        bool? blocked = AIBasePlanFlow.FirstFarmReady(ordinary, () => false);
        ordinaryDig.State = BasePlanDig.Done;
        Program.Check(blocked == null && AIBasePlanFlow.FirstFarmReady(ordinary, () => true) == true,
            "FARMPLAN a first field proposed by an ordinary layout waits for its excavation even without a farm signal");
    }

    // the accept through the runner: the kinds of the facts become the plan's seen (F2 does not call again for one left out)
    static void FarmDone()
    {
        var w = new BasePlanFlowTests.W("llm");
        w.Set.Put(new BasePlanRecord { BaseX = 0, BaseY = 0 });
        w.B.Farm(w.Look, JudgeWhy.First, w.Now, "F1 test");
        var d = BasePlanFlowTests.Judge(w, "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":20,\"why\":\"체력\"}],\"keep_seeds\":[],\"why\":\"t\"}");
        var r = w.B.Done(w.Set, d, w.Look, w.Unix);
        Program.Check(r?.Farm != null && r.Farm.Total == 20 && r.Farm.Seen.SequenceEqual(new[] { "HeartBerrySeed", "CarrockSeed" }) && AIFarmPlanFacts.NewSeeds(r.Farm, new[] { "CarrockSeed", "HeartBerrySeed" }).Count == 0
                      && w.Logged("farm plan #") && w.Logged("(grounds not known: as answered)"),
            "FARMPLAN accept (B10): the facts' seed kinds kept as seen — CarrockSeed, left out of both lists, calls F2 no more; no fit → as answered (logged)");
    }

    static FarmPlanInput Input()
    {
        var f = new FarmPlanInput { Members = 3, FarmRoom = 40 };
        f.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 9, Chest = 5, GrowSec = 600, Raw = "배고픔 +8, 체력 +20", Grounds = "일군 Dirt", GroundOk = 28, GroundFix = 10, Planted = 4 });
        f.Seeds.Add(new FarmSeedFact { Seed = "CarrockSeed", Crop = "Carrock", Bag = 3, Chest = 12 });
        f.Seeds.Add(new FarmSeedFact { Seed = "BombPepperSeed", Crop = "BombPepper", Bag = 4 });
        return f;
    }

    static void Rules()
    {
        var f = Input();
        var v = AIFarmPlanRules.Check(f, "```json\n{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":16,\"why\":\"체력\"},{\"seed\":\"Nope\",\"tiles\":3},{\"seed\":\"CarrockSeed\",\"tiles\":0},{\"seed\":\"CarrockSeed\",\"tiles\":201},{\"seed\":\"HeartBerrySeed\",\"tiles\":4},{\"seed\":\"CarrockSeed\",\"tiles\":12.5}],\"keep_seeds\":[\"BombPepperSeed\",\"HeartBerrySeed\",\"Nope\"],\"why\":\"t\"}\n```");
        Program.Check(v.Result == FarmPlanVerdict.Kind.Accept && v.Crops.Count == 1 && v.Crops[0] == ("HeartBerrySeed", 16, "체력") && v.Total == 16 && v.KeepSeeds.SequenceEqual(new[] { "BombPepperSeed" })
                      && v.Warnings.Exists(w => w.Contains("모르는 씨앗 'Nope'")) && v.Warnings.Count(w => w.Contains("1~200 정수가 아님")) == 3 && v.Warnings.Exists(w => w.Contains("같은 씨앗이 또 나옴"))
                      && v.Warnings.Exists(w => w.Contains("keep_seeds 'HeartBerrySeed' 버림: crops에 있음")),
            $"FARMPLAN check: an unknown seed, tiles 0 / 201 / 12.5, a seed twice dropped (each said); keep_seeds known and not in crops — {string.Join(" | ", v.Warnings)}");
        var over = AIFarmPlanRules.Check(f, "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":200},{\"seed\":\"CarrockSeed\",\"tiles\":200},{\"seed\":\"BombPepperSeed\",\"tiles\":1}]}");
        var over2 = AIFarmPlanRules.Check(f, "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":200},{\"seed\":\"CarrockSeed\",\"tiles\":200},{\"seed\":\"BombPepperSeed\",\"tiles\":1}]}", 2);
        var none = AIFarmPlanRules.Check(f, "{\"crops\":[{\"seed\":\"Nope\",\"tiles\":3}]}");
        var bad = AIFarmPlanRules.Check(f, "심을 것: 하트베리");
        var noCrops = AIFarmPlanRules.Check(f, "{\"plan\":[]}");
        Program.Check(over.Result == FarmPlanVerdict.Kind.AskAgain && over.Error == "합계 401칸 > 400" && over.RetryNote.Contains("합계 401칸 > 400") && over2.Result == FarmPlanVerdict.Kind.None
                      && none.Result == FarmPlanVerdict.Kind.AskAgain && none.Error == "쓸 수 있는 작물이 없음" && bad.Result == FarmPlanVerdict.Kind.AskAgain && bad.Error == "JSON 객체가 아님" && noCrops.Error.StartsWith("crops 칸"),
            "FARMPLAN check: a total over 400, no crop left, no JSON, no crops field → ask again with why; the second time None");
    }

    static void Text()
    {
        var f = Input();
        string p = AIFarmPlanRules.Prompt(f);
        Program.Check(p.Contains("모든 씨앗을 다 심지 말 것") && p.Contains("합계가 밭 구역 자리보다 커도 된다") && p.Contains("밭 구역 자리 40칸") && p.Contains("답은 JSON 하나만")
                      && p.Contains("HeartBerrySeed ×14(가방 9, 상자 5) → HeartBerry, 자람 약 600초, 날로: 배고픔 +8, 체력 +20 / 심는 바닥: 일군 Dirt / 밭 구역에 맞는 바닥 28칸, 블록으로 바꿀 수 있는 칸 10(가진 블록 기준) / 지금 심은 칸 4")
                      && p.Contains("CarrockSeed ×15(가방 3, 상자 12) → Carrock, 자람 시간 모름, 날로: 효과 모름 / 지금 심은 칸 0"),
            "FARMPLAN text: the instructions of 5.2, the room, one line per seed in 5.2's form (unknown parts said so)");
        string h = AIFarmPlanRules.InputHash(f); f.Seeds[0].Bag++;
        Program.Check(h.Length == 16 && h != AIFarmPlanRules.InputHash(f) && AIFarmPlanRules.PromptRev == 1, "FARMPLAN text: the input hash changes with the facts; prompt rev 1");
    }

    static string B6 => Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "baseplan", "b6");

    static void ToolCases()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "b6-cases-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        var save = Console.Out; Console.SetOut(TextWriter.Null);
        try { BasePlanTool.MakeCases(tmp); } finally { Console.SetOut(save); }
        var diff = new List<string>();
        foreach (var c in new[] { "syn-room", "syn-narrow1", "syn-narrow2" })
            foreach (var f in new[] { "area-input.json", "case.json" })
            {
                string a = File.ReadAllText(Path.Combine(tmp, c, f)).Replace("\r\n", "\n"), b = File.Exists(Path.Combine(B6, c, f)) ? File.ReadAllText(Path.Combine(B6, c, f)).Replace("\r\n", "\n") : null;
                if (a != b) diff.Add($"{c}/{f}");
            }
        try { Directory.Delete(tmp, true); } catch { }
        Program.Check(diff.Count == 0, "FARMPLAN tool: the synthetic B6 cases in fixtures/baseplan/b6 are what --base-plan-make-cases writes — " + string.Join(", ", diff));
        var preps = new List<string>();
        save = Console.Out; Console.SetOut(TextWriter.Null);
        try
        {
            foreach (var d in Directory.GetDirectories(B6).OrderBy(x => x, StringComparer.Ordinal))
            {
                string o = Path.Combine(Path.GetTempPath(), "b6-prep-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                BasePlanTool.Prep(d, o);
                string p = File.ReadAllText(Path.Combine(o, "prompt.txt"));
                preps.Add($"{Path.GetFileName(d)}:{p.Length}:{(p.Contains("[답 형식] JSON 하나로 쓴다.") || p.Contains("답은 JSON 하나만") ? "ok" : "no")}");
                try { Directory.Delete(o, true); } catch { }
            }
        }
        finally { Console.SetOut(save); }
        Program.Check(preps.Count == 7 && preps.All(p => p.EndsWith(":ok")) && preps.All(p => int.Parse(p.Split(':')[1]) < 12000),
            "FARMPLAN tool: all 7 B6 cases prep (the prompt under 12000 chars, the answer shape in it) — " + string.Join(", ", preps));
    }

    static System.Collections.Generic.Dictionary<string, object> CheckRaw(string caseName, string raw, int asked = 1)
    {
        string o = Path.Combine(Path.GetTempPath(), "b6-check-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(o);
        File.WriteAllText(Path.Combine(o, "raw.txt"), raw);
        var save = Console.Out; Console.SetOut(TextWriter.Null);
        try { BasePlanTool.CheckOne(Path.Combine(B6, caseName), Path.Combine(o, "raw.txt"), asked, o); } finally { Console.SetOut(save); }
        var v = ExpJson.Parse(File.ReadAllText(Path.Combine(o, "verdict.json"))) as System.Collections.Generic.Dictionary<string, object>;
        v["__picture"] = File.Exists(Path.Combine(o, "picture.txt")) ? File.ReadAllText(Path.Combine(o, "picture.txt")) : "";
        v["__retry"] = File.Exists(Path.Combine(o, "retry-prompt.txt")) ? File.ReadAllText(Path.Combine(o, "retry-prompt.txt")) : "";
        try { Directory.Delete(o, true); } catch { }
        return v;
    }

    static void ToolCheck()
    {
        // syn-narrow1: the room x -3..3, y -3..2; a farm dug south (y -8..-4) and named in its rects too
        string good = "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-3,0,-1,2]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[2,1,3,2]]},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-3,-3,3,-2],[-3,-8,3,-4]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[0,-1,0,2]]}],\"slots\":[],\"digs\":[{\"for\":\"farm1\",\"rects\":[[-3,-8,3,-4]]}],\"keep\":false,\"why\":\"t\"}";
        var v = CheckRaw("syn-narrow1", good);
        Program.Check(ExpJson.GetS(v, "result") == "Accept" && ExpJson.GetI(v, "dig_tiles") == 35 && ExpJson.GetI(v, "farm_room") >= 20 && v["farm_ok"] is bool fo && fo && v["path_ok"] is bool po && po
                      && v["strict"] is bool st && st && v["overlay"] is bool ov && !ov && ExpJson.GetS(v, "farm_room_rule") == "marks .dg, dig tiles all" && ((string)v["__picture"]).Contains("칸 덧사실(레일·일군 땅·작물·괭이 못 씀): 없음")
                      && ((string)v["__picture"]).Contains("[검사 뒤 채운 자리]") && ((string)v["__picture"]).Contains("FFFFFFF") && ((string)v["__picture"]).Contains("길 이어짐"),
            "FARMPLAN tool: a narrow-room answer with digs → Accept, 35 dig tiles, farm room ≥ the plan (. d g, as the mod's hoe rule), the path walked again, strict pass; no overlay said in the verdict and the picture");
        var noDig = CheckRaw("syn-narrow1", "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-3,0,-1,2]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[2,1,3,2]]},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-3,-3,3,-2]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[0,-1,0,2]]}],\"slots\":[],\"digs\":[],\"keep\":false,\"why\":\"t\"}");
        Program.Check(ExpJson.GetS(noDig, "result") == "Accept" && noDig["strict"] is bool ns && !ns && noDig["farm_ok"] is bool nf && !nf,
            "FARMPLAN tool (HEAD B6 통과 정의): an Accept with no digs where the case needs them and too little farm room is not a strict pass");
        // the same answer shifted one tile east: the coordinate score names the shift
        string shifted = "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-2,0,0,2]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[3,1,4,2]]},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-2,-3,4,-2]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[1,-1,1,2]]}],\"slots\":[],\"digs\":[],\"keep\":false,\"why\":\"t\"}";
        var s = CheckRaw("syn-narrow1", shifted);
        var rects = (List<object>)s["rects"];
        var farm = rects.OfType<Dictionary<string, object>>().First(r => ExpJson.GetS(r, "kind") == "farm");
        var best = (List<object>)farm["best"];
        Program.Check((bool)farm["miscount"] && (double)best[0] == -1 && (double)best[1] == 0 && ExpJson.GetI(farm, "bad") == 2 && ((List<object>)farm["over"]).OfType<string>().Contains("x2+1"),
            $"FARMPLAN tool: a farm rect one tile too far east → miscount, best shift (-1,0), 2 bad tiles, overshoot x2+1 — {ExpJson.GetD(farm, "fit")} → {ExpJson.GetD(farm, "best_fit")}");
        // a bad answer: AskAgain with the retry prompt; asked twice → None
        var a = CheckRaw("syn-narrow1", "모르겠다");
        var b = CheckRaw("syn-narrow1", "모르겠다", 2);
        Program.Check(ExpJson.GetS(a, "result") == "AskAgain" && ((string)a["__retry"]).Contains("[앞 답을 읽지 못함: JSON 객체가 아님] [답 형식]대로 JSON 하나만 쓴다.") && ExpJson.GetS(b, "result") == "None" && (string)b["__retry"] == "",
            "FARMPLAN tool: no JSON → AskAgain and a retry prompt (Prompt + RetryNote); the second time None, no retry prompt");
        // the widen case: an answer that keeps nothing of the plan before → keep_lost counted
        var w = CheckRaw("s2-widen", "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[3,3,6,4]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[4,-4,10,-3]]},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-1,12,9,13]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[-5,-2,10,-2]]}],\"slots\":[],\"digs\":[],\"keep\":true,\"why\":\"t\"}", 2);
        // 3판 2.7 (J9): keep:true is the design before as it is — the answer's smaller zones are not used, nothing of the plan before lost
        Program.Check(ExpJson.GetI(w, "keep_lost", -1) == 0 && ExpJson.GetS(w, "result") == "Accept", $"FARMPLAN tool (3판 keep): a keep:true answer with smaller zones keeps the design before → keep_lost {ExpJson.GetI(w, "keep_lost", -1)} ({ExpJson.GetS(w, "keep_why")})");
    }
}
