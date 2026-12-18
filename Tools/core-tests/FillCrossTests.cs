using System;
using System.Collections.Generic;
using System.IO;

// crossfill (work/2026-11/2026-11-24-물건너기-설계/design.md 6절 시험 FC): Core/AIFillCross.cs — the kinds, the items a kind takes (a
// bridge on water only), the planner's question (the bag, the base range), the cost against walking and digging on the real Core
// search, the blocks-enough rule (Hall over three kinds), the place child's checks (before each press, the success, the watch), the
// ban, the words; and the 3-4a rule that the consumers of TunnelPlan.walls never read fill tiles (fills apart).
public static class FillCrossTests
{
    static string S(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static string TunnelSrc() => S("AITunnel.cs") + "\n" + S("AITunnel.Batch.cs") + "\n" + S("AITunnel.Job.cs");
    const int Dirt = 1, Stone = 2, Bridge = 3, Obsidian = 4;
    static FillItem DirtBlock(int n) => new FillItem(Dirt, n, false, true, true, false);
    static FillItem StoneBlock(int n) => new FillItem(Stone, n, false, true, false, false);
    static FillItem WoodBridge(int n) => new FillItem(Bridge, n, true, true, false, false);
    static FillItem LavaBlock(int n) => new FillItem(Obsidian, n, false, false, false, true);
    static FillCaps Caps(Func<int, int, bool> inBase, params FillItem[] items) { var c = new FillCaps { InBase = inBase }; c.Items.AddRange(items); return c; }

    // a made-up world: '.' open, '#' dirt wall (cost 5), '~' water, 'o' pit, 'L' lava, 'X' never passable; the route search is the
    // Core one with the planner's rule (a fill tile at FillCost when Fillable, else -1)
    static List<(int x, int y)> Route(string[] rows, FillCaps caps, (int x, int y) s, (int x, int y) t, out int fills)
    {
        Func<int, int, int> cost = (x, y) =>
        {
            if (y < 0 || y >= rows.Length || x < 0 || x >= rows[y].Length) return -1;
            char c = rows[y][x];
            if (c == '.') return 1;
            if (c == '#') return 5;
            var k = c == '~' ? FillKind.Water : c == 'o' ? FillKind.Pit : c == 'L' ? FillKind.Lava : FillKind.None;
            return AIFillCross.Fillable(caps, k, x, y) ? AIFillCross.FillCost : -1;
        };
        var job = new AITunnelSearch.FindJob(s, t, (-100, -100), (100, 100), cost);
        while (!job.Step(int.MaxValue)) { }
        fills = 0;
        if (job.Result != null) foreach (var p in job.Result) { char c = rows[p.y][p.x]; if (c == '~' || c == 'o' || c == 'L') fills++; }
        return job.Result;
    }

    public static void Run()
    {
        // FC1 the kinds by the top layer
        Program.Check(AIFillCross.KindOf(true, 0, false) == FillKind.Water && AIFillCross.KindOf(true, 7, false) == FillKind.Water && AIFillCross.KindOf(true, 3, false) == FillKind.Lava
            && AIFillCross.KindOf(false, 0, true) == FillKind.Pit && AIFillCross.KindOf(false, 0, false) == FillKind.None,
            "FC1. water (tileset ≠ 3), lava (water tileset 3), a pit; anything else is no fill tile");
        // FC2 the items: a bridge on water only, a block by its flags, none of an empty stack
        Program.Check(AIFillCross.Usable(WoodBridge(5), FillKind.Water) && !AIFillCross.Usable(WoodBridge(5), FillKind.Pit) && !AIFillCross.Usable(WoodBridge(5), FillKind.Lava)
            && AIFillCross.Usable(DirtBlock(5), FillKind.Pit) && !AIFillCross.Usable(DirtBlock(5), FillKind.Lava) && AIFillCross.Usable(LavaBlock(1), FillKind.Lava)
            && !AIFillCross.Usable(DirtBlock(0), FillKind.Water),
            "FC2. a bridge fills water only (design 9절); a block by its placement flags; an empty stack fills nothing");
        // FC3 Pick: water → a bridge first; else the most
        {
            var bag = new List<FillItem> { DirtBlock(10), StoneBlock(40), WoodBridge(2) };
            int w = AIFillCross.Pick(bag, FillKind.Water), p = AIFillCross.Pick(bag, FillKind.Pit), l = AIFillCross.Pick(bag, FillKind.Lava);
            var noBridge = new List<FillItem> { DirtBlock(10), StoneBlock(40) };
            Program.Check(w == 2 && p == 0 && l == -1 && AIFillCross.Pick(noBridge, FillKind.Water) == 1,
                $"FC3. water takes the bridge first ({w}), then the block with the most (stone 40: {AIFillCross.Pick(noBridge, FillKind.Water)}); a pit the dirt block ({p}); lava none ({l}) — 사용자 \"다리가 없으면 블록\"");
        }
        // FC4 the planner's question: the bag, the base range, the switch off (no caps)
        {
            var caps = Caps((x, y) => x < 10, DirtBlock(5));
            Program.Check(AIFillCross.Fillable(caps, FillKind.Water, 20, 0) && !AIFillCross.Fillable(caps, FillKind.Water, 5, 0) && AIFillCross.Fillable(caps, FillKind.Pit, 20, 0)
                && !AIFillCross.Fillable(caps, FillKind.Lava, 20, 0) && !AIFillCross.Fillable(null, FillKind.Water, 20, 0) && !AIFillCross.Fillable(Caps(null), FillKind.Water, 20, 0)
                && !AIFillCross.Fillable(caps, FillKind.None, 20, 0),
                "FC4. a fill tile: the bag fills its kind and no base covers it (water in the base -1, lava without a lava block -1, no caps = the switch off: never)");
        }
        // FC5 cost against the way round (D1: one estimate) — a narrow water filled; a long way round not taken; a short way round taken
        {
            var caps = Caps(null, DirtBlock(200));
            // a river 1 wide across x 5, the way round 20 tiles south
            var river = new List<string>();
            for (int y = 0; y < 22; y++) river.Add(y < 20 ? ".....~....." : "...........");
            var r1 = Route(river.ToArray(), caps, (0, 0), (10, 0), out int f1);
            var r1off = Route(river.ToArray(), null, (0, 0), (10, 0), out int f1off);
            // the same river with a gap 2 tiles south
            var gap = new List<string>(river); gap[1] = "...........";   // (crossfill2 X8: FillCost 4 — a gap 2 south (14) now costs more than one fill (13); 1 south: 12)
            var r2 = Route(gap.ToArray(), caps, (0, 0), (10, 0), out int f2);
            Program.Check(r1 != null && f1 == 1 && r1.Count == 10 && r1off != null && f1off == 0 && r1off.Count > 40 && r2 != null && f2 == 0 && r2.Count <= 12,
                $"FC5. a 1-wide river: filled ({f1} tile, {r1?.Count} tiles) — off: the way round ({r1off?.Count} tiles); a gap 1 south: walked round ({r2?.Count} tiles, {f2} filled)");
            // a wide lake (10) with a way round of 30: 10 fills (50) is dearer than round
            var lake = new List<string>();
            for (int y = 0; y < 14; y++) lake.Add(y < 12 ? "..~~~~~~~~~~.." : "..............");
            var r3 = Route(lake.ToArray(), caps, (0, 0), (13, 0), out int f3);
            Program.Check(r3 != null && f3 == 0, $"FC5b. a 10-wide lake with a way round of {r3?.Count} tiles: walked round ({f3} filled) — the width has no cap (사용자 결정), the cost decides");
            // a fill is priced as a dirt wall's dig (5) — equal cost: a 1-wide dirt wall or a 1-wide water
            Program.Check(AIFillCross.FillCost == 4, "FC5c. FillCost = 1 + 3 (crossfill2 X8: the live run's TUNNEL-FILL secs mean 0.46 s ≈ 2.6 walking tiles, 173 fills; was 1 + 4)");
        }
        // FC6 a base range: its water is never filled (the way round, or none)
        {
            var caps = Caps((x, y) => x >= 4 && x <= 6, DirtBlock(200));
            var rows = new[] { ".....~.....", ".....~.....", "..........." };
            var r = Route(rows, caps, (0, 0), (10, 0), out int f);
            var none = Route(new[] { ".....~....." }, caps, (0, 0), (10, 0), out _);
            Program.Check(r != null && f == 0 && none == null, $"FC6. water in a base's range is no fill tile: round ({r?.Count} tiles, {f} filled), no way round → none");
        }
        // FC7 lava only with a lava block; pits with a pit block; a bridge does not fill a pit
        {
            var rows = new[] { "..L..", "..o.." };
            var noLava = Route(new[] { "..L.." }, Caps(null, DirtBlock(10)), (0, 0), (4, 0), out _);
            var lava = Route(new[] { "..L.." }, Caps(null, LavaBlock(1)), (0, 0), (4, 0), out int fl);
            var pitBridge = Route(new[] { "..o.." }, Caps(null, WoodBridge(9)), (0, 0), (4, 0), out _);
            var pit = Route(new[] { "..o.." }, Caps(null, DirtBlock(1)), (0, 0), (4, 0), out int fp);
            Program.Check(noLava == null && lava != null && fl == 1 && pitBridge == null && pit != null && fp == 1 && rows.Length == 2,
                "FC7. lava only with a block that goes on lava; a pit with a pit block, never a bridge (bridges on water only)");
        }
        // FC8 blocks enough (3-3): Hall over the kinds — one dirt block cannot fill a water and a pit; a bridge + a dirt block can
        {
            bool a = AIFillCross.Enough(new List<FillItem> { DirtBlock(1) }, 1, 1, 0, out int ha);
            bool b = AIFillCross.Enough(new List<FillItem> { DirtBlock(1), WoodBridge(1) }, 1, 1, 0, out int hb);
            bool c = AIFillCross.Enough(new List<FillItem> { WoodBridge(5), StoneBlock(5) }, 3, 1, 0, out int hc);   // a pit: no pit block
            bool d = AIFillCross.Enough(new List<FillItem> { DirtBlock(5) }, 5, 0, 0, out int hd);
            bool e = AIFillCross.Enough(new List<FillItem> { DirtBlock(5) }, 6, 0, 0, out int he);
            bool z = AIFillCross.Enough(null, 0, 0, 0, out int hz);
            Program.Check(!a && ha == 1 && b && hb == 2 && !c && hc == 10 && d && hd == 5 && !e && he == 5 && z && hz == 0,
                $"FC8. enough: one dirt block for a water and a pit no ({ha}), with a bridge yes ({hb}); water 3 + pit 1 with no pit block no ({hc}); 5 for 5 yes, 5 for 6 no; nothing asked yes");
        }
        // FC9 the place child: before each press (M2), the success, the watch (M1)
        {
            Program.Check(AIFillCross.Before(false, false, false, true) == AIFillCross.Press.Press
                && AIFillCross.Before(true, false, false, false) == AIFillCross.Press.AlreadyFilled
                && AIFillCross.Before(false, false, true, true) == AIFillCross.Press.GroundUnder
                && AIFillCross.Before(false, true, false, false) == AIFillCross.Press.NotFillable
                && AIFillCross.Before(true, false, true, true) == AIFillCross.Press.AlreadyFilled,
                "FC9. before a press: water / pit → press; walkable with no wall (someone filled it) → done, no press; water over ground or a bridge → refused (a press stands a wall); a wall → no fill tile");
            Program.Check(AIFillCross.Filled(true, false) && !AIFillCross.Filled(true, true) && !AIFillCross.Filled(false, false),
                "FC9b. the fill's success: the tile walkable and no wall layer (a wall stood there: failed, the next plan digs it)");
            Program.Check(AIFillCross.WatchCut(3, false, 10f) == null && AIFillCross.WatchCut(4, true, 10f) == null && AIFillCross.WatchCut(4, false, 10f).Contains("게임 거절")
                && AIFillCross.WatchCut(1, true, 41f).Contains("40초"),
                "FC9c. the watch (the widen seal's rule): cut after 4 presses (not in the middle of one) or 40 s");
            var ban = new AIFillCross.Ban();
            bool f1 = ban.Fail(3, 4), f2 = ban.Fail(3, 4);
            Program.Check(!f1 && f2 && ban.Has(3, 4) && !ban.Has(4, 3) && ban.Count == 1, "FC9d. a failed cell is banned for this walk; its second failure stops the walk");
        }
        // FC10 the words (5절): none without fill tiles; the kinds; the round way and the short fact
        {
            Program.Check(AIFillCross.CrossNote(0, 0, 0, 200) == "" && AIFillCross.LeftNote(0) == "" && AIFillCross.CrossNote(2, 1, 0, 30) == " · 물 2칸·구덩이 1칸 메우고 지나감(블록 3개 씀, 가방 30개)"
                && AIFillCross.ShortWords(10, 0, 0, 10, 5) == "목표 쪽 물 10칸 — 메우려면 블록 10개 필요, 가방 5개"
                && AIFillCross.RoundWords(3, 0, 0, 12, 3, 1).StartsWith("물 3칸을 메우면 12칸 짧지만 블록이 모자라 돌아감"),
                $"FC10. the words: nothing without a fill tile (the switch off: the sentences as before); '{AIFillCross.CrossNote(2, 1, 0, 30)}'; '{AIFillCross.ShortWords(10, 0, 0, 10, 5)}'");
            Program.Check(AIFillCross.WhyNot(null, FillKind.Water, false) == "블록 없음" && AIFillCross.WhyNot(Caps(null, DirtBlock(3)), FillKind.Water, true) == "기지 안 물"
                && AIFillCross.WhyNot(Caps(null, DirtBlock(3)), FillKind.Lava, false).StartsWith("용암") && AIFillCross.WhyNot(Caps(null, DirtBlock(3)), FillKind.Water, false) == "",
                "FC10b. why a water tile was not filled: no block / in a base / lava without a lava block");
            string line = AIFillCross.Line("dig:5,0", 5, 0, FillKind.Water, "DirtBlock", 2f, 5.7f, "filled", "ground/0");
            Program.Check(line.StartsWith("TUNNEL-FILL trip=dig:5,0 at=(5,0) kind=water item=DirtBlock secs=2.0 walkTiles=11.4 cost=4 ratio=2.85 result=filled"), "FC10c. TUNNEL-FILL: " + line);
        }
        // FC11 3-4a: fill tiles are not in TunnelPlan.walls — the walls consumers read walls only (NeedsPick, Blocks, totalHits, follow
        // blockers, BlindDig, the dest walls), so they say with fills what they say without (sources pinned)
        {
            string cand = S("AIBrain.Candidates.cs"), follow = S("AIBrain.Candidates.Follow.cs"), blind = S("AIBrain.BlindDig.cs"), hand = S("AIBrain.GatherHand.cs");
            Program.Check(cand.Contains("(c.kind == \"dig\" && (PlanC(server, player, c.tile, out _)?.walls.Count ?? 1) > 0)") && !cand.Contains("fills.Count")
                && !follow.Contains(".fills") && blind.Contains("MoveBlindRules.WayNo(plan.walls.Count, plan.fills.Count, plan.path.Count, P, pureWallEnd: pureWall)") && hand.Contains("totalHits") && !hand.Contains(".fills"),
                "FC11. walls consumers (NeedsPick, follow blockers, gather hand hits) read walls/totalHits only while BlindDig checks fills under its separate fill cap");
            // 검수 I1 (HEAD 결정): but "an open walk" is walls 0 AND fills 0 (TunnelPlan.Open) — the open known route (OpenPlanC, its prefetch),
            // the retreat's old leg, the pickup walk, the chest errand's near walk; none of them reads walls == 0 as open any more. With the
            // switch off fills is empty: Open = walls == 0 (merge-search crossfill C6 on the real plans)
            string prep = S("AIBrain.Preparation.cs"), combat = S("AICombat.cs"), gather = S("AIBrain.Candidates.Gather.cs"), inv = S("AIInventory.cs");
            Program.Check(prep.Contains("if (dig == null || dig.Open) return dig;") && prep.Contains("dig == null || dig.Open) yield break;") && !prep.Contains("dig.walls.Count == 0")
                && combat.Contains("TunnelPlan.RetreatWantsWalk(_oldDig.Result)") && S("AITunnel.cs").Contains("public static bool RetreatWantsWalk(TunnelPlan dig) => dig != null && (!dig.Open || ") && combat.Contains("if (plan == null || !plan.Open) { Finish(SkillStatus.Failed, plan == null ? why : $\"열린 길 없음({plan.BlockCountFill()})\"); return false; }")
                && !combat.Contains("_oldDig.Result.walls.Count > 0")
                && inv.Contains("bool openStand = !wallStand && plan.Open && AIChestWay.Reaches(plan) && plan.breaks.Count == 0;"),
                "FC11b. 검수 I1: the open-walk readers ask TunnelPlan.Open (walls 0 and fills 0) — a way that fills water is never said or walked as an open way");
        }
        X2();
        X3();
        X4();
        X5();
        X6();
        X7();
        Review();
    }

    // FC12 (X2) the planner's wiring: the fill tile read only with caps, priced in CostOf, kept apart in FillNext (before the walls'
    // branch), its kind in TileFact.Equals (S9), noFill its own merge group and never the shared trees (M3), the fill tile a closed plan
    // meets is water for the front facts; PathBreak.Fill's word. The run on real plans: merge-search-tests crossfill.
    static void X2()
    {
        string t = TunnelSrc();
        int cut = t.IndexOf("// --------------------------------------------------------------------------------------------- tunnel skill", StringComparison.Ordinal);
        string planner = cut > 0 ? t.Substring(0, cut) : t;
        int fillNext = planner.IndexOf("private bool FillNext(", StringComparison.Ordinal);
        int fillBranch = planner.IndexOf("if (f.Break == PathBreak.Fill) { if (ReferenceEquals(to.fills, TunnelPlan.NoFills)) to.fills = new List<(int2, FillKind)>(); to.fills.Add((t, f.Fill)); return true; }", StringComparison.Ordinal);   // (검수 S10: the shared empty list until the first fill tile)
        int wallsAdd = planner.IndexOf("to.walls.Add((t, f.Object, hits));", StringComparison.Ordinal);
        Program.Check(planner.Contains("else if (FillCaps != null)") && planner.Contains("if (AIFillCross.Fillable(FillCaps, f.Fill, t.x, t.y)) { f.Break = PathBreak.Fill;")
            && planner.Contains("if (f.Break == PathBreak.Fill) return f.Cost;") && fillNext > 0 && fillBranch > fillNext && wallsAdd > fillBranch
            && planner.Contains("&& Fill == other.Fill &&") && planner.Contains("(int damage, bool walkOnly, bool noExplosive, bool noFill, bool allowEdge)")
            && planner.Contains("if (noFill) useShared = false;") && planner.Contains("if (noFill && f.Break == PathBreak.Fill) { visited.Add(t); return -1; }")
            && planner.Contains("if (noFill && f.Break == PathBreak.Fill) return -1;") && planner.Contains("(f.Break == PathBreak.None || f.Break == PathBreak.Fill)) { NoteFillWhy(x, y, f.Fill, f.WaterOverGround); return AIWindowLeg.Block.Water; }"),
            "FC12. X2 wiring: a fill tile only with the batch's caps, CostOf prices it, FillNext puts it in fills (never walls), Equals has its kind, noFill its own group and search");
        Program.Check(AIPathBreak.Label(PathBreak.Fill) == "메울 칸" && AIPathBreak.Label(PathBreak.None) == "벽" && (byte)PathBreak.Fill == 3,
            "FC12b. PathBreak.Fill = 3, its word 메울 칸");
        string game = S("AIFillCrossGame.cs");
        Program.Check(!game.Contains("if (!On) return null;") && !game.Contains("AIBaseArea.CoverTest()") && game.Contains("return (x, y) => AIShareBases.IndexAt(bases, x, y, AIShareRules.TidyRadius) >= 0;"),
            "FC12c. the capture: always (no switch); a base tile by the shared judgement (the main base's range with its moat, else the share radius; 기지범위-판정-통일), the bases read once (M9)");
    }

    // FC13 (X3) the walk: the first of walls and fill tiles; a fill child (PlaceSkill FillMode from the tile before) watched from the walk
    // (M1), its end (TUNNEL-FILL, the ban, planned again); ForTile's fill rule before the water rule (M10); the press check and the success
    // with no record (M2·M4); a rest leg with a fill tile planned again; the switch (crossfill.on / .old, default off; the hook only on)
    static void X3()
    {
        string t = TunnelSrc(), ts = S("AITunnelSkill.cs"), place = S("AIPlace.cs"), dec = S("AIDecisions.cs");
        Program.Check(ts.Contains("if (plan.walls.Count == 0 && plan.fills.Count == 0)") && ts.Contains("bool fillFirst = fIdx >= 0 && fIdx < (wIdx < 0 ? int.MaxValue : wIdx);")
            && ts.Contains("_child = new PlaceSkill(_crossItem, at, false, stand) { FillMode = true, Key = $\"crossfill:{at.x},{at.y}\" };")
            && ts.Contains("string cut = AIFillCross.WatchCut(cps.Presses, bi.secondary, now - _child.StartTime);")
            && ts.Contains("if (_crossChild)") && ts.Contains("return CrossFailed(server, player, now, at, _crossKind, c.Reason, cellFault);")
            && t.Contains("if (banFill != null && f.Break == PathBreak.Fill && cost >= 0 && banFill(t, f.Fill))")
            && ts.Contains("banFill: BanFillNow") && ts.Contains("foreach (var f in _plan.fills) if (left.Contains(f.p)) return false;"),
            "FC13. X3 walk: the first of walls and fill tiles, the fill child from the tile before (a bridge first: AIFillCross.Pick), the watch, the ban as a closed cell, a rest leg with a fill tile planned again");
        int ft = place.IndexOf("if (fillMode) { string fw = FillFault(tr, f, item, groundFix);", StringComparison.Ordinal), wr = place.IndexOf("bool water = AIFarm.IsWater(tr, f) && !IsLava(tr, f);", StringComparison.Ordinal);
        int tick = place.IndexOf("private BodyInput FillTick(", StringComparison.Ordinal), tickEnd = tick < 0 ? -1 : place.IndexOf("private string SpotText()", tick, StringComparison.Ordinal);
        string fillTick = tick > 0 && tickEnd > tick ? place.Substring(tick, tickEnd - tick) : "";
        Program.Check(ft > 0 && wr > ft && place.Contains("if (have < _before && FillMode && _target.HasValue) return FillTick(server, now);")
            && place.Contains("if (secondary && !_pressSent && FillMode && _target.HasValue)") && fillTick.Contains("AIFillCross.Filled(c.Walkable, c.HasWall)")
            && !fillTick.Contains("NotePlaced") && !fillTick.Contains("AIPlacedWallBook") && !fillTick.Contains("Placed("),
            "FC13b. X3 place: ForTile's fill rule before the water rule (M10), the tile read before each press (M2), done by walkable + no wall, no placed-wall / edge / goal record (M4)");
        // the ground fix's fill (G3): the keep-open check skipped only for GroundFix + FillMode on a press that makes ground, at the spot
        // and right before the press; the one-wall-press lock and the read before each press stay; the route fill and the dig fill never set it
        string dig = S(Path.Combine("Core", "AIDigFill.cs")), fcg = S("AIFillCrossGame.cs");
        Program.Check(place.Contains("if (g.wallAccess != null && !(groundFix && fillMode && GroundFixPress(tr, anchor, item)) && g.wallAccess.Blocks(anchor.x, anchor.y, size.x, size.y))")
                      && place.Contains("if (!(GroundFix && FillMode && AIPlaceSpot.GroundFixPress(live, _spot.anchor, _item)) && access.Blocks(_spot.anchor.x, _spot.anchor.y, _spot.size.x, _spot.size.y))")
                      && place.Contains("if (now < press.Until)") && place.Contains("press.Until = _pressAt + 0.8f;") && place.Contains("var pv = FillNow(server);")
                      && place.Contains("bool makes = groundFix ? AIFillCrossGame.GroundFillOf(item, out _) : AIFillCrossGame.MakesGround(item);")
                      && place.Contains("public static bool GroundFixPress(AITileReader tr, int2 f, ObjectID item) => !AIFillCrossGame.IsBridge(item) && FillFault(tr, f, item, true) == null;")
                      && place.Contains("if (GroundFix && WaterTop(server)) { WaterStop = true;")
                      && fcg.Contains("if (info.tileType == TileType.ground || info.tileType == TileType.wall && MakesGround(item))")
                      && !t.Contains("GroundFix") && !ts.Contains("GroundFix") && !dig.Contains("GroundFix"),
            "FC13d. ground fix fill: wallAccess skipped only for GroundFix + FillMode on a pit / water press that makes ground (spot and press); the press lock and FillNow kept; a ground tile item only with GroundFix; water on top stops it; the route and dig fills unchanged");
        Program.Check(!dec.Contains("crossfill.") && dec.Contains("if (AITunnel.PlanBatch.FillCapsFor == null) AITunnel.PlanBatch.FillCapsFor = AIFillCrossGame.Capture;"),
            "FC13c. no crossfill switch: the capture hook is set at the first refresh");
    }

    // FC14 (X4) blocks short (3-3, M8): checked at the plan job's end — the route's fill tiles against the bag (Enough), the plan with them
    // closed once more (noFill), its way with the fact or none with the fact in the reason; the option's fill sentence; the why of water
    // not filled beside the target-side facts. The run on real plans: merge-search-tests crossfill C5.
    static void X4()
    {
        string t = TunnelSrc(), cand = S("AIBrain.Candidates.cs");
        int fill = t.IndexOf("if (!noFill && FillShort()) { phase = 12; break; }", StringComparison.Ordinal);
        Program.Check(fill > 0 && t.Contains("noFillJob = new PlanJob(batch, target, damageOverride, allowEdge, false, false, walkOnly, noExplosive, closeWall, legHint, true, banFill, strictEdge);")
            && t.Contains("if (noFillJob != null) FillShortResult();") && t.Contains("AIFillCross.ShortWords(w, p, l, need, have)") && t.Contains("AIFillCross.RoundWords(w, p, l, r.path.Count - plan.path.Count, need, have)")
            && !cand.Contains("FillNote()") && t.Contains("{ NoteFillWhy(x, y, f.Fill, f.WaterOverGround); return AIWindowLeg.Block.Water; }"),
            "FC14. X4: the blocks checked at the plan job's end (PlanC and the walk the same), the plan with fills closed (its own search), the facts (way round / none), no fill sentence appended to the options, the why of water left");
        Program.Check(AIFillCross.CrossSentence(0, 0, 0, 9) == "" && AIFillCross.CrossSentence(2, 0, 0, 30) == " 물 2칸 메우고 지나감(블록 2개 씀, 가방 30개)."
            && AIFillCross.WordObj(FillKind.Pit) == "구덩이를" && AIFillCross.WordObj(FillKind.Water) == "물을",
            $"FC14b. the option's fill sentence ('{AIFillCross.CrossSentence(2, 0, 0, 30)}'; none without a fill tile)");
    }

    // FC15 (X5) the words: move hint and 200-block tidy rules live in brief.md; report adds no move_hint or stash_hint/how prose
    static void X5()
    {
        string rep = S("AIPlanReport.cs"), bt = S("AIPlanner.BagTidy.cs"), coreTidy = S("Core/AIBagTidy.cs"), dec = S("AIDecisions.cs"), brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")), sel = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief-select.md"));
        Program.Check(brief.Contains("블록은 건너기용으로 200개까지 들고 다님(초과분 자동 보관, stash 지정 우선)")
            && !coreTidy.Contains("HowFor(") && !coreTidy.Contains("HintJson(") && !coreTidy.Contains("StashHint"),
            "FC15. 200-block fill-keep rule lives in brief.md; report code drops tidy_ask.how and stash_hint prose");
        string rg = S("Core/AIReportGear.cs");
        Program.Check(!rep.Contains("move_hint\\\":") && brief.Contains("기지 밖 물은 다리 우선/블록, 구덩이는 블록 메우기") && brief.Contains("블록은 건너기용으로 200개까지 들고 다님")
            && sel.Contains("기지 밖 물·구덩이 블록 메우기")
            && bt.Contains("Fallback = BagTidyFallbackKind.PutAndKept, PutRows = BagTidyDraft.CopyRows(put), KeptRows = TakeKept()")
            && rg.Contains("AIBagTidy.PutTopJson(draft.PutRows, E) + keptJson") && rg.Contains("AIBagTidy.PutPart(draft.PutRows, E)")
            && !dec.Contains("blockkeep."),
            "FC15b. X8: move hint and 200-block tidy rule in brief.md·brief-select.md; report emits no move_hint or stash_hint; PutTopJson/PutPart carry values only");
    }

    // FC16 (X6) the tidy keeps 200 fill blocks (4-2, 12절): their share (KeepShare over the bag's fill blocks) is a default keep — at every
    // tidy that keeps a kind (T1, T2, Idle; the old table too), with the plan's need / the widen keep on top; the LLM's stash wins (12절 3:
    // under 200 too); Front / StepEnd keep everything as before; FillKeep 0 = before
    static void X6()
    {
        TidyItem Row(int bag, int fill, int need = 0, bool on = true, int stash = AIBagStash.NoStash) => new TidyItem { Item = "DirtBlock", Kind = ShareKind.Block, Bag = bag, PlanNeed = need, On = on, Stash = stash, FillKeep = fill };
        int s1 = AIShareRules.SurplusOf(Row(250, 200), AIShareRules.TidyAt.T1), s2 = AIShareRules.SurplusOf(Row(250, 200), AIShareRules.TidyAt.T2), s3 = AIShareRules.SurplusOf(Row(250, 200), AIShareRules.TidyAt.Idle);
        int st0 = AIShareRules.SurplusOf(Row(250, 200, 0, true, 0), AIShareRules.TidyAt.T2), st30 = AIShareRules.SurplusOf(Row(250, 200, 0, true, 30), AIShareRules.TidyAt.T2), stF = AIShareRules.SurplusOf(Row(250, 200, 0, true, AIBagStash.AllStay), AIShareRules.TidyAt.T2);
        int front = AIShareRules.SurplusOf(Row(250, 200), AIShareRules.TidyAt.Front), widen = AIShareRules.SurplusOf(Row(300, 200, 60), AIShareRules.TidyAt.T1), none = AIShareRules.SurplusOf(Row(250, 0), AIShareRules.TidyAt.T2);
        var oldPut = AIShareRules.TidyPlan(new List<TidyItem> { Row(250, 200, 0, false) }, null, AIShareRules.TidyAt.T2);
        var oldNone = AIShareRules.TidyPlan(new List<TidyItem> { Row(250, 0, 0, false) }, null, AIShareRules.TidyAt.T2);
        Program.Check(s1 == 50 && s2 == 50 && s3 == 50 && st0 == 250 && st30 == 220 && stF == 0 && front == 0 && widen == 40 && none == 250
            && oldPut.Count == 1 && oldPut[0].Put == 50 && oldPut[0].Keep == 200 && oldNone.Count == 1 && oldNone[0].Put == 250 && oldNone[0].Keep == 0,
            $"FC16. the 200 kept at T1 / T2 / Idle ({s1}/{s2}/{s3} put of 250), the stash wins (true {st0}, 30 left {st30}, false {stF}), Front as before ({front}), the widen need on top ({widen} of 300), FillKeep 0 as before ({none}); the old table too ({(oldPut.Count > 0 ? oldPut[0].Put : -1)} put, keep {(oldPut.Count > 0 ? oldPut[0].Keep : -1)})");
        int left = -1; int a = AIBlockCarry.KeepShare(150, ref left), b = AIBlockCarry.KeepShare(100, ref left), c = AIBlockCarry.KeepShare(80, ref left);
        Program.Check(a == 150 && b == 50 && c == 0, $"FC16b. 200 together over the kinds (150 + {b} + {c}) — Q1 '종류 상관없이 합쳐'");
        string tidy = S("AIShare.Tidy.cs");
        Program.Check(tidy.Contains("if (AIFillCrossGame.IsFillBlock(kv.Key)) row.FillKeep = AIBlockCarry.KeepShare(available, ref fillLeft);") && !tidy.Contains("keepFill"),
            "FC16c. ReadTidyItems (every tidy: T1, T1Host, T2, Idle, Front, StepEnd, the forecast) sets the fill share");
    }

    // FC17 (X7) the take before leaving (4-3 · 4-4 · 12절): below 150 up to 200; not when this plan put fill blocks away (stash true / a number,
    // store / drop — a stash false is no put); the kind of the walls seen round the destination when a chest holds it, else the most in the
    // chests; the chests nearest first; the wiring (the leaving base's chests and fill blocks only: S6; the plan's end T1 too)
    static void X7()
    {
        Program.Check(AIBlockCarry.Want(149) == 51 && AIBlockCarry.Want(150) == 0 && AIBlockCarry.Want(0) == 200 && AIBlockCarry.Want(-3) == 200,
            "FC17. below 150 taken up to 200; 150 or more: none (사용자 문턱 150)");
        Func<string, bool> fill = n => n == "WallDirtBlock" || n == "WallStoneBlock";
        bool put1 = AIBlockCarry.PlanPutsBlocks(new[] { ("gather", "CopperOre"), ("store", "WallDirtBlock") }, null, fill);
        bool put2 = AIBlockCarry.PlanPutsBlocks(new[] { ("drop", "WallStoneBlock") }, null, fill);
        bool put3 = AIBlockCarry.PlanPutsBlocks(null, new[] { ("WallDirtBlock", 0) }, fill), put4 = AIBlockCarry.PlanPutsBlocks(null, new[] { ("WallDirtBlock", 40) }, fill);
        bool no1 = AIBlockCarry.PlanPutsBlocks(null, new[] { ("WallDirtBlock", AIBagStash.AllStay), ("WallDirtBlock", AIBagStash.NoStash) }, fill), no2 = AIBlockCarry.PlanPutsBlocks(new[] { ("store", "CopperBar") }, new[] { ("Torch", 0) }, fill);
        Program.Check(put1 && put2 && put3 && put4 && !no1 && !no2, "FC17b. the plan put fill blocks away (store / drop / stash true / a number): no take this plan (12절 3); a stash false, another item: taken as usual");
        var stock = new Dictionary<string, int> { ["WallDirtBlock"] = 300, ["WallStoneBlock"] = 90 };
        string k1 = AIBlockCarry.PickKind(new Dictionary<string, int> { ["WallStoneBlock"] = 40, ["WallDirtBlock"] = 10 }, stock);
        string k2 = AIBlockCarry.PickKind(new Dictionary<string, int> { ["WallSandBlock"] = 99 }, stock);
        string k3 = AIBlockCarry.PickKind(null, new Dictionary<string, int>());
        Program.Check(k1 == "WallStoneBlock" && k2 == "WallDirtBlock" && k3 == "", $"FC17c. the kind: the walls seen round the destination when a chest holds it ({k1}), else the most in the chests ({k2}), none ('{k3}') — Q3");
        var takes = AIBlockCarry.Takes(new List<(int x, int y, string item, int may)> { (1, 1, "WallDirtBlock", 30), (2, 2, "WallStoneBlock", 99), (3, 3, "WallDirtBlock", 100) }, "WallDirtBlock", 51);
        Program.Check(takes.Count == 2 && takes[0] == (1, 1, 30) && takes[1] == (3, 3, 21), "FC17d. the take over the chests nearest first (30 + 21 of 51)");
        string sh = S("AIPlanner.Share.cs"), game = S("AIFillCrossGame.cs");
        int dep = sh.IndexOf("if (tidy != null && tidy.Count > 0) S.Plan.InsertBefore(S.Plan.IndexOf(st), tidy, AIPlanShare.Tidy);", StringComparison.Ordinal), rf = sh.IndexOf("var refill = BlockRefill(server, player, st, leavesHere ? sb.X : mx, leavesHere ? sb.Y : my, me, \"leave\");", StringComparison.Ordinal);
        Program.Check(dep > 0 && rf > dep && sh.Contains("refill = BlockRefill(server, player, null, mainB.x, mainB.y, AIBody.Pos(server, player), \"T1\");") && !sh.Contains("AIFillCrossGame.KeepOn")
            && game.Contains("if (!AIShareBases.InBaseAt(bx, by, c.tile.x, c.tile.y, AIShareRules.TidyRadius)) continue;") && game.Contains("IsFillBlock(kv.Key)") && game.Contains("AIBaseWiden.BlocksTakeable(mem,")
            && game.Contains("if (!AITravel.TryGetObservedTile(t, out var obs)) continue;"),
            "FC17e. the wiring: after the deposit and the T2 tidy before a leaving step, and at the plan's end T1; the leaving base's chests (an outpost too) and fill blocks only (S6), the widen take's filters; the walls round the destination from seen tiles only");
    }

    // ---- code-review.md (2026-11-24) 반영: FR1 (I2 · S1 · S8) the destination's tile read for real, a store with no item, the running count
    static void Review()
    {
        bool a = AIBlockCarry.DestTile("tile:40,-60", out int ax, out int ay), b = AIBlockCarry.DestTile("chest:WoodenChest@3,4", out int bx, out int by);
        bool c = AIBlockCarry.DestTile("rect:0,0,10,4", out int cx, out int cy), d = AIBlockCarry.DestTile("base", out _, out _), e = AIBlockCarry.DestTile(null, out _, out _);
        bool f = AIBlockCarry.DestTile("chest:12, -34", out int fx, out int fy), g = AIBlockCarry.DestTile("ore:TinOre@-7,9", out int gx, out int gy), h = AIBlockCarry.DestTile("어딘가", out _, out _);
        Program.Check(a && (ax, ay) == (40, -60) && b && (bx, by) == (3, 4) && c && (cx, cy) == (5, 2) && !d && !e && f && (fx, fy) == (12, -34) && g && (gx, gy) == (-7, 9) && !h,
            $"FR1. 검수 I2: the destination tile — tile:40,-60 ({ax},{ay}), chest:ID@3,4 ({bx},{by}), rect centre ({cx},{cy}), chest:12, -34 by the x,y form ({fx},{fy}), ore ({gx},{gy}); base / none / a word: none (the chests' most)");
        Func<string, bool> fill = n => n == "WallDirtBlock";
        Program.Check(AIBlockCarry.PlanPutsBlocks(new[] { ("store", "") }, null, fill) && AIBlockCarry.PlanPutsBlocks(new[] { ("store", (string)null) }, null, fill) && AIBlockCarry.PlanPutsBlocks(new[] { ("store", "none") }, null, fill)
            && !AIBlockCarry.PlanPutsBlocks(new[] { ("drop", "") }, null, fill),
            "FR1b. 검수 S1: a store with no item puts every storable item — blocks too: no take this plan");
        string sh = S("AIPlanner.Share.cs");
        Program.Check(sh.Contains("AIBlockCarry.DestTile(leaving.Where, out int dx, out int dy)") && !sh.Contains("@\"(-?d+)") && sh.Contains("AIBlockCarry.TakeWords(kind, have + taken, t.n, t.x, t.y)")
            && sh.Contains("return k != AIPlanShare.Deposit && k != AIPlanShare.Tidy && k != AIPlanShare.Refill;") && sh.Contains("AIBrain.TryItemPublic(n, out ObjectID id, out _)"),
            "FR1c. the wiring: DestTile (no broken pattern), the running count over chests (S8), the code's deposit / tidy left out (S3), the item words (S2)");
        Review2();
    }

    // FR2 (I3, HEAD 결정): a fill that took the block but left the tile unwalkable fails in SettleSeconds (not 40 s); the second failure of a kind
    // turns that kind off for the walk; the failed cells kept 10 min for the member (no fill tile in its plans: FillCaps.Banned)
    static void Review2()
    {
        Program.Check(!AIFillCross.SettleFailed(2.0f, false) && AIFillCross.SettleFailed(2.6f, false) && !AIFillCross.SettleFailed(9f, true) && AIFillCross.SettleSeconds == 2.5f,
            "FR2. 검수 I3 (가): the block gone and the tile still unwalkable 2.5 s on → failed at once (was the 40 s watch)");
        var kf = new AIFillCross.KindFails();
        bool f1 = kf.Fail(FillKind.Lava), off1 = kf.Off(FillKind.Lava), f2 = kf.Fail(FillKind.Lava), f3 = kf.Fail(FillKind.Lava), w1 = kf.Fail(FillKind.Water);
        Program.Check(!f1 && !off1 && f2 && !f3 && kf.Off(FillKind.Lava) && !kf.Off(FillKind.Water) && !w1 && kf.AnyOff && !kf.Off(FillKind.None),
            "FR2b. 검수 I3 (나): the second lava failure of a walk turns lava off for it (water still on)");
        var me = new WayMemoryTests.Me(); var mem = new AIWayMemory(); mem.NoteFill(me, 3, 4, FillKind.Water, "게임 거절", false);
        me.T = 550f; var b1 = mem.FillBans(me); me.T = 601f; var b2 = mem.FillBans(me);
        var caps = new FillCaps { Banned = (x, y) => b1.Cells.Contains((x, y)) }; caps.Items.Add(new FillItem(1, 9, false, true, true, false));
        Program.Check(b1.Cells.Contains((3, 4)) && !b1.Cells.Contains((4, 3)) && b2.Cells.Count == 0 && !AIFillCross.Fillable(caps, FillKind.Water, 3, 4) && AIFillCross.Fillable(caps, FillKind.Water, 5, 4)
            && AIFillCross.WhyNot(caps, FillKind.Water, false, true) == "전에 메우지 못한 칸",
            "FR2c. 검수 I3 (다): a failed cell kept 10 min in the member's failure memory — no fill tile in its plans, then forgotten");
        string t = S("AITunnelSkill.cs"), place = S("AIPlace.cs"), game = S("AIFillCrossGame.cs");
        Program.Check(t.Contains("bool kindOff = cellFault && _kindFails.Fail(k);") && t.Contains("_kindFails.AnyOff && _kindFails.Off(k)") && t.Contains("AIWayLayer.Memory.NoteFill(_who, at, k, why, kindOff);")
            && place.Contains("if (AIFillCross.SettleFailed(now - _lessAt, false))") && game.Contains("var bans = AIWayLayer.Memory.FillBans();") && game.Contains("if (bans.Cells.Count > 0) caps.Banned = (x, y) => bans.Cells.Contains((x, y));"),
            "FR2d. the wiring: the walk's kind-off closer, the member's failure memory written on a failure and read by the capture, the place child's settle check");
        Review3();
    }

    // FR3 (HEAD 결정: take 단계는 code-take 종류를 따로): the refill is its own soft code kind — no tidy failure mark, no tidy_ask cut, no
    // '넣음' record, not the plan's take (T1 / T3 keep no taken + 200), no T1 after it
    static void Review3()
    {
        var q = new AIPlanQueue();
        var a = new PlanStep("gather", "Wood", 5); var r = new PlanStep("take", "WallDirtBlock", 60, "chest:1,2");
        q.Set("llm", new List<PlanStep> { a }); q.InsertBefore(q.Count, new List<PlanStep> { r }, AIPlanShare.Refill);
        Program.Check(AIPlanCode.Soft(AIPlanCode.Refill) && AIPlanShare.Refill == "refill" && q.KindOf(r) == AIPlanShare.Refill && AIPlanCode.ReportMark(AIPlanCode.Refill) == " (코드: 건너기 블록 채우기)"
            && !AIPlanShare.T1(true, false, true, AIPlanShare.Refill) && AIPlanShare.T1(true, false, true, null),
            "FR3. the block refill is its own soft code kind (passed over when it cannot go), said '(코드: 건너기 블록 채우기)', no T1 after it");
        string sh = S("AIPlanner.Share.cs"), rules = S(Path.Combine("Core", "AIShareRules.cs"));
        Program.Check(sh.Contains("S.Plan.InsertBefore(S.Plan.IndexOf(st), refill, AIPlanShare.Refill);") && sh.Contains("S.Plan.InsertBefore(S.Plan.Count, refill, AIPlanShare.Refill);")
            && !sh.Contains("refill, AIPlanShare.Tidy") && !sh.Contains("tidy.AddRange(refill)") && sh.Contains("if (kind == AIPlanShare.Tidy && st != null) { try { AIShare.TidyFailed(")
            && rules.Contains("ended.RemoveAll(s => plan.KindOf(s) == AIPlanCode.Refill);"),
            "FR3b. the wiring: both inserts as Refill (the tidy-only marks — TidyFailed, T1Plan, TidyPut — stay on Tidy), the plan's takes leave it out");
        Review4();
    }

    // FR4 (code-review-2.md R1~R5): the kind turned off kept 10 min too; the book takes the tile's faults only; the why of a banned cell
    // passed; T1's tidy with only the refill after it is the last (tidy_ask rule as before); the same-cell stop said as a stop
    static void Review4()
    {
        var me = new WayMemoryTests.Me { T = 100f }; var mem = new AIWayMemory(); mem.NoteFill(me, 1, 1, FillKind.Lava, "게임 거절", true);
        me.T = 300f; var k1 = mem.FillBans(me).Kinds; me.T = 701f; var k2 = mem.FillBans(me).Kinds;
        var caps = new FillCaps { KindOff = k => k1.Contains(k) }; caps.Items.Add(new FillItem(4, 9, false, true, false, true));
        Program.Check(k1.Contains(FillKind.Lava) && k2.Count == 0 && !caps.Can(FillKind.Lava) && caps.Can(FillKind.Water) && !AIFillCross.Fillable(caps, FillKind.Lava, 1, 1)
            && AIFillCross.WhyNot(caps, FillKind.Lava, false).StartsWith("전에 용암을 메우지 못해 10분"),
            "FR4. 재검수 R1: a kind turned off in a walk is kept 10 min for the member (no tile of it in its plans), then on again");
        string t = TunnelSrc(), ts = S("AITunnelSkill.cs"), sh = S("AIPlanner.Share.cs"), place = S("AIPlace.cs");
        Program.Check(ts.Contains("bool kindOff = cellFault && _kindFails.Fail(k);") && ts.Contains("if (cellFault) try { AIWayLayer.Memory.NoteFill(_who, at, k, why, kindOff); } catch { }")
            && ts.Contains("\"가방에 이 칸을 메울 블록 없음\", false); return false; }") && ts.Contains("bool cellFault = c is PlaceSkill fps && (fps.TileFault || fps.FillCellFault) || _crossCutPresses;")
            && place.Contains("FillCellFault = true; return Finish(") && S("Core/AIFillCross.cs").Contains("caps.Banned?.Invoke(x, y) == true") && t.Contains("batch.FillCaps.Banned?.Invoke(vt.x, vt.y) == true") && ts.Contains("_banWhy = twice ? $\"{cellWords} — 같은 칸 두 번째라 걸음을 멈춤\"")
            && sh.Contains("kind == AIPlanShare.Tidy && OnlyRefillAfter()) S.BagStash.T1Plan = \"\";"),
            "FR4b. 재검수 R2~R5: the book takes the tile's faults (refused, a wall, no ground, 4 presses) — not a missing block, a stand, the time; the banned cell's why passed; T1's tidy before the refill is the last; the stop said as a stop");
        Live1();
    }

    // FL1 (crossfill2, 실기 live-result C1~C3): with the switch on the no-way reason says every kind that stopped it (unseen ground, water not
    // filled and why, water over ground, tool-short walls — the tool-short words kept); a fill cut with its walk writes its TUNNEL-FILL line
    // (cut / cut-filled, the tile as it is); water over ground is no way (plan and walk alike). The real plans: merge-search crossfill C7
    static void Live1()
    {
        string t = TunnelSrc(), ts = S("AITunnelSkill.cs"), tr = S("AITileReader.cs");
        Program.Check(t.Contains("if (!allCapped && batch.FillCaps != null)") && t.Contains("parts.Add($\"아직 못 본 곳을 지나야 함(경계 {unknown}칸)\");")
            && t.Contains("parts.Add($\"도구 부족 벽 {toolShortN}개({plan.toolShortExample}, 추정 피해 {plan.damage})\");") && AIOutcomes.ToolShortText("뚫을 수 있는 길 없음: 도구 부족 벽 3개(X, 추정 피해 20)"),
            "FL1. C1: the switch on — the no-way reason lists the unseen ground, the water left (why), water over ground and the tool-short walls (off: the old one-reason words)");
        Program.Check(ts.Contains("filled ? \"cut-filled\" : \"cut\"") && ts.Contains("if (_crossChild && _child != null)"),
            "FL1b. C2: a fill cut with its walk logs TUNNEL-FILL result=cut / cut-filled with the tile's layers (every block put is counted)");
        Program.Check(t.Contains("if (f.Walkable && cell.HasWater && !cell.HasBridge) { f.Walkable = false; f.WaterOverGround = true; return f; }")
            && t.Contains("WaterOverGround == other.WaterOverGround") && tr.Contains("case TileType.water: c.HasWater = true; break;") && tr.Contains("case TileType.bridge: c.HasBridge = true; break;"),
            "FL1c. C3: water over ground (no bridge) is always blocked in ReadFact — the plan does not walk the body into it");
        Live2();
    }

    // FL2 (crossfill2 C4, 실기 4-2): a tile goal on a remembered chest / station (or an object in view) is walked to from its side (SideStands),
    // as the object places are — not the tile itself (its ground reads walkable; the walk ended "길 없음" a tile short)
    static void Live2()
    {
        string p = S("AIPlaces.cs");
        Program.Check(p.Contains("if (tr.Walkable(t.Center) && !ObjectOnTile(server, player, t.Center)) t.Stands.Add(t.Center); else SideStands(tr, me, t.Center, t.Stands);")
            && p.Contains("if (tr.Walkable(tile) && !ObjectOnTile(server, player, tile)) t.Stands.Add(tile); else SideStands(")
            && !p.Contains("AIFillCrossGame.On") && p.Contains("RememberedObjects())).ContainsKey(t)) return true;") && p.Contains("AIObjects.OccupiedInView(server, player))).Contains(t)"),
            "FL2. C4: a tile goal on a chest / station ends beside it (remembered or in view) — the goto and the one-tile walk (WalkTo)");
        Live3();
    }

    // FL3 (crossfill2 C5 · X8): a tile out of view last seen blocked whose layers read walkable now is priced StaleCost with the switch on (off:
    // shut as before; the real plans: merge-search crossfill C8); FillCost 1 + 3 from the live run; the time estimate counts the fills (S7)
    static void Live3()
    {
        string t = TunnelSrc();
        Program.Check(t.Contains("AITravel.TryGetObservedTile(t, out var obs)") && !t.Contains("StaleBlocked") && !t.Contains("TUNNEL-STALE") && !t.Contains("FillCaps.StaleWhy"),
            "FL3. out-of-view tiles rely solely on AITravel memory with no StaleBlocked/TUNNEL-STALE peek path");
        Program.Check(t.Contains("+ fills.Count * (AIFillCross.FillCost - 1), totalHits);") && AIFillCross.FillCost == 4,
            "FL3b. X8: FillCost 1 + 3 (TUNNEL-FILL mean 0.46 s, 173 fills), the estimate counts FillCost walking tiles a fill tile (S7; none: as before)");
        Live4();
    }

    // FL4 (crossfill2, 사용자 결정 2026-11-25 "줍기와 물러나기 할때도 필요하면 메우면서 가는게 빠르면"): with crossfill on, a dropped item across water
    // is a dig choice when the plan fills (the cheapest way by its cost: walking, digging and filling in one estimate); the retreat that fills (no wall
    // mined: TunnelSkill.WallsClosed) only when its time with the fills is shorter than the open way round or there is none. Off: fills are none —
    // as before
    static void Live4()
    {
        string g = S("AIBrain.Candidates.Gather.cs"), cb = S("AIBrain.Candidates.Combat.cs"), act = S("AIActions.cs"), t = TunnelSrc(), ts = S("AITunnelSkill.cs");
        Program.Check(g.Contains("if (plan == null || plan.Open || BreaksBesideOpenWay(server, player, t, plan)) continue;")
            && g.Contains("if (plan.breaks.Count > 0 || (plan.walls.Count == 0 && plan.fills.Count > 0)) OpenPlanC(server, player, t, out _);"),
            "FL4. the pickup across water: a dig choice when its plan fills (off: no fill tile — as before)");
        Program.Check(cb.Contains("if (!doorWay && !(cur is TunnelSkill rft && !rft.IsFastWalk && rft.FillRetreat && rft.Key == $\"dig:{spawn.x},{spawn.y}\"))") && cb.Contains("if (TunnelPlan.FillRetreat(fp, openWay ? rp : null))")   /* crossfill2 F2: the rule in TunnelPlan (merge-search crossfill C10 runs it) */
            && t.Contains("fill != null && fill.fills.Count > 0 && fill.walls.Count == 0 && fill.breaks.Count == 0\n        && (open == null || fill.EstimatedSeconds < open.EstimatedSeconds);")
            && cb.Contains("digFillOnly = true") && act.Contains("{ CloseWall = c.digFillOnly ? TunnelSkill.WallsClosed : null, EdgeOk = c.digEdgeOk,") && ts.Contains("WallsClosed = (p, o) => o != ObjectID.None;"),
            "FL4b. the retreat that fills: no wall, nothing broken, faster than the open way round (the fill time counted) — a walk that mines no wall");
        // FL4c (crossfill2 F1, 실기 3 P1:2410→2416): far leg on — the walking retreat's open way is not a pocket's leg (TunnelPlan.ShutLeg: gateFront and
        // the front gate not Open) unless the home map has my way; the walk itself: a pocket's leg ends it with the facts, a front leg is walked to
        // its gate (not straight to the point past it), and the straight walk while the old way's plans run waits for them when it finds no way.
        {
            string cbt = S("AICombat.cs");
            Program.Check(t.Contains("public bool ShutLeg => partial && gateFront && !front.Open;") && t.Contains("public static bool WalkOpen(TunnelPlan open, bool homeReady) => open != null && (!open.ShutLeg || homeReady);")
                && cbt.Contains("if (plan.ShutLeg) { Finish(SkillStatus.Failed, $\"열린 길 없음(아는 땅 끝 ({plan.gate.x},{plan.gate.y})에서 막힘: {plan.frontWords})\"); return false; }")
                && cbt.Contains("if (plan.partial || needsWaypoint)")
                && cbt.Contains("(planFrom, plan.path), out int2 leg)")
                && cbt.Contains("return StartWalk(server, player, now, opos, leg, true);")
                && cbt.Contains("if (!done && _oldWaiting)   // crossfill2 F1: the plans' leg decides") && cbt.Contains("if (_child != null || _straightFailed) return true;")
                && cbt.Contains("_oldWaiting = false; _straightFailed = false;"),
                "FL4c. far leg on: a pocket's leg is no open way for the walking retreat (unless the home map has one); the walk ends there with the facts, walks a confirmed part of an open front leg without declaring arrival, and waits for the old way's plans when the straight walk finds no way");
        }
        // FL4d (crossfill2 code-review-5 I1·M1·M2·M3·M6, HEAD 결정 2026-11-25): far leg on — a pocket's leg goes back to the old edge gate's leg of the
        // same search (OldLeg's route: PlanJob keeps it beside a ShutLeg plan, TunnelPlan.edgeLeg) for the walking retreat's option and its walk alike
        // (TunnelPlan.RetreatWalk), and for the retreat that fills (RetreatLeg: the option and TunnelSkill); none: as before (no open way, the fill
        // retreat). M1: the blocks line says the walking plan's pocket; M2: kept by the home map, the option reads the home map's way; M6: the wait
        // for the old way's plans after the straight walk failed is capped
        // (merge-search crossfill C10 runs the plans: the band, the live arena's 3-high box with no old edge leg, a pocket with one)
        {
            string cbt = S("AICombat.cs"), prep = S("AIBrain.Preparation.cs"), hp = S("AIHomePath.cs");
            Program.Check(t.Contains("public TunnelPlan RetreatLeg => ShutLeg && edgeLeg != null && edgeLeg.walls.Count == 0 && edgeLeg.breaks.Count == 0 ? edgeLeg : this;")
                && t.Contains("if (open == null || !open.ShutLeg) return open;") && t.Contains("if (!fj.Result.Open && !oldInside && oldGate.Found)") && t.Contains("if (shutEdge != null && plan.edgeLeg == null)")
                && ts.Contains("if (!walkedOn && FillRetreat && plan.ShutLeg) plan = plan.RetreatLeg;")
                && cbt.Contains("plan = TunnelPlan.RetreatWalk(plan, () => walkPlan);") && cbt.Contains("internal const float StraightWaitSeconds = 3f;")
                && cbt.Contains("return now - _straightFailedAt <= StraightWaitSeconds ? BodyInput.Idle")
                && cb.Contains("if (rp != null && rp.ShutLeg) rp = TunnelPlan.RetreatWalk(rp, () => PlanC(server, player, spawn, out _, walkOnly: true));")
                && cb.Contains("if (homeWay) rp = homeRoute;") && cb.Contains("(walk != null && walk.ShutLeg ? $\"열린 길 없음(아는 땅 끝 ({walk.gate.x},{walk.gate.y})에서 막힘: {walk.frontWords})\"")
                && cb.Contains("var fp = (openWay ? PlanC(server, player, spawn, out _) : rp)?.RetreatLeg;") && cb.Contains("foreach (var step in AheadRetreat(spawn)) yield return step;")
                && prep.Contains("internal static IEnumerable<int> AheadRetreat(int2 target)")
                && hp.Contains("internal static List<(int x, int y)> ReadyWay(int2 me, int2 rp, int maxTiles, out int total, out bool reached)"),
                "FL4d. a pocket's leg goes back to its old edge leg for the walking retreat's option and walk and for the retreat that fills; none: no open way as before; the blocks line says the pocket, a home-map way is said as the home map's, the wait after a failed straight walk is capped at 3 s");
        }
        Review5();
    }

    // A running fill retreat stays ahead of the other safety rows. A normal dig has no such priority.
    static void Review5()
    {
        bool ContinueFirst(bool filling)
        {
            var cont = new AsmCand { kind = "continue", key = "dig:1,2" };
            var away = new AsmCand { kind = "away", key = "away:far" };
            var a = new AsmInput
            {
                goal = GoalKind.None, curKey = cont.key, curCombat = filling,
                lCont = new List<AsmCand> { cont }, lCombat = new List<AsmCand> { away },
                lFollow = new List<AsmCand>(), lCraft = new List<AsmCand>(), lLife = new List<AsmCand>(),
                lMine = new List<AsmCand>(), lDig = new List<AsmCand>(), lRemember = new List<AsmCand>(),
                lItem = new List<AsmCand>(), lDigExplore = new List<AsmCand>(), lOther = new List<AsmCand>()
            };
            var rows = AICandidateAssembler.Select(a, _ => true, _ => true, out int rejected);
            return rejected == 0 && rows.Count == 2 && rows[0] == (filling ? cont : away) && rows[1] == (filling ? away : cont);
        }
        Program.Check(ContinueFirst(true) && ContinueFirst(false),
            "FR5. only a running fill retreat keeps its dig continuation ahead of the safety rows");
        string t = S("AITunnelSkill.cs"), pol = S("AIWayLayer.Policy.cs"), cb = S("AIBrain.Candidates.Combat.cs"), g = S("AIBrain.Candidates.Gather.cs");
        Program.Check(pol.Contains("ReferenceEquals(preClose, TunnelSkill.WallsClosed)") && t.Contains("if (ReferenceEquals(_preClose, WallsClosed) && plan.breaks.Count > 0)"),
            "FR5b. wiring: fill retreat keeps no-break guard");
        {
            string cd = S("AIBrain.Candidates.cs");
            Program.Check(t.Contains("public bool FillRetreat => ReferenceEquals(_preClose ?? CloseWall, WallsClosed);")
                && cd.Contains("|| cur is TunnelSkill fts && !fts.IsFastWalk && fts.FillRetreat,")
                && AICombatMode.FillRetreatName == "물러나기(싸움을 떠남, 물·구덩이를 메우며)",
                "FR5c. the running fill retreat keeps curCombat and FillRetreatName");
        }
        Review6();
    }

    // FR6 (code-review-3 I4 · S5 · I5): C4: a walk whose target tile shows an object once in
    // view moves its end beside it (the first walk lives); the walk map and the walk child read water over ground as blocked (the plan's rule)
    static void Review6()
    {
        string t = S("AITunnelSkill.cs");
        Program.Check(t.Contains("if (_retargeted || _targetIsWall) return false;") && t.Contains("if (RetargetBeside(server, player)) plan = null;")
            && t.Contains("if (RetargetBeside(server, player)) return NextStep(server, player, now, null);"),
            "FR6. 검수 I4: a walk to a tile holding an object (now in view) ends beside it, at the step and when its walk stops there");
        string tv = S("AITravel.cs");
        Program.Check(tv.Contains("bool blockedObj = objects.Contains(p) && !AIEdge.IsWalkDoorTile(p) && !AIObjects.CritterOnly(player, p);")
            && tv.Contains("bool walk = cell.Walkable && !blockedObj;")
            && tv.Contains("bool og = walk && cell.HasWater && !cell.HasBridge;")
            && tv.Contains("bool ogChanged = og ? s.OverGround.Add(key) : s.OverGround.Remove(key);")
            && tv.Contains("return c.Walkable && c.HasWater && !c.HasBridge;")
            && tv.Contains("w && !(s.OverGround.Count > 0 && s.OverGround.Contains(Cell(p)))")
            && tv.Contains("AIMapWhy.WriteChar(kv.Value, k, og)"),
            "FR6b. water over ground is tracked in OverGround, persisted in why as '~' while Map keeps true, and treated as blocked by KnownWalkable/MapState");
        Review7();
    }

    // FR7 checks that validated single and material plans log TUNNEL-STALE only for missing routes or detours (by count, nearest first),
    // that no-route messages use only the target's visits even in merged material searches, and that fill retreats use the retreat
    // progress rule and stop at each fill.
    static void Review7()
    {
        var build = RoslynRules.Parse("AIBrain.Loop.Build.cs");
        Program.Check(RoslynRules.OrderOk(build,
                n => RoslynRules.CallSpan(n, "b.Continue"),
                n => RoslynRules.CallSpan(n, "b.EnemiesSteps"),
                n => RoslynRules.CallSpan(n, "b.CombatRetreatAhead"),
                n => RoslynRules.CallSpan(n, "b.RetreatOptions"),
                n => RoslynRules.CallSpan(n, "b.Healing"),
                n => RoslynRules.CallSpan(n, "b.Food")),
            "FR7. a normal build observes threats and prepares retreat routes before offering retreat, healing and food");
        string t = TunnelSrc(), ts = S("AITunnelSkill.cs"), cb = S("AIBrain.Candidates.Combat.cs"), gs = S("AIFastWalk.cs"), hc = S("AIHomeCost.cs"), g = S("AIBrain.Candidates.Gather.cs");
        Program.Check(!t.Contains("NoteStale") && !t.Contains("StaleWorth")
            && t.Contains("if (merged == null || material) foreach (var vt in Visited)") && t.Contains("if (batch.FillCaps != null && plan.fills.Count > 0) plan.fillBag"),
            "FR7b. material merges read only the target's visits, no side object without fills, and TUNNEL-STALE logging is removed");
        Program.Check(cb.Contains("digFillOnly = true, progress = AIBaseGuard.CountsAsGoalProgress(\"retreat\")")
            && gs.Contains("\"목표 칸이 바닥 위 물(지나갈 수 없음)\"") && hc.Contains("if (cell.HasWall || !cell.Walkable || cell.HasWater && !cell.HasBridge) return -1;")
            && ts.Contains("if (AIObjects.CritterOnly(player, _target)) return false;"),
            "FR7c. fill retreat goal progress, goto words, home map live read, no retarget for a critter");

        // Separate water / pit / lava unfilled reporting and blocked-tile fill exclusion
        var pitOffCaps = new FillCaps { KindOff = k => k == FillKind.Pit };
        pitOffCaps.Items.Add(WoodBridge(6));
        string pitOffWhy = AIFillCross.WhyNot(pitOffCaps, FillKind.Pit, false);
        var pitOnly = AIFillCross.UnfilledParts(0, "", 132, pitOffWhy, 0, "", true);
        var pitOnlyShape = AIFillCross.UnfilledPartsShape(0, "", 132, pitOffWhy, 0, "", true);
        Program.Check(pitOnly.Count == 1
            && pitOnly[0].Contains("목표 쪽 메우지 않은 구덩이 132칸")
            && pitOnly[0].Contains("다리가 아닌 블록으로만 메움")
            && !pitOnly[0].Contains("물")
            && pitOnlyShape.Count == 1 && pitOnlyShape[0].Contains("목표 쪽 메우지 않은 구덩이 #칸") && !pitOnlyShape[0].Contains("물"),
            "FR8. pit-only unfilled report names pit count and block-only reason without mentioning water: " + string.Join("; ", pitOnly));

        var bridgeOnlyCaps = Caps(null, WoodBridge(6));
        string pitNoBlock = AIFillCross.WhyNot(bridgeOnlyCaps, FillKind.Pit, false);
        string lavaNoBlock = AIFillCross.WhyNot(bridgeOnlyCaps, FillKind.Lava, false);
        var mixed = AIFillCross.UnfilledParts(4, "기지 안 물", 7, pitNoBlock, 2, lavaNoBlock, false);
        Program.Check(mixed.Count == 3
            && mixed[0] == "메우지 않은 물 4칸(기지 안 물)"
            && mixed[1] == "메우지 않은 구덩이 7칸(구덩이에 놓이는 블록 없음(다리는 물 전용))"
            && mixed[2] == "메우지 않은 용암 2칸(용암 — 용암에 놓이는 블록 없음(다리는 물 전용))",
            "FR8b. mixed water/pit/lava unfilled report separates each kind with its own count and reason: " + string.Join("; ", mixed));

        var batchTree = RoslynRules.Parse("AITunnel.Batch.cs");
        var readFact = RoslynRules.FindMethod(batchTree, "ReadFact");
        int blockedSpan = RoslynRules.CallSpan(readFact, "blocked.Contains");
        int occupiedSpan = RoslynRules.CallSpan(readFact, "occupied.Contains");
        int fillableSpan = RoslynRules.CallSpan(readFact, "AIFillCross.Fillable");
        var jobTree = RoslynRules.Parse("AITunnel.Job.cs");
        var frontClassify = RoslynRules.FindMethod(jobTree, "FrontClassify");
        var noteFillWhy = RoslynRules.FindMethod(jobTree, "NoteFillWhy");
        var frontDone = RoslynRules.FindMethod(jobTree, "FrontDone");
        Program.Check(blockedSpan >= 0 && occupiedSpan >= 0 && fillableSpan > blockedSpan && fillableSpan > occupiedSpan
            && RoslynRules.HasMemberAccess(frontClassify, "f.Blocked")
            && RoslynRules.HasCall(frontClassify, "NoteFillWhy")
            && RoslynRules.HasCall(noteFillWhy, "IsFrontToward")
            && RoslynRules.HasCall(frontDone, "Reset")
            && RoslynRules.HasCall(jobTree, "AIFillCross.UnfilledParts"),
            "FR8c. ReadFact checks blocked.Contains and occupied.Contains before AIFillCross.Fillable (MAF-7), FrontClassify deduplicates via FrontFillTally (MAF-5), and Job formats via UnfilledParts");

        // MAF-5: FrontJob invokes classify multiple times per tile (Side + ScanOne + Finish) and on non-Toward tiles;
        // FrontFillTally must deduplicate per coordinate and ignore non-Toward tiles so waterN + pitN + lavaN + overGround <= Facts.Water.
        var fStart = (0, 0);
        var fTarget = (100, 0);
        var fLo = (-6, -6);
        var fHi = (9, 9);
        var settled = new Dictionary<(int x, int y), long>();
        for (int x = -2; x <= 7; x++)
            for (int y = -2; y <= 2; y++)
                if ((x, y) != (6, 0) && (x, y) != (7, 1) && (x, y) != (7, -1))
                    settled[(x, y)] = Math.Abs(x) + Math.Abs(y);
        var tally = new AIFillCross.FrontFillTally();
        int pitTileCalls = 0;
        var fj = new AIWindowLeg.FrontJob(fStart, fLo, fHi, fTarget,
            (int x, int y, out long g) => settled.TryGetValue((x, y), out g),
            p => p.x != 0 ? (p.x > 0 ? p.x - 1 : p.x + 1, p.y) : (0, p.y > 0 ? p.y - 1 : p.y < 0 ? p.y + 1 : 0),
            null,
            (x, y) =>
            {
                bool toward = AITrip.Dist((x, y), fTarget) < AITrip.Dist(fStart, fTarget);
                if ((x, y) == (6, 0) || (x, y) == (7, 1))
                {
                    pitTileCalls++;
                    tally.Note(x, y, FillKind.Pit, false, toward, bridgeOnlyCaps);
                    return AIWindowLeg.Block.Water;
                }
                if ((x, y) == (7, -1))
                {
                    tally.Note(x, y, FillKind.None, true, toward, bridgeOnlyCaps);
                    return AIWindowLeg.Block.Water;
                }
                return AIWindowLeg.Block.Other;
            });
        while (!fj.Step(int.MaxValue)) { }
        // Non-Toward tile passed directly (as Side() can do near start): must NOT count or pollute WaterWhy
        tally.Note(-3, 0, FillKind.Water, false, false, Caps((bx, by) => true, WoodBridge(6)));
        int countedTotal = tally.WaterN + tally.PitN + tally.LavaN + tally.OverGround.Count;
        bool beforeResetOk = pitTileCalls >= 5 && fj.Facts.Water == 3
            && tally.PitN == 2 && tally.WaterN == 0 && tally.LavaN == 0 && tally.OverGround.Count == 1
            && countedTotal <= fj.Facts.Water
            && AIFillCross.FrontFillTally.TopWhy(tally.WaterWhy) == ""
            && AIFillCross.FrontFillTally.TopWhy(tally.PitWhy) == pitNoBlock;
        tally.Reset();
        bool afterResetOk = tally.WaterN == 0 && tally.PitN == 0 && tally.LavaN == 0 && tally.OverGround.Count == 0
            && tally.WaterWhy == null && tally.PitWhy == null && tally.LavaWhy == null;
        Program.Check(beforeResetOk && afterResetOk,
            $"FR9 (MAF-5): FrontFillTally deduplicates multi-probed tiles (pitCalls={pitTileCalls}, Facts.Water={fj.Facts.Water}, counted={countedTotal}, resetOk={afterResetOk})");
    }
}
