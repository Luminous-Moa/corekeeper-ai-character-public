// 결함 4 (2026-11-16, work/2026-11/2026-11-16-base14g-전투결함조사.md 4-6 안 A): the combat mode ends only when a reading of it
// runs inside AIBrain.Tick. While the brain does not run (hold, a test teleport on its way, an arena return, the detonation
// lock, down) the fight stayed open and the next enemy inherited its number and the combat script's 'not taken' of the
// first enemy. The first frame the brain runs again closes the fight whose 3 s quiet the block hid (AICombatMode.CloseAfterBlock);
// a threat then opens a new fight that is classified again.
using System;

public static class CombatBlockTests
{
    static string Src(string name) => Repo.Read(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");

    public static void Run()
    {
        // ---- the rule
        Program.Check(AICombatMode.CloseAfterBlock(true, 2275.4f, 2498.9f), "CBK1. the live case (#13 last threat t=2275.4, hold + tp off t=2498.9): the fight closes");
        Program.Check(AICombatMode.CloseAfterBlock(true, 10f, 13f) && !AICombatMode.CloseAfterBlock(true, 10f, 12.9f),
            "CBK1. the boundary is the mode's own quiet (3 s, as AIBaseGuard.DefenceStep: now - last >= quiet)");
        Program.Check(!AICombatMode.CloseAfterBlock(true, 10f, 11f), "CBK1. a short block (a dodge lock of 1 s right after a threat) keeps the fight, as the unblocked rule would");
        Program.Check(!AICombatMode.CloseAfterBlock(false, -99f, 500f), "CBK1. no fight on: nothing to close");
        Program.Check(AICombatMode.QuietSeconds == 3f && AICombatMode.CloseAfterBlock(true, 0f, 5f, 6f) == false && AICombatMode.CloseAfterBlock(true, 0f, 6f, 6f),
            "CBK1. the quiet can be given (default QuietSeconds)");

        // ---- what blocked it
        Program.Check(AICombatMode.BlockKinds("", "hold") == "hold" && AICombatMode.BlockKinds("hold", "tp") == "hold+tp" && AICombatMode.BlockKinds("hold+tp", "hold") == "hold+tp"
            && AICombatMode.BlockKinds("hold+tp", "tp") == "hold+tp" && AICombatMode.BlockKinds(null, "down") == "down" && AICombatMode.BlockKinds("down", "") == "down" && AICombatMode.BlockKinds("hold", "h") == "hold+h",
            "CBK2. the kinds are joined once each with '+' without parentheses inside the exit reason");
        foreach (var k in new[] { "hold", "tp", "arena-return", "detonate-lock", "down" })
            Program.Check(k.IndexOf('(') < 0 && k.IndexOf(')') < 0 && k.IndexOf('+') < 0, "CBK2. kind '" + k + "' has no parenthesis or '+'");

        // ---- the live sequence in the mode's step: #13 opened on MushroomEnemy, 'not taken' (charge), hold + tp for ~200 s,
        // the first reading after them sees a Caveling
        bool on = false; float last = -99f; int n = 0;
        if (AICombatMode.Step(ref on, ref last, true, false, 2275.4f, false) == CombatModeEvent.Entered) n++;
        var st = new CombatScriptState(1);
        st.BeginFight(n, 2275.4f); st.Release("안 맡음 — MushroomEnemy: 자료의 공격 charge", 2275.4f);
        // old behaviour (no close): the Caveling's reading keeps #13 and the release stays
        bool onOld = on; float lastOld = last;
        Program.Check(AICombatMode.Step(ref onOld, ref lastOld, true, false, 2498.9f, false) == CombatModeEvent.Running,
            "CBK3. without the close the first reading after the block keeps #13 (the defect: the Caveling inherits it)");
        // new: the close at the first frame, before the reading
        if (AICombatMode.CloseAfterBlock(on, last, 2498.9f)) on = false;
        Program.Check(!on, "CBK3. the first frame after the block closes #13");
        if (AICombatMode.Step(ref on, ref last, true, false, 2498.9f, false) == CombatModeEvent.Entered) n++;
        Program.Check(on && n == 2, "CBK3. the Caveling's reading opens a new fight (#14)");
        Program.Check(st.BeginFight(n, 2498.9f) && !st.Released && st.ReleaseWhy == "" && st.ObserveOwed,
            "CBK3. the new number clears the 'not taken' of the first enemy (BeginFight) and owes a heavy observation");

        // ---- through the hook: the released fight is not looked at; the new fight is observed (classified again)
        {
            var P = CombatScriptParams.Default;
            var s2 = new CombatScriptState(2);
            int observed = 0;
            Func<bool, CombatObserved> observe = taking => { observed++; return new CombatObserved { FightOn = true, FightN = 13, Threats = 1, Mine = 1, Safety = CombatSafety.Unsupported, SafetyWhy = "MushroomEnemy: 자료의 공격 charge" }; };
            // fight #13 released as 'not taken' (set directly: whether the valve's no releases or — 2c-p SafetyHeld — holds it is
            // not this test's; a released fight is what the live case had)
            s2.BeginFight(13, 1f); s2.Release("안 맡음 — MushroomEnemy: 자료의 공격 charge", 1f);
            AICombatScript.Hook(In(13, 210f), s2, P, observe, () => true, () => false);
            Program.Check(observed == 0 && s2.Released && s2.FightN == 13, "CBK4. the same fight after the block: released, nothing looked at (the inherited 'not taken')");
            int observed14 = 0;
            Func<bool, CombatObserved> observe14 = taking => { observed14++; return new CombatObserved { FightOn = true, FightN = 14, Threats = 1, Mine = 1, Safety = CombatSafety.Ok }; };
            var o3 = AICombatScript.Hook(In(14, 210.1f), s2, P, observe14, () => true, () => false);
            Program.Check(observed14 == 1 && !s2.Released && s2.FightN == 14, "CBK4. the new fight #14 is observed again (the safety valve and the engage judged for the Caveling)");
            Program.Check(o3.Start || o3.ReleasedNow || o3.Waiting, "CBK4. … and the hook decides it (taken / not taken / waiting), not the old release");
        }

        // ---- wiring (AIBrain.Loop.cs Tick, AIBrain.CombatChoices.cs)
        var loop = Src("AIBrain.Loop.cs");
        int iTick = loop.IndexOf("public static void Tick(World server, Entity player, float now)", StringComparison.Ordinal);
        int iBlocks = loop.IndexOf("if (AITestControl.BlocksBrain(server, player, now)) return;", StringComparison.Ordinal);
        int iLock = loop.IndexOf("if (AIDetonate.Locked) return;", StringComparison.Ordinal);
        int iAfter = loop.IndexOf("if (AICombatChoices.BlockSince >= 0f) AICombatChoices.AfterBlock(server, player, now);", StringComparison.Ordinal);
        int iSd = loop.IndexOf("SelfDefence(server, player, now);", iTick, StringComparison.Ordinal);
        int iObs = loop.IndexOf("AICombatChoices.Observe(", iTick, StringComparison.Ordinal);
        int iScript = loop.IndexOf("CombatScriptTick(server, player, now)", iTick, StringComparison.Ordinal);
        Program.Check(iTick > 0 && iBlocks > iTick && iLock > iBlocks && iAfter > iLock && iSd > iAfter && iObs > iAfter && iScript > iAfter,
            "CBK5. Tick: the two block returns stay as they were; the close runs right after them, before the self-defence step, any mode reading and the combat script hook");
        var tc = Src("AITestControl.cs");
        int iBb = tc.IndexOf("public static bool BlocksBrain(World server, Entity player, float now)", StringComparison.Ordinal);
        int iBbNow = tc.IndexOf("bool b = BlocksBrainNow(server, player, now);", iBb, StringComparison.Ordinal);
        int iBbNote = tc.IndexOf("if (b && a != null) AIBrain.BrainBlocked(a.Hold ? \"hold\" : a.TpPending ? \"tp\" : \"arena-return\", now);", iBb, StringComparison.Ordinal);
        int iBbRet = tc.IndexOf("return b;", iBb, StringComparison.Ordinal);
        Program.Check(iBb > 0 && iBbNow > iBb && iBbNote > iBbNow && iBbRet > iBbNote && tc.Contains("private static bool BlocksBrainNow(World server, Entity player, float now)"),
            "CBK5. BlocksBrain notes every frame it blocks (hold, tp, arena return) and returns the same answer as before (BlocksBrainNow)");
        var det = Src("AIDetonate.cs");
        int iLk = det.IndexOf("internal static void Lock(int run, float now, string kind = \"detonate\", float guard = 0f)", StringComparison.Ordinal);
        int iLkOn = det.IndexOf("s.Locked = true;", iLk, StringComparison.Ordinal);
        int iLkNote = det.IndexOf("AIBrain.BrainBlocked(\"detonate-lock\", now);", iLk, StringComparison.Ordinal);
        Program.Check(iLk > 0 && iLkOn > iLk && iLkNote > iLkOn && iLkNote - iLkOn < 200, "CBK5. the detonation lock notes the block where it is put on (the tick only returns while it holds)");
        int iDown = loop.IndexOf("_wasDown = true;", iTick, StringComparison.Ordinal);
        int iDownNote = loop.IndexOf("BrainBlocked(\"down\", now);", iTick, StringComparison.Ordinal);
        int iDownRet = loop.IndexOf("return;", iDown, StringComparison.Ordinal);
        Program.Check(iDown > iAfter && iDownNote > iDown && iDownNote < iDownRet, "CBK5. the first down frame notes the block (the stand-up closes it, at the top of that frame's tick)");

        var ch = Src("AIBrain.CombatChoices.cs");
        int iFn = ch.IndexOf("internal static void AfterBlock(World server, Entity player, float now)", StringComparison.Ordinal);
        int iHp = ch.IndexOf("GetComponentData<HealthCD>(player).health <= 0) return;", iFn, StringComparison.Ordinal);
        int iClear = ch.IndexOf("s.BlockKinds = \"\"; s.BlockSince = -1f;", iFn, StringComparison.Ordinal);
        int iRule = ch.IndexOf("var close = AICombatMode.AfterBlock(s.On, ref s.Last, AIBrain._sd, ref sdLast, kinds, hurtAt, now, out float last);", iFn, StringComparison.Ordinal);
        int iTrack = ch.IndexOf("AIBrain.CombatTrack(now, false, \"두뇌 멈춤 뒤\");", iFn, StringComparison.Ordinal);
        int iSdEnd = ch.IndexOf("AIBrain.SelfDefenceEnd(server, player, now, \"두뇌 멈춤 뒤\", why, ", iFn, StringComparison.Ordinal);
        int iRelease = ch.IndexOf("AIBrain._inCombat = false;", iFn, StringComparison.Ordinal);
        int iEnd = ch.IndexOf("End(why);", iFn, StringComparison.Ordinal);
        Program.Check(iFn > 0 && iHp > iFn && iClear > iHp && iRule > iClear && iTrack > iRule && iSdEnd > iTrack && iRelease > iSdEnd && iEnd > iRelease,
            "CBK6. CombatAfterBlock: still down waits for the stand-up; then the block is cleared, the quiet rule decides; closing ends the measure's COMBAT #k (낮-7), the episode by its own end (낮-4) or the mode alone");
        string motion = Src("AIBrain.Loop.Motion.cs");
        int iSdFn = motion.IndexOf("internal static void SelfDefenceEnd(World server, Entity player, float now, string sdWhy, string modeWhy, string stopWhy)", StringComparison.Ordinal);
        int iSdBody = motion.IndexOf("_inCombat = false; _sd = false; _sdWhy = sdWhy;", iSdFn, StringComparison.Ordinal);
        int iSdMode = motion.IndexOf("AICombatChoices.End(modeWhy);", iSdFn, StringComparison.Ordinal);
        int iSdStop = motion.IndexOf("AIBody.Stop(server, player, now, stopWhy);", iSdFn, StringComparison.Ordinal);
        Program.Check(iSdFn > 0 && iSdBody > iSdFn && iSdMode > iSdBody && iSdStop > iSdMode
            && motion.Contains("NoteNoneReobserveAfterCombat();")
            && motion.Contains("SelfDefenceEnd(server, player, now, \"위협 없음\", \"자기 방어 끝: 위협 없음\", \"자기 방어 끝: 위협이 보이지 않음(목표 없음)\");"),
            "CBK6. 낮-4: the episode's own end and the end after a block share one body (one re-observation, the mode ends and a no-goal fight action stops softly)");
        Program.Check(ch.Contains("float hurtAt = AIVitals.LastHurtAt, sdLast = AIBrain._sdLastThreat;") && ch.Contains("AIBrain._sdLastThreat = sdLast;") && ch.Contains("if (s.BlockSince < 0f) s.BlockSince = now;"),
            "CBK6. the rule (Core AICombatMode.AfterBlock, CBK7) reads the mode's and the episode's last threat and the body's last hit; the episode's moves back; the block's start is its first frame");
        Program.Check(ch.Contains("string why = $\"두뇌 멈춤 뒤 — {kinds} {blocked:F1}초, 마지막 위협·피격 {now - last:F1}초 전\";"),
            "CBK6. the exit reason names the block and has no parenthesis (COMBAT MODE #N exit (...) stays readable)");
        var world = new CombatGuardScene.World();
        var member = new CombatGuardScene.Entity { Index = 1, Version = 1 };
        foreach (bool groundFix in new[] { false, true })
        {
            CombatGuardScene.AIBrain.Reset(true, true);
            CombatGuardScene.AIBrain._sd = true;
            CombatGuardScene.AIBrain.WakeNoneIssue();
            CombatGuardScene.AIBody.Current = groundFix ? new CombatGuardScene.GroundFixSkill() : new CombatGuardScene.SkillStub();
            CombatGuardScene.AIBrain.SelfDefenceEnd(world, member, 10f, "quiet", "quiet", "stop");
            Program.Check(!CombatGuardScene.AIBrain._sd && !CombatGuardScene.AIBrain._inCombat && !CombatGuardScene.AICombatChoices.On
                && CombatGuardScene.AIBrain.ReobserveCalls == 1 && CombatGuardScene.AIBrain._issuePending
                && CombatGuardScene.AIBody.StopCalls == (groundFix ? 0 : 1)
                && (CombatGuardScene.AIBody.Current.Status == CombatGuardScene.SkillStatus.Running) == groundFix,
                $"CBK6. defence releases ownership, preserves a newer issue and protects a pit fill (groundFix={groundFix})");
        }
        var brain = Src("AIBrain.cs");
        Program.Check(ch.Contains("public string BlockKinds = \"\";") && ch.Contains("public float BlockSince = -1f;")
            && ch.Contains("internal static void ResetBlock() { var s = S; s.BlockKinds = \"\"; s.BlockSince = -1f; }")
            && brain.Contains("AICombatChoices.ResetBlock();")
            && ch.Contains("private sealed class State") && ch.Contains("private static readonly Dictionary<AIAgent, State> _states = new Dictionary<AIAgent, State>();"),
            "CBK6. the block state lives in AICombatChoices per-agent state and only BlockKinds/BlockSince are cleared on Reset");
        RunAfterBlock();
    }

    // ---- 검수 중-A · 낮-6 (2026-11-16): the close after a block as the game runs it (AICombatMode.AfterBlock, the function
    // AIBrain.CombatAfterBlock calls), on mode states stepped as the brain steps them
    public static void RunAfterBlock()
    {
        // a fight #N is on: entered at 100, threat readings until 101.0; a lit wall: the dodge lock 101.2 → 105.2 (4 s); the
        // Caveling follows and hits at 102.5 and 104.7 (AIVitals' last drop)
        bool on = false; float last = -99f; int n = 0;
        if (AICombatMode.Step(ref on, ref last, true, false, 100f, false) == CombatModeEvent.Entered) n++;
        AICombatMode.Step(ref on, ref last, true, false, 101f, false);
        var st = new CombatScriptState(1); st.BeginFight(n, 100f);
        float sd = -99f;
        // the code before the fix read the mode's last threat only: 4.2 s → the fight closed (and #N+1 '맞음' opened next)
        Program.Check(AICombatMode.CloseAfterBlock(true, last, 105.2f), "CBK7. before the fix: the mode's last threat (101.0) alone closes the fight after a 4 s lock (the defect 중-A)");
        float cmLast = last;
        var r = AICombatMode.AfterBlock(on, ref cmLast, false, ref sd, "detonate-lock", 104.7f, 105.2f, out float used);
        Program.Check(r == AICombatMode.BlockClose.Kept && used == 104.7f && cmLast == 104.7f,
            "CBK7. 중-A: a 4 s detonation lock with a hit 0.5 s before it ended keeps the fight; the mode's last threat moves to that hit");
        // the kept fight goes on by the mode's own rule: a quiet reading 0.3 s later runs, the one 3 s after the hit ends it
        bool on2 = on; float l2 = cmLast;
        Program.Check(AICombatMode.Step(ref on2, ref l2, false, false, 105.5f, false) == CombatModeEvent.Running && on2,
            "CBK7. … the next reading (no threat, no hit) keeps it (with the old last threat it would end now)");
        Program.Check(AICombatMode.Step(ref on2, ref l2, false, false, 107.8f, false) == CombatModeEvent.Exited,
            "CBK7. … and 3 s after the last hit with nothing more it ends as usual");
        Program.Check(!st.BeginFight(n, 105.5f) && st.FightN == 1, "CBK7. … the combat script's fight stays #N (no round line, no second engage record)");
        // the same lock with the last hit 3.5 s before its end closes, as the unblocked rule would
        float c2 = 101f;
        Program.Check(AICombatMode.AfterBlock(true, ref c2, false, ref sd, "detonate-lock", 101.7f, 105.2f, out _) == AICombatMode.BlockClose.Closed && c2 == 101f,
            "CBK7. a lock whose last hit is 3 s or more ago closes the fight (nothing moved)");
        // test blocks: their hits are of the scene's setup — the fight closes (결함 4 as it was)
        float c3 = 2275.4f;
        Program.Check(AICombatMode.AfterBlock(true, ref c3, false, ref sd, "hold", 2497.9f, 2498.9f, out _) == AICombatMode.BlockClose.Closed
            && AICombatMode.AfterBlock(true, ref c3, false, ref sd, "hold+tp", 2498.5f, 2498.9f, out _) == AICombatMode.BlockClose.Closed
            && AICombatMode.AfterBlock(true, ref c3, false, ref sd, "detonate-lock+hold", 2498.5f, 2498.9f, out _) == AICombatMode.BlockClose.Closed
            && AICombatMode.AfterBlock(true, ref c3, false, ref sd, "arena-return", 2498.5f, 2498.9f, out _) == AICombatMode.BlockClose.Closed
            && AICombatMode.AfterBlock(true, ref c3, false, ref sd, "down", 2498.5f, 2498.9f, out _) == AICombatMode.BlockClose.Closed,
            "CBK7. hold 200 s (hit 1 s before its end), hold+tp, a lock mixed with hold, an arena return, a down: the hits are not looked at — closed");
        Program.Check(AICombatMode.BlockSeesHits("detonate-lock") && AICombatMode.BlockSeesHits("detonate-lock+down") && !AICombatMode.BlockSeesHits("detonate-lock+tp")
            && !AICombatMode.BlockSeesHits("hold") && !AICombatMode.BlockSeesHits("down") && !AICombatMode.BlockSeesHits("") && !AICombatMode.BlockSeesHits(null),
            "CBK7. only the detonation lock (with no test block in it) sees the body's hits");
        // the no-goal self-defence episode alone: kept the same way, its last threat moves (DefenceStep keeps it after)
        float cm4 = -99f, sd4 = 101f;
        Program.Check(AICombatMode.AfterBlock(false, ref cm4, true, ref sd4, "detonate-lock", 104.7f, 105.2f, out _) == AICombatMode.BlockClose.Kept && sd4 == 104.7f && cm4 == -99f,
            "CBK7. the self-defence episode alone is kept by the hit too; its last threat moves, the mode's (off) does not");
        bool sdOn = true; float sdL = sd4;
        Program.Check(AIBaseGuard.DefenceStep(ref sdOn, ref sdL, false, false, 105.5f, 3f) != AIBaseGuard.DefenceEvent.Ended && sdOn,
            "CBK7. … the episode's next step does not end it at once");
        float cm5 = 5f, sd5 = 5f;
        Program.Check(AICombatMode.AfterBlock(false, ref cm5, false, ref sd5, "detonate-lock", 104.7f, 105.2f, out _) == AICombatMode.BlockClose.None,
            "CBK7. nothing on: nothing to keep or close");

        // 결함 4 through the same function: #13 (released 'not taken'), hold + tp 223 s → closed; the Caveling opens #14 and
        // the script judges it again
        bool on6 = false; float l6 = -99f; int n6 = 12;
        if (AICombatMode.Step(ref on6, ref l6, true, false, 2275.4f, false) == CombatModeEvent.Entered) n6++;
        var st6 = new CombatScriptState(1); st6.BeginFight(n6, 2275.4f); st6.Release("안 맡음 — MushroomEnemy: 자료의 공격 charge", 2275.4f);
        float sd6 = -99f;
        if (AICombatMode.AfterBlock(on6, ref l6, false, ref sd6, "hold+tp", 2470f, 2498.9f, out _) == AICombatMode.BlockClose.Closed) on6 = false;
        Program.Check(!on6, "CBK7. 결함 4: after hold + tp the first frame closes #13 (CombatModeEnd)");
        if (AICombatMode.Step(ref on6, ref l6, true, false, 2498.9f, false) == CombatModeEvent.Entered) n6++;
        Program.Check(on6 && n6 == 14 && st6.BeginFight(n6, 2498.9f) && !st6.Released && st6.ObserveOwed,
            "CBK7. 결함 4: … the Caveling's reading enters #14 and the script's state starts again (not released, observation owed)");
    }

    static CombatHookIn In(int fightN, float now) => new CombatHookIn { Supported = true, FightOn = true, FightN = fightN, Candidate = true, Now = now };
}
