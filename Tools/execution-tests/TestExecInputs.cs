// TestExecInputs — shared answer/report JSON input builders and UnityWebRequest response helpers for execution-tests.
using System.Collections.Generic;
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

    public static string TriggerOf(JsonElement report)
        => report.GetProperty("wake").GetProperty("trigger").GetString() ?? "";

    public static JsonElement WorkOf(JsonElement report)
        => report.GetProperty("state").GetProperty("work");

    public static JsonElement BodyOf(JsonElement report)
        => report.GetProperty("state").GetProperty("body");

    public static JsonElement RecentOf(JsonElement report)
        => report.GetProperty("recent");

    public static List<JsonElement> TimelineItems(JsonElement report, string kind = null)
    {
        var list = new List<JsonElement>();
        if (!report.TryGetProperty("timeline", out var tl) || tl.ValueKind != JsonValueKind.Array) return list;
        foreach (var el in tl.EnumerateArray())
        {
            if (kind == null || (el.TryGetProperty("kind", out var k) && k.GetString() == kind))
                list.Add(el);
        }
        return list;
    }

    public static List<string> TimelineTexts(JsonElement report, string kind)
    {
        var list = new List<string>();
        foreach (var el in TimelineItems(report, kind))
        {
            if (el.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
                list.Add(t.GetString() ?? "");
        }
        return list;
    }

    public static List<string> TimelineEventTexts(JsonElement report) => TimelineTexts(report, "event");

    public static List<JsonElement> TimelineFailureGroups(JsonElement report)
    {
        var list = new List<JsonElement>();
        foreach (var el in TimelineItems(report, "failure_group"))
        {
            if (el.TryGetProperty("count", out _)) list.Add(el);
        }
        return list;
    }

    public static string TimelineAnswerRejected(JsonElement report)
    {
        foreach (var el in TimelineItems(report, "answer_rejected"))
            if (el.TryGetProperty("reason", out var r) && r.ValueKind == JsonValueKind.String)
                return r.GetString();
        return null;
    }

    public static List<string> TimelinePartialRejects(JsonElement report)
    {
        var list = new List<string>();
        foreach (var el in TimelineItems(report, "my_decision"))
        {
            if (!el.TryGetProperty("effects", out var effs) || effs.ValueKind != JsonValueKind.Array) continue;
            foreach (var ef in effs.EnumerateArray())
            {
                if (ef.TryGetProperty("kind", out var ek) && ek.GetString() == "answer_partial_rejected"
                    && ef.TryGetProperty("detail", out var dt) && dt.ValueKind == JsonValueKind.String)
                    list.Add(dt.GetString() ?? "");
            }
        }
        return list;
    }
}
