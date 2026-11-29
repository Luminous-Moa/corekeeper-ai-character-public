// MoveDiff (이동탐험 커밋 2, 설계 3-4): the gather script as it was right before the exploration rules were moved into the
// move-side classes (StepRow ← MoveRow ← GatherRow …, MoveScriptState.ExploreStep) — Core/AIGatherScript.cs, Core/AIGatherHead.cs
// and Core/AIGatherMix.cs at 8ad1b7f0 (move-20261113 before commit 2; the three files are those of base-20261113 2395b5fc),
// kept here only for the differential check MVD (MoveDiffTests.cs).
// Changes against those files: wrapped in namespace PreMove (the SSD copy is namespace OldGather), the using lines once at
// the top. The unused switch-file selector is omitted. The decision rules, including Mix, are frozen.
using System;
using System.Collections.Generic;
using System.Text;

namespace PreMove
{
// ======== Core/AIGatherScript.cs
// AIGatherScript — the gather step run by code rules instead of the decision model (채집 스크립트 2026-11-11; user decision
// "채집 판단모델 빼는 작업 해줘"; ground: work/2026-11/2026-11-11-판단위치시뮬 — rules only 52/0/5 against the model's 42/11/4 on
// 57 scenes, rule table w4 R1·R3~R6). Unity-free (core-tests GS).
//
// The brain builds its choices exactly as for the model (only what the character saw: the view, its memory, its observed
// map) and hands them here as rows; this picks one row, or none. The first rule that holds wins:
//   R1  danger → retreat           (low health or a one-hit enemy near, an enemy within DangerTiles, a retreat offered)
//   R3  low health → eat           (no enemy near, a healing food offered)
//   R4  hungry → eat               (a food offered)
//   G   keep what was started      (minimum hold; a gather run goes on, an exploration goes on until a target shows)
//   R6a a visible goal target      (weighted random among those about as near as the nearest)
//   R6b a remembered goal target
//   R6p a goal step of another kind the build offers (its preparation: the better pick …)
//   R6c walk to new ground → R6d dig to new ground → R6e dig out to known ground → R6f a known exit (a few times)
//   R5  nothing left / self-recovery used up → ask the upper LLM once per ReplanGapSeconds, and go on meanwhile
// Self-recovery (so that a failure is not handed to the upper LLM each time): a failed choice is left out for
// FailExcludeSeconds and the next one tried; MaxTargetTries failed targets in a row rest the targets for a while (the
// exploration takes over); no progress for StallSeconds (or the no-progress watch) leaves the current choice out and
// steps on: another target → another exit → digging. Only after MaxSelfSteps such steps the upper LLM is asked.

// Every threshold, hold time and try count in one place. For(memberId) is where a character gets its own later; now
// every character has Default.
public sealed class GatherScriptParams : StepScriptParams
{
    // the interrupts (R1 · R3 · R4), the holds, the leave-out times, the clocks and the upward gap are the frame's (StepScriptParams);
    // what follows is the gather script's own
    // 실기 1 (B3: one exit picked 38 times in 19 s, 1-3 tiles each way): the same exit RepeatPicks times while the body
    // stays within RepeatTiles is left out at once (no StallSeconds wait)
    public int RepeatPicks = 3; public float RepeatTiles = 4f;
    // 실기 2 (B3: two exits picked in turn 65 times in 71 s, three exits 261 s; steps 0): LoopPicks exit picks within
    // LoopWindowSeconds that are at most LoopExits different exits, the body inside MoveTiles — a wander: those exits are
    // left out for LoopExcludeSeconds (digging next, then upward). A dead-end exit is left out as long at once.
    // 실기 3 (B3: the four exits (-45,123) (-45,124) (-46,123) (-46,124) of small spaces side by side picked in turn every
    // 0.4 s, 134 times in 61 s — more than LoopExits, so never a wander): more exits are a wander too when the picks went
    // back to them — at least as many picks of an exit already picked (with another exit picked in between) as exits
    public float LoopWindowSeconds = 20f, LoopExcludeSeconds = 120f; public int LoopPicks = 6, LoopExits = 3;
    // 실기 1 (C: at health 20/107 back to the wall beside the fight 0.8 s after it): in the danger state a place within
    // FightAvoidTiles of where the fight just was is left out like a place beside an enemy
    public float FightAvoidTiles = 10f;
    public float SimilarTiles = 3f;                // targets within this of the nearest are "about as good"
    public float GroupWeight = 2f;                 // a group of the same kind weighs this much against a single target
    public float DoneExcludeSeconds = 45f;         // a choice that ended "done" without a gain is not taken again at once
    public int MaxTargetTries = 3;                 // failed targets in a row before the targets rest
    public float TargetCoolSeconds = 20f;
    public float StallSeconds = 30f;               // no goal item, no new cell, no MoveTiles of movement for this long
    public float MoveTiles = 12f;                  // = AINoProgress.BoxTiles
    public int KnownExitTries = 3;                 // walks back into known ground without anything new
    public float GlobalStallSeconds = 150f;        // neither a goal item nor a new cell for this long, whatever was tried: self-recovery counts as used up (5 x StallSeconds: the three steps come first)
    // 채집 동선 2026-11-11 (user play 1: "뻔히 보이는 광석 안캐고 다른데 가서 캔 다음 다시 와서 캐는 … 동선이 너무 비효율적"). RouteOrder
    // false is the choosing as it was (weighted random within SimilarTiles, a remembered run left for any visible target,
    // every failed / gainless target left out at once) — kept for the before / after comparison of core-tests GRO.
    public bool RouteOrder = true;
    public float TieTiles = 0.5f;                  // targets whose way costs within this of the cheapest are "the same": only those are drawn among
    public float WallTiles = 1f;                   // a wall (root, object) to break on the way counts as this many tiles of walking: cost = tiles walked + cells broken
    // a target that runs is left only for a visible one whose way costs at most DetourShare of what is left to the running
    // one; a near piece of work (visible tier) also only when it lies on the way (at most DetourExtraTiles longer through it).
    // A remembered run (a trip) takes any visible target that near: left behind it would be a walk back later.
    public float DetourShare = 0.5f, DetourExtraTiles = 3f;
    public float DetourMinLeftTiles = 4f;          // with the running target this near (it is being mined, or about to be) nothing is taken first
    // a target that failed or ended without a gain is taken again at once while the build still offers it (it is in view
    // and has a way); SameTargetTries such ends of one target in a row leave it out (FailExcludeSeconds / DoneExcludeSeconds).
    // A tool-short failure leaves it out at once.
    public int SameTargetTries = 2;
    // 갈래 유지 2026-11-12 (사용자 플레이 3, Grok t=537~541: two exits of two spaces side by side picked in turn every 0.5-1 s;
    // Core/AIGatherHead.cs): a walk-new pick sets a head (its new ground); the next exits go the shortest way to it until it is
    // reached (HeadArriveTiles), no exit leads to it any more (HeadMatchTiles), it failed, or HeadMaxSeconds passed (those two
    // give it up for HeadDropSeconds). HeadKeep false: the shortest way to any new ground at each look, as before.
    public bool HeadKeep = true;
    public float HeadArriveTiles = 3f, HeadMatchTiles = 8f, HeadMaxSeconds = 60f, HeadDropSeconds = 120f;
    // 실기 10판 B3 (2026-11-13, seg-on-gs1-b3-try2.log 1120.6~1128.7: spaces 164 ↔ 500 crossed 18 times in 6 s): an exit is on
    // the way to a held head only when its gate's way there without coming back through the space it is offered for
    // (GatherRow.ToHeadOut) is at most HeadDetourTiles longer than the body's own way (GatherFacts.HeadWalk). With no usable
    // exit on the way (the one that goes on is left out — near an enemy, a wander, a failure — or not offered) the head is
    // blocked: given up for HeadDropSeconds, as a failed run's head.
    public float HeadDetourTiles = 6f;
    // 실기 11판 B3 1차 (224 ↔ 235): a head let go as 'not offered' twice within this long (the same ground, HeadAgainTiles) is
    // given up for HeadDropSeconds — the space beside set it again at once. 0: never (as before)
    public float HeadAgainSeconds = 20f;
    // 실기 12판 (gd1 2706.9, B2r 3522.3, B3 1차 3696.1): 'the same ground' for that count is within this of a ground let go
    // before — a head that went on 4-6 tiles between two let-goes (new ground seen as it was followed) is not let go again.
    // The to-and-fro of 11판 B3 1차 and 10판 B3 lets go the very same cell (0-2 tiles)
    public float HeadAgainTiles = 3f;
    // without a head, the walk-new exits' score (tiles; lower is better): way + VisitTiles per time gone through − DirTiles ×
    // cos(to the last head's direction) − ResTiles × cos(to the nearest remembered goal target) + BackTiles for the exit picked
    // two picks ago (within BackSeconds) + GiveUpTiles near a head given up
    public float VisitTiles = 8f, DirTiles = 10f, ResTiles = 15f, BackTiles = 20f, BackSeconds = 20f, GiveUpTiles = 1000f;   // BackSeconds: at most LoopWindowSeconds (the pick record)

    public static readonly GatherScriptParams Default = new GatherScriptParams();
    public static GatherScriptParams For(string memberId) => Default;
}

// 폭발 벽 2차 C5 (F4), 반영 2: per cluster key the R6x picks of the last DetonateWindow seconds and the leave-out after a
// refused judge — one per character, over every gather goal (GatherScriptState.ShareLimits)
public sealed class DetonateLimits
{
    public readonly Dictionary<string, List<float>> Tries = new Dictionary<string, List<float>>(StringComparer.Ordinal);
    public readonly Dictionary<string, (float until, string why)> Out = new Dictionary<string, (float, string)>(StringComparer.Ordinal);
}

public sealed class GatherRow : StepRow
{
    public bool Progress, Remembered, ComesByItself, DigOut;
    public int ExitMark, DigMark;      // AIExploreJudge.ExitNew / ExitKnown, DigNew / DigOut (0: not such a choice)
    public int Group = 1;              // targets a gather group covers
    public bool DeadEnd;               // a walking exit whose own record says it ends in a dead end
    public bool Entrance;              // a walking exit that is the way the run came in (never "new ground": going through it turns the run round)
    public float FightDist = -1f;      // from the choice's place to where a fight just ended (-1: no fight in the last seconds)
    public int Path;                   // a walking exit to new ground: steps from here to that ground through it
    // 채집 동선: where the target is (HasPos) and what its planned way costs — Walk: tiles of the route the build planned
    // (-1: no plan, the straight distance is used), Walls: cells to break on it
    public float X, Y; public bool HasPos;
    public int Walk = -1, Walls;
    // 사용자 플레이 2 (쓰러짐 2·3: a dig to a visible copper ore whose way broke a WallNaturalExplosiveBlock, walked into it, down
    // 0.4 s later): the build's way to this dig / the wall of this mine breaks an explosive wall (its hazard fact) — never
    // picked, as the map verdict never offers such a dig to the exploration
    public bool Explosive;
    // 폭발 벽 2차 C5 (detonate2-design 3절): an Explosive dig whose way's explosive wall may be lit and backed off from (the
    // cheap preconditions held: detonate switch, the wall kind measured, the copper pick, no fight, health, the cluster
    // known and not out) — DetonateKey the skill's key (detonate:x,y of the wall E nearest on the way), ClusterKey its
    // cluster (cluster:x,y, the first of its sorted cells); offered at its way's cost + DetonateCost tiles (rule R6x)
    public bool Detonate; public float DetonateCost; public string DetonateKey = "", ClusterKey = "";
    // 갈래 유지 2026-11-12 — a walking exit (explore / travel_turn): X, Y its gate; HasFrontier / FX, FY the new ground its
    // verdict found through it (AIExploreJudge.ExitVerdict.Cell); GateSteps the body's steps to the gate (-1: Dist is used);
    // ToHead the gate's steps to the script's head (-1: not measured, the straight line is used); Visits how many times the
    // run went through it (its own record "N번 감"; -1 unknown)
    public float FX, FY; public bool HasFrontier;
    public int GateSteps = -1, ToHead = -1, Visits = -1;
    // 실기 10판 B3: the gate's steps to the head without coming back through the space the exit is offered for (a corridor
    // way: over the body's cell) — the way the exit's own verdict walks. -1 not measured (on the way as before), -2 no such
    // way (the gate reaches the head only back through that space: it is not on the way)
    public int ToHeadOut = -1;
}

public sealed class GatherFacts : StepFacts
{
    public int GoalCount, SeenCells = -1;
    public bool WatchStalled, WatchTravelLike;
    public bool BagFull;               // the bag takes no more of the goal item (no empty slot, no stack of it)
    public int HeadWalk = -1;          // 실기 10판 B3: the body's steps on foot to the held head (-1: no head, or not reached on foot)
}

public sealed class GatherPick : StepPick
{
    // what this look had (for the request upward and the tests); NVisible -1: an earlier rule decided before they were counted
    public int NVisible = -1, NRemembered, NKnown; public bool WalkNew, DigNew, Nothing; public string Notes = "";
    public int NExplosive;             // 사용자 플레이 2: goal targets of this look not picked for an explosive wall on their way / as their wall
    public int NDetonate;              // 폭발 벽 2차: of those, the ones that may be lit open (Detonate)
    public bool Detonate; public string DetonateNote = "";   // 폭발 벽 2차 C5: the pick lights its way's explosive wall (R6x)
}

// The seed, the interrupts' state, what was picked, the failure memory, the clocks and the counts are the frame's
// (StepScriptState, Core/AIStepScript.cs); what follows is the gather script's own.
public sealed partial class GatherScriptState : StepScriptState
{
    public const string CatTarget = "target", CatExplore = "explore";
    public bool PreferDig;
    public int DoneNoGain; bool _sawGuard;
    string _repKey = ""; int _repN; float _repX, _repY;
    readonly List<(float t, string k, float x, float y)> _loop = new List<(float, string, float, float)>();   // the exit picks of the last LoopWindowSeconds
    const string FightWhy = "방금 싸운 자리 근처";
    // 실기 3: the choices left out beside a fight just over (lifted when the danger state ends) and what left them out before
    readonly Dictionary<string, (float until, string why)> _fightOut = new Dictionary<string, (float, string)>(StringComparer.Ordinal);
    int _commitGoal; string _doneKey, _doneCat = "";
    public int FailsInRow, KnownExitPicks;
    // 채집 동선: HeadKey — the remembered target a trip set out for (kept over a stop at a visible target on the way, until
    // it is reached, fails or is no longer offered); _tryKey / _tryN — ends without a gain of one target in a row
    public string HeadKey = ""; string _tryKey = ""; int _tryN;
    public int Detours, Retries;   // counts of a live comparison: stops on the way, targets taken again after an end without a gain
    int TriedAgain(string key) { if (key == _tryKey) _tryN++; else { _tryKey = key ?? ""; _tryN = 1; } return _tryN; }
    // a tool-short wall, or (사용자 플레이 2) a dig whose way at its start broke an explosive wall and was refused: not tried again at once
    static bool HardFail(string reason) => !string.IsNullOrEmpty(reason) && (reason.Contains("도구 부족") || reason.Contains(AIExploreJudge.ExplosiveStopText));
    public static float CostOf(GatherRow r, GatherScriptParams P) => (r.Walk >= 0 ? r.Walk : r.Dist) + r.Walls * P.WallTiles + (r.Explosive && r.Detonate ? r.DetonateCost : 0f);
    // 폭발 벽 2차 C5 (F4): per cluster, the DetonateSkill starts of the last DetonateWindow seconds (at most DetonateTries) and
    // the clusters left out after a refused judge (all its walls: whichever wall is E, the same key)
    public const int DetonateTries = 2; public const float DetonateWindow = 300f, DetonateOutSeconds = 60f, DetonateCostTiles = 20f;
    // 반영 2 (앞 검수 5): the limits are the character's, kept over goal changes (the brain hands the same DetonateLimits to
    // every new state of the character: ShareLimits) — a new goal does not count a cluster's starts and leave-out again
    DetonateLimits _det = new DetonateLimits();
    public void ShareLimits(DetonateLimits d) { if (d != null) _det = d; }
    Dictionary<string, List<float>> _detTries => _det.Tries;
    Dictionary<string, (float until, string why)> _detOut => _det.Out;
    string _commitCluster = "";
    public string DetonateOutNote;   // the brain logs it once (SCRIPT detonate out …)
    public int DetonateTriesIn(string cluster, float now) { if (!_detTries.TryGetValue(cluster ?? "", out var l)) return 0; l.RemoveAll(t => now - t > DetonateWindow || t > now); return l.Count; }
    public bool DetonateOut(string cluster, float now) => _detOut.TryGetValue(cluster ?? "", out var o) && now < o.until;
    public bool DetonateUsable(GatherRow r, float now) => r.Detonate && !DetonateOut(r.ClusterKey, now) && DetonateTriesIn(r.ClusterKey, now) < DetonateTries && !DetonateHeld(now);
    // 실기 12판 E1b (2449.4 캐기 DONE → 2449.5 R6x, 2450.9 목표 완료): a target that just ended well drops its item a moment later
    // (not seen yet at the next look) — no wall is lit for DetonateAfterDoneSeconds after it; the script waits instead when
    // the lit-open way is all it would take (R6x-캔것기다림), so no warning goes out and no try of the cluster is spent
    public const float DetonateAfterDoneSeconds = 3f;
    float _targetDoneAt = -99f;
    public bool DetonateHeld(float now) => now >= _targetDoneAt && now - _targetDoneAt < DetonateAfterDoneSeconds;
    // R6: the judge's refusal before the hit (at the command, at the stand, after the warning) — no failure of the target
    public static bool DetonateRefused(string reason) => !string.IsNullOrEmpty(reason) && (reason.StartsWith("안 침:", StringComparison.Ordinal) || reason.StartsWith("취소: ", StringComparison.Ordinal) || reason.StartsWith("취소(알림 뒤): ", StringComparison.Ordinal));
    // the tile in a target key: "dig:-30,-7", "mine:3,4", "goto:1,2", a group's first member ("gather:mine:-37,7|mine:-37,8")
    public static bool KeyTile(string key, out float x, out float y)
    {
        x = 0f; y = 0f;
        if (string.IsNullOrEmpty(key)) return false;
        int bar = key.IndexOf('|'); string k = bar >= 0 ? key.Substring(0, bar) : key;
        int c = k.LastIndexOf(':'); if (c < 0) return false;
        var sp = k.Substring(c + 1).Split(',');
        if (sp.Length != 2 || !int.TryParse(sp[0], out int ix) || !int.TryParse(sp[1], out int iy)) return false;
        x = ix; y = iy;
        return true;
    }
    static float Tiles(float ax, float ay, float bx, float by) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
    public float SkipTargetsUntil;
    bool _has; float _gainAt, _ax, _ay; int _goal, _seen = -1;

    public GatherScriptState(uint seed) : base(seed) { }

    public static string ExKeyOf(string kind, string key, string item, int tx, int ty)
    {
        if (kind == "gather_group") return "group:" + item + "@" + tx + "," + ty;                 // the member list in its key changes as it is mined
        if (kind == "explore" || kind == "travel_turn") return "exit:" + tx + "," + ty;            // start / restart / turn through one gate
        return key ?? "";
    }

    // 채집 동선: a trip's target that is left out is no longer headed for
    protected override void Excluding(string exKey) { if (exKey == HeadKey) HeadKey = ""; }

    // A skill ended (the brain tells every end while the script's goal runs). status: 0 done, 1 failed, 2 cancelled.
    public void NoteEnd(string runKey, int status, string reason, float now, GatherScriptParams P)
    {
        TestWatch?.Invoke(this, "NoteEnd", new object[] { runKey, status, reason, now, P }, false, null);
        NoteEnd1(runKey, status, reason, now, P);
        TestWatch?.Invoke(this, "NoteEnd", new object[] { runKey, status, reason, now, P }, true, null);
    }
    void NoteEnd1(string runKey, int status, string reason, float now, GatherScriptParams P)
    {
        if (string.IsNullOrEmpty(runKey) || runKey != CommitRunKey) return;
        string key = CommitKey, cat = CommitCat;
        ClearCommit();
        // 폭발 벽 2차 C5 (F4, R6): a DetonateSkill the script started — a refused judge leaves its cluster out 60 s (no failure
        // count, no target left out); its end otherwise is no gain to judge (the next look sees the opened way)
        if (runKey.StartsWith("detonate:", StringComparison.Ordinal))
        {
            string cl = _commitCluster; _commitCluster = "";
            if (status == 1 && DetonateRefused(reason))
            {
                _detOut[cl] = (now + DetonateOutSeconds, Cut(reason, 60));
                DetonateOutNote = $"SCRIPT detonate out {cl} {DetonateOutSeconds:F0}s (판정 거절: {Cut(reason, 80)})";
                return;
            }
            if (status != 1) return;
        }
        if (status == 1 && cat == CatExplore) DropHead("탐험이 실패함: " + Cut(reason, 40), now, true, P);   // 갈래 유지: its new ground is given up for a while
        if (status == 0 && key == HeadKey) HeadKey = "";   // 채집 동선: the trip arrived
        if (status == 1)
        {
            // 채집 동선 (user play 1 #42: a dig failed after 0.5 s on a walk re-planned round an object that came into view;
            // the ore was left out 45 s, its neighbour mined, then it was walked back to): a failed target is left out only
            // when the tool is short or it failed SameTargetTries times in a row — else the next look may take it again
            bool again = P.RouteOrder && cat == CatTarget && !HardFail(reason) && TriedAgain(key) < P.SameTargetTries;
            if (again) Retries++;
            if (!again)
            Exclude(key, now + P.FailExcludeSeconds, "실패: " + Cut(reason, 40));
            if (cat == CatTarget && ++FailsInRow >= P.MaxTargetTries)
            {
                FailsInRow = 0; SkipTargetsUntil = now + P.TargetCoolSeconds;
                StallSteps++; LastStepAt = now;
            }
        }
        else if (status == 0 && (cat == CatTarget || cat == CatExplore)) { _doneKey = key; _doneCat = cat; if (cat == CatTarget) _targetDoneAt = now; }   // judged at the next look: a gain or not (12판 E1b: the drop's moment)
    }
    static bool TargetKind(string k) => k == "gather_group" || k == "mine" || k == "break" || k == "root" || k == "pickup" || k == "dig";
    // choices that are never a "goal step of another kind": controls, lists, moves, fight, food
    static readonly HashSet<string> NotStep = new HashSet<string>(StringComparer.Ordinal) {
        "continue", "wait", "stop_action", "finish_goal", "request_plan", "expedition_nav", "life_nav", "inventory_menu", "travel_turn", "explore",
        "eat", "retreat", "away", "attack", "attacknow", "hit", "approach", "hold", "step", "combo", "follow", "doorclose" };

    public GatherPick Decide(IList<GatherRow> rows, GatherFacts f, GatherScriptParams P)
    {
        TestWatch?.Invoke(this, "Decide", new object[] { rows, f, P }, false, null);
        var pick = Pick1(rows, f, P, new GatherPick { Seed = Seed });
        float now = f.Now;
        // R5: upward only when the script cannot go on by itself — nothing to pick, or its self-recovery steps are used up
        // (also: nothing gained and nothing new seen for GlobalStallSeconds) — and at most once per ReplanGapSeconds
        bool usedUp = StallSteps > P.MaxSelfSteps;
        if ((pick.Nothing || usedUp) && MayAskUpward(f, P))
        {
            pick.Replan = true; LastReplanAt = now; Replans++;
            string had = pick.NVisible < 0 ? "" : $" 지금 보이는 목표 대상 {pick.NVisible}개, 기억한 대상 {pick.NRemembered}개, 걸어서 갈 새 곳 {(pick.WalkNew ? "있음" : "없음")}, 파서 갈 새 곳 {(pick.DigNew ? "있음" : "없음")}, 가 본 출구 {pick.NKnown}개(이미 {KnownExitPicks}번 다녀옴).";
            pick.ReplanReason = $"채집 스크립트가 스스로 풀지 못함: {(f.BagFull ? "가방이 가득 차 더 캘 수 없음" : pick.Nothing ? "지금 할 수 있는 채집·탐험이 없음" : $"목표 물건도 새로 본 칸도 없이 {now - _gainAt:F0}초")}.{had}"
                + $" 스스로 바꿔 본 횟수 {StallSteps}(한도 {P.MaxSelfSteps}), 잠시 뺀 것 {ExcludedCount(now)}개{(ExcludedCount(now) > 0 ? ": " + ExcludedText(now) : "")}.{(now >= SkipTargetsUntil ? "" : " 대상은 잇달아 실패해 쉬는 중.")}{(pick.NExplosive > 0 ? $" 목표 대상 {pick.NExplosive}개는 가는 길이나 그 벽에 폭발성 벽이 있어 고르지 않음{(pick.NDetonate > 0 ? $"(그중 {pick.NDetonate}개는 터뜨려 열 수 있음)" : "")}." : "")}{pick.Notes} 스크립트는 답을 기다리는 동안 {(pick.Index >= 0 ? "'" + pick.Rule + "'(으)로 계속 움직임" : "서 있음")}.";
        }
        TestWatch?.Invoke(this, "Decide", new object[] { rows, f, P }, true, pick);
        return pick;
    }

    GatherPick Pick1(IList<GatherRow> rows, GatherFacts f, GatherScriptParams P, GatherPick pick)
    {
        float now = f.Now;
        // 실기 3 고칠 것 2 (제한판 B3 t=1741.4, ArgumentOutOfRangeException in GatherMixSend): the limit's per-look result starts
        // empty at every look — a look decided before the limit (danger, eating, the full bag) kept the last look's ToModel and
        // Kept (rows of a longer build), and the brain sent those rows instead of the code's pick
        Mix?.Begin(rows.Count);
        // the script was away (a fight handled by the model, a switch flip): what it had started is not held, the clocks start over
        if (_has && (_away || now - LastDecisionAt > P.AwaySeconds) && f.RunningKey != CommitRunKey) { ClearCommit(); _has = false; }
        // 실기 2: the time outside the script is never its wasted time, also when what it started still runs
        if (_away) { _progressAt = now; _gainAt = now; _ax = f.X; _ay = f.Y; _loop.Clear(); DropHead("스크립트가 자리를 비움(싸움·스위치)", now, false, P); }
        _away = false;
        LastDecisionAt = now;

        // ---- progress: a goal item, a newly seen cell, or MoveTiles away from where progress was last seen
        bool gain = _has && f.GoalCount > _goal, saw = _has && f.SeenCells >= 0 && _seen >= 0 && f.SeenCells > _seen;
        bool moved = _has && Math.Max(Math.Abs(f.X - _ax), Math.Abs(f.Y - _ay)) >= P.MoveTiles;
        if (!_has || gain || saw || moved)
        {
            if (_has && now - _progressAt > P.WasteFloorSeconds) WastedSeconds += now - _progressAt;
            _progressAt = now; _ax = f.X; _ay = f.Y;
            if (gain) _sawGuard = false;
            if (!_has || gain || saw && !_sawGuard) _gainAt = now;
            if (gain) { DoneNoGain = 0; FailsInRow = 0; StallSteps = 0; PreferDig = false; KnownExitPicks = 0; SkipTargetsUntil = 0f; }
            if (gain) { _tryKey = ""; _tryN = 0; }
            else if (saw && !_sawGuard) { StallSteps = 0; PreferDig = false; KnownExitPicks = 0; }
        }
        if (_doneKey != null)
        {
            if (f.GoalCount <= _commitGoal)
            {
                // 채집 동선: a target (not an exit) that ended without a gain once stays a choice while the build offers it —
                // the drop may still be flying in, or the run ended a step short; the second such end in a row leaves it out
                bool again = P.RouteOrder && _doneCat == CatTarget && TriedAgain(_doneKey) < P.SameTargetTries;
                if (again) Retries++;
                if (!again)
                Exclude(_doneKey, now + P.DoneExcludeSeconds, "끝났지만 얻은 것 없음");
                // 검수 1-5: targets that end "done" without a gain MaxTargetTries times in a row are a step of their own —
                // newly seen cells (a mined wall shows some) no longer count as progress until something is gained
                if (_doneCat == CatTarget && ++DoneNoGain >= P.MaxTargetTries) { DoneNoGain = 0; _sawGuard = true; StallSteps++; LastStepAt = now; SkipTargetsUntil = now + P.TargetCoolSeconds; }
            }
            else { FailsInRow = 0; DoneNoGain = 0; }
            _doneKey = null;
        }
        _has = true; _goal = f.GoalCount; if (f.SeenCells >= 0) _seen = f.SeenCells;

        // ---- self-recovery step: the current choice brought nothing for StallSeconds (or the watch says so)
        string stepNote = "";
        // 검수 1-6: the watch judges the shape of a choice, so it stays on after a step to another target of the same shape —
        // after any step the next one waits StallSeconds whether the watch is on or not (each step gets its full time)
        if (CommitKey != "" && (now - _progressAt >= P.StallSeconds || f.WatchStalled && now - LastStepAt >= P.StallSeconds) && now - LastStepAt >= P.StallStepGapSeconds && now - CommitAt >= P.MinHoldSeconds && now - _gainAt < P.GlobalStallSeconds)
        {
            StallSteps++; LastStepAt = now;
            if (now - _progressAt > P.WasteFloorSeconds) WastedSeconds += now - _progressAt;
            stepNote = $" [자체 복구 {StallSteps}단계: '{CommitKey}'을(를) {now - _progressAt:F0}초 진척 없어 {P.StallExcludeSeconds:F0}초 뺌{(f.WatchStalled ? ", 무진척 감시" : "")}]";
            _progressAt = now; _ax = f.X; _ay = f.Y;
            Exclude(CommitKey, now + P.StallExcludeSeconds, "진척 없음");
            if (StallSteps == 2) SkipTargetsUntil = Math.Max(SkipTargetsUntil, now + P.TargetCoolSeconds);
            if (StallSteps >= 3 || f.WatchTravelLike && CommitCat == CatExplore) PreferDig = true;
            ClearCommit();
        }
        if (now - _gainAt >= P.GlobalStallSeconds && StallSteps <= P.MaxSelfSteps) { StallSteps = P.MaxSelfSteps + 1; stepNote += $" [목표 물건도 새로 본 칸도 없이 {now - _gainAt:F0}초: 자체 복구 한도로 봄]"; }

        int cont = -1, wait = -1;
        for (int i = 0; i < rows.Count; i++) { if (rows[i].Kind == "continue" && cont < 0) cont = i; if (rows[i].Kind == "wait" && wait < 0) wait = i; }
        bool running = !string.IsNullOrEmpty(f.RunningKey);
        bool own = running && f.RunningKey == CommitRunKey && cont >= 0;
        _loop.RemoveAll(e => now - e.t > P.LoopWindowSeconds);
        if (_loop.Count >= P.LoopPicks)
        {
            var keys = new List<string>(); float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            int back = 0; string prev = null;   // 실기 3: picks that went back to an exit already picked, another exit between
            foreach (var e in _loop) { if (!keys.Contains(e.k)) keys.Add(e.k); else if (e.k != prev) back++; prev = e.k; x0 = Math.Min(x0, e.x); x1 = Math.Max(x1, e.x); y0 = Math.Min(y0, e.y); y1 = Math.Max(y1, e.y); }
            if ((keys.Count <= P.LoopExits || back >= keys.Count) && Math.Max(x1 - x0, y1 - y0) <= P.MoveTiles)
            {
                StallSteps++; LastStepAt = now; PreferDig = true; WastedSeconds += now - _loop[0].t;
                stepNote += $" [자체 복구 {StallSteps}단계: 출구 {keys.Count}곳({string.Join(", ", keys)})을 {now - _loop[0].t:F0}초 동안 {_loop.Count}번 번갈아 골랐는데{(keys.Count > P.LoopExits ? $"(다시 돌아와 고른 것 {back}번)" : "")} {P.MoveTiles:F0}칸 안을 맴돎 — {P.LoopExcludeSeconds:F0}초 빼고 파기를 먼저 봄]";
                foreach (var k in keys) Exclude(k, now + P.LoopExcludeSeconds, "맴돌기");
                if (keys.Contains(CommitKey)) ClearCommit();
                _loop.Clear(); _repKey = ""; _repN = 0;
            }
        }
        if (_repN >= P.RepeatPicks && _repKey != "")
        {
            StallSteps++; LastStepAt = now;
            stepNote += $" [자체 복구 {StallSteps}단계: 같은 출구 '{_repKey}'을(를) {_repN}번 잇달아 골랐는데 {P.RepeatTiles:F0}칸 안에 머묾 — {P.StallExcludeSeconds:F0}초 뺌]";
            Exclude(_repKey, now + P.StallExcludeSeconds, "같은 출구를 되풀이");
            if (_repKey == CommitKey) ClearCommit();
            _repKey = ""; _repN = 0;
        }
        float hpFrac = f.MaxHp > 0 ? f.Hp / (float)f.MaxHp : 1f;
        if (hpFrac <= P.FleeHpStart) Careful = true; else if (hpFrac >= P.FleeHpEnd) Careful = false;
        // 실기 3 고칠 것 4 (C2 t=2564: the copper 3-8 tiles from the fight left out 60 s, a remembered ore 90 tiles away taken):
        // the fight place is left out only for the danger state — its leave-outs end when the danger state ends
        if (!Careful && _fightOut.Count > 0)
        {
            foreach (var kv in _fightOut)
                if (_excl.TryGetValue(kv.Key, out var fe) && fe.why == FightWhy) { if (kv.Value.until > now) _excl[kv.Key] = kv.Value; else _excl.Remove(kv.Key); }   // an earlier leave-out of its own (a failure) stays
            _fightOut.Clear();
        }
        // 검수 1-3: in the danger state a place within DangerTiles of an enemy is left out for AvoidSeconds (also after the
        // enemy is out of view), a place beside a one-hit enemy at any health
        int avoided = 0;
        foreach (var r in rows)
        {
            if (r.Kind == "retreat" || r.Kind == "away" || r.Kind == "eat" || r.Kind == "continue" || r.Kind == "wait") continue;
            if (r.DeadEnd && (r.Kind == "explore" || r.Kind == "travel_turn")) { Exclude(r.ExKey, now + P.LoopExcludeSeconds, "막다른 길"); if (r.ExKey == CommitKey) ClearCommit(); continue; }
            bool nearEnemy = r.EnemyDist >= 0f && (r.OneHitEnemy || Careful && r.EnemyDist <= P.DangerTiles);
            bool nearFight = Careful && r.FightDist >= 0f && r.FightDist <= P.FightAvoidTiles;
            if (nearFight && !nearEnemy && !string.IsNullOrEmpty(r.ExKey) && !_fightOut.ContainsKey(r.ExKey)) _fightOut[r.ExKey] = _excl.TryGetValue(r.ExKey, out var pe) ? pe : (0f, "");
            if (nearEnemy || nearFight) { Exclude(r.ExKey, now + P.AvoidSeconds, nearEnemy ? "적 근처" : FightWhy); if (r.ExKey == CommitKey) ClearCommit(); avoided++; }
        }
        own = running && f.RunningKey == CommitRunKey && cont >= 0;
        int boom = 0; foreach (var r in rows) if (r.Explosive) { bool det = DetonateUsable(r, now); if (!det) boom++; if (r.Progress) { pick.NExplosive++; if (det) pick.NDetonate++; } }
        if (boom > 0) stepNote += $" [폭발성 벽을 부수는 길·벽이라 뺀 선택지 {boom}개]";
        // 폭발 벽 2차 C5: an Explosive dig is usable only when it may be lit open (its cost + DetonateCost, rule R6x)
        bool Usable(GatherRow r) => (!r.Explosive || DetonateUsable(r, now)) && !Excluded(r.ExKey, now) && !(running && r.Key == f.RunningKey);
        GatherPick Take(int i, string rule, string why, string cat, string tier)
        {
            if (cat != null && rows[i].Explosive && rows[i].Detonate)
            {
                var dr = rows[i];
                rule = "R6x-터뜨려엶"; why = $"가는 길의 폭발 벽 무리({dr.ClusterKey})를 한 번 쳐서 터뜨려 엶(비용 +{dr.DetonateCost:F0}칸) — " + why;
                if (!_detTries.TryGetValue(dr.ClusterKey, out var tl)) _detTries[dr.ClusterKey] = tl = new List<float>();
                tl.Add(now);
                pick.Detonate = true; pick.DetonateNote = $"SCRIPT detonate tries {dr.ClusterKey} {DetonateTriesIn(dr.ClusterKey, now)}/{DetonateTries} in {DetonateWindow / 60f:F0}min";
            }
            pick.Index = i; pick.Rule = rule; pick.Why = why + stepNote; pick.Tier = tier;
            if (cat != null)
            {
                var r = rows[i];
                // 갈래 유지: a goal target, a dig or a known exit takes over from the head
                if (cat == CatTarget || cat == CatExplore && tier != "walk-new") DropHead(cat == CatTarget ? "목표 대상으로 감" : "파기·가 본 출구로 바꿈", now, false, P);
                // another choice gets its own StallSeconds (the time without a gain goes on in _gainAt)
                bool same = r.ExKey == CommitKey;
                if (!same && !(cat == CatExplore && _loop.Exists(e => e.k == r.ExKey))) { if (now - _progressAt > P.WasteFloorSeconds) WastedSeconds += now - _progressAt; _progressAt = now; _ax = f.X; _ay = f.Y; }
                if (cat == CatExplore)
                {
                    _loop.Add((now, r.ExKey, f.X, f.Y));
                    if (r.ExKey == _repKey && Math.Max(Math.Abs(f.X - _repX), Math.Abs(f.Y - _repY)) <= P.RepeatTiles) _repN++;
                    else { _repKey = r.ExKey; _repN = 1; _repX = f.X; _repY = f.Y; }
                }
                else { _repKey = ""; _repN = 0; }
                // the same choice picked again keeps its start time (실기 1: picked every 0.5 s, the stall step never came of age)
                CommitKey = r.ExKey; CommitCat = cat; CommitTier = tier; if (!same) CommitAt = now; _commitGoal = f.GoalCount;
                CommitRunKey = r.Kind == "travel_turn" ? f.RunningKey : r.Key;
                _commitCluster = "";
                if (r.Explosive && r.Detonate) { CommitRunKey = r.DetonateKey; _commitCluster = r.ClusterKey; }   // F4: NoteEnd sees the DetonateSkill's end
            }
            Count(rule);
            return pick;
        }

        // ---- R1 danger → retreat, R3 / R4 eating: the frame's interrupts (StepScriptState.Interrupts)
        var interrupt = Interrupts(rows, f, P, hpFrac, own, cont, Usable, Take, out string noRetreat, out string noFood);
        if (interrupt != null) { if (interrupt.Rule.StartsWith("R1", StringComparison.Ordinal)) DropHead("위급해 물러남", now, false, P); return interrupt; }

        if (avoided > 0) noFood += $" 위급 상태라 적 근처 {avoided}곳은 {P.AvoidSeconds:F0}초 뺌(방금 싸운 자리 근처 포함).";
        // ---- 검수 1-5: the bag takes no more of the goal item — mining on gains nothing: said upward as a fact, the body stops
        if (f.BagFull)
        {
            pick.Nothing = true; pick.Notes = " 가방이 가득 차 목표 물건이 더 들어오지 않음(가방을 비우거나 보관하는 단계가 필요)." + noRetreat + noFood;
            string bwhy = "가방이 가득 차 목표 물건이 더 들어오지 않음 — 캐기를 멈추고 위쪽 재계획을 기다림";
            ClearCommit();
            if (wait >= 0) return Take(wait, "R5-가방가득", bwhy, null, "");
            pick.Rule = "R5-가방가득"; pick.Why = bwhy + stepNote; Count(pick.Rule);
            return pick;
        }
        // ---- the goal's choices of this look
        bool targetsOk = now >= SkipTargetsUntil;
        var visible = new List<int>(); var remembered = new List<int>(); var byItself = new List<int>(); int step = -1, resume = -1;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (!r.Progress || !Usable(r) || r.DigMark != 0 || r.ExitMark != 0) continue;
            if (r.Kind == "expedition_resume") { if (resume < 0) resume = i; continue; }
            if (TargetKind(r.Kind))
            {
                if (r.Kind == "pickup" && r.ComesByItself) byItself.Add(i);
                else if (r.Remembered) remembered.Add(i);
                else visible.Add(i);
            }
            else if (step < 0 && !NotStep.Contains(r.Kind)) step = i;
        }
        bool anyTarget = targetsOk && (visible.Count > 0 || remembered.Count > 0 || resume >= 0);

        if (Mix != null) { var mixed = MixPick(rows, f, P, pick, Usable, Take, cont, own, targetsOk, stepNote); if (mixed != null) return mixed; }   // 제한판 (Core/AIGatherMix.cs): Mix is null in the script edition
        // ---- G: what was started is kept
        if (own && CommitCat == CatTarget)
        {
            bool better = CommitTier == "remembered" && targetsOk && visible.Count > 0 && now - CommitAt >= P.MinHoldSeconds;
            // 채집 동선: what runs is finished — a look that shows another target does not take it, unless that one is
            // clearly nearer than what is left to this one (and, for a near piece of work, on the way)
            if (P.RouteOrder)
            {
                better = false;
                string viaWhy = ""; int via = -1;
                if (targetsOk && now - CommitAt >= P.MinHoldSeconds && (CommitTier == "remembered" || CommitTier == "visible")) via = Detour(rows, visible, f, P, out viaWhy);
                if (via >= 0) { Detours++; return Take(via, "R6a-가는길에들름", viaWhy, CatTarget, "visible"); }
            }
            if (!better) return Take(cont, "R6-하던채집계속", $"하던 채집({CommitKey})을 이어 감", null, CommitTier);
        }
        // 검수 1-2: a corridor run that asks for an exit (travel_turn choices in the build) is answered now — "continue" would
        // only walk the body to the middle of the space and stand; the exits are then the run's own turns, not a restart
        bool asks = false;
        foreach (var r in rows) if (r.Kind == "travel_turn" && Usable(r) && r.ExKey != CommitKey) { asks = true; break; }
        if (own && CommitCat == CatExplore && !asks)
        {
            if (now - CommitAt < P.MinHoldSeconds) return Take(cont, "G-최소유지", $"시작한 지 {now - CommitAt:F1}초(최소 유지 {P.MinHoldSeconds:F0}초)", null, CommitTier);
            if (!anyTarget) return Take(cont, "R6-탐험계속", "캘 대상이 아직 없어 찾던 길을 이어 감", null, CommitTier);
        }

        // 12판 E1b: nothing to take but a way to light open, right after a target ended well — wait for its drop (no warning, no try)
        if (targetsOk && visible.Count == 0 && remembered.Count == 0 && resume < 0 && wait >= 0 && DetonateHeld(now))
        {
            bool heldOnly = false;
            foreach (var r in rows) if (r.Progress && r.Explosive && r.Detonate && !DetonateOut(r.ClusterKey, now) && DetonateTriesIn(r.ClusterKey, now) < DetonateTries && !Excluded(r.ExKey, now)) { heldOnly = true; break; }
            if (heldOnly) return Take(wait, "R6x-캔것기다림", $"방금 캔 대상의 떨어진 것을 기다림({DetonateAfterDoneSeconds - (now - _targetDoneAt):F1}초 더) — 폭발 벽을 터뜨려 여는 것은 그 뒤에 다시 봄", null, "");
        }
        // ---- R6a / R6b targets
        if (targetsOk)
        {
            if (resume >= 0 && visible.Count == 0) return Take(resume, "R6-하던채집재개", "먹기·물러나기로 멈췄던 채집을 다시 이음", CatTarget, "visible");
            if (P.RouteOrder && visible.Count > 0)
            {
                int n = Nearest(rows, visible, P, pick, out string how);
                return Take(n, "R6a-보이는대상", $"목표 물건이 나오는 보이는 대상 {visible.Count}개 가운데 {how}", CatTarget, "visible");
            }
            if (P.RouteOrder && remembered.Count > 0)
            {
                // a trip that was set out on is finished first (no walking to and fro between remembered targets), unless
                // another remembered target is now clearly nearer (its way at most DetourShare of the headed one's)
                int n = Nearest(rows, remembered, P, pick, out string how), h = -1;
                foreach (int i in remembered) if (HeadKey != "" && rows[i].ExKey == HeadKey) h = i;
                if (h >= 0 && h != n && CostOf(rows[n], P) > P.DetourShare * CostOf(rows[h], P))
                {
                    pick.Similar = 1; pick.Draw = -1;
                    return Take(h, "R6b-기억한대상", $"보이는 대상은 없고, 가던 기억한 대상({HeadKey}, 가는 비용 {CostOf(rows[h], P):F1}칸)으로 마저 감 — 기억한 대상 {remembered.Count}개, 가장 가까운 것 {CostOf(rows[n], P):F1}칸은 그 절반보다 멂", CatTarget, "remembered");
                }
                HeadKey = rows[n].ExKey;
                return Take(n, "R6b-기억한대상", $"보이는 대상은 없고 기억한 대상 {remembered.Count}개 가운데 {how}", CatTarget, "remembered");
            }
            if (visible.Count > 0) return Take(Weighted(rows, visible, P, pick), "R6a-보이는대상", $"목표 물건이 나오는 보이는 대상 {visible.Count}개 가운데 가까운 {pick.Similar}개에서 고름", CatTarget, "visible");
            if (remembered.Count > 0) return Take(Weighted(rows, remembered, P, pick), "R6b-기억한대상", $"보이는 대상은 없고 기억한 대상 {remembered.Count}개 가운데 가까운 {pick.Similar}개에서 고름", CatTarget, "remembered");
            if (step >= 0) return Take(step, "R6p-목표준비", $"캘 수 있는 대상은 없고 목표를 위한 준비 행동({rows[step].Kind})이 있음", CatTarget, "prep");
            if (byItself.Count > 0) return Take(byItself[0], "R6a-저절로들어올것", "저절로 들어올 거리의 목표 물건뿐이라 그쪽으로 감", CatTarget, "visible");
        }

        // ---- R6c~f looking for new ground
        int walkNew = -1, digNew = -1, digOut = -1, entrance = -1; var known = new List<int>(); var walkCands = new List<int>();
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (!Usable(r)) continue;
            if (r.Kind == "explore" || r.Kind == "travel_turn")
            {
                if (asks && r.Kind != "travel_turn") continue;
                // 실기 1 (B3): the way the run came in is never "new ground" (the look from its gate walks on into the space
                // ahead, so it read new and nearest) — it is only the last known exit, when there is no other
                if (r.Entrance) { if (entrance < 0) entrance = i; }
                else if (r.ExitMark == AIExploreJudge.ExitNew) walkCands.Add(i);   // the shortest way to new ground, or the head's way (WalkNewPick)
                else known.Add(i);
            }
            else if (r.Kind == "dig" && r.DigMark == AIExploreJudge.DigNew) { if (digNew < 0) digNew = i; }
            else if (r.Kind == "dig" && (r.DigMark == AIExploreJudge.DigOut || r.DigOut)) { if (digOut < 0) digOut = i; }
        }
        walkNew = WalkNewPick(rows, walkCands, f, P, out string walkRule, out string walkWhy);   // 갈래 유지 (Core/AIGatherHead.cs)
        if (known.Count == 0 && entrance >= 0) known.Add(entrance);
        pick.NVisible = visible.Count; pick.NRemembered = remembered.Count; pick.NKnown = known.Count; pick.WalkNew = walkNew >= 0; pick.DigNew = digNew >= 0; pick.Notes = noRetreat + noFood;
        string rest = targetsOk ? "캘 대상이 없어" : $"대상이 잇달아 실패해 {SkipTargetsUntil - now:F0}초 쉬는 동안";
        for (int pass = 0; pass < 2; pass++)
        {
            bool digFirst = PreferDig;
            if (pass == (digFirst ? 1 : 0) && walkNew >= 0) return Take(walkNew, walkRule, rest + " 걸어서 갈 새 곳으로" + (walkWhy != "" ? " — " + walkWhy : ""), CatExplore, "walk-new");
            if (pass == (digFirst ? 0 : 1))
            {
                if (digNew >= 0) return Take(digNew, "R6d-파서새곳", rest + (digFirst ? " 걸어서는 맴돌아 벽을 파서 새 곳으로" : " 걸어서 갈 새 곳도 없어 벽을 파서 새 곳으로"), CatExplore, "dig-new");
                if (digOut >= 0 && (digFirst || walkNew < 0)) return Take(digOut, "R6e-파서나감", rest + " 새 곳이 없어 벽을 파서 이곳에서 나감", CatExplore, "dig-out");
            }
        }
        if (known.Count > 0 && KnownExitPicks < P.KnownExitTries)
        {
            KnownExitPicks++;
            int k = known[known.Count == 1 ? 0 : Math.Min(known.Count - 1, (int)(Next01() * known.Count))];
            if (known.Count > 1) pick.Draw = Draws;
            pick.Similar = known.Count;
            return Take(k, "R6f-가본출구", rest + $" 새 곳이 안 보여 가 본 출구로({KnownExitPicks}/{P.KnownExitTries}번째)", CatExplore, "known-exit");
        }

        // ---- R5 nothing the script can do by itself (Decide asks upward, once per gap). Meanwhile the body does not stand
        // when something safe is left: a known exit (the view may change on the way), the running action, a wait.
        // (a choice only left out for a while comes back by itself: that is waited for, not asked about)
        int resting = 0;
        foreach (var r in rows) if (Excluded(r.ExKey, now) && _excl[r.ExKey].until - now <= P.FailExcludeSeconds /* a long leave-out (a wander, a dead end, no progress) is not waited for */ && (r.Progress || r.ExitMark == AIExploreJudge.ExitNew || r.DigMark != 0)) resting++;
        if (!targetsOk) foreach (var r in rows) if (r.Progress && TargetKind(r.Kind) && !Excluded(r.ExKey, now)) resting++;
        pick.Nothing = resting == 0;
        string wwhy = (resting == 0 ? "스스로 할 수 있는 채집·새 곳 탐험이 없음(위쪽 재계획 대상)" : $"지금 고를 것은 없고 잠시 뺀 것 {resting}개가 풀리기를 기다림") + noRetreat + noFood;
        if (known.Count > 0 && noRetreat == "")
        {
            int k = known[known.Count == 1 ? 0 : Math.Min(known.Count - 1, (int)(Next01() * known.Count))];
            if (known.Count > 1) pick.Draw = Draws;
            pick.Similar = known.Count;
            return Take(k, "R5-기다리며탐험", wwhy + " — 그동안 가 본 출구로 걸으며 살핌", CatExplore, "known-exit");
        }
        if (cont >= 0) return Take(cont, "R5-하던일유지", wwhy + " — 하던 일은 이어 감", null, "");
        if (wait >= 0) return Take(wait, "R5-기다림", wwhy, null, "");
        pick.Rule = "R5-할일없음"; pick.Why = wwhy + stepNote; Count(pick.Rule);
        return pick;
    }

    // 채집 동선: the target whose way costs least (tiles walked + cells broken). Only targets within TieTiles of it are "the
    // same": among those a group goes before a single target, and what is still the same is drawn evenly.
    int Nearest(IList<GatherRow> rows, List<int> idx, GatherScriptParams P, GatherPick pick, out string how)
    {
        float best = float.MaxValue;
        foreach (int i in idx) best = Math.Min(best, CostOf(rows[i], P));
        var near = new List<int>(); int group = 1;
        foreach (int i in idx) if (CostOf(rows[i], P) <= best + P.TieTiles) { near.Add(i); group = Math.Max(group, rows[i].Group); }
        if (near.Count > 1 && group > 1) near.RemoveAll(i => rows[i].Group < group);
        pick.Similar = near.Count;
        int take = near[0];
        if (near.Count > 1) { take = near[Math.Min(near.Count - 1, (int)(Next01() * near.Count))]; pick.Draw = Draws; }
        var r = rows[take];
        how = $"가는 비용이 가장 작은 것({CostOf(r, P):F1}칸{(r.Walk >= 0 ? $" = 길 {r.Walk}칸 + 부술 칸 {r.Walls}" : " 직선 거리")}{(near.Count > 1 ? $"; {P.TieTiles}칸 안 동률 {near.Count}개에서 뽑음" : "")})";
        return take;
    }

    // 채집 동선: while a target runs — the visible target to take first, or -1. It must cost at most DetourShare of the
    // straight distance left to the running target; while a visible target runs it must also lie on the way.
    int Detour(IList<GatherRow> rows, List<int> visible, GatherFacts f, GatherScriptParams P, out string why)
    {
        why = "";
        if (visible.Count == 0 || !KeyTile(f.RunningKey, out float tx, out float ty)) return -1;
        float left = Tiles(f.X, f.Y, tx, ty);
        if (left <= P.DetourMinLeftTiles) return -1;
        int best = -1; float bc = float.MaxValue;
        foreach (int i in visible) { var r = rows[i]; if (!r.HasPos || r.ComesByItself) continue; float c = CostOf(r, P); if (c < bc) { bc = c; best = i; } }
        if (best < 0 || bc > P.DetourShare * left) return -1;
        var b = rows[best];
        float extra = Tiles(f.X, f.Y, b.X, b.Y) + Tiles(b.X, b.Y, tx, ty) - left;
        if (CommitTier != "remembered" && extra > P.DetourExtraTiles) return -1;
        why = $"하던 채집({CommitKey})까지 {left:F1}칸 남았는데 보이는 대상이 {bc:F1}칸(절반 {P.DetourShare * left:F1}칸 이하{(CommitTier == "remembered" ? ", 기억한 대상으로 가던 길 — 두고 가면 되돌아와야 함" : $", 들러도 {extra:F1}칸 더 걸음")})이라 먼저 들름";
        return best;
    }

    // Among the targets within SimilarTiles of the nearest: weight 1 / (1 + how much farther), a group GroupWeight times.
    int Weighted(IList<GatherRow> rows, List<int> idx, GatherScriptParams P, GatherPick pick)
    {
        float best = float.MaxValue;
        foreach (int i in idx) best = Math.Min(best, rows[i].Dist);
        var near = new List<int>(); var w = new List<float>(); float sum = 0f;
        foreach (int i in idx)
        {
            if (rows[i].Dist > best + P.SimilarTiles) continue;
            float wi = (rows[i].Group > 1 ? P.GroupWeight : 1f) / (1f + (rows[i].Dist - best));
            near.Add(i); w.Add(wi); sum += wi;
        }
        pick.Similar = near.Count;
        if (near.Count == 1) return near[0];
        float x = Next01() * sum; pick.Draw = Draws;
        for (int k = 0; k < near.Count; k++) { x -= w[k]; if (x < 0f) return near[k]; }
        return near[near.Count - 1];
    }
}

// The gather rules as the frame's first area (실행층 정비 ① 커밋 1). The brain's gather wiring (AIBrain.GatherScript.cs) calls
// GatherScriptState.Decide directly with its own row and fact types; this is the same call through the frame's interface.
public sealed class GatherStepRules : IStepRules
{
    public static readonly GatherStepRules It = new GatherStepRules();
    GatherStepRules() { }
    public string Area => "gather";
    public bool Owns(GoalKind kind) => kind == GoalKind.Gather;
    public StepScriptState NewState(uint seed) => new GatherScriptState(seed);
    public StepPick Pick(IReadOnlyList<StepRow> rows, StepFacts facts, StepScriptState state)
    {
        var list = new List<GatherRow>(rows.Count);
        foreach (var r in rows) list.Add((GatherRow)r);
        return ((GatherScriptState)state).Decide(list, (GatherFacts)facts, GatherScriptParams.Default);
    }
    // the gather step's progress (Pick looks at the same three itself): a goal item, a newly seen cell, MoveTiles of movement
    public bool Progress(StepScriptState state, StepFacts before, StepFacts now)
    {
        var a = (GatherFacts)before; var b = (GatherFacts)now; var P = GatherScriptParams.Default;
        return b.GoalCount > a.GoalCount || b.SeenCells >= 0 && a.SeenCells >= 0 && b.SeenCells > a.SeenCells
            || Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)) >= P.MoveTiles;
    }
    public string BlockedWhy(StepScriptState state, StepPick pick) => pick != null && pick.Replan ? pick.ReplanReason : null;
}

// ======== Core/AIGatherHead.cs
// AIGatherHead — the gather script's exploration heading (갈래 유지, 2026-11-12; user decision "그렇게 해": keep a picked way
// by code, and score the ways by code — no decision model, no LLM). Unity-free (core-tests GSD).
//
// Ground: user play 3 (11-12 evening, evidence-user-play3/Player.log, @Grok t=537~541): a wood step with no wood in view;
// the corridor run asked for an exit in two small spaces side by side (128, 129) and the script answered each ask with the
// exit whose way to new ground was shortest right then — 15,-3 out of 128 into 129, then 14,-5 out of 129 back into 128,
// and so on every 0.5-1 s (5 turns), until the wander watch (실기 3) left both exits out and the script dug out. 실기 6판
// B2r: travel_turn picked in turn 6 times in 5 s. The exits' verdict reads "what a walk from this gate reaches" without
// the space it was asked from being forbidden, so every gate of a space "leads" to the same new ground at about the same
// cost, and the cheapest one flips as the body moves a few tiles.
//
// The heading: a walk-new pick sets a head — the cell of new ground its verdict found (FX, FY). While a head is held the
// next asks for an exit are answered with the exit on the shortest way to that cell (the gate's steps from the body +
// the steps from the gate to the head, the wiring's exact walk on the observed map; the straight line when it was not
// measured), not with the cheapest way to any new ground — a few tiles of difference elsewhere do not turn it. The head
// follows its new ground as cells are seen (a row's new ground within HeadMatchTiles of the head becomes the head).
// It is let go when:
//   - reached: the body within HeadArriveTiles of the head;
//   - not offered: no usable walk-new exit's new ground is within HeadMatchTiles of the head (seen to its end, or the
//     exit left out: the wander watch, a dead end, enemies);
//   - blocked: the exploration run failed (its new ground is given up for HeadDropSeconds); or no usable exit is on the way
//     to it (실기 10판 B3, OnWay: the exits left reach it only back through the space they are offered for — the one that
//     goes on is left out or not offered), given up the same;
//   - too long: HeadMaxSeconds since the body last really got on toward it — the way left shorter than before, or
//     HeadArriveTiles walked along its direction (given up for HeadDropSeconds; a given-up head leaves no "direction it
//     went", and an exit that only leads to a given-up ground is walked without setting it as the head again);
//   - something else took over: a goal target (visible or remembered), the danger retreat, a dig or a known exit, the
//     script was away (a fight, the switch).
// Without a head the walk-new exits are scored (lower is better): the way's steps + VisitTiles per time that exit was
// gone through, − DirTiles × how well its new ground lies in the direction the last head went (cos, ≥ 0), − ResTiles ×
// how well it lies toward the nearest remembered goal target (cos, ≥ 0; not one behind an explosive wall or left out for a
// tool-short wall), + BackTiles when it is the latest exit picked before the last pick (A → B → A; never the exit being
// followed) within BackSeconds, + GiveUpTiles when its new ground is within HeadMatchTiles of a head given up.
// The knowledge graph's "where an item is found" is not scored: the mod's game facts (Core/AIGameFacts.cs) have no such
// table (monsters, conditions, step effects, names only) and the observed map keeps walkable / blocked / unseen per cell,
// no biome — noted in gatherdir-impl-1.md.
// Rows without a verdict cell (HasFrontier false: the tests of before, the limited edition's own rows) are picked as
// before (the shortest way to new ground), and no head is set — the gather script decides as it did (core-tests SSD).

public sealed partial class GatherScriptState
{
    // the head (not public fields: the differential check against the old script compares public fields only)
    bool _headOn; float _headX, _headY, _headAt, _headDx, _headDy, _lastDx, _lastDy; bool _hasLastDir; int _headTurns;
    float _refX, _refY, _bestLeft;   // 검수 1-3: where the body was when the clock last started, and the shortest way left so far
    string _headDropWhy = "", _dropNote = "";   // the last let-go (kept) and the one not yet said on a pick
    readonly List<(float until, float x, float y)> _givenUp = new List<(float, float, float)>();
    // 실기 11판 B3 1차 (972.8~977.2, 224 ↔ 235 18 picks in 4.4 s): the heads let go as 'not offered' within HeadAgainSeconds
    readonly List<(float t, float x, float y)> _offDrops = new List<(float, float, float)>();
    public bool HeadOn => _headOn;
    public float HeadX => _headX;
    public float HeadY => _headY;
    public float HeadAt => _headAt;
    public int HeadTurns => _headTurns;
    public string HeadDropWhy => _headDropWhy;
    public bool GaveUpNear(float x, float y, float now, GatherScriptParams P)
    {
        foreach (var g in _givenUp) if (g.until > now && Tiles(g.x, g.y, x, y) <= P.HeadMatchTiles) return true;
        return false;
    }

    void DropHead(string why, float now, bool giveUp, GatherScriptParams P)
    {
        if (!_headOn) return;
        _headOn = false; _headDropWhy = why ?? ""; _dropNote = _headDropWhy; _headTurns = 0;
        // 검수 1-2: a head given up (blocked, not reached) leaves no "direction it went" — the next pick gets no bonus toward it
        if (giveUp) { _givenUp.RemoveAll(g => g.until <= now); _givenUp.Add((now + P.HeadDropSeconds, _headX, _headY)); _hasLastDir = false; }
        else { _lastDx = _headDx; _lastDy = _headDy; _hasLastDir = _headDx != 0f || _headDy != 0f; }
    }
    // 실기 11판 B3 1차 (seg-on-gs1-b3-try1.log 972.8~977.2): in 235 no exit led to (-3,-52) and the head was let go; in 224 the
    // score set the same ground again at once (a plain let-go gives nothing up), and so on 18 times. A head let go plainly
    // (not offered, or no exit on the way measured to where it was) is remembered HeadAgainSeconds; the same ground let go
    // so again within that time is given up. Normal scenes of 9·10·11판 never let one ground go so twice within 20 s (impl-2.md).
    void LetGoOrGiveUp(string what, float now, GatherScriptParams P)
    {
        _offDrops.RemoveAll(d => now - d.t > P.HeadAgainSeconds);
        float prev = -1f; foreach (var d in _offDrops) if (Tiles(d.x, d.y, _headX, _headY) <= P.HeadAgainTiles) prev = Math.Max(prev, now - d.t);   // 실기 12판: HeadAgainTiles, not HeadMatchTiles
        bool again = P.HeadAgainSeconds > 0f && prev >= 0f;
        string was = again ? $" — {prev:F1}초 전에도 같은 갈래를 이렇게 놓음, {P.HeadDropSeconds:F0}초 뺌" : "";
        if (P.HeadAgainSeconds > 0f) _offDrops.Add((now, _headX, _headY));
        DropHead(what + was, now, again, P);
    }
    void SetHead(GatherRow r, float now, GatherFacts f)
    {
        _headOn = true; _headX = r.FX; _headY = r.FY; _headAt = now; _headTurns = 0; _refX = f.X; _refY = f.Y; _bestLeft = float.MaxValue;
        float dx = r.FX - f.X, dy = r.FY - f.Y, d = (float)Math.Sqrt(dx * dx + dy * dy);
        if (d > 0.01f) { _headDx = dx / d; _headDy = dy / d; } else { _headDx = 0f; _headDy = 0f; }
    }

    // how many times the run went through an exit, from its own record ("… 2번 감, 마지막: …", AITravel.ExitFacts); 0 when
    // the record has no such count (an exit not taken yet)
    public static int VisitsOf(string desc)
    {
        if (string.IsNullOrEmpty(desc)) return 0;
        int at = desc.IndexOf("번 감", StringComparison.Ordinal);
        if (at <= 0) return 0;
        int b = at; while (b > 0 && char.IsDigit(desc[b - 1])) b--;
        return b < at && int.TryParse(desc.Substring(b, at - b), out int n) ? n : 0;
    }

    // cos of the angle between (ax, ay) and (bx, by); 0 for a zero vector
    static float Cos(float ax, float ay, float bx, float by)
    {
        float la = (float)Math.Sqrt(ax * ax + ay * ay), lb = (float)Math.Sqrt(bx * bx + by * by);
        return la < 0.01f || lb < 0.01f ? 0f : (ax * bx + ay * by) / (la * lb);
    }
    static float GateSteps(GatherRow r) => r.GateSteps >= 0 ? r.GateSteps : r.Dist;
    // the steps from the body to the head through this exit: the gate's steps + the gate's walk to the head (measured by
    // the wiring; the straight line from the gate when not)
    // 검수 1-1 (impl-1-review.md 고치면 좋음 1): the gate's way without the space it is offered for when measured (ToHeadOut) —
    // an exit that reaches the head back through that space within HeadDetourTiles no longer ranks before the one that goes on
    float ViaHead(GatherRow r) => GateSteps(r) + HeadSteps(r);
    float HeadSteps(GatherRow r) => r.ToHeadOut >= 0 ? r.ToHeadOut : r.ToHead >= 0 ? r.ToHead : Tiles(r.X, r.Y, _headX, _headY);
    // 실기 10판 B3: on the way to the held head — the gate reaches it without coming back through the space the exit is offered
    // for, at most HeadDetourTiles longer than the body's own way there. Not measured (no ToHeadOut, or the body's way not
    // known): on the way, as before.
    static bool OnWay(GatherRow r, GatherFacts f, GatherScriptParams P)
    {
        if (f.HeadWalk < 0 || r.ToHeadOut == -1) return true;
        return r.ToHeadOut >= 0 && GateSteps(r) + r.ToHeadOut <= f.HeadWalk + P.HeadDetourTiles;
    }

    // The walk-new exit of this look (-1: none). cands: the usable walk-new exits (not the way in). Returns the row, its
    // rule and why; with no verdict cells on the rows, the shortest way to new ground as before.
    int WalkNewPick(IList<GatherRow> rows, List<int> cands, GatherFacts f, GatherScriptParams P, out string rule, out string why)
    {
        rule = "R6c-걸어서새곳"; why = "";
        if (cands.Count == 0) return -1;
        bool cells = false; foreach (int i in cands) if (rows[i].HasFrontier) { cells = true; break; }
        if (!P.HeadKeep || !cells)
        {
            int w = -1; foreach (int i in cands) if (w < 0 || rows[i].Path < rows[w].Path) w = i;   // the shortest way to new ground
            return w;
        }
        float now = f.Now;
        // ---- a head held: arrived, too old, still offered?
        if (_headOn && Tiles(f.X, f.Y, _headX, _headY) <= P.HeadArriveTiles) DropHead($"갈래 끝({_headX:F0},{_headY:F0})에 닿음", now, false, P);
        if (_headOn && now - _headAt > P.HeadMaxSeconds) DropHead($"갈래({_headX:F0},{_headY:F0})를 {now - _headAt:F0}초 따라가도 못 닿음 — {P.HeadDropSeconds:F0}초 뺌", now, true, P);
        if (_headOn)
        {
            int m = -1; float md = float.MaxValue;
            foreach (int i in cands) { var r = rows[i]; if (!r.HasFrontier) continue; float d = Tiles(r.FX, r.FY, _headX, _headY); if (d < md) { md = d; m = i; } }
            if (m < 0 || md > P.HeadMatchTiles)
            {
                // 실기 11판 B3 1차: let go, and given up when the same ground was let go so within HeadAgainSeconds (LetGoOrGiveUp)
                LetGoOrGiveUp($"갈래({_headX:F0},{_headY:F0})로 가는 출구가 더 없음", now, P);
            }
            else
            {
                // the head follows its new ground as cells are seen
                // 실기 11판 (impl-1-review 고치면 좋음 4; B2r #212 (-6,48)→(-11,51), B3 1차 #335 (-22,-51)→(-23,-55)): ToHeadOut and
                // HeadWalk were measured to where the head was — when it moved more than HeadArriveTiles this look, no exit on the
                // way is not given up for at once: the head is let go plainly and counted like a 'not offered' let-go, so the same
                // ground let go again within HeadAgainSeconds is given up (impl-2-review 고치면 좋음 1: two spaces whose exits tell
                // the same ground 3+ cells apart move the head every look — skipping OnWay each time brought the 10판 B3 to-and-fro
                // back; skipping it only every other look depends on which space comes first)
                bool moved = Tiles(rows[m].FX, rows[m].FY, _headX, _headY) > P.HeadArriveTiles;
                _headX = rows[m].FX; _headY = rows[m].FY;
                // 실기 10판 B3 (seg-on-gs1-b3-try2.log 1120.6~1128.7): only an exit on the way counts (OnWay). In space 500 the exit
                // that goes on (south) was not usable and the corridor back into 164 read '3 + 23' — its 23 walked back through
                // 500 itself — so it was taken, and in 164 the way into 500 was the shortest again: 18 crossings in 6 s. No exit
                // on the way: the head is blocked, given up like a failed run's (its ground is not set out for again at once).
                int best = -1; float bc = float.MaxValue;
                foreach (int i in cands) { if (!OnWay(rows[i], f, P)) continue; float c = ViaHead(rows[i]); if (c < bc) { bc = c; best = i; } }
                if (best < 0 && moved)
                    LetGoOrGiveUp($"갈래({_headX:F0},{_headY:F0})로 이어 가는 출구가 이번 판단에 안 보임 — 갈래 끝이 {md:F0}칸 옮겨 가 옛 자리로 잰 값", now, P);
                else if (best < 0)
                {
                    int back = -1; foreach (int i in cands) if (back < 0 || ViaHead(rows[i]) < ViaHead(rows[back])) back = i;
                    var b = rows[back];
                    DropHead($"갈래({_headX:F0},{_headY:F0})로 이어 가는 출구가 빠졌거나 없음 — 남은 출구는 이 공간을 되돌아 지나야 닿음(출구 {b.X:F0},{b.Y:F0}: {GateSteps(b):F0} + {(b.ToHeadOut >= 0 ? b.ToHeadOut + "칸" : "길 없음")}, 몸에서 바로 {f.HeadWalk}칸) — {P.HeadDropSeconds:F0}초 뺌", now, true, P);
                }
                else
                {
                    // 검수 1-3 (탐침 d: a head that only went to and fro between two cells of the unseen edge was never "too long"):
                    // the clock starts again only when the body really gets on toward the head — the way left is shorter by more
                    // than a tile than the best so far, or the body went HeadArriveTiles along the head's direction since the
                    // clock last started (following new ground that recedes as it is walked to)
                    float hx = _headX - _refX, hy = _headY - _refY, hl = (float)Math.Sqrt(hx * hx + hy * hy);
                    float along = hl > 0.01f ? ((f.X - _refX) * hx + (f.Y - _refY) * hy) / hl : 0f;
                    if (bc < _bestLeft - 1f || along >= P.HeadArriveTiles) { _headAt = now; _refX = f.X; _refY = f.Y; }
                    _bestLeft = Math.Min(_bestLeft, bc);
                    _headTurns++;
                    rule = "R6c-갈래유지";
                    why = $"정한 갈래 끝({_headX:F0},{_headY:F0}, {now - _headAt:F0}초 전 정함)으로 가는 길이 가장 짧은 출구(출구까지 {GateSteps(rows[best]):F0} + 갈래 끝까지 {(rows[best].ToHeadOut >= 0 || rows[best].ToHead >= 0 ? HeadSteps(rows[best]).ToString("F0") : $"직선 {Tiles(rows[best].X, rows[best].Y, _headX, _headY):F0}")}칸) — 다른 출구가 조금 가까워 보여도 바꾸지 않음";
                    return best;
                }
            }
        }
        // ---- no head: score the walk-new exits
        float rx = 0f, ry = 0f; bool res = false; float rd = float.MaxValue;
        foreach (var r in rows)
        {
            if (!r.Progress || !r.Remembered || !r.HasPos) continue;
            // 검수 1-5: a target behind / on an explosive wall, or left out for a tool-short wall, does not pull the exploration
            if (r.Explosive || _excl.TryGetValue(r.ExKey ?? "", out var ex) && ex.until > now && HardFail(ex.why)) continue;
            float d = Tiles(f.X, f.Y, r.X, r.Y); if (d < rd) { rd = d; rx = r.X; ry = r.Y; res = true; }
        }
        // 검수 1-4 (탐침 c: the exit followed twice in a row got "+ 방금 나온 출구" once the head was let go): the exit before the
        // last pick is the latest exit picked that is not the last one — the one being followed is never it; within BackSeconds,
        // at most LoopWindowSeconds (the pick record's own window)
        string twoAgo = null;
        if (_loop.Count >= 2)
        {
            string last = _loop[_loop.Count - 1].k;
            for (int j = _loop.Count - 2; j >= 0; j--)
                if (_loop[j].k != last) { if (now - _loop[j].t <= Math.Min(P.BackSeconds, P.LoopWindowSeconds)) twoAgo = _loop[j].k; break; }
        }
        int pick = -1; float ps = float.MaxValue; string pwhy = "";
        foreach (int i in cands)
        {
            var r = rows[i];
            float s = r.Path, vis = 0f, dir = 0f, toRes = 0f, back = 0f, gave = 0f;
            if (r.Visits > 0) vis = P.VisitTiles * r.Visits;
            if (r.HasFrontier)
            {
                float fx = r.FX - f.X, fy = r.FY - f.Y;
                if (_hasLastDir) dir = P.DirTiles * Math.Max(0f, Cos(fx, fy, _lastDx, _lastDy));
                if (res) toRes = P.ResTiles * Math.Max(0f, Cos(fx, fy, rx - f.X, ry - f.Y));
                if (GaveUpNear(r.FX, r.FY, now, P)) gave = P.GiveUpTiles;
            }
            if (twoAgo != null && r.ExKey == twoAgo) back = P.BackTiles;
            s += vis - dir - toRes + back + gave;
            if (s < ps)
            {
                ps = s; pick = i;
                pwhy = $"새 곳까지 {r.Path}칸{(vis > 0 ? $" + 다녀간 {r.Visits}번 {vis:F0}" : "")}{(dir > 0 ? $" − 가던 방향 {dir:F0}" : "")}{(toRes > 0 ? $" − 기억한 목표 대상 쪽 {toRes:F0}" : "")}{(back > 0 ? $" + 방금 나온 출구 {back:F0}" : "")}{(gave > 0 ? " + 포기한 갈래 근처" : "")} = 점수 {s:F0}";
            }
        }
        var pr = rows[pick]; string before = _dropNote; _dropNote = "";
        // 검수 1-2 (탐침 a·b: every exit led to the ground just given up, and the pick set it as the head again at once): the
        // exit is walked (it is the only way on foot), but no head is set at a given-up ground
        bool gaveUpPick = pr.HasFrontier && GaveUpNear(pr.FX, pr.FY, now, P);
        if (pr.HasFrontier && !gaveUpPick) SetHead(pr, now, f);
        why = $"출구 {cands.Count}개 가운데 점수가 가장 낮은 것({pwhy}){(gaveUpPick ? " — 포기한 갈래 끝 근처로만 이어져 갈래로 정하지 않음" : pr.HasFrontier ? $" — 갈래 끝({pr.FX:F0},{pr.FY:F0})으로 정하고 닿을 때까지 유지" : "")}{(before != "" ? $" [앞 갈래: {before}]" : "")}";
        return pick;
    }
}

// ======== Core/AIGatherMix.cs
// AIGatherMix — the third edition of the gather step, "제한판" (2026-11-11; user decision: "기존판 상태에서 선택지 제한하고 코드로
// 제한하고 … 할 일이 명확한건 코드가 실행시키고", "목표가 정해지면 그걸 위한 행동+부가목표를 위한 행동을 제외한 선택지가 없어지는거지",
// "헛도는 부분은 선택지 제한과 코드로 강제하고, 규칙 설정이 난해하거나 어려운 부분은 판단모델이 맡는다"). Unity-free (core-tests GM).
//
// It runs inside the gather script's look (GatherScriptState.Pick1 calls MixPick where the script would keep / choose a
// target); GatherScriptState.Mix is null in the script edition, so nothing here runs there.
//   1. the script's rules that come before choosing stay code: danger → retreat, eating (with its gaps), the full bag,
//      the place of a fight just over, the failure / wander / dead-end memory (those choices are out until their time is up);
//   2. the limit — of the built choices only these stay:
//        target   the goal's targets (visible, remembered, the gather to take up again)
//        prep     a step the build marked as the goal's that is not a target (the better pick …; a list entry or a walk
//                 only when the build marked it as the goal's step)
//        explore  only while no target stays: walking exits to new ground, digs to new ground, the dig out; known exits
//                 only when there is no new ground (and not more often than the script walks them)
//        extra    gathering / picking up an item of an unfilled secondary goal
//        replan   the request upward
//      everything else is taken out (following, waiting, opening lists, unrelated gathering and moving, "continue" of
//      something that is not the goal's work, eating / retreating — code does those);
//   3. clear → code: one choice left, or only targets, or one exploration branch, or only secondary-goal targets — the
//      script's rules pick, no model call. Otherwise the limited list goes to the decision model:
//        the goal's work beside a secondary goal's · targets beside a preparation step · a preparation step beside
//        exploring · several preparation steps · several exploration branches · the goal's work beside the request upward
//        once the self-recovery stepped (the script could not just go on) · no goal work, a secondary goal's beside the
//        request upward.
//   4. what the model picked is committed like a script pick (MixCommit), so its end, its stalls and its wanders go into
//      the same memory.
// An empty limited list falls through to the script's next stage (self-recovery → the request upward).

public sealed class GatherMixState
{
    public const string ClsTarget = "target", ClsPrep = "prep", ClsExplore = "explore", ClsExtra = "extra", ClsReplan = "replan", ClsContinue = "continue";
    // ---- what the brain says before a look (aligned with the rows; null: none)
    public bool[] Extra;        // a gather / pickup of an unfilled secondary goal's item (not the goal's own target)
    public bool[] Prep;         // the build marked the choice as the goal's step though the script does not take it as one (a walk to a chest, a list entry)
    public bool RulesOnly;      // this look is the script's (no key, the last call failed, the cost cap, a partial build)
    // ---- what the look found
    public bool Limited;        // the limit was made this look (false: an earlier rule decided — danger, eating, the full bag, what runs)
    public bool ToModel;        // the limited list goes to the decision model (the pick has no row)
    public readonly List<int> Kept = new List<int>();   // rows that stay, in the build's order
    public string[] Class;      // per row: its class when it stays, null when it was taken out
    public int Removed;
    public readonly SortedDictionary<string, int> RemovedBy = new SortedDictionary<string, int>(StringComparer.Ordinal);
    public string Why = "";     // why the model is asked / why the case is clear
    // ---- counts of a live comparison
    public int CodePicks, ModelAsks, ModelAnswers, ModelFails, ModelReplans, RuleFallbacks;
    public readonly SortedDictionary<string, int> RemovedTotal = new SortedDictionary<string, int>(StringComparer.Ordinal);
    // ---- memory
    internal string AskSig = "";                       // what a running exploration was last asked about (not asked again for the same)
    internal string RepKey = ""; internal int RepN, RepGoal; internal float RepX, RepY;

    internal void Begin(int n)
    {
        Limited = false; ToModel = false; Kept.Clear(); Class = new string[n]; Removed = 0; RemovedBy.Clear(); Why = "";
    }
    internal void Drop(string why)
    {
        Removed++;
        RemovedBy[why] = RemovedBy.TryGetValue(why, out int a) ? a + 1 : 1;
        RemovedTotal[why] = RemovedTotal.TryGetValue(why, out int b) ? b + 1 : 1;
    }
    public string RemovedText()
    {
        var l = new List<string>();
        foreach (var kv in RemovedBy) l.Add(kv.Key + " " + kv.Value);
        return string.Join(", ", l);
    }
    public string StatsText(float standingSeconds, float wastedSeconds, int upperByCode)
    {
        var l = new List<string>();
        foreach (var kv in RemovedTotal) l.Add(kv.Key + " " + kv.Value);
        return $"code picks {CodePicks}, model calls {ModelAnswers + ModelFails} (answers {ModelAnswers}, failed {ModelFails}; looks handed to the model {ModelAsks}, looks by the script's rules instead {RuleFallbacks}), standing {standingSeconds:F1}s, wasted(no progress) {wastedSeconds:F1}s, "
            + $"upper replans {upperByCode + ModelReplans} (code {upperByCode}, model {ModelReplans}) — taken out so far [{string.Join(", ", l)}]";
    }
}

public sealed partial class GatherScriptState
{
    public const string CatMix = "mix";      // a pick of the limited edition that is neither a goal target nor an exploration (a secondary goal's target, a list entry, a walk): its end is not judged by the goal's count
    public GatherMixState Mix;               // null: the script edition (nothing of the limit runs)

    static readonly HashSet<string> MixCombat = new HashSet<string>(StringComparer.Ordinal) { "attack", "attacknow", "hit", "approach", "hold", "step", "combo", "doorclose" };
    static bool MixNav(string k) => k == "expedition_nav" || k == "life_nav" || k == "inventory_menu";

    // Called from Pick1 after danger / eating / the full bag and before the script keeps or chooses. null: the script's
    // rules go on (a clear case, an empty list, RulesOnly); otherwise the pick — a row taken by code, or none with
    // Mix.ToModel (the rows in Mix.Kept go to the model).
    GatherPick MixPick(IList<GatherRow> rows, GatherFacts f, GatherScriptParams P, GatherPick pick, Func<GatherRow, bool> usable,
        Func<int, string, string, string, string, GatherPick> take, int cont, bool own, bool targetsOk, string stepNote)
    {
        var m = Mix; float now = f.Now;
        m.Begin(rows.Count);
        if (m.RulesOnly) { m.RuleFallbacks++; return null; }
        if (own && CommitCat == CatTarget) return null;                                        // the script's "keep the gather that runs"
        if (own && CommitCat == CatMix) return take(cont, "M-하던일계속", $"코드나 판단모델이 고른 일({CommitKey})을 이어 감", null, CommitTier);
        bool asks = false;
        foreach (var r in rows) if (r.Kind == "travel_turn" && usable(r) && r.ExKey != CommitKey) { asks = true; break; }
        bool ownExplore = own && CommitCat == CatExplore && !asks;
        if (ownExplore && now - CommitAt < P.MinHoldSeconds) return null;                      // the script's minimum hold

        // ---- the limit
        m.Limited = true;
        bool running = !string.IsNullOrEmpty(f.RunningKey);
        var targets = new List<int>(); var preps = new List<int>(); var extras = new List<int>();
        var walkNew = new List<int>(); var known = new List<int>(); var digNew = new List<int>(); var digOut = new List<int>();
        int entrance = -1, replan = -1;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i]; string k = r.Kind ?? "";
            bool extra = m.Extra != null && i < m.Extra.Length && m.Extra[i], prep = m.Prep != null && i < m.Prep.Length && m.Prep[i];
            if (k == "request_plan") { if (replan < 0) replan = i; else m.Drop("제어"); continue; }
            if (k == "continue") continue;                                                     // settled below (kept only as the goal's own running work)
            if (k == "wait") { m.Drop("기다리기"); continue; }
            if (k == "eat" || k == "retreat" || k == "away") { m.Drop("먹기·물러남(코드가 맡음)"); continue; }
            if (k == "follow") { m.Drop("따라가기"); continue; }
            if (k == "stop_action" || k == "finish_goal") { m.Drop("제어"); continue; }
            if (MixCombat.Contains(k)) { m.Drop("전투 행동"); continue; }
            if (MixNav(k) && !prep) { m.Drop("목록 열기"); continue; }
            bool isExit = k == "explore" || k == "travel_turn";
            bool isDig = k == "dig" && (r.DigMark != 0 || r.DigOut);
            bool isTarget = r.Progress && !isExit && !isDig && r.ExitMark == 0 && (k == "expedition_resume" || TargetKind(k));
            bool isPrep = !isTarget && !isExit && !isDig && (prep || r.Progress && !NotStep.Contains(k));
            if (!(isTarget || isPrep || extra || isExit || isDig)) { m.Drop("목표와 무관"); continue; }
            if (!usable(r))
            {
                if (r.Explosive) m.Drop("폭발성 벽");   // 사용자 플레이 2: never in the model's list either
                else if (_excl.TryGetValue(r.ExKey ?? "", out var ex) && now < ex.until) { int c = ex.why.IndexOf(':'); m.Drop("기억: " + (c > 0 ? ex.why.Substring(0, c) : ex.why)); }
                else m.Drop("지금 하는 것");
                continue;
            }
            if (isTarget) { if (targetsOk) targets.Add(i); else m.Drop("대상 쉼(잇달아 실패)"); }
            else if (isExit)
            {
                if (asks && k != "travel_turn") m.Drop("출구를 묻는 중이라 새 출발은 뺌");
                else if (r.Entrance) { if (entrance < 0) entrance = i; else m.Drop("들어온 길"); }
                else if (r.ExitMark == AIExploreJudge.ExitNew) walkNew.Add(i);
                else known.Add(i);
            }
            else if (isDig) { if (r.DigMark == AIExploreJudge.DigNew) digNew.Add(i); else digOut.Add(i); }
            else if (extra) extras.Add(i);
            else preps.Add(i);
        }
        // exploring is the goal's work only while no target stays; with new ground a known exit is not a branch
        var explore = new List<int>();
        if (targets.Count > 0 || ownExplore)
        {
            string why = targets.Count > 0 ? "목표 대상이 있어 탐험은 뺌" : "하던 탐험이 있어 다른 출구는 뺌";
            for (int n = walkNew.Count + known.Count + digNew.Count + digOut.Count + (entrance >= 0 ? 1 : 0); n > 0; n--) m.Drop(why);
        }
        else
        {
            bool anyNew = walkNew.Count > 0 || digNew.Count > 0;
            explore.AddRange(walkNew); explore.AddRange(digNew); explore.AddRange(digOut);
            if (anyNew) foreach (int _ in known) m.Drop("가 본 출구(새 곳이 있음)");
            else if (KnownExitPicks >= P.KnownExitTries) foreach (int _ in known) m.Drop("가 본 출구(이미 여러 번 다녀옴)");
            else explore.AddRange(known);
            if (entrance >= 0) { if (explore.Count == 0 && KnownExitPicks < P.KnownExitTries) explore.Add(entrance); else m.Drop("들어온 길"); }
        }
        foreach (int i in targets) m.Class[i] = GatherMixState.ClsTarget;
        foreach (int i in preps) m.Class[i] = GatherMixState.ClsPrep;
        foreach (int i in extras) m.Class[i] = GatherMixState.ClsExtra;
        foreach (int i in explore) m.Class[i] = GatherMixState.ClsExplore;
        if (replan >= 0) m.Class[replan] = GatherMixState.ClsReplan;
        int g = targets.Count + preps.Count + explore.Count, e = extras.Count;

        GatherPick ToModel(string why, bool keepContinue)
        {
            if (keepContinue && cont >= 0) m.Class[cont] = GatherMixState.ClsContinue;
            else if (cont >= 0) m.Drop("하던 것 계속(목표 일 아님)");
            for (int i = 0; i < rows.Count; i++) if (m.Class[i] != null) m.Kept.Add(i);
            m.ToModel = true; m.Why = why; m.ModelAsks++;
            pick.Index = -1; pick.Rule = "M-판단모델에보냄"; pick.Why = why + stepNote; pick.Tier = "";
            Count(pick.Rule);
            return pick;
        }
        GatherPick Code(string why)
        {
            if (cont >= 0) m.Drop("하던 것 계속(목표 일 아님)");
            for (int i = 0; i < rows.Count; i++) if (m.Class[i] != null) m.Kept.Add(i);
            m.Why = why;
            return null;
        }

        // ---- an exploration of its own runs and no target showed: it goes on (the script's rule), unless something else of
        // the goal's or a secondary goal's came into the list that it was not yet asked about
        if (ownExplore && targets.Count == 0)
        {
            var sig = new List<string>();
            foreach (int i in preps) sig.Add(rows[i].ExKey); foreach (int i in extras) sig.Add(rows[i].ExKey);
            sig.Sort(StringComparer.Ordinal);
            string s = string.Join("|", sig);
            if (s == "" || s == m.AskSig) { if (s == "") m.AskSig = ""; m.Class[cont] = GatherMixState.ClsContinue; m.Kept.Add(cont); m.Why = s == "" ? "하던 탐험뿐" : "하던 탐험을 이어 감(같은 것을 이미 물어봄)"; return null; }
            m.AskSig = s;
            return ToModel(e > 0 ? "하던 탐험과 부가 목표 일이 함께 있음" : "하던 탐험과 목표 준비 행동이 함께 있음", true);
        }
        m.AskSig = "";

        if (g + e == 0) { if (cont >= 0) m.Drop("하던 것 계속(목표 일 아님)"); if (replan >= 0) m.Kept.Add(replan); m.Why = "제한 뒤 할 일이 없음 — 채집판의 다음 단계(자체 복구 → 위쪽 요청)"; return null; }
        string ask = null;
        if (g > 0 && e > 0) ask = "목표 일과 부가 목표 일이 함께 있음";
        else if (targets.Count > 0 && preps.Count > 0) ask = "목표 대상과 목표 준비 행동이 함께 있음";
        else if (preps.Count > 0 && explore.Count > 0) ask = "목표 준비 행동과 탐험이 함께 있음";
        else if (preps.Count > 1) ask = "목표 준비 행동이 여럿";
        else if (explore.Count > 1) ask = $"탐험 갈래가 여럿({explore.Count})";
        else if (g == 0 && replan >= 0) ask = "목표 일은 없고 부가 목표 일과 위쪽 재계획 요청 사이";
        else if (replan >= 0 && StallSteps > 0) ask = $"목표 일과 위쪽 재계획 요청 사이(자체 복구 {StallSteps}단계째)";
        if (ask != null) return ToModel(ask, false);

        // ---- clear: code
        if (targets.Count > 0) return Code($"목표 대상만 {targets.Count}개");                   // the script's R6a / R6b / resume
        if (explore.Count == 1) return Code("탐험 갈래가 하나뿐");                              // the script's R6c~R6f
        int one = preps.Count == 1 ? preps[0] : -1; string rule = "M-목표준비", cwhy = "목표를 위한 준비 행동이 하나뿐", cat = CatMix, tier = "prep";
        if (one >= 0 && rows[one].Progress && !NotStep.Contains(rows[one].Kind)) return Code(cwhy);   // the script's R6p
        if (one < 0)
        {
            foreach (int i in extras) if (one < 0 || rows[i].Dist < rows[one].Dist) one = i;
            rule = "M-부가목표"; cwhy = $"목표 일은 없고 부가 목표 대상만 {extras.Count}개 — 가장 가까운 것"; tier = "extra";
        }
        Code(cwhy);
        if (MixRepeat(rows[one].ExKey, now, f.X, f.Y, f.GoalCount, P)) { m.Class[one] = null; m.Kept.Remove(one); m.Drop("기억: 같은 것을 되풀이 고름"); return null; }
        return take(one, rule, cwhy, cat, tier);
    }

    // The same choice (not an exit: those have the script's own repeat and wander rules) taken RepeatPicks times in a row
    // while the body stays within RepeatTiles and nothing was gained: left out like a choice without progress.
    bool MixRepeat(string exKey, float now, float x, float y, int goalCount, GatherScriptParams P)
    {
        var m = Mix; if (m == null || string.IsNullOrEmpty(exKey)) return false;
        if (exKey == m.RepKey && goalCount <= m.RepGoal && Math.Max(Math.Abs(x - m.RepX), Math.Abs(y - m.RepY)) <= P.RepeatTiles) m.RepN++;
        else { m.RepKey = exKey; m.RepN = 1; m.RepX = x; m.RepY = y; }
        m.RepGoal = goalCount;
        if (m.RepN <= P.RepeatPicks) return false;
        Exclude(exKey, now + P.StallExcludeSeconds, "같은 것을 되풀이 고름");
        StallSteps++; LastStepAt = now;
        if (exKey == CommitKey) ClearCommit();
        m.RepKey = ""; m.RepN = 0;
        return true;
    }

    // What the decision model picked of the limited list, committed like a script pick: its end (NoteEnd), the stall
    // clock, the exit repeat and wander windows read it from here on. cls: the row's class in Mix.Class.
    public void MixCommit(GatherRow r, string cls, float now, float x, float y, int goalCount, string runningKey, GatherScriptParams P)
    {
        var m = Mix; if (m == null) return;
        m.ModelAnswers++;
        LastDecisionAt = now;
        if (cls == GatherMixState.ClsReplan) { m.ModelReplans++; LastReplanAt = now; Replans++; return; }
        if (r == null || cls == null || cls == GatherMixState.ClsContinue) return;
        string cat = cls == GatherMixState.ClsTarget ? CatTarget : cls == GatherMixState.ClsExplore ? CatExplore : cls == GatherMixState.ClsPrep && r.Progress && !NotStep.Contains(r.Kind) ? CatTarget : CatMix;
        string tier = cls == GatherMixState.ClsTarget ? (r.Remembered ? "remembered" : "visible") : cls == GatherMixState.ClsPrep ? "prep" : cls == GatherMixState.ClsExtra ? "extra"
            : r.Kind == "dig" ? (r.DigMark == AIExploreJudge.DigNew ? "dig-new" : "dig-out") : r.ExitMark == AIExploreJudge.ExitNew && !r.Entrance ? "walk-new" : "known-exit";
        bool same = r.ExKey == CommitKey;
        if (!same && !(cat == CatExplore && _loop.Exists(e => e.k == r.ExKey))) { if (_has && now - _progressAt > P.WasteFloorSeconds) WastedSeconds += now - _progressAt; _progressAt = now; _ax = x; _ay = y; }
        if (cat == CatExplore)
        {
            _loop.Add((now, r.ExKey, x, y));
            if (r.ExKey == _repKey && Math.Max(Math.Abs(x - _repX), Math.Abs(y - _repY)) <= P.RepeatTiles) _repN++;
            else { _repKey = r.ExKey; _repN = 1; _repX = x; _repY = y; }
            if (tier == "known-exit") KnownExitPicks++;
            m.RepKey = ""; m.RepN = 0;
        }
        else
        {
            _repKey = ""; _repN = 0;
            if (MixRepeat(r.ExKey, now, x, y, goalCount, P)) return;      // left out: what the model started is not held (the next look picks again without it)
        }
        CommitKey = r.ExKey; CommitCat = cat; CommitTier = tier; if (!same) CommitAt = now; _commitGoal = goalCount;
        CommitRunKey = r.Kind == "travel_turn" ? (runningKey ?? "") : r.Key;
    }
    // The model call of the limited list brought no answer: the next look is the script's (the brain sets Mix.RulesOnly).
    public void MixFailed() { if (Mix != null) Mix.ModelFails++; }
}

}
