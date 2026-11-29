// AIBrain — 기지 반경 안 놓인 벽 수 (basewall-20261114; the count is Core/AIBaseWalls.cs). Reads a planned way's walls
// (TunnelPlan.walls, made by AITunnel when the plan was made — no tile is read again here) against the world's bases
// (AIBase.WorldBases: the main base, the core (0,0) when the host set none, the outposts) within AIBase.StandRadius — 기지범위-판정-통일
// (2026-11-26): the main base by its judged range (inside, edge, moat) when it has one (AIBaseWalls.InAny → AIShareBases.InBaseAt).
// '놓인 벽' (a wall someone placed), only for a wall within a base's radius:
//   (1) its wall item is one someone can make (AIObjects.Craftable — the rule of AIDetonate.BuiltWall "지은 벽", less the
//       snow block and the two natural explosive walls (검수 M1, AIBaseWalls.NaturalMadeWalls):
//       natural walls — dirt, stone, clay, ore, explosive — are made by no recipe); the catalog is built once per world,
//       on the first wall within a base's radius
//   (2) this character remembers placing a wall there (AIEdge.RememberedWall: the edge memory of walls it placed)
// The game's tiles carry no 'placed' mark: a dirt / stone / clay block placed by hand is the same Dirt:wall / Stone:wall
// tile as a natural one. 개정 1 (사용자 결정 2026-11-14): so also
//   (3) a wall on the edge of any member's base edge plan (AIEdge.BasePlans: inside · gaps · door · placed walls; on a gap /
//       the door / a placed wall, inside, or next to an inside tile) — whatever its material, within the radius or not.
//       Counted apart as Plan (GatherWayFact.BasePlanWalls, the record's bwallPlan).
// A dirt wall placed by the host where no member has an edge plan still counts in Any only (record), not in Placed.
// Callers: StepRememberedWay (the craft side's K3 read → GatherWayFact.BaseWalls) and GatherBaseWallFill (the gather
// script's dig rows, from the hand rules' wiring only → GatherRow.BaseWalls, the SCRIPT-HAND record). 기지벽손 (2026-11-15): the hand
// rules' Q1 line bw reads GatherRow.BaseWalls (a target whose way breaks base walls is left out; gatherhand.on or a K3 step only).
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

public static partial class AIBrain
{
    // the world's bases' tiles (one read per call site: a list of a few)
    internal static List<(int x, int y)> BaseWallBases()
    {
        var l = new List<(int x, int y)>();
        foreach (var b in AIBase.WorldBases()) l.Add((b.x, b.y));
        return l;
    }

    internal static BaseWallCount BaseWallsOf(World server, Entity player, TunnelPlan plan, List<(int x, int y)> bases, List<BasePlanMap> plans = null, Func<(int x, int y), bool> isWall = null)
    {
        if (plan == null || plan.walls.Count == 0) return default;
        HashSet<ObjectID> craftable = null;
        try
        {
            return AIBaseWalls.Count(AIBaseWalls.WallsToBreak(plan.walls, w => plan.breaks.ContainsKey(w.p)), w => (w.p.x, w.p.y), w =>
            {
                bool mine = AIEdge.RememberedWall(w.p);
                if (!mine && craftable == null) { try { craftable = AIObjects.Craftable(server, player); } catch { craftable = new HashSet<ObjectID>(); } }
                return AIBaseWalls.WhyPlaced(mine, !mine && w.obj != ObjectID.None && craftable.Contains(w.obj), () => w.obj.ToString());   // 검수 M1: not the snow / natural explosive walls
            }, bases, AIBase.StandRadius, PlanWallsOf(server, player, plan, plans ?? AIEdge.BasePlans(), isWall));   // 개정 1: every member's edge plan (AIEdge.BasePlan.cs); 고침 5b: and its base wall band (5c: only with isWall — the caller's switch)
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("base walls: count failed (0 given)", e); return default; }   // a fact only: the read it rides on goes on
    }

    // 개정 2 (review-2 N1): the walls of the way that cross a member's edge (BasePlanMap.CrossingWalls) — the way in order from
    // the body's tile (the plan's path starts after it), each tile an obstacle or not (plan.walls: walls, roots, objects)
    // 고침 5b (review-g1-5 중3 · 중2, HEAD 결정 '이 칸을 깨는 후보' = the whole way): plus every wall of the way on a base wall band
    // (Core BasePlanMap.PlanWalls with isWall; a root or an object is no tile wall) — so the visible rows (BaseCut), line bw of the
    // remembered ones and the craft side's K3 read of a remembered way (GatherWayFact.BaseWalls) all leave out a way that breaks one;
    // counted in Plan (bwallPlan). Trapped: the readers lift it as before (HandBaseOut, line bw not read)
    private static HashSet<(int x, int y)> PlanWallsOf(World server, Entity player, TunnelPlan plan, List<BasePlanMap> plans, Func<(int x, int y), bool> isWall)
    {
        if (plans == null || plans.Count == 0) return null;
        var start = AIEdge.StandTile(server, AIBody.Pos(server, player));   // 개정 3 (review-3 G2): the tile PlanC plans from (AIBrain.Preparation.cs), not the body's raw tile
        var obstacle = new HashSet<int2>(); foreach (var w in plan.walls) obstacle.Add(w.p);
        var path = new List<(int x, int y, bool wall)>(plan.path.Count);
        foreach (var t in plan.path) path.Add((t.x, t.y, obstacle.Contains(t)));
        return BasePlanMap.PlanWalls(plans, start.x, start.y, path, isWall);
    }

    // the gather script's dig rows: the way the build planned (the way round explosive walls when the dig is offered on it) —
    // the same plans the rows' Walk / Walls / Hits come from (AIBrain.GatherScript.cs, AIBrain.GatherHand.cs)
    // G-1 고침 3 (2026-11-16, 사용자 결정 '기지는 다 공용', '나갈 길이 벽뿐이면 파고 나감'; 기지범위 S6): also
    //   - GatherRow.BaseCell: a dig's target wall itself on any member's perimeter (1 / 0), a standing mine's / a gather group's
    //     cells on any member's perimeter (BasePlanMap.PerimeterCell: no pillar) — whose plan it is does not matter
    //   - GatherFacts.InBase / BaseTrapped / BaseWayOut: the body in a base (any member's plan) with no way out on foot (고침 4: a cell out of every base reached on foot, a door out, new ground) — the move side's own
    //     way-out reads (e634161b, AIBrain.Candidates.Explore.cs JudgeDigs: new ground on foot, a door the walk may pass out
    //     MoveStepRules.DoorOutOfOthersPlan, with no plan left out) and 고침 4 a cell out of every base reached on foot (BasePlanMap.WalkOut)
    // read by the hand rules (Core/AIGatherHand.cs HandBaseOut)
    private static void GatherBaseWallFill(World server, Entity player, Preparation prepared, List<AICandidate> cands, List<GatherRow> rows, GatherFacts f = null)
    {
        List<(int x, int y)> bases = null; List<BasePlanMap> plans = null; Func<(int x, int y), bool> isWall = null;   // 고침 5: one wall read (one band per plan) per fill
        void Load()
        {
            if (bases != null) return;
            bases = BaseWallBases(); plans = AIEdge.BasePlans(); isWall = BaseWallReader(server);
            if (f != null) try { GatherBaseTrapped(server, player, plans, f, isWall); } catch (Exception e) { AIPlayerSpikeMod.LogError("base walls: the way out on foot failed (not trapped)", e); }   // G-1 고침 3
        }
        for (int i = 0; i < cands.Count && i < rows.Count; i++)
        {
            var c = cands[i]; var t = c.kind == "expedition_resume" && c.resume != null ? c.resume : c;
            if (t.kind == "mine" || t.kind == "gather_group")   // G-1: a standing mine / group whose own cell is on a member's perimeter
            {
                Load();
                try { rows[i].BaseCell = BasePlanMap.PerimeterCount(t.kind == "mine" ? new List<(int x, int y)> { (t.tile.x, t.tile.y) } : BasePlanMap.GroupCells(t.resources), plans, isWall); }   // 고침 5: on any member's base wall band
                catch (Exception e) { AIPlayerSpikeMod.LogError("base walls: perimeter cells failed (not read)", e); }
                continue;
            }
            if (t.kind != "dig") continue;
            long k = ((long)t.tile.x << 32) ^ (uint)t.tile.y;
            TunnelPlan own = prepared.Context.Plans.TryGetValue(k, out var planned) ? planned.plan : null;
            TunnelPlan rnd = t.digAvoidExplosive && prepared.Context.Plans.TryGetValue(NoExplosiveKey(k), out var round) ? round.plan : null;
            var plan = AIBaseWalls.WayOf(own, rnd, t.digAvoidExplosive);
            if (plan == null) continue;
            Load();
            DigRowBase(server, player, plan, t.tile, bases, plans, rows[i], isWall);
        }
    }

    // one dig row's base wall facts from its way (the gather rows above; 제작K3-기지벽: the craft side's K3 for an ore in view, K3SeenRow)
    private static void DigRowBase(World server, Entity player, TunnelPlan plan, int2 tile, List<(int x, int y)> bases, List<BasePlanMap> plans, GatherRow row, Func<(int x, int y), bool> isWall)
    {
        var n = BaseWallsOf(server, player, plan, bases, plans, isWall);
        row.BaseWalls = n.Placed; row.BaseAnyWalls = n.Any; row.BasePlanWalls = n.Plan; row.BaseWallBy = n.By;
        // G-1 (investigate-g1-live.md 4절): the target wall itself on a perimeter (the crossing count reads a way that ends next
        // to the inside as a wall-face ore: a floor item on a single ring, on a double ring's inner ring)
        bool targetWall = false; foreach (var w in plan.walls) if (w.p.Equals(tile) && !plan.breaks.ContainsKey(w.p)) { targetWall = true; break; }
        try { row.BaseCell = targetWall ? Math.Min(1, BasePlanMap.PerimeterCount(new List<(int x, int y)> { (tile.x, tile.y) }, plans, isWall)) : 0; } catch (Exception e) { AIPlayerSpikeMod.LogError("base walls: perimeter cells failed (not read)", e); }
    }

    // 제작K3-기지벽 (2026-11-16, review-g1-3 D4): the craft side's K3 (AIPlanner.CraftK3.cs K3Collect) reads an ore in view as the gather
    // step it would put in reads that target — the way the build offers for it (PlanC; the way round an explosive wall when that is
    // offered: AIBrain.Candidates.cs, AvoidWayOk) and the same fill (DigRowBase → GatherRow.BaseWalls / BaseCell; Core K3Rule.PickSeen
    // leaves it out by GatherScriptState.BaseCut). No way planned: the row stays unread (-1), as before.
    // 검수 M1 (제작K3-기지벽-검수.md): a wall ore the body can stand next to (reach: the build's in-view walk flood, K3StandReach;
    // StandReachableIn — the build's own test) is the gather side's 'mine' row: only its own cell on a perimeter (BaseCell), no plan,
    // BaseWalls -1 (Core K3Rule.SeenRow)
    internal static GatherRow K3SeenRow(World server, Entity player, int2 tile, HashSet<int2> reach, List<(int x, int y)> bases, List<BasePlanMap> plans, Func<(int x, int y), bool> isWall)
        => K3Rule.SeenRow(reach != null && StandReachableIn(reach, tile),
            () => BasePlanMap.PerimeterCount(new List<(int x, int y)> { (tile.x, tile.y) }, plans, isWall),
            row =>
            {
                var plan = PlanC(server, player, tile, out _);
                if (plan == null) return;
                if (AIWallRisk.RouteText(plan, false, p => p.alt, p => p.RiskText(server)) != "")
                {
                    var round = PlanC(server, player, tile, out _, false, false, true);
                    if (round != null && AIDetonateRules.AvoidWayOk(round.path.Count, plan.path.Count)) plan = round;
                }
                DigRowBase(server, player, plan, tile, bases, plans, row, isWall);
            });

    // 검수 M1: the in-view walk flood the gather build makes (AIBrain.Candidates.cs: AITileReader, the stand tile, the objects in view,
    // ReachableInView, called as it is) — the build's walk lengths (_reachDist, which the flood writes) put back after it
    internal static HashSet<int2> K3StandReach(World server, Entity player, AIObservation o)
    {
        var keep = new Dictionary<int2, int>(_reachDist);
        try { return ReachableInView(new AITileReader(server), o, AIEdge.StandTile(server, o.pos), AIObjects.BlockedInView(server, player, out _)); }
        finally { _reachDist.Clear(); foreach (var kv in keep) _reachDist[kv.Key] = kv.Value; }
    }

    // a wall tile the body can stand next to (a 4-way neighbour in the in-view walk flood): the gather build's 'mine' (else a dig) —
    // the build's StandReachable (AIBrain.Candidates.cs) and K3SeenRow both
    internal static bool StandReachableIn(HashSet<int2> reach, int2 w)
        => reach.Contains(w + new int2(1, 0)) || reach.Contains(w + new int2(-1, 0)) || reach.Contains(w + new int2(0, 1)) || reach.Contains(w + new int2(0, -1));

    // 고침 5 (investigate-gm-drop.md): whether a tile is a wall now, for the base wall band (Core BasePlanMap.BaseWallCell /
    // InAnyBaseWall). A new delegate each call: the band is made once per plan map and delegate (a look, a walk start each make one;
    // the maps are shared, so another caller between makes the next ask flood again — BasePlanMap.BaseWallCell's cache note)
    internal static Func<(int x, int y), bool> BaseWallReader(World server)
    {
        var tr = new AITileReader(server);
        return c => tr.HasWall(new int2(c.x, c.y), out _, out _, out _);
    }

    // 이동기지벽 (2026-11-17): the base walls a way the move rules plan or check may not break — the same judgment as the walk's closer
    // below (every member's plan, own too: BasePlanMap.WalkCloser; trapped as GatherBaseTrapped reads it — or 검수 1 중3 held by
    // repeated base wall stops, MoveBaseStopHeld: null, nothing refused). For the planned ways that are not walks: the way round
    // someone else's walls (MoveRoundCloser), the rows' and the gather dig ways' closed search (MoveClosedAt), the blind dig's check
    // (MoveScriptBlindNo), the edge way row (MoveDetourOff). Read once per frame and character
    // 검수 1 하3: one wall reader per character and frame (MoveWallReader) — the verdict, this and a move walk's start share it, so
    // the band (cached per plan map and reader) is flooded once a frame, not once per caller
    private static string MbWho => AIAgent.Cur?.Id ?? "";
    private static int _mbFrame = -1; private static string _mbWho = ""; private static Func<(int x, int y), bool> _mbBand;
    private static int _mrFrame = -1; private static string _mrWho = ""; private static Func<(int x, int y), bool> _mrReader;
    internal static Func<(int x, int y), bool> MoveWallReader(World server)
    {
        int fr = UnityEngine.Time.frameCount; string who = MbWho;
        if (fr != _mrFrame || who != _mrWho || _mrReader == null) { _mrFrame = fr; _mrWho = who; _mrReader = BaseWallReader(server); }
        return _mrReader;
    }
    internal static Func<(int x, int y), bool> MoveBaseBand(World server, Entity player)
    {
        int fr = UnityEngine.Time.frameCount; string who = MbWho;
        if (fr == _mbFrame && who == _mbWho) return _mbBand;
        _mbFrame = fr; _mbWho = who; _mbBand = null;
        try
        {
            var plans = AIEdge.BasePlans();
            if (plans.Count == 0) return null;
            var isWall = MoveWallReader(server); var f = new GatherFacts();
            GatherBaseTrapped(server, player, plans, f, isWall);
            bool held = _gsRuns.TryGetValue(MbWho, out var gr) && gr.St != null && gr.St.DigOutHeld;   // 검수 2 중B: the gather side's held dig-out, as the walk reads it
            bool trapped = f.InBase && (BasePlanMap.Trapped(f.BaseWayOut ?? "", held) || MoveBaseStopHeldFor(server, player, f));
            _mbBand = BasePlanMap.WalkCloser(plans, isWall, trapped);
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("base walls: the move rules' base walls failed (none refused)", e); }
        return _mbBand;
    }
    // 검수 1 하4 (the map verdict's view read, AIBrain.Candidates.Explore.cs JudgeDigs): forced when the body stands more than 2 tiles
    // (Chebyshev) from where this character's last verdict stood — a teleport or a respawn inside the view clock's 0.5 s
    private static readonly Dictionary<string, int2> _judgeViewAt = new Dictionary<string, int2>(StringComparer.Ordinal);
    internal static bool JudgeViewMoved(int2 me)
    {
        string who = MbWho; bool moved = !_judgeViewAt.TryGetValue(who, out var last) || math.cmax(math.abs(last - me)) > 2;
        _judgeViewAt[who] = me;
        return moved;
    }
    // 검수 1 하2: the edge way row (AIPlaceGoal.DetourOption, "둘레를 파서 가는 짧은 길") is not offered while the move rules walk and
    // the base walls are closed (not trapped) — its walk would keep the band closed and go round, not the short way it said
    // 이동기지벽 검수 4 (review-4.md): whether a walk started now keeps the bands closed (the base hook's gate — any walk the gather script
    // does not own, not a test hold) and the first band cell a planned way breaks (null: none, or the walk would not close, or trapped).
    // Read by the map verdict's band filter and the fight's dig toward an enemy, so no choice is offered that its walk refuses at Start
    internal static bool WalkBandOn => BasePlanMap.AnyWalkCloseOn(MoveRulesWalk, GatherScriptInCharge, AITestControl.Held);
    internal static string WalkBandAt(World server, Entity player, TunnelPlan plan)
    {
        if (plan == null || !WalkBandOn) return null;
        var band = MoveBaseBand(server, player);
        if (band != null) foreach (var w in plan.walls) if (!plan.breaks.ContainsKey(w.p) && band((w.p.x, w.p.y))) return $"({w.p.x},{w.p.y})";
        return null;
    }
    // 이동기지벽 MineSkill (HEAD 결정 2026-11-17): a mine choice's target cell on a base wall band (MoveBaseBand: every plan, own too; null
    // when trapped) is not mined standing — the same gate as the walk's closer (WalkBandOn), and
    // not while the gather script is in charge (its rows leave such a cell out at the pick: GatherRow.BaseCell, Core BaseCut)
    private static readonly bool _mbMineHook = MoveMineHook();
    private static bool MoveMineHook() { MineSkill.BandRefuseFor = MoveMineRefuse; return true; }
    private static string MoveMineRefuse(World server, Entity player, int2 t)
    {
        if (GatherScriptInCharge || !WalkBandOn) return null;
        try { var band = MoveBaseBand(server, player); return band != null && band((t.x, t.y)) ? $"기지 벽 띠라 서서 캐지 않음 ({t.x},{t.y})" : null; }
        catch (Exception e) { AIPlayerSpikeMod.LogError("base walls: the mine's base wall check failed (not refused)", e); return null; }
    }
    // 이동기지벽 검수 6 중1: the mine rows of a build (the visible walls one can stand by) leave out a base wall band cell while the walk gate
    // is on and the gather script does not own the step (its rows are filtered at its pick) — before the assembly, so the gather groups
    // made from the candidates (AIGathering.AddCandidates) leave it out too. Trapped: no band (MoveBaseBand null), nothing left out.
    // 검수 7 (review-7.md 추가 확인): both lists that carry "mine" rows — lMine (the goal's walls) and lOther (the other walls, the fill rows
    // with no goal or a wall not wanted) — one left-out line counting both
    internal static void MineBandOut(World server, Entity player, List<AICandidate> mines, List<AICandidate> others, List<string> blocks)
    {
        if ((mines == null || mines.Count == 0) && (others == null || others.Count == 0) || GatherScriptInCharge || !WalkBandOn) return;
        Func<(int x, int y), bool> band = null;
        try { band = MoveBaseBand(server, player); } catch (Exception e) { AIPlayerSpikeMod.LogError("base walls: the mine rows' base walls failed (none left out)", e); }
        if (band == null) return;
        int n = 0; string first = "";
        bool Out(AICandidate c) { if (c == null || c.kind != "mine" || !band((c.tile.x, c.tile.y))) return false; if (n++ == 0) first = $"({c.tile.x},{c.tile.y})"; return true; }
        mines?.RemoveAll(Out); others?.RemoveAll(Out);
        if (n > 0) blocks?.Add($"기지 벽 띠라 캐지 않음 {first}{(n > 1 ? $" 외 {n - 1}칸" : "")}");
    }
    // 이동기지벽 검수 8 (review-8.md 실기 조사 gm2c): the dig rows the model may pick — next to an enclosed breakable (lDig), a visible ore
    // behind walls, a remembered ore (lRemember), an item behind walls (lItem) — leave out a way that breaks a base wall band cell: its
    // walk would stop at Start (the base hook). The way read is the one this build already planned for the row (BuildContext.Plans; the
    // way round explosive walls when the row walks it) — no new search: a row with no plan in this build is kept. The same early returns
    // as MineBandOut (the gather script in charge, !WalkBandOn, trapped): the rows as before there. Not: the map verdict's digs (filtered
    // by the band themselves), the blind digs (checked), the edge way rows (MoveDetourOff)
    internal static void DigBandOut(World server, Entity player, List<string> blocks, params List<AICandidate>[] lists)
    {
        if (lists == null || GatherScriptInCharge || !WalkBandOn || _building == null) return;
        // 기지벽 파고메우기 커밋 4 (scope.md 3-2 B1): with digfill on no row is left out — the walk digs the band and fills it when the closed way is
        // none or long (TunnelSkill, Core DigFillRules.Decide); the row says so (a fact, pol.explore-dig-by-model). digfill.off: left out as before
        int fillBlocks = -1;
        if (DigFillRules.On) { try { foreach (var b in AIEdge.WallBlocks(server, player)) fillBlocks = Math.Max(0, fillBlocks) + b.n; } catch { } fillBlocks = Math.Max(0, fillBlocks); }
        Func<(int x, int y), bool> band = null;
        try { band = MoveBaseBand(server, player); } catch (Exception e) { AIPlayerSpikeMod.LogError("base walls: the dig rows' base walls failed (none left out)", e); }
        if (band == null) return;
        int n = 0; string first = "";
        bool Out(AICandidate c)
        {
            if (c == null || c.kind != "dig" || c.exploreDig != 0 || c.digBlind || c.digDetour) return false;
            long k = ((long)c.tile.x << 32) ^ (uint)c.tile.y;
            TunnelPlan plan = null;
            if (c.digAvoidExplosive && _building.Plans.TryGetValue(NoExplosiveKey(k), out var r) && r.plan != null) plan = r.plan;
            else if (_building.Plans.TryGetValue(k, out var p)) plan = p.plan;
            if (plan == null) return false;
            int bw = 0; string at = "";
            foreach (var w in plan.walls)
                if (!plan.breaks.ContainsKey(w.p) && band((w.p.x, w.p.y))) { if (bw++ == 0) at = $"({w.p.x},{w.p.y})"; }
            // 검수 2 범위 밖 2 (관리 결정: 띠 광석 캔 뒤 메우기는 커밋 6 묶음): a row whose target cell itself is a band ore stays out, as 3dfeb954
            var kind = DigFillRules.DigRowOf(DigFillRules.On, bw, c.digWall, band((c.tile.x, c.tile.y)), () => { try { return new AITileReader(server).HasWall(c.tile, out _, out bool ore, out _) && ore; } catch { return false; } });
            if (kind == DigFillRules.BandRow.Keep) return false;
            if (kind == DigFillRules.BandRow.Fact) { c.desc += DigFillRules.RowFact(bw, at, fillBlocks); return false; }
            if (n++ == 0) first = at != "" ? at : $"({c.tile.x},{c.tile.y})";
            return true;
        }
        foreach (var l in lists) l?.RemoveAll(Out);
        if (n > 0) blocks?.Add($"기지 벽 너머라 파지 않음 {first}{(n > 1 ? $" 외 {n - 1}개" : "")}");
    }
    // 이동기지벽 검수 6 (하): every plan's band (own too, not trapped-dependent) for the base keeping's repair material — material never
    // comes from a base wall
    internal static Func<(int x, int y), bool> AnyBandNow(World server)
    {
        try { return BasePlanMap.WalkCloser(AIEdge.BasePlans(), MoveWallReader(server), false); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("base walls: the band for repair material failed (none left out)", e); return null; }
    }
    internal static bool MoveDetourOff(World server, Entity player) => WalkBandOn && MoveBaseBand(server, player) != null;   // 하5: whenever the walk would keep the bands closed (검수 2 중3: as 3dfeb954 with digfill on too — the walk's dig and fill (20 tiles) takes that way)   // 하5: whenever the walk would keep the bands closed

    // 검수 1 중3: repeated base wall stops (Core BaseStopEscalation) — a move walk's start notes its way-out read (by the walk's key),
    // its end (MoveScriptEnded) counts; out of every base: cleared. Held: "wallout" counts as trapped in the next judgments
    // 검수 2 중A (review-2.md): only a walk that tried to get out counts (the body within a base's reach at its start, its target out of
    // every base's reach); any other end of a move walk starts the count over; at the count a check first — one plan to the last
    // target with every band closed (AITunnel): a way — not held; none — held for BaseStopEscalation.Seconds
    private static readonly BaseStopEscalation _mbEsc = new BaseStopEscalation();
    private static readonly Dictionary<string, (string key, string way, bool getOut, int2 target)> _mbWalkOut = new Dictionary<string, (string key, string way, bool getOut, int2 target)>(StringComparer.Ordinal);
    private static readonly Dictionary<string, int2> _mbEscTarget = new Dictionary<string, int2>(StringComparer.Ordinal);
    internal static bool MoveBaseStopHeld(World server, Entity player, string wayOut)
    {
        if (wayOut != "wallout") return false;
        string who = MbWho; float now = UnityEngine.Time.realtimeSinceStartup;
        if (_mbEsc.NeedsCheck(who, now)) MoveBaseStopCheck(server, player, who, now);
        return _mbEsc.Held(who, now);
    }
    private static void MoveBaseStopCheck(World server, Entity player, string who, float now)
    {
        bool way = true; int2 t = default;
        try
        {
            if (_mbEscTarget.TryGetValue(who, out t))
            {
                // 모드성능 S5 (설계 5-1): the check's plan on the path worker; until it is there nothing is decided (not held: the state
                // before the check), asked again on the next call (NeedsCheck holds until Out / Confirm)
                var tk = AIBodyPlans.Named("basestop");
                if (tk != null && (!math.all(tk.Target == t) || tk.Changed)) { AIBodyPlans.Cancel(tk); tk = null; }
                if (tk == null)
                {
                    var band = BasePlanMap.WalkCloser(AIEdge.BasePlans(), MoveWallReader(server), false);
                    Func<int2, ObjectID, bool> close = band == null ? null : (Func<int2, ObjectID, bool>)((p, o) => band((p.x, p.y)));
                    var bp = AIBody.Pos(server, player);
                    using (AIFrameProf.S("move.basestop.check")) tk = AIBodyPlans.Begin("move.basestop", AITunnel.BeginBodyPlan(server, player, bp, t, -1, false, false, false, false, close), AIEdge.StandTile(server, bp), t);
                    AIBodyPlans.SetNamed("basestop", tk);
                }
                if (!tk.Done) return;
                AIBodyPlans.SetNamed("basestop", null);
                if (tk.Changed) return;
                way = tk.Result != null;   // (모드성능 S4: a far target's first leg is a way out of the base too: the window is wider than a base)
            }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("base walls: the base wall stop check failed (not held)", e); way = true; }
        if (way) { _mbEsc.Out(who); AIPlayerSpikeMod.Log($"SKILL 파들어가기: base wall stops in a row, but a way to ({t.x},{t.y}) with every base wall closed is planned — not held trapped"); }
        else { _mbEsc.Confirm(who, now); AIPlayerSpikeMod.Log($"SKILL 파들어가기: base wall stops in a row and no way to ({t.x},{t.y}) with the base walls closed — held trapped for {BaseStopEscalation.Seconds:F0}s (the wall past the band may not break)"); }
    }
    private static bool MoveBaseStopHeldFor(World server, Entity player, GatherFacts f)
    {
        if (!f.InBase) { _mbEsc.Out(MbWho); return false; }
        return MoveBaseStopHeld(server, player, f.BaseWayOut);
    }
    internal static void MoveBaseStopEnd(AISkill s, int status)
    {
        string who = MbWho;
        if (s == null || string.IsNullOrEmpty(s.Key) || !_mbWalkOut.TryGetValue(who, out var w) || w.key != s.Key) { _mbEsc.Out(who); return; }   // 검수 2 중A: another end — starts over
        _mbWalkOut.Remove(who);
        bool stop = status == 1 && MoveRunState.BaseStopEnd(s.Reason);
        if (_mbEsc.End(who, stop, w.way, UnityEngine.Time.realtimeSinceStartup, w.getOut))
        {
            _mbEscTarget[who] = w.target;
            AIPlayerSpikeMod.Log($"SKILL 파들어가기: {s.Key} base wall stop {BaseStopEscalation.After} times in a row getting out with the way out read as wallout — a way with the base walls closed is checked next");
        }
    }

    // 검수 1 하1: a dig the move side offered trapped walks with this character's own base edge open too (TunnelSkill.TrappedEdgeFor:
    // its planner opens the edge, no edge stop) — whose wall it is does not matter when the only way out is through it
    private static readonly bool _mbEdgeHook = MoveTrappedEdgeHook();
    private static bool MoveTrappedEdgeHook() { TunnelSkill.TrappedEdgeFor = MoveTrappedEdge; return true; }
    private static bool MoveTrappedEdge(World server, Entity player, TunnelSkill sk)
        => sk != null && !sk.UserCommand && AIEdge.PlanActive && MoveRulesWalk && _mcTrapped.Open(MbWho, sk.Key, UnityEngine.Time.realtimeSinceStartup);

    // 고침 5 B (investigate-gm-drop.md #2, HEAD 결정 11-16): the dig skill plans its walk again at its start (TunnelSkill.Start) — the
    // gather base filter read only the row's way. While the gather rules filter base walls (the script decides, its hand rules on or a
    // K3 step — the fill's own scope, AIBrain.GatherScript.cs), every walk started keeps the base wall cells
    // of every member's plan closed (Core BasePlanMap.WalkCloser): the way round them, or none — the walk fails with
    // BasePlanMap.BaseClosedStop, the script leaves that target out at once (HardFail) and the look runs again. Trapped in a base
    // (GatherBaseTrapped — 고침 5b: within the band's reach, InAnyReach — or a trapped dig-out held: GatherScriptState.DigOutHeld):
    // nothing closed, it digs out. With gatherhand.off at a step the craft side did not put in and
    // 고침 5b a user's /ai dig (TunnelSkill.UserCommand): null — every walk as before (Core BasePlanMap.GatherWalkCloseOn). A chest errand
    // walk while the script decides is closed (its failure goes into the errand's end sentence). The move rules' closed walls
    // (CloseWallFor) are kept beside it. The band is read at the walk's start; a later plan of the walk may read it again (the
    // map's cache, BasePlanMap.BaseWallCell). 고침 5b (하2): a failed read closes nothing (one error line)
    // 이동기지벽 A (2026-11-17, 사용자 결정 '기지는 다 공통 — 내 벽·네 벽 없음', '나갈 길이 벽뿐이면 파고 나감'; investigate-4d.md: the
    // dig skill planned the move rules' real way with only the walls someone else made closed and dug a dirt base ring): the same
    // closer for every walk started while the move rules walk (AIBrain.MoveRulesWalk — explore, goto, home, the grave, and the gather
    // walks they walk for with movecommon.on; Core BasePlanMap.MoveWalkCloseOn: not a user's /ai dig). One source: this hook is the
    // only one that closes base walls in a walk (the move rules' CloseWallFor keeps only the walls someone else made, MoveOthersWall) —
    // a walk both rules own asks once, counts its base hits once (TunnelSkill._baseHits) and fails with the one stop sentence. Trapped
    // as the gather side reads it (GatherBaseTrapped: the way out with the band) — and for a move walk also a dig the map verdict or
    // the watch offered trapped (MoveCommonTrappedMark → _mcTrapped, the move side's held), or 검수 1 중3 repeated base wall stops.
    // 검수 1 중1: a trapped move walk is open only until the body stands out of every base's reach — then every band is closed again
    // for the rest of the walk (Core BasePlanMap.TrappedWalkCloser). A gather walk (not the move rules') as before: nothing closed
    private static readonly bool _gbCloseHook = GatherBaseCloseHook();
    private static bool GatherBaseCloseHook() { TunnelSkill.BaseCloseFor = GatherBaseCloseWall; return true; }
    private static Func<int2, ObjectID, bool> GatherBaseCloseWall(World server, Entity player, TunnelSkill sk)
    {
        DigFillSwitchRead();   // 기지벽 파고메우기 검수 1 중4
        bool move = BasePlanMap.MoveWalkCloseOn(WalkBandOn, sk != null && sk.UserCommand);   // 이동기지벽 A;
        if (sk != null) sk.FillOn = DigFillRules.WalkFillOn(DigFillRules.On, GatherScriptInCharge, DigFillRules.GatherWalksOn, move);   // 기지벽 파고메우기 커밋 5: also with no base plan (someone else's walls are fill cells too) 하5: any walk the gather script does not own (a fight, movescript off), not a test hold
        if (!move && !BasePlanMap.GatherWalkCloseOn(GatherScriptInCharge, true, sk != null && sk.UserCommand)) return null;
        Func<int2, ObjectID, bool> close = null;
        if (AITestSwitches.GatherHand || Goal.fromAbove) close = GatherBaseCloser(server, player, sk, move);   // the fill's scope (AIBrain.GatherScript.cs GatherHandFill)
        else if (move) close = GatherBaseCloser(server, player, sk, true);   // 이동기지벽: or the move rules walk
        return close;
    }
    private static Func<int2, ObjectID, bool> GatherBaseCloser(World server, Entity player, TunnelSkill sk, bool move = false)
    {
        try
        {
            var plans = AIEdge.BasePlans();
            if (plans.Count == 0) return null;
            var f = new GatherFacts();
            var isWall = move ? MoveWallReader(server) : BaseWallReader(server);   // 고침 5d (review-g1-5c 하3): one wall read, one band per plan, for the way out and the closer (검수 1 하3: a move walk shares the frame's)
            GatherBaseTrapped(server, player, plans, f, isWall);
            bool held = _gsRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var r) && r.St != null && r.St.DigOutHeld;
            bool moveTrapped = move && sk != null && _mcTrapped.Open(MbWho, sk.Key, UnityEngine.Time.realtimeSinceStartup);   // 이동기지벽: a dig the move side offered trapped
            bool escalated = move && MoveBaseStopHeldFor(server, player, f);   // 검수 1 중3
            bool trapped = moveTrapped || escalated || f.InBase && BasePlanMap.Trapped(f.BaseWayOut ?? "", held);
            if (move && sk != null) _mbWalkOut[MbWho] = (sk.Key, f.BaseWayOut ?? "", f.InBase && !BasePlanMap.InAnyReach(plans, sk.Target.x, sk.Target.y), sk.Target);   // 검수 2 중A: getting out
            Func<(int x, int y), bool> close;
            if (move && trapped)
            {
                // 검수 1 중1: open until out of every base's reach, then closed again (the body read at most once a frame)
                int bf = -1; (int x, int y)? bAt = null; string key = sk?.Key;
                close = BasePlanMap.TrappedWalkCloser(plans, isWall, () =>
                {
                    int fr = UnityEngine.Time.frameCount;
                    if (fr != bf) { bf = fr; try { var t = AIEdge.StandTile(server, AIBody.Pos(server, player)); bAt = (t.x, t.y); } catch { bAt = null; } }
                    return bAt;
                }, () => { AIPlayerSpikeMod.Log($"SKILL 파들어가기: {key} out of every base — base walls closed again for the rest of the walk (move walk)"); sk?.TrappedOut(); });   // 기지벽 파고메우기 검수 3 하2: the walk's usual rule from now
            }
            else close = BasePlanMap.WalkCloser(plans, isWall, trapped);
            // 기지벽 파고메우기 커밋 2 (scope.md 3-2 A1·A2): the walk may dig the band and fill it again (TunnelSkill PlanWay / TryFill) — a move
            // branch walk; a gather script's walk (the G5 branch) only with Core DigFillRules.GatherWalksOn (off: the gather conversation's)
            if (sk != null)
            {
                sk.FillBand = BasePlanMap.WalkCloser(plans, isWall, false); sk.FillPlans = plans; sk.FillTrapped = DigFillRules.HookTrapped(sk.FillOn, trapped);
            }
            string who = move && !GatherScriptInCharge ? "move walk" : "gather walk";
            AIPlayerSpikeMod.Log($"SKILL 파들어가기: {sk?.Key} base walls {(!trapped && close != null ? $"closed ({who})" : "open — trapped in a base, it digs out")} inbase={(f.InBase ? 1 : 0)} out={f.BaseWayOut} held={(held || moveTrapped ? 1 : 0)}{(escalated ? " escalated=1" : "")} plans={plans.Count}");
            if (close == null) return null;
            return (p, obj) => close((p.x, p.y));
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("base walls: the walk's closed base walls failed (none closed)", e); return null; }
    }

    // 기지벽 파고메우기 커밋 3 (scope.md 3-1 '걸음이 끊길 때'): the base wall cells this character dug and left open (Core DigFillDebt — a dig
    // walk cut by a fight, a goal change or a failure, or no block then; the outside entry DigFillDebt.AddFromOutside) are offered in every
    // build as "기지 벽 (x,y) 메우기" place rows (the existing PlaceSkill on the tile, after the base keeping's rows). A cell found a wall
    // again is dropped first (filled by a row, someone else or the base keeping). No wall block for a cell: no row — told upward once
    // (AIPlanner.AddEvent) and kept, so the row comes when a block is had
    internal static List<AICandidate> DigFillRows(World server, Entity player, List<string> blocks)
    {
        var res = new List<AICandidate>();
        DigFillSwitchRead();
        var d = DigFillDebt.Of(MbWho);
        if (d.Count == 0 || !DigFillRules.On) return res;   // 검수 1 중4: digfill.off — no row
        var tr = new AITileReader(server);
        int gone = d.Settle(c => tr.HasWall(new int2(c.x, c.y), out _, out _, out _));
        if (gone > 0) AIPlayerSpikeMod.Log($"SKILL 파들어가기: base wall debt — {gone} cell(s) a wall again, dropped; {d.Count} owed");
        var bag = new List<(int id, int n)>();
        foreach (var b in AIEdge.WallBlocks(server, player)) bag.Add(((int)b.id, b.n));
        var rows = d.Rows(bag, UnityEngine.Time.realtimeSinceStartup, out var noBlock, out var expired);
        foreach (var it in expired) DigFillDrop(it.X, it.Y, it.Obj, $"{DigFillRules.DebtSeconds:F0}초 안에 메우지 못함", true, it.Placed);   // 검수 1 중3
        foreach (var r in rows)
        {
            var id = (ObjectID)r.block; var t = new int2(r.it.X, r.it.Y);
            res.Add(new AICandidate
            {
                kind = "place", key = $"place:{id}@{t.x},{t.y}", itemId = id, tile = t, placeAt = true, progress = false, targetLabel = DigFillDebt.RowTag,   // the row tag (basefill): the gather rules tell the owed fill rows by it
                desc = DigFillDebt.RowDesc(t.x, t.y, id.ToString(), r.it.Why, r.it.Placed),
            });
        }
        foreach (var it in noBlock)
        {
            if (!it.Told) { it.Told = true; AIPlanner.AddEvent(DigFillDebt.NoBlockEvent(it.X, it.Y, it.Why, it.Placed)); AIPlayerSpikeMod.Log($"SKILL 파들어가기: {DigFillRules.Line("left-open", it.X, it.Y, ((ObjectID)it.Obj).ToString(), "debt: no wall block in the bag — told upward")}"); }
            blocks?.Add($"{DigFillRules.WallWord(it.Placed)} ({it.X},{it.Y}) 메우기: 메울 벽 블록이 없음");
        }
        return res;
    }

    // 검수 1 중4: AIPlayers/digfill.off — Core DigFillRules.On false (no walk fills, no debt row, the move side's filters as before). Read
    // here at most every 2 s from the walk hook and each build's debt rows. Log the first state and each change.
    private static float _dfReadAt = -1f; private static bool _dfLogged;
    internal static void DigFillSwitchRead()
    {
        float t = UnityEngine.Time.realtimeSinceStartup;
        if (_dfLogged && t < _dfReadAt) return;
        _dfReadAt = t + 2f;
        bool off = false;
        try { off = System.IO.File.Exists(System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, "AIPlayers", "digfill.off")); } catch { }
        if (!off != DigFillRules.On || !_dfLogged) { DigFillRules.On = !off; _dfLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE dig fill: {(!off ? "ON (a walk digs the base walls when the closed way is none or long and fills them again; AIPlayers/digfill.off turns it off)" : "OFF (digfill.off: base walls kept closed on every walk as before)")}"); }
    }
    // 검수 1 중3: a debt row's place ended failed (AIBrain.OnSkillEnded) — the tile cannot take it (PlaceSkill.TileFault: another object,
    // water, no stand) or the DigFillRules.DebtTries-th failure: dropped from the debt and told upward once. A cancelled place is not counted
    internal static void DigFillDebtEnded(AISkill s)
    {
        if (!(s is PlaceSkill ps) || s.Status != SkillStatus.Failed || string.IsNullOrEmpty(s.Key) || !s.Key.StartsWith("place:", StringComparison.Ordinal)) return;
        int at = s.Key.LastIndexOf('@'); if (at < 0) return;
        var xy = s.Key.Substring(at + 1).Replace(":out", "").Split(',');
        if (xy.Length != 2 || !int.TryParse(xy[0], out int x) || !int.TryParse(xy[1], out int y)) return;
        var d = DigFillDebt.Of(MbWho);
        if (!d.Has(x, y)) return;
        int obj = 0; bool placed = false; foreach (var it in d.Items) if (it.X == x && it.Y == y) { obj = it.Obj; placed = it.Placed; }
        if (d.Failed(x, y, ps.TileFault)) DigFillDrop(x, y, obj, ps.TileFault ? $"놓을 수 없음({s.Reason})" : $"{DigFillRules.DebtTries}번 놓지 못함({s.Reason})", false, placed);
    }
    private static void DigFillDrop(int x, int y, int obj, string why, bool remove = true, bool placed = false)
    {
        if (remove) DigFillDebt.Of(MbWho).Remove(x, y);
        AIPlanner.AddEvent(DigFillDebt.DropEvent(x, y, why, placed));
        AIPlayerSpikeMod.Log($"SKILL 파들어가기: {DigFillRules.Line("left-open", x, y, ((ObjectID)obj).ToString(), $"debt dropped: {why} — told upward")}");
    }

    // 제작K3-기지벽: trapped in a base with no way out on foot (GatherBaseTrapped, the gather side's own read; not held — no gather runs)
    internal static bool K3BaseTrapped(World server, Entity player, List<BasePlanMap> plans)
    {
        var f = new GatherFacts();
        GatherBaseTrapped(server, player, plans, f);
        return f.BaseTrapped;
    }

    // G-1 고침 3 · 4: the body in a base and its way out on foot (Core: BasePlanMap.WayOut). Every read is the move side's (called, not
    // changed): the look of the observed map from the cell it stands on (AITravel.Judge: WalkSteps, State, Walk.New) and the doors
    // near that the walk may pass (AIDoorFacts.InWindowLastByTile, AIEdge.PassDoorTile). 고침 4 (review-g1-3 D1): a cell out of every
    // base reached on foot is a way out, whatever the opening. The script holds a trapped dig-out (Core/AIGatherHand.cs HandBaseOut).
    // 고침 5b (review-g1-5 중1, HEAD 결정): 'out of a base' is out of every plan's band reach (BasePlanMap.InAnyReach / WalkOut) — a body
    // whose cells on foot all lie within 2 of a room (an open corner) is trapped and digs out, not closed in by the walk's base walls
    private static void GatherBaseTrapped(World server, Entity player, List<BasePlanMap> plans, GatherFacts f, Func<(int x, int y), bool> isWall = null)
    {
        var me = AIEdge.StandTile(server, AIBody.Pos(server, player));
        if (!BasePlanMap.InAnyReach(plans, me.x, me.y)) { f.InBase = false; f.BaseWayOut = ""; f.BaseTrapped = false; return; }   // 고침 5b (중1): within the band's reach is in the base
        var look = AITravel.Judge(AITravel.Cell(me));
        Func<(int x, int y), bool> reached = c => look.WalkSteps(new AITravelRules.Cell(c.x, c.y)) >= 0, open = c => look.State(new AITravelRules.Cell(c.x, c.y)) == 1;
        var doors = new List<(int x, int y)>();
        foreach (var dt in AIDoorFacts.InWindowLastByTile(server, me, AIExploreJudge.Radius).Keys) if (AIEdge.PassDoorTile(dt)) doors.Add((dt.x, dt.y));
        f.BaseWayOut = BasePlanMap.WayOut(plans, me.x, me.y, look.Walk.New, reached, open, doors, isWall ?? BaseWallReader(server));   // 고침 5c · 5d: out of every base's reach without breaking a base wall — "wallout", not trapped
        f.InBase = f.BaseWayOut != "";
        f.BaseTrapped = BasePlanMap.Trapped(f.BaseWayOut, false);
    }
}
