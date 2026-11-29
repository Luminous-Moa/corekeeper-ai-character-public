// StepScriptDiff (실행층 정비 ① 커밋 1, 설계 6장 "채집이 안 바뀌는지 확인" 2): the gather script as it was before the common frame
// (Core/AIGatherScript.cs at 13141d36 = the branch end before commit 1), kept here only for the differential check SSD.
// Changes against that file: wrapped in namespace OldGather; the two lines of the limited edition (Mix?.Begin, MixPick) left
// out (Mix is null in the script edition; SSD skips any state whose Mix is set). Never edit this copy.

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
using System;
using System.Collections.Generic;
using System.Text;

namespace OldGather
{

    // Every threshold, hold time and try count in one place. For(memberId) is where a character gets its own later; now
    // every character has Default.
    public sealed class GatherScriptParams
    {
        // R1 (w4 hpFleeAbs 30 of about 100 → 30 %): retreat starts at this share of health, the careful state ends at FleeHpEnd
        public float FleeHpStart = 0.30f, FleeHpEnd = 0.50f;
        public float DangerTiles = 8f;                 // = the brain's combat range: an enemy this near counts for R1 / R3
        public float RetreatHoldSeconds = 3f;          // a started retreat is kept at least this long
        // 검수 1-3: once a retreat started the enemy counts as near until DangerEndTiles (start 8, stop 12), and while the danger
        // state lasts a choice within DangerTiles of an enemy is left out for AvoidSeconds (so the body does not walk back to it)
        public float DangerEndTiles = 12f, AvoidSeconds = 60f;
        public float HealEatGapSeconds = 8f;           // 검수 1-4: after a healing food the next one waits this long (the healing comes in over time)
        // R3: the frame's StepHealRule (체력 먹기 2026-11-25; before: from this share of health until 60 %)
        public float EatHpStart = 0.30f;
        public float EatFitShare = 0.85f, HotWaitSeconds = 0f;   // 체력 먹기 2026-11-25: the frame's R3 changed on purpose (StepHealRule) — this copy follows it
        // R4: below 25 the game lowers max health and damage (AIFood.Meaning); w4 used 15 — 25 keeps out of that band.
        // Eating goes on until HungerEatEnd so one bite at 24 is not followed by the next bite a moment later.
        // 실기 1 (D2: four mushrooms 1.6 s apart, then a healing eat): out of the band is enough (stop 30), any two eats are
        // EatGapSeconds apart, and a food that heals starts the healing gap whichever rule ate it
        public int HungerEatStart = 25, HungerEatEnd = 30;
        public float EatGapSeconds = 3f;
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
        public float MinHoldSeconds = 2f;              // any started action is kept this long (danger and eating aside)
        public float SimilarTiles = 3f;                // targets within this of the nearest are "about as good"
        public float GroupWeight = 2f;                 // a group of the same kind weighs this much against a single target
        public float FailExcludeSeconds = 45f;         // a failed choice is left out this long (the brain's own failure memory: 30 s after two)
        public float StallExcludeSeconds = 60f;        // a choice that brought no progress
        public float DoneExcludeSeconds = 45f;         // a choice that ended "done" without a gain is not taken again at once
        public int MaxTargetTries = 3;                 // failed targets in a row before the targets rest
        public float TargetCoolSeconds = 20f;
        public float StallSeconds = 30f;               // no goal item, no new cell, no MoveTiles of movement for this long
        public float StallStepGapSeconds = 10f;        // at most one self-recovery step per this
        public float MoveTiles = 12f;                  // = AINoProgress.BoxTiles
        public int MaxSelfSteps = 3;                   // other target → other exit → dig; after these the upper LLM is asked
        public int KnownExitTries = 3;                 // walks back into known ground without anything new
        public float ReplanGapSeconds = 120f;          // = AINoProgress.ReportGapSeconds (the upper LLM's own periodic look is every 120 s)
        public float GlobalStallSeconds = 150f;        // neither a goal item nor a new cell for this long, whatever was tried: self-recovery counts as used up (5 x StallSeconds: the three steps come first)
        public float AwaySeconds = 15f;                // no script decision for this long: the script was not in charge (a fight) — the clocks start over
        public float WasteFloorSeconds = 10f;          // a stretch without progress longer than this is counted as wasted time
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

        public static readonly GatherScriptParams Default = new GatherScriptParams();
        public static GatherScriptParams For(string memberId) => Default;
    }

    public sealed class GatherRow
    {
        public string Kind = "", Key = "", ExKey = "";
        public bool Progress, Remembered, ComesByItself, Heal, DigOut;
        public int HealHp; public bool HealsOverTime;   // 체력 먹기 2026-11-25 (the frame's StepRow)
        public int HungerAdd = -1; public int EffectSeconds = -1, EffectSum; public bool Hurts, Medicine;   // 배고픔 먹기 순서 2026-11-25 · 검수 고침 (the frame's StepRow)
        public int ExitMark, DigMark;      // AIExploreJudge.ExitNew / ExitKnown, DigNew / DigOut (0: not such a choice)
        public float Dist;
        public int Group = 1;              // targets a gather group covers
        public float EnemyDist = -1f;      // from the choice's place to the nearest enemy in view (-1 none)
        public bool DeadEnd;               // a walking exit whose own record says it ends in a dead end
        public bool Entrance;              // a walking exit that is the way the run came in (never "new ground": going through it turns the run round)
        public float FightDist = -1f;      // from the choice's place to where a fight just ended (-1: no fight in the last seconds)
        public bool OneHitEnemy;           // an enemy kind that downed the character in one hit is within DangerTiles of the choice's place
        public int Path;                   // a walking exit to new ground: steps from here to that ground through it
        // 채집 동선: where the target is (HasPos) and what its planned way costs — Walk: tiles of the route the build planned
        // (-1: no plan, the straight distance is used), Walls: cells to break on it
        public float X, Y; public bool HasPos;
        public int Walk = -1, Walls;
        // 사용자 플레이 2 (쓰러짐 2·3: a dig to a visible copper ore whose way broke a WallNaturalExplosiveBlock, walked into it, down
        // 0.4 s later): the build's way to this dig / the wall of this mine breaks an explosive wall (its hazard fact) — never
        // picked, as the map verdict never offers such a dig to the exploration
        public bool Explosive;
    }

    public sealed class GatherFacts
    {
        public float Now, X, Y;
        public int Hp = 1, MaxHp = 1, Hunger = -1;
        public int HotPending; public float HotLeft;   // 체력 먹기 2026-11-25 (the frame's StepFacts)
        public float EnemyDist = -1f;      // the nearest enemy in view (-1 none)
        public bool OneHitNear;            // an enemy kind that downed this character in one hit is within DangerTiles
        public int GoalCount, SeenCells = -1;
        public string RunningKey = "";     // "" nothing runs
        public bool WatchStalled, WatchTravelLike, ReplanPending;
        public bool BagFull;               // the bag takes no more of the goal item (no empty slot, no stack of it)
    }

    public sealed class GatherPick
    {
        public int Index = -1;             // the row to take (-1: none — stand until the next look)
        public string Rule = "", Why = "", Tier = "";
        public bool Replan; public string ReplanReason = "";
        public int Similar; public uint Seed; public int Draw = -1;
        // what this look had (for the request upward and the tests); NVisible -1: an earlier rule decided before they were counted
        public int NVisible = -1, NRemembered, NKnown; public bool WalkNew, DigNew, Nothing; public string Notes = "";
        public int NExplosive;             // 사용자 플레이 2: goal targets of this look not picked for an explosive wall on their way / as their wall
    }

    public sealed partial class GatherScriptState
    {
        public const string CatTarget = "target", CatExplore = "explore", CatEat = "eat", CatRetreat = "retreat";
        public uint Seed { get; private set; }
        public int Draws { get; private set; }
        uint _rng;
        public bool Careful, Feeding, PreferDig, Fleeing;
        public float LastHealEatAt = -999f, LastEatAt = -999f; public int DoneNoGain; bool _sawGuard;
        string _repKey = ""; int _repN; float _repX, _repY; bool _away;
        readonly List<(float t, string k, float x, float y)> _loop = new List<(float, string, float, float)>();   // the exit picks of the last LoopWindowSeconds
        const string FightWhy = "방금 싸운 자리 근처";
        // 실기 3: the choices left out beside a fight just over (lifted when the danger state ends) and what left them out before
        readonly Dictionary<string, (float until, string why)> _fightOut = new Dictionary<string, (float, string)>(StringComparer.Ordinal);
        // the brain says the script is not in charge now (a fight, the switch off): the clocks start over at its next look
        public void Away() { _away = true; }
        public string CommitKey = "", CommitRunKey = "", CommitCat = "", CommitTier = "";
        public float CommitAt; int _commitGoal; string _doneKey, _doneCat = "";
        public int FailsInRow, StallSteps, KnownExitPicks;
        // 채집 동선: HeadKey — the remembered target a trip set out for (kept over a stop at a visible target on the way, until
        // it is reached, fails or is no longer offered); _tryKey / _tryN — ends without a gain of one target in a row
        public string HeadKey = ""; string _tryKey = ""; int _tryN;
        public int Detours, Retries;   // counts of a live comparison: stops on the way, targets taken again after an end without a gain
        int TriedAgain(string key) { if (key == _tryKey) _tryN++; else { _tryKey = key ?? ""; _tryN = 1; } return _tryN; }
        // a tool-short wall, or (사용자 플레이 2) a dig whose way at its start broke an explosive wall and was refused: not tried again at once
        static bool HardFail(string reason) => !string.IsNullOrEmpty(reason) && (reason.Contains("도구 부족") || reason.Contains(AIExploreJudge.ExplosiveStopText));
        public static float CostOf(GatherRow r, GatherScriptParams P) => (r.Walk >= 0 ? r.Walk : r.Dist) + r.Walls * P.WallTiles;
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
        public float SkipTargetsUntil, LastStepAt = -999f, LastReplanAt = -999f, LastDecisionAt = -999f;
        bool _has; float _progressAt, _gainAt, _ax, _ay; int _goal, _seen = -1;
        readonly Dictionary<string, (float until, string why)> _excl = new Dictionary<string, (float, string)>(StringComparer.Ordinal);
        // what a live comparison counts
        public int Decisions, Replans; public float WastedSeconds;
        public readonly SortedDictionary<string, int> ByRule = new SortedDictionary<string, int>(StringComparer.Ordinal);

        public GatherScriptState(uint seed) { Seed = seed == 0 ? 2463534242u : seed; _rng = Seed; }

        float Next01()
        {
            _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5; Draws++;
            return (_rng & 0xFFFFFF) / (float)0x1000000;
        }

        public static string ExKeyOf(string kind, string key, string item, int tx, int ty)
        {
            if (kind == "gather_group") return "group:" + item + "@" + tx + "," + ty;                 // the member list in its key changes as it is mined
            if (kind == "explore" || kind == "travel_turn") return "exit:" + tx + "," + ty;            // start / restart / turn through one gate
            return key ?? "";
        }

        public bool Excluded(string exKey, float now) => !string.IsNullOrEmpty(exKey) && _excl.TryGetValue(exKey, out var e) && now < e.until;
        public int ExcludedCount(float now) { int n = 0; foreach (var kv in _excl) if (now < kv.Value.until) n++; return n; }
        public string ExcludedText(float now, int max = 4)
        {
            var l = new List<string>();
            foreach (var kv in _excl) if (now < kv.Value.until && l.Count < max) l.Add($"{kv.Key}({kv.Value.why}, {kv.Value.until - now:F0}초 남음)");
            return string.Join(", ", l);
        }
        void Exclude(string exKey, float until, string why)
        {
            if (string.IsNullOrEmpty(exKey)) return;
            if (_excl.TryGetValue(exKey, out var e) && e.until > until) return;
            _excl[exKey] = (until, why ?? "");
            if (exKey == HeadKey) HeadKey = "";   // 채집 동선: a trip's target that is left out is no longer headed for
            if (_excl.Count > 256) { var gone = new List<string>(); foreach (var kv in _excl) if (kv.Value.until < until - 600f) gone.Add(kv.Key); foreach (var k in gone) _excl.Remove(k); }
        }
        // the brain could not start a pick (its target was gone when it was looked at again): not picked again for a moment
        public void Leave(string exKey, float seconds, string why, float now) { Exclude(exKey, now + seconds, why); if (exKey == CommitKey) ClearCommit(); }
        void ClearCommit() { CommitKey = ""; CommitRunKey = ""; CommitCat = ""; CommitTier = ""; }

        // A skill ended (the brain tells every end while the script's goal runs). status: 0 done, 1 failed, 2 cancelled.
        public void NoteEnd(string runKey, int status, string reason, float now, GatherScriptParams P)
        {
            if (string.IsNullOrEmpty(runKey) || runKey != CommitRunKey) return;
            string key = CommitKey, cat = CommitCat;
            ClearCommit();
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
            else if (status == 0 && (cat == CatTarget || cat == CatExplore)) { _doneKey = key; _doneCat = cat; }   // judged at the next look: a gain or not
        }
        static string Cut(string s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length <= n ? s : s.Substring(0, n);

        void Count(string rule) { Decisions++; ByRule[rule] = ByRule.TryGetValue(rule, out int n) ? n + 1 : 1; }

        static bool TargetKind(string k) => k == "gather_group" || k == "mine" || k == "break" || k == "root" || k == "pickup" || k == "dig";
        // choices that are never a "goal step of another kind": controls, lists, moves, fight, food
        static readonly HashSet<string> NotStep = new HashSet<string>(StringComparer.Ordinal) {
            "continue", "wait", "stop_action", "finish_goal", "request_plan", "expedition_nav", "life_nav", "inventory_menu", "travel_turn", "explore",
            "eat", "retreat", "away", "attack", "attacknow", "hit", "approach", "hold", "step", "combo", "follow", "doorclose" };

        public GatherPick Decide(IList<GatherRow> rows, GatherFacts f, GatherScriptParams P)
        {
            var pick = Pick1(rows, f, P, new GatherPick { Seed = Seed });
            float now = f.Now;
            // R5: upward only when the script cannot go on by itself — nothing to pick, or its self-recovery steps are used up
            // (also: nothing gained and nothing new seen for GlobalStallSeconds) — and at most once per ReplanGapSeconds
            bool usedUp = StallSteps > P.MaxSelfSteps;
            if ((pick.Nothing || usedUp) && !f.ReplanPending && now - LastReplanAt >= P.ReplanGapSeconds)
            {
                pick.Replan = true; LastReplanAt = now; Replans++;
                string had = pick.NVisible < 0 ? "" : $" 지금 보이는 목표 대상 {pick.NVisible}개, 기억한 대상 {pick.NRemembered}개, 걸어서 갈 새 곳 {(pick.WalkNew ? "있음" : "없음")}, 파서 갈 새 곳 {(pick.DigNew ? "있음" : "없음")}, 가 본 출구 {pick.NKnown}개(이미 {KnownExitPicks}번 다녀옴).";
                pick.ReplanReason = $"채집 스크립트가 스스로 풀지 못함: {(f.BagFull ? "가방이 가득 차 더 캘 수 없음" : pick.Nothing ? "지금 할 수 있는 채집·탐험이 없음" : $"목표 물건도 새로 본 칸도 없이 {now - _gainAt:F0}초")}.{had}"
                    + $" 스스로 바꿔 본 횟수 {StallSteps}(한도 {P.MaxSelfSteps}), 잠시 뺀 것 {ExcludedCount(now)}개{(ExcludedCount(now) > 0 ? ": " + ExcludedText(now) : "")}.{(now >= SkipTargetsUntil ? "" : " 대상은 잇달아 실패해 쉬는 중.")}{(pick.NExplosive > 0 ? $" 목표 대상 {pick.NExplosive}개는 가는 길이나 그 벽에 폭발성 벽이 있어 고르지 않음." : "")}{pick.Notes} 스크립트는 답을 기다리는 동안 {(pick.Index >= 0 ? "'" + pick.Rule + "'(으)로 계속 움직임" : "서 있음")}.";
            }
            return pick;
        }

        GatherPick Pick1(IList<GatherRow> rows, GatherFacts f, GatherScriptParams P, GatherPick pick)
        {
            float now = f.Now;
            // 실기 3 고칠 것 2 (제한판 B3 t=1741.4, ArgumentOutOfRangeException in GatherMixSend): the limit's per-look result starts
            // empty at every look — a look decided before the limit (danger, eating, the full bag) kept the last look's ToModel and
            // Kept (rows of a longer build), and the brain sent those rows instead of the code's pick
            // the script was away (a fight handled by the model, a switch flip): what it had started is not held, the clocks start over
            if (_has && (_away || now - LastDecisionAt > P.AwaySeconds) && f.RunningKey != CommitRunKey) { ClearCommit(); _has = false; }
            // 실기 2: the time outside the script is never its wasted time, also when what it started still runs
            if (_away) { _progressAt = now; _gainAt = now; _ax = f.X; _ay = f.Y; _loop.Clear(); }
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
            int boom = 0; foreach (var r in rows) if (r.Explosive) { boom++; if (r.Progress) pick.NExplosive++; }
            if (boom > 0) stepNote += $" [폭발성 벽을 부수는 길·벽이라 뺀 선택지 {boom}개]";
            bool Usable(GatherRow r) => !r.Explosive && !Excluded(r.ExKey, now) && !(running && r.Key == f.RunningKey);
            GatherPick Take(int i, string rule, string why, string cat, string tier)
            {
                pick.Index = i; pick.Rule = rule; pick.Why = why + stepNote; pick.Tier = tier;
                if (cat != null)
                {
                    var r = rows[i];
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
                }
                Count(rule);
                return pick;
            }

            // ---- R1 danger (the enemy's distance has a start and a stop too: near from DangerTiles, until DangerEndTiles once fleeing)
            bool enemyNear = f.EnemyDist >= 0f && f.EnemyDist <= (Fleeing ? P.DangerEndTiles : P.DangerTiles);
            bool danger = enemyNear && (Careful || f.OneHitNear || Fleeing);
            if (!danger) Fleeing = false;
            string dangerWhy = f.OneHitNear ? $"한 번 맞으면 쓰러지는 적이 {f.EnemyDist:F1}칸" : $"체력 {f.Hp}/{f.MaxHp}(물러나기 시작 {P.FleeHpStart * 100:F0}%, 복귀 {P.FleeHpEnd * 100:F0}%)이고 적이 {f.EnemyDist:F1}칸";
            if (own && CommitCat == CatRetreat && (danger || now - CommitAt < P.RetreatHoldSeconds))
                return Take(cont, "R1-물러남유지", danger ? dangerWhy : $"물러나기 최소 유지 {P.RetreatHoldSeconds:F0}초", null, "");
            string noRetreat = "";
            if (danger)
            {
                int r = FindKind(rows, "retreat", Usable); if (r < 0) r = FindKind(rows, "away", Usable);
                if (r >= 0) { Fleeing = true; return Take(r, "R1-위급물러남", dangerWhy, CatRetreat, ""); }
                noRetreat = " 위급(" + dangerWhy + ")인데 물러날 선택지가 없음.";
            }

            // ---- R3 / R4 eating
            if (f.Hunger >= 0 && f.Hunger <= P.HungerEatStart) Feeding = true; else if (f.Hunger < 0 || f.Hunger >= P.HungerEatEnd) Feeding = false;
            if (own && CommitCat == CatEat) return Take(cont, "G-먹는중", "먹기를 끝까지", null, "");
            string noFood = "";
            // 체력 먹기 2026-11-25: the frame's R3 as it is now (StepHealRule — a change on purpose, followed here)
            if (!enemyNear && now - LastHealEatAt >= P.HealEatGapSeconds && now - LastEatAt >= P.EatGapSeconds)
            {
                var foods = new List<(int row, int heal, bool hot)>();
                for (int i = 0; i < rows.Count; i++) if (rows[i].Kind == "eat" && rows[i].Heal && !rows[i].Hurts && !rows[i].Medicine && Usable(rows[i])) foods.Add((i, rows[i].HealHp, rows[i].HealsOverTime));
                int k = StepHealRule.Pick(foods, f.Hp, f.MaxHp, hpFrac, f.HotPending, f.HotLeft, P.EatHpStart, P.EatFitShare, P.HotWaitSeconds, out string rule, out string why);
                if (k >= 0) { LastHealEatAt = now; LastEatAt = now; return Take(foods[k].row, rule, why + $", {P.DangerTiles:F0}칸 안 적 없음", CatEat, ""); }
                if (foods.Count == 0 && hpFrac <= P.EatHpStart) noFood += " 체력이 낮은데 회복 음식이 없음.";
            }
            if (Feeding && !danger && now - LastEatAt >= P.EatGapSeconds)
            {
                // 배고픔 먹기 순서 2026-11-25: the frame's R4 as it is now (StepFeedRule — a change on purpose, followed here)
                var feed = new List<(int row, bool heal, int healHp, int effSec, int effSum, int hunger)>();
                for (int i = 0; i < rows.Count; i++) if (rows[i].Kind == "eat" && rows[i].HungerAdd != 0 && !rows[i].Hurts && Usable(rows[i])) feed.Add((i, rows[i].Heal, rows[i].HealHp, rows[i].EffectSeconds, rows[i].EffectSum, rows[i].HungerAdd));
                int fk = StepFeedRule.Pick(feed), e = fk >= 0 ? feed[fk].row : -1;
                if (e >= 0 && rows[e].Heal && now - LastHealEatAt < P.HealEatGapSeconds) { }   // a food that heals was just eaten: its healing is waited for
                else if (e >= 0) { LastEatAt = now; if (rows[e].Heal) LastHealEatAt = now; return Take(e, "R4-배고파먹음", $"배고픔 {f.Hunger}/100(먹기 시작 {P.HungerEatStart} 이하, 그만 {P.HungerEatEnd} 이상), {StepFeedRule.Why(feed[fk])}", CatEat, ""); }
                else noFood += " 배고픈데 먹을 것이 없음.";
            }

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
            int walkNew = -1, digNew = -1, digOut = -1, entrance = -1; var known = new List<int>();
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
                    else if (r.ExitMark == AIExploreJudge.ExitNew) { if (walkNew < 0 || r.Path < rows[walkNew].Path) walkNew = i; }   // the shortest way to new ground
                    else known.Add(i);
                }
                else if (r.Kind == "dig" && r.DigMark == AIExploreJudge.DigNew) { if (digNew < 0) digNew = i; }
                else if (r.Kind == "dig" && (r.DigMark == AIExploreJudge.DigOut || r.DigOut)) { if (digOut < 0) digOut = i; }
            }
            if (known.Count == 0 && entrance >= 0) known.Add(entrance);
            pick.NVisible = visible.Count; pick.NRemembered = remembered.Count; pick.NKnown = known.Count; pick.WalkNew = walkNew >= 0; pick.DigNew = digNew >= 0; pick.Notes = noRetreat + noFood;
            string rest = targetsOk ? "캘 대상이 없어" : $"대상이 잇달아 실패해 {SkipTargetsUntil - now:F0}초 쉬는 동안";
            for (int pass = 0; pass < 2; pass++)
            {
                bool digFirst = PreferDig;
                if (pass == (digFirst ? 1 : 0) && walkNew >= 0) return Take(walkNew, "R6c-걸어서새곳", rest + " 걸어서 갈 새 곳으로", CatExplore, "walk-new");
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

        static int FindKind(IList<GatherRow> rows, string kind, Func<GatherRow, bool> ok)
        {
            for (int i = 0; i < rows.Count; i++) if (rows[i].Kind == kind && ok(rows[i])) return i;
            return -1;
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

        public string StatsText(float standingSeconds, int upperCalls)
        {
            var sb = new StringBuilder();
            foreach (var kv in ByRule) { if (sb.Length > 0) sb.Append(", "); sb.Append(kv.Key).Append(' ').Append(kv.Value); }
            return $"decisions {Decisions}, upper replans {upperCalls}, standing {standingSeconds:F1}s, wasted(no progress) {WastedSeconds:F1}s, self-recovery steps now {StallSteps}, left out now — rules [{sb}]";
        }
    }

}
