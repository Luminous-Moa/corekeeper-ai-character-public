// Minimal controllable game stand-ins for GuardApproachScene (runs verbatim production GuardApproach — the guard fight's target, its change,
// a help that failed, the quiet, the breach executor —, GuardOnlyStep, the observation's guard part, EndGuardHelp, PendingBaseWallBook, and
// AIBrain.OnSkillEnded from srccut.g.cs).
using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace GuardApproachScene
{
    namespace PugTilemap
    {
        public struct TileCD { public int tileset; }
    }

    namespace Unity.Entities
    {
        public struct Entity : IEquatable<Entity>
        {
            public int Index;
            public int Version;
            public static readonly Entity Null = new Entity { Index = -1, Version = 0 };
            public bool Equals(Entity o) => Index == o.Index && Version == o.Version;
            public override bool Equals(object obj) => obj is Entity o && Equals(o);
            public override int GetHashCode() => unchecked((Index * 397) ^ Version);
            public static bool operator ==(Entity a, Entity b) => a.Equals(b);
            public static bool operator !=(Entity a, Entity b) => !a.Equals(b);
        }

        public struct ContainedObjectData { public ObjectID objectID; public int variation; public bool broken; }
        public struct ContainedObjectsBuffer { public ObjectID objectID; public int variation; public ContainedObjectData objectData; }
        public struct EquippedObjectCD { public int equippedSlotIndex; public ContainedObjectData containedObject; }
        public struct DirectionStub { public UnityEngine.Vector3 vec3; }
        public struct AnimationOrientationCD { public DirectionStub facingDirection; }
        public struct LastAttackerCD { public Entity Value; }

        public sealed class DynamicBufferStub<T>
        {
            private readonly List<T> _items;
            public DynamicBufferStub(List<T> items) { _items = items; }
            public int Length => _items.Count;
            public T this[int index] => _items[index];
        }

        public sealed class EntityManager
        {
            public readonly List<ContainedObjectsBuffer> Inventory = new List<ContainedObjectsBuffer>();
            public bool HasEquipped = true;
            public EquippedObjectCD Equipped;
            public bool HasOrientation;
            public AnimationOrientationCD Orientation;
            public readonly Dictionary<Entity, Entity> LastAttacker = new Dictionary<Entity, Entity>();   // who hit it last; none: the entity keeps no such name
            public bool Exists(Entity e) => e.Index >= 0;
            public bool HasBuffer<T>(Entity e) => typeof(T) == typeof(ContainedObjectsBuffer);
            public DynamicBufferStub<T> GetBuffer<T>(Entity e, bool ro = false) => (DynamicBufferStub<T>)(object)new DynamicBufferStub<ContainedObjectsBuffer>(Inventory);
            public bool HasComponent<T>(Entity e)
            {
                if (typeof(T) == typeof(EquippedObjectCD)) return HasEquipped;
                if (typeof(T) == typeof(AnimationOrientationCD)) return HasOrientation;
                if (typeof(T) == typeof(LastAttackerCD)) return LastAttacker.ContainsKey(e);
                return false;
            }
            public T GetComponentData<T>(Entity e)
            {
                if (typeof(T) == typeof(EquippedObjectCD)) return (T)(object)Equipped;
                if (typeof(T) == typeof(AnimationOrientationCD)) return (T)(object)Orientation;
                if (typeof(T) == typeof(LastAttackerCD)) return (T)(object)new LastAttackerCD { Value = LastAttacker[e] };
                return default;
            }
        }

        public sealed class World
        {
            public bool IsCreated = true;
            public readonly EntityManager EntityManager = new EntityManager();
        }
    }

    namespace UnityEngine
    {
        public struct Vector3
        {
            public float x, y, z;
            public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        }
        public static class Time
        {
            public static int frameCount = 1;
            public static float realtimeSinceStartup;
        }
    }

    public enum ObjectID { None = 0, CopperMiningPick = 3, TinSledge = 61, WallDirtBlock = 300, WallStoneBlock = 301, SlimeBlob = 3000, WoodDoor = 4770, TinSword = 8903 }
    public enum SkillStatus { Running, Done, Failed, Cancelled }
    public enum SkillEnd { None, Killed, NoPath, TargetGone, Timeout }
    public enum WalkStatus { Moving, Arrived, Failed, Timeout }

    public sealed class ObjectInfoStub { public string objectType = "MiningPick"; }
    public static class PugDatabase
    {
        public static readonly Dictionary<(ObjectID, int), string> Types = new Dictionary<(ObjectID, int), string>
        {
            { (ObjectID.CopperMiningPick, 0), "MiningPick" },
            { (ObjectID.TinSledge, 0), "Sledge" },
            { (ObjectID.TinSword, 0), "MeleeWeapon" },
        };
        public static ObjectInfoStub GetObjectInfo(ObjectID id, int variation)
            => Types.TryGetValue((id, variation), out var t) ? new ObjectInfoStub { objectType = t } : new ObjectInfoStub { objectType = "Other" };
    }

    public static class PlayerController
    {
        public static bool ItemIsBroken(Unity.Entities.ContainedObjectData d) => d.broken;
    }

    public struct BodyInput
    {
        public float2 move;
        public float2 face;
        public int slot;
        public bool primary;
        public bool secondary;
        public bool aim;
        public int usePress;
        public int nudge;
        public static BodyInput Idle => new BodyInput { slot = -1 };
    }

    public struct EatOut { public bool Active; public int Slot; public bool Secondary; }

    public sealed class AIAgent : IDisposable
    {
        public static readonly List<AIAgent> All = new List<AIAgent>();
        public static AIAgent Cur = new AIAgent { Id = "ai" };
        public string Id = "ai";
        public int SwingSeq;
        public static IDisposable Enter(AIAgent a)
        {
            var prev = Cur;
            Cur = a;
            return new Scope(prev);
        }
        private sealed class Scope : IDisposable
        {
            private readonly AIAgent _prev;
            public Scope(AIAgent prev) { _prev = prev; }
            public void Dispose() { Cur = _prev; }
        }
        public void Dispose() { }
    }

    public static class AIMotion
    {
        public static int SwingSeq
        {
            get => AIAgent.Cur != null ? AIAgent.Cur.SwingSeq : 0;
            set { if (AIAgent.Cur != null) AIAgent.Cur.SwingSeq = value; }
        }
        public static bool Swing(Unity.Entities.World w, Unity.Entities.Entity p, out float left, out float len, out bool running)
        { left = 0f; len = 0.4f; running = false; return false; }
    }

    public static class AIPlayerSpikeMod
    {
        public static string WorldIdNow = "W1";
        public static readonly List<string> Logs = new List<string>();
        public static void Log(string s) => Logs.Add(s);
        public static void LogError(string s, Exception e) => Logs.Add("ERR:" + s + ": " + e);
    }

    public static class AIDigFillDebtBook
    {
        public static bool Writable = true;
        public static int EnsureCalls;
        public static bool EnsureWorld(string worldIdNow, float now) { EnsureCalls++; return Writable && !string.IsNullOrEmpty(worldIdNow); }
        public static bool CanWriteFor(string worldIdNow) => Writable && !string.IsNullOrEmpty(worldIdNow);
    }

    public static class AIBody
    {
        public static int HeldSlotValue;
        public static int PrimaryEmitSeq;
        public static uint PrimaryEmitTick;
        public static float PrimaryEmitAt;
        public static int ReleaseSuppressCount;
        public static float3 MePos;
        public static float3 Pos(Unity.Entities.World w, Unity.Entities.Entity player) => MePos;
        public static int HeldHotbarSlot(Unity.Entities.EntityManager em, Unity.Entities.Entity player) => HeldSlotValue;
        public static float2 DirTo(float3 from, float2 to) => math.normalizesafe(to - from.xz);
        public static void ReleaseSuppressOwnDoorTrack() => ReleaseSuppressCount++;
        // the presses of a door: the test sends them (UseAsked, UseDone)
        public static int UseAsked, UseDone;
        public static AISkill Current;
        public static int NextUseId => UseAsked + 1;
        public static string UseDroppedWhy(int n) => "";
        public static string UseDroppedWhyShape(int n) => "";
        public static void CancelDoorUsePress(string why, float now) { }
        public static void ClearDoorObs(DoorPassState step) { }
        public static void NoteDoorStep(DoorPassState step, int2 door, bool open) { }
        public static void SetSuppressOwnDoorTrack(int2 door) { }
        public static string HandNote(Unity.Entities.World w, Unity.Entities.Entity p) => "";
        public static void NoteEmittedPrimary(bool primaryHeld, uint serverTick, float now)
        {
            if (serverTick == 0 || !primaryHeld || PrimaryEmitTick == serverTick) return;
            PrimaryEmitTick = serverTick;
            PrimaryEmitSeq++;
            PrimaryEmitAt = now;
        }
        public static void Reset()
        {
            HeldSlotValue = 0; PrimaryEmitSeq = 0; PrimaryEmitTick = 0; PrimaryEmitAt = 0f; ReleaseSuppressCount = 0; MePos = float3.zero; UseAsked = 0; UseDone = 0;
        }
    }

    public static class AIVision
    {
        public static bool CanSeeValue = true;
        public static Func<float2, bool> CanSeeFn;
        public static bool CanSee(float3 a, float2 b) => CanSeeFn != null ? CanSeeFn(b) : CanSeeValue;
    }

    public static class AICombatSense
    {
        public sealed class KindInfo { public bool Boss, Known; public bool Melee = true; public bool Jump; public bool Charge; public bool Range; public bool Beam; public bool Mortar; public float RangeMax; public float Chase = 3f; public float Reach = 1.5f; public JumpProfile JumpP; public CommitProfile CommitP; public RangeProfile RangeP; public bool IsRanged => Range || Beam || Mortar || RangeMax > 0f; }
        public sealed class Foe
        {
            public Unity.Entities.Entity E;
            public ObjectID Id = ObjectID.SlimeBlob;
            public string Name = "SlimeBlob";
            public float3 Pos;
            public float Dist;
            public float Zone = 2f;
            public int Hp = 50;
            public bool Blocked;
            public bool TargetsMe;
            public float TargetsMeAt = -999f;
            public bool TargetsMate;
            public float TargetsMateAt = -999f;
            public float HitMeAt = -999f;
            public int Phase;
            public float PhaseLeft = -1f;
            public CombatJumpPhase JumpPhase;
            public float JumpLeft = -1f, JumpStateLeft = -1f;
            public bool JumpHasLand;
            public float2 JumpLand;
            public ChargeView Charge;   // the charge watch's view of it
            // its range attack and its last shot, as the shot's dodge reads them
            public RangePhase RangePhase; public float RangeLeft = -1f; public bool RangeAimMe, RangeLocked, RangeStraight, RangeRead, RangeHasLine, RangeFinal;
            public float2 RangeFrom, RangeDir, ShotFrom, ShotDir; public int ShotN; public float ShotAt = -99f; public bool ShotHasLine;
            public KindInfo Kind = new KindInfo();
        }
        public static bool IsBossEntity(Unity.Entities.EntityManager em, Unity.Entities.Entity e, ObjectID id) => false;
        public static CombatGround Ground(Unity.Entities.World w, Unity.Entities.Entity p, Reads s, float now) => s.Ground;
        public static Reads Cur = new Reads();
        public static float RealWalkValue = 5.7f;
        public static float RealWalk(Unity.Entities.World w, Unity.Entities.Entity p) => RealWalkValue;
        public static Func<Unity.Entities.Entity, CombatThreatInfo> ThreatOfFn;
        public static CombatThreatInfo ThreatOf(Unity.Entities.EntityManager em, Unity.Entities.Entity e, ObjectID id)
            => ThreatOfFn != null ? ThreatOfFn(e) : new CombatThreatInfo { Name = id.ToString(), Known = true, Melee = true, Facts = GameFactsHit.Found };
        public sealed class Reads
        {
            public float3 Me;
            public int Hp = 100;
            public int DotNow;
            public int DotPerTick;
            public float MySlow = 1f;
            public bool HurtNow;
            public float LastHurtAt = -999f;
            public int Drop, DotSeen, ActiveDotTick;
            public long Tick; public float TickRate = 20f, BodyRadius = 0.3f, ProjHitLagSec;
            public readonly ShotTrail Trail = new ShotTrail();
            public readonly CombatGround Ground = new CombatGround(7);
            public readonly CombatMeasure Measure = new CombatMeasure();
            public readonly List<Foe> Foes = new List<Foe>();
            public readonly Dictionary<Unity.Entities.Entity, Foe> By = new Dictionary<Unity.Entities.Entity, Foe>();
            public readonly List<Unity.Entities.Entity> Gone = new List<Unity.Entities.Entity>();
            public List<Foe> All => Foes;
            public Foe Nearest(Func<Foe, bool> pred)
            {
                Foe best = null; float bd = float.MaxValue;
                foreach (var f in Foes) if (pred(f) && f.Dist < bd) { bd = f.Dist; best = f; }
                return best;
            }
        }
    }

    public static class AIJumpRead { public static Unity.Entities.Entity Resolve(Unity.Entities.EntityManager em, Unity.Entities.Entity e) => e; }

    public static class AITargetEnd
    {
        public static readonly HashSet<Unity.Entities.Entity> Dead = new HashSet<Unity.Entities.Entity>();
        public static SkillEnd How(Unity.Entities.EntityManager em, Unity.Entities.Entity e, int hp, out string why) { why = ""; return Dead.Contains(e) ? SkillEnd.Killed : SkillEnd.None; }
    }

    public sealed class AITileReader
    {
        public struct Cell
        {
            public bool HasWall;
            public bool HasImmune;
            public PugTilemap.TileCD Wall;
        }
        public bool Ok = true;
        public static readonly Dictionary<int2, Cell> Cells = new Dictionary<int2, Cell>();
        public AITileReader(Unity.Entities.World w) { }
        public void Read(int2 t, out Cell c)
        {
            if (!Cells.TryGetValue(t, out c)) c = default;
        }
    }

    // A boss that passes: on the real pick and its kept side (PassTo), or dodged a way the test gives (Give).
    public static class AICombatBossRead
    {
        public static PassByMemory Mem = new PassByMemory();
        public static Unity.Entities.Entity Boss = Unity.Entities.Entity.Null;
        private static bool _on;
        private static List<AICombatBoss.PassBySegment> _segs;
        private static float2 _way;
        public static CombatGround Map;   // the walk map the pick reads (null: open everywhere)
        public static readonly List<LiveProjectile> InAir = new List<LiveProjectile>();   // the enemies' shots in the air now
        public static bool CollectEnemyProjectiles(Unity.Entities.World w, float3 me, float maxDist, List<LiveProjectile> dst) { dst.Clear(); dst.AddRange(InAir); return true; }
        public static void Reset() { Mem = new PassByMemory(); Boss = Unity.Entities.Entity.Null; _on = false; _segs = null; Map = null; InAir.Clear(); }
        public static void Give(float2? way) { _segs = null; _on = way.HasValue; _way = way ?? float2.zero; }
        // its head at (x, y), its body behind it, toward +x
        public static void PassTo(Unity.Entities.Entity boss, float x, float y)
        {
            Boss = boss; _on = true; _segs = new List<AICombatBoss.PassBySegment>();
            for (int i = 0; i < 4; i++) _segs.Add(new AICombatBoss.PassBySegment { X = x - 2f * i, Y = y, PrevX = x - 2f * i, PrevY = y, Radius = 3.9f });
        }
        public static bool TryReadNonTargetPassByDodge(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, float now, out float2 dodgeMove, out Unity.Entities.Entity bossEntity, out string bossName, bool includeNonAllowedTargets = false)
        {
            dodgeMove = float2.zero; bossEntity = Boss; bossName = "BossLarva";
            if (!_on) return false;
            Mem.Asked = 1; Mem.Frame(UnityEngine.Time.frameCount, now, s.Me.x, s.Me.z);
            if (_segs == null) { Mem.InDanger(); Mem.Ways.Add((_way.x, _way.y)); dodgeMove = _way; return true; }
            if (!AICombatBoss.EvaluateNonTargetPassBy(s.Me.x, s.Me.z, _segs[0].X, _segs[0].Y, 1f, 0f, true, 17f, 4.5f, _segs, Map, out float mx, out float my, 2.5f, Mem)) return false;
            dodgeMove = new float2(mx, my);
            return true;
        }
        public static IReadOnlyList<(float x, float y)> PassByWays => Mem.Ways;
        public static void NotePassByWalk(float2 move) => Mem.Walked(UnityEngine.Time.frameCount, math.lengthsq(move) > 1e-6f);
        public static bool PassByLineDue(float now, ref float at, ref int said, out string text, int pick = 0) { bool due = Mem.SayDue(now, ref at, ref said, pick); text = due ? Mem.Text() : ""; return due; }
    }

    public static class AIWallData
    {
        public static int Reduction = 10;
        public static ObjectID WallObj = ObjectID.WallStoneBlock;
        public static int MiningDamage = 40;
        public static bool Explosive;
        public static int TileHp = 100;
        public static readonly Dictionary<int2, (bool loaded, bool hasWall)> LoadedWalls = new Dictionary<int2, (bool, bool)>();
        public static bool TryGet(Unity.Entities.World w, int tileset, out int hp, out int red, out ObjectID obj)
        {
            hp = TileHp; red = Reduction; obj = WallObj; return tileset >= 0;
        }
        public static int TileEntityHealth(Unity.Entities.World w, int2 t) => TileHp;
        public static int EstimateMiningDamage(Unity.Entities.World w, Unity.Entities.Entity p, out int eff) { eff = 0; return MiningDamage; }
        public static bool IsExplosive(Unity.Entities.World w, ObjectID id) => Explosive;
        public static bool TryReadLoadedWall(Unity.Entities.World w, int2 t, out bool loaded, out bool hasWall, out ObjectID obj)
            => TryReadLoadedWall(null, w, t, out loaded, out hasWall, out obj);
        public static bool TryReadLoadedWall(AITileReader tr, Unity.Entities.World w, int2 t, out bool loaded, out bool hasWall, out ObjectID obj)
        {
            obj = WallObj;
            if (LoadedWalls.TryGetValue(t, out var st)) { loaded = st.loaded; hasWall = st.hasWall; return true; }
            if (AITileReader.Cells.TryGetValue(t, out var c)) { loaded = true; hasWall = c.HasWall; return true; }
            loaded = true; hasWall = false; return true;
        }
        public static void Reset()
        {
            Reduction = 10; WallObj = ObjectID.WallStoneBlock; MiningDamage = 40; Explosive = false; TileHp = 100;
            LoadedWalls.Clear();
        }
    }

    public static class AIWayLayer
    {
        public struct PlacedFact { public bool IsPlaced; }
        public static bool IsPlacedWall;
        public static Func<int2, ObjectID, PlacedFact> ClassifyWall(Unity.Entities.World w, Unity.Entities.Entity p)
            => (t, obj) => new PlacedFact { IsPlaced = IsPlacedWall };
        public static class Memory
        {
            public static bool InRespawnGrace(float now) => false;
            public static bool InBase(float x, float y) => false;
        }
    }

    public static class AIApproachRules
    {
        public static void ClearRangedQuiet(Unity.Entities.Entity e) { }
        public static bool IsPreStrike(Unity.Entities.Entity e) => false;
        public static bool IsStuckPassed(Unity.Entities.Entity e, float now) => false;
        public static void MarkStuckPass(Unity.Entities.Entity e, float now, float seconds) { }
    }

    // MateThreatInView and GuardThreat are the real ones (srccut.g.cs).
    public static partial class AIEdge
    {
        private sealed class EdgeState
        {
            public readonly Dictionary<Unity.Entities.Entity, (string why, float at)> threatWhy = new Dictionary<Unity.Entities.Entity, (string, float)>();
            public readonly HashSet<Unity.Entities.Entity> guardOnly = new HashSet<Unity.Entities.Entity>();
        }
        private static EdgeState S = new EdgeState();
        private static readonly HashSet<(int, string)> _guardAvoidLogged = new HashSet<(int, string)>();
        public static Func<Unity.Entities.Entity, MateTarget> MateFn;   // null: MateResult for every enemy
        public static bool TargetsMe(Unity.Entities.World w, Unity.Entities.Entity e, Unity.Entities.Entity p)
            => AICombatSense.Cur.By.TryGetValue(e, out var f) && f.TargetsMe;
        public static void RecordRangedOpenThreat(Unity.Entities.Entity e, ObjectID id, float d) { }
        // the entry's order: one that targets me within the range is a threat; else the mate-guard rule, beyond the range for a joined one only
        public static bool ObserveThreat(Unity.Entities.World w, Unity.Entities.Entity p, Unity.Entities.Entity e, ObjectID id, float3 pos, float dist, float range)
        {
            if (dist > range && !AIBrain.CombatScriptIsGuarding(e)) return false;
            if (dist <= range && TargetsMe(w, e, p)) return true;
            return GuardThreat(w, p, e, id, pos, dist, default);
        }

        public struct WallFactData { public bool Protected; public bool IsDoorSide; }
        public sealed class DoorView { public int variation; public DoorKind kind = DoorKind.Manual; }
        public static bool ProtectedWall;
        public static bool DoorSideWall;
        public static bool BaseDoor = true;
        public static MateTarget MateResult = MateTarget.Host;
        public static readonly Dictionary<int2, DoorView> LiveDoors = new Dictionary<int2, DoorView>();
        public static readonly List<(int2 tile, string who, bool refilled, string detail)> Escapes = new List<(int2, string, bool, string)>();
        public static int2 EnemyTile(Unity.Entities.World w, float3 pos) => new int2((int)Math.Round(pos.x), (int)Math.Round(pos.z));
        public static bool IsBaseDoor(int2 t) => BaseDoor;
        public static bool PassDoorTile(int2 t) => LiveDoors.ContainsKey(t);
        public static bool IsWalkDoorTile(int2 t) => LiveDoors.ContainsKey(t);
        public static int2 StandTile(Unity.Entities.World w, float3 pos) => EnemyTile(w, pos);
        public static void OweHostDoor(Unity.Entities.World w, float3 pos, int2 door, int2 from) { }
        public static WallFactData WallFact(int2 t) => new WallFactData { Protected = ProtectedWall, IsDoorSide = DoorSideWall };
        public static DoorView DoorAt(Unity.Entities.World w, int2 t, float3 me) => LiveDoors.TryGetValue(t, out var d) ? d : null;
        public static EnemyReach ReachOf(Unity.Entities.World w, Unity.Entities.Entity p, int2 t, ObjectID id, Unity.Entities.Entity e) => default;
        public static MateTarget TargetsMate(Unity.Entities.World w, Unity.Entities.Entity e, Unity.Entities.Entity p) => MateFn != null ? MateFn(e) : MateResult;
        public static void NoteSharedEscape(int2 t, string who, bool refilled, string detail) => Escapes.Add((t, who, refilled, detail));
        public static void Reset()
        {
            ProtectedWall = false; DoorSideWall = false; BaseDoor = true; MateResult = MateTarget.Host; MateFn = null; S = new EdgeState(); _guardAvoidLogged.Clear();
            LiveDoors.Clear(); Escapes.Clear();
        }
    }

    public static class AICombatArms
    {
        public static bool HasPick = true;
        public static int PickSlot = 2;
        public static int MoveToHotbarSlot = 2;
        public static bool PeekPick(Unity.Entities.World w, Unity.Entities.Entity p, int m, int r, out int slot, out int dmg)
        {
            slot = PickSlot; dmg = 40; return HasPick;
        }
        public static int ToHotbar(Unity.Entities.World w, Unity.Entities.Entity p, int bagSlot, int m, int a, out string why, int r)
        {
            why = ""; return MoveToHotbarSlot;
        }
        public static CombatRangedArm RangedAt(Unity.Entities.World w, Unity.Entities.Entity p, int slot)
            => slot >= 0 ? new CombatRangedArm { Slot = slot, Id = "WoodBow", Type = "RangeWeapon", Read = true, Durability = 50, MaxDurability = 50 } : default;
        public static bool IsArm(Unity.Entities.World w, Unity.Entities.Entity p, int slot, out bool broken, out string id)
        { broken = false; id = slot >= 0 ? "TinSword" : ""; return slot >= 0; }
        public static bool Spare(Unity.Entities.World w, Unity.Entities.Entity p, int notSlot) => false;
        public static int PickRangedQuiet(Unity.Entities.World w, Unity.Entities.Entity p, int skip) => -1;
        public static int PickRanged(Unity.Entities.World w, Unity.Entities.Entity p, CombatScriptState st, string why, out CombatRangedArm arm, int skip = -1) { arm = default; return -1; }
        public static int PickAtTake(Unity.Entities.World w, Unity.Entities.Entity p, Unity.Entities.Entity held, CombatScriptState st, float now, out string name) { name = "TinSword"; return 0; }
        public static bool Ranged(Unity.Entities.World w, Unity.Entities.Entity p, out int slot) { slot = -1; return false; }
        public static bool OddArm(Unity.Entities.World w, Unity.Entities.Entity p) => false;
        public static bool IsBareHandSlot(Unity.Entities.World w, Unity.Entities.Entity p, int slot) => false;
        public static int PickBareHand(Unity.Entities.World w, Unity.Entities.Entity p, int keepRangedSlot, out string name) { name = ""; return -1; }
    }

    public struct CombatGuardEval { public bool Allow; public int ArmSlot; public bool UseRanged; public bool RangedKiteOnly; public bool BareHand; public string Rule; public GuardBreachPlan BreachPlan; public string Why; }
    public struct CombatTakenStub { public int OneHit; public int Dot; }
    public struct CombatFactsStub { public bool Ok; public int HitsICanTake; public CombatTakenStub Taken; public CombatDealt Dealt; }

    public static class AICombatRules
    {
        public static Func<GuardBreachPlan> ReplanFactory;
        public static Func<(bool ok, CombatGuardEval ev)> ReplanEvalHook;
        public static CombatFactsStub FactsValue = new CombatFactsStub { Ok = true, HitsICanTake = 4 };
        // one enemy's answer (recheck: the weapon and the way only); null: the replan hooks below
        public static Func<Unity.Entities.Entity, bool, CombatGuardEval> EvalFn;
        public static readonly List<(int foe, bool recheck)> EvalCalls = new List<(int, bool)>();
        public static Func<Unity.Entities.Entity, CombatFactsStub> FactsFn;
        public static bool EvaluateGuardHelp(
            Unity.Entities.World w, Unity.Entities.Entity p, Unity.Entities.Entity foe, ObjectID id, float3 pos, float dist,
            EnemyReach reach, float now, bool recoveryWait, out CombatGuardEval ev, bool recheckWhileGuarding = false)
        {
            EvalCalls.Add((foe.Index, recheckWhileGuarding));
            if (EvalFn != null)
            {
                // the production entry check refuses a held-off and a cooled-down enemy itself
                var key = AIBrain.EntityKey(foe);
                var cd = AIBrain.CombatScriptGuardBreachCooldowns;
                if (!recheckWhileGuarding && (cd.IsFoeBlocked(key, now) || cd.IsApproachHeld(key, now))) { ev = new CombatGuardEval { Why = "held off" }; return false; }
                ev = EvalFn(foe, recheckWhileGuarding);
                return ev.Allow;
            }
            if (ReplanEvalHook != null)
            {
                var r = ReplanEvalHook();
                ev = r.ev;
                return r.ok;
            }
            ev = default;
            var plan = ReplanFactory != null ? ReplanFactory() : null;
            if (plan == null) return false;
            ev.Allow = true;
            ev.BreachPlan = plan;
            return true;
        }
        public static bool EvaluateGuardHelpForAgent(
            Unity.Entities.World w, Unity.Entities.Entity p, Unity.Entities.Entity foe, ObjectID id, float3 pos, float dist,
            EnemyReach reach, float now, bool recoveryWait, CombatScriptState st, out CombatGuardEval ev)
            => EvaluateGuardHelp(w, p, foe, id, pos, dist, reach, now, recoveryWait, out ev);
        public static readonly List<int> Reckoned = new List<int>();   // whose facts or one hit was reckoned, in order
        public static (bool Ok, CombatTakenStub Taken) TakenOf(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Foe foe, CombatScriptState st, float now, int seenMax = -1)
        {
            var f = Of(w, p, foe, null, st, now, seenMax);
            var t = f.Taken;
            if (f.Ok && t.OneHit <= 0 && f.HitsICanTake > 0 && f.HitsICanTake < int.MaxValue)
                t.OneHit = (int)Math.Ceiling(Math.Max(1, AICombatSense.Cur.Hp) / (double)f.HitsICanTake);
            return (f.Ok, t);
        }
        public static CombatFactsStub Of(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Foe target, AICombatSense.Reads sense, CombatScriptState st, float now, int seenOverride = -1)
        {
            if (target != null) Reckoned.Add(target.E.Index);
            return FactsFn != null && target != null ? FactsFn(target.E) : FactsValue;
        }
        public static bool Engage(Unity.Entities.World w, Unity.Entities.Entity p, float now, CombatScriptState st, Unity.Entities.Entity held, bool noMelee, out string passWhy, out bool flee, out bool fleeHealth, out bool fleeUnwinnable, out string fleeFoeName, CombatEpisode ep = null)
        { passWhy = ""; flee = false; fleeHealth = false; fleeUnwinnable = false; fleeFoeName = ""; return false; }
        public static void NoteGuardEngage(Unity.Entities.World w, Unity.Entities.Entity p, float now, CombatScriptState st, Unity.Entities.Entity held, CombatEpisode ep = null, string rule = "guard-help") { }
        public static bool CannotFleeNow(AICombatSense.Reads sense, CombatScriptState st, float now, bool quiet = false) => false;
        public static CombatCall Escape(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Foe target, AICombatSense.Reads sense, CombatScriptState st, float now, List<AICombatSense.Foe> others = null, Func<int, int> seen = null, bool overlapFatal = false, string overlapWhy = null, bool exitClosing = false, string exitClosingWhy = null, bool imminentHit = false)
            => CombatCall.None;
    }

    // The mode's rule is Core AICombatMode.Step; NoteThreat is the real one (srccut.g.cs).
    public static partial class AICombatChoices
    {
        private sealed class State { public bool On = true; public float Last = -99f; }
        private static State S = new State();
        public static bool On { get => S.On; set => S.On = value; }
        public static float LastThreatAt => S.Last;
        public static float AllKilledAt = -99f;
        public static int N = 1;
        public static bool HurtNow, FoesAllKilled;
        public static int EndCalls;
        public static string LastEndWhy = "";
        public static string LastExit = "";
        public static bool Observe(Unity.Entities.World w, bool threat, float now, string where)
        {
            var ev = AICombatMode.Step(ref S.On, ref S.Last, threat, HurtNow, now, FoesAllKilled);
            if (ev == CombatModeEvent.ExitedAllKilled) { AllKilledAt = now; LastExit = "allKilled"; }
            else if (ev == CombatModeEvent.Exited) LastExit = "quiet";
            return S.On;
        }
        public static void End(string why) { On = false; EndCalls++; LastEndWhy = why ?? ""; }
        public static void Reset() { S = new State(); AllKilledAt = -99f; N = 1; HurtNow = false; FoesAllKilled = false; EndCalls = 0; LastEndWhy = ""; LastExit = ""; }
    }

    public struct DoorFact
    {
        public ObjectID Id;
        public int Variation;
        public DoorKind Kind;
        public bool IsOpen, HasAutoTrigger;
        public int2 TriggerTile;
        public float TriggerRadius;
        public string CircuitNote;
    }
    public static class AIDoorFacts
    {
        public static DoorFact? FirstAt(Unity.Entities.World w, int2 t, bool withCircuit = false, int2? reachFrom = null, float3? viewerPos = null, Unity.Entities.Entity player = default)
            => AIEdge.LiveDoors.TryGetValue(t, out var d) ? new DoorFact { Id = ObjectID.WoodDoor, Variation = d.variation, Kind = d.kind, IsOpen = AIDoorPass.IsOpen(d.variation) } : (DoorFact?)null;
        public static void ApplyAutoState(DoorPassState st, in DoorFact df) { }
    }

    // The walk's answers are the test's (NextStepStatus, StepHook). With Real it walks the tiles straight to its target, with the door step and the
    // clocks of AIWalkStep.cs as they are (srccut.g.cs: Waited, TryStartDoorStep, RunDoorStep, RealClocks).
    public sealed partial class AIWalkStep
    {
        public int2 Target;
        public float Tolerance;
        private bool _holds;
        public bool HoldsDoor { get => _holds || AIDoorPass.HoldsDoor(_doorStep); set => _holds = value; }
        public bool InDoorStep, Active;
        public int2? FailedDoorTile;
        public string FailReason = "", FailReasonShape = "", FailReasonTarget;
        public SkillEnd FailCode;
        public NoWayFacts NoWay;
        public NavFail NavFail;
        public int2? LastMustPassDoor;
        public readonly HashSet<int2> DoorsDone = new HashSet<int2>();
        public List<int2> LastBlockedDoors = new List<int2>();
        public int StartCalls, StopCalls, RetargetCalls, StuckCount;
        public WalkStatus NextStepStatus = WalkStatus.Moving;
        public BodyInput NextStepInput = new BodyInput { move = new float2(1f, 0f), slot = -1 };
        public Func<AIWalkStep, float, (WalkStatus, BodyInput)> StepHook;
        public bool Real;

        private const float DynamicStallBackstopSeconds = 9f;
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DoorPassState, AIWalkStep> _stepOwners = new System.Runtime.CompilerServices.ConditionalWeakTable<DoorPassState, AIWalkStep>();
        private Unity.Entities.World _lastServer;
        private Unity.Entities.Entity _lastPlayer;
        private float _start, _budget, _walkStart, _walkBudget, _lastWalkMoveAt, _lastProgressT, _walkCacheAt, _doorTriggerRadius;
        private float3 _lastWalkMovePos, _lastProgressPos;
        private StallPolicy _stall;
        private List<int2> _path;
        private float _stepAt;
        private void ClearPath() => _path = null;
        private void ForgetReach() { }
        public bool Searching;
        private int _pathIdx, _doorUse, _doorsPassed, _doorDetourAttempts;
        private DoorPassState _doorStep;
        private int2 _doorTile, _doorFrom, _doorTriggerTile;
        private float2 _doorDir;
        private float2? _escapeWp;
        private string _doorCircuitNote = "", _lastFailedDoorNote = "";
        private bool _doorHasAutoTrigger, _doorsPassable, _hostOwed, _restarting, _shortHopTried, _knownOnly, _wayDoorTried, _holdArriveLogged;
        private int2? _segGoal, _lastFailedDoorTile;
        private Func<int2, bool> _skipCloseForTile;
        private readonly HashSet<int2> _doorsUsed = new HashSet<int2>(), _snapBlocked = new HashSet<int2>();
        private readonly Dictionary<int2, bool> _walkCache = new Dictionary<int2, bool>();
        private readonly WalkStuckMemory _stuckMem = new WalkStuckMemory();
        private HashSet<int2> _doorsDone => DoorsDone;
        private int2? _mustPassDoor => LastMustPassDoor;
        private bool IsDoorBlocked(int2 t) => LastBlockedDoors.Contains(t) || _snapBlocked.Contains(t);
        private void ObserveOnce(string key, string fact) { }
        private void EnsureHostDoorOwed(Unity.Entities.World w, Unity.Entities.Entity p) { }
        private static void RecordFailedDoorSnapshot(int2 tile, in DoorFact df, DoorFailKind kind, string note, float now) { }

        public void ConfigureDoorOptions(
            Func<int2, bool> skipCloseForTile = null,
            bool failOnUnopenedDoor = false,
            IEnumerable<int2> blockedDoors = null,
            int2? mustPassDoor = null)
        {
            _skipCloseForTile = skipCloseForTile;
            LastMustPassDoor = mustPassDoor;
            LastBlockedDoors.Clear();
            if (blockedDoors != null) LastBlockedDoors.AddRange(blockedDoors);
        }
        public void Start(Unity.Entities.World w, Unity.Entities.Entity p, int2 dest, float tol, float now, StallPolicy stall = default)
        {
            Target = dest; Tolerance = tol; StartCalls++;
            _start = now; _lastProgressT = now; _lastProgressPos = AIBody.MePos; _path = null;
            if (_restarting) return;
            _stall = stall; _walkStart = now; _lastWalkMoveAt = now; _lastWalkMovePos = AIBody.MePos; _walkBudget = 30f;
            _doorStep = null; _doorsPassable = LastMustPassDoor.HasValue;
        }
        public void Retarget(Unity.Entities.World w, int2 dest, float now) { Target = dest; RetargetCalls++; }
        public void Stop() { StopCalls++; HoldsDoor = false; _doorStep = null; _path = null; }
        public WalkStatus Step(Unity.Entities.World w, Unity.Entities.Entity p, float now, out BodyInput bi)
        {
            if (Real) return RealStep(w, p, now, out bi);
            if (StepHook != null) { var r = StepHook(this, now); bi = r.Item2; return r.Item1; }
            bi = NextStepInput;
            if (NextStepStatus == WalkStatus.Arrived && LastMustPassDoor.HasValue && !DoorsDone.Contains(LastMustPassDoor.Value))
                return WalkStatus.Moving;
            return NextStepStatus;
        }
        private WalkStatus RealStep(Unity.Entities.World w, Unity.Entities.Entity p, float now, out BodyInput bi)
        {
            _lastServer = w; _lastPlayer = p;
            float3 pos = AIBody.MePos;
            var cur = AIEdge.StandTile(w, pos);
            bi = new BodyInput { slot = -1 };
            if (_doorStep == null && math.distance(pos.xz, (float2)Target) <= Tolerance && (!LastMustPassDoor.HasValue || DoorsDone.Contains(LastMustPassDoor.Value))) return WalkStatus.Arrived;
            var st = RealClocks(w, p, pos, cur, now, out bi);
            if (st != WalkStatus.Moving || _doorStep != null) return st;
            if (_path == null)
            {
                _path = new List<int2> { cur }; _pathIdx = 0;
                while (cur.y != Target.y) { cur.y += cur.y < Target.y ? 1 : -1; _path.Add(cur); }
                while (cur.x != Target.x) { cur.x += cur.x < Target.x ? 1 : -1; _path.Add(cur); }
            }
            while (_pathIdx < _path.Count - 1 && math.distance(pos.xz, (float2)_path[_pathIdx]) < 0.3f) _pathIdx++;
            if (_doorsPassable && TryStartDoorStep(w, p, pos) && RunDoorStep(w, p, pos, now, false, false, -1, out bi, out var ds)) return ds;
            bi = new BodyInput { slot = -1, move = AIBody.DirTo(pos, (float2)_path[_pathIdx]) };
            return WalkStatus.Moving;
        }
    }

    public class AISkill
    {
        public string Name = "전투 스크립트";
        public string Key = "combat-script";
        public int Run = 1;
        public SkillStatus Status = SkillStatus.Running;
        public SkillEnd End = SkillEnd.None;
        public float StartTime;
        public string Reason = "";
        public virtual bool SuppressEndDeciderCall => false;
    }
    public sealed class AttackSkill : AISkill { }
    public sealed class HitOnceSkill : AISkill { }
    public sealed class ComboSkill : AISkill { }
    public static class AIScene { public static string F(string k, object v) => ""; }
    public static class AIBaseGuard
    {
        public static bool IsGuardThreat(MateTarget m, bool inView) => m != MateTarget.None && inView;
        public static string GuardThreatWhy(MateTarget m) => global::AIBaseGuard.GuardThreatWhy(m);
    }

    public sealed partial class CombatScriptSkill : AISkill
    {
        private readonly CombatScriptState _st;
        private GuardBreachPlan _guardPlan;
        private float _interimAt = -99f;
        private float _mEmptySince = -1f;
        private bool _shLastWeaponLost;
        // a pure charger is one with no melee attack; the watch's view is the test's
        internal static bool CommitKind(AICombatSense.Foe f) => HasChargeDodge(f) && !f.Kind.Melee;
        internal static bool HasChargeDodge(AICombatSense.Foe f) => f != null && f.Kind != null && f.Kind.Charge && !f.Kind.Boss;
        internal static ChargeView CommitView(AICombatSense.Foe f, Unity.Entities.Entity player, out int chargeN) { chargeN = 0; return f.Charge; }
        internal static CommitProfile CommitProfileOf(AICombatSense.Foe f) => f != null && f.Kind != null && f.Kind.CommitP != null ? f.Kind.CommitP : CommitProfile.Brute;
        private readonly List<AIHazardStep.NonCombatTellThreat> _tells = new List<AIHazardStep.NonCombatTellThreat>();
        private readonly Dictionary<Unity.Entities.Entity, (int hit, int burn)> _oneHit = new Dictionary<Unity.Entities.Entity, (int hit, int burn)>();
        private float _oneHitAt = -99f;
        private float _shKeepAt = -99f, _armAt = -99f, _shSwapAt = -99f, _shStretchAt = -1f, _swingLen = 0.4f;
        private float _shKiteShutSince = -1f, _shShutSince = -1f;
        private bool _shSeeking;
        private readonly CombatBodyMemory _body = new CombatBodyMemory();
        private readonly CombatJumpMemory _jm = new CombatJumpMemory();
        private CombatBodyState _bodySaid = CombatBodyState.Idle;
        private float _jKeepSince = -1f, _jKeepClearSince = -1f, _jApproachSince = -1f, _jDryBlockedSince = -1f;
        private CombatFightCategory _lastCat = CombatFightCategory.None;
        private bool _mStarted;
        private readonly List<(int x, int y)> _detourPath = new List<(int x, int y)>(24);
        private readonly HashSet<(int x, int y)> _detourExcluded = new HashSet<(int x, int y)>();
        private readonly AICombatBody.LocalAttackPathScratch _detourScratch = new AICombatBody.LocalAttackPathScratch();
        private int _detourIdx;
        private Unity.Entities.Entity _detourFoe = Unity.Entities.Entity.Null;
        private (int x, int y) _detourFoeTile;
        private float _detourLastDist = -1f, _detourStepAt = -1f, _detourClockAt = -1f, _detourProgressAt = -1f, _detourLastTickAt = -1f;
        private (int meX, int meY, int foeX, int foeY, int builds, int excl) _detourFailKey;
        private bool _detourFailValid;
        private CombatEntityKey _guardAltFoe = CombatEntityKey.Null;
        // The shot's dodge is the real one (AICombatScriptSkill.Range.cs) on the shots in the air (AICombatBossRead.InAir), or its answer is
        // given by the test (Shot, and which walks stay out of the line)
        public RangeDodgeOut Shot;
        public bool ShotKeepsClear = true;
        public float2? BossPass { set => AICombatBossRead.Give(value); }   // a boss passes, dodged this way
        public Func<float2, bool> KeepsClearFn;                            // which walks stay out of the shot's line (null: all)
        public Func<EatOut> EatFn;
        public string RangedNoProg;
        public bool RangedLost;
        public Func<AICombatSense.Foe, ManyThreat, ManyThreat> ThreatFill;
        private bool RangeDodge(Unity.Entities.World w, Unity.Entities.Entity p, float now, AICombatSense.Reads s, string body, out float2 move)
        {
            if (!Shot.Dodging) return RealRangeDodge(w, p, now, s, body, out move);
            _rLast = Shot; _rLastLive = false; _rLiveProjs.Clear(); _rLastCallAt = now;
            move = new float2(Shot.MoveX, Shot.MoveY);
            return true;
        }
        private bool RangeKeepsClear(AICombatSense.Reads s, float2 move, bool backToo = true, float walk = -1f, List<int> met = null)
            => ShotKeepsClear && (KeepsClearFn == null || KeepsClearFn(move)) && RealRangeKeepsClear(s, move, backToo, walk, met);
        private float _passByLogAt = -99f;
        private int _passBySaid = -1, _turn;
        private bool _fDodging, _fDodgedInDoor, _fHasRetreat;
        private (int x, int y) _fRetreatTile;
        private float _bossFleeManyUntil = -999f;
        private readonly AIWalkStep _fWalk = new AIWalkStep();
        private BodyInput WithFleeEat(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, float now, BodyInput bi) => bi;
        private float2 Walk(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, float2 want, float now, int alts = 5) => WalkTurn != null && math.lengthsq(want) > 1e-6f ? WalkTurn(math.normalize(want)) : math.normalizesafe(want);
        public Func<float2, float2> WalkTurn;   // the walk turned aside, as a shut step or an earlier walk's turn does
        private void StopWalk() { }
        private bool TrySideTellDodge(Unity.Entities.World server, Unity.Entities.Entity player, AICombatSense.Reads sense, AICombatSense.Foe target, EatOut eat, float now, out BodyInput outIn, bool onlyNonMine = false) { outIn = BodyInput.Idle; return false; }
        private bool HoldRetryGo(AICombatSense.Reads s, AICombatSense.Foe t, float now, Unity.Entities.World w, Unity.Entities.Entity p) => false;
        private bool FleeRetryGo(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe t, float now) => false;
        private BodyInput Flee(Unity.Entities.World w, Unity.Entities.Entity p, float now) => BodyInput.Idle;
        private BodyInput BossFight(Unity.Entities.World w, Unity.Entities.Entity p, float now, AICombatSense.Reads s, AICombatSense.Foe t) => BodyInput.Idle;
        private void ClearBossTacticWhenNotFighting() { }
        private static bool IsBossFoe(Unity.Entities.EntityManager em, AICombatSense.Foe f) => f != null && f.Kind != null && f.Kind.Boss;
        private void CheckBossBlockedReport(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe t, float now) { }
        internal static bool FleeCanStart(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe fallback, CombatScriptState st, float now, bool quiet = false, bool requireExit = false, bool allowStagedFallback = false) => true;
        internal static bool LastResortPick(Unity.Entities.World w, Unity.Entities.Entity p, CombatScriptState st, float now, string why) => false;
        // the whole many body: its start, the part before the frame, then the frame to the input it returns
        private BodyInput ManyFight(Unity.Entities.World w, Unity.Entities.Entity p, float now, AICombatSense.Reads s, AICombatSense.Foe t)
        {
            if (!_mStarted) ManyStart(s, now, false, CombatScriptParams.Default);
            var bi = RunManyFightGuardApproach(w, p, now, s, t, out bool early);
            if (early) return bi;
            var held = s.Foes.Find(f => f.E == AIBrain.CombatScriptHeld);
            return RunManyFrame(w, p, now, s, held, EatStep(w, p, s, held, now));
        }
        // the frame's stand-ins: the fighting body for every kind, an open or a shut line to shoot along, no lines, no counts
        public bool LineOpen = true;
        public Func<int, int, byte> Cells;   // null: open everywhere
        private readonly Dictionary<Unity.Entities.Entity, CombatJumpMemory> _mJump = new Dictionary<Unity.Entities.Entity, CombatJumpMemory>(), _mJumpF = new Dictionary<Unity.Entities.Entity, CombatJumpMemory>();
        private readonly Dictionary<Unity.Entities.Entity, CommitBodyMemory> _mCommit = new Dictionary<Unity.Entities.Entity, CommitBodyMemory>(), _mCommitF = new Dictionary<Unity.Entities.Entity, CommitBodyMemory>();
        private readonly Dictionary<Unity.Entities.Entity, (float at, bool open)> _mLine = new Dictionary<Unity.Entities.Entity, (float, bool)>();
        private bool _mEndSaid, _mGuessGateOpen;
        private float _mStartAt = -1f, _mGuessBackUntil = -1f;
        private int _mShots0, _mHits0, _mWalk;
        private int _slot = -1, _mSwitches, _mGuessSwingSeq;
        private float _mGuessPressAt = -99f;
        private bool _mMeleeWalked, _mLiveRangeDodge, _mReposActive;
        private float2 _mLiveRangeMove;
        private void LogSafeCombatChange(bool on, bool cornered) { }
        private (float2 move, float2 face, bool primary, float walkInReach) ManyMeleeStep(Unity.Entities.World w, Unity.Entities.Entity p, float now, AICombatSense.Reads s, AICombatSense.Foe tf, bool handReady, float swingLeft, bool hurt, bool safeRetreat = false, float2 fallbackAway = default, bool allowBossFleeCounter = false)
        {
            var P = CombatScriptParams.Default;
            var o = AICombatBody.Step(new CombatBodyIn
            {
                Now = now, MeX = s.Me.x, MeY = s.Me.z, HasTarget = true, FoeX = tf.Pos.x, FoeY = tf.Pos.z, Zone = tf.Zone, SwingLen = 0.4f, HandReady = handReady, Ground = GroundNow(w, p, s, now),
                SafeRetreat = safeRetreat,
                Foe = new CombatFoeRead { SinceTellEnd = -1f, CooldownLeft = 2f, Anticipation = 0.5f, CooldownMin = 1f, Range = 1.5f, Dist = tf.Dist, HitMeAgo = -1f },
            }, _body, P);
            if (safeRetreat)
            {
                if (o.Primary && o.State == CombatBodyState.Strike) return (float2.zero, new float2(o.FaceX, o.FaceY), true, 0f);
                return (math.lengthsq(fallbackAway) > 1e-6f ? fallbackAway : new float2(o.MoveX, o.MoveY), new float2(o.FaceX, o.FaceY), false, 0f);
            }
            return (new float2(o.MoveX, o.MoveY), new float2(o.FaceX, o.FaceY), o.Primary, WalksIn(w, p, s, tf, o.State, now) ? P.SwingReach : 0f);
        }
        private bool ManyArmOk(Unity.Entities.World w, Unity.Entities.Entity p) => _st.RangedSlot >= 0;
        private bool ManyReopen(Unity.Entities.World w, Unity.Entities.Entity p, float now) => false;
        private void ManyLines(in ManyFrameOut o, float now, AICombatSense.Reads s, AICombatSense.Foe tf, float2 walked) { }
        private static void Aim(ref BodyInput bi, AICombatSense.Reads s, AICombatSense.Foe t) { }
        private void EatLock(Unity.Entities.World w, Unity.Entities.Entity p, CombatBodyOut o, bool handReady, float swingLeft, float swingLen, float now) { }
        private void TrackMeleeSwing(Unity.Entities.World w, Unity.Entities.Entity p, bool eating, AICombatSense.Foe t, float now) { }
        public bool NextEnemyBetween;
        private FireLineOut FireNow(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe t, float now) => new FireLineOut { Open = LineOpen, EnemyBetween = NextEnemyBetween, Why = "" };
        private bool ManyLineFrom(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, float now, int tid, float fx, float fy) => LineOpen;
        private void ShotWatch(Unity.Entities.World w, Unity.Entities.Entity p, float now, AICombatSense.Reads s, AICombatSense.Foe t, uint start, bool handReady, FireLineOut line, CombatBodyOut o) { }
        public AICombatSense.Foe Fights;            // whom this frame's body fights (null: nobody)
        public bool BodyDodges;                     // the 1:1 body's own dodge on the frames it fights
        public CombatBodyMemory BodyMemory => _body;
        public ManyMemory Many => _mm;
        public bool HandOnRestore => _gRestoringWeapon;
        public int GuardFails => AIPlayerSpikeMod.Logs.FindAll(l => l.Contains("COMBAT-SCRIPT guard fail fight=")).Count;
        public string LastFail => AIPlayerSpikeMod.Logs.FindLast(l => l.Contains("COMBAT-SCRIPT guard fail fight=")) ?? "";
        public void SetShutLine(float now) { _shKiteShutSince = now - 9f; _shShutSince = now - 9f; _st.LineShutFor = 9f; _shSeeking = true; }
        public bool LineStateClear => _shKiteShutSince < 0f && _shShutSince < 0f && _st.LineShutFor == 0f && !_shSeeking;
        private int _shStretchShots;
        private readonly ManyMemory _mm = new ManyMemory();
        private readonly List<ManyThreat> _mT = new List<ManyThreat>();
        private readonly List<AICombatSense.Foe> _mF = new List<AICombatSense.Foe>();
        private readonly Dictionary<Unity.Entities.Entity, float> _mNotOnMe = new Dictionary<Unity.Entities.Entity, float>();
        private sealed class ShotTrack { public Unity.Entities.Entity Target = Unity.Entities.Entity.Null; }
        private readonly List<ShotTrack> _shots = new List<ShotTrack>();
        public int EndSelfCalls;
        public int LeaveCalls;
        public int ManyEndCalls;
        public string LastEndWhy = "";
        public string LastManyEndWhy = "";
        public ManyKind NextManyKind = ManyKind.Guess;
        public IReadOnlyList<ManyThreat> ManyThreatList => _mT;
        public bool RunManyShiftSeen(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe t, float now) => ManyShiftSeen(w, p, s, t, now);
        public BodyInput RunManyFightDirect(Unity.Entities.World w, Unity.Entities.Entity p, float now, AICombatSense.Reads s, AICombatSense.Foe t) => ManyFight(w, p, now, s, t);
        public bool EvalBossFleeBlockingAdd(AICombatSense.Foe f, AICombatSense.Reads s, float2 escDir, bool hasEscDir, CombatScriptParams P) => IsBossFleeBlockingMeleeAdd(f, s, escDir, hasEscDir, P);
        public bool EvalBossBlocksLine(AICombatSense.Reads s, AICombatSense.Foe tf) => BossBlocksLineToTarget(s, tf);
        public bool ManyStarted => _mStarted;
        public void CallManyEnd(float now, string why) => ManyEnd(now, why);

        public CombatScriptSkill(CombatScriptState st, GuardBreachPlan plan = null)
        {
            _st = st;
            _guardPlan = plan;
        }

        private BodyInput EndSelf(CombatSelfEnd kind, string why)
        {
            EndSelfCalls++;
            LastEndWhy = why ?? "";
            Status = SkillStatus.Done;
            Reason = why ?? "";
            return BodyInput.Idle;
        }

        private BodyInput Leave(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe t, string why, float now, bool health = false, bool fightOn = false, bool unwinnable = false, string unwinnableFoe = "", bool noDamage = false, bool stuck = false, bool bossRetreat = false)
        {
            LeaveCalls++;
            if (noDamage) _st.FleeByNoDamage = true;
            if (stuck) _st.FleeByStuck = true;
            if (bossRetreat) _st.FleeByBoss = true;
            _st.FleeOrder = true;
            return BodyInput.Idle;
        }

        private readonly HashSet<Unity.Entities.Entity> _mGuessShot = new HashSet<Unity.Entities.Entity>();
        private ManyKind ManyKindOf(Unity.Entities.World w, AICombatSense.Foe f) => Shooter(f) ? ManyKind.Shooter : NextManyKind;
        private void ManyEnd(float now, string why) { _mStarted = false; _bossFleeManyUntil = -999f; ManyEndCalls++; LastManyEndWhy = why ?? ""; }
        private bool ManyAllOff(float now, CombatScriptParams P) => false;
        private void EnsureEngageClock(float now) { }
        private EatOut EatStep(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe t, float now) => EatFn != null ? EatFn() : default;
        private BodyInput HandleStuck(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe t, string why, float now, bool oneSided = false) => HandleGuardApproachFail(w, p, s, t, why, now);
        private void RecordCannotFleeAnswer(string answerText, string detailLog) { _st.Answers++; }
        private float RangedLeft(Unity.Entities.World w, Unity.Entities.Entity p, out uint start) { start = 0; return 0f; }
        private CombatGround GroundNow(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, float now) { var g = new CombatGround(7); g.Build(s.Me.x, s.Me.z, now, (x, y) => Cells != null ? Cells(x, y) : CombatGround.Open); return g; }

        private string KeepWeapon(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Foe t, float now) => null;
        private string KeepRanged(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe t, float now) => null;
        private string KeepRanged(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe t, float now, out bool lost) { lost = RangedLost; return RangedNoProg; }
        private bool ToMelee(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Foe t, float now, string why) => true;
        private bool AllowBareHand(AICombatSense.Foe target)
            => _st.BaseFight && !_st.BossAllowed && (target == null || target.Kind == null || !target.Kind.Boss);
        private void NewWeapon() { _st.MyHitSum = 0; _st.MyHitN = 0; _st.PerSwingSeen = 0; }
        private bool ManyTrackMeleeAndMisses(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe tf, float now, out BodyInput missOut) { missOut = BodyInput.Idle; return false; }
        private static string ResolveBossName(Unity.Entities.World w, Unity.Entities.Entity e, string fallback) => fallback ?? "Boss";
    }

    public static partial class AIBrain
    {
        public sealed class CombatScriptRun
        {
            public CombatScriptState St = new CombatScriptState(1);
            public object Brain;
            public AISkill SuppressGuardEndSkill;
            public Unity.Entities.Entity Held = Unity.Entities.Entity.Null;
            public int HeldHp;
            public readonly HashSet<Unity.Entities.Entity> Threats = new HashSet<Unity.Entities.Entity>();
            public readonly List<ObjectID> ThreatIds = new List<ObjectID>(); public bool ThreatBoss;
            public readonly List<CombatThreatInfo> Mine = new List<CombatThreatInfo>();
            public readonly List<string> Names = new List<string>();
            public int Others;
            public readonly List<Unity.Entities.Entity> MineFoes = new List<Unity.Entities.Entity>();
            public readonly List<(Unity.Entities.Entity e, ObjectID id, float3 pos, float dist)> BaseIdleFoes = new List<(Unity.Entities.Entity, ObjectID, float3, float)>();
            public Unity.Entities.Entity MineEntity = Unity.Entities.Entity.Null;
            public readonly Dictionary<int, int> SeenBy = new Dictionary<int, int>();
            public string WeaponName = "", ManyWhy = "", LastPassWhy = "";
            public bool Many, ManyRanged, RecoveryWait;
            public int ManySlot = -1;
            public float RespawnGraceUntil = -99f;
            public readonly CombatEpisode Ep = new CombatEpisode();
            public int HealthEscCountFoe = -1, HealthEscCount;
            public float HealthEscFirstAt = -99f;
            public GuardBreachPlan GuardPlan;
            public readonly Dictionary<Unity.Entities.Entity, (int frame, float at, bool ok, CombatGuardEval eval)> GuardEvals = new Dictionary<Unity.Entities.Entity, (int, float, bool, CombatGuardEval)>();
        }
        private static readonly Dictionary<string, CombatScriptRun> _cbRuns = new Dictionary<string, CombatScriptRun>(StringComparer.Ordinal);
        public static readonly HashSet<Unity.Entities.Entity> _seenEnemies = new HashSet<Unity.Entities.Entity>();
        public sealed class BrainState
        {
            public bool _needEmergency;
        }
        public static BrainState S = new BrainState();
        public static bool _applying;
        public static bool _needCall;
        public static string _needReason = "";
        public static bool _inCombat = true;
        public static bool CombatScriptRecoveryWait;
        public static int ClearGuardPlanCalls;
        public static int WakeObserveCalls;
        public static int InvalidateDebtCalls;
        public static readonly List<(string text, bool immediate)> ReportedUpper = new List<(string, bool)>();
        public static readonly GuardBreachCooldowns CombatScriptGuardBreachCooldowns = new GuardBreachCooldowns();
        public static CombatScriptState ActiveCombatState;
        public static bool _issuePending;

        public static bool HasPendingGuardSuppress => _cbRuns.TryGetValue(AIAgent.Cur?.Id ?? "", out var r) && r.SuppressGuardEndSkill != null;
        public static CombatEntityKey EntityKey(Unity.Entities.Entity e) => new CombatEntityKey(e.Index, e.Version);
        public static CombatScriptRun Run => _cbRuns[AIAgent.Cur.Id];
        public static bool CombatScriptIsThreat(Unity.Entities.Entity e) => Run.Threats.Contains(e);
        public static bool CombatScriptIsBaseFoe(Unity.Entities.Entity e) => false;
        public static bool CombatScriptBaseFoeEngaged(Unity.Entities.Entity e, float now) => false;
        public static bool CombatScriptApplyGuardRetreatPolicy(Unity.Entities.World server, Unity.Entities.Entity player, Unity.Entities.Entity foe, ObjectID id, float3 pos, float dist, EnemyReach reach, float now, bool recoveryWait, bool baseOk, ref CombatGuardEval eval)
            => baseOk;
        private static void CombatScriptSyncObserveBaseLatch(Unity.Entities.EntityManager em, CombatScriptRun run, float now, bool taking) { }
        public static Unity.Entities.Entity CombatScriptHeld => Run.Held;
        public static void CombatScriptClearHeldIfBoss(Unity.Entities.Entity e) { }
        public static bool TryReadNonCombatTellSidestep(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, float now, out float2 move, out int id, out string name, out bool blocked)
        { move = TellMove ?? float2.zero; id = -1; name = ""; blocked = false; return TellMove.HasValue; }
        public static float2? TellMove;
        private static readonly List<AIHazardStep.NonCombatTellThreat> _tellScratch = new List<AIHazardStep.NonCombatTellThreat>();
        // a guard fight taken against one enemy, as the take leaves it (the tests that begin inside one)
        public static void JoinGuard(CombatScriptState st, CombatEntityKey foe)
        {
            st.BeginGuard(foe);
            Run.St = st;
            Run.Held = new Unity.Entities.Entity { Index = foe.Index, Version = foe.Version };
        }
        // what the take's other branches of the observation call: not part of a guard fight
        private static CombatObserved CombatScriptLeave(Unity.Entities.World w, Unity.Entities.Entity p, float now, CombatScriptRun run, bool taking, CombatSafety safety, bool retakeWaits) => default;
        private static void CombatScriptManyTake(Unity.Entities.World w, Unity.Entities.Entity p, CombatScriptRun run) { }
        private static void CombatScriptRangedTake(Unity.Entities.World w, Unity.Entities.Entity p, float now, CombatScriptRun run) { }
        private static void CombatScriptManyEngage(Unity.Entities.World w, Unity.Entities.Entity p, float now, CombatScriptRun run, ref bool pass, ref string passWhy, ref bool flee, ref bool fleeHealth, ref bool fleeUnwinnable, ref string fleeFoeName) { }
        private static void CombatScriptManyPromoteUnwinnable(Unity.Entities.World w, Unity.Entities.Entity p, float now, CombatScriptRun run, ref bool fleeUnwinnable, ref string fleeFoeName) { }
        private static void CombatScriptCheckNewThreatsFor(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, CombatScriptRun run, IList<Unity.Entities.Entity> foes, float now) { }
        private static bool CombatScriptRangedOpen(Unity.Entities.Entity e, float now, bool allowMemory = false) => false;
        public static int CombatScriptSeen(int idx) => 0;
        public static void CombatScriptClearGuardPlan() => ClearGuardPlanCalls++;
        public static void SyncCombatModeOff() => _inCombat = AICombatChoices.On;
        public static void CombatScriptWakeObserve() { WakeObserveCalls++; Run.St.ObserveOwed = true; }
        public static void CombatScriptSetBossName(string name) { }
        public static void SetCombatRecoveryWait(bool v, string why) => CombatScriptRecoveryWait = v;
        public static void InvalidateDebtReady() => InvalidateDebtCalls++;
        public static void ReportCombatUpper(Unity.Entities.World w, Unity.Entities.Entity p, string text, bool immediate)
            => ReportedUpper.Add((text, immediate));
        public static void CombatScriptAdjustGuardBaseWallCounts(string who, int fightN, int reservedDelta, int dugDelta)
        {
            if (ActiveCombatState == null || ActiveCombatState.FightN != fightN) return;
            if (reservedDelta != 0) ActiveCombatState.GuardBaseWallsReserved = Math.Max(0, ActiveCombatState.GuardBaseWallsReserved + reservedDelta);
            if (dugDelta != 0) ActiveCombatState.GuardBaseWallsDug = Math.Max(0, ActiveCombatState.GuardBaseWallsDug + dugDelta);
        }

        public static void ResetAll()
        {
            S = new BrainState();
            _applying = false; _needCall = false; _needReason = ""; _inCombat = true; CombatScriptRecoveryWait = false;
            ClearGuardPlanCalls = 0; WakeObserveCalls = 0; InvalidateDebtCalls = 0;
            ReportedUpper.Clear(); CombatScriptGuardBreachCooldowns.Clear();
            ActiveCombatState = null; _cbRuns.Clear(); _seenEnemies.Clear(); _issuePending = false;
            AICombatChoices.Reset(); AIBody.Reset(); AIWallData.Reset(); AIEdge.Reset();
            AITileReader.Cells.Clear(); AIPlayerSpikeMod.Logs.Clear(); AIPlayerSpikeMod.WorldIdNow = "W1";
            AIDigFillDebtBook.Writable = true; AIDigFillDebtBook.EnsureCalls = 0;
            AIWayLayer.IsPlacedWall = false; AICombatArms.HasPick = true; AICombatArms.PickSlot = 2; AICombatArms.MoveToHotbarSlot = 2;
            AICombatRules.ReplanFactory = null; AICombatRules.ReplanEvalHook = null; AICombatRules.FactsValue = new CombatFactsStub { Ok = true, HitsICanTake = 4 };
            AICombatRules.EvalFn = null; AICombatRules.EvalCalls.Clear(); AICombatRules.FactsFn = null; AICombatRules.Reckoned.Clear();
            AICombatSense.Cur = new AICombatSense.Reads(); AICombatSense.ThreatOfFn = null; AITargetEnd.Dead.Clear(); TellMove = null;
            UnityEngine.Time.frameCount++; UnityEngine.Time.realtimeSinceStartup = 0f;
            AICombatSense.RealWalkValue = 5.7f; AICombatBossRead.Reset();
            AIVision.CanSeeValue = true; AIVision.CanSeeFn = null;
            AIAgent.All.Clear();
            var a = new AIAgent { Id = "ai", SwingSeq = 0 };
            AIAgent.All.Add(a);
            AIAgent.Cur = a;
            _cbRuns[a.Id] = new CombatScriptRun { Brain = S };
            PendingBaseWallBook.ClearAll("reset");
            DigFillDebt.ClearAll();
            DigFillDebt.ClearDeferred();
            DigFillDebt.SyncWorld("W1");
        }
    }
}

namespace GuardRulesScene
{
    namespace Unity.Entities
    {
        public struct Entity : IEquatable<Entity>
        {
            public int Index;
            public int Version;
            public static readonly Entity Null = new Entity { Index = -1, Version = 0 };
            public bool Equals(Entity o) => Index == o.Index && Version == o.Version;
            public override bool Equals(object obj) => obj is Entity o && Equals(o);
            public override int GetHashCode() => unchecked((Index * 397) ^ Version);
            public static bool operator ==(Entity a, Entity b) => a.Equals(b);
            public static bool operator !=(Entity a, Entity b) => !a.Equals(b);
        }
        public struct HealthCD { public int health; }
        public struct LevelCD { public int level; }
        public struct ContainedObjectData { public ObjectID objectID; public int variation; public bool broken; }
        public struct ContainedObjectsBuffer { public ObjectID objectID; public int variation; public ContainedObjectData objectData; }

        public sealed class DynamicBufferStub<T>
        {
            private readonly List<T> _items;
            public DynamicBufferStub(List<T> items) { _items = items; }
            public int Length => _items.Count;
            public T this[int index] => _items[index];
        }

        public sealed class EntityManager
        {
            public readonly Dictionary<Entity, int> Hp = new Dictionary<Entity, int>();
            public readonly Dictionary<Entity, int> Level = new Dictionary<Entity, int>();
            public readonly List<ContainedObjectsBuffer> Inventory = new List<ContainedObjectsBuffer>();
            public bool Exists(Entity e) => e.Index >= 0;
            public bool HasComponent<T>(Entity e)
            {
                if (typeof(T) == typeof(HealthCD)) return Hp.ContainsKey(e);
                if (typeof(T) == typeof(LevelCD)) return Level.ContainsKey(e);
                return false;
            }
            public T GetComponentData<T>(Entity e)
            {
                if (typeof(T) == typeof(HealthCD)) return (T)(object)new HealthCD { health = Hp.TryGetValue(e, out int h) ? h : 0 };
                if (typeof(T) == typeof(LevelCD)) return (T)(object)new LevelCD { level = Level.TryGetValue(e, out int l) ? l : 0 };
                return default;
            }
            public bool HasBuffer<T>(Entity e) => typeof(T) == typeof(ContainedObjectsBuffer);
            public DynamicBufferStub<T> GetBuffer<T>(Entity e, bool ro = false) => (DynamicBufferStub<T>)(object)new DynamicBufferStub<ContainedObjectsBuffer>(Inventory);
        }

        public sealed class World { public readonly EntityManager EntityManager = new EntityManager(); }
    }

    namespace UnityEngine
    {
        public static class Time { public static int frameCount = 1; }
    }

    public enum ObjectID { None = 0, CopperMiningPick = 3, WallDirtBlock = 300, WallStoneBlock = 301, SlimeBlob = 3000, WoodDoor = 4770, TinSword = 8903, WoodBow = 8920 }

    public struct CombatGuardEval
    {
        public bool Allow;
        public int ArmSlot;
        public bool UseRanged;
        public bool RangedKiteOnly;
        public bool BareHand;
        public string Rule;
        public int PerSwing;
        public int HitsICanTake;
        public int MaxHpHitsICanTake;
        public GuardBreachPlan BreachPlan;
        public string Why;
    }

    public sealed class AIAgent { public static AIAgent Cur = new AIAgent(); public string Id = "ai"; }
    public static class AIFrameProf
    {
        public struct Scope : IDisposable { public void Dispose() { } }
        public static Scope S(string name) => default;
    }
    public static class AIPlayerSpikeMod
    {
        public static string WorldIdNow = "W1";
        public static readonly List<string> Errors = new List<string>();
        public static void LogError(string m, Exception e) => Errors.Add(m + ": " + e.Message);
    }
    public static class AIBrain
    {
        public static readonly GuardBreachCooldowns CombatScriptGuardBreachCooldowns = new GuardBreachCooldowns();
        public static int CombatScriptGuardBaseWallsUsedOrReserved;
        public static int SeenDamage;
        public static CombatEntityKey EntityKey(Unity.Entities.Entity e) => new CombatEntityKey(e.Index, e.Version);
        public static int CombatScriptSeen(int idx) => SeenDamage;
        public static bool CombatScriptInBossRetreatDisengage(float meX, float meY, float now) => false;
        public static bool CombatScriptIsBaseFoe(Unity.Entities.Entity e) => false;
        public static void HostDoorLookNow(Unity.Entities.World w, Unity.Entities.Entity p) { }
    }
    public static class AICombatSense
    {
        public sealed class KindInfo
        {
            public bool Boss;
            public bool Melee;
            public bool Beam;
            public bool Mortar;
            public bool Charge;
            public float Reach;
            public float Anticipation;
            public float CooldownMin;
            public JumpProfile JumpP;
            public CommitProfile CommitP;
            public int MeleeDamage;
            public int DataDamage;
            public int OneHitData;
            public string OneHitKind = "";
            public bool Range;
            public float RangeMax;
            public bool BurnShot;
            public bool IsRanged => Range || Beam || Mortar || RangeMax > 0f;
        }
        public sealed class Foe
        {
            public Unity.Entities.Entity E;
            public ObjectID Id = ObjectID.SlimeBlob;
            public string Name = "SlimeBlob";
            public float3 Pos;
            public float Dist;
            public float Zone = 2f;
            public KindInfo Kind = new KindInfo();
            public int Hp = 100;
            public int Level;
            public bool Blocked;
        }
        public sealed class Reads
        {
            public int DotSeen;
            public int Hp = 100;
            public float Now = 1f;
            public float3 Me;
            public readonly Dictionary<Unity.Entities.Entity, Foe> By = new Dictionary<Unity.Entities.Entity, Foe>();
        }
        public static Reads Cur = new Reads();
        public static KindInfo NextKind = new KindInfo();
        public static KindInfo KindOf(Unity.Entities.EntityManager em, Unity.Entities.Entity e, ObjectID id) => NextKind;
        public static bool IsBossEntity(Unity.Entities.EntityManager em, Unity.Entities.Entity e, ObjectID id) => NextKind.Boss;
        public static void Ground(Unity.Entities.World w, Unity.Entities.Entity p, Reads s, float now) { }
        public static int NearData(float now, CombatScriptParams P) => 0;
    }
    public static class AIExperience
    {
        public static int MyMaxHp = 100;
        public static int MaxHp(Unity.Entities.EntityManager em, Unity.Entities.Entity p, Unity.Entities.HealthCD h) => MyMaxHp;
    }
    public static class AICombatArms
    {
        public const int BareHandBaseDamage = 10;
        public static List<CombatArm> Arms = new List<CombatArm>();
        public static int RangedSlot = -1;
        public static readonly Dictionary<int, int> SlotGearLevels = new Dictionary<int, int>();
        public static bool HasPick = true;
        public static int EstMiningDmg = 50;
        public static CombatDealtIn ReductionOf(Unity.Entities.World w, AICombatSense.Foe f) => default;
        public static List<CombatArm> Read(Unity.Entities.World w, Unity.Entities.Entity p, object unused) => Arms;
        public static int PickRangedQuiet(Unity.Entities.World w, Unity.Entities.Entity p, int skip) => RangedSlot;
        public static int PeekBareHand(Unity.Entities.World w, Unity.Entities.Entity p, int keepRangedSlot = -1) => -1;
        public static int GearLevel(Unity.Entities.World w, Unity.Entities.Entity p, int slot) => SlotGearLevels.TryGetValue(slot, out int lv) ? lv : 1;
        public static bool PeekPick(Unity.Entities.World w, Unity.Entities.Entity p, int m, int r, out int slot, out int dmg)
        {
            slot = HasPick ? 2 : -1; dmg = HasPick ? EstMiningDmg : 0; return HasPick;
        }
    }
    public static class CombatScriptSkill
    {
        public struct FireLineResult { public bool Open; }
        public static bool FireLineOpen = true;
        public static FireLineResult FireLineOf(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe f, object unused, float now)
            => new FireLineResult { Open = FireLineOpen };
        public static bool CommitKind(AICombatSense.Foe f) => f != null && f.Kind != null && f.Kind.Charge && !f.Kind.Boss;
    }
    public static class AIBody
    {
        public static float3 MePos;
        public static float3 Pos(Unity.Entities.World w, Unity.Entities.Entity p) => MePos;
    }
    public static class PlayerController
    {
        public static bool ItemIsBroken(Unity.Entities.ContainedObjectData d) => d.broken;
    }
    public static class AIVitals
    {
        public static readonly Dictionary<ObjectID, int> WeaponDmg = new Dictionary<ObjectID, int>
        {
            { ObjectID.TinSword, 25 },
            { ObjectID.WoodBow, 20 },
        };
        public static string HitKey(ObjectID id, bool broken) => id.ToString();
        public static bool HitStats(string k, out float perHit, out int n) { perHit = 0f; n = 0; return false; }
        public static bool WeaponData(Unity.Entities.World w, ObjectID id, out int dmg, out float speed, int var)
        {
            speed = 1f;
            return WeaponDmg.TryGetValue(id, out dmg);
        }
    }
    public static class AIEdge
    {
        public struct WallFactData { public bool Protected; public bool IsDoorSide; }
        public static readonly HashSet<int2> ProtectedWalls = new HashSet<int2>();
        public static readonly HashSet<int2> DoorSideWalls = new HashSet<int2>();
        public static readonly HashSet<int2> PassableDoors = new HashSet<int2>();
        public static readonly HashSet<int2> BaseDoors = new HashSet<int2>();
        public static int2 StandTile(Unity.Entities.World w, float3 pos) => new int2((int)Math.Round(pos.x), (int)Math.Round(pos.z));
        public static int2 EnemyTile(Unity.Entities.World w, float3 pos) => new int2((int)Math.Round(pos.x), (int)Math.Round(pos.z));
        public static WallFactData WallFact(int2 t) => new WallFactData { Protected = ProtectedWalls.Contains(t), IsDoorSide = DoorSideWalls.Contains(t) };
        public static bool PassDoorTile(int2 t) => PassableDoors.Contains(t);
        public static bool IsBaseDoor(int2 t) => BaseDoors.Contains(t);
        public static bool ReachDoorAlt(Unity.Entities.World w, Unity.Entities.Entity p, int2 foe, out int steps, out int2 door)
        { steps = 0; door = default; return false; }
    }
    public sealed class AITileReader
    {
        public struct TileStub { public int tileset; }
        public struct Cell
        {
            public bool HasWall, HasImmune, HasFence, HasWater, HasBridge, Walkable;
            public TileStub Wall;
        }
        public static readonly Dictionary<int2, Cell> Cells = new Dictionary<int2, Cell>();
        public AITileReader(Unity.Entities.World w) { }
        public void Read(int2 t, out Cell c)
        {
            if (!Cells.TryGetValue(t, out c)) c = new Cell { Walkable = false };
        }
    }
    public static class AIObjects
    {
        public static readonly HashSet<int2> Blocked = new HashSet<int2>();
        public static HashSet<int2> BlockedInView(Unity.Entities.World w, Unity.Entities.Entity p, out string note) { note = ""; return new HashSet<int2>(Blocked); }
    }
    public static class AIDoorFacts
    {
        public sealed class DoorView
        {
            public int variation;
            public DoorKind kind = DoorKind.Manual;
            public bool? isOpen;
            public int Variation => variation;
            public DoorKind Kind => kind;
            public bool IsOpen => isOpen ?? (kind == DoorKind.Auto ? false : AIDoorPass.IsOpen(variation));
        }
        public static readonly Dictionary<int2, DoorView> Doors = new Dictionary<int2, DoorView>();
        public static Dictionary<int2, DoorView> InWindowLastByTile(Unity.Entities.World w, int2 c, int r) => new Dictionary<int2, DoorView>(Doors);
        public static Dictionary<int2, DoorView> InWindowFactsLastByTile(Unity.Entities.World w, int2 c, int r) => new Dictionary<int2, DoorView>(Doors);
    }
    public static class AIWayLayer
    {
        public static class Memory
        {
            public static bool InBase(float x, float y) => false;
        }
        public static readonly HashSet<int2> PlacedWalls = new HashSet<int2>();
        public static Func<int2, ObjectID, PlacedWallInfo> ClassifyWall(Unity.Entities.World w, Unity.Entities.Entity p)
            => (t, obj) => new PlacedWallInfo(PlacedWalls.Contains(t), PlacedWalls.Contains(t) ? PlacedWallSource.Ledger : PlacedWallSource.None);
    }
    public static class AIWallData
    {
        public static int MaxHp = 40;
        public static int Reduction = 10;
        public static ObjectID WallObj = ObjectID.WallStoneBlock;
        public static bool Explosive;
        public static Dictionary<int2, int> WallEntityHealthsInWindow(Unity.Entities.World w, int2 c, int r) => new Dictionary<int2, int>();
        public static bool TryGet(Unity.Entities.World w, int ts, out int hp, out int red, out ObjectID obj)
        { hp = MaxHp; red = Reduction; obj = WallObj; return ts >= 0; }
        public static bool IsExplosive(Unity.Entities.World w, ObjectID id) => Explosive;
    }
    public static class AIVision { public static bool CanSee(float3 a, float2 b) => true; }
    public static class AITravel { public static bool Known(int2 t) => true; }
    public static class AIDigFillDebtBook
    {
        public static bool Writable = true;
        public static bool CanWriteFor(string wid) => Writable && !string.IsNullOrEmpty(wid);
    }
    public static partial class AICombatRules
    {
        private static float _errAt = -99f;
        private static int _breachCacheFrame = -1;
        private static string _breachCacheAgent = "";
        private static int2 _breachCacheMe;
        private static int2 _breachCacheFoe;
        private static GuardBreachPlan _breachCachePlan;
        public static CombatMyEffects MyEffectsValue = new CombatMyEffects { Read = true };
        public static CombatMyEffects MyEffects(Unity.Entities.World w, Unity.Entities.Entity p, float now) => MyEffectsValue;
        public static void Reset()
        {
            _errAt = -99f; _breachCacheFrame = -1; _breachCacheAgent = ""; _breachCachePlan = null;
            UnityEngine.Time.frameCount++;
            AIPlayerSpikeMod.WorldIdNow = "W1"; AIPlayerSpikeMod.Errors.Clear();
            AIBrain.CombatScriptGuardBreachCooldowns.Clear(); AIBrain.CombatScriptGuardBaseWallsUsedOrReserved = 0; AIBrain.SeenDamage = 0;
            AICombatSense.Cur = new AICombatSense.Reads(); AICombatSense.NextKind = new AICombatSense.KindInfo();
            AIExperience.MyMaxHp = 100;
            AICombatArms.Arms.Clear(); AICombatArms.RangedSlot = -1; AICombatArms.SlotGearLevels.Clear();
            AICombatArms.HasPick = true; AICombatArms.EstMiningDmg = 50;
            CombatScriptSkill.FireLineOpen = true;
            AIBody.MePos = float3.zero;
            AIEdge.ProtectedWalls.Clear(); AIEdge.DoorSideWalls.Clear(); AIEdge.PassableDoors.Clear(); AIEdge.BaseDoors.Clear();
            AITileReader.Cells.Clear(); AIObjects.Blocked.Clear(); AIDoorFacts.Doors.Clear(); AIWayLayer.PlacedWalls.Clear();
            AIWallData.MaxHp = 40; AIWallData.Reduction = 10; AIWallData.WallObj = ObjectID.WallStoneBlock; AIWallData.Explosive = false;
            AIDigFillDebtBook.Writable = true;
            MyEffectsValue = new CombatMyEffects { Read = true };
        }
    }
}

namespace DebtBookScene
{
    namespace Unity.Entities
    {
        public sealed class World { public bool IsCreated = true; }
        public struct Entity { public int Index; }
    }
    namespace UnityEngine
    {
        public static class Application { public static string persistentDataPath = ""; }
        public static class Time { public static float realtimeSinceStartup = 1f; }
    }

    public enum ObjectID { None = 0, WallDirtBlock = 300, WallStoneBlock = 301 }

    public sealed class AIAgent : IDisposable
    {
        public static readonly List<AIAgent> All = new List<AIAgent>();
        public static AIAgent Cur = new AIAgent { Id = "ai" };
        public string Id = "ai";
        public int SwingSeq;
        public static IDisposable Enter(AIAgent a) { var prev = Cur; Cur = a; return new Scope(prev); }
        private sealed class Scope : IDisposable { readonly AIAgent _p; public Scope(AIAgent p) { _p = p; } public void Dispose() { Cur = _p; } }
        public void Dispose() { }
    }
    public static class AIMotion
    {
        public static int SwingSeq { get => AIAgent.Cur != null ? AIAgent.Cur.SwingSeq : 0; set { if (AIAgent.Cur != null) AIAgent.Cur.SwingSeq = value; } }
    }
    public static class AIPlayerSpikeMod
    {
        public static string WorldIdNow = "";
        public static readonly List<string> Logs = new List<string>();
        public static readonly List<string> Errors = new List<string>();
        public static void Log(string s) => Logs.Add(s);
        public static void LogError(string s, Exception e) => Errors.Add(s + ": " + (e?.Message ?? ""));
    }
    public static class AIBrain
    {
        public static readonly List<(string who, DigFillDebt.Item item)> ExpiredReports = new List<(string, DigFillDebt.Item)>();
        public static int InvalidateCalls;
        public static int ActiveFightN = 1, ActiveReserved, ActiveDug;
        public static void ReportExpiredDebt(string who, DigFillDebt.Item item) => ExpiredReports.Add((who, item));
        public static void InvalidateDebtReady() => InvalidateCalls++;
        public static void CombatScriptAdjustGuardBaseWallCounts(string who, int fightN, int reservedDelta, int dugDelta)
        {
            if (fightN != ActiveFightN) return;
            ActiveReserved = Math.Max(0, ActiveReserved + reservedDelta);
            ActiveDug = Math.Max(0, ActiveDug + dugDelta);
        }
    }
    public static class AIEdge
    {
        public static readonly List<(int2 tile, string who, bool refilled, string detail)> Escapes = new List<(int2, string, bool, string)>();
        public static void NoteSharedEscape(int2 t, string who, bool refilled, string detail) => Escapes.Add((t, who, refilled, detail));
    }
    public static class AIPlacedWalls
    {
        public static Func<AIBaseAreaFiles> DiskFilesFactory;
        public static AIBaseAreaFiles DiskFiles(Action<string> log) => DiskFilesFactory != null ? DiskFilesFactory() : global::AIPlacedWalls.DiskFiles(log);
    }
    public sealed class AITileReader
    {
        public bool Ok = true;
        public AITileReader(Unity.Entities.World w) { }
    }
    public static class AIWallData
    {
        public static bool TryReadLoadedWall(AITileReader tr, Unity.Entities.World w, int2 t, out bool loaded, out bool hasWall, out ObjectID obj)
        { loaded = true; hasWall = false; obj = ObjectID.WallStoneBlock; return true; }
    }
    public sealed partial class TunnelOweProbe
    {
        private readonly DigFillWalk _fw = new DigFillWalk();
        public string _originWorld = "";
        public string _who = "ai";
        public string Key = "dig:test";
        public readonly List<string> Facts = new List<string>();
    }
    public static class SceneReset
    {
        public static void Reset(string rootDir, Func<AIBaseAreaFiles> filesFactory = null)
        {
            AIDigFillDebtBook.ResetForTest();
            PendingBaseWallBook.ClearAll("reset");
            DigFillDebt.ClearAll();
            DigFillDebt.ClearDeferred();
            UnityEngine.Application.persistentDataPath = rootDir;
            UnityEngine.Time.realtimeSinceStartup = 1f;
            AIPlayerSpikeMod.WorldIdNow = "";
            AIPlayerSpikeMod.Logs.Clear();
            AIPlayerSpikeMod.Errors.Clear();
            AIBrain.ExpiredReports.Clear();
            AIBrain.InvalidateCalls = 0;
            AIBrain.ActiveFightN = 1; AIBrain.ActiveReserved = 0; AIBrain.ActiveDug = 0;
            AIEdge.Escapes.Clear();
            AIPlacedWalls.DiskFilesFactory = filesFactory;
            HostedLeaveProbe._wasHostedForDebt = false;
            AIAgent.All.Clear();
            var a = new AIAgent { Id = "ai", SwingSeq = 0 };
            AIAgent.All.Add(a);
            AIAgent.Cur = a;
        }
    }
}

namespace DebtIdleScene
{
    namespace Unity.Entities
    {
        public sealed class World { public bool IsCreated = true; }
        public struct Entity : IEquatable<Entity>
        {
            public int Index;
            public static readonly Entity Null = new Entity { Index = -1 };
            public bool Equals(Entity o) => Index == o.Index;
            public override bool Equals(object obj) => obj is Entity o && Equals(o);
            public override int GetHashCode() => Index;
            public static bool operator ==(Entity a, Entity b) => a.Equals(b);
            public static bool operator !=(Entity a, Entity b) => !a.Equals(b);
        }
    }
    namespace UnityEngine
    {
        public static class Time
        {
            public static float realtimeSinceStartup = 1f;
            public static int frameCount = 1;
        }
    }

    public enum ObjectID { None = 0, WallDirtBlock = 300, WallStoneBlock = 301 }
    public enum SkillStatus { Running, Done, Failed, Cancelled }
    public sealed class AISkill { public SkillStatus Status = SkillStatus.Done; }
    public sealed class AICandidate
    {
        public string kind, key, targetLabel, desc;
        public ObjectID itemId;
        public int2 tile;
        public bool placeAt, placeDebtFill, progress;
    }
    public sealed class AIObservation { public float3 pos; }
    public sealed class Preparation
    {
        public bool Emergency;
    }
    public static class AICombatChoices { public static bool On; }
    public sealed class GoalStub { public GoalKind kind = GoalKind.None; }
    public static class AIPlayerSpikeMod
    {
        public static string WorldIdNow = "W1";
        public static readonly List<string> Logs = new List<string>();
        public static void Log(string s) => Logs.Add(s);
    }
    public static class AIDigFillDebtBook
    {
        public static bool EnsureResult = true;
        public static bool EnsureWorld(string worldId, float now) => EnsureResult && !string.IsNullOrEmpty(worldId);
    }
    public static class PendingBaseWallBook
    {
        public static int Count;
        public static void Drain(Unity.Entities.World w, float now) { }
    }
    public static class AITestControl { public static bool Held; }
    public static class AIBody { public static AISkill Current; }
    public static class AIWallData
    {
        public static float3 BodyPosValue;
        public static readonly HashSet<int2> WallsBack = new HashSet<int2>();
        public static float3 BodyPos(Unity.Entities.World w, Unity.Entities.Entity p) => BodyPosValue;
        public static bool TryReadLoadedWall(Unity.Entities.World w, int2 t, out bool loaded, out bool hasWall, out ObjectID obj)
        {
            loaded = true;
            hasWall = WallsBack.Contains(t);
            obj = hasWall ? ObjectID.WallStoneBlock : ObjectID.None;
            return true;
        }
    }
    public static class AIWayLayer
    {
        public static bool InScopeValue = true;
        public static Func<int2, ObjectID, PlacedWallInfo> ClassifyWall(Unity.Entities.World w, Unity.Entities.Entity p)
            => (t, o) => new PlacedWallInfo(InScopeValue, InScopeValue ? PlacedWallSource.Ledger : PlacedWallSource.None);
        public static class Memory
        {
            public static bool HasFledSpots => false;
            public static bool HasActiveDangerAt(float x, float y, float now, int hp, int maxHp, float hotLeft, bool hasHealFood) => false;
        }
    }
    public static class AIEdge
    {
        public static bool ProtectedValue = true;
        public static bool IsProtectedWall(int2 t) => ProtectedValue;
    }
    public static class AIShare
    {
        public static readonly List<(int id, int n)> WallBag = new List<(int id, int n)>();
        public static List<(int id, int n)> AvailWallBag(Unity.Entities.World w, Unity.Entities.Entity p) => new List<(int id, int n)>(WallBag);
    }
    public static class AIPlanner
    {
        public static readonly List<(EventRecord rec, bool force)> AddedEvents = new List<(EventRecord, bool)>();
        public static void AddEventRecord(EventRecord rec, bool force = false) => AddedEvents.Add((rec, force));
    }

    public static partial class AIBrain
    {
        private sealed class StepArea
        {
            public Func<bool> InCharge { get; set; }
            public Func<Unity.Entities.World, Unity.Entities.Entity, float, Preparation, AIObservation, List<AICandidate>, bool> PickSafe { get; set; }
        }
        public sealed class BrainState
        {
            public bool _needEmergency, _inCombat;
            public Preparation Preparation;
            public int ExecutionRevision, AskedExecutionRevision;
        }

        private static readonly StepArea[] _stepAreas = Array.Empty<StepArea>();
        public static BrainState S = new BrainState();
        public static GoalStub Goal = new GoalStub();
        public static string MbWho = "ai";
        private static bool _inCombat => S._inCombat;
        public static bool _issuePending, IdleInCharge, _needCall;
        public static int Revision = 1, _reqId;

        private const float DebtStaleBackoff = 10f;
        private static void RecordScriptDecision(float now, Preparation prepared, AIObservation o, List<AICandidate> cands) { _reqId++; }
        private static void ReadLiveDangerInput(Unity.Entities.World w, Unity.Entities.Entity p, out int hp, out int maxHp, out float hotLeft, out bool hasHealFood) { hp = 1; maxHp = 1; hotLeft = 0f; hasHealFood = false; }

        // Drive the idle gate and the debt pick on either side of the row build.
        public static bool SimulateIdleTick(Unity.Entities.World server, Unity.Entities.Entity player, float now)
        {
            UnityEngine.Time.realtimeSinceStartup = now;
            UnityEngine.Time.frameCount++;
            BindServerPlayer(server, player);
            bool running = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running;
            if (!running && !_needCall && DebtWorkReady()) _needCall = true;
            if (!_needCall) return false;
            if (IdleHold(running))
            {
                _needCall = false;
                S.AskedExecutionRevision = S.ExecutionRevision;
                return false;
            }
            var prep = new Preparation();
            S.Preparation = prep;
            var blocks = new List<string>();
            var cands = DigFillRows(server, player, blocks);
            var obs = new AIObservation { pos = AIWallData.BodyPos(server, player) };
            bool handledByScript = StepScriptPickSafe(server, player, now, prep, obs, cands);
            S.Preparation = null;
            return handledByScript;
        }

        public static void ResetAll()
        {
            _debtPicks.Clear();
            S = new BrainState();
            Goal = new GoalStub { kind = GoalKind.None };
            MbWho = "ai";
            AICombatChoices.On = false; _issuePending = false;
            IdleInCharge = false; _needCall = false;
            Revision = 1; _reqId = 0;
            UnityEngine.Time.realtimeSinceStartup = 1f;
            UnityEngine.Time.frameCount = 1;
            AIPlayerSpikeMod.WorldIdNow = "W1";
            AIPlayerSpikeMod.Logs.Clear();
            AIDigFillDebtBook.EnsureResult = true;
            PendingBaseWallBook.Count = 0;
            AITestControl.Held = false;
            AIBody.Current = null;
            AIWallData.BodyPosValue = float3.zero;
            AIWallData.WallsBack.Clear();
            AIWayLayer.InScopeValue = true;
            AIEdge.ProtectedValue = true;
            AIShare.WallBag.Clear();
            AIPlanner.AddedEvents.Clear();
            DigFillDebt.ClearAll();
            DigFillDebt.ClearDeferred();
            DigFillDebt.SyncWorld("W1");
        }
    }
}
