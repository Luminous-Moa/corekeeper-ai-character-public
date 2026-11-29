// AIBrain candidate generator, explore; ExploreTargets moved from AIBrain.Loop.cs (moved unchanged from AIBrain.Candidates.cs by the scene-replay S0 split, 설계 3판 8.2).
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
    // Per direction (E/W/N/S quadrant), the reachable open tile with the most not-yet-seen area around it (memory);
    // tiles with nothing unseen nearby are not offered (this is what stops back-and-forth between two seen ends).
    private static List<(int2 t, string dir, int novelty)> ExploreTargets(HashSet<int2> reach, AIObservation o, int2 me)
    {
        // Every reachable observed destination remains selectable; direction is a label, not a quota.
        var res = new List<(int2, string, int)>();
        foreach (var t in reach)
        {
            if (math.all(t == me)) continue;
            int2 v = t - me;
            string dir = math.abs(v.x) >= math.abs(v.y) ? (v.x > 0 ? "동" : "서") : (v.y > 0 ? "북" : "남");
            res.Add((t, dir, AIMemory.Novelty(t)));
        }
        res.Sort((a,b) => b.Item3.CompareTo(a.Item3));
        return res;
    }

    private sealed partial class CandBuild
    {
        // N1: the open bag menu skips the field steps (Walls … ExploreSteps). What only they set is set here instead, so the
        // assembly after them reads this build's state: no blocked cells of an older follow way (D16), no explore notes of
        // an older build, and the gather facts say that the field was not looked at.
        public void FieldSkipped()
        {
            fieldSkipped = true; wantExplore = false;
            S._pathBlockers.Clear(); S._pathBlockerGoal = "";
            _exploreNoPath = 0; _exploreFrontierNote = "";
            gfacts = new List<string>();
            S._blindPending = false; S._blindNote = ""; S._blindOpen = false;   // 못 본 곳 파기: no search asked by this build
        }

        // 반복오류 2026-11-11: direct "dig out" choices — the nearest remembered exploration ends by known route (walk and
        // diggable walls, AITunnel.FrontierJob: the same search the list's travel branch uses, its last result while not
        // older than 60 s / 20 tiles, else a background job and the call is asked again when it is done). why: the fact the
        // choice starts with (null: not wanted now).
        const float DigOutFreshSeconds = 20f; const int DigOutFreshTiles = 10;
        // 못 본 곳 파기 (사용자 결정 2026-11-15 "파고 들어가게 고치자", MoveRunParams.DigBlindMaxWalls): blind — the same way out opened
        // for the move rules when there is no new ground on foot and no verdict dig (BlindDigWhy): the ends in MoveBlindRules.Order
        // (toward the destination / the most not-seen ground), ways within DigBlindMaxWalls walls and DigBlindMaxWalkTiles walked
        // tiles, planned round explosive walls, none through the base's own edge or a wall someone else made, left out after their
        // failures (the verdict digs' FailNote); the choice is digBlind (the rules' M-못본곳파기). The watch's own (blind false) as before.
        private IEnumerable<int> DigOutSteps(string why, bool blind = false)
        {
            if (why == null || prefetch || !wantExplore || cur is TunnelSkill || !canMine) yield break;
            // 탐험 지도 판정: the map verdict gave a way through walls already (JudgeDigs) — the remembered exploration ends and
            // their route plans are the fallback for when it has none within its limits
            if (lDigExplore.Exists(c => c.exploreDig != 0)) yield break;
            if (query.Open && query.Branch == "travel") yield break;   // the open travel branch lists these ends itself
            var st = S; float tf = Time.realtimeSinceStartup;
            bool have = st._frontier != null;
            float age = tf - st._frontierAt; int moved = have ? math.cmax(math.abs(st._frontierTile - me)) : 999;
            if (!(have && age < DigOutFreshSeconds && moved <= DigOutFreshTiles) && st._fJob == null)   // a new search only when the last one is old or far (this runs on every build while wanted)
            {
                st._fJob = new AITunnel.FrontierJob(server, player, t => false); st._fJobStarted = tf; st._fJobFrames = 0;
                st._fJobCalc = AIWCalc.Begin("explore.frontier", tf, new[] { new KeyValuePair<string, string>("start", st._fJob.Start.x + "," + st._fJob.Start.y), new KeyValuePair<string, string>("me", me.x + "," + me.y) });
            }
            if (!(have && age < 60f && moved <= 20)) { st._fPending = true; if (blind) st._blindPending = true; yield break; }   // asked again when the job is done
            AILiveWorld.Active?.UseCalc(st._frontierCalc?.Id, age, moved, "explore.frontier");
            var ends = new List<(int2 t, string dir, int novelty, int cost)>(st._frontier);
            var bq = blind ? AIBrain.MoveScriptBlindQueue(server, player, ends.ConvertAll(e => (e.t.x, e.t.y, e.novelty, e.cost)), me, BlindAvoid(ends)) : null;
            if (!blind) ends.Sort((a, b) => a.cost.CompareTo(b.cost));
            int added = 0, tries = 0; float tnow = Time.realtimeSinceStartup; var tried = new List<(int x, int y, int r)>(); bool ranOut = false;
            for (int qn = 0; ; qn++)
            {
                int qi = bq != null ? bq.Next() : qn < ends.Count ? qn : -1;   // 재검수 K3: blind — the near ends' two plans, then the rest (MoveBlindRules.Queue)
                if (qi < 0) { ranOut = true; break; }   // 호스트 문 검수 1 M2: every end of the queue planned or skipped — a whole round
                var f = ends[qi];
                if (added >= AINoProgress.DigOutChoices || tries >= AINoProgress.DigOutPlanTries) break;
                string k = $"dig:{f.t.x},{f.t.y}";
                if (k == curKey || lDigExplore.Exists(c => c.key == k) || DirectRoute(k)) continue;
                if (blind && BlindNearTried(f.t, tried)) continue;   // 검수 1 K1: not another plan into the heap of one just refused
                if (blind) { AICandidateAssembler.FailNote(_fails, k, tnow, FailMemorySeconds, out bool leaveOut); if (leaveOut) continue; }
                TunnelPlan plan = null; string planWhy = ""; tries++; bq?.Planned();
                foreach (var step in AheadPlan(f.t, noExplosive: blind)) yield return step;   // 모드성능 S2: the dig-out way, ahead in steps
                try { plan = blind ? AIBrain.MoveScriptBlindPlan(server, player, f.t, out planWhy) : PlanC(server, player, f.t, out planWhy); } catch (Exception e) { AIPlayerSpikeMod.LogError("brain: dig-out plan failed", e); }
                yield return 0;
                if (plan == null) { blocks.Add($"{f.dir}쪽 기억한 탐색 끝 ({f.t.x},{f.t.y}): {planWhy}"); if (blind) BlindRefused(f.t, tried, tnow, true); continue; }
                bool heap = false; string no = blind ? AIBrain.MoveScriptBlindNo(server, player, tr, plan, out heap) : null;
                if (no != null) { blocks.Add($"{f.dir}쪽 못 본 곳 파기 ({f.t.x},{f.t.y}): {no}"); BlindRefused(f.t, tried, tnow, heap); continue; }
                bool isWall = tr.HasWall(f.t, out _, out _, out _);
                // 이동 공용화 검수 1 M2 (movecommon.on; blind is the move rules' own, never at a gather step): the watch's way out goes round the
                // walls someone else made (searched in steps); none — the end is not offered: BuildContext.NoWay othersWall by its key, and
                // NoWay["digout"] while every end with a way so far had one only through such walls and none was offered
                if (AIBrain.MoveRulesGather) foreach (var step in AIBrain.MoveCommonWaySteps(server, player, f.t, plan)) yield return step;
                if (AIBrain.MoveRulesGather) plan = AIBrain.MoveCommonDigWay(server, player, k, f.t, plan, ref planWhy, AIBrain.MoveCommonDigOut);
                if (AIBrain.MoveRulesGather && plan == null) { blocks.Add($"{f.dir}쪽 기억한 탐색 끝 ({f.t.x},{f.t.y}): {planWhy}"); continue; }
                float secs = plan.EstimatedSeconds;   // 검수 3 M5: the whole trip (a far end: the first leg + the estimated rest), as the other options
                lDigExplore.Add(new AICandidate { kind = "dig", key = k, tile = f.t, digWall = isWall, digOut = true, targetLabel = $"{f.dir}쪽 기억한 탐색 끝", progress = Goal.kind == GoalKind.Explore,
                    desc = (blind ? "못 본 곳으로 벽을 파 들어가기(기억한 탐색 끝으로)" : AINoProgress.DigOutHead(plan.walls.Count)) + $" — {why}. {f.dir}쪽 ({f.t.x},{f.t.y}) {math.distance(o.pos.xz, (float2)f.t):F0}칸(전에 본 구역의 끝). 아는 길 {plan.path.Count}칸, 부술 벽 {plan.walls.Count}개{(plan.walls.Count > 0 ? $"({plan.WallSummary()})" : "")}, 예상 약 {secs:F0}초. 거기 서면 새로 보일 구역 {f.novelty}칸(4x4 단위, 탐색 기억 기준).{Toward(o, f.t)}" });
                if (blind) AIBrain.MoveScriptBlindMark(lDigExplore[lDigExplore.Count - 1]);
                AIBrain.MoveCommonTrappedMark(lDigExplore[lDigExplore.Count - 1]);   // 이동 갇힘 파나감 2: the watch's end kept while trapped walks with no wall closed
                added++;
            }
            if (blind) { MoveBlindRules.RoundAfter(ranOut, added, tnow, ref st._blindRound, ref st._blindOpenSince); st._blindOpen = !st._blindRound; }   // 호스트 문 검수 2 N1·N2: closed by running out or by an offer
            if (blind && added == 0) st._blindNote = (ends.Count == 0 ? "기억한 탐색 끝 없음" : $"기억한 탐색 끝 {ends.Count}곳 가운데 {tries}곳을 봤고 {AIBrain.MoveScriptBlindLimits} 안에서 팔 수 있는 길 없음")
                + (bq != null && bq.Fenced > 0 ? $", 목적지에서 멀어지는 끝 {bq.Fenced}곳은 헤맴 상한 밖이라 뺌" : "");   // 호스트 문 검수 1 M2
            if (added > 0) AIPlayerSpikeMod.Log($"BRAIN: dig-out choices {added} ({why}){(blind ? " [blind]" : "")}; frontier result {age:F0}s old, moved {moved}");
        }

        // 탐험 지도 판정 2026-11-11 (Core/AIExploreJudge.cs; 사용자 결정 "정보를 주는 게 아니라 계산모델을 따로 두고 판정만 주입"):
        // ground this character cannot walk to, behind the fewest walls its pick breaks now, as dig choices (kind dig →
        // TunnelSkill plans the real way when it starts). Everything is read from the observed map (AITravel: known and
        // new are judged by sight); of the game only the wall of a blocked cell of that map is read (its tileset → health and
        // damage reduction against the planned mining damage) — a cell this character has observed, in view or not, the
        // same read the dig planner makes. No route plan and no search job runs here, nor later in the build for these
        // choices (AssembleSteps leaves exploreDig out of its route plans) — so a wall on the way must be safe by the
        // verdict itself: no wall of the base's own edge, no explosive wall. wayOut: the no-progress watch asks for the
        // way out (ground seen to its end counts, and the choices go in front: digOut).
        // 못 본 곳 파기 검수 1 K1: the points the ends near which are not planned — refused lately (S._blindAvoid) and failed lately
        // (the brain's failure memory of an end's key, MoveBlindRules.FailedSeconds: longer than the rules' leave-out); an end
        // refused / without a way now is remembered and its neighbours are skipped in this build (tried)
        // 재검수 K2 (HEAD 결정): a refusal by the walls / walked tiles limits covers that end only; no way, the base's edge, someone
        // else's wall and a failure lately cover the neighbours within ClusterTiles (MoveBlindRules.RefuseRadius)
        private List<(int x, int y, int r)> BlindAvoid(List<(int2 t, string dir, int novelty, int cost)> ends)
        {
            float tnow = Time.realtimeSinceStartup; var pts = new List<(int x, int y, int r)>(); var sb = S;
            // 호스트 문 검수 2 N1: another goal or another world — the refusals and the round of the one before are dropped
            if (MoveBlindRules.NewScope(AIGoals.GoalRevision, AIPlayerSpikeMod.WorldId, ref sb._blindRev, ref sb._blindWorld)) { sb._blindAvoid.Clear(); sb._blindRound = false; sb._blindOpenSince = -1f; }
            MoveBlindRules.ForgetRefused(S._blindAvoid, tnow, S._blindRound);   // 호스트 문 검수 1 M2: let go only after a whole round (not on each one's own clock)
            foreach (var a in S._blindAvoid) pts.Add((a.x, a.y, a.r));
            foreach (var e in ends) if (_fails.TryGetValue($"dig:{e.t.x},{e.t.y}", out var ff) && tnow - ff.last <= MoveBlindRules.FailedSeconds) pts.Add((e.t.x, e.t.y, MoveBlindRules.RefuseRadius(true)));
            return pts;
        }
        private static bool BlindNearTried(int2 t, List<(int x, int y, int r)> tried) => MoveBlindRules.Covered(t.x, t.y, tried);
        private void BlindRefused(int2 t, List<(int x, int y, int r)> tried, float tnow, bool heap) { int r = MoveBlindRules.RefuseRadius(heap); tried.Add((t.x, t.y, r)); S._blindAvoid.Add((t.x, t.y, tnow + MoveBlindRules.RefusedSeconds, r)); }
        // 못 본 곳 파기: wanted for this build — the move rules are in charge of an exploration (or of a dest step with no walk to the
        // destination), the verdict judged this build and found no new ground on foot and gave no dig; null: not wanted (as before)
        private bool _judgedNow;
        private string BlindDigWhy()
        {
            if (!AIBrain.MoveScriptBlindWanted(lCraft)) return null;
            if (!_judgedNow || JudgeWalk.New || lDigExplore.Exists(c => c.exploreDig != 0)) return null;
            return "걸어서 갈 새 곳도, 지도 판정의 파는 길(본 땅까지 벽 4개·30칸 안)도 없음";
        }
        public AIExploreJudge.ExitVerdict JudgeWalk;   // this build's whole-map verdict (new ground on foot from here; or none, and whether the walk left the judged window)
        private void JudgeDigs(bool wayOut)
        {
            // 검수 1 고칠 것 6: not in a prefetch (it asks what comes after the running action: "여기서 N칸" and the target cell are from where the body stands now)
            if (prefetch || !wantExplore || cur is TunnelSkill || !canMine) return;
            if (query.Open && query.Branch == "travel") return;   // the open travel branch lists its own ways
            // 이동기지벽 B (2026-11-17, investigate-4d.md 1-1): the view read into the walk map before the verdict — after a hold, a teleport
            // or a respawn the first build judged the memory of before (the view is read in AITravel.Compose, after this). Its own clock
            // (every 0.5 s): one read per build at most, and Compose's read after it is then skipped. 검수 1 하4: forced when the body is
            // more than 2 tiles from where the last verdict read it (a teleport, a respawn within the clock's 0.5 s)
            if (AIBrain.WalkBandOn) AITravel.ObserveView(server, player, AIBrain.JudgeViewMoved(me));   // 하5 고침: only where the bands are read (as before the branch under the rollback switches and the step script)
            var at = AITravel.Cell(me);
            var look = AITravel.Judge(at);
            JudgeWalk = look.Walk; _judgedNow = true;
            int dmg = est; var byTileset = new Dictionary<int, int>(); var byRoot = new Dictionary<int, int>();
            bool moveOthers = AIBrain.MoveRulesWalk;   // 이동탐험 커밋 5 사용자 결정 3, 이동 공용화 사용자 결정 A: while the move rules walk (false with the move script off or not in charge, and movecommon.on not there: as before)
            // 검수 2 고칠 것 1: what the way may cross is what the dig walk breaks on its way, by the planner's own hit rule
            // (AIPathBreak.Hits; AITunnel prices a wall with the planned mining damage and a big-root tile with the root
            // damage and cuts it with RootSkill). > 0 a wall, < 0 a big root, 0 not crossed.
            int rootDmg = canRoot ? AITunnel.PlannedDamage(server, player, out _, out _, wall: false) : 0;
            // 이동 문 고침 G15 → 이동기지벽 (2026-11-17, 사용자 결정 '기지는 다 공통 — 내 벽·네 벽 없음', '나갈 길이 벽뿐이면 파고 나감';
            // investigate-4d.md): under the same rule no base wall of ANY member's plan, this character's own too — the shared
            // judgment (Core BasePlanMap.InAnyBaseWall: the ring next to the room and the walls joined to it within 2 of the room, the
            // plan's edge tiles; whatever the material: the outer ring, a ring cell behind a chest). One wall reader for the whole
            // verdict (the band is made once per plan and reader; 검수 1 하3: the character's reader of this frame, AIBrain.MoveWallReader).
            // The plans as AIEdge.BasePlans gives them. Off (moveOthers false): not read, the verdict as before. The own edge rule
            // (AIEdge.OpensEdge) as before — 검수 1 하1: but the trapped look below lets go of it too (whose wall it is does not matter
            // when the only way out is through it; the walk of such a dig opens the edge: TunnelSkill.TrappedEdgeFor)
            // 이동기지벽 검수 4 (하): the band filter whenever the walk keeps the bands closed (AIBrain.WalkBandOn) — moveOthers exactly under
            // the rollback switches and while the step script owns the step (the verdict as before the branch then)
            List<BasePlanMap> basePlans = null; Func<(int x, int y), bool> bandWall = null; bool planFilter = false, edgeRule = true;
            if (AIBrain.WalkBandOn) { try { basePlans = AIEdge.BasePlans(); if (basePlans.Count > 0) bandWall = AIBrain.MoveWallReader(server); } catch (Exception e) { AIPlayerSpikeMod.LogError("brain: base plans for the map verdict failed (not read)", e); } planFilter = bandWall != null; }
            Func<AITravelRules.Cell, int> hits = c =>
            {
                var t = AITravel.Tile(c);
                tr.Read(t, out var cell);   // 칸 읽기 빠른 길 3: one pass gives the last wall and the first big root (was HasWall, then a Layers list)
                TileCD w = cell.Wall;
                if (!cell.HasWall)
                {
                    if (rootDmg <= 0) return 0;
                    if (cell.HasRoot)
                    {
                        var layer = cell.Root;
                        if (!byRoot.TryGetValue(layer.tileset, out int rh))
                        { rh = AIPathBreak.Hits(AIWallData.TryGetTile(server, TileType.bigRoot, layer.tileset, out int rhp, out int rred, out _), rhp, rred, rootDmg); byRoot[layer.tileset] = rh; }
                        return -rh;                                                      // a big root the walk cuts (0: the tool is short)
                    }
                    return 0;                                                            // water, a pit, an object's cell: not crossed
                }
                if (edgeRule && AIEdge.PlanActive && AIEdge.OpensEdge(t)) return 0;      // the base's own edge is not a way out (검수 1 하1: but trapped)
                if (moveOthers && AIBrain.MoveScriptOthersWall(server, player, t, w.tileset)) return 0;   // 이동탐험 커밋 5 사용자 결정 3: the move rules break no wall someone else made
                if (planFilter && !DigFillRules.On && BasePlanMap.InAnyBaseWall(basePlans, t.x, t.y, bandWall)) return 0;   // 이동기지벽: nor a base wall of any member's base (own included); 기지벽 파고메우기 커밋 4 · 검수 2 상1 (B5): digfill on — costs as any wall (the walk digs and fills it), the trapped look below kept (planFilter: the plans read)
                if (!byTileset.TryGetValue(w.tileset, out int h))
                {
                    h = AIPathBreak.Hits(AIWallData.TryGet(server, w.tileset, out int hp, out int red, out ObjectID wallObj), hp, red, dmg);
                    if (h > 0 && AIWallData.RiskText(server, wallObj) != "") h = 0;       // an explosive wall: not on a way offered without its hazard fact
                    byTileset[w.tileset] = h;
                }
                return h;                                                                // 0: the tool is short for this wall
            };
            float tnow = Time.realtimeSinceStartup;
            int digKey = dmg * 4096 + rootDmg;
            var digs = look.Digs(hits, planFilter ? MoveStepRules.JudgeKeyOthers(digKey, basePlans, "", true) : digKey);   // 이동기지벽: every plan's map in the key ("": none left out)
            bool trapped = false;
            // 이동 문 고침 G15 → 이동기지벽: within a base's reach (any member's, own too: BasePlanMap.InAnyReach) with no dig left by that
            // filter — one more look without it. Trapped is the shared definition (Core BasePlanMap.WayOut / Trapped, 고침 5d: no
            // way out of every base's reach without breaking a base wall — in order a cell out reached on foot, a door out, new ground on
            // foot, a way through walls that are no base wall; else "none"): then those ways are offered — through Pick below as any dig
            // (failure memory, the fewest fact) — and the watch's way out of this build keeps its ends too (AIBrain.MoveCommonJudgeTrapped;
            // their walks close nothing: MoveCommonTrappedMark). Not read with moveOthers false
            if (planFilter && digs.Count == 0 && BasePlanMap.InAnyReach(basePlans, me.x, me.y))
            {
                planFilter = false; moveOthers = false; edgeRule = false;   // 이동 갇힘 파나감 2 (HEAD 2026-11-16): the look again lets go of the base walls AND the walls someone else made (검수 1 하1: and the own edge)
                var withoutDigs = look.Digs(hits, MoveStepRules.JudgeKeyTrapped(digKey)); int without = withoutDigs.Count;
                string baseOut = "";
                if (without > 0)
                {
                    var doorsNear = new List<(int x, int y)>();
                    try { foreach (var dt in AIDoorFacts.InWindowLastByTile(server, me, AIExploreJudge.Radius).Keys) if (AIEdge.PassDoorTile(dt)) doorsNear.Add((dt.x, dt.y)); }
                    catch (Exception e) { AIPlayerSpikeMod.LogError("brain: the doors near for the map verdict's way out failed (none read)", e); }
                    baseOut = BasePlanMap.WayOut(basePlans, me.x, me.y, look.Walk.New, c => look.WalkSteps(new AITravelRules.Cell(c.x, c.y)) >= 0, c => look.State(new AITravelRules.Cell(c.x, c.y)) == 1, doorsNear, bandWall);
                    if (AIBrain.MoveBaseStopHeld(server, player, baseOut)) AIPlayerSpikeMod.Log($"BRAIN: explore-judge at ({me.x},{me.y}): the way out reads wallout, but the walks ended on the base walls again and again — held trapped");   // 검수 1 중3
                    else if (baseOut != "none") AIPlayerSpikeMod.Log($"BRAIN: explore-judge at ({me.x},{me.y}): the dig ways break a base wall, but there is a way out ({baseOut}) — not trapped, the base walls stay closed");
                }
                // 이동 갇힘 파나감 (사용자 결정 2026-11-16): no way out — the digs without the filter are offered (dig out), no mark
                trapped = without > 0 && (BasePlanMap.Trapped(baseOut, false) || AIBrain.MoveBaseStopHeld(server, player, baseOut));   // 검수 1 중3: or held by repeated base wall stops
                if (trapped)
                {
                    digs = MoveStepRules.JudgeDigsOffered(digs, withoutDigs, trapped);
                    AIPlayerSpikeMod.Log($"BRAIN: explore-judge at ({me.x},{me.y}): no way out on foot — dig ways past the base perimeter offered (trapped, {without})");
                }
            }
            AIBrain.MoveCommonJudgeTrapped(trapped, judged: true);
            var picked = AIExploreJudge.Pick(digs, wayOut, look.Walk.New, d =>
            {
                string k = AIExploreJudge.DigKey(d);
                if (k == curKey || lDigExplore.Exists(c => c.key == k) || DirectRoute(k)) return true;
                AICandidateAssembler.FailNote(_fails, k, tnow, FailMemorySeconds, out bool leaveOut);   // left out after its failures: the next one takes its place
                return leaveOut;
            });
            int fewest = AIExploreJudge.FewestIndex(picked);   // sim-5: the one of two that breaks the fewest cells says so
            for (int pi = 0; pi < picked.Count; pi++)
            {
                var d = picked[pi];
                var ch = AIExploreJudge.ChoiceOf(d, at, wayOut, Goal.kind == GoalKind.Explore, pi == fewest);
                // digEdgeOk empty: the dig walk stops rather than open a base edge wall the choice did not state; digArrive: it ends
                // only on the offered ground (검수 1 고칠 것 1); exploreDig also makes the walk refuse a route through an explosive wall
                lDigExplore.Add(new AICandidate { kind = "dig", key = ch.Key, tile = new int2(ch.X, ch.Y), digWall = false, digOut = ch.Front, digEdgeOk = new List<int2>(), digArrive = ch.Arrive,
                    exploreDig = ch.Mark, targetLabel = ch.Label, progress = ch.Progress, desc = ch.Desc });
                AIBrain.MoveCommonTrappedMark(lDigExplore[lDigExplore.Count - 1]);   // 이동 갇힘 파나감 2: trapped — its walk closes no wall
            }
            string line = $"explore-judge at ({me.x},{me.y}): on foot {look.Reached} cells{(look.WalkComplete ? "" : "+")}, new ground on foot {(look.Walk.New ? look.Walk.Steps + " steps" : "none")}; dig choices {picked.Count}"
                + (picked.Count > 0 ? " [" + string.Join(" | ", picked.ConvertAll(d => $"{AIExploreJudge.DigKey(d)} walls {d.Walls} roots {d.Roots} steps {d.Steps} {(d.New ? "new" : "known")}")) + "]" : "") + (wayOut ? " (way out wanted)" : "");
            if (JudgeLogChanged(line)) AIPlayerSpikeMod.Log($"BRAIN: {line}; damage {dmg} / root {rootDmg}, look {AITravel.LastJudgeMs:F2} ms (#{AITravel.JudgeCount}), work {look.Work}");
        }

        public IEnumerable<int> ExploreSteps()
        {
            // explore: walking to reachable open tiles in view AND digging toward unseen area are offered together with
            // comparable facts (path length, walls, estimated hits and seconds, cells that would come into view); the
            // decision model chooses (user decision 2026-11-03: no program rule that hides digging when a walk exists).
            // A gather goal looks for new ground when nothing in view can move it forward now: no mine/root/break or dig
            // toward a goal item that is a goal step, not about to be left out (two failures) and doable by the body.
            // Counting such options made a goal stall with "탐험할 새 구역 없음" although exploring was never looked at
            // (2026-11-04 넷이 함께 플레이 2차 t=746.5: both big roots in view left out after "길 없음" twice; tool-short goal
            // walls in view did the same). Free time explores nearby (in-view walks and screen-edge digs, no far frontier).
            // Hunger-only food options (break a plant / dig to one, not the goal's) carry progress=false, so they do not
            // stand in for the goal here either (먹거리 자급 1).
            // Availability is independent of the current goal. Generic exploration is progress only for Explore.
            wantExplore = true;
            gfacts = new List<string>();
            if (gatherOre)
            {
                int mineN = lMine.FindAll(c => c.kind == "mine").Count, mineOk = lMine.FindAll(c => c.kind == "mine" && c.progress).Count;
                int objN = lMine.FindAll(c => c.kind != "mine" && c.progress).Count;   // goal objects only (not hunger-only food)
                gfacts.Add($"보이는 목표 품목 벽 {mineN}개(닿는 것{(mineN > mineOk ? $", 그중 도구 부족 {mineN - mineOk}개" : "")})");
                if (objN > 0) gfacts.Add($"부수거나 캘 물체·뿌리 {objN}개");
                gfacts.Add($"보이는 채집 대상의 개별 경로는 채집·이동 목록에서 대상을 고른 뒤 확인");
                gfacts.Add($"기억한 목표 광석 {AIMemory.CountOres(wantedFirst)}곳(개별 경로는 목록에서 대상 선택 후 확인)");
                int lo = lMine.FindAll(c => c.progress && LeftOut(c.key)).Count + lDig.FindAll(c => c.progress && LeftOut(c.key)).Count + lRemember.FindAll(c => LeftOut(c.key)).Count;
                if (lo > 0) gfacts.Add($"그중 되풀이 실패로 잠시 뺀 것 {lo}개");
                if (!canMine) gfacts.Add($"캐기·파기 불가: {noMine}");
            }
            const float WalkTilesPerSecond = AIMoveEstimate.WalkSpeed, SecondsPerHit = AIMoveEstimate.SecondsPerHit;
            _exploreNoPath = 0;
            var ex = ExploreTargets(reach, o, me);
            int2? curWalk = null;
            if (cur is GotoSkill && curKey.StartsWith("goto:")) { var sp = curKey.Substring(5).Split(','); if (sp.Length == 2 && int.TryParse(sp[0], out int wx) && int.TryParse(sp[1], out int wy)) curWalk = new int2(wx, wy); }
            foreach (var e in ex)
            {
                string k = $"goto:{e.t.x},{e.t.y}";
                if (k == curKey) continue;
                // the best tile per direction moves with the AI, so "walk east" got a new target (and key) on every call and
                // choosing it again restarted the walk: while an explore walk runs, its direction is the "continue" option

                // nor a walk to (nearly) the same tile picked for another direction (goto:68,-102 -> goto:68,-103 -> goto:67,-101,
                // ai2 swarm3): the same move under another key

                // path length from the in-view walk flood (BFS steps), not a tunnel plan per target (~5-10 ms each)
                int len = _reachDist.TryGetValue(e.t, out int bfs) ? bfs : (int)math.ceil(math.distance(o.pos.xz, (float2)e.t));
                lExplore.Add(new AICandidate { kind = "explore", key = k, tile = e.t, progress = Goal.kind == GoalKind.Explore, exploreDirection = e.dir,
                    desc = $"탐험 이동(걷기) — {e.dir}쪽 열린 길 ({e.t.x},{e.t.y}). 길 {len}칸, 부술 벽 0개, 예상 약 {len / WalkTilesPerSecond:F0}초. 거기 서면 새로 보일 구역 {e.novelty}칸(4x4 단위, 탐색 기억 기준).{Toward(o, e.t)}" });
            }
            // Visible wall/tunnel targets are provided individually by Walls/DigOre.
            // Nothing new within one screen (e.g. at the core: the seen area reaches farther than a screen everywhere):
            // offer the nearest remembered frontier per direction by known route (U.explore-core-start, 2026-11-04).
            _exploreFrontierNote = "";
            // A running explore walk is new ground in view (offered as "continue"), so "nothing new within one screen" would be
            // false: Claude flipped between its walk and a remembered frontier 32 tiles away that said so (ai2 swarm1 #6).
            bool walkingToNew = !prefetch && cur is GotoSkill && (cur.Tag ?? "").StartsWith("explore:");   // a prefetch asks what comes after it
            if (query.Open && query.Branch == "travel" && wantExplore && !(cur is TunnelSkill) && !walkingToNew)
            {
                float tf = Time.realtimeSinceStartup;
                var t0 = System.Diagnostics.Stopwatch.StartNew();
                // The search took 60-100 ms (~9000 tiles) and ran on every combat call (one frame each, ai2 2026-11-04).
                // Now: fresh result reused (3 s / 2 tiles; in combat 15 s / 10 tiles), otherwise a new search runs as a
                // background job a few hundred tiles per frame (AIBrain.Tick) and this call uses the last result if it is
                // not too old (60 s / 20 tiles: the remembered frontier is far away and changes slowly). Only with no usable
                // result at all does the search run here at once.
                var st = S;
                List<(int2 t, string dir, int novelty, int cost)> fr = null; int expanded = 0;
                bool fight = o.enemies.Exists(x => x.dist <= Settings().combatRange);
                bool have = st._frontier != null;
                float age = tf - st._frontierAt; int moved = have ? math.cmax(math.abs(st._frontierTile - me)) : 999;
                bool fresh = have && age < (fight ? 15f : 3f) && moved <= (fight ? 10 : 2);
                Func<int2, bool> skipF = t => false;
                if (fresh) { fr = st._frontier; AILiveWorld.Active?.UseCalc(st._frontierCalc?.Id, age, moved, "explore.frontier"); }   // scene replay S0w (2.5 (나)): the scene names the calculation record
                else
                {
                    if (st._fJob == null)
                    {
                        st._fJob = new AITunnel.FrontierJob(server, player, skipF); st._fJobStarted = tf; st._fJobFrames = 0;
                        st._fJobCalc = AIWCalc.Begin("explore.frontier", tf, new[] { new KeyValuePair<string, string>("start", st._fJob.Start.x + "," + st._fJob.Start.y), new KeyValuePair<string, string>("me", me.x + "," + me.y) });
                    }
                    if (have && age < 60f && moved <= 20) { fr = st._frontier; AILiveWorld.Active?.UseCalc(st._frontierCalc?.Id, age, moved, "explore.frontier"); }   // stale but usable while the job runs
                    else
                    {
                        // No usable result (first decision after a new goal or a respawn): the whole search in this frame was
                        // the 70-104 ms prep spike. Now the job runs in the background (~0.5 s) and this decision has no
                        // remembered-frontier option; the goal does not end meanwhile, and the brain asks again when the job
                        // is done (AIBrain.Tick, "탐색 끝 찾기 끝남").
                        st._fPending = true;
                        fr = new List<(int2 t, string dir, int novelty, int cost)>();
                    }
                }
                _msFrontier += t0.Elapsed.TotalMilliseconds;
                int added = 0;
                foreach (var f in fr)
                {
                    string k = $"dig:{f.t.x},{f.t.y}";
                    if (k == curKey) continue;
                    DeferRoute(k, f.t, $"{f.dir}쪽 기억한 탐색 끝 ({f.t.x},{f.t.y})", (plan, why) =>
                    {
                    // 이동 공용화 검수 1 M2 (movecommon.on): as the gather dig ways — round the walls someone else made, none: not offered (BuildContext.NoWay)
                    if (AIBrain.MoveRulesGather) plan = AIBrain.MoveCommonDigWay(server, player, k, f.t, plan, ref why);
                    if (plan == null) { blocks.Add($"{f.dir}쪽 기억한 탐색 끝 ({f.t.x},{f.t.y}): {why}"); return; }
                    bool isWall = tr.HasWall(f.t, out _, out _, out _);
                    float secs = plan.EstimatedSeconds;   // 검수 3 M5: the whole trip (a far end: the first leg + the estimated rest), as the other options
                    lDigExplore.Add(new AICandidate { kind = "dig", key = k, tile = f.t, digWall = isWall, targetLabel = $"{f.dir}쪽 기억한 탐색 끝", progress = Goal.kind == GoalKind.Explore,
                        desc = $"탐험 이동(기억한 탐색 끝으로) — 화면 안에는 새로 보일 곳이 없음. {f.dir}쪽 ({f.t.x},{f.t.y}) {math.distance(o.pos.xz, (float2)f.t):F0}칸, 지금 화면 밖(전에 본 구역의 끝). 아는 길 {plan.path.Count}칸, 부술 벽 {plan.walls.Count}개{(plan.walls.Count > 0 ? $"({plan.WallSummary()})" : "")}, 예상 약 {secs:F0}초. 거기 서면 새로 보일 구역 {f.novelty}칸(4x4 단위, 탐색 기억 기준).{Toward(o, f.t)}" });

                    });
                    yield return 0;
                    added++;
                }
                _exploreFrontierNote = $"frontier search: expanded {expanded} tiles in {t0.ElapsedMilliseconds} ms, found {fr.Count}, catalogued {added}";
                AIPlayerSpikeMod.Log($"BRAIN: nothing new within one screen; {_exploreFrontierNote}");
            }
            yield return R2Split;   // 모드성능2 R2: the walk targets in view | the map verdict's digs (cand.judge) and the way out
            // 반복오류 2026-11-11 (무진척 감시; 사용자 결정 "같은 공간을 배회하면 벽을 부수는 선택지를 우선순위로 뜨게"): the way out
            // through walls to a remembered exploration end is otherwise only inside the gather/move list's travel branch
            // (above). While the watch says the character wanders without progress under an exploration / movement goal
            // (AIBrain.DigOutWanted), the nearest such ends are direct choices (the route planned here, at most
            // AINoProgress.DigOutChoices); NoProgressSurface brings them to the front.
            // 반복오류 A / 검수 1 고칠 것 2: offered only while the watch says so (AINoProgress.DigOutWanted). That no walk from
            // here shows anything new (AITravel.ClosedSpace) is said on the choice as a fact; it is the ordinary state of a
            // seen cave, so by itself it neither offers the choice nor starts the search for exploration ends.
            string digOutWhy = AIBrain.DigOutWanted ? "같은 선택을 되풀이하며 같은 곳을 맴도는 중" : null;
            if (digOutWhy != null)
            {
                try { if (AITravel.ClosedSpace(me, out int closedCells)) digOutWhy += "; " + AITravelRules.ClosedText(closedCells); }
                catch (Exception e) { AIPlayerSpikeMod.LogError("brain: closed-space check failed", e); }
            }
            // 탐험 지도 판정 2026-11-11: the dig choices from the verdict over the whole observed map — every build of an
            // exploration goal, and (any goal) while the watch asks for the way out; the remembered exploration ends below
            // are only the fallback when the verdict has no way within its limits
            AIBrain.MoveCommonJudgeTrapped(false);   // 이동 갇힘 파나감: not trapped until this build's verdict says so (JudgeDigs below; none ran: as before)
            if (AIExploreJudge.DigsOffered(Goal.kind == GoalKind.Explore, digOutWhy != null))
            {
                try { using (AIFrameProf.S("cand.judge")) JudgeDigs(digOutWhy != null); }
                catch (Exception e) { AIPlayerSpikeMod.LogError("brain: explore judge failed", e); }
            }
            // 채집 스크립트 2026-11-11: while the script runs a gather step and this build has no goal step (nothing to mine, pick
            // up or walk to for the goal), the same dig choices are built for it — the script takes them only after the walking
            // exits to new ground; the way out to known ground too once its self-recovery reached digging (GatherScriptWayOut)
            // 채집 손 규칙 (on by default, gatherhand.off turns it off; dev-04 분석 6): a remembered target is a goal step only while the hand rules have not put
            // it off — Q1 'no' takes them all out of the script's picks, which then explores; without the dig choices it walked
            // the same exits until the no-progress watch (h1: 13 picks in 13.6 s, R6d only after NOPROGRESS)
            else if (AIBrain.GatherScriptInCharge && !lMine.Exists(c => c.progress) && !lItem.Exists(c => c.progress) && !lDig.Exists(c => c.progress) && (!lRemember.Exists(c => c.progress) || AIBrain.GatherHandPutOff))
            {
                try { using (AIFrameProf.S("cand.judge")) JudgeDigs(AIBrain.GatherScriptWayOut); }
                catch (Exception e) { AIPlayerSpikeMod.LogError("brain: explore judge (gather script) failed", e); }
            }
            // 이동탐험 커밋 5 (설계 2-0): a goto / home / grave step the move rules are in charge of, with no walk to the destination
            // in this build (or the rules want a way out) — the same dig choices, for digging toward the destination
            else if (AIBrain.MoveScriptDestDigs(lCraft))
            {
                try { using (AIFrameProf.S("cand.judge")) JudgeDigs(AIBrain.MoveScriptWayOut); }
                catch (Exception e) { AIPlayerSpikeMod.LogError("brain: explore judge (move rules) failed", e); }
            }
            // 못 본 곳 파기: with the watch's way out not asked, the same way out for the move rules (BlindDigWhy)
            S._blindPending = false; S._blindNote = ""; S._blindOpen = false;
            string blindWhy = digOutWhy == null ? BlindDigWhy() : null;
            foreach (var step in DigOutSteps(digOutWhy ?? blindWhy, digOutWhy == null && blindWhy != null)) yield return step;
            _exploreOptions = lExplore.Count + lDigExplore.Count;
            if (query.Count > 0) _exploreFrontierNote += " 개별 목적지는 채집·이동 목록에서 고른 뒤 경로 확인.";
            yield return 0;
        }
    }
}
