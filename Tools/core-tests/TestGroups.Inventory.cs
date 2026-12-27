using System;

internal static partial class TestGroups
{
    static readonly (string, Action)[] InventoryAndMaintenance =
    {
        ("INV-GOAL", InventoryGoalTests.Run),
        ("INV-FLOW", InventoryFlowTests.Run),
        ("STORENAMED", StoreNamedChestTests.Run),   // bu02 실기 결함 B (2026-11-27, bu02-defects.md 1a · 1b): a store naming a chest keeps to that chest (no walk elsewhere, no chest placed) and says why it gave no row
        ("ERRANDLOOK", ErrandLookTests.Run),   // 보관 지목 상자 못 본 땅 (2026-11-27, unseen-trip.md, ㄱ안): the walk to the named chest that failed with unseen ground on the target's side looks first (at most 3, stops with no new ground) and tries again
        ("INV-HAND", HeldChoiceTests.Run),
        ("INV-SLOTRULE", ItemSlotRuleTests.Run),   // which act takes which slots (Core/AISlotActs.cs); no other file reads gear slot numbers, no new file swaps slots
        ("GEARSET", GearSetTests.Run),   // the gear sets' list, file, change and fill (Core/AIGearSetBook.cs) and the set's weapon
        ("GEARRECKON", GearReckonTests.Run),   // the gear formulas shared with the bridge's calculator, by one table
        ("UNEQUIP", UnequipScriptTests.Run),
        ("LIFE", LifeTreeTests.Run),
        ("MAINT", MaintenanceRulesTests.Run),
        ("MAINT-SCRIPT", MaintenanceScriptTests.Run),
        ("REINFORCE", ReinforceTests.Run),
        ("MAINT-STALE", MaintStaleTests.Run),   // 결함 8 (base14g 2026-11-15): the maintenance result sentence of another goal is not carried; a repair / upgrade goal is judged at its first report
        ("MAINT-FACTS", MaintFacts7aTests.Run),
        ("SALVTAKE", SalvTakeTests.Run),   // 분해대 되찾기 자동 (2026-11-25, Core/AIMaintenanceRules.AutoTake): the code takes a put item back at a step boundary unless the goal salvages it; bag full / far / failures leave it with the report's words
        ("SALV-BATCH", SalvageBatchTests.Run),   // 장비 일괄 분해 (slots / from:"unused"), ScrapFetch 기지 상자 한정, 자율 분해 계기
        ("BF2", Bagfix2Tests.Run),
        ("IGP", InstrGapsTests.Run),   // the frame profiler's sections around Update's per-frame work and the planner tick's parts
        ("BF2R1", Review1Tests.Run),
        ("BF3", Bagfix3Tests.Run),
        ("BF4", Bagfix4Tests.Run),
        ("BF5", Bagfix5Tests.Run),
        ("CHESTROOM", ChestRoomTests.Run),
        ("BAGFIX1220", BagFix1220Tests.Run),
        ("BAGFIX1221", BagFix1221Tests.Run),
        ("LATE-HC", LateHardcodeTests.Run),
    };

    static readonly (string, Action)[] BagTidyingAndUnusedGear =
    {
        ("BAGTIDY-X0", BagTidyTests.RunX0),   // Bag and unused-item handling follow the shared chest prerequisites.
        ("BAGTIDY-X1", BagTidyTests.RunX1),   // what a store that names no item puts in (Core/AIShareRules.cs KeepOf · SurplusOf · TidyPlan): every kind but gear, less the plan's need, others' share, the lock and the refill walls
        ("BAGLOCK", BagLockScene.BagLockTests.Run),   // item locks (Core/AIBagLock.cs, AIPlanner.BagLock.cs): the ledger, the file, the words, and the deposits, the carried list and the code store steps under a lock (BagLockScene)
        ("BAGTIDY-X2", BagTidyTests.RunX2),   // idle work, host stop and gear review
        ("BAGTIDY-X2b", BagTidyTests.RunX2b),   // 안 쓰는 물건 정리 X2b (Core/AIBagTidy.cs BagTidyLedger, AIPlanProtocol lock, design.md 2-4 · 2-8 · 4-2 · 4-3): tidy_ask.gear, the answer's lock, dropped answers, stored_special, the measures, off
        ("BAGTIDY-CHESTFROM", BagTidyTests.RunChestFrom),   // 가방 남김 기본값 후속 (Core/AIChestSort.cs ChestFrom): a stored chest item taken before one is made (store goal, widen store), on only
        ("BAGTIDY-CHESTOUTSIDE", BagTidyTests.RunChestOutside),   // 상자-후보-기지밖 (Core/AIChestSort.cs StoreChestOffered · StoreNamesPlace · BaseRoomForStore, AIBase.cs): on — no store / walk to a chest outside every base unless named, the take / place / make room by the roles; off as before
        ("BAGTIDY-BASEPICK", ErrandScene.BasePickTests.Run),   // 기지 선택 (AIBasePick, AIWorldBaseSet.InPickedBase, the blocked words, chest_ids · brief.md words); the scene's BP-1~7 run inside BAGTIDY-ERRAND-F1
        ("BAGTIDY-ERRAND-F1", ErrandScene.ErrandTests.Run),   // 상자-후보-기지밖 F1 (AIInventoryMenu.ScriptChestErrand cut by srccut, ErrandScene.cs): a bare store gets a base chest's errand; on — never a chest outside every base unless named; takes as before
        ("BAGTIDY-LIVE1", BagTidyTests.RunLive1),   // 가방 남김 실기 (live-result.md): D1 no storage preview at the main base, D3 explicit storage respects completed takes
        ("BAGTIDY-FIX1", BagTidyTests.RunFix1),   // 안 쓰는 물건 정리 고침 1 (code-review-1.md): 중-1 the same trigger re-sent carries tidy_ask, 하-1 ~ 하-5
        ("UNUSED-X3", UnusedTests.RunX3),   // 안 쓰는 물건 정리 X3 (묶음 ②, Core/AIChestSort.cs · AIChestRoles.cs · AIChestReport.cs, design.md 3장): the [안 씀] chest — keep rules, labels, no ping-pong, the named gear store, kept through Assign · Sync · Revive · 다시 and on → off → on, 뺌 풀기 · 안씀, the rule line (Q8), the audit
        ("UNUSED-X4", UnusedTests.RunX4),   // 안 쓰는 물건 정리 X4 (Core/AIUnusedGear.cs · AIGearJudged.cs, design.md 4-4 · 2-7 · 6장): the gear facts lines (value order, u numbers, the best, the members' best, caps, the signature by words) and the judged ledger (slot keys without durability, Q2 (a), marks taken back, records follow, 30 days, the file)
        ("UNUSED-X5", UnusedTests.RunX5),   // 안 쓰는 물건 정리 X5 (AIUnusedGearFacts.cs · AIShare.Unused.cs, design.md 6장 · 2-7): a plan's piece, the main value of a kind, and the game reads — members on the server World, the chests apart from the base stock reads, the guards, /ai unused facts behind ChestSortActive
        ("UNUSED-X6", UnusedTests.RunX6),   // 안 쓰는 물건 정리 X6 (Core/AIUnusedAsk.cs · AIPlanProtocol gear, AIPlanner.Unused.cs, design.md 4-2 · 4-3): the answer's gear by value (this report's numbers, changed pieces, guards keep only, the best taken, chest share = keep, 20 cap), the asking member's lease, lines back with a dropped answer, how, and the wiring
        ("UNUSED-FIX1", UnusedTests.RunFix1),   // Lease renewal, world selection and the five answer paths.
        ("UNUSED-X7A", UnusedTests.RunX7a),   // 안 쓰는 물건 정리 X7a (묶음 ③, Core/AIUnusedMove.cs · AIGearJudged.Look · AIChestSort PlaceAllowed / Expand · AIChestRoles.Sync, design.md 5-1 · 3-3): the bag marks moved — the four the same, H4 (HEAD: a mark follows its piece, used → 씀, gone → cleared), the [안 씀] room / spare / one per base, Q5 (a), 나눔 → the gear chest and 씀(나눔), M4 deferred, guards, the NoRoom words, the wiring
        ("UNUSED-X7B", UnusedTests.RunX7b),   // the marked chest gear moved into [안 씀] one at a time (AIUnusedMove NextTake · UnusedSkips · Moving · TakeSlot · ChestMarks, GearJudged.MoveToBag, the whole AIPlanner.UnusedCarry.cs on UnusedTripScene)
        ("UNUSED-DEEP", UnusedTests.RunDeep),   // the deep thought's judgments of gear: src · why · deep in the ledger, what a report shows it, its judgments applied over the surface's, a move not begun after them (the real DeepGearApply on UnusedTripScene); the plan that takes kept gear asked about once, the slots a step names, the short question, the base's chests by item and when they are shown
        ("UNUSED-FIX2", UnusedTests.RunFix2),   // 안 쓰는 물건 정리 묶음 ③ 고침 2 (code-review-3.md): 중-1 the step's start checks the four, 중-2 an 안씀 step never re-picked, 하-2 Q5 only when skipped otherwise, 하-5 a hotbar swap follows, 하-1 unread left, the wiring
        ("UF8-B", UnusedFix8Tests.RunB),   // unusedfix-8 결함 B (합본 ⑧ 실기 90018423, cause-8.md 덤): a store pinned to a bag slot moves that slot (AIInventoryMenu.ChestErrand, cut by srccut)
        ("UF8-A", UnusedFix8Tests.RunA1),   // unusedfix-8 결함 A1 (cause-8.md 문제 2): the give again after another player took the put-down item (Core/AICraftScript.cs), bounded
        ("UF8-A2", UnusedFix8Tests.RunA2),   // unusedfix-8 결함 A2 · A3 (Core/AIGiveSpot.cs): the give puts down where only the recipient is in pickup reach (the live scene: Claude 1.1 tiles off); the wiring
        ("UF8B", UnusedFix8bTests.Run),   // unusedfix-8b: the gear judgement words — what each answer does (no judging rule, no negative form), the chest pieces, every piece in its line (10,000-char safety cap), broken pieces, the use / set / effects in the knowledge graph's words (AIGearWords), the repair sentence
        ("UF8C", UnusedFix8cTests.Run),
        ("UF8C-R", UnusedFix8cRepairTests.Run),   // unusedfix-8c (sim-repair.md V1 · V2): the repair facts of a broken piece (gear lines, gear_broken, me.gear), brief.md's gear_broken sentence   // unusedfix-8c (broken-recraft.md 덤): a plan step binds a broken gear piece only by its slot, or by name when no usable one is there or made
        ("FIRSTREPAIR", FirstRepairTests.Run),   // 수리대 챙기기 (2026-11-20, 설계 2026-11-20-수리대-설계.md 5.2 · 검수 6절): the first repair station field (①~⑥, the lock, Fb > Fc > F), the place-fail rest (blocked · exhausted), the first and its notice, the note, the ledger firsts, S1 · S2, firstrepair.off, the wiring
        ("UF8D", UnusedFix8dTests.Run),   // unusedfix-8d (합본 ⑩ 실기 900c55a4): the repair goal is not completed by its scrap take — only by the repair
        ("UF8-A2B", UnusedFix8Tests.RunA2b),   // unusedfix-8 code-review-8 중-1 · 중-2 · 하-1 (AIGiveSpot.Stepper): the step aside over time — put down once safe, a blocked way, stuck → the timeout fact, the retry avoids the failed point, crowded, the approach clock (capped at MoveSeconds: 재검수 신-중-1)
        ("UNUSED-TIDY-MAINT", UnusedTidyMaintainTests.Run),   // unused-gear plan-use protection for maintain/drop/use and excluding code tidy steps
    };
}
