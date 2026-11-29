// CCH: 전투 사건 등록 2026-11-14 (전투 impl-2a2 6절) — the ① rules' time away while the combat script holds a member's fight, by
// the combat script's events (Core/AICraftScript.cs CraftCombatHold) instead of the combat side's old call on every held frame
// (CombatScriptAway, removed whole in gatherreg 2026-11-14 — the events alone tell the ① rules now):
// Taken → Released one pair, a Released alone, two Takens then one Released, the registration called twice = once; the
// progress clock with the events = with the old per-frame Away (a copy of it here, Run how 2) = with both (as it was while
// both ran, before the removal); the brain's wiring.
using System;
using System.Collections.Generic;
using System.IO;

public static class CraftCombatHoldTests
{
    static readonly CraftScriptParams P = CraftScriptParams.Default;
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run()
    {
        AICombatEvents.ClearForTests();
        try { Events(); Clock(); Wiring(); }
        finally { AICombatEvents.ClearForTests(); }
    }

    static CombatTaken T(string m, float at = 1f) => new CombatTaken { Member = m, At = at, CutKey = "" };
    static CombatReleased Rl(string m, float at = 2f) => new CombatReleased { Member = m, At = at, Why = CombatReleaseWhy.AllKilled };

    static void Events()
    {
        var aways = new List<string>();
        var h = new CraftCombatHold(m => aways.Add(m));
        // the registration called twice: one handler on each event
        h.Listen(); h.Listen();
        AICombatEvents.RaiseTaken(T("a"), out string e1);
        Program.Check(e1 == "" && h.Takes == 1 && aways.Count == 1 && aways[0] == "a" && h.Held("a"),
            "register twice = once: one Taken reaches the handler once (the member held, its rules told Away once)");
        AICombatEvents.RaiseReleased(Rl("a"), out string e2);
        Program.Check(e2 == "" && h.Releases == 1 && aways.Count == 2 && !h.Held("a"),
            "Taken → Released: the hold ends, Away once more (the last held frame, as the old per-frame call left it): aways " + aways.Count);

        // a Released with no Taken: ignored (nothing told)
        aways.Clear();
        AICombatEvents.RaiseReleased(Rl("b"), out _);
        Program.Check(aways.Count == 0 && h.Ignored == 1 && !h.Held("b") && h.Releases == 1, "Released alone: ignored — no Away, nothing held");
        // a second Released of a pair already ended: ignored too
        AICombatEvents.RaiseReleased(Rl("a"), out _);
        Program.Check(aways.Count == 0 && h.Ignored == 2, "a second Released of an ended hold: ignored");

        // two Takens then one Released: the second Taken changes nothing, the one Released ends the hold
        aways.Clear();
        AICombatEvents.RaiseTaken(T("c", 5f), out _); AICombatEvents.RaiseTaken(T("c", 6f), out _);
        Program.Check(h.Held("c") && aways.Count == 1 && h.Takes == 3,"two Takens: one hold, one Away (the second Taken of a held member changes nothing)");
        AICombatEvents.RaiseReleased(Rl("c", 9f), out _);
        Program.Check(!h.Held("c") && aways.Count == 2 && h.Releases == 2, "… then one Released: the hold ends (no hold left owing a second Released)");
        AICombatEvents.RaiseReleased(Rl("c", 10f), out _);
        Program.Check(aways.Count == 2 && h.Ignored == 3, "… and a later Released of it is ignored");

        // members apart: one member's events never touch another's
        aways.Clear();
        AICombatEvents.RaiseTaken(T("x"), out _); AICombatEvents.RaiseTaken(T("y"), out _); AICombatEvents.RaiseReleased(Rl("x"), out _);
        Program.Check(!h.Held("x") && h.Held("y") && string.Join(",", aways) == "x,y,x", "members apart: x released, y still held: " + string.Join(",", aways));
        AICombatEvents.RaiseReleased(Rl("y"), out _);

        // a null member is "" (as AIAgent.Cur.Id ?? "") and the handler never throws without an away action
        var bare = new CraftCombatHold(null);
        bare.OnTaken(new CombatTaken { Member = null }); bare.OnReleased(new CombatReleased { Member = null });
        Program.Check(bare.Takes == 1 && bare.Releases == 1 && !bare.Held(null) && !bare.Held(""), "a null member counts as \"\"; no away action: nothing thrown");

        // a second hold object listening: its own handler (each script registers its own; -= of one never takes off the other)
        var aways2 = new List<string>(); var h2 = new CraftCombatHold(m => aways2.Add(m)); h2.Listen();
        AICombatEvents.RaiseTaken(T("z"), out _);
        Program.Check(h.Held("z") && h2.Held("z") && aways2.Count == 1, "another listener's registration does not take this one off");
        AICombatEvents.RaiseReleased(Rl("z"), out _);
        AICombatEvents.ClearForTests();
    }

    // one craft step whose walk makes no progress: a look every 5 s; the fight (10 s, shorter than AwaySeconds 15) between the
    // looks at 25 and 36. how: 0 no fight seen, 1 the events, 2 the old per-frame Away on every held frame (CombatScriptAway, removed — copied here), 3 both, 4 a Released only.
    // Returns the self-recovery steps after the look at 36 and after the look at 61 / 66.
    static (int at36, int at61, int at66) Run(int how)
    {
        var rows = new List<CraftRow> { new CraftRow { Kind = "x", Key = "walk:a", ExKey = "walk:a", Role = CraftRole.CheckWalk }, new CraftRow { Kind = "x", Key = "walk:b", ExKey = "walk:b", Role = CraftRole.StationWalk } };
        var st = new CraftScriptState(1);
        var states = new Dictionary<string, CraftScriptState> { ["m"] = st };
        AICombatEvents.ClearForTests();
        var h = new CraftCombatHold(id => { if (states.TryGetValue(id, out var s)) s.Away(); });
        h.Listen();
        CraftFacts F(float t) => new CraftFacts { Step = GoalKind.Craft, Now = t, StepKey = "s1", RunningKey = st.CommitRunKey, Going = true, TargetDist = 4f, Hp = 100, MaxHp = 100, Hunger = 80 };
        void Look(float t) { var rr = new List<CraftRow>(rows); if (st.CommitRunKey != "") rr.Add(new CraftRow { Kind = "continue", Key = st.CommitRunKey, ExKey = st.CommitRunKey }); st.Decide(rr, F(t), P); }
        for (float t = 0f; t <= 25f; t += 5f) Look(t);
        if (how == 1 || how == 3) AICombatEvents.RaiseTaken(new CombatTaken { Member = "m", At = 26f }, out _);
        if (how == 2 || how == 3) for (float t = 26f; t <= 35f; t += 0.5f) st.Away();   // the old CombatScriptAway (removed): every held frame
        if (how == 1 || how == 3 || how == 4) AICombatEvents.RaiseReleased(new CombatReleased { Member = "m", At = 35f, Why = CombatReleaseWhy.AllKilled }, out _);
        Look(36f); int a = st.StallSteps;
        for (float t = 41f; t <= 61f; t += 5f) Look(t); int b = st.StallSteps;
        Look(66f); int c = st.StallSteps;
        AICombatEvents.ClearForTests();
        return (a, b, c);
    }

    static void Clock()
    {
        var none = Run(0); var ev = Run(1); var frame = Run(2); var both = Run(3); var relOnly = Run(4);
        Program.Check(none.at36 == 1, $"clock: no fight seen — 36 s without progress from the look at 0 → a self-recovery step at 36 (steps {none.at36})");
        Program.Check(ev.at36 == 0 && ev.at61 == 0 && ev.at66 == 1,
            $"clock: with the events the fight's time is not the step's — the clock starts over at the look after Released (36), the step comes 30 s later at 66 (steps {ev.at36}/{ev.at61}/{ev.at66})");
        Program.Check(frame.Equals(ev), $"clock: the events = the old per-frame Away (CombatScriptAway, removed) on every held frame ({frame} = {ev})");
        Program.Check(both.Equals(ev), $"clock: the events and the per-frame Away together (as while both ran, before the removal) = either alone ({both})");
        Program.Check(relOnly.Equals(none), $"clock: a Released with no Taken changes nothing ({relOnly} = {none})");
    }

    static void Wiring()
    {
        string cs = Src("AIBrain.CraftScript.cs");
        Program.Check(cs.Contains("private static readonly CraftCombatHold _csCombat = CraftCombatHold.Listening(CraftScriptCombatAway);"),
            "wiring: the ① rules register on the combat script's events once, when AIBrain's statics are made (before any brain tick, so before any Taken)");
        Program.Check(cs.Contains("private static void CraftScriptCombatAway(string member) { if (AITestSwitches.CraftScript && _csRuns.TryGetValue(member ?? \"\", out var c) && c.St != null) c.St.Away(); }"),
            "wiring: the handlers only note state — that member's ① rules told Away, behind craftscript.off, as the removed per-frame call did (no skill started; the events alone tell the ① rules now)");
        string core = Src("Core/AICraftScript.cs");
        Program.Check(core.Contains("AICombatEvents.Taken -= OnTaken; AICombatEvents.Taken += OnTaken;") && core.Contains("AICombatEvents.Released -= OnReleased; AICombatEvents.Released += OnReleased;"),
            "wiring: the registration is -= then += (called again, still once)");
    }
}
