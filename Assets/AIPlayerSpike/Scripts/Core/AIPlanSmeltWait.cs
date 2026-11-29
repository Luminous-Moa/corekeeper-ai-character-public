// AIPlanSmeltWait — how long a received plan will stand beside a smelting station (실행층 정비 ① 설계 5-7, 커밋 8). Unity-free
// (core-tests SW). A fact for the upper LLM only: the plan is taken as it is (nothing is cut, 위쪽 LLM 원칙).
// For each smelt put the plan writes, the first later smelt take of the same station and result: W = the seconds until what
// that take is to take is out (its count, else all of the put and what was in the input; what is in the output already
// counted off; a station out of view by its last observation, RemainingNow) − what the steps between fill. The steps between:
// craft · give · place · equip · hold · store · take · home · drop count 0 s (short, the careful side); a gather counts 0 s only
// when it has nothing to add (fillNeed 0: total, already had); a gather / explore / farm / any other long step — not counted
// (no W). W over TellSeconds → one event when the plan is received.
using System;
using System.Collections.Generic;
using System.Globalization;

public sealed class SmeltWait
{
    public int PutIndex = -1, TakeIndex = -1;      // 0-based steps of the plan
    public string Station = "", Output = "";
    public int Count;                              // the results the take waits for
    public float PerSecond;                        // seconds per result
    public float NowLeft;                          // seconds left of what was in the input before the put
    public int Coming, OutNow;                     // results still in the input before the put / in the output now
    public float W = -1f;                          // seconds standing at the take (-1: not counted)
    public string NotCounted = "";                 // the long step between (W not counted)
    public string Line => $"smelt wait: {Station} {Output} take at step {TakeIndex + 1} ~{(W < 0 ? "?" : W.ToString("F0", CultureInfo.InvariantCulture))}s (now {NowLeft:F0}s + {Count}×{PerSecond:F0}s − out {OutNow})";
}

public static class AIPlanSmeltWait
{
    public const float TellSeconds = 60f;          // 수치 한곳 (design 11장): a wait over this is told
    static readonly HashSet<string> Short = new HashSet<string>(StringComparer.Ordinal) { "craft", "give", "place", "equip", "hold", "unequip", "store", "take", "home", "drop" };

    // perSec(station, output): seconds per result (≤ 0 unknown → not counted); now(station, output): (seconds left, results
    // coming) of what is in the input now; outNow(station, output): results in the output now; fillNeed(gather step): what it
    // still adds (-1 unknown)
    public static List<SmeltWait> Waits(IList<PlanStep> steps, Func<string, string, float> perSec, Func<string, string, (float left, int coming)> now,
        Func<string, string, int> outNow, Func<PlanStep, int> fillNeed)
    {
        var res = new List<SmeltWait>();
        if (steps == null) return res;
        for (int i = 0; i < steps.Count; i++)
        {
            var put = steps[i];
            if (put == null || put.Do != "smelt" || put.Mode != "put") continue;
            int j = -1;
            for (int k = i + 1; k < steps.Count; k++)
                if (steps[k] != null && steps[k].Do == "smelt" && steps[k].Mode == "take" && steps[k].Where == put.Where && steps[k].Item == put.Item) { j = k; break; }
            if (j < 0) continue;
            var w = new SmeltWait { PutIndex = i, TakeIndex = j, Station = put.Where ?? "", Output = put.Item ?? "" };
            for (int k = i + 1; k < j; k++)
            {
                var b = steps[k];
                if (b == null || Short.Contains(b.Do ?? "")) continue;
                if (b.Do == "gather" && fillNeed != null && fillNeed(b) == 0) continue;
                w.NotCounted = b.Text; break;
            }
            w.PerSecond = perSec(w.Station, w.Output);
            var (left, coming) = now(w.Station, w.Output);
            w.NowLeft = Math.Max(0f, left); w.Coming = Math.Max(0, coming); w.OutNow = Math.Max(0, outNow(w.Station, w.Output));
            var take = steps[j];
            int all = w.Coming + Math.Max(0, put.Count);
            int want = take.Count > 0 ? Math.Min(take.Count, w.OutNow + all) : w.OutNow + all;
            w.Count = Math.Max(0, want - w.OutNow);
            if (w.NotCounted == "" && w.PerSecond > 0f)
            {
                // what was in the input comes first (its own time), then the put's results one by one
                if (w.Count <= w.Coming) w.W = w.Coming == 0 ? 0f : Math.Max(0f, w.NowLeft - (w.Coming - w.Count) * w.PerSecond);
                else w.W = w.NowLeft + (w.Count - w.Coming) * w.PerSecond;
            }
            res.Add(w);
        }
        return res;
    }

    // the received plan's event (1-1): over TellSeconds only; canDo: what the plan's later steps can do now (may be "")
    public static string EventText(SmeltWait w, string canDo)
    {
        if (w == null || w.W <= TellSeconds) return null;
        return $"받은 계획: {w.TakeIndex + 1}단계 'smelt take {w.Output}'에서 약 {w.W:F0}초 시설 곁에서 기다리게 됨({w.Output} {w.Count}개, 1개 {w.PerSecond:F0}초).{(string.IsNullOrEmpty(canDo) ? "" : " 지금 할 수 있는 일: " + canDo + ".")}";
    }

    // the take's put batch (station + result + put): K1's take key (제작 Celeris; the upper LLM call TakeText that used it is gone)
    public static string TakeKey(string station, string output, long putUnix) => $"{station}|{output}|{putUnix}";

    // 검수 반영 5 ('지금 할 수 있는 일'): the plan's later craft steps counted in order on one bag — each one takes its materials
    // off before the next is looked at, so the words never say two crafts are possible when the bag holds enough for one
    public static string CanDoText(string output, int bagOutput, IList<(string text, IList<(string item, int need)> costs)> crafts, IDictionary<string, int> bag)
    {
        var left = new Dictionary<string, int>(StringComparer.Ordinal);
        if (bag != null) foreach (var kv in bag) left[kv.Key] = kv.Value;
        var can = new List<string>();
        foreach (var c in crafts ?? new List<(string, IList<(string, int)>)>())
        {
            if (c.costs == null || c.costs.Count == 0) continue;
            bool ok = true; var parts = new List<string>();
            foreach (var x in c.costs) { if ((left.TryGetValue(x.item, out int n) ? n : 0) < x.need) ok = false; parts.Add($"{x.item} {x.need}"); }
            if (!ok) continue;
            foreach (var x in c.costs) left[x.item] -= x.need;
            can.Add($"{c.text} 가능({string.Join(", ", parts)})");
        }
        return $"가방 {output} {bagOutput} — " + (can.Count == 0 ? "뒤 단계 가운데 지금 할 수 있는 것 없음" : "앞 단계부터 차례로 한 가방에서 셈: " + string.Join(", ", can));
    }
}
