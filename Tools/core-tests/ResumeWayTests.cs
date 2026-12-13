// ResumeWayTests (RMW): live WayValue resume text (choice and report), no stale .Suspended.desc,
// TargetOf .targetLabel-free contract, and PrepareReport -> ReadResume read-only snapshot wiring.
using System;
using System.IO;

public static class ResumeWayTests
{
    static void Check(bool ok, string what) => Program.Check(ok, what);

    public static void Run()
    {
        Rmw1_KnownWay();
        Rmw2_PartialWay();
        Rmw3_UnknownAndNullCases();
        Rmw4_SourceWiring();
    }

    static void Rmw1_KnownWay()
    {
        var t = new ResumeTarget { Kind = "gather_group", Key = "ore:52,18", Label = "CopperOre", Item = "CopperOre", HasTile = true, X = 52, Y = 18, ChosenAt = 10f };
        var way = AIWayRules.FromKnown(12, new WayWalls(0), 0f, 0, 0f, 1030f);
        string choice = ExpeditionResumeText.Desc(t, way, 1020f);
        string report = ExpeditionReportText.Resume(t, way, 1020f);
        Check(choice.Contains("원작업 재개 — CopperOre @(52,18)")
              && choice.Contains("17분 0초 전 보류")
              && choice.Contains("지금 기준 아는 길 12칸, 약 2초")
              && report == "CopperOre @(52,18) (17분 0초 전 보류, 지금 기준 아는 길 12칸, 약 2초)",
            $"RMW1 known way updates choice & report live ('{report}')");
    }

    static void Rmw2_PartialWay()
    {
        var t = new ResumeTarget { Kind = "mine", Key = "ore:100,20", Label = "TinOre", Item = "TinOre", HasTile = true, X = 100, Y = 20 };
        var way = AIWayRules.FromPartial(40, new WayWalls(natural: 2), 1.0f, 0, 0f, WayCut.WindowEdge, 48, 500f);
        string choice = ExpeditionResumeText.Desc(t, way, 95f);
        string report = ExpeditionReportText.Resume(t, way, 95f);
        Check(choice.Contains("확인 40칸, 부술 벽 2개") && choice.Contains("창 밖 남은 거리 어림 48칸")
              && report.Contains("1분 35초 전 보류") && report.Contains("확인 40칸") && report.Contains("창 밖 남은 거리 어림 48칸"),
            $"RMW2 partial way separates known and estimate ('{report}')");
    }

    static void Rmw3_UnknownAndNullCases()
    {
        var withTile = new ResumeTarget { Kind = "mine", Key = "ore:52,18", Label = "CopperOre", Item = "CopperOre", HasTile = true, X = 52, Y = 18 };
        string choiceUnk = ExpeditionResumeText.Desc(withTile, null, 140f);
        string reportUnk = ExpeditionReportText.Resume(withTile, null, 140f);
        Check(choiceUnk.Contains("CopperOre @(52,18)") && choiceUnk.Contains("2분 20초 전 보류, 지금 길 모름")
              && !choiceUnk.Contains("아는 길") && !choiceUnk.Contains("부술 벽")
              && reportUnk == "CopperOre @(52,18) (2분 20초 전 보류, 지금 길 모름)",
            $"RMW3 way==null with tile says '지금 길 모름' with zero stale numbers ('{reportUnk}')");

        var noTile = new ResumeTarget { Kind = "explore", Key = "exp:1", Label = "탐험", HasTile = false };
        string choiceNoTile = ExpeditionResumeText.Desc(noTile, null, 30f);
        string reportNoTile = ExpeditionReportText.Resume(noTile, null, 30f);
        Check(choiceNoTile.Contains("탐험 (30초 전 보류)") && !choiceNoTile.Contains("지금 길 모름")
              && reportNoTile == "탐험 (30초 전 보류)",
            $"RMW3 way==null without tile omits way clause ('{reportNoTile}')");

        Check(ExpeditionResumeText.Desc(null, null, 10f) == ""
              && ExpeditionReportText.Resume(null, null, 0f) == "현재 작업 맥락 유지",
            "RMW3 null target returns empty choice desc and '현재 작업 맥락 유지' report text");
    }

    static string ExtractMethod(string src, string signature)
    {
        int start = src.IndexOf(signature, StringComparison.Ordinal);
        if (start < 0) return "";
        int open = src.IndexOf('{', start);
        if (open < 0) return "";
        int depth = 0;
        for (int i = open; i < src.Length; i++)
        {
            if (src[i] == '{') depth++;
            else if (src[i] == '}' && --depth == 0) return src.Substring(start, i - start + 1);
        }
        return "";
    }

    static void Rmw4_SourceWiring()
    {
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string exp = File.ReadAllText(Path.Combine(scripts, "AIExpedition.cs"));
        string facts = File.ReadAllText(Path.Combine(scripts, "AIWayLayer.Facts.cs"));
        string cand = File.ReadAllText(Path.Combine(scripts, "AIBrain.Candidates.cs"));
        string targetOf = ExtractMethod(exp, "ResumeTarget TargetOf(");
        string prepare = ExtractMethod(exp, "public static void PrepareReport(");
        string refresh = ExtractMethod(facts, "internal static void RefreshResume(");
        string wayTo = ExtractMethod(facts, "internal static WayValue? WayTo(");
        string prepRoutes = ExtractMethod(cand, "public IEnumerable<int> PreparePublishedRoutes(");
        string readLine = "";
        foreach (var line in facts.Replace("\r\n", "\n").Split('\n'))
            if (line.Contains("bool ReadResume(")) { readLine = line.Trim(); break; }

        bool noStaleDesc = !exp.Contains(".Suspended.desc") && !exp.Contains(".Suspended?.desc");
        bool targetOfClean = targetOf.Length > 0 && !targetOf.Contains(".desc") && !targetOf.Contains(".targetLabel");
        bool prepareWires = prepare.Contains("AIWayLayer.Facts.RefreshResume(") && prepare.Contains("AIWayLayer.Facts.ClearResume()");
        bool readOnly = readLine.Contains("=> _resume.TryGetValue(") && !readLine.Contains("_resume[") && !readLine.Contains(".Add(") && !readLine.Contains(".Remove(") && !readLine.Contains(".Clear(");
        bool cacheOnly = !facts.Contains("AIBrain.PlanC(") && wayTo.Contains("AIBrain.TryCachedPlan(");
        bool prepSuspended = prepRoutes.Contains("AIExpedition.TrySuspendedTile(") && prepRoutes.Contains("PreparePlan(server, player, susTile)");
        bool composeStores = exp.Contains("            AIWayLayer.Facts.StoreResume(server, player, target, way, now);\n") && !exp.Contains("if (!AIInventoryMenu.Active) AIWayLayer.Facts.StoreResume(");
        bool refreshContract = refresh.Contains("AIBrain.TryCachedPlan(server, player, suspended.tile, out var cached)")
            && refresh.Contains("FromPlan(cached, now)")
            && refresh.Contains("prev.Target != null && prev.Target.Key == target.Key && prev.Way.HasValue")
            && refresh.Contains("From = prev.From, HasFrom = prev.HasFrom, CapturedAt = prev.CapturedAt");

        Check(noStaleDesc && targetOfClean && prepareWires && readOnly
              && exp.Contains("AIWayLayer.Facts.WayTo(") && exp.Contains("AIWayLayer.Facts.ReadResume(")
              && cacheOnly && prepSuspended && composeStores && refreshContract,
            $"RMW4 wiring: noStaleDesc={noStaleDesc}, targetOfClean={targetOfClean}, prepareWires={prepareWires}, readOnly={readOnly}, cacheOnly={cacheOnly}, prepSuspended={prepSuspended}, composeStores={composeStores}, refreshContract={refreshContract}");
    }
}
