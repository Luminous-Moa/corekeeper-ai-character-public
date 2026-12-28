using System;

internal static partial class TestGroups
{
    static readonly (string, Action)[] Protocol =
    {
        ("FR", FailureReportTests.Run),
        ("RD", ReportDedupTests.Run),   // 보고 중복 통합 1단계 (2026-11-29): life words, no-way facts, pending reports, blocked craft words, wiring
        ("NC", NoCutTests.Run),   // 이동 재구축 3c4: the words that reach the upper LLM and the decision model are never cut inside
        ("RB", ReportBriefMoveTests.Run),   // 보고 구조 1단계 (2026-11-29): the rule words in the brief, the report fields with the facts of now
        ("S0", S0Tests.Run),
        ("S1", PlanProtocolTests.Run),
        ("YN", YesNoTests.Run),   // 공통 예/아니오 호출부 2026-11-13 (Core/AIYesNoCore.cs)
    };

    static readonly (string, Action)[] ThreatAndOutcome =
    {
        ("TH", ThreatHistoryTests.Run),
        ("S2", OutcomeTests.Run),
    };

    static readonly (string, Action)[] ExecutionAndPlacement =
    {
        ("HM", HomeMapTests.Run),
        ("FE", FarExploreTests.Run),   // the far exploration's pure rules (Core/AIFarExplore.cs)
        ("HF", HomeFleeTests.Run),   // 모드성능 S3: the flight with the home map (ready / not ready: the leg toward it at once, the old search only when no leg / unreachable), the wiring
        ("WT", WindowTripTests.Run),   // 모드성능 S4·S5 (2026-11-24): the decision window's gate (AIWindowLeg), the trip rules (AITrip), the wiring
        ("FL", FarLegTests.Run),   // farleg (design-3-farleg (c), 2026-11-24): the front gate (AIWindowLeg.FrontJob: every settled tile closer, g + 3·h, Best + 16), the facts on the target's side, the words, the wiring (WT10~WT16)
        ("FLR", FarLegReviewTests.Run),   // farleg 검수 반영 (review-farleg.md 장면 A·B·C): the pocket, the 64 checks, the taboo at the start — builds on 19d5c52c too, where all fail
        ("MW", MapWhyTests.Run),   // mapwhy (2026-11-25 막힘까닭 설계 6-1): Core/AIMapWhy — the reasons, the letters, the file, the look's rule, what opens; the wiring (off = as before)
        ("CP", CritterPassTests.Run),   // critterpass (2026-11-26 걷기불일치-고침): Core/AICritterWalk — a critter tile open when the colliders do not collide (fallback by layer), the footprint, the capped critter retry of a dig; the wiring
        ("FDS", FarDestTests.Run),   // fardest (2026-11-26 범위도착; "FD" and the FDR checks are FarmDefect's): Core/AIFarDest — a far goto tile's range (AreaGoStands on known tiles, ArrivedAt), a segment end in range (AimTile, the B4 core case), the object retry (no wait, cap 3); the wiring, off = as before
        ("XF", FillCrossTests.Run),   // crossfill (2026-11-24 물건너기 설계 6절 FC): Core/AIFillCross — the kinds, the items, the planner's question, the cost on the real search, enough (Hall), the place checks, the words, 3-4a
        ("HS", HomeSlotsTests.Run),   // 모드성능 검수 2 M1·M2·L2·L3: the far and near home maps (built beside, swapped when complete), changes to every map, the wiring
        ("PL", PathLanesTests.Run),   // 모드성능 S3: the path worker lanes (combat first, borrows the prep share), the PATH line, AIPrepQueue.Borrow   // 모드성능 S3 (2026-11-24): the home distance map (Core/AIHomeMap.cs) = the forward walk search, built in steps, repairs = a fresh build
        ("PC2", PerfCut2Tests.Run),   // 모드성능 2차 R0·R1·R2 (design-2.md, impl-4.md): the same results with less work (veins, scans, report, home map blocks, steps)
        ("P2B1", PerfStage2b1Tests.Run),
        ("P2B2", PerfStage2b2Tests.Run),
        ("P3A", PerfStage3ATests.Run),
        ("WS", WalkSearchTests.Run),
        ("P3B", PerfStage3BTests.Run),
        ("AL", AllocTests.Run),   // 할당줄이기 alloc1 (impl-5.md): the same results with less garbage per decision preparation
        ("CNR", CandRouteTests.Run),   // the registered targets of the candidate build = those of 2318bf894, with less garbage
        ("RRU", ReachReuseTests.Run),   // the reach map built in an earlier map's arrays = the one of 2318bf894
        ("ORU", ObjectsReuseTests.Run),   // AIObjects.Compute on reused work sets = the one of 2318bf894
        ("R2", R2SplitTests.Run),   // 모드성능2 R2 (impl-7-r2.md): split points in the preparation's big blocks — without them the sources are 9dacf6f6's
        ("PF", PrepBudgetTests.Run),   // 모드성능 S0/S1 (2026-11-23): the frame period, the budgets tied to it, the BUDGET line, the sync-search site tallies
        ("WP", WaitProbeTests.Run),   // waitdiag (2026-11-14): the wait probe of the HITCH line (Core/AIBuildProbe.cs AIWaitProbe), rec.post, the wiring
        ("S4", InboxTests.Run),
        ("S2b", StallTests.Run),
        ("S6b", AssemblerReplayTests.Run),
        ("CT", CandidateTileTests.Run),   // a candidate's place: the offered tiles and the rows' enemy facts only from a given tile
        ("B1", ReportEscTests.Run),
        ("C2", CombatS2Tests.Run),
        ("P1", PlaceTests.Run),
        ("E2", EdgeTests.Run),
        ("G3", GuardTests.Run),
        ("BRT", BaseRetreatTests.Run),   // 기지안-판정-기지범위 2026-11-28: the retreat point on the main base's range (AIBaseRetreat)
        ("NL", NlChatTests.Run),
        ("MEMFIX", MemFixTests.Run),   // 기억고침묶음 2026-11-25: the report chat of a member that was away (2), travel-memory.json saved at Reset (4)
        ("G3f", FixMergeReviewTests.Run),
        ("G3r", RemeasureTests.Run),
        ("G3rr", DoorReachReviewTests.Run),
        ("G3f3", FixRound3Tests.Run),
        ("G3m", MergeFixTests.Run),
        ("PG", PlaceGoalTests.Run),
        ("PWF", PlaceWireFacilityTests.Run),
        ("CASU", ChestAccessSealUseTests.Run),
        ("G3d", DoorSettleTests.Run),
        ("G3md", MyDoorTests.Run),
    };

    static readonly (string, Action)[] GameFactsAndProgress =
    {
        ("GF", GameFactsTests.Run),   // 정보추출 자료 층 2026-11-10
        ("NPF", NoProgressFixTests.Run),   // 반복오류 2026-11-11: B, C, D, E, A, F
        ("BRS", MushroomBreakTests.Run),   // 버섯 부수기 무진척 2026-11-22: diagonal stand, object-level stall exclusion, gone-not-mine report
        ("MAIM", MineAimTests.Run),   // 허공 곡괭이질 2026-11-23: aimed mining swings (Core/AIMineAim.cs), a stall leaves out the cell whatever the prefix
    };
}
