// AIShareBoard — 공용생활 team board (2026-11-12 공용생활 설계 design.md 3 · 4, §11 N-3 · 팀 현황 대기 작업; session 코어키퍼-AI-캐릭터).
// Unity-free (core-tests BOARD); AIShare.cs fills it from each member's own memory on that member's tick and reads it
// for the report's team field, the place check and the station ranking.
//
// - The board merges what members remember (AIBase.cs:22 '본 것만 앎'): per key the latest observation wins; a key
//   seen gone stays out until a newer observation. It is for facts in the report — the executor's chest picks stay on
//   the member's own memory (R2: store / take start checks read AIBase.OwnChests only). 기지 자원 동기화 전제 0 · 기지 자원 원칙: with
//   basestock.on a base chest is the base stock table's on every path (AIBase.KnownChests); the memory is for chests outside the bases.
// - team.base (§11 N-3): a line head identifier (station:… / chest:…) only for what is in this member's own memory (basestock.on: every
//   table chest of a base, K4);
//   what only the board knows is said without an identifier ("Furnace 1개 @2,1 (Gemini가 봄, 내 기억엔 없음 — 가서 보면
//   씀)"). places / chests then leave out only the lines whose identifier team.base carried (KeepPlace).
// - FitTeam (M7): budgets members 900, base 1,000, shared 600 characters; drop order: shared items no other member is in
//   → members' next · claims → the coordinates of button stations → (salvage candidates from the 4th: maintain_options,
//   commit 11). Station keys are never dropped.
using System;
using System.Collections.Generic;
using System.Text;

public sealed class BoardStation
{
    public string Key = "", Kind = "";   // "station:Furnace@2,1", "Furnace"
    public int X, Y;
    public string PlacedBy = "", SeenBy = ""; public long SeenMs;
    public bool Process, Pot;            // an auto process station (furnace) / a cooking pot; neither = a button station
    public bool StateKnown;              // its slots were seen
    public long StateMs;                 // 공용 게시 틈: when those slots were seen (0: SeenMs) — the newer state wins (PutStation)
    public string InputItem = "", OutputItem = ""; public int InputN, OutputN, Coming;
    public float Left = -1f;             // seconds until all is out (-1 unknown)
    public bool Stalled, Cooking;
    // 검수 impl-1 A2: as AISmeltRules.StateText says it — the output stops the input (why), the timer is not seen, the
    // station was in view at SeenMs (else the numbers are the last observation's estimate)
    public bool Blocked, TimerHidden, Visible; public string BlockedWhy = "";
    public BoardStation Copy() => (BoardStation)MemberwiseClone();
}
public sealed class BoardChest
{
    public string Key = ""; public int X, Y;
    public bool Opened; public int Free, Slots;
    public Dictionary<string, int> Items = new Dictionary<string, int>(StringComparer.Ordinal);
    public string SeenBy = ""; public long SeenMs, OpenedMs;
}
// One member as the others see it (members row of team).
public sealed class BoardMember
{
    public string Name = ""; public int Index;
    public string Goal = "", Now = "", Next = "", Waiting = "", Claims = "", Owed = "", Where = "";
    public List<string> Wheres = new List<string>();   // the where of every step left (the waiting plan counts, 4-2)
    public string GoalWhere = "";                      // the running goal's resolved where
    public long Ms;
}

public sealed class ShareBoard
{
    public readonly Dictionary<string, BoardStation> Stations = new Dictionary<string, BoardStation>(StringComparer.Ordinal);
    public readonly Dictionary<string, BoardChest> Chests = new Dictionary<string, BoardChest>(StringComparer.Ordinal);
    public readonly Dictionary<string, long> Gone = new Dictionary<string, long>(StringComparer.Ordinal);
    public readonly Dictionary<string, BoardMember> Members = new Dictionary<string, BoardMember>(StringComparer.Ordinal);
    // 상자분류정리 K6 (design.md 6장): the chest roles' words for the next team field (AIShare.ChestSortTeamPrep sets it before each report,
    // only while chestsort is active); null = team.base as before, byte for byte
    public ChestTeamView Sort;

    private bool GoneAfter(string key, long seenMs) => Gone.TryGetValue(key, out long g) && g >= seenMs;
    public void PutStation(BoardStation s)
    {
        if (s == null || string.IsNullOrEmpty(s.Key) || GoneAfter(s.Key, s.SeenMs)) return;
        if (s.StateKnown && s.StateMs <= 0) s.StateMs = s.SeenMs;
        Stations.TryGetValue(s.Key, out var old);
        // 공용 게시 틈 (fix.md 제안 2): slot states are compared by the time of their own look (StateMs, ms — AIShare uploads SmeltView.SeenMs).
        // Before, the seconds of SeenMs: two looks within one second took the last uploader's (k1a t=1955.8: Grok's 'input 1, output 0' from
        // before the 12th bar over Claude's look), and a sighting without slot state that moved SeenMs on shut out a newer state row
        if (old != null && old.StateKnown && (!s.StateKnown || old.StateMs > s.StateMs))
        {   // the board's state is newer (or this row has none): it stays; a later sighting moves the seen time and who saw it
            if (s.SeenMs >= old.SeenMs) { var k = old.Copy(); k.SeenMs = s.SeenMs; k.SeenBy = s.SeenBy; if (!string.IsNullOrEmpty(s.PlacedBy)) k.PlacedBy = s.PlacedBy; Stations[s.Key] = k; }
            return;
        }
        if (old != null && !s.StateKnown && old.SeenMs > s.SeenMs) return;   // neither has a state: the latest sighting
        if (old != null && string.IsNullOrEmpty(s.PlacedBy)) s.PlacedBy = old.PlacedBy;
        Stations[s.Key] = s;
    }
    public void PutChest(BoardChest c)
    {
        if (c == null || string.IsNullOrEmpty(c.Key) || GoneAfter(c.Key, c.SeenMs)) return;
        if (Chests.TryGetValue(c.Key, out var old))
        {
            if (old.SeenMs > c.SeenMs && old.OpenedMs >= c.OpenedMs) return;
            if (old.OpenedMs > c.OpenedMs) { old.SeenMs = Math.Max(old.SeenMs, c.SeenMs); return; }   // contents: the latest opening wins
        }
        Chests[c.Key] = c;
    }
    // a member saw it gone (AIMemory / AIBase forgot it): out, until a newer sighting
    public void MarkGone(string key, long ms)
    {
        if (string.IsNullOrEmpty(key)) return;
        Gone[key] = Math.Max(ms, Gone.TryGetValue(key, out long g) ? g : long.MinValue);
        if (Stations.TryGetValue(key, out var s) && s.SeenMs <= ms) Stations.Remove(key);
        if (Chests.TryGetValue(key, out var c) && c.SeenMs <= ms) Chests.Remove(key);
    }
    public BoardChest OpenedAt(int x, int y)
    {
        foreach (var chest in Chests.Values) if (chest.Opened && chest.X == x && chest.Y == y) return chest;
        return null;
    }

    // one item's shared stock from the board: chests and process station outputs inside a shared base (any), what is still to come
    public ShareStock StockOf(string item, Func<int, int, bool> inBase)
    {
        var s = new ShareStock(); var det = new List<string>();
        foreach (var c in Chests.Values)
        {
            if (!c.Opened || !inBase(c.X, c.Y)) continue;
            int n = c.Items.TryGetValue(item, out int v) ? v : 0;
            s.InChest[c.Key] = n;   // 검수 impl-1 B3: what was deposited there counts no higher than this
            if (n > 0) { s.ChestNow += n; det.Add($"{c.Key} {n}"); }
        }
        s.ChestsKnown = true;
        foreach (var b in Stations.Values)
        {
            if (!b.Process || !b.StateKnown || !inBase(b.X, b.Y) || b.OutputItem != item) continue;
            if (b.OutputN > 0) { s.StationNow += b.OutputN; det.Add($"{b.Kind}@{b.X},{b.Y} {b.OutputN}"); }
            s.StationComing += Math.Max(0, b.Coming);
            s.AtStation[b.Key] = Math.Max(0, b.OutputN) + Math.Max(0, b.Coming);   // K1
            s.StationOut[b.Key] = Math.Max(0, b.OutputN);   // 실기 1판 D3
        }
        s.Detail = string.Join("·", det);
        return s;
    }

    public void PutMember(BoardMember m) { if (m != null && !string.IsNullOrEmpty(m.Name)) Members[m.Name] = m; }
    public void RemoveMember(string name) { if (name != null) Members.Remove(name); }
    public void Clear() { Stations.Clear(); Chests.Clear(); Gone.Clear(); Members.Clear(); }
    public List<BoardStation> StationsOfKind(string kind)
    {
        var l = new List<BoardStation>();
        foreach (var s in Stations.Values) if (s.Kind == kind) l.Add(s);
        l.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
        return l;
    }
    // 4-2: the members whose plan has a step left there, or whose running goal works there (ordered by member index)
    public List<string> WaitingFor(string key)
    {
        var l = new List<BoardMember>();
        foreach (var m in Members.Values) if (m.GoalWhere == key || m.Wheres != null && m.Wheres.Contains(key)) l.Add(m);
        l.Sort((a, b) => a.Index.CompareTo(b.Index));
        return l.ConvertAll(m => m.Name);
    }
}

// What one member's reports showed. Its running plan holds its snapshot even after that report ages out.
public sealed class ShareReportHistory
{
    public const int Capacity = 8;
    private readonly Dictionary<int, Dictionary<string, List<string>>> _shown = new Dictionary<int, Dictionary<string, List<string>>>();
    private string _boundSource;
    private Dictionary<string, List<string>> _bound;

    public void Note(int report, Dictionary<string, List<string>> stations)
    {
        _shown[report] = stations ?? new Dictionary<string, List<string>>();
        if (_shown.Count <= Capacity) return;
        int oldest = report;
        foreach (int id in _shown.Keys) oldest = Math.Min(oldest, id);
        _shown.Remove(oldest);
    }

    public void Bind(string source)
    {
        int report = AIShareBoard.ReportOf(source);
        if (report >= 0 && _shown.TryGetValue(report, out var snapshot)) _bound = snapshot;
        else if (_boundSource != source) _bound = null;
        _boundSource = source;
    }

    public ICollection<string> ShownFor(string source, string kind)
    {
        var snapshot = source == _boundSource ? _bound : null;
        if (snapshot == null)
        {
            int report = AIShareBoard.ReportOf(source);
            if (report < 0 || !_shown.TryGetValue(report, out snapshot)) return null;
        }
        return snapshot.TryGetValue(kind, out var stations) ? stations : new List<string>();
    }
}

// 3-3: what a place step does about stations placed since the report it was decided on.
public sealed class PlaceDecision
{
    public bool Go = true; public int Count;
    public List<BoardStation> NewIdle = new List<BoardStation>();
    public string Text = "", Log = "";
}

// The team field's rows before they are fitted to the budget (4-3).
public sealed class TeamBaseItem
{
    public string Key = ""; public int X, Y;
    public bool Mine;                 // in this member's own memory: the identifier may head the line (N-3)
    public bool Cut;                  // 검수 impl-1 A1: FitTeam cut this chest's contents — it is no longer carried as shown (chests says it)
    public Dictionary<string, int> Items;   // 기지 자원 동기화 K4: a table chest's contents (the cut's sum line), null otherwise
    public string SeenBy = "";
    public string State = "";         // "가공 중(CopperOre 8→CopperBar, 약 53초, 출력 2)" / "빔" / chest contents
    public List<string> Waiting = new List<string>();
    public string Tag = "";           // 상자분류정리 K6: a main base table chest's role ("[광물]"), ahead of its part; "" = none (off: always)
}
public sealed class TeamBaseRow
{
    public string Kind = "";          // Furnace / WoodenWorkBench / "chest"
    public bool Button, Chest;
    public List<TeamBaseItem> Items = new List<TeamBaseItem>();
    public bool NoCoords;             // FitTeam dropped the button stations' coordinates
    public string Base = "";          // §11 여러 기지: the base it is of ("본 기지" / "전초기지 tile:x,y"); "" = no label (only the main base has rows)
    public bool Outpost;              // a row of an outpost (FitTeam drops whole outposts from the last when the rest is not enough)
    // 기지 자원 동기화 K4 (design.md 개정 1 #31 · #34, basestock.on only): the chest row is the base stock table's — ChestHead heads it
    // ("공용 상자 3개(12초 전 읽음)"), SumText is FitTeam's cut (the base's chests summed by item; each chest then keeps its identifier)
    public bool Table; public string ChestHead = "", SumText = "";
}
public sealed class TeamSharedRow { public string Item = "", Text = ""; public bool Related; }
public sealed class TeamText
{
    public List<BoardMember> Members = new List<BoardMember>();
    public List<string> Base = new List<string>(), Shared = new List<string>();
    public string MineOwed = "";
    public HashSet<string> ShownIds = new HashSet<string>(StringComparer.Ordinal);   // identifiers team.base carried (places / chests leave them out)
    public Dictionary<string, List<string>> ShownByKind = new Dictionary<string, List<string>>(StringComparer.Ordinal);   // 3-2: every station key team.base showed, by kind (with or without identifier) — the place check's snapshot
    public List<string> Dropped = new List<string>();
    public int MembersChars, BaseChars, SharedChars;
}

public static class AIShareBoard
{
    public const int MembersBudget = 900, BaseBudget = 1000, SharedBudget = 600;

    // 4-2: busy — an auto process station with something still coming and not stopped; a pot cooking; a button station never
    public static bool Busy(BoardStation s) => s != null && (s.Process ? s.StateKnown && s.Coming > 0 && !s.Stalled : s.Pot && s.Cooking);

    public static string OwedText(IEnumerable<ShareOwed> owed)
    {
        var parts = new List<string>();
        foreach (var o in owed) parts.Add($"{o.Item} {o.Count}({(o.ForMember == "" ? "남는 것" : o.ForMember)}){(o.FromOrder ? $"({o.From}에서 옮김)" : "")}");   // 공용 용광로 순서 하1
        return string.Join(", ", parts);
    }

    // 3-2: the report number of a plan source "llm:{id}#{n}"; -1 when it has none
    public static int ReportOf(string source)
    {
        if (string.IsNullOrEmpty(source) || !source.StartsWith("llm:", StringComparison.Ordinal)) return -1;
        int at = source.LastIndexOf('#');
        return at > 0 && int.TryParse(source.Substring(at + 1), out int n) && n >= 0 ? n : -1;
    }

    // 3-3 (I1 · N4): a place of a crafting station on the shared base, decided on report reportId whose team.base showed
    // shown (the station keys of that kind; null: no snapshot). New idle ones of the kind since → Skip (count ≥ 2: that
    // many fewer). Not a station, a host goal, outside the base, no snapshot → Go.
    public static PlaceDecision PlaceCheck(string kind, int count, bool isStation, bool hostGoal, bool inBase, int reportId, ICollection<string> shown, IList<BoardStation> nowOfKind)
    {
        var d = new PlaceDecision { Count = Math.Max(1, count) };
        if (!isStation || hostGoal || !inBase) { d.Log = !isStation ? "not a crafting station" : hostGoal ? "host goal" : "outside the shared base"; return d; }
        if (shown == null) { d.Log = "PLACE-CHECK no snapshot"; return d; }
        if (nowOfKind != null) foreach (var s in nowOfKind) if (s != null && !shown.Contains(s.Key) && !Busy(s)) d.NewIdle.Add(s);
        if (d.NewIdle.Count == 0) { d.Log = $"no new idle {kind}"; return d; }
        int left = d.Count - d.NewIdle.Count;
        var news = d.NewIdle.ConvertAll(s => $"{s.Kind}@{s.X},{s.Y}");
        string was = shown.Count == 0 ? $"기지 {kind} 없음" : $"기지 {kind} {shown.Count}개({string.Join("·", Coords(shown))})";
        if (left <= 0)
        {
            d.Go = false; d.Count = 0;
            d.Text = $"place {kind} 건너뜀 — 정한 보고 #{reportId} 때 {was}였는데 그 뒤 {string.Join(", ", news)}을(를) 놓았고 지금 비어 있음. 가방의 {kind}는 그대로 둠. 하나 더 놓으려면 이번 team.base를 보고 다시 place를 정함";
        }
        else
        {
            d.Count = left;
            d.Text = $"place {kind} {count}개 중 {count - left}개 줄임 — 정한 보고 #{reportId} 뒤 {string.Join(", ", news)}이(가) 생겨 비어 있음; {left}개만 놓음";
        }
        d.Log = $"PLACE-SKIP {kind} report #{reportId}: new idle {string.Join(",", d.NewIdle.ConvertAll(s => s.Key))}, place {left} of {count}";
        return d;
    }
    private static List<string> Coords(IEnumerable<string> keys)
    {
        var l = new List<string>();
        foreach (var k in keys) { int at = k.IndexOf('@'); l.Add(at >= 0 ? k.Substring(at) : k); }
        l.Sort(string.CompareOrdinal);
        return l;
    }

    // G7: the stations of a smelt in order — one whose output is empty or holds the same result first, not busy first,
    // fewer waiting plans, less time left, nearer. stations: those that make output (the caller filters by recipe).
    public static List<BoardStation> RankForSmelt(string output, string input, IList<BoardStation> stations, Func<string, int> waiting, float x, float y)
    {
        var l = new List<BoardStation>();
        if (stations == null) return l;
        foreach (var s in stations) if (s != null) l.Add(s);
        int Blocked(BoardStation s) => s.StateKnown && s.OutputN > 0 && s.OutputItem != output || s.StateKnown && s.InputN > 0 && !string.IsNullOrEmpty(input) && s.InputItem != input ? 1 : 0;
        float D(BoardStation s) => (s.X - x) * (s.X - x) + (s.Y - y) * (s.Y - y);
        l.Sort((a, b) =>
        {
            int c = Blocked(a).CompareTo(Blocked(b)); if (c != 0) return c;
            c = (Busy(a) ? 1 : 0).CompareTo(Busy(b) ? 1 : 0); if (c != 0) return c;
            c = (waiting?.Invoke(a.Key) ?? 0).CompareTo(waiting?.Invoke(b.Key) ?? 0); if (c != 0) return c;
            c = Math.Max(0f, a.Left).CompareTo(Math.Max(0f, b.Left)); if (c != 0) return c;
            c = D(a).CompareTo(D(b)); if (c != 0) return c;
            return string.CompareOrdinal(a.Key, b.Key);
        });
        return l;
    }

    // ---- team.base rows (4-3)
    // the station state in words (검수 impl-1 A2: the words of AISmeltRules.StateText — output stopped, timer not seen, in
    // view now or the last observation's estimate and when). nowMs: now; ago(ms) "3분 전"; me: whose report it is.
    public static string StationState(BoardStation s, long nowMs, Func<long, string> ago, string me)
    {
        if (s == null || !s.Process && !s.Pot) return "";
        if (!s.StateKnown) return "칸 상태 못 봄";
        string who = string.IsNullOrEmpty(s.SeenBy) || s.SeenBy == me ? "" : s.SeenBy;
        string seen = s.Visible && nowMs - s.SeenMs <= 3000 ? (who == "" ? "" : $"{who}가 지금 봄")   /* seen now by me: said by no '화면 밖' (brief) */
            : $"화면 밖 — {(ago != null ? ago(s.SeenMs) + " " : "")}관측 기준 추정";
        string body;
        if (s.Pot) body = s.Cooking ? "요리 중" : "빔";
        else if (s.Blocked) body = $"출력이 막혀 멈춤 — 출력을 꺼내면 이어짐({s.BlockedWhy})";
        else if (s.Stalled) body = $"멈췄을 수 있음(입력 {s.InputItem} {s.InputN}, 출력 {s.OutputItem} {s.OutputN})";
        else if (s.TimerHidden) body = $"{AISmeltRules.TimerHiddenText}(입력 {s.InputItem} {s.InputN})";
        else if (s.Coming > 0) body = $"가공 중({s.InputItem} {s.InputN}→{s.OutputItem}{(s.Left >= 0f ? $", 약 {(int)Math.Ceiling(s.Left)}초" : "")}, 출력 {s.OutputN})";
        else if (s.OutputN > 0) body = $"출력 {s.OutputItem} {s.OutputN}";
        else body = "빔";
        return seen == "" ? body : $"{body}, {seen}";
    }
    public static string ChestState(BoardChest c, string openedAgo)
    {
        if (c == null) return "";
        if (!c.Opened) return "못 봄";
        var parts = new List<string>();
        var keys = new List<string>(c.Items.Keys); keys.Sort(string.CompareOrdinal);
        foreach (var k in keys) if (c.Items[k] > 0) parts.Add($"{k} {c.Items[k]}");
        return $"빈 칸 {c.Free}/{c.Slots} {(parts.Count == 0 ? "비어 있음" : string.Join("·", parts))}{(string.IsNullOrEmpty(openedAgo) ? "" : $"({openedAgo})")}";
    }
    // §11 여러 기지: the rows of every base, the main base first, then the outposts by distance from (fromX, fromY)
    // (AIShareBases.ReportOrder); a station / chest is its nearest base's (AIShareBases.IndexAt). Labelled by base only when an
    // outpost has a row (the main base alone: the lines as before).
    // 기지 자원 동기화 K4: stock — the base stock table (basestock.on), null: the rows as before, byte for byte
    public static List<TeamBaseRow> BaseRows(ShareBoard b, ICollection<string> mine, IList<ShareBase> bases, float fromX, float fromY, Func<long, string> ago, string me, long nowMs = 0, BaseStockState stock = null)
    {
        var rows = new List<TeamBaseRow>();
        if (b == null || bases == null || bases.Count == 0) return rows;
        bool any = false;
        foreach (int i in AIShareBases.ReportOrder(bases, fromX, fromY))
        {
            var part = BaseRows(b, mine, (x, y) => AIShareBases.IndexAt(bases, x, y) == i, ago, me, nowMs, stock, bases[i].Id);
            foreach (var row in part) { row.Base = bases[i].Label; row.Outpost = !bases[i].Main; any |= row.Outpost; }
            rows.AddRange(part);
        }
        if (!any) foreach (var row in rows) row.Base = "";
        return rows;
    }
    private static List<TeamBaseRow> BaseRows(ShareBoard b, ICollection<string> mine, Func<float, float, bool> inBase, Func<long, string> ago, string me, long nowMs, BaseStockState stock = null, string baseId = "base")
    {
        var rows = new List<TeamBaseRow>();
        if (b == null) return rows;
        var byKind = new SortedDictionary<string, TeamBaseRow>(StringComparer.Ordinal);
        foreach (var s in b.Stations.Values)
        {
            if (s.Pot || !inBase(s.X, s.Y)) continue;   // pots: on the board from AICook; team.base leaves them to places
            if (!byKind.TryGetValue(s.Kind, out var row)) byKind[s.Kind] = row = new TeamBaseRow { Kind = s.Kind, Button = !s.Process && !s.Pot };
            bool m = mine != null && mine.Contains(s.Key);
            row.Items.Add(new TeamBaseItem { Key = s.Key, X = s.X, Y = s.Y, Mine = m, SeenBy = s.SeenBy == me ? "" : s.SeenBy, State = StationState(s, nowMs, ago, me), Waiting = b.WaitingFor(s.Key) });
        }
        foreach (var row in byKind.Values) { row.Items.Sort((p, q) => string.CompareOrdinal(p.Key, q.Key)); if (!row.Button) rows.Add(row); }
        foreach (var row in byKind.Values) if (row.Button) rows.Add(row);
        var chests = new TeamBaseRow { Kind = "chest", Chest = true };
        var ck = new List<string>(b.Chests.Keys); ck.Sort(string.CompareOrdinal);
        foreach (var k in ck)
        {
            var c = b.Chests[k];
            if (!inBase(c.X, c.Y)) continue;
            if (stock != null)
            {   // K4 (#33 · #34): a table chest — its identifier is one the executor takes (K3), its read time is the line head's, not per chest
                chests.Items.Add(new TeamBaseItem { Key = c.Key, X = c.X, Y = c.Y, Mine = true, SeenBy = "", State = ChestState(c, ""), Items = new Dictionary<string, int>(c.Items, StringComparer.Ordinal) });
                continue;
            }
            string opened = c.Opened && ago != null ? $"{ago(c.OpenedMs)} {c.SeenBy} 엶" : "";
            chests.Items.Add(new TeamBaseItem { Key = c.Key, X = c.X, Y = c.Y, Mine = mine != null && mine.Contains(c.Key), SeenBy = c.SeenBy == me ? "" : c.SeenBy, State = ChestState(c, opened) });
        }
        if (stock != null && chests.Items.Count > 0) { chests.Table = true; chests.ChestHead = AIBaseStock.Head(chests.Items.Count, stock.Get(baseId), nowMs); }
        if (chests.Items.Count > 0) rows.Add(chests);
        return rows;
    }
    // One base row in words; ids: the identifiers it carried. §11 여러 기지: "[전초기지 tile:x,y] " heads it when it has a base label
    public static string BaseText(TeamBaseRow row, ICollection<string> ids)
    {
        string body = BaseBody(row, ids);
        return string.IsNullOrEmpty(row.Base) ? body : $"[{row.Base}] {body}";
    }
    private static string BaseBody(TeamBaseRow row, ICollection<string> ids)
    {
        string At(TeamBaseItem i) => $"@{i.X},{i.Y}";
        string Other(TeamBaseItem i) => $"({(string.IsNullOrEmpty(i.SeenBy) ? "다른 멤버" : i.SeenBy)}가 봄, 내 기억엔 없음 — 가서 보면 씀)";
        var mineItems = row.Items.FindAll(i => i.Mine); var others = row.Items.FindAll(i => !i.Mine);
        if (row.Chest)
        {
            var parts = new List<string>();
            foreach (var i in row.Items) { if (i.Mine) { parts.Add($"{(i.Tag == "" ? "" : i.Tag + " ")}{i.Key} {i.State}"); if (!i.Cut) ids?.Add(i.Key); } else parts.Add($"상자 {At(i)} {i.State} {Other(i)}"); }   // K6: the role tag ("" off)
            if (row.Table) return $"{row.ChestHead}: {(row.SumText != "" ? row.SumText + " · " : "")}{string.Join(" · ", parts)}";   // K4 (#34 · #31)
            return $"공용 상자 {row.Items.Count}개: {string.Join(" · ", parts)}";
        }
        if (row.Button)
        {
            if (row.NoCoords) return $"{row.Kind} {row.Items.Count}개 바로 씀(좌표는 places)";
            var sb = new StringBuilder();
            // 검수 impl-1 C: the whole identifier of each one in my memory is on the line (where takes it as it is)
            sb.Append($"{row.Kind} {row.Items.Count}개 바로 씀");
            if (mineItems.Count > 0) { sb.Append($": {string.Join(" · ", mineItems.ConvertAll(i => i.Key))}"); foreach (var i in mineItems) ids?.Add(i.Key); }
            if (others.Count > 0) sb.Append($"{(mineItems.Count > 0 ? " · " : ": ")}{string.Join("·", others.ConvertAll(At))} {Other(others[0])}");
            return sb.ToString();
        }
        // (the identifiers of my-memory ones head their own state below)
        foreach (var i in mineItems) ids?.Add(i.Key);
        var states = new List<string>();
        foreach (var i in row.Items)
            states.Add($"{(i.Mine ? i.Key : At(i))} {i.State}{(i.Waiting.Count > 0 ? $" 기다리는 계획 {i.Waiting.Count}({string.Join("·", i.Waiting)})" : "")}{(i.Mine ? "" : " " + Other(i))}");
        return $"{row.Kind} {row.Items.Count}개: {string.Join(" · ", states)}";   // 검수 impl-1 C: each identifier once, at its own state
    }

    // shared row text: "CopperBar — 지금 8(chest:-2,1 6·Furnace@2,1 2), 나올 것 8 | 남의 몫: Claude가 넣은 것 4, Gemini 6(먼저) | 내가 쓸 수 있는 수 지금 0·다 나오면 2 | 내 몫 4"
    public static string SharedText(string item, ShareCount c, string stockDetail, string othersShares, int myClaim)
    {
        var sb = new StringBuilder();
        sb.Append($"{item} — 지금 {c.StockNow}{(string.IsNullOrEmpty(stockDetail) ? "" : $"({stockDetail})")}");
        if (c.Coming > 0) sb.Append($", 나올 것 {c.Coming}");
        if (!string.IsNullOrEmpty(othersShares)) sb.Append($" | 남의 몫: {othersShares}");
        sb.Append($" | 내가 쓸 수 있는 수 지금 {c.MineNow}·다 나오면 {c.MineWithComing}");
        if (myClaim > 0 || c.MyBacked > 0) sb.Append($" | 내 몫 {myClaim + c.MyBacked}");
        return sb.ToString();
    }

    // ---- FitTeam (M7): fit the rows to the budgets, in the drop order; keys stay
    public static int MemberChars(BoardMember m) => m == null ? 0 : (m.Name.Length + m.Goal.Length + m.Now.Length + m.Next.Length + m.Waiting.Length + m.Claims.Length + m.Owed.Length + m.Where.Length + 70);
    private static int Sum(List<string> l) { int n = 0; foreach (var s in l) n += s.Length + 3; return n; }
    public static TeamText FitTeam(List<BoardMember> members, List<TeamBaseRow> baseRows, List<TeamSharedRow> shared, string mineOwed, int membersBudget = MembersBudget, int baseBudget = BaseBudget, int sharedBudget = SharedBudget)
    {
        var t = new TeamText { MineOwed = mineOwed ?? "" };
        // shared: ① items no other member is in, from the last; then the related ones from the last
        var sh = shared == null ? new List<TeamSharedRow>() : new List<TeamSharedRow>(shared);
        int ShChars() { int n = 0; foreach (var s in sh) n += s.Text.Length + 3; return n; }
        for (int i = sh.Count - 1; i >= 0 && ShChars() > sharedBudget; i--) if (!sh[i].Related) { t.Dropped.Add("shared:" + sh[i].Item); sh.RemoveAt(i); }
        for (int i = sh.Count - 1; i >= 0 && ShChars() > sharedBudget; i--) { t.Dropped.Add("shared:" + sh[i].Item); sh.RemoveAt(i); }
        foreach (var s in sh) t.Shared.Add(s.Text);
        // members: ② next, then claims (from the last member); then cut the words
        var ms = new List<BoardMember>();
        if (members != null) foreach (var m in members) ms.Add(new BoardMember { Name = m.Name, Index = m.Index, Goal = m.Goal ?? "", Now = m.Now ?? "", Next = m.Next ?? "", Waiting = m.Waiting ?? "", Claims = m.Claims ?? "", Owed = m.Owed ?? "", Where = m.Where ?? "" });
        int MChars() { int n = 0; foreach (var m in ms) n += MemberChars(m); return n; }
        for (int i = ms.Count - 1; i >= 0 && MChars() > membersBudget; i--) if (ms[i].Next != "") { ms[i].Next = ""; t.Dropped.Add("members.next:" + ms[i].Name); }
        for (int i = ms.Count - 1; i >= 0 && MChars() > membersBudget; i--) if (ms[i].Claims != "") { ms[i].Claims = ""; t.Dropped.Add("members.claims:" + ms[i].Name); }
        string Cut(string s, int n) => s.Length <= n ? s : s.Substring(0, n) + "…";
        for (int i = ms.Count - 1; i >= 0 && MChars() > membersBudget; i--) { ms[i].Goal = Cut(ms[i].Goal, 40); ms[i].Now = Cut(ms[i].Now, 60); ms[i].Waiting = Cut(ms[i].Waiting, 40); t.Dropped.Add("members.cut:" + ms[i].Name); }
        t.Members = ms;
        // base: ③ the button stations' coordinates; then the waiting names; then the chests' contents — the keys stay
        var rows = baseRows ?? new List<TeamBaseRow>();
        List<string> Render(HashSet<string> ids) { var l = new List<string>(); foreach (var r in rows) l.Add(BaseText(r, ids)); return l; }
        var lines = Render(null);
        for (int i = rows.Count - 1; i >= 0 && Sum(lines) > baseBudget; i--) if (rows[i].Button && !rows[i].NoCoords) { rows[i].NoCoords = true; t.Dropped.Add("base.coords:" + rows[i].Kind); lines = Render(null); }
        for (int i = rows.Count - 1; i >= 0 && Sum(lines) > baseBudget; i--) { bool any = false; foreach (var it in rows[i].Items) if (it.Waiting.Count > 0) { it.Waiting = new List<string>(); any = true; } if (any) { t.Dropped.Add("base.waiting:" + rows[i].Kind); lines = Render(null); } }
        for (int i = rows.Count - 1; i >= 0 && Sum(lines) > baseBudget; i--) if (rows[i].Chest)
        {
            if (rows[i].Table)
            {   // 기지 자원 동기화 K4 (#31, share-review R4 (가)): the base's chests summed by item in one part; each chest keeps its identifier
                // (it stays shown: chests / places leave it out) and its free slots only
                var sum = new SortedDictionary<string, int>(StringComparer.Ordinal);
                foreach (var it in rows[i].Items) if (it.Items != null) foreach (var kv in it.Items) if (kv.Value > 0) sum[kv.Key] = (sum.TryGetValue(kv.Key, out int n0) ? n0 : 0) + kv.Value;
                var parts = new List<string>(); foreach (var kv in sum) parts.Add($"{kv.Key} {kv.Value}");
                rows[i].SumText = $"든 것 합 {(parts.Count == 0 ? "비어 있음" : string.Join("·", parts))}";
                foreach (var it in rows[i].Items)
                {
                    if (!it.State.StartsWith("빈 칸 ", StringComparison.Ordinal)) continue;
                    int sl = it.State.IndexOf('/'), at = sl < 0 ? -1 : it.State.IndexOf(' ', sl);
                    if (at > 0) it.State = it.State.Substring(0, at);   // review-indep 5: the sum part says the contents, no tail per chest
                }
                t.Dropped.Add("base.chest_items"); lines = Render(null);
                continue;
            }
            // 검수 impl-1 A1: a chest whose contents are cut is no longer 'shown' (chests carries it whole); "못 봄" is not cut
            foreach (var it in rows[i].Items)
            {
                if (!it.State.StartsWith("빈 칸 ", StringComparison.Ordinal)) continue;
                int sl = it.State.IndexOf('/'), at = sl < 0 ? -1 : it.State.IndexOf(' ', sl);
                if (at > 0) { it.State = it.State.Substring(0, at) + "(든 것은 chests)"; it.Cut = true; }
            }
            t.Dropped.Add("base.chest_items"); lines = Render(null);
        }
        // §11 여러 기지: still over — the outposts' rows go, the farthest first (the main base's rows stay; places / chests then
        // carry what they held, as nothing of them is shown)
        // 검수 L3: a whole outpost at a time (every row of the farthest, the last in the order); when no outpost row is left the
        // lines go without the base head, as with the main base alone
        var before = new List<TeamBaseRow>(rows);
        while (Sum(lines) > baseBudget)
        {
            int last = rows.FindLastIndex(r => r.Outpost);
            if (last < 0) break;
            string label = rows[last].Base ?? "";
            t.Dropped.Add("base.outpost:" + label);
            rows.RemoveAll(r => r.Outpost && (r.Base ?? "") == label);
            if (!rows.Exists(r => r.Outpost)) foreach (var r in rows) r.Base = "";
            lines = Render(null);
        }
        t.Base = Render(t.ShownIds);
        // 검수 M1: a dropped outpost's stations stay in the place check's snapshot (ShownByKind) — they were there when the report
        // went (places carried the ones in my memory), so they are not 'new since'; ShownIds stays what the lines carried
        foreach (var r in before)
        {
            if (r.Chest) continue;
            if (!t.ShownByKind.TryGetValue(r.Kind, out var l)) t.ShownByKind[r.Kind] = l = new List<string>();
            foreach (var it in r.Items) l.Add(it.Key);
        }
        t.SharedChars = Sum(t.Shared); t.BaseChars = Sum(t.Base); t.MembersChars = MChars();
        return t;
    }

    // ---- the team field of one member's report (4-3 · 4-4, 커밋 5): the other members (by index), the shared base's
    // rows, the shared items, fitted to the budgets. bx, by: the shared base; mine: the keys of this member's own memory.
    public static string StationKey(string kind, int x, int y) => $"station:{kind}@{x},{y}";
    public static string ChestKey(string kind, int x, int y) => $"chest:{kind}@{x},{y}";
    public static TeamText BuildTeam(ShareBoard b, string me, ICollection<string> mine, float bx, float by, List<TeamSharedRow> shared, string mineOwed, Func<long, string> ago, long nowMs = 0)
        => BuildTeam(b, me, mine, new[] { new ShareBase("base", true, (int)Math.Round(bx), (int)Math.Round(by)) }, bx, by, shared, mineOwed, ago, nowMs);
    // §11 여러 기지: every base's rows (BaseRows by base); fromX, fromY: the reporting member (the outposts' order)
    // 기지 자원 동기화 K4: stock — the base stock table (basestock.on), null: the team field as before
    public static TeamText BuildTeam(ShareBoard b, string me, ICollection<string> mine, IList<ShareBase> bases, float fromX, float fromY, List<TeamSharedRow> shared, string mineOwed, Func<long, string> ago, long nowMs = 0, BaseStockState stock = null)
    {
        var members = new List<BoardMember>();
        // 검수 impl-1 R0: members.next is dropped at once (the drop order's second item, design.md 4-4) — with it the replay's
        // turn grew (median +43 chars); now is the running step, the plan's end is goal
        if (b != null) foreach (var m in b.Members.Values) if (m.Name != me) members.Add(new BoardMember { Name = m.Name, Index = m.Index, Goal = m.Goal, Now = m.Now, Next = "", Waiting = m.Waiting, Claims = m.Claims, Owed = m.Owed, Where = m.Where, Wheres = m.Wheres, GoalWhere = m.GoalWhere, Ms = m.Ms });
        members.Sort((p, q) => p.Index.CompareTo(q.Index));
        var sort = b?.Sort;
        if (sort == null) return FitTeam(members, BaseRows(b, mine, bases, fromX, fromY, ago, me, nowMs, stock), shared, mineOwed);
        // 상자분류정리 K6: the main base's chest tags, the rule line and the roles line ahead of every base line (their chars off the base budget)
        var rows = BaseRows(b, mine, bases, fromX, fromY, ago, me, nowMs, stock);
        var head = AIChestReport.Apply(rows, sort);
        int headChars = 0; foreach (var h in head) headChars += h.Length + 3;
        // 검수 L2 (measured, impl-k6 11장): kept off the budget — not taking them off would show the same contents as off only by going past
        // the 1,000 chars (a base off at 980 → on 1,120); with them taken off, a base near the budget (9 · 10 chests) is cut to '든 것 합' on only
        var t = FitTeam(members, rows, shared, mineOwed, MembersBudget, Math.Max(0, BaseBudget - headChars), SharedBudget);
        t.Base.InsertRange(0, head); t.BaseChars = Sum(t.Base);
        return t;
    }
    // nothing to say (no other member, no base row, no shared item, nothing owed): the report goes without team, as before
    public static bool HasTeam(TeamText t) => t != null && (t.Members.Count > 0 || t.Base.Count > 0 || t.Shared.Count > 0 || t.MineOwed != "");
    // smelt_stations (4-4): a station team.base carried keeps only what this member put
    public static string SmeltLoadOnly(string key, string output, int expected) => $"{key}: 내가 넣은 기록 {output} {expected}개분";

    // places / chests (§11 N-3): a line stays unless its identifier is one team.base carried
    public static bool KeepPlace(string line, ICollection<string> shownIds)
    {
        if (string.IsNullOrEmpty(line) || shownIds == null || shownIds.Count == 0) return true;
        int sp = line.IndexOf(' ');
        string head = sp < 0 ? line : line.Substring(0, sp);
        return !shownIds.Contains(head);
    }

    // members.now (§11 팀 현황 대기 작업): the plan step, else the idle work's state, else nothing
    public static string NowText(int index, int count, string stepText, string idleWork)
    {
        if (!string.IsNullOrEmpty(stepText) && count > 0) return $"{index + 1}/{count} {stepText}";
        if (!string.IsNullOrEmpty(stepText)) return stepText;
        return string.IsNullOrEmpty(idleWork) ? "" : "대기 작업: " + idleWork;
    }

    // the team field as JSON (no leading comma): "team":{"members":[…],"base":[…],"shared":[…],"mine_owed":"…"}
    public static string TeamJson(TeamText t, Func<string, string> esc)
    {
        var sb = new StringBuilder();
        sb.Append("\"team\":{\"members\":[");
        for (int i = 0; i < t.Members.Count; i++)
        {
            var m = t.Members[i]; if (i > 0) sb.Append(',');
            sb.Append($"{{\"name\":\"{esc(m.Name)}\"");
            if (m.Goal != "" && m.Goal != "없음") sb.Append($",\"goal\":\"{esc(m.Goal)}\"");   // no goal: left out (brief)
            if (m.Now != "") sb.Append($",\"now\":\"{esc(m.Now)}\"");
            if (m.Next != "") sb.Append($",\"next\":\"{esc(m.Next)}\"");
            if (m.Waiting != "") sb.Append($",\"waiting\":\"{esc(m.Waiting)}\"");
            if (m.Claims != "") sb.Append($",\"claims\":\"{esc(m.Claims)}\"");
            if (m.Owed != "") sb.Append($",\"owed\":\"{esc(m.Owed)}\"");
            sb.Append($",\"where\":\"{esc(m.Where)}\"}}");
        }
        sb.Append("],\"base\":[");
        sb.Append(string.Join(",", t.Base.ConvertAll(x => $"\"{esc(x)}\"")));
        sb.Append("],\"shared\":[");
        sb.Append(string.Join(",", t.Shared.ConvertAll(x => $"\"{esc(x)}\"")));
        sb.Append(']');
        if (t.MineOwed != "") sb.Append($",\"mine_owed\":\"{esc(t.MineOwed)}\"");
        sb.Append('}');
        return sb.ToString();
    }
}
