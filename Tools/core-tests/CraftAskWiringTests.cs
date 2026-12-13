// K1C (제작 Celeris K1 구현 C, 2026-11-13): the game wiring of K1 (AIPlanner.CraftAsk.cs and the hooks) read from the sources —
// Unity cannot run here, so the places are pinned: the upper LLM call at the take is gone, the ask goes through the common AIYesNo
// with the K1 words and options, the code's decisions are NoteCode, the outcomes Note, a blocked step done first goes back without
// a stop, C5 is not run for it, smelt_ready and the 'unused result' pause know the step done first, the report marks it.
using System;
using System.IO;

public static class CraftAskWiringTests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static string Between(string s, string from, string to) { int a = s.IndexOf(from, StringComparison.Ordinal); if (a < 0) return ""; int b = s.IndexOf(to, a + from.Length, StringComparison.Ordinal); return b < 0 ? s.Substring(a) : s.Substring(a, b - a); }

    public static void Run()
    {
        string pl = Src("AIPlanner.cs"), ca = Src("AIPlanner.CraftAsk.cs"), mat = Src("AIPlanner.Materials.cs"), sm = Src("AISmelt.cs"), sw = Src(Path.Combine("Core", "AIPlanSmeltWait.cs"));
        string tick = Between(ca, "private static void TickSmeltWait(", "private static void K1Apply(");
        Program.Check(pl.Contains("        TickSmeltWait(server, player, now);") && !pl.Contains("private static void TickSmeltWait(") && tick != ""
            && !tick.Contains("RequestReplan") && !tick.Contains("Report(") && !sw.Contains("TakeText(") && !pl.Contains("AIPlanSmeltWait.TakeText"),
            "K1C take: the upper LLM call at the take (TakeText, RequestReplan) is gone; the 2 s look is K1's, behind craftscript");
        Program.Check(!tick.Contains("AIYesNo.Ask(") && !tick.Contains("AIYesNo.TryGet(")
            && tick.Contains("AIYesNo.NoteCode(AIAgent.Cur, key, K1Params.QuestionId,") && tick.Contains("K1Flow.Next(") && tick.Contains("K1Rule.Screen(f, cand)") && tick.Contains("K1Order.Ok("),
            "K1C decide (손 규칙 2026-11-13): no AIYesNo.Ask / TryGet (Celeris is not asked); every decision NoteCode; the order check on the candidate");
        Program.Check(tick.Contains("AIBrain.InCombatNow || _req != null") && tick.Contains("K1Flow.Candidate(f, S.Plan, take, st,"),
            "K1C decide: not in a fight nor while a report is on the way (its answer would go stale after the step changes); a step put back is not tried again at this take");
        Program.Check(ca.Contains("AIYesNo.Note(AIAgent.Cur, e.AskKey, K1Json.Outcome(") && ca.Contains("K1Json.WaitOutcome(") && ca.Contains("CRAFT-ASK q=K1"),
            "K1C record: the outcome of a step done first and of a wait are Notes of the same key; CRAFT-ASK log lines");
        string apply = Between(ca, "private static void K1Apply(", "internal static string FirstTakeStation");
        Program.Check(apply.Contains("S.Plan.MoveToCurrent(x, takeKey, key, now, left, station, output)") && apply.Contains("AddEventRecord(EventRecord.CraftK1MovedAhead(left, StepRefFact.Of(x), S.Plan.Source), force: true);")
            && apply.Contains("AIGoals.ClearGoal(") && apply.Contains("StartMovedStep(server, player, now);") && !apply.Contains("Report(") && !apply.Contains("RequestReplan"),
            "K1C apply: the step is moved before the take, the event is kept for the next report (no call), the take goal is put down and the moved step starts");
        Program.Check(PlannerStartScene.Run("moved", "reject", first: true) == "share-first defer-store chest-store route-store owed-store check-store-dirty back"
            && PlannerStartScene.Run("moved", "ready", first: true).EndsWith("goal-store budget", StringComparison.Ordinal),
            "K1C start: StartNextStep without Advance (the 공용 side's ShareBeforeStep only called); a step done first that cannot start goes back");
        string sr = Src("AIPlanner.StepResult.cs"), notDone = Between(sr, "internal static void Settle(", "\n    }\n");
        int hook = sr.IndexOf("handled = CodeHandles(", StringComparison.Ordinal), hold = sr.IndexOf("case SettleStep.Hold: HoldNow(server, player, r, now);", StringComparison.Ordinal);
        Program.Check(hook >= 0 && hold > hook && Between(sr, "private static bool CodeHandles(", "\n    }\n").Contains("K1PutBack(server, player, now, \"blocked\", K1PutBackKind.StepEnded,"), "K1C blocked: a step done first that ends not done goes back before the hold and the report");
        Program.Check(Between(sr, "private static bool CodeHandles(", "\n    }\n").Contains("if (S.Plan.IsFirst(S.Plan.Current) && K1PutBack(server, player, now, \"blocked\", K1PutBackKind.StepEnded, trigger: trigger, detail: r.What, orphaned: r.Path == StepPath.Orphaned))") && pl.Contains("Path = StepPath.Orphaned"),
            "K1C lost goal: a step done first whose goal was cleared outside the plan goes back (no stop)");
        Program.Check(Between(mat, "internal static bool BlockedRecheck(", "internal static string BlockedAgain(").Contains("if (S.Plan.IsFirst(st)) return false;"),
            "K1C C5: the blocked recheck (preparation put in) is not run for a step done first — it goes back instead");
        Program.Check(Between(sm, "public static List<SmeltAlertEvent> TakeReadyEvents()", "public static void Command(").Contains("AIPlanner.FirstTakeStation()")
            && Between(sm, "private static void RecordUnused(", "public static string UnusedAfterStep(").Contains("AIPlanner.PlanRestWithEarly()"),
            "K1C smelt: no smelt_ready for the take a step is done first for; the 'unused result' pause counts the steps done first");
        Program.Check(ca.Contains("K1Budget(server, player, now);") && ca.Contains("it.Budget(S.Plan.IsFirst(S.Plan.Current), now)"), "K1C budget: a step done first running too long goes back (the 2 s tick)");
        // 제련 겹침 K-1 (design 4-4): the fact 'the others put here in the last 5 minutes' is read from their put records, not the constant 0
        string others = Between(sm, "internal static int OthersPutRecent(", "\n    }\n");
        Program.Check(!ca.Contains("f.OthersPut = 0") && ca.Contains("f.OthersPut = AISmelt.OthersPutRecent(f.Station, f.Output, AISmelt.OthersPutWindowSec);")
            && others.Contains("ReferenceEquals(a, me)") && others.Contains("now - l.PutUnix <= windowSec") && sm.Contains("public const long OthersPutWindowSec = 300;"),
            "K1C others put (제련 겹침 K-1): the other members' put records at that station and result in the last 300 s, not mine, not the constant 0");
    }
}
