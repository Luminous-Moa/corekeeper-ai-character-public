using System;

internal static partial class TestGroups
{
    static readonly (string, Action)[] MemoryAndLogging =
    {
        ("MR", MemRecTests.Run),
        ("FSPAN", FightSpanTests.Run),   // one stretch of being engaged (Core/AIFightSpan.cs)
        ("BAGMATCH", BagMatchTests.Run),   // what came into a bag and out of what (Core/AIBagMatch.cs, Core/AILootMatch.cs)
        ("FM", FoodMemTests.Run),
        ("RW", RecWriterTests.Run),   // 기록쓰기분리 (2026-11-13): the record writer thread
        ("TRAVELSAVE", TravelSaveTests.Run),   // travel-memory.json from a snapshot's arrays (Core/AITravelSave.cs)
        ("CHARSAVE", CharSaveTests.Run),   // charsave (2026-11-14): the AI character file through the record writer
        ("LQ", LogQueueTests.Run),   // logbg (2026-11-14): the Player.log writer thread and the switch file snapshot
        ("DOWNLOG", DownLogTests.Run),   // goals.check 대기 5.1 (2026-11-15): deaths.log in memory (Core/AIDownLog) — the old reads' results, no file access, a held writer
        ("RA", ReadAheadTests.Run),   // travelload (2026-11-16): travel-memory.json read ahead off the main thread (Core/AIReadAhead) — the old read's text, no main-thread file access, waits, write races
        ("MAINFILE", MainFileTests.Run),
        ("RAREFIND", RareFindsTests.Run),   // 희귀 자연 채집물 위치 기억 (2026-11-23, Core/AIRareFinds.cs): target kinds, base tile, remembered / forgotten after two misses, memory.json arrays (no tail for a file without finds), natural rule   // mainfile (2026-11-16): the main thread's per-second / per-judgement file calls through the switch snapshot, the record writer, the read ahead
        ("FIRSTPICK", FirstPickTests.Run),   // 첫채집 (2026-11-27, Core/AIRareFinds.cs): the picked / host-kept groups, told once (finds-told.json), the fact words and the fixed lines, the wiring
    };

    static readonly (string, Action)[] ChatAndReports =
    {
        ("FADE", ChatFadeTests.Run),
        ("CHAT-COLOR", ChatColorTests.Run),
        ("SLIM", ReportSlimTests.Run),   // 보고 줄이기 M1: the slim report's rules (Core/AIReportSlim)
        ("CW", ContinueWarningTests.Run),
        ("CHOICE", ChoiceFactsTests.Run),
        ("UI", UiPointerTests.Run),
        ("UI-LAYOUT", UiLayoutTests.Run),
        ("CHAT-SCREEN", ChatScreenTests.Run),
        ("RP", ReportPathTests.Run),
        ("RSPLIT", ReportSplitTests.Run),
        ("RG", ReportGoalTests.Run),   // 프롬프트 구조 2단계: the goal, result, plan and order fields from one GoalFacts (Core/AIReportGoal)
        ("RG3", ReportGearTests.Run),   // gear, repair station and maintenance report renderers (Core/AIReportGear)
        ("GSH", GearSlotHistoryTests.Run),   // gear slot history ring, sequence/episode tracking, and cleared-alert rendering (Core/AIGearSlotHistory)
        ("RG4", ReportStockTests.Run),   // chest, base, station, team, inventory and plan.short report renderers (Core/AIReportStock)
        ("RV5", ReportVitalsTests.Run),  // HP, fights, downs, losses and grave ask report renderers (Core/AIReportVitals)
        ("RW6", ReportWorldTests.Run),   // smelt, cook, food and can_do core report renderers (Core/AIReportWorld)
        ("EV", ReportEventsTests.Run),   // 프롬프트 구조 8a: EventQueue, ChatFacts, GoalFacts deep copy, H6/H8/H10 golden parity
        ("RO7A", ReportObs7aTests.Run),   // structured observation fields, Celeris WorkObservation parity, immutability, Peek contracts
        ("OR7B", ObsReplan7bTests.Run),   // upper obs boundary, structured 13 replan payloads, exec-fail payloads, decision-input parity
        ("S9A-C1", Stage9aC1Tests.Run),   // P-014 purity, GearAlert S12/C21/N9, HostOrder.ChatSeq, StepHandling, DecisionFacts.Steps, StationPlaceReduced
        ("S9A-C2", Stage9aC2Tests.Run),   // AlertEventQueue, Smelt/Find/Overlap structured queues, SmeltDeferred ms precision, SmeltStallFact, BaseBoundaryFacts, HostFacts
        ("S9A-C3", Stage9aC3Tests.Run),   // AIDownLog, AIReportSlim.Downs, Vitals facts rendering, CombatPlayerDown, Failures owner, FullRejected, MeBodyFacts
        ("S9A-C4", Stage9aC4Tests.Run),   // FitTeamFacts/TeamBudgetMetrics, A-H2 value DTOs, A-D1/F1-33/F1-34/A-D5 cleanup
        ("M1-CUR", TimelineCursor4ZoneTests.Run),   // 4-zone timeline cursor, monotonic sequence, TryReload, DownLog/DownLoss, PartialRejects
        ("GOAL-GROUND", GoalGroundTests.Run),
        ("FZ1-M2", FourZoneRenderTests.Run),   // 4-zone renderer, 17 timeline kinds, side-facts v6/v2/v5/stock-v2, temporary dual
        ("BRIEF-RULE", BriefRuleTests.Run),   // brief.md rule text vs code behavior checks
    };

    static readonly (string, Action)[] RecordedRecovery =
    {
        ("RL", RecordLinkTests.Run),   // 기록 쪽 엮기 M2 2026-11-15: world chat file, blocked exits on goal_end, avoid events (times on every line)
        ("ACTLOG", ActLogTests.Run),   // 상호작용 기록 (Core/AIActFact.cs): the act event, the per-run sums, EmptyIsFail, the range cut kept to the step's range, the farm failure words with the ground, the hooks
        ("GR", GraveRecoveryTests.Run),
        ("GRR", GraveRepeatTests.Run),   // 무덤 회수 되풀이 2026-11-16: downs at one grave counted; (라): 3 → the brief's rule, 6 → refused
        ("GRW", GraveRecoverWaitTests.Run),   // 무덤 회수 착각 2026-11-23: the pickup wait, recovered = lost ∩ gain since before the hit, recovered / missing in the report, PlayerGrave not listed
        ("GP", GravePickupNoticeTests.Run),
        ("IR", ItemReceivedNoticeTests.Run),
        ("GRA", GraveAskTests.Run),   // 무덤 도움 요청 (라) 2026-11-16: open_requests, the help say once in 5 minutes or until the host replies
    };

    static readonly (string, Action)[] SceneReplay =
    {
        ("SCENE", SceneTests.Run),
        ("SCENE-W", SceneWorldTests.Run),
        ("SCENE-J", SceneJournalTests.Run),
        ("RULES", SourceRulesTests.Run),
        ("RULES-G", WFieldsTests.Run),
        ("SCENE-FIX", SceneFixTests.Run),
        ("SCENE-SPLIT", SceneSplitTests.Run),
        ("SCENE-OFF", SceneOffTests.Run),
        ("SCENE-FINAL", SceneFinalTests.Run),
    };

    static readonly (string, Action)[] OrdersAndMemoryDatabase =
    {
        ("OO", OrderOpenTests.Run),   // orderopen 2026-11-19 (Core/AIHostOrders.cs ApplyAnswer): an answer's order does not reopen a closed latest instruction (a question 답함 then a periodic follow)
        ("JE", JoinEndTests.Run),   // 접속 끝 지시 처리 2026-11-15 (Core/AIJoinEnd.cs): open instructions closed as 접속끝, the order / session_end shapes, the old order bytes, the wiring
        ("JS", JoinStartTests.Run),   // Core/AIJoinStart.cs: a joined member starts on its own — the owed mark, the rule, joinstart.off, the wiring
        ("MDB", MemDbTests.Run),   // 기억 통합 SQLite A·B 2026-11-15: winsqlite3 P/Invoke, the world memory database, the single writer (R1 boundary, ACK after commit, restart), the feed (events, goal runs, chests R3, cells, grants, exposure R2), fresh start, switch off
    };
}
