// AIBuildFallback — what the decision preparation does when building the choices fails again and again (N1, 재실기
// 2026-11-09: a NullReferenceException in the candidate assembly failed every 2 s, 19 times; no decision went out for 38 s,
// and the open bag menu that caused it is closed only by a decision). Unity-free (Tools/core-tests ReliveFixTests N1).
// - every failed build counts; a finished full build clears the count (a finished minimal one does not);
// - from MinimalAfter failures in a row the next build is the minimal set (the running action's "continue", the open
//   menu's own entries when they can be read, wait, stop / request_plan), so a decision still goes out; the build after
//   it is the full one again (the cause may be gone), so the two alternate while the full one keeps failing;
// - at ReportAfter failures in a row (once per run of failures) the upper LLM gets an event and the host a chat line.
public static class AIBuildFallback
{
    public const int MinimalAfter = 2;
    public const int ReportAfter = 3;

    // the full build is tried again after each minimal one (the cause may be gone), so they alternate while it fails
    public static bool Minimal(int failsInRow, bool lastWasMinimal) => failsInRow >= MinimalAfter && !lastWasMinimal;
    // S3 (독립 검수 2026-11-09): the tool-short rebuild calls the build again from inside a full build. That inner call is
    // part of the full build, never a new one: after failures in a row it would otherwise go out as the minimal set (the
    // outer full build had just cleared "last was minimal") and the finished build would not clear the failure count.
    public static bool MinimalNow(int failsInRow, bool lastWasMinimal, bool innerRebuild) => !innerRebuild && Minimal(failsInRow, lastWasMinimal);
    public static bool Report(int failsInRow) => failsInRow == ReportAfter;

    // the error in a few words ("NullReferenceException at AIBrain.Candidates.cs:1231" or the type only)
    public static string Short(string type, string where) => string.IsNullOrEmpty(where) ? (type ?? "") : $"{type} at {where}";

    // "AIBrain.Candidates.cs:1231": the first stack frame with a source file and line ("" when none)
    public static string FirstModFrame(string stack)
    {
        if (string.IsNullOrEmpty(stack)) return "";
        foreach (var line in stack.Split('\n'))
        {
            int at = line.LastIndexOf(".cs:", System.StringComparison.Ordinal);
            if (at < 0) continue;
            int start = line.LastIndexOfAny(new[] { '\\', '/', ' ' }, at) + 1;
            int end = at + 4; while (end < line.Length && char.IsDigit(line[end])) end++;
            return line.Substring(start, end - start);
        }
        return "";
    }

    // the fact on the minimal set's wait option (decision input)
    public static string Fact(int failsInRow, string error)
        => $"선택지 준비가 {failsInRow}번 연속 실패해 최소한의 선택지만 냄({error}). 주변 일·탐험·이동 선택지는 이번에 없음.";

    // the event for the upper LLM and the host's chat line
    public static string Event(int failsInRow, string error)
        => $"선택지 준비 {failsInRow}번 연속 실패({error}); 최소한의 선택지로 판단을 이어 감";
}
