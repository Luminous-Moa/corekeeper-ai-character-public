// 가방상자 실기결함 검수 1 (2026-11-10, work/2026-11/2026-11-10-가방상자-실기결함/review-1.md): M1 — a maintenance goal whose
// where names the station kind only ("station:UpgradeForge", the upper's answer at t=719.5) never matched its own direct
// choice ("station:UpgradeForge@-46,16"): no progress, the goal never ended and the upgrade could repeat. The production
// AILife prefix (Matches, Bind, Resolve, ProgressKey, Remaining, RequestSatisfied) runs verbatim (ExtractLifeBinding.ps1);
// the record step is AILife.Ended's own two calls (ProgressKey, LifeProgress.Record), reached by reflection.
using System.Reflection;
static partial class Program
{
    sealed class OneWork : ILifeResult { public int ConfirmedWork => 1; public int ConfirmedReceived => 1; public int RequestedWork => 1; public string ResultStage => "upgrade confirmed"; }
    static bool RecordLike(int run, LifeSelection binding)
    {
        var state = typeof(AILife).GetProperty("S", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        typeof(AILife).GetMethod("Sync", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
        var progress = (LifeProgress)state.GetType().GetField("Progress").GetValue(state);
        var key = (LifeSelection)typeof(AILife).GetMethod("ProgressKey", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { binding });
        return progress.Record(run, key, new OneWork());
    }
    static void Review1MaintenanceCases()
    {
        const string forge = "station:UpgradeForge@-46,16";
        foreach (var form in new[] { forge, "station:UpgradeForge", "" })
        {
            Setup(); AIGoals.GoalRevision++;
            var goal = new AIGoal { kind = GoalKind.Maintenance, mode = "upgrade", item = ObjectID.CopperHelm, slot = 12, count = 1, where = form };
            AIGoals.Goal = goal;
            string name = form == "" ? "생략" : form.Contains("@") ? "좌표 있음" : "좌표 없음";
            // the direct choice ExactCandidate makes: the where resolved to the one known forge, the slot's item
            var choice = AILife.Resolve(new LifeSelection { Branch = "maintenance", Mode = "upgrade", Item = "CopperHelm", Slot = 12, Where = forge });
            Check(choice.MatchesGoal && ReferenceEquals(choice.Goal, goal) && choice.RequestedCount == 1, $"검수1 M1 ({name}): the direct upgrade at {forge} is the goal's choice (MatchesGoal {choice.MatchesGoal})");
            Check(!AILife.RequestSatisfied(choice), $"검수1 M1 ({name}): before the confirmed upgrade the request is open");
            Check(RecordLike(7, choice.Copy()), $"검수1 M1 ({name}): the confirmed upgrade is recorded as the goal's progress (LifeProgress.Record)");
            var again = AILife.Resolve(new LifeSelection { Branch = "maintenance", Mode = "upgrade", Item = "CopperHelm", Slot = 12, Where = forge });
            Check(AILife.RequestSatisfied(again) && AILife.ExplicitDone(goal, "정비", out _), $"검수1 M1 ({name}): after one upgrade the goal is done and the next upgrade choice is not made (RequestSatisfied → ExactCandidate returns none)");
            Check(!RecordLike(7, choice.Copy()), $"검수1 M1 ({name}): the same run is never counted twice");
            // another station kind never matches; another forge matches only a goal that did not name one
            var repair = AILife.Resolve(new LifeSelection { Branch = "maintenance", Mode = "upgrade", Item = "CopperHelm", Slot = 12, Where = "station:SalvageAndRepairStation@1,1" });
            Check(form == "" ? repair.MatchesGoal : !repair.MatchesGoal, $"검수1 M1 ({name}): a station of another kind matches only when the goal named no where");
            var other = AILife.Resolve(new LifeSelection { Branch = "maintenance", Mode = "upgrade", Item = "CopperHelm", Slot = 12, Where = "station:UpgradeForge@10,10" });
            Check(form == forge ? !other.MatchesGoal : other.MatchesGoal, $"검수1 M1 ({name}): another UpgradeForge matches the kind-only and the left-out where, not a goal naming (-46,16)");
        }

        Check(AIMaintenanceRules.WhereMatches("station:UpgradeForge","station:UpgradeForge@-46,16") && !AIMaintenanceRules.WhereMatches("station:UpgradeForge", "station:UpgradeForgeX@1,1")
            && !AIMaintenanceRules.WhereMatches("station:UpgradeForge@1,1", "station:UpgradeForge@-46,16") && AIMaintenanceRules.WhereMatches("", "station:UpgradeForge@-46,16") && AIMaintenanceRules.WhereMatches("station:UpgradeForge@1,1", ""),
            "검수1 M1: the one where rule (kind-only goal where = any station of that kind; a full where = that station)");

        // a reinforcement of several pieces counts each of them by itself
        const string bench = "station:SalvageAndRepairStation@1,1";
        foreach (var goal in new[] { new AIGoal { kind = GoalKind.Maintenance, mode = "reinforce", all = true, count = 1 }, new AIGoal { kind = GoalKind.Maintenance, mode = "reinforce", slots = new[] { 6, 12 }, count = 1 } })
        {
            Setup(); AIGoals.GoalRevision++; AIGoals.Goal = goal;
            LifeSelection Piece(string item, int slot) => AILife.Resolve(new LifeSelection { Branch = "maintenance", Mode = "reinforce", Item = item, Slot = slot, Where = bench });
            var first = Piece("CopperSword", 6);
            Check(first.MatchesGoal && RecordLike(9, first.Copy()) && AILife.RequestSatisfied(Piece("CopperSword", 6)) && !AILife.RequestSatisfied(Piece("CopperHelm", 12)),
                $"강화 묶음 ({(goal.all ? "all" : "slots")}): the first piece done leaves the second one open");
        }
    }
}
