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
    public ReportEventsFacts EventsFacts;
    public ReportChatFacts ChatFacts;
    public int SentChestHostGen;
    public int DownGoalGenSnapshot;
    public bool BuiltHeld;
    public string BuiltHeldSource;
    public float BuiltHeldAt;
    public bool BuiltPaused;
    public string BuiltPauseSource;
    public int BuiltPauseIndex;
    public float BuiltPausedAt;
    public string MaintOptSigNext;
    public bool FarmFixNotesTaken;
    public bool FirstRepairCarried;
    public GoalFacts Goal;
    public ReportGearFacts Gear;
    public ReportStockFacts Stock;
    public ReportVitalsFacts Vitals;
    public ReportWorldFacts World;
    public ReportObsFacts Obs;
}

public static partial class AIPlanReport
{
    private static AIPlanner.State S => AIPlanner.Cur;
    private static int _reportId { get => S._reportId; set => S._reportId = value; }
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
            EventsFacts = f.EventsFacts,
            ChatFacts = f.ChatFacts,
            SentChestHostGen = f.SentChestHostGen,
            DownGoalGenSnapshot = f.DownGoalGenSnapshot,
            BuiltHeld = f.BuiltHeld,
            BuiltHeldSource = f.BuiltHeldSource,
            BuiltHeldAt = f.BuiltHeldAt,
            BuiltPaused = f.BuiltPaused,
            BuiltPauseSource = f.BuiltPauseSource,
            BuiltPauseIndex = f.BuiltPauseIndex,
            BuiltPausedAt = f.BuiltPausedAt,
            MaintOptSigNext = f.MaintOptSigNext,
            FarmFixNotesTaken = f.FarmFixNotesTaken,
            FirstRepairCarried = f.FirstRepair != null && f.FirstRepair.Carry,
            Goal = f.Goal,
            Gear = f.Gear,
            Stock = f.Stock,
            Vitals = f.Vitals,
            World = f.World,
            Obs = f.Obs,
        };
    }

    // The report JSON from one Gather's values (f) and the game / mod state, read only. lap: the rp.* marks (null: none).
    // teamJson / baseFields: the team and base fields as drawn, for Settle.
    internal static string Render(ReportFacts f, AIBuildLap lap, out string teamJson, out string baseFields)
    {
        string trigger = f.Trigger;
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
        // goal, last_ended, goal_now, step, recent_ended, extra: the goal facts Gather took at its end (Core/AIReportGoal)
        sb.Append(AIReportGoal.Head(f.Goal, Esc));
        lap?.Mark("rp.goal");
        var obs = f.Obs ?? ReportObsFacts.Empty;
        sb.Append(AIReportObs.GoalField(obs.Goal, Esc));
        sb.Append(AIReportWorld.BaseBoundaryField(f.World, Esc));
        sb.Append(AIReportObs.LifeField(obs.Life, Esc));
        sb.Append(AIReportObs.ExpeditionField(obs.Expedition, slim, Esc));
        sb.Append($"\"maintenance_observation\":\"{Esc(AIReportGear.MaintenanceObservationField(f.Gear))}\",");
        { string maintOptions = AIReportGear.MaintainOptionsField(f.Gear, Esc); if (maintOptions != "") sb.Append(maintOptions); }
        sb.Append(AIReportObs.ExecutionField(obs.Execution, obs.Life, Esc));
        lap?.Mark("rp.text");
        sb.Append(AIReportGoal.PlanPart(f.Goal, Esc));   // plan, plan_dropped, plan_max, host_order and host_orders_open (Core/AIReportGoal)
        sb.Append(AIReportEvents.ChatField(f.ChatFacts, id => AIAgent.ById(id)?.Name ?? id, Esc));
        lap?.Mark("rp.plan");
        sb.Append(AIReportVitals.RecentFightsField(f.Vitals, Esc));
        lap?.Mark("rp.fights");
        sb.Append(AIReportGoal.Tail(f.Goal, Esc));   // last_decision, why_ended (the last result and its reason, in full only here)
        sb.Append(AIReportEvents.EventsField(f.EventsFacts, Esc));
        sb.Append(AIReportEvents.RecentFailuresField(f.EventsFacts, Esc));
        sb.Append(AIReportGear.MeField(f.Me, f.Vitals, f.Gear, Esc));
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
        var team = AIReportStock.RenderTeam(f.Stock, Esc, out Exception teamError);
        if (teamError != null) AIPlayerSpikeMod.LogError("planner: team failed", teamError);
        teamJson = team.Json;
        string smeltStations = AIReportWorld.SmeltStationsJson(f.World, team, Esc);
        sb.Append($"\"smelt_stations\":{smeltStations},");
        if (teamJson != null) sb.Append(teamJson).Append(',');
        lap?.Mark("rp.smelt");
        baseFields = AIReportStock.BaseAndChestsFields(f.Stock, Esc, team);
        sb.Append(baseFields).Append(',');
        { string firstRepair = AIReportGear.FirstRepairField(f.Gear, Esc); if (firstRepair != "") sb.Append(firstRepair); }
        lap?.Mark("rp.base");
        sb.Append("\"inventory_actions\":").Append(AIReportStock.InventoryActionsJson(f.Stock, Esc)).Append(',');
        lap?.Mark("rp.inv");
        sb.Append(AIReportWorld.FoodFields(f.World, Esc)).Append(',');
        sb.Append(AIReportWorld.FarmField(f.World, Esc)).Append(',');
        sb.Append(AIReportWorld.CookField(f.World, Esc)).Append(',');
        lap?.Mark("rp.food");
        // Places known to the character (rendered from pre-captured facts with Core team exclusion).
        sb.Append(AIReportWorld.PlacesFields(f.World, team, slim, Esc)).Append(',');
        lap?.Mark("rp.places");
        // Experience memory rendered from pre-captured facts.
        sb.Append(AIReportWorld.ExperienceField(f.World));
        lap?.Mark("rp.exp");
        sb.Append(AIReportObs.CraftNeededField(obs.Prep, Esc));
        sb.Append(AIReportWorld.HostField(f.World));
        // Other players visible on screen (doing omitted when already on team.members).
        sb.Append(AIReportWorld.VisiblePlayersField(f.World, team, Esc));
        sb.Append("\"last_answer_rejected\":").Append(AIReportGoal.LastAnswerRejectedValue(f.Goal, Esc));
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
    internal static List<string> SlimPinKeys()
    {
        var steps = new List<(string, string, string)>();
        var g = AIBrain.Goal;
        if (g != null && g.IsReal)
        {
            string goalDo = AIGoalKinds.Of(g.kind)?.WireName;
            if (!string.IsNullOrEmpty(goalDo))
                steps.Add((goalDo, g.item != ObjectID.None ? g.item.ToString() : null, g.mode));
        }
        foreach (var st in S.Plan.KeepsSteps()) if (st != null) steps.Add((st.Do, st.Item, st.Mode));   // a held plan's steps too
        var extra = new List<string>();
        foreach (var x in S.Extra.Items) extra.Add(x.Item);
        return AIReportSlim.PinKeys(steps, extra);
    }

    public const int CraftMax = int.MaxValue;   // 제작대-놓기 §2.8: can_do.craft items in all (the rest counted in craft_more)
    public const int CraftChars = int.MaxValue, PlaceChars = int.MaxValue;   // 검수 보고 길이: can_do.craft / can_do.place characters (the rest counted)

    // Escapes report strings and replaces raw control characters (U+0000-U+001F) with spaces via AIReportStock.Esc.
    internal static string EscOf(string s) => Esc(s);
    private static string Esc(string s) => AIReportStock.Esc(s);
}
