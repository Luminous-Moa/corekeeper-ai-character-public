using Unity.Entities;
using Unity.Mathematics;

static partial class Program
{
    // The pointed chest's approach probe (a look / sort_chest goal's picked chest): no item, bag room or chest contents are asked —
    // only that the chest is remembered, the bag can be read and allowChest lets it; the way is asked without recording it as found.
    static void ChestPointMenuChecks()
    {
        var (w, p, b) = Setup();
        for (int i = 0; i < 40; i++) b[i] = Item(ObjectID.IronSword, 1);   // a full bag of one kind: nothing to store by, no room to take
        var tile = new int2(14, 0);
        AIBase.Memories.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = tile, openedUnix = 0, slots = 36, free = 36 });   // never opened, nothing known inside
        SetGoal(w, p, new AIGoal { kind = GoalKind.Look, where = "chest:14,0" });
        AIChestWay.FoundAt.Clear();
        AIChestWay.PlanFoundAt.Clear();
        AIBase.TestOutOfView = true;
        try
        {
            var probe = AIInventoryMenu.ProbeChestPointApproach(w, p, tile, null);
            bool shape = probe.Eligible && probe.DirectNamed && !probe.HasAlternative && !probe.CanActNow && probe.X == 14 && probe.Y == 0
                && probe.TargetKey == "chest:14,0" && probe.Prefix == "지목 상자 접근" && probe.TargetLabel == "지목 상자 (14,0)"
                && probe.RouteSteps >= 0 && probe.RouteWhy == "";
            Check(shape, $"CP-menu 1: the pointed chest's probe is eligible with a full bag and a never-opened chest (no item, room or contents check): steps={probe.RouteSteps} key={probe.TargetKey} label='{probe.TargetLabel}'");
            Check(AIChestWay.FoundAt.Count == 0 && AIChestWay.PlanFoundAt.Count == 0, $"CP-menu 2: the probe asks the way without recording it as found (Found={AIChestWay.FoundAt.Count} PlanFound={AIChestWay.PlanFoundAt.Count})");

            var refused = AIInventoryMenu.ProbeChestPointApproach(w, p, tile, t => false);
            var allowed = AIInventoryMenu.ProbeChestPointApproach(w, p, tile, t => t.x == 14 && t.y == 0);
            var unknown = AIInventoryMenu.ProbeChestPointApproach(w, p, new int2(99, 99), null);
            Check(!refused.Eligible && string.IsNullOrEmpty(refused.TargetKey) && allowed.Eligible && !unknown.Eligible,
                $"CP-menu 3: allowChest decides (asked with the chest's tile); a tile with no remembered chest gives no probe (refused={refused.Eligible} allowed={allowed.Eligible} unknown={unknown.Eligible})");

            AICraft.TestNoStands = true; AICraft.TestWallStands = null;   // no walkable tile and no known wall round the chest
            var noWay = AIInventoryMenu.ProbeChestPointApproach(w, p, tile, null);
            Check(noWay.Eligible && noWay.RouteSteps < 0 && !string.IsNullOrEmpty(noWay.RouteWhy) && noWay.TargetKey == "chest:14,0" && AIChestWay.FoundAt.Count == 0 && AIChestWay.PlanFoundAt.Count == 0,
                $"CP-menu 4: with no known way the probe stays eligible with the way's words (the approach goes toward the chest): steps={noWay.RouteSteps} why='{noWay.RouteWhy}'");

            AICraft.TestNoStands = false;
            TunnelPlan MakePlan(bool partial, bool shutLeg, bool noCloser, bool frontAtEdge, bool nearFront, string words = "앞길 막힘")
            {
                var tp = new TunnelPlan { partial = partial, ShutLeg = shutLeg, noCloser = noCloser, FrontAtEdge = frontAtEdge, nearFront = nearFront, frontWords = words };
                for (int i = 0; i < 6; i++) tp.path.Add(new int2(i, 0));
                return tp;
            }
            var routeCases = new[]
            {
                (name: "full", plan: MakePlan(false, false, false, false, false), usable: true, enclosed: false),
                (name: "edge-clean", plan: MakePlan(true, false, false, true, false), usable: true, enclosed: false),
                (name: "ShutLeg", plan: MakePlan(true, true, false, true, false, "막다른 구역"), usable: false, enclosed: true),
                (name: "noCloser", plan: MakePlan(true, false, true, true, false, "물 막힘"), usable: false, enclosed: true),
                (name: "!FrontAtEdge", plan: MakePlan(true, false, false, false, false, "창 안 끝"), usable: false, enclosed: false),
                (name: "nearFront", plan: MakePlan(true, false, false, true, true, "앞길 미관측"), usable: false, enclosed: false),
            };
            bool sixOk = true;
            string sixDetail = "";
            foreach (var rc in routeCases)
            {
                AIChestWay.FoundAt.Clear();
                AIChestWay.PlanFoundAt.Clear();
                AIWayLayer.Memory.PlanResultCalls = 0;
                AIApproach.TestPlanForStand = _ => rc.plan;
                var rp = AIInventoryMenu.ProbeChestPointApproach(w, p, tile, null);
                bool ok = rp.Eligible && AIChestWay.FoundAt.Count == 0 && AIChestWay.PlanFoundAt.Count == 0 && AIWayLayer.Memory.PlanResultCalls == 0
                    && (rc.usable
                        ? rp.RouteSteps == 6 && rp.RouteWhy == ""
                        : rp.RouteSteps == -1 && !string.IsNullOrEmpty(rp.RouteWhy)
                            && rp.RouteWhy.Contains(rc.enclosed ? AIWayMemory.EnclosedWords(rc.plan.frontWords) : rc.plan.frontWords));
                if (!ok) { sixOk = false; sixDetail = $"{rc.name}: steps={rp.RouteSteps} why='{rp.RouteWhy}' found={AIChestWay.FoundAt.Count} pr={AIWayLayer.Memory.PlanResultCalls}"; break; }
            }
            Check(sixOk, $"CP-menu 5: ProbeChestPointApproach shares ChestApproachRoute across 6 plan kinds with 0 memory writes ({(sixOk ? "ok" : sixDetail)})");
        }
        finally
        {
            AIBase.TestOutOfView = false;
            AICraft.TestNoStands = false;
            AIApproach.TestPlanForStand = null;
        }
    }
}
