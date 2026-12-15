using System;

internal static partial class TestGroups
{
    static readonly (string, Action)[] BaseStock =
    {
        ("BSTK", BaseStockTests.Run),   // 기지 자원 동기화 K1 (2026-11-14): the base stock table's rules (Core/AIBaseStock.cs) — merge, two misses, unloaded, Rev, Seed, Prune, KnownChests, BaseOf
        ("BSTB", BaseJudgeTests.Run),   // 기지 자원 동기화 K2a: every base test calls AIShareBases.InBase, the results of the base commit (Old* copies) and the call sites
        ("BSTT", BaseStockReaderTests.Run),   // 기지 자원 동기화 K2b: the reader's rules (upload / gone / rows / ChestRead), the real take order, the hooks behind basestock.on
        ("BSTC", BaseStockC5Tests.Run),   // 기지 자원 동기화 K3: the readers on the table (KnownChests) — C5M-1 without NewestChestCount, a chest only another member saw, the deposit / tidy chest, #36 rank, the wiring
        ("TAKE-SCENE", TakeScene.TakeSceneTests.Run),   // TakeScene.cs (cut by srccut): the where-less take's seen-none words, a stored chest item in a no-way chest taken after the others and a tried one left out, the deposit's order (PickByWay)
        ("LOADAREA", LoadAreaTests.Run),   // share-review-k2 고칠 것 1: the KeepAreaLoadedCD circles (Core/AILoadArea, shared with 기지범위), the table's none-found safety, the everyone-left scene
        ("BSTR", BaseStockReportTests.Run),
        ("BSTN", BaseStationSyncTests.Run),
        ("STK-scope", StockScopeTests.RunScopes),   // 보고 사실 층 상자 재료 S2: the named scopes over one snapshot (STK-1 · STK-2)
        ("STK-judge", StockScopeTests.RunJudge),   // S2: the judge table shared with the bridge (STK-4)
        ("STK-names", StockScopeTests.RunNames),   // S2: one name, one scope, explained once in brief.md (STK-5)
        ("STK-shared", StockScopeTests.RunShared),   // S3: the walking share (Usable over ReachStockOf) and the button's draw check (UsableNear)
        ("STK-team", StockScopeTests.RunTeam),   // S4: team.base's sum / no-way line and body.stock of one StockPart (STK-3), the chests tail
        ("STK-plan", StockScopeTests.RunPlan),   // S5: the plan check's take scope and words, the smelt tail, the craft block words (STK-plan, STK-time part)
        ("STK-gear", StockScopeTests.RunGear),   // S6: one form of what a member has in the maintenance fields (가방 n·상자 몫 m·무덤 k)
        ("STK-open", StockScopeTests.RunOpen),   // S7: no open-chest branch, the take block words (STK-open, STK-time)
        ("STK-body", StockScopeTests.RunBody),   // S9: body.stock beside the report; the bridge reads it, no team.base text
        ("STK-review", StockScopeTests.RunReview),   // code review fixes: the take block's count, a named take's scope, a sum with none counted, outside lines with items
        ("STK-cover", StockCoverTests.RunCover),   // 실기 고침 1: a take step the preparation in front of it fills moves only the rest (none left: passed over)
        ("STK-store", StockCoverTests.RunStore),   // an earlier store into the take's chests supplies that take (no preparation for that much)
        ("STK-named", StockNamedTests.RunNamed),   // 실기 고침 2: a take naming one chest no one read inside goes there and opens it
        ("STK-named-plan", StockNamedTests.RunNamedPlan),   // 검수 반영 I2: the plan check counts no shortage at a named unseen chest (no preparation stands in for it)
        ("STK-named-way", StockNamedTests.RunNamedWay),   // 검수 반영 I3: a named unseen chest with no way is said so in the block, with the reason
        ("STK-way", StockScopeTests.RunWay),   // 보고 사실 층 상자 재료 S1: the one way record of a chest (AIChestWay over the member's failure memory, 이동 재구축 3b B7) and its writers / readers   // 기지 자원 동기화 K4: team.base with the table (head, ids, sum on the cut), net zero, once, the brief
    };

    static readonly (string, Action)[] SharedWorkAndBaseCraft =
    {
        ("SHARE", ShareTests.Run),   // 공용생활 2026-11-12 커밋 1: claims, backed shares, owed, budget, split, deposit chest, scope (Core/AIShareClaims · AIShareRules)
        ("DRAW", ShareTests.RunDraw),   // 공용생활 커밋 1: the draw check before a recipe button (M4, N-2)
        ("TIDY", ShareTests.RunTidy),   // 공용생활 커밋 1: the surplus table and the tidy gate (5-1, 5-2)
        ("BASES", ShareBasesTests.Run),   // 공용생활 §11 여러 기지: any base shared, tidy only at the main base, deposit to the station's base, team.base by base
        ("BOARD", ShareBoardTests.Run),   // 공용생활 커밋 3: the team board, place check, smelt ranking, FitTeam (Core/AIShareBoard)
        ("SI", StationIntentTests.Run),   // 시설 계획 겹침 2026-11-29 (Core/AIStationIntent.cs): targets, the filter (a)·(b), the words, repeat keys and the limit, the row's life, builds, the wiring
        ("SPW", SharePlanTests.RunWalk),   // 공용생활 dev-3a 걷기: budget per walk, the draw record, owed, the running step's remainder (R7 · R8 · R4 · R3 3)
        ("SPQ", SharePlanTests.RunQueue),   // 공용생활 dev-3a 큐 커밋: code step kinds, soft failure, deposit / tidy hooks (Core/AIPlanShare, R1 · R3 · G1 · G2 · G5)
        ("SPE", SharePlanTests.RunEmpty),   // 공용생활 dev-3a R5: the empty take passed over / filled before the step that uses it (share.empty)
        ("SPR", SharePlanTests.RunRank),   // 공용생활 dev-3a B② · C4: the team's smelt ranking for P2, the walk to a team station before placing one more
        ("SPM", SharePlanTests.RunDraw),   // 공용생활 dev-3a M4: the draw check before the craft button (ExactCandidate, Stale, the ① facts)
        ("SPI", SharePlanTests.RunIdle),   // 공용생활 dev-3a §11: the idle work's words for team.members.now (AIShare.IdleWorkNow)
        ("SPF", SharePlanTests.RunFix),   // 공용생활 dev-3a impl-5-share-review S1 · S2 · K1 · K3 · G2 · G7 + 실기 craftbase-1 s7 (길 없는 상자)
        ("SPG", SharePlanTests.RunReview),   // 공용생활 dev-3a impl-5-share-review K2 · G6 · M4 S1 · R6 · G1 · G3 · G4 · G5 + 실기 s7 막힘 문구 · s1 대기 작업 광석 한 칸
        ("SPD", SharePlanTests.RunDepositFirst),   // 공용생활 dev-3a impl-6: the craft button draws the bag first (공용 검수 B-2) — deposit first, the queue hook
        ("SHL", ShareLeaveTests.Run),   // 공용생활 5-2 T2 잠깐 나감 (사용자 결정 2026-11-13): the tidy by two facts — the trip guess and the base steps after it
        ("TIDYT", TidyTakenTests.Run),   // 사용자 결정 D-K5b (2026-11-15, 기지자원동기화 live-k5/cause.md 3-4 (나)): T1 keeps what the plan's take steps took out
        ("TIDYGK", TidyGoalKeptTests.Run),   // 기지 선택 실기 결함 1·2 (사용자 결정 2026-11-26): a host take / counted store that ended well — T3 · ⑥ keep what it left until the next goal / plan
        ("QSTACK", QuickStackTests.Run),   // the main base's quick stack while waiting (the slot lock way): classes, the game's send, the start, the states, the landing, the order, the wiring
        ("BSTP", BaseStockPrincipleTests.Run),   // 기지 자원 원칙 (사용자 2026-11-15, live-k5/principle-gap.md): base chests by the table on the menu's lists and words, take base, onward take, the old paths, the sum line, the first-screen errand
        ("K5B", BaseStockK5bTests.Run),   // 기지 자원 동기화 K5b 실기 고침 (2026-11-16, live-k5b-result.md N2 · N1): take base done at its count, chest_ids as the executor knows them
        ("N3", BaseStockN3Tests.Run),   // 기지 자원 동기화 K5b N3 (2026-11-16, live-k5b-result.md S2b): a store with no where holding another's share — a base chest only, else held (the owed kept)
        ("SL1", ShareLive1Tests.Run),   // 공용생활 실기 1판 (2026-11-13 live-result-1.md): D1 a chest take counting its own take twice …
        ("SOWE", ShareLive1Tests.RunTestOwe),   // TEST ONLY /ai <member> share owe: the parse and checks, the test-marked owed entry and its clear
        ("SPK", SharePlanTests.RunReach),   // 공용생활 dev-3a impl-6: one chest range (6-5 3), B② outside the base (R-a), the idle work's ore range (R-b)
        ("BC1", BaseCraftTests.RunPlace),   // 제작쪽 실기결함 1 (2026-11-13): a place option a body overlaps is refused and the options picked again
        ("BC2", BaseCraftTests.RunBase),   // 제작쪽 실기결함 2 (사용자 결정 2026-11-13): the world's bases — one main base + outposts, changed by the host only
        ("BC4", BaseCraftTests.RunIdleOres),   // 제작쪽 실기결함 4: the idle work with no goal keeps the nearest single ore walls direct (sp-idle wait)
        ("BC5", BaseCraftTests.RunStoreAll),   // 제작쪽 실기결함 5: a store naming no item gets an errand row (L8 넣을 상자 없음)
        ("BC6", BaseCraftTests.RunBaseChests),   // 합본 실기 결함 5: base chests = remembered chests inside any world base (main or outpost), whoever placed them
        ("BC7", BaseCraftTests.RunChestRoutes),   // 검수 review-3 H3 · 이동 재구축 3b B7: a base chest whose way was not found lately (the failure memory) is no room
    };

    static readonly (string, Action)[] ChestSorting =
    {
        ("SORT", ChestSortTests.Run),   // 상자분류정리 K1 2026-11-15 (Core/AIChestSort.cs, design.md 8-1): groups (+ the kgdump split when a dump is here), roles, scope, one more chest, ranks, Expand · RouteText, Plan, lease, audit, rule line
        ("SORT-K2", ChestSortTests.RunWiring),   // 상자분류정리 K2: the facts reader (AIChestSortFacts) only behind the test command /ai sort, kgdump tags
        ("SORT-K3", ChestSortK3Tests.Run),   // 상자분류정리 K3: the plan side of the chest place / craft check (Core/AIChestSortPlan.cs) and every hook behind chestsort.on
        ("SORT-K4", ChestSortK4Tests.Run),   // 상자분류정리 K4: the roles kept (Core/AIChestRoles.cs: chest-roles.json, sync from the table, 뺌 · 정함 · 다시, ChangedMs) and the check on them
        ("SORT-K5", ChestSortK5Tests.Run),   // 상자분류정리 K5: every deposit and store follows the roles (Core/AIStoreRoute.cs: the deposit chest, the marks, the route steps, the host's store) and its wiring
        ("SORT-K6", ChestSortK6Tests.Run),   // 상자분류정리 K6: what the LLM sees (Core/AIChestReport.cs: the rule line, the roles line, the chest tags in team.base) and off = the bytes before
        ("SORT-K7", ChestSortK7Tests.Run),   // 상자분류정리 K7: the sort (다시 정리) — Plan's slot count, the ledger's sort carry, the idle work's order, the stops, what is left alone, the lease, ping-pong, and its wiring
        ("SORT-DS1", ChestSortDS1Tests.Run),   // 상자분류정리 D-S1 (사용자 결정 C): a store with no where outside every base is carried until the main base (Core/AIChestSortDefer.cs) — the turn, merging, the bag count, the deposit, the bag full, the file, both switches off
        ("SORT-LF", ChestSortLiveFixTests.Run),   // 상자분류정리 TPC 실기 결함 후보: C4 content group first (Assign k < 6), C3 roles again when none is left, C2 the head counts without keep chests
        ("SORT-BS", ChestSortBsMergeTests.Run),   // 상자분류 × basestock N3 merge: the order D-S1 → N3 → K5, the overlap (max once), the three switch sets, N3 Blocked held, the split mark
    };
}
