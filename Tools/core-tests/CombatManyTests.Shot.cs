// CMY — the melee many body against a guessed straight shooter: CavelingSkirmisher read as a straight shooter for its shot (GuessShot)
// and struck between its shots (GuessShotNext as the strike gate's cooldown); the burn margin only for a burning shot; a done target left
// out of the many escape; a shot's damage record put on its shooter (CombatShotOwners).
using System;
using System.Collections.Generic;

public static partial class CombatManyTests
{
    static void ShotFix()
    {
        // GuessShot — no melee, the record's one attack a straight shot (CavelingSkirmisher); the Shaman is a Shooter (melee + shot),
        // the Electro-Pest a GuessJump kind; a shot not read straight (combatrange.off, the entity's state) is no GuessShot
        var skirm = Kind("CavelingSkirmisher", melee: false, other: "range", range: true);
        var shaman = Kind("CavelingShaman", melee: true, other: "range", range: true);
        var pest = Kind("AFPestElectric", melee: false, other: "jump", jump: true, jumpTell: 0.40f);
        var notStraight = skirm; notStraight.RangeKnown = false;
        var bossShot = Kind("Boss", melee: false, other: "range", range: true, boss: true);
        Program.Check(AICombatMany.KindOf(skirm) == ManyKind.Guess && AICombatMany.GuessShot(skirm) && !AICombatMany.GuessJump(skirm)
            && AICombatMany.KindOf(shaman) == ManyKind.Shooter && !AICombatMany.GuessShot(shaman)
            && AICombatMany.GuessJump(pest) && !AICombatMany.GuessShot(pest)
            && !AICombatMany.GuessShot(notStraight) && AICombatMany.KindOf(notStraight) == ManyKind.Guess && !AICombatMany.GuessShot(bossShot),
            "CMY 척후병 1안: CavelingSkirmisher (melee 0, range 1, straight) is a GuessShot kind; the Shaman stays a Shooter, the Electro-Pest a GuessJump kind; an unread shot and a boss are not");

        // the next shot: the game's cooldown (AttackCooldownTimerCD) starts when the shot's end is over
        float n1 = AICombatMany.GuessShotNext(RangePhase.Windup, true, true, 1.5f, 0.2f, 2f, out string s1);
        float n2 = AICombatMany.GuessShotNext(RangePhase.Shot, true, true, 0f, 0.05f, 2f, out string s2);
        float n3 = AICombatMany.GuessShotNext(RangePhase.After, false, false, -1f, 0.2f, 2f, out string s3);
        float n4 = AICombatMany.GuessShotNext(RangePhase.Ready, true, true, 2.2f, 0.6f, 2f, out string s4);
        float n5 = AICombatMany.GuessShotNext(RangePhase.Ready, true, true, 0f, 3.5f, 2f, out string s5);
        float n6 = AICombatMany.GuessShotNext(RangePhase.Ready, true, false, -1f, -1f, 2f, out string s6);
        float n7 = AICombatMany.GuessShotNext(RangePhase.Ready, false, false, -1f, 0.5f, 2f, out string s7);
        float n8 = AICombatMany.GuessShotNext(RangePhase.Ready, false, false, -1f, -1f, 2f, out string s8);
        Program.Check(n1 == 0f && s1 == "windup" && n2 == 2f && s2 == "attack+low" && n3 == 2f && n4 == 2.2f && s4 == "timer" && n5 == 0f && s5 == "ready"
            && n6 == 2f && s6 == "new-timer" && Math.Abs(n7 - 1.5f) < 1e-5f && s7 == "shot+low" && n8 == -1f && s8 == "unknown",
            $"CMY 척후병 1안: the next shot — wind-up 0, from the shot to the attack's end the cooldown's low end, then the timer's rest (0 ready), a timer not started its low end, not read: the low end after the last shot, none seen unknown ({n1},{n2},{n3},{n4},{n5},{n6},{n7:F2},{n8})");

        // … as the fighting body's cooldown: the gate opens after the shot and shuts in the wind-up and just before the cooldown's end
        float gz = P.FoeReachFallback + 0.3f + P.GuessReachPad;
        CombatBodyOut At(float next)
        {
            var foe = new CombatFoeRead { Phase = 0, PhaseLeft = -1f, SinceTellEnd = -1f, CooldownLeft = next, Anticipation = -1f, CooldownMin = -1f, Range = -1f, BodyRadius = 0.3f, Dist = 1.2f, HitMeAgo = -1f };
            var bi = new CombatBodyIn { Now = 10f, MeX = 0f, MeY = 0f, HasTarget = true, FoeX = 1.2f, FoeY = 0f, Foe = foe, Zone = gz, TargetsMe = true, SwingLen = P.SwingSeconds, HandReady = true };
            return AICombatBody.Step(bi, new CombatBodyMemory(), P);
        }
        var afterShot = At(n2); var timer = At(n4); var windup = At(n1); var ready = At(n5); var late = At(0.3f); var unknown = At(n8);
        Program.Check(afterShot.GateOpen && afterShot.Primary && afterShot.State == CombatBodyState.Strike && timer.GateOpen && timer.Primary
            && !windup.GateOpen && !windup.Primary && windup.State == CombatBodyState.Bait && !ready.Primary && !late.GateOpen && !unknown.Primary,
            $"CMY 척후병 1안: struck right after its shot (next {n2:F1}: gate {afterShot.Gate:F2}, strike) and while its cooldown runs ({n4:F1}); no swing in its wind-up, when it is ready, 0.3 s before the cooldown's end, nor on an unknown");

        // the burn margin only for a kind whose record shoots a burning projectile (9201, 9204, 3552)
        {
            var me = new CombatMyEffects { Armor = 34, Read = true };
            AIGameFacts.Monster(3061, 0, out var sk); AIGameFacts.Monster(3051, 0, out var sh); AIGameFacts.Monster(3058, 0, out var shb); AIGameFacts.Monster(3133, 0, out var lb); AIGameFacts.Monster(3053, 0, out var hu); AIGameFacts.Monster(3551, 0, out var vs);
            var ik = AICombatFacts.TakenInFromFacts(sk, "CavelingSkirmisher"); ik.Me = me; var tk = AICombatFacts.Taken(ik, P);
            var ish = AICombatFacts.TakenInFromFacts(sh, "CavelingShaman"); ish.Me = me; var ts = AICombatFacts.Taken(ish, P);
            Program.Check(!AICombatFacts.BurnShotKind(sk) && AICombatFacts.BurnShotKind(sh) && AICombatFacts.BurnShotKind(shb) && AICombatFacts.BurnShotKind(lb) && AICombatFacts.BurnShotKind(vs) && !AICombatFacts.BurnShotKind(hu) && !AICombatFacts.BurnShotKind(null),
                "CMY 척후병 2안: the burning shot from the record's projectile — the Shaman, its boss (9201), the lava butterfly (9204) and the void Shaman (3552) burn; the Skirmisher's spear (9242) and the Hunter's musket (9200) do not");
            Program.Check(tk.Dot == 0 && tk.OneHit == tk.Max && tk.Max <= 24 && !AICombatFacts.SrcWord(tk).Contains("+dot") && ts.Dot == 52 && ts.OneHit == ts.Max + 52,
                $"CMY 척후병 2안: the Skirmisher's one hit is its shot alone ({tk.OneHit}, taken {tk.Min}~{tk.Max}; was +52 = 76); the Shaman keeps its burn ({ts.OneHit} = {ts.Max} + {ts.Dot})");
            var seen = AICombatFacts.Taken(new CombatTakenIn { Field = -1, Data = -1, KindData = 48, KindDataKind = "range", RangedKind = true, DotSeen = 65, Me = me }, P);
            var seenBurn = AICombatFacts.Taken(new CombatTakenIn { Field = -1, Data = -1, KindData = 102, KindDataKind = "range", RangedKind = true, BurnShot = true, DotSeen = 65, Me = me }, P);
            Program.Check(seen.Dot == 0 && seenBurn.Dot == 65,
                "CMY 척후병 2안: a burn seen on me (65) adds to a burning kind's hit only — not to a ranged kind whose shot does not burn");
            var ff = new CombatFightFacts { Taken = ts, HitsToKill = 3, HitsICanTake = 1 }; var fk = new CombatFightFacts { Taken = tk, HitsToKill = 3, HitsICanTake = 1 };
            Program.Check(AICombatFacts.Text(ff).Contains(", +dot 52)") && !AICombatFacts.Text(fk).Contains("+dot"),
                "CMY 척후병 2안: the take / retreat line says the burn margin (+dot 52) in the one hit's parentheses, and none for the Skirmisher");
            // 'hp onehit CavelingSkirmisher': the health = the shot's one hit, one hit can down me — the leave comes
            int hpv = AITestRules.OneHitHp(tk, 178);
            var call = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 23, WorstHitsICanTake = AICombatFacts.HitsICanTake(hpv, tk.OneHit), SumHitsToKill = 23 }, P);
            Program.Check(hpv == tk.OneHit && call.Decided && !call.Fight && call.Rule == "one-hit-down",
                $"CMY 척후병 2안: 'hp onehit CavelingSkirmisher' sets {hpv} and the escape rule still leaves (one-hit-down; 23 swings at 900)");
        }

        // ManyEscape: a target with one swing left (or dead) is left out — the Caveling (one hit 83 at health 83, one swing left) and the
        // Skirmisher (one hit 24, three swings)
        {
            int hp = 83;
            var one = new CombatEscapeFacts { Threats = 2, TargetHitsToKill = 1, WorstHitsICanTake = AICombatFacts.HitsICanTake(hp, 83), SumHitsToKill = 1 };
            var mix3 = AICombatDecide.ManyEscape(one, AICombatFacts.HitsICanTake(hp, 24), 3, 1);
            var c3 = AICombatDecide.EscapeRule(mix3, P);
            var alive = one; alive.TargetHitsToKill = 2; alive.SumHitsToKill = 2;
            var cA = AICombatDecide.EscapeRule(AICombatDecide.ManyEscape(alive, AICombatFacts.HitsICanTake(hp, 24), 3, 1), P);
            var gone = alive; gone.TargetHitsToKill = 3; gone.SumHitsToKill = 3;
            var cG = AICombatDecide.EscapeRule(AICombatDecide.ManyEscape(gone, AICombatFacts.HitsICanTake(hp, 24), 3, 1, targetGone: true), P);
            Program.Check(!(c3.Decided && !c3.Fight) && mix3.WorstHitsICanTake == 4 && mix3.SumHitsToKill == 3 && cA.Decided && !cA.Fight && cA.Rule == "one-hit-down" && !(cG.Decided && !cG.Fight)
                && AICombatDecide.TargetDone(1, false) && AICombatDecide.TargetDone(5, true) && !AICombatDecide.TargetDone(2, false),
                $"CMY 척후병 2안: the dying Caveling (one swing left) is no reason to leave — the Skirmisher alone (can take {mix3.WorstHitsICanTake}, {mix3.SumHitsToKill} swings) stays; two swings left still leaves; a target gone from the sense is left out too");
        }

        // a shot's damage record names the projectile — its owner read the first frame, kept while the slot holds (the shot is gone next frame)
        {
            var so = new CombatShotOwners();
            long shooter = (7L << 32) | 1, cav = (9L << 32) | 1, spear = (31L << 32) | 1;
            so.Frame(new List<(long, long, long)> { (100, cav, 0) });
            so.Frame(new List<(long, long, long)> { (100, cav, 0), (120, spear, shooter) });
            bool first = so.Names(120, spear, shooter) && !so.Names(120, spear, cav) && so.Names(100, cav, cav);
            so.Frame(new List<(long, long, long)> { (100, cav, 0), (120, spear, 0) });   // the spear is gone: its owner no longer readable
            bool kept = so.Names(120, spear, shooter) && so.Owner(120, spear) == shooter;
            so.Frame(new List<(long, long, long)> { (130, cav, 0) });   // the slot was written over
            bool dropped = so.Owner(120, spear) == 0 && so.Count == 0;
            Program.Check(first && kept && dropped && !so.Names(130, cav, 0),
                "CMY 척후병 결함 B: a record slot of a spear is the Skirmisher's (its owner) from the frame it is seen, still after the spear is gone, until the slot is written over; a melee slot names its attacker");
            // … into the measure: the Skirmisher's record (Phase 0) and my drop in one frame are its hit — not the Caveling's open attack
            var m = new CombatMeasure();
            var cv = new CombatFoeSample { Id = 42, Name = "Caveling", Phase = 0, PhaseLeft = -1f, Anticipation = 0.35f, AttackLen = 0.6f, X = 1.1f, Y = 0f, Zone = 2.3f, RecTick = -1 };
            var sk = new CombatFoeSample { Id = 7, Name = "CavelingSkirmisher", Phase = 0, PhaseLeft = -1f, Anticipation = -1f, AttackLen = -1f, X = -1.2f, Y = 0f, Zone = 2.3f, RecTick = -1 };
            void F(double t, int h) => m.Frame(new CombatMeSample { T = t, Tick = (long)Math.Round(t * 20.0), TickRate = 20f, Hp = h, HpIsHit = true }, new List<CombatFoeSample> { cv, sk });
            F(0.95, 66);
            cv.Phase = 1; cv.PhaseLeft = 0.35f; F(1.0, 66);
            cv.Phase = 2; cv.PhaseLeft = 0.6f; F(1.35, 66);
            sk.RecTick = 30; F(1.5, 44);
            Program.Check(m.HitsCounted == 1 && m.LastHitFoe == 7 && m.HitsUnplaced == 0 && m.Lines.Exists(l => l.StartsWith("hit ") && l.Contains("src=rec") && l.Contains("CavelingSkirmisher")) && !m.Lines.Exists(l => l.StartsWith("hit ") && l.Contains("e=42")),
                $"CMY 척후병 결함 B: with the shot's record on the Skirmisher its hit is counted on it (src=rec), not on the Caveling's attack that ended 0.15 s before (counted {m.HitsCounted}, lastHitFoe {m.LastHitFoe})");
        }

        // the wiring (Unity side: read in the live run)
        string many = Src("AICombatScriptSkill.Many.cs"), sense = Src("AICombatSense.cs"), range = Src("AIRangeRead.cs"), rules = Src("AICombatRules.cs");
        Program.Check(many.Contains("if (k == ManyKind.Shooter || k == ManyKind.Guess && _mGuessShot.Contains(f.E))") && many.Contains("if (AICombatMany.GuessShot(th)) GuessShotSeen(f);")
            && many.Contains("foe.CooldownLeft = AICombatMany.GuessShotNext(") && many.Contains("_mGuessBlind.Contains(tf.E) && !shot && !jump && now < _mGuessBackUntil")
            && range.Contains("em.GetComponentData<AttackCooldownTimerCD>(e).Value") && sense.Contains("st.ShotOwners.Names(") && sense.Contains("em.HasComponent<ProjectileCD>(a) && em.HasComponent<OwnerReferenceCD>(a)")
            && sense.Contains("k.BurnShot = AICombatFacts.BurnShotKind(gm);") && rules.Contains("BurnShot = k.BurnShot,") && rules.Contains("AICombatDecide.ManyEscape(xf, ow, os >= int.MaxValue ? int.MaxValue : (int)os, n, gone)"),
            "CMY 척후병 wiring: the GuessShot kind takes the Shooter lane and dodge, its next shot is the melee body's cooldown (no hit-and-run), the range read has the cooldown timer, the record's shot slots go to their owner, the burn flag and the done target reach the rules");
    }
}
