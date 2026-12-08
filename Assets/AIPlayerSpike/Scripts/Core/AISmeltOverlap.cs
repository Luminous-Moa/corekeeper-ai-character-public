// AISmeltOverlap — 제련 겹침 (2026-11-15 제련겹침계획 design.md, session 코어키퍼-AI-캐릭터). Unity-free (core-tests SO · SD · SR).
// One station's line of puts and the seconds a take there stands beside it (2-3). The line: what is in the station now (the
// members' put records at it, and its content as last seen as a lower bound of the line's end) and the puts the plans still
// make (the plan board, Core/AISmeltPlanBoard.cs). The wait: WaitModel — the ONE place that says how a take's wait is read from
// the line (공용 C4: when the 공용 side shares out by put order, only WaitModel changes).
//  - a take with no count: the line's end (the puts that go in before my take ends count too, until the end stops moving) —
//    today a piece that comes out is taken by whoever stands beside the station (AIShareClaims :671), so a take with no count
//    stands until the line ends (the three ends of the 2026-11-14 22:10 scene were all the line's end ± 15 s);
//  - a take with a count no more than my puts: when my count-th piece comes out (my share is kept, AIShareClaims :686-687);
//  - a take with a count more than my puts: not known (how much of the others' it takes has no model) — never called for.
using System;
using System.Collections.Generic;
using System.Globalization;

public static class SmeltOverlapParams
{
    public const float Threshold = 90f;          // [사용자 결정] a wait this long or longer calls the upper LLM once (3-2)
    public const float Grow = 60f;               // called again when the wait grew this much since the last told value (2-5)
    public const float DeferMinLeft = 60f;       // 안전망 A: a take with less left waits beside as before (= AIPlanSmeltWait.TellSeconds)
    public const double BatchIdleSec = 300;      // a smelt batch my plan has not named this long closes (not a deferred one, not one with my put record)
    public const int PerBatchOwn = 1, PerBatchOthers = 1;   // [사용자 결정] calls per smelt batch: at my plan 1 + at another member's plan 1
    public const int PerMemberCalls = 2; public const double PerMemberWindowSec = 300;   // [사용자 결정] and 2 per member in 5 minutes
    public const double SendHoldMaxSec = 30;     // L9: a call waits while that station's put runs, at most this long
    public const double RepublishSec = 10;       // the plan board row again this often (its times move on)
    // 2-2: a step's seconds (the 2026-11-14 22:07~22:22 scene's goals.jsonl; fitted to that scene, n=3 — 2-4)
    public const float OreSec = 8f, WoodSec = 2f, OtherGatherSec = 3f, HomeSec = 12f, PutSec = 2f, PutFarTiles = 15f, PutTilesPerSec = 4f;
    public const float CraftSec = 3f, ShortSec = 1f, MaintainSec = 3f;
}

// One put in a station's line.
public sealed class SmeltPut
{
    public string Who = "";        // the member's name ("": not known — the station's content as seen)
    public double At;              // unix seconds it went in / is expected to go in
    public int N;                  // results' worth
    public int StepIndex = -1;     // the plan step (1-based in the words; -1: put already)
    public bool Done;              // put already (a put record, the station's content)
    public double FixedEnd = double.NaN;   // the station's content as seen: the line is not shorter than this (whatever N says)
    public bool Owned;             // 공용 용광로 순서 (smeltorder on): another member's line its plan holds — not mine to wait for at the queue's end
    public double Start, End;      // the line (SmeltOverlap.Queue)
}
// The take whose wait is read: who stands there, from when, its count (0: none) and what this step received already.
public sealed class SmeltTakeAt { public string Who = ""; public double At; public int Count; public int Received; }
public struct SmeltWaitEst
{
    public float W;          // seconds stood beside the station (-1: not known)
    public string Model;     // SmeltOverlap.QueueEnd | OwnBatch | Unknown
    public string Why;
    public double End;       // unix seconds the wait ends
    public bool Known => Model == SmeltOverlap.QueueEnd || Model == SmeltOverlap.OwnBatch;
}

public static partial class SmeltOverlap
{
    public const string QueueEnd = "queue-end", OwnBatch = "own-batch", Unknown = "unknown";

    // The line: by the time each put goes in (the given order when two go in at once), each starting when the one before ends
    // (or when it goes in), one result per per seconds; the station's content as seen is a lower bound of the line's end.
    public static List<SmeltPut> Queue(IEnumerable<SmeltPut> puts, float per)
    {
        var l = new List<(SmeltPut p, int i)>();
        if (puts != null) foreach (var p in puts) if (p != null) l.Add((p, l.Count));
        l.Sort((a, b) => a.p.At != b.p.At ? a.p.At.CompareTo(b.p.At) : a.i.CompareTo(b.i));
        per = Math.Max(0f, per);
        double end = double.NegativeInfinity;
        var res = new List<SmeltPut>();
        foreach (var (p, _) in l)
        {
            if (!double.IsNaN(p.FixedEnd)) { p.Start = p.At; p.End = Math.Max(p.At, p.FixedEnd); end = Math.Max(end, p.End); }
            else { p.Start = Math.Max(end, p.At); p.End = p.Start + Math.Max(0, p.N) * (double)per; end = p.End; }
            res.Add(p);
        }
        return res;
    }

    // 2-3 4 (WaitModel): the seconds take t stands beside the station, on the line q (Queue's result)
    public static SmeltWaitEst WaitModel(IList<SmeltPut> q, SmeltTakeAt t, float per)
    {
        if (t == null || q == null || per <= 0f) return new SmeltWaitEst { W = -1f, Model = Unknown, Why = "꺼내기 없음/모름", End = t?.At ?? 0 };
        if (t.Count > 0)
        {
            int need = Math.Max(0, t.Count - Math.Max(0, t.Received)), mine = 0;
            foreach (var p in q) if (p.Who == t.Who && double.IsNaN(p.FixedEnd)) mine += Math.Max(0, p.N);
            if (need > mine) return new SmeltWaitEst { W = -1f, Model = Unknown, Why = $"수 있는 take {t.Count}{(t.Received > 0 ? $"(남은 {need})" : "")} > 내 넣기 {mine}: 근거 없음", End = t.At };
            double tEnd = t.At; int k = need;
            foreach (var p in q)
            {
                if (k <= 0) break;
                if (p.Who != t.Who || !double.IsNaN(p.FixedEnd) || p.N <= 0) continue;
                int n = Math.Min(k, p.N); tEnd = p.Start + n * (double)per; k -= n;
            }
            return new SmeltWaitEst { W = (float)Math.Max(0, tEnd - t.At), Model = OwnBatch, Why = "내 묶음", End = Math.Max(t.At, tEnd) };
        }
        double end = t.At;
        for (int i = 0; i < 20; i++)
        {
            double e = t.At;
            foreach (var p in q) if ((p.At <= end && !(p.Owned && p.Who != t.Who)) || p.Who == t.Who) e = Math.Max(e, p.End);
            if (e == end) break;
            end = e;
        }
        return new SmeltWaitEst { W = (float)Math.Max(0, end - t.At), Model = QueueEnd, Why = "줄 끝", End = end };
    }

    public static string Sec(double s) => Math.Max(0.0, s).ToString("0", CultureInfo.InvariantCulture);

    // ---------------------------------------------------------------- the call (K-4: 2-5 부를 때·한도, 3-1)
    public const string Trigger = "smelt_overlap";   // the report's trigger and its field (ReportAlert)

    // 2-5 부를 때 (all of them): the wait is known and 90 s or more; this batch was not told yet or the wait grew 60 s since; within the
    // limits — per smelt batch 1 at my plan + 1 at another member's plan, 2 per member in 300 s; my plan set by an answer to an overlap
    // call is not called for again (its new wait is an event); the take running now is K1's and A's (an event, L2). dry: counted only.
    public static OverlapAct Decide(SmeltWaitEst e, bool own, bool overlapAnswer, bool atTake, SmeltBatch b, IList<double> calls, double now, bool dry)
    {
        if (!e.Known) return OverlapAct.Unknown;
        if (e.W < SmeltOverlapParams.Threshold) return OverlapAct.Under;
        if (b != null && b.ToldW >= 0f && e.W < b.ToldW + SmeltOverlapParams.Grow) return OverlapAct.Same;
        if (dry) return OverlapAct.Dry;
        if (atTake) return OverlapAct.AtTake;
        if (own && overlapAnswer) return OverlapAct.Limit;
        if (b != null && (own ? b.OwnCalls >= SmeltOverlapParams.PerBatchOwn : b.OthersCalls >= SmeltOverlapParams.PerBatchOthers)) return OverlapAct.Limit;
        if (RecentCalls(calls, now) >= SmeltOverlapParams.PerMemberCalls) return OverlapAct.Limit;
        return OverlapAct.Call;
    }
    public static int RecentCalls(IList<double> calls, double now)
    {
        int n = 0;
        if (calls != null) foreach (var t in calls) if (now - t < SmeltOverlapParams.PerMemberWindowSec) n++;
        return n;
    }
    // what Decide's act leaves: a call counts against the batch and the member; a call, an event (limit, at the take) tell the wait
    public static void Noted(OverlapAct a, SmeltWaitEst e, bool own, SmeltBatch b, IList<double> calls, double now)
    {
        if (a == OverlapAct.Call)
        {
            if (b != null) { if (own) b.OwnCalls++; else b.OthersCalls++; }
            if (calls != null) { calls.Add(now); for (int i = calls.Count - 1; i >= 0; i--) if (now - calls[i] >= SmeltOverlapParams.PerMemberWindowSec) calls.RemoveAt(i); }
        }
        if ((a == OverlapAct.Call || a == OverlapAct.Limit || a == OverlapAct.AtTake) && b != null) b.ToldW = e.W;
    }
    public static string ActWord(OverlapAct a)
        => a == OverlapAct.Call ? "queued" : a == OverlapAct.Limit ? "limit" : a == OverlapAct.AtTake ? "at-take" : a == OverlapAct.Under ? "under" : a == OverlapAct.Same ? "told" : a == OverlapAct.Dry ? "dry" : a == OverlapAct.Later ? "later" : "unknown";

    // the count's log line (HEAD 결정 2026-11-15): the first count of a batch and a count that calls always; else only when the wait
    // moved more than 10 s since the last count (before: that count's wait, -1 none known)
    public const float LogMoveSec = 10f;
    public static bool SayCount(bool first, OverlapAct act, SmeltWaitEst e, float before)
        => first || act == OverlapAct.Call || e.Known && (before < 0f || Math.Abs(e.W - before) > LogMoveSec);

    // L9 · 3-1 ④: the call waits while that station's put is running (the answer would come in the middle of it), 30 s at most
    public static bool HoldForPut(bool putRunningThere, double queuedAt, double now) => putRunningThere && now - queuedAt < SmeltOverlapParams.SendHoldMaxSec;

    // 3-3: the smelt_overlap words of one take
    public static string Text(OverlapFacts f)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(f.Head ?? "");
        sb.Append($"계획 {f.TakeNo}/{f.PlanCount}단계 '{f.TakeText}'({f.Station})에서 약 {Sec(f.W)}초 서서 기다리게 될 것 같음(코드 어림. 단계 시간을 어림하고, 아직 계획에 없는 넣기는 몰라서 실제보다 짧게 나오는 편). ");
        var parts = new List<string>();
        bool anyDone = false;
        if (f.Line != null)
        {
            foreach (var p in f.Line) if (p.Done && double.IsNaN(p.FixedEnd) && p.End > f.Now) { anyDone = true; parts.Add($"지금 시설에 든 {p.Who}의 {f.Output} {p.N}개분(약 {Sec(p.End - f.Now)}초 남음)"); }
            if (!anyDone) foreach (var p in f.Line) if (!double.IsNaN(p.FixedEnd) && p.End > f.Now) parts.Add($"지금 시설에 든 것(약 {Sec(p.End - f.Now)}초 남음)");
            foreach (var p in f.Line)
                if (!p.Done) parts.Add(p.Who == f.Me ? $"네 계획 {p.StepIndex + 1}단계 put {p.N}개분(약 {Sec(p.At - f.Now)}초 뒤 넣을 것으로 봄)" : $"{p.Who}의 계획 {p.StepIndex + 1}단계 put {p.N}개분(약 {Sec(p.At - f.Now)}초 뒤 넣을 것으로 봄)");
        }
        sb.Append($"같은 시설 줄(1개 {Sec(f.Per)}초): {(parts.Count == 0 ? "없음" : string.Join(" → ", parts))}.");
        if (f.Unknown != null && f.Unknown.Count > 0) sb.Append($" 넣는 때를 모르는 넣기: {string.Join(", ", f.Unknown)}.");
        if (f.Other != null && f.Other.Count > 0) sb.Append($" 같은 시설의 다른 재료 넣기(한 칸에 한 재료라 그 앞뒤로 줄이 밀림): {string.Join(", ", f.Other)}.");
        sb.Append(' ');
        sb.Append(f.Model == OwnBatch ? $"네 꺼내기는 {f.TakeCount}개라 네가 넣은 몫에서 그 수가 나올 때까지임. "
            : f.Order ? "네 꺼내기는 수가 없어 네 몫이 다 나올 때까지 이어짐. 넣은 순서대로 나누므로 네 몫 뒤에 넣은 남의 몫은 기다리지 않음. "
            : "네 꺼내기는 수가 없어 네 몫이 다 나올 때까지 이어짐. 지금 규칙에서는 같은 곁에 선 멤버가 나오는 것을 나눠 가져 줄 끝까지 갈 수 있음. ");
        sb.Append($"넣기와 꺼내기 사이 단계: {(string.IsNullOrEmpty(f.Between) ? "없음" : f.Between)}. ");
        sb.Append($"꺼내기 뒤 단계: {(string.IsNullOrEmpty(f.After) ? "없음(꺼내기가 마지막 단계)" : f.After)}. ");
        sb.Append($"다른 시설: {(string.IsNullOrEmpty(f.OtherStations) ? "아는 것 없음" : f.OtherStations)}.");
        return sb.ToString();
    }
    public const string AllCreditedEvent = "겹침 답의 단계가 모두 이 계획이 이미 한 넣기라 계획을 바꾸지 않음(keep으로 받음)";   // 검수 하3
    // the call again (3-3 머리말): another member's plan made the wait grow
    public static string AgainHead(string who, float before, float now)
        => $"같은 시설에 {(string.IsNullOrEmpty(who) ? "다른 멤버" : who)}의 계획이 새로 들어와 예상 기다림이 약 {Sec(before)}초 → {Sec(now)}초로 늘어남. ";
    // the events instead of a call (2-5 · L2): the limit, the take running now
    public static string LimitEvent(string station, string output, string ahead, float w)
        => $"{station} {output}: {(string.IsNullOrEmpty(ahead) ? "같은 시설 줄이 늘어" : ahead + " —")} 예상 기다림 약 {Sec(w)}초(코드 어림; 다시 묻는 한도라 따로 묻지 않음)";
    public static string AtTakeEvent(int takeNo, string station, string output, float w)
        => $"계획 {takeNo}단계 꺼내기({station} {output}): 같은 시설 줄이 늘어 모두 약 {Sec(w)}초 서 있게 될 것으로 어림됨(코드 어림)";

    // ---------------------------------------------------------------- G2 (4-1, M3 · N1): the answer's puts this plan did already
    // credits: the put steps of the plan this answer replaces (its source) that ended done, in results (units ÷ PerOutput); runningPut:
    // "output|station" of the put running now, or null. Before the answer's first take: a put of the same result at the same station (or
    // with no where) is cut by what was put — 0: the step is passed over. The answer's first step being the put running now (N1: its own
    // carry counts it) → nothing. Returns the steps (the same list items where nothing changed) and the words of each change.
    public static List<PlanStep> CreditPuts(IList<PlanStep> steps, IList<SmeltPutCredit> credits, string source, string runningPut, out List<string> said)
    {
        said = new List<string>();
        var res = steps == null ? new List<PlanStep>() : new List<PlanStep>(steps);
        if (credits == null || res.Count == 0) return res;
        if (runningPut != null && IsPutOf(res[0], runningPut)) return res;
        var left = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var c in credits)
            if (c != null && c.Source == source && c.Results > 0) { string k = c.Output + "|" + c.Station; left[k] = (left.TryGetValue(k, out int n) ? n : 0) + c.Results; }
        if (left.Count == 0) return res;
        for (int i = 0; i < res.Count; i++)
        {
            var s = res[i];
            if (s == null || s.Do != "smelt") continue;
            if (s.Mode == "take") break;
            if (s.Mode != "put" || s.Count <= 0) continue;
            foreach (var k in new List<string>(left.Keys))
            {
                if (left[k] <= 0 || !IsPutOf(s, k)) continue;
                int cut = Math.Min(left[k], s.Count); left[k] -= cut;
                string item = AILifeGoalForm.Text(s.Item);
                if (cut >= s.Count) { said.Add($"답의 '{s.Text}'는 이 계획이 이미 넣은 {item} {cut}개분이라 건너뜀"); res.RemoveAt(i); i--; }
                else { var c2 = AIPlanShare.Copy(s, s.Count - cut); said.Add($"답의 '{s.Text}'에서 이 계획이 이미 넣은 {item} {cut}개분을 빼 {c2.Count}개분으로 줄임"); res[i] = c2; }
                break;
            }
        }
        return res;
    }
    // ---------------------------------------------------------------- G1 (4-1, L4): a step between a put and its take that uses the take's
    // result and is short now (shortAt: the P1 walk of the steps as given, by their index) goes right after the take; one the bag already
    // covers stays. Returns the steps and the words of each move.
    public static List<PlanStep> MoveShortUsers(IList<PlanStep> steps, Func<int, string, bool> shortAt, Func<string, IList<string>> materials, out List<string> said)
    {
        said = new List<string>();
        var res = steps == null ? new List<PlanStep>() : new List<PlanStep>(steps);
        var given = new List<PlanStep>(res);
        for (int t = 0; t < res.Count; t++)
        {
            var take = res[t];
            if (take == null || take.Do != "smelt" || take.Mode != "take") continue;
            string o = AILifeGoalForm.Text(take.Item);
            int p = o == null ? -1 : PutBefore(res, t, o);
            if (p < 0) continue;
            var moved = new List<PlanStep>();
            for (int i = p + 1; i < t; i++)
            {
                var s = res[i];
                if (s == null || AISmeltRules.UsedBy(o, new[] { (s.Do, s.Item, s.Mode, s.Text) }, materials) == null) continue;
                if (shortAt == null || !shortAt(given.IndexOf(s), o)) continue;   // L4: the bag covers the result already — it stays (검수 하7: another material short does not move it)
                moved.Add(s);
            }
            if (moved.Count == 0) continue;
            foreach (var m in moved) res.Remove(m);
            int nt = res.IndexOf(take);
            res.InsertRange(nt + 1, moved);
            foreach (var m in moved) said.Add($"답의 '{m.Text}'는 '{take.Text}'의 결과물을 쓰는데 지금 모자라 꺼내기 바로 뒤로 옮김");
            t = nt + moved.Count;
        }
        return res;
    }
    // the first put of output in the stretch before take index t (back to the take of output before it): -1 none
    static int PutBefore(IList<PlanStep> steps, int t, string output)
    {
        int first = -1;
        for (int i = t - 1; i >= 0; i--)
        {
            var s = steps[i];
            if (s == null || s.Do != "smelt" || AILifeGoalForm.Text(s.Item) != output) continue;
            if (s.Mode == "take") break;
            if (s.Mode == "put") first = i;
        }
        return first;
    }

    // a step whose end the program does not set (explore, follow, a farm step with no count): the upper side ends it (step.stop / set)
    public static bool Unbounded(PlanStep s) => s != null && (s.Do == "explore" || s.Do == "follow" || s.Do == "farm" && s.Count <= 0);
    // S1 (4-2, 검수 중3): a smelt take of output at station (or naming neither) is ahead in the plan from index 'from' with no step with no
    // end before it (that take comes back by itself); but: a step not counted (the deferred take the plan still holds). A take behind
    // explore / follow / a farm with no count is not 'ahead' — smelt_ready still calls for it (G4's words say so)
    public static bool TakeAheadKnown(IList<PlanStep> steps, int from, string station, string output, PlanStep but)
    {
        if (steps == null) return false;
        for (int i = Math.Max(0, from); i < steps.Count; i++)
        {
            var s = steps[i];
            if (s == null || ReferenceEquals(s, but)) continue;
            if (s.Do == "smelt" && s.Mode == "take")
            {
                string item = AILifeGoalForm.Text(s.Item), where = AILifeGoalForm.Text(s.Where);
                if ((item == null || item == output) && (where == null || where == station)) return true;
            }
            if (Unbounded(s)) return false;
        }
        return false;
    }

    // ---------------------------------------------------------------- G3 · G4 (4-1): after Set, words only — the plan stays as given
    // G3: another put at the same station between a put and its take (the wait may grow: the new count follows as an event);
    // G4: a step with no end between them (explore, follow, a farm step with no count): when it comes back to the take is the upper
    // side's (step.stop / set); smelt_ready calls when it is done. G5 (a long step between: the share is kept while the take is in the plan)
    // and G6 (no take: smelt_ready calls) say nothing.
    public static List<string> AfterSetNotes(IList<PlanStep> steps, int from)
    {
        var res = new List<string>();
        if (steps == null) return res;
        for (int t = Math.Max(0, from); t < steps.Count; t++)
        {
            var take = steps[t];
            if (take == null || take.Do != "smelt" || take.Mode != "take") continue;
            string o = AILifeGoalForm.Text(take.Item);
            int p = o == null ? -1 : PutBefore(steps, t, o);
            if (p < Math.Max(0, from)) continue;
            string where = AILifeGoalForm.Text(steps[p].Where) ?? AILifeGoalForm.Text(take.Where);
            for (int i = p + 1; i < t; i++)
            {
                var s = steps[i];
                if (s == null) continue;
                if (s.Do == "smelt" && s.Mode == "put" && (AILifeGoalForm.Text(s.Where) ?? where) == where)
                    res.Add($"계획 {i + 1}단계 '{s.Text}'가 {p + 1}단계 넣기와 {t + 1}단계 꺼내기 사이에 같은 시설 넣기로 또 있어 꺼내기 기다림이 늘 수 있음(새 어림은 사건 글로)");
                else if (Unbounded(s))
                    res.Add($"계획 {t + 1}단계 꺼내기 앞에 끝이 정해지지 않은 단계 '{s.Text}'가 있어 돌아오는 때는 네가 정함(step.stop/set). 다 구워지면 smelt_ready가 옴");
            }
        }
        return res;
    }

    // a put step of output at station (key "output|station"; a step with no where is taken as that station)
    static bool IsPutOf(PlanStep s, string key)
    {
        if (s == null || s.Do != "smelt" || s.Mode != "put" || string.IsNullOrEmpty(key)) return false;
        int bar = key.IndexOf('|'); string output = bar < 0 ? key : key.Substring(0, bar), station = bar < 0 ? "" : key.Substring(bar + 1);
        string item = AILifeGoalForm.Text(s.Item), where = AILifeGoalForm.Text(s.Where);
        return item == output && (where == null || where == station);
    }
}

public enum OverlapAct { Unknown, Under, Same, Dry, AtTake, Limit, Later, Call }
// 검수 중2: the batch keys of the smelt_overlap words (and each one's call-again head), kept as ReportAlert keeps the words — Pending for the
// next report, InFlight with the report on the way; an answer taken ends InFlight, a lost report (timeout, a dropped answer) puts them back
public sealed class OverlapQueue
{
    public readonly Dictionary<string, string> Pending = new Dictionary<string, string>(StringComparer.Ordinal), InFlight = new Dictionary<string, string>(StringComparer.Ordinal);
    public double QueuedAt = -1;   // unix seconds the first waiting key was queued (L9's 30 s)
    public void Add(string key, string head, double now) { if (string.IsNullOrEmpty(key)) return; Pending[key] = head ?? ""; if (QueuedAt < 0) QueuedAt = now; }
    public void Take(double now)
    {
        Lost(now);
        InFlight.Clear(); foreach (var kv in Pending) InFlight[kv.Key] = kv.Value;
        Pending.Clear(); QueuedAt = -1;
    }
    public void Answered() => InFlight.Clear();
    public void Lost(double now)
    {
        if (InFlight.Count == 0) return;
        foreach (var kv in InFlight) if (!Pending.ContainsKey(kv.Key)) Pending[kv.Key] = kv.Value;
        InFlight.Clear();
        if (QueuedAt < 0) QueuedAt = now;
    }
    public void Drop() { Pending.Clear(); QueuedAt = -1; }
    public void Clear() { Pending.Clear(); InFlight.Clear(); QueuedAt = -1; }
}
// the facts of one take's smelt_overlap words (3-3)
public sealed class OverlapFacts
{
    public string Head = "", Me = "";
    public int TakeNo, PlanCount, TakeCount;
    public string TakeText = "", Station = "", Output = "", Model = "";
    public float W, Per;
    public double Now;
    public List<SmeltPut> Line;
    public List<string> Unknown, Other;
    public string Between = "", After = "", OtherStations = "";
    public bool Order;   // 공용 용광로 순서 on: the results are split by the order they went in (the words of a take with no count)
}
// G2: what a put step of a plan put (when it ended done)
public sealed class SmeltPutCredit { public string Source = "", Station = "", Output = ""; public int Results; }

// Per-character smelt batch, defer and overlap calculation state.
public sealed class SmeltOverlapState
{
    public readonly SmeltBatchBook Batches = new SmeltBatchBook();
    public string DeferEnd;
    public float BatchAt;
    public float OvAt;
    public double OvPubAt;
    public string OvSig, OvOthers, OvOthersBefore, OvShortSig;
    public Dictionary<int, (int shortBy, int per, string station)> OvShort;
    public readonly List<double> OvCalls = new List<double>();
    public readonly OverlapQueue OvKeys = new OverlapQueue();
    public readonly List<SmeltPutCredit> PutCredits = new List<SmeltPutCredit>();

    // Clears world-scoped smelt overlap state while preserving tick cooldown timestamps (BatchAt, OvAt).
    public void Clear()
    {
        Batches.Clear();
        DeferEnd = null;
        OvPubAt = 0;
        OvSig = null;
        OvOthers = null;
        OvOthersBefore = null;
        OvShortSig = null;
        OvShort = null;
        OvCalls.Clear();
        OvKeys.Clear();
        PutCredits.Clear();
    }
}
