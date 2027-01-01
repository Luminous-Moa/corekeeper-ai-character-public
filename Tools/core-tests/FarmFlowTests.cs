using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using Random = System.Random;

// farmflow C1 (2026-11-15, work/2026-11/2026-11-14-밭일구기멈춤/farmrange-design-34.md 6절·7절 C1, farmflow-c1-impl.md):
// FarmSkill.Tick's order is Core AIFarmFlow; these run that very Step on FakeFarmGame (the game's rules copied from the
// decompile on their own, FakeFarmGame.cs).
// - FF1-FF5 (the design's C1 row): 1.41 tiles away and arrived at once; a walk then the arrival; an arrival 1.6 away
//   skipped; a press without a result pressed again after the wait (P4); the per-tile state reset.
// - FF6, FF7, FF22 (farmfix 14e2 scenes on the flow): six presses without a change give up (FK7 on the real flow); a
//   RootPlant of a hoe harvest hit from the nearest side stand (an unripe crop on it), the next tile by the hoe (FK9); a
//   harmful 2x2 hoe press held back (FARM HOLD) and the tile skipped. FF6 / FF7 keep the design's C2 numbers' meaning;
//   FF22 is past the design's FF21.
// farmflow C2 (2026-11-15, farmflow-c1-review.md T1·T2·T4·S1, farmfix-14e2-review.md N1-N3): FF0 (the old Tick against
// the flow: the same text compared, review T1) and its copy are gone; the random scenes stay as properties (FF28).
// - FF8 (the design's C2 row, N14): an accepted arrival never moves the game's start off the formula's.
// - FF23: AIFarmFlow.Out, the act as the body's input / the run's end (C1's FarmSkill.Act); unknown or unset -> failed.
// - FF24-FF27: the flow's branches the fake never took before: the harvest limit, the seeder's area, TileStale (by this
//   run / stale), no stand.
// - FF29-FF31: N1 (planting's hold is not watering's, Want by every empty plot), N2 (held work is no 'done'), N3 (the hit
//   target's own crop gone is its harvest).
// farmflow C3 (2026-11-15, farmflow-c1-review.md D1·D2): FF39 every new plot candidate held for hoeing ends the goal; FF40
// held tiles' time words. The rotate's tests (FF9-FF11, FF33-FF38) are FarmRotateTests, run at the end of this group.
public static class FarmFlowTests
{
    static readonly float[] Fps = { 20f, 60f, 144f };

    static FakeFarmGame Game(string act, int k, float2 body, params int2[] tiles)
    {
        var g = new FakeFarmGame { Act = act, K = k, Body = body };
        g.Tiles.AddRange(tiles);
        return g;
    }
    static FarmAct RunFlow(FakeFarmGame g, float fps, float secs = 20f, Random jitter = null) => g.Run(new FlowView(g.Tiles.Count), fps, secs, jitter);
    static bool Has(List<string> l, string part) => l.Exists(s => s.Contains(part));

    public static void Run()
    {
        // FF1 (FA1 on the flow; base14e fill loop): the tile 1.41 away, the stand (1,0) 0.41 from the body: the navigator
        // arrives at once; no walk again (the arrival's threshold), no re-aim (it did not move): pressed 0.25 s after the
        // hand is selected, one walk, done after 1 press — at 20, 60 and 144 fps
        {
            bool ok = true; string info = "";
            foreach (float fps in Fps)
            {
                var g = Game("hoe", 1, new float2(1.41f, 0f), new int2(0, 0));
                var end = RunFlow(g, fps);
                float first = 1f / fps;   // the first frame selects the hand (its clock starts there)
                bool one = end.Kind == FarmActKind.Finish && end.Stop == FarmStop.AllTiles && end.End == FarmEnd.Done && g.PressTimes.Count == 1
                    && g.PressTimes[0] >= first + 0.25f - 1e-4f && g.PressTimes[0] <= first + 0.25f + 1f / fps + 1e-4f && g.Walks == 1
                    && Has(g.Log, "(0,0) done after 1 press(es)") && g.At(new int2(0, 0)).Top == FakeFarmGame.Top.Dug;
                ok &= one; info += $" {fps}fps press {g.PressTimes.ConvertAll(t => t.ToString("0.00")).ToArray().Length}x at {(g.PressTimes.Count > 0 ? g.PressTimes[0] : -1):0.00}s walks {g.Walks};";
            }
            Program.Check(ok, $"FF1. 1.41 tiles away, arrived at once: one walk, pressed 0.25 s after the hand, done after 1 press —{info}");
        }
        // FF2: a walk that moved, then the arrival: the aim is held again 0.25 s from the arrival (the hand already held by
        // the first tile), one walk for the tile
        {
            bool ok = true; string info = "";
            foreach (float fps in Fps)
            {
                var g = Game("hoe", 1, new float2(1f, 0f), new int2(0, 0), new int2(6, 0));
                var end = RunFlow(g, fps);
                bool two = end.Kind == FarmActKind.Finish && end.End == FarmEnd.Done && g.PressTimes.Count == 2 && g.Walks == 1 && g.ArriveTimes.Count == 1;
                float gap = two ? g.PressTimes[1] - g.ArriveTimes[0] : -1f;
                two &= gap >= 0.25f - 1e-4f && gap <= 0.25f + 1f / fps + 1e-4f && Has(g.Log, "(6,0) done after 1 press(es)");
                ok &= two; info += $" {fps}fps {gap:0.000}s;";
            }
            Program.Check(ok, $"FF2. a walk that moved, then the arrival: pressed 0.25 s after it (arrival -> press:{info}), one walk");
        }
        // FF3: the navigator stops 1.6 away (more than Reach + 0.3): the tile is skipped (not reached), the next is pressed
        {
            var g = Game("hoe", 1, new float2(4f, 0f), new int2(0, 0), new int2(2, 0));
            g.ArriveAt = new float2(1.6f, 0f);
            var end = RunFlow(g, 60f);
            bool ok = end.End == FarmEnd.Done && g.Fails.Contains("(0,0) NotReached") && g.At(new int2(0, 0)).Top == FakeFarmGame.Top.Ground
                && g.At(new int2(2, 0)).Top == FakeFarmGame.Top.Dug && g.PressTimes.Count == 1;
            Program.Check(ok, $"FF3. an arrival 1.6 away: (0,0) skipped as not reached, (2,0) pressed and dug (fails: {string.Join("; ", g.Fails)})");
        }
        // FF4 (P4): the first press is lost (its server ticks have no input): no result within Wait 0.7 s, the area did not
        // change, the press goes again at once (no new 0.25 s aim) and digs; the use is held only Press 0.12 s each time
        {
            bool ok = true; string info = "";
            foreach (float fps in Fps)
            {
                var g = Game("hoe", 1, new float2(1f, 0f), new int2(0, 0));
                g.Lost = n => n < 0.6f * 60f;
                var end = RunFlow(g, fps);
                bool r = end.End == FarmEnd.Done && g.PressTimes.Count == 2 && Has(g.Log, "(0,0) done after 2 press(es)");
                float gap = r ? g.PressTimes[1] - g.PressTimes[0] : -1f;
                r &= gap >= AIFarmFlow.Wait - 1e-4f && gap <= AIFarmFlow.Wait + 1f / fps + 1e-4f;
                foreach (float h in g.HeldTimes) if (!(h - g.PressTimes[0] < AIFarmFlow.Press || h >= g.PressTimes[1] && h - g.PressTimes[1] < AIFarmFlow.Press)) r = false;
                ok &= r; info += $" {fps}fps {gap:0.000}s;";
            }
            Program.Check(ok, $"FF4. P4: a press without a result is pressed again when the wait ends (gap{info}), done after 2 presses; the use held < 0.12 s each");
        }
        // FF5: the per-tile state when the flow moves on: presses 0, no press out, the tile clock now, the tile's hit mode
        // and the arrival (Reached) cleared — a hit RootPlant tile, then a ripe crop by the hoe (secondary, not a swing)
        {
            var g = Game("harvest", 1, new float2(0f, 3f), new int2(0, 0), new int2(1, 2));
            g.Crop(new int2(0, 0), true, root: true, hp: 1);
            g.Crop(new int2(1, 2), true);
            var end = RunFlow(g, 60f);
            bool reset = g.NewTiles.Count == 2;
            foreach (var n in g.NewTiles) reset &= n.presses == 0 && n.pressAt < 0f && n.clockNow && !n.tileHit && !n.reached;
            bool ok = reset && end.End == FarmEnd.Done && Has(g.GameEvents, "swing at (0,0) hit (0,0)") && Has(g.GameEvents, "hoe (1,2) k1 Harvest")
                && g.At(new int2(0, 0)).Crop == 0 && g.At(new int2(1, 2)).Crop == 0;
            Program.Check(ok, $"FF5. the next tile starts clean (presses 0, no press out, clock now, hit mode and arrival cleared, {g.NewTiles.Count} resets): the RootPlant swung at, the next crop by the hoe");
        }
        // FF6 (farmfix A P1 on the flow = FK7): a hit that changes nothing (damage 0) gives the tile up after NoChangeCap
        // presses, about 4.5 s; hits that hurt (damage 1, health 3) go on and harvest after 3
        {
            var g = Game("harvest", 1, new float2(0f, 1f), new int2(0, 0)); g.SelectionAttack = true; g.SwingDamage = 0;
            g.Crop(new int2(0, 0), true, hp: 3);
            var end = RunFlow(g, 60f);
            var h = Game("harvest", 1, new float2(0f, 1f), new int2(0, 0)); h.SelectionAttack = true;
            h.Crop(new int2(0, 0), true, hp: 3);
            var end2 = RunFlow(h, 60f);
            float gaveAt = g.NewTiles.Count > 0 ? g.Now : -1f;
            bool ok = end.End == FarmEnd.Failed && g.PressTimes.Count == AIFarmApproach.NoChangeCap && gaveAt > 4.0f && gaveAt < 4.7f
                && Has(g.Log, $"given up after {AIFarmApproach.NoChangeCap} press(es): {AIFarmApproach.NoChangeCap} in a row changed nothing (hit)") && g.Fails.Contains("(0,0) gave up")
                && end2.End == FarmEnd.Done && h.PressTimes.Count == 3 && Has(h.Log, "(0,0) done after 3 press(es)");
            Program.Check(ok, $"FF6. no change: {g.PressTimes.Count} swings, given up at {gaveAt:0.00}s; hits that hurt: harvested after {h.PressTimes.Count}");
        }
        // FF7 (farmfix B on the flow = FK9): a 2x2 CopperHoe harvest, the target a ripe RootPlant (health 3) with unripe
        // plants right and up, the next target a ripe crop left of it. The hoe on the RootPlant would DIG_UP (the game rule:
        // L8). The flow walks toward the nearest side stand (0,1) and stops once the target is in reach, on the unripe plant
        // there; it swings from it (the swing still takes the
        // target), harvests it in 3 swings, then harvests the next by the hoe; the unripe plants stay
        {
            var g = Game("harvest", 2, new float2(0.4f, 2.6f), new int2(0, 0), new int2(-1, 0));
            g.Crop(new int2(0, 0), true, root: true, hp: 3);
            g.Crop(new int2(1, 0), false); g.Crop(new int2(0, 1), false);
            g.Crop(new int2(-1, 0), true);
            // farmflow C2 (review T4): the game's start for that press, from where a tool walk would stand ((0,1), the
            // nearest neighbour), by the fake game's own rule (not the mod's AIFarmRange.Start)
            var wouldBe = g.GameHoeAction(FakeFarmGame.GameStart(new float2(0f, 1f), new float2(0f, 0f), 2), 2);
            var end = RunFlow(g, 60f);
            bool ok = wouldBe == FakeFarmGame.HoeAction.DigUp && end.End == FarmEnd.Done && Has(g.Log, "is no hoe target: hit to harvest with slot 1")
                && Has(g.Log, "LEAK-CHECK walk to (0,1)") && Has(g.Log, "(0,0) done after 3 press(es)") && Has(g.Log, "(-1,0) done after 1 press(es)")
                && g.SwingsOnCrop > 0 && g.HitOtherCrop == 0 && g.HitHarm == 0 && g.UnripeDestroyedByTool == 0
                && g.At(new int2(1, 0)).Crop != 0 && g.At(new int2(0, 1)).Crop != 0 && g.At(new int2(0, 0)).Crop == 0 && g.At(new int2(-1, 0)).Crop == 0;
            Program.Check(ok, $"FF7. RootPlant: the hoe's press would be {wouldBe}; hit from the side stand (0,1) on an unripe plant in 3 swings, the next crop by the hoe, unripe neighbours kept");
        }
        // FF22 (farmfix B on the flow): a 2x2 hoe at (0,0) whose area holds an unripe plant (1,1): held back (FARM HOLD),
        // the tile skipped, the next tile (4,0) hoed; the game would have destroyed the plant (DIG_UP)
        {
            var g = Game("hoe", 2, new float2(-1f, 0f), new int2(0, 0), new int2(4, 0));
            g.Crop(new int2(1, 1), false);
            var wouldBe = g.GameHoeAction(g.GameStart(new float2(0f, 0f), 2), 2);   // review T4: the game's start from the body (no walk here)
            var end = RunFlow(g, 60f);
            bool ok = wouldBe == FakeFarmGame.HoeAction.DigUp && end.End == FarmEnd.Done && Has(g.Log, "FARM HOLD: hoe at (0,0) [1/2] R (0,0) k2: would harm 덜 자란 작물 사라짐 [(1,1)] — not pressed, tile skipped")
                && !Has(g.GameEvents, "hoe (0,0)") && Has(g.GameEvents, "hoe (4,0) k2 Hoe") && g.At(new int2(1, 1)).Crop != 0 && g.At(new int2(0, 0)).Top == FakeFarmGame.Top.Ground
                && g.Done == 4 && g.PressTimes.Count == 1;
            Program.Check(ok, $"FF22. FARM HOLD: the harmful press (the game: {wouldBe}) not pressed, the tile skipped, the next hoed 2x2 ({g.Done} tiles counted)");
        }
        // FF-src: FarmSkill.Tick is the flow's Step and the old order is gone from it (the order is in AIFarmFlow.cs)
        {
            string f = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.Skills.cs"), fl = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIFarmFlow.cs");
            string src = File.Exists(f) ? File.ReadAllText(f) : "", flow = File.Exists(fl) ? File.ReadAllText(fl) : "";
            int tick = src.IndexOf("public override BodyInput Tick(", src.IndexOf("public partial class FarmSkill", StringComparison.Ordinal), StringComparison.Ordinal);
            string body = tick < 0 ? "" : src.Substring(tick, Math.Max(0, src.IndexOf("private World _w;", tick, StringComparison.Ordinal) - tick));
            bool ok = body.Contains("return Act(server, player, _flow.Step(this, now));") && !body.Contains("_approach") && !body.Contains("NextTile")
                && src.Contains("public partial class FarmSkill : AISkill, ILifeResult, IFarmGame") && !src.Contains("private BodyInput NextTile(")
                && flow.Contains("if (_approach.GiveUp(changed)) { g.GaveUp(); return Next(g, now); }")
                && (flow.Contains("if (g.HoldBack()) return Next(g, now);\n        Presses++;") || flow.Contains("if (g.HoldBack()) return Next(g, now);\r\n        Presses++;"))
                // farmflow C2 (review T1·S1): FarmSkill.Act converts through AIFarmFlow.Out (FF23) and logs an unknown act
                && src.Contains("var o = AIFarmFlow.Out(a, _slot, _me.xz, _i < _tiles.Count ? T : default, Attacking, _selection != null ? _selection.Requested : 0, _badStop);")
                && src.Contains("if (o.Unknown) AIPlayerSpikeMod.Log(") && src.Contains("return Finish(o.Done ? SkillStatus.Done : SkillStatus.Failed, o.Summarize ? Summary(server, player, o.Why) : o.Why);")
                && !src.Contains("private BodyInput Aimed(");
            Program.Check(ok, "FF-src. AIFarm.cs: FarmSkill.Tick reads the body and hands the tick to AIFarmFlow.Step (no walk / press order left in it); Act goes through AIFarmFlow.Out");
        }
        FF8(); FF23(); FF24(); FF25(); FF26(); FF51(); FF52(); FF53(); FF54(); FF55(); FF56(); FF27(); FF28(); FF29(); FF30(); FF31(); FF32(); FF39(); FF57(); FF40();
        FarmRotateTests.Run();   // farmflow C3: the fake game's equipment, the sender model, the rotate (FF33-)
        FarmSizeTests.Run();     // farmflow C4: the size of each press (FF12-FF16, FF42, FF43)
    }

    // FF8 (the design's C2 row; N14, PlacementHandler 217-220): where a tool's arrival is accepted (cmax <= Reach + Slack
    // 1.5 from the aimed tile centre), the game's start (the fake's clamp and rounding) is the formula's start
    // (AIFarmRange.Start) for k 1 and 2 — the 1x1 press 1.41 away presses that tile; beyond 1.75 it may not
    static void FF8()
    {
        int checkedPts = 0, differ = 0, outside = 0;
        foreach (int k in new[] { 1, 2 })
            for (float x = -2.2f; x <= 2.2001f; x += 0.05f) for (float y = -2.2f; y <= 2.2001f; y += 0.05f)
            {
                var body = new float2(x, y); var t = new int2(0, 0);
                bool same = FakeFarmGame.GameStart(body, (float2)t, k).Equals(AIFarmRange.Start((float2)t, k));
                if (math.cmax(math.abs(body)) <= AIFarmApproach.Reach + AIFarmApproach.Slack) { checkedPts++; if (!same) differ++; }
                else if (!same) outside++;
            }
        var g = Game("hoe", 1, new float2(1.41f, 1.0f), new int2(0, 0));
        var end = RunFlow(g, 60f);
        bool run = end.End == FarmEnd.Done && Has(g.GameEvents, "hoe (0,0) k1 Hoe") && g.At(new int2(0, 0)).Top == FakeFarmGame.Top.Dug && g.At(new int2(1, 1)).Top == FakeFarmGame.Top.Ground;
        Program.Check(differ == 0 && checkedPts > 1000 && outside > 0 && run,
            $"FF8. N14: the game's start = the formula's at all {checkedPts} accepted body points (k 1, 2; {outside} farther points differ); a 1x1 press from (1.41,1.00) digs (0,0)");
    }

    // FF23 (review T1·S1): AIFarmFlow.Out — each act as C1's FarmSkill.Act made it (the BodyInput fields; the finish's
    // status and words); the default act, an unknown kind and a finish without its reason fail (never a silent 'done')
    static void FF23()
    {
        var me = new float2(1f, 0f); var t = new int2(0, 0); var left = new float2(-1f, 0f);
        bool Same(FarmInput a, FarmInput b) => a.move.Equals(b.move) && a.face.Equals(b.face) && a.point.Equals(b.point) && a.primary == b.primary && a.secondary == b.secondary
            && a.aim == b.aim && a.hasPoint == b.hasPoint && a.slot == b.slot;
        var walk = AIFarmFlow.Out(FarmAct.Walk(new FarmWalkInput { Move = new float2(0.6f, 0.8f) }), 3, me, t, false, 0, null);
        var sel = AIFarmFlow.Out(FarmAct.Select(), 3, me, t, false, 0, null);
        var aimTool = AIFarmFlow.Out(FarmAct.Aimed(true), 3, me, t, false, 0, null);
        var aimHit = AIFarmFlow.Out(FarmAct.Aimed(true), 1, me, t, true, 0, null);
        var hold = AIFarmFlow.Out(FarmAct.Aimed(false), 3, me, t, false, 0, null);
        var rel = AIFarmFlow.Out(FarmAct.Release(), 3, me, t, false, 0, null);
        var onTile = AIFarmFlow.Out(FarmAct.Select(), 3, (float2)t, t, false, 0, null);
        bool inputs = !walk.Finish && Same(walk.Input, new FarmInput { move = new float2(0.6f, 0.8f), slot = -1 })
            && Same(sel.Input, new FarmInput { slot = 3, face = left })
            && Same(aimTool.Input, new FarmInput { slot = 3, face = left, aim = true, hasPoint = true, point = (float2)t, secondary = true })
            && Same(aimHit.Input, new FarmInput { slot = 1, face = left, aim = true, primary = true })
            && Same(hold.Input, new FarmInput { slot = 3, face = left, aim = true, hasPoint = true, point = (float2)t })
            && Same(rel.Input, new FarmInput { slot = 3 }) && onTile.Input.face.Equals(float2.zero);
        var all = AIFarmFlow.Out(FarmAct.Finish(FarmEnd.Done, FarmStop.AllTiles), 3, me, t, false, 0, null);
        var none = AIFarmFlow.Out(FarmAct.Finish(FarmEnd.Failed, FarmStop.AllTiles), 3, me, t, false, 0, null);
        var req = AIFarmFlow.Out(FarmAct.Finish(FarmEnd.Done, FarmStop.Requested), 3, me, t, false, 4, null);
        var bad = AIFarmFlow.Out(FarmAct.Finish(FarmEnd.Failed, FarmStop.BadStop), 3, me, t, false, 0, "범위 누름이 밭·바닥을 상하게 함(평평하게) — 멈춤");
        var raw = AIFarmFlow.Out(FarmAct.Finish(FarmEnd.Failed, FarmStop.Hand, "손에 들 칸이 없음", false), 3, me, t, false, 0, null);
        var lim = AIFarmFlow.Out(FarmAct.Finish(FarmEnd.Failed, FarmStop.Limit, "상한"), 3, me, t, false, 0, null);
        bool ends = all.Finish && all.Done && all.Why == "" && all.Summarize && !all.Unknown && none.Finish && !none.Done
            && req.Done && req.Why == "요청 4칸에 닿음(범위 누름 포함)" && req.Summarize && !bad.Done && bad.Why == "범위 누름이 밭·바닥을 상하게 함(평평하게) — 멈춤"
            && !raw.Done && !raw.Summarize && raw.Why == "손에 들 칸이 없음" && lim.Summarize && lim.Why == "상한";
        var dflt = AIFarmFlow.Out(default(FarmAct), 3, me, t, false, 0, null);
        var odd = AIFarmFlow.Out(new FarmAct { Kind = (FarmActKind)99, End = FarmEnd.Done }, 3, me, t, false, 0, null);
        var unset = AIFarmFlow.Out(new FarmAct { Kind = FarmActKind.Finish, End = FarmEnd.Done }, 3, me, t, false, 0, null);
        var dEnd = default(FarmAct).End;
        bool safe = dflt.Finish && !dflt.Done && dflt.Unknown && odd.Finish && !odd.Done && odd.Unknown && odd.Stop == FarmStop.Unknown
            && unset.Finish && !unset.Done && unset.Unknown && dEnd == FarmEnd.Failed && default(FarmAct).Stop == FarmStop.None && !string.IsNullOrEmpty(odd.Why);
        Program.Check(inputs && ends && safe, $"FF23. Out: walk / select / aim (tool: secondary at the tile, hit: primary) / release as C1's BodyInput; the ends' words; default, unknown kind ({odd.Why}) and unset stop fail");
    }

    // FF24 (review T2): the harvest limit reached after the first tile: the run ends failed with the limit's words
    // (observed once), the next ripe crop is left
    static void FF24()
    {
        var g = Game("harvest", 1, new float2(1f, 0f), new int2(0, 0), new int2(2, 0));
        g.Crop(new int2(0, 0), true); g.Crop(new int2(2, 0), true);
        g.Limit = w => w.Done >= 1 ? "명시한 최대 1개에 닿음" : null;
        var end = RunFlow(g, 60f);
        bool ok = end.Kind == FarmActKind.Finish && end.Stop == FarmStop.Limit && end.End == FarmEnd.Failed && end.Why == "명시한 최대 1개에 닿음"
            && g.At(new int2(0, 0)).Crop == 0 && g.At(new int2(2, 0)).Crop != 0 && Has(g.Log, "OBSERVE explicit-max");
        Program.Check(ok, $"FF24. harvest limit: ended {end.Stop}/{end.End} after the first crop, the second left");
    }

    // FF25 (review T2): a 2x2 seeder over three empty dug targets: one press plants the area, the other two targets are
    // "planted by the seeder's area" (counted once: 4 tiles)
    static void FF25()
    {
        var g = Game("plant", 2, new float2(-1f, 0f), new int2(0, 0), new int2(1, 0), new int2(1, 1));
        g.Seeder = true;
        foreach (var p in new[] { new int2(0, 0), new int2(1, 0), new int2(0, 1), new int2(1, 1) }) g.At(p).Top = FakeFarmGame.Top.Dug;
        var end = RunFlow(g, 60f);
        int planted = g.Log.FindAll(s => s.Contains("planted by the seeder's area")).Count;
        bool ok = end.End == FarmEnd.Done && g.PressTimes.Count == 1 && planted == 2 && g.Done == 4 && Has(g.GameEvents, "seed (0,0) k2");
        Program.Check(ok, $"FF25. seeder: 1 press, {planted} targets planted by its area, {g.Done} tiles counted");
    }

    // FF26 (review T2; 밭 공용 2026-11-28): TileStale — the second target dug by the first press's 2x2 is this run's work (done by
    // the tool's area); the third changed before its turn without harm: skipped, the run ends with all its tiles (done, some work)
    static void FF26()
    {
        var g = Game("hoe", 2, new float2(-1f, 0f), new int2(0, 0), new int2(1, 1), new int2(5, 5));
        g.StaleAt = i => i == 2 ? "(5,5) changed before its turn" : null;
        var end = RunFlow(g, 60f);
        bool ok = end.Stop == FarmStop.AllTiles && end.End == FarmEnd.Done && Has(g.Log, "(5,5) changed without harm") && Has(g.Log, "(1,1) done by the tool's area")
            && g.PressTimes.Count == 1 && g.At(new int2(5, 5)).Top == FakeFarmGame.Top.Ground && Has(g.Trace, "TileStale  True");
        Program.Check(ok, $"FF26. TileStale: (1,1) by this run's area, (5,5) changed -> skipped, ended {end.Stop}/{end.End}");
    }

    // FF51 (밭 공용 2026-11-28): a chosen tile out of view (its state not known) ends the run with TileStale's words
    static void FF51()
    {
        var g = Game("hoe", 1, new float2(-1f, 0f), new int2(0, 0), new int2(5, 5));
        g.StaleAt = i => i == 1 ? AIFarm_StaleUnseen : null; g.StaleUnseenAt = i => true;
        var end = RunFlow(g, 60f);
        Program.Check(end.Stop == FarmStop.Stale && end.End == FarmEnd.Done && end.Why == AIFarm_StaleUnseen && g.At(new int2(5, 5)).Top == FakeFarmGame.Top.Ground,
            $"FF51. a chosen tile out of view ends the run (ended {end.Stop}/{end.End})");
    }
    const string AIFarm_StaleUnseen = "선택한 작업 칸이 화면 밖으로 바뀜";

    // FF52 (밭 공용 2026-11-28): every chosen tile already done by someone else (dug by another member): skipped, the run ends
    // with nothing to do (done, 0 work, "다른 쪽이 이미 함"), not failed
    static void FF52()
    {
        var g = Game("hoe", 1, new float2(-1f, 0f), new int2(0, 0), new int2(3, 0));
        g.At(new int2(0, 0)).Top = FakeFarmGame.Top.Dug; g.At(new int2(3, 0)).Top = FakeFarmGame.Top.Dug;
        g.StaleAt = i => "dug before its turn";
        var end = RunFlow(g, 60f);
        Program.Check(end.Stop == FarmStop.AllTiles && end.End == FarmEnd.Done && end.Why == AIFarmFlow.OtherDid && g.PressTimes.Count == 0 && Has(g.Log, AIFarmFlow.OtherDid),
            $"FF52. all chosen tiles done by someone else: ended {end.Stop}/{end.End} ({end.Why}), no press");
    }

    // FF53: one chosen tile done by someone else before its turn, the other already needing nothing: the run ends with nothing to do
    // (done, 0 work, "다른 쪽이 이미 함"), not failed
    static void FF53()
    {
        var g = Game("hoe", 1, new float2(-1f, 0f), new int2(0, 0), new int2(3, 0));
        g.At(new int2(0, 0)).Top = FakeFarmGame.Top.Dug; g.At(new int2(3, 0)).Top = FakeFarmGame.Top.Dug;
        g.StaleAt = i => i == 0 ? "dug before its turn" : null;
        var end = RunFlow(g, 60f);
        Program.Check(end.Stop == FarmStop.AllTiles && end.End == FarmEnd.Done && end.Why == AIFarmFlow.OtherDid && g.PressTimes.Count == 0,
            $"FF53. one tile done by someone else, the other needing nothing: ended {end.Stop}/{end.End} ({end.Why}), no press");
    }

    // FF54: in reach while holding a door -> FarmAct.Walk keeps Move/Face/UsePress/Nudge through Out -> re-checks Off(true) after door closes
    static void FF54()
    {
        var wiIn = new FarmWalkInput { Move = new float2(0.5f, 0f), Face = new float2(0f, 1f), UsePress = 7, Nudge = 1 };
        var walkOut = AIFarmFlow.Out(FarmAct.Walk(wiIn), 3, new float2(1f, 0f), new int2(0, 0), false, 0, null);
        bool outOk = !walkOut.Finish && walkOut.Input.move.Equals(wiIn.Move) && walkOut.Input.face.Equals(wiIn.Face)
            && walkOut.Input.usePress == 7 && walkOut.Input.nudge == 1 && walkOut.Input.slot == -1;
        string farmSrc = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.Skills.cs"));
        bool actCopies = farmSrc.Contains("usePress = o.Input.usePress") && farmSrc.Contains("nudge = o.Input.nudge") && farmSrc.Contains("face = o.Input.face");

        // Subcase 1: enters walk, moves into reach while holding door, emits Walk(Face/UsePress/Nudge), then arrives inside reach
        var g1 = Game("hoe", 1, new float2(1.4f, 0f), new int2(0, 0));
        g1.DoorHoldFrames = 2; g1.DoorFace = new float2(0f, 1f); g1.DoorUsePress = 7; g1.DoorNudge = 1; g1.DoorPostBody = new float2(0.9f, 0f);
        var f1 = new FlowView(g1.Tiles.Count); g1.View = f1; f1.Start(0f);
        g1.Now = 0f; var a1 = f1.Step(g1, 0f);   // StartWalk + 1st door hold frame
        g1.Body = new float2(0.9f, 0f); // now within reach, still holding door
        g1.Now = 0.1f; var a2 = f1.Step(g1, 0.1f); // 2nd door hold frame while needWalk==false, NavOn==true
        g1.Now = 0.2f; var a3 = f1.Step(g1, 0.2f); // door released -> WalkTick(arriveNow:true) -> Arrived -> Off(true) re-check -> Select
        bool sub1 = a1.Kind == FarmActKind.Walk && a2.Kind == FarmActKind.Walk
            && a2.Face.Equals(new float2(0f, 1f)) && a2.UsePress == 7 && a2.Nudge == 1
            && f1.NavOn == false && a3.Kind == FarmActKind.Select && Has(g1.Trace, "Off True 0.90,0.00");

        // Subcase 2: after door closes body ended outside reach (2.0,0) -> Off(true) re-check skips tile (NotReached)
        var g2 = Game("hoe", 1, new float2(1.4f, 0f), new int2(0, 0), new int2(3, 0));
        g2.DoorHoldFrames = 1; g2.DoorFace = new float2(1f, 0f); g2.DoorUsePress = 9; g2.DoorPostBody = new float2(2.0f, 0f);
        g2.ArriveAt = new float2(2.0f, 0f); g2.ArriveFrames = 0;
        var f2 = new FlowView(g2.Tiles.Count); g2.View = f2; f2.Start(0f);
        g2.Now = 0f; var b1 = f2.Step(g2, 0f);   // door hold frame sets DoorPostBody=(2.0,0)
        g2.Now = 0.1f; var b2 = f2.Step(g2, 0.1f); // arrives at (2.0,0) -> Off(true) -> NotReached -> advances to (3,0)
        bool sub2 = b1.Kind == FarmActKind.Walk && b1.UsePress == 9 && g2.Fails.Contains("(0,0) NotReached") && b2.Kind != FarmActKind.Aim;

        Program.Check(outOk && actCopies && sub1 && sub2,
            $"FF54. door hold in reach: Out/Act copy Face/UsePress/Nudge ({outOk}/{actCopies}); held while NavOn and re-checked via Off(true) ({sub1}/{sub2})");
    }

    // FF55: tile completed or changed mid-walk -> Next stops walk cleanly and clears NavOn
    static void FF55()
    {
        var g = Game("hoe", 1, new float2(5f, 0f), new int2(0, 0), new int2(3, 0));
        var flow = new FlowView(g.Tiles.Count); g.View = flow; flow.Start(0f);
        g.Now = 0f; var s1 = flow.Step(g, 0f);
        bool walkingBefore = s1.Kind == FarmActKind.Walk && flow.NavOn;
        g.At(new int2(0, 0)).Top = FakeFarmGame.Top.Dug; // completed mid-walk
        g.Now = 0.1f; var s2 = flow.Step(g, 0.1f);
        bool stopped = !flow.NavOn && Has(g.Trace, "StopWalk") && flow.Index == 1 && s2.Kind != FarmActKind.Finish;
        Program.Check(walkingBefore && stopped,
            $"FF55. mid-walk tile completed/changed: Next calls StopWalk and clears NavOn ({walkingBefore}/{stopped})");
    }

    // FF56 (N4): hit harvest with Reached=true inside the 0.1 slack band (NeedWalk==false, Arrive==false) while NavOn==true
    // arrives without NotReached skip and proceeds to Select/Aim.
    static void FF56()
    {
        var g = Game("harvest", 1, new float2(1.0f, 0f), new int2(0, 0), new int2(3, 0));
        g.SelectionAttack = true;
        g.Crop(new int2(0, 0), true);
        g.Crop(new int2(3, 0), true);
        var f = new FlowView(g.Tiles.Count); g.View = f; f.Start(0f);
        // Step 1: arrive cleanly first so _approach.Reached becomes true (via walk from 2.0 to 1.0).
        g.Body = new float2(2.0f, 0f);
        g.ArriveAt = new float2(1.0f, 0f); g.ArriveFrames = 1;
        g.Now = 0f; var s1 = f.Step(g, 0f); // StartWalk + Moving
        g.Now = 0.1f; var s2 = f.Step(g, 0.1f); // Arrived at (1.0, 0) -> Reached=true -> Select
        // Step 2: simulate pushed out then walking back with door hold, ending in hit slack band (0.9, 0.55):
        // InHit((0.9, 0.55), reached: true) == true (NeedWalk==false), while InHit((0.9, 0.55), reached: false) == false (Arrive==false).
        g.Body = new float2(2.0f, 0.55f);
        g.DoorHoldFrames = 1; g.DoorFace = new float2(0f, 1f); g.DoorUsePress = 5; g.DoorPostBody = new float2(0.9f, 0.55f);
        g.Now = 0.2f; var s3 = f.Step(g, 0.2f); // starts walk + door hold moves body to (0.9, 0.55)
        g.Now = 0.3f; var s4 = f.Step(g, 0.3f); // needWalk==false, NavOn==true -> Arrived -> Arrive==false but !needWalk -> keeps swinging!
        bool slackBand = AIFarmApproach.InHit(new float2(0.9f, 0.55f), true) && !AIFarmApproach.InHit(new float2(0.9f, 0.55f), false);
        bool ok = slackBand && s1.Kind == FarmActKind.Walk && s2.Kind == FarmActKind.Select && s3.Kind == FarmActKind.Walk
            && !f.NavOn && f.Index == 0 && !g.Fails.Contains("(0,0) NotReached")
            && (s4.Kind == FarmActKind.Select || s4.Kind == FarmActKind.Aim);
        Program.Check(ok, $"FF56. hit harvest Reached=true in 0.1 slack band with NavOn=true arrives and swings without NotReached skip (s4={s4.Kind} idx={f.Index} fails=[{string.Join(",", g.Fails)}])");
    }

    // FF27 (review T2): no stand around the tile (every neighbour blocked): skipped as no stand, the next tile pressed
    static void FF27()
    {
        var g = Game("hoe", 1, new float2(4f, 0f), new int2(0, 0), new int2(6, 0));
        for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) if (x != 0 || y != 0) g.Blocked.Add(new int2(x, y));
        var end = RunFlow(g, 60f);
        bool ok = end.End == FarmEnd.Done && g.Fails.Contains("(0,0) NoStand") && g.At(new int2(0, 0)).Top == FakeFarmGame.Top.Ground && g.At(new int2(6, 0)).Top == FakeFarmGame.Top.Dug;
        Program.Check(ok, $"FF27. no stand: (0,0) skipped (fails: {string.Join("; ", g.Fails)}), (6,0) dug");
    }

    // FF28 (C1's FF0 properties, review T1: no old copy any more): random scenes on the flow — no tool press harmed
    // (unripe / flatten / floor), no swing took the crop under the body, every run ended; the branches the scenes took
    static void FF28()
    {
        int scenes = 500, presses = 0, gaveUp = 0, holds = 0, hits = 0, noStand = 0, navFail = 0, notReached = 0, unended = 0, seeded = 0, byArea = 0;
        int toolHarm = 0, standOnCrop = 0, underBody = 0, hitHarm = 0, risky = 0;
        var stops = new Dictionary<FarmStop, int>();
        for (int seed = 1; seed <= scenes; seed++)
        {
            var b = RandomScene(seed, out bool riskyScene, out float fps, out bool jit);
            var endB = b.Run(new FlowView(b.Tiles.Count), fps, 40f, jit ? new Random(seed * 7 + 1) : null);
            if (b.PressTimes.Count > 0) presses++;
            if (b.Fails.Exists(s => s.EndsWith("gave up"))) gaveUp++;
            if (Has(b.Log, "FARM HOLD")) holds++;
            if (Has(b.Log, "is no hoe target") || b.SelectionAttack && b.PressTimes.Count > 0) hits++;
            if (b.Fails.Exists(s => s.EndsWith("NoStand"))) noStand++;
            if (b.Fails.Exists(s => s.EndsWith("NavFailed"))) navFail++;
            if (b.Fails.Exists(s => s.EndsWith("NotReached"))) notReached++;
            if (Has(b.Log, "planted by the seeder's area")) seeded++;
            if (Has(b.Log, "done by the tool's area")) byArea++;
            if (endB.Kind != FarmActKind.Finish) unended++;
            else { stops.TryGetValue(endB.Stop, out int n); stops[endB.Stop] = n + 1; }
            if (riskyScene) { risky++; continue; }
            toolHarm += b.UnripeDestroyedByTool + b.Flattened + b.FloorDugUp;
            standOnCrop += b.SwingsOnCrop; underBody += b.HitOtherCrop;
            hitHarm += b.HitHarm;
        }
        string stopText = string.Join(" ", new List<FarmStop>(stops.Keys).ConvertAll(k => $"{k} {stops[k]}"));
        Console.WriteLine($"  FF28 info: {scenes} scenes — pressed {presses}, gave up {gaveUp}, FARM HOLD {holds}, hit {hits}, seeder area {seeded}, done by area {byArea}, walk fails no stand {noStand} / nav {navFail} / not reached {notReached}; ends: {stopText}; unended {unended}; risky (another harvests) {risky}; swings stood on a crop {standOnCrop}; hit harms {hitHarm} (the swing box is an assumption)");
        bool covered = presses > 100 && gaveUp > 0 && holds > 0 && hits > 0 && noStand > 0 && navFail + notReached > 0 && seeded > 0
            && stops.ContainsKey(FarmStop.Limit) && stops.ContainsKey(FarmStop.Stale) && stops.ContainsKey(FarmStop.AllTiles);
        Program.Check(toolHarm == 0 && underBody == 0 && hitHarm == 0 && unended == 0 && covered,
            $"FF28. random scenes on the flow: no tool press harmed (unripe / flatten / floor {toolHarm}), no swing took another crop than the aimed one ({underBody}) nor harmed an unripe one ({hitHarm}), every run ended within 40 s ({unended} not); the limit, stale, seeder and no-stand branches taken");
    }

    // a field as AIFarm sees it (farmflow C2-1, review C2-2): Snap.Take's lists by the same Core AIFarmPlotOrder.SortPlot
    // with Snap.Held's rule over a session AIFarmAvoid, GoalDone's test (FieldIdle, Want by every empty plot) and
    // Eligible's lists of the options (plant: empty; water: dry + the dry bare plots; harvest: ripe; then the act's hold)
    sealed class Field
    {
        public readonly List<int2> empty = new List<int2>(), bare = new List<int2>(), ripe = new List<int2>(), growing = new List<int2>(), dry = new List<int2>();
        public readonly Dictionary<string, List<int2>> held = new Dictionary<string, List<int2>>();
        readonly HashSet<int2> _watered = new HashSet<int2>();
        readonly AIWayMemory _mem; readonly IWayNow _me; readonly int _seeds;
        public Field(AIWayMemory mem, float now, int seeds, params (int2 t, bool crop, bool ripe, bool watered)[] plots)
        {
            _mem = mem; _me = new FarmTestNow { T = now }; _seeds = seeds;
            Func<string, int2, bool> h = (act, t) => { if (!_mem.FarmTileHeld(act, t.x, t.y, _me)) return false; if (!held.TryGetValue(act, out var l)) held[act] = l = new List<int2>(); l.Add(t); return true; };
            foreach (var p in plots) { if (p.watered) _watered.Add(p.t); AIFarmPlotOrder.SortPlot(p.t, p.crop, p.ripe, p.watered, h, empty, bare, ripe, growing, dry); }
        }
        public int Want => AIFarmPlotOrder.Want(_seeds, bare.Count);
        public bool Done => AIFarmPlotOrder.FieldIdle(ripe.Count, dry.Count, empty.Count, _seeds > 0, Want);
        public bool DoneWith(List<int2> newPlots)
        {
            var free = new List<int2>(newPlots);
            var held = free.FindAll(t => _mem.FarmTileHeld("hoe", t.x, t.y, _me));
            free.RemoveAll(t => held.Contains(t));
            int hoeFree = Want > 0 && AIFarmPlotOrder.FieldIdle(ripe.Count, dry.Count, empty.Count, _seeds > 0, 0) ? Math.Min(1, free.Count) : -1;
            return AIFarmPlotOrder.FieldIdle(ripe.Count, dry.Count, empty.Count, _seeds > 0, Want, hoeFree, held.Count);
        }
        public int Held { get { int n = 0; foreach (var l in held.Values) n += l.Count; return n; } }
        public List<int2> Options(string act)
        {
            var l = act == "plant" ? new List<int2>(empty) : act == "harvest" ? new List<int2>(ripe) : new List<int2>(dry);
            if (act == "water") foreach (var t in bare) if (!_watered.Contains(t)) l.Add(t);
            l.RemoveAll(t => _mem.FarmTileHeld(act, t.x, t.y, _me));
            return l;
        }
    }
    static (int2, bool, bool, bool) Plot(int x, int y, bool crop = false, bool ripe = false, bool watered = false) => (new int2(x, y), crop, ripe, watered);

    // FF29 (farmfix-14e2-review.md N1, review C2-2): an empty plot planting leaves out for 120 s is still one for watering
    // beforehand (water's own hold aside) and still a place for the seeds (Want); planting's options leave it out. The
    // C2 lists (C1: snap.empty for both) — by SortPlot over a session avoid
    static void FF29()
    {
        var av = new AIWayMemory();
        var at0 = new FarmTestNow { T = 0f };
        av.NoteFarmTile(at0, 0, 0, WayReason.FarmHold, "plant", 255, "x", "x");
        av.NoteFarmTile(at0, 2, 0, WayReason.FarmHold, "water", 255, "y", "y");
        var f = new Field(av, 1f, 5, Plot(0, 0), Plot(1, 0), Plot(2, 0));
        var water = f.Options("water"); var plant = f.Options("plant");
        int c1Want = math.max(0, 5 - f.empty.Count);   // C1: seeds less the plant-held list
        bool ok = water.Contains(new int2(0, 0)) && water.Contains(new int2(1, 0)) && !water.Contains(new int2(2, 0)) && plant.Count == 2 && !plant.Contains(new int2(0, 0))
            && f.Want == 2 && c1Want == 3 && f.held["plant"].Count == 1;
        Program.Check(ok, $"FF29. N1: planting's hold leaves the plot to watering ({water.Count} options) and to Want ({f.Want}, C1 {c1Want}); planting's options {plant.Count}");
    }

    // FF30 (review C2-1, HEAD; C2-2): a farm goal without an act — held tiles alone end it (C2 kept it open with no option
    // left: no way, the finish refused, NOPROGRESS); held tiles next to other work do not
    static void FF30()
    {
        var av = new AIWayMemory();
        var at0 = new FarmTestNow { T = 0f };
        av.NoteFarmTile(at0, 0, 0, WayReason.FarmHold, "harvest", 255, "옆에 설 칸 없음", "옆에 설 칸 없음");
        av.NoteFarmTile(at0, 3, 0, WayReason.FarmHold, "plant", 255, "x", "x");
        int H(Field f, string act) => f.held.TryGetValue(act, out var l) ? l.Count : 0;
        bool C2(Field f, bool seeds) => f.Done && H(f, "harvest") == 0 && H(f, "water") == 0 && !(H(f, "plant") > 0 && seeds);   // C2's FieldIdle with the held counts
        // 1. only a held ripe tile and a watered growing one: done (the words name the held tile), no harvest option
        var onlyHeld = new Field(av, 10f, 0, Plot(0, 0, crop: true, ripe: true), Plot(1, 0, crop: true, watered: true));
        // 2. the held ripe tile and another ripe one: open, that one is the option
        var heldAndRipe = new Field(av, 10f, 0, Plot(0, 0, crop: true, ripe: true), Plot(2, 0, crop: true, ripe: true));
        // 3. the held ripe tile and a dry growing one: open (water)
        var heldAndDry = new Field(av, 10f, 0, Plot(0, 0, crop: true, ripe: true), Plot(1, 0, crop: true));
        // 4. a planting-held empty plot with a seed (N1 overlap): done (Want 0 by every empty plot); C2 kept it open
        var heldEmpty = new Field(av, 10f, 1, Plot(3, 0), Plot(1, 0, crop: true, watered: true));
        // 5. a free empty plot with a seed: open; without seeds: done
        var freeEmpty = new Field(av, 10f, 1, Plot(4, 0), Plot(1, 0, crop: true, watered: true));
        var noSeeds = new Field(av, 10f, 0, Plot(4, 0), Plot(1, 0, crop: true, watered: true));
        bool ok = onlyHeld.Done && onlyHeld.Held == 1 && onlyHeld.Options("harvest").Count == 0 && !C2(onlyHeld, false)
            && !heldAndRipe.Done && heldAndRipe.Options("harvest").Count == 1 && heldAndRipe.Options("harvest")[0].Equals(new int2(2, 0))
            && !heldAndDry.Done && heldAndDry.Options("water").Count == 1
            && heldEmpty.Done && heldEmpty.Want == 0 && !C2(heldEmpty, true)
            && !freeEmpty.Done && freeEmpty.Options("plant").Count == 1 && noSeeds.Done;
        string src = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.cs"));
        bool wire = src.Contains("if (!AIFarmPlotOrder.FieldIdle(s.ripe.Count, s.dry.Count, s.empty.Count, s.SeedsAvail, s.Want, hoeFree, hoeHeld.Count))")   // farmflow C3: D1 (FF39)
            && src.Contains("AIFarmPlotOrder.SortPlot(t, hasCrop, hasCrop && c.ripe, watered, held, s.empty, s.bare, s.ripe, s.growing, s.dry);");
        Program.Check(ok && wire, "FF30. C2-1: only held tiles left -> done (C2: open with no option); held + a ripe / dry / free empty with a seed -> open; a planting-held plot with a seed -> done (Want 0)");
    }

    // FF32 (review C2-1, HEAD): the same tile failing again in the same act is left out 10 minutes — on the fake, the FF22
    // press held back at session time 10 (120 s), the tile offered again at 131, held back again: 600 s, the life list's
    // words say so; another act on the tile, or another tile, starts at 120 s
    static void FF32()
    {
        var av = new AIWayMemory();
        IWayNow At(float t) => new FarmTestNow { T = t };
        FakeFarmGame Hold(float clock)
        {
            var g = Game("hoe", 2, new float2(-1f, 0f), new int2(0, 0)); g.Crop(new int2(1, 1), false);
            g.WayMem = av; g.AvoidClock = clock; RunFlow(g, 60f); return g;
        }
        var t = new int2(0, 0);
        var first = Hold(10f);
        bool out1 = av.FarmTileHeld("hoe", t.x, t.y, At(129f)) && !av.FarmTileHeld("hoe", t.x, t.y, At(132f));
        var offered = new List<int2> { t }; offered.RemoveAll(p => av.FarmTileHeld("hoe", p.x, p.y, At(131f)));
        var second = Hold(131f);
        string why2 = av.FarmHeldText("hoe", new[] { (t.x, t.y) }, At(131f));
        var rec2 = av.AskFarmTile(WayChooser.Named, t.x, t.y, "hoe", At(131f)).Rec;
        bool out2 = rec2 != null && rec2.Count == 2 && why2.Contains("다시 실패한 1칸은 10분")
            && av.FarmTileHeld("hoe", t.x, t.y, At(131f + 599f)) && !av.FarmTileHeld("hoe", t.x, t.y, At(131f + 601f));
        var otherAct = av.NoteFarmTile(At(200f), t.x, t.y, WayReason.FarmHold, "water", 255, "x", "x");
        var otherTile = av.NoteFarmTile(At(200f), 9, 9, WayReason.FarmHold, "hoe", 255, "x", "x");
        bool ok = first.AvoidSecs.Count == 1 && first.AvoidSecs[0] == av.P.FarmSeconds && out1 && offered.Count == 1
            && second.AvoidSecs.Count == 1 && second.AvoidSecs[0] == av.P.FarmAgainSeconds && out2
            && av.Cap(otherAct) == av.P.FarmSeconds && av.Cap(otherTile) == av.P.FarmSeconds;
        Program.Check(ok, $"FF32. C2-1: the same tile held back again in the same act: {first.AvoidSecs[0]:0}s, then {(second.AvoidSecs.Count > 0 ? second.AvoidSecs[0] : -1):0}s ('{why2}'); another act / tile 120s");
    }

    // FF39 (farmflow C3, review D1): a farm goal without an act whose only work left is new plots and every new plot tile
    // in view is held back for hoeing — the FF22 HOLD (beside an unripe crop) on the fake leaves (0,0) out — ends; C2-1's
    // rule kept it open with no hoe option (no way, the finish refused, NOPROGRESS). One free candidate, or other work,
    // keeps it open; no candidate at all stays open as before
    static void FF39()
    {
        var av = new AIWayMemory();
        var g = Game("hoe", 2, new float2(-1f, 0f), new int2(0, 0)); g.Crop(new int2(1, 1), false); g.WayMem = av; g.AvoidClock = 10f; RunFlow(g, 60f);
        float now = 20f; var held = new int2(0, 0); var free = new int2(4, 0);
        var f = new Field(av, now, 2, Plot(1, 0, crop: true, watered: true));
        var ripe = new Field(av, now, 2, Plot(1, 0, crop: true, watered: true), Plot(2, 0, crop: true, ripe: true));
        var hoeOpts = new List<int2> { held }; hoeOpts.RemoveAll(p => av.FarmTileHeld("hoe", p.x, p.y, new FarmTestNow { T = now }));
        bool ok = g.AvoidSecs.Count == 1 && av.FarmTileHeld("hoe", held.x, held.y, new FarmTestNow { T = now }) && f.Want == 2
            && f.DoneWith(new List<int2> { held }) && !f.Done && hoeOpts.Count == 0          // all held -> done (C2-1: open, no option)
            && !f.DoneWith(new List<int2> { held, free })                                    // one free -> open
            && !f.DoneWith(new List<int2>())                                                 // none at all -> open (unchanged)
            && !ripe.DoneWith(new List<int2> { held })                                       // other work -> open
            && f.DoneWith(new List<int2> { held }) == AIFarmPlotOrder.FieldIdle(0, 0, 0, true, 2, 0, 1) && AIFarmPlotOrder.HoeWant(2, -1, 0) == 2;
        Program.Check(ok, "FF39. D1: every new plot candidate held for hoeing (the fake's FARM HOLD) and nothing else -> the goal ends (C2-1 kept it open with no option); a free one, none at all, or other work -> open");
    }

    // FF57: the chosen seed slot at the next tile of a hand planting run (AIFarmSeedStack), and its one use in HeldItem
    static void FF57()
    {
        bool plain = AIFarmSeedStack.Judge(true, 6, 6) == FarmSeedStack.Use && AIFarmSeedStack.Judge(true, 2, 2) == FarmSeedStack.Use;
        bool joined = AIFarmSeedStack.Judge(true, 7, 6) == FarmSeedStack.Use && AIFarmSeedStack.Judge(true, 1, 0) == FarmSeedStack.Use && AIFarmSeedStack.Judge(true, 1, -1) == FarmSeedStack.Use;
        bool spent = AIFarmSeedStack.Judge(false, 0, 0) == FarmSeedStack.Next && AIFarmSeedStack.Judge(false, 3, 0) == FarmSeedStack.Next && AIFarmSeedStack.Judge(false, 0, -1) == FarmSeedStack.Next;
        bool lost = AIFarmSeedStack.Judge(true, 5, 6) == FarmSeedStack.Lost && AIFarmSeedStack.Judge(false, 0, 6) == FarmSeedStack.Lost && AIFarmSeedStack.Judge(false, 9, 6) == FarmSeedStack.Lost;
        string src = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.Skills.cs"));
        bool wire = src.Contains("AIFarmSeedStack.Judge(AIInventory.Identity(seed, before), seed.amount, before.amount - _sourceUsed)");
        Program.Check(plain && joined && spent && lost && wire, $"FF57. the chosen seed slot: as chosen {plain}; dropped seeds joined it -> still planted {joined}; used up (empty or another item in it) -> the next slot {spent}; fewer or gone -> lost {lost}; HeldItem asks it {wire}");
    }

    // FF40 (farmflow C3, review D2): the time words of held tiles say the 10 minutes of a tile that failed again — the
    // summary (SnapText), the done words (GoalDone) and the options' line (AvoidedText) through AIFarmAvoid.SpanText
    static void FF40()
    {
        var av = new AIWayMemory();
        IWayNow At(float t) => new FarmTestNow { T = t };
        av.NoteFarmTile(At(0f), 0, 0, WayReason.FarmHold, "hoe", 255, "막힘", "막힘");
        av.NoteFarmTile(At(0f), 1, 0, WayReason.FarmHold, "hoe", 255, "막힘", "막힘");
        string one = av.FarmHeldText("hoe", new[] { (0, 0) }, At(10f));
        av.NoteFarmTile(At(130f), 1, 0, WayReason.FarmHold, "hoe", 255, "막힘", "막힘");
        string again = av.FarmHeldText("hoe", new[] { (1, 0) }, At(140f));
        string src = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.cs"));
        bool words = one.Contains("120초 뒤 다시 고름") && again.Contains("다시 실패한 1칸은 10분");
        bool wire = src.Contains("FarmHeldText(k, s.held[k])") && src.Contains("FarmHeldText(g.mode, held)") && !src.Contains("AIFarmAvoid");
        Program.Check(words && wire, $"FF40. D2: held tiles' time words: '{one}' / '{again}'; the summary and the done words use AIWayMemory");
    }

    // FF31 (N3): the hit target's crop gone counts as its harvest even when the cell read saw it unripe (no PlantCD for a
    // moment): no harm, the run goes on; a neighbour's unripe plant gone is still a harm. On the fake: the old rule
    // (every unripe gone in the 3x3) stopped the run with a warning, the new one harvests
    static void FF31()
    {
        var none = new AIFarmRange.Cell { Dug = true };
        AIFarmRange.Cell Cr(bool ripe, int idx) => new AIFarmRange.Cell { Dug = true, HasCrop = true, Ripe = ripe, CropIndex = idx, CropVersion = 1 };
        var tiles = AIFarmRange.Tiles(new int2(-1, -1), 3); var t = new int2(0, 0);
        var before = new[] { none, Cr(false, 3), none, none, Cr(false, 5), none, none, none, none };   // the target (index 4) read unripe
        var targetOnly = AIFarmRange.Diff(before, new[] { none, Cr(false, 3), none, none, none, none, none, none, none });
        var neighbour = AIFarmRange.Diff(before, new[] { none, none, none, none, none, none, none, none, none });
        bool core = targetOnly.UnripeGone.Count == 1 && AIFarmRange.HitHarm(targetOnly, tiles, t).Count == 0
            && AIFarmRange.HitHarm(neighbour, tiles, t).Count == 1 && tiles[AIFarmRange.HitHarm(neighbour, tiles, t)[0]].Equals(new int2(-1, 0));
        FakeFarmGame Scene(bool old)
        {
            var g = Game("harvest", 1, new float2(0f, 1f), new int2(0, 0)); g.SelectionAttack = true; g.OldHitRule = old;
            g.Crop(new int2(0, 0), true, hp: 1); g.At(new int2(0, 0)).ReadUnripe = true;
            return g;
        }
        var n = Scene(false); var endN = RunFlow(n, 60f);
        var o = Scene(true); var endO = RunFlow(o, 60f);
        string f = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.Skills.cs");
        string src = File.Exists(f) ? File.ReadAllText(f) : "";
        bool wire = src.Contains("if (AIFarmRange.HitHarm(r, tiles, t).Count == 0) return;") && !src.Contains("if (r.UnripeGone.Count == 0) return;");
        bool ok = core && wire && endN.End == FarmEnd.Done && !Has(n.Log, "FARM WARNING") && Has(n.Log, "(0,0) done after 1 press(es)")
            && endO.End == FarmEnd.Failed && endO.Stop == FarmStop.BadStop && Has(o.Log, "FARM WARNING: hit #1");
        Program.Check(ok, $"FF31. N3: the target's own crop gone is no harm (new: {endN.Stop}/{endN.End}; old rule: {endO.Stop}/{endO.End} with a warning); a neighbour's still is");
    }

    // a small random world: tops, crops (ripe, unripe, RootPlant), 1-4 tiles of one act, a hoe / can of size 1-2 or a hit
    // run, the body somewhere near, the navigator failing or stopping short sometimes, input delays and lost ticks, the
    // tool gone sometimes, the target hoed by another sometimes; risky = another harvests a ripe crop (the design's R-3)
    static FakeFarmGame RandomScene(int seed, out bool risky, out float fps, out bool jitter)
    {
        var r = new Random(seed);
        string act = new[] { "hoe", "water", "harvest", "plant" }[r.Next(4)];
        var g = new FakeFarmGame { Act = act, K = r.Next(2) + 1, Seeder = act == "plant" };   // C2: a seeder run too (hand planting is not in the fake)
        for (int x = -6; x <= 6; x++) for (int y = -6; y <= 6; y++)
        {
            var p = new int2(x, y); var c = g.At(p); double v = r.NextDouble();
            c.Top = v < 0.55 ? FakeFarmGame.Top.Ground : v < 0.75 ? FakeFarmGame.Top.Dug : v < 0.85 ? FakeFarmGame.Top.Watered : v < 0.95 ? FakeFarmGame.Top.Floor : FakeFarmGame.Top.Slime;
            if ((c.Top == FakeFarmGame.Top.Dug || c.Top == FakeFarmGame.Top.Watered) && r.NextDouble() < 0.3)
            {
                bool root = r.NextDouble() < 0.15;
                g.Crop(p, root || r.NextDouble() < 0.5, root, 1 + r.Next(3));
            }
            if (r.NextDouble() < 0.06) g.Blocked.Add(p);
        }
        int n = 1 + r.Next(4);
        while (g.Tiles.Count < n) { var t = new int2(r.Next(7) - 3, r.Next(7) - 3); if (!g.Tiles.Contains(t)) g.Tiles.Add(t); }
        g.SelectionAttack = act == "harvest" && r.NextDouble() < 0.2;
        g.Selection = g.SelectionAttack || r.NextDouble() < 0.9;
        g.Request = r.Next(4);
        g.Body = new float2((float)(r.NextDouble() * 8 - 4), (float)(r.NextDouble() * 8 - 4));
        g.NavFail = r.NextDouble() < 0.08;
        if (r.NextDouble() < 0.08) { g.ArriveAt = (float2)g.Tiles[0] + new float2((float)(r.NextDouble() * 5 - 2.5), (float)(r.NextDouble() * 5 - 2.5)); g.ArriveFrames = r.Next(30); }
        g.InputDelay = r.Next(5);
        int lostSeed = r.Next(1000);
        g.Lost = k => (k * 31 + lostSeed) % 20 == 0;
        g.HitHand = r.NextDouble() < 0.85;
        g.HasTool = r.NextDouble() < 0.95;
        if (r.NextDouble() < 0.3) g.ToolGoneAt = (float)(r.NextDouble() * 8);
        if (r.NextDouble() < 0.2) g.SwingDamage = 0;
        if (r.NextDouble() < 0.15) { var t0 = g.Tiles[0]; g.Events.Add(((float)(r.NextDouble() * 5), w => { var c = w.At(t0); if (c.Top == FakeFarmGame.Top.Ground) c.Top = FakeFarmGame.Top.Dug; })); }
        risky = false;
        if (r.NextDouble() < 0.1)
        {
            risky = true; var t0 = g.Tiles[r.Next(g.Tiles.Count)];
            g.Events.Add(((float)(r.NextDouble() * 5), w => { var c = w.At(t0); if (c.Crop != 0 && c.Ripe) { c.Crop = 0; c.Ripe = false; } }));
        }
        // farmflow C2 (review T2): the harvest limit, a target stale before its turn, a first target with no stand
        if (act == "harvest" && r.NextDouble() < 0.25) { float at = (float)(r.NextDouble() * 0.5); g.Limit = w => w.Done >= 1 || w.Now > at ? "명시한 최대에 닿음" : null; }
        if (n >= 2 && r.NextDouble() < 0.15) { int last = n - 1; bool unseen = r.NextDouble() < 0.5; g.StaleAt = i => i == last ? "changed before its turn" : null; g.StaleUnseenAt = i => unseen; }
        if (r.NextDouble() < 0.08) { var t0 = g.Tiles[0]; for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) if (x != 0 || y != 0) g.Blocked.Add(t0 + new int2(x, y)); }
        fps = new[] { 20f, 60f, 144f }[r.Next(3)];
        jitter = r.NextDouble() < 0.5;
        return g;
    }
}
