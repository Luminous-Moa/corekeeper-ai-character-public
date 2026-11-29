// GLO: ore a down took is not secured until it comes back into the bag (잃은 광석 2026-11-13; 사용자 "잃은 광석은 확보가 아니지.
// 회수해야 확보한거지"). A gather step's count = the larger of the bag's increase since the step started and the expedition
// ledger's gathering since then (AIExpedition.Gathered); the ledger never goes down, so a down's loss stayed counted
// (live-result-6 찾은 것 5). Now the ledger part loses what a down took of the step's gain (Core/AIExpeditionRules.cs
// StepLoss) and gets it back when it comes into the bag outside gathering (the own grave opened: ExpeditionLedger.Returned)
// or through a gathering choice (counted as gathered again).
using System;
using System.Collections.Generic;
using System.IO;

public static class GoalLossTests
{
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f));

    // one character's ledger and one gather step of `item` started with `start` in the bag — AIExpedition's arithmetic
    sealed class Step
    {
        public readonly ExpeditionLedger L = new ExpeditionLedger(); public readonly StepLoss Loss = new StepLoss();
        public readonly string Item; public int Bag; public readonly int Start; public readonly long Begin;
        public Step(string item, int start) { Item = item; Bag = start; Start = start; See(false); Begin = L.Acquired(item); }
        void See(bool gathering) => L.ObserveInventory(new Dictionary<string, int> { [Item] = Bag }, gathering);
        public Step Gather(int n) { Bag += n; See(true); return this; }
        public Step Use(int n) { Bag -= n; See(false); return this; }   // smelted, eaten, handed over
        public Step Back(int n, bool gathering = false) { Bag += n; See(gathering); return this; }
        // a down: the bag loses `lost` of the item (counted at the stand-up, AIVitals.LossAtStandUp → AIExpedition.DownLoss)
        public Step Down(int lost) { long before = Secured; Bag -= lost; See(false); Loss.Down(lost, before, L.Returned(Item)); return this; }
        public long Secured => StepLoss.Secured(L.Acquired(Item) - Begin, Loss, L.Returned(Item));
        public long Acquired => Math.Max(Math.Max(0, Bag - Start), Secured);   // AIExpedition.Gathered(goal, bag - start)
    }

    public static void Run() { Ledger(); Lost(); Mixed(); Live6(); Wiring(); StandUpOrder(); }

    static void Ledger()
    {
        var l = new ExpeditionLedger();
        l.ObserveInventory(new Dictionary<string, int> { ["CopperOre"] = 2 }, false);
        l.ObserveInventory(new Dictionary<string, int> { ["CopperOre"] = 5 }, true);
        l.ObserveInventory(new Dictionary<string, int> { ["CopperOre"] = 1 }, false);
        l.ObserveInventory(new Dictionary<string, int> { ["CopperOre"] = 4 }, false);
        Program.Check(l.Acquired("CopperOre") == 3 && l.Returned("CopperOre") == 3 && l.Returned("Wood") == 0,
            $"GLO ledger: a bag increase while gathering is gathered ({l.Acquired("CopperOre")}), one outside gathering is 'returned' ({l.Returned("CopperOre")}); the first look counts neither");
    }

    static void Lost()
    {
        // more 8 from 0: 8 gathered, a down takes all 8 → 0/8; the grave opened (8 back outside gathering) → 8/8
        var a = new Step("CopperOre", 0).Gather(8);
        long before = a.Acquired; a.Down(8); long down = a.Acquired; a.Back(8); long back = a.Acquired;
        Program.Check(before == 8 && down == 0 && back == 8, $"GLO lost: 8 gathered ({before}), the down took them (now {down}), the grave opened ({back})");
        // a part back: 5 of 8
        var p = new Step("CopperOre", 0).Gather(8).Down(8).Back(5);
        Program.Check(p.Acquired == 5, $"GLO lost: 5 of the 8 back → 5 ({p.Acquired})");
        // back through a gathering choice (picked up from the ground): counted once, not twice
        var g = new Step("CopperOre", 0).Gather(8).Down(8).Back(8, gathering: true);
        Program.Check(g.Acquired == 8, $"GLO lost: the 8 picked up through a gathering choice count once ({g.Acquired})");
        // gathered again after the down before the grave: only the new ones count until the grave is opened
        var n = new Step("CopperOre", 0).Gather(6).Down(6).Gather(2);
        long beforeGrave = n.Acquired; n.Back(6);
        Program.Check(beforeGrave == 2 && n.Acquired == 8, $"GLO lost: after the down 2 newly mined count ({beforeGrave}); the grave opened adds the 6 back ({n.Acquired})");
        // two downs, the second before the first came back
        var t = new Step("CopperOre", 0).Gather(5).Down(5).Gather(3).Down(3);
        long two = t.Acquired; t.Back(8);
        Program.Check(two == 0 && t.Acquired == 8, $"GLO lost: two downs (5, then 3) → 0 ({two}); both graves' 8 back → 8 ({t.Acquired})");
    }

    static void Mixed()
    {
        // 3 in the bag at the start, 5 gathered, the down takes all 8: the step's own 5 are lost (not the 3 it had); 2 mined
        // after → 2; the grave's 8 back → 7 (5 + 2)
        var b = new Step("CopperOre", 3).Gather(5).Down(8);
        long down = b.Acquired; b.Gather(2); long mined = b.Acquired; b.Back(8);
        Program.Check(down == 0 && mined == 2 && b.Acquired == 7, $"GLO mixed: start 3, +5, the down took 8 → {down}; +2 mined → {mined}; the grave → {b.Acquired}");
        // what was used on the way stays secured (the ledger's reason): 8 gathered, 3 smelted, the down took the 5 left → 3
        var u = new Step("CopperOre", 0).Gather(8).Use(3).Down(5);
        long used = u.Acquired; u.Back(5);
        Program.Check(used == 3 && u.Acquired == 8, $"GLO mixed: 3 used on the way stay secured, the 5 lost do not ({used}); back → {u.Acquired}");
        // a bag increase outside gathering before the down (a hand-over) does not pay back the later loss
        var h = new Step("CopperOre", 0).Gather(4).Back(2).Down(6);
        Program.Check(h.Acquired == 0, $"GLO mixed: 2 handed over before the down do not pay the loss back ({h.Acquired})");
        // a down that took none of the item changes nothing
        var k = new Step("CopperOre", 0).Gather(4); long kept = k.Acquired; k.Down(0);
        Program.Check(kept == 4 && k.Acquired == 4, $"GLO mixed: a down that took no ore → {k.Acquired}");
    }

    // 실기 6판 k-death (evidence-live6/seg-on-k-death.log 7538.1~7563.3): the down's loss list had no CopperOre (VITALS: down #1 lost
    // from the bag: … — the hotbar slots stay), and the step ended 8/8 with the experience got 8 (the bag's own increase): the
    // ore was not lost there. That end stays as it was.
    static void Live6()
    {
        var s = new Step("CopperOre", 0).Gather(1).Down(0).Gather(4).Gather(1).Gather(1).Gather(1);
        Program.Check(s.Acquired == 8 && s.Bag == 8, $"GLO live 6: the ore kept in the hotbar through the down — 8/8 as in the log ({s.Acquired}, bag {s.Bag})");
    }

    // 검수 1-2 (impl-1-review.md 고치면 좋음 2): in the stand-up frame the brain's goal check (AIBrain.Tick → AIGoals.CheckDone)
    // runs before AIBody.Tick → AIVitals.Tick → LossAtStandUp → AIExpedition.DownLoss, so it saw a count the down's loss was not
    // taken from yet (held only by the combat flag left from before the down). A down not counted yet holds the completion.
    static void StandUpOrder()
    {
        string mod = Src("AIPlayerSpikeMod.cs"), g = Src("AIGoals.cs"), c = Src("AICombat.cs");
        int brain = mod.IndexOf("AIBrain.Tick(server, _serverPlayer, now);"), body = mod.IndexOf("ci = AIBody.Tick(server, _serverPlayer, now);");
        // 반영 확인 고치면 좋음 9 (2026-11-13): the hold is the check's first step — before RefreshCompletion, so the stand-up frame
        // writes no '…(8/8) 완료함' observation that the next frame's '0/8' contradicts
        int combat =g.IndexOf("if (!MeasuredStep(Goal) || !CompletionObserved || AIBrain.InCombatNow) return false;"), held = g.IndexOf("if (AIVitals.DownLossPending) return false;"), done = g.IndexOf("AIPlayerSpikeMod.Log(\"GOAL completed by its observed condition: \" + detail);");
        int due = g.IndexOf("if (!Goal.IsReal || !AIRunGate.GoalCheckDue(now, _lastGoalCheck)) return false;"), refresh = due < 0 ? -1 : g.IndexOf("RefreshCompletion(server, player, now);", due);
        Program.Check(brain > 0 && body > brain && due > 0 && held > due && refresh > held && combat > refresh && done > combat && g.IndexOf("if (AIVitals.DownLossPending) return false;", held + 1) < 0,
            "GLO stand-up order (review 1-2, 반영 확인 9): the goal check runs before the vitals in a frame, so a down whose loss is not counted yet holds the whole check, its observation text too (AIVitals.DownLossPending first)");
        Program.Check(c.Contains("public static bool DownLossPending => S._downLoss != null;") && c.Contains("S._downLoss = new DownLoss {") && c.Contains("var l = S._downLoss; S._downLoss = null;"),
            "GLO stand-up order (review 1-2): pending from the down (Down) until the stand-up counts it (LossAtStandUp)");
    }

    static void Wiring()
    {
        string e = Src("AIExpedition.cs"), c = Src("AICombat.cs");
        Program.Check(e.Contains("return Math.Max(Math.Max(0, net), SecuredOf(s, goal));") && e.Contains("return StepLoss.Secured(gained, loss, s.Ledger.Returned(item));")
            && e.Contains("previous.Acquired = Math.Max(previous.Acquired, SecuredOf(s, s.Goal));") && e.Contains("loss.Down(n, before, s.Ledger.Returned(item));"),
            "GLO wiring: the step's count (AIExpedition.Gathered, the earlier steps' record) is the ledger's gathering less the down's loss not back yet");
        int add = c.IndexOf("AIDownLossRules.Add(S.Losses, l);"), call = c.IndexOf("AIExpedition.DownLoss(l.Items);");
        Program.Check(add > 0 && call > add && call - add < 300,
            "GLO wiring: the stand-up after a down gives the bag's loss to the running gather step (AIVitals.LossAtStandUp)");
    }
}
