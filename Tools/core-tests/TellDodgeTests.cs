using System;
using System.Collections.Generic;
using Unity.Mathematics;
using G = GuardApproachScene;
using Ent = GuardApproachScene.Unity.Entities.Entity;
using Foe = GuardApproachScene.AICombatSense.Foe;

// The attacks foretold near me in the real bodies (GuardApproachScene.cs): the one reading of them, the many body's dodge by all of them, and the
// way past a boss among them — the same for the 1:1 body, the many body and the flight.
public static class TellDodgeTests
{
    static void C(bool ok, string msg) => Program.Check(ok, msg);
    static readonly CombatScriptParams P = CombatScriptParams.Default;

    // a fight of its own (no mate to guard): foes that target me around (0, 0)
    sealed class Scene
    {
        public readonly G.Unity.Entities.World W = new G.Unity.Entities.World();
        public readonly Ent Me = new Ent { Index = 1, Version = 1 };
        public readonly CombatScriptState St = new CombatScriptState(1);
        public readonly G.AICombatSense.Reads Sense = new G.AICombatSense.Reads();
        public readonly Dictionary<int, int> Hits = new Dictionary<int, int>();   // the one hit of an enemy; none: not reckoned
        public readonly G.CombatScriptSkill Skill;

        public Scene(CombatFightCategory category)
        {
            G.AIBrain.ResetAll();
            for (int i = 0; i < 10; i++) W.EntityManager.Inventory.Add(new G.Unity.Entities.ContainedObjectsBuffer());
            St.BeginFight(1, 0f); St.InCharge = true; St.MeleeSlot = 0; St.Category = category; St.RestartProgressClock(1f);
            G.AIBrain.Run.St = St; G.AICombatSense.Cur = Sense;
            G.AICombatRules.FactsFn = e => Hits.TryGetValue(e.Index, out int h) ? new G.CombatFactsStub { Ok = true, HitsICanTake = 9, Taken = new G.CombatTakenStub { OneHit = h } } : default;
            Skill = new G.CombatScriptSkill(St) { NextManyKind = ManyKind.Melee, ThreatFill = Fill };
        }

        public Foe Add(int index, float x, float y, int hit = 0)
        {
            var f = new Foe { E = new Ent { Index = index, Version = 1 }, Name = "F" + index, Pos = new float3(x, 0f, y), Dist = math.length(new float2(x, y)), TargetsMe = true };
            Sense.Foes.Add(f); Sense.By[f.E] = f;
            if (hit > 0) Hits[index] = hit;
            if (G.AIBrain.Run.Held == Ent.Null) G.AIBrain.Run.Held = f.E;
            return f;
        }
        public Foe Wind(int index, float x, float y, float left, float zone, int hit = 0) { var f = Add(index, x, y, hit); f.Phase = 1; f.PhaseLeft = left; f.Zone = zone; return f; }

        // the many body's own reading of a melee threat
        static ManyThreat Fill(Foe f, ManyThreat t)
        {
            t.MeleeQuiet = true; t.Zone = f.Zone; t.Danger = f.Zone;
            if (f.Phase != 1) return t;
            t.Hazard = f.Dist <= f.Zone + P.DodgeReachPad; t.HitIn = f.PhaseLeft + 0.2f; t.HitInConfirmed = f.PhaseLeft >= 0f; t.StrikeIn = Math.Max(0f, f.PhaseLeft);
            t.PreferX = -f.Pos.x; t.PreferY = -f.Pos.z; t.Need = Math.Max(1f, f.Zone - f.Dist + 0.3f); t.AreaX = f.Pos.x; t.AreaY = f.Pos.z; t.AreaR = f.Zone + 0.3f;
            return t;
        }

        public G.BodyInput Frame(float now = 1f) => Skill.RunGuardFrame(W, Me, now, Sense);
    }

    public static void Run()
    {
        NonCombatStepAsBefore();
        ManyBodyByAll();
        PastABoss();
        ShotsWeighed();
        ShooterAmongThreats();
        HitsReckonedOnce();
        AcrossTheLine();
        ManyBodyAgain();
    }

    // MushroomEnemy's charge (3009, its record): 4 tiles/s for 3 s, 11.4 tiles in all
    static CommitProfile Mushroom(float reach = 0.8f) => new CommitProfile { ChargeSpeed = 4f, SpeedRead = true, MaxRun = 3f, HitReach = reach };
    const float MushroomRun = 0.5f * 4f * 0.3f + 4f * 2.7f;

    // the threats as the non-combat step read them when it had the reading to itself, a charge's lane as long as its run
    static List<AIHazardStep.NonCombatTellThreat> ReadBefore(G.AICombatSense.Reads sense)
    {
        var l = new List<AIHazardStep.NonCombatTellThreat>();
        foreach (var f in sense.Foes)
        {
            if (f.Hp <= 0 || f.Blocked || f.Dist > 12f) continue;
            if (f.Dist <= 10f && (f.Phase == 1 || f.Phase == 2) && f.Zone > 0.3f && f.Dist <= f.Zone + 0.5f)
                l.Add(new AIHazardStep.NonCombatTellThreat { EntityId = f.E.Index, X = f.Pos.x, Y = f.Pos.z, Radius = f.Zone + 0.5f });
            if (f.Dist <= 6.5f && (f.JumpPhase == CombatJumpPhase.Windup || f.JumpPhase == CombatJumpPhase.Air))
            {
                bool air = f.JumpPhase == CombatJumpPhase.Air && f.JumpHasLand;
                l.Add(new AIHazardStep.NonCombatTellThreat { EntityId = f.E.Index, X = air ? f.JumpLand.x : f.Pos.x, Y = air ? f.JumpLand.y : f.Pos.z, Radius = (f.Kind.JumpP != null ? f.Kind.JumpP.ClearTiles : 2.1f) + 0.6f });
            }
            var v = f.Charge;
            if (f.Kind.Charge && !f.Kind.Melee && v != null && (v.phase == ChargePhase.Anticipation || v.phase == ChargePhase.Charging))
                l.Add(new AIHazardStep.NonCombatTellThreat { EntityId = f.E.Index, X = v.pos.x, Y = v.pos.y, IsLane = true, DirX = v.dir.x, DirY = v.dir.y, LaneLen = MushroomRun + 1.5f, LaneHalfW = 1.5f + 0.6f });
        }
        return l;
    }

    static void NonCombatStepAsBefore()
    {
        bool same = true; int steps = 0; string diff = "";
        var commit = Mushroom(1.5f);
        for (int k = 0; k < 64; k++)
        {
            var s = new Scene(CombatFightCategory.Melee1);
            if ((k & 1) != 0) s.Wind(10, 1.5f, 0.4f, 0.4f, 2.8f);                          // covers me
            if ((k & 2) != 0) s.Wind(11, -4f, 1f, 0.3f, 2.8f);                             // winds up, does not cover me
            if ((k & 4) != 0) { var f = s.Add(12, 3f, -3f); f.JumpPhase = CombatJumpPhase.Air; f.JumpHasLand = true; f.JumpLand = new float2(0.5f, -0.8f); f.JumpStateLeft = 0.3f; }
            if ((k & 8) != 0) { var f = s.Add(13, -1f, 1.2f); f.JumpPhase = CombatJumpPhase.Windup; f.JumpLeft = 0.4f; f.JumpHasLand = true; f.JumpLand = new float2(9f, 9f); f.Kind.JumpP = JumpProfile.Red; }
            if ((k & 16) != 0) { var f = s.Add(14, -5f, 0.3f); f.Kind.Charge = true; f.Kind.Melee = false; f.Kind.CommitP = commit; f.Charge = new ChargeView { phase = ChargePhase.Anticipation, phaseElapsed = 0.1f, pos = new V2(-5f, 0.3f), dir = new V2(1f, 0f) }; }
            if ((k & 32) != 0) { var f = s.Wind(15, 0f, -1.4f, -1f, 2f); f.Phase = 2; var m = s.Add(16, 4f, 0f); m.Kind.Charge = true; m.Charge = new ChargeView { phase = ChargePhase.Charging, pos = new V2(4f, 0f), dir = new V2(-1f, 0f) }; }   // its strike runs; a charger with a melee attack too
            var before = ReadBefore(s.Sense);
            bool on0 = AIHazardStep.EvaluateNonCombatTellSidestep(0f, 0f, before, null, out float x0, out float y0, out int id0);
            bool on1 = G.AIBrain.RealTellSidestep(s.W, s.Me, s.Sense, 1f, out float2 m1, out int id1, out string name1, out _);
            if (on0) steps++;
            if (on0 != on1 || on0 && (x0 != m1.x || y0 != m1.y || id0 != id1 || name1 != "F" + id0)) { same = false; diff = $" first at {k}: ({x0:F2},{y0:F2}) e{id0} → ({m1.x:F2},{m1.y:F2}) e{id1}"; break; }
        }
        C(same && steps > 40, $"TD1 the non-combat step off foretold attacks is what it was, in 64 mixes of a melee attack, a landing, a jump's wind-up and a charge ({steps} with a step){diff}");

        // a fight's reading: the wind-up that does not cover me and the mixed charger are in it, the strike that runs is not; the times are the timers'
        var r = new Scene(CombatFightCategory.Melee1);
        r.Wind(11, -4f, 1f, 0.3f, 2.8f); r.Wind(15, 0f, -1.4f, -1f, 2f).Phase = 2; r.Wind(17, 0f, 2f, -1f, 2.5f);
        var j = r.Add(12, 3f, -3f); j.JumpPhase = CombatJumpPhase.Air; j.JumpHasLand = true; j.JumpLand = new float2(0.5f, -0.8f); j.JumpStateLeft = 0.25f;
        var c = r.Add(16, 4f, 0f); c.Kind.Charge = true; c.Charge = new ChargeView { phase = ChargePhase.Anticipation, phaseElapsed = 0.1f, pos = new V2(4f, 0f), dir = new V2(-1f, 0f) };
        var l = new List<AIHazardStep.NonCombatTellThreat>();
        G.AIBrain.ReadTells(r.Me, r.Sense, false, l);
        string got = string.Join(" ", l.ConvertAll(t => $"{t.EntityId}{(t.IsLane ? "L" : "o")}{t.Left:F2}"));
        C(got == $"11o0.30 17o-1.00 12o0.25 16L{CommitProfile.Brute.Anticipation - 0.1f:F2}", $"TD1 a fight's reading: [{got}]");

        // a charge's lane is the tiles it still runs (+ 1.5): all before it starts, the rest while it runs; 8 when its speed is not read
        float Lane(CommitProfile cp, ChargePhase phase, float elapsed)
        {
            var s = new Scene(CombatFightCategory.Melee1);
            var f = s.Add(16, 4f, 0f); f.Kind.Charge = true; f.Kind.CommitP = cp; f.Charge = new ChargeView { phase = phase, phaseElapsed = elapsed, pos = new V2(4f, 0f), dir = new V2(-1f, 0f) };
            G.AIBrain.ReadTells(s.Me, s.Sense, false, l);
            return l.Count == 1 && l[0].IsLane ? l[0].LaneLen - 1.5f : -1f;
        }
        float whole = Lane(Mushroom(), ChargePhase.Anticipation, 0.4f), rest = Lane(Mushroom(), ChargePhase.Charging, 2f), over = Lane(Mushroom(), ChargePhase.Charging, 3.2f), unread = Lane(new CommitProfile(), ChargePhase.Anticipation, 0.1f);
        C(Math.Abs(whole - 11.4f) < 0.01f && Math.Abs(rest - 4f) < 0.01f && Math.Abs(over) < 0.01f && Math.Abs(unread - 8f) < 0.01f, $"TD1 a charge's lane in tiles: {whole:F1} before it starts, {rest:F1} after 2 s, {over:F1} at its end, {unread:F1} with no speed read");
    }

    // A boss passes toward +x along y = 0.5, its head at (-4, 0.5): the pass-by way is straight south, its side's others go south-west and
    // south-east. The input of the three bodies in the scene `put` makes; all three must be one.
    // y, side: another line of the boss, and the side of it that is picked (+1 north).
    static float2 Past(int bossHit, Action<Scene> put, out bool one, out string said, RangeDodgeOut shot = default, Func<float2, bool> clear = null, float y = 0.5f, int side = -1)
    {
        var moves = new float2[3];
        one = true; said = "";
        for (int body = 0; body < 3; body++)
        {
            var s = new Scene(body == 1 ? CombatFightCategory.ManyRanged : CombatFightCategory.Melee1);
            s.Add(50, 6f, 6f);   // the one the fight is held against, idle
            put(s);
            var boss = s.Add(90, -4f, y, bossHit); boss.TargetsMe = false; boss.Kind.Boss = true;
            G.AICombatBossRead.PassTo(boss.E, -4f, y);
            if (s.Skill.Cells != null) { G.AICombatBossRead.Map = new CombatGround(7); G.AICombatBossRead.Map.Build(0f, 0f, 1f, s.Skill.Cells); }
            s.Skill.Shot = shot; s.Skill.KeepsClearFn = clear;
            G.UnityEngine.Time.frameCount++;
            var bi = body < 2 ? s.Frame() : s.Skill.RunFleePass(s.W, s.Me, 1f, s.Sense);
            moves[body] = bi.move;
            string line = G.AIPlayerSpikeMod.Logs.FindLast(l => l.Contains("COMBAT-SCRIPT boss-passby fight=")) ?? "";
            string pick = line.Contains("pick=") ? line.Substring(line.IndexOf("pick=", StringComparison.Ordinal)) : "no line";
            if (body == 0) said = pick;
            if (pick != said || math.distance(moves[body], moves[0]) > 1e-4f || bi.primary || !s.St.Dodging || G.AICombatBossRead.Mem.Side != side) one = false;
        }
        return moves[0];
    }
    static string V(float2 v) => $"({v.x:F2},{v.y:F2})";
    // a shot in the air that comes at (0, 0) from the south, 6 tiles off, a little to the west of north
    static void InLine() => G.AICombatBossRead.InAir.Add(new LiveProjectile { Id = 5, OwnerId = 99, X = 0.6965f, Y = -5.96f, DirX = -0.0995f, DirY = 0.995f, Speed = 13f, SpeedRead = true, Radius = 0.5f });

    static void PastABoss()
    {
        const float d = 0.7071f;
        // nothing else foretold: the pass-by way
        var m0 = Past(48, s => s.Add(10, 3f, 3f, 58), out bool one0, out string p0);
        // a way of the side that leaves both: a brute whose range I am not in yet, but would walk into
        var m1 = Past(48, s => s.Wind(10, 0.8f, -3.6f, 0.5f, 2.8f, 128), out bool one1, out string p1);
        C(one0 && m0.y < -0.99f && p0 == "pick=-" && one1 && math.distance(m1, new float2(-d, -d)) < 0.01f && p1 == "pick=both bossHit=48 othersHit=0 foes=e10",
            $"TD3 past a boss: alone {V(m0)} [{p0}]; with a wind-up on that way, the way of the side that leaves both {V(m1)} [{p1}], the same in the three bodies ({one0},{one1})");

        // a way of the side counts as past the boss only when it goes on as far aside as that takes: the south-west ends at a wall after two tiles,
        // the south-east leaves both; with both shut so, straight south is the side's only way
        Action<Scene> onSouth = s => s.Wind(10, 0f, -4.2f, 0.5f, 2.4f, 128);
        var w1 = Past(48, s => { onSouth(s); s.Skill.Cells = (x, y) => x <= -2 && y <= -2 ? CombatGround.Tile : CombatGround.Open; }, out bool wo1, out string wp1);
        var w2 = Past(48, s => { onSouth(s); s.Skill.Cells = (x, y) => Math.Abs(x) >= 2 && y <= -2 ? CombatGround.Tile : CombatGround.Open; }, out bool wo2, out string wp2);
        // round a corner a melee wind-up still hits: read by both the fight and the non-combat covering step (blocked=true),
        // while idle Phase=0 and blocked jump/charge tells stay ignored out of combat
        var hid = Past(48, s => s.Wind(10, 0.8f, -3.6f, 0.5f, 2.8f, 128).Blocked = true, out bool ho, out string hp);
        var corner = new Scene(CombatFightCategory.Melee1); corner.Wind(10, 1f, 0f, 0.4f, 2.8f).Blocked = true;
        bool stepped = G.AIBrain.RealTellSidestep(corner.W, corner.Me, corner.Sense, 1f, out _, out _, out _, out bool steppedBlocked);
        var cornerIdle = new Scene(CombatFightCategory.Melee1); cornerIdle.Add(11, 1f, 0f).Blocked = true;
        bool steppedIdle = G.AIBrain.RealTellSidestep(cornerIdle.W, cornerIdle.Me, cornerIdle.Sense, 1f, out _, out _, out _, out _);
        var cornerJump = new Scene(CombatFightCategory.Melee1);
        var jf = cornerJump.Add(12, 1f, 0f); jf.Blocked = true; jf.JumpPhase = CombatJumpPhase.Air; jf.JumpHasLand = true; jf.JumpLand = new float2(0f, 0f);
        bool steppedJump = G.AIBrain.RealTellSidestep(cornerJump.W, cornerJump.Me, cornerJump.Sense, 1f, out _, out _, out _, out _);
        var cornerCharge = new Scene(CombatFightCategory.Melee1);
        var cf = cornerCharge.Add(13, -3f, 0f); cf.Blocked = true; cf.Kind.Charge = true; cf.Kind.Melee = false; cf.Kind.CommitP = Mushroom();
        cf.Charge = new ChargeView { phase = ChargePhase.Charging, pos = new V2(-3f, 0f), dir = new V2(1f, 0f) };
        bool steppedCharge = G.AIBrain.RealTellSidestep(cornerCharge.W, cornerCharge.Me, cornerCharge.Sense, 1f, out _, out _, out _, out _);
        C(wo1 && math.distance(w1, new float2(d, -d)) < 0.01f && wp1 == "pick=both bossHit=48 othersHit=0 foes=e10" && wo2 && wp2 == "pick=attack bossHit=48 othersHit=128 foes=e10"
            && ho && math.distance(hid, new float2(-d, -d)) < 0.01f && hp.StartsWith("pick=both ", StringComparison.Ordinal)
            && stepped && steppedBlocked && !steppedIdle && !steppedJump && !steppedCharge,
            $"TD3 the side's ways that go clear of the body: {V(w1)} [{wp1}], none but south {V(w2)} [{wp2}]; a wind-up round a corner {V(hid)} [{hp}], out of a fight melee={stepped}(blocked={steppedBlocked}) idle={steppedIdle} jump={steppedJump} charge={steppedCharge}");

        // no way leaves both: the larger hit first
        var m2 = Past(48, s => s.Wind(10, 0f, -2.2f, 0.5f, 3.3f, 128), out bool one2, out string p2);
        var m3 = Past(48, s => s.Wind(10, 0f, -2.2f, 0.5f, 3.3f, 11), out bool one3, out string p3);
        var m4 = Past(48, s => { for (int i = 0; i < 5; i++) s.Wind(10 + i, 0.05f * (i - 2), -2.2f, 0.5f, 3.2f, 11); }, out bool one4, out string p4);
        C(one2 && Math.Abs(m2.x) > 0.99f && p2 == "pick=attack bossHit=48 othersHit=128 foes=e10" && one3 && m3.y < -0.99f && p3 == "pick=boss bossHit=48 othersHit=11 foes=e10"
            && one4 && Math.Abs(m4.x) > 0.99f && p4.StartsWith("pick=attack bossHit=48 othersHit=55 ", StringComparison.Ordinal),
            $"TD4 one or the other: a brute of 128 {V(m2)} [{p2}]; a larva of 11 {V(m3)} [{p3}]; five larvae {V(m4)} [{p4}]");

        // a brute that no way leaves and a larva that one does: the larva's 11 is not worth the boss's 48
        var m8 = Past(48, s => { s.Wind(10, 0f, -0.5f, 0.1f, 6f, 128); s.Wind(11, 0f, -2.2f, 0.5f, 3.3f, 11); }, out bool one8, out string p8);
        C(one8 && m8.y < -0.99f && p8.StartsWith("pick=boss bossHit=48 othersHit=139 ", StringComparison.Ordinal), $"TD4 only the smaller of two can be left: the less in all {V(m8)} [{p8}]");

        // the side's own ways against each other: three larvae are left behind for one, and a brute for a larva without walking into the boss
        Action<Scene> one1only = s => s.Wind(20, -1.5f, -2.8f, 0.4f, 2.3f, 11);
        var m9 = Past(48, s => { one1only(s); for (int i = 0; i < 3; i++) s.Wind(10 + i, 1.6f + 0.02f * i, -2.6f, 0.4f, 2.3f, 11); }, out bool one9, out string p9);
        var ma = Past(48, s => { one1only(s); s.Wind(10, 2f, -2.9f, 0.4f, 3.3f, 128); }, out bool onea, out string pa);
        var mb = Past(48, s => { s.Wind(10, 0f, -2.2f, 0.5f, 3.3f, 128); s.Wind(11, 7f, 6f, 0.5f, 2f, 0); }, out bool oneb, out string pb);
        C(one9 && math.distance(m9, new float2(-d, -d)) < 0.01f && p9.StartsWith("pick=boss ", StringComparison.Ordinal) && onea && math.distance(ma, new float2(-d, -d)) < 0.01f && pa.StartsWith("pick=boss ", StringComparison.Ordinal)
            && oneb && Math.Abs(mb.x) > 0.99f && pb.StartsWith("pick=attack ", StringComparison.Ordinal),
            $"TD4 the least in all, the side's ways too: {V(m9)} [{p9}]; {V(ma)} [{pa}]; one far off that is not read says nothing {V(mb)} [{pb}]");

        // a hit not reckoned (theirs, the boss's): the boss first; the wind-up's end not read: a sidestep's length decides
        var m5 = Past(48, s => s.Wind(10, 0f, -2.2f, 0.5f, 3.3f), out bool one5, out string p5);
        var m6 = Past(0, s => s.Wind(10, 0f, -2.2f, 0.5f, 3.3f, 128), out bool one6, out string p6);
        var m7 = Past(48, s => s.Wind(10, 0f, -2.2f, -1f, 3.3f, 128), out bool one7, out string p7);
        C(one5 && m5.y < -0.99f && p5 == "pick=boss bossHit=48 othersHit=- foes=e10" && one6 && m6.y < -0.99f && p6 == "pick=boss bossHit=- othersHit=128 foes=e10" && one7 && Math.Abs(m7.x) > 0.99f && p7.StartsWith("pick=attack", StringComparison.Ordinal),
            $"TD5 not read: the enemy's hit {V(m5)} [{p5}], the boss's {V(m6)} [{p6}], the time {V(m7)} [{p7}]");

        // a jump in the air by its landing, a jump not started by where it stands, a charge by its lane
        void Jump(Scene s, float x, float y, bool air, int hit)
        {
            var f = s.Add(10, air ? 2f : x, air ? -3f : y, hit);
            f.JumpPhase = air ? CombatJumpPhase.Air : CombatJumpPhase.Windup; f.JumpHasLand = air; f.JumpLand = new float2(x, y);
            if (air) f.JumpStateLeft = 0.4f; else f.JumpLeft = 0.4f;
        }
        void Charge(Scene s, int hit, float elapsed = 0f) { var f = s.Add(10, -6f, -1.2f, hit); f.Kind.Charge = true; f.Kind.CommitP = Mushroom(); f.Charge = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = elapsed, pos = new V2(-6f, -1.2f), dir = new V2(1f, 0f) }; }
        var j1 = Past(48, s => Jump(s, 1.5f, -2.2f, true, 37), out bool jo1, out string jp1);
        var j2 = Past(48, s => Jump(s, 0f, -2.6f, true, 128), out bool jo2, out string jp2);
        var j3 = Past(48, s => Jump(s, 0f, -2.6f, true, 37), out bool jo3, out string jp3);
        var j4 = Past(48, s => Jump(s, 0f, -2.2f, false, 128), out bool jo4, out string jp4);
        C(jo1 && math.distance(j1, new float2(-d, -d)) < 0.01f && jp1.StartsWith("pick=both", StringComparison.Ordinal) && jo2 && Math.Abs(j2.x) > 0.9f && jp2.StartsWith("pick=attack", StringComparison.Ordinal)
            && jo3 && j3.y < -0.99f && jp3.StartsWith("pick=boss", StringComparison.Ordinal) && jo4 && Math.Abs(j4.x) > 0.9f && jp4.StartsWith("pick=attack", StringComparison.Ordinal),
            $"TD6 a jump: a landing beside the way {V(j1)} [{jp1}], on it with 128 {V(j2)} [{jp2}], with 37 {V(j3)} [{jp3}]; before the jump {V(j4)} [{jp4}]");
        var c1 = Past(48, s => Charge(s, 128), out bool co1, out string cp1);
        var c2 = Past(48, s => Charge(s, 30), out bool co2, out string cp2);
        var c3 = Past(48, s => Charge(s, 128, 2f), out bool co3, out string cp3);
        C(co1 && Math.Abs(c1.x) > 0.9f && cp1.StartsWith("pick=attack bossHit=48 othersHit=128", StringComparison.Ordinal) && co2 && c2.y < -0.99f && cp2.StartsWith("pick=boss", StringComparison.Ordinal)
            && co3 && c3.y < -0.99f && cp3.StartsWith("pick=both", StringComparison.Ordinal),
            $"TD7 a charge from 6 tiles off across the way: 128 {V(c1)} [{cp1}], 30 {V(c2)} [{cp2}]; one that ends before me {V(c3)} [{cp3}]");

        // the line of a shot whose hit is not reckoned: no way into it is walked while another is left; every way in it: past the boss at least;
        // clear of it only where I stand: I stand
        var hold = new RangeDodgeOut { Dodging = true, Hold = true };
        var run = new RangeDodgeOut { Dodging = true, MoveX = 1f, MoveY = 0f };
        var s1 = Past(48, s => { }, out bool so1, out _, hold, v => v.y > -0.8f);                                               // straight south is in it
        var s2 = Past(48, s => { }, out bool so2, out _, hold, v => v.y > 0f);                                                  // the whole side is
        var s3 = Past(48, s => { }, out bool so3, out _, run, v => false);
        var s4 = Past(48, s => { }, out bool so4, out _, hold, v => math.lengthsq(v) < 1e-6f);
        var s5 = Past(48, s => s.Wind(10, 0f, -2.2f, 0.5f, 3.3f, 128), out bool so5, out string sp5, hold, v => v.x < 0.5f);     // the way out of the brute to the east is
        C(so1 && math.distance(s1, new float2(-d, -d)) < 0.01f && so2 && s2.y > 0.3f && so3 && s3.y < -0.99f && so4 && math.lengthsq(s4) < 1e-6f && so5 && s5.x < -0.9f && sp5.StartsWith("pick=attack", StringComparison.Ordinal),
            $"TD8 a shot's line: another way of the side {V(s1)}, the other side {V(s2)}, in it everywhere {V(s3)}, standing {V(s4)}, out of the brute away from the line {V(s5)}");

        // the shot in the air read by its real dodge. In its line, which straight south all but follows: the way of the side that gets out of it;
        // with the diagonals shut none does, and the shot's own dodge is walked
        var l1 = Past(48, s => InLine(), out bool lo1, out _);
        var l2 = Past(48, s => { InLine(); s.Skill.Cells = (x, y) => x == 0 || y == 0 ? CombatGround.Open : CombatGround.Tile; }, out bool lo2, out _);
        // the line known before the shot is seen in the air: judged by the time the way out takes
        bool Out(float x, float y) => AICombatRange.WalksOut(new V2(0f, 0f), new V2(x, y), new V2(0f, 6f), new V2(0f, -1f), 1.1f, null, 5.7f, 0.3f);
        bool line = !Out(0f, -1f) && !Out(0.38f, -0.92f) && Out(d, -d) && Out(-1f, 0f) && !Out(0f, 0f);
        // all but clear of it already, a step along it gets no clearer; clear of it, it stays so
        bool Along(float gap) => AICombatRange.WalksOut(new V2(0f, 0f), new V2(0f, -1f), new V2(gap, 6f), new V2(0f, -1f), 1.1f, null, 5.7f, 0.3f);
        line &= !Along(1.05f) && !Along(-1.05f) && Along(1.2f) && Along(-1.2f) && AICombatRange.WalksOut(new V2(0f, 0f), new V2(-1f, 0f), new V2(1.05f, 6f), new V2(0f, -1f), 1.1f, null, 5.7f, 0.3f);
        // on a slow floor (the game's movement effect -398: 3.43 tiles/s, my slow alone says 5.7) the way of the side does not get out of it in time
        var l3 = Past(48, s => { InLine(); G.AICombatSense.RealWalkValue = 3.43f; }, out bool lo3, out string lp3);
        C(lo1 && math.distance(l1, new float2(-d, -d)) < 0.01f && lo2 && l2.x < -0.99f && line && lo3 && l3.x < -0.99f && lp3.StartsWith("pick=shot ", StringComparison.Ordinal),
            $"TD8 in the line of a shot in the air only a way out of it is walked: {V(l1)}, none past the boss {V(l2)}, on a slow floor {V(l3)} [{lp3}]; before it flies {line}");

        // the other attack walked out of for a while: the boss's side stays, also when that walk does not move
        var w = new Scene(CombatFightCategory.Melee1);
        w.Wind(10, 0f, -2.2f, 0.5f, 3.3f, 128); w.Add(90, -4f, 0.5f, 48).TargetsMe = false;
        G.AICombatBossRead.PassTo(new Ent { Index = 90, Version = 1 }, -4f, 0.5f);
        for (int k = 0; k < 12; k++) { G.UnityEngine.Time.frameCount++; w.Frame(1f + 0.05f * k); }
        C(G.AICombatBossRead.Mem.Side == -1 && G.AICombatBossRead.Mem.Swaps == 0 && G.AIPlayerSpikeMod.Logs.Exists(l => l.Contains("why=first pick=attack ")), $"TD9 the side past the boss is not changed by it (side={G.AICombatBossRead.Mem.Side} swaps={G.AICombatBossRead.Mem.Swaps})");
    }

    // Two tiles south of the boss's line with the south shut, the north is picked: a way there is past the boss only when it goes on over the line and
    // the body beyond it (6.5 tiles). North-west ends at a wall 4.4 tiles aside, still in the body's way; north-east is open. North itself is another's.
    static void AcrossTheLine()
    {
        const float d = 0.7071f;
        Action<Scene> onNorth = s => s.Wind(10, 0f, 4.2f, 0.5f, 2.4f, 128);
        var m1 = Past(48, s => { onNorth(s); s.Skill.Cells = (x, y) => y < 0 || x <= -5 && y >= 5 ? CombatGround.Tile : CombatGround.Open; }, out bool one1, out string p1, y: 2f, side: 1);
        var m2 = Past(48, s => { onNorth(s); s.Skill.Cells = (x, y) => y < 0 || Math.Abs(x) >= 5 && y >= 5 ? CombatGround.Tile : CombatGround.Open; }, out bool one2, out string p2, y: 2f, side: 1);
        C(one1 && math.distance(m1, new float2(d, d)) < 0.01f && p1 == "pick=both bossHit=48 othersHit=0 foes=e10" && one2 && p2 == "pick=attack bossHit=48 othersHit=128 foes=e10",
            $"TD14 over the boss's line: the way that goes on past the body {V(m1)} [{p1}]; none but north does {V(m2)} [{p2}]");
    }

    // A fight of my own leaves the many body for a moment and comes back to it with a nearer enemy: it starts with that one, not with the last.
    static void ManyBodyAgain()
    {
        var s = new Scene(CombatFightCategory.ManyRanged);
        var a = s.Add(10, 2.5f, 0f); s.Frame(1f);
        bool first = s.Skill.Many.TargetId == 10;
        s.St.Category = CombatFightCategory.Melee1; s.Frame(1.1f);
        var b = s.Add(20, 0f, 1.5f); s.St.Category = CombatFightCategory.ManyRanged; s.Frame(1.2f);
        C(first && s.Skill.Many.TargetId == 20 && s.Skill.Fights == b, $"TD15 back in the many body after 0.1 s of the 1:1 one, the nearer enemy is the target (first={first} target={s.Skill.Many.TargetId}, not {a.E.Index})");
    }

    static void HitsReckonedOnce()
    {
        // past a boss with nothing else foretold no hit is reckoned; with two wind-ups each one's once in the frame, the many body's leave asking first
        List<int> Past1(CombatFightCategory cat, bool winds)
        {
            var s = new Scene(cat); s.Add(50, 6f, 6f);
            if (winds) { s.Wind(10, 0f, -2.2f, 0.5f, 3.3f, 128); s.Wind(11, 1f, -2.2f, 0.5f, 3.3f, 11); }
            var boss = s.Add(90, -4f, 0.5f, 48); boss.TargetsMe = false; boss.Kind.Boss = true;
            G.AICombatBossRead.PassTo(boss.E, -4f, 0.5f);
            s.Frame();
            return new List<int>(G.AICombatRules.Reckoned);
        }
        var none = Past1(CombatFightCategory.Melee1, false); var many = Past1(CombatFightCategory.ManyRanged, true);
        bool once = many.TrueForAll(e => many.FindAll(o => o == e).Count == 1);
        C(none.Count == 0 && once && many.Contains(10) && many.Contains(11) && many.Contains(90), $"TD10 one hit an enemy a frame: none [{string.Join(",", none)}], among two wind-ups [{string.Join(",", many)}]");
    }

    // A shot against the other attacks, by the hit of each: a skirmisher's 12 is taken for a brute's 128 or a boss's 48, a shaman's 81 is not
    // taken for a larva's 11 or the boss's 48.
    static void ShotsWeighed()
    {
        // in the many body: the shot flies at me from the south-west and is too wide to be got out of but to the north, where the brute strikes
        var t = new List<ManyThreat> { new ManyThreat { Id = 10, Kind = ManyKind.Melee, X = 0f, Y = 1.33f, Dist = 1.33f, Zone = 3.3f, Danger = 3.3f, AreaX = 0f, AreaY = 1.33f, AreaR = 3.6f, Hazard = true, HitIn = 0.76f, HitInConfirmed = true, StrikeIn = 0.56f, PreferX = 0f, PreferY = -1f, Need = 2.3f } };
        float2 Pick(int melee, int shot)
        {
            var tells = new List<AIHazardStep.NonCombatTellThreat> { new AIHazardStep.NonCombatTellThreat { EntityId = 10, X = 0f, Y = 1.33f, Radius = 3.8f, Pad = 0.5f, Left = 0.56f, Hit = melee } };
            AICombatMany.DodgePick(0f, 0f, t, 0, null, P, out float x, out float y, out _, out _, 5.7f, 0f, 0, tells, (a, b) => b > 0.3f ? 0 : shot);
            return new float2(x, y);
        }
        var p1 = Pick(128, 12); var p2 = Pick(11, 81);
        C(p1.y < -0.99f && p2.y > 0.3f, $"TD11 the many body: a brute's 128 is left through a shot of 12 {V(p1)}, a larva's 11 is taken for a shot of 81 {V(p2)}");

        // past a boss, the shooter read: all of the side is in the line of its shot
        float2 Boss(int boss, int shot, out string said, Action<Scene> more = null) => Past(boss, s => { AtMe(s, shot); s.Skill.Cells = (x, y) => x == 0 || y == 0 ? CombatGround.Open : CombatGround.Tile; more?.Invoke(s); }, out _, out said);
        var b1 = Boss(48, 12, out string q1); var b2 = Boss(48, 81, out string q2);
        C(b1.y < -0.99f && q1.StartsWith("pick=boss bossHit=48 othersHit=12 ", StringComparison.Ordinal) && Math.Abs(b2.x) > 0.99f && q2.StartsWith("pick=shot bossHit=48 othersHit=81 ", StringComparison.Ordinal),
            $"TD11 past a boss of 48: through a shot of 12 {V(b1)} [{q1}], out of a shot of 81 {V(b2)} [{q2}]");
        // the boss's hit not reckoned, or no more than the shot's: past the boss
        var b3 = Boss(0, 12, out string q3); var b4 = Boss(12, 12, out string q4);
        C(b3.y < -0.99f && q3.StartsWith("pick=boss bossHit=- othersHit=12 ", StringComparison.Ordinal) && b4.y < -0.99f && q4.StartsWith("pick=boss bossHit=12 othersHit=12 ", StringComparison.Ordinal),
            $"TD11 past a boss whose hit is not reckoned {V(b3)} [{q3}], or even with the shot's {V(b4)} [{q4}]");

        // another shot in the air that does not come at me says nothing: one that has passed me, one on another line, each of a shooter of 81 or not known
        string wrong = "";
        foreach (int owner in new[] { 98, -1 })
            foreach (bool passed in new[] { true, false })
            {
                Action<Scene> other = s =>
                {
                    if (owner >= 0) s.Add(owner, -6f, 7f, 81);
                    G.AICombatBossRead.InAir.Add(new LiveProjectile { Id = 6, OwnerId = owner, X = passed ? 0.3f : -6f, Y = 4f, DirX = passed ? 0f : 1f, DirY = passed ? 1f : 0f, Speed = 13f, SpeedRead = true, Radius = 0.5f });
                };
                var past = Boss(48, 12, out string q, other);
                var many = new Scene(CombatFightCategory.ManyRanged);   // a wind-up of 48 to the north, the same shot of 12 from the south
                many.Wind(10, 0f, 1.33f, 0.56f, 3.3f, 48); AtMe(many, 12); other(many);
                many.Skill.Cells = (x, y) => x == 0 || y == 0 ? CombatGround.Open : CombatGround.Tile;
                var m = many.Frame().move;
                if (past.y > -0.99f || !q.StartsWith("pick=boss bossHit=48 othersHit=12 ", StringComparison.Ordinal) || m.y > -0.99f) wrong += $" owner {owner} passed {passed}: {V(past)} [{q}] many {V(m)};";
            }
        // … nor one that has passed me and flies on the way I walk
        var after = Boss(48, 12, out string qa, s => { s.Add(98, -6f, 7f, 81); G.AICombatBossRead.InAir.Add(new LiveProjectile { Id = 6, OwnerId = 98, X = 0.3f, Y = -2f, DirX = 0f, DirY = -1f, Speed = 13f, SpeedRead = true, Radius = 0.5f }); });
        if (after.y > -0.99f || !qa.StartsWith("pick=boss bossHit=48 othersHit=12 ", StringComparison.Ordinal)) wrong += $" flies on before me: {V(after)} [{qa}];";
        C(wrong == "", $"TD13 only the shots a way leaves me in are weighed, not one that has passed or flies elsewhere{(wrong == "" ? "" : ":" + wrong)}");
    }
    // a shot of `hit` that flies north at me from 9 tiles off
    static void AtMe(Scene s, int hit)
    {
        s.Add(99, 6f, 7f, hit);
        G.AICombatBossRead.InAir.Add(new LiveProjectile { Id = 5, OwnerId = 99, X = 0f, Y = -9f, DirX = 0f, DirY = 1f, Speed = 13f, SpeedRead = true, Radius = 0.5f });
    }

    // The one who shot is among the threats too, and its shot is nearer than the end of the wind-up (the real RangeDodge → ApplyRangeDodgeThreat →
    // Frame). The shot flies north at me, its own dodge goes straight west: there the enemy to the north still hits at the end of its wind-up.
    static void ShooterAmongThreats()
    {
        bool mate = false; int lastBy = -1;
        float2 Both(int melee, int shot, float2 at, float left, Func<int, int, byte> cells, out bool byMelee)
        {
            var s = new Scene(CombatFightCategory.ManyRanged);
            s.Wind(10, at.x, at.y, left, 3.3f, melee).TargetsMe = !mate;
            var f = s.Add(99, 0f, -8f, shot);
            f.Kind.Known = true; f.Kind.RangeP = RangeProfile.Shaman; f.RangeRead = true; f.RangeStraight = true;
            f.RangePhase = RangePhase.Shot; f.ShotN = 1; f.ShotAt = 0.85f; f.ShotFrom = new float2(0f, -7.5f); f.ShotDir = new float2(0f, 1f); f.ShotHasLine = true;
            G.AICombatBossRead.InAir.Add(new LiveProjectile { Id = 5, OwnerId = 99, X = 0f, Y = -6f, DirX = 0f, DirY = 1f, Speed = 13f, SpeedRead = true, Radius = 0.5f });
            s.Skill.Cells = cells;
            var move = s.Frame().move;
            lastBy = s.Skill.Many.LastDodgeBy;
            byMelee = s.Skill.ManyThreatList.Count == 2 && s.Skill.ManyThreatList[1].Hazard && s.Skill.ManyThreatList[1].HitIn < s.Skill.ManyThreatList[0].HitIn && s.St.Dodging;
            return move;
        }
        // a way out of both is open: it is taken, whichever is the larger
        var north = new float2(0f, 1.33f);
        bool Out(float2 v) => math.distance(v * (5.7f * 0.51f), north) > 3.3f && Math.Abs(v.x) * 2f > 1.2f;
        var a = Both(128, 12, north, 0.56f, null, out bool an); var b = Both(11, 81, north, 0.56f, null, out bool bn);
        C(an && bn && Out(a) && Out(b), $"TD12 the shooter among the threats: out of its shot and of the wind-up, 12 and 128 {V(a)}, 81 and 11 {V(b)}");
        // only the four straight ways are open: west and east stay in the wind-up's reach, south in the shot's line — the smaller is taken
        Func<int, int, byte> cross = (x, y) => x == 0 || y == 0 ? CombatGround.Open : CombatGround.Tile;
        var c = Both(128, 12, north, 0.56f, cross, out bool cn); var d = Both(11, 81, north, 0.56f, cross, out bool dn);
        // a wind-up that does not reach me yet, where the only way out of the shot leads
        var e = Both(128, 12, new float2(-4.2f, 0f), 0.56f, (x, y) => x == 0 || y == 0 && x < 0 ? CombatGround.Open : CombatGround.Tile, out bool en);
        // the memory the leave's window reads keeps the shooter, whoever the way is picked by
        bool memory = lastBy == 99;
        // an enemy winding up at a mate 4.2 tiles to the west, none of my threats: out of the shot to the east
        mate = true; var h = Both(128, 12, new float2(-4.2f, 0f), 0.56f, cross, out _); mate = false;
        C(memory && h.x > 0.99f, $"TD12 a wind-up at a mate that is none of my threats: out of the shot away from it {V(h)}; the dodge's memory keeps the shooter ({memory})");
        C(cn && dn && en && c.y < -0.99f && Math.Abs(d.x) > 0.99f && Math.Abs(e.y) > 0.99f, $"TD12 not both: a shot of 12 for a brute's 128 {V(c)}, a larva's 11 for a shot of 81 {V(d)}; no walk into a brute out of a shot of 12 {V(e)}");
    }

    static void ManyBodyByAll()
    {
        // M6 in the body: A cannot be got out of, B can
        var s = new Scene(CombatFightCategory.ManyRanged);
        s.Wind(10, -1.33f, 0f, 0.31f, 3.3f, 50); s.Wind(20, 2.3f, 0f, 0.36f, 3.3f, 50);
        var both = s.Frame();
        // the brute ahead of me, another in the air coming down behind me; its own body does not call for a dodge
        s = new Scene(CombatFightCategory.ManyRanged);
        s.Wind(10, 0f, 1.33f, 0.56f, 3.3f, 128);
        var alone = s.Frame();
        s = new Scene(CombatFightCategory.ManyRanged);
        s.Wind(10, 0f, 1.33f, 0.56f, 3.3f, 128);
        var j = s.Add(20, 2f, -3f, 37); j.JumpPhase = CombatJumpPhase.Air; j.JumpHasLand = true; j.JumpLand = new float2(0f, -2.9f); j.JumpStateLeft = 0.45f;
        var land = s.Frame();
        // where that walk is when the brute's wind-up ends and when the other comes down (a start of 0.05 s, 5.7 tiles/s)
        float fromBrute = math.distance(land.move * 5.7f * 0.51f, new float2(0f, 1.33f)), fromLanding = math.distance(land.move * 5.7f * 0.40f, new float2(0f, -2.9f));
        C(both.move.x < -0.3f && alone.move.y < -0.99f && fromBrute > 3.3f && fromLanding > 2.1f && s.St.Dodging,
            $"TD2 the many body's input: out of the one that can be got out of ({both.move.x:F2},{both.move.y:F2}); straight back ({alone.move.x:F2},{alone.move.y:F2}), out of both with a landing behind me ({land.move.x:F2},{land.move.y:F2}: {fromBrute:F2} from the brute, {fromLanding:F2} from the landing)");

        // a shot in the air too: straight back from the brute follows its line, so the dodge goes where both are left behind; clear of a shot that
        // passes behind me, the dodge does not step into its line
        s = new Scene(CombatFightCategory.ManyRanged);
        s.Wind(10, 0f, 1.33f, 0.56f, 3.3f, 128); InLine();
        var both2 = s.Frame();
        s = new Scene(CombatFightCategory.ManyRanged);
        s.Wind(10, 0f, 1.33f, 0.8f, 3.3f, 128);
        G.AICombatBossRead.InAir.Add(new LiveProjectile { Id = 5, OwnerId = 99, X = -6f, Y = -1.5f, DirX = 1f, DirY = 0f, Speed = 13f, SpeedRead = true, Radius = 0.5f });
        var beside = s.Frame();
        C(math.distance(both2.move, new float2(-0.7071f, -0.7071f)) < 0.01f && Math.Abs(beside.move.x) > 0.99f && s.St.Dodging,
            $"TD2 a wind-up and a shot at once: out of both {V(both2.move)}; along the line of one I am clear of {V(beside.move)}");
    }
}
