// AIFarmPlanRules — 기지 설계 ①단계 B6 (설계 2026-11-15-기지설계-1단계 design.md 5.2 · 4.2, 9장 B6 · B10 줄): the farm_plan judge's
// text and the answer read again. Unity-free: core-tests FARMPLAN and the offline run (BasePlanTool, judge-run --kind farm_plan).
// Nothing in the mod calls this yet: B10 makes the facts from the game (seeds in bags and remembered chests, GrowData, the raw
// effects, the grounds of 5.4), attaches each crop's ground and cuts a crop that no ground can hold; F1 · F2 · F5 · F6 call it.
//   FarmPlanInput  one FarmSeedFact per seed kind the members have (the given list is the real seeds: AIFarm.IsSeed made it),
//                  the farm zones' room (FarmRoom, 6A.8), the plan before, the host's words
//   Prompt         the instructions (5.2: not every seed; by effect, hunger, growing time, ground; a total over the room is fine —
//                  the base is widened then), the seed lines, the answer shape
//   Check          one whole JSON object (the S1 rule, AIBaseAreaRules.Object), then
//                  - a crop whose seed is not one of the facts' seeds: dropped (a warning)
//                  - tiles a whole number 1~200, else that crop dropped; a seed twice: the second dropped
//                  - keep_seeds: known seeds not in crops only
//                  - no crop left, or a total over 400: ask again (once, with why), then None
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

public sealed class FarmSeedFact
{
    public string Seed = "", Crop = "", Raw = "", Grounds = "";
    public int Bag, Chest, GrowSec, GroundOk = -1, GroundFix = -1, Planted;
    public int Count => Bag + Chest;
}

public sealed class FarmPlanInput
{
    public readonly List<FarmSeedFact> Seeds = new List<FarmSeedFact>();
    public int FarmRoom = -1;                                                     // -1: no farm zone yet; -2: the zone not read (모름, review-b10 좋음 9)
    public int Members;
    public readonly List<(string seed, int tiles)> Previous = new List<(string seed, int tiles)>();   // the plan before (crops)
    public readonly List<string> HostNotes = new List<string>();
}

public sealed class FarmPlanVerdict
{
    public enum Kind { Accept, AskAgain, None }
    public Kind Result = Kind.None;
    public string Error = "", Why = "", RetryNote = "";
    public readonly List<(string seed, int tiles, string why)> Crops = new List<(string seed, int tiles, string why)>();
    public readonly List<string> KeepSeeds = new List<string>();
    public readonly List<string> Warnings = new List<string>();
    public int Total { get { int n = 0; foreach (var c in Crops) n += c.tiles; return n; } }
}

public static class AIFarmPlanRules
{
    public const int PromptRev = 1, MaxTiles = 200, MaxTotal = 400, AskMax = 2, HostNoteChars = 600, HostNoteCount = 6;

    static string I(int v) => v.ToString(CultureInfo.InvariantCulture);

    // "HeartBerrySeed ×14(가방 9, 상자 5) → HeartBerry, 자람 약 600초, 날로: 배고픔 +8, 체력 +20 / 심는 바닥: 일군 Dirt·일군 Turf /
    //  밭 구역에 맞는 바닥 28칸, 블록으로 바꿀 수 있는 칸 10(가진 블록 기준) / 지금 심은 칸 4" (설계 5.2)
    public static string Line(FarmSeedFact s)
    {
        var sb = new StringBuilder();
        sb.Append(s.Seed).Append(" ×").Append(I(s.Count)).Append("(가방 ").Append(I(s.Bag)).Append(", 상자 ").Append(I(s.Chest)).Append(')');
        sb.Append(" → ").Append(s.Crop == "" ? "?" : s.Crop);
        sb.Append(s.GrowSec > 0 ? $", 자람 약 {I(s.GrowSec)}초" : ", 자람 시간 모름");
        sb.Append(", 날로: ").Append(s.Raw == "" ? "효과 모름" : s.Raw);
        if (s.Grounds != "") sb.Append(" / 심는 바닥: ").Append(s.Grounds);
        if (s.GroundOk >= 0) sb.Append(" / 밭 구역에 맞는 바닥 ").Append(I(s.GroundOk)).Append("칸");
        if (s.GroundFix >= 0) sb.Append(", 블록으로 바꿀 수 있는 칸 ").Append(I(s.GroundFix)).Append("(가진 블록 기준)");
        sb.Append(" / 지금 심은 칸 ").Append(I(s.Planted));
        return sb.ToString();
    }

    public static string Prompt(FarmPlanInput input, string retryNote = null)
    {
        var sb = new StringBuilder();
        sb.Append("너는 Core Keeper 월드에서 AI 멤버들이 같이 쓰는 본 기지 밭에 어느 작물을 몇 칸 심을지 정한다.\n");
        sb.Append("- 모든 씨앗을 다 심지 말 것. 효과·배고픔·자람 시간·심을 바닥을 보고 몇 종을 몇 칸씩 고른다.\n");
        sb.Append("- 합계가 밭 구역 자리보다 커도 된다(그러면 기지를 넓힌다). 한 작물 1~").Append(I(MaxTiles)).Append("칸, 합계 ").Append(I(MaxTotal)).Append("칸까지.\n");
        sb.Append("- 심지 않을 씨앗 가운데 나중을 위해 남겨 둘 것은 keep_seeds에 적는다(상자에 둔다).\n");
        sb.Append("- 씨앗 이름은 [씨앗] 줄의 이름을 그대로 쓴다.\n");
        sb.Append("답은 JSON 하나만: {\"crops\":[{\"seed\":\"씨앗 이름\",\"tiles\":12,\"why\":\"한 줄\"}],\"keep_seeds\":[\"씨앗 이름\"],\"why\":\"한두 문장\"}\n\n");
        sb.Append("[사실]\n");
        sb.Append("멤버 ").Append(I(input.Members)).Append("명 · 밭 구역 자리 ").Append(input.FarmRoom == -2 ? "모름" : input.FarmRoom < 0 ? "아직 없음" : I(input.FarmRoom) + "칸").Append('\n');
        sb.Append(input.Previous.Count == 0 ? "앞 계획: 없음\n" : "앞 계획: " + string.Join(", ", input.Previous.ConvertAll(p => $"{p.seed} {I(p.tiles)}칸")) + '\n');
        var notes = new List<string>(); int chars = 0;
        for (int i = input.HostNotes.Count - 1; i >= 0 && notes.Count < HostNoteCount; i--)
        {
            string n = input.HostNotes[i] ?? "";
            if (chars + n.Length > HostNoteChars) n = n.Substring(0, Math.Max(0, HostNoteChars - chars));
            if (n == "") break;
            notes.Insert(0, n); chars += n.Length;
        }
        sb.Append("호스트 말: ").Append(notes.Count == 0 ? "없음" : string.Join(" / ", notes)).Append("\n\n");
        sb.Append("[씨앗]\n");
        foreach (var s in input.Seeds) sb.Append(Line(s)).Append('\n');
        if (!string.IsNullOrEmpty(retryNote)) sb.Append('\n').Append(retryNote).Append('\n');
        return sb.ToString();
    }

    // the facts' hash (a late answer to facts that changed is dropped)
    public static string InputHash(FarmPlanInput input)
    {
        ulong h = 14695981039346656037UL;
        void Add(string s) { foreach (char c in s ?? "") { h ^= c; h *= 1099511628211UL; } h ^= 0xff; h *= 1099511628211UL; }
        Add(I(input.Members)); Add(I(input.FarmRoom));
        foreach (var s in input.Seeds) Add(Line(s));
        foreach (var p in input.Previous) Add(p.seed + ":" + I(p.tiles));
        return h.ToString("x16", CultureInfo.InvariantCulture);
    }

    public static FarmPlanVerdict Check(FarmPlanInput input, string raw, int asked = 1)
    {
        var v = new FarmPlanVerdict();
        var d = AIBaseAreaRules.Object(raw, out string bad);
        if (d == null) return Fail(v, bad, asked);
        v.Why = ExpJson.GetS(d, "why");
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in input.Seeds) known.Add(s.Seed);
        if (!(d.TryGetValue("crops", out var cv) && cv is List<object> cl)) return Fail(v, "crops 칸(작물 목록)이 없음", asked);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < cl.Count; i++)
        {
            if (!(cl[i] is Dictionary<string, object> c)) { v.Warnings.Add($"crops[{i}] 버림: 객체가 아님"); continue; }
            string seed = ExpJson.GetS(c, "seed").Trim();
            if (!known.Contains(seed)) { v.Warnings.Add($"crops[{i}] 버림: 모르는 씨앗 '{seed}'"); continue; }
            if (!AIBasePlanSet.Num(c.TryGetValue("tiles", out var tv) ? tv : null, out int tiles) || tiles < 1 || tiles > MaxTiles) { v.Warnings.Add($"crops[{i}] {seed} 버림: tiles가 1~{MaxTiles} 정수가 아님"); continue; }
            if (!seen.Add(seed)) { v.Warnings.Add($"crops[{i}] {seed} 버림: 같은 씨앗이 또 나옴"); continue; }
            v.Crops.Add((seed, tiles, ExpJson.GetS(c, "why")));
        }
        foreach (var k in ExpJson.GetSA(d, "keep_seeds"))
        {
            string s = (k ?? "").Trim();
            if (!known.Contains(s)) { v.Warnings.Add($"keep_seeds '{s}' 버림: 모르는 씨앗"); continue; }
            if (seen.Contains(s)) { v.Warnings.Add($"keep_seeds '{s}' 버림: crops에 있음"); continue; }
            if (!v.KeepSeeds.Contains(s)) v.KeepSeeds.Add(s);
        }
        if (v.Crops.Count == 0) return Fail(v, "쓸 수 있는 작물이 없음", asked);
        if (v.Total > MaxTotal) return Fail(v, $"합계 {I(v.Total)}칸 > {I(MaxTotal)}", asked);
        v.Result = FarmPlanVerdict.Kind.Accept;
        return v;
    }

    static FarmPlanVerdict Fail(FarmPlanVerdict v, string why, int asked)
    {
        v.Error = why;
        v.Result = asked < AskMax ? FarmPlanVerdict.Kind.AskAgain : FarmPlanVerdict.Kind.None;
        v.RetryNote = $"[앞 답을 쓰지 못함: {why}] 작물은 [씨앗] 줄의 씨앗 이름과 1~{I(MaxTiles)} 칸 수로, 합계 {I(MaxTotal)}칸까지 준다. 답은 JSON 하나만.";
        return v;
    }
}
