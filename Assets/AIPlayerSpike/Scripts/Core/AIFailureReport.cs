using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public sealed class FailureEntry { public string Skill, Key, Reason, Goal; public float At; }

public static class AIFailureText
{
    public const int ReasonChars = 300, LifeReasonChars = 200, MaxGroups = 12, MaxTrackedGroups = 64, MaxTargets = 3, MaxTrackedTargets = 512;
    public static string NumberShape(string text) => Regex.Replace(text ?? "", @"(?<!\d)-?\d+(?:\.\d+)?", "#");
    public static string NormalizeReason(string reason)
    {
        string s = reason ?? ""; int bag = s.IndexOf("· 가방", StringComparison.Ordinal); if (bag >= 0) s = s.Substring(0, bag);
        s = NumberShape(s); int pos = s.IndexOf("안 된 칸:", StringComparison.Ordinal);
        if (pos >= 0) { int start = pos + "안 된 칸:".Length; var parts = s.Substring(start).Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal); s = s.Substring(0, start) + " " + string.Join("; ", parts); }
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
    public static string ExtractTarget(string key, string reason)
    {
        var m = Regex.Match(reason ?? "", @"\(-?\d+\s*,\s*-?\d+\)"); if (m.Success) return m.Value;
        m = Regex.Match(key ?? "", @"-?\d+,-?\d+$"); if (m.Success) return "(" + m.Value + ")";
        string s = (key ?? "").Trim(); return s.Length > 48 ? s.Substring(0, 48) : s;
    }
    public static string TrimReason(string reason, int maxChars = ReasonChars)
    {
        string s = Regex.Replace(reason ?? "", @"[\r\n\t]+", " "); s = new string(s.Where(c => !char.IsControl(c)).ToArray()).Trim(); if (s.Length == 0) s = "사유 미기재";
        if (maxChars <= 0) return "";
        if (s.Length <= maxChars) return s;
        if (maxChars == 1) return "…";
        int cut = maxChars - 1; if (cut > 0 && char.IsHighSurrogate(s[cut - 1])) cut--;
        return s.Substring(0, cut) + "…";
    }
    public static string AppendLifeReason(string baseResult, bool failed, int confirmedWork, int requestedWork, string reason)
    {
        if (failed) return baseResult + " · 실패 이유: " + TrimReason(reason, LifeReasonChars);
        if (confirmedWork < requestedWork && ((reason ?? "").Contains("안 된 칸:") || (reason ?? "").Contains("실패"))) return baseResult + " · 일부 미완료 사유: " + TrimReason(reason, LifeReasonChars);
        return baseResult;
    }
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
    public void Add(string skill, string key, string reason, string goal, float now)
    {
        string groupKey = (skill ?? "") + "|" + AIFailureText.NormalizeKey(skill, key) + "|" + AIFailureText.NormalizeReason(reason);
        if (!_pending.TryGetValue(groupKey, out var g)) { if (_pending.Count >= AIFailureText.MaxTrackedGroups) { AddOverflow(_pendingOverflow, groupKey, 1, ref _pendingOverflowExtraCount); return; } g = new FailureGroup { GroupKey = groupKey, Skill = skill ?? "", FirstAt = now }; _pending.Add(groupKey, g); }
        g.Count++; g.LastAt = now; g.LastSeq = ++_seq; g.Reason = AIFailureText.TrimReason(reason); g.Goal = goal ?? ""; g.Target(AIFailureText.ExtractTarget(key, reason));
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
    public static string ToReportJson(IList<FailureGroup> groups, int moreGroups, int moreCount, float now, Func<string, string> esc)
    {
        if (groups.Count == 0 && moreGroups == 0 && moreCount == 0) return null; var rows = new List<string>();
        foreach (var g in groups) { var b = new StringBuilder(); b.Append("{\"skill\":\"").Append(esc(g.Skill)).Append("\",\"count\":").Append(g.Count).Append(",\"reason\":\"").Append(esc(g.Reason)).Append('"'); if (g.Targets.Count > 0) b.Append(",\"targets\":[").Append(string.Join(",", g.Targets.Select(t => "\"" + esc(t) + "\""))).Append(']'); if (g.ExtraTargets > 0) b.Append(",\"targets_more\":").Append(g.ExtraTargets); if (!string.IsNullOrEmpty(g.Goal)) b.Append(",\"goal\":\"").Append(esc(g.Goal)).Append('"'); b.Append(",\"last_ago_s\":").Append(Math.Max(0, (int)(now - g.LastAt)).ToString(CultureInfo.InvariantCulture)).Append('}'); rows.Add(b.ToString()); }
        if (moreGroups > 0 || moreCount > 0) rows.Add("{\"more_groups\":" + moreGroups + ",\"more_count\":" + moreCount + "}"); return "[" + string.Join(",", rows) + "]";
    }
    public static string SummaryText(IList<FailureGroup> groups, int maxGroups = 3, int reasonChars = 90) => string.Join("; ", groups.Take(maxGroups).Select(g => g.Skill + " " + g.Count + "회: " + AIFailureText.TrimReason(g.Reason, reasonChars)));
}
