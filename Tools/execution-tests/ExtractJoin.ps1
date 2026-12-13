# The join rule and its game caller are compiled whole. Extract the host's auto command and the
# planner's first-step checks, including the real inventory shortage mark for an empty bag.
$joinSource = $head + "public static partial class AIPlanner {`n"
$joinSource += Get-SourceMembers 'AIPlanner' @('public static void Enable\(')
$joinSource += Get-SourceMembers 'AIPlanner.Materials' @(
    'private static void ReceiveFill\(',
    'private static void ReceiveFailed\(')
$inventoryCheck = Get-SourceMembers 'AIInventory' @('public static string CheckGoal\(')
$dropBranch = Get-Member ($inventoryCheck -split "`r?`n") '    if \(kind == GoalKind.Drop \|\| kind == GoalKind.Give\)' 'AIInventory drop/give check'
$joinSource += @"
    private static string CheckDrop(World world, Entity player, ObjectID item, int count, string where, int slot)
    {
        var kind = GoalKind.Drop;
        int Available(World w, Entity p, ObjectID id, int at)
            => at < 0 ? (AIBody.InventoryCounts(w, p).TryGetValue(id, out int n) ? n : 0)
                      : (AIBody.SlotItem(w, p, at, out _) == id ? 1 : 0);
        object Recipient(World w, Entity p, string target) => throw new InvalidOperationException("Expected a drop");
$dropBranch
        throw new InvalidOperationException("Drop check was skipped");
    }
}
"@
$joinSource += "`npublic static partial class AIBrain {`n"
$joinSource += Get-SourceMembers 'AIBrain.CombatScript' @('internal static void ReportCombatUpper\(')
$joinSource += "}"
Set-Content -LiteralPath (Join-Path $generated 'JoinStart.Extracted.cs') -Value $joinSource -Encoding utf8
