// BASEPLANGAME: 기지 설계 ①단계 B8a (design.md 2026-11-15-기지설계-1단계 9장 B8 줄, plan-b8.md 5장; AIBasePlan.cs — the game state —
// and its lines in S4's AIBaseArea.cs, AIBase.cs, AIBody). From the sources and on S4's runner with a fake clock: the switch rule
// (baseplan.off · baseplan-dig.off · baseplan-ground.off: no file = on) and its one reader, baseplan.off doing nothing (the S4
// lines byte for byte), the runner shared by kind (base_area's JudgeDo and log lines the same with the brain beside it), Drive's
// hand-off, the queue, the base moved (S4's T2 then brain.Moved), the read's look (B7 검수 꼭 1), basearea off (PlanOnly, the S1
// zone), switched off midway, the file rules, the notices and commands (검수 G-f: the seconds left told), no 85 % skip (a 429
// is a failed call), and the dig switch (HEAD 결정 5: the judge told it cannot dig, its digs not taken, no slot → stop).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class BasePlanGameTests
{
    public static void Run() { Switch(); OneReader(); OffSame(); KindSplit(); DriveText(); Queue(); Moved(); ReadLook(); AreaOff(); OffMidway(); OffFrozen(); AreaBack(); Files(); Notices(); BasePlanFlowTests.OnlyClaude(No85); DigOff(); Input14(); GearWired(); DemandOrder(); LedgerOut(); FarmWired(); StationSizeWired(); NearMoveWired(); PlaceUseWired(); TidyWired(); }

    // B10 (4.2 · 5.2): the farm_plan's read in the frame of its JudgeAct.Read (facts + fit → MapOf), the triggers in the 10 s block,
    // F5 behind the switch, the report "" with baseplan.off or no plan, the base_plan's farm lines from the record
    static void FarmWired()
    {
        string s = BasePlanSources.Farm, act = Body(BasePlanSources.Judge, "public static bool Act(World server, JudgeFlow flow, JudgeDo d, long now)"), read = Body(s, "static void FarmRead(World server, JudgeFlow flow, JudgeJob job, long now)");
        string frame = Body(BasePlanSources.World, "public static void Frame(World server, JudgeFlow flow)"), rp = Body(s, "static BasePlanRecord FarmRecordNow()");
        int gear = frame.IndexOf("_brain.Gear(rec, l, BestPick(server));", StringComparison.Ordinal), look = frame.IndexOf("_brain.FarmLook(rec, l, () => FarmSeenNow(server), NowMs, () => FirstFarmSoil(server, rec), UnixSec);", StringComparison.Ordinal), taken = frame.IndexOf("bool changed = _brain.TakeChanged();", StringComparison.Ordinal);
        string ab = NoComments(Src("AIBase.cs")), farm = NoComments(Src("AIFarm.cs"));
        Program.Check(act.Contains("if (d.Job.Kind == AIBasePlanFlow.FarmPlan) { FarmRead(server, flow, d.Job, now); return true; }") && !BasePlanSources.AllCode.Contains("MapOf((FarmPlanInput)null)")
                      && read.Contains("var jm = AIBasePlanFlow.MapOf(facts, fit);") && read.Contains("flow.MapRead(job, jm, now);") && read.Contains("AIFrameProf.S(\"baseplan.farm\")")
                      && gear > 0 && look > gear && taken > look
                      && rp.Contains("!CurrentWorldLoaded")
                      && Src("Core/AIReportWorld.cs").Contains("\\\"water_known\\\":{f.WaterKnown}{planPart}{tileFailsPart}{lastSeenPart}}}")
                      && !Src("Core/AIReportWorld.cs").Contains("plan_note")
                      && Regex.Matches(farm, @"AIBasePlan\.FarmReport").Count == 0 && Src("Core/AIReportFourZone.cs").Contains("AIReportWorld.FarmField(input.World, esc)")
                      && Regex.Matches(Src("AIReportGather.cs"), @"AIBasePlan\.FarmReportText\(").Count == 1 && Regex.Matches(Src("AIReportGather.cs"), @"AIBasePlan\.FarmFixNotesTake\(").Count == 1
                      && Body(s, "public static string FarmReportText(").Contains("var rec = FarmRecordNow();")
                      && Body(s, "public static List<string> FarmFixNotesTake(string meId)").Contains("return FarmRecordNow() == null ? null : AIFarmGroundFixRun.TakeNotes(meId);")
                      && Body(s, "public static void FarmFixNotesSettled(string meId, bool taken)").Contains("AIFarmGroundFixRun.NotesSettled(meId, taken);")
                      // B11 (6.2 PlanView): AIFarm reads the base design through these only (the plan, its widen line, the switch)
                      && Regex.Matches(farm, @"AIBasePlan\.(\w+)").Cast<Match>().All(m => new[] { "FarmPlanAt", "FarmPlanNow", "FarmWidenLine", "FarmZoneOnly", "FarmZoneRects", "On" }.Contains(m.Groups[1].Value))
                      && ab.Contains("if (a == \"밭\" && AIBasePlan.On) { AIBasePlan.FarmHostCommand(server, player, parts); return; }") && Regex.Matches(ab, @"AIBasePlan\.FarmHostCommand\(").Count == 1
                      && Body(BasePlanSources.Judge, "static BasePlanInput InputOf(AreaInput a, JudgeJob job, BasePlanLook look)").Contains("input.FarmLines.AddRange(AIFarmPlanFacts.PlanLines(rec.Farm));")
                      && Body(BasePlanSources.Judge, "static void Send(JudgeDo d)").Contains("d.Send.Map is FarmPlanJudgeMap fm && fm.Input != null ? AIFarmPlanRules.Prompt(fm.Input, fm.Fit)"),
            "BASEPLANGAME farm (B10): the farm_plan's Read makes the facts and fit this frame (MapOf, a design of the job's point only); FarmLook after Gear in the 10 s block, before the change is taken; '/ai base 밭' behind the switch; the farm report part \"\" with baseplan.off (the report as before); the base_plan's farm lines from the record; the send's prompt of a farm map");
        string fr = Body(s, "static Dictionary<(int x, int y), (ObjectID id, ObjectID harvest)> FarmZoneRead(World server, Entity player, BasePlanRecord rec, FarmFit fit)");
        Program.Check(fr.Contains("if (!tr.Ok) { fit.Known = false; fit.ZoneKnown = false; return crops; }") && Regex.Matches(fr, @"CellOf\(server, player, tr, ").Count == 2 && !Regex.IsMatch(fr, @"\.Loaded\(")
                      && Body(s, "static FarmGroundTable GroundTable(World server, Entity player)").Contains("if (_groundTable != null && _groundTable.Known) return _groundTable;"),
            "BASEPLANGAME farm (B10): the zone and region are read with the overlay's one cell read (no tile reader: the fit not known — nothing cut, the room 모름); the ground tables kept once known");
        // review-b10 확인 3 · 4 · 좋음 5 · 7 · 8 (the game side of the fixes; their rules are FARMPLAN's)
        string facts = Body(s, "static FarmPlanInput FarmFacts(World server, Entity player, BasePlanRecord rec, out FarmFit fit)");
        string sg = Body(s, "static List<string> SeedGround(ObjectID seed, FarmGroundTable table)"), gt = Body(s, "static FarmGroundTable GroundTable(World server, Entity player)");
        string now = Body(s, "static Dictionary<ObjectID, (int bag, int chest)> SeedsNow(World server, FarmGroundTable table, out Dictionary<string, (int chest, int bag, int host)> blocks)");
        var farmTree = RoslynRules.Parse("AIBasePlan.Farm.cs");
        var host = RoslynRules.FindMethod(farmTree, "FarmHostCommand");
        var ask = RoslynRules.FindMethod(farmTree, "FarmMemberAsk");
        var seen = RoslynRules.FindMethod(farmTree, "FarmSeenNow");
        var farmFacts = RoslynRules.FindMethod(farmTree, "FarmFacts");
        string seenNow = seen.ToFullString();
        bool manualSeeds = RoslynRules.HasCall(ask, "FarmSeenNow")
            && RoslynRules.OrderOk(host, n => RoslynRules.CallSpan(n, "FarmSeenNow"), n => RoslynRules.CallSpan(n, "Farm"))
            && RoslynRules.HasCall(seen, "ReadFarmSeeds") && RoslynRules.HasCall(seen, "AddPlanSeeds")
            && RoslynRules.HasCall(farmFacts, "ReadFarmSeeds") && RoslynRules.HasCall(farmFacts, "CanPlan");
        Program.Check(fr.Contains("if (!c.Loaded) { fit.Known = false; fit.ZoneKnown = false; continue; }") && fr.Contains("NoDig = noDig.Contains(c.TopTileset ?? \"\")")
                      && facts.Contains("if (_seedUnread.Contains(s)) fit.SeedUnknown.Add(s.ToString());") && facts.Contains("if (AIFarmPlanFacts.Settle(fit))")
                      && sg.Contains("if (bad1 || bad2) { _seedUnread.Add(seed);") && gt.Contains("if (bad) t.Failed = true;")
                      && now.Contains("foreach (var c in AIBase.BaseChests())") && now.Contains("!AIBasePlanPlace.InMain(") && !now.Contains("OwnChests()")
                      && seenNow.Contains("new FarmSeen { GroundOn = GroundOn }") && seenNow.Contains("seen.WantsField = true")
                      && manualSeeds && RoslynRules.HasCall(host, "FirstFarmHost"),
            "BASEPLANGAME farm (review-b10): a zone tile not loaded → the fit not known; ground the shovel cannot dig marked; a seed whose lists were not read and every seed empty → not known; a table list not read → the table not known; stock from bags and base chests, manual requests also check planted seeds; F6 sees the ground switch; '/ai base 밭 다시' with no seed says so and starts nothing");
        // the ground fix's block count: the wall block of each tileset read with its ground block; the host's bag apart (never usable,
        // words only); the fit's usable blocks summed in Core; F6's blocks to spare less the fix tiles still to do
        Program.Check(gt.Contains("if (lookup.TryGetValue((TileType.wall, (Tileset)ts), out ObjectDataCD wd) && wd.objectID != ObjectID.None) t.WallBlocks[name] = wd.objectID.ToString();")
                      && now.Contains("foreach (var w in table.WallBlocks.Values) blockSet.Add(w);") && now.Contains("if (isHost) Add(n, 0, 0, a); else Add(n, 0, a, 0);")
                      && now.Contains("if (host != Entity.Null && server.EntityManager.Exists(host)) bags.Add((host, true));")
                      && facts.Contains("AIFarmPlanFacts.SumBlocks(fit);") && seenNow.Contains("usable[ts] = (usable.TryGetValue(ts, out int u) ? u : 0) + n.chest + n.bag;")
                      && seenNow.Contains("var spare = AIFarmBeds.Spare(FixesLeft(rec), usable);") && !seenNow.Contains("n.host"),
            "BASEPLANGAME ground blocks (G1): the (wall, tileset) block read beside the ground block; the host's bag counted apart and left out of the usable blocks and F6's spare");
        // review-b10-fix 좋음 2: a failed table read is kept and read again 1 · 5 · 15 min later (not every 10 s look with an error line)
        int keptAt = gt.IndexOf("if (_groundFailed != null && tick < _groundRetryAt) return _groundFailed;", StringComparison.Ordinal), readAt = gt.IndexOf("var t = new FarmGroundTable();", StringComparison.Ordinal);
        Program.Check(keptAt > 0 && readAt > keptAt && gt.Contains("if (t.Failed || threw)") && gt.Contains("_groundFails == 1 ? 60_000L : _groundFails == 2 ? 5 * 60_000L : 15 * 60_000L")
                      && gt.Contains("_groundFailed = null; _groundFails = 0;"),
            "BASEPLANGAME farm (review-b10-fix 좋음 2): a failed ground table read is kept before the read and tried again 1 · 5 · 15 min later; a known table clears it");
    }

    // 14 (plan-b8 5장, B8b): the read's input — the facts taken in InputOf (the game thread, the frame section baseplan.tiles), KeepWall ·
    // UserWall not given (B4's rule draws them), the ledger from AIPlacedWallBook.Ledger (null while not read or broken: nothing dug) after
    // its gone walls are dropped, CraftableCatalog the read's catalogue, the dig facts made once by the Core rule (table lookups only: no
    // game call in a Func), PrevCode set on the worker thread from the last judged map (memory, else its file), Signal the brain's
    static void Input14()
    {
        string s = BasePlanSources.Judge;
        string input = Body(s, "static BasePlanInput InputOf(AreaInput a, JudgeJob job, BasePlanLook look)"), facts = Body(s, "static void FactsRead(BasePlanInput input, AreaInput a, JudgeJob job, World server, Entity player)");
        string done = Body(s, "static void ReadDone(JudgeFlow flow, JudgeJob job, AreaInput a)"), cell = Body(s, "static PlanCellRead CellOf(World server, Entity player, AITileReader tr, int x, int y)");
        int forget = facts.IndexOf("AIPlacedWallBook.ForgetGone(server);", StringComparison.Ordinal), ledger = facts.IndexOf("var ledger = AIPlacedWallBook.Ledger(_world);", StringComparison.Ordinal);
        int dig = facts.IndexOf("input.DigFacts = noDig != \"\" ? null : AIBasePlanFacts.DigFacts(ledger, remembered, rows, pick, immune, null, readOk);", StringComparison.Ordinal);
        int run = done.IndexOf("Task.Run(", StringComparison.Ordinal), prev = done.IndexOf("input.DigFacts.PrevCode = (x, y) => b.At(x, y);", StringComparison.Ordinal), map = done.IndexOf("return AIBasePlanFlow.MapOf(input, look, ask);", StringComparison.Ordinal);
        Program.Check(input.Contains("using (AIFrameProf.S(\"baseplan.tiles\")) Facts(input, a, job);") && input.Contains("Signal = _brain.SignalOf(job.BaseId)")
                      && !Regex.IsMatch(BasePlanSources.AllCode, @"\b(KeepWall|UserWall)\b") && forget > 0 && ledger > forget && dig > ledger && Regex.Matches(BasePlanSources.AllCode, @"AIBasePlanFacts\.DigFacts\(").Count == 1
                      && facts.Contains("input.CraftableCatalog = catalogue ? craftable.Count : -1;") && facts.Contains("var craftable = AIObjects.Craftable(server, player);")
                      && facts.Contains("AIBasePlanFacts.Overlay(input, tiles, crops, (x, y) => CellOf(server, player, tr, x, y), readOk)") && facts.Contains("AIBasePlanFacts.PlacedBy(input, st);")
                      && run > 0 && prev > run && map > prev && done.Contains("var b = before ?? Before(beforePath);") && Body(BasePlanSources.World, "static void Save(BasePlanJudgeMap judged)").Contains("_before[judged.Input.Area.baseId ?? Main] = judged.Input.Area;")
                      && cell.Contains("AIFarm.HoeableKnown(server, player, c.Top.tileset)") && cell.Contains("var r = new PlanCellRead { Loaded = tr.Loaded(p, out _) };"),
            "BASEPLANGAME input 14 (B8b): the facts in InputOf under baseplan.tiles, no KeepWall · UserWall, the ledger read after its gone walls drop and into the Core dig facts once, the read's catalogue, the overlay by CellOf (the hoe's list as AIFarm's), PlacedBy from the board, PrevCode on the worker thread (memory, else the judged map file), the signal the brain's");
        // the dig facts' Funcs are the Core rule's lookups: the game file builds no BaseDigFacts and no lambda over server for them
        // review-b8b 꼭 1: an assignment only (`PrevCode = `), not the test `PrevCode == null` on the same line
        Program.Check(!Regex.IsMatch(BasePlanSources.AllCode, @"\bnew BaseDigFacts\b|\bBaseDigFacts\b") && !Regex.IsMatch(BasePlanSources.AllCode, @"\b(MadeTileset|WallData|Explosive)\s*=\s*(\(|\w+\s*=>)") && Regex.Matches(BasePlanSources.AllCode, @"PrevCode\s*=(?!=)").Count == 1,
            "BASEPLANGAME input 14: no game call on the worker thread — AIBasePlan.cs sets no dig-fact Func itself (AIBasePlanFacts.DigFacts makes them from the tables)");
        // review-b8b 좋음 7 · 확인 3 · 좋음 5 (HEAD): the facts in one try — a throw judges with no facts (no overlay, no placed-by,
        // every object unknown, nothing dug); a part catalogue (building it threw) is not read (-1) and gives no dig facts; the tile
        // reader not ready gives no dig facts; the tiles whose layers were read go to the dig facts (ImmuneRead)
        string wrap = Body(s, "static void Facts(BasePlanInput input, AreaInput a, JudgeJob job)");
        int tryAt = wrap.IndexOf("try { FactsRead(input, a, job, server, player); }", StringComparison.Ordinal), noMember = wrap.IndexOf("player == Entity.Null) { Log(", StringComparison.Ordinal);
        int nd = facts.IndexOf("string noDig = !tr.Ok ? ", StringComparison.Ordinal);
        Program.Check(noMember > 0 && tryAt > noMember && wrap.Contains("input.Tiles.Clear(); input.PlacedBy.Clear(); input.CraftableCatalog = -1; input.DigFacts = null;")
                      && Regex.Matches(BasePlanSources.AllCode, @"\bFactsRead\(").Count == 3   /* 기지 넓히기 W2: DigInput reads the facts again for a dig job after a restart, in its own try */
                      && Body(BasePlanSources.Widen, "internal static BasePlanInput DigInput(World server, Entity player, BasePlanDig d)").Contains("try { using (AIFrameProf.S(\"baseplan.tiles\")) FactsRead(input, a, new JudgeJob { BaseId = Main }, server, player); }") &&facts.Contains("bool catalogue = AIObjects.CraftableComplete;") && nd > 0 && dig > nd
                      && facts.Contains(": !catalogue ? ") && facts.Contains("var readOk = new HashSet<(int x, int y)>();"),
            "BASEPLANGAME input 14 (review-b8b 좋음 7 · 확인 3 · 좋음 5): the facts read in one try (a throw → no overlay, no placed-by, every object unknown, nothing dug, the judgement goes on); a part catalogue → -1 and no dig facts; no tile reader → no dig facts; the read tiles → ImmuneRead");
        string obj = NoComments(Src("AIObjects.cs")), cat = Body(obj, "public static HashSet<ObjectID> Craftable(World server, Entity player)");
        Program.Check(cat.Contains("CraftableComplete = true;") && cat.Contains("catch (Exception e) { CraftableComplete = false;") && Body(obj, "public static void ClearMemory()").Contains("CraftableComplete = false;")
                      && cat.IndexOf("CraftableComplete = true;", StringComparison.Ordinal) < cat.IndexOf("try", StringComparison.Ordinal)
                      && Regex.IsMatch(cat, @"if \(q\.CalculateEntityCount\(\) == 1\)\s*\{[\s\S]*\}\s*else CraftableComplete = false;"),
            "BASEPLANGAME input 14 (review-b8b 확인 3 · review-b9 좋음 14): AIObjects marks its catalogue whole only when building it did not throw and the database bank was there once (a new world: not built)");
    }

    // the facility demand's order by the item's kind in the game data (AIBasePlanRules.DemandRank): chest > button station >
    // automatic process station > cooking pot > repair station; the judge's sort takes it first
    static void DemandOrder()
    {
        Program.Check(AIBasePlanRules.DemandRank(true, false, false, false) == 0 && AIBasePlanRules.DemandRank(false, true, false, false) == 4
                      && AIBasePlanRules.DemandRank(false, false, true, false) == 3 && AIBasePlanRules.DemandRank(false, false, false, true) == 2
                      && AIBasePlanRules.DemandRank(false, false, false, false) == 1,
            "BASEPLANGAME demand: chest 0, repair station 4, cooking pot 3, process station 2, any other (a button station) 1");
        int workbench = AIBasePlanRules.DemandRank(false, false, false, false), furnace = AIBasePlanRules.DemandRank(false, false, false, true);
        int copperBench = AIBasePlanRules.DemandRank(false, false, false, false), pot = AIBasePlanRules.DemandRank(false, false, true, false);
        Program.Check(workbench < furnace && copperBench < pot,
            "BASEPLANGAME demand: WoodenWorkBench (button) before Furnace (process), CopperWorkbench (button) before CookingPot (pot)");
        int pi = BasePlanSources.Judge.IndexOf("int Priority(ObjectID id)", StringComparison.Ordinal);
        string pr = pi < 0 ? "" : BasePlanSources.Judge.Substring(pi, BasePlanSources.Judge.IndexOf(';', pi) - pi);
        Program.Check(pr.Contains("AIBasePlanRules.DemandRank(AIBase.IsChestItem(server, id), id == AIFirstRepair.Station, AICook.IsPotItem(server, id), AISmelt.IsProcessStation(server, id))")
                      && !pr.Contains("\"WoodenWorkBench\"") && !pr.Contains("\"Furnace\"")
                      && BasePlanSources.Judge.Contains("int n = Priority(p.item).CompareTo(Priority(q.item));"),
            "BASEPLANGAME demand: the judge's demand sort keys on DemandRank of the game data kinds, no item names");
    }

    // B8b gear (impl-b7 'B8' 목록): every 10 s in the look, the members' best pickaxe to brain.Gear (a better one releases the stuck keys)
    static void GearWired()
    {
        string s = BasePlanSources.Judge, frame = Body(BasePlanSources.World, "public static void Frame(World server, JudgeFlow flow)"), best = Body(s, "static int BestPick(World server)");
        string owned = Body(s, "static int OwnedPick(World server, Entity player)");
        // B10: the same 10 s block also gives the farm plan's triggers (FarmLook) — after Gear, before the change is taken
        int look = frame.IndexOf("_brain.Look(rec, l, NowMs);", StringComparison.Ordinal), gear = frame.IndexOf("_gearAt = now + GearSec;\n                    _brain.Gear(rec, l, BestPick(server));", StringComparison.Ordinal);
        if (gear < 0) gear = frame.IndexOf("_gearAt = now + GearSec;\r\n                    _brain.Gear(rec, l, BestPick(server));", StringComparison.Ordinal);
        int taken = frame.IndexOf("bool changed = _brain.TakeChanged();", StringComparison.Ordinal);
        Program.Check(look > 0 && gear > look && taken > gear && BasePlanSources.World.Contains("GearSec = 10f"),
            "BASEPLANGAME gear (B8b): the look gives brain.Gear the best pickaxe every 10 s before the record's change is taken (a release is saved)");
        // review-b8b 확인 2 (HEAD): what the members in the world carry now — every working mining item (not the hand only), Bare + the
        // item's own MiningIncrease (no food or ring buff: not the player's summed conditions), no high-water of the world
        Program.Check(best.Contains("if (!AIPlayerSpikeMod.IsJoined(m)) continue;") && best.Contains("best = Math.Max(best, OwnedPick(server, p));") && !BasePlanSources.AllCode.Contains("_bestPick") && !BasePlanSources.AllCode.Contains("EstimateMiningDamage")
                      && owned.Contains("em.GetBuffer<ContainedObjectsBuffer>(player, true)") && owned.Contains("AIHandCapabilities.Mines(info.objectType.ToString(), item.objectID.ToString())")
                      && owned.Contains("PlayerController.ItemIsBroken(item.objectData)") && owned.Contains("int best = AIMiningData.Bare;")
                      && owned.Contains("AIMiningData.ItemMiningData(server, item.objectID, item.variation, out int bonus, out _, out _) && bonus > 0")
                      && owned.Contains("best = Math.Max(best, AIHandCapabilities.Gross(AIMiningData.Bare, bonus));") && !owned.Contains("EquippedObjectCD")
                      && Body(s, "static void FactsRead(BasePlanInput input, AreaInput a, JudgeJob job, World server, Entity player)").Contains("int pick = BestPick(server);"),
            "BASEPLANGAME gear (review-b8b 확인 2): the dig facts' and the gear look's pickaxe is the best working mining item the members in the world carry (its own MiningIncrease + Bare, no high-water, a member who left not counted)");
        // review-b9 확인 7 (HEAD): + the member's lasting MiningIncrease — the summed conditions less the timed ones (food, potions) and
        // less the hand's own item (counted per item above): skill, talents and worn gear count
        string lasting = Body(s, "static int LastingMining(World server, Entity player)");
        Program.Check(owned.Contains("int lasting = LastingMining(server, player);") && owned.Contains("return best + lasting;") && !owned.Contains("return best;")
                      && lasting.Contains("EntityUtility.GetConditionValue(ConditionID.MiningIncrease, player, server)") && lasting.Contains("em.GetBuffer<ConditionsBuffer>(player, true)")
                      && lasting.Contains("cb[i].condition.conditionData.conditionID == ConditionID.MiningIncrease") && lasting.Contains("em.GetComponentData<EquippedObjectCD>(player).containedObject")
                      && lasting.Contains("AIMiningData.ItemMiningData(server, held.objectID, held.variation, out int hb, out _, out _) && hb > 0") && lasting.Contains("return Math.Max(0, sum - timed - hand);") && lasting.Contains("return 0; }"),
            "BASEPLANGAME gear (review-b9 확인 7): each member's value adds its lasting MiningIncrease (skill · talents · worn gear: the summed conditions less the timed ConditionsBuffer ones and the hand's own item), a failed read 0 (the lower side)");
    }

    // ②단계 N5 (5.1 · 2.4 · H16): the two switches (on unless baseplan-near.off / baseplan-move.off; off with baseplan.off), read in
    // AIBasePlan alone; with both off the read sets nothing (the input and the ask are ①'s, the ledger not read); the board's chest inside
    // within 60 s; a material's group by its name until the chest sort's delegate is set; the near pairs and the moves logged on accept
    static void NearMoveWired()
    {
        // 3판 2.5: baseplan-near.off is gone with the near fill; the move switch stays
        string dir = Path.Combine("W", "AIPlayers"), near = Path.Combine(dir, "baseplan-near.off"), move = Path.Combine(dir, "baseplan-move.off"), off = Path.Combine(dir, "baseplan.off");
        Program.Check(AIBasePlanFlow.MoveOffFile == "baseplan-move.off" && AIBasePlanFlow.SwitchOn(dir, p => p == near, AIBasePlanFlow.MoveOffFile)
                      && !AIBasePlanFlow.SwitchOn(dir, p => p == move, AIBasePlanFlow.MoveOffFile) && !AIBasePlanFlow.SwitchOn(dir, p => p == off, AIBasePlanFlow.MoveOffFile),
            "BASEPLANGAME N5 switches: move on unless its own .off; off with baseplan.off (3판: no near switch)");
        string src = BasePlanSources.Judge;
        string facts = Body(src, "static void NearMoveFacts(BasePlanInput input)");
        int ret = facts.IndexOf("if (!input.Move) return;", StringComparison.Ordinal), led = facts.IndexOf("AIPlacedObjectBook.Ledger(_world)", StringComparison.Ordinal);
        int sw = facts.IndexOf("input.Move = MoveOn;", StringComparison.Ordinal);
        Program.Check(sw >= 0 && sw < ret && led > ret && facts.Contains("AIBasePlanMove.ChestFact(c, now)")
                      && !src.Contains("NearAsk(") && Body(src, "static BasePlanAsk AskOf(JudgeJob job, AreaInput a, BasePlanInput input = null)").Contains("RowKindOf = RowKinds(a, input),")
                      && Body(BasePlanSources.Placement, "public static string RowKindOf(string item, World server = null)").Contains("AICook.IsPotItem(server, id)")
                      && Regex.Matches(BasePlanSources.AllCode, @"\bNearOn\b").Count == 0 && Regex.Matches(BasePlanSources.AllCode, @"\bMoveOn\b").Count == 5   /* N7: MoveAskTick · HostSaid read it too; review-C 확인10: HostLine */
                      && Body(src, "static BasePlanInput InputOf(AreaInput a, JudgeJob job, BasePlanLook look)").Contains("NearMoveFacts(input);"),
            "BASEPLANGAME N5 wiring (3판): the move switch read here alone; off → nothing set (the ledger read only after); the board's chests; the row kinds read once at the read's end (no near switch, no use · group ask)");
        var c = new BoardChest { Opened = true, OpenedMs = 100_000, SeenMs = 100_000 }; c.Items["Wood"] = 5; c.Items["Stone"] = 2;
        var f1 = AIBasePlanMove.ChestFact(c, 150_000); var f2 = AIBasePlanMove.ChestFact(c, 170_001);
        var f3 = AIBasePlanMove.ChestFact(new BoardChest { Opened = false, SeenMs = 100_000 }, 100_000); var f4 = AIBasePlanMove.ChestFact(new BoardChest { Opened = true, OpenedMs = 100_000, SeenMs = 100_000 }, 120_000);
        Program.Check(f1.InnerKnown && f1.Inner == 7 && !f2.InnerKnown && !f3.InnerKnown && f4.InnerKnown && f4.Inner == 0 && AIBasePlanMove.ChestFact(null, 0) == null,
            "BASEPLANGAME N5 chest fact: the board's chest inside known only when opened within 60 s (7 items; 70 s → not known; not opened → not known; empty → 0)");
        // review-B 꼭1: an AI placed the chest (empty when placed, opened then), the host filled it by hand, a member only sees it now — SeenMs
        // new, OpenedMs old: the inside is not known (only an empty chest seen open within 60 s may move, Q2)
        var hostFilled = new BoardChest { Opened = true, OpenedMs = 100_000, SeenMs = 1_000_000 };
        var hf = AIBasePlanMove.ChestFact(hostFilled, 1_010_000);
        Program.Check(!hf.InnerKnown && hf.Inner == 0,
            "BASEPLANGAME chest fact (review-B 꼭1): an AI's chest the host filled by hand, seen now but last opened long ago — not known (never 'empty' from a stale opening)");
        Program.Check(AIBasePlanGroups.ByName("Wood") == "블록" && AIBasePlanGroups.ByName("WoodPlank") == "블록" && AIBasePlanGroups.ByName("CopperBar") == "광물" && AIBasePlanGroups.ByName("TinOre") == "광물"
                      && AIBasePlanGroups.ByName("HeartBerrySeed") == "음식" && AIBasePlanGroups.ByName("Fiber") == "재료" && AIBasePlanGroups.ByName(null) == "재료"
                      && AIBasePlanNear.MakeGroup(new[] { "블록", "블록", "광물" }) == "블록",
            "BASEPLANGAME N5 groups by name (until the chest sort's delegate): wood · plank → 블록, bar · ore → 광물, seed → 음식, the rest 재료; a workbench's recipe (wood ×2, copper) → 블록 (Q3-1)");
        string apply = Body(src, "static void Apply(JudgeDo d)");
        Program.Check(apply.Contains("if (accept && d.Verdict is BasePlanVerdict nv && nv.Moves.Count > 0)") && !apply.Contains("NearLine")
                      && apply.Contains("Log($\"move plan {m.Id} {m.Item} ent({m.EntX},{m.EntY}) → {m.To} owner={m.Owner} origin={m.Origin} state={m.State}\");"),
            "BASEPLANGAME N5 log (5.2 · 3판): on accept one 'move plan' line per move (no near pairs line)");
    }

    // review-B 꼭2 · 확인1: the place hook orders the slots by the item's use (a chest: its group from the bag; a station: its use) and a
    // station placed on a generic slot opens the chest slot beside it with its group — the near switch on only (off: ①'s order, nothing opened)
    static void PlaceUseWired()
    {
        string place = NoComments(Src("AIBasePlanPlace.cs")), plan = BasePlanSources.Placement;
        string pu = Body(plan, "public static string PlaceUse(World server, Entity player, ObjectID item)");
        Program.Check(place.Contains("string use = slots != null ? AIBasePlan.PlaceUse(server, player, item) : null;") && Regex.Matches(place, @"AIBasePlanSlots\.Ordered\([^\n]*, use(, dig: dig)?(, match: match)?(, near: NearSlotsFor\(server, item, slots\))?\)").Count == 3   /* 기지 넓히기 W2 (2.4): the third asks for a slot on tiles still to dig; near via NearSlotsFor */
                      && !place.Contains("AIBasePlanNear.Open(") && pu.Contains("RowKindOf(item.ToString(), server)") && pu.Contains("AIBase.IsChestItem(server, item) ? null"),
            "BASEPLANGAME place use (3판 2.5): the hook orders a station's slots by its row kind (a chest: none); no chest slot opened beside a station");
    }

    // ②단계 N8 · N9 (4.1 · 4.3~4.6): the move runner — taken in the brain's tick first (the brain waits while it runs), no new move in combat
    // or with the switch off (one going on goes on, put back), one a base; the skill wraps PickupSkill (to: null) and PlaceSkill, writes the
    // phase before striking, watches the neighbours before each strike tick, saves the character only in the carrier's own tick after the
    // bag +1 and after the placing; the filters (a moved object dropped, a carried one not deposited, tidied or placed elsewhere); the four
    // tables name 'basemove'; the host command and the three test commands
    static void TidyWired()
    {
        string run = NoComments(Src("AIBaseTidyRun.cs")), loop = NoComments(Src("AIBrain.Loop.cs"));
        int det = loop.IndexOf("if (AIDetonate.Locked) return;", StringComparison.Ordinal), own = loop.IndexOf("if (AIBaseTidyRun.Owns(server, player, now)) return;", StringComparison.Ordinal);
        int sd = loop.IndexOf("SelfDefence(server, player, now);", StringComparison.Ordinal), down = loop.IndexOf("if (hpNow <= 0)", StringComparison.Ordinal);
        int cs = loop.IndexOf("if (CombatScriptTick(server, player, now)) return;", StringComparison.Ordinal), goal = loop.IndexOf("goalDone = AIGoals.CheckDone(server, player, now);", StringComparison.Ordinal);
        string owns = Body(run, "public static bool Owns(World server, Entity player, float now)");
        Program.Check(det > 0 && sd > det && down > sd && goal > down && cs > goal && own > cs && own - cs < 900 && Regex.Matches(loop, @"AIBaseTidyRun\.").Count == 1
                      && owns.Contains("var (act, mv) = AIBasePlanMove.Tidy(rec, k, _nextLook);") && run.Contains("static readonly Dictionary<string, float> _nextLook") && !Regex.IsMatch(run, @"static float _nextLook")
                      && owns.Contains("Combat = AIBrain.InCombatNow || AIBrain.CombatModeOn, Down = hp <= 0") && owns.Contains("AIBody.Stop(server, player, now, \"기지 정리 잠시 멈춤(")
                      && owns.Contains("AIBasePlanMove.ClaimWhy(mv, BagRoom(server, player), sight, AIBasePlanMove.HostUsingNow(mv, HostUsing(mv), unix), UsedBy(mv))") && owns.IndexOf("AIBasePlanMove.ClaimWhy(", StringComparison.Ordinal) < owns.IndexOf("AIBasePlanMove.Claim(mv, Me, unix)", StringComparison.Ordinal),
            "BASEPLANGAME tidy run (review-D 꼭1 · 꼭4 · 꼭2): the hook stands after the self-defence, down, emergency, goal end and combat script lines (apart from the detonation lock line); Core's Tidy decides with a look clock for each member; a fight or a down lets the skill go (state kept); the waits are seen before the claim");
        string skill = Body(run, "public override bool Start(World server, Entity player, float now)"), tick = Body(run, "public override BodyInput Tick(World server, Entity player, float now)");
        int walk = skill.IndexOf("m.Phase = \"walk\";", StringComparison.Ordinal), nav = skill.IndexOf("_walk.Start(server, player, _stand, 0.45f, now, WalkPolicy);", StringComparison.Ordinal);
        int now1 = tick.IndexOf("switch (AIBasePlanMove.SkillNow(m,", StringComparison.Ordinal), sw = tick.IndexOf("switch (_ph)", StringComparison.Ordinal);
        int gate = tick.IndexOf("AIBasePlanMove.StrikeGate(m, true, itemThere, known, inner, AIBasePlanMove.HostUsingNow(m, AIBaseTidyRun.HostUsing(m), unix))", StringComparison.Ordinal), brk = tick.IndexOf("m.Phase = \"break\"; m.Bag0 = _bagBefore;", StringComparison.Ordinal);
        int hit = tick.IndexOf("AIBasePlanMove.NeighborHit(_hpBefore, AIBaseTidyRun.NeighbourHp(server, m))", StringComparison.Ordinal), ptick = tick.IndexOf("var bi = _pick.Tick(server, player, now);", StringComparison.Ordinal);
        int picked = tick.IndexOf("AIBasePlanMove.Picked(m, Me, unix);", StringComparison.Ordinal), save1 = tick.IndexOf("SaveChar(server, player, m, \"basemove picked\");", StringComparison.Ordinal);
        int placed = tick.IndexOf("AIBasePlanMove.Placed(rec, m, unix);", StringComparison.Ordinal), save2 = tick.IndexOf("SaveChar(server, player, m, \"basemove placed\");", StringComparison.Ordinal);
        string saveChar = Body(run, "void SaveChar(World server, Entity player, BasePlanMove m, string why)");
        Program.Check(walk > 0 && nav > walk && !skill.Contains("m.Phase = \"break\"") && skill.Contains("AIBasePlanMove.Recheck(m, sight, unix)") && skill.Contains("AIBasePlanMove.Stands(m,") && skill.Contains("have > m.Bag0")
                      && now1 > 0 && sw > now1 && hit > sw && gate > hit && brk > gate && ptick > brk && tick.IndexOf("if (gate != \"\")", gate, StringComparison.Ordinal) > gate && tick.IndexOf("if (gate != \"\")", gate, StringComparison.Ordinal) < brk && tick.Contains("if (!AIBasePlan.SaveSettled)") && tick.Contains("if (now - _breakAt < SaveWaitSeconds) return BodyInput.Idle;")
                      && picked > ptick && save1 > picked && placed > 0 && save2 > placed && tick.Contains("StartPick(server, player, now)")
                      && saveChar.Contains("if (AIAgent.Cur == null || AIAgent.Cur.Name != m.Carrier)") && saveChar.Contains("AICharacterStore.SaveFromServer(server, player, why);")
                      && Regex.Matches(run, @"AICharacterStore\.SaveFromServer\(").Count == 1 && !Regex.IsMatch(run, @"AIBasePlan\.Frame|AIBasePlanSet|AIBasePlanStore") && run.Contains("BasePlanRecord Rec => AIBasePlan.MoveRecordAny();"),
            "BASEPLANGAME tidy skill (4.3 · 4.4 · 4.6 · review-D 꼭3 · 꼭5 · 확인2 · 8 · 9): the recheck and a stand, then the walk to that stand (phase walk); every tick reads the record first (stop / put back); before every swing the gate, then break and the bag count written (no swing before the file is written, 10 s at most); the neighbours watched; carry then the character saved, placed then saved — in the carrier's own tick only");
        string pickupSrc = NoComments(Src("AIPickupSkill.cs"));
        Program.Check(pickupSrc.Contains("private readonly AIWalkStep _walk = new AIWalkStep();")
                      && pickupSrc.Contains("_walk.Active && _walk.HoldsDoor")
                      && pickupSrc.Contains("_walk.Step(server, player, now, out var dIn, arriveNow: true, holdSlot: _slot)")
                      && pickupSrc.Contains("_walk.Step(server, player, now, out var walkIn, arriveNow: o.swing, holdSlot: _slot,")
                      && pickupSrc.Contains("FinishWalkFail(_walk, \"다가가기 실패: \")")
                      && pickupSrc.Contains("AIBaseGuard.PickupStep(")
                      && NoComments(Src("Core/AIBaseGuard.cs")).Contains("public static PickupOut PickupStep("),
            "BASEPLANGAME tidy skill: PickupSkill uses AIWalkStep with HoldsDoor protection (o.swing, Collect, and o.place) and FinishWalkFail, wrapping AIBaseGuard.PickupStep");
        string gather = NoComments(Src("AIBrain.Candidates.Gather.cs")), share = NoComments(Src("AIShare.Tidy.cs")), place = NoComments(Src("AIBasePlanPlace.cs"));
        Program.Check(gather.Contains("if (AIBasePlan.MoveDropAt(t, it.id)) continue;") && NoComments(Src("AIShare.Deposits.cs")).Contains("n = Math.Min(n, Math.Max(0, bag - AIBasePlan.Carried(me, kv.Key)));")
                      && share.Contains("count - (keepCarried ? AIBasePlan.Carried(me, it) : 0)") && share.Contains("keepCarried: true")
                      && place.Contains("int carried = AIBasePlan.Carried(member, item.ToString());"),
            "BASEPLANGAME filters (4.6, 리팩토링 2B 경계): the lists that make steps leave the moved object out — another member's pickup of its drop, the deposit, the tidy, another placing; no bag rule changed");
        string actions = NoComments(Src("AIActions.cs"));
        Program.Check(actions.Contains("[\"basemove\"] = new AIAction { Make = c => new BaseMoveSkill(c.key.Substring(\"basemove:\".Length)) },")
                      && NoComments(Src("Core/AICandidateAssembler.cs")).Contains("case \"basemove\": return \"기지 정리\";"),
            "BASEPLANGAME basemove (HEAD 결정 5): the action is registered and labeled");
        string mhc = Body(BasePlanSources.Moves, "public static void MoveHostCommand(World server, Entity player, string[] parts)"), cmd = Body(BasePlanSources.Commands, "public static void Command(World server, Entity player, string[] parts)");
        Program.Check(mhc.Contains("sub == \"목록\"") && mhc.Contains("int.TryParse(sub, out int k)") && mhc.Contains("sub == \"취소\"") && mhc.Contains("AIBasePlanMove.Cancel(rec, UnixSec)")
                      && cmd.Contains("\"clock\", \"ore\", \"move\"") && cmd.Contains("case \"clock\":") && cmd.Contains("case \"ore\":") && cmd.Contains("case \"move\":") && cmd.Contains("AIBasePlanMove.Inject(rec,")
                      && NoComments(Src("AIBody.cs")).Contains("\"baseplan\","),
            "BASEPLANGAME commands (4.1 ④, HEAD 결정 2): '/ai <멤버> base 옮기기 목록 | 번호 | 취소 | 다시'; the test commands clock · ore · move under '/ai baseplan' (testcmds.on only)");
    }

    static string GitShow(string rev, string path)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git", $"show {rev}:{path}") { RedirectStandardOutput = true, UseShellExecute = false, WorkingDirectory = Repo.Root, StandardOutputEncoding = System.Text.Encoding.UTF8 };
        try { using (var p = System.Diagnostics.Process.Start(psi)) { string o = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return o.Replace("\r\n", "\n"); } } catch { return null; }
    }

    // ②단계 B-fix 1x1: the answer's ask takes the generic station slot size from the game — StationSizeOf the read's objects with the
    // same size reader the answer's slots use, worked out in AskOf (the read's end, game thread); no fixed size in the game file
    static void StationSizeWired()
    {
        string ask = Body(BasePlanSources.Judge, "static BasePlanAsk AskOf(JudgeJob job, AreaInput a, BasePlanInput input = null)");
        string done = Body(BasePlanSources.Judge, "static void ReadDone(JudgeFlow flow, JudgeJob job, AreaInput a)");
        Program.Check(ask.Contains("StationSize = AIBasePlanRules.StationSizeOf(a?.objects, sizeOf),") && ask.Contains("SizeOf = sizeOf,")
                      && done.Contains("var ask = AskOf(job, a, input);") && Regex.Matches(BasePlanSources.AllCode, @"\bAskOf\(").Count == 2 && !Regex.IsMatch(BasePlanSources.AllCode, @"StationSize\s*=\s*\(\s*\d"),
            "BASEPLANGAME B-fix 1x1: AskOf sets the generic station slot size from the game (StationSizeOf the read's objects, the answer's own size reader), called once at the read's end; no fixed size in AIBasePlan.cs");
    }

    // B8b (plan-b8 1.1 (마)): leaving the world writes the placed-wall ledger's waiting batch at once — with the base design off too
    static void LedgerOut()
    {
        string left = Body(BasePlanSources.World, "public static void Left(string why)");
        int flush = left.IndexOf("AIPlacedWallBook.FlushNow();", StringComparison.Ordinal), ret = left.IndexOf("if (_brain == null && _req == null) return;", StringComparison.Ordinal);
        string book = NoComments(Src("AIPlacedWallBook.cs"));
        Program.Check(flush > 0 && ret > flush && book.Contains("public static void FlushNow()") && Body(book, "public static void ForgetGone(World server)").Contains("Gone(server, book, \" at the base design's read\") > 0 && _read")
                      && Regex.Matches(book, @"\bGone\(server, book, ").Count == 3,
            "BASEPLANGAME ledger (B8b): Left writes the ledger's waiting batch first (whatever the base design's state); the map read drops the ledger's gone walls by the same rule as Note (one clock, one reader) and saves");
        // review-b8b 좋음 8 (HEAD): basearea.off and baseplan.off both in — Left is not reached; S4's frame tells the book every frame
        // whether a world is hosted, first thing (before its leave line and its off line), and hosted → not writes the batch at once
        string aframe = Body(Area, "public static void Frame(bool hosted, World server)");
        int hf = aframe.IndexOf("AIPlacedWallBook.HostedFrame(hosted && server != null && server.IsCreated, server);", StringComparison.Ordinal);
        int leaveAt = aframe.IndexOf("if (!hosted || server == null || !server.IsCreated) { if (_world != null) Leave(", StringComparison.Ordinal), offAt = aframe.IndexOf("if (!on && !_used) return;", StringComparison.Ordinal);
        string hosted = Body(book, "public static void HostedFrame(bool hosted, World server)");
        Program.Check(hf > 0 && leaveAt > hf && offAt > hf && hosted.Contains("if (_hosted && !hosted) { FlushNow(); _hostWatch.Clear(); }") && hosted.Contains("_hosted = hosted;"),
            "BASEPLANGAME ledger (review-b8b 좋음 8): the ledger's waiting batch is written at once on leaving the world with both switches off too (S4's frame → AIPlacedWallBook.HostedFrame, hosted → not)");
    }

    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal);
        if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int j = b; j < src.Length; j++) { if (src[j] == '{') depth++; else if (src[j] == '}' && --depth == 0) return src.Substring(i, j - i + 1); }
        return "";
    }
    static string Area => NoComments(Src("AIBaseArea.cs"));

    // 1: the Core rule on a fake file set
    static void Switch()
    {
        string dir = Path.Combine("W", "AIPlayers"), off = Path.Combine(dir, "baseplan.off"), dig = Path.Combine(dir, "baseplan-dig.off"), ground = Path.Combine(dir, "baseplan-ground.off"), oldOn = Path.Combine(dir, "baseplan.on");
        var looked = new List<string>();
        bool none = AIBasePlanFlow.SwitchOn(dir, p => { looked.Add(p); return false; });
        Program.Check(none && looked.Count == 1 && looked[0] == off && AIBasePlanFlow.OffFile == "baseplan.off" && AIBasePlanFlow.DigOffFile == "baseplan-dig.off" && AIBasePlanFlow.GroundOffFile == "baseplan-ground.off" && AIBasePlanFlow.OffPath(dir) == off && AIBasePlanFlow.OffPath(dir, AIBasePlanFlow.DigOffFile) == dig,
            "BASEPLANGAME switch (고침 4 결정 5): no switch file → on; the one file looked at is AIPlayers\\baseplan.off");
        looked.Clear();
        bool old = AIBasePlanFlow.SwitchOn(dir, p => { looked.Add(p); return p == oldOn; });
        Program.Check(old && !looked.Contains(oldOn) && !AIBasePlanFlow.SwitchOn(dir, p => p == off) && !AIBasePlanFlow.SwitchOn(dir, p => p == off || p == oldOn),
            "BASEPLANGAME switch: an old baseplan.on → on (not looked at); baseplan.off there → off");
        Func<string, bool> digOnly = p => p == dig, groundOnly = p => p == ground, mainOff = p => p == off;
        Program.Check(AIBasePlanFlow.SwitchOn(dir, p => false, AIBasePlanFlow.DigOffFile) && !AIBasePlanFlow.SwitchOn(dir, digOnly, AIBasePlanFlow.DigOffFile) && AIBasePlanFlow.SwitchOn(dir, digOnly)
                      && AIBasePlanFlow.SwitchOn(dir, digOnly, AIBasePlanFlow.GroundOffFile) && !AIBasePlanFlow.SwitchOn(dir, groundOnly, AIBasePlanFlow.GroundOffFile) && AIBasePlanFlow.SwitchOn(dir, groundOnly, AIBasePlanFlow.DigOffFile)
                      && !AIBasePlanFlow.SwitchOn(dir, mainOff, AIBasePlanFlow.DigOffFile) && !AIBasePlanFlow.SwitchOn(dir, mainOff, AIBasePlanFlow.GroundOffFile),
            "BASEPLANGAME switch: digging · the ground fix are on unless their own .off (the main switch stays on with them) — and off with baseplan.off");
        Program.Check(!AIBasePlanFlow.SwitchOn(dir, p => throw new IOException("x")) && !AIBasePlanFlow.SwitchOn(dir, null) && !AIBasePlanFlow.SwitchOn(dir, p => throw new IOException("x"), AIBasePlanFlow.DigOffFile),
            "BASEPLANGAME switch: a look that throws (or nothing to look with) → off (the game's AIFileFlags.Exists does not throw: a failed look → on)");
    }

    // 2: the one reader
    static void OneReader()
    {
        string s = BasePlanSources.World;
        bool reader = s.Contains("static string SwitchDir") && s.Contains("_switchDir = Path.Combine(root, \"AIPlayers\");")
                      && s.Contains("public static bool On { get { try { return AIBasePlanFlow.SwitchOn(SwitchDir, AIFileFlags.Exists); } catch { return false; } } }")
                      && s.Contains("public static bool DigOn { get { try { return AIBasePlanFlow.SwitchOn(SwitchDir, AIFileFlags.Exists, AIBasePlanFlow.DigOffFile); } catch { return false; } } }")
                      && s.Contains("public static bool GroundOn { get { try { return AIBasePlanFlow.SwitchOn(SwitchDir, AIFileFlags.Exists, AIBasePlanFlow.GroundOffFile); } catch { return false; } } }")
                      && Regex.Matches(BasePlanSources.AllCode, @"AIFileFlags\.Exists").Count == 4;   // ②단계 N5: MoveOn (NearMoveWired); 3판: no NearOn
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var odd = new List<string>();
        foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(f), code = NoComments(File.ReadAllText(f));
            if (Regex.IsMatch(code, @"baseplan\.on\b")) odd.Add(name + ": baseplan.on");
            if (name != "AIBasePlanFlow.cs" && Regex.IsMatch(code, "\"baseplan(-dig|-ground|-near|-move)?\\.off\"")) odd.Add(name + ": a file name");
            if (name != "AIBasePlan.cs" && name != "AIBasePlanFlow.cs" && Regex.IsMatch(code, @"\bAIBasePlanFlow\s*\.\s*(?:SwitchOn|OffPath|OffFile|DigOffFile|GroundOffFile)\b")) odd.Add(name + ": the switch read");
        }
        Program.Check(reader && odd.Count == 0,
            $"BASEPLANGAME one reader (plan-b8 3장): AIBasePlan.On · DigOn · GroundOn are the only switch reads (Core SwitchOn on AIFileFlags.Exists); the file names in Core alone; no baseplan.on in code — {string.Join(" | ", odd)}");
    }

    // 3: baseplan.off — no file, no call, no kind, no log; S4's lines byte for byte; the ledger always on
    static void OffSame()
    {
        string a = Area, s = BasePlanSources.World;
        string frame = Body(a, "public static void Frame(bool hosted, World server)");
        int plan = frame.IndexOf("if (!on && !_used && (AIBasePlan.Wanted || AIBasePlan.Live)) { PlanOnly(server, w); return; }", StringComparison.Ordinal), off = frame.IndexOf("if (!on && !_used) return;", StringComparison.Ordinal);
        int pf = frame.IndexOf("AIBasePlan.Frame(server, _flow);", StringComparison.Ordinal), first = frame.IndexOf("if (on && !_t1Done) First();", StringComparison.Ordinal), drive = frame.IndexOf("try { Drive(server); }", StringComparison.Ordinal);
        Program.Check(plan > 0 && off > plan && pf > first && first > off && drive > pf && Regex.Matches(frame, @"AIBasePlan\.").Count == 3,
            "BASEPLANGAME off (S4 Frame): the PlanOnly line stands before S4's off line (that line's words and place as before), the brain's frame after T1 and before Drive");
        string pframe = Body(s, "public static void Frame(World server, JudgeFlow flow)");
        int on = pframe.IndexOf("bool on = On;", StringComparison.Ordinal), gate = pframe.IndexOf("if (!on && !_used) { if (_brain != null && !OffRestoring()) Off(); return; }", StringComparison.Ordinal);
        int world = pframe.IndexOf("AIPlayerSpikeMod.WorldId", StringComparison.Ordinal), load = pframe.IndexOf("EnsureLoaded(", StringComparison.Ordinal), enter = pframe.IndexOf("Enter(w, flow)", StringComparison.Ordinal);
        Program.Check(on > 0 && gate > on && world > gate && load > gate && enter > gate && s.Contains("public static bool Wanted => _used || On;")
                      && Regex.IsMatch(Body(s, "public static void BaseMoved(int x, int y)"), @"^\s*public static void BaseMoved\(int x, int y\)\s*\{\s*if \(_brain == null \|\| _set == null\)\s*\{\s*if \(On \|\| _used\) Log\(")
                      && Regex.Matches(BasePlanSources.AllCode, @"AIBasePlanStore\.TryLoad\(").Count == 1 && Body(s, "static bool EnsureLoaded(float now)").Contains("AIBasePlanStore.TryLoad(")
                      && Regex.Matches(BasePlanSources.AllCode, @"\bEnsureLoaded\(").Count == 3 && Body(BasePlanSources.Commands, "public static void Command(").Contains("EnsureLoaded(") && Regex.Matches(BasePlanSources.AllCode, @"new BasePlanBrain\(").Count == 1,
            "BASEPLANGAME off (AIBasePlan): Frame returns at its first line with baseplan.off and no test command (the brain dropped when there was one) — before the world, the file, the brain (the kinds' Register); BaseMoved with no brain does nothing (no log line with baseplan.off; review-b8a 꼭 1: the next look stops the old point's jobs); base-plan.json read in one place, reached past the switch or by a test command");
        string pump = Body(BasePlanSources.Judge, "public static void Pump(JudgeFlow flow, long now)");
        Program.Check(Regex.IsMatch(pump, @"\{\s*if \(_req != null && _req\.isDone\) Replied\(flow, now\);\s*if \(_build != null && _build\.IsCompleted\)") && !Regex.IsMatch(pump, @"\bLog\("),
            "BASEPLANGAME off (Pump): nothing but its own request and map build — both null with baseplan.off from the start");
        string ab = NoComments(Src("AIBase.cs"));
        Program.Check(ab.Contains("if (a == \"설계\" && AIBasePlan.On) { AIBasePlan.HostCommand(server, player, parts); return; }") && Regex.Matches(ab, @"AIBasePlan\.HostCommand\(").Count == 1 && !ab.Contains("AIBasePlan.HostHelp"),
            "BASEPLANGAME off ('/ai base'): '/ai base 설계' reaches the base design only with the switch on — off, the list as before (the help line unchanged)");
        string place = NoComments(Src("AIPlace.cs")), book = NoComments(Src("AIPlacedWallBook.cs"));
        // ②단계 N8 (4.5): AIPlace names the base design only for MovedOrigin (three confirms) — false with baseplan.off from the start (no state:
        // _set null); review-D 꼭3: while baseplan.off puts a struck object back (OffRestoring keeps the state) a person's is written as a person's
        Program.Check(place.Contains("AIPlacedWallBook.Note(server, _item, _spot.anchor);") && Regex.Matches(place, @"\bAIBasePlan\.(?!MovedOrigin\(|WallAccess\()").Count == 0 && Regex.Matches(place, @"\bAIBasePlan\.MovedOrigin\(").Count == 3
                      && Body(BasePlanSources.Moves, "static void MoveRecords()").Contains("!CurrentWorldLoaded") && Body(BasePlanSources.Moves, "static void MoveRecords()").Contains("if (_mrAny == null || !On) return;")
                      && Body(BasePlanSources.Moves, "public static bool MovedOrigin(Unity.Mathematics.int2 tile, ObjectID item)").Contains("AIBasePlanMove.MovedOrigin(MoveRecordAny(), tile.x, tile.y, item.ToString())") && !Regex.IsMatch(book, @"AIBasePlan\.|baseplan"),
            "BASEPLANGAME off (설계 2.1): the placed-wall ledger line is as before and behind no switch (written with baseplan.off too)");
    }

    // a stand-in for Drive's loop: base_area's JudgeDo to A, the others to B (true: a read started — the loop ends)
    static List<string> Loop(JudgeFlow f, JudgeKind area, long now, Action<JudgeDo> onArea, Func<JudgeDo, bool> onPlan)
    {
        var done = new List<string>();
        for (int i = 0; i < 4; i++)
        {
            var d = f.Tick(now, () => new List<LoadCircle> { new LoadCircle(0, 0, 300f, 250f, 200f) });
            if (d.Act == JudgeAct.None) break;
            done.Add(d.Job.Kind.Name + ":" + d.Act);
            if (d.Job.Kind != area) { if (onPlan(d)) break; continue; }
            onArea(d);
            if (d.Act == JudgeAct.Read) break;
        }
        return done;
    }

    // 4: one runner, two set-ups — base_area's order and log lines the same with the brain beside it
    static void KindSplit()
    {
        List<string> Run(bool brain, out List<string> log, out List<string> acts)
        {
            var f = new JudgeFlow(); var l = new List<string>(); f.Log = x => l.Add(x);
            var area = AIBaseAreaFlow.BaseArea(); f.Register(area);
            if (brain) new BasePlanBrain(f) { Log = x => l.Add(x) };
            l.Clear();
            var a = BaseAreaTests.BusyMap(); var m = AIBaseAreaMap.Build(a);
            long now = 10_000_000; acts = new List<string>(); var got = acts;
            f.Trigger(area, "base", 0, 0, JudgeWhy.First, now);
            for (int k = 0; k < 400; k++, now += 1000)
                got.AddRange(Loop(f, area, now, d =>
                {
                    if (d.Act == JudgeAct.Read) f.MapRead(d.Job, AIBaseAreaFlow.MapOf(a, m), now);
                    else if (d.Act == JudgeAct.Send) f.Replied(d.Send, new JudgeReply { Http = 0, TimedOut = true, Detail = "no reply" }, now);
                }, d => throw new InvalidOperationException("a base_plan JudgeDo with no base_plan trigger")));
            log = l;
            return got;
        }
        var a0 = Run(false, out var l0, out _); var a1 = Run(true, out var l1, out _);
        Program.Check(a0.Count > 3 && a0.SequenceEqual(a1) && l0.SequenceEqual(l1) && a0.Contains("base_area:StandIn"),
            $"BASEPLANGAME by kind (plan-b8 5장 4): the same base_area script (T1 → read → send → failed → stand-in → 1 min) on the runner with and without the brain gives the same JudgeDo order and log lines byte for byte ({string.Join(" ", a0.Take(6))} … {a0.Count})");
        // the split itself: a base_plan job goes to B only
        var w = new BasePlanFlowTests.W("llm");
        var ar = BasePlanFlowTests.FindArea(w);
        w.B.Look(null, w.Look, w.Now);
        var toA = new List<string>(); var toB = new List<string>();
        var got2 = new List<string>();
        for (int k = 0; k < 30 && toB.Count == 0; k++) { got2 = Loop(w.F, ar, w.Now, d => toA.Add(d.Act.ToString()), d => { toB.Add(d.Job.Kind.Name + ":" + d.Act); return d.Act == JudgeAct.Read; }); w.Pass(1000); }
        Program.Check(toA.Count == 0 && toB.Count == 1 && toB[0] == "base_plan:Read" && got2.Count == 1,
            $"BASEPLANGAME by kind: a base_plan job's JudgeDo goes to the base design (B), none to base_area's path; its read ends the frame's loop ({string.Join(" ", got2)})");
    }

    // 5: Drive's text
    static void DriveText()
    {
        string a = Area;
        string drive = Body(a, "static void Drive(World server)");
        int pump = drive.IndexOf("AIBasePlan.Pump(_flow, now);", StringComparison.Ordinal), loop = drive.IndexOf("for (int i = 0; i < ActsAFrame; i++)", StringComparison.Ordinal);
        int hand = drive.IndexOf("if (d.Job.Kind != Kind) { if (AIBasePlan.Act(server, _flow, d, now)) break; continue; }", StringComparison.Ordinal), read = drive.IndexOf("if (d.Act == JudgeAct.Read) { StartRead(server, d.Job, now); break; }", StringComparison.Ordinal);
        int none = drive.IndexOf("if (d.Act == JudgeAct.None) break;", StringComparison.Ordinal);
        Program.Check(pump > drive.IndexOf("_flow.MapRead(job, t.Result, now);", StringComparison.Ordinal) && loop > pump && hand > none && read > hand
                      && drive.Contains("else if (d.Act == JudgeAct.Send) Send(d);") && drive.Contains("else Apply(d);") && drive.Contains("_flow.Unread(job, now, \"map not built\", JudgeFlow.UnreadLongMs);")
                      && Regex.Matches(drive, @"AIBasePlan\.").Count == 2,
            "BASEPLANGAME Drive (6.8): the base design's pump before the Tick loop; a JudgeDo of another kind is handed on before S4's Read line; S4's Read · Send · Apply lines and the 'map not built' wait as they were");
        string act = Body(BasePlanSources.Judge, "public static bool Act(World server, JudgeFlow flow, JudgeDo d, long now)");
        Program.Check(act.Contains("StartRead(server, flow, d.Job, now);\n                return true;") && act.Contains("Send(d);\n                return false;") && act.Contains("if (mine) Apply(d);"),
            "BASEPLANGAME Act: Read → true (one read start a frame whatever the kind), Send · Accept · StandIn → false (the loop goes on)");
    }

    // 6: the line shared — base_plan waits while base_area goes; base_area > base_plan > farm_plan
    static void Queue()
    {
        var w = new BasePlanFlowTests.W("llm");
        var area = BasePlanFlowTests.FindArea(w);
        w.B.Look(null, w.Look, w.Now);
        w.F.Trigger(area, "base", 0, 0, JudgeWhy.First, w.Now);
        var a = BaseAreaTests.BusyMap(); var am = AIBaseAreaMap.Build(a);
        var d = w.Until(30_000);
        bool areaFirst = d.Act == JudgeAct.Read && d.Job.Kind == area;
        var s = JudgeDo.Nothing;
        for (int k = 0; k < 4 && d.Act == JudgeAct.Read && d.Job.Kind == area; k++)
        {
            w.F.MapRead(d.Job, AIBaseAreaFlow.MapOf(a, am), w.Now);
            s = w.Tick();
            if (s.Act == JudgeAct.Send) break;
            d = w.Until(30_000);
        }
        var waiting = w.Until(60_000);
        Program.Check(areaFirst && s.Act == JudgeAct.Send && s.Job.Kind == area && waiting.Act == JudgeAct.None && w.F.InFlight == s.Send,
            "BASEPLANGAME queue (6.8): base_area first; while its request goes, base_plan waits (one request a world)");
        w.F.Replied(s.Send, new JudgeReply { Http = 0, TimedOut = true, Detail = "x" }, w.Now);
        var sd = w.Tick();
        var next = w.Until(30_000);
        Program.Check(sd.Act == JudgeAct.StandIn && next.Act == JudgeAct.Read && next.Job.Kind == AIBasePlanFlow.BasePlan,
            "BASEPLANGAME queue: once base_area rests, base_plan is read next");
    }

    // 7: the base moved — S4's T2 (kind null) then brain.Moved
    static void Moved()
    {
        var w = new BasePlanFlowTests.W("llm");
        var area = BasePlanFlowTests.FindArea(w);
        var rec = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0 };
        rec.Digs.Add(new BasePlanDig { Id = "d1", State = BasePlanDig.Doing });
        w.Set.Put(rec);
        rec.Zones.Add(new BasePlanZone { Id = "craft", Kind = "craft" });
        w.Look.X = 0; w.Look.Y = 0;
        // a base_plan judgement on its way (P5)
        w.B.Host(rec, w.Look, w.Now);
        var s = BasePlanFlowTests.ReadSend(w);
        w.F.Trigger(area, "base", 30, 5, JudgeWhy.Moved, w.Now);                 // AIBaseArea.BaseMoved (S4 T2)
        int ended = w.B.Moved(rec, "base", w.Unix);                             // AIBasePlan.BaseMoved
        w.Pass(3000);
        if (s != null) w.F.Replied(s, BasePlanFlowTests.Ok(s, BasePlanFlowTests.Answer()), w.Now);
        bool late = w.Logged("next=Late");
        bool onlyArea = w.F.Jobs.Count == 1 && w.F.Jobs[0].Kind == area && w.F.Jobs[0].X == 30;
        w.Look.X = 30; w.Look.Y = 5; w.Look.AreaRev = 2;
        var p2 = w.B.Look(rec, w.Look, w.Now);
        Program.Check(s != null && late && onlyArea && ended == 0 && rec.Digs[0].State == BasePlanDig.Stopped && rec.Digs[0].StopWhy == BasePlanDig.Moved && w.F.Gen("base_plan", "base") >= 2
                      && (p2 == JudgeTrig.Queued || p2 == JudgeTrig.Later) && w.F.Jobs.Any(j => j.Kind == AIBasePlanFlow.BasePlan && j.Why == JudgeWhy.HostAgain && j.X == 30),
            $"BASEPLANGAME moved (2장 (나)): S4's T2 ends the base_plan job (its answer comes back late), brain.Moved then bumps again (no harm) and stops the open dig job (moved); the next look designs the new point with P2's host gap ({p2})");
        // basearea off: S4 ends nothing — brain.Moved alone
        var w2 = new BasePlanFlowTests.W("llm");
        w2.B.Host(null, w2.Look, w2.Now);
        int e2 = w2.B.Moved(null, "base", w2.Unix);
        Program.Check(e2 == 1 && !w2.B.Pending(AIBasePlanFlow.BasePlan, "base"),
            "BASEPLANGAME moved: with basearea off (S4's BaseMoved does nothing) brain.Moved ends the base design's judgement itself");
        string ab = NoComments(Src("AIBase.cs"));
        int s4 = ab.IndexOf("if (act == AIWorldBaseRules.MoveMain) { try { AIBaseArea.BaseMoved(", StringComparison.Ordinal), bp = ab.IndexOf("if (act == AIWorldBaseRules.MoveMain) { try { AIBasePlan.BaseMoved(core ? 0 : at.x, core ? 0 : at.y); } catch (Exception e) { AIPlayerSpikeMod.LogError(\"baseplan: base moved failed\", e); } }", StringComparison.Ordinal);
        Program.Check(s4 > 0 && bp > s4 && bp - s4 < 400 && Regex.Matches(ab, @"AIBasePlan\.BaseMoved\(").Count == 1,
            "BASEPLANGAME moved (AIBase.cs): the base design's line right after S4's, both on MoveMain");
    }

    // 8: the read's look (B7 검수 꼭 1) — taken in the read's end with the range, handed to MapOf; none elsewhere
    static void ReadLook()
    {
        string s = BasePlanSources.Judge;
        string done = Body(s, "static void ReadDone(JudgeFlow flow, JudgeJob job, AreaInput a)"), input = Body(s, "static BasePlanInput InputOf(AreaInput a, JudgeJob job, BasePlanLook look)");
        int look = done.IndexOf("var look = LookNow();", StringComparison.Ordinal), inp = done.IndexOf("var input = InputOf(a, job, look);", StringComparison.Ordinal), run = done.IndexOf("Task.Run(", StringComparison.Ordinal);
        Program.Check(look > 0 && inp > look && run > inp && done.Contains("return AIBasePlanFlow.MapOf(input, look, ask);") && input.Contains("AIBaseArea.Range(job.BaseId)") && input.Contains("input.Range = new HashSet<(int x, int y)>(r.Inside);")
                      && Regex.Matches(BasePlanSources.AllCode, @"AIBasePlanFlow\.MapOf\(input").Count == 1 && !Body(s, "static void Send(JudgeDo d)").Contains("LookNow") && input.Contains("Signal = _brain.SignalOf(job.BaseId)") && BasePlanSources.World.Contains("BaseId = Main ?? \"base\""),
            "BASEPLANGAME read (꼭 1): the look and S4's inside taken in the one frame the read ends (copies for the worker thread), handed to MapOf; the send makes no look; the signal pending is the brain's; the look's base id is never null (검수 G-a)");
        var m = AIBasePlanFlow.MapOf(BasePlanMapTests.Room(), null);
        Program.Check(!m.CanJudge && m.Why == "읽은 때의 기지 범위 모름", "BASEPLANGAME read: a read with no look is not judged (B7 MapOf)");
    }

    // 9: basearea off, the base design on — PlanOnly; the S1 zone taken as there, a map with none not judged
    static void AreaOff()
    {
        string a = Area;
        string po = Body(a, "static void PlanOnly(World server, string w)");
        Program.Check(po.Contains("if (_world == null) Enter(w);") && po.Contains("_flow.Bump(Kind.Name, null, \"basearea off\");") && po.Contains("AIBasePlan.Frame(server, _flow);") && po.Contains("Drive(server)")
                      && !Regex.IsMatch(po, @"EnsureLoaded|First\(|LookAsks|Watch\(|_server =") && Body(a, "static void Enter(string w)").Contains("\" (basearea.off: the runner for the base design only)\""),
            "BASEPLANGAME basearea off (PlanOnly): the world entered and the runner driven — base-areas.json not read, no T1, no question, no watch; a base_area job left ends");
        string done = Body(BasePlanSources.Judge, "static void ReadDone(JudgeFlow flow, JudgeJob job, AreaInput a)");
        Program.Check(done.Contains("if (s1 && AIBaseAreaMap.Build(a).BaseZone < 0) return new JudgeMap { CanJudge = false, Why = \"기지 지점 구역 없음(S1 지도)\" };") && Body(BasePlanSources.World, "public static BasePlanLook LookNow()").Contains("S1Zone = !areaOn"),
            "BASEPLANGAME basearea off (HEAD 결정 4): the look takes the S1 zone as there; the read's map with no base-point zone is not judged");
        var w = new BasePlanFlowTests.W();
        w.Look.AreaOn = false; w.Look.AreaSource = null; w.Look.S1Zone = true; w.Look.InRange = null;
        var tr = w.B.Look(null, w.Look, w.Now);
        var d = w.Until(30_000);
        bool read = d.Act == JudgeAct.Read && d.Job.Kind == AIBasePlanFlow.BasePlan;
        if (read) w.F.MapRead(d.Job, new JudgeMap { CanJudge = false, Why = "기지 지점 구역 없음(S1 지도)" }, w.Now);
        var calls = new List<JudgeAct>();
        for (int i = 0; i < 3 && read; i++)
        {
            var n = w.Until(20 * 60_000);
            calls.Add(n.Act);
            if (n.Act == JudgeAct.Read) w.F.MapRead(n.Job, new JudgeMap { CanJudge = false, Why = "기지 지점 구역 없음(S1 지도)" }, w.Now);
        }
        Program.Check(tr == JudgeTrig.Queued && read && calls.All(c => c != JudgeAct.Send) && w.F.CallsInHour(w.Now) == 0 && w.Logged("cannot judge") && w.Logged("resting"),
            $"BASEPLANGAME basearea off: P1 on the S1 zone; a map with no base zone is not judged — read again at 10 s → 1 · 5 · 15 min, no call ({string.Join(",", calls)})");
    }

    // 10: switched off midway and on again
    static void OffMidway()
    {
        var w = new BasePlanFlowTests.W("llm");
        w.B.Look(null, w.Look, w.Now);
        var s = BasePlanFlowTests.ReadSend(w);
        int g0 = w.F.Gen("base_plan", "base");
        // AIBasePlan.Off: the two kinds bumped (an answer on its way late), the brain dropped
        int ended = w.F.Bump(AIBasePlanFlow.BasePlan.Name, null, "baseplan off") + w.F.Bump(AIBasePlanFlow.FarmPlan.Name, null, "baseplan off");
        w.Pass(2000);
        if (s != null) w.F.Replied(s, BasePlanFlowTests.Ok(s, BasePlanFlowTests.Answer()), w.Now);
        var after = w.Until(10 * 60_000);
        w.Pass(11 * 60_000);                                                    // past P1's 20 min auto gap of the first start
        var again = new BasePlanBrain(w.F);
        var tr = again.Look(null, w.Look, w.Now);
        Program.Check(s != null && ended == 1 && w.F.Gen("base_plan", "base") > g0 && w.Logged("next=Late") && after.Act == JudgeAct.None && w.F.InFlight == null && again.Registered && tr == JudgeTrig.Queued,
            "BASEPLANGAME off midway: base_plan's generation up, its answer comes back late (the runner's request slot freed), no base_plan handed out after; on again: a new brain on the same runner registers (the same kind instances) and designs");
    }

    // review-b8a 확인 1 (HEAD): basearea off and baseplan.off put in — S4 still drives the runner while the base design has state to end
    // (AIBasePlan.Frame runs Off: the kinds bumped, the brain dropped; a reply on its way handed on late), then stops; on again a new
    // brain starts at the base point now (a move made while off: the old point's open dig job stopped, P1 of the new point), never the
    // old point's job
    static void OffFrozen()
    {
        string a = Area, s = BasePlanSources.World;
        Program.Check(s.Contains("public static bool Live => _brain != null || _req != null;")
                      && Body(a, "public static void Frame(bool hosted, World server)").Contains("if (!on && !_used && (AIBasePlan.Wanted || AIBasePlan.Live)) { PlanOnly(server, w); return; }")
                      && Body(s, "public static void Frame(World server, JudgeFlow flow)").Contains("if (!on && !_used) { if (_brain != null && !OffRestoring()) Off(); return; }"),
            "BASEPLANGAME off frozen (review-b8a 확인 1): with basearea off S4 drives the runner while the base design is live (a brain to drop, a request on its way) — the base design's Frame runs Off there too");
        var w = new BasePlanFlowTests.W("llm");
        w.B.Look(null, w.Look, w.Now);
        var r = w.B.Done(w.Set, BasePlanFlowTests.Judge(w, BasePlanFlowTests.Answer(digs: "[{\"for\":\"craft\",\"rects\":[[11,-2,12,2]]}]")), w.Look, w.Unix);
        var d1 = r?.Digs.FirstOrDefault(d => d.Open);
        w.Pass(61_000);
        w.B.Host(r, w.Look, w.Now);
        var send = BasePlanFlowTests.ReadSend(w);                                       // a judgement of the old point on its way
        int ended = w.F.Bump(AIBasePlanFlow.BasePlan.Name, null, "baseplan off") + w.F.Bump(AIBasePlanFlow.FarmPlan.Name, null, "baseplan off");   // Off
        w.Pass(2000);
        if (send != null) w.F.Replied(send, BasePlanFlowTests.Ok(send, BasePlanFlowTests.Answer()), w.Now);
        var late = w.Until(10_000);
        w.Look.X = 30; w.Look.Y = 5; w.Look.AreaRev = 2;                                 // moved while off: no brain.Moved
        w.Pass(21 * 60_000);
        var again = new BasePlanBrain(w.F) { Log = x => w.L.Add(x) };
        var tr = again.Look(r, w.Look, w.Now);
        Program.Check(d1 != null && send != null && ended == 1 && w.Logged("next=Late") && late.Act == JudgeAct.None && w.F.InFlight == null
                      && d1.State == BasePlanDig.Stopped && d1.StopWhy == BasePlanDig.Moved && tr == JudgeTrig.Queued
                      && w.F.Jobs.Any(j => j.Kind == AIBasePlanFlow.BasePlan && j.X == 30) && !w.F.Jobs.Any(j => j.Kind == AIBasePlanFlow.BasePlan && j.X == 0),
            $"BASEPLANGAME off frozen (review-b8a 확인 1): off midway the old point's judgement ends late; on again after a move the old point's open dig job is stopped (moved) and the new point is designed ({tr}), no job of the old point");
    }

    // review-b8a 확인 3: basearea on → off → (still off) the base moved → on: T1 runs again (PlanOnly sets _t1Done back whatever the line
    // holds) — S4's range of the new point is judged, so the base design's P1 · P4 do not wait for a game restart
    static void AreaBack()
    {
        string a = Area;
        string po = Body(a, "static void PlanOnly(World server, string w)");
        Program.Check(Regex.IsMatch(po, @"FlowHasArea\(\)\) _flow\.Bump\(Kind\.Name, null, ""basearea off""\);\s*_t1Done = false;")
                      && Body(a, "public static void Frame(bool hosted, World server)").Contains("if (on && !_t1Done) First();") && Body(a, "static void First()").Contains("_t1Done = true;"),
            "BASEPLANGAME basearea back on (review-b8a 확인 3): PlanOnly sets _t1Done back every frame it runs (not only with a base_area job in the line) — T1 runs when basearea is on again, a move made while off judged then");
    }

    // 11: the file
    static void Files()
    {
        string s = BasePlanSources.World;
        string load = Body(s, "static bool EnsureLoaded(float now)"), save = Body(s, "static void Save(BasePlanJudgeMap judged)");
        Program.Check(load.Contains("if (_load == AIBasePlanStore.Load.Unreadable) { _retryAt = now + ReadRetrySec; return false; }") && s.Contains("const float ReadRetrySec = 5f")
                      && save.Contains("_load == AIBasePlanStore.Load.Unreadable || _load == AIBasePlanStore.Load.Future") && save.Contains("Writes.Save(mapPath, mapText, Path.Combine(dir, AIBasePlanSet.FileName), _set.Write());") && save.Contains("AreaInput.Write(judged.Input.Area)")
                      && s.Contains("new AIBasePlanWrites(Files, Log, AIPlayerSpikeMod.LogError)") && BasePlanSources.Moves.Contains("internal static bool SaveSettled => Writes.Settled;")
                      && Body(s, "public static void Frame(World server, JudgeFlow flow)").Contains("Writes.Pump();") && Body(s, "static bool OffRestoring()").Contains("Writes.Pump();")
                      && BasePlanSources.Commands.Contains("case \"reload\":\n                Writes.BeforeReload();")
                      && Body(Area, "static void Leave(string why)").IndexOf("AIBasePlan.Left(why);", StringComparison.Ordinal) < Body(Area, "static void Leave(string why)").IndexOf("_flow = null;", StringComparison.Ordinal),
            "BASEPLANGAME file (2.1): Unreadable → read again in 5 s; Unreadable · Future never written over; the texts on the game thread, one writing at a time (the last one waits), the judged map file before base-plan.json; leaving the world writes the waiting one at once (S4 Leave calls Left before the runner goes)");
        BasePersistenceTests.PlanWrites();
        // the store's rules on a fake disk: Bad → .bad and empty, Future → read nothing
        var disk = new Dictionary<string, string>(); var io = new AIBaseAreaFiles
        {
            Exists = disk.ContainsKey, Read = p => disk[p], Write = (p, t) => disk[p] = t, Replace = (t, p) => { disk[p] = disk[t]; disk.Remove(t); },
            Move = (x, y) => { disk[y] = disk[x]; disk.Remove(x); }, Log = _ => { },
        };
        disk["p"] = "not json";
        var bad = AIBasePlanStore.TryLoad("p", io, out var badSet);
        disk.Clear(); disk["p"] = "{\"v\":99,\"bases\":[]}";
        var future = AIBasePlanStore.TryLoad("p", io, out var futureSet);
        Program.Check(bad == AIBasePlanStore.Load.Bad && badSet != null && badSet.Bases.Count == 0 && future == AIBasePlanStore.Load.Future && futureSet == null,
            "BASEPLANGAME file: a broken base-plan.json → an empty design and .bad kept; a newer version → nothing read (and Save refuses to write over it)");
        Program.Check(Body(BasePlanSources.Judge, "static void Apply(JudgeDo d)").Contains("var rec = _brain.Done(_set, d, LookNow(), UnixSec,") && Body(BasePlanSources.Judge, "static void Apply(JudgeDo d)").Contains("Save(accept || d.Act == JudgeAct.Close ? read : null);") && s.Contains("\"base-plan-input-\" + (baseId ?? Main) + \".json\""),
            "BASEPLANGAME file: a result goes through brain.Done (Current(d) first) and is saved — an accepted design with its judged map file base-plan-input-<base>.json first");
    }

    // 12: the notices and the commands (검수 G-f)
    static void Notices()
    {
        string s = BasePlanSources.Commands;
        string say = Body(BasePlanSources.Judge, "static void SayNotices()"), hw = Body(s, "static string HostWords(JudgeTrig? tr, BasePlanLook l, long now)");
        Program.Check(say.Contains("bool upper; using (AIAgent.Enter(who)) upper = AIPlanner.UpperUsable();") && say.Contains("AIPlanner.SayFor(who, upper || n.NoUpper == \"\" ? n.Text : n.NoUpper)")
                      && say.Contains("_brain.Notices.Clear();") && hw.Contains("case JudgeTrig.Later: return $\"기지 설계: 방금 판단했음 — {left}초 뒤 다시 설계할게\";") && hw.Contains("NextAllowed(AIBasePlanFlow.BasePlan, l.BaseId, JudgeWhy.HostAgain, now)"),
            "BASEPLANGAME notices · '/ai base 설계 다시': each notice said once (the reading member, else the first in the world) and cleared, the tail by the speaking member's upper LLM, read when said; within the host gap the seconds left are told (검수 G-f)");
        string run = NoComments(Src("AIBaseTidyRun.cs"));
        Program.Check(run.Contains("AIBasePlanAsk.LostText(m.Item, AIPlanner.UpperUsable())") && !run.Contains("보이면 말해 주세요"),
            "BASEPLANGAME move lost: its words from Core (LostText) by the member's upper LLM, read in the member's skill tick; none of the words written in the game file");
        var w = new BasePlanFlowTests.W("llm");
        var t1 = w.B.Host(null, w.Look, w.Now);
        var d = w.Until(30_000);
        w.F.Bump(AIBasePlanFlow.BasePlan.Name, "base", "test end");
        w.Pass(10_000);
        var t2 = w.B.Host(null, w.Look, w.Now);
        long left = w.F.NextAllowed(AIBasePlanFlow.BasePlan, "base", JudgeWhy.HostAgain, w.Now) - w.Now;
        Program.Check(t1 == JudgeTrig.Queued && d.Act == JudgeAct.Read && t2 == JudgeTrig.Later && left > 40_000 && left <= 60_000,
            $"BASEPLANGAME 검수 G-f: '/ai base 설계 다시' within 60 s of the last host judgement waits (Later) — the seconds left are {left / 1000}");
        string body = NoComments(Src("AIBody.cs")), cmd = NoComments(Src("AIBody.Commands.cs"));
        Program.Check(body.Contains("\"baseplan\",") && Regex.IsMatch(cmd, @"case ""baseplan"":\s*AIBasePlan\.Command\(server, player, parts\);") && cmd.Contains("case \"basearea\": case \"baseplan\":")
                      && !Regex.IsMatch(Body(s, "public static void Command(World server, Entity player, string[] parts)"), @"\bif \(!On\b"),
            "BASEPLANGAME test commands: /ai baseplan is a test command (testcmds.on), taken with or without the switch (HEAD 결정 6, as S4)");
    }

    // 13: no 85 % skip — a 429 'limit' is a failed call like any other (one member on: no next member to pass on to)
    static void No85()
    {
        string s = BasePlanSources.AllCode;
        Program.Check(!s.Contains("retry_after") && !s.Contains("\"limit\""), "BASEPLANGAME 85 % (plan-b8 4장): AIBasePlan.cs reads no retry_after and no \"limit\" — the runner's Classify alone");
        var w = new BasePlanFlowTests.W("llm");
        w.B.Look(null, w.Look, w.Now);
        var send = BasePlanFlowTests.ReadSend(w);
        if (send != null) w.F.Replied(send, BasePlanFlowTests.Err(429, "limit"), w.Now);
        var sd = w.Tick();
        Program.Check(send != null && w.Logged("next=CallFailed") && sd.Act == JudgeAct.StandIn && !sd.Final && w.F.Jobs[0].State == JudgeState.Resting && w.F.Jobs[0].NotBefore - w.Now == 60_000 && w.B.JudgeDown("base")
                      && !AIBasePlanFlow.DownText("Workbench", "멤버").Contains("한도"),
            "BASEPLANGAME 85 %: a 429 limit with no member left → a failed call → tried again in 1 min, the judge down; the notice says no '한도'");
    }

    // HEAD 결정 5: baseplan-dig.off — the judge told it cannot dig, its digs not taken; no slot left → stuck → placing stops
    static void DigOff()
    {
        var inOn = BasePlanMapTests.Room(); var inOff = BasePlanMapTests.Room(); inOff.NoDig = true;
        var gOn = AIBasePlanMap.Build(inOn); var gOff = AIBasePlanMap.Build(inOff);
        string pOn = AIBasePlanMap.Prompt(gOn), pOff = AIBasePlanMap.Prompt(gOff);
        Program.Check(pOn.Contains("- 캐기: 숫자·소문자 벽은 캘 수 있다.") && !pOn.Contains("이번에는 캐지 않는다")
                      && pOff.Contains("- 이번에는 캐지 않는다(digs는 읽지 않는다).") && !pOff.Contains("- 캐기: 숫자·소문자 벽은 캘 수 있다.")
                      && AIBasePlanMap.InputHash(gOn) != AIBasePlanMap.InputHash(gOff),
            "BASEPLANGAME dig off (HEAD 결정 5 · 3판 3.2): the game facts say this time nothing is dug (digs not read) — on: the dig facts; the input hash tells the two apart");
        string ans = BasePlanFlowTests.Answer(digs: "[{\"for\":\"craft\",\"rects\":[[11,-2,12,2]]}]");
        var vOff = AIBasePlanRules.Check(gOff, ans, new BasePlanAsk());
        Program.Check(vOff.DigOff && vOff.DigTiles == 0 && vOff.Digs.Count == 0 && vOff.Warnings.Exists(x => x.Contains("digs 1개 버림: 벽 캐기 꺼짐(baseplan-dig.off)")),
            "BASEPLANGAME dig off: the answer's digs are not taken (no dig tile, a warning)");
        // a widen judgement for a 2×2 slot whose answer leaves none: asked again with the dig-off note, then stuck at once → stop
        var inW = BasePlanMapTests.Room(); inW.NoDig = true; inW.Signal = "slot:station2x2";
        var gW = AIBasePlanMap.Build(inW);
        string small = BasePlanFlowTests.Answer(craft: "[[-9,2,-9,2]]", digs: "[{\"for\":\"craft\",\"rects\":[[11,-2,12,2]]}]");
        var v2 = AIBasePlanRules.Check(gW, small, new BasePlanAsk { Asked = 1 });
        var w = new BasePlanFlowTests.W("llm");
        var rec = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0 }; w.Set.Put(rec);
        w.B.Judged(rec, "slot:station2x2", v2, "");
        var hold = w.B.Hold(rec, w.Look, "slot:station2x2", "Workbench");
        var sig = rec.Signal("slot:station2x2");
        Program.Check(v2.Result == BasePlanVerdict.Kind.Accept && !v2.SignalSolved && v2.DigOff && v2.NeedsTurn2
                      && sig != null && sig.Stuck && hold.Stop && hold.Why.Contains("Workbench 놓기 불가") && w.B.Notices.Exists(n => n.Text.Contains("벽 캐기가 꺼져 있어(baseplan-dig.off)")),
            "BASEPLANGAME dig off (3판 C12 B): a widen answer that leaves no slot is taken unsolved at once (warned, no ask again) → stuck at once with the dig-off notice → placing that size stops");
        Program.Check(Body(BasePlanSources.Judge, "static BasePlanInput InputOf(AreaInput a, JudgeJob job, BasePlanLook look)").Contains("NoDig = !DigOn") && Body(BasePlanSources.World, "public static BasePlanLook LookNow()").Contains("DigOn = DigOn,"),
            "BASEPLANGAME dig off (the game): the read's input carries NoDig from DigOn (baseplan-dig.off); the look carries DigOn (재검수 HEAD 결정 5: a dig-off stuck released when it is on)");
    }
}
