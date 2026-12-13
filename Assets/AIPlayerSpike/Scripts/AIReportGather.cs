// AIReportGather — captures report-time side effects and read-only snapshots once per report in field order
// for AIPlanReport.Render. Run is the only place a report mutates state; Render reads only the gathered ReportFacts
// snapshots and writes nothing. Clocks are read once here (NowT, Unix, Now).
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// One report's gathered values: a local of one AIPlanReport.BuildReport call, never kept.
internal sealed class ReportFacts
{
    public World Server; public Entity Player; public string Trigger;
    public int ReportId;
    public float NowT; public long Unix; public DateTime Now; public DateTimeOffset NowUtc;
    public bool Slim;
    // the view, the bag and the host as the report starts
    public AIObservation OTiles, O;
    public Dictionary<ObjectID, int> InvAll;
    public float3 Host;
    public List<string> Gather;
    public List<GearAlertEvent> GearAlertEvents;
    public List<SmeltAlertEvent> SmeltAlertEvents;
    public FindEventFacts FindAlertFacts;
    public List<OverlapAlertEvent> OverlapAlertEvents;
    public List<SmeltDeferredRowFact> SmeltDeferredRows;
    public bool StepOk; public AIGoalCount.HaveResult StepHave; public long StepGot; public int StepBag; public string GatherMoreWord;
    public BaseBoundaryFacts BoundaryFacts;
    public int MaintUse; public bool MaintChanged; public string MaintOptSigNext; public int[] MaintRepairSlots;
    public List<FightRecord> FightRecords;
    public Dictionary<string, (int fights, int downs)> FightTally;
    public float FightsNowT;
    public IReadOnlyList<EventRecord> TakenEvents;
    public ReportEventsFacts EventsFacts;
    public ReportChatFacts ChatFacts;
    public int SentChestHostGen;
    public int DownGoalGenSnapshot;
    public bool BuiltHeld;
    public string BuiltHeldSource;
    public float BuiltHeldAt;
    public bool BuiltPaused;
    public string BuiltPauseSource;
    public int BuiltPauseIndex;
    public float BuiltPausedAt;
    public ReportFailuresFacts TakenFailures;
    public MeBodyFacts Me;
    public List<DownEntry> DownEntries;
    public bool CanRecoverGrave;
    public bool CanSleep;   // can_do.sleep: a visible bed that is mine or free (AIBed.SleepBed)
    public BagTidyDraft BagTidyDraft;
    public IReadOnlyList<AvoidZone> AvoidZones;
    public MemoryFacts MemoryCounts;
    public List<AICraft.Station> Near;
    public List<CanDoCraftGroupFact> CraftGroups;
    public List<(ObjectID id, int count)> PlaceEntries;
    public List<string> NearStationKeys;
    public int CraftMore, PlaceMore;
    public List<ObjectID> CraftIds;
    public AIFarm.Snap Farm; public string CanFarmWhy; public CookFacts CookSnap;
    public List<AISmelt.Known> Stations; public List<SmeltCanDoStationFact> SmeltCanDoFacts; public List<SmeltStationFact> SmeltStationFacts;
    public TeamFacts Team; public HashSet<string> TeamShown, TeamNames;
    public AIChestStock.ReportSnap StockSnap;
    public List<AICook.PotMem> KnownPots;
    public List<AIMemory.Station> MemoryStations;
    public List<AIMemory.Station> PlanStations;
    public List<(string id, bool main, int x, int y, long unix, string by)> WorldBases;
    public List<ShareBase> SharedBases;
    public string BaseText;
    public BaseAreaFact BaseArea;
    public bool BaseMainSet; public string BaseMainBy;
    public int2 BaseTile;
    public (string id, bool main, int x, int y) StandingBase;
    public Func<ShareBase, float, float, bool?> BaseAreaHook;
    public HashSet<string> ChestFoodItems;
    public RepairStationSnapshot RepairStation;
    public MaintainOptionsSnapshot MaintainOptions;
    public FirstRepairSnapshot FirstRepair;
    public List<(ObjectID id, int variation, int count, int hunger, string heal)> BagFood;
    public List<VisibleFoodSourceFact> VisibleFoodSources;
    public List<DroppedFoodFact> DroppedFoods;
    public List<LearnedFoodFact> LearnedFoods;
    public bool VisibleFoodFailed, LearnedFoodFailed;
    public List<string> FarmFixNotes;
    public bool FarmFixNotesTaken;
    public string FarmPlanText;
    public int FarmWaterKnown;
    public List<(int id, int x, int y)> NoPathLive;
    public List<FarmTileFailFact> FarmTileFails;
    public PlacesFacts PlacesSnap;
    public ExpReportFacts ExperienceSnap;
    public List<SeenPlayer> Mates;
    public GoalFacts Goal;
    public List<GearItem> GearItems;
    public GearSlotHistorySnapshot GearSlotHistory;
    public Entity LiveRepairStation = Entity.Null;
    public int2 LiveRepairTile;
    public ReportGearFacts Gear;
    public ReportStockFacts Stock;
    public ReportVitalsFacts Vitals;
    public ReportWorldFacts World;
    public List<ExpeditionLimitFact> PreparedExpeditionLimits;
    public bool PlanShortActiveOwnsGoal;
    public Dictionary<string, int> PlanShortCurrentMissing;
    public ReportObsFacts Obs;
}

internal static class AIReportGather
{
    private static AIPlanner.State S => AIPlanner.Cur;
    private static AIBuildLap Lap => AIPlanReport.Lap;

    private static BaseBoundaryFacts CaptureBaseBoundary(AIBasePlan.BoundaryStatus b)
    {
        if (b == null) return null;
        var targets = new List<(int, int)>(b.Targets.Count);
        foreach (var t in b.Targets) targets.Add((t.x, t.y));
        var seals = new List<(int, int)>(b.SealTargets.Count);
        foreach (var t in b.SealTargets) seals.Add((t.x, t.y));
        var open = new List<(int, int, string)>(b.LeftOpen.Count);
        foreach (var kv in b.LeftOpen) open.Add((kv.Key.x, kv.Key.y, kv.Value));
        return new BaseBoundaryFacts(targets, seals, open, b.HasPlan, b.Widening, b.Unseen, b.UncountedSeals, b.LastSealWalls, b.LastSealId);
    }

    private static MeBodyFacts CaptureMeBody(
        AIObservation o,
        List<(string Item, int Count)> bagItems,
        string bagOutside,
        List<(string item, int n, string where)> storedSpecial)
    {
        List<StoredSpecialEntry> stored = null;
        if (storedSpecial != null && storedSpecial.Count > 0)
        {
            stored = new List<StoredSpecialEntry>(storedSpecial.Count);
            for (int i = 0; i < storedSpecial.Count; i++)
                stored.Add(new StoredSpecialEntry(storedSpecial[i].item, storedSpecial[i].n, storedSpecial[i].where));
        }
        return new MeBodyFacts(
            o.hunger,
            (int)math.round(math.distance(o.pos.xz, float2.zero)),
            o.enemies.Count,
            bagItems,
            bagOutside,
            AIShare.CaptureSortCarry(),
            AIShare.CaptureDeferCarry(),
            AIShare.CaptureBagTidyDoing(),
            stored);
    }

    internal static ReportFacts Run(World server, Entity player, string trigger, out int reportId)
    {
        DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
        var F = new ReportFacts { Server = server, Player = player, Trigger = trigger, NowT = Time.realtimeSinceStartup, Unix = nowUtc.ToUnixTimeSeconds(), NowUtc = nowUtc, Now = nowUtc.ToLocalTime().DateTime, Slim = AITestSwitches.ReportSlim };
        F.ReportId = ++S._reportId;   // E1a
        reportId = F.ReportId;
        AIExpedition.Sent(F.ReportId);   // E1b
        // the view read once with its tiles (KnownItems reads it again with them); O is that read without them
        F.OTiles = AIObservation.Take(server, player, true);
        F.O = F.OTiles.WithoutTiles();
        F.InvAll = AIBody.InventoryCounts(server, player);
        var bagItems = new List<(string Item, int Count)>();
        foreach (var kv in AIBody.MainCounts(server, player)) bagItems.Add((kv.Key.ToString(), kv.Value));
        string bagOutside = AIBagText.OutsideLine(AIBody.OutsideMain(server, player), AIInventory.MainStart(server, player), AIInventory.MainEnd(server, player));
        Lap.Mark("rg.obs");
        F.Gather = AIKnowledge.KnownItems(server, player, F.OTiles, F.InvAll).ConvertAll(id => id.ToString());   // E26a
        AIReportWorldGather.CaptureFoodSources(server, player, F.O, F.Gather, out F.VisibleFoodSources, out F.DroppedFoods, out F.LearnedFoods, out F.VisibleFoodFailed, out F.LearnedFoodFailed);
        F.Host = AIBody.HostPosition(server, player);
        Lap.Mark("rg.gather");
        F.GearAlertEvents = AIPlanner.TakeGearAlertEvents();
        F.SmeltAlertEvents = AIPlanner.TakeSmeltAlertEvents();   // E3b
        F.FindAlertFacts = AIPlanner.TakeFindAlertEvents();   // E3c
        F.OverlapAlertEvents = AIPlanner.TakeOverlapAlertEvents();   // E3d
        F.SmeltDeferredRows = AIPlanner.CaptureSmeltDeferred(server, player);   // E4
        F.StepOk = AIGoals.StepProgress(server, player, out F.StepHave, out F.StepGot, out F.StepBag, out _);
        if (F.StepOk) F.GatherMoreWord = AIBrain.GatherMoreWord(server, player);   // E7b
        AIPlanner.ExtraFill(server, player);   // E5
        Lap.Mark("rg.goal");
        try
        {
            var boundary = AIBasePlan.WallBoundary(server, player);   // E32 (E26j, the first E26c / E26h with the base plan on)
            F.BoundaryFacts = CaptureBaseBoundary(boundary);
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: base boundary could not be read", e); }
        AILife.OnGoalChanged();   // E6
        AIExpedition.PrepareReport();   // E7a
        F.PreparedExpeditionLimits = AIExpedition.CopyActiveLimits();
        try { F.GearItems = AIGearState.TryRead(server, player, out var gearItems) ? gearItems : null; }
        catch (Exception e) { F.GearItems = null; AIPlayerSpikeMod.LogError("planner: gear state read failed", e); }
        F.MaintUse = AIMaintenance.ReportGather(server, player);
        F.MaintRepairSlots = AIMaintenance.RemainingRepairSlots();
        F.GearSlotHistory = AIPlanner.SnapshotGearSlotHistory();
        if (F.GearItems != null)
            try { F.MaintChanged = AIMaintenance.PeekOptionsSigChanged(server, player, F.GearItems, out F.MaintOptSigNext); }
            catch (Exception e) { AIPlayerSpikeMod.LogError("planner: maintenance options sig failed", e); }
        Lap.Mark("rg.text");
        AIPlanner.DroppedMark(F.ReportId);   // E10
        Lap.Mark("rg.plan");
        AIExperience.RecentFightsSnapshot(out F.FightRecords, out F.FightTally, out F.FightsNowT);
        Lap.Mark("rg.fights");
        F.TakenEvents = AIPlanner.TakeEventsForReport();   // before E11 / E14 add theirs (state move outside EventsFactsGather)
        F.TakenFailures = AIPlanner.TakeRecentFailuresFacts(F.Unix, F.NowT);   // E3e
        var storedSpecial = AIShare.StoredSpecialGather();
        F.Me = CaptureMeBody(F.O, bagItems, bagOutside, storedSpecial);
        F.DownEntries = AIVitals.RecentDownEntries(int.MaxValue);
        AIVitals.PruneLosses(F.NowT);
        F.BagTidyDraft = AIPlanner.BagTidyGather(server, player, trigger, F.ReportId);
        AIVitals.SettleAsks(F.Unix);   // E15
        F.AvoidZones = AIPlanner.AvoidZonesNow();   // E26g
        F.MemoryCounts = AIMemory.CaptureReportCounts();   // E26c
        Lap.Mark("rg.me");
        Craft(F);
        F.NearStationKeys = AIReportWorldGather.CaptureNearStationKeys(F.Near);
        Lap.Mark("rg.craft");
        F.PlaceEntries = AIPlaces.CapChars(AIPlaceGoal.BagPlaceableEntries(server, player), e => $"{e.id}:{e.count}", AIPlanReport.PlaceChars, out F.PlaceMore);   // E16
        AIBaseStockReader.ReadDue(server, "report");   // E17: the base chests read before can_do and team.base (2 s)
        F.Farm = AIFarm.Take(server, player, AIBody.Pos(server, player));   // E19a (E19c·d·e, E27a): farm reads it
        F.CanFarmWhy = AIFarm.CanFarm(F.Farm);   // E33 can_do.farm: CanFarm notes the farm worker waiting on the widening (AIBasePlan.FarmWidenLine)
        F.BagFood = AIFood.InBag(server, player);
        F.CookSnap = AICook.CaptureReport(server, player, F.InvAll, F.BagFood.Count, F.O.hunger, F.Unix);
        try { F.Stations = AISmelt.KnownStations(server, player); }   // E18a: can_do.smelt and smelt_stations read it
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: smelt can_do failed", e); }
        if (F.Stations != null)
        {
            try { F.SmeltCanDoFacts = AISmelt.CaptureCanDo(server, player, F.Stations); }
            catch (Exception e) { AIPlayerSpikeMod.LogError("planner: smelt can_do failed", e); }
            try { F.SmeltStationFacts = AISmelt.CaptureStations(server, F.Stations, F.Unix); }
            catch (Exception e) { AIPlayerSpikeMod.LogError("planner: smelt stations failed", e); }
        }
        F.CanRecoverGrave = AIGrave.CanDo(server);
        try { F.CanSleep = AIBed.SleepBed(server, player, out _) != null; }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: sleep can_do failed", e); }
        Lap.Mark("rg.cando");
        F.SentChestHostGen = S._chestHostGen;
        AIShare.ChestSortTeamPrep(server, S.ChestHostEvent);   // E20
        try { F.Team = AIShare.TeamGather(F.ReportId, out F.TeamShown, out F.TeamNames); }   // E21 (E27b)
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: team failed", e); F.Team = null; F.TeamShown = null; F.TeamNames = null; }
        Lap.Mark("rg.team");
        F.StockSnap = AIChestStock.SnapForReport();
        F.KnownPots = AICook.KnownPots();
        var memStations = new List<AIMemory.Station>();
        var planStations = new List<AIMemory.Station>();
        var planSeen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in AIMemory.AllStations())
        {
            string key = AIPlaces.ObjectId("station", m.id.ToString(), m.tile.x, m.tile.y);
            if (AIShare.IsBaseGone(key, m.seenUnix)) continue;
            memStations.Add(m);
            if (planSeen.Add(key)) planStations.Add(m);
        }
        foreach (var b in AIShare.BaseBoardStations(s => !s.Pot))
        {
            if (!planSeen.Add(b.Key)) continue;
            if (!AIBrain.TryItemPublic(b.Kind, out ObjectID bid, out _) || bid == ObjectID.None) continue;
            planStations.Add(new AIMemory.Station { id = bid, tile = new int2(b.X, b.Y), seenUnix = b.SeenMs / 1000 });
        }
        F.MemoryStations = memStations;
        F.PlanStations = planStations;
        F.WorldBases = AIBase.WorldBases();
        F.SharedBases = AIShare.SharedBases();
        var baseMain = AIBase.MainBaseFacts();
        F.BaseMainSet = baseMain.set;
        F.BaseMainBy = baseMain.by;
        F.BaseText = AIWorldBaseSet.MainText(baseMain.set, baseMain.x, baseMain.y, baseMain.by);
        F.BaseTile = new int2(baseMain.x, baseMain.y);
        F.StandingBase = AIBase.StandingBase(F.O.pos);
        F.BaseArea = AIBaseArea.ReportFact();
        F.BaseAreaHook = AIShareBases.Area;
        if (F.StockSnap != null && F.StockSnap.Mems.Count > AIChestAreas.SplitAbove)
        {
            F.ChestFoodItems = new HashSet<string>(StringComparer.Ordinal);
            foreach (var m in F.StockSnap.Mems)
                foreach (var kv in m.items)
                    if (kv.Value > 0 && AIFood.HungerAdd(server, kv.Key, 0) > 0) F.ChestFoodItems.Add(kv.Key.ToString());
        }
        F.RepairStation = AIMaintenance.GatherRepairStation(server, player, F.InvAll, out F.LiveRepairStation, out F.LiveRepairTile);
        F.MaintainOptions = AIMaintenance.GatherMaintainOptionsData(server, player, F);
        F.FirstRepair = AIFirstRepair.ReportGather(server, player, trigger, F.ReportId, AIBrain.Goal.IsReal, S.Plan.Active, S.Orders, F.RepairStation);
        Lap.Mark("rg.base");
        string meId = AIAgent.Cur?.Id ?? "";
        F.FarmFixNotes = AIBasePlan.FarmFixNotesTake(meId);   // E24
        F.FarmFixNotesTaken = F.FarmFixNotes != null && F.FarmFixNotes.Count > 0;
        F.FarmPlanText = AIBasePlan.FarmReportText();
        F.FarmWaterKnown = AIFarm.KnownWaterCount;
        F.FarmTileFails = CaptureFarmTileFails(F);
        Lap.Mark("rg.food");
        F.NoPathLive = CaptureNoPaths(F);
        Lap.Mark("rg.nopath");
        F.PlacesSnap = AIReportWorldGather.CapturePlaces(server, F);
        F.ExperienceSnap = Experience(F);
        Lap.Mark("rg.exp");
        F.Mates = AITeammates.Visible(server, player, F.O.enemies);   // E25
        Lap.Mark("rg.mates");
        F.DownGoalGenSnapshot = S.DownGoalGen;
        F.BuiltHeld = S.Plan.IsHeld;
        F.BuiltHeldSource = S.Plan.IsHeld ? S.Plan.Held.Source : null;
        F.BuiltHeldAt = S.Plan.IsHeld ? S.Plan.Held.At : 0f;
        F.BuiltPaused = S.Plan.Paused != null;
        F.BuiltPauseSource = S.Plan.Paused != null ? S.Plan.Source : null;
        F.BuiltPauseIndex = S.Plan.Paused != null ? S.Plan.Index : -1;
        F.BuiltPausedAt = S.Plan.Paused != null ? S._pausedAt : 0f;
        F.Goal = AIPlanner.GoalFactsGather(server, player, F);   // reads only: the goal, the last result, the plan and the orders as Render draws them (Core/AIReportGoal)
        F.Gear = AIMaintenance.GearFactsGather(server, player, F);   // reads only: gear, repair station and maintenance snapshots for Render (Core/AIReportGear)
        F.Stock = AIBase.StockFactsGather(server, player, F);   // reads only: chest, base, station, inventory and seed facts for Render and body.stock v2 (Core/AIReportStock)
        AIPlanner.PlanShortGather(server, player, F);   // reads only: current material shortage for report.plan.short while active or held
        F.Vitals = AIVitals.VitalsFactsGather(server, player, F);   // reads only: HP, fights, downs, losses and grave ask facts for Render and body.vitals_facts v1 (Core/AIReportVitals)
        F.World = AIReportWorldGather.WorldFactsGather(F);
        (F.EventsFacts, F.ChatFacts) = AIPlanner.EventsFactsGather(F);   // reads only: taken events and chat snapshot for Render (Core/AIReportEvents)
        F.Obs = AIReportObsGather.ObsFactsGather(server, player, F);
        return F;
    }

    // can_do.craft: craftable things with what the bag has against what one needs (hand recipes and stations in view), grouped by
    // where they are made
    private static void Craft(ReportFacts F)
    {
        World server = F.Server; Entity player = F.Player;
        var rows = new List<(string where, string item, int have)>();
        var lines = new Dictionary<string, CraftRecipeLine>(StringComparer.Ordinal);
        var idByName = new Dictionary<string, ObjectID>(StringComparer.Ordinal);
        void Row(string where, ObjectID cid)
        {
            string name = cid.ToString();
            var m = AICraft.Materials(server, player, cid, 1, F.InvAll);
            int have = AICraft.HasMaterials(m) ? 2 : m.Exists(x => x.have > 0) ? 1 : 0;
            rows.Add((where, name, have));
            idByName[name] = cid;
            if (!lines.ContainsKey(name)) lines[name] = new CraftRecipeLine { Item = cid.ToString(), Mats = m.ConvertAll(x => (x.id.ToString(), x.need, x.have)) };
        }
        foreach (var cid in AICraft.HandRecipes(server, player)) Row("손", cid);
        F.Near = AICraft.StationsInView(server, player);
        // a cooking pot's recipe entry (CookedSoup) is not crafted: cooking is the cook goal (AICook); nor are an auto process
        // station's (furnace) results: they go to can_do.smelt (AISmelt)
        foreach (var st in F.Near) { if (AICook.IsPotItem(server, st.id) || !AICraft.PrefabManual(server, st.id)) continue; foreach (var r in st.recipes) Row(st.id.ToString(), r); }
        var groups = AIPlaces.CraftGroups(rows, AIPlanReport.CraftMax, out int craftMore);
        groups = AIPlaces.CapGroups(groups, x => lines[x].Text, AIPlanReport.CraftChars, ref craftMore);
        F.CraftMore = craftMore;
        F.CraftIds = new List<ObjectID>();
        F.CraftGroups = new List<CanDoCraftGroupFact>();
        foreach (var gr in groups)
        {
            F.CraftGroups.Add(new CanDoCraftGroupFact { Where = gr.where, Items = gr.items.ConvertAll(x => lines[x]) });
            foreach (var x in gr.items) if (idByName.TryGetValue(x, out ObjectID cid)) F.CraftIds.Add(cid);
        }
    }

    // experience memory (AIExperience / AIExpCore): recent goal runs and the goals that can be chosen now, keyed by what can_do offers
    private static ExpReportFacts Experience(ReportFacts F)
    {
        World server = F.Server; Entity player = F.Player;
        var expKeys = new List<string>();
        foreach (var x in F.Gather) expKeys.Add(AIGoalKinds.Of(GoalKind.Gather).WireName + ":" + x);
        foreach (var cid in F.CraftIds) expKeys.Add(AIGoalKinds.Of(GoalKind.Craft).WireName + ":" + cid);
        expKeys.Add(AIGoalKinds.Of(GoalKind.Explore).WireName); expKeys.Add(AIGoalKinds.ExperienceKey(GoalKind.Explore, "", false, "dig")); expKeys.Add(AIGoalKinds.Of(GoalKind.Follow).WireName); expKeys.Add(AIGoalKinds.Of(GoalKind.Farm).WireName); expKeys.Add(AIGoalKinds.Of(GoalKind.Cook).WireName); expKeys.Add(AIGoalKinds.Of(GoalKind.Goto).WireName);
        foreach (var e in F.PlaceEntries) expKeys.Add(AIGoalKinds.Of(GoalKind.Place).WireName + ":" + e.id);
        if (F.CanRecoverGrave) expKeys.Add(AIGoalKinds.Of(GoalKind.Grave).WireName);
        if (F.CanSleep) expKeys.Add(AIGoalKinds.Of(GoalKind.Sleep).WireName);
        return F.Slim ? AIExperience.CaptureReport(server, player, expKeys, F.Unix, new ExpSlim { PinKeys = AIPlanReport.SlimPinKeys() }) : AIExperience.CaptureReport(server, player, expKeys, F.Unix);
    }

    private static List<(int id, int x, int y)> CaptureNoPaths(ReportFacts f)
    {
        try
        {
            string world = AIPlayerSpikeMod.WorldId;
            var mem = AIWayLayer.Memory.LoadedMem(AIAgent.Cur?.Id);
            if (mem == null || f.O == null || string.IsNullOrEmpty(world) || !AITravel.LoadedFor(world)
                || !math.all(math.isfinite(f.O.pos.xz))) return null;
            var tile = AIBody.TileOf(f.O.pos);
            var now = AIWayLayer.Memory.NowFor((tile.x, tile.y), AITravel.LoadedRoom(tile), f.NowT);
            var (live, errors) = AIWayMemory.CaptureNoPaths(mem, now);
            if (errors != null)
                foreach (var e in errors) AIPlayerSpikeMod.LogError("report: unreadable NoPath record", e);
            return live;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("report: NoPath memory unavailable", e); return null; }
    }

    private static List<FarmTileFailFact> CaptureFarmTileFails(ReportFacts F)
    {
        var mem = AIWayLayer.Memory.LoadedMem(AIAgent.Cur?.Id);
        if (mem == null) return new List<FarmTileFailFact>();
        var planSteps = new List<(GoalKind kind, string where)>();
        if (S.Plan != null && S.Plan.Active)
        {
            var steps = S.Plan.Steps();
            for (int i = Math.Max(0, S.Plan.Index); i < steps.Count; i++)
            {
                var st = steps[i];
                if (st != null && st.Do == "farm") planSteps.Add((GoalKind.Farm, st.Where ?? ""));
            }
        }
        var pick = AIFarmPlotBook.Pick(AIBody.TileOf(F.O.pos), out var baseAt);
        bool InBase(int x, int y) => baseAt(new int2(x, y)) == pick.Index;
        string GroundName(int gid) => gid >= 0 && Enum.IsDefined(typeof(PugTilemap.Tileset), (PugTilemap.Tileset)gid) ? ((PugTilemap.Tileset)gid).ToString() : "";
        var g = AIBrain.Goal;
        return mem.CollectFarmTileFails(
            F.NowT,
            InBase,
            g != null && g.IsReal ? g.kind : GoalKind.None,
            g != null && g.IsReal ? (g.where ?? "") : "",
            planSteps,
            GroundName);
    }
}
