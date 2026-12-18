using System;
using System.Collections.Generic;
using global::Unity.Mathematics;

namespace FollowScene
{
    namespace Unity.Transforms
    {
        public struct LocalTransform { public float3 Position; }
    }

    namespace Unity.Entities
    {
        public struct Entity { public int Index; }

        public sealed class EntityManager
        {
            private readonly Dictionary<int, Transforms.LocalTransform> _pos = new Dictionary<int, Transforms.LocalTransform>();
            public void SetPos(Entity e, float3 p) => _pos[e.Index] = new Transforms.LocalTransform { Position = p };
            public void Remove(Entity e) => _pos.Remove(e.Index);
            public void Clear() => _pos.Clear();
            public bool Exists(Entity e) => _pos.ContainsKey(e.Index);
            public bool HasComponent<T>(Entity e) => typeof(T) == typeof(Transforms.LocalTransform) && _pos.ContainsKey(e.Index);
            public T GetComponentData<T>(Entity e) => (T)(object)_pos[e.Index];
        }

        public sealed class World
        {
            public readonly EntityManager EntityManager = new EntityManager();
        }
    }

    namespace UnityEngine
    {
        public static class Time
        {
            public static float realtimeSinceStartup;
            public static int frameCount;
        }
    }

    public sealed class AIWalkStep
    {
        public string FailReason = "";
        public SkillEnd FailCode;
        public NavFail NavFail;
        public NoWayFacts NoWay;
        public WalkFailWords Words(string lead, string tail = "", string leadShape = null, string tailShape = null, string leadTarget = null, string tailTarget = null)
            => WalkFailWords.Of(lead, FailReason, NoWay?.KeyWords, NoWay?.VisibleHead, tail, NavFail, NoWay, leadShape, FailReason, NoWay?.KeyWords, tailShape, leadTarget ?? tailTarget);
    }

    public sealed class AIGoal { public GoalKind kind = GoalKind.Follow; public string Text = "follow"; public GoalRefFact Ref => new GoalRefFact(kind, "", false, "", 0, -1, -1, -1, -1, null, false, "", "", "", false); }
    public static class AIGoals { public static int GoalRevision = 1; public static AIGoal Goal = new AIGoal(); }
    public sealed class AIAgent { public string Id = "test"; public static AIAgent Cur = new AIAgent(); }

    public static class AIBrain
    {
        public const float ExecutionReviewSeconds = 2f;
        public static AIGoal Goal => AIGoals.Goal;
        public static bool GatherScriptGoal;
        public static bool DestApproachWalkOnly;
        public static bool DestApproachWalkOnlyForBody;
        public static void ObserveExecution(string reason, AISkill source = null, bool notifyUpper = false, string upperReason = null, bool lowerOnly = false, bool isLifeResult = false, string obsKey = null) { }
    }

    public static class AIBody
    {
        public static float3 Position;
        public static float3 Pos(Unity.Entities.World w, Unity.Entities.Entity p) => Position;
        public static int2 TileOf(float3 p) => new int2((int)Math.Round(p.x), (int)Math.Round(p.z));
    }

    public static class AIEdge
    {
        public static int2 StandTile(Unity.Entities.World w, float3 p) => AIBody.TileOf(p);
    }

    public static class AIVision
    {
        public static bool? CanSeeOverride;
        public static bool CanSee(float3 a, float2 b) => CanSeeOverride ?? true;
    }

    public static class AITravel
    {
        public static readonly HashSet<int2> Walkable = new HashSet<int2>();
        public static int ObservedCount;
        public static int MapRev;
        public static int ObserveCalls;
        public static void ObserveView(Unity.Entities.World w, Unity.Entities.Entity p, bool force = false) { ObserveCalls++; }
        public static bool KnownWalkable(int2 p) => Walkable.Contains(p);
    }

    public static class AIObjects
    {
        public static readonly HashSet<int2> Blocked = new HashSet<int2>();
        public static HashSet<int2> BlockedInView(Unity.Entities.World w, Unity.Entities.Entity p, out int ignored)
        {
            ignored = 0;
            return new HashSet<int2>(Blocked);
        }
    }

    public static class AIWayLayer
    {
        public static class Memory
        {
            public static AIWayMemory Current;
            public static AIWayMemory Of() => Current;
        }
    }

    // Controllable TunnelSkill stand-in backed by real DigFillWalk so production FollowSkill.Tick runs verbatim.
    public class TunnelSkill : AISkill
    {
        public static int FastStartCount;
        public static int TunnelStartCount;
        public static Func<TunnelSkill, bool> OnFastStart;
        public static Func<TunnelSkill, float, BodyInput> OnFastTick;
        public static Func<TunnelSkill, bool> OnTunnelStart;
        public static Func<TunnelSkill, float, BodyInput> OnTunnelTick;
        public static Func<TunnelSkill, int2, bool> OnRetarget;
        public static TunnelSkill LastCreated;

        public readonly int2 TargetTile;
        public readonly bool AllowBlockedTarget;
        public readonly bool WithNavTail;
        public readonly DigFillWalk DigFill = new DigFillWalk();
        public bool ChildMiningFill;
        public bool TestHoldsDoor;
        public bool NoExplosive;
        public bool NoNewDig { get; private set; }
        public bool WalkOnly;
        public int TestWallsMined;
        public int TestCrossFilled;

        public void HaltNewDig(Unity.Entities.World server) { NoNewDig = true; }

        public bool IsFastWalk { get; }
        public override bool IsWalkSkill => true;
        public override bool HoldsDoor => TestHoldsDoor;
        public bool FillPending => DigFill.Pending(ChildMiningFill);
        public bool FillPendingDug => DigFill.Pending(false);
        internal int WallsMined => TestWallsMined;
        internal int CrossFilled => TestCrossFilled;

        public static void ResetHooks()
        {
            FastStartCount = 0;
            TunnelStartCount = 0;
            OnFastStart = null;
            OnFastTick = null;
            OnTunnelStart = null;
            OnTunnelTick = null;
            OnRetarget = null;
            LastCreated = null;
        }

        public TunnelSkill(int2 target, bool targetIsWall, bool openIsEnough, string what)
        {
            Name = "파들어가기";
            Key = $"dig:{target.x},{target.y}";
            TargetTile = target;
            LastCreated = this;
        }

        private TunnelSkill(int2 target, string what, float tolerance, bool allowBlockedTarget, bool withNavTail)
        {
            Name = "걷기";
            Key = $"goto:{target.x},{target.y}";
            TargetTile = target;
            IsFastWalk = true;
            AllowBlockedTarget = allowBlockedTarget;
            WithNavTail = withNavTail;
            LastCreated = this;
        }

        public static TunnelSkill FastWalk(int2 target, string what, float tolerance = AIFarDest.OldTolerance, bool allowBlockedTarget = false, bool withNavTail = true)
            => new TunnelSkill(target, what, tolerance, allowBlockedTarget, withNavTail);

        public bool Retarget(Unity.Entities.World server, int2 target, float now)
            => OnRetarget != null && OnRetarget(this, target);

        public void SetFailed(string reason, SkillEnd end, WalkFailWords walk = null, WalkStop stop = WalkStop.None, WalkStopFacts stopFacts = null)
        {
            Status = SkillStatus.Failed;
            Reason = reason;
            End = end;
            Walk = walk;
            Stop = stop;
            StopFacts = stopFacts;
        }

        public override bool Start(Unity.Entities.World server, Unity.Entities.Entity player, float now)
        {
            if (IsFastWalk)
            {
                FastStartCount++;
                if (!AllowBlockedTarget && !AITravel.KnownWalkable(TargetTile))
                {
                    Status = SkillStatus.Failed;
                    Reason = "목표 칸이 현재 걸을 수 없는 곳";
                    End = SkillEnd.None;
                    Walk = null;
                    return false;
                }
                return OnFastStart != null ? OnFastStart(this) : true;
            }
            TunnelStartCount++;
            return OnTunnelStart != null ? OnTunnelStart(this) : true;
        }

        public override BodyInput Tick(Unity.Entities.World server, Unity.Entities.Entity player, float now)
        {
            if (IsFastWalk) return OnFastTick != null ? OnFastTick(this, now) : BodyInput.Idle;
            return OnTunnelTick != null ? OnTunnelTick(this, now) : BodyInput.Idle;
        }
    }

    public static class FollowTickTests
    {
        static readonly Unity.Entities.World World = new Unity.Entities.World();
        static readonly Unity.Entities.Entity Player = new Unity.Entities.Entity { Index = 1 };
        static readonly Unity.Entities.Entity Host = new Unity.Entities.Entity { Index = 2 };

        static void ResetScene(float3 mePos, float3 hostPos)
        {
            World.EntityManager.Clear();
            World.EntityManager.SetPos(Host, hostPos);
            AIBody.Position = mePos;
            AIVision.CanSeeOverride = null;
            AITravel.Walkable.Clear();
            AITravel.ObservedCount = 10;
            AITravel.MapRev = 1;
            AITravel.ObserveCalls = 0;
            AIObjects.Blocked.Clear();
            AIWayLayer.Memory.Current = null;
            AIBrain.GatherScriptGoal = false;
            AIGoals.Goal.kind = GoalKind.Follow;
            AIBrain.DestApproachWalkOnly = false;
            AIBrain.DestApproachWalkOnlyForBody = false;
            UnityEngine.Time.realtimeSinceStartup = 0f;
            UnityEngine.Time.frameCount = 1;
            TunnelSkill.ResetHooks();
        }

        static void OpenBox(int x0, int y0, int x1, int y1)
        {
            for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                    AITravel.Walkable.Add(new int2(x, y));
        }

        static WalkEnd EndOf(AISkill s) => new WalkEnd
            {
                RunKey = s.Key ?? "",
                ChoiceKey = s.Key ?? "",
                Status = s.Status == SkillStatus.Done ? WalkEndStatus.Done : s.Status == SkillStatus.Failed ? WalkEndStatus.Failed : WalkEndStatus.Cancelled,
                End = s.End,
                Stop = s.Stop,
                StopFacts = s.StopFacts,
                NavFail = s.Walk != null && s.Walk.Owns(s.Reason) ? s.Walk.NavFail : NavFail.None,
                NoWay = s.Walk != null && s.Walk.Owns(s.Reason) ? s.Walk.NoWay : null,
                Reason = s.Reason ?? "",
                FailKey = s.FailKey ?? "",
                FailHead = s.FailHead ?? "",
                At = (0, 0),
                AtKnown = true
            };

        static (WayReason why, bool noWayEnd, bool wayLost, int count) ClassifyAndRecord(AIWayMemory mem, WayMemoryTests.Me me, AISkill s)
        {
            var e = EndOf(s);
            bool isWalk = (s.Walk != null && s.Walk.Owns(s.Reason)) || s.IsWalkSkill;
            var why = WayNotes.OfEnd(e, isWalk, notWalk: false, blastHeld: false);
            var ev = WayNotes.EndEvidence(e);
            int count = 0;
            if (why != WayReason.None)
            {
                var place = WayNotes.PlaceOfEnd(e, why == WayReason.ActFailed);
                var rec = mem.Note(place, why, WayNotes.Shape(e.FailKey), ev, WayNotes.ActOther, "실패: " + e.Reason, me.Now, me.Unix);
                count = rec?.Count ?? 0;
            }
            bool wayLost = mem.LastByKey(s.Key, r => r.Ev.NoWayEnd, me) != null;
            return (why, ev.NoWayEnd, wayLost, count);
        }

        static FollowSkill StartFollow(float now, bool offScreen = false)
        {
            var f = new FollowSkill(Host, "Luminous", offScreen: offScreen);
            f.StartTime = now;
            f.StartPos = AIBody.Position;
            if (!f.Start(World, Player, now)) throw new Exception("FollowSkill.Start failed unexpectedly: " + f.Reason);
            return f;
        }

        static void StepTick(FollowSkill f, float now)
        {
            UnityEngine.Time.realtimeSinceStartup = now;
            UnityEngine.Time.frameCount++;
            f.Tick(World, Player, now);
        }

        public static void Run()
        {
            TestN1_StationarySideStepAndMultiTickApproach();
            TestN2_PlacedWallMiningVsDugRefillHolding();
            TestN3_N8_ClearedTripStopAnd30sVs4sWording();
            TestW3b5_ProductionTickScenes();
            TestW3b6_ProductionMemoryClassificationAndRetry();
            TestR7_RecheckSkipsSameBlockedAim();
            TestN6_RealPickupAndGotoCallersRejectBlocked();
            TestFarNoDigStartAnd49To51Abort();
            TestW5a_WalkOnlyForBodyGuardsFollowChild();
            TestLethalFledDangerStopsFollowImmediately();
        }

        // Sideways step then stationary while host orbits must not unlock grace; genuine multi-tick 0.2x3 approach unlocks.
        static void TestN1_StationarySideStepAndMultiTickApproach()
        {
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 12, 12);
            TunnelSkill.OnFastTick = (c, t) => { c.SetFailed("길 없음", SkillEnd.NoPath, WalkFailWords.Of("", "길 없음", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            TunnelSkill.OnTunnelTick = (c, t) => { c.SetFailed("벽 막힘", SkillEnd.NoPath, WalkFailWords.Of("", "벽 막힘", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };

            var f = StartFollow(0f);
            // Tick 0: FastWalk starts and fails on Tick -> TryTunnel.
            StepTick(f, 0f);
            // Tick 0.1: Tunnel starts and fails on Tick -> enters WaitingNoWay at t=0.1.
            StepTick(f, 0.1f);
            // Tick 0.5: AI moves sideways 2 tiles (perpendicular to host at (10,0)) then stays stationary.
            AIBody.Position = new float3(0, 0, 2);
            StepTick(f, 0.5f);

            // Host moves north so the old displacement (0,2) would project positively onto the new host direction if ref-pos were used.
            var hostMoves = new[] { new float3(0, 0, 10), new float3(0, 0, 8), new float3(2, 0, 10), new float3(0, 0, 7), new float3(0, 0, 9), new float3(1, 0, 8), new float3(0, 0, 10), new float3(0, 0, 8) };
            int endedCount = 0;
            float endedAt = -1f;
            for (int i = 0; i < hostMoves.Length; i++)
            {
                float t = 1.0f + i * 0.5f;
                World.EntityManager.SetPos(Host, hostMoves[i]);
                if (f.Status == SkillStatus.Running)
                {
                    StepTick(f, t);
                    if (f.Status != SkillStatus.Running) { endedCount++; endedAt = t; }
                }
            }

            var mem = new AIWayMemory();
            var me = new WayMemoryTests.Me { T = 10f };
            var cls = ClassifyAndRecord(mem, me, f);
            bool sideStopOk = endedCount == 1
                && endedAt >= 4.0f && endedAt <= 4.5f
                && f.Status == SkillStatus.Failed && f.End == SkillEnd.NoPath
                && f.Walk != null && f.Walk.Owns(f.Reason)
                && f.Reason.Contains("4초간 다가가지 못함")
                && cls.why == WayReason.Failed && cls.noWayEnd && cls.wayLost && cls.count == 1;

            // Multi-tick genuine approach: 0.2 tiles x 3 toward host unlocks grace and prevents 4s expiration.
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 12, 2);
            TunnelSkill.OnFastTick = (c, t) => { c.SetFailed("길 없음", SkillEnd.NoPath, WalkFailWords.Of("", "길 없음", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            TunnelSkill.OnTunnelTick = (c, t) => { c.SetFailed("벽 막힘", SkillEnd.NoPath, WalkFailWords.Of("", "벽 막힘", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };

            var f2 = StartFollow(0f);
            StepTick(f2, 0f);
            StepTick(f2, 0.1f); // WaitingNoWay starts at t=0.1
            // Now let FastWalk stay running once unlocked.
            TunnelSkill.OnFastTick = (c, t) => BodyInput.Idle;
            AIBody.Position = new float3(0.2f, 0, 0); StepTick(f2, 1.0f);
            AIBody.Position = new float3(0.4f, 0, 0); StepTick(f2, 2.0f);
            AIBody.Position = new float3(0.6f, 0, 0); StepTick(f2, 3.0f); // cumulative 0.6 >= 0.5 unlocks grace
            StepTick(f2, 4.5f); // past original 4.1s deadline -> still Running!
            bool multiTickUnlockOk = f2.Status == SkillStatus.Running;

            Program.Check(sideStopOk && multiTickUnlockOk,
                $"W3B-N1/N4. Production FollowSkill.Tick stationary sideways step never resets grace (ended={endedCount} at={endedAt:F1} why={cls.why} lost={cls.wayLost}), multi-tick 0.2x3 unlocks ({multiTickUnlockOk})");
        }

        // Unbroken placed wall being mined (FillPending=true, FillPendingDug=false) must NOT hold arrival/4s/30s; dug refill (FillPendingDug=true) MUST hold.
        static void TestN2_PlacedWallMiningVsDugRefillHolding()
        {
            // Subcase A: mining an unbroken placed wall -> 4s grace expires finitely.
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 12, 2);
            TunnelSkill.OnFastTick = (c, t) => { c.SetFailed("길 없음", SkillEnd.NoPath, WalkFailWords.Of("", "길 없음", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            bool firstTunnel = true;
            TunnelSkill.OnTunnelStart = c =>
            {
                if (!firstTunnel)
                {
                    c.DigFill.FillOn = true;
                    c.DigFill.FillMode = true;
                    c.ChildMiningFill = true; // mining unbroken placed wall: FillPending=true, FillPendingDug=false
                }
                return true;
            };
            TunnelSkill.OnTunnelTick = (c, t) =>
            {
                if (firstTunnel)
                {
                    firstTunnel = false;
                    c.SetFailed("막힘", SkillEnd.NoPath, WalkFailWords.Of("", "막힘", null, null, "", NavFail.NoWay));
                }
                return BodyInput.Idle;
            };

            var fMine4s = StartFollow(0f);
            StepTick(fMine4s, 0f);   // Fast fails -> TryTunnel
            StepTick(fMine4s, 0.1f); // 1st Tunnel fails -> WaitingNoWay at t=0.1
            World.EntityManager.SetPos(Host, new float3(11, 0, 0)); // new aim for 1s recheck
            StepTick(fMine4s, 1.2f); // recheck -> Fast fails -> TryTunnel
            StepTick(fMine4s, 1.3f); // 2nd Tunnel starts and mines unbroken placed wall (FillPending=true, FillPendingDug=false)
            bool miningFlagsOk = TunnelSkill.LastCreated != null && TunnelSkill.LastCreated.FillPending && !TunnelSkill.LastCreated.FillPendingDug;
            StepTick(fMine4s, 4.2f); // 4s grace expires while mining unbroken wall
            bool mine4sEnded = fMine4s.Status == SkillStatus.Failed && fMine4s.End == SkillEnd.NoPath;

            // Subcase B: mining an unbroken placed wall with no grace -> 30s limit terminates finitely (no infinite stall).
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 12, 2);
            TunnelSkill.OnFastStart = c => false;
            TunnelSkill.OnTunnelStart = c =>
            {
                c.DigFill.FillOn = true;
                c.DigFill.FillMode = true;
                c.ChildMiningFill = true;
                return true;
            };
            var fMine30s = StartFollow(0f);
            StepTick(fMine30s, 0.1f); // Fast start fails -> Tunnel starts mining unbroken placed wall
            StepTick(fMine30s, 30.5f); // 30s limit terminates finitely
            bool mine30sEnded = fMine30s.Status == SkillStatus.Failed && fMine30s.End == SkillEnd.NoPath && fMine30s.Reason.Contains("30초 동안 다가가지 못함");

            // Subcase C: already-dug placed-wall cell waiting to be refilled (FillPendingDug=true) holds arrival, 3s off-screen, 4s, and 30s until refill finishes.
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 12, 2);
            TunnelSkill.OnFastStart = c => false;
            TunnelSkill.OnTunnelStart = c =>
            {
                c.DigFill.FillOn = true;
                c.DigFill.FillMode = true;
                c.DigFill.Dug.Add(new DigFillCell { X = 1, Y = 0, Placed = true });
                return true;
            };
            var fDug = StartFollow(0f);
            StepTick(fDug, 0.1f);
            bool dugFlagsOk = TunnelSkill.LastCreated != null && TunnelSkill.LastCreated.FillPendingDug;
            World.EntityManager.SetPos(Host, new float3(1.5f, 0, 0)); // within 2.5 tiles
            StepTick(fDug, 30.5f); // past 30s AND within 2.5 tiles -> still held while dug cell is open
            bool heldWhileDug = fDug.Status == SkillStatus.Running;
            TunnelSkill.LastCreated.DigFill.Dug.Clear(); // refill completed
            StepTick(fDug, 30.6f); // immediately completes arrival
            bool endedAfterFill = fDug.Status == SkillStatus.Done;

            Program.Check(miningFlagsOk && mine4sEnded && mine30sEnded && dugFlagsOk && heldWhileDug && endedAfterFill,
                $"W3B-N2/N4. Production FollowSkill.Tick Holding uses FillPendingDug (mineFlags={miningFlagsOk} mine4s={mine4sEnded} mine30s={mine30sEnded} dugFlags={dugFlagsOk} held={heldWhileDug} afterFill={endedAfterFill})");
        }

        // TripStop on target A -> real approach clears saved failure -> independent 30s cap on target B has no stale A evidence and uses 30s wording.
        static void TestN3_N8_ClearedTripStopAnd30sVs4sWording()
        {
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 20, 2);
            var factsA = new WalkStopFacts { Kind = WalkStop.TripNoGain, Best = 10, Legs = 4 };
            bool failFastOnce = true;
            TunnelSkill.OnFastTick = (c, t) =>
            {
                if (failFastOnce)
                {
                    failFastOnce = false;
                    c.SetFailed("길 없음", SkillEnd.NoPath, WalkFailWords.Of("", "길 없음", null, null, "", NavFail.NoWay));
                }
                return BodyInput.Idle;
            };
            bool failTripOnce = true;
            TunnelSkill.OnTunnelTick = (c, t) =>
            {
                if (failTripOnce)
                {
                    failTripOnce = false;
                    c.SetFailed("목표 A 먼 길 멈춤", SkillEnd.None, WalkFailWords.Of("", "목표 A 먼 길 멈춤", null, null), WalkStop.TripNoGain, factsA);
                }
                return BodyInput.Idle;
            };

            var f = StartFollow(0f);
            StepTick(f, 0f);   // Fast fails -> TryTunnel
            StepTick(f, 0.1f); // Tunnel fails with TripStop on target A -> WaitingNoWay (saves A's Stop/StopFacts/Reason)

            // AI makes genuine 0.6-tile approach -> unlocks grace and clears saved failure.
            AIBody.Position = new float3(0.6f, 0, 0);
            StepTick(f, 2.0f); // FastWalk restarts and stays running
            // Host moves to target B; AI does not move further until 30.5s.
            World.EntityManager.SetPos(Host, new float3(15, 0, 0));
            StepTick(f, 30.5f);

            var mem = new AIWayMemory();
            var me = new WayMemoryTests.Me { T = 30.5f };
            var cls = ClassifyAndRecord(mem, me, f);
            bool clearedOk = f.Status == SkillStatus.Failed
                && f.End == SkillEnd.NoPath
                && f.Stop == WalkStop.None
                && f.StopFacts == null
                && !f.Reason.Contains("목표 A")
                && f.Reason.Contains("30초 동안 다가가지 못함")
                && !f.Reason.Contains("4초간 다가가지 못함")
                && f.Walk != null && f.Walk.Owns(f.Reason)
                && cls.why == WayReason.Failed && cls.noWayEnd && cls.wayLost && cls.count == 1;

            // Contrast: same-grace 1s recheck (without unlocking) preserves TripStop Stop/StopFacts at 4s expiration and uses 4s wording.
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 20, 2);
            TunnelSkill.OnFastTick = (c, t) => { c.SetFailed("길 없음", SkillEnd.NoPath, WalkFailWords.Of("", "길 없음", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            TunnelSkill.OnTunnelTick = (c, t) => { c.SetFailed("목표 A 먼 길 멈춤", SkillEnd.None, WalkFailWords.Of("", "목표 A 먼 길 멈춤", null, null), WalkStop.TripNoGain, factsA); return BodyInput.Idle; };
            var fKeep = StartFollow(0f);
            StepTick(fKeep, 0f);   // Fast fails
            StepTick(fKeep, 0.1f); // Tunnel TripStop -> WaitingNoWay
            StepTick(fKeep, 1.5f); // 1s recheck without progress
            StepTick(fKeep, 4.2f); // 4s expiration preserves TripStop
            bool preservedOk = fKeep.Status == SkillStatus.Failed
                && fKeep.End == SkillEnd.NoPath
                && fKeep.Stop == WalkStop.TripNoGain
                && ReferenceEquals(fKeep.StopFacts, factsA)
                && fKeep.Reason.Contains("목표 A 먼 길 멈춤")
                && fKeep.Reason.Contains("4초간 다가가지 못함")
                && !fKeep.Reason.Contains("30초 동안 다가가지 못함")
                && fKeep.Walk != null && fKeep.Walk.Owns(fKeep.Reason);

            Program.Check(clearedOk && preservedOk,
                $"W3B-N3/N8/N4. Cleared TripStop never leaks into independent 30s cap ({clearedOk}), same-grace recheck preserves TripStop with 4s wording ({preservedOk})");
        }

        // Runs the four follow grace/cap scenes through production FollowSkill.Tick.
        static void TestW3b5_ProductionTickScenes()
        {
            // Scene 1: AI stationary while host shuttles -> expires once at 4s.
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 12, 2);
            TunnelSkill.OnFastTick = (c, t) => { c.SetFailed("길 없음", SkillEnd.NoPath, WalkFailWords.Of("", "길 없음", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            TunnelSkill.OnTunnelTick = (c, t) => { c.SetFailed("막힘", SkillEnd.NoPath, WalkFailWords.Of("", "막힘", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            var f1 = StartFollow(0f);
            StepTick(f1, 0f);
            StepTick(f1, 0.1f);
            int exp1 = 0;
            float[] hostX = { 6f, 3.5f, 8f, 3f, 9f, 4f, 7f, 3.2f, 6f };
            for (int i = 0; i < hostX.Length; i++)
            {
                float t = 0.6f + i * 0.5f;
                World.EntityManager.SetPos(Host, new float3(hostX[i], 0, 0));
                if (f1.Status == SkillStatus.Running)
                {
                    StepTick(f1, t);
                    if (f1.Status != SkillStatus.Running) exp1++;
                }
            }
            bool s1 = exp1 == 1 && f1.Status == SkillStatus.Failed && f1.End == SkillEnd.NoPath;

            // Scene 2: 2s no approach -> AI moves 0.6 toward host -> unlocks -> re-enters no-way -> not expired at +2s -> expires once at +4s.
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 12, 2);
            TunnelSkill.OnFastTick = (c, t) => { c.SetFailed("길 없음", SkillEnd.NoPath, WalkFailWords.Of("", "길 없음", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            TunnelSkill.OnTunnelTick = (c, t) => { c.SetFailed("막힘", SkillEnd.NoPath, WalkFailWords.Of("", "막힘", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            var f2 = StartFollow(0f);
            StepTick(f2, 0f);
            StepTick(f2, 0.1f); // WaitingNoWay at t=0.1
            StepTick(f2, 2.0f); // 1.9s -> still Running
            bool s2Before = f2.Status == SkillStatus.Running;
            AIBody.Position = new float3(0.6f, 0, 0);
            StepTick(f2, 2.2f); // unlocks -> Mode=Fast -> Fast fails -> TryTunnel
            StepTick(f2, 2.3f); // Tunnel fails -> re-enters WaitingNoWay at t=2.3
            StepTick(f2, 4.5f); // +2.2s after re-enter -> still Running
            bool s2Mid = f2.Status == SkillStatus.Running;
            StepTick(f2, 6.4f); // +4.1s after re-enter -> expires once
            bool s2 = s2Before && s2Mid && f2.Status == SkillStatus.Failed && f2.End == SkillEnd.NoPath;

            // Scene 3: Async planning running (Tunnel child still Running during 1s recheck) when 4s elapses -> expires at 4s once.
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 14, 2);
            TunnelSkill.OnFastTick = (c, t) => { c.SetFailed("길 없음", SkillEnd.NoPath, WalkFailWords.Of("", "길 없음", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            bool firstFail = true;
            TunnelSkill.OnTunnelTick = (c, t) =>
            {
                if (firstFail)
                {
                    firstFail = false;
                    c.SetFailed("계획 없음", SkillEnd.NoPath, WalkFailWords.Of("", "계획 없음", null, null, "", NavFail.NoWay));
                }
                return BodyInput.Idle; // 2nd Tunnel stays Running (simulating async BodyPlan ticket in flight)
            };
            var f3 = StartFollow(10f);
            StepTick(f3, 10f);
            StepTick(f3, 10.1f); // WaitingNoWay at t=10.1
            World.EntityManager.SetPos(Host, new float3(12, 0, 0));
            StepTick(f3, 11.2f); // recheck -> Fast fails -> TryTunnel
            StepTick(f3, 11.3f); // 2nd Tunnel stays Running
            StepTick(f3, 13.9f);
            bool s3Before = f3.Status == SkillStatus.Running;
            StepTick(f3, 14.2f); // 4.1s since 10.1 -> expires even while 2nd Tunnel child is Running
            bool s3 = s3Before && f3.Status == SkillStatus.Failed && f3.End == SkillEnd.NoPath;

            // Scene 4: Early 1-tile move then blocked; host alone approaches before 30s -> Failed/NoPath.
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 12, 2);
            TunnelSkill.OnFastTick = (c, t) => BodyInput.Idle;
            var f4 = StartFollow(0f);
            StepTick(f4, 0f);
            AIBody.Position = new float3(1.0f, 0, 0);
            StepTick(f4, 1.0f); // early 1-tile move
            World.EntityManager.SetPos(Host, new float3(4.0f, 0, 0)); // host alone moves closer at 29.5s (still > 2.5)
            StepTick(f4, 29.5f);
            bool s4Before = f4.Status == SkillStatus.Running;
            StepTick(f4, 30.2f);
            bool s4 = s4Before && f4.Status == SkillStatus.Failed && f4.End == SkillEnd.NoPath
                && f4.Reason.Contains("30초 동안 다가가지 못함");

            Program.Check(s1 && s2 && s3 && s4,
                $"W3B-5/N4. Production FollowSkill.Tick scenes (shuttle={s1} unlockReenter={s2} asyncInFlight={s3} limit30HostOnly={s4})");
        }

        // Runs failure memory classification and movement retry against actual FollowSkill.Tick terminal outputs.
        static void TestW3b6_ProductionMemoryClassificationAndRetry()
        {
            var me = new WayMemoryTests.Me { T = 10f };

            // Case 1a: Host gone during grace -> ActFailed, NoWayEnd=false, WayLost=false.
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 12, 2);
            TunnelSkill.OnFastTick = (c, t) => { c.SetFailed("길 없음", SkillEnd.NoPath, WalkFailWords.Of("", "길 없음", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            TunnelSkill.OnTunnelTick = (c, t) => { c.SetFailed("막힘", SkillEnd.NoPath, WalkFailWords.Of("", "막힘", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            var fGone = StartFollow(0f);
            StepTick(fGone, 0f); StepTick(fGone, 0.1f);
            World.EntityManager.Remove(Host);
            StepTick(fGone, 1.0f);
            var mem1a = new AIWayMemory();
            var rGone = ClassifyAndRecord(mem1a, me, fGone);
            bool goneOk = fGone.Status == SkillStatus.Failed && fGone.End == SkillEnd.None && fGone.Walk == null
                && rGone.why == WayReason.ActFailed && !rGone.noWayEnd && !rGone.wayLost;

            // Case 1b: Teammate 3s off-screen during grace -> ActFailed, NoWayEnd=false, WayLost=false.
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 12, 2);
            TunnelSkill.OnFastTick = (c, t) => { c.SetFailed("길 없음", SkillEnd.NoPath, WalkFailWords.Of("", "길 없음", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            TunnelSkill.OnTunnelTick = (c, t) => { c.SetFailed("막힘", SkillEnd.NoPath, WalkFailWords.Of("", "막힘", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            var fOff = StartFollow(0f, offScreen: false);
            StepTick(fOff, 0f); StepTick(fOff, 0.1f);
            AIVision.CanSeeOverride = false;
            StepTick(fOff, 3.2f);
            var mem1b = new AIWayMemory();
            var rOff = ClassifyAndRecord(mem1b, me, fOff);
            bool offOk = fOff.Status == SkillStatus.Failed && fOff.End == SkillEnd.None && fOff.Walk == null
                && rOff.why == WayReason.ActFailed && !rOff.noWayEnd && !rOff.wayLost;

            // Case 2: Pure non-walk failure (pickaxe short) -> immediate Failed, End=None, Walk=null -> ActFailed, NoWayEnd=false.
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 12, 2);
            TunnelSkill.OnFastTick = (c, t) => { c.SetFailed("길 없음", SkillEnd.NoPath, WalkFailWords.Of("", "길 없음", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            TunnelSkill.OnTunnelTick = (c, t) => { c.SetFailed("곡괭이 부족", SkillEnd.None, walk: null); return BodyInput.Idle; };
            var fNonWalk = StartFollow(0f);
            StepTick(fNonWalk, 0f); StepTick(fNonWalk, 0.1f);
            var mem2 = new AIWayMemory();
            var rNonWalk = ClassifyAndRecord(mem2, me, fNonWalk);
            bool nonWalkOk = fNonWalk.Status == SkillStatus.Failed && fNonWalk.End == SkillEnd.None && fNonWalk.Walk == null
                && rNonWalk.why == WayReason.ActFailed && !rNonWalk.noWayEnd && !rNonWalk.wayLost;

            // Case 3a: NoPath expiration with child WalkFailWords -> Failed, NoWayEnd=true, WayLost=true, Owns=true, count=1.
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 12, 2);
            var nw = new NoWayFacts { Start = (0, 0), Goal = (10, 0), Closest = (2, 0) };
            nw.Blocks.Add((NoWayBlock.Water, "", "보이는 물", new List<(int, int)> { (3, 0) }));
            var childWords = WalkFailWords.Of("", nw.Reason("길 없음"), nw.KeyWords, nw.VisibleHead, " (길찾기 mod-astar)", NavFail.NoWay, nw);
            TunnelSkill.OnFastTick = (c, t) => { c.SetFailed("길 없음", SkillEnd.NoPath, WalkFailWords.Of("", "길 없음", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            TunnelSkill.OnTunnelTick = (c, t) => { c.SetFailed(childWords.Reason, SkillEnd.NoPath, childWords); return BodyInput.Idle; };
            var fChildExp = StartFollow(0f);
            StepTick(fChildExp, 0f); StepTick(fChildExp, 0.1f); StepTick(fChildExp, 4.2f);
            var mem3a = new AIWayMemory();
            var rChildExp = ClassifyAndRecord(mem3a, me, fChildExp);
            bool childExpOk = fChildExp.Status == SkillStatus.Failed && fChildExp.End == SkillEnd.NoPath
                && fChildExp.Walk != null && fChildExp.Walk.Owns(fChildExp.Reason) && fChildExp.Walk.NoWay == nw
                && rChildExp.why == WayReason.Failed && rChildExp.noWayEnd && rChildExp.wayLost && rChildExp.count == 1;

            // Case 3b: NoPath expiration without any child (no known tiles near host) -> Failed, NoWayEnd=true, WayLost=true, Owns=true, count=1.
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            // AITravel.Walkable empty -> ResolveFollowAim & ResolveTunnelTarget return false -> EnterNoWay without child
            var fNoChild = StartFollow(0f, offScreen: true);
            StepTick(fNoChild, 0f);
            StepTick(fNoChild, 4.1f);
            var mem3b = new AIWayMemory();
            var rNoChild = ClassifyAndRecord(mem3b, me, fNoChild);
            bool noChildOk = fNoChild.Status == SkillStatus.Failed && fNoChild.End == SkillEnd.NoPath
                && fNoChild.Walk != null && fNoChild.Walk.Owns(fNoChild.Reason)
                && rNoChild.why == WayReason.Failed && rNoChild.noWayEnd && rNoChild.wayLost && rNoChild.count == 1;

            bool retryOk = FollowScriptTests.RestAfterFailedTick(EndOf(fChildExp), 4.2f);
            Program.Check(goneOk && offOk && nonWalkOk && childExpOk && noChildOk && retryOk,
                $"W3B-6/N4. Production FollowSkill.Tick memory classification (gone={goneOk} off={offOk} nonWalk={nonWalkOk} childExp={childExpOk} noChild={noChildOk} retry={retryOk})");
        }

        // Periodic 1s recheck skips restarting FastWalk on the same blocked aim when the travel map revision has not changed, and restarts when aim or a known tile's walkability changes (MapRev++ with ObservedCount unchanged).
        static void TestR7_RecheckSkipsSameBlockedAim()
        {
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 14, 2);
            TunnelSkill.OnFastTick = (c, t) => { c.SetFailed("길 없음", SkillEnd.NoPath, WalkFailWords.Of("", "길 없음", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            TunnelSkill.OnTunnelTick = (c, t) => { c.SetFailed("막힘", SkillEnd.NoPath, WalkFailWords.Of("", "막힘", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };

            var f = StartFollow(0f);
            StepTick(f, 0f);   // FastStartCount = 1 (fails on (10,0))
            StepTick(f, 0.1f); // Tunnel fails -> WaitingNoWay
            int startsAfterInitial = TunnelSkill.FastStartCount;

            // 1s later: same aim (10,0), same MapRev -> FastWalk MUST NOT restart.
            StepTick(f, 1.2f);
            bool skippedSameAim = TunnelSkill.FastStartCount == startsAfterInitial;

            // 2s later: host moves to (12,0) (new aim) -> FastWalk DOES restart.
            World.EntityManager.SetPos(Host, new float3(12, 0, 0));
            StepTick(f, 2.3f);
            bool restartedNewAim = TunnelSkill.FastStartCount == startsAfterInitial + 1;

            // 3s later: same aim (12,0) and same ObservedCount, but a known blocked tile became walkable (MapRev++) -> FastWalk DOES restart.
            int startsAfterNewAim = TunnelSkill.FastStartCount;
            StepTick(f, 2.4f); // Tunnel fails -> back to WaitingNoWay
            int obsBefore = AITravel.ObservedCount;
            AITravel.Walkable.Add(new int2(5, 0)); // known tile flips blocked -> walkable
            AITravel.MapRev++;
            StepTick(f, 3.5f);
            bool restartedMapChange = TunnelSkill.FastStartCount == startsAfterNewAim + 1 && AITravel.ObservedCount == obsBefore;

            Program.Check(skippedSameAim && restartedNewAim && restartedMapChange,
                $"W3B-R7/N9. FollowSkill 1s recheck skips same blocked aim ({skippedSameAim}) and restarts on new aim ({restartedNewAim}) or known-tile map change with unchanged count ({restartedMapChange})");
        }

        // Actual AIActions pickup and AIBody.Commands /ai goto call sites reject a blocked tile (Start==false, End=None, Walk=null).
        static void TestN6_RealPickupAndGotoCallersRejectBlocked()
        {
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            var blocked = new int2(2, 0); // NOT in AITravel.Walkable

            var pickup = FastWalkCallerCut.MakePickup(blocked);
            bool pickupStarted = pickup.Start(World, Player, 0f);
            var gotoCmd = FastWalkCallerCut.MakeGotoCoords(blocked.x, blocked.y);
            bool gotoStarted = gotoCmd.Start(World, Player, 0f);

            Program.Check(!pickupStarted && pickup.IsFastWalk && !pickup.AllowBlockedTarget && pickup.Status == SkillStatus.Failed && pickup.End == SkillEnd.None && pickup.Walk == null
                && !gotoStarted && gotoCmd.IsFastWalk && !gotoCmd.AllowBlockedTarget && gotoCmd.Status == SkillStatus.Failed && gotoCmd.End == SkillEnd.None && gotoCmd.Walk == null,
                $"W3B-4/N6. Actual AIActions pickup and /ai goto callers reject blocked tile ({!pickupStarted}, {!gotoStarted})");
        }

        // Beyond 50 tiles: FastWalk is allowed, TunnelSkill (!IsFastWalk) never starts and ends with dedicated FarNoDig reason + NoPath;
        // moving from 49 to 51 tiles while TunnelSkill is running aborts the dig child immediately with FarNoDig reason + NoPath.
        static void TestFarNoDigStartAnd49To51Abort()
        {
            // Subcase A: host at 60 tiles -> FastWalk tries once, fails -> StartTunnelStep aborts with 0 TunnelSkill starts and dedicated wording (no "4초간").
            ResetScene(new float3(0, 0, 0), new float3(60, 0, 0));
            OpenBox(-2, -2, 62, 2);
            TunnelSkill.OnFastTick = (c, t) => { c.SetFailed("길 없음", SkillEnd.NoPath, WalkFailWords.Of("", "길 없음", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            var fFar = StartFollow(0f, offScreen: true);
            StepTick(fFar, 0f);   // FastWalk starts and fails -> TryTunnel
            StepTick(fFar, 0.1f); // StartTunnelStep sees >50 tiles -> immediate FinishFarNoDig, 0 TunnelSkill starts
            bool farBlocked = TunnelSkill.FastStartCount == 1
                && TunnelSkill.TunnelStartCount == 0
                && fFar.Status == SkillStatus.Failed
                && fFar.End == SkillEnd.NoPath
                && fFar.Reason.Contains("칸 밖에 있어 벽을 파지 않음")
                && !fFar.Reason.Contains("4초간")
                && fFar.Walk != null && fFar.Walk.Owns(fFar.Reason);

            // Subcase B: host at 60 tiles with open path -> FastWalk keeps running (open-path walking allowed).
            ResetScene(new float3(0, 0, 0), new float3(60, 0, 0));
            OpenBox(-2, -2, 62, 2);
            TunnelSkill.OnFastTick = (c, t) => BodyInput.Idle;
            var fOpen = StartFollow(0f, offScreen: true);
            StepTick(fOpen, 0f);
            StepTick(fOpen, 1.0f);
            bool farFastAllowed = TunnelSkill.FastStartCount == 1 && TunnelSkill.TunnelStartCount == 0 && fOpen.Status == SkillStatus.Running;

            // Subcase C: host starts at 49 tiles -> TunnelSkill starts, then host moves to 51 tiles -> running TunnelSkill aborted immediately.
            ResetScene(new float3(0, 0, 0), new float3(49, 0, 0));
            OpenBox(-2, -2, 55, 2);
            TunnelSkill.OnFastStart = c => false;
            TunnelSkill.OnTunnelStart = c => true;
            TunnelSkill.OnTunnelTick = (c, t) => BodyInput.Idle;
            var fCross = StartFollow(0f, offScreen: true);
            StepTick(fCross, 0f); // FastStart fails -> TryTunnel -> TunnelSkill starts at 49 tiles
            bool startedAt49 = TunnelSkill.TunnelStartCount == 1 && fCross.Status == SkillStatus.Running;
            World.EntityManager.SetPos(Host, new float3(51, 0, 0));
            StepTick(fCross, 0.2f); // 49 -> 51 tiles -> immediate abort!
            bool abortedAt51 = fCross.Status == SkillStatus.Failed
                && fCross.End == SkillEnd.NoPath
                && fCross.Reason.Contains("칸 밖에 있어 벽을 파지 않음")
                && !fCross.Reason.Contains("4초간")
                && fCross.Walk != null && fCross.Walk.Owns(fCross.Reason);

            // Subcase D: Holding == true (FillPendingDug) on 49 -> 51 transition -> 0 new wall hits, refill completes cleanly, then FarNoDig terminates.
            ResetScene(new float3(0, 0, 0), new float3(49, 0, 0));
            OpenBox(-2, -2, 55, 2);
            TunnelSkill.OnFastStart = c => false;
            TunnelSkill.OnTunnelStart = c =>
            {
                c.DigFill.FillOn = true;
                c.DigFill.FillMode = true;
                c.DigFill.Dug.Add(new DigFillCell { X = 1, Y = 0, Placed = true });
                return true;
            };
            int newWallHitsAfter51 = 0;
            bool refillCompleted = false;
            int ticksAfter51 = 0;
            TunnelSkill.OnTunnelTick = (c, t) =>
            {
                if (t >= 0.2f)
                {
                    ticksAfter51++;
                    if (!c.NoNewDig) newWallHitsAfter51++;
                    else if (c.DigFill.Dug.Count > 0)
                    {
                        c.DigFill.Dug.Clear();
                        refillCompleted = true;
                        c.Status = SkillStatus.Done;
                    }
                }
                return BodyInput.Idle;
            };
            var fHoldFill = StartFollow(0f, offScreen: true);
            StepTick(fHoldFill, 0f); // Tunnel starts at 49 with dug cell waiting refill (Holding == true)
            bool holdInit = TunnelSkill.LastCreated != null && TunnelSkill.LastCreated.FillPendingDug && !TunnelSkill.LastCreated.NoNewDig;
            World.EntityManager.SetPos(Host, new float3(51, 0, 0));
            StepTick(fHoldFill, 0.2f); // 49 -> 51 while Holding: HaltNewDig blocks new wall hits and drains refill, then ends FarNoDig
            bool holdFillOk = holdInit && ticksAfter51 == 1 && newWallHitsAfter51 == 0 && refillCompleted
                && fHoldFill.Status == SkillStatus.Failed
                && fHoldFill.End == SkillEnd.NoPath
                && fHoldFill.Reason.Contains("칸 밖에 있어 벽을 파지 않음")
                && !fHoldFill.Reason.Contains("4초간")
                && fHoldFill.Walk != null && fHoldFill.Walk.Owns(fHoldFill.Reason);

            // Subcase E: Holding == true where dug cell remains open (handed to debt on Cleanup) when child finishes under NoNewDig.
            ResetScene(new float3(0, 0, 0), new float3(49, 0, 0));
            OpenBox(-2, -2, 55, 2);
            TunnelSkill.OnFastStart = c => false;
            TunnelSkill.OnTunnelStart = c =>
            {
                c.DigFill.FillOn = true;
                c.DigFill.FillMode = true;
                c.DigFill.Dug.Add(new DigFillCell { X = 0, Y = 0, Placed = true });
                return true;
            };
            int wallHitsE = 0;
            TunnelSkill.OnTunnelTick = (c, t) =>
            {
                if (t >= 0.2f)
                {
                    if (!c.NoNewDig) wallHitsE++;
                    else c.Status = SkillStatus.Done; // body standing on dug cell -> finishes so Cleanup hands cell to debt
                }
                return BodyInput.Idle;
            };
            var fHoldDebt = StartFollow(0f, offScreen: true);
            StepTick(fHoldDebt, 0f);
            World.EntityManager.SetPos(Host, new float3(51, 0, 0));
            StepTick(fHoldDebt, 0.2f);
            bool holdDebtOk = wallHitsE == 0
                && fHoldDebt.Status == SkillStatus.Failed
                && fHoldDebt.End == SkillEnd.NoPath
                && fHoldDebt.Reason.Contains("칸 밖에 있어 벽을 파지 않음");

            Program.Check(farBlocked && farFastAllowed && startedAt49 && abortedAt51 && holdFillOk && holdDebtOk,
                $"FollowTick FarNoDig: >50 blocks dig ({farBlocked}), >50 allows FastWalk ({farFastAllowed}), 49->51 aborts running dig ({startedAt49}->{abortedAt51}), holding refill 0-hit ({holdFillOk}), holding debt handoff ({holdDebtOk})");
        }

        // Delta-1 N3/C1: FollowSkill aborts an existing non-WalkOnly tunnel child before ticking on the first body tick under DestApproachWalkOnlyForBody,
        // inherits WalkOnly=true for newly started tunnels, and keeps running when DestApproachWalkOnlyForBody=false (even if DestApproachWalkOnly=true).
        static void TestW5a_WalkOnlyForBodyGuardsFollowChild()
        {
            // 1) Existing non-WalkOnly tunnel child: when DestApproachWalkOnlyForBody flips true, very first Tick fails with 0 child ticks.
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 12, 2);
            int childTicks = 0;
            TunnelSkill.OnFastTick = (c, t) => { c.SetFailed("막힘", SkillEnd.NoPath, WalkFailWords.Of("", "막힘", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            TunnelSkill.OnTunnelTick = (c, t) => { childTicks++; return BodyInput.Idle; };
            var f = StartFollow(0f);
            StepTick(f, 0f); // FastWalk fails -> switches to TryTunnel
            StepTick(f, 0.1f); // starts non-WalkOnly TunnelSkill
            bool nonWoStarted = TunnelSkill.LastCreated != null && !TunnelSkill.LastCreated.IsFastWalk && !TunnelSkill.LastCreated.WalkOnly;
            int ticksBefore = childTicks;
            AIBrain.DestApproachWalkOnly = true;
            AIBrain.DestApproachWalkOnlyForBody = true;
            StepTick(f, 0.2f);
            bool abortedZeroTicks = f.Status == SkillStatus.Failed && childTicks == ticksBefore;

            // 2) Newly started tunnel while DestApproachWalkOnlyForBody=true inherits WalkOnly=true.
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 12, 2);
            AIBrain.DestApproachWalkOnly = true;
            AIBrain.DestApproachWalkOnlyForBody = true;
            TunnelSkill.OnFastTick = (c, t) => { c.SetFailed("막힘", SkillEnd.NoPath, WalkFailWords.Of("", "막힘", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            var f2 = StartFollow(0f);
            StepTick(f2, 0f); // FastWalk fails -> switches to TryTunnel
            StepTick(f2, 0.1f); // starts TunnelSkill with WalkOnly=true
            bool newTunnelWalkOnly = TunnelSkill.LastCreated != null && !TunnelSkill.LastCreated.IsFastWalk && TunnelSkill.LastCreated.WalkOnly;

            // 3) When DestApproachWalkOnlyForBody=false (e.g. combat/host override) even with DestApproachWalkOnly=true, follow child continues ticking and new tunnel is non-WalkOnly.
            ResetScene(new float3(0, 0, 0), new float3(10, 0, 0));
            OpenBox(-2, -2, 12, 2);
            int allowedTicks = 0;
            AIBrain.DestApproachWalkOnly = true;
            AIBrain.DestApproachWalkOnlyForBody = false;
            TunnelSkill.OnFastTick = (c, t) => { c.SetFailed("막힘", SkillEnd.NoPath, WalkFailWords.Of("", "막힘", null, null, "", NavFail.NoWay)); return BodyInput.Idle; };
            TunnelSkill.OnTunnelTick = (c, t) => { allowedTicks++; return BodyInput.Idle; };
            var f3 = StartFollow(0f);
            StepTick(f3, 0f);
            StepTick(f3, 0.2f);
            bool bodyFalseAllowed = f3.Status == SkillStatus.Running && allowedTicks > 0 && TunnelSkill.LastCreated != null && !TunnelSkill.LastCreated.WalkOnly;

            AIBrain.DestApproachWalkOnly = false;
            AIBrain.DestApproachWalkOnlyForBody = false;
            Program.Check(nonWoStarted && abortedZeroTicks && newTunnelWalkOnly && bodyFalseAllowed,
                $"W5a-N3/C1. FollowSkill DestApproachWalkOnlyForBody guard (nonWo={nonWoStarted} abortZeroTick={abortedZeroTicks} inheritWo={newTunnelWalkOnly} bodyFalseAllowed={bodyFalseAllowed})");
        }

        // FollowSkill.Tick immediately ends with Done when the followed target enters a lethal fled zone (unless Holding).
        static void TestLethalFledDangerStopsFollowImmediately()
        {
            ResetScene(new float3(0, 0, 0), new float3(25, 0, 0));
            OpenBox(-2, -2, 28, 2);
            var mem = new AIWayMemory();
            mem.NoteFlight(10f, 0f, CombatFleeCause.Unwinnable, 10f, FightSpotParams.Default);
            AIWayLayer.Memory.Current = mem;
            TunnelSkill.OnFastTick = (c, t) => BodyInput.Idle;

            var f = StartFollow(10f);
            StepTick(f, 10.5f); // target at (25,0), safe -> stays Running
            bool safeRunning = f.Status == SkillStatus.Running;

            // Target moves into (12,0) inside 8f of Unwinnable spot (10,0) while door is held -> keeps Running until hold ends.
            World.EntityManager.SetPos(Host, new float3(12, 0, 0));
            TunnelSkill.LastCreated.TestHoldsDoor = true;
            StepTick(f, 11.0f);
            bool heldWhileDoor = f.Status == SkillStatus.Running;

            // Door hold clears -> stops immediately with Done so AIMoveRun enters safe wait on next tick without WayLost.
            TunnelSkill.LastCreated.TestHoldsDoor = false;
            StepTick(f, 11.2f);
            bool stoppedDone = f.Status == SkillStatus.Done
                && f.Reason != null && f.Reason.StartsWith("안전 거리 유지:", StringComparison.Ordinal);

            AIWayLayer.Memory.Current = null;
            Program.Check(safeRunning && heldWhileDoor && stoppedDone,
                $"FollowTick lethal danger stop: safeRun={safeRunning} heldDoor={heldWhileDoor} stoppedDone={stoppedDone}");
        }
    }
}
