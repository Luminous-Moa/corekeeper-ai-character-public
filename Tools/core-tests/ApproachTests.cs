// APR: 늦은 감지 · 낮은 체력 (2026-11-28, 설계 4판) — the walk past (Core/AIPassBy.cs), the pre-strike while gathering
// (Core/AIPreStrike.cs), their ends (Core/AIApproachEnd.cs), the threat history's noWay (Core/AIThreatHistory.cs), the step
// rules' R1 / R3 with the new enemy distances at the 35 % line (Core/AIStepScript.cs), low_hp (Core/AILowHpTell.cs) and the
// report priorities (Core/AIPlanInbox.cs). RetreatRows runs the game-side producers with a small map.
using System;
using System.Collections.Generic;
using System.IO;

public static class ApproachTests
{
    static readonly ApproachParams A = ApproachParams.Default;
    static readonly CombatScriptParams CP = CombatScriptParams.Default;

    public static void Run()
    {
        PassBy(); PreStrike(); Ends(); History(); StepRules(); RetreatRows(); LowHp(); LowHunger(); Inbox(); Wiring();
    }

    static PassByIn Slime(float gap = 5f, float remain = 20f) => new PassByIn
    {
        HasDest = true, TargetingMe = 1, Chase = 2.5f, MyWalk = 5.7f, Gap = gap, Reach = 1.5f, Progress = -1f, Remain = remain,
    };

    static void PassBy()
    {
        Program.Check(A.PassClearTiles == CP.FleeClearTiles && A.PassAggroOffSeconds == CP.FleeAggroOffSeconds && A.PreStrikeTiles == 4f && A.PreStrikeHpLine == new StepScriptParams().FleeHpStart,
            "APR params: the clear gap and the aggro-off time are the flight's (10 tiles, 3 s), pre-strike 4 tiles, the 35 % line = R1's");
        Program.Check(AIPassBy.Decide(Slime(), A, CP, out string why) && why.Contains("느린 적"), "APR pass: one slow enemy (chase 2.5 < 0.8 × 5.7), 20 tiles left → walk past: " + why);
        // the arrival gap: gap 5, chase 2.5, walk 5.7 → remain 8.9 fight, 9.0 pass
        Program.Check(!AIPassBy.Decide(Slime(5f, 8.8f), A, CP, out why) && why.Contains("남은 거리 짧음") && AIPassBy.Decide(Slime(5f, 9.0f), A, CP, out _),
            "APR pass: the rest of the way decides — remain 8.8 gives arrive_gap < 10 (fight), 9.0 ≥ 10 (pass): " + why);
        // a walk past under way keeps going down to arrive_gap 8 (start at 10): remain 6 at gap 6.5 gives 9.9 — kept, not started
        var hk = Slime(6.5f, 6f); hk.Passing = true;
        var hs = Slime(6.5f, 6f);
        var hb = Slime(6.5f, 2f); hb.Passing = true;
        Program.Check(AIPassBy.Decide(hk, A, CP, out _) && !AIPassBy.Decide(hs, A, CP, out _) && !AIPassBy.Decide(hb, A, CP, out why) && why.Contains("< 8") && A.PassKeepTiles == 8f,
            "APR pass hysteresis: under way it goes on to arrive_gap 8 (9.9 kept; a new one needs 10), below 8 it breaks: " + why);
        var slow = Slime(5f, 9.0f); slow.MyWalk = 5.7f * 0.7f;
        Program.Check(!AIPassBy.Decide(slow, A, CP, out why), "APR pass: my slow conditions (×0.7) move the line — 9 tiles is not enough: " + why);
        var x = Slime(); x.Chase = 5f; Program.Check(!AIPassBy.Decide(x, A, CP, out why) && why.Contains("빠른 적"), "APR fight: a fast one (Caveling 5 > 0.8 × 5.7): " + why);
        x = Slime(); x.Chase = -1f; Program.Check(!AIPassBy.Decide(x, A, CP, out why) && why.Contains("모름"), "APR fight: an unknown chase speed: " + why);
        x = Slime(); x.Ranged = true; Program.Check(!AIPassBy.Decide(x, A, CP, out _), "APR fight: a ranged one");
        x = Slime(); x.Boss = true; Program.Check(!AIPassBy.Decide(x, A, CP, out _), "APR fight: a boss");
        x = Slime(); x.TargetingMe = 2; Program.Check(!AIPassBy.Decide(x, A, CP, out why) && why.Contains("2마리"), "APR fight: two that target me (the many rules)");
        x = Slime(); x.Charge = true; Program.Check(!AIPassBy.Decide(x, A, CP, out why) && why.Contains("돌진"), "APR fight: a charge kind");
        x = Slime(); x.Jump = true; Program.Check(!AIPassBy.Decide(x, A, CP, out why) && why.Contains("도약"), "APR fight: a jump kind");
        x = Slime(); x.LungeMax = 2f; Program.Check(AIPassBy.Decide(x, A, CP, out _), "APR pass: a lunge seen of the kind is no reason to fight by itself (gap 5 > reach 1.5 + lunge 2 + 0.5)");
        x = Slime(3.9f); x.LungeMax = 2f; Program.Check(!AIPassBy.Decide(x, A, CP, out why) && why.Contains("달려듦"), "APR fight: … but its lunge is added to its reach (3.9 ≤ 1.5 + 2 + 0.5): " + why);
        x = Slime(); x.OnWayAhead = true; Program.Check(!AIPassBy.Decide(x, A, CP, out why) && why.Contains("길 앞"), "APR fight: on the way ahead");
        x = Slime(1.9f); Program.Check(!AIPassBy.Decide(x, A, CP, out why) && why.Contains("닿을"), "APR fight: within its reach + 0.5: " + why);
        x = Slime(); x.HurtRecent = true; Program.Check(!AIPassBy.Decide(x, A, CP, out _), "APR fight: hit just now");
        x = Slime(); x.Progress = 3f; Program.Check(!AIPassBy.Decide(x, A, CP, out why) && why.Contains("막힘"), "APR fight: the walk does not get on (3 < 0.8 × 5.7 tiles a second): " + why);
        x = Slime(); x.Progress = 5f; Program.Check(AIPassBy.Decide(x, A, CP, out _), "APR pass: the walk gets on (5 tiles a second)");
        x = Slime(); x.HasDest = false; Program.Check(!AIPassBy.Decide(x, A, CP, out why) && why.Contains("목적지"), "APR fight: no destination walk (the exploration, a gather walk, arrived)");
        x = Slime(); x.Remain = -1f; Program.Check(!AIPassBy.Decide(x, A, CP, out _), "APR fight: the rest of the way unknown");
        // the route: remaining tiles from the nearest route tile, the enemy on the next 12 tiles (a bent way)
        var path = new List<(int x, int y)>();
        for (int i = 1; i <= 10; i++) path.Add((i, 0));
        for (int j = 1; j <= 10; j++) path.Add((10, j));
        float rem = AIPassBy.Remain(path, 3f, 0f, 0, 10f, 6f, A.PassAheadTiles, A.PassAheadNear, out bool onWay);
        Program.Check(rem == 17f && onWay, "APR route: at (3,0) 17 tiles remain; an enemy at (10,6) beside the bend is on the next 12 tiles: " + rem);
        AIPassBy.Remain(path, 3f, 0f, 0, 10f, 12f, A.PassAheadTiles, A.PassAheadNear, out onWay);
        Program.Check(!onWay, "APR route: … one at (10,12) is past the next 12 tiles");
        Program.Check(AIPassBy.Remain(path, 3f, 0f, 30, 0f, 0f, 0, 0f, out _) == 47f && AIPassBy.Remain(null, 0f, 0f, 0, 0f, 0f, 0, 0f, out _) == -1f, "APR route: a partial plan adds its estimated rest; no path is unknown");
        Program.Check(AIPassBy.OnSegment(0f, 0f, 20f, 0f, 5f, 1.5f, 12, 2f) && !AIPassBy.OnSegment(0f, 0f, 20f, 0f, 15f, 1f, 12, 2f) && !AIPassBy.OnSegment(0f, 0f, 20f, 0f, -3f, 0f, 12, 2f),
            "APR straight walk: on the first 12 tiles of the segment only (not behind me, not beyond 12)");
    }

    static PreStrikeIn Pre(float dist = 3f) => new PreStrikeIn { Gathering = true, Dist = dist, Comes = true, KindOk = true, HpFrac = 0.8f };

    static void PreStrike()
    {
        Program.Check(AIPreStrike.Decide(Pre(), A, out string why), "APR pre: gathering, 3 tiles, a way, a kind the script takes → take: " + why);
        Program.Check(AIPreStrike.Decide(Pre(4f), A, out _) && !AIPreStrike.Decide(Pre(4.1f), A, out why) && why.Contains("4칸"), "APR pre: 4 tiles is in, 4.1 out");
        var x = Pre(); x.Gathering = false; Program.Check(!AIPreStrike.Decide(x, A, out _), "APR pre: not gathering (the move rules, crafting, idle) → no");
        x = Pre(); x.TargetsMe = true; Program.Check(!AIPreStrike.Decide(x, A, out _), "APR pre: one that targets me is the usual entry");
        x = Pre(); x.Comes = false; Program.Check(!AIPreStrike.Decide(x, A, out why) && why.Contains("길"), "APR pre: no way here → no");
        x = Pre(); x.OtherWayFoes = 1; Program.Check(!AIPreStrike.Decide(x, A, out why) && why.Contains("다른 적"), "APR pre: another enemy with a way → no");
        x = Pre(); x.KindOk = false; Program.Check(!AIPreStrike.Decide(x, A, out _), "APR pre: a kind the script does not take → no");
        x = Pre(); x.Boss = true; Program.Check(!AIPreStrike.Decide(x, A, out _), "APR pre: a boss → no");
        x = Pre(); x.ChaseDisabled = true; Program.Check(!AIPreStrike.Decide(x, A, out why) && why.Contains("쫓지"), "APR pre: the record says it does not chase → no");
        x = Pre(); x.HpFrac = 0.35f; Program.Check(!AIPreStrike.Decide(x, A, out _), "APR pre: health 35 % → no");
        x = Pre(); x.HpFrac = 0.36f; Program.Check(AIPreStrike.Decide(x, A, out _), "APR pre: health 36 % → take");
        x = Pre(); x.OneHitDown = true; Program.Check(!AIPreStrike.Decide(x, A, out why) && why.Contains("한 대"), "APR pre: one hit can down me → no");
        // N6: an orange slime (3000) and a mushroom man (3009) have no chase speed in the record but take the jump / charge body
        if (AIGameFacts.Monster(3000, 0, out var orange) == GameFactsHit.Found)
            Program.Check(orange.chaseDisabled != true && orange.isBoss != true, $"APR pre N6: the orange slime 3000 — chaseDisabled {orange.chaseDisabled?.ToString() ?? "-"}, chase {orange.chaseTilesPerSec?.ToString() ?? "-"}: taken by condition 6");
        if (AIGameFacts.Monster(3008, 0, out var red) == GameFactsHit.Found)
            Program.Check(red.chaseDisabled != true && red.isBoss != true, "APR pre N6: the red slime 3008 is not a chase-disabled kind");
    }

    static void Ends()
    {
        var e = new ApproachEntry { Kind = ApproachKind.Pass, StartAt = 0f, UpdatedAt = 0f, LastTargetAt = 0f };
        Program.Check(AIApproachEnd.Step(e, new ApproachEndIn { Now = 1f, InSense = true, TargetsMe = true, Moving = true }, A) == ApproachEndStep.Keep, "APR end: a pass goes on while walking and targeted");
        Program.Check(AIApproachEnd.Step(e, new ApproachEndIn { Now = 1.1f, InSense = true, TargetsMe = true, Moving = true, ModeOn = true }, A) == ApproachEndStep.PassBreakMode, "APR end N1: the combat mode on → every pass ends");
        Program.Check(AIApproachEnd.Step(e, new ApproachEndIn { Now = 1.2f, InSense = false }, A) == ApproachEndStep.PassEndOutOfSight, "APR end N1: gone from the sense → ends");
        Program.Check(AIApproachEnd.Step(e, new ApproachEndIn { Now = 3.9f, InSense = true, TargetsMe = false, Moving = true }, A) == ApproachEndStep.Keep
            && AIApproachEnd.Step(e, new ApproachEndIn { Now = 4.1f, InSense = true, TargetsMe = false, Moving = true }, A) == ApproachEndStep.PassEndShaken, "APR end: not targeted for 3 s → shaken off");
        var a = new ApproachEntry { Kind = ApproachKind.Pass, LastTargetAt = 0f };
        Program.Check(AIApproachEnd.Step(a, new ApproachEndIn { Now = 1f, InSense = true, TargetsMe = true, Moving = false }, A) == ApproachEndStep.Keep
            && AIApproachEnd.Step(a, new ApproachEndIn { Now = 1.5f, InSense = true, TargetsMe = true, Moving = true }, A) == ApproachEndStep.Keep
            && AIApproachEnd.Step(a, new ApproachEndIn { Now = 2f, InSense = true, TargetsMe = true, Moving = false }, A) == ApproachEndStep.Keep
            && AIApproachEnd.Step(a, new ApproachEndIn { Now = 3.1f, InSense = true, TargetsMe = true, Moving = false }, A) == ApproachEndStep.PassArriveFight,
            "APR end I6: the walk ends (1 s, a skill changing hands is no arrival) while it still targets me → the usual fight");
        var b = new ApproachEntry { Kind = ApproachKind.Pass, LastTargetAt = 0f };
        AIApproachEnd.Step(b, new ApproachEndIn { Now = 1f, InSense = true, TargetsMe = false, Moving = false }, A);
        Program.Check(AIApproachEnd.Step(b, new ApproachEndIn { Now = 2.1f, InSense = true, TargetsMe = false, Moving = false }, A) == ApproachEndStep.PassEndArrived, "APR end: arrived and not targeted → ended before the arrival");
        var p = new ApproachEntry { Kind = ApproachKind.PreStrike, UpdatedAt = 0f };
        Program.Check(AIApproachEnd.Step(p, new ApproachEndIn { Now = 0.3f, InSense = true, Dist = 3f, Comes = true, Gathering = true }, A) == ApproachEndStep.Keep && p.UpdatedAt == 0.3f, "APR end: a kept pre-strike stays fresh");
        Program.Check(AIApproachEnd.Step(p, new ApproachEndIn { Now = 0.4f, InSense = true, Dist = 4.5f, Comes = true, Gathering = true }, A) == ApproachEndStep.PreDropFar, "APR end: before the take, beyond 4 tiles → dropped");
        var q = new ApproachEntry { Kind = ApproachKind.PreStrike };
        AIApproachEnd.Step(q, new ApproachEndIn { Now = 0.1f, InSense = true, Dist = 3f, Comes = true, ModeOn = true }, A);
        Program.Check(q.Taken && AIApproachEnd.Step(q, new ApproachEndIn { Now = 0.2f, InSense = true, Dist = 9f, Comes = true, ModeOn = true }, A) == ApproachEndStep.Keep
            && AIApproachEnd.Step(q, new ApproachEndIn { Now = 0.3f, InSense = true, Dist = 10.5f, Comes = true, ModeOn = true }, A) == ApproachEndStep.PreDropFar, "APR end N1: after the take (mode on) it is kept to 10 tiles, dropped beyond");
        var nh = new ApproachEntry { Kind = ApproachKind.PreStrike };
        Program.Check(AIApproachEnd.Step(nh, new ApproachEndIn { Now = 1f, InSense = true, Dist = 3f, Comes = true, ModeOn = true, ScriptHolds = false }, A) == ApproachEndStep.Keep
            && AIApproachEnd.Step(nh, new ApproachEndIn { Now = 2.9f, InSense = true, Dist = 3f, Comes = true, ModeOn = true, ScriptHolds = false }, A) == ApproachEndStep.Keep
            && AIApproachEnd.Step(nh, new ApproachEndIn { Now = 3.1f, InSense = true, Dist = 3f, Comes = true, ModeOn = true, ScriptHolds = false }, A) == ApproachEndStep.PreDropNotHeld,
            "APR end: the mode on with it but the combat script not holding the fight for 2 s → let go (no mode held by an enemy nobody fights)");
        var r = new ApproachEntry { Kind = ApproachKind.PreStrike };
        Program.Check(AIApproachEnd.Step(r, new ApproachEndIn { Now = 0.1f, InSense = true, Dist = 3f, Comes = false, Gathering = true }, A) == ApproachEndStep.PreDropNoWay
            && AIApproachEnd.Step(new ApproachEntry { Kind = ApproachKind.PreStrike }, new ApproachEndIn { Now = 0.1f, InSense = true, Dist = 3f, Comes = true, TargetsMe = true }, A) == ApproachEndStep.PreToThreat,
            "APR end: the way cut → dropped; it targets me → the usual threat");
        var me = new ApproachEntry { Kind = ApproachKind.PreStrike };
        AIApproachEnd.Step(me, new ApproachEndIn { Now = 0.1f, InSense = true, Dist = 3f, Comes = true, ModeOn = true, ScriptHolds = true }, A);
        Program.Check(me.Taken && AIApproachEnd.Step(me, new ApproachEndIn { Now = 5f, InSense = true, Dist = 9f, Comes = true, ModeOn = false, Gathering = true }, A) == ApproachEndStep.PreDropModeEnd,
            "APR end I-2: taken, then the mode is off again → let go at once (a next pre-strike is judged afresh, never by the old state)");
        Program.Check(AIApproachEnd.Step(new ApproachEntry { Kind = ApproachKind.PreStrike }, new ApproachEndIn { Now = 0.1f, InSense = true, Dist = 3f, Comes = true, ModeOn = false, Gathering = false }, A) == ApproachEndStep.PreDropNotGathering,
            "APR end I-2: not taken and the gather rules no longer in charge → let go");
        var bans = new AIApproachBans<int>();
        bans.Ban(7, 10f, A.PreStrikeBanSeconds, A.MemoryCap);
        Program.Check(A.PreStrikeBanSeconds == 45f && bans.Banned(7, 54.9f) && !bans.Banned(7, 55.1f) && !bans.Banned(8, 20f), "APR ban I-1: a pre-strike let go because the script did not take it is not pre-struck again for 45 s");
        bans.Forget(7); Program.Check(!bans.Banned(7, 20f), "APR ban I-1: … or until it is out of the sense (forgotten)");
        for (int k = 0; k < A.MemoryCap; k++) bans.Ban(100 + k, 0f, 45f, A.MemoryCap);
        bans.Ban(999, 0f, 45f, A.MemoryCap);
        Program.Check(bans.Count == 1 && bans.Banned(999, 1f), "APR ban I-1: bounded (cleared at the cap)");
        var f = new ApproachEntry { UpdatedAt = 1f };
        Program.Check(AIApproachEnd.Fresh(f, 1.5f, A) && !AIApproachEnd.Fresh(f, 1.51f, A) && !AIApproachEnd.Fresh(null, 1f, A), "APR end N1: a state counts only 0.5 s after its last update");
    }

    static void History()
    {
        var h = new AIThreatHistory<int>();
        h.Record(1, false, true);
        Program.Check(h.LastAssessedCannotCome(1) && !h.LastAssessedNoWay(1), "APR history: no threat with a way → cannot come, not no-way (a still enemy)");
        h.Record(1, false, false);
        Program.Check(h.LastAssessedNoWay(1), "APR history: no way → no-way");
        h.Record(1, true, true);
        Program.Check(!h.LastAssessedCannotCome(1) && !h.LastAssessedNoWay(1), "APR history: a threat with a way clears both");
        h.Record(2, false);
        Program.Check(h.LastAssessedCannotCome(2) && !h.LastAssessedNoWay(2), "APR history: the two-argument Record is as before (no-way untouched)");
    }

    static GatherRow Mine() => new GatherRow { Kind = "mine", Key = "mine:2,0", ExKey = "mine:2,0", Progress = true, Dist = 2f, X = 2, HasPos = true };
    static GatherRow Retreat() => new GatherRow { Kind = "retreat", Key = "retreat:0,0", ExKey = "retreat:0,0" };
    static GatherRow Food(int heal) => new GatherRow { Kind = "eat", Key = "eat:Berry", ExKey = "eat:Berry", Heal = true, HealHp = heal };
    static GatherFacts F(float now, int hp, float enemy = -1f, float way = float.NaN, float aware = float.NaN, bool unaware = false, string running = "")
        => new GatherFacts { Now = now, Hp = hp, MaxHp = 100, Hunger = 80, EnemyDist = enemy, EnemyDistWay = way, EnemyDistAware = aware, EnemyWayUnaware = unaware, SeenCells = 100, RunningKey = running };

    static void StepRules()
    {
        var P = GatherScriptParams.Default;
        Program.Check(P.FleeHpStart == 0.35f && P.EatHpStart == 0.35f && P.FleeHpEnd == 0.5f, "APR step: the low-health line 35 % for R1 and R3's emergency, careful ends at 50 %");
        var rows = new List<GatherRow> { Retreat(), Mine() };
        // a still enemy 6 tiles off (not a threat: EnemyDist -1), health 34 % → R1 by the way distance
        var p = new GatherScriptState(1).Decide(rows, F(0, 34, enemy: -1f, way: 6f, aware: -1f, unaware: true), P);
        Program.Check(p.Rule == "R1-위급물러남" && p.Why.Contains("노리지 않는 적"), "APR step: 34 %, a still enemy with a way 6 tiles off → R1, said as one that does not target me: " + p.Rule + " " + p.Why);
        // 60 %: the one-hit branch keeps the old distance (a still big one does not stop the work)
        p = new GatherScriptState(1).Decide(rows, new GatherFacts { Now = 0, Hp = 60, MaxHp = 100, Hunger = 80, EnemyDist = -1f, EnemyDistWay = 7f, EnemyDistAware = -1f, SeenCells = 100, OneHitNear = false }, P);
        Program.Check(!p.Rule.StartsWith("R1", StringComparison.Ordinal), "APR step: 60 % and a still enemy 7 tiles off → no R1 (not careful): " + p.Rule);
        // N3: 40 %, a still enemy 4-8 tiles off (aware -1) → R3 fit eats
        var eatRows = new List<GatherRow> { Retreat(), Food(58), Mine() };
        p = new GatherScriptState(1).Decide(eatRows, F(0, 40, enemy: -1f, way: 6f, aware: -1f), P);
        Program.Check(p.Rule == StepHealRule.FitRule, "APR step N3: 40 %, a still enemy 6 tiles off → R3 eats (it is not 'near' for R3): " + p.Rule);
        // N3: 34 %, a way enemy 6 tiles off, food → R1 first
        var st = new GatherScriptState(1);
        p = st.Decide(eatRows, F(0, 34, enemy: -1f, way: 6f, aware: -1f), P);
        Program.Check(p.Rule == "R1-위급물러남", "APR step N3: 34 %, a way enemy 6 tiles off, food → R1 first: " + p.Rule);
        // N2: fleeing, the still enemy 9 tiles off → kept (start 8, stop 12); 13 → ends; then R3's emergency eats
        st.NoteEnd("retreat:0,0", 0, "", 4, P);
        p = st.Decide(eatRows, F(5, 34, enemy: -1f, way: 9f, aware: -1f), P);
        Program.Check(p.Rule == "R1-위급물러남" && st.Fleeing, "APR step N2: fleeing from a still enemy, 9 tiles → still retreating (12-tile stop): " + p.Rule);
        st.NoteEnd("retreat:0,0", 0, "", 9, P);
        p = st.Decide(eatRows, F(10, 34, enemy: -1f, way: 13f, aware: -1f), P);
        Program.Check(!st.Fleeing && p.Rule == StepHealRule.LowRule, "APR step N2 · N3: 13 tiles → the danger ends, and out of the 8 tiles R3's emergency eats: " + p.Rule);
        // an enemy walked past is in none of the distances (FillStepEnemies leaves it out): nothing near → the work goes on
        p = new GatherScriptState(1).Decide(rows, F(0, 30, enemy: -1f, way: -1f, aware: -1f), P);
        Program.Check(!p.Rule.StartsWith("R1", StringComparison.Ordinal), "APR step I3: no way enemy (the walked-past one left out) → no R1 at 30 %: " + p.Rule);
        // not filled (NaN): EnemyDist as before
        p = new GatherScriptState(1).Decide(rows, F(0, 30, enemy: 5f), P);
        Program.Check(p.Rule == "R1-위급물러남", "APR step: the new distances not filled → EnemyDist as before: " + p.Rule);
    }

    // Exercise the game-side row producers on a short corridor. Only the map, observation and body are scene inputs.
    static void RetreatRows()
    {
        const string cb = "AIBrain.Candidates.Combat.cs";
        string source = @"
using System;
using System.Collections.Generic;
using Unity.Mathematics;
public class RetreatBuild
{
    class SeenEnemy { public int id = 1, entity = 1; public float dist; }
    class AICandidate
    {
        public string kind, key, targetLabel;
        public int2 tile;
        public int run;
        public bool retreatInside, progress, digFillOnly;
        public (int2, List<int2>) retreatRoute;
    }
    class TunnelSkill { public bool IsFastWalk, FillRetreat; public string Key; }
    class TunnelPlan
    {
        public List<int2> path, walls = new List<int2>(), breaks = new List<int2>(), fills = new List<int2>();
        public bool partial, walkOnly, shutEdge, ShutLeg;
        public int2 gate;
        public string frontWords;
        public int estRestTiles, totalHits;
        public TunnelPlan edgeLeg;
        public int BlockCount() => walls.Count;
        " + RoslynScene.Property("AITunnel.cs", "TunnelPlan", "Open")
          + RoslynScene.Property("AITunnel.cs", "TunnelPlan", "EstimatedSeconds")
          + RoslynScene.Property("AITunnel.cs", "TunnelPlan", "RetreatLeg")
          + RoslynScene.Method("AITunnel.cs", "TunnelPlan", "WalkOpen")
          + RoslynScene.Method("AITunnel.cs", "TunnelPlan", "RetreatWalk")
          + RoslynScene.Method("AITunnel.cs", "TunnelPlan", "FillRetreat") + @"
    }
    readonly int2 me = new int2(0, 0);
    object player, tr, objB, cur;
    RetreatBuild server => this;
    int left;
    bool Walkable(int x, int y) => y == 0 && x >= left && x <= 0;
    static class UnityEngine { public static class Time { public static float realtimeSinceStartup; } }
    bool HasActiveDangerAtLive(object w, object p, float x, float y, float now) => false;
    TunnelPlan OpenPlanC(RetreatBuild w, object p, int2 to, out string why)
    {
        var path = AITunnelSearch.Find((0,0), (to.x,to.y), (-9,-1), (1,1), (x,y) => Walkable(x,y) ? 1 : -1);
        why = path == null ? ""closed"" : """";
        return path == null ? null : new TunnelPlan { path = path.ConvertAll(t => new int2(t.x,t.y)) };
    }
    TunnelPlan PlanC(RetreatBuild w, object p, int2 to, out string why, bool walkOnly = false) => OpenPlanC(w,p,to,out why);
    TunnelPlan HomeWayPlan(int2 from, int2 to) => throw new InvalidOperationException();
    static class AIBaseInside
    {
        public static int2 RetreatPoint(RetreatBuild w, object p, out string label, out EnemyReach reach)
        { label = ""home""; reach = default; return new int2(-8,0); }
        public static bool InShape(int2 pos) => false;
    }
    static class RetreatSkill
    {
        public static bool NeedsKnownFirstLeg(float3 pos, int2 to) => false;
        public static bool TryKnownWaypoint(object w, object tr, float3 pos, object obj, int2 me, (int2,List<int2>) route, out int2 step)
            => throw new InvalidOperationException();
    }
    static class KeepAwaySkill
    {
        " + RoslynScene.Field("AICombat.cs", "KeepAwaySkill", "NearKey")
          + RoslynScene.Field("AICombat.cs", "KeepAwaySkill", "FarKey")
          + RoslynScene.Field("AICombat.cs", "KeepAwaySkill", "FarDist") + @"
        public static bool PickTile(RetreatBuild w, object p, float min, out int2 to, out float gain, out List<(int x,int y)> way)
        {
            var foes = w.o.enemies.ConvertAll(e => new KeepAwayFoe(e.dist,0,2));
            bool ok = AIKeepAwayPick.Pick((0,0),0,0,w.Walkable,foes,min,out var cell,out gain,out way);
            to = new int2(cell.x,cell.y);
            return ok;
        }
    }
    readonly AIThreatHistory<int> seen = new AIThreatHistory<int>();
    RetreatBuild AIEdge => this;
    int observations;
    void ObserveAnyThreat(RetreatBuild w, object p, List<SeenEnemy> enemies, float range)
    { observations++; foreach (var e in enemies) seen.Record(e.entity, false, true); }
    bool LastAssessedNoWay(int entity) => seen.LastAssessedNoWay(entity);
    static class AIApproachRules { public static bool IsPassing(int e) => false; }
    static class AICombatChoices { public const bool On = false; }
    static class AIFrameProf { public static IDisposable S(string key) => null; }
    float combatRange = 8;
    RetreatBuild Settings() => this;
    (float3 pos, int health, int maxHealth, List<SeenEnemy> enemies) o;
    readonly List<string> blocks = new List<string>();
    readonly List<AICandidate> lCombat = new List<AICandidate>(), lCont = new List<AICandidate>();
    bool inCombat;
    string curKey;
    RetreatBuild Window(object w, object p) => this;
    bool B(string key) => key == AIWorldKeys.Common.SkillOn && curKey.Length > 0;
    string S(string key) => key == AIWorldKeys.Common.SkillKey || key == AIWorldKeys.Common.RunKey ? curKey : """";
    int I(string key) => 1;
    float F(string key) => 0;
    " + RoslynScene.Method("AIBrain.Candidates.cs", "CandBuild", "Continue")
      + RoslynScene.Field(cb, "CandBuild", "_stepP")
      + RoslynScene.Method(cb, "CandBuild", "CombatAwayFar")
      + RoslynScene.Method(cb, "CandBuild", "RetreatOptions") + @"
    static AsmCand Row(AICandidate c) => new AsmCand { kind = c.kind, key = c.key, progress = c.progress };
    public static List<GatherRow> Build(int left, float dist, int hp, string running)
    {
        var b = new RetreatBuild { left = left, curKey = running,
            o = (float3.zero, hp, 100, new List<SeenEnemy> { new SeenEnemy { dist = dist } }) };
        b.Continue(); b.RetreatOptions();
        if (b.observations != 1 || b.inCombat) throw new InvalidOperationException(""unexpected threat update"");
        var a = new AsmInput
        {
            goal = GoalKind.Gather, curKey = running, curCombat = running.Length > 0,
            lCont = b.lCont.ConvertAll(Row), lCombat = b.lCombat.ConvertAll(Row),
            lFollow = new List<AsmCand>(), lCraft = new List<AsmCand>(), lLife = new List<AsmCand>(),
            lMine = new List<AsmCand>(), lDig = new List<AsmCand>(), lRemember = new List<AsmCand>(),
            lItem = new List<AsmCand>(), lDigExplore = new List<AsmCand>(), lOther = new List<AsmCand>()
        };
        return AICandidateAssembler.Select(a, c => true, c => true, out _)
            .ConvertAll(c => new GatherRow { Kind = c.kind, Key = c.key, ExKey = c.key, Progress = c.progress });
    }
}";
        var build = (Func<int, float, int, string, List<GatherRow>>)RoslynScene.Compile("RetreatBuild", source)
            .GetType("RetreatBuild").GetMethod("Build").CreateDelegate(typeof(Func<int, float, int, string, List<GatherRow>>));
        bool CheckRoute(int left, float dist, string key)
        {
            var st = new GatherScriptState(1);
            var p = GatherScriptParams.Default;
            var rows = build(left, dist, 35, "");
            rows.Add(Mine());
            var first = st.Decide(rows, F(0, 35, way: dist, aware: -1f, unaware: true), p);
            if (first.Rule != "R1-위급물러남" || first.Index < 0 || rows[first.Index].Key != key) return false;
            var running = build(left, dist, 35, key);
            var next = st.Decide(running, F(1, 35, way: dist, aware: -1f, unaware: true, running: key), p);
            if (next.Rule != "R1-물러남유지" || next.Index < 0 || running[next.Index].Kind != "continue"
                || running.FindAll(r => r.Key == key).Count != 1) return false;
            st.NoteEnd(key, 0, "", 4f, p);
            var recovered = build(left, 13f, 50, "");
            recovered.Add(Mine());
            var back = st.Decide(recovered, F(5, 50, way: 13f, aware: -1f, unaware: true), p);
            return !st.Careful && !st.Fleeing && back.Index >= 0 && recovered[back.Index].Key == "mine:2,0";
        }
        bool retreat = CheckRoute(-8, 6f, "retreat:-8,0");
        bool far = CheckRoute(-7, 6f, "away:far"), near = CheckRoute(-7, 4f, "away:near");
        bool closed = build(0, 6f, 35, "").Count == 0 && build(-7, 6f, 36, "").Count == 0;
        Program.Check(retreat && far && near && closed,
            $"APR produced R1 rows, continue and return to work (open={retreat} far={far} near={near} unavailable={closed})");
    }

    static void LowHp()
    {
        var t = new AILowHpTell();
        var drinkOnly = new List<CombatFood> { new CombatFood { Id = "HeartberrySoda", Heal = 40, Medicine = true } };
        int fd = LowHpFoods.Count(drinkOnly, out int med);
        Program.Check(fd == 0 && med == 1 && new AILowHpTell().Step(0f, 30, 100, fd, false, false) == LowHpStep.Tell, "APR low_hp I-3: a healing drink that fills no hunger (Medicine, as R3 and hp_note judge it, not by its name) is no food → low_hp goes");
        Program.Check(LowHpFoods.Count(new List<CombatFood> { new CombatFood { Id = "HeartBerry", Heal = 30 }, new CombatFood { Id = "HealingPotion", Heal = 90, Medicine = true } }, out med) == 1 && med == 1, "APR low_hp I-3: a food counts, a potion does not");
        Program.Check(t.Step(0f, 35, 100, 0, false, false) == LowHpStep.Tell && !t.Armed, "APR low_hp: 35 % and no healing food, out of a fight → tell once");
        Program.Check(t.Step(1f, 34, 100, 0, false, false) == LowHpStep.None && t.Step(2f, 20, 100, 0, false, false) == LowHpStep.None, "APR low_hp: not again while it stays low");
        Program.Check(t.Step(3f, 51, 100, 0, false, false) == LowHpStep.None && t.ReArmed && t.Step(4f, 34, 100, 0, false, false) == LowHpStep.Tell, "APR low_hp: over 50 % arms it again; down again → tell");
        Program.Check(new AILowHpTell().Step(0f, 36, 100, 0, false, false) == LowHpStep.None, "APR low_hp: 36 % → none");
        Program.Check(new AILowHpTell().Step(0f, 30, 100, 1, false, false) == LowHpStep.None, "APR low_hp: a healing food in the bag → none (R3 eats it)");
        Program.Check(new AILowHpTell().Step(0f, 0, 100, 0, false, true) == LowHpStep.None, "APR low_hp R5: down → none (back_up tells)");
        var u = new AILowHpTell();
        Program.Check(u.Step(0f, 30, 100, 0, false, false, false) == LowHpStep.Wait && u.Armed && u.Step(1f, 30, 100, 0, false, false, true) == LowHpStep.Tell, "APR low_hp: not watched → not spent; told when it can be");
        // N5: the mode on → left to the fight's end; 6 s after it went off → tell (a still enemy keeping the fight record open does not hold it)
        var m = new AILowHpTell();
        Program.Check(m.Step(0f, 30, 100, 0, true, false) == LowHpStep.Wait && m.LeftToFight && m.Step(1f, 30, 100, 0, true, false) == LowHpStep.Wait && !m.LeftToFight,
            "APR low_hp I5: in the combat mode → left to the fight's end (said once)");
        Program.Check(m.Step(2f, 30, 100, 0, false, false) == LowHpStep.Wait && m.Step(7.9f, 30, 100, 0, false, false) == LowHpStep.Wait && m.Step(8.1f, 30, 100, 0, false, false) == LowHpStep.Tell,
            "APR low_hp N5: 6 s after the mode went off → tell");
        var g = new AILowHpTell();
        g.Step(0f, 30, 100, 0, true, false); g.Step(1f, 30, 100, 0, false, false);
        g.FightEnded(true, true);
        Program.Check(!g.Armed && g.Step(8f, 30, 100, 0, false, false) == LowHpStep.None, "APR low_hp I5: fight_end went → it did low_hp's part (one of the two)");
        var h = new AILowHpTell();
        h.Step(0f, 30, 100, 0, true, false); h.Step(1f, 30, 100, 0, false, false);
        h.FightEnded(false, true);
        Program.Check(h.Step(1.5f, 30, 100, 0, false, false) == LowHpStep.Tell, "APR low_hp N5: the fight's end handled without fight_end (not watched / short) → told at once");
    }

    static void LowHunger()
    {
        var t = new AILowHungerTell();
        Program.Check(t.Step(0f, 25, 0, false, false) == LowHpStep.Tell && !t.Armed, "APR low_hunger: hunger <= 25 with no edible food, out of a fight -> tell once");
        Program.Check(new AILowHungerTell().Step(0f, 0, 0, false, false) == LowHpStep.Tell, "APR low_hunger: hunger 0 while alive -> tell");
        Program.Check(new AILowHungerTell().Step(0f, 26, 0, false, false) == LowHpStep.None, "APR low_hunger: hunger 26 -> none");
        Program.Check(t.Step(1f, 25, 0, false, false) == LowHpStep.None && t.Step(2f, 10, 0, false, false) == LowHpStep.None, "APR low_hunger: does not re-fire while staying <= 25");
        Program.Check(t.Step(3f, 35, 0, false, false) == LowHpStep.None && !t.Armed && !t.ReArmed
            && t.Step(4f, 36, 0, false, false) == LowHpStep.None && t.Armed && t.ReArmed
            && t.Step(5f, 25, 0, false, false) == LowHpStep.Tell,
            "APR low_hunger: re-arms only above 35 and tells again when dropping to <= 25");
        Program.Check(new AILowHungerTell().Step(0f, 15, 1, false, false) == LowHpStep.None, "APR low_hunger: edible food in bag -> none");
        Program.Check(new AILowHungerTell().Step(0f, -1, 0, false, false) == LowHpStep.None, "APR low_hunger: unknown hunger (< 0) -> none");
        Program.Check(new AILowHungerTell().Step(0f, 15, 0, false, true) == LowHpStep.None, "APR low_hunger: down -> none");
        var u = new AILowHungerTell();
        Program.Check(u.Step(0f, 20, 0, false, false, false) == LowHpStep.Wait && u.Armed && u.Step(1f, 20, 0, false, false, true) == LowHpStep.Tell,
            "APR low_hunger: not watched -> waits without disarming; tells when watched");
        var m = new AILowHungerTell();
        Program.Check(m.Step(0f, 20, 0, true, false) == LowHpStep.Wait && m.LeftToFight && m.Step(1f, 20, 0, true, false) == LowHpStep.Wait && !m.LeftToFight,
            "APR low_hunger: in combat -> leaves to fight_end once");
        Program.Check(m.Step(2f, 20, 0, false, false) == LowHpStep.Wait && m.Step(7.9f, 20, 0, false, false) == LowHpStep.Wait && m.Step(8.1f, 20, 0, false, false) == LowHpStep.Tell,
            "APR low_hunger: waits 6 s after combat off then tells");
        var g = new AILowHungerTell();
        g.Step(0f, 20, 0, true, false); g.Step(1f, 20, 0, false, false);
        g.FightEnded(true, true);
        Program.Check(!g.Armed && g.Step(8f, 20, 0, false, false) == LowHpStep.None, "APR low_hunger: reported fight_end disarms low_hunger");
        var h = new AILowHungerTell();
        h.Step(0f, 20, 0, true, false); h.Step(1f, 20, 0, false, false);
        h.FightEnded(false, true);
        Program.Check(h.Step(1.5f, 20, 0, false, false) == LowHpStep.Tell, "APR low_hunger: unreported fight_end releases wait immediately");
        var s = new AILowHungerTell();
        Program.Check(s.Step(0f, 20, 0, false, false, true, true) == LowHpStep.Wait && s.Armed
            && s.Step(1f, 20, 0, false, false, true, false) == LowHpStep.Tell && !s.Armed,
            "APR low_hunger: seekingFood holds without disarming and tells once goal changes");
        var c = new AILowHungerTell();
        c.CoverByOther(false);
        Program.Check(c.Armed, "APR low_hunger: CoverByOther(false) keeps Armed");
        c.CoverByOther(true);
        Program.Check(!c.Armed && !c.FightOwed && c.Step(1f, 20, 0, false, false) == LowHpStep.None, "APR low_hunger: CoverByOther(true) disarms to prevent duplicate report");
    }

    static void Inbox()
    {
        Program.Check(PlanInbox.Priority("host_said") == 4 && PlanInbox.Priority("fight_end") == 3 && PlanInbox.Priority("low_hp") == 3 && PlanInbox.Priority("low_hunger") == 3 && PlanInbox.Priority("goal_done") == 2 && PlanInbox.Priority("periodic") == 1,
            "APR inbox: host 4 > fight_end · low_hp · low_hunger 3 > the goal events 2 > periodic 1");
        var ib = new PlanInbox(); ib.Put(new PlanTrigger("fight_end")); ib.Put(new PlanTrigger("goal_done"));
        Program.Check(ib.Pending.Kind == "fight_end", "APR inbox S7: a waiting fight_end is not replaced by goal_done");
        ib = new PlanInbox(); ib.Put(new PlanTrigger("low_hp")); ib.Put(new PlanTrigger("goal_done"));
        Program.Check(ib.Pending.Kind == "low_hp", "APR inbox: … nor low_hp");
        ib = new PlanInbox(); ib.Put(new PlanTrigger("low_hunger")); ib.Put(new PlanTrigger("goal_done"));
        Program.Check(ib.Pending.Kind == "low_hunger", "APR inbox: … nor low_hunger");
        ib.Put(new PlanTrigger("host_said"));
        Program.Check(ib.Pending.Kind == "host_said", "APR inbox: the host speaking replaces it");
    }

    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");

    static void Wiring()
    {
        string cs = Src("AIBrain.CombatScript.cs"), reach = Src("AIEdge.Reach.cs"), rules = Src("AIApproachRules.cs"), sw = Src("AICombatSwitch.cs"), exp = Src("AIExperience.cs"), pl = Src("AIPlanner.cs");
        int senseAt = cs.IndexOf("var sense = AICombatSense.Frame(server, player, now);", StringComparison.Ordinal), earlyAt = cs.IndexOf("CombatScriptEarlyEntry(server, player, sense, now);", StringComparison.Ordinal), hookAt = cs.IndexOf("AICombatScript.Hook(i, st, P,", StringComparison.Ordinal);
        Program.Check(senseAt > 0 && earlyAt > senseAt && hookAt > earlyAt, "APR wiring: the approach rules run every frame right after the sense, before the hook");
        Program.Check(cs.Contains("bool pre = !targetsMe && AIApproachRules.IsPreStrike(enemy.e);") && cs.Contains("if (targetsMe || pre) { run.Mine.Add("), "APR wiring I9: the heavy observation takes a pre-strike enemy as one that targets me (the safety valve can take it)");
        Program.Check(reach.Contains("bool passing = t && AIApproachRules.IsPassing(e), pre = !t && AIApproachRules.IsPreStrike(e);") && reach.Contains("S.threatHistory.Record(e, assessment.Value && comes || AIApproachRules.IsPassing(e), way);"),
            "APR wiring I11: the threat reading only reads the states; an enemy walked past is no threat and not 'cannot come'");
        Program.Check(rules.Contains("if (modeOn || sense == null) return;") && rules.Contains("try { Tidy(server, player, sense, now, modeOn, gathering, run, A); }") && rules.IndexOf("Tidy(server", StringComparison.Ordinal) < rules.IndexOf("if (modeOn || sense == null) return;", StringComparison.Ordinal),
            "APR wiring N1 · N4: the ends every frame (also in the mode), the new judging only with the mode off");
        Program.Check(!sw.Contains("\"passby.off\"") && !sw.Contains("\"prestrike.off\""), "APR wiring: passby.off and prestrike.off removed (always enabled)");
        Program.Check(exp.Contains("!AIApproachRules.ExcludeFromFight(e.entity)"), "APR wiring M6: an enemy walked past opens no fight record");
        Program.Check(pl.Contains("TickLowHp(server, player, now);") && pl.Contains("LowHpFightEnded(server, player, Watching && AIFightLog.ShouldReport(f, downTold));") && pl.Contains("else PendingPut(value);"),
            "APR wiring: AIPlanner.cs carries three lines only (the tick, the fight end, the waiting report's lines)");
        foreach (var f in new[] { "AIBrain.GatherScript.cs", "AIBrain.CraftScript.cs", "AIBrain.MoveScript.cs" })
            Program.Check(Src(f).Contains("AIApproachRules.FillStepEnemies(o, f, P);"), $"APR wiring: {f} fills the step facts' enemy distances in one place");
        Program.Check(rules.Contains("if (IsPassing(e.entity)) continue;") && !rules.Contains("if (ExcludeFromFight(e.entity)) continue;") && rules.Contains("now - at <= ApproachParams.Default.PassedKeepSeconds"),
            "APR wiring I-4: the step facts leave out only an enemy being walked past now (fresh); the ended-pass memory is the fight record's only, for 30 s");
        Program.Check(rules.Contains("r.World != world) _runs[id] = r = new Run { World = world };")
            && rules.Contains("r.World == (AIPlayerSpikeMod.WorldId ?? \"\")")
            && Src("AIPlanner.LowHp.cs").Contains("r.World != world) _lowHp[id] = r = new LowHpRun { World = world };"),
            "APR wiring I-4 · S-4: a world change invalidates previous approach checks and starts fresh approach and low-health states");
        Program.Check(Src("AIPlanner.LowHp.cs").Contains("LowHpFoods.Count(AICombatArms.Foods(") && !Src("AIPlanner.LowHp.cs").Contains("IsMedicine(x.Id)"), "APR wiring I-3: low_hp counts the bag with the Medicine judgement R3 uses");
        string lowHpSrc = Src("AIPlanner.LowHp.cs");
        Program.Check(pl.Contains("TickLowHunger(server, player, now);")
            && pl.Contains("LowHungerFightEnded(server, player, Watching && AIFightLog.ShouldReport(f, downTold));")
            && lowHpSrc.Contains("r.World != world) _lowHunger[id] = r = new LowHungerRun { World = world };")
            && lowHpSrc.Contains("AICombatArms.GameConds(server, player, f.id, f.variation, out _)")
            && lowHpSrc.Contains("StepFeedRule.Effects(conds, out _, out _, out _, out bool hurts)")
            && lowHpSrc.Contains("if (!hurts) foods++;")
            && lowHpSrc.Contains("static bool IsFoodSeekingGoal(World server)")
            && lowHpSrc.Contains("g.kind == GoalKind.Home || g.kind == GoalKind.Cook")
            && lowHpSrc.Contains("AIFood.HungerAdd(server, g.item, 0) > 0 || AICook.IsCookedFood(server, g.item, 0)")
            && lowHpSrc.Contains("(HasWaitingRequest && S.Delivery.Trigger == \"low_hp\") || _pendingTrigger == \"low_hp\"")
            && !lowHpSrc.Contains("_reqTrigger == \"low_hp\"")
            && lowHpSrc.Contains("t.CoverByOther(true);"),
            "APR wiring: low_hunger ticks and fight-end hooks are wired in AIPlanner.cs; AIPlanner.LowHp.cs filters edible food via StepFeedRule.Effects (!hurts), checks IsFoodSeekingGoal, and avoids low_hp duplication without reading stale _reqTrigger");
        Program.Check(rules.Contains("if (run.Bans.Banned(f.E, now))") && rules.Contains("if (ban) run.Bans.Ban(kv.Key, now, A.PreStrikeBanSeconds, A.MemoryCap);") && rules.Contains("AIEdge.TargetsMate(server, f.E, player) != MateTarget.None"),
            "APR wiring I-1 · S-5: a let-go pre-strike enemy is banned; an enemy after a mate is the guard rule's, not pre-struck");
        string cand = Src("AIBrain.Candidates.Combat.cs"), acts = Src("AIActions.cs"), kc = Src("AICombat.cs");
        Program.Check(cand.Contains("CombatAwayFar();") && cand.Contains("lCombat.Exists(c => c.kind == \"retreat\" || c.kind == \"away\")") && acts.Contains("c.key == KeepAwaySkill.FarKey ? new KeepAwaySkill(KeepAwaySkill.FarDist, KeepAwaySkill.FarSeconds, c.tile)") && kc.Contains("d > Math.Max(AIBrain.Settings().combatRange, _minDist)"),
            "APR wiring live S2: at low health with the retreat shut a far keep-away (12 tiles) is offered, R1 takes it as its away row");
    }
}
