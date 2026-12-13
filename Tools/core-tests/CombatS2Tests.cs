// Combat stage 2. Charge simulation, run identity and held action transitions.
using System;
using System.Collections.Generic;

public static class CombatS2Tests
{
    static bool Near(float a, float b, float tol) => Math.Abs(a - b) <= tol;

    public static void Run()
    {
        Charge();
        RunGate();
        MoveKind();
        Review();
    }

    // 5-검수반영·회귀 (4-독립검수.md F1, F2, F4, the small items and HEAD decisions 1-2)
    static void Review()
    {
        Func<V2, bool> open = p => false;
        var me = new V2(0f, 0f);
        // F2: on the line, a blocker 2 tiles in front of the brute (x = 2) -> it stops before me: "short", not "out of the line"
        Func<V2, bool> block2 = p => Math.Round(p.x) == 2 && Math.Abs(p.y) < 0.6;
        var sh = AIChargeMath.Predict(Ant(0f), me, me, 0f, block2);
        var obj = new AIChargeMath.StopWhat(AIChargeMath.StopKind.Object, "GiantMushroom");
        string shCode = AIChargeMath.Code(sh, obj);
        Program.Check(!sh.hitsMe && sh.stops && sh.shortOfMe && sh.passGap < AIChargeMath.HitReach && Near(sh.elseTHit, 1.14f, 0.05f),
            $"F2. on the line, blocker in front: short of me (gap {sh.passGap:F2}, run {sh.runTiles:F1}), if it does not stop: hit at {sh.elseTHit:F2}s");
        Program.Check(shCode.StartsWith("short0.0/obj") && shCode.Contains(">hit@1.1"), $"F2. code: {shCode}");
        // a wall instead: the same, the wall is not called unmeasured
        var wallW = new AIChargeMath.StopWhat(AIChargeMath.StopKind.Wall);
        Program.Check(AIChargeMath.Code(sh, wallW).StartsWith("short0.0/wall"), "F2. a wall stop is distinguished from an object");
        var two = AIChargeMath.Predict(Ant(0f), me, new V2(0f, 2f), 0.4f, p => Math.Round(p.x) <= -3);
        Program.Check(!two.shortOfMe && AIChargeMath.Code(two).StartsWith("miss") && AIChargeMath.Code(two).Contains("/wall")
            && AIChargeMath.Code(two, obj).Contains("/obj"), $"F2. off the line: still 'miss' ({AIChargeMath.Code(two)} / {AIChargeMath.Code(two, obj)})");
        // behind the brute on its line extension: not "short of me"
        var behind = AIChargeMath.Predict(new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0.1f, pos = new V2(4f, 0f), dir = new V2(1f, 0f) }, me, me, 0f, open);
        Program.Check(!behind.hitsMe && !behind.shortOfMe, $"F2. behind a charge going away: not short of me (gap {behind.passGap:F2})");
        // ② R2 #1 reconstructed: brute (-25.88,36.10) anticipating at Claude at (-29.21,36.80), who steps left 1 to (-29.01,37.78)
        // after 0.40 s; the prediction counted tile (-27,36) as blocked (two object tiles in view). Old text: "벗어남(0.7칸)"
        // + "0.1칸 가서 부딪혀". Now: short of me, with the hit if that stop does not happen.
        var r2 = new ChargeView { phase = ChargePhase.Anticipation, phaseElapsed = 0.0f, pos = new V2(-25.88f, 36.10f), dir = new V2(-0.98f, 0.21f), aimAtMe = true, targetKnown = true };
        Func<V2, bool> t2736 = p => Math.Round(p.x) == -27 && Math.Round(p.y) == 36;
        var rr = AIChargeMath.Predict(r2, new V2(-29.21f, 36.80f), new V2(-29.01f, 37.78f), 0.40f, t2736);
        Program.Check(rr.stops && rr.runTiles < 0.5f && rr.shortOfMe && rr.elseTHit > 0f && AIChargeMath.Code(rr, obj).StartsWith("short"),
            $"F2. ② R2 #1 (blocked tile (-27,36)): {AIChargeMath.Code(rr, obj)} — was miss0.7/wall0.1; it ran 4.7 tiles and hit");

        // F2 cause (R3 live run, TEST-ONLY line: a YellowFirefly tile in front of the brute, run 0.62): the charge prediction
        // leaves out tiles held only by critters. critterpass (2026-11-26): walking keeps only critters whose body collides with the
        // player's (AIObjects.CritterOpen, core-tests CP); the charge prediction still leaves out every critter-only tile
        string expl = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIObjects.cs"));
        Program.Check(expl.Contains("em.HasComponent<CritterCD>(e)") && expl.Contains("bool critterOpen = critter && CritterOpen(em, player, e, od.objectID);")
            && expl.Contains("CritterOnly("),
            "F2. walking check keeps a critter's tile only when its body collides with the player's (critterpass)");

        // F1: chargers are read only near a character whose AI is on
        Program.Check(!AIChargeMath.Watched(new V2(0f, 0f), new List<V2>()) && AIChargeMath.Watched(new V2(0f, 0f), new List<V2> { new V2(30f, 0f), new V2(20f, 10f) })
            && !AIChargeMath.Watched(new V2(0f, 0f), new List<V2> { new V2(25f, 0f) }), $"F1. watched: none without an AI; within {AIChargeMath.WatchTiles:F0} tiles of an AI; not beyond");
        string scripts = System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string mod = System.IO.File.ReadAllText(System.IO.Path.Combine(scripts, "AIPlayerSpikeMod.cs"))
            + System.IO.File.ReadAllText(System.IO.Path.Combine(scripts, "AIPlayerSpikePatches.cs"));
        string watch = System.IO.File.ReadAllText(System.IO.Path.Combine(scripts, "AIChargeWatch.cs"));
        string loop = Repo.Read(System.IO.Path.Combine(scripts, "AIBrain.Loop.cs"));
        Program.Check(!mod.Contains("AIChargeWatch.Frame"), "F1. the mod loop no longer reads chargers every frame (only the decision loop of an AI that is on)");
        Program.Check(Count(watch, "AIPlayerSpikeMod.Log(") == 1 && watch.Contains("private static void MLog(string s) { if (AITestSwitches.Test) AIPlayerSpikeMod.Log(s); }"),
            "F1. every CHARGE / BRUTE-HP line goes through MLog (test switch testcmds.on)");
        Program.Check(loop.Contains("try { AIChargeWatch.Frame(server); }") && loop.IndexOf("AIChargeWatch.Frame(server)") > loop.IndexOf("AITestSwitches.Refresh(now)"), "F1. the decision loop reads them after the test switches are refreshed");
        Program.Check(watch.Contains("if (_world != server)") && mod.Contains("AIChargeWatch.Reset("), "small: the watch forgets its chargers and events when the world changes / unloads");

        // ChargeTrigger removed in combat-script ownership; AIChargeWatch.Frame remains active for the charge body
        Program.Check(!loop.Contains("private static void ChargeTrigger(") && !loop.Contains("ChargeTrigger(server, player, now);"),
            "HEAD 1. ChargeTrigger removed from AIBrain.Loop.cs (charge body handles brutes directly)");
        Program.Check(AIRunGate.HeldSurvives(AnswerOutcome.StaleContinue) && !AIRunGate.HeldSurvives(AnswerOutcome.ApplyNow) && !AIRunGate.HeldSurvives(AnswerOutcome.Hold),
            "HEAD 1. a new selection settles it: applied / held replaces it, a stale one leaves it");

        string motion = Repo.Read(System.IO.Path.Combine(scripts, "AIBrain.Loop.Motion.cs"));
        Program.Check(AIRunGate.HeldApplyNow(true, false, 0.2f, 2f) == null
            && AIRunGate.HeldApplyNow(true, true, 0.1f, 2f) == "boundary"
            && AIRunGate.HeldApplyNow(false, false, 0.1f, 2f) == "idle"
            && AIRunGate.HeldApplyNow(true, false, 2f, 2f) == null
            && AIRunGate.HeldApplyNow(true, false, 2.1f, 2f) == "timeout"
            && motion.Contains("AIRunGate.HeldApplyNow(cur != null, AIMotion.AtBoundary, now - _heldAt, MaxHoldSeconds)"),
            "R1. held actions wait for an idle body, a movement boundary or the hold limit");
        // F4: switch classes and the movement-switch counts
        Program.Check(AIRunGate.SwitchClass("short", false) == "short" && AIRunGate.SwitchClass("boundary", true) == "boundary" && AIRunGate.SwitchClass("timeout", false) == "mid"
            && AIRunGate.SwitchClass("emergency", false) == "emergency" && AIRunGate.SwitchClass("boundary", false) == "mid", "F4. short switches are their own class; boundary / timeout / emergency as before");
        Program.Check(!AIRunGate.SimilarMove(true, "away", "short") && AIRunGate.ShortMove(true, "away", "short")
            && AIRunGate.SimilarMove(true, "away", "boundary") && AIRunGate.SimilarMove(true, "retreat", "emergency")
            && !AIRunGate.ShortMove(false, "away", "short"), "F4. classify transitions between movement skills");
        Program.Check(motion.Contains("shortKind && !AIMotion.AtBoundary ? \"short\" : S._reqEmergency ? \"emergency\""), "F4. a short action at once is 'short' also in an emergency");

        // small: a kill only when the health is read at or below 0
        Program.Check(AIRunGate.KilledSeen(true, true, 0) && AIRunGate.KilledSeen(true, true, -5) && !AIRunGate.KilledSeen(true, false, -1) && !AIRunGate.KilledSeen(false, false, -1) && !AIRunGate.KilledSeen(true, true, 3),
            "small: kill = health read and <= 0 (no health component, being destroyed: not a kill)");
        string ss = System.IO.File.ReadAllText(System.IO.Path.Combine(scripts, "AICombat.cs"));
        Program.Check(ss.Contains("AIRunGate.KilledSeen(true, hasHp, hp)") && !ss.Contains("(destroyed && hp <= 0)"), "small: AITargetEnd uses that rule");
    }

    static int Count(string s, string sub) { int n = 0, i = 0; while ((i = s.IndexOf(sub, i, StringComparison.Ordinal)) >= 0) { n++; i += sub.Length; } return n; }

    // brute at (4,0) east of me at (0,0), anticipation just started, aimed at me
    static ChargeView Ant(float elapsed) => new ChargeView { phase = ChargePhase.Anticipation, phaseElapsed = elapsed, pos = new V2(4f, 0f), dir = new V2(-1f, 0f), aimAtMe = true, targetKnown = true };

    static void Charge()
    {
        var me = new V2(0f, 0f);
        Func<V2, bool> open = p => false;
        Func<V2, bool> wallWest = p => Math.Round(p.x) <= -3;   // a wall from x = -3 westward
        // staying: the charge leaves at 0.5 s and reaches my body (1.05) after 2.95 tiles: 0.5 + 0.3 + (2.95 - 0.9) / 6
        var stay = AIChargeMath.Predict(Ant(0f), me, me, 0f, open);
        Program.Check(stay.valid && stay.hitsMe && Near(stay.tHit, 0.5f + 0.3f + (2.95f - 0.9f) / 6f, 0.04f), $"staying in the anticipation: hit at {stay.tHit:F2}s (expected ~1.14)");
        // one tile sideways starting 0.4 s from now: the aim follows until 0.45 s, so the line ends ~0.7 from me: hit
        var one = AIChargeMath.Predict(Ant(0f), me, new V2(0f, 1f), 0.4f, open);
        Program.Check(one.hitsMe, $"1 tile sideways after a 0.4 s delay: the aim follows to 0.45 s and the move is too short (hit={one.hitsMe}, gap {one.passGap:F2})");
        // two tiles sideways: out of the line when it passes
        var two = AIChargeMath.Predict(Ant(0f), me, new V2(0f, 2f), 0.4f, open);
        Program.Check(!two.hitsMe && two.passGap > AIChargeMath.HitReach, $"2 tiles sideways after a 0.4 s delay: out of the line (gap {two.passGap:F2})");
        // the same with a wall west: the charge runs on and stops at the wall (vulnerable), not at me
        var wall = AIChargeMath.Predict(Ant(0f), me, new V2(0f, 2f), 0.4f, wallWest);
        Program.Check(!wall.hitsMe && wall.stops && !wall.stopsAtMe && wall.runTiles > 5.5f && wall.runTiles < 7f, $"2 tiles sideways, wall 3 tiles behind me: the charge stops at the wall after {wall.runTiles:F1} tiles");
        Program.Check(AIChargeMath.Code(wall).StartsWith("miss") && AIChargeMath.Code(wall).Contains("/wall") && AIChargeMath.Code(stay).StartsWith("hit@"), $"codes: {AIChargeMath.Code(wall)} / {AIChargeMath.Code(stay)}");
        // anticipation past the lock (0.47 s): the aim no longer follows; moving 1 tile sideways at once escapes
        var late = AIChargeMath.Predict(Ant(0.47f), me, new V2(0f, 1.5f), 0.0f, open);
        Program.Check(!late.hitsMe, $"after the aim lock a 1.5-tile side move with no delay is out of the line (gap {late.passGap:F2})");
        // HEAD review item 12: the trajectory's closest approach decides, not the end point — a completed 1.1-tile side move
        // (just over the 1.05 reach) is not counted as a hit; a 1.0-tile one is
        var p11 = AIChargeMath.Predict(Ant(0.47f), me, new V2(0f, 1.1f), 0f, open);
        var p10 = AIChargeMath.Predict(Ant(0.47f), me, new V2(0f, 1.0f), 0f, open);
        Program.Check(!p11.hitsMe && p10.hitsMe, $"boundary: a finished 1.1-tile move escapes (gap {p11.passGap:F2}), a 1.0-tile one does not");
        // a move that is still under way when the charge arrives: hit before arriving (slow start, delay 0.6 s, 3 tiles)
        var mid = AIChargeMath.Predict(new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0.3f, pos = new V2(2.5f, 0f), dir = new V2(-1f, 0f) }, me, new V2(0f, 3f), 0.6f, open);
        Program.Check(mid.hitsMe && mid.tHit < 0.6f, $"a move that starts too late is hit before it gets away (at {mid.tHit:F2}s)");
        // already charging, I am 2 tiles off its line: not hit
        var ch = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0.2f, pos = new V2(4f, 0f), dir = new V2(-1f, 0f), aimAtMe = true };
        var off = AIChargeMath.Predict(ch, new V2(0f, 2f), new V2(0f, 2f), 0f, open);
        Program.Check(!off.hitsMe && Near(off.passGap, 2f, 0.3f), $"charging past me 2 tiles off the line: not hit (gap {off.passGap:F2})");
        // not under way: no prediction
        Program.Check(!AIChargeMath.Predict(new ChargeView { phase = ChargePhase.Ready, pos = new V2(4f, 0f) }, me, me, 0f, open).valid, "ready phase: no charge prediction");
    }

    // A tiny model of the body for the five conditions: the running run (number, key) or none.
    sealed class Body { public int seq; public int run; public string key = ""; public bool running; public int Start(string k) { run = ++seq; key = k; running = true; return run; } public void End() { running = false; } }

    static AnswerOutcome Answer(Body b, string kind, string key, int answerRun, bool atBoundary = true, bool emergency = false)
        => AIRunGate.Decide(kind, key, answerRun, b.running, b.run, b.key, atBoundary, emergency);

    static void RunGate()
    {
        // A late continue targets only the original run.
        var b = new Body();
        int r5 = b.Start("eat:HeartBerry");                 // the continue option records r5
        b.End();                                   // the skill ends before application
        Program.Check(Answer(b, "continue", "eat:HeartBerry", r5) == AnswerOutcome.StaleContinue && AIRunGate.ContinueStale(r5, b.running, b.run, "eat:HeartBerry", b.key) != null,
            $"1. late continue after the action ended: stale ({AIRunGate.ContinueStale(r5, b.running, b.run, "eat:HeartBerry", b.key)})");
        // 2. a new run with the same target and key started since: the old continue neither continues it nor (being stale,
        //    discarded before any apply) cancels a waiting switch
        int r6 = b.Start("eat:HeartBerry");
        string why2 = AIRunGate.ContinueStale(r5, b.running, b.run, "eat:HeartBerry", b.key);
        Program.Check(Answer(b, "continue", "eat:HeartBerry", r5) == AnswerOutcome.StaleContinue && why2 != null && why2.Contains("같은 키의 새 실행"), $"2. continue of run #{r5} while run #{r6} of the same key runs: stale ({why2})");
        Program.Check(Answer(b, "continue", "eat:HeartBerry", r6) == AnswerOutcome.Continue, "2b. continue of the running run itself: continue");
        // A previous pick cannot continue a replacement run.
        b = new Body();
        int r3 = b.Start("follow:7");
        Program.Check(Answer(b, "away", "away:near", 0, atBoundary: false) == AnswerOutcome.Hold, "3a. a long action switch in mid-motion waits for the boundary (as before)");
        int r4 = b.Start("away:near");            // the held switch applied at the boundary
        Program.Check(Answer(b, "continue", "follow:7", r3) == AnswerOutcome.StaleContinue, "3b. the old continue (follow run) after the held switch: stale");
        Program.Check(Answer(b, "stop_action", "stop_action", 0, atBoundary: false) == AnswerOutcome.ApplyNow, "3c. a stop action: applied at once (no boundary wait, no 2 s forced apply)");
        Program.Check(Answer(b, "away", "away:near", 0, atBoundary: false) == AnswerOutcome.Continue && b.run == r4, "3d. choosing what runs now: continue, no restart");
        foreach (var k in new[] { "stop_action", "finish_goal", "follow", "away", "retreat", "eat", "wait" })
        {
            var o1 = Answer(new Body(), k, k + ":1", 0); var o2 = Answer(b, k, k + ":1", 0, atBoundary: false); var o3 = Answer(b, k, k + ":1", 0, atBoundary: false, emergency: true);
            Program.Check(o1 == AnswerOutcome.ApplyNow && (AIRunGate.IsShort(k) ? o2 == AnswerOutcome.ApplyNow : o2 == AnswerOutcome.Hold) && o3 == AnswerOutcome.ApplyNow,
                $"4. {k}: idle -> apply, mid-motion -> {(AIRunGate.IsShort(k) ? "apply at once" : "hold")}, emergency -> apply (got {o1}/{o2}/{o3})");
        }
        // 5. a duplicate answer (applied twice) starts nothing twice: the second sees its own key running
        b = new Body();
        Program.Check(Answer(b, "retreat", "retreat:2,0", 0) == AnswerOutcome.ApplyNow, "5a. first copy of an answer: apply");
        b.Start("retreat:2,0");
        Program.Check(Answer(b, "retreat", "retreat:2,0", 0) == AnswerOutcome.Continue, "5b. second copy of the same answer: continue (no second start)");
        Program.Check(AIRunGate.ContinueStale(0, false, 0, "x", "") == "계속할 기술이 이미 끝남", "5c. a continue with no run number (older build) keeps the old sentence");

        // item 4: one owner of the waiting switch — only a stale answer leaves it
        foreach (AnswerOutcome o in Enum.GetValues(typeof(AnswerOutcome)))
            Program.Check(AIRunGate.HeldSurvives(o) == (o == AnswerOutcome.StaleContinue), $"4b. waiting switch after a {o} answer: {(AIRunGate.HeldSurvives(o) ? "kept" : "replaced/dropped")}");
    }

    static void MoveKind()
    {
        foreach (var k in new[] { "away", "retreat", "explore", "dig", "follow" }) Program.Check(AIRunGate.IsMoveKind(k), $"move kind: {k}");
        foreach (var k in new[] { "mine", "pickup", "eat", "wait", "continue", "craft", "break" }) Program.Check(!AIRunGate.IsMoveKind(k), $"not a move kind: {k}");
    }
}
