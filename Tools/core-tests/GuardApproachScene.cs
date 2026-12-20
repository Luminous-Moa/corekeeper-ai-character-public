// Minimal controllable game stand-ins for GuardApproachScene (runs verbatim production GuardApproach,
// GuardOnlyStep, EndGuardHelp, PendingBaseWallBook, and AIBrain.OnSkillEnded from srccut.g.cs).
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
            public bool Exists(Entity e) => e.Index >= 0;
            public bool HasBuffer<T>(Entity e) => typeof(T) == typeof(ContainedObjectsBuffer);
            public DynamicBufferStub<T> GetBuffer<T>(Entity e, bool ro = false) => (DynamicBufferStub<T>)(object)new DynamicBufferStub<ContainedObjectsBuffer>(Inventory);
            public bool HasComponent<T>(Entity e)
            {
                if (typeof(T) == typeof(EquippedObjectCD)) return HasEquipped;
                if (typeof(T) == typeof(AnimationOrientationCD)) return HasOrientation;
                return false;
            }
            public T GetComponentData<T>(Entity e)
            {
                if (typeof(T) == typeof(EquippedObjectCD)) return (T)(object)Equipped;
                if (typeof(T) == typeof(AnimationOrientationCD)) return (T)(object)Orientation;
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
    }

    public enum ObjectID { None = 0, CopperMiningPick = 3, TinSledge = 61, WallDirtBlock = 300, WallStoneBlock = 301, SlimeBlob = 3000, WoodDoor = 4770, TinSword = 8903 }
    public enum SkillStatus { Running, Done, Failed, Cancelled }
    public enum SkillEnd { None, Killed, NoPath, TargetGone }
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
        public static int HeldHotbarSlot(Unity.Entities.EntityManager em, Unity.Entities.Entity player) => HeldSlotValue;
        public static float2 DirTo(float3 from, float2 to) => math.normalizesafe(to - from.xz);
        public static void ReleaseSuppressOwnDoorTrack() => ReleaseSuppressCount++;
        public static void NoteEmittedPrimary(bool primaryHeld, uint serverTick, float now)
        {
            if (serverTick == 0 || !primaryHeld || PrimaryEmitTick == serverTick) return;
            PrimaryEmitTick = serverTick;
            PrimaryEmitSeq++;
            PrimaryEmitAt = now;
        }
        public static void Reset()
        {
            HeldSlotValue = 0; PrimaryEmitSeq = 0; PrimaryEmitTick = 0; PrimaryEmitAt = 0f; ReleaseSuppressCount = 0;
        }
    }

    public static class AIVision
    {
        public static bool CanSeeValue = true;
        public static bool CanSee(float3 a, float2 b) => CanSeeValue;
    }

    public static class AICombatSense
    {
        public sealed class KindInfo { public bool Boss; public bool Jump; public bool Charge; public bool Range; public bool Beam; public bool Mortar; public float RangeMax; public float Chase = 3f; public float Reach = 1.5f; }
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
            public float HitMeAt = -999f;
            public KindInfo Kind = new KindInfo();
        }
        public sealed class Reads
        {
            public float3 Me;
            public int Hp = 100;
            public int DotNow;
            public int DotPerTick;
            public float MySlow = 1f;
            public readonly CombatMeasure Measure = new CombatMeasure();
            public readonly List<Foe> Foes = new List<Foe>();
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

    public static class AITargetEnd
    {
        public static SkillEnd How(Unity.Entities.EntityManager em, Unity.Entities.Entity e, int hp, out string why) { why = ""; return SkillEnd.None; }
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
        }
    }

    public static class AIEdge
    {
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
        public static WallFactData WallFact(int2 t) => new WallFactData { Protected = ProtectedWall, IsDoorSide = DoorSideWall };
        public static DoorView DoorAt(Unity.Entities.World w, int2 t, float3 me) => LiveDoors.TryGetValue(t, out var d) ? d : null;
        public static EnemyReach ReachOf(Unity.Entities.World w, Unity.Entities.Entity p, int2 t, ObjectID id, Unity.Entities.Entity e) => default;
        public static MateTarget TargetsMate(Unity.Entities.World w, Unity.Entities.Entity e, Unity.Entities.Entity p) => MateResult;
        public static void NoteSharedEscape(int2 t, string who, bool refilled, string detail) => Escapes.Add((t, who, refilled, detail));
        public static void Reset()
        {
            ProtectedWall = false; DoorSideWall = false; BaseDoor = true; MateResult = MateTarget.Host;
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
        public static CombatRangedArm RangedAt(Unity.Entities.World w, Unity.Entities.Entity p, int slot) => default;
        public static bool IsArm(Unity.Entities.World w, Unity.Entities.Entity p, int slot, out bool broken, out string id)
        { broken = false; id = slot >= 0 ? "TinSword" : ""; return slot >= 0; }
        public static bool Spare(Unity.Entities.World w, Unity.Entities.Entity p, int notSlot) => false;
        public static int PickRangedQuiet(Unity.Entities.World w, Unity.Entities.Entity p, int skip) => -1;
    }

    public struct CombatGuardEval { public bool Allow; public bool UseRanged; public bool RangedKiteOnly; public GuardBreachPlan BreachPlan; }
    public struct CombatTakenStub { public int OneHit; public int Dot; }
    public struct CombatFactsStub { public bool Ok; public int HitsICanTake; public CombatTakenStub Taken; }

    public static class AICombatRules
    {
        public static Func<GuardBreachPlan> ReplanFactory;
        public static Func<(bool ok, CombatGuardEval ev)> ReplanEvalHook;
        public static CombatFactsStub FactsValue = new CombatFactsStub { Ok = true, HitsICanTake = 4 };
        public static bool EvaluateGuardHelp(
            Unity.Entities.World w, Unity.Entities.Entity p, Unity.Entities.Entity foe, ObjectID id, float3 pos, float dist,
            EnemyReach reach, float now, bool recoveryWait, out CombatGuardEval ev, bool recheckWhileGuarding)
        {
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
        public static CombatFactsStub Of(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Foe target, AICombatSense.Reads sense, CombatScriptState st, float now, int seenOverride = -1)
            => FactsValue;
        public static CombatCall Escape(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Foe target, AICombatSense.Reads sense, CombatScriptState st, float now, List<AICombatSense.Foe> others = null, Func<int, int> seen = null, bool overlapFatal = false, string overlapWhy = null, bool exitClosing = false, string exitClosingWhy = null, bool imminentHit = false)
            => CombatCall.None;
    }

    public static class AICombatChoices
    {
        public static bool On = true;
        public static int EndCalls;
        public static string LastEndWhy = "";
        public static void End(string why) { On = false; EndCalls++; LastEndWhy = why ?? ""; }
        public static void Reset() { On = true; EndCalls = 0; LastEndWhy = ""; }
    }

    public sealed class AIWalkStep
    {
        public int2 Target;
        public bool HoldsDoor;
        public int2? FailedDoorTile;
        public string FailReason = "";
        public int2? LastMustPassDoor;
        public readonly HashSet<int2> DoorsDone = new HashSet<int2>();
        public List<int2> LastBlockedDoors = new List<int2>();
        public int StartCalls, StopCalls, RetargetCalls;
        public WalkStatus NextStepStatus = WalkStatus.Moving;
        public BodyInput NextStepInput = new BodyInput { move = new float2(1f, 0f), slot = -1 };
        public Func<AIWalkStep, float, (WalkStatus, BodyInput)> StepHook;

        public void ConfigureDoorOptions(
            Func<int2, bool> skipCloseForTile = null,
            bool failOnUnopenedDoor = false,
            IEnumerable<int2> blockedDoors = null,
            int2? mustPassDoor = null)
        {
            LastMustPassDoor = mustPassDoor;
            LastBlockedDoors.Clear();
            if (blockedDoors != null) LastBlockedDoors.AddRange(blockedDoors);
        }
        public void Start(Unity.Entities.World w, Unity.Entities.Entity p, int2 dest, float tol, float now)
        {
            Target = dest; StartCalls++;
        }
        public void Retarget(Unity.Entities.World w, int2 dest, float now) { Target = dest; RetargetCalls++; }
        public void Stop() { StopCalls++; HoldsDoor = false; }
        public WalkStatus Step(Unity.Entities.World w, Unity.Entities.Entity p, float now, out BodyInput bi)
        {
            if (StepHook != null) { var r = StepHook(this, now); bi = r.Item2; return r.Item1; }
            bi = NextStepInput;
            if (NextStepStatus == WalkStatus.Arrived && LastMustPassDoor.HasValue && !DoorsDone.Contains(LastMustPassDoor.Value))
                return WalkStatus.Moving;
            return NextStepStatus;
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
    public static class AIBaseGuard { public static bool IsGuardThreat(MateTarget m, bool inView) => m != MateTarget.None && inView; }

    public sealed partial class CombatScriptSkill : AISkill
    {
        private readonly CombatScriptState _st;
        private GuardBreachPlan _guardPlan;
        private float _interimAt = -99f;
        private float _mEmptySince = -1f;
        private bool _shLastWeaponLost;
        internal bool HasLiveEnemyProjectile => false;
        internal bool LiveProjectileReadOk => true;
        private static bool CommitKind(AICombatSense.Foe f) => f != null && f.Kind != null && f.Kind.Charge && !f.Kind.Boss;
        private float _shKeepAt = -99f, _armAt = -99f, _shSwapAt = -99f, _shStretchAt = -1f, _swingLen = 0.4f;
        private int _shStretchShots;
        private readonly ManyMemory _mm = new ManyMemory();
        private readonly List<ManyThreat> _mT = new List<ManyThreat>();
        private readonly List<AICombatSense.Foe> _mF = new List<AICombatSense.Foe>();
        private readonly Dictionary<Unity.Entities.Entity, float> _mNotOnMe = new Dictionary<Unity.Entities.Entity, float>();
        private readonly List<object> _shots = new List<object>();
        public int EndSelfCalls;
        public int LeaveCalls;
        public int ManyEndCalls;
        public string LastEndWhy = "";
        public string LastManyEndWhy = "";
        public ManyKind NextManyKind = ManyKind.Guess;
        public IReadOnlyList<ManyThreat> ManyThreatList => _mT;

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

        private BodyInput Leave(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe t, string why, float now, bool health = false, bool fightOn = false, bool unwinnable = false, string unwinnableFoe = "")
        {
            LeaveCalls++;
            _st.FleeOrder = true;
            return BodyInput.Idle;
        }

        private ManyKind ManyKindOf(Unity.Entities.World w, AICombatSense.Foe f) => NextManyKind;
        private void ManyEnd(float now, string why) { ManyEndCalls++; LastManyEndWhy = why ?? ""; }
        private bool ManyAllOff(float now, CombatScriptParams P) => false;
        private void EnsureEngageClock(float now) { }
        private EatOut EatStep(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe t, float now) => default;
        private BodyInput HandleStuck(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe t, string why, float now, bool oneSided = false) => EndGuardHelp(why);
        private BodyInput HandleGuardApproachFail(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe t, string why, float now, bool allowAltDetour = true) => EndGuardHelp("동료 돕기 중단 — " + why);
        private void RecordCannotFleeAnswer(string answerText, string detailLog) { _st.Answers++; }
        private float RangedLeft(Unity.Entities.World w, Unity.Entities.Entity p, out uint start) { start = 0; return 0f; }
        private CombatGround GroundNow(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, float now) { var g = new CombatGround(7); g.Build(s.Me.x, s.Me.z, now, (x, y) => CombatGround.Open); return g; }
        private bool TryPassByBossDodge(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, EatOut eat, float now, out BodyInput outIn) { outIn = BodyInput.Idle; return false; }
        private string KeepWeapon(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Foe t, float now) => null;
        private string KeepRanged(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe t, float now) => null;
        private string KeepRanged(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Reads s, AICombatSense.Foe t, float now, out bool lost) { lost = false; return null; }
        private bool ToMelee(Unity.Entities.World w, Unity.Entities.Entity p, AICombatSense.Foe t, float now, string why) => true;
        private static string ResolveBossName(Unity.Entities.World w, Unity.Entities.Entity e, string fallback) => fallback ?? "Boss";
    }

    public static partial class AIBrain
    {
        private sealed class CombatScriptRun
        {
            public AISkill SuppressGuardEndSkill;
            public Unity.Entities.Entity Held = Unity.Entities.Entity.Null;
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
        public static bool CombatScriptIsThreat(Unity.Entities.Entity e) => false;
        public static int CombatScriptSeen(int idx) => 0;
        public static void CombatScriptClearGuardPlan() => ClearGuardPlanCalls++;
        public static void SyncCombatModeOff() => _inCombat = AICombatChoices.On;
        public static void CombatScriptWakeObserve() => WakeObserveCalls++;
        public static void CombatScriptSetHeld(Unity.Entities.Entity e)
        {
            if (ActiveCombatState != null) ActiveCombatState.HeldId = e.Index;
            if (_cbRuns.TryGetValue(AIAgent.Cur?.Id ?? "", out var r)) r.Held = e;
        }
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
            AIVision.CanSeeValue = true;
            AIAgent.All.Clear();
            var a = new AIAgent { Id = "ai", SwingSeq = 0 };
            AIAgent.All.Add(a);
            AIAgent.Cur = a;
            _cbRuns[a.Id] = new CombatScriptRun();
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
        public static List<CombatArm> Arms = new List<CombatArm>();
        public static int RangedSlot = -1;
        public static readonly Dictionary<int, int> SlotGearLevels = new Dictionary<int, int>();
        public static bool HasPick = true;
        public static int EstMiningDmg = 50;
        public static CombatDealtIn ReductionOf(Unity.Entities.World w, AICombatSense.Foe f) => default;
        public static List<CombatArm> Read(Unity.Entities.World w, Unity.Entities.Entity p, object unused) => Arms;
        public static int PickRangedQuiet(Unity.Entities.World w, Unity.Entities.Entity p, int skip) => RangedSlot;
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
