using System;
using UnityEngine;

public static class ObservationReviewTests
{
    private static ProbeSkill StartPending()
    {
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Give, ObjectID.CopperBreastArmor, "구리 흉갑", 1, "give-plan");
        var skill = new ProbeSkill("inventory:give") { Run = 17 };
        AIBody.StartSkill(Harness.World, Harness.Player, skill, 0);
        skill.BindObservationGoal();
        Time.realtimeSinceStartup = 1;
        skill.BeginObservationTick();
        skill.Observe("receipt:pending", "수령 사실 미확인");
        return skill;
    }

    private static void ObserveAndReview(ProbeSkill skill, float now)
    {
        Time.realtimeSinceStartup = now;
        AIBrain.ReviewPendingForTest(now);
        skill.BeginObservationTick();
        skill.Observe("receipt:pending", "수령 사실 미확인");
    }

    public static void Run(Action<bool, string> check)
    {
        var skill = StartPending();
        int firstRevision = AIBrain.RetainedExecutionRevision;
        check(AIBrain.ExecutionObservation.Contains("현재 목표") && AIBrain.ExecutionObservation.Contains("실행 17"),
            "actual first pending observation records the owning goal and body run");
        AIBrain.AcknowledgeObservationForTest(firstRevision);
        AIBrain.ApplyChosen(Harness.World, Harness.Player, 1.1f, "continue", skill.Key);
        ObserveAndReview(skill, 2.9f);
        check(!AIBrain._needCall && AIBrain.RetainedExecutionRevision == firstRevision,
            "same pending condition remains quiet before the review interval (ExecutionReviewSeconds 2 s)");
        ObserveAndReview(skill, 3f);
        check(AIBrain._needCall && AIBrain.RetainedExecutionRevision == firstRevision + 1 && AIBrain.ExecutionObservation.Contains("3.0초"),
            "same pending condition wakes local judgment after quiet continue without an external event");
        check(AIBody.Current == skill && skill.Status == SkillStatus.Running && skill.Facts.Count == 1,
            "review preserves selected execution and does not duplicate its historical fact list");
        AIBrain.AcknowledgeObservationForTest(AIBrain.RetainedExecutionRevision);
        AIBrain.ApplyChosen(Harness.World, Harness.Player, 3.1f, "continue", skill.Key);
        ObserveAndReview(skill, 11f);
        check(AIBrain._needCall && AIBrain.RetainedExecutionRevision == firstRevision + 2,
            "a second continue remains eligible for another quiet review rather than sleeping indefinitely");

        skill = StartPending();
        firstRevision = AIBrain.RetainedExecutionRevision;
        AIBrain.AcknowledgeObservationForTest(firstRevision);
        AIBrain.SetObservationPreparationForTest(true);
        ObserveAndReview(skill, 6f);
        check(!AIBrain._needCall && AIBrain.RetainedExecutionRevision == firstRevision,
            "unchanged observation does not enqueue a duplicate review while preparation is active");
        Time.realtimeSinceStartup = 6.1f;
        skill.Observe("receipt:source-changed", "출발 슬롯 변화가 추가로 확인됨");
        check(AIBrain._needCall && AIBrain.RetainedExecutionRevision == firstRevision + 1,
            "a genuinely new fact still updates revision while preparation is active");
        AIBrain.AcknowledgeObservationForTest(firstRevision);
        check(AIBrain.HasUnaskedObservationForTest,
            "acknowledging the observed revision leaves a newer fact unconsumed");
        AIBrain.SetObservationPreparationForTest(false);
        AIBrain.AcknowledgeObservationForTest(AIBrain.RetainedExecutionRevision);
        AIBrain.SetObservationPreparationForTest(true);
        int beforePreparing = AIBrain.RetainedExecutionRevision;
        ObserveAndReview(skill, 12f);
        check(!AIBrain._needCall && AIBrain.RetainedExecutionRevision == beforePreparing,
            "unchanged pending facts do not cancel or restart an existing preparation");
        AIBrain.SetObservationPreparationForTest(false);
        ObserveAndReview(skill, 12.1f);
        check(AIBrain._needCall && AIBrain.RetainedExecutionRevision == beforePreparing + 1,
            "pending review resumes once preparation finishes");

        skill = StartPending();
        firstRevision = AIBrain.RetainedExecutionRevision;
        AIBrain.AcknowledgeObservationForTest(firstRevision);
        skill.BeginObservationTick();
        AIBrain.ReviewPendingForTest(7f);
        check(!AIBrain._needCall && AIBrain.RetainedExecutionRevision == firstRevision,
            "a historical condition no longer observed by the skill does not generate reviews");
        skill.Status = SkillStatus.Done;
        ObserveAndReview(skill, 8f);
        check(!AIBrain._needCall && AIBrain.RetainedExecutionRevision == firstRevision,
            "an ended execution cannot generate another pending review");

        foreach (float frameSeconds in new[] { 0.05f, 2f })
        {
            skill = StartPending();
            AIBrain.AcknowledgeObservationForTest(AIBrain.RetainedExecutionRevision);
            int reviews = 0;
            float lastReview = 1f;
            bool correctlySpaced = true;
            for (float now = 1f + frameSeconds; now < 22f; now += frameSeconds)
            {
                // Production updates Brain first, then clears the body tick marker,
                // then Tick records whether this condition still occurs.
                Time.realtimeSinceStartup = now;
                AIBrain.ReviewPendingForTest(now);
                if (AIBrain._needCall)
                {
                    correctlySpaced &= now - lastReview >= AIBrain.ExecutionReviewSeconds - 0.001f && now - lastReview <= AIBrain.ExecutionReviewSeconds + frameSeconds + 0.001f;
                    lastReview = now;
                    reviews++;
                    AIBrain.AcknowledgeObservationForTest(AIBrain.RetainedExecutionRevision);
                    AIBrain.ApplyChosen(Harness.World, Harness.Player, now, "continue", skill.Key);
                }
                skill.BeginObservationTick();
                skill.Observe("receipt:pending", "수령 사실 미확인");
            }
            check(reviews >= 3 && correctlySpaced && AIBody.Current == skill,
                "Brain-before-body order sustains bounded quiet reviews at " + frameSeconds + " second frames");
        }

        skill = StartPending();
        int oldGoalRevision = skill.ObservationGoalRevision;
        AIBrain.ObserveExecution("목표 조건 관측 요청 수량 확보 1/1");
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "next-plan");
        check(AIBrain.ExecutionObservation == "없음" && !AIBrain.HasUnaskedObservationForTest,
            "new goal clears prior 1/1 event and its unconsumed wake authority");
        check(AIBody.Current == skill && skill.ObservationGoalRevision == oldGoalRevision,
            "goal replacement preserves the selected body and its original observation owner");
        AIBrain.AcknowledgeObservationForTest(AIBrain.RetainedExecutionRevision);
        ObserveAndReview(skill, 6f);
        // 반복오류 2026-11-11 F: the head names the goal that holds now; the run kept from the earlier goal is said as that
        check(AIBrain.ExecutionObservation.StartsWith("[현재 목표 ") && !AIBrain.ExecutionObservation.Contains("[이전 목표") &&
            AIBrain.ExecutionObservation.Contains("실행 17은(는) 앞 목표 '") && AIBrain.ExecutionObservation.Contains("때 시작해 이어지는 중]") &&
            !AIBrain.ExecutionObservation.Contains("1/1"),
            "continuing old body reports its pending condition under the current goal, as a run kept from the earlier goal");

        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "incomplete-plan");
        AIGoals.CheckAfterBuild(Harness.World, Harness.Player, 10f, new GoalBuildFacts { GatherFacts = "광맥 없음" });
        check(AIBrain._needCall && AIBrain.ObservationRetryAtForTest < 10.001f && AIGoals.Goal.IsReal,
            "stalled observation requires a judgment without the former five-second hold (2026-11-08)");
        int blockedAt = AIBrain.RetainedExecutionRevision;
        AIGoals.CheckAfterBuild(Harness.World, Harness.Player, 15f, new GoalBuildFacts { GatherFacts = "광맥 없음" });
        check(AIBrain._needCall && AIGoals.Goal.IsReal && AIBrain.RetainedExecutionRevision == blockedAt,
            "same blockage keeps the pending observation without duplicating it");
    }
}

// Acknowledge a specific observation revision and advance the clock independently of the body tick.
public static partial class AIBrain
{
    public static void AcknowledgeObservationForTest(int sentRevision)
    {
        S.AskedExecutionRevision = sentRevision;
        _needCall = false;
    }
    public static void ReviewPendingForTest(float now) => RefreshPendingExecution(now);
    public static bool HasUnaskedObservationForTest => S.ExecutionRevision != S.AskedExecutionRevision;
    public static float ObservationRetryAtForTest => _retryAt;
    public static void SetObservationPreparationForTest(bool preparing)
    {
        S.Preparation?.Dispose();
        S.Preparation = preparing ? new Preparation() : null;
    }
}
