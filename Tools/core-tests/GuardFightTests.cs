using System;
using System.Collections.Generic;
using Unity.Mathematics;
using G = GuardApproachScene;
using Ent = GuardApproachScene.Unity.Entities.Entity;
using Foe = GuardApproachScene.AICombatSense.Foe;

// The mate-guard fight over many frames: the real hook (Core), observation, target change, failure, quiet and breach executor on the stand-ins
// of GuardApproachScene.cs. What the bodies do with their target is CombatScriptSkill.Fights.
public static class GuardFightTests
{
    static void C(bool ok, string msg) => Program.Check(ok, msg);

    const float Dt = 0.05f;

    sealed class Scene
    {
        public readonly G.Unity.Entities.World W = new G.Unity.Entities.World();
        public readonly Ent Me = new Ent { Index = 1, Version = 1 };
        public readonly CombatScriptState St = new CombatScriptState(1);
        public readonly List<Foe> All = new List<Foe>();
        public readonly HashSet<int> OnMate = new HashSet<int>();
        public readonly Dictionary<int, G.CombatGuardEval> Evals = new Dictionary<int, G.CombatGuardEval>();
        public readonly G.AICombatSense.Reads Sense = new G.AICombatSense.Reads();
        public G.CombatScriptSkill Skill;
        public G.BodyInput In;
        public float Now;
        public int Takes, Exits, Observed;
        public bool SuppressedEnd;
        readonly HashSet<int> _known = new HashSet<int>(), _onMe = new HashSet<int>();

        public Scene()
        {
            G.AIBrain.ResetAll();
            G.AICombatChoices.On = false; G.AICombatChoices.N = 0;
            G.AIBrain.Run.St = St; G.AIBrain.ActiveCombatState = St;
            for (int i = 0; i < 10; i++) W.EntityManager.Inventory.Add(new G.Unity.Entities.ContainedObjectsBuffer());
            Put(0, G.ObjectID.TinSword); Put(3, G.ObjectID.TinSword); Put(2, G.ObjectID.CopperMiningPick);
            Hold(0);
            G.AIEdge.MateFn = e => OnMate.Contains(e.Index) ? MateTarget.Host : MateTarget.None;
            G.AICombatRules.EvalFn = (e, recheck) => Evals.TryGetValue(e.Index, out var ev) ? ev : new G.CombatGuardEval { Allow = true, ArmSlot = 0 };
        }

        void Put(int slot, G.ObjectID id)
            => W.EntityManager.Inventory[slot] = new G.Unity.Entities.ContainedObjectsBuffer { objectID = id, objectData = new G.Unity.Entities.ContainedObjectData { objectID = id } };

        void Hold(int slot)
        {
            G.AIBody.HeldSlotValue = slot;
            W.EntityManager.Equipped = new G.Unity.Entities.EquippedObjectCD { equippedSlotIndex = slot, containedObject = new G.Unity.Entities.ContainedObjectData { objectID = W.EntityManager.Inventory[slot].objectID } };
        }

        public Foe Add(int index, float x, bool onMate = true)
        {
            var f = new Foe { E = new Ent { Index = index, Version = 1 }, Name = "F" + index, Pos = new float3(x, 0f, 0f), Hp = 100 };
            All.Add(f);
            if (onMate) OnMate.Add(index);
            return f;
        }

        public Ent Held => G.AIBrain.Run.Held;
        public bool On => G.AICombatChoices.On;
        public bool Joined(Foe f) => St.GuardFoes.Contains(new CombatEntityKey(f.E.Index, f.E.Version));
        public bool HeldOff(Foe f) => G.AIBrain.CombatScriptGuardBreachCooldowns.IsApproachHeld(new CombatEntityKey(f.E.Index, f.E.Version), Now);
        public int Evaluated(Foe f, bool recheck) => G.AICombatRules.EvalCalls.FindAll(c => c.foe == f.E.Index && c.recheck == recheck).Count;
        public static int Logged(string part) => G.AIPlayerSpikeMod.Logs.FindAll(l => l.Contains(part)).Count;

        // one game frame: the reads, the brain (the hook with the real observation), then the body
        public void Frame(float now)
        {
            Now = now;
            G.UnityEngine.Time.frameCount++; G.UnityEngine.Time.realtimeSinceStartup = now;
            Sense.Me = G.AIBody.MePos;
            Sense.Gone.Clear(); Sense.Foes.Clear(); Sense.By.Clear();
            bool ev = false, urgent = false;
            foreach (var f in All)
            {
                f.Dist = math.distance(f.Pos.xz, Sense.Me.xz);
                if (f.Hp <= 0)
                {
                    if (!_known.Remove(f.E.Index)) continue;
                    G.AITargetEnd.Dead.Add(f.E);
                    Sense.Gone.Add(f.E); ev = true;
                    if (G.AIBrain.Run.Threats.Contains(f.E)) urgent = true;
                    continue;
                }
                Sense.Foes.Add(f); Sense.By[f.E] = f;
                if (_known.Add(f.E.Index)) ev = true;
                if (f.TargetsMe ? _onMe.Add(f.E.Index) : _onMe.Remove(f.E.Index)) ev = true;
            }
            G.AICombatSense.Cur = Sense;
            G.AICombatChoices.FoesAllKilled = All.Count > 0 && All.TrueForAll(f => f.Hp <= 0);

            bool wasOn = G.AICombatChoices.On;
            if (!wasOn)
            {
                bool threat = false;
                foreach (var f in Sense.Foes) if (G.AIEdge.ObserveThreat(W, Me, f.E, f.Id, f.Pos, f.Dist, 8f)) threat = true;
                if (G.AICombatChoices.Observe(W, threat, now, "watch"))
                {
                    G.AICombatChoices.N++;
                    St.BeginFight(G.AICombatChoices.N, now);
                    G.AIBrain.Run.Held = Ent.Null; G.AIBrain.Run.Threats.Clear();
                }
            }
            if (G.AICombatChoices.On)
            {
                var i = new CombatHookIn
                {
                    Supported = true, FightOn = true, FightN = G.AICombatChoices.N, SkillMine = Skill != null, Now = now, Urgent = urgent,
                    NoFoe = Sense.Foes.Count == 0, Event = ev, Dodging = St.InCharge && St.Dodging,
                };
                var enemies = new List<(Ent e, G.ObjectID id, float d)>();
                foreach (var f in Sense.Foes) enemies.Add((f.E, f.Id, f.Dist));
                var o = AICombatScript.Hook(i, St, CombatScriptParams.Default, taking => { Observed++; return G.AIBrain.ObserveGuard(W, Me, now, taking, enemies); }, () => true, () => false);
                if (o.Start)
                {
                    if (o.StartWhy == "takeover") { Takes++; St.BeginEngageClock(now, null); }
                    Skill = new G.CombatScriptSkill(St, St.GuardOnly ? G.AIBrain.Run.GuardPlan : null);
                }
            }
            if (wasOn && !G.AICombatChoices.On) Exits++;

            In = G.BodyInput.Idle;
            if (Skill == null) return;
            bool onBefore = G.AICombatChoices.On;
            if (onBefore) In = Skill.RunGuardFrame(W, Me, now, Sense);
            if (onBefore && !G.AICombatChoices.On) Exits++;
            if (!G.AICombatChoices.On)
            {
                Skill.Status = G.SkillStatus.Done;
                Skill.RunCleanup(W, now);
                Skill.RunFailedGuardEnd();
                SuppressedEnd = G.AIBrain.HasPendingGuardSuppress;
                G.AIBrain.OnSkillEnded(Skill, now);
                St.ApplyEnd(CombatEndCause.ModeEnded, CombatScriptParams.Default, now);
                Skill = null;
            }
            if (In.slot >= 0) Hold(In.slot);   // the hand follows by the next frame
        }

        // frames from the one after Now up to `to`
        public void To(float to) { for (float t = Now + Dt; t <= to + 1e-3f; t += Dt) Frame(t); }
        public void Step() => Frame(Now + Dt);
        // the held enemy is no more after the mate: frames up to the one it is let go on
        public void LetGo(Foe f) { OnMate.Remove(f.E.Index); for (int k = 0; k < 24 && Held == f.E; k++) Step(); }
    }

    static GuardBreachPlan DoorPlan() => new GuardBreachPlan { Kind = GuardWayKind.Door, FirstDoor = (1, 0), DoorAfterLastWall = (1, 0), GoalStand = (2, 0) };
    static GuardBreachPlan BaseWallPlan()
    {
        var p = new GuardBreachPlan { Kind = GuardWayKind.DigBase, EstimatedSeconds = 2f, GoalStand = (2, 0) };
        p.Walls.Add(new GuardBreachWall { X = 1, Y = 0, StandX = 0, StandY = 0, WallObjId = (int)G.ObjectID.WallStoneBlock, Tileset = 5, IsBaseWall = true });
        return p;
    }

    public static void Run()
    {
        TargetsWithinOneFight();
        QuietAndEnd();
        Failures();
        Approach();
        RecheckKinds();
        BodyKinds();
        Promotion();
        QuietInputOrder();
        FoeBoundState();
        ManyPickNoTarget();
        HeldThroughABlink();
        HeldOverARestart();
        WalkRoundAWall();
        DodgeBeforeApproach();
        DodgeOnTheWay();
        RangedOnlyInManyBody();
        ProgressIsMine();
        AllKilledEvent();
        ManyBodyStartsOver();
        NoThreatHurtInQuiet();
    }

    static void TargetsWithinOneFight()
    {
        // G1: taken against A; B joins nearer and is no reason to turn: A is fought on by the many body. A dead → B in the same fight, B's weapon
        // first, B struck from the next frame on
        var s = new Scene();
        var a = s.Add(10, 3f);
        s.Frame(0f);
        bool first = s.On && s.Takes == 1 && s.St.GuardOnly && s.Skill.Fights == a && s.St.Category == CombatFightCategory.Melee1 && s.St.GuardFirst == new CombatEntityKey(10, 1);
        s.To(0.5f);
        var b = s.Add(20, 1.5f);
        s.Evals[20] = new G.CombatGuardEval { Allow = true, ArmSlot = 3 };
        bool onlyA = true;
        while (s.Now < 3f) { s.Step(); if (s.Held != a.E) onlyA = false; }
        onlyA &= s.Skill.Fights == a && s.St.Category == CombatFightCategory.ManyRanged && s.Evaluated(b, true) == 0;
        a.Hp = 0; s.Step();
        bool changeFrameQuiet = s.Held == b.E && s.Skill.Fights == null && !s.In.primary && s.In.slot == 3;
        s.To(4f);
        C(first && onlyA && changeFrameQuiet && s.Skill.Fights == b && s.St.MeleeSlot == 3 && s.Exits == 0 && s.Takes == 1 && s.St.FightN == 1 && s.St.Category == CombatFightCategory.ManyRanged && s.St.GuardMany,
            $"GF G1: a nearer enemy does not turn the body, the next one after the first keeps the fight (first={first} onlyA={onlyA} quietFrame={changeFrameQuiet} slot={s.St.MeleeSlot} exits={s.Exits} cat={s.St.Category})");

        // G2 (many body): A lets go of the mate, B is still after it → B, the same fight, still the many body with one enemy left
        s = new Scene(); a = s.Add(10, 1.5f); b = s.Add(20, 3f);
        s.Frame(0f);
        bool manyFromTake = s.St.Category == CombatFightCategory.ManyRanged && s.St.GuardFoes.Count == 2;
        s.To(1f);
        s.LetGo(a);
        bool changed = s.Held == b.E && s.Skill.Fights == null; s.Step();
        bool onB = s.Skill.Fights == b; s.To(6f);
        C(manyFromTake && changed && onB && s.Skill.Fights == b && s.Exits == 0 && s.Takes == 1 && s.St.Category == CombatFightCategory.ManyRanged,
            $"GF G2 many: A off the mate → B in the same fight, no way back to the 1:1 body (many={manyFromTake} changed={changed} b={onB} exits={s.Exits} cat={s.St.Category})");

        // G2 (1:1 body): the shift is held back by A's dodge; A is fought on meanwhile, and B takes over when A lets go
        s = new Scene(); a = s.Add(10, 1.5f); s.Frame(0f); s.Skill.BodyDodges = true; s.Step();
        b = s.Add(20, 3f); s.To(1f);
        bool stillA = s.St.GuardMany && s.St.Category == CombatFightCategory.Melee1 && s.Skill.Fights == a;
        s.LetGo(a); s.Skill.BodyDodges = false;
        bool quietChange = s.Held == b.E && s.Skill.Fights == null && s.St.Category == CombatFightCategory.Melee1;
        s.To(s.Now + 0.3f);
        C(stillA && quietChange && s.Skill.Fights == b && s.St.Category == CombatFightCategory.ManyRanged && s.Exits == 0 && s.Takes == 1,
            $"GF G2 1:1: the first enemy is fought on while the shift waits, then B by the many body (stillA={stillA} quiet={quietChange} exits={s.Exits})");

        // G3: a joined enemy is helped against beyond 8 tiles, one that has not joined is no candidate there
        s = new Scene(); a = s.Add(10, 1.5f); b = s.Add(20, 7f); s.Frame(0f); s.To(0.5f);
        b.Pos = new float3(9f, 0f, 0f); var d = s.Add(30, 9f);
        s.OnMate.Remove(10); s.To(2.5f);
        C(s.Skill.Fights == b && !s.Joined(d) && s.Evaluated(d, false) == 0 && s.Exits == 0, $"GF G3: joined B kept at 9 tiles, D at 9 tiles neither checked nor joined (exits={s.Exits})");

        // G4: the frame A dies TargetForFight answers another threat; nobody is struck or walked to before the change
        s = new Scene(); a = s.Add(10, 1.5f); b = s.Add(20, 2.5f); s.Frame(0f); s.To(0.5f);
        a.Hp = 0; s.Step();
        bool noStandIn = s.Skill.Fights == null && !s.In.primary && s.In.move.x == 0f && s.Held == b.E; s.Step();
        bool thenB = s.Skill.Fights == b;
        var x = s.Add(40, 1f, onMate: false); G.AIBrain.Run.Threats.Add(x.E); s.OnMate.Remove(20);
        s.Skill.RunGuardFrame(s.W, s.Me, s.Now + 1.1f, s.Sense);
        s.Sense.Foes.Add(x); s.Sense.By[x.E] = x;
        var stray = s.Skill.RunGuardFrame(s.W, s.Me, s.Now + 1.11f, s.Sense);
        C(noStandIn && thenB && s.Skill.Fights == null && !stray.primary && s.Held == Ent.Null, $"GF G4: a stand-in target is neither struck nor held (noStandIn={noStandIn} thenB={thenB})");

        // the entry check of a frame is reckoned once: B joins on the very frame A dies
        s = new Scene(); a = s.Add(10, 1.5f); s.Frame(0f); s.To(1.5f);
        a.Hp = 0; b = s.Add(20, 3f); s.Step();
        C(s.Joined(b) && s.Held == b.E && s.Evaluated(b, false) == 1 && s.Evaluated(b, true) == 0, $"GF: the join and the change of one frame share one check (entry={s.Evaluated(b, false)} recheck={s.Evaluated(b, true)})");
    }

    static void QuietAndEnd()
    {
        // G5: everyone dead → the mode's own 'all killed', at once
        var s = new Scene(); var a = s.Add(10, 1.5f); s.Frame(0f); s.To(1f);
        a.Hp = 0; s.Step();
        C(!s.On && s.Exits == 1 && G.AICombatChoices.LastExit == "allKilled" && G.AICombatChoices.EndCalls == 0 && !s.SuppressedEnd, $"GF G5: all dead ends at once by the common rule (exit={G.AICombatChoices.LastExit})");

        // G6: nobody after the mate from 0.9 s on → A fought on for a second, then nobody struck; off 3 s after the last frame of help, not later
        s = new Scene(); a = s.Add(10, 1.5f); s.Frame(0f); s.To(0.85f);
        s.OnMate.Remove(10); s.To(1.6f);
        bool strikes = s.Skill.Fights != a, onUntil38 = true;
        s.To(1.95f);
        while (s.Now < 3.8f) { s.Step(); if (!s.On) onUntil38 = false; else if (s.Skill.Fights != null || s.In.primary) strikes = true; }
        int observedBy38 = s.Observed;
        s.To(4f);
        C(onUntil38 && !strikes && !s.On && G.AICombatChoices.LastExit == "quiet" && G.AICombatChoices.EndCalls == 0 && s.Observed - observedBy38 <= 2,
            $"GF G6: quiet 3 s after the last frame of help, asked for once (on38={onUntil38} strikes={strikes} on={s.On} exit={G.AICombatChoices.LastExit} obs={s.Observed - observedBy38})");

        // G7: the new enemy does not pass the entry check → no join, the end after 3 s, not on again
        s = new Scene(); a = s.Add(10, 1.5f); s.Frame(0f); s.To(1f);
        var c = s.Add(30, 2f); s.Evals[30] = new G.CombatGuardEval { Allow = false, Why = "2 hits" };
        s.OnMate.Remove(10); s.To(8f);
        C(!s.On && s.Exits == 1 && s.Takes == 1 && G.AICombatChoices.N == 1 && !s.Joined(c), $"GF G7: a refused enemy neither keeps nor reopens the fight (exits={s.Exits} n={G.AICombatChoices.N})");

        // G8 ①: the same A comes back in the quiet → the same fight, by a change again, the 1:1 body
        s = new Scene(); a = s.Add(10, 1.5f); s.Frame(0f); float clock = s.St.EngageStartedAt; s.To(1f);
        s.LetGo(a); s.To(s.Now + 0.5f); bool quiet = s.Held == Ent.Null && s.On; s.OnMate.Add(10); s.Step();
        bool back = s.Held == a.E && s.Skill.Fights == null; s.Step();
        bool sameA = quiet && back && s.Skill.Fights == a && s.St.Category == CombatFightCategory.Melee1 && !s.St.GuardMany && s.St.EngageStartedAt == clock && s.Exits == 0;
        // G8 ②: a new B in the quiet → joined by the observation, the same fight
        s = new Scene(); a = s.Add(10, 1.5f); s.Frame(0f); s.To(1f); s.OnMate.Remove(10); s.To(2f);
        var b = s.Add(20, 3f); s.To(3.3f);
        bool newB = s.Joined(b) && s.Skill.Fights == b && s.Exits == 0 && s.Takes == 1 && s.St.Category == CombatFightCategory.ManyRanged;
        C(sameA && newB, $"GF G8: the quiet is left by the same enemy ({sameA}) and by a new one ({newB}) in the same fight");

        // G15: the quiet asks for no observation of its own
        s = new Scene(); a = s.Add(10, 1.5f); s.Frame(0f); s.To(0.5f); s.LetGo(a);
        int wakes = G.AIBrain.WakeObserveCalls, evals = G.AICombatRules.EvalCalls.Count; s.To(3.2f);
        C(s.On && G.AIBrain.WakeObserveCalls == wakes && G.AICombatRules.EvalCalls.Count == evals, $"GF G15: 1.6 s of quiet: {G.AIBrain.WakeObserveCalls - wakes} observations asked, {G.AICombatRules.EvalCalls.Count - evals} checks");
    }

    static void Failures()
    {
        // the check of a change fails: the enemy checked is the one held off, not the one that let go
        var s = new Scene(); var a = s.Add(10, 3f); s.Frame(0f); s.To(0.5f);
        var b = s.Add(20, 5f);
        G.AICombatRules.EvalFn = (e, recheck) => new G.CombatGuardEval { Allow = !(recheck && e.Index == 20), ArmSlot = 0, Why = "no line" };
        s.To(1f);
        s.LetGo(a); s.Step(); s.OnMate.Add(10); s.To(s.Now + 0.5f);
        C(s.HeldOff(b) && !s.Joined(b) && !s.HeldOff(a) && s.Joined(a) && s.Skill.Fights == a && s.Evaluated(b, true) == 1 && s.Exits == 0,
            $"GF G15 / failure of the one checked: B held off, A kept (bOff={s.HeldOff(b)} aOff={s.HeldOff(a)} checks={s.Evaluated(b, true)})");

        s = new Scene(); a = s.Add(10, 1.5f); b = s.Add(20, 3f); var c = s.Add(30, 5f); s.Frame(0f); s.To(0.5f);
        G.AICombatRules.EvalFn = (e, recheck) => new G.CombatGuardEval { Allow = e.Index == 30, ArmSlot = 0, Why = "no way" };
        s.LetGo(a);
        C(s.Held == c.E && s.HeldOff(b) && !s.HeldOff(a) && s.Evaluated(b, true) == 1 && s.Evaluated(c, true) == 1, "GF: a refused change goes on to the next nearest in the same frame, one check each");

        // G11: A shot at in vain; only A is held off, B gets its own clocks
        s = new Scene(); a = s.Add(10, 5f); s.Evals[10] = new G.CombatGuardEval { Allow = true, UseRanged = true, ArmSlot = 0 }; s.Frame(0f);
        b = s.Add(20, 6f); s.To(1.5f);
        s.St.RestartProgressClock(-5f); s.St.StuckIgnoresHurt = false;
        s.Skill.RangedNoProg = "원거리 진척 없음"; s.Step(); s.Skill.RangedNoProg = null;
        bool aOut = s.HeldOff(a) && !s.Joined(a) && !s.HeldOff(b) && s.Held == b.E && s.St.TargetHpAt == s.Now && s.St.LastDealtAt == s.Now; s.Step();
        C(aOut && s.Skill.Fights == b && s.On && s.Exits == 0 && s.Skill.ManyEndCalls == 0, $"GF G11: the stall is A's alone, B starts its own (aOut={aOut} exits={s.Exits} manyEnd={s.Skill.ManyEndCalls})");

        // G10: a breach that fails: the first time A leaves the joined ones, comes back by the entry check once B lets go, the second time it is
        // cooled down and told once
        s = new Scene(); a = s.Add(10, 1.5f); b = s.Add(20, 3f);
        G.AICombatRules.EvalFn = (e, recheck) => new G.CombatGuardEval { Allow = !(recheck && s.Skill != null && s.Skill.IsApproachActive), ArmSlot = 0, BreachPlan = e.Index == 10 ? DoorPlan() : null };
        s.Frame(0f);
        s.Skill.WalkDriver.NextStepStatus = G.WalkStatus.Failed; s.Skill.WalkDriver.FailedDoorTile = new int2(1, 0); s.Skill.WalkDriver.FailReason = "문 안 열림";
        int firstReports = -1; bool bAfterFirst = false;
        while (s.Now < 8f)
        {
            s.Step();
            if (firstReports < 0 && s.Skill.GuardFails == 1) { firstReports = G.AIBrain.ReportedUpper.Count; bAfterFirst = !s.Joined(a) && s.Held == b.E; s.OnMate.Remove(20); }
            if (s.Skill.GuardFails == 2) s.OnMate.Add(20);
        }
        bool blocked = G.AIBrain.CombatScriptGuardBreachCooldowns.IsFoeBlocked(new CombatEntityKey(10, 1), s.Now);
        C(firstReports == 0 && bAfterFirst && s.Skill.GuardFails == 2 && blocked && G.AIBrain.ReportedUpper.Count == 1 && s.Skill.Fights == b && s.Exits == 0 && s.Takes == 1,
            $"GF G10: two failed breaches of A, B fought on (first reports={firstReports} b={bAfterFirst} fails={s.Skill.GuardFails} blocked={blocked} told={G.AIBrain.ReportedUpper.Count} exits={s.Exits})");

        // G16: the end's silence is for a help that failed last with nobody helped after it
        s.OnMate.Clear(); s.To(12f);
        bool helpedAfter = !s.On && !s.SuppressedEnd && G.AIBrain._needCall;
        s = new Scene(); a = s.Add(10, 1.5f); s.Evals[10] = new G.CombatGuardEval { Allow = true, ArmSlot = 0 }; s.Frame(0f); s.To(1f);
        s.Skill.RunHelpFail(s.W, s.Me, s.Sense, a, s.Now + 0.01f, "정체");
        bool noneYet = !G.AIBrain.HasPendingGuardSuppress && s.On && s.Held == Ent.Null; s.To(6f);
        C(helpedAfter && noneYet && !s.On && s.SuppressedEnd && !G.AIBrain._needCall && G.AIBrain._seenEnemies.Contains(a.E),
            $"GF G16: a fight that went on after the failure ends with its call ({helpedAfter}); one that ended on it does not, and its enemy is the one taken as seen (none before the end: {noneYet})");
    }

    static void Approach()
    {
        // G9: a swing at A's base wall just sent, A dies → the wall is handed on before B is checked, the pickaxe's return goes to B's weapon,
        // then B's own approach starts
        var s = new Scene(); var a = s.Add(10, 2.5f);
        int reservedAtCheck = -1;
        G.AICombatRules.EvalFn = (e, recheck) =>
        {
            if (e.Index == 20 && recheck) reservedAtCheck = s.St.GuardBaseWallsReserved;
            return new G.CombatGuardEval { Allow = true, ArmSlot = e.Index == 20 ? 3 : 0, BreachPlan = e.Index == 20 ? DoorPlan() : BaseWallPlan() };
        };
        G.AITileReader.Cells[new int2(1, 0)] = new G.AITileReader.Cell { HasWall = true, Wall = new G.PugTilemap.TileCD { tileset = 5 } };
        G.AIEdge.ProtectedWall = true;
        s.Frame(0f);
        var b = s.Add(20, 4f);
        s.To(0.3f);
        s.Skill.WalkDriver.NextStepStatus = G.WalkStatus.Arrived;
        for (int k = 0; k < 40 && !s.In.primary; k++) s.Step();
        bool swung = s.In.primary && s.In.slot == 2 && s.Joined(b);
        G.AIBody.NoteEmittedPrimary(true, 700, s.Now);
        s.Skill.WalkDriver.NextStepStatus = G.WalkStatus.Moving;
        a.Hp = 0; s.Step();
        bool handed = reservedAtCheck == 1 && G.PendingBaseWallBook.Count == 1 && s.Held == b.E && s.Skill.HandOnRestore && s.In.slot == 3 && !s.In.primary
            && s.Skill.ActivePlan != null && s.Skill.ActivePlan.Foe == new CombatEntityKey(20, 1) && !s.Skill.IsApproachActive;
        s.Step(); s.Step();
        bool bApproach = s.Skill.IsApproachActive && Math.Abs(s.Skill.ApproachStartAt - s.Now) < 0.11f && s.In.move.x > 0.5f && s.In.slot == 3;
        C(swung && handed && bApproach && s.Exits == 0, $"GF G9: wall handed on, then the check, then B's weapon and way (swung={swung} reservedAtCheck={reservedAtCheck} handed={handed} approach={bApproach} slot={s.In.slot})");

        // … and with nobody else the hand takes the weapon back in the quiet
        s = new Scene(); a = s.Add(10, 2.5f);
        G.AICombatRules.EvalFn = (e, recheck) => new G.CombatGuardEval { Allow = true, ArmSlot = 0, BreachPlan = BaseWallPlan() };
        G.AITileReader.Cells[new int2(1, 0)] = new G.AITileReader.Cell { HasWall = true, Wall = new G.PugTilemap.TileCD { tileset = 5 } };
        G.AIEdge.ProtectedWall = true;
        s.Frame(0f); s.Skill.WalkDriver.NextStepStatus = G.WalkStatus.Arrived;
        for (int k = 0; k < 40 && !s.In.primary; k++) s.Step();
        swung = s.In.primary; s.LetGo(a);
        C(swung && s.In.slot == 0 && !s.In.primary && !s.Skill.IsApproachActive && s.Skill.ActivePlan == null && s.On, $"GF G9: nobody left: the pickaxe goes back to the weapon (swung={swung} slot={s.In.slot})");

        // the search for the next way (between two plans) is an approach too: a promotion then ends it
        s = new Scene(); a = s.Add(10, 2.5f);
        G.AICombatRules.EvalFn = (e, recheck) => new G.CombatGuardEval { Allow = true, ArmSlot = 0, BreachPlan = DoorPlan() };
        s.Frame(0f);
        s.Skill.WalkDriver.NextStepStatus = G.WalkStatus.Failed; s.Skill.WalkDriver.FailedDoorTile = new int2(1, 0); s.Step();
        bool between = s.Skill.PhaseCode == 0 && s.Skill.IsApproachActive;
        a.TargetsMe = true; s.Step();
        C(between && !s.St.GuardOnly && !s.Skill.IsApproachActive && s.Skill.ApproachStartAt < 0f && s.Skill.ActivePlan == null && s.Skill.Fights == a, $"GF: a promotion between two plans ends the approach (between={between})");
    }

    static void RecheckKinds()
    {
        // G12: back to an enemy whose one hit downs me now — the full entry check, whatever it joined as; else the weapon and the way only
        var s = new Scene(); var a = s.Add(10, 5f); s.Frame(0f); s.To(1f); s.LetGo(a);
        s.OnMate.Add(10); s.Step();
        bool light = s.Held == a.E && s.Evaluated(a, true) == 1;
        s.LetGo(a);
        G.AICombatRules.FactsFn = e => new G.CombatFactsStub { Ok = true, HitsICanTake = 1 };
        s.Evals[10] = new G.CombatGuardEval { Allow = true, UseRanged = true, RangedKiteOnly = true, ArmSlot = 0 };
        int fullBefore = s.Evaluated(a, false);
        s.OnMate.Add(10); s.Step();
        bool full = s.Held == a.E && s.Evaluated(a, true) == 1 && s.Evaluated(a, false) == fullBefore + 1 && s.St.RangedKiteOnly && s.St.Ranged;
        s.LetGo(a);
        s.Evals[10] = new G.CombatGuardEval { Allow = false, Why = "another near" };
        s.OnMate.Add(10); s.Step();
        C(light && full && s.HeldOff(a) && s.Held == Ent.Null && s.On, $"GF G12: recheck by what one hit does now (light={light} full={full} refused → held off {s.HeldOff(a)})");

        // ranged-only help that is no longer safe: that enemy alone is held off
        s = new Scene(); a = s.Add(10, 5f); s.Evals[10] = new G.CombatGuardEval { Allow = true, UseRanged = true, RangedKiteOnly = true, ArmSlot = 0 }; s.Frame(0f);
        bool kite = s.St.RangedKiteOnly && s.Skill.Fights == a;
        var b = s.Add(20, 6f); s.To(0.5f);
        C(kite && s.HeldOff(a) && s.Joined(b) && s.Skill.Fights == b && !s.St.RangedKiteOnly && s.Exits == 0, $"GF G12: a second near enemy ends the ranged-only help, not the fight (kite={kite} aOff={s.HeldOff(a)})");
    }

    static void BodyKinds()
    {
        // G14: the change to B while the frame dodges: the many body comes when the dodge is over; meanwhile nobody is struck. Afterwards every
        // further change stays with the many body, also back to A.
        var s = new Scene(); var a = s.Add(10, 1.5f); s.Frame(0f); s.Skill.BodyDodges = true; s.Step();
        var b = s.Add(20, 3f); s.To(1f);
        s.Skill.Shot = new RangeDodgeOut { Dodging = true, MoveX = 0f, MoveY = 1f };
        s.LetGo(a);
        bool waits = s.Held == b.E;
        while (s.Now < 4f) { s.Step(); if (s.St.Category != CombatFightCategory.Melee1 || s.Skill.Fights != null || !s.St.Dodging || s.In.move.y < 0.5f || s.In.primary) waits = false; }
        s.Skill.Shot = default; s.Skill.BodyDodges = false;
        s.Step(); bool cleared = !s.St.Dodging && s.St.Category == CombatFightCategory.Melee1; s.Step();
        bool shifted = s.St.Category == CombatFightCategory.ManyRanged && s.Skill.Fights == b && s.St.GuardOnly;
        s.OnMate.Remove(20); s.OnMate.Add(10); s.To(6f);
        bool backA = s.Skill.Fights == a && s.St.Category == CombatFightCategory.ManyRanged;
        s.OnMate.Add(20); s.OnMate.Remove(10); s.To(9f);
        C(waits && cleared && shifted && backA && s.Skill.Fights == b && s.St.Category == CombatFightCategory.ManyRanged && s.Exits == 0,
            $"GF G14: the shift waits for the quiet input's dodge only, then stays (waits={waits} cleared={cleared} shifted={shifted} backA={backA} exits={s.Exits})");

        // … and B's way leads through a door: the wait and its dodges are none of the way's own 10 s
        s = new Scene(); a = s.Add(10, 1.5f); s.Frame(0f); s.Skill.BodyDodges = true; s.Step();
        G.AICombatRules.EvalFn = (e, recheck) => new G.CombatGuardEval { Allow = true, ArmSlot = 0, BreachPlan = e.Index == 20 ? DoorPlan() : null };
        b = s.Add(20, 3f); s.To(1f);
        s.Skill.Shot = new RangeDodgeOut { Dodging = true, MoveX = 0f, MoveY = 1f };
        s.LetGo(a); bool toB = s.Held == b.E && s.St.Category == CombatFightCategory.Melee1;
        s.To(s.Now + 10.5f);
        C(toB && s.HeldOff(b) && Scene.Logged("kind=hold:15s why='동료 돕기 접근 10초 초과(비킴") == 1 && Scene.Logged("kind=breach") == 0, $"GF G14: 10 s of waiting for the many body hold B off, no failed breach (toB={toB} off={s.HeldOff(b)} breach={Scene.Logged("kind=breach")})");

        // a kind no 1:1 body takes (CavelingSkirmisher) is the many body's from the take on
        s = new Scene(); a = s.Add(10, 1.5f);
        G.AICombatSense.ThreatOfFn = e => new CombatThreatInfo { Name = "CavelingSkirmisher", Known = true, Melee = true, Facts = GameFactsHit.None };
        s.Frame(0f); s.To(1.5f);
        C(s.St.Category == CombatFightCategory.ManyRanged && !s.St.GuardMany && s.Skill.Fights == a && s.Takes == 1, "GF G14: a guessed kind alone is fought by the many body");
    }

    static void Promotion()
    {
        // G8 ③: in the quiet C turns on me. The body sees it first (an observation has just run) / the hook sees it first
        foreach (bool bodyFirst in new[] { true, false })
        {
            var s = new Scene(); var a = s.Add(10, 1.5f); var c = s.Add(30, 4f, onMate: false); s.Frame(0f); float clock = s.St.EngageStartedAt; s.To(1f);
            s.OnMate.Remove(10); s.To(2.2f);
            if (bodyFirst) { s.St.ObserveOwed = true; s.Step(); }
            else { while (s.Now - s.St.LastHeavyAt < 0.3f) s.Step(); }
            bool quiet = s.Held == Ent.Null && s.St.GuardOnly;
            c.TargetsMe = true; int observed = s.Observed; s.Step();
            bool way = bodyFirst ? s.Observed == observed : s.Observed == observed + 1;
            C(quiet && way && !s.St.GuardOnly && s.Held == c.E && s.St.HeldId == 30 && s.Skill.Fights == c && s.St.EngageStartedAt == clock && s.Exits == 0,
                $"GF G8 promotion in the quiet by the {(bodyFirst ? "body" : "hook")}: held = the one on me (quiet={quiet} way={way} held={s.Held.Index})");
        }

        // C and B turn on me while A, near and still after the mate, is fought by the many body: whoever sees it first, the body turns to C, the nearest
        foreach (bool bodyFirst in new[] { true, false })
        {
            var s = new Scene(); var a = s.Add(10, 1.5f); var b = s.Add(20, 6f); var c = s.Add(30, 2.8f, onMate: false); s.Frame(0f); s.To(1.2f);
            if (bodyFirst) { s.St.ObserveOwed = true; s.Step(); }
            else { while (s.Now - s.St.LastHeavyAt < 0.3f) s.Step(); }
            bool onA = s.St.Category == CombatFightCategory.ManyRanged && s.Skill.Fights == a && s.Skill.Many.TargetId == 10;
            c.TargetsMe = true; b.TargetsMe = true; int observed = s.Observed; s.Step();
            bool way = bodyFirst ? s.Observed == observed : s.Observed == observed + 1;
            bool toC = !s.St.GuardOnly && s.Held == c.E && s.Skill.Fights == c;
            s.To(s.Now + 0.3f);
            C(onA && way && toC && s.Held == c.E && s.Skill.Fights == c && s.Exits == 0 && Scene.Logged("COMBAT-SCRIPT guard promote fight=") == 1,
                $"GF promotion with the last target near, by the {(bodyFirst ? "body" : "hook")}: the many body turns to the one on me (onA={onA} way={way} toC={toC} held={s.Held.Index})");
        }
        // A, the only one to help against, is fought by the 1:1 body when C and D turn on me: the promotion and the start of the many body come on one
        // frame, and that body starts with C
        {
            var s = new Scene(); var a = s.Add(10, 1.5f); var c = s.Add(30, 2.8f, onMate: false); var d = s.Add(31, 4f, onMate: false); s.Frame(0f); s.To(1.2f);
            while (s.Now - s.St.LastHeavyAt < 0.3f) s.Step();
            bool one = s.St.Category == CombatFightCategory.Melee1 && s.Skill.Fights == a;
            c.TargetsMe = true; d.TargetsMe = true; s.Step();
            bool both = !s.St.GuardOnly && s.St.Category == CombatFightCategory.ManyRanged, toC = s.Held == c.E && s.Skill.Fights == c;
            s.To(s.Now + 0.3f);
            C(one && both && toC && s.Held == c.E && s.Skill.Fights == c && s.Exits == 0, $"GF promotion on the many body's first frame: it starts with the one on me (one={one} both={both} toC={toC} held={s.Held.Index})");
        }
        // the quiet's end line is written when the hook promotes too
        {
            var s = new Scene(); var a = s.Add(10, 1.5f); var c = s.Add(30, 4f, onMate: false); s.Frame(0f); s.To(1f); s.LetGo(a);
            while (s.Now - s.St.LastHeavyAt < 0.3f) s.Step();
            c.TargetsMe = true; s.Step();
            C(!s.St.GuardOnly && Scene.Logged("guard quiet fight=#1 end after=") == 1 && Scene.Logged("why=promote") == 1, "GF promotion by the hook ends the quiet on that frame, with its line");
        }

        // ranged-only stays only against the very enemy it was assigned for, alone
        foreach (int kind in new[] { 0, 1 })
        {
            var s = new Scene(); var a = s.Add(10, 5f); s.Evals[10] = new G.CombatGuardEval { Allow = true, UseRanged = true, RangedKiteOnly = true, ArmSlot = 0 }; s.Frame(0f);
            if (kind == 0) a.TargetsMe = true; else { var c = s.Add(30, 4f, onMate: false); c.TargetsMe = true; c.Blocked = true; }
            s.Step(); s.To(0.5f);
            C(!s.St.GuardOnly && s.Held.Index == (kind == 0 ? 10 : 30) && s.St.RangedKiteOnly == (kind == 0), $"GF promotion keeps ranged-only for its own enemy alone (case {kind}: held={s.Held.Index} kite={s.St.RangedKiteOnly})");
        }

        // an enemy read only because it joined does not promote from beyond its own sense range
        {
            var s = new Scene(); var a = s.Add(10, 1.5f); var b = s.Add(20, 7f); s.Frame(0f); s.To(0.5f);
            b.Pos = new float3(13f, 0f, 0f); b.TargetsMe = true; s.OnMate.Remove(20); s.To(2f);
            bool far = s.St.GuardOnly && s.Skill.Fights == a;
            b.Pos = new float3(11.9f, 0f, 0f); s.Step();
            bool near = !s.St.GuardOnly && s.Held == b.E;
            s = new Scene(); a = s.Add(10, 1.5f); b = s.Add(20, 7f); b.Kind.Range = true; b.Kind.RangeMax = 15f; s.Frame(0f); s.To(0.5f);
            b.Pos = new float3(17f, 0f, 0f); b.TargetsMe = true; s.OnMate.Remove(20); s.Step();
            C(far && near && !s.St.GuardOnly && s.Held == b.E, $"GF: a joined melee enemy at 13 tiles does not promote (far={far}), at 11.9 it does (near={near}), a ranged one does at 17");
        }
    }

    static void QuietInputOrder()
    {
        var s = new Scene(); var a = s.Add(10, 1.5f); s.Frame(0f); s.To(0.5f); s.LetGo(a);
        s.Skill.BossPass = new float2(-1f, 0f); G.AIBrain.TellMove = new float2(1f, 0f);
        s.Skill.Shot = new RangeDodgeOut { Dodging = true, MoveX = 0f, MoveY = 1f }; s.Step();
        bool boss = s.In.move.x < -0.5f && s.St.Dodging;
        s.Skill.BossPass = null; s.Step();
        bool shot = s.In.move.y > 0.5f && s.St.Dodging;
        s.Skill.Shot = new RangeDodgeOut { Dodging = true, Hold = true }; s.Step();
        bool tell = s.In.move.x > 0.5f && s.St.Dodging;
        s.Skill.ShotKeepsClear = false; s.Step();
        bool tellBlocked = s.In.move.x == 0f && !s.St.Dodging;
        s.Skill.ShotKeepsClear = true;
        s.Skill.KeepsClearFn = v => v.y < 0.5f; s.Skill.WalkTurn = v => new float2(0.7071f * (v.x - v.y), 0.7071f * (v.x + v.y)); s.Step();   // clear as asked for, turned into the line
        tellBlocked &= s.In.move.x == 0f && s.In.move.y == 0f && !s.St.Dodging;
        s.Skill.KeepsClearFn = null; s.Step(); tellBlocked &= s.In.move.y > 0.5f && s.St.Dodging;
        s.Skill.WalkTurn = null; G.AIBrain.TellMove = null;
        s.Skill.EatFn = () => new G.EatOut { Active = true, Slot = 5, Secondary = true }; s.Step();
        bool eats = s.In.slot == 5 && s.In.secondary && !s.In.primary && s.In.move.x == 0f && !s.St.Dodging;
        s.Skill.EatFn = null; s.Step();
        bool stands = s.In.slot == 0 && !s.In.secondary && s.In.move.x == 0f && s.In.move.y == 0f;
        C(shot && boss && tell && tellBlocked && eats && stands, $"GF quiet input: boss={boss} > shot={shot} > tell={tell} (not into a shot's line: {tellBlocked}) > eat={eats} > stand={stands}");

        // a boss of 48 and a shot together, all of the boss's side in the shot's line: a shot of 12 is taken, one of 81 is not; with the diagonals
        // open the way of the side that gets out of both
        float2 Both(int hit, bool open, out string said)
        {
            var q = new Scene(); var o = q.Add(10, 1.5f); q.Frame(0f); q.To(0.5f); q.LetGo(o);
            q.OnMate.Remove(10); o.Pos = new float3(9f, 0f, 9f);
            var larva = q.Add(90, -4f, onMate: false); larva.Pos = new float3(-4f, 0f, 0.5f); larva.Kind.Boss = true;
            var from = q.Add(99, 6f, onMate: false); from.Pos = new float3(6f, 0f, 7f);
            G.AICombatRules.FactsFn = e => new G.CombatFactsStub { Ok = true, HitsICanTake = 9, Taken = new G.CombatTakenStub { OneHit = e.Index == 90 ? 48 : e.Index == 99 ? hit : 0 } };
            G.AICombatBossRead.PassTo(larva.E, -4f, 0.5f);
            G.AICombatBossRead.InAir.Add(new LiveProjectile { Id = 5, OwnerId = 99, X = 0f, Y = -9f, DirX = 0f, DirY = 1f, Speed = 13f, SpeedRead = true, Radius = 0.5f });
            if (!open) { q.Skill.Cells = (x, y) => x == 0 || y == 0 ? CombatGround.Open : CombatGround.Tile; G.AICombatBossRead.Map = new CombatGround(7); G.AICombatBossRead.Map.Build(0f, 0f, 1f, q.Skill.Cells); }
            q.Step();
            string line = G.AIPlayerSpikeMod.Logs.FindLast(l => l.Contains("COMBAT-SCRIPT boss-passby fight=")) ?? "no line";
            said = $"({q.In.move.x:F2},{q.In.move.y:F2}) {(line.Contains("pick=") ? line.Substring(line.IndexOf("pick=", StringComparison.Ordinal)) : line)}";
            return q.Skill != null && q.St.GuardOnly && q.Held == Ent.Null && q.St.Dodging && !q.In.primary ? q.In.move : float2.zero;
        }
        var small = Both(12, false, out string smallSaid); var large = Both(81, false, out string largeSaid); var none = Both(81, true, out string noneSaid);
        C(small.y < -0.99f && Math.Abs(large.x) > 0.99f && none.x < -0.5f && none.y < -0.5f, $"GF quiet input: a boss and a shot are weighed together: 12 {smallSaid}, 81 {largeSaid}, out of both {noneSaid}");

        // the weapon's return goes out with a dodge
        s = new Scene(); a = s.Add(10, 2.5f);
        G.AICombatRules.EvalFn = (e, recheck) => new G.CombatGuardEval { Allow = true, ArmSlot = 0, BreachPlan = BaseWallPlan() };
        G.AITileReader.Cells[new int2(1, 0)] = new G.AITileReader.Cell { HasWall = true, Wall = new G.PugTilemap.TileCD { tileset = 5 } };
        G.AIEdge.ProtectedWall = true;
        s.Frame(0f); s.Skill.WalkDriver.NextStepStatus = G.WalkStatus.Arrived;
        for (int k = 0; k < 40 && !s.In.primary; k++) s.Step();
        bool pick = s.In.primary && s.In.slot == 2;
        s.Skill.Shot = new RangeDodgeOut { Dodging = true, MoveX = 0f, MoveY = -1f }; s.LetGo(a);
        C(pick && s.In.slot == 0 && s.In.move.y < -0.5f && !s.In.primary, $"GF quiet input: the weapon comes back while a shot is walked out of (pick={pick} slot={s.In.slot} my={s.In.move.y:F1})");
    }

    static void FoeBoundState()
    {
        // G13: A's dodge ran to the right; after the change B on the right winds up too → away from B
        var s = new Scene(); var a = s.Add(10, -1.5f); s.Frame(0f);
        var b = s.Add(20, 1.5f); s.To(0.5f);
        var P = CombatScriptParams.Default;
        CombatBodyOut Dodge(Foe f) => AICombatBody.Step(new CombatBodyIn
        {
            Now = s.Now, HasTarget = true, FoeX = f.Pos.x, FoeY = 0f, Zone = 2.5f, SwingLen = 0.4f, HandReady = true,
            Foe = new CombatFoeRead { Phase = 1, PhaseLeft = 0.4f, SinceTellEnd = -1f, Anticipation = 0.5f, Range = 1.5f, Dist = 1.5f, HitMeAgo = -1f },
        }, s.Skill.BodyMemory, P);
        var other = s.Held == a.E ? b : a; var held = s.Held == a.E ? a : b;
        float awayHeld = Dodge(held).MoveX * held.Pos.x, stale = Dodge(other).MoveX * other.Pos.x;
        s.Skill.SetShutLine(s.Now); s.St.MeleeMissCount = 2; s.St.MeleeMissRelocated = true; s.St.Shots = 3; s.St.Swings = 4; float clock = s.St.EngageStartedAt;
        held.Hp = 0; s.Step();
        bool cleared = s.Skill.LineStateClear && s.St.MeleeMissCount == 0 && !s.St.MeleeMissRelocated && s.St.TargetHpAt == s.Now;
        bool kept = s.St.Shots == 3 && s.St.Swings == 4 && s.St.EngageStartedAt == clock;
        float awayOther = Dodge(other).MoveX * other.Pos.x;
        C(awayHeld < 0f && stale > 0f && s.Held == other.E && awayOther < 0f && cleared && kept,
            $"GF G13: the change clears what was the last enemy's — the dodge's way ({stale:F1} → {awayOther:F1}), the shut line, the misses, the stall clock ({cleared}) — and keeps the fight's counts and clock ({kept})");
    }

    static void ManyPickNoTarget()
    {
        // an enemy that is not one to help against is dodged but never picked, nor kept by the 0.5 s hold
        var P = CombatScriptParams.Default;
        var t = new List<ManyThreat>
        {
            new ManyThreat { Id = 1, Kind = ManyKind.Melee, Dist = 1f, Hp = 10, NoTarget = true, HitIn = 99f },
            new ManyThreat { Id = 2, Kind = ManyKind.Melee, Dist = 4f, Hp = 10, HitIn = 99f },
        };
        var m = new ManyMemory { TargetId = 1, TargetAt = 10f };
        bool notHeld = AICombatMany.PickTarget(t, m, 10.1f, true, P) == 1 && m.TargetId == 2;
        t.RemoveAt(1); m = new ManyMemory();
        C(notHeld && AICombatMany.PickTarget(t, m, 10f, true, P) == -1, "GF many pick: NoTarget is neither picked nor held");

        // in the fight: an attacking stranger is among the threats to dodge, and is not struck
        var s = new Scene(); var a = s.Add(10, 2.5f); var b = s.Add(20, 5f); s.Frame(0f); s.To(0.5f);
        var x = s.Add(40, 1.2f, onMate: false); s.Step();
        bool idleOut = !new List<ManyThreat>(s.Skill.ManyThreatList).Exists(q => q.Id == 40);
        x.Phase = 1; s.Step();
        bool seen = new List<ManyThreat>(s.Skill.ManyThreatList).Exists(q => q.Id == 40 && q.NoTarget);
        s.Skill.ThreatFill = (f, q) => { if (f == x) { q.Hazard = true; q.HitIn = 0.2f; q.PreferX = 0f; q.PreferY = 1f; q.Need = 1f; } return q; }; s.Step();
        C(idleOut && seen && s.St.Dodging && s.Skill.Fights == a && s.Held == a.E, $"GF: a stranger near is dodged while it attacks, never the target (idleOut={idleOut} seen={seen} dodging={s.St.Dodging})");
        // … a charge is such an attack: from its anticipation to its run's end
        var ch = s.Add(41, -1.5f, onMate: false); ch.Kind.Charge = true;
        bool Seen() { s.Step(); return new List<ManyThreat>(s.Skill.ManyThreatList).Exists(q => q.Id == 41 && q.NoTarget); }
        ch.Charge = new ChargeView { phase = ChargePhase.Ready }; bool ready = Seen();
        ch.Charge = new ChargeView { phase = ChargePhase.Anticipation }; bool aims = Seen();
        ch.Charge = new ChargeView { phase = ChargePhase.Charging }; bool runs = Seen();
        ch.Charge = new ChargeView { phase = ChargePhase.Vulnerable };
        C(!ready && aims && runs && !Seen(), $"GF: a stranger's charge near me is dodged from its anticipation on (ready={ready} aims={aims} runs={runs})");

        // the others to help against are dodged too, and none of them becomes the target by being nearer
        s.Skill.Many.TargetAt = -99f; a.Pos = new float3(6f, 0f, 0f); s.Step();
        C(s.Held == a.E && s.Evaluated(b, true) == 0 && s.St.Dodging && math.lengthsq(s.In.move) > 0.5f && !s.In.primary, $"GF G1: B nearer than A changes nothing, the stranger is dodged (held={s.Held.Index} move={s.In.move.x:F1},{s.In.move.y:F1})");
    }

    static void HeldThroughABlink()
    {
        // G18: A lets the mate go for half a second (the end of its attack) and is after it again: no change, no check, no quiet; out of sight there
        // is no waiting
        var s = new Scene(); var a = s.Add(10, 3f); var b = s.Add(20, 1.5f); a.Pos = new float3(1.4f, 0f, 0f); s.Frame(0f); s.To(0.5f);
        a.Pos = new float3(3f, 0f, 0f);
        bool heldA = s.Held == a.E;
        s.OnMate.Remove(10); s.To(1f); heldA &= s.Skill.Fights == a; s.OnMate.Add(10); s.To(2.5f);
        heldA &= s.Skill.Fights == a && Scene.Logged("guard switch fight=") == 0 && s.Evaluated(b, true) == 0;
        s = new Scene(); a = s.Add(10, 1.5f); s.Frame(0f); s.To(0.5f);
        s.OnMate.Remove(10); s.To(1f); s.OnMate.Add(10); s.To(2.5f);
        bool alone = s.Skill.Fights == a && Scene.Logged("guard quiet fight=") == 0 && s.St.Category == CombatFightCategory.Melee1;
        s.OnMate.Remove(10); s.Step(); bool waits = s.Skill.Fights == a;
        G.AIVision.CanSeeFn = p => false; s.Step();
        C(heldA && alone && waits && s.Held == Ent.Null && s.Skill.Fights == null, $"GF G18: a blink of the held enemy's aggro changes nothing (two: {heldA}, one: {alone}), out of sight it is let go at once ({s.Held == Ent.Null})");
    }

    static void HeldOverARestart()
    {
        // the skill is made anew while A has let the mate go for a moment: A is held on for the rest of its second, then let go
        var s = new Scene(); var a = s.Add(10, 1.5f); s.Frame(0f); s.To(0.5f);
        s.OnMate.Remove(10); s.To(0.7f);
        s.Skill = new G.CombatScriptSkill(s.St); s.Step();
        bool on = s.Held == a.E && s.Skill.Fights == a && Scene.Logged("guard quiet fight=") == 0;
        s.To(1.7f);
        C(on && s.Held == Ent.Null && s.On, $"GF G18: a skill made anew keeps the held enemy through a blink of its aggro (on={on} held={s.Held.Index})");
    }

    static void WalkRoundAWall()
    {
        // G19: two to help against, a wall between me and the held one: the many body walks round it, as the 1:1 body does, and strikes
        var s = new Scene(); var a = s.Add(10, 3f); s.Add(20, 6f);
        Func<int, int, byte> cells = (x, y) => x == 1 && Math.Abs(y) <= 1 ? CombatGround.Tile : CombatGround.Open;
        s.Frame(0f); s.Skill.Cells = cells;
        s.Skill.ThreatFill = (f, q) => { q.MeleeQuiet = true; return q; };
        bool many = false, struck = false; float firstX = 99f, near = 99f;
        while (s.Now < 6f && !struck)
        {
            s.Step();
            many |= s.St.Category == CombatFightCategory.ManyRanged;
            if (!many) continue;
            var me = G.AIBody.MePos;
            if (firstX > 90f && math.lengthsq(s.In.move) > 0.5f) firstX = s.In.move.x;
            var to = me + new float3(s.In.move.x, 0f, s.In.move.y) * (5.7f * Dt);
            if (cells(CombatGround.TileOf(to.x), CombatGround.TileOf(to.z)) == CombatGround.Open) G.AIBody.MePos = to;
            near = Math.Min(near, math.distance(G.AIBody.MePos.xz, a.Pos.xz));
            struck = s.In.primary && s.Skill.Fights == a;
        }
        C(many && Math.Abs(firstX) < 0.3f && struck && near <= CombatScriptParams.Default.SwingReach + 0.3f && s.Held == a.E, $"GF G19: round the wall to the held enemy (first step x={firstX:F2}, nearest {near:F2}, struck={struck})");
    }

    static void DodgeBeforeApproach()
    {
        // G20: on the way to A's door B winds up: the many body dodges, the approach rests — its plan and its 10 s go on; a shot to be walked out of
        // the same; a door held open is passed first
        var s = new Scene(); var a = s.Add(10, 2.5f); var b = s.Add(20, 4f); bool winds = false;
        s.Evals[10] = new G.CombatGuardEval { Allow = true, ArmSlot = 0, BreachPlan = DoorPlan() };
        s.Frame(0f);
        s.Skill.ThreatFill = (f, q) => { if (f == b && winds) { q.Hazard = true; q.HitIn = 0.3f; q.PreferX = 0f; q.PreferY = 1f; q.Need = 1f; } return q; };
        s.To(0.5f);
        bool walks = s.St.Category == CombatFightCategory.ManyRanged && s.Skill.IsApproachActive && s.In.move.x > 0.9f; float startAt = s.Skill.ApproachStartAt;
        winds = true; s.Step();
        bool dodges = s.St.Dodging && s.In.move.y > 0.9f && !s.In.primary;
        s.Skill.WalkDriver.HoldsDoor = true; s.Step(); bool door = s.In.move.x > 0.9f; s.Skill.WalkDriver.HoldsDoor = false;
        winds = false; s.Skill.Shot = new RangeDodgeOut { Dodging = true, MoveX = 0f, MoveY = -1f }; s.Step();
        bool shot = s.In.move.y < -0.9f; s.Skill.Shot = default; s.Step();
        bool goesOn = s.In.move.x > 0.9f && s.Skill.IsApproachActive && s.Skill.ApproachStartAt == startAt && s.Held == a.E;
        // the 10 s are over in the middle of a dodge: the help fails then, held off and no failed breach, for the dodges took a part of them
        winds = true; s.To(startAt + 9.9f); int failsIn = s.Skill.GuardFails; s.To(startAt + 10.2f);
        bool heldOff = s.Skill.GuardFails == 1 && s.HeldOff(a) && s.Skill.LastFail.Contains("kind=hold") && !s.Joined(a);
        C(walks && dodges && door && shot && goesOn && failsIn == 0 && heldOff && s.Held == b.E,
            $"GF G20: a dodge before the approach (walks={walks} dodges={dodges} door={door} shot={shot} goesOn={goesOn} fails={failsIn}→{s.Skill.GuardFails} heldOff={heldOff})");
        // the way alone took them: a failed breach, as ever
        s = new Scene(); a = s.Add(10, 2.5f); b = s.Add(20, 4f);
        s.Evals[10] = new G.CombatGuardEval { Allow = true, ArmSlot = 0, BreachPlan = DoorPlan() };
        s.Frame(0f); s.To(11f);
        C(s.Skill.GuardFails == 1 && !s.HeldOff(a) && s.Skill.LastFail.Contains("kind=breach"), $"GF G20: 10 s of the way alone are a failed breach ({s.Skill.LastFail})");

        // clear of a shot still in the air the approach takes no step into its line until it has passed; a door held open is gone through
        s = new Scene(); a = s.Add(10, 2.5f); b = s.Add(20, 4f);
        s.Evals[10] = new G.CombatGuardEval { Allow = true, ArmSlot = 0, BreachPlan = DoorPlan() };
        s.Frame(0f); s.To(0.5f);
        LiveProjectile Across(float y) => new LiveProjectile { Id = 5, OwnerId = 99, X = 1.5f, Y = y, DirX = 0f, DirY = 1f, Speed = 13f, SpeedRead = true, Radius = 0.5f };
        G.AICombatBossRead.InAir.Add(Across(-6f)); s.Step();
        bool waits = s.St.Category == CombatFightCategory.ManyRanged && s.Skill.IsApproachActive && math.lengthsq(s.In.move) < 1e-6f;
        s.Skill.WalkDriver.HoldsDoor = true; s.Step(); bool held = s.In.move.x > 0.9f; s.Skill.WalkDriver.HoldsDoor = false;
        s.Step(); waits &= math.lengthsq(s.In.move) < 1e-6f;
        G.AICombatBossRead.InAir[0] = Across(3f); s.Step();
        C(waits && held && s.In.move.x > 0.9f && s.Skill.IsApproachActive, $"GF G20: the approach waits beside a shot's line (waits={waits} door={held} on={s.In.move.x:F1})");

        // under the pickaxe: a long dodge is no wall that does not break
        s = new Scene(); a = s.Add(10, 2.5f); b = s.Add(20, 4f); winds = false;
        var stay = b;
        G.AICombatRules.EvalFn = (e, recheck) => new G.CombatGuardEval { Allow = true, ArmSlot = 0, BreachPlan = e.Index == 10 ? BaseWallPlan() : null };
        G.AITileReader.Cells[new int2(1, 0)] = new G.AITileReader.Cell { HasWall = true, Wall = new G.PugTilemap.TileCD { tileset = 5 } };
        G.AIEdge.ProtectedWall = true;
        s.Frame(0f); s.Skill.WalkDriver.NextStepStatus = G.WalkStatus.Arrived;
        s.Skill.ThreatFill = (f, q) => { if (f == stay && winds) { q.Hazard = true; q.HitIn = 0.3f; q.PreferX = 0f; q.PreferY = 1f; q.Need = 1f; } return q; };
        for (int k = 0; k < 40 && !s.In.primary; k++) s.Step();
        bool digs = s.In.primary && s.In.slot == 2;
        winds = true; s.To(s.Now + 3f); winds = false; s.To(s.Now + 0.4f);
        C(digs && s.Skill.GuardFails == 0 && s.Skill.IsApproachActive && s.In.primary && s.In.slot == 2, $"GF G20: 3 s of dodging does not fail the wall (digs={digs} fails={s.Skill.GuardFails} slot={s.In.slot})");

        // … and no fresh start for one either: 2.5 s of digging with nothing broken are counted across a dodge
        s = new Scene(); a = s.Add(10, 2.5f); stay = b = s.Add(20, 4f); winds = false;
        G.AICombatRules.EvalFn = (e, recheck) => new G.CombatGuardEval { Allow = true, ArmSlot = 0, BreachPlan = e.Index == 10 ? BaseWallPlan() : null };
        G.AITileReader.Cells[new int2(1, 0)] = new G.AITileReader.Cell { HasWall = true, Wall = new G.PugTilemap.TileCD { tileset = 5 } };
        G.AIEdge.ProtectedWall = true;
        s.Frame(0f); s.Skill.WalkDriver.NextStepStatus = G.WalkStatus.Arrived;
        s.Skill.ThreatFill = (f, q) => { if (f == stay && winds) { q.Hazard = true; q.HitIn = 0.3f; q.PreferX = 0f; q.PreferY = 1f; q.Need = 1f; } return q; };
        for (int k = 0; k < 40 && !s.In.primary; k++) s.Step();
        float from = s.Now; s.To(from + 1.5f); float dug = s.Now - from;   // from the first swing
        winds = true; s.To(s.Now + 1f); winds = false; s.To(s.Now + 0.5f);
        int early = Scene.Logged("why='벽 채굴 진척 없음"); s.To(s.Now + 0.8f);
        C(early == 0 && Scene.Logged("why='벽 채굴 진척 없음") == 1, $"GF G20: a wall that does not break is given up after 2.5 s of digging, the dodge between left out (at {dug:F1} s in, replans={early}→{Scene.Logged("guard-breach replan fight=")})");
    }

    // A door at (3, 0) on the way to A, by the real door step and clocks of the walk. Once I am at `at` B winds up for `dodge` seconds and I dodge north:
    // in a corridor that moves me nowhere, else as far as (.., 3). still: I cannot move from there on. shot: one stands across the way for 2.5 s.
    static (bool through, int failed, int stuck, string said) DoorWay(bool corridor, float at, float dodge, bool still = false, bool shot = false)
    {
        var s = new Scene(); s.Add(10, 5f); var b = s.Add(20, 6.5f); bool winds = false; float until = -1f; int nudged = 0;
        var tile = new int2(3, 0); var door = new G.AIEdge.DoorView { variation = 2 };
        G.AIEdge.BaseDoor = false; G.AIEdge.LiveDoors[tile] = door;
        s.Evals[10] = new G.CombatGuardEval { Allow = true, ArmSlot = 0, BreachPlan = new GuardBreachPlan { Kind = GuardWayKind.Door, FirstDoor = (3, 0), DoorAfterLastWall = (3, 0), GoalStand = (4, 0) } };
        s.Frame(0f);
        s.Skill.WalkDriver.Real = true;
        s.Skill.ThreatFill = (f, q) => { if (f == b && winds) { q.Hazard = true; q.HitIn = 0.3f; q.PreferX = 0f; q.PreferY = 1f; q.Need = 1f; } return q; };
        if (shot) G.AICombatBossRead.InAir.Add(new LiveProjectile { Id = 5, OwnerId = 99, X = 2f, Y = -6f, DirX = 0f, DirY = 1f, Speed = 13f, SpeedRead = true, Radius = 0.5f });
        bool Open(int x, int y) => y == 0 ? x != 3 || AIDoorPass.IsOpen(door.variation) : !corridor && x < 3 && y > 0 && y <= 3;
        int Failed() => Scene.Logged("COMBAT-SCRIPT guard-breach door-failed ");
        while (s.Now < 9f && s.Skill.IsApproachActive && Failed() == 0 && G.AIBody.MePos.x < 3.6f)
        {
            if (until < 0f && dodge > 0f && G.AIBody.MePos.x >= at) { winds = true; until = s.Now + dodge; }
            if (winds && s.Now >= until) winds = false;
            if (shot && s.Now >= 2.5f) G.AICombatBossRead.InAir.Clear();
            s.Step();
            if (s.In.usePress > G.AIBody.UseAsked) { G.AIBody.UseAsked = G.AIBody.UseDone = s.In.usePress; door.variation = 3; }
            var me = G.AIBody.MePos;
            if (math.lengthsq(s.In.move) > 1e-6f && !(s.In.nudge > 0 && s.In.nudge == nudged) && !(still && me.x >= at))
            {
                var to = me + math.normalize(new float3(s.In.move.x, 0f, s.In.move.y)) * (s.In.nudge > 0 ? AISettle.StepLen : 5.7f * Dt);
                if (Open(CombatGround.TileOf(to.x), CombatGround.TileOf(to.z))) G.AIBody.MePos = to;
            }
            nudged = s.In.nudge;
        }
        bool through = G.AIBody.MePos.x >= 3.4f && AIDoorPass.IsOpen(door.variation) && s.Skill.GuardFails == 0;
        return (through, Failed(), s.Skill.WalkDriver.StuckCount, $"({G.AIBody.MePos.x:F1},{G.AIBody.MePos.z:F1}) at {s.Now:F1} s through={through} failed={Failed()} stuck={s.Skill.WalkDriver.StuckCount}");
    }

    static void DodgeOnTheWay()
    {
        // before the door and at the place it is pressed from: 4.5 s of dodging, on the spot or walked away by it, are no door that cannot be reached
        string wrong = "", all = "";
        foreach (bool corridor in new[] { true, false })
            foreach (float at in new[] { 1.5f, 2.2f })
            {
                var r = DoorWay(corridor, at, 4.5f);
                all += $" [{(corridor ? "on the spot" : "away")} from {at:F1}: {r.said}]";
                if (!r.through || r.failed != 0 || r.stuck != 0) wrong += " !";
            }
        C(wrong == "", $"GF G22: a dodge before a door is no failure of the door:{all}");
        // standing beside a shot's line is no walk that does not move; a way that is really shut fails as ever
        var beside = DoorWay(true, 0f, 0f, shot: true); var shut = DoorWay(true, 1.5f, 0f, still: true); var plain = DoorWay(true, 0f, 0f);
        C(beside.through && beside.stuck == 0 && plain.through && shut.failed == 1 && !shut.through, $"GF G22: a wait beside a shot's line [{beside.said}], no dodge [{plain.said}], a door that cannot be reached [{shut.said}]");

        // A, with a door on the way, is turned to when B lets go, while C attacks and goes on attacking: the 10 s run from the plan on, though no step
        // of the way was ever taken
        var s = new Scene(); var b = s.Add(20, 1.5f); var c = s.Add(30, 6f); s.Frame(0f); s.To(0.5f);
        var a = s.Add(10, 2.5f); s.Evals[10] = new G.CombatGuardEval { Allow = true, ArmSlot = 0, BreachPlan = DoorPlan() }; s.To(2f);
        bool joined = s.Joined(a) && s.Held == b.E;
        s.Skill.ThreatFill = (f, q) => { if (f == c) { q.Hazard = true; q.HitIn = 0.3f; q.PreferX = 0f; q.PreferY = 1f; q.Need = 1f; } return q; };
        s.LetGo(b);
        float from = s.Now; bool planned = s.Held == a.E && s.Skill.ActivePlan != null;
        s.To(from + 9.8f); int before = s.Skill.GuardFails; s.To(from + 10.3f);
        C(joined && planned && before == 0 && s.Skill.GuardFails == 1 && s.HeldOff(a) && s.Skill.LastFail.Contains("e=10 kind=hold") && s.Skill.WalkDriver.StartCalls == 0,
            $"GF G22: 10 s from the plan on, all of them dodging (joined={joined} planned={planned} fails={before}→{s.Skill.GuardFails}: {s.Skill.LastFail})");
    }

    static void RangedOnlyInManyBody()
    {
        // G21: A dead, B left is one whose hit downs me: ranged-only help by the many body. The line shut 2.5 s, or no way left to keep off, ends it
        foreach (bool cornered in new[] { false, true })
        {
            var s = new Scene(); var a = s.Add(10, 1.5f); var b = s.Add(20, 3f); s.Frame(0f); s.To(0.5f);
            G.AICombatRules.FactsFn = e => new G.CombatFactsStub { Ok = true, HitsICanTake = 1 };
            s.Evals[20] = new G.CombatGuardEval { Allow = true, UseRanged = true, RangedKiteOnly = true, ArmSlot = 0 };
            a.Hp = 0; s.Step(); s.Step();
            bool kite = s.St.RangedKiteOnly && s.St.Category == CombatFightCategory.ManyRanged && s.Skill.Fights == b;
            float from = s.Now; bool still;
            if (cornered)
            {
                s.Skill.ThreatFill = (f, q) => { q.Zone = 2f; q.Danger = 2f; q.Band = 6f; q.Chase = 1f; q.LineOpen = true; return q; };
                s.To(from + 0.5f); still = s.Held == b.E && !s.HeldOff(b);
                s.Skill.Cells = (x, y) => x == 0 && y == 0 ? CombatGround.Open : CombatGround.Tile;
                s.To(from + 1.05f);
            }
            else
            {
                s.Skill.LineOpen = false;
                s.To(from + 2.3f); still = s.Held == b.E && !s.HeldOff(b);
                s.To(from + 2.8f);
            }
            C(kite && still && s.HeldOff(b) && !s.Joined(b) && s.Held == Ent.Null && s.St.GuardOnly && s.Skill.LeaveCalls == 0,
                $"GF G21: ranged-only help in the many body ends when it is no longer safe, {(cornered ? "cornered" : "the line shut")} (kite={kite} still={still} off={s.HeldOff(b)}: {s.Skill.LastFail})");
        }
    }

    static void ProgressIsMine()
    {
        // two to help against, A held 6 tiles off. Every second both lose health to the mates, or A loses it to me, or I come a little nearer to A:
        // the first alone is no progress — not before 15 s, or 8 s of shots
        string Fails(string what, bool ranged, float until)
        {
            var s = new Scene(); var a = s.Add(10, 6f); var b = s.Add(20, 7f); a.Hp = 1000; b.Hp = 1000;
            if (ranged) s.Evals[10] = new G.CombatGuardEval { Allow = true, UseRanged = true, ArmSlot = 0 };
            s.Frame(0f);
            for (int k = 1; s.Now < until && Scene.Logged("COMBAT-SCRIPT guard fail fight=") == 0; k++)
            {
                if (k % 20 == 0)
                {
                    b.Hp -= 5; s.W.EntityManager.LastAttacker[b.E] = new Ent { Index = 2, Version = 1 };
                    if (what != "nearer") { a.Hp -= 5; s.W.EntityManager.LastAttacker[a.E] = what == "mine" ? s.Me : new Ent { Index = 2, Version = 1 }; }
                    else G.AIBody.MePos += new float3(0.1f, 0f, 0f);
                    if (ranged) s.St.Shots++;
                }
                s.Step();
                if (s.Skill == null || s.Held != a.E && Scene.Logged("COMBAT-SCRIPT guard fail fight=") == 0) return $"{what}: lost A at {s.Now:F1}";
            }
            string fail = G.AIPlayerSpikeMod.Logs.Find(l => l.Contains("COMBAT-SCRIPT guard fail fight=")) ?? "";
            return fail == "" ? "none" : $"{(fail.Contains("e=10 ") ? "A" : "?")} {(fail.Contains("원거리 진척 없음") ? "shots" : fail.Contains("진척 없음") ? "still" : fail)}{(s.Now < (ranged ? 8f : 15f) ? $" too soon {s.Now:F1}" : "")}";
        }
        string mates = Fails("mates", false, 35f), mine = Fails("mine", false, 35f), nearer = Fails("nearer", false, 35f), matesShots = Fails("mates", true, 14f), mineShots = Fails("mine", true, 14f);
        C(mates == "A still" && mine == "none" && nearer == "none" && matesShots == "A shots" && mineShots == "none",
            $"GF progress in the many body is mine against the held enemy: the mates' damage [{mates}], my damage [{mine}], nearer [{nearer}]; shooting: the mates' [{matesShots}], mine [{mineShots}]");
    }

    static void AllKilledEvent()
    {
        // the event's AllKilled is the common end's word: one dead enemy of a fight that goes on is not it; the only one dead is
        var w = new CombatCloseoutScene.World();
        var run = new CombatCloseoutScene.CombatScriptRun(); run.St.BeginFight(7, 0f);
        CombatCloseoutScene.AIBrain.ResetBrain(run);
        CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 7); CombatCloseoutScene.AICombatChoices.UseModeRule = true;
        run.Ep.Take(7, 10, 1f, 0f, 0f);
        run.St.KilledAt = 2f;
        CombatCloseoutScene.AICombatChoices.NoteThreat(2f);
        bool oneDead = CombatCloseoutScene.AIBrain.AllKilled(run);
        CombatCloseoutScene.AICombatChoices.Observe(w, false, 5.5f, "script");
        bool quietEnd = !CombatCloseoutScene.AICombatChoices.On && CombatCloseoutScene.AIBrain.AllKilled(run);
        CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 7); CombatCloseoutScene.AICombatChoices.UseModeRule = true; CombatCloseoutScene.AICombatChoices.FoesAllKilled = true;
        CombatCloseoutScene.AICombatChoices.Observe(w, false, 2f, "script");
        bool allDead = !CombatCloseoutScene.AICombatChoices.On && CombatCloseoutScene.AIBrain.AllKilled(run);
        C(!oneDead && !quietEnd && allDead, $"GF AllKilled: one of several dead={oneDead}, dead one but a 3 s quiet end={quietEnd}, the only one dead={allDead}");
    }

    static void ManyBodyStartsOver()
    {
        // the 1:1 jump body keeps away from A when B joins: the many body starts without that, and 15 s with nothing gained against A are a stall (the way
        // round is tried, then the help fails)
        int Stalls() => Scene.Logged("COMBAT-SCRIPT guard alt-detour fight=") + Scene.Logged("COMBAT-SCRIPT guard fail fight=");
        var s = new Scene(); var a = s.Add(10, 6f); a.Hp = 1000; s.Frame(0f); s.St.JumpKeepingAway = true; s.To(0.5f);
        bool one = s.St.Category == CombatFightCategory.Melee1 && s.St.JumpKeepingAway;
        var b = s.Add(20, 7f); b.Hp = 1000; s.To(2f);
        bool many = s.St.Category == CombatFightCategory.ManyRanged && !s.St.JumpKeepingAway && s.Held == a.E; s.To(14f);
        int before = Stalls(); s.To(18f);
        C(one && many && before == 0 && Stalls() > 0, $"GF: the many body does not keep the 1:1 jump body's keeping away (1:1={one} many={many} stalls at 14 s={before}, at 18 s={Stalls()})");
    }

    static void NoThreatHurtInQuiet()
    {
        // G17: hurt by the floor in the quiet → the step off it; an enemy to help against again cancels that, a joined one that only stands there does not
        var w = new CombatCloseoutScene.World();
        var pl = new CombatCloseoutScene.Entity { Index = 1, Version = 1 };
        var foeA = new CombatCloseoutScene.Entity { Index = 10, Version = 1 };
        var run = new CombatCloseoutScene.CombatScriptRun(); run.St.BeginFight(8, 0f);
        CombatCloseoutScene.AIBrain.ResetBrain(run);
        CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 8);
        CombatCloseoutScene.AITileReader.TileFn = (x, y) => x == 0 && y == 0 ? new CombatCloseoutScene.TileCD { tileType = CombatCloseoutScene.TileType.groundSlime, tileset = 6 } : default;
        run.St.BeginGuard(new CombatEntityKey(10, 1));
        var skill = new CombatCloseoutScene.CombatScriptSkill(run.St);
        var foe = new CombatCloseoutScene.AICombatSense.Foe { E = foeA, Name = "Caveling", Pos = new float3(4f, 0f, 0f), Dist = 4f };
        var sense = new CombatCloseoutScene.AICombatSense.Reads { Hp = 70, HurtNow = true }; sense.Foes.Add(foe); sense.By[foeA] = foe;
        bool steps = skill.RunNoThreatFront(w, pl, sense, null, 1f).HasValue && skill.NoThreatActive;
        bool stillSteps = skill.RunNoThreatFront(w, pl, sense, null, 1.05f).HasValue && skill.NoThreatActive;
        CombatCloseoutScene.AIEdge.TargetsMateFn = e => e == foeA ? MateTarget.Host : MateTarget.None;
        bool cancelled = !skill.RunNoThreatFront(w, pl, sense, null, 1.1f).HasValue && !skill.NoThreatActive && run.St.GuardOnly;
        C(steps && stillSteps && cancelled, $"GF G17: floor damage in the quiet is stepped off ({steps}, {stillSteps}) until there is somebody to help against ({cancelled})");
    }
}
