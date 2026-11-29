using System;

internal static partial class TestGroups
{
    static readonly (string, Action)[] BaseArea =
    {
        ("BASEAREA", BaseAreaTests.Run),   // 기지범위LLM S1 2026-11-14 (Core/AIBaseAreaMap.cs, Core/AIBaseAreaRules.cs): area-input v1, zones, clues, grid, prompt, answer check, range, stand-in, base-areas.json — nothing calls it yet
        ("BASEAREAREAD", BaseAreaReadTests.Run),   // 기지범위LLM S2 (Core/AIBaseAreaScan.cs, AIBaseAreaRead.cs): codes, kinds, the frame split, the overlay, the load verdict, the dump file, the wiring (only /ai basearea dump)
        ("BASEAREALOAD", BaseAreaLoadTests.Run),   // 기지범위LLM S4 C1 2026-11-15 (Core/AILoadArea.cs, byte for byte from basestock 5c303038): the pure load rules — circles, rects, the base area's windows, disk, LoadHold, the key
        ("BASEAREAFLOW", BaseAreaFlowTests.Run),   // 기지범위LLM S4 C1 (Core/AIBaseAreaFlow.cs): the judge runner on a fake clock — triggers, generations, late answers, the load wait, replies sorted, members, retries, limits, two kinds — nothing calls it yet
        ("BASEAREAASK", BaseAreaAskTests.Run),   // 기지범위LLM S4 C2 (Core/AIBaseAreaAsk.cs, rails · pins · the record's new fields): what is asked (S3.5 answers), places in words, answer / ask-back / other, notes, closing, pins, dug tiles — nothing calls it yet
        ("BASEAREAWATCH", BaseAreaWatchTests.Run),   // 기지범위LLM S4 C3 (Core/AIBaseAreaWatch.cs): the big-change watch on made-up maps (10장 a~e, dug tiles and open dig jobs not counted), the wider window 64 → 96 → 128 (6.9) — nothing calls it yet
        ("BASEAREAMOAT", BaseAreaMoatTests.Run),   // 기지범위 S4 해자 2026-11-15 (Core/AIBaseAreaRules.cs Moat, 사용자 결정 "기지로 침"): the water round a range within 3 past the wall's outer face (a wall 1…3 thick; 2026-11-15 거리는 벽 바깥에서) or 3 from the inside where no wall stands, in pieces of 8+, a wall four thick (nothing past it), a gate of doors, cut pieces, a pool, a pond, far water, the judge's text unchanged, not saved
        ("BASEAREAGAME", BaseAreaGameTests.Run),   // 기지범위LLM S4 C5 (AIBaseArea.cs): read from the sources — the callers (Update, ChangeWorldBase, the command), the switch off doing nothing, the save, Current(d), the notes, one kind; C5b: PinTiles, FillExempt (AddLive · OpenRuns · Exempt · FillOut, the edge lines)
        ("BASEAREASHARE", BaseAreaShareTests.Run),   // 기지범위 C8 (2026-11-16, design-s4.md 12장): AIShareBases.InBase asks the base area (hook Area): off = the radius as before (grids against the old code), on = the range in/out, the callers with a base point, 넓음 not used unless the host took it, basearea-share.off, the game side from the sources
        ("BASEAREAD1", BaseAreaD1Tests.Run),   // 기지범위 s4r 1116 결함 D1 (2026-11-17): the base point's wide zone not asked (F1), big zones placed by the nearest tile (F2), the result line as the host said (F3), a second '다시' waits (D4), more in two lines (D5); the TPC shape
        ("BUNI", BaseUnifyTests.Run),   // 기지범위-판정-통일 (2026-11-26, 사용자 결정): every base test through the shared judgement, which reads the base design's range (Covers: inside, edge, moat, a 넓음 range too; no range: 20) — the base walls, the base design's InMain (MainAt), the idle work, the places' '기지 안'; the copies and the test-only radius overloads gone
        ("BASEAREAV2", BaseAreaV2Tests.Run),   // 기지범위 v2 (2026-11-26, design-v2.md): steps 20 → 128, no base point zone put in (no stand-in of it), an empty answer = the disk of 20 (every test, the base design too), endless → the host told, the load (Start, 60 s, the disk) and the mask, partial / empty records judged again, rev 4 llm judged once more, rev 5
        ("BASEAREAV2FIX", BaseAreaV2FixTests.Run),   // 기지범위 v2 코드 검수 반영 (code-review-v2.md): the mask by the read start circles, the disk one fact, question numbers and the example, the guard like with like, once an hour
        ("BASEAREAGAP", BaseAreaGapTests.Run),   // 가상 벽 (design-gapwall.md): 1~2 tile gaps closed on the base area judgement's map; the base design's maps without
        ("BASEAREABU02", BaseAreaBu02Tests.Run),   // bu02 실기 결함 A (2026-11-27, bu02-defects.md): no 'changed' question after a host's answer, the watch p wants 8 tiles, the '다시' words
    };

    static readonly (string, Action)[] BasePlans =
    {
        ("BASEPLAN", BasePlanTests.Run),   // 기지 설계 ①단계 B1 2026-11-15 (Core/AIBasePlanData.cs): base-plan.json v1 round trip, old / newer files, one field dropped alone, the store, OpenDigs = doing only
        ("PLACEDWALLS", PlacedWallsTests.Run),   // 기지 설계 ①단계 B2 (Core/AIPlacedWalls.cs, AIPlacedWallBook.cs): the placed-wall ledger, 128 tiles, seen again → dropped, the 5 s batch, one line in PlaceSkill
        ("PLACEDOBJ", PlacedObjectsTests.Run),   // 기지 설계 ②단계 N0 (Core/AIPlacedObjects.cs, AIPlacedObjectBook.cs): the placed-object ledger, origin ai / unknown, moved, a base read drops the gone rows, one note per PlaceSkill confirm
        ("PLACEOBSERVE", PlaceObserveTests.Run),   // 2026-11-23: PlaceSkill's pending observations (ObserveOnce) are code, not comment (합본 42682bff glued pending-1 onto a comment)
        ("BASEPLANMAP", () => BaseWidenTests.Off(BasePlanMapTests.Run)),   // 기지 넓히기 1차 X6: with SealFlow off (the flag-on words: BASEWIDENFLOW)   // 기지 설계 ①단계 B3 (Core/AIBasePlanMap.cs, Core/AIBasePlanRules.cs): the design map marks and window, Check 1~12, Fill, the path walk, the S2 dump's map text
        ("BASEDIG", () => BaseWidenTests.Off(BaseDigTests.Run)),   // 기지 넓히기 1차 X6: with SealFlow off (the flag-on rim: BASEWIDENFLOW)   // 기지 설계 ①단계 B4 (Core/AIBaseDigRules.cs): the natural-wall evidence (ledger …), the dig checks 1~11, Next and claims, Recheck, the hooks of B3
        ("BASEPLANFLOW", () => BaseWidenTests.Off(BasePlanFlowTests.Run)),   // 기지 넓히기 1차 X6: with SealFlow off   // 기지 설계 ①단계 B7 (Core/AIBasePlanFlow.cs on S4's runner): base_plan · farm_plan kinds, P1~P5, late answers, retries, the queue, signals · tries · stuck · releases, digs 0, no slot = stop, the cap, Apply — wired from AIBasePlan.cs (B8a)
        ("BASEPLANFACTS", BasePlanFactsTests.Run),   // 기지 설계 ①단계 B8b (Core/AIBasePlanFacts.cs): the overlay's boxes · tiles · cells (tilled, crop, not hoeable, the ground's tileset; no water read), the map's 'd' ',' 'p', the dig facts from the game's tables (no ledger → nothing dug, copies, PrevCode), the made wall, PlacedBy, brain.Gear
        ("BASEPLANSESSION", BasePlanSessionTests.Run),
        ("BASEPLANGAME", BasePlanGameTests.Run),   // 기지 설계 ①단계 B8a (AIBasePlan.cs, its lines in AIBaseArea.cs · AIBase.cs · AIBody): the switches and their one reader, baseplan.off byte for byte, the runner by kind, Drive, the queue, the base moved, the read's look, basearea off, off midway, the file, notices · commands, no 85 %, the dig switch
        ("BASEPLANSLOTS", BasePlanSlotsTests.Run),   // 기지 설계 ①단계 B9 Core (Core/AIBasePlanSlots.cs, plan: in Core/AIPlaces.cs, the ① rules' plan walk and wait): the main base, a slot for an item and its holds, the hook's answer (first design 2 min, no slot 3 min, stuck / claude down stop), C4 · C9 · C5 · C6
        ("BASEPLANNEAR", BasePlanNearTests.Run),   // 기지 설계 ②단계 N2 (Core/AIBasePlanNear.cs, the near fill in AIBasePlanRules.Filler, AIBasePlanSlots.Ordered by use): pairs, a chest beside, SideGap, one row, sides, the farm chest, N2 10 tiles, N8 line, the order — off = ①
        ("BASEPLANMOVE", BasePlanMoveTests.Run),   // 기지 설계 ②단계 N3 (Core/AIBasePlanMove.cs, the moves read in AIBasePlanRules.Check): owner, the numbered objects, moves kept / dropped, targets, off
        ("BASEPLANASK", BasePlanAskTests.Run),
        ("BASEPLANV3", BasePlanV3Tests.Run),   // 기지 설계 3판 (2026-11-22 기지-설계-3판.md 6.3): ForMainBase, the rows (4.0), the row kind, turn 2 when and the two turns on the runner, the turn-1 placings kept, the first design on its way, the deferrals, the time limits, the word scan, the space table and result map, an older record, keep, C9b, C4b   // 기지 설계 ②단계 N7 (Core/AIBasePlanAsk.cs; AIBasePlan.HostSaid · YieldAsks · MoveAskTick, AIBaseArea.BeforeAreaAsk, the chat line, '/ai base 옮기기 다시'): open, words, read, answer, release, expiry, yield, wiring
    };
}
