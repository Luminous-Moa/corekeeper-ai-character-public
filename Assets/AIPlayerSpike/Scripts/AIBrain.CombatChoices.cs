// 전투 선택지정비 (2026-11-09; session 코어키퍼-AI-캐릭터, work/2026-11/2026-11-09-전투선택지정비/agreement.md): the combat
// mode and its choice surface.
//  - CombatModeObserve: every reading of "is there a combat threat now" (the premise watch, the idle watch, the build) goes
//    through the mode (AICombatMode.Step): it starts on the entry rule only (검수 고칠 것 3), a hit keeps it, it ends after 3 s
//    without threat and hit or at once when every foe is seen dead (agreement 4), with
//    or without a goal. _inCombat is the mode, so the re-decision, the preparation restart (D1: only when the mode flips) and
//    the chest mode follow it. Entering closes the open lists and menus (the surface is the combat one).
//  - CombatOnly (after every composing stage of BuildCandidateSteps): in the mode only combat choices stay
//    (AICombatMode.Keep); the running combat action is first under its own name; the chase attack is named by its effect;
//    hit-and-move (fight) and open-ended moves (move) are added; the held weapon decides the attack options and the other
//    kind is a wield option (the code never picks a weapon); one goal walk stays as "목표 쪽으로 빠져나가기"; each option
//    ends with the attack-tell facts where it ends up (AIAttackTell).
//  - The decision log: COMBAT-CHOICE per answer in the mode (category, whether an attack tell was up, what ran) and the
//    per-combat category counts at COMBAT end (Tools/combat-choice-tally.mjs reads both).
using System;
using System.Collections.Generic;
using System.Text;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

internal interface ICombatBuild
{
    World Server { get; }
    Entity Player { get; }
    AIObservation Obs { get; }
    bool Prefetch { get; }
    AISkill Cur { get; }
    string CurKey { get; }
    bool InCombat { get; set; }
    bool Trim { get; set; }
    bool KeepTargets { get; set; }
    bool GatherOre { get; }
    List<ObjectID> Wanted { get; }
    string WeaponNote { get; }
    SeenEnemy Brute { get; }
    List<(string id, float dist)> Aware { get; }
    bool MenuEmpty { get; set; }
    void SurfaceFailed();
    List<(float x, float y)> WayOf(string key);
    string BruteFacts(V2 dest, float seconds, string label, out string code, float delay = -1f, bool chase = false);
}

internal static class AICombatChoices
{
    private sealed class State
    {
        public bool On;
        public float Last = -99f;
        public string Why = "";
        public int N;
        public readonly Dictionary<string, int> Cats = new Dictionary<string, int>();
        public int TellPicks, TellMoves, Choices;
        public readonly HashSet<Entity> Foes = new HashSet<Entity>(), Killed = new HashSet<Entity>();
        public float AllKilledAt = -99f;
        public string BlockKinds = "";
        public float BlockSince = -1f;
        public readonly HashSet<Entity> Aware = new HashSet<Entity>(), PostFoes = new HashSet<Entity>();
        public float PostAt = -99f;
        public string Input = "", Logged = "";
    }

    private static readonly Dictionary<AIAgent, State> _states = new Dictionary<AIAgent, State>();
    private static State S => StateOf(AIAgent.Cur);
    private static State StateOf(AIAgent a) { if (!_states.TryGetValue(a, out var s)) _states[a] = s = new State(); return s; }

    internal static bool On => S.On;
    internal static int N => S.N;
    internal static float AllKilledAt => S.AllKilledAt;
    internal static string Input => S.Input;
    internal static string Why => S.Why;
    internal static float BlockSince => S.BlockSince;

    internal static void ResetBlock() { var s = S; s.BlockKinds = ""; s.BlockSince = -1f; }

    // The mode's step for one reading of the threat (threat: the entry rule's answer of this reading).
    internal static bool Observe(World server, bool threat, float now, string where)
    {
        var s = S;
        bool hurt = AIVitals.HurtRecently(AIBaseGuard.HurtSeconds, now);
        // agreement 4: the mode's foes (every enemy that was a combat threat in it) and which of them were seen dead
        if (!s.On) { s.Foes.Clear(); s.Killed.Clear(); }
        if (s.On || threat) AIEdge.ThreatEntitiesSince(now - 0.6f, s.Foes);
        try
        {
            var em = server.EntityManager;
            foreach (var f in s.Foes) if (!s.Killed.Contains(f) && AITargetEnd.How(em, f, 0, out _) == SkillEnd.Killed) s.Killed.Add(f);
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("combat mode: foe death read failed", e); }
        bool allKilled = AICombatMode.AllKilled(s.Foes.Count, s.Killed.Count);
        var ev = AICombatMode.Step(ref s.On, ref s.Last, threat, hurt, now, allKilled);
        AIInventory.SetCombat(s.On);   // 7-실기2분석 B5: the combat-chosen weapon is read only in the mode
        if (ev == CombatModeEvent.Exited || ev == CombatModeEvent.ExitedAllKilled) PostExitBegin(now);   // F7
        if (ev == CombatModeEvent.ExitedAllKilled)
        {
            s.AllKilledAt = now;
            AIPlayerSpikeMod.Log($"COMBAT MODE #{s.N} exit ({where}): 모두 처치 — every foe of this combat seen dead ({s.Killed.Count}), no other threat, no hit: ended at once; choices {s.Choices} [{CatText()}], with an attack tell up {s.TellPicks} (of which moves {s.TellMoves})");
        }
        if (ev == CombatModeEvent.Entered)
        {
            s.N++;
            string entry = AIEdge.ThreatWhyNow(2f);
            s.Why = threat ? (entry == "" ? "전투 위협" : entry) : "맞음";
            s.Cats.Clear(); s.TellPicks = 0; s.TellMoves = 0; s.Choices = 0;
            s.Aware.Clear(); s.PostFoes.Clear(); s.PostAt = -99f;   // F7: a new combat
            AIPlayerSpikeMod.Log($"COMBAT MODE #{s.N} enter ({where}): {s.Why}{(hurt ? " (hit just now)" : "")} — combat choices only until {AICombatMode.QuietSeconds:F0} s without a threat or a hit");
            CloseViewsForCombat();
        }
        else if (ev == CombatModeEvent.Exited)
            AIPlayerSpikeMod.Log($"COMBAT MODE #{s.N} exit ({where}): 3초 조용함 — no combat threat and no hit for {AICombatMode.QuietSeconds:F0} s; choices {s.Choices} [{CatText()}], with an attack tell up {s.TellPicks} (of which moves {s.TellMoves})");
        return s.On;
    }

    // The self-defence episode ended by itself (same rule): the mode ends with it so they never disagree.
    internal static void End(string why)
    {
        if (!S.On) return;
        S.On = false;
        AIInventory.SetCombat(false);
        PostExitBegin(Time.realtimeSinceStartup);   // F7
        AIPlayerSpikeMod.Log($"COMBAT MODE #{S.N} exit ({why}); choices {S.Choices} [{CatText()}], with an attack tell up {S.TellPicks} (of which moves {S.TellMoves})");
    }

    // 결함 4 (2026-11-16, work/2026-11/2026-11-16-base14g-전투결함조사.md 4-6 안 A): the brain tick does not run this frame
    // (AIBrain.Tick: AITestControl.BlocksBrain — hold, a test teleport on its way, an arena return —, or down; the detonation
    // lock notes itself where it is put on, AIDetonate.Lock, as the tick only returns while AIDetonate.Locked)
    internal static void BrainBlocked(string kind, float now)
    {
        var s = S;
        if (s.BlockSince < 0f) s.BlockSince = now;
        s.BlockKinds = AICombatMode.BlockKinds(s.BlockKinds, kind);
    }

    // 결함 4: the first frame the brain runs again (still down: at the stand-up). Nobody read the mode's 3 s quiet during the
    // block, so the fight that is on closes when the last threat or hit it saw is QuietSeconds or more ago
    // (AICombatMode.CloseAfterBlock) — with the no-goal self-defence episode, which ends with the mode as at its own end. The
    // combat script's hook then sees the mode off (its round line, the hand-back) and a threat now opens a new fight: a new
    // number and the safety valve / engage looked at again for it (CombatScriptState.BeginFight). A shorter block keeps the
    // fight, as the unblocked rule would.
    internal static void AfterBlock(World server, Entity player, float now)
    {
        var s = S;
        var em = server.EntityManager;
        if (em.HasComponent<HealthCD>(player) && em.GetComponentData<HealthCD>(player).health <= 0) return;   // still down: kept for the stand-up
        string kinds = s.BlockKinds; float blocked = now - s.BlockSince;
        s.BlockKinds = ""; s.BlockSince = -1f;
        // 검수 중-A: the detonation lock lets the body be hit — such a hit keeps the fight (AICombatMode.AfterBlock); a test block does not
        float hurtAt = AIVitals.LastHurtAt, sdLast = AIBrain._sdLastThreat;
        var close = AICombatMode.AfterBlock(s.On, ref s.Last, AIBrain._sd, ref sdLast, kinds, hurtAt, now, out float last);
        AIBrain._sdLastThreat = sdLast;
        if (close == AICombatMode.BlockClose.None) return;
        if (close == AICombatMode.BlockClose.Kept)
        {
            if (s.On) AIPlayerSpikeMod.Log($"COMBAT MODE #{s.N} kept after the brain block — {kinds} {blocked:F1}s: last threat or hit {now - last:F1}s ago{(AICombatMode.BlockSeesHits(kinds) && hurtAt >= last ? " (a hit during the block)" : "")}, under {AICombatMode.QuietSeconds:F0} s");
            return;
        }
        string why = $"두뇌 멈춤 뒤 — {kinds} {blocked:F1}초, 마지막 위협·피격 {now - last:F1}초 전";
        AIBrain.CombatTrack(now, false, "두뇌 멈춤 뒤");   // 검수 낮-7: the measure's COMBAT #k ends with the fight (a fight opened right after is a new one)
        if (AIBrain._sd)
        {
            // 검수 낮-4: the episode's own end does the rest (no pending issue, a fight action left running with no goal stopped softly)
            AIPlayerSpikeMod.Log($"SELF-DEFENCE #{AIBrain._sdEpisodes} end ({why}): the episode ends with the fight; a threat now starts a new one");
            AIBrain.SelfDefenceEnd(server, player, now, "두뇌 멈춤 뒤", why, "자기 방어 끝: 두뇌 멈춤 뒤 위협 없음(목표 없음)");
            return;
        }
        AIBrain._inCombat = false;
        End(why);
    }

    // 전투-근접결함 F7: the mode ended — the enemies that targeted this AI in it (not seen dead) become "방금까지 싸운 적"
    private static void PostExitBegin(float now)
    {
        var s = S;
        s.PostFoes.Clear();
        foreach (var e in s.Aware) if (!s.Killed.Contains(e)) s.PostFoes.Add(e);
        s.PostAt = now;
        s.Aware.Clear();
    }

    private static string CatText()
    {
        var parts = new List<string>();
        foreach (var kv in S.Cats) parts.Add($"{kv.Key} {kv.Value}");
        return string.Join(", ", parts);
    }

    // Entering the mode: the gather/move list, the bag menu and the life list close (a chest errand closes its own chest).
    private static void CloseViewsForCombat()
    {
        bool any = false;
        try { if (AIExpedition.Active) { AIExpedition.CloseList(); any = true; } } catch (Exception e) { AIPlayerSpikeMod.LogError("combat mode: closing the gather/move list failed", e); }
        try { if (AIInventoryMenu.Active) { AIInventoryMenu.Reset("전투 모드: 가방 선택을 닫음"); any = true; } } catch (Exception e) { AIPlayerSpikeMod.LogError("combat mode: closing the bag menu failed", e); }
        try { if (AILife.Cursor.Open) { AILife.LeaveNavigation(); any = true; } } catch (Exception e) { AIPlayerSpikeMod.LogError("combat mode: closing the life list failed", e); }
        if (any) AIPlayerSpikeMod.Log("COMBAT MODE: open lists / menus closed for the combat choices");
    }

    // One answer chosen in the mode (the request's options carry combatCat / tellNote).
    internal static void ChoiceLog(AICandidate chosen)
    {
        if (chosen == null || string.IsNullOrEmpty(chosen.combatCat)) return;
        var s = S;
        s.Choices++;
        s.Cats.TryGetValue(chosen.combatCat, out int n); s.Cats[chosen.combatCat] = n + 1;
        bool tell = !string.IsNullOrEmpty(chosen.tellNote);
        bool moveLike = chosen.kind == "move" || chosen.kind == "fight" || chosen.kind == "away" || chosen.kind == "retreat" || chosen.escape;
        if (tell) { s.TellPicks++; if (moveLike) s.TellMoves++; }
        var cur = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current.Key : "-";
        AIPlayerSpikeMod.Log($"COMBAT-CHOICE #{AIBrain.CurrentReqId} cat={chosen.combatCat} kind={chosen.kind} key={chosen.key} running={cur} tell={(tell ? "yes" : "no")}{(tell ? " [" + AIBrain.Trim(chosen.tellNote, 170) + "]" : "")}");
    }

    // ---- 전투-근접결함 F7: after a combat mode (15 s), the enemies that targeted this AI in it and are alive in view: one input
    // line (BuildInput, after "전투 상황:") and per-foe facts at the end of every walk option whose head is known (continue
    // too). No new path search: a way is the build's cached plan to the head tile when there is one, else the straight line.
    internal static List<AICandidate> PostExitFacts(World server, Entity player, AIObservation o, List<AICandidate> candidates, ICombatBuild b = null)
    {
        AIBrain.BC._postExitLine = "";
        float now = Time.realtimeSinceStartup;
        if (!AIPostExit.Active(S.On, now, S.PostAt) || S.PostFoes.Count == 0) return candidates;
        try
        {
            float2 me = o.pos.xz;
            var foes = new List<PostFoe>();
            foreach (var e in o.enemies)   // nearest first
            {
                if (!S.PostFoes.Contains(e.entity) || e.health <= 0) continue;
                bool mine = false; try { mine = AIEdge.TargetsMe(server, e.entity, player); } catch (Exception) { }
                var r = AIEdge.ReachOf(server, player, AIEdge.EnemyTile(server, e.pos), e.id, e.entity);   // the game's reach (the known way IsCombatThreat reads)
                foes.Add(new PostFoe { name = e.id.ToString(), x = e.pos.x, y = e.pos.z, d = e.dist, since = now - S.PostAt, targetsMe = mine,
                    breaker = r.breaker, walkWay = r.known && r.walks, steps = r.known && r.walks ? r.steps : 0 });
                if (foes.Count >= AIPostExit.MaxFoes) break;
            }
            if (foes.Count == 0) return candidates;
            AIBrain.BC._postExitLine = AIPostExit.Line(foes, me.x, me.y);
            var em = server.EntityManager;
            foreach (var c in candidates)
            {
                if (!AIPostExit.WalkKind(c.kind)) continue;
                // re-review blocker: the head must be known — an expedition resume walks the suspended option (its tile /
                // entity), an option with neither a tile nor an entity has none (no fact rather than one toward (0,0))
                var t = AIExpedition.Resolve(c) ?? c;
                float2? head = null;
                if (c.kind == "continue")
                {
                    if (AIBrain.BC._curMoveTo.HasValue) head = (float2)AIBrain.BC._curMoveTo.Value;
                    else if (AIHeading.KeyTile(c.key, out int kx, out int ky)) head = new float2(kx, ky);
                }
                else if (t.entity != Entity.Null && em.Exists(t.entity) && em.HasComponent<Unity.Transforms.LocalTransform>(t.entity)) head = em.GetComponentData<Unity.Transforms.LocalTransform>(t.entity).Position.xz;
                else if (!t.tile.Equals(default(int2))) head = (float2)t.tile;
                if (!head.HasValue || math.distance(me, head.Value) <= AIPostExit.InPlace) continue;   // unknown, or work in place (adjacent mining)
                List<(float x, float y)> way = b != null && b.WayOf(c.key) is List<(float x, float y)> bw ? bw : CachedWay(me, head.Value);
                bool straight = way == null;
                if (straight) way = AIPostExit.StraightWay(me.x, me.y, head.Value.x, head.Value.y);
                string facts = AIPostExit.OptionFacts(way, me.x, me.y, foes, straight);
                if (facts == "") continue;
                c.desc = AIPostExit.WithoutToward(c.desc) + facts;   // one heading phrase per option: the per-foe facts replace the general one
            }
        }
        catch (Exception ex) { AIPlayerSpikeMod.LogError("post-combat facts failed (the options go out without them)", ex); AIBrain.BC._postExitLine = ""; }
        return candidates;
    }
    // the build's cached plan to the tile (no search): its path after the AI's position, or null
    private static List<(float x, float y)> CachedWay(float2 me, float2 head)
    {
        var plans = AIBrain.CurrentPlans;
        int2 t = (int2)math.round(head);
        long k = ((long)t.x << 32) ^ (uint)t.y;
        TunnelPlan p = null;
        if (plans.TryGetValue(k, out var c) && c.plan != null) p = c.plan;
        else if (plans.TryGetValue(AIBrain.WalkOnlyKey(k), out var w) && w.plan != null) p = w.plan;
        if (p == null || p.path.Count == 0) return null;
        var l = new List<(float x, float y)>();
        foreach (var q in p.path) { if (math.distance((float2)q, me) < 0.4f) continue; l.Add((q.x, q.y)); if (l.Count >= AIPostExit.Span) break; }
        return l.Count > 0 ? l : null;
    }

    // ---- the surface
    internal static List<AICandidate> CombatOnly(World server, Entity player, AIObservation o, ICombatBuild b, List<AICandidate> candidates)
    {
        if (!S.On) { S.Input = ""; return candidates; }
        try { return CombatMenu(b, candidates); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("combat mode: choice surface failed (the full set goes out)", e); b.SurfaceFailed(); return candidates; }   // 검수 S1: a trimmed build is made again untrimmed
    }

    // 재확인 4 R8: at the start of a build in combat (the mode on, or a combat threat read within the last second), the
    // weapon in the real hand becomes the chosen weapon before Enemies / Brute write any attack fact (FightNote's hits and
    // time, the weapon note) or AICombatOptions builds the secondary / summon options — all of this build follows the hand
    internal static void HandWeaponFirst(ICombatBuild b)
    {
        if (!(S.On || AIEdge.ThreatWhyNow(1f) != "")) return;
        AIInventory.SetCombat(true);
        AIWeaponHeld.AdoptHand(b.Server, b.Player, out _, out _, out _);
    }

    // after CombatOptions (which read the threat of every enemy in range): the build's combat flag is the mode
    internal static void CombatModeNow(ICombatBuild b)
    {
        b.InCombat = Observe(b.Server, b.InCombat, Time.realtimeSinceStartup, b.Prefetch ? "prefetch build" : "build");
        AIBrain._inCombat = b.InCombat;
        // 전투 판단지연 ① (agreement 2·3·3a): the rest of this build leaves out what the combat surface drops
        bool listsClosed = !AIExpedition.Active && !AILife.Cursor.Open && !AIInventoryMenu.Active;
        b.Trim = AICombatMode.TrimForCombat(S.On, b.Obs.enemies.Count > 0, listsClosed, listsClosed && S.On && AvoidJudgesWalk(b), AIBrain.CmTrimOff || AITestSwitches.TrimOff);
        b.KeepTargets = AICombatMode.TrimKeepsGoalTargets(b.Trim, b.GatherOre && b.Obs.items.Exists(it => b.Wanted.Contains(it.id)));
        AIBrain.CmTrimmed = b.Trim;
    }

    // an upper-LLM avoid zone that could judge the goal walk against the trimmed kinds (AIAvoidRules counts mine / dig / break
    // / root as "another way"): an item lying in a zone (a goal pickup) or an explore goal (its exits and frontier digs)
    private static bool AvoidJudgesWalk(ICombatBuild b)
    {
        var zones = AIPlanner.AvoidZonesNow();
        if (zones == null || zones.Count == 0) return false;
        if (AIBrain.Goal.kind == GoalKind.Explore) return true;
        foreach (var it in b.Obs.items) { int2 t = AIBody.TileOf(it.pos); if (AIAvoidRules.ZoneOf(zones, t.x, t.y) != null) return true; }
        return false;
    }

    private static List<AICandidate> CombatMenu(ICombatBuild b, List<AICandidate> all)
    {
        var server = b.Server; var player = b.Player; var o = b.Obs; var cur = b.Cur; var curKey = b.CurKey; var weaponNote = b.WeaponNote; var brute = b.Brute; var Aware = b.Aware;
        float2 me = o.pos.xz;
        float range = AIBrain.Settings().combatRange;
            float reach = HitOnceSkill.Reach, keep = AICombatMode.KeepReach(HitOnceSkill.Reach);
            // the attack tells of the enemies in range (2-전조.md); the input line keeps the soonest two
            var tells = new List<AttackTell>();
            double tellNow = AIBlastWatch.SimNow(server, out string tellClock);   // clockfix: the clock the enemies' timers are judged on, once per menu
            foreach (var e in o.enemies) if (e.dist <= range + 2f) tells.Add(AIEnemyTell.Read(server, player, e, tellNow));
            string tellSummary = AIAttackTell.Summary(tells);
            // clockfix 검수 S2: the COMBAT-CHOICE line (tellNote is log only) names the clock path and world − simulation
            string tellLog = tellSummary == "" ? "" : $"clock={tellClock} lag={AIFmt.F(AIBlastWatch.Now(server) - tellNow, 2)}; {tellSummary}";
            var soon = AIAttackTell.Earliest(tells);
            AttackTell? TellOf(Entity e) { foreach (var t in tells) if (t.entity == e.Index) return t; return null; }
            // the "약 0.5초 뒤 자리" facts of the soonest attacks at a point (agreement 9, 검수 작은 것 5: every move-type option)
            string AtPoint(float2 p, string where)
            {
                var sbp = new StringBuilder();
                foreach (var t in soon) { string at = AIAttackTell.AtDest(t, math.distance(p, PosOf(b, t.entity)), where); if (at != "") sbp.Append(' ').Append(at); }
                return sbp.ToString();
            }
            // the enemies that target this AI (Aware) — the nearest of them, its walk and mine (검수 고칠 것 6)
            SeenEnemy nearestAware = null;
            foreach (var a in Aware)
            {
                var e = o.enemies.Find(x => x.id.ToString() == a.id && math.abs(x.dist - a.dist) < 0.05f);
                if (e != null) S.Aware.Add(e.entity);   // F7: the enemies that targeted this AI in this mode
                if (e != null && (nearestAware == null || e.dist < nearestAware.dist)) nearestAware = e;
            }
            string SpeedsOf(SeenEnemy e) => e == null ? "" : AICombatMode.Speeds(e.id.ToString(), AIEnemyTell.SpeedOf(e), AIBody.WalkSpeed);

            // the weapon in the real hand (agreement 7; 실기 결함 2026-11-10): its kind gives the attacks, the other kind is the only
            // wield; a non-weapon in hand → wield both kinds first (AICombatMode.PlanFor); the hand weapon is the chosen one
            var held = AIWeaponHeld.Read(server, player);
            AIWeaponHeld.Best(server, player, out int bestMelee, out int bestRanged, out bool anyWeapon);
            if (bestMelee == held.handSlot) bestMelee = -1;
            if (bestRanged == held.handSlot) bestRanged = -1;
            var plan = AICombatMode.PlanFor(held.handKind, bestMelee >= 0, bestRanged >= 0);
            bool ranged = plan.ranged;
            string handText = AIWeaponHeld.HandText(held);

            var cont = all.Find(c => c.kind == "continue");
            var kept = new List<AICandidate>();
            var dropped = new Dictionary<string, int>();
            void Drop(AICandidate c) { dropped.TryGetValue(c.kind ?? "", out int n); dropped[c.kind ?? ""] = n + 1; }

            // 1. the running action under its own name, first (agreement 10); not when it does nothing any more (작은 것 8)
            if (cont != null && cur != null)
            {
                string prog = ""; try { prog = cur.Progress(server, player); } catch { }
                bool idle = cur is FightSkill fu && !fu.TargetUp(server) || cur is MoveDirSkill mu && mu.Stopped;
                if (idle) Drop(cont);
                else if (AICombatMode.CombatRunKey(cont.key) || cur is TunnelSkill frs && frs.FillRetreat)   // crossfill2 F3 (HEAD 결정): the retreat that fills, as the walking retreat
                {
                    bool special = cur is AttackSkill && (curKey.EndsWith(":secondary", StringComparison.Ordinal) || curKey.EndsWith(":summon", StringComparison.Ordinal));
                    string name = cur is FightSkill fs ? fs.Label : cur is AttackSkill && !special ? AICombatMode.ChaseName(ranged) + $" — 적 {TargetName(b, cur.Key)}" : cur is TunnelSkill ? AICombatMode.FillRetreatName : cur.Name + (special ? $" — 적 {TargetName(b, cur.Key)}" : "");
                    cont.desc = AICombatMode.Current(name, prog) + RunningHeading();
                    kept.Add(cont);
                }
                else if (AIBrain.Goal.IsReal && AICombatMode.EscapeKind(KindOfRun(cur)) && (AIBrain.RunKey != curKey || AIBrain.RunProgress))
                {
                    cont.escape = true;
                    cont.desc = AICombatMode.Current(AICombatMode.EscapeHead + $" — {cur.Name}", prog) + EscapeHeading();   // review fix 3
                    kept.Add(cont);
                }
                else Drop(cont);
            }

            // 2. wield options (the other kind, or both when none is held); a full hotbar swaps a slot (고칠 것 4)
            var wield = new List<AICandidate>();
            // 가방상자 검수 2 s3: a weapon that cannot be wielded for want of a hotbar slot (said below). 검수 3 R3-F2: then the body
            // cannot hold a weapon (CanHold(fight) false): the build has no attack / break choice ("공격·부수기 뺌" says why) —
            // nothing is hit with the held item; a valid chosen weapon never reaches here (the hand kind is not Other)
            string noSwap = null;
            void Wield(int slot, bool isRanged)
            {
                if (slot < 0 || slot == held.handSlot) return;   // never "손에 들기" of what the hand holds
                var m = AIInventory.HoldMoveFor(server, player, slot);
                if (m == null) { noSwap ??= AIBody.SlotItem(server, player, slot, out _).ToString(); return; }
                string item = m.beforeFrom.objectID.ToString();
                bool inHotbar = m.from == m.to;
                string swapWith = !inHotbar && m.beforeTo.objectID != ObjectID.None ? m.beforeTo.objectID.ToString() : "";
                wield.Add(new AICandidate { kind = "wield", key = "wield:" + m.key, inventory = m, itemId = m.beforeFrom.objectID, itemVariation = m.beforeFrom.variation,
                    desc = AICombatMode.WieldText(item, isRanged, AIWeaponHeld.Stats(server, player, slot), handText, inHotbar, swapWith) });
            }
            if (plan.wieldMelee) Wield(bestMelee, false);
            if (plan.wieldRanged) Wield(bestRanged, true);
            // a weapon in hand → its attacks; otherwise nothing could be wielded (every weapon broken, no slot) → the agreement's
            // fallback: hit with what is held (고칠 것 4)
            bool attackOk = plan.attackOk || held.handKind == AICombatMode.HandKind.Other && wield.Count == 0;
            if (held.handKind == AICombatMode.HandKind.Other && wield.Count == 0) handText = handText.Replace("손에 무기 없음(근접·원거리 중 들 무기를 먼저 고름)", noSwap != null ? $"손에 무기 없음, 가방의 {noSwap}은(는) 핫바에 맞바꿀 칸이 없어 못 듦(남은 칸이 손에 든 물품·장비·AI가 고른 곡괭이·하나뿐인 곡괭이) — 그래서 공격·부수기 선택지 없음" : "손에 무기 없음, 들 수 있는 무기도 없음(든 것·맨손으로 침)");

            // 3. the chase attacks (and the secondary / summon uses) of the held weapon, named by their effect
            var attacks = new List<AICandidate>();
            // 전투-근접결함 F3: the weapon that swings (held.id), not what the hand holds this moment (a pick, food): the melee
            // live run said "손에 든 WoodMiningPick(근접)로 공격" while CopperSword was the attack weapon
            string newWeaponNote = held.handKind != AICombatMode.HandKind.Other ? AIWeaponWords.AttackWith(held.id.ToString(), ranged, held.id == held.hand) : weaponNote;
            foreach (var c in all)
            {
                if (c.kind != "attack" && c.kind != "attacknow") continue;
                if (!attackOk) { Drop(c); continue; }
                if (c.kind == "attack" && string.IsNullOrEmpty(c.actionMode))
                {
                    int dash = c.desc.IndexOf(" — ", StringComparison.Ordinal);
                    string head = dash >= 0 ? c.desc.Substring(0, dash) : "";
                    string rest = dash >= 0 ? c.desc.Substring(dash + 3) : c.desc;
                    if (!string.IsNullOrEmpty(weaponNote)) rest = rest.Replace(weaponNote, newWeaponNote);
                    // the plain "공격" head is replaced by the effect; another head ("동료 돕기(공격)", "문으로 나가서 치기") is kept as a lead
                    bool plain = head == "공격" || head == "공격(계속)";
                    c.desc = $"{AICombatMode.ChaseName(ranged)}({(ranged ? AICombatMode.RangedChaseWords : AICombatMode.ChaseMeleeWords)}) — {(plain || head == "" ? "" : head + ": ")}{rest}";
                }
                var t = TellOf(c.entity);
                if (t.HasValue && (t.Value.kind != TellKind.None || t.Value.touchRadius > 0f)) c.desc += " " + AIAttackTell.Line(t.Value);
                attacks.Add(c);
            }

            // 4. hit-and-move on the nearest attackable threat and on the one fought now
            var fights = new List<AICandidate>();
            var targets = new List<SeenEnemy>();
            if (attackOk)
            {
                SeenEnemy nearest = null;
                foreach (var c in attacks)
                {
                    if (c.kind != "attack" || !string.IsNullOrEmpty(c.actionMode)) continue;
                    var e = o.enemies.Find(x => x.entity == c.entity);
                    if (e != null && (nearest == null || e.dist < nearest.dist)) nearest = e;
                }
                if (nearest != null) targets.Add(nearest);
                if (cur is FightSkill || cur is AttackSkill)
                {
                    Entity te = cur is FightSkill f2 ? f2.Target : TargetEntity(b, cur.Key);
                    var e = o.enemies.Find(x => x.entity == te);
                    if (e != null && !targets.Contains(e)) targets.Add(e);
                }
            }
            foreach (var e in targets)
            {
                float2 toward = math.normalizesafe(e.pos.xz - me, new float2(1f, 0f));
                var tell = TellOf(e.entity);
                // 고칠 것 2: melee out of the swing reach offers only "조금씩 다가가며" (the others would swing at the air in place)
                bool inReach = ranged || e.dist <= keep;
                foreach (var m in AICombatMode.ModesFor(ranged, inReach))
                {
                    string key = AICombatMode.FightKey(e.entity.Index, m);
                    if (key == curKey) continue;
                    AICombatMode.ModeVector(m, toward.x, toward.y, out float vx, out float vy);
                    float2 v = new float2(vx, vy);
                    if (m != FightMode.Stay && !AIEdge.DirectStepOk(server, o.pos, v)) continue;
                    // the end point as the body moves it: melee backing off / sidestepping stops at the swing reach (FightSkill)
                    float step = m == FightMode.Stay ? 0f : !ranged && m != FightMode.Closer
                        ? AICombatMode.StepWithin(me.x, me.y, v.x, v.y, e.pos.x, e.pos.z, keep, AICombatMode.FightStepTiles) : AICombatMode.FightStepTiles;
                    // 7-실기2분석 B4: blocked within MinClear (the body stops where the tile 0.7 ahead is blocked) — not offered
                    if (m != FightMode.Stay) step = math.min(step, ClearAlong(b, me, v, step));
                    if (m != FightMode.Stay && step < AICombatMode.MinClear) continue;   // it would barely move: the same as "제자리에서"
                    float2 dest = me + v * step;
                    string name = AICombatMode.FightName(e.id.ToString(), m, ranged);
                    var sb = new StringBuilder();
                    sb.Append($"{name} — 적 {e.id} {e.dist:F1}칸, 적 체력 {e.health}/{e.maxHealth}. {newWeaponNote} {AICombatMode.FightRunWords}.");
                    if (!ranged && m == FightMode.Closer && e.dist > keep) sb.Append($" 지금 {e.dist:F1}칸이라 닿을 때까지는 휘두름이 빗나감(휘두르는 거리 {reach:F1}칸; 휘두르지 않고 빨리 붙으려면 '{AICombatMode.ChaseName(false)}').");
                    if (!ranged && m != FightMode.Closer && m != FightMode.Stay) sb.Append($" 휘두르는 거리 밖으로는 나가지 않음(약 {step:F1}칸까지).");
                    if (tell.HasValue && (tell.Value.kind != TellKind.None || tell.Value.touchRadius > 0f)) sb.Append(' ').Append(AIAttackTell.Line(tell.Value));
                    sb.Append(AtPoint(dest, AICombatMode.FightSpot));
                    if (brute != null) sb.Append(' ').Append(b.BruteFacts(new V2(dest.x, dest.y), -1f, AICombatMode.FightSpot, out _));
                    fights.Add(new AICandidate { kind = "fight", key = key, entity = e.entity, tile = AIEdge.EnemyTile(server, e.pos), targetLabel = name, obsAt = o.time, desc = sb.ToString() });
                }
            }

            // 5. open-ended moves in the frame of the nearest threat (else the nearest enemy)
            var moves = new List<AICandidate>();
            SeenEnemy refE = null;
            foreach (var e in o.enemies) if (e.dist <= range && !AIEdge.LastAssessedCannotCome(e.entity)) { refE = e; break; }
            if (refE == null && o.enemies.Count > 0) refE = o.enemies[0];
            if (refE != null)
            {
                float2 fwd = math.normalizesafe(refE.pos.xz - me, new float2(1f, 0f));
                string speeds = SpeedsOf(refE);
                foreach (MoveDir d in Enum.GetValues(typeof(MoveDir)))
                {
                    string key = AICombatMode.MoveKey(d);
                    if (key == curKey) continue;
                    AICombatMode.DirVector(d, fwd.x, fwd.y, out float vx, out float vy);
                    float2 v = new float2(vx, vy);
                    // 7-실기2분석 B4 / 재확인 5 R14: one walk-along of the body's stop check — blocked within 0.3 tiles is not
                    // offered, and the "약 0.5초 뒤 자리" ends where the walk stops (not past a wall)
                    float clear = ClearAlong(b, me, v, AIBody.WalkSpeed * 0.5f);
                    if (clear < AICombatMode.MinClear) continue;
                    float2 dest = me + v * clear;
                    var sb = new StringBuilder();
                    sb.Append($"{AICombatMode.MoveName(d)} — {refE.id} 기준 {AICombatMode.DirWords(d)}. {AICombatMode.MoveRunWords}. 약 0.5초 뒤 {refE.id}와 {refE.dist:F1}→{math.distance(dest, refE.pos.xz):F1}칸(적이 제자리일 때). {speeds}");
                    sb.Append(AtPoint(dest, "약 0.5초 뒤 자리"));
                    if (brute != null) sb.Append(' ').Append(b.BruteFacts(new V2(dest.x, dest.y), -1f, "약 0.5초 뒤 자리", out _));
                    sb.Append(AIHeading.WayEnemies(OnWay(me + v * 3f)));   // re-review 4: the on-way enemies as on the running walk (the name already says the direction)
                    moves.Add(new AICandidate { kind = "move", key = key, entity = refE.entity, obsAt = o.time, targetLabel = AICombatMode.MoveName(d), desc = sb.ToString() });
                }
            }

            // 전투-근접결함 F1: where the running walk (keep-away, retreat, a direction walk) heads, at the end of its "지금 하는
            // 중" text — the melee live run's keep-away re-headed past the Caveling while its text said only "지금 가는 칸 (-26,26)"
            // review fixes 1·2: a direction walk is read from its own reference enemy and vector; keep-away and retreat from the
            // way they walk (the keep-away's BFS way, the retreat's open route — the head PathAhead tiles in, the enemies near
            // the path, not the straight line)
            string RunningHeading()
            {
                if (cur == null) return "";
                var foe = nearestAware ?? (o.enemies.Count > 0 ? o.enemies[0] : null);
                List<(float x, float y)> way = null; float2 to = me;
                if (cur is KeepAwaySkill ka)
                {
                    if (ka.Way != null && ka.Way.Count > 1)
                    {
                        way = new List<(float x, float y)> { (me.x, me.y) };
                        for (int i = ka.WayIndex + 1; i < ka.Way.Count; i++) way.Add((ka.Way[i].x, ka.Way[i].y));
                    }
                    else to = (float2)ka.To;
                }
                else if (cur is RetreatSkill rs)
                {
                    var rp = TunnelPlan.RetreatWalk(AIBrain.OpenPlanC(server, player, rs.Point, out _), null);   // crossfill2 검수5 I1: a pocket's old edge leg, the leg the walk takes (no new search here)
                    if (rp != null && rp.path.Count > 0) { way = new List<(float x, float y)> { (me.x, me.y) }; foreach (var t in rp.path) way.Add((t.x, t.y)); }
                    else to = (float2)rs.Point;
                }
                else if (cur is MoveDirSkill md)
                {
                    int ri = AIHeading.RefIndex(md.Reference.Index, o.enemies.ConvertAll(x => x.entity.Index), -1);
                    var refE = ri >= 0 ? o.enemies[ri] : null;
                    if (refE != null) foe = refE;
                    float2 fwd = refE != null ? math.normalizesafe(refE.pos.xz - me, md.Forward) : md.Forward;
                    AICombatMode.DirVector(md.Dir, fwd.x, fwd.y, out float dx, out float dy);
                    to = me + new float2(dx, dy) * 3f;
                }
                else return "";
                if (foe == null) return "";
                if (way != null) { var h = AIHeading.PathHead(way); to = new float2(h.x, h.y); }
                return AIBrain.Heading(o, to) + AIHeading.WayEnemies(way != null ? OnWayPath(way) : OnWay(to));   // review 고칠 것 3: the options' phrase
            }
            // review fix 3: the running "목표 쪽 빠져나가기" goal walk — its head is the tile it walks to (the running walk's
            // known head, else the tile in its key)
            string EscapeHeading()
            {
                var foe = nearestAware ?? (o.enemies.Count > 0 ? o.enemies[0] : null);
                if (foe == null || cur == null) return "";
                float2 to;
                if (AIBrain.BC._curMoveTo.HasValue) to = (float2)AIBrain.BC._curMoveTo.Value;
                else if (AIHeading.KeyTile(curKey, out int kx, out int ky)) to = new float2(kx, ky);
                else return "";
                return AIBrain.Heading(o, to) + AIHeading.WayEnemies(OnWay(to));
            }
            string OnWayPath(List<(float x, float y)> path)
            {
                var pts = new List<(float x, float y)>(); foreach (var e in o.enemies) pts.Add((e.pos.x, e.pos.z));
                var parts = new List<string>();
                foreach (var (fi, off) in AIHeading.NearPath(path, pts)) parts.Add($"{o.enemies[fi].id} {o.enemies[fi].dist:F1}칸(길에서 {off:F1}칸)");
                return string.Join(", ", parts);
            }

            // where a walk-type option heads: its entity (a mate to follow), else its tile
            float2 HeadPoint(AICandidate c)
            {
                var em = server.EntityManager;
                if (c.entity != Entity.Null && em.Exists(c.entity) && em.HasComponent<Unity.Transforms.LocalTransform>(c.entity)) return em.GetComponentData<Unity.Transforms.LocalTransform>(c.entity).Position.xz;
                return (float2)c.tile;
            }
            float2 HalfSecond(float2 to) { float2 dv = to - me; float l = math.length(dv); return l < 0.01f ? me : me + dv / l * math.min(l, AIBody.WalkSpeed * 0.5f); }
            // the enemies near the first tiles of the way toward `to` (검수 고칠 것 6: "빠져나갈 길의 적")
            string OnWay(float2 to)
            {
                float2 dv = to - me; float l = math.length(dv); if (l < 0.5f) return "";
                float2 u = dv / l; float span = math.min(l, 8f);
                var parts = new List<string>();
                foreach (var e in o.enemies)
                {
                    float2 rel = e.pos.xz - me; float along = math.dot(rel, u);
                    if (along < 0f || along > span) continue;
                    float off = math.abs(rel.x * u.y - rel.y * u.x);
                    if (off <= 1.5f) parts.Add($"{e.id} {e.dist:F1}칸(길에서 {off:F1}칸)");
                }
                return string.Join(", ", parts);
            }

            // 6. one goal walk as "get out toward the goal" (when the running action is not already one)
            AICandidate escape = null;
            if (AIBrain.Goal.IsReal && !kept.Exists(c => c.escape))
                foreach (var c in all)
                {
                    if (c.kind == "continue" || !c.progress || c.comesByItself || !AICombatMode.EscapeKind(c.kind)) continue;
                    float2 to = HeadPoint(c);
                    c.escape = true;
                    c.desc = AICombatMode.Escape(c.desc, Aware.Count, nearestAware != null ? nearestAware.id.ToString() : "", nearestAware != null ? nearestAware.dist : 0f, OnWay(to), SpeedsOf(nearestAware))
                        + AtPoint(HalfSecond(to), "약 0.5초 뒤 자리");
                    escape = c; break;
                }

            // 7. the other combat choices (retreat, keep-away, healing, the own door, a dig toward an enemy, wait); retreat and
            // keep-away get the result facts at their first half second and the speeds (작은 것 5, 고칠 것 6)
            var rest2 = new List<AICandidate>();
            foreach (var c in all)
            {
                if (c == cont || c.kind == "attack" || c.kind == "attacknow" || c == escape) continue;
                bool enemyDig = c.kind == "dig" && c.entity != Entity.Null && (c.targetLabel ?? "").StartsWith("적 ", StringComparison.Ordinal);
                if (!AICombatMode.Keep(c.kind, c.combatHeal, enemyDig, false, c.kind == "dig" && c.digFillOnly)) { Drop(c); continue; }   // (crossfill2 검수 I1: the retreat that fills stays)
                if (c.kind == "away" || c.kind == "retreat" || c.kind == "dig" && c.digFillOnly)   // (재검수 S-a: the retreat that fills gets the half-second point on its way too)
                {
                    // 전투-근접결함: the on-way enemies and the speeds are in the builder's text (the same on both surfaces, along
                    // the walk's own way: the keep-away BFS way, the retreat route); here only the half-second point, on that way
                    float2 half = HalfSecond((float2)c.tile);
                    var w = b.WayOf(c.key);
                    if (w != null && w.Count > 0)
                    {
                        var pts = new List<(float x, float y)> { (me.x, me.y) }; pts.AddRange(w);
                        var h = AIHeading.Along(pts, AIBody.WalkSpeed * 0.5f); half = new float2(h.x, h.y);
                    }
                    c.desc += AtPoint(half, "약 0.5초 뒤 자리");
                }
                rest2.Add(c);
            }

            // fixed order (1-확인.md R7): running → (wield first when no weapon is held) → hits → moves → leave → the rest
            if (!attackOk) kept.AddRange(wield);
            kept.AddRange(attacks); kept.AddRange(fights);
            kept.AddRange(moves);
            if (escape != null) kept.Add(escape);
            kept.AddRange(rest2);
            if (attackOk) kept.AddRange(wield);
            foreach (var c in kept) { c.combatCat = AICombatMode.Category(c.kind, c.key, c.escape, c.kind == "dig" && c.digFillOnly); c.tellNote = tellLog; }   // (재검수 S-b)

            // review fix 5: the reason now (threats read in the last second; a hit), the quiet seconds,
            // and the end rule as AICombatMode.Step applies it
            float tNow = Time.realtimeSinceStartup;
            S.Input = AICombatMode.ModeLine(S.Why, AIEdge.ThreatWhyNow(1f), tNow - S.Last, AIVitals.HurtRecently(AIBaseGuard.HurtSeconds, tNow), handText, tellSummary);
            var dl = new List<string>(); foreach (var kv in dropped) dl.Add($"{kv.Key} {kv.Value}");
            string log = $"kept {kept.Count} (attack {attacks.Count}, fight {fights.Count}, move {moves.Count}, wield {wield.Count}, escape {(escape != null || kept.Exists(c => c.escape) ? 1 : 0)}, other {rest2.Count}), {handText}, attackOk {attackOk}; left out: {string.Join(", ", dl)}";
            if (AIInputTrim.LogChanged(ref S.Logged, log)) AIPlayerSpikeMod.Log($"COMBAT MODE choices: {log}");
            b.MenuEmpty = kept.Count == 0;   // 전투 판단지연 ①: a trimmed build builds again untrimmed then (BuildCandidateSteps)
            return kept.Count > 0 ? kept : all;
    }

    // how far the body walks along v (unit) before MoveDirSkill / FightSkill stop (AIEdge.DirectStepOk: the tile 0.7 ahead)
    private static float ClearAlong(ICombatBuild b, float2 from, float2 v, float max)
        => AICombatMode.WalkUntil(s => AIEdge.DirectStepOk(b.Server, new float3(from.x + v.x * s, b.Obs.pos.y, from.y + v.y * s), v), max);

    private static float2 PosOf(ICombatBuild b, int entityIndex)
    {
        foreach (var e in b.Obs.enemies) if (e.entity.Index == entityIndex) return e.pos.xz;
        return b.Obs.pos.xz;
    }

    private static string KindOfRun(AISkill s)
    {
        string k = s?.Key ?? "";
        if (k.StartsWith("explore", StringComparison.Ordinal)) return "explore";
        if (k.StartsWith("travel", StringComparison.Ordinal)) return "travel";
        if (k.StartsWith("follow:", StringComparison.Ordinal)) return "follow";
        if (k.StartsWith("goto:", StringComparison.Ordinal)) return "pickup";
        return "";
    }

    private static Entity TargetEntity(ICombatBuild b, string key)
    {
        if (key == null || !key.StartsWith("attack:", StringComparison.Ordinal)) return Entity.Null;
        string r = key.Substring(7); int c = r.IndexOf(':'); if (c >= 0) r = r.Substring(0, c);
        if (!int.TryParse(r, out int idx)) return Entity.Null;
        foreach (var e in b.Obs.enemies) if (e.entity.Index == idx) return e.entity;
        return Entity.Null;
    }

    private static string TargetName(ICombatBuild b, string key)
    {
        var te = TargetEntity(b, key);
        var e = b.Obs.enemies.Find(x => x.entity == te);
        return e != null ? e.id.ToString() : "대상";
    }
}
