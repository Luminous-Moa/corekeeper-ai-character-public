// WORLDSWAP: one game run, the world changed — the last world's memory not carried into the next (Unity only: read from the sources).
// The world id read before the base area's frame (AIPlayerSpikeMod.FreshWorldId; the base area and the base design enter by WorldIdNow,
// null till it is read), '/ai on · off' write the world of now, a reset member's goal observation words and last goal cleared, the widen chests'
// 'no chest can be made' forgotten with the widen session.
using System;
using System.IO;

public static class WorldSwapSourceTests
{
    public static void Run() { Order(); Readers(); Commands(); Memory(); }

    static void Check(bool ok, string what) => Program.Check(ok, "WORLDSWAP " + what);
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal);
        if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int j = b; j < src.Length; j++) { if (src[j] == '{') depth++; else if (src[j] == '}' && --depth == 0) return src.Substring(i, j - i + 1); }
        return "";
    }

    static void Order()
    {
        string mod = Src("AIPlayerSpikeMod.cs");
        string up = Body(mod, "public void Update()"), fresh = Body(mod, "private static void FreshWorldId(bool hosted, World server)");
        int f = up.IndexOf("FreshWorldId(hosted, server);", StringComparison.Ordinal), hosted = up.IndexOf("hosted = InHostedGame(out server);", StringComparison.Ordinal);
        int area = up.IndexOf("AIBaseArea.Frame(hosted, server);", StringComparison.Ordinal), ticks = up.IndexOf("Tick(hosted, server);", StringComparison.Ordinal);
        Check(hosted > 0 && f > hosted && area > f && ticks > area
              && fresh.Contains("if (!hosted || server == null || !server.IsCreated) { _worldIdFresh = false; _worldIdServer = null; return; }")
              && fresh.Contains("if (!ReferenceEquals(server, _worldIdServer)) { _worldIdFresh = false; _worldIdServer = server; }")
              && fresh.Contains("if (TryGetWorldId(server, out string wid)) { WorldId = wid; _worldIdFresh = true; }")
              && mod.Contains("internal static string WorldIdNow => _worldIdFresh ? WorldId : null;"),
            "Update reads the world id (TryGetWorldId) after the hosted check and before the base area's frame and the members' ticks; out of the hosted game, or another server world, it is read again (WorldId itself kept for the leave's saves)");
    }

    static void Readers()
    {
        string area = Body(Src("AIBaseArea.cs"), "public static void Frame(bool hosted, World server)"), plan = Body(Src("AIBasePlan.cs"), "public static void Frame(World server, JudgeFlow flow)");
        Check(area.Contains("string w = AIPlayerSpikeMod.WorldIdNow;") && !area.Contains("AIPlayerSpikeMod.WorldId;") && plan.Contains("string w = AIPlayerSpikeMod.WorldIdNow;") && !plan.Contains("AIPlayerSpikeMod.WorldId;"),
            "AIBaseArea.Frame and AIBasePlan.Frame enter by WorldIdNow (not the last world's id on a new world's first frame)");
    }

    static void Commands()
    {
        string mod = Src("AIPlayerSpikeMod.cs");
        string on = Body(mod, "private static void TurnOn(int order = 0)"), off = Body(mod, "private static void TurnOff(World server)");
        Check(on.Contains("AIWorldSettings.SetMember(WorldIdNow, AIAgent.Cur.Id, true);") && off.Contains("AIWorldSettings.SetMember(WorldIdNow, AIAgent.Cur.Id, false);") && off.Contains("AIWorldSettings.Members(WorldIdNow)")
              && on.IndexOf("if (WorldIdNow == null)", StringComparison.Ordinal) >= 0 && on.IndexOf("if (WorldIdNow == null)", StringComparison.Ordinal) < on.IndexOf("SetMember(", StringComparison.Ordinal)
              && off.IndexOf("if (WorldIdNow == null)", StringComparison.Ordinal) >= 0 && off.IndexOf("if (WorldIdNow == null)", StringComparison.Ordinal) < off.IndexOf("SetMember(", StringComparison.Ordinal)
              && on.Contains("월드 정보를 아직 읽지 못함"),
            "'/ai on · off' write the world of now (WorldIdNow) — not read yet: said so, nothing written to the last world's setting");
    }

    static void Memory()
    {
        string brain = Body(Src("AIBrain.cs"), "public static void Reset()"), goals = Src("AIGoals.cs");
        string widen = Body(Src("AIBasePlan.Widen.cs"), "static void LeaveWidenSession()"), store = Src("AIBaseWidenStoreRun.cs");
        Check(brain.Contains("AIGoals.ResetObservation();") && brain.IndexOf("AIGoals.ResetObservation();", StringComparison.Ordinal) > brain.IndexOf("Goal = new AIGoal();", StringComparison.Ordinal)
              && goals.Contains("public static void ResetObservation() { var s = S; s.Completion = s.Blocked = \"\"; s.CompletionTimelineSeq = 0; s.BlockedTimelineSeq = 0; s.CompletionUnix = 0; s.BlockedUnix = 0; s.CompletionFact = GoalCompletionFact.Empty; s.BlockedFact = GoalBlockedFact.Empty; }"),
            "AIBrain.Reset clears the goal's observation fields (completion, blocked; the judge's rev count kept) with the goal");
        string reset = Body(Src("AIPlanner.cs"), "public static void Reset(string why = \"reset\")");
        Check(reset.Contains("S.LastEnd = null; S.DownGoal = null;")
              && reset.Contains("ClearEvents(resetSeq: true);")
              && reset.Contains("S.Delivery = null;")
              && reset.Contains("S.DownGoalGen = 0;")
              && reset.Contains("S.LastAnsweredReportId = 0; S.LastAnsweredReportUnix = 0; S.LastAnsweredEventSeq = 0;")
              && reset.Contains("S.LastDecision = null;"),
            "AIPlanner.Reset clears the last goal (its text, time, why, source), the last end, delivery, event queue, interval boundary and the last decision (프롬프트 구조 2·8a단계): the next join's first report has no stale state of the last world");
        Check(widen.Contains("AIBaseWidenStoreRun.Forget();") && store.Contains("internal static void Forget() { _noMake.Clear(); _hostSince.Clear(); }"),
            "the widen session left (a world left): the chests' 'no chest can be made' and host-wait times forgotten (the next world's d1 is another job)");
    }
}
