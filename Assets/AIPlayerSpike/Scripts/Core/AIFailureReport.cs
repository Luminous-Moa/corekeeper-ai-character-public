using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public sealed class FailureEntry { public string Skill, Key, Reason, Goal; public float At; }

public static class AIFailureText
{
    public const int MaxGroups = 12, MaxTrackedGroups = 64, MaxTargets = 3, MaxTrackedTargets = 512;
    public static string NumberShape(string text) => Regex.Replace(text ?? "", @"(?<!\d)-?\d+(?:\.\d+)?", "#");
    public static string NormalizeReason(string reason)
    {
        string s = reason ?? ""; int bag = s.IndexOf("· 가방", StringComparison.Ordinal); if (bag >= 0) s = s.Substring(0, bag);
        s = NumberShape(s);
        return Regex.Replace(s, @"\s+", " ").Trim();
    }
    public static string NormalizeKey(string skillName, string key)
    {
        string s = key ?? ""; int p = s.IndexOfAny(new[] { '|', ';' }); if (p >= 0) s = s.Substring(0, p); s = NumberShape(s); return s.Length > 80 ? s.Substring(0, 80) : s;
    }
    public static string LifeRepeatKey(string branch, string mode, string item, string second, string where, string skillName)
    {
        return string.Join("|", branch ?? "", mode ?? "", Regex.Replace(item ?? "", @"#v\d+", ""), Regex.Replace(second ?? "", @"#v\d+", ""), NumberShape(where), skillName ?? "");
    }
    // the failed target: the tile the chosen action's key names, else the first tile of the reason (a walk's failure gives its reason
    // without the walk's facts here, AISkill.FailKey: those name the tiles reached and blocking, not the target)
    public static string ExtractTarget(string key, string reason)
    {
        var m = Regex.Match(key ?? "", @"-?\d+,-?\d+$"); if (m.Success) return "(" + m.Value + ")";
        m = Regex.Match(reason ?? "", @"\(-?\d+\s*,\s*-?\d+\)"); if (m.Success) return m.Value;
        string s = (key ?? "").Trim(); return s.Length > 48 ? s.Substring(0, 48) : s;
    }
    // the reason on one line, whole: line breaks and tabs as a space, other control characters gone; none: "사유 미기재"
    public static string CleanReason(string reason)
    {
        string s = Regex.Replace(reason ?? "", @"[\r\n\t]+", " "); s = new string(s.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return s.Length == 0 ? "사유 미기재" : s;
    }
    // partlyFailed: the skill says some of its targets failed (IFailureFacts.PartlyFailed)
    public static string AppendLifeReason(string baseResult, bool failed, int confirmedWork, int requestedWork, string reason, bool partlyFailed)
    {
        if (failed) return baseResult + " · 실패 이유: " + CleanReason(reason);
        if (confirmedWork < requestedWork && (partlyFailed || (reason ?? "").Contains("실패"))) return baseResult + " · 일부 미완료 사유: " + CleanReason(reason);
        return baseResult;
    }
}

// A skill that knows its failure as structure (the farm skill: TileFailures) gives the failure report, the life result and the
// repeat check that structure instead of a text they would cut again
public interface IFailureFacts
{
    string FailShape { get; }                     // the repeat key's and the report group's reason part (no tiles, no counts)
    IReadOnlyList<string> FailTargets { get; }    // every failed target "(x,y)" in order (null or empty: none known)
    string FailDetail { get; }                    // the reason without the skill's own count head (causes, tiles, bag change)
    string FailSummary { get; }                   // the causes in short ("가지 못함(길 없음), 막는 것 벽")
    bool PartlyFailed { get; }                    // some target failed
}

// The failure of a skill that gives no structure of its own, read from its reason: keyText is the reason as the keys read it (a
// walk's facts replaced by the walk's stable key, AISkill.FailKey), headText as the short repeat words read it (AISkill.FailHead)
public sealed class TextFailureFacts : IFailureFacts
{
    string _key, _reason, _keyText, _head;
    public static TextFailureFacts Of(string key, string reason, string keyText, string headText) => new TextFailureFacts { _key = key, _reason = reason ?? "", _keyText = keyText ?? reason ?? "", _head = headText ?? reason ?? "" };
    public string FailShape => AIFailureText.NormalizeReason(_keyText);
    public IReadOnlyList<string> FailTargets => new[] { AIFailureText.ExtractTarget(_key, _keyText) };
    public string FailDetail => _reason;
    public string FailSummary => AIFailureText.CleanReason(_head);
    public bool PartlyFailed => false;
}

// The tiles a run could not do, by cause: one cause once, its tiles after it in the order they failed, a tile once. A cause's
// tiles with the same detail are written together, the detail once after them; where the cause stood (the tiles reached closest
// and the tiles that blocked, gathered over the cause's tiles) once at the cause's end. The words are made from this structure,
// and the key too (Shape: the causes only — never the tiles, their number, the details or the places).
public sealed class TileFailures
{
    public const int MaxChars = 260;
    private sealed class Group
    {
        public string Key, Cause;
        public readonly List<string> Kinds = new List<string>();   // what was met, in words, each once (shown, never in the key)
        public readonly List<(string detail, List<string> tiles)> Parts = new List<(string, List<string>)>();
        public readonly List<(int x, int y)> Reached = new List<(int, int)>(), Blocking = new List<(int, int)>();
        public readonly List<string> Grounds = new List<string>();   // the failed tiles' grounds (GroundOf), each once (shown, never in the key)
        public string Shown => (Kinds.Count == 0 ? Cause : $"{Cause}(막는 것: {string.Join("·", Kinds)})") + (Grounds.Count == 0 ? "" : $"(땅 {string.Join("·", Grounds)})");
    }
    private readonly List<Group> _groups = new List<Group>();
    private readonly List<string> _tiles = new List<string>();
    private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.Ordinal);
    private readonly string _tileWord;
    // tileWord: what the coordinates are ("일굴 칸": the tiles to dig, not where the body stood)
    public TileFailures(string tileWord = "") { _tileWord = tileWord ?? ""; }
    // GroundOf: a failed tile's ground (null or "": not named); Added: called once per tile when it first fails (x, y, cause, detail)
    public Func<int, int, string> GroundOf;
    public Action<int, int, string, string> Added;
    public int Count => _tiles.Count;
    public IReadOnlyList<string> Tiles => _tiles;
    // reached: the tile the walk came closest to this tile's stand from; blocking: the tiles that stood between (both may be null);
    // key: what makes two tiles the same cause (null: the cause's words); kinds: what was met, in words joined by '·' (shown only)
    public void Add(int x, int y, string cause, string detail = "", (int x, int y)? reached = null, IEnumerable<(int x, int y)> blocking = null, string key = null, string kinds = null)
    {
        string tile = $"({x},{y})";
        if (!_seen.Add(tile)) return;
        _tiles.Add(tile);
        cause = string.IsNullOrEmpty(cause) ? "까닭 모름" : cause; detail = detail ?? "";
        key = string.IsNullOrEmpty(key) ? cause : key;
        var g = _groups.Find(q => q.Key == key);
        if (g == null) { g = new Group { Key = key, Cause = cause }; _groups.Add(g); }
        if (!string.IsNullOrEmpty(kinds)) foreach (var k in kinds.Split('·')) { string w = k.Trim(); if (w != "" && !g.Kinds.Contains(w)) g.Kinds.Add(w); }
        if (reached.HasValue && !g.Reached.Contains(reached.Value)) g.Reached.Add(reached.Value);
        if (blocking != null) foreach (var b in blocking) if (!g.Blocking.Contains(b)) g.Blocking.Add(b);
        string ground = GroundOf?.Invoke(x, y);
        if (!string.IsNullOrEmpty(ground) && !g.Grounds.Contains(ground)) g.Grounds.Add(ground);
        int at = g.Parts.FindIndex(p => p.detail == detail);
        if (at < 0) g.Parts.Add((detail, new List<string> { tile })); else g.Parts[at].tiles.Add(tile);
        Added?.Invoke(x, y, cause, detail);
    }
    public string Shape
    {
        get
        {
            var keys = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var g in _groups) keys.Add(AIFailureText.NumberShape(g.Key));
            return string.Join(" / ", keys);
        }
    }
    public string Summary() => string.Join(" / ", _groups.ConvertAll(g => g.Shown));
    // a few tiles as examples, the rest counted: "(23,7) (23,8) (23,9) 외 2칸"
    public const int PlaceShown = 3;
    static string Some(List<(int x, int y)> l)
    {
        var b = new StringBuilder();
        for (int i = 0; i < l.Count && i < PlaceShown; i++) b.Append(i == 0 ? "" : " ").Append('(').Append(l[i].x).Append(',').Append(l[i].y).Append(')');
        if (l.Count > PlaceShown) b.Append(" 외 ").Append(l.Count - PlaceShown).Append("칸");
        return b.ToString();
    }
    // where the cause stood, said once: "; 일굴 칸 옆 설 자리 쪽으로 가장 가까이 닿은 칸 (24,8) (24,9), 사이를 막는 칸 3곳: (23,7) (23,8) (23,9)"
    string Place(Group g)
    {
        var parts = new List<string>();
        if (g.Reached.Count > 0) parts.Add($"{(_tileWord == "" ? "목적지" : _tileWord + " 옆 설 자리")} 쪽으로 가장 가까이 닿은 칸 {Some(g.Reached)}");
        if (g.Blocking.Count > 0) parts.Add($"사이를 막는 칸 {g.Blocking.Count}곳: {Some(g.Blocking)}");
        return parts.Count == 0 ? "" : "; " + string.Join(", ", parts);
    }
    // "안 된 칸 6곳(일굴 칸 좌표) · 가지 못함: … — (21,9) (20,9): 세부; 닿은 칸 …, 막는 칸 … · 옆에 설 칸 없음 — (3,4)". Every cause and its
    // place are named; tiles and details go in while they fit maxChars, the rest of a cause as "외 n곳" (a detail that does not fit goes
    // whole, said as DetailOut when that fits; nothing is cut inside)
    public string Text(int maxChars = MaxChars)
    {
        if (_tiles.Count == 0) return "";
        string head = $"안 된 칸 {_tiles.Count}곳" + (_tileWord == "" ? "" : $"({_tileWord} 좌표)");
        var minimal = new List<string>();
        foreach (var g in _groups) minimal.Add($" · {g.Shown} — 외 {All(g)}곳{Place(g)}");
        int reserve = 0; foreach (var m in minimal) reserve += m.Length;
        var b = new StringBuilder(head);
        for (int gi = 0; gi < _groups.Count; gi++)
        {
            var g = _groups[gi];
            reserve -= minimal[gi].Length;
            string place = Place(g);
            int left = maxChars - b.Length - reserve - place.Length;   // what this cause's tiles and details may take
            int all = All(g), shown = 0;
            var text = new StringBuilder($" · {g.Shown} — ");
            bool room = true;
            for (int pi = 0; pi < g.Parts.Count && room; pi++)
            {
                var p = g.Parts[pi];
                string sep = pi == 0 ? "" : "; ";
                var tilesText = new StringBuilder(); int fit = 0;
                foreach (var t in p.tiles)
                {
                    string add = (fit == 0 ? sep : " ") + t;
                    if (text.Length + tilesText.Length + add.Length + MoreLen(all - shown - fit - 1) > left) { room = false; break; }
                    tilesText.Append(add); fit++;
                }
                if (fit == 0) break;
                text.Append(tilesText); shown += fit;
                if (p.detail != "")
                {
                    int space = left - text.Length - 2 - MoreLen(all - shown);
                    if (space >= p.detail.Length) text.Append(": ").Append(p.detail);
                    else if (space >= DetailOut.Length) text.Append(": ").Append(DetailOut);
                }
            }
            if (shown == 0) { b.Append(minimal[gi]); continue; }
            if (shown < all) text.Append($" 외 {all - shown}곳");
            b.Append(text).Append(place);
        }
        return b.ToString();
    }
    static int All(Group g) { int n = 0; foreach (var p in g.Parts) n += p.tiles.Count; return n; }
    static int MoreLen(int n) => n <= 0 ? 0 : $" 외 {n}곳".Length;
    public const string DetailOut = "(세부 생략)";
}

public sealed class FailureGroup
{
    public string GroupKey, Skill, Reason, Goal; public int Count, ExtraTargets; public float FirstAt, LastAt; internal long LastSeq;
    public readonly List<string> Targets = new List<string>();
    private readonly HashSet<string> _seenTargets = new HashSet<string>(StringComparer.Ordinal);
    internal void Target(string target) { if (string.IsNullOrEmpty(target) || _seenTargets.Contains(target) || _seenTargets.Count >= AIFailureText.MaxTrackedTargets) return; _seenTargets.Add(target); if (Targets.Count < AIFailureText.MaxTargets) Targets.Add(target); else ExtraTargets++; }
    internal void Merge(FailureGroup other)
    {
        Count += other.Count; FirstAt = Math.Min(FirstAt, other.FirstAt);
        if (other.LastAt > LastAt || (other.LastAt == LastAt && other.LastSeq >= LastSeq)) { LastAt = other.LastAt; LastSeq = other.LastSeq; Reason = other.Reason; Goal = other.Goal; }
        foreach (string target in other._seenTargets) Target(target);
    }
    internal FailureGroup Copy() { var g = new FailureGroup { GroupKey = GroupKey, Skill = Skill, Reason = Reason, Goal = Goal, Count = Count, FirstAt = FirstAt, LastAt = LastAt, LastSeq = LastSeq, ExtraTargets = ExtraTargets }; g.Targets.AddRange(Targets); foreach (string t in _seenTargets) g._seenTargets.Add(t); return g; }
}

public sealed class FailureReportBuffer
{
    private readonly Dictionary<string, FailureGroup> _pending = new Dictionary<string, FailureGroup>(StringComparer.Ordinal);
    private Dictionary<string, FailureGroup> _inFlight;
    private readonly Dictionary<string, int> _pendingOverflow = new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _inFlightOverflow = new Dictionary<string, int>(StringComparer.Ordinal);
    private int _pendingOverflowExtraCount, _inFlightOverflowExtraCount;
    private long _seq;
    public int PendingGroupCount => _pending.Count + _pendingOverflow.Count + (_pendingOverflowExtraCount > 0 ? 1 : 0);
    public int InFlightGroupCount => (_inFlight == null ? 0 : _inFlight.Count) + _inFlightOverflow.Count + (_inFlightOverflowExtraCount > 0 ? 1 : 0);
    private static void AddOverflow(Dictionary<string, int> overflow, string key, int count, ref int extraCount)
    {
        if (overflow.TryGetValue(key, out var existing)) overflow[key] = existing + count;
        else if (overflow.Count < 512) overflow.Add(key, count);
        else extraCount += count;
    }
    // facts: the skill's failure as structure (null: read from the reason text) — the reason part of the key and every target
    public void Add(string skill, string key, string reason, string goal, float now, IFailureFacts facts = null)
    {
        string groupKey = (skill ?? "") + "|" + AIFailureText.NormalizeKey(skill, key) + "|" + (facts?.FailShape ?? AIFailureText.NormalizeReason(reason));
        if (!_pending.TryGetValue(groupKey, out var g)) { if (_pending.Count >= AIFailureText.MaxTrackedGroups) { AddOverflow(_pendingOverflow, groupKey, 1, ref _pendingOverflowExtraCount); return; } g = new FailureGroup { GroupKey = groupKey, Skill = skill ?? "", FirstAt = now }; _pending.Add(groupKey, g); }
        g.Count++; g.LastAt = now; g.LastSeq = ++_seq; g.Reason = AIFailureText.CleanReason(reason); g.Goal = goal ?? "";
        if (facts?.FailTargets != null && facts.FailTargets.Count > 0) foreach (var t in facts.FailTargets) g.Target(t);
        else g.Target(AIFailureText.ExtractTarget(key, reason));
    }
    private static List<FailureGroup> Sorted(IEnumerable<FailureGroup> groups) => groups.OrderByDescending(g => g.Count).ThenByDescending(g => g.LastAt).ThenBy(g => g.GroupKey, StringComparer.Ordinal).ToList();
    public List<FailureGroup> Take(out int moreGroups, out int moreCount)
    {
        if (_inFlight != null) Lost(); _inFlight = new Dictionary<string, FailureGroup>(_pending, StringComparer.Ordinal); _pending.Clear();
        foreach (var pair in _pendingOverflow) _inFlightOverflow.Add(pair.Key, pair.Value); _pendingOverflow.Clear(); _inFlightOverflowExtraCount = _pendingOverflowExtraCount; _pendingOverflowExtraCount = 0;
        var all = Sorted(_inFlight.Values); moreGroups = _inFlightOverflow.Count + (_inFlightOverflowExtraCount > 0 ? 1 : 0) + Math.Max(0, all.Count - AIFailureText.MaxGroups); moreCount = _inFlightOverflow.Values.Sum() + _inFlightOverflowExtraCount + all.Skip(AIFailureText.MaxGroups).Sum(g => g.Count); return all.Take(AIFailureText.MaxGroups).ToList();
    }
    public void Answered() { _inFlight = null; _inFlightOverflow.Clear(); _inFlightOverflowExtraCount = 0; }
    public void Lost()
    {
        if (_inFlight == null) return;
        foreach (var pair in _inFlight) { if (_pending.TryGetValue(pair.Key, out var g)) g.Merge(pair.Value); else if (!_pendingOverflow.ContainsKey(pair.Key) && _pending.Count < AIFailureText.MaxTrackedGroups) _pending.Add(pair.Key, pair.Value); else AddOverflow(_pendingOverflow, pair.Key, pair.Value.Count, ref _pendingOverflowExtraCount); }
        foreach (var pair in _inFlightOverflow) { if (_pending.TryGetValue(pair.Key, out var g)) g.Count += pair.Value; else AddOverflow(_pendingOverflow, pair.Key, pair.Value, ref _pendingOverflowExtraCount); }
        _pendingOverflowExtraCount += _inFlightOverflowExtraCount; Answered();
    }
    public List<FailureGroup> PeekAll()
    {
        var all = new Dictionary<string, FailureGroup>(StringComparer.Ordinal); if (_inFlight != null) foreach (var p in _inFlight) all[p.Key] = p.Value.Copy();
        foreach (var p in _pending) { if (all.TryGetValue(p.Key, out var g)) g.Merge(p.Value); else all[p.Key] = p.Value.Copy(); } return Sorted(all.Values);
    }
    public void Clear() { _pending.Clear(); _pendingOverflow.Clear(); _pendingOverflowExtraCount = 0; Answered(); }
    // recent_failures: the groups' reasons together within ReportReasonsBudget — over it the oldest groups go whole (counted in
    // more_groups / more_count), the newest always stays
    public const int ReportReasonsBudget = AIFailureText.MaxGroups * 300;
    public static string ToReportJson(IList<FailureGroup> groups, int moreGroups, int moreCount, float now, Func<string, string> esc)
    {
        if (groups.Count == 0 && moreGroups == 0 && moreCount == 0) return null; var rows = new List<string>();
        var shown = new List<FailureGroup>(groups);
        while (shown.Count > 1 && shown.Sum(g => (g.Reason ?? "").Length) > ReportReasonsBudget)
        {
            var old = shown.OrderBy(g => g.LastAt).ThenBy(g => g.LastSeq).First();
            shown.Remove(old); moreGroups++; moreCount += old.Count;
        }
        foreach (var g in shown) { var b = new StringBuilder(); b.Append("{\"skill\":\"").Append(esc(g.Skill)).Append("\",\"count\":").Append(g.Count).Append(",\"reason\":\"").Append(esc(g.Reason)).Append('"'); if (g.Targets.Count > 0) b.Append(",\"targets\":[").Append(string.Join(",", g.Targets.Select(t => "\"" + esc(t) + "\""))).Append(']'); if (g.ExtraTargets > 0) b.Append(",\"targets_more\":").Append(g.ExtraTargets); if (!string.IsNullOrEmpty(g.Goal)) b.Append(",\"goal\":\"").Append(esc(g.Goal)).Append('"'); b.Append(",\"last_ago_s\":").Append(Math.Max(0, (int)(now - g.LastAt)).ToString(CultureInfo.InvariantCulture)).Append('}'); rows.Add(b.ToString()); }
        if (moreGroups > 0 || moreCount > 0) rows.Add("{\"more_groups\":" + moreGroups + ",\"more_count\":" + moreCount + "}"); return "[" + string.Join(",", rows) + "]";
    }
    // the first maxGroups groups with their reasons whole; the groups after them counted
    public static string SummaryText(IList<FailureGroup> groups, int maxGroups = 3)
        => string.Join("; ", groups.Take(maxGroups).Select(g => g.Skill + " " + g.Count + "회: " + AIFailureText.CleanReason(g.Reason)))
           + (groups.Count > maxGroups ? $"; 그 밖의 실패 묶음 {groups.Count - maxGroups}개" : "");
}
