// 전투 모드 (전투-선택지정비, user decisions 2026-11-09; session 코어키퍼-AI-캐릭터,
// work/2026-11/2026-11-09-전투선택지정비/agreement.md). Unity-free (Tools/core-tests CombatModeTests).
//  - Entry: the existing combat entry rule (AIBaseGuard.IsCombatThreat through AIEdge.ObserveThreat), no escape condition.
//  - End: no combat threat and no hit for QuietSeconds (3 s), with or without a goal (the self-defence episode's rule,
//    AIBaseGuard.DefenceStep, now for every combat).
//  - In the mode only the combat choices are offered (Keep): hit-and-move (fight), open-ended moves (move), the chase
//    attack, keep-away, retreat, healing, the own door, a dig toward an enemy, weapon wielding (wield), waiting, the running
//    combat action named as it is, and one "get out toward the goal" walk (escape). No goal work, no lists or menus.
//  - The fight / move option keys and their names (FightMode / MoveDir): attacking goes on while the body moves a little
//    (walk and aim are separate); a move stops attacking and walks that way until the next decision.
using System;
using System.Collections.Generic;

public enum CombatModeEvent { None, Entered, Running, Exited, ExitedAllKilled }
public enum FightMode { Stay, Back, Left, Right, Closer }
public enum MoveDir { Back, Forward, Left, Right, BackLeft, BackRight }

public static class AICombatMode
{
    public const float QuietSeconds = 3f;

    // The mode's state step: the self-defence episode rule (threat or hit starts / keeps it; QuietSeconds without both ends).
    public static CombatModeEvent Step(ref bool on, ref float lastThreat, bool threat, bool hurt, float now, float quiet = QuietSeconds)
    {
        var ev = AIBaseGuard.DefenceStep(ref on, ref lastThreat, threat, hurt, now, quiet);
        switch (ev)
        {
            case AIBaseGuard.DefenceEvent.Started: return CombatModeEvent.Entered;
            case AIBaseGuard.DefenceEvent.Ended: return CombatModeEvent.Exited;
            case AIBaseGuard.DefenceEvent.Running: return CombatModeEvent.Running;
            default: return CombatModeEvent.None;
        }
    }

    // agreement 4 (user decision 2026-11-09 "위협이 확실하게 사라졌다면 3초대기가 필요없지 않나?" → "그렇게 해"): when every enemy
    // that was a combat threat in this mode is seen dead (game state: AITargetEnd.How == Killed — not a vanish out of view),
    // no other threat is there and no hit, the mode ends at once (ExitedAllKilled). Moving off, out of view, losing interest
    // or going behind a wall keep the 3 s rule.
    // 검수 고칠 것 3 (agreement 1): only the entry rule (IsCombatThreat — it already counts "hurt and this enemy could be the
    // one hitting") enters the mode; a hit with no such enemy (poison, fire, an explosion, an enemy behind a wall) does not.
    // A hit keeps a mode that is on ("맞지 않음 3초").
    public static CombatModeEvent Step(ref bool on, ref float lastThreat, bool threat, bool hurt, float now, bool foesAllKilled, float quiet = QuietSeconds)
    {
        if (!on && !threat) return CombatModeEvent.None;
        if (on && !threat && !hurt && foesAllKilled) { on = false; return CombatModeEvent.ExitedAllKilled; }
        return Step(ref on, ref lastThreat, threat, hurt, now, quiet);
    }
    // every foe of the mode (the enemies that were combat threats in it) seen killed; none recorded: not "all killed"
    public static bool AllKilled(int foes, int killed) => foes > 0 && killed >= foes;
    // the threat words now (N11, AIEdge.ThreatWhyNow — the mode's entry words, the mode line of the decision input): the readings of the
    // last `within` seconds whose enemy is still one to name (live: not dead or gone since, not a 'cannot come' one), nearest-in-time
    // first, at most three; "" when none
    public static string ThreatWords(IEnumerable<(string why, float at, bool live)> readings, float now, float within)
    {
        var l = new List<(string why, float at)>();
        if (readings != null) foreach (var r in readings) if (r.live && now - r.at <= within) l.Add((r.why, r.at));
        l.Sort((a, b) => b.at.CompareTo(a.at));
        if (l.Count > 3) l.RemoveRange(3, l.Count - 3);
        return string.Join("; ", l.ConvertAll(x => x.why));
    }

    // 결함 4 (2026-11-16, work/2026-11/2026-11-16-base14g-전투결함조사.md): the mode ends only when a reading of it runs
    // (Step inside AIBrain.Tick). While the brain tick does not run — /ai hold, a /ai tp on its way, an arena return
    // (AITestControl.BlocksBrain), the detonation lock (AIDetonate.Locked), down — nobody reads the 3 s quiet, so the fight
    // stayed open and the next enemy after the block inherited it (its number, and the combat script's 'not taken' of the
    // first enemy: CombatScriptState.Released is per fight). At the first frame the brain runs again the fight that is on
    // closes when the last threat or hit the mode saw is QuietSeconds or more ago — the quiet the block hid; a shorter block
    // (a dodge lock of a second) keeps it, as the unblocked rule would. A threat after that opens a new fight (a new number,
    // classified again).
    public static bool CloseAfterBlock(bool on, float lastThreat, float now, float quiet = QuietSeconds) => on && now - lastThreat >= quiet;

    // 검수 중-A (2026-11-16, work/2026-11/2026-11-16-전투2bfix-검수.md): the mode's last threat or hit stands still while the
    // brain does not run, but the body does — during the detonation lock (a dodge from a lit wall, AIDetonate.Lock) the body
    // backs off while the enemy follows and hits it (AIVitals.Tick records the drop). That is the fight going on: a hit during
    // such a block counts as the mode's own hit would. A test block (hold, tp, arena-return) does not count its hits: the
    // scene places the next enemy next to the held body (live #13: a Caveling 1.8 tiles away 4 s before the hold ended) and
    // its fight is a new one (결함 4). down: no hit while down, and the stand-up is more than 3 s after the last one anyway.
    public static readonly string[] TestBlockKinds = { "hold", "tp", "arena-return" };
    public static bool BlockSeesHits(string kinds)
    {
        if (string.IsNullOrEmpty(kinds)) return false;
        bool lockSeen = false;
        foreach (var k in kinds.Split('+'))
        {
            if (Array.IndexOf(TestBlockKinds, k) >= 0) return false;
            if (k == "detonate-lock") lockSeen = true;
        }
        return lockSeen;
    }
    public enum BlockClose { None, Kept, Closed }
    // The first frame the brain runs again after a block (AIBrain.CombatAfterBlock): nothing on → None. last = the mode's
    // last threat or hit (the self-defence episode's when only it is on), or the last hit the body took (lastHurt,
    // AIVitals.LastHurtAt) when the block sees hits and it is later. QuietSeconds or more ago → Closed (the caller ends the
    // episode and the mode). Else Kept: the mode's and the episode's last threat move to `last`, so their next reading
    // counts the quiet from that hit (with the old last threat the next reading would end the fight the block kept).
    public static BlockClose AfterBlock(bool cmOn, ref float cmLast, bool sdOn, ref float sdLast, string kinds, float lastHurt, float now, out float last, float quiet = QuietSeconds)
    {
        last = -999f;
        if (!cmOn && !sdOn) return BlockClose.None;
        last = cmOn ? cmLast : sdLast;
        if (BlockSeesHits(kinds) && lastHurt > last) last = lastHurt;
        if (CloseAfterBlock(true, last, now, quiet)) return BlockClose.Closed;
        if (cmOn && last > cmLast) cmLast = last;
        if (sdOn && last > sdLast) sdLast = last;
        return BlockClose.Kept;
    }
    // what blocked the brain since the block began ("hold", "tp", "arena-return", "detonate-lock", "down"), joined by '+' once each
    public static string BlockKinds(string kinds, string kind)
    {
        if (string.IsNullOrEmpty(kind)) return kinds ?? "";
        if (string.IsNullOrEmpty(kinds)) return kind;
        foreach (var k in kinds.Split('+')) if (k == kind) return kinds;
        return kinds + "+" + kind;
    }

    // The goal walks that can be "목표 쪽으로 빠져나가기" (a walk, not work done in place: mining, digging, crafting are not).
    public static readonly string[] EscapeKinds = { "explore", "travel", "follow", "pickup" };
    public static bool EscapeKind(string kind) => kind != null && Array.IndexOf(EscapeKinds, kind) >= 0;

    // The old close-fight short controls the new options replace (one swing, walk into reach, hold, composite, 1-tile step).
    public static readonly string[] ReplacedKinds = { "hit", "approach", "hold", "combo", "step" };

    // 7-실기2분석 A2-1: a build in the combat mode skips the non-combat preparation (CandBuild.Prep: the goal's craft / station /
    // chest ways and their route searches, the goal features, the base edge and keeping). Every kind those make is left out
    // by the combat surface (Keep false, not an escape walk), so the offered choices are the same.
    public static bool SkipNonCombatPrep(bool modeOn, bool prefetch) => modeOn;
    public static readonly string[] SkippedInCombat = { "craft", "place", "take", "store", "dig", "edgefill", "edgerepair", "edgepickup", "edgemat", "basemove", "basedig", "groundfix",
        "respawn", "spawnpad", "farm", "farmwait", "cook", "cookwait", "smelt", "smeltwait", "break", "eat" };   // farmwait: farmdefect 1

    // 전투 판단지연 ① (2026-11-10, work/2026-11/2026-11-10-전투판단지연/agreement.md 2·3·3a): after the mode reading of a build, a
    // build in the mode leaves out the candidate work whose kinds the combat surface drops (field targets to mine / break /
    // dig: walls, visible ores, breakables, roots, remembered ores, remembered frontiers, walled-in pickups, the follow way's
    // blocked cells, the life page, the bag menu, gather groups) and their route searches and notes. What the combat choices,
    // the one goal walk ("목표 쪽으로 빠져나가기": follow, pickup, explore/travel) and the moves need is read as before (enemies,
    // walls / objects / reach, the combat options, healing, the own doors, the dig toward an enemy).
    // Not trimmed (the full build, as before): no enemy in view (the mode's quiet tail — the surface may fall back to the full
    // set), a gather/move list / life list / bag menu open (their tree decides the set), an upper-LLM avoid zone that could
    // judge the goal walk (an item in a zone, or an explore goal: AIAvoidRules counts the trimmed kinds as "another way"), or the
    // full rebuild of a trimmed build whose combat surface came out empty (trimOff).
    public static bool TrimForCombat(bool modeOn, bool enemyInView, bool listsClosed, bool avoidJudgesWalk, bool trimOff)
        => modeOn && enemyInView && listsClosed && !avoidJudgesWalk && !trimOff;
    // In a trimmed build the visible goal walls and roots are still built when a goal item lies in view: the gather/move list
    // keeps only the nearest goal targets (walls, roots, pickups) direct (AIExpedition.Compose), so a goal pickup is a goal walk
    // only when the walls / roots do not outrank it.
    public static bool TrimKeepsGoalTargets(bool trim, bool goalItemInView) => trim && goalItemInView;
    // 검수 F2: with a goal other than follow, AIFieldChoices.Refine drops "wait" when any body work is offered; a "wait" left in
    // a trimmed build may be one the full build (with its field targets) drops, so that build is made again untrimmed
    public static bool TrimWaitUnsure(bool hasGoal, bool followGoal, bool waitLeft) => hasGoal && !followGoal && waitLeft;

    // 7-실기2분석 B4: a move / hit-and-move whose way is blocked within this many tiles is not offered (13 of 40 walks stopped
    // within 0.2 tiles)
    public const float MinClear = 0.3f;
    // the walk along a direction until the body's stop check fails at a point (okAt(s): may it step on from s tiles along);
    // fine steps for the first half tile (the MinClear decision), coarser after (the "약 0.5초 뒤 자리" end, 재확인 5 R14)
    public static float WalkUntil(Func<float, bool> okAt, float max)
    {
        float s = 0f;
        while (s < max - 1e-4f && okAt(s)) s = Math.Min(max, s + (s < 0.5f ? 0.05f : 0.1f));
        return s;
    }

    // Whether a candidate stays in combat mode. enemyTarget: a dig whose target is an enemy; escape: the one goal walk kept
    // as "get out toward the goal"; combatHeal: a healing eat made by the combat options.
    // crossfill2 검수 I1 (HEAD 결정): fillRetreat — the retreat that fills water (digFillOnly) stays in a fight too (the user's main case)
    public static bool Keep(string kind, bool combatHeal, bool enemyTarget, bool escape, bool fillRetreat = false)
    {
        if (escape) return true;
        switch (kind)
        {
            case "fight": case "move": case "wield": case "attack": case "attacknow":
            case "away": case "retreat": case "doorclose": case "wait": case "continue":
                return true;
            case "eat": return combatHeal;
            case "dig": return enemyTarget || fillRetreat;
            default: return false;
        }
    }

    // The running action a "continue" may stand for in combat mode (its key): the combat actions and a goal walk.
    public static bool CombatRunKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return false;
        foreach (var p in new[] { "fight:", "move:", "attack:", "attacknow:", "away:", "retreat:", "eat:", "doorclose:" })
            if (key.StartsWith(p, StringComparison.Ordinal)) return true;
        return false;
    }

    // ---- keys
    public static string FightKey(int enemy, FightMode m) => $"fight:{enemy}:{ModeCode(m)}";
    public static string MoveKey(MoveDir d) => $"move:{DirCode(d)}";
    public static string ModeCode(FightMode m) => m == FightMode.Stay ? "stay" : m == FightMode.Back ? "back" : m == FightMode.Left ? "left" : m == FightMode.Right ? "right" : "closer";
    public static string DirCode(MoveDir d) => d == MoveDir.Back ? "back" : d == MoveDir.Forward ? "forward" : d == MoveDir.Left ? "left" : d == MoveDir.Right ? "right" : d == MoveDir.BackLeft ? "backleft" : "backright";
    public static bool ParseFight(string key, out int enemy, out FightMode m)
    {
        enemy = 0; m = FightMode.Stay;
        if (key == null || !key.StartsWith("fight:", StringComparison.Ordinal)) return false;
        var p = key.Split(':');
        if (p.Length != 3 || !int.TryParse(p[1], out enemy)) return false;
        foreach (FightMode x in Enum.GetValues(typeof(FightMode))) if (ModeCode(x) == p[2]) { m = x; return true; }
        return false;
    }
    public static bool ParseMove(string key, out MoveDir d)
    {
        d = MoveDir.Back;
        if (key == null || !key.StartsWith("move:", StringComparison.Ordinal)) return false;
        string c = key.Substring(5);
        foreach (MoveDir x in Enum.GetValues(typeof(MoveDir))) if (DirCode(x) == c) { d = x; return true; }
        return false;
    }

    // The modes offered with each weapon kind. Melee (agreement 7: 제자리 / 조금 다가가며 / 조금 물러나며 / 옆으로): within the
    // swing reach all five; out of reach only "조금씩 다가가며" (검수 고칠 것 2: the others would swing at the air on the spot).
    // A distance weapon has no reach to keep, so no "stay" (staying is the plain shooting attack, kind "attack").
    public static FightMode[] ModesFor(bool ranged, bool inReach = true) => ranged
        ? new[] { FightMode.Back, FightMode.Left, FightMode.Right, FightMode.Closer }
        : inReach ? new[] { FightMode.Stay, FightMode.Closer, FightMode.Back, FightMode.Left, FightMode.Right } : new[] { FightMode.Closer };
    // melee: how far the target may be while hitting goes on (the swing reach and the body's margin, FightSkill keeps it)
    // 재확인 R2: one boundary — the swing distance itself (AttackSkill swings within HitOnceSkill.Reach), so "제자리에서 치기"
    // and backing off / sidestepping are offered and kept only where a swing reaches
    public static float KeepReach(float reach) => reach;
    public const string HalfSecondSpot = "약 0.5초 뒤 자리";
    public const string FightSpot = "약 0.5초 뒤 자리(치며 걷는 거리는 추정)";   // R4: the 0.5 tile while swinging is not measured
    // melee: the walk along (dx, dy) unit from (mx, my) that keeps the target (ex, ey) within keep, at most `want` tiles
    // 재확인 2 R7: the body (FightSkill) walks on only while the point MeleeLookahead ahead keeps the target within keep
    // (MeleeStepOk); the option's end point is where that walk stops (the same check from each point along the way), so the
    // option never says a move the body does not make. Used by both.
    public const float MeleeLookahead = 0.3f;
    public static bool MeleeStepOk(float mx, float my, float dx, float dy, float ex, float ey, float keep)
    {
        float px = mx + dx * MeleeLookahead - ex, py = my + dy * MeleeLookahead - ey;
        return Math.Sqrt(px * px + py * py) <= keep;
    }
    public static float StepWithin(float mx, float my, float dx, float dy, float ex, float ey, float keep, float want)
    {
        float s = 0f;
        while (s < want - 1e-4f && MeleeStepOk(mx + dx * s, my + dy * s, dx, dy, ex, ey, keep)) s = Math.Min(want, s + 0.02f);
        return s;
    }
    public const float FightStepTiles = 0.5f;   // assumed walk while swinging until the next decision (not measured; 4-구현.md)

    // Direction of a fight mode / move in the enemy frame: forward = toward the enemy (fx, fy unit), left = (-fy, fx).
    public static void ModeVector(FightMode m, float fx, float fy, out float x, out float y)
    {
        switch (m)
        {
            case FightMode.Back: x = -fx; y = -fy; return;
            case FightMode.Left: x = -fy; y = fx; return;
            case FightMode.Right: x = fy; y = -fx; return;
            case FightMode.Closer: x = fx; y = fy; return;
            default: x = 0f; y = 0f; return;
        }
    }
    public static void DirVector(MoveDir d, float fx, float fy, out float x, out float y)
    {
        const float h = 0.70710678f;
        switch (d)
        {
            case MoveDir.Back: x = -fx; y = -fy; return;
            case MoveDir.Forward: x = fx; y = fy; return;
            case MoveDir.Left: x = -fy; y = fx; return;
            case MoveDir.Right: x = fy; y = -fx; return;
            case MoveDir.BackLeft: x = (-fx - fy) * h; y = (-fy + fx) * h; return;
            default: x = (-fx + fy) * h; y = (-fy - fx) * h; return;
        }
    }

    // ---- names (R1 of 1-확인.md: the name says what happens when it is chosen)
    public static string ModeWords(FightMode m) => m == FightMode.Stay ? "제자리에서" : m == FightMode.Back ? "조금씩 물러나며" : m == FightMode.Left ? "왼쪽으로 조금씩 비키며" : m == FightMode.Right ? "오른쪽으로 조금씩 비키며" : "조금씩 다가가며";
    public static string DirWords(MoveDir d) => d == MoveDir.Back ? "뒤(적 반대쪽)" : d == MoveDir.Forward ? "앞(적 쪽)" : d == MoveDir.Left ? "왼쪽" : d == MoveDir.Right ? "오른쪽" : d == MoveDir.BackLeft ? "왼쪽 뒤" : "오른쪽 뒤";
    public static string FightName(string enemy, FightMode m, bool ranged) => $"{ModeWords(m)} 적 {enemy} 계속 {(ranged ? "쏘기" : "치기")}";
    public static string MoveName(MoveDir d) => $"{DirWords(d)}로 걷기(치지 않음)";
    // The chase attack under its real effect (AttackSkill: walks into reach, swings there; a distance weapon stands and shoots)
    public static string ChaseName(bool ranged) => ranged ? "제자리에서 계속 쏘기" : "다가가며 계속 치기";
    public const string ChaseMeleeWords = "멀면 걸어가 붙어서 휘두르고, 닿으면 그 자리에서 계속 휘두름";
    public const string RangedChaseWords = "서서 조준해 계속 쏨(걷지 않음)";
    public const string FightRunWords = "다음 판단까지 계속(대상이 쓰러지거나 안 보이면 끝). 걷는 방향과 조준은 따로라 치면서 조금씩 움직임(근접무기는 휘두르는 동안 아주 느림)";
    public const string MoveRunWords = "공격을 멈추고 다음 판단까지 이 방향으로 계속 걸음(막히면 멈춤, 다시 고르지 않으면 2초에 멈춤)";
    // 검수 고칠 것 1: counted from the last time it was chosen (the start, or "지금 하는 중" chosen again), not from the start
    public const float MoveMaxSeconds = 2f;
    public const float FightMaxSeconds = 4f;
    public static bool Expired(float now, float lastPicked, float max) => now - lastPicked > max;
    public static string NotRepicked(float max) => $"{max:F0}초 동안 다시 고르지 않음";

    // The running action named as it is, first in the list (agreement 10): "<name>(지금 하는 중)".
    // crossfill2 F3: the running retreat that fills, named as its option (AIBrain.Candidates.Combat)
    public const string FillRetreatName = "물러나기(싸움을 떠남, 물·구덩이를 메우며)";
    public static string Current(string name, string progress)
        => $"{name}(지금 하는 중){(string.IsNullOrEmpty(progress) ? "" : " — " + progress)}. 고르면 하던 그대로 이어 감.";

    // the input line of the mode (검수 작은 것 1: the real end rule) and of a hit with no enemy that could be hitting (고칠 것 3)
    public static string ModeLine(string why, string hand, string tells) => ModeLine(why, why, -1f, false, hand, tells);
    // 전투-근접결함 review fix 5: the reason now (the threats read in the last second,
    // a hit), not the entry-time one; with none, the quiet seconds so far; and the end rule as Step applies it (the foes of
    // this combat all seen dead → at once; otherwise no threat and no hit for QuietSeconds).
    public static string ModeLine(string entryWhy, string nowWhy, float quietFor, bool hurtNow, string hand, string tells)
    {
        string now = !string.IsNullOrEmpty(nowWhy) ? nowWhy : hurtNow ? "방금 맞음" : quietFor >= 0f ? $"위협으로 보는 적 없음, 조용한 지 {quietFor:F1}초" : "위협으로 보는 적 없음";
        // re-review 2: the same reason now and at the entry is said once
        string head = now == entryWhy ? now : $"지금: {now}; 들어온 이유: {entryWhy}";
        return $"전투 모드({head}): 전투 선택지만 보임. 끝: 이번 싸움의 위협 적을 모두 처치하면 바로, 아니면 위협 적이 없고 맞지 않은 상태가 {QuietSeconds:F0}초 이어지면 목표 일·목록·메뉴로 돌아옴(위협 적: 나를 노리고 아는 길로 오거나 지금 닿는 적, 방금 맞았을 때 때렸을 수 있는 적, 호스트·동료를 노리는 시야 안 적). {hand}.{(string.IsNullOrEmpty(tells) ? "" : " " + tells)}";
    }
    public static string HurtNoFoe(int hpChange, string cause)
        => $"방금 체력 {hpChange:+0;-0;0} — 나를 노리며 때렸을 적이 없음({(string.IsNullOrEmpty(cause) ? "독·불·폭발·용암 등일 수 있음" : "원인 추정: " + cause)}), 전투 모드 아님(평소 선택지).";

    public const string EscapeHead ="목표 쪽으로 빠져나가기(싸움을 끊고 감, 가는 동안 치지 않음)";
    // 검수 고칠 것 6: the nearest is among the enemies that target this AI (none: no such sentence); the way's enemies and the
    // speeds are the caller's facts (onWay, speeds)
    public static string Escape(string goalWalk, int noticing, string nearestNoticing, float nearestDist, string onWay, string speeds)
        => $"{EscapeHead} — {goalWalk}{(noticing > 0 ? $" 나를 노리는 적 {noticing}마리(그중 가장 가까운 {nearestNoticing} {nearestDist:F1}칸)는 따라오거나 칠 수 있음." : "")}{(string.IsNullOrEmpty(onWay) ? " 가는 쪽 처음 몇 칸에 보이는 적 없음." : " 가는 쪽 적: " + onWay + ".")}{(string.IsNullOrEmpty(speeds) ? "" : " " + speeds)}";
    // the speeds: an enemy's observed walk (tiles per second between observations; -1 not seen moving yet) and mine
    public static string Speeds(string enemy, float enemySpeed, float mySpeed)
        => enemySpeed < 0f ? $"{enemy} 속도 아직 모름(관측 전), 내 걷기 약 {mySpeed:F1}칸/초." : $"{enemy} 최근 이동 약 {enemySpeed:F1}칸/초(관측), 내 걷기 약 {mySpeed:F1}칸/초{(enemySpeed > mySpeed ? " — 나보다 빠름" : enemySpeed > 0.3f ? " — 나보다 느림" : "")}.";

    // ---- weapons (agreement 7 "무기"): the options follow the held weapon; the code does not pick one
    // 실기 결함 2026-11-10 (#196: a WoodSword in hand, "고른 무기 없음", no attack, "WoodSword 손에 들기"): the weapon in the
    // real hand IS the choice. Melee in hand → melee attacks, the ranged one as the only wield; ranged in hand → the mirror;
    // anything else in hand (a pick, nothing, a broken weapon) → wield options of both kinds, and with nothing to wield the
    // old rule (hit with what is held). A weapon already in hand is never offered as "손에 들기".
    public enum HandKind { Other, Melee, Ranged }
    public struct WeaponPlan { public bool attackOk, ranged, wieldMelee, wieldRanged; }
    public static WeaponPlan PlanFor(HandKind hand, bool meleeToWield, bool rangedToWield)
    {
        switch (hand)
        {
            case HandKind.Melee: return new WeaponPlan { attackOk = true, ranged = false, wieldMelee = false, wieldRanged = rangedToWield };
            case HandKind.Ranged: return new WeaponPlan { attackOk = true, ranged = true, wieldMelee = meleeToWield, wieldRanged = false };
            default: return new WeaponPlan { attackOk = !meleeToWield && !rangedToWield, ranged = false, wieldMelee = meleeToWield, wieldRanged = rangedToWield };
        }
    }
    public static string WieldName(string item, bool ranged) => $"{(ranged ? "원거리무기" : "근접무기")} {item} 손에 들기";
    // 검수 작은 것 7: a weapon already in the hotbar is only selected; one in the bag swaps with a hotbar slot (the item there
    // goes to the bag slot)
    public static string WieldText(string item, bool ranged, string stats, string now, bool inHotbar = false, string swapWith = "")
        => $"{WieldName(item, ranged)} — {stats}{(inHotbar ? "그 핫바 칸을 골라 손에 들고 끝" : $"가방 칸을 핫바 칸과 바꿔 손에 들고 끝{(string.IsNullOrEmpty(swapWith) ? "" : $"(핫바의 {swapWith}은(는) 가방으로)")}")}(공격은 따로 고름). 들고 나면 {(ranged ? "원거리" : "근접")} 공격 선택지만 나옴. {now}.";
    public const string NoWeaponHeld = "무기를 들지 않음(근접·원거리 중 들 무기를 먼저 고름)";

    // ---- the decision log's category of a chosen option (실기 성향 집계)
    // (재검수 S-b: fillRetreat — the retreat that fills is counted as a retreat)
    public static string Category(string kind, string key, bool escape, bool fillRetreat = false)
    {
        if (escape) return "빠져나가기";
        switch (kind)
        {
            case "continue": return "이어 가기";
            case "fight": return "치기+이동";
            case "attack": case "attacknow": return "치기(다가가며/제자리)";
            case "move": return "이동";
            case "away": return "거리 벌리기";
            case "retreat": return "물러나기";
            case "wield": return "무기 바꾸기";
            case "eat": return "먹기";
            case "doorclose": return "문 닫기";
            case "dig": return fillRetreat ? "물러나기" : "파 들어가기";
            case "wait": return "기다리기";
            default: return "기타:" + (kind ?? "");
        }
    }
}
