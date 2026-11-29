using System;
using System.Collections.Generic;
using Unity.Mathematics;
using Random = System.Random;

// farmrange 1-2 (2026-11-14, work/2026-11/2026-11-14-밭일구기멈춤/farmrange-impl-1.md): Core/AIFarmRange — the start tile
// of a press (the game's formula), the predicted action of the area, the before/after of the area, the tool size; and
// Core/AIFarmHoeRule.Judge with what a press did (watered, harvested, planted).
public static class FarmRangeTests
{
    static AIFarmRange.Cell C(bool dug = false, bool wet = false, bool ground = false, bool nonGround = false, bool water = false, bool crop = false, bool ripe = false, bool rem = false, int idx = 0, int ver = 0) =>
        new AIFarmRange.Cell { Dug = dug || wet, Watered = wet, Ground = ground, NonGround = nonGround, Water = water, HasCrop = crop, Ripe = ripe, Removable = rem, CropIndex = idx, CropVersion = ver, CropId = crop ? 7 : 0 };
    static AIFarmRange.Cell[] A(params AIFarmRange.Cell[] c) => c;
    static AIFarmHoeRule.Stamp S(bool dug = false, bool watered = false, bool own = false, bool crop = false, bool ripe = false, int idx = 0) =>
        new AIFarmHoeRule.Stamp { Dug = dug || watered, Watered = watered, Own = own, HasCrop = crop, Ripe = ripe, CropIndex = idx, CropId = crop ? 7 : 0 };

    public static void Run()
    {
        // RG1: the start formula — the five live-run presses (k=2, to even at .5), odd sizes centred, k=4 starts even
        {
            var cases = new (int2 t, int k, int2 s)[] {
                (new int2(-81, 36), 2, new int2(-82, 36)), (new int2(-81, 35), 2, new int2(-82, 34)), (new int2(-80, 35), 2, new int2(-80, 34)),
                (new int2(-81, 38), 2, new int2(-82, 38)), (new int2(-83, 37), 2, new int2(-84, 36)),
                (new int2(5, 5), 1, new int2(5, 5)), (new int2(5, 5), 3, new int2(4, 4)), (new int2(5, 5), 5, new int2(3, 3)),
                (new int2(4, 4), 4, new int2(2, 2)), (new int2(5, 5), 4, new int2(4, 4)), (new int2(-3, 2), 2, new int2(-4, 2)) };
            int ok = 0; string bad = "";
            foreach (var c in cases) { var got = AIFarmRange.Start((float2)c.t, c.k); if (got.Equals(c.s)) ok++; else bad += $" ({c.t.x},{c.t.y})k{c.k}->({got.x},{got.y})"; }
            bool inside = true;
            foreach (var c in cases) inside &= AIFarmRange.Inside(AIFarmRange.Start((float2)c.t, c.k), c.k, c.t);
            Program.Check(ok == cases.Length && inside, $"RG1. Start: the five live-run 2x2 presses, odd sizes centred, 4x4 even starts; the aimed tile inside ({ok}/{cases.Length}{bad})");
        }
        // RG2: AimFor gives the start exactly, for every size and many starts
        {
            var r = new Random(3); int n = 0, ok = 0;
            for (int k = 1; k <= 5; k++) for (int i = 0; i < 50; i++) { var s = new int2(r.Next(-200, 200), r.Next(-200, 200)); n++; if (AIFarmRange.Start(AIFarmRange.AimFor(s, k), k).Equals(s)) ok++; }
            var tiles = AIFarmRange.Tiles(new int2(2, 3), 2);
            Program.Check(ok == n && tiles.Count == 4 && tiles[0].Equals(new int2(2, 3)) && tiles[1].Equals(new int2(2, 4)) && tiles[3].Equals(new int2(3, 4)),
                $"RG2. AimFor(s,k) -> Start = s ({ok}/{n}); Tiles x-major");
        }
        // RG3: the hoe's one action per press, in the game's order
        {
            var H = AIFarmRange.Hoe.Harvest; var D = AIFarmRange.Hoe.DigUp; var U = AIFarmRange.Hoe.UnripeHarm; var G = AIFarmRange.Hoe.HoeGround; var F = AIFarmRange.Hoe.Flatten; var N = AIFarmRange.Hoe.None;
            bool ok = AIFarmRange.PredictHoe(A(C(ground: true), C(dug: true, crop: true, ripe: true), C(nonGround: true))) == H
                && AIFarmRange.PredictHoe(A(C(dug: true, crop: true, ripe: true), C(dug: true, crop: true))) == H          // ripe + unripe: harvest (the unripe one stays)
                && AIFarmRange.PredictHoe(A(C(ground: true), C(nonGround: true))) == D
                && AIFarmRange.PredictHoe(A(C(nonGround: true), C(dug: true, crop: true))) == D
                && AIFarmRange.PredictHoe(A(C(dug: true, crop: true), C(dug: true))) == U
                && AIFarmRange.PredictHoe(A(C(dug: true, crop: true), C(ground: true))) == U
                && AIFarmRange.PredictHoe(A(C(ground: true), C(dug: true), C())) == G
                && AIFarmRange.PredictHoe(A(C(dug: true), C(wet: true))) == F
                && AIFarmRange.PredictHoe(A(C(), C())) == N;
            Program.Check(ok, "RG3. PredictHoe: ripe -> harvest; else floor-like -> dig up; else unripe -> unripe harm; else ground -> hoe; else all dug -> flatten; else none");
        }
        // RG4: the water can and the seeder
        {
            bool ok = AIFarmRange.PredictCan(A(C(dug: true), C(rem: true)), true) == AIFarmRange.Can.Remove
                && AIFarmRange.PredictCan(A(C(dug: true), C(rem: true)), false) == AIFarmRange.Can.None
                && AIFarmRange.PredictCan(A(C(dug: true), C(water: true)), true) == AIFarmRange.Can.Water
                && AIFarmRange.PredictCan(A(C(wet: true), C(water: true)), true) == AIFarmRange.Can.Fill
                && AIFarmRange.PredictCan(A(C(dug: true), C(water: true)), false) == AIFarmRange.Can.Fill
                && AIFarmRange.PredictCan(A(C(wet: true), C(ground: true)), true) == AIFarmRange.Can.None
                && AIFarmRange.PredictSeed(A(C(dug: true), C(wet: true), C(dug: true, crop: true), C(ground: true))) == 2;
            Program.Check(ok, "RG4. PredictCan: removable first (with water), dry dug -> water, water -> fill, else none; PredictSeed counts empty dug/watered");
        }
        // RG5: Diff — each change kind, harms, a crop that grew into the next object is not 'unripe gone'
        {
            var b = A(C(ground: true), C(dug: true), C(dug: true), C(dug: true, crop: true, ripe: true, idx: 4, ver: 1), C(dug: true, crop: true, idx: 5, ver: 1), C(dug: true, crop: true, idx: 6, ver: 1), C(nonGround: true), C(rem: true), C(wet: true));
            var a = A(C(dug: true), C(wet: true), C(dug: true, crop: true, idx: 9, ver: 1), C(dug: true), C(dug: true), C(dug: true, crop: true, idx: 8, ver: 1), C(ground: true), C(), C());
            var r = AIFarmRange.Diff(b, a);
            bool ok = Same(r.Dug, 0) && Same(r.Watered, 1) && Same(r.Planted, 2) && Same(r.Harvested, 3) && Same(r.UnripeGone, 4) && r.Flattened.Contains(8) && Same(r.Flattened, 8)
                && Same(r.FloorRemoved, 6) && Same(r.WaterRemoved, 7) && r.Bad && r.Any && !r.UnripeGone.Contains(5);
            var none = AIFarmRange.Diff(b, b);
            Program.Check(ok && !none.Any && !none.Bad && AIFarmRange.Diff(null, a).Dug.Count == 0,
                "RG5. Diff: dug, watered, planted, harvested (ripe gone), unripe gone (not when it grew into the next object), flattened, floor removed, removed by water; no change -> nothing");
        }
        // RG9 (farmrange 5, L3·L7·L5): removed by water and ground slime gone warn, not harm; the harm kinds without tiles
        {
            var slime = C(nonGround: true); slime.Slime = true;
            var rem = C(rem: true); rem.RemovableId = 1234;
            var r1 = AIFarmRange.Diff(A(slime, rem), A(C(ground: true), C()));
            var r2 = AIFarmRange.Diff(A(C(nonGround: true), C(dug: true), C(dug: true, crop: true, idx: 2)), A(C(ground: true), C(), C(dug: true)));
            bool ok = !r1.Bad && r1.Warn && Same(r1.SlimeGone, 0) && r1.FloorRemoved.Count == 0 && Same(r1.WaterRemoved, 1) && r1.WaterRemovedIds.Count == 1 && r1.WaterRemovedIds[0] == 1234
                && r2.Bad && !r2.Warn && r2.BadKinds() == "바닥 캐냄·평평하게·덜 자란 작물 사라짐" && r1.BadKinds() == "";
            Program.Check(ok, $"RG9. ground slime gone and removed by water warn only; BadKinds names the harm kinds without tiles ('{r2.BadKinds()}')");
        }
        // RG10 (farmrange 5, L2): Taken keeps only this press's kind — a hoe press harvested or dug (one action per press),
        // a can watered, a seeder planted; nothing when the press did no work
        {
            var mix = new AIFarmRange.Result(); mix.Dug.Add(1); mix.Harvested.Add(2); mix.Watered.Add(3); mix.Planted.Add(4);
            var dugOnly = new AIFarmRange.Result(); dugOnly.Dug.Add(1); dugOnly.Watered.Add(3);
            var th = AIFarmRange.Taken(mix, "hoe", false); var td = AIFarmRange.Taken(dugOnly, "hoe", false);
            var tw = AIFarmRange.Taken(mix, "water", false); var tp = AIFarmRange.Taken(mix, "plant", true);
            var onlyDug = new AIFarmRange.Result(); onlyDug.Dug.Add(1);
            var tn = AIFarmRange.Taken(onlyDug, "water", false);   // a can press that watered nothing took nothing
            bool ok = Same(th.Harvested, 2) && th.Dug.Count == 0 && th.Watered.Count == 0 && Same(td.Dug, 1) && td.Watered.Count == 0
                && Same(tw.Watered, 3) && tw.Harvested.Count == 0 && Same(tp.Planted, 4) && tp.Dug.Count == 0 && !tn.Any
                && Same(AIFarmRange.Taken(mix, "harvest", false).Harvested, 2);
            Program.Check(ok, "RG10. Taken: hoe/harvest -> the harvest if any else the dig; water -> watered; seeder -> planted; no work -> nothing");
        }
        // RG11 (farmrange 6, base14e 803/255): the life list's growing 'where' options are cut to the nearest ones, so with
        // the fixed entries the list stays under the API's 255 whatever the world remembers
        {
            string f = System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.cs");
            string src = System.IO.File.Exists(f) ? System.IO.File.ReadAllText(f) : "";
            bool ok = src.Contains("public const int MaxTileOptions = 60, MaxRememberedOptions = 12;")
                && src.Contains("var near = Nearest(eligible, o.pos, MaxTileOptions);")
                && src.Contains("var nearPlots = Nearest(farPlots, o.pos, MaxRememberedOptions);")
                && src.Contains("var nearWater = Nearest(farWater, o.pos, MaxRememberedOptions);")
                && !src.Contains("if (request.Mode == \"fill\") foreach (var tile in S.water.Keys) if (!AIVision.CanSee(o.pos, tile)) result.Add(")
                && 60 + 2 * 12 + 8 < 255;
            Program.Check(ok, "RG11. AIFarm.cs: the 'tiles' list (60), remembered plots and remembered water (12 each) cut to the nearest; the cut told as a fact");
        }
        // RG6: DidWork per act
        {
            var dug = new AIFarmRange.Result(); dug.Dug.Add(0);
            var har = new AIFarmRange.Result(); har.Harvested.Add(0);
            var wet = new AIFarmRange.Result(); wet.Watered.Add(0);
            var pl = new AIFarmRange.Result(); pl.Planted.Add(0);
            var floor = new AIFarmRange.Result(); floor.FloorRemoved.Add(0);
            bool ok = AIFarmRange.DidWork(dug, "hoe", false) && AIFarmRange.DidWork(har, "hoe", false) && AIFarmRange.DidWork(har, "harvest", false)
                && AIFarmRange.DidWork(wet, "water", false) && !AIFarmRange.DidWork(dug, "water", false)
                && AIFarmRange.DidWork(pl, "plant", true) && !AIFarmRange.DidWork(pl, "plant", false) && !AIFarmRange.DidWork(floor, "hoe", false)
                && !AIFarmRange.DidWork(wet, "fill", false) && !AIFarmRange.DidWork(null, "hoe", false);
            Program.Check(ok, "RG6. DidWork: hoe/harvest = dug or harvested, water = watered, seeder = planted, fill = never, a harm alone is no work");
        }
        // RG7: the tool size (EquipmentSlot.GetTileSizeFromVariation)
        {
            // farmflow C3: the function moved to Core AIToolSize.Size
            bool ok = AIToolSize.Size(2, true, 1) == 2 && AIToolSize.Size(2, true, 0) == 1 && AIToolSize.Size(5, true, 9) == 5 && AIToolSize.Size(5, true, 2) == 3
                && AIToolSize.Size(1, false, 0) == 1 && AIToolSize.Size(2, false, 0) == 2 && AIToolSize.Size(3, true, 254) == 3 && AIToolSize.Size(0, true, 0) == 1;
            Program.Check(ok, "RG7. Size: min(var, max-1)+1 when resizable, the prefab size when not, 254 (not set) -> max");
        }
        // RG8: Judge with what a press did: watered, harvested, planted are this run's work; unexplained changes are not
        {
            var A1 = AIFarmHoeRule.Verdict.ThisRun; var Ch = AIFarmHoeRule.Verdict.Changed;
            bool ok = AIFarmHoeRule.Judge(S(dug: true), S(watered: true), new AIFarmHoeRule.ByRun { Watered = true }) == A1
                && AIFarmHoeRule.Judge(S(dug: true), S(watered: true), new AIFarmHoeRule.ByRun()) == Ch
                && AIFarmHoeRule.Judge(S(dug: true, crop: true, ripe: true, idx: 3), S(dug: true), new AIFarmHoeRule.ByRun { Harvested = true }) == A1
                && AIFarmHoeRule.Judge(S(dug: true, crop: true, idx: 3), S(dug: true), new AIFarmHoeRule.ByRun { Harvested = true }) == Ch      // an unripe one gone: never this run's work
                && AIFarmHoeRule.Judge(S(dug: true), S(dug: true, crop: true, idx: 4), new AIFarmHoeRule.ByRun { Planted = true }) == A1
                && AIFarmHoeRule.Judge(S(dug: true), S(dug: true, crop: true, idx: 4), new AIFarmHoeRule.ByRun { Watered = true }) == Ch
                && AIFarmHoeRule.Judge(S(), S(dug: true, own: true), new AIFarmHoeRule.ByRun { Dug = true, Own = true }) == A1
                && AIFarmHoeRule.Judge(S(), S(own: true), new AIFarmHoeRule.ByRun { Dug = true, Own = true }) == Ch;                          // own alone is no work
            Program.Check(ok, "RG8. Judge(ByRun): watered/harvested(ripe)/planted by a press of this run -> this run's work; unexplained or unripe-gone -> changed; own alone -> changed");
        }
        RG12(); RG13(); RG14(); RG15();
    }

    // ---- farmflow C4 (2026-11-15, farmrange-design-34.md 3.1-3.3 / 4.2 / 7절 C4) ----
    static AIFarmRange.Cell G(bool decor = false, bool obj = false) => new AIFarmRange.Cell { Ground = true, Decor = decor, Object = obj };
    static AIFarmRange.Cell D(bool wet = false, bool decor = false) => new AIFarmRange.Cell { Dug = true, Watered = wet, Decor = decor };
    static AIFarmRange.Cell Rail() => new AIFarmRange.Cell { NonGround = true, Rail = true };
    static AIFarmRange.Cell Fl() => new AIFarmRange.Cell { NonGround = true };
    static AIFarmRange.Cell Crop(bool ripe, bool root = false) => new AIFarmRange.Cell { Dug = true, HasCrop = true, Ripe = ripe, RootPlant = root, CropId = 7 };
    static readonly AIFarmRange.JudgeCtx Free = new AIFarmRange.JudgeCtx { Left = -1, HasWater = true };
    static AIFarmRange.Verdict J(AIFarmRange.Purpose p, AIFarmRange.JudgeCtx x, params AIFarmRange.Cell[] c) => AIFarmRange.Judge(p, c, new int2(0, 0), (int)Math.Round(Math.Sqrt(c.Length)), x);

    // RG12: the cell kinds and the two readings (design 3.1 / 3.2): a rail and a diggable object -> DIG_UP (the harm words);
    // an immune start -> no target; D3 + a decorated G: narrow Flatten (blocked), G3 + a decorated G: both hoe (gain 3); an
    // object over ground blocks a hoe area
    static void RG12()
    {
        var H = AIFarmRange.Purpose.Hoe;
        var rail = A(G(), G(), Rail(), G());
        var obj = A(G(), G(), G(), new AIFarmRange.Cell { Ground = true, DigObject = true });
        var imm = A(new AIFarmRange.Cell { Ground = true, Immune = true }, G(), G(), G());
        var immOther = A(G(), G(), G(), new AIFarmRange.Cell { Ground = true, Immune = true });
        var d3 = A(D(), D(), D(), G(decor: true));
        var g3 = A(G(), G(), G(), G(decor: true));
        var ob = A(G(), G(), G(), G(obj: true));
        var at = new List<int>();
        bool kinds = AIFarmRange.PredictHoe(rail) == AIFarmRange.Hoe.DigUp && AIFarmRange.HoeHarm(rail, at) == "레일 떼어냄" && Same(at, 2)
            && AIFarmRange.PredictHoe(obj) == AIFarmRange.Hoe.DigUp && AIFarmRange.HoeHarm(obj) == "물체 부숨"
            && AIFarmRange.PredictHoe(imm) == AIFarmRange.Hoe.None && AIFarmRange.PredictHoe(immOther) == AIFarmRange.Hoe.HoeGround
            && AIFarmRange.Floor(Fl()) && !AIFarmRange.Floor(Rail()) && !AIFarmRange.Floor(new AIFarmRange.Cell { NonGround = true, Slime = true });
        var vRail = J(H, Free, rail); var vImm = J(H, Free, imm); var vImm2 = J(H, Free, immOther);
        var vD3 = J(H, Free, d3); var vG3 = J(H, Free, g3); var vOb = J(H, Free, ob);
        bool readings = AIFarmRange.PredictHoe(d3, false) == AIFarmRange.Hoe.Flatten && AIFarmRange.PredictHoe(d3, true) == AIFarmRange.Hoe.HoeGround
            && !vD3.Ok && vD3.Why == "Flatten (no ground to hoe) if the decoration at (1,1) is no target" && AIFarmRange.HoeHarm(d3) == "평평하게"
            && vG3.Ok && vG3.Gain == 3 && vG3.Action == "HoeGround"
            && !vOb.Ok && vOb.Why == "object over ground (1,1)" && AIFarmRange.PredictHoe(ob, false) == AIFarmRange.Hoe.HoeGround;
        bool blocked = !vRail.Ok && vRail.Why == "DigUp rail (1,0)" && !vImm.Ok && vImm.Why == "None (immune start (0,0))" && !vImm2.Ok && vImm2.Why == "immune (1,1)";
        Program.Check(kinds && readings && blocked, $"RG12. kinds: rail / diggable object -> DigUp ('레일 떼어냄', '물체 부숨'), immune start -> None {kinds}; two readings: D3 + decorated G blocked ('{vD3.Why}'), G3 + decorated G gain {vG3.Gain}, object over ground blocked {readings}; '{vRail.Why}', '{vImm.Why}' {blocked}");
    }

    // RG13: the old prediction is unchanged while the new kinds are not read — PredictHoe(c) = the farmfix B rule (copied
    // here) and HoeHarm's words, on random areas of the old kinds
    static void RG13()
    {
        var r = new Random(13); int n = 0, same = 0;
        for (int i = 0; i < 3000; i++)
        {
            int k = 1 + r.Next(3); var c = new AIFarmRange.Cell[k * k];
            for (int j = 0; j < c.Length; j++)
            {
                int kind = r.Next(7);
                c[j] = kind == 0 ? G() : kind == 1 ? D() : kind == 2 ? D(wet: true) : kind == 3 ? Fl() : kind == 4 ? Crop(r.Next(2) == 0, r.Next(4) == 0)
                    : kind == 5 ? new AIFarmRange.Cell { NonGround = true, Slime = true } : new AIFarmRange.Cell { NonGround = true, Rail = r.Next(2) == 0 };
                if (c[j].Rail) c[j].Rail = false;   // the old read did not set it
            }
            n++;
            if (AIFarmRange.PredictHoe(c) == OldPredict(c) && AIFarmRange.PredictHoe(c, false) == OldPredict(c) && AIFarmRange.HoeHarm(c) == OldHarm(c)) same++;
        }
        Program.Check(same == n, $"RG13. without the new kinds PredictHoe (both readings) and HoeHarm are the farmfix B rule ({same}/{n} random areas)");
    }
    static AIFarmRange.Hoe OldPredict(AIFarmRange.Cell[] c)
    {
        bool ripe = false, nonGround = false, unripe = false, ground = false, dug = false;
        foreach (var x in c)
        {
            bool crop = x.HasCrop && !x.RootPlant;
            if (crop && x.Ripe) ripe = true; if (x.NonGround) nonGround = true; if (crop && !x.Ripe) unripe = true; if (x.Ground) ground = true; if (x.Dug || x.Watered) dug = true;
        }
        return ripe ? AIFarmRange.Hoe.Harvest : nonGround ? AIFarmRange.Hoe.DigUp : unripe ? AIFarmRange.Hoe.UnripeHarm : ground ? AIFarmRange.Hoe.HoeGround : dug ? AIFarmRange.Hoe.Flatten : AIFarmRange.Hoe.None;
    }
    static string OldHarm(AIFarmRange.Cell[] c)
    {
        var a = OldPredict(c); bool flat = a == AIFarmRange.Hoe.Flatten, dig = a == AIFarmRange.Hoe.DigUp || a == AIFarmRange.Hoe.UnripeHarm;
        if (!flat && !dig) return null;
        bool floor = false, unripe = false;
        foreach (var x in c) { if (dig && x.NonGround && !x.Slime) floor = true; if (dig && x.HasCrop && !x.RootPlant && !x.Ripe) unripe = true; }
        if (flat) return "평평하게";
        var k = new List<string>(); if (floor) k.Add("바닥 캐냄"); if (unripe) k.Add("덜 자란 작물 사라짐");
        return k.Count == 0 ? null : string.Join("·", k);
    }

    // RG14: Judge per purpose (design 3.3 with the user's 9.1 answers): hoe — the request's left (4 > 3 blocked), the area,
    // the field (a door's neighbour, an object); harvest — a rail, a floor, a diggable object, an unripe plant blocked (Q2 a),
    // dug ground and a RootPlant fine; water — Remove blocked, over the request fine (Q3); fill — dug ground blocks; seeder —
    // the request's left, a decorated tile not counted; unknown blocks all
    static void RG14()
    {
        var H = AIFarmRange.Purpose.Hoe; var Hv = AIFarmRange.Purpose.Harvest; var W = AIFarmRange.Purpose.Water; var F = AIFarmRange.Purpose.Fill; var Sd = AIFarmRange.Purpose.Seed;
        var g4 = A(G(), G(), G(), G());
        var left3 = new AIFarmRange.JudgeCtx { Left = 3 }; var left4 = new AIFarmRange.JudgeCtx { Left = 4 };
        var area = new AIFarmRange.JudgeCtx { Left = -1, InArea = t => t.x == 0 };
        var door = new AIFarmRange.JudgeCtx { Left = -1, Field = new FallbackField(new[] { new int2(2, 2) }, null) };
        var far = new AIFarmRange.JudgeCtx { Left = -1, Field = new FallbackField(new[] { new int2(3, 3) }, new[] { new int2(5, 5) }) };
        var objF = new FallbackField(null, new[] { new int2(0, 1) });
        var hoeOk = J(H, left4, g4); var hoe3 = J(H, left3, g4); var hoeArea = J(H, area, g4); var hoeDoor = J(H, door, g4); var hoeFar = J(H, far, g4);
        bool hoe = hoeOk.Ok && hoeOk.Gain == 4 && !hoe3.Ok && hoe3.Why == "4 new > 3 left" && !hoeArea.Ok && hoeArea.Why == "outside the area (1,0)"
            && !hoeDoor.Ok && hoeDoor.Why == "not field (1,1): door (2,2)" && hoeFar.Ok && objF.Of(new int2(0, 1)).Kind == FieldKind.NotField && objF.Of(new int2(0, 2)).Kind == FieldKind.Yes
            && J(H, left3, D(), D(), G(), G()).Ok && J(H, left3, D(), D(), G(), G()).Gain == 2;   // dug ground in it stays (HoeSlot 123-131): fits the request
        var hvUnripe = J(Hv, Free, Crop(true), Crop(false), D(), D()); var hvFloor = J(Hv, Free, Crop(true), Fl(), D(), D()); var hvRail = J(Hv, Free, Crop(true), D(), Rail(), D());
        var hvObj = J(Hv, Free, Crop(true), D(), D(), new AIFarmRange.Cell { DigObject = true }); var hvOk = J(Hv, Free, Crop(true), Crop(true), D(), Crop(true, root: true));
        var hvNone = J(Hv, Free, D(), D(), D(), D());
        bool harvest = !hvUnripe.Ok && hvUnripe.Why == "unripe (0,1)" && !hvFloor.Ok && hvFloor.Why == "floor (0,1)" && !hvRail.Ok && hvRail.Why == "rail (1,0)"
            && !hvObj.Ok && hvObj.Why == "object (1,1)" && hvOk.Ok && hvOk.Gain == 2 && !hvNone.Ok && hvNone.Why == "Flatten (no ground to hoe)";
        var rem = new AIFarmRange.Cell { Dug = true, Removable = true };
        var wRem = J(W, Free, D(), rem, D(), D()); var wOk = J(W, Free, D(), D(true), D(), G()); var wDry = J(W, Free, D(true), D(true), G(), G());
        var fWater = J(F, Free, new AIFarmRange.Cell { Water = true }, D(), G(), G()); var fOk = J(F, Free, new AIFarmRange.Cell { Water = true });
        bool can = !wRem.Ok && wRem.Why == "Remove (0,1)" && wOk.Ok && wOk.Gain == 2 && !wDry.Ok && !fWater.Ok && fWater.Why == "Water dug ground (0,1)" && fOk.Ok && fOk.Action == "Fill";
        var sOk = J(Sd, left3, D(), D(true), D(decor: true), Crop(false)); var sMany = J(Sd, left3, D(), D(), D(true), D(true));
        bool seed = sOk.Ok && sOk.Gain == 2 && !sMany.Ok && sMany.Why == "4 to sow > 3 left" && J(Sd, Free, D(), D(), D(true), D(true)).Gain == 4;
        var unk = J(W, Free, D(), new AIFarmRange.Cell { Dug = true, Unknown = true }, D(), D());
        bool unknown = !unk.Ok && unk.Why == "unknown (0,1)" && !J(H, Free, G(), new AIFarmRange.Cell { Ground = true, Unknown = true }, G(), G()).Ok;
        Program.Check(hoe && harvest && can && seed && unknown, $"RG14. Judge: hoe left / area / door field {hoe}; harvest blocks rail / floor / object / unripe (Q2 a) {harvest}; water Remove blocked, fill not over dug ground {can}; seeder within the request {seed}; unknown blocks {unknown}");
    }

    // RG15: the planning square and its slices — every k's area at t lies in Box(t, max), a slice is the area read directly
    static void RG15()
    {
        var r = new Random(15); bool ok = true;
        for (int i = 0; i < 400 && ok; i++)
        {
            var t = new int2(r.Next(-50, 50), r.Next(-50, 50)); int max = 1 + r.Next(5);
            AIFarmSizer.Box(t, max, out var s0, out int side);
            var box = new AIFarmRange.Cell[side * side];
            for (int x = 0; x < side; x++) for (int y = 0; y < side; y++) box[x * side + y] = new AIFarmRange.Cell { CropIndex = (s0.x + x) * 1000 + (s0.y + y) };
            ok &= side <= max;
            for (int k = 1; k <= max; k++)
            {
                var s = AIFarmRange.Start((float2)t, k); var sl = AIFarmRange.Slice(box, s0, side, s, k); var tiles = AIFarmRange.Tiles(s, k);
                ok &= sl != null && sl.Length == k * k;
                for (int j = 0; ok && j < tiles.Count; j++) ok &= sl[j].CropIndex == tiles[j].x * 1000 + tiles[j].y;
            }
        }
        Program.Check(ok, "RG15. AIFarmSizer.Box holds every size's area (side <= max), Slice = the area read directly (x-major)");
    }
    static bool Same(List<int> l, params int[] want)
    {
        if (l.Count != want.Length) return false;
        for (int i = 0; i < want.Length; i++) if (l[i] != want[i]) return false;
        return true;
    }
}
