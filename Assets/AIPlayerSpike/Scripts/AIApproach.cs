using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

public static class AIApproach
{
    public static TunnelPlan FirstCached(World server, Entity player, IList<int2> stands, out int2 stand, out string why, bool walkOnly = false) =>
        FirstCached(server, player, stands, out stand, out why, null, walkOnly);

    internal static TunnelPlan FirstCached(World server, Entity player, IList<int2> stands, out int2 stand, out string why, AITunnel.MaterialPlans materialPlans, bool walkOnly = false) =>
        AIApproachSearch.FirstOfThree<int2, TunnelPlan>(stands, (int2 tile, out string note) => AIBrain.PlanC(server, player, tile, out note, walkOnly: walkOnly, materialPlans: materialPlans), out stand, out why);

    public static TunnelPlan FirstCachedWithUnseen(World server, Entity player, IList<int2> stands, out int2 stand, out string why, out bool unseenBlocked)
    {
        var plan = AIApproachSearch.FirstOfThreeCapped<int2, TunnelPlan>(stands,
            (int2 tile, out string note, out bool unseen) => AIBrain.PlanCWithUnseen(server, player, tile, out note, out unseen),
            out stand, out why, out bool anyUnseen);
        unseenBlocked = plan == null && anyUnseen;
        return plan;
    }

    public static AICandidate WalkCandidate(int2 stand, string what, bool progress, string description, WalkTargetKind walkTarget = WalkTargetKind.None) =>
        new AICandidate { kind = "dig", key = $"dig:{stand.x},{stand.y}", tile = stand, digWall = false, digArrive = AIPlaces.StandWalkArrive, targetLabel = what, walkTarget = walkTarget, progress = progress, desc = description };
}
