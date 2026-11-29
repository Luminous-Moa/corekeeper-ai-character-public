// AIBrain — 채집 손 규칙's wiring (handrule-design.md 개정 3, H2; the rules are Core/AIGatherHand.cs). Everything here runs
// only with AITestSwitches.GatherHand (on by default since 2026-11-15, 손규칙기본켬; AIPlayers/gatherhand.off turns it off) while the gather
// script decides: the brain's gather wiring (AIBrain.GatherScript.cs) calls it from guarded lines only, so with
// gatherhand.off no fact is filled, no record is written and the script decides as before (GatherFacts.Hand false).
// What it fills (the rows are the script's own, rows[i] made from cands[i]):
//  - GatherRow.Hits: the hits of a dig's way this build planned (plan.totalHits; the way round explosive walls when the
//    dig is offered on it) — both places the script reads Walk / Walls from
//  - GatherRow.Seen (a remembered ore: when it was seen, from its option text) and Rec (a walking exit: its own record says
//    "미탐색", else "가봄") — for the record (the test's definitions, F4)
//  - GatherFacts.PickDur / PickSpare: the durability of the pick the plan mines with (AIBody.CanHold, the same choice of
//    tool as the plan: AIGearState.Read's item of that id) plus the spare picks a swap reaches, and that spare sum; bare
//    hands -1 (채집결함고침 1: before, PickDur was the held pick alone and the spare only recorded)
//  - GatherFacts.GoalLeft (the step's count − its progress), Downs (this join's downs), HandMore (record only: the pick's
//    name and max, the enemies in view)
// What it writes: each record the script made (SCRIPT-HAND / SCRIPT-HAND-OUT lines and the scene events "hand" / "hand_out").
using System;
using System.Collections.Generic;
using System.Text;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public static partial class AIBrain
{
    private static void GatherHandFill(World server, Entity player, Preparation prepared, AIObservation o, List<AICandidate> cands, List<GatherRow> rows, GatherFacts f)
    {
        f.Hand = true;
        f.FromAbove = Goal.fromAbove;   // H5 K2 · K3: a step the craft side put in (위에서정함): Q1 lines 1 · 2 · 4 · C, no Q2
        for (int i = 0; i < cands.Count && i < rows.Count; i++)
        {
            var c = cands[i]; var t = c.kind == "expedition_resume" && c.resume != null ? c.resume : c; var r = rows[i];
            if (t.kind == "dig")
            {
                long k = ((long)t.tile.x << 32) ^ (uint)t.tile.y;
                if (prepared.Context.Plans.TryGetValue(k, out var planned) && planned.plan != null) r.Hits = planned.plan.totalHits;
                if (t.digAvoidExplosive && prepared.Context.Plans.TryGetValue(NoExplosiveKey(k), out var round) && round.plan != null) r.Hits = round.plan.totalHits;
            }
            if (r.Remembered) r.Seen = SeenOf(t.desc);
            if (c.kind == "explore" || c.kind == "travel_turn") r.Rec = r.Entrance ? "가봄" : (c.desc ?? "").Contains("미탐색") ? "미탐색" : "가봄";
        }
        try { GatherPickDurability(server, player, out f.PickDur, out f.PickSpare, out string name, out int max, out int held); f.HandMore = $"pickname={name} pickmax={max} pickheld={held}"; }
        catch (Exception e) { AIPlayerSpikeMod.LogError("gather hand: pick read failed", e); }
        try { if (AIGoals.StepProgress(server, player, out _, out _, out _, out long progress)) f.GoalLeft = (int)Math.Max(0, Goal.count - progress); } catch { }
        try { f.Downs = AIVitals.Downs; } catch { }
        var en = new StringBuilder();
        foreach (var e in o.enemies) { if (en.Length > 0) en.Append(','); en.Append(e.id).Append('@').Append(e.dist.ToString("0.0")); }
        f.HandMore += " enemies=" + (en.Length > 0 ? en.ToString() : "-");
        GatherHandFillQ2(server, player, o, cands, rows, f);   // H4
        try { GatherBaseWallFill(server, player, prepared, cands, rows, f); } catch (Exception e) { AIPlayerSpikeMod.LogError("gather hand: base wall read failed", e); }   // 기지벽 (AIBrain.BaseWalls.cs): the record, and 기지벽손 (2026-11-15) Q1 line bw (Core/AIGatherHand.cs)
    }

    // 고침 5b (review-g1-5 중2, HEAD 결정): the gather area's skill end (AIBrain.StepScript.cs _stepAreas) — the script's own end note
    // (GatherScriptEnded), then a target walk refused for the base walls kept closed (BasePlanMap.BaseClosedStop)
    // left out at once (GatherScriptState.BaseEndOut, one line SCRIPT base-closed out). Anything else: as before
    private static void GatherScriptEndedBase(AISkill s, float now)
    {
        GatherScriptState st = null; (string key, string cat)? k = null;
        if (GatherScriptGoal && s != null && _gsRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var run) && run.St != null && run.GoalRev == AIGoals.GoalRevision) { st = run.St; k = st.BaseEndKey(s.Key); }
        GatherScriptEnded(s, now);
        if (st == null || k == null) return;
        try { if (st.BaseEndOut(k, s.Status == SkillStatus.Failed ? 1 : 0, s.Reason, now, GatherScriptParams.For(AIAgent.Cur.Id))) AIPlayerSpikeMod.Log($"SCRIPT base-closed out {k.Value.key} {GatherScriptParams.For(AIAgent.Cur.Id).FailExcludeSeconds:F0}s ({s.Reason})"); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("gather script: base-closed end failed", e); }
    }

    // "…, 3분 전에 봄(…" of a remembered ore's option text → "3분 전"
    private static string SeenOf(string desc)
    {
        if (string.IsNullOrEmpty(desc)) return "";
        int at = desc.IndexOf("에 봄", StringComparison.Ordinal); if (at <= 0) return "";
        int b = desc.LastIndexOf(", ", at, StringComparison.Ordinal);
        return b < 0 ? "" : desc.Substring(b + 2, at - b - 2).Trim();
    }

    // K7 (handrule-design-review-1 개정 3 확인, 고치면 좋음 4): the durability Q1's line 1 reads — the pick the plan mines with
    // (AIBody.CanHold's choice) as AIGearState.Read has it (the held one first, else the most worn-in of that id); -1 with bare
    // hands or a tool with no durability. spare: the other picks' and mining weapons' durability summed. The gather wiring
    // and the craft side's K3 read (GatherWayFact.Durability) both use this, so line 1 is the same everywhere.
    // 채집결함고침 1 (실기 15 B1): dur is now that pick plus the spare picks a swap reaches (AIGatherHand.PickDurability: the
    // hotbar and the bag, durability left) — the game swaps them in when the held one breaks; held: the pick alone (record).
    internal static void GatherPickDurability(World server, Entity player, out int dur, out int spare, out string name, out int max, out int held)
    {
        AIBody.CanHold(server, player, true, out string what, out _);
        name = string.IsNullOrEmpty(what) ? "-" : what;
        var gear = AIGearState.Read(server, player);
        var em = server.EntityManager;
        int mainEnd = em.HasBuffer<ContainedObjectsBuffer>(player) ? AIBody.MainEnd(em, player, em.GetBuffer<ContainedObjectsBuffer>(player, true).Length) : 0;
        bool swaps = !AIInventory.TryChosenHand(server, player, true, out _, out _, out _);   // 개정 1 (검수 좋음 3): a chosen hand record is never swapped out (HandSlot)
        dur = AIGatherHand.PickDurability(gear, what, mainEnd, out held, out spare, out max, swaps);
    }

    // ---- Q2 (H4, handrule-design 1-2): the ores outside the goal, as facts of the rows and the look
    public const int DirectOffOres = 4;   // the nearest standing ore-wall mines outside the goal kept as direct choices (AIExpedition.Compose)

    // the goal's items now (the step's item and the materials the build wants: what f.GoalCount counts)
    private static HashSet<ObjectID> GatherHandGoalItems()
    {
        var s = new HashSet<ObjectID>();
        if (Goal.item != ObjectID.None) s.Add(Goal.item);
        foreach (var w in S._wantedNow) if (w != ObjectID.None) s.Add(w);
        return s;
    }

    // the ore of a standing mine's wall that is outside the goal (None: no ore wall, a goal item, or a tool-short wall)
    private static ObjectID GatherHandOffOre(World server, AITileReader tiles, AICandidate c, HashSet<ObjectID> goal)
    {
        if (c.kind != "mine" || c.progress || (c.desc ?? "").Contains("도구 부족")) return ObjectID.None;
        if (!tiles.HasWall(c.tile, out _, out bool ore, out int oreTs) || !ore || !TryOreObject(server, oreTs, out ObjectID item)) return ObjectID.None;
        return goal.Contains(item) ? ObjectID.None : item;
    }

    // AIExpedition.Compose (behind AITestSwitches.GatherHand — on by default, gatherhand.off — while the gather script keeps the goal's choices direct): the keys of the
    // nearest DirectOffOres standing mines of ore walls outside the goal — kept direct too, so the script sees them (before,
    // every one moved into the list: the script reads only the build)
    internal static HashSet<string> GatherHandOffOres(World server, List<AICandidate> list, Func<AICandidate, bool> movable, float px, float pz)
    {
        var keep = new HashSet<string>(StringComparer.Ordinal);
        // 손규칙기본켬 (2026-11-15): Compose's KeepGoalDirect is also true while the move rules decide a step (AIBrain.StepScript.cs,
        // the move area's entry) — with the hand rules on by default that kept off-goal ores direct in an exploration / goto build
        // too; only the gather script's build keeps them (as GatherHandOffMark)
        if (!GatherScriptInCharge) return keep;
        try
        {
            var tiles = new AITileReader(server); var goal = GatherHandGoalItems();
            var l = new List<(string key, float d2)>();
            foreach (var c in list)
                if (c.kind == "mine" && movable(c) && GatherHandOffOre(server, tiles, c, goal) != ObjectID.None)
                { float dx = c.tile.x - px, dz = c.tile.y - pz; l.Add((c.key, dx * dx + dz * dz)); }
            l.Sort((a, b) => a.d2.CompareTo(b.d2));
            for (int i = 0; i < l.Count && i < DirectOffOres; i++) keep.Add(l[i].key);
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("gather hand: off-ore rows failed", e); }
        return keep;
    }

    // 채집결함고침 2 (실기 15 q2a · q2b · q2h: 'goal choices … left out: … 목표와 무관한 채집 mine 2' on the on-run only, then no
    // q=Q2 line): Compose kept the nearest off-goal ore mines direct (GatherHandOffOres above), but the goal refinement that
    // runs after it (AIBrain.Loop.cs RefineForGoal → AIFieldChoices.Refine) dropped every gathering choice that does not serve
    // the goal — the script never got an off-ore row, so Q2 could not be asked. The same nearest DirectOffOres rows are
    // marked here so Refine keeps them (FieldChoice.handOffOre). Called behind AITestSwitches.GatherHand (on by default; gatherhand.off); only while the gather script decides.
    internal static void GatherHandOffMark(World server, Entity player, List<AICandidate> candidates, List<FieldChoice> fl)
    {
        if (!GatherScriptInCharge) return;   // the same scope as Compose's keep (AIExpedition.KeepGoalDirect)
        try
        {
            var pos = AIBody.Pos(server, player);
            var keep = GatherHandOffOres(server, candidates, c => c.entity == Entity.Null, pos.x, pos.z);
            for (int i = 0; i < candidates.Count && i < fl.Count; i++) if (keep.Contains(candidates[i].key)) fl[i].handOffOre = true;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("gather hand: off-ore marks failed", e); }
    }

    // the Q2 facts: OffOre / Side / Item / OreSeen of the rows, the bag's empty slots, the goal items not in the bag, the
    // nearest enemy aiming at this character
    private static void GatherHandFillQ2(World server, Entity player, AIObservation o, List<AICandidate> cands, List<GatherRow> rows, GatherFacts f)
    {
        f.HandQ2 = !f.FromAbove;
        var goal = GatherHandGoalItems();
        var tiles = new AITileReader(server);
        var side = new HashSet<string>(StringComparer.Ordinal);
        try { foreach (var x in AIPlanner.ExtraGoalsNow(server, player)) if (!x.Filled) side.Add(x.Item); } catch (Exception e) { AIPlayerSpikeMod.LogError("gather hand: extra goals failed", e); }
        var seen = new Dictionary<ObjectID, int>();
        foreach (var w in o.wallTiles) if (w.ore && TryOreObject(server, w.oreTileset, out ObjectID id)) seen[id] = (seen.TryGetValue(id, out int n) ? n : 0) + 1;
        for (int i = 0; i < cands.Count && i < rows.Count; i++)
        {
            var c = cands[i]; var r = rows[i];
            if (c.kind != "mine") continue;
            ObjectID item;
            try { item = GatherHandOffOre(server, tiles, c, goal); } catch { continue; }
            if (item == ObjectID.None) continue;
            r.OffOre = true; r.Item = item.ToString(); r.Side = side.Contains(r.Item); r.OreSeen = seen.TryGetValue(item, out int k) ? k : 1;
        }
        try { f.BagEmpty = AIBody.BagEmptySlots(server, player); } catch { }
        try
        {
            var inv = AIBody.InventoryCounts(server, player);
            foreach (var g in goal) if (!inv.TryGetValue(g, out int have) || have <= 0) f.GoalMissing++;
        }
        catch { }
        foreach (var e in o.enemies)
            try { if (AIEdge.TargetsMe(server, e.entity, player) && (f.AimedEnemy < 0f || e.dist < f.AimedEnemy)) f.AimedEnemy = e.dist; } catch { }
    }

    // after a pick: the script's records as Player.log lines and scene events
    private static void GatherHandLog(GatherScriptState st)
    {
        foreach (var rec in st.TakeHandRecords())
        {
            AIPlayerSpikeMod.Log(rec.Text());
            var fields = new List<KeyValuePair<string, object>> { AIScene.F("q", rec.Q), AIScene.F("key", rec.Key) };
            if (!rec.Out) { fields.Add(AIScene.F("ans", rec.Ans)); fields.Add(AIScene.F("line", rec.Line)); fields.Add(AIScene.F("was", rec.Was)); }
            foreach (var kv in rec.Facts) fields.Add(AIScene.F(kv.Key, kv.Value));
            SceneEvent(rec.Out ? "hand_out" : "hand", fields.ToArray());
        }
        // K5 (H5, 제작 쪽 결정): a K3 step whose trip lines 1 · 4 refuse ends here — the words go to the goal; the completion
        // observation (AIGoals.RefreshCompletion) ends the step with them and the craft side writes them in its Note
        // 손규칙기본켬 검수 반영 중3: line 4's rest is a fact of the next report (the existing event path), not a re-plan request
        string rest = st.TakeRestNote();
        if (rest != null) { AIPlayerSpikeMod.Log($"SCRIPT-HAND rest: {rest}"); AIPlanner.AddEvent(rest); }
        string end = st.TakeHandEnd();
        if (end != null && Goal.fromAbove && string.IsNullOrEmpty(Goal.endWhy)) { Goal.endWhy = end; AIPlayerSpikeMod.Log($"SCRIPT-HAND end-step goal '{Goal.Text}': {end}"); }
    }
}
