// CombatScriptSkill — 전투 스크립트 1a · 1b-1: the combat skill (design 2.1). It is AIBody.Current while the script holds a
// fight; AIBody.Tick calls Tick once per frame and sends its one input. It ends only when the fight ends, the script
// releases the fight, the switch goes off (it ends itself, done) or from outside (a stop, a down, an exception).
// Its state is NOT here: the brain's member id table keeps it (CombatScriptState), so a restart loses nothing.
// The end handling is in Cleanup (AIBody.EndSkill calls it for every end, the hook's own restart included — the cause is
// told apart there, AICombatScript.EndCause): AIBrain.cs / AIBrain.StepScript.cs are not touched.
//
// 1b-2: the body is the FIGHTING body (Fight below; its state machine is Core/AICombatBody.cs: approach, strike while the
// strike gate is open, bait, step back from a wind-up the frame it is seen). The hand holds the melee weapon / damaging
// tool picked when the fight was taken (2b: AICombatDecide.PickWeapon over the hotbar and the bag — AICombatScriptSkill.Kit.cs
// moves a bag pick into the hotbar, picks again when it breaks, and eats in a safe gap). While combatmeasure.on is honoured (TEST ONLY; AICombatSwitch) a measure program
// takes the body instead: the simplest motions that let the game be measured (measure-1b1.md) —
//   stand         stand and face the enemy (the hit's time after the wind-up's end, hits per attack, the lunge)
//   back [s]      stand; when a wind-up is seen (after s seconds) walk straight away until the attack is over
//                 (the time to leave the zone, the reach of the hit). Between attacks it walks back toward where it
//                 started while the enemy's cooldown runs. One "backwalk" line per attack says whether that walk was
//                 straight and free (clean=1), and if not, which cell refused the step and why.
//   side [s]      stand; s seconds before the wind-up's end (default 0: at its end) walk sideways — at a right angle to
//                 the line from the enemy — until the attack is over. One "sidewalk" line per attack. (Is the hit as late
//                 as my health shows it, and does a side step get out of it?)
//   swing         1.0 s legs on the straightest free line the walk map has: out walking, back swinging, on walking, back
//                 swinging — facing the way it walks (the walk while swinging: k). The primary is not held while the
//                 enemy is right in front (the measuring must not kill it): those frames are left out of the measured
//                 window, the rest of the leg counts. A blocked or turned leg, one in which I was hit are not counted. Every swing's start has a "swing" line with the enemy's cooldown and
//                 where that number comes from.
//   once          go to swing reach, one swing (the swing's length, when the target's health drops)
//   eat           put a healing food in the hand and hold the secondary while walking (the time to eat, eating while walking)
// Walking goes by the walk map (AICombatSense.Ground, Core/AICombatGround.cs): one read of the cells around me per 0.25 s
// or new tile, instead of a tile reader and a door query per direction per frame.
using System;
using System.Diagnostics;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public sealed partial class CombatScriptSkill : AISkill
{
    public const string SkillKey = "combat";
    internal CombatSelfEnd SelfEnd;
    internal readonly string Why;            // why the hook started it: takeover | restart | tail cut
    private readonly CombatScriptState _st;
    private CombatMeasurePlan _plan; private int _planVersion = -1;
    private float _firstTick = -1f, _progAt;
    // walking: the turn in use (AICombatScript.AltTurnsDeg), the no-move watch, and what the walk met since the caller cleared it
    private int _turn; private float _mvAt = -1f; private float3 _mvFrom; private int _noMoveLogs;
    private bool _wkTurned, _wkBlocked, _wkNoMove; private string _wkRefused = "";   // a turned step was used / no step was open / the walk did not move; the first cell that refused the straight step
    private bool _groundSaid;
    // the weapon hand: the melee slot picked when the fight was taken (CombatScriptState.MeleeSlot)
    private int _slot = -1; private bool _handSaid;
    // the fighting body
    private readonly CombatBodyMemory _body = new CombatBodyMemory();
    private CombatBodyState _bodySaid = CombatBodyState.Idle; private bool _bodyStarted; private int _lastTargetHp = -1; private Entity _lastTarget;
    private CombatBodyOut _lastOut; private float _interimAt = -99f, _holdAt = -99f;
    // back / side
    private float _backSince = -1f; private float3 _backHome; private bool _backHomeSet, _backHoming, _backHomingAtTell; private int _backE = -1, _backN;
    private bool _sideOn, _sideWalked; private float2 _sideDir; private float _sideStartLeft;
    // swing
    private readonly CombatWalkRatio _walk = new CombatWalkRatio();
    private int _seg = -1, _segSeq0, _swingSeqSaid; private float _segStart, _segDist, _segTime, _segSwingT, _segHeldBackT, _segLastT, _segFrameT, _swingLen; private bool _segHurt, _segHas, _segWin; private float3 _segLast;
    private float2 _legDir, _lineDir; private bool _lineSet; private string _legNote = "";
    // once
    private int _onceStage, _onceSeq0, _onceHp0; private double _onceT; private float _onceAt; private Entity _onceTarget;
    // eat
    private int _eatStage, _eatVar, _eatSlot, _eatCount0, _eatHp0, _eatBackSlot = -1; private ObjectID _eatId;
    private float _eatAt, _eatHandAt = -1f, _eatDoneAt, _eatDist, _eatAfterDist; private float3 _eatLast; private bool _eatHas, _eatStood; private float2 _eatDir;

    public CombatScriptSkill(CombatScriptState st, string why) { Name = "전투 스크립트"; Key = SkillKey; _st = st; Why = why ?? ""; }

    public override bool Start(World server, Entity player, float now)
    {
        Facts.Add($"fight #{_st.FightN} {Why} start {_st.Starts} restarts {_st.Restarts} tail cuts {_st.TailCuts}");
        return true;
    }

    public override string Progress(World server, Entity player) => _st.Stance;

    public override BodyInput Tick(World server, Entity player, float now)
    {
        // the step's cost is the skill's own: the read (when it runs inside this Tick, i.e. the hook did not read first) and the
        // walk map's read have their own
        var cost = AICombatSense.Cur;
        double other0 = cost.SenseCost.Sum + cost.GroundCost.Sum; long t0 = Stopwatch.GetTimestamp();
        try { using (AIFrameProf.S("combat.step")) return Step(server, player, now); }
        finally { cost.StepCost.Add(Math.Max(0.0, (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency - Math.Max(0.0, cost.SenseCost.Sum + cost.GroundCost.Sum - other0))); }
    }

    private BodyInput EndSelf(CombatSelfEnd self, string reason) { SelfEnd = self; return Finish(SkillStatus.Done, reason); }
    // The one place a rule leaves the fight during it. 2a-2: the body runs away (design 5.6: AICombatScriptSkill.Flee.cs —
    // this skill holds an AINavigator itself) from the next frame on; with 'cannot flee' (design 3.1) the fight is let go as
    // 1b did (a health leave is not decided then: the escape rows say 'cannot flee → stay').
    // 실기 뒤 고침 A: the flight is planned HERE (CombatScriptSkill.PlanFlight, the one judgement) and handed to the body; no
    // place → 'cannot flee' ① latched now (a health leave fights on — the rows then say 'cannot flee → stay'; another lets go)
    // 2c-p (design-2c.md 8.3): fightOn = this leave is one the script answers with "fight on" when there is no way to run (the
    // no-progress door of a melee fight — AICombatHandoff.Answer); the weapon leaves are not (no weapon to fight on with)
    private BodyInput Leave(World server, Entity player, AICombatSense.Reads sense, AICombatSense.Foe target, string why, float now, bool health = false, bool fightOn = false)
    {
        DropEat("leave", now);   // 검수 중2 (2026-11-15): a leave wins over an eat under way; the next eat looks at its gap again
        _st.FleeFightOn = fightOn;   // 2c-p: what the flight does when it finds no way (FleeCannot)
        if (!_st.CannotFlee(now) && FleeCanStart(server, player, sense, target, _st, now))
        { _st.FleeOrder = true; _st.FleeHealth = health; _st.FleeWhy = why ?? ""; return BodyInput.Idle; }
        // P1a (전투 전종 설계 3.5.1-4, R2-B1): a health leave — or the leave of a fight the script did not hold, a boss's — that
        // cannot run is never let go: the 'cannot flee' answer (a body and a melee weapon fight on, a body without one holds,
        // no body tries the flight again every second)
        // 검수 1 S2 · I3: also a jump kind's leave and a leave with no melee weapon (the same answer as FleeCannot)
        if (!_st.HasArm && _st.CannotFlee(now) && LastResortPick(server, player, _st, now, _st.CannotFleeWhy)) return CannotFleeAnswer(why, now);   // R1 실기 결함 3: the last resort fights on
        if ((health || _st.LeaveTaken || _st.BossFlee || _st.Category == CombatFightCategory.Jump || !_st.HasArm) && _st.CannotFlee(now)) return CannotFleeAnswer(why, now);
        if (fightOn && _st.HasArm && _st.CannotFlee(now))   // 원거리 R1: the ranged weapon fights on too
        {
            _st.TargetHpAt = now; _st.StuckIgnoresHurt = true;   // the progress clock again (review-2cp 중-1: only my damage counts now)
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT answer fight=#{_st.FightN} branch=cannotflee answer=fightOn leave='{why}' cannotFlee='{_st.CannotFleeWhy}' — no way to run: the script fights on (design 8.3; before 2c-p the fight went to the decision model)");
            return BodyInput.Idle;
        }
        if (_st.FleePending(now)) return BodyInput.Idle;   // 검수 3 M4: the last way still searched — not let go; the leave is judged again in FleePendingSeconds (the body dodges, no strike)
        _st.Release(why + " — 달아날 수 없음(" + _st.CannotFleeWhy + ")", now); return EndSelf(CombatSelfEnd.Released, "내려놓음: " + _st.ReleaseWhy);
    }

    // P1a (3.5.1-4): the 'cannot flee' answer of a leave that must act (AICombatHandoff.CannotFleeAnswer). FightOn: the fighting
    // body goes on (the escape rows say 'cannot flee → stay' while the 15 s hold lasts); Hold: dodge and bait, no strike (no melee
    // weapon); FleeRetry: no body for the category — the flight is tried again every FleeRetrySeconds, a melee wind-up dodged meanwhile
    private BodyInput CannotFleeAnswer(string why, float now)
    {
        var a = AICombatHandoff.CannotFleeAnswer(_st.Category, _st.HasArm);   // 원거리 R1: a ranged weapon fights on too
        if (a == CombatHandAnswer.Hold && !_st.HoldNoStrike) { _st.HoldNoStrike = true; _st.HoldStartAt = now; _st.HoldRetryTries = 0; }
        else if (a == CombatHandAnswer.FleeRetry && !_st.FleeRetry) { _st.FleeRetry = true; _st.FleeRetryAt = now; _st.FleeRetryTries = 0; _st.FleeRetries++; }
        else if (a == CombatHandAnswer.FightOn) { _st.TargetHpAt = now; return BodyInput.Idle; }   // fights on from the next frame (as before 2c-p); 재검수 B3: the progress clock again (as the fightOn row)
        else return BodyInput.Idle;   // the answer already runs
        AIPlayerSpikeMod.Log($"COMBAT-SCRIPT answer fight=#{_st.FightN} branch=cannotflee answer={a} leave='{why}' cannotFlee='{_st.CannotFleeWhy}' cat={AICombatHandoff.Word(_st.Category)} weapon=slot{_st.MeleeSlot} — no way to run: {(a == CombatHandAnswer.Hold ? "the body holds (dodge, no strike)" : "the flight is tried again every " + CombatScriptParams.Default.FleeRetrySeconds.ToString("F0") + "s (fleeRetry), a melee wind-up dodged meanwhile")} (P1a 3.5.1-4: not released)");
        return BodyInput.Idle;
    }

    // P1a (3.5.1-4): the flight tried again (FleeRetry) every FleeRetrySeconds — the 'cannot flee' hold is lifted for the try; true:
    // a way was found, the body runs from this frame
    private bool FleeRetryGo(World server, Entity player, AICombatSense.Reads sense, AICombatSense.Foe target, float now)
    {
        var P = CombatScriptParams.Default;
        // 검수 1 S5: the try's gap doubles (1, 2, 4 s at most) and a failed try writes no line (the answer line said it once)
        if (now - _st.FleeRetryAt < AICombatScript.FleeRetryGap(_st.FleeRetryTries, P)) return false;
        _st.FleeRetryAt = now; _st.CannotFleeUntil = -1f; _st.FleeRetryTries++;
        if (AICombatRules.CannotFleeNow(sense, _st, now, true) || !FleeCanStart(server, player, sense, target, _st, now, true)) return false;
        _st.FleeRetry = false; _st.FleeOrder = true;
        AIPlayerSpikeMod.Log($"COMBAT-SCRIPT fleeRetry go fight=#{_st.FightN} e={(target != null ? target.E.Index : -1)} — a way to run was found: the flight starts (why='{_st.FleeWhy}')");
        return true;
    }

    // 재검수 I5: a hold with no melee weapon (or a jump kind's hold) tries the flight again once the 15 s 'cannot flee' hold is over,
    // then 1 → 2 → 4 s apart (as FleeRetry); a way found: the hold ends and the body runs
    private bool HoldRetryGo(AICombatSense.Reads sense, AICombatSense.Foe target, float now, World server, Entity player)
    {
        var P = CombatScriptParams.Default;
        if (!AICombatScript.HoldRetryDue(_st, now, P)) return false;
        _st.HoldRetryAt = now; _st.HoldRetryTries++; _st.CannotFleeUntil = -1f;
        if (AICombatRules.CannotFleeNow(sense, _st, now, true) || !FleeCanStart(server, player, sense, target, _st, now, true)) { if (!_st.FleePending(now)) _st.LatchCannotFlee(_st.CannotFleeWhy, now, P); return false; }   // 검수 3 M4: the last way still searched — the short wait stays
        _st.HoldNoStrike = false; _st.FleeOrder = true; _st.HoldRetryTries = 0;
        AIPlayerSpikeMod.Log($"COMBAT-SCRIPT holdRetry go fight=#{_st.FightN} e={(target != null ? target.E.Index : -1)} weapon=slot{_st.MeleeSlot} cat={AICombatHandoff.Word(_st.Category)} — a way to run was found: the hold ends, the flight starts (재검수 I5)");
        return true;
    }

    private BodyInput Step(World server, Entity player, float now)
    {
        var P = CombatScriptParams.Default;
        if (_firstTick < 0f)
        {
            _firstTick = now;
            AIPlayerSpikeMod.Log($"COMBAT-MEASURE entry fight=#{_st.FightN} why={Why.Replace(' ', '_')} fightSeenToStart={StartTime - _st.FightSeenAt:F3}s startToFirstTick={now - StartTime:F3}s (fightSeen = the first brain frame that saw this fight on)");
        }
        if (!AITestSwitches.CombatScript) return EndSelf(CombatSelfEnd.SwitchOff, "전투 스크립트 스위치 꺼짐");
        if (!AIBrain.CombatModeOn || AIBrain.CombatModeNumber != _st.FightN) return EndSelf(CombatSelfEnd.ModeEnded, "전투 모드 끝");
        if (_st.Released) return EndSelf(CombatSelfEnd.Released, "내려놓음: " + _st.ReleaseWhy);
        if (_st.SafetyHeld && !_st.InCharge) return EndSelf(CombatSelfEnd.Released, "안전판으로 놓음(다시 맡을 수 있음): " + _st.HeldWhy);   // 2c-p: held, the hook takes it again when the valve passes
        if (AICombatSwitch.Watch)
        {
            _st.Release("지켜보기로 바뀜(combatwatch.on)", now, true);   // 검수 1 S6: a test switch's release is no leave's to lift
            return EndSelf(CombatSelfEnd.Released, "내려놓음: " + _st.ReleaseWhy);
        }
        // which body: the measure mode's program, or the fighting body
        if (!AICombatSwitch.Measure) return Fight(server, player, now);
        if (_planVersion != AICombatSwitch.PlanVersion)
        {
            FlushSegment(now);
            if (_planVersion != -1) AICombatSense.NewStretch(AICombatSense.Cur, now);   // a new measure line mid-fight: its summary and cost start here
            _planVersion = AICombatSwitch.PlanVersion; _plan = AICombatSwitch.Plan; _progAt = now;
            _backSince = -1f; _backHomeSet = false; _backHoming = false; _sideOn = false; _seg = -1; _lineSet = false; _onceStage = 0; _eatStage = 0; _turn = 0; _mvAt = -1f; ClearWalkFlags();
            _st.Stance = "측정: " + _plan.Text;
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT program fight=#{_st.FightN} measure='{_plan.Text}'");
        }

        var sense = AICombatSense.Frame(server, player, now);
        var target = Target(sense);
        // the release doors (review 2, 2.1-1; design 2.3 '위협 없음' 가)
        _st.Progress(target != null ? target.E.Index : -1, target != null ? target.Hp : -1, sense.HurtNow || sense.LastHurtAt == now, now);
        if (_st.Stuck(now, P, _plan.Door))
        {
            _st.Release($"진척 없음 {_st.StuckFor(now):F0}초(대상 체력 그대로이고 나도 안 맞음)", now);
            return EndSelf(CombatSelfEnd.Released, "내려놓음: " + _st.ReleaseWhy);
        }
        if (_st.NoThreatHurt(_st.Threats == 0 && target == null, AIVitals.HurtRecently(AIBaseGuard.HurtSeconds, now), now, P))
        {
            _st.Release($"위협 적 없이 {P.NoThreatHurtSeconds:F0}초 동안 맞음", now);
            return EndSelf(CombatSelfEnd.Released, "내려놓음: " + _st.ReleaseWhy);
        }

        switch (_plan.Mode)
        {
            case CombatMeasurePlan.Back: return Back(server, player, now, sense, target);
            case CombatMeasurePlan.Side: return Side(server, player, now, sense, target);
            case CombatMeasurePlan.Swing: return Swing(server, player, now, sense, target);
            case CombatMeasurePlan.Once: return Once(server, player, now, sense, target);
            case CombatMeasurePlan.Eat: return Eat(server, player, now, sense, target);
            default: return Stand(sense, target);
        }
    }

    // The enemy the body works on: the held one (the fight was taken against it) while the sense reads it, else the nearest
    // threat of the last heavy observation, else the nearest melee enemy that targets me.
    private static AICombatSense.Foe Target(AICombatSense.Reads sense)
    {
        var held = AIBrain.CombatScriptHeld;
        if (held != Entity.Null && sense.By.TryGetValue(held, out var h)) return h;
        return sense.Nearest(f => AIBrain.CombatScriptIsThreat(f.E)) ?? sense.Nearest(f => f.Kind.Melee && f.TargetsMe);
    }

    // ---- the fighting body (1b-2). Core/AICombatBody.Step decides; here: the reads into it, the walk on the map, the hand,
    // the lines (a state change, every swing's start with the strike gate), the release doors and the interim rule.
    private BodyInput Fight(World server, Entity player, float now)
    {
        if (_st.FleeOrder) return Flee(server, player, now);   // 2a-2: a rule's leave runs away (AICombatScriptSkill.Flee.cs)
        var P = CombatScriptParams.Default;
        var em = server.EntityManager;
        var sense = AICombatSense.Frame(server, player, now);
        var target = Target(sense);
        if (HoldRetryGo(sense, target, now, server, player)) return Flee(server, player, now);   // 재검수 I5
        // ⑥r (여러 마리 원거리 design 3.1판 3.9, 재검수 R2): the many body — before the 1:1 flight-retry block (it tries the flight itself);
        // a shift between 1:1 and ⑥r (the hook's CategoryShift) is followed first (the hand, the held enemy)
        if (ManyShiftSeen(server, player, sense, target, now)) return ManyFight(server, player, now, sense, target);
        // P1a (3.5.1-4): the flight tried again — found: it runs; meanwhile a kind with no melee attack read is walked away from
        // (검수 1 B1: a melee kind's wind-up is dodged by the melee body below, which never closes in while trying again)
        if (_st.FleeRetry)
        {
            if (FleeRetryGo(server, player, sense, target, now)) return Flee(server, player, now);
            // 검수 1 S9: the enemy turned away (not targeting me for HoldOffTargetSeconds) — the stretch ends, as the hold's
            if (target != null && AICombatScript.OffTarget(target.TargetsMe, target.TargetsMeAt, StartTime, now, P))   // 결함 4: from this take on
            {
                _st.EscapeEnd(now);
                AIPlayerSpikeMod.Log($"COMBAT-SCRIPT fleeRetry end fight=#{_st.FightN} e={target.E.Index} why=offTarget — the enemy turned away for {P.HoldOffTargetSeconds:F0}s: the stretch ends (not a release)");
                return EndSelf(CombatSelfEnd.Released, "다시 시도 끝: 적이 나를 노리지 않음");
            }
            if (target != null && (target.Kind == null || !target.Kind.Melee))
            {
                var bw = BodyInput.Idle;
                // R 몸 (설계 3.3 R): a straight shot is stepped out of first (then the walk away again)
                if (RangeDodge(server, player, now, sense, "retry", out float2 rdm))
                {
                    // 검수 8 I3: holding clear — the walk away goes on while it keeps me out of the line
                    float2 away = sense.Me.xz - target.Pos.xz;
                    float2 rwant = _rLast.Waits ? (RangeKeepsClear(sense, away) ? away : float2.zero) : rdm;
                    bw.move = math.lengthsq(rwant) > 1e-6f ? Walk(server, player, sense, rwant, now) : float2.zero; bw.face = math.lengthsq(bw.move) > 1e-6f ? bw.move : AIBody.DirTo(sense.Me, target.Pos.xz); _st.Stance = "달아남 다시 시도: 탄 비킴"; return bw;
                }
                bw.move = Walk(server, player, sense, sense.Me.xz - target.Pos.xz, now);
                bw.face = math.lengthsq(bw.move) > 1e-6f ? bw.move : AIBody.DirTo(sense.Me, target.Pos.xz);
                _st.Stance = "달아남 다시 시도";
                return bw;
            }
        }
        // 2d-1a (design-2d.md 개정 2): a target of the charge body's kind is fought by it (AICombatScriptSkill.Commit.cs) — the
        // doors, the weapon, the escape rows and the eat below are the same; only the body differs
        bool commit = CommitKind(target); int chargeN = 0;
        var cview = commit ? CommitView(target, player, out chargeN) : null;
        if (!commit && _st.CommitBody.TrackN >= 0) CommitFlush(now, sense.HurtNow || sense.LastHurtAt == now, target == null ? "the brute is gone" : "another target");   // live-2d1a-2 결함 C
        if (!_bodyStarted)
        {
            _bodyStarted = true; _st.Stance = "싸움"; _swingSeqSaid = AIMotion.SwingSeq;
            if (!commit && !_st.Ranged) AIPlayerSpikeMod.Log($"COMBAT-SCRIPT program fight=#{_st.FightN} body=fight weapon=slot{_st.MeleeSlot} K={P.K:F2} victimHitDelay={P.VictimHitDelay:F2}s startDelay={P.StartDelay:F2}s swingReach={P.SwingReach:F2} walk={P.Walk:F1}");
        }
        bool hurt = sense.HurtNow || sense.LastHurtAt == now;
        _st.Progress(target != null ? target.E.Index : -1, target != null ? target.Hp : -1, hurt, now);
        if (_st.Stuck(now, P))
        {
            string sw = $"진척 없음 {_st.StuckFor(now):F0}초(대상 체력 그대로이고 나도 안 맞음)";
            // 2c-p (design 8.3): a melee fight with no progress runs away (no way to run: it fights on) — not handed back
            // review-2cp 중-1: once per fight — the next no-progress door releases (2b), so a fight with no way out does not hold
            // the member (and its craft / gather) for ever
            // 재검수 B3: a ⑦b fight answers every no-progress door (it is never released to the decision model)
            if (AICombatScript.StuckAnswerDue(_st.StuckAnswers, _st.Category, P) && AICombatHandoff.Answer(CombatHandBranch.Stuck, _st.Category) == CombatHandAnswer.Flee)
            {
                _st.StuckAnswers++;
                AIPlayerSpikeMod.Log($"COMBAT-SCRIPT answer fight=#{_st.FightN} branch=stuck answer=flee why='{sw}' cat={AICombatHandoff.Word(_st.Category)} (stuck answers {_st.StuckAnswers}) — the script runs away (design 8.3; no way to run: it fights on)");
                return Leave(server, player, sense, target, sw, now, false, true);
            }
            _st.Release(sw + (_st.StuckAnswers >= P.MaxStuckAnswers ? $" (진척 없음 답 {_st.StuckAnswers}번 뒤)" : ""), now);
            return EndSelf(CombatSelfEnd.Released, "내려놓음: " + _st.ReleaseWhy);
        }
        // 2c-p (design 8.3 fleerest) / review-2cp 상-2: the hold body (dodge and bait, no strike) ends at the first hit on me or after
        // HoldMaxSeconds — the fighting body strikes then; the enemy turned to a mate (not targeting me for HoldOffTargetSeconds):
        // the fight is let go. The rest (no new health flight) lasts while AICombatFlee.FleeRest holds.
        if (_st.HoldNoStrike)
        {
            string end = hurt ? "hit" : now - _st.HoldStartAt >= P.HoldMaxSeconds ? "cap" : null;
            if (!_st.HasArm) end = null;   // P1a: a hold with no melee weapon (the 'cannot flee' answer) does not end in a strike
            if (end != null)
            {
                _st.EndHold(now);
                AIPlayerSpikeMod.Log($"COMBAT-SCRIPT hold end fight=#{_st.FightN} e={_st.HeldId} why={end} hp={sense.Hp} after {now - _st.HoldStartAt:F1}s — {(end == "hit" ? "hit while holding" : $"the hold's {P.HoldMaxSeconds:F0}s")}: the fighting body strikes (no new health flight while the rest lasts)");
            }
            else if (target != null && AICombatScript.OffTarget(target.TargetsMe, target.TargetsMeAt, StartTime, now, P))   // 결함 4: from this take on
            {
                // P1a (G7): the end of this stretch of the fight, not a release — when it targets this character again it is a new take
                _st.EscapeEnd(now);
                AIPlayerSpikeMod.Log($"COMBAT-SCRIPT hold end fight=#{_st.FightN} e={_st.HeldId} why=offTarget — the enemy turned away from this character for {P.HoldOffTargetSeconds:F0}s: the stretch ends (P1a G7: not a release; a new take when it targets this character again)");
                return EndSelf(CombatSelfEnd.Released, $"버팀 끝: 적이 {P.HoldOffTargetSeconds:F0}초 넘게 나를 노리지 않음");
            }
        }
        if (_st.RestNoHealthLeave && now - _holdAt >= P.RuleSeconds)
        {
            _holdAt = now;
            if (!AIBrain.CombatScriptFleeRestNow(_st.HeldId, sense.Hp, now))
            {
                bool wasHold = _st.HoldNoStrike;
                _st.EndHold(now); _st.RestNoHealthLeave = false;
                AIPlayerSpikeMod.Log($"COMBAT-SCRIPT hold end fight=#{_st.FightN} e={_st.HeldId} why=rest hp={sense.Hp}: the health flight's rest is over (health rose, or {P.HealthFleeRestSeconds:F0}s passed) — {(wasHold ? "the body strikes again, " : "")}the health leaves act again");
            }
        }
        if (_st.NoThreatHurt(_st.Threats == 0 && target == null, AIVitals.HurtRecently(AIBaseGuard.HurtSeconds, now), now, P))
        {
            _st.Release($"위협 적 없이 {P.NoThreatHurtSeconds:F0}초 동안 맞음", now);
            return EndSelf(CombatSelfEnd.Released, "내려놓음: " + _st.ReleaseWhy);
        }
        // what this fight has shown: its hit on me (a drop the measure put on its attack this frame), mine on it
        if (target != null && sense.Measure.LastHitFoe == target.E.Index && sense.Drop > _st.OneHitSeen) _st.OneHitSeen = sense.Drop;
        if (target != null)
        {
            // 2d-1a (제안 14): a capped charging kind's hits count into the seen mean only in its window (out of it a swing deals 1)
            if (_lastTarget == target.E && _lastTargetHp > target.Hp) { int dealt = _lastTargetHp - target.Hp; if (dealt > _st.PerSwingSeen) _st.PerSwingSeen = dealt; if (AICombatCommit.CountsSeen(commit, cview != null && cview.capOff)) { _st.MyHitSum += dealt; _st.MyHitN++; } }
            _lastTarget = target.E; _lastTargetHp = target.Hp;
        }
        float fromTake = math.distance(sense.Me.xz, new float2(_st.TakeX, _st.TakeY));
        if (fromTake > _st.MaxFromTake) _st.MaxFromTake = fromTake;
        // 2b: the weapon (AICombatScriptSkill.Kit.cs) — a bag pick into the hotbar, a broken / gone one picked again, before the
        // escape rows (with a spare the 'weapon-broken' row never sees a broken weapon)
        // 원거리 R1: the ranged weapon kept instead while the body shoots (S/AICombatScriptSkill.Shoot.cs KeepRanged — a switch to melee goes on below)
        string noArm = _st.Ranged ? KeepRanged(server, player, sense, target, now) : KeepWeapon(server, player, target, now);
        if (noArm != null) return Leave(server, player, sense, target, "무기 — " + noArm, now);
        // 2a-1: the escape decision point (Core/AICombatDecide.Escape — design 3.1 이탈, reckoned by Core/AICombatFacts.cs; stage 5:
        // the question Q2). A leave for a health reason acts only with CombatScriptParams.InterimReleaseOn (on since 2026-11-15,
        // 사용자 결정 "켬": it runs away through Leave, or fights on when it cannot flee; off from 1b-2 to then: a hit did
        // not end the script's fight; a down is recorded).
        if (target != null && now - _interimAt >= P.RuleSeconds)
        {
            _interimAt = now;
            var call = AICombatRules.Escape(server, player, target, sense, _st, now);
            if (call.Health && _st.RestNoHealthLeave) call = CombatCall.None;   // 2c-p: the hold body does not run for health again (that loop is what the rest stops); other leaves act
            // P1a (3.5.1-4): the 'cannot flee' answer already runs — the flight tried again tries by itself; a hold with no melee weapon
            // asks again when the 15 s 'cannot flee' hold is over (no idle frame every RuleSeconds meanwhile)
            if (call.Health && (_st.FleeRetry || _st.HoldNoStrike && !_st.HasArm && _st.CannotFlee(now))) call = CombatCall.None;
            if (AICombatDecide.Acts(call, P)) return Leave(server, player, sense, target, "이탈 규칙 — " + call.Why + " (규칙 " + call.Rule + ")", now, call.Health);
        }

        // 2b: the eat (AICombatScriptSkill.Kit.cs) — while it runs the hand holds the food and the primary is let go; the body
        // still steps (a wind-up is dodged while eating)
        var eat = EatStep(server, player, sense, target, now);

        // 원거리 R1: the body with the ranged weapon (S/AICombatScriptSkill.Shoot.cs)
        // 원거리 R2: the melee weapon in the hand now — back to the ranged one (E1: far for 1 s and coming; 4.3 row 5: careful)
        if (!_st.Ranged && !commit && ToRangedMaybe(server, player, sense, target, now)) { }
        if (_st.Ranged && !commit) return ShootFight(server, player, now, sense, target, eat, hurt, commit);   // R2: a charger is the charge body's, with its Keep shots (CommitFight)
        // the hand: the melee slot (2b: AICombatDecide.PickWeapon at the take, again when it breaks or the target changes)
        _slot = _st.MeleeSlot;
        bool handReady = !eat.Active && _slot >= 0 && _slot < 10 && AIBody.HeldHotbarSlot(em, player) == _slot;
        float swingLeft = 0f, swingLen = 0f;
        try { AIMotion.Swing(server, player, out swingLeft, out swingLen, out _); } catch { }
        if (swingLen > 0f) _swingLen = swingLen;
        if (commit) return CommitFight(server, player, now, sense, target, cview, chargeN, eat, handReady, swingLeft, _swingLen > 0f ? _swingLen : P.SwingSeconds, hurt);   // 2d-1a: the charge body
        if (JumpKind(target)) return JumpFight(server, player, now, sense, target, eat, handReady, swingLeft, hurt);   // P2 (전투 전종 설계 3.3 J): the jump body
        var bin = new CombatBodyIn
        {
            Now = now, MeX = sense.Me.x, MeY = sense.Me.z, HasTarget = target != null,
            FoeX = target != null ? target.Pos.x : 0f, FoeY = target != null ? target.Pos.z : 0f,
            Foe = target != null ? AICombatSense.ReadOf(target, sense, now) : default,
            Zone = target != null ? target.Zone : 0f, TargetsMe = target != null && target.TargetsMe,
            SwingLeft = swingLeft, SwingLen = _swingLen > 0f ? _swingLen : P.SwingSeconds, HandReady = handReady,
            Ground = target != null ? GroundNow(server, player, sense, now) : null,
            NoStrike = _st.HoldNoStrike,   // 2c-p: the hold body (dodge and bait only)
        };
        if (_st.FleeRetry || _st.FleePending(now)) bin.NoStrike = true;   // P1a (3.5.1-4): the flight tried again — dodge, no strike; 검수 3 M4: and while the last way is still searched (a leave waits for it)
        var o = AICombatBody.Step(bin, _body, P);
        _st.Dodging = o.State == CombatBodyState.Dodge;   // P2 (I9a): a safety refusal waits for the dodge's end
        _st.JumpKeepingAway = false;
        // 검수 1 B1: trying the flight again never baits — outside a dodge the body keeps out of the zone (+ RetryKeepPad) and stands
        if (_st.FleeRetry && target != null) AICombatScript.RetryKeepOut(ref o, sense.Me.x, sense.Me.z, target.Pos.x, target.Pos.z, AICombatScript.RetryKeepZone(target.Zone, target.Kind != null ? target.Kind.RangeMax : 0f, target.Blocked, P), P);   // TPC 실기 결함 1: a ranged enemy with its line open — out of its range
        // R 몸 (설계 3.3 R, AICombatScriptSkill.Range.cs): a straight shot's side step over the body (the fight, the hold, the flight tried
        // again); while none is on, the walk toward a shooter goes 35° off its line
        RangeOver(server, player, now, sense, target, ref o, _st.FleeRetry ? "retry" : _st.HoldNoStrike ? "hold" : "fight");
        if (o.State != _bodySaid)
        {
            _bodySaid = o.State; _turn = 0; StopWalk(); ClearWalkFlags();
            _st.Stance = "싸움: " + o.State;
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT body fight=#{_st.FightN} state={o.State} dist={(target != null ? target.Dist.ToString("F2") : "-")} foePhase={(target != null ? target.Phase : 0)} nextWindupIn={o.NextTell:F3}s({o.NextSrc}) lead={o.Lead:F3} gate={o.Gate:F3} open={(o.GateOpen ? 1 : 0)}{(o.State == CombatBodyState.Dodge ? $" dodgeAlt={AICombatScript.AltTurnsDeg[o.DodgeAlt]:F0}°" : "")} targetsMe={(bin.TargetsMe ? 1 : 0)} hp={sense.Hp} foeHp={(target != null ? target.Hp : 0)}");
        }
        // a swing of mine started: with the gate as it was when the primary was held for it (the frame before)
        if (AIMotion.SwingSeq != _swingSeqSaid)
        {
            _swingSeqSaid = AIMotion.SwingSeq;
            // 검수 S1: only a timer start with the body's weapon in the hand and no eat running is my swing
            if (_bodyStarted && _st.Swings >= 0 && AICombatDecide.CountsAsSwing(AIBody.HeldHotbarSlot(em, player), _slot, eat.Active || _ceStage == 1))
            {
                _st.Swings++;
                bool under = !_lastOut.GateOpen;
                if (under) _st.SwingsUnderGate++;
                bool overTick = AICombatBody.UnderGateOverTick(_lastOut, P);
                if (overTick) _st.SwingsUnderGateOverTick++;
                AIPlayerSpikeMod.Log($"COMBAT-SCRIPT swing start=@{sense.T:F3} fight=#{_st.FightN} e={(target != null ? target.E.Index : -1)} dist={(target != null ? target.Dist.ToString("F2") : "-")} foePhase={(target != null ? target.Phase : 0)} nextWindupIn={_lastOut.NextTell:F3}s src={(_lastOut.NextSrc ?? "")} lead={_lastOut.Lead:F3} gate={_lastOut.Gate:F3} underGate={(under ? 1 : 0)} underGateOverTick={(overTick ? 1 : 0)} swingLen={_swingLen:F3}s (the gate values are of the frame before: when the primary was held for this swing)");
            }
        }
        _lastOut = o;
        EatLock(server, player, o, handReady, swingLeft, swingLen, now);   // 2b: the attack lockout after an eat (measured)
        var bi = BodyInput.Idle;
        if (eat.Active) bi.slot = eat.Slot; else if (_slot >= 0 && _slot < 10) bi.slot = _slot;
        bi.face = new float2(o.FaceX, o.FaceY);
        bi.primary = o.Primary && !eat.Active;
        if (now == _shSwapAt) bi.primary = false;   // 원거리 R1 (R0 M6): the frame of the bow → sword swap lets go (held, the bow fires once more and the sword waits 0.5 s)
        bi.secondary = eat.Active && eat.Secondary;
        var want = new float2(o.MoveX, o.MoveY);
        if (math.lengthsq(want) > 1e-6f) bi.move = Walk(server, player, sense, want, now); else StopWalk();
        return bi;
    }

    // ---- the common pieces
    private static BodyInput Stand(AICombatSense.Reads sense, AICombatSense.Foe target)
    {
        var bi = BodyInput.Idle;
        if (target != null) bi.face = AIBody.DirTo(sense.Me, target.Pos.xz);
        return bi;
    }

    // the walk map, with one line the first time this skill walks: how open the place is (a measuring walk needs free runs)
    private CombatGround GroundNow(World server, Entity player, AICombatSense.Reads sense, float now)
    {
        var g = AICombatSense.Ground(server, player, sense, now);
        if (!_groundSaid && g.Built)
        {
            _groundSaid = true;
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT ground fight=#{_st.FightN} at ({sense.Me.x:F1},{sense.Me.z:F1}): open cells {g.OpenCount}/{(2 * g.Half + 1) * (2 * g.Half + 1)} of the {2 * g.Half + 1}x{2 * g.Half + 1} around me; free runs (tiles, up to {g.Half}) {g.RunsText(sense.Me.x, sense.Me.z, g.Half)}");
        }
        return g;
    }

    // A straight walk along `want`, checked on the walk map: a step whose cell ahead is not open (a tile that cannot be walked,
    // an object, a shut door) or a walk that does not move (0.3 s under 0.1 tiles: a blast zone's stop, something unseen)
    // tries the next turn (±45°, ±90°; review 2, 2.1-4). What happened is kept in _wkTurned / _wkBlocked / _wkNoMove and the
    // first refusing cell in _wkRefused until the caller clears them (such a walk is no clean sample).
    // alts: how many of AICombatScript.AltTurnsDeg may be tried (5: straight, ±45°, ±90°; 3: no ±90° — a charge side step)
    private float2 Walk(World server, Entity player, AICombatSense.Reads sense, float2 want, float now, int alts = 5)
    {
        if (math.lengthsq(want) < 1e-6f) return float2.zero;
        var P = CombatScriptParams.Default;
        var me = sense.Me;
        want = math.normalize(want);
        if (_mvAt < 0f) { _mvAt = now; _mvFrom = me; }
        else if (now - _mvAt >= 0.3f)
        {
            if (math.distance(me.xz, _mvFrom.xz) < 0.1f)
            {
                _turn = (_turn + 1) % AICombatScript.AltTurnsDeg.Length; _wkNoMove = true;
                if (_noMoveLogs++ < 5) AIPlayerSpikeMod.Log($"COMBAT-SCRIPT nomove: walked 0.3 s without moving 0.1 tiles at ({me.x:F2},{me.z:F2}) toward ({want.x:F2},{want.y:F2}); next turn {AICombatScript.AltTurnsDeg[_turn]:F0}°");
            }
            _mvAt = now; _mvFrom = me;
        }
        var g = GroundNow(server, player, sense, now);
        for (int i = 0; i < AICombatScript.AltTurnsDeg.Length; i++)
        {
            int alt = (_turn + i) % AICombatScript.AltTurnsDeg.Length;
            if (alt >= alts) continue;
            AICombatScript.Turn(want.x, want.y, alt, out float x, out float y);
            if (g.StepOk(me.x, me.z, x, y, P.StepLook, out int bx, out int by, out byte why)) { if (alt != 0) _wkTurned = true; return new float2(x, y); }
            if (alt == 0 && _wkRefused == "") _wkRefused = AICombatSense.CellText(server, bx, by, why);
        }
        _wkBlocked = true;
        return float2.zero;
    }
    private void StopWalk() { _mvAt = -1f; }
    private void ClearWalkFlags() { _wkTurned = false; _wkBlocked = false; _wkNoMove = false; _wkRefused = ""; }
    private string WalkFlagsText() => $"turned={(_wkTurned ? 1 : 0)} blocked={(_wkBlocked ? 1 : 0)} nomove={(_wkNoMove ? 1 : 0)}{(_wkRefused != "" ? " refused=" + _wkRefused : "")}";

    // The weapon in the hand: the hotbar's melee slot picked when the fight was taken (1b-2 — the 1b-1 run held the ranged
    // tome the decision model had chosen for itself and never swung). false: not in the hand yet (wait is the input meanwhile).
    private bool HandReady(World server, Entity player, float now, AICombatSense.Reads sense, AICombatSense.Foe target, out BodyInput wait)
    {
        wait = Stand(sense, target);
        _slot = _st.MeleeSlot;
        if (_slot >= 10) { int h = AICombatArms.ToHotbar(server, player, _slot, -1, -1, out string mv); AIPlayerSpikeMod.Log($"COMBAT-SCRIPT hand: the pick in bag slot {_slot} {(h >= 0 ? "moved: " + mv : "has no hotbar room: this program stands")}"); _st.MeleeSlot = _slot = h; }   // 2b: a bag pick
        if (_slot < 0) { if (!_handSaid) { _handSaid = true; AIPlayerSpikeMod.Log("COMBAT-SCRIPT hand: no melee weapon in the hotbar; this program stands"); } return false; }
        if (!_handSaid) { _handSaid = true; AIPlayerSpikeMod.Log($"COMBAT-SCRIPT hand: slot {_slot} {AIBody.SlotItem(server, player, _slot, out _)}"); }
        wait.slot = _slot;
        return AIBody.HeldHotbarSlot(server.EntityManager, player) == _slot;
    }

    // A swing of mine started: the enemy's cooldown then and where that number comes from (design 8.2 ⑤).
    private void SwingLine(AICombatSense.Reads sense, AICombatSense.Foe target, float now)
    {
        if (AIMotion.SwingSeq == _swingSeqSaid) return;
        _swingSeqSaid = AIMotion.SwingSeq;
        if (target == null) { AIPlayerSpikeMod.Log($"COMBAT-SCRIPT swing start=@{sense.T:F3} foe=- (no target in the sense)"); return; }
        var r = AICombatSense.ReadOf(target, sense, now);
        float next = AICombatScript.NextTellIn(r, out string src);
        AIPlayerSpikeMod.Log($"COMBAT-SCRIPT swing start=@{sense.T:F3} e={target.E.Index} dist={target.Dist:F2} foePhase={target.Phase} nextWindupIn={next:F3}s src={src} (cooldownLeft={target.CooldownLeft:F3} phaseLeft={target.PhaseLeft:F3} dataCooldownMin={target.Kind.CooldownMin:F2}; -1 = not read) swingLen={_swingLen:F3}s");
    }

    // ---- back: on a wind-up, walk straight away until the attack is over; then one line that says whether that walk was
    // clean (attack number n = the attackend line's n). Between attacks: back toward where the program started, only
    // while the enemy cannot start an attack soon (its cooldown runs, or it is well outside its zone).
    private BodyInput Back(World server, Entity player, float now, AICombatSense.Reads sense, AICombatSense.Foe target)
    {
        var bi = Stand(sense, target);
        if (!_backHomeSet) { _backHome = sense.Me; _backHomeSet = true; }
        bool attacking = target != null && target.Phase > 0;
        if (!attacking)
        {
            if (_backSince >= 0f)
            {
                bool clean = !_wkTurned && !_wkBlocked && !_wkNoMove && !_backHomingAtTell;
                AIPlayerSpikeMod.Log($"COMBAT-MEASURE backwalk e={_backE} n={_backN} clean={(clean ? 1 : 0)} {WalkFlagsText()} walkingHomeAtTell={(_backHomingAtTell ? 1 : 0)} home={math.distance(sense.Me.xz, _backHome.xz):F1} tiles away at=({sense.Me.x:F1},{sense.Me.z:F1})");
                _backSince = -1f; _turn = 0; StopWalk(); ClearWalkFlags();
            }
            bool far = math.distance(sense.Me.xz, _backHome.xz) > 0.6f;
            bool quiet = target != null && (target.CooldownLeft > 0.15f || target.Dist > target.Zone + 1f);
            // (the walk's flags are not cleared here on every frame — the refusing cell's text is made once; the next attack clears them)
            if (far && quiet) { bi.move = Walk(server, player, sense, _backHome.xz - sense.Me.xz, now); _backHoming = math.lengthsq(bi.move) > 1e-6f; }
            else { if (_backHoming) StopWalk(); _backHoming = false; }
            return bi;
        }
        if (_backSince < 0f)
        {
            // a new attack: straight away again whatever the last one's walk met
            _backSince = now; _backE = target.E.Index; _backN = sense.Measure.AttackNo(_backE);
            _backHomingAtTell = _backHoming; _backHoming = false; _turn = 0; StopWalk(); ClearWalkFlags();
        }
        if (now - _backSince >= math.max(0f, _plan.Arg)) bi.move = Walk(server, player, sense, sense.Me.xz - target.Pos.xz, now);
        return bi;
    }

    // ---- side: stand through the wind-up; from `Arg` seconds before its end (default 0: from its end) walk at a right angle to
    // the line from the enemy — the side whose free run is longer — until the attack is over. One line per attack.
    private BodyInput Side(World server, Entity player, float now, AICombatSense.Reads sense, AICombatSense.Foe target)
    {
        var bi = Stand(sense, target);
        bool attacking = target != null && target.Phase > 0;
        if (!attacking)
        {
            if (_sideOn)
            {
                bool clean = _sideWalked && !_wkTurned && !_wkBlocked && !_wkNoMove;
                AIPlayerSpikeMod.Log($"COMBAT-MEASURE sidewalk e={_backE} n={_backN} clean={(clean ? 1 : 0)} walked={(_sideWalked ? 1 : 0)} startedWithWindupLeft={_sideStartLeft:F3}s {WalkFlagsText()} at=({sense.Me.x:F1},{sense.Me.z:F1})");
                _sideOn = false; _turn = 0; StopWalk(); ClearWalkFlags();
            }
            return bi;
        }
        if (!_sideOn)
        {
            _sideOn = true; _sideWalked = false; _sideStartLeft = -1f; _backE = target.E.Index; _backN = sense.Measure.AttackNo(_backE); _turn = 0; StopWalk(); ClearWalkFlags();
            // the side: at a right angle to enemy → me, toward the longer free run
            float2 away = math.normalizesafe(sense.Me.xz - target.Pos.xz, new float2(1f, 0f));
            var a = new float2(-away.y, away.x); var b = -a;
            var g = GroundNow(server, player, sense, now);
            _sideDir = g.FreeRun(sense.Me.x, sense.Me.z, a.x, a.y, 4f) >= g.FreeRun(sense.Me.x, sense.Me.z, b.x, b.y, 4f) ? a : b;
        }
        bool go = target.Phase == 2 || (target.Phase == 1 && target.PhaseLeft >= 0f && target.PhaseLeft <= math.max(0f, _plan.Arg));
        if (go)
        {
            if (!_sideWalked) { _sideWalked = true; _sideStartLeft = target.Phase == 1 ? target.PhaseLeft : 0f; }
            bi.move = Walk(server, player, sense, _sideDir, now);
        }
        return bi;
    }

    // ---- swing: 1.0 s legs — out walking, back swinging, on (the same way) walking, back swinging. The line is the
    // direction with the longest free run on the walk map when the program starts; a leg whose way is shorter than it needs
    // takes the freest direction instead (said on its line; only a walking leg asks — a swinging leg goes back over the
    // ground the walk just covered). The body faces the way it walks. The primary is held only while the enemy is not right
    // in front (a kill would end the run). The swinging legs are the ones that turn round, so the chasing enemy is in front
    // when they start (구현 검수 1b-1 A1): the frames in which the primary was let go are LEFT OUT of the measured window
    // (their time is said as heldBack=), and what is left counts when it is 0.5 s or more — I walk past the enemy in
    // 0.2~0.35 s. What is measured is the window after SegSkip: distance, seconds, the swings started in it, the seconds a
    // swing was running.
    private const float SegSeconds = 1.0f, SegSkip = 0.3f, AimTiles = 2.2f;
    private static readonly float2[] Dirs8 = { new float2(1, 0), new float2(1, 1), new float2(0, 1), new float2(-1, 1), new float2(-1, 0), new float2(-1, -1), new float2(0, -1), new float2(1, -1) };
    private float2 FreestDir(CombatGround g, float3 me, out float run)
    {
        float2 best = new float2(1f, 0f); run = -1f;
        foreach (var d in Dirs8) { float r = g.FreeRun(me.x, me.z, d.x, d.y, g.Half); if (r > run) { run = r; best = math.normalize(d); } }
        return best;
    }
    private BodyInput Swing(World server, Entity player, float now, AICombatSense.Reads sense, AICombatSense.Foe target)
    {
        var P = CombatScriptParams.Default;
        if (!HandReady(server, player, now, sense, target, out var wait)) { _progAt = now; return wait; }
        int seg = (int)((now - _progAt) / SegSeconds) % 4;
        bool swinging = seg == 1 || seg == 3;
        if (seg != _seg)
        {
            FlushSegment(now);
            var g = GroundNow(server, player, sense, now);
            if (!_lineSet) { _lineDir = FreestDir(g, sense.Me, out _); _lineSet = true; }
            float2 want = seg == 0 || seg == 3 ? _lineDir : -_lineDir;
            float need = math.min(g.Half - 1f, P.Walk * SegSeconds + 0.5f), have = g.FreeRun(sense.Me.x, sense.Me.z, want.x, want.y, g.Half);
            _legNote = "";
            if (!swinging && have < need)
            {
                float2 freest = FreestDir(g, sense.Me, out float run);
                if (run > have + 0.5f) { _legNote = $" leg=freest(run {run:F1}; the line's way had {have:F1} of {need:F1})"; want = freest; _lineDir = seg == 0 || seg == 3 ? freest : -freest; }
                else _legNote = $" leg=short(run {have:F1} of {need:F1})";
            }
            _legDir = want;
            _seg = seg; _segStart = now; _segDist = 0f; _segTime = 0f; _segSwingT = 0f; _segHeldBackT = 0f; _segHurt = false; _segHas = false; _segWin = false; _segSeq0 = AIMotion.SwingSeq; _segFrameT = now; _turn = 0; StopWalk(); ClearWalkFlags();
        }
        if (sense.HurtNow || sense.LastHurtAt == now) _segHurt = true;
        try { if (AIMotion.Swing(server, player, out _, out float len, out _) && len > 0f) _swingLen = len; } catch { }
        var bi = BodyInput.Idle;
        bi.slot = _slot;
        bi.move = Walk(server, player, sense, _legDir, now);
        bi.face = math.lengthsq(bi.move) > 1e-6f ? bi.move : _legDir;
        // not at the enemy: it is within AimTiles and in front of the way I face
        bool aimed = target != null && target.Dist < AimTiles && math.dot(math.normalizesafe(bi.face), math.normalizesafe(target.Pos.xz - sense.Me.xz)) > 0f;
        bool heldBack = swinging && aimed;
        bi.primary = swinging && !aimed;
        float frame = now - _segFrameT; _segFrameT = now;
        if (now - _segStart >= SegSkip)   // the turn-round and the start delay are not walking speed
        {
            if (heldBack) { _segHeldBackT += frame; _segHas = false; }   // a frame with the primary let go is not in the window; the next counted frame starts a new stretch
            else
            {
                if (_segHas)
                {
                    float dt = now - _segLastT;
                    _segDist += math.distance(sense.Me.xz, _segLast.xz); _segTime += dt;
                    if (AIMotion.SwingLeft > 0f) _segSwingT += dt;
                }
                if (!_segWin) { _segWin = true; _segSeq0 = AIMotion.SwingSeq; }   // the swings are counted in the same window as the time
                _segLast = sense.Me; _segLastT = now; _segHas = true;
            }
        }
        SwingLine(sense, target, now);
        return bi;
    }
    private void FlushSegment(float now)
    {
        if (_seg < 0 || !(_segWin || _segHeldBackT > 0f)) { _seg = -1; return; }
        bool swinging = _seg == 1 || _seg == 3;
        bool bad = _wkTurned || _wkBlocked || _wkNoMove;
        AIPlayerSpikeMod.Log("COMBAT-MEASURE " + _walk.Segment(swinging, _segDist, _segTime, _segHurt, bad, _segWin ? AIMotion.SwingSeq - _segSeq0 : 0, _segSwingT, _swingLen)
            + $" | why: {WalkFlagsText()} heldBack={_segHeldBackT:F2}s(primary let go near the enemy: left out of the window) measured={_segTime:F2}s swung={_segSwingT:F2}s dir=({_legDir.x:F2},{_legDir.y:F2}){_legNote}");
        _seg = -1; _segHas = false;
    }

    // ---- once: to swing reach, one swing, then stand
    private BodyInput Once(World server, Entity player, float now, AICombatSense.Reads sense, AICombatSense.Foe target)
    {
        var P = CombatScriptParams.Default;
        var em = server.EntityManager;
        if (_onceStage == 3 || (target == null && _onceStage < 2)) return Stand(sense, target);
        if (_onceStage == 0)
        {
            if (!HandReady(server, player, now, sense, target, out var wait)) return wait;
            var bi = wait;
            if (target.Dist > P.SwingReach - 0.1f) { bi.move = Walk(server, player, sense, target.Pos.xz - sense.Me.xz, now); return bi; }
            StopWalk();
            _onceStage = 1; _onceSeq0 = AIMotion.SwingSeq; _onceAt = now; _onceTarget = target.E; _onceHp0 = target.Hp;
        }
        if (_onceStage == 1)
        {
            var bi = Stand(sense, target); bi.slot = _slot; bi.primary = true;
            if (AIMotion.SwingSeq != _onceSeq0)
            {
                float len = 0f; try { AIMotion.Swing(server, player, out _, out len, out _); } catch { }
                _onceStage = 2; _onceT = sense.T; _swingLen = len;
                AIPlayerSpikeMod.Log($"COMBAT-MEASURE myswing start=@{sense.T:F3} press→start={now - _onceAt:F3}s swingLen={len:F3}s dist={(target != null ? target.Dist : -1f):F2} targetHp={_onceHp0}");
                SwingLine(sense, target, now);
                _onceAt = now;
                bi.primary = false;
            }
            else if (now - _onceAt > 1.5f) { AIPlayerSpikeMod.Log("COMBAT-MEASURE myswing none: the primary was held 1.5 s at swing reach and no swing started"); _onceStage = 3; bi.primary = false; }
            return bi;
        }
        // stage 2: when the target's health drops
        int hp = em.Exists(_onceTarget) && em.HasComponent<HealthCD>(_onceTarget) ? em.GetComponentData<HealthCD>(_onceTarget).health : 0;
        if (hp < _onceHp0)
        {
            double after = sense.T - _onceT;
            AIPlayerSpikeMod.Log($"COMBAT-MEASURE myhit after={after:F3}s ticks={after * sense.TickRate:F1} damage={_onceHp0 - hp} targetHp={_onceHp0}->{hp} swingLen={_swingLen:F3}s");
            _onceStage = 3;
        }
        else if (now - _onceAt > 1.5f) { AIPlayerSpikeMod.Log($"COMBAT-MEASURE myhit none: the target's health did not drop within 1.5 s of the swing's start (swingLen={_swingLen:F3}s)"); _onceStage = 3; }
        return Stand(sense, target);
    }

    // ---- eat: a healing food into the hand, the secondary held while walking (along the freest direction of the walk map)
    private static int CountOf(World server, Entity player, ObjectID id) { AIBody.InventoryCounts(server, player).TryGetValue(id, out int c); return c; }
    private BodyInput Eat(World server, Entity player, float now, AICombatSense.Reads sense, AICombatSense.Foe target)
    {
        var em = server.EntityManager;
        if (_eatStage == 9) return Stand(sense, target);
        if (_eatStage == 0)
        {
            var heals = AIItems.HealingInInventory(server, player);
            if (heals.Count == 0) { AIPlayerSpikeMod.Log("COMBAT-MEASURE eat none: no healing food in the bag (give one, e.g. /ai <member> give …)"); _eatStage = 9; return Stand(sense, target); }
            _eatId = heals[0].id; _eatVar = heals[0].variation;
            _eatBackSlot = AIBody.HeldHotbarSlot(em, player);
            _eatSlot = AIItems.ToHotbar(server, player, _eatId, _eatVar, out string swap);
            if (_eatSlot < 0) { AIPlayerSpikeMod.Log($"COMBAT-MEASURE eat none: {_eatId} could not be put into a hotbar slot"); _eatStage = 9; return Stand(sense, target); }
            _eatCount0 = CountOf(server, player, _eatId); _eatHp0 = sense.Hp; _eatAt = now; _eatHandAt = -1f; _eatDist = 0f; _eatAfterDist = 0f; _eatHas = false; _eatStood = false; _turn = 0; StopWalk(); ClearWalkFlags();
            _eatDir = FreestDir(GroundNow(server, player, sense, now), sense.Me, out _);
            _eatStage = 1;
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT eat: {_eatId} count {_eatCount0} slot {_eatSlot}{(string.IsNullOrEmpty(swap) ? "" : " (" + swap + ")")} hp {_eatHp0}");
        }
        var bi = BodyInput.Idle;
        bi.move = Walk(server, player, sense, _eatDir, now);
        if (math.lengthsq(bi.move) < 1e-6f) _eatStood = true;
        float step = _eatHas ? math.distance(sense.Me.xz, _eatLast.xz) : 0f;
        _eatLast = sense.Me; _eatHas = true;
        if (_eatStage == 1)
        {
            bi.slot = _eatSlot;
            bool inHand = AIBody.HeldHotbarSlot(em, player) == _eatSlot;
            if (inHand && _eatHandAt < 0f) _eatHandAt = now;
            bi.secondary = inHand;   // the game eats on the frame the secondary is held with the food in the hand (EatableSlot)
            if (_eatHandAt >= 0f) _eatDist += step;
            if (CountOf(server, player, _eatId) < _eatCount0)
            {
                _eatDoneAt = now; _eatStage = 2;
                float hold = now - _eatHandAt;
                AIPlayerSpikeMod.Log($"COMBAT-MEASURE eat id={_eatId} slotAskToInHand={_eatHandAt - _eatAt:F3}s inHandToEaten={hold:F3}s total={now - _eatAt:F3}s walkedWhileHolding={_eatDist:F2} tiles moveInput={(_eatStood ? "0(a frame had no open step)" : "1")} {WalkFlagsText()}");
                try { AIVitals.NoteAte(_eatId, now); AIExperience.Ate(server, player, _eatId, _eatVar); } catch (Exception e) { AIPlayerSpikeMod.LogError("combat script: eat record failed", e); }
                bi.secondary = false;
            }
            else if (now - _eatAt > 3f)
            {
                AIPlayerSpikeMod.Log($"COMBAT-MEASURE eat none: {_eatId} was not eaten within 3 s (in hand {(_eatHandAt >= 0f ? $"after {_eatHandAt - _eatAt:F3}s" : "never")}, walked {_eatDist:F2} tiles while holding)");
                _eatStage = 9;
            }
            return bi;
        }
        // stage 2: one second after eating — the walk right after, the health then (as EatSkill records it)
        if (_eatBackSlot >= 0) bi.slot = _eatBackSlot;
        _eatAfterDist += step;
        if (now - _eatDoneAt >= 1f)
        {
            bool foodHurts = false;
            try { foreach (var cc in AIItems.ConsumedConditions(server, _eatId, _eatVar)) if (cc.value < 0 && (cc.id == ConditionID.HealthAddition || cc.id == ConditionID.HealthAdditionPercentage || cc.id == ConditionID.HealOverTime)) foodHurts = true; } catch { }
            AIPlayerSpikeMod.Log($"COMBAT-MEASURE eat after: hp {_eatHp0}->{sense.Hp} 1 s after eating, walked {_eatAfterDist:F2} tiles in that second ({_eatAfterDist / (now - _eatDoneAt):F2} tiles/s) {WalkFlagsText()}");
            try { AIVitals.NoteAteHealth(_eatId, _eatHp0, sense.Hp, true, foodHurts, now); } catch { }   // an enemy is near (a fight): recorded as EatSkill does with an enemy near
            _eatStage = 9;
        }
        return bi;
    }

    public override void Cleanup(World server)
    {
        float now = Time.realtimeSinceStartup;
        try { FlushSegment(now); } catch { }
        try { FleeCleanup(server); } catch { }   // 2a-2: the running-away walk's navigator
        try { CommitFlush(now, false, "the skill ends"); } catch { }   // live-2d1a-2 결함 C: before the round line
        try { RangeFlush(now); } catch { }   // R 몸: a shot still tracked writes its end line before the round line
        try { ManyEnd(now, "skill end"); } catch { }   // ⑥r: the many body's end line before the round line
        AIBrain.CombatScriptSkillEnded(this, now);
    }
}
