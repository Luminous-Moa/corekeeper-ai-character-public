// 기지 공용 상자 분류 정리 K5 (2026-11-16, work/2026-11/2026-11-15-상자분류정리/design.md 4-1 ~ 4-4 · 3-7 · 8-1 24 ~ 30 · 42): every deposit and
// store follows the roles — the Core rules (Core/AIStoreRoute.cs: DepositChestRoled, the marks, the route steps and the queue's side; the
// Expand / RouteText fixes of review-k12 B5 · C4 · C5) on made-up rows and the 18-chest base, and the wiring read from the sources: every
// game entry behind ChestSortActive, the basestock lines as they were (one line added after them), the call sites.
using System;
using System.Collections.Generic;
using System.IO;

public static class ChestSortK5Tests
{
    static void Check(bool ok, string what) => Program.Check(ok, "SORT K5 " + what);
    static readonly Func<string, int> G = ChestSortTests.GroupOf, St = ChestSortTests.StackOf;
    static string K(int x, int y) => ChestSortTests.K(x, y);
    static SortChest At(List<SortChest> l, int x, int y) => ChestSortTests.At(l, x, y);

    public static void Run()
    {
        Deposit();
        DepositSame();
        ExpandFixes();
        Marks();
        Queue();
        Host();
        Texts();
        Wiring();
        ReviewFixes();
        RoleMiss();
    }

    // 기지 선택 base 범위 (2026-11-26, 재검수 사소 D): why the roles gave no chest — a role chest with room whose way failed (NoWay), every chest
    // seen full (NoRoom), no chest of the base at all (NoRole); the bag together: NoWay first, then NoRoom
    static void RoleMiss()
    {
        var b = ChestSortTests.Base18(); var t = AIChestSort.Assign(b, true, null, G, St);
        Func<int, int, bool> inBase = (x, y) => x >= -10 && x <= 10 && y >= -10 && y <= 10;
        var noWay = Spots(b, "CopperOre"); foreach (var s in noWay) s.Route = false;
        Check(AIStoreRoute.RoleMissWhy(noWay, inBase, 0, 0, St("CopperOre"), b, t, G("CopperOre"), "CopperOre") == AIBasePick.StoreBlock.NoWay,
            "RM-1 role chests with room, every way failed: NoWay (not 'no role chest')");
        var full = Spots(b, "CopperOre"); foreach (var s in full) { s.Opened = true; s.Free = 0; s.HasItem = 0; }
        Check(AIStoreRoute.RoleMissWhy(full, inBase, 0, 0, St("CopperOre"), b, t, G("CopperOre"), "CopperOre") == AIBasePick.StoreBlock.NoRoom,
            "RM-2 every chest of the base seen full: NoRoom");
        var outside = Spots(b, "CopperOre"); foreach (var s in outside) { s.X += 100; s.Y += 100; }
        Check(AIStoreRoute.RoleMissWhy(outside, inBase, 0, 0, St("CopperOre"), b, t, G("CopperOre"), "CopperOre") == AIBasePick.StoreBlock.NoRole
              && AIStoreRoute.RoleMissWhy(new List<ShareChestSpot>(), inBase, 0, 0, St("CopperOre"), b, t, G("CopperOre"), "CopperOre") == AIBasePick.StoreBlock.NoRole,
            "RM-3 no chest of the base (none in it / none known): NoRole");
        Check(AIStoreRoute.RoleMissOf(new List<AIBasePick.StoreBlock> { AIBasePick.StoreBlock.NoRole, AIBasePick.StoreBlock.NoRoom, AIBasePick.StoreBlock.NoWay }) == AIBasePick.StoreBlock.NoWay
              && AIStoreRoute.RoleMissOf(new List<AIBasePick.StoreBlock> { AIBasePick.StoreBlock.NoRole, AIBasePick.StoreBlock.NoRoom }) == AIBasePick.StoreBlock.NoRoom
              && AIStoreRoute.RoleMissOf(new List<AIBasePick.StoreBlock>()) == AIBasePick.StoreBlock.NoRole,
            "RM-4 the bag together: a failed way first, then full, else no role chest");
        Check(AIBasePick.StoreBlockOf(true, 3, true, 0, false, AIBasePick.StoreBlock.NoRoom) == AIBasePick.StoreBlock.NoRoom && AIBasePick.StoreBlockOf(true, 3, true, 0, false) == AIBasePick.StoreBlock.NoRole,
            "RM-5 StoreBlockOf says the roles' why when they gave none (default: no role chest)");
    }

    // ---- Store route queue, item resolution, and fresh cache refresh checks
    static void ReviewFixes()
    {
        var b = ChestSortTests.Base18(); var t = AIChestSort.Assign(b, true, null, G, St);
        // F1 probe P2: a plan's line waits for a later marked store; the plan stops at another step, a new set comes → the line is still said
        var q = new AIPlanQueue();
        var s1 = new PlanStep("store", "CopperOre", 10, "chest:-4,1") { StoreRoute = true }; var s2 = new PlanStep("gather", "Wood", 10); var s3 = new PlanStep("store", "Wood", 10, "chest:-4,1") { StoreRoute = true };
        q.Set("llm:A#1", new List<PlanStep> { s1, s2, s3 });
        var r = new ExpandResult { Named = "chest:-4,1", NamedKey = K(-4, 1), NamedRole = ChestRoleFact.Group(ChestGroup.Block) }; r.Steps.Add(new RouteStep { Item = "CopperOre", Count = 10, Chest = K(2, -2), X = 2, Y = -2, Rank = 0, Group = 1, Role = ChestRoleFact.Group(ChestGroup.Mineral) });
        var o = new StoreRouteOrigin { Step = s1, Ask = new StoreAsk() }; o.Results.Add(r);
        q.RouteReplace(0, AIStoreRoute.StepsOf(r), o);
        var rs = q.Current;
        q.RouteTell(o);
        Check(q.RouteLast(rs) && q.RouteLater(rs) && q.RouteWaiting(), "F1 a later marked store (scene A) → the line waits while the plan runs");
        q.Advance();   // the gather
        Check(q.RouteWaiting(), "F1 still waiting before the later store (the gather runs)");
        q.Advance();   // the later store is the step now: once it passes not expanded (as named / nothing / not sorted) the caller flushes (RouteLater false)
        Check(!q.RouteLater(s3) && !q.RouteWaiting(), "F1 scene A: the later store is the running step — nothing after it waits, the line goes when it passes as named");
        q.Stop("gather: cannot start");
        Check(!q.RouteWaiting(), "F1 a stopped plan never waits (the stop's report says the line)");
        q.Set("llm:A#2", new List<PlanStep> { new PlanStep("store", "Fiber", 3, "base") { StoreRoute = true } });
        var o2 = new StoreRouteOrigin { Step = q.Current, Ask = new StoreAsk() }; o2.Results.Add(new ExpandResult());
        q.RouteTell(o2);
        Check(!q.RouteWaiting(), "F1 a line of the plan before (replaced) never waits");
        var flushed = q.RouteFlush();
        Check(flushed.Contains(r) && o.Told && q.RouteFlush().Count == 0, $"F1 probe P2: the first plan's store line is said after its plan stopped and a new set came ({flushed.Count} result(s)), once");
        // F1: the plan ends (Clear) → not waiting
        var q2 = new AIPlanQueue(); var a = new PlanStep("store", "CopperOre", 10, "chest:-4,1") { StoreRoute = true }; q2.Set("llm:B#1", new List<PlanStep> { a });
        var oa = new StoreRouteOrigin { Step = a }; oa.Results.Add(r); q2.RouteReplace(0, AIStoreRoute.StepsOf(r), oa); q2.RouteTell(oa); q2.Clear();
        Check(!q2.RouteWaiting() && q2.RouteFlush().Count == 1, "F1 the plan ended (cleared) → the line is said");
        // review-k5b M3: the world left (AIPlanner.Reset) — a line told and not said yet goes, never into the next session's first report
        var q3 = new AIPlanQueue(); var c3 = new PlanStep("store", "CopperOre", 10, "chest:-4,1") { StoreRoute = true }; var d3 = new PlanStep("store", "Wood", 5, "base") { StoreRoute = true };
        q3.Set("llm:C#1", new List<PlanStep> { c3, d3 });
        var o3 = new StoreRouteOrigin { Step = c3 }; o3.Results.Add(r); q3.RouteReplace(0, AIStoreRoute.StepsOf(r), o3); q3.RouteTell(o3);
        q3.Clear(); q3.RouteForget();
        Check(q3.RouteSaid.Count == 0 && q3.RouteOf.Count == 0 && q3.RouteFlush().Count == 0
              && Body(Src("AIPlanner.cs"), "public static void Reset(string why = \"reset\")").Contains("S.Plan.RouteForget();"),
            "review-k5b M3: the planner reset (the world left) forgets the store lines waiting and the route origins");
        // F2: the item as the goal path reads it (any case, other names) — the ask and Expand's filter use the ObjectID name
        Func<string, string> canon = w => { foreach (var n in new[] { "CopperOre", "Wood" }) if (string.Equals(n, w, StringComparison.OrdinalIgnoreCase) || w == "copper" && n == "CopperOre") return n; return null; };
        var bag = new List<StoreItem> { new StoreItem { Item = "CopperOre", N = 10, Stack = 9999, Group = 1 } };
        var raw = AIChestSort.Expand(AIStoreRoute.AskOf(new PlanStep("store", "copperore", 10, "base"), b), bag, b, t, true, 0, 0);
        var lower = AIChestSort.Expand(AIStoreRoute.AskOf(new PlanStep("store", "copperore", 10, "base"), b, 0, canon), bag, b, t, true, 0, 0);
        var alias = AIChestSort.Expand(AIStoreRoute.AskOf(new PlanStep("store", "copper", 10, "chest:-4,1"), b, 0, canon), bag, b, t, true, 0, 0);
        Check(raw.Next == ExpandNext.Done && lower.Next == ExpandNext.Run && lower.Steps[0].Item == "CopperOre" && lower.Steps[0].Chest == K(2, -2) && alias.Next == ExpandNext.Run && alias.Steps[0].Count == 10,
            $"F2 'store copperore' / 'store copper' (the goal path's reading) → CopperOre into its role chest, not '넣을 것 없음' (as written: {raw.Status})");
        Check(AIStoreRoute.AskOf(new PlanStep("store", "Xyz", 3, "base"), b, 0, canon).Item == "Xyz" && AIStoreRoute.AskOf(new PlanStep("store", null, 0, "base"), b, 0, canon).Item == null,
            "F2 a word the reader does not know stays as written (the game side leaves that step as named); no item → none");
        // Base facts are recopied only when the stock table version changes and either fresh (minMs=0) is requested or 1 s elapsed
        Check(AIStoreRoute.FactsFresh(7, 7, 0, 999999, 1000) && AIStoreRoute.FactsFresh(7, 8, 1000, 1500, 1000) && !AIStoreRoute.FactsFresh(7, 8, 1000, 2000, 1000) && !AIStoreRoute.FactsFresh(7, 8, 5000, 1000, 1000)
              && AIStoreRoute.FactsFresh(7, 7, 1000, 1000, 0) && AIStoreRoute.FactsFresh(7, 7, 0, 999999, 0) && !AIStoreRoute.FactsFresh(7, 8, 1000, 1000, 0) && !AIStoreRoute.FactsFresh(7, 8, 1000, 1500, 0),
            "cache freshness: same version reuses (any age, minMs 0 or 1000); changed version recopies immediately with minMs=0 and waits 1 s with minMs=1000");
        // Real production entry points (report ChestSortTeamPrep, normal store StoreRouteExpand, other's owed store OwedStoreTurn -> DepositChestIn,
        // and frame-loop StoreRoledChests / SortFullAt) starting independently from the same stale ver=1 cache within 1 s after a new empty spare is placed.
        {
            bool prevUnused = ChestRoleTable.UnusedOn;
            ChestRoleTable.UnusedOn = true;
            try
            {
                var baseOrig = ChestSortTests.Base18();
                var rolesV1 = AIChestSort.Assign(baseOrig, true, null, G, St);
                var staleRows = ChestSortTests.Base18();
                string unusedKey = "";
                foreach (var c in staleRows) { if (rolesV1.Spare(c.Key) && unusedKey == "") { unusedKey = c.Key; continue; } c.Free = 0; if (c.Empty) c.Items["Trophy"] = 1; c.Items.Remove("CopperOre"); }
                var unusedChest = staleRows.Find(c => c.Key == unusedKey);
                unusedChest.Free = 18; unusedChest.Items.Clear();   // in ver=1 an empty spare closer to (0,0) than (9,9)
                var liveRows = new List<SortChest>();
                foreach (var c in staleRows) { var cp = new SortChest { Key = c.Key, X = c.X, Y = c.Y, Opened = c.Opened, Live = c.Live, Slots = c.Slots, Free = c.Free }; foreach (var kv in c.Items) cp.Items[kv.Key] = kv.Value; liveRows.Add(cp); }
                var liveUnused = liveRows.Find(c => c.Key == unusedKey);
                liveUnused.Free = 10; liveUnused.Items["CopperHelm"] = 1;   // in ver=2 marked [안 씀] with free room, must never take normal store
                var placed = new SortChest { Key = K(9, 9), X = 9, Y = 9, Opened = true, Live = true, Slots = 18, Free = 18 };
                liveRows.Add(placed);
                var rolesV2 = AIChestRoles.SetUnused(AIChestSort.Assign(baseOrig, true, null, G, St), liveRows, unusedKey, true, 100, "code");
                var server = new StoreRouteScene.World();
                var player = new StoreRouteScene.Entity();
                long seenMs = 1000, nowWithin = 1200, nowAfter = 2000;

                void SeedStaleCache()
                {
                    StoreRouteScene.AIShare.Reset(seenMs, 1, staleRows, (_, __, ___, ____) => rolesV1);
                    StoreRouteScene.AIInventory.Bag.Clear();
                    StoreRouteScene.AIInventory.Bag[StoreRouteScene.ObjectID.CopperOre] = 12;
                    StoreRouteScene.AIShare.BagStoreItems = new List<StoreItem> { new StoreItem { Item = "CopperOre", N = 12, Stack = 9999, Group = ChestGroup.Mineral } };
                    // Warm the production _roledAt cache at ver=1, t=1000 ms via frame-loop SortFullAt
                    StoreRouteScene.AIShare.SortFullAt(server, 0, 0);
                    // Now live table advances to ver=2 (new empty spare at 9,9 + unusedKey marked [안 씀]) and clock moves +200 ms (still inside 1000 ms window)
                    StoreRouteScene.AIShare.UpdateLive(2, liveRows, (_, __, ___, ____) => rolesV2);
                    StoreRouteScene.AIShare.NowMs = nowWithin;
                }

                // 1) Report entry point (ChestSortTeamPrep -> RoledOn(..., fresh: true) -> RoledFacts)
                SeedStaleCache();
                int beforeRep = StoreRouteScene.AIChestSortBase.RowsCalls;
                StoreRouteScene.AIShare.ChestSortTeamPrep(server, false);
                var view = StoreRouteScene.AIShare.Board.Sort;
                int afterRep = StoreRouteScene.AIChestSortBase.RowsCalls;
                // Same version on immediate repeat reuses cache without recopying
                StoreRouteScene.AIShare.NowMs = nowWithin + 50;
                StoreRouteScene.AIShare.ChestSortTeamPrep(server, false);
                int afterSameVer = StoreRouteScene.AIChestSortBase.RowsCalls;

                // 2) Normal store entry point (StoreRouteExpand -> RoledFacts(..., fresh: true))
                SeedStaleCache();
                int beforeExp = StoreRouteScene.AIChestSortBase.RowsCalls;
                var exp = StoreRouteScene.AIShare.StoreRouteExpand(server, player, new PlanStep("store", "CopperOre", 12, "base"), 0, out _);
                int afterExp = StoreRouteScene.AIChestSortBase.RowsCalls;

                // 3) Other's owed store entry point (OwedStoreTurn -> DepositChestIn(fresh=true default) -> RoledDepositIn -> RoledOn -> RoledFacts)
                SeedStaleCache();
                StoreRouteScene.AIShare.Registry.AddOwed("Claude", "CopperOre", 6, "Grok", "", "smelt", seenMs);
                int beforeOwed = StoreRouteScene.AIChestSortBase.RowsCalls;
                var owedPick = StoreRouteScene.AIShare.OwedStoreTurn(server, player, new PlanStep("store", "CopperOre", 12, null), null, out var owedSpot, out _);
                int afterOwed = StoreRouteScene.AIChestSortBase.RowsCalls;

                // 4) Frame-loop entry point (StoreRoledChests -> StoreRoledChestsOf -> RoledOn(..., fresh: false) / DepositChestIn(..., fresh: false))
                SeedStaleCache();
                int beforeFrame = StoreRouteScene.AIChestSortBase.RowsCalls;
                StoreRouteScene.AIShare.StoreRoledChests(server, player, new List<StoreRouteScene.ObjectID> { StoreRouteScene.ObjectID.CopperOre }, out var frameWithinPicks);
                int afterFrameWithin = StoreRouteScene.AIChestSortBase.RowsCalls;
                StoreRouteScene.AIShare.NowMs = nowAfter;
                StoreRouteScene.AIShare.StoreRoledChests(server, player, new List<StoreRouteScene.ObjectID> { StoreRouteScene.ObjectID.CopperOre }, out var frameAfterPicks);
                int afterFrameAfter = StoreRouteScene.AIChestSortBase.RowsCalls;

                Check(afterRep == beforeRep + 1 && afterSameVer == afterRep
                      && view != null && view.Counts == "빈 상자 1" && view.Unused && view.Tags.TryGetValue(unusedKey, out var uTag) && uTag == "[안 씀]"
                      && afterExp == beforeExp + 1 && exp != null && exp.Next == ExpandNext.Run && exp.Steps.Count == 1 && exp.Steps[0].Chest == placed.Key && exp.Steps[0].Chest != unusedKey
                      && afterOwed == beforeOwed + 1 && owedPick == OwedStorePick.ToBaseChest && owedSpot != null && owedSpot.Key == "chest:9,9" && owedSpot.Key != $"chest:{unusedChest.X},{unusedChest.Y}"
                      && afterFrameWithin == beforeFrame && frameWithinPicks.Count == 1 && frameWithinPicks[0].m.tile.x == unusedChest.X && frameWithinPicks[0].m.tile.y == unusedChest.Y
                      && afterFrameAfter == beforeFrame + 1 && frameAfterPicks.Count == 1 && frameAfterPicks[0].m.tile.x == 9 && frameAfterPicks[0].m.tile.y == 9
                      && StoreRouteScene.AIPlayerSpikeMod.Errors.Count == 0,
                    $"production entry-point refresh: report ({view?.Counts}, unused={view?.Unused}, copies {afterRep - beforeRep}/{afterSameVer - afterRep}), normal store ({exp?.Steps.Count}:{exp?.Steps.Find(x => true)?.Chest}), owed store ({owedPick}:{owedSpot?.Key}), frame loop (within=({frameWithinPicks.Find(x => true).m?.tile.x},{frameWithinPicks.Find(x => true).m?.tile.y}), after=({frameAfterPicks.Find(x => true).m?.tile.x},{frameAfterPicks.Find(x => true).m?.tile.y}))");
            }
            finally { ChestRoleTable.UnusedOn = prevUnused; }
        }
        string sr = Src("AIShare.StoreRoute.cs"), pr = Src("AIPlanner.StoreRoute.cs"), planner = Src("AIPlanner.cs") + "\n" + Src("AIPlanner.Delivery.cs"), cs = Src("AIShare.ChestSort.cs"), deps = Src("AIShare.Deposits.cs");
        string facts = Body(sr, "private static (List<SortChest> rows, ChestRoleTable roles, bool live) RoledFacts(");
        string storeAll = Body(sr, "private static bool StoreRoledChestsOf(");
        Check(facts.Contains("AIStoreRoute.FactsFresh(e.ver, ver, e.ms, now, fresh ? 0 : RoledMinMs)") && facts.Contains("AIChestSortBase.TableVer()") && !sr.Contains("frameCount")
              && Body(cs, "private static void SaveRoles()").Contains("RoledDrop();") && Src("AIChestSortBase.cs").Contains("public static int TableVer() => AIBaseStockReader.State.Ver;")
              && deps.Contains("bool fresh = true, int maxRank = 2") && storeAll.Contains("DepositChestIn(world, player, it, p.x, p.z, b, fresh: false)"),
            "L5 wiring: RoledFacts bypasses RoledMinMs when fresh is true (same version still reuses), DepositChestIn defaults to fresh=true for non-frame callers, and StoreRoledChestsOf keeps fresh=false in its loop");
        string expand = Body(sr, "internal static ExpandResult StoreRouteExpand("), items = Body(sr, "internal static List<StoreItem> StoreItemsNow(");
        Check(expand.Contains("StoreItemName(st.Item) == null) return null;") && expand.Contains("AIStoreRoute.AskOf(st, f.rows, moved, StoreItemName)") && items.Contains("AIBrain.TryItemPublic(ask.Item, out filter, out _)")
              && sr.Contains("AIBrain.TryItemPublic(word, out ObjectID id, out _) && id != ObjectID.None ? id.ToString() : null"),
            "F2 wiring: the store's item read by TryItemPublic before Expand (the ask, the bag rows and the filter by one name); a word not read → as named");
        string act = Body(pr, "private static bool RouteAct("), gate = Body(pr, "private static bool StoreRouteGate(");
        Check(Count(act, "if (!S.Plan.RouteLater(st)) RouteFlush();") == 2 && Count(gate, "if (!S.Plan.RouteLater(st)) RouteFlush();") == 2
              && planner.Contains("{ RouteFlushIdle(); using (AIFrameProf.S(\"planner.report\")) ReportImpl(server, player, trigger); }")
              && planner.Contains("RouteFlushIdle(true);   // 상자분류정리 K5 검수 F1") && planner.IndexOf("RouteFlushIdle(true);", StringComparison.Ordinal) < planner.IndexOf("S.Plan.Set(src, steps);", StringComparison.Ordinal)
              && Body(pr, "private static void RouteFlushIdle(").Contains("if (replaced || !S.Plan.RouteWaiting()) RouteFlush();"),
            "F1 wiring: an original passing not expanded says the waiting lines; before every report (a stop, an end, a host goal, a hold) and before a new set they go, once");
    }

    // the spots DepositChestIn builds from the table (every chest known, a way, remembered unless said)
    static List<ShareChestSpot> Spots(List<SortChest> rows, string item, Func<SortChest, bool> remembered = null)
    {
        var l = new List<ShareChestSpot>();
        foreach (var c in rows) l.Add(new ShareChestSpot { Key = $"chest:{c.X},{c.Y}", X = c.X, Y = c.Y, Known = true, Route = true, Opened = c.Opened, Free = c.Free, Slots = c.Slots, HasItem = c.Has(item), Remembered = remembered == null || remembered(c) });
        return l;
    }
    static ShareChestSpot Pick(List<SortChest> rows, ChestRoleTable t, string item, float fx, float fy, out int rank, Func<SortChest, bool> remembered = null) =>
        AIStoreRoute.DepositChestRoled(Spots(rows, item, remembered), (x, y) => x >= -10 && x <= 10 && y >= -10 && y <= 10, fx, fy, St(item), rows, t, G(item), item, out rank);

    // ---- 8-1 24 · 4-1 · 4-2: the deposit chest by the roles
    static void Deposit()
    {
        var b = ChestSortTests.Base18(); var t = AIChestSort.Assign(b, true, null, G, St);
        var p0 = Pick(b, t, "CopperOre", 0, 0, out int r0);
        Check(p0 != null && p0.Key == "chest:2,-2" && r0 == 0, $"24 rank 0: CopperOre → [광물] 2,-2 holding it ({p0?.Key} rank {r0})");
        // its role chest full → its second chest, then an empty spare (empty first), then the pair, then the rest (설치물 first)
        var bf = ChestSortTests.Base18(); var tf = AIChestSort.Assign(bf, true, null, G, St);
        foreach (var c in bf) if (tf.Rank(c.Key, ChestGroup.Mineral) > 0) { c.Free = 0; c.Items["CopperOre"] = 9999 * 3; }
        var p1 = Pick(bf, tf, "CopperOre", 0, 0, out int r1);
        Check(p1 != null && r1 == 3 && tf.Spare(At(bf, p1.X, p1.Y).Key) && At(bf, p1.X, p1.Y).Empty, $"24 rank 3: the mineral chests full → an empty spare ({p1?.Key})");
        foreach (var c in bf) if (tf.Spare(c.Key)) { c.Free = 0; c.Items["Trophy"] = 1; c.Items.Remove("CopperOre"); }   // full, no stack of it to add to
        var p2 = Pick(bf, tf, "CopperOre", 0, 0, out int r2);
        Check(p2 != null && r2 == 4 && tf.Rank(At(bf, p2.X, p2.Y).Key, ChestGroup.Block) > 0, $"24 rank 4: and the spares full → the pair [블록] chest ({p2?.Key} {tf.Label(At(bf, p2.X, p2.Y).Key)})");
        foreach (var c in bf) if (tf.Rank(c.Key, ChestGroup.Block) > 0) c.Free = 0;
        var p3 = Pick(bf, tf, "CopperOre", 0, 0, out int r3);
        Check(p3 != null && r3 == 5 && tf.Rank(At(bf, p3.X, p3.Y).Key, ChestGroup.Placeable) > 0, $"24 rank 5: the rest, the 설치물 chest first ({p3?.Key})");
        foreach (var c in bf) c.Free = 0;
        Check(Pick(bf, tf, "CopperOre", 0, 0, out int r4) == null && r4 == -1, "24 every chest full → none (the item stays in the bag)");
        // keep never; an item of no group → rank 5 only
        var bk = ChestSortTests.Base18(); var tk = AIChestSort.Assign(bk, true, null, G, St); tk.Of(K(2, -2)).Keep = true;
        var pk = Pick(bk, tk, "CopperOre", 2, -2, out _);
        Check(pk != null && pk.Key != "chest:2,-2", $"24 a kept chest is never picked, even beside it ({pk?.Key})");
        var pu = Pick(ChestSortTests.Base18(), t, "Xxx", 0, 0, out int ru);
        Check(pu != null && ru == 5 && t.Rank(At(b, pu.X, pu.Y).Key, ChestGroup.Placeable) > 0, $"24 an item of no group → rank 5, the 설치물 chest first ({pu?.Key})");
        // the same rank: nearer first; at the same distance my memory's chest first (basestock #36 G8), then more free, then key
        var two = new List<SortChest> { ChestSortTests.C(K(1, 0), 1, 0), ChestSortTests.C(K(-1, 0), -1, 0), ChestSortTests.C(K(0, 5), 0, 5, ("Torch", 1)) };
        var t2 = new ChestRoleTable { Assigned = true }; t2.Of(K(0, 5)).R[ChestGroup.Placeable] = 1; t2.Of(K(1, 0)).R[ChestGroup.Mineral] = 1; t2.Of(K(-1, 0)).R[ChestGroup.Mineral] = 2;
        var a = Pick(two, t2, "CopperOre", 0, 0, out _, c => c.X != 1);
        Check(a != null && a.Key == "chest:1,0", $"24 the g chest's own rank first ([광물] before [광물2]) even when not in my memory ({a?.Key})");
        t2.Of(K(-1, 0)).R[ChestGroup.Mineral] = 1;
        var bb = Pick(two, t2, "CopperOre", 0, 0, out _, c => c.X != 1);
        Check(bb != null && bb.Key == "chest:-1,0", $"24 the same rank, the same distance → my memory's chest first (Remembered, basestock #36) ({bb?.Key})");
        var cc = Pick(two, t2, "CopperOre", 0.9f, 0, out _, c => c.X != 1);
        Check(cc != null && cc.Key == "chest:1,0", $"24 the same rank → nearer first ({cc?.Key})");
    }

    // ---- 8-1 25: no roles → exactly the old DepositChest (random chest lists)
    static void DepositSame()
    {
        var rnd = new Random(20261116); int bad = 0, n = 0; string first = null;
        for (int k = 0; k < 3000; k++)
        {
            var spots = new List<ShareChestSpot>(); var rows = new List<SortChest>();
            int m = rnd.Next(0, 9);
            for (int i = 0; i < m; i++)
            {
                int x = rnd.Next(-6, 7), y = rnd.Next(-6, 7);
                var s = new ShareChestSpot { Key = $"chest:{x},{y}", X = x, Y = y, Known = rnd.Next(5) > 0, Route = rnd.Next(5) > 0, Opened = rnd.Next(3) > 0, Free = rnd.Next(0, 4), Slots = 18, HasItem = rnd.Next(3) == 0 ? rnd.Next(1, 30) : 0, Remembered = rnd.Next(2) == 0 };
                spots.Add(s);
                if (rnd.Next(2) == 0) { var r = new SortChest { Key = K(x, y), X = x, Y = y, Opened = s.Opened, Free = s.Free }; r.Items["Wood"] = rnd.Next(0, 3); rows.Add(r); }
            }
            int stack = rnd.Next(2) == 0 ? 1 : 9999; float fx = rnd.Next(-3, 4), fy = rnd.Next(-3, 4);
            Func<int, int, bool> inBase = (x, y) => Math.Abs(x) <= 5 && Math.Abs(y) <= 5;
            var old = AIShareClaims.DepositChest(spots, inBase, fx, fy, stack);
            var roled = AIStoreRoute.DepositChestRoled(spots, inBase, fx, fy, stack, rnd.Next(2) == 0 ? rows : null, null, rnd.Next(0, 7), "CopperOre", out _);
            n++;
            if (!ReferenceEquals(old, roled)) { bad++; if (first == null) first = $"#{k} old {old?.Key} roled {roled?.Key}"; }
        }
        Check(bad == 0 && n == 3000, $"25 끔 동등: with no roles DepositChestRoled picks the very chest DepositChest picks ({n} random lists: known · way · base · opened · free · held · Remembered ties){(bad > 0 ? $" — {bad} differ, first {first}" : "")}");
    }

    // ---- 8-1 26 (review-k12 B5 · C4 · C5)
    static void ExpandFixes()
    {
        // B5: five [장비] chests of one free slot each, five swords (stack 1) → three shares (3 chests an item), 2 capped — not 'no room'
        var rows = new List<SortChest>(); var t = new ChestRoleTable { Assigned = true };
        for (int i = 0; i < 5; i++) { var c = ChestSortTests.C(K(i, 0), i, 0, ("CopperHelm", 1)); c.Free = 1; rows.Add(c); t.Of(c.Key).R[ChestGroup.Gear] = i + 1; }
        var other = ChestSortTests.C(K(0, 3), 0, 3, ("Torch", 3)); other.Free = 0; rows.Add(other); t.Of(other.Key).R[ChestGroup.Placeable] = 1;
        var bag = new List<StoreItem> { new StoreItem { Item = "TinSword", N = 5, Stack = 1, Group = ChestGroup.Gear, Slot = 0 } };
        var ask = new StoreAsk { Item = "TinSword", Named = "base" };
        var r = AIChestSort.Expand(ask, bag, rows, t, true, 0, 0);
        string tx = AIChestSort.RouteText(new List<ExpandResult> { r }, false);
        Check(r.Steps.Count == 3 && r.Capped.TryGetValue("TinSword", out int cap) && cap == 2 && r.Left.Count == 0 && !tx.Contains("넣을 곳 없어") && AIStoreRoute.HasMore(r),
            $"26 review-k12 B5: the 3-chest cap leaves 2 capped, not 'no room' ('{tx}')");
        foreach (var s in r.Steps) { var c = AIStoreRoute.RowAt(rows, s.X, s.Y); c.Free = 0; c.Items["TinSword"] = 1; }
        var again = AIStoreRoute.AgainItems(r, new List<StoreItem> { new StoreItem { Item = "TinSword", N = 2, Stack = 1, Group = ChestGroup.Gear, Slot = 3 } }, ask);
        var r2 = AIChestSort.Expand(new StoreAsk { Named = "base" }, again, rows, t, true, 0, 0);
        Check(again.Count == 1 && again[0].N == 2 && r2.Steps.Count == 2 && r2.Steps.TrueForAll(s => s.X >= 3) && r2.Capped.Count == 0 && r2.Left.Count == 0,
            $"26 재검수 B'4: once more → the two left into the other two [장비] chests ({string.Join(", ", r2.Steps.ConvertAll(s => s.X + "," + s.Y))})");
        // the 8-step cap: Over, then once more with the items over it (the bag after the first eight went in)
        var many = new Dictionary<string, int>(); foreach (var it in new[] { "CopperOre", "TinOre", "IronOre", "Wood", "Plank", "Fiber", "Slime", "Mushroom", "Torch", "Bomb" }) many[it] = 3;
        var b18 = ChestSortTests.Base18(); var t18 = AIChestSort.Assign(b18, true, null, G, St);
        var mbag = new List<StoreItem>(); foreach (var kv in many) mbag.Add(new StoreItem { Item = kv.Key, N = kv.Value, Stack = St(kv.Key), Group = G(kv.Key) });
        var e8 = AIChestSort.Expand(new StoreAsk { Named = "base" }, mbag, b18, t18, true, 0, 0);
        var left2 = AIStoreRoute.AgainItems(e8, mbag.FindAll(x => e8.Over.Contains(x.Item)), new StoreAsk { Named = "base" });
        var e8b = AIChestSort.Expand(new StoreAsk { Named = "base" }, left2, b18, t18, true, 0, 0);
        Check(e8.Steps.Count == 8 && e8.Over.Count == 2 && left2.Count == 2 && e8b.Steps.Count == 2 && e8b.Over.Count == 0, $"26 재검수 B'4: 8 steps, the 2 over them once more ({string.Join(",", e8.Over)})");
        // C4: one spare not seen, the others full — the first item's share takes it, the second item does not pile in too
        var c4 = new List<SortChest>(); var t4 = new ChestRoleTable { Assigned = true };
        void Full(string key, int x, int g, string item) { var c = ChestSortTests.C(key, x, 0, (item, 9999 * 2)); c.Free = 0; c4.Add(c); t4.Of(key).R[g] = 1; }
        Full(K(0, 0), 0, ChestGroup.Mineral, "CopperOre"); Full(K(1, 0), 1, ChestGroup.Food, "Mushroom"); Full(K(2, 0), 2, ChestGroup.Placeable, "Torch"); Full(K(3, 0), 3, ChestGroup.Block, "Wood");
        var u = new SortChest { Key = K(5, 5), X = 5, Y = 5, Opened = false, Free = 0, Slots = 18 }; c4.Add(u);
        var r4 = AIChestSort.Expand(new StoreAsk { Named = "base" }, new List<StoreItem> { new StoreItem { Item = "TinOre", N = 4, Stack = 9999, Group = ChestGroup.Mineral }, new StoreItem { Item = "CarrockSeed", N = 3, Stack = 9999, Group = ChestGroup.Food } }, c4, t4, true, 0, 0);
        var ore = r4.Steps.Find(s => s.Item == "TinOre"); var seed = r4.Steps.Find(s => s.Item == "CarrockSeed");
        Check(ore != null && ore.Chest == u.Key && ore.Rank == 3 && seed == null && r4.Left.ContainsKey("CarrockSeed") && !u.Opened,
            $"26 review-k12 C4: a spare not seen takes one share only (TinOre into it, the seeds not after it); the caller's row unchanged");
        // C5: the last share with a count and keep both says both
        var b3 = ChestSortTests.Base18(); var t3 = AIChestSort.Assign(b3, true, null, G, St);
        At(b3, -4, 1).Free = 0; At(b3, -4, 1).Items["Wood"] = 9999 - 6;
        var r5 = AIChestSort.Expand(new StoreAsk { Item = "Wood", Count = 10, Keep = 5, Named = "chest:-5,-1", NamedKey = K(-5, -1) }, new List<StoreItem> { new StoreItem { Item = "Wood", N = 50, Stack = 9999, Group = 2 } }, b3, t3, true, 0, 0);
        string t5 = AIChestSort.RouteText(new List<ExpandResult> { r5 }, false);
        Check(t5.Contains("Wood 6→[블록] -4,1") && t5.Contains("Wood 4(keep 5)→"), $"26 review-k12 C5: the last share says its count and keep ('{t5}')");
    }

    // ---- 8-1 27 · 28: the marks when the plan comes, the ask, the route steps, a route step's chest at its start
    static void Marks()
    {
        Func<PlanStep, ChestSortScope> scope = st =>
        {
            if (st.Where == null || st.Where == "base") return ChestSortScope.Full;
            return AIPlanCode.TileOf(st.Where, out int x, out int y) ? (Math.Abs(x) <= 10 && Math.Abs(y) <= 10 ? ChestSortScope.Full : x > 40 ? ChestSortScope.CapOnly : ChestSortScope.None) : ChestSortScope.None;
        };
        var steps = new List<PlanStep>
        {
            new PlanStep("store", "CopperOre", 12, "chest:-4,1"), new PlanStep("store", "Wood", 0, "base"), new PlanStep("store", "Fiber", 3, "chest:50,50"),
            new PlanStep("take", "Wood", 10, "chest:2,-2"), new PlanStep("store", null, 0), new PlanStep("store", "Slime", 2, "chest:-90,90"), new PlanStep("craft", "Torch", 1),
        };
        var texts = steps.ConvertAll(s => s.Text);
        int n = AIStoreRoute.Mark(steps, scope);
        Check(n == 3 && steps[0].StoreRoute && steps[1].StoreRoute && !steps[2].StoreRoute && !steps[3].StoreRoute && steps[4].StoreRoute && !steps[5].StoreRoute && !steps[6].StoreRoute,
            "27 marked: the stores into the main base (chest:x,y · base · none); an outpost chest, a chest outside every base, a take, a craft: not");
        bool same = true; for (int i = 0; i < steps.Count; i++) if (steps[i].Text != texts[i]) same = false;
        Check(same && steps[0].Where == "chest:-4,1", "27 the marks change no where (the report, the record and PlanResult show the step as written)");
        var b = ChestSortTests.Base18(); var t = AIChestSort.Assign(b, true, null, G, St);
        var ask = AIStoreRoute.AskOf(steps[0], b);
        Check(ask.Item == "CopperOre" && ask.Count == 12 && ask.Keep == -1 && ask.NamedKey == K(-4, 1) && ask.Named == "chest:-4,1" && AIStoreRoute.AskOf(new PlanStep("store", "null", 0), b).Item == null,
            "4-3-2 the ask: item, count, keep, the named chest's row key");
        Check(AIStoreRoute.AskOf(steps[0], b, 5).Count == 7 && AIStoreRoute.AskOf(steps[0], b, 12) == null, "28 a route step again: its count less what it put; all put → nothing to ask");
        var r = AIChestSort.Expand(ask, new List<StoreItem> { new StoreItem { Item = "CopperOre", N = 12, Stack = 9999, Group = 1, Slot = 4 } }, b, t, true, 0, 0);
        var rs = AIStoreRoute.StepsOf(r);
        Check(rs.Count == 1 && rs[0].Text == "store CopperOre 12 chest:2,-2" && rs[0].Keep == -1 && rs[0].Slot == -1 && !rs[0].StoreRoute, $"4-3-2 2 the route step: '{rs[0].Text}'");
        var rk = AIStoreRoute.StepsOf(new ExpandResult { Steps = { new RouteStep { Item = "Wood", Count = 0, Keep = 5, Slot = 3, X = -4, Y = 1 } } });
        Check(rk[0].Text == "store Wood chest:-4,1 keep=5 slot=3", $"4-3-2 2 a keep share, a slot named: '{rk[0].Text}'");
        // 28: the chest at the start — room / full / gone / not seen
        At(b, 2, -2).Free = 0; At(b, 2, -2).Items["CopperOre"] = 9999 * 2 - 5;
        Check(AIStoreRoute.RoomFor(b, "chest:2,-2", "CopperOre", 9999, 5) && !AIStoreRoute.RoomFor(b, "chest:2,-2", "CopperOre", 9999, 6) && !AIStoreRoute.RoomFor(b, "chest:9,9", "CopperOre", 9999, 1),
            "28 its chest takes 5 (on its stack), not 6; a chest gone from the table: no");
        b.Add(new SortChest { Key = K(7, 7), X = 7, Y = 7, Opened = false }); Check(AIStoreRoute.RoomFor(b, "chest:7,7", "CopperOre", 9999, 50), "28 a chest not seen: as planned (the errand finds out)");
        // 28: a route step full now → its own amount again, into the chests with room now (the next mineral chest)
        var again = AIChestSort.Expand(AIStoreRoute.AskOf(new PlanStep("store", "CopperOre", 12, "chest:2,-2"), b), new List<StoreItem> { new StoreItem { Item = "CopperOre", N = 12, Stack = 9999, Group = 1 } }, b, t, true, 0, 0);
        int sum = 0; foreach (var s in again.Steps) sum += s.Count;
        Check(again.Next == ExpandNext.Run && sum == 12 && again.Steps[0].Chest == K(2, -2) && again.Steps[0].Count == 5 && again.Steps.Count == 2, $"28 full now → 5 into it, 7 into the next ({string.Join(" + ", again.Steps.ConvertAll(s => s.Count + "→" + s.Label))})");
        Check(AIStoreRoute.RetryMax == 2 && AIStoreRoute.HostMax == 3, "28 재검수 B'1 · B'5: twice again per original step, three host shares more at most");
    }

    // ---- 4-3-2 2 · 재검수 B'6 · 검수 C6: the queue
    static void Queue()
    {
        var q = new AIPlanQueue();
        var craft = new PlanStep("craft", "Torch", 1); var store = new PlanStep("store", null, 0, "base") { StoreRoute = true }; var gather = new PlanStep("gather", "Wood", 10);
        q.Set("llm:a#1", new List<PlanStep> { craft, store, gather });
        q.Advance();
        var r1 = new PlanStep("store", "CopperOre", 12, "chest:2,-2"); var r2 = new PlanStep("store", "Wood", 30, "chest:-4,1");
        var o = new StoreRouteOrigin { Step = store };
        bool ok = q.RouteReplace(q.Index, new List<PlanStep> { r1, r2 }, o);
        Check(ok && q.Count == 4 && q.Index == 1 && ReferenceEquals(q.Current, r1) && q.KindOf(r1) == AIPlanCode.Route && q.ByCode.Contains(r2) && !q.ByCode.Contains(store) && q.IndexOf(store) < 0,
            "4-3-2 2 Replace: the store's place to its two route steps (kind route, by code), Index on the first");
        string rep = q.ReportJson(s => s);
        Check(rep.Contains("store CopperOre 12 chest:2,-2 (코드: 용도 상자로 나눔)") && rep.Contains("store Wood 30 chest:-4,1 (코드: 용도 상자로 나눔)") && AIPlanCode.ReportMark(null) == "" && !AIPlanCode.Soft(AIPlanCode.Route),
            "4-3-2 2 ReportMark: '(코드: 용도 상자로 나눔)' on route steps only; a route step is not soft");
        var back = q.RouteBack(new List<PlanStep> { r1, r2, gather });
        Check(back.Count == 2 && ReferenceEquals(back[0], store) && ReferenceEquals(back[1], gather) && ReferenceEquals(q.RouteOriginStep(r2), store),
            "재검수 B'6 RouteBack: the route steps of one origin count as the LLM's one store step");
        var dropped = AIPlanDropped.DroppedBySet(back, q.ByCode, new List<PlanStep> { new PlanStep("goto", null, 0, "tile:1,1") }, -1, out int codeSkipped, out _);
        Check(dropped.Count == 2 && ReferenceEquals(dropped[0], store) && codeSkipped == 0, "재검수 B'6 plan_dropped: a new set counts the store step it dropped (not left out as a code step)");
        Check(!q.RouteLast(r1) && q.RouteLast(r2) && q.OriginOf(gather) == null && ReferenceEquals(q.OriginOf(r1), o), "4-3-2 4 the last route step of its origin");
        var r3 = new PlanStep("store", "Fiber", 5, "chest:4,1");
        Check(q.RouteInsertAfter(q.IndexOf(r2), new List<PlanStep> { r3 }, o) && q.IndexOf(r3) == q.IndexOf(r2) + 1 && q.RouteLast(r3) && !q.RouteLast(r2) && q.KindOf(r3) == AIPlanCode.Route,
            "재검수 B'4 the items over the caps right after the last route step, the same origin");
        // C6: two stores of one plan → their line waits for the later one
        var later = new PlanStep("store", "Slime", 3, "base") { StoreRoute = true };
        q.InsertBefore(q.Count, new List<PlanStep> { later }, null);
        q.ByCode.Remove(later); q.CodeKind.Remove(later);   // an LLM step (InsertBefore marks by code)
        Check(q.RouteLater(r3) && !q.RouteLater(later), "검수 C6 a later store still to go into role chests → the line waits");
        o.Results.Add(new ExpandResult { Named = "base" }); q.RouteTell(o); q.RouteTell(o);
        var l = q.RouteFlush();
        Check(l.Count == 1 && q.RouteFlush().Count == 0 && o.Told, "검수 C6 an origin's results said once");
        // off: a queue no route step went into is as before (nothing in RouteOf, RouteBack the same steps)
        var q2 = new AIPlanQueue(); q2.Set("llm:a#2", new List<PlanStep> { craft, gather });
        var same = q2.RouteBack(q2.Steps());
        Check(q2.RouteOf.Count == 0 && same.Count == 2 && ReferenceEquals(same[0], craft) && q2.ReportJson(s => s) == new Func<string>(() => { var q3 = new AIPlanQueue(); q3.Set("llm:a#2", new List<PlanStep> { craft, gather }); return q3.ReportJson(s => s); })(),
            "42 off: no route step, RouteBack gives the steps as they are, the report as before");
    }

    // ---- 8-1 29: the host's store goal (N5 · 재검수 B'5)
    static void Host()
    {
        var b = ChestSortTests.Base18(); var t = AIChestSort.Assign(b, true, null, G, St);
        At(b, 2, -2).Free = 0; At(b, 2, -2).Items["CopperOre"] = 9999 * 2 - 9;
        var r = AIChestSort.Expand(new StoreAsk { Item = "CopperOre", Count = 30, Named = "chest:-4,1", NamedKey = K(-4, 1) }, new List<StoreItem> { new StoreItem { Item = "CopperOre", N = 40, Stack = 9999, Group = 1 } }, b, t, true, 0, 0);
        AIStoreRoute.HostGoalOf(r.Steps[0], r.Steps.Count == 1, out string w0, out int c0, out int k0);
        var next = AIStoreRoute.HostNext(r);
        AIStoreRoute.HostGoalOf(next[0], true, out string w1, out int c1, out int k1);
        Check(r.Steps.Count == 2 && w0 == "chest:2,-2" && c0 == 9 && k0 == -1 && next.Count == 1 && w1 != w0 && c1 == 21 && k1 == -1,
            $"29 the host goal: the first role chest and its share ({w0} {c0}), the rest after it ({w1} {c1}) — not the chest named");
        var rk = AIChestSort.Expand(new StoreAsk { Item = "CopperOre", Keep = 5, Named = "chest:-4,1", NamedKey = K(-4, 1) }, new List<StoreItem> { new StoreItem { Item = "CopperOre", N = 40, Stack = 9999, Group = 1 } }, b, t, true, 0, 0);
        AIStoreRoute.HostGoalOf(rk.Steps[0], rk.Steps.Count == 1, out _, out int ck0, out int kk0);
        AIStoreRoute.HostGoalOf(rk.Steps[rk.Steps.Count - 1], true, out _, out int ck1, out int kk1);
        Check(rk.Steps.Count == 2 && ck0 == 9 && kk0 == -1 && ck1 == 0 && kk1 == 5, "29 keep only: a count before, keep=5 on the last share");
        var many = new ExpandResult(); for (int i = 0; i < 6; i++) many.Steps.Add(new RouteStep { Item = "Wood", Count = 1, X = i });
        Check(AIStoreRoute.HostNext(many).Count == AIStoreRoute.HostMax, "29 재검수 B'5 three shares more at most");
        string line = AIChestSort.RouteText(new List<ExpandResult> { r }, true);
        Check(line.StartsWith("store: 호스트 요청 — 지목 chest:-4,1([블록]) 대신 용도 상자에 넣음 — CopperOre 9→[광물] 2,-2") && line.Length <= AIChestSort.RouteTextMax, $"29 · 30 the host's line: '{line}'");
    }

    // ---- 8-1 30 · 4-3-5 · 4-2: the lines
    static void Texts()
    {
        var b = ChestSortTests.Base18(); var t = AIChestSort.Assign(b, true, null, G, St);
        var bag = new List<StoreItem> { new StoreItem { Item = "CopperOre", N = 12, Stack = 9999, Group = 1 }, new StoreItem { Item = "Wood", N = 30, Stack = 9999, Group = 2 } };
        var e1 = AIChestSort.Expand(new StoreAsk { Item = "CopperOre", Count = 12, Named = "chest:-4,1", NamedKey = K(-4, 1) }, bag, b, t, true, 0, 0);
        var e2 = AIChestSort.Expand(new StoreAsk { Item = "Wood", Count = 30, Named = "chest:2,-2", NamedKey = K(2, -2) }, bag, b, t, true, 0, 0);
        string one = AIChestSort.RouteText(new List<ExpandResult> { e1, e2 }, false);
        Check(one.Split(new[] { "store:" }, StringSplitOptions.None).Length == 2 && one.Contains("CopperOre 12→[광물] 2,-2") && one.Contains("Wood 30→[블록] -4,1") && one.Length <= 100, $"30 two stores of a plan → one line: '{one}'");
        var full = ChestSortTests.Base18(); foreach (var c in full) { c.Free = 0; if (c.Empty) c.Items["Trophy"] = 1; } foreach (var c in full) c.Items.Remove("CopperOre");
        var nr = AIChestSort.Expand(new StoreAsk { Item = "CopperOre", Count = 12, Named = "base" }, bag, full, AIChestSort.Assign(ChestSortTests.Base18(), true, null, G, St), true, 0, 0);
        string nt = AIStoreRoute.NoRoomText(nr, G, false, new ChestTableAge(true, 10_000, 13_999)), nh = AIStoreRoute.NoRoomText(nr, G, true, ChestTableAge.None);
        // K5-1 (이동 재구축 3c-3): the table full is a fact known before any walk — blocked as before (nothing walks), the words name the chests
        // the item would go to (their rank order, 3 and '외 n곳'), when the table was read before the block and what lets it go; not cut
        var order = AIChestSort.RoleOrder(full, AIChestSort.Assign(ChestSortTests.Base18(), true, null, G, St), 1, "CopperOre", 9999, 0, 0, anyRoom: true);
        bool listed = nr.FullAt.Count == ExpandResult.FullAtMax && nr.FullAtAll == order.Count && nr.FullAt[0].x == order[0].c.X && nr.FullAt[0].y == order[0].c.Y && nr.FullAt[1].x == order[1].c.X;
        Check(nr.Next == ExpandNext.Blocked && nr.Steps.Count == 0 && listed
              && nt.StartsWith("store: CopperOre 12 넣을 상자 없음 — [광물]·여분·[블록]·나머지 기지 상자 모두 가득(표는 막힘 3초 전 읽음): (" + order[0].c.X + "," + order[0].c.Y + ")", StringComparison.Ordinal)
              && nt.EndsWith($" · 외 {order.Count - 3}곳. 이 가운데 하나에 빈 칸이 생기거나 상자를 더 놓으면 넣을 수 있음 — 가방에 둠", StringComparison.Ordinal) && !nt.EndsWith("…") && !nt.Contains("표 3초 전)") && !nt.Contains("team.base 규칙")
              && nh.StartsWith("store: 호스트 요청 — CopperOre 12 넣을 상자 없음") && nr.Why == "넣을 상자 없음 — 용도·넘침 상자 모두 가득(표)", $"4-3-5 · K5-1 no chest: '{nt}'");
        string ov = AIStoreRoute.DepositOverText(ChestGroup.Mineral, "CopperBar", -4, 1, ChestRoleFact.Group(ChestGroup.Block));
        Check(ov == "[광물] 상자 가득 — CopperBar는 chest:-4,1([블록] 상자)에 넣음", $"4-2 the overflow line: '{ov}'");
    }

    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal); if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int j = b; j >= 0 && j < src.Length; j++) { if (src[j] == '{') depth++; else if (src[j] == '}' && --depth == 0) return src.Substring(i, j - i + 1); }
        return "";
    }
    static int Count(string s, string w) { int n = 0, i = 0; while ((i = s.IndexOf(w, i, StringComparison.Ordinal)) >= 0) { n++; i += w.Length; } return n; }
    static bool Early(string body, string word = "ChestSortActive") { int b = body.IndexOf('{'), i = body.IndexOf(word, StringComparison.Ordinal); return body.Length > 0 && b >= 0 && i > b && i - b < 320; }

    // ---- 42 · the wiring (read from the sources)
    static void Wiring()
    {
        string sr = Src("AIShare.StoreRoute.cs"), pr = Src("AIPlanner.StoreRoute.cs"), share = Src("AIShare.Deposits.cs"), planner = Src("AIPlanner.cs"),
            goals = Src("AIGoals.cs"), inv = Src("AIInventory.cs"), menu = Src("AIInventoryMenu.cs"), abase = Src("AIBase.cs"), cs = Src("AIShare.ChestSort.cs");
        foreach (var head in new[] { "private static bool RoledOn(", "private static bool RoledDepositIn(", "private static void ChestStoredRole(", "internal static ChestSortScope StoreScope(", "internal static ExpandResult StoreRouteExpand(",
            "internal static ExpandResult StoreRouteAgain(", "internal static bool RouteStepRoomOk(", "internal static string CodeStoreRepick(", "public static bool HostStoreRoute(", "public static void HostStoreBound(",
            "internal static bool HostStoreNext(", "private static bool StoreRoledChestsOf(","internal static bool SortFullAt(", "public static bool QuickStackOff(" })
            Check(Early(Body(sr, head)), $"42 {head.Trim()} … returns as before when not active");
        foreach (var head in new[] { "private static void StoreRouteMark(", "private static bool StoreRouteGate(", "private static bool StoreRouteFirst(", "private static bool RouteBlocked(", "private static void RouteDone(", "private static bool HostStoreGoOn(" })
            Check(Early(Body(pr, head), "AITestSwitches.ChestSortActive"), $"42 {head.Trim()} … nothing when not active");
        // 4-1: DepositChestIn — public entry delegates to DepositChestInInternal; roled pick runs before PickByWay
        string dciPub = Body(share, "public static ShareChestSpot DepositChestIn(");
        string dci = Body(share, "internal static ShareChestSpot DepositChestInInternal(");
        int roledAt = dci.IndexOf("if (RoledDepositIn(server, player, item, fromX, fromY, b, spots, mem, out var roled, order, fresh, materialPlans, maxRank, onRankSkipped)) return roled;", StringComparison.Ordinal);
        string pbw = Body(share, "internal static ShareChestSpot PickByWay(");
        Check(dciPub.Contains("DepositChestInInternal(server, player, item, fromX, fromY, b, order, fresh, null, maxRank, onRankSkipped)")
              && roledAt > 0 && roledAt > dci.IndexOf("spots.Add(s); mem[s] = c;", StringComparison.Ordinal) && roledAt < dci.IndexOf("return PickByWay(", StringComparison.Ordinal)
              && dci.Contains("spots => AIShareClaims.DepositChest(spots, (x, y) => AIShareBases.InBase(b, x, y), fromX, fromY, StackOf(item)), order, materialPlans, maxRank, onRankSkipped);")
              && pbw.Contains("rank[s] = AIWayLayer.Memory.ChestRank(") && pbw.Contains("int max = order != null ? int.MaxValue : MaxPlans;") && pbw.Contains("for (int r = 0; r <= rankCap && got == null && plans < max; r++)") && pbw.Contains("foreach (var s in spots) s.Route = route[s] && rank[s] == r && !noPlan.Contains(s);") && pbw.Contains("AIInventory.ErrandRoute(server, player, mem[best], out int steps, out _, materialPlans: materialPlans);")
              && dci.Contains("foreach (var c in AIBase.KnownChests())"),
            "DepositChestIn runs roled pick before fallback PickByWay over KnownChests ordered by failure memory");
        string ns = Body(share, "public static void NoteStored(");
        Check(ns.IndexOf("ChestStoredRole(world, x, y, item, n);", StringComparison.Ordinal) > ns.IndexOf("!ChestKey(world, chest, out string key, out int x, out int y)) return;", StringComparison.Ordinal)
              && ns.IndexOf("ChestStoredRole(", StringComparison.Ordinal) < ns.IndexOf("Registry.OwedCount(me, item.ToString()) <= 0", StringComparison.Ordinal) && !share.Contains("AIChestSort."),
            "4-2 rank 3 · review-k12 B3: a confirmed store gives a spare its group (NoteStored, before the owed check); AIShare.cs names no Core sort rule");
        // the step starts: right after the chest gate, before CheckGoal
        Check(PlannerStartScene.Run("current", "route") == "chest-store route-store",
            "4-3-2 2 the shared storage checks run the store route immediately after the chest gate");
        string apply = Body(planner, "private static void Apply(World server");
        int mark = apply.IndexOf("if (steps != null) StoreRouteMark(server, player, steps);", StringComparison.Ordinal), first = apply.IndexOf("if (StoreRouteFirst(server, player, now))", StringComparison.Ordinal);
        Check(mark > apply.IndexOf("ChestMarkPlan(server, player, steps)", StringComparison.Ordinal) && mark < apply.IndexOf("reject = CheckReason(", StringComparison.Ordinal)
              && first > apply.IndexOf("ShareSetFront(server, player);", StringComparison.Ordinal) && first < apply.IndexOf("AIFrameProf.S(\"pa.goal\")", StringComparison.Ordinal),
            "4-3-2 Apply: the marks before CheckReason (beside the chest marks); step 1's routing after the front deposit, before its SetGoalFrom");
        string srK5 = Src("AIPlanner.StepResult.cs"), ended = Body(srK5, "internal static void Settle("), doneSide = Body(srK5, "private static void DoneSide("), handles = Body(srK5, "private static bool CodeHandles(");
        Check(ended.IndexOf("if (HostStoreGoOn(server, player, trigger, r.Step, r.Source)) return;", StringComparison.Ordinal) >= 0 && ended.IndexOf("if (HostStoreGoOn(", StringComparison.Ordinal) < ended.IndexOf("bool done = ", StringComparison.Ordinal)
              && doneSide.IndexOf("RouteDone(server, player, S.Plan.Current);", StringComparison.Ordinal) > doneSide.IndexOf("ShareAfterDone(server, player, r.Step, r.Source);", StringComparison.Ordinal)
              && ended.IndexOf("DoneSide(server, player, r, now);", StringComparison.Ordinal) < ended.IndexOf("RunSteps(", StringComparison.Ordinal)
              && AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Soft = true }).GoesOn && ended.IndexOf("handled = CodeHandles(", StringComparison.Ordinal) >= 0 && srK5.IndexOf("internal static void Settle(", StringComparison.Ordinal) < srK5.IndexOf("case SettleStep.Hold:", StringComparison.Ordinal)
              && handles.IndexOf("if (RouteBlocked(", StringComparison.Ordinal) > handles.IndexOf("K1PutBack(", StringComparison.Ordinal),
            "4-3-2 3 · 4 · 4-3-3 OnGoalEnded: the host store's next share first; an original's end after the deposits; a route step blocked before the soft and stop branches");
        string blocked = Body(pr, "private static bool RouteBlocked(");
        Check(blocked.Contains("bool tried = o.Retries < AIStoreRoute.RetryMax;") && blocked.Contains("o.AvoidedChests.Add(failedTile);") && blocked.Contains("AIShare.StoreRouteExpand(server, player, st, AIInventory.MovedOfLastGoal(), out _, st.Where, o.AvoidedChests, clearNamedKey: !o.OriginNamed, forceUnused: o.OriginUnused)") && blocked.Contains("S._startCurrent = true;"),
            "재검수 B'1 a route step blocked: what it did not put again (twice per original), accumulating avoided chests, started on the next tick");
        int iFalse = blocked.IndexOf("retriedOtherChest = false;", StringComparison.Ordinal);
        int iStart = blocked.IndexOf("S._startCurrent = true;", StringComparison.Ordinal);
        int iTrue = blocked.IndexOf("retriedOtherChest = true;", StringComparison.Ordinal);
        Check(blocked.Contains("out bool retriedOtherChest)")
              && iFalse > 0 && iStart > iFalse && iTrue > iStart && Count(blocked, "retriedOtherChest = true;") == 1
              && handles.Contains("if (RouteBlocked(server, player, trigger, r.What, r.GoalRev, out bool retriedOtherChest)) { if (retriedOtherChest) r.Handling = StepHandling.RetriedOtherChest; return true; }"),
            "RouteBlocked sets retriedOtherChest only in the other-chest retry branch and CodeHandles assigns Handling only when true");
        Check(Body(planner, "public static void OnHostGoal(").Contains("if (_hostGoOn) {") && Body(pr, "private static bool HostStoreGoOn(").Contains("try { AIGoals.SetGoal(server, player, GoalKind.Store, item, item.ToString(), count, \"host\", where, keep, slot); }\n            finally { _hostGoOn = false; }"),
            "재검수 B'5 the next share is a host goal set quietly (no host_goal report, the host order as it is)");
        string drop = Body(planner, "private static DropView DropSnapshot(");
        Check(Count(drop, "S.Plan.RouteBack(v.O)") == 2 && drop.Contains("if (AITestSwitches.ChestSortActive) { v.O = S.Plan.RouteBack(v.O);"), "재검수 B'6 plan_dropped: the LLM's store step in place of its route steps (running and held plans)");
        Check(goals.Contains("if (AITestSwitches.ChestSortActive && !AIShare.HostStoreRoute(server, player, item, ref n, ref keep, slot, ref destination, named != destination)) return;")
              && goals.IndexOf("AIShare.HostStoreRoute(", StringComparison.Ordinal) < goals.IndexOf("SetGoal(server, player, kind, item, nm, n, \"host\", destination, keep, slot);", StringComparison.Ordinal)
              && goals.Contains("SetGoal(server, player, kind, item, nm, n, \"host\", destination, keep, slot);\n                if (AITestSwitches.ChestSortActive) AIShare.HostStoreBound(Goal);"),
            "4-3-3 (N5) the host's /ai goal 보관 <item>: to its first role chest before SetGoal (only when active)");
        // 4-3-4: the quick stacks off in the sorted base, the old lines as they were
        Check(inv.Contains("if (!AIShare.QuickStackOff(world, nearby))") && inv.Contains("if (!AIShare.QuickStackOff(world, new List<Entity> { chest }))") && inv.Contains("Add(new AIInventoryMove { mode = \"quickstack_nearby\", label = $\"근처 상자 {nearby.Count}개(10칸 안)에 같은 종류 빠른 쌓기"),
            "4-3-4 the two quick stacks (nearby, the opened chest) not offered into the sorted base");
        // 3-7 1 · 4: the chest path's direct store and walk to a remembered chest — not into the sorted base; the place line as it was (BSTP)
        // 기지 선택 검수 중요 1: both loops ask AIBase.StoreChestFor, which ends with PrepStoreOk (ErrandScene BP-8 runs it)
        Check(Count(abase, "if (!StoreChestFor(server, g, m, sortOn, namedWhere)) continue;") == 2 && abase.Contains("        return AIShare.PrepStoreOk(server, m.tile.x, m.tile.y);\n    }")
              // 상자-후보-기지밖 (E): the place line's old count is BaseRoom's fallback (off: the same count; BAGTIDY-CHESTOUTSIDE CO-4)
              && abase.Contains("if (n == 0 && ci != ObjectID.None && haveChest > 0 && placeHere && !BaseRoom())")   // 보관base-통합 A10
              && abase.Contains("BaseRoomForStore(server, player, bag, g.where, () => StoreRoomChests(g.where).Exists(m2 => !AIChestWay.Of(m2.tile).NoWay && MayStoreKnownChest(server, player, m2, bag, inView)))"),
            "3-7 1 · 4 the store goal's chest path: no direct store / walk into the sorted base (the place line as it was)");
        string script = Body(menu, "internal static AICandidate ScriptChestErrand(");
        // 기지 선택 base 통일: where=base reads the main base's roles (StoreRoledChestsMain), where none the base I stand in's (ErrandScene BU-1~4)
        int rl = script.IndexOf("AIShare.StoreRoledChests(world, player, items, out roled)", StringComparison.Ordinal);
        Check(rl > script.IndexOf("if (items.Count == 0) return null;", StringComparison.Ordinal) && rl < script.IndexOf("var chests = ScriptChestOrder(world, player, observation.pos.xz, g, named, tile, baseWord, out bool mainNext);", StringComparison.Ordinal)
              && script.Contains("g.kind == GoalKind.Store && !named && (baseWord ? AIShare.StoreRoledChestsMain(world, player, items, out var roled) : AIShare.StoreRoledChests(") && Count(menu, "AIBase.KnownChests()") == 5,   // 기지 선택: PickedBaseErrand (ScriptChestErrand's in ScriptChestOrder now)
            "4-3-3 the host's store with no item: each item's role chest first (no nearest chest after it); the errand places' KnownChests as they were (BSTC-menu 5)");
        Check(cs.Contains("StoreRouteClear();") && Body(sr, "private static void StoreRouteClear()").Contains("_hostStore.Clear();"), "leaving the world clears the K5 tables (beside ChestSortClear)");
        // the basestock reads through the thin helper only (InBase, rows, the table's age)
        Check(!sr.Contains("AIShareBases.InBase(") && !sr.Contains("BaseChestRows(") && !sr.Contains("AIBaseStockReader") && !pr.Contains("AIBaseStockReader") && !pr.Contains("KnownChests(")
              && Src("AIChestSortBase.cs").Contains("public static bool InBase(ShareBase b, int x, int y) => AIShareBases.InBase(b, x, y);"),
            "the base stock reads (InBase, the table's rows and age) only in AIChestSortBase");
        // the brief is not touched; the store: lines are events (facts), no chat words (N5)
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        Check(!brief.Contains("route") && !brief.Contains("용도 상자로 나눔") && !sr.Contains("Say(") && !pr.Contains("Say("), "6장 · N5 the brief as it is; code writes facts (events), the LLM says why");
    }
}
