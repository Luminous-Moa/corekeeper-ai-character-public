using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Unity.Mathematics;

// The world's shared field ledger, the field to tend (a base's only), an answer's where outside every base, the plan's zone tiles
// and the crop rule (Core/AIFarmPlots.cs).
public static class FarmPlotsTests
{
    public static void Run()
    {
        // T1 the ledger: note, forget, write and read back; a broken text gives no ledger
        {
            var b = new AIFarmPlots();
            bool n1 = b.Note(new int2(1, 2), 100), n2 = b.Note(new int2(1, 2), 50), n3 = b.Note(new int2(-3, 4), 200);
            var r = AIFarmPlots.TryRead(b.Write(), out var back);
            bool forgot = b.Forget(new int2(-3, 4));
            Program.Check(n1 && !n2 && n3 && r == AIBasePlanSet.ReadResult.Ok && back.Count == 2 && back.Has(new int2(1, 2)) && back.SinceOf(new int2(1, 2)) == 100
                && back.Has(new int2(-3, 4)) && forgot && b.Count == 1
                && AIFarmPlots.TryRead("{\"v\":1,\"plots\":", out _) == AIBasePlanSet.ReadResult.Unreadable
                && AIFarmPlots.TryRead("{\"v\":9,\"plots\":[]}", out _) == AIBasePlanSet.ReadResult.Future,
                "FPL1. the ledger notes a tile once, writes and reads back its tiles and times; a broken or newer text is not read");
        }
        // T2 tiles noted before the file is read stay after it is read (the file's ledger takes them in)
        {
            var early = new AIFarmPlots(); early.Note(new int2(5, 5), 300); early.Note(new int2(1, 1), 10);
            AIFarmPlots.TryRead("{\"v\":1,\"plots\":[[1,1,20],[2,2,30]]}", out var file);
            file.Merge(early);
            Program.Check(file.Count == 3 && file.Has(new int2(5, 5)) && file.SinceOf(new int2(1, 1)) == 10 && file.SinceOf(new int2(2, 2)) == 30,
                "FPL2. the tiles noted before the file was read are put into the file's ledger (the earlier time kept)");
        }
        // T3 a plot in view without dug-up ground twice in a row is forgotten; dug-up ground again resets the count
        {
            var b = new AIFarmPlots(); var t = new int2(0, 0); b.Note(t, 1);
            bool a1 = b.ObserveGone(t, false), a2 = b.ObserveGone(t, true), a3 = b.ObserveGone(t, false), a4 = b.ObserveGone(t, false);
            Program.Check(!a1 && !a2 && !a3 && a4 && !b.Has(t), "FPL3. two looks in a row without dug-up ground forget a plot; a dug look in between starts the count again");
        }
        // T5 the field to tend
        {
            var bases = new List<int2> { new int2(0, 0), new int2(100, 0) };
            Func<int2, int> at = t => math.distance((float2)t, new float2(0, 0)) <= 20 ? 0 : math.distance((float2)t, new float2(100, 0)) <= 20 ? 1 : -1;
            var ledger = new List<int2> { new int2(3, 3), new int2(-10, 5), new int2(102, 1), new int2(140, 0) };
            var inMain = AIFarmScope.Choose(new int2(1, 1), bases, at);
            var inOut = AIFarmScope.Choose(new int2(99, 2), bases, at);
            var nearOld = AIFarmScope.Choose(new int2(135, 0), bases, at);
            var edge = AIFarmScope.Choose(new int2(22, 0), bases, at);
            var far = AIFarmScope.Choose(new int2(70, 40), bases, at);
            var mainTiles = AIFarmScope.Tiles(inMain, at, ledger);
            Program.Check(inMain.Index == 0 && mainTiles.Count == 2 && mainTiles.Contains(new int2(-10, 5))
                && inOut.Index == 1 && nearOld.Index == 1 && !AIFarmScope.Tiles(nearOld, at, ledger).Contains(new int2(140, 0))
                && edge.Index == 0 && far.Index == 1
                && !AIFarmScope.Tiles(inMain, at, ledger).Contains(new int2(140, 0)) && !AIFarmScope.Tiles(inOut, at, ledger).Contains(new int2(140, 0)),
                "FPL5. the field: the base stood in, else the nearest base by its point — beside an old plot outside every base too; a ledger tile outside every base is kept but is in no field");
            // an answer's where: all its tiles outside the bases' farm room -> refused; a tile in it, or no tiles of its own (farm, base,
            // none) -> taken. The room: the main base's farm zones when it has a design (inside the base too), else a base's own tiles
            var zones = new List<(int x1, int y1, int x2, int y2)> { (14, -7, 15, -7), (14, -6, 17, -4) };
            Func<int2, bool> inZones = t => AIFarmScope.InRects(zones, t);
            Program.Check(AIFarmScope.NoneInRoom(new List<int2> { new int2(40, 2), new int2(41, 3) }, at, -1, null)
                && !AIFarmScope.NoneInRoom(new List<int2> { new int2(19, 0), new int2(21, 0) }, at, -1, null)
                && !AIFarmScope.NoneInRoom(new List<int2> { new int2(101, 0) }, at, -1, null)
                && !AIFarmScope.NoneInRoom(new List<int2>(), at, 0, inZones) && !AIFarmScope.NoneInRoom(null, at, 0, inZones),
                "FPL5c. an answer's where with no design: all its tiles outside every base -> refused; a tile inside a base, an outpost's, or a where with no tiles -> taken");
            Program.Check(AIFarmScope.NoneInRoom(new List<int2> { new int2(5, 5), new int2(6, 5) }, at, 0, inZones)            // inside the main base, outside its farm zones
                && !AIFarmScope.NoneInRoom(new List<int2> { new int2(5, 5), new int2(15, -5) }, at, 0, inZones)                 // one tile in a zone
                && !AIFarmScope.NoneInRoom(new List<int2> { new int2(101, 0) }, at, 0, inZones)                                  // an outpost (no design): its own tiles
                && AIFarmScope.NoneInRoom(new List<int2> { new int2(15, -5) }, t => -1, 0, inZones)                              // a zone tile outside every base: not more than before
                && AIFarmScope.NoneInRoom(new List<int2> { new int2(15, -5) }, at, 0, _ => false)                             // the first field not decided: no zone yet
                && AIFarmScope.RectsText(zones) == "(14,-7)~(17,-4)" && AIFarmScope.RectsText(null) == ""
                // by the step's mode: fill is not checked (a water tile in the base outside the zones); water and harvest take a plot of
                // the field already there (an old plot outside the zones, inside the base); hoe and plant (and no mode) do not
                && AIFarmScope.WhereCheckOf("fill") == AIFarmScope.WhereCheck.None && AIFarmScope.WhereCheckOf("water") == AIFarmScope.WhereCheck.RoomOrPlot
                && AIFarmScope.WhereCheckOf("harvest") == AIFarmScope.WhereCheck.RoomOrPlot && AIFarmScope.WhereCheckOf("hoe") == AIFarmScope.WhereCheck.Room
                && AIFarmScope.WhereCheckOf("plant") == AIFarmScope.WhereCheck.Room && AIFarmScope.WhereCheckOf(null) == AIFarmScope.WhereCheck.Room
                && !AIFarmScope.NoneInRoom(new List<int2> { new int2(5, 5) }, at, 0, inZones, t => t.x == 5 && t.y == 5)       // water on an old plot outside the zones: taken
                && AIFarmScope.NoneInRoom(new List<int2> { new int2(6, 5) }, at, 0, inZones, t => t.x == 5 && t.y == 5)        // water outside the zones, no plot there: refused
                && AIFarmScope.NoneInRoom(new List<int2> { new int2(40, 2) }, at, 0, inZones, t => true)                        // a plot outside every base: refused (no field there)
                && AIFarmScope.NoneInRoom(new List<int2> { new int2(5, 5) }, at, 0, inZones, null),                             // hoe on that old plot: refused
                "FPL5e. an answer's where at a designed main base: inside the base but outside the farm zones -> refused; a tile in a zone, or an outpost's -> taken; a zone tile outside the base, or no zone yet -> refused; fill not checked; water / harvest on a plot of the field in a base -> taken, hoe / plant there -> refused");
            // the plan's end looks at its zones' tiles: an old plot outside the zones, out of view and unchecked, keeps nothing open
            var field = new List<int2> { new int2(3, 3), new int2(4, 3), new int2(-15, 8) };
            Func<int2, bool> zone = t => t.x >= 2 && t.x <= 6 && t.y >= 2 && t.y <= 6;
            var view = new HashSet<int2> { new int2(3, 3), new int2(4, 3) };
            var inZone = AIFarmScope.Within(field, zone);
            Program.Check(inZone.Count == 2 && !inZone.Contains(new int2(-15, 8)) && AIFarmScope.FieldSeen(inZone, view.Contains, _ => false)
                && !AIFarmScope.FieldSeen(field, view.Contains, _ => false) && AIFarmScope.FieldSeen(AIFarmScope.Within(field, _ => false), _ => false, _ => false),
                "FPL5d. the plan's field seen: its zones' tiles only — an old plot outside the zones does not keep it open (no walk to it); no zone tile: seen");
            var seen = new HashSet<int2> { new int2(3, 3) }; var chk = new HashSet<int2> { new int2(-10, 5) };
            Program.Check(AIFarmScope.FieldSeen(mainTiles, seen.Contains, chk.Contains) && !AIFarmScope.FieldSeen(mainTiles, seen.Contains, _ => false),
                "FPL5b. the field is seen when every tile is in view or checked in this step");
        }
        // T6 the crop rule
        Program.Check(AIFarmCropRule.FieldUnripe(false, true, false, true) && AIFarmCropRule.FieldUnripe(true, true, false, true)
            && !AIFarmCropRule.FieldUnripe(true, true, true, true) && !AIFarmCropRule.FieldUnripe(true, false, false, false)
            && AIFarmCropRule.FieldCrop(true, false, true) && AIFarmCropRule.FieldCrop(false, true, true) && !AIFarmCropRule.FieldCrop(true, true, false),
            "FPL6. a crop on dug-up ground, the seed stage included, is left to grow until it has finished; a plant on natural ground is no field crop");
        // T12 a hoe press makes new plots inside the field's spots only; inside them the inner rule decides
        {
            var spot = new AIFarmSpotField(new FallbackField(new[] { new int2(10, 10) }, new[] { new int2(2, 2) }), t => t.x < 20);
            Program.Check(spot.Of(new int2(1, 1)).Kind == FieldKind.Yes && spot.Of(new int2(25, 0)).Kind == FieldKind.NotField && spot.Of(new int2(2, 2)).Kind == FieldKind.NotField
                && spot.Of(new int2(11, 10)).Kind == FieldKind.NotField && new AIFarmSpotField(new FallbackField(null, null), null).Of(new int2(99, 99)).Kind == FieldKind.Yes,
                "FPL12. the field's spots: a tile out of them is no field for a press; inside them doors and objects stay out");
        }
        Where4();
        FarmZoneLedgerSync();
        AdoptRuleTests();
        LastSeenTests();
        Wired();
    }

    // a world whose bases.json has no main base (the core (0,0) stands in) with a base design and a farm zone, and a judged range:
    // the range's inside rows (y, x1, x2) and the design's farm zone farm1 as they were saved. Both hoe answers are refused — the
    // rect beyond the range and the rect inside the base but off the zone; a farm1 tile is taken
    static void Where4()
    {
        var inside = new List<(int y, int x1, int x2)> { (-7, -2, 9), (-7, 12, 15), (-7, 17, 17), (-7, 20, 21), (-6, -2, 0), (-6, 8, 8), (-6, 11, 17), (-6, 20, 21),
            (-5, -1, 0), (-5, 9, 17), (-5, 19, 23), (-4, -1, 1), (-4, 11, 23), (0, -10, 10), (0, 15, 19), (1, -11, 10), (1, 15, 19), (2, -10, 10), (3, -10, 10), (4, -10, 10) };
        Func<int2, int> baseAt = t => inside.Exists(r => r.y == t.y && t.x >= r.x1 && t.x <= r.x2) ? 0 : -1;   // the main base's range answers; no radius then
        var farm1 = new List<(int x1, int y1, int x2, int y2)> { (14, -7, 15, -7), (14, -6, 17, -4) };
        Func<int2, bool> zone = t => AIFarmScope.InRects(farm1, t);
        List<int2> Rect(int x1, int y1, int x2, int y2) { var l = new List<int2>(); for (int x = Math.Min(x1, x2); x <= Math.Max(x1, x2); x++) for (int y = Math.Min(y1, y2); y <= Math.Max(y1, y2); y++) l.Add(new int2(x, y)); return l; }
        var far = Rect(35, -6, 37, -4); var offZone = Rect(-2, 0, -2, 4);
        bool farRefused = AIFarmScope.WhereCheckOf("hoe") == AIFarmScope.WhereCheck.Room && AIFarmScope.NoneInRoom(far, baseAt, 0, zone);
        bool offRefused = AIFarmScope.NoneInRoom(offZone, baseAt, 0, zone) && offZone.TrueForAll(t => baseAt(t) == 0);
        bool farm1Taken = !AIFarmScope.NoneInRoom(Rect(14, -5, 15, -5), baseAt, 0, zone);
        Program.Check(far.Count == 9 && farRefused && offRefused && farm1Taken,
            "FPL5f. the live world (no main base saved, a design with farm1): hoe at rect:35,-6,37,-4 (outside the range) and rect:-2,0,-2,4 (inside the base, off the zone) are refused; a farm1 rect is taken");
    }

    // a farm answer's where is checked in AIPlanner.CheckGoal before the farm branch lets explicit selectors (mode, item, second, where)
    // pass with no world check; CanFarm (no selector) has no where of its own
    static bool WhereChecked(string planner)
    {
        int head = planner.IndexOf("private static string CheckGoal(World server, Entity player, PlanStep st, int count)", StringComparison.Ordinal);
        int branch = planner.IndexOf("if (d == \"farm\" || d == \"cook\")", head, StringComparison.Ordinal);
        int rule = planner.IndexOf("if (d == \"farm\" && AIFarmPlotBook.OutsideFarmRoom(where, mode) is string room) return AIStepRefusal.WhereWords(room);", head, StringComparison.Ordinal);
        int pass = planner.IndexOf("AILifeGoalForm.Text(where) != null) return null;", head, StringComparison.Ordinal);
        return head > 0 && branch > head && rule > branch && pass > rule && planner.Split(new[] { "AIFarmPlotBook.OutsideFarmRoom(" }, StringSplitOptions.None).Length == 2;
    }

    // Shared farm ledger alignment with the main base's usable farm zones:
    // BaseAtWithFarm boundaries, outpost overlap unification to main base, Note vs Adopt on separate unregistered tiles,
    // two members reading the same main field, first-farm-not-ready mode checks, and zone shrink / off reload persistence.
    static void FarmZoneLedgerSync()
    {
        // 1) BaseAtWithFarm 6 boundary cases (including outpost overlap -> main base and missing mainIdx defensive guard)
        Program.Check(AIFarmScope.BaseAtWithFarm(0, 0, false) == 0
            && AIFarmScope.BaseAtWithFarm(1, 0, false) == 1
            && AIFarmScope.BaseAtWithFarm(1, 0, true) == 0
            && AIFarmScope.BaseAtWithFarm(-1, 0, true) == 0
            && AIFarmScope.BaseAtWithFarm(-1, 0, false) == -1
            && AIFarmScope.BaseAtWithFarm(1, -1, true) == 1
            && AIFarmScope.BaseAtWithFarm(-1, -1, true) == -1,
            "FPL16. BaseAtWithFarm boundaries: main range kept, standalone outpost kept, outpost overlapping main farm zone unified to main, out-of-range main farm zone included in main, outside stays -1, negative mainIdx never overrides");

        // 2) Real production AIFarmPlotBook (Note, Adopt, BaseAt, Pick, Field, Spots, OutsideFarmRoom) +
        //    real production AIBasePlan (ActiveMainRecord, InUsableFarmZone, FarmRecAt, InBaseOrFarm, MainFarmZonePred, FarmPlanAt, FarmRoomOfMain)
        var tileNote = new int2(24, 0);      // raw IndexAt == -1, usable farm zone
        var tileAdopt = new int2(26, 0);     // separate unregistered tile, raw IndexAt == -1, usable farm zone
        var tileOverlap = new int2(34, 0);   // raw IndexAt == 1 (outpost), overlaps main farm zone -> unified to main (0)
        var tileExcluded = new int2(25, 1);  // in Rects, excluded by Inside -> ContainsUsable == false -> stays -1
        var tileOutpost = new int2(52, 0);   // standalone outpost tile -> stays 1
        var memberInMain = new int2(2, 2);

        var farmZone = new BasePlanZone { Id = "farm1", Kind = "farm" };
        farmZone.Rects.Add((24, 0, 35, 1));
        farmZone.Inside = new List<(int y, int x0, int x1)> { (0, 24, 35) };   // row y=1 excluded by Inside

        BasePlanRecord MakeMainRec(BasePlanZone z, bool withFarmPlan)
        {
            var rec = new BasePlanRecord { BaseId = "main", BaseX = 0, BaseY = 0, Unix = 100 };
            if (z != null) rec.Zones.Add(z);
            if (withFarmPlan)
            {
                rec.Farm = new BasePlanFarm { Unix = 101, Total = 12 };
                rec.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 12 });
            }
            return rec;
        }

        var planSet = new AIBasePlanSet();
        planSet.Put(MakeMainRec(farmZone, withFarmPlan: true));
        FarmPlotScene.AIFarmPlotBook.Reset(planSet);
        FarmPlotScene.AIBase.Bases.Add(new FarmPlotScene.AIBase.WorldBase { id = "main", main = true, x = 0, y = 0 });
        FarmPlotScene.AIBase.Bases.Add(new FarmPlotScene.AIBase.WorldBase { id = "out1", main = false, x = 50, y = 0 });

        var shareBases = new List<ShareBase>
        {
            new ShareBase("main", true, 0, 0),
            new ShareBase("out1", false, 50, 0),
        };
        bool rawCheck = AIShareBases.IndexAt(shareBases, tileNote.x, tileNote.y, 20f) == -1
            && AIShareBases.IndexAt(shareBases, tileAdopt.x, tileAdopt.y, 20f) == -1
            && AIShareBases.IndexAt(shareBases, tileOverlap.x, tileOverlap.y, 20f) == 1
            && FarmPlotScene.AIFarmPlotBook.BaseAt(tileNote) == 0
            && FarmPlotScene.AIFarmPlotBook.BaseAt(tileAdopt) == 0
            && FarmPlotScene.AIFarmPlotBook.BaseAt(tileOverlap) == 0
            && FarmPlotScene.AIFarmPlotBook.BaseAt(tileExcluded) == -1
            && FarmPlotScene.AIFarmPlotBook.BaseAt(tileOutpost) == 1;

        // Distinct unregistered tiles registered through REAL production AIFarmPlotBook.Note and AIFarmPlotBook.Adopt
        bool noteOk = FarmPlotScene.AIFarmPlotBook.Note(tileNote, "dig") && FarmPlotScene.AIFarmPlotBook.Has(tileNote);
        bool noteExcludedRejected = !FarmPlotScene.AIFarmPlotBook.Note(tileExcluded, "dig") && !FarmPlotScene.AIFarmPlotBook.Has(tileExcluded);

        FarmPlotScene.AIFarm.DugTiles.Add(tileNote);      // already in book
        FarmPlotScene.AIFarm.DugTiles.Add(tileAdopt);     // unregistered, outside base radius, in main usable farm zone
        FarmPlotScene.AIFarm.DugTiles.Add(tileOverlap);   // unregistered, inside outpost radius AND main usable farm zone
        FarmPlotScene.AIFarm.DugTiles.Add(tileExcluded);  // unregistered, in Rects but excluded by Inside
        int looksBeforeAdopt = FarmPlotScene.AIBasePlan.LookNowCalls;
        FarmPlotScene.AIFarmPlotBook.Adopt(new FarmPlotScene.World(), new FarmPlotScene.Entity(), new FarmPlotScene.AITileReader(), float3.zero, new FarmPlotScene.AIViewRect { X0 = 23, Y0 = 0, X1 = 36, Y1 = 1 });
        int looksDuringAdopt = FarmPlotScene.AIBasePlan.LookNowCalls - looksBeforeAdopt;
        bool adoptOk = looksDuringAdopt == 1
            && FarmPlotScene.AIFarmPlotBook.Count == 3
            && FarmPlotScene.AIFarmPlotBook.Has(tileNote)
            && FarmPlotScene.AIFarmPlotBook.Has(tileAdopt)
            && FarmPlotScene.AIFarmPlotBook.Has(tileOverlap)
            && !FarmPlotScene.AIFarmPlotBook.Has(tileExcluded);

        // Two members (one in main base, one on overlapped tile): Field, planNow (FarmPlanAt), and Spots all resolve identically to main base
        var server = new FarmPlotScene.World();
        var player = new FarmPlotScene.Entity();
        var fieldA = FarmPlotScene.AIFarmPlotBook.Field(memberInMain, out var pickMemberA);
        var fieldB = FarmPlotScene.AIFarmPlotBook.Field(tileOverlap, out var pickMemberB);
        var fieldOut = FarmPlotScene.AIFarmPlotBook.Field(tileOutpost, out var pickOutpost);

        FarmPlotScene.AIBasePlan.ClearCache();
        var planNowA = FarmPlotScene.AIBasePlan.FarmPlanAt(server, player, memberInMain);
        FarmPlotScene.AIBasePlan.ClearCache();
        var planNowB = FarmPlotScene.AIBasePlan.FarmPlanAt(server, player, tileOverlap);
        FarmPlotScene.AIBasePlan.ClearCache();
        var planNowOut = FarmPlotScene.AIBasePlan.FarmPlanAt(server, player, tileOutpost);

        var spotsA = FarmPlotScene.AIFarmPlotBook.Spots(server, player, memberInMain);
        var spotsB = FarmPlotScene.AIFarmPlotBook.Spots(server, player, tileOverlap);
        var spotsOut = FarmPlotScene.AIFarmPlotBook.Spots(server, player, tileOutpost);

        FarmPlotScene.AIFarm.AreaMap["tile:34,0"] = new List<int2> { tileOverlap };
        bool overlapInRoom = FarmPlotScene.AIFarmPlotBook.OutsideFarmRoom("tile:34,0", "hoe") == null;

        bool spotsMatch = spotsA(tileNote) && spotsB(tileNote)
            && spotsA(tileAdopt) && spotsB(tileAdopt)
            && spotsA(tileOverlap) && spotsB(tileOverlap)
            && !spotsA(tileExcluded) && !spotsB(tileExcluded)
            && !spotsA(tileOutpost) && !spotsB(tileOutpost)
            && !spotsOut(tileOverlap) && spotsOut(tileOutpost);
        bool planNowMatch = planNowA != null && planNowB != null && planNowOut == null
            && ReferenceEquals(planNowA.Farm, planNowB.Farm)
            && planNowA.Tiles.Count == planNowB.Tiles.Count && planNowA.Tiles.Count > 0
            && planNowA.InZone(tileOverlap.x, tileOverlap.y) && planNowB.InZone(tileOverlap.x, tileOverlap.y);
        bool twoMembersSame = pickMemberA.Index == 0 && pickMemberB.Index == 0 && pickOutpost.Index == 1
            && fieldA.Count == 3 && fieldB.Count == 3
            && fieldA.Contains(tileNote) && fieldA.Contains(tileAdopt) && fieldA.Contains(tileOverlap)
            && fieldB.Contains(tileNote) && fieldB.Contains(tileAdopt) && fieldB.Contains(tileOverlap)
            && !fieldOut.Contains(tileOverlap) && overlapInRoom && planNowMatch && spotsMatch;

        // First farm not ready (open first-farm dig job): hoe/plant refused while inBase==true, water/harvest allowed on noted plot and refused on unnoted tile, fill unchecked
        var notReadySet = new AIBasePlanSet();
        var notReadyRec = MakeMainRec(farmZone, withFarmPlan: false);
        notReadyRec.Signals.Add(new BasePlanSignal { Key = SignalNow.FirstFarmKey, Wait = "dig1" });
        notReadyRec.Digs.Add(new BasePlanDig { Id = "dig1", State = BasePlanDig.Planned });
        notReadySet.Put(notReadyRec);
        FarmPlotScene.AIBasePlan._set = notReadySet;
        FarmPlotScene.AIBasePlan.ClearCache();
        var unnotedInZone = new int2(28, 0);
        FarmPlotScene.AIFarm.AreaMap["tile:24,0"] = new List<int2> { tileNote };
        FarmPlotScene.AIFarm.AreaMap["tile:28,0"] = new List<int2> { unnotedInZone };
        bool firstFarmModes = FarmPlotScene.AIFarmPlotBook.BaseAt(tileNote) == 0 && FarmPlotScene.AIFarmPlotBook.BaseAt(unnotedInZone) == 0
            && FarmPlotScene.AIFarmPlotBook.OutsideFarmRoom("tile:24,0", "hoe") != null
            && FarmPlotScene.AIFarmPlotBook.OutsideFarmRoom("tile:24,0", "plant") != null
            && FarmPlotScene.AIFarmPlotBook.OutsideFarmRoom("tile:24,0", "water") == null
            && FarmPlotScene.AIFarmPlotBook.OutsideFarmRoom("tile:28,0", "water") != null
            && FarmPlotScene.AIFarmPlotBook.OutsideFarmRoom("tile:24,0", "harvest") == null
            && FarmPlotScene.AIFarmPlotBook.OutsideFarmRoom("tile:24,0", "fill") == null;

        // Persistence across zone shrink / baseplan.off -> reload -> re-include: file rows and Has preserved, Field excludes then restores
        string saved = FarmPlotScene.AIFarmPlotBook._book.Write();
        var readRes = AIFarmPlots.TryRead(saved, out var reloaded);
        FarmPlotScene.AIFarmPlotBook._book = reloaded;
        FarmPlotScene.AIBasePlan.On = false;
        var fieldOff = FarmPlotScene.AIFarmPlotBook.Field(memberInMain);
        FarmPlotScene.AIBasePlan.On = true;
        var shrunkZone = new BasePlanZone { Id = "farm1", Kind = "farm" };
        shrunkZone.Rects.Add((24, 0, 24, 0));   // shrunk to keep tileNote only; tileAdopt excluded
        var shrunkSet = new AIBasePlanSet();
        shrunkSet.Put(MakeMainRec(shrunkZone, withFarmPlan: true));
        FarmPlotScene.AIBasePlan._set = shrunkSet;
        var fieldShrunk = FarmPlotScene.AIFarmPlotBook.Field(memberInMain);
        FarmPlotScene.AIBasePlan._set = planSet;
        var fieldRestored = FarmPlotScene.AIFarmPlotBook.Field(memberInMain);
        bool persistenceOk = readRes == AIBasePlanSet.ReadResult.Ok
            && FarmPlotScene.AIFarmPlotBook.Has(tileNote) && FarmPlotScene.AIFarmPlotBook.Has(tileAdopt) && FarmPlotScene.AIFarmPlotBook.Has(tileOverlap)
            && !fieldOff.Contains(tileNote) && !fieldOff.Contains(tileAdopt)
            && fieldShrunk.Contains(tileNote) && !fieldShrunk.Contains(tileAdopt)
            && fieldRestored.Contains(tileNote) && fieldRestored.Contains(tileAdopt) && fieldRestored.Contains(tileOverlap);

        Program.Check(rawCheck && noteOk && noteExcludedRejected && adoptOk && twoMembersSame && firstFarmModes && persistenceOk,
            $"FPL17. shared farm ledger production paths: raw/overlap={rawCheck}, note={noteOk}, excluded={noteExcludedRejected}, adopt={adoptOk} (looks={looksDuringAdopt}), twoMembers={twoMembersSame} (planNow={planNowMatch}, spots={spotsMatch}), firstFarmModes={firstFarmModes}, shrinkOffReload={persistenceOk}");
    }

    static void AdoptRuleTests()
    {
        bool ruleOk = AIFarmAdoptRule.ShouldAdopt(inBase: true, blockedByCoreOrObject: false, inFarmZone: true, hasCrop: false, isWatered: false, hostHoed: false)
            && AIFarmAdoptRule.ShouldAdopt(inBase: true, blockedByCoreOrObject: false, inFarmZone: false, hasCrop: true, isWatered: false, hostHoed: false)
            && AIFarmAdoptRule.ShouldAdopt(inBase: true, blockedByCoreOrObject: false, inFarmZone: false, hasCrop: false, isWatered: true, hostHoed: false)
            && AIFarmAdoptRule.ShouldAdopt(inBase: true, blockedByCoreOrObject: false, inFarmZone: false, hasCrop: false, isWatered: false, hostHoed: true)
            && !AIFarmAdoptRule.ShouldAdopt(inBase: true, blockedByCoreOrObject: false, inFarmZone: false, hasCrop: false, isWatered: false, hostHoed: false)
            && !AIFarmAdoptRule.ShouldAdopt(inBase: true, blockedByCoreOrObject: true, inFarmZone: true, hasCrop: true, isWatered: true, hostHoed: true)
            && !AIFarmAdoptRule.ShouldAdopt(inBase: false, blockedByCoreOrObject: false, inFarmZone: true, hasCrop: true, isWatered: true, hostHoed: true);

        var farmZone = new BasePlanZone { Id = "farm1", Kind = "farm" };
        farmZone.Rects.Add((10, 0, 12, 0));
        var rec = new BasePlanRecord { BaseId = "main", BaseX = 0, BaseY = 0, Unix = 100 };
        rec.Zones.Add(farmZone);
        var planSet = new AIBasePlanSet();
        planSet.Put(rec);
        FarmPlotScene.AIFarmPlotBook.Reset(planSet);
        FarmPlotScene.AIBase.Bases.Add(new FarmPlotScene.AIBase.WorldBase { id = "main", main = true, x = 0, y = 0 });

        var bruteSlam = new int2(3, 3);
        var coreTile = new int2(0, 0);
        var objInZone = new int2(11, 0);
        var zoneTile = new int2(10, 0);
        var cropOut = new int2(4, 3);
        var wateredOut = new int2(5, 3);
        FarmPlotScene.AIFarm.DugTiles.Add(bruteSlam);
        FarmPlotScene.AIFarm.DugTiles.Add(coreTile);
        FarmPlotScene.AIFarm.DugTiles.Add(objInZone);
        FarmPlotScene.AIFarm.DugTiles.Add(zoneTile);
        FarmPlotScene.AIFarm.DugTiles.Add(cropOut);
        FarmPlotScene.AIFarm.DugTiles.Add(wateredOut);
        FarmPlotScene.AIObjects.OccupiedTiles.Add(objInZone);
        FarmPlotScene.AIObjects.OccupiedTiles.Add(cropOut); // crops are PlaceablePrefab in OccupiedInView
        FarmPlotScene.AIFarm.CropTiles[cropOut] = new FarmPlotScene.AIFarm.Crop { left = 30f };
        FarmPlotScene.AIFarm.WateredTiles.Add(coreTile); // core tile has allow-condition so only core blocking rejects it
        FarmPlotScene.AIFarm.WateredTiles.Add(wateredOut);

        // Occupancy read failure must defer adoption rather than treating occupied tiles as empty
        FarmPlotScene.AIObjects.ThrowOnRead = true;
        FarmPlotScene.AIFarmPlotBook.Adopt(new FarmPlotScene.World(), new FarmPlotScene.Entity(), new FarmPlotScene.AITileReader(), float3.zero, new FarmPlotScene.AIViewRect { X0 = 0, Y0 = 0, X1 = 12, Y1 = 4 });
        bool failDeferOk = FarmPlotScene.AIFarmPlotBook.Count == 0;
        FarmPlotScene.AIObjects.ThrowOnRead = false;

        FarmPlotScene.AIFarmPlotBook.Adopt(new FarmPlotScene.World(), new FarmPlotScene.Entity(), new FarmPlotScene.AITileReader(), float3.zero, new FarmPlotScene.AIViewRect { X0 = 0, Y0 = 0, X1 = 12, Y1 = 4 });
        bool sceneOk = !FarmPlotScene.AIFarmPlotBook.Has(bruteSlam)
            && !FarmPlotScene.AIFarmPlotBook.Has(coreTile)
            && !FarmPlotScene.AIFarmPlotBook.Has(objInZone)
            && FarmPlotScene.AIFarmPlotBook.Has(zoneTile)
            && FarmPlotScene.AIFarmPlotBook.Has(cropOut)
            && FarmPlotScene.AIFarmPlotBook.Has(wateredOut);
        Program.Check(ruleOk && failDeferOk && sceneOk,
            $"FPL19. AIFarmAdoptRule and Adopt scene: hostHoed/hasCrop/isWatered/inFarmZone adopted; combat-damaged bare dry tile, core (even watered), occupied object, and occupancy read errors rejected (rule={ruleOk}, defer={failDeferOk}, scene={sceneOk})");
    }

    // the last look at each plot: counted for the plots out of view, kept out of the file, written by Adopt for every member
    static void LastSeenTests()
    {
        var b = new AIFarmPlots();
        int2 T(int x) => new int2(x, 0);
        for (int x = 0; x <= 8; x++) b.Note(T(x), 1);
        string before = b.Write();
        b.See(T(0), false, true, false, true, 10f, 100f);    // in view when counted
        b.See(T(1), false, false, false, false, 0f, 90f);    // empty, the oldest look
        b.See(T(2), false, true, false, true, 30f, 100f);    // ripe at 130: due
        b.See(T(3), false, true, false, true, 80f, 100f);    // ripe at 180
        b.See(T(4), false, true, false, true, 60f, 100f);    // ripe at 160: the next
        b.See(T(5), false, true, false, false, -1f, 100f);   // dry
        b.See(T(6), false, true, true, false, 0f, 100f);     // ripe when seen
        b.See(T(7), false, false, false, true, 0f, 50f);
        b.See(T(7), true, false, false, true, 0f, 100f);     // a big root now: no look; T(8) never looked at
        var l = b.LastSeen(b.Tiles, t => t.x == 0, 140f);
        bool counted = l != null && l.Plots == 6 && l.AgoSeconds == 50 && l.Empty == 1 && l.Growing == 3 && l.Dry == 1 && l.Ripe == 1 && l.Due == 1 && l.NextRipeSeconds == 20;
        bool none = b.LastSeen(b.Tiles, _ => true, 140f) == null && b.LastSeen(new[] { T(7), T(8) }, _ => false, 140f) == null;
        AIFarmPlots.TryRead("{\"v\":1,\"plots\":[[1,0,1]]}", out var file);
        file.Merge(b);
        var m = file.LastSeen(file.Tiles, t => t.x == 0, 140f);
        bool merged = m != null && m.Plots == 6 && m.Empty == 1 && m.NextRipeSeconds == 20;
        Program.Check(counted && none && merged && b.Write() == before,
            $"FPL20. the last looks: plots in view, never looked at or under a big root left out, a ripe time passed is due, the next one from now (counted={counted}, none={none}); a merge keeps them ({merged}); the file has none of them");

        var c = new AIFarmPlots(); c.Note(T(0), 1);
        FarmLastSeen Now() => c.LastSeen(c.Tiles, _ => false, 110f);
        c.See(T(0), false, true, false, true, 60f, 100f);
        c.See(T(0), false, true, false, true, 90f, 104f);    // the same look 4 s later: not written
        bool held = Now().NextRipeSeconds == 50 && Now().AgoSeconds == 10;
        c.See(T(0), false, true, true, false, 0f, 104f);     // changed: written at once
        bool changed = Now().Ripe == 1 && Now().AgoSeconds == 6;
        c.See(T(0), false, true, true, false, 0f, 109f);     // the same look 5 s later: written
        bool later = Now().AgoSeconds == 1;
        c.ForgetLooks();
        Program.Check(held && changed && later && Now() == null && c.Count == 1,
            $"FPL20b. the same look within 5 s is not written (held={held}), a changed one at once ({changed}), the same one after it ({later}); the looks dropped leave the plots");

        FarmPlotScene.AIFarmPlotBook.Reset();
        FarmPlotScene.AIBase.Bases.Add(new FarmPlotScene.AIBase.WorldBase { id = "main", main = true, x = 0, y = 0 });
        foreach (int x in new[] { 1, 2, 3 }) { FarmPlotScene.AIFarm.DugTiles.Add(T(x)); FarmPlotScene.AIFarm.WateredTiles.Add(T(x)); }
        FarmPlotScene.AIFarm.CropTiles[T(1)] = new FarmPlotScene.AIFarm.Crop { left = 30f };
        FarmPlotScene.AIFarmRoots.RootTiles.Add(T(3));
        void Look() => FarmPlotScene.AIFarmPlotBook.Adopt(new FarmPlotScene.World(), new FarmPlotScene.Entity(), new FarmPlotScene.AITileReader(), float3.zero, new FarmPlotScene.AIViewRect { X0 = 1, Y0 = 0, X1 = 3, Y1 = 0 });
        Look();
        var book = FarmPlotScene.AIFarmPlotBook._book;
        var first = book.LastSeen(book.Tiles, _ => false, 110f);
        FarmPlotScene.AIFarm.CropTiles[T(1)] = new FarmPlotScene.AIFarm.Crop { ripe = true };
        FarmPlotScene.Time.realtimeSinceStartup = 135f;
        Look();   // a ledger plot already there is looked at again
        var again = book.LastSeen(book.Tiles, _ => false, 140f);
        FarmPlotScene.Time.realtimeSinceStartup = 100f;
        Program.Check(book.Count == 3 && first != null && first.Plots == 2 && first.Empty == 1 && first.Growing == 1 && first.NextRipeSeconds == 20 && first.AgoSeconds == 10
            && again != null && again.Plots == 2 && again.Ripe == 1 && again.Growing == 0 && again.AgoSeconds == 5,
            "FPL21. Adopt notes the look of each ledger plot in view, a new one and one already there; a plot under a big root has none");
    }

    // the game side's wiring (source text): the end check's 'checked' for a farm goal with no mode, no field outside the bases (not noted,
    // kept out of the field, an answer there refused), new plots from the base's farm room by its design, the walk to the base, the farm room told
    static void Wired()
    {
        string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
        string farm = Src("AIFarm.cs"), book = Src("AIFarmPlotBook.cs"), plan = Src("AIBasePlan.Farm.cs"), planner = Src("AIPlanner.cs");
        string script = Src("AIBrain.FarmScript.cs");
        bool modeless = script.Contains("if (mode != \"fill\" && mode != \"hoe\")\n            {\n                AIFarm.UncheckedPlotsReadOnly(server, o.pos, request, snap, out var inViewToNote, out var farUnchecked);")
            && script.Contains("curKey, FarmRole.UncheckedPlotWalk, designated, ref searchBudget, box,")
            && farm.Contains("if (request == null || snap == null || request.Mode == \"hoe\" || request.Mode == \"fill\") return;")
            && farm.Contains("if (s.plots == 0 || !FieldSeen(s)) { fact = FarmGoalDoneFact.NotDone(FarmNotDoneReason.FieldUnseen); return false; }");
        var goalCheck = RoslynRules.FindMethod(RoslynRules.Parse("AIPlanner.cs"), "CheckGoal");
        var farmCheck = goalCheck.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Single(call => RoslynRules.MatchesCall(call, "AIFarm.CanFarm"));
        var farmBranch = farmCheck.Ancestors().OfType<BlockSyntax>().First();
        bool host = book.Contains("if (BaseAt(t) < 0) { AIPlayerSpikeMod.Log(") && !book.Contains("PruneOutside") && !book.Contains("_book.Forget(")
            && book.Contains("bool refused = AIFarmScope.NoneInRoom(tiles, baseAt, zones != null ? main : -1, t => zones != null && AIFarmScope.InRects(zones, t), isPlot);")
            && book.Contains("if (!refused) return null;")
            && book.Contains("var zones = main >= 0 ? AIBasePlan.FarmZonesOfMain() : null;") && plan.Contains("public static List<(int x1, int y1, int x2, int y2)> FarmZonesOfMain()")
            && WhereChecked(planner) && !farm.Contains("OutsideFarmRoom(")
            && RoslynRules.HasCall(farmBranch, "AIStepRefusal.AddItems") && book.Contains("var check = AIFarmScope.WhereCheckOf(mode);") && !book.Contains("HostField") && !farm.Contains("hostField");
        bool zoneSeen = farm.Contains("var f = s.plan != null && s.planNow != null ? AIFarmScope.Within(s.field, t => s.planNow.InZone(t.x, t.y)) : s.field;");
        bool spots = book.Contains("var room = main ? AIBasePlan.FarmRoomOfMain(server, player) : null;") && book.Contains("if (room != null && baseAt(me) < 0) room = (x, y) => false;")
            && book.Contains("return t => room != null ? room(t.x, t.y) : baseAt(t) == pick.Index;")
            && plan.Contains("public static Func<int, int, bool> FarmRoomOfMain(World server, Entity player)")
            && plan.Contains("var rects = ZonesOfMain(out var l);") && plan.Contains("public static List<(int x1, int y1, int x2, int y2)> FarmZonesOfMain() => ZonesOfMain(out _);")
            && farm.Contains("var spots = AIFarmPlotBook.Spots(server, player, b);") && farm.Contains("AIFarmPlotBook.Spots(w, p, AIBody.TileOf(AIBody.Pos(w, p)))");
        bool walk = book.Contains("if (s == null || s.plan != null || s.zoneOnly != null || !Away(s)) return false;")
            && script.Contains("AIFarmPlotBook.BaseToWalk(snap, out int2 home)");
        bool room = RoslynRules.HasCall(RoslynRules.FindMethod(RoslynRules.Parse("AIFarm.cs"), "EmptyFacts"), "AIFarmPlotBook.RoomFact");
        Program.Check(modeless && host && zoneSeen && spots && walk && room,
            $"FPL15. wired: a farm goal with no mode reads the field's unchecked plots and walks to them (the farm script's UncheckedPlotsReadOnly and UncheckedPlotWalk) {modeless}; no field outside the bases (not noted, kept out of the field, the answer's where there refused) {host}; the plan's field seen by its zones' tiles {zoneSeen}; new plots and the hoe's side tiles come from the base's farm room (plan, zones, else the base; from outside a designed main base none: the walk in) {spots}; the walk to the base from outside, plots or none, not with the plan {walk}; a hoe step with nothing to till is told the farm room {room}");

        // Single MakeBaseAt helper in AIFarmPlotBook.cs wired across all 4 entry points (BaseAt, Adopt, Pick, OutsideFarmRoom)
        // to AIBasePlan.MainFarmZonePred() and AIFarmScope.BaseAtWithFarm
        string Slice(string src, string start, string end)
        {
            int i = src.IndexOf(start, StringComparison.Ordinal); if (i < 0) return "";
            int j = end == null ? src.Length : src.IndexOf(end, i + start.Length, StringComparison.Ordinal);
            return j > i ? src.Substring(i, j - i) : src.Substring(i);
        }
        string makeHelper = Slice(book, "private static Func<int2, int> MakeBaseAt(", "public static int BaseAt(");
        string baseAtBody = Slice(book, "public static int BaseAt(", "public static AIFarmScope.Pick Pick(");
        string adoptBody = Slice(book, "public static void Adopt(", "public static bool FieldCrop(");
        string pickBody = Slice(book, "public static AIFarmScope.Pick Pick(", "public static List<int2> Field(");
        string outsideBody = Slice(book, "public static string OutsideFarmRoom(", "public static Func<int2, bool> Spots(");
        string sharedHelper = Slice(plan, "internal static BasePlanRecord ActiveMainRecord(", "static BasePlanRecord FarmRecAt(");
        string recAtBody = Slice(plan, "static BasePlanRecord FarmRecAt(", "internal static bool InBaseOrFarm(");
        string inBaseBody = Slice(plan, "internal static bool InBaseOrFarm(", "public static Func<Unity.Mathematics.int2, bool> MainFarmZonePred()");
        string predBody = Slice(plan, "public static Func<Unity.Mathematics.int2, bool> MainFarmZonePred()", "static IEnumerable<");
        bool bookWired = makeHelper.Contains("AIBasePlan.MainFarmZonePred()")
            && makeHelper.Contains("AIFarmScope.BaseAtWithFarm(")
            && makeHelper.Contains("inMainFarm != null && inMainFarm(t)")
            && baseAtBody.Contains("MakeBaseAt(")
            && adoptBody.Contains("MakeBaseAt(")
            && adoptBody.IndexOf("MakeBaseAt(", StringComparison.Ordinal) < adoptBody.IndexOf("for (int x = view.X0", StringComparison.Ordinal)
            && !adoptBody.Contains("AIShareBases.IndexAt(")
            && pickBody.Contains("MakeBaseAt(")
            && !pickBody.Contains("AIShareBases.IndexAt(")
            && outsideBody.Contains("MakeBaseAt(")
            && !outsideBody.Contains("AIShareBases.IndexAt(");
        bool predWired = sharedHelper.Contains("if (!On || _world == null || !CurrentWorldLoaded) return null;")
            && sharedHelper.Contains("rec == null || !rec.AtPoint(l.X, l.Y)")
            && sharedHelper.Contains("z.Kind == \"farm\"")
            && sharedHelper.Contains("ContainsUsable(t.x, t.y)")
            && recAtBody.Contains("ActiveMainRecord(out l)") && recAtBody.Contains("InBaseOrFarm(rec, meTile)")
            && inBaseBody.Contains("InUsableFarmZone(rec.Zones, t)")
            && predBody.Contains("ActiveMainRecord(out _)") && predBody.Contains("IsFarmZone(") && predBody.Contains("InUsableFarmZone(farmZones, t)");
        Program.Check(bookWired && predWired,
            $"FPL18. wired: AIFarmPlotBook.MakeBaseAt unifies BaseAt, Adopt (created once outside the loop), Pick, and OutsideFarmRoom through AIBasePlan's unified ActiveMainRecord/InUsableFarmZone helpers (book={bookWired}, pred={predWired})");
    }
}
