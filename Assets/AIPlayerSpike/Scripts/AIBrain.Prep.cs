// AIBrain's preparation path (refactor S6b, moved unchanged from AIBrain.Loop.cs): what a goal needs to gather or
// craft now (WantedItems, the preparation note) and the pick tiers.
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
        public string _prepNote = "";
        public string _prepLogged = "";
        public string _craftExactWhy = "";
        public string _craftBlockedStationNote = "";
        public ObjectID _craftBlockedStationKind = ObjectID.None;
    }

    // ------------------------------------------------------------------ crafting (preparation path, v2 §3)

    private static string _prepNote { get => S._prepNote; set => S._prepNote = value; }
    public static string PrepNote => _prepNote;   // last preparation note (what is needed to craft, for the upper-LLM report)
    private static bool Gatherable(ObjectID id, World world, Entity player) => AIKnowledge.KnownItems(world, player).Contains(id) && !AICraft.KnownRecipe(world, player, id, out _) && !AISmelt.IsSmeltOnly(world, player, id);

    // Items to gather now (the gather goal's item, or the missing gatherable materials of something to craft) and
    // craft candidates that can start now (recipe offered by hand or by a station in view, materials in the bag).
    // What cannot be crafted yet goes to _prepNote ("needs Wood 3 more", "only at a workbench, none in view").
    // 선택지 사실 결함 ⑨ (2026-11-10, melee #242): "필요한 재료: Mushroom, Wood" for a Mushroom goal, the Wood being the pick's
    // material — said apart: the goal item, the preparation materials with what they make, the rest
    internal static string NeedsText(List<ObjectID> wanted)
    {
        var parts = new List<string>();
        foreach (var id in wanted)
            parts.Add(Goal.kind != GoalKind.None && id == Goal.item ? "목표 " + id : S._prepForNow.TryGetValue(id, out ObjectID forWhat) ? $"준비 재료 {id}({forWhat} 제작용)" : id.ToString());
        return string.Join(", ", parts);
    }
    private static List<ObjectID> WantedItems(World server, Entity player, out List<AICandidate> craft)
    {
        craft = new List<AICandidate>();
        var wanted = new List<ObjectID>();
        var notes = new List<string>();
        AIBase.ResetMissing();   // missing materials noted below; AIBase offers taking them out of a known chest
        AICraft.TakeFirstWalks.Clear();   // 가방상자 실기2 [5]: the walks this build puts after the take options
        S._prepForNow = new Dictionary<ObjectID, ObjectID>();   // 선택지 사실 결함 ⑨: a material gathered for a preparation craft, and for what
        S._craftExactWhy = "";
        S._craftBlockedStationNote = "";
        S._craftBlockedStationKind = ObjectID.None;
        if (Goal.kind == GoalKind.Gather) wanted.Add(Goal.item);
        var inv = AIBody.InventoryCounts(server, player);
        var targets = new List<(ObjectID id, int n, string why, bool forGoal)>();
        // 검수 1 F7 (2026-11-10): the craft goal's item and every material made for it form the goal chain; only a target
        // outside it (a pick for a broken one, a weapon, a chest, a farm / cook tool) is a preparation
        var goalChain = new HashSet<ObjectID>();
        if (Goal.kind == GoalKind.Craft)
        {
            goalChain.Add(Goal.item);
            // 목표 수 규칙: what the step still needs (total: up to the bag total, more: up to the gain since it started)
            AIGoals.StepProgress(server, player, out var gcHave, out long gcGot, out _, out _);
            targets.Add((Goal.item, math.max(1, AIGoalCount.NeedToAdd(Goal.countIs, Goal.count, gcHave?.Total ?? 0, gcGot)), "목표 품목", true));
        }
        // store goal with no base chest that may have room and none in the bag: make one (AIBase)
        ObjectID chestT = AIBase.ChestTarget(server, player);
        if (chestT != ObjectID.None) targets.Add((chestT, 1, "기지에 넣을 자리가 있는 상자가 없음", true));
        // farm goal without a hoe / water can: make it (AIFarm, 먹거리 자급 2)
        try { foreach (var ft in AIFarm.ToolTargets(server, player)) targets.Add((ft.id, 1, ft.why, true)); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("brain: farm tool targets failed", e); }
        // cook goal with a better pair but no pot known in a shared base: make one (AICook, 먹거리 자급 3)
        try { foreach (var ct in AICook.ToolTargets(server, player)) targets.Add((ct.id, 1, ct.why, true)); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("brain: cook pot target failed", e); }
        bool hasPick = AIBody.HasWorkingPick(server, player, out bool brokenOnly);
        ObjectID better = ObjectID.None;
        if (Goal.kind == GoalKind.Gather && ToolShortRule(_blockNote, S._blockToolShort, "prep"))
        {
            // the lowest pick tier above the best working pick whose remembered damage beats the blocking wall
            // (game tiers: wood, copper, tin, iron, ...; a tier never held counts as "may be enough")
            better = NextPickTier(server, player, _toolShortRed, out string bestHave, out string tierNote);
            if (better != ObjectID.None) targets.Add((better, 1, $"도구 부족 벽(감소 {_toolShortRed})이 목표를 막음 — 지금 쓸 수 있는 곡괭이 {bestHave}; {tierNote}", true));
        }
        // no working pick: a wood pick, unless a better pick is already the step (it replaces it)
        if (Goal.kind == GoalKind.Gather && !hasPick && (better == ObjectID.None || better == ObjectID.WoodMiningPick) && !targets.Exists(t => t.id == ObjectID.WoodMiningPick))
            targets.Add((ObjectID.WoodMiningPick, 1, brokenOnly ? "가진 곡괭이가 부서짐(내구도 0)" : "곡괭이가 없음", true));
        // V6 1 (사용자 결정 2026-11-10): only when no usable weapon is carried (hotbar, bag, pouches) — not by the chosen-hand
        // record (a held helm said "무기가 없음" with three swords in the bag, melee 2026-11-10)
        if (!AIBody.HasUsableWeapon(server, player)) { AIBody.FindWeapon(server, player, out bool weaponBroken); targets.Add((ObjectID.WoodSword, 1, weaponBroken ? "가진 무기가 부서짐(내구도 0)" : "무기가 없음", false)); }   // 가방상자 검수 2 s4: as the pick says it
        // 2026-11-08 자동 가공: a smelt put step whose bag and nearby chests (2026-11-09) lack the material — gather it (a known gatherable item) or take
        // it from a known chest (AIBase offers missing materials)
        try
        {
            if (AISmelt.PutShortage(server, player, out ObjectID smeltMat, out int smeltMissing))
            {
                AIBase.NoteMissing(smeltMat, smeltMissing, Goal.item != ObjectID.None ? $"{Goal.item} 제련" : "자동 가공(제련)");   // 가방상자 검수 2 s12: "CopperBar 제련 재료 N개 모자람" (권장 문구 1)
                if (Gatherable(smeltMat, server, player) && !wanted.Contains(smeltMat)) wanted.Add(smeltMat);
                notes.Add($"자동 가공 넣기: 가방·{AIStockScope.NearSmeltLabel}를 합쳐 {smeltMat} {smeltMissing}개 더 필요(모으거나 먼 상자에서 꺼내 옴; 시설 10칸 안 상자의 것은 레시피 버튼이 바로 씀)");
            }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("brain: smelt shortage failed", e); }
        if (targets.Count == 0) { _prepNote = string.Join(" / ", notes); return wanted; }

        var stations = AICraft.StationsInView(server, player);
        var hand = AICraft.HandRecipes(server, player);
        for (int ti = 0; ti < targets.Count; ti++)
        {
            var tg = targets[ti];
            // 2026-11-08 자동 가공 (and F4, review-20261108-late): a result only a furnace-like station makes (CopperBar for a
            // copper pick) is never a craft step: the note says smelt put -> other work or wait -> smelt take, with the known
            // station (in view or remembered) or the station kind to make; its material is gathered / taken from a chest
            if (AISmelt.IsSmeltOnly(server, player, tg.id))
            {
                notes.Add(AISmelt.PrepNote(server, player, tg.id, tg.n, tg.why));
                // 검수 작은 것 10: the ore counted as the put step counts it (AISmelt.PutShortage): the bag and the chests within
                // 10 tiles of the station the note names — the recipe button takes those itself, so they are not "missing"
                if (AISmelt.PrepMaterial(server, player, tg.id, out ObjectID mat, out int perMat, out int haveMat))
                {
                    int needMat = (int)Math.Min(int.MaxValue, (long)tg.n * perMat);
                    if (haveMat < needMat) { AIBase.NoteMissing(mat, needMat - haveMat, $"{tg.id} 제련"); if (Gatherable(mat, server, player) && !wanted.Contains(mat)) wanted.Add(mat); }
                }
                continue;   // logged with the whole note below ("BRAIN: preparation: …")
            }
            string exactWhy = null;
            bool goalHasPinnedWhere = Goal.kind == GoalKind.Craft && !string.IsNullOrEmpty(Goal.where);
            bool currentItem = Goal.kind == GoalKind.Craft && Goal.item == tg.id;
            bool pinnedWhere = currentItem && !string.IsNullOrEmpty(Goal.where);
            Entity at = Entity.Null; string where = null;
            if (pinnedWhere)
            {
                if (Goal.where == "hand") { if (hand.Contains(tg.id)) where = "손에서(제작대 없이)"; }
                else
                {
                    var st = stations.Find(s => AIPlaces.ObjectId("station", s.id.ToString(), AIBody.TileOf(s.pos).x, AIBody.TileOf(s.pos).y) == Goal.where);
                    if (st != null) { at = st.entity; where = $"제작대 {st.id} ({st.pos.x:F0},{st.pos.z:F0}) {st.dist:F1}칸"; }
                }
            }
            else if (hand.Contains(tg.id)) where = "손에서(제작대 없이)";
            else
            {
                var st = stations.Find(s => s.recipes.Contains(tg.id));
                if (st != null) { at = st.entity; where = $"제작대 {st.id} ({st.pos.x:F0},{st.pos.z:F0}) {st.dist:F1}칸"; }
            }
            // Runtime recipe output and costs decide executable requests before legacy preparation estimates.
            int candidatesBefore = craft.Count;
            var selection = currentItem ? AILife.ForGoal(Goal) : new LifeSelection { Branch = "craft", Item = tg.id.ToString(), RequestedCount = 1, GoalRevision = AIGoals.GoalRevision };
            if (pinnedWhere)
            {
                var exact = AICraft.ExactCandidate(server, player, null, "", selection);
                if (exact != null) craft.Add(exact); else exactWhy = AICraft.LastExactWhy;
                S._craftExactWhy = exactWhy ?? "";
            }
            else
            {
                var observation = AIObservation.Take(server, player, false);
                var whereNotes = new List<string>();
                foreach (var entry in AICraft.LifeEntries(server, player, observation, "", selection))
                {
                    if (entry.Op != "where") { if (!string.IsNullOrEmpty(entry.Text)) whereNotes.Add(entry.Text); continue; }
                    var request = selection.Copy(); request.Where = entry.Id;
                    var exact = AICraft.ExactCandidate(server, player, observation, "", request);
                    if (exact != null && (!goalHasPinnedWhere || exact.kind != "dig") && !craft.Exists(c => c.key == exact.key)) craft.Add(exact);
                    else if (exact == null && !string.IsNullOrEmpty(AICraft.LastExactWhy)) whereNotes.Add($"{entry.Id}: {AICraft.LastExactWhy}");
                }
                if (whereNotes.Count > 0) exactWhy = string.Join("; ", whereNotes);
                if (currentItem && !string.IsNullOrEmpty(exactWhy)) S._craftExactWhy = exactWhy;
            }
            // 가방상자 실기2 [5] (dev-58 need2): only a real craft option ends this target here. A 'go and check' walk to a
            // remembered station alone kept the shortage from being counted (no NoteMissing: no need on the bag menu, no
            // chest take); it stays a choice, after the take options when a remembered chest holds a missing material.
            bool madeCraft = craft.FindIndex(candidatesBefore, c => c.kind == "craft") >= 0, walked = craft.Count > candidatesBefore && !madeCraft;
            if (madeCraft) continue;
            var m = AICraft.Materials(server, player, tg.id, tg.n);
            bool actualCosts = false; string counted = "가방"; var nearOf = new Dictionary<ObjectID, int>();   // the near scope's part of each have (real costs)
            if (where != null)
            {
                Entity costStation = at;
                bool costStationKnown = true;
                if (currentItem && !string.IsNullOrEmpty(Goal.where))
                {
                    if (Goal.where == "hand") costStation = Entity.Null;
                    else
                    {
                        var selectedStation = stations.Find(st => AIPlaces.ObjectId("station", st.id.ToString(), AIBody.TileOf(st.pos).x, AIBody.TileOf(st.pos).y) == Goal.where);
                        costStationKnown = selectedStation != null;
                        if (costStationKnown) costStation = selectedStation.entity;
                    }
                }
                AICraftSelection recipeInfo = null;
                if (costStationKnown) AICraft.ReadRecipe(server, player, costStation, tg.id, selection.RequestedCount > 0 ? selection.RequestedCount : 1, out recipeInfo, out _);
                if (recipeInfo != null)
                {
                    // bag + the chests the button draws from (the report's chest stock: within 10 tiles of the station, or of me for the hand)
                    var em = server.EntityManager;
                    int2 nearAt = costStation != Entity.Null && em.HasComponent<Unity.Transforms.LocalTransform>(costStation) ? AIBody.TileOf(em.GetComponentData<Unity.Transforms.LocalTransform>(costStation).Position) : AIBody.TileOf(AIBody.Pos(server, player));
                    var near = AIChestStock.Near(nearAt, costStation != Entity.Null ? where : "hand", costStation != Entity.Null ? AIStockScope.NearKind.Craft : AIStockScope.NearKind.Hand);
                    m = recipeInfo.Costs.ConvertAll(cost => { long bag = 0; foreach (var x in AICraft.PlayerItems(server, player, cost.id)) bag += AIInventory.Quantity(x.item); int n = near.Count(cost.id.ToString()); nearOf[cost.id] = n; return (cost.id, cost.need, (int)Math.Min(int.MaxValue, bag + n)); });
                    actualCosts = true; counted = "가방·" + near.Label;
                }
            }
            if (where == null && pinnedWhere)
            {
                foreach (var x in m)
                {
                    if (x.have >= x.need) continue;
                    AIBase.NoteMissing(x.id, x.need - x.have, $"{tg.id} 만들");
                    if (Gatherable(x.id, server, player)) { if (!wanted.Contains(x.id)) wanted.Add(x.id); if (!goalChain.Contains(tg.id) && !S._prepForNow.ContainsKey(x.id)) S._prepForNow[x.id] = tg.id; }
                    else if (!targets.Exists(t => t.id == x.id) && (hand.Contains(x.id) || AICraft.StationFor(server, player, x.id) != ObjectID.None || AICraft.RememberedStationFor(server, player, x.id).HasValue))
                        { targets.Add((x.id, x.need - x.have, $"{tg.id}의 재료", tg.forGoal)); if (goalChain.Contains(tg.id)) goalChain.Add(x.id); }
                }
                notes.Add($"{tg.id}({tg.why}): 지정한 제작대 {Goal.where}에서 만들 수 없음 — {(string.IsNullOrEmpty(exactWhy) ? "지정 제작대 미관측 또는 경로 없음" : exactWhy)}");
                continue;
            }
            if (where == null)
            {
                // a station the AI saw or placed before (now out of view) makes it: walk back to it instead of
                // building another one (it is only "known at X, last seen T"; its state now is not known)
                var known = AICraft.RememberedStationFor(server, player, tg.id);
                if (known.HasValue)
                {
                    var ks = known.Value;
                    float kd = math.distance(AIBody.Pos(server, player).xz, (float2)ks.tile);
                    string kdesc = $"{ks.id} ({ks.tile.x},{ks.tile.y}) {kd:F0}칸, {AIMemory.Ago(ks.seenUnix)}에 봄(지금은 화면 밖이라 지금 상태는 모름)";
                    var stands = AICraft.StandTilesFor(server, player, ks);
                    var kplan = AIApproach.FirstCached(server, player, stands, out int2 kstand, out string kwhy);
                    bool enough = AICraft.HasMaterials(m);
                    foreach (var x in m)
                    {
                        if (x.have >= x.need) continue;
                        AIBase.NoteMissing(x.id, x.need - x.have, $"{tg.id} 만들");
                        if (Gatherable(x.id, server, player)) { if (!wanted.Contains(x.id)) wanted.Add(x.id); if (!goalChain.Contains(tg.id) && !S._prepForNow.ContainsKey(x.id)) S._prepForNow[x.id] = tg.id; }
                        else if (!targets.Exists(t => t.id == x.id) && (hand.Contains(x.id) || AICraft.StationFor(server, player, x.id) != ObjectID.None || AICraft.RememberedStationFor(server, player, x.id).HasValue))
                            { targets.Add((x.id, x.need - x.have, $"{tg.id}의 재료", tg.forGoal)); if (goalChain.Contains(tg.id)) goalChain.Add(x.id); }
                    }
                    if (kplan != null)
                    {
                        if (enough && !walked && !goalHasPinnedWhere)
                            craft.Add(AIApproach.WalkCandidate(kstand, $"기억한 제작대 {ks.id}", tg.forGoal,
                                $"기억한 제작대로 가기 — {kdesc}. 거기서 {tg.id}({tg.why})를 만들 수 있음(재료 {AICraft.MaterialsText(m)}, 충분). 아는 길 {kplan.path.Count}칸{(kplan.walls.Count > 0 ? $", 부술 {kplan.BlockSummary()}" : ", 부술 벽 0개")}, 예상 약 {kplan.EstimatedSeconds:F0}초. 옆 칸 ({kstand.x},{kstand.y})에 서면 끝(만들기는 따로).", WalkTargetKind.CraftStation));
                        notes.Add($"{tg.id}({tg.why}): {ks.id}에서 만듦 — 지금 안 보이지만 기억한 {kdesc}, 아는 길 {kplan.path.Count}칸{(enough ? "" : $"; 재료 먼저({AICraft.MaterialsText(m)})")}");
                    }
                    else notes.Add($"{tg.id}({tg.why}): {ks.id}에서 만듦 — 기억한 {kdesc}, 그러나 갈 길 없음({kwhy}); 재료 {AICraft.MaterialsText(m)}");
                    inv.TryGetValue(ks.id, out int hasKs);
                    bool autoStation = AICraftRules.AutoStationAllowed(hand.Contains(ks.id), AICraft.PrefabRecipes(server, ObjectID.WoodenWorkBench).Contains(ks.id));
                    if (hasKs > 0 && autoStation && !goalHasPinnedWhere)
                    {
                        AIPlaceSpot.AddUnique(craft, AIPlaceSpot.Candidates(server, player, ks.id, "놓기",
                            $"까닭: {tg.id}({tg.why})는 {ks.id}에서 만듦. 기억한 {ks.id}가 있으나 화면 밖({kd:F0}칸). {tg.id} 재료 {AICraft.MaterialsText(m)}.", tg.forGoal, out string noKs, false));
                        if (noKs != null) notes.Add($"{tg.id}({tg.why}): {noKs}");
                    }
                    else if (hasKs > 0 && !autoStation)
                    {
                        string blockedStation = $"가방에 {ks.id} 있으나 상위 제작대라 자동 놓기 안 함 — place로 놓아야 함";
                        notes.Add($"{tg.id}({tg.why}): {blockedStation}");
                        if (currentItem) { S._craftBlockedStationNote = blockedStation; S._craftBlockedStationKind = ks.id; }
                    }
                    if (kplan != null || hasKs > 0 || walked) continue;
                }

                // no station in view makes it: a station the AI can build by hand (one step), placed from the bag
                ObjectID sid = AICraft.StationFor(server, player, tg.id);
                foreach (var x in m)
                {
                    if (x.have >= x.need) continue;
                    AIBase.NoteMissing(x.id, x.need - x.have, $"{tg.id} 만들");
                    if (Gatherable(x.id, server, player)) { if (!wanted.Contains(x.id)) wanted.Add(x.id); if (!goalChain.Contains(tg.id) && !S._prepForNow.ContainsKey(x.id)) S._prepForNow[x.id] = tg.id; }
                    else if (!targets.Exists(t => t.id == x.id) && (hand.Contains(x.id) || AICraft.StationFor(server, player, x.id) != ObjectID.None))
                        { targets.Add((x.id, x.need - x.have, $"{tg.id}의 재료", tg.forGoal)); if (goalChain.Contains(tg.id)) goalChain.Add(x.id); }
                }
                if (walked) continue;
                if (sid == ObjectID.None)
                {
                    ObjectID bagStation = ObjectID.None;
                    foreach (var kv in inv)
                    {
                        if (kv.Value <= 0 || kv.Key == tg.id || !AICraft.PrefabManual(server, kv.Key)) continue;
                        if (!AICraft.PrefabRecipes(server, kv.Key).Contains(tg.id)) continue;
                        if (!AICraftRules.AutoStationAllowed(hand.Contains(kv.Key), AICraft.PrefabRecipes(server, ObjectID.WoodenWorkBench).Contains(kv.Key))) { bagStation = kv.Key; break; }
                    }
                    if (bagStation != ObjectID.None)
                    {
                        string blockedStation = $"가방에 {bagStation} 있으나 상위 제작대라 자동 놓기 안 함 — place로 놓아야 함";
                        notes.Add($"{tg.id}({tg.why}): {blockedStation}");
                        if (currentItem) { S._craftBlockedStationNote = blockedStation; S._craftBlockedStationKind = bagStation; }
                    }
                    else notes.Add($"{tg.id}: 손 제작 목록에 없고 이것을 만드는 제작대가 보이지 않음(재료 {AICraft.MaterialsText(m)})");
                    continue;
                }
                inv.TryGetValue(sid, out int hasSt);
                if (hasSt > 0 && !goalHasPinnedWhere)
                {
                    AIPlaceSpot.AddUnique(craft, AIPlaceSpot.Candidates(server, player, sid, "놓기",
                        $"까닭: {tg.id}({tg.why})는 {sid}에서 만드는데 보이는 {sid}가 없음. {tg.id} 재료 {AICraft.MaterialsText(m)}. 결과는 놓인 제작대가 보이는지로 확인.", tg.forGoal, out string noSt, false));
                    notes.Add(noSt == null ? $"{tg.id}({tg.why}): {sid}에서 만듦 — 가방에 {sid} 있음, 놓으면 됨(재료 {AICraft.MaterialsText(m)})"
                        : $"{tg.id}({tg.why}): {sid}에서 만듦 — {noSt}(재료 {AICraft.MaterialsText(m)})");
                }
                else if (hasSt <= 0 && !targets.Exists(t => t.id == sid))
                {
                    targets.Add((sid, 1, $"{tg.id}을(를) 만들 제작대", tg.forGoal));
                    notes.Add($"{tg.id}({tg.why}): {sid}에서 만듦 — 보이는 {sid} 없음, 먼저 {sid}를 만들어 놓아야 함(재료 {AICraft.MaterialsText(m)})");
                }
                continue;
            }
            var miss = new List<string>();
            foreach (var x in m)
            {
                int nearN = nearOf.TryGetValue(x.id, out int nq) ? nq : 0;
                var v = AIStockJudge.Judge(x.need, x.have - nearN, nearN);   // the bag, then the chests the button draws from
                if (v.Kind != AIStockJudge.Kind.Short) continue;
                AIBase.NoteMissing(x.id, v.Lack, $"{tg.id} 만들");
                miss.Add($"{x.id} {v.Lack}개 더");
                if (Gatherable(x.id, server, player)) { if (!wanted.Contains(x.id)) wanted.Add(x.id); if (!goalChain.Contains(tg.id) && !S._prepForNow.ContainsKey(x.id)) S._prepForNow[x.id] = tg.id; }
                else if (!targets.Exists(t => t.id == x.id) && (hand.Contains(x.id) || stations.Exists(s => s.recipes.Contains(x.id)) || AICraft.StationFor(server, player, x.id) != ObjectID.None))
                    { targets.Add((x.id, v.Lack, $"{tg.id}의 재료", tg.forGoal)); if (goalChain.Contains(tg.id)) goalChain.Add(x.id); } // a made material (e.g. CopperBar): its own step
            }
            notes.Add(miss.Count > 0 ? $"{tg.id}({tg.why}): {where} {(actualCosts ? "실제 레시피 재료" : "준비 추정 재료")} {string.Join(", ", miss)} 필요({counted}){(actualCosts ? "" : "(실제 레시피 비용은 실행 후보에서 다시 확인)")}{(actualCosts || string.IsNullOrEmpty(exactWhy) ? "" : $"; 실제 제작 선택지를 만들지 못한 이유 — {exactWhy}")}" : $"{tg.id}({tg.why}): {where}의 실제 제작 선택지를 만들지 못함 — {(string.IsNullOrEmpty(exactWhy) ? "실제 레시피/비용/출력 공간 조건 미확인 또는 부족" : exactWhy)}; 실행 가능하다고 추측하지 않음");
        }
        _prepNote = string.Join(" / ", notes);
        // 검수 작은 것 2: logged when it changes — the same note (now with its craft reasons) came every build, every ~0.3 s in a fight
        if (notes.Count > 0 && _prepNote != S._prepLogged) AIPlayerSpikeMod.Log($"BRAIN: preparation: {_prepNote}");
        S._prepLogged = _prepNote;
        return wanted;
    }

    // 가방상자 실기2 [5]: a 'go and check' walk to a remembered station whose missing material a remembered chest holds comes
    // after the goal's other options (the take / walk-to-chest ones AIGoalFeatures adds); none is removed.
    internal static void WalksAfterTakes(List<AICandidate> list)
    {
        if (AICraft.TakeFirstWalks.Count == 0) return;
        var late = list.FindAll(c => AICraft.TakeFirstWalks.Contains(c.key));
        if (late.Count == 0) return;
        list.RemoveAll(c => AICraft.TakeFirstWalks.Contains(c.key));
        list.AddRange(late);
    }

    private static readonly ObjectID[] PickTiers = { ObjectID.WoodMiningPick, ObjectID.CopperMiningPick, ObjectID.TinMiningPick, ObjectID.IronMiningPick, ObjectID.ScarletMiningPick, ObjectID.OctarineMiningPick, ObjectID.GalaxiteMiningPick, ObjectID.SolariteMiningPick };

    private static ObjectID NextPickTier(World server, Entity player, int needRed, out string bestHave, out string note)
    {
        bestHave = "없음";
        note = "";
        int best = -1;
        var em = server.EntityManager;
        if (em.HasBuffer<ContainedObjectsBuffer>(player))
        {
            var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
            for (int i = 0; i < buf.Length; i++)
            {
                int ti = Array.IndexOf(PickTiers, buf[i].objectID);
                if (ti > best && !PlayerController.ItemIsBroken(buf[i].objectData)) { best = ti; bestHave = buf[i].objectID.ToString(); }
            }
        }
        // the block note is from the previous build: if the pick the AI now has already beats the wall (e.g. it was
        // just made), there is no next step (a TinMiningPick note appeared right after the copper pick, ai2)
        if (best >= 0 && AITunnel.ToolBonus.TryGetValue(PickTiers[best], out int have) && 20 + have > needRed) { note = $"{bestHave} 추정 피해 {20 + have} > 감소 {needRed}"; return ObjectID.None; }
        // V6 3: a carried mining weapon (LaserDrillTool / LightningGun) whose remembered mining damage beats the wall is the
        // tool for it — no pick tier step (its damage is remembered once it was held, AITunnel.RecordHeld)
        if (em.HasBuffer<ContainedObjectsBuffer>(player))
        {
            var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
            for (int i = 0; i < buf.Length; i++)
                if (AIHandCapabilities.IsMiningWeaponId(buf[i].objectID.ToString()) && !PlayerController.ItemIsBroken(buf[i].objectData) && AITunnel.KnownBonus(server, buf[i].objectID, buf[i].variation, out int beam, out _) && 20 + beam > needRed)   // 가방상자 검수 2 s5: never held → the game data
                { bestHave = buf[i].objectID.ToString(); note = $"{bestHave}(채굴 무기) 추정 피해 {20 + beam} > 감소 {needRed}"; return ObjectID.None; }
        }
        for (int ti = best + 1; ti < PickTiers.Length; ti++)
        {
            if (!AITunnel.ToolBonus.TryGetValue(PickTiers[ti], out int bonus)) { note = $"{PickTiers[ti]}는 들어 본 적이 없어 피해 모름"; return PickTiers[ti]; }
            if (20 + bonus > needRed) { note = $"{PickTiers[ti]} 기억한 추정 피해 {20 + bonus} > 감소 {needRed}"; return PickTiers[ti]; }
            note += $"{PickTiers[ti]}(추정 {20 + bonus})는 모자람; ";
        }
        return ObjectID.None;
    }
}
