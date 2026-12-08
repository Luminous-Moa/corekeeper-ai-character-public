// AIBrain candidate generator, gather: walls, ores, breakables, roots, remembered ores, items (moved unchanged from AIBrain.Candidates.cs by the scene-replay S0 split, 설계 3판 8.2).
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
    // crossfill2 재검수 S-f: a way that fills water beside a longer open way round — said (none: "걸어서 가는 열린 길은 없음")
    private static string OpenFillNote(World server, Entity player, int2 target, TunnelPlan dig)
    {
        if (dig == null || dig.fills.Count == 0) return "";
        var open = OpenPlanC(server, player, target, out _);
        if (open == null || ReferenceEquals(open, dig)) return " 걸어서 가는 열린 길은 없음";
        return $" 걸어서 돌아가는 열린 길({open.path.Count}칸·약 {open.EstimatedSeconds:F0}초)보다 빠름";
    }
    private sealed partial class CandBuild
    {
        public void Walls()
        {
            // walls in view        // walls in view: direct mining when a standing tile is reachable; goal ore without a reachable stand -> dig
            var match = new List<(float d, AICandidate c)>();
            var other = new List<(float d, AICandidate c)>();
            digOre = new List<(float d, int2 p, ObjectID what, bool goal, bool main, bool isOre)>();
            // 재실기 확인 G2: an unfilled secondary goal's item makes its wall a goal dig target too (as the remembered-ore path, re-review f)
            // 전투 판단지연 ① 검수 S6: a trimmed combat build builds the walls only for the goal-target ranking of a goal item in view
            // (AIExpedition.Compose): every stand-reachable wall as before (the same list, so the same ranking order) with its key,
            // tile and goal mark only — no description, no tool-short note or reduction, no dig toward an unreachable wall
            bool rankOnly = trim;
            var extraWall = new HashSet<string>(StringComparer.Ordinal);
            if (!prefetch && !rankOnly)
                try { foreach (var x in AIPlanner.ExtraGoalsNow(server, player)) if (!x.Filled) extraWall.Add(x.Item); }
                catch (Exception e) { AIPlayerSpikeMod.LogError("brain: extra goals for walls failed", e); }
            // prefetch: the wall the running action is about to break is not an option for "after it"
            int2? ending = null;
            if (prefetch && cur != null && (curKey.StartsWith("mine:") || curKey.StartsWith("dig:")))
            {
                var sp = curKey.Substring(curKey.IndexOf(':') + 1).Split(',');
                if (sp.Length == 2 && int.TryParse(sp[0], out int endX) && int.TryParse(sp[1], out int endY)) ending = new int2(endX, endY);
            }
            Func<int2, ObjectID, bool> placedWall = null;
            try { placedWall = AIWayLayer.PlacedWallCloser(server, player); } catch { }
            foreach (var w in o.wallTiles)
            {
                if (ending.HasValue && math.all(w.p == ending.Value)) continue;
                if (!AIWallData.TryGet(server, w.tileset, out int hp, out int red, out ObjectID obj)) continue;
                if (placedWall != null && placedWall(w.p, obj)) continue;
                if (AIEdge.IsProtectedWall(w.p)) continue;
                ObjectID ore = ObjectID.None;
                if (w.ore) TryOreObject(server, w.oreTileset, out ore);
                float d = math.distance(o.pos.xz, (float2)w.p);
                bool isMatch = gatherOre && (wanted.Contains(obj) || wanted.Contains(ore));
                if (!StandReachable(w.p))
                {
                    if (rankOnly) continue;
                    // 재실기 고칠 것 2 / 확인 G2: a goal item's wall (the step's item or an unfilled secondary goal's) is a goal dig target
                    bool extraMatch = extraWall.Contains(obj.ToString()) || ore != ObjectID.None && extraWall.Contains(ore.ToString());
                    digOre.Add((d, w.p, ore != ObjectID.None ? ore : obj, isMatch || extraMatch, isMatch, ore != ObjectID.None));
                    continue;
                }
                string k = $"mine:{w.p.x},{w.p.y}";
                if (k == curKey) continue;
                if (rankOnly) { (isMatch ? match : other).Add((d, new AICandidate { kind = "mine", key = k, tile = w.p, progress = isMatch && est > red, desc = $"캐기 — 벽 {obj} ({w.p.x},{w.p.y})" })); continue; }
                string tool = est <= red ? $" 도구 부족 추정(피해 {est} ≤ 감소 {red}, {estNote})." : $" 추정 피해 {est} vs 감소 {red}.";
                if (isMatch && est <= red) toolRed = MinRed(toolRed, red);
                if (isMatch && est <= red && !blocks.Exists(b => b.StartsWith("보이는 목표 품목 벽")))
                    blocks.Add($"보이는 목표 품목 벽 {obj}{(ore != ObjectID.None ? "+" + ore : "")} ({w.p.x},{w.p.y}): 도구 부족(추정 피해 {est} ≤ 감소 {red}, {estNote})");
                string risk = AIWallData.RiskText(server, obj);
                var c = new AICandidate { kind = "mine", key = k, tile = w.p, progress = isMatch && est > red,
                    desc = $"캐기 — 벽 {obj} ({w.p.x},{w.p.y}) {d:F1}칸, 벽 체력 {hp}.{tool} 부수면 {obj}{(w.ore ? $" + 광석 {(ore != ObjectID.None ? ore.ToString() : "종류 모름")}" : "")} 이(가) 나올 것으로 봄{(isMatch ? " — 목표 품목" : "")}. 길이 막히면 실패.{risk}{(AIEdge.EdgeWallNote(w.p) != "" ? " " + AIEdge.EdgeWallNote(w.p) + "." : "")}" };
                (isMatch ? match : other).Add((d, c));
            }
            match.Sort((a, b) => a.d.CompareTo(b.d));
            other.Sort((a, b) => a.d.CompareTo(b.d));
            for (int i = 0; i < match.Count; i++) lMine.Add(match[i].c);
            // explore goal: no "mine some other wall" filler (user decision 2026-11-04; nothing to explore ends the goal)
            for (int i = 0; i < other.Count; i++) lOther.Add(other[i].c);
        }

        public IEnumerable<int> DigOreSteps()
        {
            digOre.Sort((a, b) => a.d.CompareTo(b.d));
            foreach (var t in digOre)
            {
                string k = $"dig:{t.p.x},{t.p.y}";
                if (k == curKey) continue;
                // 재실기 고칠 것 2 (Wood 목표에서 "보이는 목표 광석 WallDirtBlock" 24번): only a goal item's wall is a goal dig target
                // ("보이는 채집 대상 X", counted as a goal way); another wall is "보이는 벽 X(목표 품목 아님)" and never a goal way
                string label = t.goal ? $"보이는 채집 대상 {t.what}" : $"보이는 벽 {t.what}";
                // 재실기 확인 작은 것: the header by kind (ore / wall) and goal (main step / secondary goal)
                string kindWord = t.isOre ? "광석" : "벽";
                string goalWord = t.main ? $"보이는 목표 {kindWord}" : t.goal ? $"보이는 보조 목표 {kindWord}" : "";
                string head = t.goal ? $"{goalWord} {t.what}" : $"보이는 벽 {t.what}(목표 품목 아님)";
                DeferRoute(k, t.p, $"{label} ({t.p.x},{t.p.y})", (plan, why) =>
                {
                if (plan == null) { blocks.Add($"{(t.goal ? goalWord : "보이는 벽(목표 품목 아님)")} ({t.p.x},{t.p.y}): {why}"); if (t.main && why.Contains("도구 부족")) toolRed = MinRed(toolRed, AITunnel.LastToolShortRed); return; }
                lDig.Add(new AICandidate { kind = "dig", key = k, tile = t.p, digWall = true, targetLabel = label, progress = t.main,
                    desc = $"파 들어가기 — {head} ({t.p.x},{t.p.y}) {t.d:F1}칸. 열린 길이 없어 {plan.BlockSummary()}를 뚫으며 감, 추정 타격 {plan.totalHits}회({plan.damageNote}){(plan.toolShortSeen > 0 ? (plan.sharedSearch ? $", 공유 검색에서 도구 부족 벽 {plan.toolShortSeen}개 관측" : $", 도구 부족 벽 {plan.toolShortSeen}개는 피함") : "")}. {(t.isOre ? "광석 벽" : "그 벽")}을 부수면 끝." });
                });
                yield return 0;
            }
            yield return 0;
        }

        public IEnumerable<int> BreakablesSteps()
        {
            // breakable objects that may give a wanted material: learned drops (BreakSkill.Drops) include it, or (not yet
            // learned) a wooden object while wood is wanted, or a visible food source (ripe plant, food growing on the ground,
            // AIFoodSource) that gives the wanted item or, while hungry with no food in the bag, any hunger food
            if (true)
            {
                var em0 = server.EntityManager;
                var brk = new List<(float d, Entity e, ObjectID id, float3 p, int hp, string drop, bool prog, string why, List<ObjectID> gives, bool hunger)>();
                using (AIFrameProf.S("cand.brk.scan"))   // 모드성능2 R0: the world scan of the breakables (no yield inside)
                using (var q = em0.CreateEntityQuery(ComponentType.ReadOnly<ObjectDataCD>(), ComponentType.ReadOnly<LocalTransform>(), ComponentType.ReadOnly<HealthCD>()))
                using (var ents = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                {
                    var drillSaid = new HashSet<ObjectID>();   // 첫채집: the ore boulder note once a kind per build
                    foreach (var e in ents)
                    {
                        if (e == player || em0.HasComponent<PlayerGhost>(e) || em0.HasComponent<EnemyCD>(e) || em0.HasComponent<TileCD>(e) || em0.HasComponent<PickUpItemCD>(e)) continue;
                        if (em0.HasComponent<PlayerGraveCD>(e)) continue;   // 실기 D9: a grave is offered only as "내 무덤 열기" (AIGrave), never as a break target
                        // 모드성능2 R1 P2 (design-2.md 3-①): the view first — every test below is a read joined by "and", so one out of
                        // view is left out as before, without its drop text, name test and food facts (a world scan of strings)
                        float3 p = em0.GetComponentData<LocalTransform>(e).Position;
                        if (!AIVision.CanSee(o.pos, p.xz)) continue;
                        // Earlier no-damage observations remain available for comparison.
                        var id = em0.GetComponentData<ObjectDataCD>(e).objectID;
                        bool learned = AIDrops.Known((int)id);
                        // 첫채집 (user 2026-11-27, work/2026-11/2026-11-27-첫채집-설계.md 2-1 ①②, Q1): a rare find the host keeps to break himself
                        // (AIRareFinds.TellOnly: giant mushroom, amber and crystal meteor boulders, the ore boulders) is not chosen by the AI on its own —
                        // neither a break nor the dig to it (the dig options come from this list) — unless what a goal wants (wanted: a gather item, a craft /
                        // preparation / smelt material; 재검수 N1, user 2026-11-27: whoever set the goal, the host or the upper LLM) is that object itself, the
                        // item it gives (AIRareKinds.TellGive) or another name of it (TellAlso: AmberLarva for the amber boulder, 재검수 N2). A learned drop does not
                        // open it (검수 차단 1 좁힘: "버섯 캐 와" never opens a giant mushroom). A dug way still breaks one in passing (told: AIPlanner.FindGot).
                        bool tellOnly = AIRareKinds.TellOnly(id);
                        ObjectID tellGive = tellOnly ? AIRareKinds.TellGive(id) : ObjectID.None, tellAlso = tellOnly ? AIRareKinds.TellAlso(id) : ObjectID.None, tellOre = tellOnly ? AIRareKinds.OreOf(id) : ObjectID.None;
                        bool tellAsked = tellOnly && gatherOre && (wanted.Contains(id) || (tellGive != ObjectID.None && wanted.Contains(tellGive)) || (tellAlso != ObjectID.None && wanted.Contains(tellAlso)));
                        // an ore boulder a goal wants (itself or its ore, 검수 사소 1): its damage reduction keeps every pick and weapon out — said
                        // once a kind (a drill gets through; the same ore's walls are mined as before), never offered
                        if (tellOre != ObjectID.None && gatherOre && (tellAsked || wanted.Contains(tellOre))) { if (drillSaid.Add(id)) blocks.Add($"{id} ({math.round(p.x)},{math.round(p.z)}): 곡괭이·무기로는 피해가 들어가지 않는 바위 — 드릴이 필요(같은 광석의 벽은 따로 캠)"); continue; }
                        if (tellOnly && !tellAsked) continue;
                        // 첫채집 1: the grind materials (sea shell, scarab wingcover, ancient feather) give themselves; no destructible mark, so they are
                        // let through here and hit with a pick or bare hands (BreakSkill, a melee weapon passes over them)
                        bool pickFarm = AIRareKinds.PickFarm(id);
                        string drop = learned ? AIDrops.Text((int)id) : "";
                        // only things the game marks as destructible (crates etc.) or roots — never a placed station
                        // (a WoodenWorkBench was offered as a "wooden object" once, ai2 run craft18)
                        if (em0.HasBuffer<CanCraftObjectsBuffer>(e)) continue;
                        bool woody = (id.ToString().StartsWith("Wooden") && em0.HasComponent<DestructibleObjectCD>(e)) || em0.HasComponent<RootCD>(e);
                        var fs = AIFoodSource.Of(server, e, id);
                        // a crop on dug-up ground still growing (the seed stage too) is left to grow, whoever planted it (a dirt goal broke
                        // two HeartBerryPlants through a polluted learned drop, ai2 2026-11-04 E7); ripe ones are the shared field's harvest
                        if (AIFarmPlotBook.FieldUnripe(server, e)) continue;
                        // A wild unripe plant remains an option; the missing harvest is a fact, not a goal-dependent exclusion.
                        bool forGoal = (!(fs.plant && !fs.ripe) && gatherOre && (learned ? wanted.Exists(w => AIDrops.GivesLikely((int)id, w)) : (wanted.Contains(ObjectID.Wood) && woody)))
                            || (gatherOre && ((pickFarm && wanted.Contains(id)) || tellAsked));   // 첫채집: itself wanted / the host's order
                        bool foodGoal = !(fs.plant && !fs.ripe) && fs.food != ObjectID.None && wanted.Contains(fs.food);
                        bool foodHunger = fs.food != ObjectID.None && foodNeed;
                        if (!forGoal && !foodGoal && !foodHunger && !learned && !woody && !fs.plant && fs.food == ObjectID.None && !pickFarm && !em0.HasComponent<DestructibleObjectCD>(e)) continue;
                        int hp = em0.GetComponentData<HealthCD>(e).health;
                        if (hp <= 0) continue;
                        // 사실 수정 2026-11-09 (재실기 #127 "CopperOreBoulder 체력 12960480"): the game marks objects no hit can
                        // damage with a damage reduction no weapon or pick reaches (ore boulders: 99999999); "부수기" there has no
                        // effect, so it is not offered
                        if (em0.HasComponent<DamageReductionCD>(e) && AIPathBreak.Unbreakable(em0.GetComponentData<DamageReductionCD>(e).reduction)) continue;
                        string nd = AIMemory.NoDamageAt(id, p, out long ndWhen) ? $" 이 자리의 {id}는 {AIMemory.Ago(ndWhen)}에 5초 휘둘러도 체력이 줄지 않았음(그때 기준)." : "";
                        string dtext = fs.plant && !fs.ripe ? "아직 자라는 야생 식물: 지금 부수면 수확물은 나오지 않음" : fs.food != ObjectID.None ? fs.how + (learned ? $"; {drop}" : "")
                            : learned ? drop : woody ? "아직 부숴 본 적 없음(나무 물체·뿌리로 보여 나무가 나올 수 있음)" : "아직 부숴 본 적 없음";   // 사실 수정: the wood guess only for a wooden object or root
                        if (pickFarm && !learned && fs.food == ObjectID.None && !fs.plant) dtext = "아직 부숴 본 적 없음(곡괭이·맨손으로 치면 그것 자체가 나옴 — 칼·무기로는 맞지 않음)";   // 첫채집
                        if (tellAsked) dtext += " 호스트가 직접 캐도록 남겨 두는 종류 — 지금 목표가 원해서 후보에 둠.";
                        string why = forGoal || foodGoal ? $"필요한 재료: {NeedsText(wanted)}." : foodNeed ? $"배고픔 {o.hunger}/100({AIFood.Meaning(o.hunger)})인데 가방에 음식이 없음 — 목표 일은 아님." : "목표와 별개로 부술 수 있는 관측 물체.";
                        // review 막음-2: what it yields (learned drops; the wood of a woody object not yet broken; the food of a ripe source)
                        var gives = learned ? AIDrops.Likely((int)id) : new List<ObjectID>();   // D10: a rare drop does not make it goal gathering
                        if (!learned && woody && !gives.Contains(ObjectID.Wood)) gives.Add(ObjectID.Wood);
                        if (!learned && pickFarm && !gives.Contains(id)) gives.Add(id);   // 첫채집: it gives itself
                        if (!learned && tellAsked) { var tg = tellGive != ObjectID.None ? tellGive : id; if (!gives.Contains(tg)) gives.Add(tg); }
                        if (fs.food != ObjectID.None && !(fs.plant && !fs.ripe) && !gives.Contains(fs.food)) gives.Add(fs.food);
                        brk.Add((math.distance(o.pos.xz, p.xz), e, id, p, hp, dtext + nd, forGoal || foodGoal, why, gives, foodHunger && !(fs.plant && !fs.ripe)));
                    }
                }
                brk.Sort((a, b) => a.d.CompareTo(b.d));
                Func<int2, ObjectID, bool> placedWall = null;
                try { placedWall = AIWayLayer.PlacedWallCloser(server, player); } catch { }
                for (int i = 0; i < brk.Count; i++)
                {
                    var b = brk[i];
                    if ("break:" + b.e.Index == curKey) continue;
                    int2 bt = AIBody.TileOf(b.p);
                    bool bOpen = Reachable(bt) || StandReachable(bt);
                    if (!bOpen)
                    {
                        TunnelPlan plan = null; int2 side = bt; bool bestStandable = false; bool doorBreak = false;
                        foreach (var dlt in new[] { new int2(0, 1), new int2(0, -1), new int2(1, 0), new int2(-1, 0) })
                        {
                            int2 s = bt + dlt;
                            foreach (var step in PreparePlan(server, player, s)) yield return step;
                            foreach (var step in AheadOpen(s)) yield return step;
                            var pl = PlanC(server, player, s, out string pwhy);
                            var ow = OpenPlanC(server, player, s, out _);
                            bool openComplete = ow != null && !ow.partial && ow.Open;
                            bool breaksPlaced = false;
                            if (pl != null && placedWall != null)
                                foreach (var w in pl.walls)
                                    if (!pl.breaks.ContainsKey(w.p) && placedWall(w.p, w.obj)) { breaksPlaced = true; break; }
                            if (breaksPlaced)
                            {
                                if (openComplete && (long)ow.TotalEst - pl.TotalEst <= DigFillRules.LongerTiles) { doorBreak = true; break; }
                            }
                            else
                            {
                                if (pl != null && pl.walls.Count == 0 && openComplete) { doorBreak = true; break; }
                                if (pl == null || pl.walls.Count == 0 || BreaksBesideOpenWay(server, player, s, pl)) continue;
                            }
                            if (pl == null || pl.walls.Count == 0) continue;
                            bool standable = !tr.HasWall(s, out _, out _, out _) && tr.Walkable(s) && (objB == null || !objB.Contains(s));
                            if (plan == null || (standable && !bestStandable) || (standable == bestStandable && pl.walls.Count < plan.walls.Count))
                            {
                                plan = pl; side = s; bestStandable = standable;
                            }
                        }
                        if (!doorBreak)
                        {
                            if (plan != null && !lDig.Exists(x => x.key == $"dig:{side.x},{side.y}"))
                            {
                                lDig.Add(new AICandidate { kind = "dig", key = $"dig:{side.x},{side.y}", tile = side, digWall = false, digArrive = 0.5f, digOpenEnough = false, digCombat = false, targetLabel = $"{b.id}", progress = b.prog, gives = b.gives, hungerFood = b.hunger,
                                    desc = $"파 들어가기 — 부술 물체 {b.id} ({bt.x},{bt.y}) {b.d:F1}칸 옆 ({side.x},{side.y})까지 {plan.BlockSummary()} 뚫어 길 열기, 추정 타격 {plan.totalHits}회. 옆 칸에 도착하면 끝(부수기는 따로). 나오는 것: {b.drop}.{(b.prog ? "" : " " + b.why)}{OpenWayNote(server, player, side, plan)}" });
                            }
                            continue;
                        }
                    }
                    lMine.Add(new AICandidate { kind = "break", key = "break:" + b.e.Index, entity = b.e, tile = bt, targetLabel = b.id.ToString(), progress = b.prog, gives = b.gives, hungerFood = b.hunger,
                        pickHand = AIRareKinds.PickFarm(b.id),   // 첫채집: hit with a pick / bare hands
                        desc = $"부수기 — {b.id} ({b.p.x:F0},{b.p.z:F0}) {b.d:F1}칸, 체력 {b.hp}. 나오는 것: {b.drop}. {b.why}{(AIEdge.EdgeTileNote(bt, b.id.ToString()) is string bn && bn != "" ? " " + bn + "." : "")}" });   // live-run fix 7
                }
            }
            yield return 0;
        }

        public void Roots()
        {
            // big roots in view (bigRoot tile layer) while wood is wanted: every reachable observed root
            // 전투 판단지연 ① 검수 S6: a trimmed combat build ranks roots among the goal targets (AIExpedition.Compose) only when
            // Wood is wanted (progress) or a root gives an unfilled secondary goal's item (ExtraGoalItems); otherwise none ranks there
            bool rankOnly = trim;
            var rootGives = AIDrops.Known(AIDrops.RootSource) ? AIDrops.Likely(AIDrops.RootSource) : new List<ObjectID> { ObjectID.Wood };
            if (rankOnly && !(gatherOre && wanted.Contains(ObjectID.Wood)))
            {
                bool extra = false;
                try { foreach (var x in AIPlanner.ExtraGoalsNow(server, player)) if (!x.Filled && rootGives.Exists(g => g.ToString() == x.Item)) extra = true; }
                catch (Exception e) { AIPlayerSpikeMod.LogError("brain: extra goals for roots failed", e); }
                if (!extra) return;
            }
            if (true)
            {
                var trr = new AITileReader(server);
                var roots = new List<(float d, int2 t)>();
                var view = AIVision.ViewRect(o.pos, o.half);
                for (int x = view.X0; x <= view.X1; x++) for (int y = view.Y0; y <= view.Y1; y++)
                {
                    int2 t = new int2(x, y);
                    if (!AIVision.CanSee(o.pos, (float2)t) || !RootSkill.IsRoot(trr, t)) continue;
                    roots.Add((math.distance(o.pos.xz, (float2)t), t));
                }
                roots.Sort((a, b) => a.d.CompareTo(b.d));
                foreach (var r in roots)
                {
                    string k = $"root:{r.t.x},{r.t.y}";
                    // 이동 문 고침 M1b (R1-3b): a root behind a closed door the walk may pass (PassDoorTile) is offered too — DoorReachable, asked only for a root the shared reach missed
                    if (k == curKey || !(Reachable(r.t) || StandReachable(r.t) || DoorReachable(r.t))) continue;
                    if (rankOnly)
                    {
                        lMine.Add(new AICandidate { kind = "root", key = k, tile = r.t, progress = gatherOre && wanted.Contains(ObjectID.Wood),
                            gives = new List<ObjectID>(rootGives), desc = $"뿌리 캐기 — 큰 뿌리 ({r.t.x},{r.t.y})" });
                        continue;
                    }
                    string drop = AIDrops.Known(AIDrops.RootSource) ? AIDrops.Text(AIDrops.RootSource) : "아직 캐 본 적 없음(뿌리라 나무가 나올 수 있음)";
                    lMine.Add(new AICandidate { kind = "root", key = k, tile = r.t, progress = gatherOre && wanted.Contains(ObjectID.Wood),
                        gives = AIDrops.Known(AIDrops.RootSource) ? AIDrops.Likely(AIDrops.RootSource) : new List<ObjectID> { ObjectID.Wood },   // review 막음-2; D10: likely drops only
                        desc = $"뿌리 캐기 — 큰 뿌리 ({r.t.x},{r.t.y}) {r.d:F1}칸, {(AIBody.HasWorkingPick(server, player, out _, wall: false) ? "곡괭이로 캠" : "곡괭이로 캠(지금 쓸 수 있는 곡괭이 없음 — 부서진 곡괭이나 맨손으로 침)")}. 나오는 것: {drop}. 필요한 재료: {NeedsText(wanted)}.{(AIEdge.EdgeTileNote(r.t, "큰 뿌리") is string rn && rn != "" ? " " + rn + "." : "")}" });   // live-run fix 7: an edge root
                }
            }
        }

        public IEnumerable<int> RememberedOresSteps()
        {
            // Every ore in this character's own memory remains a choice; goal matching only marks progress.
            // 2026-11-08 목표 계층 2단계: the nearest DirectGoalOres remembered ores of the step's items or an unfilled secondary
            // goal are direct choices (their route is planned now, like a visible target); the rest stay in the gather/move
            // list. Three keeps the extra route planning per build small (one plan is ~5-10 ms, sliced by PreparePlan).
            {
                var extraItems = new HashSet<string>(StringComparer.Ordinal);
                if (!prefetch)
                    try { foreach (var x in AIPlanner.ExtraGoalsNow(server, player)) if (!x.Filled) extraItems.Add(x.Item); }
                    catch (Exception e) { AIPlayerSpikeMod.LogError("brain: extra goals failed", e); }
                int direct = 0, attempts = 0;
                int moreAttempts = AIBrain.GatherScriptInCharge ? DirectGoalOres * 2 : 0;   // 채집 스크립트 (실기 1 B1)
                // re-review a (2026-11-08): one direct route per vein, a vein being the connected group of remembered tiles of
                // one ore (AIGatheringRules.Components, diagonals touch); a failed nearest route lets the next tile of the same
                // vein try (attempts bounded to twice the direct count)
                List<(int2 p, AIMemory.Ore o)> ores;
                using (AIFrameProf.S("cand.mem.list")) ores = AIMemory.RememberedOres(o.pos, ObjectID.None, 0);   // nearest first   // 모드성능2 R0: the list and the veins apart
                var veinOf = new Dictionary<int2, int>();
                using (AIFrameProf.S("cand.mem.veins"))
                {
                    var veins = AIGatheringRules.Components(ores, v => v.o.ore.ToString(), v => v.p.x, v => v.p.y);
                    for (int vi = 0; vi < veins.Count; vi++) foreach (var v in veins[vi]) veinOf[v.p] = vi;
                }
                var veinDone = new HashSet<int>();
                var rememberTried = new List<int2>();
                foreach (var r in ores)
                {

                    rememberTried.Add(r.p);
                    string k = $"dig:{r.p.x},{r.p.y}";
                    if (k == curKey) continue;
                    Action<TunnelPlan, string> complete = (plan, why) =>
                    {
                    if (plan == null) { blocks.Add($"기억한 광석 ({r.p.x},{r.p.y}): {why}"); if (gatherOre && wanted.Contains(r.o.ore) && why.Contains("도구 부족")) toolRed = MinRed(toolRed, AITunnel.LastToolShortRed); return; }
                    lRemember.Add(new AICandidate { kind = "dig", key = k, tile = r.p, digWall = true, targetLabel = $"기억한 광석 {r.o.ore}", itemId = r.o.ore, progress = gatherOre && wanted.Contains(r.o.ore),
                        seenAgo = AIMemory.Ago(r.o.seenUnix),
                        desc = $"기억한 광석 쪽으로 — {r.o.ore} ({r.p.x},{r.p.y}) {math.distance(o.pos.xz, (float2)r.p):F1}칸, {AIMemory.Ago(r.o.seenUnix)}에 봄(지금은 화면 밖이라 지금 상태는 모름). 길이 있으면 걷고 막히면 {plan.BlockSummary()}를 뚫으며 감, 추정 타격 {plan.totalHits}회." });
                    };
                    bool goalOre = wanted.Contains(r.o.ore) || extraItems.Contains(r.o.ore.ToString());
                    // review 작은 것 4 (2026-11-08): direct routes only for a gather / craft step (follow, explore and others keep
                    // remembered ores in the list), and one per vein: an ore next to one already made direct is the same walk
                    bool stepUsesOres = AIFieldChoices.StepGathers(Goal.kind);   // D6: a smelt put short of ore too
                    int vein = veinOf.TryGetValue(r.p, out int vv) ? vv : -1;
                    bool veinTaken = vein >= 0 && veinDone.Contains(vein);
                    // 채집 스크립트 (실기 1 B1): while the script decides, an ore whose way was not found from about here (or a far walk's
                    // stop) is not tried again (the tries go to the next ones) — the member's failure memory (AIWayLayer.Memory)
                    if (!prefetch && stepUsesOres && goalOre && !veinTaken && direct < DirectGoalOres && attempts < DirectGoalOres * 2 + moreAttempts && !(AIBrain.GatherScriptInCharge && AIWayLayer.Memory.PlanNoneOut(r.p, alsoTrip: true)))
                    {
                        attempts++;
                        foreach (var step in PreparePlan(server, player, r.p)) yield return step;
                        var p = PlanC(server, player, r.p, out string pwhy);
                        var says = AIWayLayer.Memory.PlanResult(r.p, p, k, ref pwhy);
                        if (says == WayPlanSays.None) p = null;   // a pocket's first leg is no way
                        if (p != null) { direct++; if (vein >= 0) veinDone.Add(vein); }
                        complete(p, pwhy);   // a failed route is a block note; the vein's next tile may still try
                        AIWayLayer.Memory.Planned(r.p, says, pwhy, k);
                    }
                    else DeferRoute(k, r.p, $"기억한 광석 {r.o.ore} ({r.p.x},{r.p.y})", complete);
                    yield return 0;
                }
            }
            yield return 0;
        }

        public IEnumerable<int> ItemsSteps()
        {
            // Keep every observed executable pickup, including distinct walled-in targets.
            foodPicks = new HashSet<AICandidate>();   // hunger food on the ground while the bag has none
            for (int i = 0; i < o.items.Count; i++)
            {
                var it = o.items[i];
                int2 t = AIBody.TileOf(it.pos);
                bool isMatch = gatherOre && wanted.Contains(it.id);
                if (AIBasePlan.MoveDropAt(t, it.id)) continue;   // 기지 설계 ②단계 N8 (4.6): a moved object dropped by its move — left to that move's search
                // the bag cannot take it (no empty slot, no stack of it): the body cannot pick it up — not offered, said once
                if (!AIBody.BagHasRoomFor(server, player, it.id))
                {
                    if (!blocks.Exists(b => b.StartsWith("떨어진 물건 줍기"))) blocks.Add($"떨어진 물건 줍기: 가방(손 칸 포함)에 빈 칸이 없고 쌓을 같은 물건도 없어 주울 수 없음({it.id} 등, 가방을 비우면 됨)");
                    continue;
                }
                if (Reachable(t) || it.dist < 1.5f)
                {
                    string k = $"goto:{t.x},{t.y}";
                    if (k == curKey) continue;
                    // what a player sees about it: flying into Claude already, or lying within the game's auto-pickup
                    // radius (it comes in by itself), or farther (walk there); the model chooses
                    float pr = o.pickupDistance > 0.1f ? o.pickupDistance : 1.4f;
                    string pickFact = it.pull == 1 ? $" 지금 {AIAgent.Cur.Name} 쪽으로 날아오는 중(게임 자동 줍기가 시작됨) — 아무것도 안 해도 곧 가방에 들어옴. 이것을 고르면 그 사이 다른 일을 못 하고, 도착할 때쯤 이미 없어 판단을 한 번 더 함."
                        : it.pull == 2 ? " 다른 플레이어 쪽으로 날아가는 중(그쪽이 주움)."
                        : it.dist <= pr ? $" 게임 자동 줍기 거리({pr:F1}칸) 안 — 가방에 자리가 있고 가리는 것이 없으면 가만히 있거나 다른 일을 해도 곧 저절로 들어옴(고를 필요가 거의 없음)."
                        : $" 자동 줍기 거리 {pr:F1}칸까지 다가가면 저절로 주움(가방에 자리가 있으면).";
                    bool hungerFood = foodNeed && AIFood.HungerAdd(server, it.id, 0) > 0;
                    var pc = new AICandidate { kind = "pickup", key = k, tile = t, itemId = it.id, itemCount = it.amount, progress = isMatch, comesByItself = it.pull != 0 || it.dist <= pr,
                        desc = $"줍기 — 떨어진 {it.id} x{it.amount} ({it.pos.x:F0},{it.pos.z:F0}) {it.dist:F1}칸{(isMatch ? " — 목표 품목" : "")}{(hungerFood ? $" — 음식(하나에 배고픔 +{AIFood.HungerAdd(server, it.id, 0)}), 지금 배고픔 {o.hunger}에 가방에 음식 없음" : "")}.{pickFact}" };
                    lItem.Add(pc);
                    if (hungerFood) foodPicks.Add(pc);
                }
                else
                {
                    if (trim) continue;   // 전투 판단지연 ①: a walled-in item is a dig (dropped in combat); no route search
                    foreach (var step in PreparePlan(server, player, t)) yield return step;
                    var plan = PlanC(server, player, t, out string why);
                    // mapwhy 검수 중요 1: a way whose only obstacles are tiles guessed open (out of view, last seen blocked, walkable now) is no dig — the
                    // open way round when one is known (as off: that way was the plan), else said as what it is: walked to the tile, seen, on or planned again
                    if (plan != null && plan.StaleOnly)
                    {
                        foreach (var step in AheadOpen(t)) yield return step;   // (OpenPlanC's walk-only search, measured ahead)
                        plan = TunnelPlan.OpenOrStale(plan, () => OpenPlanC(server, player, t, out _));
                        if (plan.StaleOnly)
                        {
                            lDig.Add(new AICandidate { kind = "dig", key = $"dig:{t.x},{t.y}", tile = t, targetLabel = $"아이템 {it.id}", progress = isMatch,
                                desc = $"걸어서 가 보기 — 떨어진 {it.id} x{it.amount} ({t.x},{t.y}) {it.dist:F1}칸. {plan.StaleWalkWords()}. 닿으면 주움{(isMatch ? " — 목표 품목" : "")}." });
                            continue;
                        }
                    }
                    if (plan != null && plan.walls.Count > 0) foreach (var step in AheadBesides(t, plan)) yield return step;   // 모드성능 S2
                    if (plan == null || plan.Open || BreaksBesideOpenWay(server, player, t, plan)) continue;   // 검수 F1: an open known route ("열린 길 없음" would be false) · crossfill2 (사용자 결정 2026-11-25 "줍기도 메우면서 가는게 빠르면"): a way that fills (cheaper than any way round: the plan's cost) is a dig choice — off: fills are none, as before
                    string openNote = OpenWayNote(server, player, t, plan);   // 검수 작은 것 11: kept beside a much longer open route
                    lDig.Add(new AICandidate { kind = "dig", key = $"dig:{t.x},{t.y}", tile = t, targetLabel = $"아이템 {it.id}", progress = isMatch,
                        desc = plan.walls.Count == 0 && plan.fills.Count > 0   // crossfill2: a way that only fills — said as such (its fill sentence follows: FillNote)
                            ? $"메우며 가기 — 떨어진 {it.id} x{it.amount} ({t.x},{t.y}) {it.dist:F1}칸, 물·구덩이를 메우고 가서 주움{OpenFillNote(server, player, t, plan)}{(isMatch ? " — 목표 품목" : "")}."
                            : $"파 들어가기 — 떨어진 {it.id} x{it.amount} ({t.x},{t.y}) {it.dist:F1}칸,{(openNote == "" ? " 열린 길 없음." : openNote)} {plan.BlockSummary()} 뚫고 가서 주움, 추정 타격 {plan.totalHits}회{(isMatch ? " — 목표 품목" : "")}." });
                }
            }
            lItem = AIPickupOptions.Select(lItem, c => c.progress, foodPicks.Contains,
                c => c.comesByItself, c => c.key, Doable, false);
            foodPicks.IntersectWith(lItem);
            yield return 0;
        }
    }
}
