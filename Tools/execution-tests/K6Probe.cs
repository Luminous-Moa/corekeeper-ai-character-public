using System;
using System.Collections.Generic;
using UnityEngine;

// Keep a reference to the original move run so a replacement cannot hide an uncleared commit.
public static partial class AIBrain
{
    internal static void K6Probe(Action<bool, string> check)
    {
        const string drop = "SCRIPT pick dropped (combat takeover) area=move";
        foreach (bool takeover in new[] { false, true })
        {
            string label = takeover ? "takeover" : "control";
            Harness.Reset();
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Follow, ObjectID.None, "", 0, "host");
            Time.realtimeSinceStartup = 10f;
            var pick = new AICandidate { kind = "follow", key = "follow:2", progress = true, desc = "follow host" };
            var prep = new Preparation
            {
                GoalRevision = Revision, Trigger = "K6",
                Observation = new AIObservation { time = 10f, pos = AIBody.PosValue, health = 100, maxHealth = 100, hunger = 80 },
                Candidates = new List<AICandidate> { pick },
                FollowHost = new FollowHostState { Known = true, Visible = true, Alive = true, Key = pick.key, X = 12f }
            };
            RunCompletePrepForTest(Harness.World, Harness.Player, 10f, prep);
            var run = MsRun;
            var st = run.St;
            check(run.Pending && run.Pick == pick && run.Row?.Key == pick.key && run.Decision?.Index == 0
                && StepScriptHasPendingPick() && AIBody.Current == null, label + " queued follow:2 before application");
            check(st?.CommitKey == pick.key && st.CommitRunKey == pick.key && st.CommitCat == MoveRunState.CatFollow,
                label + " has an unapplied follow commit");

            if (takeover)
            {
                AICombatChoices.On = true;
                SetCombatForTest(true);
                var fight = new CombatScriptState(1u) { FightN = 1, InCharge = true };
                TakeCombatForTest(fight);
                check(StepScriptBlockedByCombat && fight.FirstTakeHandled && Harness.Trace.FindAll(s => s == drop).Count == 1, drop);
                check(!run.Pending && run.Pick == null && run.Row == null && run.Decision == null
                    && !HasPendingChoices && AIBody.Current == null, "takeover cleared the move choice immediately");
                check(st?.CommitKey == "" && st.CommitRunKey == "" && st.CommitCat == "" && st.CommitTier == "",
                    "takeover cleared the original move commit immediately");

                // No apply during combat. The combat guard must not be what discards the pick.
                AICombatChoices.End("K6");
                SyncCombatModeOff();
            }

            check(!StepScriptBlockedByCombat && MoveScriptInCharge && Revision == run.Rev && !AIDetonate.Waiting,
                label + " application is enabled for the same goal");
            Time.realtimeSinceStartup = 11f;
            ApplyPicksForTest(11f);
            bool result = Harness.Trace.Exists(s => s.Contains("SCRIPT RESULT") && s.Contains("area=move"));
            if (takeover)
                check(!result && AIBody.Current == null && !HasPendingChoices, "no move applied or held after combat");
            else
                check(result && AIBody.Current?.Key == pick.key && AIBody.Current.Status == SkillStatus.Running
                    && !HasPendingChoices && !Harness.Trace.Contains(drop), "control started follow:2 without takeover");
        }
    }
}
