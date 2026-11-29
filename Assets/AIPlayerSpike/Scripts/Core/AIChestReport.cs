// 기지 공용 상자 분류 정리 K6 (2026-11-16, work/2026-11/2026-11-15-상자분류정리/design.md 6장 · 7-2 K6 · 8-1 39 ~ 41, 검수 review-k6): what the LLM
// sees of the roles — Unity-free (core-tests SORT-K6). The game side (AIShare.ChestReport.cs) builds a ChestTeamView only while chestsort is
// active, the main base is Full, its table Live and its roles made (the same condition as K5's roled picks); off the view is null and
// team.base is byte for byte as before (AIShareBoard.BuildTeam takes the old path).
//   - one head line (AIChestSort.RuleLine): the rule, always '본 기지' (검수 F1 · F2), then the main base's chest counts "빈 상자 8[ / 못 본 상자
//     n]" (검수 L1, HEAD 결정: no free slots per group — every chest part says its own 'a/b'), then the host words only when this report's
//     events have a '호스트 요청' store: / share_place: / share_craft: line (N5)
//   - the chest tags: "[광물] chest:…" ahead of a role chest's part of the main base's table row ([광물2], a bundle [광물·블록·재료], [뺌]);
//     a spare has none
// The head line comes before every base line; its chars are taken off the base budget before FitTeam (검수 L2: measured, 8장 of impl-k6).
using System;
using System.Collections.Generic;
using System.Text;

public sealed class ChestTeamView
{
    public Dictionary<string, string> Tags = new Dictionary<string, string>(StringComparer.Ordinal);   // chest key → "[광물]"
    public string Counts = "";      // "빈 상자 8" / "빈 상자 8 / 못 본 상자 1"
    public bool HostEvent;          // this report's events have a host request's chest line (N5)
    public bool RouteOn = true;     // the build routes the stores (K5): '(지목 무시)' is true
    public bool Unused;             // 안 쓰는 물건 정리 X3 (결정 Q8): unused active and a [안 씀] chest here — the rule line tells what it is
}

public static class AIChestReport
{
    static readonly string[] HostHeads = { "store: ", "share_place: ", "share_craft: " };

    // N5: a host request's chest line among this report's events (K3's share_place / share_craft, K5's store)
    public static bool HostEvent(IEnumerable<string> events)
    {
        if (events == null) return false;
        foreach (var e in events)
        {
            if (string.IsNullOrEmpty(e) || e.IndexOf("호스트 요청", StringComparison.Ordinal) < 0) continue;
            foreach (var h in HostHeads) if (e.StartsWith(h, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    // a chest's tag: its role label ([광물], [광물2], [광물·블록·재료], [뺌]); "" for a spare or a chest the roles do not know
    public static string Tag(ChestRoleTable t, string key)
    {
        if (t == null || key == null || t.Get(key) == null) return "";
        string l = t.Label(key);
        return l == "여분" ? "" : l;
    }
    public static Dictionary<string, string> Tags(IList<SortChest> rows, ChestRoleTable t)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        if (rows == null || t == null) return d;
        foreach (var c in rows) { if (c == null) continue; string g = Tag(t, c.Key); if (g != "") d[c.Key] = g; }
        return d;
    }

    // 검수 L1: the main base's chest counts — opened, empty, not keep; not seen (not keep)
    public static string Counts(IList<SortChest> rows, ChestRoleTable t)
    {
        if (rows == null) return "";
        int empty = 0, unseen = 0;
        foreach (var c in rows) { if (c == null || t != null && t.Keep(c.Key)) continue; if (c.Empty) empty++; if (!c.Opened) unseen++; }
        var sb = new StringBuilder("빈 상자 ").Append(empty);
        if (unseen > 0) sb.Append(" / 못 본 상자 ").Append(unseen);
        return sb.ToString();
    }

    // the view of the main base's roles (null: nothing to say — the team field as before)
    public static ChestTeamView View(IList<SortChest> rows, ChestRoleTable t, IEnumerable<string> events, bool routeOn = true)
    {
        if (rows == null || t == null || !t.Assigned || !t.Roled) return null;
        bool unused = false; foreach (var c in rows) if (c != null && t.IsUnused(c.Key)) { unused = true; break; }   // X3: off (UnusedOn false) never
        return new ChestTeamView { Tags = Tags(rows, t), Counts = Counts(rows, t), HostEvent = HostEvent(events), RouteOn = routeOn, Unused = unused };
    }

    // the head line alone
    public static string Head(ChestTeamView v) => v == null ? "" : AIChestSort.RuleLine(true, true, v.HostEvent, v.RouteOn, v.Counts, v.Unused);

    // BuildTeam's part: the main base's table chest row gets the tags; the head lines (one: the rule line with the counts)
    public static List<string> Apply(List<TeamBaseRow> rows, ChestTeamView v)
    {
        var head = new List<string>();
        if (v == null || rows == null) return head;
        foreach (var r in rows)
        {
            if (r == null || !r.Chest || r.Outpost || !r.Table) continue;
            foreach (var it in r.Items) it.Tag = v.Tags.TryGetValue(it.Key, out var tag) ? tag : "";
        }
        string rule = Head(v);
        if (rule != "") head.Add(rule);
        return head;
    }
}
