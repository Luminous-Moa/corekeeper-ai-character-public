// AIMoveRun — the move / exploration area's own rules (이동·탐험 스크립트 설계 2026-11-13, 2장; 커밋 4: the exploration step).
// Unity-free (core-tests MV, MVH). The third area of the step scripts' frame (Core/AIStepScript.cs: gather, craft, move).
//
// While an exploration step runs and the move script is on (by default; AIPlayers/movescript.off turns it off), the brain hands its built choices here as rows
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
// A halt of the running exploration (TravelSkill stops without ending: 설계 2-3) is told by the wiring as a value
// (MoveRunFacts.Halt, once per halt: HaltId) and leaves its memory here before the next exit is picked (HaltNote).
// Self-recovery (2-0): progress is newly seen cells or MoveTiles moved; StallSeconds without it leaves the exploration's
// exit out for StallExcludeSeconds and steps on; from the third step (or the watch's travel-like repeat) digging is looked
// at first; GlobalStallSeconds without a new cell counts as the limit (upward). Stops of a run that only stands in a row with nothing
// said upward for StopChainSeconds are said upward too (실기 2 점검표 44: new cells kept coming, so no count ran out).
// 커밋 5 — goto · home · the grave (설계 2-5; Step = Goto / Home / Grave): after the interrupts
//   M-목적지도착동작      the step's grave in view is opened
//   M-무덤뒤정리         (사용자 결정 바꿈 2) the grave recovered: the bag sorted once, the hotbar put back (the wiring's BagTidySkill;
//                       the step's end waits for it: AIBrain.MoveScriptGraveTidyHolds)
//   M-기지벽블록줍기 · M-기지벽다시막음   (바꿈 1) past the base edge walls the edge way opened: a wall block picked up, the
//                       opening closed again (the base keeping's own repair rows — AIEdge.Guard.cs, EdgeFillSkill)
//   M-가던길계속          the destination walk the script started (or one it found running) goes on
//   M-목적지로 · M-기지벽지름길   the destination walk (2-5-1: the base edge way when it is EdgeShortcutGainTiles shorter and can
//                       be closed again — else the way round; a way breaking more than BreakMaxWalls walls: new ground
//                       toward the destination first)
//   M-목적지쪽탐험 · M-목적지쪽파기   no known way: the exploration rules with the destination in the walk-new score (2-1의 5),
//                       then digging (the map verdict's digs, built for these steps too: MoveStepRules.DestDigs)
//   said upward: "{가기|귀환|무덤}: … 아는 길 없음 …" when nothing is left
//   (사용자 결정 2026-11-15) the fence: exploration rows past the nearest + DriftTiles are not picked; the body past it is
//                       said upward once per crossing ("… 에서 멀어짐 — 가장 가까웠던 N칸에서 지금 M칸")
// Not here yet (커밋 6 · 7): follow, the fight's Taken / Released (2-8's leave-out is here: DeferDest, nothing calls it yet), MOVE-FORK blocked.
using System;
using System.Collections.Generic;

// Why the running exploration stands (AITravel's TravelSkill.Halt — the places of 설계 2-3's table)
public enum MoveHalt
{
    None,
    Gone,            // 1  the chosen exit is no longer an exit of the room (TakeReserved)
    NavFail,         // 2  the walk failed (the navigator)
    Blocked,         // 3  the chosen exit was blocked / looks different while crossing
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
    // chosen exit is not found in it again (AITravelRules.RelostReason); no wall or collision was read. Handled as Blocked was
    // (the exit left out FailExcludeSeconds). Blocked stays for a reason with '건너는 중' and no RelostMark (older words)
    Relost,
}

// The move area's own numbers. The exploration's numbers proper are MoveScriptParams (shared with the gather script: a
// public field added there is one of GatherScriptParams too — core-tests MVD's shape check); what only this area reads is here.
public sealed class MoveRunParams : MoveScriptParams
{
    public float LostAgainSeconds = 30f;           // 2-3 7: a second 'cell not confirmed' halt within this is handled like a failed walk
    public int NavFailDig = 2;                     // 2-3 2: the same exit's walk failed this many times in a row: digging is looked at first
    // 실기 2 점검표 44 (B3 ex2-a t=445.3~580.2: M-탐색멈춤 five times in room 240 and the corridor beside it, 134.9 s with no
    // request upward — a few new cells on every walk, so no count ran out; 검수 review-risk12 (2) (c): ~140 s from a look gap
    // of 6 s): stops of a run that only stands (M-탐색멈춤 '서서 기다리기만 하는 탐색을 멈춤', 2-3 0-1 — not the stops of an exit a
    // self-recovery step let go: those count as steps) each within StopChainLinkSeconds of the one before are one chain; a chain of at least two
    // stops with no request upward since its first one is said upward once StopChainSeconds have passed from its first stop
    // (still at most once per ReplanGapSeconds). Rooms are not read: 5 of the live run's 9 stops stood on a corridor (room 0).
    // A fight between the stops does not break the chain (검수 review-stopgap 1: B3 ex2-a had COMBAT MODE 476.9~489.6 and
    // 554.5~558.4 inside it — Away() every frame of a fight): only StopChainLinkSeconds, a request upward and a new goal (a new state) do
    public float StopChainLinkSeconds = 60f, StopChainSeconds = 60f;
    public float BaseStopExcludeSeconds = 300f;    // 이동기지벽 검수 1 중2: a choice whose walk found no way without breaking a base wall (MoveRunState.NoteEnd)
    // ---- 커밋 5: goto · home · the grave (설계 2-0 · 2-1의 5 · 2-5 · 2-5-1 · 2-7 '한곳')
    public float ArriveGainTiles = 2f;             // 2-0: progress of these steps — the planned way (else the straight line) to the destination shorter by more than this than at the last progress, fewer walls left on it, or a newly seen cell
    public int BreakMaxWalls = 4;                  // 2-5-1: a way that breaks more walls than this (= the map verdict's DigMaxWalls): a walk to new ground toward the destination first
    public float DestTiles = 1f;                   // 2-1의 5: the walk-new score adds the straight line from an exit's new ground to the destination, times this
    // 사용자 결정 2026-11-14 (바꿈 1, 2-5-1 첫 줄을 바꿈): the base edge way (the build's 우회 줄 digedge:x,y) is taken when it is at
    // least EdgeShortcutGainTiles shorter (AITunnelSearch.EstTiles; the build offers it from DetourGainTiles) and the walls it opens
    // can be closed again (blocks in the bag, or room for the dropped ones; none someone else made) — past them (ReclosePassTiles
    // from each, on the destination's side) a wall block lying within RecloseNearTiles is picked up when the bag has too few,
    // then the base keeping's repair row closes them. No repair row within RecloseWaitSeconds: left open (said in the reason
    // and the record line) and no edge way again in this step
    public float EdgeShortcutGainTiles = AITunnelSearch.DetourGainTiles;
    public float ReclosePassTiles = 1.5f, RecloseWaitSeconds = 10f, RecloseNearTiles = 8f;
    // 사용자 결정 2026-11-14 (바꿈 2): the grave's recovery is followed by one bag sort; the step's end waits for it at most this long
    public float GraveTidyHoldSeconds = 20f;
    // 재검수 3 K5: a goto / home step whose walk opened a wall (the base edge, someone else's) waits at most this long at its arrival
    // for the wall to be closed again (the step's end held, as the grave's sort is; then it ends — left-open line and event)
    public float ArriveHoldSeconds = 15f;
    // 재검수 3 고치면 좋음: the way planned with someone else's walls closed is taken only within AIDetonateRules.AvoidWayOk of the
    // plain way (the way round explosive walls' limit: + AvoidExtraTiles); longer — as if there were none (the break-through test)
    // 2-8 (자리만: the fight's Released 'Deferred' is not sent in this tree and 커밋 6 registers the handler): the destination
    // walk left out DeferSeconds (twice that the second time), exits within DangerTiles of the deferred place too
    public float DeferSeconds = 120f;
    // 사용자 결정 2026-11-15 "1. 고치자" (커밋 5 실기 ⑥b·⑤: with no way in, the walk-new score always found an outlet on open
    // ground and the body went 48~66 tiles from the destination, the upward fact late or never): the step remembers the
    // nearest the body came to its destination (straight line). An exploration row (walk / dig / known exit — its new ground,
    // else its gate) farther than nearest + DriftTiles and farther than the body now is not picked (a dest step's fence: rows
    // back toward the destination stay pickable from beyond it); a running exploration of the script whose target is such is
    // let go. The body farther than nearest + DriftTiles (a fight, a long way round) is said upward once per crossing; back
    // within nearest + DriftTiles - ArriveGainTiles the crossing is over. <= 0: off (as before)
    public float DriftTiles = 16f;
    // 사용자 결정 2026-11-15 "파고 들어가게 고치자" (gpt막힘조사 findings.md: the map verdict's digs reach only seen ground within 4
    // walls and 30 steps, the unlimited way out opened only with the no-progress watch — "그런 걸 뚫고 가는 게임이야 이건"): with no
    // new ground on foot and no verdict dig, an exploration (or a dest step's 'no known way' exploration) is offered digs into
    // ground not seen yet — the watch's way out (AIBrain.DigOutSteps, a remembered exploration end by a planned way through
    // walls) opened for it, at most DigBlindMaxWalls walls and DigBlindMaxWalkTiles walked tiles on the way (not the verdict's 30).
    // <= 0: off (as before)
    public int DigBlindMaxWalls = 16;
    public int DigBlindMaxWalkTiles = 80;
    public static readonly MoveRunParams Default = new MoveRunParams();
    public static MoveRunParams For(string memberId) => Default;
}

public sealed class MoveRunFacts : MoveFacts
{
    public GoalKind Step = GoalKind.Explore;
    public int Room;                   // the id of the room the body stands in (AITravel.AreaId; 0: a corridor, or not known)
    public MoveHalt Halt;              // the travel that runs is halted: why
    public string HaltId = "";         // … and which halt it is (the run and the halt's own key): its memory is left once
    public bool Standing;              // the travel that runs stands (halted, or waiting for its exit answer): no "continue" is offered
    // 커밋 5 — a goto / home / grave step (the wiring fills these for those steps only)
    public bool HasDest; public float DestX, DestY;   // the destination (goto: the place's centre, home: the base, the grave: its tile)
    public string DestLabel = "", DestWhy = "";        // its name, and why the build offers no walk there ("" not known)
    public bool BodyInside;            // 바꿈 1: the body stands inside this character's base plan (AIEdge.IsInside)
    public int BlocksInBag = -1;       // 바꿈 1: wall blocks in the bag (-1 not read)
    public (int x, int y)[] EdgeOpen;  // 바꿈 1: of the edge walls the edge way opened (MoveRunState.EdgeTiles), those open now
    public bool TidyOwed;              // 바꿈 2: the grave was recovered and the one bag sort waits
    // 검수 1 K1: a destination walk that runs (its rows are not in the build then) — the tiles left on the plan it follows
    // (from the plan tile nearest the body), the walls left on it, the walls it broke so far (TunnelSkill); -1 none / not known
    public int WalkLeft = -1, WalkWallsLeft = -1, WallsMined = -1;
    // 재검수 K3: the wall someone else made that this step broke through (MoveRunState.OthersTile) has no wall now; that block in the bag
    public bool OthersOpen; public int OthersBlocks = -1;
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
    // 실기 1 D4: the room a walking exit is offered for (AICandidate.exploreArea — a room's start / restart / turn: its id; a
    // corridor way: 0); -1 not a walking exit. A dead end is left out for the side it was gone into from (MoveRunState)
    public int Side = -1;
    // 커밋 5 — a goto / home / grave step's rows (the wiring fills them; -1 / null: not known)
    public bool Dest;                  // a walk to the destination: a goal dig (progress, not the map verdict's, not a way out) — dig:x,y, or the edge way
    public bool Detour;                // … the base edge way (AICandidate.digDetour: the build's 우회 줄, offered when DetourGainTiles shorter)
    public int DestSteps = -1, DestWalls = -1;   // 설계 3-2: its planned way's tiles and the walls (roots, objects) it breaks
    public (int x, int y)[] EdgeTiles;           // the base edge walls its way opens (AICandidate.digEdgeOk)
    public float EdgeGain = -1f;                 // the edge way: estimated walking tiles it saves (AITunnelSearch.EstTiles of the two plans)
    public int EdgeOthers;                       // the edge way: of its edge walls, those someone else made (a made wall item this character does not remember placing)
    public bool EdgeBagRoom;                     // the edge way: the bag has room for the block its first edge wall drops
    public bool DestInside;                      // the walk's stand is inside this character's base plan
    public (int x, int y)[] Tiles; public bool Outside;   // an edge repair row (edgerepair): its tiles; the variant closing from outside (":out")
    public bool WallBlock, ComesByItself;         // a pickup row: of a wall block; the game pulls it in already
    // 사용자 결정 3: the walls someone else made that this row's way breaks (every dig the rules may pick: a destination walk, the
    // edge way, a way out, the map verdict's dig) and the first of them "(x,y)" — such a row is never picked
    public int OthersWalls; public string OthersAt = "";
    // 이동기지벽 검수 1 중2: the base wall band cells (any member's plan, own too; none when trapped) this row's way breaks and the first —
    // such a row is not picked (the walk keeps the band closed); the way round found clears it (OthersRound)
    public int BandWalls; public string BandAt = "";
    // 재검수 K3 (HEAD 결정): OthersRound — the way shown is the one planned with those walls closed (the walk keeps them closed:
    // TunnelSkill.CloseWall); with no such way, OthersCanClose — exactly one such wall and its block can be had again (in the bag or
    // room for it), OthersObj that block — then it may be broken through and the same block put back on the same tile
    public bool OthersRound, OthersCanClose; public int OthersObj;
    public int OthersRoundLong = -1;             // 재검수 3: the way round them was found but longer than AvoidWayOk allows (its tiles; -1 none)
    public string ViaDoor = "";                  // 호스트 문 (사용자 결정 2026-11-15): the first door someone else placed the way opens, passes and closes "(x,y)" ("" none)
    public int ItemId;                           // a pickup row: the item (재검수 K3: the block to put back)
    public bool Blind;                           // 못 본 곳 파기 (MoveRunParams.DigBlindMaxWalls): a dig into ground not seen yet (a way out row, DigOut)
}

public sealed class MoveRunPick : MovePick
{
    public bool Nothing;               // nothing the rules can do by themselves (said upward)
    public string Halt = "";           // the halt whose memory this look left ("" none)
    public bool Tidy;                  // 바꿈 2: start the bag sort after the grave (the wiring's BagTidySkill; Index -1)
    public string EdgeNote = "";       // 바꿈 1: what happened to the opened edge walls at this look ("" nothing) — the wiring's record line
    public string DestRest = "";       // 검수 1 K2: the known way to the destination left out for a while (its key, why, seconds left; "" none)
    public string EdgeOpenSay = "";    // 검수 1 · 사용자 결정 4: the opened base edge walls left open (said upward: "기지 벽 (x,y)를 열어 둔 채 지나옴(까닭)")
    public string OthersAt = "";       // 사용자 결정 3: a way left out because it breaks a wall someone else made — the first such wall "(x,y)" ("" none)
    public string OthersNoWhy = "";    // 재검수 K3: why that wall is not broken through and closed again ("" it may be / none)
    public bool PlaceBack; public int PlaceX, PlaceY, PlaceObj;   // 재검수 K3: put that block back on that tile now (the wiring starts PlaceSkill; Index -1)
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
    string _haltSeen = "", _navKey = ""; int _navN; float _lostAt = -999f;
    public int Halts;
    // 실기 1 D4 (B2 ex2-corr #341~#367 t=702.8~765.6: the run from room 854 through the gate (2,81) ended in a dead end at once,
    // so 'exit:2,81' was left out 120 s — and the corridor's one way back into 854 is that very gate: the body stood 62 s in
    // the pocket): the side (MoveRunRow.Side) each dead end / loop was gone into from, with the leave-out it made. A row of
    // the same gate offered from another side is the way back out (설계 2-3 10·11 '온 쪽으로 되돌아 나감'), not the dead end
    int _commitSide = -1;
    readonly Dictionary<string, (int side, float until)> _deadSide = new Dictionary<string, (int, float)>(StringComparer.Ordinal);
    public readonly SortedDictionary<string, int> ByHalt = new SortedDictionary<string, int>(StringComparer.Ordinal);

    // 실기 2 점검표 44: the chain of stops not said upward (MoveRunParams.StopChainSeconds) — its first and last stop, how many
    float _chainFirst = -999f, _chainLast = -999f; int _chainN;

    public MoveRunState(uint seed) : base(seed) { }

    // ---- 커밋 5: goto · home · the grave
    public const string CatDest = "dest", CatEdge = "edge", TidyKeyHead = "bagtidy:";
    public static bool IsDest(GoalKind k) => k == GoalKind.Goto || k == GoalKind.Home || k == GoalKind.Grave;
    public static string StepWord(GoalKind k) => k == GoalKind.Goto ? "가기" : k == GoalKind.Home ? "귀환" : k == GoalKind.Grave ? "무덤" : "탐험";
    // a running walk the build makes for a destination (AIPlaces Go / AIBase home walk / the grave's WalkTo): dig:x,y or the edge way digedge:x,y
    public static bool DestWalkKey(string key) => !string.IsNullOrEmpty(key) && (key.StartsWith("dig:", StringComparison.Ordinal) || key.StartsWith("digedge:", StringComparison.Ordinal));
    // 2-0: the anchors of the destination's progress (the value at the last progress: a slow approach adds up)
    float _destLine = -1f; int _destPlan = -1, _destWalls = -1;
    public int DestExplores, DestDigs;
    // 바꿈 1: the edge walls the last edge way opens (or the only way through the edge), the side it ends on, when the body got past
    (int x, int y)[] _edgeTiles; bool _edgeOn, _edgeOpened, _edgeInside, _edgeNoMore; float _edgePastAt = -1f;
    readonly HashSet<(int x, int y)> _edgeDone = new HashSet<(int x, int y)>();
    public bool EdgeOn => _edgeOn;
    public bool EdgeNoMore => _edgeNoMore;
    // 재검수 K3 (HEAD 결정): a wall someone else made, broken through on the only way there is (one wall, its block can be had), to
    // be closed again with the same block on the same tile — the walk breaks only it (OthersAllow: TunnelSkill.CloseWall leaves it open)
    public const string CatOthers = "others";
    bool _othersOn, _othersOpened, _othersNoMore; (int x, int y) _othersTile; int _othersObj; float _othersPastAt = -1f;
    readonly HashSet<(int x, int y)> _othersDone = new HashSet<(int x, int y)>();
    public bool OthersOn => _othersOn;
    public (int x, int y)? OthersTile => _othersOn ? _othersTile : ((int x, int y)?)null;
    public (int x, int y)? OthersAllow => _othersOn && !_othersOpened ? _othersTile : ((int x, int y)?)null;
    public int OthersObj => _othersObj;
    // 재검수 3 K5: past someone else's wall broken through (the frame asks it every 0.25 s and asks for a look at once)
    public bool OthersPast(float x, float y, bool hasDest, float dx, float dy, MoveRunParams P) => _othersOn && Tiles(x, y, _othersTile.x, _othersTile.y) >= P.ReclosePassTiles && (!hasDest || Tiles(x, y, dx, dy) < Tiles(_othersTile.x, _othersTile.y, dx, dy));
    // 재검수 3 K5: the step's end is held while a wall it opened is open now, at most ArriveHoldSeconds from the first hold
    float _holdAt = -1f;
    public bool ArrivalHold(float now, bool openNow, MoveRunParams P)
    {
        if (!openNow) { _holdAt = -1f; return false; }
        if (_holdAt < 0f) _holdAt = now;
        return now - _holdAt <= P.ArriveHoldSeconds;
    }
    public (int x, int y)[] EdgeTiles => _edgeOn ? _edgeTiles : null;
    void ArmEdge((int x, int y)[] tiles, bool inside) { _edgeTiles = tiles; _edgeOn = tiles != null && tiles.Length > 0; _edgeOpened = false; _edgeInside = inside; _edgePastAt = -1f; }
    // past the opened edge walls: on the destination's side and ReclosePassTiles from every open one
    public bool EdgePast(float x, float y, bool inside, (int x, int y)[] open, MoveRunParams P)
    {
        if (!_edgeOn || open == null || open.Length == 0 || inside != _edgeInside) return false;
        foreach (var t in open) if (Tiles(x, y, t.x, t.y) < P.ReclosePassTiles) return false;
        return true;
    }
    // 2-8 (자리만): the fight let the body go 'deferred' at (x, y) — the destination walk left out DeferSeconds (twice that the
    // second time, said upward at once), exits within DangerTiles of that place too. Nothing calls it yet (커밋 6: the handler)
    (float x, float y)? _deferAt; float _deferUntil = -1f; int _deferN; bool _deferSay;
    public string DeferDest(float now, float x, float y, MoveRunParams P)
    {
        _deferN++; float secs = P.DeferSeconds * (_deferN >= 2 ? 2f : 1f);
        _deferAt = (x, y); _deferUntil = now + secs; _deferSay = _deferN >= 2;
        string key = CommitCat == CatDest ? CommitKey : "";
        if (key != "") Exclude(key, now + secs, "전투가 미룸");
        ClearCommit();
        return key == "" ? $"미룸 {_deferN}번째: {secs:F0}초" : $"미룸 {_deferN}번째: '{key}'을(를) {secs:F0}초 뺌";
    }
    bool DeferredNear(MoveRow r, float now, MoveRunParams P) => _deferAt.HasValue && now < _deferUntil && (r.Kind == "explore" || r.Kind == "travel_turn")
        && Tiles(r.X, r.Y, _deferAt.Value.x, _deferAt.Value.y) <= P.DangerTiles;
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
            if (!(r is MoveRunRow d) || !d.Dest || d.Detour) continue;
            plan = d.DestSteps; walls = d.DestWalls;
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
    // 검수 1 좋음 1 (HEAD 결정): a blind dig that failed BlindDeadAfter times in this step — it and the blind digs within
    // MoveBlindRules.ClusterTiles of it are not picked again in this step (the first failure: the usual FailExcludeSeconds)
    public const int BlindDeadAfter = 2;
    readonly Dictionary<string, int> _blindFails = new Dictionary<string, int>(StringComparer.Ordinal);
    readonly List<(int x, int y)> _blindDead = new List<(int x, int y)>();
    public int BlindDead => _blindDead.Count;
    bool BlindDeadRow(MoveRow r) => r is MoveRunRow b && b.Blind && _blindDead.Count > 0 && MoveBlindRules.NearAny((int)Math.Round(b.X), (int)Math.Round(b.Y), _blindDead);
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
    // 헤맴 상한 검수 1 고치면 좋음 2: after the halt's memory (HaltNote) — a running exploration of the script whose target lies past
    // the fence is let go ("" or the note)
    string DriftLetGo(MoveRunFacts f, MoveRunParams P, bool ranMine)
    {
        if (P.DriftTiles <= 0f || !f.HasDest || !ranMine || CommitCat != CatExplore || !_commitHasT || !Fenced(_commitTX, _commitTY, f, P)) return "";
        string key = CommitKey;
        ClearCommit();
        return $" [목적지에서 멀어짐: 가던 탐험 '{key}'의 목표({_commitTX:F0},{_commitTY:F0})가 목적지에서 {Tiles(_commitTX, _commitTY, f.DestX, f.DestY):F0}칸(가장 가까웠던 {_nearLine:F0}칸 + 상한 {P.DriftTiles:F0}) — 놓고 다시 고름]";
    }
    // 바꿈 1: why the edge way is not taken now (null: it may be)
    string EdgeWayNo(MoveRunRow e, MoveRunFacts f, MoveRunParams P)
    {
        if (_edgeNoMore) return "앞서 지나온 기지 벽을 다시 막지 못해 이 단계에서는 기지 벽 길을 더 안 감";
        if (_edgeOn) return "앞서 연 기지 벽을 아직 다시 막지 않음";
        float gain = e.EdgeGain >= 0f ? e.EdgeGain : AITunnelSearch.DetourGainTiles;
        if (gain < P.EdgeShortcutGainTiles) return $"이득 {gain:F0}칸이 기준 {P.EdgeShortcutGainTiles:F0}칸보다 작음";
        if (e.EdgeTiles == null || e.EdgeTiles.Length == 0) return "열 기지 벽을 모름";
        if (e.EdgeOthers > 0) return $"부술 기지 벽 {e.EdgeTiles.Length}개 가운데 {e.EdgeOthers}개는 남이 지은 벽(만드는 벽 블록인데 이 캐릭터가 놓은 기억이 없음) — 부수지 않고 돌아감";
        foreach (var t in e.EdgeTiles) if (_edgeDone.Contains(t)) return $"이 단계에서 이미 지나고 다시 막은 기지 벽 ({t.x},{t.y})";
        if (f.BlocksInBag < e.EdgeTiles.Length && !e.EdgeBagRoom) return $"다시 막을 벽 블록 {Math.Max(0, f.BlocksInBag)}개(필요 {e.EdgeTiles.Length}개)이고 가방이 차서 부순 블록도 못 주움";
        return null;
    }
    static (int x, int y)? ParseTile(string s) { var m = System.Text.RegularExpressions.Regex.Match(s ?? "", @"^\((-?\d+),(-?\d+)\)$"); return m.Success ? (int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture)) : ((int x, int y)?)null; }
    static string TilesText((int x, int y)[] ts) { var l = new List<string>(); if (ts != null) foreach (var t in ts) l.Add($"({t.x},{t.y})"); return string.Join(" ", l); }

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

    // A skill ended (the brain tells every end while the move rules' goal runs). status: 0 done, 1 failed, 2 cancelled.
    // A failed exploration: its new ground is given up for HeadDropSeconds and its exit left out FailExcludeSeconds
    // (설계 2-3 '출발 실패': the general failure).
    public void NoteEnd(string runKey, int status, string reason, float now, MoveRunParams P)
    {
        if (string.IsNullOrEmpty(runKey) || runKey != CommitRunKey) return;
        string key = CommitKey, cat = CommitCat; bool blind = _commitBlind && cat == CatExplore; float bx = _commitTX, by = _commitTY;
        ClearCommit();
        if (status != 1) return;
        if (cat == CatExplore) DropHead("탐험이 실패함: " + Cut(reason, StepScriptState.FailReasonChars), now, true, P);
        // 이동기지벽 검수 1 중2 (the gather side's BaseEndOut): a walk refused for the base walls it keeps closed (TunnelSkill:
        // BasePlanMap.BaseClosedStop) — no way without breaking a base wall: that choice is left out BaseStopExcludeSeconds, not picked
        // again every FailExcludeSeconds (no new ask upward: the stall rules say it as they say any no-way)
        if (BaseStopEnd(reason)) { Exclude(key, now + P.BaseStopExcludeSeconds, BaseStopWhy); return; }
        Exclude(key, now + P.FailExcludeSeconds, "실패: " + Cut(reason, StepScriptState.FailReasonChars));
        if (blind && (_blindFails[key] = (_blindFails.TryGetValue(key, out int bn) ? bn : 0) + 1) >= BlindDeadAfter) _blindDead.Add(((int)Math.Round(bx), (int)Math.Round(by)));
    }

    public const string BaseStopWhy = "기지 벽을 깨지 않고는 길 없음";
    // 검수 2 (review-2.md 하): the base wall stop's leave-out is let go when the way closed by the bands is found for that row (key) or
    // when a base plan changed (key null: all of them) — a door made, a ring taken down
    public int ReleaseBaseStops(string exKey = null)
    {
        var drop = new List<string>();
        foreach (var kv in _excl) if (kv.Value.why == BaseStopWhy && (exKey == null || kv.Key == exKey)) drop.Add(kv.Key);
        foreach (var k in drop) _excl.Remove(k);
        return drop.Count;
    }
    public static bool BaseStopEnd(string reason) => !string.IsNullOrEmpty(reason) && reason.Contains(BasePlanMap.BaseClosedStop);
    public static string HaltWords(MoveHalt h)
    {
        switch (h)
        {
            case MoveHalt.Gone: return "고른 출구가 사라짐";
            case MoveHalt.NavFail: return "이동 실패";
            case MoveHalt.Blocked: return "건너는 중 출구가 막힘";
            case MoveHalt.Relost: return AITravelRules.RelostHalt;
            case MoveHalt.DarkEdge: return "못 본 쪽 끝에서 더 안 보임";
            case MoveHalt.SideNone: return "고른 쪽이 다 보였고 이어지는 통로 없음";
            case MoveHalt.SideMany: return "고른 쪽이 다 보였고 통로가 여럿";
            case MoveHalt.ArrivedNothing: return "도착했는데 이어지는 곳이 안 보임";
            case MoveHalt.Lost: return "자리를 확인 못 함";
            case MoveHalt.DarkWay: return "통로 앞이 안 보임";
            case MoveHalt.Fork: return "통로 갈림길";
            case MoveHalt.Loop: return "고리(순환)";
            case MoveHalt.DeadEnd: return "막다른 길";
        }
        return "";
    }

    // 설계 2-3 (나): a TravelSkill's halt as a value, from the halt's own observation key and words (AITravel.cs Halt(server,
    // outcome, key, reason): "gone:" "nav:" "dark:" "seen:" "lost:" "fork:" "cycle:" "end:"). crossing: the run was crossing a
    // room to its exit when it halted (not following a corridor). An unknown key: None (no memory is left)
    public static MoveHalt HaltOf(string key, string reason, bool crossing)
    {
        key = key ?? ""; reason = reason ?? "";
        if (key.StartsWith("nav:", StringComparison.Ordinal)) return MoveHalt.NavFail;
        if (key.StartsWith("gone:", StringComparison.Ordinal)) return reason.Contains(AITravelRules.RelostMark) ? MoveHalt.Relost : reason.Contains("건너는 중") ? MoveHalt.Blocked : reason.Contains("도착했지만") ? MoveHalt.ArrivedNothing : MoveHalt.Gone;
        if (key.StartsWith("dark:", StringComparison.Ordinal)) return crossing ? MoveHalt.DarkEdge : MoveHalt.DarkWay;
        if (key.StartsWith("seen:", StringComparison.Ordinal)) return reason.Contains("여럿") ? MoveHalt.SideMany : MoveHalt.SideNone;
        if (key.StartsWith("lost:", StringComparison.Ordinal)) return MoveHalt.Lost;
        if (key.StartsWith("fork:", StringComparison.Ordinal)) return MoveHalt.Fork;
        if (key.StartsWith("cycle:", StringComparison.Ordinal)) return MoveHalt.Loop;
        if (key.StartsWith("end:", StringComparison.Ordinal)) return MoveHalt.DeadEnd;
        return MoveHalt.None;
    }

    // 설계 2-3: what a halt of the exploration the script started leaves in the memory, before the next exit is picked.
    string HaltNote(MoveHalt h, float now, MoveRunParams P)
    {
        string key = CommitKey, did;
        Halts++; string hn = h.ToString(); ByHalt[hn] = ByHalt.TryGetValue(hn, out int n) ? n + 1 : 1;
        switch (h)
        {
            case MoveHalt.Gone: case MoveHalt.Blocked: case MoveHalt.ArrivedNothing: case MoveHalt.Relost:
                Exclude(key, now + P.FailExcludeSeconds, HaltWords(h));
                did = $"출구 '{key}'을(를) {P.FailExcludeSeconds:F0}초 뺌";
                break;
            case MoveHalt.NavFail:
                did = FailedWalk(key, now, P);
                break;
            case MoveHalt.Lost:
                // the first: looked at again from the cell stood on (the wiring makes the analysis anew); again within
                // LostAgainSeconds: like a failed walk
                if (now - _lostAt <= P.LostAgainSeconds) did = "또 자리를 확인 못 함 — " + FailedWalk(key, now, P);
                else did = "선 자리에서 다시 살펴 고름";
                _lostAt = now;
                break;
            case MoveHalt.DarkEdge: case MoveHalt.SideNone: case MoveHalt.DarkWay:
                if (HeadOn) { did = $"그쪽 갈래 끝({HeadX:F0},{HeadY:F0})을 {P.HeadDropSeconds:F0}초 포기"; DropHead(HaltWords(h), now, true, P); }
                else { Exclude(key, now + P.HeadDropSeconds, HaltWords(h)); did = $"출구 '{key}'을(를) {P.HeadDropSeconds:F0}초 뺌"; }
                break;
            case MoveHalt.Loop: case MoveHalt.DeadEnd:
                Exclude(key, now + P.LoopExcludeSeconds, HaltWords(h));
                if (_commitSide >= 0 && _excl.TryGetValue(key, out var dx) && dx.why == HaltWords(h)) _deadSide[key] = (_commitSide, dx.until);
                did = $"출구 '{key}'을(를) {P.LoopExcludeSeconds:F0}초 빼고 온 쪽으로 되돌아 나감";
                break;
            default:   // SideMany, Fork: nothing is remembered — the ways on are picked among
                did = "갈래 가운데 다시 고름";
                break;
        }
        ClearCommit();
        return $" [멈춤({HaltWords(h)}): {did}]";
    }
    string FailedWalk(string key, float now, MoveRunParams P)
    {
        Exclude(key, now + P.FailExcludeSeconds, "이동 실패");
        DropHead("탐험 이동이 실패함", now, true, P);
        if (key == _navKey) _navN++; else { _navKey = key; _navN = 1; }
        if (_navN >= P.NavFailDig) PreferDig = true;
        return $"출구 '{key}'을(를) {P.FailExcludeSeconds:F0}초 빼고 갈래는 {P.HeadDropSeconds:F0}초 포기{(_navN >= P.NavFailDig ? $", 같은 출구에서 {_navN}번째라 파기를 먼저 봄" : "")}";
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
        // 2-8: a second deferral is said upward at once (the leave-out alone would only wait)
        bool deferSay = _deferSay && dest;
        // 사용자 결정 4 (검수 1 고치면 좋음 3): the base edge walls broken through and left open are said upward
        bool edgeSay = pick.EdgeOpenSay != "";
        // 사용자 결정 2026-11-15 (MoveRunParams.DriftTiles): the body went past nearest + DriftTiles — said once per crossing
        bool driftSay = _driftSay && dest;
        if ((pick.Nothing || usedUp || chain || deferSay || edgeSay || driftSay) && MayAskUpward(f, P))
        {
            int chainN = _chainN; float chainFor = now - _chainFirst;
            pick.Replan = true; LastReplanAt = now; Replans++; _chainN = 0; _deferSay = false;
            if (_driftSay) { _driftSay = false; DriftSays++; }
            string where = f.DestLabel != "" ? f.DestLabel : f.HasDest ? $"({f.DestX:F0},{f.DestY:F0})" : "목적지";
            string far = f.HasDest ? $" 지금 목적지에서 {Tiles(f.X, f.Y, f.DestX, f.DestY):F0}칸." : "";
            string rest = pick.DestRest != "" ? $" 아는 길 {pick.DestRest}은(는) 잠시 뺀 것." : "";
            string head = edgeSay ? $"{sw}: {pick.EdgeOpenSay}.{far}"
                : deferSay ? $"{sw}: {where}(으)로 가는 길을 적이 막아 {_deferN}번째 미룸.{far}"
                : driftSay && !pick.Nothing && !usedUp && !chain ? $"{sw}: {where}에서 멀어짐 — 가장 가까웠던 {_nearLine:F0}칸에서 지금 {_lineNow:F0}칸(상한 +{P.DriftTiles:F0}). 목적지 쪽 탐험 {DestExplores}번, 파기 {DestDigs}번 해 봄."
                : dest && pick.Nothing && pick.OthersAt != "" ? $"{sw}: {where}까지 가는 길이 남이 지은 벽 {pick.OthersAt} 너머뿐, 다시 막을 수 없어 부수지 않음{(pick.OthersNoWhy != "" ? "(" + pick.OthersNoWhy + ")" : "")}. 목적지 쪽 탐험 {DestExplores}번, 파기 {DestDigs}번 해 봄.{far}"
                : dest && pick.Nothing ? $"{sw}: {where}까지 아는 길 없음{(f.DestWhy != "" ? "(" + f.DestWhy + ")" : "")}. 목적지 쪽 탐험 {DestExplores}번, 파기 {DestDigs}번 해 봄.{far}"
                : dest && usedUp ? $"{sw}: {where} 쪽으로 진척 없이 {now - _newAt:F0}초.{rest} 목적지 쪽 탐험 {DestExplores}번, 파기 {DestDigs}번 해 봄.{far}"
                : pick.Nothing
                ? $"탐험: 본 땅 둘레에 걸어서 갈 새 곳 {(pick.WalkNew ? "있음" : "없음")}, {DigRange}파서 갈 새 곳 {(pick.DigNew ? "있음" : "없음")}, 가 본 출구 {pick.NKnown}개를 {KnownExitPicks}번 다녀옴(한도 {P.KnownExitTries})."
                : usedUp ? $"탐험: 새로 본 칸 없이 {now - _newAt:F0}초. 걸어서 갈 새 곳 {(pick.WalkNew ? "있음" : "없음")}, {DigRange}파서 갈 새 곳 {(pick.DigNew ? "있음" : "없음")}, 가 본 출구 {pick.NKnown}개."
                : $"탐험: 서서 기다리기만 하는 탐색을 {chainN}번 멈춤(첫 멈춤 뒤 {chainFor:F0}초, 그동안 위쪽 알림 없이 다시 고르기만 함). 새로 본 칸 없이 {now - _newAt:F0}초, 걸어서 갈 새 곳 {(pick.WalkNew ? "있음" : "없음")}, 파서 갈 새 곳 {(pick.DigNew ? "있음" : "없음")}, 가 본 출구 {pick.NKnown}개.";
            // 못 본 곳 파기 (MoveRunParams.DigBlindMaxWalls; off: as before): nothing to pick / no progress — the digs into ground not seen yet tried, and why there are none
            if (P.DigBlindMaxWalls > 0 && (pick.Nothing || usedUp) && (dest || f.Step == GoalKind.Explore)) head += $" 못 본 곳 파기 {BlindDigs}번 해 봄{(f.BlindNote != "" ? "(" + f.BlindNote + ")" : "")}."
                + (MoveBlindRules.RoundOver(f.BlindRoundFor) ? $" 못 본 곳 끝을 다 보기 전에 상한 기다림 넘김({(int)MoveBlindRules.RoundWaitSeconds}초)." : "");   // 호스트문채집 검수 2 N2
            // 헤맴 상한 검수 1 고치면 좋음 1: with another fact said (the edge, a deferral, nothing to pick, no progress, a chain of stops) both are kept
            if (driftSay && (edgeSay || deferSay || pick.Nothing || usedUp || chain)) head += $" 목적지에서 가장 가까웠던 {_nearLine:F0}칸에서 지금 {_lineNow:F0}칸으로 멀어짐(상한 +{P.DriftTiles:F0}).";
            pick.ReplanReason = head + $" 스스로 바꿔 본 횟수 {StallSteps}(한도 {P.MaxSelfSteps}), 잠시 뺀 것 {ExcludedCount(now)}개{(ExcludedCount(now) > 0 ? ": " + ExcludedText(now) : "")}.{pick.Notes}"
                + $" 체력 {f.Hp}/{f.MaxHp}{(f.Hunger >= 0 ? $", 배고픔 {f.Hunger}/100" : "")}. 스크립트는 답을 기다리는 동안 {(pick.Index >= 0 ? "'" + pick.Rule + "'(으)로 움직임" : "서 있음")}.";
        }
        return pick;
    }

    MoveRunPick Pick1(IList<MoveRow> rows, MoveRunFacts f, MoveRunParams P, MoveRunPick pick)
    {
        float now = f.Now;
        // the rules were away (a fight, a list, the switch): what they had started is not held, the clocks start over
        if (_has && (_away || now - LastDecisionAt > P.AwaySeconds) && f.RunningKey != CommitRunKey) { ClearCommit(); _has = false; }
        if (_away) { _progressAt = now; _newAt = now; _ax = f.X; _ay = f.Y; _loop.Clear(); DropHead("스크립트가 자리를 비움(싸움·스위치)", now, false, P); }
        _away = false;
        LastDecisionAt = now;
        NoteRoom(f.Room);

        // ---- progress (설계 2-0, exploration): a newly seen cell, or MoveTiles away from where progress was last seen
        // 커밋 5 (2-0): a goto / home / grave step's progress — the destination nearer (planned way, else the straight line) by
        // more than ArriveGainTiles, fewer walls left on the way, or a newly seen cell; not the MoveTiles of movement
        bool dest = IsDest(f.Step); string sw = StepWord(f.Step);
        bool saw = _has && f.SeenCells >= 0 && _seen >= 0 && f.SeenCells > _seen;
        bool moved = !dest && _has && Math.Max(Math.Abs(f.X - _ax), Math.Abs(f.Y - _ay)) >= P.MoveTiles;
        bool closer = dest && DestCloser(f, rows, P) && _has;
        if (!_has || saw || moved || closer)
        {
            if (_has && now - _progressAt > P.WasteFloorSeconds) WastedSeconds += now - _progressAt;
            _progressAt = now; _ax = f.X; _ay = f.Y;
            if (!_has || saw || closer) _newAt = now;
            if (saw || closer) { StallSteps = 0; PreferDig = false; KnownExitPicks = 0; }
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
            Exclude(CommitKey, now + P.StallExcludeSeconds, "진척 없음");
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
        // ---- 설계 2-3: a halt of the exploration the script started leaves its memory, once
        if (f.Halt != MoveHalt.None && (f.HaltId ?? "") != _haltSeen)
        {
            _haltSeen = f.HaltId ?? "";
            if (running && f.RunningKey == CommitRunKey && CommitCat == CatExplore) { pick.Halt = f.Halt.ToString(); stepNote += HaltNote(f.Halt, now, P); }
        }
        else if (f.Halt == MoveHalt.None) _haltSeen = "";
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
            if (DeadEndExit(r)) { Exclude(r.ExKey, now + P.LoopExcludeSeconds, "막다른 길"); if (r.ExKey == CommitKey) ClearCommit(); continue; }
            bool nearEnemy = r.EnemyDist >= 0f && (r.OneHitEnemy || Careful && r.EnemyDist <= P.DangerTiles);
            if (nearEnemy) { Exclude(r.ExKey, now + P.AvoidSeconds, "적 근처"); if (r.ExKey == CommitKey) ClearCommit(); avoided++; }
        }
        bool own = running && f.RunningKey == CommitRunKey && cont >= 0;
        // 검수 4 K1: a dig whose way breaks an explosive wall is never usable
        int boom = 0; foreach (var r in rows) if (r is MoveRunRow xr && xr.Explosive) boom++;
        if (boom > 0) stepNote += $" [폭발성 벽을 부수는 길이라 뺀 선택지 {boom}개]";
        // 사용자 결정 3 (2026-11-14, 호스트 기지 범위가 들어오기 전까지): no way the rules pick breaks a wall someone else made
        // (a wall item a recipe makes that this character does not remember placing — AIDetonate.BuiltWall's reading)
        int others = 0; foreach (var r in rows) if (r is MoveRunRow orr && orr.OthersWalls > 0) { others++; if (pick.OthersAt == "") pick.OthersAt = orr.OthersAt; }
        if (others > 0) stepNote += DigFillRules.On ? $" [남이 지은 벽을 파고 지나간 뒤 메우는 선택지 {others}개: {pick.OthersAt} 등]" : $" [남이 지은 벽을 부수는 길이라 뺀 선택지 {others}개: {pick.OthersAt} 등]";   // 기지벽 파고메우기 커밋 5: a fact with digfill on
        int baseRows = 0; string baseAt = ""; foreach (var r in rows) if (r is MoveRunRow brr && brr.BandWalls > 0) { baseRows++; if (baseAt == "") baseAt = brr.BandAt; }
        if (baseRows > 0) stepNote += DigFillRules.On ? $" [기지 벽을 파고 지나간 뒤 메우는 선택지 {baseRows}개: {baseAt} 등]" : $" [기지 벽을 부수는 길이라 뺀 선택지 {baseRows}개: {baseAt} 등]";   // 이동기지벽 검수 1 중2; 기지벽 파고메우기 커밋 4 (B8): a fact with digfill on
        bool UsableBut(MoveRow r) => !(r is MoveRunRow er && er.Explosive) && (!Excluded(r.ExKey, now) || WayBackOut(r)) && !(running && r.Key == f.RunningKey) && !DeferredNear(r, now, P) && !BlindDeadRow(r);   // (재검수 K3: all but someone else's walls)
        bool Usable(MoveRow r) => UsableBut(r) && (DigFillRules.On || !(r is MoveRunRow eo && (eo.OthersWalls > 0 || eo.BandWalls > 0)));   // 기지벽 파고메우기 커밋 4 (B8): digfill on — a way past base walls is usable (the walk digs and fills)
        // 실기 1 D4: left out only as the dead end / loop that was gone into from another side — this row is the way back out
        bool WayBackOut(MoveRow r) => r is MoveRunRow wr && wr.Side >= 0 && !DeadEndExit(r) && _deadSide.TryGetValue(r.ExKey, out var d) && d.side != wr.Side
            && _excl.TryGetValue(r.ExKey, out var e) && e.until == d.until;
        // 검수 4 K2: while a travel runs the build offers no start rows (AITravel.Compose: only the run's own choices) — 'no
        // walking exit among the rows' then says nothing about the ground. travelRuns: a moving travel (it offers "continue");
        // dropped: it was the script's and this look let its exit go (a self-recovery step, a wander watch, a dead end, an enemy)
        bool travelRuns = cont >= 0 && running && f.RunningKey.StartsWith("travel:", StringComparison.Ordinal);
        bool dropped = travelRuns && ranMine && CommitKey == "";
        MoveRunPick Take(int i, string rule, string why, string cat, string tier)
        {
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
                _commitSide = r is MoveRunRow sr ? sr.Side : -1;
            }
            Count(rule);
            return pick;
        }

        // ---- R1 danger → retreat, R3 / R4 eating: the frame's interrupts
        var interrupt = Interrupts<MoveRow, MoveRunPick>(rows, f, P, hpFrac, own, cont, Usable, Take, out string noRetreat, out string noFood);
        if (interrupt != null) { if (interrupt.Rule.StartsWith("R1", StringComparison.Ordinal)) DropHead("위급해 물러남", now, false, P); return interrupt; }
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
            // 바꿈 1: past the base edge walls the edge way opened — a wall block picked up, then the opening closed again
            if (_edgeOn)
            {
                var open = f.EdgeOpen ?? new (int x, int y)[0];
                if (open.Length > 0) _edgeOpened = true;
                string danger = f.EnemyDist >= 0f ? $", 틈이 열린 동안 보이는 적 {f.EnemyDist:F0}칸" : "";
                // 검수 1 고치면 좋음 3: the walk through the edge no longer runs (it failed / was cut / let go) — before opening
                // anything the edge is free again; after opening, what is open is closed from whichever side the body is on
                bool walkRuns = running && f.RunningKey == CommitRunKey && cont >= 0 && CommitCat == CatDest;
                bool ownEdge = running && f.RunningKey == CommitRunKey && cont >= 0 && CommitCat == CatEdge;
                bool past = EdgePast(f.X, f.Y, f.BodyInside, open, P), stopped = open.Length > 0 && !walkRuns && !past;
                if (_edgeOpened && open.Length == 0)
                {
                    foreach (var t in _edgeTiles) _edgeDone.Add(t);
                    _edgeOn = false; pick.EdgeNote = "closed " + TilesText(_edgeTiles);
                    stepNote += $" [지나온 기지 벽 {TilesText(_edgeTiles)}을(를) 다시 막음]";
                    if (CommitCat == CatEdge) ClearCommit();
                }
                else if (!_edgeOpened && !walkRuns && !ownEdge)
                {
                    _edgeOn = false; pick.EdgeNote = "released " + TilesText(_edgeTiles);
                    stepNote += $" [기지 벽 길이 벽 {TilesText(_edgeTiles)}을(를) 열기 전에 끝남 — 연 곳 없음]";
                }
                else if (open.Length > 0 && (past || stopped || ownEdge))
                {
                    string how = past ? "지나옴" : "지나가지 못하고 길이 멈춤";
                    if (_edgePastAt < 0f) { _edgePastAt = now; pick.EdgeNote = (past ? "past " : "stopped ") + TilesText(open) + (danger != "" ? $" enemy {f.EnemyDist:F0}" : ""); }
                    if (ownEdge) return Take(cont, "M-기지벽다시막음", $"{sw}: 연 기지 벽 {open.Length}칸 다시 막기를 이어 감{danger}", null, CommitTier);
                    bool Near(MoveRow r) { foreach (var t in open) if (Tiles(r.X, r.Y, t.x, t.y) <= P.RecloseNearTiles) return true; return false; }
                    if (f.BlocksInBag >= 0 && f.BlocksInBag < open.Length)
                    {
                        int best = -1;
                        for (int i = 0; i < rows.Count; i++)
                            if (rows[i] is MoveRunRow pr && pr.Kind == "pickup" && pr.WallBlock && !pr.ComesByItself && Usable(pr) && Near(pr) && (best < 0 || pr.Dist < rows[best].Dist)) best = i;
                        if (best >= 0) return Take(best, "M-기지벽블록줍기", $"{sw}: 연 기지 벽 {open.Length}칸을 다시 막을 벽 블록이 {f.BlocksInBag}개뿐이라 떨어진 블록을 먼저 주움{danger}", CatEdge, "edge-pickup");
                    }
                    for (int i = 0; i < rows.Count; i++)
                    {
                        if (!(rows[i] is MoveRunRow rr) || rr.Kind != "edgerepair" || rr.Tiles == null || rr.Outside == f.BodyInside || !Usable(rr)) continue;
                        bool hits = false; foreach (var t in rr.Tiles) if (Array.IndexOf(open, t) >= 0) hits = true;
                        if (hits) return Take(i, "M-기지벽다시막음", $"{sw}: 기지 벽 길로 {(past ? "지나온 뒤" : "가다 멈춘 뒤")} 연 {open.Length}칸({TilesText(open)})을 {(rr.Outside ? "바깥" : "안쪽")}에서 다시 막음{danger}", CatEdge, "edge-close");
                    }
                    if (now - _edgePastAt >= P.RecloseWaitSeconds)
                    {
                        _edgeOn = false; _edgeNoMore = true;
                        string why = f.BlocksInBag == 0 ? "가방에 벽 블록이 없고 주울 블록도 안 보임" : "보수 줄이 만들어지지 않음";
                        pick.EdgeNote = $"left-open {TilesText(open)} ({why})";
                        pick.EdgeOpenSay = $"기지 벽 {TilesText(open)}를 열어 둔 채 {how}({why}, {P.RecloseWaitSeconds:F0}초 기다림{danger})";
                        stepNote += $" [연 기지 벽 {TilesText(open)}을(를) 다시 막지 못함: {P.RecloseWaitSeconds:F0}초 동안 {why}{danger} — 열어 둔 채 가고, 위쪽에 알리고, 이 단계에서는 기지 벽 길을 더 안 감]";
                    }
                    else stepNote += $" [연 기지 벽 {TilesText(open)}을(를) 다시 막을 줄을 기다림 {now - _edgePastAt:F0}초{danger}]";
                }
            }
            // 재검수 K3 (HEAD 결정): the wall someone else made that was broken through on the only way — the same block back on the
            // same tile right after (past it toward the destination, or the walk stopped); the block picked up first when the bag has
            // none; not within RecloseWaitSeconds: left open, said upward, no such wall broken again in this step
            if (_othersOn)
            {
                bool walkRuns = running && f.RunningKey == CommitRunKey && cont >= 0 && CommitCat == CatDest;
                bool ownPlace = running && f.RunningKey == CommitRunKey && cont >= 0 && CommitCat == CatOthers;
                string tt = $"({_othersTile.x},{_othersTile.y})";
                string danger = f.EnemyDist >= 0f ? $", 틈이 열린 동안 보이는 적 {f.EnemyDist:F0}칸" : "";
                if (f.OthersOpen) _othersOpened = true;
                if (_othersOpened && !f.OthersOpen)
                {
                    _othersDone.Add(_othersTile); _othersOn = false; pick.EdgeNote = "others-closed " + tt;
                    stepNote += $" [지나온 남의 벽 {tt}에 같은 블록을 다시 놓음]";
                    if (CommitCat == CatOthers) ClearCommit();
                }
                else if (!_othersOpened && !walkRuns && !ownPlace)
                {
                    _othersOn = false; pick.EdgeNote = "others-released " + tt;
                    stepNote += $" [남의 벽 {tt}을(를) 지나는 걷기가 그 벽을 부수기 전에 끝남]";
                }
                else if (f.OthersOpen)
                {
                    bool past = Tiles(f.X, f.Y, _othersTile.x, _othersTile.y) >= P.ReclosePassTiles && (!f.HasDest || Tiles(f.X, f.Y, f.DestX, f.DestY) < Tiles(_othersTile.x, _othersTile.y, f.DestX, f.DestY));
                    if (past || !walkRuns || ownPlace)
                    {
                        string how = past ? "지나옴" : "지나가지 못하고 길이 멈춤";
                        if (_othersPastAt < 0f) { _othersPastAt = now; pick.EdgeNote = (past ? "others-past " : "others-stopped ") + tt + (danger != "" ? $" enemy {f.EnemyDist:F0}" : ""); }
                        if (ownPlace) return Take(cont, "M-남의벽다시막음", $"{sw}: 부수고 지나온 남의 벽 {tt}에 같은 블록 다시 놓기를 이어 감{danger}", null, CommitTier);
                        if (f.OthersBlocks == 0)
                        {
                            int best = -1;
                            for (int i = 0; i < rows.Count; i++)
                                if (rows[i] is MoveRunRow pr && pr.Kind == "pickup" && pr.ItemId == _othersObj && !pr.ComesByItself && Usable(pr) && Tiles(pr.X, pr.Y, _othersTile.x, _othersTile.y) <= P.RecloseNearTiles && (best < 0 || pr.Dist < rows[best].Dist)) best = i;
                            if (best >= 0) return Take(best, "M-남의벽블록줍기", $"{sw}: 부수고 지나온 남의 벽 {tt}에 다시 놓을 블록이 가방에 없어 떨어진 것을 먼저 주움{danger}", CatOthers, "others-pickup");
                        }
                        // 재검수 3 K4: a placing that failed (no stand, the tile taken, the hand slot …) is left out FailExcludeSeconds
                        // (NoteEnd) and not started again in that time — the RecloseWaitSeconds limit counts it too
                        string pk = "placeback:" + _othersTile.x + "," + _othersTile.y;
                        bool placeFailed = Excluded(pk, now);
                        if (f.OthersBlocks > 0 && !placeFailed)
                        {
                            ClearCommit();
                            CommitKey = pk; CommitRunKey = CommitKey; CommitCat = CatOthers; CommitTier = "others-close"; CommitAt = now;
                            pick.PlaceBack = true; pick.PlaceX = _othersTile.x; pick.PlaceY = _othersTile.y; pick.PlaceObj = _othersObj;
                            pick.Rule = "M-남의벽다시막음"; pick.Tier = "others-close"; pick.Why = $"{sw}: 부수고 {(past ? "지나온" : "가다 멈춘")} 남의 벽 {tt}에 같은 블록을 다시 놓음{danger}" + stepNote; Count(pick.Rule);
                            return pick;
                        }
                        if (now - _othersPastAt >= P.RecloseWaitSeconds)
                        {
                            _othersOn = false; _othersNoMore = true;
                            string why = placeFailed ? $"같은 블록을 다시 놓지 못함: {Cut(_excl[pk].why, 60)}" : "다시 놓을 블록이 가방에 없고 주울 것도 안 보임";
                            pick.EdgeNote = $"left-open {tt} (others: {why})";
                            pick.EdgeOpenSay = $"남이 지은 벽 {tt}를 열어 둔 채 {how}({why}, {P.RecloseWaitSeconds:F0}초 기다림{danger})";
                            stepNote += $" [부수고 지나온 남의 벽 {tt}을(를) 다시 막지 못함({why}) — 열어 둔 채 목적지로 가고, 위쪽에 알리고, 이 단계에서는 남의 벽을 더 안 부숨]";
                        }
                        else stepNote += $" [남의 벽 {tt}에 {(placeFailed ? "다시 놓기가 실패해 " : "다시 놓을 블록을 ")}기다림 {now - _othersPastAt:F0}초{danger}]";
                    }
                }
            }
            // 3 M-가던길계속: the destination walk the script started goes on (the first MinHoldSeconds: M-최소유지)
            bool ownDest = running && f.RunningKey == CommitRunKey && cont >= 0 && (CommitCat == CatDest || CommitCat == CatEdge);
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
            // 4 M-목적지로 (2-5-1): the walk the build planned; the base edge way (바꿈 1) when it may be closed again behind
            int walk = -1, edgeWay = -1;
            for (int i = 0; i < rows.Count; i++)
            {
                if (!(rows[i] is MoveRunRow d) || !d.Dest || !Usable(d)) continue;
                if (d.Detour) { if (edgeWay < 0) edgeWay = i; } else if (walk < 0) walk = i;
            }
            if (edgeWay >= 0)
            {
                var e = (MoveRunRow)rows[edgeWay];
                string no = EdgeWayNo(e, f, P);
                if (no == null)
                {
                    ArmEdge(e.EdgeTiles, e.DestInside);
                    return Take(edgeWay, "M-기지벽지름길", $"{sw}: 기지 벽을 지나는 길이 돌아가는 길보다 {(e.EdgeGain >= 0f ? e.EdgeGain : AITunnelSearch.DetourGainTiles):F0}칸 짧아 벽 {e.EdgeTiles.Length}칸({TilesText(e.EdgeTiles)})을 부수고 지나간 뒤 다시 막음(가진 벽 블록 {Math.Max(0, f.BlocksInBag)}개)", CatDest, "edge-way");
                }
                destNote = $" [기지 벽을 지나는 길은 안 감: {no}]";
            }
            if (walk >= 0)
            {
                var w = (MoveRunRow)rows[walk];
                bool newExit = false;
                bool askRows = false; foreach (var r in rows) if (r.Kind == "travel_turn" && Usable(r)) askRows = true;
                foreach (var r in rows) if ((r.Kind == "explore" || r.Kind == "travel_turn") && (!askRows || r.Kind == "travel_turn") && !r.Entrance && r.ExitMark == AIExploreJudge.ExitNew && Usable(r)) newExit = true;
                // 검수 1 고치면 좋음 1: … and kept while that exploration runs (its builds have no start rows to tell a new exit by)
                bool exploring = running && f.RunningKey == CommitRunKey && cont >= 0 && CommitCat == CatExplore;
                if (w.DestWalls > P.BreakMaxWalls && (newExit || exploring))
                    destNote += $" [목적지 길이 벽 {w.DestWalls}개를 부숨(한도 {P.BreakMaxWalls}) — 목적지 쪽 새 곳 출구 먼저]";
                else
                {
                    // the way the build has opens the base edge itself (no way round): walked, and closed again behind as far as it can be
                    if (w.EdgeTiles != null && w.EdgeTiles.Length > 0 && !_edgeOn) ArmEdge(w.EdgeTiles, w.DestInside);
                    return Take(walk, "M-목적지로", $"{sw}: 목적지 {(f.DestLabel != "" ? f.DestLabel : "")}(으)로 아는 길{(w.DestSteps >= 0 ? $" {w.DestSteps}칸" : "")}{(w.DestWalls > 0 ? $", 부술 벽 {w.DestWalls}개" : "")}{(w.EdgeTiles != null && w.EdgeTiles.Length > 0 ? $", 기지 벽 {w.EdgeTiles.Length}칸을 지나는 길뿐(지나간 뒤 다시 막음)" : "")}{(w.ViaDoor != "" ? $", 남의 문 {w.ViaDoor}으로(열고 지나가 원래 닫혀 있었으면 닫음)" : "")}{(w.OthersRound ? " — 남이 지은 벽을 피하는 길" : "")}" + destNote, CatDest, "dest");
                }
            }
            // 재검수 K3 (HEAD 결정): no way without breaking a wall someone else made (the build planned none with them closed) —
            // one such wall whose block can be had again is broken through and closed again; else not broken, said as the fact
            // 기지벽 파고메우기 커밋 5: with digfill on this one-wall rule is the walk's own (TunnelSkill digs any such wall and fills it) — not run
            if (walk < 0 && !DigFillRules.On)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    if (!(rows[i] is MoveRunRow b) || !b.Dest || b.Detour || b.OthersWalls <= 0 || b.BandWalls > 0 || !UsableBut(b)) continue;   // 이동기지벽 검수 1 중2: not past a base wall
                    string no = _othersNoMore ? "앞서 부순 남의 벽을 다시 막지 못해 이 단계에서는 더 안 부숨"
                        : b.OthersWalls > 1 ? $"부술 남의 벽이 {b.OthersWalls}칸(한 칸만 부수고 다시 막음)"
                        : !b.OthersCanClose ? "다시 놓을 같은 블록을 가질 수 없음(가방에 없고 들어갈 자리도 없음)"
                        : _othersOn ? "앞서 부순 남의 벽을 아직 다시 막지 않음" : null;
                    if (no != null) { if (pick.OthersNoWhy == "") pick.OthersNoWhy = no; continue; }
                    var bt = ParseTile(b.OthersAt);
                    if (!bt.HasValue || _othersDone.Contains(bt.Value)) { if (pick.OthersNoWhy == "") pick.OthersNoWhy = "이 단계에서 이미 지나고 다시 막은 남의 벽"; continue; }
                    _othersOn = true; _othersOpened = false; _othersTile = bt.Value; _othersObj = b.OthersObj; _othersPastAt = -1f;
                    return Take(i, "M-남의벽지나다시막음", $"{sw}: 목적지 {(f.DestLabel != "" ? f.DestLabel : "")}(으)로 가는 길이 남이 지은 벽 {b.OthersAt} 한 칸 너머뿐({(b.OthersRoundLong > 0 ? $"그 벽을 피하는 길은 {b.OthersRoundLong}칸으로 너무 멂" : "그 벽을 피하는 길 없음")}) — 부수고 지나간 뒤 같은 블록을 다시 놓음{(b.DestSteps >= 0 ? $", 아는 길 {b.DestSteps}칸" : "")}" + destNote, CatDest, "others-way");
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
            foreach (var r in rows) if ((r.Kind == "explore" || r.Kind == "travel_turn") && !r.Entrance && r.ExitMark == AIExploreJudge.ExitNew && Usable(r) && !(dest && DriftAway(r, f, P))) walkNew = true;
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
                _commitSide = -1; _commitHasT = false; _commitBlind = false;
                return kept;
            }
        }
        // ---- 2-1 · 2-2 · M-가본출구: the exploration rules shared with the gather script, under the move area's names, with
        // M-포기한땅뿐 on. No cell pulls an exploration step (its goal carries no place: 설계 8-4 4)
        pick.Notes = noRetreat + noFood;
        // 커밋 5 (2-1의 5): a goto / home / grave step explores toward its destination (its straight line in the walk-new score)
        // 사용자 결정 2026-11-15 (MoveRunParams.DriftTiles): a dest step's exploration rows past the fence are not picked
        Func<MoveRow, bool> exUsable = Usable;
        if (dest && P.DriftTiles > 0f && f.HasDest)
        {
            int fenced = 0; foreach (var r in rows) if (Usable(r) && DriftAway(r, f, P)) fenced++;
            if (fenced > 0)
            {
                exUsable = r => Usable(r) && !DriftAway(r, f, P);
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
        foreach (var r in rows) if (Excluded(r.ExKey, now) && _excl[r.ExKey].until - now <= P.FailExcludeSeconds && (r.ExitMark == AIExploreJudge.ExitNew || r.DigMark != 0)) resting++;
        // 검수 1 K2: a known way to the destination only left out for a while (a failure, a self-recovery step, a deferral)
        // comes back by itself — waited for, not said upward as 'no known way'
        string destRest = "";
        if (dest)
            foreach (var r in rows)
                if (r is MoveRunRow dr && dr.Dest && Excluded(r.ExKey, now)) { resting++; if (destRest == "") destRest = $"'{r.ExKey}'({_excl[r.ExKey].why}, {_excl[r.ExKey].until - now:F0}초 남음)"; }
        pick.DestRest = destRest;
        pick.Nothing = resting == 0 && !travelRuns && !f.BlindPending && !MoveBlindRules.RoundWait(f.BlindRoundFor);   // (호스트문채집 검수 2 N2: nor while the round of the blind ends runs, up to RoundWaitSeconds) 검수 4 K2: while a travel runs there are no start rows to judge by — nothing is said upward from this look (못 본 곳 파기: nor while the build's search for its digs runs)
        string wwhy = (dest ? sw + ":" + destNote + (resting == 0 ? " 목적지까지 아는 길이 없고" : "") : "") + (resting == 0 ? (dest ? "" : "탐험:") + " 걸어서도 파서도 갈 새 곳이 없고 가 본 출구도 다 다녀옴(위쪽에 사실로 알림)"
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
        if (dropped && stop >= 0) return Take(stop, "M-탐색멈춤", wwhy + " — 가던 출구를 뺐으니 도는 탐색을 멈추고 선 자리에서 다시 고름", null, "");
        if (cont >= 0) return Take(cont, "M-하던일유지", wwhy + " — 하던 일은 이어 감", null, "");
        // 2-3 0-1: a run that only stands (its asked exits are all left out, or it is halted with no way picked) is stopped,
        // so the next look is made from where the body stands
        // 실기 1 D3 (B1 #396 t=750.8, B2 #342 t=703.6; 검수 4 K2): nothing is said upward at the stop — the next look is made from
        // where the body stands, on the start rows, and says it then if there is still nothing
        // 실기 2 점검표 44: these stops make the chain said upward after StopChainSeconds (NoteStop). The stops of a let-go exit
        // above are self-recovery steps and run out by their own count (MaxSelfSteps)
        if (stop >= 0 && f.Standing) { ClearCommit(); pick.Nothing = false; NoteStop(now, P); return Take(stop, "M-탐색멈춤", wwhy.Replace("(위쪽에 사실로 알림)", "(멈춘 뒤 선 자리에서 다시 봄)") + " — 서서 기다리기만 하는 탐색을 멈춤", null, ""); }
        if (wait >= 0) return Take(wait, "M-기다림", wwhy, null, "");
        pick.Rule = "M-할일없음"; pick.Why = wwhy + stepNote; Count(pick.Rule);
        return pick;
    }
}

// The move rules as the frame's third area (설계 4-1). The brain's wiring (AIBrain.MoveScript.cs) calls MoveRunState.Decide
// directly; this is the same call through the frame's interface.
public sealed class MoveStepRules : IStepRules
{
    public static readonly MoveStepRules It = new MoveStepRules();
    MoveStepRules() { }
    // the switch (AITestSwitches.MoveScript, 실기 2 뒤 기본 켬): movescript.off wins, then movescript.on, else the default
    // (AITestSwitches.MoveScriptDefaultOn) — the form of AIDetonateRules.AutoOn
    public static bool SwitchOn(bool defaultOn, bool onFile, bool offFile) => !offFile && (onFile || defaultOn);
    // 이동 공용화 (2026-11-15, movecommon.on — AITestSwitches.MoveCommon, read by SwitchOn above with MoveCommonDefaultOn): the move
    // rules' walking fixes apply while they are in charge, or — with movescript and movecommon both on — while the gather script
    // is in charge (it moves the body; what to dig, when to stop, what next stay its own). The one predicate of AIBrain.MoveRulesWalk;
    // with movecommon off (or movescript off) it is moveInCharge, as before
    public static bool RulesWalk(bool moveInCharge, bool moveSwitch, bool commonSwitch, bool gatherInCharge) => moveInCharge || moveSwitch && commonSwitch && gatherInCharge;
    // the one wall someone else made that the move rules decided to break through (MoveRunState.OthersAllow) is theirs only: a walk
    // started while the gather script is in charge has none (its step has no 'break one and put the same block back'; the move
    // run's state may be a step's before)
    public static (int x, int y)? OthersAllowFor(bool moveInCharge, (int x, int y)? stateAllow) => moveInCharge ? stateAllow : null;
    // why a gather dig target got no way while the move rules walk for the gather script (AIBrain.MoveCommonDigWay → BuildContext.NoWay
    // by the dig key): openWay — the build's own plan (someone else's walls open) found one; othersOnWay — that plan breaks a wall
    // someone else made; closedWay — the plan with those walls closed found one. The closed search is asked only when
    // ClosedSearchWanted (no way open: none closed either; a way that breaks none: the same way closed). null: a way, offered
    // 이동기지벽 검수 1 중2: othersOnWay is "a wall the walk keeps closed is on the way" — someone else's wall or a base wall band cell
    // (AIBrain.MoveClosedAt); baseOnWay: a base wall is (then no way closed is NoWayBaseWall — not read upward: GatherNoWay reads
    // NoWayOthersWall only, and no new ask is made)
    public const string NoWayOthersWall = "othersWall", NoWayBlocked = "blocked", NoWayBaseWall = "baseWall";
    public static bool ClosedSearchWanted(bool openWay, bool othersOnWay) => openWay && othersOnWay;
    public static string NoWayWhy(bool openWay, bool othersOnWay, bool closedWay, bool baseOnWay = false) => !openWay ? NoWayBlocked : othersOnWay && !closedWay ? (baseOnWay ? NoWayBaseWall : NoWayOthersWall) : null;
    // 이동 공용화 검수 1 (M2): which way AIBrain.MoveCommonDigWay hands back — Open: the build's plan as it is (it breaks no wall
    // someone else made), Closed: the plan with those walls closed, None: no way (null, the target left out)
    public enum DigWay { Open, Closed, None }
    public static DigWay DigWayOf(bool openWay, bool othersOnWay, bool closedWay) => !openWay ? DigWay.None : !othersOnWay ? DigWay.Open : closedWay ? DigWay.Closed : DigWay.None;
    // a target's mark in a build: the first one kept (a second ask with the way already taken — null — does not turn othersWall into blocked)
    public static bool NoteFirst(IDictionary<string, string> marks, string key, string tag)
    {
        if (tag == null || marks == null || key == null || marks.ContainsKey(key)) return false;
        marks[key] = tag; return true;
    }
    // 검수 1 (M2, 막힘 감시 파 나가기): the build's group mark (BuildContext.NoWay[NoWayDigOut]) — every end asked was left out for a
    // wall someone else made and none was offered: the gather side says it upward ('남의 기지 안이라 나가지 않음')
    public const string NoWayDigOut = "digout";
    public static bool GroupAllOthers(int asked, int othersWall, int offered) => asked > 0 && offered == 0 && othersWall == asked;
    // 이동 문 고침 G15 (2026-11-16, investigate-gather.md 2절): the map verdict's dig (AIBrain JudgeDigs) under the same rule as
    // MoveScriptOthersWall (while the move rules walk) breaks no cell of another member's base perimeter plan — whatever the wall
    // is made of (a natural-looking dirt ring is the plan's wall). A cell of it: one of that plan's edge tiles (gaps, the door spot,
    // its placed walls) or a cell next to its inside that is not inside (the ring around the room; BasePlanMap.Near). The plans are
    // read as AIEdge.BasePlans gives them (read only); `me`'s own plan is left to the existing own-edge rule (AIEdge.OpensEdge)
    // a plan of `me` itself: its id as AIEdge.BasePlans names it (the live plan: the id; a saved one: the id + "(저장)")
    public static bool PlanOf(BasePlanMap p, string me) => !string.IsNullOrEmpty(me) && p.Who != null && (p.Who == me || p.Who.StartsWith(me + "(", StringComparison.Ordinal));
    public static bool OthersPlanWall(IList<BasePlanMap> plans, string me, int x, int y)
    {
        if (plans == null) return false;
        foreach (var p in plans)
            if (p != null && !p.Empty && !PlanOf(p, me) && (p.Edge.Contains((x, y)) || !p.Inside.Contains((x, y)) && p.Near(x, y))) return true;
        return false;
    }
    // standing in another member's base or next to its inside (BasePlanMap.Near)
    public static bool AtOthersPlan(IList<BasePlanMap> plans, string me, int x, int y)
    {
        if (plans == null) return false;
        foreach (var p in plans) if (p != null && !p.Empty && !PlanOf(p, me) && p.Near(x, y)) return true;
        return false;
    }
    // the verdict's way out is only past another member's perimeter: no dig with that filter, some dig without it, and the AI at that
    // base — the build's group mark NoWay[NoWayDigOut] (the watch's way-out form; the gather side's hand rules say it upward)
    // review-1 R1: and no way out on foot — no new ground on foot (Look.Walk.New) and no door the walk may pass (PassDoorTile: a team
    // door is a teammate's base's usual way out) on or by that base's perimeter reached on foot (doorOut, DoorOutOfOthersPlan)
    public static bool JudgeOthersNoWay(int digsWith, int digsWithout, bool atOthers, bool walkNew, bool doorOut) => digsWith == 0 && digsWithout > 0 && atOthers && !walkNew && !doorOut;
    // 이동 갇힘 파나감 (사용자 결정 2026-11-16 "기지에서 나갈 길이 벽뿐이면 파고 나가야지"; 11-15 결정 A의 '위쪽에 묻는다'를 바꿈): trapped
    // (JudgeOthersNoWay: no way out on foot) — the verdict offers the digs of the look without the perimeter filter (dig out), no mark;
    // not trapped — the filtered digs, as before
    // 이동 갇힘 파나감 검수 1 중1: trapped only while the walk stays in: it did not leave the judged window (Look.WalkComplete) and every
    // cell it reaches lies in or next to another member's base (BasePlanMap.Near) — a gap in the perimeter with seen ground past it, or
    // a walk on past the window, is a way out on foot: not trapped, the filters as before
    public static bool WalkStaysIn(IList<BasePlanMap> plans, string me, AIExploreJudge.Look look)
        => plans != null && look != null && look.WalkComplete && look.ReachedAll(c => InOthersBase(plans, me, c.X, c.Y));
    public static List<T> JudgeDigsOffered<T>(List<T> digsWith, List<T> digsWithout, bool trapped) => trapped && digsWithout != null ? digsWithout : digsWith;
    // … and the watch's way out (group NoWayDigOut) in the same build: trapped — an end past walls someone else made is offered as
    // planned (not left out, no group mark); not trapped, or another group — as before (MoveCommonDigWay)
    public static bool DigOutKeep(string group, bool trapped) => trapped && group == NoWayDigOut;
    // 이동 갇힘 파나감 2 (HEAD 2026-11-16, "기지는 다 공통, 내 벽·네 벽 없음"): the trapped look lets go of both of the move rules' filters —
    // another member's perimeter and the walls someone else made — so its own key (the explosive walls, the tool and the own edge stay)
    public static int JudgeKeyTrapped(int key) { unchecked { return key * 31 + 0x6A09E667; } }
    // a passable door (doors: tiles of a door present now that PassDoorTile accepts) on another member's perimeter (OthersPlanWall's
    // cells) that leads out: review-2 N1 — of two opposite sides of the door, one is reached on foot (reached: Look.WalkSteps >= 0) and
    // the other is not, is open ground (open: the look's cell walkable — not a wall, not unknown) and lies in no other member's base
    // (BasePlanMap.Near of none: not back into that base, not into a second closed one). A door onto dirt, or one into a base, is no
    // way out: the mark stays (the request upward goes)
    public static bool DoorOutOfOthersPlan(IList<BasePlanMap> plans, string me, IEnumerable<(int x, int y)> doors, Func<(int x, int y), bool> reached, Func<(int x, int y), bool> open)
    {
        if (plans == null || doors == null || reached == null || open == null) return false;
        foreach (var d in doors)
        {
            if (!OthersPlanWall(plans, me, d.x, d.y)) continue;
            foreach (var (ax, ay) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                (int x, int y) a = (d.x + ax, d.y + ay), b = (d.x - ax, d.y - ay);
                if (reached(a) && !reached(b) && open(b) && !InOthersBase(plans, me, b.x, b.y)) return true;
            }
        }
        return false;
    }
    static bool InOthersBase(IList<BasePlanMap> plans, string me, int x, int y)
    {
        foreach (var p in plans) if (p != null && !p.Empty && !PlanOf(p, me) && p.Near(x, y)) return true;
        return false;
    }
    // the verdict's last-result key (AIExploreJudge.Look.Digs keeps one result per key): with the filter the plans' snapshots are
    // part of what the cell hits depend on (a new snapshot when a plan changes, AIEdge.BasePlan.cs); the look without it has its own key
    public static int JudgeKeyOthers(int key, IList<BasePlanMap> plans, string me, bool withPlans)
    {
        unchecked
        {
            int h = key * 31 + (withPlans ? 0x2F6B3A1 : 0x51ED27);
            if (withPlans && plans != null) foreach (var p in plans) if (p != null && !PlanOf(p, me)) h = h * 31 + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(p);
            return h;
        }
    }
    // 검수 1 (M1): a closed way found / not found kept for the next ask — found: ageSeconds ≤ 5 and the body within 2 tiles of where
    // it was planned from (planCKeep: within max(2, the way's tiles / 10), PlanC's own rule — the gather dig ways, so a walk does
    // not plan them again every 2 tiles); none: ≤ 10 s and within max(6, an eighth of the distance). The move rules' round: planCKeep false, as before
    // (검수 2 L4: PlanC's tile rule only — PlanC keeps a way < 5 s, 2 s in a fight; the gather script is never in charge in a fight)
    public static bool RoundKept(bool found, float ageSeconds, int moved, int wayTiles, float dist, bool planCKeep)
        => found ? ageSeconds <= 5f && moved <= (planCKeep ? Math.Max(2, wayTiles / 10) : 2)
            : ageSeconds <= 10f && moved <= Math.Max(6, (int)(dist / 8f));
    // 이동 공용화 검수 2 (N1 · N2): where a gather dig way's closed way comes from when MoveCommonDigWay reads it — Build: the one the
    // build's own steps found (BuildContext.Rounds, read as it is: no keep rule, the build's own snapshot); Later: a build with a
    // batch and none found in its steps (a switch that turned on mid-build, a search that failed) — the target is put off to the
    // next build, not offered and not marked; Search: no batch (a build in one call, no preparation) — searched at once, as before
    public enum RoundFrom { Build, Later, Search }
    public static RoundFrom DigRoundFrom(bool batchBuild, bool haveBuildRound) => haveBuildRound ? RoundFrom.Build : batchBuild ? RoundFrom.Later : RoundFrom.Search;
    public string Area => "move";
    // 커밋 4: the exploration step; 커밋 5: goto · home · the grave (follow: 커밋 6)
    public bool Owns(GoalKind kind) => kind == GoalKind.Explore || MoveRunState.IsDest(kind);
    // 커밋 5 (설계 2-0 '파기 줄이 만들어지는 조건'): the build makes the map verdict's dig choices for a goto / home / grave step the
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

// 이동 공용화 검수 2 (N1 · N2): a build's closed ways, found in its own steps (AIBrain.MoveCommonWaySteps) and read by the same
// build as they are (AIBrain.MoveCommonDigWay). They leave the build only through MoveOut, called after the build's read set
// validated without Changed (AIBrain.Loop.cs, after ValidatePreparation); a build thrown away (Changed, cancelled) never calls
// it, so none of its values reaches the cache outside it (AIBrain._msRounds). One per BuildContext.
public sealed class BuildRounds<T>
{
    private readonly Dictionary<long, T> _found = new Dictionary<long, T>();
    public int Count => _found.Count;
    public void Put(long key, T value) => _found[key] = value;
    public bool TryRead(long key, out T value) => _found.TryGetValue(key, out value);
    // every value handed to keep once, then none left (a second call hands nothing)
    public int MoveOut(Action<long, T> keep)
    {
        int n = 0;
        foreach (var kv in _found) { keep(kv.Key, kv.Value); n++; }
        _found.Clear();
        return n;
    }
}

// 이동 공용화 검수 2 (N3): the watch's way out's group count of one build (BuildContext.DigOut, one per BuildContext — never shared
// by two characters' builds). Kept over a rebuild in the same BuildContext (the tool-short rebuild, the bag menu, the combat trim:
// the second pass does not ask an end left out, so the first pass's count keeps the mark). Note: true while every end asked so far
// was left out for a wall someone else made and none was offered (MoveStepRules.GroupAllOthers)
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

// 이동기지벽 검수 1 중3 (review-1.md): the trapped search (Core BasePlanMap.WallOut) reads every wall that is no base wall as breakable
// and every cell that is no wall as passable — the dig planner does not (a wall the tool is short for, an object, water). Kept as
// the gather side has it; the move side's safety net: a move walk that ends refused for the base walls (BaseClosedStop) while its
// start read the way out as "wallout" counts; After such ends in a row (any other end of a move walk starts over; out of every base:
// cleared) make the character held trapped for Seconds — its next judgments (the map verdict, the walk's closer) read "wallout" as
// trapped (AIBrain.MoveBaseStopHeld)
// 검수 2 중A (review-2.md): only a walk that tried to get OUT counts (getOut: the body within a base's reach at its start and the
// walk's target out of every base's reach) — a walk into another base refused for its band is no proof of being shut in; any other
// end of a move walk starts over. At After such ends the count is due a check (NeedsCheck): the caller plans once with every band
// closed to the last target out (AITunnel) — a way: Clear (not held); none: Confirm — held for Seconds
public sealed class BaseStopEscalation
{
    public const int After = 2;
    public const float Seconds = 120f;
    private readonly Dictionary<string, (int n, float at, bool confirmed)> _by = new Dictionary<string, (int n, float at, bool confirmed)>(StringComparer.Ordinal);
    // true when this end makes the count due its check (the caller's log line)
    public bool End(string who, bool baseStop, string wayOut, float now, bool getOut = true)
    {
        string k = who ?? "";
        if (!baseStop || wayOut != "wallout" || !getOut) { _by.Remove(k); return false; }
        int n = (_by.TryGetValue(k, out var e) && now - e.at <= Seconds ? e.n : 0) + 1;
        _by[k] = (n, now, false);
        return n == After;
    }
    public bool NeedsCheck(string who, float now) => _by.TryGetValue(who ?? "", out var e) && e.n >= After && !e.confirmed && now - e.at <= Seconds;
    public void Confirm(string who, float now) { if (_by.TryGetValue(who ?? "", out var e)) _by[who ?? ""] = (e.n, now, true); }
    public bool Held(string who, float now) => _by.TryGetValue(who ?? "", out var e) && e.n >= After && e.confirmed && now - e.at <= Seconds;
    public int Count(string who) => _by.TryGetValue(who ?? "", out var e) ? e.n : 0;
    public void Out(string who) => _by.Remove(who ?? "");
}

public sealed class GroupTally
{
    public int Asked, OthersWall, Offered;
    public bool Note(string tag, bool offered)
    {
        Asked++;
        if (tag == MoveStepRules.NoWayOthersWall) OthersWall++;
        if (offered) Offered++;
        return MoveStepRules.GroupAllOthers(Asked, OthersWall, Offered);
    }
}

// 이동 공용화 진단 한 줄 (HEAD 결정 2026-11-16, movecommon.on): what a gather build left out while the move rules walk for the
// gather script — its NoWay marks by dig key (othersWall / blocked counted apart; the watch's way-out group key NoWayDigOut is the
// yes / no 'digout', not a target), the targets put off (BuildContext.Later) and the build's frames. Said by AIBrain.MoveCommonNoWayLine
// only while AIBrain.MoveRulesGather (movecommon off or another area in charge: no line, nothing counted). The live plan's counts read it
// (work/2026-11/2026-11-15-이동공용화/live-plan.md 6절)
public static class MoveNoWayLine
{
    public const float MinSeconds = 1f;
    // the part compared between builds (the frames are not: they change every build)
    public static string Key(IReadOnlyDictionary<string, string> noWay, int later)
    {
        int others = 0, blocked = 0, bases = 0; bool digout = false;
        if (noWay != null)
            foreach (var kv in noWay)
            {
                if (kv.Key == MoveStepRules.NoWayDigOut) { digout = kv.Value == MoveStepRules.NoWayOthersWall; continue; }
                if (kv.Value == MoveStepRules.NoWayOthersWall) others++;
                else if (kv.Value == MoveStepRules.NoWayBlocked) blocked++;
                else if (kv.Value == MoveStepRules.NoWayBaseWall) bases++;   // 이동기지벽 검수 2: said only when there is one (the line as before otherwise)
            }
        return "others=" + others + " blocked=" + blocked + " later=" + later + " digout=" + (digout ? "yes" : "no") + (bases > 0 ? " base=" + bases : "");
    }
    public static string Line(string key, int frames) => "SCRIPT gather noway: " + key + " frames=" + frames + " area=gather";
}

// the diagnostic line's gate, per character: said when the counts differ from the last line said and at least MinSeconds after it
// (no flood: a gather build can end every few frames). A change within that second is said by the first build after it whose
// counts still differ; the first gather build of a character is always said
public sealed class NoWayLineGate
{
    private readonly Dictionary<string, (string key, float at)> _said = new Dictionary<string, (string key, float at)>(StringComparer.Ordinal);
    public bool Due(string id, string key, float now)
    {
        id = id ?? "";
        if (_said.TryGetValue(id, out var s) && (s.key == key || now - s.at < MoveNoWayLine.MinSeconds)) return false;
        _said[id] = (key, now);
        return true;
    }
}
