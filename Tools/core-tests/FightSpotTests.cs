// WM-F — the places a member ran away from in a fight, as Fled records of its failure memory (Core/AIWayMemory.Fled.cs) and the
// move rules' gate over them; the many fights' foes apart (Core/AIFightFoes.cs).
using System.Collections.Generic;

public static class FightSpotTests
{
    static readonly FightSpotParams F = FightSpotParams.Default;
    static string Out(AIWayMemory m, float meX, float meY, float rowX, float rowY, float now, bool gate, bool dest = false, WayChooser who = WayChooser.Code)
        => m.AskFled(who, dest, meX, meY, rowX, rowY, gate, now, F, out string why).Skip ? why : "";

    public static void Run()
    {
        Spots(); Gate(); Foes(); Events(); Named(); Gather();
    }

    // GWM-F (이동 재구축 3b, 사용자 결정 U2): the gather script leaves out a way through a place fled as the move rules do — the first
    // flight until the gate (R3's fit food eats meanwhile), the second one DeferSeconds
    static void Gather()
    {
        var m = new AIWayMemory(); m.NoteFlight(5f, 0f, CombatFleeCause.Health, 0f, F);
        var P = new GatherScriptParams();
        var dig = new GatherRow { Kind = "dig", Key = "dig:10,0", ExKey = "dig:10,0", Progress = true, Remembered = true, Dist = 10f, X = 10, Y = 0, HasPos = true };
        var eat = new GatherRow { Kind = "eat", Key = "eat:fish", ExKey = "eat:fish", Heal = true, HealHp = 30 };
        var wait = new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" };
        var rows = new List<GatherRow> { dig, eat, wait };
        GatherFacts Fx(float now, int hp) => new GatherFacts { Now = now, X = 0f, Y = 0f, Hp = hp, MaxHp = 100, Hunger = 80, SeenCells = 100, Way = m };
        var low = new GatherScriptState(31).Decide(rows, Fx(10f, 70), P);
        var high = new GatherScriptState(32).Decide(rows, Fx(11f, 85), P);
        m.NoteFlight(5f, 0f, CombatFleeCause.Health, 20f, F);
        var second = new GatherScriptState(33).Decide(rows, Fx(30f, 85), P);
        var after = new GatherScriptState(34).Decide(rows, Fx(20f + F.DeferSeconds + 1f, 85), P);
        Program.Check(low.Rule.StartsWith("R3") && rows[low.Index] == eat && low.Why.Contains("[싸운 자리 근처라 뺀 선택지 1개: 문 닫힘(체력 70%)]")
            && high.Index == 0 && !high.Why.Contains("싸운 자리") && second.Index != 0 && second.Why.Contains("[싸운 자리 근처라 뺀 선택지 1개: 미룸 ") && after.Index == 0,
            $"GWM-F the gather script: a target past the first place fled — 70 % with a fit food: left out, R3 eats it ({low.Rule}: {low.Why}); 85 %: taken ({high.Rule}); the second flight: left out {F.DeferSeconds:F0} s ({second.Rule}: {second.Why}), then taken ({after.Rule})");
    }

    static void Spots()
    {
        var m = new AIWayMemory();
        var s1 = m.NoteFlight(0f, -40f, CombatFleeCause.Health, 10f, F);
        Program.Check(s1.Ev.Fled.Flights == 1 && s1.Ev.Fled.DeferUntil < 0f && !m.HasSay && s1.Reason == WayReason.Fled, "WM-F first health flight: the gate only, nothing said");
        Program.Check(m.CrossedFled(-13f, -35f, 17f, -41f, 11f, F) == s1 && m.CrossedFled(-13f, -35f, -30f, -30f, 11f, F) == null,
            "WM-F the way me → the row passes within 8 tiles (11-28: the exit (17,-41) from (-13,-35)); a way off it is free");
        Program.Check(m.CrossedFled(1f, -40f, 5f, -40f, 11f, F) == null && m.CrossedFled(1f, -40f, 0.5f, -40f, 11f, F) == s1,
            "WM-F standing inside: a row farther from the spot is free, a nearer one is left out");
        Program.Check(AIWayMemory.OutWhy(s1, 11f, false) == "문 닫힘" && AIWayMemory.OutWhy(s1, 11f, true) == "", "WM-F first flight: out while the gate is shut");
        var s2 = m.NoteFlight(2f, -39f, CombatFleeCause.Other, 80f, F);
        Program.Check(s2 == s1 && s1.Ev.Fled.Flights == 2 && System.Math.Abs(s1.Ev.Fled.DeferUntil - 200f) < 1e-3f && m.HasSay && m.TakeSay().Contains("두 번째") && !m.HasSay,
            "WM-F a second flight of any kind at the same spot — 120 s and said once");
        Program.Check(AIWayMemory.OutWhy(s1, 150f, true) != "" && AIWayMemory.OutWhy(s1, 201f, false) == "문 닫힘" && AIWayMemory.OutWhy(s1, 201f, true) == "",
            "WM-F after the deferral the gate again");
        m.NoteFlight(0f, -40f, CombatFleeCause.Health, 300f, F);
        Program.Check(s1.Ev.Fled.Flights == 3 && AIWayMemory.OutWhy(s1, 899f, true) != "" && m.TakeSay().Contains("3번째"), "WM-F the third — out until forgotten (600 s), said");
        m.ExpireFled(901f, F);
        Program.Check(m.FledSpots.Count == 0 && !s1.Live && s1.ReleasedBy == "time", "WM-F forgotten 600 s after the last flight (a tombstone by time)");
        var b = m.NoteFlight(50f, 50f, CombatFleeCause.Boss, 1000f, F);
        Program.Check(System.Math.Abs(b.Ev.Fled.DeferUntil - 1120f) < 1e-3f && !m.HasSay, "WM-F a boss's first flight: 120 s then the gate, not said");
        Program.Check(m.Find(WayPlace.Ground(50, 50, 0f), new WayMemoryTests.Me { T = 1001f }) == null && m.Ask(WayChooser.Code, WayPlace.Ground(50, 50, 0f), new WayMemoryTests.Me { T = 1001f }).Kind == WayVerdictKind.Use,
            "WM-F a fled place is read by AskFled only (Ask meets no Fled record)");
        StaleSay();
    }

    // the words held for a second-or-later flight are said only while that spot is still remembered
    static void StaleSay()
    {
        var m = new AIWayMemory();
        for (int i = 0; i < 3; i++) m.NoteFlight(0f, 0f, CombatFleeCause.Health, 10f + i, F);
        Program.Check(m.HasSay, "WM-F stale: a third flight holds its words");
        m.NoteFlight(100f, 100f, CombatFleeCause.Health, 700f, F);
        Program.Check(m.FledSpots.Count == 1 && !m.HasSay && m.TakeSay() == "", "WM-F stale: old spot forgotten, a new first flight says nothing");
        m.NoteFlight(0f, 0f, CombatFleeCause.Health, 800f, F); m.NoteFlight(0f, 0f, CombatFleeCause.Health, 810f, F);
        Program.Check(m.HasSay, "WM-F stale: a second flight holds its words");
        m.NoteFlight(-100f, -100f, CombatFleeCause.Health, 820f, F);
        Program.Check(m.HasSay && m.TakeSay().Contains("두 번째"), "WM-F stale: a first flight elsewhere keeps the held words of a spot that still holds");
        m.NoteFlight(0f, 0f, CombatFleeCause.Health, 830f, F);
        Program.Check(m.HasSay && m.TakeSay().Contains("3번째"), "WM-F stale: the spot's own next flight says again");
        m.NoteFlight(0f, 0f, CombatFleeCause.Health, 840f, F);
        m.ExpireFled(840f + F.LifeSeconds + 1f, F);
        Program.Check(!m.HasSay && m.TakeSay() == "", "WM-F stale: held words dropped when the spot expires");
    }

    static void Gate()
    {
        Program.Check(AIWayMemory.GateOpen(0.8f, false, F) && !AIWayMemory.GateOpen(0.74f, false, F) && AIWayMemory.GateOpen(0.74f, true, F)
            && AIWayMemory.GateOpen(0.6f, true, F) && !AIWayMemory.GateOpen(0.45f, true, F),
            "WM-F gate (Q2 · Q3): 80 %, or 50 % when no food fits the no-waste rule");
        // 74/100 with a FoodRation (58): R3 fits nothing (26 < 0.85 × 58) — the gate opens; with a food of 20 it fits — shut
        var big = new List<(int row, int heal, bool hot)> { (0, 58, false) };
        var small = new List<(int row, int heal, bool hot)> { (0, 20, false) };
        int kb = StepHealRule.Pick(big, 74, 100, 0.74f, 0, 0f, 0.35f, 0.85f, 0f, out _, out _);
        int ks = StepHealRule.Pick(small, 74, 100, 0.74f, 0, 0f, 0.35f, 0.85f, 0f, out _, out _);
        Program.Check(kb < 0 && ks == 0 && AIWayMemory.GateOpen(0.74f, kb < 0, F) && !AIWayMemory.GateOpen(0.74f, ks < 0, F),
            "WM-F gate: 74 % + FoodRation only opens, 74 % + a heal of 20 stays shut (the same StepHealRule.Pick as R3)");
        Program.Check(AIWayMemory.EatPick(big, 26, 0, 0f, 0f) == 0, "WM-F the eat before going back: the least waste whatever the waste");
    }

    static void Foes()
    {
        AIFightFoes.ClearForTests();
        var m = AIFightFoes.For("b", "w");
        m.NoteFoes(new List<(int, int)> { (7, 1), (9, 2) }, 100f);
        Program.Check(m.KnowsFoe(7, 1, 650f, F) && !m.KnowsFoe(7, 2, 650f, F) && !m.KnowsFoe(7, 1, 701f, F) && AIFightFoes.For("b", "w2") != m,
            "WM-F R-I3: a many fight's foe is known 600 s by Index and Version (per character and world)");
    }

    static void Events()
    {
        var ep = new CombatEpisode();
        ep.Take(1, 5, 0f, 0f, 0f);
        ep.BeginFlight(1f, 3f, 4f, CombatFleeCause.Boss); ep.Fled = true; ep.Note(2f, 9f, 9f); ep.EndFlight(CombatFlightEnd.Escaped);
        ep.Release("c", CombatReleaseWhy.Escaped, out var ev);
        Program.Check(ev.Fled && ev.FlightKind == CombatFleeCause.Boss && ev.FlightX == 3f && ev.FlightY == 4f && ev.X == 9f,
            "WM-F CSE I3: the Released carries the flight's start and its kind read at the start (a boss's too)");
        var m = new AIWayMemory();
        m.NoteFled(ev, F);
        Program.Check(m.FledSpots.Count == 1 && m.FledSpots[0].Ev.Fled.X == 3f && m.FledSpots[0].Ev.Fled.DeferUntil > ev.At, "WM-F a boss flight's Released → a spot left out 120 s");
        m.FledSpots[0].Ev.Fled.GateWasOpen = true;
        m.NoteFled(new CombatReleased { Member = "c", At = 100f, Why = CombatReleaseWhy.AllKilled, X = 4f, Y = 4f }, F);
        Program.Check(m.FledSpots.Count == 0, "WM-F an 'all killed' end at the spot after the gate opened forgets it");
    }

    // the chooser: a named walk is never held and writes no state (QuickUse++); a destination step's way only while the deferral runs (then the gate is the exploring's)
    static void Named()
    {
        var empty = new AIWayMemory();
        var ve = empty.AskFled(WayChooser.Code, false, 0f, 0f, 40f, 0f, false, 1f, F, out string we);
        Program.Check(ve.Kind == WayVerdictKind.Use && !ve.Skip && we == "" && empty.QuickUse == 1 && empty.Asks == 0,
            $"WM-F AskFled empty memory: QuickUse={empty.QuickUse}, Asks={empty.Asks}");

        var m = new AIWayMemory();
        var s = m.NoteFlight(20f, 0f, CombatFleeCause.Health, 0f, F);
        // Named call on a spot whose gate is open must return Use without searching or setting GateWasOpen.
        int q0 = m.QuickUse, a0 = m.Asks;
        var vn = m.AskFled(WayChooser.Named, false, 0f, 0f, 40f, 0f, true, 2f, F, out string wn);
        bool namedClean = vn.Kind == WayVerdictKind.Use && !vn.Skip && wn == "" && !s.Ev.Fled.GateWasOpen && m.QuickUse == q0 + 1 && m.Asks == a0;

        m.NoteFlight(20f, 0f, CombatFleeCause.Health, 1f, F);
        int a1 = m.Asks;
        var vc = m.AskFled(WayChooser.Code, false, 0f, 0f, 40f, 0f, true, 2f, F, out string code);
        bool codeAsk = vc.Kind == WayVerdictKind.Skip && vc.Skip && vc.Rec == s && vc.ReleaseIn > 0f && m.Asks == a1 + 1;
        string named = Out(m, 0f, 0f, 40f, 0f, 2f, true, who: WayChooser.Named);
        string destIn = Out(m, 0f, 0f, 40f, 0f, 2f, false, dest: true), destAfter = Out(m, 0f, 0f, 40f, 0f, 130f, false, dest: true), explAfter = Out(m, 0f, 0f, 40f, 0f, 130f, false);
        string fledSrc = NoProgressTests.Src("Core/AIWayMemory.Fled.cs");
        bool noCrossing = !fledSrc.Contains("bool Crossing(");
        Program.Check(namedClean && codeAsk && code.StartsWith("미룸") && named == "" && destIn.StartsWith("미룸") && destAfter == "" && explAfter == "문 닫힘" && noCrossing,
            $"WM-F AskFled: namedClean={namedClean}, codeAsk={codeAsk}, code='{code}', dest=('{destIn}'/'{destAfter}'), expl='{explAfter}', noCrossing={noCrossing}");
    }
}
