// BASEPLANMOVE 기지설계 ②단계 TPC 2판 R2 (live-2-result-r2.md): a place / put back with a time limit and its tile watched (A9), then the
// nearest free tile, then held and told once; a gone member's move struck nowhere yet given back (B7ⓐ); a safe put-down ends 'dropped'
// (safe) with the slot it left free (B6); another item on the tile fails before any wait (B4); a cancel counts the asked moves it ends;
// the particles by the last syllable. And the game's lines that run them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class BasePlanMoveTests
{
    static void R2()
    {
        // A9
        Program.Check(AIBasePlanMove.PlaceStuck(1f, true) == "tile taken" && AIBasePlanMove.PlaceStuck(21f, false) != "" && AIBasePlanMove.PlaceStuck(5f, false) == ""
                      && AIBasePlanMove.AfterRestoreFail(false, true) == AIBasePlanMove.RestoreNext.Near && AIBasePlanMove.AfterRestoreFail(true, true) == AIBasePlanMove.RestoreNext.Hold
                      && AIBasePlanMove.AfterRestoreFail(false, false) == AIBasePlanMove.RestoreNext.Hold,
            "BASEPLANMOVE R2 A9: a place stuck (its tile taken, or 20 s) fails; a failed put back tries the nearest free base tile once, then holds");
        var h = new BasePlanRecord(); var hm = new BasePlanMove { Id = "m1", Item = "Furnace", State = "carry", Phase = "restore" }; h.Moves.Add(hm);
        var o1 = AIBasePlanMove.HoldNow(h, hm, "restore failed", Now); var o2 = AIBasePlanMove.RetryAfter(h, hm, "restore failed", Now);
        Program.Check(o1 == AIBasePlanMove.RetryOut.Held && o2 == AIBasePlanMove.RetryOut.HeldQuiet && hm.State == "carry" && hm.NextTry == Now + AIBasePlanMove.PauseSeconds,
            "BASEPLANMOVE R2 A9: held at once — told once ('들고 있을게요'), then quiet, tried again every 30 min, never dropped");

        // B7ⓐ: a gone member's move at phase break with the object still on its tile is given back
        var g = new BasePlanRecord(); var gm = new BasePlanMove { Id = "m1", Item = "Furnace", Owner = "ai", State = "doing", Phase = "break", Worker = "Grok", Bag0 = 1 }; g.Moves.Add(gm);
        var k = Look("Gemini", 0, joined: n => n != "Grok"); k.OnTile = m => true;
        var t1 = AIBasePlanMove.Tidy(g, k, new Dictionary<string, float>());
        if (t1.act == AIBasePlanMove.TidyAct.Free) AIBasePlanMove.Unclaim(t1.m, true);
        var k2 = Look("Gemini", 2, joined: n => n != "Grok"); k2.OnTile = m => true;
        var t2 = AIBasePlanMove.Tidy(g, k2, new Dictionary<string, float>());
        var g2 = new BasePlanRecord(); var gs = new BasePlanMove { Id = "m1", Item = "Furnace", Owner = "ai", State = "doing", Phase = "break", Worker = "Grok" }; g2.Moves.Add(gs);
        var k3 = Look("Gemini", 0, joined: n => n != "Grok"); k3.OnTile = m => false;
        var t3 = AIBasePlanMove.Tidy(g2, k3, new Dictionary<string, float>());
        Program.Check(t1.act == AIBasePlanMove.TidyAct.Free && gm.State == "ok" && gm.Phase == "" && gm.Worker == "" && t2.act == AIBasePlanMove.TidyAct.Claim && t3.act != AIBasePlanMove.TidyAct.Free,
            $"BASEPLANMOVE R2 B7ⓐ: a gone member's move after the gate but before a swing landed (still on its tile) is given back and taken at once ({t1.act} → {t2.act}); struck and gone from its tile: it waits for that member ({t3.act})");

        // B6: a safe put-down
        var s = new BasePlanRecord(); s.Slots.Add(new BasePlanSlot { Id = "s1", X = -84, Y = 28, State = BasePlanSlot.Placed, Seen = "Furnace", PlacedBy = "Claude" }); s.Slots.Add(new BasePlanSlot { Id = "s2", X = -74, Y = 24, ForMove = "m1" });
        var sm = new BasePlanMove { Id = "m1", Item = "Furnace", EntX = -70, EntY = 30, Owner = "ai", Origin = "ai", State = "carry", Phase = "restore", To = "s2", Fail = "danger" }; s.Moves.Add(sm);
        AIBasePlanMove.SafeDown(s, sm, -84, 28, Now);
        Program.Check(sm.State == "dropped" && sm.Fail.StartsWith("safe") && s.Slots[0].State == BasePlanSlot.Free && s.Slots[1].ForMove == "" && !AIBasePlanMove.Held(sm),
            $"BASEPLANMOVE R2 B6: put down safe elsewhere — the move ends dropped ({sm.Fail}): a new design may choose it again; the design slot it left is free");

        // B4: another item on the tile fails before any wait
        var cm = new BasePlanMove { Item = "Furnace" };
        var c1 = AIBasePlanMove.ClaimWhy(cm, 3, new MoveSight { EntSeen = true, ItemThere = "InventoryChest", InnerKnown = true, Inner = 2 }, false, 0);
        var c2 = AIBasePlanMove.ClaimWhy(cm, 3, new MoveSight { EntSeen = true, ItemThere = "Furnace", InnerKnown = true, Inner = 2 }, false, 0);
        Program.Check(c1.fail && c1.why.StartsWith("id") && !c2.fail && c2.why == "inner 2", $"BASEPLANMOVE R2 B4: a chest with items where the furnace was fails as changed ({c1.why}), not a wait; the furnace with items waits ({c2.why})");

        // 6: a cancel counts the asked moves its question's closing ends
        var x = new BasePlanRecord(); var xm = new BasePlanMove { Id = "m10", Item = "Furnace", Owner = "unknown", State = "planned" }; x.Moves.Add(xm);
        AIBasePlanAsk.Open(x, "claude", Now, true);
        var ended = AIBasePlanMove.Cancel(x, Now + 5);
        Program.Check(ended.Count == 1 && ended[0] == "m10" && xm.State == "dropped", $"BASEPLANMOVE R2 (결함 후보 6): '옮기기 취소' counts the asked move it ends ({ended.Count})");

        // 7: the particles
        var q = new BasePlanRecord(); var z = new BasePlanZone { Id = "craft", Kind = "craft" }; z.Rects.Add((-9, 2, -2, 7)); q.Zones.Add(z);
        q.Slots.Add(new BasePlanSlot { Id = "s2", Item = "station", X = -6, Y = 3 }); q.Slots.Add(new BasePlanSlot { Id = "s3", Item = "chest", X = -5, Y = 4, Pair = "s2", Use = "?" });
        string line = AIBasePlanAsk.AskBackLine(q, new BasePlanMove { Item = "Furnace", ToZone = "craft", To = "s2" });
        Program.Check(line == "화로는 제작 구역으로 옮기려고 해요." && AIBasePlanAsk.NameWith("CookingPot", "는") == "요리 솥은" && AIBasePlanAsk.NameWith("Furnace", "을") == "화로를"
                      && AIBasePlanAsk.With("제작 구역", "로") == "제작 구역으로" && AIBasePlanAsk.With("밭", "으로") == "밭으로" && AIBasePlanAsk.With("길", "로") == "길로" && AIBasePlanAsk.NameWith("CookingPot", "가") == "요리 솥이",
            $"BASEPLANMOVE R2 (결함 후보 7): the particle by the last syllable — {line}");

        // the game's lines
        string Src(string rel) => Regex.Replace(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n"), @"//[^\n]*", "");
        string run = Src("AIBaseTidyRun.cs"), plan = Src("AIBasePlan.Moves.cs");
        Program.Check(run.Contains("AIBasePlanMove.PlaceStuck(") && run.Contains("AIBasePlanMove.AfterRestoreFail(") && run.Contains("AIBasePlanMove.HoldNow(")
                      && run.Contains("OnTile = m =>") && run.Contains("AIBasePlanMove.Unclaim(mv, ") && run.Contains("AIBasePlanMove.SafeDown(") && run.Contains("AIBasePlanMove.ClaimWhy(")
                      && run.Contains("AIBasePlanMove.SafeDown(rec, m, _movedFrom.Value.x, _movedFrom.Value.y, unix);") && !Regex.IsMatch(run + BasePlanSources.AllCode, @"NameOf\([^)]*\)\}(는|를|가|로)")
                      && plan.Contains("AIBasePlanAsk.AskBackLine(rec, m)"),
            "BASEPLANMOVE R2 (game): the place skill watched (tile taken, 20 s) → nearest free tile → held once; a gone member's unstruck move given back; the safe put-down ends dropped, back on the tile it came from; the claim checks the item first; no fixed particle after a name");
    }
}
