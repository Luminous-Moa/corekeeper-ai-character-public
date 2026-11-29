using System;

internal static partial class TestGroups
{
    static readonly (string, Action)[] BaseWidening =
    {
        ("BASEWIDEN", () => BaseWidenTests.Off(BaseWidenTests.Run)),   // 기지 넓히기 1차 X6: the W behaviour with SealFlow off (on: BASEWIDENFLOW)   // 기지 넓히기 W1~W4 (Core/AIBaseWiden.cs, the digging slots of AIBasePlanSlots, AIBaseWidenRun.cs): the job clock, the worker pick, tiles, ends, the slot wait on the dig, the start notice, the wiring
        ("BASEWIDENR", () => BaseWidenTests.Off(BaseWidenTests.RunReview1)),   // 기지 넓히기 R (review-1 꼭1 · 꼭2): a cut put-back pending (first next turn, told once, never dug), an S-slot key nobody waits on out of the count
        ("BASEWIDEN2", BaseWidenTests.RunX1),   // 기지 넓히기 1차 X1 (plan-6 3.1 · 3.2-4): the saved fields after the dig, the snapshot, SealFlow, the clock after the dig, the pick turn, NextStep
        ("BASEWIDENDOORCORE", BaseWidenTests.RunX2a),   // 기지 넓히기 1차 X2a (plan-6 3.5 ⑤ · 3.6 · 3.7 · 3.14): part_doors, the chests to open in a round, a door spot left open and its looks, many-door batches
        ("BASEWIDENSEAL", BaseWidenTests.RunX2Seal),   // 기지 넓히기 1차 X2 (plan-6 3.3 · 3.4, X0 갈래): the tiles to close (3.3 table, water a wall tile, a natural object broken — Q5), the fail count, the 170 cap, gaps and batches
        ("BASEWIDENSTEP", BaseWidenTests.RunX3),   // 기지 넓히기 1차 X3 (plan-6 3.1 · 3.4 · 3.12 · 4.2 X3): the seal run in the game — the build's steps, the test command, fail kinds, the placing hook, S4 hooks, the wiring
        ("BASEWIDENDOOR", BaseWidenTests.RunX4),   // 기지 넓히기 1차 X4 (plan-6 3.5 · 3.6 · 3.7 · 3.8): the door step, the pickups, door_wait · door_store, the edge step's table and reseal, the wiring
        ("BASEWIDENSTORE", BaseWidenTests.RunX5),   // 기지 넓히기 1차 X5 (plan-6 3.9 · 3.10 · HEAD 덧붙임): where the dug blocks go (상자분류 on · off), the store start, the host-using clock, the move ladder B, the wiring
        ("BASEWIDENFLOW", BaseWidenTests.RunX6),   // 기지 넓히기 1차 X6 (plan-6 3.1 · 3.2 · 3.11 · 3.13): the switch on — the rim, the map words, put_back → opened, a breach opened, the host words, the put-back gone
        ("BASEWIDENREVIEW", BaseWidenTests.RunX7),   // 기지 넓히기 1차 X7: the independent review's findings fixed
        ("BASEWIDENREVIEW2", BaseWidenTests.RunX8),   // 기지 넓히기 1차 X8~: the second independent review (review-impl1) fixed — widen door places on the edge, the reseal ends, blocks short, the open spots told, the store waits for the host
        ("BASEWIDENREVIEW3", BaseWidenTests.RunX16),   // 기지 넓히기 1차 X16~: the narrow re-review (review-impl2) fixed — the record's widen places on every pick, a widen door gone is a breach, the craft goal counts more and is given again, Q8 walls off the other exits
        ("BASEWIDENREVIEW4", BaseWidenTests.RunX22),   // 기지 넓히기 1차 X22: review-impl3 꼭D · 꼭E — a door_wait's edge door survives a restart (hung, the old move once), a refused bag door no longer holds the craft goal for ever
        ("BASEWIDENFIX1", BaseWidenTests.RunFix1),   // 기지 넓히기 1차 고침1 (2026-11-20 맡지않음 조사): the host stop rests nobody (사용자 결정), the nobody-picked line, the test command widen, the start notice joined
        ("BASEWIDENFIX2", BaseWidenTests.RunFix2),   // 기지 넓히기 1차 고침2 (고침1 검수): the stop drops the worker before, a member on the host's work is no candidate (사용자 결정), the line's smaller fixes
        ("BASEWIDENFIX3", BaseWidenTests.RunFix3),   // 기지 넓히기 1차 고침3 (고침2 재검수): no line in the turn gap, the host-work table in Core, 받음 ends with the answer, Pick ① lets the host-work worker go
        ("BASEWIDENFIX4", BaseWidenTests.RunFix4),   // 기지 넓히기 1차 고침4 (⑨′ 실기): the seal walls dig-fill cells of a walk (closed way first, opened: filled — on ⑪-2), the stop / seal words, the worker before after a step, a pause, a fight in the dig
    };
}
