// WayRulesTests (WVR): verified vs estimated way values, judgment Est-isolation,
// exclusive wall classification, and FillCost known-time parity.
using System;
using System.IO;

public static class WayRulesTests
{
    static void Check(bool ok, string what) => Program.Check(ok, what);

    public static void Run()
    {
        Wvr1_FromKnown();
        Wvr2_FromPartialAndFillCost();
        Wvr3_JudgmentIgnoresEstimateAndWallsExclusive();
        Wvr4_InRangePlanNoneLine();
        Wvr5_FactsSourceContract();
    }

    static void Wvr1_FromKnown()
    {
        var walls = new WayWalls(natural: 2, placed: 0, root: 0, objects: 0);
        var w = AIWayRules.FromKnown(38, walls, 1.5f, 0, 0f, 100f);
        string text = WayWords.Describe(w);
        float expectedSec = 38f / AIWayRules.WalkSpeed + 1.5f;
        Check(w.Reaches && w.Cut == WayCut.None && !w.IsPartial && !w.HasEstimate
              && w.KnownTiles == 38 && w.KnownWalls.Total == 2
              && !w.EstTiles.HasValue && !w.EstSeconds.HasValue
              && Math.Abs(w.KnownSeconds - expectedSec) < 0.001f
              && Math.Abs(AIWayRules.WalkSpeed - AIMoveEstimate.WalkSpeed) < 0.0001f
              && text.StartsWith("아는 길 38칸, 부술 벽 2개, 약 ", StringComparison.Ordinal)
              && !text.Contains("어림"),
            $"WVR1 FromKnown: reaches, no estimate, no '어림' ('{text}')");

        var open = AIWayRules.FromKnown(12, new WayWalls(0), 0f, 0, 0f, 100f);
        string openText = WayWords.Describe(open);
        Check(open.KnownWalls.Total == 0 && !open.KnownWalls.Any
              && openText == "아는 길 12칸, 약 2초" && !openText.Contains("부술 벽"),
            $"WVR1 FromKnown open way omits wall clause ('{openText}')");
    }

    static void Wvr2_FromPartialAndFillCost()
    {
        float fillSecEach = (AIFillCross.FillCost - 1) / AIMoveEstimate.WalkSpeed;
        float digSec = AIMoveEstimate.Seconds(0, 4);
        var walls = new WayWalls(natural: 1, placed: 1, root: 2, objects: 1);

        var edge = AIWayRules.FromPartial(40, walls, digSec, 2, fillSecEach, WayCut.WindowEdge, 48, 200f);
        float expectedKnownSec = 40f / AIWayRules.WalkSpeed + digSec + 2 * fillSecEach;
        float expectedEstSec = 48f / AIWayRules.WalkSpeed;
        string edgeText = WayWords.Describe(edge);
        Check(!edge.Reaches && edge.IsPartial && edge.Cut == WayCut.WindowEdge && edge.HasEstimate
              && Math.Abs(edge.KnownSeconds - expectedKnownSec) < 0.001f
              && edge.EstTiles == 48 && edge.EstSeconds.HasValue && Math.Abs(edge.EstSeconds.Value - expectedEstSec) < 0.001f
              && edgeText.Contains("확인 40칸") && edgeText.Contains("부술 벽 2개(놓인 벽 1개 포함)")
              && edgeText.Contains("뿌리 2개") && edgeText.Contains("물체 1개")
              && edgeText.Contains("창 밖 남은 거리 어림 48칸"),
            $"WVR2 WindowEdge partial separates known (with FillCost) and estimate ('{edgeText}')");

        var unseen = AIWayRules.FromPartial(18, new WayWalls(0), 0f, 0, fillSecEach, WayCut.UnseenFront, 25, 200f);
        string unseenText = WayWords.Describe(unseen);
        Check(!unseen.Reaches && unseen.Cut == WayCut.UnseenFront && unseen.HasEstimate
              && unseenText.StartsWith("미탐 앞 확인 18칸", StringComparison.Ordinal)
              && unseenText.Contains("남은 거리 어림 25칸"),
            $"WVR2 UnseenFront partial labels unseen frontier ('{unseenText}')");

        var zeroRest = AIWayRules.FromPartial(30, new WayWalls(0), 0f, 0, fillSecEach, WayCut.WindowEdge, 0, 200f);
        string zeroText = WayWords.Describe(zeroRest);
        Check(!zeroRest.Reaches && zeroRest.Cut == WayCut.WindowEdge && !zeroRest.HasEstimate
              && !zeroRest.EstTiles.HasValue && !zeroRest.EstSeconds.HasValue
              && zeroText.StartsWith("확인 30칸", StringComparison.Ordinal) && !zeroText.Contains("어림"),
            $"WVR2 partial with estRestTiles==0 omits '어림' ('{zeroText}')");
    }

    static void Wvr3_JudgmentIgnoresEstimateAndWallsExclusive()
    {
        var walls = new WayWalls(natural: 2, placed: 1, root: 1, objects: 1);
        Check(walls.Total == 5 && walls.WallsOnly == 3 && walls.Any,
            $"WVR3 WayWalls exclusive total ({walls.Total}, wallsOnly={walls.WallsOnly})");

        var clamped = new WayWalls(-3, -1, -2, -4);
        Check(clamped.Total == 0 && !clamped.Any, "WVR3 WayWalls clamps negative counts to 0");

        var smallEst = AIWayRules.FromPartial(20, new WayWalls(4), 0f, 0, 0f, WayCut.WindowEdge, 1, 10f);
        var hugeEst = AIWayRules.FromPartial(20, new WayWalls(4), 0f, 0, 0f, WayCut.WindowEdge, 99999, 10f);
        var known = AIWayRules.FromKnown(20, new WayWalls(4), 0f, 0, 0f, 10f);

        Check((smallEst.KnownWalls.Total > 4) == (hugeEst.KnownWalls.Total > 4)
              && !(hugeEst.KnownWalls.Total > 4)
              && hugeEst.KnownWalls.Total > 3
              && smallEst.KnownTiles == hugeEst.KnownTiles
              && hugeEst.KnownTiles == 20
              && smallEst.KnownWalls.Total == hugeEst.KnownWalls.Total
              && hugeEst.KnownWalls.Total == 4
              && !(smallEst.Reaches && smallEst.Cut == WayCut.None)
              && !(hugeEst.Reaches && hugeEst.Cut == WayCut.None)
              && (known.Reaches && known.Cut == WayCut.None),
            "WVR3 WayValue judgments (KnownWalls.Total, KnownTiles, Reaches/Cut) never read EstTiles/EstSeconds");
    }

    static void Wvr4_InRangePlanNoneLine()
    {
        string lineWithBlocks = WayWords.InRangePlanNoneLine("목표 쪽 도구 부족 벽 22개");
        string lineEmpty = WayWords.InRangePlanNoneLine("");
        Check(lineWithBlocks == "직전 범위 안에서 길 없음 확인(목표 쪽 도구 부족 벽 22개)"
              && lineEmpty == "직전 범위 안에서 길 없음 확인",
            $"WVR4 InRangePlanNoneLine ('{lineWithBlocks}')");
    }

    static void Wvr5_FactsSourceContract()
    {
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string facts = File.ReadAllText(Path.Combine(scripts, "AIWayLayer.Facts.cs"));
        string mem = File.ReadAllText(Path.Combine(scripts, "AIWayLayer.Memory.cs"));
        string ms = File.ReadAllText(Path.Combine(scripts, "AIBrain.MoveScript.cs"));
        Check(facts.Contains("b.kind == PathBreak.RootTile")
              && facts.Contains("b.kind == PathBreak.Object")
              && facts.Contains("if (server == null || !server.IsCreated) return null;")
              && facts.Contains("AIBrain.TryCachedPlan(server, player, target.tile, out var cached)")
              && facts.Contains("(AIFillCross.FillCost - 1) / AIMoveEstimate.WalkSpeed")
              && mem.Contains("Facts.ClearResume();")
              && ms.Contains("internal static bool TryCachedPlan("),
            "WVR5 AIWayLayer.Facts.cs uses b.kind tuple field, server null guard, TryCachedPlan, FillCost parity, and SaveNow ClearResume hook");
    }
}
