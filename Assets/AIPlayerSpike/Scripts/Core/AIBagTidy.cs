// AIBagTidy — 안 쓰는 물건 정리 (2026-11-17-안쓰는물건정리 design.md 개정 3.4; session 코어키퍼-AI-캐릭터): the
// rules of the bag tidy the LLM names (묶음 ① X0~X2b). Unity-free (core-tests BAGTIDY). The game side is AIShare.cs (the bag rows,
// the tidy steps), AIPlanner*.cs (when they go in, the answer's "stash", the 정리 전용 대기 ⑥) and AIPlanReport.cs (tidy_ask).
using System;
using System.Collections.Generic;

public static partial class AIBagTidy
{
    // Movement fill-crossing hint constant kept for callers.
    public const string MoveHint = "이동은 물·구덩이를 가방의 블록(다리가 있으면 다리)으로 메우고 지나갈 수 있다. 기지 안 물은 메우지 않는다. 블록이 모자라면 그 사실이 온다.";
    public const int BagChars = 400, SoonChars = 200, StoredChars = 150;
    public const int PutChars = 200;
    public const int KeptChars = 200;
    public static string KeptJson(string line, Func<string, string> esc) => string.IsNullOrEmpty(line) ? "" : $"\"stash_kept\":\"{esc(line)}\",";
    public static string PutPart(IList<Row> put, Func<string, string> esc) => put != null && put.Count > 0 ? $"\"put\":\"{esc(Line(put, PutChars))}\"" : "";
    public static string PutTopJson(IList<Row> put, Func<string, string> esc) => put != null && put.Count > 0 ? $"\"tidy_put\":\"{esc(Line(put, PutChars))}\"," : "";
    public const float SigSeconds = 1800f;

    // one row of the bag / soon line: "<item> <n>→<chest> (<word>)" and " (남은 단계가 씀)" when the rest of the plan uses it
    public sealed class Row { public string Item = "", To = "", Word = ""; public int N; public bool Rest; }
    public static string RowText(Row r) => $"{r.Item} {r.N}→{(r.To == "" ? "상자 없음" : r.To)}{(r.Word == "" ? "" : $" ({r.Word})")}{(r.Rest ? " (남은 단계가 씀)" : "")}";
    // the rows joined by " · " within cap; the rest said as " 외 n가지"
    public static string Line(IList<Row> rows, int cap)
    {
        if (rows == null || rows.Count == 0) return "";
        var parts = new List<string>(); int len = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            string t = RowText(rows[i]); int add = (parts.Count > 0 ? 3 : 0) + t.Length;
            if (parts.Count > 0 && len + add + (i < rows.Count - 1 ? 8 : 0) > cap) return string.Join(" · ", parts) + $" 외 {rows.Count - i}가지";
            parts.Add(t); len += add;
        }
        return string.Join(" · ", parts);
    }
    // the bag line's signature: the items and counts (not the chests: a chest's role changing alone does not ask again)
    public static string Sig(IList<Row> rows)
    {
        var l = new List<string>(); if (rows != null) foreach (var r in rows) l.Add(r.Item + ":" + r.N);
        l.Sort(string.CompareOrdinal); return string.Join(",", l);
    }
    // the word of a kind in the lines and events (2-1: objectType, a station, a bomb …)
    public static string KindWord(ShareKind k, string item, string objectType)
    {
        switch (k)
        {
            case ShareKind.Food: return "음식";
            case ShareKind.Healing: return "회복약";
            case ShareKind.Seed: return "씨앗";
            case ShareKind.Station: return "시설";
            case ShareKind.Chest: return "상자";
            case ShareKind.Explosive: return "폭탄";
            case ShareKind.Torch: return "횃불";
            case ShareKind.Special:
                if (item == AIGraveRules.GraveItem) return "묘비석";
                return objectType == "KeyItem" ? "열쇠" : objectType == "Pet" ? "펫" : "고유 부품";
            case ShareKind.Other: return item != null && item.Contains("Potion") ? "효과 물약" : "";
            default: return "";
        }
    }
    // stored_special: "상자에 넣은 귀한 물건: <item> <n> → chest:<ID>@x,y · … (꺼내려면 take)", 150 chars at most ("" none)
    public static string StoredLine(IList<(string item, int n, string where)> found)
    {
        if (found == null || found.Count == 0) return "";
        const string head = "상자에 넣은 귀한 물건: ", tail = " (꺼내려면 take)";
        var parts = new List<string>(); int len = head.Length + tail.Length;
        foreach (var f in found)
        {
            string t = $"{f.item} {f.n} → {f.where}";
            if (parts.Count > 0 && len + 3 + t.Length > StoredChars) break;
            parts.Add(t); len += (parts.Count > 1 ? 3 : 0) + t.Length;
        }
        return head + string.Join(" · ", parts) + tail;
    }
    // the event of a stash answer (4-3): "stash: A 전부·B 1개 남김 받음 / C 거절(장비는 gear로)"
    public static string StashEvent(IList<(string item, int keep)> taken, IList<(string item, string why)> refused)
    {
        var a = new List<string>(); if (taken != null) foreach (var t in taken) a.Add(t.keep == 0 ? $"{t.item} 전부" : t.keep < 0 ? $"{t.item} {AIBagStash.Words(t.keep)}" : $"{t.item} {t.keep}개 남김");
        var r = new List<string>(); if (refused != null) foreach (var x in refused) r.Add($"{x.item} 거절({x.why})");
        if (a.Count == 0 && r.Count == 0) return null;
        return "stash: " + (a.Count > 0 ? string.Join("·", a) + " 받음" : "") + (a.Count > 0 && r.Count > 0 ? " / " : "") + string.Join(", ", r);
    }
}
