// Gear reports renew the main-base lease, resolve pending answers and reset their per-world state.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class UnusedTests
{
    public static void RunFix1()
    {
        // ---- 중-1 (HEAD): only a report that may carry the gear lines takes / renews the lease
        var lease = new UnusedAskLease(); long t = 5_000_000, L = UnusedAskLease.LeaseMs;
        lease.World("w1");
        bool a = lease.Look("main", "Gemini", true, true, t);
        for (long k = 1; k <= 7; k++) lease.Look("main", "Gemini", true, false, t + k * 120_000);   // under the host's stop: periodic every 2 min, may not ask
        bool heldOn = lease.Holder("main", t + L - 1) == "Gemini", lapsed = lease.Holder("main", t + L + 1) == null, other = lease.Look("main", "Grok", true, true, t + L + 2);
        bool renew = lease.Look("main", "Grok", true, true, t + L + L - 5) && lease.Holder("main", t + 2 * L + 100) == "Grok";
        bool leave = !lease.Look("main", "Grok", false, true, t + 2 * L + 200) && lease.Holder("main", t + 2 * L + 200) == null;
        Check(a && heldOn && lapsed && other && renew && leave,
            "FIX1 중-1: a member under the host's stop (its reports may not ask) renews nothing — the lease lapses after 15 min and another member takes it; a report that may ask renews; outside the base releases");
        // ---- 하-1: a new session's first lease is not cleared after it is taken (the world looked at first)
        var l2 = new UnusedAskLease();
        l2.World("w1"); bool first = l2.Look("main", "Gemini", true, true, t);
        l2.World("w1"); bool second = l2.Look("main", "Grok", true, true, t + 1);
        l2.World("w2"); bool newWorld = l2.Holder("main", t + 2) == null && l2.Look("main", "Grok", true, true, t + 3);
        Check(first && !second && newWorld, "FIX1 하-1: the first lease of a session holds (the second member does not ask too); another world clears it");

        var facts = Scene3();
        var lines = AIUnusedGear.Lines(facts, p => p.At == GearAt.Bag && p.Owner == facts.Me && !p.Guard);
        const int report = 77;
        void Answer(string name, bool pending, bool talk, bool taken, AskEndAct expected)
        {
            var asked = new AIUnusedAsked();
            asked.Asked(report, lines, 100f);
            if (pending)
            {
                asked.Pending = new Dictionary<string, string> { ["u1"] = "unused" };
                asked.PendingTalkOnly = talk;
                asked.PendingReport = report;
            }
            var action = AITidyAskEnd.Decide(asked, report, taken);
            AITidyAskEnd.ClearPending(asked);
            if (action == AskEndAct.Drop) asked.Dropped();
            if (action == AskEndAct.Take) asked.Taken();
            Check(action == expected && asked.Report == -1 && asked.PendingReport == -1 && asked.Pending == null
                && asked.Shows(lines.Sig, 150f) == (expected == AskEndAct.Drop), $"FIX1 {name}: gear {action}, pending answer cleared");
        }
        Answer("refused before Apply", false, false, false, AskEndAct.Drop);
        Answer("stale twice", true, true, true, AskEndAct.Drop);
        Answer("refused plan, answer taken", true, false, true, AskEndAct.Take);
        Answer("plan limit re-ask", true, false, false, AskEndAct.Drop);
        Answer("bridge error", false, false, false, AskEndAct.Drop);
        var withoutLines = new AIUnusedAsked { Pending = new Dictionary<string, string> { ["u1"] = "keep" }, PendingReport = report };
        Check(AITidyAskEnd.Decide(withoutLines, report, true) == AskEndAct.Take && AITidyAskEnd.Decide(withoutLines, report + 1, true) == AskEndAct.None,
            "FIX1 gear sent without a question is handled only by the matching report");
        withoutLines.Pending = null;
        withoutLines.PendingBad = new List<string> { "bad" };
        Check(AITidyAskEnd.Decide(withoutLines, report, true) == AskEndAct.Take && AITidyAskEnd.Decide(new AIUnusedAsked(), report, true) == AskEndAct.None,
            "FIX1 malformed gear numbers reach the refusal path; no gear or question skips it");

        string un = BagTidyTests.Src("AIPlanner.Unused.cs");
        int world = un.IndexOf("lease.World(AIPlayerSpikeMod.WorldId ?? \"\");", StringComparison.Ordinal);
        Check(world >= 0 && world < un.IndexOf("lease.Look(", StringComparison.Ordinal) && !un.Contains("Lease.Clear()") && !un.Contains("Renew("),
            "FIX1 the lease sets the world before looking, and only the look can renew it");

        // ---- 고침 2 (검수 중-3): another world starts the per-world values again (a memory-only / dirty mark of one world never reaches another),
        // and that reset is live code in UnusedJudged (not swallowed by an end-of-line comment: read with the comments off)
        var slot = new GearJudgedSlot(); slot.Reset("w1"); slot.J = new GearJudged(); slot.MemoryOnly = true; slot.Dirty = true; slot.Lease.World("w1"); slot.Lease.Look("main", "Gemini", true, true, t);
        slot.Reset("w2"); slot.Lease.World("w2");
        Check(slot.World == "w2" && slot.J == null && !slot.MemoryOnly && !slot.Dirty && slot.Lease.Holder("main", t + 1) == null,
            "FIX2 중-3: another world — the ledger, its memory-only and dirty marks and the lease start again");
        var judged = un; int js = judged.IndexOf("private static GearJudged UnusedJudged()", StringComparison.Ordinal), je = judged.IndexOf("string path = UnusedJudgedPath(w);", js, StringComparison.Ordinal);
        var code = js > 0 && je > js ? judged.Substring(js, je - js).Split('\n').Select(line => line.Split(new[] { "//" }, StringSplitOptions.None)[0].Trim()).Where(x => x != "").ToList() : new List<string>();
        Check(code.Contains("u.Reset(w);") && !code.Any(x => x.StartsWith("u.World = w", StringComparison.Ordinal)), "FIX2 중-3 wiring: UnusedJudged resets the slot by a live statement (u.Reset(w); with the comments off) before it reads the file");
    }
}
