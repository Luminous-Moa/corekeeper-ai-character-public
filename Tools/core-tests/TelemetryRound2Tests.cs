// TR2 — unit & wiring regression tests for combat/K1 telemetry fixes:
//   1. Prior escape preservation across noThreatHurt follow-up takeovers (CombatEpisode / CombatScriptState / AICombatFlee)
//   2. K1 code_no wait closure on Wait->Do and per-takeKey round persistence / putUnix=0 fallback scoping
//   3. Active DoT tick exclusion from enemy attribution & hit tally + confirmed ranged hitrec tracking (rangeHits)
//   4. Cannot-flee answer counter & unified maxFromTake tracking
using System;
using System.Collections.Generic;
using System.IO;

public static class TelemetryRound2Tests
{
    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    public static void Run()
    {
        Test1_NoThreatHurtPreservesEscape();
        Test2_K1WaitCloseAndRoundPersistence();
        Test3_DotAttributionAndRangeHits();
        Test4_RoundCountersAndWiring();
    }

    static void Test1_NoThreatHurtPreservesEscape()
    {
        var st = new CombatScriptState(1);
        var ep = new CombatEpisode();
        st.BeginFight(7, 100f);
        st.TakeOver(100f);
        bool opened1 = ep.Take(7, 42, 100f, 0f, 0f);
        bool beganFlight = ep.BeginFlight(102f, 1f, 0f, CombatFleeCause.Health, "Caveling");
        ep.Fled = true;
        bool endedFlight = ep.EndFlight(CombatFlightEnd.Escaped);
        st.EscapeEnd(108f, "어그로 풀림", hp: 80, hits: 1);
        bool rel1 = ep.Release("AI", CombatReleaseWhy.Escaped, out var ev1);

        // Follow-up noThreatHurt takeover in the same fight
        st.NoThreatOnly = true;
        st.TakeOver(113f);
        bool opened2 = ep.Take(7, -1, 113f, 12f, 0f, keepPriorEscape: st.NoThreatOnly);
        bool rel2 = ep.Release("AI", CombatReleaseWhy.ModeEnded, out var ev2);

        bool fled1 = AICombatFlee.RoundFled(true, ep, 7);
        bool escaped1 = AICombatFlee.RoundEscaped(true, ep, 7);
        int flights1 = AICombatFlee.RoundFlights(ep, 7);
        bool sfled1 = AICombatFlee.StretchFled(true, ep, 7);
        bool sescaped1 = AICombatFlee.StretchEscaped(true, ep, 7);
        bool outRel1 = AICombatDecide.OutcomeReleased(true, st.Released, st.ReleaseWhy, st.EndedByEscape, sescaped1, st.EscapeWhy, false, "", out string rwhy1);

        Program.Check(opened1 && beganFlight && endedFlight && rel1 && ev1.Fled && opened2 && rel2
            && !ev2.Fled
            && st.EndedByEscape && st.EscapeWhy == "어그로 풀림" && st.EscapeHp == 80 && st.EscapeHits == 1
            && fled1 && escaped1 && flights1 == 1 && sfled1 && sescaped1 && outRel1 && rwhy1 == "어그로 풀림",
            "TR2-1a noThreatHurt follow-up: Released.Fled stays false (no duplicate flee memory) while Round*/Stretch*/OutcomeReleased keep prior escape");

        // A second noThreatHurt takeover in the same fight still keeps prior escape counts
        st.NoThreatOnly = true;
        st.TakeOver(118f);
        bool opened3 = ep.Take(7, -1, 118f, 13f, 0f, keepPriorEscape: true);
        bool keptAcrossSecond = AICombatFlee.RoundFled(true, ep, 7)
            && AICombatFlee.RoundEscaped(true, ep, 7)
            && AICombatFlee.RoundFlights(ep, 7) == 1;

        // Real combat promotion while ep is open clears stretch-scoped Kept* and EndedByEscape while preserving fight-wide Round*
        st.NoThreatOnly = false;
        st.TakeOver(120f);
        bool openedPromote = ep.Take(7, 99, 120f, 14f, 0f, keepPriorEscape: false);
        bool clearedOnPromote = !openedPromote && !ep.KeptFled && !ep.KeptEscaped
            && ep.FoeId == 99
            && !st.EndedByEscape && st.EscapeWhy == "" && st.EscapeHp == -1 && st.EscapeHits == -1
            && !AICombatFlee.StretchFled(true, ep, 7) && !AICombatFlee.StretchEscaped(true, ep, 7)
            && AICombatFlee.RoundFled(true, ep, 7) && AICombatFlee.RoundEscaped(true, ep, 7) && AICombatFlee.RoundFlights(ep, 7) == 1;

        Program.Check(opened3 && keptAcrossSecond && clearedOnPromote,
            "TR2-1b real combat promotion updates FoeId, clears stretch-scoped Kept*/EndedByEscape, and keeps fight-wide Round*");

        // TR2-1c: Same-fight real re-engagement (#1) after escape (Claude#28 / Grok#35 / Grok#57 kill-after-escape & Grok#50 double-escape)
        var stR = new CombatScriptState(1);
        var epR = new CombatEpisode();
        stR.BeginFight(28, 100f);
        stR.HeldId = 77215;
        stR.TakeOver(100f);
        epR.Take(28, 77215, 100f, 0f, 0f);
        AICombatDecide.BeginEngageStretch(stR, 100f, 144, 0, "interim:fight", "");
        stR.LeaveRule = "new-foe-one-hit-down:leave";
        stR.EngageLeaveRule = stR.LeaveRule;
        epR.BeginFlight(104f, 0f, 0f, CombatFleeCause.Unwinnable, "CavelingBrute");
        epR.Fled = true;
        epR.EndFlight(CombatFlightEnd.Escaped);
        stR.EscapeEnd(114f, "달아남: 적 반대쪽 열린 칸 도착", hp: 144, hits: 0);
        epR.Release("Claude", CombatReleaseWhy.Escaped, out var evR0);

        // Close stretch #0 before starting stretch #1 (real re-engage)
        bool s0Fled = AICombatFlee.StretchFled(true, epR, 28);
        bool s0Esc = AICombatFlee.StretchEscaped(true, epR, 28);
        bool s0Rel = AICombatDecide.OutcomeReleased(true, stR.Released, stR.ReleaseWhy, stR.EndedByEscape, s0Esc, stR.EscapeWhy, false, "", out string s0Why);
        AICombatDecide.CloseEngageStretch(stR, closingPrior: true, true, -1f, 100f, 144, 0, downed: false, s0Fled, s0Esc, s0Rel, s0Why, out string keyR0, out string jsonR0);

        stR.NoThreatOnly = false;
        stR.TakeOver(115f);
        bool openedR1 = epR.Take(28, 77215, 115f, 40f, 0f, keepPriorEscape: false);
        AICombatDecide.BeginEngageStretch(stR, 115f, 144, 0, "one-swing:fight", "");
        stR.KilledAt = 117f;
        stR.EngageKilledAt = 117f;
        epR.Release("Claude", CombatReleaseWhy.AllKilled, out var evR1);

        bool roundFledR1 = AICombatFlee.RoundFled(true, epR, 28);
        bool roundEscR1 = AICombatFlee.RoundEscaped(true, epR, 28);
        int roundFlightsR1 = AICombatFlee.RoundFlights(epR, 28);
        bool stretchFledR1 = AICombatFlee.StretchFled(true, epR, 28);
        bool stretchEscR1 = AICombatFlee.StretchEscaped(true, epR, 28);
        bool outRelR1 = AICombatDecide.OutcomeReleased(true, stR.Released, stR.ReleaseWhy, stR.EndedByEscape, stretchEscR1, stR.EscapeWhy, false, "", out string outWhyR1);

        // 3rd stretch (#2) after non-fleeing #1: closing #1 must not inherit #0's escape
        AICombatDecide.CloseEngageStretch(stR, closingPrior: true, true, -1f, 100f, 144, 0, downed: false, stretchFledR1, stretchEscR1, outRelR1, outWhyR1, out string keyR1, out string jsonR1);
        stR.TakeOver(118f);
        epR.Take(28, 77215, 118f, 41f, 0f, keepPriorEscape: false);
        epR.BeginFlight(119f, 41f, 0f, CombatFleeCause.Health, "Caveling");
        epR.Fled = true;
        epR.EndFlight(CombatFlightEnd.Escaped);
        stR.EscapeEnd(121f, "달아남: 쫓는 적이 10칸 밖 2초", hp: 129, hits: 0);
        epR.Release("Claude", CombatReleaseWhy.Escaped, out var evR2);

        int roundFlightsR2 = AICombatFlee.RoundFlights(epR, 28);
        bool stretchEscR2 = AICombatFlee.StretchEscaped(true, epR, 28);
        bool outRelR2 = AICombatDecide.OutcomeReleased(true, stR.Released, stR.ReleaseWhy, stR.EndedByEscape, stretchEscR2, stR.EscapeWhy, false, "", out string outWhyR2);

        // New fight (#29) resets fight-wide escape totals completely
        epR.Take(29, 99999, 200f, 0f, 0f, keepPriorEscape: false);
        bool resetNewFight = !AICombatFlee.RoundFled(true, epR, 29)
            && !AICombatFlee.RoundEscaped(true, epR, 29)
            && AICombatFlee.RoundFlights(epR, 29) == 0
            && !AICombatFlee.StretchFled(true, epR, 29)
            && !AICombatFlee.StretchEscaped(true, epR, 29);

        Program.Check(evR0.Fled && s0Fled && s0Esc && s0Rel && jsonR0.Contains("\"fled\":true,\"escaped\":true")
            && openedR1 && !evR1.Fled
            && roundFledR1 && roundEscR1 && roundFlightsR1 == 1
            && !stretchFledR1 && !stretchEscR1 && !outRelR1 && outWhyR1 == ""
            && keyR0 == "engage:e77215:28" && keyR1 == "engage:e77215:28#1" && jsonR1.Contains("\"fled\":false,\"escaped\":false")
            && evR2.Fled && roundFlightsR2 == 2 && stretchEscR2 && outRelR2 && outWhyR2 == "달아남: 쫓는 적이 10칸 밖 2초"
            && resetNewFight,
            "TR2-1c same-fight re-engagement keeps fight-wide Round* (1->2 flights) while keeping Stretch*/OutcomeReleased/yesno/CombatReleased per-stretch and resetting on new fight");
    }

    static void Test2_K1WaitCloseAndRoundPersistence()
    {
        var st = new K1State();
        var waitSc = new K1Screen { Verdict = K1Verdict.Wait, Why = "적 있음" };
        var doSc = new K1Screen { Verdict = K1Verdict.Do, Why = "남은 60초 >= 2x3초" };
        var noted = new List<(bool yes, string why)>();
        var closed = new List<(string key, float waited)>();

        var a1 = K1Flow.Next(st, "T1", waitSc, "K1|T1#0|c#1", 0, 10f, (y, w) => noted.Add((y, w)), (k, w) => closed.Add((k, w)), out _);
        bool shouldCloseSameKeyDo = K1Flow.ShouldCloseWait(st, "K1|T1#0|c#1", doSc, 0);
        bool shouldNotCloseAtCap = K1Flow.ShouldCloseWait(st, "K1|T1#0|c#1", doSc, K1Params.MaxInterleavesPerTake);
        var a2 = K1Flow.Next(st, "T1", doSc, "K1|T1#0|c#1", 0, 14f, (y, w) => noted.Add((y, w)), (k, w) => closed.Add((k, w)), out _);

        Program.Check(a1 == K1Act.Wait && shouldCloseSameKeyDo && !shouldNotCloseAtCap && a2 == K1Act.Do
            && closed.Count == 1 && closed[0].key == "K1|T1#0|c#1" && Math.Abs(closed[0].waited - 4f) < 1e-4f
            && noted.Count == 2 && !noted[0].yes && noted[1].yes && st.WaitKey == null,
            "TR2-2a K1Flow.Next Wait->Do on same key closes prior code_no wait before recording Do");

        // CloseWait advances Round and preserves next round per takeKey across switches
        var st2 = new K1State();
        st2.Reset("station:TableSaw@5,-2|WoodPlank|0:llm:1");
        int r0 = st2.Round;
        K1Flow.Next(st2, "station:TableSaw@5,-2|WoodPlank|0:llm:1", waitSc, "K1|A#0|-", 0, 20f, null, null, out _);
        string ck = st2.CloseWait(26f, out float cw);
        int rAfterClose = st2.Round;
        st2.Reset("station:Furnace@1,1|CopperBar|100");
        int rOther = st2.Round;
        st2.Reset("station:TableSaw@5,-2|WoodPlank|0:llm:1");
        int rRevisit = st2.Round;
        st2.AdvanceRound();
        st2.Reset("station:Furnace@1,1|CopperBar|100");
        st2.Reset("station:TableSaw@5,-2|WoodPlank|0:llm:1");
        int rRevisit2 = st2.Round;

        Program.Check(r0 == 0 && ck == "K1|A#0|-" && Math.Abs(cw - 6f) < 1e-4f
            && rAfterClose == 1 && rOther == 0 && rRevisit == 1 && rRevisit2 == 2,
            "TR2-2b K1State.CloseWait/AdvanceRound persist per-takeKey round across takeKey switches (no #0 key reuse)");

        // AIPlanSmeltWait.TakeKey fallbackScope overload
        string tkZeroScoped = AIPlanSmeltWait.TakeKey("station:TableSaw@5,-2", "WoodPlank", 0, "llm:7");
        string tkZeroNoScope = AIPlanSmeltWait.TakeKey("station:TableSaw@5,-2", "WoodPlank", 0, null);
        string tkPut = AIPlanSmeltWait.TakeKey("station:Furnace@1,1", "CopperBar", 12345, "llm:7");
        string tkPut3 = AIPlanSmeltWait.TakeKey("station:Furnace@1,1", "CopperBar", 12345);

        Program.Check(tkZeroScoped == "station:TableSaw@5,-2|WoodPlank|0:llm:7"
            && tkZeroNoScope == "station:TableSaw@5,-2|WoodPlank|0"
            && tkPut == tkPut3 && tkPut == "station:Furnace@1,1|CopperBar|12345",
            "TR2-2c AIPlanSmeltWait.TakeKey scopes putUnix=0 by fallbackScope and preserves putUnix>0 format");
    }

    static void Test3_DotAttributionAndRangeHits()
    {
        // 3A: AIDownCause.MatchesDotTick / IsDotDrop / Classify
        Program.Check(AIDownCause.MatchesDotTick(13, 13f) && AIDownCause.MatchesDotTick(26, 13f)
            && AIDownCause.MatchesDotTick(12, 13f) && AIDownCause.MatchesDotTick(14, 13f)
            && !AIDownCause.MatchesDotTick(1, 13f) && !AIDownCause.MatchesDotTick(35, 13f) && !AIDownCause.MatchesDotTick(5, 13f)
            && !AIDownCause.MatchesDotTick(13, 0f) && !AIDownCause.MatchesDotTick(0, 13f),
            "TR2-3a AIDownCause.MatchesDotTick matches 1-2 ticks (+-1) and rejects non-ticks including stray 1-hp drops");

        var evBurnNear = new HurtEvidence { FoeName = "Caveling", FoeDist = 1.0f, DotValue = 13f };
        evBurnNear.Dots.Add("Burning(값 13)");
        var hBurn = AIDownCause.Classify(evBurnNear, 10f, 13, 100, 87);
        var hMeleeBig = AIDownCause.Classify(evBurnNear, 10f, 35, 100, 65);

        var evGameAtt = new HurtEvidence
        {
            FoeName = "Caveling", FoeDist = 1.0f, DotValue = 13f,
            DamageTick = 500, PrevDamageTick = 480, ServerTick = 502,
        };
        evGameAtt.Dots.Add("Burning(값 13)");
        evGameAtt.Attackers.Add(new RecentAttacker { Tick = 500, Kind = "enemy", Name = "Caveling", Dist = 1.0f });
        var hGame = AIDownCause.Classify(evGameAtt, 10f, 13, 100, 87);

        // Live burn tick pattern: DamageTickNew == true with only older attacker slot (GameAttacker == null) and nearby enemy
        var evLiveBurn = new HurtEvidence
        {
            FoeName = "Caveling", FoeDist = 1.0f, DotValue = 13f,
            DamageTick = 520, PrevDamageTick = 500, ServerTick = 522,
        };
        evLiveBurn.Dots.Add("Burning(값 13)");
        evLiveBurn.Attackers.Add(new RecentAttacker { Tick = 500, Kind = "enemy", Name = "Caveling", Dist = 1.0f });
        var hLiveBurn = AIDownCause.Classify(evLiveBurn, 10.5f, 13, 100, 87);

        // Stale DamageTick + nearby enemy + non-tick drop (20) must stay targets_me, while no-foe resisted drop (10) is dot
        var evStaleNearNonTick = new HurtEvidence
        {
            FoeName = "Caveling", FoeDist = 1.0f, DotValue = 13f,
            DamageTick = 500, PrevDamageTick = 500, ServerTick = 520,
        };
        evStaleNearNonTick.Dots.Add("Burning(값 13)");
        evStaleNearNonTick.Attackers.Add(new RecentAttacker { Tick = 500, Kind = "enemy", Name = "Caveling", Dist = 1.0f });
        var hStaleNonTick = AIDownCause.Classify(evStaleNearNonTick, 11f, 20, 87, 67);

        var evStaleNoFoe = new HurtEvidence
        {
            DotValue = 13f,
            DamageTick = 500, PrevDamageTick = 500, ServerTick = 520,
        };
        evStaleNoFoe.Dots.Add("Burning(값 13)");
        var hStaleDot = AIDownCause.Classify(evStaleNoFoe, 11f, 10, 87, 77);

        Program.Check(hBurn.Kind == "dot" && hBurn.Name == "Burning" && hBurn.Src == "condition"
            && hLiveBurn.Kind == "dot" && hLiveBurn.Name == "Burning" && hLiveBurn.Src == "condition"
            && hMeleeBig.Kind == "enemy" && hMeleeBig.Name == "Caveling" && hMeleeBig.Src == "targets_me"
            && hStaleNonTick.Kind == "enemy" && hStaleNonTick.Name == "Caveling" && hStaleNonTick.Src == "targets_me"
            && hGame.Kind == "enemy" && hGame.Name == "Caveling" && hGame.Src == "game_attacker"
            && hStaleDot.Kind == "dot" && hStaleDot.Name == "Burning" && hStaleDot.Src == "condition",
            "TR2-3b AIDownCause.Classify attributes DoT ticks (including DamageTickNew=true/GameAttacker=null) before targets_me while preserving game_attacker and non-tick melee hits");

        // 3A: CombatMeasure.Frame excludes unrecorded DoT tick while keeping recorded enemy -13 hit
        var cmDot = new CombatMeasure();
        cmDot.Frame(new CombatMeSample { T = 1.0, Tick = 20, TickRate = 20f, Hp = 100, HpIsHit = false, X = 0f, Y = 0f },
            new List<CombatFoeSample> { new CombatFoeSample { Id = 7, Name = "Caveling", Phase = 1, PhaseLeft = 0.2f, Anticipation = 0.35f, AttackLen = 0.35f, X = 1.1f, Y = 0f, Zone = 2.9f, RecTick = 10 } });
        cmDot.Frame(new CombatMeSample { T = 1.2, Tick = 24, TickRate = 20f, Hp = 87, HpIsHit = true, X = 0f, Y = 0f, DotTick = 13 },
            new List<CombatFoeSample> { new CombatFoeSample { Id = 7, Name = "Caveling", Phase = 2, PhaseLeft = 0.3f, Anticipation = 0.35f, AttackLen = 0.35f, X = 1.0f, Y = 0f, Zone = 2.9f, RecTick = 10 } });
        bool dotExcluded = cmDot.HitsCounted == 0 && cmDot.LastHitFoe == -1 && cmDot.FrameRecHits.Count == 0
            && cmDot.Lines.Exists(l => l.Contains("src=dot dotTick=13"));

        var cmRec = new CombatMeasure();
        cmRec.Frame(new CombatMeSample { T = 1.0, Tick = 20, TickRate = 20f, Hp = 100, HpIsHit = false, X = 0f, Y = 0f },
            new List<CombatFoeSample> { new CombatFoeSample { Id = 7, Name = "Caveling", Phase = 1, PhaseLeft = 0.2f, Anticipation = 0.35f, AttackLen = 0.35f, X = 1.1f, Y = 0f, Zone = 2.9f, RecTick = 10 } });
        cmRec.Frame(new CombatMeSample { T = 1.2, Tick = 24, TickRate = 20f, Hp = 87, HpIsHit = true, X = 0f, Y = 0f, DotTick = 13 },
            new List<CombatFoeSample> { new CombatFoeSample { Id = 7, Name = "Caveling", Phase = 2, PhaseLeft = 0.3f, Anticipation = 0.35f, AttackLen = 0.35f, X = 1.0f, Y = 0f, Zone = 2.9f, RecTick = 24 } });
        bool recKept = cmRec.HitsCounted == 1 && cmRec.LastHitFoe == 7
            && cmRec.FrameRecHits.Count == 1 && cmRec.FrameRecHits[0].foeId == 7 && cmRec.FrameRecHits[0].tick == 24;

        Program.Check(dotExcluded && recKept,
            "TR2-3c CombatMeasure.Frame excludes unrecorded -13 DoT tick (src=dot, HitsCounted=0) and counts game-recorded -13 hit with FrameRecHits");

        // 3B: AICombatRange.ShotHit confirmedShooter / otherAttacker & IsRangedRecHit
        bool confOtherMelee = AICombatRange.ShotHit(10, false, 0.01f, 0.25f, otherMelee: true, burning: true, dotTick: 13, hitDrop: 20, out string wConf, confirmedShooter: true);
        bool otherSkip = !AICombatRange.ShotHit(76, true, 0.30f, 0.20f, otherMelee: false, burning: false, dotTick: 13, hitDrop: 20, out string wOther, confirmedShooter: false, otherAttacker: true);
        bool rangedShotRec = AICombatRange.IsRangedRecHit(true, true, 1.0f, 2.5f, 2);
        bool rangedDistRec = AICombatRange.IsRangedRecHit(true, false, 5.0f, 2.5f, 0);
        bool meleeCloseNotRanged = !AICombatRange.IsRangedRecHit(true, false, 2.0f, 2.5f, 0)
            && !AICombatRange.IsRangedRecHit(true, false, 5.0f, 2.5f, 2)
            && !AICombatRange.IsRangedRecHit(false, true, 5.0f, 2.5f, 0);

        Program.Check(confOtherMelee && wConf == "" && otherSkip && wOther == "other"
            && rangedShotRec && rangedDistRec && meleeCloseNotRanged,
            "TR2-3d AICombatRange.ShotHit handles confirmedShooter and otherAttacker; IsRangedRecHit distinguishes ranged shots from melee hits");

        // 3B: CombatScriptState QueueRangeRecHit / ClaimRangeRecHit / FlushPendingRangeRecHits
        var st = new CombatScriptState(2);
        st.BeginFight(3, 10f);
        st.QueueRangeRecHit(101, 500, 12.0f, 0f, 0f);
        st.QueueRangeRecHit(101, 500, 12.0f, 0f, 0f);   // duplicate ignored
        st.QueueRangeRecHit(202, 505, 12.5f, 0f, 0f);   // untracked second shooter
        bool staleNotClaimed = !st.ClaimRangeRecHit(101, 15.0f, out _, out _, out _, out _);   // later shot must not steal an older untracked hit
        bool claimed = st.ClaimRangeRecHit(101, 11.95f, out long claimedTick, out _, out _, out _) && claimedTick == 500;
        bool claimAgain = st.ClaimRangeRecHit(101, 11.95f, out _, out _, out _, out _);
        st.QueueRangeRecHit(101, 500, 12.0f, 0f, 0f);   // already in RangeRecTicks: ignored
        st.RangeShots = 1;
        st.RangeHits = 1;                // tracked shot accounted via RangeEndLine
        int flushed = st.FlushPendingRangeRecHits();
        int flushedAgain = st.FlushPendingRangeRecHits();
        bool tallyOk = staleNotClaimed && claimed && !claimAgain && flushed == 1 && flushedAgain == 0
            && st.RangeHits == 2 && st.RangeShots == 2;
        st.BeginFight(4, 20f);
        bool resetOk = st.RangeRecTicks.Count == 0 && st.PendingRangeRecHits.Count == 0 && st.RangeHits == 0 && st.RangeShots == 0;

        Program.Check(tallyOk && resetOk,
            "TR2-3e CombatScriptState tracks claimed vs flushed ranged hitrecs without duplication and resets on BeginFight");

        // 3B multi-shooter double-count guard: tracking shooter A while shooter B lands one hit -> rangeHits=1; both A and B hit -> rangeHits=2
        var stOne = new CombatScriptState(5);
        stOne.BeginFight(10, 10f);
        stOne.QueueRangeRecHit(55562, 700, 12.0f, 0f, 0f);   // shooter B hit while tracking shooter A (44101)
        bool aClaimed = stOne.ClaimRangeRecHit(44101, 11.5f, out _, out _, out _, out _);
        bool aHeuristic = AICombatRange.ShotHit(76, true, 0.30f, 0.20f, false, false, 13, 20, out _, confirmedShooter: aClaimed, otherAttacker: true);
        stOne.RangeShots = 1;
        if (aHeuristic) stOne.RangeHits++;
        stOne.FlushPendingRangeRecHits();

        var stTwo = new CombatScriptState(6);
        stTwo.BeginFight(11, 10f);
        stTwo.QueueRangeRecHit(44101, 710, 12.0f, 0f, 0f);   // shooter A hit (claimed by tracked shot)
        stTwo.QueueRangeRecHit(55562, 715, 12.5f, 0f, 0f);   // shooter B hit (untracked, flushed at end)
        bool a2Claimed = stTwo.ClaimRangeRecHit(44101, 11.5f, out _, out _, out _, out _);
        bool a2Hit = AICombatRange.ShotHit(76, true, 0.30f, 0.20f, false, false, 13, 20, out _, confirmedShooter: a2Claimed, otherAttacker: false);
        stTwo.RangeShots = 1;
        if (a2Hit) stTwo.RangeHits++;
        stTwo.FlushPendingRangeRecHits();

        Program.Check(!aClaimed && !aHeuristic && stOne.RangeHits == 1 && stOne.RangeShots == 2
            && a2Claimed && a2Hit && stTwo.RangeHits == 2 && stTwo.RangeShots == 2,
            $"TR2-3f multi-shooter tally: single hit by untracked shooter B yields rangeHits={stOne.RangeHits} rangeShots={stOne.RangeShots} (no double-count); distinct hits by A+B yield rangeHits={stTwo.RangeHits}");
    }

    static void Test4_RoundCountersAndWiring()
    {
        // 4B: UpdateMaxFromTake
        var st = new CombatScriptState(3);
        st.BeginFight(9, 1f);
        st.TakeX = 10f; st.TakeY = 20f;
        st.UpdateMaxFromTake(15f, 20f);
        float beforeTake = st.MaxFromTake;
        st.TakeOver(2f);
        st.UpdateMaxFromTake(13f, 24f);   // distance 5
        float after5 = st.MaxFromTake;
        st.UpdateMaxFromTake(11f, 20f);   // distance 1 (must not shrink)
        float after1 = st.MaxFromTake;
        st.UpdateMaxFromTake(10f, 32f);   // distance 12
        float after12 = st.MaxFromTake;

        Program.Check(beforeTake == 0f && Math.Abs(after5 - 5f) < 1e-4f
            && Math.Abs(after1 - 5f) < 1e-4f && Math.Abs(after12 - 12f) < 1e-4f,
            "TR2-4a CombatScriptState.UpdateMaxFromTake ignores TookAt<0 and tracks monotonic max distance after takeover");

        // Minimal Unity ECS / AIBrain wiring checks for paths not executable in pure core-tests
        string rangeSrc = Src("AICombatScriptSkill.Range.cs");
        string brainSrc = Src("AIBrain.CombatScript.cs");
        string senseSrc = Src("AICombatSense.cs");
        string vitalsSrc = Src("AIVitals.Facts.cs");
        string craftAskSrc = Src("AIPlanner.CraftAsk.cs");

        bool ecsDotRangeWired = vitalsSrc.Contains("internal static int MaxActiveDotValue(")
            && senseSrc.Contains("st.ActiveDotTick = st.HurtNow ? AIVitals.MaxActiveDotValue(em, player) : 0;")
            && senseSrc.Contains("f.RecIsShot = latestShot;")
            && rangeSrc.Contains("otherAttacker: otherRecHit")
            && brainSrc.Contains("bool actualHurt = sense.Drop > 0 || (sense.HurtNow && sense.Hp <= 0);")
            && brainSrc.Contains("openSkill.FlushRangeNow(now);")
            && brainSrc.Contains("if (newFight) { AICombatSense.NewStretch(sense, now); st.BeginFight(AICombatChoices.N, now);");

        bool brainK1Wired = brainSrc.Contains("keepPriorEscape: st.NoThreatOnly")
            && craftAskSrc.Contains("K1Flow.ShouldCloseWait(st, key, sc, S.Plan.Interleaves(take))")
            && craftAskSrc.Contains("AISmelt.TakeWaitNow(server, player, out takeKey, out left, out output, out station, S.Plan.Source)");

        Program.Check(ecsDotRangeWired && brainK1Wired,
            $"TR2-4b Unity/AIBrain wiring: ecsDotRange={ecsDotRangeWired} brainK1={brainK1Wired}");
    }
}
