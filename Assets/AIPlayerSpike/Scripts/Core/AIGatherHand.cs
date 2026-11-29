// AIGatherHand — 채집 손 규칙 (handrule-design.md 개정 3, 2026-11-13; 사용자 결정 "손 규칙 넣자", "그냥 손 규칙으로 가자";
// 정답 기준 '사람다운 동선 우선'). Unity-free (core-tests GHR). Two questions the gather script answered with "always" before:
//   Q1  go on a trip to a remembered goal target now (R6b)?   — before: always, whatever it cost
//   Q2  take an ore outside the goal on the way (R6o)?         — before: never (the build did not even offer it)
// The rules are the values fitted on train in the yes / no test (W\2026-11-13-채집-celeris-시험: analyze.mjs, hybrid) plus
// the put-off line (3b) and the ore-count line. No decision model, no LLM: the script reads facts only.
//
// Q1 — while no trip is set (HeadKey none), the first line that holds decides:
//   1  pickDur ≥ 0 and pickDur < hits         → no for that target only; the next cheapest is looked at the same way
//      (pickDur: the pick the plan mines with + the spare picks a swap reaches — PickDurability, 채집결함고침 1)
//   bw baseWalls > 0                           → no for that target only, as line 1 (기지벽손 2026-11-15, 원정기지벽 방향 A:
//      the way breaks a base's own walls — GatherRow.BaseWalls / GatherWayFact.BaseWalls, AIBrain.BaseWalls.cs; -1 · 0: skipped);
//      every remembered target held by 1 · bw → no trip (bw: G-1 고침 3 — nothing said upward, no K3 end, unless line-1 targets are among them; trapped in a base: line bw is not read)
//   2  cost ≤ Q1NearCost (40)                  → yes
//   4  health < Q1Hp (35 %; back at Q1HpBack 50 %) → no (said upward after HandAskSeconds)
//   C  a step the upper side decided (K3)      → yes
//   3b put off ≥ Q1DeferYesSeconds (120 s) with no goal item since the put-off started or since the last one → yes
//   3  new ground on foot within Q1NewTiles (30) steps to its gate (no such ground: dug-to new ground + Q1DigExtra) → no
//   5  else                                    → yes
// while a trip is set: 1 → bw → 2 → 4 → else yes (3b and 3 are not looked at: a 'yes' holds until the trip ends).
// Q2 — bag (empty slots ≤ max(Q2Bag, goal items not in the bag yet)) → no; an enemy aiming at this character within
// Q2EnemyTiles → no; health < Q2Hp → no; extra tiles + Q2WallTiles × walls > Q2Limit (Q2LimitMany with Q2ManyOres or more
// of that ore in view) → no; else yes.
// The script's side (GatherScriptState, this file's partial part): the put-off clock, the trip's record, the request
// upward for lines 1 · 4, the records (SCRIPT-HAND / SCRIPT-HAND-OUT lines and scene events, written by the wiring), the
// R6o rule and the off-ore clocks. Everything runs only with GatherFacts.Hand (on by default; AIPlayers/gatherhand.off); without it the script is as before (core-tests MVD, SSD, GHR-off).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// What Q1 reads (a class: every default is 'not known / none', so a caller that sets only some facts gets no line by accident).
public sealed class GatherQ1Facts
{
    public int PickDur = -1;           // the durability of the pick the way is mined with (-1: bare hands or not known — line 1 is skipped)
    public int Hits = -1;              // the hits the way takes (plan.totalHits; -1 not known)
    public float Cost;                 // tiles walked + walls (GatherScriptState.CostOf)
    public float HpFrac = 1f;          // health / max health
    public bool HpLow;                 // the caller's state: below Q1Hp and not back at Q1HpBack yet (false: only HpFrac < Q1Hp counts)
    public bool Held;                  // a trip to this target is set (HeadKey): lines 1 · 2 · 4 only
    public float Idle = -1f;           // seconds put off with no goal item (3b); < 0: no put-off
    public float WalkNew = -1f;        // the nearest new ground on foot: steps to its gate (NewGroundNear.GateSteps); < 0 none
    public float DigNew = -1f;         // steps to new ground by digging; < 0 not known (this edition: always)
    public int BaseWalls = -1;         // 기지벽손: the way's base walls to break (GatherRow.BaseWalls; -1 not read · 0 none — line bw is skipped)
}

public sealed class GatherQ2Facts
{
    public int BagEmpty = -1;          // empty bag slots (0 .. MainEnd); -1 not known
    public int GoalMissing;            // goal items not in the bag yet
    public float AimedEnemy = -1f;     // the nearest enemy aiming at this character; -1 none
    public float HpFrac = 1f;
    public float Extra;                // tiles walked more through the ore (to it and on to where the body goes, less the straight way)
    public int Walls;                  // walls to break to it (standing mines: 0)
    public int OreSeen;                // walls of that ore in view
}

public struct HandAnswer
{
    public bool Yes; public string Line;
    public HandAnswer(bool yes, string line) { Yes = yes; Line = line; }
    public override string ToString() => (Yes ? "yes" : "no") + " line=" + Line;
}

// K6 (제작 쪽 K3 읽기 작업, H5): the nearest remembered way to an item, as the trip's own candidates make it. Durability: the pick's
// (GatherFacts.PickDur's reading) — K7 Q1Rule(fromAbove: true) reads it. Core so the craft side and the tests see one shape.
public sealed class GatherWayFact
{
    public bool Found;                 // a way was planned to one of the remembered ores
    public int TileX, TileY;           // the ore's tile
    public int Walk = -1, Walls, Hits = -1;
    public float Cost;                 // Walk + Walls × WallTiles
    public string SeenAgo = "";        // when the ore was seen ("4초 전")
    public int Tried;                  // plans made (at most RememberedWayJob.MaxTries)
    public string Why = "";            // nothing found: why (the plans' own reasons, joined)
    public int Durability = -1;        // the pick's durability (-1: bare hands / not known)
    // 기지벽 (basewall-20261114, Core/AIBaseWalls.cs): 이 길이 부수는 벽 가운데 어느 월드 기지든 StandRadius 안에 있는 '놓인 벽'의 수
    // (제작 쪽 K3Rule.Final이 > 0이면 거를 값), 그리고 기록용으로 기지 반경 안의 벽 전부(자연 벽 포함). 기지벽손(2026-11-15): Q1()이
    // BaseWalls를 실어 손 규칙 줄 bw가 읽음(K3Rule.Final은 그 앞에서 basewall로 거르므로 K3 결과는 같음). 나머지 셋은 기록만
    public int BaseWalls, BaseAnyWalls, BasePlanWalls;   // 개정 1: BasePlanWalls — 그 가운데 멤버 둘레 계획 경계를 뚫는 벽(근거 구분)
    public string BaseWallBy = "";     // 개정 1: BaseWalls의 근거별 내역 "plan1.made0.mine0" (BaseWallCount.By; 읽지 않았으면 "")
    // the Q1 facts of this way with the character's health (K7: AIGatherHand.Q1Rule(w.Q1(hp, max), P, fromAbove: true))
    public GatherWayFact Copy() => (GatherWayFact)MemberwiseClone();   // 검수: a cached result is handed out as a copy
    public GatherQ1Facts Q1(int hp, int maxHp) => new GatherQ1Facts { PickDur = Durability, Hits = Hits >= 0 ? Hits : Walls * 2, Cost = Cost, HpFrac = maxHp > 0 ? hp / (float)maxHp : 1f, BaseWalls = BaseWalls };
}

public static class AIGatherHand
{
    // Q1 (2-1). fromAbove: the K3 step — 1 · 2 · 4 · C (3b and 3 are not looked at). K7: the craft side calls this with
    // fromAbove true to see beforehand whether lines 1 · 4 would say no.
    public static HandAnswer Q1Rule(GatherQ1Facts f, GatherScriptParams P, bool fromAbove = false)
    {
        if (f.PickDur >= 0 && f.PickDur < f.Hits) return new HandAnswer(false, "1");
        if (f.BaseWalls > 0) return new HandAnswer(false, "bw");   // 기지벽손: before line 2 — a near way that breaks a base wall is no 'yes'
        if (f.Cost <= P.Q1NearCost) return new HandAnswer(true, "2");
        if (f.HpFrac < P.Q1Hp || f.HpLow && f.HpFrac < P.Q1HpBack) return new HandAnswer(false, "4");
        if (f.Held) return new HandAnswer(true, "5");
        if (fromAbove) return new HandAnswer(true, "C");
        if (f.Idle >= P.Q1DeferYesSeconds) return new HandAnswer(true, "3b");
        float near = f.WalkNew >= 0f ? f.WalkNew : f.DigNew >= 0f ? f.DigNew + P.Q1DigExtra : float.PositiveInfinity;
        if (near <= P.Q1NewTiles) return new HandAnswer(false, "3");
        return new HandAnswer(true, "5");
    }

    // Q2 (3-1)
    public static HandAnswer Q2Rule(GatherQ2Facts f, GatherScriptParams P)
    {
        if (f.BagEmpty >= 0 && f.BagEmpty <= Math.Max(P.Q2Bag, f.GoalMissing)) return new HandAnswer(false, "bag");
        if (f.AimedEnemy >= 0f && f.AimedEnemy <= P.Q2EnemyTiles) return new HandAnswer(false, "enemy");
        if (f.HpFrac < P.Q2Hp) return new HandAnswer(false, "hp");
        if (f.Extra + P.Q2WallTiles * f.Walls > Limit(f.OreSeen, P)) return new HandAnswer(false, "detour");
        return new HandAnswer(true, "-");
    }
    // 개정 1 (검수 M2): line 4's rest ends when health has not risen this long (said upward once; a constant here, not a
    // GatherScriptParams field: the params' shape stays the script edition's)
    public const float RestNoRiseSeconds = 60f;
    public static float Limit(int oreSeen, GatherScriptParams P) => oreSeen >= P.Q2ManyOres ? P.Q2LimitMany : P.Q2Limit;
    // 손규칙기본켬 (2026-11-15): the switch — gatherhand.off wins, then gatherhand.on, else the default (AITestSwitches.GatherHandDefaultOn)
    public static bool SwitchOn(bool defaultOn, bool onFile, bool offFile) => !offFile && (onFile || defaultOn);

    internal static string F(float v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    // 채집결함고침 1 (실기 15 B1, 2026-11-14): the durability line 1 reads. Before, only the pick the plan mines with (the held
    // one): a WoodMiningPick 122 < 123 hits held every remembered target back though a CopperMiningPick 400 was in the bag.
    // The game wiring swaps a working pick in when the held one breaks (AIBody.HandSlot / ChooseSlot at each wall's
    // MineSkill: a working hotbar pick or mining weapon, else BagTool's from the bag; seen in 15 h2: pick=1 spare=116 →
    // pick=116 WoodMiningPick), so the spare picks a swap can reach count too: Pick / MiningWeapon items with durability
    // left in the main inventory (slot < mainEnd: hotbar and bag; pouch slots are never swapped in). gear: AIGearState.Read;
    // what: the id the plan mines with (AIBody.CanHold). held: that item's durability (the held one first, else the most
    // durable of that id; -1 none: bare hands — then the total is -1 too and line 1 is skipped, as before); spare: the
    // reachable others' sum; max: that item's max. Returns held + spare (the hits are the held pick's plan: a stronger spare
    // needs fewer hits, so the sum is on the safe side for it).
    // 검수 고치면 좋음 3 (개정 1): a weaker spare is counted down by its mining damage against the held one's (GearItem.MineDamage,
    // the planner's figure: the hits grow as the damage falls — 15 h2: the same target 20 hits with copper, 27 with wood):
    // Amount × min(1, spare damage / held damage); a stronger one, or one whose damage is not known, at its Amount.
    // swaps false: a chosen hand record holds the hand (AIInventory.TryChosenHand — HandSlot then never swaps): no spare.
    public static int PickDurability(IList<GearItem> gear, string what, int mainEnd, out int held, out int spare, out int max, bool swaps = true)
    {
        held = -1; spare = 0; max = 0;
        if (gear == null) return -1;
        int best = -1;
        for (int i = 0; i < gear.Count; i++)
        {
            var g = gear[i]; if (g.Role != GearRole.Pick && g.Role != GearRole.MiningWeapon || g.Id != what) continue;
            if (best < 0 || g.Held && !gear[best].Held || g.Held == gear[best].Held && g.Amount > gear[best].Amount) best = i;
        }
        if (best < 0) return -1;
        held = gear[best].Amount; max = gear[best].Max;
        if (!swaps) return held;
        int hd = gear[best].MineDamage;
        for (int i = 0; i < gear.Count; i++)
        {
            var g = gear[i];
            if (i == best || g.Role != GearRole.Pick && g.Role != GearRole.MiningWeapon || g.Amount <= 0 || g.Slot < 0 || g.Slot >= mainEnd) continue;
            spare += hd > 0 && g.MineDamage > 0 && g.MineDamage < hd ? (int)Math.Floor(g.Amount * (double)g.MineDamage / hd) : g.Amount;
        }
        return held + spare;
    }

    // K4 (H5): a step with max_s ends 'done' when that many seconds passed since it started (Goal.startTime: a fight's time
    // counts too) — the words of the observation say how much is short, so the next step knows at once
    public static string MaxSecondsText(int maxSeconds, long got, int count)
        => $"최대 {maxSeconds}초가 지나 이 단계를 끝냄(확보 {got}/{count}, 모자람 {Math.Max(0, count - got)})";
    // K1 (H5): the step's 'by' of a K3 step (제작 쪽이 끼우는 채집 단계)
    public const string ByCraftK3 = "craft-K3";
}

// K6 (H5, handrule-design 제작 쪽 K6): the read of the nearest remembered way to an item, one plan per tick. The wiring
// (AIBrain.GatherWays.cs: BeginRememberedWay / StepRememberedWay) gives the remembered ores nearest first with their vein;
// this hands out the next one to plan and takes the plan's result — as the trip's own candidates do (AIBrain.Candidates.
// Gather.cs RememberedOresSteps): nearest first, a vein closed only by a plan that found a way, at most MaxTries plans.
// Result: the found way that costs least (Walk + Walls × WallTiles; ties: fewer hits), or Found false with the plans' reasons.
public sealed class RememberedWayJob
{
    public const int MaxTries = 3;
    public struct Cand { public int X, Y, Vein; public string Seen; }
    readonly List<Cand> _cands; int _next; readonly HashSet<int> _veinDone = new HashSet<int>(); readonly List<string> _why = new List<string>();
    readonly float _wallTiles;
    public readonly GatherWayFact Result = new GatherWayFact();
    public bool Done { get; private set; }
    public string Key = "";            // the wiring's cache key (member, item, the body's 8×8 cell)
    public RememberedWayJob(List<Cand> nearestFirst, int durability, float wallTiles = 1f)
    {
        _cands = nearestFirst ?? new List<Cand>(); Result.Durability = durability; _wallTiles = wallTiles;
        if (_cands.Count == 0) { Done = true; Result.Why = "기억한 광석 없음"; }
    }
    // a finished job (a cached result): Done at once
    public RememberedWayJob(GatherWayFact cached) { _cands = new List<Cand>(); Result = cached; Done = true; }
    // the next ore to plan (false: done — the tries are used up or no ore is left)
    public bool Next(out Cand c)
    {
        c = default;
        if (Done) return false;
        while (_next < _cands.Count && Result.Tried < MaxTries)
        {
            var x = _cands[_next++];
            if (x.Vein >= 0 && _veinDone.Contains(x.Vein)) continue;
            c = x; return true;
        }
        Finish(); return false;
    }
    // the plan of the ore Next gave: found (walk, walls, hits) or not (why)
    public void Feed(Cand c, bool found, int walk, int walls, int hits, string why, BaseWallCount baseWalls = default)
    {
        if (Done) return;
        Result.Tried++;
        if (found)
        {
            if (c.Vein >= 0) _veinDone.Add(c.Vein);
            float cost = walk + walls * _wallTiles;
            if (!Result.Found || cost < Result.Cost || cost == Result.Cost && hits < Result.Hits)
            {
                Result.Found = true; Result.TileX = c.X; Result.TileY = c.Y; Result.Walk = walk; Result.Walls = walls; Result.Hits = hits; Result.Cost = cost; Result.SeenAgo = c.Seen ?? "";
                Result.BaseWalls = baseWalls.Placed; Result.BaseAnyWalls = baseWalls.Any; Result.BasePlanWalls = baseWalls.Plan; Result.BaseWallBy = baseWalls.By;   // 기지벽: 고른 길의 값
            }
        }
        else if (!string.IsNullOrEmpty(why) && _why.Count < 3) _why.Add($"({c.X},{c.Y}) {why}");
        if (Result.Tried >= MaxTries) Finish();
    }
    void Finish() { Done = true; if (!Result.Found && Result.Why == "") Result.Why = _why.Count > 0 ? string.Join(" / ", _why) : "길을 찾은 기억한 광석 없음"; }
}

// One record of the hand rules (written by the wiring as a Player.log line and a scene event "hand" / "hand_out"):
// Q1 / Q1-hold / Q2 answers when an answer or a line of that key changed; Out: a trip's end.
public sealed class HandRecord
{
    public bool Out;                   // SCRIPT-HAND-OUT (a trip ended)
    public string Q = "", Key = "", Ans = "", Line = "", Was = "-";
    public readonly List<KeyValuePair<string, string>> Facts = new List<KeyValuePair<string, string>>();
    public void Add(string k, string v) => Facts.Add(new KeyValuePair<string, string>(k, string.IsNullOrEmpty(v) ? "-" : v.Replace(' ', '_')));
    public void Add(string k, float v) => Add(k, AIGatherHand.F(v));
    public void Add(string k, int v) => Add(k, v.ToString(CultureInfo.InvariantCulture));
    public string Get(string k) { foreach (var kv in Facts) if (kv.Key == k) return kv.Value; return null; }
    public string Text()
    {
        var sb = new StringBuilder();
        if (Out)
        {
            sb.Append("SCRIPT-HAND-OUT q=").Append(Q).Append(" key=").Append(Key);
            foreach (var kv in Facts) sb.Append(' ').Append(kv.Key).Append('=').Append(kv.Value);
            return sb.ToString();
        }
        sb.Append("SCRIPT-HAND q=").Append(Q).Append(" key=").Append(Key).Append(" ans=").Append(Ans).Append(" line=").Append(Line).Append(" was=").Append(Was).Append(" facts{");
        for (int i = 0; i < Facts.Count; i++) { if (i > 0) sb.Append(' '); sb.Append(Facts[i].Key).Append('=').Append(Facts[i].Value); }
        return sb.Append('}').ToString();
    }
}

public sealed partial class GatherScriptState
{
    // the hand rules' own state — private, one field (core-tests MVD leaves it out by name; SSD compares public fields only)
    sealed class HandState
    {
        public bool HpLow;
        // the put-off clock (2-3): its start (moved on by the time the script was away and by off-ore time), the start as it was
        // (the record's 'defer'), the last goal item since, the most goal items since the start (have-fix: item by item), the items got, the line that started it
        public float DeferAt = -1f, DeferRaw = -1f, GainAt = -1f, RemAt = -1f; public GoalHave Max = new GoalHave(); public int Got; public string By = "";
        // the request upward of lines 1 · 4 (2-4): one per bundle
        public float AskAt = -1f; public bool AskSent; public string AskText = "";
        public string AskTail = AskTailOf("1", false);   // 검수 하1 (기지벽손): the request's ask, by the line of the 'no' (AskTailOf)
        // the trip (a Q1 'yes' taken): its key, start, goal count then, walls, the line it was taken by; its end
        public string TripKey = "", TripLine = "-", TripEnd = ""; public float TripAt, TripEndAt; public int TripWalls; public GoalHave TripHave = new GoalHave();   // TripHave: the goal items at its commit, item by item (have-fix)
        public string YesKey = "", YesLine = "-"; public int YesWalls;
        public readonly Dictionary<string, string> Last = new Dictionary<string, string>(StringComparer.Ordinal);   // key → "ans line" last recorded
        public readonly List<HandRecord> Out = new List<HandRecord>();
        public readonly SortedDictionary<string, int> Q1Yes = new SortedDictionary<string, int>(StringComparer.Ordinal), Q1No = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public int Q2Yes, Q2No, OffWalls;
        public string EndWhy;          // K5: a K3 step ends here (lines 1 · 4 · bw); the wiring takes it
        // H3 (Q2): an off-ore target running since OffSince (-1 none); the seconds of off-ore work so far (taken out of the clocks)
        public float OffSince = -1f, OffLast;
        public float YesAt = -1f;      // the look whose Q1 said yes (NextDest 3)
        public string LetGoRun = "";   // 검수 I2: the run key of a trip the hand rules let go while it ran — R5 does not keep it going (HandLetGo)
        public NewGround Ng;           // this look's nearest new ground on foot (A1; NextDest 4)
        // 개정 1 (검수 M2): line 4's rest — its start (-1 none), the most health seen in it and when that last rose; given up
        // (health did not rise for AIGatherHand.RestNoRiseSeconds: until back at Q1HpBack), told upward, the words
        public float RestAt = -1f, RestRiseAt = -1f; public int RestBest; public bool RestGaveUp, RestTold; public string RestGiveUpText = "";
        public float RestLookAt = -1f;   // 개정 2: the last look HandRestNow read (a look decided before it — retreat, the frame's eating — did not)
        // 손규칙기본켬 검수 반영 중3: the look HandRestPick answered (no request upward from it), and the rest's start fact for the
        // upper LLM's next report (AIPlanner.AddEvent, taken once by the wiring)
        public float RestPickAt = -1f; public string RestNote;
        public bool DigOutHeld;        // G-1 고침 4 (review-g1-3 D2): a trapped dig-out started — held while in a base with no cell out reached on foot nor a door out
        public string NoLine = "";     // the line of the last Q1 'no' ("" after a 'yes'): HandPutOff reads line 3 only (검수 review-have 고치면 좋음 1)
    }
    HandState _hand = new HandState();

    // the wiring's reads (nothing without the hand rules: the lists stay empty)
    // dev-04 분석 6: Q1 put the remembered targets off by line 3 (new ground on foot within Q1NewTiles: the script explores) and
    // no trip is set or held (the put-off clock runs) — the build makes the exploration's dig choices then as with no
    // remembered target (AIBrain.GatherHandPutOff; never without the hand rules). 검수 review-have 고치면 좋음 1: not after line 1
    // (the pick lacks the hits — digging spends it) or line 4 (health low, waiting to heal — no digging into new ground)
    public bool HandPutOff => _hand.DeferAt >= 0f && _hand.TripKey == "" && HeadKey == "" && _hand.NoLine == "3";
    public bool DigOutHeld => _hand.DigOutHeld;   // 고침 5 B: a trapped dig-out held (the dig skill's walk asks it at its start: AIBrain GatherBaseCloseWall)
    // 고침 5b (review-g1-5 중2, HEAD 결정): a target walk refused for the base walls it keeps closed (TunnelSkill: BasePlanMap.BaseClosedStop)
    // is left out at once for FailExcludeSeconds, not taken again (SameTargetTries) look after look. The brain asks BaseEndKey before NoteEnd
    // and BaseEndOut after it (AIBrain.GatherHand.cs GatherScriptEndedBase); NoteEndBase is the two
    public (string key, string cat)? BaseEndKey(string runKey) => !string.IsNullOrEmpty(runKey) && runKey == CommitRunKey && CommitKey != "" ? (CommitKey, CommitCat) : ((string, string)?)null;
    public bool BaseEndOut((string key, string cat)? k, int status, string reason, float now, GatherScriptParams P)
    {
        if (k == null || status != 1 || k.Value.cat != CatTarget || !BaseClosedEnd(reason)) return false;
        Exclude(k.Value.key, now + P.FailExcludeSeconds, "실패: " + BasePlanMap.BaseClosedStop);
        return true;
    }
    public void NoteEndBase(string runKey, int status, string reason, float now, GatherScriptParams P) { var k = BaseEndKey(runKey); NoteEnd(runKey, status, reason, now, P); BaseEndOut(k, status, reason, now, P); }
    public static bool BaseClosedEnd(string reason) => !string.IsNullOrEmpty(reason) && reason.Contains(BasePlanMap.BaseClosedStop);
    public List<HandRecord> TakeHandRecords() { var l = new List<HandRecord>(_hand.Out); _hand.Out.Clear(); return l; }
    public string TakeHandEnd() { string w = _hand.EndWhy; _hand.EndWhy = null; return w; }
    public string HandStatsText()
    {
        var h = _hand; var by = new List<string>();
        foreach (string l in new[] { "1", "bw", "2", "4", "C", "3b", "3", "5" }) { h.Q1Yes.TryGetValue(l, out int y); h.Q1No.TryGetValue(l, out int n); if (y + n > 0) by.Add($"{l}:{y}/{n}"); }
        int ys = 0, ns = 0; foreach (var v in h.Q1Yes.Values) ys += v; foreach (var v in h.Q1No.Values) ns += v;
        return $"hand q1 yes {ys} no {ns} by line({string.Join(" ", by)}), q2 yes {h.Q2Yes} no {h.Q2No}, offore walls {h.OffWalls}";
    }

    static int HitsOf(GatherRow r) => r.Hits >= 0 ? r.Hits : r.Walls * 2;
    // 기지벽손 (line bw): the row's way breaks a base's own walls (AIBrain.GatherBaseWallFill; -1 not read · 0 none: no)
    static bool BaseWallOut(GatherRow r, GatherFacts f) => r.BaseWalls > 0 && !f.BaseTrapped;   // G-1 고침 3: none while trapped in a base (it digs out)
    // 검수 하1: what the request upward asks for after a 'no' — lines 1 · 4 as before; bw: another way than through the base's
    // walls; mixed (1 and bw both held targets): both
    internal static string AskTailOf(string line, bool mixed) =>
        mixed ? "곡괭이 교체가 필요하거나, 기지 벽을 뚫지 않는 다른 방법(다른 곳의 재료·공용 몫 등)이 필요하면 계획을 바꿔 주기 바람"
        : line == "bw" ? "기지 벽은 뚫지 않으므로, 기지 벽을 지나지 않는 다른 방법(다른 곳의 재료·공용 몫 등)이 필요하면 계획을 바꿔 주기 바람"
        : "곡괭이 교체·회복 같은 준비가 필요하면 계획을 바꿔 주기 바람";
    // the words of line bw's 'no' (every target held; r: the cheapest)
    static string BaseWallFact(GatherRow r, GatherScriptParams P, int n, int only1) =>
        $"기억한 목표 대상 {n}곳: {(only1 > 0 ? $"가는 길이 기지 벽을 부수거나 곡괭이 내구가 모자람({only1}곳)" : "가는 길이 모두 기지 벽을 부숨")} — 가장 싼 원정은 비용 {CostOf(r, P):F0}칸에 부술 기지 벽 {AIBaseWalls.Text(r.BaseWalls)}개(근거 {(string.IsNullOrEmpty(r.BaseWallBy) ? "-" : r.BaseWallBy)})라 원정 안 감(기지 벽은 뚫지 않음)";

    // At the head of a look (before LastDecisionAt moves): the time the script was away does not count on the put-off clock
    void HandAway(GatherFacts f, GatherScriptParams P)
    {
        var h = _hand; float now = f.Now;
        // H3 (F5): an off-ore target's seconds come out of the clocks; the no-progress watch that sees it leaves only that ore out
        // (no self-recovery step, no PreferDig); an off-ore commit that is gone ends its account
        if (h.OffSince >= 0f)
        {
            bool away = _has && (_away || now - LastDecisionAt > P.AwaySeconds);
            if (CommitCat != CatOffOre || away) OffStop(away ? LastDecisionAt : now);
            else
            {
                OffAccount(now);
                if (f.WatchStalled && now - LastStepAt >= P.StallSeconds && now - CommitAt >= P.MinHoldSeconds)
                { Exclude(CommitKey, now + P.StallExcludeSeconds, "진척 없음(목표 밖 광석)"); ClearCommit(); OffStop(now); }
            }
        }
        if (!_has || !(_away || now - LastDecisionAt > P.AwaySeconds)) return;
        float d = Math.Max(0f, now - LastDecisionAt);
        if (h.DeferAt >= 0f) { h.DeferAt += d; if (h.GainAt >= 0f) h.GainAt += d; }
        if (h.AskAt >= 0f) h.AskAt += d;
        if (h.RestAt >= 0f) { h.RestAt += d; h.RestRiseAt += d; }   // 개정 1: the rest's clock does not run while the script is away
    }

    // NoteEnd: the trip's end (its next look writes SCRIPT-HAND-OUT with what was gained)
    void HandEnd(string key, string cat, int status, float now)
    {
        var h = _hand;
        if (cat == CatOffOre) { if (status == 0) h.OffWalls++; OffStop(now); return; }   // H3: done — counted, nothing else (no _doneKey, no failure count); failed — NoteEnd leaves the ore out
        if (h.TripKey == "" || key != h.TripKey || h.TripEnd != "") return;
        h.TripEnd = status == 0 ? "done" : status == 1 ? "fail" : "left"; h.TripEndAt = now;
    }

    void TripOut(GatherFacts f)
    {
        var h = _hand;
        var rec = new HandRecord { Out = true, Q = "Q1", Key = h.TripKey };
        rec.Add("end", h.TripEnd); rec.Add("took", (h.TripEndAt - h.TripAt).ToString("0.0", CultureInfo.InvariantCulture) + "s");
        rec.Add("gained", h.TripHave.RiseTo(f)); rec.Add("walls", h.TripWalls); rec.Add("line", h.TripLine);   // gained (have-fix): item by item (a material that left the set is no loss)
        h.Out.Add(rec);
        h.TripKey = ""; h.TripEnd = "";
    }

    float HandIdle(float now) { var h = _hand; return h.DeferAt < 0f ? -1f : now - Math.Max(h.DeferAt, h.GainAt); }

    void StartDefer(string line, GatherFacts f)
    {
        var h = _hand; if (h.DeferAt >= 0f) return;
        h.DeferAt = h.DeferRaw = f.Now; h.GainAt = -1f; h.Max = GoalHave.Of(f); h.Got = 0; h.By = line;
    }

    // Q1 of one look (2-2): after the goal's choices of the look are sorted, before G. remembered loses the targets of line 1
    // (a 'yes') or all of them (a 'no'); pickOut: the targets of line 1 (the exploration is not pulled to them: A5). own is
    // false after a trip was let go. Returns the words for the pick's reason.
    // 기지벽손 (line bw, 2026-11-15): a target whose way breaks a base's own walls is left out as line 1's (remembered, the choice,
    // pickOut); a trip held or resumed is let go by it; every target left out by 1 · bw → no (HandNo: said upward, a K3 step ends)
    string HandQ1(IList<GatherRow> rows, GatherFacts f, GatherScriptParams P, List<int> remembered, int nVisible, ref int resume, bool targetsOk, bool asks,
        Func<GatherRow, bool> usable, ref bool own, out HashSet<string> pickOut)
    {
        pickOut = null;
        var h = _hand; float now = f.Now; string note = "";
        HandAnswer bwA = default; GatherRow bwRow = null;   // 기지벽손: a trip let go by line bw below (its 'no' waits for the choice)
        float hpFrac = f.MaxHp > 0 ? f.Hp / (float)f.MaxHp : 1f;
        h.HpLow = hpFrac < P.Q1Hp || h.HpLow && hpFrac < P.Q1HpBack;
        // a goal item: only a count above the most since the put-off started (개정 3 확인 고치면 좋음 3: a count that fell —
        // stored, used — and rose again is no gain), item by item (have-fix: a material that stopped being short and left the
        // set is no loss — the next goal item counts at once)
        if (h.DeferAt >= 0f) { int up = h.Max.RiseOverMost(f); if (up > 0) { h.Got += up; h.GainAt = now; h.AskAt = -1f; } }
        // A1: every look (the running exploration's 'its gate was passed' is caught only at a call)
        var ng = NewGroundNear(rows, f, P, new ExploreAsk { Asks = asks, Usable = mr => usable((GatherRow)mr) });
        h.Ng = ng;
        if (h.LetGoRun != "" && f.RunningKey != h.LetGoRun) h.LetGoRun = "";   // the let-go trip no longer runs

        // ---- the trip: its start (the look that sees it run), its end
        bool tripRuns = own && CommitCat == CatTarget && CommitTier == "remembered";
        if (tripRuns && h.TripKey != CommitKey)
        {
            if (h.TripKey != "") { if (h.TripEnd == "") { h.TripEnd = "left"; h.TripEndAt = now; } TripOut(f); }
            h.TripKey = CommitKey; h.TripAt = CommitAt; h.TripHave = _commitHave; h.TripEnd = "";
            h.TripLine = h.YesKey == CommitKey ? h.YesLine : "-"; h.TripWalls = h.YesKey == CommitKey ? h.YesWalls : 0;
        }
        if (h.TripKey != "" && h.TripEnd == "" && !tripRuns && HeadKey != h.TripKey) { h.TripEnd = "left"; h.TripEndAt = now; }
        if (h.TripKey != "" && h.TripEnd != "") TripOut(f);
        // a trip that went on MinHoldSeconds: the put-off clock and the request bundle start over (3b's own 'yes' only then)
        if (tripRuns && now - CommitAt >= P.MinHoldSeconds) { h.DeferAt = -1f; h.AskAt = -1f; }

        // ---- a trip held and running: 1 · 2 · 4 again on its own row (R6-하던채집계속)
        if (tripRuns)
        {
            int ci = -1; for (int i = 0; i < rows.Count; i++) if (rows[i].ExKey == CommitKey && TargetKind(rows[i].Kind)) { ci = i; break; }
            if (ci >= 0)
            {
                var a = HandAsk(rows, ci, f, P, true, remembered.Count + 1, ng, "Q1-hold", hpFrac);
                if (!a.Yes)
                {
                    string key = CommitKey;
                    h.LetGoRun = CommitRunKey;   // 검수 I2: R5 waits instead of 'continue' while this still runs
                    HeadKey = ""; ClearCommit(); own = false;
                    if (h.TripKey == key && h.TripEnd == "") { h.TripEnd = "left"; h.TripEndAt = now; TripOut(f); }
                    if (a.Line == "bw") { bwA = a; bwRow = rows[ci]; }   // 기지벽손: another target may still go (the choice below)
                    else HandNo(a, rows[ci], f, P, remembered.Count + 1, hpFrac);
                    note = $" [손 규칙: 가던 원정({key})을 놓음 — 줄 {a.Line}]";
                }
            }
            if (own) return note;   // the trip goes on: the other targets are not asked about
        }

        // 검수 I1: a trip stopped by eating / a retreat comes back as its resume row (R6-하던채집재개) — a remembered target's is
        // looked at again like a trip held (1 · 2 · 4); a 'no' does not resume it, lets the trip go and starts the clock / the bundle
        if (resume >= 0 && targetsOk && nVisible == 0 && (rows[resume].Remembered || HeadKey != "" && rows[resume].ExKey == HeadKey))
        {
            var rr = rows[resume];
            var a = HandAsk(rows, resume, f, P, true, remembered.Count + 1, ng, "Q1-hold", hpFrac);
            if (!a.Yes)
            {
                string key = rr.ExKey ?? "";
                resume = -1; if (HeadKey == key) HeadKey = "";
                if (h.TripKey == key && h.TripEnd == "") { h.TripEnd = "left"; h.TripEndAt = now; TripOut(f); }
                if (a.Line == "bw") { bwA = a; bwRow = rr; }   // 기지벽손: as above
                else HandNo(a, rr, f, P, remembered.Count + 1, hpFrac);
                note += $" [손 규칙: 멈췄던 원정({key})을 다시 잇지 않음 — 줄 {a.Line}]";
            }
        }
        if (remembered.Count > 0) h.RemAt = now;
        else if (h.DeferAt >= 0f && now - h.RemAt > P.Q1NoTargetSeconds) { h.DeferAt = -1f; h.AskAt = -1f; }
        // 기지벽손: a trip let go by line bw with no other remembered target to choose from — that is every target's 'no'
        if (bwRow != null && targetsOk && nVisible == 0 && resume < 0 && remembered.Count == 0) HandNo(bwA, bwRow, f, P, 1, hpFrac);
        if (!targetsOk || nVisible > 0 || resume >= 0 || remembered.Count == 0) return note;   // R6b is not reached this look
        int nAll = remembered.Count;

        // ---- the trip set out on (HeadKey) and not running now (a stop on the way): 1 · 2 · 4
        int head = -1; if (HeadKey != "") foreach (int i in remembered) if (rows[i].ExKey == HeadKey) head = i;
        var line1 = new HashSet<string>(StringComparer.Ordinal);
        foreach (int i in remembered) if (f.PickDur >= 0 && f.PickDur < HitsOf(rows[i]) && i != head) line1.Add(rows[i].ExKey ?? "");
        var bw = new HashSet<string>(StringComparer.Ordinal);   // 기지벽손: the targets line bw holds (as line1)
        foreach (int i in remembered) if (BaseWallOut(rows[i], f) && i != head) bw.Add(rows[i].ExKey ?? "");
        HashSet<string> Held() { var o = new HashSet<string>(line1, StringComparer.Ordinal); o.UnionWith(bw); return o; }   // left out by 1 · bw
        if (head >= 0)
        {
            var a = HandAsk(rows, head, f, P, true, nAll, ng, "Q1-hold", hpFrac);
            if (a.Yes)
            {
                var held = Held();
                remembered.RemoveAll(i => held.Contains(rows[i].ExKey ?? ""));
                if (held.Count > 0) pickOut = held;
                return note + $" [손 규칙 Q1-hold 예: 줄 {a.Line}]";
            }
            HeadKey = "";
            if (f.PickDur >= 0 && f.PickDur < HitsOf(rows[head])) line1.Add(rows[head].ExKey ?? "");
            if (BaseWallOut(rows[head], f)) bw.Add(rows[head].ExKey ?? "");
            note += $" [손 규칙: 가던 원정({rows[head].ExKey})을 놓음 — 줄 {a.Line}]";
        }

        // ---- no trip: the cheapest target that lines 1 · bw do not hold (ties: fewer hits)
        var order = new List<int>(remembered);
        order.Sort((x, y) => { int c = CostOf(rows[x], P).CompareTo(CostOf(rows[y], P)); if (c != 0) return c; c = HitsOf(rows[x]).CompareTo(HitsOf(rows[y])); return c != 0 ? c : x.CompareTo(y); });
        var out1 = Held();
        int target = -1; foreach (int i in order) if (!out1.Contains(rows[i].ExKey ?? "")) { target = i; break; }
        if (target < 0) target = order[0];   // every target is line 1's or bw's (its own line answers: 1 before bw)
        var ans = HandAsk(rows, target, f, P, false, nAll, ng, "Q1", hpFrac);
        if (ans.Yes)
        {
            remembered.RemoveAll(i => out1.Contains(rows[i].ExKey ?? ""));
            h.YesKey = rows[target].ExKey ?? ""; h.YesLine = ans.Line; h.YesAt = now; h.YesWalls = rows[target].Walls; h.AskAt = -1f; h.NoLine = "";
        }
        else
        {
            remembered.Clear();
            int only1 = 0; foreach (string k in line1) if (!bw.Contains(k)) only1++;
            int onlyBw = 0; foreach (string k in bw) if (!line1.Contains(k)) onlyBw++;   // 검수 하3: the line-1 'no' says the bw ones too
            HandNo(ans, rows[target], f, P, nAll, hpFrac, only1, onlyBw);
        }
        if (out1.Count > 0) pickOut = out1;
        return note + $" [손 규칙 Q1 {(ans.Yes ? "예" : "아니오")}: 줄 {ans.Line}{(line1.Count > 0 ? $", 곡괭이 내구로 뺀 대상 {line1.Count}개" : "")}{(bw.Count > 0 ? $", 기지 벽을 부수는 길이라 뺀 대상 {bw.Count}개" : "")}]";
    }

    // a 'no': the put-off clock starts (line 1 only when every target is line 1's — it is called so), lines 1 · 4 · bw start a
    // request bundle; a K3 step ends at lines 1 · 4 · bw (K5). bw only when every target is held by 1 · bw (only1: by line 1
    // alone; onlyBw: by bw alone — 검수 하3: a line-1 'no' with bw targets says them in its words too)
    // G-1 고침 3 (사용자 결정 2, 2026-11-16): bw alone starts no request and ends no K3 step (the put-off clock only); a bw 'no' with
    // line-1 targets among the held (only1 > 0) asks as before
    void HandNo(HandAnswer a, GatherRow r, GatherFacts f, GatherScriptParams P, int n, float hpFrac, int only1 = 0, int onlyBw = 0)
    {
        var h = _hand; float now = f.Now;
        StartDefer(a.Line, f); h.NoLine = a.Line;
        if (a.Line != "1" && a.Line != "4" && (a.Line != "bw" || only1 == 0)) return;   // G-1 고침 3 (사용자 결정 2): line bw alone says nothing upward (no request, no K3 end); with line-1 targets: as line 1
        string fact = a.Line == "1"
            ? $"기억한 목표 대상 {n}곳: 곡괭이 내구 {f.PickDur} < 칠 횟수 {HitsOf(r)}이라 원정 안 감(가장 싼 원정 비용 {CostOf(r, P):F0}칸)" + (onlyBw > 0 ? $", 그 밖의 {onlyBw}곳은 가는 길이 기지 벽을 부숨(기지 벽은 뚫지 않음)" : "")
            : a.Line == "bw" ? BaseWallFact(r, P, n, only1)
            : $"기억한 목표 대상 {n}곳: 체력 {f.Hp}/{f.MaxHp}({P.Q1Hp * 100:F0}% 아래, {P.Q1HpBack * 100:F0}%까지 회복을 기다림)이고 가장 싼 원정 비용 {CostOf(r, P):F0}칸(>{P.Q1NearCost:F0})이라 원정 안 감";
        if (h.AskAt < 0f) { h.AskAt = now; h.AskSent = false; }
        h.AskText = fact;
        h.AskTail = AskTailOf(a.Line, a.Line == "bw" ? only1 > 0 : a.Line == "1" && onlyBw > 0);   // 검수 하1
        if (f.FromAbove && h.EndWhy == null) h.EndWhy = "채집 손 규칙(위에서 정한 단계): " + fact + " — 이 단계를 여기서 끝냄";
    }

    // ---- G-1 (채집이동합본실기 2026-11-16, investigate-g1.md 3장; 고침 3: 사용자 결정 '기지는 다 공통으로 쓰는 거라 내 벽·네 벽 개념이
    // 없다', '기지에서 나갈 길이 벽뿐인 경우는 그냥 파고 나가야지'; 기지범위 S6 — 평소 어떤 스크립트도 기지 범위 벽을 뚫지 않음).
    // Before, line bw asked only the remembered targets; R6a took a visible dig whatever base wall its way broke (재실기 B′7:
    // Claude in Gemini's ring dug its dirt ring (−73,26)·(−72,26) out to copper on the ground). Now, with the hand rules on
    // (gatherhand.off: the script as before — a K3 step (Goal.fromAbove) is filled and read either way, as line bw: K5), before Q1:
    //   - a visible target (a floor item, an ore, a breakable walled in) whose dig way breaks base walls (GatherRow.BaseWalls > 0:
    //     line bw's own count — any member's perimeter crossed, a made wall within a base's radius, a wall this character placed)
    //     or whose target wall / standing mine cell / gather group cell is itself on any member's perimeter (GatherRow.BaseCell > 0,
    //     BasePlanMap.PerimeterCell: no pillar), is left out this look — not R6a, not the detour, not the keep-going, not an
    //     off-goal ore (Q2); its resume row (R6-하던채집재개; a remembered one's: HandQ1) is not resumed; a running one is let go
    //     (as Q1-hold, I2). Whose plan it is does not matter. Nothing is said upward (사용자 결정 2 replaces the request)
    //   - the body in a base with no way out on foot (GatherFacts.BaseTrapped, AIBrain.BaseWalls.cs GatherBaseTrapped): nothing is
    //     left out — it digs out as before (the target, or the exploration's dig)
    //   - written once a target (SCRIPT-HAND q=Q1-visible … base=1, or trapped=1 when the filter is lifted) until that changes
    internal static bool BaseCut(GatherRow r) => r.BaseWalls > 0 || r.BaseCell > 0;   // 제작K3-기지벽: the craft side's K3 reads its ores in view by this too (K3Rule.PickSeen)
    string HandBaseOut(IList<GatherRow> rows, GatherFacts f, GatherScriptParams P, List<int> visible, ref int resume, ref bool own)
    {
        var h = _hand; string note = "";
        // 고침 4 (review-g1-3 D2): a trapped dig-out is held until the member stands out of the base or walks out (a cell out of every
        // base reached on foot, a door out) — new ground seen through the broken wall does not end it; written back for Q1 · Q2
        f.BaseTrapped = f.BaseTrapped || f.InBase && BasePlanMap.Trapped(f.BaseWayOut ?? "", h.DigOutHeld);
        h.DigOutHeld = f.BaseTrapped;
        bool trapped = f.BaseTrapped;
        var cut = new List<int>();
        foreach (int i in visible)
        {
            var r = rows[i];
            if (BaseCut(r)) cut.Add(i);
            else if (r.BaseWalls == 0 || r.BaseCell == 0) h.Last.Remove("Q1-visible|" + (r.ExKey ?? ""));   // its way breaks no base wall now: written again if it does
        }
        bool resumeCut = false;
        if (resume >= 0 && resume < rows.Count && !rows[resume].Remembered && !(HeadKey != "" && rows[resume].ExKey == HeadKey))
        {
            if (BaseCut(rows[resume])) { cut.Add(resume); resumeCut = true; }
            else if (rows[resume].BaseWalls == 0 || rows[resume].BaseCell == 0) h.Last.Remove("Q1-visible|" + (rows[resume].ExKey ?? ""));
        }
        foreach (int i in cut) BaseOutRecord(rows[i], f, P, trapped);
        if (trapped) return cut.Count > 0 ? $" [손 규칙: 기지 안에서 걸어서 나갈 길이 없어 기지 벽을 파고 나감 — 기지 벽을 부수는 보이는 대상 {cut.Count}개를 빼지 않음]" : "";
        if (own && CommitCat == CatTarget && CommitTier != "remembered")
            foreach (var r in rows)
                if (r.ExKey == CommitKey && !r.Remembered && BaseCut(r))
                {
                    note = $" [손 규칙: 하던 채집({CommitKey})을 놓음 — 기지 벽을 부숨]";
                    h.LetGoRun = CommitRunKey; ClearCommit(); own = false;
                    break;
                }
        if (cut.Count == 0) return note;
        visible.RemoveAll(cut.Contains);
        if (resumeCut) { note += $" [손 규칙: 멈췄던 채집({rows[resume].ExKey})을 다시 잇지 않음 — 기지 벽을 부숨]"; resume = -1; }
        return note + $" [손 규칙: 기지 벽을 부수거나 기지 둘레 칸인 보이는 대상 {cut.Count}개 뺌(기지 벽은 뚫지 않음)]";
    }
    void BaseOutRecord(GatherRow r, GatherFacts f, GatherScriptParams P, bool trapped)
    {
        var h = _hand; string key = r.ExKey ?? "", now2 = trapped ? "yes trapped" : "no bw";
        if (h.Last.TryGetValue("Q1-visible|" + key, out var was) && was == now2) return;
        h.Last["Q1-visible|" + key] = now2;
        var rec = new HandRecord { Q = "Q1-visible", Key = key, Ans = trapped ? "yes" : "no", Line = trapped ? "trapped" : "bw", Was = was == null ? "-" : was.Substring(0, was.IndexOf(' ')) };
        rec.Add("cost", CostOf(r, P)); rec.Add("walk", r.Walk >= 0 ? r.Walk.ToString(CultureInfo.InvariantCulture) : "-"); rec.Add("walls", r.Walls);
        rec.Add(AIBaseWalls.FactKey, AIBaseWalls.Text(r.BaseWalls)); rec.Add("bcell", AIBaseWalls.Text(r.BaseCell));
        rec.Add("base", trapped ? 0 : 1); rec.Add("trapped", trapped ? 1 : 0); rec.Add("inbase", f.InBase ? 1 : 0); rec.Add("out", f.BaseWayOut); rec.Add("above", f.FromAbove ? 1 : 0);
        h.Out.Add(rec);
    }

    // Q1 of one target, recorded when its answer or line changed
    HandAnswer HandAsk(IList<GatherRow> rows, int i, GatherFacts f, GatherScriptParams P, bool held, int n, NewGround ng, string q, float hpFrac)
    {
        var h = _hand; var r = rows[i]; float now = f.Now;
        float idle = HandIdle(now);
        var facts = new GatherQ1Facts { PickDur = f.PickDur, Hits = HitsOf(r), Cost = CostOf(r, P), HpFrac = hpFrac, HpLow = h.HpLow, Held = held, Idle = idle,
            WalkNew = ng.Found ? ng.GateSteps : -1f, DigNew = -1f, BaseWalls = f.BaseTrapped ? -1 : r.BaseWalls };   // 기지벽손: line bw reads it (G-1 고침 3: not while trapped in a base)
        var a = AIGatherHand.Q1Rule(facts, P, f.FromAbove);
        string key = r.ExKey ?? "", was = h.Last.TryGetValue(q + "|" + key, out var w) ? w : null, now2 = (a.Yes ? "yes" : "no") + " " + a.Line;
        if (was != now2)
        {
            h.Last[q + "|" + key] = now2;
            (a.Yes ? h.Q1Yes : h.Q1No)[a.Line] = ((a.Yes ? h.Q1Yes : h.Q1No).TryGetValue(a.Line, out int c) ? c : 0) + 1;
            var rec = new HandRecord { Q = q, Key = key, Ans = a.Yes ? "yes" : "no", Line = a.Line, Was = was == null ? "-" : was.Substring(0, was.IndexOf(' ')) };
            rec.Add("n", n); rec.Add("cost", CostOf(r, P)); rec.Add("walk", r.Walk >= 0 ? r.Walk.ToString(CultureInfo.InvariantCulture) : "-"); rec.Add("walls", r.Walls); rec.Add("hits", HitsOf(r));
            rec.Add("seen", r.Seen);
            rec.Add(AIBaseWalls.FactKey, AIBaseWalls.Text(r.BaseWalls)); rec.Add(AIBaseWalls.AnyKey, AIBaseWalls.Text(r.BaseAnyWalls)); rec.Add(AIBaseWalls.PlanKey, AIBaseWalls.Text(r.BasePlanWalls)); rec.Add(AIBaseWalls.ByKey, r.BaseWallBy);   // 기지벽 (basewall-20261114): 기록. 기지벽손(2026-11-15): Q1 줄 bw가 bwall(BaseWalls)을 읽음
            rec.Add("pick", f.PickDur); rec.Add("spare", f.PickSpare);
            string rec2 = ng.Found ? (ng.Running ? "돌고있음" : ng.Row >= 0 && ng.Row < rows.Count ? rows[ng.Row].Rec : "") : "";
            rec.Add("new", ng.Found ? "gate" + AIGatherHand.F(ng.GateSteps) : "-"); rec.Add("path", ng.Found ? ng.Path.ToString(CultureInfo.InvariantCulture) : "-");
            rec.Add("cell", ng.Found && ng.HasCell ? AIGatherHand.F(ng.CellLine) : "-"); rec.Add("gateMan", ng.Found ? ng.GateMan.ToString(CultureInfo.InvariantCulture) : "-"); rec.Add("rec", rec2);
            rec.Add("dig", "-");
            rec.Add("hp", f.Hp + "/" + f.MaxHp); rec.Add("careful", Careful ? 1 : 0); rec.Add("hunger", f.Hunger); rec.Add("bag", f.BagEmpty);
            rec.Add("defer", h.DeferRaw >= 0f && h.DeferAt >= 0f ? now - h.DeferRaw : 0f); rec.Add("idle", Math.Max(0f, idle)); rec.Add("got", h.DeferAt >= 0f ? h.Got : 0); rec.Add("by", h.DeferAt >= 0f ? h.By : "-");
            rec.Add("have", f.GoalCount); rec.Add("left", f.GoalLeft); rec.Add("aimed", f.AimedEnemy >= 0f ? AIGatherHand.F(f.AimedEnemy) : "-"); rec.Add("downs", f.Downs);
            rec.Add("held", held ? 1 : 0); rec.Add("above", f.FromAbove ? 1 : 0);
            if (!string.IsNullOrEmpty(f.HandMore)) rec.Facts.Add(new KeyValuePair<string, string>("more", f.HandMore.Replace(' ', '_')));
            h.Out.Add(rec);
        }
        return a;
    }

    // Decide: the request upward of lines 1 · 4 (2-4) — once per bundle, HandAskSeconds after it started with no goal item,
    // through the same gate as R5 (MayAskUpward). With nothing to pick (R5 asks anyway) the fact goes with that request.
    void HandDecide(GatherPick pick, GatherFacts f, GatherScriptParams P, bool askedNow)
    {
        var h = _hand; float now = f.Now;
        // 개정 2 (재검수 좋음 2): a look decided before the rest (Interrupts: retreat, the frame's eating, …) while it rests does not
        // read HandRestNow — the rest's clock starts again from this look's health, so it is not given up at once on a stale clock
        if (h.RestAt >= 0f && h.RestLookAt != now) { h.RestBest = f.Hp; h.RestRiseAt = now; }
        // 개정 1 (검수 M2): a rest given up is said upward once, on the same way as the line 1 · 4 request (MayAskUpward)
        if (h.RestGaveUp && !h.RestTold)
        {
            if (askedNow) { h.RestTold = true; pick.ReplanReason += " " + h.RestGiveUpText + "."; }
            else if (MayAskUpward(f, P))
            {
                h.RestTold = true; pick.Replan = true; LastReplanAt = now; Replans++;
                pick.ReplanReason = $"채집 스크립트 손 규칙: {h.RestGiveUpText}. 스크립트는 그동안 '{pick.Rule}'(으)로 계속 움직임.";
                return;
            }
        }
        bool due = h.AskAt >= 0f && !h.AskSent && now - h.AskAt >= P.HandAskSeconds;
        if (askedNow) { if (h.AskAt >= 0f) h.AskSent = true; return; }
        if (f.NoWay != null && NoWayHeld) return;   // 채집 NoWay 읽기 (검수 결함 4): the bundle of lines 1 · 4 waits too while a put-off ore's way is waited for (it stays due)
        // 검수 반영 중3: not while it rests — the bundle stays due and goes after the rest if it still holds
        if (!due || HandRestQuiet(now) || !MayAskUpward(f, P)) return;
        h.AskSent = true;
        pick.Replan = true; LastReplanAt = now; Replans++;
        pick.ReplanReason = $"채집 스크립트 손 규칙: {h.AskText}. {now - h.AskAt:F0}초 동안 목표 물건을 얻지 못함 — {h.AskTail}. 스크립트는 그동안 '{pick.Rule}'(으)로 계속 움직임.";
    }
    // ================= Q2 (H3, handrule-design 3장): an ore outside the goal on the way — rule R6o =================
    public const string CatOffOre = "offore";

    // The seconds an off-ore target ran since the last account come out of the clocks (F5): the progress clock, the clock of
    // 'no goal item nor new cell' (_gainAt), the put-off clock and its request bundle, the head's clock (A4 HoldHeadClock).
    // WastedSeconds never sees them (the progress clock moved with them).
    void OffAccount(float upTo)
    {
        var h = _hand; if (h.OffSince < 0f) return;
        float d = upTo - h.OffLast; if (d <= 0f) return;
        h.OffLast = upTo;
        _gainAt += d; _progressAt += d;
        if (h.DeferAt >= 0f) { h.DeferAt += d; if (h.GainAt >= 0f) h.GainAt += d; }
        if (h.AskAt >= 0f) h.AskAt += d;
        HoldHeadClock(d);
    }
    void OffStop(float upTo) { OffAccount(upTo); _hand.OffSince = -1f; }

    // where the body goes next (3-2 NextDest): the target that runs, the trip's target, the trip Q1 said yes to this look,
    // the held head's end or the nearest new ground on foot, the cheapest visible goal target — or none (a walk there and back)
    bool NextDest(IList<GatherRow> rows, GatherFacts f, GatherScriptParams P, List<int> visible, bool targetRuns, out float dx, out float dy, out string kind)
    {
        var h = _hand; dx = 0f; dy = 0f; kind = "-";
        if (targetRuns && KeyTile(f.RunningKey, out dx, out dy)) { if (f.RunAt) { dx = f.RunX; dy = f.RunY; } kind = "target"; return true; }   // rootfast 뿌리 남은 결함 하2 (rootfix3): a root group goes on from its root now (GatherFacts.RunAt, as R6a's Detour)
        if (HeadKey != "" && KeyTile(HeadKey, out dx, out dy)) { kind = "head"; return true; }
        if (h.YesAt == f.Now && h.YesKey != "" && KeyTile(h.YesKey, out dx, out dy)) { kind = "trip"; return true; }
        if (HeadOn) { dx = HeadX; dy = HeadY; kind = "way"; return true; }
        if (h.Ng.Found) { dx = h.Ng.HasCell ? h.Ng.FX : h.Ng.GateX; dy = h.Ng.HasCell ? h.Ng.FY : h.Ng.GateY; kind = "new"; return true; }
        int v = -1; foreach (int i in visible) if (rows[i].HasPos && (v < 0 || CostOf(rows[i], P) < CostOf(rows[v], P))) v = i;
        if (v >= 0) { dx = rows[v].X; dy = rows[v].Y; kind = "visible"; return true; }
        return false;
    }

    // R6o: the off-ore mine that costs the fewest extra tiles (ties: an unfilled secondary goal's ore first, then the nearer), and
    // Q2 on it. where: "target" (a goal target runs: only MinStart after it began and with more than Q2LeftTiles left to it),
    // "explore" (an exploration runs, after its minimum hold), "new" (choosing anew: a visible goal target nearer than the ore
    // goes first). Returns the pick (R6o-목표밖광석) or null.
    GatherPick HandOffOre(IList<GatherRow> rows, GatherFacts f, GatherScriptParams P, List<int> visible, Func<GatherRow, bool> usable,
        Func<int, string, string, string, string, GatherPick> take, string where, string doing)
    {
        if (!f.HandQ2 || f.FromAbove) return null;   // K3: no Q2 at a step the upper side decided
        float now = f.Now;
        bool targetRuns = where == "target";
        if (targetRuns)
        {
            if (now - CommitAt < P.Q2StartSeconds || !KeyTile(f.RunningKey, out float tx, out float ty)) return null;
            if (f.RunAt) { tx = f.RunX; ty = f.RunY; }   // rootfast 뿌리 남은 결함 하2 (rootfix3): what is left to a root group is to its root now, not to its first member (the key), as R6a's Detour
            if (Tiles(f.X, f.Y, tx, ty) <= P.Q2LeftTiles) return null;
        }
        bool hasDest = NextDest(rows, f, P, visible, targetRuns, out float dx, out float dy, out string dkind);
        int best = -1; float be = float.MaxValue, bd = float.MaxValue;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (!r.OffOre || r.Kind != "mine" || r.Explosive || !r.HasPos || !usable(r) || !f.BaseTrapped && BaseCut(r)) continue;   // G-1: not a cell of a base perimeter (any member's; trapped: as before)
            float d1 = Tiles(f.X, f.Y, r.X, r.Y);
            float extra = hasDest ? d1 + Tiles(r.X, r.Y, dx, dy) - Tiles(f.X, f.Y, dx, dy) : 2f * d1;
            bool better = best < 0 || extra < be - 0.01f || Math.Abs(extra - be) <= 0.01f && (r.Side && !rows[best].Side || r.Side == rows[best].Side && d1 < bd);
            if (better) { best = i; be = extra; bd = d1; }
        }
        if (best < 0) return null;
        if (where == "new") foreach (int i in visible) if (rows[i].Dist < bd) return null;   // the goal first
        var o = rows[best];
        var q = new GatherQ2Facts { BagEmpty = f.BagEmpty, GoalMissing = f.GoalMissing, AimedEnemy = f.AimedEnemy, HpFrac = f.MaxHp > 0 ? f.Hp / (float)f.MaxHp : 1f, Extra = be, Walls = 0, OreSeen = o.OreSeen };
        var a = AIGatherHand.Q2Rule(q, P);
        Q2Record(o, a, f, P, be, bd, dkind, doing);
        if (!a.Yes) return null;
        var h = _hand; h.OffSince = now; h.OffLast = now;
        return take(best, "R6o-목표밖광석", $"목표 밖 광석 {(o.Item == "" ? "?" : o.Item)}{(o.Side ? "(보조 목표)" : "")} — 가는 길에 {be:F1}칸 더 걸음(한도 {AIGatherHand.Limit(o.OreSeen, P):F0}칸, 보이는 같은 광석 {o.OreSeen}개, 갈 곳 {dkind}), 가방 빈 칸 {f.BagEmpty}", CatOffOre, o.Side ? "offore-side" : "offore");
    }

    // ---- 채집결함고침 3 (실기 15 h3 · h5 · h5l): resting while line 4 holds. Before, a Q1 'no' of line 4 (health below Q1Hp,
    // waiting to get back to Q1HpBack) went on like any 'no' (2-3): the exploration (R6c walk to new ground · R6d dig the
    // room's wall · R6e · R6f) and R5-기다리며탐험 (a known exit drawn anew at every area the run asked) — 179 of the 194
    // exploring picks of those three on-runs carried "줄 4"; h5l went out to 5/103 health, and five of the six two-exit
    // ping-pong runs of the on-runs (h3 ×3, h5l ×2; none in the off-runs) were these picks. Line 4 means "wait to heal",
    // so while it holds (HpLow and the last Q1 'no' was line 4, no trip held — the hysteresis of HpLow ends it at
    // Q1HpBack; a 'yes' clears NoLine) the script explores nothing: a running exploration is stopped (stop_action), else
    // another action that runs is kept (R5-하던일유지, as R5 does), else the wait row, else it stands (R5 with Nothing). 손규칙기본켬 검수 반영 중3: no request upward from a rest look (HandRestQuiet) — its start is a fact of the next report (RestNote).
    // Visible targets, the prep step, what comes by itself and the frame's rules (eat, retreat, fight) come first as before.
    // 개정 1 (검수 M2, HEAD 결정): the rest has an end — health that has not risen for AIGatherHand.RestNoRiseSeconds (60 s) gives the
    // rest up (the script explores as before) and says it upward once (HandDecide); the rest comes back only after health was
    // back at Q1HpBack. A later fall below Q1Hp rests again at once, also without a new Q1 (NoLine stays "4" for the goal:
    // 검수 좋음 4, intended — the GHF15 'again' scene holds it). And while it rests a healing food is eaten below Q1Hp
    // (HandRestEat, to Q1HpBack since 개정 2): before, line 4 began at 35 % but the frame's eating at 30 %, so 30 – 35 % stood minutes with food.
    internal bool HandRest => _hand.HpLow && _hand.NoLine == "4" && HeadKey == "" && !_hand.RestGaveUp;

    // once per look after HandQ1 (HpLow is this look's): whether the body rests, and the rest's clock
    bool HandRestNow(GatherFacts f, GatherScriptParams P, ref string stepNote)
    {
        var h = _hand; float now = f.Now;
        if (!h.HpLow) { h.RestGaveUp = false; h.RestTold = false; }
        if (!HandRest) { h.RestAt = -1f; return false; }
        float prevLook = h.RestLookAt;
        h.RestLookAt = now;
        if (h.RestAt < 0f)
        {
            h.RestAt = now; h.RestBest = f.Hp; h.RestRiseAt = now;
            // 검수 반영 중3: the rest is the body waiting to heal, a normal state — the upper LLM is told it as a fact of the next
            // report, not asked to re-plan (Decide: no request while HandRestPick answers)
            float frac = f.MaxHp > 0 ? f.Hp / (float)f.MaxHp : 1f;
            h.RestNote = $"채집 손 규칙 줄 4: 체력 회복을 기다리는 중 — 체력 {f.Hp}/{f.MaxHp}({frac * 100f:F0}%)이 {P.Q1HpBack * 100f:F0}%로 돌아올 때까지 탐험하지 않고 쉼(재계획 요청 아님; 체력이 {AIGatherHand.RestNoRiseSeconds:F0}초 동안 늘지 않으면 쉼을 풀고 알림)";
            return true;
        }
        // 검수 반영 중3: the seconds of the rest are not 'no progress' — the self-recovery's GlobalStallSeconds and the request
        // upward it brings do not count them (as the off-ore seconds, OffAccount)
        if (prevLook >= 0f && now > prevLook) { _gainAt += now - prevLook; _progressAt += now - prevLook; }
        // 개정 2 (재검수 좋음 2): health that fell (a hit) sets the most and the clock anew — the 60 s count from the health now
        if (f.Hp > h.RestBest || f.Hp < h.RestBest) { h.RestBest = f.Hp; h.RestRiseAt = now; }
        if (now - h.RestRiseAt < AIGatherHand.RestNoRiseSeconds) return true;
        h.RestGaveUp = true; h.RestTold = false; h.RestAt = -1f;
        h.RestGiveUpText = $"손 규칙 줄 4 쉼: 체력 {f.Hp}/{f.MaxHp}이 {AIGatherHand.RestNoRiseSeconds:F0}초 동안 늘지 않아 쉼을 풀고 하던 대로(탐험) 움직임 — 회복 음식 같은 회복 수단이 필요";
        stepNote += $" [손 규칙: 줄 4 쉼을 풂 — 체력이 {AIGatherHand.RestNoRiseSeconds:F0}초 동안 늘지 않음]";
        return false;
    }

    // while it rests: a healing food up to Q1HpBack, the rest's own end (개정 2, 재검수 좋음 1: before, only below Q1Hp — 35 – 50 %
    // stood minutes with food on a slow rise); the rest eats to Q1HpBack and ends there. 체력 먹기 2026-11-25: the frame's R3
    // runs first (the fit rule at any health — StepHealRule — and the emergency at EatHpStart); this eats when R3 ate nothing
    // (no food fits, or the fitting one heals over time while one runs). 검수 고침 (the user): the food that wastes least
    // (StepRestEat — not the first any more), whatever it wastes; while a heal over time runs it waits (the rest's health rises
    // meanwhile; another one would only replace it — game rule R18). Medicines and foods that lower health are never eaten.
    // The frame's gaps and 'no enemy within DangerTiles' hold as in R3.
    GatherPick HandRestEat(IList<GatherRow> rows, GatherFacts f, GatherScriptParams P, Func<GatherRow, bool> usable, Func<int, string, string, string, string, GatherPick> take)
    {
        float now = f.Now, hpFrac = f.MaxHp > 0 ? f.Hp / (float)f.MaxHp : 1f;
        if (hpFrac >= P.Q1HpBack || f.EnemyDist >= 0f && f.EnemyDist <= P.DangerTiles) return null;
        if (now - LastHealEatAt < P.HealEatGapSeconds || now - LastEatAt < P.EatGapSeconds) return null;
        var foods = new List<(int row, int heal, bool hot)>();
        for (int i = 0; i < rows.Count; i++) if (rows[i].Kind == "eat" && rows[i].Heal && !rows[i].Hurts && !rows[i].Medicine && usable(rows[i])) foods.Add((i, rows[i].HealHp, rows[i].HealsOverTime));
        int missing = Math.Max(0, f.MaxHp - f.Hp);
        int k = StepRestEat.Pick(foods, missing, f.HotPending, f.HotLeft, P.HotWaitSeconds);
        if (k < 0) return null;
        LastHealEatAt = now; LastEatAt = now;
        var x = foods[k]; int room = Math.Max(0, missing - Math.Max(0, f.HotPending));
        string heal = x.heal > 0 ? $"음식 회복 {x.heal}{(x.heal > room ? $"(넘치는 {x.heal - room})" : "")}" : "음식 회복 모름";
        return take(x.row, "R3-쉼중먹음", $"손 규칙 줄 4로 쉬는 중 체력 {f.Hp}/{f.MaxHp} — 쉬는 동안은 먹기 시작 {P.EatHpStart * 100:F0}%를 기다리지 않고 쉼 끝 {P.Q1HpBack * 100:F0}%까지 먹음(맞는 음식이 없으면 넘침이 가장 적은 것, 지속 회복이 도는 동안은 기다림): 잃은 체력 {missing}, {heal}", CatEat, "");
    }

    GatherPick HandRestPick(IList<GatherRow> rows, GatherFacts f, GatherScriptParams P, int cont, int wait, Func<int, string, string, string, string, GatherPick> take, GatherPick pick, string notes, string stepNote)
    {
        float hpFrac = f.MaxHp > 0 ? f.Hp / (float)f.MaxHp : 1f;
        string why = $"손 규칙 줄 4: 체력 {f.Hp}/{f.MaxHp}({hpFrac * 100f:F0}%)이 {P.Q1HpBack * 100f:F0}%로 돌아오기를 기다림 — 그동안 탐험하지 않음" + notes;
        pick.Nothing = true;
        _hand.RestPickAt = f.Now;   // 검수 반영 중3: no request upward from this look (Decide, HandDecide — HandRestQuiet)
        string rk = f.RunningKey ?? "";
        // what moves the body or digs is stopped: the exploration, a walk (travel), any dig (개정 1, 검수 좋음 2: R6d's wall of
        // the room, a remembered trip left out by a leave-out), the trip line 4 let go (검수 I2), an off-ore mine (no Q2 while resting)
        bool moving = rk != "" && (CommitCat == CatExplore && rk == CommitRunKey || rk.StartsWith("travel:", StringComparison.Ordinal) || rk.StartsWith("dig:", StringComparison.Ordinal)
            || HandLetGo(rk) || CommitCat == CatOffOre && rk == CommitRunKey);
        if (moving)
        {
            int stop = -1; for (int i = 0; i < rows.Count; i++) if (rows[i].Kind == "stop_action") { stop = i; break; }
            if (stop >= 0) { ClearCommit(); return take(stop, "R5-체력기다림", why + " — 하던 이동·파기를 멈춤", null, ""); }
        }
        else if (cont >= 0 && rk != "") return take(cont, "R5-하던일유지", why + " — 하던 일(이동·파기 아님)은 이어 감", null, "");   // as R5 keeps another action that runs
        if (wait >= 0) return take(wait, "R5-체력기다림", why, null, "");
        pick.Rule = "R5-체력기다림"; pick.Why = why + stepNote; Count(pick.Rule);
        return pick;
    }

    // R6o-챙기기계속: the off-ore mine that runs, while its bag / enemy / health lines still hold; else it is let go (no failure)
    GatherPick HandOffKeep(IList<GatherRow> rows, GatherFacts f, GatherScriptParams P, int cont, Func<int, string, string, string, string, GatherPick> take)
    {
        float now = f.Now;
        int i = -1; for (int k = 0; k < rows.Count; k++) if (rows[k].ExKey == CommitKey) { i = k; break; }
        var q = new GatherQ2Facts { BagEmpty = f.BagEmpty, GoalMissing = f.GoalMissing, AimedEnemy = f.AimedEnemy, HpFrac = f.MaxHp > 0 ? f.Hp / (float)f.MaxHp : 1f, OreSeen = i >= 0 ? rows[i].OreSeen : 0 };
        var a = AIGatherHand.Q2Rule(q, P);
        if (a.Yes) return take(cont, "R6o-챙기기계속", $"목표 밖 광석({CommitKey})을 마저 캠", null, CommitTier);
        if (i >= 0) Q2Record(rows[i], a, f, P, 0f, 0f, "-", "R6o-챙기기계속");
        ClearCommit(); OffStop(now);
        return null;
    }

    void Q2Record(GatherRow o, HandAnswer a, GatherFacts f, GatherScriptParams P, float extra, float walk, string dest, string doing)
    {
        var h = _hand; string key = o.ExKey ?? "", now2 = (a.Yes ? "yes" : "no") + " " + a.Line;
        string was = h.Last.TryGetValue("Q2|" + key, out var w) ? w : null;
        if (was == now2) return;
        h.Last["Q2|" + key] = now2;
        if (a.Yes) h.Q2Yes++; else h.Q2No++;
        var rec = new HandRecord { Q = "Q2", Key = key, Ans = a.Yes ? "yes" : "no", Line = a.Line, Was = was == null ? "-" : was.Substring(0, was.IndexOf(' ')) };
        rec.Add("item", o.Item); rec.Add("side", o.Side ? 1 : 0); rec.Add("seen", o.OreSeen); rec.Add("walk", walk); rec.Add("extra", extra); rec.Add("limit", AIGatherHand.Limit(o.OreSeen, P));
        rec.Add("walls", 0); rec.Add("dest", dest); rec.Add("bag", f.BagEmpty); rec.Add("keep", Math.Max(P.Q2Bag, f.GoalMissing));
        rec.Add("aimed", f.AimedEnemy >= 0f ? AIGatherHand.F(f.AimedEnemy) : "-"); rec.Add("hp", f.Hp + "/" + f.MaxHp); rec.Add("pick", f.PickDur); rec.Add("doing", doing); rec.Add("have", f.GoalCount); rec.Add("left", f.GoalLeft);
        h.Out.Add(rec);
    }

    // 검수 I2: R5's "keep what runs" is not the trip the hand rules let go
    bool HandLetGo(string runningKey) => _hand.LetGoRun != "" && runningKey == _hand.LetGoRun;

    string HandNote() => _hand.AskAt >= 0f && _hand.AskText != "" ? " " + _hand.AskText + "." : "";
    // 손규칙기본켬 검수 반영 중3: this look is line 4's rest (HandRestPick answered it) — no request upward from it: not the R5
    // 'nothing to do' one (Decide), not the self-recovery one, not the line 1 · 4 bundle (HandDecide). The give-up of the rest
    // (health that did not rise for RestNoRiseSeconds) is told on the look after it, which is no rest look
    internal bool HandRestQuiet(float now) => _hand.RestPickAt == now;
    // the rest's start fact, once (the wiring puts it into the upper LLM's next report: AIPlanner.AddEvent)
    public string TakeRestNote() { string n = _hand.RestNote; _hand.RestNote = null; return n; }
}
