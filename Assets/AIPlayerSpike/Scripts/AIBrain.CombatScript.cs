// AIBrain — the combat script's wiring (전투 스크립트 1a · 1b-1, 2026-11-13; the rules and their numbers are
// Core/AICombatScript.cs, design: work/2026-11/2026-11-13-전투스크립트-설계/design.md 개정 2.1, 2.2 · 2.7 · 5절).
// One call from AIBrain.Tick (AIBrain.Loop.cs, right after the goal-done / upper-stop checks and before the request
// handling), whose first condition is the switch: with AIPlayers/combatscript.off nothing here runs (기본 켬: on without it).
//
// CombatScriptTick, every brain frame while the switch is on:
//   - the enemies' attacks are read (AICombatSense) and measured (COMBAT-MEASURE lines) — also while the model fights
//   - the decision is Core's (AICombatScript.Hook). The heavy observation (the threat reading of every enemy in view —
//     4~5 ms measured — through the combat mode, and the safety valve) runs only at an event of the sense (taking a fight,
//     an enemy came or went, one began or stopped targeting this character, a hit) and at most once a second otherwise; in
//     between a light keep tells the mode "the threat is there" while the sense says so. A fight with no enemy that targets
//     this character (one after the host or a mate, a mode started by a hit) is "not yet": nothing is taken and nothing is
//     released, and the next event looks again. Whether an enemy targets this character is read afresh at the observation
//     (AIEdge.TargetsMe), not from the sense's 0.2 s value (review 3 F1).
//   - a combat skill that no longer runs is started again; a door-closing tail is cut when a hit is coming or a threat
//     that targets this character is within 6 tiles, and left to finish otherwise
//   - taking over: the request in flight, the running preparation and every waiting choice are dropped, the combat skill
//     starts (the running skill ends as cancelled, not as a failure)
//   - true = the brain tick returns: no choices are built and no request is sent while the script is in charge
// The state is per member id (like _gsRuns), not in AISlot and not in the skill. Its bundle is a "fight"; until stage 3 a
// fight is the brain's combat mode (fight number = mode number).
// The end of the combat skill is handled from its Cleanup (CombatScriptSkillEnded): OnSkillEnded's step-script hook is
// not used (it does not run with both step-script switches off) and AIBrain.cs is not touched.
// 1b-2: the script takes the fight with the switch alone (the fighting body, Core/AICombatBody.cs, run by the skill); the
// measure mode's programs take the body instead while combatmeasure.on is honoured; combatwatch.on = watch only.
//   - the weapon: when a fight is taken the hotbar's best unbroken melee weapon is picked (not the weapon the decision
//     model chose for itself); with none the fight is not taken
//   - the held enemy: the one the fight was taken against is fought on while it is alive near (its zone + a pad) and
//     targeted this character within the last 3 s — the Caveling drops and takes up its target many times a fight. While
//     in charge that flicker is no event for the heavy observation, and the light keep also holds the no-goal
//     self-defence episode (its own 3 s rule would otherwise cancel the skill while the enemy stands beside the character)
//   - one "round" line per fight (taken or not): killed, seconds, wind-ups, hits, release, the decision model's requests
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

public static partial class AIBrain
{
    private sealed class CombatScriptRun
    {
        public CombatScriptState St; public object Brain;          // the brain state the fight numbers belong to (a re-join starts them over)
        public readonly HashSet<Entity> Threats = new HashSet<Entity>();   // the threat enemies of the last heavy observation
        public readonly List<CombatThreatInfo> Mine = new List<CombatThreatInfo>();   // … those of them that targeted this character then
        public readonly List<string> Names = new List<string>(); public int Others;   // every threat's name (with what it targets); threats not targeting this character
        public Entity MineEntity; public string WeaponName = "";   // the (last) threat that targeted this character at the observation; the picked melee weapon's name
        public bool Restarting;                                    // the hook is starting a new combat skill over the running one
        public string WasKey = "";                                 // what ran when the script took the fight (the log; resume is stage 3)
        public readonly SortedDictionary<string, int> HeavyBy = new SortedDictionary<string, int>(StringComparer.Ordinal);   // heavy observations of this fight by what brought them
        public readonly List<string> EventsPending = new List<string>();   // the sense's events not looked at yet
        public Entity Held = Entity.Null; public int HeldHp;       // the enemy the fight was taken against, and its health as last read
        public float FightAt = -1f; public int FightCalls0; public bool RoundSaid;   // when this fight was first seen, the model's call count then
        public int ProbeTileX = int.MinValue, ProbeTileY, ProbeVersion = -1; public float ProbeAt = -99f;   // the last ground probe (measure line "ground")
        public readonly List<int> HitValues = new List<int>();     // the health lost at each hit of this fight (round line)
        public readonly List<ObjectID> Hands = new List<ObjectID>(); public int Downs0;   // what the hand held during this fight (also when the model fights); the down count at its start
        public int OpenFight = -1, OpenStarts; public bool WaitSaid;   // the fight seen on (its summary is owed at its end when no skill of ours ran in it); "not yet" was logged for it
        // 2a-2: the held stretch the events are about (Taken … one Released; it outlives the fight state and the brain state),
        // the last escape (the enemy, when) and how often the same enemy was taken again within 30 s of it (design 6, cs-flee)
        public readonly CombatEpisode Ep = new CombatEpisode();
        public int LastEscFoe = -1; public float LastEscAt = -99f; public int Reentries; public bool ReentryNow;
        // 검수 S4: … and the decision model fighting that enemy again within 30 s (its running skill is an attack / swing /
        // approach at it: AICombatFlee.ModelFights) — once per escape
        public bool ModelReentrySaid; public int ModelReentries;
        // 2026-11-15 검수 중5: the last HEALTH flight that escaped — the enemy, when, my health then (AICombatFlee.FleeRest)
        public int HealthEscFoe = -1, HealthEscHp; public float HealthEscAt = -99f; public int FleeRests;
        public string LastPassWhy = "";                            // 2c-p: the engage leave of the last observation (the answer line)
        // live-2d1a-2 결함 A (판단): the charge body's place counts of the last brute fight, carried into a new fight against the same brute soon after
        public int CarryFoe = -1, CarryForced, CarryForcedTotal, CarryRelocations; public float CarryAt = -99f;
        // this observation's '유효 safety' — the many body takes it (Many: ManyThreats with ManyBodyOk, or one enemy left of a many fight);
        // ManyRanged: it starts with the ranged weapon (⑥r), else in melee (⑥m); the ranged candidate read before the valve (ManySlot, -1 none) and why
        public bool Many, ManyRanged; public int ManySlot = -1; public string ManyWhy = "";
        public int BossId = -1;   // the boss of the last boss leave (its report key)
        // P1a (전투 전종 설계 3.5.1): the largest hit of each enemy on this character seen in this fight, also while the script does
        // not hold it (R2-S3: the sense's drop and the measure's attacker); the threats that targeted this character at the last
        // heavy observation (entities); the escapes of health flights from one enemy in 60 s (3.5.1-6: the third flight retreats);
        // the leave of the eat wait said once
        public readonly Dictionary<int, int> SeenBy = new Dictionary<int, int>();
        public readonly List<Entity> MineFoes = new List<Entity>();
        public int HealthEscCountFoe = -1, HealthEscCount; public float HealthEscFirstAt = -99f;
        public bool LeaveEatSaid; public string LeaveLight = "";
        public readonly Dictionary<int, float> BossReportAt = new Dictionary<int, float>(); public string BossName;   // 검수 1 S4 · I4
        public float QuietEatFor = -999f;   // 검수 4 S15: the escape the quiet's eat was tried for
        public float QuietSaidFor = -999f;  // e96808fd 실기 결함 3: the escape whose quiet after the fight was said
    }
    private static readonly Dictionary<string, CombatScriptRun> _cbRuns = new Dictionary<string, CombatScriptRun>(StringComparer.Ordinal);
    private static CombatScriptRun CbRun
    {
        get
        {
            string id = AIAgent.Cur.Id ?? "";
            if (!_cbRuns.TryGetValue(id, out var r)) _cbRuns[id] = r = new CombatScriptRun();
            var s = S;
            if (r.St == null || !ReferenceEquals(r.Brain, s))
            {
                if (r.Ep.Open) CombatScriptReleased(r, CombatReleaseWhy.Dropped, "brain state replaced");   // design 9.6-7: an owed Released is not lost with the old state
                r.Brain = s; r.Threats.Clear();
                r.St = new CombatScriptState((uint)Environment.TickCount ^ (uint)id.GetHashCode());
            }
            return r;
        }
    }

    internal static int CombatModeNumber => AICombatChoices.N;
    // the enemy was a combat threat at the script's last heavy observation
    internal static bool CombatScriptIsThreat(Entity e) => _cbRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var r) && r.Threats.Contains(e);
    // the script holds this character's fight now (for other modules' reads; false with the switch off)
    internal static bool CombatScriptInCharge => AITestSwitches.CombatScript && AICombatChoices.On && _cbRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var r) && r.St != null && ReferenceEquals(r.Brain, S) && r.St.FightN == AICombatChoices.N && r.St.InCharge && !r.St.Released;

    // Called only while AITestSwitches.CombatScript. true: the script is in charge and the brain tick ends here.
    private static bool CombatScriptTick(World server, Entity player, float now)
    {
        CombatScriptRun run = null;
        try
        {
            run = CbRun;
            return CombatScriptStep(server, player, now, run);
        }
        catch (Exception e)
        {
            // a broken hook must not hold the fight: this fight goes back to the model
            AIPlayerSpikeMod.LogError("combat script: hook failed (this fight goes to the decision model)", e);
            try { if (run != null && run.St != null && AICombatChoices.On) { run.St.BeginFight(AICombatChoices.N, now); run.St.Release("갈고리 오류: " + e.GetType().Name, now, true); } } catch { }
            return false;
        }
    }

    // S/AIApproachRules.cs Frame, every frame before the hook: a threat it finds starts the combat mode here (as the light keep)
    private static void CombatScriptEarlyEntry(World server, Entity player, AICombatSense.Reads sense, float now)
    {
        try { AIApproachRules.Frame(server, player, sense, now, Settings().combatRange, why => { _inCombat = AICombatChoices.Observe(server, true, now, why); if (_sd) _sdLastThreat = now; return AICombatChoices.On; }); }
        catch (Exception e) { if (now - _earlyErrAt >= 30f) { _earlyErrAt = now; AIPlayerSpikeMod.LogError("combat script: the approach rules failed (the usual watch goes on; this line at most every 30 s)", e); } }
    }
    private static float _earlyErrAt = -99f;

    private static bool CombatScriptStep(World server, Entity player, float now, CombatScriptRun run)
    {
        var st = run.St;
        var P = CombatScriptParams.Default;
        var sense = AICombatSense.Frame(server, player, now);   // every frame: the reads and the measure lines
        CombatScriptEarlyEntry(server, player, sense, now);   // the approach rules: the entry at once, the walk past, the pre-strike
        if (AICombatSwitch.Measure && AICombatSwitch.Plan.Mode == CombatMeasurePlan.Ground && !AICombatChoices.On) CombatScriptGroundProbe(server, player, now, run, sense);
        // a new fight: the measure's summary and the cost lines are of this fight only (구현 검수 A2 · A5)
        bool newFight = AICombatChoices.On && st.FightN != AICombatChoices.N;
        if (newFight) { AICombatSense.NewStretch(sense, now); run.WaitSaid = false; run.Threats.Clear(); run.HeavyBy.Clear(); run.EventsPending.Clear(); run.Held = Entity.Null; run.FightAt = now; run.FightCalls0 = Calls; run.RoundSaid = false; run.HitValues.Clear(); run.Hands.Clear(); run.Downs0 = AIVitals.Downs; run.SeenBy.Clear(); run.MineFoes.Clear(); run.LeaveEatSaid = false; run.LeaveLight = ""; }
        // P1a (R2-S3): each enemy's largest hit on this character in this fight — also while the decision model fights it
        if (AICombatChoices.On && sense.Measure.LastHitFoe >= 0 && sense.Drop > 0) { run.SeenBy.TryGetValue(sense.Measure.LastHitFoe, out int sv); if (sense.Drop > sv) run.SeenBy[sense.Measure.LastHitFoe] = sense.Drop; }
        // P1a (3.5.1-3): the light leave check of a fight the script does not hold (held / released; not "not yet"), every 0.25 s —
        // the sense's reads only (no way-to-me reading): the hook takes the fight to run away at its next heavy observation
        bool leaveNow = false;
        if (AICombatScript.LeaveCheckDue(st, AICombatChoices.On && !newFight, AICombatChoices.N, now, P))
        {
            st.LeaveCheckAt = now;
            var lm = new List<AICombatSense.Foe>();
            foreach (var f in sense.Foes) if (f.TargetsMe && f.Kind != null) lm.Add(f);
            if (lm.Count > 0)
            {
                var lc = AICombatRules.LeaveCheck(server, player, sense, lm, ix => run.SeenBy.TryGetValue(ix, out int v) ? v : 0, now);
                leaveNow = lc.Leave;
                if (leaveNow) run.LeaveLight = lc.Text();
            }
        }
        if (AICombatChoices.On)
        {
            // for the round line, in a fight the model fights too: each hit's value, what the hand holds, an enemy seen killed
            if (sense.Measure.LastHitFoe >= 0 && sense.Drop > 0 && run.HitValues.Count < 32) run.HitValues.Add(sense.Drop);
            try
            {
                var emH = server.EntityManager;
                var hand = emH.HasComponent<EquippedObjectCD>(player) ? emH.GetComponentData<EquippedObjectCD>(player).containedObject.objectID : ObjectID.None;
                if (run.Hands.Count < 8 && !run.Hands.Contains(hand)) run.Hands.Add(hand);
                if (sense.Gone.Count > 0 && sense.Event.Contains("gone"))
                    foreach (var ge in sense.Gone)
                        if (AITargetEnd.How(emH, ge, 0, out _) == SkillEnd.Killed) AIPlayerSpikeMod.Log($"COMBAT-SCRIPT killed fight=#{AICombatChoices.N} e={ge.Index} {(run.FightAt >= 0f ? (now - run.FightAt).ToString("F2") : "-")}s after the fight was first seen (this line's time is the kill's)");
            }
            catch { }
        }
        bool holding = !newFight && st.InCharge;
        // 검수 S4 (cs-flee): the decision model fights the enemy the script ran away from, within 30 s of the escape
        if (run.LastEscFoe >= 0 && !run.ModelReentrySaid && !holding && now - run.LastEscAt <= P.FleeReentrySeconds && !(AIBody.Current is CombatScriptSkill) && AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running && AICombatFlee.ModelFights(AIBody.Current.Key, run.LastEscFoe))
        {
            run.ModelReentrySaid = true; run.ModelReentries++;
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT reentry-model e={run.LastEscFoe} {now - run.LastEscAt:F1}s after escaping from it: the decision model fights it ({AIBody.Current.Key}) (model re-entries {run.ModelReentries})");
        }
        // the held enemy: its health while it is read; seen killed when it is gone from the sense
        if (holding && run.Held != Entity.Null)
        {
            if (sense.By.TryGetValue(run.Held, out var hf)) run.HeldHp = hf.Hp;
            else if (st.KilledAt < 0f) { try { if (AITargetEnd.How(server.EntityManager, run.Held, run.HeldHp, out _) == SkillEnd.Killed) st.KilledAt = now; } catch { } }
        }
        // the events' names (new:<kind> → new), kept until a heavy observation looks at them. While the script holds the fight
        // the enemy dropping / taking up its target is no event (1b-2: measured 5~9 times a fight; the held enemy is fought on)
        bool anyEvent = false, targetFlip = false;
        if (sense.Event != "" && AICombatChoices.On)
            foreach (var ev in sense.Event.Split('+'))
            {
                string name = ev.StartsWith("new:", StringComparison.Ordinal) ? "new" : ev;
                if (holding && (name == "targetsMe" || name == "targetsMeOff")) continue;
                anyEvent = true;
                if (name == "new" || name == "targetsMe" || name == "targetsMeOff") targetFlip = true;   // review-2cp 상-1
                if (run.EventsPending.Count < 16 && !run.EventsPending.Contains(name)) run.EventsPending.Add(name);
            }
        // a threat of the last heavy observation that was in the sense is gone from it this frame (it died): looked at now
        bool urgent = false;
        if (sense.Event.Contains("gone")) foreach (var e in sense.Gone) if (run.Threats.Contains(e)) { urgent = true; break; }
        bool mine = AIBody.Current is CombatScriptSkill && AIBody.Current.Status == SkillStatus.Running;
        bool wasCharge = !newFight && st.InCharge;
        var i = new CombatHookIn
        {
            SwitchOn = true, Supported = !AICombatSwitch.Watch, FightOn = AICombatChoices.On, FightN = AICombatChoices.N,
            Held = AITestControl.Held, MinSet = AITestSwitches.MinSet, Locked = AIDetonate.Locked, Down = false,
            SkillMine = mine, TailRunning = AIBody.TailRunning, Now = now,
            Urgent = urgent, NoFoe = sense.Foes.Count == 0, ModelBusy = _req != null, TargetFlip = targetFlip, Event = anyEvent, Candidate = CombatScriptCandidate(sense, now, P), LightThreat = CombatScriptLightThreat(sense, run, now, P, player),
            LeaveNow = leaveNow, Dodging = st.InCharge && st.Dodging && !newFight,   // P2 (3.5.3 I9a)
        };
        bool wasReleased = st.Released && st.FightN == AICombatChoices.N, wasHeld = st.SafetyHeld && st.FightN == AICombatChoices.N;
        var o = AICombatScript.Hook(i, st, P,
            taking => CombatScriptObserve(server, player, now, run, taking),
            () => { _inCombat = AICombatChoices.Observe(server, true, now, "script"); if (_sd) _sdLastThreat = now; return AICombatChoices.On; },   // the light keep: no way-to-me reading; the no-goal self-defence episode is held with the fight
            () => CombatScriptTailDanger(sense, run));
        if (o.Observed)
        {
            // what brought this heavy observation: the events waiting, else the clock ("timer": once a second, or every 0.2 s while no threat is left) or the fight's first look
            if (run.EventsPending.Count == 0) run.EventsPending.Add(st.Heavies <= 1 ? "first" : "timer");
            foreach (var name in run.EventsPending) { run.HeavyBy.TryGetValue(name, out int c); run.HeavyBy[name] = c + 1; }
            run.EventsPending.Clear();
        }
        // a fight the script's skill never ran in (watched, passed, waited to its end): its measure summary at its end
        if (!AICombatChoices.On && run.OpenFight >= 0)
        {
            sense.DotSeen = 0;   // 1378e7fe 검수 7 S19: the burn seen belongs to this fight — cleared at its end
            // 실기 뒤 고침 D: the mode ended while the body was running away — its flight ends here (Escaped, as the event's Why
            // will be: AICombatFlee.EndEvent / SweepDue), BEFORE the round line reads escaped=
            if (run.Ep.FlightOn && run.Ep.FightN == run.OpenFight) CombatScriptFlightOver(run, AICombatFlee.FlightEndFor(CombatReleaseWhy.Escaped), "전투 모드 끝", now, "hook fightEnded");
            CombatScriptRound(run, st, sense, now, run.OpenStarts == 0 ? "notTaken" : "fightEnded");
            if (run.OpenStarts == 0)
            {
                AICombatSense.SummaryLine(sense, $"fight #{run.OpenFight} not taken"); AICombatSense.CostLine(sense, now, "fight end");
                if (st.Heavies > 0) AIPlayerSpikeMod.Log($"COMBAT-SCRIPT notaken fight=#{run.OpenFight} observations: heavy={st.Heavies} by [{CombatScriptHeavyBy(run)}]{(st.Waiting ? $" — waited to the end: {st.WaitWhy}" : st.Released ? $" — {st.ReleaseWhy}" : st.SafetyHeld ? $" — held to the end (the safety valve; holds {st.SafetyHolds}): {st.HeldWhy}" : "")}");
            }
            run.OpenFight = -1;
        }
        if (AICombatChoices.On) { run.OpenFight = AICombatChoices.N; run.OpenStarts = st.FightN == AICombatChoices.N ? st.Starts : 0; }
        if (newFight && AICombatSwitch.Watch)
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT watch fight=#{AICombatChoices.N}: combatwatch.on — the decision model fights, the attacks are read and measured");
        if (o.Waiting && !run.WaitSaid)
        {
            run.WaitSaid = true;
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT wait fight=#{st.FightN} why='{st.WaitWhy}' threats={run.Threats.Count} [{string.Join(", ", run.Names)}] — not taken yet (the decision model fights); looked at again when the sense reports an event (an enemy comes or goes, one turns to this character, a hit)");
        }
        if (o.HeldNow)
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT safetyheld fight=#{st.FightN} why='{st.HeldWhy}' cat={AICombatHandoff.Word(st.HeldCategory)} threats={run.Threats.Count} [{string.Join(", ", run.Names)}] holds={st.SafetyHolds} — {(wasCharge ? "let go" : "not taken")} while the safety valve says no (the decision model fights meanwhile); looked at again at the sense's events and taken again when the valve passes (design-2c 8.3: retake)");
        if (o.Start && o.Retake)
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT retake fight=#{st.FightN} why='the valve passes again ({AICombatHandoff.Word(st.Category)}); held for: {st.HeldWhy}' heldFor={(st.HeldAt >= 0f ? (now - st.HeldAt).ToString("F1") : "-")}s retakes={st.Retakes} threats={run.Threats.Count} [{string.Join(", ", run.Names)}]");
        if (o.Start && o.Answered)
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT answer fight=#{st.FightN} branch={(st.PassAnswer == CombatHandAnswer.Hold ? "fleerest answer=hold" : st.RestNoHealthLeave ? "fleerest answer=fightOn" : "cannotflee answer=fightOn")} leave='{run.LastPassWhy}' cat={AICombatHandoff.Word(st.Category)} — taken (design 8.3; before 2c-p this fight went to the decision model)");
        if (o.ReleasedNow)
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT {(wasCharge ? "release" : "pass")} fight=#{st.FightN} why='{st.ReleaseWhy}' threats={run.Threats.Count} [{string.Join(", ", run.Names)}]{(wasCharge ? " — the fight goes back to the decision model until it ends" : " — this fight is the decision model's")}");
        if (o.Unreleased && !o.Start)
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT leave-held fight=#{st.FightN} src=released light=[{(run.LeaveLight == "" ? "-" : run.LeaveLight)}] — the release is lifted and the fight observed (R2-I1); not taken at this observation{(o.Observed ? (o.HeldNow ? " (held by the safety valve)" : o.Waiting ? " (nobody targets this character now)" : o.ReleasedNow ? " (released again: " + st.ReleaseWhy + ")" : "") : "")}");
        if (o.LeaveTake)
        {
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT leave-held fight=#{st.FightN} src={(wasReleased ? "released" : wasHeld ? "held" : "escaped")} {run.LastPassWhy} → take body={(st.FleeOrder ? "flee" : st.FleeRetry ? "fleeRetry" : st.HoldNoStrike ? "hold" : "fightOn")} cat={AICombatHandoff.Word(st.Category)}{(st.RetreatToEnd ? " retreatToEnd=1" : "")} light=[{(run.LeaveLight == "" || !wasHeld && !wasReleased ? "-" : run.LeaveLight)}]"); run.LeaveLight = "";   // ace247e3 결함 3: the light check's values only for the take it brought (an escape / a boss: -)
            if (st.BossFlee)
            {
                string bn = run.BossName ?? "?";
                // 검수 1 S4: one report per boss per BossReportSeconds (a flight → targeted again → taken again does not report again)
                int bossKey = run.BossId >= 0 ? run.BossId : st.HeldId;
                bool report = AICombatScript.BossReportDue(run.BossReportAt.TryGetValue(bossKey, out float ra) ? ra : -999f, now, CombatScriptParams.Default);
                if (report)
                {
                    run.BossReportAt[bossKey] = now;
                    try { AIPlanner.AddEvent($"보스 {bn}: 맞서지 않고 물러남(why=boss-flee)"); } catch (Exception e) { AIPlayerSpikeMod.LogError("combat script: the boss report failed", e); }
                }
                AIPlayerSpikeMod.Log($"COMBAT-SCRIPT bossflee fight=#{st.FightN} e={st.HeldId} {bn} — {(report ? $"reported upward: '보스 {bn}: 맞서지 않고 물러남' why=boss-flee" : "reported already (within " + CombatScriptParams.Default.BossReportSeconds.ToString("F0") + "s): not again")}");
            }
        }
        if (o.Start) CombatScriptStart(server, player, now, run, o.StartWhy, sense);
        // 2a-2 (design 9.6-7): an end that no Cleanup of ours reports — the hook's own release (the restart limit), a fight over
        // after the skill was cleared without its Cleanup (AIBody.Reset) — sends the one Released here
        if (run.Ep.Open)
        {
            bool runningNow = AIBody.Current is CombatScriptSkill && AIBody.Current.Status == SkillStatus.Running;
            if (AICombatFlee.SweepDue(true, runningNow, AICombatChoices.On, run.Ep.FightN == AICombatChoices.N, (st.Released || st.SafetyHeld && !st.InCharge) && st.FightN == run.Ep.FightN, run.Ep.Escaped, run.Ep.Fleeing, CombatScriptAllKilled(run, st), out var swhy))
            {
                AIPlayerSpikeMod.Log($"COMBAT-SCRIPT handback fight=#{run.Ep.FightN}: by the hook (no skill end of ours reported it: {swhy})");   // 고침 D: every hand-back has its line
                CombatScriptReleased(run, swhy, "hook");
            }
        }
        if (!o.Handled)
        {
            // design 5.2-4: the fight ended (not a release) while our skill still runs — it ends itself in this frame's body tick.
            // The urgent flags set meanwhile go first and the brain's flow waits that one frame (no emergency request for a dead enemy).
            if (mine && wasCharge && !AICombatChoices.On && !st.Released)
            {
                S._urgentCharge = false; S._needEmergency = false; S._chargePend.Clear();
                return true;
            }
            // e96808fd 실기 결함 3: the quiet after an escape holds the decision model's ordinary requests too (the fight is over: a hp drop,
            // a new thing seen asked it at once) — EscapeQuietSeconds after the escape at most; the skill that runs (a quiet eat) goes on
            if (AICombatScript.QuietAfterFight(st, AICombatChoices.On, now, P))
            {
                if (AICombatScript.QuietEatDue(st, now, run.QuietEatFor, P)) { run.QuietEatFor = st.EscapedAt; CombatScriptQuietEat(server, player, now, st); }   // 검수 4 S15 also here
                if (Math.Abs(run.QuietSaidFor - st.EscapedAt) > 1e-4f) { run.QuietSaidFor = st.EscapedAt; AIPlayerSpikeMod.Log($"COMBAT-SCRIPT quiet fight=#{st.FightN} the fight is over {now - st.EscapedAt:F1}s after an escape: the decision model waits until {P.EscapeQuietSeconds:F0}s after it"); }
                return true;
            }
            return false;
        }
        // what the brain tick does below for a fight, and the step scripts' frame hooks, do not run while the script is in charge.
        // design 5.2-7 / 5.3: the gather and craft scripts' time away (and the gather script's place of the fight) come from
        // Taken / Released, which they register on themselves (gatherreg · combatreg 2026-11-14) — no per-frame call from here.
        // 검수 4 S15: the quiet after a health flight's escape holds the decision model — the script eats in it (once per escape)
        if (!o.Start && AICombatScript.QuietEatDue(st, now, run.QuietEatFor, P)) { run.QuietEatFor = st.EscapedAt; CombatScriptQuietEat(server, player, now, st); }
        if (st.InCharge) NpWatchObserveCombat(now);
        CombatTrack(now, _inCombat, "적이 범위 밖");
        run.Ep.Note(now, sense.Me.x, sense.Me.z);   // Released's At / X / Y: the last frame held (the gather script's FightAt / X / Y, design 9.6-8)
        return true;
    }

    // 2a-2 (design 5.6, the 5.2-4 place; 검수 S5): the running-away walk's navigator observations ("이동 (x,y): 예상 이동 시간 …
    // 경과") were put on this skill by AIBrain.ObserveExecution — they are about a walk that is over. Dropped: the execution
    // reason and its asked revision, the call's reason when it is that observation, and the planner's event lines
    // "실행 관측(… 전투 스크립트: …)" not yet reported.
    // _needCall itself stays: the skill's end asks the decision model anyway (OnSkillEnded).
    private static void CombatScriptDropWalkObservations(CombatScriptSkill s, CombatScriptState st)
    {
        string head = s.Name + ":";
        bool reason = (S.ExecutionReason ?? "").StartsWith(head, StringComparison.Ordinal);
        string obs = reason ? ExecutionObservation : null;
        bool need = reason && _needReason == obs || (_needReason ?? "").Contains(" " + head) || (_needReason ?? "").StartsWith(head, StringComparison.Ordinal);
        int planned = 0;
        try { planned = AIPlanner.CancelPendingSkillObservations(s.Name); } catch { }
        // 실기 뒤 고침 D: the line is written at EVERY hand-back (also with nothing to drop)
        AIPlayerSpikeMod.Log($"COMBAT-SCRIPT handback fight=#{st.FightN}: {(!reason && !need && planned == 0 ? "no walk observation of this skill to drop" : $"the walk's observations of this skill are dropped (execution reason {(reason ? "'" + S.ExecutionReason + "'" : "-")}, call reason {(need ? 1 : 0)}, planner events {planned})")}");
        if (reason) { S.ExecutionReason = ""; S.AskedExecutionRevision = S.ExecutionRevision; }
        if (need) _needReason = "전투 스크립트가 싸움을 되돌려줌";
    }

    // ---- 2a-2: the events (design 5.3; Core/AICombatEvents.cs). A handler's exception is swallowed; one line per event.
    private static bool CombatScriptAllKilled(CombatScriptRun run, CombatScriptState st)
        => st.KilledAt >= 0f && st.FightN == run.Ep.FightN || run.Ep.TakenAt >= 0f && AICombatChoices.AllKilledAt >= run.Ep.TakenAt;
    private static void CombatScriptTaken(CombatScriptRun run, CombatScriptState st, float now, float x, float y, string cutKey)
    {
        // 검수 S1: a stretch of an earlier fight still open (its skill ended as the hook's own restart at this takeover) is
        // released first, so the new fight gets its own Taken and, later, its own Released
        if (run.Ep.StaleFor(st.FightN)) CombatScriptReleased(run, AICombatFlee.StaleWhy(run.Ep.Escaped, run.Ep.Fleeing, run.Ep.TakenAt >= 0f && AICombatChoices.AllKilledAt >= run.Ep.TakenAt), "new fight");
        if (!run.Ep.Take(st.FightN, st.HeldId, now, x, y)) return;
        var ev = new CombatTaken { Member = AIAgent.Cur.Id ?? "", At = now, CutKey = cutKey ?? "", X = x, Y = y };
        int bad = 0; string err = "";
        try { bad = AICombatEvents.RaiseTaken(ev, out err); } catch (Exception e) { bad = 1; err = e.GetType().Name; }
        AIPlayerSpikeMod.Log($"COMBAT-SCRIPT event taken fight=#{st.FightN} e={st.HeldId} at={now:F2} ({x:F1},{y:F1}) cut={(ev.CutKey == "" ? "-" : ev.CutKey)}{(bad > 0 ? $" — {bad} handler(s) threw (swallowed): {err}" : "")}");
    }
    // the ONE place a Released is sent: at most once per Taken (CombatEpisode)
    private static void CombatScriptReleased(CombatScriptRun run, CombatReleaseWhy why, string where)
    {
        // 고침 D: a flight still on ends with the same value as this event's Why (one `flee end` line; usually written earlier)
        if (run.Ep.Open && run.Ep.FlightOn) CombatScriptFlightOver(run, AICombatFlee.FlightEndFor(why), "풀림 " + why, run.Ep.LastAt, "release " + where);
        if (!run.Ep.Release(AIAgent.Cur.Id ?? "", why, out var ev)) return;
        if (why == CombatReleaseWhy.Escaped) { run.LastEscFoe = run.Ep.FoeId; run.LastEscAt = ev.At; run.ModelReentrySaid = false; }
        int bad = 0; string err = "";
        try { bad = AICombatEvents.RaiseReleased(ev, out err); } catch (Exception e) { bad = 1; err = e.GetType().Name; }
        AIPlayerSpikeMod.Log($"COMBAT-SCRIPT event released fight=#{run.Ep.FightN} e={run.Ep.FoeId} why={why} at={ev.At:F2} ({ev.X:F1},{ev.Y:F1}) moved={ev.Moved:F1} fled={(ev.Fled ? 1 : 0)} from={where}{(bad > 0 ? $" — {bad} handler(s) threw (swallowed): {err}" : "")}");
    }

    // 실기 뒤 고침 D: THE end of a flight — one `flee end` line (why, distance, time, plans, outcome) for every end: the body's
    // own (escaped, cannot flee, the 30 s limit), the mode's end, a down, a drop. Escaped on the episode is set from it, and
    // the round line's escaped= and the event's Why read that one value.
    internal static void CombatScriptFlightEnd(CombatFlightEnd end, string why, float now, float x, float y, string from)
    {
        if (_cbRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var run)) CombatScriptFlightEndAt(run, end, why, now, x, y, from);
    }
    private static void CombatScriptFlightOver(CombatScriptRun run, CombatFlightEnd end, string why, float now, string from)
        => CombatScriptFlightEndAt(run, end, why, now, run.Ep.LastX, run.Ep.LastY, from);
    private static void CombatScriptFlightEndAt(CombatScriptRun run, CombatFlightEnd end, string why, float now, float x, float y, string from)
    {
        var ep = run.Ep;
        if (!ep.FlightOn) return;
        string line = AICombatFlee.FlightEndLine(ep, end, why, now, x, y, from);
        ep.EndFlight(end);
        if (end == CombatFlightEnd.Escaped && run.St != null && run.St.FleeHealth) AICombatFlee.NoteHealthEscape(ref run.HealthEscCountFoe, ref run.HealthEscFirstAt, ref run.HealthEscCount, ep.FoeId, now, CombatScriptParams.Default);   // P1a (3.5.1-6): one count for both take paths
        if (end == CombatFlightEnd.Escaped && run.St != null && run.St.FleeHealth) { run.HealthEscFoe = ep.FoeId; run.HealthEscAt = now; run.HealthEscHp = AICombatSense.Cur != null ? AICombatSense.Cur.Hp : 0; }   // 검수 중5 (0: no rest)
        AIPlayerSpikeMod.Log(line);
    }

    private static string CombatScriptHeavyBy(CombatScriptRun run)
    {
        var l = new List<string>();
        foreach (var kv in run.HeavyBy) l.Add($"{kv.Key} {kv.Value}");
        return string.Join(", ", l);
    }

    // The sense's cheap reads for the hook (design 2.2).
    // a fight worth a heavy look while nothing is taken: an enemy within the combat range targets this character, or a hit lately
    // 재실기 85b6ae6d 결함 1: an open-line straight shooter in the sense (AICombatScript.RangedOpenThreat) — the combat threat the way-to-me
    // reading misses (the watch's combat mode entry and the heavy observation's threat list ask it). The sense of this frame only.
    internal static bool CombatScriptRangedOpen(Entity e, float now)
    {
        if (!AITestSwitches.CombatScript || AICombatSwitch.Watch) return false;
        var sense = AICombatSense.Cur;
        if (now - sense.Now > 1f || !sense.By.TryGetValue(e, out var f)) return false;
        return RangedOpenFoe(f, now);
    }
    internal static bool CombatScriptRangedOpenAny(float now)
    {
        if (!AITestSwitches.CombatScript || AICombatSwitch.Watch) return false;
        var sense = AICombatSense.Cur;
        if (now - sense.Now > 1f) return false;
        foreach (var f in sense.Foes) if (RangedOpenFoe(f, now)) { if (now - _rangedOpenSaidAt >= 5f) { _rangedOpenSaidAt = now; AIPlayerSpikeMod.Log($"COMBAT-SCRIPT rangedopen e={f.E.Index} {f.Name} {f.Dist:F1} tiles targetsMe={(f.TargetsMe ? 1 : 0)} hitAgo={(f.HitMeAt > -900f ? (now - f.HitMeAt).ToString("F1") : "-")} — a straight shooter with its line open: a combat threat with no known way (재실기 결함 1)"); } return true; }
        return false;
    }
    private static float _rangedOpenSaidAt = -99f;
    private static bool RangedOpenFoe(AICombatSense.Foe f, float now)
        => f.Kind != null && AICombatSwitch.Range && AICombatScript.RangedOpenThreat(CombatScriptSkill.Shooter(f) && f.Kind.Melee, f.TargetsMe, f.HitMeAt > -900f ? now - f.HitMeAt : -1f, f.Blocked, f.Dist, f.Kind.RangeMax, CombatScriptParams.Default);

    private static bool CombatScriptCandidate(AICombatSense.Reads sense, float now, CombatScriptParams P)
    {
        if (now - sense.LastHurtAt <= P.LightHitSeconds) return true;
        float range = Settings().combatRange;
        foreach (var f in sense.Foes) if (f.TargetsMe && f.Dist <= range) return true;
        return false;
    }
    // the light keep's condition: a threat enemy of the last heavy observation is alive in the sense, targets this character
    // (or hit it lately), is within LightTiles and the straight line to it is open — or (1b-2) the HELD enemy is alive within
    // its zone + TargetHoldPad and targeted this character within TargetHoldSeconds (it drops its target for a moment, often)
    private static bool CombatScriptLightThreat(AICombatSense.Reads sense, CombatScriptRun run, float now, CombatScriptParams P, Entity player)
    {
        foreach (var f in sense.Foes)
        {
            // live-2d1a-2 결함 A: the hold of the held brute comes BEFORE the "nothing between" skip — at a 1-tile corridor's mouth the
            // straight line grazes the corridor's wall (narrow1: AI (-13.4,88), brute (-13.9,91.9) → blocked) and the fight closed
            if (f.E == run.Held && run.St != null && run.St.InCharge && CombatScriptSkill.CommitKind(f))
            {
                var cv0 = CombatScriptSkill.CommitView(f, player, out _);
                if (AICombatCommit.KeepsHeld(true, true, f.Dist, P.LightTiles, now - Math.Max(f.TargetsMeAt, f.HitMeAt), cv0 != null && cv0.targetsOther, CommitProfile.Brute)) return true;
            }
            if (f.Blocked) continue;
            if (run.Threats.Contains(f.E) && (f.TargetsMe || now - f.HitMeAt <= P.LightHitSeconds) && f.Dist <= P.LightTiles) return true;
            if (f.E == run.Held && f.Dist <= f.Zone + P.TargetHoldPad && (now - f.TargetsMeAt <= P.TargetHoldSeconds || now - f.HitMeAt <= P.TargetHoldSeconds)) return true;
        }
        return false;
    }
    // 검수 4 S15: an eat in the quiet after a health flight's escape — the script's own no-waste pick (AICombatDecide.PickFood, the
    // running heal buff not longer than EatBuffSeconds); the eat itself is the eat skill (the brain tick stays held meanwhile)
    private static void CombatScriptQuietEat(World server, Entity player, float now, CombatScriptState st)
    {
        var P = CombatScriptParams.Default;
        try
        {
            if (AIBody.Current is EatSkill && AIBody.Current.Status == SkillStatus.Running) return;
            var em = server.EntityManager;
            if (!em.HasComponent<HealthCD>(player)) return;
            var h = em.GetComponentData<HealthCD>(player); int max = AIExperience.MaxHp(em, player, h), missing = Math.Max(0, max - h.health);
            var foods = AICombatArms.Foods(server, player, max, AICombatArms.HealEffectiveness(server, player));
            int k = AICombatDecide.PickFoodOrPotion(foods, h.health, max, missing, P, out string potWhy, () => AICombatArms.HealBuffLeft(server, player, new CombatFood { HealsOverTime = true }, now));   // 전투 물약 (2026-11-25): a potion at once at or under its line (an instant one first; 재검수 2 P1), else food (the potions kept)
            if (k < 0) { AIPlayerSpikeMod.Log($"COMBAT-SCRIPT quiet eat fight=#{st.FightN} none: missing {missing}, foods {foods.Count} (none heals without waste{(potWhy != "" ? "; " + potWhy : "")})"); return; }
            var food = foods[k];
            float buff = AICombatArms.HealBuffLeft(server, player, food, now);
            if (buff > P.EatBuffSeconds) { AIPlayerSpikeMod.Log($"COMBAT-SCRIPT quiet eat fight=#{st.FightN} none: {food.Id}'s heal still runs {buff:F1}s"); return; }
            if (!Enum.TryParse(food.Id, out ObjectID id)) return;
            _applying = true;
            try { AIBody.StartSkill(server, player, new EatSkill(id, food.Variation), now); } finally { _applying = false; }
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT quiet eat fight=#{st.FightN} {food.Id} heal {food.Heal} missing {missing} — in the {P.EscapeQuietSeconds:F0}s after a health flight's escape (검수 4 S15){(potWhy != "" ? "; " + potWhy : "")}");
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("combat script: the quiet eat failed", e); }
    }

    // 2c-p (design 8.3 fleerest): the health flight's rest still holds for this enemy and my health (the hold body asks every RuleSeconds)
    internal static bool CombatScriptFleeRestNow(int foe, int hp, float now)
        => _cbRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var r) && AICombatFlee.FleeRest(r.HealthEscFoe, r.HealthEscAt, r.HealthEscHp, foe, hp, now, CombatScriptParams.Default);
    // the enemy the fight was taken against (the skill's target when the last heavy observation no longer lists it)
    internal static Entity CombatScriptHeld => _cbRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var r) ? r.Held : Entity.Null;
    // ⑥r (design 3.1판 3.9): the many body's target becomes the held enemy (the round line, the engage record and Target() see the same one)
    // 재검수 2 차단 1: the held one's seen hit follows it (st.OneHitSeen = its own run.SeenBy, 0 none) — called only by the ⑥r body and its shifts
    internal static void CombatScriptSetHeld(Entity e)
    {
        if (!_cbRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var r)) return;
        if (r.St != null) r.St.OneHitSeen = e != Entity.Null && r.SeenBy.TryGetValue(e.Index, out int v) ? v : 0;
        if (r.Held == e) return;
        r.Held = e; r.HeldHp = 0; if (r.St != null) r.St.HeldId = e == Entity.Null ? -1 : e.Index;
    }
    // ⑥r (design 3.1판 3.10): the other threats that targeted me at the last heavy observation (the escape's worst one hit)
    internal static bool CombatScriptMine(Entity e) => _cbRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var r) && r.MineFoes.Contains(e);
    // ⑥r 검수 1 차단 1: the largest hit of that enemy seen in this fight (run.SeenBy; 0 none — the reckoned one is used)
    internal static int CombatScriptSeen(int index) => _cbRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var r) && r.SeenBy.TryGetValue(index, out int v) ? v : 0;
    // 2a-2: the held stretch the events are about (the running-away body marks Fleeing / Fled / Escaped on it)
    internal static CombatEpisode CombatScriptEpisode => _cbRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var r) ? r.Ep : null;

    // TEST ONLY (measure line "ground", no fight): the walk map of where the character stands, once per tile — for picking a
    // place for the scenes (open cells, free runs in eight directions, what the nearest closed cells are).
    private static void CombatScriptGroundProbe(World server, Entity player, float now, CombatScriptRun run, AICombatSense.Reads sense)
    {
        var t = AIBody.TileOf(sense.Me);
        // once per tile, and again on the same tile after 5 s (a second run of the scene on the same place gets its line)
        if (run.ProbeVersion == AICombatSwitch.PlanVersion && run.ProbeTileX == t.x && run.ProbeTileY == t.y && now - run.ProbeAt < 5f) { run.ProbeAt = now; return; }
        run.ProbeVersion = AICombatSwitch.PlanVersion; run.ProbeTileX = t.x; run.ProbeTileY = t.y; run.ProbeAt = now;
        var g = AICombatSense.Ground(server, player, sense, now);
        if (!g.Built) { AIPlayerSpikeMod.Log($"COMBAT-SCRIPT ground probe at ({sense.Me.x:F1},{sense.Me.z:F1}): the walk map could not be read"); return; }
        int tiles = 0, objects = 0, doors = 0; var near = new List<string>();
        for (int ring = 1; ring <= g.Half; ring++)
            for (int dx = -ring; dx <= ring; dx++)
                for (int dy = -ring; dy <= ring; dy++)
                {
                    if (math.max(math.abs(dx), math.abs(dy)) != ring) continue;
                    byte c = g.Cell(t.x + dx, t.y + dy);
                    if (c == CombatGround.Open) continue;
                    if (c == CombatGround.Tile) tiles++; else if (c == CombatGround.Object) objects++; else if (c == CombatGround.Door) doors++;
                    if (near.Count < 6) near.Add(AICombatSense.CellText(server, t.x + dx, t.y + dy, c));
                }
        AIPlayerSpikeMod.Log($"COMBAT-SCRIPT ground probe at ({sense.Me.x:F1},{sense.Me.z:F1}) tile ({t.x},{t.y}): open cells {g.OpenCount}/{(2 * g.Half + 1) * (2 * g.Half + 1)} of the {2 * g.Half + 1}x{2 * g.Half + 1} around; closed: tiles {tiles}, objects {objects}, doors {doors}; nearest closed [{string.Join(" ", near)}]; free runs (tiles, up to {g.Half}) {g.RunsText(sense.Me.x, sense.Me.z, g.Half)}; enemies in the sense {sense.Foes.Count}");
    }

    // One line per fight (1b-2): what the pass criteria count. For a fight the script did not take (watch, pass, waited)
    // the same numbers are of the decision model's fight.
    //   killed / secondsToKill   from the first brain frame that saw the fight to the enemy seen killed (the held enemy; for a
    //                            fight not taken: the combat mode's "every foe killed" end)
    //   tells / hits             the measure's wind-ups and hits (a health drop of MinHitDrop or more, or the game's damage
    //                            record) — of the whole fight, and afterTake = since the script took it
    //   requests                 the decision model's requests sent — of the whole fight, and whileHeld
    //   downed / hitValues       the character went down in this fight (1b-2: a hit does not end the script's fight — a down is
    //                            recorded, not avoided by letting go); the health lost at each of the enemy's hits
    //   hands                    what the hand held during the fight (the weapon of a fight the model fought)
    // The measure's counts start over at every new fight, so wind-ups and hits before a fight or between two fights of one
    // round are on no round line: the pass criteria count the COMBAT-MEASURE tell / hit lines of the round (measure-1b2.md).
    // "COMBAT-SCRIPT killed" (the hook, any mode) is the line whose time is the kill's.
    private static void CombatScriptRound(CombatScriptRun run, CombatScriptState st, AICombatSense.Reads sense, float now, string how)
    {
        if (run.RoundSaid) return;
        run.RoundSaid = true;
        var m = sense.Measure;
        bool taken = st.TookAt >= 0f;
        float killedAt = st.KilledAt >= 0f ? st.KilledAt : AICombatChoices.AllKilledAt >= run.FightAt && run.FightAt >= 0f ? AICombatChoices.AllKilledAt : -1f;
        string sec(float a, float b) => a >= 0f && b >= 0f ? (a - b).ToString("F1") : "-";
        bool downed = st.Downed || how == "Down" || AIVitals.Downs > run.Downs0;
        // 2c-p (design-2c.md 11.3): what downed the character — the kind on the round line (downBy=, the last field) and whether
        // that kind is a boss (the game facts); "unread" when the down is not on record yet, "-" without a down
        string downBy = "-"; int downBoss = 0;
        if (downed)
        {
            downBy = "unread";
            try
            {
                var ld = AIVitals.LastDown;
                if (AIVitals.Downs > run.Downs0 && ld != null) downBy = AIDownCause.DownByWord(ld.By, ld.Near);
                if (Enum.TryParse(downBy, out ObjectID dk) && AIGameFacts.Monster((int)dk, 0, out var dgm) == GameFactsHit.Found && dgm != null && dgm.isBoss == true) downBoss = 1;
            }
            catch { }
        }
        AIPlayerSpikeMod.Log($"COMBAT-SCRIPT round fight=#{st.FightN} mode={(AICombatSwitch.Watch ? "watch" : AICombatSwitch.Measure ? "measure:" + AICombatSwitch.Plan.Mode : "fight")} how={how} taken={(taken ? 1 : 0)} killed={(killedAt >= 0f ? 1 : 0)} secondsToKill={sec(killedAt, run.FightAt)} secondsToKillAfterTake={(taken ? sec(killedAt, st.TookAt) : "-")}"
            + $" tells={m.Tells} hits={m.HitsCounted} tellsAfterTake={(taken ? (m.Tells - st.Tells0).ToString() : "-")} hitsAfterTake={(taken ? (m.HitsCounted - st.Hits0).ToString() : "-")} smallDropsLeftOut={m.SmallDrops}"
            + $" released={(st.Released && taken ? 1 : 0)}{(st.Released ? $" why='{st.ReleaseWhy}'" : "")} requests={Calls - run.FightCalls0} requestsWhileHeld={(taken ? (st.CallsHeld + (st.InCharge ? Calls - st.Calls0 : 0)).ToString() : "-")}"
            + $" swings={st.Swings} swingsUnderGate={st.SwingsUnderGate} swingsUnderGateOverTick={st.SwingsUnderGateOverTick} maxFromTake={st.MaxFromTake:F1} restarts={st.Restarts} exceptions={st.Exceptions} hp={sense.Hp} downed={(downed ? 1 : 0)} hitValues=[{string.Join(",", run.HitValues)}] weapon={(st.MeleeSlot >= 0 ? "slot" + st.MeleeSlot : "-")} weaponSwaps={st.WeaponSwaps} eats={st.Eats} hands=[{string.Join(",", run.Hands)}] engageRule={(st.EngageRule == "" ? "-" : st.EngageRule)} retreatRule={(st.RetreatRule == "" ? "-" : st.RetreatRule)} leaveRule={(st.LeaveRule == "" ? "-" : st.LeaveRule)} heldBack={(st.HeldBackSaid ? 1 : 0)} fled={(taken && run.Ep.Fled && run.Ep.FightN == st.FightN ? 1 : 0)} escaped={(AICombatFlee.RoundEscaped(taken, run.Ep, st.FightN) ? 1 : 0)} flights={(run.Ep.FightN == st.FightN ? run.Ep.Flights : 0)} reentry={(taken && run.ReentryNow ? 1 : 0)} reentries={run.Reentries} reentriesModel={run.ModelReentries}"
            + $" holds={st.SafetyHolds} retakes={st.Retakes} heldAtEnd={(st.SafetyHeld ? 1 : 0)} answers={st.Answers} stuckAnswers={st.StuckAnswers} leaveHeld={st.LeaveHelds} fleeAgain={st.FleeAgains} fleeRetry={st.FleeRetries} bossFlee={st.BossFlees} cat={AICombatHandoff.Word(st.Category)}{CombatScriptJumpRound(st)}{CombatScriptRangeRound(st)}{CombatScriptShootRound(st)}{CombatScriptCommitRound(st)} downByBoss={downBoss} downBy={downBy}");
        AICombatRules.NoteOutcome(st, taken, killedAt >= 0f, killedAt >= 0f && run.FightAt >= 0f ? killedAt - run.FightAt : -1f, sense.Hp, m.HitsCounted, downed);   // 2a-1: the fight's outcome on its engage record (yes/no record)
    }

    // 2d-1a (design-2d.md 4.9): the charge body's counts on the round line, before downByBoss= (charges of the held one when it
    // was read; after the take; its charges that hit me; my swings in its window / out of it; forced side picks; relocations)
    // P2 (3.3 J, 6.2 cs-redslime): the jump body's counts — the jumps it saw the air of, the landings that hit me, forced picks, the
    // keep-aways (the walk could not make the dodge) and the moves off the slow floor
    private static string CombatScriptJumpRound(CombatScriptState st)
        => st.Jumps == 0 && st.JumpKeepAways == 0 && st.JumpRelocations == 0 ? "" : $" jumps={st.Jumps} jumpHits={st.JumpHits} jumpForced={st.JumpForced} jumpKeepAway={st.JumpKeepAways} jumpRelocations={st.JumpRelocations}";
    // R 몸 (3.3 R): the straight shots — those at me that passed, that hit me, the dodges walked, the forced picks ("" none)
    private static string CombatScriptRangeRound(CombatScriptState st)
        => st.RangeShots == 0 && st.RangeDodges == 0 ? "" : $" rangeShots={st.RangeShots} rangeHits={st.RangeHits} rangeDodges={st.RangeDodges} rangeForced={st.RangeForced}";
    // 원거리 R1 (design-2c 8.1, 11.3): our shots — the mode at the end, the shots and their fates, the shots fired with the line shut
    // (should be 0), the weapon-mode changes, the learned blocks and the shrunk reach ("" when the ranged weapon was not used)
    private static string CombatScriptShootRound(CombatScriptState st)
        => st.RangedSlot < 0 && st.Shots == 0 && st.Wields == 0 ? "" : $" mode={(st.Ranged ? "ranged:" + st.RangedWhy : "melee")} rangedWeapon=slot{st.RangedSlot} shots={st.Shots} shotHits={st.ShotHits} shotStopped={st.ShotStopped} shotLost={st.ShotLost} shotOther={st.ShotOther} shotUnread={st.ShotUnread} shotsLineShut={st.ShotsLineShut} wields={st.Wields} learned={st.Fire.Blocks} shrinks={st.Fire.Shrinks}";
    private static string CombatScriptCommitRound(CombatScriptState st)
    {
        var m = st.CommitBody;
        string c(int v) => v < 0 ? "-" : v.ToString();
        return $" charges={c(st.CommitCharges)} chargesAfterTake={(st.CommitCharges >= 0 && st.CommitCharges0 >= 0 ? (st.CommitCharges - st.CommitCharges0).ToString() : "-")} chargeHits={m.ChargeHits} punishSwings={st.PunishSwings} offWindowSwings={st.OffWindowSwings} forced={m.ForcedTotal} relocations={m.Relocations}";
    }

    // The heavy observation: the threat reading (the idle watch's way: enemies within the view's corner, AIEdge.ObserveThreat —
    // its way-to-me reading is what costs) through the combat mode, whether each threat targets this character (read now), and
    // the safety valve over those that do.
    private static CombatObserved CombatScriptObserve(World server, Entity player, float now, CombatScriptRun run, bool taking)
    {
        var em = server.EntityManager;
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        run.Threats.Clear(); run.Mine.Clear(); run.Names.Clear(); run.Others = 0; run.MineFoes.Clear();
        float2 vh = AIVision.HalfExtents();
        foreach (var enemy in EnemiesWithin(server, player, math.max(Settings().combatRange, math.length(vh))))
        {
            if (!AIEdge.ObserveThreat(server, player, enemy.e, enemy.id, em.GetComponentData<LocalTransform>(enemy.e).Position, enemy.d, Settings().combatRange) && !CombatScriptRangedOpen(enemy.e, now)) continue;   // 재실기 결함 1: an open-line shooter
            run.Threats.Add(enemy.e);
            bool targetsMe = false;
            try { targetsMe = AIEdge.TargetsMe(server, enemy.e, player); } catch { }
            if (!targetsMe && AICombatSense.Cur.By.TryGetValue(enemy.e, out var hf0) && AICombatScript.HitTargetsMe(false, hf0.HitMeAt > -900f ? now - hf0.HitMeAt : -1f, CombatScriptParams.Default)) targetsMe = true;   // e96808fd 실기 결함 2: it hit me lately (a boss whose target is not read)
            bool pre = !targetsMe && AIApproachRules.IsPreStrike(enemy.e);   // the pre-strike while gathering: taken as one that targets me
            if (targetsMe || pre) { run.Mine.Add(AICombatSense.ThreatOf(em, enemy.e, enemy.id)); run.MineEntity = enemy.e; run.MineFoes.Add(enemy.e); } else run.Others++;
            run.Names.Add($"{enemy.id} {enemy.d:F1}{(targetsMe ? " targetsMe" : pre ? " preStrike" : " notMe")}");
        }
        _inCombat = AICombatChoices.Observe(server, run.Threats.Count > 0, now, "script");
        AICombatSense.Cur.ObserveCost.Add((System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        // the ranged candidate read before the valve (read only), then the '유효 safety' — two or more that target me and no boss: taken as Ok
        // (run.Many), with the ranged weapon when there is one and combatmanyranged.off is not there (⑥r), else in melee (⑥m)
        run.Many = false; run.ManyRanged = false; run.ManySlot = -1; run.ManyWhy = "";
        bool hasRanged = false;
        if (AICombatSwitch.ManyRanged && AICombatSwitch.Ranged && run.Mine.Count > 1) { try { hasRanged = CombatScriptManyArm(server, player, out run.ManySlot); } catch { hasRanged = false; } }
        var safety = AICombatScript.Safety(run.Mine, run.Others, taking, CombatScriptParams.Default, out string why);
        if (safety == CombatSafety.ManyThreats && AICombatScript.ManyBodyOk(run.Mine, hasRanged, AICombatSwitch.ManyRanged, CombatScriptParams.Default, out run.ManyRanged, out run.ManyWhy)) { run.Many = true; safety = CombatSafety.Ok; why = run.ManyWhy; }
        // one enemy left of a many fight — this fight's (the many body holds it, or takes it again after a flight) or one remembered from a
        // many fight lately: a kind no body reads is the many body's guessed melee kind, not the valve's refusal (a boss is refused as before)
        else if (AICombatScript.OneLeftMany(safety, run.Mine.Count, run.Mine.Count == 1 && run.Mine[0].Boss, run.St.Category == CombatFightCategory.ManyRanged && run.St.FightN == AICombatChoices.N,
            run.Mine.Count == 1 && AIFightFoes.For(AIAgent.Cur.Id, AIPlayerSpikeMod.WorldId).KnowsFoe(run.MineEntity.Index, run.MineEntity.Version, now, FightSpotParams.Default)))
        { run.Many = true; safety = CombatSafety.Ok; why = run.ManyWhy = "여러 마리 싸움에 있던 적 — 여럿 몸이 맡음"; }
        bool noMelee = false;
        // review-2cp 재확인 중: a held fight whose retake still waits (AICombatScript.RetakeDue — the same test the hook makes after
        // this observation) runs no weapon pick and no engage decision: one engage line / record / fleerest per retake
        bool retakeWaits = taking && safety == CombatSafety.Ok && run.St.SafetyHeld && !AICombatScript.RetakeDue(run.St, now, _req != null, CombatScriptParams.Default, out _);
        // P1a (전투 전종 설계 3.5.1-3 · 4 · 7): the leave of a fight the script does not hold, judged BEFORE the safety valve's no — a
        // held fight, a released one whose leave check said leave, the first look after an escape (LeaveAsk), a boss
        var lv = CombatScriptLeave(server, player, now, run, taking, safety, retakeWaits);
        if (lv.LeaveNow) return lv;
        if (taking && safety == CombatSafety.Ok && !retakeWaits)
        {
            // the fight would be taken: the enemy it is taken against, and the melee weapon the body will hold (2b: the weapon
            // decision point AICombatDecide.PickWeapon — weapons and damaging tools of the hotbar AND the bag; one line)
            run.Held = run.Many ? CombatScriptNearestMine(run) : run.MineEntity; run.HeldHp = 0;
            run.St.HeldId = run.Held.Index;
            run.St.MeleeSlot = AICombatArms.PickAtTake(server, player, run.Held, run.St, now, out run.WeaponName);
            noMelee = run.St.MeleeSlot < 0;
            // 원거리 R1 (전투 전종 설계 4.3 rows 1 · 10): the ranged weapon of the fight — taken with it when I cannot walk to the enemy
            // and the line is open, or when there is no melee weapon and R1 has a body for the kind; the engage rows reckon with it
            if (run.Many) { try { CombatScriptManyTake(server, player, run); } catch (Exception e) { AIPlayerSpikeMod.LogError("combat script: the many take's ranged pick failed (melee: ⑥m)", e); run.St.Ranged = false; } }
            else
            try { CombatScriptRangedTake(server, player, now, run); } catch (Exception e) { AIPlayerSpikeMod.LogError("combat script: the ranged take failed (melee / flight as before)", e); run.St.Ranged = false; }
            if (run.St.Ranged) noMelee = false;
        }
        // 2a-1: the engage decision point (AICombatDecide.Engage — the rules, then the interim rule; stage 3: the question)
        // 2a-2: a leave runs away (flee) unless it cannot flee
        bool pass = false, flee = false, fleeHealth = false; string passWhy = "";
        if (taking && safety == CombatSafety.Ok && !retakeWaits) { try { pass = AICombatRules.Engage(server, player, now, run.St, run.Held, noMelee, out passWhy, out flee, out fleeHealth); } catch (Exception e) { AIPlayerSpikeMod.LogError("combat script: the engage rules failed (the fight is taken as before)", e); } }
        // ⑥r (design 3.1판 3.10): the engage's health row with the worst one hit of ALL that target me (the leave check's reckoning)
        if (run.Many && taking && safety == CombatSafety.Ok && !retakeWaits && !pass) { try { CombatScriptManyEngage(server, player, now, run, ref pass, ref passWhy, ref flee, ref fleeHealth); } catch (Exception e) { AIPlayerSpikeMod.LogError("combat script: the ⑥r engage leave failed (taken)", e); } }
        // 2c-p (design-2c.md 16.2): the fight's category, from the same reads as the valve (my arms: the take's pick; another arm
        // is read only when there is no melee one)
        var cin = new CombatCategoryIn { Mine = run.Mine.Count, Others = run.Others, Foe = run.Mine.Count == 1 ? run.Mine[0] : default, HasMelee = run.St.MeleeSlot >= 0, ManyBody = run.Many };   // 원거리 R1: the melee pick (a ranged take is not a melee weapon); ⑥r: run.Many
        if (!cin.HasMelee && cin.Mine == 1) { try { cin.HasOtherArm = AICombatArms.Ranged(server, player, out _); if (!cin.HasOtherArm) cin.HasOddArm = AICombatArms.OddArm(server, player); } catch { } }
        var cat = AICombatHandoff.CategoryOf(cin);
        bool rested = false, jumpFlee = false;
        // P2 (전투 전종 설계 3.3 J '무기에 따라', 7절 G2): a jump kind with no melee weapon (a bow only, or nothing) — run away, the
        // landing dodged on the way (the jump body's DodgeOnly); the decision model does not get it (no G2). No way to run: hold.
        // 검수 1 I3 (HEAD 결정, 설계 3.7 G2): from P2 a member with no melee weapon (a bow only, or nothing) runs away in EVERY category
        // the valve passes — the ranged fight is R1's; no way to run: the body holds
        // ⑥r (N5): a ⑥r take with its ranged weapon set has noMelee false already (if (run.St.Ranged) noMelee = false; above) — no flight; without it, the flight as before
        if (taking && safety == CombatSafety.Ok && !retakeWaits && noMelee)
        {
            AICombatSense.Cur.By.TryGetValue(run.Held, out var jf);
            pass = true; fleeHealth = false; jumpFlee = true; noMelee = false;   // the hook's no-melee release is not this fight's
            flee = !AICombatRules.CannotFleeNow(AICombatSense.Cur, run.St, now) && CombatScriptSkill.FleeCanStart(server, player, AICombatSense.Cur, jf, run.St, now);
            passWhy = $"{(cat == CombatFightCategory.Jump ? "점프 종" : AICombatHandoff.Word(cat))} — 근접 무기 없음({(cin.HasOtherArm ? "원거리만" : "무기 없음")}): 달아남{(cat == CombatFightCategory.Jump ? " + 착지 비킴" : "")} (P2 3.3 J · 3.7 G2)";
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT {(cat == CombatFightCategory.Jump ? "jump noMelee" : "noMelee")} fight=#{run.St.FightN} e={run.St.HeldId} cat={AICombatHandoff.Word(cat)} otherArm={(cin.HasOtherArm ? 1 : 0)} flee={(flee ? 1 : 0)}{(flee ? "" : $" cannotFlee='{run.St.CannotFleeWhy}' answer={AICombatHandoff.CannotFleeAnswer(cat, false)}")} — taken to run away, not the decision model's (the ranged fight is R1's)");
        }
        // 2026-11-15 검수 중5: no leave → re-take → leave loop — a health leave from the enemy a health flight escaped from
        // lately, with my health not risen, is not run again: the leave lets the fight go (the hook's pass branch: '안 맡음')
        bool fleeAgain = false;
        // P1a (3.5.1-6): the rest of a slow enemy (a slime: chase ≤ 0.8 × my walk) is no reason to stay — run away again (counted)
        if (pass && flee && fleeHealth && AICombatFlee.FleeRest(run.HealthEscFoe, run.HealthEscAt, run.HealthEscHp, run.St.HeldId, AICombatSense.Cur.Hp, now, CombatScriptParams.Default)
            && AICombatHandoff.FleeRestAnswer(cat, CombatScriptSlower(run.Held)) == CombatHandAnswer.Flee)
        {
            fleeAgain = true; run.FleeRests++;
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT fleerest fight=#{run.St.FightN} e={run.St.HeldId} {now - run.HealthEscAt:F1}s after a health flight escaped from it, hp {AICombatSense.Cur.Hp} <= {run.HealthEscHp}: fleeAgain — it is slower than {CombatScriptParams.Default.FleeSlowerShare:F1} × my walk, taken to run away again (P1a 3.5.1-6; rests {run.FleeRests})");
        }
        else if (pass && flee && fleeHealth && AICombatFlee.FleeRest(run.HealthEscFoe, run.HealthEscAt, run.HealthEscHp, run.St.HeldId, AICombatSense.Cur.Hp, now, CombatScriptParams.Default))
        {
            flee = false; run.FleeRests++; rested = true;
            passWhy += $" — 같은 적에게서 체력 이유로 달아난 지 {now - run.HealthEscAt:F0}초, 체력 그대로: 다시 달아나지 않음";
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT fleerest fight=#{run.St.FightN} e={run.St.HeldId} {now - run.HealthEscAt:F1}s after a health flight escaped from it, hp {AICombatSense.Cur.Hp} <= {run.HealthEscHp}: not taken to run away again — {(AICombatHandoff.Answer(CombatHandBranch.FleeRest, cat) == CombatHandAnswer.LetGo ? "let go to the decision model" : run.St.FoeAvoid == CombatAvoid.Unavoidable ? "answer=fightOn (review-2cp 상-2: it cannot be dodged — no hold body): taken to fight, no health flight while the rest lasts" : cat == CombatFightCategory.Charge ? "answer=hold (design-2d 4.2 제안 6: the charge body's rest — dodges, strikes a window only within " + CommitProfile.Brute.RestCloseMax.ToString("F1") + " tiles; ends at a hit or " + CombatScriptParams.Default.HoldMaxSeconds.ToString("F0") + "s)" : "answer=hold (design 8.3): taken to hold the place (dodge and bait, no strike; ends at a hit or " + CombatScriptParams.Default.HoldMaxSeconds.ToString("F0") + "s)")} (rest {CombatScriptParams.Default.HealthFleeRestSeconds:F0}s, rests {run.FleeRests})");
        }
        // 2c-p (design 8.3): the script's answer to a leave that cannot run — the health flight's rest: hold; a non-health leave: fight on (① only)
        run.LastPassWhy = passWhy ?? "";
        // review-2cp 상-2: an enemy that cannot be dodged gets no hold body — the fighting body (FightOn), the rest keeps the health leaves off
        var passAnswer = !pass ? CombatHandAnswer.LetGo : fleeHealth ? (rested ? (run.St.FoeAvoid == CombatAvoid.Unavoidable ? AICombatHandoff.Answer(CombatHandBranch.NonHealthCannotFlee, cat) : AICombatHandoff.Answer(CombatHandBranch.FleeRest, cat)) : CombatHandAnswer.LetGo) : AICombatHandoff.Answer(CombatHandBranch.NonHealthCannotFlee, cat);
        bool retreat = pass && flee && fleeHealth && AICombatFlee.RetreatFlight(run.HealthEscCountFoe, run.HealthEscFirstAt, run.HealthEscCount, run.St.HeldId, now, CombatScriptParams.Default);
        if (jumpFlee && !flee) passAnswer = AICombatHandoff.CannotFleeAnswer(cat, CombatScriptSkill.LastResortPick(server, player, run.St, now, run.St.CannotFleeWhy));   // P2: no way to run — the jump body holds; R1 실기 결함 3: a ranged weapon there (no candidate) fights on
        var obs = new CombatObserved { FightOn = AICombatChoices.On, FightN = AICombatChoices.N, Threats = run.Threats.Count, Mine = run.Mine.Count, Safety = safety, SafetyWhy = why, NoMelee = noMelee, Pass = pass, PassWhy = passWhy, Flee = flee, FleeHealth = fleeHealth, PassAnswer = passAnswer, Category = cat, Rested = rested && passAnswer != CombatHandAnswer.LetGo };
        obs.FleeAgain = fleeAgain; obs.RetreatToEnd = retreat;   // P1a (3.5.1-6)
        return obs;
    }

    // 원거리 R1 (전투 전종 설계 4.3 rows 1 · 10, design-2c 3.2 · 3.3): the ranged pick and the weapon mode at the take. I cannot walk to it:
    // its reach kind (AIEdge.ReachOf — my way to its tile) is neither Open nor Door. The line: Core/AICombatFire.FireLine over the walk map.
    private static void CombatScriptRangedTake(World server, Entity player, float now, CombatScriptRun run)
    {
        var st = run.St; var P = CombatScriptParams.Default;
        st.RangedSlot = -1; st.Ranged = false; st.RangedLast = false; st.RangedWhy = ""; st.RangedRecoil = 0f; st.RangedFirst = false; st.SwitchBacks = 0;
        if (!AICombatSwitch.Ranged || run.Mine.Count != 1) return;
        var sense = AICombatSense.Cur;
        sense.By.TryGetValue(run.Held, out var foe);
        bool hasMelee = st.MeleeSlot >= 0;
        var cin = new CombatCategoryIn { Mine = 1, Others = run.Others, Foe = run.Mine[0], HasMelee = hasMelee };
        var arms = AICombatArms.ReadRanged(server, player);
        int k = AICombatFire.PickRanged(arms, P, out _);
        cin.HasOtherArm = k >= 0;
        var cat = AICombatHandoff.CategoryOf(cin);
        if (k < 0) return;
        bool unreachable = false; string reach = "-"; var line = new FireLineOut { Open = true, Why = "" };
        var ti = new AICombatFire.TakeIn { Cat = cat, HasMelee = hasMelee, HasRanged = true, RangedOn = P.RangedOn };
        if (foe != null)
        {
            if (hasMelee)
            {
                var r = AIEdge.ReachOf(server, player, AIEdge.EnemyTile(server, foe.Pos), foe.Id, foe.E);
                reach = r.kind.ToString(); unreachable = r.kind != ReachKind.Open && r.kind != ReachKind.Door;
            }
            AICombatSense.Ground(server, player, sense, now); line = CombatScriptSkill.FireLineOf(server, player, sense, foe, st.Fire, now);
            // 원거리 R2 (4.3): the reckoning of this enemy with the melee weapon (row 2 one swing; row 5 the hits I can take), its walk and reach
            var f = AICombatRules.Of(server, player, foe, sense, st, now);
            ti.OneSwing = f.Ok && f.HitsToKill == 1 && hasMelee;
            ti.Careful = f.Ok && AICombatFire.Careful(f.HitsICanTake, P);
            ti.Dist = foe.Dist; ti.Chase = foe.Kind != null && foe.Kind.Chase > 0f ? foe.Kind.Chase : P.FoeChaseFallback; ti.Reach = foe.Kind != null && foe.Kind.Reach > 0f ? foe.Kind.Reach : P.FoeReachFallback;
            ti.Slow = foe.Kind != null && AICombatFire.KeepsOff(foe.Kind.Chase, P.Walk, foe.Kind.Range || foe.Kind.RangeMax > 0f, P);
        }
        ti.Unreachable = unreachable; ti.LineOpen = line.Open;
        var mode = AICombatFire.TakeMode(ti, P, out string why);
        if (mode == CombatWeaponMode.None) { AIPlayerSpikeMod.Log($"COMBAT-SCRIPT ranged take fight=#{st.FightN} e={st.HeldId} cat={AICombatHandoff.Word(cat)} mode=None why={why} — not R1/R2's (the flight as P2)"); return; }
        // 원거리 R2: the ranged weapon is kept beside the melee one (the switch, the charge body's Keep shots)
        st.RangedSlot = AICombatArms.PickRanged(server, player, st, why, out var arm);
        if (st.RangedSlot < 0) return;
        st.RangedRecoil = arm.Recoil; st.RangedWhy = why;
        st.RangedFirst = cat == CombatFightCategory.Melee1 && hasMelee && (why == "first" || why == "first:near");   // design-2c 5.5: ranged first, back to it when far (E1)
        st.Ranged = mode == CombatWeaponMode.Ranged;
        AIPlayerSpikeMod.Log($"COMBAT-SCRIPT wield fight=#{st.FightN} to={(st.Ranged ? "ranged" : "melee")} why={why} {(st.Ranged ? "slot" + st.RangedSlot + ":" + arm.Id : "slot" + st.MeleeSlot)} ranged=slot{st.RangedSlot}:{arm.Id} melee={(hasMelee ? "slot" + st.MeleeSlot : "-")} cat={AICombatHandoff.Word(cat)} reach={reach} line {line.Text()} d={(foe != null ? foe.Dist.ToString("F1") : "-")} chase={ti.Chase:F1} switchTiles={AICombatFire.SwitchTiles(0f, 0f, ti.Chase, ti.Reach, P):F1} firstShotMin={AICombatFire.FirstShotMin(ti.Chase, ti.Reach, P):F1} slow={(ti.Slow ? 1 : 0)} careful={(ti.Careful ? 1 : 0)} oneSwing={(ti.OneSwing ? 1 : 0)} (원거리 R2 4.3)");
    }

    // ---- ⑥r (여러 마리 원거리 design 3.1판 2.2 · 3.9 · 3.10)
    // the ranged candidate (read only): a straight-shot weapon that is a candidate and not worn, hotbar or bag
    private static bool CombatScriptManyArm(World server, Entity player, out int slot)
    {
        slot = -1;
        var arms = AICombatArms.ReadRanged(server, player);
        int k = AICombatFire.PickRanged(arms, CombatScriptParams.Default, out _);
        if (k < 0) return false;
        slot = arms[k].Slot; return true;
    }
    // the first target of a ⑥r take: the nearest of those that target me (the many body picks its own from the first frame)
    private static Entity CombatScriptNearestMine(CombatScriptRun run)
    {
        var sense = AICombatSense.Cur; Entity best = run.MineEntity; float bd = float.MaxValue;
        foreach (var e in run.MineFoes) if (sense.By.TryGetValue(e, out var f) && f.Dist < bd) { bd = f.Dist; best = e; }
        return best;
    }
    // the take's ranged weapon (instead of CombatScriptRangedTake, which is 1:1's): the pick, RangedWhy "many" (no first / unreachable branch)
    // the many body's take: ⑥r with the ranged weapon (run.ManyRanged and one picked), else ⑥m with the melee pick (or none: the no-melee flight)
    private static void CombatScriptManyTake(World server, Entity player, CombatScriptRun run)
    {
        var st = run.St;
        st.RangedSlot = -1; st.Ranged = false; st.RangedLast = false; st.RangedWhy = ""; st.RangedRecoil = 0f; st.RangedFirst = false; st.SwitchBacks = 0;
        string arm = "";
        if (run.ManyRanged)
        {
            st.RangedSlot = AICombatArms.PickRanged(server, player, st, "many", out var a);
            if (st.RangedSlot >= 0) { st.Ranged = true; st.RangedWhy = "many"; st.RangedRecoil = a.Recoil; arm = a.Id.ToString(); }
        }
        var kinds = new List<ManyThreat>(run.Mine.Count);
        foreach (var t in run.Mine) kinds.Add(new ManyThreat { Kind = AICombatMany.KindOf(t) });
        AIPlayerSpikeMod.Log($"COMBAT-SCRIPT many take fight=#{st.FightN} foes={run.Mine.Count} kinds={AICombatMany.KindsText(kinds)} weapon={(st.Ranged ? $"slot{st.RangedSlot}:{arm}" : "melee")} melee={(st.MeleeSlot >= 0 ? "slot" + st.MeleeSlot : "-")} why='{run.ManyWhy}' ({(st.Ranged ? "⑥r" : "⑥m")})");
    }
    // the engage's health row with the worst one hit of all that target me (AICombatRules.LeaveCheck — the same reckoning as the escape's)
    private static void CombatScriptManyEngage(World server, Entity player, float now, CombatScriptRun run, ref bool pass, ref string passWhy, ref bool flee, ref bool fleeHealth)
    {
        var sense = AICombatSense.Cur;
        var mine = new List<AICombatSense.Foe>();
        foreach (var e in run.MineFoes) if (sense.By.TryGetValue(e, out var f) && f.Kind != null) mine.Add(f);
        var lc = AICombatRules.LeaveCheck(server, player, sense, mine, ix => run.SeenBy.TryGetValue(ix, out int v) ? v : 0, now, true);   // 검수 1 사소 4: the swings summed (R1)
        // 결함 3 (2026-11-26): the stay too — the one hit the take reckoned, to hold against the hits taken (no flight reckoned)
        if (!lc.Leave) { AIPlayerSpikeMod.Log($"COMBAT-SCRIPT many engage fight=#{run.St.FightN} stay worst={(string.IsNullOrEmpty(lc.Worst) ? "-" : lc.Worst)} oneHit={lc.OneHit} hitsICanTake={lc.HitsICanTake}"); return; }
        sense.By.TryGetValue(run.Held, out var held);
        // 'cannot flee' ④: a ranged chaser would down me in the flight — the health leave stays (taken, the rows say ranged-pursuit)
        bool pursued = AICombatRules.PursuedNow(server, player, sense, run.St, now, ix => run.SeenBy.TryGetValue(ix, out int v) ? v : 0);
        bool canFlee = !pursued && !AICombatRules.CannotFleeNow(sense, run.St, now) && CombatScriptSkill.FleeCanStart(server, player, sense, held, run.St, now);
        // 검수 1 중요 1: no way to run — not a pass (a pass with no flight lets the fight go to the decision model for good); it is taken and the
        // fight's escape rows answer 'cannot flee' (fight on) — never worse than the switch off (SafetyHold)
        AIPlayerSpikeMod.Log($"COMBAT-SCRIPT many engage fight=#{run.St.FightN} leave worst={(string.IsNullOrEmpty(lc.Worst) ? "-" : lc.Worst)} oneHit={lc.OneHit} hitsICanTake={lc.HitsICanTake} sumHitsToKill={lc.HitsToKill} flee={(canFlee ? 1 : 0)}{(canFlee ? "" : pursued ? " — a ranged chaser (④): taken, the fight's rows answer ranged-pursuit" : " — no way to run: taken, the fight's rows answer cannot-flee")} (⑥r 3.10)");
        if (!AICombatMany.EngagePass(lc.Leave, canFlee)) return;
        pass = true; fleeHealth = true; flee = true;
        passWhy = $"여럿 — 가장 센 한 대({lc.Worst} {lc.OneHit})에 버팀 {lc.HitsICanTake}대 (⑥r 3.10)";
    }

    // P1a (3.3 J, 3.5.1-6): the enemy is slower than FleeSlowerShare × my walk and not ranged (a slime: 1.5 tiles/s)
    private static bool CombatScriptSlower(Entity e)
    {
        var sense = AICombatSense.Cur;
        if (e == Entity.Null || !sense.By.TryGetValue(e, out var f) || f.Kind == null) return false;
        var P = CombatScriptParams.Default;
        return AICombatFlee.Slower(f.Kind.Chase, P.Walk, f.Kind.Range, P);
    }

    // ---- P1a (전투 전종 설계 개정 2, 3.5.1-3 · 4 · 6 · 7): the leave of a fight the script does not hold, at the heavy observation —
    // judged when the fight is about to be taken and the safety valve says no (a held fight: SafetyHeld, a released one lifted by
    // its leave check), the retake still waits, the first look after an escape (LeaveAsk) asks, or the enemy is a boss. The
    // threats are those read afresh as targeting this character; the one hit is the worst of them (3.5.1-1). A leave:
    //   1. the real weapon pick (PickAtTake: MeleeSlot), 2. the flight planned here (FleeCanStart → PlanFlight; R2-I4) — the rest
    //   of a health flight and the third flight from the same enemy are the same count as the engage's (R2-I3), 3. no way to run:
    //   the 'cannot flee' answer (FightOn / Hold / FleeRetry — never a release, R2-B1). The decision model's eat with the food in
    //   the hand finishing within 0.2 s goes first (the observation is owed again next frame).
    private static CombatObserved CombatScriptLeave(World server, Entity player, float now, CombatScriptRun run, bool taking, CombatSafety safety, bool retakeWaits)
    {
        var P = CombatScriptParams.Default;
        var st = run.St; var sense = AICombatSense.Cur;
        var none = new CombatObserved { FightOn = AICombatChoices.On, FightN = AICombatChoices.N, Threats = run.Threats.Count, Mine = run.Mine.Count, Safety = safety };
        bool ask = st.LeaveAsk; st.LeaveAsk = false;
        if (safety == CombatSafety.NotYet || run.Mine.Count == 0) return none;
        // 검수 1 I4: a boss among those that target me comes before their count — the boss's flight (with its category as one)
        int bossAt = AICombatScript.BossIndex(run.Mine);
        bool boss = bossAt >= 0 && bossAt < run.MineFoes.Count;
        // in charge (any category): only a boss that joins the fight (the hook orders the boss's flight in that fight)
        if (!taking && !(boss && st.FightN == AICombatChoices.N && !st.Fleeing && !st.FleeOrder && !st.FleeRetry && !st.BossFlee)) return none;
        var cin0 = boss ? new CombatCategoryIn { Mine = 1, Others = run.Others, Foe = run.Mine[bossAt], HasMelee = true } : new CombatCategoryIn { Mine = run.Mine.Count, Others = run.Others, Foe = run.Mine.Count == 1 ? run.Mine[0] : default, HasMelee = true };
        var cat0 = AICombatHandoff.CategoryOf(cin0);
        run.BossName = boss ? run.Mine[bossAt].Name : null;
        if (!(boss || safety != CombatSafety.Ok || retakeWaits || ask)) return none;
        var mine = new List<AICombatSense.Foe>();
        foreach (var e in run.MineFoes) if (sense.By.TryGetValue(e, out var f) && f.Kind != null) mine.Add(f);
        var lc = AICombatRules.LeaveCheck(server, player, sense, mine, ix => run.SeenBy.TryGetValue(ix, out int v) ? v : 0, now);
        if (!boss && !lc.Leave) return none;
        // 'cannot flee' ④: a ranged chaser would down me in the flight — the health leave does not run; the fight goes on as it is (the
        // decision model's, or the take as without the leave)
        if (!boss && AICombatRules.PursuedNow(server, player, sense, st, now, ix => run.SeenBy.TryGetValue(ix, out int v) ? v : 0))
        {
            if (!st.PursuedLeaveSaid) { st.PursuedLeaveSaid = true; AIPlayerSpikeMod.Log($"COMBAT-SCRIPT leave-held fight=#{st.FightN} why='{st.PursuedWhy}' rule={lc.Call.Rule} worst={lc.Worst ?? "-"} oneHit={lc.OneHit} hp={lc.Hp} — a health leave from a ranged chaser (④): no flight, the fight goes on as it is ({(taking ? "the take" : "in charge")}, safety={safety})"); }
            return none;
        }
        // 3.5.1-5: the decision model's eat about to finish goes first (one frame at a time, LeaveEatWaitSeconds at most)
        if (AIBody.Current is EatSkill es && es.Status == SkillStatus.Running && AICombatScript.LeaveWaitsForEat(true, es.HeldFor(now), P))
        {
            st.ObserveOwed = true; st.LeaveAsk = true;
            if (!run.LeaveEatSaid) { run.LeaveEatSaid = true; AIPlayerSpikeMod.Log($"COMBAT-SCRIPT leave-held fight=#{st.FightN} wait=eat held {es.HeldFor(now):F2}s — the decision model's eat finishes first (3.5.1-5)"); }
            return none;
        }
        // 1. the enemy it is taken against, the real weapon pick
        Entity held = run.MineEntity;
        if (lc.TargetId >= 0) foreach (var f in mine) if (f.E.Index == lc.TargetId) held = f.E;
        if (boss) held = run.MineFoes[bossAt];
        if (boss) run.BossId = run.MineFoes[bossAt].Index;
        // in charge the held enemy and the weapon stay the skill's
        if (taking) { run.Held = held; run.HeldHp = 0; st.HeldId = held.Index; st.MeleeSlot = AICombatArms.PickAtTake(server, player, held, st, now, out run.WeaponName); }
        if (run.SeenBy.TryGetValue(held.Index, out int seen) && seen > st.OneHitSeen) st.OneHitSeen = seen;
        var cin = cin0; cin.HasMelee = st.MeleeSlot >= 0;
        if (!cin.HasMelee && cin.Mine == 1) { try { cin.HasOtherArm = AICombatArms.Ranged(server, player, out _); } catch { } }
        var cat = AICombatHandoff.CategoryOf(cin);
        // 2. the rest of a health flight from it (3.5.1-6) and the flight
        var ans = CombatHandAnswer.Flee; bool again = false, retreat = false; string rest = "";
        if (!boss && AICombatFlee.FleeRest(run.HealthEscFoe, run.HealthEscAt, run.HealthEscHp, held.Index, sense.Hp, now, P))
        {
            ans = AICombatHandoff.FleeRestAnswer(cat, CombatScriptSlower(held)); again = ans == CombatHandAnswer.Flee; run.FleeRests++;
            rest = $" fleerest={(again ? "fleeAgain" : ans.ToString())}";
        }
        if (!boss) retreat = AICombatFlee.RetreatFlight(run.HealthEscCountFoe, run.HealthEscFirstAt, run.HealthEscCount, held.Index, now, P);
        string cannot = "";
        if (ans == CombatHandAnswer.Flee)
        {
            sense.By.TryGetValue(held, out var hf);
            bool can = !AICombatRules.CannotFleeNow(sense, st, now) && CombatScriptSkill.FleeCanStart(server, player, sense, hf, st, now);
            if (!can) { ans = AICombatHandoff.CannotFleeAnswer(cat, st.MeleeSlot >= 0); cannot = $" cannotFlee=1('{st.CannotFleeWhy}') answer={ans}"; }
        }
        string why = boss ? $"보스 {run.BossName}: 맞서지 않고 물러남" : $"이탈 규칙 — {lc.Call.Why} (규칙 {lc.Call.Rule}, 맡지 않은 싸움)";
        run.LastPassWhy = $"why='{why}' worst={lc.Worst ?? "-"} oneHit={lc.OneHit} taken src={lc.Src ?? "-"} hp={lc.Hp} hitsICanTake={(lc.HitsICanTake == int.MaxValue ? "?" : lc.HitsICanTake.ToString())} hitsToKill={(lc.HitsToKill == int.MaxValue ? "?" : lc.HitsToKill.ToString())} weapon=slot{st.MeleeSlot}{rest}{cannot}";
        st.EngageRule = boss ? "boss:leave" : "one-hit-down:leave"; st.LeaveRule = st.EngageRule; if (taking) st.HpAtFight = sense.Hp;
        return new CombatObserved
        {
            FightOn = AICombatChoices.On, FightN = AICombatChoices.N, Threats = run.Threats.Count, Mine = run.Mine.Count, Safety = safety, SafetyWhy = "", Category = cat,
            LeaveNow = true, LeaveWhy = why, LeaveBoss = boss, LeaveAnswer = ans, FleeAgain = again, RetreatToEnd = AICombatScript.LeaveRetreat(retreat, ans),   // 검수 1 I2
        };
    }

    // design 2.1: while the door-closing tail runs the skill's Tick is not called — a hit that is coming (an enemy in its
    // wind-up or attack with this character inside its zone) or a threat that targets this character within TailCutTiles
    // cuts the tail (the door stays owed); otherwise the close finishes.
    private static bool CombatScriptTailDanger(AICombatSense.Reads sense, CombatScriptRun run)
    {
        var P = CombatScriptParams.Default;
        foreach (var f in sense.Foes)
        {
            if (f.Phase > 0 && f.Dist <= f.Zone) return true;
            if (f.TargetsMe && f.Dist <= P.TailCutTiles && run.Threats.Contains(f.E)) return true;
        }
        return false;
    }

    private static void CombatScriptStart(World server, Entity player, float now, CombatScriptRun run, string why, AICombatSense.Reads sense)
    {
        var st = run.St;
        var cur = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current : null;
        if (why == "takeover")
        {
            run.WasKey = cur != null && !(cur is CombatScriptSkill) ? $"{cur.Name}({cur.Key})" : "";
            // the request in flight is billed although its answer is not read: counted with the last call's tokens (estimate,
            // as the charge trigger does)
            string dropped = "";
            if (_req != null)
            {
                int est = S._lastTokens;
                if (est > 0) { AddUsage(est, est * Settings().usdPerMillionInputTokens / 1e6); TokensThisSession += est; }
                dropped = $"; request #{_reqId} in flight {now - _reqStart:F2}s dropped (usage counted ~{est} tokens, estimate)";
            }
            CancelPendingChoices("전투 스크립트가 맡음");   // the queued answer, the held switch, the next swing, the prefetch, the request and the preparation
            StepScriptDropPicks("combat takeover");
            try { AIVitals.NoteChoice(AICombatSwitch.Measure ? $"전투 스크립트(측정: {AICombatSwitch.Plan.Text})" : "전투 스크립트(싸움)"); } catch { }
            st.Tells0 = sense.Measure.Tells; st.Hits0 = sense.Measure.HitsCounted; st.Calls0 = Calls; st.CallsHeld = 0;
            st.TakeX = sense.Me.x; st.TakeY = sense.Me.z;
            // how late the script is: the enemies read every frame before this (the first one within reach of the sense, a wind-up
            // running now). senseTargetsMe is the sense's 0.2 s value (stale at this moment); the valve used the one read now.
            var near = sense.Nearest(f => run.Threats.Contains(f.E));
            string foe = near == null ? "threat not read by the sense yet"
                : $"{near.Id} {near.Dist:F2} tiles phase={near.Phase} left={near.PhaseLeft:F3} cooldownLeft={near.CooldownLeft:F3} senseTargetsMe={(near.TargetsMe ? 1 : 0)} blocked={(near.Blocked ? 1 : 0)} hitMeAgo={(near.HitMeAt > -900f ? (now - near.HitMeAt).ToString("F2") : "-")} zone={near.Zone:F2} zoneOf={AICombatSense.ZoneOf(near, sense)}";
            // 2a-2: the same enemy taken again soon after an escape from it (design 6 / cs-flee: counted)
            run.ReentryNow = AICombatFlee.Reentry(run.LastEscFoe, run.LastEscAt, st.HeldId, now, CombatScriptParams.Default);
            // live-2d1a-2 결함 A (판단): the same brute taken again soon after its fight closed — the place's forced count goes on
            if (st.Category == CombatFightCategory.Charge && st.CommitBody.ForcedTotal == 0 && AICombatCommit.CarriesOver(run.CarryFoe, run.CarryAt, st.HeldId, now, CommitProfile.Brute))
            {
                st.CommitBody.Forced = run.CarryForced; st.CommitBody.ForcedTotal = run.CarryForcedTotal; st.CommitBody.Relocations = run.CarryRelocations;
                AIPlayerSpikeMod.Log($"COMBAT-SCRIPT commit carry fight=#{st.FightN} e={st.HeldId} {now - run.CarryAt:F1}s after its last fight closed: forced {run.CarryForced} (in fight {run.CarryForcedTotal}), relocations {run.CarryRelocations} go on");
            }
            if (run.ReentryNow) { run.Reentries++; AIPlayerSpikeMod.Log($"COMBAT-SCRIPT reentry fight=#{st.FightN} e={st.HeldId} {now - run.LastEscAt:F1}s after escaping from it (re-entries {run.Reentries})"); }
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT take fight=#{st.FightN} entry='{AICombatChoices.Why}' was={(run.WasKey == "" ? "-" : run.WasKey)} body={(AICombatSwitch.Measure ? "measure:'" + AICombatSwitch.Plan.Text + "'" : st.FleeOrder ? "flee:'" + st.FleeWhy + "'" : st.HoldNoStrike ? "hold:'fleerest'" : st.PassAnswer == CombatHandAnswer.FightOn ? "fightOn:'" + run.LastPassWhy + "'" : "fight")} cat={AICombatHandoff.Word(st.Category)} retakes={st.Retakes} weapon=slot{st.MeleeSlot}:{run.WeaponName}{(st.Ranged ? $" ranged=slot{st.RangedSlot}:{st.RangedWhy}" : "")} fightSeenToTake={now - st.FightSeenAt:F3}s waited={(run.WaitSaid ? 1 : 0)} heavyObservations={st.Heavies} mine={run.Mine.Count} others={run.Others} threats=[{string.Join(", ", run.Names)}] myRadius={sense.BodyRadiusRead:F2}(read){(sense.BodyAssumed ? $"→{sense.BodyRadius:F2}(assumed)" : "")} firstEnemyInSense={(sense.FirstFoeAt >= 0f ? (now - sense.FirstFoeAt).ToString("F2") + "s ago" : "-")} foe=[{foe}] {sense.Clock.Text()}{dropped}");
        }
        else
            AIPlayerSpikeMod.Log($"COMBAT-SCRIPT {why} fight=#{st.FightN} (starts {st.Starts}, restarts {st.Restarts}, tail cuts {st.TailCuts}, exceptions {st.Exceptions}){(cur != null ? $" over '{cur.Name}'{(AIBody.TailRunning ? " closing its door" : "")}" : "")}");
        var skill = new CombatScriptSkill(st, why);
        run.Restarting = cur is CombatScriptSkill;
        _applying = true;   // the skill this one cuts is the brain's own switch: its end asks nothing (as Apply does)
        try { AIBody.StartSkill(server, player, skill, now); }
        finally { _applying = false; run.Restarting = false; }
        if (why == "takeover") CombatScriptTaken(run, st, now, sense.Me.x, sense.Me.z, cur != null && !(cur is CombatScriptSkill) ? cur.Key : "");   // 2a-2 (design 5.3): at the takeover only, not at a restart
        if (AIBody.Current != skill) AIPlayerSpikeMod.Log($"COMBAT-SCRIPT start refused or ended at once (fight=#{st.FightN}, {why}): status {skill.Status} '{skill.Reason}'");
    }

    // From CombatScriptSkill.Cleanup, for every end of the combat skill. The hook's own restart cleans nothing; the fight's
    // end, a release and the switch going off hand the fight back (the brain's own "기술 끝" call follows from OnSkillEnded).
    internal static void CombatScriptSkillEnded(CombatScriptSkill s, float now)
    {
        if (!_cbRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var run) || run.St == null) return;
        var st = run.St;
        var cause = AICombatScript.EndCause(s.Status == SkillStatus.Done, s.Status == SkillStatus.Failed, s.End == SkillEnd.Down, run.Restarting, s.SelfEnd);
        // 1b-2 (measured: 11 of 14 ends were OutsideStop '자기 방어 끝…'): a stop from outside after the fight itself has ended —
        // the no-goal self-defence episode ends the combat mode and then stops the skill — is the fight's end, not an
        // interruption: handed back, no restart
        bool fightOver = cause == CombatEndCause.OutsideStop && !AICombatChoices.On;
        if (fightOver) cause = CombatEndCause.ModeEnded;
        bool wasReleased = st.Released;
        st.CallsHeld += Calls - st.Calls0; st.Calls0 = Calls;
        var fx = st.ApplyEnd(cause, CombatScriptParams.Default, now, s.Reason ?? "");
        if (fx.HandBack)
        {
            // what asked for an early decision while the script held the fight (EmergencyNow, ChargeTrigger) is over
            S._urgentCharge = false; S._needEmergency = false; S._chargePend.Clear();
            // 2d-1a (design-2d.md 4.7, H6): … and the charge's own call raised meanwhile (a new anticipation after this asks as before)
            if (AICombatCommit.DropsCall(_needCall, _needReason)) { _needCall = false; _needReason = ""; AIPlayerSpikeMod.Log($"COMBAT-SCRIPT chargeflags fight=#{st.FightN}: the charge call raised while the script held the fight is dropped at the hand-back"); }
        }
        if (fx.HandBack || cause == CombatEndCause.Down) CombatScriptDropWalkObservations(s, st);   // 검수 S5: the Down end too
        // 실기 뒤 고침 D: when this end releases the stretch, a flight still on ends now with the value the event's Why will
        // have (the mode's end while running = Escaped, a down = Down, the rest Dropped) — before the round line reads it
        bool releases = AICombatFlee.EndEvent(cause, st.Released, run.Ep.Escaped, run.Ep.Fleeing, CombatScriptAllKilled(run, st), out var endWhy);
        if (releases && run.Ep.Open && run.Ep.FlightOn) CombatScriptFlightOver(run, AICombatFlee.FlightEndFor(endWhy), "기술 끝 " + cause + (string.IsNullOrEmpty(s.Reason) ? "" : ": " + s.Reason), now, "skill end " + cause);
        st.Fleeing = false;
        if (cause != CombatEndCause.HookRestart && st.Category == CombatFightCategory.Charge && st.HeldId >= 0) { run.CarryFoe = st.HeldId; run.CarryAt = now; run.CarryForced = st.CommitBody.Forced; run.CarryForcedTotal = st.CommitBody.ForcedTotal; run.CarryRelocations = st.CommitBody.Relocations; }   // live-2d1a-2 결함 A
        float held = st.TookAt >= 0f ? now - st.TookAt : 0f;
        var gc = AICombatSense.Cur.GroundCost;
        AIPlayerSpikeMod.Log($"COMBAT-SCRIPT end fight=#{st.FightN} cause={cause} after {now - s.StartTime:F1}s status={s.Status} reason='{s.Reason}'{(fightOver ? " (the fight had ended before this stop: counted as its end)" : "")} handBack={(fx.HandBack ? 1 : 0)} (starts {st.Starts}, restarts {st.Restarts}, tail cuts {st.TailCuts}, exceptions {st.Exceptions}) observations: heavy={st.Heavies} light={st.Lights} in {held:F1}s held ({(held > 0.5f ? (st.Heavies / held).ToString("F2") : "-")} heavy/s) heavyBy=[{CombatScriptHeavyBy(run)}] groundReads={gc.Calls} ({(held > 0.5f ? (gc.Calls / held).ToString("F1") : "-")}/s, mean {gc.Mean:F3}ms, max {gc.Max:F3}ms, failed {AICombatSense.Cur.Ground.Fails}){(st.Released && !wasReleased ? $" — released: {st.ReleaseWhy}" : "")}");
        if (cause != CombatEndCause.HookRestart)
        {
            try
            {
                var sense = AICombatSense.Cur; AICombatSense.SummaryLine(sense, $"fight #{st.FightN} {cause}"); AICombatSense.CostLine(sense, now, "skill end");
                // the round line when the fight is over for the script (not when the hook will start the skill again)
                // 2c-p: not at a safety hold's end — the script may take the fight again; the round line comes at the fight's end
                // P1a (3.5.1-6): not at an escape's end either — the fight goes on (a new take may follow); its round line at its end
                if ((cause != CombatEndCause.OutsideStop && cause != CombatEndCause.Exception || st.Released) && !(cause == CombatEndCause.Released && st.EndedByEscape) && !(cause == CombatEndCause.Released && st.SafetyHeld && !st.Released) && cause != CombatEndCause.Down) CombatScriptRound(run, st, sense, now, cause.ToString());
            }
            catch (Exception e) { AIPlayerSpikeMod.LogError("combat script: summary failed", e); }
        }
        // 2a-2 (design 5.3, 9.6-7): the one Released of this held stretch when the skill's end is the fight's end for the
        // script — none at the hook's own restart, an outside stop it restarts, a first exception
        if (AICombatFlee.EndEvent(cause, st.Released, run.Ep.Escaped, run.Ep.Fleeing, CombatScriptAllKilled(run, st), out var rwhy)) CombatScriptReleased(run, rwhy, "skill end " + cause);
    }
}
