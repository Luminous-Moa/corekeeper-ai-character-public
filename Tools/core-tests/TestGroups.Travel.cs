using System;

internal static partial class TestGroups
{
    static readonly (string, Action)[] TileReads = { ("TR3", TileReadSourceTests.Run) };   // 칸 읽기 빠른 길 3 (tileread-review.md 지적 2): ReadFact / FrontierJob.Cost and the tileread bench's copies of them, the same shape

    static readonly (string, Action)[] TunnelSearch =
    {
        ("AR", ApproachSearchTests.Run),
        ("TUNNEL-JOB", TunnelSearchJobTests.Run),
        ("TUNNEL-SHARED", SharedTunnelSearchTests.Run),
        ("TUNNEL-MERGE", TunnelMergeTests.Run),   // mergesearch-20261113: one continued expansion = the separate searches
    };

    static readonly (string, Action)[] MoveAndGatherReplay =
    {
        ("SSD", StepScriptDiffTests.Begin),   // 실행층 정비 ① 커밋 1: the common frame = the gather script as it was (random looks; the watch stays on for GS · GRO)
        ("MVD", MoveDiffTests.Begin),   // 이동탐험 커밋 2 (옮기기): the gather script after the move = right before it (PreMoveGather.cs) — the chains' shape, random looks with the verdict's cell and the limited edition; the watch stays on for GS · DET · GRO
        ("GS", GatherScriptTests.Run),   // 채집 스크립트 2026-11-11
        ("HPE", HpEatTests.Run),   // 체력 먹기 2026-11-25 (Core/AIStepScript.cs StepHealRule): R3 eats when the missing health ≥ 85 % of a food's heal (least waste), the emergency at 30 %, the running heal over time not counted twice, the gap; inside the SSD/MVD watch (the old copies follow the rule)
        ("HEO", HungerEatOrderTests.Run),   // 배고픔 먹기 순서 2026-11-25 (Core/AIStepScript.cs StepFeedRule): R4 eats by the effects only (검수 고침, 2차): no effect but hunger first (least hunger), then the smallest effect size (buff seconds + 10 per heal point); no potion and no food that lowers health; inside the SSD/MVD watch
        ("GC", GoalCountTests.Run),   // 목표 수 규칙 1단계 2026-11-12
        ("DET", DetonateTests.Run),   // 폭발 벽 터뜨리기 1차 2026-11-12
        ("CLK", ClockFixTests.Run),   // 전투 시계 고침 2026-11-13: the old combat code reads the enemies' game timers with AIBlastWatch.SimNow, not the world clock
        ("GRO", GatherRouteTests.Run),   // 채집 동선 2026-11-11
        ("SSD2", StepScriptDiffTests.End),   // 실행층 정비 ① 커밋 1: … and the existing gather scenes compared
        ("MVD1", MoveDiffTests.Rehook),   // 이동탐험 커밋 2: … the scenes so far compared, the watch put back (SSD2 took every watch off) for GSD · GHW
        ("GSD", GatherDirTests.Run),   // 갈래 유지 2026-11-12 (Core/AIGatherHead.cs) — after SSD2: it changes the picks on purpose (rows with the verdict cell)
        ("TBB", TravelBounceTests.Run),   // 8판 B3 976.5 / 9판 gd2 551.6: an unanswered step back into the area just left while walking in is not a new visit (AITravelRules.BounceBack)
        ("TCE", ContactEntranceTests.Run),   // travelpp-review-1 3: the way in through a neighbouring area is marked (AIAreaRules.LastOutsideOnEntry)
        ("GHW", HeadWayTests.Run),   // 실기 10판 B3: a held head is followed only through an exit on the way to it (Core/AIGatherHead.cs OnWay)
        ("MVD2", MoveDiffTests.End),   // 이동탐험 커밋 2: … and the scenes with the verdict's cell (GSD · GHW) compared
    };

    static readonly (string, Action)[] MovementAndExploration =
    {
        ("ROOM", RoomModelTests.Run),   // 이동탐험 커밋 3: the room model of the area analysis (섬 무시 9 + 크기 상한 묶기 300), off = the analysis before
        ("MV", MoveRunTests.Run),   // 이동탐험 커밋 4: the move area's own rules for the exploration step (Core/AIMoveRun.cs) — MV the rules, MVH the halt table, the registry and the wiring (the move script switch: on by default, movescript.off)
        ("MVG", () => { DigFillRules.On = false; try { MoveGotoTests.Run(); } finally { DigFillRules.On = true; } }),   // 기지벽 파고메우기 커밋 5: the rules of someone else's walls as before = digfill.off (on: DGF others). 이동탐험 커밋 5: goto · home · the grave (Core/AIMoveRun.cs) — the destination walk, toward it with no known way, the dig choices of those steps, the base edge way closed again behind (바꿈 1), one bag sort after the grave (바꿈 2), 2-8 deferral (자리만)
        ("MVC", MoveCommonTests.Run),   // 이동 공용화 2026-11-15 (movecommon.on, default off): the move rules' walking also while the gather script is in charge — the switch, the one predicate (MoveStepRules.RulesWalk), the four widened and someone else's walls on / off, the no-way mark of a gather dig (NoWayWhy), off = as before
        ("MVF", MoveForkTests.Run),   // 이동탐험 커밋 7: the MOVE-FORK / MOVE-FORK-OUT record lines (Core/AIMoveFork.cs) — shapes, kinds, options, picked, the result 60 s on / replan; off = as before (movefork.on)
        ("MVF7", MoveForkReviewTests.Run),   // 이동탐험 커밋 7 검수 7: the fold's pick by way, places given back by unanswered moments, the switch off drops what is open, partial rules picks, the last result as a value
        ("MVL1", MoveLive1Tests.Run),   // 이동탐험 실기 1 결함 (fix-live1.md): D3 the walk back passed over for the next walk to new ground, D4 the way back out of a dead end, D5 continue / dig / stop as MOVE-FORK options — the live scenes
        ("MVN", MoveNearTests.Run),   // 이동탐험 커밋 2b: NewGroundNear (the nearest new ground on foot, the running exploration too) and HoldHeadClock — read / clock only, nothing calls them yet
        ("GHR", GatherHandTests.Run),   // 채집 손 규칙 2026-11-13 (handrule-design 개정 3, Core/AIGatherHand.cs): Q1 · Q2 by hand rules, only with GatherFacts.Hand (gatherhand.on) — after MVD2 (they change the picks on purpose)
        ("GHF15", GatherFix15Tests.Run),   // 채집결함고침 2026-11-14 (실기 15): line 1 with the spare picks, Q2 rows kept through the goal refinement, line 4 rests instead of exploring — after GHR
        ("GLO", GoalLossTests.Run),   // 잃은 광석 2026-11-13: what a down took of a gather step is not secured until it comes back into the bag (StepLoss)
        ("NP", NoProgressTests.Run),   // 반복오류 2026-11-11: the no-progress watch and the repeat fixes
        ("BWL", BaseWallTests.Run),   // 기지벽 2026-11-14 (Core/AIBaseWalls.cs): placed walls within a base's radius on a way — fact and record only (GatherWayFact / SCRIPT-HAND), after MVD2
        ("BWH", BaseWallHandTests.Run),   // 기지벽손 2026-11-15 (Core/AIGatherHand.cs Q1 line bw): a remembered target whose way breaks base walls is left out as line 1; all out → no (said upward, a K3 step ends); gatherhand off = as before
        ("EXJ", ExploreJudgeTests.Run),   // 탐험 지도 판정 2026-11-11
    };

    static readonly (string, Action)[] RootGathering = { ("RF", RootFastTests.Run) };

    static readonly (string, Action)[] GatheringAndBaseWalls =
    {
        ("GMV", GatherMoreTests.Run),   // Run after SSD2 / MVD2, which check the original gather inputs.
        ("GNW", GatherNoWayTests.Run),   // 채집 NoWay 읽기 2026-11-16 (Core/AIGatherNoWay.cs, movecommon.on): a put-off ore's way waited for, ores past walls someone else made left out, the way out said upward — GatherFacts.NoWay null / empty = as before; after SSD2 / MVD2
        ("MDF1", MoveDoorFixTests.RunWayDoor),   // 이동 문 고침 M1 2026-11-16 (Core/AIDoorPass.cs WayDoor*, AITravelRules.KnownPath openToo): a closed door the planner passes 13-14 tiles off is walked through (the way door after the NearDoor guess)
        ("MDF2", MoveDoorFixTests.RunRootDoor),   // 이동 문 고침 M1b 2026-11-16 (Core/AIDoorPass.cs ReachThroughDoors): a root behind a closed door the walk may pass is offered (the reach through passable doors, the root choices only)
        ("MTO", MoveDoorFixTests.RunTrapped),   // 이동 갇힘 파나감 2026-11-16 (사용자 결정): no way out on foot from another member's base — the verdict's digs past its perimeter offered, no mark; the watch's way out keeps its ends then
        ("MDF3", MoveDoorFixTests.RunOthersPlan),   // 이동 문 고침 G15 2026-11-16 (Core/AIMoveRun.cs MoveStepRules.OthersPlanWall …): the map verdict breaks no cell of another member's base perimeter while the move rules walk; no way out on foot then: trapped (이동 갇힘 파나감, MTO — dug out, no NoWay[digout] mark)
        ("GVB", GatherVisibleBwTests.Run),   // G-1 채집이동합본실기 2026-11-16 (Core/AIGatherHand.cs HandBaseOut; 고침 3: 기지는 다 공용, 갇히면 파고 나감): a visible target / resume / standing mine past or on any base wall is left out, nothing asked upward; trapped in a base: dug out; gatherhand.off = as before; after SSD2 / MVD2
        ("MBW", MoveBaseWallTests.Run),   // 이동기지벽 2026-11-17 (investigate-4d.md; 사용자 결정 "기지는 다 공통", "나갈 길이 벽뿐이면 파고 나감"): the move rules plan, check and walk with the gather side's base wall band (own plan too), trapped by its way-out read
        ("GMR", GatherRingTests.Run),   // 고침 5 채집이동합본실기 2026-11-16 (investigate-gm-drop.md; Core/AIBaseWalls.cs BaseWallCell · InAnyBaseWall · WalkCloser): the base wall band (2 from the room, joined to the ring, any material) left out of the gather targets, closed on the walk a gather dig plans; trapped: dug out
    };

    static readonly (string, Action)[] DigFill = { ("DGF", DigFillTests.Run) };   // 기지 벽 파고 메우기 2026-11-17 (Core/AIDigFill.cs; 사용자 "못 파게 말고 파고 메우게"): dig the band when the closed way is none or N longer, fill each cell past it, inner first, the cells left open owed as rows
}
