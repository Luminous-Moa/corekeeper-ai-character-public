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

// One built report and its side-fact snapshots, returned locally to the planner for HTTP serialization.
internal sealed class BuiltReport
{
    public int ReportId;
    public string ReportJson;
    public long Unix;
    public List<string> SentEvents;
    public int SentChestHostGen;
    public GoalFacts Goal;
    public ReportGearFacts Gear;
    public ReportStockFacts Stock;
    public ReportVitalsFacts Vitals;
    public ReportWorldFacts World;
}

public static partial class AIPlanReport
{
    private static AIPlanner.State S => AIPlanner.Cur;
    private static int _reportId { get => S._reportId; set => S._reportId = value; }
    private static string _rejected => S._rejected;
    // 기록쓰기분리 구현 3 (report-stall.md 권고 1): the parts of ReportJson timed one after another (rp.obs … rp.mates) into the
    // frame profiler; AIPlanner names the largest on the sent line. Marks only: nothing moves, the report bytes stay the same.
    internal static readonly AIBuildLap Lap = new AIBuildLap { Sink = (n, ms) => AIFrameProf.Add(n, ms) };

    internal static BuiltReport BuildReport(World server, Entity player, string trigger, out int reportId)
    {
        Lap.Start();
        var f = AIReportGather.Run(server, player, trigger, out reportId);
        string report = Render(f, Lap, out string teamJson, out string baseFields);
        Settle(f, teamJson, baseFields);
        return new BuiltReport
        {
            ReportId = f.ReportId,
            ReportJson = report,
            Unix = f.Unix,
            SentEvents = f.SentEvents,
            SentChestHostGen = f.SentChestHostGen,
            Goal = f.Goal,
            Gear = f.Gear,
            Stock = f.Stock,
            Vitals = f.Vitals,
            World = f.World,
        };
    }

    // The report JSON from one Gather's values (f) and the game / mod state, read only. lap: the rp.* marks (null: none).
    // teamJson / baseFields: the team and base fields as drawn, for Settle.
    internal static string Render(ReportFacts f, AIBuildLap lap, out string teamJson, out string baseFields)
    {
        string trigger = f.Trigger;
        var o = f.O;
        lap?.Mark("rp.obs");
        lap?.Mark("rp.gather");
        var sb = new StringBuilder();
        sb.Append('{');
        sb.Append($"\"trigger\":\"{trigger}\",");
        bool slim = f.Slim;   // 보고 줄이기 M1 (Core/AIReportSlim): the state now and the recent part of each record
        if (slim) sb.Append(AIReportSlim.Field);
        string gearAlert = AIReportGear.GearAlertField(f.Gear);
        if (!string.IsNullOrEmpty(gearAlert)) sb.Append($"\"gear_alert\":\"{Esc(gearAlert)}\",");
        sb.Append(AIReportWorld.SmeltAlertField(f.World, Esc));
        sb.Append(AIReportWorld.FindAlertField(f.World, Esc));
        sb.Append(AIReportWorld.SmeltOverlapField(f.World, Esc));
        sb.Append(AIReportWorld.SmeltDeferredField(f.World, Esc));
        float nowT = f.NowT;
        // goal, last_ended, goal_now, step, recent_ended, extra: the goal facts Gather took at its end (Core/AIReportGoal)
        sb.Append(AIReportGoal.Head(f.Goal, Esc));
        lap?.Mark("rp.goal");
        // the goal observation's parts that say something (AIGoals.Observation joins four, often empty); no field when none does
        string goalObs = AIInputTrim.WorkObservation(AIGoals.Observation, "");
        if (goalObs != "") sb.Append($"\"goal_observation\":\"{Esc(goalObs)}\",");
        sb.Append(AIReportWorld.BaseBoundaryField(f.World, Esc));
        if (AILife.HasReport()) sb.Append($"\"life_observation\":\"{Esc(AILife.Report())}\",");   // a life goal, an open life list or a life result only
        sb.Append($"\"expedition_observation\":\"{Esc(slim ? AIReportSlim.Expedition(AIExpedition.Report(), SlimItems()) : AIExpedition.Report())}\",");
        sb.Append($"\"maintenance_observation\":\"{Esc(AIReportGear.MaintenanceObservationField(f.Gear))}\",");
        { string maintOptions = AIReportGear.MaintainOptionsField(f.Gear, Esc); if (maintOptions != "") sb.Append(maintOptions); }
        sb.Append($"\"execution_observation\":\"{Esc(AIBrain.ExecutionObservation + (AIBody.Current == null ? "" : $" / {AIExecLabel.RunLine(AIBody.Current.ObservationGoalText, AIBody.Current.ObservationGoalRevision, AIBody.Current.Run, AIGoals.GoalRevision, AIGoals.Goal.Text)}: " + string.Join(" / ", AIBody.Current.ExecutionObservations)))}\",");
        lap?.Mark("rp.text");
        sb.Append(AIReportGoal.PlanPart(f.Goal, Esc));   // plan, plan_dropped, plan_max, host_order and host_orders_open (Core/AIReportGoal)
        sb.Append($"\"chat\":{(slim ? SlimChat(nowT) : AIPlanner.Chat.ReportJson(nowT, AIAgent.Cur.Id, S._chatSeen, Esc, id => AIAgent.ById(id)?.Name ?? id))},");
        lap?.Mark("rp.plan");
        sb.Append(AIReportVitals.RecentFightsField(f.Vitals, Esc));
        lap?.Mark("rp.fights");
        sb.Append(AIReportGoal.Tail(f.Goal, Esc));   // last_decision, why_ended (the last result and its reason, in full only here)
        var events = f.Events;   // the events as they stood before this report's own ones (Gather)
        sb.Append($"\"events\":[{string.Join(",", System.Linq.Enumerable.Select(events, e => $"\"{Esc(e)}\""))}],");
        string rf = f.RecentFailures; if (rf != null) sb.Append("\"recent_failures\":").Append(rf).Append(',');
        int coreDist = (int)math.round(math.distance(o.pos.xz, float2.zero));
        // 상자분류정리 D-S1 규칙 7: me.bag_defer "기지에 들어가면 넣을 것: …" only while something is carried (AIShare.DeferJson; off: "")
        // 상자분류정리 K7 (design 5-1 검수 B10): me.bag_sort "… — 정리 운반 중" only while a sort carry is in the bag (AIShare.SortCarryJson; off: "")
        var bag = f.Bag; string bagOutside = f.BagOutside;
        sb.Append($"\"me\":{{\"hp\":\"{AIReportVitals.MeHp(f.Vitals)}\",\"hunger\":{o.hunger},\"hand\":\"{Esc(AIReportGear.HandText(f.Gear.Hand))}\",\"core_dist\":{coreDist},\"tile\":\"{AIReportVitals.MeTile(f.Vitals)}\",\"bag\":{{{string.Join(",", bag)}}},{(bagOutside == "" ? "" : $"\"bag_outside\":\"{Esc(bagOutside)}\",")}{AIShare.SortCarryJson(Esc)}{AIShare.DeferJson(Esc)}\"enemies_in_view\":{o.enemies.Count},{AIShare.BagTidyJson(Esc)}{AIShare.StoredSpecialJson(f.Stored, Esc)}\"gear\":\"{Esc(AIReportGear.GearSummary(f.Gear))}\"}},");
        sb.Append($"\"hp_note\":\"{Esc(AIReportVitals.HpNote(f.Vitals))}\",");
        sb.Append(AIReportVitals.RecentDownsField(f.Vitals, Esc));
        sb.Append($"\"lost_on_down\":{AIReportVitals.LostOnDownJson(f.Vitals, Esc)},");
        { string bagTidy = AIReportGear.BagTidyJson(f.BagTidyDraft, f.Gear, Esc); if (bagTidy != "") sb.Append(bagTidy); }
        { string openReq = AIReportVitals.OpenRequestsField(f.Vitals, Esc); if (openReq != "") sb.Append(openReq); }
        // Avoid zones as they stand (no expiry), each with how long ago it was set and why.
        sb.Append(AIReportWorld.AvoidField(f.World, Esc));
        sb.Append(AIReportWorld.MemoryField(f.World, Esc));
        lap?.Mark("rp.me");
        lap?.Mark("rp.craft");
        sb.Append(AIReportWorld.CanDoField(f.World, f.Vitals.CanRecoverGrave, Esc));
        lap?.Mark("rp.cando");
        teamJson = null; HashSet<string> teamShown = f.TeamShown, teamNames = f.TeamNames;
        if (f.Stock?.Team != null) try { teamJson = AIReportStock.TeamJson(f.Stock, Esc); } catch (Exception e) { AIPlayerSpikeMod.LogError("planner: team failed", e); teamJson = null; teamShown = null; teamNames = null; }
        string smeltStations = AIReportWorld.SmeltStationsJson(f.World, teamShown, Esc);
        sb.Append($"\"smelt_stations\":{smeltStations},");
        if (teamJson != null) sb.Append(teamJson).Append(',');
        lap?.Mark("rp.smelt");
        baseFields = AIReportStock.BaseAndChestsFields(f.Stock, Esc, includeTeamShown: teamShown == null);
        sb.Append(baseFields).Append(',');
        { string firstRepair = AIReportGear.FirstRepairField(f.Gear, Esc); if (firstRepair != "") sb.Append(firstRepair); }
        lap?.Mark("rp.base");
        sb.Append("\"inventory_actions\":").Append(AIReportStock.InventoryActionsJson(f.Stock, Esc)).Append(',');
        lap?.Mark("rp.inv");
        sb.Append(AIReportWorld.FoodFields(f.World, Esc)).Append(',');
        sb.Append(AIReportWorld.FarmField(f.World, Esc)).Append(',');
        sb.Append(AIReportWorld.CookField(f.World, Esc)).Append(',');
        lap?.Mark("rp.food");
        // Places known to the character (rendered from pre-captured facts with local teamShown).
        sb.Append(AIReportWorld.PlacesFields(f.World, teamShown, slim, Esc)).Append(',');
        lap?.Mark("rp.places");
        // Experience memory rendered from pre-captured facts.
        sb.Append(AIReportWorld.ExperienceField(f.World));
        lap?.Mark("rp.exp");
        sb.Append($"\"craft_needed\":\"{Esc(AIBrain.PrepNote)}\",");
        sb.Append(AIReportWorld.HostField(f.World));
        // Other players visible on screen (doing omitted when already on team.members).
        sb.Append(AIReportWorld.VisiblePlayersField(f.World, teamNames, Esc));
        sb.Append($"\"last_answer_rejected\":{(_rejected == null ? "null" : $"\"{Esc(_rejected)}\"")}");
        lap?.Mark("rp.mates");
        sb.Append('}');
        return sb.ToString();
    }

    // After Render: the report size line (BASESTOCK … report #n), from the fields as drawn.
    private static void Settle(ReportFacts f, string teamJson, string baseFields)
    {
        int reportId = f.ReportId;
        AIBaseStockReader.NoteReportSize(reportId, teamJson, baseFields);
    }

    // 보고 줄이기 M1: the keys and items the slim report keeps past its recent part — the plan's steps and the extra goals
    // (by_goal), and those with the goal now (the field observation's targets)
    // the slim chat, then ,"chat_more":N when some lines went (검수 K1)
    private static string SlimChat(float nowT)
    {
        string a = AIPlanner.Chat.ReportJsonSlim(nowT, AIAgent.Cur.Id, S._chatSeen, Esc, id => AIAgent.ById(id)?.Name ?? id, AIChatLog.OrderSeqs(S.Orders.OpenAll().ConvertAll(x => x.Line)), out int more);
        return more > 0 ? a + $",\"chat_more\":{more}" : a;
    }
    internal static List<string> SlimPinKeys()
    {
        var steps = new List<(string, string)>();
        foreach (var st in S.Plan.KeepsSteps()) if (st != null) steps.Add((st.Do, st.Item));   // a held plan's steps too
        var extra = new List<string>();
        foreach (var x in S.Extra.Items) extra.Add(x.Item);
        return AIReportSlim.PinKeys(steps, extra);
    }
    private static HashSet<string> SlimItems()
    {
        var r = new HashSet<string>(StringComparer.Ordinal);
        var g = AIBrain.Goal;
        if (g.IsReal && g.item != ObjectID.None) r.Add(g.item.ToString());
        foreach (var st in S.Plan.KeepsSteps()) if (!string.IsNullOrEmpty(st?.Item)) r.Add(st.Item);
        foreach (var x in S.Extra.Items) if (!string.IsNullOrEmpty(x.Item)) r.Add(x.Item);
        return r;
    }

    public const int CraftMax = int.MaxValue;   // 제작대-놓기 §2.8: can_do.craft items in all (the rest counted in craft_more)
    public const int CraftChars = int.MaxValue, PlaceChars = int.MaxValue;   // 검수 보고 길이: can_do.craft / can_do.place characters (the rest counted)

    // B1 (refactor final review): since S1 the plan reader decodes JSON escapes, so an LLM answer's \t, \r or \u0001 can
    // reach a report string (reject sentence, goal text). A raw U+0000-U+001F makes the report invalid JSON (the
    // bridge's JSON.parse answers 500), so every control character becomes a space, as \n always did. Strings without
    // control characters come out as before. Copied and checked in Tools/core-tests/ReportEscTests.cs.
    internal static string EscOf(string s) => Esc(s);   // Esc for AIReportGather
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
}
