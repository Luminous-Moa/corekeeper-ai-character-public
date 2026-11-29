// AIPlanner — P1 · P2 · C5 (실행층 정비 ① 설계 5-1 · 5-2 · 5-3, 커밋 5; the walk and the words are Core/AIPlanMaterials.cs).
// Only with AITestSwitches.CraftScript: with craftscript.off none of this runs and a plan is taken as before.
//  - receiving a set (Apply, 지킬 것 1~6): after Set and carry the plan is walked once (P1) and the preparation steps put in
//    (P2, the queue's InsertBefore, marked by=code); the first step is checked again (a short first step was not cut); the
//    events (P1 shortage, P2 steps) go before the 5-6 / 5-7 ones; a first step that still cannot start ends the goal that ran
//    and goes to the give-first (P3) — the report queued, not sent inside Apply.
//  - C5 (5-3): a step that cannot start because it is short (자리 2), or that the ① rules found blocked (자리 1), gets one more
//    P1 · P2 of the plan from that step — once per step (by reference, the three places together); a give only when its
//    recipient is in view (the short mark says so).
//  - the same step blocked for the same shortage again within 30 minutes is said in the stop's words (5-4, never stopped).
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public static partial class AIPlanner
{
    // ---- the world for one walk (the items the steps name, their recipes' materials, the smelt inputs of those)
    private static PlanWorld PlanWorldNow(World server, Entity player, IList<PlanStep> steps)
    {
        if (AITestSwitches.BaseStock) AIBaseStockReader.ReadDue(server, "plan");   // 기지 자원 동기화 R2: the base chests read before a walk (2 s)
        var w = new PlanWorld { ChestRange = AICraft.CraftChestRange };
        var items = new HashSet<string>(StringComparer.Ordinal);
        var crafts = new Dictionary<string, PlanCraftCost>(StringComparer.Ordinal);
        var smelts = new Dictionary<string, PlanSmeltCost>(StringComparer.Ordinal);
        bool Id(string name, out ObjectID id) { id = ObjectID.None; return !string.IsNullOrEmpty(name) && name != "null" && AIBrain.TryItemPublic(name, out id, out _) && id != ObjectID.None; }
        PlanSmeltCost SmeltOf(string output, string where)
        {
            string k = output + "|" + (where ?? "");
            if (smelts.TryGetValue(k, out var c)) return c;
            c = null;
            if (Id(output, out var oid))
            {
                c = AISmelt.PlanSmelt(server, player, oid, where, out int near, out int share, out float left);
                if (c != null && where == null) c = SmeltRanked(server, player, oid, output, c, ref near, ref share, ref left);   // 공용생활 B② (G7): the station RankForSmelt puts first
                if (c != null) { w.NearStation[c.Station + "|" + c.Input] = near; w.StationShare[c.Station + "|" + output] = share; w.StationLeft[c.Station + "|" + output] = left; items.Add(c.Input); }
            }
            smelts[k] = c; return c;
        }
        PlanCraftCost CraftOf(string item, string where)
        {
            string k = item + "|" + (where ?? "");
            if (crafts.TryGetValue(k, out var c)) return c;
            c = null;
            if (Id(item, out var iid))
            {
                int2? memTile = null;
                string at = AILifeGoalForm.Text(where);
                // 사용자 플레이 3 B① (t=571.2 Grok: craft CopperMiningPick with no where, CopperWorkbench 5.1 tiles in view, ore 6 in the
                // bag — read as '레시피 추정', so P2 put no smelt in and C5 found no way): the real recipe where the step will be
                // made, also with no where and also when the materials are short (AICraft.StepRecipe); an estimate only when
                // nothing in view can be read
                var sel = AICraft.StepRecipe(server, player, iid, at, out Entity read);
                Entity station = at != null && at != CraftStepRecipe.Hand ? read : Entity.Null;   // the chests beside the named station (no where: the bag alone, as before)
                if (at != null && at != CraftStepRecipe.Hand && station == Entity.Null)
                    foreach (var m in AIMemory.RememberedStations(AIBody.Pos(server, player))) if (AIPlaces.ObjectId("station", m.id.ToString(), m.tile.x, m.tile.y) == at) { memTile = m.tile; break; }
                c = new PlanCraftCost();
                PlanCraftCost seenBefore = null;
                if (sel != null)
                {
                    foreach (var x in sel.Costs) c.Costs.Add((x.id.ToString(), x.need));
                    c.OutPerCall = Math.Max(1, sel.BaseOutput);
                    S._recipeSeen.Note(item, at, c);   // K3 실기 결함 2: kept for when the station is out of view
                }
                else if ((seenBefore = S._recipeSeen.Recall(item, at)) != null) c = seenBefore;   // K3 실기 결함 2: the recipe read at that station before (not an estimate: P2 / C5 fill it)
                else
                {
                    foreach (var x in AICraft.Materials(server, player, iid, 1)) c.Costs.Add((x.id.ToString(), x.need));
                    c.Estimated = true;
                }
                foreach (var x in c.Costs)
                {
                    items.Add(x.item);
                    int near = 0;
                    if (Id(x.item, out var cid))
                    {
                        if (station != Entity.Null) near = AICraft.ChestMaterialCount(server, player, station, cid);
                        else if (memTile.HasValue)
                            foreach (var ch in AIBase.KnownChests())   // 기지 자원 동기화 #4 · C5 상자 기억 (base14b L1b t=2337.9): the latest opening of each, mine or the board's
                                if (math.distance((float2)ch.tile, (float2)memTile.Value) <= AICraft.CraftChestRange) near += AICraft.NewestChestCount(ch, cid, out _);
                    }
                    w.NearStation[(where ?? "") + "|" + x.item] = near;
                }
            }
            crafts[k] = c; return c;
        }
        foreach (var s in steps)
        {
            if (s == null) continue;
            if (!string.IsNullOrEmpty(s.Item) && s.Item != "null") items.Add(s.Item);
            if (s.Do == "craft") { var c = CraftOf(s.Item, s.Where); if (c != null) foreach (var x in c.Costs) SmeltOf(x.item, null); }
            if (s.Do == "smelt") SmeltOf(s.Item, s.Where);
            if (s.Do == "give" || s.Do == "drop" || s.Do == "place") SmeltOf(s.Item, null);
        }
        foreach (var name in new List<string>(items))
        {
            if (!Id(name, out var id)) continue;
            var have = AIGoalCountSources.Have(server, player, id, default, false);
            w.BagMaterial[name] = have.Material; w.BagTotal[name] = have.Total;   // 검수 M2: the total leaves the cursor slot out
        }
        var tableBase = AITestSwitches.BaseStock ? new Dictionary<string, string>(StringComparer.Ordinal) : null;   // 기지 자원 원칙 ③-2 (검수 중-3): PlanWorld.TableBase
        foreach (var ch in AIBase.KnownChests())   // 기지 자원 동기화 #5: a base chest only another member (or no one) opened is a take candidate too
        {
            if (tableBase != null && ch.fromTable && ch.openedUnix != 0 && AIShare.BaseAt(ch.tile.x, ch.tile.y, out var tb)) tableBase[$"{ch.tile.x},{ch.tile.y}"] = tb.Id;   // the base AIShare.SameBase judges by
            if (ch.openedUnix == 0 || ch.items == null) continue;
            var pc = new PlanChest { Key = $"{ch.tile.x},{ch.tile.y}", X = ch.tile.x, Y = ch.tile.y };
            foreach (var kv in ch.items) if (kv.Value > 0) pc.Items[kv.Key.ToString()] = kv.Value;
            if (pc.Items.Count > 0) w.Chests.Add(pc);
        }
        if (tableBase != null) w.TableBase = (x, y) => tableBase.TryGetValue($"{x},{y}", out string id) ? id : null;
        w.Craft = (item, where) => CraftOf(item, where);
        w.Smelt = (output, where) => SmeltOf(output, where);
        w.Grave = where => GraveLost(where);
        ShareWorld(server, player, w, items);   // 공용생활 R7 · R3 3 (AIPlanner.Share.cs): the budget, the items another member holds, what I owe
        return w;
    }

    // recover_grave: the lost list of that grave (the latest one not opened when where names none)
    private static Dictionary<string, int> GraveLost(string where)
    {
        try
        {
            DownLoss best = null; int gx = 0, gy = 0;
            bool named = TryTile(where, out gx, out gy);
            foreach (var t in AIVitals.TrackedGraves())
            {
                var l = t.loss; if (l == null || l.Gone || !l.GraveFound) continue;
                if (named && math.distance(new float2(l.GraveX, l.GraveZ), new float2(gx, gy)) > 3f) continue;
                if (best == null || l.At > best.At) best = l;
            }
            return best?.Items;
        }
        catch { return null; }
    }
    private static bool TryTile(string s, out int x, out int y)
    {
        x = y = 0; if (string.IsNullOrEmpty(s)) return false;
        int c = s.LastIndexOf(':'); var p = (c >= 0 ? s.Substring(c + 1) : s).Split(',');
        return p.Length == 2 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y);
    }

    // ---- receiving a set (Apply): P1 + P2 on the plan just set. Returns the events (P2 put in, P1 shortage) to leave.
    private static void ReceiveFill(World server, Entity player, PlanStep first, out string p2Event, out string p1Event)
    {
        p2Event = p1Event = null;
        try
        {
            var plan = WalkSteps(S.Plan.Steps());   // 공용생활 K3: a code deposit step counted as what it stores beyond the owed
            var w = PlanWorldNow(server, player, plan.FindAll(x => x != null));
            var f = AIPlanMaterials.Fill(plan, w);
            foreach (var ins in f.Inserts)
            {
                int at = S.Plan.IndexOf(ins.before); if (at < 0) continue;
                S.Plan.InsertBefore(at, ins.steps);
                AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: prep inserted: {string.Join(" → ", ins.steps.ConvertAll(x => x.Text))} before {ins.before.Text}");
            }
            if (first != null) S._c5Used.Add(first);   // 5-3: the first step had its P1 · P2 here (C5 does not run again for it)
            PublishShareWalk(server, player, w);   // 공용생활 (검수 impl-1 A4): the walk record after Fill
            S._lastShortRaw.Clear(); foreach (var r in f.ShortRaw) S._lastShortRaw.Add(r);
            p2Event = AIPlanMaterials.InsertText(f);
            p1Event = AIPlanMaterials.ShortText(f.Inserted ? f.After : f.Before);
            if (f.NoRoute.Count > 0) p1Event = (p1Event ?? "") + $" 길을 모르는 상자라 꺼내지 않음: {string.Join("; ", f.NoRoute)}.";   // 실기 craftbase-1 s7
            AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: {AIPlanMaterials.LogLine(f)}");
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: P1/P2 failed", e); }
    }

    // a received plan whose first step still cannot start (지킬 것 4~6): taken; the goal that ran ends first; the step's
    // 'cannot start' branch without Advance; the report queued (not sent inside Apply)
    private static void ReceiveFailed(World server, Entity player, float now, string bad)
    {
        foreach (var step in AIPlanReceive.FailSteps(AIBrain.Goal.IsReal))   // 검수 반영 7: the order is a Core value
            switch (step)
            {
                case AIPlanReceive.FailStep.EndGoal: AIGoals.ClearGoal(new GoalEnd("새 계획을 받았으나 1단계를 시작할 수 없어 하던 목표를 끝냄", "cancelled")); break;
                case AIPlanReceive.FailStep.CancelChoices: AIBrain.CancelPendingChoices("received plan: step 1 cannot start"); break;
                case AIPlanReceive.FailStep.StopBody: AIBody.Stop(server, player, now, "새 계획 1단계 시작 못 함", true); break;
                case AIPlanReceive.FailStep.CannotStartNoAdvance: StepCannotStart(server, player, now, S.Plan.Current, bad, true); break;
                case AIPlanReceive.FailStep.QueueReport: break;   // StepCannotStart(queue: true) puts the report in _pendingTrigger
            }
    }

    // C5 (5-3): one more P1 · P2 of the plan from step st (the running one) — the preparation put in before it when they fill
    // its shortage; once per step. true: put in (and the plan goes on from the first of them).
    private static bool C5Fill(World server, Entity player, PlanStep st, string why)
    {
        if (st == null || !S._c5Used.Add(st)) return false;
        try
        {
            var plan = S.Plan.Steps(); int i = plan.IndexOf(st); if (i < 0) return false;
            var rest = WalkSteps(plan.GetRange(i, plan.Count - i));   // 공용생활 K3
            var w = PlanWorldNow(server, player, rest.FindAll(x => x != null));
            var f = AIPlanMaterials.Fill(rest, w);
            // 실기 craftbase-1 s7: a chest with the item and no known way — said with the stop (not taken; the upper LLM can see why)
            if (f.NoRoute.Count > 0 && S._noRouteSaid.Add(string.Join("; ", f.NoRoute))) AddEvent($"재료가 길을 모르는 상자에만 있어 꺼내지 않음: {string.Join("; ", f.NoRoute)}({st.Text})", true);
            var mine = f.Inserts.FindAll(x => ReferenceEquals(x.before, st));
            var all = AIPlanReceive.C5Inserts(f, st, out bool filled);   // 검수 반영 7: 'filled' is a Core value
            S._lastShortRaw.Clear(); foreach (var r in f.ShortRaw) S._lastShortRaw.Add(r);
            if (!filled) { AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: C5 recheck of '{st.Text}' ({why}): no way to fill — {AIPlanMaterials.LogLine(f)}"); return false; }
            S.Plan.InsertBefore(S.Plan.IndexOf(st), all);
            PublishShareWalk(server, player, w);   // 공용생활 (A4): after an insert
            string ev = AIPlanMaterials.InsertText(new PlanFillResultView(mine).Result);
            AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: C5 recheck of '{st.Text}' ({why}): prep inserted: {string.Join(" → ", all.ConvertAll(x => x.Text))} before {st.Text}");
            if (ev != null) AddEvent(ev, true);
            return true;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: C5 failed", e); return false; }
    }
    private sealed class PlanFillResultView
    {
        public readonly PlanFillResult Result = new PlanFillResult();
        public PlanFillResultView(List<(PlanStep before, List<PlanStep> steps, string why)> ins) { foreach (var x in ins) Result.Inserts.Add(x); }
    }

    // the plan's current step starts (after code put steps in front of it): checked like a step that starts, without Advance
    private static void StartCurrentStep(World server, Entity player, float now)
    {
        var st = S.Plan.Current; if (st == null) return;
        var (outcome, bad) = PreparePlannedStep(server, player, now, ref st, restartCurrent: true);
        if (outcome == StepStart.Handled) return;
        if (outcome == StepStart.Rejected) { StepCannotStart(server, player, now, st, bad, false); return; }
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: step {S.Plan.Index + 1}/{S.Plan.Count} '{st.Text}' starts (put in by code)");
        SetGoalFrom(server, player, st.Do, st.Item, st.Count, S.Plan.Source, st.Where, st.Keep, st.Slot, st.Mode, st.Second, st.MaxCount, st.MaxOrder, st.CountIs);
        ApplyStepExtras(st);   // 채집 손 규칙 K1
    }

    // C5 자리 1 (5-3): the ① rules found the running step blocked — one more P1 · P2 from it before the step ends not done.
    // true: preparation put in before it; the step was put down (not ended) and the first of them starts.
    internal static bool BlockedRecheck(World server, Entity player, float now, string why)
    {
        if (!AITestSwitches.CraftScript || !S.Plan.Active || S.Plan.Salvaging || !S.Plan.Owns(AIBrain.Goal.source)) return false;
        var st = S.Plan.Current;
        if (S.Plan.IsFirst(st)) return false;   // 제작 Celeris K1 (3-5): a step done first is chosen as doable now — it goes back (OnGoalEnded) instead of growing
        if (AIPlanShare.Soft(S.Plan.KindOf(st))) return false;   // 공용생활 큐 R1: a deposit / tidy gets no C5 (it ends not done → passed over)
        if (!C5Fill(server, player, st, why)) return false;
        AIGoals.ClearGoal(new GoalEnd("실행기 막힘 직전 재확인: 준비 단계를 넣어 다시 시작", "cancelled"));
        AIBrain.CancelPendingChoices("C5 recheck");
        AIBody.Stop(server, player, now, "준비 단계를 먼저 함", true);
        StartCurrentStep(server, player, now);
        return true;
    }

    // 5-4: the same step blocked for the same shortage again within 30 minutes (said, not stopped)
    internal static string BlockedAgain(string shortItem, float now)
    {
        var st = S.Plan.Current; if (st == null || string.IsNullOrEmpty(shortItem)) return null;
        string key = BlockRepeat.KeyOf(st.Do, st.Item, st.Where, shortItem);
        int n = S._blockRepeat.Note(key, now);
        if (n >= 2) AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: blocked again: {st.Text} short {shortItem} n={n} within 30m");
        return BlockRepeat.Phrase(n);
    }

    // 5-7 (커밋 8): what a gather between a put and its take still adds (total: NeedToAdd by the bag's total; -1 unknown)
    private static int GatherNeed(World server, Entity player, PlanStep st)
    {
        if (st == null || st.Do != "gather" || AIGoalCount.Resolve(st.CountIs, false) != AIGoalCount.Total || !AIBrain.TryItemPublic(st.Item ?? "", out ObjectID id, out _)) return -1;
        try { return AIGoalCount.NeedToAdd(AIGoalCount.Total, st.Count, AIGoalCountSources.Total(server, player, id), 0); } catch { return -1; }
    }
}
