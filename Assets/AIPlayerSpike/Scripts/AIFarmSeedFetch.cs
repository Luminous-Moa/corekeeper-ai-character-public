// AIFarmSeedFetch — the farm goal's plan seeds out of the main base chests. The plan view (Core FarmPlanView) counts a seed in my bag or
// in a counted chest as a seed I have; the same count gives what to do with an empty plan tile: plant it in view, walk to it (seen empty
// in this goal step, out of view now) with the seed in my bag, or fetch the seed (FarmPlanView.Fetch). The counted chests are the ones
// the take path fetches from: known (AIBase.KnownChests), opened, in the main base, and not found with no route lately. What fails in
// this goal step — a fetch (no room in the bag, the walk to the chest, the take), a walk to a seen empty tile (no way, the walk failed) —
// is noted in FarmFetchBook and leaves the count (Failures), so the goal ends instead of offering it again or waiting on it.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Unity.Entities;
using Unity.Mathematics;

public static class AIFarmSeedFetch
{
    sealed class Box { public readonly FarmEmptySeen Seen = new FarmEmptySeen(); public readonly FarmFetchBook Book = new FarmFetchBook(); }
    static readonly ConditionalWeakTable<AIAgent, Box> Boxes = new ConditionalWeakTable<AIAgent, Box>();
    static Box Mine => Boxes.GetValue(AIAgent.Cur, _ => new Box());

    /// <summary>A chest whose plan seeds count as known in the main base (route reachability is ranked at take time).</summary>
    public static bool Counted(AIBase.ChestMem c) => c != null && c.openedUnix != 0 && AIBasePlanPlace.InMain(c.tile);

    /// <summary>A counted main-base chest that currently has no recorded route block.</summary>
    public static bool CountedReachable(AIBase.ChestMem c) => Counted(c) && !AIChestWay.Of(c.tile).NoWay;

    /// <summary>The plan seeds in the counted chests, by seed.</summary>
    public static Dictionary<string, int> CountedSeeds(HashSet<string> plan)
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var c in AIBase.KnownChests())
        {
            if (!Counted(c)) continue;
            foreach (var kv in c.items) { string k = kv.Key.ToString(); if (kv.Value > 0 && plan.Contains(k)) d[k] = (d.TryGetValue(k, out int h) ? h : 0) + kv.Value; }
        }
        return d;
    }

    /// <summary>This goal step's failed fetches and walks into the plan view's input (FarmFetchBook.Fill).</summary>
    public static void Failures(FarmPlanViewInput input) => Mine.Book.Fill(AIGoals.GoalRevision, input, AITravel.MapRev, AIChestWay.Ver);

    /// <summary>A plan tile read now: in view it is noted (empty: tilled, no crop, no root); out of view, whether it was seen empty in this
    /// goal step (FarmPlanTile.Seen).</summary>
    public static bool SeenEmpty(int2 t, bool inView, bool empty) => Mine.Seen.Look(AIGoals.GoalRevision, (t.x, t.y), inView, empty);

    static string RouteBlockedWords(string seed, string fallbackWhy)
    {
        int have = 0, chests = 0;
        int2 firstTile = default;
        string reason = "";
        foreach (var c in AIBase.KnownChests())
        {
            if (!Counted(c)) continue;
            int inChest = 0;
            foreach (var kv in c.items)
                if (kv.Value > 0 && kv.Key.ToString() == seed) inChest += kv.Value;
            if (inChest <= 0) continue;
            have += inChest;
            chests++;
            if (chests == 1) firstTile = c.tile;
            if (string.IsNullOrEmpty(reason))
            {
                var way = AIChestWay.Of(c.tile);
                if (way.NoWay && !string.IsNullOrEmpty(way.Why)) reason = way.Why;
            }
        }
        return FarmFetchBook.RouteBlockedWords(seed, have, chests, firstTile.x, firstTile.y, string.IsNullOrEmpty(reason) ? fallbackWhy : reason);
    }

    /// <summary>The farm goal's options for the plan's empty tiles that the plant options do not take: the fetch of FarmPlanView.Fetch
    /// out of a counted chest (take in view, else the walk to it) — a seed with no room in the bag is noted as not fetched instead — and,
    /// with no plant option, the walk to the nearest seen empty plan tile whose seed is in my bag (FarmPlanView.PlantOut) — a tile with no
    /// way there is noted as not reached. Every option offered is noted, so its failure leaves the count (Ended).</summary>
    public static void Candidates(World w, Entity p, AIObservation o, string curKey, AIFarm.Snap snap, List<AICandidate> result)
    {
        var v = snap?.plan;
        if (v == null) return;
        int rev = AIGoals.GoalRevision; var book = Mine.Book;
        if (v.Fetch.Count > 0)
        {
            var fetch = new HashSet<string>(StringComparer.Ordinal);
            foreach (var seed in v.Fetch)
            {
                if (Enum.TryParse(seed, out ObjectID id) && !AIBody.BagHasRoomFor(w, p, id)) { book.NoFetch(rev, seed, "가방에 넣을 자리 없음"); AIPlayerSpikeMod.Log($"FARM: {seed} not fetched for the plan's empty tiles: no room in the bag — left out of this goal step's count"); }
                else fetch.Add(seed);
            }
            if (fetch.Count > 0)
            {
                var got = AIBase.ItemTakeCandidates(w, p, o, curKey, id => fetch.Contains(id.ToString()), 10, $"밭 계획 빈 칸에 심을 {string.Join("·", fetch)}이 가방에 없음", true, Counted, out bool anyRunning, out bool budgetExhausted, out string noRouteWhy);
                if (got.Count > 0)
                {
                    foreach (var c in got) book.OfferFetch(rev, c.key, fetch);
                    result.AddRange(got);
                }
                else if (!anyRunning && !budgetExhausted)
                {
                    int mapRev = AITravel.MapRev, chestVer = AIChestWay.Ver;
                    foreach (var seed in fetch)
                    {
                        string why = RouteBlockedWords(seed, noRouteWhy);
                        book.NoFetch(rev, seed, why, isRoute: true, mapRev: mapRev, chestWayVer: chestVer);
                        AIPlayerSpikeMod.Log($"FARM: {why} — left out of this goal step's count until route changes");
                    }
                }
            }
        }
        if (v.PlantOut.Count == 0 || result.Exists(c => c.kind == "farm" && c.actionMode == "plant")) return;
        (int x, int y) near = v.PlantOut[0]; float nd = float.MaxValue;
        foreach (var t in v.PlantOut) { float d = math.distance(o.pos.xz, new float2(t.x, t.y)); if (d < nd) { nd = d; near = t; } }
        string seedWord = v.SeedOf.TryGetValue(near, out var g) ? (g == FarmPlanView.Any ? "계획 작물" : g == FarmPlanView.NoPatch ? "패치 없는 계획 작물" : g) : "?";
        if (AIFarm.WalkOption(w, p, o.pos, new int2(near.x, near.y), "기억한 빈 계획 칸",
                $"이 단계에서 본 빈 계획 칸 {v.PlantOut.Count}칸({seedWord} 칸)이 지금 화면 밖, 심을 씨앗이 가방에 있음 — 가서 심음, 도착 후 재관측", curKey, out var go, out bool running))
        {
            book.OfferWalk(rev, go.key, near);
            result.Add(go);
        }
        else if (!running)
        {
            book.NoWalk(rev, near, "가는 길 없음");
            AIPlayerSpikeMod.Log($"FARM: seen empty plan tile ({near.x},{near.y}): no way there — left out of this goal step's count");
        }
    }

    /// <summary>An action ended (AIBrain.OnSkillEnded): a failed fetch or walk this goal offered leaves its seeds or its tile out of the step.</summary>
    public static void Ended(AISkill skill)
    {
        if (skill == null || skill.Status != SkillStatus.Failed || AIAgent.Cur == null) return;
        if (Mine.Book.Failed(AIGoals.GoalRevision, skill.Key, skill.Reason))
            AIPlayerSpikeMod.Log($"FARM: {skill.Key} for the plan's empty tiles failed: {skill.Reason} — left out of this goal step's count");
    }

    /// <summary>The empty plan tiles with no seed in my bag or a counted chest, the tiles not reached and this step's failures, for the end
    /// words; "" with none.</summary>
    public static string NoSeedFact(AIFarm.Snap snap)
    {
        var v = snap?.plan;
        if (v == null) return "";
        string s = "";
        if (v.NoSeed.Count > 0)
        {
            var l = new List<string>();
            foreach (var t in v.NoSeed) { if (l.Count >= 4) break; l.Add($"{t.x},{t.y}"); }
            s = $", 빈 계획 칸 {v.NoSeed.Count}칸({string.Join(" ", l)}{(v.NoSeed.Count > l.Count ? " …" : "")})은 그 씨앗이 가방·꺼낼 수 있는 상자에 없음";
        }
        if (v.NoSeed.Count > 0 || v.NoWay.Count > 0) s += Mine.Book.Words(AIGoals.GoalRevision);
        return s;
    }
}
