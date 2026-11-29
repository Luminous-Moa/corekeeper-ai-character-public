// BASEPLANMOVE 호스트 쓰는 중 고침 (review-hostuse.md 꼭1 · 확인1~4): the salvage / upgrade forge windows count as a station's window (its tile
// from the crafting handler, not read → using: 결정 1); a crafting window showing with no handler is 'not read' → using; the host's own
// inventory crafting is no station; the gate's 'host using' waits (never a failed move); a failed window read is logged once a why.
using System;
using System.IO;
using System.Text.RegularExpressions;

public static partial class BasePlanMoveTests
{
    static void HostUse2()
    {
        // AIHostUse.Of(chestUi, chestRead, cx, cy, craftUi, salvageUi, forgeUi, handlerNull, handlerOwn, craftRead, kx, ky)
        bool U(HostUseSight s) => AIHostUse.Using(s, 3, 0, 1, 1);
        Program.Check(U(AIHostUse.Of(false, false, 0, 0, false, true, false, false, false, true, 3, 0)) && U(AIHostUse.Of(false, false, 0, 0, false, false, true, false, false, true, 3, 0))
                      && !U(AIHostUse.Of(false, false, 0, 0, false, true, false, false, false, true, 9, 9)) && U(AIHostUse.Of(false, false, 0, 0, false, true, false, false, false, false, 0, 0))
                      && U(AIHostUse.Of(false, false, 0, 0, false, false, true, true, false, false, 0, 0)),
            "BASEPLANMOVE host using (review-hostuse 꼭1): a salvage or upgrade forge window on the facility's tile — using; another tile — not; its tile not read (or no handler) — using (결정 1)");
        Program.Check(U(AIHostUse.Of(false, false, 0, 0, true, false, false, true, false, false, 0, 0)) && !U(AIHostUse.Of(false, false, 0, 0, true, false, false, false, true, true, 3, 0))
                      && U(AIHostUse.Of(false, false, 0, 0, true, false, false, false, false, true, 3, 0)) && !U(AIHostUse.Of(false, false, 0, 0, false, false, false, true, false, false, 0, 0))
                      && U(AIHostUse.Of(true, false, 0, 0, false, false, false, false, false, false, 0, 0)) && U(AIHostUse.Of(true, true, 3, 0, false, false, false, false, false, false, 0, 0)),
            "BASEPLANMOVE host using (review-hostuse 확인1 · 확인2): a crafting window with no handler — not read → using; the host's own inventory crafting — no station; a station's crafting window on it — using; nothing open — not");
        string run = Regex.Replace(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBaseTidyRun.cs")).Replace("\r\n", "\n"), @"//[^\n]*", "");
        int gate = run.IndexOf("string gate = AIBasePlanMove.StrikeGate(", StringComparison.Ordinal), wait = run.IndexOf("if (gate.StartsWith(\"inner\", StringComparison.Ordinal) || gate == \"host using\") { AIBaseTidyRun.Retried(rec, m, \"wait \" + gate, unix);", gate, StringComparison.Ordinal);
        string read = run.Substring(Math.Max(0, run.IndexOf("internal static HostUseSight HostUse()", StringComparison.Ordinal)));
        read = read.Substring(0, Math.Max(0, read.IndexOf("static bool TileOf(", StringComparison.Ordinal)));
        Program.Check(gate > 0 && wait > gate && wait - gate < 1500 && read.Contains("AIHostUse.Of(") && read.Contains("Manager.ui.isSalvageAndRepairUIShowing") && read.Contains("Manager.ui.isUpgradeForgeUIShowing")
                      && read.Contains("if (_hostReadErr != why)") && !Regex.IsMatch(run, @"host within 3 tiles"),
            "BASEPLANMOVE host using (game, review-hostuse 확인2 · 4 · 꼭1): the gate's 'host using' waits on the ladder (not a failed move); the windows read through the Core builder with the salvage and forge windows; a failed read logged once a why");
    }
}
