using System;
using System.Collections.Generic;
using System.IO;

public static class MoveCloseC4Tests
{
    static void Check(bool ok, string what) => Program.Check(ok, "MVC4 " + what);
    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    public static void Run()
    {
        MergeWallFactAndOwners();
        NaturalDoorSideAndEscapeAftermath();
        PairedDoorAndExcludedTeamDoorRetention();
        StrictWorldIsolation();
        OfflineDoorAxisAndLegacyMigration();
        OutpostRootJoinRadiusProtection();
        BaseWallAccessAndWiring();
    }

    static void MergeWallFactAndOwners()
    {
        var shapeA = AIBaseGuard.Shape(
            new[] { (0, 0), (1, 0), (0, 1), (1, 1) },
            new[] { (2, 0), (2, 1) },
            new[] { (2, 2) },
            hungDoor: null,
            sidesEastWest: null);
        var singleBound = AIBaseGuard.WallFact(shapeA, (2, 0));
        var singleSide = AIBaseGuard.WallFact(shapeA, (2, 2));
        var singleNone = AIBaseGuard.WallFact(shapeA, (0, 0));

        var mSingleB = AIBaseGuard.MergeWallFacts(new[] { singleBound });
        var mSingleS = AIBaseGuard.MergeWallFacts(new[] { singleSide });
        var mSingleN = AIBaseGuard.MergeWallFacts(new[] { singleNone });
        bool singleEq = mSingleB.Kind == EdgeWallKind.BoundaryWall && mSingleB.OpensEdge && !mSingleB.IsDoorSide && mSingleB.Text == AIBaseGuard.EdgeWallText
            && mSingleS.Kind == EdgeWallKind.DoorSideWall && !mSingleS.OpensEdge && mSingleS.IsDoorSide && mSingleS.Text == AIBaseGuard.DoorSideWallText
            && mSingleN.Kind == EdgeWallKind.None && !mSingleN.Protected && !mSingleN.OpensEdge && mSingleN.Text == "";
        Check(singleEq, "MergeWallFact single-member result matches WallFact");

        // Overlapping plans preserve all distinct owners sorted by CurrentMember > Host > OtherMember with per-owner item IDs
        var fOther = new EdgeWallFact(EdgeWallKind.DoorSideWall, default, false, true, EdgeWallOwnerKind.OtherMember, "claude", 101);
        var fOtherDup = new EdgeWallFact(EdgeWallKind.BoundaryWall, default, true, false, EdgeWallOwnerKind.OtherMember, "CLAUDE", 0);
        var fHost = new EdgeWallFact(EdgeWallKind.BoundaryWall, default, true, false, EdgeWallOwnerKind.Host, "host", 202);
        var fCur = new EdgeWallFact(EdgeWallKind.HungDoorSide, (5, 0), true, true, EdgeWallOwnerKind.CurrentMember, "gpt", 303);
        var merged = AIBaseGuard.MergeWallFacts(new[] { fOther, fOtherDup, fHost, fCur });
        bool ownersOk = merged.Protected && merged.OpensEdge && merged.IsDoorSide && merged.Kind == EdgeWallKind.HungDoorSide
            && merged.Owner == EdgeWallOwnerKind.CurrentMember && merged.OwnerId == "gpt" && merged.WallItemId == 303
            && merged.Owners != null && merged.Owners.Count == 3
            && merged.Owners[0].Kind == EdgeWallOwnerKind.CurrentMember && merged.Owners[0].Id == "gpt" && merged.Owners[0].WallItemId == 303
            && merged.Owners[1].Kind == EdgeWallOwnerKind.Host && merged.Owners[1].Id == "host" && merged.Owners[1].WallItemId == 202
            && merged.Owners[2].Kind == EdgeWallOwnerKind.OtherMember && merged.Owners[2].Id == "claude" && merged.Owners[2].WallItemId == 101;
        var others = AIBaseGuard.OtherOwnerIds(merged, "gpt");
        string logLine = AIBaseGuard.SharedEscapeLogLine((2, 0), "gpt", others, refilled: true, "block=WallDirtBlock");
        bool logOk = others.Count == 2 && others[0] == "host" && others[1] == "claude"
            && logLine == "EDGE shared-escape: tile=(2,0) by=gpt owners=[host,claude] refilled=true block=WallDirtBlock";
        Check(ownersOk && logOk, "MergeWallFact preserves prioritized deduplicated Owners list and formats shared-escape log");
    }

    static void NaturalDoorSideAndEscapeAftermath()
    {
        // Offline owner's hung door at (2,1) with natural WallSnowBlock support wall at (2,0) (not in placed-wall ledger or s.walls)
        var shapeOther = AIBaseGuard.Shape(
            new[] { (0, 0), (1, 0), (0, 1), (1, 1) },
            new[] { (2, 1) },
            null,
            hungDoor: (2, 1),
            sidesEastWest: false);
        var placedNatural = DigFillRules.ClassifyPlacedWall(
            inBase: true, widenSeal: false, remembered: false, inLedger: false,
            isCraftable: () => true, objName: () => "WallSnowBlock");
        var wallFact = AIBaseGuard.WallFact(shapeOther, (2, 0), EdgeWallOwnerKind.OtherMember, "claude", 0);
        bool naturalProtected = !placedNatural.IsPlaced
            && wallFact.Protected && wallFact.OpensEdge && wallFact.IsDoorSide && wallFact.Kind == EdgeWallKind.HungDoorSide;
        Check(naturalProtected, "Natural WallSnowBlock beside another member's hung door is protected by WallFact even when PlacedWallCloser misses it");

        // Trapped escape through another member's remembered wall: refill/debt + online owner EdgeLastSeen breach reflection
        var placedRem = DigFillRules.ClassifyPlacedWall(
            inBase: true, widenSeal: false, remembered: true, inLedger: false,
            isCraftable: null, objName: () => "WallDirtBlock");
        var walk = new DigFillWalk { FillOn = true, FillMode = true };
        var mined = walk.Mined(2, 0, 404, depth: 0, fillCell: placedRem.IsPlaced, targetCell: false, placed: placedRem.IsPlaced);
        var owe = new List<DigFillCell>();
        bool hasFill = walk.NextFill(6f, 0f, new List<(int x, int y)>(), true, new List<(int id, int n)>(), owe, out _, out _);
        string who = "mvc4_escape_b";
        var debt = DigFillDebt.Of(who);
        debt.Items.Clear();
        foreach (var c in owe) debt.Add(c.X, c.Y, c.Obj, c.Depth, "dig:6,0", "메울 벽 블록 없음", c.Placed);
        var debtRows = debt.Rows(new List<(int id, int n)> { (404, 1) }, 10f, out _, out _);
        bool debtRecorded = !hasFill && owe.Count == 1 && debt.Has(2, 0) && debtRows.Count == 1
            && debtRows[0].it.X == 2 && debtRows[0].it.Y == 0 && debtRows[0].block == 404;
        debt.Items.Clear();

        // Online owner breach sight immediately sees opened wall, then clears once refilled
        var seen = new EdgeLastSeen();
        seen.Note(2, 0, true);
        var breachOpen = AIBaseGuard.Breaches(shapeOther, new[] { (2, 0) }, new[] { (2, 1) }, _ => EdgeNow.Unseen, seen);
        seen.Note(2, 0, false);
        var breachClosed = AIBaseGuard.Breaches(shapeOther, new[] { (2, 0) }, new[] { (2, 1) }, _ => EdgeNow.Unseen, seen);
        bool breachFlowOk = breachOpen.list.Exists(b => b.tile == (2, 0)) && !breachClosed.list.Exists(b => b.tile == (2, 0));

        Check(mined == DigFillRules.Mined.Fill && debtRecorded && breachFlowOk,
            $"Trapped escape records refill/debt and reflects open/closed state in online owner EdgeLastSeen (debt={debtRecorded}, breach={breachFlowOk})");
    }

    static void PairedDoorAndExcludedTeamDoorRetention()
    {
        var insideA = new HashSet<(int x, int y)>();
        for (int x = 0; x <= 5; x++) for (int y = 0; y <= 5; y++) insideA.Add((x, y));
        var insideB = new HashSet<(int x, int y)>();
        for (int x = 20; x <= 25; x++) for (int y = 0; y <= 5; y++) insideB.Add((x, y));

        // Crossing (2,2)->(12,2): Plan A owns (5,6) (dist ~13.06); Plan B owns decoy (6,2) (dist 10.0, strictly shorter!)
        var planA = new SharedEdgeDoorEntry { IsInside = p => insideA.Contains(p), Doors = new[] { (5, 6) } };
        var planB = new SharedEdgeDoorEntry { IsInside = p => insideB.Contains(p), Doors = new[] { (6, 2), (20, 2) } };
        var fwd = new[] { planA, planB };
        var rev = new[] { planB, planA };

        bool okFwd = AIBaseGuard.SelectPairedCrossDoor((2, 2), (12, 2), fwd, null, 30f, out var doorFwd) && doorFwd == (5, 6);
        bool okRev = AIBaseGuard.SelectPairedCrossDoor((2, 2), (12, 2), rev, null, 30f, out var doorRev) && doorRev == (5, 6);
        bool sameSideNone = !AIBaseGuard.SelectPairedCrossDoor((1, 2), (4, 2), fwd, null, 30f, out _);
        Check(okFwd && okRev && sameSideNone,
            $"SelectPairedCrossDoor rejects strictly shorter decoy (6,2) in both forward ({okFwd}:{doorFwd}) and reversed ({okRev}:{doorRev}) plan orders");

        // Fallback near-door: A inside->inside excludes A's edge door (5,2) even when TeamDoorTiles also includes (5,2)
        var planAWithNearDoor = new SharedEdgeDoorEntry { IsInside = p => insideA.Contains(p), Doors = new[] { (5, 2) } };
        var planBFarDoor = new SharedEdgeDoorEntry { IsInside = p => insideB.Contains(p), Doors = new[] { (20, 2) } };
        var insidePlans = new[] { planAWithNearDoor, planBFarDoor };
        bool excludedEvenInTeam = !AIBaseGuard.SelectFallbackDoor(
            (1, 2), (4, 2), insidePlans,
            myDoors: null, extraDoors: null, teamDoors: new[] { (5, 2) },
            used: null, out _);
        // An off-plan team door (3,2) not in Plan A's edge doors still passes through the team pool
        bool offPlanTeamKept = AIBaseGuard.SelectFallbackDoor(
            (1, 2), (4, 2), insidePlans,
            myDoors: null, extraDoors: null, teamDoors: new[] { (5, 2), (3, 2) },
            used: null, out var pickedOffPlan) && pickedOffPlan == (3, 2);
        Check(excludedEvenInTeam && offPlanTeamKept,
            $"SelectFallbackDoor keeps excluded plan edge door out of TeamDoorTiles ({excludedEvenInTeam}) while retaining off-plan team doors ({offPlanTeamKept})");
    }

    static void StrictWorldIsolation()
    {
        var cache = new SharedEdgeDiskCache<string>();
        int scans = 0;
        IEnumerable<KeyValuePair<string, string>> Scan(string w)
        {
            scans++;
            if (w == "W1") return new[] { new KeyValuePair<string, string>("claude", "w1-disk-claude") };
            if (w == "W2") return new[] { new KeyValuePair<string, string>("claude", "w2-disk-claude") };
            return Array.Empty<KeyValuePair<string, string>>();
        }

        // Step 1: W1 active with claude live slot
        var w1 = cache.ActivePlans("W1", new[] { ("claude", "W1", "w1-live-claude", true) }, Scan);
        bool step1 = scans == 1 && w1.Count == 1 && w1[0].plan == "w1-live-claude";

        // Step 2: GUID unconfirmed (worldId == "") while claude slot still holds W1 -> zero W1 plans returned
        var unconfirmed = cache.ActivePlans("", new[] { ("claude", "W1", "w1-live-claude", true) }, Scan);
        bool step2 = scans == 1 && unconfirmed.Count == 0;

        // Step 3: W2 confirmed before AIMemory.Ensure (claude slot still W1), W2 disk snapshot exists -> returns W2 disk copy (not W1, not masked!)
        var w2WithStaleSlot = cache.ActivePlans("W2", new[] { ("claude", "W1", "w1-live-claude", true) }, Scan);
        bool step3 = scans == 2 && w2WithStaleSlot.Count == 1 && w2WithStaleSlot[0].plan == "w2-disk-claude";

        // Step 4: W3 confirmed before AIMemory.Ensure (claude slot still W1), W3 has no disk file -> zero W1 plans returned
        var w3NoFile = cache.ActivePlans("W3", new[] { ("claude", "W1", "w1-live-claude", true) }, Scan);
        bool step4 = scans == 3 && w3NoFile.Count == 0;

        // Step 5: Return to W2 with claude actually loaded in W2 (plan forgotten) -> live overrides W2 disk snapshot
        var w2LiveForgotten = cache.ActivePlans("W2", new[] { ("claude", "W2", (string)null, false) }, Scan);
        bool step5 = w2LiveForgotten.Count == 0;

        Check(step1 && step2 && step3 && step4 && step5,
            $"Strict world isolation W1->unconfirmed->W2(disk)->W3(none)->W2(live) ({step1}/{step2}/{step3}/{step4}/{step5})");
    }

    static void OfflineDoorAxisAndLegacyMigration()
    {
        // Ambiguous 1-tile corner door at (2,0): inside touches both west (1,0) and north (2,1)
        var cornerInside = new HashSet<(int x, int y)> { (1, 0), (1, 1), (2, 1) };
        bool? ambiguous = AIBaseGuard.InferDoorSidesEastWest((2, 0), p => cornerInside.Contains(p), null, null);
        // Legacy save with null axis still protects non-inside adjacent wall tiles around hung door
        var legacyShape = AIBaseGuard.Shape(cornerInside, new[] { (2, 0) }, null, hungDoor: (2, 0), sidesEastWest: ambiguous);
        var eastWall = AIBaseGuard.WallFact(legacyShape, (3, 0));
        var southWall = AIBaseGuard.WallFact(legacyShape, (2, -1));
        bool legacySafe = ambiguous == null && eastWall.Protected && eastWall.IsDoorSide && southWall.Protected && southWall.IsDoorSide;

        // When placed side walls exist on EW ((1,0) and (3,0)), InferDoorSidesEastWest resolves EW cleanly
        var placedWalls = new HashSet<(int x, int y)> { (1, 0), (3, 0) };
        bool? resolvedByWall = AIBaseGuard.InferDoorSidesEastWest((2, 0), p => cornerInside.Contains(p), null, p => placedWalls.Contains(p));
        bool wallResolveOk = resolvedByWall == true;

        // Legacy edgeDoors migration drops non-AI widen spots/host doors identically for disk & live
        var rec = new BasePlanRecord();
        rec.DoorWait.Add(new WidenDoorWait { X = 5, Y = 0 });
        var dig = new BasePlanDig();
        dig.LostDoors.Add(new WidenLostDoor { EX = 6, EY = 0, State = WidenLostDoor.Kept });
        rec.Digs.Add(dig);
        var mig = AIBaseWiden.WidenMigrate(rec, new[] { (5, 0), (6, 0), (7, 0) }, new HashSet<(int x, int y)>());
        bool migOk = mig.widen.Contains((5, 0)) && mig.widen.Contains((6, 0))
            && mig.drop.Contains((5, 0)) && mig.drop.Contains((6, 0))
            && !mig.drop.Contains((7, 0));

        Check(legacySafe && wallResolveOk && migOk,
            $"Offline door axis fallback ({legacySafe}), wall-based axis inference ({wallResolveOk}), and legacy edgeDoors migration ({migOk})");
    }

    static void OutpostRootJoinRadiusProtection()
    {
        var insideMain = new List<(int x, int y)>();
        for (int x = 0; x <= 3; x++) for (int y = 0; y <= 3; y++) insideMain.Add((x, y));
        var mainShape = AIBaseGuard.Shape(insideMain, new[] { (4, 1) });
        var plans = new[] { (mainShape, (0, 0)) };
        string Eval((int x, int y) t) => AIBaseGuard.SharedRootJoinRefusal(t, plans);

        string inMainPlan = Eval((1, 1));
        string onMainEdge = Eval((4, 2));
        string outsideMainEdgeInRadius = Eval((10, 0));
        string inOutpostRadius = Eval((205, 0));
        string outsideAll = Eval((250, 0));

        bool ok = inMainPlan == null
            && onMainEdge != null
            && outsideMainEdgeInRadius == null
            && inOutpostRadius == null
            && outsideAll == null;
        Check(ok,
            $"SharedRootJoinRefusal allows base interior and no-plan outpost while protecting perimeter (mainIn='{inMainPlan}', edge='{onMainEdge}', mainOut='{outsideMainEdgeInRadius}', outpost='{inOutpostRadius}', far='{outsideAll}')");
    }

    static void BaseWallAccessAndWiring()
    {
        // BaseWallAccess blocks reserved door spots even when layout == null
        var accessNoLayout = new BaseWallAccess(null, null, null, null, (x, y) => x == 5 && y == 5);
        bool wallAccessBlocks = accessNoLayout.Blocks(5, 5) && !accessNoLayout.Blocks(6, 5);

        string shared = Src("AIEdge.Shared.cs");
        string guard = Src("AIEdge.Guard.cs");
        string edge = Src("AIEdge.cs");
        string edgePlace = Src("AIEdge.Place.cs");
        string gatherCand = Src("AIBrain.Candidates.Gather.cs");
        string actions = Src("AIActions.cs");
        string gathering = Src("AIGathering.cs");
        string widen = Src("AIBaseWidenRun.cs");
        string placement = Src("AIBasePlan.Placement.cs");
        string nav = Src("AIWalkStep.cs");
        string policy = Src("AIWayLayer.Policy.cs");
        string tunnel = Src("AITunnelSkill.cs");
        string mem = Src("AIMemory.cs");

        bool gatherGuardWired = gatherCand.Contains("if (AIEdge.IsProtectedGatherWall(w.p)) continue;")
            && gatherCand.Contains("if (AIEdge.IsProtectedRoot(t)) continue;")
            && actions.Contains("if (AIEdge.IsProtectedGatherWall(c.tile))")
            && actions.Contains("if (AIEdge.IsProtectedRoot(c.tile))")
            && gathering.Contains("if (AIEdge.IsProtectedGatherWall(target.Tile))")
            && gathering.Contains("if (AIEdge.IsProtectedRoot(target.Tile))")
            && guard.Contains("public static bool IsProtectedWall(int2 t) => AIBaseGuard.IsProtectedWall(WallFact(t));")
            && guard.Contains("public static bool IsProtectedGatherWall(int2 t) => IsProtectedWall(t) || AIBaseArea.IsProtectedGatherWall(t);")
            && guard.Contains("public static bool IsProtectedRoot(int2 t) => RootJoinRefusal(t) != null || AnyIsEdgeTile(t);")
            && guard.Contains("if (IsEdgeTile(w.p) || IsProtectedGatherWall(w.p) || w.ore || w.immune) continue;")
            && tunnel.Contains("AIBaseGuard.TunnelMineProtectedWallStop(AIEdge.IsProtectedWall(w.p), _targetIsWall && math.all(w.p == _target), _allowEdge, inEdgeOk)")
            && tunnel.Contains("AIBaseGuard.TunnelBreakProtectedRootStop(AIEdge.IsProtectedRoot(w.p), _allowEdge, inEdgeOk)");

        var protectedFact = new EdgeWallFact(EdgeWallKind.DoorSideWall, default, false, true, EdgeWallOwnerKind.OtherMember, "claude", 0);
        var unprotectedFact = default(EdgeWallFact);
        bool isProtectedDirect = AIBaseGuard.IsProtectedWall(protectedFact) && !AIBaseGuard.IsProtectedWall(unprotectedFact);
        bool tunnelGuardDirect = AIBaseGuard.TunnelMineProtectedWallStop(false, true, false, false) == null
            && AIBaseGuard.TunnelMineProtectedWallStop(true, true, false, false) != null
            && AIBaseGuard.TunnelMineProtectedWallStop(true, true, true, true) != null
            && AIBaseGuard.TunnelMineProtectedWallStop(true, false, false, false) != null
            && AIBaseGuard.TunnelMineProtectedWallStop(true, false, true, false) == null
            && AIBaseGuard.TunnelMineProtectedWallStop(true, false, false, true) == null;
        var openEdgeFact = new EdgeWallFact(EdgeWallKind.BoundaryWall);
        var digEdgeFiltered = AIBaseGuard.DigEdgeWalls(
            new[] { (4, 1, true), (4, 2, false) },
            q => q == (4, 1) || q == (4, 2) ? openEdgeFact : unprotectedFact);
        bool digEdgeExcludesRoots = digEdgeFiltered.Count == 1 && digEdgeFiltered[0].t == (4, 2)
            && Src("AIPlaces.cs").Contains("AIBaseGuard.DigEdgeWalls(");
        Check(isProtectedDirect && tunnelGuardDirect && digEdgeExcludesRoots,
            $"IsProtectedWall, TunnelMineProtectedWallStop, and DigEdgeWalls root exclusion ({isProtectedDirect}/{tunnelGuardDirect}/{digEdgeExcludesRoots})");
        bool widenPlaceWired = widen.Contains("AIEdge.OtherMemberWidenRefusal(p)")
            && widen.Contains("AIEdge.OtherMemberWidenRefusal(new int2(_t.x, _t.y))")
            && edgePlace.Contains("foreach (var entry in SharedActiveStates())")
            && !edgePlace.Contains("ImportMyDoors(")
            && placement.Contains("|| AIEdge.ReservesWallTile(new int2(x, y))")
            && edge.Contains("!OtherMemberDoorSpot(t)");
        bool worldIsoWired = shared.Contains("AIPlayerSpikeMod.WorldIdNow")
            && !shared.Contains("inWorld || (ms != null && ms.planSet)")
            && !shared.Contains("if (S.walls.ContainsKey(t)) return true;")
            && !shared.Contains("out HashSet<string> loadedMembers");
        bool doorAxisWired = mem.Contains("public int edgeDoorAxis;")
            && edge.Contains("d.edgeDoorAxis = s.doorSidesEW.HasValue")
            && edge.Contains("ApplyDiskWidenMigrate(")
            && shared.Contains("ApplyDiskWidenMigrate(st);")
            && guard.Contains("if (s.doorSidesEW != ew)") && guard.Contains("NotePlanMutation();");
        bool doorExcludeWired = nav.Contains("AIEdge.SharedJoiningEdgeDoors(at, target, d => _doorsUsed.Contains(d), out excludedEdge)")
            && nav.Contains("myD.RemoveAll(d => excludedEdge.Contains(d));");
        bool escapeWired = tunnel.Contains("AIEdge.NoteSharedEscape(")
            && policy.Contains("bool mine = !seal && AIEdge.AnyRememberedWall(p);")
            && policy.Contains("bool inBase = !seal && (mine || AIShareBases.InAny(bases, p.x, p.y));");
        bool outpostCacheWired = shared.Contains("AIBaseGuard.SharedRootJoinRefusal(")
            && shared.Contains("_cachedActive")
            && guard.Contains("if (s.isDiskSnapshot)");

        Check(wallAccessBlocks && gatherGuardWired && widenPlaceWired && worldIsoWired && doorAxisWired && doorExcludeWired && escapeWired && outpostCacheWired,
            $"Shared perimeter wiring (access={wallAccessBlocks}, gather={gatherGuardWired}, widenPlace={widenPlaceWired}, worldIso={worldIsoWired}, doorAxis={doorAxisWired}, doorExclude={doorExcludeWired}, escape={escapeWired}, outpostCache={outpostCacheWired})");
    }
}
