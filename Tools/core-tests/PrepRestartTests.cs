// Changes during preparation may invalidate the observation. Repeated updates must still allow a pick.
using System;
using System.Collections.Generic;
using System.IO;

public static class PrepRestartTests
{
    public static void Run()
    {
        Table();
        Replay();
        Wiring();
    }

    static void Table()
    {
        Program.Check(!AIPrepRestart.Restart(PrepChange.None, false, 0), "D1. no change: kept");
        Program.Check(AIPrepRestart.Restart(PrepChange.Breach, true, 99) && AIPrepRestart.Restart(PrepChange.Breach, false, 99),
            "D1. a new breach invalidates preparation even with the restart budget exhausted");
        bool fightKept = true;
        foreach (var c in new[] { PrepChange.HealthDrop, PrepChange.EmergencyReason, PrepChange.NewEnemy, PrepChange.EnemyGone, PrepChange.ThreatSet })
            fightKept &= !AIPrepRestart.Restart(c, true, 0);
        Program.Check(fightKept, "D1. in a fight, health lost, emergency reason, new enemy, enemy gone, threat set: kept (no restart)");
        Program.Check(AIPrepRestart.Restart(PrepChange.CombatFlip, true, 0) && AIPrepRestart.Restart(PrepChange.CombatFlip, false, AIPrepRestart.MaxRestarts - 1)
            && !AIPrepRestart.Restart(PrepChange.CombatFlip, false, AIPrepRestart.MaxRestarts),
            $"D1. entering or leaving the fight restarts at most {AIPrepRestart.MaxRestarts} times per pick");
        bool peace = true;
        foreach (var c in new[] { PrepChange.HealthDrop, PrepChange.EmergencyReason, PrepChange.NewEnemy, PrepChange.EnemyGone, PrepChange.ThreatSet })
            peace &= AIPrepRestart.Restart(c, false, 0) && !AIPrepRestart.Restart(c, false, AIPrepRestart.MaxRestarts);
        Program.Check(peace, "D1. out of a fight a change restarts as before, up to the budget; then the preparation is kept");

        // the order of the old single condition (AIBrain.Loop preparation check)
        Program.Check(AIPrepRestart.Danger(true, false, true, false, true, true, true, true) == PrepChange.Breach, "D1. Danger: a new breach first");
        Program.Check(AIPrepRestart.Danger(true, true, true, false, true, true, true, true) == PrepChange.CombatFlip, "D1. Danger: a breach the preparation has is no change; then combat flip");
        Program.Check(AIPrepRestart.Danger(false, false, false, false, true, true, true, true) == PrepChange.EmergencyReason,
            "D1. Danger: before the first observation, combat flip and health are not judged (emergency reason is)");
        Program.Check(AIPrepRestart.Danger(false, false, true, true, true, true, true, true) == PrepChange.HealthDrop, "D1. Danger: health lost");
        Program.Check(AIPrepRestart.Danger(false, false, true, true, true, false, true, true) == PrepChange.EmergencyReason
            && AIPrepRestart.Danger(false, false, true, true, true, false, false, true) == PrepChange.None
            && AIPrepRestart.Danger(false, false, true, true, true, false, true, false) == PrepChange.None,
            "D1. Danger: an emergency reason that changed; a non-emergency reason or the same reason is no change");
    }

    static void Replay()
    {
        // A change every 0.3 s must still allow a preparation to finish.
        var ev3 = new List<(float, PrepChange)>();
        for (float t = 0.3f; t < 5f; t += 0.3f) ev3.Add((t, PrepChange.NewEnemy));
        var p = SimulatePeace(ev3, 5f, 0.7f);
        Program.Check(p.Count > 0 && p[0] <= 0.3f * AIPrepRestart.MaxRestarts + 0.75f, $"D1. out of a fight, constant changes: the first preparation finishes at {(p.Count > 0 ? p[0] : -1f):F2} s after {AIPrepRestart.MaxRestarts} restarts");
    }

    static List<float> SimulatePeace(List<(float t, PrepChange c)> events, float until, float prep)
    {
        var finishes = new List<float>(); float start = 0f; int restarts = 0, ei = 0; bool active = true;
        for (float t = 0f; t <= until && finishes.Count == 0; t += 1f / 60f)
        {
            if (!active) { start = t; active = true; }
            while (ei < events.Count && events[ei].t <= t)
                if (AIPrepRestart.Restart(events[ei++].c, false, restarts)) { restarts++; active = false; }
            if (active && t - start >= prep) finishes.Add(t);
        }
        return finishes;
    }

    static void Wiring()
    {
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string loop = Repo.Read(Path.Combine(dir, "AIBrain.Loop.cs"));
        string prep = File.ReadAllText(Path.Combine(dir, "AIBrain.Preparation.cs"));
        string brain = File.ReadAllText(Path.Combine(dir, "AIBrain.cs"));
        foreach (var why in new[] { "new enemy observed", "enemy observation changed", "idle threat set changed", "danger changed while preparing" })
            Program.Check(!loop.Contains($"CancelPreparation(\"{why}\")") && loop.Contains($"\"{why}\", now)"), $"D1. '{why}' goes through PrepChanged (AIPrepRestart), not a direct cancel");
        Program.Check(loop.Contains("var change = DangerChange(preparing, ") && prep.Contains("=> AIPrepRestart.Danger(needBreach, p.Breach, true, p.Combat, inCombat, healthDropped, needEmergency, reasonChanged);") && prep.Contains("AIPrepRestart.Restart(change, job.Combat, S.PrepRestarts)"),   // 재검수 1b N1: through AIBrain.DangerChange (a fight starting is seen before any observe stage)
            "D1. the preparation check classifies the change and asks AIPrepRestart with the preparation's fight state and the budget");
        string steps = File.ReadAllText(Path.Combine(dir, "AIBrain.StepScript.cs"));
        Program.Check(steps.Contains("S.PrepRestarts = 0;") && brain.Contains("public int PrepRestarts;"),
            "D1. recording a script pick resets this member's restart budget");
        Program.Check(prep.Contains("job.Trigger = _needReason; job.Emergency = true;")
            && steps.Contains("S._reqEmergency = prepared.Emergency;") && steps.Contains("|| prepared.KeptChanges != 0;"),
            "D1. a kept change preserves the emergency and asks for another observation");
    }
}
