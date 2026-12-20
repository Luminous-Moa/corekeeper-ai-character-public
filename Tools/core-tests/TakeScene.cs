// The stand-ins the cut brain code runs on (srccut/SrcCut.cs → obj/srccut.g.cs, namespace TakeScene) and the scenes:
//   TK1  AIBrain.CraftScript's take block note as it is — a where-less take that saw none of the item in a chest it can walk to says what
//        it saw and when, and never says 'none seen' of a chest it saw holding the item (that one is a no-way chest, said apart)
//   TK2  AIBase.StoredRow · StoredChestOk · StoredRows · StoredTried · StoredChestKnown · TakeOrGo as they are — a stored chest item in a
//        chest found with no way lately is taken from after the others: the chest is not made and the take line offers that chest; a
//        chest tried (its take's plan did not stand, or its walk failed again) is left out of both, and with none left the chest is made
//   TK3  AIShare.PickByWay as it is — the deposit's order with no way planned (the held words' chests): the pick's own chests in its order
//        (never one outside the base nor one seen full), no route asked; the pick itself as before
// The rules of Core (AIStockScope, AIStockWords, AIChestSort, AIShareClaims) are the real ones.
using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace TakeScene
{
    public enum ObjectID { None = 0, Wood = 1, WoodenChest = 2, CopperBar = 3 }
    public sealed class World { }
    public struct Entity : IEquatable<Entity>
    {
        public static readonly Entity Null = default;
        public int Index;
        public bool Equals(Entity other) => Index == other.Index;
        public override bool Equals(object obj) => obj is Entity e && Equals(e);
        public override int GetHashCode() => Index;
        public static bool operator ==(Entity a, Entity b) => a.Index == b.Index;
        public static bool operator !=(Entity a, Entity b) => a.Index != b.Index;
    }
    public sealed class AIGoal { public GoalKind kind = GoalKind.Take; public ObjectID item = ObjectID.None; public string where = ""; public int count, slot = -1; }
    public static class AIGoals { public static AIGoal Goal = new AIGoal(); }
    public static class AITestSwitches { public static bool ChestSortActive; }
    public static class AIBody { public static float3 At; public static float3 Pos(World w, Entity p) => At; public static int2 TileOf(float3 p) => new int2((int)math.round(p.x), (int)math.round(p.z)); }
    public static partial class AIBase
    {
        public sealed class ChestMem { public ObjectID id = ObjectID.WoodenChest; public int2 tile; public long openedUnix; public bool fromTable, tableFresh; public int free = 3, slots = 10; public Dictionary<ObjectID, int> items = new Dictionary<ObjectID, int>(); }
        public static readonly List<ChestMem> Known = new List<ChestMem>();
        public static List<ChestMem> KnownChests() => new List<ChestMem>(Known);
        public static string Picked;
        public static bool PickedBaseKnown(string where) => Picked == where;
        public static bool InPickedBase(string where, int2 tile) => Picked == where && math.all(tile == new int2(-52,23));
        // the cut StoredChestOk / StoredChestKnown are private: the scene asks through these
        public static bool Ok(ChestMem c, ObjectID ci) => StoredChestOk(c, ci);
        public static bool KnownHolds(ObjectID ci) => StoredChestKnown(ci);
        // the cut TakeOrGo's chest words and the chests in view (none here: every chest is out of view)
        public class ChestView { public Entity entity; public ObjectID id; public float3 pos; public float dist; }
        static string ChestText(ChestMem c, float3 pos) => $"상자 ({c.tile.x},{c.tile.y})";
        internal static string ContentsWhen(ChestMem c) => "열어 봄";
        public static bool Offer(ChestMem c, ObjectID id, List<AICandidate> res, out bool noRoute) => TakeOrGo(new World(), new Entity(), c, id, 1, 1, new List<ChestView>(), float3.zero, "", "넣을 자리 없음", true, res, out noRoute);
    }
    // the main base's tiles, the share's take (0: all of it held by another member's plan), the host's open chest
    public static class AIBasePlanPlace { public static readonly HashSet<int2> Main = new HashSet<int2>(); public static bool InMain(int2 p) => Main.Contains(p); }
    public static class AIBaseTidyRun { public static HostUseSight Sight; public static HostUseSight HostUse() => Sight; }
    public static class AIChestWay
    {
        public static readonly HashSet<int2> NoWay = new HashSet<int2>();
        public static string LastWhy = "";
        public static ChestWay Of(int2 t) => NoWay.Contains(t) ? new ChestWay(true, 1000, true, 0, 0, "길 못 찾음") : default(ChestWay);
        // a take's plan that did not stand: the way not found (PlanNone) at the chest's cell
        public static void NotFound(int2 tile, int2? from, string why) { NoWay.Add(tile); LastWhy = why ?? ""; AIWayLayer.Memory.Rank[tile] = 2; }
    }
    public static partial class AIShare
    {
        public static readonly Dictionary<int2, int> Allowed = new Dictionary<int2, int>();   // a chest's take the share allows (absent: all)
        public static int ChestTakeAllowed(string item, int cx, int cy, int inChest, int want, out string why) { why = ""; return Allowed.TryGetValue(new int2(cx, cy), out int n) ? n : inChest; }
    }
    public static class AITunnel { internal sealed class MaterialPlans { } }
    public static class AIInventory
    {
        public static int2 Named; public static bool HasNamed;
        public static readonly HashSet<int2> InactiveTiles = new HashSet<int2>();
        internal static HashSet<int2> VisibleChestTiles(World w, Entity p) => new HashSet<int2>();
        internal static bool IsActiveTakeChest(World w, Entity p, AIBase.ChestMem m, HashSet<int2> visibleTiles = null, long nowUnix = 0) => m != null && !InactiveTiles.Contains(m.tile);
        internal static string GoalChestWhere(string mode, out int2 tile) { tile = Named; return HasNamed ? $"chest:{Named.x},{Named.y}" : null; }
        public static int Routes;   // how often a way was planned
        public static readonly HashSet<int2> RouteNone = new HashSet<int2>();
        internal static string ErrandRoute(World w, Entity p, AIBase.ChestMem m, out int steps) => ErrandRoute(w, p, m, out steps, out _);
        internal static string ErrandRoute(World w, Entity p, AIBase.ChestMem m, out int steps, out string noWayWhy, bool recordFound = true, AITunnel.MaterialPlans materialPlans = null)
        { Routes++; steps = RouteNone.Contains(m.tile) ? -1 : 5; noWayWhy = steps < 0 ? "길 없음" : ""; return noWayWhy; }
    }
    public static class AIWayLayer
    {
        public static class Memory
        {
            public static readonly Dictionary<int2, int> Rank = new Dictionary<int2, int>();
            public static readonly Dictionary<int2, List<WayFact>> Facts = new Dictionary<int2, List<WayFact>>();
            public static int ChestRank(int2 t) => Rank.TryGetValue(t, out int r) ? r : 0;
            public static List<WayFact> FactsFor(in WayPlace at) => Facts.TryGetValue(new int2(at.X, at.Y), out var l) ? new List<WayFact>(l) : new List<WayFact>();
            public static WayPlanSays PlanResult(int2 t, TunnelPlan p, string key, ref string why) => p == null ? WayPlanSays.None : WayPlanSays.Found;
            public static bool SkipPartialPlanNone(int2 t, TunnelPlan p) => false;
        }
    }
    // the take's way to a chest out of view (AIBase.TakeOrGo): its stands, the plan (null: none stands), the walk row
    public sealed class TunnelPlan { public List<int2> path = new List<int2> { default }, walls = new List<int2>(); public float EstimatedSeconds = 5f; public string BlockSummary() => ""; }
    public sealed class AIMemory { public sealed class Station { public ObjectID id; public int2 tile; } }
    public static class AICraft { public static List<int2> StandTilesFor(World w, Entity p, AIMemory.Station s) => new List<int2> { s.tile + new int2(1, 0) }; }
    public static class AIApproach
    {
        public static bool Stands = true;   // false: no plan stands
        public static string FailWhy = "벽으로 막힘";
        public static TunnelPlan FirstCached(World w, Entity p, IList<int2> stands, out int2 stand, out string why) { stand = stands[0]; why = Stands ? "" : FailWhy; return Stands ? new TunnelPlan() : null; }
        public static AICandidate WalkCandidate(int2 stand, string what, bool progress, WalkTargetKind walkTarget = WalkTargetKind.None) => new AICandidate { kind = "walk", key = $"dig:{stand.x},{stand.y}", tile = stand, targetLabel = what, walkTarget = walkTarget, progress = progress };
    }
    public sealed class AICandidate { public string kind = "", key = "", targetLabel = ""; public Entity entity; public int2 tile; public ObjectID itemId; public int itemCount; public WalkTargetKind walkTarget; public bool progress; }
    public static class AIPlayerSpikeMod { public static void Log(string s) { } }
    public static partial class TakeNoteCut
    {
        // The production formatter receives explicit observations. InventoryMenuTests covers eligibility.
        internal static ChestBlock Format(ChestBlocks facts)
            => CandidateChestBlock(new World(), new Entity(), facts);
        static AIGoal Goal => AIGoals.Goal;
        static string OthersWords(World server, Entity player, bool store, int2 skip, long nowUnix, string lead, string head) => "";
        // AIInventoryMenu.ScriptChestOrder for a take, nearest first: the chests not opened or seen holding the item (the brain's OrderedChests)
        static List<AIBase.ChestMem> OrderedChests(World server, Entity player, bool store)
        {
            var at = AIBody.At; var l = AIBase.Known.FindAll(m => store || m.openedUnix == 0 || m.items.TryGetValue(Goal.item, out int n) && n > 0);
            l.Sort((a, b) => math.distancesq(new float2(a.tile.x, a.tile.y), at.xz).CompareTo(math.distancesq(new float2(b.tile.x, b.tile.y), at.xz)));
            return l;
        }
        // the cut TakeOthersWords is private: the scene asks through this
        public static string Others(int2 skip, long nowUnix, string head) => TakeOthersWords(new World(), new Entity(), skip, nowUnix, head, Goal.item.ToString());
    }

    internal static class TakeSceneTests
    {
        static void C(bool ok, string what) => Program.Check(ok, what);
        static readonly long Now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        static AIBase.ChestMem Chest(int x, int y, ObjectID it = ObjectID.None, int n = 0, bool opened = true)
        {
            var m = new AIBase.ChestMem { tile = new int2(x, y), openedUnix = opened ? Now - 300 : 0 };
            if (it != ObjectID.None) m.items[it] = n;
            AIBase.Known.Add(m); return m;
        }
        static void Reset()
        {
            AIBase.Known.Clear(); AIChestWay.NoWay.Clear(); AIChestWay.LastWhy = ""; AIShare.Allowed.Clear(); AIBasePlanPlace.Main.Clear();
            AIInventory.HasNamed = false; AIInventory.InactiveTiles.Clear(); AIInventory.Routes = 0; AIInventory.RouteNone.Clear(); AIWayLayer.Memory.Rank.Clear(); AIWayLayer.Memory.Facts.Clear(); AIApproach.Stands = true; AIApproach.FailWhy = "벽으로 막힘"; AIBaseTidyRun.Sight = null;
            AIBody.At = new float3(0, 0, 0); AITestSwitches.ChestSortActive = true;
        }
        static string Note(params (int x, int y, int seen, int mine, ChestBlock reason)[] observations)
        {
            AIGoals.Goal = new AIGoal { item = ObjectID.Wood, count = 5 };
            var facts = new ChestBlocks();
            foreach (var f in observations)
                facts.Note(f.x, f.y, "Wood", f.seen, f.mine, Now - 300, false, f.reason);
            return TakeNoteCut.Format(facts).Words;
        }

        internal static void Run()
        {
            // TK1 the common case: seven opened chests, none holds Wood — what was seen and when is said (before: reach 7 > 0, no list)
            Reset();
            var empty = new ChestBlock(StepWhy.NotInChest, "꺼낼 품목 없음");
            var noWay = new ChestBlock(StepWhy.ChestNoWay, "길 없음", true);
            var observations = new (int, int, int, int, ChestBlock)[7];
            for (int i = 0; i < observations.Length; i++) observations[i] = (2 + i, -12, 0, 0, empty);
            string n1 = Note(observations);
            C(n1.Contains("확인한 재고 0개") && n1.Contains("(2,-12) Wood 0개") && n1.Contains("막힘 5분 전") && n1.Contains("외 3곳") && n1.Contains("꺼낼 품목 없음"),
                "TK1-1 a where-less take, opened chests with none of it: what was seen and when, the nearest first — " + n1);
            // the only chest holding Wood has no way (a record): never 'none seen' of it — the no-way chest is said apart (before: it was the seen list)
            Reset();
            string n2 = Note((4, 4, 4, 4, noWay));
            C(!n2.Contains("확인한 재고 0개") && n2.Contains("(4,4) Wood 4개") && n2.Contains("길 없음"), "TK1-2 the only chest holding it has no way: no 'none seen' line against the no-way tail — " + n2);
            // chests with a way and none of it beside a no-way chest holding it: the seen list is the ones with a way, said as such
            Reset();
            string n3 = Note((1, 1, 0, 0, empty), (9, 9, 0, 0, empty), (4, 4, 4, 4, noWay));
            C(n3.Contains("확인한 재고 4개") && n3.Contains("(1,1) Wood 0개") && n3.Contains("막힘 5분 전") && n3.Contains("(4,4) Wood 4개") && n3.Contains("길 없음"),
                "TK1-3 a no-way chest holding it (found now) beside chests with a way: the seen list is those with a way, the no-way chest apart — " + n3);
            Reset();
            var noRoom = new ChestBlock(StepWhy.BagNoRoom, "가방 자리 없음");
            string n4 = Note((3, 3, 2, 2, noRoom));
            C(n4.Contains("(3,3) Wood 2개") && n4.Contains("가방 자리 없음"), "TK1-4 shows stock and the reason it cannot be taken");
            Reset();
            AIInventory.HasNamed = true; AIInventory.Named = new int2(7, 7);
            var named = new ChestBlocks();
            named.Note(7, 7, "Wood", 3, 3, Now, true, noRoom);
            AIGoals.Goal = new AIGoal { where = "chest:7,7", item = ObjectID.Wood, count = 5 };
            var n5 = TakeNoteCut.Format(named);
            C(n5.Kind == StepWhy.BagNoRoom && n5.Words.Contains("지목한 상자 chest:7,7") && n5.Words.Contains("Wood 3개"),
                "TK1-5 identifies the named chest and its actual rejection");
            // default take blocked in active scope with far remembered chests holding the item -> nearest 4 hints with where guidance
            Reset();
            Chest(1, 1);
            for (int i = 0; i < 5; i++)
            {
                var fc = Chest(50 + i * 10, 0, ObjectID.Wood, 3 + i);
                AIInventory.InactiveTiles.Add(fc.tile);
            }
            string nFar = Note((1, 1, 0, 0, empty));
            C(nFar.Contains("기지·시야 내 상자 가운데 Wood 없음") && nFar.Contains("chest:50,0(3개, ") && nFar.Contains("chest:80,0(6개, ") && !nFar.Contains("chest:90,0") && nFar.Contains("외 1곳") && nFar.Contains("where:\"chest:x,y\""),
                "TK1-6 default take with inactive far remembered chests appends nearest 4 far hints: " + nFar);
            // active noWay chest holds Wood + inactive far chest holds Wood -> non-contradictory far hint
            Reset();
            Chest(4, 4, ObjectID.Wood, 4); AIChestWay.NoWay.Add(new int2(4, 4));
            var farNoWay = Chest(50, 0, ObjectID.Wood, 6); AIInventory.InactiveTiles.Add(farNoWay.tile);
            string nFarNoWay = Note((4, 4, 4, 4, noWay));
            C(!nFarNoWay.Contains("기지·시야 내 상자 가운데 Wood 없음") && nFarNoWay.Contains("지금 꺼낼 수 있는 기지·시야 내 상자 없음") && nFarNoWay.Contains("chest:50,0(6개, ") && nFarNoWay.Contains("(4,4) Wood 4개") && nFarNoWay.Contains("길 없음"),
                "TK1-7a active noWay chest + far chest uses non-contradictory far hint: " + nFarNoWay);
            // active held-by-others chest holds Wood + inactive far chest holds Wood -> non-contradictory far hint
            Reset();
            var activeHeld = Chest(3, 3, ObjectID.Wood, 4); AIShare.Allowed[activeHeld.tile] = 0;
            var farHeld = Chest(55, 0, ObjectID.Wood, 5); AIInventory.InactiveTiles.Add(farHeld.tile);
            string nFarHeld = Note((3, 3, 4, 0, new ChestBlock(StepWhy.ShareShort, "몫 부족")));
            C(!nFarHeld.Contains("기지·시야 내 상자 가운데 Wood 없음") && nFarHeld.Contains("지금 꺼낼 수 있는 기지·시야 내 상자 없음") && nFarHeld.Contains("chest:55,0(5개, "),
                "TK1-7b active held chest + far chest uses non-contradictory far hint: " + nFarHeld);

            // TK2 a stored chest item (WoodenChest) in the main base: chest A found with no way lately
            Reset();
            var a = Chest(5, 5, ObjectID.WoodenChest, 1); AIBasePlanPlace.Main.Add(a.tile); AIChestWay.NoWay.Add(a.tile);
            C(AIBase.KnownHolds(ObjectID.WoodenChest) && AIBase.Ok(a, ObjectID.WoodenChest),
                "TK2-1 the only stored chest has no way lately: taken from (not made), and its take line is offered (before: NoRoute left MayTake 0 — the chest was made)");
            var b = Chest(8, 8, ObjectID.WoodenChest, 1); AIBasePlanPlace.Main.Add(b.tile);
            C(AIBase.KnownHolds(ObjectID.WoodenChest) && AIBase.Ok(b, ObjectID.WoodenChest) && !AIBase.Ok(a, ObjectID.WoodenChest),
                "TK2-2 another stored chest with a way: that one first, the no-way chest not offered while it passes");
            AIBase.Known.Remove(b); AIShare.Allowed[a.tile] = 0;
            C(!AIBase.KnownHolds(ObjectID.WoodenChest) && !AIBase.Ok(a, ObjectID.WoodenChest), "TK2-3 the no-way chest's item all held by another's plan: neither taken nor offered (made as before)");
            AIShare.Allowed.Clear(); AIBaseTidyRun.Sight = new HostUseSight { ChestUi = true, ChestKnown = true, ChestX = 5, ChestY = 5 };
            C(!AIBase.KnownHolds(ObjectID.WoodenChest) && !AIBase.Ok(a, ObjectID.WoodenChest), "TK2-4 the no-way chest open on the host's screen: neither (made as before)");
            AIBaseTidyRun.Sight = null; AIBasePlanPlace.Main.Clear();
            C(!AIBase.KnownHolds(ObjectID.WoodenChest) && !AIBase.Ok(a, ObjectID.WoodenChest), "TK2-5 outside the main base: neither");
            // a chest found with no way that was tried: its take's plan did not stand (TakeOrGo writes the way not found) — left out of
            // both, so the chest is made; a walk there that failed again (the record's Count 2) the same; the record let go: as before
            Reset();
            var sx = Chest(5, 5, ObjectID.WoodenChest, 1); AIBasePlanPlace.Main.Add(sx.tile); AIChestWay.NoWay.Add(sx.tile); AIWayLayer.Memory.Rank[sx.tile] = 1;
            bool before = AIBase.KnownHolds(ObjectID.WoodenChest) && AIBase.Ok(sx, ObjectID.WoodenChest);
            AIApproach.Stands = false; var rows = new List<AICandidate>();
            bool offered = AIBase.Offer(sx, ObjectID.WoodenChest, rows, out bool noRoute);
            C(before && !offered && noRoute && rows.Count == 0 && !AIBase.KnownHolds(ObjectID.WoodenChest) && !AIBase.Ok(sx, ObjectID.WoodenChest),
                $"TK2-6 the only stored chest has no way and its take's plan does not stand: no row now, then neither taken nor offered — the chest is made (before the plan {before}, row {offered}, no route {noRoute})");
            Reset();
            var sy = Chest(5, 5, ObjectID.WoodenChest, 1); AIBasePlanPlace.Main.Add(sy.tile); AIChestWay.NoWay.Add(sy.tile); AIWayLayer.Memory.Rank[sy.tile] = 1;
            AIWayLayer.Memory.Facts[sy.tile] = new List<WayFact> { new WayFact { Reason = WayReason.Failed, Count = 1, Live = true } };
            bool once = AIBase.KnownHolds(ObjectID.WoodenChest) && AIBase.Ok(sy, ObjectID.WoodenChest);
            var rowsY = new List<AICandidate>(); bool walkRow = AIBase.Offer(sy, ObjectID.WoodenChest, rowsY, out _) && rowsY.Count == 1 && rowsY[0].key.StartsWith("dig:", StringComparison.Ordinal);
            AIWayLayer.Memory.Facts[sy.tile][0] = new WayFact { Reason = WayReason.Failed, Count = 2, Live = true };
            bool twice = !AIBase.KnownHolds(ObjectID.WoodenChest) && !AIBase.Ok(sy, ObjectID.WoodenChest);
            AIWayLayer.Memory.Facts[sy.tile][0] = new WayFact { Reason = WayReason.Failed, Count = 2, Live = false }; AIChestWay.NoWay.Remove(sy.tile); AIWayLayer.Memory.Rank.Clear();
            bool letGo = AIBase.KnownHolds(ObjectID.WoodenChest) && AIBase.Ok(sy, ObjectID.WoodenChest);
            C(once && walkRow && twice && letGo, $"TK2-7 a walk failure once: still taken from (a walk row to it); failed again (Count 2): neither — the chest is made; the record let go: taken again ({once} {walkRow} {twice} {letGo})");
            // a tried chest beside an untried no-way chest: the other one is offered, the tried one not
            Reset();
            var t1 = Chest(5, 5, ObjectID.WoodenChest, 1); var t2 = Chest(9, 9, ObjectID.WoodenChest, 1);
            foreach (var c in new[] { t1, t2 }) { AIBasePlanPlace.Main.Add(c.tile); AIChestWay.NoWay.Add(c.tile); AIWayLayer.Memory.Rank[c.tile] = 1; }
            AIWayLayer.Memory.Rank[t1.tile] = 2;
            C(AIBase.KnownHolds(ObjectID.WoodenChest) && !AIBase.Ok(t1, ObjectID.WoodenChest) && AIBase.Ok(t2, ObjectID.WoodenChest), "TK2-8 one no-way chest tried, another not: the other is taken from, the tried one left out");
            // the record StoredTried reads, on the real failure memory: a chest walk failure (Count 1) is 'no way'; failed again while it holds,
            // the same record with Count 2; let go after its seconds
            {
                var me = new GatherWayTests.Here(); me.M.B = (0, 0); var m = new AIWayMemory();
                m.NoteTakeWalk(me, 8, 8, "상자로 가지 못함", WayNotes.ActOther); me.M.T = 10f; m.NoteTakeWalk(me, 8, 8, "상자로 가지 못함", WayNotes.ActOther);
                var f = m.FactsFor(WayPlace.Tile(8, 8), me);
                bool two = m.ChestWayAt(me, 8, 8).NoWay && f.Count == 1 && f[0].Live && f[0].Reason == WayReason.Failed && f[0].Count == 2;
                me.M.T = 100f; bool gone = !m.ChestWayAt(me, 8, 8).NoWay && !m.FactsFor(WayPlace.Tile(8, 8), me).Exists(x => x.Live);
                C(two && gone, $"TK2-9 the failure memory: a chest's walk failure again while it holds is one record, Count 2 ({two}); let go after its seconds ({gone})");
            }
            // FirstCached returning null with the search-cap reason still counts as noRoute in TakeOrGo so the route budget is spent.
            {
                Reset();
                const string CappedWhy = "이번 검색 예산 안에 열린 길을 찾지 못함(탐색 상한, 길 없음은 미확정)";
                var cappedChest = Chest(6, 6, ObjectID.WoodenChest, 1); AIBasePlanPlace.Main.Add(cappedChest.tile);
                AIApproach.Stands = false;
                AIApproach.FailWhy = CappedWhy;
                try
                {
                    var rowsCap = new List<AICandidate>();
                    bool offeredCap = AIBase.Offer(cappedChest, ObjectID.WoodenChest, rowsCap, out bool noRouteCap);
                    C(!offeredCap && noRouteCap && rowsCap.Count == 0 && AIChestWay.NoWay.Contains(cappedChest.tile) && AIChestWay.LastWhy == CappedWhy,
                        $"TK2-10 FirstCached null with CappedWhy spends route budget in TakeOrGo (offered {offeredCap}, noRoute {noRouteCap}, why {AIChestWay.LastWhy})");
                }
                finally
                {
                    Reset();
                }
            }

            // TK3 the deposit's order (PickByWay with an order list): the pick's own chests in its order, no way planned
            Reset();
            var near = Chest(1, 0); var full = Chest(2, 0); full.free = 0; var far = Chest(9, 0); var outside = Chest(0, 1);
            var mem = new Dictionary<ShareChestSpot, AIBase.ChestMem>(); var spots = new List<ShareChestSpot>();
            foreach (var m in new[] { near, full, far, outside })
            {
                var s = new ShareChestSpot { Key = $"chest:{m.tile.x},{m.tile.y}", X = m.tile.x, Y = m.tile.y, Known = true, Route = true, Opened = true, Free = m.free, Slots = m.slots };
                spots.Add(s); mem[s] = m;
            }
            Func<List<ShareChestSpot>, ShareChestSpot> pick = l => AIShareClaims.DepositChest(l, (x, y) => y == 0, 0f, 0f);
            AIWayLayer.Memory.Rank[near.tile] = 1;   // a walk failed at the near one lately: after the others
            var order = new List<ShareChestSpot>();
            var got = AIShare.PickByWay(new World(), new Entity(), spots, mem, pick, order);
            C(got == null && AIInventory.Routes == 0 && order.ConvertAll(s => s.Key).TrueForAll(k => k == "chest:9,0" || k == "chest:1,0") && order.Count == 2 && order[0].Key == "chest:9,0",
                "TK3-1 the order: the base chests with room in the pick's order (failure memory first: (9,0) then (1,0)), never the full (2,0) nor the outside (0,1), no way planned — " + string.Join(" ", order.ConvertAll(s => s.Key)));
            foreach (var s in spots) s.Route = true;
            AIInventory.RouteNone.Add(far.tile);
            var got2 = AIShare.PickByWay(new World(), new Entity(), spots, mem, pick);
            C(got2 != null && got2.Key == "chest:1,0" && AIInventory.Routes == 2, "TK3-2 the pick as before: (9,0) has no way, (1,0) is picked — " + (got2?.Key ?? "null"));

            TriedTakeOthers();
        }

        // TK4 a take's errand failed once at the chest it named (2,-12): the chests a take naming no chest would pick are the ones seen holding
        // the item (AIInventoryMenu.ScriptChestErrand: Remembered > 0) — an opened chest without it is none of them; the chests no one read
        // inside are said apart, three of them and the rest counted (AIStockScope.UnseenShown), with what naming one does (a named take goes
        // there and opens it, the way known); chests outside the base stay in (the take's scope is every known chest)
        static void TriedTakeOthers()
        {
            Reset(); AIGoals.Goal = new AIGoal { item = ObjectID.Wood, count = 5 };
            Chest(2, -12); Chest(42, 2, ObjectID.CopperBar, 4); Chest(-4, 44, opened: false); Chest(77, -79, opened: false); Chest(-108, 68, opened: false);
            string none = TakeNoteCut.Others(new int2(2, -12), Now, "where 없이 시키면 고를 상자");
            C(none == ". where 없이 시키면 고를 상자 없음(Wood이(가) 있다고 본 다른 상자 없음). 안을 모르는 상자 3개((-4,44) · (77,-79) · (-108,68)) — " + AIStockWords.UnknownChestsHow,
                "TK4-1 the named take tried: no chest seen holding it — 'none to pick', the unknown chests apart (not as chests it would pick): " + none);
            Chest(8, -4, ObjectID.Wood, 3); Chest(300, 300, ObjectID.Wood, 1);
            string some = TakeNoteCut.Others(new int2(2, -12), Now, "아직 안 가 본 상자");
            C(some.StartsWith(". 아직 안 가 본 상자: (8,-4)(Wood 3 있다고 봄, 막힘 5분 전 봄) · (300,300)(Wood 1 있다고 봄, 막힘 5분 전 봄). 안을 모르는 상자 3개(", StringComparison.Ordinal) && !some.Contains("(42,2)") && !some.Contains("(2,-12)"),
                "TK4-2 chests seen holding it (one far outside the base too) under the head, the opened chest without it and the tried one left out, the unknown ones apart: " + some);
            for (int i = 0; i < 6; i++) Chest(-20 - i, 0, opened: false);
            string many = TakeNoteCut.Others(new int2(2, -12), Now, "아직 안 가 본 상자");
            C(many.Contains("안을 모르는 상자 9개((-20,0) · (-21,0) · (-22,0) 외 6개) — " + AIStockWords.UnknownChestsHow) && !many.Contains("(-108,68)"), "TK4-3 at most three unknown chests said, the rest counted: " + many);
            // a take naming a chest no one read inside walks there and opens it (the errand's count: the goal's rest); naming none never does
            C(AIBaseStockTake.UnseenNamedTakeCount(true, false, 5, 0) == 5 && AIBaseStockTake.UnseenNamedTakeCount(true, false, 0, 0) == 1 && AIBaseStockTake.UnseenNamedTakeCount(false, false, 5, 0) < 0
                  && AIBaseStockTake.UnseenNamedTakeCount(true, true, 5, 0) < 0,
                "TK4-4 unconfirmed named chest opens on take; confirmed or unnamed does not");
            string cs = global::NoProgressTests.Src("AIBrain.CraftScript.cs"), menu = global::NoProgressTests.Src("AIInventoryMenu.cs");
            C(cs.Contains("TakeOthersWords(server, player, t, nowUnix, \"where 없이 시키면 고를 상자\", item)") && cs.Contains("TakeOthersWords(server, player, t, nowUnix, \"아직 안 가 본 상자\", item)")
                  && cs.Contains("string farHint = BuildFarTakeHint(server, player, Goal.item, AIBase.ErrandFailKind != ErrandFailKind.MissingItem);")
                  && menu.Contains("bool unopened = memory.openedUnix == 0 && AIInventory.MenuVisibleChest(world, player, memory) == Entity.Null;") && menu.Contains("int unseen = seen <= 0 ? AIBaseStockTake.UnseenNamedTakeCount(allowUnopened, confirmed, want, moved) : -1;"),
                "TK4-5 wiring: tried take words preserve BuildFarTakeHint on ErrandFailed and keep unopened/named rules");
            // named take recommending "where 없이 시키면 고를 상자" filters out inactive far outside chests
            Reset(); AIGoals.Goal = new AIGoal { item = ObjectID.Wood, count = 5, where = "chest:2,-12" };
            Chest(2, -12);
            Chest(8, -4, ObjectID.Wood, 3);
            var inactiveOther = Chest(300, 300, ObjectID.Wood, 9);
            AIInventory.InactiveTiles.Add(inactiveOther.tile);
            string activeOnly = TakeNoteCut.Others(new int2(2, -12), Now, "where 없이 시키면 고를 상자");
            C(activeOnly.Contains("(8,-4)(Wood 3 있다고 봄") && !activeOnly.Contains("(300,300)"),
                "TK4-6 named take recommendation excludes inactive far outside chest: " + activeOnly);
        }
    }
}
