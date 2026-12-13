// CMY — the melee many body against a GuessJump kind (AFPestElectric struck between its jumps: GuessJumpNext as the strike gate's
// cooldown), a kill counted as progress (ManyMemory.Killed), and 'cannot flee' ④ — a ranged chaser whose shots would down me in the
// flight (AICombatFlee.RangedPursuitCost) keeps a health leave in the fight; the other leaves run as ever.
using System;
using System.Collections.Generic;

public static partial class CombatManyTests
{
    static void PestFix()
    {
        // the next jump: the game starts the cooldown (AttackCooldownTimerCD) when the landing's pause is over
        float j1 = AICombatMany.GuessJumpNext(CombatJumpPhase.Windup, -1f, true, true, 0f, 1.0f, 1f, out string s1);
        float j2 = AICombatMany.GuessJumpNext(CombatJumpPhase.Air, 0.3f, true, true, 0f, -1f, 1f, out string s2);
        float j3 = AICombatMany.GuessJumpNext(CombatJumpPhase.Landed, 0.2f, true, true, 0f, 0.3f, 1f, out string s3);
        float j4 = AICombatMany.GuessJumpNext(CombatJumpPhase.Ready, -1f, true, true, 1.0f, 0.7f, 1f, out string s4);
        float j5 = AICombatMany.GuessJumpNext(CombatJumpPhase.Ready, -1f, true, true, 0f, 2.0f, 1f, out string s5);
        float j6 = AICombatMany.GuessJumpNext(CombatJumpPhase.Ready, -1f, true, false, -1f, -1f, 1f, out string s6);
        float j7 = AICombatMany.GuessJumpNext(CombatJumpPhase.Ready, -1f, false, false, -1f, 0.4f, 1f, out string s7);
        float j8 = AICombatMany.GuessJumpNext(CombatJumpPhase.Ready, -1f, false, false, -1f, -1f, 1f, out string s8);
        float j9 = AICombatMany.GuessJumpNext(CombatJumpPhase.Landed, -1f, false, false, -1f, 0.1f, -1f, out string s9);
        Program.Check(j1 == 0f && s1 == "windup" && j2 == 0f && s2 == "air" && Math.Abs(j3 - 1.2f) < 1e-5f && s3 == "land+low"
            && Math.Abs(j4 - 1.0f) < 1e-5f && s4 == "timer" && j5 == 0f && s5 == "ready" && j6 == 0f && s6 == "ready"
            && Math.Abs(j7 - 0.6f) < 1e-5f && s7 == "landed+low" && j8 == -1f && s8 == "unknown" && j9 == 0f,
            $"CMY 페스트: the next jump — wind-up and air 0 (it hits all through the air), landed the pause's rest + the low end, then the timer's rest (0 ready, a timer that never ran ready), not read: the low end after the landing seen, none seen unknown ({j1},{j2:F2},{j3:F2},{j4:F2},{j5},{j6},{j7:F2},{j8},{j9})");

        // … as the fighting body's cooldown: struck after the landing and while the cooldown runs; no swing in the wind-up, when it is
        // ready, 0.3 s before the cooldown's end, nor on an unknown
        float gz = P.FoeReachFallback + 0.3f + P.GuessReachPad;
        CombatBodyOut At(float next)
        {
            var foe = new CombatFoeRead { Phase = 0, PhaseLeft = -1f, SinceTellEnd = -1f, CooldownLeft = next, Anticipation = -1f, CooldownMin = -1f, Range = -1f, BodyRadius = 0.3f, Dist = 1.2f, HitMeAgo = -1f };
            var bi = new CombatBodyIn { Now = 10f, MeX = 0f, MeY = 0f, HasTarget = true, FoeX = 1.2f, FoeY = 0f, Foe = foe, Zone = gz, TargetsMe = true, SwingLen = P.SwingSeconds, HandReady = true };
            return AICombatBody.Step(bi, new CombatBodyMemory(), P);
        }
        var landed = At(j3); var cd = At(j4); var wind = At(j1); var ready = At(j5); var late = At(0.3f); var unk = At(j8);
        Program.Check(landed.GateOpen && landed.Primary && landed.State == CombatBodyState.Strike && cd.GateOpen && cd.Primary
            && !wind.GateOpen && !wind.Primary && !ready.Primary && !late.GateOpen && !unk.Primary,
            $"CMY 페스트: struck right after its landing (next {j3:F1}: gate {landed.Gate:F2}, strike) and while its cooldown runs ({j4:F1}); no swing in its wind-up, when it is ready, 0.3 s before the cooldown's end, nor on an unknown");

        // the record: AFPestElectric 6839 — wind-up 0.40, air 0.70, cooldown 1~1 (the landing's pause 0.5 is the game's code)
        {
            AIGameFacts.Monster(6839, 0, out var pm);
            var J = JumpProfile.FromFacts(pm);
            float cycle = J.Tell + J.Air + J.LandPause + J.CooldownMin;
            Program.Check(Math.Abs(J.Tell - 0.4f) < 1e-4f && Math.Abs(J.Air - 0.7f) < 1e-4f && Math.Abs(J.CooldownMin - 1f) < 1e-4f && Math.Abs(J.LandPause - 0.5f) < 1e-4f && JumpProfile.Red.CooldownMin < 0f,
                $"CMY 페스트: the jump profile has the record's cooldown (Electro-Pest {J.CooldownMin:0.0}; the measured default none) and the landing's pause {J.LandPause:0.0} — a jump every {cycle:F1} s at most (live: about 2.5 s)");
            float gate = landed.Gate;
            Program.Check(J.LandPause + J.CooldownMin > gate + P.SwingSeconds,
                $"CMY 페스트: the window after its landing ({J.LandPause + J.CooldownMin:F1} s) holds a swing before the gate shuts (gate {gate:F2} + swing {P.SwingSeconds:F2})");
        }

        // a kill is progress: the threat's last health seen counts as damage (the sense never reads the frame its health is 0)
        {
            var m = new ManyMemory();
            var t = new List<ManyThreat> { new ManyThreat { Id = 5, Name = "CavelingSkirmisher", Kind = ManyKind.Guess, Dist = 2f, Band = 3f, Hp = 120, Chase = 5f }, new ManyThreat { Id = 6, Name = "AFPestElectric", Kind = ManyKind.Guess, Dist = 2f, Band = 3f, Hp = 300, Chase = 2f } };
            AICombatMany.Update(t, m, 10f, 5.7f, P);
            var t2 = t[0]; t2.Hp = 79; t[0] = t2; AICombatMany.Update(t, m, 10.5f, 5.7f, P);
            long afterHit = m.DamageSum;
            t.RemoveAt(0); AICombatMany.Update(t, m, 11f, 5.7f, P);   // gone from the sense (its health 0 not read)
            bool noneYet = m.DamageSum == afterHit && m.DmgAt == 10.5f;
            m.Killed(5, 11f); long afterKill = m.DamageSum; float killAt = m.DmgAt;
            m.Killed(5, 11.1f); m.Killed(99, 11.1f);   // once only; a threat not in the memory is not counted
            Program.Check(afterHit == 41 && noneYet && afterKill == 120 && killAt == 11f && m.Kills == 1 && m.DamageSum == 120 && m.DmgAt == 11f,
                $"CMY 처치 진척: a threat's drop (41) and its kill (its last health 79) are damage; the kill moves the progress time to the kill (sum {m.DamageSum}, at {m.DmgAt}, kills {m.Kills}); counted once, an unknown one not");
            // … into the state's no-progress clock: stuck 15 s after the kill, not after the last hit before it
            var st = new CombatScriptState(11); st.BeginFight(1, 0f); st.TakeOver(0f);
            st.Progress(-2, (int)afterHit, false, 10.5f); st.Progress(-2, (int)afterKill, false, 11f);
            Program.Check(!st.Stuck(25.6f, P) && st.Stuck(26.1f, P),
                "CMY 처치 진척: the many body's progress (Progress(-2, DamageSum)) is the kill's time — 'no progress 15 s' comes 15 s after the kill");
            m.Reset();
            Program.Check(m.Kills == 0 && m.DamageSum == 0, "CMY 처치 진척: a new stretch starts its kills at 0");
        }

        // 'cannot flee' ④ — the record's CavelingSkirmisher 3061: chase 5 (my flight's pace 0.55 × 5.7 = 3.1: it keeps me in its reach 15),
        // gives up after 7~10 s, a shot every 0.5 + 2.5 s, one hit 24 through armour 34
        {
            AIGameFacts.Monster(3061, 0, out var sk);
            var me = new CombatMyEffects { Armor = 34, Read = true };
            var ik = AICombatFacts.TakenInFromFacts(sk, "CavelingSkirmisher"); ik.Me = me; int oneHit = AICombatFacts.Taken(ik, P).OneHit;
            var R = RangeProfile.FromFacts(sk); float reach = AICombatFacts.KindRangeMax(sk);
            var pin = AICombatFlee.PursuitIn(3f, P.Walk, sk.chaseTilesPerSec ?? -1f, reach, sk.chaseGiveUpMaxSec ?? -1f, sk.chaseNeverGivesUp == true, R, oneHit);
            var c = AICombatFlee.RangedPursuitCost(pin, P);
            Program.Check(Math.Abs(pin.ShotEvery - 3f) < 1e-4f && Math.Abs(pin.GiveUpMax - 10f) < 1e-4f && reach >= 15f - 1e-3f && !c.OutRuns && Math.Abs(c.Seconds - 10f) < 1e-4f && Math.Abs(c.Hits - 2f) < 1e-3f && oneHit >= 20 && oneHit <= 24 && Math.Abs(c.Damage - 2f * oneHit) < 0.05f,
                $"CMY 도주 불가 ④: the Skirmisher's flight cost from its record — {c.Seconds:F1} s in its reach (it gives up after {pin.GiveUpMax:0} s, never outrun), {c.Shots:F2} shots × {P.FleeShotHitShare} = {c.Hits:F2} hits × {oneHit} = {c.Damage:F0}");
            Program.Check(AICombatFlee.Pursued(c, oneHit) && AICombatFlee.Pursued(c, 2 * oneHit - 1) && !AICombatFlee.Pursued(c, 2 * oneHit + 1) && !AICombatFlee.Pursued(c, 172) && !AICombatFlee.Pursued(default, 10),
                "CMY 도주 불가 ④: at the health leave (one hit can down me) the flight downs me: pursued; above two hits and at full health (172) not; no shot read: never");
            // a chaser slower than FleeSlowerShare × my walk (4.56) costs nothing — chase 3 (the Shaman's) from 3 tiles; my slow walk (× 0.5:
            // 2.28) makes the same chaser count; one that never gives up counts to FleeMaxSeconds; one that does not chase (a turret) nothing
            var slow = AICombatFlee.RangedPursuitCost(new RangedPursuitIn { Dist = 3f, MyWalk = P.Walk, Chase = 3f, RangeMax = 15f, GiveUpMax = 10f, ShotEvery = 3.1f, OneHit = 130 }, P);
            var never = AICombatFlee.RangedPursuitCost(AICombatFlee.PursuitIn(3f, P.Walk, 5f, 15f, 10f, true, R, oneHit), P);
            var slowed = AICombatFlee.RangedPursuitCost(new RangedPursuitIn { Dist = 3f, MyWalk = P.Walk * 0.5f, Chase = 3f, RangeMax = 15f, GiveUpMax = 10f, ShotEvery = 3.1f, OneHit = 130 }, P);
            var turret = AICombatFlee.RangedPursuitCost(new RangedPursuitIn { Dist = 3f, MyWalk = P.Walk, Chase = -1f, RangeMax = 15f, GiveUpMax = -1f, ShotEvery = 2.2f, OneHit = 24 }, P);
            Program.Check(!AICombatFlee.Pursued(turret, 1) && turret.Damage == 0f && slow.Damage == 0f && !AICombatFlee.Pursued(slow, 1) && Math.Abs(never.Seconds - P.FleeMaxSeconds) < 1e-4f && !slowed.OutRuns && AICombatFlee.Pursued(slowed, 130),
                $"CMY 도주 불가 ④: a chaser at chase 3 (≤ {P.FleeSlowerShare} × {P.Walk}) costs nothing; my slow walk (× 0.5) makes it count ({slowed.Damage:F0}); one that never gives up counts to FleeMaxSeconds ({never.Seconds:F0} s); a turret costs nothing");
            // the record's ranged kinds: the Skirmisher and the Assassin (chase 5) count; the Shaman, Hunter, Scholar (3), the void Shaman and the
            // lava butterfly (4), the crab (3.6), the golem (1.5) do not — each at the health leave (health = its one hit, 3 tiles off)
            string counted = "";
            foreach (int id in new[] { 3061, 3059, 3051, 3053, 3056, 3401, 3551, 3133, 3105, 3057 })
            {
                AIGameFacts.Monster(id, 0, out var gm);
                var rk = RangeProfile.FromFacts(gm);
                var ck = AICombatFlee.RangedPursuitCost(AICombatFlee.PursuitIn(3f, P.Walk, gm.chaseTilesPerSec ?? -1f, AICombatFacts.KindRangeMax(gm), gm.chaseGiveUpMaxSec ?? -1f, gm.chaseNeverGivesUp == true, rk, 100), P);
                if (AICombatFlee.Pursued(ck, 100)) counted += (counted == "" ? "" : ",") + id;
            }
            Program.Check(counted == "3061,3059", $"CMY 도주 불가 ④: of the record's ranged chasers only the chase-5 kinds count (CavelingSkirmisher 3061, CavelingAssassin 3059) — not the Shaman / Hunter / Scholar / GhostScholar / void Shaman / lava butterfly / crab / golem: {counted}");
        }

        // … the rows: only the health leave stays; one swing left, a boss, no weapon, the broken weapon as ever
        {
            var esc = new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 7, WorstHitsICanTake = 1, SumHitsToKill = 7 };
            var escP = esc; escP.Pursued = true;
            var cLeave = AICombatDecide.EscapeRule(esc, P); var cStay = AICombatDecide.EscapeRule(escP, P);
            var healthy = escP; healthy.WorstHitsICanTake = 3; var cHealthy = AICombatDecide.EscapeRule(healthy, P);
            var broken = healthy; broken.WeaponBroken = true; var cBroken = AICombatDecide.EscapeRule(broken, P);
            var near = escP; near.TargetHitsToKill = 2; near.SumHitsToKill = 2; var cNear = AICombatDecide.EscapeRule(near, P);
            var many = AICombatDecide.ManyEscape(escP, 1, 3, 1); var cMany = AICombatDecide.EscapeRule(many, P);
            Program.Check(cLeave.Decided && !cLeave.Fight && cLeave.Rule == "one-hit-down" && cStay.Decided && cStay.Fight && cStay.Rule == "ranged-pursuit"
                && cHealthy.Decided && cHealthy.Fight && cHealthy.Rule == "ranged-pursuit" && cBroken.Decided && !cBroken.Fight && cBroken.Rule == "weapon-broken" && cNear.Fight && cNear.Rule == "ranged-pursuit" && many.Pursued && cMany.Rule == "ranged-pursuit",
                $"CMY 도주 불가 ④: pursued blocks any health leave at any hits-to-down; weapon-broken still leaves first; many escape keeps it ({cStay.Rule}, {cBroken.Rule}, {cMany.Rule})");
            var eng = new CombatEngageFacts { HasWeapon = true, HitsToKill = 7, HitsICanTake = 1, Avoid = CombatAvoid.Avoidable, Pursued = true, HpRatio = 0.15f };
            var eStay = AICombatDecide.Engage(eng, P);
            var engBoss = eng; engBoss.Boss = true; var eBoss = AICombatDecide.Engage(engBoss, P);
            var engNo = eng; engNo.HasWeapon = false; var eNo = AICombatDecide.Engage(engNo, P);
            var engOne = eng; engOne.HitsToKill = 1; var eOne = AICombatDecide.Engage(engOne, P);
            var engPlain = eng; engPlain.Pursued = false; var ePlain = AICombatDecide.Engage(engPlain, P);
            Program.Check(eStay.Fight && eStay.Rule == "ranged-pursuit" && !eBoss.Fight && eBoss.Rule == "boss" && !eNo.Fight && eNo.Rule == "no-weapon" && eOne.Rule == "one-swing" && !ePlain.Fight && ePlain.Rule == "one-hit-down",
                $"CMY 도주 불가 ④: the engage — a health leave is a fight (ranged-pursuit); a boss and no weapon still leave, one swing still fights ({eStay.Rule}, {eBoss.Rule}, {eNo.Rule}, {eOne.Rule}, {ePlain.Rule})");
            // the health leave with ④ and a broken weapon with no other: nothing to fight with — the weapon leave as ever
            var brokenLow = escP; brokenLow.WeaponBroken = true; var cBrokenLow = AICombatDecide.EscapeRule(brokenLow, P);
            var brokenSpare = brokenLow; brokenSpare.OtherWeapon = true; var cBrokenSpare = AICombatDecide.EscapeRule(brokenSpare, P);
            Program.Check(cBrokenLow.Decided && !cBrokenLow.Fight && cBrokenLow.Rule != "ranged-pursuit" && cBrokenSpare.Fight && cBrokenSpare.Rule == "ranged-pursuit",
                $"CMY 도주 불가 ④: a broken weapon with no other is no reason to stay ({cBrokenLow.Rule}); with a spare to swap in it stays ({cBrokenSpare.Rule})");
            var st = new CombatScriptState(12);
            st.LatchPursued("④ x", 7, 1, 10f, P);
            Program.Check(st.Pursued(24.9f) && !st.Pursued(25.1f) && !st.CannotFlee(11f) && st.PursuedWhy == "④ x" && st.PursuedFoe == 7 && st.PursuedFoeVer == 1,
                "CMY 도주 불가 ④: the judgement holds CannotFleeHoldSeconds for its chaser and does not set 'cannot flee' (the other flights run as ever)");
            // the latch holds only while its chaser is read, targets me and is still a fast chaser at my walk now: a Shaman (chase 3) latched while
            // I was slowed (× 0.5) no longer holds once my walk is back; a chaser gone or no longer on me lets it go too
            bool slowedHolds = AICombatFlee.PursuitHolds(st.Pursued(12f), true, true, 3f, P.Walk * 0.5f, P);
            bool backHolds = AICombatFlee.PursuitHolds(st.Pursued(12f), true, true, 3f, P.Walk, P);
            bool skHolds = AICombatFlee.PursuitHolds(st.Pursued(12f), true, true, 5f, P.Walk, P);
            bool goneHolds = AICombatFlee.PursuitHolds(st.Pursued(12f), false, false, 5f, P.Walk, P);
            bool offHolds = AICombatFlee.PursuitHolds(st.Pursued(12f), true, false, 5f, P.Walk, P);
            bool lateHolds = AICombatFlee.PursuitHolds(st.Pursued(26f), true, true, 5f, P.Walk, P);
            Program.Check(slowedHolds && !backHolds && skHolds && !goneHolds && !offHolds && !lateHolds && AICombatFlee.FastChaser(5f, P.Walk, P) && !AICombatFlee.FastChaser(3f, P.Walk, P) && !AICombatFlee.FastChaser(-1f, P.Walk, P),
                "CMY 도주 불가 ④: the latch holds for a chaser still faster than my walk allows — not for chase 3 once my slow walk is over, not for a chaser gone or no longer on me, not past its time");
            st.BeginFight(2, 13f);
            var st2 = new CombatScriptState(13); st2.LatchPursued("④ y", 8, 1, 10f, P); st2.ClearPursued();
            Program.Check(!st.Pursued(13f) && st.PursuedFoe == -1 && st.PursuedWhy == "" && !st2.Pursued(10.1f) && !st2.PursuedLeaveSaid,
                "CMY 도주 불가 ④: a new fight clears the latch (its chaser is reckoned again there); ClearPursued lets it go");
        }

        // the wiring (Unity side: read in the live run)
        string many2 = Src("AICombatScriptSkill.Many.cs"), jumpRead = Src("AIJumpRead.cs"), rules = Src("AICombatRules.cs"), brain = Src("AIBrain.CombatScript.cs"), sense = Src("AICombatSense.cs");
        Program.Check(many2.Contains("foe.CooldownLeft = AICombatMany.GuessJumpNext(") && many2.Contains("_mGuessBlind.Contains(tf.E) && !shot && !jump && now < _mGuessBackUntil") && many2.Contains("_mm.Killed(ge.Index, now)")
            && jumpRead.Contains("em.GetComponentData<AttackCooldownTimerCD>(e).Value") && sense.Contains("k.ChaseGiveUpMax = gm.chaseGiveUpMaxSec.Value")
            && rules.Contains("Pursued = PursuedNow(server, player, sense, st, now, seenOf)") && rules.Contains("Pursued = PursuedNow(server, player, sense, st, now), OnlyOthers") && brain.Contains("bool canFlee = !pursued && ")
            && rules.Contains("if (AICombatFlee.PursuitHolds(true, pf != null,") && rules.Contains("st.ClearPursued();") && brain.Contains("if (!boss && AICombatRules.PursuedNow(server, player, sense, st, now, ix =>") && sense.Contains("                k.ChaseNeverGivesUp = gm.chaseNeverGivesUp == true;"),
            "CMY 페스트·진척·④ wiring: the GuessJump kind's next jump is the melee body's cooldown (no hit-and-run), the jump read has the cooldown timer, a kill seen gone is progress, the rows, the many take and the hook's leave of a fight it does not hold read ④; its latch is checked against its chaser");
    }
}
