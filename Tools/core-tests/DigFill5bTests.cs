// DF5B: placed-wall scope classification, host PlacementCD watch, and dig-fill 5b invariants.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

public static class DigFill5bTests
{
    public static void Run()
    {
        Scope();
        HostWatch();
        FencedAndPermit();
        PartialBoundary();
        CombatQ5AndGatherSplit();
        DigFillFiveHoles();
    }

    static string Src(string rel) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");
    static string MethodBody(string code, string head)
    {
        int a = code.IndexOf(head, StringComparison.Ordinal);
        if (a < 0) return "";
        int open = code.IndexOf('{', a);
        if (open < 0) return "";
        int depth = 0, i = open;
        for (; i < code.Length; i++) { if (code[i] == '{') depth++; else if (code[i] == '}' && --depth == 0) break; }
        return code.Substring(a, i - a + 1);
    }

    static void Scope()
    {
        // WidenSeal applies regardless of inBase.
        var sealOut = DigFillRules.ClassifyPlacedWall(false, true, false, false, null, null);
        Program.Check(sealOut.InScope && sealOut.IsPlaced && sealOut.Source == PlacedWallSource.WidenSeal,
            "DF5B-Scope: widenSeal is in scope and placed even outside base radius");

        // Outside base (without widenSeal): never in scope, never placed, even if remembered/ledger/craftable.
        var outAll = DigFillRules.ClassifyPlacedWall(false, false, true, true, () => true, () => "WallWoodBlock");
        Program.Check(!outAll.InScope && !outAll.IsPlaced && outAll.Source == PlacedWallSource.None,
            "DF5B-Scope: outside base is never in scope or placed (craftable/remembered/ledger ignored)");

        // Inside base: 4 sources + natural wall + natural craftable exclusion.
        var rem = DigFillRules.ClassifyPlacedWall(true, false, true, false, null, null);
        var led = DigFillRules.ClassifyPlacedWall(true, false, false, true, null, null);
        var craft = DigFillRules.ClassifyPlacedWall(true, false, false, false, () => true, () => "WallWoodBlock");
        var natSnow = DigFillRules.ClassifyPlacedWall(true, false, false, false, () => true, () => "WallSnowBlock");
        var natExp = DigFillRules.ClassifyPlacedWall(true, false, false, false, () => true, () => "WallForestExplosiveBlock");
        var natDirt = DigFillRules.ClassifyPlacedWall(true, false, false, false, () => false, () => "WallDirtBlock");
        var noObj = DigFillRules.ClassifyPlacedWall(true, false, false, false, null, null);
        Program.Check(rem.InScope && rem.IsPlaced && rem.Source == PlacedWallSource.Remembered
                      && led.InScope && led.IsPlaced && led.Source == PlacedWallSource.Ledger
                      && craft.InScope && craft.IsPlaced && craft.Source == PlacedWallSource.Craftable
                      && natSnow.InScope && !natSnow.IsPlaced && natSnow.Source == PlacedWallSource.None
                      && natExp.InScope && !natExp.IsPlaced && natExp.Source == PlacedWallSource.None
                      && natDirt.InScope && !natDirt.IsPlaced && natDirt.Source == PlacedWallSource.None
                      && noObj.InScope && !noObj.IsPlaced && noObj.Source == PlacedWallSource.None
                      && DigFillRules.IsPlacedWall(true, false, false, false, () => true, () => "WallWoodBlock")
                      && !DigFillRules.IsPlacedWall(false, false, false, false, () => true, () => "WallWoodBlock"),
            "DF5B-Scope: in-base classifies Remembered/Ledger/Craftable, excludes NaturalMadeWalls and natural walls with InScope=true");

        // Policy reads live SharedBases directly without adding mutable static BasesRev.
        string pol = NoComments(Src("AIWayLayer.Policy.cs"));
        Program.Check(pol.Contains("using UnityEngine;") && pol.Contains("AIShare.SharedBases()") && pol.Contains("DigFillRules.ClassifyPlacedWall(") && pol.Contains("AIPlacedWallBook.ContainsWall(world, p.x, p.y)"),
            "DF5B-Scope: AIWayLayer.Policy.cs wires ClassifyWall/PlacedWallCloser through live AIShare.SharedBases and DigFillRules.ClassifyPlacedWall");
    }

    static void HostWatch()
    {
        var w = new HostWallWatch();
        var recorded = new List<(int x, int y, int obj)>();
        bool wallAt55 = false;
        (bool, bool, int) Read(int x, int y) => x == 5 && y == 5 ? (true, wallAt55, wallAt55 ? 42 : 0) : (true, false, 0);

        // 0: first frame baseline (even with PlacedRunning=true) records nothing.
        w.Step("w1", 1.0f, new[] { new HostPlacementSnap { PlayerId = 1, PlacedRunning = true, PlacedTick = 10, LastX = 5, LastY = 5, TileTimerRunning = true, TileTimerTick = 10, PrevIsWall = true, AimX = 5, AimY = 5, AimLoaded = true, AimHasWall = false, Frame = 1 } },
            Read, (x, y, o) => recorded.Add((x, y, o)));
        Program.Check(recorded.Count == 0 && w.PendingCount == 0, "DF5B-HostWatch: baseline first frame records nothing");

        // 1: same-frame UpdateSubMapSystemServer reflection (AimHasWall already true on trigger frame; previous frame AimHasWall=false).
        wallAt55 = true;
        w.Step("w1", 1.1f, new[] { new HostPlacementSnap { PlayerId = 1, PlacedRunning = true, PlacedTick = 20, LastX = 5, LastY = 5, TileTimerRunning = true, TileTimerTick = 20, PrevIsWall = true, AimX = 5, AimY = 5, AimLoaded = true, AimHasWall = true, Frame = 2 } },
            Read, (x, y, o) => recorded.Add((x, y, o)));
        Program.Check(recorded.Count == 1 && recorded[0] == (5, 5, 42), "DF5B-HostWatch: same-frame server tile reflection confirmed via step 1->2 ordering");

        // 2: chest / wall-torch (TileTimerRunning=false) and void ground first-click (PrevIsWall=false) produce 0 records.
        recorded.Clear();
        w.Step("w1", 1.2f, new[] { new HostPlacementSnap { PlayerId = 1, PlacedRunning = true, PlacedTick = 30, LastX = 6, LastY = 6, TileTimerRunning = false, TileTimerTick = 30, PrevIsWall = true, AimX = 6, AimY = 6, AimLoaded = true, AimHasWall = false, Frame = 3 } },
            (x, y) => (true, true, 42), (x, y, o) => recorded.Add((x, y, o)));
        w.Step("w1", 1.3f, new[] { new HostPlacementSnap { PlayerId = 1, PlacedRunning = true, PlacedTick = 40, LastX = 6, LastY = 6, TileTimerRunning = true, TileTimerTick = 40, PrevIsWall = false, AimX = 6, AimY = 6, AimLoaded = true, AimHasWall = false, Frame = 4 } },
            (x, y) => (true, true, 42), (x, y, o) => recorded.Add((x, y, o)));
        Program.Check(recorded.Count == 0 && w.PendingCount == 0, "DF5B-HostWatch: non-tile objects and ground placements are ignored");

        // 3: stale _prevAim (2+ frames old) with existedWall=true does not suppress re-placing after wall break.
        // Frame 5 aims at existing wall (7,7); frame 6 aims elsewhere or skips; frame 7 breaks & re-places (7,7).
        w.Step("w1", 2.0f, new[] { new HostPlacementSnap { PlayerId = 1, PlacedRunning = true, PlacedTick = 40, LastX = 6, LastY = 6, AimX = 7, AimY = 7, AimLoaded = true, AimHasWall = true, Frame = 5 } },
            (x, y) => (true, false, 0), (x, y, o) => recorded.Add((x, y, o)));
        w.Step("w1", 2.2f, new[] { new HostPlacementSnap { PlayerId = 1, PlacedRunning = true, PlacedTick = 50, LastX = 7, LastY = 7, TileTimerRunning = true, TileTimerTick = 50, PrevIsWall = true, AimX = 7, AimY = 7, AimLoaded = true, AimHasWall = true, Frame = 7 } },
            (x, y) => x == 7 && y == 7 ? (true, true, 55) : (true, false, 0), (x, y, o) => recorded.Add((x, y, o)));
        Program.Check(recorded.Count == 1 && recorded[0] == (7, 7, 55), "DF5B-HostWatch: stale prevAim (frame diff > 1) does not block re-placed wall");

        // 4: AimLoaded=false (unloaded/bare) is not misread as preExisted wall.
        recorded.Clear();
        w.Step("w1", 3.0f, new[] { new HostPlacementSnap { PlayerId = 1, PlacedRunning = true, PlacedTick = 50, AimX = 8, AimY = 8, AimLoaded = false, AimHasWall = true, Frame = 8 } },
            (x, y) => (false, false, 0), (x, y, o) => recorded.Add((x, y, o)));
        w.Step("w1", 3.1f, new[] { new HostPlacementSnap { PlayerId = 1, PlacedRunning = true, PlacedTick = 60, LastX = 8, LastY = 8, TileTimerRunning = true, TileTimerTick = 60, PrevIsWall = true, AimX = 8, AimY = 8, AimLoaded = true, AimHasWall = true, Frame = 9 } },
            (x, y) => x == 8 && y == 8 ? (true, true, 66) : (true, false, 0), (x, y, o) => recorded.Add((x, y, o)));
        Program.Check(recorded.Count == 1 && recorded[0] == (8, 8, 66), "DF5B-HostWatch: AimLoaded=false (bare/unloaded) is not treated as pre-existing wall");

        // 5: consume failure expires after ConfirmSeconds without recording.
        recorded.Clear();
        w.Step("w1", 4.0f, new[] { new HostPlacementSnap { PlayerId = 1, PlacedRunning = true, PlacedTick = 70, LastX = 9, LastY = 9, TileTimerRunning = true, TileTimerTick = 70, PrevIsWall = true, AimX = 9, AimY = 9, AimLoaded = true, AimHasWall = false, Frame = 10 } },
            (x, y) => (true, false, 0), (x, y, o) => recorded.Add((x, y, o)));
        bool pendingBefore = w.PendingCount == 1;
        w.Step("w1", 4.6f, Array.Empty<HostPlacementSnap>(),
            (x, y) => (true, false, 0), (x, y, o) => recorded.Add((x, y, o)));
        Program.Check(pendingBefore && w.PendingCount == 0 && recorded.Count == 0, "DF5B-HostWatch: failed placement expires cleanly after 0.5s");

        // 5b: aiming at an existing wall on frame N-1 suppresses a trigger on the same tile at frame N.
        recorded.Clear();
        w.Step("w1", 5.0f, new[] { new HostPlacementSnap { PlayerId = 1, PlacedRunning = true, PlacedTick = 70, LastX = 9, LastY = 9, AimX = 10, AimY = 10, AimLoaded = true, AimHasWall = true, Frame = 11 } },
            (x, y) => x == 10 && y == 10 ? (true, true, 77) : (true, false, 0), (x, y, o) => recorded.Add((x, y, o)));
        w.Step("w1", 5.1f, new[] { new HostPlacementSnap { PlayerId = 1, PlacedRunning = true, PlacedTick = 80, LastX = 10, LastY = 10, TileTimerRunning = true, TileTimerTick = 80, PrevIsWall = true, AimX = 10, AimY = 10, AimLoaded = true, AimHasWall = true, Frame = 12 } },
            (x, y) => x == 10 && y == 10 ? (true, true, 77) : (true, false, 0), (x, y, o) => recorded.Add((x, y, o)));
        Program.Check(recorded.Count == 0 && w.PendingCount == 0, "DF5B-HostWatch: pre-existing wall on previous frame suppresses duplicate recording");

        // 6: Clear resets baseline so re-entering hosted game does not fire stale triggers.
        w.Clear();
        w.Step("w1", 6.0f, new[] { new HostPlacementSnap { PlayerId = 1, PlacedRunning = true, PlacedTick = 90, LastX = 11, LastY = 11, TileTimerRunning = true, TileTimerTick = 90, PrevIsWall = true, AimX = 11, AimY = 11, AimLoaded = true, AimHasWall = false, Frame = 13 } },
            (x, y) => (true, true, 88), (x, y, o) => recorded.Add((x, y, o)));
        Program.Check(recorded.Count == 0 && w.PendingCount == 0, "DF5B-HostWatch: Clear() resets watch state on host exit");

        // 7: Book/ContainsWall/NoteHost wiring checks: host re-placement updates ledger while fresh non-host entries within 1s are protected.
        string book = NoComments(Src("AIPlacedWallBook.cs"));
        string place = NoComments(Src("AIPlace.cs"));
        string noteHost = MethodBody(book, "static bool NoteHost(");
        Program.Check(book.Contains("if (string.IsNullOrEmpty(world)) return false;")
                      && noteHost.Contains("var prev = book.At(pos.x, pos.y);")
                      && noteHost.Contains("if (prev != null && prev.By != \"호스트\" && DateTimeOffset.UtcNow.ToUnixTimeSeconds() - prev.Unix <= 1) return false;")
                      && !noteHost.Contains("if (book.Contains(pos.x, pos.y)) return false;")
                      && !book.Contains("PlaceSkill.IsPlacingAt")
                      && !place.Contains("ActivePlaceAnchors")
                      && !place.Contains("IsPlacingAt")
                      && book.Contains("int memCount = _book.Count;")
                      && book.Contains("if (memCount > 0) WriterFor(PathOf(w)).Post("),
            "DF5B-HostWatch: AIPlacedWallBook guards empty world, updates host re-placement while protecting fresh non-host rows, and persists pre-load merged entries");
    }

    sealed class PlanStub { public int Est; public bool Partial; public bool BreaksPlaced; }

    static void FencedAndPermit()
    {
        // StartTrapped sets Fenced=true; partial closed leg must not falsely trigger Escape.
        var w = new DigFillWalk { FillOn = true };
        bool started = w.StartTrapped(true);
        bool initState = started && w.Fenced && !w.Escaped && w.Opened && w.FillMode;
        var partialClosed = new PlanStub { Est = 8, Partial = true };
        var openPlan = new PlanStub { Est = 6, Partial = false, BreaksPlaced = true };
        var p1 = w.Plan(() => partialClosed, () => w.Asked, 4, () => openPlan, p => p.Est, p => p.BreaksPlaced, () => false, p => false, null, () => new TrappedVerdict(TrappedKind.Yes, TrappedReason.Enclosed), p => p.Partial);
        bool staysFenced = p1 == partialClosed && w.Fenced && !w.Escaped && w.Opened;

        // RecloseAfterMine while fenced keeps Opened=true so Escape() can still transition out.
        bool recloseIgnoredWhileFenced = !w.RecloseAfterMine() && w.Opened;
        bool escaped = w.Escape();
        bool afterEscape = escaped && w.Escaped && !w.Opened;

        // Complete closed leg while fenced triggers Escape and returns closed plan.
        var w2 = new DigFillWalk { FillOn = true };
        w2.StartTrapped(true);
        var fullClosed = new PlanStub { Est = 10, Partial = false };
        var p2 = w2.Plan(() => fullClosed, () => w2.Asked, 4, () => openPlan, p => p.Est, p => p.BreaksPlaced, () => false, p => false, null, () => new TrappedVerdict(TrappedKind.Yes, TrappedReason.Enclosed), p => p.Partial);
        bool fullClosedEscapes = p2 == fullClosed && w2.Escaped && !w2.Opened;

        // Double-wall normal walk:
        // (1) Before mining wall #1, replanning stays open (no 2nd-wall conflict blocking approach to wall #1).
        var wn = new DigFillWalk { FillOn = true };
        var pOpen = wn.Plan(() => { wn.Asked++; return (PlanStub)null; }, () => wn.Asked, 4, () => openPlan, p => p.Est, p => p.BreaksPlaced, () => true, p => true, null);
        bool openedNormal = pOpen == openPlan && wn.Opened && wn.OpenedNow && !wn.Fenced;
        var pReplanBeforeWall1 = wn.Plan(() => openPlan, () => wn.Asked, 4, () => throw new InvalidOperationException("open should not rerun while Opened=true"), p => p.Est, p => p.BreaksPlaced, () => true, p => true, null);
        bool replanProceeds = pReplanBeforeWall1 == openPlan && wn.Opened && !wn.OpenedNow;

        // (2) Immediately after mining wall #1, RecloseAfterMine sets Opened=false so wall #2 triggers a fresh 20-tile comparison.
        bool reclosed = wn.RecloseAfterMine() && !wn.Opened;
        var wall2Closed = new PlanStub { Est = 30, Partial = false }; // 18 tiles longer than open (est 12) and past lowerBound (30-4>20): enters Switch and takes closed detour
        var wall2Open = new PlanStub { Est = 12, Partial = false, BreaksPlaced = true };
        int openCallsWall2 = 0;
        var pWall2 = wn.Plan(() => { wn.Asked++; return wall2Closed; }, () => wn.Asked, 4, () => { openCallsWall2++; return wall2Open; }, p => p.Est, p => p.BreaksPlaced, () => true, p => true, null);
        bool wall2Compared = pWall2 == wall2Closed && !wn.Opened && openCallsWall2 == 1;
        var wall2ClosedLong = new PlanStub { Est = 35, Partial = false }; // 23 tiles longer than open (est 12): re-opens for wall #2
        var pWall2Long = wn.Plan(() => { wn.Asked++; return wall2ClosedLong; }, () => wn.Asked, 4, () => { openCallsWall2++; return wall2Open; }, p => p.Est, p => p.BreaksPlaced, () => true, p => true, null);
        bool wall2ReopensWhenOver20 = pWall2Long == wall2Open && wn.Opened && wn.OpenedNow && openCallsWall2 == 2;

        Program.Check(initState && staysFenced && recloseIgnoredWhileFenced && afterEscape && fullClosedEscapes
                      && openedNormal && replanProceeds && reclosed && wall2Compared && wall2ReopensWhenOver20,
            $"DF5B-Fenced/Reclose: init={initState} staysFenced={staysFenced} fencedReclose={recloseIgnoredWhileFenced} afterEsc={afterEscape} fullEsc={fullClosedEscapes} normal={openedNormal} replan={replanProceeds} reclosed={reclosed} wall2Cmp={wall2Compared} wall2Open={wall2ReopensWhenOver20}");
    }

    static void PartialBoundary()
    {
        // Complete closed route vs partial open route: Switch refuses digging and KeepPlain keeps round route.
        var swCompleteVsPartial = DigFillRules.Switch(50, 12, true, true, true, closedPartial: false, openPartial: true);
        var swPartialVsComplete = DigFillRules.Switch(50, 12, true, true, true, closedPartial: true, openPartial: false);
        bool kpCompleteVsPartial = DigFillRules.KeepPlain(50, 12, roundPartial: false, plainPartial: true);
        bool kpPartialVsComplete = DigFillRules.KeepPlain(50, 12, roundPartial: true, plainPartial: false);

        // TunnelSkill saves _initAllowEdge/_initEdgeOk before policy.OpenOwnEdge and restores on escape/reclose.
        string tn = NoComments(Src("AITunnelSkill.cs"));
        int saveInit = tn.IndexOf("_initAllowEdge = _allowEdge;", StringComparison.Ordinal);
        int openEdge = tn.IndexOf("if (policy.OpenOwnEdge)", StringComparison.Ordinal);
        bool initOrder = saveInit > 0 && openEdge > saveInit
            && tn.Contains("p => p.TotalEst") && tn.Contains("p => p.partial")
            && tn.Contains("_fw.RecloseAfterMine()")
            && !tn.Contains("TryFirstFillTile") && !tn.Contains("PermitWall");

        Program.Check(!swCompleteVsPartial.Dig && swPartialVsComplete.Dig
                      && !kpCompleteVsPartial && kpPartialVsComplete && initOrder,
            $"DF5B-PartialBoundary: swCvP={swCompleteVsPartial.Dig} swPvC={swPartialVsComplete.Dig} kpCvP={kpCompleteVsPartial} kpPvC={kpPartialVsComplete} initOrder={initOrder}");
    }

    static void CombatQ5AndGatherSplit()
    {
        // PlanOpen uses CombatDig (3rd bool); OnMined returns Mined.None when combatDig=true.
        bool poNormal = DigFillRules.PlanOpen(true, false, false, true, -1, 5);
        bool poCombat = !DigFillRules.PlanOpen(true, false, true, true, -1, 5);
        bool omCombat = DigFillRules.OnMined(true, true, true, true, false, combatDig: true) == DigFillRules.Mined.None
            && DigFillRules.OnMined(true, true, false, false, false, combatDig: true) == DigFillRules.Mined.None;
        var wCombat = new DigFillWalk { FillOn = true, CombatDig = true };
        bool walkNoDebt = wCombat.Mined(1, 2, 9, 1, true, false, true) == DigFillRules.Mined.None && !wCombat.AnyOpen && !wCombat.StartTrapped(true);

        // Combat.cs Q5 wiring: ReachKind.Open/Door skip, !partial && Open on et + 4 neighbors with AheadOpen, digCombat=true.
        string combat = NoComments(Src("AIBrain.Candidates.Combat.cs"));
        bool combatOk = combat.Contains("if (er.kind == ReachKind.Open || er.kind == ReachKind.Door) continue;")
            && combat.Contains("foreach (var step in AheadOpen(et)) yield return step;")
            && combat.Contains("if (openWay != null && !openWay.partial && openWay.Open) continue;")
            && combat.Contains("foreach (var step in AheadOpen(nt)) yield return step;")
            && combat.Contains("if (nw != null && !nw.partial && nw.Open) { hasOpenNeighbor = true; break; }")
            && combat.Contains("digOpenEnough = true, digCombat = true");

        // TunnelSkill CombatDig watch wiring: lightweight tick watch (enemy death + fast in-view door reach, no sync Plan),
        // step-boundary CombatStepCheck deduplicated per frame (_combatStepFrame), and _startPending reset in StopCombatDig and CombatStepCheck.
        string ts = NoComments(Src("AITunnelSkill.cs"));
        string watchBody = MethodBody(ts, "private bool CombatWatch(");
        string stepCheckBody = MethodBody(ts, "private bool CombatStepCheck(");
        string stopCombatBody = MethodBody(ts, "private void StopCombatDig(");
        string noteBrokenBody = MethodBody(ts, "private void NoteBrokenMineChild(");
        bool tsOk = ts.Contains("public Entity CombatTarget;")
            && ts.Contains("_fw.CombatDig = CombatDig;")
            && ts.Contains("if (CombatDig && CombatWatch(server, player, now)) return BodyInput.Idle;")
            && stepCheckBody.Contains("if (_combatStepFrame == frame) return false;")
            && stepCheckBody.Contains("_startPending = false;")
            && stopCombatBody.Contains("_startPending = false;")
            && stopCombatBody.Contains("NoteBrokenMineChild(server, _child, false);")
            && noteBrokenBody.Contains("if (_fw.RecloseAfterMine())")
            && watchBody.Contains("StopCombatDig(server, player, \"전투 대상이 사라져 벽 파기 중단\")")
            && watchBody.Contains("StopCombatDig(server, player, \"전투 대상까지 열린 길이 생겨 벽 파기 중단\")")
            && ts.Contains("AIWayLayer.Cell.ReachInViewDoors")
            && watchBody.Length > 0 && !watchBody.Contains("HasCombatOpenWay") && !watchBody.Contains("AITunnel.Plan") && !watchBody.Contains("_child.Cleanup");

        // Gather.cs direct gather placed-wall filter + breakables 20-tile placed-wall comparison, standable side priority, digWall=false, digArrive=0.5f, digOpenEnough=false.
        string g = NoComments(Src("AIBrain.Candidates.Gather.cs"));
        bool gatherOk = g.Contains("if (placedWall != null && placedWall(w.p, obj)) continue;")
            && g.Contains("foreach (var step in AheadOpen(s)) yield return step;")
            && g.Contains("bool openComplete = ow != null && !ow.partial && ow.Open;")
            && g.Contains("if (openComplete && (long)ow.TotalEst - pl.TotalEst <= DigFillRules.LongerTiles) { doorBreak = true; break; }")
            && g.Contains("digWall = false, digArrive = 0.5f, digOpenEnough = false, digCombat = false")
            && g.Contains("옆 칸에 도착하면 끝(부수기는 따로).");

        // Pre-start placed-wall guards preserved (MineStale / DigStale / AIGatherRuntime.Check); per-frame GuardStop removed.
        string act = NoComments(Src("AIActions.cs"));
        string mine = NoComments(Src("AIMineSkill.cs"));
        string ag = NoComments(Src("AIGathering.cs"));
        bool guardOk = !mine.Contains("GuardStop")
            && !act.Contains("MakeGuardedMine")
            && act.Contains("Stale = MineStale")
            && act.Contains("CombatDig = c.digCombat, CombatTarget = c.digCombat ? c.entity : Entity.Null")
            && act.Contains("TunnelSkill.CombatOpenWayNow(server, player, c.entity)")
            && ag.Contains("AIWayLayer.PlacedWallCloser(server, player)(target.Tile, wobj)")
            && !ag.Contains("GuardStop");

        Program.Check(poNormal && poCombat && omCombat && walkNoDebt && combatOk && tsOk && gatherOk && guardOk,
            $"DF5B-Q5: po={poNormal}/{poCombat} om={omCombat} walk={walkNoDebt} combat={combatOk} ts={tsOk} gather={gatherOk} guard={guardOk}");
    }

    static void DigFillFiveHoles()
    {
        // 1A: ErrandOpenNow, DigFillWalk.Pending, FillWatchCut (4 presses not pressing, 12s elapsed).
        bool errandOpen = AIInventoryRules.ErrandOpenNow(1.5f, 2.0f, false)
            && !AIInventoryRules.ErrandOpenNow(1.5f, 2.0f, true)
            && !AIInventoryRules.ErrandOpenNow(2.5f, 2.0f, false);
        var wf = new DigFillWalk { FillOn = true };
        bool pendingStates = !wf.Pending(false) && wf.Pending(true);
        wf.Mined(1, 1, 9, 1, true, false, true); // not fillMode yet -> OweAtEnd only
        bool notPendingOweOnly = !wf.Pending(false);
        wf.FillMode = true;
        wf.Mined(1, 2, 9, 1, true, false, true); // Dug
        bool pendingDug = wf.Pending(false);
        bool watchCut = DigFillRules.FillWatchCut(3, false, 5f) == null
            && DigFillRules.FillWatchCut(4, true, 5f) == null
            && DigFillRules.FillWatchCut(4, false, 5f) != null
            && DigFillRules.FillWatchCut(1, true, 12.1f) != null
            && DigFillRules.FillWatchCut(0, false, DigFillRules.FillElapsed(-1f, 30f)) == null
            && DigFillRules.FillWatchCut(1, true, DigFillRules.FillElapsed(15f, 27.1f)) != null;

        // 1C: DigFillDebt.KeepCounts + AIShareRules SurplusOf/TidyPlan with DebtKeep (including chestsort.off and stash=0).
        DigFillDebt.ClearAll();
        DigFillDebt.SyncWorld("wA");
        var d = DigFillDebt.Of("claude");
        d.Add(10, 0, 100, 1, "dig:10,0", "cut", true);
        d.Add(11, 0, 200, 2, "dig:11,0", "cut", true);
        var keep = d.KeepCounts(new List<(int id, int n)> { (100, 2), (200, 1) });
        bool keepCountsOk = keep.TryGetValue(100, out int k100) && k100 == 1 && keep.TryGetValue(200, out int k200) && k200 == 1;
        var tidyOff = new TidyItem { Item = "WallWoodBlock", Kind = ShareKind.Block, Bag = 5, On = false, DebtKeep = 2 };
        var tidyStash0 = new TidyItem { Item = "WallWoodBlock", Kind = ShareKind.Block, Bag = 5, On = true, Stash = 0, DebtKeep = 2 };
        var planOff = AIShareRules.TidyPlan(new[] { tidyOff }, null, AIShareRules.TidyAt.T1);
        var planStash0 = AIShareRules.TidyPlan(new[] { tidyStash0 }, null, AIShareRules.TidyAt.T1);
        bool tidyOk = planOff.Count == 1 && planOff[0].Put == 3 && planOff[0].Keep == 2
            && planStash0.Count == 1 && planStash0[0].Put == 3 && planStash0[0].Keep == 2;

        // 1D: 8-arg Rows excludes <0.8f before spending blocks, prioritizes [0.8, 32] inner-first then nearer; SyncWorld clears across worlds.
        d.Items.Clear();
        d.Add(0, 0, 100, 1, "under", "under", true);   // dist 0.0 < 0.8 (skipped before allocating block)
        d.Add(50, 0, 100, 1, "far", "far", true);      // dist 50 > 32
        d.Add(5, 0, 100, 1, "near1", "near1", true);   // dist 5 in [0.8, 32]
        var rows = d.Rows(new List<(int id, int n)> { (100, 1) }, 10f, 0f, 0f, DigFillRules.StandOffTiles, DigFillDebt.DebtMaxDist, out var noBlk, out var exp);
        bool rowsOk = rows.Count == 1 && rows[0].it.X == 5 && noBlk.Count == 1 && noBlk[0].X == 50 && exp.Count == 0;
        // Overlap stale preserves Tries; non-overlap stale increments Tries as usual.
        string personOverlap = StillBodies.Note(5f, 0f, 5, 0, 4f);
        string objOverlap = AIPlaceGrid.OverlapNote("Chest", 5f, 0f, 5, 0);
        bool overlapStaleOk = DigFillRules.IsOverlapStale(personOverlap)
            && DigFillRules.IsOverlapStale(objOverlap)
            && !DigFillRules.IsOverlapStale("설 칸이 없음")
            && AIRunGate.IdleHold(false, true, false, false, false, false, false, false, false)
            && !AIRunGate.IdleHold(false, true, false, false, false, true, false, false, false);
        DigFillDebt.SyncWorld("wA");
        bool sameWorldKept = DigFillDebt.Of("claude").Count == 3;
        DigFillDebt.SyncWorld("wB");
        bool otherWorldCleared = DigFillDebt.Of("claude").Count == 0;
        DigFillDebt.ClearAll();

        // 1E: MineNoPickupWait waits on fillMine and on targetCell.
        bool pickup1E = !DigFillRules.MineNoPickupWait(false, true)
            && !DigFillRules.MineNoPickupWait(true, false)
            && DigFillRules.MineNoPickupWait(false, false);

        // Source wiring checks for 1A..1E (no new .Loaded calls outside AITileReader).
        string inv = NoComments(Src("AIInventory.cs"));
        string ts = NoComments(Src("AITunnelSkill.cs"));
        string mine = NoComments(Src("AIMineSkill.cs"));
        string place = NoComments(Src("AIPlace.cs"));
        string bw = NoComments(Src("AIBrain.BaseWalls.cs"));
        string ss = NoComments(Src("AIBrain.StepScript.cs"));
        string loop = NoComments(Src("AIBrain.Loop.cs"));
        string mod = NoComments(Src("AIPlayerSpikeMod.cs"));
        string tidy = NoComments(Src("AIShare.Tidy.cs"));
        string edgePlace = NoComments(Src("AIEdge.Place.cs"));
        string coreDf = NoComments(Src("Core/AIDigFill.cs"));
        string tsTick = MethodBody(ts, "public override BodyInput Tick(");
        string fillFailedBody = MethodBody(ts, "private void FillFailed(");
        string placeTick = MethodBody(place, "public override BodyInput Tick(");
        string debtFallback = MethodBody(placeTick, "if (DebtFill && _target.HasValue)");
        string debtEndedBody = MethodBody(bw, "internal static void DigFillDebtEnded(");
        string tryPickBody = MethodBody(ss, "private static bool TryPickBaseFill(");
        string decidesBody = MethodBody(ss, "private static bool StepScriptDecides(");
        string pickSafeBody = MethodBody(ss, "private static bool StepScriptPickSafe(");
        string applyBody = MethodBody(ss, "private static void StepScriptApply(");
        string frameBody = MethodBody(ss, "private static void StepScriptFrame(");
        bool wire1A = inv.Contains("AIInventoryRules.ErrandOpenNow(view.dist, AIBase.ChestReach, _errandWalk?.FillPending == true || _lookWalk?.FillPending == true)")
            && ts.Contains("public bool FillPending => _fw.Pending(_childMine);")
            && tsTick.Contains("DigFillRules.FillWatchCut(fps.Presses, bi.secondary, now - _child.StartTime)")
            && tsTick.Contains("if (actualWall == _fillBlock && _fillBlock != ObjectID.None && fps.Presses > 0)")
            && tsTick.Contains("try { AIEdge.NotePlaced(server, _fillBlock, _childTarget); }")
            && tsTick.Contains("AIPlacedWallBook.Note(server, _fillBlock, _childTarget);")
            && tsTick.Contains("AIPlacedWallBook.NoteFallback(server, actualWall, _childTarget);")
            && fillFailedBody.Contains("if (place is PlaceSkill ps && ps.TileFault && !DigFillRules.IsOverlapStale(place.Reason))");
        bool wire1B = mine.Contains("internal bool WallBroken => _goneAt > 0f;")
            && ts.Contains("NoteBrokenMineChild(server, c, true);")
            && ts.Contains("NoteBrokenMineChild(server, c, false);")
            && ts.Contains("NoteBrokenMineChild(server, _child, false);")
            && !ts.Contains(".Loaded(") && !place.Contains(".Loaded(") && !bw.Contains(".Loaded(");
        bool wire1C = tidy.Contains("AvailWallBagOf(") && tidy.Contains(".KeepCounts(availWallBag)") && tidy.Contains("row.DebtKeep = dk;");
        bool wire1D = place.Contains("public bool DebtFill;")
            && debtFallback.Contains("DigFillRules.FillElapsed(_debtSettleStart, now)")
            && place.Contains("if (_debtSettleStart < 0f) _debtSettleStart = now;")
            && debtFallback.Contains("if (actualWall == _item && _item != ObjectID.None && _presses > 0)")
            && debtFallback.Contains("AIEdge.NotePlaced(server, _item, _target.Value);")
            && debtFallback.Contains("AIPlacedWallBook.Note(server, _item, _target.Value);")
            && debtFallback.Contains("AIPlacedWallBook.NoteFallback(server, actualWall, _target.Value);")
            && !debtFallback.Contains("if (have < _before)")
            && !place.Contains("DebtGiveUp")
            && bw.Contains("placeDebtFill = true") && bw.Contains("AIShare.AvailWallBag(server, player)")
            && bw.Contains("if (DigFillRules.IsOverlapStale(why)) return;")
            && debtEndedBody.Contains("if (!ps.DebtFill) return;")
            && debtEndedBody.Contains("if (s.Status == SkillStatus.Done)") && debtEndedBody.Contains("d.Remove(x, y);")
            && debtEndedBody.Contains("ps.TileFault && !DigFillRules.IsOverlapStale(s.Reason)")
            && !bw.Contains("DebtGiveUp")
            && tryPickBody.Contains("if (now < st.BackoffUntil) return false;")
            && decidesBody.Contains("return !prefetch && (DebtWorkReady() || DebtIdleNoLlm(S.Preparation));")
            && pickSafeBody.Contains("if (TryPickBaseFill(server, player, now, prepared, o, cands)) return true;")
            && pickSafeBody.Contains("if (DebtIdleNoLlm(prepared))")
            && applyBody.Contains("ApplyDebtPick(server, player, now);")
            && frameBody.Contains("DebtWorkReady()")
            && ss.Contains("DebtStaleBackoff = 10f")
            && edgePlace.Contains("TeamDoorTiles()") && edgePlace.Contains("ExtraWalkDoorTiles")
            && !coreDf.Contains("CellDepth")
            && loop.Contains("IdleInCharge || TidyWaitInCharge || DebtWorkReady()")
            && loop.Contains("if (!ssNow && !DebtWorkReady() && !CostAllows(now)) return;")
            && mod.Contains("DigFillDebt.ClearAll();");
        bool wire1E = ts.Contains("DigFillRules.MineNoPickupWait(_targetIsWall && math.all(w.p == _target), _childMine)");

        Program.Check(errandOpen && pendingStates && notPendingOweOnly && pendingDug && watchCut
                      && keepCountsOk && tidyOk && rowsOk && overlapStaleOk && sameWorldKept && otherWorldCleared && pickup1E
                      && wire1A && wire1B && wire1C && wire1D && wire1E,
            $"DF5B-Holes: 1A={errandOpen}/{pendingStates}/{notPendingOweOnly}/{pendingDug}/{watchCut}/{wire1A} 1B={wire1B} 1C={keepCountsOk}/{tidyOk}/{wire1C} 1D={rowsOk}/{overlapStaleOk}/{sameWorldKept}/{otherWorldCleared}/{wire1D} 1E={pickup1E}/{wire1E}");
    }
}
