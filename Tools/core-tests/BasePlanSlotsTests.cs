// BASEPLANSLOTS: 기지 설계 ①단계 B9 Core (Core/AIBasePlanSlots.cs, the plan: place in Core/AIPlaces.cs, the ① rules' plan walk and
// wait in Core/AICraftScript.cs; design.md 2026-11-15-기지설계-1단계 2.3 · 4.1 · 6.1 · 9장 B9 줄): the main base (M7), a slot for an
// item (own item → generic same size → generic bigger; G2 holds), the hook's answer (Old · Place · Walk · Wait · Stop: no design
// and the first one coming waits 2 min, no slot waits 3 min, stuck / claude down stops), the plan: form, and C4 · C9 · C5 · C6 —
// the walk to the slot, the wait that is not blocked and stops the clock (H1: 2 min 30 s), the stop that blocks.
using System;
using System.Collections.Generic;

public static class BasePlanSlotsTests
{
    public static void Run() { MainBase(); Fits(); Pick(); Holds(); Decide(); DefersItemsAndSig(); PlanPlace(); Script(); Wired(); NamedSlotTry(); RootCutStep(); FacilitySlot(); }

    // T14: the slot of a facility gone is kept for that item alone, then open to any of its kind again
    static void FacilitySlot()
    {
        var slots = new List<BasePlanSlot> { S("s1", "station", 0, 0, 1, 1), S("s2", "station", 3, 0, 1, 1, BasePlanSlot.Placed), S("s3", "chest", 6, 0, 1, 1, BasePlanSlot.Placed) };
        slots[1].Seen = "CookingPot"; slots[1].PlacedBy = "Gemini"; slots[2].Seen = "InventoryChest";
        var kept = AIBasePlanSlots.FacilitySlot(slots, "CookingPot", 3, 0, true);
        bool named = kept?.Id == "s2" && kept.Item == "CookingPot" && kept.State == BasePlanSlot.Free && kept.Seen == "" && kept.PlacedBy == "" && AIBasePlanSlots.FacilitySlot(slots, "CookingPot", 3, 0, true) == null;
        var pot = AIBasePlanSlots.Ordered(slots, "CookingPot", 1, 1, "Claude", 0, null); var other = AIBasePlanSlots.Ordered(slots, "Furnace", 1, 1, "Claude", 0, null);
        Program.Check(named && pot.Count == 2 && pot[0].Id == "s2" && other.Count == 1 && other[0].Id == "s1",
            $"BASEPLANSLOTS T14 a gone facility's slot: its own item takes it first ({pot[0].Id}), another item not at all");
        var open = AIBasePlanSlots.FacilitySlot(slots, "CookingPot", 3, 0, false);
        bool again = open?.Id == "s2" && open.Item == "station" && AIBasePlanSlots.Ordered(slots, "Furnace", 1, 1, "Claude", 0, null).Count == 2;
        var chest = AIBasePlanSlots.FacilitySlot(slots, "InventoryChest", 6, 0, false);
        slots[0].State = BasePlanSlot.Bad; slots[1].ForMove = "m1";
        Program.Check(again && chest?.Id == "s3" && chest.Item == "chest" && chest.State == BasePlanSlot.Free && AIBasePlanSlots.FacilitySlot(slots, "Furnace", 0, 0, true) == null && AIBasePlanSlots.FacilitySlot(slots, "Furnace", 3, 0, true) == null
                      && AIBasePlanSlots.FacilitySlot(slots, "Furnace", 9, 9, true) == null && AIBasePlanSlots.FacilitySlot(null, "Furnace", 0, 0, true) == null,
            "BASEPLANSLOTS a facility standing elsewhere now: its old slot free and open to any of its kind; a bad slot, one kept for a move, no slot there → nothing");
        // a slot made for a facility that stood there keeps its item
        var seen = new List<BasePlanSlot> { S("s1", "Furnace", 0, 0, 1, 1, BasePlanSlot.Placed) }; seen[0].By = "seen"; seen[0].Seen = "Furnace";
        var line = AIBasePlanSlots.FacilitySlot(seen, "Furnace", 0, 0, true); bool free = line != null && line.State == BasePlanSlot.Free && line.Item == "Furnace";
        bool stays = AIBasePlanSlots.FacilitySlot(seen, "Furnace", 0, 0, false) == null && seen[0].Item == "Furnace";
        seen[0].State = BasePlanSlot.Placed; seen[0].Seen = "Furnace"; var moved = AIBasePlanSlots.FacilitySlot(seen, "Furnace", 0, 0, false);
        Program.Check(free && stays && moved != null && moved.State == BasePlanSlot.Free && moved.Item == "Furnace", "BASEPLANSLOTS a slot of a facility seen standing: free once it is gone, its item kept");
    }

    static string Src(string rel) => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static string NoComments(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"//[^\n]*", "");

    // the game lines (B9): the hook first in AIPlaceSpot.Candidates (off: null at its first line → as before byte for byte), the place goal
    // asks it with its target and keeps it out of the area's options, the placing and the refusal noted, the share skip lets the slot go,
    // can_do.place leaves a stopped item out, the ① rules' role and facts; the design read only through AIBasePlan (its one game file)
    static void Wired()
    {
        string place = NoComments(Src("AIPlace.cs")), places = NoComments(Src("AIPlaces.cs")), hook = NoComments(Src("AIBasePlanPlace.cs")), cs = NoComments(Src("AIBrain.CraftScript.cs"));
        int sig = place.IndexOf("bool areaOnly, PlaceHold hold = null, bool plan = true)", StringComparison.Ordinal);
        int opt = place.IndexOf("string planNone = null;\n        var planned = plan ? AIBasePlanPlace.Options(server, player, item, head, why, progress, toBlocks, out planNone) : null;", StringComparison.Ordinal);
        if (opt < 0) opt = place.IndexOf("string planNone = null;\r\n        var planned = plan ? AIBasePlanPlace.Options(server, player, item, head, why, progress, toBlocks, out planNone) : null;", StringComparison.Ordinal);
        int back = place.IndexOf("if (planned != null) { none = planNone; outside = 0; return planned; }", StringComparison.Ordinal), res = place.IndexOf("var res = new List<AICandidate>();", sig, StringComparison.Ordinal);
        Program.Check(sig > 0 && opt > sig && back > opt && res > back && place.Contains("if (_spot != null) AIBasePlanPlace.NotePlaced(server, _item, _spot.anchor);") && place.Contains("AIBasePlanPlace.Refused(item, anchor);")
                      && System.Text.RegularExpressions.Regex.IsMatch(hook, @"out string none, int2\? at = null, string onlyId = null, float reachR = 0f\)\s*\{\s*none = null; LastWalkBack = false;\s*if \(!AIBasePlan\.On\) return null;"),
            "BASEPLANSLOTS wired: the hook first in AIPlaceSpot.Candidates (baseplan.off → null at its first line: the options as before), PlaceSkill's placing and the game's refusal noted");
        Program.Check(places.Contains(", plan: false)") && places.Contains("var po = AIBasePlanPlace.Options(server, player, g.item,") && places.Contains("if (PlanPlace(t) && AIBasePlanPlace.PlacedInPlan(item, at)) return true;")
                      && places.Contains("if (skip != null) { AIBasePlanPlace.Release(\"share check: \" + skip);") && !places.Contains("if (!d.Go) { AIBasePlanPlace.Release(") && places.Contains("!(inBase && AIBasePlanPlace.PlaceStopped(server, kv.Key))") && places.Contains("case \"plan\":")
                      && cs.Contains("if (AIBasePlanPlace.IsWalk(c) && (Goal.kind == GoalKind.Craft") && cs.Contains("AIBasePlanPlace.ScriptFacts(out string planWait, out string planStop);") && cs.Contains("?? cands.Find(AIBasePlanPlace.IsWalk);"),
            "BASEPLANSLOTS wired: the place goal asks the hook with its target (base · here · core · farm · station: · chest: · pot: · plan:) and leaves it out of the area's options, counts a placing on the slot, lets the slot go when the share check skips; can_do.place (H6); the ① rules' PlanSlotWalk role, facts and the team station (G1)");
        Program.Check(!System.Text.RegularExpressions.Regex.IsMatch(hook, @"\b(AIBasePlanFlow|BasePlanBrain|BasePlanLook|SignalNow|BasePlanJudgeMap|PlanPlaceHold|AIBasePlanSet|BasePlanRecord|AIBaseArea)\b")
                      && hook.Contains("AIBasePlan.PlanSlots(out bool pending, out int judge)") && hook.Contains("if (plan.walls.Count > 0)"),
            "BASEPLANSLOTS wired: the hook reads the design through AIBasePlan only (no flow, brain, record or S4 type), and walks to a far slot only on a way with no wall to break (6.1 벽 뚫기 0)");
        // review-b9 (HEAD): the walk-only search (꼭 3), the S-slot written (꼭 1 H6), the member's place in the base (꼭 2 · 확인 5), a slot
        // in reach that cannot take it left out (확인 6), busy slots not an S-slot, a new design lets the old holds go (좋음 11)
        string plan = BasePlanSources.Placement;
        Program.Check(hook.Contains("AIBrain.PlanC(server, player, tile, out note, walkOnly: true)") && !hook.Contains("AIApproach.FirstCached(")
                      && hook.Contains("if (slots != null) AIBasePlan.NoteSlot(key, ask.Slot == null && !ask.SlotsBusy && !ask.Digging, ask.Digging);")   /* 기지 넓히기 W2 · W3 (2.4, B13): a slot being dug is no S-slot and changes no count */
                      && hook.Contains("var scope = AIBasePlanSlots.Scope(at != null, at != null && InMain(at.Value), memberIn, holdsFree, atTarget, slots != null || pending);")
                      && hook.Contains("bool atTarget = at != null && reachR > 0f && math.distance(me.xz, (float2)at.Value) <= reachR;")
                      && hook.Contains("if (scope == PlanScope.WalkBack && (slots != null || pending))") && hook.Contains("if (scope != PlanScope.Hook) { Clear(member); return null; }")
                      && hook.Contains("bool holdsFree = AIBasePlanSlots.HoldsFree(slots, heldId, item.ToString(), size.x, size.y);")
                      && hook.Contains("if (s.State == BasePlanSlot.Free) _holds.NoWay(s.Id, member, now, slotSide: true, why: note);")
                      && hook.Contains("_holds.NoWay(s.Id, member, now, why: noWay);")
                      && hook.Contains("ask.SlotsBusy = AIBasePlanSlots.Ordered(slots, item.ToString(), size.x, size.y, member, now, null, onlyId, use, dig: dig, match: match).Count > 0;")   /* review-B 확인1: by its use; 기지 넓히기 W2: a slot being dug is not busy */
                      && hook.Contains("if (slots != null && ask.Slot == null && !ask.SlotsBusy && !ask.Digging) { ask.HoldStop = AIBasePlan.PlaceStops(")
                      && hook.Contains("if (slots != null && _holds.NewDesign(slots, judge)) { _refused.Clear(); _wait.Clear(); }") && !hook.Contains("_busyCounted")
                      && plan.Contains("pending = _brain.FirstComing(rec, l, AIBaseArea.On && !AIBaseArea.Loaded);") && plan.Contains("if (_brain.NoteSlot(rec, l, key, stands, UnixSec)) Save(null);")   /* 기지 넓히기 W3: the record read once for the count too */,
            "BASEPLANSLOTS wired (review-b9): a far slot by the walk-only search; the S-slot in the record (H6); outside the main base as before unless holding a free slot; a slot in reach that cannot take the item left out 3 min; busy slots are not an S-slot (no Hold, no widening words); a new design clears holds and refusals; the first design's wait not while claude is down");
        // review-b9-fix (HEAD): the walk itself walk-only (꼭 2: the candidate → TunnelSkill.WalkOnly → both plans of the walk), the place goal
        // walks a member outside back first and offers no old spot (확인 D), a busy stop counted on its slots (확인 B)
        string act = NoComments(Src("AIActions.cs")), tun = NoComments(Src("AITunnelSkill.cs"));
        int walkPlans = System.Text.RegularExpressions.Regex.Matches(tun, @"AITunnel\.Plan\(server, player, _target, out string why, allowEdge: wasFenced && _fw\.Escaped \? _initAllowEdge : _allowEdge, walkOnly: WalkOnly, noExplosive: AvoidExplosive, closeWall: CloseWall, legHint: _trip\?\.Hint \?\? _walkHint, banFill: BanFillNow, maxFills: RemainingMaxFills, extraAvoidZones: AvoidFled \? ExtraAvoidZonesNowFor\(server, player, _target\) : null\);").Count;
        int walkOpen = System.Text.RegularExpressions.Regex.Matches(tun, @"AITunnel\.Plan\(server, player, _target, out _, allowEdge: true, walkOnly: WalkOnly, noExplosive: AvoidExplosive, closeWall: _preClose, legHint: _trip\?\.Hint \?\? _walkHint, banFill: BanFillNow, maxFills: RemainingMaxFills, extraAvoidZones: AvoidFled \? ExtraAvoidZonesNowFor\(server, player, _target\) : null\)").Count;
        int planWay = System.Text.RegularExpressions.Regex.Matches(tun, @"TryPlan\(server, player, out (var )?plan, out string why\)").Count;
        if (!tun.Contains("AITunnel.BeginBodyPlan(server, player, at, _target, allowEdge: _allowEdge, walkOnly: WalkOnly, noExplosive: AvoidExplosive, closeWall: CloseWall, legHint: hint, banFill: BanFillNow, maxFills: RemainingMaxFills, extraAvoidZones: AvoidFled ? ExtraAvoidZonesNowFor(server, player, _target) : null);") || !tun.Contains("plan = PlanWay(server, player, out why, t, _pendingAsk0);")) planWay = -1;
        int wb =places.IndexOf("if (AIBasePlanPlace.LastWalkBack)", StringComparison.Ordinal), area = places.IndexOf("bool inArea = InArea(server, player, t);", StringComparison.Ordinal);
        Program.Check(hook.Contains("c.digWalkOnly = true;") && act.Contains("WalkOnly = c.digWalkOnly,") && walkPlans == 1 && walkOpen == 1 && planWay == 2 && !tun.Contains("_allowEdge, false, false, AvoidExplosive") && !tun.Contains("true, false, false, AvoidExplosive")
                      && wb > 0 && area > wb && places.IndexOf("AreaGo(server, player, curKey, t, $\"{g.item}을(를) 기지 설계 자리에 놓으려고\", res);", wb, StringComparison.Ordinal) is int go && go > wb && go < area
                      && hook.Contains("if (a.Reason == PlanPlaceAnswer.Busy) BusyStopped(slots, item, size, member, now, now - ask.WaitedMs, onlyId, dig);")
                      && hook.Contains("_holds.Hold(s.Id, member, now); _holds.BusyReset(s.Id);"),
            $"BASEPLANSLOTS wired (review-b9-fix): the slot walk plans and replans walk-only (candidate → TunnelSkill.WalkOnly → its {walkPlans} plans: no wall in the base broken); a place goal in the base with the member outside walks back before the area's old spots; a busy stop counted on its slots (third → bad), a slot placed on starts again");
        // review-b9-fix2 (HEAD): the walk back that goes on is not a blocked target (꼭 1); the place goal passes its arrive radius (확인 2);
        // The busy count is Core's. The base design's slot and boundary walks both stay walk-only.
        Program.Check(places.Contains("string wb = AIPlaces.WalkBackWhy(s.LastWhy?.Detail ?? \"\", g.item.ToString(), t.Label, out bool wbBlocked);")
                      && places.Contains("s.LastWhy = string.IsNullOrEmpty(wb) ? PlaceNoChoiceFact.Empty : new PlaceNoChoiceFact(false, PlaceNoChoiceKind.NoRoute, wb);")
                      && places.Contains("if (wbBlocked) AIPlaceSpot.NoteBlocked(player, s.LastWhy.Detail);")
                      && !places.Contains("먼저 기지 안으로 돌아가야 하는데 {t.Label}(으)로 갈 길이 없음")
                      && places.Contains("t.Ref.Kind == \"plan\" ? t.Ref.Item : null, t.ArriveR);")
                      && hook.Contains("foreach (var (s, n) in _holds.CountBusy(slots, item.ToString(), size.x, size.y, member, now, waitSince, onlyId, dig))") && !hook.Contains("_holds.BusyStop("),
            "BASEPLANSLOTS wired (review-b9-fix2): the walk back into the base — a walk that goes on is 'walking back' (no blocked target), no way is said as the search found it; the place goal's arrive radius reaches the hook; the busy count is Core's CountBusy");
        string scripts = System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var setters = new List<string>(); int sets = 0;
        foreach (var f in System.IO.Directory.GetFiles(scripts, "*.cs", System.IO.SearchOption.AllDirectories))
        {
            int n = System.Text.RegularExpressions.Regex.Matches(NoComments(System.IO.File.ReadAllText(f).Replace("\r\n", "\n")), @"digWalkOnly\s*=\s*true").Count;
            if (n > 0) { setters.Add(System.IO.Path.GetFileName(f)); sets += n; }
        }
        Program.Check(sets == 2 && setters.Count == 2 && setters.Contains("AIBasePlanPlace.cs") && setters.Contains("AIPlaces.cs") &&
                      places.Contains("walk.digWalkOnly = true;") && places.Contains("out note, walkOnly: true), out int2 stand"),
            $"BASEPLANSLOTS digWalkOnly: the slot and boundary walks keep the no-dig route ({string.Join(", ", setters)}: {sets})");
    }

    static void NamedSlotTry()
    {
        var slots = new List<BasePlanSlot> { S("s1", "station", 0, 0, 2, 2), S("s2", "station", 4, 0, 2, 2), S("s3", "station", 8, 0, 2, 2, BasePlanSlot.Placed) };
        var holds = new PlanSlotHolds();
        holds.NewDesign(slots);
        holds.NoWay("s2", "Claude", 0, false, "길 막힘");
        bool infoBefore = holds.LeftOutInfo("s2", "Claude", 1000, out long leftMs, out string why) && leftMs == PlanSlotHolds.NoWayMs - 1000 && why == "길 막힘";
        var named = AIBasePlanSlots.Ordered(slots, "Workbench", 2, 2, "Claude", 1000, holds, onlyId: "s2");
        var auto = AIBasePlanSlots.Ordered(slots, "Workbench", 2, 2, "Claude", 1000, holds);

        // Confirmed constraints still block onlyId: HeldByOther, Placed, Digging.
        holds.Hold("s2", "Gemini", 1000);
        var heldOther = AIBasePlanSlots.Ordered(slots, "Workbench", 2, 2, "Claude", 1000, holds, onlyId: "s2");
        holds.ReleaseSlot("s2");
        var placed = AIBasePlanSlots.Ordered(slots, "Workbench", 2, 2, "Claude", 1000, holds, onlyId: "s3");
        var digging = AIBasePlanSlots.Ordered(slots, "Workbench", 2, 2, "Claude", 1000, holds, onlyId: "s2", dig: new HashSet<(int x, int y)> { (4, 0) });

        // ClearNoWay drops the stale LeftOut memory on success.
        holds.ClearNoWay("s2", "Claude");
        bool cleared = !holds.LeftOutInfo("s2", "Claude", 1000, out _, out _);

        // NamedFailed defers immediately at WaitedMs == 0.
        var ask = new PlanPlaceAsk { On = true, BaseItem = true, InMainBase = true, HasPlan = true, Item = "Workbench", W = 2, H = 2, SlotsBusy = true, NamedFailed = true, WaitedMs = 0 };
        var ans = AIBasePlanSlots.Decide(ask);
        bool deferNow = ans.Act == PlanPlaceAct.Defer && ans.Reason == PlanPlaceAnswer.NamedFailed && ans.Key == "";

        string hook = NoComments(Src("AIBasePlanPlace.cs"));
        bool wired = hook.Contains("ask.NamedFailed = onlyId != null && tried.Count > 0 && ask.Slot == null && accessBlocked.Count == 0;")
            && hook.Contains("if (a.Reason != PlanPlaceAnswer.NamedFailed) _defers.Note(")
            && hook.Contains("_holds.ClearNoWay(s.Id, member);")
            && hook.Contains("_holds.ClearNoWay(a.Slot.Id, member);")
            && hook.Contains("_note[member] = (AIGoals.GoalRevision, Time.realtimeSinceStartup, a.Why + triedText, \"\");")
            && hook.Contains("_note[member] = (AIGoals.GoalRevision, Time.realtimeSinceStartup, \"\", a.Why + tried);");

        Program.Check(infoBefore && named.Count == 1 && named[0].Id == "s2" && auto.Count == 1 && auto[0].Id == "s1"
            && heldOther.Count == 0 && placed.Count == 0 && digging.Count == 0 && cleared && deferNow && wired,
            $"BASEPLANSLOTS onlyId LeftOut bypass & NamedFailed: info={infoBefore} named={named.Count} auto={auto.Count} constraints={heldOther.Count}/{placed.Count}/{digging.Count} cleared={cleared} defer={ans.Act}/{ans.Reason} wired={wired}");
    }

    static void RootCutStep()
    {
        bool okVisible = AIBasePlanSlots.TryRootCutStep(0, new[] { (3, 4, true, false, true), (4, 4, true, false, false) }, out var first)
            && first == (3, 4);
        bool rejFill = !AIBasePlanSlots.TryRootCutStep(1, new[] { (3, 4, true, false, true) }, out _);
        bool rejWall = !AIBasePlanSlots.TryRootCutStep(0, new[] { (3, 4, true, false, true), (4, 4, false, false, true) }, out _);
        bool rejProtected = !AIBasePlanSlots.TryRootCutStep(0, new[] { (3, 4, true, false, true), (4, 4, true, true, true) }, out _);
        bool rejUnseen = !AIBasePlanSlots.TryRootCutStep(0, new[] { (3, 4, true, false, false) }, out _);
        bool rejEmpty = !AIBasePlanSlots.TryRootCutStep(0, Array.Empty<(int, int, bool, bool, bool)>(), out _);
        var sides1 = AIBasePlanSlots.PlaceSideTiles(5, 5, 1, 1);
        var sides2 = AIBasePlanSlots.PlaceSideTiles(5, 5, 2, 2);
        bool sidesOk = sides1.Count == 4 && sides1.Contains((4, 5)) && sides1.Contains((6, 5)) && sides1.Contains((5, 4)) && sides1.Contains((5, 6))
            && !sides1.Contains((4, 4)) && !sides1.Contains((6, 6))
            && sides2.Count == 8 && !sides2.Contains((4, 4)) && !sides2.Contains((7, 7));
        Program.Check(okVisible && rejFill && rejWall && rejProtected && rejUnseen && rejEmpty && sidesOk,
            $"BASEPLANSLOTS TryRootCutStep & PlaceSideTiles: ok={okVisible}, rejFill={rejFill}, rejWall={rejWall}, rejProtected={rejProtected}, rejUnseen={rejUnseen}, rejEmpty={rejEmpty}, sides={sidesOk}");
    }

    static BasePlanSlot S(string id, string item, int x, int y, int w, int h, string state = BasePlanSlot.Free, string zone = "craft") =>
        new BasePlanSlot { Id = id, Item = item, X = x, Y = y, W = w, H = h, State = state, Zone = zone };

    static void MainBase()
    {
        // 기지범위-판정-통일 (2026-11-26): the rule moved to the shared judgement AIShareBases.MainAt (AIBasePlanPlace.InMain)
        Program.Check(BaseUnifyTests.MainAtOk(out string mainWhy),
            "BASEPLANSLOTS main base (2.3 M7, now AIShareBases.MainAt): " + mainWhy);
        // a place goal (a target): in the base and the member in it, or holding a free slot → the hook; the member outside → walk back
        // first (review-b9-fix 확인 D: not the area's spots of the old rules on the way); the target outside → as before
        bool goal = AIBasePlanSlots.Scope(true, true, true, false) == PlanScope.Hook && AIBasePlanSlots.Scope(true, true, false, true) == PlanScope.Hook
                    && AIBasePlanSlots.Scope(true, true, false, false) == PlanScope.WalkBack && AIBasePlanSlots.Scope(true, false, true, true) == PlanScope.Old && AIBasePlanSlots.Scope(true, false, false, false) == PlanScope.Old;
        // review-b9-fix 꼭 1: no target (the station of a craft, a chest, a pot): the member in the base → the hook; outside but holding a
        // free slot (its walk to a slot past 20 tiles, over the 20 tile line) → the hook still (not the old spots near the line); else as before
        bool hooks = AIBasePlanSlots.Scope(false, false, true, false) == PlanScope.Hook && AIBasePlanSlots.Scope(false, false, false, true) == PlanScope.Hook
                     && AIBasePlanSlots.Scope(false, false, false, false) == PlanScope.Old && AIBasePlanSlots.Scope(false, true, false, false) == PlanScope.Old;
        Program.Check(goal && hooks,
            "BASEPLANSLOTS scope (review-b9 꼭 2 · 확인 5, review-b9-fix 꼭 1 · 확인 D): a place goal in the main base — the hook with the member inside or holding a free slot, else it walks back first (no old spot on the way); outside the base as before. The craft · cook · chest hooks — the member inside or holding a free slot (past the 20 tile line on its walk) → the hook, else as before");
        // review-b9-fix2 확인 2: a place goal's member within its target's arrive radius has arrived — the hook, though its stand lies
        // outside the main base (a station at the base's edge: the walk back would never end); not for a target outside the base, nor
        // for the hooks with no target
        bool arrived = AIBasePlanSlots.Scope(true, true, false, false, true) == PlanScope.Hook && AIBasePlanSlots.Scope(true, false, false, false, true) == PlanScope.Old
                       && AIBasePlanSlots.Scope(false, false, false, false, true) == PlanScope.Old && AIBasePlanSlots.Scope(true, true, false, false, false) == PlanScope.WalkBack;
        // review-b9-fix2 좋음 7: holding a free slot counts only for the item the slot is for (not another item while the hold lasts)
        var hs = new List<BasePlanSlot> { S("s1", "chest", 0, 0, 1, 1), S("s2", "Workbench", 3, 0, 2, 2), S("s3", "station", 6, 0, 2, 2, BasePlanSlot.Placed) };
        bool holds = AIBasePlanSlots.HoldsFree(hs, "s1", "WoodenChest", 1, 1) && !AIBasePlanSlots.HoldsFree(hs, "s1", "Workbench", 2, 2)
                     && AIBasePlanSlots.HoldsFree(hs, "s2", "Workbench", 2, 2) && !AIBasePlanSlots.HoldsFree(hs, "s2", "Furnace", 2, 2)
                     && !AIBasePlanSlots.HoldsFree(hs, "s3", "Furnace", 2, 2) && !AIBasePlanSlots.HoldsFree(hs, null, "WoodenChest", 1, 1) && !AIBasePlanSlots.HoldsFree(null, "s1", "WoodenChest", 1, 1);
        // review-b9-fix2 꼭 1: the walk back that added no option — the search wrote nothing (the walk goes on) → walking back, not blocked;
        // the search's no way → said as it is, blocked
        string going = AIPlaces.WalkBackWhy("", "Furnace", "Furnace 곁", out bool goingBlocked), noWay = AIPlaces.WalkBackWhy("Furnace 곁(으)로 갈 길 없음(막힘)", "Furnace", "Furnace 곁", out bool noWayBlocked);
        Program.Check(arrived && holds && !goingBlocked && going.Contains("돌아가는 중") && !going.Contains("길 없음") && noWayBlocked && noWay.Contains("갈 길 없음(막힘)"),
            $"BASEPLANSLOTS scope (review-b9-fix2 확인 2 · 좋음 7 · 꼭 1): arrived at the target (its arrive radius) → the hook though the stand is outside the base; a held slot counts only for its own item; the walk back that goes on says '{going}' (not a blocked target), no way says '{noWay}'");
    }

    static void Fits()
    {
        var wb = S("s1", "Workbench", 0, 0, 2, 2); var st = S("s2", "station", 0, 0, 2, 2); var big = S("s3", "station", 0, 0, 3, 2); var ch = S("c1", "chest", 0, 0, 1, 1);
        Program.Check(AIBasePlanSlots.Fits(wb, "Workbench", 2, 2) == 1 && AIBasePlanSlots.Fits(wb, "Furnace", 2, 2) == 0 && AIBasePlanSlots.Fits(st, "Furnace", 2, 2) == 2
                      && AIBasePlanSlots.Fits(st, "CookingPot", 1, 1) == 3 && AIBasePlanSlots.Fits(big, "Anvil", 2, 2) == 3 && AIBasePlanSlots.Fits(st, "Big", 3, 2) == 0
                      && AIBasePlanSlots.Fits(ch, "WoodenChest", 1, 1) == 2 && AIBasePlanSlots.Fits(ch, "Furnace", 1, 1) == 0 && AIBasePlanSlots.Fits(st, "WoodenChest", 1, 1) == 0,
            "BASEPLANSLOTS fits: its own item (1), a generic slot of its kind and size (2), a bigger generic one (3: a 1x1 pot in a 2x2 station slot); another item's slot, a smaller one, the other kind → 0");
        // ②단계 B-fix 1x1: a design made before the fix keeps its 2×2 generic station slots (base-plan.json read as it is); a 1×1
        // station still goes into one (a bigger generic one, 3) — nothing breaks; a new design's 1×1 slot is the same size (2)
        var old = new BasePlanRecord { BaseId = "base" };
        old.Slots.Add(S("s1", "station", -43, 19, 2, 2));
        var set = new AIBasePlanSet(); set.Put(old);
        bool read = AIBasePlanSet.TryRead(set.Write(), out var back) == AIBasePlanSet.ReadResult.Ok;
        var s1 = read ? back.Find("base")?.Slots.Find(x => x.Id == "s1") : null;
        var picked = s1 != null ? AIBasePlanSlots.Pick(back.Find("base").Slots, "WoodenWorkBench", 1, 1, "Claude", 0, new PlanSlotHolds()) : null;
        Program.Check(s1 != null && s1.W == 2 && s1.H == 2 && AIBasePlanSlots.Fits(s1, "WoodenWorkBench", 1, 1) == 3 && picked?.Id == "s1"
                      && AIBasePlanSlots.Fits(S("s2", "station", 0, 0, 1, 1), "Furnace", 1, 1) == 2,
            "BASEPLANSLOTS B-fix 1x1: an old design's 2×2 generic station slot is read as it is and a 1×1 WoodenWorkBench takes it (3); a new 1×1 slot fits a 1×1 station (2)");
    }

    static void Pick()
    {
        var slots = new List<BasePlanSlot> { S("s1", "station", 0, 0, 2, 2), S("s2", "Furnace", 3, 0, 2, 2), S("s3", "station", 6, 0, 2, 2, BasePlanSlot.Placed), S("s4", "station", 9, 0, 2, 2) };
        var h = new PlanSlotHolds();
        var f = AIBasePlanSlots.Pick(slots, "Furnace", 2, 2, "Claude", 0, h);
        var w = AIBasePlanSlots.Pick(slots, "Workbench", 2, 2, "Claude", 0, h);
        h.Hold("s1", "Gemini", 0);
        var w2 = AIBasePlanSlots.Pick(slots, "Workbench", 2, 2, "Claude", 1000, h);
        var w3 = AIBasePlanSlots.Pick(slots, "Workbench", 2, 2, "Claude", PlanSlotHolds.HoldMs + 1, h);
        slots[0].State = BasePlanSlot.Bad; slots[3].State = BasePlanSlot.Blocked;
        var none = AIBasePlanSlots.Pick(slots, "Workbench", 2, 2, "Claude", 0, null);
        Program.Check(f?.Id == "s2" && w?.Id == "s1" && w2?.Id == "s4" && w3?.Id == "s1" && none == null,
            $"BASEPLANSLOTS pick (2.3 SlotFor · G2): the item's own slot first ({f?.Id}), else the first free generic one ({w?.Id}); a slot another member holds is skipped ({w2?.Id}) until its 60 s are over ({w3?.Id}); placed · bad · blocked are never picked");
        var only = AIBasePlanSlots.Pick(new List<BasePlanSlot> { S("s1", "station", 0, 0, 2, 2), S("s2", "station", 3, 0, 2, 2) }, "Anvil", 2, 2, "Claude", 0, null, "s2");
        var at = AIBasePlanSlots.At(slots, "Furnace", 3, 0, 2, 2);
        Program.Check(only?.Id == "s2" && at?.Id == "s2" && AIBasePlanSlots.At(slots, "Furnace", 4, 0, 2, 2) == null,
            "BASEPLANSLOTS pick: onlyId (a plan: place) takes that slot alone; At finds the slot by its anchor (the placing seen there)");
    }

    static void Holds()
    {
        var h = new PlanSlotHolds();
        h.Hold("s1", "Claude", 0); h.Hold("s2", "Claude", 10);
        bool one = h.Holder("s1", 20) == null && h.Holder("s2", 20) == "Claude" && h.HeldBy("Claude", 20) == "s2";
        h.Hold("s2", "Claude", PlanSlotHolds.HoldMs - 1);   // held on while its walk goes on
        bool on = h.HeldByOther("s2", "Gemini", PlanSlotHolds.HoldMs + 5) && !h.HeldByOther("s2", "Claude", PlanSlotHolds.HoldMs + 5);
        string rel = h.Release("Claude");
        h.NoWay("s3", "Gemini", 0);
        Program.Check(one && on && rel == "s2" && h.Holder("s2", 0) == null && h.LeftOut("s3", "Gemini", PlanSlotHolds.NoWayMs - 1) && !h.LeftOut("s3", "Gemini", PlanSlotHolds.NoWayMs) && !h.LeftOut("s3", "Claude", 0),
            "BASEPLANSLOTS holds: one slot a member (a new hold lets the old go), held on while asked again, let go on release; a slot with no way there left out 3 min for that member only (6.3)");
        // review-b9 좋음 11: a new design (another slots list) lets the old holds and left-outs go; the same list or none changes nothing
        var g = new PlanSlotHolds(); var d1 = new List<BasePlanSlot>(); var d2 = new List<BasePlanSlot>();
        bool firstSeen = g.NewDesign(d1);
        g.Hold("s1", "Claude", 0); g.NoWay("s2", "Gemini", 0);
        bool same = g.NewDesign(d1) || g.NewDesign(null);
        bool kept = g.Holder("s1", 1) == "Claude" && g.LeftOut("s2", "Gemini", 1);
        bool changed = g.NewDesign(d2);
        Program.Check(!firstSeen && !same && kept && changed && g.Holder("s1", 1) == null && !g.LeftOut("s2", "Gemini", 1),
            "BASEPLANSLOTS holds (review-b9 좋음 11): a new design (P1 · P2 · P4 · P5: slot ids from s1 again) lets the old holds and left-outs go (true: the refusals cleared too); the same design or none keeps them");
        // review-b9-fix 확인 B: a busy stop is counted on the free fitting slots left out for this member (not one another holds, not
        // placed); three in a row → bad (the game writes it); a slot placed on starts again; a new design clears the counts
        var b = new PlanSlotHolds();
        var bs = new List<BasePlanSlot> { S("s1", "station", 0, 0, 2, 2), S("s2", "station", 3, 0, 2, 2), S("s3", "station", 6, 0, 2, 2), S("s4", "station", 9, 0, 2, 2, BasePlanSlot.Placed), S("c1", "chest", 12, 0, 1, 1) };
        b.NewDesign(bs);
        b.NoWay("s1", "Claude", 0, true); b.NoWay("s2", "Claude", 0, true); b.Hold("s2", "Gemini", 0); b.NoWay("s4", "Claude", 0, true); b.NoWay("c1", "Claude", 0, true);
        var busyOn = AIBasePlanSlots.BusyOn(bs, "Workbench", 2, 2, "Claude", 1000, b);
        bool which = busyOn.Count == 1 && busyOn[0].Id == "s1" && AIBasePlanSlots.BusyOn(bs, "Workbench", 2, 2, "Claude", 1000, b, "s3").Count == 0;
        int n1 = b.BusyStop("s1"), n2 = b.BusyStop("s1"); b.BusyReset("s1"); int again = b.BusyStop("s1");
        int n3 = b.BusyStop("s1"), n4 = b.BusyStop("s1");
        b.NewDesign(new List<BasePlanSlot>());
        Program.Check(which && n1 == 1 && n2 == 2 && again == 1 && n4 == PlanSlotHolds.BusyBadAfter && PlanSlotHolds.BusyBadAfter == 3 && b.BusyCount("s1") == 0,
            $"BASEPLANSLOTS busy count (review-b9-fix 확인 B): a busy stop counts on the free fitting slots this member could not use ({string.Join(",", busyOn.ConvertAll(x => x.Id))}: not the one another member holds, not a placed one, not another kind); three in a row → bad ({n4}); placed on → starts again ({again}); a new design clears it");
        // review-b9-fix2 확인 3 · 좋음 4 (HEAD): only the slot's own cause counts (something on it, its tiles blocked — beside it it could not
        // take the item); a member's no way (shut in, the search cap, walls) leaves it out for that member alone. Counted once a wait (the
        // stop is read each build); the third wait → the slot written bad, its hold and count let go; a new design starts again
        var c = new PlanSlotHolds();
        var cs = new List<BasePlanSlot> { S("s1", "station", 0, 0, 2, 2), S("s2", "station", 3, 0, 2, 2) };
        c.NewDesign(cs);
        long t0 = 0;
        int Count(long now, long waitSince) { c.NoWay("s1", "Claude", now, slotSide: true); c.NoWay("s2", "Claude", now); c.Hold("s1", "Claude", now); return c.CountBusy(cs, "Workbench", 2, 2, "Claude", now + 1, waitSince).Count; }
        int w1 = Count(t0, t0), sameWait = c.CountBusy(cs, "Workbench", 2, 2, "Claude", t0 + 2, t0).Count;
        bool memberSide = !c.LeftOutForSlot("s2", "Claude", t0 + 1) && c.LeftOut("s2", "Claude", t0 + 1) && c.LeftOutForSlot("s1", "Claude", t0 + 1);
        int w2 = Count(t0 + 200_000, t0 + 200_000);
        bool notYet = cs[0].State == BasePlanSlot.Free && c.BusyCount("s1") == 2;
        int w3 = Count(t0 + 400_000, t0 + 400_000);
        bool bad = cs[0].State == BasePlanSlot.Bad && cs[1].State == BasePlanSlot.Free && c.Holder("s1", t0 + 400_001) == null && c.BusyCount("s1") == 0 && c.BusyCount("s2") == 0;
        // a member's no way again and again never makes the slot bad
        var m = new PlanSlotHolds(); var ms = new List<BasePlanSlot> { S("s1", "station", 0, 0, 2, 2) }; m.NewDesign(ms);
        for (int i = 0; i < 5; i++) { m.NoWay("s1", "Claude", i * 200_000L); m.CountBusy(ms, "Workbench", 2, 2, "Claude", i * 200_000L + 1, i * 200_000L); }
        Program.Check(w1 == 1 && sameWait == 0 && memberSide && w2 == 1 && notYet && w3 == 1 && bad && ms[0].State == BasePlanSlot.Free,
            $"BASEPLANSLOTS busy → bad (review-b9-fix2 확인 3 · 좋음 4): counted once a wait ({w1}, the same wait again {sameWait}); the slot's own cause counts, a member's no way does not (left out for it alone); the third wait writes the slot bad and lets its hold and count go; five waits of a member's no way leave the slot free ({ms[0].State})");
    }

    static void Decide()
    {
        PlanPlaceAsk A() => new PlanPlaceAsk { On = true, BaseItem = true, InMainBase = true, HasPlan = true, Item = "Workbench", W = 2, H = 2 };
        var off = A(); off.On = false; var outside = A(); outside.InMainBase = false; var torch = A(); torch.BaseItem = false;
        Program.Check(AIBasePlanSlots.Decide(off).Act == PlanPlaceAct.Old && AIBasePlanSlots.Decide(outside).Act == PlanPlaceAct.Old && AIBasePlanSlots.Decide(torch).Act == PlanPlaceAct.Old,
            "BASEPLANSLOTS decide: baseplan off, outside the main base (M7: deep in a cave stays as before), not a base item → Old (as before, byte for byte)");
        // 3판 2.4: the first design coming → wait (3 min a generation); over, or none coming (no design, failed) → deferred, never Old in the base
        var first = A(); first.HasPlan = false; first.FirstPending = true; first.WaitedMs = 119_000;
        var firstOver = A(); firstOver.HasPlan = false; firstOver.FirstPending = true; firstOver.WaitedMs = AIBasePlanSlots.FirstWaitMs;
        var genOver = A(); genOver.HasPlan = false; genOver.FirstPending = true; genOver.FirstOver = true; genOver.WaitedMs = 0;
        var noPlan = A(); noPlan.HasPlan = false;
        var d1 = AIBasePlanSlots.Decide(first); var d2 = AIBasePlanSlots.Decide(firstOver); var d3 = AIBasePlanSlots.Decide(genOver); var d4 = AIBasePlanSlots.Decide(noPlan);
        Program.Check(AIBasePlanSlots.FirstWaitMs == 180_000 && d1.Act == PlanPlaceAct.Wait && d1.Why.Contains("첫 기지 설계") && d2.Act == PlanPlaceAct.Defer && d2.Reason == PlanPlaceAnswer.NoDesign
                      && d3.Act == PlanPlaceAct.Defer && d4.Act == PlanPlaceAct.Defer && d4.Reason == PlanPlaceAnswer.NoDesign && d4.Why.Contains("자리가 생기면 놓음"),
            $"BASEPLANSLOTS decide (3판 2.4): no design and the first one coming → wait (3 min); over (this generation too) or none coming → deferred, not placed as before: {d1.Why} / {d4.Why}");
        var near = A(); near.Slot = S("s1", "station", 0, 0, 2, 2); near.Near = true; var far = A(); far.Slot = near.Slot;
        Program.Check(AIBasePlanSlots.Decide(near).Act == PlanPlaceAct.Place && AIBasePlanSlots.Decide(far).Act == PlanPlaceAct.Walk && AIBasePlanSlots.Decide(far).Slot.Id == "s1",
            "BASEPLANSLOTS decide (6.1): a slot in reach → placed there; far → the walk to it");
        var none = A(); var stuck = A(); stuck.HoldStop = true; stuck.HoldWhy = "호스트가 풀기 전엔 Workbench 놓기 불가";
        var dn = AIBasePlanSlots.Decide(none); var ds = AIBasePlanSlots.Decide(stuck);
        Program.Check(dn.Act == PlanPlaceAct.Defer && dn.Reason == PlanPlaceAnswer.NoSlot && dn.Key == "slot:station2x2" && dn.NoSlotState == PlanNoSlotState.Requested && dn.Why.Contains("설계 자리 없음(slot:station2x2, 재설계 요청함)") && ds.Act == PlanPlaceAct.Defer && ds.Reason == PlanPlaceAnswer.Hold && ds.Why.Contains(stuck.HoldWhy),
            $"BASEPLANSLOTS decide (3판 2.4-4): no slot → deferred at once (no 3 min wait; its S-slot key {dn.Key}); stuck / claude down (Hold) → deferred with its words: {dn.Why} / {ds.Why}");
        var cap = A(); cap.NoSlotState = PlanNoSlotState.Capped; cap.CapWaitMin = 15;
        var capZero = A(); capZero.NoSlotState = PlanNoSlotState.Capped; capZero.CapWaitMin = 0;
        var notReq = A(); notReq.NoSlotState = PlanNoSlotState.NotRequested;
        var dCap = AIBasePlanSlots.Decide(cap); var dCap0 = AIBasePlanSlots.Decide(capZero); var dNotReq = AIBasePlanSlots.Decide(notReq);
        string capChat = AIBasePlanSlots.NoSlotCapText("WoodenWorkBench", 12);
        string capChat0 = AIBasePlanSlots.NoSlotCapText("WoodenChest", 0);
        Program.Check(dCap.Act == PlanPlaceAct.Defer && dCap.Reason == PlanPlaceAnswer.NoSlot && dCap.Key == "slot:station2x2" && dCap.NoSlotState == PlanNoSlotState.Capped && dCap.CapWaitMin == 15
                      && dCap.Why.Contains("설계 자리 없음(slot:station2x2, 한 시간 기지 설계 한도 도달 — 약 15분 뒤 재설계 가능)")
                      && dCap0.Why.Contains("약 1분 뒤 재설계 가능")
                      && dNotReq.Act == PlanPlaceAct.Defer && dNotReq.Reason == PlanPlaceAnswer.NoSlot && dNotReq.Key == "slot:station2x2" && dNotReq.NoSlotState == PlanNoSlotState.NotRequested
                      && dNotReq.Why.Contains("설계 자리 없음(slot:station2x2, 재설계 대기 — 아직 요청되지 않음)")
                      && capChat == "작업대 놓을 설계 자리가 없는데 이번 한 시간 기지 설계 한도를 다 써서 약 12분 뒤에 다시 요청할게요."
                      && capChat0 == "상자 놓을 설계 자리가 없는데 이번 한 시간 기지 설계 한도를 다 써서 약 1분 뒤에 다시 요청할게요.",
            $"BASEPLANSLOTS NoSlot states: cap='{dCap.Why}' notReq='{dNotReq.Why}' chat='{capChat}'");
        var busy = A(); busy.SlotsBusy = true; busy.WaitedMs = 10_000; var busyOver = A(); busyOver.SlotsBusy = true; busyOver.WaitedMs = AIBasePlanSlots.JudgeWaitMs;
        var db = AIBasePlanSlots.Decide(busy); var dbo = AIBasePlanSlots.Decide(busyOver);
        Program.Check(db.Act == PlanPlaceAct.Wait && db.Key == "" && !db.Why.Contains("넓히기") && db.Why.Contains("지금 가거나 놓을 수 없음") && dbo.Act == PlanPlaceAct.Defer && dbo.Reason == PlanPlaceAnswer.Busy && dbo.Key == "" && !dbo.Why.Contains("넓히기"),
            $"BASEPLANSLOTS decide (review-b9 꼭 2 · 확인 6 · 3판): slots of the size there but none usable now → wait up to 3 min then deferred (busy), no S-slot key and no widening words: {db.Why} / {dbo.Why}");
    }

    static void DefersItemsAndSig()
    {
        var d = new PlanDefers();
        Func<string, string, bool> busyYes = (id, m) => true, busyNo = (id, m) => false;
        d.Note("Grok", "TinWorkbench", 1, 1, "slot:station1x1", PlanPlaceAnswer.NoSlot, 1000);
        d.Note("Grok", "InventoryChest", 1, 1, "", PlanPlaceAnswer.Busy, 1000, new[] { "s1" });
        d.Note("Grok", "Furnace", 1, 1, "slot:station1x1", PlanPlaceAnswer.Outside, 1000);
        d.Note("Claude", "CopperAnvil", 1, 1, "slot:station1x1", PlanPlaceAnswer.Hold, 1000);
        string sig = d.SigFor("Grok");
        int countBefore = d.All.Count;
        string sigOther = d.SigFor("Claude");
        string sigEmpty = d.SigFor("Gemini");
        bool pureRead = d.All.Count == countBefore;
        var itemsLive = d.ItemsFor("Grok", 2000, busyYes);
        var itemsBusyGone = d.ItemsFor("Grok", 2000, busyNo);
        var itemsExpired = d.ItemsFor("Grok", 1000 + AIBasePlanSlots.DeferMs, busyYes);
        string hook = NoComments(Src("AIBasePlanPlace.cs"));
        bool wired = hook.Contains("ask.NoSlotState = AIBasePlan.NoSlotStatus(out int waitMin);")
                     && hook.Contains("AIBasePlanSlots.NoSlotCapText(item.ToString(), a.CapWaitMin)")
                     && hook.Contains("public static string DeferredSigFor(string member)")
                     && hook.Contains("public static List<string> DeferredItemsFor(string member)")
                     && hook.Contains("DesignSeen(slots, now, judge);");
        Program.Check(sig == "TinWorkbench,InventoryChest" && sigOther == "CopperAnvil" && sigEmpty == "" && pureRead
                      && itemsLive.Count == 2 && itemsLive[0] == "TinWorkbench" && itemsLive[1] == "InventoryChest"
                      && itemsBusyGone.Count == 1 && itemsBusyGone[0] == "TinWorkbench" && itemsExpired.Count == 0 && wired,
            $"BASEPLANSLOTS PlanDefers ItemsFor/SigFor: sig='{sig}' pure={pureRead} live={itemsLive.Count} busyGone={itemsBusyGone.Count} expired={itemsExpired.Count} wired={wired}");
    }

    static void PlanPlace()
    {
        bool ok = AIPlaces.Parse("plan:s1", out var r, out _) && r.Kind == "plan" && r.Item == "s1" && AIPlaces.Format(r) == "plan:s1" && !r.IsShape && !r.HasTile && !r.IsObject;
        bool bad = !AIPlaces.Parse("plan:", out _, out string e1) && e1.Contains("plan:<자리 id>") && !AIPlaces.Parse("plan:a b", out _, out _);
        Program.Check(ok && bad && AIPlaces.WhereForm("goto", "plan:s1") != null && AIPlaces.WhereForm("place", "plan:s1") == null && AIPlaces.PlanId("craft-2") == "plan:craft-2",
            "BASEPLANSLOTS plan: (6.1 G7): plan:<slot id> reads and writes back; an empty or odd id is refused; place only (a goto is refused)");
    }

    static readonly CraftScriptParams P = CraftScriptParams.Default;
    static CraftRow R(string role, string key, string kind = "x") => new CraftRow { Kind = kind, Key = key, ExKey = key, Role = role };
    static CraftFacts F(GoalKind step, float now, string mode = "") => new CraftFacts { Step = step, Mode = mode, Now = now, StepKey = "s1", Hp = 100, MaxHp = 100, Hunger = 80 };

    static void Script()
    {
        // C4: the place row in reach first, the walk to the far slot next; the team station before both (G1)
        var rows = new List<CraftRow> { R(CraftRole.PlanSlotWalk, "dig:planslot:s1", "dig") };
        var p = new CraftScriptState(1).Decide(rows, F(GoalKind.Craft, 0), P);
        var rows2 = new List<CraftRow> { R(CraftRole.PlanSlotWalk, "dig:planslot:s1", "dig"), R(CraftRole.TeamStation, "dig:team", "dig") };
        var p2 = new CraftScriptState(1).Decide(rows2, F(GoalKind.Craft, 0), P);
        Program.Check(p.Index == 0 && p.Rule == "C4-계획자리로" && p2.Index == 1 && p2.Rule == "C4-공용제작대로",
            "BASEPLANSLOTS C4 (6.1 M1 · G1): the far design slot → 'C4-계획자리로'; a base station of that kind another member saw comes first");
        // C9 · C5 · C6
        var pc = new CraftScriptState(1).Decide(new List<CraftRow> { R(CraftRole.PlanSlotWalk, "dig:planslot:p1", "dig"), R(CraftRole.CookWalk, "dig:pot", "dig") }, F(GoalKind.Cook, 0, ""), P);
        var pp = new CraftScriptState(1).Decide(new List<CraftRow> { R(CraftRole.StationWalk, "dig:area", "dig"), R(CraftRole.PlanSlotWalk, "dig:planslot:s1", "dig") }, F(GoalKind.Place, 0), P);
        var ps = new CraftScriptState(1).Decide(new List<CraftRow> { R(CraftRole.PlanSlotWalk, "dig:planslot:c1", "dig") }, F(GoalKind.Store, 0), P);
        Program.Check(pc.Rule == "C9-계획자리로" && pp.Rule == "C5-계획자리로" && pp.Index == 1 && ps.Rule == "C6-계획자리로",
            "BASEPLANSLOTS C9 · C5 · C6 (6.1 M1): the cook step with no mode, the place goal (before the walk to its area) and the store take the walk to the design slot");
        // no slot: wait (not blocked, no pick) for 2 min 30 s with the clock stopped (H1); the stop blocks with its words.
        // review-b9 좋음 12: as in the game — the walk to the slot is picked first and brings nothing for 40 s (the slot taken by another
        // member on arrival), then the wait: the walk is not judged while the step waits, and when the walk comes back after the wait its
        // clock starts over (PlanWait's reset) — no self-recovery step either way
        var st = new CraftScriptState(1); bool blocked = false, waited = true;
        var walkRows = new List<CraftRow> { R(CraftRole.PlanSlotWalk, "dig:planslot:s1", "dig") };
        CraftPick pk = null;
        for (float t = 0; t <= 25; t += 5) pk = st.Decide(walkRows, F(GoalKind.Craft, t), P);   // the walk, no progress (under the 30 s clock)
        for (float t = 30; t <= 180; t += 5)
        {
            var f = F(GoalKind.Craft, t); f.PlanWait = "Workbench 계획 자리 없음 — 기지 넓히기 기다림";
            var pw = st.Decide(new List<CraftRow>(), f, P);
            blocked |= pw.Blocked; waited &= pw.Index < 0 && pw.Rule == CraftScriptState.PlanWaitRule && pw.Why.StartsWith("Workbench 계획 자리 없음");
        }
        var back = st.Decide(walkRows, F(GoalKind.Craft, 185), P);
        Program.Check(pk.Rule == "C4-계획자리로" && back.Rule == "C4-계획자리로" && st.StallSteps == 0 && !back.Why.Contains("자체 복구"),
            $"BASEPLANSLOTS wait (review-b9 좋음 12 · H1): the walk picked and 25 s without progress, then 2 min 30 s of waiting — no self-recovery step (StallSteps {st.StallSteps}); the walk again after the wait starts its clock over: {back.Rule}");
        var fs = F(GoalKind.Craft, 190); fs.PlanStop = "호스트가 풀기 전엔 Workbench 놓기 불가";
        var pst = st.Decide(new List<CraftRow>(), fs, P);
        var fcook = F(GoalKind.Cook, 0, ""); fcook.PlanWait = "CookingPot 계획 자리 없음";
        var pcw = new CraftScriptState(1).Decide(new List<CraftRow>(), fcook, P);
        var fput = F(GoalKind.Cook, 0, "put"); fput.PlanWait = "CookingPot 계획 자리 없음";
        var pput = new CraftScriptState(1).Decide(new List<CraftRow>(), fput, P);
        Program.Check(!blocked && waited && st.StallSteps == 0 && pst.Blocked && pst.BlockedWhy == fs.PlanStop && pcw.Rule == CraftScriptState.PlanWaitRule && pput.Blocked,
            "BASEPLANSLOTS wait (6.1 M2 · H1): no slot → 'C-기지자리기다림' with no pick and never blocked for 2 min 30 s (the clock stopped, no self-recovery step); the stop → blocked with its words; a cook put is not a placing (its own block)");
        // a judgement come (BaseWaitTicks up) is progress in every kind
        var a = new CraftFacts { Step = GoalKind.Store, BaseWaitTicks = 1 }; var b = new CraftFacts { Step = GoalKind.Store, BaseWaitTicks = 2 };
        Program.Check(CraftScriptState.Progressed(a, b) && !CraftScriptState.Progressed(b, b),
            "BASEPLANSLOTS clock (H1): the base design's ticks rising (a judgement come, a slot made) is the step's progress");
    }
}
