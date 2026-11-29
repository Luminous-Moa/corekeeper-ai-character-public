// AIBrain — the gather script's wiring (채집 스크립트 2026-11-11; the rules and their numbers are Core/AIGatherScript.cs).
// While a "모으기" step runs, a finished
// choice build is not sent to the decision model: the script picks one of the built choices (the same choices, made only
// from what the character saw) and the pick goes through the same apply path as a model answer (ApplyOrHold: motion
// boundary, continue, start). Out of scope and left to the model as before: the combat mode, an open bag menu / life
// list, every other goal kind.
//
// What the script changes of the build while it is in charge (gather goal):
//  - the goal's targets all stay direct choices (AIExpedition.Compose keepGoalDirect) — the script does not walk the list;
//  - with no goal step in view, the map verdict's dig choices are built (CandBuild.ExploreSteps → JudgeDigs);
//  - the walking exits get their verdict here (AITravel.Judge: the same look), not on their text.
// Lines for a live comparison: "DECISION #n SCRIPT rule=…" per pick (mirrored into the decision log like every DECISION
// line), a scene event "script", "SCRIPT-REPLAN" per request upward, "SCRIPT-STATS" once a minute and at a goal change
// (picks per rule, seconds standing, seconds without progress, requests upward).
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public static partial class AIBrain
{
    public const float GatherScriptHeartbeatSeconds = 5f;   // a running action is looked at again at least this often (no model: no other clock)
    private sealed class GatherScriptRun : WalkingPickRun<GatherScriptState>
    {
        public GatherScriptRun() : base(GatherPickWords) { }
        public int GoalRev = -1;
        public AICandidate Pick; public GatherPick Decision; public GatherRow Row; public bool Pending;
        public float Standing, LastFrame = -1f, LastStats = -1f; public int UpperCalls;
        public float FightAt = -999f, FightX, FightY;   // 실기 1 (C): when and where the combat mode was last on
        public readonly Dictionary<string, float> DeadOres = new Dictionary<string, float>(StringComparer.Ordinal);   // 실기 1 (B1): remembered ores with no way, until when
        public readonly DetonateLimits Det = new DetonateLimits();   // 폭발 벽 2차 반영 2: the R6x limits per cluster, kept over goals
    }
    // per character (member id); not part of the recorded brain state (like the no-progress watch)
    private static readonly Dictionary<string, GatherScriptRun> _gsRuns = new Dictionary<string, GatherScriptRun>(StringComparer.Ordinal);
    private static GatherScriptRun GsRun
    {
        get
        {
            string id = AIAgent.Cur.Id ?? "";
            if (!_gsRuns.TryGetValue(id, out var r)) _gsRuns[id] = r = new GatherScriptRun();
            return r;
        }
    }
    // The build reads the goal kind even when another activity has control.
    internal static bool GatherScriptGoal => Goal.kind == GoalKind.Gather;
    // … and the script decides now: not in the combat mode (the model's combat flow as before), no open bag menu / life list
    // (검수 1 작은 것: with the test switch minset.on every build is the minimal set — the model's flow then, as that switch means)
    internal static bool GatherScriptInCharge => GatherScriptGoal && !S._cmOn && !S._inCombat && !AIInventoryMenu.Active && !AILife.Cursor.Open && !AITestControl.Held && !AITestSwitches.MinSet;
    private static bool GatherScriptDecides(bool prefetch) => !prefetch && GatherScriptInCharge;
    // the script's self-recovery reached "dig": the map verdict's way out to known ground is wanted too
    internal static bool GatherScriptWayOut => GatherScriptGoal && _gsRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var r) && r.St != null && r.St.PreferDig;
    // 채집 손 규칙 (on by default, gatherhand.off turns it off; dev-04 분석 6, pingpong-h1.md 5절 후보 2): Q1 put the remembered targets off (no trip held) —
    // they are not where the script goes now, so the build makes the exploration's dig choices as with no remembered target
    internal static bool GatherHandPutOff => AITestSwitches.GatherHand && GatherScriptGoal && _gsRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var r) && r.St != null && r.GoalRev == AIGoals.GoalRevision && r.St.HandPutOff;   // the state of this step, not one left from an earlier goal

    private static GatherScriptState GsState(GatherScriptRun run, float now)
    {
        int rev = AIGoals.GoalRevision;
        if (run.St != null && run.GoalRev == rev) return run.St;
        if (run.St != null) GatherScriptStats(run, now, "goal changed");
        uint seed = run.St != null ? run.St.Seed * 1664525u + 1013904223u : (uint)Environment.TickCount ^ (uint)(AIAgent.Cur.Id ?? "").GetHashCode();
        run.St = new GatherScriptState(seed); run.St.ShareLimits(run.Det); run.GoalRev = rev; run.Standing = 0f; run.UpperCalls = 0; run.LastStats = now; run.Pending = false; run.Pick = null; run.IdleSince = -1f;   // 실기 1: the first pick of a goal has no "stood" (the time before the goal is not the script's)
        AIPlayerSpikeMod.Log($"SCRIPT gather script in charge of goal '{Goal.Text}' (rev {rev}); seed={run.St.Seed} (the weighted picks replay from this seed and the draw numbers on the pick lines)");
        return run.St;
    }
    private static void GatherScriptStats(GatherScriptRun run, float now, string why)
    {
        if (run.St == null || run.St.Decisions == 0) return;
        run.LastStats = now;
        AIPlayerSpikeMod.Log($"SCRIPT-STATS ({why}) goal rev {run.GoalRev}: {run.St.StatsText(run.Standing, run.UpperCalls)}; excluded now {run.St.ExcludedCount(now)}; model calls this session {Calls}");
        if (AITestSwitches.GatherHand) AIPlayerSpikeMod.Log($"SCRIPT-STATS ({why}) goal rev {run.GoalRev}: {run.St.HandStatsText()}");   // 채집 손 규칙: the answers by line, the off-ore walls
    }

    // Every frame of the brain tick: the seconds the body stood with nothing running while the script was in charge.
    // 실기 1 (B1): the nearest remembered goal ores had no way (tool-short walls) and used up the build's direct route tries,
    // so the reachable one stayed inside the list. While the script decides: more tries per build, and an ore whose way
    // was not found is not tried again for 120 s (the tries go to the next ones).
    internal static bool GatherScriptDeadOre(string key)
        => GatherScriptInCharge && _gsRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var r) && r.DeadOres.TryGetValue(key, out float until) && Time.realtimeSinceStartup < until;
    internal static void GatherScriptNoteDeadOre(string key)
    {
        if (!GatherScriptInCharge) return;
        if (MoveRulesGather && MoveCommonLater(key)) return;   // 이동 공용화 검수 2 N1 (movecommon.on): put off to the next build, not a dead ore
        GsRun.DeadOres[key] = Time.realtimeSinceStartup + 120f;
    }
    private static void GatherScriptFrame(World server, Entity player, float now, bool running)
    {
        var run = GsRun;
        float dt = run.LastFrame < 0f ? 0f : math.min(0.5f, now - run.LastFrame);
        run.LastFrame = now;
        if (!GatherScriptInCharge)
        {
            // 실기 1: time outside the script (a fight or another step) is not its wasted time; where the fight was is kept
            if (run.St != null) run.St.Away();
            if (GatherScriptGoal && (S._cmOn || S._inCombat)) { try { var fp = AIBody.Pos(server, player); run.FightAt = now; run.FightX = fp.x; run.FightY = fp.z; } catch { } }
            return;
        }
        if (run.St == null) return;
        if (!running) run.Standing += dt;
        if (run.GoalRev == AIGoals.GoalRevision && now - run.LastStats >= 60f) GatherScriptStats(run, now, "60s");
    }
    // 채집 전투 사건 등록 (gatherreg 2026-11-14, 전투 impl-2a2 6절): the frame above does not run while the combat script holds the
    // fight — its Taken / Released tell this script instead (Core/AIGatherScript.cs GatherCombatHold): Away at Taken and at
    // Released, and Released's At / X / Y (the last held frame) as the fight's place, kept only when later than the frame's own
    // note. Registered before the first brain tick. The handlers record a fight's place only at a gather step, as the frame does.
    private static readonly GatherCombatHold _gsCombat = GatherCombatHold.Listening(GatherScriptCombatAway, GatherScriptCombatPlace);
    private static void GatherScriptCombatAway(string member) { if (_gsRuns.TryGetValue(member ?? "", out var g) && g.St != null) g.St.Away(); }
    private static void GatherScriptCombatPlace(string member, float at, float x, float y) { if (GatherScriptGoal && _gsRuns.TryGetValue(member ?? "", out var g)) GatherCombatHold.Later(ref g.FightAt, ref g.FightX, ref g.FightY, at, x, y); }

    // From OnSkillEnded: the script learns how what it started ended.
    private static void GatherScriptEnded(AISkill s, float now)
    {
        if (!GatherScriptGoal || string.IsNullOrEmpty(s.Key)) return;
        if (!_gsRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var run) || run.St == null || run.GoalRev != AIGoals.GoalRevision) return;
        if (!_applying) run.IdleSince = now;   // nothing runs from here until the next pick starts
        int endStatus = s.Status == SkillStatus.Done ? 0 : s.Status == SkillStatus.Failed ? 1 : 2;
        if (AIDetonateRules.HeldByBlast(endStatus, s.Key, AIDetonate.BlastBlockAt, now)) { endStatus = 2; AIPlayerSpikeMod.Log($"SCRIPT end of {s.Key} counted as cancelled (the blast move filter held it: {s.Reason})"); }   // 폭발 벽 2차 검수 반영 4
        try { run.St.NoteEnd(s.Key, endStatus, s.Reason, now, GatherScriptParams.For(AIAgent.Cur.Id)); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("gather script: end note failed", e); }
        if (run.St.DetonateOutNote != null) { AIPlayerSpikeMod.Log(run.St.DetonateOutNote); run.St.DetonateOutNote = null; }   // 폭발 벽 2차 C5
    }

    // The end of a choice build while the script is in charge: the pick is made here (no skill starts inside the
    // preparation) and applied by the next brain tick where a model answer would be handled.
    // 검수 1 작은 것: an exception while picking is one log line and this one build goes to the decision model as before
    // (false); nothing of the request bookkeeping was done by then.
    private static bool GatherScriptPickSafe(World server, Entity player, float now, Preparation prepared, AIObservation o, List<AICandidate> cands)
    {
        try { GatherScriptPick(server, player, now, prepared, o, cands); return true; }
        catch (Exception e)
        {
            AIPlayerSpikeMod.LogError("SCRIPT pick failed; this build is handed to the decision model", e);
            if (_gsRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var run)) { run.Pending = false; run.Pick = null; }
            return false;
        }
    }
    private static void GatherScriptPick(World server, Entity player, float now, Preparation prepared, AIObservation o, List<AICandidate> cands)
    {
        var run = GsRun; var st = GsState(run, now); var P = GatherScriptParams.For(AIAgent.Cur.Id);
        // a build that is not the whole field (the gather/move list was open: only its entries; the minimal set after failed
        // builds): nothing is asked upward from it — the list is closed and the next build is looked at
        bool partial = AIExpedition.Active || S._buildMinimalLast;
        if (AIExpedition.Active) { try { AIExpedition.CloseList(); } catch (Exception e) { AIPlayerSpikeMod.LogError("gather script: closing the list failed", e); } }
        var rows = new List<GatherRow>(cands.Count);
        AIExploreJudge.Look look = null; AITravelRules.Cell at = default; AIAreaRules.Map areas = null; int headWalk = -2;
        foreach (var c in cands)
        {
            var t = c.kind == "expedition_resume" && c.resume != null ? c.resume : c;
            bool wayInAhead = false;   // 출구 '들어온 길' (gatherentrance.on): set in the exit verdict below
            var r = new GatherRow
            {
                Kind = c.kind ?? "", Key = t.key ?? "", Progress = c.progress, ComesByItself = t.comesByItself, DigOut = t.digOut, DigMark = t.exploreDig, ExitMark = t.exploreExit,
                Remembered = (t.targetLabel ?? "").StartsWith(AIFieldChoices.RememberedOreLabel, StringComparison.Ordinal),
                Heal = c.kind == "eat" && (c.combatHeal || AIChoiceTails.Heals(c.desc)),
                Dist = math.distance(o.pos.xz, (float2)t.tile), Group = t.resources != null && t.resources.Length > 0 ? t.resources.Length : 1,
                ExKey = GatherScriptState.ExKeyOf(t.kind ?? "", t.key ?? "", t.itemId.ToString(), t.tile.x, t.tile.y),
            };
            // 채집 동선 2026-11-11: where the target is, and for a dig the way this build planned to it (tiles of the route,
            // cells to break) — the script takes the target whose way costs least. Only this build's own plans are read.
            if (t.kind == "dig" || t.kind == "mine" || t.kind == "break" || t.kind == "root" || t.kind == "pickup" || t.kind == "gather_group") { r.X = t.tile.x; r.Y = t.tile.y; r.HasPos = true; }
            if (t.kind == "dig" && prepared.Context.Plans.TryGetValue(((long)t.tile.x << 32) ^ (uint)t.tile.y, out var planned) && planned.plan != null) { r.Walk = planned.plan.path.Count; r.Walls = planned.plan.walls.Count; }
            // 폭발 벽 2차 검수 반영 2: a dig offered on the way round explosive walls costs that way (the one it walks)
            if (t.kind == "dig" && t.digAvoidExplosive && prepared.Context.Plans.TryGetValue(NoExplosiveKey(((long)t.tile.x << 32) ^ (uint)t.tile.y), out var round) && round.plan != null) { r.Walk = round.plan.path.Count; r.Walls = round.plan.walls.Count; }
            // a walking exit: what a walk through its gate reaches without coming back through the space it was offered for
            // (the observed map only, AITravel.Judge — the look the exploration goal's verdicts use; a corridor way: without
            // coming back over the cell the character stands on).
            // 채집 출구 판정 2026-11-12 (gatherdir-review-1 고치면 좋을 것 1; Grok t=537~541, 실기 8판 B3): only the body's cell
            // was forbidden, so every gate of a space reached the same far new ground back through the space, and the
            // direction / remembered-target / given-up scores could not tell the exits apart. The space is forbidden now,
            // with the same cache key as AITravel.ExitVerdict (the area's index + 1).
            if (c.kind == "explore" || c.kind == "travel_turn")
            {
                try
                {
                    if (look == null) { at = AITravel.Cell(AIBody.TileOf(o.pos)); look = AITravel.Judge(at); }
                    var gate = AITravel.Cell(c.tile); var here = at;
                    AIAreaRules.Area space = null;
                    if (c.exploreArea != 0) { if (areas == null) areas = AITravel.Areas(at); space = AITravel.AreaById(areas, c.exploreArea); }
                    var v = space != null ? look.Exit(gate, cell => space.Contains(cell), space.Index + 1) : look.Exit(gate, cell => cell.Equals(here));
                    // 출구 '들어온 길' (gatherentrance.on; pingpong-h1.md 4·7절, 원인 가 — 14판 h1: on the corridor between two areas the
                    // run asked the next area ahead and the corridor's own mouth, the way it was walking in, read as new ground: 13
                    // picks back and forth in 13.6 s). AITravel marks the way in only for the area the body stands in, so for an area
                    // asked ahead the mark is set here: (1) the body at this build's look (o.pos, the preparation's start) outside
                    // the asked area — not the run's live areas, the body may step in while the build is made; (2) the exit by any of
                    // its mouth cells; (3) only for the run's current question (its token), and (검수 review-have 꼭 고칠 것 1) only when
                    // that question was asked ahead: following out of an area into a corridor whose next area is not in the map yet,
                    // the question stays the left area's — its exit being walked out through is no way in (AITravel leaves it
                    // unmarked on purpose: IsEntrance with lastOutside == at); (4) never the exit the run is crossing to (재검수: crossing
                    // the area asked ahead, stopped on that exit's gate cell)
                    if (AITestSwitches.GatherEntrance && c.kind == "travel_turn" && AIBody.Current is TravelSkill askRun && c.actionMode == askRun.AskToken && AIAreaRules.WayInAhead(areas, space, gate, at, askRun.AskedAheadNow, askRun.CrossingGate))
                    { wayInAhead = true; AIPlayerSpikeMod.Log($"SCRIPT-ENTRANCE ahead area={c.exploreArea} exit=({gate.X},{gate.Y}) body=({at.X},{at.Y}) key={c.key}"); }
                    r.ReadExit(look, v, gate, here, space, st, ref headWalk);
                }
                catch (Exception e) { AIPlayerSpikeMod.LogError("gather script: exit verdict failed", e); r.ExitMark = AIExploreJudge.ExitKnown; }
            }
            if ((c.kind == "explore" || c.kind == "travel_turn") && (c.desc ?? "").Contains("(들어온 길)")) r.Entrance = true;   // AITravel.ExitText's mark of the way in
            if (wayInAhead) r.Entrance = true;   // 출구 '들어온 길' (gatherentrance.on): the way in of an area asked ahead (above)
            if (wayInAhead) r.EntranceAhead = true;   // 손규칙기본켬 검수 반영 중4: that mark is this switch's own (WayInBehind reads only it, not AITravel's '(들어온 길)')
            if ((c.kind == "explore" || c.kind == "travel_turn") && (c.desc ?? "").Contains("막다른")) r.DeadEnd = true;   // 실기 2: the exit's own record (AITravel.ExitFacts)
            if (c.kind == "explore" || c.kind == "travel_turn") r.Visits = GatherScriptState.VisitsOf(c.desc);   // 갈래 유지: "N번 감" of the exit's own record
            // 실기 2 ('기억한 상자로 가기' picked as a target, 26 tiles back, nothing gained, again 13 s later): a walk counts as a
            // gather target only when it goes to something that is gathered — a remembered ore, a visible goal target, a dropped
            // item, an object that yields; a walk to a chest or a station is the model's / the upper LLM's kind of step
            if (t.kind == "dig" && r.Progress && t.exploreDig == 0 && !r.Remembered && (t.gives == null || t.gives.Count == 0)
                && !(t.targetLabel ?? "").StartsWith("보이는 채집 대상 ", StringComparison.Ordinal) && !(t.targetLabel ?? "").StartsWith("아이템 ", StringComparison.Ordinal)) r.Progress = false;
            // 실기 3 고칠 것 4 (C2 t=2563.3: the combat mode ended on "모두 처치", yet the copper 3-8 tiles away was left out as the
            // fight place): a fight whose foes were all seen dead leaves no place to keep away from (the mode's all-killed end
            // is at most 1 s before the last fight frame)
            // 사용자 플레이 2 (쓰러짐 2·3: R6a picked a dig whose way broke a WallNaturalExplosiveBlock): the build's hazard fact on
            // a dig (its planned way, AIWallRisk.RouteText), a mine (its own wall) or a gather group (its members' walls, 검수 1 S2) — never the script's
            if ((t.kind == "dig" && t.exploreDig == 0 || t.kind == "mine" || t.kind == "gather_group") && ((c.desc ?? "").Contains(AIWallRisk.Note) || (t.desc ?? "").Contains(AIWallRisk.Note))) r.Explosive = true;
            // 폭발 벽 2차 C5 (detonate2-design 3절): an Explosive dig only (not a mine or a group, S9) may be lit open — the cheap
            // preconditions here, the judge at the skill's start (S10)
            if (r.Explosive && t.kind == "dig" && t.exploreDig == 0 && AITestSwitches.DetonateAuto)
            {
                try
                {
                    var dp = PlanC(server, player, t.tile, out _, t.digDetour);
                    if (AIDetonate.ScriptRow(server, player, dp, o, out int2 de, out string dck, out string dwhy)) { r.Detonate = true; r.DetonateCost = GatherScriptState.DetonateCostTiles; r.DetonateKey = $"detonate:{de.x},{de.y}"; r.ClusterKey = dck; }
                }
                catch (Exception e) { AIPlayerSpikeMod.LogError("gather script: detonate row failed", e); }
            }
            if (now - run.FightAt < 15f && S._cmAllKilledAt < run.FightAt - 1f) r.FightDist = math.distance(new float2(run.FightX, run.FightY), (float2)t.tile);       // 15 s: the "방금까지 싸운 적" window
            // 검수 1-3: how near the choice's place is to an enemy in view (the danger state leaves such places out)
            if (c.kind != "eat" && c.kind != "continue" && c.kind != "wait" && c.kind != "retreat" && c.kind != "away")
                foreach (var e in o.enemies)
                {
                    if (AIEdge.LastAssessedCannotCome(e.entity)) continue;
                    float ed = math.distance(e.pos.xz, (float2)t.tile);
                    if (r.EnemyDist < 0f || ed < r.EnemyDist) r.EnemyDist = ed;
                    int lh = AIVitals.LethalHit(e.id);
                    if (ed <= P.DangerTiles && lh > 0 && o.health <= lh) r.OneHitEnemy = true;
                }
            rows.Add(r);
        }
        var f = new GatherFacts { Now = now, X = o.pos.x, Y = o.pos.z, Hp = o.health, MaxHp = o.maxHealth, Hunger = o.hunger, ReplanPending = AIPlanner.ReplanPending, HeadWalk = Math.Max(-1, headWalk) };
        StepFoodFill(server, player, o, cands, rows, f);   // 체력 먹기 · 배고픔 먹기 순서: R3's heal numbers, R4's order facts
        foreach (var e in o.enemies)
        {
            if (AIEdge.LastAssessedCannotCome(e.entity)) continue;
            if (f.EnemyDist < 0f || e.dist < f.EnemyDist) f.EnemyDist = e.dist;
            int lethal = AIVitals.LethalHit(e.id);
            if (e.dist <= P.DangerTiles && lethal > 0 && o.health <= lethal) f.OneHitNear = true;   // this kind took that much health to 0 in one hit
        }
        if (AITestSwitches.GatherEntrance) f.WayInHead = true;   // 들어온 길 뒤 갈래 (gatherentrance.on; Core/AIGatherHead.cs WayInBehind): a held head behind the way in is given up
        // 검수 1-5: progress is what the build wants gathered — the step's item and its missing materials (S._wantedNow: the
        // wood for a better pick too); the bag taking no more of the goal item is its own fact
        try
        {
            var inv = AIBody.InventoryCounts(server, player); var counted = new HashSet<ObjectID>();
            if (Goal.item != ObjectID.None && counted.Add(Goal.item) && inv.TryGetValue(Goal.item, out int have)) f.GoalCount += have;
            foreach (var w in S._wantedNow) if (w != ObjectID.None && counted.Add(w) && inv.TryGetValue(w, out int hw)) f.GoalCount += hw;
            // have-fix (have-drop.md): GoalCount falls when a material stops being short and leaves the set — 'gained' reads
            // the items one by one (GoalHave): the whole bag and the items counted now
            var goalBag = new Dictionary<int, int>(inv.Count); foreach (var kv in inv) goalBag[(int)kv.Key] = kv.Value;
            var goalItems = new int[counted.Count]; int gi = 0; foreach (var id in counted) goalItems[gi++] = (int)id;
            f.GoalBag = goalBag; f.GoalItems = goalItems;
        }
        catch { }
        try { f.BagFull = Goal.item != ObjectID.None && !AIBody.BagHasRoomFor(server, player, Goal.item); } catch { }
        try { if (!f.BagFull && RootPull.GoalBagFull(server, player, Goal.item)) f.BagFull = true; } catch { }   // rootfast 뿌리 남은 결함 하3: the goal item's stacks full at 9999 is a full bag too
        try { f.SeenCells = AIMemory.SeenCount; } catch { }
        var cur = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current : null;
        f.RunningKey = cur?.Key ?? "";
        if (cur is AIGatherSkill rootGroup && rootGroup.RootNow(out int2 rootAt)) { f.RunAt = true; f.RunX = rootAt.x; f.RunY = rootAt.y; }   // rootfast 뿌리 남은 결함 ③: a root group's place is its root now
        f.StallObjects = true; if (cur is AIGatherSkill nowGroup) f.RunObject = nowGroup.NowKey;   // 버섯 부수기 무진척: a no-progress step leaves out the object (the member the group works on now) with the choice
        var np = NoProgressNow; f.WatchStalled = np.Stalled; f.WatchTravelLike = np.TravelLike;
        if (partial) f.ReplanPending = true;
        if (AITestSwitches.GatherHand || Goal.fromAbove) GatherHandFill(server, player, prepared, o, cands, rows, f);   // 채집 손 규칙 (AIBrain.GatherHand.cs): the facts the hand rules read — 검수 K5: at a K3 step (위에서정함) with or without the switch

        GatherMoreFill(server, player, prepared, o, cands, rows, f);   // gathermore (AIBrain.GatherMore.cs): this member's mark; past the count the rows' More / MoreOut
        if (MoveRulesGather) GatherNoWayFill(prepared, f);   // 채집 NoWay 읽기 (AIBrain.GatherNoWay.cs, movecommon.on): the build's NoWay / Later marks (null otherwise)
        var d = st.Decide(rows, f, P);
        GatherMoreAfter(st, d, f);   // gathermore: a retreat, a one-hit enemy near or the script's verdict stops the keep-going

        float prepMs = RecordScriptDecision(now, prepared, o, cands, partial ? "채집 스크립트: 온전한 선택지로 다시 살핌" : null);

        run.Pick = d.Index >= 0 ? cands[d.Index] : null; run.Row = d.Index >= 0 ? rows[d.Index] : null; run.Decision = d; run.Pending = true; run.Id = _reqId; run.Rev = Revision;
        string stood = cur == null && run.IdleSince >= 0f ? $" stood={now - run.IdleSince:F2}s" : "";
        AIPlayerSpikeMod.Log($"DECISION #{_reqId} SCRIPT rule={d.Rule} pick={(run.Pick != null ? $"[{run.Pick.kind} {run.Pick.key}]" : "[none]")} tier={(d.Tier == "" ? "-" : d.Tier)} why='{d.Why}' trigger='{Trim(prepared.Trigger, 80)}' choices={cands.Count}"
            + $" similar={d.Similar} seed={d.Seed} draw={d.Draw} steps={st.StallSteps} fails={st.FailsInRow} excluded={st.ExcludedCount(now)} hp={o.health}/{o.maxHealth} hunger={o.hunger} have={f.GoalCount}{stood} running={(cur != null ? cur.Key : "-")} prep={prepMs:F1}ms");
        if (AITestSwitches.GatherHand || Goal.fromAbove) GatherHandLog(st);   // 채집 손 규칙: SCRIPT-HAND / SCRIPT-HAND-OUT lines and the scene events hand / hand_out, a K3 step's end (K5)
        if (AITestSwitches.DecisionLog)
        {
            var fsb = new System.Text.StringBuilder();
            foreach (var c in cands) fsb.Append($" || {c.value} [{c.kind} {c.key}] {c.desc}");
            AITestSwitches.Write($"DECISION #{_reqId} SCRIPT-CHOICES rev={_reqRev} options({cands.Count}):{fsb}");
        }
    }

    // In the brain tick, where a model answer is handled: the script's pick of the build that just finished.
    private static void GatherScriptApply(World server, Entity player, float now)
    {
        if (!_gsRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var run) || !run.Pending) return;
        run.Pending = false;
        var c = run.Pick; var d = run.Decision; var row = run.Row; run.Pick = null;
        // 폭발 벽 2차 C5: R6x lights the way's explosive wall (DetonateSkill, its key = the commit's run key)
        if (d.Detonate && c != null && row != null) { AIPlayerSpikeMod.Log(d.DetonateNote); c = AIDetonate.ScriptCandidate(c, row.DetonateKey, row.ClusterKey); }
        if (run.Rev != Revision || !GatherScriptGoal) { AIPlayerSpikeMod.Log($"DECISION #{run.Id} SCRIPT dropped (the goal changed before it was applied)"); _needCall = true; _needReason = "스크립트 선택 버림(목표가 바뀜)"; return; }
        _issuePending = false;
        if (d.Replan)
        {
            run.UpperCalls++;
            string reason = d.ReplanReason + (string.IsNullOrEmpty(_blockNote) ? "" : " 갈 수 없는 대상: " + Trim(_blockNote, 300)) + (string.IsNullOrEmpty(S._gatherFacts) ? "" : " 살펴본 것: " + S._gatherFacts);
            AIPlayerSpikeMod.Log($"SCRIPT-REPLAN #{run.UpperCalls} (decision #{run.Id}): {reason}");
            try { AIPlanner.RequestReplan(server, player, reason); } catch (Exception e) { AIPlayerSpikeMod.LogError("gather script: re-plan request failed", e); }
        }
        SceneEvent("script", AIScene.F("rule", d.Rule), AIScene.F("kind", c?.kind ?? ""), AIScene.F("key", c?.key ?? ""), AIScene.F("tier", d.Tier), AIScene.F("why", d.Why),
            AIScene.F("seed", (int)d.Seed), AIScene.F("draw", d.Draw), AIScene.F("replan", d.Replan));
        if (c == null)
        {
            // nothing to pick and nothing running: stand until the next look (the wait setting), then look again
            _retryAt = now + Settings().waitSeconds; _needCall = true; _needReason = "채집 스크립트: 고를 것이 없어 다시 살핌";
            if (run.IdleSince < 0f) run.IdleSince = now;
            return;
        }
        run.ApplyPick(server, player, now, c, row, d.Rule);
    }
}
