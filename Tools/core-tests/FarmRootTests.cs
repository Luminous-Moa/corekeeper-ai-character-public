// FARMROOT: the farm goal's one seed count for the empty plan tiles (Core FarmPlanView: Plantable · Fetch · PlantOut · NoSeed · NoWay,
// FarmEmptySeen, FarmFetchBook) — the end and the fetch read the same count: another plan seed in the bag, the empty tile out of view,
// no chest, a fetch or a walk that failed in this goal step; a big root over a plot (Core AIFarmRootRule, FarmRootBook, FarmRootWords) —
// a tile to cut, not to water or plant, cut again when covered again up to MaxCuts, a failed cut or a body that cannot cut left out, a
// crop plot kept a crop plot; and the game side's wiring (source text: AIFarm.cs, AIFarmSeedFetch.cs, AIFarmRoots.cs, AIFarmPlotBook.cs,
// AIBrain.cs, AIGathering.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Mathematics;

public static class FarmRootTests
{
    public static void Run() { SameCount(); FetchFailed(); EmptySeen(); RootTile(); RootOnCrop(); RootBook(); RootNoHand(); ResolveOuter(); Wired(); }

    static BasePlanFarm TwoPatches()
    {
        // the live run's plan #2 in small: BombPepperSeed on x 0..1, GlowingTulipSeed on x 2..3 (each a patch)
        var f = new BasePlanFarm { Total = 4 };
        f.Crops.Add(new BasePlanCrop { Seed = "BombPepperSeed", Tiles = 2 }); f.Crops.Add(new BasePlanCrop { Seed = "GlowingTulipSeed", Tiles = 2 });
        return f;
    }
    static FarmPlanTile Grown(int x, string seed) => new FarmPlanTile { X = x, Y = 0, Seed = seed, Tilled = true, Crop = true, Mine = true, InView = true };
    static FarmPlanTile EmptyAt(int x, string seed, bool inView = true, bool seen = false, bool root = false) =>
        new FarmPlanTile { X = x, Y = 0, Seed = seed, Tilled = true, Mine = true, InView = inView, Seen = seen, Root = root };
    static FarmPlanView View(BasePlanFarm f, IEnumerable<FarmPlanTile> tiles, (string seed, int bag, int chest)[] seeds, FarmFetchBook book = null, int rev = 1)
    {
        var i = new FarmPlanViewInput { Farm = f, ZonePlots = 4, ZoneInView = 4 };
        i.Tiles.AddRange(tiles);
        foreach (var s in seeds) { i.Bag[s.seed] = s.bag; i.Seeds[s.seed] = s.bag + s.chest; }
        book?.Fill(rev, i);
        return FarmPlanView.Make(i);
    }

    // the end and the fetch by one count. An empty BombPepper tile left, its seed only in the chest:
    static void SameCount()
    {
        var f = TwoPatches();
        var grownRest = new[] { Grown(1, "BombPepperSeed"), Grown(2, "GlowingTulipSeed"), Grown(3, "GlowingTulipSeed") };
        // 1a: GlowingTulipSeed (another plan crop) in the bag, the empty tile in view
        var a = View(f, grownRest.Append(EmptyAt(0, "BombPepperSeed")), new[] { ("BombPepperSeed", 0, 2), ("GlowingTulipSeed", 2, 0) });
        // 1b: beside the chest, the empty tile out of view but seen empty in this goal step; no plan seed in the bag
        var b = View(f, grownRest.Append(EmptyAt(0, "BombPepperSeed", inView: false, seen: true)), new[] { ("BombPepperSeed", 0, 2), ("GlowingTulipSeed", 0, 0) });
        // after the take: the seed in the bag, the tile still out of view — the walk back to plant it
        var c = View(f, grownRest.Append(EmptyAt(0, "BombPepperSeed", inView: false, seen: true)), new[] { ("BombPepperSeed", 2, 0), ("GlowingTulipSeed", 0, 0) });
        // no chest to fetch from (none, gone, or no route lately: not counted) — the tile cannot be done, the goal ends
        var d = View(f, grownRest.Append(EmptyAt(0, "BombPepperSeed")), new[] { ("BombPepperSeed", 0, 0), ("GlowingTulipSeed", 2, 0) });
        var dOut = View(f, grownRest.Append(EmptyAt(0, "BombPepperSeed", inView: false, seen: true)), new[] { ("BombPepperSeed", 0, 0), ("GlowingTulipSeed", 0, 0) });
        // a tile out of view not seen in this step: not counted (as before — the walk to unchecked plots sees it first)
        var e = View(f, grownRest.Append(EmptyAt(0, "BombPepperSeed", inView: false)), new[] { ("BombPepperSeed", 0, 2), ("GlowingTulipSeed", 0, 0) });
        // the seed in the bag and the tile in view: planted there, nothing fetched
        var g = View(f, grownRest.Append(EmptyAt(0, "BombPepperSeed")), new[] { ("BombPepperSeed", 3, 2), ("GlowingTulipSeed", 0, 0) });
        Program.Check(a.Plantable && !a.NothingLeft && !a.Ends(0, 0) && a.Fetch.SequenceEqual(new[] { "BombPepperSeed" }) && a.PlantOut.Count == 0,
            $"FARMROOT 1a. another plan seed in the bag (GlowingTulipSeed 2), the empty BombPepper tile's seed only in the chest: the goal stays open and the fetch is BombPepperSeed (fetch [{string.Join(",", a.Fetch)}])");
        Program.Check(b.Plantable && !b.EndsSeen(0, 0, true) && b.EmptyOut.SequenceEqual(new[] { (0, 0) }) && b.Fetch.SequenceEqual(new[] { "BombPepperSeed" }) && b.Empty.Count == 0,
            $"FARMROOT 1b. beside the chest with the empty tile out of view (seen empty in this step): still open, the fetch is offered there too (fetch [{string.Join(",", b.Fetch)}])");
        Program.Check(c.Plantable && c.Fetch.Count == 0 && c.PlantOut.SequenceEqual(new[] { (0, 0) }) && !c.NothingLeft,
            "FARMROOT 1c. after the take the seed is in the bag: no fetch, the walk back to the seen empty tile (PlantOut)");
        Program.Check(!d.Plantable && d.NothingLeft && d.Ends(0, 0) && d.Fetch.Count == 0 && d.NoSeed.SequenceEqual(new[] { (0, 0) })
                      && !dOut.Plantable && dOut.NothingLeft && dOut.NoSeed.SequenceEqual(new[] { (0, 0) }),
            "FARMROOT 1d. no counted chest holds the seed (none, gone, no route lately): the tile cannot be done — nothing left, the goal ends and the end names it (NoSeed), no fetch");
        Program.Check(!e.Plantable && e.EmptyOut.Count == 0 && e.Fetch.Count == 0 && g.Plantable && g.Fetch.Count == 0 && g.PlantOut.Count == 0 && g.Empty.Count == 1,
            "FARMROOT 1e. an empty tile out of view not seen in this step is not counted; the seed in the bag with the tile in view: planted there, nothing fetched");
        // a crop with a Want and no seed of it in the bag, some in the chest: fetched before tilling (as before the one count)
        var w = new BasePlanFarm { Total = 2 }; w.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 2 });
        var wv = View(w, new[] { new FarmPlanTile { X = 0, Y = 0, Seed = "HeartBerrySeed", Room = true, InView = true } }, new[] { ("HeartBerrySeed", 0, 3) });
        var none = View(w, new[] { new FarmPlanTile { X = 0, Y = 0, Seed = "HeartBerrySeed", Room = true, InView = true } }, new[] { ("HeartBerrySeed", 3, 0) });
        Program.Check(wv.Want == 1 && wv.Fetch.SequenceEqual(new[] { "HeartBerrySeed" }) && none.Want == 1 && none.Fetch.Count == 0,
            "FARMROOT 1f. a crop's tiles to till with its seed only in the chest: the fetch is offered; with the seed in the bag: none");
    }

    // what a member saw of the plan's empty tiles in this goal step
    static void EmptySeen()
    {
        var s = new FarmEmptySeen();
        bool inView = s.Look(1, (0, 0), true, true), outSeen = s.Look(1, (0, 0), false, false), other = s.Look(1, (1, 0), false, false);
        s.Look(1, (0, 0), true, false);   // seen planted (or a root over it) now
        bool afterPlant = s.Look(1, (0, 0), false, false);
        s.Look(1, (2, 0), true, true);
        bool newStep = s.Look(2, (2, 0), false, false);
        Program.Check(!inView && outSeen && !other && !afterPlant && !newStep,
            "FARMROOT seen. a tile seen tilled and empty is remembered out of view in this goal step; seen planted it is not; a new goal revision starts over");
    }

    // a big root over a plot — a tile to cut, not to water or plant (FarmPlanView: not empty), and only in view
    static void RootTile()
    {
        var f = new BasePlanFarm { Total = 2 }; f.Crops.Add(new BasePlanCrop { Seed = "GlowingTulipSeed", Tiles = 2 });
        var v = View(f, new[] { EmptyAt(0, "GlowingTulipSeed", root: true), Grown(1, "GlowingTulipSeed") }, new[] { ("GlowingTulipSeed", 2, 0) });
        var cut = View(f, new[] { EmptyAt(0, "GlowingTulipSeed"), Grown(1, "GlowingTulipSeed") }, new[] { ("GlowingTulipSeed", 2, 0) });
        Program.Check(AIFarmRootRule.Covered(true, true, false) && !AIFarmRootRule.Covered(false, true, false) && !AIFarmRootRule.Covered(true, false, false)
                      && v.Empty.Count == 0 && !v.Plantable && v.NothingLeft && v.Tilled == 2 && v.NoSeed.Count == 0
                      && cut.Empty.Count == 1 && cut.Plantable,
            "FARMROOT root. a plot in view with a big root is a tile to cut: no empty plan tile, nothing to plant on it (the end waits on the cut, AIFarmRoots.ToCut); once cut it is an empty tile to plant");
    }

    // a fetch or a walk that failed in this goal step leaves the count — the take failed with no room in the bag, the walk to the chest
    // failed on the way, the walk back to a seen empty tile found no way: the tile is not kept open (no option left for it), the goal ends
    static void FetchFailed()
    {
        var f = TwoPatches();
        var grownRest = new[] { Grown(1, "BombPepperSeed"), Grown(2, "GlowingTulipSeed"), Grown(3, "GlowingTulipSeed") };
        var seeds = new[] { ("BombPepperSeed", 0, 2), ("GlowingTulipSeed", 2, 0) };
        // the take offered under its key, then failed (the bag full, the walk to the chest blocked): BombPepperSeed is not fetched this step
        var book = new FarmFetchBook();
        book.OfferFetch(1, "take:12:BombPepperSeed", new[] { "BombPepperSeed" });
        bool other = book.Failed(1, "dig:3,3", "길 없음");
        bool hit = book.Failed(1, "take:12:BombPepperSeed", "상자로 가지 못함: 길 막힘");
        var a = View(f, grownRest.Append(EmptyAt(0, "BombPepperSeed")), seeds, book);
        // no room in the bag, noted before any option
        var room = new FarmFetchBook(); room.NoFetch(1, "BombPepperSeed", "가방에 넣을 자리 없음");
        var b = View(f, grownRest.Append(EmptyAt(0, "BombPepperSeed")), seeds, room);
        // after the take: the walk back to the seen empty tile has no way (or failed): the tile leaves the count
        var walk = new FarmFetchBook(); walk.OfferWalk(1, "dig:19,-2", (0, 0));
        bool walkHit = walk.Failed(1, "dig:19,-2", "다가가기 실패: 길 없음");
        var c = View(f, grownRest.Append(EmptyAt(0, "BombPepperSeed", inView: false, seen: true)), new[] { ("BombPepperSeed", 2, 0), ("GlowingTulipSeed", 0, 0) }, walk);
        // a new goal step starts over: the fetch is offered again
        var d = View(f, grownRest.Append(EmptyAt(0, "BombPepperSeed")), seeds, book, 2);
        Program.Check(!other && hit && !a.Plantable && a.NothingLeft && a.Ends(0, 0) && a.Fetch.Count == 0 && a.NoSeed.SequenceEqual(new[] { (0, 0) })
                      && book.Words(1) == ", 꺼내기 실패: BombPepperSeed(상자로 가지 못함: 길 막힘)",
            $"FARMROOT fetch failed. the fetch offered then failed (walk to the chest, the take): its seed counts with the bag only — nothing left, the goal ends, the end names it ({book.Words(1)})");
        Program.Check(!b.Plantable && b.NothingLeft && b.Fetch.Count == 0 && room.Words(1) == ", 꺼내기 실패: BombPepperSeed(가방에 넣을 자리 없음)",
            "FARMROOT fetch failed. no room in the bag for the seed: not fetched this step — the tile is not kept open");
        Program.Check(walkHit && !c.Plantable && c.NothingLeft && c.PlantOut.Count == 0 && c.NoWay.SequenceEqual(new[] { (0, 0) }) && walk.Words(1).Contains("빈 계획 칸 (0,0)로 가지 못함(다가가기 실패: 길 없음)"),
            "FARMROOT walk failed. the walk to the seen empty tile out of view failed or found no way: the tile is NoWay — not kept open, the goal ends and names it");
        Program.Check(d.Plantable && d.Fetch.SequenceEqual(new[] { "BombPepperSeed" }),
            "FARMROOT fetch failed. a new goal step starts the failures over: the fetch is offered again");

        // K10: per-chest OfferFetch(rev, key, seed, cx, cy) isolates chest A failure from chest B and re-allows on route version change
        var per = new FarmFetchBook();
        per.OfferFetch(1, "take:1:BombPepperSeed", "BombPepperSeed", 10, 20);
        bool hitA = per.Failed(1, "take:1:BombPepperSeed", "길 막힘", isRoute: true, mapRev: 5, chestWayVer: 2);
        bool blockedA = per.IsChestBlocked(1, "BombPepperSeed", 10, 20, mapRev: 5, chestWayVer: 2);
        bool openB = !per.IsChestBlocked(1, "BombPepperSeed", 30, 40, mapRev: 5, chestWayVer: 2);
        bool releasedByMap = !per.IsChestBlocked(1, "BombPepperSeed", 10, 20, mapRev: 6, chestWayVer: 2);
        bool releasedByWay = !per.IsChestBlocked(1, "BombPepperSeed", 10, 20, mapRev: 5, chestWayVer: 3);
        per.NoFetch(1, "GlowingTulipSeed", "가방에 자리 없음");
        bool globalBlocksBoth = per.IsChestBlocked(1, "GlowingTulipSeed", 10, 20, mapRev: 99, chestWayVer: 99)
            && per.IsChestBlocked(1, "GlowingTulipSeed", 30, 40, mapRev: 99, chestWayVer: 99);
        Program.Check(hitA && blockedA && openB && releasedByMap && releasedByWay && globalBlocksBoth,
            $"FARMROOT K10 per-chest fetch: chest A failed leaves chest B usable ({blockedA}/{openB}), route version change re-allows A ({releasedByMap}/{releasedByWay}), global bag-full blocks all chests ({globalBlocksBoth})");
    }

    // a crop plot a big root lies on stays a crop plot: no cut there (its crop is harvested and watered as it is), the end words name it
    static void RootOnCrop()
    {
        var f = new BasePlanFarm { Total = 2 }; f.Crops.Add(new BasePlanCrop { Seed = "GlowingTulipSeed", Tiles = 2 });
        bool root = AIFarmRootRule.Covered(true, true, true);
        // the game side reads Root with the crop (AIFarmRoots.Covered(tr, t, inView, ft.Crop)): a crop plot comes in as Crop, not Root
        var v = View(f, new[] { Grown(0, "GlowingTulipSeed"), Grown(1, "GlowingTulipSeed") }, new[] { ("GlowingTulipSeed", 0, 0) });
        string words = FarmRootWords.OnCrop(new List<int2> { new int2(3, 4) });
        Program.Check(!root && v.Tilled == 2 && v.Empty.Count == 0 && words == ", 작물 위 큰 뿌리 (3,4) — 캐지 않음" && FarmRootWords.OnCrop(new List<int2>()) == "",
            $"FARMROOT root on a crop. a plot with a crop and a big root is no tile to cut — tended as a crop plot; the end words name it ({words})");
    }

    // the body cannot hold what cuts a root (no pick and no hand slot to free, a beam weapon only): the cut option is not offered, so the
    // plot is left out of this step in the same count the end reads — the goal does not wait on a cut that cannot come
    static void RootNoHand()
    {
        var b = new FarmRootBook(); var t = new int2(16, -5);
        var cut = new List<int2>(); var left = new List<(int2 t, string why)>();
        b.Sort(1, new[] { t }, "손에 들 빈 칸이나 곡괭이가 없음", cut, left);
        var cut2 = new List<int2>(); var left2 = new List<(int2 t, string why)>();
        b.Sort(1, new[] { t }, null, cut2, left2);
        Program.Check(cut.Count == 0 && left.Count == 1 && left[0].why == "캐기 못 함(손에 들 빈 칸이나 곡괭이가 없음)" && cut2.SequenceEqual(new[] { t }) && left2.Count == 0,
            $"FARMROOT root no hand. a body that cannot cut a root leaves the covered plot out of the step (to cut 0, left: {(left.Count > 0 ? left[0].why : "-")}); with a hand it is to cut");
    }

    // the cuts of one goal step: done counts, covered again after MaxCuts → left out; a failed cut → left out; a new step starts over
    static void RootBook()
    {
        var b = new FarmRootBook(); var t = new int2(16, -5); var u = new int2(17, -5);
        b.Offered(1, t);
        bool offered = b.WasOffered(1, t) && !b.WasOffered(1, u) && !b.WasOffered(2, t);
        var left = new List<string>();
        for (int i = 0; i < AIFarmRootRule.MaxCuts; i++) { left.Add(b.LeftOut(1, t) ?? "cut"); b.Cut(1, t); }
        string spent = b.LeftOut(1, t);
        b.Fail(1, u, "곡괭이를 휘둘러도 큰 뿌리가 줄지 않음");
        string failed = b.LeftOut(1, u);
        bool fresh = b.LeftOut(2, t) == null && b.Cuts(2, t) == 0;
        string words = FarmRootWords.Left(new List<(int2, string)> { (t, "캔 뒤 다시 덮임(3번 캠)"), (u, "캐기 실패(곡괭이 없음)") });
        Program.Check(offered && left.All(x => x == "cut") && spent == "캔 뒤 다시 덮임(3번 캠)" && failed == "캐기 실패(곡괭이를 휘둘러도 큰 뿌리가 줄지 않음)" && fresh
                      && words == ", 큰 뿌리 덮인 밭 칸 (16,-5) 캔 뒤 다시 덮임(3번 캠), (17,-5) 캐기 실패(곡괭이 없음) — 이 단계 셈에서 뺌" && FarmRootWords.Left(new List<(int2, string)>()) == "",
            $"FARMROOT book. a plot is cut again while covered again, up to {AIFarmRootRule.MaxCuts} cuts in a goal step, then left out ({spent}); a failed cut leaves it out ({failed}); a new goal step starts over; the end words name them ({words})");

        // Protected perimeter/door-side roots are placed into left with ProtectedRootWhy and excluded from cut by the single Sort source.
        var protCut = new List<int2>();
        var protLeft = new List<(int2 t, string why)>();
        var protTile = new int2(20, 0);
        var freeTile = new int2(21, 0);
        b.Sort(2, new[] { protTile, freeTile }, null, protCut, protLeft, p => p.Equals(protTile));
        var protOnlyCut = new List<int2>();
        var protOnlyLeft = new List<(int2 t, string why)>();
        b.Sort(2, new[] { protTile }, null, protOnlyCut, protOnlyLeft, p => p.Equals(protTile));
        Program.Check(protCut.Count == 1 && protCut[0].Equals(freeTile)
                      && protLeft.Count == 1 && protLeft[0].t.Equals(protTile) && protLeft[0].why == FarmRootBook.ProtectedRootWhy
                      && protOnlyCut.Count == 0 && protOnlyLeft.Count == 1,
            $"FARMROOT protected sort: protected root routed to left ({FarmRootBook.ProtectedRootWhy}), cut count={protCut.Count}, protOnly cut={protOnlyCut.Count}");
    }

    static void ResolveOuter()
    {
        // Inner root (6,-6) blocked by outer cuttable root (5,-6) which is directly reachable; plus directly reachable (8,-6)
        var roots = new HashSet<int2> { new int2(6, -6), new int2(5, -6), new int2(8, -6) };
        var reachable = new HashSet<int2> { new int2(5, -6), new int2(8, -6) };
        var r1 = AIFarmRootRule.ResolveOuterCuttable(new[] { new int2(6, -6), new int2(8, -6) }, roots.Contains, reachable.Contains);
        bool case1 = r1.Count == 2 && r1.Contains(new int2(5, -6)) && r1.Contains(new int2(8, -6)) && !r1.Contains(new int2(6, -6));

        // 2-step chain: (6,-6) -> (5,-6) -> (4,-6) reachable
        var chain = new HashSet<int2> { new int2(6, -6), new int2(5, -6), new int2(4, -6) };
        var reachChain = new HashSet<int2> { new int2(4, -6) };
        var r2 = AIFarmRootRule.ResolveOuterCuttable(new[] { new int2(6, -6) }, chain.Contains, reachChain.Contains);
        bool case2 = r2.Count == 1 && r2[0].Equals(new int2(4, -6));

        // Protected/crop-bearing outer root (5,-6) blocks traversal even when a reachable cuttable root (4,-6) sits beyond it
        var protBlocked = new HashSet<int2> { new int2(6, -6), new int2(4, -6) }; // (5,-6) protected (not cuttable)
        var protIso = new List<int2>();
        var r3 = AIFarmRootRule.ResolveOuterCuttable(new[] { new int2(6, -6) }, protBlocked.Contains, t => t.Equals(new int2(4, -6)), isolated: protIso);
        bool case3 = r3.Count == 0 && protIso.Count == 1 && protIso[0].Equals(new int2(6, -6));

        // Beyond maxDepth=4 (5 steps away) -> excluded & reported in isolated
        var deep = new HashSet<int2>();
        for (int x = 0; x <= 5; x++) deep.Add(new int2(x, 0));
        var iso5 = new List<int2>();
        var iso4 = new List<int2>();
        var r4 = AIFarmRootRule.ResolveOuterCuttable(new[] { new int2(5, 0) }, deep.Contains, t => t.Equals(new int2(0, 0)), maxDepth: 4, isolated: iso5);
        var r4b = AIFarmRootRule.ResolveOuterCuttable(new[] { new int2(4, 0) }, deep.Contains, t => t.Equals(new int2(0, 0)), maxDepth: 4, isolated: iso4);
        bool case4 = r4.Count == 0 && iso5.Count == 1 && iso5[0].Equals(new int2(5, 0)) && r4b.Count == 1 && r4b[0].Equals(new int2(0, 0)) && iso4.Count == 0;

        Program.Check(case1 && case2 && case3 && case4,
            $"FARMROOT outer: inner->outer 1-step ({case1}), 2-step ({case2}), isolated/protected excluded ({case3}), maxDepth=4 boundary ({case4})");
    }

    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    static void Wired()
    {
        string farm = Src("AIFarm.cs"), fetch = Src("AIFarmSeedFetch.cs"), roots = Src("AIFarmRoots.cs"), book = Src("AIFarmPlotBook.cs"), brain = Src("AIBrain.cs"), actions = Src("AIActions.cs"), gather = Src("AIGathering.cs");
        int cropAt = farm.IndexOf("bool hasCrop = s.crops.TryGetValue(t, out var c);", StringComparison.Ordinal);
        int rootAt = farm.IndexOf("bool covered = AIFarmRoots.Read(tr, t, hasCrop, s);\n            AIFarmPlotBook.See(t, covered, hasCrop, c.ripe, watered, left, now);\n            if (covered) continue;", StringComparison.Ordinal), sortAt = farm.IndexOf("AIFarmPlotOrder.SortPlot(t, hasCrop,", StringComparison.Ordinal);
        bool take = cropAt > 0 && rootAt > cropAt && sortAt > rootAt
                    && roots.Contains("if (!AIFarmRootRule.Covered(true, true, crop)) { s.rootCrops.Add(t); return false; }")
                    && farm.Contains("if (s.roots.Count > 0) s.rootNoHand = AIFarmRoots.NoHand(server, player);")
                    && roots.Contains("if (!AIBody.CanHold(w, p, true, out _, out string mine))") && roots.Contains("if (!AIBody.CanHold(w, p, true, out _, out string root, wall: false))")
                    && roots.Contains("Book.Sort(AIGoals.GoalRevision, s.roots, s.rootNoHand, cut, left, AIEdge.IsProtectedRoot);")
                    && Src("AIFarm.Memory.cs").Contains("internal static void CollectObstacleRoots(World server, Entity player, float3 me, string mode, string item, string where, string upper, Snap snap, HashSet<int2> outRoots, out string noHand)")
                    && Src("AIFarm.Memory.cs").Contains("foreach (var t in snap.bare)")
                    && farm.Contains("ft.Root = ft.Tilled && AIFarmRoots.Covered(tr, t, inView, ft.Crop);") && farm.Contains("ft.Seen = AIFarmSeedFetch.SeenEmpty(t, inView, ft.Tilled && !ft.Crop && !ft.Root);")
                    && farm.Contains("AIFarmSeedFetch.Failures(input);");
        string obsCore = Src("Core/AIReportObs.cs");
        bool end = book.Contains("s.plan.EndsSeen(s.ripe.Count, s.dry.Count, fieldSeen) && AIFarmRoots.ToCut(s).Count == 0;")
                   && farm.Contains("if (s.plots == 0 || !FieldSeen(s)) { fact = FarmGoalDoneFact.NotDone(FarmNotDoneReason.FieldUnseen); return false; }\n        if (AIFarmRoots.ToCut(s).Count > 0) { fact = FarmGoalDoneFact.NotDone(FarmNotDoneReason.RootsToCut); return false; }")
                   && farm.Contains("AIFarmRoots.LeftAndCrops(s, out var planRootLeft, out var planRootCrops);")
                   && farm.Contains("AIFarmSeedFetch.NoSeedFact(s)")
                   && farm.Contains("AIFarmRoots.LeftAndCrops(s, out var rootLeft, out var rootCrops);")
                   && obsCore.Contains("FarmRootWords.Left(f.RootLeft) + FarmRootWords.OnCrop(f.RootCrops)")
                   && farm.Contains("if (AIFarmRoots.ToCut(s).Count > 0) return null;")
                   && book.Contains("public static string EndFacts(AIFarm.Snap s) => AIFarmRoots.LeftFact(s) + AIFarmSeedFetch.NoSeedFact(s);");
        string script = Src("AIBrain.FarmScript.cs"), farmFetch = Src("AIFarmFetch.cs");
        bool cands = script.Contains("AIFarmRoots.ScriptCandidatesFor(server, player, o, curKey, resolvedRoots, rootNoHand, rootCands);")
                     && farm.Contains("if (s.roots.Count > 0) AIFarmRoots.ResolveSnap(server, player, me, tr, s);")
                     && farm.Contains("AIFarmRoots.SortReachable(")
                     && script.Contains("b.DoorReachTile(st)")
                     && script.Contains("AIFarmFetch.SeedFetchCandidates(server, player, o, curKey, ranked, box.FarmPlanExists, seedOffers,") && script.Contains("AIFarmSeedFetch.NoteNoWalk(rev, pt, \"가는 길 없음\");")
                     && script.Contains("if (!designated && snap.plan != null && snap.plan.PlantOut.Count > 0)")
                     && script.Contains("TryFarmApproach(server, player, o.pos, pt, \"기억한 빈 계획 칸\",")
                     && farmFetch.Contains("AIBase.ItemTakeCandidates(w, p, o, curKey,") && farmFetch.Contains("!AIBody.BagHasRoomFor(w, p, seedId)")
                     && brain.Contains("AIFarmRoots.Ended(s);   // a root cut the farm goal offered: counted, or the plot left out of the step\n        AIFarmSeedFetch.Ended(s);")
                     && fetch.Contains("if (skill == null || skill.Status != SkillStatus.Failed || AIAgent.Cur == null) return;");
        bool cut = roots.Contains("result.Add(new AICandidate { kind = \"root\", key = key, tile = t, progress = true });") && roots.Contains("string key = $\"root:{t.x},{t.y}\";")
                   && actions.Contains("[\"root\"] = new AIAction { Make = c => new RootSkill(c.tile), Stale = RootStale },")
                   && brain.Contains("AIExpedition.Ended(s);\n        AIFarmRoots.Ended(s);") && roots.Contains("if (!b.WasOffered(rev, t)) return;")
                   && roots.Contains("if (skill.Status == SkillStatus.Done)") && roots.Contains("b.Fail(rev, t, skill.Reason);")
                   && gather.Contains("AIFarmRoots.Ended(_child);   // a field plot's root cut inside the group counts as the farm goal's own\n        _child.Cleanup(server); _child = null;");
        Program.Check(take && end && cands && cut,
            $"FARMROOT wired: a plot in view with a big root goes to Snap.roots before the water/plant lists, plan tiles read Root and Seen ({take}); the end waits on the roots to cut and names the ones left out and the tiles with no seed ({end}); the fetch and the walk back by the plan view, the root cut offered ({cands}); the cut is the existing root action, its end counted for the plots the farm goal offered ({cut})");
    }
}
