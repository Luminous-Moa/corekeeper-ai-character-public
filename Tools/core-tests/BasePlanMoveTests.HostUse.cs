// BASEPLANMOVE 호스트 쓰는 중 (사용자 결정 2026-11-17: "물건 옮기기와 넓히기 7번 호스트가 3칸 이내라고 멈추거나 하지 마. 쓰는 중이 아니면 그냥
// 행동해." · "사용여부 확인 관련은 나 안으로" · "1. 나 / 2. 가"): the host uses a facility only when a chest or crafting window of the host's game is
// open and its object's tile is inside the facility's footprint; a window open whose object cannot be read counts as using (1 나); any tile of
// the footprint counts (2 가); a window closed is never using, whatever handler stays; the host standing near is nothing. The game reads the
// windows thinly (AIBaseTidyRun.HostUse) and the move's claim and its gate before every swing ask the Core rule.
using System;
using System.IO;
using System.Text.RegularExpressions;

public static partial class BasePlanMoveTests
{
    static void HostUse()
    {
        HostUseSight S(bool chest = false, bool chestKnown = true, int cx = 0, int cy = 0, bool craft = false, bool craftKnown = true, int kx = 0, int ky = 0) =>
            new HostUseSight { ChestUi = chest, ChestKnown = chestKnown, ChestX = cx, ChestY = cy, CraftUi = craft, CraftKnown = craftKnown, CraftX = kx, CraftY = ky };
        bool U(HostUseSight s, int x = 3, int y = 0, int w = 1, int h = 1) => AIHostUse.Using(s, x, y, w, h);
        Program.Check(!U(null) && !U(S()) && U(S(chest: true, cx: 3, cy: 0)) && !U(S(chest: true, cx: 4, cy: 0)) && U(S(craft: true, kx: 3, ky: 0)) && !U(S(craft: true, kx: 3, ky: 1))
                      && !U(S(chest: false, cx: 3, cy: 0, craft: false, kx: 3, ky: 0)),
            "BASEPLANMOVE host using: a chest or crafting window open on the facility's tile — using; another tile, or no window open (a handler left behind) — not");
        Program.Check(U(S(chest: true, chestKnown: false)) && U(S(craft: true, craftKnown: false)) && !U(S(chest: false, chestKnown: false)),
            "BASEPLANMOVE host using (결정 1 나): a window open whose object cannot be read counts as using (wait); closed — not");
        Program.Check(U(S(craft: true, kx: 4, ky: 1), 3, 0, 2, 2) && U(S(chest: true, cx: 3, cy: 1), 3, 0, 2, 2) && !U(S(craft: true, kx: 5, ky: 0), 3, 0, 2, 2) && !U(S(craft: true, kx: 2, ky: 0), 3, 0, 2, 2),
            "BASEPLANMOVE host using (결정 2 가): any tile of a bigger facility's footprint counts; outside it — not");
        // the host standing near is no reason any more; using is
        var m = new BasePlanMove { Item = "Furnace" };
        Program.Check(AIBasePlanMove.WaitWhy(3, null, false, 0) == "" && AIBasePlanMove.WaitWhy(3, null, true, 0) == "host using" && AIBasePlanMove.StrikeGate(m, true, "Furnace", true, 0, true) == "host using"
                      && AIBasePlanMove.ClaimWhy(m, 3, new MoveSight { EntSeen = true, ItemThere = "Furnace", InnerKnown = true }, true, 0) == (false, "host using"),
            "BASEPLANMOVE host using: the claim and the gate before a swing wait while the host uses it (the retry ladder as another member's use)");
        // the game's lines
        string Src(string rel) => Regex.Replace(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n"), @"//[^\n]*", "");
        string run = Src("AIBaseTidyRun.cs"), core = Src("Core/AIBasePlanMoveFlow.cs");
        Program.Check(run.Contains("AIBasePlanMove.ClaimWhy(mv, BagRoom(server, player), sight, AIBasePlanMove.HostUsingNow(mv, HostUsing(mv), unix), UsedBy(mv))") && run.Contains("AIBasePlanMove.StrikeGate(m, true, itemThere, known, inner, AIBasePlanMove.HostUsingNow(m, AIBaseTidyRun.HostUsing(m), unix))")
                      && run.Contains("AIHostUse.Using(HostUse(), m.EntX, m.EntY, m.W, m.H)") && run.Contains("Manager.ui.isChestInventoryUIShowing") && run.Contains("Manager.ui.isCraftingUIShowing")
                      && !Regex.IsMatch(run + core, @"HostNearTiles|HostDist\(|""host near"""),
            "BASEPLANMOVE host using (game): the claim and the gate ask the Core rule with the host's windows read thinly; no '3 tiles' left");
    }
}
