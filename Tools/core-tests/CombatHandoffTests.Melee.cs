// CHO — the hook and the observation's wiring for the many body without a bow (근접여러마리 설계 1.1 · 1.4 · 4.1 CHO).
using System;

public static partial class CombatHandoffTests
{
    static void MeleeMany()
    {
        // B1 · R-S2 · R-I3: the observation's judgment (AICombatScript.OneLeftMany) — one enemy of a refused kind left of a many fight
        Program.Check(AICombatScript.OneLeftMany(CombatSafety.UnknownKind, 1, false, true, false) && AICombatScript.OneLeftMany(CombatSafety.Unsupported, 1, false, false, true)
            && !AICombatScript.OneLeftMany(CombatSafety.Unsupported, 1, true, true, true) && !AICombatScript.OneLeftMany(CombatSafety.UnknownKind, 1, false, false, false)
            && !AICombatScript.OneLeftMany(CombatSafety.Ok, 1, false, true, true) && !AICombatScript.OneLeftMany(CombatSafety.ManyThreats, 2, false, true, true),
            "CHO B1 · R-S2 · R-I3: a refused kind left alone of this fight's many category or a remembered many-fight foe is the many body's; a boss, an unknown first meeting, an Ok or a many count are not");
        // R-I1: a boss that targets me joins the many body's fight in charge — the boss's flight in this fight: no take, no hold, no retake count
        {
            var f = new HFake { Safety = CombatSafety.Ok, Mine = 2, Threats = 2, Cat = CombatFightCategory.ManyRanged };
            f.Run(f.In(0f));
            f.Safety = CombatSafety.ManyThreats; f.Mine = 3; f.Threats = 3; f.Cat = CombatFightCategory.Many; f.LeaveNow = true; f.LeaveBoss = true; f.LeaveAnswer = CombatHandAnswer.Flee;
            int starts = f.St.Starts, retakes = f.St.Retakes;
            var o = f.Run(f.In(1f, true, true));
            var st = f.St;
            Program.Check(o.Observed && o.Handled && !o.HeldNow && !o.Start && o.LeaveTake && st.FleeOrder && !st.FleeHealth && st.BossFlee && st.BossFlees == 1 && st.LeaveTaken && st.LeaveRule == "boss:leave"
                && !st.SafetyHeld && st.InCharge && st.Starts == starts && st.Retakes == retakes,
                "CHO R-I1: a boss joins the many body's fight — the boss's flight is ordered in that fight (FleeOrder, BossFlee, boss:leave), never the safety hold");
        }
        // I2: a boss that targets me joins a 1:1 in charge — the same boss flight (never the safety hold)
        {
            var f = new HFake { Safety = CombatSafety.Ok, Mine = 1, Threats = 1, Cat = CombatFightCategory.Melee1 };
            f.Run(f.In(0f));
            f.Safety = CombatSafety.ManyThreats; f.Mine = 2; f.Threats = 2; f.Cat = CombatFightCategory.Many; f.LeaveNow = true; f.LeaveBoss = true; f.LeaveAnswer = CombatHandAnswer.Flee;
            var o = f.Run(f.In(1f, true, true));
            Program.Check(o.Handled && !o.HeldNow && f.St.FleeOrder && f.St.BossFlee && !f.St.SafetyHeld && f.St.InCharge, "CHO I2: a boss joins a 1:1 in charge — the boss's flight in that fight");
        }
        // I1: a boss joins in charge and there is no way to run — the flight tried again (FleeRetry), as at a take
        {
            var f = new HFake { Safety = CombatSafety.Ok, Mine = 2, Threats = 2, Cat = CombatFightCategory.ManyRanged };
            f.Run(f.In(0f));
            f.Safety = CombatSafety.ManyThreats; f.Mine = 3; f.Threats = 3; f.Cat = CombatFightCategory.Many; f.LeaveNow = true; f.LeaveBoss = true; f.LeaveAnswer = CombatHandAnswer.FleeRetry;
            var o = f.Run(f.In(1f, true, true));
            Program.Check(o.Handled && !f.St.FleeOrder && f.St.FleeRetry && f.St.FleeRetries == 1 && f.St.BossFlee && !f.St.SafetyHeld, "CHO I1: a boss in charge with no way to run — FleeRetry, not a fight on");
        }
        string brain = Src("AIBrain.CombatScript.cs");
        Program.Check(brain.Contains("AICombatScript.OneLeftMany(safety, run.Mine.Count,") && brain.Contains("if (taking) { run.Held = held;"),
            "CHO wiring: the observation calls OneLeftMany; in charge the leave keeps the held enemy and the weapon");
        Program.Check(Src("AICombatScriptSkill.Many.cs").Contains("AIFightFoes.For(AIAgent.Cur.Id, AIPlayerSpikeMod.WorldId).NoteFoes(foes, now);"),
            "CHO R-I3: the many body's end writes its threats into the many fights' foe memory (AIFightFoes)");
    }
}
