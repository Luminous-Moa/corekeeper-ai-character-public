// IGP — frame profiler sections around the mod's per-frame work outside the members' ticks and the planner tick's parts
// (AIPlayerSpikeMod.Update, AIPlanner.Tick and its answer's settling), and the profiler's top flag kept for a watched name.
using System;
using System.IO;

public static class InstrGapsTests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");

    public static void Run()
    {
        string mod = Src("AIPlayerSpikeMod.cs"), pl = Src("AIPlanner.cs") + "\n" + Src("AIPlanner.Delivery.cs"), prof = Src("AIFrameProf.cs"), watch = Src("Core/AIPerfWatch.cs");

        // the four per-frame calls outside the members' ticks are top sections (the mod's share of a HITCH line)
        Program.Check(mod.Contains("using (AIFrameProf.Top(\"scenes.pump\")) AISceneLog.Pump();")
            && mod.Contains("using (AIFrameProf.Top(\"records.pump\")) AIRecords.Pump();")
            && mod.Contains("using (AIFrameProf.Top(\"basearea.frame\"))\n            try { AIBaseArea.Frame(hosted, server); }")
            && mod.Contains("using (AIFrameProf.Top(\"replies.flush\")) FlushReplies();"),
            "IGP 1. Update times the scene log pump, the records pump, the base area frame and the replies flush as top sections");

        // the planner tick's parts outside planner.answer, and the answer's settling after Answer
        string[] parts = { "pl.join\")) JoinStartTick(", "pl.sharewalk\")) ShareWalkTick(", "pl.pause\")) PauseSettle(-1, now);", "pl.next\")) StartNextStep(",
            "pl.deposit\")) DepositFirstRecheck(", "pl.bagtidy\")) BagTidyTick(", "pl.k3tick\")) K3Tick(", "pl.gear\")) TickGear(", "pl.smelt\")) TickSmelt(", "pl.finds\")) TickFinds(",
            "pl.orphan\"))\n        if (AIPlanRules.PlanOrphaned(", "pl.craftscript\"))\n        {\n        TickSmeltBatches(",
            "pl.held\"))\n        if (S.Delivery != null && S.Delivery.Held)\n",
            "pl.end.owed\")) OwedAfter(now);", "pl.end.alerts\"))\n            AlertsSettled(rid, alertsAccepted);", "pl.end.settle\"))\n        {" };
        string missing = "";
        foreach (var p in parts) if (!pl.Contains("using (AIFrameProf.S(\"" + p)) missing += " " + p;
        Program.Check(missing == "", "IGP 2. the planner tick's parts and the answer's settling are sections:" + (missing == "" ? " all" : " missing" + missing));

        // a name the PERF watch list registered first (not top) becomes top once Top() names it
        Program.Check(prof.Contains("if (_ids.TryGetValue(name, out int i)) { if (top) _top[i] = true; return i; }"),
            "IGP 3. AIFrameProf.Id keeps a name top once Top() names it, whoever registered it first");

        // every new section name is on the PERF watch line
        string[] names = { "scenes.pump", "records.pump", "basearea.frame", "replies.flush", "pl.join", "pl.next", "pl.end.owed", "pl.end.settle", "inv.errandpick", "chest.pairscan" };
        string off = "";
        foreach (var n in names) if (Array.IndexOf(AIPerfWatch.Watched, n) < 0) off += " " + n;
        Program.Check(off == "" && watch.Contains("\"pl.end.settle\","), "IGP 4. the new sections are watched on the PERF line:" + (off == "" ? " all" : " not" + off));
    }
}
