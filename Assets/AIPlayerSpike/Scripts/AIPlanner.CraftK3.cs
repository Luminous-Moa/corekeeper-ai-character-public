// AIPlanner — 제작 K3 '재료가 모자라 막혀 위쪽 답을 기다리는 동안 모자란 원료를 직접 캐러 갈까' wired into the game, by hand rules (사용자
// 결정 2026-11-13: Celeris 없음; the rules are Core/AICraftK3.cs). Only with AITestSwitches.CraftScript.
//  - When: a craft step of the plan ended blocked (goal_stalled from the ① rules, C5 found no way) — OnGoalEnded's not-done branch,
//    before the give-first and the stop. One decision per blocked end (K3Blocked).
//  - The facts (K3Collect): the plan walked from the blocked step (P1 · P2 as C5 does) → what it lacks as raw material; health,
//    enemies in view, the pickaxe in the bag, the shared stock of the short item and its raw (AIShare.Usable, read only), the gather
//    step's own check, an ore of the raw in view (제작K3-기지벽 2026-11-16: with the gather script deciding, one the gather step would
//    leave out for base walls is not taken — K3SeenBase, K3Rule.PickSeen). The remembered way (AIBrain.BeginRememberedWay / StepRememberedWay, the gather
//    side's read) goes one plan per planner tick (K3Tick): meanwhile the blocked end waits (the plan stays, no goal; PlanOrphaned
//    leaves it), at most K3Params.MaxReadTicks ticks.
//  - Yes: one gather step (more N, max_s 240, by=craft-K3, 위에서정함) goes in front of the blocked step and starts; the goal_stalled
//    report goes as it would have, the plan showing the gather step; a set / hold answer ends it with the plan (K3Tick notes it).
//    When it ends the blocked step runs again (C5 may run for it again: the ore gathered gives smelt put + take); a gather that ends
//    not done is passed over (no give-first, no stop). Blocked again → judged again, at most K3Params.MaxPerBlock gathers.
//  - No: the stop as before (OnGoalEnded goes on: give-first, idle work, the goal_stalled report).
//  - The record: one AIYesNo.NoteCode line per decision (q=K3, the facts), the gather's end a Note of the same key; the log
//    CRAFT-ASK q=K3 … lines.
using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public static partial class AIPlanner
{
    internal static bool K3Waiting => S.K3.Pending != null;   // the blocked end waits for the way read (PlanOrphaned leaves the plan)

    // OnGoalEnded, not done: true — handled (the gather step put in, or the decision waits for the read); false — the stop as before
    private static bool K3Blocked(World server, Entity player, string trigger, string goalText, string why, string source)
    {
        if (!K3Flow.Asks(AITestSwitches.CraftScript, trigger, S.Plan, S.K3)) return false;
        var st = S.Plan.Current;
        float now = Time.realtimeSinceStartup;
        try
        {
            var f = K3Collect(server, player, st, why, source, out var seenAll, out var obs);
            // 제작K3-기지벽 검수 L1: the ores in view read through the gather side's rows only when the screens before them say nothing
            if (seenAll.Count > 0 && K3Rule.Screens(f) == null)
                using (AIFrameProf.S("planner.k3.seen")) K3SeenBase(server, player, f, seenAll, obs);
            string key = K3Rule.Key(source, st.Text, f.StepNo, f.Target?.Raw ?? "-", f.Round);
            var pre = K3Rule.Pre(f);
            RememberedWayJob job = null;
            if (pre.Verdict == K3Verdict.Read && Enum.TryParse(f.Target.Raw, out ObjectID raw)) job = AIBrain.BeginRememberedWay(server, player, raw);
            var sc = pre.Verdict == K3Verdict.Read ? K3Flow.Start(f, job) : pre;
            if (sc.Verdict == K3Verdict.Read)
            {
                S.K3.Pending = new K3Pending { Facts = f, Job = job, Step = st, Source = source, Trigger = trigger, GoalText = goalText, GoalWhy = why, Key = key, At = now };
                AIPlayerSpikeMod.Log($"CRAFT-ASK q=K3 key={KeyText(key)} step='{st.Text}' raw={f.Target.Raw} need={f.Target.RawNeed}: reading the remembered way (one plan a tick, at most {K3Params.MaxReadTicks} ticks); the blocked end waits");
                return true;
            }
            return K3Decided(server, player, now, f, sc, st, key, 0, source, trigger, goalText, why);
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: K3 failed (the stop as before)", e); return false; }
    }

    // every planner tick: the gather step that ended with the plan (set, hold, /ai stop) is noted; the waiting decision reads one plan
    private static void K3Tick(World server, Entity player, float now)
    {
        if (!AITestSwitches.CraftScript) return;
        var k = S.K3;
        K3GoneNow(server, player, now);
        var p = k.Pending; if (p == null) return;
        if (!K3Flow.Same(p, S.Plan.Active, S.Plan.Source, S.Plan.Current, AIBrain.Goal.IsReal, S.Plan.Salvaging))
        {
            k.Pending = null;
            AIPlayerSpikeMod.Log($"CRAFT-ASK q=K3 key={KeyText(p.Key)} dropped: the plan changed while the way was read (no decision)");
            return;
        }
        K3Screen sc;
        try { using (AIFrameProf.S("planner.k3")) sc = K3Flow.Tick(p, j => AIBrain.StepRememberedWay(server, player, j)); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: K3 way read failed (decided with what it has)", e); p.Facts.WayUnfinished = true; sc = K3Rule.Final(p.Facts); }
        if (sc == null) return;
        k.Pending = null;
        try { if (K3Decided(server, player, now, p.Facts, sc, p.Step, p.Key, p.Ticks, p.Source, p.Trigger, p.GoalText, p.GoalWhy)) return; }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: K3 failed (the stop as before)", e); }
        // no: the blocked end goes on to the stop as it would have
        k.Resolving = p.Step;
        try { OnGoalEnded(server, player, p.Trigger, p.GoalText, p.GoalWhy, p.Source); }
        finally { k.Resolving = null; }
    }

    // the gather step put in went with the plan (set: another plan; stop: hold, /ai stop, /ai goal) — noted now. K3 실기 결함 4: called
    // by the planner tick and right where the plan stops or is replaced (Disable, OnHostGoal, ApplyHold, a set's apply), so a stop
    // under the test hold (no planner tick) is noted at once, its seconds without the hold
    internal static void K3GoneNow(World server, Entity player, float now)
    {
        if (!AITestSwitches.CraftScript) return;
        string above = K3Flow.GoneNow(S.K3, S.Plan);
        if (above != null) K3Ended(server, player, now, above, above == "set" ? "위쪽 답이 새 계획을 줌" : "계획이 멈춤(hold · /ai stop · /ai goal)", above);
    }

    // the decision: one record line; yes → the gather step in front of the blocked step, its start and the report
    private static bool K3Decided(World server, Entity player, float now, K3Facts f, K3Screen sc, PlanStep st, string key, int ticks, string source, string trigger, string goalText, string why)
    {
        bool yes = sc.Verdict == K3Verdict.Yes;
        var t = f.Target; var w = f.Way;
        string src = $"\"멤버\":{AIYesNoBody.Q(AIAgent.Cur.Id)},\"t\":{now.ToString("F1", CultureInfo.InvariantCulture)},\"계획source\":{AIYesNoBody.Q(source)},\"목표rev\":{AIGoals.GoalRevision},\"읽은틱\":{ticks}";
        AIYesNo.NoteCode(AIAgent.Cur, key, K3Params.QuestionId, K3Json.Facts(f, sc, src), yes);
        AIPlayerSpikeMod.Log($"CRAFT-ASK q=K3 key={KeyText(key)} step='{st.Text}' raw={t?.Raw ?? "-"} need={(t != null ? t.RawNeed : 0)} screen={sc.Screen} line={sc.Line} why='{Trim(sc.Why, 160)}'"
            + $" way={(w == null ? "-" : w.Found ? $"({w.TileX},{w.TileY})_walk{w.Walk}_walls{w.Walls}_hits{w.Hits}_cost{w.Cost:F0}_tried{w.Tried}" : $"none_tried{w.Tried}")}{(f.WayUnfinished ? "(unfinished)" : "")}"
            + $" seen={(f.SeenDist.HasValue ? $"({f.SeenX},{f.SeenY})_{f.SeenDist.Value:F1}" : "-")} pick={f.Pick ?? "-"}{(w != null && w.Durability >= 0 ? "@" + w.Durability : "")} hp={f.Hp}/{f.HpMax} enemies={f.Enemies} share={f.SharedItem}/{f.SharedRaw} round={f.Round} ticks={ticks}"
            + (f.Seen != null ? $" seencut={f.SeenCut}/{f.Seen.Count}{(f.BaseTrapped ? " trapped=1" : "")}" : ""));   // 제작K3-기지벽: ores in view left out for base walls / read
        if (!yes) return false;
        return K3Apply(server, player, now, f, sc, st, key, source, trigger, goalText, why);
    }

    private static bool K3Apply(World server, Entity player, float now, K3Facts f, K3Screen sc, PlanStep st, string key, string source, string trigger, string goalText, string why)
    {
        var t = f.Target;
        string place = $"{sc.Place} {sc.X},{sc.Y}";
        var g = K3Flow.Put(S.Plan, S.K3, st, t, key, source, place, now, BagCount(server, player, t.Raw));
        if (g == null)
        {
            AIYesNo.Note(AIAgent.Cur, key, K3Json.Outcome(K3Rule.Gather(t.Raw, t.RawNeed).Text, null, 0, t.RawNeed, 0f, "stale", "계획에 넣지 못함", null));
            AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: K3 gather of {t.Raw} could not be put before '{st.Text}' (stale); the stop as before");
            return false;
        }
        S._c5Used.Remove(st);   // the blocked step gets one more C5 when it runs again: the ore gathered → smelt put + take before it
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: K3 step '{g.Text}' put before the blocked '{st.Text}' ({place}, cost {K1Fmt.Num(K1Later.R1(sc.Cost ?? 0))}, {sc.Line}); step {S.Plan.Index + 1}/{S.Plan.Count}");
        AddEvent($"계획 {f.StepNo}/{f.PlanCount}단계 '{st.Text}'이(가) 재료가 모자라 막힘({Trim(why, 80)}). 위쪽 답을 기다리는 동안 모자란 원료 {t.Raw} {t.RawNeed}개를 직접 캐러 감"
            + $"(손 규칙 K3: {(sc.Place == "보임" ? "보이는" : "기억한")} {t.Raw} ({sc.X},{sc.Y}), 최대 {K3Params.MaxSeconds}초). 위쪽 답(set·hold)이 오면 그 답을 따르고, 끝나면 막힌 단계를 다시 해 봄", true);
        // 공용 답 (dev-54, A1 → share de40ee29): before the gather (it leaves the base for up to 240 s) the owed deposit; the T2 tidy by the
        // two facts (the blocked craft after it in the base, the trip guess ≤ 300 s → none); once per step object (its own turn puts nothing more in)
        K3Flow.ShareSeen(g, S._shareBefore);
        ShareBeforeStep(server, player, g, true);
        StartCurrentStep(server, player, now);   // the deposit put before it, or the gather step (SetGoalFrom + ApplyStepExtras: max_s, by, 위에서정함)
        // the stop's report goes as it would have (goal_stalled), the plan showing the gather step — unless a step could not start
        // (then the plan stopped and its own report went)
        if (!S.Plan.Active || S.Plan.IndexOf(g) < 0) return true;
        _lastGoalText = goalText; _lastWhy = why; _lastSource = source; S._lastGoalAt = now;
        Report(server, player, trigger);
        // K3 실기 결함 1: what code does for this plan from now on, against the report on the way (this goal_stalled one, or an earlier one)
        S.K3.Since = new K3Since { Source = source, Key = key, Raw = t.Raw, Report = _reqReport, BagAt = S.K3.Running?.BagAt ?? 0 };
        return true;
    }

    // OnGoalEnded of the plan's own goal: the gather step put in ended — noted; not done → passed over, the blocked step runs again
    // (no give-first, no stop). true: handled.
    private static bool K3StepEnded(World server, Entity player, bool done, string trigger, string goalText, string why)
    {
        if (done) K3SinceStep();   // K3 실기 결함 1: a code smelt put of the K3 plan that ended done
        if (!K3Flow.Ends(S.K3, S.Plan)) return false;
        var r = S.K3.Running;
        float now = Time.realtimeSinceStartup;
        K3Ended(server, player, now, K3Rule.EndOf(done, why), $"{trigger}: {why}", null);
        if (done) return false;   // the plan goes on: the blocked step is next
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: K3 step {S.Plan.Index + 1}/{S.Plan.Count} '{goalText}' ended {trigger}; passed over, the blocked '{r.Blocked?.Text}' runs again");
        AddEvent($"막힌 동안 원료 캐기 '{goalText}'를 끝내지 못함({Trim(why, 80)}); 막힌 단계 '{r.Blocked?.Text}'를 다시 해 봄", true);
        S._planNext = true;
        return true;
    }

    // 검수 G4 (Tick's PlanOrphaned branch): a K3 gather step lost its goal outside the plan — passed over, the blocked step runs again
    private static bool K3Orphaned(World server, Entity player)
    {
        if (!K3Flow.PassOver(S.Plan)) return false;
        var cur = S.Plan.Current;
        if (K3StepEnded(server, player, false, "goal_lost", cur.Text, "목표가 계획 밖에서 지워짐")) return true;
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: K3 step {S.Plan.Index + 1}/{S.Plan.Count} '{cur.Text}' lost its goal outside the plan; passed over");
        AddEvent($"막힌 동안 원료 캐기 '{cur.Text}'의 목표가 지워짐; 막힌 단계를 다시 해 봄", true);
        S._planNext = true;
        return true;
    }

    private static void K3Ended(World server, Entity player, float now, string end, string why, string above)
    {
        var r = S.K3.Running; S.K3.Running = null;
        if (r == null) return;
        int gained = 0;
        try { gained = Math.Max(0, BagCount(server, player, r.Raw) - r.BagAt); } catch { }
        if (S.K3.Since != null && S.K3.Since.Key == r.Key) S.K3.Since.Gathered = gained;   // K3 실기 결함 1
        AIYesNo.Note(AIAgent.Cur, r.Key, K3Json.Outcome(r.Gather.Text, r.Place, gained, r.Need, now - r.At, end, why, above));
        AIPlayerSpikeMod.Log($"CRAFT-ASK q=K3 note key={KeyText(r.Key)} step='{r.Gather.Text}' end={end} gained={gained}/{r.Need} took={now - r.At:F1}s{(above != null ? " above=" + above : "")} why='{Trim(why, 100)}'");
    }

    // K3 실기 결함 1: the plan's step now ended done — a smelt put code put in (C5 / P2) for the K3 plan is noted with the last report sent
    private static void K3SinceStep()
    {
        var s = S.K3.Since; var cur = S.Plan.Current;
        if (s == null || cur == null || S.Plan.Source != s.Source || S.Plan.KindOf(cur) != AIPlanCode.Prep || cur.Do != "smelt" || cur.Mode != "put") return;
        s.Put(cur.Where, cur.Item, cur.Count, _reqReport);
    }

    // K3 실기 결함 1 (k3a2 t=413.5): a set answer replacing the K3 plan — its head steps code already did after the report it answers
    // (the K3 gather's raw, C5's puts) are passed over (K3SinceRule); the words go to the log and the next report's events
    // an item's smelt recipe (input, per) as the plan walk reads it (null: not smelted)
    private static PlanSmeltCost K3SmeltOf(World server, Entity player, string item, string where = null)
    {
        try { return Enum.TryParse(item ?? "", out ObjectID id) && id != ObjectID.None ? AISmelt.PlanSmelt(server, player, id, where, out _, out _, out _) : null; }   // 검수 N3: where — the furnace a put is on its way into
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: K3 smelt recipe read failed", e); return null; }
    }

    private static K3Credit K3SetCredit(World server, Entity player, List<PlanStep> steps)
    {
        var s = S.K3.Since;
        if (!AITestSwitches.CraftScript || s == null) return new K3Credit();
        try
        {
            var r = S.K3.Running;
            if (r != null && r.Key == s.Key) s.Gathered = Math.Max(0, BagCount(server, player, r.Raw) - r.BagAt);   // still gathering: what it got so far
            // 검수 R1: the ore counts only as far as it can still be used — the bag now, a code smelt put of this plan on its way (its presses
            // not confirmed yet), the smelt recipes (input, per)
            K3SincePut inflight = null;
            var cur = S.Plan.Current; var g = AIGoals.Goal;
            if (S.Plan.Active && S.Plan.Source == s.Source && cur != null && S.Plan.KindOf(cur) == AIPlanCode.Prep && cur.Do == "smelt" && cur.Mode == "put"
                && g != null && g.IsReal && g.kind == GoalKind.Smelt && g.mode == "put" && S.Plan.Owns(g.source))
            {
                AISmelt.StepProgress(out int units, out _);
                int per = Math.Max(1, K3SmeltOf(server, player, cur.Item, cur.Where)?.Per ?? 1);   // 검수 N3: read at that furnace (unread: 1, so its ore is not taken as still in the bag)
                inflight = K3SinceRule.OnItsWay(s, cur.Where, cur.Item, cur.Count, units / per, per, _reqReport);   // 검수 N1: its confirmed presses noted as a put done after the report
            }
            var c = K3SinceRule.Credit(s, steps, _reqReport, S.Plan.Active ? S.Plan.Source : null, BagCount(server, player, s.Raw), inflight, it => K3SmeltOf(server, player, it));
            if (!c.Any) return c;
            string w = string.Join("; ", c.Words);
            AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: K3 set answer of report #{_reqReport}: head steps code did after that report passed over ({c.Skip}{(c.Reduced != null ? ", one gather reduced" : "")}): {w}");
            AddEvent($"위쪽 답(보고 #{_reqReport})의 앞 단계 중 그 보고 뒤에 코드가 이미 한 것은 건너뜀: {w}", true);
            return c;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: K3 set credit failed (the answer as given)", e); return new K3Credit(); }
    }

    // 공용 답 (dev-54) A2: the raw material in my bag that I hold for others (AIShare.OwedCount, read only; the public API does not catch)
    private static int K3Owed(string item)
    {
        try { return Math.Max(0, AIShare.OwedCount(item)); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: K3 owed count failed (0)", e); return 0; }
    }

    private static int BagCount(World server, Entity player, string item)
        => Enum.TryParse(item ?? "", out ObjectID id) && AIBody.InventoryCounts(server, player).TryGetValue(id, out int n) ? n : 0;

    // ---- the facts of the blocked step
    // seenAll / obs: the ores of the raw in view (rows not read) and the look, for K3SeenBase (empty / null: none)
    private static K3Facts K3Collect(World server, Entity player, PlanStep st, string why, string source, out List<K3SeenOre> seenAll, out AIObservation obs)
    {
        seenAll = new List<K3SeenOre>(); obs = null;
        var f = new K3Facts { Step = st.Text, StepNo = S.Plan.Index + 1, PlanCount = S.Plan.Count, Why = Trim(why, 200), Source = source, Round = S.K3.Round(st), Gathered = S.K3.Gathered(st) };
        var plan = S.Plan.Steps(); int i = plan.IndexOf(st);
        PlanWorld w = null;
        if (i >= 0)
        {
            var rest = WalkSteps(plan.GetRange(i, plan.Count - i));   // as C5 walks it (공용생활 K3: a code deposit counted as what it stores)
            w = PlanWorldNow(server, player, rest.FindAll(x => x != null));
            var fill = AIPlanMaterials.Fill(rest, w);
            f.Short = K3Short.Of(fill, st, it => w.Smelt(it, null), it => w.BagMaterial.TryGetValue(it, out int n) ? n : 0, K3Owed);   // 공용 답 A2: what I owe is not mine
        }
        var o = AIObservation.Take(server, player, false);
        f.Hp = o.health; f.HpMax = o.maxHealth; f.Enemies = o.enemies.Count;
        foreach (var kv in AIBody.InventoryCounts(server, player)) if (kv.Value > 0 && kv.Key.ToString().Contains("MiningPick")) { f.Pick = kv.Key.ToString(); break; }
        var t = f.Target;
        if (t == null) return f;
        // 검수 S1: only the shared stock the walk could not count (it already counted the chests beside the station, the known chests and the outputs)
        try
        {
            f.SharedItemAll = AIShare.Usable(t.Item).UsableWithComing; f.SharedItem = K3Share.Extra(w, t.Item, f.SharedItemAll);
            if (t.Smelted) { f.SharedRawAll = AIShare.Usable(t.Raw).UsableWithComing; f.SharedRaw = K3Share.Extra(w, t.Raw, f.SharedRawAll); }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: K3 shared count failed (0)", e); }
        f.StartBad = CheckGoal(server, player, "gather", t.Raw, t.RawNeed);
        if (Enum.TryParse(t.Raw, out ObjectID id))
        {
            float3 me = AIBody.Pos(server, player); double best = double.MaxValue;
            var seen = new List<K3SeenOre>();
            foreach (var (p, ore) in AIMemory.AllOres())
            {
                if (ore.ore != id || !AIVision.CanSee(me, p)) continue;
                double d = math.distance(me.xz, (float2)p);
                seen.Add(new K3SeenOre { X = p.x, Y = p.y, Dist = d });
                if (d < best) { best = d; f.SeenX = p.x; f.SeenY = p.y; }
            }
            if (best < double.MaxValue) f.SeenDist = best;
            seenAll = seen; obs = o;
        }
        return f;
    }

    // 제작K3-기지벽 (2026-11-16, review-g1-3 D4): the ores in view as the gather step's rows (AIBrain.K3SeenRow — the gather side's own
    // base wall reads; 검수 M1: one the body stands next to is a 'mine' row, no plan), nearest first, until one it would not leave out,
    // at most K3Params.SeenBaseTries (K3Rule.ReadSeen); K3Rule.Pre picks from them (PickSeen). Trapped in a base: nothing is read nor
    // left out (the nearest as before). A read that fails: as before (f.Seen unset). 검수 L1: K3Blocked calls it only when the screens
    // before it (cap … start) say nothing, in its own PERF section (planner.k3.seen, watched)
    private static void K3SeenBase(World server, Entity player, K3Facts f, List<K3SeenOre> seen, AIObservation o)
    {
        try
        {
            var plans = AIEdge.BasePlans(); var bases = AIBrain.BaseWallBases(); var isWall = AIBrain.BaseWallReader(server);   // 고침 5: one wall read (one band per plan) for the ores in view
            bool trapped = false;
            try { trapped = AIBrain.K3BaseTrapped(server, player, plans); } catch (Exception e) { AIPlayerSpikeMod.LogError("planner: K3 way out of a base failed (not trapped)", e); }
            HashSet<int2> reach = null;
            var l = K3Rule.ReadSeen(seen, trapped, s =>
            {
                if (reach == null) { try { reach = AIBrain.K3StandReach(server, player, o); } catch (Exception e) { AIPlayerSpikeMod.LogError("planner: K3 walk flood failed (every ore a dig)", e); reach = new HashSet<int2>(); } }
                return AIBrain.K3SeenRow(server, player, new int2(s.X, s.Y), reach, bases, plans, isWall);
            });
            f.BaseTrapped = trapped; f.Seen = l;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: K3 base walls of the ores in view failed (as before)", e); f.Seen = null; f.BaseTrapped = false; }
    }
}
