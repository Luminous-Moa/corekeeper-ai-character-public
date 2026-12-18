using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// The interaction record (Core/AIActFact.cs, AIExpCore.cs ExpRecorder.Act / ActOk / GoalStart mode·where, Core/AIFarmPlotOrder.cs
// EmptyIsFail, Core/AIFailureReport.cs TileFailures.GroundOf / Added): the act event's shape, the per-run sums, which empty farm steps
// are failures, the range failure kept to the step's own range, the farm failure words with the ground, and the game-side hooks
// pinned by their source text.
public static class ActLogTests
{
    static Dictionary<string, object> P(string line) => ExpJson.Parse(line) as Dictionary<string, object>;

    public static void Run()
    {
        EmptyFail(); RangeCut(); Fact(); Facility(); Sums(); Failures();
        string dir = Path.Combine(Path.GetTempPath(), "actlog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try { Recorder(dir); Held(dir); RecoverSums(dir); FacilityNoPathRestoreAndBooks(dir); }
        finally { try { Directory.Delete(dir, true); } catch { } }
        Rules();
        Pins();
    }

    // which empty farm step codes are failures
    static void EmptyFail()
    {
        Program.Check(!AIFarmPlotOrder.EmptyIsFail("0", 0) && AIFarmPlotOrder.EmptyIsFail("0", 3), "ACT1. '0' is a failure only with tiles left out for their ground (cut > 0)");
        Program.Check(!AIFarmPlotOrder.EmptyIsFail("0:unknown", 0) && !AIFarmPlotOrder.EmptyIsFail("0:late", 0) && !AIFarmPlotOrder.EmptyIsFail("full", 0)
            && !AIFarmPlotOrder.EmptyIsFail("0:unknown", 2) && !AIFarmPlotOrder.EmptyIsFail("full", 2), "ACT2. nothing to do now (0:unknown, 0:late) and a full can are no failure");
        Program.Check(new[] { "noplot", "tool", "nocan", "nowater", "noway", "away" }.All(c => AIFarmPlotOrder.EmptyIsFail(c, 0)), "ACT3. a step that cannot be done (noplot tool nocan nowater noway away) is a failure");
    }

    // the range failure's tiles are the step's own range's, not every empty plot in view
    static void RangeCut()
    {
        // the step: plant rect:-18,-5,-12,1 — every empty tile in it planted; in view outside it, Crystal tiles the seed does not grow on
        Func<int, int, bool> rect = (x, y) => x >= -18 && x <= -12 && y >= -5 && y <= 1;
        var leftOut = new List<(int x, int y, string ground)> { (-6, -10, "Crystal"), (-5, -10, "Crystal"), (-7, -10, "Crystal") };
        int n = AIActFact.RangeCut(leftOut, rect, out var cut, out var tiles, out int more);
        Program.Check(n == 0 && cut.Count == 0 && tiles.Count == 0 && more == 0 && !AIFarmPlotOrder.EmptyIsFail("0", n),
            "ACT4. the rect all planted, Crystal tiles only outside it: no tile cut in the step's range, no failure");
        leftOut.Add((-15, -3, "Crystal"));
        n = AIActFact.RangeCut(leftOut, rect, out cut, out tiles, out more);
        Program.Check(n == 1 && tiles.Count == 1 && tiles[0].x == -15 && cut["Crystal"] == 1 && AIFarmPlotOrder.EmptyIsFail("0", n),
            "ACT5. a Crystal tile inside the range: that tile alone is the cut, a failure");
        var many = new List<(int x, int y, string ground)>();
        for (int i = 0; i < 25; i++) many.Add((i, 0, i % 2 == 0 ? "Crystal" : "Stone"));
        n = AIActFact.RangeCut(many, null, out cut, out tiles, out more);
        Program.Check(n == 25 && tiles.Count == AIActFact.MaxCutTiles && more == 5 && cut["Crystal"] == 13 && cut["Stone"] == 12,
            "ACT6. at most MaxCutTiles tiles kept, the rest counted (cut_more); the count per ground covers all");
        var b = AIActFact.Bounds(new List<(int, int, string)> { (-6, -10, "C"), (-4, -9, "C"), (-8, -11, "C") });
        Program.Check(b != null && b[0] == -8 && b[1] == -11 && b[2] == -4 && b[3] == -9 && AIActFact.Bounds(null) == null, "ACT7. the rect shown is the bounds of the failed tiles");
    }

    static void Facility()
    {
        string where = "pot:CookingPot@3,-7";
        var f = AIFacilityAct.Failure(GoalKind.Cook, "put", "HeartBerry#v0", "BombPepper#v1", where, "접근 실패", (42, 3, -7));
        string json = f.ToJson();
        Program.Check(f.Act == "cook.put" && f.TargetName == "CookingPot" && f.Item == "HeartBerry" && f.Why == "접근 실패"
            && json.Contains("\"second\":\"BombPepper\"") && json.Contains("\"tile\":[3,-7]") && json.Contains("\"way_id\":42,\"way_at\":[3,-7]")
            && f.WhyCode == "approach_no_path", "facility identity, ordered ingredients, body and way place");
        foreach (var kind in new[] { GoalKind.Craft, GoalKind.Smelt, GoalKind.Cook })
        {
            var a = AIFacilityAct.Failure(kind, "take", "Output", "Extra", kind == GoalKind.Cook ? where : "station:Table@3,-7", "walk", default);
            Program.Check(a.WhyCode == "approach" && !a.ToJson().Contains("way_id") && !a.ToJson().Contains("second"), "ordinary access " + kind);
        }
        Program.Check(AIFacilityAct.Failure(GoalKind.Craft, "", "Output", "", "hand", "", default) == null
            && AIFacilityAct.Failure(GoalKind.Cook, "wait", "", "", where, "", default) == null, "no facility failure for hand or wait");

        var chestNamed = AIFacilityAct.Failure(GoalKind.Store, "", "", "", "chest:InventoryChest@42,10", "접근 막힘", (51, 42, 10));
        var chestPlus = AIFacilityAct.Failure(GoalKind.Take, "", "CopperOre#v0", "", "chest:+042,010", "접근 막힘", default);
        var chestNeg = AIFacilityAct.Failure(GoalKind.Store, "", "Wood", "", "chest:-12,-5", "접근 막힘", (52, -12, -5));
        Program.Check(chestNamed != null && chestNamed.Act == "store" && chestNamed.Item == "" && chestNamed.Where == "chest:42,10"
            && chestNamed.TargetType == "chest" && chestNamed.TargetName == "chest" && chestNamed.X == 42 && chestNamed.Y == 10
            && chestNamed.WhyCode == "approach_no_path" && chestNamed.ToJson().Contains("\"way_id\":51,\"way_at\":[42,10]"),
            "chest store named normalization with empty item and NoPath identity");
        Program.Check(chestPlus != null && chestPlus.Act == "take" && chestPlus.Item == "CopperOre" && chestPlus.Where == "chest:42,10"
            && chestPlus.WhyCode == "approach" && !chestPlus.ToJson().Contains("way_id"),
            "chest take leading sign/zero normalization without way");
        Program.Check(chestNeg != null && chestNeg.Where == "chest:-12,-5" && chestNeg.X == -12 && chestNeg.Y == -5,
            "chest negative coordinates");
        foreach (string badChest in new[] { "", "base", "base:main", "base:tile:1,2", "area:0,0,32", "base:area:0,0,32", "chest:@1,2", "chest: 1,2" })
            Program.Check(AIFacilityAct.Failure(GoalKind.Store, "", "Wood", "", badChest, "x", default) == null
                && AIFacilityAct.Failure(GoalKind.Take, "", "Wood", "", badChest, "x", default) == null,
                "chest excluded where: " + badChest);

        var mRep = AIFacilityAct.Failure(GoalKind.Maintenance, "repair", "", "", "station:SalvageAndRepairStation@-7,-3", "정비 막힘", (63, -7, -3));
        var mSalv = AIFacilityAct.Failure(GoalKind.Maintenance, "salvage", "CopperMiningPick#v2", "", "station:SalvageAndRepairStation@-7,-3", "정비 막힘", default);
        var mUpg = AIFacilityAct.Failure(GoalKind.Maintenance, "upgrade", "CopperSword", "", "station:UpgradeForge@3,4", "정비 막힘", (64, 3, 4));
        Program.Check(mRep != null && mRep.Act == "maintain.repair" && mRep.Item == "" && mRep.TargetType == "station"
            && mRep.TargetName == "SalvageAndRepairStation" && mRep.Where == "station:SalvageAndRepairStation@-7,-3"
            && mRep.X == -7 && mRep.Y == -3 && mRep.WhyCode == "approach_no_path",
            "maintenance repair empty item and NoPath identity");
        Program.Check(mSalv != null && mSalv.Act == "maintain.salvage" && mSalv.Item == "CopperMiningPick" && mSalv.WhyCode == "approach",
            "maintenance salvage ordinary access");
        Program.Check(mUpg != null && mUpg.Act == "maintain.upgrade" && mUpg.TargetName == "UpgradeForge" && mUpg.X == 3 && mUpg.Y == 4
            && mUpg.WhyCode == "approach_no_path",
            "maintenance upgrade station and NoPath identity");
        Program.Check(AIFacilityAct.Failure(GoalKind.Maintenance, "recover", "CopperSword", "", "station:UpgradeForge@3,4", "x", default) == null
            && AIFacilityAct.Failure(GoalKind.Maintenance, "repair", "", "", "station:SalvageAndRepairStation", "x", default) == null
            && AIFacilityAct.Failure(GoalKind.Maintenance, "upgrade", "CopperSword", "", "station:UpgradeForge", "x", default) == null
            && AIFacilityAct.Failure(GoalKind.Maintenance, "repair", "", "", "station:UpgradeForge@3,4", "x", default) == null
            && AIFacilityAct.Failure(GoalKind.Maintenance, "upgrade", "CopperSword", "", "station:SalvageAndRepairStation@-7,-3", "x", default) == null,
            "maintenance excluded mode, bare station, and mismatched station kind");
        var stage1Empty = AIFacilityAct.Failure(GoalKind.Craft, "", "", "", "station:Table@1,2", "walk", default);
        Program.Check(stage1Empty != null && stage1Empty.Act == "craft" && stage1Empty.Item == "",
            "stage-1 Failure retains existing empty item behavior");
    }

    static void Fact()
    {
        var f = new AIActFact
        {
            Act = "farm.plant", Key = "farm:HeartBerrySeed", Item = "HeartBerrySeed", StepItem = "HeartBerrySeed", TargetType = "area", TargetName = "공용 밭", Where = "farm",
            Rect = new[] { -8, -11, -4, -9 }, HasTile = true, X = -6, Y = -10, Empty = 6, SeedsBag = 20, Cut = new Dictionary<string, int> { { "Crystal", 2 } },
            CutTiles = new List<(int, int, string)> { (-6, -10, "Crystal"), (-5, -10, "Crystal") }, SeedGrounds = new List<string> { "Dirt" }, FixLeft = 0,
            Why = "범위 안 심을 빈 칸 0(\"빈\" 칸 6)", WhyCode = "0",
        };
        string j = f.ToJson();
        var d = P(j);
        var st = ExpJson.GetO(d, "state"); var tg = ExpJson.GetO(d, "target");
        Program.Check(d != null && ExpJson.GetI(d, "v") == 1 && ExpJson.GetS(d, "act") == "farm.plant" && ExpJson.GetS(d, "res") == "fail" && ExpJson.GetS(tg, "where") == "farm"
            && ExpEndExtra.TileOf(d) is int[] t && t[0] == -6 && t[1] == -10 && ExpJson.GetS(d, "why").Contains("\"빈\"") && ExpJson.GetS(d, "why_code") == "0",
            "ACT8. an act event's d: v, act, key, item, res, target, tile (the event's place), why, why_code — " + j);
        Program.Check(st != null && ExpJson.GetI(st, "empty") == 6 && ExpJson.GetO(st, "cut") != null && st.TryGetValue("cut_tiles", out var ct) && (ct as List<object>).Count == 2
            && !st.ContainsKey("tileset") && !st.ContainsKey("cut_more") && !d.ContainsKey("detail") && !d.ContainsKey("me"),
            "ACT9. state carries only what was set (a range: empty, seeds_bag, cut, cut_tiles, seed_grounds, fix_left)");
        var tile = new AIActFact { Act = "farm.plant", Item = "HeartBerrySeed", TargetType = "tile", HasTile = true, X = 1, Y = 2, Tileset = "Crystal", Dug = true, Wet = false, Crop = "", Why = "눌러도 칸 상태가 바뀌지 않음", WhyCode = "no_change" };
        var td = P(tile.ToJson());
        Program.Check(ExpJson.GetS(ExpJson.GetO(td, "state"), "tileset") == "Crystal" && tile.ToJson().Contains("\"state\":{\"tileset\":\"Crystal\",\"dug\":true,\"wet\":false,\"crop\":\"\"}") && ExpJson.GetS(td, "why_code") == "no_change",
            "ACT10. a tile failure's state starts with its ground (tileset), then dug, wet, crop");
        Program.Check(AIActFact.ItemName("HeartBerrySeed#v0") == "HeartBerrySeed" && AIActFact.ItemName(null) == "", "ACT12. item names without the #v tail");
    }

    static void Sums()
    {
        var l = new List<ExpActSum>();
        ExpActSum.AddOk(l, "farm.plant", "HeartBerrySeed#v0", "rect:-18,-5,-12,1", -18, -5, "Dirt");
        ExpActSum.AddOk(l, "farm.plant", "HeartBerrySeed", "rect:-18,-5,-12,1", -18, -5, "Dirt");   // the same tile once
        ExpActSum.AddOk(l, "farm.plant", "HeartBerrySeed", "farm", -6, -10, "Crystal");
        ExpActSum.AddFail(l, "farm.plant", "HeartBerrySeed", "farm");
        Program.Check(l.Count == 2 && l[0].ok == 1 && l[0].tiles.Count == 1 && l[0].tilesets["Dirt"] == 1 && l[1].fail == 1 && ExpActSum.Fails(l) == 1,
            "ACT13. sums by (act, item, where): a where of its own, a tile once, the #v tail taken off");
        for (int i = 0; i < 70; i++) ExpActSum.AddOk(l, "farm.water", "", "farm", i, 1, "Dirt");
        var w = l.First(s => s.act == "farm.water");
        Program.Check(w.ok == 70 && w.tiles.Count == ExpActSum.MaxTiles && w.tilesMore == 6, "ACT14. ok tiles kept up to MaxTiles, the rest counted (tiles_more)");
        ExpActSum.AddOk(l, "farm.groundfix", "", "", 3, 4, "Dirt", "Dirt");
        string j = ExpActSum.ListJson(l);
        var back = ExpActSum.ListFrom(ExpJson.Parse(j));
        Program.Check(back.Count == l.Count && ExpActSum.ListJson(back) == j && j.Contains("\"act\":\"farm.groundfix\",\"item\":\"\",\"where\":\"\",\"ok\":1,\"fail\":0,\"tiles\":[[3,4,\"Dirt\"]]"),
            "ACT15. the sums read back to the same JSON; a ground fix's tile carries its ground — " + (j.Length > 200 ? j.Substring(0, 200) : j));
        var fill = new List<ExpActSum>();
        for (int i = 0; i < 2; i++) ExpActSum.AddOk(fill, "farm.fill", "", "farm", 11, -5, "Water");
        Program.Check(fill.Single().ok == 1 && fill.Single().tiles.Count == 1, "ACT15b. filling twice at the same water tile records one location");
        foreach (string invalid in new[] { null, "null", "\"1\"", "true", "-1", "1.5", "2147483648" })
        {
            string field = invalid == null ? "" : ",\"ok\":" + invalid;
            var sum = ExpActSum.From(P("{\"act\":\"farm.harvest\",\"fail\":2,\"tiles\":[[14,-5]]" + field + "}"));
            Program.Check(sum.ok == -1 && !P(sum.ToJson()).ContainsKey("ok") && sum.fail == 2 && sum.tiles.Count == 1,
                "ACT15c. missing or invalid successes stay unknown without dropping other evidence " + (invalid ?? "(missing)"));
        }
        var zero = ExpActSum.From(P("{\"act\":\"farm.harvest\",\"ok\":0,\"tiles\":[[14,-5]]}"));
        Program.Check(zero.ok == 0 && P(zero.ToJson()).ContainsKey("ok") && zero.tiles.Count == 1 && zero.tilesMore == 0
            && zero.fail < 0 && !P(zero.ToJson()).ContainsKey("fail"), "ACT15d. explicit zero, absent failure count and omitted tile overflow stay distinct");

        ExpRun WithCounts(string value) => ExpRun.From(P("{\"run\":\"a.1\",\"key\":\"farm\",\"acts_fail_more\":" + value
            + ",\"acts\":[{\"act\":\"farm.harvest\",\"ok\":1,\"tiles\":[[14,-5]],\"fail\":" + value + ",\"tiles_more\":" + value + "}]}"));
        foreach (string invalid in new[] { "null", "\"1\"", "true", "-1", "0.5", "1.9", "2147483648" })
        {
            var restored = WithCounts(invalid);
            var bad = restored.acts.Single();
            var saved = P(bad.ToJson());
            var reread = ExpActSum.From(saved);
            Program.Check(bad.ok == 1 && bad.fail < 0 && bad.tilesMore < 0 && restored.actsFailMore < 0 && bad.tiles.Count == 0
                && !saved.ContainsKey("fail") && !P(restored.ToJson()).ContainsKey("acts_fail_more")
                && saved.TryGetValue("tiles_more", out var more) && more == null && reread.tilesMore < 0 && reread.ToJson() == bad.ToJson(),
                "ACT15e. recovery keeps invalid tile overflow as null across reads and omits invalid failure counts " + invalid);
        }
        var valid = WithCounts("0");
        Program.Check(valid.actsFailMore == 0 && valid.acts.Single().tilesMore == 0 && valid.acts.Single().tiles.Count == 1
            && valid.acts.Single().ToJson().Contains("\"fail\":0") && !P(valid.acts.Single().ToJson()).ContainsKey("tiles_more"),
            "ACT15f. zero overflow preserves the tile and explicit zero failures");
    }

    internal static void SaveDamagedCounts(ExpRecorder rec)
    {
        rec.GoalStart(new object(), null, "farm", "farm", "", 2, "llm:claude#3", new ExpCond(), 0, mode: "harvest", where: "farm");
        const string facts = "\"acts_fail_more\":2.5,\"acts\":["
            + "{\"act\":\"farm.harvest\",\"where\":\"farm\",\"ok\":1,\"fail\":1.9,\"tiles\":[[14,-5]],\"tiles_more\":0.5},"
            + "{\"act\":\"farm.water\",\"where\":\"farm\",\"ok\":1,\"fail\":2,\"tiles\":[[16,-5]],\"tiles_more\":0},"
            + "{\"act\":\"farm.hoe\",\"where\":\"farm\",\"ok\":1,\"fail\":0,\"tiles\":[[17,-4]]}],";
        string state = File.ReadAllText(rec.StatePath);
        File.WriteAllText(rec.StatePath, state.Replace("\"open\":{", "\"open\":{" + facts));
    }

    static void RecoverSums(string root)
    {
        string dir = Path.Combine(root, "AIPlayers", "w3", "claude");
        var first = new ExpRecorder(dir, "w3", "claude");
        first.Load();
        first.GoalStart(new object(), null, "farm", "farm", "", 12, "llm:claude#3", new ExpCond(), mode: "harvest");
        string state = File.ReadAllText(first.StatePath);
        const string facts = "\"orders_set\":[7],\"orders_end\":[8],\"acts\":["
            + "{\"act\":\"farm.harvest\",\"ok\":12,\"fail\":2,\"tiles\":[[null,-5],[\"\",-4],[true,-3],[14.5,-6],[14,-4.5],[2147483648,0],[0,-2147483649],[14,-5],[-2147483648,2147483647,\"Dirt\"]]},"
            + "{\"act\":\"farm.water\",\"fail\":1,\"tiles\":[[14,-5]]}],";
        File.WriteAllText(first.StatePath, state.Replace("\"open\":{", "\"open\":{" + facts));
        var recovered = new ExpRecorder(dir, "w3", "claude");
        recovered.Load();
        var ended = recovered.Book.Rows.Single();
        var harvested = ended.acts[0];
        Program.Check(harvested.ok == 12 && harvested.fail == 2 && harvested.tiles.Count == 2 && harvested.tiles[0] == (14, -5, (string)null)
            && harvested.tiles[1] == (int.MinValue, int.MaxValue, "Dirt"), "ACT-R1. recovery rejects invalid axes before conversion and keeps the original success count");
        string line = File.ReadAllLines(recovered.GoalsPath).Single();
        Program.Check(ended.outcome == "unknown" && !line.Contains("\"orders_") && ended.acts[1].ok == -1 && !P(ended.acts[1].ToJson()).ContainsKey("ok")
            && File.ReadAllLines(recovered.EventsPath).Single(t => t.Contains("\"kind\":\"goal_end\"")).Contains("\"d\":" + line),
            "ACT-R2. load closes once with unknown identity, discards any saved ids and never changes missing successes to zero");
        SaveDamagedCounts(recovered);
        var next = new ExpRecorder(dir, "w3", "claude");
        next.Load();
        var sums = next.Book.Rows.Last().acts;
        Program.Check(sums[0].ok == 1 && sums[0].tiles.Count == 0 && sums[0].fail < 0 && sums[1].tiles.Single().x == 16
            && ExpActSum.Fails(sums) == 2 && !File.ReadLines(next.GoalsPath).Last().Contains("\"acts_fail_more\""),
            "ACT-R3. malformed overflow suppresses only the affected locations and leaves measured successes and other failures intact");
        var reloaded = new ExpRecorder(dir, "w3", "claude");
        reloaded.Load();
        var row = reloaded.Book.Rows.Last();
        Program.Check(row.acts.Select(a => a.tilesMore).SequenceEqual(new[] { -1, 0, 0 })
            && row.ToJson() == File.ReadLines(next.GoalsPath).Last() && row.acts[0].ToJson().Contains("\"tiles_more\":null"),
            "ACT-R4. a second load preserves unknown overflow separately from explicit or omitted zero");
    }

    // the farm failure words with the ground (Q7): a ground per cause, said once; the key (Shape) and the coordinates as before
    static void Failures()
    {
        TileFailures Make(bool ground, List<string> added)
        {
            var f = new TileFailures("심을 칸");
            if (ground) { f.GroundOf = (x, y) => x < 0 ? "Crystal" : "Dirt"; f.Added = (x, y, c, d, _) => added.Add($"{x},{y}:{c}"); }
            f.Add(-6, -10, "눌러도 칸 상태가 바뀌지 않음", "4번 누름");
            f.Add(-5, -10, "눌러도 칸 상태가 바뀌지 않음", "4번 누름");
            f.Add(-6, -10, "눌러도 칸 상태가 바뀌지 않음", "4번 누름");   // the same tile again: nothing
            f.Add(3, 4, "가지 못함", "길 없음");
            return f;
        }
        var added = new List<string>();
        var off = Make(false, null); var on = Make(true, added);
        Program.Check(off.Text() == "안 된 칸 3곳(심을 칸 좌표) · 눌러도 칸 상태가 바뀌지 않음 — (-6,-10) (-5,-10): 4번 누름 · 가지 못함 — (3,4): 길 없음", "ACT16. without GroundOf the words are as before — " + off.Text());
        Program.Check(on.Text().Contains("눌러도 칸 상태가 바뀌지 않음(땅 Crystal) — (-6,-10) (-5,-10): 4번 누름") && on.Text().Contains("가지 못함(땅 Dirt) — (3,4)")
            && on.Shape == off.Shape && on.Tiles.SequenceEqual(off.Tiles), "ACT17. with GroundOf each cause says its ground once; the key and the tiles stay — " + on.Text());
        Program.Check(added.Count == 3 && added[0] == "-6,-10:눌러도 칸 상태가 바뀌지 않음", "ACT18. Added: once per tile, at its first failure");
    }

    static void Recorder(string root)
    {
        string cdir = Path.Combine(root, "AIPlayers", "w1", "claude");
        long clock = 1_800_000_000;
        var rec = new ExpRecorder(cdir, "w1", "claude") { Clock = () => clock, ClockText = () => "2027-01-15T17:20:00.000+09:00" };
        rec.Load();
        rec.Play = 100;
        // a goal with no mode / where given (actlog.off): goal_start as before
        var t0 = new object();
        rec.GoalStart(t0, null, "gather:Wood", "gather", "Wood", 4, "llm:claude#1", new ExpCond());
        var gs = File.ReadAllLines(rec.EventsPath).Select(P).Last(x => ExpJson.GetS(x, "kind") == "goal_start");
        string gsLine = File.ReadAllLines(rec.EventsPath).Last(x => x.Contains("\"goal_start\""));
        Program.Check(!ExpJson.GetO(gs, "d").ContainsKey("mode") && gsLine.Contains("\"source\":\"llm:claude#1\",\"c\":{"), "ACT19. no mode / where given: goal_start's d as before");
        // a farm goal with mode / where
        var t1 = new object();
        var r1 = rec.GoalStart(t1, t0, "farm:HeartBerrySeed", "farm", "HeartBerrySeed", 20, "llm:claude#2", new ExpCond(), -1, null, null, "plant", "farm");
        string run1 = r1.run;
        var d1 = ExpJson.GetO(File.ReadAllLines(rec.EventsPath).Select(P).Last(x => ExpJson.GetS(x, "kind") == "goal_start"), "d");
        Program.Check(ExpJson.GetS(d1, "mode") == "plant" && ExpJson.GetS(d1, "where") == "farm", "ACT20. goal_start's d carries the farm goal's mode and where");
        // a failure on the open run, an ok tile, then the same goal elsewhere (goal_continue with the new where)
        var fail = new AIActFact { Act = "farm.plant", Key = "farm:HeartBerrySeed", Item = "HeartBerrySeed", StepItem = "HeartBerrySeed", TargetType = "area", Where = "farm", HasTile = true, X = -6, Y = -10, Why = "범위 안 심을 빈 칸 0", WhyCode = "0" };
        long id = rec.Act(run1, new[] { "item:HeartBerrySeed", "cell:-1,-1" }, fail);
        var ev = File.ReadAllLines(rec.EventsPath).Select(P).Last();
        Program.Check(id > 0 && ExpJson.GetS(ev, "kind") == "act" && ExpJson.GetS(ev, "run") == run1 && ExpJson.GetS(ExpJson.GetO(ev, "d"), "act") == "farm.plant", "ACT21. Act writes an act event on the run it was tied to");
        rec.GoalStart(new object(), t1, "farm:HeartBerrySeed", "farm", "HeartBerrySeed", 18, "llm:claude#3", new ExpCond(), -1, null, null, "plant", "rect:-18,-5,-12,1");
        var gc = File.ReadAllLines(rec.EventsPath).Select(P).Last(x => ExpJson.GetS(x, "kind") == "goal_continue");
        Program.Check(ExpJson.GetS(ExpJson.GetO(gc, "d"), "where") == "rect:-18,-5,-12,1" && rec.Open.run == run1 && rec.Open.where == "rect:-18,-5,-12,1",
            "ACT22. the same goal set again elsewhere: goal_continue carries the new where, the run goes on with it");
        for (int i = 0; i < 3; i++) rec.ActOk("farm.plant", "HeartBerrySeed", "rect:-18,-5,-12,1", -18 + i, -5, "Dirt");
        // the cap: MaxActs failures written, the rest counted
        for (int i = 0; i < AIActFact.MaxActs + 2; i++) rec.Act(run1, null, new AIActFact { Act = "farm.plant", Item = "HeartBerrySeed", Where = "rect:-18,-5,-12,1", TargetType = "tile", HasTile = true, X = i, Y = 0, WhyCode = "no_change" });
        int acts = File.ReadAllLines(rec.EventsPath).Count(x => x.Contains("\"kind\":\"act\""));
        Program.Check(acts == AIActFact.MaxActs && rec.Open.actsFailMore == 3, $"ACT23. at most MaxActs failure events a run, the rest counted (acts_fail_more) — {acts} events, more {rec.Open.actsFailMore}");
        clock += 60; rec.Play = 160;
        rec.End("completed", "", "goal done", -1, new ExpCond());
        string endLine = File.ReadAllLines(rec.GoalsPath).Last();
        var end = ExpRun.From(P(endLine));
        var plantRect = end?.acts.FirstOrDefault(s => s.where == "rect:-18,-5,-12,1");
        var plantFarm = end?.acts.FirstOrDefault(s => s.where == "farm");
        Program.Check(end != null && end.mode == "plant" && end.where == "rect:-18,-5,-12,1" && plantRect != null && plantRect.ok == 3 && plantRect.fail == AIActFact.MaxActs - 1
            && plantFarm != null && plantFarm.fail == 1 && end.actsFailMore == 3 && end.ToJson() == endLine,
            "ACT24. goal_end: the last where, acts by where (ok tiles, failures), acts_fail_more; the line reads back the same");
        // a late failure tied to the run that already ended: written on that run, counted nowhere
        long late = rec.Act(run1, null, new AIActFact { Act = "farm.plant", Item = "HeartBerrySeed", Where = "farm", TargetType = "tile", WhyCode = "stop" });
        Program.Check(late > 0 && ExpJson.GetS(File.ReadAllLines(rec.EventsPath).Select(P).Last(), "run") == run1, "ACT25. a failure written after its run ended keeps its own run");
        int before = File.ReadAllLines(rec.EventsPath).Length;
        for (int i = 0; i < AIActFact.MaxActs + 5; i++) rec.Act(null, null, new AIActFact { Act = "farm.water", Where = "farm", TargetType = "tile", WhyCode = "start" });
        int noRun = File.ReadAllLines(rec.EventsPath).Length - before;
        Program.Check(noRun == AIActFact.MaxActs, $"ACT35. failures with no run open (or of a run that ended) have the same cap — {noRun} written");
        var plain = new ExpRun { run = "s.1", key = "gather:Wood" };
        Program.Check(!plain.ToJson().Contains("\"acts\"") && !plain.ToJson().Contains("\"mode\"") && !plain.ToJson().Contains("\"where\""), "ACT26. a run with no mode, where or acts writes its line as before");
        Program.Check(!rec.ActOk("farm.plant", "", "farm", 0, 0, "Dirt"), "ACT27. no run open: an ok tile is not kept");
    }

    // the held failures and the once marks (ActHeldBook, AIActLog's state) with a recorder, in the game's order: a skill's failure held
    // under run A; a new goal: every held failure written first (FlushRunning), then A ends; a failure held under B; the skill ends
    // (SkillEnded): only its own failures written
    static void Held(string root)
    {
        string cdir = Path.Combine(root, "AIPlayers", "w2", "claude");
        var rec = new ExpRecorder(cdir, "w2", "claude") { Clock = () => 1_800_000_000, ClockText = () => "2027-01-15T17:20:00.000+09:00" };
        rec.Load(); rec.Play = 10;
        var book = new ActHeldBook<AIActFact>();
        object skill1 = new object(), skill2 = new object();
        var tA = new object();
        string runA = rec.GoalStart(tA, null, "farm:SeedA", "farm", "SeedA", 5, "llm:claude#1", new ExpCond(), -1, null, null, "plant", "farm").run;
        AIActFact F(int x) => new AIActFact { Act = "farm.plant", Item = "SeedA", StepItem = "SeedA", Where = "farm", TargetType = "tile", HasTile = true, X = x, Y = 0, WhyCode = "no_change" };
        book.Hold(skill1, rec.Open.run, F(1));
        book.Hold(skill2, rec.Open.run, F(2));
        // a new goal: FlushRunning before GoalStart (AIExperience.GoalStarting)
        foreach (var h in book.Take(null)) rec.Act(h.run, null, h.item);
        var tB = new object();
        string runB = rec.GoalStart(tB, tA, "gather:Wood", "gather", "Wood", 4, "llm:claude#2", new ExpCond()).run;
        book.Hold(skill1, rec.Open.run, F(3));
        book.Hold(skill2, rec.Open.run, F(4));
        foreach (var h in book.Take(skill1)) rec.Act(h.run, null, h.item);   // skill1 ends (SkillEnded)
        var ev = File.ReadAllLines(rec.EventsPath).Select(P).Where(x => ExpJson.GetS(x, "kind") == "act").ToList();
        var endA = ExpRun.From(P(File.ReadAllLines(rec.GoalsPath).Last()));
        Program.Check(ev.Count == 3 && ExpJson.GetS(ev[0], "run") == runA && ExpJson.GetS(ev[1], "run") == runA && ExpJson.GetS(ev[2], "run") == runB && book.Count == 1
            && endA != null && endA.run == runA && endA.acts.Count == 1 && endA.acts[0].fail == 2,
            "ACT28. held failures: flushed onto run A before A ends (counted on A's goal_end); a skill's end writes its own only, the other stays held");
        var many = new ActHeldBook<int>();
        for (int i = 0; i < ActHeldBook<int>.MaxHeld + 5; i++) many.Hold(null, "r", i);
        var all = many.Take(null);
        Program.Check(all.Count == ActHeldBook<int>.MaxHeld && all[0].item == 5 && many.Count == 0, "ACT29. at most MaxHeld held; the oldest dropped");
        string k = ActHeldBook<int>.OnceKey("farm.plant", "SeedA#v0", "farm", "0");
        Program.Check(!many.Written("r1", k) && many.Once("r1", k) && many.Written("r1", k) && !many.Once("r1", k) && !many.Written("r2", k) && many.Once("r2", k) && !many.Written("r1", k)
            && k == ActHeldBook<int>.OnceKey("farm.plant", "SeedA", "farm", "0"), "ACT30. a range failure once per run and key; a new run starts the marks over");
    }

    // the pure rules the game side asks: a farm skill's own end, the ground fix, an area's end
    static void Rules()
    {
        Program.Check(AIActFact.StartFailure(true, false, false, 0) && !AIActFact.StartFailure(true, true, false, 0) && !AIActFact.StartFailure(true, false, true, 0)
            && !AIActFact.StartFailure(true, false, false, 1) && !AIActFact.StartFailure(false, false, false, 0),
            "ACT31. a farm skill's own end is a failure only at its start (a run that ran and stopped — a down, an error — is not)");
        var g = AIActFact.GroundFix(3, 4, "Crystal", "Dirt");
        Program.Check(g != null && g.Res == "ok" && g.Tileset == "Dirt" && g.Was == "Crystal" && g.ToJson().Contains("\"tile\":[3,4]") && AIActFact.GroundFix(3, 4, "Dirt", "Dirt") == null && AIActFact.GroundFix(3, 4, "Crystal", "") == null,
            "ACT32. the ground fix: an ok act when the ground changed; nothing when it is the same or not read");
        var left = new List<(int x, int y, string ground)> { (0, 0, "Crystal"), (9, 9, "Crystal") };
        var area = new HashSet<(int, int)> { (0, 0), (1, 0) };
        Program.Check(AIActFact.RangeFails("area_done", left, (x, y) => area.Contains((x, y)), out _, out var t1, out _) && t1.Count == 1 && t1[0].x == 0
            && !AIActFact.RangeFails("area_done", left, (x, y) => x > 50, out _, out _, out _),
            "ACT33. an area's end is a failure when a tile of the area was left out for its ground (tiles outside it do not count)");
        Program.Check(AIActFact.RangeFails("0", left, (x, y) => x == 9, out _, out _, out _) && !AIActFact.RangeFails("0", left, (x, y) => x > 50, out _, out _, out _)
            && AIActFact.RangeFails("tool", left, (x, y) => x > 50, out _, out _, out _) && AIFarmPlotOrder.EmptyIsFail("0", 1) == AIActFact.EmptyIsFail("0", 1),
            "ACT34. an empty step: EmptyIsFail over the tiles of its range left out");
        Program.Check(new[] { "tool", "nocan", "noplot", "nowater", "noway", "away" }.All(c => AIActFact.RangeFails(c, left, (x, y) => true, out var cc, out var ct, out int cm) && cc.Count == 0 && ct.Count == 0 && cm == 0)
            && AIActFact.RangeFails("0", left, (x, y) => true, out var c0, out var t0, out _) && t0.Count == 2 && c0["Crystal"] == 2,
            "ACT36. a step that cannot be done for another cause (no seed or tool, no can, no plot …) carries no tile left out for its ground, even with such tiles in its range; '0' carries them");
    }

    static void Pins()
    {
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string R(string f) => File.ReadAllText(Path.Combine(scripts, f)).Replace("\r\n", "\n");
        string exp = R("AIExperience.cs"), farm = R("AIFarm.cs"), farmSkills = R("AIFarm.Skills.cs"), brain = R("AIBrain.cs"), seed = R("AIFarmSeedGround.cs"), fix = R("AIFarmGroundFixRun.cs");
        int gs = exp.IndexOf("public static void GoalStarting(", StringComparison.Ordinal), ge = exp.IndexOf("public static void GoalEnding(", StringComparison.Ordinal);
        int gsF = exp.IndexOf("AIActLog.FlushRunning(server, player);", gs, StringComparison.Ordinal), gsR = exp.IndexOf("var r = Rec(server, player);", gs, StringComparison.Ordinal);
        int geF = exp.IndexOf("AIActLog.FlushRunning(s.server, s.player);", ge, StringComparison.Ordinal), geE = exp.IndexOf("r.GoalEnd(g, why", ge, StringComparison.Ordinal);
        Program.Check(gs > 0 && gsF > gs && gsF < gsR && ge > 0 && geF > ge && geF < geE, "ACT-P1. GoalStarting and GoalEnding write the running skill's held failures first (FlushRunning), before the run ends");
        Program.Check(exp.Contains("bool acts = AITestSwitches.ActLog && g.kind == GoalKind.Farm;") && exp.Contains("bool chestPoint = AIChestPointRules.IsVerb(g.kind);")
            && exp.Contains("bool splitWhere = chestPoint || g.kind == GoalKind.Follow;")
            && exp.Contains("acts ? g.mode ?? \"\" : null, acts || splitWhere ? g.where ?? \"\" : null, whereSplits: splitWhere"),
            "ACT-P2. a farm goal's mode / where go to GoalStart only while the record is on; a look / sort_chest / follow goal's where always, and another where is another run");
        string acts = R("AIFarm.Acts.cs");
        int chk = acts.IndexOf("internal static void RecordEmptyActNow(", StringComparison.Ordinal), ea = chk < 0 ? -1 : acts.IndexOf("EmptyActWrite(w, p, actKey);", chk, StringComparison.Ordinal);
        Program.Check(chk > 0 && ea > chk && ea - chk < 900 && !farm.Contains("EmptyActWrite("), "ACT-P3. the range failure is written where the farm script records the empty step (RecordEmptyActNow), not in the candidate build");
        int note = acts.IndexOf("NoteEmptyAct(request, snap, me, code ?? \"\", why ?? \"\", actKey);", chk < 0 ? 0 : chk, StringComparison.Ordinal);
        Program.Check(farm.Contains("if (EmptyFacts(w, p, me, effReq, read, out string eKey, out string eText, out _, recordAct: false))") && farm.Split(new[] { "EmptyFacts(w, p, " }, StringSplitOptions.None).Length == 2
                && farm.Contains("if (recordAct) NoteEmptyAct(") && note > chk && note < ea,
            "ACT-P4. the script's read of the empty facts records nothing (EmptyFacts' one caller passes recordAct: false); the facts are noted and written once by RecordEmptyActNow");
        Program.Check(brain.Contains("AIActLog.SkillEnded(s);") && farmSkills.Contains("ActWire();") && farmSkills.Contains("public partial class FarmSkill") && farm.Contains("public static partial class AIFarm"), "ACT-P5. the skill end and the farm skill's failures reach the record");
        Program.Check(seed.Contains("var left = Cut(w, p, seed, empty, out var grounds, tr);") && fix.Contains("ActGround(server, player, read.Ground);"), "ACT-P6. the plant words count the same Cut the record reads; the ground fix's done tile is recorded");
        Program.Check(acts.Contains("InWhere(new int2(x, y), request.Where) && InWhere(new int2(x, y), upper)") && acts.Contains("string upper = GoalWhere(request);"),
            "ACT-P7. the range failure keeps the cut tiles of the step's own range (its where and the goal's bound, as Eligible)");
    }

    static void FacilityNoPathRestoreAndBooks(string root)
    {
        // Reconnect restoration from ExpRecorder.Load(): latest valid closed approach_no_path per work key;
        // ignores open runs, ordinary approach acts, and facilities superseded by later closed ok > 0 at same where.
        string dir = Path.Combine(root, "AIPlayers", "w-nopath", "claude");
        var rec = new ExpRecorder(dir, "w-nopath", "claude") { Clock = () => 1_800_000_000, ClockText = () => "2027-01-15T17:20:00.000+09:00" };
        rec.Load();
        const string f1 = "station:Furnace@3,-7", f2 = "station:Furnace@4,-7", pot = "pot:CookingPot@5,-7";
        var t1 = new object();
        string r1 = rec.GoalStart(t1, null, "smelt:CopperBar", "smelt", "CopperBar", 1, "llm:claude#1", new ExpCond()).run;
        long oldId = rec.Act(r1, null, new AIActFact { Act = "smelt.put", Key = "smelt:CopperBar", Item = "CopperBar", StepItem = "CopperBar", TargetType = "station", TargetName = "Furnace", Where = f1, HasTile = true, X = 3, Y = -7, Way = (41, 3, -7), Why = "길 없음1", WhyCode = "approach_no_path" });
        rec.End("blocked", "", "막힘", -1, new ExpCond());
        var t2 = new object();
        string r2 = rec.GoalStart(t2, t1, "smelt:CopperBar", "smelt", "CopperBar", 1, "llm:claude#2", new ExpCond()).run;
        long newId = rec.Act(r2, null, new AIActFact { Act = "smelt.put", Key = "smelt:CopperBar", Item = "CopperBar", TargetType = "station", TargetName = "Furnace", Where = f1, HasTile = true, X = 3, Y = -7, Way = (42, 3, -7), Why = "길 없음2", WhyCode = "approach_no_path" });
        // Ordinary approach in same/next run must not overwrite approach_no_path
        rec.Act(r2, null, new AIActFact { Act = "smelt.put", Key = "smelt:CopperBar", Item = "CopperBar", TargetType = "station", TargetName = "Furnace", Where = f1, HasTile = true, X = 3, Y = -7, Why = "일반 접근", WhyCode = "approach" });
        rec.End("blocked", "", "막힘", -1, new ExpCond());
        // cook.put ordered second: HeartBerry+BombPepper restored separately from BombPepper+HeartBerry
        var t3 = new object();
        string r3 = rec.GoalStart(t3, t2, "cook:HeartBerry", "cook", "HeartBerry", 1, "llm:claude#3", new ExpCond()).run;
        long cookId = rec.Act(r3, null, new AIActFact { Act = "cook.put", Key = "cook:HeartBerry", Item = "HeartBerry", StepItem = "HeartBerry", Second = "BombPepper", TargetType = "pot", TargetName = "CookingPot", Where = pot, HasTile = true, X = 5, Y = -7, Way = (50, 5, -7), Why = "솥 길 없음", WhyCode = "approach_no_path" });
        rec.End("blocked", "", "막힘", -1, new ExpCond());
        // f2 fails then later closed run reaches f2 with ok > 0 -> must NOT be restored
        var t4 = new object();
        string r4 = rec.GoalStart(t4, t3, "smelt:IronBar", "smelt", "IronBar", 1, "llm:claude#4", new ExpCond()).run;
        rec.Act(r4, null, new AIActFact { Act = "smelt.put", Key = "smelt:IronBar", Item = "IronBar", StepItem = "IronBar", TargetType = "station", TargetName = "Furnace", Where = f2, HasTile = true, X = 4, Y = -7, Way = (60, 4, -7), Why = "길 없음", WhyCode = "approach_no_path" });
        rec.End("blocked", "", "막힘", -1, new ExpCond());
        var t5 = new object();
        rec.GoalStart(t5, t4, "smelt:IronBar", "smelt", "IronBar", 1, "llm:claude#5", new ExpCond());
        rec.ActOk("smelt.take", "IronBar", f2, 4, -7, null);
        rec.End("completed", "", "완료", -1, new ExpCond());
        // Chest (store/take) and maintenance (repair/upgrade/salvage) place-level NoPath restore & normalization
        const string chNamed = "chest:InventoryChest@42,10", chNorm = "chest:42,10", chCleared = "chest:10,20";
        const string mRep = "station:SalvageAndRepairStation@-7,-3";
        var tc1 = new object();
        string rc1 = rec.GoalStart(tc1, t5, "take:CopperOre", "take", "CopperOre", 5, "llm:claude#7", new ExpCond()).run;
        long chId = rec.Act(rc1, null, new AIActFact { Act = "take", Key = "take:CopperOre", Item = "CopperOre", StepItem = "CopperOre", TargetType = "chest", TargetName = "chest", Where = chNamed, HasTile = true, X = 42, Y = 10, Way = (81, 42, 10), Why = "상자 길 없음", WhyCode = "approach_no_path" });
        rec.End("blocked", "", "막힘", -1, new ExpCond());
        var tc2 = new object();
        string rc2 = rec.GoalStart(tc2, tc1, "take:Wood", "take", "Wood", 1, "llm:claude#8", new ExpCond()).run;
        rec.Act(rc2, null, new AIActFact { Act = "take", Key = "take:Wood", Item = "Wood", StepItem = "Wood", TargetType = "chest", TargetName = "chest", Where = chCleared, HasTile = true, X = 10, Y = 20, Way = (82, 10, 20), Why = "상자 길 없음", WhyCode = "approach_no_path" });
        rec.End("blocked", "", "막힘", -1, new ExpCond());
        var tc3 = new object();
        rec.GoalStart(tc3, tc2, "store:Wood", "store", "Wood", 1, "llm:claude#9", new ExpCond());
        rec.ActOk("store", "Wood", "chest:InventoryChest@10,20", 10, 20, null);
        rec.End("completed", "", "완료", -1, new ExpCond());
        var tm1 = new object();
        string rm1 = rec.GoalStart(tm1, tc3, "maintain", "maintain", "", 0, "llm:claude#10", new ExpCond()).run;
        long maintId = rec.Act(rm1, null, new AIActFact { Act = "maintain.repair", Key = "maintain", Item = "", StepItem = "", TargetType = "station", TargetName = "SalvageAndRepairStation", Where = mRep, HasTile = true, X = -7, Y = -3, Way = (83, -7, -3), Why = "수리대 길 없음", WhyCode = "approach_no_path" });
        rec.End("blocked", "", "막힘", -1, new ExpCond());
        // Open run with approach_no_path must NOT be restored on Load (closed only by Load as unknown)
        const string f3 = "station:Furnace@7,-7";
        var t6 = new object();
        string r6 = rec.GoalStart(t6, tm1, "smelt:TinBar", "smelt", "TinBar", 1, "llm:claude#6", new ExpCond()).run;
        rec.Act(r6, null, new AIActFact { Act = "smelt.put", Key = "smelt:TinBar", Item = "TinBar", StepItem = "TinBar", TargetType = "station", TargetName = "Furnace", Where = f3, HasTile = true, X = 7, Y = -7, Way = (70, 7, -7), Why = "열린 run 길 없음", WhyCode = "approach_no_path" });
        rec.SaveState();
        var reloaded = new ExpRecorder(dir, "w-nopath", "claude");
        reloaded.Load();
        string wk1 = AIFacilityNoPath.WorkKey("smelt.put", "CopperBar", "", f1);
        string wkCook = AIFacilityNoPath.WorkKey("cook.put", "HeartBerry", "BombPepper", pot);
        string wkCookFlip = AIFacilityNoPath.WorkKey("cook.put", "BombPepper", "HeartBerry", pot);
        string wk2 = AIFacilityNoPath.WorkKey("smelt.put", "IronBar", "", f2);
        string wk3 = AIFacilityNoPath.WorkKey("smelt.put", "TinBar", "", f3);
        string wkChStore = AIFacilityNoPath.WorkKey("store", "", "", chNorm);
        string wkChCleared = AIFacilityNoPath.WorkKey("store", "", "", chCleared);
        string wkMaintSalvage = AIFacilityNoPath.WorkKey("maintain.salvage", "CopperMiningPick", "", mRep);
        var restored = reloaded.RestoredFacilityNoPaths;
        var allLive = new List<(int id, int x, int y)> { (42, 3, -7), (50, 5, -7), (60, 4, -7), (70, 7, -7), (81, 42, 10), (82, 10, 20), (83, -7, -3) };
        Program.Check(restored != null
            && restored.TryGetLive(wk1, allLive, out var ref1) && ref1.ActId == newId && ref1.ActId != oldId && ref1.Way == (42, 3, -7)
            && restored.TryGetLive(wkCook, allLive, out var refCook) && refCook.ActId == cookId && refCook.Way == (50, 5, -7)
            && restored.TryGetLive(wkChStore, allLive, out var refCh) && refCh.ActId == chId && refCh.Where == chNorm && refCh.Way == (81, 42, 10)
            && !restored.TryGetLive(wkChCleared, allLive, out _)
            && restored.TryGetLive(wkMaintSalvage, allLive, out var refMaint) && refMaint.ActId == maintId && refMaint.Way == (83, -7, -3)
            && !restored.TryGetLive(wkCookFlip, allLive, out _) && !restored.TryGetLive(wk2, allLive, out _)
            && reloaded.Book.Has(r6) && !restored.TryGetLive(wk3, allLive, out _),
            "ACT-B1. ExpRecorder.Load restores latest closed approach_no_path per facility work key (ordered cook.put second) and excludes superseded facilities and open runs");

        // FacilityNoPathBook N12': actId<=0 keeps live triple for reason display while yielding ActId=0 (no fail_refs)
        var book = new FacilityNoPathBook();
        book.Note(wk1, f1, (42, 3, -7), 0);
        var live = new List<(int id, int x, int y)> { (42, 3, -7) };
        var wrongId = new List<(int id, int x, int y)> { (43, 3, -7) };
        var wrongTile = new List<(int id, int x, int y)> { (42, 4, -7) };
        bool foundLive = book.TryGetLive(wk1, live, out var foundRef);
        bool foundWrongId = book.TryGetLive(wk1, wrongId, out _);
        bool foundWrongTile = book.TryGetLive(wk1, wrongTile, out _);
        bool foundNull = book.TryGetLive(wk1, null, out _);
        book.ClearWhere(f1);
        bool foundAfterClear = book.TryGetLive(wk1, live, out _);
        Program.Check(foundLive && foundRef.HasValue && foundRef.ActId == 0 && !foundWrongId && !foundWrongTile && !foundNull && !foundAfterClear,
            "ACT-B2. FacilityNoPathBook matches exact live (way_id, way_x, way_y), keeps actId=0 when actlog off/-1, and clears on ClearWhere");
    }
}
