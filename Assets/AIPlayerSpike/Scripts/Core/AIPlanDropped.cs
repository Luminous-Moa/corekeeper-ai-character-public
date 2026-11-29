// AIPlanDropped — the steps a set answer left out of the original plan (실행층 정비 ① 설계 5-6, 커밋 7). Unity-free (core-tests PD).
// Only a fact for the upper LLM: the plan is the answer as it was (nothing is added, carried over or cut — 위쪽 LLM 원칙).
//   O (the original): 1. the plan running — its step now (unless it waits, Paused) and the rest; 2. no plan and the goal is
//     the host's — that goal; 3. the answer is to the report that showed a plan just stopped by the give-first path (P3) —
//     the stopped step and the rest. The steps code put in (P2 · C5, the queue's ByCode set) are left out of O.
//   N: the answer's steps as written — before the cut of the steps it cannot take and before P2 puts steps in.
//   dropped: the steps of O with no step of N alike — the same do · item · where · mode (the count may differ). A step of O
//     alike only to a step of the cut tail is not dropped (it is in last_answer_rejected).
// The report carries them under the top-level key plan_dropped (right after plan) until the plan that dropped them ends or
// stops: the report built once that plan is no longer active is the last; it is cleared when that report's answer is taken
// (a dropped or re-sent report carries it again). A new set answer counts again.
using System;
using System.Collections.Generic;
using System.Text;

public static class AIPlanDropped
{
    public const string FromPlan = "plan", FromHostGoal = "host_goal", FromStopped = "stopped_plan";

    static string N(string s) => string.IsNullOrEmpty(s) || s == "null" ? "" : s;
    public static bool Alike(PlanStep a, PlanStep b)
        => a != null && b != null && N(a.Do) == N(b.Do) && N(a.Item) == N(b.Item) && N(a.Where) == N(b.Where) && N(a.Mode) == N(b.Mode);

    // dropped: the steps of o (without those in byCode) that no step of n is alike to; codeSkipped: steps of o left out as the
    // code's; cutSkipped: steps of o alike only to a step at or after cut (cut < 0 or ≥ n.Count: nothing was cut)
    public static List<PlanStep> DroppedBySet(IList<PlanStep> o, ICollection<PlanStep> byCode, IList<PlanStep> n, int cut, out int codeSkipped, out int cutSkipped)
    {
        var res = new List<PlanStep>(); codeSkipped = 0; cutSkipped = 0;
        if (o == null || n == null) return res;
        int kept = cut >= 0 && cut < n.Count ? cut : n.Count;
        foreach (var s in o)
        {
            if (s == null) continue;
            if (byCode != null && byCode.Contains(s)) { codeSkipped++; continue; }
            bool inKept = false, inTail = false;
            for (int i = 0; i < n.Count; i++) if (Alike(s, n[i])) { if (i < kept) inKept = true; else inTail = true; }
            if (inKept) continue;
            if (inTail) { cutSkipped++; continue; }
            res.Add(s);
        }
        return res;
    }

    // the event (1-1)
    public static string EventText(string from, IList<string> steps, string hostGoal)
    {
        if (steps == null || steps.Count == 0) return null;
        if (from == FromHostGoal) return $"호스트가 건 목표 '{hostGoal ?? steps[0]}'가 이 답에 없음";
        return $"이 답으로 원래 계획에서 빠진 단계 {steps.Count}개: {string.Join(" → ", steps)}";
    }

    public static string Json(string from, int byReport, IList<string> steps, Func<string, string> esc)
    {
        var sb = new StringBuilder();
        sb.Append($"{{\"from\":\"{from}\",\"by_report\":{byReport},\"steps\":[");
        for (int i = 0; i < steps.Count; i++) { if (i > 0) sb.Append(','); sb.Append('"').Append(esc(steps[i])).Append('"'); }
        sb.Append("]}");
        return sb.ToString();
    }
}

// What the report carries and until when (per character, in the planner's state).
public sealed class PlanDroppedNote
{
    public string From { get; private set; }        // null: nothing to carry (the key is left out, not null)
    public int ByReport { get; private set; }
    public List<string> Steps { get; private set; }
    public bool Has => From != null;
    public string Owner { get; private set; }       // the source of the plan that dropped them ("llm:<id>#<report>")
    public int LastReport { get; private set; } = -1;   // the report built once the owner was no longer active (its answer ends it)
    public void Set(string from, int byReport, List<string> steps, string owner) { From = from; ByReport = byReport; Steps = steps; Owner = owner; LastReport = -1; }
    public void Clear() { From = null; Steps = null; Owner = null; LastReport = -1; }
    // building report reportId: the key to carry (null: none); ownerLive — the owner plan is active (or giving first)
    public string ForReport(int reportId, Func<string, string> esc, bool ownerLive)
    {
        if (!Has) return null;
        if (!ownerLive) LastReport = reportId;
        return AIPlanDropped.Json(From, ByReport, Steps, esc);
    }
    // the answer to report reportId was taken: after the last report it ends; returns whether it ended
    public bool Settled(int reportId, bool taken)
    {
        if (!Has || !taken || LastReport < 0 || reportId != LastReport) return false;
        Clear(); return true;
    }
}
