// TestExecInputs — shared answer/report JSON input builders and UnityWebRequest response helpers for execution-tests.
using System.Text.Json;
using UnityEngine.Networking;

internal static class TestExecInputs
{
    public static string AnswerJson(
        string decision,
        int report,
        int goalRev,
        string say = "",
        string why = "ok",
        string order = null,
        string extraFields = "")
    {
        string orderPart = order == null ? "" : $",\"order\":\"{order}\"";
        string sayPart = string.IsNullOrEmpty(say) ? "" : $",\"say\":\"{say}\"";
        string tail = string.IsNullOrEmpty(extraFields) ? "" : "," + extraFields;
        return $"{{\"answer\":{{\"decision\":\"{decision}\",\"for\":{{\"report\":{report},\"goal_rev\":{goalRev}}}{sayPart},\"why\":\"{why}\"{orderPart}{tail}}}}}";
    }

    public static void QueueJson(
        string body,
        long code = 200,
        UnityWebRequest.Result res = UnityWebRequest.Result.Success,
        string err = "")
    {
        UnityWebRequest.ScriptedResponses.Enqueue(req =>
        {
            req.result = res;
            req.responseCode = code;
            req.error = err;
            req.downloadHandler.text = body ?? "";
            req.isDone = true;
        });
    }

    public static void QueueError(UnityWebRequest.Result res, long code, string err, string body = "")
        => QueueJson(body, code, res, err);

    public static string LastSentReportJson()
    {
        if (string.IsNullOrEmpty(AIPlanner.LastRequestBody)) return "";
        using (var doc = JsonDocument.Parse(AIPlanner.LastRequestBody))
            return doc.RootElement.GetProperty("report").GetRawText();
    }

    public static ReportFacts ReportFactsForGoal(GoalFacts goal = null)
        => new ReportFacts { Goal = goal ?? new GoalFacts() };
}
