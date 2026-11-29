// merge-search-tests `crossfill` C10 (crossfill2 F1·F2, 실기 3 P1:2410→2416·DL:412; 검수5 I1·M3) — built only when the tree's TunnelPlan has
// RetreatWalk (MergeSearchTests.csproj; an older tree, e.g. the old commit of a compare, builds CrossFillCheck without it).
// A far retreat point (65 tiles west) past a water band 3 wide, the start's ground shut round (a pocket, the live arena: gE closed). The retreat
// options' rules run on the real plans (the option's OpenPlanC order: the dig plan, then walk-only when it is not open; TunnelPlan.RetreatWalk with
// the walk-only plan; the walk's own body plans as RetreatSkill.OldLeg asks them):
//   far leg on: the walk-only leg ends at the band (ShutLeg) and the search has no old edge gate — no open way for the walking retreat (WalkOpen)
//   unless the home map has one; the dig plan fills the band (fills, no wall) — the fill retreat is offered (FillRetreat). The old rule (any plan =
//   an open way) took the pocket's leg and, its estimated rest shorter, offered no fill retreat (the live case). The band open: the leg reaches the
//   window's edge — an open way. Far leg off: no leg into the pocket at all (no walking option, as before), the fill retreat offered.
//   C10b the live arena's 3-high box (y −1..1): the front gate is an inner tile (Side 1, its four neighbours settled — the live (39,−33)), no old
//   edge gate — as the 1-high pocket: no walking option, the fill retreat.
//   C10c 검수5 I1: the pocket with a side way to the window's edge (a corridor north): far leg on, the leg to the band is a ShutLeg whose search has
//   the old edge gate — the walking retreat takes that old edge leg (RetreatWalk, the body walk too), as far leg off offers it.
using System;
using System.Collections.Generic;
using Unity.Mathematics;

public static partial class CrossFillCheck
{
    static partial void RetreatPocket()
    {
        void Pocket(bool water, bool tall = false, bool north = false)
        {
            Sim.Map = new Dictionary<int2, SimCell>(); Sim.Breakables = new Dictionary<int2, (int, int, ObjectID, int, int)>(); Sim.Gen = null;
            Sim.Walls = new Dictionary<int, (bool, int, int, ObjectID)> { [1] = (true, 10, 0, ObjectID.DirtWall) };
            Sim.Roots = new Dictionary<int, (bool, int, int, ObjectID)>(); Sim.Explosive = new HashSet<ObjectID>();
            Sim.ThrowAt = null; Sim.ThrowAlways = false; Sim.Reads.Clear(); Sim.EdgeAsks.Clear(); Sim.PlaceLog.Clear();
            Sim.ViewRadius = 200f; Sim.EdgeActive = false; Sim.Effect = 0; Sim.Pos = new float3(5, 0, 0);
            for (int x = -70; x <= 50; x++)
                for (int y = -45; y <= 45; y++)
                {
                    var c = new SimCell { Kind = K.Wall, Tileset = 9, Mem = true, Map = AITravel.MapWalk };   // (tileset 9: no wall data — shut)
                    bool row = tall ? y >= -1 && y <= 1 : y == 0;
                    if (row && x <= 10) c.Kind = water && x >= -6 && x <= -4 ? K.Water : K.Open;
                    if (north && x == 8 && y >= 0) c.Kind = K.Open;   // C10c: a corridor north past the window's edge (y 40)
                    Sim.Map[new int2(x, y)] = c;
                }
        }
        var rt = new int2(-60, 0);
        var two = new List<Program.Ask> { new Program.Ask { T = rt, Damage = -1 }, new Program.Ask { T = rt, Damage = -1, WalkOnly = true } };
        // the option's plans: (the dig plan, OpenPlanC's answer, the walking plan after RetreatWalk)
        (TunnelPlan dig, TunnelPlan open, TunnelPlan walk) Option(bool farLeg, bool water, bool tall = false, bool north = false)
        {
            Pocket(water, tall, north); AITunnel.PlanBatch.FarLegNew = farLeg;
            var p = Plans(two, Caps(null, Dirt200), true, false, out _);
            AITunnel.PlanBatch.FarLegNew = false;
            var d = p[0].plan; var o = d != null && d.Open ? d : p[1].plan;
            return (d, o, TunnelPlan.RetreatWalk(o, () => p[1].plan));
        }
        TunnelPlan BodyWalk(bool farLeg)
        {
            AITunnel.PlanBatch.FarLegNew = farLeg; AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => Caps(null, Dirt200);
            var j = AITunnel.BeginBodyPlan(Program.Server, Program.Player, Sim.Pos, rt, -1, false, false, true);
            while (!j.Step(32)) { }
            AITunnel.PlanBatch.FillCapsFor = null; AITunnel.PlanBatch.FarLegNew = false;
            return j.Result;
        }
        bool FillOpt((TunnelPlan dig, TunnelPlan open, TunnelPlan walk) o) { bool w = TunnelPlan.WalkOpen(o.walk, false); return TunnelPlan.FillRetreat(o.dig?.RetreatLeg, w ? o.walk : null); }
        var on = Option(true, true);
        AITunnel.PlanBatch.FarLegNew = true; var bodyDig = Body(rt, Caps(null, Dirt200)); AITunnel.PlanBatch.FarLegNew = false;
        var bodyWalk = BodyWalk(true);
        bool okOn = on.open != null && on.open.partial && on.open.gateFront && on.open.Open && on.open.ShutLeg && math.all(on.open.gate == new int2(-3, 0))
            && on.open.edgeLeg == null && ReferenceEquals(on.walk, on.open)   // (검수5 I1: no old edge gate — the pocket's leg stays)
            && !TunnelPlan.WalkOpen(on.walk, false) && TunnelPlan.WalkOpen(on.walk, true)
            && on.dig != null && on.dig.fills.Count == 3 && on.dig.walls.Count == 0 && !on.dig.ShutLeg && TunnelPlan.FillRetreat(on.dig, null) && FillOpt(on)
            && !TunnelPlan.FillRetreat(on.dig, on.open)   // (the old rule: the pocket's leg as the open way, no fill retreat — the live case)
            && bodyDig.Result != null && !bodyDig.Result.Open && bodyWalk != null && bodyWalk.ShutLeg && math.all(bodyWalk.gate == on.open.gate) && ReferenceEquals(TunnelPlan.RetreatWalk(bodyWalk, null), bodyWalk);
        if (!okOn) Fail($"C10 far leg on, pocket: open {(on.open == null ? "none" : $"gate ({on.open.gate.x},{on.open.gate.y}) front {on.open.gateFront} shut {on.open.ShutLeg} open {on.open.Open} edge leg {on.open.edgeLeg != null}")}, dig {(on.dig == null ? "none" : $"fills {on.dig.fills.Count} walls {on.dig.walls.Count} shut {on.dig.ShutLeg}")}, body walk {(bodyWalk == null ? "none" : $"shut {bodyWalk.ShutLeg}")}");
        var band = Option(true, false);
        bool okBand = band.open != null && band.open.Open && band.open.partial && !band.open.ShutLeg && ReferenceEquals(band.walk, band.open) && TunnelPlan.WalkOpen(band.walk, false) && !FillOpt(band);
        if (!okBand) Fail($"C10 far leg on, no band: {(band.open == null ? "no open way" : $"gate ({band.open.gate.x},{band.open.gate.y}) front {band.open.gateFront} edge {band.open.FrontAtEdge} shut {band.open.ShutLeg}")}");
        var off = Option(false, true); var offWalk = BodyWalk(false);
        bool okOff = off.open == null && off.walk == null && !TunnelPlan.WalkOpen(off.walk, false) && off.dig != null && !off.dig.ShutLeg && ReferenceEquals(off.dig.RetreatLeg, off.dig) && TunnelPlan.FillRetreat(off.dig, null) && offWalk == null;
        if (!okOff) Fail($"C10 far leg off, pocket: open {(off.open == null ? "none" : $"gate ({off.open.gate.x},{off.open.gate.y})")}, dig {(off.dig == null ? "none" : $"fills {off.dig.fills.Count} shut {off.dig.ShutLeg}")}, body walk {(offWalk == null ? "none" : "a leg")}");
        Console.WriteLine($"C10 retreat past water from a pocket: far leg on — walk leg {on.open?.path.Count} tiles to ({on.open?.gate.x},{on.open?.gate.y}) ShutLeg {on.open?.ShutLeg}, old edge leg {on.open?.edgeLeg != null}, walking option {TunnelPlan.WalkOpen(on.walk, false)} (home map ready: {TunnelPlan.WalkOpen(on.walk, true)}), fill option {FillOpt(on)} ({on.dig?.fills.Count} fills, {on.dig?.EstimatedSeconds:F0} s against the leg's {on.open?.EstimatedSeconds:F0} s; old rule fill option {TunnelPlan.FillRetreat(on.dig, on.open)}); band open — walking option {TunnelPlan.WalkOpen(band.walk, false)}; far leg off — walking option {TunnelPlan.WalkOpen(off.walk, false)}, fill option {TunnelPlan.FillRetreat(off.dig, null)}");

        // C10b: the live arena's 3-high box — an inner front gate (Side 1), no old edge gate
        var tall = Option(true, true, true); var tallOff = Option(false, true, true);
        bool okTall = tall.open != null && tall.open.ShutLeg && tall.open.edgeLeg == null && ReferenceEquals(tall.walk, tall.open) && !TunnelPlan.WalkOpen(tall.walk, false) && FillOpt(tall)
            && tall.open.FarNote(false).Contains($"아는 길 없음({tall.open.frontWords}") && tallOff.walk == null && FillOpt(tallOff);
        if (!okTall) Fail($"C10b far leg on, 3-high box: open {(tall.open == null ? "none" : $"gate ({tall.open.gate.x},{tall.open.gate.y}) shut {tall.open.ShutLeg} edge leg {tall.open.edgeLeg != null}")}, walking {TunnelPlan.WalkOpen(tall.walk, false)}, fill {FillOpt(tall)}; off walking {tallOff.walk != null}, fill {FillOpt(tallOff)}");
        Console.WriteLine($"C10b the live 3-high box: far leg on — gate ({tall.open?.gate.x},{tall.open?.gate.y}) ShutLeg {tall.open?.ShutLeg}, old edge leg {tall.open?.edgeLeg != null}, walking option {TunnelPlan.WalkOpen(tall.walk, false)}, fill option {FillOpt(tall)}, blocks words 열린 길 없음(아는 땅 끝 ({tall.walk?.gate.x},{tall.walk?.gate.y})에서 막힘: {tall.walk?.frontWords}); far leg off — walking option {TunnelPlan.WalkOpen(tallOff.walk, false)}, fill option {FillOpt(tallOff)}");

        // C10c (검수5 I1): a pocket with a corridor north past the window's edge — the old edge leg kept beside the ShutLeg and walked
        var side = Option(true, true, false, true); var sideOff = Option(false, true, false, true);
        Pocket(true, false, true); var sideBody = BodyWalk(true); var sideBodyLeg = TunnelPlan.RetreatWalk(sideBody, null);
        Pocket(true, false, true); var sideBodyOff = BodyWalk(false);
        bool okSide = side.open != null && side.open.ShutLeg && side.open.edgeLeg != null && ReferenceEquals(side.walk, side.open.edgeLeg) && side.walk.shutEdge && !side.walk.ShutLeg && side.walk.Open
            && TunnelPlan.WalkOpen(side.walk, false) && sideOff.walk != null && TunnelPlan.WalkOpen(sideOff.walk, false)
            && math.all(side.walk.gate == sideOff.walk.gate) && side.walk.path.Count == sideOff.walk.path.Count && side.walk.estRestTiles == sideOff.walk.estRestTiles   // (far leg off's leg)
            && side.walk.FarNote(false).Contains($"목표 쪽 아는 땅 끝 ({side.open.front.Tile.x},{side.open.front.Tile.y})은 막다른 곳")
            && sideBody != null && sideBody.ShutLeg && sideBodyLeg != null && sideBodyLeg.shutEdge && sideBodyOff != null && math.all(sideBodyLeg.gate == sideBodyOff.gate);
        if (!okSide) Fail($"C10c far leg on, pocket with a way north: open {(side.open == null ? "none" : $"gate ({side.open.gate.x},{side.open.gate.y}) shut {side.open.ShutLeg} edge leg {(side.open.edgeLeg == null ? "none" : $"({side.open.edgeLeg.gate.x},{side.open.edgeLeg.gate.y}) {side.open.edgeLeg.path.Count} tiles")}")}, walk {(side.walk == null ? "none" : $"({side.walk.gate.x},{side.walk.gate.y}) shutEdge {side.walk.shutEdge}")}; off {(sideOff.walk == null ? "none" : $"({sideOff.walk.gate.x},{sideOff.walk.gate.y}) {sideOff.walk.path.Count} tiles")}; body {(sideBodyLeg == null ? "none" : $"({sideBodyLeg.gate.x},{sideBodyLeg.gate.y}) shutEdge {sideBodyLeg.shutEdge}")}");
        Console.WriteLine($"C10c a pocket with a way north: far leg on — front gate ({side.open?.gate.x},{side.open?.gate.y}) ShutLeg {side.open?.ShutLeg}, walking option {TunnelPlan.WalkOpen(side.walk, false)} by the old edge leg {side.walk?.path.Count} tiles to ({side.walk?.gate.x},{side.walk?.gate.y}) (body walk to ({sideBodyLeg?.gate.x},{sideBodyLeg?.gate.y})), fill option {FillOpt(side)}; far leg off — walking option {TunnelPlan.WalkOpen(sideOff.walk, false)} {sideOff.walk?.path.Count} tiles to ({sideOff.walk?.gate.x},{sideOff.walk?.gate.y}), fill option {FillOpt(sideOff)}");
    }
}
