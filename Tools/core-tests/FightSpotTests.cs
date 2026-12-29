// WM-F — the places a member ran away from in a fight, as Fled records of its failure memory (Core/AIWayMemory.Fled.cs) and the
// move rules' gate over them; the many fights' foes apart (Core/AIFightFoes.cs).
using System;
using System.Collections.Generic;
using Unity.Mathematics;

public static class FightSpotTests
{
    static readonly FightSpotParams F = FightSpotParams.Default;
    static string Out(AIWayMemory m, float meX, float meY, float rowX, float rowY, float now, bool gate, bool dest = false, WayChooser who = WayChooser.Code)
        => m.AskFled(who, dest, meX, meY, rowX, rowY, gate, now, F, out string why).Skip ? why : "";

    public static void Run()
    {
        InMainBase();
        Spots(); Gate(); Foes(); Events(); Named(); Gather();
        UnwinnableFlee(); DigAndRoutes(); BlindFledZones(); ActiveFledAvoidZonesAndTakeSaySpot();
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
    static void InMainBase()
    {
        bool InMain(float x, float y) => x < 20f;
        CombatReleased Ran(float at, float x, float ends) => new CombatReleased { Member = "b", At = at, Why = CombatReleaseWhy.Escaped, Fled = true, X = ends, Y = 0f, FlightX = x, FlightY = 0f, FlightKind = CombatFleeCause.Health };
        CombatReleased Fell(float at, float x) => new CombatReleased { Member = "b", At = at, Why = CombatReleaseWhy.Down, Fled = true, X = x, Y = 0f, FlightX = 40f, FlightY = 0f, FlightKind = CombatFleeCause.Health };
        var F = FightSpotParams.Default; var m = new AIWayMemory { InMain = InMain };
        for (int i = 0; i < 3; i++) m.NoteFled(Ran(10f + i, 8f, 40f), F);
        m.NoteFled(Fell(14f, 5f), F);
        Program.Check(m.FledSpots.Count == 0 && !m.HasSay, "WM-F a flight and a down inside the main base are not remembered, however often");
        m.NoteFled(Ran(20f, 40f, 5f), F); m.NoteFled(Fell(21f, 60f), F);
        Program.Check(m.FledSpots.Count == 2, "WM-F one that began outside is, wherever it ended");
        m.NoteFled(new CombatReleased { Member = "b", At = 30f, Why = CombatReleaseWhy.AllKilled, X = 40f, Y = 0f }, F);
        Program.Check(m.FledSpots.Count == 1, "WM-F a fight won still clears its spot");
        Program.Check(NoProgressTests.Src("AIWayLayer.Memory.cs").Contains("new AIWayMemory { InMain = AIShare.InMainBase }"), "WM-F the mod asks the shared main base range");
        Program.Check(NoProgressTests.Src("AIBrain.GatherScript.cs").Contains("|| !AIWayLayer.Memory.Home(t.tile.x, t.tile.y))) r.FightDist =")
            && NoProgressTests.Src("AIBrain.StepScript.cs").Contains("cur is AIGatherSkill group && group.NowKey != \"\" ? group.NowKey : cur.Key")
            && NoProgressTests.Src("AIBrain.MoveScript.cs").Contains("if (c.kind == \"grave\") { r.X = c.tile.x; r.Y = c.tile.y; }"),
            "WM-F the rows ask by their real place: a target in the base near a fight outside, a group's member worked on now, a grave");

        // a down just outside (24,0): its 8 tiles reach into the base (x < 20)
        var e = new AIWayMemory { InMain = InMain }; e.NoteFled(Fell(100f, 24f), F);
        bool Held(float me, float row, bool goesOn = false) => e.PeekDanger(me, 0f, row, 0f, true, 110f, F, out _, out _, null, goesOn);
        Program.Check(e.FledSpots.Count == 1 && !Held(5f, 18f) && !Held(40f, 18f) && !Held(5f, 20f) && Held(5f, 26f) && Held(5f, 40f) && Held(5f, 18f, true),
            "WM-F a spot outside holds no way to a place inside the main base; a way out, and an exit inside it, are held");
        Program.Check(!e.HasActiveDangerAt(18f, 0f, true, 110f, F, out _, out _) && e.HasActiveDangerAt(22f, 0f, true, 110f, F, out _, out _), "WM-F a place inside the main base is no danger place");
        var boss = new AIWayMemory { InMain = InMain }; boss.NoteFlight(24f, 0f, CombatFleeCause.Boss, 100f, F);
        Program.Check(!boss.HasLethalFledNear(18f, 0f, 0f, 0f, 110f, F, 2f, false, out _, out _) && boss.HasLethalFledNear(22f, 0f, 0f, 0f, 110f, F, 2f, false, out _, out _),
            "WM-F the host inside the main base is followed past a boss's spot outside");
        var mine = new GatherRow { Kind = "mine", Key = "mine:18,0", ExKey = "mine:18,0", Progress = true, HasPos = true, X = 18, Y = 0, Dist = 13f };
        var gw = new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" };
        string Gather(AIWayMemory way) => new GatherScriptState(1).Decide(new List<GatherRow> { mine, gw }, new GatherFacts { Now = 110f, X = 5f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, Way = way }, new GatherScriptParams()).Why;
        var free = new AIWayMemory(); free.NoteFled(Fell(100f, 24f), F);
        Program.Check(!Gather(e).Contains("싸운 자리 근처라 뺀") && Gather(free).Contains("싸운 자리 근처라 뺀"), "WM-F gathering inside the main base is not held by a spot outside");
    }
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

    static void UnwinnableFlee()
    {
        var P = new CombatScriptParams();
        Program.Check(AICombatDecide.IsUnwinnableFlee(1, false, P)
            && !AICombatDecide.IsUnwinnableFlee(2, false, P)
            && !AICombatDecide.IsUnwinnableFlee(0, false, P)
            && !AICombatDecide.IsUnwinnableFlee(int.MaxValue, false, P)
            && AICombatDecide.IsUnwinnableFlee(5, true, P)
            && AICombatDecide.IsUnwinnableFlee(int.MaxValue, true, P),
            "WM-F IsUnwinnableFlee: MaxHpHitsICanTake <= 1 or noDamage returns true; 0 / 2 / int.MaxValue without noDamage return false");

        var ep = new CombatEpisode();
        ep.Take(2, 11, 10f, 0f, 0f);
        ep.BeginFlight(11f, 12f, -34f, CombatFleeCause.Unwinnable, "CavelingBrute");
        ep.Fled = true;
        ep.Note(15f, 2f, -20f);
        ep.EndFlight(CombatFlightEnd.Escaped);
        ep.Release("gemini", CombatReleaseWhy.Escaped, out var rel);
        Program.Check(rel.Fled && rel.FlightKind == CombatFleeCause.Unwinnable && rel.FlightFoe == "CavelingBrute"
            && rel.FlightX == 12f && rel.FlightY == -34f,
            "WM-F Unwinnable episode: CombatEpisode propagates FlightKind=Unwinnable and FlightFoe to CombatReleased");

        var m = new AIWayMemory();
        m.NoteFled(rel, F);
        Program.Check(m.FledSpots.Count == 1
            && Math.Abs(m.FledSpots[0].Ev.Fled.DeferUntil - (rel.At + F.DeferSeconds)) < 1e-3f
            && !m.HasSay
            && AIWayMemory.OutWhy(m.FledSpots[0], rel.At + 10f, true).StartsWith("미룸"),
            "WM-F Unwinnable 1st flight: deferred 120s immediately even with gate open, without polluting Way._say");

        string renderedNamed = AIReportEvents.RenderEvent(EventRecord.CombatUnwinnableFled("CavelingBrute", 12, -34), 0, 0);
        string renderedAnon = AIReportEvents.RenderEvent(EventRecord.CombatUnwinnableFled("", 12, -34), 0, 0);
        Program.Check(renderedNamed == "(12,-34) 근처에서 감당 못 할 강적(CavelingBrute)을 만나 물러남(120초 회피)"
            && renderedAnon == "(12,-34) 근처에서 감당 못 할 강적을 만나 물러남(120초 회피)",
            $"WM-F CombatUnwinnableFled render: named='{renderedNamed}', anon='{renderedAnon}'");

        string scriptsDir = System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string brainCb = System.IO.File.ReadAllText(System.IO.Path.Combine(scriptsDir, "AIBrain.CombatScript.cs"));
        string rulesCb = System.IO.File.ReadAllText(System.IO.Path.Combine(scriptsDir, "AICombatRules.cs"));
        int unwBlock = brainCb.IndexOf("ev.FlightKind == CombatFleeCause.Unwinnable", StringComparison.Ordinal);
        int unwEnd = unwBlock > 0 ? brainCb.IndexOf("AICombatEvents.RaiseReleased", unwBlock, StringComparison.Ordinal) : -1;
        string unwSlice = unwBlock > 0 && unwEnd > unwBlock ? brainCb.Substring(unwBlock, unwEnd - unwBlock) : "";
        Program.Check(unwSlice.Contains("float deferSec = FightSpotParams.Default.DeferSeconds;")
            && !unwSlice.Contains("BossReportDue")
            && unwSlice.Contains("added = AIPlanner.AddEventRecord(EventRecord.CombatUnwinnableFled(")
            && unwSlice.Contains("if (added > 0)")
            && unwSlice.IndexOf("if (added > 0)", StringComparison.Ordinal) < unwSlice.IndexOf("run.UnwinnableReportAt[foeKey] = ev.At;", StringComparison.Ordinal)
            && brainCb.Contains("CombatScriptManyPromoteUnwinnable(")
            && brainCb.Contains("if (!flee) { fleeUnwinnable = false; fleeFoeName = \"\"; }")
            && rulesCb.Contains("AICombatDecide.IsUnwinnableFlee(ef.MaxHpHitsICanTake, !noMelee && f.Dealt.NoDamage, P)"),
            "WM-F unwinnable wiring: 120s DeferSeconds throttle (not BossReportDue), AddEventRecord > 0 guard before timestamp update, multi-foe & noMelee Unwinnable preservation");
    }

    static void DigAndRoutes()
    {
        var P = new MoveRunParams();
        // 1) AIMoveRun.SpotOut: explore dig excluded, opposite safe dig chosen; Dest dig & FollowHost never excluded; M-돌아가기전먹기 works for dig; null route falls back to straight segment
        var m = new AIWayMemory();
        m.NoteFlight(10f, 0f, CombatFleeCause.Unwinnable, 10f, F);
        var digBad = new MoveRunRow { Kind = "dig", Key = "dig:12,0", ExKey = "dig:12,0", X = 12, Y = 0, Blind = true, DigOut = true, Progress = true, EstSeconds = 2f };
        var digSafe = new MoveRunRow { Kind = "dig", Key = "dig:-12,0", ExKey = "dig:-12,0", X = -12, Y = 0, Blind = true, DigOut = true, Progress = true, EstSeconds = 5f };
        var wait = new MoveRunRow { Kind = "wait", Key = "wait", ExKey = "wait" };
        var fExplore = new MoveRunFacts { Step = GoalKind.Explore, Now = 20f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, Way = m };
        var pickDig = new MoveRunState(41).Decide(new List<MoveRow> { digBad, digSafe, wait }, fExplore, P);
        Program.Check(pickDig.Index == 1 && pickDig.Why.Contains("싸운 자리 근처라 뺀 선택지 1개"),
            $"WM-F explore dig SpotOut: bad dig excluded, opposite dig chosen (idx={pickDig.Index}, rule={pickDig.Rule}, why={pickDig.Why})");

        var destDig = new MoveRunRow { Kind = "dig", Key = "dig:12,0", ExKey = "dig:12,0", X = 12, Y = 0, Dest = true, Progress = true, Way = AIWayRules.FromKnown(12, default, 0f, 0, 0f, 20f) };
        var fDest = new MoveRunFacts { Step = GoalKind.Goto, HasDest = true, DestX = 12, DestY = 0, Now = 20f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, Way = m };
        var pickDest = new MoveRunState(42).Decide(new List<MoveRow> { destDig, wait }, fDest, P);
        Program.Check(pickDest.Rule == StepScriptState.RuleDangerWait,
            $"WM-F dest dig blocked by active danger zone (waits outside): idx={pickDest.Index}, rule={pickDest.Rule}");

        var fHunt = new MoveRunFacts { Step = GoalKind.Hunt, HasDest = true, DestX = 12, DestY = 0, Now = 20f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, Way = m };
        var pickHunt = new MoveRunState(420).Decide(new List<MoveRow> { destDig, wait }, fHunt, P);
        Program.Check(pickHunt.Index == 0,
            $"WM-F hunt dest dig exempt from danger zone block: idx={pickHunt.Index}, rule={pickHunt.Rule}");

        var followRow = new MoveRunRow { Kind = "follow", Key = "follow:host", ExKey = "follow:host", X = 12, Y = 0, FollowHost = true, Progress = true };
        var fFollow = new MoveRunFacts { Step = GoalKind.Follow, HostKnown = true, HostKey = "follow:host", HostVisible = true, HostX = 12, HostY = 0, Now = 20f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, Way = m };
        var pickFollow = new MoveRunState(43).Decide(new List<MoveRow> { followRow, wait }, fFollow, P);
        Program.Check(pickFollow.Index == 0 && pickFollow.Rule == "M-호스트따라가기" && !pickFollow.FollowDangerWait && !pickFollow.Replan,
            $"WM-F FollowHost is exempt from past Unwinnable fled memory and proceeds into the zone: idx={pickFollow.Index}, rule={pickFollow.Rule}, wait={pickFollow.FollowDangerWait}, replan={pickFollow.Replan}");

        var fFollowSafe = new MoveRunFacts { Step = GoalKind.Follow, HostKnown = true, HostKey = "follow:host", HostVisible = true, HostX = 22, HostY = 0, Now = 20f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, Way = m };
        var followSafeRow = new MoveRunRow { Kind = "follow", Key = "follow:host", ExKey = "follow:host", X = 22, Y = 0, FollowHost = true, Progress = true };
        var pickFollowSafe = new MoveRunState(45).Decide(new List<MoveRow> { followSafeRow, wait }, fFollowSafe, P);
        Program.Check(pickFollowSafe.Index == 0 && pickFollowSafe.Rule == "M-호스트따라가기",
            $"WM-F FollowHost outside lethal fled spot not excluded by SpotOut: idx={pickFollowSafe.Index}, rule={pickFollowSafe.Rule}");

        // M-돌아가기전먹기 triggers for exploration dig crossing an open-gate fled spot under GateHp (no fit food so gate opens at 70%)
        var mEat = new AIWayMemory();
        var spotReturn = mEat.NoteFlight(10f, 0f, CombatFleeCause.Health, 10f, F);
        var digBack = new MoveRunRow { Kind = "dig", Key = "dig:12,0", ExKey = "dig:12,0", X = 12, Y = 0, Blind = true, DigOut = true, Progress = true };
        var bigFood = new MoveRunRow { Kind = "eat", Key = "eat:ration", ExKey = "eat:ration", Heal = true, HealHp = 60 };
        var fReturn = new MoveRunFacts { Step = GoalKind.Explore, Now = 20f, X = 0f, Y = 0f, Hp = 70, MaxHp = 100, Hunger = 80, SeenCells = 100, Way = mEat };
        var stReturnGap = new MoveRunState(440) { LastHealEatAt = 15f, LastEatAt = 15f };
        var pickGapBlocked = stReturnGap.Decide(new List<MoveRow> { digBack, bigFood, wait }, fReturn, P);
        var fReturnRecent = new MoveRunFacts { Step = GoalKind.Explore, Now = 20f, X = 0f, Y = 0f, Hp = 70, MaxHp = 100, Hunger = 80, SeenCells = 100, Way = mEat, LastAteAgo = 0.1f };
        var pickRecentBlocked = new MoveRunState(441).Decide(new List<MoveRow> { digBack, bigFood, wait }, fReturnRecent, P);
        var stReturnOk = new MoveRunState(44);
        var pickEat = stReturnOk.Decide(new List<MoveRow> { digBack, bigFood, wait }, fReturn, P);
        bool returnCommitted = stReturnOk.LastHealEatAt == 20f && stReturnOk.LastEatAt == 20f && spotReturn.Ev.Fled.AteOnReturn;
        stReturnOk.RollbackUnappliedEat("eat:ration");
        bool returnRolledBack = stReturnOk.LastHealEatAt < 0f && stReturnOk.LastEatAt < 0f && !spotReturn.Ev.Fled.AteOnReturn;
        Program.Check(pickGapBlocked.Rule != "M-돌아가기전먹기" && pickRecentBlocked.Rule != "M-돌아가기전먹기" && pickEat.Rule == "M-돌아가기전먹기" && pickEat.Index == 1 && returnCommitted && returnRolledBack,
            $"WM-F M-돌아가기전먹기 gap/settle guard & AteOnReturn rollback: blocked={pickGapBlocked.Rule}, recent={pickRecentBlocked.Rule}, rule={pickEat.Rule}, idx={pickEat.Index}, committed={returnCommitted}, rolledBack={returnRolledBack}");

        // 2) Polyline Route crossing vs detouring, inside-zone escape vs delving, and multi-spot occlusion prevention
        var mr = new AIWayMemory();
        mr.NoteFlight(10f, 10f, CombatFleeCause.Unwinnable, 10f, F);
        var bendIn = new List<int2> { new int2(0, 0), new int2(10, 10), new int2(0, 20) };
        var straightMiss = mr.AskFled(WayChooser.Code, false, 0f, 0f, 0f, 20f, true, 20f, F, out _, null);
        var polyHit = mr.AskFled(WayChooser.Code, false, 0f, 0f, 0f, 20f, true, 20f, F, out _, bendIn);
        Program.Check(!straightMiss.Skip && polyHit.Skip,
            "WM-F polyline route: L-shaped route bending into fled spot is blocked even when straight chord misses");

        var md = new AIWayMemory();
        md.NoteFlight(10f, 0f, CombatFleeCause.Unwinnable, 10f, F);
        var detourOut = new List<int2> { new int2(0, 0), new int2(0, 12), new int2(20, 12), new int2(20, 0) };
        var straightHit = md.AskFled(WayChooser.Code, false, 0f, 0f, 20f, 0f, true, 20f, F, out _, null);
        var polySafe = md.AskFled(WayChooser.Code, false, 0f, 0f, 20f, 0f, true, 20f, F, out _, detourOut);
        Program.Check(straightHit.Skip && !polySafe.Skip,
            "WM-F polyline route: L-shaped route detouring around fled spot is allowed even when straight chord crosses");

        // Standing inside fled spot (0,0) at (6,0): outward escape allowed, inward delve blocked
        var mi = new AIWayMemory();
        mi.NoteFlight(0f, 0f, CombatFleeCause.Unwinnable, 10f, F);
        var escapeRoute = new List<int2> { new int2(6, 0), new int2(8, 0), new int2(12, 0) };
        var delveRoute = new List<int2> { new int2(6, 0), new int2(2, 0), new int2(12, 0) };
        var escV = mi.AskFled(WayChooser.Code, false, 6f, 0f, 12f, 0f, true, 20f, F, out _, escapeRoute);
        var delveV = mi.AskFled(WayChooser.Code, false, 6f, 0f, 12f, 0f, true, 20f, F, out _, delveRoute);
        Program.Check(!escV.Skip && delveV.Skip,
            "WM-F inside fled spot: outward escape polyline allowed, inward-delving polyline blocked");

        // Multi-spot occlusion: open-gate spot A in front + deferred Unwinnable spot B behind -> Skip on B, A.GateWasOpen stays false
        var mm = new AIWayMemory();
        var spotA = mm.NoteFlight(10f, 0f, CombatFleeCause.Health, 10f, F);
        var spotB = mm.NoteFlight(20f, 0f, CombatFleeCause.Unwinnable, 12f, F);
        var vBoth = mm.AskFled(WayChooser.Code, false, 0f, 0f, 30f, 0f, true, 20f, F, out string whyBoth, null);
        Program.Check(vBoth.Skip && vBoth.Rec == spotB && whyBoth.StartsWith("미룸") && !spotA.Ev.Fled.GateWasOpen,
            $"WM-F multi-spot occlusion: open-gate A cannot hide deferred B (skip={vBoth.Skip}, recIsB={vBoth.Rec == spotB}, gateA={spotA.Ev.Fled.GateWasOpen})");
    }

    static void BlindFledZones()
    {
        var m = new AIWayMemory();
        m.NoteFlight(0f, 0f, CombatFleeCause.Unwinnable, 10f, F);
        m.NoteFlight(40f, 0f, CombatFleeCause.Health, 10f, F);
        m.LastGate = true;

        // Character outside both zones at (-20, 0): only deferred Unwinnable (0,0) is active; open-gate (40,0) is inactive
        var zOutside = m.ActiveFledZones(20f, -20f, 0f, false, F);
        // Character standing inside (0,0) pocket at (3, 0): (0,0) is omitted so escape frontier ends are NOT blocked by BlindAvoid
        var zInside = m.ActiveFledZones(20f, 3f, 0f, false, F);
        Program.Check(zOutside.Count == 1 && zOutside[0].x == 0f && zOutside[0].y == 0f && zOutside[0].r == F.Tiles && zInside.Count == 0,
            $"WM-F ActiveFledZones: outside={zOutside.Count}, inside={zInside.Count} (pocket escape preserved)");

        // Euclidean circle vs Chebyshev square: (8,0) inside, (6,6) dist=8.485 > 8 outside
        Program.Check(MoveBlindRules.FledCovered(8, 0, zOutside)
            && !MoveBlindRules.FledCovered(6, 6, zOutside)
            && MoveBlindRules.FledCovered(5, 5, zOutside),
            "WM-F MoveBlindRules.FledCovered: Euclidean circle boundary (8,0) inside, (6,6) outside, (5,5) inside");

        var ends = new List<(int x, int y, int novelty, int cost)>
        {
            (0, 0, 50, 2),    // inside fled zone -> skipped
            (6, 6, 40, 3),    // outside Euclidean circle -> kept
            (-25, 0, 30, 3),  // outside fled zone -> kept
        };
        var bp = new MoveRunParams { DigBlindMaxWalls = 8, DigBlindMaxWalkTiles = 30 };
        var q = MoveBlindRules.BuildQueue(ends, -20, 0, bp, null, false, 0f, 0f, -1f, 0, zOutside);
        var picked = new List<int>();
        for (int idx = q.Next(); idx >= 0; idx = q.Next()) picked.Add(idx);
        var rc = new MoveBlindRules.BlindRejectCounts();
        rc.Add(MoveBlindRules.BlindRejectKind.FledZone);
        rc.Add(MoveBlindRules.BlindRejectKind.FledZone);
        string note = MoveBlindRules.NoOfferNote(2, true, in rc);
        Program.Check(!picked.Contains(0) && picked.Contains(1) && picked.Contains(2)
            && rc.FledZone == 2 && rc.ReportedTotal == 2
            && note == "안 본 땅으로 파 나갈 길 없음(살핀 2곳: 도주 구역 차단 2곳)",
            $"WM-F BlindAvoid fledZones: picked=[{string.Join(",", picked)}], note='{note}'");
    }

    static void ActiveFledAvoidZonesAndTakeSaySpot()
    {
        // 1st flight: active when gateNow=false (radius Ceil(8)+1=9), inactive when gateNow=true
        var m1 = new AIWayMemory();
        var s1 = m1.NoteFlight(10.2f, -3.6f, CombatFleeCause.Health, 10f, F);
        var zClosed = m1.ActiveFledAvoidZones(15f, -10f, 0f, gateNow: false, F);
        var zOpen = m1.ActiveFledAvoidZones(15f, -10f, 0f, gateNow: true, F);
        Program.Check(zClosed.Length == 1 && zClosed[0].x == 10 && zClosed[0].y == -4 && zClosed[0].r == 9 && zOpen.Length == 0,
            $"WM-F ActiveFledAvoidZones 1st flight: closed={zClosed.Length} ({(zClosed.Length > 0 ? $"{zClosed[0].x},{zClosed[0].y},r={zClosed[0].r}" : "")}), open={zOpen.Length}");

        // Unwinnable defer while standing inside circle: still included so A* applies outward=0 / inward=200 penalty
        var mIn = new AIWayMemory();
        mIn.NoteFlight(0f, 0f, CombatFleeCause.Unwinnable, 10f, F);
        var zIn = mIn.ActiveFledAvoidZones(15f, 3f, 0f, gateNow: true, F);
        int penOut = zIn.Length > 0 ? AIWayRules.AvoidTilePenalty(zIn[0].x, zIn[0].y, zIn[0].r, 4, 0, 3f, 0f) : -1;
        int penIn = zIn.Length > 0 ? AIWayRules.AvoidTilePenalty(zIn[0].x, zIn[0].y, zIn[0].r, 2, 0, 3f, 0f) : -1;
        Program.Check(zIn.Length == 1 && zIn[0].x == 0 && zIn[0].y == 0 && zIn[0].r == 9 && penOut == 0 && penIn == AIWayRules.AvoidDetourCost,
            $"WM-F ActiveFledAvoidZones inside circle: zones={zIn.Length}, outward={penOut}, inward={penIn}");

        // TakeSay(out int spotId): returns -1 when empty, exact spot Id on 2nd flight, then clears
        string say0 = m1.TakeSay(out int id0);
        var s2 = m1.NoteFlight(10.2f, -3.6f, CombatFleeCause.Health, 25f, F);
        string say2 = m1.TakeSay(out int id2);
        string sayAfter = m1.TakeSay(out int idAfter);
        Program.Check(say0 == "" && id0 == -1 && s2 == s1 && say2.Contains("두 번째") && id2 == s1.Id && sayAfter == "" && idAfter == -1,
            $"WM-F TakeSay(out int spotId): empty=({id0}), 2nd=({id2}=={s1.Id}), cleared=({idAfter})");
    }
}
