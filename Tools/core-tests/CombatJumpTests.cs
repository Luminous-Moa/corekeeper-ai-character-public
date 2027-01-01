// CJT: 전투 전종 P2 (2026-11-22; 전투 전종 설계 개정 2 — 3.3 J, 3.8, 6.1 CJT; review-1 I5 · I6 · I7, review-2 R2-I5): the jump body
// (Core/AICombatJump.cs) in a duel model of a jump slime, with the measured red slime numbers [측정 design-2d 5.2: wind-up 0.55,
// air 0.45, the landing on the target's place at the air's start (one jump 1.6~1.9 tiles), 1.91 not hit / 0.92 hit, the side
// step 8/8, a swing walks 40 %]. The model's hit: my centre within 1.5 of the landing's centre at the landing (between the
// measured 0.92 hit and 1.91 not hit).
//   - red: the dodge starts on the air's first frame, every landing ≥ 2.0 from my centre, no new swing within 0.45 s before
//     the air, killed; blue (air 1.0), lava (0.7) likewise; pinned against walls (0.35 tiles of room): forced, the hit share kept
//   - a slow cell (0.6): no dodge candidate ends on one; standing on a slow patch: relocated off it
//   - the same 0.6 / 0.9 as my CONDITION (R2-I5): the walk cannot make 2.1 tiles — the strike gate shuts and the body keeps out of
//     reach before a wind-up; the condition over: it closes in again and kills
//   - the profile from the game facts, the kind test, SlowMult, the phase map, the handoff (⑦b taken, the valve passes a jump-only
//     kind, jump + no melee weapon runs away) and the wiring
using System;
using System.Collections.Generic;
using System.IO;

public static class CombatJumpTests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
    static string Code(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"//[^\n]*", "");

    sealed class DuelResult
    {
        public bool Killed; public int Jumps, Hits, SwingsInStop, SwingsInLanded, Swings, AirDodgeFirst, Forced, Relocations, KeepAway, SwingsWhileSlow, PicksOnSlow;
        public float MinLandDist = 99f, MinDistWhileKeep = 99f; public float KilledAt = -1f;
        public override string ToString() => $"killed={(Killed ? 1 : 0)}@{KilledAt:F1} jumps={Jumps} hits={Hits} swings={Swings} swingsInStop={SwingsInStop} swingsInLanded={SwingsInLanded} airDodgeFirst={AirDodgeFirst} forced={Forced} minLand={MinLandDist:F2} relocations={Relocations} keepAway={KeepAway} swingsWhileSlow={SwingsWhileSlow} minDistKeep={MinDistWhileKeep:F2}";
    }

    // world: cell open? cell slow? (tile coordinates); condition(t): my slow-condition multiplier at time t
    static DuelResult Duel(JumpProfile J, Func<int, int, bool> open, Func<int, int, bool> slow, Func<float, float> condition, float meX = 0f, float meY = 0f, float foeX = 4f, float foeY = 0f, float seconds = 40f, int swingsToKill = 6, float hitR = 1.5f)
    {
        var r = new DuelResult();
        var m = new CombatJumpMemory(); var g = new CombatGround(7);
        float dt = 0.02f, walk0 = 5.7f, slimeChase = 1.5f;
        var me = new V2(meX, meY); var foe = new V2(foeX, foeY);
        var phase = CombatJumpPhase.Ready; float ptimer = 0f, airStart = -99f; V2 land = me, airFrom = foe;
        float swingLeft = 0f, moveSince = -1f, groundAt = -99f; int dealt = 0;
        for (float t = 0f; t < seconds; t += dt)
        {
            if (groundAt < 0f || t - groundAt >= 0.25f || g.Stale(me.x, me.y, t, 0.25f)) { g.Build(me.x, me.y, t, (x, y) => open(x, y) ? CombatGround.Open : CombatGround.Tile, slow); groundAt = t; }
            float cond = condition(t);
            // ---- the slime
            float dist = (float)Math.Sqrt((foe.x - me.x) * (foe.x - me.x) + (foe.y - me.y) * (foe.y - me.y));
            if (phase == CombatJumpPhase.Ready)
            {
                if (dist <= J.Range) { phase = CombatJumpPhase.Windup; ptimer = J.Tell; }
                else { foe = new V2(foe.x + (me.x - foe.x) / dist * slimeChase * dt, foe.y + (me.y - foe.y) / dist * slimeChase * dt); }
            }
            else if (phase == CombatJumpPhase.Windup)
            {
                ptimer -= dt;
                if (ptimer <= 0f)
                {
                    phase = CombatJumpPhase.Air; ptimer = J.Air; airStart = t; airFrom = foe;
                    float d = Math.Min(dist, J.JumpTiles);
                    land = dist > 1e-4f ? new V2(foe.x + (me.x - foe.x) / dist * d, foe.y + (me.y - foe.y) / dist * d) : me;
                    r.Jumps++;
                }
            }
            else if (phase == CombatJumpPhase.Air)
            {
                ptimer -= dt;
                float k = Math.Max(0f, Math.Min(1f, 1f - ptimer / J.Air));
                foe = new V2(airFrom.x + (land.x - airFrom.x) * k, airFrom.y + (land.y - airFrom.y) * k);
                if (ptimer <= 0f)
                {
                    foe = land; phase = CombatJumpPhase.Landed; ptimer = 0.5f;   // the landing's pause (JumpAttackStateSystem.cs:268), no hit in it
                    float ld = (float)Math.Sqrt((me.x - land.x) * (me.x - land.x) + (me.y - land.y) * (me.y - land.y));
                    if (ld < r.MinLandDist) r.MinLandDist = ld;
                    if (ld < hitR) r.Hits++;
                }
            }
            else { ptimer -= dt; if (ptimer <= 0f) phase = CombatJumpPhase.Ready; }
            // ---- my body
            float toAir = phase == CombatJumpPhase.Windup ? ptimer : -1f;
            var ji = new CombatJumpIn { Now = t, Me = me, Foe = foe, HasTarget = true, Phase = phase, WindupLeft = toAir, HasLand = phase == CombatJumpPhase.Air, Land = land, Walk = walk0 * cond, Ground = g, HandReady = true, SwingLeft = swingLeft };
            var o = AICombatJump.Step(ji, m, J);
            if (o.AirStart && o.Dodging && (o.MoveX * o.MoveX + o.MoveY * o.MoveY) > 1e-6f) r.AirDodgeFirst++;
            if (o.AirStart && o.Forced) r.Forced++;
            if (o.AirStart && !o.Forced && g.IsSlowAt(me.x + o.MoveX * 2f, me.y + o.MoveY * 2f)) r.PicksOnSlow++;
            if (o.State == CombatJumpState.KeepAway) { r.KeepAway++; if (phase != CombatJumpPhase.Air && dist < r.MinDistWhileKeep) r.MinDistWhileKeep = dist; }
            // my swing
            if (swingLeft > 0f) swingLeft -= dt;
            if (o.Primary && swingLeft <= 0f)
            {
                swingLeft = 0.4f; r.Swings++;
                if (phase == CombatJumpPhase.Windup && ptimer <= J.StopBeforeAir) r.SwingsInStop++;
                if (phase == CombatJumpPhase.Landed) r.SwingsInLanded++;
                if (!o.CanClear) r.SwingsWhileSlow++;
                if (dist <= 1.3f + 0.3f) { dealt++; if (dealt >= swingsToKill && !r.Killed) { r.Killed = true; r.KilledAt = t; } }
            }
            if (r.Killed) break;
            // my walk (the start delay, 40 % while swinging, the slow cell, the condition, walls)
            float ml = (float)Math.Sqrt(o.MoveX * o.MoveX + o.MoveY * o.MoveY);
            if (ml > 1e-6f)
            {
                if (moveSince < 0f) moveSince = t;
                if (t - moveSince >= J.StartDelay)
                {
                    float w = walk0 * cond * (g.IsSlowAt(me.x, me.y) ? J.SlowCellMult : 1f) * (swingLeft > 0f ? 0.4f : 1f);
                    var n = new V2(me.x + o.MoveX / ml * w * dt, me.y + o.MoveY / ml * w * dt);
                    if (open(CombatGround.TileOf(n.x), CombatGround.TileOf(n.y))) me = n;
                }
            }
            else moveSince = -1f;
        }
        r.Relocations = m.Relocations;
        return r;
    }

    static readonly Func<int, int, bool> AllOpen = (x, y) => true;
    static readonly Func<int, int, bool> NoSlow = (x, y) => false;

    public static void Run()
    {
        var red = JumpProfile.Red;
        // ---- red slime: the measured numbers
        var d = Duel(red, AllOpen, NoSlow, t => 1f);
        Program.Check(d.Killed && d.Jumps >= 2 && d.AirDodgeFirst == d.Jumps && d.MinLandDist >= red.ClearTiles && d.SwingsInStop == 0 && d.Hits == 0 && d.Forced == 0 && d.SwingsInLanded > 0,
            $"CJT red (0.45 s air): the side step starts on the air's first frame, every landing ≥ 2.0 from my centre, no new swing within 0.45 s before the air, swings in the landing's pause, killed — {d}");
        // the landing's pause (internalState 3) is struck at once: no hit in it (the jump hits only in the air)
        {
            var lm = new CombatJumpMemory();
            var air = new CombatJumpIn { Now = 0f, Me = new V2(0f, 0f), Foe = new V2(1.5f, 0f), HasTarget = true, Phase = CombatJumpPhase.Air, WindupLeft = -1f, HasLand = true, Land = new V2(0f, 0f), Walk = 5.7f, HandReady = true };
            AICombatJump.Step(air, lm, red);
            var far = air; far.Now = 0.45f; far.Phase = CombatJumpPhase.Landed; far.HasLand = false; far.Me = new V2(-2.1f, 0f); far.Foe = new V2(0f, 0f);
            var o1 = AICombatJump.Step(far, lm, red);
            var near = far; near.Now = 0.6f; near.Me = new V2(-1.1f, 0f);
            var o2 = AICombatJump.Step(near, lm, red);
            Program.Check(o1.Landed && o1.State == CombatJumpState.Approach && o1.MoveX > 0.9f && o1.GateOpen && o2.State == CombatJumpState.Strike && o2.Primary && o2.GateOpen,
                $"CJT landed: the first frame of the landing closes in (state {o1.State}, move {o1.MoveX:F2}, gate {o1.GateOpen}); 0.15 s later in reach it swings (state {o2.State}, primary {o2.Primary})");
        }
        var blue = JumpProfile.Red; blue = new JumpProfile { Air = 1.0f, Source = "test:blue" };
        var lava = new JumpProfile { Air = 0.7f, Source = "test:lava" };
        var db = Duel(blue, AllOpen, NoSlow, t => 1f); var dl = Duel(lava, AllOpen, NoSlow, t => 1f);
        Program.Check(db.Killed && db.Hits == 0 && db.MinLandDist >= 2f && dl.Killed && dl.Hits == 0 && dl.MinLandDist >= 2f && db.SwingsInStop == 0 && dl.SwingsInStop == 0,
            $"CJT blue (air 1.0) / lava (0.7): the same, with more room — blue {db}; lava {dl}");
        // ---- pinned against walls: the cells around me shut but my own and the way to the slime (0.35 tiles of room)
        Func<int, int, bool> pinned = (x, y) => y == 0 && x >= 0 && x <= 6;   // a one-tile corridor: the slime comes along it
        var dp = Duel(red, pinned, NoSlow, t => 1f);
        Program.Check(dp.Jumps >= 1 && dp.Forced >= 1, $"CJT pinned (a one-tile corridor, the slime in it): no candidate clears — forced, the hit share recorded {(dp.Jumps > 0 ? (100f * dp.Hits / dp.Jumps).ToString("F0") : "-")} % — {dp}");
        // ---- slow cells (3.8): a slow patch around where I start — relocated off it; no dodge pick ends on a slow cell
        Func<int, int, bool> patch = (x, y) => Math.Abs(x) <= 1 && Math.Abs(y) <= 1;
        var ds = Duel(red, AllOpen, patch, t => 1f);
        Program.Check(ds.Relocations >= 1 && ds.PicksOnSlow == 0 && ds.Killed && ds.Hits == 0, $"CJT slow patch (× 0.6): moved off the slow floor at the pause, no dodge pick ends on a slow cell, killed — {ds}");
        // a whole slow floor: the walk cannot make the dodge (0.40 × 3.42 = 1.37 < 2.1) — keep out of reach, no swing
        var dsl = Duel(red, AllOpen, AllOpen, t => 1f, seconds: 20f);
        Program.Check(!dsl.Killed && dsl.Swings == 0 && dsl.KeepAway > 0 && dsl.Hits == 0, $"CJT a whole slow floor: KeepAway (the strike gate shut), no landing on me — {dsl}");
        // ---- R2-I5: the same 0.6 / 0.9 as my condition — the gate shuts and the body keeps away BEFORE a wind-up; the condition over → kill
        var c6 = Duel(red, AllOpen, NoSlow, t => t < 10f ? 0.6f : 1f, meX: 0f, foeX: 3f);
        var c9 = Duel(red, AllOpen, NoSlow, t => t < 10f ? 0.9f : 1f, meX: 0f, foeX: 3f);
        Program.Check(c6.SwingsWhileSlow == 0 && c6.KeepAway > 0 && c6.Killed && c6.KilledAt >= 10f && c6.Hits == 0 && c9.SwingsWhileSlow == 0 && c9.KeepAway > 0 && c9.Killed && c9.KilledAt >= 10f && c9.Hits == 0,
            $"CJT my condition 0.6 / 0.9 (R2-I5): no 2.1 tiles — the strike gate shut, kept out of a wind-up's reach; the condition over: closed in and killed — 0.6 {c6}; 0.9 {c9}");
        Program.Check(red.CanClear(5.7f) && !red.CanClear(5.7f * 0.9f) && !red.CanClear(5.7f * 0.6f) && Math.Abs(red.Reach(5.7f) - 2.28f) < 1e-3f && Math.Abs(red.KeepOut - (1.7321f + 2.3f)) < 1e-3f,
            $"CJT the margin (3.3 J): 0.40 × 5.7 = {red.Reach(5.7f):F2} ≥ 2.1; × 0.9 = {red.Reach(5.13f):F2} < 2.1; keep out {red.KeepOut:F2}");

        // ---- the pieces
        Program.Check(AICombatJump.PhaseOf(true, 0) == CombatJumpPhase.Windup && AICombatJump.PhaseOf(true, 1) == CombatJumpPhase.Windup && AICombatJump.PhaseOf(true, 2) == CombatJumpPhase.Air && AICombatJump.PhaseOf(true, 3) == CombatJumpPhase.Landed && AICombatJump.PhaseOf(false, 2) == CombatJumpPhase.Ready,
            "CJT the phase: internalState 0 · 1 wind-up, 2 air, 3 landed — only in the JumpAttack state");
        Program.Check(Math.Abs(AICombatJump.SlowMult(new[] { (2, -400) }) - 0.6f) < 1e-4f && Math.Abs(AICombatJump.SlowMult(new[] { (2, 0) }) - 0.6f) < 1e-4f && AICombatJump.SlowMult(new (int, int)[0]) == 1f
            && Math.Abs(AICombatJump.SlowMult(new[] { (2, -400), (7, -500) }) - 0.3f) < 1e-4f && AICombatJump.SlowMult(new[] { (11, -900) }) == 1f && AICombatJump.SlowMult(new[] { (18, 400) }) == 1f,
            "CJT SlowMult (R2-I5; 검수 1 S3): SlowedBySlime / hunger / mold × (1 − |v| / 1000), a value of unknown unit 0.6; ApplySlowedBySlime (the attacker's) and other conditions not");
        AIGameFacts.Monster(3008, 0, out var g3008); AIGameFacts.Monster(3022, 0, out var g3022); AIGameFacts.Monster(6839, 0, out var g6839);
        var p3008 = JumpProfile.FromFacts(g3008); var p3022 = JumpProfile.FromFacts(g3022); var p6839 = JumpProfile.FromFacts(g6839);
        Program.Check(Math.Abs(p3008.Tell - 0.55f) < 1e-3f && Math.Abs(p3008.Air - 0.45f) < 1e-3f && Math.Abs(p3008.Range - 1.7321f) < 1e-3f && Math.Abs(p3022.Air - 1.0f) < 1e-3f && Math.Abs(p6839.Air - 0.7f) < 1e-3f && Math.Abs(p6839.Tell - 0.4f) < 1e-3f,
            $"CJT the profile from the record: red {p3008.Text()}; blue air {p3022.Air}; Electro-Pest tell {p6839.Tell} air {p6839.Air}");
        // the kinds: the seven jump slimes are jump-only, the Caveling / Shaman / the brute are not
        var kinds = new List<string>();
        // 검수 1 S8: the purple slime 3021 (its record is variation 1) is in the list; I1: Electro-Pest 6839 (wind-up 0.4 ≤ the stop 0.45) is not
        foreach (var (id, v) in new[] { (3000, 0), (3008, 0), (3021, 1), (3022, 0), (3026, 0), (3027, 0), (6839, 0), (3050, 0), (3051, 0), (3180, 0) })
        {
            AIGameFacts.Monster(id, v, out var gm);
            var ks = gm != null ? gm.attacks.ConvertAll(a => a.kind) : new List<string>();
            var ti = new CombatThreatInfo { Name = id.ToString(), Known = true, Melee = ks.Contains("melee"), Jump = ks.Contains("jump"), Range = ks.Contains("range"), Charge = ks.Contains("charge"), Touch = ks.Contains("touch"), Boss = gm != null && gm.isBoss == true,
                Facts = gm != null ? GameFactsHit.Found : GameFactsHit.None, OtherAttacks = AICombatScript.OtherAttacks(ks), JumpTell = gm != null && ks.Contains("jump") ? JumpProfile.FromFacts(gm).Tell : 0f };
            if (gm != null && AICombatKind.JumpOk(ti)) kinds.Add(id.ToString());
        }
        Program.Check(string.Join(",", kinds) == "3000,3008,3021,3022,3026,3027", $"CJT the jump body's kinds: {string.Join(",", kinds)} (the seven slimes' six jump-only kinds with 3021; not Electro-Pest before it is measured, nor 3050 / 3051 / 3180)");
        {
            // 검수 1 I1: Electro-Pest — ⑦c (held as before; the 1대 leave runs), never the jump body
            AIGameFacts.Monster(6839, 0, out var gp);
            var ep = new CombatThreatInfo { Name = "ElectroPest", Known = true, Jump = true, Facts = GameFactsHit.Found, OtherAttacks = "jump", JumpTell = JumpProfile.FromFacts(gp).Tell };
            var epc = AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = ep, HasMelee = true });
            Program.Check(!AICombatKind.JumpTellOk(0.4f) && AICombatKind.JumpTellOk(0.55f) && AICombatKind.JumpTellOk(0f) && epc == CombatFightCategory.OtherKind && AICombatScript.Safety(new[] { ep }, 0, true, new CombatScriptParams(), out _) == CombatSafety.Unsupported && AICombatHandoff.HasBody(epc),
                $"CJT short-tell jump ({ep.JumpTell:0.00} <= 0.45) is ⑦c OtherKind (not Jump body), handled by the common Many/Guess body (HasBody=true)");
        }
        {
            // 검수 1 S1: the hold (no strike) keeps out of reach instead of closing in
            var jm = new CombatJumpMemory();
            var near = AICombatJump.Step(new CombatJumpIn { Now = 10f, Me = new V2(0f, 0f), Foe = new V2(1.5f, 0f), HasTarget = true, Walk = 5.7f, HandReady = true, NoStrike = true }, jm, red);
            var far = AICombatJump.Step(new CombatJumpIn { Now = 10.1f, Me = new V2(0f, 0f), Foe = new V2(5f, 0f), HasTarget = true, Walk = 5.7f, HandReady = true, NoStrike = true }, jm, red);
            Program.Check(near.State == CombatJumpState.Hold && near.MoveX < -0.9f && !near.Primary && far.State == CombatJumpState.Hold && far.MoveX == 0f && far.MoveY == 0f,
                "CJT 검수 1 S1: the jump body's hold backs off to KeepOut (4.03) and stands there — no approach, no swing");
        }
        {
            // 검수 1 B2: a whole slow floor keeps away — not 'stuck' (no release), and the ⑦b no-progress answer is to run away
            var st = new CombatScriptState(9); st.BeginFight(1, 0f); st.TakeOver(0f); st.JumpKeepingAway = true;
            bool stuckKeep = st.Stuck(100f, new CombatScriptParams()); st.JumpKeepingAway = false; bool stuckNo = st.Stuck(100f, new CombatScriptParams());
            Program.Check(!stuckKeep && stuckNo && AICombatHandoff.Answer(CombatHandBranch.Stuck, CombatFightCategory.Jump) == CombatHandAnswer.Flee && new CombatScriptParams().JumpKeepAwayFleeSeconds > 0f && new CombatScriptParams().JumpKeepAwayFleeSeconds < new CombatScriptParams().StuckReleaseSeconds,
                "CJT 검수 1 B2: the keep-away is no 'no progress' (the 15 s door does not release it); a ⑦b fight with no progress runs away; a keep-away that lasts 8 s (< 15) runs away");
            string sj0 = Code(Src("AICombatScriptSkill.Jump.cs"));
            Program.Check(sj0.Contains("_st.JumpKeepingAway = o.State == CombatJumpState.KeepAway || o.State == CombatJumpState.Relocate;") && sj0.Contains("return Leave(server, player, sense, target, $\"점프 몸 — 걷기로 착지를 비킬 수 없어 {kept:F0}초 물러나기만 함\", now, false, true);")
                && sj0.Contains("bool flicker = AICombatJump.EdgeState(o.State) && AICombatJump.EdgeState(_jSaid) && now - _jLineAt < 1f;"),
                "CJT 검수 1 B2 · S5 wiring: the keep-away flag for the door, the run away after JumpKeepAwayFleeSeconds (fight on / hold when there is no way), the KeepAway ↔ Relocate line flicker held to one a second");
        }
        // the handoff (⑦b): taken, the valve passes a jump-only kind, a body for the 'cannot flee' answer
        var P = new CombatScriptParams();
        var slime = new CombatThreatInfo { Name = "AggressiveSlimeBlob", Known = true, Jump = true, Facts = GameFactsHit.Found, OtherAttacks = "jump" };
        var jc = AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = slime, HasMelee = true });
        var jn = AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = slime, HasMelee = false, HasOtherArm = true });
        Program.Check(jc == CombatFightCategory.Jump && jn == CombatFightCategory.Jump && AICombatHandoff.ScriptTakes(jc) && AICombatScript.Safety(new[] { slime }, 0, true, P, out _) == CombatSafety.Ok
            && AICombatHandoff.HasBody(jc) && AICombatHandoff.CannotFleeAnswer(jc, false) == CombatHandAnswer.Hold,
            "CJT / CHO P2: ⑦b is taken (the valve passes a jump-only kind); with no melee weapon it is still ⑦b (runs away); no way → hold");
        var boss = slime; boss.Boss = true; boss.OtherAttacks = "bossJump";
        Program.Check(AICombatScript.Safety(new[] { boss }, 0, true, P, out _) != CombatSafety.Ok, "CJT: a boss slime is not the jump body's (⑧a: P1a runs away from it)");

        // ---- the wiring
        string sk = Code(Src("AICombatScriptSkill.cs")), sj = Code(Src("AICombatScriptSkill.Jump.cs")), fl = Code(Src("AICombatScriptSkill.Flee.cs")), bh = Code(Src("AIBrain.CombatScript.cs")), se = Code(Src("AICombatSense.cs")), ed = Code(Src("AIEdge.Reach.cs")), jr = Code(Src("AIJumpRead.cs"));
        Program.Check(sk.Contains("if (JumpKind(target)) return JumpFight(server, player, now, sense, target, eat, handReady, swingLeft, hurt, safeMelee);") && fl.Contains("if (JumpDodge(server, player, now, sense, target, out float2 jm, out _))")
            && sj.Contains("Walk = CombatScriptParams.Default.Walk * sense.MySlow, Ground = GroundNow(server, player, sense, now),"),
            "CJT wiring: the fight's jump target goes to the jump body (after the doors, the weapon, the escape rows, the eat), the flight dodges its landing; the walk is × my slow conditions, the map has the slow cells");
        Program.Check(se.Contains("if (k.Known && k.Jump) { try { AIJumpRead.Read(em, e, player, st.Me, st.T, now, f); } catch { } }") && se.Contains("slow = IsSlowTop(cl.Top);") && se.Contains("g.Build(st.Me.x, st.Me.z, now, (int x, int y, out byte cell, out bool slow, out bool lineShut, out bool damageFloor, out bool naturalFloor) =>")
            && se.Contains("COMBAT-SCRIPT slow me=") && jr.Contains("f.JumpLand = new float2(land.x, land.z); f.JumpHasLand = true;") && ed.Contains("TryResolveTarget(em, em.GetComponentData<JumpAttackStateCD>(e).target, out target)") && ed.Contains("AIJumpRead.Resolve(em, raw)"),
            "CJT wiring (3.4, I8f): the sense reads the jump (phase, landing at the air's start) and my slow conditions; the walk map marks the slow cells; AIEdge.Targets resolves the jump target");
        Program.Check(bh.Contains("if (taking && safety == CombatSafety.Ok && !retakeWaits && noMelee)") && bh.Contains("if (jumpFlee && !flee) passAnswer = AICombatHandoff.CannotFleeAnswer(cat, CombatScriptSkill.LastResortPick(server, player, run.St, now, run.St.CannotFleeWhy), run.St.BossFlee);")
            && bh.Contains("LeaveNow = leaveNow, Dodging = st.InCharge && st.Dodging && !newFight,") && bh.Contains("{CombatScriptJumpRound(st)}{CombatScriptRangeRound(st)}{CombatScriptShootRound(st)}{CombatScriptCommitRound(st)} downByBoss="),
            "CJT wiring (3.3 J '무기에 따라', I9a): a jump kind with nothing (원거리 R1: or a bow with combatranged.off — with it on the bow shoots, CSR) runs away (no G2), no way → hold; the hook knows a dodge under way; the round line has the jump counts");
    }
}
