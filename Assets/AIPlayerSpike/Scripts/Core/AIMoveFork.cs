// AIMoveFork — the record lines of the move / exploration step's decision moments (이동·탐험 스크립트 설계 2026-11-13, 6장;
// 커밋 7). Unity-free (core-tests MVF). Material for a later Celeris simulation: at each decision moment the facts, every
// option (the ones not picked too) and the pick; 60 s later (or when the step changes: end=replan) what came of it.
//
//   MOVE-FORK id=<n> kind=<fold|digin|halt|known|blocked> step=<goal kind> picked=<option number|-|?> rule=<rule|model> by=<script|model>
//     cause=<…> req=#<decision> pick=[<kind> <key>] facts{hp=a/b hunger=n food=heal<n>/other<n> bagfree=n pick=a/b base=x,y
//     basedist=n since=<s> new60=<cells> room=<id>,<cells>,<visit> watch=y|n enemies=<n within 8>} options[1:<choice> <text>
//     cost{walk=,walls=,sec=} <extra> | 2:… ]
//   MOVE-FORK-OUT id=<n> kind=<k> after=<s> new=<cells> moved=<tiles> hpmin=<hp> downs=<n> end=<arrived|noway|halt:<why>|
//     replan|handoff|running|cut|none> again=<s to the next fork of this kind|->
//
// A value that cannot be had is '?'. The lines are written only while AIPlayers/movefork.on exists (AIBrain.MoveFork.cs),
// whether the move rules (the move script: on by default) or the decision model (movescript.off) pick: with the model, picked is the model's answer.
//
// The kinds (what is in the code now; 'blocked' — goto / home / the grave — came with 커밋 5 검수 1: its notes are at its block in Moments, before fold):
//   digin  a build with a map-verdict dig (exploreDig != 0); one line per dig target per DiginSeconds. Options: every
//          walking exit to new ground (not the way in) and every map-verdict dig, a dig with ratio = the nearest walk to
//          new ground ÷ (its way + its broken cells × 3) (설계 2-2's measure; '-' with no walk to new ground);
//          then (실기 1 D5) the build's "continue" of what runs, when it has one
//   fold   a reason to fold the exploration came up (the move rules said nothing / asked upward; nothing to walk to and
//          nothing to dig to; low health without healing food; hungry without food) — on the edge — and once every
//          FoldSeconds of the step. Options: go on exploring (the best way on) / dig / stay / say it and wait
//   halt   the running exploration halted (TravelSkill: a dead end, a fork, a loop, the dark edge …; once per halt).
//          Options: every 'restart' choice, each with its visits, its own record's dead end, the verdict;
//          then (실기 1 D5) every dig and the stop_action
//   known  only known exits are left: the build has walking exits and none leads to new ground (or the move rules took a
//          known exit / M-포기한땅뿐 held them back) and no dig to new ground — on the edge, in a new room, or once every
//          KnownSeconds while it lasts; not in a build that has a halt line. Options: every walking exit (verdict, visits,
//          dead end, way in, back into the room stood in before), the digs, stay, say it and wait;
//          then (실기 1 D5) the build's "continue" of what runs, when it has one.
//          A kind of its own (not part of fold): its choice is which known exit, with each exit's own facts, where fold
//          is four fixed ways; it comes before fold's 'known exits used up'; and again= then tells how soon it comes back
//          (the to-and-fro of two rooms) without the fold count mixed in.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

// One built choice as the fork lines read it (filled by the wiring from AICandidate and the same exit verdict the move
// rules use; -1 = not known)
public sealed class MoveForkRow
{
    public int Index;                  // the choice's place in the build (picked is found by it)
    public string Value = "", Kind = "", Key = "", Text = "";
    public int ExitMark, DigMark;      // AIExploreJudge.ExitNew / ExitKnown, DigNew / DigOut (0: not such a choice)
    public int Path = -1;              // a walking exit: steps to the new ground through it (ExitNew)
    public int GateSteps = -1;         // a walking exit: steps to its gate
    public bool Entrance, DeadEnd, DigOut; public int Visits = -1; public int[] ToRooms;
    public string ViaDoor = "";        // 이동탐험 커밋 5 호스트 문: a destination walk that opens a door someone else placed "(x,y)"
    public bool Dest, Detour;          // 이동탐험 커밋 5 검수 1: a walk to a goto / home / grave step's destination (a goal dig: dig:x,y / the edge way digedge:x,y), the edge way
    public string Last = "";           // 검수 7 (5): a walking exit's own record as AITravel.ExitFacts says it ("N번 감, 마지막: …"), never cut
    public bool Exit => Kind == "explore" || Kind == "travel_turn";
    public bool Restart => Key.StartsWith("travel:restart:", StringComparison.Ordinal);
    public bool WalkNew => Exit && ExitMark == AIExploreJudge.ExitNew && !Entrance;
    public bool JudgedDig => Kind == "dig" && DigMark != 0;
}

public sealed class MoveForkFacts
{
    public int Hp = -1, MaxHp = -1, Hunger = -1;
    public int FoodHeal = -1, FoodOther = -1;      // hunger foods in the bag that heal / that do not (AIFood.InBag; potions without hunger not counted)
    public int BagFree = -1;                        // empty main bag slots
    public int PickNow = -1, PickMax = -1;          // the mining tool's durability (the held one, else the most worn-out one)
    public bool BaseSet; public int BaseX, BaseY; public int BaseDist = -1;
    public float Since = -1f;                       // seconds since the step began (the goal's start)
    public int New60 = -1;                          // cells newly seen in the last 60 s (-1: not 60 s of samples yet)
    public int Room, RoomCells = -1, RoomVisit = -1;  // the room stood in (0: a corridor / not known), its cells, its visit count
    public int Watch = -1;                          // the no-progress watch says stalled: 1 / 0 (-1 not known)
    public int Enemies = -1;                        // enemies in view within EnemyTiles

    static string N(int v) => v < 0 ? "?" : v.ToString(CultureInfo.InvariantCulture);
    public string Text()
    {
        var sb = new StringBuilder("facts{");
        sb.Append("hp=").Append(Hp < 0 ? "?" : N(Hp) + "/" + N(MaxHp));
        sb.Append(" hunger=").Append(N(Hunger));
        sb.Append(" food=").Append(FoodHeal < 0 ? "?" : "heal" + N(FoodHeal) + "/other" + N(FoodOther));
        sb.Append(" bagfree=").Append(N(BagFree));
        sb.Append(" pick=").Append(PickMax <= 0 ? "?" : N(PickNow) + "/" + N(PickMax));
        sb.Append(" base=").Append(BaseSet ? BaseX.ToString(CultureInfo.InvariantCulture) + "," + BaseY.ToString(CultureInfo.InvariantCulture) : "?");
        sb.Append(" basedist=").Append(BaseSet ? N(BaseDist) : "?");
        sb.Append(" since=").Append(Since < 0f ? "?" : ((int)Since).ToString(CultureInfo.InvariantCulture));
        sb.Append(" new60=").Append(N(New60));
        sb.Append(" room=").Append(Room == 0 ? "0" : N(Room) + "," + N(RoomCells) + "," + N(RoomVisit));
        sb.Append(" watch=").Append(Watch < 0 ? "?" : Watch > 0 ? "y" : "n");
        sb.Append(" enemies=").Append(N(Enemies));
        return sb.Append('}').ToString();
    }
}

// What the wiring tells of this build besides its rows
public sealed class MoveForkLook
{
    public string Step = "explore";
    public float Now;
    public int ReqId;
    public bool TravelMoving;          // an exploration runs and walks (its builds have no exit rows)
    public bool OtherRunning;          // some other action runs (a dig, a mine …)
    public string HaltId = "", HaltWhy = "";   // the running exploration stands halted: which halt, why (MoveHalt name)
    public int Room, PrevRoom;
    public bool LowHpNoHeal, HungryNoFood;
    public bool DestStep, DestWalking;  // 이동탐험 커밋 5 검수 1: a goto / home / grave step; a walk to its destination runs
    // the move rules' own look when they picked this build (ByScript false: the decision model gets it)
    public bool ByScript; public string Rule = ""; public string Why = ""; public bool RulesNothing, RulesReplan;
}

// One decision moment: its line waits for the pick (the model's answer comes later), its result line for 60 s
public sealed class MoveFork
{
    public int Id; public string Kind = "", Cause = "";
    public float At; public int ReqId; public int GoalRev;
    public string Head = "";           // "MOVE-FORK id=… kind=… step=…"
    public string Body = "";           // "facts{…} options[…]"
    public readonly List<int> OptionRows = new List<int>();   // per option the build row (-1: none)
    public string FoldReport = "";     // fold: the option number for 'say it and wait'
    public bool Said;                  // the MOVE-FORK line was written
    public int Picked = -2;            // -2 not known yet, -1 not among the options, else the option number
    // the result
    public int Seen0 = -1; public float LastX, LastY; public bool HasPos; public double Moved; public int HpMin = int.MaxValue; public int Downs; public bool Down;
    public string PickKey = "";        // the picked choice's key (the action it starts is followed by it)
    public int SkillState = -1;        // the followed action: -1 none started, 0 running, 1 done, 2 failed, 3 cancelled
    public string SkillHalt = "";      // … it is an exploration that stands halted: why
    public bool CombatSeen;
    public float Again = -1f;
    // the lines as written (and what the scene events carry)
    public string Line = "", Rule = "", By = "", PickText = "", OutLine = "", End = "";
    public float After; public int NewCells = -1;
    public string PickedText => Picked == -2 ? "?" : Picked < 0 ? "-" : Picked.ToString(CultureInfo.InvariantCulture);
    // 검수 7 (2): the places this moment took, given back when its answer never comes (MoveForkLog.Restore)
    public readonly List<(string key, float prev, bool had)> DigPrev = new List<(string, float, bool)>();
    public string HaltSet, HaltPrev = "";
    public bool KnownSet; public float KnownAtPrev; public int KnownRoomPrev;
    public bool FoldSet, FoldEdge; public float FoldAtPrev;
    public bool BlockedSet; public float BlockedAtPrev; public string BlockedCausePrev;
}

public sealed class MoveForkLog
{
    public const float OutSeconds = 60f, DiginSeconds = 30f, FoldSeconds = 60f, KnownSeconds = 30f, EnemyTiles = 8f, SampleSeconds = 1f, BlockedSeconds = 30f;
    public const int TextChars = 120;
    int _next;
    readonly Dictionary<string, float> _digSaid = new Dictionary<string, float>(StringComparer.Ordinal);
    string _haltSaid = "";
    bool _foldCond, _knownCond; float _foldAt = -1f, _knownAt = -999f; int _knownRoom = -1; int _goalRev = int.MinValue;
    string _blockedCause; float _blockedAt = -999f;   // 커밋 5 검수 1: blocked
    readonly List<MoveFork> _open = new List<MoveFork>();
    readonly Queue<(float t, int seen)> _seen = new Queue<(float, int)>();
    float _lastSample = -999f;
    public IReadOnlyList<MoveFork> Open => _open;

    // ---- the moments of one build
    public List<MoveFork> Moments(IList<MoveForkRow> rows, MoveForkLook k, MoveForkFacts facts, int goalRev)
    {
        float now = k.Now;
        if (goalRev != _goalRev) { _goalRev = goalRev; _foldAt = now; _foldCond = false; _knownCond = false; _knownRoom = -1; _haltSaid = ""; _digSaid.Clear(); _blockedCause = null; _blockedAt = -999f; }
        var res = new List<MoveFork>();
        bool standing = !k.TravelMoving && !k.OtherRunning;
        bool anyExit = false, walkNew = false, digNew = false, anyDig = false;
        foreach (var r in rows) { if (r.Exit) anyExit = true; if (r.WalkNew) walkNew = true; if (r.JudgedDig) { anyDig = true; if (r.DigMark == AIExploreJudge.DigNew) digNew = true; } }

        // digin: a map-verdict dig in the build (picked or not), one line per dig target per DiginSeconds
        if (anyDig)
        {
            bool fresh = false;
            foreach (var r in rows) if (r.JudgedDig && (!_digSaid.TryGetValue(r.Key, out float t) || now - t >= DiginSeconds)) fresh = true;
            if (fresh)
            {
                var f = New("digin", "dig-offered", k, goalRev);
                foreach (var r in rows)
                    if (r.JudgedDig && !f.DigPrev.Exists(d => d.key == r.Key)) { bool had = _digSaid.TryGetValue(r.Key, out float prev); f.DigPrev.Add((r.Key, prev, had)); _digSaid[r.Key] = now; }
                int best = BestWalk(rows);
                foreach (var r in rows) if (r.WalkNew) Opt(f, r, Cost(r), ExitExtra(r, k));
                foreach (var r in rows) if (r.JudgedDig) Opt(f, r, Cost(r), DigExtra(r, best));
                int go = Find(rows, "continue"); if (go >= 0) Opt(f, rows[go], "", "");   // 실기 1 D5: going on with what runs is one of the ways (last: the numbers above stay)
                res.Add(Finish(f, facts));
            }
        }
        // halt: once per halt of the running exploration
        bool halted = !string.IsNullOrEmpty(k.HaltId);
        MoveFork haltFork = null;
        if (halted && k.HaltId != _haltSaid)
        {
            var f = haltFork = New("halt", "halt:" + (k.HaltWhy == "" ? "?" : k.HaltWhy), k, goalRev);
            f.HaltPrev = _haltSaid; f.HaltSet = k.HaltId;
            _haltSaid = k.HaltId;
            foreach (var r in rows) if (r.Exit && r.Restart) Opt(f, r, Cost(r), ExitExtra(r, k));
            // 실기 1 D5 (picked=- for a dig or a stop at a halt: B1 2+1, B2 4+1, C1 1, A2 2): the digs and the stop are ways of a halt too (after the restarts)
            int bw = BestWalk(rows);
            foreach (var r in rows) if (r.Kind == "dig") Opt(f, r, Cost(r), r.JudgedDig ? DigExtra(r, bw) : "");
            int stop = Find(rows, "stop_action"); if (stop >= 0) Opt(f, rows[stop], "", "");
            res.Add(Finish(f, facts));
        }
        // known: only known exits left (or the rules held the new ones back / took a known exit). 검수 7 (4): not in the build
        // that has the halt line — that line has the same exits; the known place is taken by it then (so the next builds of the
        // same halt follow the ordinary room / 30 s rule, not a fresh edge), and given back with it when its answer never comes
        bool rulesKnown = k.ByScript && (k.Rule == "M-가본출구" || k.Rule == "M-기다리며걸음" || (k.Why ?? "").Contains("포기한땅뿐"));
        bool known = standing && anyExit && !walkNew && !digNew || rulesKnown;
        bool knownDue = known && (!_knownCond || k.Room != _knownRoom || now - _knownAt >= KnownSeconds);
        if (knownDue && haltFork != null)
        {
            haltFork.KnownSet = true; haltFork.KnownAtPrev = _knownAt; haltFork.KnownRoomPrev = _knownRoom;
            _knownAt = now; _knownRoom = k.Room;
        }
        else if (knownDue)
        {
            var f = New("known", rulesKnown ? "rules:" + ((k.Why ?? "").Contains("포기한땅뿐") ? "M-포기한땅뿐" : k.Rule) : "no-new-exit", k, goalRev);
            f.KnownSet = true; f.KnownAtPrev = _knownAt; f.KnownRoomPrev = _knownRoom;
            _knownAt = now; _knownRoom = k.Room;
            foreach (var r in rows) if (r.Exit) Opt(f, r, Cost(r), ExitExtra(r, k));
            foreach (var r in rows) if (r.Kind == "dig") Opt(f, r, Cost(r), r.JudgedDig ? DigExtra(r, -1) : "");
            int stay = Stay(rows); if (stay >= 0) Opt(f, rows[stay], "", "");
            int ask = Find(rows, "request_plan"); if (ask >= 0) Opt(f, rows[ask], "", "");
            int go = Find(rows, "continue"); if (go >= 0) Opt(f, rows[go], "", "");   // 실기 1 D5: going on with what runs (last: the numbers above stay)
            res.Add(Finish(f, facts));
        }
        _knownCond = known;
        // blocked (이동탐험 커밋 5 검수 1, 설계 6장 · 2-5-1): a goto / home / grave step's way to its destination is a choice —
        // the edge way beside the way round, a way breaking more than BreakMaxWalls walls, or no way known (no walk to the
        // destination in the build and none runs). On the edge of a cause, and once every BlockedSeconds while it lasts.
        // Options: 1 뚫는 길 (the edge way / the way through the walls / the nearest-walled map-verdict dig) · 2 돌아가는 길 (the way
        // round, when the edge way is the other) · 3 목적지 쪽 탐험 (the shortest walk to new ground) · 4 알림 (request_plan)
        if (k.DestStep)
        {
            int walk = -1, edgeWay = -1;
            for (int i = 0; i < rows.Count; i++) if (rows[i].Dest) { if (rows[i].Detour) { if (edgeWay < 0) edgeWay = i; } else if (walk < 0) walk = i; }
            bool many = walk >= 0 && DigWalls(rows[walk]) > MoveRunParams.Default.BreakMaxWalls;
            int door = -1; for (int i = 0; i < rows.Count; i++) if (rows[i].Dest && rows[i].ViaDoor != "") { door = i; break; }   // 호스트 문
            string bc = edgeWay >= 0 ? "edge-way" : door >= 0 ? "door-way" : many ? "walls" : walk < 0 && !k.DestWalking ? "no-way" : null;
            bool bedge = bc != null && bc != _blockedCause;
            string prevCause = _blockedCause;
            _blockedCause = bc;
            if (bc != null && (bedge || now - _blockedAt >= BlockedSeconds))
            {
                var f = New("blocked", bedge ? bc : bc + ",30s", k, goalRev);
                f.BlockedSet = true; f.BlockedAtPrev = _blockedAt; f.BlockedCausePrev = prevCause;
                _blockedAt = now;
                int through = edgeWay >= 0 ? edgeWay : many ? walk : BestDigRow(rows);
                Cat(f, 1, "뚫는 길", rows, through, k);
                Cat(f, 2, "돌아가는 길", rows, edgeWay >= 0 ? walk : -1, k);
                Cat(f, 3, "목적지 쪽 탐험", rows, BestWalkRow(rows), k);
                Cat(f, 4, "알림", rows, Find(rows, "request_plan"), k);
                Cat(f, 5, "문으로", rows, door, k);   // 호스트 문 (사용자 결정 2026-11-15): through a door someone else placed (open, pass, close)
                f.FoldReport = "4";
                res.Add(Finish(f, facts));
            }
        }
        // fold: a reason to fold came up (on the edge), and once every FoldSeconds of the step
        string cause = k.ByScript && k.RulesNothing ? "rules:nothing" : k.ByScript && k.RulesReplan ? "rules:upward"
            : standing && !anyExit && !walkNew && !digNew && !anyDig && !rows_HasDigOut(rows) ? "nothing-to-go"
            : k.LowHpNoHeal ? "hp-no-heal" : k.HungryNoFood ? "hungry-no-food" : null;
        bool edge = cause != null && !_foldCond;
        _foldCond = cause != null;
        if (edge || now - _foldAt >= FoldSeconds)
        {
            var f = New("fold", edge ? cause : cause != null ? cause + ",60s" : "60s", k, goalRev);
            f.FoldSet = true; f.FoldEdge = edge; f.FoldAtPrev = _foldAt;
            _foldAt = now;
            int go = BestWalkRow(rows); if (go < 0) go = Find(rows, "continue"); if (go < 0) go = BestKnownRow(rows);
            int dig = BestDigRow(rows), stay = Stay(rows), ask = Find(rows, "request_plan");
            Cat(f, 1, "계속 탐험", rows, go, k);
            Cat(f, 2, "파기", rows, dig, k);
            Cat(f, 3, "제자리", rows, stay, k);
            Cat(f, 4, "알리고 대기", rows, ask, k);
            f.FoldReport = "4";
            res.Add(Finish(f, facts));
        }
        // a new fork of a kind tells the open ones of that kind how soon it came again
        foreach (var f in res) foreach (var o in _open) if (o.Kind == f.Kind && o.Again < 0f) o.Again = now - o.At;
        _open.AddRange(res);
        return res;
    }
    static bool rows_HasDigOut(IList<MoveForkRow> rows) { foreach (var r in rows) if (r.Kind == "dig" && r.DigOut) return true; return false; }

    MoveFork New(string kind, string cause, MoveForkLook k, int goalRev)
    {
        var f = new MoveFork { Id = ++_next, Kind = kind, Cause = cause, At = k.Now, ReqId = k.ReqId, GoalRev = goalRev };
        f.Head = $"MOVE-FORK id={f.Id} kind={kind} step={k.Step}";
        return f;
    }
    readonly StringBuilder _opts = new StringBuilder();
    void Opt(MoveFork f, MoveForkRow r, string cost, string extra)
    {
        f.OptionRows.Add(r.Index);
        if (_opts.Length > 0) _opts.Append(" | ");
        _opts.Append(f.OptionRows.Count).Append(':').Append(r.Value).Append(" [").Append(r.Kind).Append(' ').Append(Clean(r.Key)).Append("] ").Append(Clean(Cut(r.Text, TextChars)));
        if (cost != "") _opts.Append(' ').Append(cost);
        if (extra != "") _opts.Append(' ').Append(extra);
    }
    void Cat(MoveFork f, int n, string name, IList<MoveForkRow> rows, int row, MoveForkLook k)
    {
        f.OptionRows.Add(row < 0 ? -1 : rows[row].Index);
        if (_opts.Length > 0) _opts.Append(" | ");
        _opts.Append(n).Append(':').Append(name).Append(" — ");
        if (row < 0) { _opts.Append("(줄 없음)"); return; }
        var r = rows[row];
        _opts.Append(r.Value).Append(" [").Append(r.Kind).Append(' ').Append(Clean(r.Key)).Append("] ").Append(Clean(Cut(r.Text, TextChars)));
        string cost = Cost(r); if (cost != "") _opts.Append(' ').Append(cost);
        string extra = r.Exit ? ExitExtra(r, k) : r.JudgedDig ? DigExtra(r, BestWalk(rows)) : ""; if (extra != "") _opts.Append(' ').Append(extra);
    }
    MoveFork Finish(MoveFork f, MoveForkFacts facts)
    {
        f.Body = facts.Text() + " options[" + _opts + "]";
        _opts.Clear();
        return f;
    }

    // ---- the option values
    static readonly Regex WallsRx = new Regex(@"벽 (\d+)(칸|개)"), RootsRx = new Regex(@"큰 뿌리 (\d+)칸"), StepsRx = new Regex(@"여기서 (\d+)칸"), SecRx = new Regex(@"예상 약 (\d+)초"), WayRx = new Regex(@"경로 (\d+)칸");
    static int Num(Regex rx, string s) { var m = rx.Match(s ?? ""); return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : -1; }
    // a dig's way: steps / broken cells / seconds as its text says them (the map-verdict dig: "벽 N칸 … 여기서 N칸."; a planned
    // dig: "… 부술 벽 N개 … 예상 약 N초"); -1 when the text does not say it
    public static int DigWalls(MoveForkRow r) { int w = Num(WallsRx, r.Text), ro = Num(RootsRx, r.Text); return w < 0 && ro < 0 ? -1 : Math.Max(0, w) + Math.Max(0, ro); }
    public static int DigSteps(MoveForkRow r) => Num(StepsRx, r.Text);
    public static string Cost(MoveForkRow r)
    {
        if (r.Exit)
        {
            int walk = r.ExitMark == AIExploreJudge.ExitNew && r.Path >= 0 ? r.Path : r.GateSteps >= 0 ? r.GateSteps : Num(WayRx, r.Text);
            return $"cost{{walk={Q(walk)},walls=0,sec=?}}";
        }
        if (r.Kind == "dig") { int sec = Num(SecRx, r.Text); return $"cost{{walk={Q(DigSteps(r))},walls={Q(DigWalls(r))},sec={Q(sec)}}}"; }
        return "";
    }
    static string ExitExtra(MoveForkRow r, MoveForkLook k)
    {
        bool back = k.PrevRoom != 0 && r.ToRooms != null && Array.IndexOf(r.ToRooms, k.PrevRoom) >= 0;
        string verdict = r.ExitMark == AIExploreJudge.ExitNew ? "new" : r.ExitMark == AIExploreJudge.ExitKnown ? "known" : "-";
        return $"info{{verdict={verdict} visits={Q(r.Visits)} dead={(r.DeadEnd ? "y" : "n")} in={(r.Entrance ? "y" : "n")} back={(back ? "y" : "n")}{(string.IsNullOrEmpty(r.Last) ? "" : " last=" + Clean(r.Last))}}}";
    }
    // 설계 6장 digin: the nearest walk to new ground ÷ (the dig's way + its broken cells × 3)
    public static string Ratio(int bestWalk, MoveForkRow dig)
    {
        int steps = DigSteps(dig), walls = DigWalls(dig);
        if (bestWalk < 0 || steps < 0 || walls < 0) return "-";
        int den = steps + walls * 3;
        return den <= 0 ? "-" : ((float)bestWalk / den).ToString("F2", CultureInfo.InvariantCulture);
    }
    static string DigExtra(MoveForkRow r, int bestWalk) => $"info{{mark={(r.DigMark == AIExploreJudge.DigNew ? "new" : "out")} ratio={Ratio(bestWalk, r)}}}";
    static string Q(int v) => v < 0 ? "?" : v.ToString(CultureInfo.InvariantCulture);
    static string Cut(string s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length <= n ? s : s.Substring(0, n) + "…";
    // 검수 7 (6): '=' too (a choice's words with "x=y" would add a key to the line's logshape shape)
    static string Clean(string s) => (s ?? "").Replace('|', '/').Replace('{', '(').Replace('}', ')').Replace('=', '＝').Replace('\n', ' ').Replace('\r', ' ');

    static int Find(IList<MoveForkRow> rows, string kind) { for (int i = 0; i < rows.Count; i++) if (rows[i].Kind == kind) return i; return -1; }
    static int Stay(IList<MoveForkRow> rows) { int i = Find(rows, "wait"); return i >= 0 ? i : Find(rows, "stop_action"); }
    static int BestWalkRow(IList<MoveForkRow> rows)
    {
        int at = -1;
        for (int i = 0; i < rows.Count; i++) if (rows[i].WalkNew && (at < 0 || rows[i].Path >= 0 && (rows[at].Path < 0 || rows[i].Path < rows[at].Path))) at = i;
        return at;
    }
    static int BestWalk(IList<MoveForkRow> rows) { int i = BestWalkRow(rows); return i < 0 ? -1 : rows[i].Path; }
    static int BestKnownRow(IList<MoveForkRow> rows)
    {
        int at = -1;
        for (int i = 0; i < rows.Count; i++)
            if (rows[i].Exit && (at < 0 || rows[at].Entrance && !rows[i].Entrance || rows[at].Entrance == rows[i].Entrance && Math.Max(0, rows[i].Visits) < Math.Max(0, rows[at].Visits))) at = i;
        return at;
    }
    static int BestDigRow(IList<MoveForkRow> rows)
    {
        int at = -1; int Score(MoveForkRow r) => (r.DigMark == AIExploreJudge.DigNew ? 0 : 100000) + Math.Max(0, DigWalls(r)) * 1000 + Math.Max(0, DigSteps(r));
        for (int i = 0; i < rows.Count; i++) if (rows[i].JudgedDig && (at < 0 || Score(rows[i]) < Score(rows[at]))) at = i;
        if (at < 0) for (int i = 0; i < rows.Count; i++) if (rows[i].Kind == "dig" && rows[i].DigOut) { at = i; break; }
        return at;
    }

    // ---- the pick: the rules' pick at once, the model's when its answer comes. row: the picked build row (-1: none / not
    // known); upward: the rules asked upward (fold: picked is 'say it and wait'); pickKind / pickKey: the picked choice
    public List<MoveFork> Pick(int reqId, int row, bool upward, string pickKind, string pickKey, string rule, string by)
    {
        var said = new List<MoveFork>();
        foreach (var f in _open)
        {
            if (f.Said || f.ReqId != reqId) continue;
            int n = row >= 0 ? f.OptionRows.IndexOf(row) : -1;
            // 검수 7 K1: a fold's options are four ways each shown by one row — a pick of another row of the same way (a longer
            // walk, a known exit, another dig, stop_action) is that way, by the picked choice's kind
            if (n < 0 && row >= 0 && f.Kind == "fold") n = FoldWay(pickKind) - 1;
            f.Picked = upward && f.FoldReport != "" ? int.Parse(f.FoldReport, CultureInfo.InvariantCulture) : row >= 0 && n >= 0 ? n + 1 : -1;
            f.PickKey = pickKey ?? "";
            Line(f, rule, by, row >= 0 ? $"[{pickKind} {Clean(pickKey)}]" : "[none]");
            said.Add(f);
        }
        return said;
    }
    // the forks of a decision whose answer never came (a failed call, a newer decision, the step changed): said with picked=?
    public List<MoveFork> Unanswered(int reqIdNow, float now, int goalRev)
    {
        var said = new List<MoveFork>();
        foreach (var f in _open)
            if (!f.Said && (f.ReqId != reqIdNow || now - f.At >= OutSeconds || goalRev != f.GoalRev)) { f.Picked = -2; Line(f, "model", "model", "[none]"); Restore(f); said.Add(f); }
        return said;
    }
    // 검수 7 (2): a moment whose answer never came gives its places back (the dig targets' 30 s, the halt, the known 30 s / room,
    // the fold's edge and 60 s) — the decision asked again next, the one with an answer, gets its line. Only what this fork
    // set and nothing later changed is put back
    void Restore(MoveFork f)
    {
        if (f.GoalRev != _goalRev) return;   // a new step starts every place over anyway
        foreach (var d in f.DigPrev) if (_digSaid.TryGetValue(d.key, out float t) && t == f.At) { if (d.had) _digSaid[d.key] = d.prev; else _digSaid.Remove(d.key); }
        if (f.HaltSet != null && _haltSaid == f.HaltSet) _haltSaid = f.HaltPrev;
        if (f.KnownSet && _knownAt == f.At) { _knownAt = f.KnownAtPrev; _knownRoom = f.KnownRoomPrev; }
        if (f.FoldSet && _foldAt == f.At) { _foldAt = f.FoldAtPrev; if (f.FoldEdge) _foldCond = false; }
        if (f.BlockedSet && _blockedAt == f.At) { _blockedAt = f.BlockedAtPrev; _blockedCause = f.BlockedCausePrev; }
    }
    // 검수 7 K1: the fold way of a picked choice by its kind (0: none of the four)
    public static int FoldWay(string kind)
    {
        switch (kind ?? "")
        {
            case "explore": case "travel_turn": case "continue": return 1;
            case "dig": return 2;
            case "wait": case "stop_action": return 3;
            case "request_plan": return 4;
        }
        return 0;
    }
    static void Line(MoveFork f, string rule, string by, string pick)
    {
        f.Said = true; f.Rule = string.IsNullOrEmpty(rule) ? "-" : rule; f.By = by; f.PickText = pick;
        f.Line = $"{f.Head} picked={f.PickedText} rule={f.Rule} by={by} cause={f.Cause} req=#{f.ReqId} pick={pick} {f.Body}";
    }

    // ---- every frame: the samples for the results, and the result lines that are due (returned with OutLine / End set).
    // goalRev: a change ends every open fork at once (end=replan). SkillState / SkillHalt: set by the wiring on each open
    // fork before this call.
    public List<MoveFork> Frame(float now, float x, float y, int hp, int seen, int goalRev, bool combat, bool anyRunning, string haltNow)
    {
        var lines = new List<MoveFork>();
        if (seen >= 0 && now - _lastSample >= SampleSeconds) { _lastSample = now; _seen.Enqueue((now, seen)); while (_seen.Count > 0 && now - _seen.Peek().t > OutSeconds + 15f) _seen.Dequeue(); }
        for (int i = 0; i < _open.Count; i++)
        {
            var f = _open[i];
            if (f.Seen0 < 0 && seen >= 0) f.Seen0 = seen;
            if (f.HasPos) { double d = Math.Sqrt((x - f.LastX) * (x - f.LastX) + (y - f.LastY) * (y - f.LastY)); if (d >= 0.05) { f.Moved += d; f.LastX = x; f.LastY = y; } }
            else { f.HasPos = true; f.LastX = x; f.LastY = y; }
            if (hp >= 0) { if (hp < f.HpMin) f.HpMin = hp; if (hp <= 0 && !f.Down) { f.Down = true; f.Downs++; } else if (hp > 0) f.Down = false; }
            if (combat) f.CombatSeen = true;
            bool replan = goalRev != f.GoalRev;
            if (!replan && now - f.At < OutSeconds) continue;
            if (!f.Said) continue;   // its line is written first (Unanswered / Pick)
            f.End = replan ? "replan" : End(f, anyRunning, haltNow);
            f.After = now - f.At; f.NewCells = seen >= 0 && f.Seen0 >= 0 ? seen - f.Seen0 : -1;
            f.OutLine = Out(f, now, seen, f.End);
            lines.Add(f);
            _open.RemoveAt(i); i--;
        }
        return lines;
    }
    public bool Due(float now, int goalRev) { foreach (var f in _open) if (!f.Said && (goalRev != f.GoalRev || now - f.At >= OutSeconds)) return true; return false; }
    // how the picked action ended by then: done → arrived, failed → noway, cut by a fight → handoff, cut otherwise → cut;
    // still running → running, or halt:<why> for a halted exploration; nothing of its own started: what stands now
    public static string End(MoveFork f, bool anyRunning, string haltNow)
    {
        switch (f.SkillState)
        {
            case 1: return "arrived";
            case 2: return "noway";
            case 3: return f.CombatSeen ? "handoff" : "cut";
            case 0: return f.SkillHalt != "" ? "halt:" + f.SkillHalt : "running";
        }
        if (!string.IsNullOrEmpty(haltNow)) return "halt:" + haltNow;
        return f.CombatSeen ? "handoff" : anyRunning ? "running" : "none";
    }
    public static string Out(MoveFork f, float now, int seen, string end)
    {
        string again = f.Again >= 0f ? ((int)Math.Round(f.Again)).ToString(CultureInfo.InvariantCulture) : "-";
        string isNew = seen >= 0 && f.Seen0 >= 0 ? (seen - f.Seen0).ToString(CultureInfo.InvariantCulture) : "?";
        string hpmin = f.HpMin == int.MaxValue ? "?" : f.HpMin.ToString(CultureInfo.InvariantCulture);
        return $"MOVE-FORK-OUT id={f.Id} kind={f.Kind} after={((int)Math.Round(now - f.At)).ToString(CultureInfo.InvariantCulture)} new={isNew} moved={((int)Math.Round(f.Moved)).ToString(CultureInfo.InvariantCulture)} hpmin={hpmin} downs={f.Downs} end={end} again={again}";
    }
    // cells newly seen in the last 60 s from the samples (-1 until a sample is 60 s old)
    public int New60(float now, int seen)
    {
        if (seen < 0) return -1;
        int old = -1;
        foreach (var s in _seen) { if (now - s.t >= OutSeconds) old = s.seen; else break; }
        return old < 0 ? -1 : seen - old;
    }
}
