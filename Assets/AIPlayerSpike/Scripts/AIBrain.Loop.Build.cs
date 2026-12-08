// AIBrain candidate build pipeline, menu composition, filtering, goal refinement and view reachability.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PugTilemap;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Networking;

public static partial class AIBrain
{
    private sealed partial class State
    {
        public int _buildFails; public string _buildFailWhy = ""; public bool _buildMinimalLast;
        public string _objNote = "";
        public int _exploreOptions;
        public string _exploreFrontierNote = "";
        public bool _rebuildingForTool;
        public string _skippedNote = "";
        public string _edgeMoreNote = "";
        public bool _cmTrimmed, _cmTrimOff;
        public string _cmBlockNote = "";
        public bool _cmPrepSkipped;
        public int _prepGoalRev = -1;
        public string _gatherFacts = "";
        public List<ObjectID> _wantedNow = new List<ObjectID>();
        public Dictionary<ObjectID, ObjectID> _prepForNow = new Dictionary<ObjectID, ObjectID>();
        public bool _foodNeedNow;
        public string _listHoldLogged = "";
    }

    private static List<AICandidate> BuildCandidates(World server, Entity player, AIObservation o, bool prefetch, bool breachCall)
    {
        List<AICandidate> result = null;
        var previous = _building;
        if (_building == null) _building = new BuildContext();
        try
        {
            foreach (var step in BuildCandidateSteps(server, player, o, prefetch, breachCall, value => result = value)) { }
            return result;
        }
        finally { _building = previous; }
    }

    // N1 (재실기 2026-11-09): a failed choice build (any exception but a changed preparation) is counted; a finished
    // preparation ends the run. The rule is AIBuildFallback (Core): from MinimalAfter in a row the next build is the
    // minimal set, at ReportAfter the upper LLM gets an event and the host a chat line (once per run).
    private static void BuildFailed(Exception e, float now)
    {
        var s = S;
        s._buildFails++;
        s._buildFailWhy = AIBuildFallback.Short(e.GetType().Name, AIBuildFallback.FirstModFrame(e.StackTrace));
        AIPlayerSpikeMod.Log($"BRAIN: choice build failed {s._buildFails} in a row ({s._buildFailWhy}){(AIBuildFallback.Minimal(s._buildFails, s._buildMinimalLast) ? "; the next build is the minimal set" : "")}");
        if (!AIBuildFallback.Report(s._buildFails)) return;
        string ev = AIBuildFallback.Event(s._buildFails, s._buildFailWhy);
        try { AIPlanner.AddEvent(ev, true); } catch (Exception x) { AIPlayerSpikeMod.LogError("brain: build-failure event failed", x); }
        AIPlayerSpikeMod.Reply("AI " + ev, ChatKind.Error);
    }
    private static void BuildFinished()
    {
        var s = S;
        if (s._buildMinimalLast) return;   // a minimal set went out; the full build is tried next and decides
        if (s._buildFails > 0) AIPlayerSpikeMod.Log($"BRAIN: choice build finished after {s._buildFails} failed in a row ({s._buildFailWhy})");
        s._buildFails = 0; s._buildFailWhy = "";
    }

    // N1: the minimal set after failed builds — the running action's "continue", the open bag menu's own entries (when they
    // can be read), wait with the fact, and stop / request_plan. Each part on its own; a prefetch gets nothing (decided later).
    private static List<AICandidate> MinimalCandidates(World server, Entity player, AIObservation o, bool prefetch)
    {
        var list = new List<AICandidate>();
        if (prefetch) return list;
        // scene replay S0b pilot: the running action, the wait setting and the failed-build facts through the build's window
        var w = Window(server, player, prefetch);
        if (w.B(AIWorldKeys.Common.SkillOn))
        {
            string ckey = w.S(AIWorldKeys.Common.SkillKey);
            list.Add(new AICandidate { kind = "continue", key = ckey, run = w.I(AIWorldKeys.Common.SkillRun), progress = w.S(AIWorldKeys.Common.RunKey) != ckey || w.B(AIWorldKeys.Common.RunProgress), desc = $"계속하기 — 지금 하는 '{w.S(AIWorldKeys.Common.SkillName)}'({ckey}) 이어 하기." });
        }
        w.RecordCall(AIGen.CommonMinContinue, list, 0);
        try { list = ListOpenHolds(server, player, InventoryChoiceSurface(server, player, o, list)); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("brain: minimal set: menu entries failed", e); }
        int waitAt = list.Count;
        list.Add(new AICandidate { kind = "wait", key = "wait", desc = $"기다리기 — {w.F(AIWorldKeys.Common.WaitSeconds):F0}초 제자리에 서 있기. {AIBuildFallback.Fact(w.I(AIWorldKeys.Common.BuildFails), w.S(AIWorldKeys.Common.BuildFailWhy))}" });
        w.RecordCall(AIGen.CommonMinWait, list, waitAt);
        AddCommonControls(list, prefetch, w);
        for (int i = 0; i < list.Count; i++) list[i].value = AIRequestText.Value(i);
        AIPlayerSpikeMod.Log($"BRAIN: minimal choice set after {S._buildFails} failed builds in a row: {list.Count} choices");
        return list;
    }

    // One judgment of "an open choice view" (bag/life/expedition menu). 상자 트리 재설계 (2026-11-10): no chest open mode.
    private static bool ChoiceViewOpen => AIInventoryMenu.Active || AILife.Cursor.Open || AIExpedition.Active;
    // A build called again from inside a full build (the tool-short rebuild; 전투 판단지연 ① 검수 F1: the untrimmed rebuild of a
    // trimmed combat build) is part of it: never the minimal set, and its finish clears the failure count (AIBuildFallback S3)
    private static bool InnerRebuild => _rebuildingForTool || S._cmTrimOff;
    private static IEnumerable<int> BuildCandidateSteps(World server, Entity player, AIObservation o, bool prefetch, bool breachCall, Action<List<AICandidate>> complete)
    {
        S._cmTrimmed = false;   // 전투 판단지연 ①: set by this build's mode reading (CandBuild.CombatModeNow)
        // N1: after failed builds in a row the minimal set goes out instead (AIBuildFallback), so a decision still can
        // S3: the tool-short rebuild (_rebuildingForTool, a call from inside the full build) never turns into the minimal set
        if (AITestSwitches.MinSet && !InnerRebuild) { complete(MinimalCandidates(server, player, o, prefetch)); yield break; }   // TEST ONLY minset.on (scene replay S0 review M2)
        if (AIBuildFallback.MinimalNow(S._buildFails, S._buildMinimalLast, InnerRebuild)) { S._buildMinimalLast = true; complete(MinimalCandidates(server, player, o, prefetch)); yield break; }
        S._buildMinimalLast = false;

        var b = PrepareCandidateBuild(server, player, o, prefetch, breachCall);
        yield return R2Split;   // 모드성능2 R2: Prep() was one block (cand.prep, live-4 start:observe>cands:sync2): its four parts in the old order
        using (AIFrameProf.S("cand.prep.goal")) b.PrepGoal();   // 모드성능2 R2
        yield return R2Split;   // 모드성능2 R2
        using (AIFrameProf.S("cand.prep.edge")) b.PrepEdge();   // 모드성능2 R2
        yield return R2Split;   // 모드성능2 R2
        using (AIFrameProf.S("cand.prep.hold")) b.PrepHold();   // 모드성능2 R2
        List<AICandidate> candidates = null;
        foreach (var step in CollectCandidateSteps(b, result => candidates = result)) yield return step;
        AIFrameProf.Phase = "cands:after";
        // 사실 수정 2026-11-09 (재실기 #44 등 60판: 채집·이동 목록 펼치기 둘, 45판: "(주요 목표 … 나옴)" 두 번): the tool-short rebuild
        // ran the whole build inside and handed its finished choices here; composing and refining them again doubled them
        if (b.Rebuilt) { complete(candidates); yield break; }

        using (AIFrameProf.S("cand.compose.view")) AITravel.ObserveView(server, player);   // 모드성능2 R2: Compose's first call, ahead (at most every 0.5 s: Compose's own call then returns at once)
        yield return R2Split;   // 모드성능2 R2: the view scan (and its 10 s save) | the area analysis, the verdicts and the exit choices (one piece: one map)
        using (AIFrameProf.S("cand.compose.travel")) AITravel.Compose(server, player, o, candidates);   // 모드성능2 R2: ComposeCandidateMenus' first line, moved here unchanged
        yield return R2Split;   // 모드성능2 R2: the travel compose | the rest of compose and the filter (both read the open menus: one piece)
        using (AIFrameProf.S("cand.compose")) candidates = ComposeCandidateMenus(server, player, o, b, candidates);   // 모드성능2 R0: compose / filter / finish apart
        // 가방상자 실기3 결함 7: the preparation was reused for an open bag menu that is closed now (a goal change closed it while
        // the build ran): build again in full, so the closed menu's choices never stand on a stale preparation
        if (MenuPrep.RebuildAfter(b.PrepReused, AIInventoryMenu.Active))
        {
            AIPlayerSpikeMod.Log("BRAIN: the bag menu closed during a build that reused the last preparation; building again in full");
            Window(server, player, prefetch).Rebuilds++;   // scene hdr rebuilds: the same preparation window
            foreach (var step in BuildCandidateSteps(server, player, o, prefetch, breachCall, complete)) yield return step;
            yield break;
        }

        candidates = FilterCandidateChoices(server, player, o, b, candidates, out bool trimWaitLeft);
        // 전투 판단지연 ①: a trimmed build whose combat surface came out empty or failed (CombatMenu's fallback to the whole set), whose
        // mode ended while it was built (a kept preparation, AIPrepRestart), or that kept a "wait" a full build may drop (검수 F2),
        // would send another set than the full build: build again untrimmed, as a build without the trim would have done
        if (b.Trimmed && (b.MenuEmpty || !AICombatChoices.On || trimWaitLeft))
        {
            AIPlayerSpikeMod.Log($"COMBAT TRIM: {(!AICombatChoices.On ? "the combat mode ended during the trimmed build" : b.MenuEmpty ? "no combat choice in the trimmed build" : "a goal's 'wait' left in the trimmed build")}; building again untrimmed (the full set goes out)");
            S._cmTrimOff = true;
            Window(server, player, prefetch).Rebuilds++;   // scene hdr rebuilds: the same preparation (same pinned window)
            try { foreach (var step in BuildCandidateSteps(server, player, o, prefetch, breachCall, complete)) yield return step; } finally { S._cmTrimOff = false; }
            yield break;
        }

        yield return R2Split;   // 모드성능2 R2
        using (AIFrameProf.S("cand.finish")) FinishCandidateChoices(o, b, candidates);
        complete(candidates);
    }

    // 모드성능2 R2 검수 M1: what the pieces of one old step must read alike (AIBrain.Preparation.cs compares it across a split point): the combat
    // 모드성능2 R2: mode and the fight (combatPrep, reusePrep, the trim, CombatOnly, the input), the open lists (bag / life / expedition: the
    // 모드성능2 R2: compose surfaces, TreeOnly, the input), the test hold and each script area in charge (JudgeExits, KeepGoalDirect, StepScriptDecides)
    private static long R2Sig(Preparation job)   // 모드성능2 R2
    {   // 모드성능2 R2
        long sig = (AICombatChoices.On ? 1L : 0) | (S._inCombat ? 2L : 0) | (AIInventoryMenu.Active ? 4L : 0) | (AILife.Cursor.Open ? 8L : 0) | (AIExpedition.Active ? 16L : 0) | (AITestControl.Held ? 32L : 0);   // 모드성능2 R2
        for (int i = 0; i < _stepAreas.Length; i++) if (_stepAreas[i].On() && _stepAreas[i].InCharge != null && _stepAreas[i].InCharge()) sig |= 64L << i;   // 모드성능2 R2
        return sig;   // 모드성능2 R2
    }   // 모드성능2 R2
    private static CandBuild PrepareCandidateBuild(World server, Entity player, AIObservation o, bool prefetch, bool breachCall)
    {
        NoProgressBegin(server, player);   // 반복오류 2026-11-11: this build's no-progress verdict (order, marks, the dig-out way)
        AILife.ObserveContext(server, player);
        // 가방상자 실기3 결함 7: a decision build inside the bag menu reuses the last full preparation of the goal (MenuPrep): its
        // chest needs stay for the menu's steps (the preparation that would note them again is not run)
        bool reusePrep = MenuPrep.Reuse(AIInventoryMenu.Active, prefetch, S._prepGoalRev == AIGoals.GoalRevision, AICombatMode.SkipNonCombatPrep(AICombatChoices.On, prefetch));
        if (!reusePrep) AIBase.BeginNeeds();   // 검수 1 F5: this build's chest needs start empty
        AIInventory.AreaRepWalks.Clear();
        // 상자 트리 재설계 (사용자 결정 2026-11-10): the chest open mode is gone — a chest errand opens and closes its chest itself
        // 3-지연.md: the parts before the first yield run in one preparation step; each is a frame-profiler section, and
        // AIFrameProf.Phase names the step group a slow step belongs to
        AIFrameProf.Phase = "cands:sync";
        CandBuild b;
        // 6-끊김수정.md: a yield between these sections (each 3-25 ms in the retest2 run; together one 40-75 ms step) lets
        // the scheduler's frame budget split them; the observation, the build and its batch are the same across them
        using (AIFrameProf.S("cand.new")) b = new CandBuild(server, player, o, prefetch, breachCall) { ReusePrep = reusePrep };
        using (AIFrameProf.S("cand.handweapon")) AICombatChoices.HandWeaponFirst(b);   // 재확인 4 R8: the hand weapon before any attack fact of this build
        using (AIFrameProf.S("cand.prep")) b.Prep();
        return b;
    }

    private static IEnumerable<int> CollectCandidateSteps(CandBuild b, Action<List<AICandidate>> complete)
    {
        AIFrameProf.Phase = "cands:sync2"; yield return 1;
        using (AIFrameProf.S("cand.continue")) b.Continue();
        yield return R2Split;   // 모드성능2 R2: live-4 cands:sync2>cands:sync3 (the running action | the enemies, each enemy its own piece)
        foreach (var step in TimedSteps(b.EnemiesSteps(), "cand.enemies")) yield return step;   // 모드성능 S2: its route asks measured ahead in steps
        AIFrameProf.Phase = "cands:sync3"; yield return 1;
        foreach (var step in TimedSteps(b.CombatRetreatAhead(), "cand.combat")) yield return step;   // 모드성능 S2: the retreat option's route, ahead
        yield return R2Split;   // 모드성능2 R2: live-4 cands:sync3>cands:walls (the combat options with the mode reading | the brute | the food)
        using (AIFrameProf.S("cand.combat")) b.CombatOptions();
        using (AIFrameProf.S("cand.combatmode")) AICombatChoices.CombatModeNow(b);   // 전투 선택지정비: this build's threat reading goes through the combat mode
        yield return R2Split;   // 모드성능2 R2
        using (AIFrameProf.S("cand.brute")) b.Brute();
        yield return R2Split;   // 모드성능2 R2
        using (AIFrameProf.S("cand.food")) b.Food();
        if (!AIInventoryMenu.Active)
        {
            // 전투 판단지연 ① (AICombatMode.TrimForCombat): a trimmed combat build leaves out the field targets the combat surface
            // drops (visible ores to dig, breakables, remembered ores, remembered frontiers) and builds the visible walls / roots
            // only for the goal-target ranking of a goal item in view (KeepsGoalTargets); items, follow and help stay (the goal
            // walk, the help attack) with their non-combat route searches left out inside
            AIFrameProf.Phase = "cands:walls"; yield return 1;
            if (b.KeepsGoalTargets) using (AIFrameProf.S("cand.walls")) b.Walls();
            AIFrameProf.Phase = "cands:digore";
            if (!b.Trimmed) foreach (var step in b.DigOreSteps()) yield return step;
            AIFrameProf.Phase = "cands:breakables";
            if (!b.Trimmed) foreach (var step in b.BreakablesSteps()) yield return step;
            if (b.KeepsGoalTargets) using (AIFrameProf.S("cand.roots")) b.Roots();
            AIFrameProf.Phase = "cands:memores";
            if (!b.Trimmed) foreach (var step in b.RememberedOresSteps()) yield return step;
            AIFrameProf.Phase = "cands:items";
            foreach (var step in b.ItemsSteps()) yield return step;
            AIFrameProf.Phase = "cands:follow";
            foreach (var step in b.FollowSteps()) yield return step;
            using (AIFrameProf.S("cand.help")) b.Help();
            yield return R2Split;   // 모드성능2 R2: live-4 cands:follow>cands:explore (the help | the exploration's first part)
            AIFrameProf.Phase = "cands:explore";
            if (!b.Trimmed) foreach (var step in b.ExploreSteps()) yield return step;
        }
        else b.FieldSkipped();   // N1: what only the skipped steps set (gather facts, the follow way's blocked cells)
        AIFrameProf.Phase = "cands:routes";
        foreach (var step in b.PreparePublishedRoutes()) yield return step;
        AIFrameProf.Phase = "cands:assemble";
        foreach (var step in b.AssembleSteps(complete)) yield return step;
    }

    private static List<AICandidate> ComposeCandidateMenus(World server, Entity player, AIObservation o, CandBuild b, List<AICandidate> candidates)
    {
        // 전투 판단지연 ① (검수 S6): gather groups are dropped in combat and never ranked among the goal targets (AIExpedition.Compose);
        // the item they would set on a wall / root is the one PreparePublishedRoutes set already (AIGathering.ProductOf)
        if (!b.Trimmed) AIGathering.AddCandidates(server, player, o, candidates);
        MarkPathBlockers(candidates);   // D16: the cells blocking the goal's failed way (kept and said)
        // re-review f: this character's unfilled secondary goals, so their visible targets stay direct like the main goal's
        AIExpedition.ExtraGoalItems.Clear();
        try { foreach (var x in AIPlanner.ExtraGoalsNow(server, player)) if (!x.Filled) AIExpedition.ExtraGoalItems.Add(x.Item); } catch (Exception e) { AIPlayerSpikeMod.LogError("brain: extra goals failed", e); }
        // (검수 1-1: only while the script decides — never in the combat mode or a trimmed combat build, whose choices stay the base's)
        AIExpedition.KeepGoalDirect = StepScriptKeepGoalDirect() && !b.Trimmed;   // 채집 스크립트: the goal's targets all stay direct (read by this Compose call only)
        try { using (AIFrameProf.S("cand.compose.exped")) candidates = AIExpedition.Compose(server, player, o, candidates, _building?.Query, AIBody.Current is TravelSkill run && run.Moving, b.Trimmed); }
        finally { AIExpedition.KeepGoalDirect = false; }
        candidates = InventoryChoiceSurface(server, player, o, candidates);
        if (AITestSwitches.CraftScript && CraftScriptInCharge && !b.Trimmed) CraftScriptLoad(server, player, o, candidates);   // 실행층 정비 ① (design 2-6): the rows the ① rules load, after the bag surface
        return candidates;
    }

    private static List<AICandidate> FilterCandidateChoices(World server, Entity player, AIObservation o, CandBuild b, List<AICandidate> candidates, out bool trimWaitLeft)
    {
        using var section = AIFrameProf.S("cand.filter");   // 모드성능2 R0
        candidates = ListOpenHolds(server, player, candidates);   // F1: a held list "open" stays when it is the goal's way
        // review 고칠 것-3 (2026-11-08): a prefetch ("what after the running action") gets the same goal refinement
        candidates = RefineForGoal(server, player, candidates);
        candidates = InstantDoneHold(server, player, candidates);   // 반복오류 C: a walk that just ended at once here is not offered again from this spot
        // 반복오류 B: under a store / bag goal its way through the lists comes before any gathering still offered
        if (AIFieldChoices.ListGoal(Goal.kind))
            AIFieldChoices.WayBeforeGather(candidates, c => c.kind == "inventory_menu" || c.kind == "life_nav" && c.listFitsGoal || c.progress && (c.kind == "store" || c.kind == "take" || c.kind == "inventory"),
                c => Array.IndexOf(AIFieldChoices.GatherKinds, c.kind ?? "") >= 0);
        // 전투 판단지연 ① 검수 F2: with a goal (not follow) the refinement leaves "wait" only when no body work is offered; the
        // trimmed build has none of the field targets a full build would count, so a "wait" left here may be one the full build
        // drops. Remember that before filtering the visible tree and combat options.
        trimWaitLeft = b.Trimmed && AICombatMode.TrimWaitUnsure(Goal.kind != GoalKind.None, Goal.kind == GoalKind.Follow, candidates.Exists(c => c.kind == "wait"));
        candidates = TreeOnly(o, candidates);   // tree-only 2026-11-08: an open tree offers its own entries (+ survival)
        // 실기 D7: options into the upper LLM's avoid zones. After TreeOnly (검수 작은 것 5): "another way outside the zones"
        // counts only the options actually offered, so an open list whose leaves are all inside keeps them with the fact
        candidates = AvoidZones(candidates);
        using (AIFrameProf.S("cand.combatonly")) candidates = AICombatChoices.CombatOnly(server, player, o, b, candidates);   // 전투 선택지정비: in the combat mode only the combat choices
        using (AIFrameProf.S("cand.postexit")) candidates = AICombatChoices.PostExitFacts(server, player, o, candidates, b);   // 전투-근접결함 F7: after a combat mode, the foes of it
        return candidates;
    }

    private static void FinishCandidateChoices(AIObservation o, CandBuild b, List<AICandidate> candidates)
    {
        // D15: a waiting corridor run's exits come right after the combat options and "continue"
        // 가방상자 실기5 검수 B-1: the goal chest's direct errand first (the last word on its place), then the exits behind it
        AIFieldChoices.LeadAfterCombat(candidates, AIInventoryMenu.IsGoalChestDirect, c => AIFieldChoices.IsCombat(c.kind, c.key) || c.combatHeal);
        AIFieldChoices.ExitsFirst(candidates, c => AIFieldChoices.IsExitChoice(c.kind, c.key), c => AIFieldChoices.IsCombat(c.kind, c.key) || c.combatHeal || c.kind == "continue" || AIInventoryMenu.IsGoalChestDirect(c));
        ExploreArrange(candidates, b.JudgeWalk);   // 탐험 지도 판정: new exits → dig choices of the map verdict → known exits, the whole-map sentence
        // 반복오류 2026-11-11: a stalled window sends the repeated choices to the end with the fact and, for an exploration /
        // movement goal, brings the dig-out way to the front (order and marks only)
        NoProgressSurface(candidates);
        AIExpedition.ChoicesSent(candidates);   // D17: the compact field report refers to the choices actually offered
        ChoiceTails(o, candidates, b.Aware, b.HeldAny);   // FINAL2 (after ChoicesSent: the list's contents are those outside the sent choices)
        _exploreOptions = candidates.FindAll(c => c.kind == "explore" || c.kind == "dig" && c.progress && Goal.kind == GoalKind.Explore).Count;
        for (int i = 0; i < candidates.Count; i++) candidates[i].value = AIRequestText.Value(i);
    }

    // FINAL2 (선택지 문구 재전송 2026-11-09, AIChoiceTails): the facts the replay showed the model needs where it reads the
    // option — health and the nearest / noticing enemies on eating, retreat and keep-away, health on attack-type options,
    // what the gather/move list holds on its open / gather branch — and the eat option's running effect last. Each
    // candidate's factTail is used once (the tool-short rebuild hands finished choices back without a second pass).
    private static void ChoiceTails(AIObservation o, List<AICandidate> candidates, List<(string id, float dist)> aware, bool held)
    {
        try
        {
            string hp = AIChoiceTails.Health(o.health, o.maxHealth);
            string near = o.enemies.Count > 0 ? AIChoiceTails.NearEnemy(o.enemies[0].id.ToString(), o.enemies[0].dist) : "";
            string threat = AIChoiceTails.Threat(aware, held);
            string peek = null;
            foreach (var c in candidates)
            {
                if (c.kind == "eat")
                {
                    if (AIChoiceTails.Heals(c.desc)) c.desc += hp;   // F_eatHp
                    c.desc += near;                                   // F_eatRisk
                }
                else if (AIChoiceTails.FightKind(c.kind, c.key)) c.desc += hp;   // F_hpFight
                if (AIChoiceTails.ThreatKind(c.kind)) c.desc += threat;          // F_threat
                if (AIChoiceTails.ListPeekTarget(c.kind, c.desc))                // F_listPeek
                {
                    if (peek == null) { string gi = AIChoiceTails.ListGoalItem(Goal.Text, Goal.kind == GoalKind.Gather); peek = AIChoiceTails.ListPeek(AIExpedition.InsideCounts(), gi, AIExpedition.TravelGoalWays(gi)); }
                    c.desc += peek;
                }
                if (!string.IsNullOrEmpty(c.factTail)) { c.desc += c.factTail; c.factTail = ""; }
            }
        }
        catch (Exception e)
        {
            AIPlayerSpikeMod.LogError("brain: choice tails failed", e);
            foreach (var c in candidates) if (!string.IsNullOrEmpty(c.factTail)) { c.desc += c.factTail; c.factTail = ""; }
        }
    }

    // 2026-11-08 목표 계층 2단계 (AIFieldChoices): with a goal, gathering that gives neither the step's items nor an unfilled
    // secondary goal (nor food while hungry with none in the bag), "wait" and the menus a goal never uses are left out;
    // the kept gathering says which goal it serves. The rule is Core (core-tests FC); this maps the candidates to it.
    // Tree-only (2026-11-08 user decision; AIFieldChoices.TreeOnly): with the gather/move list open, the life list open or
    // the bag menu active, only that tree's entries stay (nav entries and leaves: AIExpedition marks its leaves treeEntry,
    // life leaves carry c.life, bag entries are inventory_menu / c.inventory), plus the combat options in combat and
    // eating in the hunger danger band. The running body action goes on (no option stops it). 검수 F2: a healing eat of the
    // combat options goes to the rule as kind "heal" (a combat survival option in combat, not only a hunger eat).
    private static List<AICandidate> TreeOnly(AIObservation o, List<AICandidate> candidates)
    {
        try
        {
            bool exp = AIExpedition.Active, life = AILife.Cursor.Open, bag = AIInventoryMenu.Active;
            if (!exp && !life && !bag) return candidates;
            var rows = new List<(string kind, string key, string tree)>(candidates.Count);
            foreach (var c in candidates)
            {
                string tree = c.kind == "expedition_nav" || c.treeEntry ? "exp" : c.kind == "life_nav" || c.life != null ? "life"
                    : c.kind == "inventory_menu" || c.inventory != null ? "bag" : "";
                rows.Add((c.combatHeal && c.kind == "eat" ? AIFieldChoices.HealKind : c.kind ?? "", c.key ?? "", tree));
            }
            string removed = AIFieldChoices.TreeOnly(rows, exp, life, bag, _inCombat, o.hunger, out bool[] keep);
            var kept = new List<AICandidate>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++) if (keep[i]) kept.Add(candidates[i]);
            if (removed != "") AIPlayerSpikeMod.Log($"BRAIN: tree open ({(exp ? "gather/move list " : "")}{(life ? "life list " : "")}{(bag ? "bag menu" : "")}) left out: {removed}");
            return kept.Count > 0 ? kept : candidates;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("brain: tree-only refinement failed", e); return candidates; }
    }

    // 실기 D7 (2026-11-09 user decision; Core/AIAvoidZones): a move / goal option whose destination is inside a zone the
    // upper LLM set ("avoid") is left out while another way remains; else it stays and says the zone's why. Combat options
    // and the rest are not judged (AIAvoidRules.Judged).
    private static List<AICandidate> AvoidZones(List<AICandidate> candidates)
    {
        try
        {
            var zones = AIPlanner.AvoidZonesNow();
            if (zones.Count == 0) return candidates;
            var rows = new List<AvoidRow>(candidates.Count);
            foreach (var c in candidates)
                rows.Add(new AvoidRow { kind = c.kind ?? "", label = c.targetLabel ?? "", hasTile = c.hasTile, x = c.tile.x, y = c.tile.y, progress = c.progress });
            string log = AIAvoidRules.Apply(rows, zones);
            if (log == "") return candidates;
            var kept = new List<AICandidate>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++)
            {
                if (rows[i].removed) continue;
                if (rows[i].note != "") candidates[i].desc += rows[i].note;
                kept.Add(candidates[i]);
            }
            AIPlayerSpikeMod.Log($"BRAIN: {log}");
            return kept;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("brain: avoid-zone refinement failed", e); return candidates; }
    }

    // F1 (독립 검수 2026-11-09, 재실기 #506-#536): the lists' held "open" entries (N3 look memory) against the whole offered
    // set. Under "기지 상자에 CopperBar 보관" the life list and the bag menu were the only ways to the goal; both held left
    // eating and exploring. A held entry stays (with its "최근 N초 전에 펼쳐 봄 … 고른 것 없이 닫음" note) when its list holds
    // a way that fits the goal (life: the goal's branch; bag: a bag goal and its item; gather/move: visible goal targets
    // only in the list) or when no other offered choice moves the goal (progress); without a goal the hold applies.
    private static List<AICandidate> ListOpenHolds(World server, Entity player, List<AICandidate> candidates)
    {
        try
        {
            if (!candidates.Exists(c => c.heldOpen)) { S._listHoldLogged = ""; return candidates; }
            var rows = new List<(bool held, bool fitsGoal, bool progress, string name)>(candidates.Count);
            bool expFit = false;
            // 3차 실기 (B, t1415-1479): the gather/move list fits the goal only while it holds a goal target that may still be
            // offered (known dead ends left out) and the last look did not show that way and leave it unchosen
            if (Goal.IsReal && candidates.Exists(c => c.heldOpen && c.kind == "expedition_nav")) expFit = AIExpedition.GoalWayInList && !AIExpedition.GoalLookedAndLeft;
            foreach (var c in candidates)
            {
                bool fits = c.kind == "expedition_nav" ? expFit : c.listFitsGoal;
                string name = c.kind == "life_nav" ? "생활 목록" : c.kind == "inventory_menu" ? "가방 메뉴" : c.kind == "expedition_nav" ? "채집·이동 목록" : c.kind;
                rows.Add((c.heldOpen, fits, c.progress, name));
            }
            string log = ListBrowseMemory.Apply(rows, Goal.IsReal, out bool[] keep);
            if (AIInputTrim.LogChanged(ref S._listHoldLogged, log)) AIPlayerSpikeMod.Log($"BRAIN: list open after a look closed without a choice ({Goal.kind}): {log}");
            var kept = new List<AICandidate>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++) if (keep[i]) kept.Add(candidates[i]);
            return kept;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("brain: list hold failed", e); return candidates; }
    }

    // The goal as the field refinement sees it (RefineForGoal; F1 uses its visible goal targets inside the gather/move list).
    private static FieldGoal FieldGoalNow(World server, Entity player)
    {
        // 반복오류 B: the step's item counts for the gathering rule only when having it completes the step (AIFieldChoices.GoalItemGathered)
        var g = new FieldGoal { kind = Goal.kind, item = Goal.IsReal && Goal.item != ObjectID.None ? AIFieldChoices.GoalItemFor(Goal.kind, Goal.item.ToString()) : "",
            foodNeed = S._foodNeedNow, lifeOpen = AILife.Cursor.Open, bagMenuActive = AIInventoryMenu.Active };
        foreach (var w in S._wantedNow) g.wanted.Add(w.ToString());
        foreach (var kv in S._prepForNow) g.prepFor[kv.Key.ToString()] = kv.Value.ToString();   // 선택지 사실 결함 ⑨
        foreach (var x in AIPlanner.ExtraGoalsNow(server, player)) if (!x.Filled) g.extra.Add((x.Item, x.Have, x.Count));
        foreach (var h in AIExpedition.HiddenVisibleItems) g.hiddenVisible.Add(h);   // review 고칠 것-1
        return g;
    }

    private static List<AICandidate> RefineForGoal(World server, Entity player, List<AICandidate> candidates)
    {
        try
        {
            var g = FieldGoalNow(server, player);
            try { g.bagFull = !AIBody.BagHasRoomFor(server, player, Goal.IsReal ? Goal.item : ObjectID.None); } catch { }   // review 작은 것 5
            var fl = new List<FieldChoice>(candidates.Count);
            foreach (var c in candidates)
            {
                // review 막음-2: products from what the builder knows (gives), then group resources, then the item / product
                bool remembered = (c.targetLabel ?? "").StartsWith(AIFieldChoices.RememberedOreLabel);
                bool visibleGoalWalk = c.kind == "dig" && (c.targetLabel ?? "").StartsWith("보이는 채집 대상 ");
                List<string> gives = c.gives?.ConvertAll(x => x.ToString());
                List<string> res = null;
                if (c.resources != null && c.resources.Length > 0)
                {
                    res = new List<string>();
                    foreach (var r in c.resources) { string it = r.Split('@')[0]; if (AIGoals.TryItemPublic(it, out ObjectID rid, out _) && !res.Contains(rid.ToString())) res.Add(rid.ToString()); }
                }
                string single = "";
                if ((gives == null || gives.Count == 0) && (res == null || res.Count == 0) && (Array.IndexOf(AIFieldChoices.GatherKinds, c.kind ?? "") >= 0 || remembered))
                {
                    ObjectID id = c.itemId;
                    if (id == ObjectID.None && c.kind != "dig") { try { id = AIGathering.ProductOf(server, c); } catch { } }
                    single = id == ObjectID.None ? "" : id.ToString();
                }
                fl.Add(AIFieldChoices.Describe(c.kind, c.key, c.desc, remembered, visibleGoalWalk, gives, res, single, c.progress, c.hungerFood,
                    p => { try { return AIGoals.TryItemPublic(p, out ObjectID pid, out _) && AIFood.HungerAdd(server, pid, 0) > 0; } catch { return false; } }));
                fl[fl.Count - 1].blocker = c.pathBlocker;   // D16
            }
            GatherHandOffMark(server, player, candidates, fl);   // 채집결함고침 2 (실기 15 Q2): the off-goal ore rows Compose kept direct for Q2 are not left out here
            string removed = AIFieldChoices.Refine(fl, g);
            var kept = new List<AICandidate>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++) if (!fl[i].removed) { candidates[i].desc = fl[i].desc; kept.Add(candidates[i]); }
            if (removed != "") AIPlayerSpikeMod.Log($"BRAIN: goal choices ({Goal.kind} {g.item}) left out: {removed}");
            return kept;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("brain: goal choice refinement failed", e); return candidates; }
    }

    // This is the public choice surface. Existing base/craft/farm skills keep their internal preparation work, while
    // ordinary per-item inventory leaves use the inventory tree. Fully specified life-bound storage is a
    // separately approved direct consumer, and an open life view owns its own lossless navigation.
    private static List<AICandidate> InventoryChoiceSurface(World server, Entity player, AIObservation observation, List<AICandidate> ordinary)
    {
        using var section = AIFrameProf.S("cand.compose.inv");   // 모드성능2 R0
        if (AILife.BlocksInventoryView(server, player)) return ordinary;
        // 전투 판단지연 ①: a trimmed combat build (the bag menu closed) — the menu entries and the bag kinds this removes are all
        // dropped by the combat surface
        if (S._cmTrimmed && !AIInventoryMenu.Active) return ordinary;
        AIBase.SealNeeds();   // 상자 트리: what this build's features wanted from chests is said on the bag tree's steps
        var menu = AIInventoryMenu.Candidates(server, player, observation, AIBody.Current?.Key ?? "");
        bool active = AIInventoryMenu.Active;
        bool danger = observation.enemies.Exists(e => e.dist <= Settings().combatRange && !AIEdge.LastAssessedCannotCome(e.entity));
        ordinary.RemoveAll(c => c.kind == "inventory_menu" || c.life == null && (c.kind == "inventory" || c.kind == "store" || c.kind == "take" && c.targetLabel != AIChestSort.StoredChestTakeLabel) || active && !InventoryMenuControl(c, danger, observation.enemies.Exists(e => e.entity == c.entity)));
        // the goal chest's direct errand (the chest the store / take named; added behind the build's failure marks): its failures
        // said, never left out (AIWayLayer.Choices.NamedNote)
        foreach (var c in menu) if (AIInventoryMenu.IsGoalChestDirect(c)) c.desc += AIWayLayer.Choices.NamedNote(c.kind, c.key);
        ordinary.AddRange(menu);
        // 가방상자 실기5 고칠 것 4: the goal chest's direct errand (a store / take goal naming its chest) leads the choices (검수 B-1:
        // after the combat options)
        AIFieldChoices.LeadAfterCombat(ordinary, AIInventoryMenu.IsGoalChestDirect, c => AIFieldChoices.IsCombat(c.kind, c.key) || c.combatHeal);
        for (int i = 0; i < ordinary.Count; i++) ordinary[i].value = AIRequestText.Value(i);
        return ordinary;
    }
    private static bool InventoryMenuControl(AICandidate candidate, bool danger, bool enemyTarget)
    {
        switch (candidate.kind)
        {
            case "continue": case "stop_action": case "finish_goal": case "request_plan": case "eat": return true;
            case "dig": return danger && enemyTarget; // the existing route to a threatening enemy, not another goal's dig
            case "attack": case "attacknow": case "away": case "retreat":
            case "hit": case "approach": case "hold": case "step": case "combo": case "doorclose": return danger;
            default: return false;
        }
    }

    // ---- refactor S6a: assembly recorder (test switch decisionlog.on only). What the final assembly of BuildCandidates
    // (regroup, set choice, body filter, failure marks, limit, wait, values) gets and gives, written to the decision log as
    // ASM-IN / ASM-OUT lines, so the Unity-free assembler (S6b) can be replayed offline against the old code. It only reads
    // values the build already has; the two RemoveAll predicates record what they evaluated (AsmNote) and call nothing more
    // (review F10: no extra PlanC). Candidate ids follow object identity (the same object in two lists has one id).
    private static int _asmBuilds;
    private sealed class AsmRec
    {
        public int Build, Depth; public float Tnow0, Tnow = -1f;
        public readonly Dictionary<AICandidate, int> Ids = new Dictionary<AICandidate, int>();
        public readonly Dictionary<int, bool> BodyCan = new Dictionary<int, bool>(), Doable = new Dictionary<int, bool>();
        public int Id(AICandidate c) { if (!Ids.TryGetValue(c, out int i)) { i = Ids.Count + 1; Ids[c] = i; } return i; }
    }
    private static bool AsmNote(AsmRec asm, Dictionary<int, bool> into, AICandidate c, bool value)
    {
        if (asm != null) into[asm.Id(c)] = value;
        return value;
    }
    private static string AsmF(float f) => f.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    private static string AsmList(AsmRec asm, List<AICandidate> l)
    {
        var parts = new List<string>();
        foreach (var c in l) parts.Add($"{{\"id\":{asm.Id(c)},\"kind\":{ExpJson.S(c.kind)},\"key\":{ExpJson.S(c.key)},\"desc\":{ExpJson.S(c.desc)},\"progress\":{(c.progress ? "true" : "false")},\"comesByItself\":{(c.comesByItself ? "true" : "false")}}}");
        return "[" + string.Join(",", parts) + "]";
    }
    private static void AsmIn(AsmRec asm, AIObservation o, AISkill cur, string curKey, bool free, bool canMine, bool canFight, string noMine, string noFight, HashSet<AICandidate> foodPicks,
        List<AICandidate> lCont, List<AICandidate> lFollow, List<AICandidate> lEnemy, List<AICandidate> lCombat, List<AICandidate> lCraft, List<AICandidate> lLife,
        List<AICandidate> lMine, List<AICandidate> lDig, List<AICandidate> lRemember, List<AICandidate> lItem, List<AICandidate> lExplore, List<AICandidate> lDigExplore, List<AICandidate> lOther, List<AICandidate> lBrute, List<AICandidate> lDoor, List<AICandidate> lEdge, bool combat, bool prefetch)
    {
        var sb = new StringBuilder();
        sb.Append($"{{\"b\":{asm.Build},\"depth\":{asm.Depth},\"goal\":{ExpJson.S(Goal.kind.ToString())},\"free\":{(free ? "true" : "false")},\"closeFight\":{(CloseFight(o) ? "true" : "false")},\"closeFightOff\":{(AITestSwitches.CloseFightOff ? "true" : "false")}");
        sb.Append($",\"cur\":{ExpJson.S(cur == null ? "" : cur.GetType().Name)},\"curKey\":{ExpJson.S(curKey)},\"prefetch\":{(prefetch ? "true" : "false")}");
        var near = o.enemies.FindAll(x => x.dist <= 6f);
        sb.Append($",\"near6\":{near.Count},\"enemy0\":{ExpJson.S(o.enemies.Count > 0 ? o.enemies[0].id.ToString() : "")},\"enemy0Dist\":{ExpJson.S(o.enemies.Count > 0 ? $"{o.enemies[0].dist:F1}" : "")}");
        sb.Append($",\"canMine\":{(canMine ? "true" : "false")},\"canFight\":{(canFight ? "true" : "false")},\"noMine\":{ExpJson.S(noMine)},\"noFight\":{ExpJson.S(noFight)},\"tnow0\":{AsmF(asm.Tnow0)}");
        sb.Append(",\"lists\":{");
        sb.Append("\"cont\":").Append(AsmList(asm, lCont)).Append(",\"follow\":").Append(AsmList(asm, lFollow)).Append(",\"enemy\":").Append(AsmList(asm, lEnemy));
        sb.Append(",\"combat\":").Append(AsmList(asm, lCombat)).Append(",\"craft\":").Append(AsmList(asm, lCraft)).Append(",\"life\":").Append(AsmList(asm, lLife));
        sb.Append(",\"mine\":").Append(AsmList(asm, lMine)).Append(",\"dig\":").Append(AsmList(asm, lDig)).Append(",\"remember\":").Append(AsmList(asm, lRemember));
        sb.Append(",\"item\":").Append(AsmList(asm, lItem)).Append(",\"explore\":").Append(AsmList(asm, lExplore)).Append(",\"digExplore\":").Append(AsmList(asm, lDigExplore)).Append(",\"other\":").Append(AsmList(asm, lOther));
        sb.Append(",\"brute\":").Append(AsmList(asm, lBrute));   // combat stage 2 (absent in older records = empty)
        sb.Append(",\"door\":").Append(AsmList(asm, lDoor)).Append(",\"edge\":").Append(AsmList(asm, lEdge)).Append('}');   // review F1 / F4 (absent in older records = empty)
        sb.Append($",\"combat\":{(combat ? "true" : "false")},\"combatMax\":{Settings().combatMaxCandidates}");
        var fp = new List<string>(); foreach (var c in foodPicks) fp.Add(asm.Id(c).ToString());
        sb.Append(",\"foodPicks\":[").Append(string.Join(",", fp)).Append(']');
        var lf = new List<string>(); foreach (var x in S._left) lf.Add($"{{\"key\":{ExpJson.S(x.key)},\"t\":{AsmF(x.t)}}}");
        sb.Append(",\"left\":[").Append(string.Join(",", lf)).Append("]}");
        AITestSwitches.Write($"ASM-IN #{asm.Build} {sb}");
    }
    private static void AsmOut(AsmRec asm, List<AICandidate> list, int noBody)
    {
        var sb = new StringBuilder();
        var items = new List<string>();
        foreach (var c in list) items.Add($"{{\"id\":{asm.Id(c)},\"kind\":{ExpJson.S(c.kind)},\"key\":{ExpJson.S(c.key)},\"value\":{ExpJson.S(c.value)},\"desc\":{ExpJson.S(c.desc)}}}");
        string Map(Dictionary<int, bool> m) { var p = new List<string>(); foreach (var kv in m) p.Add($"\"{kv.Key}\":{(kv.Value ? "true" : "false")}"); return "{" + string.Join(",", p) + "}"; }
        sb.Append($"{{\"b\":{asm.Build},\"tnow\":{AsmF(asm.Tnow)},\"setLog\":{ExpJson.S(_setLog)},\"skipped\":{ExpJson.S(_skippedNote)},\"noBody\":{noBody},\"blockNote\":{ExpJson.S(_blockNote)}");
        sb.Append(",\"bodyCan\":").Append(Map(asm.BodyCan)).Append(",\"doable\":").Append(Map(asm.Doable));
        sb.Append(",\"list\":[").Append(string.Join(",", items)).Append("]}");
        AITestSwitches.Write($"ASM-OUT #{asm.Build} {sb}");
    }

    // Walkable tiles in view connected to the AI's tile (objects such as doors are not seen by this flood).
    // Objects with a collider (the core, wires, plants, stations) block their footprint tiles (AIObjects).
    // BFS steps from the AI's tile for every tile of the last ReachableInView (walk length of an in-view walk target)
    private static Dictionary<int2, int> _reachDist => BC._reachDist;
    private static HashSet<int2> ReachableInView(AITileReader tr, AIObservation o, int2 me, HashSet<int2> objBlocked)
        => AIWayLayer.Cell.ReachInView(tr, o.pos, me, objBlocked, _reachDist);

    private static HashSet<(int x, int y)> ReachableInViewDoors(AITileReader tr, AIObservation o, int2 me, HashSet<int2> objBlocked)
        => AIWayLayer.Cell.ReachInViewDoors(tr, o.pos, me, objBlocked);
}
