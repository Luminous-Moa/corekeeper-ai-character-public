using System.Collections.Generic;
using PugTilemap;
using Unity.Entities;
using Unity.Mathematics;

public static partial class AIBrain
{
    // 못 본 곳 파기 (사용자 결정 2026-11-15 "파고 들어가게 고치자", MoveRunParams.DigBlindMaxWalls): the build's one entry (AIBrain.Candidates.Explore.cs
    // BlindDigWhy / DigOutSteps blind) — wanted while the move rules are in charge of an exploration or of a dest step with no walk
    // to its destination (MoveScriptDestDigs), DigBlindMaxWalls > 0 (0: off, as before); the order of the remembered exploration
    // ends (MoveBlindRules.Order: toward the destination / the most not-seen ground); why a planned way is not offered (the limits,
    // the base's own edge, a wall someone else made — 사용자 결정 3)
    internal static bool MoveScriptBlindWanted(List<AICandidate> lCraft) => MoveScriptInCharge && MoveRunParams.For(AIAgent.Cur.Id).DigBlindMaxWalls > 0
        && (Goal.kind == GoalKind.Explore || MoveRunState.IsDest(Goal.kind) && MoveScriptDestDigs(lCraft));
    internal static MoveBlindRules.Queue MoveScriptBlindQueue(World server, Entity player, List<(int x, int y, int novelty, int cost)> ends, int2 me, List<(int x, int y, int r)> avoid)
    {
        bool hasDest = false; int2 dest = default; var P = MoveRunParams.For(AIAgent.Cur.Id);
        if (MoveRunState.IsDest(Goal.kind)) hasDest = MoveDest(server, player, out dest, out _);
        // 호스트문채집 검수 1 M2 (HEAD 결정 (가)): a dest step's ends past the rules' fence (the nearest + DriftTiles, or the body now) are left
        // out of both orders — no route plan for an end the rules would not pick; digging behind the body stays within the fence
        float fence = -1f;
        if (hasDest)
        {
            // 호스트문채집 검수 2 L1: the run of this step only (a step before's St kept its nearest: home reached at 0, the next home step
            // from 150 got a fence of 150, not the 166 its own first look makes) — none yet: from the body, as the rules' first look
            float bodyLine = math.distance((float2)me, (float2)dest);
            fence = _msRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var run) && run.St != null && run.GoalRev == AIGoals.GoalRevision
                ? run.St.BuildFence(dest.x, dest.y, bodyLine, P) : MoveBlindRules.FenceLine(bodyLine, bodyLine, P);
        }
        // 검수 1 K1: the unreachable and the avoided left out first; 재검수 K3: two plans for the ends nearest the body, the rest in Pick's order
        return MoveBlindRules.BuildQueue(ends, me.x, me.y, P, avoid, hasDest, dest.x, dest.y, fence);
    }
    // heap (재검수 K2): the refusal holds for the neighbours too (the base's edge, someone else's wall) — not the walls / walked tiles limits
    internal static string MoveScriptBlindNo(World server, Entity player, AITileReader tr, TunnelPlan plan, out bool heap)
    {
        heap = false;
        string no = MoveBlindRules.WayNo(plan.walls.Count, plan.path.Count, MoveRunParams.For(AIAgent.Cur.Id));
        if (no != null) return no;
        heap = true;
        var band = MoveBaseBand(server, player);   // 이동기지벽: the gather side's base walls of every plan (own too); null — trapped or no plan
        foreach (var w in plan.walls)
        {
            if (AIEdge.PlanActive && AIEdge.OpensEdge(w.p)) return $"기지 가장자리 벽 ({w.p.x},{w.p.y})를 지남";
            if (band != null && !DigFillRules.On && !plan.breaks.ContainsKey(w.p) && band((w.p.x, w.p.y))) return $"기지 벽 ({w.p.x},{w.p.y})를 지남";   // 기지벽 파고메우기 커밋 4 (B6): digfill on — the walk fills it
            if (tr.HasWall(w.p, out TileCD wc, out _, out _) && MoveScriptOthersWall(server, player, w.p, wc.tileset)) return $"남이 지은 벽 ({w.p.x},{w.p.y})를 지남";
        }
        return null;
    }
    // the way planned round explosive walls (none: no way), walked with them closed; the dig walk stops at a base edge wall it was not told of
    internal static TunnelPlan MoveScriptBlindPlan(World server, Entity player, int2 t, out string why) => PlanC(server, player, t, out why, noExplosive: true);
    internal static void MoveScriptBlindMark(AICandidate c) { c.digBlind = true; c.digAvoidExplosive = true; c.digEdgeOk = new List<int2>(); }
    internal static string MoveScriptBlindLimits { get { var P = MoveRunParams.For(AIAgent.Cur.Id); return $"벽 {P.DigBlindMaxWalls}개·걷기 {P.DigBlindMaxWalkTiles}칸"; } }
}
