// BASEPLANMOVE review-D (2026-11-17, HEAD 결정 D꼭1~5 · D확인1 · 2 · 4 · 5 · 6 · 10 · 11): the move run's choices as Core rules — three
// members ticking in the world's order and the second nearest takes the move (a look clock each); a fight or a down lets the skill go
// and nothing starts; a member's own move taken up at its boundary; the tries (3, the gap growing, then paused and cancelled 30 min
// later; a carried one held, told once); the switch off, a cancel, the host's stop while struck → put back on its own tile, never placed
// on the target, never written as the AI's; the gate before every swing; the search's ground and chest gain; Resume by the bag count
// before the strike; a member gone; the test command keeping the asked-once rules. And the game's lines that run them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class BasePlanMoveTests
{
    static TidyLook Look(string me, float now, Func<BasePlanMove, bool> nearest = null, bool running = false, bool mine = false, bool combat = false, bool down = false, Func<string, bool> joined = null) =>
        new TidyLook { Me = me, On = true, MoveOn = true, Here = true, Now = now, Unix = Now + (long)now, Nearest = nearest, Running = running, RunningMine = mine, Combat = combat, Down = down, Joined = joined };

    static void ReviewD()
    {
        // ---- 꼭4: three members tick in the world's order every frame; Gemini (the second) is the nearest — it takes the move in a second
        var r = new BasePlanRecord();
        r.Moves.Add(new BasePlanMove { Id = "m1", Item = "Furnace", EntX = 3, EntY = 0, Owner = "ai", State = "ok" });
        var clocks = new Dictionary<string, float>(StringComparer.Ordinal);
        string who = null; float at = -1;
        for (int f = 0; f < 180 && who == null; f++)
        {
            float t = f / 60f;
            foreach (var me in new[] { "Claude", "Gemini", "ChatGPT" })
            {
                var (act, m) = AIBasePlanMove.Tidy(r, Look(me, t, mv => me == "Gemini"), clocks);
                if (act == AIBasePlanMove.TidyAct.Claim) { who = me; at = t; break; }
            }
        }
        Program.Check(who == "Gemini" && at <= 1.01f, $"BASEPLANMOVE review-D 꼭4: three members in the world's order — the nearest (the second) takes the move ({who} at {at:F2}s): each member has its own look clock");

        // ---- 꼭1: a fight or a down lets the running skill go (Pause), nothing starts or goes on meanwhile; at the boundary after it, Resume
        var g = new BasePlanRecord(); var gm = new BasePlanMove { Id = "m1", Item = "Furnace", Owner = "ai", State = "carry", Phase = "place", Carrier = "Gemini" }; g.Moves.Add(gm);
        var c0 = new Dictionary<string, float>();
        var a1 = AIBasePlanMove.Tidy(g, Look("Gemini", 1, mine: true, running: true, combat: true), c0).act;
        var a2 = AIBasePlanMove.Tidy(g, Look("Gemini", 1, mine: true, running: true, down: true), c0).act;
        var a3 = AIBasePlanMove.Tidy(g, Look("Gemini", 1, mine: true, running: true), c0).act;
        var a4 = AIBasePlanMove.Tidy(g, Look("Gemini", 2, combat: true), c0).act;
        var a5 = AIBasePlanMove.Tidy(g, Look("Gemini", 2, down: true), c0).act;
        var a6 = AIBasePlanMove.Tidy(g, Look("Gemini", 3, running: true), c0).act;   // the fight's own skill still running
        var a7 = AIBasePlanMove.Tidy(g, Look("Gemini", 4), c0);
        Program.Check(a1 == AIBasePlanMove.TidyAct.Pause && a2 == AIBasePlanMove.TidyAct.Pause && a3 == AIBasePlanMove.TidyAct.Hold && a4 == AIBasePlanMove.TidyAct.None && a5 == AIBasePlanMove.TidyAct.None
                      && a6 == AIBasePlanMove.TidyAct.None && a7.act == AIBasePlanMove.TidyAct.Resume && a7.m == gm && gm.State == "carry" && gm.Phase == "place",
            $"BASEPLANMOVE review-D 꼭1: in a fight or down the move skill lets go ({a1}, {a2}) with its state kept; nothing starts while fighting, down or another skill runs ({a4}, {a5}, {a6}); after it, taken up again ({a7.act})");

        // ---- 꼭2: the tries — 3 with a growing gap, then paused, cancelled 30 min later; not claimed before its next try; a carried one held
        var w = new BasePlanRecord(); var wm = new BasePlanMove { Id = "m1", Item = "Furnace", Owner = "ai", State = "ok", To = "s1" }; w.Moves.Add(wm); w.Slots.Add(new BasePlanSlot { Id = "s1", ForMove = "m1" });
        var outs = new List<AIBasePlanMove.RetryOut>(); var gaps = new List<long>();
        for (int i = 0; i < 4; i++) { AIBasePlanMove.Claim(wm, "Gemini", Now); outs.Add(AIBasePlanMove.RetryAfter(w, wm, "wait inner 3", Now)); gaps.Add(wm.NextTry - Now); if (wm.State != "paused") wm.NextTry = 0; }
        var wc = new Dictionary<string, float>();
        bool early = AIBasePlanMove.Tidy(w, Look("Gemini", 0), wc).act == AIBasePlanMove.TidyAct.Claim;
        bool cancelled = AIBasePlanMove.PauseIfLong(w, wm, Now + AIBasePlanMove.PauseSeconds);
        var w2 = new BasePlanRecord(); var wn = new BasePlanMove { Id = "m1", Item = "Furnace", Owner = "ai", State = "ok", NextTry = Now + 100 }; w2.Moves.Add(wn);
        bool waits = AIBasePlanMove.Tidy(w2, Look("Gemini", 0), new Dictionary<string, float>()).act == AIBasePlanMove.TidyAct.None && AIBasePlanMove.Tidy(w2, Look("Gemini", 200), new Dictionary<string, float>()).act == AIBasePlanMove.TidyAct.Claim;
        var cm = new BasePlanMove { Id = "m2", Item = "Furnace", State = "carry", Phase = "restore" };
        var couts = Enumerable.Range(0, 5).Select(_ => AIBasePlanMove.RetryAfter(w, cm, "restore failed", Now)).ToList();
        Program.Check(outs.Take(3).All(o => o == AIBasePlanMove.RetryOut.Again) && outs[3] == AIBasePlanMove.RetryOut.Paused && gaps[0] < gaps[1] && gaps[1] < gaps[2] && !early && cancelled && wm.State == "dropped" && w.Slots[0].ForMove == "" && waits
                      && couts.Take(3).All(o => o == AIBasePlanMove.RetryOut.Again) && couts[3] == AIBasePlanMove.RetryOut.Held && couts[4] == AIBasePlanMove.RetryOut.HeldQuiet && cm.State == "carry" && cm.NextTry == Now + AIBasePlanMove.PauseSeconds,
            $"BASEPLANMOVE review-D 꼭2: a wait tried again 3 times ({string.Join(",", gaps.Take(3))}s), then paused, cancelled 30 min later (its mark let go); not taken before its next try; a carried one never let go — held, told once ({string.Join(",", couts)})");

        // ---- 꼭3: struck while the switch goes off / a cancel / the host's stop → put back on its own tile, never on the target; written as a person's
        var s = new BasePlanRecord(); s.Slots.Add(new BasePlanSlot { Id = "s1", X = -6, Y = 3, ForMove = "m1" });
        var sm = new BasePlanMove { Id = "m1", Item = "CookingPot", EntX = 3, EntY = 0, Owner = "unknown", Origin = "unknown", State = "doing", Phase = "break", To = "s1", OkUnix = Now, Worker = "Gemini" }; s.Moves.Add(sm);
        AIBasePlanMove.SwitchOff(s, Now);
        var skillAct = AIBasePlanMove.SkillNow(sm, false);
        AIBasePlanMove.Picked(sm, "Gemini", Now + 1);
        bool asPerson = AIBasePlanMove.MovedOrigin(s, 3, 0, "CookingPot");
        var c = new BasePlanRecord(); c.Slots.Add(new BasePlanSlot { Id = "s1", X = -6, Y = 3, ForMove = "m1" });
        var cw = new BasePlanMove { Id = "m1", Item = "CookingPot", EntX = 3, EntY = 0, Owner = "unknown", State = "doing", Phase = "walk", To = "s1", OkUnix = Now }; c.Moves.Add(cw);
        c.AskedObjects.Add(new AskedObject { X = 3, Y = 0, Item = "CookingPot", Answer = "ok", HasTarget = true, TX = -6, TY = 3 });
        AIBasePlanMove.Cancel(c, Now);
        var h = new BasePlanRecord(); var hw = new BasePlanMove { Id = "m1", Item = "Furnace", State = "doing", Phase = "walk", Worker = "G" }; var hc = new BasePlanMove { Id = "m2", Item = "Anvil", State = "carry", Phase = "place", Carrier = "G" }; h.Moves.Add(hw); h.Moves.Add(hc);
        AIBasePlanMove.HostStop(h, hw, Now); AIBasePlanMove.HostStop(h, hc, Now);
        Program.Check(skillAct == AIBasePlanMove.SkillAct.PutBack && sm.State == "carry" && sm.Phase == "restore" && asPerson && !AIBasePlanMove.MovedOrigin(s, -6, 3, "WoodenWorkBench")
                      && cw.State == "dropped" && AIBasePlanMove.SkillNow(cw, false) == AIBasePlanMove.SkillAct.Stop && c.AskedObjects[0].Answer == "no"
                      && hw.State == "dropped" && hw.Fail == "stopped" && hc.Phase == "restore" && hc.State == "carry" && AIBasePlanMove.SkillNow(hc, false) == AIBasePlanMove.SkillAct.PutBack && AIBasePlanMove.SkillNow(hc, true) == AIBasePlanMove.SkillAct.Go,
            "BASEPLANMOVE review-D 꼭3: struck when the switch goes off — the running skill puts it back (restore stays after the bag +1, a person's written as a person's at its tile); a cancel or the host's stop before the strike — the skill stops; carried and stopped — put back");

        // ---- 꼭5 · 확인4: the gate before every swing and the waits before a claim
        var gm5 = new BasePlanMove { Item = "WoodenChest" };
        Program.Check(AIBasePlanMove.StrikeGate(gm5, true, "WoodenChest", true, 0, false) == "" && AIBasePlanMove.StrikeGate(gm5, true, "WoodenChest", true, 300, false) == "inner 300" && AIBasePlanMove.StrikeGate(gm5, true, "WoodenChest", false, 0, false) == "inner_unread"
                      && AIBasePlanMove.StrikeGate(gm5, true, "Furnace", true, 0, false) == "id WoodenChest≠Furnace" && AIBasePlanMove.StrikeGate(gm5, true, "WoodenChest", true, 0, true) == "host using" && AIBasePlanMove.StrikeGate(gm5, false, "", false, 0, true) == ""
                      && AIBasePlanMove.WaitWhy(0, null, false, 0) == "bag full" && AIBasePlanMove.WaitWhy(3, new MoveSight { EntSeen = true, InnerKnown = true, Inner = 2 }, false, 0) == "inner 2" && AIBasePlanMove.WaitWhy(3, null, true, 0) == "host using"
                      && AIBasePlanMove.WaitWhy(3, null, false, 1) == "in use" && AIBasePlanMove.WaitWhy(3, new MoveSight { EntSeen = true, InnerKnown = true }, false, 0) == "",
            "BASEPLANMOVE review-D 꼭5 · 확인4 (사용자 결정 2026-11-17: 호스트 3칸 → 호스트 쓰는 중): right before every swing — items put in while it walked (Q2 (가)), the inside unread, another item, the host using it stop it; before a claim — a full bag, the inside, the host using it, another member using it wait");

        // ---- 확인1 · 2: the search's ground and chest gain; Resume by the bag count before the strike (no false duplicate)
        var g0 = AIBasePlanMove.Search(new MoveSearchSight { OnGround = true, MemberWithIt = "ChatGPT" }, 10);
        var g1 = AIBasePlanMove.Search(new MoveSearchSight { OnGround = true }, 61);
        var rb = new BasePlanMove { State = "doing", Phase = "break", Bag0 = 1 };
        Program.Check(g0.act == AIBasePlanMove.SearchAct.Ground && g1 == (AIBasePlanMove.SearchAct.Lost, "ground") && AIBasePlanMove.Resume(rb, 1 > rb.Bag0, true) == AIBasePlanMove.ResumeAct.None
                      && AIBasePlanMove.Resume(rb, 2 > rb.Bag0, true) == AIBasePlanMove.ResumeAct.Duplicate && AIBasePlanMove.Resume(new BasePlanMove { State = "doing", Phase = "walk" }, true, true) == AIBasePlanMove.ResumeAct.None
                      && AIBasePlanMove.Resume(new BasePlanMove { State = "carry", Phase = "restore" }, false, true) == AIBasePlanMove.ResumeAct.Restored,
            "BASEPLANMOVE review-D 확인1 · 2: a drop on the ground waited 60 s first, then told; a member with a spare one before the strike is no duplicate (the bag above Bag0 only); walking is no strike; put back already → restored");

        // ---- 확인5: a member gone — its move not struck given back (another may take it); one carried waits for it and holds nothing else
        var o = new BasePlanRecord();
        var ow = new BasePlanMove { Id = "m1", Item = "Furnace", Owner = "ai", State = "doing", Phase = "walk", Worker = "Claude" };
        var oc = new BasePlanMove { Id = "m2", Item = "Anvil", Owner = "ai", State = "carry", Phase = "place", Carrier = "Claude" };
        var on = new BasePlanMove { Id = "m3", Item = "WoodenWorkBench", Owner = "ai", State = "ok" };
        o.Moves.Add(ow); o.Moves.Add(oc); o.Moves.Add(on);
        Func<string, bool> joined = n => n != "Claude";
        var f1 = AIBasePlanMove.Tidy(o, Look("Gemini", 0, joined: joined), new Dictionary<string, float>());
        if (f1.act == AIBasePlanMove.TidyAct.Free) AIBasePlanMove.Unclaim(f1.m);
        var f2 = AIBasePlanMove.Tidy(o, Look("Gemini", 2, joined: joined), new Dictionary<string, float>());
        Program.Check(f1.act == AIBasePlanMove.TidyAct.Free && f1.m == ow && ow.State == "ok" && ow.Worker == "" && f2.act == AIBasePlanMove.TidyAct.Claim && oc.State == "carry",
            $"BASEPLANMOVE review-D 확인5: a member left — its move not struck given back ({ow.State}) and taken by another ({f2.act} {f2.m?.Id}); the one it carried waits for it (in its bag) without holding the base");

        // ---- 확인10: the test command keeps the asked-once rules
        var ir = Applied(null, Judged(Room()), Now);
        ir.AskedObjects.Add(new AskedObject { X = -6, Y = 5, Item = "CookingPot", Answer = "no", Unix = Now });
        var refused = AIBasePlanMove.Inject(ir, "CookingPot", -6, 5, 1, 1, null, null, Now, out string iw);
        ir.AskedObjects[ir.AskedObjects.Count - 1].Answer = "free";
        var freed = AIBasePlanMove.Inject(ir, "CookingPot", -6, 5, 1, 1, null, null, Now, out _);
        Program.Check(refused == null && iw.StartsWith("한 번 물었음") && freed != null && freed.State == "ok",
            $"BASEPLANMOVE review-D 확인10: '/ai baseplan move' on a host's object asked once with no yes is refused ({iw}); released → ok as a design would");

        // ---- the game's lines (꼭3 · 꼭2 · 확인5 · 6 · 7 · 10)
        string Src(string rel) => Regex.Replace(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n"), @"//[^\n]*", "");
        string plan = Src("AIBasePlan.Moves.cs"), cmds = Src("AIBody.Commands.cs"), place = Src("AIBasePlanPlace.cs"), run = Src("AIBaseTidyRun.cs");
        int stopAt = cmds.IndexOf("case \"stop\":", StringComparison.Ordinal);
        Program.Check(stopAt > 0 && cmds.IndexOf("AIBaseTidyRun.HostStop();", stopAt, StringComparison.Ordinal) > stopAt && cmds.IndexOf("AIBaseTidyRun.HostStop();", stopAt, StringComparison.Ordinal) < cmds.IndexOf("Stop(server, player, now, \"/ai stop\", hard: true);", stopAt, StringComparison.Ordinal)
                      && Src("AIBasePlan.cs").Contains("if (!on && !_used) { if (_brain != null && !OffRestoring()) Off(); return; }") && plan.Contains("foreach (var m in rec.Moves) if (AIBasePlanMove.PauseIfLong(rec, m, unix))")
                      && Src("AIBasePlan.cs").Contains("_clockAdd = 0;") && Src("AIBasePlan.Commands.cs").Contains("if (buf[0].objectID != ObjectID.None)") && plan.Contains("internal static bool SaveSettled")
                      && place.Contains("else if (AIBasePlan.MovingNow(item.ToString(), member))") && run.Contains("case AIBasePlanMove.TidyAct.Free:") && plan.Contains("가 들고 나감(돌아오면 이어 감)"),
            "BASEPLANMOVE review-D (game): '/ai stop' stops the member's move before the skill (not struck: let go; struck: put back); baseplan.off keeps the state while a struck object is put back; a pause cancelled in 30 min; the test clock back to 0 on leaving, ore only into an empty slot; no second placing of an item being carried; a gone member's move given back, the one it carries listed");
    }
}
