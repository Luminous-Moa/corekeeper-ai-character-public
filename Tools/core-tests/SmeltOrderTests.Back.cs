// SORD (commit 4, 돌아옴 · pickup): the take's end when my share was moved (Done(옮겨짐) and its pickup steps at once, pickupwait, done-short
// '행방 모름', as before), the pickup step's kind, place and end, the hold carried by it (옮김 보유) and released when it ends, off.
using System;
using System.Collections.Generic;

public static partial class SmeltOrderTests
{
    public static void RunBack() { BackEnd(); Pick(); PickHold(); Off4(); }

    // ---- SORD-BACK (중3 · 하1 · 하6 · 하8)
    static void BackEnd()
    {
        var rows = new (int mine, int led, int chest, int bag, bool over, SmeltBackEnd want, string what)[]
        {
            (2, 3, 3, 0, false, SmeltBackEnd.AsBefore, "my share still in the station → as before"),
            (0, 0, 0, 0, false, SmeltBackEnd.AsBefore, "nothing of mine moved (mLed 0) → as before"),
            (0, 3, 3, 0, false, SmeltBackEnd.Moved, "all moved into a chest → Done(옮겨짐)"),
            (0, 3, 1, 2, false, SmeltBackEnd.PickupWait, "some still in another's bag → pickupwait"),
            (0, 3, 1, 2, true, SmeltBackEnd.Moved, "pickupwait's 30 s over → Done(옮겨짐) (the bag part too goes on by a pickup step)"),
            (0, 3, 0, 0, true, SmeltBackEnd.LostShort, "moved, found nowhere (host used it, reconnect lost it) → done-short 행방 모름"),
        };
        var bad = new List<string>();
        foreach (var r in rows) { var e = SmeltOrderBack.End(r.mine, r.led, r.chest, r.bag, r.over); if (e != r.want) bad.Add($"{r.what}: {e}"); }
        Program.Check(bad.Count == 0, $"SORD-BACK the ends of 6-2 (mLed = the book's moved share open, r = chest + bag really there): {(bad.Count == 0 ? $"{rows.Length} cases" : string.Join(" | ", bad))}");
        Program.Check(SmeltOrderBack.EndUnseen(0, 0, 3) && !SmeltOrderBack.EndUnseen(1, 0, 3) && !SmeltOrderBack.EndUnseen(0, 2, 3) && !SmeltOrderBack.EndUnseen(0, 0, 0),
            "SORD-BACK (하8) out of view the end is taken only when the book has nothing of mine there and all is in a chest");
        // 8장 재접속: the book's moved share comes back from memory.json but the registry's owed / DepositFor do not → r = 0 → done-short and closed
        var b = new SmeltOrderBook(); var e1 = b.NotePut("Claude", F, Bar, Ore, 5, 0); e1.Moved = 5;
        var end = SmeltOrderBack.End(0, b.MovedOpenOf("Claude", F, Bar), 0, 0, true); int closed = b.CloseMovedAt("Claude", F, Bar);
        Program.Check(end == SmeltBackEnd.LostShort && closed == 5 && b.MovedOpenOf("Claude", F, Bar) == 0 && b.Lines(F, Bar).Count == 0,
            "SORD-BACK after a reconnect (mLed 5, r 0): done-short, its moved share closed — no pickup step of 0, no pickupwait for nothing");
        Program.Check(SmeltOrderBack.MovedText(F, Bar, 3, 2, 1, 0, 0).Contains("상자에서 꺼내는 단계를 이어 넣음") && SmeltOrderBack.LostText(F, Bar, 3, 1).Contains("행방 모름")
            && SmeltOrderBack.MovedText(F, Bar, 3, 2, 0, 1, 6).Contains("목표 6개 중 이번 단계 1개 + 옮겨진 2개"), "SORD-BACK the words of the two ends (a count short says it)");
        var sm = Src("AISmelt.cs");
        int gd = sm.IndexOf("public static bool GoalDone(World server, Entity player, out string text)");
        int back = sm.IndexOf("var back = OrderBack(k, output, ts, got, g, out string backText);", gd), se = sm.IndexOf("else if (AITestSwitches.ShareEmpty)", gd);
        int off = sm.IndexOf("else if (ts != null && (ts.On || ts.NeedLeft >= 0))", gd), td = sm.IndexOf("else if (!AISmeltRules.TakeDone(got, g.count, k?.view, output, tr, out text)) return false;", gd);
        Program.Check(gd > 0 && back > gd && se > back && se - back < 400 && sm.Substring(back, se - back).Contains("if (back != SmeltBackEnd.AsBefore) text = backText;") && sm.Substring(back, se - back).Contains("return false;") && off > se && td > off,
            "SORD-BACK the end is judged before all three branches (share.empty on, off, TakeDone — ts may be off when the station is empty): pickupwait → not done; Moved / LostShort → done with its words");
        Program.Check(Src("Core/AISmeltOrder.cs").Contains("if (!visible && !SmeltOrderBack.EndUnseen(b.BookLeft, b.Bag, b.InChest)) { b.End = SmeltBackEnd.AsBefore; return b; }") && sm.Contains("var f = SmeltOrderBackJudge.Judge(") && sm.Contains("int n = AIShare.Order.CloseMovedAt(me, k.key, output);")
            && sm.Contains("s.pickPending = new PickPending {") && sm.Contains("if (PickWaitFor(k, x, output, ts, g, out var pkw)) { res.Add(pkw); return res; }") && sm.Contains("if (c.kind == \"smeltwait\" && x.Mode == SmeltOrderWait.Pickup) return PickWaitStale(live.view, x);"),
            "SORD-BACK wiring: out of view by the book, done-short closes the moved share, Done(옮겨짐) leaves the pickup steps for the same tick, the pickupwait choice and its Stale");
    }

    // ---- SORD-PICK (중7 · 하4 · 하6)
    static void Pick()
    {
        Program.Check(AIPlanCode.Soft(AIPlanCode.Pickup) && AIPlanShare.Label(AIPlanShare.Pickup) == "상자에서 내 몫" && AIPlanShare.ReportMark(AIPlanShare.Pickup) == " (코드: 상자에서 내 몫)" && AIPlanShare.HeadWord(AIPlanShare.Pickup) == "share_pickup"
            && !AIPlanShare.DepositAfter(true, AIPlanShare.Pickup) && AIPlanShare.Soft(AIPlanShare.Deposit) && AIPlanShare.Label(AIPlanShare.Deposit) == "맡기기",
            "SORD-PICK the pickup kind: soft (passed over when it cannot go), its label, report mark, event head word; no deposit after it; the old kinds as before");
        var taken = AIShareRules.PlanTaken(new[] { new PlanStep("take", Bar, 3, "chest:3,3") });
        Program.Check(taken.TryGetValue(Bar, out int tk) && tk == 3, "SORD-PICK T1 keeps what a pickup step took (PlanTaken counts take steps): no tidy puts it back");
        var ps = Src("AIPlanner.Share.cs"); var so = Src("AIPlanner.SmeltOrder.cs"); var sh = Src("AIShare.Deposits.cs"); var inv = Src("AIInventory.cs");
        int dep = ps.IndexOf("var dep = AIShare.DepositSteps(false);"), pk = ps.IndexOf("PickupAfterDone(server, player, goalText, source);"), t1 = ps.IndexOf("if (AIPlanShare.T1(true, S.Plan.HasNext, AtMainBase(server, player), kind))");
        Program.Check(dep > 0 && pk > dep && t1 > pk && so.Contains("if (!AIShare.SmeltOrderOn || S._deferEnd != null) return;") && so.Contains("while (at < all.Count && S.Plan.KindOf(all[at]) == AIPlanShare.Deposit) at++;"),
            "SORD-PICK the chest steps go in at the same tick as the take's end, after my deposit steps and before T1; never at a deferred take's end (하6)");
        Program.Check(so.Contains("string bad = where == null ? null : CheckGoal(server, player, s.Do, s.Item, s.Count, s.Where);") && so.Contains("AISmeltRules.UsedBy(pk.Output, new List<(string, string, string, string)>")
            && so.Contains("foreach (var s in put) AIShare.LinkPickup(s, pk.Station, pk.Output);") && ps.Contains("PickupAtStart(st);"),
            "SORD-PICK each step checked as a deposit is (CheckGoal); the bag part before the first later step that uses it; each linked to its (station, result); its chests looked at again when it starts");
        Program.Check(sh.Contains("bool pick = SmeltOrderOn && PickupNow(item.ToString(), out pst, out pout, false);") && sh.Contains("int cut = Registry.TakeConfirmed(AIAgent.Cur.Name, item.ToString(), n, key, pick, out int orderCut);")
            && inv.Contains("AIShare.PickupDoneShort(g.item.ToString(), g.where, g.count, S.moved, out string pickNote)"),
            "SORD-PICK its take shrinks my order deposits first (TakeConfirmed pickup) and gives the book's moved share back; a chest with no more of mine ends it done-short (②)");
        Program.Check(SmeltOrderBack.PickupShortText(Bar, 3, 1) == "상자에서 내 몫 CopperBar 3개 중 1개만 있었음(나머지는 공용으로 풂)", "SORD-PICK ② words");
    }

    // ---- SORD-REL (꼭1): Done(옮겨짐) → the pickup step holds the item (Keep); the step ended / gone → the reservation public at once
    static void PickHold()
    {
        var b = new SmeltOrderBook(); var e = b.NotePut("Claude", F, Bar, Ore, 5, 0); e.Moved = 5;
        var r = new ShareRegistry();
        r.AddOwed("ChatGPT", Bar, 5, "Claude", Chest, "order", 0, from: F, fromOrder: true); r.StoreConfirmed("ChatGPT", Bar, 3, Chest, true, 10);   // 3 in the chest, 2 in ChatGPT's bag
        var pick = new PlanStep("take", Bar, 3, "chest:3,3"); var pickBag = new PlanStep("take", Bar, 2, "chest:3,3");
        (string, string)? Link(PlanStep s) => ReferenceEquals(s, pick) || ReferenceEquals(s, pickBag) ? (F, Bar) : ((string, string)?)null;
        // the take ended Done(옮겨짐): the plan is [take (done), pick, …, pickBag]
        var steps = new List<PlanStep> { new PlanStep("smelt", Bar, 0, F, mode: "take"), pick, new PlanStep("craft", "CopperPickaxe", 1), pickBag };
        var s1 = SmeltOrderRules.Signal("Claude", steps, 1, b.LinesOf("Claude"), null, Link, null, null);
        var p1 = new SharePublish { Member = "Claude", Source = "s", Keep = new HashSet<string>(s1.Keep) }; r.Publish(p1, 0);
        bool held = r.DepositFor("Claude").Count == 1 && r.OrderOwedFor("Claude", Bar) == 2 && p1.Released.Count == 0 && s1.Holds.Count == 0;
        // the chest step took 3 (pickup): the book's moved share goes back 3; the bag step still ahead holds the rest
        r.TakeConfirmed("Claude", Bar, 3, Chest, pickup: true); b.PickedUp("Claude", F, Bar, 3);
        var s2 = SmeltOrderRules.Signal("Claude", steps, 3, b.LinesOf("Claude"), null, Link, null, null);
        var p2 = new SharePublish { Member = "Claude", Source = "s", Keep = new HashSet<string>(s2.Keep) }; r.Publish(p2, 1000);
        bool still = r.OrderOwedFor("Claude", Bar) == 2 && p2.Released.Count == 0 && b.MovedOpenOf("Claude", F, Bar) == 2;
        // the bag step ran out (done-short, passed over, the plan changed): no pickup ahead → Keep without it → public at once
        var s3 = SmeltOrderRules.Signal("Claude", steps, 4, b.LinesOf("Claude"), null, Link, null, null);
        var p3 = new SharePublish { Member = "Claude", Source = "s", Keep = new HashSet<string>(s3.Keep) }; r.Publish(p3, 2000);
        int closed = 0; foreach (var it in p3.Released) closed += b.CloseMoved("Claude", it);
        Program.Check(held && still && p3.Released.Contains(Bar) && r.OrderOwedFor("Claude", Bar) == 0 && r.OwedCount("ChatGPT", Bar) == 2 && closed == 2,
            "SORD-REL (꼭1) the pickup steps hold the moved share (chest and bag); after the chest step the bag step still holds the rest; when no pickup is left the rest is public at once (bag → surplus, the book's moved share closed)");
    }

    // ---- SORD-OFF (commit 4)
    static void Off4()
    {
        var sm = Src("AISmelt.cs"); var so = Src("AIPlanner.SmeltOrder.cs"); var sh = Src("AIShare.SmeltOrder.cs");
        var rows = new (string what, bool ok)[]
        {
            ("#9 take GoalDone (three branches)", sm.Contains("if (!AIShare.SmeltOrderOn || k == null || string.IsNullOrEmpty(output)) return null;")),
            ("#12 ShareAfterDone pickup", so.Contains("if (!AIShare.SmeltOrderOn || S._deferEnd != null) return;")),
            ("#13 AIInventory pickup end", sh.Contains("if (!SmeltOrderOn || !PickupNow(item, out string station, out _)) return false;")),
            ("pickup at start", so.Contains("if (!AIShare.SmeltOrderOn || st == null || S.Plan.KindOf(st) != AIPlanShare.Pickup")),
            ("pickupwait", sm.Contains("if (!AIShare.SmeltOrderOn || ts == null || ts.Takeable + ts.ComingMine > 0) return false;")),
        };
        var bad = new List<string>(); foreach (var r in rows) if (!r.ok) bad.Add(r.what);
        Program.Check(bad.Count == 0, $"SORD-OFF every place of commit 4 is behind smeltorder (off = as before; no pickup kind step is made): {(bad.Count == 0 ? $"{rows.Length} places" : "missing " + string.Join(", ", bad))}");
    }
}
