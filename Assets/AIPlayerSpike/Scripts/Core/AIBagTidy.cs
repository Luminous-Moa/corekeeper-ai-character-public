// AIBagTidy — 안 쓰는 물건 정리 (2026-11-17-안쓰는물건정리 design.md 개정 3.4; session 코어키퍼-AI-캐릭터): the
// rules of the bag tidy the LLM names (묶음 ① X0~X2b). Unity-free (core-tests BAGTIDY). The game side is AIShare.cs (the bag rows,
// the tidy steps), AIPlanner*.cs (when they go in, the answer's "stash", the 정리 전용 대기 ⑥) and AIPlanReport.cs (tidy_ask).
using System;
using System.Collections.Generic;

public static class AIBagTidy
{
    // ---------------------------------------------------------------- X2b: what the report says (design 2-4 · 2-8 · 4-2 · 4-3)
    // tidy_ask.how (the bag part; the gear sentence HowGear with 묶음 ② X6). Its head says it goes before brief.md's bag_storable (검수 M6:
    // the brief keeps its bytes)
    public const string How = HowBag + " " + HowTail;
    public const string HowBag = "켬: 이 칸이 bag_storable 설명보다 앞섬. 답 \"stash\":{\"이름\":true(넣음)|false(넣지 않음)|남길 수}는 계획이 끝나도 60분 지킴(다음 stash가 같은 이름을 덮어씀). bag은 말하지 않으면 가방에 둠. soon은 말하지 않으면 곧 넣음. 재료·블록·씨앗·상자·폭탄과 bag·soon에 없는 나머지(장비 제외)는 코드가 넣음(남은 단계가 쓰는 것·이 계획이 꺼낸 것은 둠; 이미 넣은 것은 take).";
    public const string HowTail = "답하지 않은 것은 30분 뒤 한 번 더 물음.";
    // 묶음 ② X6 (design 4-2): the gear sentence — only in a report that carries gear lines (묶음 ③ X7a · X7b move the marks: the '표시만 받음' words gone)
    // unusedfix-8b (review-gear-judgement.md 5장 1, 사용자 '장비 판단 문구 강화' · 2026-11-20 '부정형 규칙 말고 사실로 판단'): what each answer does,
    // nothing more — keep = as it is (no '내가 씀': a chest piece's keep is 'stays'), share = into the gear chest, unused = into [안 씀]; a chest
    // piece: keep / unused (share reads as keep). The last sentence is the knowledge graph's rules r:gear-broken (내구 0: 효과·세트 효과 없음,
    // 수리하면 돌아옴) and r:repair-scrap (분해 및 수리 작업대, 폐품 조각만), said in the positive form. No judging rule ('~이면 unused 아님') any more.
    public const string HowGear = "장비 \"gear\":{\"u1\":\"keep\"|\"share\"|\"unused\"}: keep=그대로 둠(가방 조각은 내가 가짐), share=장비 상자로 옮김(다른 멤버가 꺼내 씀), unused=[안 씀] 상자로 옮김(누구나 꺼내 씀). 상자 조각: keep=그대로 둠(누구나 꺼내 씀), unused=[안 씀]으로 옮김(share는 keep과 같음). 부서진(내구 0) 장비는 분해 및 수리 작업대에서 폐품 조각으로 수리하면 효과·세트 효과가 돌아옴.";
    // the how of one report: the bag part with bag / soon lines, the gear part with gear lines (a switch off: its part never), the tail once
    public static string HowOf(bool bag, bool gear) => (bag ? HowBag + " " : "") + (gear ? HowGear + " " : "") + HowTail;
    // 재검수 3 중요-1: the how a tidy_ask carries — no gear lines: How; gear lines: HowGear, with HowBag when bag / soon or put rows ride too
    // crossfill 합침 (2026-11-25): blockKeep picks crossfill's block words (HowFor(bool) · HowOf(.., blockKeep); off: the bytes of before)
    public static string HowFor(int gearLines, bool bagOrSoon, bool put, bool blockKeep = false) => gearLines == 0 ? HowFor(blockKeep) : HowOf(bagOrSoon || put, true, blockKeep);
    // stash_hint (2-4, 200 chars at most)
    public const string StashHint = "켬: 이 안내가 bag_storable보다 앞섬. 계획 답에 \"stash\":{\"물건\":true(넣음)|false(넣지 않음)|남길 수}를 주면 본 기지 정리 때 따름(계획이 끝나도 60분). 장비 제외. 음식·회복약·시설 말고는(재료·횃불·씨앗·상자·폭탄·고유 부품·열쇠·펫·묘비석 등) 말하지 않으면 넣음. 이미 넣은 것은 take로.";
    // crossfill X5 (2026-11-24 물건너기 설계 5절 · 12절 2, M6): with blockkeep on (AIPlayers/blockkeep.on) the bag part and the hint say the 200
    // blocks carried for crossing — chosen here by the switch (off: the constants above, byte for byte); brief.md is not changed (X8)
    // 가방 남김 합침 (2026-11-25): the on texts carry the bag-keep meanings too — the stash life past the plan (D5), the kinds put by default
    // (seeds · chests · bombs · Other), the plan's takes kept — besides crossfill's 200 blocks
    public const string HowBagKeep = "켬: 이 칸이 bag_storable 설명보다 앞섬. 답 \"stash\":{\"이름\":true(넣음)|false(넣지 않음)|남길 수}는 계획이 끝나도 60분 지킴(다음 stash가 같은 이름을 덮어씀). bag은 말하지 않으면 가방에 둠. soon은 말하지 않으면 곧 넣음. 재료·씨앗·상자·폭탄과 bag·soon에 없는 나머지(장비·블록 제외)는 코드가 넣음(남은 단계가 쓰는 것·이 계획이 꺼낸 것은 둠). 블록은 건너기용으로 200개까지 들고 다님(넘는 것만 코드가 넣음; stash로 넣으라 하면 따름). 이미 넣은 것은 take.";
    public const string StashHintKeep = "켬: 이 안내가 bag_storable보다 앞섬. 계획 답에 \"stash\":{\"물건\":true(넣음)|false(넣지 않음)|남길 수}를 주면 본 기지 정리 때 따름(계획이 끝나도 60분). 장비 제외. 음식·회복약·시설 말고는 말하지 않으면 넣음. 블록은 건너기용 200개까지 남김. 이미 넣은 것은 take로.";
    public static string HowFor(bool blockKeep) => blockKeep ? HowBagKeep + " " + HowTail : How;
    public static string HowOf(bool bag, bool gear, bool blockKeep) => !blockKeep ? HowOf(bag, gear) : (bag ? HowBagKeep + " " : "") + (gear ? HowGear + " " : "") + HowTail;
    public static string StashHintFor(bool blockKeep) => blockKeep ? StashHintKeep : StashHint;
    // crossfill X5 (5절, M6): the report's move hint while crossfill is on (AIPlanReport "move_hint"; off: no field)
    public const string MoveHint = "이동은 물·구덩이를 가방의 블록(다리가 있으면 다리)으로 메우고 지나갈 수 있다. 기지 안 물은 메우지 않는다. 블록이 모자라면 그 사실이 온다.";
    public const int BagChars = 400, SoonChars = 200, StoredChars = 150;
    // 가방 남김 실기 D1 (live-result.md): in the main base the items the code will put by default that stayed before (AIShareRules.PutTellKind)
    // are listed — inside tidy_ask as "put", else top level as "tidy_put" beside stash_hint — so the LLM can keep them with stash. No rows: the
    // bytes of before
    public const int PutChars = 200;
    // 재검수 5 중요-1: the stash names still kept past their plan (AIBagStash.KeptLine) as a top-level field after tidy_ask / stash_hint; "" none
    public const int KeptChars = 200;
    public static string KeptJson(string line, Func<string, string> esc) => string.IsNullOrEmpty(line) ? "" : $"\"stash_kept\":\"{esc(line)}\",";
    // crossfill 합침 (2026-11-25): blockKeep picks crossfill's hint (StashHintFor; off: StashHint, the bytes of before)
    public static string HintJson(IList<Row> put, Func<string, string> esc, bool blockKeep = false) =>
        $"\"stash_hint\":\"{esc(StashHintFor(blockKeep))}\"" + (put != null && put.Count > 0 ? $",\"tidy_put\":\"{esc(Line(put, PutChars))}\"" : "") + ",";
    public static string PutPart(IList<Row> put, Func<string, string> esc) => put != null && put.Count > 0 ? $",\"put\":\"{esc(Line(put, PutChars))}\"" : "";
    public const float SigSeconds = 1800f;   // 4-2 조건 4: the same lines not again within 30 minutes
    public const int HintBagKinds = 3;       // 2-4 ③: outside the main base, this many kinds to ask about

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
    // the open graves of the report's lost_on_down (its JSON, AIDownLossRules.Json — read only, 2-6): the down numbers whose grave is still there
    public static List<int> OpenGraves(string lostJson)
    {
        var res = new List<int>();
        var list = ExpJson.Parse("{\"l\":" + (string.IsNullOrEmpty(lostJson) ? "[]" : lostJson) + "}") is Dictionary<string, object> d && d.TryGetValue("l", out var lv) ? lv as List<object> : null;
        if (list == null) return res;
        foreach (var o in list)
        {
            if (!(o is Dictionary<string, object> e) || !(e.TryGetValue("grave", out var g) && g is Dictionary<string, object> gm)) continue;
            if (gm.TryGetValue("state", out var st) && st is string s && s.StartsWith("남아 있음", StringComparison.Ordinal) && e.TryGetValue("down", out var dn) && dn is double dd) res.Add((int)dd);
        }
        return res;
    }
    // stored_special (2-8): "상자에 넣은 귀한 물건: <item> <n> → chest:<ID>@x,y · … (꺼내려면 take)", 150 chars at most ("" none)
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
