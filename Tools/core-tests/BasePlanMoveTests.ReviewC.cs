// BASEPLANMOVE review-C (2026-11-17, HEAD 결정 C꼭1 · C꼭3 · C꼭4 · C확인1 · 2 · 3 · 5 · 6 · 11): end to end — asked → yes → a new design →
// carried out; a yes for another tile → asked again once; asked → no → released → carried out; '옮기기 다시' → asked again; '옮기기 취소'
// takes the yes back. The game's Previous is the record itself (as AIBasePlan passes CopyOf(rec)), not a made-up one. A new design at
// another base point keeps a struck move to put it back; P7 once a batch of moves over a day of redesigns; a carried move's target kept
// for it only where the new design holds it; a paused move cancelled in 30 min and not carried; the closed '?' chest slot no free chest.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BasePlanMoveTests
{
    // a design judged on the room with the record before as the game gives it (Previous = the record)
    static BasePlanVerdict JudgedOn(BasePlanRecord prev) { var input = Room(); input.Previous = prev; return Judged(input); }
    static BasePlanMove FurnaceOf(BasePlanRecord r) => r.Moves.FindLast(m => m.Item == "Furnace");
    static string RunIt(BasePlanRecord r, BasePlanMove m, long unix)
    {
        string c = AIBasePlanMove.Claim(m, "Gemini", unix);
        if (c != "") return "claim: " + c;
        return AIBasePlanMove.Recheck(m, new MoveSight { EntSeen = true, ItemThere = m.Item, InnerKnown = true, Inner = 0, TargetMine = r.Slots.Exists(s => s.Id == m.To && (s.ForMove == "" || s.ForMove == m.Id)) }, unix);
    }

    static void ReviewC()
    {
        // ---- 꼭1 ① asked → yes → a new design (the same pair) → carried out
        var r1 = Applied(null, Judged(Room()), Now);
        var q = AIBasePlanAsk.Open(r1, "gemini", Now, true);
        AIBasePlanAsk.Apply(r1, q, AIBasePlanAsk.Classify("1번 돼", q, r1.Moves), Now + 10);
        var row = r1.AskedObjects.Find(o => o.Item == "Furnace");
        var vYes = JudgedOn(r1);
        var r2 = Applied(r1, vYes, Now + 1200);
        var f2 = FurnaceOf(r2);
        string run = f2 == null ? "no move" : RunIt(r2, f2, Now + 1300);
        Program.Check(row != null && row.Answer == "ok" && row.HasTarget && vYes.Moves.Exists(m => m.Item == "Furnace") && f2 != null && (f2.State == "doing") && run == "",
            $"BASEPLANMOVE review-C 꼭1 ①: asked → '1번 돼' (ok row with its target {row?.TX},{row?.TY}) → a new design (Previous = the record) keeps the pair → claimed and the recheck passes ({run}; {string.Join(" | ", vYes.Warnings.Where(w => w.StartsWith("moves")))})");
        // ② the yes was for another tile: the new move is asked again once (not moved without asking)
        var a1 = Applied(null, Judged(Room()), Now);
        var qa = AIBasePlanAsk.Open(a1, "gemini", Now, true);
        AIBasePlanAsk.Apply(a1, qa, AIBasePlanAsk.Classify("1번 돼", qa, a1.Moves), Now + 10);
        var ra = a1.AskedObjects.Find(o => o.Item == "Furnace"); ra.TX += 1;   // the yes was for the tile beside the new target
        a1.Slots.Find(s => s.Id == FurnaceOf(a1).To).X += 1;                   // and the old move's target is not the new one (no heir)
        var a2 = Applied(a1, JudgedOn(a1), Now + 1200);
        var fa = FurnaceOf(a2);
        Program.Check(fa != null && fa.State == "planned" && fa.Ask == "" && AIBasePlanMove.Claim(fa, "G", Now + 1300) != "" && a2.Moves.Exists(m => m.State == "planned" && m.Owner == "unknown" && m.Id == fa.Id),
            $"BASEPLANMOVE review-C 꼭1 ②: a yes for another tile does not move it to this one — planned, asked again once ({fa?.State})");
        // ③ asked → no → released ('화로 옮겨도 돼') → the next design moves it without asking
        var n1 = Applied(null, Judged(Room()), Now);
        var qn = AIBasePlanAsk.Open(n1, "gemini", Now, true);
        AIBasePlanAsk.Apply(n1, qn, AIBasePlanAsk.Classify("1번 안 돼", qn, n1.Moves), Now + 10);
        var blocked = JudgedOn(n1);
        var rel = AIBasePlanAsk.ReleaseOf("@Gemini 화로 옮겨도 돼", n1);
        int freed = rel == null ? 0 : AIBasePlanMove.Release(n1, rel.Item, Now + 20, rel.X, rel.Y);
        var n2 = Applied(n1, JudgedOn(n1), Now + 1200);
        var fn = FurnaceOf(n2);
        string runN = fn == null ? "no move" : RunIt(n2, fn, Now + 1300);
        Program.Check(!blocked.Moves.Exists(m => m.Item == "Furnace") && freed == 1 && n1.AskedObjects.Find(o => o.Item == "Furnace").Answer == "free" && fn != null && fn.Ask == "" && runN == "",
            $"BASEPLANMOVE review-C 꼭1 ③: asked → no (the next design may not pick it) → released → the next design moves it without asking: claimed, recheck passes ({runN})");
        // ④ '/ai base 옮기기 다시': the no row gone — asked again (planned)
        var d1 = Applied(null, Judged(Room()), Now);
        var qd = AIBasePlanAsk.Open(d1, "gemini", Now, true);
        AIBasePlanAsk.Apply(d1, qd, AIBasePlanAsk.Classify("다 그대로", qd, d1.Moves), Now + 10);
        int gone = AIBasePlanMove.Release(d1, null, Now + 20);
        var fd = FurnaceOf(Applied(d1, JudgedOn(d1), Now + 1200));
        Program.Check(gone == 2 && fd != null && fd.State == "planned", $"BASEPLANMOVE review-C 꼭1 ④: '옮기기 다시' — the no rows gone, the object asked again ({fd?.State})");
        // 확인6: '옮기기 취소' takes the yes back — the ok row turns no, the move ends, the next design may not pick it
        var c1 = Applied(null, Judged(Room()), Now);
        var qc = AIBasePlanAsk.Open(c1, "gemini", Now, true);
        AIBasePlanAsk.Apply(c1, qc, AIBasePlanAsk.Classify("1번 돼", qc, c1.Moves), Now + 10);
        var ended = AIBasePlanMove.Cancel(c1, Now + 20);
        var vc = JudgedOn(c1);
        Program.Check(c1.AskedObjects.Find(o => o.Item == "Furnace").Answer == "no" && FurnaceOf(c1).Ended && ended.Count >= 1 && !vc.Moves.Exists(m => m.Item == "Furnace"),
            "BASEPLANMOVE review-C 확인6: '옮기기 취소' takes the yes back (the ok row → no), the move ends, the next design does not move it");

        // ---- 꼭3: the base moved while an object is carried — the new point's design keeps the move to put it back on its tile
        var b1 = Applied(null, Judged(Room()), Now);
        var bw = b1.Moves.Find(m => m.Item == "WoodenWorkBench"); AIBasePlanMove.Claim(bw, "Gemini", Now); AIBasePlanMove.Picked(bw, "Gemini", Now);
        var bf = b1.Moves.Find(m => m.Item == "Furnace");
        AIBasePlanMove.BaseMoved(b1, Now + 5);
        var b2 = AIBasePlanFlow.Apply(b1, new JudgeJob { Kind = AIBasePlanFlow.BasePlan, BaseId = "base", X = 30, Y = 0, MapHash = "h" }, Judged(Room()), null, Now + 60, "", out _);
        var kept = b2.Moves.Find(m => m.Id == bw.Id);
        Program.Check(kept != null && kept.State == "carry" && kept.Phase == "restore" && kept.To == "" && !b2.Moves.Exists(m => m.Id == bf.Id) && AIBasePlanMove.MovedOrigin(b2, kept.EntX, kept.EntY, kept.Item) == (kept.Origin == "unknown")
                      && !b2.Moves.Exists(m => m.Id != bw.Id && m.Item == "WoodenWorkBench" && m.EntX == bw.EntX && m.EntY == bw.EntY && !m.Ended),
            $"BASEPLANMOVE review-C 꼭3: the base moved with an object carried — the new point's design keeps that move (restore, no target), nothing else of the old point; no second move of it");

        // ---- 꼭4: P7 once a batch — a day of 20 min redesigns after the moves ended starts P7 once
        var p = Applied(null, Judged(Room()), Now);
        foreach (var m in p.Moves) { m.State = "done"; m.Unix = Now + 10; }
        p.MovesLeft = 1;
        int p7 = 0; long t = Now + 20; var rec = p;
        for (int i = 0; i < 72; i++)
        {
            if (AIBasePlanMove.P7Due(rec)) { p7++; rec.P7 = true; }
            var v = Judged(Room()); v.Moves.Clear(); v.MovesLeft = 1;   // the P7 design (and every later one) moves nothing more
            rec = Applied(rec, v, t); t += 1200;
        }
        var pv = Judged(Room()); var pn = Applied(rec, pv, t); foreach (var m in pn.Moves) if (!m.Ended) { m.State = "done"; m.Unix = t + 50; } pn.MovesLeft = 1;
        Program.Check(p7 == 1 && AIBasePlanMove.P7Due(pn),
            $"BASEPLANMOVE review-C 꼭4: over a day of designs (72) P7 started {p7} time(s) for one batch — the moves that ended before a design are not counted again; a new batch ended may start one more");

        // ---- 확인5 · 11: a carried move's target kept for it (marked, an AI's too) where the new design holds it; a path over it → put back
        var k1 = Applied(null, Judged(Room()), Now);
        var kw = k1.Moves.Find(m => m.Item == "WoodenWorkBench"); AIBasePlanMove.Claim(kw, "Gemini", Now); AIBasePlanMove.Picked(kw, "Gemini", Now);
        var k2 = Applied(k1, Judged(Room()), Now + 100);
        var kt = k2.Slots.Find(s => s.Id == kw.To);
        var j1 = Applied(null, Judged(Room()), Now);
        var jw = j1.Moves.Find(m => m.Item == "WoodenWorkBench"); AIBasePlanMove.Claim(jw, "Gemini", Now); AIBasePlanMove.Picked(jw, "Gemini", Now);
        var jt = j1.Slots.Find(s => s.Id == jw.To);
        var vj = Judged(Room()); var pz = new BasePlanZone { Id = "path9", Kind = "path" }; pz.Rects.Add((jt.X, jt.Y, jt.X, jt.Y)); vj.Zones.Add(pz);
        var j2 = Applied(j1, vj, Now + 100);
        var o1 = Applied(null, Judged(Room()), Now);
        var ow = o1.Moves.Find(m => m.Item == "WoodenWorkBench"); ow.State = "ok_kept";
        var vo = Judged(Room()); vo.Moves.Clear(); vo.Zones.Add(new BasePlanZone { Id = "path9", Kind = "path", Rects = { (o1.Slots.Find(s => s.Id == ow.To).X, o1.Slots.Find(s => s.Id == ow.To).Y, o1.Slots.Find(s => s.Id == ow.To).X, o1.Slots.Find(s => s.Id == ow.To).Y) } });
        var o2 = Applied(o1, vo, Now + 100);
        Program.Check(kt != null && kt.ForMove == kw.Id && jw.Phase == "restore" && jw.To == "" && jw.State == "carry" && ow.State == "dropped" && ow.Fail.Contains("path"),
            $"BASEPLANMOVE review-C 확인5 · 11: a carried move keeps its target, marked for it (an AI's move too: {kt?.ForMove}); a path over the target → a carried one put back ({jw.Phase}), a kept yes not struck ended ({ow.State} {ow.Fail})");

        // ---- 확인3: a paused move does not come over unless the same pair comes again
        var s1 = Applied(null, Judged(Room()), Now);
        var sw = s1.Moves.Find(m => m.Item == "WoodenWorkBench"); sw.State = "paused"; sw.Unix = Now + 5;
        var sChest = s1.Moves.Find(m => m.Item == "WoodenChest"); sChest.State = "paused"; s1.Slots.Find(s => s.Id == sChest.To).X += 1;
        var s2 = Applied(s1, Judged(Room()), Now + 100);
        var sw2 = s2.Moves.FindLast(m => m.Item == "WoodenWorkBench"); var sc2 = s2.Moves.Find(m => m.Id == sChest.Id);
        Program.Check(sw2 != null && sw2.State == "paused" && sw2.Unix == Now + 5 && sc2 != null && sc2.State == "dropped",
            $"BASEPLANMOVE review-C 확인3: a paused move whose pair comes again stays paused (its 30 min from when it paused); one whose target changed ends ({sw2?.State}, {sc2?.State})");

        // ---- the file: an ok row with its target ([x,y,item,unix,"ok",tx,ty]) and a free row read back and written again byte for byte
        var fr = new BasePlanRecord { BaseId = "base" };
        fr.AskedObjects.Add(new AskedObject { X = 3, Y = 0, Item = "Furnace", Unix = Now, Answer = "ok", HasTarget = true, TX = -6, TY = 3 });
        fr.AskedObjects.Add(new AskedObject { X = 0, Y = 3, Item = "CookingPot", Unix = Now, Answer = "free" });
        var fs = new AIBasePlanSet(); fs.Put(fr); string ft = fs.Write();
        var fw = new List<string>();
        var fback = AIBasePlanSet.TryRead(ft, out var fset, fw) == AIBasePlanSet.ReadResult.Ok ? fset.Find("base") : null;
        var fbad = AIBasePlanSet.TryRead(ft.Replace("\"no\"", "\"no\"").Replace("[0,3,\"CookingPot\"," + Now + ",\"free\"]", "[0,3,\"CookingPot\"," + Now + ",\"no\",1,2]"), out var fset2, fw);
        Program.Check(ft.Contains("[3,0,\"Furnace\"," + Now + ",\"ok\",-6,3]") && fback != null && fback.AskedObjects[0].HasTarget && fback.AskedObjects[0].TX == -6 && fback.AskedObjects[1].Answer == "free" && !fback.AskedObjects[1].HasTarget
                      && fset.Write() == ft && fset2.Find("base").AskedObjects.Count == 1,
            "BASEPLANMOVE review-C 꼭1 (file): an ok row keeps its target tile ([x,y,item,unix,\"ok\",tx,ty]), a free row has none; read back byte for byte; a target on a row that is no yes is dropped alone");

        // 3판 4.3 F6: the closed '?' chest slots and the generic pairs are gone (their two checks with them)
    }
}
