using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using global::Unity.Mathematics;

// Unit and wiring checks for tilemap vs pseudo-tile placement detection, walkable pseudo-tile passability,
// dynamic shared base facility classification, electrical adjacent slot ordering, and duplicate prevention.
public static class PlaceWireFacilityTests
{
    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");
    static void Check(bool ok, string what) => Program.Check(ok, what);

    public static void Run()
    {
        TilemapPlacedRules();
        HoldsPseudoTileScene();
        FacilityRules();
        ElectricalNearSlotOrdering();
        ElectricalNearProbeAndOptionsSync();
        PowerFacilityShareAndIntent();
        Wiring();
    }

    static void TilemapPlacedRules()
    {
        // No tileType -> never tilemap placed regardless of prefab/flags.
        for (int p = 0; p < 2; p++)
            for (int t = 0; t < 2; t++)
                for (int ps = 0; ps < 2; ps++)
                    Check(!AIPlaces.IsTilemapPlaced(false, p == 1, t == 1, ps == 1),
                        $"PWF tilemap no tileType (prefab={p}, tileCd={t}, pseudo={ps}) -> false");

        // Prefab present: TileCD decides (PlaceObjectSlot rule).
        Check(AIPlaces.IsTilemapPlaced(true, true, true, false), "PWF tilemap prefab with TileCD (normal tile) -> true");
        Check(AIPlaces.IsTilemapPlaced(true, true, true, true), "PWF tilemap prefab with TileCD overrides pseudo flag -> true");
        Check(!AIPlaces.IsTilemapPlaced(true, true, false, true), "PWF tilemap prefab without TileCD (pseudo-tile wire) -> false");
        Check(!AIPlaces.IsTilemapPlaced(true, true, false, false), "PWF tilemap prefab without TileCD -> false");

        // No prefab fallback: !isPseudoTileType decides.
        Check(AIPlaces.IsTilemapPlaced(true, false, false, false), "PWF tilemap fallback without prefab (normal tile) -> true");
        Check(!AIPlaces.IsTilemapPlaced(true, false, false, true), "PWF tilemap fallback without prefab (pseudo-tile) -> false");
        Check(AIPlaces.IsTilemapPlaced(true, false, true, false), "PWF tilemap fallback ignores hasTileCd when prefab missing (normal) -> true");
        Check(!AIPlaces.IsTilemapPlaced(true, false, true, true), "PWF tilemap fallback ignores hasTileCd when prefab missing (pseudo) -> false");
    }

    static void HoldsPseudoTileScene()
    {
        PlacePlanScene.SceneReset.All();
        var w = new PlacePlanScene.World();
        var tr = new PlacePlanScene.AITileReader(w);
        var tile = new int2(3, 4);

        // Pseudo-tile item: ObjectInfo has a non-none tileType, but IsTilemapItem is false -> entity path only.
        PlacePlanScene.PugDatabase.Infos[PlacePlanScene.ObjectID.Torch] = new PlacePlanScene.ObjectInfo { tileType = PlacePlanScene.TileType.floor };
        PlacePlanScene.AIPlaceSpot.IsTilemapItemFn = id => id != PlacePlanScene.ObjectID.Torch;
        PlacePlanScene.AITileReader.TileLayers[tile] = new List<PlacePlanScene.TileCD> { new PlacePlanScene.TileCD { tileType = PlacePlanScene.TileType.floor } };

        bool withoutEntity = PlacePlanScene.AIPlaceGoal.RunHolds(w, tr, PlacePlanScene.ObjectID.Torch, tile);
        PlacePlanScene.AIPlaceSpot.EntitiesOn.Add((PlacePlanScene.ObjectID.Torch, tile));
        bool withEntity = PlacePlanScene.AIPlaceGoal.RunHolds(w, tr, PlacePlanScene.ObjectID.Torch, tile);

        // Regular tilemap item uses tile layers.
        PlacePlanScene.PugDatabase.Infos[PlacePlanScene.ObjectID.Wood] = new PlacePlanScene.ObjectInfo { tileType = PlacePlanScene.TileType.floor };
        bool tilemapHeld = PlacePlanScene.AIPlaceGoal.RunHolds(w, tr, PlacePlanScene.ObjectID.Wood, tile);

        Check(!withoutEntity && withEntity && tilemapHeld,
            $"PWF Holds scene: pseudo-tile uses EntityOn (without={withoutEntity}, with={withEntity}) while real tilemap item uses TileLayers ({tilemapHeld})");
        PlacePlanScene.SceneReset.All();
    }

    static void FacilityRules()
    {
        // Power sources: ElectricityGenerator / UndergroundElectricityGenerator vs levers / stick / non-placeable doors.
        Check(AIFacilityRules.IsPowerSource(true, true, 25, false), "PWF IsPowerSource: placeable generator (sourceEnergy=25, !lever) -> true");
        Check(!AIFacilityRules.IsPowerSource(true, true, 13, true), "PWF IsPowerSource: Lever (isLever=true) -> false");
        Check(!AIFacilityRules.IsPowerSource(true, true, 1, false), "PWF IsPowerSource: ElectricityStick (sourceEnergy=1) -> false");
        Check(!AIFacilityRules.IsPowerSource(false, true, 20, false), "PWF IsPowerSource: NonObtainable door (!isPlaceable) -> false");
        Check(!AIFacilityRules.IsPowerSource(true, false, 25, false), "PWF IsPowerSource: no ElectricityCD -> false");

        // Maintenance facilities: SalvageAndRepairStation / UpgradeForge (Simple + 0 recipes).
        Check(AIFacilityRules.IsMaintenance(true, true, AIFacilityRules.CraftingTypeSimple, 0), "PWF IsMaintenance: placeable Simple crafting with 0 recipes -> true");
        Check(!AIFacilityRules.IsMaintenance(true, true, AIFacilityRules.CraftingTypeSimple, 5), "PWF IsMaintenance: workbench with recipes -> false");
        Check(!AIFacilityRules.IsMaintenance(true, true, 1, 0), "PWF IsMaintenance: non-Simple craftingType -> false");
        Check(!AIFacilityRules.IsMaintenance(false, true, AIFacilityRules.CraftingTypeSimple, 0), "PWF IsMaintenance: non-placeable -> false");
        Check(!AIFacilityRules.IsMaintenance(true, false, AIFacilityRules.CraftingTypeSimple, 0), "PWF IsMaintenance: no CraftingCD -> false");

        // Shared base facility union.
        Check(AIFacilityRules.IsSharedBaseFacility(true, false, false), "PWF IsSharedBaseFacility: craft station -> true");
        Check(AIFacilityRules.IsSharedBaseFacility(false, true, false), "PWF IsSharedBaseFacility: maintenance -> true");
        Check(AIFacilityRules.IsSharedBaseFacility(false, false, true), "PWF IsSharedBaseFacility: power source -> true");
        Check(!AIFacilityRules.IsSharedBaseFacility(false, false, false), "PWF IsSharedBaseFacility: none -> false");

        // RowKindFor: generators -> power_src, electrical consumers -> power_use, non-electrical process -> smelt.
        Check(AIFacilityRules.RowKindFor(true, false, false, false, false, false) == "chest", "PWF RowKindFor: chest -> chest");
        Check(AIFacilityRules.RowKindFor(false, true, false, false, false, false) == "cook", "PWF RowKindFor: cooking pot -> cook");
        Check(AIFacilityRules.RowKindFor(false, false, true, false, false, false) == "power_src", "PWF RowKindFor: ElectricityGenerator -> power_src");
        Check(AIFacilityRules.RowKindFor(false, false, false, true, true, false) == "power_use", "PWF RowKindFor: TableSaw / EggIncubator (process + elec) -> power_use");
        Check(AIFacilityRules.RowKindFor(false, false, false, true, false, false) == "smelt", "PWF RowKindFor: Furnace (process, non-elec) -> smelt");
        Check(AIFacilityRules.RowKindFor(false, false, false, false, false, true) == "make", "PWF RowKindFor: workbench/anvil/repair -> make");
        Check(AIFacilityRules.RowKindFor(false, false, false, false, false, false) == "station", "PWF RowKindFor: other -> station");

        // NearElectricalAnchor
        Check(AIFacilityRules.NearElectricalAnchor(true, false) && AIFacilityRules.NearElectricalAnchor(false, true) && !AIFacilityRules.NearElectricalAnchor(false, false),
            "PWF NearElectricalAnchor: power source or electricity consumer only");
    }

    static void ElectricalNearSlotOrdering()
    {
        var slots = new List<BasePlanSlot>
        {
            new BasePlanSlot { Id = "s1", Zone = "craft", Item = "station", Use = "station", X = 0, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "s2", Zone = "craft", Item = "station", Use = "station", X = 9, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "s3", Zone = "craft", Item = "station", Use = "station", X = 10, Y = 0, W = 1, H = 1, State = BasePlanSlot.Placed, Seen = "ElectricityGenerator" },
        };
        Func<string, bool> isElec = n => n == "ElectricityGenerator" || n == "TableSaw";
        var near = AIFacilityRules.ElectricalNearSlots(slots, isElec);
        var ordered = AIBasePlanSlots.Ordered(slots, "TableSaw", 1, 1, "Alice", 1000, null, use: "station", near: near);
        Check(near.Count == 1 && near[0] == (10, 0) && ordered.Count == 2 && ordered[0].Id == "s2",
            $"PWF electrical near (Placed generator): TableSaw picks adjacent s2 (9,0) over farther s1 (0,0) -> got {(ordered.Count > 0 ? ordered[0].Id : "none")}");

        // Removed generator (State=Free even with By=="seen") must NOT stay an electrical anchor; Placed slot with By=="seen" IS an anchor.
        var removedSlots = new List<BasePlanSlot>
        {
            new BasePlanSlot { Id = "o1", Zone = "craft", Item = "station", Use = "", X = -8, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "o2", Zone = "craft", Item = "station", Use = "", X = 5, Y = 1, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "o3", Zone = "craft", Item = "TableSaw", Use = "", X = 5, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free, By = "seen" },
        };
        var nearRemoved = AIFacilityRules.ElectricalNearSlots(removedSlots, isElec);
        removedSlots[2].State = BasePlanSlot.Placed;
        var nearPlaced = AIFacilityRules.ElectricalNearSlots(removedSlots, isElec);
        var orderedGen = AIBasePlanSlots.Ordered(removedSlots, "ElectricityGenerator", 1, 1, "Alice", 1000, null, use: "station", near: nearPlaced);
        Check(nearRemoved.Count == 0 && nearPlaced.Count == 1 && nearPlaced[0] == (5, 0) && orderedGen.Count == 2 && orderedGen[0].Id == "o2",
            $"PWF electrical near (State=Placed only): Free By==seen excluded (count={nearRemoved.Count}), Placed By==seen included -> generator picks adjacent o2 (5,1) -> got {(orderedGen.Count > 0 ? orderedGen[0].Id : "none")}");
    }

    static void ElectricalNearProbeAndOptionsSync()
    {
        PlacePlanScene.SceneReset.All();
        var w = new PlacePlanScene.World();
        var p = new PlacePlanScene.Entity { Index = 1 };
        PlacePlanScene.AIBasePlan.On = true;
        PlacePlanScene.AIBody.PosValue = new float3(2f, 0f, 0f);
        PlacePlanScene.AIBasePlan.Slots = new List<BasePlanSlot>
        {
            new BasePlanSlot { Id = "s1", Zone = "craft", Item = "station", Use = "", X = 0, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "s2", Zone = "craft", Item = "station", Use = "", X = 4, Y = 0, W = 1, H = 1, State = BasePlanSlot.Free },
            new BasePlanSlot { Id = "s3", Zone = "craft", Item = "station", Use = "", X = 5, Y = 0, W = 1, H = 1, State = BasePlanSlot.Placed, Seen = "ElectricityGenerator" },
        };
        PlacePlanScene.AIPlaceSpot.ForTileOkTiles.Add(new int2(0, 0));
        PlacePlanScene.AIPlaceSpot.ForTileOkTiles.Add(new int2(4, 0));
        PlacePlanScene.AIBasePlanPlace.HasBaseItemAtFn = (_, tile) => tile.x == 5 && tile.y == 0;
        PlacePlanScene.AIBasePlanPlace.NearSlotsForFn = (item, slots) => AIFacilityRules.ElectricalNearSlots(slots, n => n == "ElectricityGenerator");

        var probe = PlacePlanScene.AIBasePlanPlace.ProbePlanSlot(w, p, PlacePlanScene.ObjectID.Furnace);
        var opts = PlacePlanScene.AIBasePlanPlace.Options(w, p, PlacePlanScene.ObjectID.Furnace, "놓기", "why", true, false, out _);

        Check(probe.Handled && probe.CanActNow && probe.X == 4 && probe.Y == 0
              && opts != null && opts.Count == 1 && opts[0].tile.x == 4 && opts[0].tile.y == 0
              && PlacePlanScene.AIBasePlan.Slots[2].State == BasePlanSlot.Placed,
            $"PWF Options & ProbePlanSlot pick the same electrical-adjacent slot (probe=({probe.X},{probe.Y}), opt={(opts != null && opts.Count > 0 ? $"({opts[0].tile.x},{opts[0].tile.y})" : "none")})");

        // When the placed generator at s3 (5,0) is gone on server (HasBaseItemAt=false, e.g. only wire remains), ProbePlanSlot treats s3 as Free without mutating slots, matching Options.
        PlacePlanScene.AIBasePlanPlace.HasBaseItemAtFn = (w0, t0) => false;
        PlacePlanScene.AIPlaceSpot.ForTileOkTiles.Add(new int2(5, 0));
        var probeGone = PlacePlanScene.AIBasePlanPlace.ProbePlanSlot(w, p, PlacePlanScene.ObjectID.Furnace);
        bool slotUnmutatedAfterProbe = PlacePlanScene.AIBasePlan.Slots[2].State == BasePlanSlot.Placed;
        var optsGone = PlacePlanScene.AIBasePlanPlace.Options(w, p, PlacePlanScene.ObjectID.Furnace, "놓기", "why", true, false, out _);
        bool slotFreedByOptions = PlacePlanScene.AIBasePlan.Slots[2].State == BasePlanSlot.Free;
        Check(slotUnmutatedAfterProbe && slotFreedByOptions && probeGone.Handled && probeGone.CanActNow
              && optsGone != null && optsGone.Count == 1 && probeGone.X == optsGone[0].tile.x && probeGone.Y == optsGone[0].tile.y,
            $"PWF ProbePlanSlot read-only occupancy release matches Options without mutating slots (unmutated={slotUnmutatedAfterProbe}, freed={slotFreedByOptions}, probe=({probeGone.X},{probeGone.Y}), opt={(optsGone != null && optsGone.Count > 0 ? $"({optsGone[0].tile.x},{optsGone[0].tile.y})" : "none")})");
        PlacePlanScene.SceneReset.All();
    }

    static void PowerFacilityShareAndIntent()
    {
        var main = new SiBase { Id = "base", Label = "" };
        Func<string, string> sharedKind = item => item == "ElectricityGenerator" || item == "SalvageAndRepairStation" || item == "WoodenWorkBench" ? item : null;
        Func<int, int, SiBase> baseAt = (x, y) => Math.Abs(x) <= 20 && Math.Abs(y) <= 20 ? main : null;
        Func<PlanStep, SiBase> placeBase = st => StationIntentRules.BaseOfWhere(st.Where, baseAt, main, main);

        var board = new StationPlanBoard();
        var claudeSteps = new List<PlanStep> { new PlanStep("craft", "ElectricityGenerator", 1), new PlanStep("place", "ElectricityGenerator", 1, "base") };
        var claudeRow = StationIntentRules.PlanRow("Claude", "llm:claude#1", claudeSteps, 0, StationIntentRules.Targets(claudeSteps, sharedKind, placeBase, main), _ => 0, null, 1000);
        board.Put(claudeRow);

        var geminiSteps = new List<PlanStep> { new PlanStep("craft", "ElectricityGenerator", 1), new PlanStep("place", "ElectricityGenerator", 1, "base"), new PlanStep("gather", "CopperOre", 5) };
        var pending = StationIntentRules.Filter(geminiSteps, new SiInput
        {
            Me = "Gemini", Source = "llm:gemini#1", NowMs = 2000, Main = main,
            StationKind = sharedKind, PlaceBase = placeBase,
            Shown = _ => new List<string>(), NowOfKind = _ => new List<BoardStation>(),
            BaseIdAt = (x, y) => baseAt(x, y)?.Id, Board = board,
        });
        Check(pending != null && !pending.AllDropped && geminiSteps.Count == 1 && geminiSteps[0].Do == "gather",
            "PWF StationIntent blocks concurrent duplicate ElectricityGenerator craft+place");

        // PlaceCheck skips when an unshown generator appeared in the base, and allows intentional 2nd generator when shown in report.
        var gen = new BoardStation { Key = "station:ElectricityGenerator@3,2", Kind = "ElectricityGenerator", X = 3, Y = 2, PlacedBy = "Claude", SeenMs = 1500 };
        var skip = AIShareBoard.PlaceCheck("ElectricityGenerator", 1, true, false, true, 5, new List<string>(), new List<BoardStation> { gen });
        var secondAllowed = AIShareBoard.PlaceCheck("ElectricityGenerator", 1, true, false, true, 6, new List<string> { gen.Key }, new List<BoardStation> { gen });
        Check(!skip.Go && secondAllowed.Go && secondAllowed.Count == 1,
            $"PWF PlaceCheck: unshown generator skipped (go={skip.Go}), intentional 2nd generator after report shown allowed (go={secondAllowed.Go})");
    }

    static void Wiring()
    {
        string place = NoComments(Src("AIPlace.cs"));
        string places = NoComments(Src("AIPlaces.cs"));
        string objects = NoComments(Src("AIObjects.cs"));
        string widen = NoComments(Src("AIBaseWidenSteps.cs"));
        string placement = NoComments(Src("AIBasePlan.Placement.cs"));
        string planPlace = NoComments(Src("AIBasePlanPlace.cs"));
        string planProbe = NoComments(Src("AIBasePlanPlace.Probe.cs"));
        string craft = NoComments(Src("AICraft.cs"));
        string mem = NoComments(Src("AIMemory.cs"));
        string stock = NoComments(Src("AIBaseStock.cs"));
        string worldBoard = NoComments(Src("AIShare.WorldBoard.cs"));
        string si = NoComments(Src("AIPlanner.StationIntent.cs"));
        string gather = NoComments(Src("AIReportGather.cs"));
        string baseFacts = NoComments(Src("AIBase.Facts.cs"));
        string worldFacts = NoComments(Src("AIReportWorld.Facts.cs"));
        string edge = NoComments(Src("AIEdge.cs"));
        string worldFactsUtil = NoComments(Src("AIWorldFacts.cs"));
        var placeTree = RoslynRules.Parse("AIPlace.cs");
        string entityOnBody = RoslynRules.Compact(RoslynRules.FindMethod(placeTree, "EntityOn", "AIPlaceSpot"));
        string entitiesNearBody = RoslynRules.Compact(RoslynRules.FindMethod(placeTree, "EntitiesNear", "AIPlaceSpot"));

        // D1 wiring
        Check(place.Contains("IsTilemapItem(server, item)") && places.Contains("AIPlaceSpot.IsTilemapItem(server, item)") && places.Contains("AIPlaceSpot.IsTilemapItem(server, _item)"),
            "PWF D1 wiring: PlacedAt, Holds, and PlaceTilesSkill share IsTilemapItem");
        Check(entityOnBody.Contains("em.HasComponent<PickUpItemCD>(e)") && entityOnBody.Contains("em.HasComponent<EntityDestroyedCD>(e)&&em.IsComponentEnabled<EntityDestroyedCD>(e)")
              && entitiesNearBody.Contains("em.HasComponent<PickUpItemCD>(e)") && entitiesNearBody.Contains("em.HasComponent<EntityDestroyedCD>(e)&&em.IsComponentEnabled<EntityDestroyedCD>(e)")
              && worldFactsUtil.Contains("em.HasComponent<EntityDestroyedCD>(e) && em.IsComponentEnabled<EntityDestroyedCD>(e)"),
            "PWF D1 wiring: EntityOn, EntitiesNear, and AIWorldFacts.IsExcludedPlacedEntity exclude pickups and active EntityDestroyedCD");
        Check(objects.Contains("public static HashSet<int2> PassOccupiedInView(") && place.Contains("passOccupied = AIObjects.PassOccupiedInView(server, player)")
              && place.Contains("g.pass[i] = known && tr.Walkable(t) && !passOccupied.Contains(t)")
              && place.Contains("|| occupied.Contains(t);")
              && widen.Contains("WalkBlockedObjs") && placement.Contains("AIObjects.PassOccupiedInView(server, player)") && placement.Contains("!live.WalkBlockedObjs.Contains((x, y))"),
            "PWF D1 wiring: OccupiedInView preserved while Grid.pass and ReadWallAccess.Walk pass walkable pseudo-tiles");
        Check(AIPlaceGrid.PassOccupiedSkipsEntity(walkablePseudoTile: true, hasPlantOrGrowing: false, hasRoot: false)
              && AIPlaceGrid.PassOccupiedSkipsEntity(walkablePseudoTile: false, hasPlantOrGrowing: true, hasRoot: false)
              && !AIPlaceGrid.PassOccupiedSkipsEntity(walkablePseudoTile: false, hasPlantOrGrowing: true, hasRoot: true)
              && !AIPlaceGrid.PassOccupiedSkipsEntity(walkablePseudoTile: false, hasPlantOrGrowing: false, hasRoot: false)
              && objects.Contains("AIPlaceGrid.PassOccupiedSkipsEntity(")
              && widen.Contains("AIPlaceGrid.PassOccupiedSkipsEntity("),
            "PWF D1 crop stand passability: PassOccupiedInView and WalkBlockedObjs skip walkable planted crops (non-root) while preserving OccupiedInView and solid/root blockers");
        Check(planPlace.Contains("if (!AIBasePlan.On || !BaseItem(server, item)) return;")
              && planPlace.Contains("internal static bool SlotOccupantItem(World server, ObjectID id)")
              && planPlace.Contains("if (!SlotOccupantItem(server, there)) return;")
              && planPlace.Contains("AIEdge.PlacedMatchAt(server, t, id => SlotOccupantItem(server, id))")
              && planPlace.Contains("!HasBaseItemAt(server, new int2(s.X, s.Y))"),
            "PWF D1 wiring: BaseItem gates new placement while SlotOccupantItem preserves live shared base facilities on existing slots");

        // D2 wiring
        Check(!worldBoard.Contains("_boardKind") && !si.Contains("_siStation")
              && si.Contains("AIPlaceGoal.TryIsSharedBaseFacility(server, id, out bool st)"),
            "PWF D2 wiring: duplicate caches removed in favor of AIPlaceGoal single cache");
        Check(!craft.Contains("ElectricityCD") && mem.Contains("AIPlaceGoal.PowerFacilitiesInView(server, player)")
              && place.Contains("AIPlaceGoal.IsPowerSourceFacility(server, _item)") && place.Contains("AIPlaceGoal.PowerFacilitiesInView(server, player)"),
            "PWF D2 wiring: AICraft.StationsInView kept craft-only while observation and PlaceSkill include PowerFacilitiesInView");
        Check(stock.Contains("Pug.Automation.ElectricityCD") && stock.Contains("AIPlaceGoal.TryIsSharedBaseFacility(server, id, out bool shared)"),
            "PWF D2 wiring: AIBaseStock scans power sources and defers on TryIsSharedBaseFacility");
        Check(planPlace.Contains("AIPlaceGoal.IsPowerSourceFacility(server, id)")
              && planPlace.Contains("near: NearSlotsFor(server, item, slots)")
              && planProbe.Contains("near: NearSlotsFor(server, item, probeSlots)")
              && edge.Contains("if (AIPlaceGoal.IsSharedBaseFacility(server, id)) return \"station\";"),
            "PWF D2 wiring: BaseItem, AIEdge.KindOf, Options, and ProbePlanSlot share dynamic facility rules and NearSlotsFor");
        Check(gather.Contains("F.SharedStations = sharedStations;") && baseFacts.Contains("if (f.SharedStations != null)")
              && !baseFacts.Contains("IsSharedBaseFacility") && !baseFacts.Contains("AIMaintenanceRules.IsFacility")
              && worldFacts.Contains("if (f.SharedStations != null)") && !worldFacts.Contains("IsSharedBaseFacility") && !worldFacts.Contains("AIMaintenanceRules.IsFacility"),
            "PWF D2 wiring: AIReportGather pre-filters SharedStations as single input for StockFactsGather and CapturePlaces");

        // D1-v2: OverlapBlocksPlacement truth table + unclearable OverlapNote + OverlapAt item wiring
        Check(!AIPlaceGrid.OverlapBlocksPlacement(true, false, false, false, false, false, true, false, false, false, false)
              && !AIPlaceGrid.OverlapBlocksPlacement(false, true, false, false, false, false, false, false, false, false, false),
            "PWF D1-v2: item or hit with canBePlacedOnBlockingObjects passes ordinary neighbor overlap (wire/generator vs grave)");
        Check(AIPlaceGrid.OverlapBlocksPlacement(false, false, false, false, false, false, false, false, false, false, false),
            "PWF D1-v2: regular item without canBePlacedOnBlockingObjects still blocks on ordinary overlap (door vs grave)");
        Check(AIPlaceGrid.OverlapBlocksPlacement(true, false, false, false, false, false, true, true, false, false, false)
              && !AIPlaceGrid.OverlapBlocksPlacement(true, false, false, false, false, false, true, true, true, false, false)
              && !AIPlaceGrid.OverlapBlocksPlacement(false, false, false, false, false, false, false, false, false, true, false),
            "PWF D1-v2: electronic overlap still blocks except circuitPlate; ancientCircuitPlate passes");
        Check(AIPlaceGrid.OverlapBlocksPlacement(true, false, true, false, false, false, false, false, false, false, false)
              && !AIPlaceGrid.OverlapBlocksPlacement(true, false, true, true, false, false, false, false, false, false, false)
              && AIPlaceGrid.OverlapBlocksPlacement(true, false, false, false, true, false, false, false, false, false, false)
              && AIPlaceGrid.OverlapBlocksPlacement(true, false, false, false, false, true, false, false, false, false, false)
              && AIPlaceGrid.OverlapBlocksPlacement(true, false, false, false, false, false, false, false, false, false, true),
            "PWF D1-v2: same item (non-firefly), unclearable, requiresDrill, and same pseudo-tile remain blocked");
        string ovClear = AIPlaceGrid.OverlapNote("PlayerGrave", 4.4f, -0.1f, 5, -1, clearable: true);
        string ovUnclear = AIPlaceGrid.OverlapNote("WayPoint", 4.4f, -0.1f, 5, -1, clearable: false);
        Check(ovClear.Contains("몸이 겹침") && ovClear.Contains("0.9칸 상자") && ovClear.Contains("먼저 치워야 놓임")
              && ovUnclear.Contains("몸이 겹침") && ovUnclear.Contains("치울 수 없는 물체라 다른 자리를 써야 함") && !ovUnclear.Contains("먼저 치워야"),
            "PWF D1-v2: OverlapNote preserves IsOverlapStale contract and distinguishes unclearable obstacles");
        string overlapAtBody = RoslynRules.Compact(RoslynRules.FindMethod(placeTree, "OverlapAt", "AIPlaceSpot"));
        Check(overlapAtBody.Contains("AllowsBlockingObjects(item)") && overlapAtBody.Contains("Pug.Automation.ElectricityCD")
              && overlapAtBody.Contains("AIPlaceGrid.OverlapBlocksPlacement("),
            "PWF D1-v2 wiring: AIPlaceSpot.OverlapAt reads 119039444, ElectricityCD, and delegates to AIPlaceGrid.OverlapBlocksPlacement");

        // D2-v2: AIGatherScript NoExplore (PlayerGrave) behavior
        var gsP = GatherScriptParams.Default;
        var exitNewRow = new GatherRow { Kind = "explore", Key = "explore:new", ExKey = "explore:new", ExitMark = AIExploreJudge.ExitNew, X = 10f, Y = 0f, HasPos = true };
        var exitKnownRow = new GatherRow { Kind = "explore", Key = "explore:known", ExKey = "explore:known", ExitMark = AIExploreJudge.ExitKnown, X = -10f, Y = 0f, HasPos = true };
        var waitRow = new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" };
        var graveBreakRow = new GatherRow { Kind = "break", Key = "break:42", ExKey = "break:42", Progress = true, X = 2f, Y = 0f, HasPos = true, Dist = 2f };

        // Absent in view (even with bag full or HandQ2 OffOre nearby): immediate R5g block, no exploration and no HandOffOre preemption (PG-C2)
        var offOreRow = new GatherRow { Kind = "mine", Key = "mine:1,0", ExKey = "mine:1,0", Progress = false, OffOre = true, OreSeen = 3, Item = "CopperOre", X = 1f, Y = 0f, HasPos = true, Dist = 1f, Walk = 1 };
        var gs1 = new GatherScriptState(1);
        var dAbsent = gs1.Decide(new[] { exitNewRow, exitKnownRow, waitRow }, new GatherFacts { Now = 10f, Hp = 100, MaxHp = 100, Hunger = 100, NoExplore = true, NoExploreVisible = false, BagFull = false }, gsP);
        var gs1b = new GatherScriptState(1);
        var dAbsentFull = gs1b.Decide(new[] { exitNewRow, exitKnownRow, waitRow }, new GatherFacts { Now = 10f, Hp = 100, MaxHp = 100, Hunger = 100, NoExplore = true, NoExploreVisible = false, BagFull = true }, gsP);
        var gs1c = new GatherScriptState(1);
        var dAbsentOffOre = gs1c.Decide(new[] { offOreRow, exitNewRow, waitRow }, new GatherFacts { Now = 10f, Hp = 100, MaxHp = 100, Hunger = 100, NoExplore = true, NoExploreVisible = false, HandQ2 = true, BagEmpty = 5 }, gsP);
        Check(dAbsent.Blocked && dAbsent.BlockWhy == StepWhy.NothingToDo && dAbsent.Rule == "R5g-시야내대상없음"
              && dAbsentFull.Blocked && dAbsentFull.BlockWhy == StepWhy.NothingToDo && dAbsentFull.Rule == "R5g-시야내대상없음"
              && dAbsentOffOre.Blocked && dAbsentOffOre.BlockWhy == StepWhy.NothingToDo && dAbsentOffOre.Rule == "R5g-시야내대상없음",
            "PWF D2-v2: NoExplore absent in view blocks immediately (R5g, StepWhy.NothingToDo) regardless of BagFull or HandQ2 OffOre, never explores");

        // Visible in view but currently unusable (e.g. unreachable/deferred): never explores caves or known exits, and action_replan distinguishes visible-but-unreachable (PG-C2)
        var gs2 = new GatherScriptState(1);
        var dVisBlocked = gs2.Decide(new[] { exitNewRow, exitKnownRow, waitRow }, new GatherFacts { Now = 10f, Hp = 100, MaxHp = 100, Hunger = 100, NoExplore = true, NoExploreVisible = true, BagFull = false }, gsP);
        var gs2b = new GatherScriptState(1);
        var dVisFull = gs2b.Decide(new[] { exitNewRow, exitKnownRow, waitRow }, new GatherFacts { Now = 10f, Hp = 100, MaxHp = 100, Hunger = 100, NoExplore = true, NoExploreVisible = true, BagFull = true }, gsP);
        Check(!dVisBlocked.Blocked && dVisBlocked.Rule != "R5-기다리며탐험" && (dVisBlocked.Index < 0 || dVisBlocked.Index == 2)
              && dVisBlocked.Replan && dVisBlocked.ReplanReason.Contains("시야 안에 목표 대상은 보이나 지금 접근할 수 있는 후보가 0개")
              && !dVisBlocked.ReplanReason.Contains("지금 보이는 목표 대상 0개") && !dVisBlocked.ReplanReason.Contains("걸어서 갈 새 곳 없음")
              && !dVisFull.Blocked && dVisFull.Rule == "R5-가방가득",
            $"PWF D2-v2: NoExploreVisible suppresses false R5g, blocks known-exit exploration, and reports visible-but-unreachable accurately (vis={dVisBlocked.Rule}, full={dVisFull.Rule})");

        // Visible breakable grave candidate: picks R6a-보이는대상 normally
        var gs3 = new GatherScriptState(1);
        var dVisBreak = gs3.Decide(new[] { graveBreakRow, exitNewRow, waitRow }, new GatherFacts { Now = 10f, Hp = 100, MaxHp = 100, Hunger = 100, NoExplore = true, NoExploreVisible = true }, gsP);
        Check(!dVisBreak.Blocked && dVisBreak.Index == 0 && dVisBreak.Rule == "R6a-보이는대상",
            $"PWF D2-v2: visible grave target picked directly ({dVisBreak.Rule})");

        // PG-C1: own-grave recovery settlement chain (PickupNext -> Tidy -> BagFullWhy -> NoteOpened records MissingFullNear for recover_grave)
        var lostMap = new Dictionary<string, int> { ["CopperOre"] = 5 };
        var emptyRec = new Dictionary<string, int>();
        var step1 = AIGraveRules.PickupNext(lostMap, emptyRec, room: false, tidied: false, sinceWait: 0.5f, sinceRise: 0.5f, out _);
        var step2 = AIGraveRules.PickupNext(lostMap, emptyRec, room: false, tidied: true, sinceWait: 2.0f, sinceRise: 2.0f, out string fullWhy);
        var dl = new DownLoss { Down = 1, GraveX = 4, GraveZ = -2, Items = new Dictionary<string, int>(lostMap) };
        AIDownLossRules.NoteOpened(dl, emptyRec, lostMap, "tile:4,-2", null);
        Check(step1 == AIGraveRules.PickupStep.Tidy && step2 == AIGraveRules.PickupStep.Over && fullWhy == AIGraveRules.BagFullWhy
              && dl.MissingFullNear == "tile:4,-2" && AIDownLossRules.GroundLeft(dl),
            "PWF PG-C1: own-grave PickupNext -> Tidy -> BagFullWhy -> NoteOpened preserves MissingFullNear for floor re-recovery");

        // Wiring checks for D2 safeguards: PG-C1 CheckDone hold, PG-C3 Goal/Rev GatherMoreOffWhy, PG-C4 structured BagChanged, R-1 GroundTick hold
        string brkSrc = NoComments(Src("AIBreakSkills.cs"));
        string goalsSrc = NoComments(Src("AIGoals.cs"));
        string graveSrc = NoComments(Src("AIGrave.cs"));
        string gmoreSrc = NoComments(Src("AIBrain.GatherMore.cs"));
        string gathSrc = NoComments(Src("AIGathering.cs"));
        int chkIdx = goalsSrc.IndexOf("if (!MeasuredStep(Goal) || !CompletionObserved || AIBrain.InCombatNow) return false;", StringComparison.Ordinal);
        int graveHoldIdx = goalsSrc.IndexOf("graveBreak.GraveRecoveryPending) return false;", StringComparison.Ordinal);
        int endGoalIdx = goalsSrc.IndexOf("EndIn(StepPath.Finished,", StringComparison.Ordinal);
        Check(brkSrc.Contains("AIGrave.IsOwnGrave(em, player, _target)") && brkSrc.Contains("if (!_isPlayerGrave) AIDrops.Note(")
              && brkSrc.Contains("public bool GraveRecoveryPending => Status == SkillStatus.Running && _grave && !_opened;")
              && brkSrc.Contains("!BagChanged(_before, after)") && !brkSrc.Contains("!_fromRecoverGrave && !_noRoom && !AIGraveRules.LostKnown(_lost) && diff ==")
              && chkIdx > 0 && graveHoldIdx > chkIdx && endGoalIdx > graveHoldIdx
              && graveSrc.Contains("bk2.IsPlayerGrave) return;")
              && gmoreSrc.Contains("internal static string GatherMoreOffWhy(World server = null)")
              && gmoreSrc.Contains("IsNonExploreGatherGoal(server, g)")
              && gmoreSrc.Contains("_nonExploreGoalRev == AIGoals.GoalRevision && _nonExploreGoal")
              && gmoreSrc.Contains("string off = GatherMoreOffWhy(server);")
              && gathSrc.Contains("!em.HasComponent<PlayerGraveCD>(candidate.entity)"),
            "PWF D2-v2 wiring: CheckDone holds while own-grave BreakSkill settles, GatherMoreOffWhy uses live server/rev, structured BagChanged, GroundTick/AIDrops/gather_group safe");
    }
}
