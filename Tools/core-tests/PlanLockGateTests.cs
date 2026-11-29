// PLG: a plan step waits while the detonate time lock holds (채집 쪽 합의, AIDetonate.LockedFor) and starts once it is gone —
// the next step after one that ended (StartNextStep) and step 1 of a set received under the lock (Apply).
using System;
using System.Collections.Generic;
using System.IO;

public static class PlanLockGateTests
{
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run()
    {
        // a few ticks: the lock holds twice, then is gone — the waiting step starts on the first tick after it (and only then)
        foreach (var (next, current, want) in new[] { (true, false, AIPlanLockGate.Go.NextStep), (false, true, AIPlanLockGate.Go.CurrentStep) })
        {
            bool planNext = next, startCurrent = current; var seen = new List<AIPlanLockGate.Go>(); int started = -1;
            bool[] locked = { true, true, false, false };
            for (int t = 0; t < locked.Length; t++)
            {
                var go = AIPlanLockGate.Tick(locked[t], planNext, startCurrent);
                seen.Add(go);
                if (go == AIPlanLockGate.Go.NextStep || go == AIPlanLockGate.Go.CurrentStep) { started = t; planNext = false; startCurrent = false; }
            }
            Program.Check(seen[0] == AIPlanLockGate.Go.Wait && seen[1] == AIPlanLockGate.Go.Wait && seen[2] == want && seen[3] == AIPlanLockGate.Go.None && started == 2,
                $"lock: a waiting {(next ? "next step" : "received step 1")} waits while locked and starts on the first tick after: {string.Join(",", seen)}");
        }
        Program.Check(AIPlanLockGate.Tick(true, false, false) == AIPlanLockGate.Go.None && AIPlanLockGate.DeferFirstStep(true) && !AIPlanLockGate.DeferFirstStep(false),
            "lock: nothing waiting → nothing; a set received under the lock defers its step 1 (no recheck, no fail branch)");
        string pl = Src("AIPlanner.cs");
        int adv = pl.IndexOf("var st = S.Plan.Advance();", pl.IndexOf("private static void StartNextStep("));
        int lk = pl.IndexOf("if (AIDetonate.LockedFor(AIAgent.Cur)) { S._planNext = true; return; }");
        int defer = pl.IndexOf("bool deferFirst = AIPlanLockGate.DeferFirstStep(AIDetonate.LockedFor(AIAgent.Cur));"), re = pl.IndexOf("if (!deferFirst && AIPlanReceive.Recheck("),
            branch = pl.IndexOf("if (deferFirst)\n"), fail = pl.IndexOf("if (AIPlanReceive.After(recheck) == AIPlanReceive.Branch.Salvage)");
        Program.Check(lk > 0 && lk < adv && defer > 0 && defer < re && branch > re && branch < fail && pl.Contains("S._startCurrent = true;")
            && pl.Contains("if (S._startCurrent && AIPlanLockGate.Tick(AIDetonate.LockedFor(AIAgent.Cur), false, true) == AIPlanLockGate.Go.CurrentStep)")
            && pl.Contains("PlanOrphaned(S.Plan.Active, S._planNext || S._startCurrent || S.Plan.Paused != null,"),
            "lock (wiring): StartNextStep returns before Advance keeping _planNext; Apply takes the set and leaves step 1 to the tick (before the recheck and the fail branch); the waiting plan is not 'orphaned'");
    }
}
