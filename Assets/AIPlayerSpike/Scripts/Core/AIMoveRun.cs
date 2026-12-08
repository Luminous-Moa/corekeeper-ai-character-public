// AIMoveRun — the move / exploration area's own rules (이동·탐험 스크립트 설계 2026-11-13, 2장; 커밋 4: the exploration step).
// Unity-free (core-tests MV, MVH). The third area of the step scripts' frame (Core/AIStepScript.cs: gather, craft, move).
//
// While an exploration step runs, the brain hands its built choices here as rows
// (AIBrain.MoveScript.cs) and one row is picked by code instead of by the decision model. The first rule that holds wins
// (설계 2-4):
//   R1 · R3 · R4      the frame's interrupts (danger → retreat, low health → eat, hungry → eat)
//   M-최소유지          what was started is kept MinHoldSeconds
//   M-탐험계속          the exploration the script started runs and no exit question waits for an answer
//   M-갈래유지 · M-걸어서새곳   walk to new ground: the held head's way, or the lowest score (MoveScriptState.ExploreStep —
//                       the rules the gather script uses, under the move area's names)
//   M-포기한땅뿐         … but not through an exit that only leads back into the room stood in before, to ground given up
//   M-파서새곳 · M-파서나감     dig to new ground / out to known ground (no walk to new ground; or digging first after a wander,
//                       the third self-recovery step, the watch's "moves without getting anywhere")
//   M-가본출구          a known exit, KnownExitTries times
//   folding (2-4-1)    nothing left: said upward as facts once per ReplanGapSeconds; meanwhile M-기다리며걸음 (a known exit inside
//                       seen ground; not in danger, not back into the room before), M-하던일유지, M-탐색멈춤 (a run that only
//                       stands is stopped — 2-3 0-1), M-기다림
// A halt of the running exploration (TravelSkill stops without ending: 설계 2-3; the place that halted it tells its kind) is handed
// here the moment it halts (Take: AIWayLayer, in charge or away) and leaves its memory at the next look, before the next exit is
// picked (EndNote) — late after time away, dropped when old and the body moved off (MoveRunParams.HeldEndMaxSeconds).
// The failures are the member's failure memory's (Core/AIWayMemory.cs; MoveFacts.Way — the same memory whatever the goal):
// a halt, a failed walk, no progress, ground given up, a blind dig's failure are noted there from the look that handles them
// (a dead end and a loop the way layer noted when it halted: their time starts again here). The rows the rules choose by code
// (an exit, a dig) are asked (WayOk: Skip leaves the row out, kept in the pick's MemSkips with the seconds left); the
// destination walk is a named place — never left out, its past failures said (NamedFacts, and one line upward). The leave-out
// table (StepScriptState) keeps what is no failure of a place: the wander watches, enemies near, the map's dead-end corridor,
// the pick not started, the other commits' failures, a destination walk's rest within the step, the fight spot's deferral.
// Self-recovery (2-0): progress is newly seen cells or MoveTiles moved; StallSeconds without it notes the exploration's
// place as no progress (StallExcludeSeconds) and steps on; from the third step (or the watch's travel-like repeat) digging is looked
// at first; GlobalStallSeconds without a new cell counts as the limit (upward). Stops of a run that only stands in a row with nothing
// said upward for StopChainSeconds are said upward too (실기 2 점검표 44: new cells kept coming, so no count ran out).
// 커밋 5 — goto · home · the grave (설계 2-5; Step = Goto / Home / Grave): after the interrupts
//   M-목적지도착동작      the step's grave in view is opened
//   M-무덤뒤정리         (사용자 결정 바꿈 2) the grave recovered: the bag sorted once, the hotbar put back (the wiring's BagTidySkill;
//                       the step's end waits for it: AIBrain.MoveScriptGraveTidyHolds)
//   M-가던길계속          the destination walk the script started (or one it found running) goes on
//   M-목적지로           the destination walk (a way breaking more than BreakMaxWalls walls: new ground
//                       toward the destination first)
//   M-목적지쪽탐험 · M-목적지쪽파기   no known way: the exploration rules with the destination in the walk-new score (2-1의 5),
//                       then digging (the map verdict's digs, built for these steps too: MoveStepRules.DestDigs)
//   said upward: "{가기|귀환|무덤}: … 아는 길 없음 …" when nothing is left
//   (사용자 결정 2026-11-15) the fence: exploration rows past the nearest + DriftTiles are not picked; the body past it is
//                       said upward once per crossing ("… 에서 멀어짐 — 가장 가까웠던 N칸에서 지금 M칸")
//   the places run away from in a fight (the failure memory's Fled records, Core/AIWayMemory.Fled.cs, filled from the combat
//                       script's Released; AIWayMemory.Crossing): an explore row whose
//                       way crosses one is left out until its gate opens (or its deferral ends); going back with health under
//                       the gate's top a healing food is eaten first, once (M-돌아가기전먹기); a second flight there is said upward;
//                       a deferral leaves out the exploration the rules committed to, not the destination walk
// Not here: follow, the fight's Taken.
using System;
using System.Collections.Generic;

// Why the running exploration stands (AITravel's TravelSkill.Halt — the places of 설계 2-3's table)
public enum MoveHalt
{
    None,
    Gone,            // 1  the chosen exit is no longer an exit of the room (TakeReserved)
    NavFail,         // 2  the walk failed (the navigator)
    DarkEdge,        // 4  at the end of the chosen unseen side nothing more comes into view
    SideNone,        // 5  the chosen unseen side is seen to its end and no passage goes on
    SideMany,        // 5  … and several passages go on
    ArrivedNothing,  // 6  arrived at the chosen exit and nothing goes on from it
    Lost,            // 7  the cell stood on is neither a seen corridor nor a room
    DarkWay,         // 8  the corridor ahead is not seen (the edge of the seen cells)
    Fork,            // 9  the corridor forks
    Loop,            // 10 the corridor comes round to where it was
    DeadEnd,         // 11 the corridor ends
    // 막힘 말 나누기 (사용자 결정 2026-11-15, gpt막힘조사 ③): 2 again, told apart — the analysis changed while crossing and the
    // chosen exit is not found in it again (AITravelRules.RelostReason); no wall or collision was read. The exit is left out
    // FailExcludeSeconds, as for Gone
    Relost,
}

// The move area's own numbers. The exploration's numbers proper are MoveScriptParams (shared with the gather script: a
// public field added there is one of GatherScriptParams too); what only this area reads is here.
public sealed class MoveRunParams : MoveScriptParams
{
    public float LostAgainSeconds = 30f;           // 2-3 7: a second 'cell not confirmed' halt within this is handled like a failed walk
    public int NavFailDig = 2;                     // 2-3 2: the same exit's walk failed this many times in a row: digging is looked at first
    // A halt held for the next look (MoveRunState.Take) older than HeldEndMaxSeconds from when it halted is dropped
    // (a SideNone not, while the body is near where it halted); digging first only within HeldEndDigTiles of it (= MoveTiles) or in
    // the same space; at most HeldEndMax held (the oldest dropped)
    public float HeldEndMaxSeconds = 300f, HeldEndDigTiles = 12f; public int HeldEndMax = 8;
    // 실기 2 점검표 44 (B3 ex2-a t=445.3~580.2: M-탐색멈춤 five times in room 240 and the corridor beside it, 134.9 s with no
    // request upward — a few new cells on every walk, so no count ran out; 검수 review-risk12 (2) (c): ~140 s from a look gap
    // of 6 s): stops of a run that only stands (M-탐색멈춤 '서서 기다리기만 하는 탐색을 멈춤', 2-3 0-1 — not the stops of an exit a
    // self-recovery step let go: those count as steps) each within StopChainLinkSeconds of the one before are one chain; a chain of at least two
    // stops with no request upward since its first one is said upward once StopChainSeconds have passed from its first stop
    // (still at most once per ReplanGapSeconds). Rooms are not read: 5 of the live run's 9 stops stood on a corridor (room 0).
    // A fight between the stops does not break the chain (검수 review-stopgap 1: B3 ex2-a had COMBAT MODE 476.9~489.6 and
    // 554.5~558.4 inside it — Away() every frame of a fight): only StopChainLinkSeconds, a request upward and a new goal (a new state) do
    public float StopChainLinkSeconds = 60f, StopChainSeconds = 60f;
    // ---- goto · home · the grave
    public float ArriveGainTiles = 2f;             // 2-0: progress of these steps — the planned way (else the straight line) to the destination shorter by more than this than at the last progress, fewer walls left on it, or a newly seen cell
    public int BreakMaxWalls = 4;                  // 2-5-1: a way that breaks more walls than this (= the map verdict's DigMaxWalls): a walk to new ground toward the destination first
    public float DestTiles = 1f;                   // 2-1의 5: the walk-new score adds the straight line from an exit's new ground to the destination, times this
    // Grave recovery is followed by one bag sort; the step's end waits at most this long.
    public float GraveTidyHoldSeconds = 20f;
    // 재검수 3 고치면 좋음: the way planned with someone else's walls closed is taken only within AIDetonateRules.AvoidWayOk of the
    // plain way (the way round explosive walls' limit: + AvoidExtraTiles); longer — as if there were none (the break-through test)
    // 사용자 결정 2026-11-15 "1. 고치자" (커밋 5 실기 ⑥b·⑤: with no way in, the walk-new score always found an outlet on open
    // ground and the body went 48~66 tiles from the destination, the upward fact late or never): the step remembers the
    // nearest the body came to its destination (straight line). An exploration row (walk / dig / known exit — its new ground,
    // else its gate) farther than nearest + DriftTiles and farther than the body now is not picked (a dest step's fence: rows
    // back toward the destination stay pickable from beyond it); a running exploration of the script whose target is such is
    // let go. The body farther than nearest + DriftTiles (a fight, a long way round) is said upward once per crossing; back
    // within nearest + DriftTiles - ArriveGainTiles the crossing is over. <= 0: 울타리 비활성
    public float DriftTiles = 16f;
    // 사용자 결정 2026-11-15 "파고 들어가게 고치자" (gpt막힘조사 findings.md: the map verdict's digs reach only seen ground within 4
    // walls and 30 steps, the unlimited way out opened only with the no-progress watch — "그런 걸 뚫고 가는 게임이야 이건"): with no
    // new ground on foot and no verdict dig, an exploration (or a dest step's 'no known way' exploration) is offered digs into
    // ground not seen yet — the watch's way out (AIBrain.DigOutSteps, a remembered exploration end by a planned way through
    // walls) opened for it, at most DigBlindMaxWalls walls and DigBlindMaxWalkTiles walked tiles on the way (not the verdict's 30).
    // <= 0: 미탐 파기 비활성
    public int DigBlindMaxWalls = 16;
    public int DigBlindMaxWalkTiles = 80;
    public static readonly MoveRunParams Default = new MoveRunParams();
    public static MoveRunParams For(string memberId) => Default;
}

public sealed class MoveRunFacts : MoveFacts
{
    public GoalKind Step = GoalKind.Explore;
    public int Room;                   // the id of the room the body stands in (AITravel.AreaId; 0: a corridor, or not known)
    public bool Standing;              // the travel that runs stands (halted, or waiting for its exit answer): no "continue" is offered
    public bool DestJudged;            // the destination lies in the decision window and the build offers no walk there (its 'no known way' judged)
    // A goto / home / grave step (the wiring fills these for those steps only)
    public bool HasDest; public float DestX, DestY;   // the destination (goto: the place's centre, home: the base, the grave: its tile)
    public string DestLabel = "", DestWhy = "";        // its name, and why the build offers no walk there ("" not known)
    public bool TidyOwed;              // the grave was recovered and the one bag sort waits
    // 검수 1 K1: a destination walk that runs (its rows are not in the build then) — the tiles left on the plan it follows
    // (from the plan tile nearest the body), the walls left on it, the walls it broke so far (TunnelSkill); -1 none / not known
    public int WalkLeft = -1, WalkWallsLeft = -1, WallsMined = -1;
    // 못 본 곳 파기: the build's search for the digs into ground not seen yet still runs (its rows come at a later build — nothing
    // is said upward meanwhile); why the build has none ("" none asked / some offered)
    public bool BlindPending; public string BlindNote = "";
    public float BlindRoundFor = -1f;           // 호스트문채집 검수 2 N2: the build is in a round of the blind ends with none offered yet (the ends in the fence not all seen): for how long (s); -1: no round open
}

// 검수 4 K1: a row of the move rules' own. Explosive: a dig (not the map verdict's) whose planned way breaks an explosive wall —
// the build's hazard fact on it (AIWallRisk.Note; no way round was offered). Never picked: the rules do not read the text
// the decision model read (the gather script's GatherRow.Explosive, without its lighting)
public sealed class MoveRunRow : MoveRow
{
    public bool Explosive;
    // A goto / home / grave step's rows (the wiring fills them; -1 / null: not known)
    public bool Dest;                  // a walk to the destination: a goal dig (progress, not the map verdict's, not a way out)
    public int DestSteps = -1, DestWalls = -1;
    public WayValue? Way;
    public int OthersWalls; public string OthersAt = "";
    public bool OthersRound;
    public string ViaDoor = "";                  // 호스트 문 (사용자 결정 2026-11-15): the first door someone else placed the way opens, passes and closes "(x,y)" ("" none)
    public bool Blind;                           // 못 본 곳 파기 (MoveRunParams.DigBlindMaxWalls): a dig into ground not seen yet (a way out row, DigOut)
}

// One held halt as a look dealt with it — its kind, whose run, dealt with after time away (Late), digging first set
// or not for being far, the way back out kept (the failure memory's record is per way out), dropped for its age; the exit left
// out and how long, the head given up and how long (0 for either: past FloorSeconds until its ground changes). The wiring logs the dropped ones; the report's
// later rework reads these
public sealed class EndDone
{
    public MoveHalt Kind; public bool Mine, Late, DigFirst, DigFirstSkippedFar, WayBackOut, Dropped;
    public string HaltId = "", ExitOut = ""; public float Age, ExitOutSeconds, HeadSeconds; public (float x, float y)? HeadGivenUp;
}

public enum DestStateKind
{
    None = 0,
    Known = 1,
    Held = 2,
    Resting = 3,
    NoWay = 4,
    Unknown = 5,
}

public readonly struct DestFence
{
    public readonly bool Active;
    public readonly float Nearest;
    public readonly float Now;
    public readonly float Limit;
    public readonly int FencedExits;

    public DestFence(bool active, float nearest, float now, float limit, int fencedExits)
    {
        Active = active;
        Nearest = nearest;
        Now = now;
        Limit = limit;
        FencedExits = fencedExits < 0 ? 0 : fencedExits;
    }
}

public sealed class DestState
{
    public DestStateKind Kind;
    public WayValue? Way;
    public int MaxWalls;
    public string RestKey = "";
    public float RestUntil;
    public int Explores;
    public int Digs;
    public float DistNow;
    public string Why = "";
    public int GivenUpExits;
    public bool NewExitsAllFenced;
    public DestFence Fence;
}

public static class DestStateWords
{
    public static string HeldWay(DestState st)
    {
        if (st == null || !st.Way.HasValue) return "";
        var w = st.Way.Value;
        if (w.IsPartial) return WayWords.Describe(w);
        return $"아는 길 {w.KnownTiles}칸·부술 벽 {w.KnownWalls.Total}개";
    }

    public static string ReplanHead(string sw, string where, DestState st, string far, string restPlace = "", string restDetail = "")
    {
        if (st == null) return $"{sw}: {where}까지 아는 길 없음.{far}";
        switch (st.Kind)
        {
            case DestStateKind.Held:
                return $"{sw}: {where}까지 {HeldWay(st)} 길이 있으나 부술 벽이 한도 {st.MaxWalls}개를 넘어 미룸 — 먼저 보려던 목적지 쪽 새 곳 출구도 고를 수 없음. 목적지 쪽 탐험 {st.Explores}번, 파기 {st.Digs}번 해 봄.{far}";
            case DestStateKind.Unknown:
                return $"{sw}: {where}는 판단 창(반경 {AIWindowLeg.Radius}칸) 밖이라 지금 길을 알 수 없음{(st.Why != "" ? "(" + st.Why + ")" : "")}. 목적지 쪽 탐험 {st.Explores}번, 파기 {st.Digs}번 해 봄.{far}";
            case DestStateKind.Resting:
                return $"{sw}: {where}로 가는 길({restPlace})이 실패해 잠시 쉬는 중({restDetail}) — 다른 목적지·새 탐색 후보가 없어 쉼이 끝날 때까지 대기.{far}";
            default:
                return $"{sw}: {where}까지 아는 길 없음{(st.Why != "" ? "(" + st.Why + ")" : "")}. 목적지 쪽 탐험 {st.Explores}번, 파기 {st.Digs}번 해 봄.{far}";
        }
    }

    public static string WaitTail(DestState st, int resting)
    {
        if (resting != 0 || st == null) return "";
        switch (st.Kind)
        {
            case DestStateKind.Held: return $" 목적지까지 {HeldWay(st)} 길은 미뤘고";
            case DestStateKind.Unknown: return $" 목적지는 판단 창(반경 {AIWindowLeg.Radius}칸) 밖이라 지금 길을 알 수 없고";
            default: return " 목적지까지 아는 길이 없고";
        }
    }
}

public sealed class MoveRunPick : MovePick
{
    public bool Nothing;               // nothing the rules can do by themselves (said upward)
    public string Halt = "";           // the halt of the rules' own run whose memory this look left ("" none)
    public readonly List<EndDone> EndsDone = new List<EndDone>();   // the held halts this look dealt with (dropped ones too)
    public bool Tidy;                  // start the bag sort after the grave (the wiring's BagTidySkill; Index -1)
    public string DestRest = "";       // the known way to the destination left out for a while (its key, why, seconds left; "" none)
    public DestState DestState;
    public bool DestRowExcluded;
    public bool DestRestWait => DestState != null && DestState.Kind == DestStateKind.Resting;
    public string DestRestKey => DestState != null ? DestState.RestKey : "";
    public float DestRestUntil => DestState != null ? DestState.RestUntil : 0f;
    public string OthersAt = "";       // a way left out because it breaks a wall someone else made — the first such wall "(x,y)" ("" none)
    // the named destination's past failures (the walk is not left out for them)
    public readonly List<WayFact> NamedFacts = new List<WayFact>();
}

// 사용자 결정 2026-11-14 (바꿈 2): the one bag sort after a grave's recovery and putting back what it took out of the hotbar.
// The sort is the game's (AIInventoryBulk sort_bag: the same items merged first, then by kind; the hotbar 0~9 is skipped in the
// order, but merging may move a hotbar stack into a bag stack). Unity-free (core-tests MVG).
public struct BagSlot { public int Slot, Id, Variation, Amount; public BagSlot(int slot, int id, int variation, int amount) { Slot = slot; Id = id; Variation = variation; Amount = amount; } }
public struct TidyMove { public int From, To, Count; public bool Swap; public override string ToString() => $"{From}->{To}x{Count}{(Swap ? " swap" : "")}"; }
public static class MoveTidyRules
{
    // the existing condition (AIInventoryBulk.Stale sort_bag: '정렬할 가방 물품(핫바 밖)이 2개 미만'): fewer items outside the hotbar — no sort
    public const int MinSortItems = 2;
    public static bool SortWanted(int itemsOutsideHotbar) => itemsOutsideHotbar >= MinSortItems;
    // What goes back: every hotbar slot [hotbarFrom, hotbarTo) of `before` whose item is gone from it (or fewer of it) after the
    // sort, from the slot outside the hotbar holding the most of that item (variation too). Into an empty slot or onto its own
    // stack: the missing count (at most what is there); a slot holding something else now: the whole slots are exchanged.
    // An item no longer carried is not brought back (nothing to move).
    public static List<TidyMove> Restore(IList<BagSlot> before, IList<BagSlot> now, int hotbarFrom, int hotbarTo)
    {
        var res = new List<TidyMove>();
        var at = new Dictionary<int, BagSlot>(); foreach (var s in now) at[s.Slot] = s;
        var taken = new Dictionary<int, int>();
        bool Hot(int slot) => slot >= hotbarFrom && slot < hotbarTo;
        foreach (var b in before)
        {
            if (!Hot(b.Slot) || b.Id == 0 || b.Amount <= 0) continue;
            at.TryGetValue(b.Slot, out var n);
            bool same = n.Id == b.Id && n.Variation == b.Variation;
            int need = same ? b.Amount - n.Amount : b.Amount;
            if (need <= 0) continue;
            int src = -1, left = 0;
            foreach (var s in now)
            {
                if (Hot(s.Slot) || s.Id != b.Id || s.Variation != b.Variation) continue;
                int l = s.Amount - (taken.TryGetValue(s.Slot, out int t) ? t : 0);
                if (l > left) { left = l; src = s.Slot; }
            }
            if (src < 0) continue;
            if (same || n.Id == 0) { int c = Math.Min(need, left); res.Add(new TidyMove { From = src, To = b.Slot, Count = c }); taken[src] = (taken.TryGetValue(src, out int t0) ? t0 : 0) + c; }
            else { res.Add(new TidyMove { From = src, To = b.Slot, Count = 1, Swap = true }); taken[src] = int.MaxValue / 2; }
        }
        return res;
    }
}

public sealed class MoveRunState : MoveScriptState
{
    bool _has; float _newAt, _ax, _ay; int _seen = -1;
    string _navKey = ""; int _navN; float _lostAt = -999f;
    public int Halts;
    public readonly SortedDictionary<string, int> ByHalt = new SortedDictionary<string, int>(StringComparer.Ordinal);

    // ---- the failure memory (MoveScriptState: the member's, what is known, this look's answers)
    static readonly WayAskFor RowAsk = new WayAskFor { Reasons = AIWayMemory.NonFarmDigReasons };   // a zero-step start is barred where it is offered (AITravel.RestartOffered)
    static int Round(float v) => (int)Math.Round(v);
    // the failure memory's place of a key the rules left out ("exit:x,y" — the gate, its way out not known; a dig — its cell)
    static WayPlace PlaceOf(string key) => WayNotes.PlaceOfKey(key);
    // a record for the key's place is live at `now` by its time (a look at the memory only — nothing let go); the tests read it (core-tests
    // MV · MVG · MVL1: "left out" by the leave-out table or the memory)
    public bool WayLeftOut(string exKey, float now) => Way.Peek(PlaceOf(exKey), now) != null;
    // the destination of the step (rounded), for the destination walk's failures
    int _destTX, _destTY; bool _destT;
    // the evidence of a halt's side (SideNone · DarkEnd): the ring around the cell it stood on and the last cell of the chosen side
    // walked to (when known), its cells' states kept
    WayEvidence SideEv(float now, (int x, int y) at, (int x, int y)? sideEnd)
    {
        var me = NowAt(now); var ev = WayRing.Of(me, sideEnd.HasValue && !sideEnd.Value.Equals(at) ? new[] { at, sideEnd.Value } : new[] { at }, Way.P.SideRing, true);
        ev.From = me.Body; ev.FromKnown = WayNowAt.BodyKnown(me); ev.FromRoom = me.Room;
        return ev;
    }

    // 실기 2 점검표 44: the chain of stops not said upward (MoveRunParams.StopChainSeconds) — its first and last stop, how many
    float _chainFirst = -999f, _chainLast = -999f; int _chainN;

    public MoveRunState(uint seed) : base(seed) { }

    // ---- 커밋 5: goto · home · the grave
    public const string CatDest = "dest", TidyKeyHead = "bagtidy:";
    public static bool IsDest(GoalKind k) => k == GoalKind.Goto || k == GoalKind.Home || k == GoalKind.Grave;
    public static string StepWord(GoalKind k) => k == GoalKind.Goto ? "가기" : k == GoalKind.Home ? "귀환" : k == GoalKind.Grave ? "무덤" : "탐험";
    // A running walk the build makes for a destination (AIPlaces Go / AIBase home walk / grave WalkTo).
    public static bool DestWalkKey(string key) => !string.IsNullOrEmpty(key) && key.StartsWith("dig:", StringComparison.Ordinal);
    // 2-0: the anchors of the destination's progress (the value at the last progress: a slow approach adds up)
    float _destLine = -1f; int _destPlan = -1, _destWalls = -1;
    public int DestExplores, DestDigs;
    // a fled place newly left out for a while (a second flight, a boss's first): the exploration the rules were committed to is left
    // out until the deferral ends (the record's time left); a destination walk goes on (a named place)
    void DeferCommit(float now, WayFail spot)
    {
        if (CommitCat == CatDest) return;
        if (CommitKey != "" && CommitCat == CatExplore) Exclude(CommitKey, now + Math.Max(0f, spot.Ev.Fled.DeferUntil - now), "싸운 자리 미룸");
        ClearCommit();
    }
    // why a row is left out for a fled place ("" not): only explore / travel_turn rows the code chooses (AIWayMemory.AskFled: a
    // goto / home / grave step keeps its rows through a spot whose deferral is over — the gate is the exploring's)
    string SpotOut(MoveRow r, MoveRunFacts f, bool gate, bool dest, float now)
    {
        if (Way.FledSpots.Count == 0 || !(r.Kind == "explore" || r.Kind == "travel_turn")) return "";
        return Way.AskFled(WayChooser.Code, dest, f.X, f.Y, r.X, r.Y, gate, now, FightSpotParams.Default, out string why).Skip ? why : "";
    }
    bool DestCloser(MoveRunFacts f, IList<MoveRow> rows, MoveRunParams P)
    {
        bool better = false;
        if (f.HasDest)
        {
            float line = Tiles(f.X, f.Y, f.DestX, f.DestY);
            if (_destLine < 0f) _destLine = line; else if (line < _destLine - P.ArriveGainTiles) { better = true; _destLine = line; }
        }
        int plan = -1, walls = -1;
        foreach (var r in rows)
        {
            if (!(r is MoveRunRow d) || !d.Dest) continue;
            if (d.Way.HasValue)
            {
                var rw = d.Way.Value;
                if (rw.Reaches && rw.Cut == WayCut.None)
                {
                    plan = rw.KnownTiles;
                    walls = rw.KnownWalls.Total;
                }
            }
            else { plan = d.DestSteps; walls = d.DestWalls; }
            break;
        }
        // 검수 1 K1: while the walk runs its rows are not built — the plan the running walk follows says it (TunnelSkill)
        if (plan < 0 && f.WalkLeft >= 0) plan = f.WalkLeft;
        if (walls < 0 && f.WalkWallsLeft >= 0) walls = f.WalkWallsLeft;
        if (plan >= 0) { if (_destPlan < 0) _destPlan = plan; else if (plan < _destPlan - P.ArriveGainTiles) { better = true; _destPlan = plan; } }
        if (walls >= 0) { if (_destWalls < 0) _destWalls = walls; else if (walls < _destWalls) { better = true; _destWalls = walls; } }
        if (f.WallsMined >= 0)
        {
            if (f.RunningKey != _destMinedKey) { _destMinedKey = f.RunningKey ?? ""; _destMined = f.WallsMined; }   // another walk: its own count
            else if (f.WallsMined > _destMined) { better = true; _destMined = f.WallsMined; }
        }
        return better;
    }
    int _destMined = -1; string _destMinedKey = "";
    string _destRestSaidKey = ""; float _destRestSaidUntil = -1f;
    // 사용자 결정 2026-11-15 (MoveRunParams.DriftTiles): the nearest the body came to this destination, the line now, the crossing
    // and its fact not said yet; the target of the exploration the script took (its new ground, else its gate)
    float _nearLine = -1f, _nearDX, _nearDY, _lineNow = -1f; bool _driftOn, _driftSay;
    float _commitTX, _commitTY; bool _commitHasT;
    public float NearLine => _nearLine;
    public bool DriftOn => _driftOn;
    public int DriftSays;
    // 막힘 말 나누기 (사용자 결정 2026-11-15, gpt막힘조사 ④-2): the upward fact says the map verdict's range for 'dig to new ground'
    // (AIExploreJudge: seen ground within DigMaxWalls walls and DigMaxSteps steps, walking included) — not 'nothing to dig anywhere'
    public static readonly string DigRange = $"지도 판정(본 땅까지 벽 {AIExploreJudge.DigMaxWalls}개·걸음 포함 {AIExploreJudge.DigMaxSteps}칸 안)으로 ";
    public int BlindDigs; bool _commitBlind;   // 못 본 곳 파기: picked so far; the running pick is one
    static (float x, float y) RowTarget(MoveRow r) => r.HasFrontier ? (r.FX, r.FY) : (r.X, r.Y);
    bool Fenced(float tx, float ty, MoveRunFacts f, MoveRunParams P)
    {
        if (P.DriftTiles <= 0f || _nearLine < 0f || !f.HasDest) return false;
        float d = Tiles(tx, ty, f.DestX, f.DestY);
        return d > _nearLine + P.DriftTiles && d > _lineNow;   // (= d > MoveBlindRules.FenceLine(_nearLine, _lineNow, P): the build's fence)
    }
    // 호스트문채집 검수 1 M2: the fence the build (AIBrain.MoveScriptBlindQueue) leaves the blind ends past — this rule's, with the body
    // where the build stands it (bodyLine: its line to the destination now); a destination other than the one the nearest is kept
    // for starts anew from the body, as DriftLook does. -1: no fence
    public float BuildFence(float dx, float dy, float bodyLine, MoveRunParams P)
    {
        float near = _nearLine < 0f || Tiles(dx, dy, _nearDX, _nearDY) > 0.5f ? bodyLine : Math.Min(_nearLine, bodyLine);
        return MoveBlindRules.FenceLine(near, bodyLine, P);
    }
    bool DriftAway(MoveRow r, MoveRunFacts f, MoveRunParams P)
    {
        if (!(r.Kind == "explore" || r.Kind == "travel_turn" || r.Kind == "dig" && !(r is MoveRunRow d && d.Dest))) return false;
        var t = RowTarget(r);
        return Fenced(t.x, t.y, f, P);
    }
    // an exploration row the step may pick: usable and, in a dest step, not past the fence
    bool ExploreUsable(MoveRow r, Func<MoveRow, bool> usable, bool dest, MoveRunFacts f, MoveRunParams P) => usable(r) && !(dest && DriftAway(r, f, P));
    // a walking exit to new ground the step may pick: not the way in, not past the fence, and not one that only leads back to
    // ground given up (M-포기한땅뿐) — the exits ExploreStep's walk to new ground takes from
    bool NewExitPickable(MoveRow r, Func<MoveRow, bool> usable, bool dest, MoveRunFacts f, MoveRunParams P)
        => (r.Kind == "explore" || r.Kind == "travel_turn") && !r.Entrance && r.ExitMark == AIExploreJudge.ExitNew && ExploreUsable(r, usable, dest, f, P)
           && !BackToGivenUp(r, f.Now, P, out _);
    // each look of a dest step: the nearest (a new destination starts anew), the crossing; "" or the note of a let-go run
    string DriftLook(MoveRunFacts f, MoveRunParams P)
    {
        if (P.DriftTiles <= 0f || !f.HasDest) return "";
        float line = Tiles(f.X, f.Y, f.DestX, f.DestY);
        if (_nearLine < 0f || Tiles(f.DestX, f.DestY, _nearDX, _nearDY) > 0.5f) { _nearLine = line; _nearDX = f.DestX; _nearDY = f.DestY; _driftOn = false; _driftSay = false; }
        else if (line < _nearLine) _nearLine = line;
        _lineNow = line;
        // a destination walk of the script that runs (the build's planned way, the edge way, through someone else's wall) is not
        // wandering: a long way round on its plan is not a crossing to say (검수 1 K1 탐침 D); its own progress and self-recovery
        // judge it. 헤맴 상한 검수 1 K1 (HEAD 결정): past the fence on such a walk the crossing is kept as one already said — the
        // walk cut (a fight, a cancel, a failure) says nothing at the next look, the fence stays; only coming back ends it
        bool walking = !string.IsNullOrEmpty(f.RunningKey) && f.RunningKey == CommitRunKey && CommitCat != "" && CommitCat != CatExplore;
        if (_driftOn && line <= _nearLine + P.DriftTiles - P.ArriveGainTiles) { _driftOn = false; _driftSay = false; }
        else if (walking) { _driftSay = false; if (line > _nearLine + P.DriftTiles) _driftOn = true; }
        else if (!_driftOn && line > _nearLine + P.DriftTiles) { _driftOn = true; _driftSay = true; }
        return "";
    }
    // 헤맴 상한 검수 1 고치면 좋음 2: after the halt's memory (EndNote) — a running exploration of the script whose target lies past
    // the fence is let go ("" or the note)
    string DriftLetGo(MoveRunFacts f, MoveRunParams P, bool ranMine)
    {
        if (P.DriftTiles <= 0f || !f.HasDest || !ranMine || CommitCat != CatExplore || !_commitHasT || !Fenced(_commitTX, _commitTY, f, P)) return "";
        string key = CommitKey;
        ClearCommit();
        return $" [목적지에서 멀어짐: 가던 탐험 '{key}'의 목표({_commitTX:F0},{_commitTY:F0})가 목적지에서 {Tiles(_commitTX, _commitTY, f.DestX, f.DestY):F0}칸(가장 가까웠던 {_nearLine:F0}칸 + 상한 {P.DriftTiles:F0}) — 놓고 다시 고름]";
    }
    // a stop of a run that only stands (M-탐색멈춤, 2-3 0-1) at this look: it starts a chain, or continues the one whose last stop is within StopChainLinkSeconds
    // and that nothing was said upward since
    void NoteStop(float now, MoveRunParams P)
    {
        if (_chainN == 0 || now - _chainLast > P.StopChainLinkSeconds || LastReplanAt >= _chainFirst) { _chainFirst = now; _chainN = 1; }
        else _chainN++;
        _chainLast = now;
    }
    // the chain is to be said upward: two stops or more, its last within StopChainLinkSeconds, StopChainSeconds from its first
    bool StopChainDue(float now, MoveRunParams P) => _chainN >= 2 && LastReplanAt < _chainFirst && now - _chainLast <= P.StopChainLinkSeconds && now - _chainFirst >= P.StopChainSeconds;

    // the leave-out key of a row: a walking exit by its gate (start / restart / turn through one gate are one exit, as the gather script's)
    public static string ExKeyOf(string kind, string key, int tx, int ty) => kind == "explore" || kind == "travel_turn" ? "exit:" + tx + "," + ty : key ?? "";

    // 검수 4b: the leave-out key of the exit a travel's own key names — "travel:area:12:-45,50", "travel:restart:7:3,4",
    // "travel:explore:-69,50:-69,51" end with the gate cell "x,y" (AITravel.Compose / AddChoices). null: no cell at its end
    public static string RunExitKey(string runKey)
    {
        if (string.IsNullOrEmpty(runKey) || !runKey.StartsWith("travel:", StringComparison.Ordinal)) return null;
        var sp = runKey.Substring(runKey.LastIndexOf(':') + 1).Split(',');
        return sp.Length == 2 && int.TryParse(sp[0], out int x) && int.TryParse(sp[1], out int y) ? ExKeyOf("explore", runKey, x, y) : null;
    }

    // A skill ended (the brain tells every end while the move rules' goal runs) — its end value e (AIWayLayer); status: 0 done, 1
    // failed, 2 cancelled (the wiring's reading of it). A failed walk is noted as a plain failure (FailExcludeSeconds):
    //   an exploration or a dig — the way layer noted it at its place (e.WayId: its time starts here; none noted: noted here), its
    //     new ground given up, a blind dig's end noted (BlindDigNear; again near one live or noted this step: BlindDigFail, until its ground changes)
    //   the destination walk — noted at the destination (a named place: never left out for it) and rested within the step
    //   any other commit (eating, a retreat, the edge's repair or pickup) — left out
    public void NoteEnd(WalkEnd e, int status, float now, MoveRunParams P)
    {
        string runKey = e?.RunKey, reason = e?.Reason ?? "";
        if (string.IsNullOrEmpty(runKey) || runKey != CommitRunKey) return;
        string key = CommitKey, cat = CommitCat; bool blind = _commitBlind && cat == CatExplore; float bx = _commitTX, by = _commitTY;
        ClearCommit();
        if (status != 1 || e.End == SkillEnd.Down) return;
        string words = "실패: " + reason;
        var why = WayReason.Failed; string sub = WayNotes.Shape(Cut(e.FailKey ?? "", 80));
        if (cat == CatExplore)
        {
            DropHead("탐험이 실패함: " + reason, now, true, P);
            var rec = e.WayId >= 0 ? Way.ById(e.WayId) : null;
            if (rec != null) Way.Touch(rec.Id, now); else NoteWay(PlaceOf(key), why, sub, EndEv(now), words, now);
            if (blind) BlindFailed(Round(bx), Round(by), now);
            return;
        }
        if (cat == CatDest && _destT) NoteWay(WayPlace.Tile(_destTX, _destTY, 0f, false, key), why, sub, EndEv(now), words, now);
        Exclude(key, now + P.FailExcludeSeconds, words);
    }
    WayEvidence EndEv(float now)
    {
        var me = NowAt(now);
        return new WayEvidence { From = me.Body, FromKnown = WayNowAt.BodyKnown(me), FromRoom = me.Room };
    }
    // a blind dig's end failed: the first near it (BlindTiles) for BlindNearSeconds; again — while that one lives, or near one this
    // step noted (its time over too) — until the ground around it changes
    readonly List<WayFail> _blindNear = new List<WayFail>();
    void BlindFailed(int x, int y, float now)
    {
        var me = NowAt(now); int r = Way.P.BlindTiles;
        var first = Way.Find(WayPlace.Tile(x, y, 0f, true), me, new WayAskFor { Reasons = w => w == WayReason.BlindDigNear })
            ?? _blindNear.Find(b => Math.Max(Math.Abs(b.Place.X - x), Math.Abs(b.Place.Y - y)) <= r);
        if (first == null)
        {
            var near = NoteWay(WayPlace.Tile(x, y, r, true, $"dig:{x},{y}"), WayReason.BlindDigNear, "", null, "못 본 곳 파기 실패", now);
            if (near != null) _blindNear.Add(near);
            return;
        }
        var ev = WayRing.Of(me, new[] { (x, y) }, r, false); ev.From = me.Body; ev.FromKnown = WayNowAt.BodyKnown(me); ev.Tool = Way.SeeTool(me.Tool);
        NoteWay(WayPlace.Tile(x, y, r, true, $"dig:{x},{y}"), WayReason.BlindDigFail, "", ev, "못 본 곳 파기 거듭 실패", now);
    }

    // ---- halts held for the next look (AIWayLayer hands each TravelSkill halt here the moment it halts, in charge or away)
    // Mine: the run was the rules' own exploration then (CommitRunKey, CatExplore) — the exit picked for it is kept with it, so a
    // commit let go before the look does not change whose halt it was. Another's halt is held
    // only when it is SideNone (the rest leave nothing), and only the latest one
    sealed class HeldEnd { public WalkEnd E; public bool Mine; public string Picked = ""; }
    readonly List<HeldEnd> _ends = new List<HeldEnd>();
    public int HeldEnds => _ends.Count;
    // returns the oldest halts dropped for more than HeldEndMax held (the wiring logs them; empty: none)
    public List<WalkEnd> Take(WalkEnd e, float now, MoveRunParams P)
    {
        var over = new List<WalkEnd>();
        if (e == null || e.Status != WalkEndStatus.Halted || string.IsNullOrEmpty(e.HaltId) || _ends.Exists(h => h.E.HaltId == e.HaltId)) return over;
        bool mine = !string.IsNullOrEmpty(e.RunKey) && e.RunKey == CommitRunKey && CommitCat == CatExplore;
        if (!mine)
        {
            if (e.Halt != MoveHalt.SideNone) return over;
            _ends.RemoveAll(h => !h.Mine);
        }
        _ends.Add(new HeldEnd { E = e, Mine = mine, Picked = mine ? CommitKey : "" });
        while (_ends.Count > P.HeldEndMax) { over.Add(_ends[0].E); _ends.RemoveAt(0); }
        return over;
    }
    // A new goal's state takes over one SideNone of a run that still stands halted — the one its run stood at (the old standSide's
    // rule): the latest of the old state's held SideNone (oldLast) and the member's hand-over (hand), not older than
    // HeldEndMaxSeconds, whose run is the run now (its key and its run number) and that run stands halted at a SideNone now.
    // null: nothing to take over
    public static WalkEnd HandoverPick(WalkEnd oldLast, WalkEnd hand, string curKey, int curRun, bool curHaltedSideNone, float now, MoveRunParams P)
    {
        WalkEnd best = null;
        foreach (var w in new[] { oldLast, hand })
        {
            if (w == null || w.Halt != MoveHalt.SideNone || now - w.Time > P.HeldEndMaxSeconds) continue;
            if (!curHaltedSideNone || string.IsNullOrEmpty(curKey) || w.RunKey != curKey || w.Run != curRun) continue;
            if (best == null || w.Time > best.Time) best = w;
        }
        return best;
    }
    // the latest SideNone held (a new goal's state takes it over while its run still stands; null: none)
    public WalkEnd LastSideNone()
    {
        for (int i = _ends.Count - 1; i >= 0; i--) if (_ends[i].E.Halt == MoveHalt.SideNone) return _ends[i].E;
        return null;
    }
    // the rules are not in charge from now (a fight, the bag menu, a life list, a test hold, the minimal set): when the time away began
    float _awaySince = -1f;
    public void AwayAt(float now) { if (!_away) _awaySince = now; Away(); }
    // where the body stood at the last look (a head held through time away is kept only near it)
    float _lastX, _lastY; int _lastRoom; bool _hasLast;
    // the body is near a place: within HeldEndDigTiles, or in the same space (not a corridor)
    bool Near(MoveRunFacts f, float x, float y, int room, MoveRunParams P) => Math.Max(Math.Abs(f.X - x), Math.Abs(f.Y - y)) <= P.HeldEndDigTiles || room != 0 && f.Room == room;
    // What a SideNone halt leaves in the failure memory (SideNone: FloorSeconds, then until the ring around the cell the run stood on and
    // the chosen side's last cell changes). Another's run: the exit it went through (the gate cell at the end of the run's key). The rules' own exploration
    // (mine): the side picked is what ended — the exit picked last for it (picked: the commit's key, or the one a self-recovery step
    // let go earlier in the same look; an exit question answered on the way) noted and the head held given up; the run's own gate
    // is not noted, it may be the way out of the space that side is in. When nothing was answered on the way (picked is the run's
    // gate) the head given up remembers the side, and the gate is noted only when no head is held. Returns what was done for the
    // pick's reason ("" nothing)
    string SideNoneOut(string runKey, bool mine, string picked, (int x, int y) at, (int x, int y)? sideEnd, float now, MoveRunParams P)
    {
        string ek = RunExitKey(runKey), key = null;
        if (!mine) key = ek;
        else if (!string.IsNullOrEmpty(picked) && (picked != (ek ?? "run:" + runKey) || !HeadOn)) key = picked;
        if (key != null) NoteWay(PlaceOf(key), WayReason.SideNone, "", SideEv(now, at, sideEnd), HaltWords(MoveHalt.SideNone), now);
        string did = key != null ? $"출구 '{key}'을(를) 뺌(둘레가 바뀌면 다시 봄)" : "";
        if (mine && HeadOn)
        {
            did += (did != "" ? ", " : "") + $"그쪽 갈래 끝({HeadX:F0},{HeadY:F0})을 포기(둘레가 바뀌면 다시 봄)";
            DropHead(HaltWords(MoveHalt.SideNone), now, true, P, WayReason.SideNone);
        }
        return did;
    }

    public static string HaltWords(MoveHalt h) => ExitOutcomes.ShortWord(h);

    // What a held halt leaves in the memory, at the look after it (the place the halt note always had: before
    // the next exit is picked). The leave-outs and give-ups count from this look. An old halt (HeldEndMaxSeconds from when it
    // halted) is dropped — except a SideNone while the body is still near where it halted (Near: HeldEndDigTiles or the same
    // space); digging first is set only near it. late: this look comes back from time away (or a gap between looks): a note says so
    string EndNote(HeldEnd h, float now, bool dest, bool late, MoveRunFacts f, MoveRunParams P, MoveRunPick pick)
    {
        var e = h.E; var h0 = e.Halt;
        bool near = Near(f, e.At.x, e.At.y, e.Room, P);
        var done = new EndDone { Kind = h0, Mine = h.Mine, Late = late, HaltId = e.HaltId, Age = now - e.Time };
        pick.EndsDone.Add(done);
        if (now - e.Time > P.HeldEndMaxSeconds && !(h0 == MoveHalt.SideNone && near)) { done.Dropped = true; return ""; }
        string tail = late ? " (멈춘 뒤 자리 비움을 지나 늦게 처리)" : "";
        if (!h.Mine)
        {
            // another's run (only SideNone is held): the exit it went through left out; digging first in the exploration step, near it
            string sd = SideNoneOut(e.RunKey, false, "", e.At, e.SideEnd, now, P);
            done.ExitOut = RunExitKey(e.RunKey) ?? "";
            if (!dest && near) { PreferDig = true; done.DigFirst = true; }
            if (!dest && !near) done.DigFirstSkippedFar = true;
            if (sd == "" && dest) return "";
            return $" [고른 쪽이 막다른 곳에서 멈춘 걸음({e.HaltId}){(sd != "" ? ": " + sd : "")}{(!dest ? near ? " — 파기를 먼저 봄" : " — 멀어져 파기 먼저는 안 봄" : "")}]{tail}";
        }
        string key = h.Picked, did;
        Halts++; string hn = h0.ToString(); ByHalt[hn] = ByHalt.TryGetValue(hn, out int n) ? n + 1 : 1;
        pick.Halt = hn;
        switch (h0)
        {
            case MoveHalt.Gone: case MoveHalt.ArrivedNothing: case MoveHalt.Relost:
            {
                var rec = NoteWay(PlaceOf(key), h0 == MoveHalt.Gone ? WayReason.ExitGone : h0 == MoveHalt.ArrivedNothing ? WayReason.ArrivedNothing : WayReason.Relost, "", null, HaltWords(h0), now);
                float sec = rec != null ? Way.Cap(rec) : 0f;
                did = $"출구 '{key}'을(를) {sec:F0}초 뺌"; done.ExitOut = key; done.ExitOutSeconds = sec;
                break;
            }
            case MoveHalt.NavFail:
                did = FailedWalk(key, now, P, near, done);
                break;
            case MoveHalt.Lost:
                // the first: looked at again from the cell stood on (the wiring makes the analysis anew for a run that stands; a
                // late one: from the cell stood on now); again within LostAgainSeconds of the halt before: like a failed walk
                if (e.Time - _lostAt <= P.LostAgainSeconds) did = "또 자리를 확인 못 함 — " + FailedWalk(key, now, P, near, done);
                else did = late ? "지금 선 칸에서 고름" : "선 자리에서 다시 살펴 고름";
                _lostAt = e.Time;
                break;
            case MoveHalt.DarkEdge: case MoveHalt.DarkWay:
                if (HeadOn) { did = $"그쪽 갈래 끝({HeadX:F0},{HeadY:F0})을 포기(둘레가 바뀌면 다시 봄)"; done.HeadGivenUp = (HeadX, HeadY); done.HeadSeconds = 0f; DropHead(HaltWords(h0), now, true, P, WayReason.DarkEnd); }
                else { NoteWay(PlaceOf(key), WayReason.DarkEnd, "", SideEv(now, e.At, e.SideEnd), HaltWords(h0), now); did = $"출구 '{key}'을(를) 뺌(둘레가 바뀌면 다시 봄)"; done.ExitOut = key; }
                break;
            case MoveHalt.SideNone:
                if (HeadOn) { done.HeadGivenUp = (HeadX, HeadY); done.HeadSeconds = 0f; }
                did = SideNoneOut(e.RunKey, true, key, e.At, e.SideEnd, now, P);
                // the side picked ended with no way on: in the exploration step digging is looked at first — near where it ended
                if (!dest && near) { PreferDig = true; done.DigFirst = true; did += ", 고른 쪽이 막다른 곳이라 파기를 먼저 봄"; }
                else if (!dest) { done.DigFirstSkippedFar = true; did += ", 멀어져 파기 먼저는 안 봄"; }
                break;
            case MoveHalt.Loop: case MoveHalt.DeadEnd:
            {
                // the way layer noted it when it halted (its time starts here); not noted there: noted now
                var rec = e.WayId >= 0 ? Way.ById(e.WayId) : null;
                if (rec != null) Way.Touch(rec.Id, now); else rec = WayNotes.NoteHalt(Way, e, NowAt(now), _actNow, key);
                float sec = rec != null && !float.IsPositiveInfinity(Way.Cap(rec)) ? Way.Cap(rec) : 0f;
                done.ExitOut = key; done.ExitOutSeconds = sec;
                done.WayBackOut = rec != null && AIWayMemory.Directional(rec.Reason) && rec.Place.Mouth != null && Array.Exists(rec.Place.Mouth, m => m.dir >= 0);
                did = sec > 0f ? $"출구 '{key}'을(를) {sec:F0}초 빼고 온 쪽으로 되돌아 나감" : $"출구 '{key}'을(를) 빼고(둘레가 바뀌면 다시 봄) 온 쪽으로 되돌아 나감";
                break;
            }
            default:   // SideMany, Fork: nothing is remembered — the ways on are picked among
                did = "갈래 가운데 다시 고름";
                break;
        }
        if (CommitRunKey == e.RunKey) ClearCommit();
        return $" [멈춤({HaltWords(h0)}): {did}]{tail}";
    }
    // digOk: digging first may be set (the body near where the walk failed)
    string FailedWalk(string key, float now, MoveRunParams P, bool digOk, EndDone done)
    {
        var rec = NoteWay(PlaceOf(key), WayReason.NavFailed, "", null, WalkHaltWords.NavFailShort, now);
        float sec = rec != null ? Way.Cap(rec) : 0f;
        done.ExitOut = key; done.ExitOutSeconds = sec;
        if (HeadOn) { done.HeadGivenUp = (HeadX, HeadY); done.HeadSeconds = P.HeadDropSeconds; }
        DropHead("탐험 이동이 실패함", now, true, P);
        if (key == _navKey) _navN++; else { _navKey = key; _navN = 1; }
        bool dig = _navN >= P.NavFailDig;
        if (dig && digOk) { PreferDig = true; done.DigFirst = true; }
        if (dig && !digOk) done.DigFirstSkippedFar = true;
        return $"출구 '{key}'을(를) {sec:F0}초 빼고 갈래는 {P.HeadDropSeconds:F0}초 포기{(dig ? digOk ? $", 같은 출구에서 {_navN}번째라 파기를 먼저 봄" : $", 같은 출구에서 {_navN}번째지만 멀어져 파기 먼저는 안 봄" : "")}";
    }

    public MoveRunPick Decide(IList<MoveRow> rows, MoveRunFacts f, MoveRunParams P)
    {
        var pick = Pick1(rows, f, P, new MoveRunPick { Seed = Seed });
        float now = f.Now;
        // upward only when the rules cannot go on by themselves — nothing to pick, or the self-recovery is used up (also: no
        // new cell for GlobalStallSeconds) — as facts, at most once per ReplanGapSeconds (설계 2-0, 2-4-1)
        bool usedUp = StallSteps > P.MaxSelfSteps;
        // 실기 2 점검표 44: stops in a row that nothing was said upward for (MoveRunParams.StopChainSeconds) — the rules do not get out by themselves
        bool chain = StopChainDue(now, P);
        bool dest = IsDest(f.Step); string sw = StepWord(f.Step);
        if (dest && pick.DestState != null)
        {
            pick.DestState.Explores = DestExplores;
            pick.DestState.Digs = DestDigs;
            pick.DestState.DistNow = f.HasDest ? Tiles(f.X, f.Y, f.DestX, f.DestY) : -1f;
            if (!pick.DestState.Fence.Active && P.DriftTiles > 0f && _nearLine >= 0f)
                pick.DestState.Fence = new DestFence(true, _nearLine, _lineNow, P.DriftTiles, 0);
        }
        // 2-8: a second deferral is said upward at once (the leave-out alone would only wait)
        bool deferSay = Way.HasSay;
        bool driftSay = _driftSay && dest;
        bool destRestSay = dest && pick.DestRestWait && !(pick.DestRestKey == _destRestSaidKey && Math.Abs(pick.DestRestUntil - _destRestSaidUntil) < 0.01f);
        if ((pick.Nothing || usedUp || chain || deferSay || driftSay || destRestSay) && MayAskUpward(f, P))
        {
            int chainN = _chainN; float chainFor = now - _chainFirst;
            pick.Replan = true; LastReplanAt = now; Replans++; _chainN = 0;
            if (_driftSay) { _driftSay = false; DriftSays++; }
            string where = f.DestLabel != "" ? f.DestLabel : f.HasDest ? $"({f.DestX:F0},{f.DestY:F0})" : "목적지";
            string far = f.HasDest ? $" 지금 목적지에서 {Tiles(f.X, f.Y, f.DestX, f.DestY):F0}칸." : "";
            string rest = pick.DestRest != "" ? $" 아는 길 {pick.DestRest}은(는) 잠시 뺀 것." : "";
            bool destRestHead = dest && destRestSay && !deferSay && !driftSay && !pick.Nothing && !usedUp && !chain;
            string restPlace = destRestHead ? WayNotes.PlaceSay(pick.DestRestKey, null) : "";
            string restDetail = destRestHead && _excl.TryGetValue(pick.DestRestKey, out var rex) ? $"{rex.why}, {Math.Max(0f, rex.until - now):F0}초 남음" : pick.DestRest;
            bool destRestInBody = destRestHead || (dest && usedUp && !deferSay && !driftSay && !pick.Nothing && rest != "");
            if (destRestSay && destRestInBody) { _destRestSaidKey = pick.DestRestKey; _destRestSaidUntil = pick.DestRestUntil; }
            string head = deferSay ? $"{sw}: {Way.TakeSay()}.{far}"
                : driftSay && !pick.Nothing && !usedUp && !chain ? $"{sw}: {where}에서 멀어짐 — 가장 가까웠던 {_nearLine:F0}칸에서 지금 {_lineNow:F0}칸(상한 +{P.DriftTiles:F0}). 목적지 쪽 탐험 {DestExplores}번, 파기 {DestDigs}번 해 봄."
                : dest && pick.Nothing ? DestStateWords.ReplanHead(sw, where, pick.DestState, far, restPlace, restDetail)
                : dest && usedUp ? $"{sw}: {where} 쪽으로 진척 없이 {now - _newAt:F0}초.{rest}{(pick.DestState != null && pick.DestState.Kind == DestStateKind.Held ? $" {DestStateWords.HeldWay(pick.DestState)} 길은 한도 {P.BreakMaxWalls}개를 넘어 미루는 중." : "")} 목적지 쪽 탐험 {DestExplores}번, 파기 {DestDigs}번 해 봄.{far}"
                : destRestHead ? DestStateWords.ReplanHead(sw, where, pick.DestState, far, restPlace, restDetail)
                : pick.Nothing
                ? $"탐험: 본 땅 둘레에 걸어서 갈 새 곳 {(pick.WalkNew ? "있음" : "없음")}, {DigRange}파서 갈 새 곳 {(pick.DigNew ? "있음" : "없음")}, 가 본 출구 {pick.NKnown}개를 {KnownExitPicks}번 다녀옴(한도 {P.KnownExitTries})."
                : usedUp ? $"탐험: 새로 본 칸 없이 {now - _newAt:F0}초. 걸어서 갈 새 곳 {(pick.WalkNew ? "있음" : "없음")}, {DigRange}파서 갈 새 곳 {(pick.DigNew ? "있음" : "없음")}, 가 본 출구 {pick.NKnown}개."
                : $"탐험: 서서 기다리기만 하는 탐색을 {chainN}번 멈춤(첫 멈춤 뒤 {chainFor:F0}초, 그동안 위쪽 알림 없이 다시 고르기만 함). 새로 본 칸 없이 {now - _newAt:F0}초, 걸어서 갈 새 곳 {(pick.WalkNew ? "있음" : "없음")}, 파서 갈 새 곳 {(pick.DigNew ? "있음" : "없음")}, 가 본 출구 {pick.NKnown}개.";
            // 못 본 곳 파기 (MoveRunParams.DigBlindMaxWalls): nothing to pick / no progress — the digs into ground not seen yet tried, and why there are none
            if (P.DigBlindMaxWalls > 0 && (pick.Nothing || usedUp) && (dest || f.Step == GoalKind.Explore)) head += $" 못 본 곳 파기 {BlindDigs}번 해 봄{(f.BlindNote != "" ? "(" + f.BlindNote + ")" : "")}."
                + (MoveBlindRules.RoundOver(f.BlindRoundFor) ? $" 못 본 곳 끝을 다 보기 전에 상한 기다림 넘김({(int)MoveBlindRules.RoundWaitSeconds}초)." : "");   // 호스트문채집 검수 2 N2
            if (driftSay && (deferSay || pick.Nothing || usedUp || chain)) head += $" 목적지에서 가장 가까웠던 {_nearLine:F0}칸에서 지금 {_lineNow:F0}칸으로 멀어짐(상한 +{P.DriftTiles:F0}).";
            // the named destination's past failures, one line (the walk to it is not left out for them); a 'no known way' judged in
            // the decision window is noted at the destination (NoPath: until the ground around it changes)
            if (dest && _destT)
            {
                string past = WayNotes.FactLine(Way.Facts(WayPlace.Tile(_destTX, _destTY), NowAt(now)), Unix(now));
                if (past != "") head += $" 이 목적지 지난 실패: {past}.";
                if (pick.Nothing && !pick.DestRowExcluded && pick.DestState != null && pick.DestState.Kind == DestStateKind.NoWay && f.DestJudged)
                {
                    var me = NowAt(now); var ev = WayRing.Of(me, new[] { (_destTX, _destTY) }, Way.P.DestRing, false);
                    ev.From = me.Body; ev.FromKnown = WayNowAt.BodyKnown(me); ev.FromRoom = me.Room; ev.InRange = true; ev.Tool = Way.SeeTool(me.Tool);
                    NoteWay(WayPlace.Tile(_destTX, _destTY), WayReason.NoPath, "", ev, "아는 길 없음", now);   // the stall's words (DestWhy) are said in the head above only
                }
            }
            int leftN = ExcludedCount(now) + pick.MemSkips.Count;
            pick.ReplanReason = head + $" 스스로 바꿔 본 횟수 {StallSteps}(한도 {P.MaxSelfSteps}), 잠시 뺀 것 {leftN}개{(leftN > 0 ? ": " + LeftOutText(now, pick) : "")}.{pick.Notes}"
                + $" 체력 {f.Hp}/{f.MaxHp}{(f.Hunger >= 0 ? $", 배고픔 {f.Hunger}/100" : "")}. 스크립트는 답을 기다리는 동안 {(pick.Index >= 0 ? "'" + pick.Rule + "'(으)로 움직임" : "서 있음")}.";
        }
        return pick;
    }

    MoveRunPick Pick1(IList<MoveRow> rows, MoveRunFacts f, MoveRunParams P, MoveRunPick pick)
    {
        float now = f.Now;
        // the failure memory of this look: the member's (kept for the ends between looks), what is known, the destination
        WayLook(f);
        _actNow = IsDest(f.Step) ? WayNotes.ActDest : WayNotes.ActExplore;
        _destT = f.HasDest; if (_destT) { _destTX = Round(f.DestX); _destTY = Round(f.DestY); }
        // the rules were away (a fight, a list, the switch): what they had started is not held, the clocks start over
        bool back = _away || now - LastDecisionAt > P.AwaySeconds;
        if (_has && back && f.RunningKey != CommitRunKey) { ClearCommit(); _has = false; }
        // back from time away: the clocks start over and the wander record is cleared; the head held is kept while the body is near
        // where it stood at the last look (Near), its HeadMaxSeconds clock put off by the time away (from AwayAt, else the last look)
        // — else it is let go (not given up)
        if (_away)
        {
            _progressAt = now; _newAt = now; _ax = f.X; _ay = f.Y; _loop.Clear();
            float since = _awaySince >= 0f && _awaySince < now ? _awaySince : LastDecisionAt;
            if (_hasLast && Near(f, _lastX, _lastY, _lastRoom, P)) HoldHeadClock(now - since);
            else DropHead("스크립트가 자리를 비움(싸움·스위치)", now, false, P);
        }
        _away = false; _awaySince = -1f;
        LastDecisionAt = now;
        _lastX = f.X; _lastY = f.Y; _lastRoom = f.Room; _hasLast = true;
        NoteRoom(f.Room);

        // ---- progress (설계 2-0, exploration): a newly seen cell, or MoveTiles away from where progress was last seen
        // 커밋 5 (2-0): a goto / home / grave step's progress — the destination nearer (planned way, else the straight line) by
        // more than ArriveGainTiles, fewer walls left on the way, or a newly seen cell; not the MoveTiles of movement
        bool dest = IsDest(f.Step); string sw = StepWord(f.Step);
        DestState dst = null;
        if (dest)
        {
            dst = new DestState { Kind = DestStateKind.None, MaxWalls = P.BreakMaxWalls, Why = f.DestWhy ?? "" };
            pick.DestState = dst;
        }
        bool saw = _has && f.SeenCells >= 0 && _seen >= 0 && f.SeenCells > _seen;
        bool moved = !dest && _has && Math.Max(Math.Abs(f.X - _ax), Math.Abs(f.Y - _ay)) >= P.MoveTiles;
        bool closer = dest && DestCloser(f, rows, P) && _has;
        if (!_has || saw || moved || closer)
        {
            if (_has && now - _progressAt > P.WasteFloorSeconds) WastedSeconds += now - _progressAt;
            _progressAt = now; _ax = f.X; _ay = f.Y;
            if (!_has || saw || closer) _newAt = now;
            // on the first look back from away PreferDig is kept: cells seen while away (a fight) are no progress of the pick it set
            if (saw || closer) { StallSteps = 0; if (!back) PreferDig = false; KnownExitPicks = 0; }
        }
        _has = true; if (f.SeenCells >= 0) _seen = f.SeenCells;

        // 검수 4 K2: the exploration that runs is the script's own at the start of this look (a step, a watch or a leave-out below may let it go)
        bool ranMine = !string.IsNullOrEmpty(f.RunningKey) && f.RunningKey == CommitRunKey && CommitCat == CatExplore;
        // ---- self-recovery step: the exploration that was picked brought nothing for StallSeconds (or the watch says so)
        string stepNote = dest ? DriftLook(f, P) : "";   // 사용자 결정 2026-11-15 (MoveRunParams.DriftTiles)
        if (CommitKey != "" && (CommitCat == CatExplore || CommitCat == CatDest) && (now - _progressAt >= P.StallSeconds || f.WatchStalled && now - LastStepAt >= P.StallSeconds)
            && now - LastStepAt >= P.StallStepGapSeconds && now - CommitAt >= P.MinHoldSeconds && now - _newAt < P.GlobalStallSeconds)
        {
            StallSteps++; LastStepAt = now;
            if (now - _progressAt > P.WasteFloorSeconds) WastedSeconds += now - _progressAt;
            stepNote = $" [자체 복구 {StallSteps}단계: '{CommitKey}'을(를) {now - _progressAt:F0}초 진척 없어 {P.StallExcludeSeconds:F0}초 뺌{(f.WatchStalled ? ", 무진척 감시" : "")}]";
            _progressAt = now; _ax = f.X; _ay = f.Y;
            // no progress: noted at its place (the destination walk: at the destination, and rested within the step)
            if (CommitCat == CatDest) { Exclude(CommitKey, now + P.StallExcludeSeconds, "진척 없음"); if (_destT) NoteWay(WayPlace.Tile(_destTX, _destTY, 0f, false, CommitKey), WayReason.Stall, "", null, "진척 없음", now); }
            else NoteWay(PlaceOf(CommitKey), WayReason.Stall, "", null, "진척 없음", now);
            if (StallSteps >= 3 || f.WatchTravelLike) PreferDig = true;
            ClearCommit();
        }
        if (now - _newAt >= P.GlobalStallSeconds && StallSteps <= P.MaxSelfSteps) { StallSteps = P.MaxSelfSteps + 1; stepNote += $" [새로 본 칸 없이 {now - _newAt:F0}초: 자체 복구 한도로 봄]"; }

        int cont = -1, wait = -1, stop = -1;
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Kind == "continue" && cont < 0) cont = i;
            if (rows[i].Kind == "wait" && wait < 0) wait = i;
            if (rows[i].Kind == "stop_action" && stop < 0) stop = i;
        }
        bool running = !string.IsNullOrEmpty(f.RunningKey);
        // ---- The halts held since the last look leave their memory here, once each, in the order they came
        // (EndNote: the rules' own run's halt by its kind, another's SideNone, an old one dropped)
        if (_ends.Count > 0)
        {
            var held = new List<HeldEnd>(_ends); _ends.Clear();
            foreach (var h in held) stepNote += EndNote(h, now, dest, back, f, P, pick);
        }
        if (dest) stepNote += DriftLetGo(f, P, ranMine);   // 사용자 결정 2026-11-15 (MoveRunParams.DriftTiles), after the halt memory
        stepNote += WanderWatch(now, P);   // exits picked in turn within MoveTiles, one exit again and again in place (MoveScriptState)
        float hpFrac = f.MaxHp > 0 ? f.Hp / (float)f.MaxHp : 1f;
        if (hpFrac <= P.FleeHpStart) Careful = true; else if (hpFrac >= P.FleeHpEnd) Careful = false;
        // a dead-end exit is left out LoopExcludeSeconds; in the danger state a place within DangerTiles of an enemy for
        // AvoidSeconds, a place beside a one-hit enemy at any health (the gather script's handling, kept apart: 설계 3-1)
        int avoided = 0;
        foreach (var r in rows)
        {
            if (r.Kind == "retreat" || r.Kind == "away" || r.Kind == "eat" || r.Kind == "continue" || r.Kind == "wait" || r.Kind == "stop_action") continue;
            if (DeadEndExit(r)) { Exclude(r.ExKey, now + P.LoopExcludeSeconds, WalkHaltWords.DeadEndShort); if (r.ExKey == CommitKey) ClearCommit(); continue; }
            bool nearEnemy = RowNearEnemy(r, P);
            if (nearEnemy) { Exclude(r.ExKey, now + P.AvoidSeconds, "적 근처"); if (r.ExKey == CommitKey) ClearCommit(); avoided++; }
        }
        bool own = running && f.RunningKey == CommitRunKey && cont >= 0;
        // the fled places' gate (AIWayMemory.Gate: R3's usable foods, the heal still coming; a partial build keeps the last value)
        bool gate = false;
        if (Way.FledSpots.Count > 0)
        {
            var FP = FightSpotParams.Default;
            Way.ExpireFled(now, FP, Unix(now));
            gate = Way.Gate(rows, Usable, f.Hp, f.MaxHp, f.HotPending, f.HotLeft, P, f.Partial, FP);
            foreach (var fsp in new List<WayFail>(Way.FledSpots)) if (now < fsp.Ev.Fled.DeferUntil && !fsp.Ev.Fled.CommitCut) { fsp.Ev.Fled.CommitCut = true; DeferCommit(now, fsp); }
            int outN = 0; string outWhy = "";
            foreach (var srow in rows) { string sw1 = SpotOut(srow, f, gate, dest, now); if (sw1 != "") { outN++; if (outWhy == "") outWhy = sw1; } }
            if (outN > 0) stepNote += $" [싸운 자리 근처라 뺀 선택지 {outN}개: {outWhy}{(outWhy == "문 닫힘" ? $"(체력 {(int)Math.Round(hpFrac * 100)}%)" : "")}]";
        }
        // 검수 4 K1: a dig whose way breaks an explosive wall is never usable
        int boom = 0; foreach (var r in rows) if (r is MoveRunRow xr && xr.Explosive) boom++;
        if (boom > 0) stepNote += $" [폭발성 벽을 부수는 길이라 뺀 선택지 {boom}개]";
        int others = 0, othersBoom = 0; string othersBoomAt = "";
        foreach (var r in rows)
            if (r is MoveRunRow orr && orr.OthersWalls > 0)
            {
                if (orr.Explosive) { othersBoom++; if (othersBoomAt == "") othersBoomAt = orr.OthersAt; }
                else { others++; if (pick.OthersAt == "") pick.OthersAt = orr.OthersAt; }
            }
        if (pick.OthersAt == "" && othersBoomAt != "") pick.OthersAt = othersBoomAt;
        if (others > 0) stepNote += $" [놓인 벽을 파고 지나간 뒤 메우는 선택지 {others}개: {pick.OthersAt} 등]";
        bool Usable(MoveRow r) => !(r is MoveRunRow er && er.Explosive) && !Excluded(r.ExKey, now) && !(running && r.Key == f.RunningKey) && WayOk(r) && SpotOut(r, f, gate, dest, now) == "";
        // the failure memory, asked once a row (its key and way out) at a look: an exit (its mouth cells and way out) and a dig the code
        // chooses — a live record leaves the row out (kept in MemSkips once a key); the destination walk is a named place (never left
        // out). No other row is asked
        bool WayOk(MoveRow r) => !WayAsk(r).Skip;
        WayVerdict WayAsk(MoveRow r)
        {
            bool exit = r.Kind == "explore" || r.Kind == "travel_turn";
            if (!exit && r.Kind != "dig") return default;
            bool named = !exit && r is MoveRunRow nr && nr.Dest;
            if (named && !_destT) return default;
            string k = (named ? "named|" : "") + r.ExKey + (r.Mouth != null && r.Mouth.Length > 0 ? "|" + r.Mouth[0].dir : "");
            if (!_wayAsked.TryGetValue(k, out var v))
            {
                var at = exit ? WayPlace.Exit(r.Mouth ?? new[] { (Round(r.X), Round(r.Y), -1) }, r.ExKey)
                    : named ? WayPlace.Tile(_destTX, _destTY, 0f, false, r.ExKey) : WayPlace.Tile(Round(r.X), Round(r.Y), 0f, r is MoveRunRow br && br.Blind, r.ExKey);
                v = Way.Ask(named ? WayChooser.Named : WayChooser.Code, at, NowAt(now), RowAsk);
                _wayAsked[k] = v;
                if (v.Skip && !pick.MemSkips.Exists(s => s.key == r.ExKey)) pick.MemSkips.Add((r.ExKey, v.Rec, v.ReleaseIn));
            }
            return v;
        }
        // 검수 4 K2: while a travel runs the build offers no start rows (AITravel.Compose: only the run's own choices) — 'no
        // walking exit among the rows' then says nothing about the ground. travelRuns: a moving travel (it offers "continue");
        // dropped: it was the script's and this look let its exit go (a self-recovery step, a wander watch, a dead end, an enemy)
        bool travelRuns = cont >= 0 && running && f.RunningKey.StartsWith("travel:", StringComparison.Ordinal);
        bool dropped = travelRuns && ranMine && CommitKey == "";
        MoveRunPick Take(int i, string rule, string why, string cat, string tier)
        {
            // going back through a fight spot under the gate's top: one usable healing food first (least waste, R3's waste rule not used)
            if (cat == CatExplore && Way.FledSpots.Count > 0 && f.MaxHp > 0 && f.Hp < FightSpotParams.Default.GateHp * f.MaxHp)
            {
                var spot = Way.CrossedFled(f.X, f.Y, rows[i].X, rows[i].Y, now, FightSpotParams.Default)?.Ev.Fled;
                if (spot != null && !spot.AteOnReturn && now >= spot.DeferUntil)
                {
                    var heals = HealFoods(rows, Usable);
                    int eatK = AIWayMemory.EatPick(heals, f.MaxHp - f.Hp, f.HotPending, f.HotLeft, P.HotWaitSeconds);
                    if (eatK >= 0) { spot.AteOnReturn = true; LastHealEatAt = now; LastEatAt = now; return Take(heals[eatK].row, "M-돌아가기전먹기", $"싸운 자리 ({spot.X:F0},{spot.Y:F0}) 쪽으로 돌아가기 전에 하나 먹음(체력 {f.Hp}/{f.MaxHp})", CatEat, ""); }
                }
            }
            // 커밋 5 (2-5의 5·6): in a goto / home / grave step the exploration rules walk toward the destination
            // 못 본 곳 파기: a dig into ground not seen yet (the build marks it) has its own name and count, in either step
            bool blind = cat == CatExplore && rows[i] is MoveRunRow br && br.Blind;
            if (blind) { rule = "M-못본곳파기"; why += " — 못 본 곳으로 벽을 파 들어감"; BlindDigs++; }
            else if (dest && cat == CatExplore)
            {
                if (rule == "M-걸어서새곳" || rule == "M-갈래유지") rule = "M-목적지쪽탐험";
                else if (rule == "M-파서새곳" || rule == "M-파서나감") { rule = "M-목적지쪽파기"; why += " (판정 파기는 목적지 방향을 보지 않음: 부술 벽이 적은 것 먼저 — 채집판과 같은 규칙)"; }
                if (tier == "dig-new" || tier == "dig-out") DestDigs++; else DestExplores++;
            }
            pick.Index = i; pick.Rule = rule; pick.Why = why + stepNote; pick.Tier = tier;
            if (cat != null)
            {
                var r = rows[i];
                // a dig or a known exit takes over from the head
                if (cat == CatExplore && tier != "walk-new") DropHead("파기·가 본 출구로 바꿈", now, false, P);
                // another choice gets its own StallSeconds
                bool same = r.ExKey == CommitKey;
                if (!same && !(cat == CatExplore && _loop.Exists(e => e.k == r.ExKey))) { if (now - _progressAt > P.WasteFloorSeconds) WastedSeconds += now - _progressAt; _progressAt = now; _ax = f.X; _ay = f.Y; }
                NoteExitPick(r.ExKey, now, f.X, f.Y, cat == CatExplore, P);   // the wander watches and the score read this record
                CommitKey = r.ExKey; CommitCat = cat; CommitTier = tier; if (!same) CommitAt = now;
                _commitHasT = cat == CatExplore; if (_commitHasT) (_commitTX, _commitTY) = RowTarget(r);
                _commitBlind = blind;
                CommitRunKey = r.Kind == "travel_turn" ? f.RunningKey : r.Key;
            }
            Count(rule);
            return pick;
        }

        // ---- R1 danger → retreat, R3 / R4 eating: the frame's interrupts
        var interrupt = Interrupts<MoveRow, MoveRunPick>(rows, f, P, hpFrac, own, cont, Usable, Take, out string noRetreat, out string noFood);
        if (interrupt != null) { if (IsRetreatRule(interrupt.Rule)) DropHead("위급해 물러남", now, false, P); return interrupt; }
        if (avoided > 0) noFood += $" 위급 상태라 적 근처 {avoided}곳은 {P.AvoidSeconds:F0}초 뺌.";

        // ==== 커밋 5: goto · home · the grave (설계 2-5, 2-5-1; 사용자 결정 2026-11-14 바꿈 1 · 2) ====
        string destNote = "";
        if (dest)
        {
            // 2 M-목적지도착동작: the step's own grave in view is opened (the grave choice the build marks as the step's: progress)
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].Kind == "grave" && rows[i].Progress && Usable(rows[i])) return Take(i, "M-목적지도착동작", $"{sw}: 이 단계의 내 무덤이 보여 엶", CatDest, "arrive");
            // 바꿈 2: the grave was recovered — the bag is sorted once and the hotbar put back before the step ends
            if (f.TidyOwed)
            {
                if (running && f.RunningKey.StartsWith(TidyKeyHead, StringComparison.Ordinal) && cont >= 0) return Take(cont, "M-무덤뒤정리", $"{sw}: 무덤 회수 뒤 가방 정렬·핫바 되돌리기를 이어 감", null, "");
                ClearCommit();
                pick.Tidy = true; pick.Rule = "M-무덤뒤정리"; pick.Why = $"{sw}: 무덤이 사라지고 가방이 늘어 회수가 끝남 — 가방 정렬을 한 번 하고 핫바에서 빠진 것을 되돌림" + stepNote; Count(pick.Rule);
                return pick;
            }
            // 3 M-가던길계속: the destination walk the script started goes on (the first MinHoldSeconds: M-최소유지)
            bool ownDest = running && f.RunningKey == CommitRunKey && cont >= 0 && CommitCat == CatDest;
            if (ownDest)
            {
                if (now - CommitAt < P.MinHoldSeconds) return Take(cont, "M-최소유지", $"시작한 지 {now - CommitAt:F1}초(최소 유지 {P.MinHoldSeconds:F0}초)", null, CommitTier);
                return Take(cont, "M-가던길계속", $"{sw}: 시작한 목적지 걷기가 돌고 있어 이어 감", null, CommitTier);
            }
            // … and a walk to the destination the script did not start (the goal changed while it ran): taken over as its own
            // (not one this look or an earlier one let go: a self-recovery step, a failure — then another way is picked below)
            if (running && cont >= 0 && rows[cont].Progress && DestWalkKey(f.RunningKey) && !Excluded(f.RunningKey, now))
            {
                var kept = Take(cont, "M-가던길계속", $"{sw}: 스크립트가 시작하지 않은 목적지 걷기가 돌고 있어 이어 감", null, "dest");
                CommitKey = f.RunningKey; CommitRunKey = f.RunningKey; CommitCat = CatDest; CommitTier = "dest"; CommitAt = now;
                return kept;
            }
            // the destination's past failures (a named place: said, not left out)
            string destPast = "";
            if (_destT) { var past = Way.Facts(WayPlace.Tile(_destTX, _destTY), NowAt(now)); foreach (var x in past) pick.NamedFacts.Add(WayFact.Of(x)); destPast = WayNotes.FactLine(past, Unix(now)); }
            // 4 M-목적지로: the walk the build planned
            int walk = -1;
            for (int i = 0; i < rows.Count; i++)
            {
                if (!(rows[i] is MoveRunRow d) || !d.Dest || !Usable(d)) continue;
                walk = i; break;
            }
            if (walk >= 0)
            {
                var w = (MoveRunRow)rows[walk];
                bool newExit = false; int newFenced = 0, newBack = 0;
                bool askRows = false; foreach (var r in rows) if (r.Kind == "travel_turn" && Usable(r)) askRows = true;
                // the new exits ExploreStep would walk to; those past the fence or only back to ground given up are counted for the note
                foreach (var r in rows)
                {
                    if (!((r.Kind == "explore" || r.Kind == "travel_turn") && (!askRows || r.Kind == "travel_turn") && !r.Entrance && r.ExitMark == AIExploreJudge.ExitNew && Usable(r))) continue;
                    if (NewExitPickable(r, Usable, dest, f, P)) newExit = true;
                    else if (DriftAway(r, f, P)) newFenced++;
                    else if (BackToGivenUp(r, now, P, out _)) newBack++;
                }
                // 검수 1 고치면 좋음 1: … and kept while that exploration runs (its builds have no start rows to tell a new exit by)
                bool exploring = running && f.RunningKey == CommitRunKey && cont >= 0 && CommitCat == CatExplore;
                var rowWay = RowWay(w, now);
                int rowWalls = rowWay.KnownWalls.Total;
                int rowSteps = w.Way.HasValue ? rowWay.KnownTiles : w.DestSteps;
                if (rowWalls > P.BreakMaxWalls && (newExit || exploring))
                {
                    destNote += $" [목적지 길이 벽 {rowWalls}개를 부숨(한도 {P.BreakMaxWalls}) — 목적지 쪽 새 곳 출구 먼저]";
                    dst.Kind = DestStateKind.Held;
                    dst.Way = rowWay;
                    dst.MaxWalls = P.BreakMaxWalls;
                    dst.GivenUpExits = newBack;
                    dst.NewExitsAllFenced = !newExit && newFenced > 0;
                }
                else
                {
                    dst.Kind = DestStateKind.Known;
                    dst.Way = rowWay;
                    dst.GivenUpExits = newBack;
                    dst.NewExitsAllFenced = !newExit && newFenced > 0;
                    if (rowWalls > P.BreakMaxWalls && newFenced + newBack > 0)
                        destNote += $" [목적지 쪽 새 곳 출구 {newFenced + newBack}개는 {(newFenced > 0 ? $"가장 가까웠던 {_nearLine:F0}칸 + 상한 {P.DriftTiles:F0}칸 밖" : "")}{(newFenced > 0 && newBack > 0 ? "·" : "")}{(newBack > 0 ? "포기한 땅 쪽" : "")}이라 벽 {rowWalls}개 길로 감]";
                    return Take(walk, "M-목적지로", $"{sw}: 목적지 {(f.DestLabel != "" ? f.DestLabel : "")}(으)로 아는 길{(rowSteps >= 0 ? $" {rowSteps}칸" : "")}{(rowWalls > 0 ? $", 부술 벽 {rowWalls}개" : "")}{(w.ViaDoor != "" ? $", 남의 문 {w.ViaDoor}으로(열고 지나가 원래 닫혀 있었으면 닫음)" : "")}{(w.OthersRound ? " — 놓인 벽을 피하는 길" : "")}" + destNote + (pick.NamedFacts.Count > 0 ? $" [지난 실패: {destPast}]" : ""), CatDest, "dest");
                }
            }
            // 5 · 6: no known way (or new ground first) — the exploration rules toward the destination, below
        }

        // ---- what was started is kept; an exit question of the run that waits for its answer is answered now (설계 2-4 2) —
        // "continue" would only keep the body standing for it. turns: the run offers a room's exits (travel_turn rows);
        // answered: the exit the script already took is one of them (the body is on its way to it — the run offers the room's
        // exits while it crosses too: picking among them again at every look would open that exit's record anew each time)
        bool turns = false, answered = false;
        foreach (var r in rows) if (r.Kind == "travel_turn" && Usable(r)) { turns = true; if (r.ExKey == CommitKey) answered = true; }
        bool asks = turns;
        // 못 본 곳 파기: the dig into ground not seen yet broke through — ground new on foot is in the rows: normal exploration from here
        if (own && CommitCat == CatExplore && _commitBlind)
        {
            bool walkNew = false;
            foreach (var r in rows) if (NewExitPickable(r, Usable, dest, f, P)) walkNew = true;
            if (walkNew) { string bk = CommitKey; ClearCommit(); own = false; stepNote += $" [못 본 곳 파기 '{bk}'로 걸어서 갈 새 곳이 보여 보통 탐험으로]"; }
        }
        if (own && CommitCat == CatExplore && !(turns && !answered))
        {
            if (now - CommitAt < P.MinHoldSeconds) return Take(cont, "M-최소유지", $"시작한 지 {now - CommitAt:F1}초(최소 유지 {P.MinHoldSeconds:F0}초)", null, CommitTier);
            return Take(cont, "M-탐험계속", answered ? "고른 출구로 가는 중이라 이어 감" : "시작한 탐색이 돌고 답할 출구 질문이 없어 이어 감", null, CommitTier);
        }

        // 검수 4 K2: a travel that runs and is not (or no longer) the script's, with no exit question to answer. Its exit was
        // just let go: the run is stopped, and the next look picks among the start rows from where the body stands. A run the
        // script did not start (the goal changed while it ran): it goes on as the script's own from here — the self-recovery
        // counts for it too. (With PreferDig the digs are looked at first, below.)
        if (travelRuns && !own && !turns && !PreferDig)
        {
            if (dropped && stop >= 0) return Take(stop, "M-탐색멈춤", "가던 출구를 뺐으니 도는 탐색을 멈추고 선 자리에서 다시 고름", null, "");
            if (!dropped)
            {
                var kept = Take(cont, "M-하던일유지", "스크립트가 시작하지 않은 탐색이 돌고 있어 이어 감(도는 동안에는 출발 줄이 없음)", null, "");
                // 검수 4b: taken over under the exit's own leave-out key (the gate cell at the end of the run's key), so that a
                // self-recovery stop leaves that gate's start rows out and the dead-end memory meets it; a key with no cell: as it was
                CommitKey = RunExitKey(f.RunningKey) ?? "run:" + f.RunningKey; CommitRunKey = f.RunningKey; CommitCat = CatExplore; CommitTier = ""; CommitAt = now;
                _commitHasT = false; _commitBlind = false;
                return kept;
            }
        }
        // ---- 2-1 · 2-2 · M-가본출구: the exploration rules shared with the gather script, under the move area's names, with
        // M-포기한땅뿐 on. No cell pulls an exploration step (its goal carries no place: 설계 8-4 4)
        pick.Notes = noRetreat + noFood;
        if (others > 0)
            pick.Notes += $" 놓인 벽 {pick.OthersAt}을(를) 파고 지나간 뒤 메우는 선택지 {others}개.";
        if (othersBoom > 0)
            pick.Notes += $" 놓인 벽 {othersBoomAt}을(를) 지나는 선택지 {othersBoom}개는 폭발성 벽이 있어 뺌.";
        if (dest)
            foreach (var r in rows)
                if (r is MoveRunRow dr && dr.Dest && (dr.Explosive || Excluded(dr.ExKey, now) || SpotOut(dr, f, gate, dest, now) != ""))
                { pick.DestRowExcluded = true; break; }
        // 커밋 5 (2-1의 5): a goto / home / grave step explores toward its destination (its straight line in the walk-new score)
        // 사용자 결정 2026-11-15 (MoveRunParams.DriftTiles): a dest step's exploration rows past the fence are not picked
        Func<MoveRow, bool> exUsable = r => ExploreUsable(r, Usable, dest, f, P);
        if (dest && P.DriftTiles > 0f && f.HasDest)
        {
            int fenced = 0; foreach (var r in rows) if (Usable(r) && DriftAway(r, f, P)) fenced++;
            dst.Fence = new DestFence(_nearLine >= 0f, _nearLine, _lineNow, P.DriftTiles, fenced);
            if (fenced > 0)
            {
                destNote += $" [목적지에서 멀어지는 선택지 {fenced}개 뺌: 가장 가까웠던 {_nearLine:F0}칸 + 상한 {P.DriftTiles:F0}칸 밖]";
                pick.Notes += $" 목적지에서 멀어지는 탐험 선택지 {fenced}개는 고르지 않음(목적지에서 가장 가까웠던 {_nearLine:F0}칸 + 상한 {P.DriftTiles:F0}칸 밖).";
            }
        }
        var ask = new ExploreAsk { Hint = null, Asks = asks, Usable = exUsable, Take = Take, Words = dest ? sw + ":" + destNote : "탐험:", MoveNames = true, GivenUpOnly = true,
            Dest = dest && f.HasDest ? (f.DestX, f.DestY) : ((float x, float y)?)null };
        var explored = ExploreStep(rows, f, P, ask, pick, out List<int> known);
        if (explored != null) return (MoveRunPick)explored;

        // ---- 2-4-1 folding: nothing the rules can do by themselves (Decide says it upward, once per gap). A choice only left
        // out for a short while comes back by itself: that is waited for, not said upward.
        int resting = 0;
        // (the failure memory's too: a row it left out — not for another reason (the run itself, an explosive wall) — whose time cap ends
        // within FailExcludeSeconds; not one let go by its ground only, even in its floor)
        foreach (var r in rows)
        {
            if (!(r.ExitMark == AIExploreJudge.ExitNew || r.DigMark != 0)) continue;
            if (Excluded(r.ExKey, now)) { if (_excl[r.ExKey].until - now <= P.FailExcludeSeconds) resting++; continue; }
            if (r is MoveRunRow xr && xr.Explosive || running && r.Key == f.RunningKey) continue;
            var wv = WayAsk(r); if (wv.Skip && !float.IsPositiveInfinity(Way.Cap(wv.Rec)) && wv.ReleaseIn <= P.FailExcludeSeconds) resting++;
        }
        // 검수 1 K2: a known way to the destination only left out for a while (a failure, a self-recovery step, a deferral)
        // comes back by itself — waited for, not said upward as 'no known way'
        string destRest = "", restKey = ""; float restUntil = 0f;
        if (dest)
            foreach (var r in rows)
                if (r is MoveRunRow dr && dr.Dest && Excluded(r.ExKey, now))
                {
                    resting++;
                    if (destRest == "")
                    {
                        var ex = _excl[r.ExKey];
                        destRest = $"'{r.ExKey}'({ex.why}, {ex.until - now:F0}초 남음)";
                        restKey = r.ExKey; restUntil = ex.until;
                    }
                }
        pick.DestRest = destRest;
        bool destRestWait = dest && destRest != "" && !travelRuns && !f.BlindPending && !MoveBlindRules.RoundWait(f.BlindRoundFor);
        if (dest)
        {
            dst.RestKey = restKey;
            dst.RestUntil = restUntil;
            if (destRestWait) dst.Kind = DestStateKind.Resting;
            else if (dst.Kind == DestStateKind.None) dst.Kind = OutsideUnjudged(f) ? DestStateKind.Unknown : DestStateKind.NoWay;
        }
        pick.Nothing = resting == 0 && !travelRuns && !f.BlindPending && !MoveBlindRules.RoundWait(f.BlindRoundFor);
        string wwhy = (dest ? sw + ":" + destNote + DestStateWords.WaitTail(dst, resting) : "") + (resting == 0 ? (dest ? "" : "탐험:") + " 걸어서도 파서도 갈 새 곳이 없고 가 본 출구도 다 다녀옴(위쪽에 사실로 알림)"
            : destRest != "" ? $" 아는 길 {destRest}을(를) 잠시 뺐고 다른 고를 것이 없어 풀리기를 기다림" : $"탐험: 지금 고를 것은 없고 잠시 뺀 것 {resting}개가 풀리기를 기다림") + noRetreat + noFood;
        // meanwhile a known exit inside seen ground is walked — not in danger without a way back, and not when the only one
        // leads back into the room stood in before (M-포기한땅뿐's second half: the body stands)
        bool backKnown = known.Count > 0 && known.TrueForAll(i => LeadsBack(rows[i]));
        if (known.Count > 0 && noRetreat == "" && !BackOnly && !backKnown)
        {
            int k = KnownExitDraw(known, pick);
            return Take(k, "M-기다리며걸음", wwhy + " — 그동안 가 본 출구로 걸으며 살핌", CatExplore, "known-exit");
        }
        if (BackOnly || backKnown) wwhy += " — 남은 출구는 직전에 머문 방으로 돌아가는 것뿐이라 서 있음";
        if (travelRuns) wwhy = "탐험: 탐색이 도는 동안에는 새로 고를 출발 줄이 없음" + noRetreat + noFood;
        else if (f.BlindPending && resting == 0) wwhy = wwhy.Replace("(위쪽에 사실로 알림)", "") + " — 못 본 곳으로 파 들어갈 길을 찾는 중이라 기다림";
        else if (MoveBlindRules.RoundWait(f.BlindRoundFor) && resting == 0) wwhy = wwhy.Replace("(위쪽에 사실로 알림)", "") + $" — 못 본 곳 끝을 차례로 보는 중이라 기다림(한 바퀴 {(int)f.BlindRoundFor}초째, 상한 {(int)MoveBlindRules.RoundWaitSeconds}초)";   // 호스트문채집 검수 2 N2
        if (dropped && stop >= 0) { ClearDestRest(pick, f); return Take(stop, "M-탐색멈춤", wwhy + " — 가던 출구를 뺐으니 도는 탐색을 멈추고 선 자리에서 다시 고름", null, ""); }
        if (cont >= 0) { ClearDestRest(pick, f); return Take(cont, "M-하던일유지", wwhy + " — 하던 일은 이어 감", null, ""); }
        if (stop >= 0 && f.Standing) { ClearCommit(); pick.Nothing = false; ClearDestRest(pick, f); NoteStop(now, P); return Take(stop, "M-탐색멈춤", wwhy.Replace("(위쪽에 사실로 알림)", "(멈춘 뒤 선 자리에서 다시 봄)") + " — 서서 기다리기만 하는 탐색을 멈춤", null, ""); }
        if (wait >= 0) return Take(wait, "M-기다림", wwhy, null, "");
        pick.Rule = "M-할일없음"; pick.Why = wwhy + stepNote; Count(pick.Rule);
        return pick;
    }

    static WayValue RowWay(MoveRunRow r, float now)
        => r.Way ?? AIWayRules.FromKnown(r.DestSteps >= 0 ? r.DestSteps : 0, new WayWalls(r.DestWalls >= 0 ? r.DestWalls : 0), 0f, 0, 0f, now);

    static bool OutsideUnjudged(MoveRunFacts f)
        => f.HasDest && !f.DestJudged && Math.Max(Math.Abs(f.DestX - f.X), Math.Abs(f.DestY - f.Y)) > AIWindowLeg.Radius;

    static void ClearDestRest(MoveRunPick pick, MoveRunFacts f)
    {
        if (pick.DestState == null || pick.DestState.Kind != DestStateKind.Resting) return;
        pick.DestState.Kind = OutsideUnjudged(f) ? DestStateKind.Unknown : DestStateKind.NoWay;
    }
}

// The move rules as the frame's third area (설계 4-1). The brain's wiring (AIBrain.MoveScript.cs) calls MoveRunState.Decide
// directly; this is the same call through the frame's interface.
public sealed class MoveStepRules : IStepRules
{
    public static readonly MoveStepRules It = new MoveStepRules();
    MoveStepRules() { }
    // an on/off switch file pair: the off file wins, then the on file, else the default (AITestSwitches: salvtake)
    public static bool SwitchOn(bool defaultOn, bool onFile, bool offFile) => !offFile && (onFile || defaultOn);
    public static int JudgeKeyTrapped(int key) { unchecked { return key * 31 + 0x6A09E667; } }
    // Keeps a cached closed-way verdict while fresh and within movement tolerance.
    public static bool RoundKept(bool found, float ageSeconds, int moved, int wayTiles, float dist, bool planCKeep)
        => found ? ageSeconds <= 5f && moved <= (planCKeep ? Math.Max(2, wayTiles / 10) : 2)
            : ageSeconds <= 10f && moved <= Math.Max(6, (int)(dist / 8f));
    public string Area => "move";
    // Exploration, goto, home, and grave steps (follow is outside this area).
    public bool Owns(GoalKind kind) => kind == GoalKind.Explore || MoveRunState.IsDest(kind);
    // When the build makes map-verdict dig choices for a goto / home / grave step: the
    // move rules are in charge of when it has no walk to the destination (AIBrain.Candidates.Explore.cs; the walk is in the craft
    // list lCraft, a goal dig), or the rules want a way out (MoveScriptWayOut). While a walk runs the verdict is not asked
    // (JudgeDigs: not while a TunnelSkill runs). The exploration step has its own branch (AIExploreJudge.DigsOffered).
    public static bool DestDigs(bool inCharge, GoalKind kind, bool destWalkRow, bool wayOut) => inCharge && MoveRunState.IsDest(kind) && (wayOut || !destWalkRow);
    public StepScriptState NewState(uint seed) => new MoveRunState(seed);
    public StepPick Pick(IReadOnlyList<StepRow> rows, StepFacts facts, StepScriptState state)
    {
        var list = new List<MoveRow>(rows.Count);
        foreach (var r in rows) list.Add((MoveRow)r);
        return ((MoveRunState)state).Decide(list, (MoveRunFacts)facts, MoveRunParams.Default);
    }
    // the exploration step's progress (설계 2-0): a newly seen cell, MoveTiles of movement
    public bool Progress(StepScriptState state, StepFacts before, StepFacts now)
    {
        var a = (MoveFacts)before; var b = (MoveFacts)now; var P = MoveRunParams.Default;
        if (b.SeenCells >= 0 && a.SeenCells >= 0 && b.SeenCells > a.SeenCells) return true;
        // 커밋 5 (2-0): a goto / home / grave step — the destination nearer by more than ArriveGainTiles (not the movement)
        if (b is MoveRunFacts mb && MoveRunState.IsDest(mb.Step))
            // 검수 1 K1: the running walk's plan shorter by more than ArriveGainTiles, or a wall more broken, is progress too
            return a is MoveRunFacts mw && (mb.WalkLeft >= 0 && mw.WalkLeft >= 0 && mb.WalkLeft < mw.WalkLeft - P.ArriveGainTiles || mb.WallsMined > mw.WallsMined && mw.WallsMined >= 0 && mb.RunningKey == mw.RunningKey)
                || mb.HasDest && a is MoveRunFacts ma && ma.HasDest
                && Math.Sqrt((mb.X - mb.DestX) * (mb.X - mb.DestX) + (mb.Y - mb.DestY) * (mb.Y - mb.DestY)) < Math.Sqrt((ma.X - ma.DestX) * (ma.X - ma.DestX) + (ma.Y - ma.DestY) * (ma.Y - ma.DestY)) - P.ArriveGainTiles;
        return Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)) >= P.MoveTiles;
    }
    public string BlockedWhy(StepScriptState state, StepPick pick) => pick != null && pick.Replan ? pick.ReplanReason : null;
}

// 이동 갇힘 파나감 2 (HEAD 2026-11-16): the dig keys a trapped build offered, per character — a walk of such a key keeps no wall
// closed (AIBrain.MoveScriptCloseWall). Every judging build starts afresh (Judged); a key counts for Seconds after its mark (the
// pick and the walk's start come within it; a key left over from an old build does not open a later walk)
public sealed class TrappedDigs
{
    public const float Seconds = 30f;
    private readonly Dictionary<string, (HashSet<string> keys, float at)> _by = new Dictionary<string, (HashSet<string>, float)>(StringComparer.Ordinal);
    public void Judged(string who, float now) => _by[who ?? ""] = (new HashSet<string>(StringComparer.Ordinal), now);
    public void Mark(string who, string key, float now)
    {
        if (string.IsNullOrEmpty(key)) return;
        if (!_by.TryGetValue(who ?? "", out var e)) e = (new HashSet<string>(StringComparer.Ordinal), now);
        e.keys.Add(key); _by[who ?? ""] = (e.keys, now);
    }
    public bool Open(string who, string key, float now) => key != null && _by.TryGetValue(who ?? "", out var e) && now - e.at <= Seconds && e.keys.Contains(key);
}
