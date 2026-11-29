// AIReportSlim (Core) — 보고 줄이기 M1 (work/2026-11/2026-11-15-기억앞단-전호출/design.md 4절, 지시
// work/2026-11/2026-11-16-보고줄이기-M1B3/brief.md). Behind AITestSwitches.ReportSlim (기본 켬 2026-11-17; AIPlayers/reportslim.off turns it off, SwitchOn):
// the upper LLM's report keeps the state now and a short recent part of each piling record; the rest is one count line
// "(… N개 더 있음 — 기억 검색으로)" (the memory graph and the front bring the older records). Off: nothing here runs and
// every report field is the bytes it was (the off path of each caller is its old code).
// The rules of the design's table 4-1 (the JS emulation of the measure tools, measure/tools/lib/slim.mjs, uses the same
// caps and count-line words):
//   places            ore: the nearest SlimOreNear of each kind + a count line per kind; water: the nearest SlimWaterNear + a
//                     count line (AIPlaces.Pick slim); fixed lines, chests, stations, pots: all
//   experience.recent the last ExpSlim.RecentLast + those ended within RecentPlaySec play seconds + the last RecentKeyLast of the
//                     goal now / the last goal (ExpReport.Build slim)
//   experience.by_goal PickKeys 1–4 (the goal now, standing blocks, worth a retry, blocked or downs in 3 play hours) + the
//                     keys of the plan's steps and the extra items, ExpSlim.ByGoalCap at most; 5–6 counted only
//   chat              every new line + the last AIChatLog.SlimLast + host lines to me within SlimHostSec + the open host orders' lines
//                     (AIChatLog.ReportJson slim)
//   expedition_observation the field observation's nearest FieldNear + the goal / plan / extra items' targets (ItemNear each) + the last
//                     item (closing sentences); the work log's current step + its last WorkLast earlier steps (Expedition)
//   recent_fights     the last AIFightLog.SlimLast + those ended within SlimSec (AIFightLog.ReportJson slim)
//   recent_downs      the last DownsLast + those within DownsSec wall seconds + the latest down's place (Downs)
// 검수 K1: the lists kept oldest first (chat, recent_fights, recent_downs) carry no count line — the report says how many went
// beside them (chat_more, recent_fights_more, recent_downs_more, only when some went), so their last element is the latest
// record for every reader (select-retrieve downsNear, the memory front).
// The report says it is slim by its first field after trigger, "report_slim":true (Field): the bridge then does not cut
// its lists (select.mjs) and adds the brief's paragraph about it (brief-slim.md).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

public static class AIReportSlim
{
    public const string Field = "\"report_slim\":true,";
    // the switch (AITestSwitches.Refresh): reportslim.off wins, then reportslim.on, else the default (ReportSlimDefaultOn, on)
    public static bool SwitchOn(bool defaultOn, bool onFile, bool offFile) => !offFile && (onFile || defaultOn);
    // the caps of the other parts live beside their code (tools compile those files without this one): AIPlaces.SlimOreNear /
    // SlimWaterNear, ExpSlim.RecentLast / RecentPlaySec / RecentKeyLast / ByGoalCap, AIChatLog.SlimLast / SlimHostSec,
    // AIFightLog.SlimLast / SlimSec
    public const int FieldNear = 10, WorkLast = 5, ItemNear = 10;
    public const int DownsLast = 3;
    public const double DownsSec = 1800;
    // 검수 K2: the bridge's repeated-down fact (select-retrieve.mjs downsNear: DOWN_RADIUS, DOWN_RECENT_H) counts the downs
    // within these tiles of the latest down and these hours before it; the slim list keeps them all, so the count stays.
    // select-review checks the two values against select-retrieve.mjs.
    public const double DownsNearRadius = 6, DownsNearHours = 24;
    public const string FieldMark = "마지막 현장 관측", WorkMark = "원정 채집 작업 기록", FieldHeadEnd = "이후 상태는 재확인) ";
    // 검수 G1: the field after the work log in AIExpedition.Report (the current step's own text has "; " in it)
    public const string WorkEnd = "; 명시 수량 조건";

    // the count line of a cut list ("what" names its items; ExpSlim.More is the one wording)
    public static string More(int n, string what) => ExpSlim.More(n, what);

    // indexes 0..count-1 kept: the last `last` and those `also` says yes to, in order
    public static List<int> LastAnd(int count, int last, Func<int, bool> also)
    {
        var r = new List<int>();
        for (int i = 0; i < count; i++) if (i >= count - last || also != null && also(i)) r.Add(i);
        return r;
    }

    // recent_downs lines ("yyyy-MM-dd HH:mm:ss (x,z) cause", oldest first, AIDownCause.ReportLine): the last DownsLast,
    // those within DownsSec of now (the lines' own local wall time) and (검수 K2) those within DownsNearRadius tiles of the
    // latest down and DownsNearHours before it. more: how many went (검수 K1: the report says it beside the list,
    // recent_downs_more, so the list's last element stays the latest down)
    public static List<string> Downs(List<string> lines, DateTime now, out int more)
    {
        more = 0;
        if (lines == null) return new List<string>();
        int li = -1; double lx = 0, ly = 0; DateTime lat = default;
        for (int i = lines.Count - 1; i >= 0 && li < 0; i--) if (Spot(lines[i], out lx, out ly) && Wall(lines[i], out lat)) li = i;
        var keep = LastAnd(lines.Count, DownsLast, i => Wall(lines[i], out var at) && ((now - at).TotalSeconds <= DownsSec && at <= now.AddSeconds(60)
            || li >= 0 && Spot(lines[i], out double x, out double y) && Math.Sqrt((x - lx) * (x - lx) + (y - ly) * (y - ly)) <= DownsNearRadius && (lat - at).TotalHours <= DownsNearHours && at <= lat));
        var r = new List<string>();
        foreach (int i in keep) r.Add(lines[i]);
        more = lines.Count - keep.Count;
        return r;
    }
    private static readonly Regex SpotRx = new Regex(@"^\S+ \S+ \((-?[\d.]+),(-?[\d.]+)\)");
    private static bool Spot(string line, out double x, out double y)
    {
        x = y = 0;
        var m = SpotRx.Match(line ?? "");
        return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out x) && double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out y);
    }
    private static bool Wall(string line, out DateTime at)
    {
        at = default;
        return line != null && line.Length >= 19 && DateTime.TryParseExact(line.Substring(0, 19), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out at);
    }

    // The experience keys the plan's steps and the extra goals name (by_goal keeps them past the 1–4 order). steps: (do
    // word, item) of each plan step; extra: the extra goals' items (a gather and a craft key each).
    public static List<string> PinKeys(IEnumerable<(string doWord, string item)> steps, IEnumerable<string> extra)
    {
        var r = new List<string>();
        void Add(string k) { if (!string.IsNullOrEmpty(k) && !r.Contains(k)) r.Add(k); }
        if (steps != null)
            foreach (var (d, it) in steps)
                if (AIGoalKinds.TryWire(d ?? "", out var kind)) Add(AIGoalKinds.ExperienceKey(kind, it ?? "", !string.IsNullOrEmpty(it)));
        if (extra != null)
            foreach (var it in extra)
                if (!string.IsNullOrEmpty(it)) { Add(AIGoalKinds.ExperienceKey(GoalKind.Gather, it, true)); Add(AIGoalKinds.ExperienceKey(GoalKind.Craft, it, true)); }
        return r;
    }

    private static readonly Regex DistRx = new Regex(@"\) (\d+(?:\.\d+)?)칸|, (\d+(?:\.\d+)?)칸");
    private static double Dist(string s)
    {
        var m = DistRx.Match(s ?? "");
        if (!m.Success) return 1e9;
        string v = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
        return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : 1e9;
    }
    private static bool Names(string s, string item)
        => !string.IsNullOrEmpty(s) && !string.IsNullOrEmpty(item) && Regex.IsMatch(s, $"(?<![A-Za-z]){Regex.Escape(item)}(?![A-Za-z])");

    // expedition_observation (AIExpedition.Report's text). The work log "원정 채집 작업 기록 지금: … / 지난 단계 … / …;" keeps
    // its current step and its last WorkLast earlier steps (a count line before them); the field observation "마지막 현장
    // 관측(<where>, 이후 상태는 재확인) <item> / <item> / …" keeps its head, the FieldNear nearest items, the items naming one
    // of `items` (goal, plan steps, extra; the nearest ItemNear of each item) and the last item (it ends with the closing
    // sentences); before the last, the count line and, for each goal item with targets left out, "(그중 <item> 대상 N개)". Text it cannot read in this shape comes back as it is.
    public static string Expedition(string text, ICollection<string> items)
    {
        if (string.IsNullOrEmpty(text)) return text;
        int at = text.IndexOf(FieldMark, StringComparison.Ordinal);
        string head = at < 0 ? text : text.Substring(0, at), field = at < 0 ? "" : text.Substring(at);
        // the work log
        int w = head.IndexOf(WorkMark, StringComparison.Ordinal);
        if (w >= 0)
        {
            // 검수 G1: the log ends at the next field (the current step's text "지금: <goal>; 출처 …; …" has "; " in it); a piece
            // not starting "지난 단계 " belongs to the one before (a " / " inside the current step's text)
            int start = w + WorkMark.Length, end = head.IndexOf(WorkEnd, start, StringComparison.Ordinal);
            string body = end < 0 ? "" : head.Substring(start, end - start);
            var work = new List<string>();
            if (body.Trim().Length > 0)
                foreach (var piece in body.Trim().Split(new[] { " / " }, StringSplitOptions.None))
                    if (work.Count > 0 && !piece.StartsWith("지난 단계 ", StringComparison.Ordinal)) work[work.Count - 1] += " / " + piece; else work.Add(piece);
            var earlier = new List<int>();
            for (int i = 0; i < work.Count; i++) if (work[i].StartsWith("지난 단계 ", StringComparison.Ordinal)) earlier.Add(i);
            if (earlier.Count > WorkLast)
            {
                var drop = new HashSet<int>(earlier.GetRange(0, earlier.Count - WorkLast));
                var kept = new List<string>();
                bool marked = false;
                for (int i = 0; i < work.Count; i++)
                {
                    if (drop.Contains(i)) continue;
                    if (!marked && earlier.Contains(i)) { kept.Add(More(drop.Count, "지난 단계")); marked = true; }
                    kept.Add(work[i]);
                }
                head = head.Substring(0, start) + " " + string.Join(" / ", kept) + (end < 0 ? "" : head.Substring(end));
            }
        }
        if (field.Length > 0)
        {
            int h = field.IndexOf(FieldHeadEnd, StringComparison.Ordinal);
            if (h >= 0)
            {
                string fhead = field.Substring(0, h + FieldHeadEnd.Length);
                var fi = new List<string>(field.Substring(h + FieldHeadEnd.Length).Split(new[] { " / " }, StringSplitOptions.None));
                if (fi.Count > FieldNear + 1)
                {
                    var keep = new HashSet<int> { fi.Count - 1 };
                    var order = new List<int>();
                    for (int i = 0; i < fi.Count - 1; i++) order.Add(i);
                    order.Sort((a, b) => { int c = Dist(fi[a]).CompareTo(Dist(fi[b])); return c != 0 ? c : a.CompareTo(b); });
                    for (int k = 0; k < order.Count && k < FieldNear; k++) keep.Add(order[k]);
                    // HEAD 결정 (2026-11-16): each goal / plan / extra item keeps its nearest ItemNear targets; the rest of them counted
                    var names = new List<string>();
                    if (items != null) foreach (var it in items) if (!string.IsNullOrEmpty(it) && !names.Contains(it)) names.Add(it);
                    names.Sort(StringComparer.Ordinal);
                    var byItem = new List<(string item, List<int> hits)>();
                    foreach (var it in names)
                    {
                        var hits = new List<int>();
                        foreach (int i in order) if (Names(fi[i], it)) hits.Add(i);
                        for (int k = 0; k < hits.Count && k < ItemNear; k++) keep.Add(hits[k]);
                        byItem.Add((it, hits));
                    }
                    if (keep.Count < fi.Count)
                    {
                        var kept = new List<string>();
                        for (int i = 0; i < fi.Count; i++)
                        {
                            if (i == fi.Count - 1)
                            {
                                // 검수 S1: one count of what went, then each goal item's part of it ("그중", not added on top)
                                kept.Add(More(fi.Count - keep.Count, "관측 대상"));
                                foreach (var (it, hits) in byItem) { int rest = hits.Count(x => !keep.Contains(x)); if (rest > 0) kept.Add($"(그중 {it} 대상 {rest}개)"); }
                            }
                            if (keep.Contains(i)) kept.Add(fi[i]);
                        }
                        field = fhead + string.Join(" / ", kept);
                    }
                }
            }
        }
        return head + field;
    }
}
