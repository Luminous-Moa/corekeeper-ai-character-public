// CRT: 전투 전종 R 몸 앞당김 (2026-11-23; 전투 전종 설계 개정 2 — 3.3 'R 곧은 탄', 3.4 '원거리', 6.1 CRT의 일부): the straight shot's side
// step (Core/AICombatRange.cs) in a duel model of the CavelingShaman [자료 3051: range tell 0.6, cooldown 2~3, range 2~15; its shot 9201:
// 13 tiles/s, hit sphere 0.5, 10 s]. The model: the aim follows my position through the wind-up (the game re-aims every tick of
// PreparingToShoot unless dontAllowReAimingDuringAntipation), the shot leaves on the wind-up's end along the line to where I am then
// (lead: + my velocity × lead s, the extrapolated ghost [짐작]), flies straight; a hit = the shot's centre within 0.5 + my 0.3 of mine.
// My walk 5.7, the move starts 0.05 s after the input (1b-1), the walk map stops a step into a shut cell.
//   - the line's gap, Close (the flight shorter than the walk out), the early start 0.1 s before the wind-up's end only when close
//   - the side: the one I am on; a wall there → the other; walls both sides → a diagonal / forced (the 1-wide corridor of cs-hpleave-trap)
//   - standing clear until the shot has passed; one pass per shot; a locked aim starts at the wind-up
//   - duels: open ground 3~14 tiles no hit; against a wall no hit; the oblique approach with a lead aim; the corridor (forced, hit)
//   - the oblique approach (35°, straight within 3 tiles, the blocked side → the other)
//   - the profile from the record, the kind test, the category ⑦r, the answers, the phase map, the wiring
using System;
using System.Collections.Generic;
using System.IO;

public static class CombatRangeTests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static string Code(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"//[^\n]*", "");
    static float Len(V2 v) => v.Len;

    internal sealed class Duel
    {
        public int Shots, Hits, Forced, Early, Dodges, Passes, Swings, Gos, WindupGo, BackGo; public float MinGap = 99f; public float MinDist = 99f; public bool Reached;
        public override string ToString() => $"shots={Shots} hits={Hits} dodges={Dodges} gos={Gos} early={Early} back={BackGo} windupGo={WindupGo} forced={Forced} passes={Passes} minMiss={MinGap:F2} swings={Swings} minDist={MinDist:F2}";
    }

    // open(x, y): the tile is walkable. fight: close in (oblique) and strike at swing reach between shots; else stand between dodges.
    // tick (검수 8 B1): the shot leaves one frame after the wind-up's end; that frame is read as the wind-up's end with its line final
    internal static Duel Run(RangeProfile R, Func<int, int, bool> open, V2 me, V2 foe, float seconds = 30f, float lead = 0f, bool fight = false, bool locked = false, float cooldown = 2.5f, bool tick = true)
    {
        bool pendingShot = false; V2 frozenDir = new V2(1f, 0f);
        var d = new Duel(); var m = new RangeDodgeMemory(); var g = new CombatGround(7);
        const float dt = 1f / 60f, walk = 5.7f, body = 0.3f, hitR = 0.8f;
        float cd = 1.0f, windLeft = -1f, groundAt = -99f; int shotN = 0; float shotAt = -99f; V2 shotFrom = foe, shotDir = new V2(1f, 0f);
        bool flying = false; V2 proj = foe; float projT = 0f; bool projHit = false; float projMin = 99f;
        V2 lastMove = new V2(0f, 0f); float moveStart = -1f; V2 vel = new V2(0f, 0f); V2 lockedDir = new V2(1f, 0f);
        for (float t = 0f; t < seconds; t += dt)
        {
            if (g.Stale(me.x, me.y, t, 0.25f) || t - groundAt >= 0.25f) { g.Build(me.x, me.y, t, (x, y) => open(x, y) ? CombatGround.Open : CombatGround.Tile); groundAt = t; }
            float dist = Len(foe - me);
            d.MinDist = Math.Min(d.MinDist, dist);
            // ---- the shaman: cooldown → wind-up (aim follows) → shot
            var phase = RangePhase.Ready;
            if (windLeft < 0f)
            {
                cd -= dt;
                if (!pendingShot && cd <= 0f && dist - body >= R.RangeMin && dist - body <= R.RangeMax) { windLeft = R.Tell; lockedDir = (me - foe).Norm; }
            }
            bool final = false;
            if (pendingShot)
            {
                // 검수 8 B1: the tick after the wind-up's end (Shooting, shotsDone 0): the shot leaves now along the line frozen then
                pendingShot = false; cd = cooldown; shotN++; d.Shots++; shotAt = t;
                shotFrom = foe; shotDir = frozenDir;
                flying = true; proj = foe; projT = 0f; projHit = false; projMin = 99f;
                phase = RangePhase.Shot;
            }
            else if (windLeft >= 0f)
            {
                windLeft -= dt;
                phase = RangePhase.Windup;
                if (windLeft <= 0f)
                {
                    windLeft = -1f;
                    V2 aim = me + vel * lead;
                    frozenDir = locked ? lockedDir : (aim - foe).Norm;
                    if (tick) { pendingShot = true; final = true; windLeft = -1f; }   // read as the wind-up's end (left 0) with its line final
                    else { cd = cooldown; shotN++; d.Shots++; shotAt = t; shotFrom = foe; shotDir = frozenDir; flying = true; proj = foe; projT = 0f; projHit = false; projMin = 99f; phase = RangePhase.Shot; }
                }
            }
            else if (t - shotAt < 0.3f) phase = RangePhase.Shot;
            // ---- the shot in flight
            if (flying)
            {
                proj = proj + shotDir * (R.Speed * dt); projT += dt;
                float pd = Len(proj - me); projMin = Math.Min(projMin, pd);
                if (!projHit && pd <= hitR) { projHit = true; d.Hits++; }
                if (!open(CombatGround.TileOf(proj.x), CombatGround.TileOf(proj.y)) || projT > R.Lifetime || V2.Dot(proj - me, shotDir) > 2f && pd > 2f)
                { flying = false; if (!projHit) d.MinGap = Math.Min(d.MinGap, projMin); }
            }
            // ---- me
            if (final) phase = RangePhase.Windup;
            var i = new RangeShotIn
            {
                Now = t, Me = me, Shooter = foe, Phase = phase, WindupLeft = final ? 0f : windLeft, AimMe = true, Locked = locked, Final = final,
                LineFrom = phase == RangePhase.Windup ? foe : shotFrom, LineDir = final ? frozenDir : phase == RangePhase.Windup ? (locked ? lockedDir : (me - foe).Norm) : shotDir,
                HasLine = true, ShotN = shotN, ShotAge = Math.Max(0f, t - shotAt), Walk = walk, Body = body, Ground = g,
            };
            int dodges0 = m.Dodges;
            var o = AICombatRange.Step(i, m, R);
            if (o.Go && !o.Back) d.Gos++;
            if (o.Go && o.Back) d.BackGo++;
            if (o.Go && phase == RangePhase.Windup && !final && locked) d.WindupGo++;
            if (o.Go && o.Early) d.Early++;
            if (o.Go && o.Forced) d.Forced++;
            if (m.Dodges > dodges0) d.Dodges++;
            if (o.Passed) d.Passes++;
            V2 bodyMove = new V2(0f, 0f); bool strike = false;
            if (fight)
            {
                if (dist > 1.3f) bodyMove = o.Dodging ? (foe - me).Norm : AICombatRange.Oblique(me, foe, m.ObliqueSide, g, R, 0.7f, out m.ObliqueSide);
                else { d.Reached = true; strike = true; }
            }
            AICombatRange.Arbitrate(o, m, me, walk, false, bodyMove, strike, false, foe, out V2 want, out bool prim);
            if (prim) d.Swings++;
            // the start delay: a move after standing starts 0.05 s later
            bool moving = Len(want) > 1e-4f;
            if (moving && Len(lastMove) < 1e-4f) moveStart = t + R.StartDelay;
            lastMove = want;
            V2 before = me;
            if (moving && t >= moveStart)
            {
                V2 n = me + want.Norm * (walk * dt);
                if (open(CombatGround.TileOf(n.x), CombatGround.TileOf(n.y))) me = n;
            }
            vel = (me - before) * (1f / dt);
        }
        return d;
    }

    static bool Open(int x, int y) => true;

    // 실기 8e42de5a 결함 1: the wind-up starts with me at d0 (its min range checked only then; ignoreMin: also nearer) and my fighting body
    // walks in to swing reach (1.3) — the melee body baits / approaches a 'ready' Shaman. The aim follows me to the shot (+ lead). noBack: the
    // keep-off of the wind-up left out (the 8e42de5a body). Returns the hit, the distance at the shot.
    static (bool hit, float distAtShot, int backGo) CloseRun(RangeProfile R, float d0, bool noBack, float lead = 0f)
    {
        var m = new RangeDodgeMemory(); var g = new CombatGround(7);
        const float dt = 1f / 60f, walk = 5.7f, body = 0.3f, hitR = 0.8f;
        V2 me = new V2(d0, 0f), foe = new V2(0f, 0f), vel = new V2(0f, 0f), lastMove = new V2(0f, 0f), shotDir = new V2(1f, 0f), proj = foe, frozen = new V2(1f, 0f);
        float wind = -1f, moveStart = -1f, shotAt = -99f, distAtShot = -1f; bool pending = false, flying = false, hit = false; int shotN = 0, backGo = 0;
        for (float t = 0f; t < 2.5f; t += dt)
        {
            g.Build(me.x, me.y, t, (x, y) => CombatGround.Open);
            var phase = RangePhase.Ready; bool final = false;
            if (pending) { pending = false; shotN++; shotAt = t; shotDir = frozen; flying = true; proj = foe; phase = RangePhase.Shot; distAtShot = Len(me - foe); }
            else if (wind >= 0f) { wind -= dt; phase = RangePhase.Windup; if (wind <= 0f) { wind = -1f; frozen = (me + vel * lead - foe).Norm; pending = true; final = true; } }
            else if (shotN == 0 && t >= 0.2f) { wind = R.Tell; phase = RangePhase.Windup; }
            else if (t - shotAt < 0.3f) phase = RangePhase.Shot;
            if (flying)
            {
                proj = proj + shotDir * (R.Speed * dt);
                if (!hit && Len(proj - me) <= hitR) hit = true;
                if (V2.Dot(proj - me, shotDir) > 2f) flying = false;
            }
            var i = new RangeShotIn
            {
                Now = t, Me = me, Shooter = foe, Phase = phase, WindupLeft = final ? 0f : wind, AimMe = true, Final = final,
                LineFrom = foe, LineDir = final ? frozen : phase == RangePhase.Windup ? (me - foe).Norm : shotDir, HasLine = true, ShotN = shotN, ShotAge = Math.Max(0f, t - shotAt),
                Walk = walk, Body = body, Ground = g,
            };
            var o = AICombatRange.Step(i, m, R);
            if (o.Go && o.Back) backGo++;
            if (noBack && o.Back) o = default;
            float dist = Len(foe - me);
            V2 bodyMove = dist > 1.3f ? (foe - me).Norm : new V2(0f, 0f);
            AICombatRange.Arbitrate(o, m, me, walk, false, bodyMove, dist <= 1.3f, false, foe, out V2 want, out _);
            bool moving = Len(want) > 1e-4f;
            if (moving && Len(lastMove) < 1e-4f) moveStart = t + R.StartDelay;
            lastMove = want; V2 before = me;
            if (moving && t >= moveStart) me = me + want.Norm * (walk * dt);
            vel = (me - before) * (1f / dt);
        }
        return (hit, distAtShot, backGo);
    }

    sealed class OneOne
    {
        public int Shots, RangeHits, MeleeHits, Tells, Swings, StoodNoSwing, RangePicks, MeleeFirst, Slide, WaitShot, HoldTell, StoodInTell; public float MaxRangeRun;
        public override string ToString() => $"shots={Shots} rangeHits={RangeHits} tells={Tells} meleeHits={MeleeHits} swings={Swings} stoodNoSwing={StoodNoSwing} rangeFrames={RangePicks} meleeFirst={MeleeFirst} slide={Slide} waitShot={WaitShot} holdTellFrames={HoldTell} stoodInTell={StoodInTell} maxRangeRun={MaxRangeRun:F2}s";
    }

    // 검수 8 I3: a Caveling-like melee enemy fights me (wind-up 0.55, cooldown 1.5, its hit reaches 1.8 of centres; it chases at 4.5) while a
    // Shaman `far` tiles off shoots at me every 2.5 s (the tick before the shot as in Run). My body: the melee body's gist — its wind-up seen
    // within 2.3: walk straight away (its Dodge), else close to 1.3 and swing. Its output and the shot's dodge go through Arbitrate.
    // aimOffset (검수 9 S30): the shot aimed this far beside me, on the side away from the Caveling — its line passes 1.25~2.1 from me on
    // that side (held clear), so the Caveling's wind-ups come while I hold and its dodge walks toward the line
    static OneOne OnePlusOne(RangeProfile R, float far, bool shaman, float seconds = 30f, float aimOffset = 0f, float shCooldown = 2.5f)
    {
        var r = new OneOne(); var m = new RangeDodgeMemory(); var g = new CombatGround(7);
        const float dt = 1f / 60f, walk = 5.7f, body = 0.3f, hitR = 0.8f;
        V2 me = new V2(0f, 0f), cav = new V2(1.2f, 0f), sh = new V2(0f, far);
        float cavCd = 0.7f, tellLeft = -1f, shCd = 1.0f, wind = -1f, shotAt = -99f, groundAt = -99f, rangeRun = 0f, moveStart = -1f;
        bool pending = false, flying = false, projHit = false; V2 frozen = new V2(1f, 0f), shotDir = new V2(1f, 0f), proj = sh, lastMove = new V2(0f, 0f); int shotN = 0; float projT = 0f;
        for (float t = 0f; t < seconds; t += dt)
        {
            if (t - groundAt >= 0.25f || g.Stale(me.x, me.y, t, 0.25f)) { g.Build(me.x, me.y, t, (x, y) => CombatGround.Open); groundAt = t; }
            // the caveling
            float dc = Len(cav - me);
            if (tellLeft >= 0f) { tellLeft -= dt; if (tellLeft <= 0f) { tellLeft = -1f; cavCd = 1.5f; if (dc <= 1.8f) r.MeleeHits++; } }
            else
            {
                if (dc > 1.1f) cav = cav + (me - cav).Norm * (4.5f * dt);
                cavCd -= dt; if (cavCd <= 0f && dc <= 1.5f) { tellLeft = 0.55f; r.Tells++; }
            }
            // the shaman
            var phase = RangePhase.Ready; bool final = false;
            if (shaman)
            {
                float ds = Len(sh - me);
                if (pending) { pending = false; shCd = shCooldown; shotN++; r.Shots++; shotAt = t; shotDir = frozen; flying = true; proj = sh; projT = 0f; projHit = false; phase = RangePhase.Shot; }
                else if (wind >= 0f) { wind -= dt; phase = RangePhase.Windup; if (wind <= 0f) { wind = -1f; V2 to = (me - sh).Norm, side = to.Left; if (V2.Dot(side, cav - me) > 0f) side = side * -1f; frozen = (me + side * aimOffset - sh).Norm; pending = true; final = true; } }
                else { if (t - shotAt < 0.3f) phase = RangePhase.Shot; shCd -= dt; if (shCd <= 0f && ds - body >= R.RangeMin && ds - body <= R.RangeMax) { wind = R.Tell; phase = RangePhase.Windup; } }
                if (flying)
                {
                    proj = proj + shotDir * (R.Speed * dt); projT += dt;
                    float pd = Len(proj - me);
                    if (!projHit && pd <= hitR) { projHit = true; r.RangeHits++; }
                    if (projT > R.Lifetime || V2.Dot(proj - me, shotDir) > 2f && pd > 2f) flying = false;
                }
            }
            var i = new RangeShotIn
            {
                Now = t, Me = me, Shooter = sh, Phase = phase, WindupLeft = final ? 0f : wind, AimMe = true, Final = final,
                LineFrom = sh, LineDir = final ? frozen : phase == RangePhase.Windup ? (me - sh).Norm : shotDir, HasLine = shaman, ShotN = shotN, ShotAge = Math.Max(0f, t - shotAt),
                Walk = walk, Body = body, Ground = g,
            };
            var o = shaman ? AICombatRange.Step(i, m, R) : default;
            // the melee body
            bool bodyDodge = tellLeft >= 0f && dc <= 2.3f;
            V2 bodyMove = bodyDodge ? (me - cav).Norm : dc > 1.3f ? (cav - me).Norm : new V2(0f, 0f);
            bool bodyPrim = !bodyDodge && dc <= 1.3f;
            var pick = AICombatRange.Arbitrate(o, m, me, walk, bodyDodge, bodyMove, bodyPrim, true, cav, out V2 want, out bool prim, tellLeft >= 0f ? tellLeft + 0.2f : -1f, 1.8f);
            if (o.Dodging && o.Hold && bodyDodge) { r.HoldTell++; if (Len(want) < 1e-4f) r.StoodInTell++; }
            if (pick == AICombatRange.OverPick.Slide) r.Slide++;
            if (pick == AICombatRange.OverPick.WaitShot) r.WaitShot++;
            if (pick == AICombatRange.OverPick.Range) { r.RangePicks++; rangeRun += dt; r.MaxRangeRun = Math.Max(r.MaxRangeRun, rangeRun); } else rangeRun = 0f;
            if (pick == AICombatRange.OverPick.MeleeFirst) r.MeleeFirst++;
            if (bodyPrim && !prim && Len(want) < 1e-4f) r.StoodNoSwing++;
            if (prim) r.Swings++;
            bool moving = Len(want) > 1e-4f;
            if (moving && Len(lastMove) < 1e-4f) moveStart = t + R.StartDelay;
            lastMove = want;
            if (moving && t >= moveStart) me = me + want.Norm * (walk * (prim ? 0.4f : 1f) * dt);
        }
        return r;
    }

    public static void Run()
    {
        var R = RangeProfile.Shaman;
        // ---- the record
        AIGameFacts.Monster(3051, 0, out var gs); AIGameFacts.Monster(3053, 0, out var gh); AIGameFacts.Monster(3050, 0, out var gc);
        var ps = RangeProfile.FromFacts(gs); var ph = RangeProfile.FromFacts(gh); var pc = RangeProfile.FromFacts(gc);
        Program.Check(ps != null && Math.Abs(ps.Tell - 0.6f) < 1e-3f && Math.Abs(ps.Speed - 13f) < 1e-3f && Math.Abs(ps.Radius - 0.5f) < 1e-3f && Math.Abs(ps.Need - 1.1f) < 1e-3f && ps.Straight
            && Math.Abs(ps.RangeMin - 2f) < 1e-3f && Math.Abs(ps.RangeMax - 15f) < 1e-3f && Math.Abs(ps.CooldownMin - 2f) < 1e-3f && Math.Abs(ps.CooldownMax - 3f) < 1e-3f
            && ph != null && Math.Abs(ph.Speed - 25f) < 1e-3f && Math.Abs(ph.Radius - 0.2f) < 1e-3f && ph.Straight && pc == null,
            $"CRT the profile from the record: Shaman {ps?.Text()}; Hunter 3053 speed {ph?.Speed} radius {ph?.Radius}; Caveling 3050 none ({(pc == null ? "null" : pc.Text())})");

        // ---- the line, Close, the phase map
        float g1 = AICombatRange.LineGap(new V2(0f, 0f), new V2(1f, 0f), new V2(3f, 0.5f), out float al1);
        Program.Check(Math.Abs(g1 - 0.5f) < 1e-4f && Math.Abs(al1 - 3f) < 1e-4f && AICombatRange.LineGap(new V2(0f, 0f), new V2(1f, 0f), new V2(3f, -0.5f), out _) < 0f,
            "CRT the line's gap: + left of its direction, − right; along from its spawn point");
        Program.Check(AICombatRange.Close(3f, R, 5.7f, 0.3f) && AICombatRange.Close(4.4f, R, 5.7f, 0.3f) && !AICombatRange.Close(4.6f, R, 5.7f, 0.3f) && !AICombatRange.Close(6f, R, 5.7f, 0.3f),
            $"CRT Close: the flight (d − 0.8) / 13 shorter than the walk out 0.05 + 1.1 / 5.7 = {AICombatRange.OutSeconds(0f, R.Need, 5.7f, R.StartDelay):F3} s — 검수 11 S35: from the spawn point 0.5 ahead — within ~4.46 tiles");
        Program.Check(AICombatRange.PhaseOf(true, 0) == RangePhase.Windup && AICombatRange.PhaseOf(true, 1) == RangePhase.Windup && AICombatRange.PhaseOf(true, 2) == RangePhase.Shot && AICombatRange.PhaseOf(true, 3) == RangePhase.After && AICombatRange.PhaseOf(false, 1) == RangePhase.Ready
            && AICombatRange.StraightState(1, 0f, true, false, false, 0f, false, false) && !AICombatRange.StraightState(3, 0f, true, false, false, 0f, false, false) && !AICombatRange.StraightState(1, 20f, false, false, false, 0f, false, false) && !AICombatRange.StraightState(1, 0f, true, true, false, 0f, false, false),
            "CRT the phase map (Anticipating · PreparingToShoot = the wind-up, Shooting = the shot, CeasingToShoot = after) and the straight state (one shot, no spread, not following)");

        // ---- PickSide: my side; a wall there → the other; walls both sides → forced
        {
            var g = new CombatGround(7);
            g.Build(0f, 0.2f, 0f, (x, y) => CombatGround.Open);
            var a = AICombatRange.PickSide(new V2(0f, 0.2f), new V2(-6f, 0f), new V2(1f, 0f), 1.25f, 0, g, 5.7f, 0.4f, 0.05f, out string pa, out bool fa, out int sa);
            var gw = new CombatGround(7);
            gw.Build(0f, 0.2f, 0f, (x, y) => y >= 1 ? CombatGround.Tile : CombatGround.Open);
            var b = AICombatRange.PickSide(new V2(0f, 0.2f), new V2(-6f, 0f), new V2(1f, 0f), 1.25f, 0, gw, 5.7f, 0.4f, 0.05f, out string pb, out bool fb, out int sb);
            var gc2 = new CombatGround(7);
            gc2.Build(0f, 0f, 0f, (x, y) => y != 0 ? CombatGround.Tile : CombatGround.Open);
            var c = AICombatRange.PickSide(new V2(0f, 0f), new V2(-6f, 0f), new V2(1f, 0f), 1.25f, 0, gc2, 5.7f, 0.4f, 0.05f, out string pc3, out bool fc, out int sc);
            Program.Check(pa == "side+" && !fa && sa == 1 && a.y > 0.99f && pb == "side-" && !fb && sb == -1 && b.y < -0.99f && fc,
                $"CRT PickSide: open → the side I am on ({pa} {a.x:F2},{a.y:F2}); a wall on it → the other ({pb}); a 1-wide corridor along the line → forced ({pc3})");
            // too little time: 1.25 tiles in 0.1 s cannot be walked → forced
            AICombatRange.PickSide(new V2(0f, 0f), new V2(-6f, 0f), new V2(1f, 0f), 1.25f, 1, g, 5.7f, 0.1f, 0.05f, out _, out bool ft, out _);
            Program.Check(ft, "CRT PickSide: a candidate that does not get out before the shot (0.1 s for 1.25 tiles) is not taken (forced)");
        }

        // ---- Step, frame by frame: early only when close, stand clear, one pass
        {
            var m = new RangeDodgeMemory();
            var w2 = AICombatRange.Step(new RangeShotIn { Now = 1f, Me = new V2(3f, 0f), Shooter = new V2(0f, 0f), Phase = RangePhase.Windup, WindupLeft = 0.2f, AimMe = true, Walk = 5.7f, Body = 0.3f }, m, R);
            var w1 = AICombatRange.Step(new RangeShotIn { Now = 1.1f, Me = new V2(3f, 0f), Shooter = new V2(0f, 0f), Phase = RangePhase.Windup, WindupLeft = 0.1f, AimMe = true, Walk = 5.7f, Body = 0.3f }, m, R);
            var mf = new RangeDodgeMemory();
            var f1 = AICombatRange.Step(new RangeShotIn { Now = 1.1f, Me = new V2(6f, 0f), Shooter = new V2(0f, 0f), Phase = RangePhase.Windup, WindupLeft = 0.05f, AimMe = true, Walk = 5.7f, Body = 0.3f }, mf, R);
            var s1 = AICombatRange.Step(new RangeShotIn { Now = 1.2f, Me = new V2(6f, 0.1f), Shooter = new V2(0f, 0f), Phase = RangePhase.Shot, AimMe = true, LineFrom = new V2(0.5f, 0f), LineDir = new V2(1f, 0f), HasLine = true, ShotN = 1, Walk = 5.7f, Body = 0.3f }, mf, R);
            var s2 = AICombatRange.Step(new RangeShotIn { Now = 1.4f, Me = new V2(6f, 1.4f), Shooter = new V2(0f, 0f), Phase = RangePhase.Shot, AimMe = true, LineFrom = new V2(0.5f, 0f), LineDir = new V2(1f, 0f), HasLine = true, ShotN = 1, Walk = 5.7f, Body = 0.3f }, mf, R);
            var s3 = AICombatRange.Step(new RangeShotIn { Now = 1.9f, Me = new V2(6f, 1.4f), Shooter = new V2(0f, 0f), Phase = RangePhase.Ready, AimMe = true, LineFrom = new V2(0.5f, 0f), LineDir = new V2(1f, 0f), HasLine = true, ShotN = 1, Walk = 5.7f, Body = 0.3f }, mf, R);
            var s4 = AICombatRange.Step(new RangeShotIn { Now = 2.0f, Me = new V2(6f, 1.4f), Shooter = new V2(0f, 0f), Phase = RangePhase.Ready, AimMe = true, ShotN = 1, Walk = 5.7f, Body = 0.3f }, mf, R);
            Program.Check(w2.Go && w2.Back && w2.MoveX > 0.99f && w1.Go && w1.Early && w1.Dodging && Math.Abs(w1.MoveX) < 0.01f && Math.Abs(w1.MoveY) > 0.99f
                && !f1.Go && f1.Back && f1.MoveX == 0f && f1.MoveY == 0f && s1.Go && !s1.Early && s1.MoveY > 0.99f && s1.ImpactIn > 0.2f && s2.Dodging && s2.MoveX == 0f && s2.MoveY == 0f && !s2.Passed && s3.Passed && !s3.Dodging && !s4.Dodging && !s4.Passed,
                $"CRT Step: 3 tiles (close) — at 0.2 s left the back-off (결함 1), at 0.1 s left the walk across the aim; 6 tiles — no walk in the wind-up (검수 11 S36: kept off to its end), the walk at the shot to the side I am on (impactIn {s1.ImpactIn:F2}); clear (1.4 ≥ 1.25) → stand; the pass once ({s3.PassGap:F2}), then nothing");
            // a locked aim: the line is final at the wind-up's start — the walk starts then
            var ml = new RangeDodgeMemory();
            var l1 = AICombatRange.Step(new RangeShotIn { Now = 1f, Me = new V2(6f, 0.1f), Shooter = new V2(0f, 0f), Phase = RangePhase.Windup, WindupLeft = 0.55f, AimMe = true, Locked = true, LineFrom = new V2(0f, 0f), LineDir = new V2(1f, 0f), HasLine = true, Walk = 5.7f, Body = 0.3f }, ml, R);
            var l2 = AICombatRange.Step(new RangeShotIn { Now = 1.53f, Me = new V2(6f, 0.1f), Shooter = new V2(0f, 0f), Phase = RangePhase.Windup, WindupLeft = 0.02f, AimMe = true, Locked = true, LineFrom = new V2(0f, 0f), LineDir = new V2(1f, 0f), HasLine = true, Walk = 5.7f, Body = 0.3f }, ml, R);
            Program.Check(!l1.Go && !l1.Dodging && l1.ImpactIn > 0.55f && l2.Go && l2.MoveY > 0.99f,
                $"CRT a locked aim (dontAllowReAimingDuringAntipation): the line is known in the wind-up — the walk starts there, when its time comes (검수 8 I3 LateMargin; impactIn {l1.ImpactIn:F2} → {l2.ImpactIn:F2})");
            // 검수 8 I3: a line passing 2.5 from me is not reacted to; a shot on me still far off waits for its time; then it walks
            var mfar = new RangeDodgeMemory();
            var fa = AICombatRange.Step(new RangeShotIn { Now = 1f, Me = new V2(8f, 2.5f), Shooter = new V2(0f, 0f), Phase = RangePhase.Shot, LineFrom = new V2(0.5f, 0f), LineDir = new V2(1f, 0f), HasLine = true, ShotN = 1, Walk = 5.7f, Body = 0.3f }, mfar, R);
            var mw = new RangeDodgeMemory();
            var w0 = AICombatRange.Step(new RangeShotIn { Now = 1f, Me = new V2(15f, 0f), Shooter = new V2(0f, 0f), Phase = RangePhase.Shot, AimMe = true, LineFrom = new V2(0.5f, 0f), LineDir = new V2(1f, 0f), HasLine = true, ShotN = 1, Walk = 5.7f, Body = 0.3f }, mw, R);
            var w9 = AICombatRange.Step(new RangeShotIn { Now = 1.7f, Me = new V2(15f, 0f), Shooter = new V2(0f, 0f), Phase = RangePhase.Ready, AimMe = true, ShotN = 1, Walk = 5.7f, Body = 0.3f }, mw, R);
            Program.Check(!fa.Dodging && !fa.Go && !w0.Dodging && w0.ImpactIn > 0.9f && w9.Go && w9.Dodging,
                $"CRT 검수 8 I3: a line 2.5 tiles off (> 1.1 + 1.0) — no reaction; a shot at me from 15 tiles (impactIn {w0.ImpactIn:F2}) — no walk yet, the walk when it is due ({w9.ImpactIn:F2})");
            // 검수 8 B1: the Shooting tick before the shot (Final): an early walk goes on, its line is the shot's; a '#0' shot is no shot
            var mb = new RangeDodgeMemory();
            var b1 = AICombatRange.Step(new RangeShotIn { Now = 1f, Me = new V2(3f, 0f), Shooter = new V2(0f, 0f), Phase = RangePhase.Windup, WindupLeft = 0.08f, AimMe = true, LineFrom = new V2(0f, 0f), LineDir = new V2(1f, 0f), HasLine = true, Walk = 5.7f, Body = 0.3f }, mb, R);
            var b2 = AICombatRange.Step(new RangeShotIn { Now = 1.08f, Me = new V2(3f, 0.2f), Shooter = new V2(0f, 0f), Phase = RangePhase.Windup, WindupLeft = 0f, Final = true, AimMe = true, LineFrom = new V2(0f, 0f), LineDir = new V2(1f, 0.05f), HasLine = true, Walk = 5.7f, Body = 0.3f }, mb, R);
            var b3 = AICombatRange.Step(new RangeShotIn { Now = 1.1f, Me = new V2(3f, 0.3f), Shooter = new V2(0f, 0f), Phase = RangePhase.Shot, AimMe = true, LineFrom = new V2(0f, 0f), LineDir = new V2(1f, 0.05f), HasLine = true, ShotN = 1, Walk = 5.7f, Body = 0.3f }, mb, R);
            var m0 = new RangeDodgeMemory();
            var z0 = AICombatRange.Step(new RangeShotIn { Now = 1f, Me = new V2(3f, 0f), Shooter = new V2(0f, 0f), Phase = RangePhase.Shot, AimMe = true, LineFrom = new V2(0f, 0f), LineDir = new V2(1f, 0f), HasLine = false, ShotN = 0, Walk = 5.7f, Body = 0.3f }, m0, R);
            Program.Check(b1.Go && b1.Early && b2.Dodging && !b2.Go && b2.MoveY > 0.99f && b3.Dodging && !b3.Go && b3.MoveY > 0.99f && m0.ShotN == -1 && !z0.Dodging && m0.Shots == 0,
                "CRT 검수 8 B1: the early walk goes on through the tick before the shot (one go a shot, the same side), and a Shooting tick with no shot seen (#0, no line) is no shot");
        }

        // ---- duels
        var res = new List<string>(); bool openOk = true;
        foreach (float dd in new[] { 3.5f, 4f, 6f, 10f, 14f })
        {
            var r = Run(R, Open, new V2(dd, 0f), new V2(0f, 0f), 30f);
            res.Add($"{dd:0.#}: {r}");
            if (r.Hits > 0 || r.Shots < 9 || r.Passes < r.Shots - 1 || r.Gos > r.Shots) openOk = false;
        }
        Program.Check(openOk, $"CRT duel, open ground, standing between shots (aim follows to the shot; 검수 8 B1: the shot one tick after the wind-up's end): no hit from 3.5 to 14 tiles, one go a shot at most — {string.Join(" | ", res)}");
        var near3 = Run(R, Open, new V2(3f, 0f), new V2(0f, 0f), 30f);
        Program.Check(near3.Early + near3.BackGo >= 1 && near3.Hits == 0 && near3.Gos <= near3.Shots, $"CRT duel 3 tiles (검수 8 B1: with the tick before the shot): the walk starts 0.1 s before the wind-up's end while close, no hit, one go a shot — {near3}");
        var near25 = Run(R, Open, new V2(2.6f, 0f), new V2(0f, 0f), 30f);
        Program.Check(near25.Hits == 0 && near25.Early + near25.BackGo >= 1 && near25.Gos <= near25.Shots, $"CRT duel 2.6 tiles (검수 8 B1: with the tick before the shot): no hit, one go a shot — {near25}");
        var near3NoTick = Run(R, Open, new V2(3f, 0f), new V2(0f, 0f), 30f, 0f, false, false, 2.5f, false);
        Program.Check(near3NoTick.Hits == 0, $"CRT duel 3 tiles, the shot on the wind-up's end (no tick; the old model): no hit — {near3NoTick}");
        // 검수 8 I1: a locked aim — every shot's walk starts in the wind-up (not the first only)
        var lockD = Run(R, Open, new V2(3f, 0f), new V2(0f, 0f), 12f, 0f, false, true);
        Program.Check(lockD.WindupGo >= 2 && lockD.WindupGo >= lockD.Shots - 1 && lockD.Hits == 0, $"CRT 검수 8 I1: a locked aim, shot after shot: the walk starts in the wind-up each time — {lockD}");
        // a wall beside me (the side I would pick is shut at 1 tile): the other side, no hit
        var wall = Run(R, (x, y) => y < 1, new V2(6f, 0.3f), new V2(0f, 0f), 30f);
        Program.Check(wall.Hits == 0 && wall.Shots >= 9 && wall.Forced == 0, $"CRT duel, a wall 0.7 tiles beside me: the other side, no hit — {wall}");
        // the corridor along the line (cs-hpleave-trap: 1 wide): no side to step to — forced, it hits
        var corr = Run(R, (x, y) => y == 0, new V2(5f, 0f), new V2(0f, 0f), 15f);
        Program.Check(corr.Forced > 0 && corr.Hits > 0, $"CRT duel, a 1-wide corridor along the line: forced, hit (the trap scene cannot be dodged) — {corr}");
        // the fight: close in obliquely in the cooldown, strike within reach (inside its min range it does not shoot)
        var fightA = Run(R, Open, new V2(10f, 0f), new V2(0f, 0f), 20f, 0f, true);
        var fightL = Run(R, Open, new V2(10f, 0f), new V2(0f, 0f), 20f, 0.1f, true);
        var fightL3 = Run(R, Open, new V2(10f, 0f), new V2(0f, 0f), 20f, 0.3f, true);
        Program.Check(fightA.Reached && fightA.Hits == 0 && fightA.Swings > 300 && fightL.Reached && fightL.Hits == 0 && fightL3.Reached && fightL3.Hits == 0,
            $"CRT duel, the fight from 10 tiles: oblique approach, the shots side-stepped, reached and struck (no lead: {fightA}; aim led by 0.1 s of my walk: {fightL}; 검수 8 S22, 0.3 s (the ghost's + 0.3 s): {fightL3})");

        // ---- 검수 8 I2: the kinds by the extraction's range state (monster-attacks.json raw, 2026-11-11): one single straight shot an attack
        {
            var rows = new (int id, string name, int pps, float spread, bool spreadNone, float tbs, float ad, bool reaim)[]
            {
                (3051, "CavelingShaman", 1, 0f, true, 0f, 0.3f, false), (3053, "CavelingHunter", 1, 0f, true, 0f, 0.3f, false), (3056, "CavelingScholar", 1, 0f, true, 0f, 0.3f, false),
                (3401, "GhostScholar", 1, 0f, true, 0f, 0.3f, false), (3551, "VoidCavelingShaman", 1, 0f, true, 0f, 0.3f, false), (3059, "CavelingAssassin", 1, 20f, false, 0.35f, 1f, true),
            };
            var ok = new List<string>();
            foreach (var r in rows) if (AICombatRange.StraightState(r.pps, r.spread, r.spreadNone, false, false, 0f, false, false, r.tbs, r.ad, r.reaim)) ok.Add(r.name);
            Program.Check(string.Join(",", ok) == "CavelingShaman,CavelingHunter,CavelingScholar,GhostScholar,VoidCavelingShaman"
                && !AICombatRange.StraightState(1, 0f, true, false, false, 0f, false, false, 0.35f, 1f, false) && !AICombatRange.StraightState(1, 0f, true, false, false, 0f, false, false, 0f, 0.3f, true)
                && AICombatRange.StraightState(1, 0f, true, false, false, 0f, false, false, 0.5f, 0.3f, false),
                $"CRT 검수 8 I2: ⑦r's kinds — {string.Join(",", ok)}; not CavelingAssassin (spread, every 0.35 s, re-aim); a shot every timeBetweenShots inside the attack or a re-aim while shooting is no single straight shot");
        }

        // ---- 검수 8 I3: 1 + 1 — a melee enemy on me and a Shaman far off
        {
            // the arbitration itself: the line x-axis from (0,0); me at (6, 0.2) inside it, or at (6, 1.5) clear; the melee foe at (6, -1)
            var mA = new RangeDodgeMemory { From = new V2(0f, 0f), Dir = new V2(1f, 0f) };
            var rIn = new RangeDodgeOut { Dodging = true, MoveX = 0f, MoveY = -1f, Need = 1.1f };   // the shot's step toward the melee foe
            var rAway = new RangeDodgeOut { Dodging = true, MoveX = 0f, MoveY = 1f, Need = 1.1f };  // … away from it
            var rHold = new RangeDodgeOut { Dodging = true, Hold = true, Need = 1.1f };
            var p1 = AICombatRange.Arbitrate(rIn, mA, new V2(6f, 0.2f), 5.7f, true, new V2(0f, 1f), false, true, new V2(6f, -1f), out V2 v1, out _);
            var p2 = AICombatRange.Arbitrate(rAway, mA, new V2(6f, 0.2f), 5.7f, true, new V2(1f, 0f), false, true, new V2(5f, 0.2f), out V2 v2, out bool pr2);
            var p3 = AICombatRange.Arbitrate(rHold, mA, new V2(6f, 1.5f), 5.7f, false, new V2(-0.6f, -0.8f), true, true, new V2(3f, 0f), out V2 v3, out bool pr3);
            var p4 = AICombatRange.Arbitrate(rHold, mA, new V2(6f, 1.5f), 5.7f, false, new V2(0f, 1f), true, true, new V2(6f, 3f), out V2 v4, out bool pr4);
            var p5 = AICombatRange.Arbitrate(default, mA, new V2(6f, 0f), 5.7f, false, new V2(1f, 0f), true, true, new V2(7f, 0f), out V2 v5, out bool pr5);
            Program.Check(p1 == AICombatRange.OverPick.MeleeFirst && v1.y > 0.99f && p2 == AICombatRange.OverPick.Range && v2.y > 0.99f && !pr2
                && p3 == AICombatRange.OverPick.StandClear && v3.Len < 1e-4f && pr3 && p4 == AICombatRange.OverPick.BodyClear && v4.y > 0.99f && pr4 && p5 == AICombatRange.OverPick.Body && pr5,
                "CRT 검수 8 I3 Arbitrate: the melee dodge first when the shot's step goes toward the melee enemy; the shot's step when it goes away from it (swing off); clear of the line: the body's walk back into it stands — the swing kept — a walk that keeps clear goes on; no shot: the body");
            // 검수 9 I4: holding clear 1.5 off the line, the Caveling at (6, 2.7) winds up, its dodge (0, -1) goes toward the line
            var rH = new RangeDodgeOut { Dodging = true, Hold = true, Need = 1.1f, ImpactIn = 0.3f };
            var q1 = AICombatRange.Arbitrate(rH, mA, new V2(6f, 1.5f), 5.7f, true, new V2(0f, -1f), false, true, new V2(6f, 2.7f), out V2 u1, out _, 0.4f, 1.8f);   // no time to wait, no slide share → the melee dodge
            var q2 = AICombatRange.Arbitrate(rH, mA, new V2(6f, 1.5f), 5.7f, true, new V2(0f, -1f), false, true, new V2(6f, 2.7f), out V2 u2, out _, 0.9f, 1.8f);   // its hit late → wait for the shot
            var q3 = AICombatRange.Arbitrate(rH, mA, new V2(6f, 1.5f), 5.7f, true, new V2(-0.6f, -0.8f), false, true, new V2(6.9f, 2.7f), out V2 u3, out _, 0.45f, 1.8f);   // a share along the line gets out of reach → slide
            var rF = new RangeDodgeOut { Dodging = true, Hold = true, Need = 1.1f, ImpactIn = 0.05f };
            var q4 = AICombatRange.Arbitrate(rF, mA, new V2(6f, 1.5f), 5.7f, true, new V2(0f, -1f), false, true, new V2(6f, 2.7f), out V2 u4, out _, 0.4f, 1.8f);    // the shot there before I reach the line → the melee dodge
            Program.Check(q1 == AICombatRange.OverPick.MeleeFirst && u1.y < -0.99f && q2 == AICombatRange.OverPick.WaitShot && u2.Len < 1e-4f && q3 == AICombatRange.OverPick.Slide && u3.x < -0.99f && Math.Abs(u3.y) < 1e-4f && q4 == AICombatRange.OverPick.MeleeFirst,
                $"CRT 검수 9 I4 Arbitrate: holding clear, a melee wind-up whose dodge goes toward the line — never stands into the melee hit: the melee dodge ({q1}), its hit late enough → wait for the shot then dodge ({q2}), a share along the line out of its reach ({q3}); the shot there first ({q4})");
            var a = OnePlusOne(R, 14f, true); var b = OnePlusOne(R, 14f, false); var c6 = OnePlusOne(R, 6f, true);
            var hx = OnePlusOne(R, 14f, true, 30f, 1.6f, 1.2f);
            Program.Check(hx.HoldTell > 0 && hx.MeleeFirst + hx.Slide + hx.WaitShot > 0 && hx.StoodInTell <= hx.WaitShot && hx.MeleeHits <= b.MeleeHits && hx.RangeHits == 0,
                $"CRT 검수 9 S30 1+1, the shots passing 1.6 beside me on the far side from the Caveling (every 1.8 s): its wind-ups come while I hold, the melee dodge / slide / wait run, no stand into a melee hit — {hx}; no Shaman: meleeHits {b.MeleeHits}");
            Program.Check(c6.RangeHits <= 1 && c6.StoodNoSwing == 0, $"CRT 검수 8 I3 1+1, the Shaman 6 tiles off (reference): {c6}");
            Program.Check(a.RangeHits == 0 && a.StoodNoSwing == 0 && a.MaxRangeRun <= 0.5f && a.Swings >= b.Swings * 0.8f && a.MeleeHits <= b.MeleeHits + 1 && a.Shots >= 3,
                $"CRT 검수 8 I3 1+1 (Caveling on me, Shaman 14 tiles): the shots side-stepped late and short (the longest step {a.MaxRangeRun:F2} s), never standing with the swing off for a far shot, the melee dodge first — with: {a}; no Shaman: {b}");
        }

        // ---- 실기 8e42de5a 결함 1: a wind-up started at 2.3~3.2 tiles while the body walks in — 8e42de5a shot from 1.0~1.5 tiles (hit);
        // now it backs off to SafeDist through the wind-up and steps out at the shot
        {
            var rows = new List<string>(); bool newOk = true, oldHits = false, oldNear = true;
            foreach (float d0 in new[] { 2.3f, 2.6f, 3.0f, 3.2f })
                foreach (float lead in new[] { 0f, 0.3f })
                {
                    var nw = CloseRun(R, d0, false, lead); var od = CloseRun(R, d0, true, lead);
                    rows.Add($"{d0:0.0}/{lead:0.0}: new hit={(nw.hit ? 1 : 0)}@{nw.distAtShot:F2} back={nw.backGo} | old hit={(od.hit ? 1 : 0)}@{od.distAtShot:F2}");
                    if (nw.hit || nw.distAtShot < 3.5f || nw.backGo != 1) newOk = false;
                    if (od.hit) oldHits = true;
                    if (od.distAtShot > 1.6f) oldNear = false;
                }
            Program.Check(newOk && oldHits && oldNear && Math.Abs(AICombatRange.SafeDist(R, 5.7f, 0.3f) - 5.06f) < 0.05f,
                $"CRT 결함 1: the wind-up seen, the body walking in — new: backs off (one go a shot), shot from ≥ 3.5 tiles, no hit; the 8e42de5a body: shot from 1.0~1.6 tiles, hit (SafeDist {AICombatRange.SafeDist(R, 5.7f, 0.3f):F2}) — {string.Join(" | ", rows)}");
            // seen late, already 1.2 tiles off (the min range not asked): what is left of the wind-up is walked back
            var late = CloseRun(R, 1.2f, false);
            Program.Check(!late.hit && late.distAtShot >= 3.5f, $"CRT 결함 1: a wind-up at 1.2 tiles (worst case): backed off to {late.distAtShot:F2}, no hit");
            // Hunter (tell 1.95, 25 tiles/s, radius 0.2): SafeDist ≈ 6.9 (검수 11 S35: + the spawn point 0.5), the long wind-up walks it
            AIGameFacts.Monster(3053, 0, out var gh2); var RH = RangeProfile.FromFacts(gh2);
            var hu = CloseRun(RH, 2.4f, false);
            Program.Check(!hu.hit && hu.distAtShot >= AICombatRange.SafeDist(RH, 5.7f, 0.3f) - 0.5f, $"CRT 결함 1 Hunter: SafeDist {AICombatRange.SafeDist(RH, 5.7f, 0.3f):F2}, shot from {hu.distAtShot:F2}, hit={(hu.hit ? 1 : 0)}");
            // Arbitrate while keeping off: the melee dodge first; the body's walk in stands, a walk that keeps BackDist goes on
            var mk = new RangeDodgeMemory { ShooterAt = new V2(0f, 0f) };
            var keep = new RangeDodgeOut { Dodging = true, Back = true, BackDist = 4.3f };
            var k1 = AICombatRange.Arbitrate(keep, mk, new V2(4.4f, 0f), 5.7f, false, new V2(-1f, 0f), false, true, new V2(0f, 0f), out V2 kv1, out _);
            var k2 = AICombatRange.Arbitrate(keep, mk, new V2(4.4f, 0f), 5.7f, false, new V2(1f, 0f), false, true, new V2(0f, 0f), out V2 kv2, out _);
            var k3 = AICombatRange.Arbitrate(keep, mk, new V2(4.4f, 0f), 5.7f, true, new V2(0f, 1f), false, true, new V2(0f, 0f), out V2 kv3, out _);
            Program.Check(k1 == AICombatRange.OverPick.StandClear && kv1.Len < 1e-4f && k2 == AICombatRange.OverPick.BodyClear && k3 == AICombatRange.OverPick.MeleeFirst,
                "CRT 결함 1 Arbitrate (keeping off a wind-up): a walk in stands, a walk that keeps the distance goes on, a melee dodge first");
        }
        // ---- 실기 8e42de5a 결함 4: the off-target clock starts at this take (a stale 'no' of the last stretch does not end the new take at once)
        {
            var P0 = new CombatScriptParams();
            Program.Check(!AICombatScript.OffTarget(false, 10f, 20f, 20.05f, P0) && AICombatScript.OffTarget(false, 10f, 20f, 21.05f, P0) && !AICombatScript.OffTarget(true, 10f, 20f, 25f, P0) && AICombatScript.OffTarget(false, 18f, 0f, 19.5f, P0),
                "CRT 결함 4: off target for 1 s counted from the later of its last targeting and the take — not at the take's first frame");
            string skc = Code(Src("AICombatScriptSkill.cs"));
            Program.Check(System.Text.RegularExpressions.Regex.Matches(skc, @"AICombatScript\.OffTarget\(target\.TargetsMe, target\.TargetsMeAt, StartTime, now, P\)").Count == 2 && !skc.Contains("now - target.TargetsMeAt >= P.HoldOffTargetSeconds"),
                "CRT 결함 4 wiring: the hold's and the flight-retry's off-target ends use it");
        }
        {
            string flc = Code(Src("AICombatScriptSkill.Flee.cs")), rgc = Code(Src("AICombatScriptSkill.Range.cs"));
            Program.Check(flc.Contains("bool jumpOrCharge = chargeDodge != \"\" || (target != null && (JumpKind(target) || CommitKind(target)));") && flc.Contains("jumpOrCharge ? -1f : MeleeIn(target), jumpOrCharge ? 0f : target != null ? target.Zone : 0f,")
                && rgc.Contains("dropSeen = _rLastHp > 0 && hpNow >= 0 && hpNow < _rLastHp ? _rLastHp - hpNow : 0;") && rgc.Contains("_rHitGap = RangeHitGap(confirmedRec, recAt, recMeX, recMeY, now);") && rgc.Contains("hitGap={(_rHitGap >= 0f ?"),
                "CRT 검수 10 I5 · 결함 2 · 3 wiring: the flight sends no Slide / wait against a charge or a jump; a drop is seen between calls (not by this frame's hurt flag), the end line has the gap one hit delay before it");
        }
        // ---- 재실기 85b6ae6d 결함 3: the ranged walk with no ranged enemy in range (rn null) while a shot is dodged — EndStep picks it, the
        // flight walks from the enemy it started with or stands (no RangedWalk(null): the NRE of held-ranged #20)
        {
            string fl3 = Code(Src("AICombatScriptSkill.Flee.cs"));
            int cw = fl3.IndexOf("case AICombatFlee.FlightEndStep.RangedWalk:"), ce = fl3.IndexOf("case AICombatFlee.FlightEndStep.AggroEnd:");
            string cs = cw > 0 && ce > cw ? fl3.Substring(cw, ce - cw) : "";
            Program.Check(AICombatFlee.EndStep(true, false || true && true, false, true, false) == AICombatFlee.FlightEndStep.RangedWalk
                && cs.Contains("var rf = rn ?? (sense.By.TryGetValue(_fRangedFoe, out var rf0) ? rf0 : null);") && cs.Contains("if (rf == null) return WithFleeEat(server, player, sense, now, RangeFleeInput(server, player, sense, float2.zero, now));")
                && cs.Contains("RangedWalk(server, player, sense, rf, now)") && !cs.Contains("RangedWalk(server, player, sense, rn, now)"),
                "CRT 재실기 결함 3: EndStep gives the ranged walk with no ranged enemy near while a shot is dodged — the case walks from the one it started with (rf), else stands; never RangedWalk(rn) with rn null");
        }
        // ---- Unified RangedOpenEntry: ranged/beam/mortar 0-frame entry, straight-shooter hit window, and memory-only continuation during active combat
        {
            var P1 = new CombatScriptParams();
            bool eBeam = AICombatScript.RangedOpenEntry(true, false, true, 0f, true, -1f, false, 12f, 15f, P1);
            bool ePureShooter = AICombatScript.RangedOpenEntry(true, true, false, -1f, true, -1f, false, 12f, 15f, P1);
            bool eRecentHit = AICombatScript.RangedOpenEntry(true, true, false, -1f, false, 1f, false, 5f, 15f, P1);
            bool eOldHit = AICombatScript.RangedOpenEntry(true, true, false, -1f, false, 3f, false, 5f, 15f, P1);
            bool eIdleShooter = AICombatScript.RangedOpenEntry(true, true, false, -1f, false, -1f, false, 5f, 15f, P1);
            bool eBlocked = AICombatScript.RangedOpenEntry(true, true, true, 0f, true, -1f, true, 12f, 15f, P1);
            bool eFar = AICombatScript.RangedOpenEntry(true, false, true, 0f, true, -1f, false, 17f, 15f, P1);
            bool eNoCap = AICombatScript.RangedOpenEntry(false, true, true, 0f, true, -1f, false, 10f, 15f, P1);
            bool eNoRangeMax = AICombatScript.RangedOpenEntry(true, false, true, 0f, true, -1f, false, 17.5f, 0f, P1)
                && !AICombatScript.RangedOpenEntry(true, false, true, 0f, true, -1f, false, 19f, 0f, P1);
            bool eMortarIdleNoMem = !AICombatScript.RangedOpenEntry(true, false, false, -1f, true, -1f, false, 12f, 15f, P1);
            bool eMemOnlyEntryOff = !AICombatScript.RangedOpenEntry(true, false, false, 2f, false, -1f, false, 12f, 15f, P1, allowMemory: false);
            bool eMemOnlyKeepOn = AICombatScript.RangedOpenEntry(true, false, false, 2f, false, -1f, false, 12f, 15f, P1, allowMemory: true);
            Program.Check(eBeam && ePureShooter && eRecentHit && !eOldHit && !eIdleShooter && !eBlocked && !eFar && !eNoCap && eNoRangeMax
                && eMortarIdleNoMem && eMemOnlyEntryOff && eMemOnlyKeepOn
                && !AIBaseGuard.IsCombatThreat(new EnemyReach { known = false, flyReach = false, move = EnemyMove.Ranged }, 5f, 12f, false, true),
                "CRT RangedOpenEntry: straight shooter / beam / mortar rules, recent vs old hit, memory-only blocked for new entry and allowed during active combat, IsCombatThreat unchanged");

            // Mortar cycle (2.45s attack + 3.0s cooldown) through both CombatMode and Hook/Safety:
            // entry requires live attack (allowMemory=false), ongoing combat keeps threat & Mine>0 via allowMemory=true without CloseModeNoThreat oscillation.
            bool modeOn = false; float lastThreat = -99f; int enters = 0, exits = 0, closedNoThreat = 0; float lastRangedAt = -999f;
            var hookSt = new CombatScriptState(1);
            var mortarInfo = new CombatThreatInfo { Name = "NatureCicadaEnemy", Known = true, Facts = GameFactsHit.Found, OtherAttacks = "mortar" };
            for (int step = 0; step < 30; step++)
            {
                float t = step * 0.5f;
                float phase = t % 5.45f;
                bool attacking = phase < 2.45f;
                if (attacking) lastRangedAt = t;
                float ago = lastRangedAt > -900f ? t - lastRangedAt : -1f;
                bool threat = AICombatScript.RangedOpenEntry(true, false, attacking, ago, attacking, -1f, false, 12f, 15f, P1, allowMemory: modeOn);
                var ev = AICombatMode.Step(ref modeOn, ref lastThreat, threat, false, t);
                if (ev == CombatModeEvent.Entered) enters++;
                if (ev == CombatModeEvent.Exited) exits++;
                var ho = AICombatScript.Hook(
                    new CombatHookIn { Supported = true, FightOn = modeOn, FightN = 1, Candidate = threat, LightThreat = threat, Now = t },
                    hookSt, P1,
                    taking =>
                    {
                        bool allowMem = !taking;
                        bool rOpen = AICombatScript.RangedOpenEntry(true, false, attacking, ago, attacking, -1f, false, 12f, 15f, P1, allowMemory: allowMem);
                        bool targetsMe = attacking || (rOpen && allowMem);
                        var mine = targetsMe ? new[] { mortarInfo } : Array.Empty<CombatThreatInfo>();
                        int others = rOpen && !targetsMe ? 1 : 0;
                        var safety = AICombatScript.Safety(mine, others, taking, P1, out string why);
                        return new CombatObserved { FightOn = modeOn, FightN = 1, Threats = rOpen ? 1 : 0, Mine = mine.Length, Safety = safety, SafetyWhy = why, Category = CombatFightCategory.OtherKind };
                    },
                    () => true, () => false);
                if (ho.CloseModeNoThreat) closedNoThreat++;
            }
            Program.Check(enters == 1 && exits == 0 && modeOn && closedNoThreat == 0,
                $"CRT RangedOpenEntry mortar cycle: enters={enters}, exits={exits}, modeOn={modeOn}, closedNoThreat={closedNoThreat}");

            string bh1 = Code(Src("AIBrain.CombatScript.cs")), lp1 = Code(Src("AIBrain.Loop.cs"));
            Program.Check(bh1.Contains("bool allowRangedMem = !taking;")
                && bh1.Contains("bool rangedOpen = !observedThreat && CombatScriptRangedOpen(enemy.e, now, allowRangedMem);")
                && bh1.Contains("if (rangedOpen) AIEdge.RecordRangedOpenThreat(enemy.e, enemy.id, enemy.d);")
                && bh1.Contains("bool allowMem = AICombatChoices.On;")
                && !bh1.Contains("Shooter(f) && f.Kind.Melee")
                && lp1.Contains("AIEdge.ObserveAnyThreat(server, player, o.enemies, Settings().combatRange) || CombatScriptRangedOpenAny(now)")
                && lp1.Contains("threats.Count > 0 || CombatScriptRangedOpenAny(now)"),
                "CRT RangedOpenEntry wiring: CombatScriptObserve separates entry vs active-combat memory, CombatScriptRangedOpenAny gates memory by AICombatChoices.On, and noMelee Shooter restriction removed");
        }
        // ---- 재실기 85b6ae6d 결함 2 · S38: what a drop in a shot's watch is
        {
            bool h0 = AICombatRange.ShotHit(76, true, 0.30f, 0.20f, false, true, 13, 20, out string w0);
            bool h1 = AICombatRange.ShotHit(40, false, 0.30f, 0.20f, false, false, 13, 20, out string w1);
            bool h2 = AICombatRange.ShotHit(76, true, 0.02f, 0.20f, false, false, 13, 20, out string w2);
            bool h3 = AICombatRange.ShotHit(80, true, 0.30f, 0.20f, true, false, 13, 20, out string w3);
            bool h4 = AICombatRange.ShotHit(26, true, 0.30f, 0.20f, false, true, 13, 20, out string w4);
            bool h5 = AICombatRange.ShotHit(26, true, 0.30f, 0.20f, false, false, 13, 20, out _);
            Program.Check(h0 && !h1 && w1 == "nothurt" && !h2 && w2 == "early" && !h3 && w3 == "melee" && !h4 && w4 == "burn" && h5 && Math.Abs(AICombatRange.EarliestHit(6f, R, 0.3f) - (6f - 1.3f) / 13f) < 1e-4f,
                $"CRT 재실기 결함 2 · S38: a shot's hit — not the test tool's health set ({w1}), not before its flight ({w2}), not with another's melee due ({w3}), not two burn ticks ({w4}); a 76 is ({w0})");
        }
        // ---- 검수 10 S32: a Slide into a wall is no slide (the melee dodge)
        {
            var mS = new RangeDodgeMemory { From = new V2(0f, 0f), Dir = new V2(1f, 0f) };
            var rH2 = new RangeDodgeOut { Dodging = true, Hold = true, Need = 1.1f, ImpactIn = 0.3f };
            var gw2 = new CombatGround(7); gw2.Build(6f, 1.5f, 0f, (x, y) => x <= 5 ? CombatGround.Tile : CombatGround.Open);
            var s1 = AICombatRange.Arbitrate(rH2, mS, new V2(6f, 1.5f), 5.7f, true, new V2(-0.6f, -0.8f), false, true, new V2(6.9f, 2.7f), out _, out _, 0.45f, 1.8f, gw2);
            Program.Check(s1 == AICombatRange.OverPick.MeleeFirst, $"CRT 검수 10 S32: the slide's way shut on the walk map → the melee dodge ({s1})");
        }

        // ---- the oblique approach
        {
            var g = new CombatGround(7); g.Build(8f, 0f, 0f, (x, y) => CombatGround.Open);
            var w = AICombatRange.Oblique(new V2(8f, 0f), new V2(0f, 0f), 1, g, R, 0.7f, out int s1);
            double ang = Math.Acos(Math.Max(-1.0, Math.Min(1.0, -w.x))) * 180.0 / Math.PI;
            var wn = AICombatRange.Oblique(new V2(2.5f, 0f), new V2(0f, 0f), 1, g, R, 0.7f, out _);
            var gb = new CombatGround(7); gb.Build(8f, 0f, 0f, (x, y) => y >= 1 ? CombatGround.Tile : CombatGround.Open);
            var wb = AICombatRange.Oblique(new V2(8f, 0.4f), new V2(0f, 0.4f), 1, gb, R, 0.7f, out int sb);
            Program.Check(Math.Abs(ang - 35.0) < 0.5 && w.y > 0f && s1 == 1 && wn.x < -0.999f && sb == -1 && wb.y < 0f,
                $"CRT oblique: 35° off the line ({ang:F1}°, toward the + side), straight within 3 tiles, the shut side → the other ({sb})");
        }

        // ---- the handoff: ⑦r taken with the R body's kind; without RangeKnown (combatrange.off, or the state not straight) ⑦c as before
        {
            var P = new CombatScriptParams();
            var sh = new CombatThreatInfo { Name = "CavelingShaman", Known = true, Melee = true, Range = true, Facts = GameFactsHit.Found, OtherAttacks = "range", RangeKnown = true };
            var off = sh; off.RangeKnown = false;
            var cat = AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = sh, HasMelee = true });
            var catOff = AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = off, HasMelee = true });
            var boss = sh; boss.Boss = true; var many = sh; many.OtherAttacks = "range,mortar";
            Program.Check(AICombatRange.Ok(sh) && !AICombatRange.Ok(off) && !AICombatRange.Ok(boss) && !AICombatRange.Ok(many) && cat == CombatFightCategory.Ranged && catOff == CombatFightCategory.OtherKind
                && AICombatScript.Safety(new[] { sh }, 0, true, P, out _) == CombatSafety.Ok && AICombatScript.Safety(new[] { off }, 0, true, P, out _) == CombatSafety.Unsupported
                && AICombatHandoff.ScriptTakes(cat) && AICombatHandoff.HasBody(cat) && AICombatHandoff.Word(cat) == "⑦r-range",
                "CRT handoff: a melee + straight-shot kind with RangeKnown is ⑦r — the valve passes it, the script takes it; without (combatrange.off / not straight / boss / another attack) ⑦c as before");
            Program.Check(AICombatHandoff.Answer(CombatHandBranch.Stuck, cat) == CombatHandAnswer.Flee && AICombatHandoff.Answer(CombatHandBranch.NonHealthCannotFlee, cat) == CombatHandAnswer.FightOn
                && AICombatHandoff.CannotFleeAnswer(cat, true) == CombatHandAnswer.FightOn && AICombatHandoff.CannotFleeAnswer(cat, false) == CombatHandAnswer.Hold
                && AICombatHandoff.CannotFleeAnswer(catOff, true) == CombatHandAnswer.FightOn && AICombatHandoff.CannotFleeAnswer(catOff, true, true) == CombatHandAnswer.FleeRetry,
                "CRT answers ⑦r/⑦c: ⑦r and ⑦c fight on with a weapon when flight is blocked; bossFlee forces FleeRetry");
            // the real Shaman record through the kind test
            AIGameFacts.Monster(3051, 0, out var g51);
            var ks = g51.attacks.ConvertAll(a => a.kind);
            var real = new CombatThreatInfo { Name = "CavelingShaman", Known = true, Melee = ks.Contains("melee"), Range = ks.Contains("range"), Facts = GameFactsHit.Found, OtherAttacks = AICombatScript.OtherAttacks(ks), RangeKnown = RangeProfile.FromFacts(g51).Straight };
            Program.Check(AICombatRange.Ok(real), $"CRT the Shaman's record (attacks [{string.Join(",", ks)}], other '{real.OtherAttacks}') is the R body's kind");
        }

        // ---- the wiring
        string se = Code(Src("AICombatSense.cs")), sk = Code(Src("AICombatScriptSkill.cs")), fl = Code(Src("AICombatScriptSkill.Flee.cs")), rg = Code(Src("AICombatScriptSkill.Range.cs")), rr = Code(Src("AIRangeRead.cs")), sw = Code(Src("AICombatSwitch.cs"));
        Program.Check(se.Contains("if (k.Known && k.Range) { try { AIRangeRead.Read(em, e, player, f.Pos, st.T, now, f, st.TickRate > 0f ? 1f / st.TickRate : 0f); } catch { } }") && se.Contains("RangeKnown = k.RangeP != null && k.RangeP.Straight && AIRangeRead.StraightOf(em, e)")
            && se.Contains("k.RangeP = RangeProfile.FromFacts(gm);") && rr.Contains("f.RangeAimMe = AIJumpRead.Resolve(em, c.aimingAtEntity) == player;") && rr.Contains("var dir = new float2(c.shootDirection.x, c.shootDirection.z);")
            && rr.Contains("if (f.RangePhase == RangePhase.Shot && c.shotsDone <= 0) { f.RangePhase = RangePhase.Windup; f.RangeFinal = true; f.RangeLeft = 0f; }")
            && rr.Contains("c.timeBetweenShots, c.attackDuration, c.allowReAimingWhileShooting);"),
            "CRT wiring (3.4 '원거리'): the sense reads the range state every frame (the phase, the aim at me resolved, the shot's line), the kind's profile from the record, the valve's RangeKnown");
        int rd = fl.IndexOf("bool rDodge = RangeDodge(server, player, now, sense, \"flee\", out float2 rMove);"), sws = fl.IndexOf("switch (AICombatFlee.EndStep(");
        Program.Check(rd > 0 && sws > rd && fl.Contains("if (rDodge && !_rLast.Waits) return WithFleeEat(server, player, sense, now, RangeFleeInput(server, player, sense, rMove, now));")
            && fl.IndexOf("if (rDodge)\n        {") > fl.IndexOf("if (target != null && JumpKind(target))") && fl.IndexOf("if (rDodge)\n        {") < fl.IndexOf("bool attackOn = dodgeFoe != null")
            && fl.Contains("if (rDodge && !RangeKeepsClear(sense, bi.move)) { bi.move = float2.zero; StopWalk(); }")
            && fl.Contains("AICombatFlee.EndStep(_fRangedWalk, rn != null || rDodge && _fRangedWalk, now - _fStartAt >= limit, aggroOff && !rDodge, clearDue && !rDodge)"),
            "CRT wiring (3.3 R '달아남에 겹침'; 검수 8 I3): the flight steps out of a shot — also on the ranged walk away (a shot from behind) — after the chaser's own dodge (Arbitrate), its walk on while it keeps me clear; the aggro / 10-tile ends wait for the shot to pass");
        Program.Check(sk.Contains("RangeOver(server, player, now, sense, target, ref o, _st.FleeRetry ? \"retry\" : _st.HoldNoStrike ? \"hold\" : \"fight\");") && sk.Contains("if (RangeDodge(server, player, now, sense, \"retry\", out float2 rdm))")
            && sk.IndexOf("RangeOver(server, player, now, sense, target, ref o,") > sk.IndexOf("AICombatScript.RetryKeepOut(ref o,") && rg.Contains("var pick = AICombatRange.Arbitrate(_rLast, _rm,") && rg.Contains("o.MoveX = mv.x; o.MoveY = mv.y; o.Primary = prim;")
            && rg.Contains("if (gap < c.Kind.RangeP.Need + c.Kind.RangeP.ReactPad && along > -0.5f) t = 0f;") && rg.Contains("_rSeenBy[f.E] = _rm.ShotN;"),
            "CRT wiring (검수 8 I3 · S23): over the fighting body (the fight, the hold, the flight tried again — after its keep-out), the shot's dodge through Arbitrate (the melee dodge first, the swing kept while clear); only a line within reach is picked; the shots seen per shooter");
        Program.Check(rg.Contains("COMBAT-SCRIPT dodge kind=range go fight=#") && rg.Contains("COMBAT-SCRIPT dodge kind=range end fight=#") && rg.Contains("moved={(_rMoved ? 1 : 0)}") && rg.Contains("hit={(_rHit ? 1 : 0)}")
            && !sw.Contains("combatrange.off"),
            "CRT wiring (6.3 'dodge kind='): the go / end lines (moved, hit) for the tally; combatrange.off removed (always enabled)");
    }
}
