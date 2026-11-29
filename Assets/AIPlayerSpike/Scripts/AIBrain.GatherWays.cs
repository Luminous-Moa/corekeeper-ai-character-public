// AIBrain — 채집 손 규칙 K6 (handrule-design.md 개정 3, 제작 쪽 K6; H5): the read the craft side's K3 calls — the nearest
// remembered way to an item, as the trip's own candidates make it (AIBrain.Candidates.Gather.cs RememberedOresSteps: nearest
// first, one vein closed only by a plan that found a way, an explosive wall on the way walked round, else left out), ONE
// plan per call (a plan takes about 16 ms, one with no way 20-30 ms: AIBrain.Preparation.cs PlanC), at most
// RememberedWayJob.MaxTries plans. Nothing calls it in this build; the craft side does, after its own commit.
// Contract: call only in a tick where AIAgent.Cur is that character (its idle-work or planner tick) — PlanC reads and fills
// that character's plan cache; never from another context (an event handler).
//   var job = AIBrain.BeginRememberedWay(server, player, item);       // a cached result (10 s, same member · item · 8×8 cell) is Done at once
//   while (!AIBrain.StepRememberedWay(server, player, job)) yield;     // one plan per tick
//   job.Result: GatherWayFact { Found, TileX/Y, Walk, Walls, Hits, Cost, SeenAgo, Tried, Why, Durability, BaseWalls, BaseAnyWalls }
//   job.Result.BaseWalls > 0: the way breaks a placed wall within StandRadius of a world base (기지벽, AIBrain.BaseWalls.cs) — the
//   craft side's K3Rule.Final may screen on it; nothing here decides on it
//   AIGatherHand.Q1Rule(job.Result.Q1(hp, maxHp), GatherScriptParams.Default, fromAbove: true)   // K7: lines 1 · 4 beforehand
// An ore whose plan found no way is not planned again by this read for 120 s (its own memory, apart from the gather script's).
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public static partial class AIBrain
{
    private sealed class WayMemory
    {
        public readonly Dictionary<string, float> Dead = new Dictionary<string, float>(StringComparer.Ordinal);          // dig key → until
        public readonly Dictionary<string, (float at, GatherWayFact fact)> Cache = new Dictionary<string, (float, GatherWayFact)>(StringComparer.Ordinal);
    }
    private static readonly Dictionary<string, WayMemory> _ways = new Dictionary<string, WayMemory>(StringComparer.Ordinal);
    private static WayMemory Ways { get { string id = AIAgent.Cur.Id ?? ""; if (!_ways.TryGetValue(id, out var m)) _ways[id] = m = new WayMemory(); return m; } }
    public const float WayCacheSeconds = 10f, WayDeadSeconds = 120f;

    // 검수 (handrule-impl-1-review 6절): the cache and the no-way memory lose what is out of date at each read — over a long
    // play they no longer only grow with every place and item
    private static void Prune(WayMemory mem, float now)
    {
        var gone = new List<string>();
        foreach (var kv in mem.Cache) if (now - kv.Value.at >= WayCacheSeconds) gone.Add(kv.Key);
        foreach (var k in gone) mem.Cache.Remove(k);
        gone.Clear();
        foreach (var kv in mem.Dead) if (now >= kv.Value) gone.Add(kv.Key);
        foreach (var k in gone) mem.Dead.Remove(k);
    }

    internal static RememberedWayJob BeginRememberedWay(World server, Entity player, ObjectID item)
    {
        float now = Time.realtimeSinceStartup; var mem = Ways;
        var pos = AIBody.Pos(server, player);
        string key = $"{AIAgent.Cur.Id}|{item}|{(int)math.floor(pos.x / 8f)},{(int)math.floor(pos.z / 8f)}";
        Prune(mem, now);
        if (mem.Cache.TryGetValue(key, out var c) && now - c.at < WayCacheSeconds) return new RememberedWayJob(c.fact.Copy()) { Key = key };
        GatherPickDurability(server, player, out int dur, out _, out _, out _, out int held);
        // 개정 1 (검수 M1, HEAD 결정): the craft side's K3 reads the held pick alone as before only with gatherhand.off (손규칙기본켬 2026-11-15: the hand rules are on by default, so by default K3 counts the spare
        // picks a swap reaches too — 채집결함고침 1, line 1 the same as the gather script's; HEAD tells the craft side). To count them for K3 always, the craft
        // side drops this line (its own decision: K3 runs with craftscript, not with the hand rules switch).
        if (!AITestSwitches.GatherHand) dur = held;
        var ores = AIMemory.RememberedOres(pos, item, 0);   // nearest first
        var veins = AIGatheringRules.Components(ores, v => v.o.ore.ToString(), v => v.p.x, v => v.p.y);
        var veinOf = new Dictionary<int2, int>();
        for (int vi = 0; vi < veins.Count; vi++) foreach (var v in veins[vi]) veinOf[v.p] = vi;
        var cands = new List<RememberedWayJob.Cand>();
        foreach (var r in ores)
        {
            if (mem.Dead.TryGetValue($"dig:{r.p.x},{r.p.y}", out float until) && now < until) continue;
            cands.Add(new RememberedWayJob.Cand { X = r.p.x, Y = r.p.y, Vein = veinOf.TryGetValue(r.p, out int vv) ? vv : -1, Seen = AIMemory.Ago(r.o.seenUnix) });
        }
        return new RememberedWayJob(cands, dur, GatherScriptParams.Default.WallTiles) { Key = key };
    }

    // One plan of the job (true: done — job.Result is final and cached)
    internal static bool StepRememberedWay(World server, Entity player, RememberedWayJob job)
    {
        if (job == null || job.Done) return true;
        var mem = Ways; float now = Time.realtimeSinceStartup;
        if (job.Next(out var c))
        {
            var tile = new int2(c.X, c.Y);
            var plan = PlanC(server, player, tile, out string why);
            if (plan != null)
            {
                // an explosive wall on the way: the way round it (as the build offers it), else this ore is left out
                string risk = AIWallRisk.RouteText(plan, false, p => p.alt, p => p.RiskText(server));
                if (risk != "")
                {
                    var round = PlanC(server, player, tile, out _, false, false, true);
                    if (round != null && AIDetonateRules.AvoidWayOk(round.path.Count, plan.path.Count)) plan = round;
                    else { plan = null; why = "가는 길에 폭발성 벽(돌아가는 길 없음)"; }
                }
            }
            if (plan == null) mem.Dead[$"dig:{c.X},{c.Y}"] = now + WayDeadSeconds;
            job.Feed(c, plan != null, plan?.path.Count ?? -1, plan?.walls.Count ?? 0, plan?.totalHits ?? -1, why, plan != null ? BaseWallsOf(server, player, plan, BaseWallBases(), null, BaseWallReader(server)) : default);   // 기지벽 (AIBrain.BaseWalls.cs); 고침 5c (하1): count the band as for K3's ores in view
        }
        if (job.Done && job.Key != "") mem.Cache[job.Key] = (now, job.Result.Copy());
        return job.Done;
    }
}
