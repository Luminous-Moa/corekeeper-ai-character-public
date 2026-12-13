using System;
using System.Collections.Generic;
using PugTilemap;
using Unity.Entities;
using Unity.Mathematics;

public static partial class AITunnel
{
    internal sealed class MaterialPlans : IDisposable
    {
        private PlanBatch batch;
        internal bool Closed { get; private set; }

        private void DropBatch() { batch?.Release(); batch = null; }
        public void Dispose() { Closed = true; DropBatch(); }

        internal PlanJob Run(World server, Entity player, int2 target)
        {
            if (Closed) throw new ObjectDisposedException(nameof(MaterialPlans));
            PlanBatch capture = null;
            PlanJob job = null;
            try
            {
                capture = new PlanBatch(server, player, null, checkMovement: true, pooled: true);
                while (!capture.StepCapture(4096)) { }
                bool reuse = batch != null;
                if (!(batch ?? capture).TryBeginMaterial(capture, target, out job))
                {
                    DropBatch();
                    job = new PlanJob(capture, target, -1, false, validateOnCompletion: true, useShared: false);
                    job.RunUntilDone();
                    return job;
                }
                if (!reuse) { batch = capture; capture = null; }

                int red = LastToolShortRed;
                var block = LastBlockKind;
                bool unseen = LastUnseenBlocked;
                job.RunUntilDone();
                if (!job.Changed) return job;
                if (!reuse) { DropBatch(); return job; }

                Dispose();
                LastToolShortRed = red;
                LastBlockKind = block;
                LastUnseenBlocked = unseen;
                job = BeginPlan(server, player, target);
                job.RunUntilDone();
                return job;
            }
            catch
            {
                job?.Abandon();
                Dispose();
                throw;
            }
            finally { capture?.Release(); }
        }
    }

    // Main-thread only. Lazy facts span an observation interval, without an atomic world/epoch guarantee.
    // The owner withholds every batch result until the unique read set validates without Changed.
    public sealed class PlanBatch
    {
        internal readonly World server;
        internal readonly Entity player;
        private readonly float3? capturedPos;
        private readonly bool checkMovement;
        private AITileReader tr;
        private int capturePhase, pendingJobs, searchPhase;
        private bool validationStarted;
        private readonly Dictionary<int, SharedTrees> sharedTrees = new Dictionary<int, SharedTrees>();
        public bool SearchesReady => searchPhase == 2;
        public int SearchCount { get; private set; }
        public long ExpandedTotal { get; private set; }
        public int CapturedTileCount => tileFacts?.Count ?? capturedAtRelease;
        internal bool edgeActive;
        private int edgeVer;
        private bool usesEdgePolicy;
        internal int Damage, MiningEffect;
        internal string DamageNote;
        internal int BreakDamage; internal string BreakNote = "";   // 검수 작은 것 7: natural objects are broken with the attack weapon
        internal int RootDamage; internal string RootNote = "";     // 가방상자 실기결함 1: a big root is cut with a mining tool (no beam weapon)
        private HashSet<int2> objBlocked;
        private Dictionary<int2, AIObjects.Breakable> breakables;   // 2026-11-08 (AIPathBreak): natural objects the route may break
        private readonly Dictionary<int, (bool ok, int hp, int red, ObjectID obj)> wallInfo = new Dictionary<int, (bool, int, int, ObjectID)>();
        private readonly Dictionary<int, (bool ok, int hp, int red, ObjectID obj)> rootInfo = new Dictionary<int, (bool, int, int, ObjectID)>();
        private readonly Dictionary<ObjectID, string> risks = new Dictionary<ObjectID, string>();
        internal struct TileFact : IEquatable<TileFact>
        {
            public bool Known, Seen, Wall, Walkable, WalkDoor, Blocked, DoorThere, WallOk;
            public byte Mapped;   // 실기 D4: AITravel.MapState of an out-of-view tile, read once (MapUnknown when in view)
            public int Tileset, Hp, Red, Cost;
            public ObjectID Object;
            public string Risk;
            // 2026-11-08 (AIPathBreak): a natural obstacle the route may break (a big root tile, a root / destructible object)
            public PathBreak Break; public int BreakIndex, BreakVersion, BreakSpan;
            // crossfill X2 (3-1, S9): the kind of a water / pit / lava tile (read only with fill caps; None otherwise) — in Equals, so the
            // validation sees a tile filled since (it reads walkable then)
            public FillKind Fill;
            public bool WaterOverGround;   // crossfill2 C3: water over ground (with fill caps) — blocked, said in the reason
            public bool StaleBlocked;   // crossfill2 C5 · 검수 I3: out of view, last seen blocked, its layers walkable now (with fill caps) — shut, noted (TUNNEL-STALE)
            // mapwhy (설계 4-1): such a tile's remembered reason (AIMapWhy, read only with FillCaps.StaleWhy: 0 otherwise) and whether it opened at StaleCost
            public byte StaleWhy; public bool StaleOpen;
            public bool Solid => Wall || Break != PathBreak.None;
            public bool Equals(TileFact other) => Break == other.Break && BreakIndex == other.BreakIndex && BreakVersion == other.BreakVersion && BreakSpan == other.BreakSpan && Fill == other.Fill && WaterOverGround == other.WaterOverGround && StaleBlocked == other.StaleBlocked && StaleWhy == other.StaleWhy && StaleOpen == other.StaleOpen &&
                Known == other.Known && Seen == other.Seen && Wall == other.Wall && Mapped == other.Mapped &&
                Walkable == other.Walkable && WalkDoor == other.WalkDoor && Blocked == other.Blocked &&
                DoorThere == other.DoorThere && WallOk == other.WallOk && Tileset == other.Tileset &&
                Hp == other.Hp && Red == other.Red && Cost == other.Cost &&
                Object == other.Object && Risk == other.Risk;
        }
        // alloc1 A1: the tile tables of a pooled batch come from TileScratch and go back at Release (cleared, capacity kept).
        // Read by key only (tileFacts, edgeFacts) or in insertion order from an empty list (readTiles): the same as new ones.
        private Dictionary<int2, TileFact> tileFacts;
        private List<int2> readTiles;
        private Dictionary<int2, bool> edgeFacts;
        private TileScratch scratch;
        private int capturedAtRelease;
        public bool Released { get; private set; }
        internal sealed class TileScratch
        {
            internal readonly Dictionary<int2, TileFact> Facts = new Dictionary<int2, TileFact>();
            internal readonly List<int2> Read = new List<int2>();
            internal readonly Dictionary<int2, bool> Edge = new Dictionary<int2, bool>();
            internal readonly Dictionary<int2, int> Costs = new Dictionary<int2, int>();   // A7: the first shared trees' cost table
            internal bool CostsTaken;
            /// <summary>At most this many idle tables (4 members' live preparations); one grown past KeepMaxTiles is dropped.</summary>
            internal const int PoolMax = 4, KeepMaxTiles = 1 << 16;
            static readonly Stack<TileScratch> _pool = new Stack<TileScratch>();
            internal static int Pooled => _pool.Count;
            internal static long Taken, Reused;   // diagnostics (tests)
            internal static TileScratch Take() { Taken++; if (_pool.Count > 0) { Reused++; return _pool.Pop(); } return new TileScratch(); }
            internal static void Give(TileScratch s)
            {
                int n = s.Read.Count;
                s.Facts.Clear(); s.Read.Clear(); s.Edge.Clear(); s.Costs.Clear(); s.CostsTaken = false;
                if (n > KeepMaxTiles || _pool.Count >= PoolMax || _pool.Contains(s)) return;
                _pool.Push(s);
            }
            internal static void ClearPool() => _pool.Clear();
        }
        /// <summary>alloc1 A1·A2: the owner (the preparation) is done with this batch: its tile tables and its merged expansions'
        /// parts go back to their pools. Once; nothing of the batch may be read after it (its tables are gone: a read throws).
        /// The counts the PREP line reads (CapturedTileCount, MergeSummary) stay.</summary>
        public void Release()
        {
            if (Released) return;
            Released = true;
            foreach (var g in mergeGroups.Values) g.Release();
            foreach (var t in sharedTrees.Values) t.Release();
            if (scratch == null) return;
            capturedAtRelease = tileFacts.Count;
            var s = scratch; scratch = null;
            tileFacts = null; readTiles = null; edgeFacts = null;
            TileScratch.Give(s);
        }
        private int validationPhase, validationIndex;
        public bool Ready { get; private set; }
        public float3 Position { get; private set; }
        public int2 Start { get; private set; }
        public bool Changed { get; private set; }
        public string Reason { get; private set; } = "";
        public bool ValidationCompleted { get; private set; }
        public int LastStepWork { get; private set; }

        // 모드성능 S4 (설계 2-A, AIWindowLeg): every search of this batch (the shared trees, the merged expansions, the single searches)
        // stays in the window Start ± WindowRadius, so the tiles it reads (and validates) are at most (2R+1)². A far target gets a
        // first leg (TunnelPlan.partial). WindowOff: TEST ONLY (Tools/merge-search-tests sets it by reflection), the old unbounded searches, read when a
        // batch is made. FarPlans / WindowCuts: this batch's first legs / inside targets cut by the window (PREP far=).
        public static bool WindowOff;
        public int WindowRadius { get; }
        internal (int x, int y) WinLo = (int.MinValue, int.MinValue), WinHi = (int.MaxValue, int.MaxValue);
        public int FarPlans { get; internal set; }
        public int WindowCuts { get; internal set; }
        // crossfill X2 (2026-11-24 물건너기 설계 3-1, M9): what this batch may fill — the bag's fill items and the bases' range, read once
        // when the batch is captured (FillCapsFor: the game's AIFillCrossGame.Capture, set by AIDecisions with the switch; null: none, every
        // tile as before). The tiles' kinds and the base test are asked of this value only (no read per tile).
        public static Func<World, Entity, float3, FillCaps> FillCapsFor;
        private Func<World, Entity, float3, FillCaps> capturedCapsFor;
        public FillCaps FillCaps { get; private set; }
        private readonly bool _blockWaterOverGround;

        internal PlanBatch(World server, Entity player, float3? capturedPos, bool checkMovement, bool pooled = false, bool blockWaterOverGround = false)
        {
            this.server = server; this.player = player; this.capturedPos = capturedPos; this.checkMovement = checkMovement;
            _blockWaterOverGround = blockWaterOverGround;
            WindowRadius = WindowOff ? 0 : AIWindowLeg.Radius;
            Pooled = pooled;
            var s = pooled ? TileScratch.Take() : new TileScratch();
            if (pooled) scratch = s;
            tileFacts = s.Facts; readTiles = s.Read; edgeFacts = s.Edge;
        }

        // Captures a single-step pooled snapshot for frontier search sharing ReadFact and CostOf, optionally reusing or capturing FillCaps.
        internal static PlanBatch ForFrontier(World server, Entity player, bool allowEdge, bool useFillCaps = true, FillCaps existingFillCaps = null)
        {
            var b = new PlanBatch(server, player, null, false, pooled: true, blockWaterOverGround: true);
            try
            {
                b.Position = AIBody.Pos(server, player);
                b.Start = AIEdge.StandTile(server, b.Position);
                b.edgeActive = !allowEdge && AIEdge.AnyPlanActive;
                b.edgeVer = AIEdge.PlanMutationVer;
                b.Damage = PlannedDamage(server, player, out b.MiningEffect, out b.DamageNote);
                bool canRoot = AIBody.CanHold(server, player, true, out _, out _, wall: false);
                b.RootDamage = canRoot ? PlannedDamage(server, player, out _, out b.RootNote, wall: false) : 0;
                bool canBreak = AIBody.CanHitObject(server, player, out _, out _);
                b.BreakDamage = canBreak ? PlannedBreakDamage(server, player, b.RootDamage, out b.BreakNote) : 0;
                try { b.objBlocked = AIObjects.BlockedInView(server, player, out _); b.breakables = AIObjects.BreakableInView(server, player); }
                catch { b.objBlocked = new HashSet<int2>(); b.breakables = null; }
                if (useFillCaps)
                {
                    if (existingFillCaps != null) b.FillCaps = existingFillCaps.WithoutStaleWhy();
                    else if (FillCapsFor != null)
                    {
                        try { b.FillCaps = FillCapsFor(server, player, b.Position); if (b.FillCaps != null) b.FillCaps.StaleWhy = false; }
                        catch { b.FillCaps = null; }
                    }
                    else b.FillCaps = null;
                }
                else b.FillCaps = null;
                b.Ready = true;
                return b;
            }
            catch
            {
                b.Release();
                throw;
            }
        }
        internal bool Pooled { get; }
        // alloc1 A7: the shared trees' cost table — the pooled one for the first damage of a pooled batch, else a new one
        internal Dictionary<int2, int> TakeCosts()
        {
            if (scratch == null || scratch.CostsTaken) return new Dictionary<int2, int>();
            scratch.CostsTaken = true; return scratch.Costs;
        }

        public bool StepCapture(int workBudget)
        {
            LastStepWork = 0;
            while (!Ready && LastStepWork < workBudget)
            {
                LastStepWork++;
                switch (capturePhase++)
                {
                    case 0:
                        Position = capturedPos ?? AIBody.Pos(server, player);
                        Start = AIEdge.StandTile(server, Position);
                        edgeActive = AIEdge.AnyPlanActive;
                        edgeVer = AIEdge.PlanMutationVer;
                        if (WindowRadius > 0) { WinLo = AIWindowLeg.Lo((Start.x, Start.y), WindowRadius); WinHi = AIWindowLeg.Hi((Start.x, Start.y), WindowRadius); }
                        break;
                    case 1:
                        Damage = PlannedDamage(server, player, out MiningEffect, out DamageNote);
                        RootDamage = PlannedDamage(server, player, out _, out RootNote, wall: false);
                        BreakDamage = PlannedBreakDamage(server, player, RootDamage, out BreakNote);
                        break;
                    case 2:
                        try
                        {
                            if (checkMovement) { objBlocked = AIObjects.BlockedInView(server, player, out _); breakables = AIObjects.BreakableInView(server, player); }
                            else { breakables = new Dictionary<int2, AIObjects.Breakable>(); objBlocked = AIObjects.BlockedInViewAt(server, player, Position, breakables); }
                        }
                        catch { objBlocked = new HashSet<int2>(); breakables = null; MarkChanged("장애물 관측 실패"); }
                        // crossfill X2: the fill caps once (null with no hook: the test tools)
                        capturedCapsFor = FillCapsFor;
                        if (capturedCapsFor != null) { try { FillCaps = capturedCapsFor(server, player, Position); } catch { FillCaps = null; } }
                        Ready = true;
                        break;
                }
            }
            return Ready;
        }

        // Prewarm both production-cost graphs before synchronous candidate consumers enter. Later queries
        // only reconstruct paths. TEST ONLY damage overrides own separately budgeted graph pairs.
        public bool StepSearches(int workBudget)
        {
            LastStepWork = 0;
            if (searchPhase == 2 || workBudget <= 0) return searchPhase == 2;
            if (!Ready) return false;
            if (validationStarted) throw new InvalidOperationException("Batch validation has already started.");
            BeginReadStep();
            var trees = Trees(Damage);
            while (searchPhase < 2 && LastStepWork < workBudget)
            {
                var tree = trees.Tree(searchPhase == 1);
                bool done = trees.Step(tree, workBudget - LastStepWork);
                LastStepWork += tree.LastStepWork;
                if (!done) return false;
                searchPhase++;
            }
            return searchPhase == 2;
        }

        public PlanJob BeginPlan(int2 target, int damageOverride = -1, bool allowEdge = false)
        {
            if (validationStarted) throw new InvalidOperationException("Batch validation has already started.");
            return new PlanJob(this, target, damageOverride, allowEdge, false, true);
        }

        // Small synchronous consumers can use the captured batch facts without warming the whole map.
        // The batch still owns final validation, just as it does for shared-tree plans.
        public PlanJob BeginSinglePlan(int2 target, int damageOverride = -1, bool allowEdge = false, bool walkOnly = false, bool noExplosive = false, Func<int2, ObjectID, bool> closeWall = null, Func<int2, bool> banFill = null, bool strictEdge = false, int maxFills = -1)
        {
            if (validationStarted) throw new InvalidOperationException("Batch validation has already started.");
            return new PlanJob(this, target, damageOverride, allowEdge, false, false, walkOnly, noExplosive, closeWall, null, false, banFill, strictEdge, maxFills);
        }

        internal bool TryBeginMaterial(PlanBatch capture, int2 target, out PlanJob job)
        {
            job = null;
            if (!Ready || Released || pendingJobs != 0 || Changed || capture.Changed ||
                (capture.capturedCapsFor != null && capture.FillCaps == null)) return false;
            if (!ReferenceEquals(this, capture) && (!ValidationCompleted || !SameMaterialInputs(capture))) return false;
            ValidationCompleted = false;
            job = new PlanJob(this, target, -1, false, validateOnCompletion: true, useShared: false, material: true);
            return true;
        }

        private bool SameMaterialInputs(PlanBatch other) =>
            ReferenceEquals(server, other.server) && player == other.player &&
            math.all(Position == other.Position) && math.all(Start == other.Start) &&
            WindowRadius == other.WindowRadius && WinLo == other.WinLo && WinHi == other.WinHi &&
            edgeActive == other.edgeActive && edgeVer == other.edgeVer &&
            Damage == other.Damage && MiningEffect == other.MiningEffect && DamageNote == other.DamageNote &&
            RootDamage == other.RootDamage && RootNote == other.RootNote &&
            BreakDamage == other.BreakDamage && BreakNote == other.BreakNote &&
            ReferenceEquals(objBlocked, other.objBlocked) && ReferenceEquals(breakables, other.breakables) &&
            ReferenceEquals(capturedCapsFor, other.capturedCapsFor) && SameFillCaps(FillCaps, other.FillCaps);

        private static bool SameFillCaps(FillCaps a, FillCaps b)
        {
            if (a == null || b == null) return a == b;
            if (a.StaleWhy != b.StaleWhy || a.BanHash != b.BanHash || a.Items.Count != b.Items.Count) return false;
            for (int i = 0; i < a.Items.Count; i++)
            {
                var x = a.Items[i]; var y = b.Items[i];
                if (x.Id != y.Id || x.N != y.N || x.Bridge != y.Bridge ||
                    x.OnWater != y.OnWater || x.OnPit != y.OnPit || x.OnLava != y.OnLava) return false;
            }
            return a.Can(FillKind.Water) == b.Can(FillKind.Water) && a.Can(FillKind.Pit) == b.Can(FillKind.Pit) &&
                a.Can(FillKind.Lava) == b.Can(FillKind.Lava);
        }

        internal SharedTrees Trees(int damage)
        {
            if (!sharedTrees.TryGetValue(damage, out var trees))
            {
                trees = new SharedTrees(this, damage);
                sharedTrees.Add(damage, trees);
            }
            return trees;
        }
        internal void CountSearch() { SearchCount++; }

        // mergesearch (stall-share.md (e′)): the batch's single searches with the same inputs (planned damage, walk-only,
        // explosive walls closed) continue one expansion per graph (AITunnelMerge) instead of each searching from the
        // start again. Same results as the separate searches (Tools/merge-search-tests). MergeOff: TEST ONLY, the old way.
        public static bool MergeOff;
        private readonly Dictionary<(int damage, bool walkOnly, bool noExplosive, bool noFill), MergeGroup> mergeGroups = new Dictionary<(int, bool, bool, bool), MergeGroup>();   // crossfill X2 (M3): noFill its own group
        internal int MergeRequests, MergeExpansions, MergeFromExisting, MergeFallbacks;
        internal long MergeSingleExpanded;
        internal MergeGroup MergeGroupFor(int damage, bool walkOnly, bool noExplosive, bool noFill = false)
        {
            var key = (damage, walkOnly, noExplosive, noFill);
            if (!mergeGroups.TryGetValue(key, out var g)) mergeGroups.Add(key, g = new MergeGroup(this, damage, walkOnly, noExplosive) { noFill = noFill });
            return g;
        }
        // PREP: merge=requests/expansions/answered from an existing expansion/tiles expanded saved (the separate searches'
        // expansions minus the ones made)/cells the live expansions hold, ~MB (about 132 B a cell: mergesearch-review.md
        // measured 15.9 MB for one capped expansion); fallbacks (an edge-wall target, searched alone) only when any
        public const int MergeBytesPerCell = 132;
        public string MergeSummary()
        {
            long made = 0, cells = 0;
            foreach (var g in mergeGroups.Values) { made += g.Expanded; cells += g.AskedCells; }
            long mb = (cells * MergeBytesPerCell + (1 << 19)) >> 20;
            string s = $"{MergeRequests}/{MergeExpansions}/{MergeFromExisting}/{MergeSingleExpanded - made}/{cells}c~{mb}MB";
            return MergeFallbacks > 0 ? s + $" fb{MergeFallbacks}" : s;
        }
        internal bool StepTree(AITunnelSearch.SharedSearchJob tree, int workBudget)
        {
            int before = tree.ExpandedTiles;
            bool done = tree.Step(workBudget);
            ExpandedTotal += tree.ExpandedTiles - before;
            return done;
        }

        internal void RegisterJob(bool allowEdge) { pendingJobs++; usesEdgePolicy |= !allowEdge; }
        internal void FinishJob() { pendingJobs--; }
        internal void BeginReadStep() { tr = null; }
        // 검수 작은 것 6·7: a tile's hits and route cost. A natural object is broken with the attack weapon (BreakDamage)
        // and its break is shared by the tiles a way crosses (AIPathBreak.ObjectTileCost); walls and big roots use the
        // mining damage. One rule for the shared trees and the single plans.
        internal int HitsOf(TileFact f, int damage)
        {
            int d = AIPathBreak.TileDamage(f.Break, damage, Damage, RootDamage, BreakDamage);
            return f.WallOk && d > f.Red ? (int)math.ceil(f.Hp / (float)(d - f.Red)) : 0;
        }
        internal int CostOf(TileFact f, int damage)
        {
            if (!f.Solid) return f.Cost;
            if (f.Break == PathBreak.Fill) return f.Cost;
            return AIWayRules.BreakCost(f.Break, f.WallOk, f.Hp, f.Red, f.BreakSpan, damage, Damage, RootDamage, BreakDamage);
        }
        internal TileFact Fact(int2 t)
        {
            if (tileFacts.TryGetValue(t, out var f)) return f;
            if (tr == null) tr = new AITileReader(server);
            f = ReadFact(t, objBlocked, true);
            tileFacts.Add(t, f); readTiles.Add(t);
            return f;
        }
        internal bool TryFact(int2 t, out TileFact f) => tileFacts.TryGetValue(t, out f);
        internal bool OpensEdge(int2 t)
        {
            if (edgeFacts.TryGetValue(t, out bool opens)) return opens;
            opens = edgeActive && tileFacts.TryGetValue(t, out var f) && f.Wall && AIEdge.OpensEdge(t);
            edgeFacts.Add(t, opens);
            return opens;
        }

        // This record is immutable after its first cost read. Later path/hit/risk consumers never mix it with
        // another frame's wall layers or prefab data. Validation uses fresh records without updating the snapshot.
        // mapped (validation): the original record's map value — the observed map grows while the AI walks; that is new
        // knowledge for the next plan, not a terrain change of this one (terrain is still compared from the tile itself).
        // mappedWhy (validation, mapwhy): the original record's remembered reason, by the same rule
        private TileFact ReadFact(int2 t, HashSet<int2> blocked, bool cached, byte? mapped = null, byte? mappedWhy = null)
        {
            var f = new TileFact { Cost = -1, Risk = "" };
            f.Seen = AIVision.CanSee(Position, t);
            f.Mapped = f.Seen ? AITravel.MapUnknown : mapped ?? AITravel.MapState(t);
            f.Known = AIWayRules.IsCellKnown(f.Seen, f.Mapped);
            if (!f.Known) return f;
            // 칸 읽기 빠른 길 (tileread-impl-1.md): one pass over the layers gives the wall, the walkable top and the first big
            // root (was HasWall, Walkable and a Layers list: up to three sub map lookups and two lists per cell)
            tr.Read(t, out var cell);
            f.Wall = cell.HasWall;
            if (f.Wall)
            {
                var w = cell.Wall;
                f.Tileset = w.tileset;
                if (!cached || !wallInfo.TryGetValue(w.tileset, out var wi))
                {
                    bool ok = AIWallData.TryGet(server, w.tileset, out int hp, out int red, out ObjectID obj);
                    wi = (ok, hp, red, obj);
                    if (cached) wallInfo[w.tileset] = wi;
                }
                f.WallOk = wi.ok; f.Hp = wi.hp; f.Red = wi.red; f.Object = wi.obj;
                if (wi.ok)
                {
                    if (!cached || !risks.TryGetValue(wi.obj, out string risk))
                    {
                        risk = AIWallData.RiskText(server, wi.obj);
                        if (cached) risks[wi.obj] = risk;
                    }
                    f.Risk = risk;
                }
                return f;
            }
            f.Walkable = cell.Walkable;
            // crossfill2 C3 (실기 P1:4955·5009, 1-5): water over ground (no bridge) reads walkable by its top, but the body stops at it (13.7 s) and
            // a press there stands a wall — with fill caps it is no way at all (the plan and the walk read it alike: blocked)
            if (f.Walkable && (FillCaps != null || _blockWaterOverGround) && cell.HasWater && !cell.HasBridge) { f.Walkable = false; f.WaterOverGround = true; return f; }
            if (!f.Walkable)
            {
                // 2026-11-08 (AIPathBreak): a big root on the tile is broken on the way, priced like a wall from its game data
                if (cell.HasRoot)   // the first big-root layer, as the Layers walk took it
                {
                    var layer = cell.Root;
                    if (!cached || !rootInfo.TryGetValue(layer.tileset, out var ri))
                    {
                        bool ok = AIWallData.TryGetTile(server, TileType.bigRoot, layer.tileset, out int hp, out int red, out ObjectID obj);
                        ri = (ok, hp, red, obj);
                        if (cached) rootInfo[layer.tileset] = ri;
                    }
                    f.Break = PathBreak.RootTile; f.Tileset = layer.tileset; f.WallOk = ri.ok; f.Hp = ri.hp; f.Red = ri.red; f.Object = ri.obj;
                }
                // crossfill X2 (3-1): a water / pit / lava tile with no wall or big root — a fill tile at FillCost when the batch's bag fills its
                // kind and no base covers it; its kind kept either way (the reason's facts). No caps: no fill tile
                else if (FillCaps != null)
                {
                    var top = cell.Top;
                    f.Fill = AIFillCross.KindOf(top.tileType == TileType.water, top.tileset, top.tileType == TileType.pit);
                    if (AIFillCross.Fillable(FillCaps, f.Fill, t.x, t.y)) { f.Break = PathBreak.Fill; f.Tileset = top.tileset; f.Cost = AIFillCross.FillCost; }
                }
                return f;
            }
            // 실기 D4 (2026-11-09): out of view, an open tile is open for the route only when this character observed that
            // tile itself walkable (AITravel, the map AIFastWalkRunner and AIWalkStep walk on). A 4x4 seen cell only says the cell
            // centre was in view, and the live tile is not what the AI saw: without its own observation the tile is not
            // known (the walk refused such a segment end at once, 6 times on one chest). Observed blocked stays blocked.
            // 이동탐험 커밋 5 재검수 4 K6: a host door the move rules let through, out of view (its stored map value is blocked as before): the
            // door tile of the memory (DoorTileCost unseen), as an own door out of view is — false with the hook off (PassDoorTile = IsWalkDoorTile)
            if (!f.Seen && AIEdge.PassDoorTile(t) && !AIEdge.IsWalkDoorTile(t)) { f.WalkDoor = true; f.Blocked = blocked.Contains(t); f.Cost = AIWayRules.DoorCost(false, f.Blocked, false); return f; }
            if (!f.Seen && f.Mapped != AITravel.MapWalk)
            {
                if (f.Mapped == AITravel.MapUnknown) f.Known = false;
                // crossfill2 C5 · 검수 I3 (HEAD 결정): with fill caps — a tile last seen blocked whose layers read walkable now stays shut (design S7: until seen
                // again); the map does not keep why it was blocked (water or an object: AITravel MapBlocked), so it is only noted (TUNNEL-STALE)
                else if (FillCaps != null && f.Mapped == AITravel.MapBlocked)
                {
                    // mapwhy (2026-11-25 막힘까닭 설계 4-1, 사용자 결정 Q1·Q2): with FillCaps.StaleWhy — the map keeps why it was blocked: water, a pit, lava, a wall,
                    // a big root (the layers say now they are gone) or critters (they move) open at StaleCost outside the bases; an object (not in the
                    // layers), another layer or no reason kept (an old memory) stays shut as before. Off: shut (S7)
                    if (FillCaps.StaleWhy)
                    {
                        f.StaleWhy = mappedWhy ?? AITravel.MapWhy(t);
                        if (AIWayRules.TryStaleOpen(f.StaleWhy, FillCaps, t.x, t.y, out int staleCost)) { f.StaleOpen = true; f.Cost = staleCost; }
                        else f.StaleBlocked = true;
                    }
                    else f.StaleBlocked = true;
                }
                return f;
            }
            f.WalkDoor = AIEdge.PassDoorTile(t);   // 이동탐험 커밋 5 호스트 문: = IsWalkDoorTile unless the move rules let a host door through
            f.Blocked = blocked.Contains(t);
            if (f.WalkDoor)
            {
                f.DoorThere = f.Seen && f.Blocked && AIEdge.DoorAt(server, t, Position) != null;
                f.Cost = AIWayRules.DoorCost(f.Seen, f.Blocked, f.DoorThere);
            }
            else if (!f.Blocked) f.Cost = 1;
            else if (breakables != null && breakables.TryGetValue(t, out var b))
            {
                // 2026-11-08 (AIPathBreak): a natural object in the way (root / destructible; never a placed one) is broken
                f.Break = PathBreak.Object; f.WallOk = true; f.Hp = b.hp; f.Red = b.red; f.Object = b.id; f.BreakIndex = b.e.Index; f.BreakVersion = b.e.Version; f.BreakSpan = b.span;
            }
            return f;
        }

        // Can be restarted by the build owner before publishing an already completed plan. Changed is sticky;
        // the owner cancels the build instead of treating this as a proved unreachable target.
        public void BeginValidation()
        {
            if (pendingJobs != 0) throw new InvalidOperationException("Finish batch plans before validation.");
            validationStarted = true;
            validationPhase = 0; validationIndex = 0;
            ValidationCompleted = Changed;
            LastStepWork = 0;
        }

        private void MarkChanged(string detail)
        {
            Changed = true; ValidationCompleted = true;
            Reason = "경로 계산 중 관측 상태 변경: " + detail;
        }

        public bool StepValidation(int workBudget)
        {
            LastStepWork = 0;
            if (ValidationCompleted || workBudget <= 0) return ValidationCompleted;
            if (!Ready || pendingJobs != 0) return false;
            tr = new AITileReader(server);
            int budget = Math.Min(32, workBudget);
            while (!ValidationCompleted && LastStepWork < budget)
            {
                LastStepWork++;
                switch (validationPhase)
                {
                    case 0:
                        if ((checkMovement && !math.all(AIBody.Pos(server, player) == Position)) ||
                            !math.all(AIEdge.StandTile(server, Position) == Start) ||
                            (usesEdgePolicy && (AIEdge.AnyPlanActive != edgeActive || AIEdge.PlanMutationVer != edgeVer)))
                        { MarkChanged("위치 또는 경계 조건"); break; }
                        int damage = PlannedDamage(server, player, out int effect, out string note);
                        int rootDamage = PlannedDamage(server, player, out _, out _, wall: false);
                        if (damage != Damage || effect != MiningEffect || note != DamageNote || rootDamage != RootDamage || PlannedBreakDamage(server, player, rootDamage, out _) != BreakDamage)
                        { MarkChanged("계획 도구 피해"); break; }
                        validationPhase = 1;
                        break;
                    case 1:
                    case 2:
                        // 2026-11-08 user decision: moving objects/critters (blocked-object count or position) no longer
                        // cancel a finished preparation. The choices are sent; each chosen action plans its route again
                        // from the current objects when it starts. Terrain and edge changes below still apply.
                        validationPhase = 3;
                        break;
                    case 3:
                        if (validationIndex >= readTiles.Count) { validationPhase = 4; break; }
                        var t = readTiles[validationIndex++];
                        var original = tileFacts[t];
                        // 6-끊김수정.md: the per-tileset game data (wall hp/reduction/object, its risk words, a root's data)
                        // is static prefab data, read once per batch from the caches the capture filled (cached: true).
                        // Uncached it ran two entity queries and built the risk words again for every wall tile — about
                        // 47 ms per preparation (complete:validate, retest2 run). The tile itself (wall, tileset, walkable,
                        // seen / mapped / known) is still read live, so a changed tile is still found.
                        var current = ReadFact(t, objBlocked, true, original.Mapped, original.StaleWhy);   // (mapwhy: the reason as the map was read too)
                        if (!original.Equals(current))
                        { MarkChanged("타일 (" + t.x + "," + t.y + ")"); break; }
                        if (edgeFacts.TryGetValue(t, out bool edge) &&
                            edge != (edgeActive && current.Wall && AIEdge.OpensEdge(t)))
                            MarkChanged("경계 타일 (" + t.x + "," + t.y + ")");
                        break;
                    case 4:
                        // Recheck moving/tool inputs at the end as validation itself may span several frames.
                        if ((checkMovement && !math.all(AIBody.Pos(server, player) == Position)) ||
                            !math.all(AIEdge.StandTile(server, Position) == Start) ||
                            (usesEdgePolicy && (AIEdge.AnyPlanActive != edgeActive || AIEdge.PlanMutationVer != edgeVer)))
                        { MarkChanged("검증 중 위치"); break; }
                        int finalDamage = PlannedDamage(server, player, out int finalEffect, out string finalNote);
                        int finalRoot = PlannedDamage(server, player, out _, out _, wall: false);
                        if (finalDamage != Damage || finalEffect != MiningEffect || finalNote != DamageNote || finalRoot != RootDamage || PlannedBreakDamage(server, player, finalRoot, out _) != BreakDamage)
                        { MarkChanged("검증 중 계획 도구 피해"); break; }
                        ValidationCompleted = true;
                        break;
                }
            }
            return ValidationCompleted;
        }

    }

    // One pair per effective damage. Production plans all use the batch's captured damage; TEST ONLY
    // damage overrides retain their distinct costs without restarting either tree for each target.
    internal sealed class SharedTrees
    {
        private readonly PlanBatch batch;
        private readonly int damage;
        private readonly Dictionary<int2, int> costs;   // alloc1 A7: the batch's pooled table for its first damage (read by key)
        private AITunnelSearch.SharedSearchJob closed, open;
        public int Unknown { get; private set; }
        public int UnknownWalls { get; private set; }
        public int ToolShortCount { get; private set; }
        public int ToolShortRed { get; private set; }
        public ObjectID ToolShortExample { get; private set; }

        internal SharedTrees(PlanBatch batch, int damage) { this.batch = batch; this.damage = damage; costs = batch.TakeCosts(); }
        // alloc1 A7: the batch is released — the trees' parts back to their pool
        internal void Release() { closed?.Release(); open?.Release(); }

        public AITunnelSearch.SharedSearchJob Tree(bool allowEdge)
        {
            // With no active edge policy both modes are exactly the same graph.
            bool openMode = allowEdge || !batch.edgeActive;
            var tree = openMode ? open : closed;
            if (tree != null) return tree;
            tree = new AITunnelSearch.SharedSearchJob((batch.Start.x, batch.Start.y),
                batch.WinLo, batch.WinHi, Cost,   // 모드성능 S4: the decision window (was the whole known map)
                openMode ? (Func<int, int, bool>)null : OpensEdge, AITunnelSearch.GuardMax, batch.Pooled);   // alloc1 A7
            if (openMode) open = tree; else closed = tree;
            batch.CountSearch();
            return tree;
        }

        public bool Step(AITunnelSearch.SharedSearchJob tree, int workBudget) => batch.StepTree(tree, workBudget);
        private bool OpensEdge(int x, int y) => batch.OpensEdge(new int2(x, y));
        public int Hits(int x, int y)
        {
            return batch.TryFact(new int2(x, y), out var f) ? batch.HitsOf(f, damage) : 0;
        }
        private int Cost(int x, int y)
        {
            var t = new int2(x, y);
            if (costs.TryGetValue(t, out int value)) return value;
            var f = batch.Fact(t);
            value = batch.CostOf(f, damage);   // AIPathBreak: walls and breakable obstacles (검수 작은 것 6·7: objects by the weapon, shared by their tiles)
            costs.Add(t, value);
            if (!f.Known) Unknown++;
            else if (f.Wall && !f.WallOk) UnknownWalls++;
            else if (f.Wall && value < 0)
            {
                ToolShortCount++;
                if (ToolShortExample == ObjectID.None) ToolShortExample = f.Object;
                ToolShortRed = ToolShortRed == 0 ? f.Red : math.min(ToolShortRed, f.Red);
            }
            return value;
        }
    }

    // mergesearch: one input group of a batch's single searches — its closed (edge walls closed) and open expansions from
    // the batch start, with PlanJob.Cost's cost and facts. An expansion an exception broke is replaced by a new one.
    internal sealed class MergeGroup
    {
        private readonly PlanBatch batch;
        private readonly int damage;
        private readonly bool walkOnly, noExplosive;
        internal bool noFill;   // crossfill X2 (M3): the fill tiles closed (3-3)
        private readonly Dictionary<ObjectID, bool> explosiveObj = new Dictionary<ObjectID, bool>();
        private AITunnelMerge.Expansion closed, open;
        private long retired;   // expansions made by replaced (broken) expansions
        public long Expanded => retired + (closed?.Expanded ?? 0) + (open?.Expanded ?? 0);
        public long AskedCells => (closed?.Asks ?? 0) + (open?.Asks ?? 0);   // the cells the live expansions hold (memory)

        internal MergeGroup(PlanBatch batch, int damage, bool walkOnly, bool noExplosive)
        { this.batch = batch; this.damage = damage; this.walkOnly = walkOnly; this.noExplosive = noExplosive; }

        public AITunnelMerge.Expansion Get(bool closedMode)
        {
            var e = closedMode ? closed : open;
            if (e != null && !e.Broken) return e;
            if (e != null) retired += e.Expanded;
            e = new AITunnelMerge.Expansion((batch.Start.x, batch.Start.y), batch.WinLo, batch.WinHi,   // 모드성능 S4: the window
                Cost, closedMode ? (Func<int, int, bool>)OpensEdge : null, pooled: batch.Pooled);   // alloc1 A2 (a broken one is left to the GC)
            if (closedMode) closed = e; else open = e;
            batch.MergeExpansions++;
            return e;
        }

        // alloc1 A2: the batch is released — the live expansions' parts back to the pool (the counts stay readable)
        internal void Release()
        {
            closed?.Release(); open?.Release();
        }

        private bool OpensEdge(int x, int y) => batch.OpensEdge(new int2(x, y));

        // PlanJob.Cost without its per-job sets: the cost, and what a first visit adds to the plan's facts
        private int Cost(int x, int y, out AITunnelMerge.AskFact fact)
        {
            fact = default;
            var t = new int2(x, y);
            var f = batch.Fact(t);
            if (walkOnly) { fact.Unknown = !f.Known; return f.Solid || f.StaleOpen ? -1 : f.Cost; }   // 검수 F1: open tiles only (mapwhy 검수 I2: a stale-open tile is no open tile)
            int cost = batch.CostOf(f, damage);
            if (noExplosive && f.Wall && cost >= 0 && ExplosiveObj(f.Object)) return -1;   // 폭발 벽 2차 C4: visited, no fact
            if (noFill && f.Break == PathBreak.Fill) return -1;   // crossfill X2 (3-3): the fill tiles closed — visited, no fact
            if (!f.Known) fact.Unknown = true;
            else if (f.Wall && cost < 0)
            {
                fact.ToolShort = true; fact.Example = (int)f.Object; fact.ExampleIsNone = f.Object == ObjectID.None;
                fact.RedOk = f.WallOk; fact.Red = f.Red;
            }
            return cost;
        }

        private bool ExplosiveObj(ObjectID obj)
        {
            if (obj == ObjectID.None) return false;
            if (!explosiveObj.TryGetValue(obj, out bool x)) { try { x = AIWallData.IsExplosive(batch.server, obj); } catch { x = false; } explosiveObj[obj] = x; }
            return x;
        }
    }
}
