using System;

internal static partial class TestGroups
{
    static readonly (string, Action)[] CraftPlanning =
    {
        ("K1B", CraftInterleaveTests.Run),   // 제작 Celeris K1 구현 B (Core/AIPlanInterleave.cs): move / back / stop / set, the order check, the tick with made-up answers
        ("K1A", CraftAskTests.Run),   // 제작 Celeris K1 구현 A 2026-11-13 (Core/AICraftAsk.cs): P7b words = the simulation's bytes, facts, screen
        ("K1C", CraftAskWiringTests.Run),   // 제작 Celeris K1 구현 C (AIPlanner.CraftAsk.cs + hooks): the wiring read from the sources
        ("K1R-B1", CraftAskReviewTests.RunB1),   // 검수 review-1 B1: the take progress kept across a step done first
        ("K1R-B2", CraftAskReviewTests.RunB2),   // 검수 review-1 B2: a take step with no where — the station found is used
        ("K1R-G12", CraftAskReviewTests.RunG12),   // 검수 review-1 G1 · G2: steady candidate and key, no code step, a refused step passed over
        ("K1R-G3", CraftAskReviewTests.RunG3),   // 검수 review-1 G3: the later steps and order walks used again for the same take, plan, bag
        ("K1R-G45R", CraftAskReviewTests.RunG45R),   // 검수 review-1 G4 · G5 · R1 · R3: more count back, budget from X, done at once, wait end words
        ("K1R-T2", CraftAskReviewTests.RunT2),   // 공용 5-2: a step done first gets the deposit once as such; its tidy by the two facts (사용자 결정 2026-11-13)
        ("K1R-N1", CraftAskReviewTests.RunN1),   // 검수 review-2 N1: the held take progress only for the same plan
        ("K1R-N2", CraftAskReviewTests.RunN2),   // 검수 review-2 N2: the cache signature carries the plan source
        ("K1R-HAND", CraftAskReviewTests.RunHand),   // 손 규칙 2026-11-13: no Celeris; the round trip guessed for farm / gather
        ("K1R-H1", CraftAskReviewTests.RunH1),   // 검수 review-3 H1: an ore gather needs a pickaxe
        ("K1R-WAY", K1LiveFixTests.RunK1Way),   // K1 채집 어림: a later gather's round trip from the gather side's way cost (GatherWayFact), read one plan per K1 tick
        ("K1L-B1", K1LiveFixTests.RunB1),   // K1 실기 결함 1: a give the give-first kept as not made by the plan is not the idle work's to give either
        ("K1L-B2", K1LiveFixTests.RunB2),   // K1 실기 결함 2: the base action of an earlier open base instruction is not dropped by a later one
        ("K1L-G1", K1LiveFixTests.RunG1),   // 검수 review-k3 G1: the B2 fallback never takes an instruction put off (by this answer or before)
        ("K1L-B3", K1LiveFixTests.RunB3),   // K1 실기 결함 3, taken back (공용 게시 틈): the last ore stays in the input until its piece is done; the grace holds only the D6 gap
        ("TE", TakeEarlyEndTests.Run),   // 꺼내기 이른 끝 (base14 k1a · sl-k1): the shares at the station brought to the look now — the last bar is not lost between publishes
        ("SP", SharePubTests.Run),   // 공용 게시 틈 (2026-11-14): a station that changed is published at the next tick; the board keeps the newer look (ms)
        ("TN", TakeNoChestTests.Run),   // base14 L3b try1: a take that got some and finds no chest says what it took (blocked, not done)
    };

    static readonly (string, Action)[] CraftProgressAndChestMemory =
    {
        ("CHP", ChestPairTests.Run),   // the chest pick's work (Core/AIChestPairCore.cs, AIChestPair.cs): one world scan, one visible list a pick, the same answers
        ("K1L-B4", K1LiveFixTests.RunB4),   // K1 실기 결함 4: a person standing still on a place tile is a body there
        ("K1L-B8", K1LiveFixTests.RunB8),   // K1 실기 결함 8: the take ended done → the open wait ends '가공 끝'
        ("K1L-G2", K1LiveFixTests.RunG2),   // 검수 review-k3 G2: a K1 way result read elsewhere or long ago is not used ('reading' → wait)
        ("K1L-RS", K1LiveFixTests.RunRecipeSeen),   // real recipe read at named station remembered for C5 fill away from station
        ("K1L-TN", K1LiveFixTests.RunTakeNoCount),   // count-less smelt take not ended early by stale 0 walk
        ("K1L-RW", K1LiveFixTests.RunRememberedWays),   // K1 remembered-ore pathfinding candidate filter and EndOf 6-branch regression
        ("K1L-wiring", K1LiveFixTests.RunWiring),   // K1 / RecipeSeen / OverlapAt wiring read from sources
        ("C5M-1", C5ChestMemTests.Run1),   // C5 상자 기억 (base14b L1b t=2337.9): the chests beside a station out of view count by their latest opening (mine or the board's)
        ("C5M-M1", C5ChestMemTests.RunM1),   // C5 상자 기억 검수 M1: out of view the ① rules leave another plan's share beside the station out (no walk for it)
        ("C5M-2", C5ChestMemTests.Run2),   // base14b 결함 2: 'the record of … ended — seen with none of it' only while some of it should still come out
        ("C5M-wiring", C5ChestMemTests.RunWiring),   // C5 상자 기억: the places read from the sources
    };

    static readonly (string, Action)[] CraftingAndSmelting =
    {
        ("CS", CraftScriptTests.Run),   // 실행층 정비 ① 커밋 2: the ① area's rules
        ("CHAIN", CraftChainTests.Run),   // Core/AICraftChain.cs: where a thing can be made now, the chain of stations to it
        ("TOOLPICK", ToolPickTests.Run),   // Core/AIToolPick.cs, AIToolFacts.cs: the best tool of a kind, the blocked step's tool words, no tool preparation
        ("POTUSE", PotUseTests.Run),   // 솥 공용 2026-11-28 (Core/AIPotUse.cs): Use / Mine / Avoid from the pot and every member's put records
        ("POT-SRC", PotUseTests.RunSource),   // 솥 공용: the source rules (no own-pot words / filters / placer rule / release timer, clearout out of the step's work, Cleanup settles)
        ("IDLE", IdleWorkTests.Run),   // 실행층 정비 ① 커밋 6: the idle work (no goal)
        ("PD", PlanDroppedTests.Run),   // 실행층 정비 ① 커밋 7: the steps a set answer left out (plan_dropped)
        ("SW", SmeltWaitTests.Run),   // 실행층 정비 ① 커밋 8: the time beside a smelting station, as facts
        ("SD", SmeltOverlapTests.RunDefer),   // 제련 겹침 2026-11-15 안전망 A (Core/AISmeltDefer.cs): the defer rule, the smelt batch key, the plan's Defer, the wiring
        ("SR", SmeltOverlapTests.RunReady),   // 제련 겹침 4-2: smelt_ready S2 (a deferred batch's later time and words), S1
        ("SO", SmeltOverlapTests.RunOverlap),   // 제련 겹침 2-1 ~ 2-4 (Core/AISmeltOverlap.cs, AISmeltPlanBoard.cs): step times, the line and the wait (the 22:10 scene), the plan board
        ("SOC", SmeltOverlapTests.RunCall),   // 제련 겹침 2-5 · 3-1 · 3-3 · 4-1: when to call and the limits, the send-time count, the words, G2, the wiring
        ("SORD", SmeltOrderTests.Run),   // 공용 용광로 순서 2026-11-19 (Core/AISmeltOrder.cs): the order book, Allocate, the take written, Trimmed, save / leave, the wiring
        ("SORD-R", SmeltOrderTests.RunRead),   // 공용 용광로 순서 커밋 2: the state by the signals, two members beside one furnace (SIM1), othersNowPublished, the queue end, the words, off
        ("SORD-M", SmeltOrderTests.RunMove),   // 공용 용광로 순서 커밋 3: FromOrder keys, Keep release, a member that left, the clear / herewait, the Away move (SIM2), the ① wait lines, the deferred hold, off
        ("SORD-B", SmeltOrderTests.RunBack),   // 공용 용광로 순서 커밋 4: the take's end when my share was moved (Done(옮겨짐), pickupwait, 행방 모름), the pickup step, its hold, off
        ("SORD-F1", SmeltOrderTests.RunFix1),   // 공용 용광로 순서 고침 1 (review-impl 꼭1 · 하4 · 하7): the owner back right after a deposit (board lag), 행방 모름 held, the pickup's ② end, a station's own deposits
        ("SORD-F2", SmeltOrderTests.RunFix2),   // 공용 용광로 순서 고침 1 (review-impl 중1): the deposit part written as split when sent (a member that came beside, the D6 piece)
        ("SORD-F3", SmeltOrderTests.RunFix3),   // 공용 용광로 순서 고침 1 (review-impl 중2 · 중3 · 하3 · SIM3): the chest take answer, links per member, the order part, the O-2 scene
        ("SORD-F4", SmeltOrderTests.RunFix4),   // 공용 용광로 순서 고침 1 (review-impl 하1 · 하2 · 하5 · 하6 · 하8)
        ("SORD-F5", SmeltOrderTests.RunFix5),   // 공용 용광로 순서 고침 2 (review-impl-2 하-1 · 하-4 · 하-5): the order log pace, words
        ("P1", PlanMaterialsTests.Run),   // 실행층 정비 ① 커밋 5: P1 · P2 · C5 (goalcount Have / NeedToAdd)
        ("CRF", CraftReviewFixTests.Run),   // 실행층 정비 ① 구현 2 검수 반영
        ("CRF2", CraftReviewFix2Tests.Run),   // 실행층 정비 ① 반영 확인 뒤
        ("PLG", PlanLockGateTests.Run),   // 시한 잠금 중 계획 단계 기다림 (합본 evening-20261112)
        ("L6", Live6FixTests.Run),   // 실기 6판 제작 쪽 결함 셋 (K4 이미 충족된 단계, K9 대기 작업 문턱, K9b 바닥에 되풀이)
        ("UP3", Play3FixTests.Run),   // 사용자 플레이 3 제작·건네기 실행기 결함 (A 대기 작업 auto 꺼짐, B① where 없는 craft 레시피, D·E·F·G·H·I)
    };
}
