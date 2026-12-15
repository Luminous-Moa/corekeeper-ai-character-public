using Unity.Entities;
using Unity.Mathematics;

static partial class Program
{
    // look / sort_chest on the real InventorySkill (the chest errand and its sort sub skill): the errand's facts a goal's settlement
    // reads are kept past its end (the sub skill is let go first), the sort's time limit under a sort_chest goal is left out of the
    // chest's failed-errand record, and every other failed end — a bag sort's time limit too — is as before.
    static void ChestPointCases()
    {
        const string sortKey = "inventory:errand_sort:1,0:0:-1:-1:1", lookKey = "inventory:errand_look:1,0:0:-1:-1:1";
        AIInventoryMove Errand(string mode, AIGoal g) => new AIInventoryMove
        {
            mode = mode, errandChest = ObjectID.Chest, errandTile = new int2(1, 0), count = 1, from = -1,
            key = mode == "errand_sort" ? sortKey : lookKey, label = "상자 chest:1,0 심부름", goal = g,
        };
        (World w, Entity p, DynamicBuffer<ContainedObjectsBuffer> box, InventorySkill sk) Begin(string mode, AIGoal g, int items, bool bindGoal = true)
        {
            var (w, p, _) = Setup();
            var (_, box) = Chest(w);
            if (items >= 1) box[0] = Item(ObjectID.Wood, 0, 5);
            if (items >= 2) box[1] = Item(ObjectID.CopperSword);
            if (g != null) Goal(w, p, g);
            AIBase.ErrandEndCount = 0; AIBase.LastErrandEnd = default;
            var sk = new InventorySkill(Errand(mode, bindGoal ? g : null)) { Key = mode == "errand_sort" ? sortKey : lookKey };
            return (w, p, box, sk);
        }

        // 1) sort_chest goal, two used slots, no slot change: the request is kept at once, the time limit at the end — both after the sub skill is gone
        {
            var g = new AIGoal { kind = GoalKind.SortChest, where = "chest:1,0" };
            var (w, p, box, sk) = Begin("errand_sort", g, 2);
            bool started = sk.Start(w, p, 0f);
            sk.Tick(w, p, 0f);
            bool requested = started && sk.Status == SkillStatus.Running && sk.SortRequested && !sk.SortTimedOut && !sk.DirectUnconfirmed
                && sk.ErrandMode == "errand_sort" && sk.MoveGoalKind == GoalKind.SortChest && AICraft.Requests.Count == 1 && AICraft.Requests[0].mode == "sort";
            sk.Tick(w, p, 4f);
            bool waiting = sk.Status == SkillStatus.Running && AICraft.Requests.Count == 1;
            sk.Tick(w, p, 9f);
            bool timedOut = sk.Status == SkillStatus.Failed && sk.SortRequested && sk.SortTimedOut && sk.DirectUnconfirmed
                && sk.ErrandFail == ErrandFailKind.Other && !sk.ErrandUnseen && (sk.Reason ?? "").Contains("8초 동안 정리 결과를 확인하지 못함") && AICraft.Requests.Count == 1;
            Check(requested && waiting && timedOut, $"CP-inv 1: a sort_chest errand keeps its request (SortRequested) and its time limit (SortTimedOut) past the end of its sub skill; one request only (req={requested}, wait={waiting}, end={timedOut}, reason='{sk.Reason}')");
            Check(AIBase.ErrandEndCount == 0, $"CP-inv 1: the time limit of a sort_chest goal's sort is not recorded as the chest's failed errand (records {AIBase.ErrandEndCount})");
            sk.Cleanup(w);
            Check(sk.SortRequested && sk.SortTimedOut && sk.DirectUnconfirmed, "CP-inv 1: the kept values stay after the skill's cleanup");
        }

        // 2) the same errand bound to no goal: its time limit is a failed errand of the chest as before
        {
            var g = new AIGoal { kind = GoalKind.Explore };
            var (w, p, box, sk) = Begin("errand_sort", g, 2, bindGoal: false);
            sk.Start(w, p, 0f); sk.Tick(w, p, 0f); sk.Tick(w, p, 9f);
            Check(sk.Status == SkillStatus.Failed && sk.SortRequested && sk.SortTimedOut && !sk.DirectUnconfirmed && sk.MoveGoalKind == GoalKind.None
                && AIBase.ErrandEndCount == 1 && AIBase.LastErrandEnd.failed && AIBase.LastErrandEnd.kind == ErrandFailKind.Other && AIBase.LastErrandEnd.errandKey == sortKey,
                $"CP-inv 2: a sort errand not bound to a sort_chest goal records its time limit as before (records {AIBase.ErrandEndCount}, unconfirmed={sk.DirectUnconfirmed})");
        }

        // 3) the sort's slot change seen: done, the request kept, no time limit
        {
            var g = new AIGoal { kind = GoalKind.SortChest, where = "chest:1,0" };
            var (w, p, box, sk) = Begin("errand_sort", g, 2);
            sk.Start(w, p, 0f); sk.Tick(w, p, 0f);
            (box[0], box[1]) = (box[1], box[0]);
            sk.Tick(w, p, 1f);
            Check(sk.Status == SkillStatus.Done && sk.SortRequested && !sk.SortTimedOut && !sk.DirectUnconfirmed && (sk.Reason ?? "").Contains("칸 순서 변화") && AIBase.ErrandEndCount == 0,
                $"CP-inv 3: a seen slot change completes the sort_chest errand (status={sk.Status}, reason='{sk.Reason}')");
        }

        // 4) fewer than two used slots: failed before any request, recorded for the chest (a blocked end, not an unknown result)
        {
            var g = new AIGoal { kind = GoalKind.SortChest, where = "chest:1,0" };
            var (w, p, box, sk) = Begin("errand_sort", g, 1);
            sk.Start(w, p, 0f); sk.Tick(w, p, 0f);
            Check(sk.Status == SkillStatus.Failed && !sk.SortRequested && !sk.SortTimedOut && !sk.DirectUnconfirmed && AICraft.Requests.Count == 0
                && (sk.Reason ?? "").Contains("열어 보니 정렬할 것이 없음") && AIBase.ErrandEndCount == 1 && ReferenceEquals(AIBase.LastErrandEnd.goal, g),
                $"CP-inv 4: a chest with one used slot fails the sort before its request, as a recorded failed errand (status={sk.Status}, requests={AICraft.Requests.Count}, reason='{sk.Reason}')");
        }

        // 5) a cancel: the words say whether the request had gone; the request is kept
        {
            var g = new AIGoal { kind = GoalKind.SortChest, where = "chest:1,0" };
            var (w, p, box, sk) = Begin("errand_sort", g, 2);
            sk.Start(w, p, 0f); sk.Tick(w, p, 0f);
            sk.Status = SkillStatus.Cancelled; sk.Reason = "상위 중단";
            sk.Cleanup(w);
            bool after = sk.SortRequested && sk.Reason == "상위 중단 — 정렬 요청을 보낸 뒤 결과 확인 전에 끝남" && AIBase.ErrandEndCount == 0;
            sk.Cleanup(w);
            bool once = sk.Reason == "상위 중단 — 정렬 요청을 보낸 뒤 결과 확인 전에 끝남";
            var (w2, p2, box2, early) = Begin("errand_sort", new AIGoal { kind = GoalKind.SortChest, where = "chest:1,0" }, 2);
            early.Start(w2, p2, 0f);
            early.Status = SkillStatus.Cancelled; early.Reason = "새 기술 전투(으)로 바뀜";
            early.Cleanup(w2);
            bool before = !early.SortRequested && early.Reason == "새 기술 전투(으)로 바뀜 — 정렬 요청을 보내기 전에 끝남";
            Check(after && once && before, $"CP-inv 5: a cancelled sort_chest errand says once whether its request had gone (after='{sk.Reason}', before='{early.Reason}')");
        }

        // 6) look: the chest is opened and read — done; cancelled before: said
        {
            var g = new AIGoal { kind = GoalKind.Look, where = "chest:1,0" };
            var (w, p, box, sk) = Begin("errand_look", g, 2);
            sk.Start(w, p, 0f); sk.Tick(w, p, 0f);
            bool read = sk.Status == SkillStatus.Done && sk.ErrandMode == "errand_look" && sk.MoveGoalKind == GoalKind.Look && sk.ErrandFail == ErrandFailKind.None
                && (sk.Reason ?? "").StartsWith("상자 chest:1,0를 열어 현재 내용 관측: ") && !sk.SortRequested && AICraft.Requests.Count == 0 && AIBase.ErrandEndCount == 0;
            var (w2, p2, box2, cut) = Begin("errand_look", new AIGoal { kind = GoalKind.Look, where = "chest:1,0" }, 2);
            cut.Start(w2, p2, 0f);
            cut.Status = SkillStatus.Cancelled; cut.Reason = "상위 중단";
            cut.Cleanup(w2);
            Check(read && cut.Reason == "상위 중단 — 상자를 열어 보기 전에 끝남", $"CP-inv 6: a look errand ends done with the chest read and moves nothing; a cancel before says so (read={read}, reason='{sk.Reason}', cut='{cut.Reason}')");
        }

        // 7) the same goal set again while the errand runs: the errand's move and the goal a failure is recorded under are the new goal
        {
            var g1 = new AIGoal { kind = GoalKind.SortChest, where = "chest:1,0" };
            var (w, p, box, sk) = Begin("errand_sort", g1, 1);
            sk.Start(w, p, 0f);
            var g2 = new AIGoal { kind = GoalKind.SortChest, where = "chest:1,0" };
            Goal(w, p, g2);
            sk.RebindErrandGoal(g2);
            sk.Tick(w, p, 0f);
            Check(sk.Status == SkillStatus.Failed && sk.MoveGoalKind == GoalKind.SortChest && AIBase.ErrandEndCount == 1 && ReferenceEquals(AIBase.LastErrandEnd.goal, g2),
                $"CP-inv 7: after RebindErrandGoal a failed end is recorded under the new goal (records {AIBase.ErrandEndCount}, new={ReferenceEquals(AIBase.LastErrandEnd.goal, g2)})");
        }

        // 8) a bag sort's time limit: a failed end with its words as before, no errand value touched
        {
            var (w, p, b) = Setup();
            b[12] = Item(ObjectID.Wood, 0, 20); b[13] = Item(ObjectID.CopperSword);
            var bagSort = AIInventoryBulk.Moves(w, p, "bag", default).First(m => m.mode == "sort_bag");
            var sk = new InventorySkill(bagSort);
            sk.Start(w, p, 0f); sk.Tick(w, p, 0f); sk.Tick(w, p, 9f);
            Check(sk.Status == SkillStatus.Failed && (sk.Reason ?? "").StartsWith("정리 요청 후 8초 동안 정리 결과를 확인하지 못함") && !sk.DirectUnconfirmed && !sk.SortTimedOut && !sk.SortRequested
                && sk.ErrandMode == "" && sk.BulkSent && sk.BulkTimedOut && AICraft.Requests.Count == 1,
                $"CP-inv 8: a bag sort's 8 s end is the failed end it was (status={sk.Status}, unconfirmed={sk.DirectUnconfirmed}, reason='{sk.Reason}')");
        }
    }
}
