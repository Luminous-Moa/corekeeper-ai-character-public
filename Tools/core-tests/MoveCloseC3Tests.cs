using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class MoveCloseC3Tests
{
    static void Check(bool ok, string what) => Program.Check(ok, "MVC3 " + what);
    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    public static void Run()
    {
        StopWordsCanonicalTable();
        ZeroForkByEnum();
        ErrandFailKindCrossCheck();
        LegacyWallRefusalRemovedAndNoPath();
    }

    static void StopWordsCanonicalTable()
    {
        var wantOutcome = new Dictionary<MoveHalt, string>
        {
            [MoveHalt.None] = "",
            [MoveHalt.Gone] = "고른 출구가 사라짐",
            [MoveHalt.NavFail] = "이동 실패로 멈춤",
            [MoveHalt.Relost] = "지도가 바뀌어 고른 출구를 다시 못 찾음",
            [MoveHalt.DarkEdge] = "앞이 보이지 않아 멈춤",
            [MoveHalt.SideNone] = "고른 쪽 끝에 이어지는 통로 없음",
            [MoveHalt.SideMany] = "고른 쪽 끝에서 통로가 여럿",
            [MoveHalt.ArrivedNothing] = "고른 출구가 사라짐",
            [MoveHalt.Lost] = "통로를 확인하지 못해 멈춤",
            [MoveHalt.DarkWay] = "앞이 보이지 않아 멈춤",
            [MoveHalt.Fork] = "갈래에서 멈춤",
            [MoveHalt.Loop] = "이미 지나온 통로로 되돌아오는 순환",
            [MoveHalt.DeadEnd] = "막다른 길(통로 끝 또는 막힘)",
        };
        var wantShort = new Dictionary<MoveHalt, string>
        {
            [MoveHalt.None] = "",
            [MoveHalt.Gone] = "고른 출구가 사라짐",
            [MoveHalt.NavFail] = "이동 실패",
            [MoveHalt.Relost] = "지도가 바뀌어 고른 출구를 다시 못 찾음",
            [MoveHalt.DarkEdge] = "못 본 쪽 끝에서 더 안 보임",
            [MoveHalt.SideNone] = "고른 쪽이 다 보였고 이어지는 통로 없음",
            [MoveHalt.SideMany] = "고른 쪽이 다 보였고 통로가 여럿",
            [MoveHalt.ArrivedNothing] = "도착했는데 이어지는 곳이 안 보임",
            [MoveHalt.Lost] = "자리를 확인 못 함",
            [MoveHalt.DarkWay] = "통로 앞이 안 보임",
            [MoveHalt.Fork] = "통로 갈림길",
            [MoveHalt.Loop] = "고리(순환)",
            [MoveHalt.DeadEnd] = "막다른 길",
        };
        var bad = new List<string>();
        foreach (MoveHalt h in Enum.GetValues(typeof(MoveHalt)))
        {
            if (ExitOutcomes.OutcomeWord(h) != wantOutcome[h]) bad.Add($"out:{h}={ExitOutcomes.OutcomeWord(h)}");
            if (ExitOutcomes.ShortWord(h) != wantShort[h]) bad.Add($"short:{h}={ExitOutcomes.ShortWord(h)}");
            if (MoveRunState.HaltWords(h) != wantShort[h]) bad.Add($"halt:{h}={MoveRunState.HaltWords(h)}");
        }

        // Preserve unique WayNotes wording for DeadEndByThing and DarkEnd
        bool uniqueWayNotes = WayNotes.Say(WayReason.DeadEndByThing) == "막다른 길(생물·물체 막힘)"
            && WayNotes.Say(WayReason.DarkEnd) == "못 본 쪽 끝·통로 앞이 안 보임"
            && WayNotes.Say(WayReason.DeadEnd) == ExitOutcomes.ShortWord(MoveHalt.DeadEnd)
            && WayNotes.Say(WayReason.Loop) == ExitOutcomes.ShortWord(MoveHalt.Loop);

        // Value -> word consistency with AITravelRules and ExpBlocked.Outcomes
        bool ruleParity = AITravelRules.DeadEndHalt == ExitOutcomes.OutcomeWord(ExitOutcome.DeadEnd)
            && AITravelRules.LoopHalt == ExitOutcomes.OutcomeWord(ExitOutcome.Loop)
            && AITravelRules.ForkHalt == ExitOutcomes.OutcomeWord(ExitOutcome.Fork)
            && AITravelRules.DarkHalt == ExitOutcomes.OutcomeWord(ExitOutcome.DarkWay)
            && AITravelRules.LostHalt == ExitOutcomes.OutcomeWord(ExitOutcome.Lost)
            && AITravelRules.RelostHalt == ExitOutcomes.OutcomeWord(ExitOutcome.Relost)
            && ExpBlocked.Outcomes.Length == 6
            && ExpBlocked.Outcomes[0] == ExitOutcomes.OutcomeWord(ExitOutcome.Gone)
            && ExpBlocked.Outcomes[1] == ExitOutcomes.OutcomeWord(ExitOutcome.SideNone)
            && ExpBlocked.Outcomes[2] == ExitOutcomes.OutcomeWord(ExitOutcome.SideMany)
            && ExpBlocked.Outcomes[3] == ExitOutcomes.OutcomeWord(ExitOutcome.NavFail)
            && ExpBlocked.Outcomes[4] == ExitOutcomes.OutcomeWord(ExitOutcome.DeadEnd)
            && ExpBlocked.Outcomes[5] == ExitOutcomes.OutcomeWord(ExitOutcome.Loop);

        // Check AITravel uses ExitOutcomes.OutcomeWord for Gone / NavFail / SideNone / SideMany / Fork
        string travel = Src("AITravel.cs");
        bool travelWired = travel.Contains("ExitOutcomes.OutcomeWord(MoveHalt.Gone)")
            && travel.Contains("ExitOutcomes.OutcomeWord(MoveHalt.NavFail)")
            && travel.Contains("ExitOutcomes.OutcomeWord(MoveHalt.ArrivedNothing)")
            && travel.Contains("ExitOutcomes.OutcomeWord(MoveHalt.Fork)")
            && travel.Contains("ExitOutcomes.OutcomeWord(sideHalt)");

        Check(bad.Count == 0 && uniqueWayNotes && ruleParity && travelWired,
            $"1-7 canonical stop words table (bad={bad.Count}, unique={uniqueWayNotes}, parity={ruleParity}, travel={travelWired})");
    }

    static void ZeroForkByEnum()
    {
        bool positive = ExitOutcomes.StoodHalt(ExitOutcome.Fork) && ExitOutcomes.StoodHalt(ExitOutcome.DeadEnd)
            && ExitOutcomes.StoodHalt(ExitOutcome.Loop) && ExitOutcomes.StoodHalt(ExitOutcome.DarkWay)
            && ExitOutcomes.StoodHalt(ExitOutcome.DarkEdge) && ExitOutcomes.StoodHalt(ExitOutcome.Lost);
        bool negative = !ExitOutcomes.StoodHalt(ExitOutcome.Passed) && !ExitOutcomes.StoodHalt(ExitOutcome.Aborted)
            && !ExitOutcomes.StoodHalt(ExitOutcome.Gone) && !ExitOutcomes.StoodHalt(ExitOutcome.NavFail)
            && !ExitOutcomes.StoodHalt(ExitOutcome.Relost) && !ExitOutcomes.StoodHalt(ExitOutcome.SideNone)
            && !ExitOutcomes.StoodHalt(ExitOutcome.SideMany) && !ExitOutcomes.StoodHalt(ExitOutcome.ArrivedNothing);

        string travel = Src("AITravel.cs");
        string rules = Src("Core/AITravelRules.cs");
        string gather = Src("Core/AIGatherScript.cs");
        string moveRun = Src("Core/AIMoveRun.cs");
        string wayNotes = Src("Core/AIWayNotes.cs");
        bool wired = travel.Contains("internal static void NoteZeroFork(AITravelRules.Cell gate, int dir, AITravelRules.Cell from, ExitOutcome kind, string outcome, int steps) => AIWayLayer.Memory.ZeroStep(gate.X, gate.Y, dir, (from.X, from.Y), ExitOutcomes.StoodHalt(kind) && steps == 0, outcome);")
            && travel.Contains("if (!aborted) AITravel.NoteZeroFork(_branchGate, _branchDir, _at, kind, outcome, _branchSteps);")
            && !rules.Contains("StoodHalt(")
            && gather.Contains("WalkHaltWords.DeadEndShort")
            && moveRun.Contains("WalkHaltWords.NavFailShort")
            && moveRun.Contains("WalkHaltWords.DeadEndShort")
            && wayNotes.Contains("WalkHaltWords.LoopShort") && wayNotes.Contains("WalkHaltWords.DeadEndShort");

        Check(positive && negative && wired,
            $"#13 NoteZeroFork by ExitOutcome enum & canonical short words (pos={positive}, neg={negative}, wired={wired})");
    }

    static void ErrandFailKindCrossCheck()
    {
        // Counterexample 1: same walk-like Korean words with ErrandFailKind.Other must NOT classify as WalkBlocked
        string otherWithWalkText = AIStockWords.TriedChestWords(2, -12, "Wood", false, "기억한 상자 chest:2,-12로 가지 못함: 아는 길 없음(손 닿는 거리)", ErrandFailKind.Other);
        bool noFalseWalk = !otherWithWalkText.Contains("가는 길에서 막힘") && otherWithWalkText.EndsWith("— 그 상자 상태가 바뀌면 꺼낼 수 있음");

        // Counterexample 2: different words with ErrandFailKind.WalkBlocked MUST classify as WalkBlocked
        string walkCustomText = AIStockWords.TriedChestWords(2, -12, "Wood", false, "custom short reason", ErrandFailKind.WalkBlocked);
        bool walkByKind = walkCustomText == "상자 (2,-12)에 Wood 꺼내러 갔으나 가는 길에서 막힘(custom short reason) — 길이 열리면(막은 것이 비키거나 파이면) 꺼낼 수 있음";

        // Counterexample 3: MissingItem and ChestFull follow kind even when wording differs
        string missCustom = AIStockWords.TriedChestWords(2, -12, "Wood", false, "short item", ErrandFailKind.MissingItem);
        string fullCustom = AIStockWords.TriedChestWords(2, -12, "CopperBar", true, "no room", ErrandFailKind.ChestFull);
        bool missAndFullByKind = missCustom.EndsWith("— 그 상자에 Wood이(가) 들어오면 꺼낼 수 있음")
            && fullCustom.EndsWith("— 그 상자에 빈 칸이 생기면 넣을 수 있음");

        // Verify source wiring: no Korean Contains in TriedChestWords, missing chest is Other, cut while looking is None
        string sw = Src("Core/AIStockWords.cs");
        string inv = Src("AIInventory.cs");
        string cs = Src("AIBrain.CraftScript.cs");
        bool noKoreanParse = !sw.Contains("why.Contains(\"가지 못함\")") && !sw.Contains("why.Contains(\"다 들어가지 않음\")")
            && !sw.Contains("why.StartsWith(\"열어 보니 기억과 다름\"");
        bool invWired = inv.Contains("손 닿는 곳에 상자가 보이지 않음(부서졌거나 옮겨졌을 수 있음)\", ErrandFailKind.Other)")
            && inv.Contains("AIErrandLook.StopCut), _errandGoal, false, ErrandFailKind.None)")
            && inv.Contains("ErrandFailKind.WalkBlocked")
            && inv.Contains("ErrandFailKind.MissingItem")
            && inv.Contains("ErrandFailKind.ChestFull")
            && cs.Contains("AIStockWords.TriedChestWords(t.x, t.y, item, store, AIBase.ErrandFailWords, AIBase.ErrandFailKind)");

        Check(noFalseWalk && walkByKind && missAndFullByKind && noKoreanParse && invWired,
            $"1-7 ErrandFailKind cross-test (noFalseWalk={noFalseWalk}, walkByKind={walkByKind}, missFull={missAndFullByKind}, noParse={noKoreanParse}, wired={invWired})");
    }

    static void LegacyWallRefusalRemovedAndNoPath()
    {
        var P = MoveRunParams.Default;
        var me = new WayMemoryTests.Me();
        MoveRunFacts Goto(float now, AIWayMemory m, bool judged) => new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = now, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80,
            EnemyDist = -1f, RunningKey = "", SeenCells = 100,
            HasDest = true, DestX = 0f, DestY = 52f, DestLabel = "시험 장소",
            DestJudged = judged, Way = m, WayNow = me,
        };
        MoveRow Wait() => new MoveRow { Kind = "wait", Key = "wait", ExKey = "wait" };
        MoveRunRow NonDestWallRow() => new MoveRunRow
        {
            Kind = "dig", Key = "dig:0,40", ExKey = "dig:0,40", X = 0, Y = 40, Dist = 40,
            DigOut = true, OthersWalls = 1, OthersAt = "(0,40)", Explosive = false,
        };
        MoveRunRow DestWallRow(bool explosive) => new MoveRunRow
        {
            Kind = "dig", Key = "dig:0,50", ExKey = "dig:0,50", X = 0, Y = 50, Dist = 30,
            Progress = true, Dest = true, DestSteps = 30, DestWalls = 1,
            OthersWalls = 1, OthersAt = "(0,40)", Explosive = explosive,
        };

        // 1. ConfirmedNoWay + placed wall on non-dest row -> DestState.NoWay, NO legacy refusal, wall coord (0,40) in ReplanReason, NoPath recorded
        var m1 = new AIWayMemory();
        var s1 = new MoveRunState(701);
        // Make non-dest wall row unusable by marking it failed so Pick1 reaches Nothing with DestJudged=true
        var wRow = NonDestWallRow();
        m1.Note(WayPlace.Tile(0, 40), WayReason.Failed, "", new WayEvidence(), WayNotes.ActDest, "실패", 0f, me.Unix);
        var p1 = s1.Decide(new List<MoveRow> { wRow, Wait() }, Goto(1f, m1, judged: true), P);
        bool case1 = p1.Replan
            && p1.DestState != null && p1.DestState.Kind == DestStateKind.NoWay
            && !p1.ReplanReason.Contains("다시 막을 수 없어 부수지 않음")
            && p1.ReplanReason.Contains("아는 길 없음")
            && p1.ReplanReason.Contains("(0,40)")
            && m1.Find(WayPlace.Tile(0, 52), new WayNowAt(me, 2f))?.Reason == WayReason.NoPath;

        // 2. Unknown (outside window, judged=false) + placed wall -> DestState.Unknown, NO legacy refusal, coord preserved, 0 NoPath recorded
        var m2 = new AIWayMemory();
        m2.Note(WayPlace.Tile(0, 40), WayReason.Failed, "", new WayEvidence(), WayNotes.ActDest, "실패", 0f, me.Unix);
        var p2 = new MoveRunState(702).Decide(new List<MoveRow> { wRow, Wait() }, Goto(1f, m2, judged: false), P);
        bool case2 = p2.Replan
            && p2.DestState != null && p2.DestState.Kind == DestStateKind.Unknown
            && !p2.ReplanReason.Contains("다시 막을 수 없어 부수지 않음")
            && p2.ReplanReason.Contains("(0,40)")
            && m2.Find(WayPlace.Tile(0, 52), new WayNowAt(me, 2f)) == null;

        // 3. Dest row with placed wall excluded by Explosive -> NO legacy refusal, coord + explosive reason preserved, 0 NoPath recorded
        var m3 = new AIWayMemory();
        var p3 = new MoveRunState(703).Decide(new List<MoveRow> { DestWallRow(explosive: true), Wait() }, Goto(1f, m3, judged: true), P);
        bool case3 = p3.Replan
            && !p3.ReplanReason.Contains("다시 막을 수 없어 부수지 않음")
            && p3.ReplanReason.Contains("(0,40)")
            && p3.ReplanReason.Contains("폭발성 벽")
            && m3.Live.Count == 0;

        // 4. Dest row with placed wall excluded by 45s rest -> DestState.Resting, NO legacy refusal, coord preserved, 0 NoPath recorded
        var m4 = new AIWayMemory();
        var s4 = new MoveRunState(704);
        var r4 = DestWallRow(explosive: false);
        s4.Decide(new List<MoveRow> { r4, Wait() }, Goto(0f, m4, judged: true), P);
        s4.NoteEnd(new WalkEnd { RunKey = r4.Key, Status = WalkEndStatus.Failed, Reason = "길 실패" }, 1, 1f, P);
        var p4 = s4.Decide(new List<MoveRow> { r4, Wait() }, Goto(2f, m4, judged: true), P);
        bool case4 = p4.Replan
            && p4.DestState != null && p4.DestState.Kind == DestStateKind.Resting
            && !p4.ReplanReason.Contains("다시 막을 수 없어 부수지 않음")
            && p4.ReplanReason.Contains("(0,40)")
            && !m4.Live.Any(x => x.Reason == WayReason.NoPath);

        // 5. Mixed rows: non-explosive placed-wall row + separate explosive non-placed-wall row -> zero misattribution
        var m5 = new AIWayMemory();
        m5.Note(WayPlace.Tile(0, 40), WayReason.Failed, "", new WayEvidence(), WayNotes.ActDest, "실패", 0f, me.Unix);
        var boomOnlyRow = new MoveRunRow { Kind = "dig", Key = "dig:10,10", ExKey = "dig:10,10", X = 10, Y = 10, Dist = 10, DigOut = true, OthersWalls = 0, Explosive = true };
        var p5 = new MoveRunState(705).Decide(new List<MoveRow> { NonDestWallRow(), boomOnlyRow, Wait() }, Goto(1f, m5, judged: true), P);
        bool case5 = p5.Replan
            && p5.ReplanReason.Contains("놓인 벽 (0,40)을(를) 파고 지나간 뒤 메우는 선택지 1개.")
            && !p5.ReplanReason.Contains("놓인 벽 (0,40)을(를) 지나는 선택지 1개는 폭발성 벽이 있어 뺌.");

        // 6. Mixed rows: non-explosive placed-wall row (0,40) + separate explosive placed-wall row (10,20) -> each keeps its own reason
        var m6 = new AIWayMemory();
        m6.Note(WayPlace.Tile(0, 40), WayReason.Failed, "", new WayEvidence(), WayNotes.ActDest, "실패", 0f, me.Unix);
        var boomWallRow = new MoveRunRow { Kind = "dig", Key = "dig:10,20", ExKey = "dig:10,20", X = 10, Y = 20, Dist = 20, DigOut = true, OthersWalls = 1, OthersAt = "(10,20)", Explosive = true };
        var p6 = new MoveRunState(706).Decide(new List<MoveRow> { NonDestWallRow(), boomWallRow, Wait() }, Goto(1f, m6, judged: true), P);
        bool case6 = p6.Replan
            && p6.ReplanReason.Contains("놓인 벽 (0,40)을(를) 파고 지나간 뒤 메우는 선택지 1개.")
            && p6.ReplanReason.Contains("놓인 벽 (10,20)을(를) 지나는 선택지 1개는 폭발성 벽이 있어 뺌.")
            && !p6.ReplanReason.Contains("놓인 벽 (0,40)을(를) 지나는 선택지");

        Check(case1 && case2 && case3 && case4 && case5 && case6,
            $"#4 legacy wall refusal removed & NoPath/explosive attribution accurate (confirmed={case1}, unknown={case2}, blast={case3}, rest={case4}, mixedNoBoom={case5}, mixedBoth={case6})");
    }
}
