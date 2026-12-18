using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;

// farmfix (2026-11-14, work/2026-11/2026-11-14-밭일구기멈춤/farmfix-14e2-impl.md; base-20261114e2 live run,
// evidence-live14e2): the replays of the two farm defects, by the Core functions FarmSkill.Tick now decides with.
// - B (seg-l8.log t=2043.9-2046.9): CopperHoe 2x2 harvest, R (-82,30) k2 = (-82,30) a ripe RootPlant on dug ground,
//   (-82,31) just harvested (dug), (-81,30) (-81,31) unripe HeartBerry: the game's DIG_UP destroyed the two unripe ones,
//   then the same tile was chosen again and its press flattened the 4 dug tiles.
// - A (seg-k-fha.log t=1520-1550): a hit harvest stood at (-80.00,32.41) for (-79,31), off (1.00,1.41), and swung 26
//   times in 23.5 s without a hit, until NOPROGRESS and the upper changed the goal.
public static class FarmFixTests
{
    static AIFarmRange.Cell C(bool dug = false, bool ground = false, bool nonGround = false, bool crop = false, bool ripe = false, bool root = false, bool slime = false) =>
        new AIFarmRange.Cell { Dug = dug, Ground = ground, NonGround = nonGround || slime, Slime = slime, HasCrop = crop, Ripe = ripe, RootPlant = root, CropId = crop ? 8017 : 0 };
    static AIFarmRange.Cell[] A(params AIFarmRange.Cell[] c) => c;

    public static void Run()
    {
        // FK1 (B, the live press): R (-82,30) k2 in the game's x-major order. With the RootPlant counted as a ripe crop (the
        // old prediction) it was "Harvest"; the game takes the dug ground under it, so the press is DIG_UP over the two
        // unripe plants (what the live result showed): not pressed.
        {
            var live = A(C(dug: true, crop: true, ripe: true, root: true), C(dug: true), C(dug: true, crop: true), C(dug: true, crop: true));
            var asOld = A(C(dug: true, crop: true, ripe: true), C(dug: true), C(dug: true, crop: true), C(dug: true, crop: true));
            var at = new List<int>();
            string harm = AIFarmRange.HoeHarm(live, at);
            var tiles = AIFarmRange.Tiles(new int2(-82, 30), 2);
            bool ok = AIFarmRange.PredictHoe(asOld) == AIFarmRange.Hoe.Harvest && AIFarmRange.PredictHoe(live) == AIFarmRange.Hoe.UnripeHarm
                && harm == "덜 자란 작물 사라짐" && at.Count == 2 && tiles[at[0]].Equals(new int2(-81, 30)) && tiles[at[1]].Equals(new int2(-81, 31));
            Program.Check(ok, $"FK1. B live press: RootPlant + 2 unripe neighbours in the 2x2 -> predicted UnripeHarm (was Harvest), harm '{harm}' at (-81,30) (-81,31): not pressed");
        }
        // FK2 (B, the next run's press): the RootPlant's dug tile and three dug tiles -> FLATTEN (the live 'flattened 4')
        {
            var at = new List<int>();
            var second = A(C(dug: true, crop: true, ripe: true, root: true), C(dug: true), C(dug: true), C(dug: true));
            string harm = AIFarmRange.HoeHarm(second, at);
            Program.Check(AIFarmRange.PredictHoe(second) == AIFarmRange.Hoe.Flatten && harm == "평평하게" && at.Count == 4,
                $"FK2. B second press: RootPlant tile + 3 dug -> Flatten, harm '{harm}' on all 4: not pressed");
        }
        // FK3 (B, user 2026-11-14: the hoe's harvest stays): a ripe crop anywhere in the area harvests and harms nothing —
        // the live run's first press (target (-82,31) a ripe BombPepper beside the RootPlant and the unripe ones) included
        {
            var first = A(C(dug: true, crop: true, ripe: true, root: true), C(dug: true, crop: true, ripe: true), C(dug: true, crop: true), C(dug: true, crop: true));
            bool ok = AIFarmRange.PredictHoe(first) == AIFarmRange.Hoe.Harvest && AIFarmRange.HoeHarm(first) == null
                && AIFarmRange.HoeHarm(A(C(dug: true, crop: true, ripe: true), C(dug: true, crop: true))) == null;
            Program.Check(ok, "FK3. B: a ripe (non-root) crop in the area -> Harvest, no harm (pressed as before; unripe neighbours stay)");
        }
        // FK4 (B, hoeing): ground beside an unripe plant is DIG_UP (the plant destroyed, nothing hoed) -> not pressed; ground
        // only -> hoe; a floor tile -> dug up -> not pressed; ground slime only warns (farmrange 5 L7) -> pressed
        {
            bool ok = AIFarmRange.HoeHarm(A(C(ground: true), C(dug: true, crop: true))) == "덜 자란 작물 사라짐"
                && AIFarmRange.HoeHarm(A(C(ground: true), C(ground: true), C(dug: true))) == null
                && AIFarmRange.HoeHarm(A(C(ground: true), C(nonGround: true))) == "바닥 캐냄"
                && AIFarmRange.HoeHarm(A(C(ground: true), C(slime: true))) == null
                && AIFarmRange.HoeHarm(A(C(nonGround: true), C(dug: true, crop: true))) == "바닥 캐냄·덜 자란 작물 사라짐"
                && AIFarmRange.HoeHarm(A(C(ground: true), C(dug: true, crop: true, root: true))) == null   // a RootPlant is no target: HOE
                && AIFarmRange.HoeHarm(null) == null && AIFarmRange.HoeHarm(A(C(), C())) == null;
            Program.Check(ok, "FK4. B: HoeHarm — ground + unripe, floor -> held back; ground only, slime only, ground + RootPlant -> pressed");
        }
        // FK5 (B): a RootPlant target is hit to harvest (no hoe target); other crops by the hoe
        {
            bool ok = AIFarmRange.ByHit(C(dug: true, crop: true, ripe: true, root: true)) && !AIFarmRange.ByHit(C(dug: true, crop: true, ripe: true))
                && !AIFarmRange.ByHit(C(dug: true));
            Program.Check(ok, "FK5. B: ByHit — a RootPlant target is hit, a plain crop and an empty tile are not");
        }
        // FK6 (B, not chosen again): the live sequence — the run stopped at t=2045.6 on harvest (-82,30); the next
        // decision at t=2045.7 listed [(-82,30)] again. With the tile left out for 120 s the harvest list has it no more
        // (other tiles and other acts stay), and it comes back after the time.
        {
            var mem = new AIWayMemory();
            IWayNow At(float t) => new FarmTestNow { T = t };
            mem.NoteFarmTile(At(2045.6f), -82, 30, WayReason.FarmHarm, "harvest", 255, "범위 누름이 덜 자란 작물 사라짐 — 멈춘 칸", "범위 누름이 덜 자란 작물 사라짐 — 멈춘 칸");
            var list = new List<int2> { new int2(-82, 30), new int2(-79, 31) };
            var gone = list.FindAll(t => mem.FarmTileHeld("harvest", t.x, t.y, At(2045.7f)));
            list.RemoveAll(t => gone.Contains(t));
            var hoeList = new List<int2> { new int2(-82, 30) };
            var hoeGone = hoeList.FindAll(t => mem.FarmTileHeld("hoe", t.x, t.y, At(2045.7f)));
            bool why = mem.FarmHeldText("harvest", new[] { (-82, 30) }, At(2045.7f)) != "";
            bool still = mem.FarmTileHeld("harvest", -82, 30, At(2045.6f + 119.9f));
            bool back = !mem.FarmTileHeld("harvest", -82, 30, At(2045.6f + 120.1f));
            bool ok = gone.Count == 1 && gone[0].Equals(new int2(-82, 30)) && list.Count == 1 && list[0].Equals(new int2(-79, 31))
                && hoeGone.Count == 0 && hoeList.Count == 1 && still && back && why;
            Program.Check(ok, "FK6. B: the stopped tile is left out of the harvest options for 120 s (other tiles, other acts kept), then offered again");
        }
        // FK7 (A, P1): the press loop of FarmSkill.Tick (press, wait 0.7 s, settle): presses that change nothing end the tile
        // after NoChangeCap; the old loop (no cap) was still pressing at 23.5 s (the live run's 26+ presses). Hits that hurt
        // the crop (a RootPlant takes several) are changes and never give up.
        // farmflow C1: kept as the replay with the old loop's comparison; FF6 (FarmFlowTests) runs the same on AIFarmFlow itself
        {
            float gaveAt = PressLoop(_ => false, 30f, out int presses);
            float oldEnd = PressLoop(_ => false, 23.5f, out int oldPresses, cap: false);
            float hurt = PressLoop(n => n <= 3, 30f, out int hurtPresses, doneAfter: 3);   // three hits lower its health, the third kills it
            float mixed = PressLoop(n => n == 5, 30f, out int mixedPresses);                // 4 no change, a change, then 6 more no change
            bool ok = presses == AIFarmApproach.NoChangeCap && gaveAt > 4.0f && gaveAt < 4.6f && oldEnd < 0f && oldPresses >= 26
                && hurt < 0f && hurtPresses == 3 && mixedPresses == 5 + AIFarmApproach.NoChangeCap;
            Program.Check(ok, $"FK7. A P1: {presses} presses without a change end the tile at {gaveAt:F2}s (old: {oldPresses} presses in 23.5 s, no end); hits that hurt go on; a change resets ({mixedPresses} presses)");
        }
        // FK8 (A, P2): the live stand (-80.00,32.41) for (-79,31): off (1.00,1.41) — the tool rule took it as arrived
        // (cmax 1.41 <= 1.5), a hit walks; a diagonal stand never hits, a side stand within HitTolerance always does; tools
        // keep their rule
        {
            var live = new float2(1.00f, 1.41f);
            var oldRule = new AIFarmApproach(); bool oldArrived = oldRule.Arrive(live, false, out _);
            var a = new AIFarmApproach();
            bool walk = a.NeedWalk(live, true) && !AIFarmApproach.InHit(live, false) && !AIFarmApproach.InHit(new float2(1f, 1f), true);
            bool sideAll = true; int n = 0;
            foreach (var side in new[] { new float2(1, 0), new float2(-1, 0), new float2(0, 1), new float2(0, -1) })
                for (float dx = -1f; dx <= 1.001f; dx += 0.1f) for (float dy = -1f; dy <= 1.001f; dy += 0.1f)
                {
                    var d = new float2(dx, dy) * AIFarmApproach.HitTolerance;
                    if (math.length(d) > AIFarmApproach.HitTolerance) continue;
                    n++; var b = new AIFarmApproach(); if (!b.Arrive(side + d, true, out _) || b.NeedWalk(side + d, true)) sideAll = false;
                }
            int stands = 0, hitStands = 0;
            for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) { if (AIFarmApproach.StandOk(x, y, false)) stands++; if (AIFarmApproach.StandOk(x, y, true)) hitStands++; }
            bool tool = !a.NeedWalk(new float2(1f, 1.1f), false) && a.NeedWalk(new float2(1f, 1.25f), false);
            var c = new AIFarmApproach(); c.Arrive(new float2(0f, 1.25f), true, out _);
            // after the arrival the slack is to the side and nearer, not farther: along past HitAlong 1.3 walks again
            bool settle = !c.NeedWalk(new float2(0.58f, 1.28f), true) && !c.NeedWalk(new float2(0.05f, 0.62f), true) && c.NeedWalk(new float2(0f, 1.31f), true);
            bool ok = oldArrived && walk && sideAll && n > 50 && stands == 8 && hitStands == 4 && tool && settle;
            Program.Check(ok, $"FK8. A P2: off (1.00,1.41) — a tool arrives, a hit walks; diagonal (1,1) no hit; {n} points within {AIFarmApproach.HitTolerance} of a side stand all hit; hit stands 4 of 8; tools unchanged");
        }
        // FK9 (A, P2 replay): the walk of a hit tile, as FarmSkill.Tick runs it — from the live stand the walk starts, the
        // navigator arrives within HitTolerance of a side stand, the swing is pressed 0.25 s after the arrival (no walk again)
        // farmflow C1: kept; FF7 (FarmFlowTests) runs a hit tile's walk and swings on AIFarmFlow itself
        {
            var a = new AIFarmApproach(); a.NewTile();
            float2 off = new float2(1.00f, 1.41f); float tileAt = 0f, dt = 1f / 60f, pressed = -1f; int walks = 0; bool navOn = false; int moving = 20;
            var arriveOff = new float2(0.17f, 1.0f + 0.18f);   // (-79,32) reached 0.25 off its centre
            for (float now = 0f; now < 5f && pressed < 0f; now += dt)
            {
                if (a.NeedWalk(off, true))
                {
                    if (!navOn) { navOn = true; walks++; }
                    if (moving > 0) { moving--; a.Moving(); continue; }
                    navOn = false; off = arriveOff;
                    if (!a.Arrive(off, true, out bool reAim)) break;
                    if (reAim) tileAt = now;
                }
                if (now - tileAt < 0.25f) continue;
                pressed = now;
            }
            Program.Check(pressed > 0.3f && pressed < 0.65f && walks == 1, $"FK9. A P2 replay: a hit from off (1.00,1.41) walks once to a side stand and swings at {pressed:F2}s");
        }
        // FK10: the mod's side by its source text (FarmSkill wiring of B and A)
        {
            string f = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.cs");
            string src = File.Exists(f) ? File.ReadAllText(f) : "";
            string fs = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.Skills.cs");
            string skills = File.Exists(fs) ? File.ReadAllText(fs) : "";
            // farmflow C1 (2026-11-15): the press order is Core/AIFarmFlow.cs (the hold-back before the press, FF22 runs it);
            // FarmSkill's HoldBack does HoeHold and the FARM HOLD block, its Pressed the NoteHit
            string fl = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIFarmFlow.cs");
            string flow = File.Exists(fl) ? File.ReadAllText(fl) : "";
            int hold = flow.IndexOf("if (g.HoldBack()) return Next(g, now);"), press = flow.IndexOf("Presses++;\n        PressAt = now;\n        g.Pressed();");
            if (press < 0) press = flow.IndexOf("Presses++;\r\n        PressAt = now;\r\n        g.Pressed();");
            bool ok = hold > 0 && press > hold && skills.Contains("string harm = HoeHold(out string harmAt);")
                && skills.Contains("void IFarmGame.Pressed() { World server = _w; Entity player = _p; int2 t = T; NoteHit(server, player, t); }")
                && skills.Contains("AIFarm.NoteFarmFail(_act, _rangeTarget, WayReason.FarmHarm, $\"범위 누름이 {r.BadKinds()} — 멈춘 칸\");")
                && src.Contains("avoided = request.Mode == \"hoe\" ? new List<int2>() : FilterFarmTiles(tiles, request.Mode, designated);")
                && flow.Contains("if (_approach.GiveUp(changed)) { g.GaveUp(); return Next(g, now); }")
                && skills.Contains("bool changed = SettleRange(server, player, now, false) | HitChanged(server, player, t);")
                && skills.Contains("if (cell.Length == 1 && AIFarmRange.ByHit(cell[0]))")
                && skills.Contains("out int2 stand, hit))") && skills.Contains("hit ? AIFarmApproach.HitTolerance : 0.45f")
                && src.Contains("cell.RootPlant = crop.root;") && src.Contains("root = em.HasComponent<RootPlantCD>(e)")
                && skills.Contains("private bool Attacking => _selection != null && _selection.Attack || _tileHit;") && skills.Contains("private bool _tileHit => _flow.TileHit;")
                && flow.Contains("if (mode == FarmTileMode.Hit) TileHit = true;");
            Program.Check(ok, "FK10. AIFarm.cs: hold back a harmful hoe press before it, leave stopped/skipped tiles out, give up after the cap, hit a RootPlant, hit walk to a side stand");
        }
        // FK11 (C, seg-k-fw1.log t=793-800): Claude at (-87,48), the water goal's field rect:-83,30,-77,36 out of view, 6
        // own plots near base (-91..-88,53..55) in view. The old rule (no own plot at all in view) gave no walk; the area
        // rule walks to the field; one plot of the area in view -> no walk (its state is known)
        {
            var field = new List<int2> { new int2(-80, 30), new int2(-80, 31), new int2(-79, 31), new int2(-79, 30), new int2(-81, 30), new int2(-81, 31), new int2(-82, 31), new int2(-82, 30) };
            var basePlots = new List<int2> { new int2(-89, 55), new int2(-88, 55), new int2(-89, 54), new int2(-90, 54), new int2(-90, 53), new int2(-91, 55) };
            var all = new List<int2>(field); all.AddRange(basePlots);
            var allSeen = all.ConvertAll(t => basePlots.Contains(t));
            bool oldWalk = AIFarmPlotOrder.FieldToWalk(all, allSeen, out _);
            bool walk = AIFarmPlotOrder.FieldToWalk(field, field.ConvertAll(_ => false), out int2 to);
            var oneSeen = field.ConvertAll(t => t.Equals(new int2(-79, 30)));
            bool none = !AIFarmPlotOrder.FieldToWalk(field, oneSeen, out _) && !AIFarmPlotOrder.FieldToWalk(new List<int2>(), new List<bool>(), out _);
            bool inField = field.Contains(to) && math.distance((float2)to, new float2(-80.5f, 30.5f)) < 0.8f;
            Program.Check(!oldWalk && walk && inField && none, $"FK11. C: the goal's field all out of view (other own plots in view) -> walk to ({to.x},{to.y}) (the old rule over every plot: no walk); a field plot in view -> no walk");
        }
        // FK12 (C, t=842-848): item=HeartBerryPlant over HeartBerrySeed crops never watered (and the other way round) —
        // one grows into the other: the item filter takes them; an unrelated crop not
        {
            var next = new Dictionary<int, int> { { 8001, 8002 }, { 8016, 8017 }, { 8014, 8015 } };   // HeartBerrySeed->HeartBerryPlant, RootSeed->RootPlant
            Func<int, int> nx = id => next.TryGetValue(id, out int n) ? n : 0;
            bool ok = AIFarmPlotOrder.SameChain(8002, 8001, nx) && AIFarmPlotOrder.SameChain(8001, 8002, nx) && AIFarmPlotOrder.SameChain(8001, 8001, nx)
                && !AIFarmPlotOrder.SameChain(8002, 8017, nx) && !AIFarmPlotOrder.SameChain(8001, 8016, nx) && !AIFarmPlotOrder.SameChain(0, 8001, nx)
                && !AIFarmPlotOrder.SameChain(5, 6, id => id == 5 ? 5 : 0);   // a loop ends
            Program.Check(ok, "FK12. C: SameChain — a seed and its plant match either way; other crops and a loop do not");
            // MatchesCrop: fruit id, golden variant, growing seed -> plant -> fruit, mismatch, and cycle safety
            const int hbSeed = 8001, hbPlant = 8002, hbFruit = 7001, hbRare = 7002, carrockFruit = 7010, rootPlant = 8017;
            var drop = new Dictionary<int, int> { { hbPlant, hbFruit }, { rootPlant, 7020 } };
            Func<int, int> hv = id => drop.TryGetValue(id, out int d) ? d : 0;
            bool mc = AIFarmPlotOrder.MatchesCrop(hbFruit, hbPlant, hbFruit, nx, hv)
                && AIFarmPlotOrder.MatchesCrop(hbFruit, hbPlant, hbRare, nx, hv)
                && AIFarmPlotOrder.MatchesCrop(hbRare, hbPlant, hbRare, nx, hv)
                && !AIFarmPlotOrder.MatchesCrop(hbRare, hbPlant, hbFruit, nx, hv)
                && AIFarmPlotOrder.MatchesCrop(hbFruit, hbSeed, 0, nx, hv)
                && AIFarmPlotOrder.MatchesCrop(hbSeed, hbPlant, hbFruit, nx, hv)
                && AIFarmPlotOrder.MatchesCrop(hbPlant, hbSeed, 0, nx, hv)
                && !AIFarmPlotOrder.MatchesCrop(carrockFruit, hbPlant, hbFruit, nx, hv)
                && !AIFarmPlotOrder.MatchesCrop(hbFruit, rootPlant, 7020, nx, hv)
                && !AIFarmPlotOrder.MatchesCrop(hbFruit, 5, 0, id => id == 5 ? 5 : 0, _ => 0);
            Program.Check(mc, "FK12b. MatchesCrop matches fruit id, golden variant drop, seed-stage growth chain drop, and rejects unrelated crops/loops");
            bool distOk = AIHandCapabilities.IsDistanceWeapon("RangeWeapon")
                && AIHandCapabilities.IsDistanceWeapon("BeamWeapon")
                && !AIHandCapabilities.IsDistanceWeapon("MeleeWeapon")
                && !AIHandCapabilities.IsDistanceWeapon("MiningPick")
                && AIHandCapabilities.NonMeleeObjectText("StoneScepter", "CopperSword").Contains("StoneScepter")
                && AIHandCapabilities.NonMeleeObjectText("StoneScepter", "CopperSword").Contains("CopperSword");
            Program.Check(distOk, "FK12c. AIHandCapabilities.IsDistanceWeapon distinguishes RangeWeapon/BeamWeapon from MeleeWeapon and formats NonMeleeObjectText");
        }
        // FK13: the mod's side of C by its source text
        {
            string f = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.cs");
            string src = File.Exists(f) ? File.ReadAllText(f) : "";
            string sf = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.FarmScript.cs");
            string script = File.Exists(sf) ? File.ReadAllText(sf) : "";
            bool ok = script.Contains("if (mode != \"fill\" && snap.plots > 0 && AIFarm.FieldOutOfViewForScript(request, o.pos, out int2 fieldCentre, out var fieldOut))")
                && script.Contains("var fieldTargets = new List<int2> { fieldCentre };")
                && !src.Contains("snap.inView == 0 && GoOption(") && !src.Contains("FieldOutOfView(request")
                && src.Contains("return AIFarmPlotOrder.FieldToWalk(area, seen, out centre);")
                && src.Contains("|| !CropItem(w, request.Item, crop))") && src.Contains("|| !CropItem(w, request.Item, wetCrop)");
            Program.Check(ok, "FK13. the farm script's walk to the field by the request's area (FieldOutOfViewForScript's centre first); the water / harvest item filter by the growth chain");
        }
        // FK14 (R1, farmfix-14e2-review.md): the game hits the one object nearest the point 0.6-0.95 ahead of the body, so a
        // body on the target tile or within 0.5 of it would hit the crop ahead. Too near -> walk; a side stand still hits.
        {
            var a = new AIFarmApproach();
            bool near = a.NeedWalk(new float2(0f, 0f), true) && a.NeedWalk(new float2(0.1f, 0.45f), true) && a.NeedWalk(new float2(0.2f, 0.6f), true)
                && !AIFarmApproach.InHit(new float2(0f, 0.5f), true) && AIFarmApproach.InHit(new float2(0f, 0.75f), false) && AIFarmApproach.InHit(new float2(0.1f, 0.65f), true);
            Program.Check(near, "FK14. R1: a hit with the crop under the body or within 0.5 (0.7 at the arrival) walks to a side stand; 0.75 ahead hits");
        }
        // FK15 (the fha field (-81..-79, 30..31) harvested in the live order by hitting): the stand of each target is the
        // nearest side neighbour, a crop on it or not (crop tiles are walkable). The game's pick (PlayerController
        // CalculateTargetHitPosition 5667-5688: the aimed point 0.95 from the body toward the tile; FigureOutWhichObjectToDamage
        // 5865: the object nearest it): from every offset InHit allows after an arrival the target is nearer than any crop of
        // the 3x3 around it (at least 0.1: the crop of the stand tile is the nearest rival, about 0.116); at the old slack's far
        // corner (along 1.4, side 0.49) the crop under the body was the nearer one
        {
            float Margin(float2 body, float2 t)   // > 0: the target is nearer the swing's point than every other tile of the 3x3 around it
            {
                var h = body + 0.95f * math.normalize(t - body);
                float m = float.MaxValue;
                for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++)
                    if (x != 0 || y != 0) m = math.min(m, math.distance(h, t + new float2(x, y)) - math.distance(h, t));
                return m;
            }
            var order = new List<int2> { new int2(-80, 31), new int2(-79, 31), new int2(-79, 30), new int2(-80, 30), new int2(-81, 30), new int2(-81, 31) };
            var crops = new HashSet<int2>(order);
            var me = new float2(-80.00f, 32.41f);
            bool ok = true; int onCrop = 0; string path = "";
            foreach (var t in order)
            {
                int2 best = default; float bd = float.MaxValue; bool found = false;
                for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++)
                {
                    var n = t + new int2(x, y);
                    if (!AIFarmApproach.StandOk(x, y, true)) continue;
                    float d = math.distance(me, (float2)n);
                    if (d < bd) { bd = d; best = n; found = true; }
                }
                if (!found || best.x != t.x && best.y != t.y || Margin((float2)best, (float2)t) <= 0f) { ok = false; break; }
                if (crops.Contains(best)) onCrop++;
                path += $" ({t.x},{t.y})<-({best.x},{best.y})";
                me = (float2)best; crops.Remove(t);   // harvested
            }
            float min = float.MaxValue; int pts = 0;
            for (int i = 0; i <= 80; i++) for (int j = 0; j <= 70; j++)
            {
                var off = new float2(i * 0.01f, 0.6f + j * 0.01f);
                if (!AIFarmApproach.InHit(off, true)) continue;
                pts++; min = math.min(min, Margin(off, float2.zero));
            }
            float oldCorner = Margin(new float2(0.49f, 1.4f), float2.zero);
            bool rule = AIFarmApproach.StandOk(0, 1, true) && !AIFarmApproach.StandOk(1, 1, true) && AIFarmApproach.StandOk(1, 1, false)
                && !AIFarmApproach.InHit(new float2(0.49f, 1.4f), true);
            Program.Check(ok && onCrop > 0 && pts > 1000 && min > 0.1f && oldCorner < 0f && rule,
                $"FK15. hit stands in the fha field, on crops too ({onCrop}):{path}; the target nearest the swing's point from every InHit offset (min {min:F3} over {pts}); the old far corner {oldCorner:F3}");
        }
        // FK16 (R2): the 3x3 around a hit crop before and after the swing — the target harvested, an unripe neighbour gone ->
        // a harm (SettleHit stops the run and leaves the tile out); a grown neighbour is not
        {
            AIFarmRange.Cell Cr(bool ripe, int idx) => new AIFarmRange.Cell { Dug = true, HasCrop = true, Ripe = ripe, CropIndex = idx, CropVersion = 1 };
            var none = new AIFarmRange.Cell { Dug = true };
            var before = A(none, Cr(false, 3), none, none, Cr(true, 5), none, none, Cr(false, 7), none);
            var after = A(none, none, none, none, none, none, none, Cr(false, 9), none);   // (x-1,y) gone, the target harvested, (x+1,y) grew into the next object
            var r = AIFarmRange.Diff(before, after);
            bool ok = r.UnripeGone.Count == 1 && r.UnripeGone[0] == 1 && r.Harvested.Count == 1 && r.Harvested[0] == 4 && r.Bad;
            Program.Check(ok, "FK16. R2: around a hit crop, an unripe neighbour gone is a harm; the target's harvest and a neighbour that grew are not");
        }
        // FK17 (R3): making a hand to hit a RootPlant (no weapon, no empty hotbar slot): the hotbar items that may be moved
        // into the bag, last first. Slot 0 the hoe, 1-8 tools / gear, 9 held: the old rule moved the hoe; with it kept there is
        // no hand (the tile is left out); with a food in slot 3 that one moves instead
        {
            Func<int, bool> rule(int keep, int food) => i => AIHandCapabilities.SwapTargetOk(true, i == 9, i >= 1 && i <= 8 && i != food, i == keep);
            int oldPick = AIHandCapabilities.LastSwapTarget(10, rule(-1, -1));
            int kept = AIHandCapabilities.LastSwapTarget(10, rule(0, -1));
            int food = AIHandCapabilities.LastSwapTarget(10, rule(0, 3));
            bool ok = oldPick == 0 && kept == -1 && food == 3 && !AIHandCapabilities.SwapTargetOk(false, false, false, false);
            Program.Check(ok, $"FK17. R3: the hoe's slot is never moved for a hand (old rule took slot {oldPick}; kept: {kept}; with a food in slot 3: {food})");
        }
        // FK18 (R5): a 2x2 hoe's tiles next to the field are often held back (avoided); with count = Want 2 the old way picked
        // the 2 nearest and removed them after (0 left), the new way leaves them out before the pick (2 safe tiles)
        {
            var plots = new List<int2> { new int2(0, 0), new int2(0, 1) };
            var cand = new List<int2> { new int2(1, 0), new int2(1, 1), new int2(3, 0), new int2(3, 1), new int2(-3, 0) };
            var mem = new AIWayMemory();
            mem.NoteFarmTile(new FarmTestNow { T = 0f }, 1, 0, WayReason.FarmHold, "hoe", 255, "x", "x");
            mem.NoteFarmTile(new FarmTestNow { T = 0f }, 1, 1, WayReason.FarmHold, "hoe", 255, "x", "x");
            var now1 = new FarmTestNow { T = 1f };
            var oldPick = AIFarmPlotOrder.Order(new List<int2>(cand), plots, new int2(0, 2), new float2(0f, 2f), 2);
            oldPick.RemoveAll(t => mem.FarmTileHeld("hoe", t.x, t.y, now1));
            var c2 = new List<int2>(cand); var gone = c2.FindAll(t => mem.FarmTileHeld("hoe", t.x, t.y, now1)); c2.RemoveAll(t => gone.Contains(t));
            var newPick = AIFarmPlotOrder.Order(c2, plots, new int2(0, 2), new float2(0f, 2f), 2);
            bool ok = oldPick.Count == 0 && newPick.Count == 2 && gone.Count == 2 && !newPick.Contains(new int2(1, 0)) && !newPick.Contains(new int2(1, 1));
            Program.Check(ok, $"FK18. R5: avoided hoe tiles left out before the pick: {newPick.Count} tiles (the old order then removal: {oldPick.Count})");
        }
        // FK19: the mod's side of R1-R8 by its source text
        {
            string f = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.cs");
            string src = File.Exists(f) ? File.ReadAllText(f) : "";
            string fs = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.Skills.cs");
            string skills = File.Exists(fs) ? File.ReadAllText(fs) : "";
            string b = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBody.cs");
            string body = File.Exists(b) ? File.ReadAllText(b) : "";
            int rm = src.IndexOf("avoided = FilterFarmTiles(cand, \"hoe\", designated);"), order = src.IndexOf("return AIFarmPlotOrder.Order(cand, FieldTiles(me), b, me.xz, n);");
            bool ok = src.Contains("if (!AIFarmApproach.StandOk(x, y, hit)) continue;") && skills.Contains("(칠 때는 상하좌우 옆 칸만)") && !src.Contains("작물 없는 상하좌우") && !skills.Contains("작물 없는 상하좌우")   // stands: side ones for a hit, crops or not
                && skills.Contains("SettleHit(server, player, t);") && skills.Contains("_hitAround = AIFarm.ReadRange(server, player, t - 1, 3, false);")   // R2
                && skills.Contains("out string beamFact, _boundSlot >= 0 && _boundSlot < 10 ? _boundSlot : -1);")   // R3
                && body.Contains("return WeaponSlotForAttack(server, player, out what, out swap, keep);") && body.Contains("FreeHand(em, player, buf, MainEnd(em, player, buf.Length), out what, out swap, keep)")
                && body.Contains("AIHandCapabilities.SwapTargetOk(")
                && skills.Contains("WalkFail(t, $\"옆에 설 칸 없음") && skills.Contains("WalkFail(t, \"가지 못함: 길 없음\", nw.ShortText(),") && skills.Contains("WalkFail(t, \"가지 못함\", _walk.FailReason);") && skills.Contains("WalkFail(t, $\"옆에 닿지 못함")   // R4
                && rm > 0 && order > rm   // R5
                // R6 (farmflow C2-1: the rule moved into Core AIFarmPlotOrder.SortPlot, FF29·FF30 run it)
                && src.Contains("AIFarmPlotOrder.SortPlot(t, hasCrop, hasCrop && c.ripe, watered, held, s.empty, s.bare, s.ripe, s.growing, s.dry);")
                && File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIFarmPlotOrder.cs")).Contains("if (ripe) { if (!held(\"harvest\", t)) ripeList.Add(t); return; }")
                && !src.Contains("if (_presses >= 4)") && !skills.Contains("if (_presses >= 4)") && skills.Contains("ObserveOnce(\"farm-no-change:\" + t,")   // R7
                && skills.Contains("check skipped (");   // R8
            Program.Check(ok, "FK19. AIFarm.cs / AIBody.cs: hit stands on side neighbours (crops or not), R2 the 3x3 around a hit, R3 the hoe kept, R4 walk failures avoided, R5 avoided before the pick, R6 snap counts, R7 one observation at the cap, R8 one line");
        }
    }

    // the press / wait branch of FarmSkill.Tick for one tile: a press every (0.25 aim before the first) Wait 0.7 s;
    // changed(n) = the n-th press changed something; doneAfter = the press after which the target is done. Returns the
    // time the tile was given up (-1 = not within secs, or done)
    static float PressLoop(Func<int, bool> changed, float secs, out int presses, bool cap = true, int doneAfter = 0)
    {
        var a = new AIFarmApproach(); a.NewTile();
        presses = 0; float pressAt = -1f, dt = 1f / 60f;
        for (float now = 0f; now < secs; now += dt)
        {
            if (pressAt >= 0f)
            {
                if (doneAfter > 0 && presses >= doneAfter) return -1f;   // Satisfied: the next tile
                if (now - pressAt < 0.7f) continue;
                bool ch = changed(presses);
                if (cap && a.GiveUp(ch)) return now;
                pressAt = -1f;
            }
            if (presses == 0 && now < 0.25f) continue;
            presses++; pressAt = now;
        }
        return -1f;
    }
}
