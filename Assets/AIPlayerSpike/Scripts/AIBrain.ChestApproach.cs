using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

public static partial class AIBrain
{
    private static readonly Dictionary<string, ChestApproachState> _chestApproach = new Dictionary<string, ChestApproachState>(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> _chestApproachWhy = new Dictionary<string, string>(StringComparer.Ordinal);

    internal static bool ChestApproachOn =>
        _chestApproach.TryGetValue(AIAgent.Cur?.Id ?? "", out var st) && st.Active && st.GoalRev == AIGoals.GoalRevision;

    internal static bool ChestApproachDest(out int2 dest, out string label)
    {
        if (_chestApproach.TryGetValue(AIAgent.Cur?.Id ?? "", out var st) && st.Active && st.GoalRev == AIGoals.GoalRevision)
        {
            dest = new int2(st.X, st.Y);
            label = st.Label;
            return true;
        }
        dest = default;
        label = "";
        return false;
    }

    internal static string ChestApproachDestWhy() =>
        _chestApproachWhy.TryGetValue(AIAgent.Cur?.Id ?? "", out var why) ? (why ?? "") : "";

    internal static void ChestApproachClear()
    {
        string id = AIAgent.Cur?.Id ?? "";
        if (_chestApproach.TryGetValue(id, out var st))
        {
            st.Clear();
            _chestApproach[id] = st;
        }
        _chestApproachWhy[id] = "";
    }

    // Updates the per-member chest-approach latch once at the start of a candidate build.
    internal static void UpdateChestApproach(World server, Entity player, AIObservation o)
    {
        string id = AIAgent.Cur?.Id ?? "";
        if (!_chestApproach.TryGetValue(id, out var st)) st.Clear();
        int rev = AIGoals.GoalRevision;
        bool eligible = false;
        int x = 0, y = 0, steps = 0;
        string routeWhy = "";
        try
        {
            bool runningInventory = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running && AIBody.Current is InventorySkill;
            if (AITestSwitches.CraftScript && Goal != null && Goal.IsReal && !Goal.byCode
                && (Goal.kind == GoalKind.Store || Goal.kind == GoalKind.Take)
                && !AIBase.ErrandFailedFor(Goal) && !runningInventory
                && AIInventoryMenu.CanNamedChestErrandExceptRoute(server, player, o, Goal, out var mem) && mem != null)
            {
                eligible = true;
                x = mem.tile.x;
                y = mem.tile.y;
                string r = AIInventory.ErrandRoute(server, player, mem, out steps);
                if (steps < 0) routeWhy = r ?? "";
            }
        }
        catch (Exception e)
        {
            AIPlayerSpikeMod.LogError("chest approach: eligibility check failed", e);
            eligible = false;
            routeWhy = "";
        }
        bool was = st.Active;
        bool nowOn = AIChestApproachRules.BeginBuild(ref st, rev, eligible, x, y, steps);
        _chestApproach[id] = st;
        _chestApproachWhy[id] = nowOn ? routeWhy : "";
        if (nowOn != was)
            AIPlayerSpikeMod.Log(nowOn
                ? $"CHEST-APPROACH on: goal='{Goal?.Text}' dest=({st.X},{st.Y}) steps={steps} rev={rev}"
                : $"CHEST-APPROACH off: goal='{Goal?.Text}' steps={steps} rev={rev}");
    }
}
