// AIMemRules.Exit — the class of an exit result the memory writer keeps (기억 SQLite B3 W8, 2026-11-23; design
// work/2026-11/2026-11-16-기억조회이전/design-v3.md 2.1 W8, D10, J1). A part of its own because it reads the mod's own
// words (AITravelRules, ExpBlocked in AIExpCore.cs): the writer files (Tools/core-tests/monocheck/memdb.rsp) never need it —
// the class is decided where the hook is (AIMemSql.ExitResult) and handed to the feed as a value.
// - dead_end: AITravelRules.DeadEndHalt (taken first: ExpBlocked.Outcomes holds it too, so IsBlocked alone would call a dead
//   end blocked)
// - blocked: the rest of ExpBlocked.IsBlocked (the loop LoopHalt included, as the bridge's BLOCKED_RE after the small fix),
//   and the two old words an old world's travel-memory may still hold (OldBlocked: still blocked, as the bridge reads them)
// - passed: "공간 N로 이어짐" (a way that went on)
// - stopped: anything else (a fork, dark, lost, the map changed — RelostHalt —, an unknown word)
// The bridge reads blocked / dead with its own BLOCKED_RE / DEAD_RE (memquery.mjs); the table
// Tools/core-tests/fixtures/exit-class-table.json holds both sides to one answer (core-tests MDB-P5, exitclass.test.mjs).
// Unity-free (Tools/core-tests).
using System.Text.RegularExpressions;

internal static partial class AIMemRules
{
    internal static readonly string[] OldBlocked = { "고른 출구가 막힘", "고른 쪽 끝이 막힘" };
    private static readonly Regex Passed = new Regex(@"^공간 \d+로 이어짐$", RegexOptions.CultureInvariant);

    internal static string ExitClass(string outcome)
    {
        if (string.IsNullOrEmpty(outcome)) return "stopped";
        if (outcome == AITravelRules.DeadEndHalt) return "dead_end";
        if (ExpBlocked.IsBlocked(outcome) || System.Array.IndexOf(OldBlocked, outcome) >= 0) return "blocked";
        return Passed.IsMatch(outcome) ? "passed" : "stopped";
    }
}
