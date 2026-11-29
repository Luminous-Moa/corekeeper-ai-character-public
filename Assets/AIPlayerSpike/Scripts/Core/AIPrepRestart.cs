// AIPrepRestart — when a change seen while a decision is being prepared drops that preparation (D1, 2026-11-09 live
// analysis 2026-11-09-선택지정비-실기/analysis.md). Unity-free (Tools/core-tests PrepRestartTests).
// A preparation takes 0.3-0.8 s of wall time (10-150 frames). Before, every change of danger dropped it and the next tick
// started over: in a fight with several enemies the health, the emergency reason text ("체력 감소(75→40)" changes with
// every hit), the threat set and new enemies changed faster than one preparation, and no request went out for 3.3-4.6 s
// (five windows in two runs, health 75→14, 54→29, 74→20, 102→44 → down, 59→6). An urgent re-ask for a charge anticipation
// was dropped the same way and never sent.
// Rule:
// - An urgent preparation (the re-ask for a charge anticipation aimed at me) is never dropped by these changes.
// - A new charge anticipation drops any other preparation (the urgent re-ask starts in the same tick), and a newly broken
//   base edge drops it as before (the repair options are built only with the breach meaning).
// - In a fight (the preparation was started in combat) the changes of the same fight — health lost, the emergency reason,
//   a new enemy, an enemy gone, the threat set — keep the preparation: the request goes out with the latest reason as its
//   trigger (and the emergency meaning), and the next decision is asked at once after its answer (combat has no floor).
//   The observation is then at most one preparation old (the input states its time and age) instead of none being sent.
// - Entering or leaving the fight, and every change outside a fight, restart it at most MaxRestarts times between two
//   requests; after that the preparation is kept and the next request follows it.
public enum PrepChange { None, Charge, Breach, CombatFlip, HealthDrop, EmergencyReason, NewEnemy, EnemyGone, ThreatSet }

public static class AIPrepRestart
{
    public const int MaxRestarts = 2;   // per request: restarts that are not a charge or a breach

    public static bool Restart(PrepChange change, bool urgentPrep, bool fightPrep, int restartsSinceSend)
    {
        if (change == PrepChange.None || urgentPrep) return false;
        if (change == PrepChange.Charge || change == PrepChange.Breach) return true;
        if (fightPrep && change != PrepChange.CombatFlip) return false;
        return restartsSinceSend < MaxRestarts;
    }

    // Which change the preparation check sees first (the order of the old single condition, most urgent first).
    public static PrepChange Danger(bool urgentCharge, bool breachPending, bool prepBreach, bool observed, bool prepCombat, bool inCombat,
        bool healthDropped, bool emergencyPending, bool reasonChanged)
    {
        if (urgentCharge) return PrepChange.Charge;
        if (breachPending && !prepBreach) return PrepChange.Breach;
        if (observed && prepCombat != inCombat) return PrepChange.CombatFlip;
        if (observed && healthDropped) return PrepChange.HealthDrop;
        if (emergencyPending && reasonChanged) return PrepChange.EmergencyReason;
        return PrepChange.None;
    }
}
