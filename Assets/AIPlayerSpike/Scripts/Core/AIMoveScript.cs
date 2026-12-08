// AIMoveScript — the move / exploration side of the step scripts (이동·탐험 스크립트 설계 2026-11-13, 3장 "채집에서 꺼내기";
// 커밋 2: 옮기기, Core only, no change of behaviour). Unity-free (core-tests GS, GSD, GHW, GWM).
//
// The gather script's "nothing to mine in view — look for new ground" rules read only the exits and digs the build offers
// and where the body is, so they are the same for every step that walks into unknown ground (gather, explore, goto, home,
// follow, the grave). They live here, one class above the gather script in each chain:
//   StepScriptParams ← MoveScriptParams ← GatherScriptParams
//   StepRow          ← MoveRow          ← GatherRow
//   StepFacts        ← MoveFacts        ← GatherFacts
//   StepPick         ← MovePick         ← GatherPick
//   StepScriptState  ← MoveScriptState  ← GatherScriptState
// What is here (MoveScriptState; the head-keep and the exits' score are its other part, Core/AIGatherHead.cs):
//   ExploreStep   R6c walk to new ground (the head, or the score) → R6d dig to new ground → R6e dig out → R6f a known exit
//   KnownExitDraw the draw among known exits (R6f, and the caller's "walk a known exit while waiting")
//   WanderWatch   the two wander watches: exits picked in turn within MoveTiles, one exit picked again and again in place
//   DeadEndExit   an exit that ends in a dead end (MoveRow.DeadEnd)
// The caller keeps what is its own and hands it in (ExploreAsk): which rows are usable, how a picked row is committed
// (Take), the first words of the reason, the cell that pulls the exploration (the gather script: the nearest remembered
// goal target). The rule names and words are the gather script's as they were (R6c … R6f): a gather line reads the same.
// 커밋 4 (탐험 규칙 + 배선): the move area's own rules are Core/AIMoveRun.cs (MoveRunState, MoveStepRules — the registry's third
// entry). Added here for them, off for the gather script (ExploreAsk's defaults): the rule names M-… (ExploreAsk.MoveNames),
// M-포기한땅뿐 (ExploreAsk.GivenUpOnly: MoveRow.ToRooms against the room stood in before — NoteRoom / PrevRoom), and the one
// place an exit pick is recorded (NoteExitPick: the gather script's Take calls it too).
using System;
using System.Collections.Generic;

// The numbers of looking for new ground (as they were in GatherScriptParams, the same values).
public class MoveScriptParams : StepScriptParams
{
    // 실기 1 (B3: one exit picked 38 times in 19 s, 1-3 tiles each way): the same exit RepeatPicks times while the body
    // stays within RepeatTiles is left out at once (no StallSeconds wait)
    public int RepeatPicks = 3; public float RepeatTiles = 4f;
    // 실기 2 (B3: two exits picked in turn 65 times in 71 s, three exits 261 s; steps 0): LoopPicks exit picks within
    // LoopWindowSeconds that are at most LoopExits different exits, the body inside MoveTiles — a wander: those exits are
    // left out for LoopExcludeSeconds (digging next, then upward). A dead-end exit is left out as long at once.
    // 실기 3 (B3: the four exits (-45,123) (-45,124) (-46,123) (-46,124) of small spaces side by side picked in turn every
    // 0.4 s, 134 times in 61 s — more than LoopExits, so never a wander): more exits are a wander too when the picks went
    // back to them — at least as many picks of an exit already picked (with another exit picked in between) as exits
    public float LoopWindowSeconds = 20f, LoopExcludeSeconds = WayMemoryParams.Default.ThingSeconds; public int LoopPicks = 6, LoopExits = 3;
    public float StallSeconds = 30f;               // no progress (the area says what progress is) for this long
    public float MoveTiles = 12f;                  // = AINoProgress.BoxTiles
    public int KnownExitTries = 3;                 // walks back into known ground without anything new
    public float GlobalStallSeconds = 150f;        // no progress for this long, whatever was tried: self-recovery counts as used up (5 x StallSeconds: the three steps come first)
    // 갈래 유지 2026-11-12 (사용자 플레이 3, Grok t=537~541: two exits of two spaces side by side picked in turn every 0.5-1 s;
    // Core/AIGatherHead.cs): a walk-new pick sets a head (its new ground); the next exits go the shortest way to it until it is
    // reached (HeadArriveTiles), no exit leads to it any more (HeadMatchTiles), it failed, or HeadMaxSeconds passed (those two
    // give it up for HeadDropSeconds). HeadKeep false: the shortest way to any new ground at each look, as before.
    public bool HeadKeep = true;
    public float HeadArriveTiles = 3f, HeadMatchTiles = 8f, HeadMaxSeconds = 60f, HeadDropSeconds = WayMemoryParams.Default.HeadLostSeconds;
    // 실기 10판 B3 (2026-11-13, seg-on-gs1-b3-try2.log 1120.6~1128.7: spaces 164 ↔ 500 crossed 18 times in 6 s): an exit is on
    // the way to a held head only when its gate's way there without coming back through the space it is offered for
    // (MoveRow.ToHeadOut) is at most HeadDetourTiles longer than the body's own way (MoveFacts.HeadWalk). With no usable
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
    // cos(to the last head's direction) − ResTiles × cos(to the cell that pulls: ExploreAsk.Hint — the gather script's nearest
    // remembered goal target; the name is kept) + BackTiles for the exit picked two picks ago (within BackSeconds) +
    // GiveUpTiles near a head given up
    public float VisitTiles = 8f, DirTiles = 10f, ResTiles = 15f, BackTiles = 20f, BackSeconds = 20f, GiveUpTiles = 1000f;   // BackSeconds: at most LoopWindowSeconds (the pick record)
}

// The row fields of a walking exit and of a dig the map verdict offers (as they were in GatherRow).
public class MoveRow : StepRow
{
    public bool Progress, DigOut;
    public int ExitMark, DigMark;      // AIExploreJudge.ExitNew / ExitKnown, DigNew / DigOut (0: not such a choice)
    public bool DeadEnd;               // a walking exit that ends in a dead end by the map's shape with no record (the record is the failure memory's)
    public bool Entrance;              // a walking exit that is the way the run came in (never "new ground": going through it turns the run round)
    public int Path;                   // a walking exit to new ground: steps from here to that ground through it
    // 갈래 유지 2026-11-12 — a walking exit (explore / travel_turn): X, Y its gate (the gather script's targets: their place);
    // HasFrontier / FX, FY the new ground its verdict found through it (AIExploreJudge.ExitVerdict.Cell); GateSteps the
    // body's steps to the gate (-1: Dist is used); ToHead the gate's steps to the script's head (-1: not measured, the
    // straight line is used); Visits how many times the run went through it (its own record "N번 감"; -1 unknown)
    public float X, Y;
    public float FX, FY; public bool HasFrontier;
    public int GateSteps = -1, ToHead = -1, Visits = -1;
    // 실기 10판 B3: the gate's steps to the head without coming back through the space the exit is offered for (a corridor
    // way: over the body's cell) — the way the exit's own verdict walks. -1 not measured (on the way as before), -2 no such
    // way (the gate reaches the head only back through that space: it is not on the way)
    public int ToHeadOut = -1;
    // 커밋 4 (설계 2-1 M-포기한땅뿐): the ids (AITravel.AreaId) of the rooms this walking exit leads into — a contact exit: the
    // room beside; a corridor exit: every room its corridor touches but the one it is offered for. null: not known (a
    // corridor way). Read only with ExploreAsk.GivenUpOnly (the move area)
    public int[] ToRooms;
    // the exit's mouth cells and the way out at each (AICandidate.exploreMouth; null: its gate, the way not known) — the failure
    // memory is asked with them (the move rules)
    public (int x, int y, int dir)[] Mouth;

    public void ReadExit(AIExploreJudge.Look look, AIExploreJudge.ExitVerdict verdict, AITravelRules.Cell gate,
        AITravelRules.Cell here, AIAreaRules.Area space, MoveScriptState state, ref int headWalk)
    {
        GateSteps = look.WalkSteps(gate);
        if (GateSteps < 0) GateSteps = Math.Abs(gate.X - here.X) + Math.Abs(gate.Y - here.Y);
        ExitMark = verdict.Judged && verdict.New ? AIExploreJudge.ExitNew : AIExploreJudge.ExitKnown;
        Path = GateSteps + verdict.Steps;
        X = gate.X; Y = gate.Y;
        if (verdict.Judged && verdict.New) { FX = verdict.Cell.X; FY = verdict.Cell.Y; HasFrontier = true; }
        if (!state.HeadOn) return;

        var head = new AITravelRules.Cell((int)Math.Round(state.HeadX), (int)Math.Round(state.HeadY));
        ToHead = look.StepsBetween(gate, head);
        if (headWalk == -2) headWalk = look.WalkSteps(head);
        int outside = space == null ? look.StepsBetween(gate, head, cell => cell.Equals(here))
            : space.Contains(head) ? ToHead : look.StepsBetween(gate, head, cell => space.Contains(cell));
        ToHeadOut = outside >= 0 ? outside : ToHead >= 0 ? -2 : -1;
    }
}

public class MoveFacts : StepFacts
{
    public int SeenCells = -1;
    public bool WatchStalled, WatchTravelLike;
    public int HeadWalk = -1;          // 실기 10판 B3: the body's steps on foot to the held head (-1: no head, or not reached on foot)
    public AIWayMemory Way;            // the member's failure memory (null: the state's own)
    public IWayNow WayNow;             // what the member knows for it (the map, the body, the window; null: nothing known) — asked at Now
    public Func<int, int, int> RoomAt; // the space a cell lies in (AITravel.AreaId; null or 0: not known)
    public bool Partial;               // the row list was built only in part this frame (the fled places' gate keeps its last value)
}

public class MovePick : StepPick
{
    // what this look had (for the request upward and the tests)
    public int NKnown; public bool WalkNew, DigNew; public string Notes = "";
    // the rows the failure memory left out at this look (their key, the record, the seconds left: +∞ until its ground changes)
    public readonly List<(string key, WayFail rec, float left)> MemSkips = new List<(string, WayFail, float)>();
}

// What the caller of ExploreStep hands in (설계 3-3 "계약의 호출 꼴"): "nothing to do in view — look for new ground".
public sealed class ExploreAsk
{
    public (float x, float y)? Hint;          // the cell that pulls the exploration (the gather script: the nearest remembered goal target; null: none)
    public string Words = "";                 // the first words of the reason (the gather script: "캘 대상이 없어" / "대상이 잇달아 실패해 N초 쉬는 동안")
    public bool Asks;                         // this build has an exit question to answer (travel_turn rows): only those are exits then
    public Func<MoveRow, bool> Usable;        // the caller's "may be picked" (the gather script: not left out, not the row that runs, the explosive-wall condition)
    public Func<int, string, string, string, string, MovePick> Take;   // the caller's commit of a picked row (row, rule, why, category, tier)
    // (검수 2 고치면 좋음 3) Take records an exit pick with MoveScriptState.NoteExitPick: the wander watches and the score's
    // 'exit picked before the last' read that record
    // 커밋 4 — the move area's own; the gather script leaves both false (its lines and picks are as they were)
    public bool MoveNames;                    // the rules are named M-걸어서새곳, M-갈래유지, M-파서새곳, M-파서나감, M-가본출구 instead of R6c … R6f
    public bool GivenUpOnly;                  // M-포기한땅뿐: an exit that only leads back into the room stood in before, to ground given up, is not walked
    // 이동탐험 커밋 5 (설계 2-1의 5): the destination of a goto / home / grave step — the walk-new score adds the straight line
    // from the exit's new ground to it. null: none (the gather script, the exploration step: the score as before)
    public (float x, float y)? Dest;
}

// What NewGroundNear tells (커밋 2b, 채집 손 규칙 설계 A1): the nearest new ground on foot, or none.
public struct NewGround
{
    public bool Found;                 // false: no new ground on foot (every other field is its default then; Row -1)
    public bool Running;               // it is the exploration that runs now (the script took it and it still runs): Row is -1
    public int Row;                    // the row of the exit (-1: none, or Running)
    public float GateSteps;            // the body's steps to the exit's gate (MoveRow.GateSteps, Dist when not measured). Running: what is
                                       // left to the gate — the straight line body → gate, 0 from the moment the body was within NewGroundPassTiles of it
    public int Path;                   // the exit's steps to its new ground (MoveRow.Path; Running: as it was when taken)
    public float GateX, GateY;         // the gate (Running after a dig to new ground: the dig's cell)
    public bool HasCell; public float FX, FY;   // the new ground's cell (the verdict's; HasCell false: the row had none)
    public float CellLine;             // the straight line body → new ground's cell (-1 without a cell) — for the record only
    public int GateMan;                // |dx| + |dy| body → gate, rounded — for the record only
}

// The seed, the interrupts' state, what was picked, the failure memory, the clocks and the counts are the frame's
// (StepScriptState, Core/AIStepScript.cs); what follows is looking for new ground. The head is in Core/AIGatherHead.cs.
public abstract partial class MoveScriptState : StepScriptState
{
    public const string CatExplore = "explore";
    public bool PreferDig;             // digging is looked at before walking (the caller's self-recovery and the wander watch set it)
    public int KnownExitPicks;
    // the exit picked again and again in place, and the exit picks of the last LoopWindowSeconds — written by the caller's
    // Take, read by WanderWatch and the score
    protected string _repKey = ""; protected int _repN; protected float _repX, _repY;
    protected readonly List<(float t, string k, float x, float y)> _loop = new List<(float, string, float, float)>();

    // 커밋 2b (A1): the exploration to new ground the script took last through ExploreStep (R6c walking, R6d digging) — its
    // leave-out key, gate (a dig: its cell), new ground, steps as they were; Passed: the body was within NewGroundPassTiles
    // of the gate since. Private: no rule here reads it — only NewGroundNear does.
    struct RunNote { public string Key; public float GX, GY, FX, FY; public bool HasCell, Passed; public float GateSteps; public int Path; }
    RunNote _run;
    public const float NewGroundPassTiles = 1.5f;

    protected MoveScriptState(uint seed) : base(seed) { }

    // ---- the failure memory: the member's (the facts' Way, kept from the last look for the ends between looks), else the
    // state's own; what is known asked at the given time (one clock: the look's); the space of a cell; this look's answers by row
    // key; the activity this state notes as (the move rules: the exploration or a destination step; the gather script: its own)
    AIWayMemory _way; protected IWayNow _wayNow = WayNowNone.It; protected Func<int, int, int> _roomAt;
    public AIWayMemory Way { get => _way ?? (_way = new AIWayMemory()); set { if (value != null) _way = value; } }
    protected IWayNow NowAt(float now) => new WayNowAt(_wayNow, now);
    protected long Unix(float now) => _wayNow.Unix;
    protected readonly Dictionary<string, WayVerdict> _wayAsked = new Dictionary<string, WayVerdict>(StringComparer.Ordinal);
    protected int _actNow = WayNotes.ActExplore;
    protected WayFail NoteWay(in WayPlace at, WayReason why, string sub, WayEvidence ev, string words, float now)
        => at.Some ? Way.Note(at, why, sub, ev ?? new WayEvidence(), _actNow, words, now, Unix(now)) : null;
    // a look's memory: the facts' (kept for the ends between looks), what is known now, the space of a cell; no answer yet
    protected void WayLook(MoveFacts f) { if (f.Way != null) _way = f.Way; _wayNow = f.WayNow ?? WayNowNone.It; _roomAt = f.RoomAt; _wayAsked.Clear(); }
    // '잠시 뺀 것': the leave-out table's (why, seconds left) and then the rows the failure memory left out at this look (why, seconds
    // left — or until its ground changes), max in all
    protected string LeftOutText(float now, MovePick pick, int max = 4) => LeftOutText(now, pick, out _, max);
    // … and how many items it says (shown)
    protected string LeftOutText(float now, MovePick pick, out int shown, int max = 4)
    {
        var l = new List<string>(); int n = Math.Min(ExcludedCount(now), max);
        string ex = ExcludedText(now, max); if (ex != "") l.Add(ex);
        foreach (var s in pick.MemSkips) { if (n >= max) break; l.Add(WayNotes.LeftOut(s.key, s.rec, s.left)); n++; }
        shown = n;
        return string.Join(", ", l);
    }

    protected static float Tiles(float ax, float ay, float bx, float by) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));

    // a walking exit that ends in a dead end (MoveRow.DeadEnd; the caller leaves it out for LoopExcludeSeconds in its own
    // loop over the rows: 설계 3-1, the line stays where it was)
    protected static bool DeadEndExit(MoveRow r) => r.DeadEnd && (r.Kind == "explore" || r.Kind == "travel_turn");

    // The two wander watches of a look, before anything is picked. Returns what they did as the notes for the pick's reason
    // ("" nothing): exits picked in turn — left out, digging first; one exit again and again in place — left out.
    protected string WanderWatch(float now, MoveScriptParams P)
    {
        string note = "";
        _loop.RemoveAll(e => now - e.t > P.LoopWindowSeconds);
        if (_loop.Count >= P.LoopPicks)
        {
            var keys = new List<string>(); float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            int back = 0; string prev = null;   // 실기 3: picks that went back to an exit already picked, another exit between
            foreach (var e in _loop) { if (!keys.Contains(e.k)) keys.Add(e.k); else if (e.k != prev) back++; prev = e.k; x0 = Math.Min(x0, e.x); x1 = Math.Max(x1, e.x); y0 = Math.Min(y0, e.y); y1 = Math.Max(y1, e.y); }
            if ((keys.Count <= P.LoopExits || back >= keys.Count) && Math.Max(x1 - x0, y1 - y0) <= P.MoveTiles)
            {
                StallSteps++; LastStepAt = now; PreferDig = true; WastedSeconds += now - _loop[0].t;
                note += $" [자체 복구 {StallSteps}단계: 출구 {keys.Count}곳({string.Join(", ", keys)})을 {now - _loop[0].t:F0}초 동안 {_loop.Count}번 번갈아 골랐는데{(keys.Count > P.LoopExits ? $"(다시 돌아와 고른 것 {back}번)" : "")} {P.MoveTiles:F0}칸 안을 맴돎 — {P.LoopExcludeSeconds:F0}초 빼고 파기를 먼저 봄]";
                foreach (var k in keys) Exclude(k, now + P.LoopExcludeSeconds, "맴돌기");
                if (keys.Contains(CommitKey)) ClearCommit();
                _loop.Clear(); _repKey = ""; _repN = 0;
            }
        }
        if (_repN >= P.RepeatPicks && _repKey != "")
        {
            StallSteps++; LastStepAt = now;
            note += $" [자체 복구 {StallSteps}단계: 같은 출구 '{_repKey}'을(를) {_repN}번 잇달아 골랐는데 {P.RepeatTiles:F0}칸 안에 머묾 — {P.StallExcludeSeconds:F0}초 뺌]";
            Exclude(_repKey, now + P.StallExcludeSeconds, "같은 출구를 되풀이");
            if (_repKey == CommitKey) ClearCommit();
            _repKey = ""; _repN = 0;
        }
        return note;
    }

    // ---- R6c~f looking for new ground: walk to new ground (the head's way, or the lowest score) → dig to new ground → dig
    // out to known ground → a known exit (KnownExitTries times). Returns the caller's pick of the row taken (ask.Take), or
    // null when none of the four took a row. known: the usable known exits of this look (the way in only when there is no
    // other) — the caller's "walk a known exit while waiting" draws among them (KnownExitDraw).
    // pick: the caller's pick of this look; NKnown / WalkNew / DigNew are filled here whether a row is taken or not.
    protected MovePick ExploreStep<TRow>(IList<TRow> rows, MoveFacts f, MoveScriptParams P, ExploreAsk ask, MovePick pick, out List<int> known) where TRow : MoveRow
    {
        int walkNew = -1, digNew = -1, digOut = -1, entrance = -1; known = new List<int>(); var walkCands = new List<int>(); _backOnly = false;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (!ask.Usable(r)) continue;
            if (r.Kind == "explore" || r.Kind == "travel_turn")
            {
                if (ask.Asks && r.Kind != "travel_turn") continue;
                // 실기 1 (B3): the way the run came in is never "new ground" (the look from its gate walks on into the space
                // ahead, so it read new and nearest) — it is only the last known exit, when there is no other
                if (r.Entrance) { if (entrance < 0) entrance = i; }
                else if (r.ExitMark == AIExploreJudge.ExitNew) walkCands.Add(i);   // the shortest way to new ground, or the head's way (WalkNewPick)
                else known.Add(i);
            }
            else if (r.Kind == "dig" && r.DigMark == AIExploreJudge.DigNew) { if (digNew < 0) digNew = i; }
            else if (r.Kind == "dig" && (r.DigMark == AIExploreJudge.DigOut || r.DigOut)) { if (digOut < 0) digOut = i; }
        }
        // 실기 1 D3 (B1 #277 t=570.4: the restart (-62,63) back into room 600 was caught, and the other walks to new ground of
        // the same look — (-64,61) (-61,59) (-60,60) — were never looked at: 'no walk to new ground' went upward and the next
        // look took (-64,61)): the next walk to new ground that is not caught is walked (the score as before, without it).
        // 검수 review-fix1 D3 (가) (core-tests MVL1 R1): the walks caught by M-포기한땅뿐 are left out of the one pick before it is
        // made — WalkNewPick sets, moves and lets go the head, so a pick of the caught walk then a second pick of the others let
        // go a held head in the same look (the head moved onto the caught walk's ground) and lost the note of the head let go before
        var caught = new List<int>();
        if (ask.GivenUpOnly)
        {
            foreach (int i in walkCands) if (BackToGivenUp(rows[i], f.Now, P, out _)) caught.Add(i);
            if (caught.Count == walkCands.Count) caught.Clear(); else walkCands.RemoveAll(i => caught.Contains(i));
        }
        walkNew = WalkNewPick(rows, walkCands, f, P, ask.Hint, ask.Dest, out string walkRule, out string walkWhy);   // 갈래 유지 (Core/AIGatherHead.cs)
        // 커밋 4 M-포기한땅뿐 (the move area only): the exit the score took only leads back into the room stood in before, to
        // ground given up — not walked: digging and the known exits are looked at, and with none of them it is left out
        // until that ground's give-up ends (one release time: 설계 3-5) and the caller stands
        int back = -1; float backUntil = 0f; string backNote = "";
        if (ask.GivenUpOnly && walkNew >= 0 && BackToGivenUp(rows[walkNew], f.Now, P, out backUntil))
        {
            back = walkNew; walkNew = -1;
            backNote = $" [M-포기한땅뿐: 출구 '{rows[back].ExKey}'은(는) 직전에 머문 방({PrevRoom})으로 돌아가 포기한 땅({rows[back].FX:F0},{rows[back].FY:F0}) 쪽으로만 이어져 걷지 않음]";
            // every walk was caught, or this very pick gave the head's ground up (no head is held then, and every walk left lies
            // near ground given up): the shortest walk left that is not caught, without a second pick
            int next = -1;
            foreach (int i in walkCands) if (i != back && !BackToGivenUp(rows[i], f.Now, P, out _) && (next < 0 || rows[i].Path < rows[next].Path)) next = i;
            if (next >= 0)
            {
                walkNew = next; walkRule = "R6c-걸어서새곳";
                walkWhy = $"새 곳까지 {rows[next].Path}칸(남은 출구 가운데 가장 짧은 길) [출구 '{rows[back].ExKey}'은(는) 직전에 머문 방({PrevRoom})으로 돌아가 포기한 땅 쪽으로만 이어져 건너뜀]";
            }
        }
        else if (caught.Count > 0 && walkNew >= 0)
        {
            var names = new List<string>(); foreach (int i in caught) names.Add("'" + rows[i].ExKey + "'");
            backNote = $" [M-포기한땅뿐: 출구 {string.Join(", ", names)}은(는) 직전에 머문 방({PrevRoom})으로 돌아가 포기한 땅 쪽으로만 이어져 걷지 않음]";
            walkWhy += $" [출구 {string.Join(", ", names)}은(는) 직전에 머문 방({PrevRoom})으로 돌아가 포기한 땅 쪽으로만 이어져 건너뜀]";
        }
        // a known exit back into that room is not walked while another known exit is there (the same test for the way in, 설계 2-1)
        if (ask.GivenUpOnly && known.Exists(i => !LeadsBack(rows[i]))) known.RemoveAll(i => LeadsBack(rows[i]));
        // … nor a known exit that only leads into spaces where ground was given up (the move rules keep those spaces), while another is there
        if (ask.GivenUpOnly)
        {
            var gone = GivenUpRooms(f.Now);
            bool ToGivenUp(MoveRow r) => gone != null && gone.Count > 0 && r.ToRooms != null && r.ToRooms.Length > 0 && Array.TrueForAll(r.ToRooms, gone.Contains);
            if (known.Exists(i => !ToGivenUp(rows[i]))) known.RemoveAll(i => ToGivenUp(rows[i]));
        }
        if (known.Count == 0 && entrance >= 0) known.Add(entrance);
        pick.NKnown = known.Count; pick.WalkNew = walkNew >= 0; pick.DigNew = digNew >= 0;
        string rest = ask.Words;
        for (int pass = 0; pass < 2; pass++)
        {
            bool digFirst = PreferDig;
            if (pass == (digFirst ? 1 : 0) && walkNew >= 0) NoteRun(rows[walkNew]);
            if (pass == (digFirst ? 1 : 0) && walkNew >= 0) return ask.Take(walkNew, RuleName(ask, walkRule), rest + " 걸어서 갈 새 곳으로" + (walkWhy != "" ? " — " + walkWhy : ""), CatExplore, "walk-new");
            if (pass == (digFirst ? 0 : 1))
            {
                if (digNew >= 0) NoteRun(rows[digNew]);
                if (digNew >= 0) return ask.Take(digNew, RuleName(ask, "R6d-파서새곳"), rest + (digFirst ? " 걸어서는 맴돌아 벽을 파서 새 곳으로" : " 걸어서 갈 새 곳도 없어 벽을 파서 새 곳으로") + backNote, CatExplore, "dig-new");
                if (digOut >= 0 && (digFirst || walkNew < 0)) return ask.Take(digOut, RuleName(ask, "R6e-파서나감"), rest + " 새 곳이 없어 벽을 파서 이곳에서 나감" + backNote, CatExplore, "dig-out");
            }
        }
        if (known.Count > 0 && KnownExitPicks < P.KnownExitTries)
        {
            KnownExitPicks++;
            int k = KnownExitDraw(known, pick);
            return ask.Take(k, RuleName(ask, "R6f-가본출구"), rest + $" 새 곳이 안 보여 가 본 출구로({KnownExitPicks}/{P.KnownExitTries}번째)" + backNote, CatExplore, "known-exit");
        }
        if (back >= 0)
        {
            pick.Notes += $" 걸어서 갈 새 곳은 출구 '{rows[back].ExKey}' 하나인데 직전에 머문 방으로 돌아가 포기한 땅 쪽으로만 이어짐(M-포기한땅뿐: {(float.IsPositiveInfinity(backUntil) ? "땅이 바뀌면 다시 봄" : $"{backUntil - f.Now:F0}초 뒤 다시 봄")}), 파기·다른 출구 없음.";
            _backOnly = true;
        }
        return null;
    }

    // the gather script's rule names as they were; the move area's: M- and the same word (R6c-걸어서새곳 → M-걸어서새곳)
    static string RuleName(ExploreAsk ask, string name) => ask.MoveNames ? "M-" + name.Substring(name.IndexOf('-') + 1) : name;

    // ---- 커밋 4 M-포기한땅뿐 (설계 2-1): the room the body stood in before the one it stands in now. The wiring tells the room's
    // id at every look (0 on a corridor: nothing changes); kept in the state because a TravelSkill is made anew at every start
    int _room, _prevRoom; bool _backOnly;
    public int PrevRoom => _prevRoom;
    public int Room => _room;
    // this look's ExploreStep took no row because its only walk to new ground was M-포기한땅뿐 (the caller stands: no walk of a known exit while waiting)
    public bool BackOnly => _backOnly;
    // the spaces (AITravel.AreaId) where ground given up lies now (the failure memory's ground records with their space known)
    protected ICollection<int> GivenUpRooms(float now)
    {
        var set = new HashSet<int>();
        foreach (var r in Way.LiveWhere(w => w.Place.Kind == WayPlaceKind.Ground && w.Ev.PlaceRoom != 0 && (w.Reason == WayReason.HeadLost || w.Reason == WayReason.SideNone || w.Reason == WayReason.DarkEnd), NowAt(now)))
            set.Add(r.Ev.PlaceRoom);
        return set;
    }
    public void NoteRoom(int id) { if (id == 0 || id == _room) return; if (_room != 0) _prevRoom = _room; _room = id; }
    // the exit leads into the room stood in before: by its rooms when known; else (a corridor way) it is the exit picked
    // before the last one (the score's BackTiles key)
    protected bool LeadsBack(MoveRow r)
    {
        if (r.ToRooms != null && r.ToRooms.Length > 0) return _prevRoom != 0 && Array.IndexOf(r.ToRooms, _prevRoom) >= 0;
        return false;
    }
    protected bool BackToGivenUp(MoveRow r, float now, MoveScriptParams P, out float until)
    {
        until = 0f;
        if (!r.HasFrontier) return false;
        float left = GivenUpFor(r.FX, r.FY, now, P);
        if (left > 0f) until = now + left;
        if (until <= now) return false;
        if (r.ToRooms != null && r.ToRooms.Length > 0) return LeadsBack(r);
        // no rooms on the row: the latest exit picked that is not the last one, within BackSeconds (as the score's '방금 나온 출구')
        if (_loop.Count < 2) return false;
        string last = _loop[_loop.Count - 1].k;
        for (int j = _loop.Count - 2; j >= 0; j--)
            if (_loop[j].k != last) return now - _loop[j].t <= Math.Min(P.BackSeconds, P.LoopWindowSeconds) && _loop[j].k == r.ExKey;
        return false;
    }

    // ---- (검수 2 고치면 좋음 3) an exit pick's record, in one place: the picks of the last LoopWindowSeconds (WanderWatch, the
    // score's '방금 나온 출구') and the same exit again and again in place. explore false: another kind of choice was taken — the
    // run of one exit ends. The callers: the gather script's Take, the move area's Take
    protected void NoteExitPick(string exKey, float now, float x, float y, bool explore, MoveScriptParams P)
    {
        if (explore)
        {
            _loop.Add((now, exKey, x, y));
            if (exKey == _repKey && Math.Max(Math.Abs(x - _repX), Math.Abs(y - _repY)) <= P.RepeatTiles) _repN++;
            else { _repKey = exKey; _repN = 1; _repX = x; _repY = y; }
        }
        else { _repKey = ""; _repN = 0; }
    }

    void NoteRun(MoveRow r)
    {
        _run = new RunNote { Key = r.ExKey ?? "", GX = r.X, GY = r.Y, FX = r.FX, FY = r.FY, HasCell = r.HasFrontier, GateSteps = r.GateSteps >= 0 ? r.GateSteps : r.Dist, Path = r.Path };
    }

    // ---- 커밋 2b (채집 손 규칙 설계 A1): the nearest new ground on foot of this look — read only: no pick, no draw (Next01),
    // nothing of the head, the exit picks (_loop, _rep*), KnownExitPicks or the leave-outs changes. The one thing written is
    // the running exploration's own 'the body was at its gate' mark (it changes no pick: only this function reads it).
    // The exits are filtered as ExploreStep does: ask.Usable, only travel_turn rows when ask.Asks, not the way in, the
    // verdict 'new ground' (ExitMark == ExitNew) — and not one whose new ground is near a head given up (GaveUpNear).
    // The exploration that runs counts too (the caller's Usable leaves the running row out and a run offers no start row):
    // the walk / dig to new ground this state took last through ExploreStep, while it is still what is committed and what
    // runs (CommitCat explore, CommitKey its key, f.RunningKey == CommitRunKey). Its distance is what is left to its gate.
    // The nearest by GateSteps wins (the first of equals; a row before the running one). Digging to new ground is not asked
    // (only as the running exploration). ask.Hint / Words / Take are not used.
    protected NewGround NewGroundNear<TRow>(IList<TRow> rows, MoveFacts f, MoveScriptParams P, ExploreAsk ask) where TRow : MoveRow
    {
        var best = new NewGround { Row = -1, CellLine = -1f };
        float now = f.Now;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (!ask.Usable(r)) continue;
            if (r.Kind != "explore" && r.Kind != "travel_turn") continue;
            if (ask.Asks && r.Kind != "travel_turn") continue;
            if (r.Entrance || r.ExitMark != AIExploreJudge.ExitNew) continue;
            if (r.HasFrontier && GaveUpNear(r.FX, r.FY, now, P)) continue;
            float gs = r.GateSteps >= 0 ? r.GateSteps : r.Dist;
            if (best.Found && gs >= best.GateSteps) continue;
            best = new NewGround { Found = true, Row = i, GateSteps = gs, Path = r.Path, GateX = r.X, GateY = r.Y, HasCell = r.HasFrontier, FX = r.FX, FY = r.FY,
                CellLine = r.HasFrontier ? Tiles(f.X, f.Y, r.FX, r.FY) : -1f, GateMan = (int)Math.Round(Math.Abs(f.X - r.X) + Math.Abs(f.Y - r.Y)) };
        }
        bool runs = !string.IsNullOrEmpty(_run.Key) && CommitCat == CatExplore && CommitKey == _run.Key && !string.IsNullOrEmpty(f.RunningKey) && f.RunningKey == CommitRunKey;
        if (runs && !(_run.HasCell && GaveUpNear(_run.FX, _run.FY, now, P)))
        {
            float left = Tiles(f.X, f.Y, _run.GX, _run.GY);
            if (left <= NewGroundPassTiles) _run.Passed = true;
            if (_run.Passed) left = 0f;
            if (!best.Found || left < best.GateSteps)
                best = new NewGround { Found = true, Running = true, Row = -1, GateSteps = left, Path = _run.Path, GateX = _run.GX, GateY = _run.GY, HasCell = _run.HasCell, FX = _run.FX, FY = _run.FY,
                    CellLine = _run.HasCell ? Tiles(f.X, f.Y, _run.FX, _run.FY) : -1f, GateMan = (int)Math.Round(Math.Abs(f.X - _run.GX) + Math.Abs(f.Y - _run.GY)) };
        }
        return best;
    }

    // one of the known exits, drawn evenly with the state's own Next01 (no draw when there is one); the pick gets the draw's
    // number and how many there were
    protected int KnownExitDraw(List<int> known, MovePick pick)
    {
        int k = known[known.Count == 1 ? 0 : Math.Min(known.Count - 1, (int)(Next01() * known.Count))];
        if (known.Count > 1) pick.Draw = Draws;
        pick.Similar = known.Count;
        return k;
    }
}
