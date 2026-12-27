using System;
using System.Collections.Generic;
using System.IO;

// The sleep goal's row (AIBed.ScriptSleepRow) and SleepSkill: the whole AIBed.cs compiled as it is on doubles of the game state
// it reads (beds, claim, player state, health, the walk). The doubles give only those reads; the choice, the end and its
// reason are the real code. Also where the body's written input reaches a direct use (AIBody.NoteEmittedPrimary).
public static class SleepUseSkillTests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(RoslynScene.ScriptsRoot, name)).Replace("\r\n", "\n");

    public static void Run()
    {
        SleepScene();
        UseInputWiring();
        DirectCraftRulesAndWiring();
    }

    const string Doubles = @"
using System;
using System.Collections.Generic;
using Unity.Mathematics;
namespace Unity.Collections { public enum Allocator { Temp } }
namespace Unity.Transforms { public struct LocalTransform { public float3 Position; } }
namespace PlayerState { public enum PlayerStateEnum { None, Sleep } }
namespace Unity.Entities
{
    public struct Hash128 { public int V; }
    public struct Entity
    {
        public int Index, Version;
        public static Entity Null => default;
        public static bool operator ==(Entity a, Entity b) => a.Index == b.Index && a.Version == b.Version;
        public static bool operator !=(Entity a, Entity b) => !(a == b);
        public override bool Equals(object o) => o is Entity e && e == this;
        public override int GetHashCode() => Index;
    }
    public struct ComponentType { public Type T; public static ComponentType ReadOnly<X>() => new ComponentType { T = typeof(X) }; }
    public sealed class Ents : IDisposable, IEnumerable<Entity>
    {
        readonly List<Entity> _l; public Ents(List<Entity> l) { _l = l; }
        public void Dispose() { }
        public IEnumerator<Entity> GetEnumerator() => _l.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => _l.GetEnumerator();
    }
    public sealed class EntityQuery : IDisposable
    {
        readonly EntityManager _em; readonly ComponentType[] _t;
        public EntityQuery(EntityManager em, ComponentType[] t) { _em = em; _t = t; }
        public Ents ToEntityArray(Unity.Collections.Allocator a) => new Ents(_em.With(_t));
        public void Dispose() { }
    }
    public sealed class EntityManager
    {
        readonly Dictionary<(Entity, Type), object> _d = new Dictionary<(Entity, Type), object>();
        readonly List<Entity> _alive = new List<Entity>();
        public void Put<T>(Entity e, T v) { if (!_alive.Contains(e)) _alive.Add(e); _d[(e, typeof(T))] = v; }
        public void Drop<T>(Entity e) => _d.Remove((e, typeof(T)));
        public void Kill(Entity e) => _alive.Remove(e);
        public bool Exists(Entity e) => _alive.Contains(e);
        public bool HasComponent<T>(Entity e) => Exists(e) && _d.ContainsKey((e, typeof(T)));
        public T GetComponentData<T>(Entity e) => (T)_d[(e, typeof(T))];
        public EntityQuery CreateEntityQuery(params ComponentType[] t) => new EntityQuery(this, t);
        internal List<Entity> With(ComponentType[] t) => _alive.FindAll(e => Array.TrueForAll(t, c => _d.ContainsKey((e, c.T))));
    }
    public sealed class World { public EntityManager EntityManager = new EntityManager(); }
}
public struct PlayerStateCD { public bool asleep; public bool HasAnyState(PlayerState.PlayerStateEnum s) => asleep && s == PlayerState.PlayerStateEnum.Sleep; }
public struct BedCD { }
public enum ObjectID { None, Bed }
public struct ObjectDataCD { public ObjectID objectID; }
public struct PlayerGuidCD { public Unity.Entities.Hash128 Value; }
public struct ClaimedByPlayerGuidCD { public bool isClaimed; public Unity.Entities.Hash128 playerGuid; }
public struct DirectionCD { public float3 direction; }
public struct OccupiableCD { public float3 occupyOffsetForward, occupyOffsetRight, occupyOffsetBack, occupyOffsetLeft; }
public static class DirectionBasedOnVariationCD { public static int GetVariationFromDirection(int2 d) => 0; }
public struct HealthCD { public int health, maxHealth; }
public static class AIVision { public static bool CanSee(float3 me, float2 p) => true; }
public static class AIBody
{
    public static float3 Pos(Unity.Entities.World w, Unity.Entities.Entity p) => w.EntityManager.GetComponentData<Unity.Transforms.LocalTransform>(p).Position;
    public static int2 TileOf(float3 p) => new int2((int)math.floor(p.x), (int)math.floor(p.z));
}
public class AIGoal { public GoalKind kind; }
public static class AIGoals { public static AIGoal Goal = new AIGoal(); }
public class AICandidate { public string kind, key, desc; public Unity.Entities.Entity entity; public int2 tile; public bool progress; }
public struct BodyInput { public float2 move; public int slot; public static BodyInput Idle => new BodyInput { slot = -1 }; }
public enum SkillStatus { Running, Done, Failed, Cancelled }
public abstract class AISkill
{
    public string Name, Key = """", Reason = """"; public SkillStatus Status; public SkillEnd End; public WalkFailWords Walk;
    public FailureWorkKeyFact WorkKey; public FailureReasonFact Failure;
    public readonly List<string> Facts = new List<string>();
    public abstract bool Start(Unity.Entities.World server, Unity.Entities.Entity player, float now);
    public abstract BodyInput Tick(Unity.Entities.World server, Unity.Entities.Entity player, float now);
    public virtual void Cleanup(Unity.Entities.World server) { }
    public virtual string Progress(Unity.Entities.World server, Unity.Entities.Entity player) => """";
    public void SetWorkKey(string key, FailureWorkKeyFact workKey) { Key = key ?? """"; WorkKey = workKey; }
    public void SetFailure(FailureReasonFact fact) { Failure = fact; Reason = fact.Text ?? """"; }
    public FailureReasonFact ResolveFailure() => Failure.HasValue ? Failure : Walk != null && Walk.Owns(Reason) ? Walk.ToFailureFact(Reason) : FailureReasonFact.Fixed(Reason);
    public string NoteWalk(WalkFailWords w) { Walk = w; Failure = w != null ? w.ToFailureFact(w.Reason) : default; return w.Reason; }
    protected BodyInput Finish(SkillStatus s, string reason) { Status = s; Reason = reason; return BodyInput.Idle; }
    protected BodyInput Finish(SkillStatus s, string reason, SkillEnd end) { End = end; return Finish(s, reason); }
    protected BodyInput Finish(SkillStatus s, FailureReasonFact fact) { SetFailure(fact); Status = s; return BodyInput.Idle; }
    protected BodyInput Finish(SkillStatus s, FailureReasonFact fact, SkillEnd end) { End = end; return Finish(s, fact); }
}
// the walk: arrives (or fails) when the scene says
public sealed class AIWalkStep
{
    public static WalkStatus Next = WalkStatus.Moving;
    public bool Active { get; private set; }
    public SkillEnd FailCode => SkillEnd.NoPath;
    public void Start(Unity.Entities.World w, Unity.Entities.Entity p, int2 tile, float reach, float now) { Active = true; }
    public WalkStatus Step(Unity.Entities.World w, Unity.Entities.Entity p, float now, out BodyInput input, bool arriveNow, int holdSlot) { input = BodyInput.Idle; return Next; }
    public void Stop() { Active = false; }
    public WalkFailWords Words(string lead) => WalkFailWords.Of(lead, ""길이 없음"", null, null);
}
";

    const string Harness = @"
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
public static class SleepHarness
{
    static readonly List<(bool, string)> R = new List<(bool, string)>();
    static void C(bool ok, string m) => R.Add((ok, m));
    static World W; static Entity P;
    static void Scene(int hp = 50)
    {
        W = new World(); P = new Entity { Index = 1, Version = 1 };
        W.EntityManager.Put(P, new LocalTransform { Position = new float3(0, 0, 0) });
        W.EntityManager.Put(P, new PlayerGuidCD { Value = new Hash128 { V = 7 } });
        W.EntityManager.Put(P, new HealthCD { health = hp, maxHealth = 100 });
        W.EntityManager.Put(P, new PlayerStateCD());
        AIWalkStep.Next = WalkStatus.Moving;
    }
    static Entity Bed(int index, float x, int claimedBy = 0)
    {
        var e = new Entity { Index = index, Version = 3 };
        W.EntityManager.Put(e, new BedCD());
        W.EntityManager.Put(e, new LocalTransform { Position = new float3(x, 0, 0) });
        W.EntityManager.Put(e, new ObjectDataCD { objectID = ObjectID.Bed });
        W.EntityManager.Put(e, new ClaimedByPlayerGuidCD { isClaimed = claimedBy != 0, playerGuid = new Hash128 { V = claimedBy } });
        return e;
    }
    static void Asleep(bool on) => W.EntityManager.Put(P, new PlayerStateCD { asleep = on });
    static void Hp(int hp) => W.EntityManager.Put(P, new HealthCD { health = hp, maxHealth = 100 });
    // what AIBody.Stop / StartSkill do to a running skill, then EndSkill's cleanup
    static void Cancel(SleepSkill s, string why) { s.Status = SkillStatus.Cancelled; s.Reason = why; s.Cleanup(W); }

    public static List<(bool, string)> Run()
    {
        // the row: the nearest bed that is mine or free, in distance order; another's bed is passed over
        Scene();
        Bed(11, 6f, claimedBy: 7); Bed(12, 2f, claimedBy: 9); var free = Bed(13, 4f);
        AIGoals.Goal = new AIGoal { kind = GoalKind.Sleep };
        var row = AIBed.ScriptSleepRow(W, P, out string why);
        C(row != null && why == null && row.kind == ""sleep"" && row.entity == free && row.key == ""sleep:13:3"" && row.progress && row.tile.x == 4 && row.tile.y == 0,
            ""S row: one row, the nearest valid bed (another's nearer bed passed over): kind sleep, key sleep:13:3, its tile, progress"");
        var skill = (SleepSkill)AIBed.Make(row);
        C(skill.Key == row.key, ""S row: the skill made from the row keeps its key"");
        AIGoals.Goal = new AIGoal { kind = GoalKind.Use };
        row = AIBed.ScriptSleepRow(W, P, out why);
        C(row == null && why == null, ""S row: another goal -> no row, no reason"");
        AIGoals.Goal = new AIGoal { kind = GoalKind.Sleep };
        Scene(); Bed(12, 2f, claimedBy: 9);
        row = AIBed.ScriptSleepRow(W, P, out why);
        C(row == null && why == AIBedChoice.AllTaken, ""S row: every visible bed another's -> no row, '"" + why + ""'"");
        Scene();
        row = AIBed.ScriptSleepRow(W, P, out why);
        C(row == null && why == AIBedChoice.NoneInView, ""S row: no bed in view -> no row, '"" + why + ""'"");

        // standing on the spot, never asleep: failed after 5 s, no sleep seen, nothing confirmed
        Scene(); var bed = Bed(13, 0.2f);
        var s = new SleepSkill(bed);
        bool started = s.Start(W, P, 0f);
        s.Tick(W, P, 0f); s.Tick(W, P, 5.1f); s.Cleanup(W);
        C(started && s.Status == SkillStatus.Failed && !s.SawSleep && s.ConfirmedWork == 0 && s.Reason.Contains(""잠들지 않음"") && s.Reason.Contains(""잠듦 확인 아니오, 체력 50→50/100""),
            ""S not asleep: failed, sleep seen 0, confirmed 0, the reason with the health ("" + s.Reason + "")"");

        // asleep: confirmed 1 at once, but the skill goes on; a cancel after it keeps the sleep seen, the health before and after and why
        Scene(); bed = Bed(13, 0.2f);
        s = new SleepSkill(bed); s.Start(W, P, 0f); s.Tick(W, P, 0f);
        Asleep(true); s.Tick(W, P, 1f);
        bool on = s.Status == SkillStatus.Running && s.ConfirmedWork == 1 && s.SawSleep;
        Hp(62); s.Tick(W, P, 1.5f);
        C(on && s.Status == SkillStatus.Running, ""S asleep: confirmed 1 does not end the skill"");
        Hp(70); Cancel(s, ""전투 시작"");
        C(s.Status == SkillStatus.Cancelled && s.SawSleep && s.Reason == ""전투 시작 — 잠듦 확인 예, 체력 50→70/100"" && s.Facts.Contains(s.Reason),
            ""S cancel after sleep: sleep seen stays, the reason has why, the sleep and the health at start and at the cleanup ("" + s.Reason + "")"");
        Scene(); bed = Bed(13, 0.2f);
        s = new SleepSkill(bed); s.Start(W, P, 0f); s.Tick(W, P, 0f); Cancel(s, ""멈춤"");
        C(s.Status == SkillStatus.Cancelled && !s.SawSleep && s.Reason == ""멈춤 — 잠듦 확인 아니오, 체력 50→50/100"", ""S cancel before sleep: no sleep seen, the same reason form"");

        // the ends after sleep: full health only after 2 s asleep, waking
        Scene(hp: 100); bed = Bed(13, 0.2f);
        s = new SleepSkill(bed); s.Start(W, P, 0f); s.Tick(W, P, 0f); Asleep(true); s.Tick(W, P, 1f); s.Tick(W, P, 2.5f);
        bool early = s.Status != SkillStatus.Running;
        s.Tick(W, P, 3.1f); s.Cleanup(W);
        C(!early && s.Status == SkillStatus.Done && s.Reason.StartsWith(""체력 가득"") && s.Reason.EndsWith(""체력 100→100/100""), ""S full health: done only 2 s after sleep was seen"");
        Scene(); bed = Bed(13, 0.2f);
        s = new SleepSkill(bed); s.Start(W, P, 0f); s.Tick(W, P, 0f); Asleep(true); s.Tick(W, P, 1f); Asleep(false); s.Tick(W, P, 1.2f); s.Cleanup(W);
        C(s.Status == SkillStatus.Done && s.SawSleep && s.Reason.StartsWith(""잠에서 깸""), ""S woke after sleep: done"");

        // no bed at the start: the health at start unknown; a walk that fails: failed with its words
        Scene(); var gone = new Entity { Index = 40, Version = 1 };
        s = new SleepSkill(gone); bool ok = s.Start(W, P, 0f); s.Cleanup(W);
        C(!ok && s.Status == SkillStatus.Failed && s.Reason == ""침대가 없음 — 잠듦 확인 아니오, 체력 모름→50/100"", ""S start failure: the health at start unknown ("" + s.Reason + "")"");
        Scene(); bed = Bed(13, 6f);
        s = new SleepSkill(bed); s.Start(W, P, 0f); AIWalkStep.Next = WalkStatus.Failed; s.Tick(W, P, 0.5f); s.Cleanup(W);
        C(s.Status == SkillStatus.Failed && !s.SawSleep && s.Reason.StartsWith(""침대로 가지 못함: 길이 없음"") && s.End == SkillEnd.NoPath, ""S walk failure: failed with the walk's words and code"");
        return R;
    }
}
";

    static void SleepScene()
    {
        var asm = RoslynScene.Compile("SleepScene", Src("AIBed.cs"), Doubles, Harness);
        var results = (List<(bool, string)>)asm.GetType("SleepHarness").GetMethod("Run").Invoke(null, null);
        foreach (var (ok, msg) in results) Program.Check(ok, msg);
        Program.Check(results.Count == 13, $"S scene ran its {results.Count} checks");
    }

    // The body's written input reaches a running inventory skill's use right after the server tick 0 return and before the
    // primary-only return, with the input's slot and both held buttons.
    static void UseInputWiring()
    {
        string body = Src("AIBody.cs");
        int head = body.IndexOf("internal static void NoteEmittedPrimary(in ClientInput ci, uint serverTick, float now)", StringComparison.Ordinal);
        int tick0 = head < 0 ? -1 : body.IndexOf("if (serverTick == 0) return;", head, StringComparison.Ordinal);
        int use = head < 0 ? -1 : body.IndexOf("if (Current is InventorySkill use) use.NoteUseEmitted(ci.equippedSlotIndex, ci.IsButtonStateSet(CommandInputButtonStateNames.Interact_HeldDown), ci.IsButtonStateSet(CommandInputButtonStateNames.SecondInteract_HeldDown));", head, StringComparison.Ordinal);
        int primary = head < 0 ? -1 : body.IndexOf("if (!ci.IsButtonStateSet(CommandInputButtonStateNames.Interact_HeldDown)) return;", head, StringComparison.Ordinal);
        Program.Check(head > 0 && tick0 > head && use > tick0 && primary > use,
            "U wiring: NoteEmittedPrimary passes the written input (slot, primary and secondary held) to a running InventorySkill after the tick-0 return, before the primary-only return");
        string inv = Src("AIInventory.cs");
        Program.Check(inv.Contains("internal void NoteUseEmitted(int equippedSlot, bool interactHeld, bool secondHeld)")
            && Src("AIPlayerSpikeMod.cs").Contains("if (sentTick != 0) AIBody.NoteEmittedPrimary(ci, sentTick, now);"),
            "U wiring: the mod calls NoteEmittedPrimary after the input is written; InventorySkill takes it in NoteUseEmitted");
    }

    static void DirectCraftRulesAndWiring()
    {
        // DirectStepRules classification
        bool sleepCls = DirectStepRules.ClassifySleep(true, false) == DirectEndKind.Succeeded
            && DirectStepRules.ClassifySleep(false, false) == DirectEndKind.Blocked
            && DirectStepRules.ClassifySleep(true, true) == DirectEndKind.Blocked
            && DirectStepRules.ClassifySleep(false, true) == DirectEndKind.Blocked;
        bool multiUseCls = DirectStepRules.ClassifyUse(true, false, false, 3, 3, 3, false, false) == UseEndOutcome.Succeeded
            && DirectStepRules.ClassifyUse(true, false, false, 2, 2, 5, false, false) == UseEndOutcome.Continue
            && DirectStepRules.ClassifyUse(false, true, false, 2, 2, 5, true, false) == UseEndOutcome.Blocked
            && DirectStepRules.ClassifyUse(false, true, false, 1, 1, 1, false, false) == UseEndOutcome.Succeeded
            && DirectStepRules.ClassifyUse(true, false, false, 1, 1, 3, false, true) == UseEndOutcome.Blocked
            && DirectStepRules.ClassifyUse(true, false, false, 1, 1, 1, false, true) == UseEndOutcome.Succeeded
            && DirectStepRules.ClassifyUse(false, false, true, 1, 1, 3, false, true) == UseEndOutcome.Blocked
            && DirectStepRules.ClassifyUse(true, false, false, 0, 0, 3, true, false) == UseEndOutcome.Unconfirmed
            && DirectStepRules.ClassifyUse(false, false, true, 1, 1, 3, true, false) == UseEndOutcome.Unconfirmed
            && DirectStepRules.ClassifyUse(false, false, true, 1, 1, 3, false, false, false) == UseEndOutcome.Preserve
            && DirectStepRules.ClassifyUse(false, false, true, 0, 0, 1, false, false, true) == UseEndOutcome.Blocked
            && DirectStepRules.ClassifyUse(false, false, true, 3, 3, 3, false, false, false) == UseEndOutcome.Succeeded;
        var useStep = new PlanStep("use", "HeartBerry", 5);
        var holdQ = new AIPlanQueue();
        holdQ.Set("llm:use-hold", new[] { useStep, new PlanStep("home", null, -1) });
        holdQ.Hold(new StepResult { Outcome = "blocked", What = "부분 소진", Done = 2 }, 10f);
        bool restartDoneCarried = holdQ.IsHeld && holdQ.Held.Done == 2 && holdQ.RestartDone == 0 && useStep.UseDone == 0;
        holdQ.ResumeHeld();
        restartDoneCarried = restartDoneCarried && holdQ.RestartStep != null && holdQ.RestartDone == 2 && useStep.UseDone == 2;
        holdQ.ClearRestart();
        restartDoneCarried = restartDoneCarried && holdQ.RestartStep == null && holdQ.RestartDone == 0 && useStep.UseDone == 2;
        holdQ.Hold(new StepResult { Outcome = "blocked", What = "부분 소진", Done = 3 }, 20f);
        holdQ.ReleaseHeld("test");
        restartDoneCarried = restartDoneCarried && !holdQ.IsHeld && holdQ.RestartDone == 0;
        bool useReflexWiring = Src("AIBrain.CraftScript.cs").Contains("Goal.kind != GoalKind.Use && DirectStepRules.ShouldPreserveOnReflexYield");
        Program.Check(sleepCls && multiUseCls && restartDoneCarried && useReflexWiring,
            $"SU6 DirectStepRules classify & AIPlanQueue UseDone: sleep={sleepCls}, multiUse={multiUseCls}, restartDone={restartDoneCarried}, reflexWiring={useReflexWiring}");

        // Early done on full hunger: pure rule and ClassifyUse earlyDone integration
        bool fullHungerRule = DirectStepRules.ShouldStopUseOnFullHunger(10, 7, 15, 100, true, 120, 120, false, 0, 0)
            && DirectStepRules.ShouldStopUseOnFullHunger(10, 1, 15, 100, false, 50, 120, false, 10, 100)
            && !DirectStepRules.ShouldStopUseOnFullHunger(1, 1, 15, 100, false, 120, 120, false, 100, 100)
            && !DirectStepRules.ShouldStopUseOnFullHunger(10, 0, 15, 100, false, 120, 120, false, 100, 100)
            && !DirectStepRules.ShouldStopUseOnFullHunger(10, 2, 0, 100, true, 120, 120, false, 100, 100)
            && !DirectStepRules.ShouldStopUseOnFullHunger(10, 2, 15, 99, false, 120, 120, false, 100, 100)
            && !DirectStepRules.ShouldStopUseOnFullHunger(10, 2, 15, 100, true, 90, 120, false, 100, 100)
            && !DirectStepRules.ShouldStopUseOnFullHunger(10, 2, 15, 100, false, 120, 120, true, 40, 100)
            && DirectStepRules.ShouldStopUseOnFullHunger(10, 2, 15, 100, true, 120, 120, true, 100, 100);
        bool earlyClassify = DirectStepRules.ClassifyUse(true, false, false, 7, 7, 10, false, false, false, earlyDone: true) == UseEndOutcome.Succeeded
            && DirectStepRules.ClassifyUse(true, false, false, 0, 0, 10, false, false, false, earlyDone: true) == UseEndOutcome.Unconfirmed
            && DirectStepRules.ClassifyUse(false, true, false, 3, 3, 10, false, false, false, earlyDone: true) == UseEndOutcome.Blocked
            && DirectStepRules.ClassifyUse(false, false, true, 3, 3, 10, true, false, false, earlyDone: true) == UseEndOutcome.Unconfirmed
            && DirectStepRules.ClassifyUse(false, false, true, 3, 3, 10, false, false, false, earlyDone: true) == UseEndOutcome.Succeeded
            && DirectStepRules.ClassifyUse(false, false, true, 3, 3, 10, false, false, true, earlyDone: true) == UseEndOutcome.Succeeded
            && DirectStepRules.ClassifyUse(false, false, true, 0, 0, 10, false, false, false, earlyDone: true) == UseEndOutcome.Preserve;
        Program.Check(fullHungerRule && earlyClassify,
            $"Full-hunger early use stop rule and ClassifyUse earlyDone: rule={fullHungerRule}, classify={earlyClassify}");

        var P = CraftScriptParams.Default;
        // Running direct skill: R1 danger wins over continue; when safe, continue wins even if !own (post-handoff); 0 rows waits without blocking
        var st = new CraftScriptState(1);
        var fRun = new CraftFacts { Step = GoalKind.Sleep, Now = 10f, Hp = 20, MaxHp = 100, Hunger = 5, EnemyDist = 3f, StepKey = "1:sleep", RunningKey = "sleep:1:1", DirectRunning = true };
        var rDanger = new List<CraftRow>
        {
            new CraftRow { Kind = "continue", Key = "sleep:1:1", ExKey = "sleep:1:1" },
            new CraftRow { Kind = "retreat", Key = "retreat:5,5", ExKey = "retreat:5,5" },
        };
        var pDanger = st.Decide(rDanger, fRun, P);
        var fSafeRun = new CraftFacts { Step = GoalKind.Sleep, Now = 11f, Hp = 20, MaxHp = 100, Hunger = 5, EnemyDist = -1f, StepKey = "2:sleep", RunningKey = "sleep:1:1", DirectRunning = true };
        var pCont = new CraftScriptState(1).Decide(new List<CraftRow> { new CraftRow { Kind = "eat", Key = "eat:Berry", ExKey = "eat:Berry", Heal = true, HealHp = 50, HungerAdd = 20 }, new CraftRow { Kind = "continue", Key = "sleep:1:1", ExKey = "sleep:1:1" } }, fSafeRun, P);
        var pWaitNoCont = new CraftScriptState(1).Decide(new List<CraftRow>(), fSafeRun, P);
        var pEndedWait = new CraftScriptState(1).Decide(new List<CraftRow> { new CraftRow { Kind = "sleep", Key = "sleep:1:1", ExKey = "sleep:1:1", Role = CraftRole.Direct } },
            new CraftFacts { Step = GoalKind.Sleep, Now = 12f, Hp = 100, MaxHp = 100, Hunger = 80, StepKey = "2:sleep", DirectEnded = true }, P);
        var pStopWait = new CraftScriptState(1).Decide(new List<CraftRow> { new CraftRow { Kind = "sleep", Key = "sleep:1:1", ExKey = "sleep:1:1", Role = CraftRole.Direct } },
            new CraftFacts { Step = GoalKind.Sleep, Now = 12f, Hp = 100, MaxHp = 100, Hunger = 80, StepKey = "2:sleep", DirectStopPending = true }, P);
        Program.Check(pDanger.Rule == "R1-위급물러남" && pDanger.Index == 1
            && pCont.Rule == "C-하던일계속" && pCont.Index == 1 && !pCont.Why.Contains("먹을 것이 없음") && !pCont.Why.Contains("회복 음식이 없음")
            && !pWaitNoCont.Blocked && pWaitNoCont.Index == -1
            && !pEndedWait.Blocked && pEndedWait.Index == -1
            && !pStopWait.Blocked && pStopWait.Index == -1,
            $"SU6 Decide direct running/ended/stop: danger={pDanger.Rule}, cont={pCont.Rule}/{pCont.Index}, noCont={pWaitNoCont.Rule}, ended={pEndedWait.Rule}, stop={pStopWait.Rule}");

        // Unstarted missing row: OtherSkillRunning defers; ReplanPending defers; otherwise Block(StepWhy.None) with DirectSupplyWhy / LeftOutReason
        var pOther = new CraftScriptState(1).Decide(new List<CraftRow>(), new CraftFacts { Step = GoalKind.Use, Now = 1f, Hp = 100, MaxHp = 100, StepKey = "3:use", OtherSkillRunning = true, DirectSupplyWhy = "가방에 없음" }, P);
        var pReplan = new CraftScriptState(1).Decide(new List<CraftRow>(), new CraftFacts { Step = GoalKind.Use, Now = 1f, Hp = 100, MaxHp = 100, StepKey = "3:use", ReplanPending = true, DirectSupplyWhy = "가방에 없음" }, P);
        var pBlkSupply = new CraftScriptState(1).Decide(new List<CraftRow>(), new CraftFacts { Step = GoalKind.Use, Now = 1f, Hp = 100, MaxHp = 100, StepKey = "3:use", DirectSupplyWhy = "가방에 없음" }, P);
        var stLeave = new CraftScriptState(1);
        stLeave.Leave("sleep:9:1", 5f, "타인 점유", 1f);
        var pBlkLeft = stLeave.Decide(new List<CraftRow> { new CraftRow { Kind = "sleep", Key = "sleep:9:1", ExKey = "sleep:9:1", Role = CraftRole.Direct } },
            new CraftFacts { Step = GoalKind.Sleep, Now = 2f, Hp = 100, MaxHp = 100, StepKey = "4:sleep" }, P);
        Program.Check(!pOther.Blocked && !pReplan.Blocked && pReplan.Rule == "C-재계획대기"
            && pBlkSupply.Blocked && pBlkSupply.BlockedKind == StepWhy.None && pBlkSupply.BlockedWhy == "가방에 없음"
            && pBlkLeft.Blocked && pBlkLeft.BlockedKind == StepWhy.None && pBlkLeft.BlockedWhy == "타인 점유",
            $"SU6 Decide unstarted block/defer: other={!pOther.Blocked}, replan={pReplan.Rule}, supply={pBlkSupply.BlockedWhy}, left={pBlkLeft.BlockedWhy}");

        // Wiring: CraftScriptLoad calls CraftScriptLoadDirect outside the swallowing try/catch, and AIGoals.CheckDone settles direct before RefreshCompletion
        string cs = Src("AIBrain.CraftScript.cs");
        int loadHead = cs.IndexOf("private static void CraftScriptLoad(", StringComparison.Ordinal);
        int loadDirectCall = loadHead < 0 ? -1 : cs.IndexOf("CraftScriptLoadDirect(", loadHead, StringComparison.Ordinal);
        int loadTry = loadHead < 0 ? -1 : cs.IndexOf("else try\n", loadHead, StringComparison.Ordinal);
        string goals = Src("AIGoals.cs");
        int cdHead = goals.IndexOf("public static bool CheckDone(", StringComparison.Ordinal);
        int cdDirect = cdHead < 0 ? -1 : goals.IndexOf("AIBrain.CraftScriptCheckDirectDone(", cdHead, StringComparison.Ordinal);
        int cdRefresh = cdHead < 0 ? -1 : goals.IndexOf("RefreshCompletion(", cdHead, StringComparison.Ordinal);
        Program.Check(loadHead > 0 && loadDirectCall > loadHead && loadTry > loadDirectCall
            && cdHead > 0 && cdDirect > cdHead && cdRefresh > cdDirect,
            "SU6 wiring: CraftScriptLoad calls CraftScriptLoadDirect outside try/catch and CheckDone settles sleep/use before RefreshCompletion");
    }
}
