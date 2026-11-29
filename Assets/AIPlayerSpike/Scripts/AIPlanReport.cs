// AIPlanReport — builds the report JSON the upper LLM gets (refactor plan 2-계획.md S4). Moved from AIPlanner with the
// code text kept: the report state (report id, last goal, events, rejected answer, gather food, health timer) stays in
// AIPlanner's per-character state and is read through same-named members below. The report bytes and the
// "PLANNER: report #n sent" line (read by replay.mjs) do not change.
using System;
using System.Collections.Generic;
using System.Text;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public static class AIPlanReport
{
    private static AIPlanner.State S => AIPlanner.Cur;
    private static int _reportId { get => S._reportId; set => S._reportId = value; }
    private static string _lastGoalText => S._lastGoalText;
    private static string _lastWhy => S._lastWhy;
    private static string _lastSource => S._lastSource;
    private static string _rejected => S._rejected;
    // 기록쓰기분리 구현 3 (report-stall.md 권고 1): the parts of ReportJson timed one after another (rp.obs … rp.mates) into the
    // frame profiler; AIPlanner names the largest on the sent line. Marks only: nothing moves, the report bytes stay the same.
    internal static readonly AIBuildLap Lap = new AIBuildLap { Sink = (n, ms) => AIFrameProf.Add(n, ms) };

    internal static string ReportJson(World server, Entity player, string trigger, out int reportId)
    {
        Lap.Start();   // 구현 3: the parts timed (rp.*; AIBuildLap, measuring only)
        reportId = ++_reportId;
        AIExpedition.Sent(reportId);
        var em = server.EntityManager;
        // 모드성능2 R1 T1: the view read once with its tiles (KnownItems below read it again with them); o is that read without them
        var oTiles = AIObservation.Take(server, player, true);
        var o = oTiles.WithoutTiles();
        var invAll = AIBody.InventoryCounts(server, player);   // the bag counts once (KnownItems, every can_do recipe row read them again)
        // N8 (재실기 2026-11-09): me.bag is the main inventory, the slots store / take / craft use (worn gear is in
        // inventory_actions.equipment); things in other slots go apart in me.bag_outside (only when there are some)
        var inv = AIBody.MainCounts(server, player);
        var bag = new List<string>();
        foreach (var kv in inv) bag.Add($"\"{kv.Key}\":{kv.Value}");
        string bagOutside = AIBagText.OutsideLine(AIBody.OutsideMain(server, player), AIInventory.MainStart(server, player), AIInventory.MainEnd(server, player));
        Lap.Mark("rp.obs");
        // gather items: known aliases + ores remembered or seen, and food that can be had now (먹거리 자급: what visible
        // ripe plants / ground food give, what broke into food before, food lying in view)
        var gather = AIKnowledge.KnownItems(server, player, oTiles, invAll).ConvertAll(id => id.ToString());
        S._gatherFood.Clear();
        try { S._gatherFood.AddRange(AIFoodSource.GatherableFood(server, player, o)); } catch (Exception e) { AIPlayerSpikeMod.LogError("planner: gatherable food failed", e); }
        foreach (var f in S._gatherFood) gather.Add(f.ToString());
        float3 host = AIBody.HostPosition(server, player);
        Lap.Mark("rp.gather");
        var sb = new StringBuilder();
        sb.Append('{');
        sb.Append($"\"trigger\":\"{trigger}\",");
        bool slim = AITestSwitches.ReportSlim;   // 보고 줄이기 M1 (Core/AIReportSlim): the state now and the recent part of each record
        if (slim) sb.Append(AIReportSlim.Field);
        // 2026-11-08 장비 상태: the gear_worn / gear_broken words (which item, how many %, worn or broken, spare ones), once
        string gearAlert = AIPlanner.TakeGearAlert();
        if (!string.IsNullOrEmpty(gearAlert)) sb.Append($"\"gear_alert\":\"{Esc(gearAlert)}\",");
        // 2026-11-08 자동 가공: smelt_ready — which share is expected done, once
        string smeltAlert = AIPlanner.TakeSmeltAlert();
        if (!string.IsNullOrEmpty(smeltAlert)) sb.Append($"\"smelt_alert\":\"{Esc(smeltAlert)}\",");
        // 첫채집 3 (2026-11-27): rare_find — a rare find the host keeps to break himself, first seen (or broken on a dug way): the facts, once
        string findAlert = AIPlanner.TakeFindAlert();
        if (!string.IsNullOrEmpty(findAlert)) sb.Append($"\"find_alert\":\"{Esc(findAlert)}\",");
        // 제련 겹침 3-3 (smeltoverlap.on): the take's wait counted on the station's line, once (kept until an answer to it is taken)
        string overlapAlert = AIPlanner.TakeOverlapAlert();
        if (!string.IsNullOrEmpty(overlapAlert)) sb.Append($"\"smelt_overlap\":\"{Esc(overlapAlert)}\",");
        // 제련 겹침 안전망 A (design 4-3 ⑤, M7d; smeltdefer.on): the takes deferred, one line each, in every report while they stay deferred
        string smeltDeferred = AIPlanner.SmeltDeferredText(server, player);
        if (!string.IsNullOrEmpty(smeltDeferred)) sb.Append($"\"smelt_deferred\":\"{Esc(smeltDeferred)}\",");
        // 3차 실기 작은 것 (보고 #22~#26: goal '자동 가공 꺼내기' beside goal_now 'CopperOre 20'): goal is the last goal that ended (or was
        // reported at a down); ago_s says how long ago, so it reads as past next to goal_now
        string goalAgo = S._lastGoalAt < 0f ? "" : $",\"ago_s\":{(int)(Time.realtimeSinceStartup - S._lastGoalAt)}";
        // 재실기 작은 것 (보고 #1 goal {"source":"","text":""} beside a real goal_now): goal carries the goal running now; the last
        // ended one is last_ended (with ago_s). Without a running goal, goal is the last ended one as before.
        var gNow = AIBrain.Goal;
        if (gNow.IsReal)
        {
            sb.Append($"\"goal\":{{\"source\":\"{Esc(gNow.source)}\",\"text\":\"{Esc(gNow.Text)}\",\"now\":true}},");
            // 재실기 확인 S2: also when the same goal was set again (why_ended refers to the earlier run); not for the running goal's
            // own down report (OnBackUp records the running goal itself)
            if (!string.IsNullOrEmpty(_lastGoalText) && (_lastGoalText != gNow.Text || S._lastGoalAt >= 0f && S._lastGoalAt < gNow.startTime)) sb.Append($"\"last_ended\":{{\"source\":\"{Esc(_lastSource)}\",\"text\":\"{Esc(_lastGoalText)}\"{goalAgo}}},");
        }
        else sb.Append($"\"goal\":{{\"source\":\"{Esc(_lastSource)}\",\"text\":\"{Esc(_lastGoalText)}\"{goalAgo}}},");
        // 자연어 명령 (2026-11-05 합의 2·3): the goal running now, the host's latest instruction and its state, the world's
        // recent talk (host mentions and every member's say), and this member's last applied decision
        float nowT = Time.realtimeSinceStartup;
        var cg = AIBrain.Goal;
        string gsrc = !cg.IsReal ? "none" : GoalSource.IsHost(cg.source) ? "host" : GoalSource.IsLlm(cg.source) ? "me" : cg.source;
        sb.Append(cg.IsReal ? $"\"goal_now\":{{\"text\":\"{Esc(cg.Text)}\",\"by\":\"{gsrc}\",\"for_s\":{(int)(nowT - cg.startTime)},\"mode\":\"{Esc(cg.mode)}\",\"second\":\"{Esc(cg.second)}\",\"where\":\"{Esc(cg.where)}\",\"count\":{cg.count},\"max_count\":{(cg.maxCount < 0 ? "null" : cg.maxCount.ToString())},\"max_order\":{(cg.maxOrder < 0 ? "null" : cg.maxOrder.ToString())},\"life\":\"{Esc(AILife.Report())}\"{(string.IsNullOrEmpty(cg.note) ? "" : $",\"note\":\"{Esc(cg.note)}\"")}}}," : $"\"goal_now\":{{\"text\":\"없음\",\"by\":\"{gsrc}\"}},");
        // 2026-11-08 목표계층: the current gather/craft step's acquired amount (the upper LLM raises step.count for more
        // farming or stops it), and its secondary goals with the bag now
        // 목표 수 규칙 5-1: count_is and what the step is measured by — total: have (the bag, no acquired), more: acquired and
        // the bag now; broken ones of the item apart when there are any
        if (AIGoals.StepProgress(server, player, out var stepHave, out long stepGot, out int stepBag, out _))
            sb.Append($"\"step\":{AIGoalCount.StepJson(cg.countIs, cg.count, stepHave, stepGot, stepBag, AIBrain.GatherMoreWord(server, player))},");   // gathermore: step.more (on / ready / off:<why>, also with the switch off: HEAD 결정 10) and step.over
        else sb.Append("\"step\":null,");
        // 목표 수 규칙 4-3: the latest ended gather / craft steps (one per do+item, newest first, 4, 30 min), facts only
        sb.Append($"\"recent_ended\":{AIGoalCount.RecentJson(AIGoals.Ended, Time.realtimeSinceStartup, (d, it) => AIGoals.TryItemPublic(it, out ObjectID rid, out _) ? AIGoalCountSources.Total(server, player, rid) : 0, Esc)},");
        sb.Append($"\"extra\":{AIPlanner.ExtraReportJson(server, player, Esc)},");
        Lap.Mark("rp.goal");
        sb.Append($"\"goal_observation\":\"{Esc(AIGoals.Observation)}\",");
        try
        {
            var boundary = AIBasePlan.WallBoundary(server, player);
            if (boundary != null) sb.Append($"\"base_boundary\":\"{Esc(boundary.Describe())}\",");
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: base boundary could not be read", e); }
        sb.Append($"\"life_observation\":\"{Esc(AILife.Report())}\",");
        sb.Append($"\"expedition_observation\":\"{Esc(slim ? AIReportSlim.Expedition(AIExpedition.Report(), SlimItems()) : AIExpedition.Report())}\",");
        sb.Append($"\"maintenance_observation\":\"{Esc(AIMaintenance.Report(server, player))}\",");
        // 공용생활 6-3 (커밋 11): the five ways for worn gear — the full lines on a gear trigger / state change / maintain words, else one line
        try
        {
            var words = new StringBuilder(gearAlert ?? "");
            words.Append(' ').Append(AIGoals.Goal?.Text ?? "").Append(' ').Append(S.Orders.Latest?.Text ?? "");
            if (S.Plan.Active) foreach (var st in S.Plan.Steps()) words.Append(' ').Append(st?.Text ?? "");
            sb.Append(AIMaintenance.MaintainOptionsField(server, player, trigger, words.ToString(), Esc));
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: maintain_options failed", e); }
        sb.Append($"\"execution_observation\":\"{Esc(AIBrain.ExecutionObservation + (AIBody.Current == null ? "" : $" / {AIExecLabel.RunLine(AIBody.Current.ObservationGoalText, AIBody.Current.ObservationGoalRevision, AIBody.Current.Run, AIGoals.GoalRevision, AIGoals.Goal.Text)}: " + string.Join(" / ", AIBody.Current.ExecutionObservations)))}\",");
        Lap.Mark("rp.text");
        sb.Append($"\"plan\":{S.Plan.ReportJson(Esc)},");   // 합의 3e: the running plan / the one that stopped last
        { string dropped = AIPlanner.DroppedForReport(reportId, Esc); if (dropped != null) sb.Append($"\"plan_dropped\":{dropped},"); }   // 실행층 정비 ① 커밋 7 (5-6): the steps a set answer left out, until that plan ends
        sb.Append($"\"plan_max\":{0},");   // steps one plan may have (재검수 작은 지적 7)
        sb.Append(S.Orders.ReportFields(nowT, Esc)).Append(',');   // host_order (the latest) and host_orders_open (재검수 R3)
        sb.Append($"\"chat\":{(slim ? SlimChat(nowT) : AIPlanner.Chat.ReportJson(nowT, AIAgent.Cur.Id, S._chatSeen, Esc, id => AIAgent.ById(id)?.Name ?? id))},");
        Lap.Mark("rp.plan");
        sb.Append($"\"recent_fights\":{AIExperience.RecentFightsJson(Esc, slim)},");
        Lap.Mark("rp.fights");
        sb.Append(S._lastDecision == null ? "\"last_decision\":null," : $"\"last_decision\":{{\"ago_s\":{(int)(nowT - S._lastDecisionAt)},\"what\":\"{Esc(S._lastDecision)}\"}},");
        sb.Append($"\"why_ended\":\"{Esc(_lastWhy)}\",");
        sb.Append($"\"events\":[{string.Join(",", System.Linq.Enumerable.Select(S.PendingEvents, e => $"\"{Esc(e)}\""))}],");
        string rf = AIPlanner.TakeRecentFailuresJson(nowT, Esc); if (rf != null) sb.Append("\"recent_failures\":").Append(rf).Append(',');
        int coreDist = (int)math.round(math.distance(o.pos.xz, float2.zero));
        int hostDist = (int)math.round(math.distance(o.pos.xz, host.xz));
        // 상자분류정리 D-S1 규칙 7: me.bag_defer "기지에 들어가면 넣을 것: …" only while something is carried (AIShare.DeferJson; off: "")
        // 상자분류정리 K7 (design 5-1 검수 B10): me.bag_sort "… — 정리 운반 중" only while a sort carry is in the bag (AIShare.SortCarryJson; off: "")
        sb.Append($"\"me\":{{\"hp\":\"{o.health}/{o.maxHealth}\",\"hunger\":{o.hunger},\"hand\":\"{Esc(HandText(server, player, o))}\",\"core_dist\":{coreDist},\"tile\":\"{AIBody.TileOf(o.pos).x},{AIBody.TileOf(o.pos).y}\",\"bag\":{{{string.Join(",", bag)}}},{(bagOutside == "" ? "" : $"\"bag_outside\":\"{Esc(bagOutside)}\",")}{AIShare.SortCarryJson(Esc)}{AIShare.DeferJson(Esc)}\"enemies_in_view\":{o.enemies.Count},{AIShare.BagTidyJson(Esc)}{AIShare.StoredSpecialJson(Esc)}\"gear\":\"{Esc(GearLine(server, player))}\"}},");
        sb.Append($"\"hp_note\":\"{Esc(HpNote(server, player, o))}\",");
        // crossfill X8 (설계 5절, 기본 켬 2026-11-25): the move hint is in brief.md now (the goto line) — the report no longer adds "move_hint"
        int downsMore = 0;
        sb.Append($"\"recent_downs\":[{string.Join(",", (slim ? AIReportSlim.Downs(AIVitals.RecentDowns(int.MaxValue), DateTime.Now, out downsMore) : AIVitals.RecentDowns(int.MaxValue)).ConvertAll(e => $"\"{Esc(e)}\""))}],");
        if (downsMore > 0) sb.Append($"\"recent_downs_more\":{downsMore},");   // 보고 줄이기 검수 K1: the downs left out, beside the list
        // 실기 D9: what downs took from the bag, the grave's tile and when it was last seen (facts; Core/AIDownLoss)
        sb.Append($"\"lost_on_down\":{AIVitals.LossReportJson(nowT, Esc)},");
        { string bagTidy = AIPlanner.BagTidyReport(server, player, trigger, reportId, Esc); if (bagTidy != "") sb.Append(bagTidy); }   // 안 쓰는 물건 정리 X2b (design 2-4 · 4-2): tidy_ask / stash_hint — "" with chest sorting inactive
        // 무덤 도움 요청 ((라) 2026-11-16, Core/AIGraveAsk): the open help requests to the host, only when there is one
        string openReq = AIVitals.OpenRequestsJson(Esc);
        if (openReq != "") sb.Append($"\"open_requests\":{openReq},");
        // 실기 D7: the upper LLM's avoid zones as they stand (no expiry), each with how long ago it was set and why
        sb.Append($"\"avoid\":{AIPlanner.AvoidReportJson(Esc)},");
        sb.Append($"\"memory\":\"{Esc(AIMemory.Summary())}, 기억한 구리 {AIMemory.CountOres(ObjectID.CopperOre)}곳, 주석 {AIMemory.CountOres(ObjectID.TinOre)}곳\",");
        Lap.Mark("rp.me");
        // craftable things with what the bag has against what one needs (hand recipes and stations in view), grouped by
        // where they are made (제작대-놓기 §2.8: the cut at 16 left out what the stations in view make, 실게임4 CopperAnvil)
        var rows = new List<(string where, string item, int have)>();
        var texts = new Dictionary<string, string>();
        void Row(string where, ObjectID cid)
        {
            var m = AICraft.Materials(server, player, cid, 1, invAll);
            int have = AICraft.HasMaterials(m) ? 2 : m.Exists(x => x.have > 0) ? 1 : 0;
            rows.Add((where, cid.ToString(), have));
            if (!texts.ContainsKey(cid.ToString())) texts[cid.ToString()] = $"{cid}: {AICraft.MaterialsText(m)}";
        }
        foreach (var cid in AICraft.HandRecipes(server, player)) Row("손", cid);
        var near = AICraft.StationsInView(server, player);
        // a cooking pot's recipe entry (CookedSoup) is not crafted: cooking is the cook goal (AICook)
        // 2026-11-08 자동 가공: nor are an auto process station's (furnace) results; they go to can_do.smelt (AISmelt)
        foreach (var st in near) { if (AICook.IsPotItem(server, st.id) || !AICraft.PrefabManual(server, st.id)) continue; foreach (var r in st.recipes) Row(st.id.ToString(), r); }
        var groups = AIPlaces.CraftGroups(rows, CraftMax, out int craftMore);
        groups = AIPlaces.CapGroups(groups, x => texts[x], CraftChars, ref craftMore);   // 검수 보고 길이: a char cap too
        var craftIds = new List<ObjectID>();
        var craftJ = new List<string>();
        foreach (var gr in groups)
        {
            craftJ.Add($"\"{Esc(gr.where)}\":[{string.Join(",", gr.items.ConvertAll(x => $"\"{Esc(texts[x])}\""))}]");
            foreach (var x in gr.items) if (Enum.TryParse(x, out ObjectID cid)) craftIds.Add(cid);
        }
        Lap.Mark("rp.craft");
        var placeable = AIPlaces.CapChars(AIPlaceGoal.BagPlaceable(server, player), PlaceChars, out int placeMore);
        sb.Append($"\"can_do\":{{\"{AIGoalKinds.Of(GoalKind.Gather).WireName}\":[{string.Join(",", gather.ConvertAll(x => $"\"{x}\""))}],\"{AIGoalKinds.Of(GoalKind.Explore).WireName}\":true,\"{AIGoalKinds.Of(GoalKind.Follow).WireName}\":true,\"{AIGoalKinds.Of(GoalKind.Goto).WireName}\":true,\"{AIGoalKinds.Of(GoalKind.Craft).WireName}\":{{{string.Join(",", craftJ)}}},\"craft_more\":{craftMore},\"{AIGoalKinds.Of(GoalKind.Place).WireName}\":[{string.Join(",", placeable.ConvertAll(x => $"\"{Esc(x)}\""))}],\"place_more\":{placeMore},\"stations_in_view\":[{string.Join(",", near.ConvertAll(s => $"\"{Esc(AIPlaces.ObjectId("station", s.id.ToString(), AIBody.TileOf(s.pos).x, AIBody.TileOf(s.pos).y))}\""))}],\"{AIGoalKinds.Of(GoalKind.Store).WireName}\":{(AIBase.CanStore(server, player) ? "true" : "false")},\"{AIGoalKinds.Of(GoalKind.Home).WireName}\":{(AIBase.BaseDist(o.pos) > AIBase.HomeArrive ? "true" : "false")},\"{AIGoalKinds.Of(GoalKind.Farm).WireName}\":{(AIFarm.CanFarm(server, player) == null ? "true" : "false")},\"{AIGoalKinds.Of(GoalKind.Cook).WireName}\":{(AICook.CanCook(server, player) == null ? "true" : "false")},\"{AIGoalKinds.Of(GoalKind.Smelt).WireName}\":{SmeltCanDo(server, player)},\"{AIGoalKinds.Of(GoalKind.Grave).WireName}\":{(AIGrave.CanDo(server) ? "true" : "false")}}},");
        Lap.Mark("rp.cando");
        // 2026-11-08 자동 가공: each known ProcessResources station's input, output, expected time left, last observation
        // and this character's share (out of view: the last observation's estimate)
        // 공용생활 커밋 5 (design.md 4-3 · 4-4, M7 · N-3): team — the other members, the shared base's stations and chests, the
        // shared items — before the fields it replaces in part: what team.base carried with an identifier leaves places,
        // chests and smelt_stations (its put record stays); a member in team.members has no doing in visible_players. No team
        // (nothing to say): every field as before.
        string teamJson = null; HashSet<string> teamShown = null, teamNames = null;
        if (AITestSwitches.BaseStock) AIBaseStockReader.ReadDue(server, "report");   // 기지 자원 동기화 R1: the base chests read before team.base (2 s)
        AIShare.ChestSortTeamPrep(server, S.PendingEvents);   // 상자분류정리 K6 (design.md 6장): the rule line, the roles line, the chest tags of team.base — off: nothing (team.base as before)
        try { teamJson = AIShare.TeamReport(reportId, Esc, out teamShown, out teamNames); } catch (Exception e) { AIPlayerSpikeMod.LogError("planner: team failed", e); teamJson = null; teamShown = null; teamNames = null; }
        string smeltStations = "[]";
        try { smeltStations = AISmelt.StationsJson(server, player, Esc, teamShown); } catch (Exception e) { AIPlayerSpikeMod.LogError("planner: smelt stations failed", e); }
        sb.Append($"\"smelt_stations\":{smeltStations},");
        if (teamJson != null) sb.Append(teamJson).Append(',');
        Lap.Mark("rp.smelt");
        // base and chests (생활-기지): where base is, chests known (contents as of when last opened), what would be stored
        string baseFields = AIBase.ReportFields(server, player, o.pos, Esc, teamShown);
        sb.Append(baseFields).Append(',');
        { string firstRepair = AIFirstRepair.ReportField(server, player, trigger, reportId, gNow.IsReal, S.Plan.Active, S.Orders, Esc); if (firstRepair != "") sb.Append(firstRepair); }   // 수리대 챙기기 (설계 2.1 · 3.1): first_repair_station / repair_station_note after base — "" with firstrepair.off
        if (AITestSwitches.BaseStock) AIBaseStockReader.NoteReportSize(reportId, teamJson, baseFields);   // 기지 자원 동기화 K4: team.base + chests chars (S5 net zero)
        Lap.Mark("rp.base");
        sb.Append("\"inventory_actions\":").Append(AIInventory.ReportJson(server, player)).Append(',');
        Lap.Mark("rp.inv");
        // hunger meaning and the hunger food in the bag (AIFood, 생활-기지 piece 2 A)
        sb.Append(AIFood.ReportFields(server, player, o, Esc)).Append(',');
        // own field (AIFarm, 먹거리 자급 2): plots, crops, seeds, tools, water
        sb.Append(AIFarm.ReportFields(server, player, o, Esc)).Append(',');
        // cooking pots (AICook, 먹거리 자급 3; shared base pots): pots, ingredients in the bag, the best pair against eating raw
        sb.Append(AICook.ReportFields(server, player, o, Esc)).Append(',');
        Lap.Mark("rp.food");
        // places the AI knows (제작대-놓기 §2.6, the where of goto / place; known_stations is merged in: stations seen or
        // placed before, with their identifiers)
        sb.Append(slim ? AIPlaceGoal.ReportFields(server, player, o.pos, Esc, teamShown, true) : AIPlaceGoal.ReportFields(server, player, o.pos, Esc, teamShown)).Append(',');   // 검수 S2: the report's one slim
        Lap.Mark("rp.places");
        // experience memory (AIExperience / AIExpCore): recent goal runs and the goals that can be chosen now, with the
        // conditions they ran under
        var expKeys = new List<string>();
        foreach (var x in gather) expKeys.Add(AIGoalKinds.Of(GoalKind.Gather).WireName + ":" + x);
        foreach (var cid in craftIds) expKeys.Add(AIGoalKinds.Of(GoalKind.Craft).WireName + ":" + cid);
        expKeys.Add(AIGoalKinds.Of(GoalKind.Explore).WireName); expKeys.Add(AIGoalKinds.Of(GoalKind.Follow).WireName); expKeys.Add(AIGoalKinds.Of(GoalKind.Farm).WireName); expKeys.Add(AIGoalKinds.Of(GoalKind.Cook).WireName); expKeys.Add(AIGoalKinds.Of(GoalKind.Goto).WireName);
        foreach (var x in placeable) expKeys.Add(AIGoalKinds.Of(GoalKind.Place).WireName + ":" + x.Split(':')[0]);
        if (AIGrave.CanDo(server)) expKeys.Add(AIGoalKinds.Of(GoalKind.Grave).WireName);   // 실기 D9
        sb.Append($"\"experience\":{(slim ? AIExperience.ReportPart(server, player, expKeys, new ExpSlim { PinKeys = SlimPinKeys() }) : AIExperience.ReportPart(server, player, expKeys))},");
        Lap.Mark("rp.exp");
        sb.Append($"\"craft_needed\":\"{Esc(AIBrain.PrepNote)}\",");
        sb.Append("\"cannot_yet\":[\"건축\",\"전투 자체를 목표로\"],");
        sb.Append($"\"host\":{{\"in_world\":true,\"distance\":{hostDist}}},");
        // other players on this character's own screen (host and other AI characters), as a human would see them
        var mates = AITeammates.Visible(server, player, o.enemies);
        sb.Append($"\"visible_players\":[{string.Join(",", mates.ConvertAll(p => $"{{\"name\":\"{Esc(p.name)}\",\"role\":\"{(p.isAi ? "ai_teammate" : "host")}\",\"distance\":{(int)math.round(p.dist)},\"direction\":\"{p.dir}\",\"hp\":\"{p.health}/{p.maxHealth}\"{(teamNames != null && teamNames.Contains(p.name) ? "" : $",\"doing\":\"{Esc(p.doing)}\"")}}}"))}],");
        sb.Append($"\"last_answer_rejected\":{(_rejected == null ? "null" : $"\"{Esc(_rejected)}\"")}");
        Lap.Mark("rp.mates");
        sb.Append('}');
        return sb.ToString();
    }

    // 보고 줄이기 M1: the keys and items the slim report keeps past its recent part — the plan's steps and the extra goals
    // (by_goal), and those with the goal now (the field observation's targets)
    // the slim chat, then ,"chat_more":N when some lines went (검수 K1)
    private static string SlimChat(float nowT)
    {
        string a = AIPlanner.Chat.ReportJsonSlim(nowT, AIAgent.Cur.Id, S._chatSeen, Esc, id => AIAgent.ById(id)?.Name ?? id, AIChatLog.OrderSeqs(S.Orders.OpenAll().ConvertAll(x => x.Line)), out int more);
        return more > 0 ? a + $",\"chat_more\":{more}" : a;
    }
    private static List<string> SlimPinKeys()
    {
        var steps = new List<(string, string)>();
        if (S.Plan.Active) foreach (var st in S.Plan.Steps()) if (st != null) steps.Add((st.Do, st.Item));
        var extra = new List<string>();
        foreach (var x in S.Extra.Items) extra.Add(x.Item);
        return AIReportSlim.PinKeys(steps, extra);
    }
    private static HashSet<string> SlimItems()
    {
        var r = new HashSet<string>(StringComparer.Ordinal);
        var g = AIBrain.Goal;
        if (g.IsReal && g.item != ObjectID.None) r.Add(g.item.ToString());
        if (S.Plan.Active) foreach (var st in S.Plan.Steps()) if (!string.IsNullOrEmpty(st?.Item)) r.Add(st.Item);
        foreach (var x in S.Extra.Items) if (!string.IsNullOrEmpty(x.Item)) r.Add(x.Item);
        return r;
    }

    public const int CraftMax = int.MaxValue;   // 제작대-놓기 §2.8: can_do.craft items in all (the rest counted in craft_more)
    public const int CraftChars = int.MaxValue, PlaceChars = int.MaxValue;   // 검수 보고 길이: can_do.craft / can_do.place characters (the rest counted)

    // B1 (refactor final review): since S1 the plan reader decodes JSON escapes, so an LLM answer's \t, \r or \u0001 can
    // reach a report string (reject sentence, goal text). A raw U+0000-U+001F makes the report invalid JSON (the
    // bridge's JSON.parse answers 500), so every control character becomes a space, as \n always did. Strings without
    // control characters come out as before. Copied and checked in Tools/core-tests/ReportEscTests.cs.
    // 2026-11-08 자동 가공: can_do.smelt — per known station, each one-material recipe with its material, seconds per
    // result and the most the bag can put in now
    private static string SmeltCanDo(World server, Entity player)
    {
        try { return AISmelt.CanDoJson(server, player, Esc); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: smelt can_do failed", e); return "{}"; }
    }

    private static string Esc(string s)
    {
        var t = (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ");
        for (int i = 0; i < t.Length; i++)
            if (t[i] < ' ')
            {
                var c = t.ToCharArray();
                for (int j = i; j < c.Length; j++) if (c[j] < ' ') c[j] = ' ';
                return new string(c);
            }
        return t;
    }

    // 2026-11-08 장비 상태: the hand with its wear in words, and one line per mining tool / melee weapon (Core/AIGearWear).
    internal static string HandText(World server, Entity player, AIObservation o)
    {
        if (o.equipped == ObjectID.None) return "맨손";
        string st = null;
        try { st = AIGearState.HeldState(server, player, o.equippedSlot); } catch { }
        // V6 5 (사용자 결정 2026-11-10, sim V6): a held item that is no weapon and does not mine says so
        var info = PugDatabase.GetObjectInfo(o.equipped, 0);
        string notWeapon = info != null && !AIHandCapabilities.IsHandTool(info.objectType.ToString(), o.equipped.ToString()) ? " (무기 아님)" : "";
        return (st == null ? o.equipped.ToString() : $"{o.equipped} — {st}") + notWeapon;
    }
    internal static string GearLine(World server, Entity player)
    {
        try { return AIGearWear.Summary(AIMaintenance.WithRepair(server, player, AIGearState.Read(server, player))); } catch { return "장비 상태를 읽지 못함"; }   // unusedfix-8c: me.gear's repair facts (중-3: only here and in the gear_broken alert)
    }

    // What health does over time and what fills it (2026-11-04 넷이 함께 플레이). Gemini at hp 17/100 answered "hold"
    // nine times in a row over 17 minutes ("쉬며 회복할게요") and the hp stayed 17: the report gave the number only, so
    // the model assumed resting heals. The game regenerates health only for entities with HealthRegenerationCD (read
    // here from the AI's own player entity) and otherwise through food/potion effects (HealthAddition, HealOverTime).
    private static string HpNote(World server, Entity player, AIObservation o)
    {
        float now = Time.realtimeSinceStartup;
        if (o.health != S._hpSeen) { S._hpSeen = o.health; S._hpSince = now; }
        var em = server.EntityManager;
        string regen;
        if (em.HasComponent<HealthRegenerationCD>(player))
        {
            var r = em.GetComponentData<HealthRegenerationCD>(player);
            regen = r.NormalizedHealthIncreasePerFiveSeconds > 0f
                ? $"싸움에서 벗어나 {r.HealDelayAfterLeavingCombat:F0}초 뒤부터 5초마다 최대 체력의 {r.NormalizedHealthIncreasePerFiveSeconds * 100f:F0}%씩 저절로 참"
                : "가만히 있거나 기지에 있어도 저절로 차지 않음(자연 회복 0)";
        }
        else regen = "가만히 있거나 기지에 있어도 저절로 차지 않음(이 캐릭터에는 자연 회복이 없음)";
        // 실기 결함 3 (2026-11-26): what the conditions on me heal every second apart from a food's or potion's timed heal (gear,
        // a near ally's aura … — StepHealRule.SteadyRegenPerSecond); said when there is any
        try
        {
            var run = new List<(string, int, float)>();
            foreach (var c in AIItems.RunningConditions(server, player)) run.Add((c.id.ToString(), c.value, c.left));
            float steady = StepHealRule.SteadyRegenPerSecond(EntityUtility.GetConditionEffectValue(ConditionEffect.HealOverTime, player, server),
                EntityUtility.GetConditionEffectValue(ConditionEffect.HealOverTimePercentage, player, server), run, o.maxHealth,
                EntityUtility.GetConditionValue(ConditionID.IncreasedHealthRegenEffectiveness, player, server),
                EntityUtility.GetConditionValue(ConditionID.Poisoned, player, server) > 0 && EntityUtility.GetConditionValue(ConditionID.ImmuneToPoison, player, server) == 0);   // 재검수 3 S3: poison × 0.25
            if (steady >= StepHealRule.SteadyRegenSayFrom) regen = $"이 캐릭터 고유의 자연 회복은 없지만, 지금 걸린 상태 효과(장비·근처 아군의 효과 등, 음식·물약의 지속 회복은 빼고)로 1초마다 약 {steady:0.#}씩 참(분당 약 {steady * 60f:F0})";
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("hp note: the steady regeneration failed", e); }
        var heals = AIItems.HealingInInventory(server, player);
        string bagHeal = heals.Count == 0 ? "없음" : string.Join(", ", heals.ConvertAll(h => $"{h.id} {h.count}({h.info})"));
        string still = o.health < o.maxHealth && now - S._hpSince >= 60f ? $" 지금 체력은 {(now - S._hpSince) / 60f:F0}분째 {o.health}에서 그대로." : "";
        // 체력 먹기 (2026-11-25, the user's decision): who eats when — the step scripts' R3 (Core/AIStepScript.cs StepHealRule,
        // the numbers from StepScriptParams), the combat script's EatRule (Core/AICombatDecide.cs), the decision model's eat
        // choice (offered while health is not full), and the decision hold (no goal: the model is asked only on an issue)
        var sp = new StepScriptParams(); var cp = CombatScriptParams.Default;
        string rules = $"누가 언제 먹나: ① gather·craft·smelt·cook·place·store·take·give·drop·equip·hold(손에 들기)·explore·goto·home·recover_grave 단계는 채집·제작·이동 규칙이 {sp.DangerTiles:F0}칸 안에 적이 없을 때 잃은 체력이 가방 회복 음식 하나의 회복량의 {sp.EatFitShare * 100:F0}% 이상이면 그 음식을 먹고(맞는 것 가운데 덜 낭비되는 것, 회복 음식은 {sp.HealEatGapSeconds:F0}초에 하나, 지속 회복이 도는 동안 오는 회복은 빼고 세며 지속 회복 음식은 지속 회복이 끝날 때까지 먹지 않음 — 즉시 회복 음식은 먹을 수 있음), 체력이 {sp.EatHpStart * 100:F0}% 이하면 낭비와 상관없이 먹음(이때도 지속 회복이 도는 동안 지속 회복 음식은 먹지 않음). 규칙 단계는 음식만 먹고 물약(배고픔이 안 차는 회복 음료 포함)은 쓰지 않으며, 먹으면 체력이 깎이는 음식은 먹지 않음. 채집 손 규칙으로 쉬는 동안(체력 {sp.EatHpStart * 100:F0}% 위에서 쉼 끝까지)은 맞는 음식이 없으면 넘침이 가장 적은 회복 음식을 먹고, 지속 회복이 도는 동안은 기다림 ② 싸우는 중에는 전투 규칙이 잃은 체력이 회복량 이상일 때(낭비 없음) 먹음. 물약은 아껴 두었다가 체력이 그 물약의 마실 선(마신 뒤 체력이 최대의 {cp.PotionAfterHpShare * 100:F0}% 이하가 되는 체력: 최대 체력 30% 물약은 체력 {(cp.PotionAfterHpShare - 0.30f) * 100:F0}% 이하, 40% 물약은 {(cp.PotionAfterHpShare - 0.40f) * 100:F0}% 이하) 아래로 내려가면 음식과 상관없이 바로 마시고, 그 위에서는 물약 없이 맞는 음식만 먹음(배고픔이 안 차는 회복 음료도 물약으로 셈) ③ follow·farm·maintain·unequip처럼 행동 판단기가 고르는 목표에서는 체력이 가득이 아니면 행동 판단기가 먹기를 고를 수 있음 ④ 답 decision hold로 목표 없이 서 있는 동안은 스스로 먹지 않음(맞아서 체력이 줄거나 새 적이 보여 행동 판단기가 불리면 그때 먹기를 고를 수 있음)";
        return $"지금 {o.health}/{o.maxHealth}. 체력은 {regen}. 차는 길: 회복 효과가 있는 음식·물약을 먹기. {rules}. 가방의 회복 음식: {bagHeal}.{still}";
    }
}
