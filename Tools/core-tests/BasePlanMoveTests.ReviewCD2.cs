// BASEPLANMOVE · BASEPLANASK review-CD2 (2026-11-17, HEAD 결정 꼭1~4 · 확인1 · 2 · 4 · 5 · 8 · 살아남은 변이): the narrow yes (a question word
// or other words around the yes word ask back), a list '1, 2번'; a swing that did not take the object is an ordinary failure (3 tries,
// paused, nothing held, the base not blocked); danger stops new moves and a running one; down while carrying → grave (not lost), put back
// when it is in the bag again, written as a person's; a release used once the object is moved; the game's lines (the tile read again after
// the walk, the carrier's Bag0, baseplan.off's 30 min and its held items, a start failure counted); the test command's yes of another tile.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class BasePlanMoveTests
{
    static void ReviewCD2()
    {
        // ---- 꼭1 · 확인1: the narrow yes
        var r = new BasePlanRecord();
        foreach (var (id, item) in new[] { ("m1", "Furnace"), ("m2", "InventoryChest"), ("m3", "WoodenChest") }) r.Moves.Add(new BasePlanMove { Id = id, Item = item, Owner = "unknown", State = "planned" });
        var q = AIBasePlanAsk.Open(r, "gemini", Now, true);
        MoveHeard C(string s) => AIBasePlanAsk.Classify(s, q, r.Moves);
        string V(MoveHeard h) => string.Join(",", h.Verdicts.OrderBy(kv => kv.Key).Select(kv => kv.Key + (kv.Value ? "+" : "-")));
        var noYes = new[] { "1번 왜 옮겨", "1번 어디로 옮겨", "1번은 내가 좋아하는 자리야", "1번은 그래서 거기 둔 거야", "1번 옮겨서 뭐 하게", "1번 옮겨 버리면 곤란해", "1번 옮겨도 되긴 하는데 나중에",
                            "1번 언제 옮겨", "1번 어떻게 옮겨", "1번 돼 근데 나중에",
                            // review-C's 13
                            "1번은 옮겨 주지 마", "1번 그래도 안 돼", "1번 좋아하는 자리라 안 돼", "1번 된다고 안 했어", "다 돼, 1번은 빼고", "상자 옮겨", "1번 돼냐", "1번 돼?", "안 돼 1번",
                            "1,2 그대로", "1, 2번 그대로", "분해 작업대 옮겨", "@모두 응" };
        var wrong = noYes.Where(s => C(s).Verdicts.Any(kv => kv.Value)).Select(s => $"'{s}' → {V(C(s))}").ToList();
        Program.Check(wrong.Count == 0 && C("1번 왜 옮겨").Kind == MoveHeardKind.AskBack && C("1번 어디로 옮겨").Kind == MoveHeardKind.AskBack && C("1번은 내가 좋아하는 자리야").Kind == MoveHeardKind.AskBack && C("1번 왜 안 돼").Kind == MoveHeardKind.AskBack && C("1번 왜 안 돼").Verdicts.Count == 0,
            "BASEPLANASK review-CD2 꼭1: a question word or other words around the yes word is no yes (asked back) — " + (wrong.Count == 0 ? "none taken" : string.Join(" | ", wrong)));
        var yes = new[] { ("1번 돼", "m1+"), ("1번 돼요", "m1+"), ("1번 옮겨 줘", "m1+"), ("1번은 옮겨도 돼", "m1+"), ("1번만 좋아!", "m1+"), ("1, 2번 돼", "m1+,m2+"), ("1,2번 옮겨", "m1+,m2+"),
                          ("1랑 2번 돼", "m1+,m2+"), ("다 돼", "m1+,m2+,m3+"), ("1번 돼 2번 안 돼", "m1+,m2-"), ("①② 좋아", "m1+,m2+") };
        var bad = yes.Where(k => V(C(k.Item1)) != k.Item2).Select(k => $"'{k.Item1}' → {V(C(k.Item1))}").ToList();
        Program.Check(bad.Count == 0, "BASEPLANASK review-CD2 꼭1 · 확인1: the narrow yes still reads — a particle, the yes word, an ending; a list '1, 2번' every number — " + (bad.Count == 0 ? "all" : string.Join(" | ", bad)));

        // ---- 꼭2: a swing that did not take the object (still on its tile) — an ordinary failure: 3 tries, paused, the base not held
        var b = new BasePlanRecord();
        var bm = new BasePlanMove { Id = "m1", Item = "Furnace", Owner = "ai", State = "doing", Phase = "break", Bag0 = 1, Worker = "Gemini" };
        var other = new BasePlanMove { Id = "m2", Item = "Anvil", Owner = "ai", State = "ok" };
        b.Moves.Add(bm); b.Moves.Add(other);
        var outs = new List<AIBasePlanMove.RetryOut>(); bool blocked = false;
        for (int i = 0; i < 4; i++)
        {
            outs.Add(AIBasePlanMove.RetryAfter(b, bm, "wait host near", Now));
            blocked |= AIBasePlanMove.Tidy(b, Look("ChatGPT", i * 2f), new Dictionary<string, float>()).act != AIBasePlanMove.TidyAct.Claim;
            if (bm.State != "paused") { bm.State = "doing"; bm.Phase = "break"; bm.Worker = "Gemini"; bm.NextTry = 0; }
        }
        Program.Check(outs.Take(3).All(o => o == AIBasePlanMove.RetryOut.Again) && outs[3] == AIBasePlanMove.RetryOut.Paused && bm.State == "paused" && !blocked && bm.Bag0 == 0,
            $"BASEPLANMOVE review-CD2 꼭2: struck once but still on its tile — no 'held' ({string.Join(",", outs)}), paused after 3, the base's other move taken meanwhile");

        // ---- 꼭3: danger — no new move, a running one stops (carrying: put down first, the game); down while carrying → grave
        var d = new BasePlanRecord(); var dm = new BasePlanMove { Id = "m1", Item = "CookingPot", EntX = 3, EntY = 0, Owner = "unknown", Origin = "unknown", State = "carry", Phase = "place", Carrier = "Gemini", Bag0 = 0, To = "s1" };
        var dn = new BasePlanMove { Id = "m2", Item = "Anvil", Owner = "ai", State = "ok" };
        d.Moves.Add(dm); d.Moves.Add(dn); d.Slots.Add(new BasePlanSlot { Id = "s1", X = -6, Y = 3, ForMove = "m1" });
        TidyLook L(string me, float t, bool danger = false, bool mine = false, bool inBag = false) { var k = Look(me, t, running: mine, mine: mine); k.Danger = danger; k.InBag = m => inBag; return k; }
        var t1 = AIBasePlanMove.Tidy(d, L("Gemini", 0, danger: true, mine: true), new Dictionary<string, float>()).act;
        AIBasePlanMove.Graved(dm, 5, 6, Now);
        var t2 = AIBasePlanMove.Tidy(d, L("ChatGPT", 1, danger: true), new Dictionary<string, float>()).act;
        var t3 = AIBasePlanMove.Tidy(d, L("ChatGPT", 1), new Dictionary<string, float>());
        var t4 = AIBasePlanMove.Tidy(d, L("Gemini", 2, inBag: false), new Dictionary<string, float>());
        var t5 = AIBasePlanMove.Tidy(d, L("Gemini", 3, inBag: true), new Dictionary<string, float>());
        Program.Check(t1 == AIBasePlanMove.TidyAct.Pause && t2 == AIBasePlanMove.TidyAct.None && t3.act == AIBasePlanMove.TidyAct.Claim && t3.m == dn
                      && dm.State == "grave" && dm.GraveX == 5 && dm.Phase == "place" && !dm.Ended && t4.m != dm && t5.act == AIBasePlanMove.TidyAct.Resume && t5.m == dm
                      && AIBasePlanMove.Resume(dm, true, false) == AIBasePlanMove.ResumeAct.Place && AIBasePlanMove.Resume(dm, false, false) == AIBasePlanMove.ResumeAct.None
                      && AIBasePlanMove.MovedOrigin(d, -6, 3, "CookingPot") && AIBasePlanMove.Held(dm),
            $"BASEPLANMOVE review-CD2 꼭3: danger — no new move ({t2}), a running one stops ({t1}); down while carrying → grave ({dm.GraveX},{dm.GraveY}), not lost, not holding the base ({t3.act}); back in the bag → placed on the design slot (its phase kept), written as a person's");
        // a grave move across a redesign and the switch off; it stays out of the deposits (Held)
        var g1 = Applied(null, Judged(Room()), Now);
        var gw = g1.Moves.Find(m => m.Item == "WoodenWorkBench"); AIBasePlanMove.Claim(gw, "Gemini", Now); AIBasePlanMove.Picked(gw, "Gemini", Now); AIBasePlanMove.Graved(gw, 1, 1, Now);
        var g2 = Applied(g1, Judged(Room()), Now + 100);
        AIBasePlanMove.SwitchOff(g2, Now + 200);
        Program.Check(g2.Moves.Exists(m => m.Id == gw.Id && m.State == "grave") && !g2.Moves.Exists(m => m.Id != gw.Id && m.Item == "WoodenWorkBench" && m.EntX == gw.EntX && !m.Ended) && gw.State == "grave" && gw.Phase == "restore",
            "BASEPLANMOVE review-CD2 꼭3: a grave move comes over a new design (no second move of it) and the switch off keeps it (put back once found)");
        // the file: grave and its tile read back
        var fr = new BasePlanRecord { BaseId = "base" }; fr.Moves.Add(new BasePlanMove { Id = "m1", Item = "Furnace", State = "grave", Phase = "restore", GraveX = -3, GraveY = 7, Carrier = "Gemini" });
        var fs = new AIBasePlanSet(); fs.Put(fr); string ft = fs.Write();
        var back = AIBasePlanSet.TryRead(ft, out var fset, null) == AIBasePlanSet.ReadResult.Ok ? fset.Find("base")?.Moves[0] : null;
        Program.Check(ft.Contains("\"grave\":[-3,7]") && back != null && back.State == "grave" && back.GraveY == 7 && fset.Write() == ft, "BASEPLANMOVE review-CD2 꼭3 (file): state grave with its tile read back byte for byte");

        // ---- 확인2: a release used once the object is moved
        var u = new BasePlanRecord(); u.Slots.Add(new BasePlanSlot { Id = "s1", X = -6, Y = 3 });
        var um = new BasePlanMove { Id = "m1", Item = "Furnace", EntX = 3, EntY = 0, Owner = "unknown", Origin = "unknown", State = "carry", Phase = "place", To = "s1" }; u.Moves.Add(um);
        u.AskedObjects.Add(new AskedObject { X = 3, Y = 0, Item = "Furnace", Answer = "free" }); u.AskedObjects.Add(new AskedObject { X = 9, Y = 9, Item = "Furnace", Answer = "no" });
        AIBasePlanMove.Placed(u, um, Now);
        Program.Check(u.AskedObjects.Count == 1 && u.AskedObjects[0].Answer == "no", "BASEPLANMOVE review-CD2 확인2: the free row is used when the move is done — a new furnace on the old tile is a new object (asked)");

        // ---- 살아남은 변이: the test command's ok row for another tile → planned (asked), for this tile → ok_kept
        var ir = Applied(null, Judged(Room()), Now);
        var free0 = ir.Slots.Find(s => s.Zone == "craft" && s.State == BasePlanSlot.Free && s.ForMove == "" && AIBasePlanSlots.Fits(s, "CookingPot", 1, 1) > 0);
        ir.AskedObjects.Add(new AskedObject { X = -6, Y = 5, Item = "CookingPot", Answer = "ok", HasTarget = true, TX = free0.X + 100, TY = free0.Y, Unix = Now });
        var other1 = AIBasePlanMove.Inject(ir, "CookingPot", -6, 5, 1, 1, "craft", null, Now, out _);
        Program.Check(other1 != null && other1.State == "planned", $"BASEPLANMOVE review-CD2 (mutant): '/ai baseplan move' with a yes for another tile → planned, asked again ({other1?.State})");

        // ---- the game's lines (꼭4 · 확인4 · 5 · 8 · 꼭3 (b) (c))
        string Src(string rel) => Regex.Replace(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n"), @"//[^\n]*", "");
        string run = Src("AIBaseTidyRun.cs"), plan = Src("AIBasePlan.cs");
        int sp = run.IndexOf("bool StartPick(World server, Entity player, float now)", StringComparison.Ordinal);
        int reread = run.IndexOf("_ent = AIEdge.PlacedAt(server, new int2(m.EntX, m.EntY), out ObjectID nowId);", sp, StringComparison.Ordinal), pk = run.IndexOf("_pick = new PickupSkill(", sp, StringComparison.Ordinal);
        string watch = Src("AIBaseTidyWatch.cs");
        Program.Check(sp > 0 && reread > sp && pk > reread && run.Contains("nowId.ToString() != m.Item") && run.Contains("AIBaseTidyWatch.Apply(server, rec, m, AIBasePlanMove.GoneAct.Hand, who, Me, unix);")
                      && watch.Contains("AIBasePlanMove.HandOver(m, who, AIBasePlanMove.HandBag0(bag, AIBasePlanMove.Reserved(rec, m.Item, who, m)), unix);")
                      && plan.Contains("const float OffRestoreSec = 1800f;") && Src("AIBasePlan.Moves.cs").Contains("foreach (var h in _offHeld) if (h.member == member && h.item == item) k++;")
                      && run.Contains("AIBasePlanMove.Failed(rec, m, \"unknown item\", AIBasePlan.Unix);") && run.Contains("if (End == SkillEnd.Down) AIBaseTidyWatch.CarrierDown(Me, _lastTile);")
                      && watch.Contains("AIBasePlanMove.Graved(m, tile.x, tile.y, unix);") && run.Contains("if (!k.Down && cur is BaseMoveSkill bs && bs.Shelter(server, player, now)) return true;")
                      && run.Contains("bool danger = Danger(server, player, now);") && run.Contains("Danger = danger,"),
            "BASEPLANMOVE review-CD2 (game): the tile read again after the walk and its item compared before the strike; the new carrier's Bag0; baseplan.off waits 30 min and keeps what is carried out of the deposits; a start failure ends the move; down while carrying → grave; danger read for each member, carrying → put down first");
    }
}
