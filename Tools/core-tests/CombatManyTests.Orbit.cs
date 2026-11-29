// CMY 결함 1 (2026-11-26; design: session 코어키퍼-AI-캐릭터 work/2026-11/2026-11-26-여러마리-원거리/design-orbit-2.md): the kite's walking way.
//   Orbit()   — unit checks in every core-tests run (P.ManyWay 0 stays the old AwayDir: Model() above is its regression)
//   Measure() — `dotnet run -c Release -- --orbit-measure [runs]`: the candidates C (now) / A (wide first) / B1 / B2 (the orbit bound to the
//               threats' speed) side by side in the CSM, the same seed and runs; the cost of one Frame and the allocation. Not a pass / fail.
using System;
using System.Collections.Generic;

public static partial class CombatManyTests
{
    static CombatScriptParams Way(int way, float side = 0.35f, float pad = 0.5f) => new CombatScriptParams { ManyWay = way, OrbitWSide = side, OrbitSpeedPad = pad };
    static ManyThreat SlimeT(int id, float x, float y, float meX, float meY)
    {
        var J = JumpProfile.Red; float d = Dist(x, y, meX, meY);
        return new ManyThreat { Id = id, Name = "s" + id, Kind = ManyKind.Jump, X = x, Y = y, Dist = d, Zone = J.Range, Danger = J.Range, Band = AICombatMany.ManyBand(ManyKind.Jump, 0f, J.Range, P), Chase = 1.5f, Hp = 150, HitsLeft = 5, LineOpen = true, TargetsMe = true, HitIn = 99f, ShotGateOk = true, MeleeQuiet = true };
    }

    static void Orbit()
    {
        // AwayShared without the wide pass = AwayDir (the runs looked once at 5, read at 3)
        bool same = true; string bad = "";
        var grounds = new List<CombatGround> { Ground(0f, 0f, (x, y) => false), Ground(0f, 0f, (x, y) => x <= -1), Ground(0f, 0f, (x, y) => x <= -2 || y >= 2), Ground(0f, 0f, (x, y) => y > 1 || y < -2 || x < -4), Ground(0f, 0f, (x, y) => x == -2 && y == 0) };
        var sets = new List<List<ManyThreat>> { new List<ManyThreat> { Melee(1, 3f, 0.5f, 0f, 0f), Melee(2, 3f, -0.5f, 0f, 0f) }, new List<ManyThreat> { Melee(1, 2f, 2f, 0f, 0f), SlimeT(2, -1f, 3f, 0f, 0f) }, new List<ManyThreat> { SlimeT(1, 1.5f, -1f, 0f, 0f) } };
        var mm = new ManyMemory();
        foreach (var g in grounds) foreach (var t in sets)
        {
            bool a = AICombatMany.AwayDir(0f, 0f, t, g, P, out float dx, out float dy, out float run, out string pick, out float best, P.ReopenLook);
            bool b = AICombatMany.AwayShared(0f, 0f, t, g, P, mm, P.ReopenLook, 5f, false, out float sx, out float sy, out float srun, out string spick, out float sbest, out bool wide, out _, out _, out int fr);
            bool ok = a == b && pick == spick && Math.Abs(run - srun) < 1e-3f && Math.Abs(best - sbest) < 1e-3f && dx * sx + dy * sy > 0.999f && !wide && fr == 16;
            if (!ok) { same = false; bad = $"{pick}/{spick} run {run:F2}/{srun:F2} best {best:F2}/{sbest:F2}"; }
        }
        Program.Check(same, $"CMY 결함 1: AwayShared (runs looked once at 5, read at 3) = AwayDir — the same pick, run, bestRun and way {bad}");
        // A: a wall straight back at 1.75 — AwayDir takes it (≥ CornerRun 1.5), the wide pass takes a way of 2.5 within ±90°
        {
            var g = Ground(0f, 0f, (x, y) => x <= -2 && Math.Abs(y) <= 1);
            var t = new List<ManyThreat> { Melee(1, 3f, 0f, 0f, 0f) };
            AICombatMany.AwayDir(0f, 0f, t, g, P, out float dx, out float dy, out float run, out _, out _, P.ReopenLook);
            AICombatMany.AwayShared(0f, 0f, t, g, Way(1), new ManyMemory(), P.ReopenLook, 5f, true, out float wx, out float wy, out float wrun, out string wp, out _, out bool wide, out _, out _, out _);
            Program.Check(run < 2.5f && wide && wrun >= 2.5f && wx > -0.1f + Math.Min(0f, dx) - 1f && Math.Abs(wy) > 0.3f, $"CMY 결함 1 A: the way back runs {run:F2} — wide first takes a way of {wrun:F2} ({wx:F2},{wy:F2} '{wp}')");
        }
        // B: narrow by the ways (a 4-tile tunnel by the game's rounding, the threat 45° off its axis) / one wall beside is no narrow place
        {
            var tun = Ground(0f, -0.5f, (x, y) => y > 1 || y < -2);
            var t = new List<ManyThreat> { Melee(1, 2.2f, 1.2f, 0f, -0.5f) };
            var m = new ManyMemory(); var Pb = Way(2);
            AICombatMany.AwayShared(0f, -0.5f, t, tun, Pb, m, Pb.ReopenLook, Pb.OrbitLook, false, out _, out _, out _, out _, out _, out _, out float bx, out float by, out _);
            int fr = 0; bool o1 = AICombatMany.OrbitDir(0f, -0.5f, t, tun, Pb, m, 1f, P.Walk, bx, by, out _, out _, out int k1, out _, out _, ref fr);
            var wall = Ground(0f, 0f, (x, y) => x <= -2);
            var m2 = new ManyMemory(); var t2 = new List<ManyThreat> { SlimeT(1, 2.5f, 0.3f, 0f, 0f) };
            AICombatMany.AwayShared(0f, 0f, t2, wall, Pb, m2, Pb.ReopenLook, Pb.OrbitLook, false, out _, out _, out _, out _, out _, out _, out float bx2, out float by2, out _);
            int fr2 = 0; bool o2 = AICombatMany.OrbitDir(0f, 0f, t2, wall, Pb, m2, 1f, P.Walk, bx2, by2, out float ox, out float oy, out int k2, out float deg2, out _, ref fr2);
            Program.Check(!o1 && k1 == 3 && o2 && k2 == 2 && ox > -0.95f, $"CMY 결함 1 B 중요 3: a 4-tile tunnel with the threat 45° off its axis is narrow (AwayDir's way, D3); one wall beside is not — the orbit turns off it ({ox:F2},{oy:F2} {deg2:F0}°)");
        }
        // B: the side bonus bound to the threat's speed — a slime (1.5) is circled, a caveling (4.8) is run from nearly straight
        {
            var open = Ground(0f, 0f, (x, y) => false); var Pb = Way(2);
            float Pick(ManyThreat th, out float side)
            {
                var m = new ManyMemory(); var t = new List<ManyThreat> { th };
                AICombatMany.AwayShared(0f, 0f, t, open, Pb, m, Pb.ReopenLook, Pb.OrbitLook, false, out _, out _, out _, out _, out _, out _, out float bx, out float by, out _);
                int fr = 0; AICombatMany.OrbitDir(0f, 0f, t, open, Pb, m, 1f, P.Walk, bx, by, out float dx, out float dy, out _, out _, out _, ref fr);
                float nx = -th.X, ny = -th.Y; float l = (float)Math.Sqrt(nx * nx + ny * ny); nx /= l; ny /= l;
                side = Math.Abs(nx * dy - ny * dx); return dx * nx + dy * ny;
            }
            float gS = Pick(SlimeT(1, 3f, 0f, 0f, 0f), out float sS), gC = Pick(Melee(1, 2.8f, 0f, 0f, 0f), out float sC);   // inside its band (3.0): the speed bound applies
            Program.Check(sS >= 0.35f && gC >= 0.99f && sC < 0.1f, $"CMY 결함 1 B: speed-bound side — a slime 3 tiles off is circled (side {sS:F2}, gain {gS:F2}); a caveling (chase 4.8) is run from (gain {gC:F2}, side {sC:F2})");
        }
        // B: no allocation, the free runs of one frame bounded (16 shared + the room of OrbitRoomTop ways × 4)
        {
            var g = Ground(0f, 0f, (x, y) => x <= -3 || y >= 4); var Pb = Way(2, 0.6f, 0f);
            var t = new List<ManyThreat>(); for (int k = 0; k < 10; k++) { double a = -1.2 + 2.4 * k / 9.0;   // an arc in the east: the orbit has ways (the room is measured)
                t.Add(k % 2 == 0 ? Melee(k + 1, 3.6f * (float)Math.Cos(a), 3.6f * (float)Math.Sin(a), 0f, 0f) : SlimeT(k + 1, 3f * (float)Math.Cos(a), 3f * (float)Math.Sin(a), 0f, 0f)); }
            var m = new ManyMemory(); int frMax = 0, orbits = 0;
            AICombatMany.AwayShared(0f, 0f, t, g, Pb, m, Pb.ReopenLook, Pb.OrbitLook, false, out _, out _, out _, out _, out _, out _, out float bx, out float by, out _);
            int f0 = 0; AICombatMany.OrbitDir(0f, 0f, t, g, Pb, m, 0f, P.Walk, bx, by, out _, out _, out _, out _, out _, ref f0);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int n = 0; n < 1000; n++)
            {
                AICombatMany.AwayShared(0f, 0f, t, g, Pb, m, Pb.ReopenLook, Pb.OrbitLook, false, out _, out _, out _, out _, out _, out _, out bx, out by, out int fs);
                int fr = fs; if (AICombatMany.OrbitDir(0f, 0f, t, g, Pb, m, n * 0.05f, P.Walk, bx, by, out _, out _, out _, out _, out _, ref fr)) orbits++; frMax = Math.Max(frMax, fr);
            }
            long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
            Program.Check(alloc == 0 && orbits == 1000 && frMax > 16 && frMax <= 16 + 4 * Pb.OrbitRoomTop, $"CMY 결함 1 B 비용: 10 threats, 1000 orbit frames ({orbits}) — AwayShared + OrbitDir allocate {alloc} bytes, free runs ≤ {frMax} a frame (16 shared + the room)");
        }
        // 중요 1: a walking shot by the way walked — a caveling at 3.2: straight away opens, a tangent walk does not (the old formula opened both)
        {
            var t = new List<ManyThreat> { new ManyThreat { Kind = ManyKind.Melee, X = 3.2f, Y = 0f, Dist = 3.2f, Chase = 4.8f, Danger = 2.0f } };
            bool old = AICombatMany.KiteShotOk(t, P.Walk, P, out _), back = AICombatMany.KiteShotOkDir(t, 0f, 0f, -1f, 0f, P.Walk, P, out _), tan = AICombatMany.KiteShotOkDir(t, 0f, 0f, 0f, 1f, P.Walk, P, out _);
            Program.Check(old && back && !tan, "CMY 결함 1 중요 1: KiteShotOkDir — a caveling at 3.2: walking straight away the shot opens, walking a tangent it stays shut");
        }
        // 실기 비교 스위치 (사용자 "일단 실기로 비교하자"): combatorbit.on → CombatScriptParams.ManyOf(true) = the B1 values; no file = Default (ManyWay 0).
        // The skill's ManyFight takes its P from ManyOf(AICombatSwitch.Orbit); a Frame with it walks the orbit, with Default the old walk away.
        {
            var on = CombatScriptParams.ManyOf(true); var off = CombatScriptParams.ManyOf(false);
            var g = Ground(0f, 0f, (x, y) => false);
            int Walk(CombatScriptParams p)
            {
                var t = new List<ManyThreat> { SlimeT(1, 2.4f, 0.3f, 0f, 0f), SlimeT(2, 2.4f, -0.3f, 0f, 0f) };
                var m = new ManyMemory(); int kind = -1;
                var fi = new ManyFrameIn { MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = t, G = g, CanShoot = true, ShootMax = 10f, HasMelee = true, ArmOk = true, SinceSwap = 9f };
                for (int k = 0; k < 6; k++) { fi.Now = k * 0.05f; var o = AICombatMany.Frame(fi, m, p); if (o.Mode == ManyMode.Kite) kind = o.WayKind; }
                return kind;
            }
            int kOn = Walk(on), kOff = Walk(off);
            Program.Check(ReferenceEquals(off, CombatScriptParams.Default) && on.ManyWay == 2 && Math.Abs(on.OrbitWSide - 0.35f) < 1e-6f && Math.Abs(on.OrbitSpeedPad - 0.5f) < 1e-6f && CombatScriptParams.Default.ManyWay == 0
                && kOn == 2 && kOff == 0,
                $"CMY 결함 1 실기 비교 스위치: combatorbit.on = B1 (ManyWay 2, wSide 0.35, pad 0.5) and a Frame with it walks the orbit (way {kOn}); no file = Default, the old walk away (way {kOff})");
            string skill = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AICombatScriptSkill.Many.cs")), sw = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AICombatSwitch.cs"));
            Program.Check(skill.Contains("bool orbitOn = AICombatSwitch.Orbit; var P = CombatScriptParams.ManyOf(orbitOn);") && skill.Contains("walk={(_mWalk == 2 ? \"mixed\" : _mWalk == 1 ? \"orbit\" : \"C\")}")
                && skill.Contains("_mWalk = orbitOn ? 1 : 0;") && skill.Contains("else if (_mWalk != 2 && _mWalk != (orbitOn ? 1 : 0)) _mWalk = 2;")
                && sw.Contains("try { orbit = AIFileFlags.Exists(Path.Combine(dir, \"combatorbit.on\")); } catch { }") && sw.Contains("bool orbit = false;"),
                "CMY 결함 1 실기 비교 스위치 연결: ManyFight's P from combatorbit.on (기본 끔: no file, an error reading it = off), the many end line says walk=orbit|C — mixed when the file changed in the fight (검수 4 사소 2)");
        }
        Review4();
    }

    // 검수 4 (code-review-4.md): the fixes and the holes it named
    static void Review4()
    {
        var Pb = CombatScriptParams.ManyOf(true);
        // 중요 2: B walking AwayDir's way (narrow) keeps C's shot gate. A 4-tile tunnel, two slimes east — the narrow walk is AwayDir's and its gate C's
        // (straight away), and the narrow walk is straight away too
        {
            var tun = Ground(0f, -0.5f, (x, y) => y > 1 || y < -2);
            var t = new List<ManyThreat> { SlimeT(1, 2.6f, -0.3f, 0f, -0.5f), SlimeT(2, 2.8f, -0.8f, 0f, -0.5f) };   // slow ones (a caveling is fast: StandFast, no kite)
            var m = new ManyMemory(); var fi = new ManyFrameIn { MeX = 0f, MeY = -0.5f, WalkEff = P.Walk, T = t, G = tun, CanShoot = true, ShootMax = 10f, HasMelee = true, ArmOk = true, SinceSwap = 9f };
            ManyFrameOut oOn = default, oOff = default; var mOff = new ManyMemory();
            for (int k = 0; k < 8; k++) { fi.Now = k * 0.05f; oOn = AICombatMany.Frame(fi, m, Pb); oOff = AICombatMany.Frame(fi, mOff, P); }
            string src = Src("Core/AICombatMany.cs");
            Program.Check(oOn.Mode == ManyMode.Kite && oOn.WayKind == 3 && oOn.ShotWhy == oOff.ShotWhy && !oOn.ShotWhy.StartsWith("kite", StringComparison.Ordinal)
                && src.Contains("bool kiteOk = P.ManyWay == 0 || P.ManyWay == 2 && o.WayKind != 2 ? KiteShotOk(t, i.WalkEff, P, out int kw) : KiteShotOkDir("),
                $"CMY 검수 4 중요 2: on, a narrow walk (way {oOn.WayKind}) uses C's walking-shot gate — the shot as off ('{oOn.ShotWhy}' / '{oOff.ShotWhy}')");
        }
        // 중요 3: slow cells as C — the orbit does not take a way whose point 2 tiles on is slow while another way is left; all slow → they come back
        {
            var t = new List<ManyThreat> { SlimeT(1, 2.6f, 0f, 0f, 0f) };
            float Pick(Func<int, int, bool> slow, out int kind)
            {
                var g = Ground(0f, 0f, (x, y) => false, slow); var m = new ManyMemory();
                AICombatMany.AwayShared(0f, 0f, t, g, Pb, m, Pb.ReopenLook, Pb.OrbitLook, false, out _, out _, out _, out _, out _, out _, out float bx, out float by, out _);
                int fr = 0; AICombatMany.OrbitDir(0f, 0f, t, g, Pb, m, 1f, P.Walk, bx, by, out float dx, out float dy, out kind, out _, out _, ref fr);
                return g.IsSlowAt(dx * 2f, dy * 2f) ? 1f : 0f;
            }
            float freeSide = Pick((x, y) => y >= 1, out int k1);   // the north half slow: the orbit turns south (or straight back), never north
            float allSlow = Pick((x, y) => !(x == 0 && y == 0), out int k2);   // all around slow: still a way (the slow pass)
            Program.Check(freeSide == 0f && k1 == 2 && k2 == 2, $"CMY 검수 4 중요 3: the orbit leaves a slow floor way while another is left (slow point {freeSide}, way {k1}); all slow → it still walks (way {k2})");
        }
        // 사소 9: no way passes (open ground, a ring of eight cavelings at 2.2 — every way walks deeper into one) → false, kind 4 (AwayDir's way),
        // the turn and the last orbit time untouched
        {
            var g = Ground(0f, 0f, (x, y) => false);
            var t = new List<ManyThreat>(); for (int k = 0; k < 8; k++) { double a = k * Math.PI / 4; t.Add(Melee(k + 1, 2.2f * (float)Math.Cos(a), 2.2f * (float)Math.Sin(a), 0f, 0f)); }
            var m = new ManyMemory { OrbitSign = 1, OrbitAt = 0.9f, OrbitSignAt = 0.5f };
            AICombatMany.AwayShared(0f, 0f, t, g, Pb, m, Pb.ReopenLook, Pb.OrbitLook, false, out _, out _, out _, out _, out _, out _, out float bx, out float by, out _);
            int fr = 0; bool ok = AICombatMany.OrbitDir(0f, 0f, t, g, Pb, m, 1f, P.Walk, bx, by, out _, out _, out int kind, out _, out _, ref fr);
            Program.Check(!ok && kind == 4 && m.OrbitSign == 1 && Math.Abs(m.OrbitAt - 0.9f) < 1e-6f, $"CMY 검수 4 사소 9: no orbit way passes → AwayDir's way (kind {kind}), the turn and the last orbit time untouched");
        }
        // 사소 9: the turn — kept 1 s after a change (OrbitTurnHold), set again only after OrbitSignForget out of the orbit
        {
            var g = Ground(0f, 0f, (x, y) => false); var t = new List<ManyThreat> { SlimeT(1, 2.6f, 0f, 0f, 0f) };
            var m = new ManyMemory();
            AICombatMany.AwayShared(0f, 0f, t, g, Pb, m, Pb.ReopenLook, Pb.OrbitLook, false, out _, out _, out _, out _, out _, out _, out float bx, out float by, out _);
            int fr = 0; AICombatMany.OrbitDir(0f, 0f, t, g, Pb, m, 1f, P.Walk, bx, by, out _, out _, out _, out _, out _, ref fr);
            int s1 = m.OrbitSign; float at1 = m.OrbitSignAt;
            AICombatMany.OrbitDir(0f, 0f, t, g, Pb, m, 1.5f, P.Walk, bx, by, out _, out _, out _, out _, out _, ref fr);   // within the forget time: the same turn
            int s2 = m.OrbitSign;
            AICombatMany.OrbitDir(0f, 0f, t, g, Pb, m, 1.5f + Pb.OrbitSignForget + 0.5f, P.Walk, bx, by, out _, out _, out _, out _, out _, ref fr);   // after the forget time: set again (same open field → same pick)
            Program.Check(s1 != 0 && s2 == s1 && Math.Abs(at1 - 1f) < 1e-6f && m.OrbitSignAt > 1.5f + Pb.OrbitSignForget, $"CMY 검수 4 사소 9: the orbit's turn is kept within a fight ({s1} → {s2}) and set again after {Pb.OrbitSignForget:F1} s out of the orbit");
        }
        // 사소 9: an orbit way with room at its end puts the no-gain clock back (중요 2 of the design, kept by HEAD: the live pair compares corner=noGain)
        {
            var g = Ground(0f, 0f, (x, y) => false); var t = new List<ManyThreat> { SlimeT(1, 2.4f, 0.3f, 0f, 0f), SlimeT(2, 2.4f, -0.3f, 0f, 0f) };
            var m = new ManyMemory(); var fi = new ManyFrameIn { MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = t, G = g, CanShoot = true, ShootMax = 10f, HasMelee = true, ArmOk = true, SinceSwap = 9f };
            float refAt = -1f, at = -2f; for (int k = 0; k < 8; k++) { fi.Now = k * 0.05f; var o = AICombatMany.Frame(fi, m, Pb); if (o.Mode == ManyMode.Kite && o.WayKind == 2) { refAt = m.KiteRefAt; at = fi.Now; } }
            Program.Check(at >= 0f && Math.Abs(refAt - at) < 1e-6f, $"CMY 검수 4 사소 9: an orbit way with room (open field) sets the no-gain clock to now (KiteRefAt {refAt:F2} at {at:F2})");
        }
        // 사소 9: the switch changed in the middle of a fight (on ↔ off, frame by frame) — no exception, a move every kite frame, the off frames walk away
        {
            var g = Ground(0f, 0f, (x, y) => x <= -4); var t = new List<ManyThreat> { SlimeT(1, 2.4f, 0.3f, 0f, 0f), Melee(2, 3.2f, -1f, 0f, 0f) };
            var m = new ManyMemory(); var fi = new ManyFrameIn { MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = t, G = g, CanShoot = true, ShootMax = 10f, HasMelee = true, ArmOk = true, SinceSwap = 9f };
            bool ok = true; string err = ""; int movedOn = 0, movedOff = 0;
            try
            {
                for (int k = 0; k < 40; k++)
                {
                    fi.Now = k * 0.05f; var p = (k / 5) % 2 == 0 ? Pb : P; var o = AICombatMany.Frame(fi, m, p);
                    bool moved = o.MoveX * o.MoveX + o.MoveY * o.MoveY > 1e-6f;   // (the body stands still here: it goes Stuck after ManyStuckSeconds and stands, as C)
                    if (o.Mode == ManyMode.Kite && moved) { if (p == P) movedOff++; else movedOn++; }
                    if (p == P && o.Kited && o.WayKind != 0) { ok = false; err = $"off frame walked way {o.WayKind}"; }
                    if (p != P && o.Kited && o.WayKind != 2 && o.WayKind != 3 && o.WayKind != 4) { ok = false; err = $"on frame walked way {o.WayKind}"; }
                }
            }
            catch (Exception e) { ok = false; err = e.GetType().Name; }
            Program.Check(ok && movedOn > 0 && movedOff > 0, $"CMY 검수 4 사소 9: the switch changed every 5 frames in one fight — no exception, on frames walk the orbit's kinds, off frames walk away (kite moves on {movedOn} / off {movedOff}) {err}");
        }
        // 사소 1: a frame that does not kite names the last kite walk (last:<way>); none yet '-'
        {
            var t = new List<ManyThreat> { SlimeT(1, 2.4f, 0.3f, 0f, 0f) };
            var o1 = new ManyFrameOut { Kited = true, WayKind = 2, WayDeg = 45f }; var o2 = new ManyFrameOut { Kited = false, LastWayKind = 2, LastWayDeg = 45f }; var o3 = new ManyFrameOut { LastWayKind = -1 };
            string w1 = AICombatMany.WhereText(0f, 0f, t, o1), w2 = AICombatMany.WhereText(0f, 0f, t, o2), w3 = AICombatMany.WhereText(0f, 0f, t, o3);
            Program.Check(w1.EndsWith(" way=orbit:45", StringComparison.Ordinal) && w2.EndsWith(" way=last:orbit:45", StringComparison.Ordinal) && w3.EndsWith(" way=-", StringComparison.Ordinal),
                $"CMY 검수 4 사소 1: the line's way — this frame's kite walk, else last:<the last kite walk>, else '-' ({w1.Substring(w1.IndexOf(" way=", StringComparison.Ordinal))} / {w2.Substring(w2.IndexOf(" way=", StringComparison.Ordinal))} / {w3.Substring(w3.IndexOf(" way=", StringComparison.Ordinal))})");
        }
        // 중요 3 CSM: a slime floor west — B1 keeps off it about as C does (time on slow cells), and goes down no more
        {
            float ang(Random r) => (float)(r.NextDouble() * Math.PI * 2);
            var sc = new Scene { Name = "slime floor west slime3", Runs = 10, Slow = (x, y) => x <= -2, Make = (i, r) => { float a = (float)((r.NextDouble() - 0.5) * 1.2); return new List<Foe> { Slime(1, 4f * (float)Math.Cos(a), 4f * (float)Math.Sin(a)), Slime(2, 4f * (float)Math.Cos(a + 0.8f), 4f * (float)Math.Sin(a + 0.8f)), Slime(3, 4f * (float)Math.Cos(a - 0.8f), 4f * (float)Math.Sin(a - 0.8f)) }; } };
            var c = Sim(sc, 11, P); var b = Sim(sc, 11, Pb);
            float sC = c.Time > 0 ? c.SlowTime / c.Time : 0f, sB = b.Time > 0 ? b.SlowTime / b.Time : 0f;
            Program.Check(b.Downs == 0 && c.Downs == 0 && sB <= sC + 0.10f && b.Kills >= c.Kills - 1,
                $"CMY 검수 4 중요 3 CSM: slime floor west, 3 slimes — slow time C {sC:F2} / B1 {sB:F2}, hits C {c.Hits} / B1 {b.Hits}, kills {c.Kills} / {b.Kills}, downs {c.Downs} / {b.Downs}");
        }
    }

    // ---- the side-by-side measure (not in the core-tests run)
    sealed class Cand { public string Name; public CombatScriptParams P; }
    static Foe CavZ(int id, float x, float y, float zone) { var f = Cav(id, x, y); f.Zone = zone; return f; }
    static List<Scene> MeasureScenes(int runs, bool lunge)
    {
        float ang(Random r) => (float)(r.NextDouble() * Math.PI * 2);
        float cs(float a) => (float)Math.Cos(a); float sn(float a) => (float)Math.Sin(a);
        Func<int, int, bool> room12 = (x, y) => x < -6 || x > 5 || y < -6 || y > 5;
        var l = new List<Scene>
        {
            new Scene { Name = "open cav2", Runs = runs, Make = (i, r) => { float a = ang(r); return new List<Foe> { Cav(1, 7f * cs(a), 7f * sn(a)), Cav(2, 7f * cs(a + 0.5f), 7f * sn(a + 0.5f)) }; } },
            new Scene { Name = "open cav2 Z2.9", Runs = runs, Make = (i, r) => { float a = ang(r); return new List<Foe> { CavZ(1, 7f * cs(a), 7f * sn(a), 2.9f), CavZ(2, 7f * cs(a + 0.5f), 7f * sn(a + 0.5f), 2.9f) }; } },
            new Scene { Name = "slime3 r3", Runs = runs, Make = (i, r) => { float a = ang(r); return new List<Foe> { Slime(1, 3f * cs(a), 3f * sn(a)), Slime(2, 3f * cs(a + 2.1f), 3f * sn(a + 2.1f)), Slime(3, 3f * cs(a + 4.2f), 3f * sn(a + 4.2f)) }; } },
            new Scene { Name = "slime10", Runs = runs, Seconds = 90f, Make = (i, r) => { var f = new List<Foe>(); for (int k = 0; k < 10; k++) { float a = ang(r); float rr = 5f + (float)r.NextDouble() * 4f; f.Add(Slime(k + 1, rr * cs(a), rr * sn(a))); } return f; } },
            new Scene { Name = "west wall cav2", Runs = runs, Wall = (x, y) => x <= -3, Make = (i, r) => { float a = (float)((r.NextDouble() - 0.5) * 1.2); return new List<Foe> { Cav(1, 7f * cs(a), 7f * sn(a) + 0.5f), Cav(2, 7.5f * cs(a), 7.5f * sn(a) - 0.5f) }; } },
            new Scene { Name = "NW corner cav2", Runs = runs, Wall = (x, y) => x <= -3 || y >= 3, Make = (i, r) => { float a = (float)(-Math.PI / 4 + (r.NextDouble() - 0.5) * 1.0); return new List<Foe> { Cav(1, 7f * cs(a), 7f * sn(a)), Cav(2, 7.5f * cs(a + 0.3f), 7.5f * sn(a + 0.3f)) }; } },
            new Scene { Name = "tunnel4 dead end cav2", Runs = runs, MeX = -2f, MeY = -0.5f, Wall = (x, y) => y > 1 || y < -2 || x < -6, Make = (i, r) => new List<Foe> { Cav(1, 6f, 0f), Cav(2, 6.8f, -1f) } },
            new Scene { Name = "pillar cav2", Runs = runs, Wall = (x, y) => x == -2 && y == 0, Make = (i, r) => { float a = (float)((r.NextDouble() - 0.5) * 0.6); return new List<Foe> { Cav(1, 7f * cs(a), 7f * sn(a) + 0.5f), Cav(2, 7.5f * cs(a), 7.5f * sn(a) - 0.5f) }; } },
            new Scene { Name = "room12 cav3", Runs = runs, MeX = -0.5f, MeY = -0.5f, Wall = room12, Make = (i, r) => { float a = ang(r); return new List<Foe> { Cav(1, -0.5f + 5f * cs(a), -0.5f + 5f * sn(a)), Cav(2, -0.5f + 5f * cs(a + 2.1f), -0.5f + 5f * sn(a + 2.1f)), Cav(3, -0.5f + 5f * cs(a + 4.2f), -0.5f + 5f * sn(a + 4.2f)) }; } },
            new Scene { Name = "room12 edge cav2", Runs = runs, MeX = -0.5f, MeY = 4f, Wall = room12, Make = (i, r) => { float a = (float)(-Math.PI / 2 + (r.NextDouble() - 0.5) * 1.2); return new List<Foe> { Cav(1, -0.5f + 6f * cs(a), 4f + 6f * sn(a)), Cav(2, -0.5f + 6.5f * cs(a + 0.4f), 4f + 6.5f * sn(a + 0.4f)) }; } },
            new Scene { Name = "wall run to corner cav2", Runs = runs, MeX = 2f, MeY = 1.5f, Wall = (x, y) => y >= 3 || x >= 6, Make = (i, r) => new List<Foe> { CavZ(1, 0.4f, -0.2f, 2.9f), CavZ(2, -3f + (float)r.NextDouble(), -2f, 2.9f) } },
            new Scene { Name = "mix west wall", Runs = runs, Wall = (x, y) => x <= -3, Make = (i, r) => { float a = (float)((r.NextDouble() - 0.5) * 1.2); return new List<Foe> { Cav(1, 7f * cs(a), 7f * sn(a)), Slime(2, 5f * cs(a + 1.2f), 5f * sn(a + 1.2f)), Slime(3, 5f * cs(a - 1.2f), 5f * sn(a - 1.2f)) }; } },
            new Scene { Name = "fast1 slime1", Runs = runs, Make = (i, r) => { float a = ang(r); return new List<Foe> { Fast(1, 7f * cs(a), 7f * sn(a)), Slime(2, 5f * cs(a + 2f), 5f * sn(a + 2f)) }; } },
        };
        foreach (var s in l) s.Lunge = lunge;
        return l;
    }

    static string Us(List<long> ticks, out double mean, out double p99, out double max)
    {
        mean = p99 = max = 0;
        if (ticks == null || ticks.Count == 0) return "-";
        var a = ticks.ToArray(); Array.Sort(a); double f = 1e6 / System.Diagnostics.Stopwatch.Frequency; double sum = 0; foreach (var v in a) sum += v;
        mean = sum / a.Length * f; p99 = a[Math.Min(a.Length - 1, (int)(a.Length * 0.99))] * f; max = a[a.Length - 1] * f;
        return $"{mean:F1}/{p99:F1}/{max:F0}";
    }

    public static int Measure(int runs)
    {
        var cands = new List<Cand> { new Cand { Name = "C now", P = Way(0) }, new Cand { Name = "A wide", P = Way(1) }, new Cand { Name = "B1 orbit", P = Way(2, 0.35f, 0.5f) }, new Cand { Name = "B2 orbit+", P = Way(2, 0.6f, 0f) } };
        Console.WriteLine($"ORBIT-MEASURE runs {runs} seed 11 — per scene: downs | hits/run | kills | shots/s | len s | inZone | squeeze | wall | far | meleeRuns | flips/s | kite ways % (wide/orbit/narrow/back) | turns/run | FreeRun mean/max | Frame µs mean/p99/max");
        foreach (bool lunge in new[] { true, false })
        {
            Console.WriteLine(lunge ? "== enemy model: wind-up follows at half run (LUNGE) ==" : "== enemy model: wind-up stands (the old CSM) ==");
            foreach (var sc in MeasureScenes(runs, lunge))
            {
                Console.WriteLine($"-- {sc.Name}");
                foreach (var c in cands)
                {
                    var t = Sim(sc, 11, c.P, true);
                    float tt = Math.Max(1e-4f, t.Time); int kf = Math.Max(1, t.KiteFrames);
                    string us = Us(t.Ticks, out _, out _, out _);
                    Console.WriteLine($"   {c.Name,-10} | {t.Downs,2} | {(float)t.Hits / t.Runs:F2} | {t.Kills}/{t.FoesTotal} | {t.Shots / tt:F2} | {t.Time / t.Runs:F1} | {t.InZone / tt:F2} | {t.Squeeze} | {t.WallTime / tt:F2} | {t.FarSum / t.Runs:F1} | {t.MeleeRuns} | {t.Flips / tt:F2} | {100f * t.WayWide / kf:F0}/{100f * t.WayOrbit / kf:F0}/{100f * t.WayNarrow / kf:F0}/{100f * t.WayBack / kf:F0} | {(float)t.OrbitTurns / t.Runs:F1} | {(double)t.FreeRunSum / Math.Max(1, t.Ticks.Count):F1}/{t.FreeRunMax} | {us} | escapes {t.Escapes}");
                }
            }
        }
        // the micro measure: one Frame with 2 / 5 / 10 threats near (kite every frame), 10,000 frames after 1,000 warm, and its allocation
        Console.WriteLine("== micro: Frame µs mean/p99/max, bytes allocated per frame (Frame), FreeRun per frame ==");
        var g = Ground(0f, 0f, (x, y) => x <= -4 || y >= 5);
        foreach (int n in new[] { 2, 5, 10 })
        {
            var t = new List<ManyThreat>(); for (int k = 0; k < n; k++) { double a = -1.2 + 2.4 * k / Math.Max(1, n - 1); t.Add(k % 2 == 0 ? Melee(k + 1, 3.6f * (float)Math.Cos(a), 3.6f * (float)Math.Sin(a), 0f, 0f, 3f) : SlimeT(k + 1, 3f * (float)Math.Cos(a), 3f * (float)Math.Sin(a), 0f, 0f)); }
            foreach (var c in cands)
            {
                var m = new ManyMemory(); var ticks = new List<long>(10000); var sw = new System.Diagnostics.Stopwatch(); long fr = 0;
                var fi = new ManyFrameIn { MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = t, G = g, CanShoot = true, ShootMax = 10f, HasMelee = true, ArmOk = true, SinceSwap = 9f };
                for (int k = 0; k < 1000; k++) { fi.Now = k * 0.05f; AICombatMany.Frame(fi, m, c.P); }
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int k = 0; k < 10000; k++) { fi.Now = (1000 + k) * 0.05f; sw.Restart(); var o = AICombatMany.Frame(fi, m, c.P); sw.Stop(); ticks.Add(sw.ElapsedTicks); fr += o.FreeRuns; }
                long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
                Console.WriteLine($"   threats {n,2} {c.Name,-10} {Us(ticks, out _, out _, out _)} µs | {alloc / 10000.0:F1} B/frame | FreeRun {fr / 10000.0:F1}");
            }
        }
        return 0;
    }
}
