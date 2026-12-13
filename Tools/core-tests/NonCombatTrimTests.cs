// The repair offer depends on remaining gaps and the wall blocks on hand.
using System.IO;

public static class NonCombatTrimTests
{
    public static void Run()
    {
        // MS: 030035#103 — 28 blocks, nothing broken, a door missing: no materials; short bag: materials
        Program.Check(!AIBaseGuard.MaterialsShort(28, 0) && !AIBaseGuard.MaterialsShort(3, 3) && AIBaseGuard.MaterialsShort(2, 3) && AIBaseGuard.MaterialsShort(0, 1) && !AIBaseGuard.MaterialsShort(0, 0),
            "MS: materials only while wall blocks are fewer than the open repair+gap tiles");
        string guard = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIEdge.Guard.cs"));
        Program.Check(guard.Contains("bool short_ = AIBaseGuard.MaterialsShort(have, repairLeft + gapLeft);") && guard.Contains("if (short_ && spots.Count == 0 && scan.list.Count > 0)"),
            "MS: AIEdge.Guard offers edgemat only when short, and the no-materials note only then");
    }
}
