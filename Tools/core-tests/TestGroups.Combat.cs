using System;

internal static partial class TestGroups
{
    static readonly (string, Action)[] CombatModes =
    {
        ("CM", CombatModeTests.Run),   // 전투 선택지정비 2026-11-09
        ("MG", MateGuardTests.Run),   // 전투-동료보호 2026-11-10
        ("MF", MeleeFixTests.Run),   // 전투-근접결함 2026-11-10
        ("MF7", MeleeFixTests.RunF7),   // 전투-근접결함 F7 2026-11-10
        ("TC", TestCmdTests.Run),   // 치트모드-전투보완 2026-11-10
    };

    static readonly (string, Action)[] FriendlyFire = { ("AF", ArrowFixTests.Run) };   // 아군 화살 오인 2026-11-12: the game's damage record first, a player's shot left out while PvP is off

    static readonly (string, Action)[] CombatScripts =
    {
        ("CSM", CombatScriptTests.RunMachine),   // 전투 스크립트 1a 2026-11-13: T(e), the safety valve, the release doors, end causes, the measure, the duel model's frame
        ("CSB", CombatBodyTests.Run),   // 전투 스크립트 1b-2: the fighting body (the product's AICombatBody.Step in the duel model), the weapon, the interim rule
        ("CSW", () => { CombatScriptTests.RunWiring(); CombatP1aTests.RunCSW(); }),   // + P1a (전투 전종 설계 6.1: R2-S4, the leave take, the eat)   // 전투 스크립트 1a: combat takeover, state over restarts and the wiring
        ("CSF", () => { CombatFactsTests.Run(); CombatP1aTests.RunCSF(); }),   // + P1a (전투 전종 설계 6.1: the one hit ①~⑥, the leave of a fight not held)   // 전투 스크립트 2a-1: the damage reckoning, the decision points (rules, interim, escape), cannot be dodged, the record JSON, the kind tally
        ("CSE", () => { CombatFleeTests.RunEvents(); CombatP1aTests.RunCSE(); CombatP1aTests.RunLive1(); CombatP1aTests.RunReview4(); CombatP1aTests.RunLive2(); CombatP1aTests.RunLive3(); CombatP1aTests.RunLive4(); }),   // + P1a (an escape ends the stretch, the third flight retreats)   // 전투 스크립트 2a-2: the events (once per end, none on restarts)
        ("CSN", CombatFleeTests.RunFlee),   // 전투 스크립트 2a-2: running away (0.8×, no Heading, 1.5 tiles off, cannot flee)
        ("CSK", CombatKitTests.Run),   // 전투 스크립트 2b: the weapon pick (hotbar+bag, tools), the eat rows and gap
        ("APR", ApproachTests.Run),   // 늦은감지·낮은체력 2026-11-28: the walk past, the pre-strike while gathering, their ends, noWay, R1 / R3 at 35 % with the new distances, low_hp, the report priorities
        ("RLP", RetreatLoopTests.Run),   // 물러나기 3회 뒤 싸우기 2026-11-29 (Core/AIRetreatLoop.cs): the low-health retreats because of one enemy that does not target me counted, the fourth R1 fights it (gather, craft, move), the loop's pre-strike entry, retreatloop.off
        ("CPO", CombatPotionTests.Run),   // 전투 물약 2026-11-25 (Core/AICombatDecide.PickFoodOrPotion): a potion of heal h at once at health ≤ 0.8 × max − h whatever food is on hand, over it the food rule (the potion kept)
        ("CBK", CombatBlockTests.Run),   // 결함 4 2026-11-16: the first frame after a brain block (hold, tp, arena return, detonation lock, down) closes the fight whose 3 s quiet it hid; the next enemy is a new fight, classified again
        ("CS2F", Combat2bFixTests.Run),   // 전투 스크립트 2b 실기 뒤 고침 2026-11-15: the game's swap of a broken weapon (why=replaced, pick once more), leaveRule, the buff read again before an eat, no hit from a lower max / the hp command
        ("CHO", () => { CombatHandoffTests.Run(); CombatP1aTests.RunCHO(); CombatP1aTests.RunReview1(); CombatP1aTests.RunReview2(); }),   // + P1a (the cannot-flee table, the boss, fleerest in every category, 3050 / 3180)
        ("CJT", CombatJumpTests.Run),
        ("CRT", CombatRangeTests.Run),   // 전투 전종 R 몸 앞당김 2026-11-23: the straight shot's side step (Core/AICombatRange.cs) in a Shaman duel model — 설계 3.3 R, 3.4, 6.1 CRT의 일부   // 전투 전종 P2 2026-11-22: the jump body (Core/AICombatJump.cs) in a jump slime duel model — 설계 3.3 J, 3.8, 6.1
        ("CSR", () => { CombatShootTests.Run(); CombatShoot2Tests.Run(); }),   // + 원거리 R2   // 원거리 R1 2026-11-23: our straight-shot ranged weapon (Core/AICombatFire.cs, AICombatBody Ranged) — 전투 전종 설계 4절, 6.1 CSR, design-2c 11.1
        ("CMY", CombatManyTests.Run),   // 여러 마리 원거리 ⑥r 2026-11-26 (design 3.1판 7절): the category and the shift, the escape with others, Core/AICombatMany.cs, the CSM many model, the wiring
        ("CMT", CombatCommitTests.Run),   // 전투 스크립트 2d-1a 2026-11-19: the charge body (좌우 회피 against MushroomBrute) — design-2d.md 개정 2 4.10   // 전투 스크립트 2c-p 2026-11-15: the fight category (16.2), the hand-back answers (8.3: hold and re-take, flee on no progress, fight on, the hold body), downBy= (11.3)
        ("CCO", CombatCloseoutTests.Run),   // 전투 스크립트 마감(P-049) 회귀·배선 시험 (C1~C5)
        ("BNF", BaseNoFleeTests.Run),       // 본 기지 안 비보스 도주 금지·맨손 전투·래치 단위 시험 (P-161)
        ("COHF", CombatOneHitFleeTests.Run), // 전투 한방컷·도주정책 개선(D1~D4) 단위·배선 시험
        ("CBH", CombatBehaviorTests.Run),    // 전투 행동판단 8묶음 + 0ad1b 통합 단위·배선 시험
        ("CB2", CombatBundle2Tests.Run),     // 전투 안전·비전투 회피 단위·장면 시험
        ("CB3", CombatBundle3Tests.Run),     // 전투 3묶음(C3·C4+B-1·C15·R1·C16-③·C16-②) 단위·경계 전이 시험
        ("GB", GuardBreachTests.Run),       // 전투 길 뚫고 돕기 Pure + 배선 시험 (C2~C4)
        ("GF", GuardFightTests.Run),        // 동료 돕기 한 전투의 표적·교체·실패·조용함·승격·끝을 여러 프레임으로 (실제 코드)
        ("TD", TellDodgeTests.Run),         // 예고된 공격(근접·착지·돌진)을 읽는 한 곳과 그것으로 고르는 비킴 (실제 코드)
        ("HSN", HazardStepNonCombatTests.Run),   // 비전투 피해 바닥 비킴+회복 회귀·장면 시험
        ("TR2", TelemetryRound2Tests.Run),       // 텔레메트리 단위·배선 회귀 시험 (이탈 보존·K1 대기 종결·DoT/원거리 피격·round 집계)
        ("CCH", CraftCombatHoldTests.Run),   // 전투 사건 등록 2026-11-14: the ① rules' Away by the combat script's Taken / Released (Core/AICraftScript.cs CraftCombatHold)
        ("GCH", GatherCombatHoldTests.Run),   // 채집 전투 사건 등록 2026-11-14: the gather script's Away and fight place by the combat script's Taken / Released (Core/AIGatherScript.cs GatherCombatHold) = the old per-frame call
        ("RP", RetreatPolicyTests.Run),       // 전투·비전투 도주/물약 파라미터 정책·상태머신·정적 가드 단위 시험
        ("PT", PrecisionTacticTests.Run),
    };

    static readonly (string, Action)[] RailProtection = { ("RAIL", RailTests.Run) };   // 레일 보호 조각 R 2026-11-15 (Core/AIRail.cs, AIRailRead.cs): rail cells, the blast judge's rail line, swings with no weapon / pickaxe
}
