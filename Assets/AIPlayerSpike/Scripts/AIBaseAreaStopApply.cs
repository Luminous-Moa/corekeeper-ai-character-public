// AIBaseAreaStopApply — the answer's base actions area_stop · area_start · area_redo: the host said in words to stop (or start again)
// the base range recognition, or to look at the range again (what is the base, what is not), the upper LLM answered with the action in
// its "base" field (Tools/ai-bridge/brief.md), AIPlanner.ApplyBase hands it here. Applied → the mod says the result in the member's
// name (the LLM's own say only promises it; area_redo's result comes when the judgement does); not applied (the base field's gate:
// the answer does not follow that host instruction, or no base word, or applied once already) → the mod says at once that it was
// not, and the host's command that does it.
// The rules and the words: Core/AIBaseAreaStop.cs. The state: AIBaseArea.StopArea / StartArea / Redo.
using System;
using System.Collections.Generic;

public static class AIBaseAreaStopApply
{
    public static bool Is(string act) => AIBaseAreaStop.IsAction(act);

    /// <summary>One area_stop / area_start / area_redo of an answer (the gate passed): applied, its lines said; evt gets the report's event line. True: it changed the state.</summary>
    public static bool Apply(BaseInput b, HostOrder from, Action<string> evt)
    {
        string act = (b?.Do ?? "").Trim().ToLowerInvariant();
        var who = AIAgent.Cur;
        bool changed;
        if (act == AIBaseAreaStop.Stop)
        {
            var lines = AIBaseArea.StopArea(who?.Id ?? "host", out changed);
            foreach (var l in lines) AIPlanner.SayFor(who, l);
            evt?.Invoke(changed ? $"기지 범위 인식 멈춤(호스트 지시 #{from?.Id})" : "기지 범위 인식 멈춤 안 바뀜: " + (lines.Count > 0 ? lines[0] : ""));
        }
        else if (act == AIBaseAreaStop.Redo)
        {
            string reply = AIBaseArea.Redo(who?.Id, from, b?.Note, out changed);
            AIPlanner.SayFor(who, reply);
            evt?.Invoke(changed ? $"기지 범위 다시 봄(호스트 지시 #{from?.Id})" : "기지 범위 다시 보기 안 함: " + reply);
        }
        else
        {
            string line = AIBaseArea.StartArea(who?.Id ?? "host", out changed);
            AIPlanner.SayFor(who, line);
            evt?.Invoke(changed ? $"기지 범위 인식 다시 켬(호스트 지시 #{from?.Id})" : "기지 범위 인식 켜기 안 바뀜: " + line);
        }
        AIPlayerSpikeMod.Log($"BASEAREA {act} by {who?.Id} for host instruction #{from?.Id}: {(changed ? "applied" : "no change")}");
        return changed;
    }

    /// <summary>
    /// The answer's area_stop / area_start / area_redo refused by the base field's gate: the mod says so at once, in the member's name,
    /// with the short why (AIBaseAreaStop.RefusedWhy). Nothing is said when the recognition already is what the action asks (another
    /// member's answer to the same host line applied it first), nor for an area_redo of a host line applied once already (the @모두
    /// line's second member: logged only).
    /// </summary>
    public static void Refused(IList<BaseInput> acts, HostOrder from, ICollection<string> applied)
    {
        if (acts == null) return;
        var said = new HashSet<string>(StringComparer.Ordinal);
        foreach (var b in acts)
        {
            string act = (b?.Do ?? "").Trim().ToLowerInvariant();
            if (!Is(act) || !said.Add(act)) continue;
            bool redo = act == AIBaseAreaStop.Redo;
            if (redo) { /* a redo is no state: never 'already so' */ }
            else if (act == AIBaseAreaStop.Stop ? AIBaseArea.RecognitionStopped : AIBaseArea.RecognitionOn) { AIPlayerSpikeMod.Log($"BASEAREA {act} refused by the gate, already so — nothing said"); continue; }
            // an area_redo to the mod's open notice needs no base word (AIWorldBaseRules.Gate noticeOpen)
            bool baseWord = from != null && (AIWorldBaseRules.TalksOfBase(from.Text) || redo && AIBaseArea.NoticeOpen(AIWorldBaseSet.MainId, from.At));
            bool once = from != null && applied != null && applied.Contains(AIWorldBaseRules.OrderKey(from));
            string why = AIBaseAreaStop.RefusedWhy(from == null, baseWord, once);
            if (redo && once) { AIPlayerSpikeMod.Log($"BASEAREA {act} refused: {why} — nothing said (another member's answer took that host line)"); continue; }
            AIPlanner.SayFor(AIAgent.Cur, AIBaseAreaStop.RefusedLine(act, why));
            AIPlayerSpikeMod.Log($"BASEAREA {act} refused: {why}");
        }
    }
}
