// AIBrain — the move / exploration rules' wiring (이동·탐험 스크립트 설계 2026-11-13, 4장; 커밋 4: the exploration step; the
// rules and their numbers are Core/AIMoveRun.cs and Core/AIMoveScript.cs). The third area of the step scripts' table
// (AIBrain.StepScript.cs _stepAreas: gather, craft, move).
// While an exploration step runs and AITestSwitches.MoveScript is on (on by default since 실기 2; AIPlayers/movescript.off turns it off), a finished
// choice build is not sent to the decision model: the rules pick one of the built choices and the pick goes through the
// same apply path as a model answer. Left to the model as before: the combat mode, an open bag menu / life list, a
// prefetch, every other goal kind (goto · home · the grave · follow come with 커밋 5 · 6). With the switch off nothing here runs.
// What the rules change while they are in charge (MoveScriptInCharge):
//  - the goal's choices all stay direct and an open gather/move list is closed (설계 4-4; KeepGoalDirect in the table);
//  - a run that enters a room stands for its exit answer instead of walking in and around (AITravel.cs BeginWander);
//  - the walking exits get their verdict here from the same look (AITravel.Judge), with the values the build filled
//    (AITravel.FillExitValues: the way in, the exit's own record, the rooms it leads into).
// Lines: "DECISION #n SCRIPT rule=M-… … area=move", "SCRIPT-REPLAN … area=move", "SCRIPT-STATS … area=move" (area= last).
// 커밋 5 (설계 2-5): goto · home · the grave too (MoveStepRules.Owns). For those steps the rows of the destination walks carry
// their plan (the cached PlanC of the build: tiles, walls, the base edge walls it opens, for the edge way what it saves and
// whose walls they are), the base keeping's repair / pickup rows their tiles, and the facts the destination, the body's side of
// the base plan, the wall blocks in the bag and which opened edge walls are open now. The map verdict's digs are built for
// these steps when no walk to the destination is offered (MoveScriptDestDigs → AIBrain.Candidates.Explore.cs). After a
// grave's recovery the step waits for one bag sort (MoveScriptGraveTidyHolds ← AIGrave.GoalDone; BagTidySkill below).
// Lines added: "SCRIPT move edge #n: … area=move", "SCRIPT move grave tidy: … area=move".
using System;
using System.Collections.Generic;
using PugTilemap;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public static partial class AIBrain
{
    public const float MoveScriptHeartbeatSeconds = 5f;   // a running action is looked at again at least this often (as the gather script's)
    private sealed class MoveScriptRun : WalkingPickRun<MoveRunState>
    {
        public MoveScriptRun() : base(MovePickWords) { }
        public int GoalRev = -1;
        public AICandidate Pick; public MoveRunPick Decision; public MoveRow Row; public bool Pending;
        public bool Partial;   // 이동탐험 커밋 7 검수 7 (4): the last pick was made from a build that was not the whole field (the list was open / the minimal set) — the MOVE-FORK record leaves it out as on the model's side
        public float Standing, LastFrame = -1f, LastStats = -1f; public int UpperCalls;
        // 커밋 5 바꿈 2: the goal revision a bag sort after the grave is owed for (from when) / was done for; 바꿈 1: the frame's look at the opened edge walls
        public int TidyRev = -1, TidyDoneRev = -1; public float TidyAt; public float EdgeLookAt = -1f; public bool EdgeAsked, EdgeEndSaid, OthersAsked, ArrivalSaid;
        // (the host doors seen are no longer kept here: HostDoorBook _hostDoors below, per character apart from this run — 호스트 문 채집)
        public readonly Dictionary<string, string> ViaDoors = new Dictionary<string, string>(StringComparer.Ordinal);   // the last pick's destination walks that open a host door (for MOVE-FORK blocked)
    }
    // per character (member id); not part of the recorded brain state (like the gather script's runs)
    private static readonly Dictionary<string, MoveScriptRun> _msRuns = new Dictionary<string, MoveScriptRun>(StringComparer.Ordinal);
    private static MoveScriptRun MsRun
    {
        get
        {
            string id = AIAgent.Cur.Id ?? "";
            if (!_msRuns.TryGetValue(id, out var r)) _msRuns[id] = r = new MoveScriptRun();
            return r;
        }
    }
    // the switch is on and the step is one the move rules own (커밋 4: the exploration step; 커밋 5: goto · home · the grave)
    internal static bool MoveScriptGoal => AITestSwitches.MoveScript && Goal.IsReal && MoveStepRules.It.Owns(Goal.kind);
    // … and the rules decide now: not in the combat mode, no open bag menu / life list, not held by a test, not the minimal set
    // (the gather script's conditions, 설계 4-3)
    internal static bool MoveScriptInCharge => MoveScriptGoal && !S._cmOn && !S._inCombat && !AIInventoryMenu.Active && !AILife.Cursor.Open && !AITestControl.Held && !AITestSwitches.MinSet;
    private static bool MoveScriptDecides(bool prefetch) => !prefetch && MoveScriptInCharge;
    // 이동 공용화 (2026-11-15, HEAD·채집 대화·사용자 결정; work/2026-11/2026-11-15-이동공용화/investigate.md): the move rules' walking —
    // the step back while following and the corner dip while crossing are no new visits, the ways in as values (AITravel.cs),
    // someone else's walls kept closed by every walk started (MoveScriptCloseWall) and by the map verdict's digs
    // (AIBrain.Candidates.Explore.cs) — also while the gather script is in charge, with movescript and movecommon both on
    // (MoveStepRules.RulesWalk). The gather script still decides what to dig, when to stop and what next. movecommon off (the
    // default, MoveCommonDefaultOn) or movescript off: MoveScriptInCharge, as before. Not widened: the wait at a room's door
    // (AITravel.BeginWander — the gather way walks in and round to see ores), the exits' verdict (AITravel.JudgeExits)
    internal static bool MoveRulesWalk => MoveStepRules.RulesWalk(MoveScriptInCharge, AITestSwitches.MoveScript, AITestSwitches.MoveCommon, GatherScriptInCharge);
    // … its gather part alone: the gather build's dig ways (MoveCommonDigWay). Requires movescript, movecommon and a gather-owned step.
    internal static bool MoveRulesGather => MoveStepRules.RulesWalk(false, AITestSwitches.MoveScript, AITestSwitches.MoveCommon, GatherScriptInCharge);
    // 커밋 5 (설계 2-0): the rules want a way out (their PreferDig — the gather script's GatherScriptWayOut form)
    internal static bool MoveScriptWayOut => _msRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var r) && r.St != null && r.St.PreferDig;
    // 커밋 5 (설계 2-0): the build makes the map verdict's digs for a goto / home / grave step with no walk to the destination
    // (a goal dig in the craft list) — MoveStepRules.DestDigs
    internal static bool MoveScriptDestDigs(List<AICandidate> lCraft) =>
        MoveStepRules.DestDigs(MoveScriptInCharge, Goal.kind, lCraft != null && lCraft.Exists(c => c.kind == "dig" && c.progress && c.exploreDig == 0 && !c.digOut), MoveScriptWayOut);

    // 커밋 5 (바꿈 2, 사용자 결정 2026-11-14): AIGrave.GoalDone asks this when the grave is gone and the bag grew — true holds the
    // step's end for one bag sort (the rules pick M-무덤뒤정리, BagTidySkill). Not held: the switch off or not this step (as
    // before), nothing to sort (the existing condition: AIInventoryBulk's sort_bag offered — fewer than 2 items outside the
    // hotbar is not), the sort done (or failed), or GraveTidyHoldSeconds passed.
    internal static bool MoveScriptGraveTidyHolds(World server, Entity player, out string wait)
    {
        wait = "";
        if (!MoveScriptInCharge || Goal.kind != GoalKind.Grave) return false;   // 검수 1 고치면 좋음 2: only while the rules decide (not in a fight, a list …)
        var run = MsRun; int rev = AIGoals.GoalRevision; float now = Time.realtimeSinceStartup;
        if (run.TidyDoneRev == rev) return false;
        if (run.TidyRev != rev)
        {
            bool want = false; string why = "";
            try { want = AIInventoryBulk.Moves(server, player, "bag", Entity.Null).Exists(m => m.mode == "sort_bag"); if (!want) why = AIInventoryBulk.Stale(server, player, new AIInventoryMove { mode = "sort_bag", fromEntity = player, toEntity = player }) ?? "정렬 선택지 없음"; }
            catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: grave tidy check failed", e); why = e.GetType().Name; }
            if (!want) { run.TidyDoneRev = rev; AIPlayerSpikeMod.Log($"SCRIPT move grave tidy: not sorted ({why}) — the step ends as before area=move"); return false; }
            run.TidyRev = rev; run.TidyAt = now; _needCall = true; _needReason = "이동탐험 스크립트: 무덤 회수 뒤 가방 정렬";
            AIPlayerSpikeMod.Log($"SCRIPT move grave tidy: the grave is recovered — one bag sort before the step ends (goal rev {rev}) area=move");
        }
        if (now - run.TidyAt > MoveRunParams.For(AIAgent.Cur.Id).GraveTidyHoldSeconds)
        {
            run.TidyDoneRev = rev;
            AIPlayerSpikeMod.Log($"SCRIPT move grave tidy: not done within {MoveRunParams.For(AIAgent.Cur.Id).GraveTidyHoldSeconds:F0}s — the step ends without it area=move");
            return false;
        }
        wait = "내 무덤 회수 끝 — 가방 정렬 한 번을 마치면 끝냄";
        return true;
    }
    // 재검수 3 K5: AIGoalFeatures.TryDone asks this for a goto / home step that is done — true holds its end while a wall its walk
    // opened (someone else's broken through, the base edge's) is open now, at most ArriveHoldSeconds (MoveRunState.ArrivalHold),
    // so the rules close it again first. Only while the move rules are in charge of that step (else: done, as before). After the
    // limit the step ends: the frame's step-end check writes the left-open line and the event
    internal static bool MoveScriptArrivalHolds(World server, Entity player, bool done, ref string note)
    {
        if (!done || !MoveScriptInCharge || Goal.kind != GoalKind.Goto && Goal.kind != GoalKind.Home) return done;
        if (!_msRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var run) || run.St == null || run.GoalRev != AIGoals.GoalRevision) return done;
        bool open = false;
        try
        {
            if (run.St.OthersTile is (int x, int y) ot && MoveEdgeOpen(server, new[] { ot }).Length > 0) open = true;
            if (run.St.EdgeOn && MoveEdgeOpen(server, run.St.EdgeTiles).Length > 0) open = true;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: arrival hold failed", e); return done; }
        if (!run.St.ArrivalHold(Time.realtimeSinceStartup, open, MoveRunParams.For(AIAgent.Cur.Id))) return done;
        if (!run.ArrivalSaid) { run.ArrivalSaid = true; _needCall = true; _needReason = "이동탐험 스크립트: 도착 — 연 벽 다시 막기"; AIPlayerSpikeMod.Log("SCRIPT move edge: arrived with an opened wall — the step's end waits for it to be closed area=move"); }
        note = "도착 — 지나며 연 벽을 다시 막은 뒤 끝냄";
        return false;
    }
    private static bool MoveTidyOwed(MoveScriptRun run) => Goal.kind == GoalKind.Grave && run.TidyRev == AIGoals.GoalRevision && run.TidyDoneRev != AIGoals.GoalRevision;

    // 커밋 5: the destination of a goto / home / grave step (goto: the place's centre, home: the main base, the grave: the step's tile)
    private static bool MoveDest(World server, Entity player, out int2 dest, out string label)
    {
        dest = default; label = "";
        try
        {
            if (Goal.kind == GoalKind.Home) { dest = AIBase.BaseTile; label = "기지"; return true; }
            if (Goal.kind == GoalKind.Goto)
            {
                if (!AIPlaces.Parse(Goal.where, out var r, out _) || AIPlaceGoal.Resolve(server, player, r, out var t) != null || t == null) return false;
                dest = t.Center; label = t.Label; return true;
            }
            if (Goal.kind == GoalKind.Grave)
            {
                string w = AILifeGoalForm.Text(Goal.where);
                if (w == null || !AIPlaces.Parse(w, out var r, out _) || !r.HasTile) return false;
                dest = new int2(r.X, r.Y); label = $"내 무덤 ({r.X},{r.Y})"; return true;
            }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: destination failed", e); }
        return false;
    }
    // 바꿈 1: of the edge walls the last edge way opens, those without a wall now
    private static (int x, int y)[] MoveEdgeOpen(World server, (int x, int y)[] tiles)
    {
        if (tiles == null || tiles.Length == 0) return new (int x, int y)[0];
        var tr = new AITileReader(server); var l = new List<(int x, int y)>();
        foreach (var t in tiles) if (!tr.HasWall(new int2(t.x, t.y), out _, out _, out _)) l.Add(t);
        return l.ToArray();
    }
    // 커밋 5: a destination walk's plan on its row (the build's cached plan; detour: the edge way's own facts)
    private static void MoveDestRow(World server, Entity player, MoveRunRow r, AICandidate c, ref HashSet<ObjectID> craftable)
    {
        r.Dest = true; r.Detour = c.digDetour; r.DestInside = AIEdge.PlanActive && AIEdge.IsInside(c.tile);
        if (c.digEdgeOk != null && c.digEdgeOk.Count > 0) r.EdgeTiles = c.digEdgeOk.ConvertAll(t => (t.x, t.y)).ToArray();
        var plan = PlanC(server, player, c.tile, out _, true);
        if (plan == null) return;
        // the way the walk follows: the edge way's own plan, the way round explosive walls when the build offered it (C4), else the plan
        var way = c.digDetour && plan.alt != null ? plan.alt : c.digAvoidExplosive ? PlanC(server, player, c.tile, out _, false, false, true) ?? plan : plan;
        r.DestSteps = way.path.Count; r.DestWalls = way.walls.Count;
        r.ViaDoor = MoveViaDoor(way);   // 호스트 문: the way opens someone else's door
        MoveOthersOn(server, player, way, r, ref craftable);   // 사용자 결정 3
        MoveBaseOn(server, player, way, r);   // 이동기지벽 검수 1 중2: the base walls the walk keeps closed
        // 재검수 K3 (HEAD 결정): the way breaks a wall someone else made — the way planned with those walls closed instead (the walk keeps
        // them closed: TunnelSkill.CloseWall); none: whether that one wall could be closed again with its own block
        // 이동기지벽 검수 1 중2: … or a base wall (the walk keeps the band closed: TunnelSkill.BaseCloseFor) — the same closed search
        if ((r.OthersWalls > 0 || r.BandWalls > 0) && !c.digDetour) MoveOthersRound(server, player, r, c, way, ref craftable);
        MoveBaseStopRelease(r, c);   // 이동기지벽 검수 2 (하): a way round the base walls found, or a base plan changed — the 300 s leave-out let go
        if (!c.digDetour || plan.alt == null || r.EdgeTiles == null) return;
        r.EdgeGain = AITunnelSearch.EstTiles(plan.path.Count, plan.totalHits) - AITunnelSearch.EstTiles(plan.alt.path.Count, plan.alt.totalHits);
        bool first = true;
        foreach (var w in plan.alt.walls)
        {
            if (Array.IndexOf(r.EdgeTiles, (w.p.x, w.p.y)) < 0) continue;
            if (MoveOthersWall(server, player, w.p, w.obj, ref craftable)) r.EdgeOthers++;
            if (first && w.obj != ObjectID.None) { r.EdgeBagRoom = AIBody.BagHasRoomFor(server, player, w.obj); first = false; }
        }
    }
    // 사용자 결정 3 (2026-11-14, 호스트 기지 범위가 들어오기 전까지): someone else's wall — its wall item is one a recipe makes
    // (AIObjects.Craftable: the reading of AIDetonate.BuiltWall "지은 벽"; the snow block counts too: the careful side) and this
    // character does not remember placing it (AIEdge.RememberedWall). A hand-placed dirt / stone block reads as natural (the
    // tile carries no mark)
    private static bool MoveOthersWall(World server, Entity player, int2 p, ObjectID obj, ref HashSet<ObjectID> craftable)
    {
        if (obj == ObjectID.None || AIEdge.RememberedWall(p)) return false;
        if (craftable == null) { try { craftable = AIObjects.Craftable(server, player); } catch { craftable = new HashSet<ObjectID>(); } }
        return craftable.Contains(obj);
    }
    // 기지벽 파고메우기 7차 E2 (사용자 결정 11-19, "내 벽 네 벽 개념이 없는데"): the walls the walks close first and dig and fill (the move rules' closer,
    // OthersFillFor, the round, the row facts, C1) — someone else's (MoveOthersWall) and, digfill on, this character's own placed walls off every
    // base wall band (Core DigFillRules.PlacedWall). Off: MoveOthersWall as before. The edge shortcut's count (EdgeOthers, own edge walls) keeps MoveOthersWall
    private static bool MovePlacedWall(World server, Entity player, int2 p, ObjectID obj, ref HashSet<ObjectID> craftable)
    {
        if (obj == ObjectID.None) return false;
        if (AIEdge.RememberedWall(p)) return DigFillRules.PlacedWall(DigFillRules.On, true, DigFillRules.On && MoveOnAnyBand(server, p), false);
        return DigFillRules.PlacedWall(DigFillRules.On, false, false, MoveOthersWall(server, player, p, obj, ref craftable));
    }
    private static bool MoveOnAnyBand(World server, int2 p)
    {
        try { var plans = AIEdge.BasePlans(); return plans.Count > 0 && BasePlanMap.InAnyBaseWall(plans, p.x, p.y, MoveWallReader(server)); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("base walls: the band read of an own placed wall failed (taken as on the band: as before)", e); return true; }
    }
    // 재검수 고치면 좋음 2: the map verdict asks this per cell — the wall item per tileset is read once per world
    private static readonly Dictionary<int, ObjectID> _msTilesetObj = new Dictionary<int, ObjectID>();
    private static string _msTilesetWorld;
    // 기지벽 파고메우기 커밋 5 (사용자 결정: 기지 밖에 놓인 벽도 같은 규칙): with digfill on no wall someone else made is refused by the map verdict
    // nor the blind dig's check (its walk digs it and fills it: TunnelSkill) — false
    internal static bool MoveScriptOthersWall(World server, Entity player, int2 p, int tileset)
    {
        if (DigFillRules.On) return false;
        if (AIEdge.RememberedWall(p)) return false;
        if (_msTilesetWorld != AIPlayerSpikeMod.WorldId) { _msTilesetObj.Clear(); _msTilesetWorld = AIPlayerSpikeMod.WorldId; }
        if (!_msTilesetObj.TryGetValue(tileset, out ObjectID obj)) { if (!AIWallData.TryGet(server, tileset, out _, out _, out obj)) obj = ObjectID.None; _msTilesetObj[tileset] = obj; }
        HashSet<ObjectID> craftable = null; return MoveOthersWall(server, player, p, obj, ref craftable);
    }
    // 이동기지벽 검수 1 중2: the base wall band cells the way breaks (MoveBaseBand: none when trapped) — such a row is not picked unless
    // the closed way round is found (MoveOthersRound clears it then)
    // 이동기지벽 검수 2 (review-2.md 하): the base wall stop's 300 s leave-out (MoveRunState.NoteEnd) is let go when the row's way round the
    // base walls is found (OthersRound) or when a base plan changed (AIEdge.BasePlans' maps: a door made, a ring taken down)
    private static readonly Dictionary<string, int> _mbPlanSig = new Dictionary<string, int>(StringComparer.Ordinal);
    private static void MoveBaseStopRelease(MoveRunRow r, AICandidate c)
    {
        if (!_msRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var run) || run.St == null) return;
        int sig = MoveStepRules.JudgeKeyOthers(0, AIEdge.BasePlans(), "", true); string who = AIAgent.Cur.Id ?? "";
        bool changed = _mbPlanSig.TryGetValue(who, out int old) && old != sig; _mbPlanSig[who] = sig;
        int n = changed ? run.St.ReleaseBaseStops() : r.OthersRound ? run.St.ReleaseBaseStops(r.ExKey) : 0;
        if (n > 0) AIPlayerSpikeMod.Log($"SCRIPT move base stop: {n} choice(s) let back in — {(changed ? "a base plan changed" : "a way round the base walls found")} area=move");
    }
    private static void MoveBaseOn(World server, Entity player, TunnelPlan way, MoveRunRow r)
    {
        if (way == null) return;
        var band = MoveBaseBand(server, player);
        if (band == null) return;
        foreach (var w in way.walls)
            if (!way.breaks.ContainsKey(w.p) && band((w.p.x, w.p.y))) { if (r.BandWalls++ == 0) r.BandAt = $"({w.p.x},{w.p.y})"; }
    }
    private static void MoveOthersOn(World server, Entity player, TunnelPlan way, MoveRunRow r, ref HashSet<ObjectID> craftable)
    {
        if (way == null) return;
        foreach (var w in way.walls)
            if (!way.breaks.ContainsKey(w.p) && MovePlacedWall(server, player, w.p, w.obj, ref craftable)) { if (r.OthersWalls++ == 0) r.OthersAt = $"({w.p.x},{w.p.y})"; }
    }

    // 재검수 K3 (HEAD 결정, 사용자 결정 3의 가안 — 호스트 기지 범위 전까지): the way planned once more with the walls someone else made
    // closed (as the way round explosive walls is, AITunnel.Plan closeWall); kept 5 s per destination stand. Found: the row shows it
    // (OthersRound). None: exactly one such wall whose block can be had again (in the bag, or room for it) may be broken through
    // and closed again (OthersCanClose / OthersObj)
    private sealed class MoveRound { public float At; public int2 From; public TunnelPlan Plan; public string Why; }
    private static readonly Dictionary<string, MoveRound> _msRounds = new Dictionary<string, MoveRound>(StringComparer.Ordinal);
    private static void MoveOthersRound(World server, Entity player, MoveRunRow r, AICandidate c, TunnelPlan way, ref HashSet<ObjectID> craftable)
    {
        var rd = MoveOthersRoundOf(server, player, c.tile, r.BandWalls > 0);   // 이동기지벽 검수 2 중C: past a base wall the found way is kept as PlanC keeps its own (a tenth of its tiles), not planned again every 2 tiles of a home walk
        // 재검수 3 고치면 좋음: within the explosive way round's limit of the plain way only (AIDetonateRules.AvoidWayOk); longer: as if none
        // 이동기지벽 검수 1 중2: past a base wall the way round is taken however long (a base wall is never broken; no 'break one' then)
        // 기지벽 파고메우기 커밋 4·5 (B9, A6): digfill on — the way round (base walls and someone else's walls closed) is the row's only when the walk
        // would take it (Core DigFillRules.Decide, the walk's own verdict); else the plain way stays the row's, its walls a fact (Usable keeps it)
        if (DigFillRules.KeepPlain(DigFillRules.On, rd.Plan != null ? rd.Plan.path.Count : -1, way.path.Count)) { if (rd.Plan != null) r.OthersRoundLong = rd.Plan.path.Count; }   // 검수 2 중5 (I): Core
        else if (rd.Plan != null && r.BandWalls == 0 && !AIDetonateRules.AvoidWayOk(rd.Plan.path.Count, way.path.Count)) { r.OthersRoundLong = rd.Plan.path.Count; }
        else if (rd.Plan != null)
        {
            r.OthersRound = true; r.OthersWalls = 0; r.OthersAt = ""; r.BandWalls = 0; r.BandAt = ""; r.DestSteps = rd.Plan.path.Count; r.DestWalls = rd.Plan.walls.Count; r.ViaDoor = MoveViaDoor(rd.Plan);
            try { if (rd.Plan.RiskText(server) != "") r.Explosive = true; } catch { }
            return;
        }
        ObjectID obj = ObjectID.None;
        foreach (var w in way.walls) if (!way.breaks.ContainsKey(w.p) && MovePlacedWall(server, player, w.p, w.obj, ref craftable)) { obj = w.obj; break; }
        r.OthersObj = (int)obj;
        // 이동기지벽 검수 1 중2: never when the way breaks a base wall too (the walk keeps the band closed whatever the rules allow)
        r.OthersCanClose = r.OthersWalls == 1 && r.BandWalls == 0 && obj != ObjectID.None
            && (AIBody.InventoryCounts(server, player).TryGetValue(obj, out int have) && have > 0 || AIBody.BagHasRoomFor(server, player, obj));
    }
    // the way to a tile with every wall someone else made closed (none allowed), kept per character and tile (이동 공용화: taken out of
    // MoveOthersRound as it was, for the gather dig ways too — MoveCommonDigWay; Why: the planner's reason, for those)
    // 이동 공용화 검수 1 (M1): planCKeep — the gather dig ways keep a found way while the body is within max(2, its tiles / 10), PlanC's
    // rule (MoveStepRules.RoundKept); the move rules' round as before (false)
    private static string MoveRoundKey(int2 tile) => (AIAgent.Cur.Id ?? "") + "|" + tile.x + "," + tile.y;
    private static bool MoveRoundKept(MoveRound rd, float now, int2 me, int2 tile, bool planCKeep)
        => rd != null && MoveStepRules.RoundKept(rd.Plan != null, now - rd.At, math.cmax(math.abs(rd.From - me)), rd.Plan != null ? rd.Plan.path.Count : 0, math.distance((float2)me, (float2)tile), planCKeep);
    private static MoveRound MoveOthersRoundOf(World server, Entity player, int2 tile, bool planCKeep = false)
    {
        float now = Time.realtimeSinceStartup; int2 me = AIEdge.StandTile(server, AIBody.Pos(server, player));
        string key = MoveRoundKey(tile);
        // 재검수 3 고치면 좋음 (the cost): a found way is kept 5 s / 2 tiles as before; no way (a closed base: the search spreads to
        // its cap) is kept 10 s and within max(6, an eighth of the distance) — PlanC's own rule for a no-way plan (AIBrain.Preparation.cs)
        bool keep = _msRounds.TryGetValue(key, out var rd) && MoveRoundKept(rd, now, me, tile, planCKeep);
        if (!keep)
        {
            var close = MoveRoundCloser(server, player);
            TunnelPlan rp; string rwhy;
            // 모드성능 S5 (설계 5-1 "결과가 올 때까지 앞 판정을 유지"): with a verdict already kept for this tile, the new one is searched on the
            // path worker and the kept one answers until it is there (a job begun more than 2 tiles away or 60 frames ago is dropped);
            // the first verdict for a tile is searched here as before (in the decision window)
            // 검수 3 M3: a verdict no longer kept answers while its new job runs for MoveRoundWaitSeconds more than its keep time (5 s found, 10 s
            // none: MoveStepRules.RoundKept) — older (a walking member whose new job is cancelled at each ask as it moves on), this tile's verdict is
            // searched here, now, as before S5 (PLAN-SYNC move.round)
            bool old = rd != null && now - rd.At > (rd.Plan != null ? 5f : 10f) + MoveRoundWaitSeconds;
            var tk = AIBodyPlans.Named("round:" + key);
            if (tk != null && (math.cmax(math.abs(tk.Start - me)) > 2 || tk.Changed || tk.WaitFrames > 60 || old && !tk.Done)) { AIBodyPlans.Cancel(tk); AIBodyPlans.SetNamed("round:" + key, null); tk = null; }
            if (rd != null && !old && tk == null)
            {
                var bp = AIBody.Pos(server, player);
                tk = AIBodyPlans.Begin("move.round", AITunnel.BeginBodyPlan(server, player, bp, tile, -1, false, false, false, false, close), me, tile);
                AIBodyPlans.SetNamed("round:" + key, tk);
            }
            if (rd != null && !old && !tk.Done) return rd;
            if (tk != null && tk.Done) { AIBodyPlans.SetNamed("round:" + key, null); rp = tk.Result; rwhy = tk.Reason; }
            else using (AIFrameProf.S("move.round")) rp = AITunnel.Plan(server, player, tile, out rwhy, -1, false, false, false, false, close);   // 이동기지벽 검수 2 중C: its cost in the PERF lines
            _msRounds[key] = rd = new MoveRound { At = now, From = me, Plan = rp, Why = rwhy };
            if (_msRounds.Count > 64) MoveRoundsClear();
        }
        return rd;
    }
    // 검수 3 M3: the verdict cache cleared — every member's round jobs on the path worker go with it (cancelled, out of AIBodyPlans' table)
    private const float MoveRoundWaitSeconds = 5f;
    private static void MoveRoundsClear() { _msRounds.Clear(); AIBodyPlans.DropNamedAll("round:"); }
    // 이동기지벽 (2026-11-17): the closed way's planned walls — someone else's walls and the base walls of every plan (own too; none when
    // trapped: MoveBaseBand) — so the way shown (the move rows' round, the gather dig ways' round) is the way the walk takes (the walk
    // closes the base walls by TunnelSkill.BaseCloseFor, someone else's by CloseWallFor)
    private static Func<int2, ObjectID, bool> MoveRoundCloser(World server, Entity player)
    {
        var others = MoveOthersCloser(server, player, null);
        var band = MoveBaseBand(server, player);
        return band == null ? others : (p, o) => band((p.x, p.y)) || others(p, o);
    }
    // the walls someone else made, closed for a plan / a walk (allow: one tile the move rules decided to break through)
    private static Func<int2, ObjectID, bool> MoveOthersCloser(World server, Entity player, (int x, int y)? allow)
    {
        HashSet<ObjectID> craftable = null;
        return (p, obj) => !(allow.HasValue && p.x == allow.Value.x && p.y == allow.Value.y) && MovePlacedWall(server, player, p, obj, ref craftable);
    }
    // 재검수 K3: every walk started while the move rules are in charge keeps the walls someone else made closed in each of its
    // plans (but the one the rules break through); null otherwise — every other walk plans as before (TunnelSkill.CloseWallFor)
    private static readonly bool _msCloseHook = MoveCloseHook();
    // 검수 2 중1: the walls someone else placed as fill cells of every walk that fills (TunnelSkill._othersFill) — the same judgment as the closer
    private static readonly bool _dfOthersHook = DigFillOthersHook();
    private static bool DigFillOthersHook() { TunnelSkill.OthersFillFor = (s, p) => MoveOthersCloser(s, p, null); return true; }
    private static bool MoveCloseHook() { TunnelSkill.CloseWallFor = MoveScriptCloseWall; AIEdge.ExtraWalkDoor = MoveScriptHostDoor; AIEdge.ExtraWalkDoorTiles = MoveScriptHostDoorTiles; return true; }
    // 이동탐험 커밋 5 호스트 문 (사용자 결정 2026-11-15): a door someone else placed is a door the walk opens, passes and closes.
    // 호스트 문 모든 걸음 (사용자 결정 2026-11-16 "B로. 있는 문을 못 지나가는게 말이 안 돼. 언제든 상호작용 가능하도록"): in every
    // walk — follow, farm, craft, place, store, no goal, a fight — as the move / gather walks before (the gate 'the move or the
    // gather rules in charge', HostDoorRulesInCharge, is gone). Kept: only a door this character saw (HostDoorBook) — the
    // planners plan on what the character observed (the travel map, AIVision); a door never seen would be a fact about ground
    // it has no look at (AITunnel reads an unseen tile as a door when PassDoorTile says so). The look runs in every body frame
    // (HostDoorFrame from AIBody.Tick, any skill, any goal) and once more when a walk takes the doors near (HostDoorLookNow from
    // AINavigator.TakeDoorsNow), so a door is known as soon as it is in view in any walk. Not read by the enemy reach
    // (AIEdge.Reach reads IsWalkDoorTile: a host door still stops enemies) nor by the own-door close (AIEdge.TrackDoor:
    // IsWalkDoorTile); a host door a walk opened is owed a close by the walk's door step itself (AINavigator.DoorStep →
    // AIEdge.OweHostDoor), whatever walk it is. The doors seen are kept per character (Core/AIHostDoors.cs HostDoorBook, by
    // member id and world — 호스트문채집 검수 1 M1). Team doors (AIEdge.TeamDoorTile) are every walk's and are not this
    private static readonly HostDoorBook _hostDoors = new HostDoorBook();
    private static bool MoveScriptHostDoor(int2 t) => _hostDoors.Pass(AIAgent.Cur?.Id, AIPlayerSpikeMod.WorldId, true, t);   // 호스트문채집 검수 1 M1: this world's only
    private static IEnumerable<int2> MoveScriptHostDoorTiles() => _hostDoors.Tiles(AIAgent.Cur?.Id, AIPlayerSpikeMod.WorldId, true);
    // Every body frame (AIBody.Tick, beside AIEdge.TrackDoor — any skill, any goal, a fight too): the walk's hook is kept on and the
    // doors in view are looked at every HostDoorBook.LookSeconds (the clock is the character's, so a second caller would not look twice)
    internal static void HostDoorFrame(World server, Entity player, float now)
    {
        if (AIAgent.Cur == null) return;
        // 재검수 3 고치면 좋음: the walk's hook is put on here too (the static init puts it on first; this keeps it on)
        if (AIEdge.ExtraWalkDoor == null) { AIEdge.ExtraWalkDoor = MoveScriptHostDoor; AIEdge.ExtraWalkDoorTiles = MoveScriptHostDoorTiles; }
        if (!_hostDoors.LookDue(AIAgent.Cur.Id, now)) return;
        try { MoveLookHostDoors(server, player, HostDoorArea()); } catch (Exception e) { AIPlayerSpikeMod.LogError("host door look failed", e); }
    }
    // 호스트 문 모든 걸음: a walk that takes the doors near now (AINavigator.TakeDoorsNow) looks first, with no clock — a door that just
    // came into view is passable in this very search
    internal static void HostDoorLookNow(World server, Entity player)
    {
        if (AIAgent.Cur == null) return;
        try { MoveLookHostDoors(server, player, HostDoorArea()); } catch (Exception e) { AIPlayerSpikeMod.LogError("host door look failed", e); }
    }
    // for the seen line: the goal and the skill the look happened in
    private static string HostDoorArea() => $"{Goal.kind}/{AIBody.Current?.Name ?? "none"}";
    // seen in view: a door that is not this character's own (AIEdge.IsWalkDoorTile) is remembered; a remembered tile seen with no door is forgotten
    // (area: the goal / skill of the look, for the line). 호스트문채집 검수 1 M1: in this world's book. L1: a team door
    // (AIEdge.TeamDoorTile: every walk passes it anyway) is not a host door — not noted, and forgotten if it was
    private static void MoveLookHostDoors(World server, Entity player, string area)
    {
        var pos = AIBody.Pos(server, player); var me = AIBody.TileOf(pos); string id = AIAgent.Cur.Id, world = AIPlayerSpikeMod.WorldId;
        var doors = AIDoorFacts.InWindowLastByTile(server, me, 24);
        foreach (var kv in doors) if (!AIEdge.IsWalkDoorTile(kv.Key) && !AIEdge.TeamDoorTile(kv.Key) && AIVision.CanSee(pos, (float2)kv.Key) && _hostDoors.Note(id, world, kv.Key)) AIPlayerSpikeMod.Log($"EDGE host door: someone else's door {kv.Value.id} at ({kv.Key.x},{kv.Key.y}) seen — every walk may open, pass and close it area={area}");
        _hostDoors.Forget(id, world, t => !doors.ContainsKey(t) && AIVision.CanSee(pos, (float2)t) || AIEdge.IsWalkDoorTile(t) || AIEdge.TeamDoorTile(t));
    }
    // the first host door a planned way goes through ("" none; 호스트문채집 검수 1 L1: a team door is not one — no host door words for it)
    private static string MoveViaDoor(TunnelPlan way)
    {
        if (way == null) return "";
        foreach (var p in way.path) if (!AIEdge.IsWalkDoorTile(p) && !AIEdge.TeamDoorTile(p) && AIEdge.PassDoorTile(p)) return $"({p.x},{p.y})";
        return "";
    }
    // 이동 공용화 (사용자 결정 A: the gather script too breaks no wall someone else made — it goes round by a door or an open way, and
    // with none that target is left out, MoveCommonDigWay): while the move rules walk (MoveRulesWalk). The one tile the move rules
    // break through (OthersAllow) only while they are in charge (MoveStepRules.OthersAllowFor): a gather walk has none — its step has
    // no 'break one and put the same block back', and the move run's state is a step's before then
    // 이동기지벽 A (2026-11-17): the base walls of every member's plan (own too, any material) are closed beside these in the same walk
    // by the one base hook (TunnelSkill.BaseCloseFor → AIBrain.BaseWalls.cs GatherBaseCloseWall, on while MoveRulesWalk) — not here,
    // so a walk both rules own counts and says them once; trapped (this trapped key, or the gather side's way-out read): open there too
    private static Func<int2, ObjectID, bool> MoveScriptCloseWall(World server, Entity player, TunnelSkill sk)
    {
        if (!MoveRulesWalk) return null;
        if (sk != null && _mcTrapped.Open(AIAgent.Cur?.Id, sk.Key, Time.realtimeSinceStartup)) return null;   // 이동 갇힘 파나감 2: a walk out of a base it is trapped in closes nothing
        var allow = MoveStepRules.OthersAllowFor(MoveScriptInCharge, _msRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var r) && r.St != null ? r.St.OthersAllow : null);
        return MoveOthersCloser(server, player, allow);
    }
    // 이동 공용화 (사용자 결정 A, 채집 대화 청): a gather dig target's way while the move rules walk for the gather script
    // (MoveRulesGather; the callers ask it, AIBrain.Candidates.Gather.cs / .Explore.cs). The build's plan as it is when it found none
    // (blocked) or breaks no wall someone else made; else the way planned with those walls closed (the walk keeps them closed:
    // MoveScriptCloseWall), put in this build's plan for the target, so every later reader of the build (the dig's text, the script
    // row's walk / walls, the hazard fact, the base wall record) reads the way the walk takes — none: null, the target left out
    // (othersWall). The reason of a target left out goes to BuildContext.NoWay by its dig key (MoveStepRules.NoWayWhy), first one
    // kept: the gather side reads it.
    // 검수 2 (N1 · N2): the closed way is the one this build's own steps found (MoveCommonWaySteps → BuildContext.Rounds), read as it
    // is — no keep rule here, so no search at once in a build with a batch; none found there: the target is put off to the next
    // build (BuildContext.Later: not offered, no mark, not a dead ore — GatherScriptNoteDeadOre asks MoveCommonLater). Only a build
    // with no batch (one call, no preparation) searches at once (the move rules' round, PlanC's tile rule). MoveStepRules.DigRoundFrom.
    // group (검수 1 M2, 검수 2 N3): the watch's way out — BuildContext.DigOut counts it, NoWay[group] = othersWall while every end asked
    // so far was left out for a wall someone else made and none was offered
    internal static TunnelPlan MoveCommonDigWay(World server, Entity player, string key, int2 target, TunnelPlan plan, ref string why, string group = null)
    {
        var ctx = _building;
        if (MoveStepRules.DigOutKeep(group, ctx != null && ctx.Trapped)) return plan;   // 이동 갇힘 파나감: trapped — the end as planned, no mark
        if (plan == null && ctx != null && ctx.Later.Contains(key)) return null;   // asked again after it was put off (the direct ask, then its Complete)
        string at = null; bool baseOn = false;   // 이동기지벽 검수 1 중2: a base wall on the way wakes the closed search too
        if (plan != null)
            try { at = MoveClosedAt(server, player, plan, out baseOn); }
            catch (Exception e) { AIPlayerSpikeMod.LogError("move common: the walls of a gather way failed (the plan kept)", e); MoveCommonGroupNote(ctx, group, null, true); return plan; }
        if (!MoveStepRules.ClosedSearchWanted(plan != null, at != null))
        {
            string tag0 = MoveStepRules.NoWayWhy(plan != null, false, false);
            if (ctx != null) { MoveStepRules.NoteFirst(ctx.NoWay, key, tag0); MoveCommonGroupNote(ctx, group, tag0, plan != null); }
            return plan;
        }
        long k = ((long)target.x << 32) ^ (uint)target.y;
        (int2 tile, TunnelPlan plan, string why) br = default;
        bool have = ctx != null && ctx.Rounds.TryRead(k, out br);
        var src = MoveStepRules.DigRoundFrom(ctx?.Batch != null, have);
        if (src == MoveStepRules.RoundFrom.Later)
        {
            ctx.Later.Add(key);
            why = $"{(baseOn ? "기지 벽" : "남이 지은 벽")} {at}을(를) 닫은 길을 이번 판단에서 아직 찾지 못해 다음 판단으로 미룸";
            return null;
        }
        TunnelPlan rp; string rwhy;
        if (src == MoveStepRules.RoundFrom.Build) { rp = br.plan; rwhy = br.why; }
        else
        {
            try { var rd = MoveOthersRoundOf(server, player, target, true); rp = rd.Plan; rwhy = rd.Why; }
            catch (Exception e) { AIPlayerSpikeMod.LogError("move common: the way with someone else's walls closed failed (the plan kept)", e); MoveCommonGroupNote(ctx, group, null, true); return plan; }
        }
        var pick = MoveStepRules.DigWayOf(true, true, rp != null);
        string tag = MoveStepRules.NoWayWhy(true, true, rp != null, baseOn);
        why = pick == MoveStepRules.DigWay.Closed ? rwhy : $"{(baseOn ? "기지 벽" : "남이 지은 벽")} {at}을(를) 부수지 않고는 길 없음";
        // 기지벽 파고메우기 C1 (scope.md 3-2 C1, 공용): with digfill on the gather dig way is picked by the walk's own verdict (Core DigFillRules.Decide:
        // the closed way none or more than N longer and a block or bag room → the build's plan, its walk digs and fills; else the closed way;
        // refused → none). The baseWall NoWay mark is gone (a base wall is dug and filled); refused past someone else's wall keeps othersWall
        // 검수 2 중2: on exactly when the walk of this row fills (DigFillRules.WalkFillOn, the hook's own condition — a gather script's walk: GatherWalksOn)
        if (DigFillRules.WalkFillOn(DigFillRules.On, GatherScriptInCharge, DigFillRules.GatherWalksOn, BasePlanMap.MoveWalkCloseOn(WalkBandOn, false))) DigFillCommonWay(server, player, plan, rp, rwhy, at, baseOn, ref pick, ref tag, ref why);
        var way = pick == MoveStepRules.DigWay.Closed ? rp : pick == MoveStepRules.DigWay.Open ? plan : null;   // 기지벽 파고메우기 C1: Open — the build's plan (digfill on only)
        if (ctx != null)
        {
            ctx.Later.Remove(key);
            MoveStepRules.NoteFirst(ctx.NoWay, key, tag); MoveCommonGroupNote(ctx, group, tag, way != null);
            float pat = Time.realtimeSinceStartup; int2 pfrom = AIEdge.StandTile(server, AIBody.Pos(server, player));
            if (ctx.Plans.TryGetValue(k, out var old)) { pat = old.at; pfrom = old.from; }
            ctx.Plans[k] = (pat, pfrom, 0, way, why);   // seen 0: an edge way asked later plans its own
        }
        return way;
    }
    private static void DigFillCommonWay(World server, Entity player, TunnelPlan plan, TunnelPlan rp, string rwhy, string at, bool baseOn, ref MoveStepRules.DigWay pick, ref string tag, ref string why)
    {
        ObjectID obj = ObjectID.None;
        var band = MoveBaseBand(server, player); HashSet<ObjectID> craftable = null;
        foreach (var w in plan.walls) if (!plan.breaks.ContainsKey(w.p) && (band != null && band((w.p.x, w.p.y)) || MovePlacedWall(server, player, w.p, w.obj, ref craftable))) { obj = w.obj; break; }
        bool have = false, room = false;
        try { have = AIEdge.WallBlocks(server, player).Count > 0; room = obj != ObjectID.None && AIBody.BagHasRoomFor(server, player, obj); } catch { }
        var v = DigFillRules.Decide(rp != null ? rp.path.Count : -1, plan.path.Count, have, room, false);
        pick = DigFillRules.CommonWay(v, rp != null);
        tag = DigFillRules.CommonTag(v, rp != null, baseOn);
        why = pick == MoveStepRules.DigWay.Closed ? rwhy : $"{DigFillRules.WallWord(!baseOn)} {at}: {v.Why}";   // 검수 2 중4: a band cell "기지 벽", else "놓인 벽"
    }
    // 검수 2 (N1): a dig key this build put off (GatherScriptNoteDeadOre: not a dead ore — its closed way was not searched)
    internal static bool MoveCommonLater(string key) => _building != null && _building.Later.Contains(key);
    // the first wall someone else made that a plan breaks ("(x,y)"), null: none
    // 이동기지벽 검수 1 중2: the first wall the walk keeps closed that a plan breaks — a base wall band cell first (baseWall), else a wall
    // someone else made; null: none
    private static string MoveClosedAt(World server, Entity player, TunnelPlan plan, out bool baseWall)
    {
        baseWall = false;
        var band = MoveBaseBand(server, player);
        if (band != null) foreach (var w in plan.walls) if (!plan.breaks.ContainsKey(w.p) && band((w.p.x, w.p.y))) { baseWall = true; return $"({w.p.x},{w.p.y})"; }
        return MoveOthersAt(server, player, plan);
    }
    private static string MoveOthersAt(World server, Entity player, TunnelPlan plan)
    {
        HashSet<ObjectID> craftable = null;
        foreach (var w in plan.walls) if (!plan.breaks.ContainsKey(w.p) && MovePlacedWall(server, player, w.p, w.obj, ref craftable)) return $"({w.p.x},{w.p.y})";
        return null;
    }
    // 이동 공용화 검수 1 M1 · 검수 2 (N1 · N2): the closed way of a gather dig target searched in the build's own steps — a job of the
    // build's batch (PlanBatch.BeginSinglePlan with the closed walls), Step(32) per step as PreparePlan's, so no frame holds a whole
    // search; its result goes to BuildContext.Rounds (this build's only — out to _msRounds after validation: MoveCommonKeepRounds).
    // Only when the target's plan (the build's, given) breaks a wall someone else made and the build has none for it yet; a round
    // kept outside (validated before, PlanC's tile rule) is taken instead of a search. No batch: nothing here (a lone
    // AITunnel.BeginPlan is never stepped over frames — its validation asks that the body has not moved, AITunnel.cs checkMovement);
    // MoveCommonDigWay searches at once then. A failure (PrewarmPlans' form: caught, the job abandoned): no round, the target put off
    internal static IEnumerable<int> MoveCommonWaySteps(World server, Entity player, int2 target, TunnelPlan plan)
    {
        if (plan == null) yield break;
        var ctx = _building; var batch = ctx?.Batch;
        if (batch == null) yield break;
        string at = null; bool failed = false;
        try { at = MoveClosedAt(server, player, plan, out _); } catch (Exception e) { AIPlayerSpikeMod.LogError("move common: the walls of a gather way failed", e); failed = true; }
        if (failed || !MoveStepRules.ClosedSearchWanted(true, at != null)) yield break;
        long k = ((long)target.x << 32) ^ (uint)target.y;
        if (ctx.Rounds.TryRead(k, out _)) yield break;   // found in this build already (a rebuild in the same build, two targets on one tile)
        float now = Time.realtimeSinceStartup; int2 me = AIEdge.StandTile(server, AIBody.Pos(server, player));
        if (_msRounds.TryGetValue(MoveRoundKey(target), out var kept) && MoveRoundKept(kept, now, me, target, true)) { ctx.Rounds.Put(k, (target, kept.Plan, kept.Why)); yield break; }
        AITunnel.PlanJob job = null;
        try { job = batch.BeginSinglePlan(target, -1, false, false, false, false, MoveRoundCloser(server, player)); }   // 이동기지벽: and the base walls
        catch (Exception e) { AIPlayerSpikeMod.LogError("move common: the closed way's search failed to start (the target put off)", e); failed = true; }
        if (failed) yield break;
        while (true)
        {
            bool done = false;
            try { done = job.Step(32); }
            catch (Exception e) { AIPlayerSpikeMod.LogError("move common: the closed way's search failed (the target put off)", e); failed = true; }
            if (failed) { try { job.Abandon(); } catch (Exception) { } yield break; }
            if (done) break;
            yield return 1;
        }
        if (job.Changed) throw new PreparationChanged(job.Reason);
        ctx.Rounds.Put(k, (target, job.Result, job.Reason));
        yield return 1;
    }
    // 검수 2 (N2): after the build's read set validated without Changed (AIBrain.Loop.cs, right after ValidatePreparation): its closed
    // ways go to the cache outside the build (_msRounds, the move rules' too), as found from the batch's start (From = batch.Start,
    // At = when the preparation began). A build thrown away never comes here, so none of its ways stays. Note: a build the gather
    // script picks from ends before that validation (AIBrain.Loop.cs StepScriptPickSafe) — its ways stay the build's own
    internal static void MoveCommonKeepRounds(BuildContext ctx, float at)
    {
        if (ctx == null || ctx.Batch == null || ctx.Rounds.Count == 0) return;
        int2 start = ctx.Batch.Start;
        ctx.Rounds.MoveOut((k, r) =>
        {
            if (_msRounds.Count >= 64) MoveRoundsClear();
            _msRounds[MoveRoundKey(r.tile)] = new MoveRound { At = at, From = start, Plan = r.plan, Why = r.why };
        });
    }
    // 검수 1 M2 · 검수 2 N3: the watch's way out's group count is the build's own (BuildContext.DigOut, Core GroupTally) — kept over a
    // rebuild in the same BuildContext, never shared by two characters' builds. An end asked is offered when a way comes back
    // (nothing after the ask leaves it out: DigOutSteps); a failure keeping the plan counts as offered (검수 2 L2). What the mark says
    // (검수 2 L6): the nearest ends asked (at most AINoProgress.DigOutPlanTries, each with a way of the build's own, none skipped as
    // offered already / running) all lie past walls someone else made
    internal const string MoveCommonDigOut = MoveStepRules.NoWayDigOut;   // the watch's way out (AIBrain.Candidates.Explore.cs DigOutSteps)
    // 이동 갇힘 파나감 (사용자 결정 2026-11-16; was 이동 문 고침 G15's way-out mark MoveCommonJudgeNoWay): this build's map verdict found
    // no way out on foot (AIBrain.Candidates.Explore.cs JudgeDigs, MoveStepRules.JudgeOthersNoWay) — its digs past the base perimeter are
    // offered there, and the watch's way out of the same build keeps its ends (MoveCommonDigWay, MoveStepRules.DigOutKeep). Set by
    // every JudgeDigs that judges (false when not trapped); a build without one keeps false (BuildContext.Trapped's default)
    // 이동 갇힘 파나감 2: judged (JudgeDigs past its early returns — never a prefetch): the character's trapped dig keys start afresh
    internal static void MoveCommonJudgeTrapped(bool trapped, bool judged = false) { if (_building != null) _building.Trapped = trapped; if (judged) _mcTrapped.Judged(AIAgent.Cur?.Id, Time.realtimeSinceStartup); }
    // 이동 갇힘 파나감 2 (HEAD 2026-11-16): a dig offered in a trapped build (the verdict's, the watch's way out) walks with no wall
    // closed — its key is noted per character (Core TrappedDigs, for TrappedDigs.Seconds) and MoveScriptCloseWall gives a walk of
    // that key no closer; not trapped: not noted, the walk closes as before.
    private static readonly TrappedDigs _mcTrapped = new TrappedDigs();
    internal static void MoveCommonTrappedMark(AICandidate c) { if (c != null && _building != null && _building.Trapped) _mcTrapped.Mark(AIAgent.Cur?.Id, c.key, Time.realtimeSinceStartup); }
    private static void MoveCommonGroupNote(BuildContext ctx, string group, string tag, bool offered)
    {
        if (group == null || ctx == null) return;
        if (ctx.DigOut.Note(tag, offered)) ctx.NoWay[group] = MoveStepRules.NoWayOthersWall; else ctx.NoWay.Remove(group);
    }
    // 진단 한 줄 (HEAD 결정 2026-11-16): a gather build's end (AIBrain.Loop.cs CompletePreparationSteps, before its prefetch check, behind
    // MoveRulesGather) says its NoWay / Later / digout counts and frames — Core MoveNoWayLine, at most once a second per character
    // and only when the counts changed (NoWayLineGate)
    private static readonly NoWayLineGate _mcNoWayGate = new NoWayLineGate();
    internal static void MoveCommonNoWayLine(BuildContext ctx, int frames)
    {
        if (ctx == null) return;
        string key = MoveNoWayLine.Key(ctx.NoWay, ctx.Later.Count);
        if (_mcNoWayGate.Due(AIAgent.Cur?.Id, key, Time.realtimeSinceStartup)) AIPlayerSpikeMod.Log(MoveNoWayLine.Line(key, frames));
    }

    private static MoveRunState MsState(MoveScriptRun run, float now)
    {
        int rev = AIGoals.GoalRevision;
        if (run.St != null && run.GoalRev == rev) return run.St;
        if (run.St != null) MoveScriptStats(run, now, "goal changed");
        uint seed = run.St != null ? run.St.Seed * 1664525u + 1013904223u : (uint)Environment.TickCount ^ (uint)(AIAgent.Cur.Id ?? "").GetHashCode() ^ 0x9E3779B9u;
        run.EdgeEndSaid = false; run.ArrivalSaid = false;   // 재검수 고치면 좋음 1: a new step may say its own left-open again (재검수 3: its arrival hold too)
        run.St = new MoveRunState(seed); run.GoalRev = rev; run.Standing = 0f; run.UpperCalls = 0; run.LastStats = now; run.Pending = false; run.Pick = null; run.IdleSince = -1f;
        AIPlayerSpikeMod.Log($"SCRIPT move rules in charge of goal '{Goal.Text}' (rev {rev}); seed={run.St.Seed} area=move");
        return run.St;
    }
    private static void MoveScriptStats(MoveScriptRun run, float now, string why)
    {
        if (run.St == null || run.St.Decisions == 0) return;
        run.LastStats = now;
        var hs = new List<string>(); foreach (var kv in run.St.ByHalt) hs.Add(kv.Key + " " + kv.Value);
        AIPlayerSpikeMod.Log($"SCRIPT-STATS ({why}) goal rev {run.GoalRev}: {run.St.StatsText(run.Standing, run.UpperCalls)}; excluded now {run.St.ExcludedCount(now)}; halts {run.St.Halts} [{string.Join(", ", hs)}]; model calls this session {Calls} area=move");
    }

    // Every frame of the brain tick: the seconds the body stood with nothing running while the rules were in charge; time
    // outside them (a fight, a list, the switch) is not theirs.
    private static void MoveScriptFrame(World server, Entity player, float now, bool running)
    {
        if (!AITestSwitches.MoveScript) return;
        var run = MsRun;
        float dt = run.LastFrame < 0f ? 0f : math.min(0.5f, now - run.LastFrame);
        run.LastFrame = now;
        // 검수 1 고치면 좋음 3 · 사용자 결정 4: the step ended (arrived right after passing, a new goal) with edge walls it opened still
        // open — the next step's rules do not close them: one left-open line and an event upward, once
        if (run.St != null && run.GoalRev != AIGoals.GoalRevision && (run.St.EdgeOn || run.St.OthersOn) && !run.EdgeEndSaid)
        {
            run.EdgeEndSaid = true;
            try
            {
                var open = new List<(int x, int y)>(MoveEdgeOpen(server, run.St.EdgeTiles));
                if (run.St.OthersTile is (int x, int y) ot && MoveEdgeOpen(server, new[] { ot }).Length > 0) open.Add(ot);   // 재검수 K3: someone else's wall broken through
                if (open.Count > 0)
                {
                    var ts = new List<string>(); foreach (var t in open) ts.Add($"({t.x},{t.y})");
                    AIPlayerSpikeMod.Log($"SCRIPT move edge: left-open {string.Join(" ", ts)} (the step ended before they were closed) area=move");
                    AIPlanner.AddEvent($"부수고 지나온 벽 {string.Join(" ", ts)}를 열어 둔 채 단계가 끝남(다시 막기 전에 도착·목표 바뀜)");
                }
            }
            catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: edge end check failed", e); }
        }
        if (!MoveScriptInCharge) { if (run.St != null) run.St.Away(); return; }
        if (run.St == null) return;
        // 커밋 5 바꿈 1: the body got past the edge walls the edge way opened — the rules look at once (close them again 'right after')
        // 재검수 3 고치면 좋음: the walk's hook is put on here too (the static init puts it on first; this keeps it on)
        if (TunnelSkill.CloseWallFor == null) TunnelSkill.CloseWallFor = MoveScriptCloseWall;
        // 이동탐험 커밋 5 호스트 문: the host door hook and look moved to HostDoorFrame (호스트 문 모든 걸음: called from AIBody.Tick, every walk)
        // 재검수 3 K5: past someone else's wall broken through — the rules look at once (the same block back 'right after')
        if (!run.St.OthersOn) run.OthersAsked = false;
        else if (!run.OthersAsked && now - run.EdgeLookAt >= 0.25f && run.St.OthersTile is (int x, int y) ot)
        {
            run.EdgeLookAt = now;
            try
            {
                var pos = AIBody.Pos(server, player); bool hasDest = MoveDest(server, player, out int2 odt, out _);
                if (MoveEdgeOpen(server, new[] { ot }).Length > 0 && run.St.OthersPast(pos.x, pos.z, hasDest, odt.x, odt.y, MoveRunParams.For(AIAgent.Cur.Id)))
                { run.OthersAsked = true; _needCall = true; _needReason = "이동탐험 스크립트: 남의 벽을 지나와 같은 블록 다시 놓기"; }
            }
            catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: others look failed", e); run.OthersAsked = true; }
        }
        if (!run.St.EdgeOn) run.EdgeAsked = false;
        else if (!run.EdgeAsked && now - run.EdgeLookAt >= 0.25f)
        {
            run.EdgeLookAt = now;
            try
            {
                var pos = AIBody.Pos(server, player);
                bool inside = AIEdge.PlanActive && AIEdge.IsInside(AIEdge.StandTile(server, pos));
                if (run.St.EdgePast(pos.x, pos.z, inside, MoveEdgeOpen(server, run.St.EdgeTiles), MoveRunParams.For(AIAgent.Cur.Id))) { run.EdgeAsked = true; _needCall = true; _needReason = "이동탐험 스크립트: 기지 벽을 지나와 다시 막기"; }
            }
            catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: edge look failed", e); run.EdgeAsked = true; }
        }
        if (!running) run.Standing += dt;
        if (run.GoalRev == AIGoals.GoalRevision && now - run.LastStats >= 60f) MoveScriptStats(run, now, "60s");
    }

    // From OnSkillEnded: the rules learn how what they started ended.
    private static void MoveScriptEnded(AISkill s, float now)
    {
        if (!MoveScriptGoal || string.IsNullOrEmpty(s.Key)) return;
        if (!_msRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var run) || run.St == null || run.GoalRev != AIGoals.GoalRevision) return;
        if (!_applying) run.IdleSince = now;
        // 커밋 5 바꿈 2: the bag sort after the grave ended (done or failed): the step may end now (a cut one stays owed until the hold's limit)
        if (s.Key.StartsWith(MoveRunState.TidyKeyHead, StringComparison.Ordinal) && s.Status != SkillStatus.Cancelled)
        {
            run.TidyDoneRev = AIGoals.GoalRevision; AIGoals.CheckSoon();
            AIPlayerSpikeMod.Log($"SCRIPT move grave tidy: {s.Status} — {Trim(s.Reason, 200)} area=move");
        }
        int endStatus = s.Status == SkillStatus.Done ? 0 : s.Status == SkillStatus.Failed ? 1 : 2;
        if (AIDetonateRules.HeldByBlast(endStatus, s.Key, AIDetonate.BlastBlockAt, now)) endStatus = 2;   // a failure the blast move filter just held is no failure of the rules (as the gather script's)
        try { MoveBaseStopEnd(s, endStatus); } catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: base wall stop note failed", e); }   // 이동기지벽 검수 1 중3
        try { run.St.NoteEnd(s.Key, endStatus, s.Reason, now, MoveRunParams.For(AIAgent.Cur.Id)); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: end note failed", e); }
    }

    // The move build adds the travel observation's entrance, dead end, visits and rooms to the shared exit row.
    private static void MoveScriptExitRow(MoveRow r, AICandidate c, AIObservation o, MoveScriptState st, ref AIExploreJudge.Look look, ref AITravelRules.Cell at, ref AIAreaRules.Map areas, ref int headWalk)
    {
        if (look == null) { at = AITravel.Cell(AIBody.TileOf(o.pos)); look = AITravel.Judge(at); }
        var judge = look; var gate = AITravel.Cell(c.tile); var here = at;
        AIAreaRules.Area space = null;
        if (c.exploreArea != 0) { if (areas == null) areas = AITravel.Areas(at); space = AITravel.AreaById(areas, c.exploreArea); }
        var v = space != null ? judge.Exit(gate, cell => space.Contains(cell), space.Index + 1) : judge.Exit(gate, cell => cell.Equals(here));
        r.ReadExit(judge, v, gate, here, space, st, ref headWalk);
        r.Entrance = c.exploreEntrance; r.DeadEnd = c.exploreDeadEnd; r.Visits = c.exploreVisits; r.ToRooms = c.exploreTo;
    }

    // The end of a choice build while the rules are in charge: the pick is made here (no skill starts inside the
    // preparation) and applied by the next brain tick where a model answer would be handled. An exception while picking is
    // one log line and this one build goes to the decision model as before (false).
    private static bool MoveScriptPickSafe(World server, Entity player, float now, Preparation prepared, AIObservation o, List<AICandidate> cands)
    {
        try { MoveScriptPick(server, player, now, prepared, o, cands); return true; }
        catch (Exception e)
        {
            AIPlayerSpikeMod.LogError("SCRIPT move pick failed; this build is handed to the decision model", e);
            if (_msRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var run)) { run.Pending = false; run.Pick = null; }
            return false;
        }
    }
    private static void MoveScriptPick(World server, Entity player, float now, Preparation prepared, AIObservation o, List<AICandidate> cands)
    {
        var run = MsRun; var st = MsState(run, now); var P = MoveRunParams.For(AIAgent.Cur.Id);
        // a build that is not the whole field (the gather/move list was open: only its entries; the minimal set after failed
        // builds): nothing is said upward from it — the list is closed and the next build is looked at
        bool partial = AIExpedition.Active || S._buildMinimalLast;
        if (AIExpedition.Active) { try { AIExpedition.CloseList(); } catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: closing the list failed", e); } }
        var rows = new List<MoveRow>(cands.Count);
        AIExploreJudge.Look look = null; AITravelRules.Cell at = AITravel.Cell(AIBody.TileOf(o.pos)); AIAreaRules.Map areas = null; int headWalk = -2;
        bool destStep = MoveRunState.IsDest(Goal.kind); HashSet<ObjectID> craftable = null;   // 커밋 5
        foreach (var c in cands)
        {
            var r = new MoveRunRow
            {
                Kind = c.kind ?? "", Key = c.key ?? "", Progress = c.progress, DigOut = c.digOut, DigMark = c.exploreDig, ExitMark = c.exploreExit,
                Heal = c.kind == "eat" && (c.combatHeal || AIChoiceTails.Heals(c.desc)),
                Dist = math.distance(o.pos.xz, (float2)c.tile),
                ExKey = MoveRunState.ExKeyOf(c.kind ?? "", c.key ?? "", c.tile.x, c.tile.y),
            };
            if (c.kind == "explore" || c.kind == "travel_turn")
            {
                try { MoveScriptExitRow(r, c, o, st, ref look, ref at, ref areas, ref headWalk); }
                catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: exit verdict failed", e); r.ExitMark = AIExploreJudge.ExitKnown; }
            }
            // 검수 4 K1 (사용자 플레이 2 쓰러짐 2·3의 꼴): a dig that is not the map verdict's (the watch's way out to a remembered
            // exploration end: its planned way) carries the build's hazard fact when that way breaks an explosive wall and no way
            // round was offered (AIBrain.Candidates.cs: AIWallRisk.RouteText; a way round takes the fact off and is walked with
            // the explosive walls closed) — never the rules' pick, as the gather wiring marks it (GatherRow.Explosive)
            if (c.kind == "dig" && c.exploreDig == 0 && (c.desc ?? "").Contains(AIWallRisk.Note)) r.Explosive = true;
            // 사용자 결정 3: a way out the watch offers (a planned dig to a remembered exploration end) does not break a wall someone else made either
            // 헤맴 상한 (DriftTiles) · 못 본 곳 파기: a dig's place (the target tile) — the fence reads it (MoveRunState.DriftAway); the
            // build's dig into ground not seen yet is marked (its way was checked for walls someone else made when it was offered)
            if (c.kind == "dig") { r.X = c.tile.x; r.Y = c.tile.y; r.Blind = c.digBlind; }
            if (c.kind == "dig" && c.exploreDig == 0 && c.digOut && !c.digBlind) { try { var dp = PlanC(server, player, c.tile, out _); MoveOthersOn(server, player, dp, r, ref craftable); MoveBaseOn(server, player, dp, r); } catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: others' walls failed", e); } }
            // 실기 1 D4: the room the walking exit is offered for (0: a corridor way) — a dead end is left out for the side it was gone into from
            if (c.kind == "explore" || c.kind == "travel_turn") r.Side = c.exploreArea;
            // 커밋 5: a goto / home / grave step's destination walks (a goal dig: progress, not the map verdict's, not a way out),
            // the base keeping's repair rows and the wall blocks lying about (바꿈 1)
            if (destStep)
            {
                try
                {
                    if (c.kind == "dig" && c.progress && c.exploreDig == 0 && !c.digOut && MoveRunState.DestWalkKey(c.key)) MoveDestRow(server, player, r, c, ref craftable);
                    else if (c.kind == "edgerepair" && c.tiles != null) { r.Tiles = c.tiles.ConvertAll(t => (t.x, t.y)).ToArray(); r.Outside = (c.key ?? "").EndsWith(":out", StringComparison.Ordinal); r.X = c.tiles[0].x; r.Y = c.tiles[0].y; }
                    else if (c.kind == "pickup") { r.WallBlock = PugDatabase.GetObjectInfo(c.itemId, 0)?.tileType == TileType.wall; r.ComesByItself = c.comesByItself; r.X = c.tile.x; r.Y = c.tile.y; r.ItemId = (int)c.itemId; }
                }
                catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: destination row failed", e); }
            }
            // how near the choice's place is to an enemy in view (the danger state leaves such places out)
            if (c.kind != "eat" && c.kind != "continue" && c.kind != "wait" && c.kind != "retreat" && c.kind != "away" && c.kind != "stop_action")
                foreach (var e in o.enemies)
                {
                    if (AIEdge.LastAssessedCannotCome(e.entity)) continue;
                    float ed = math.distance(e.pos.xz, (float2)c.tile);
                    if (r.EnemyDist < 0f || ed < r.EnemyDist) r.EnemyDist = ed;
                    int lh = AIVitals.LethalHit(e.id);
                    if (ed <= P.DangerTiles && lh > 0 && o.health <= lh) r.OneHitEnemy = true;
                }
            rows.Add(r);
        }
        run.ViaDoors.Clear(); foreach (var rr in rows) if (rr is MoveRunRow mrr && mrr.ViaDoor != "") run.ViaDoors[mrr.Key] = mrr.ViaDoor;   // 호스트 문
        var f = new MoveRunFacts { Step = Goal.kind, Now = now, X = o.pos.x, Y = o.pos.z, Hp = o.health, MaxHp = o.maxHealth, Hunger = o.hunger, ReplanPending = AIPlanner.ReplanPending, HeadWalk = Math.Max(-1, headWalk) };
        StepFoodFill(server, player, o, cands, rows, f);   // 체력 먹기 · 배고픔 먹기 순서: R3's heal numbers, R4's order facts
        foreach (var e in o.enemies)
        {
            if (AIEdge.LastAssessedCannotCome(e.entity)) continue;
            if (f.EnemyDist < 0f || e.dist < f.EnemyDist) f.EnemyDist = e.dist;
            int lethal = AIVitals.LethalHit(e.id);
            if (e.dist <= P.DangerTiles && lethal > 0 && o.health <= lethal) f.OneHitNear = true;
        }
        try { f.SeenCells = AIMemory.SeenCount; } catch { }
        f.BlindPending = S._blindPending; f.BlindNote = Trim(S._blindNote ?? "", 160);   // 못 본 곳 파기 (this build's search for the digs into ground not seen yet)
        f.BlindRoundFor = S._blindOpen && S._blindOpenSince >= 0f ? Time.realtimeSinceStartup - S._blindOpenSince : -1f;   // 호스트문채집 검수 2 N2: the round of the blind ends offering nothing yet, for how long
        var cur = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current : null;
        f.RunningKey = cur?.Key ?? "";
        // 설계 2-1 (PrevRoom) · 2-3 (나): the room the body stands in, and why the running exploration stands — as values
        try
        {
            if (areas == null) areas = AITravel.Areas(at);
            f.Room = AITravel.AreaId(areas?.AreaAt(at));
            if (cur is TravelSkill ts)
            {
                f.Halt = ts.HaltWhy; f.HaltId = ts.HaltId; f.Standing = ts.Halted || ts.WaitingForExit;
                if (f.Halt == MoveHalt.Lost) AITravel.Areas(at, true);   // 2-3 7: the next look is made on an analysis from the cell stood on
            }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: room / halt facts failed", e); }
        // 커밋 5: a goto / home / grave step's facts — the destination (and why no walk goes there), the body's side of the base
        // plan, the wall blocks in the bag, the opened edge walls open now (바꿈 1), the bag sort owed after the grave (바꿈 2)
        if (destStep)
        {
            try
            {
                if (MoveDest(server, player, out int2 dt, out string dl)) { f.HasDest = true; f.DestX = dt.x; f.DestY = dt.y; f.DestLabel = dl; }
                if (!rows.Exists(x => x is MoveRunRow d && d.Dest)) f.DestWhy = Trim(AIGoalFeatures.StallNote(server, player, Goal.kind), 160);
                f.BodyInside = AIEdge.PlanActive && AIEdge.IsInside(AIEdge.StandTile(server, o.pos));
                int blocks = 0; foreach (var b in AIEdge.WallBlocks(server, player)) blocks += b.n; f.BlocksInBag = blocks;
                f.EdgeOpen = MoveEdgeOpen(server, st.EdgeTiles);
                f.TidyOwed = MoveTidyOwed(run);
                // 재검수 K3: the wall someone else made that was broken through — open now, its block in the bag
                if (st.OthersTile is (int x, int y) otl)
                {
                    f.OthersOpen = MoveEdgeOpen(server, new[] { otl }).Length > 0;
                    f.OthersBlocks = AIBody.InventoryCounts(server, player).TryGetValue((ObjectID)st.OthersObj, out int nb) ? nb : 0;
                }
                // 검수 1 K1: a destination walk that runs — the plan it follows now (tiles left from the plan tile nearest the body), its walls
                if (cur is TunnelSkill tw && MoveRunState.DestWalkKey(tw.Key) && tw.PlanNow is TunnelPlan wp)
                {
                    int2 me = AIEdge.StandTile(server, o.pos); int near = -1, nd = int.MaxValue;
                    for (int i = 0; i < wp.path.Count; i++) { int dd = math.abs(wp.path[i].x - me.x) + math.abs(wp.path[i].y - me.y); if (dd < nd) { nd = dd; near = i; } }
                    f.WalkLeft = near >= 0 && nd <= 2 ? wp.path.Count - 1 - near : wp.path.Count; f.WalkWallsLeft = wp.walls.Count; f.WallsMined = tw.WallsMined;
                }
            }
            catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: destination facts failed", e); }
        }
        var np = NoProgressNow; f.WatchStalled = np.Stalled; f.WatchTravelLike = np.TravelLike;
        if (partial) f.ReplanPending = true;

        var d = st.Decide(rows, f, P);

        float prepMs = RecordScriptDecision(now, prepared, o, cands, partial ? "이동탐험 스크립트: 온전한 선택지로 다시 살핌" : null);

        run.Pick = d.Index >= 0 ? cands[d.Index] : null; run.Row = d.Index >= 0 ? rows[d.Index] : null; run.Decision = d; run.Pending = true; run.Id = _reqId; run.Rev = Revision;
        run.Partial = partial;
        string stood = cur == null && run.IdleSince >= 0f ? $" stood={now - run.IdleSince:F2}s" : "";
        AIPlayerSpikeMod.Log($"DECISION #{_reqId} SCRIPT rule={d.Rule} pick={(run.Pick != null ? $"[{run.Pick.kind} {run.Pick.key}]" : d.Tidy ? "[bagtidy]" : d.PlaceBack ? "[placeback]" : "[none]")} tier={(d.Tier == "" ? "-" : d.Tier)} why='{d.Why}' trigger='{Trim(prepared.Trigger, 80)}' choices={cands.Count}"
            + $" similar={d.Similar} seed={d.Seed} draw={d.Draw} steps={st.StallSteps} excluded={st.ExcludedCount(now)} hp={o.health}/{o.maxHealth} hunger={o.hunger} room={f.Room} prev={st.PrevRoom} halt={(d.Halt == "" ? "-" : d.Halt)}{stood} running={(cur != null ? cur.Key : "-")} prep={prepMs:F1}ms area=move");
        if (d.EdgeNote != "") AIPlayerSpikeMod.Log($"SCRIPT move edge #{_reqId}: {d.EdgeNote}; blocks {f.BlocksInBag}, inside {(f.BodyInside ? "yes" : "no")}, nearest enemy {(f.EnemyDist >= 0f ? f.EnemyDist.ToString("F1") : "-")} area=move");   // 커밋 5 바꿈 1: the opened edge walls (past / closed / left open), the danger while open
        // 사용자 결정 4: left open — said upward (the rules' request when it may go now, else an event for the next report)
        if (d.EdgeOpenSay != "" && !d.Replan) { try { AIPlanner.AddEvent(MoveRunState.StepWord(Goal.kind) + ": " + d.EdgeOpenSay); } catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: edge event failed", e); } }
        if (AITestSwitches.DecisionLog)
        {
            var fsb = new System.Text.StringBuilder();
            foreach (var c in cands) fsb.Append($" || {c.value} [{c.kind} {c.key}] {c.desc}");
            AITestSwitches.Write($"DECISION #{_reqId} SCRIPT-CHOICES rev={_reqRev} options({cands.Count}):{fsb} area=move");
        }
    }

    // In the brain tick, where a model answer is handled: the rules' pick of the build that just finished.
    private static void MoveScriptApply(World server, Entity player, float now)
    {
        if (!_msRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var run) || !run.Pending) return;
        run.Pending = false;
        var c = run.Pick; var d = run.Decision; var row = run.Row; run.Pick = null;
        if (run.Rev != Revision || !MoveScriptGoal) { AIPlayerSpikeMod.Log($"DECISION #{run.Id} SCRIPT dropped (the goal changed before it was applied) area=move"); _needCall = true; _needReason = "이동탐험 스크립트 선택 버림(목표가 바뀜)"; return; }
        _issuePending = false;
        if (d.Replan)
        {
            run.UpperCalls++;
            string reason = d.ReplanReason + (string.IsNullOrEmpty(_blockNote) ? "" : " 갈 수 없는 곳: " + Trim(_blockNote, 300));
            AIPlayerSpikeMod.Log($"SCRIPT-REPLAN #{run.UpperCalls} (decision #{run.Id}): {reason} area=move");
            try { AIPlanner.RequestReplan(server, player, reason); } catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: re-plan request failed", e); }
        }
        SceneEvent("script", AIScene.F("rule", d.Rule), AIScene.F("kind", c?.kind ?? ""), AIScene.F("key", c?.key ?? ""), AIScene.F("tier", d.Tier), AIScene.F("why", d.Why),
            AIScene.F("seed", (int)d.Seed), AIScene.F("draw", d.Draw), AIScene.F("replan", d.Replan), AIScene.F("area", "move"));
        // 커밋 5 바꿈 2: the one bag sort after the grave (no choice of the build: the rules start it here)
        // 재검수 K3: the same block back on the tile of someone else's wall broken through (the existing placing: PlaceSkill on a tile)
        if (d.PlaceBack)
        {
            run.IdleSince = -1f;
            AIPlayerSpikeMod.Log($"DECISION #{run.Id} SCRIPT RESULT rule={d.Rule} (block {(ObjectID)d.PlaceObj} back on ({d.PlaceX},{d.PlaceY})) area=move");
            try { AIBody.StartSkill(server, player, new PlaceSkill((ObjectID)d.PlaceObj, new int2(d.PlaceX, d.PlaceY)) { Key = $"placeback:{d.PlaceX},{d.PlaceY}" }, now); }
            catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: place back failed", e); }
            return;
        }
        if (d.Tidy)
        {
            run.IdleSince = -1f;
            AIPlayerSpikeMod.Log($"DECISION #{run.Id} SCRIPT RESULT rule={d.Rule} (bag sort after the grave) area=move");
            try { AIBody.StartSkill(server, player, new BagTidySkill(AIGoals.GoalRevision), now); }
            catch (Exception e) { AIPlayerSpikeMod.LogError("move rules: bag sort start failed", e); run.TidyDoneRev = AIGoals.GoalRevision; AIGoals.CheckSoon(); }
            return;
        }
        if (c == null)
        {
            // nothing to pick and nothing running: stand until the next look (the wait setting), then look again
            _retryAt = now + Settings().waitSeconds; _needCall = true; _needReason = "이동탐험 스크립트: 고를 것이 없어 다시 살핌";
            if (run.IdleSince < 0f) run.IdleSince = now;
            return;
        }
        run.ApplyPick(server, player, now, c, row, d.Rule);
    }
}

// 이동탐험 커밋 5 (사용자 결정 2026-11-14 바꿈 2): after a grave's recovery the bag is sorted once (the game's sort, the bag tree's
// own sort_bag move: AIInventoryBulk) and what the sort took out of the hotbar is put back. The hotbar's items (weapon, pick,
// food … held and used) are read first; the sort skips the hotbar 0~9 in its order, but merging may move a hotbar stack into a
// bag stack — those go back by the bag menu's own carried moves (AIInventory.MenuMoves "move": into an empty slot / onto the
// same stack, or the whole slots exchanged). The plan is MoveTidyRules.Restore (Core). Nothing to sort (fewer than 2 items
// outside the hotbar: the existing condition): done at once without a request.
public sealed class BagTidySkill : AISkill
{
    private readonly List<BagSlot> _before = new List<BagSlot>();
    private int _hotFrom, _hotTo, _i, _back; private bool _sorted;
    private List<TidyMove> _plan; private InventorySkill _sub; private string _nothing = "", _sortEnd = "";
    private readonly List<string> _skipped = new List<string>();
    public BagTidySkill(int goalRev) { Name = "무덤 뒤 가방 정렬"; Key = MoveRunState.TidyKeyHead + goalRev; }

    private static List<BagSlot> ReadSlots(World w, Entity p, IEnumerable<int> slots)
    {
        var l = new List<BagSlot>();
        foreach (int i in slots) if (AIInventory.Read(w, p, i, out var x)) l.Add(new BagSlot(i, (int)x.objectID, x.variation, AIInventory.Quantity(x)));
        return l;
    }

    public override bool Start(World server, Entity player, float now)
    {
        _hotFrom = AIInventory.MainStart(server, player); _hotTo = Math.Min(10, AIInventory.MainEnd(server, player));   // the hotbar (AIInventory.HotbarTargets)
        var hot = new List<int>(); for (int i = _hotFrom; i < _hotTo; i++) hot.Add(i);
        _before.AddRange(ReadSlots(server, player, hot));
        Facts.Add("hotbar before: " + string.Join(" ", _before.FindAll(b => b.Id != 0).ConvertAll(b => $"{b.Slot}:{(ObjectID)b.Id}x{b.Amount}")));
        var sort = AIInventoryBulk.Moves(server, player, "bag", Entity.Null).Find(m => m.mode == "sort_bag");
        if (sort == null) { _nothing = AIInventoryBulk.Stale(server, player, new AIInventoryMove { mode = "sort_bag", fromEntity = player, toEntity = player }) ?? "정렬 선택지 없음"; return true; }
        _sub = new InventorySkill(sort);
        if (!_sub.Start(server, player, now)) { AIPlanner.RecordFailure(Name, _sub.Key, _sub.Reason, AIBrain.Goal.IsReal ? AIBrain.Goal.Text : "", now); _nothing = _sub.Reason; _sub = null; }
        return true;
    }

    public override BodyInput Tick(World server, Entity player, float now)
    {
        if (!_sorted)
        {
            if (_sub == null) return Finish(SkillStatus.Done, "가방 정렬 안 함: " + _nothing);
            var input = _sub.Tick(server, player, now);
            if (_sub.Status == SkillStatus.Running) return input;
            if (_sub.Status == SkillStatus.Failed) AIPlanner.RecordFailure(Name, _sub.Key, _sub.Reason, AIBrain.Goal.IsReal ? AIBrain.Goal.Text : "", now);
            _sortEnd = $"{_sub.Status}: {_sub.Reason}"; Facts.AddRange(_sub.Facts); _sub.Cleanup(server); _sub = null; _sorted = true;
            _plan = MoveTidyRules.Restore(_before, ReadSlots(server, player, AIInventory.CarriedSlots(server, player)), _hotFrom, _hotTo);
            AIPlayerSpikeMod.Log($"SKILL {Name}: sort {_sortEnd}; hotbar back {_plan.Count} [{string.Join(", ", _plan.ConvertAll(m => m.ToString()))}]");
        }
        if (_sub != null)
        {
            var input = _sub.Tick(server, player, now);
            if (_sub.Status == SkillStatus.Running) return input;
            var s = _sub; _sub = null; s.Cleanup(server);
            if (s.Status == SkillStatus.Failed) AIPlanner.RecordFailure(Name, s.Key, $"{_plan[_i - 1]} {s.Reason}", AIBrain.Goal.IsReal ? AIBrain.Goal.Text : "", now);
            if (s.Status == SkillStatus.Done) _back++; else _skipped.Add($"{_plan[_i - 1]} {s.Reason}");
            return BodyInput.Idle;
        }
        while (_i < _plan.Count)
        {
            var m = _plan[_i++];
            var move = AIInventory.MenuMoves(server, player, player, m.From, "move", Entity.Null, Entity.Null, "", m.Swap ? 1 : m.Count).Find(x => x.to == m.To && x.swap == m.Swap);
            if (move == null) { AIPlanner.RecordFailure(Name, $"bagtidy:{m}", $"{m} 옮기기 선택지 없음", AIBrain.Goal.IsReal ? AIBrain.Goal.Text : "", now); _skipped.Add($"{m} 옮기기 선택지 없음"); continue; }
            _sub = new InventorySkill(move);
            if (!_sub.Start(server, player, now)) { AIPlanner.RecordFailure(Name, $"bagtidy:{m}", $"{m} {_sub.Reason}", AIBrain.Goal.IsReal ? AIBrain.Goal.Text : "", now); _skipped.Add($"{m} {_sub.Reason}"); _sub = null; continue; }
            return BodyInput.Idle;
        }
        return Finish(SkillStatus.Done, $"가방 정렬 {_sortEnd}; 핫바에서 빠진 {_plan.Count}칸 가운데 {_back}칸 되돌림{(_skipped.Count > 0 ? " (못 한 것: " + string.Join("; ", _skipped) + ")" : "")}");
    }

    public override void Cleanup(World server) { if (_sub != null) { _sub.Cleanup(server); _sub = null; } }
}
