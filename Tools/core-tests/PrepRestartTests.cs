// D1 (2026-11-09 live analysis, 2026-11-09-선택지정비-실기/analysis.md): a decision preparation dropped by every change of
// danger sent nothing for 3.3-4.6 s in a fight, and the urgent re-ask for a charge anticipation never went out.
// AIPrepRestart decides which change drops a preparation; these checks hold its table, replay a fight in a small model
// (preparation wall time and answer time from the live logs) and check the wiring in AIBrain.Loop / AIBrain.Preparation.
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
        var all = (PrepChange[])Enum.GetValues(typeof(PrepChange));
        bool urgentKept = true;
        foreach (var c in all) urgentKept &= !AIPrepRestart.Restart(c, true, true, 0) && !AIPrepRestart.Restart(c, true, false, 0);
        Program.Check(urgentKept, "D1. an urgent preparation (charge re-ask) is kept through every change");
        Program.Check(!AIPrepRestart.Restart(PrepChange.None, false, false, 0), "D1. no change: kept");
        Program.Check(AIPrepRestart.Restart(PrepChange.Charge, false, true, 99) && AIPrepRestart.Restart(PrepChange.Breach, false, false, 99),
            "D1. a charge anticipation and a breach drop a non-urgent preparation whatever the budget");
        bool fightKept = true;
        foreach (var c in new[] { PrepChange.HealthDrop, PrepChange.EmergencyReason, PrepChange.NewEnemy, PrepChange.EnemyGone, PrepChange.ThreatSet })
            fightKept &= !AIPrepRestart.Restart(c, false, true, 0);
        Program.Check(fightKept, "D1. in a fight, health lost, emergency reason, new enemy, enemy gone, threat set: kept (no restart)");
        Program.Check(AIPrepRestart.Restart(PrepChange.CombatFlip, false, true, 0) && AIPrepRestart.Restart(PrepChange.CombatFlip, false, false, AIPrepRestart.MaxRestarts - 1)
            && !AIPrepRestart.Restart(PrepChange.CombatFlip, false, false, AIPrepRestart.MaxRestarts),
            $"D1. entering or leaving the fight restarts at most {AIPrepRestart.MaxRestarts} times per request");
        bool peace = true;
        foreach (var c in new[] { PrepChange.HealthDrop, PrepChange.EmergencyReason, PrepChange.NewEnemy, PrepChange.EnemyGone, PrepChange.ThreatSet })
            peace &= AIPrepRestart.Restart(c, false, false, 0) && !AIPrepRestart.Restart(c, false, false, AIPrepRestart.MaxRestarts);
        Program.Check(peace, "D1. out of a fight a change restarts as before, up to the budget; then the preparation is kept");

        // the order of the old single condition (AIBrain.Loop preparation check)
        Program.Check(AIPrepRestart.Danger(true, true, false, true, false, true, true, true, true) == PrepChange.Charge, "D1. Danger: a charge first");
        Program.Check(AIPrepRestart.Danger(false, true, false, true, false, true, true, true, true) == PrepChange.Breach, "D1. Danger: then a new breach");
        Program.Check(AIPrepRestart.Danger(false, true, true, true, false, true, true, true, true) == PrepChange.CombatFlip, "D1. Danger: a breach the preparation has is no change; then combat flip");
        Program.Check(AIPrepRestart.Danger(false, false, false, false, false, true, true, true, true) == PrepChange.EmergencyReason,
            "D1. Danger: before the first observation, combat flip and health are not judged (emergency reason is)");
        Program.Check(AIPrepRestart.Danger(false, false, false, true, true, true, true, true, true) == PrepChange.HealthDrop, "D1. Danger: health lost");
        Program.Check(AIPrepRestart.Danger(false, false, false, true, true, true, false, true, true) == PrepChange.EmergencyReason
            && AIPrepRestart.Danger(false, false, false, true, true, true, false, false, true) == PrepChange.None
            && AIPrepRestart.Danger(false, false, false, true, true, true, false, true, false) == PrepChange.None,
            "D1. Danger: an emergency reason that changed; a non-emergency reason or the same reason is no change");
    }

    // A fight replayed in a model of the decision loop: one preparation takes `prep` seconds of wall time, an answer
    // `answer` seconds, and in a fight the next preparation starts as soon as the answer is in (no floor). Returns the
    // SEND times. oldRule = every change drops the preparation (c84feb4f).
    static List<float> Simulate(List<(float t, PrepChange c)> events, float until, float prep, float answer, bool oldRule, float chargeAt = -1f)
    {
        var sends = new List<float>();
        float prepStart = -1f, reqUntil = -1f; bool prepUrgent = false, urgentPending = false; int restarts = 0, ei = 0;
        const float dt = 1f / 60f;
        for (float t = 0f; t <= until; t += dt)
        {
            if (reqUntil >= 0f && t >= reqUntil) reqUntil = -1f;
            bool charge = chargeAt >= 0f && t >= chargeAt && t - dt < chargeAt;
            if (charge) urgentPending = true;
            while (ei < events.Count && events[ei].t <= t)
            {
                var c = events[ei++].c;
                if (prepStart < 0f) continue;
                bool drop = oldRule || AIPrepRestart.Restart(c, prepUrgent, true, restarts);
                if (drop) { prepStart = -1f; if (!oldRule && c != PrepChange.Charge && c != PrepChange.Breach) restarts++; }
            }
            if (charge && prepStart >= 0f && (oldRule || AIPrepRestart.Restart(PrepChange.Charge, prepUrgent, true, restarts))) prepStart = -1f;
            if (prepStart >= 0f && t - prepStart >= prep)
            {
                sends.Add(t); prepStart = -1f; reqUntil = t + answer; restarts = 0;
                if (prepUrgent) urgentPending = false;
            }
            if (prepStart < 0f && reqUntil < 0f) { prepStart = t; prepUrgent = urgentPending; }
        }
        return sends;
    }

    static float MaxGap(List<float> sends, float from, float until)
    {
        float last = from, max = 0f;
        foreach (var s in sends) { max = Math.Max(max, s - last); last = s; }
        return Math.Max(max, until - last);
    }

    static void Replay()
    {
        // 1st run t636.5-640.6 (MushroomEnemy + MushroomBrute, health 54→29, 9 cancellations, 4.1 s without a request):
        // the health watch every 0.5 s while hits land (the emergency reason text changes with each), two new enemies,
        // the threat set once. Preparation 0.7 s wall (#143: 684.9 ms), answer 0.3 s (#142/#143: 0.2-0.3 s).
        var ev = new List<(float, PrepChange)>();
        for (float t = 0.25f; t < 4.1f; t += 0.5f) ev.Add((t, PrepChange.EmergencyReason));
        for (float t = 0.45f; t < 4.1f; t += 0.45f) ev.Add((t, PrepChange.HealthDrop));
        ev.Add((0.5f, PrepChange.NewEnemy)); ev.Add((1.5f, PrepChange.NewEnemy)); ev.Add((2.8f, PrepChange.ThreatSet));
        ev.Sort((a, b) => a.Item1.CompareTo(b.Item1));
        var oldS = Simulate(ev, 4.1f, 0.7f, 0.3f, true);
        var newS = Simulate(ev, 4.1f, 0.7f, 0.3f, false);
        float oldGap = MaxGap(oldS, 0f, 4.1f), newGap = MaxGap(newS, 0f, 4.1f);
        Program.Check(oldS.Count == 0 && oldGap >= 4f, $"D1. replay, old rule: {oldS.Count} requests in 4.1 s (the live run had none)");
        Program.Check(newS.Count >= 3 && newGap <= 1.05f, $"D1. replay, new rule: {newS.Count} requests, longest gap {newGap:F2} s (target about 1 s)");

        // urgent re-ask (1st run t516.9): the anticipation drops the preparation; the urgent one is then kept through a new
        // enemy (t517.2), hits and the threat set and is sent
        var ev2 = new List<(float, PrepChange)> { (0.3f, PrepChange.NewEnemy), (0.7f, PrepChange.HealthDrop), (0.9f, PrepChange.EmergencyReason), (1.0f, PrepChange.ThreatSet) };
        var u = Simulate(ev2, 3f, 0.7f, 0.3f, false, 0.0f);
        var uOld = Simulate(ev2, 3f, 0.7f, 0.3f, true, 0.0f);
        Program.Check(u.Count > 0 && u[0] <= 0.75f, $"D1. urgent re-ask is sent {(u.Count > 0 ? u[0] : -1f):F2} s after the anticipation (old rule: first request at {(uOld.Count > 0 ? uOld[0] : -1f):F2} s)");

        // out of a fight with a change every 0.3 s: bounded by the restart budget, a request still goes out
        var ev3 = new List<(float, PrepChange)>();
        for (float t = 0.3f; t < 5f; t += 0.3f) ev3.Add((t, PrepChange.NewEnemy));
        var p = SimulatePeace(ev3, 5f, 0.7f);
        Program.Check(p.Count > 0 && p[0] <= 0.3f * AIPrepRestart.MaxRestarts + 0.75f, $"D1. out of a fight, constant changes: the first request goes out at {(p.Count > 0 ? p[0] : -1f):F2} s after {AIPrepRestart.MaxRestarts} restarts");
    }

    static List<float> SimulatePeace(List<(float t, PrepChange c)> events, float until, float prep)
    {
        var sends = new List<float>(); float start = 0f; int restarts = 0, ei = 0; bool active = true;
        for (float t = 0f; t <= until && sends.Count == 0; t += 1f / 60f)
        {
            if (!active) { start = t; active = true; }
            while (ei < events.Count && events[ei].t <= t)
                if (AIPrepRestart.Restart(events[ei++].c, false, false, restarts)) { restarts++; active = false; }
            if (active && t - start >= prep) sends.Add(t);
        }
        return sends;
    }

    static void Wiring()
    {
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string loop = Repo.Read(Path.Combine(dir, "AIBrain.Loop.cs"));
        string prep = File.ReadAllText(Path.Combine(dir, "AIBrain.Preparation.cs"));
        string brain = File.ReadAllText(Path.Combine(dir, "AIBrain.cs"));
        foreach (var why in new[] { "new enemy observed", "enemy observation changed", "idle threat set changed", "danger changed while preparing" })
            Program.Check(!loop.Contains($"CancelPreparation(\"{why}\")") && loop.Contains($"\"{why}\", now)"), $"D1. '{why}' goes through PrepChanged (AIPrepRestart), not a direct cancel");
        Program.Check(loop.Contains("var change = DangerChange(preparing, ") && prep.Contains("=> AIPrepRestart.Danger(urgentCharge, needBreach, p.Breach, true, p.Combat, inCombat, healthDropped, needEmergency, reasonChanged);") && prep.Contains("AIPrepRestart.Restart(change, job.Urgent, job.Combat, S.PrepRestarts)"),   // 재검수 1b N1: through AIBrain.DangerChange (a fight starting is seen before any observe stage)
            "D1. the preparation check classifies the change and asks AIPrepRestart with the preparation's urgent/fight state and the budget");
        Program.Check(prep.Contains("Urgent = S._reqUrgentNext && !prefetch;") && loop.Contains("S._reqUrgent = prepared.Urgent;"),
            "D1. a preparation remembers that it is the urgent re-ask; the request takes that from it");
        Program.Check(loop.Contains("S.PrepRestarts = 0;") && brain.Contains("public int PrepRestarts;"), "D1. the restart budget is per request (reset when a request is sent)");
        Program.Check(loop.Contains("trigger = prepared.Trigger;") && loop.Contains("S._reqEmergency = emergency || prepared.Emergency;")
            && loop.Contains("|| prepared.KeptChanges != 0;"),
            "D1. a kept change: the latest emergency reason is the trigger, the request is an emergency, and the next decision follows at once");
    }
}
