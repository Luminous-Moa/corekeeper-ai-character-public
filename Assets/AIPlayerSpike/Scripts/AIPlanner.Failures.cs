using System;

public static partial class AIPlanner
{
    public static void RecordFailure(string skill, string key, string reason, string goal, float now) => S.Failures.Add(skill, key, reason, goal, now);
    internal static string TakeRecentFailuresJson(float now, Func<string, string> esc)
    {
        var groups = S.Failures.Take(out int moreGroups, out int moreCount);
        return FailureReportBuffer.ToReportJson(groups, moreGroups, moreCount, now, esc);
    }
    internal static string RecentFailuresSummary(int maxGroups = 3) => FailureReportBuffer.SummaryText(S.Failures.PeekAll(), maxGroups);
}
