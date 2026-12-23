// CMY: the dodge of a melee wind-up whose end is known (Core/AICombatMany.cs StrikePick) — by where each way ends when the wind-up is over.
// The scene of the live run (CavelingBrute): 1.33 tiles from it, 0.56 s left, its zone 3.30 tiles (3.60 while it attacks: the area, zone + 0.3).
using System;
using System.Collections.Generic;

public static partial class CombatManyTests
{
    // me at (0, 0), the brute 1.33 tiles north in its wind-up; `around` puts idle enemies on the ways back and aside
    static List<ManyThreat> StrikeScene(bool around)
    {
        var b = Melee(1, 0f, 1.33f, 0f, 0f, 4.8f, 3.30f);
        b.Hazard = true; b.HitIn = 0.76f; b.HitInConfirmed = true; b.StrikeIn = 0.56f;
        b.PreferX = 0f; b.PreferY = -1.33f; b.Need = 2.27f; b.AreaX = 0f; b.AreaY = 1.33f; b.AreaR = 3.60f;
        var l = new List<ManyThreat> { b, Idle(2, 0f, -2.2f) };
        if (around) { l.Add(Idle(3, 2.2f, 0f)); l.Add(Idle(4, -2.2f, 0f)); }
        return l;
    }
    static ManyThreat Idle(int id, float x, float y) { var t = Melee(id, x, y, 0f, 0f, 4.8f, 1.7f); t.AreaX = x; t.AreaY = y; t.AreaR = 1.7f; return t; }
    static float EndFrom(List<ManyThreat> t, float dx, float dy, float walk, CombatGround g)
    { AICombatMany.EndsOutside(0f, 0f, dx, dy, walk, AICombatMany.WalkSeconds(t[0].StrikeIn, 0f, P), g, t[0].X, t[0].Y, t[0].Zone, out float d); return d; }

    static void Strike()
    {
        var open = Ground(0f, 0f, (x, y) => false);
        // the live scene: every way but those past the brute runs through another's zone
        var t = StrikeScene(true);
        AICombatMany.DodgePick(0f, 0f, t, 0, open, P, out float ox, out float oy, out bool oForced, out string oPick);
        AICombatMany.DodgePick(0f, 0f, t, 0, open, P, out float nx, out float ny, out bool nForced, out string nPick, 5.7f);
        float od = EndFrom(t, ox, oy, 5.7f, open), nd = EndFrom(t, nx, ny, 5.7f, open);
        // only the way straight back is taken: the first clean way that still ends outside
        var s = StrikeScene(false);
        AICombatMany.DodgePick(0f, 0f, s, 0, open, P, out float sx, out float sy, out bool sForced, out string sPick, 5.7f);
        float sd = EndFrom(s, sx, sy, 5.7f, open);
        Program.Check(oy > 0.9f && !oForced && od < 2f && nd >= 3.30f && ny < -0.38f && nForced && sd >= 3.60f && sy < -0.38f && !sForced,
            $"CMY strike M1: dist 1.33, 0.56 s left, zone 3.30 — the ways' order '{oPick}' ends {od:F2} from it, by the end '{nPick}' {nd:F2} (forced: through an idle one's zone); one behind me only '{sPick}' {sd:F2}");

        // too slow to get out: the farthest; another that attacks on that way: a way clear of it
        AICombatMany.DodgePick(0f, 0f, t, 0, open, P, out float fx, out float fy, out bool fForced, out string fPick, 3.42f);
        float fd = EndFrom(t, fx, fy, 3.42f, open);
        var t2 = StrikeScene(true); var a = t2[1]; a.StrikeIn = 0.3f; t2[1] = a;
        AICombatMany.DodgePick(0f, 0f, t2, 0, open, P, out float gx, out float gy, out bool gForced, out string gPick, 3.42f);
        Program.Check(fForced && fy < -0.999f && fd > 3f && fd < 3.30f && gForced && Math.Abs(gx) > 0.9f && gy < -0.3f,
            $"CMY strike M2: walk 3.42 — every way ends inside: the farthest '{fPick}' {fd:F2}; the one behind attacks too: '{gPick}' ({gx:F2},{gy:F2})");

        // the end not known: the order of before
        bool same = true;
        for (int k = 0; k < 3; k++)
        {
            var q = StrikeScene(true); var b = q[0];
            if (k == 0) b.HitInConfirmed = false; else if (k == 1) b.StrikeIn = 0f; else b.StandClear = true;
            q[0] = b;
            AICombatMany.DodgePick(0f, 0f, q, 0, open, P, out float ax, out float ay, out bool af, out string ap);
            AICombatMany.DodgePick(0f, 0f, q, 0, open, P, out float bx, out float by, out bool bf, out string bp, 5.7f);
            var fo = AICombatMany.Frame(new ManyFrameIn { Now = 0f, WalkEff = 5.7f, DodgeWalk = 5.7f, T = q, G = open, InMelee = true, HasMelee = true, SinceSwap = 9f }, new ManyMemory(), P);
            same &= ax == bx && ay == by && af == bf && ap == bp && fo.MoveX == ax && fo.MoveY == ay && !fo.DodgeAsIs;
        }
        // a shot's dodge over a wind-up that does not reach me keeps the shot's own way
        var shot = Melee(1, 0f, 5f, 0f, 0f, 4.8f, 3.30f); shot.Kind = ManyKind.Shooter; shot.HitInConfirmed = true; shot.StrikeIn = 0.4f;
        AICombatMany.ApplyRangeDodgeThreat(ref shot, true, true, false, 1f, 0f);
        Program.Check(same && shot.Hazard && !AICombatMany.StrikeKnown(shot), "CMY strike M3: a hit not confirmed, a wind-up's rest not read, a stand and a shot's dodge — as before");

        // my real speed
        float wet = AICombatMany.RealWalk(-393, 1f, P);
        var slow = Ground(0f, 0f, (x, y) => false, (x, y) => true);
        Program.Check(Math.Abs(AICombatMany.RealWalk(-443, 1f, P) - 3.175f) < 0.01f && Math.Abs(wet - 3.46f) < 0.01f && Math.Abs(AICombatMany.RealWalk(-2000, 1f, P) - 0.57f) < 0.01f
            && Math.Abs(AICombatMany.RealWalk(0, 0.5f, P) - 2.85f) < 0.01f && EndFrom(t, 0f, -1f, wet, slow) == EndFrom(t, 0f, -1f, wet, open)
            && Math.Abs(AICombatMany.WalkSeconds(0.56f, 0.1f, P) - 0.45f) < 1e-3f && Math.Abs(AICombatMany.WalkSeconds(0.56f, 0f, P) - 0.51f) < 1e-3f && AICombatMany.WalkSeconds(0.04f, 0.4f, P) == 0f,
            $"CMY strike M4: 5.7 × the movement effect × the wind-up's slow-down (effect -443: {AICombatMany.RealWalk(-443, 1f, P):F2}, on a slow cell -393: {wet:F2}, the cell not counted again); 0.1 s of a swing takes 0.06 s of the walk");

        // held: no way ends anywhere but here, so none is called clear of it; not read: the measured walk
        var hm = AICombatMany.Frame(new ManyFrameIn { Now = 0f, WalkEff = 5.7f, DodgeWalk = AICombatMany.RealWalk(0, 1f, P, held: true), T = s, G = open, InMelee = true, HasMelee = true, SinceSwap = 9f }, new ManyMemory(), P);
        var nr = AICombatMany.Frame(new ManyFrameIn { Now = 0f, WalkEff = 5.7f, DodgeWalk = -1f, T = s, G = open, InMelee = true, HasMelee = true, SinceSwap = 9f }, new ManyMemory(), P);
        var self = new List<AIHazardStep.NonCombatTellThreat> { Tell(1, 0f, 1.33f, 0.56f, 128), Tell(2, 0f, 1.33f, -1f, 10) };
        Program.Check(AICombatMany.RealWalk(0, 1f, P, held: true) == 0f && hm.Forced && !nr.Forced && nr.MoveX == sx && nr.MoveY == sy
            && AIHazardStep.Remains(0f, 0f, 0f, -1f, 0f, 0f, open, self, P) == 138 && AIHazardStep.Remains(0f, 0f, 0f, -1f, 5.7f, 0f, open, self, P) == 0,
            $"CMY strike M4: snared or stunned I walk 0 and get out of nothing (forced={hm.Forced}); a speed not read is the measured walk's");

        // a way whose first step is shut is not picked; a way that does not move is not picked again until I move
        var south = Ground(0f, 0f, (x, y) => y <= -1);
        AICombatMany.DodgePick(0f, 0f, s, 0, south, P, out float wx, out float wy, out _, out string wPick, 5.7f);
        bool stepOk = south.StepOk(0f, 0f, wx, wy, P.StepLook, out _, out _, out _);
        var cell = Ground(0f, 0f, (x, y) => x != 0 || y != 0);
        AICombatMany.DodgePick(0f, 0f, s, 0, cell, P, out float cx, out float cy, out bool cForced, out _, 5.7f);
        var m = new ManyMemory(); ManyFrameOut first = default, later = default;
        for (int k = 0; k <= 24; k++)
        {
            later = AICombatMany.Frame(new ManyFrameIn { Now = k * 0.05f, WalkEff = 5.7f, DodgeWalk = 5.7f, T = s, G = open, InMelee = true, HasMelee = true, SinceSwap = 9f }, m, P);
            if (k == 0) first = later;
        }
        float dot = first.MoveX * later.MoveX + first.MoveY * later.MoveY;
        var moved = AICombatMany.Frame(new ManyFrameIn { Now = 1.25f, MeX = 0.4f, WalkEff = 5.7f, DodgeWalk = 5.7f, T = s, G = open, InMelee = true, HasMelee = true, SinceSwap = 9f }, m, P);
        Program.Check(stepOk && Math.Abs(wx) > 0.9f && first.DodgeAsIs && later.Stuck && dot < 0.95f && !moved.Stuck && m.DodgeShut == 0 && (cForced || cx * cx + cy * cy > 0f),
            $"CMY strike M5: the way back shut → '{wPick}' ({wx:F2},{wy:F2}); a second in place: ({first.MoveX:F2},{first.MoveY:F2}) → ({later.MoveX:F2},{later.MoveY:F2}), forgotten once I moved");

        StrikeLeast();

        string many = Src("AICombatScriptSkill.Many.cs"), sense = Src("AICombatSense.cs"), range = Src("AICombatScriptSkill.Range.cs");
        Program.Check(many.Contains("t.StrikeIn = f.Phase == 1 && f.PhaseLeft > 0f ? f.PhaseLeft : 0f;") && many.Contains("DodgeWalk = weighed ? RealWalkNow(server, player, sense, now) : -1f, SwingLeft = swingLeft,") && range.Contains("float walk = AICombatSense.RealWalk(server, player);")
            && many.Contains("o.DodgeAsIs ? 1 : o.Dodging ? 3 : 5)") && many.Contains("t.Need = cp.SideFreeNeed; t.StrikeIn = 0f;")
            && many.Contains("WalkEff = P.Walk * sense.MySlow, T = _mT") && sense.Contains("ConditionEffect.MovementSpeed, player, em.World);"),
            "CMY strike wiring: the wind-up's rest from the game, the real speed for the dodge's way only (WalkEff as it was), the picked way walked as it is");
    }

    // a wind-up at (x, y) with `left` seconds to go, zone 3.30, and the tell of the same attack with its one hit
    static ManyThreat Winding(int id, float x, float y, float left)
    {
        var t = Melee(id, x, y, 0f, 0f, 4.8f, 3.30f);
        t.Hazard = true; t.HitIn = left + 0.2f; t.HitInConfirmed = true; t.StrikeIn = left;
        t.PreferX = -x; t.PreferY = -y; t.Need = Math.Max(1f, 3.30f - t.Dist + 0.3f); t.AreaX = x; t.AreaY = y; t.AreaR = 3.60f;
        return t;
    }
    static AIHazardStep.NonCombatTellThreat Tell(int id, float x, float y, float left, int hit)
        => new AIHazardStep.NonCombatTellThreat { EntityId = id, X = x, Y = y, Radius = 3.80f, Pad = 0.5f, Left = left, Hit = hit };

    // every attack foretold counts: the way on which the least of them still hits me
    static void StrikeLeast()
    {
        var open = Ground(0f, 0f, (x, y) => false);
        // A cannot be got out of, B can: the way away from A runs into B, the way that leaves B is taken
        var t = new List<ManyThreat> { Winding(1, -1.33f, 0f, 0.31f), Winding(2, 2.30f, 0f, 0.36f) };
        var tells = new List<AIHazardStep.NonCombatTellThreat> { Tell(1, -1.33f, 0f, 0.31f, 50), Tell(2, 2.30f, 0f, 0.36f, 50) };
        AICombatMany.DodgePick(0f, 0f, t, 0, open, P, out float ax, out _, out _, out _, 5.7f);
        var o = AICombatMany.Frame(new ManyFrameIn { Now = 0f, WalkEff = 5.7f, DodgeWalk = 5.7f, T = t, Tells = tells, G = open, InMelee = true, HasMelee = true, SinceSwap = 9f }, new ManyMemory(), P);
        int left = AIHazardStep.Remains(0f, 0f, o.MoveX, o.MoveY, 5.7f, 0f, open, tells, P), away = AIHazardStep.Remains(0f, 0f, 1f, 0f, 5.7f, 0f, open, tells, P);
        Program.Check(ax > 0.9f && o.MoveX < -0.3f && o.Forced && left == 50 && away == 100,
            $"CMY strike M6: A 1.33 away with 0.31 s left, B 2.30 on the other side with 0.36 s — by A alone x={ax:F2} ({away} hits me), by both ({o.MoveX:F2},{o.MoveY:F2}) ({left})");

        // either one or the other: the larger hit is got out of; an unread hit is no lighter than the ones read, none read: the fewer
        float Way(int hitA, int hitB, int hitC)
        {
            var q = new List<ManyThreat> { Winding(1, -2.5f, 0f, 0.3f), Winding(2, 2.5f, 0f, 0.3f) };
            var l = new List<AIHazardStep.NonCombatTellThreat> { Tell(1, -2.5f, 0f, 0.3f, hitA), Tell(2, 2.5f, 0f, 0.3f, hitB) };
            if (hitC >= 0) { q.Add(Winding(3, 2.6f, 0.1f, 0.3f)); l.Add(Tell(3, 2.6f, 0.1f, 0.3f, hitC)); }
            AICombatMany.DodgePick(0f, 0f, q, 0, open, P, out float x, out _, out _, out _, 5.7f, 0f, 0, l);
            return x;
        }
        float big = Way(128, 48, -1), small = Way(48, 128, -1), unread = Way(48, 0, 0), none = Way(0, 0, 0);
        Program.Check(big > 0.3f && small < -0.3f && unread < -0.3f && none < -0.3f,
            $"CMY strike M7: out of the larger one (128 left, 48 right: x={big:F2}; 48, 128: {small:F2}), out of two unread against one of 48 ({unread:F2}), out of two against one with none read ({none:F2})");

        // the brute of M1 with another's jump landing behind me, and with another's charge passing behind me (its end not read: a sidestep on)
        var b = StrikeScene(false); b.RemoveAt(1);
        var brute = Tell(1, 0f, 1.33f, 0.56f, 128);
        var land = new AIHazardStep.NonCombatTellThreat { EntityId = 7, X = 0f, Y = -2.9f, Radius = 2.6f, Pad = 0.6f, Left = 0.45f, Hit = 37 };
        var lane = new AIHazardStep.NonCombatTellThreat { EntityId = 8, X = -6f, Y = -2.2f, IsLane = true, DirX = 1f, DirY = 0f, LaneLen = 20f, LaneHalfW = 2.1f, Pad = 0.6f, Left = -1f, Hit = 60 };
        AICombatMany.DodgePick(0f, 0f, b, 0, open, P, out float sx, out float sy, out bool sf, out _, 5.7f, 0f, 0, new List<AIHazardStep.NonCombatTellThreat> { brute });
        AICombatMany.DodgePick(0f, 0f, b, 0, open, P, out float jx, out float jy, out bool jf, out _, 5.7f, 0f, 0, new List<AIHazardStep.NonCombatTellThreat> { brute, land });
        AICombatMany.DodgePick(0f, 0f, b, 0, open, P, out float lx, out float ly, out bool lf, out _, 5.7f, 0f, 0, new List<AIHazardStep.NonCombatTellThreat> { brute, lane });
        Program.Check(sy < -0.99f && !sf && Math.Abs(jx) > 0.6f && jy < -0.5f && !jf && Math.Abs(lx) > 0.9f && ly < -0.3f && !lf,
            $"CMY strike M8: straight back alone ({sx:F2},{sy:F2}); a landing 2.9 behind ({jx:F2},{jy:F2}); a charge's lane 2.2 behind ({lx:F2},{ly:F2})");

        // another's zone past the tiles the dodge needs but within those it walks
        var far = StrikeScene(false); far[1] = Idle(2, 0f, -4.4f);
        AICombatMany.DodgePick(0f, 0f, far, 0, open, P, out float fx, out float fy, out bool ff, out _, 5.7f, 0f, 0, new List<AIHazardStep.NonCombatTellThreat> { brute });
        Program.Check(Math.Abs(fx) > 0.3f && fy < -0.5f && !ff, $"CMY strike M9: an idle one 4.4 behind me — the 2.9 tiles walked end beside its zone ({fx:F2},{fy:F2})");
    }
}
