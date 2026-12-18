// CMY — the many body without a ranged weapon (⑥m) and the guessed melee kind (근접여러마리 설계 1.2 · 1.3 · 4.1 CMY/CSM).
using System;
using System.Collections.Generic;

public static partial class CombatManyTests
{
    static ManyThreat GuessT(int id, float x, float y, bool quiet = true)
    {
        var t = Melee(id, x, y, 0f, 0f); t.Kind = ManyKind.Guess; t.Name = "g" + id; t.MeleeQuiet = quiet; return t;
    }

    static void MeleeMany()
    {
        var open = Ground(0f, 0f, (x, y) => false);
        // 1.3 표적 순서: a guessed kind is a target too, after a read one when equal
        {
            var m = new ManyMemory();
            int k = AICombatMany.PickTarget(new List<ManyThreat> { GuessT(1, 1.0f, 0f), Melee(2, 1.0f, 0f, 0f, 0f) }, m, 0f, true, P);
            var m2 = new ManyMemory();
            int k2 = AICombatMany.PickTarget(new List<ManyThreat> { GuessT(1, 1.0f, 0f), new ManyThreat { Id = 3, Kind = ManyKind.Unknown, X = 0.5f, Dist = 0.5f } }, m2, 0f, true, P);
            Program.Check(k == 1 && k2 == 0, $"CMY 1.3: a guessed kind is picked as a target (an Unknown never), a read kind first when equal: {k}/{k2}");
        }
        // 1.3 :574 — a guessed kind in its wind-up (its gate read: MeleeQuiet false) holds the new swing like any other threat
        {
            var tq = new List<ManyThreat> { Melee(1, 1.0f, 0f, 0f, 0f), GuessT(2, 1.0f, 0.3f, quiet: false) };
            var mr = new ManyMemory(); bool early = false;
            for (float now = 0f; now < P.ManyMeleeRelaxSeconds - 0.1f; now += 0.05f)
                early |= AICombatMany.Frame(new ManyFrameIn { Now = now, MeX = 0f, MeY = 0f, WalkEff = 5.7f, T = tq, G = open, InMelee = true, HasMelee = true, ArmOk = false, SinceSwap = 9f }, mr, P).MeleeStrikeOk;
            Program.Check(!early, "CMY 1.3 (:574): a guessed kind not quiet holds the swing (it is counted among the others)");
        }
        // ⑥m model scenes (CSM, 설계 4.1): two slimes / three / a caveling + two slimes / two + a guessed kind — the melee frame strikes a
        // target and never asks for a shot (no ranged weapon: ArmOk false, CanShoot false)
        foreach (var (name, t) in new (string, List<ManyThreat>)[]
        {
            ("slime2", new List<ManyThreat> { Melee(1, 1.2f, 0f, 0f, 0f), Melee(2, -1.6f, 0.4f, 0f, 0f) }),
            ("slime3", new List<ManyThreat> { Melee(1, 1.2f, 0f, 0f, 0f), Melee(2, -1.6f, 0.4f, 0f, 0f), Melee(3, 0f, 2.4f, 0f, 0f) }),
            ("cav+slime2", new List<ManyThreat> { Melee(1, 1.1f, 0f, 0f, 0f, 4.8f, 1.5f), Melee(2, -2.0f, 0f, 0f, 0f), Melee(3, 0f, -2.2f, 0f, 0f) }),
            ("slime2+guess", new List<ManyThreat> { Melee(1, 2.6f, 0f, 0f, 0f), Melee(2, -2.6f, 0.4f, 0f, 0f), GuessT(3, 0.9f, 0.9f) }),
        })
        {
            var mm = new ManyMemory(); bool strike = false, shot = false; int tg = -1;
            for (float now = 0f; now < 2f; now += 0.05f)
            {
                var o = AICombatMany.Frame(new ManyFrameIn { Now = now, MeX = 0f, MeY = 0f, WalkEff = 5.7f, T = t, G = open, InMelee = true, HasMelee = true, ArmOk = false, CanShoot = false, SinceSwap = 9f }, mm, P);
                strike |= o.MeleeStrikeOk; shot |= o.Shoot; if (o.MeleeStrikeOk) tg = o.TargetId;
            }
            Program.Check(strike && !shot && tg >= 0, $"CMY ⑥m model {name}: the melee frame strikes (target e{tg}), no shot without a ranged weapon");
        }
        // 1.1-3 · 1.2: no weapon and no way to run — the hold with NoStrike walks away from a near threat, never strikes
        {
            var t = new List<ManyThreat> { Melee(1, 1.0f, 0f, 0f, 0f), Melee(2, 0.6f, 0.9f, 0f, 0f) };
            var o = AICombatMany.Frame(new ManyFrameIn { Now = 0f, MeX = 0f, MeY = 0f, WalkEff = 5.7f, T = t, G = open, InMelee = false, NoStrike = true, HasMelee = false, ArmOk = false, CanShoot = false, SinceSwap = 9f }, new ManyMemory(), P);
            Program.Check(!o.MeleeStrikeOk && !o.Shoot && o.MoveX < 0f, $"CMY 1.2 no-weapon hold: no strike, walks away from the near threats (move {o.MoveX:F2},{o.MoveY:F2})");
        }
        // No-progress door in the many body routes through shared HandleStuck without releasing to the decider.
        string manySrc = System.Text.RegularExpressions.Regex.Replace(Repo.Read(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AICombatScriptSkill.Many.cs")), @"//[^\n]*", "");
        Program.Check(manySrc.Contains("return HandleStuck(server, player, sense, target, sw, now, oneSided);") && !manySrc.Contains("_st.Release("),
            "CMY stuck handling: ManyFight routes no-progress through shared HandleStuck without releasing to the decider");
        // I1: no way to run in the many body — Hold (the body has a frame for it)
        Program.Check(AICombatHandoff.CannotFleeAnswer(CombatFightCategory.ManyRanged, false) == CombatHandAnswer.Hold, "CMY I1: the many body with no way to run and no melee weapon holds (one answer, CannotFleeAnswer)");
    }
}
