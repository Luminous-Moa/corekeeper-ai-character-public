// P1a (2026-11-22; 전투 전종 설계 개정 2 — design.md 3.5.1, 6.1, 8.1; review-1 B1~B4, review-2 R2-*): the health leave of EVERY
// fight. Called from the CSF / CHO / CSE / CSW groups (their names on the lines):
//   CSF  the one hit's sources ①~⑥ (field and the kind's largest record damage, the level estimate, no 'half my max health'), the
//        leave rule of a fight the script does not hold (the worst one hit, 31 / 32 at the red slime), the read-only swings left;
//        the hook: a held fight's leave check → the heavy observation → taken to run away before the safety valve (B1); a released
//        one lifted (R2-I1); not for "not yet" and once a second per fight (R2-S2)
//   CHO  the 'cannot flee' answer table (never a release, R2-B1 · R2-I4), the boss's flight, the fleerest answers of every
//        category; 3050 → ① and 3180 → ⑦a (I8a)
//   CSE  an escape is the stretch's end (not a release; one Released(Escaped)), the third flight from one enemy within 60 s →
//        RetreatToEnd (R2-I3), the first look after an escape judges the leave first, the retreat holds to its point (R2-S5)
//   CSW  the leave's take drops nothing of the retake wait, a FleeOrder alone is not held by a refusal (R2-S4), FleeCannot
//        does not release a health leave, the eat's 0.2 s
using System;
using System.Collections.Generic;
using System.IO;

public static class CombatP1aTests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
    static string Code(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"//[^\n]*", "");

    // the hook with a scripted heavy observation
    internal sealed class LFake
    {
        public readonly CombatScriptState St = new CombatScriptState(11);
        public CombatScriptParams Pm = new CombatScriptParams();
        public bool FightOn = true; public int FightN = 1;
        public CombatSafety Safety = CombatSafety.Ok; public int Threats = 1, Mine = 1; public CombatFightCategory Cat = CombatFightCategory.Melee1;
        public bool Leave; public CombatHandAnswer LeaveAnswer = CombatHandAnswer.Flee; public bool Boss, Retreat;
        public bool Pass, Flee, FleeHealth, NoMelee;
        public int Observes; public bool LastAsk;
        public CombatHookOut Run(CombatHookIn i) => AICombatScript.Hook(i, St, Pm, taking =>
        {
            Observes++; LastAsk = St.LeaveAsk;
            // the brain's observation judges the leave only for a fight about to be taken (CombatScriptLeave)
            bool lv = taking && Leave && Safety != CombatSafety.NotYet;
            return new CombatObserved { FightOn = FightOn, FightN = FightN, Threats = Threats, Mine = Mine, Safety = Safety, SafetyWhy = "why", Category = Cat, NoMelee = NoMelee, Pass = Pass, Flee = Flee, FleeHealth = FleeHealth,
                LeaveNow = lv, LeaveWhy = Boss ? "보스" : "이탈 규칙", LeaveBoss = Boss, LeaveAnswer = LeaveAnswer, RetreatToEnd = Retreat };
        }, () => FightOn, () => false);
        public CombatHookIn In(float now, bool leave = false, bool mine = false, bool ev = false, bool busy = false, bool dodging = false)
            => new CombatHookIn { SwitchOn = true, Supported = true, FightOn = FightOn, FightN = FightN, SkillMine = mine, Event = ev, Candidate = true, LightThreat = true, Now = now, LeaveNow = leave, ModelBusy = busy, TargetFlip = ev, Dodging = dodging };
    }

    static CombatThreatInfo FromFacts(int id, string name, bool commit = false)
    {
        AIGameFacts.Monster(id, 0, out var gm);
        var kinds = gm != null ? gm.attacks.ConvertAll(a => a.kind) : new List<string>();
        return new CombatThreatInfo { Name = name, Known = true, Melee = kinds.Contains("melee"), Jump = kinds.Contains("jump"), Range = kinds.Contains("range"), Charge = kinds.Contains("charge"), Boss = gm != null && gm.isBoss == true,
            Facts = gm != null ? GameFactsHit.Found : GameFactsHit.None, OtherAttacks = AICombatScript.OtherAttacks(kinds), CommitKnown = commit && AICombatCommit.Takes(name) };
    }

    // ======================================================================================== CSF
    public static void RunCSF()
    {
        var P = new CombatScriptParams();
        var me0 = new CombatMyEffects { Armor = 0, Read = true };
        var me34 = new CombatMyEffects { Armor = 34, Read = true };
        // ③ the field and the kind's record damage — the larger; the Caveling's 102 = 102 is unchanged (I8 regression)
        var cav = AICombatFacts.Taken(new CombatTakenIn { Field = 102, Data = 102, KindData = 102, KindDataKind = "melee", Me = me34, MyMaxHp = 170 }, P);
        Program.Check(cav.Base == 102 && cav.BaseSrc == "field" && cav.OneHit == 83 && cav.Src == "calc", $"CSF P1a ③: the Caveling 3050 — field 102 = record 102: base 102 (field), one hit 83 with armour 34 as before ({cav.BaseSrc} {cav.OneHit})");
        var sham = AICombatFacts.Taken(new CombatTakenIn { Field = 77, Data = 77, KindData = 102, KindDataKind = "range", Me = me0 }, P);
        Program.Check(sham.Base == 102 && sham.BaseSrc == "data:range", $"CSF P1a ③ (R2-I2): a melee + ranged kind (Shaman: field 77, range 102) does not stop at its melee field — 102 data:range ({sham.Base} {sham.BaseSrc})");
        // the game facts: the kind's largest damage over the attacks that hit a player
        AIGameFacts.Monster(3008, 0, out var red); AIGameFacts.Monster(3050, 0, out var cv); AIGameFacts.Monster(3051, 0, out var sh); AIGameFacts.Monster(3180, 0, out var br);
        int redD = AICombatFacts.KindOneHit(red, out string redK), cvD = AICombatFacts.KindOneHit(cv, out string cvK), shD = AICombatFacts.KindOneHit(sh, out string shK), brD = AICombatFacts.KindOneHit(br, out string brK);
        Program.Check(redD == 29 && redK == "jump" && cvD == 102 && cvK == "melee", $"CSF P1a ③ (B3): the record's largest damage — red slime 3008 {redD} {redK} (jump 29), Caveling 3050 {cvD} {cvK}");
        Program.Check(shD == 102 && shK == "range", $"CSF P1a ③: Shaman 3051 — {shD} {shK} (the range attack's 102, not the melee 77)");
        Program.Check(brK == "charge" && brD > 0, $"CSF P1a: the brute's record charge damage ({brD} {brK})");
        var redT = AICombatFacts.Taken(new CombatTakenIn { Field = -1, KindData = redD, KindDataKind = redK, Me = me0 }, P);
        Program.Check(redT.Base == 29 && redT.BaseSrc == "data:jump" && redT.Max == 31 && redT.OneHit == 31, $"CSF P1a: the red slime's one hit — data:jump 29, counted at the spread's high end 31 ({redT.BaseSrc} {redT.OneHit})");
        // ② the charge body's window value (as before: the same numbers as the old 'data' row)
        var brNew = AICombatFacts.Taken(new CombatTakenIn { Field = -1, Data = 58, KindData = 58, KindDataKind = "charge", CapWindow = true, Me = new CombatMyEffects { Armor = 35, Read = true } }, P);
        var brOld = AICombatFacts.Taken(new CombatTakenIn { Field = -1, Data = 58, Me = new CombatMyEffects { Armor = 35, Read = true } }, P);
        Program.Check(brNew.BaseSrc == "charge-window" && brNew.Base == 58 && brNew.Min == brOld.Min && brNew.Max == brOld.Max && brNew.OneHit == brOld.OneHit, $"CSF P1a ② (I8 regression): MushroomBrute — the charge window's value, the same one hit as before ({brNew.OneHit} = {brOld.OneHit})");
        // ④ ⑤ ⑥ the estimates; no 'half my max health'
        Program.Check(AICombatFacts.LevelEstimate(1, P) == 20 && AICombatFacts.LevelEstimate(10, P) == (int)Math.Round(Math.Pow(10, 1.15) * 13 * 1.5, MidpointRounding.ToEven) && AICombatFacts.LevelEstimate(0, P) == 20,
            $"CSF P1a ④: the level estimate round(max(1, L^1.15) × 13 × 1.5) — L1 {AICombatFacts.LevelEstimate(1, P)}, L10 {AICombatFacts.LevelEstimate(10, P)}");
        var e4 = AICombatFacts.Taken(new CombatTakenIn { Field = -1, Level = 10, NearData = 300, MyGearLevel = 5, Me = me0, MyMaxHp = 1000 }, P);
        var e5 = AICombatFacts.Taken(new CombatTakenIn { Field = -1, NearData = 300, MyGearLevel = 5, Me = me0, MyMaxHp = 1000 }, P);
        var e6 = AICombatFacts.Taken(new CombatTakenIn { Field = -1, MyGearLevel = 5, Me = me0, MyMaxHp = 1000 }, P);
        var e6b = AICombatFacts.Taken(new CombatTakenIn { Field = -1, MyGearLevel = 5, Me = me0, MyMaxHp = 10 }, P);
        Program.Check(e4.BaseSrc == "estimate:level10" && e4.Base == AICombatFacts.LevelEstimate(10, P) && e5.BaseSrc == "estimate:near" && e5.Base == 300 && e6.BaseSrc == "estimate:mygear5" && e6.Base == AICombatFacts.LevelEstimate(5, P) && e6.OneHit == e6b.OneHit,
            $"CSF P1a ④ ⑤ ⑥: the enemy's level, else the known kinds near, else my weapon's level — never my max health ({e4.BaseSrc} / {e5.BaseSrc} / {e6.BaseSrc})");
        // ① seen first (the seen rule as before)
        var sn = AICombatFacts.Taken(new CombatTakenIn { Field = -1, Level = 3, Me = me0, SeenMax = 200 }, P);
        Program.Check(sn.Src == "seen" && AICombatFacts.SrcWord(sn) == "seen" && sn.OneHit == AICombatFacts.SeenHigh(200), $"CSF P1a ①: a hit seen this fight far from the estimate counts (taken src=seen, {sn.OneHit})");
        Program.Check(!Code(Src("Core/AICombatFacts.cs")).Contains("half max") && !Code(Src("Core/AICombatScript.cs")).Contains("UnknownHitShareOfMax"), "CSF P1a: the 'half my max health' branch is gone (code and number)");

        // ---- the leave rule (3.5.1-1): one hit can down me AND the target more than 2 swings from dead
        Program.Check(AICombatDecide.HeldLeave(1, 3, P).Rule == "one-hit-down" && AICombatDecide.HeldLeave(1, 3, P).Health && !AICombatDecide.HeldLeave(1, 2, P).Decided && !AICombatDecide.HeldLeave(2, 9, P).Decided && !AICombatDecide.HeldLeave(1, 1, P).Decided && AICombatDecide.HeldLeave(1, int.MaxValue, P).Decided,
            "CSF P1a: the held fight's leave = EscapeRule's one-hit-down row (hitsICanTake ≤ 1 and > 2 swings left; one swing left stays; no weapon = int.MaxValue leaves)");
        // the worst one hit of several, not their sum (사용자 결정 D3): two red slimes, armour 0 — one hit 31
        var hits = new List<int> { redT.OneHit, redT.OneHit };
        int w = AICombatDecide.WorstIndex(hits);
        Program.Check(w == 0 && AICombatFacts.HitsICanTake(100, hits[w]) == 4 && !AICombatDecide.HeldLeave(AICombatFacts.HitsICanTake(100, hits[w]), 5, P).Decided
            && AICombatDecide.HeldLeave(AICombatFacts.HitsICanTake(31, hits[w]), 5, P).Decided && !AICombatDecide.HeldLeave(AICombatFacts.HitsICanTake(32, hits[w]), 5, P).Decided,
            "CSF P1a (B4): two red slimes at full health (100) — the worst one hit 31, 4 hits: no leave; at 31 health it leaves, at 32 it does not");
        Program.Check(AICombatDecide.WorstIndex(new List<int> { 21, 31, 0 }) == 1 && AICombatDecide.WorstIndex(new List<int>()) == -1, "CSF P1a: the worst threat is the largest one hit");
        // the read-only swings left (B1-d)
        var arms = new List<CombatArm> { new CombatArm { Slot = 2, Id = "IronSword", Type = "MeleeWeapon", Base = 100, SwingSeconds = 0.4f } };
        int hk = AICombatDecide.PeekHitsToKill(arms, 300, me0, default, P, out int slot);
        Program.Check(hk == AICombatFacts.HitsToKill(300, AICombatDecide.ArmSwing(arms[0], me0, default).PerSwingLow) && slot == 2 && AICombatDecide.PeekHitsToKill(new List<CombatArm>(), 300, me0, default, P, out int s2) == int.MaxValue && s2 == -1,
            $"CSF P1a (B1-d): the swings left of a held fight by a read-only pick ({hk} with slot {slot}); no weapon → unknown (int.MaxValue)");

        // ---- the light check's due (3.5.1-3)
        {
            var st = new CombatScriptState(1); st.BeginFight(1, 0f);
            bool inCharge = AICombatScript.LeaveCheckDue(st, true, 1, 1f, P);
            st.Hold("held", CombatFightCategory.Many, 0f);
            bool held = AICombatScript.LeaveCheckDue(st, true, 1, 1f, P);
            st.LeaveCheckAt = 1f; bool soon = AICombatScript.LeaveCheckDue(st, true, 1, 1.1f, P), later = AICombatScript.LeaveCheckDue(st, true, 1, 1.25f, P);
            st.Waiting = true; bool notYet = AICombatScript.LeaveCheckDue(st, true, 1, 2f, P); st.Waiting = false;
            var rs = new CombatScriptState(2); rs.BeginFight(1, 0f); rs.Release("no", 0f); bool rel = AICombatScript.LeaveCheckDue(rs, true, 1, 1f, P);
            var es = new CombatScriptState(3); es.BeginFight(1, 0f); es.Release("오류", 0f, true); bool em = AICombatScript.LeaveCheckDue(es, true, 1, 1f, P);
            Program.Check(!inCharge && held && !soon && later && !notYet && rel && !em && !AICombatScript.LeaveCheckDue(rs, false, 1, 1f, P) && !AICombatScript.LeaveCheckDue(rs, true, 2, 1f, P),
                "CSF P1a (3.5.1-3): the light leave check runs for a held fight and a released one, every 0.25 s — not while not yet (R2-S2), not after an emergency release, not for another fight");
        }
        // ---- B1: a held fight + a health drop → within 0.25 s LeaveNow → the hook takes it to run away (FleeOrder)
        {
            var f = new LFake { Safety = CombatSafety.Unsupported, Cat = CombatFightCategory.OtherKind };
            var o = f.Run(f.In(1f));
            Program.Check(o.HeldNow && f.St.SafetyHeld && !f.St.InCharge, "CSF P1a: a ⑦c fight is held by the safety valve (the decision model fights it)");
            int obs0 = f.Observes;
            f.Leave = true;
            var o2 = f.Run(f.In(1.2f, leave: true));   // the light check said leave (0.25 s after the drop at most)
            Program.Check(o2.Observed && f.Observes == obs0 + 1 && f.LastAsk && o2.Start && o2.StartWhy == "takeover" && o2.LeaveTake && !o2.HeldNow && !o2.ReleasedNow && f.St.InCharge && f.St.FleeOrder && f.St.FleeHealth && f.St.LeaveTaken && !f.St.SafetyHeld && f.St.Retakes == 0 && f.St.LeaveHelds == 1 && o2.Handled,
                "CSF P1a (B1): a held fight whose leave check says leave — the heavy observation at once, taken to run away BEFORE the safety valve's no (FleeOrder, health; no retake counted)");
            // in charge now: the next refusal does not hold it (the leave took it)
            f.Leave = false;
            var o3 = f.Run(f.In(2.5f, mine: true, ev: true));
            Program.Check(o3.Observed && !o3.HeldNow && f.St.InCharge && o3.Handled, "CSF P1a: a fight a leave took is not held by the next safety refusal");
        }
        {
            // the 1 s limit per fight; nothing while not yet
            var f = new LFake { Safety = CombatSafety.ManyThreats, Cat = CombatFightCategory.Many, Mine = 2, Threats = 2 };
            f.Run(f.In(0f));
            int o0 = f.Observes;
            f.Run(f.In(1.0f, leave: true)); int o1 = f.Observes;   // owed: observed (the fake's observation says no leave → held still)
            f.Run(f.In(1.3f, leave: true)); int o2 = f.Observes;   // within 1 s: no owed observation (HeldObserveSeconds / HeldHeavySeconds rule)
            f.Run(f.In(2.05f, leave: true)); int o3 = f.Observes;
            Program.Check(o1 == o0 + 1 && o2 == o1 && o3 == o2 + 1, $"CSF P1a (R2-S2): the leave's heavy observation at most once a second per fight ({o0}→{o1}→{o2}→{o3})");
            var n = new LFake { Safety = CombatSafety.NotYet, Mine = 0 };
            var no = n.Run(n.In(0f));
            int no0 = n.Observes; n.Run(n.In(0.3f, leave: true));
            Program.Check(no.Waiting && n.Observes == no0 && n.St.Waiting && !n.St.InCharge, "CSF P1a (R2-S2): a not-yet fight (nobody targets me) gets no leave observation");
        }
        {
            // R2-I1: released → the leave lifts the release; an emergency release stays
            var f = new LFake { Safety = CombatSafety.Ok, NoMelee = true };
            var o = f.Run(f.In(0f));
            Program.Check(o.ReleasedNow && f.St.Released, "CSF P1a: no melee weapon (② / ③) — released as before");
            f.NoMelee = false; f.Leave = true;
            var o1 = f.Run(f.In(0.5f));   // no leave check: nothing
            var o2 = f.Run(f.In(1.2f, leave: true));
            Program.Check(!o1.Observed && o2.Unreleased && o2.Observed && o2.Start && o2.LeaveTake && f.St.FleeOrder && !f.St.Released && f.St.InCharge, "CSF P1a (R2-I1): a released fight with a threat left whose leave check says leave — the release lifted (Hook :657), observed and taken to run away");
            var g = new LFake(); g.St.BeginFight(1, 0f); g.St.Release("스크립트 오류 2번", 0f, true); g.Leave = true;
            var go = g.Run(g.In(2f, leave: true));
            Program.Check(!go.Observed && !go.Start && g.St.Released, "CSF P1a: an emergency release (G9: exceptions, restarts, the host's stop) is not lifted by a leave");
        }
        // ---- wiring: the seen update of a held fight, the light check, the leave's take (the real weapon pick, the flight planned there)
        string bh = Code(Src("AIBrain.CombatScript.cs")), ru = Code(Src("AICombatRules.cs")), se = Code(Src("AICombatSense.cs"));
        Program.Check(bh.Contains("if (AICombatChoices.On && sense.Measure.LastHitFoe >= 0 && sense.Drop > 0) { run.SeenBy.TryGetValue(sense.Measure.LastHitFoe, out int sv); if (sense.Drop > sv) run.SeenBy[sense.Measure.LastHitFoe] = sense.Drop; }")
            && bh.Contains("if (AICombatScript.LeaveCheckDue(st, AICombatChoices.On && !newFight, AICombatChoices.N, now, P))") && bh.Contains("LeaveNow = leaveNow,"),
            "CSF P1a wiring (R2-S3, 3.5.1-3): each enemy's largest hit is kept also while the model fights; the light leave check feeds the hook");
        int lvAt = bh.IndexOf("var lv = CombatScriptLeave(server, player, now, run, taking, safety, retakeWaits);", StringComparison.Ordinal), engAt = bh.IndexOf("pass = AICombatRules.Engage(", StringComparison.Ordinal);
        Program.Check(lvAt > 0 && engAt > lvAt && bh.Contains("st.MeleeSlot = AICombatArms.PickAtTake(server, player, held, st, now, out run.WeaponName);") && bh.Contains("CombatScriptSkill.FleeCanStart(server, player, sense, hf, st, now)") && bh.Contains("ans = AICombatHandoff.CannotFleeAnswer(cat, st.MeleeSlot >= 0);"),
            "CSF P1a wiring (3.5.1-4, R2-B1 · R2-I4): the leave is judged before the engage, the take picks the real weapon and plans the flight there; no way → the 'cannot flee' answer at that frame");
        Program.Check(ru.Contains("var arms = AICombatArms.Read(server, player, null);") && ru.Contains("r.HitsToKill = AICombatDecide.PeekHitsToKill(arms, target.Hp, me, AICombatArms.ReductionOf(server, target), P, out _);") && ru.Contains("f.Taken = AICombatFacts.Taken(TakenIn(server, player, foe, me, f.MyMaxHp, seenMax >= 0 ? seenMax : st.OneHitSeen, st.WeaponSlot, now), P);")   /* ⑥r 검수 1 차단 1: seenMax only from the many body (1:1: st.OneHitSeen) */,
            "CSF P1a wiring: the leave check's swings left by a read-only pick; the engage / escape rows read the same one-hit sources");
        Program.Check(se.Contains("k.OneHitData = AICombatFacts.KindOneHit(gm, out k.OneHitKind);") && se.Contains("f.Level = em.GetComponentData<LevelCD>(e).level;") && se.Contains("level={k.Level0}"),
            "CSF P1a wiring (3.5.1-2, 7절): the kind's record damage, the enemy's LevelCD (kind line level=)");
    }

    // ======================================================================================== CHO
    public static void RunCHO()
    {
        // the 'cannot flee' table (3.5.1-4)
        Program.Check(AICombatHandoff.CannotFleeAnswer(CombatFightCategory.Melee1, true) == CombatHandAnswer.FightOn && AICombatHandoff.CannotFleeAnswer(CombatFightCategory.Melee1, false) == CombatHandAnswer.Hold
            && AICombatHandoff.CannotFleeAnswer(CombatFightCategory.NoWeapon, false) == CombatHandAnswer.Hold && AICombatHandoff.CannotFleeAnswer(CombatFightCategory.Charge, true) == CombatHandAnswer.FightOn
            && AICombatHandoff.CannotFleeAnswer(CombatFightCategory.OtherKind, true) == CombatHandAnswer.FleeRetry && AICombatHandoff.CannotFleeAnswer(CombatFightCategory.Boss, true) == CombatHandAnswer.FleeRetry
            && AICombatHandoff.CannotFleeAnswer(CombatFightCategory.UnknownKind, false) == CombatHandAnswer.FleeRetry && AICombatHandoff.CannotFleeAnswer(CombatFightCategory.SlimeBoss, false) == CombatHandAnswer.FleeRetry,
            "CHO P1a (3.5.1-4): no way to run — a body and a melee weapon fight on, a body without one holds, no body (⑦c ⑧ ⑨) tries the flight again; never a release");
        bool noLetGo = true;
        foreach (CombatFightCategory c in Enum.GetValues(typeof(CombatFightCategory))) foreach (bool m in new[] { false, true }) { var a = AICombatHandoff.CannotFleeAnswer(c, m); if (a == CombatHandAnswer.LetGo || a == CombatHandAnswer.HandBack || a == CombatHandAnswer.SafetyHold) noLetGo = false; }
        Program.Check(noLetGo, "CHO P1a: the 'cannot flee' answer of a leave is the script's in every category (no LetGo / HandBack / SafetyHold)");
        Program.Check(AICombatHandoff.FleeRestAnswer(CombatFightCategory.Melee1, true) == CombatHandAnswer.Hold && AICombatHandoff.FleeRestAnswer(CombatFightCategory.Charge, true) == CombatHandAnswer.Hold
            && AICombatHandoff.FleeRestAnswer(CombatFightCategory.OtherKind, true) == CombatHandAnswer.Flee && AICombatHandoff.FleeRestAnswer(CombatFightCategory.OtherKind, false) == CombatHandAnswer.FleeRetry
            && AICombatHandoff.FleeRestAnswer(CombatFightCategory.NoWeapon, false) == CombatHandAnswer.Hold,
            "CHO P1a (3.5.1-6): the fleerest answer — ① ⑦a hold as before; a slow enemy is run from again; a fast one held with a body, else the flight tried again");
        // the hook: a leave that cannot run is taken with its answer, Released 0 (R2-B1 · R2-I4)
        foreach (var ans in new[] { CombatHandAnswer.FightOn, CombatHandAnswer.Hold, CombatHandAnswer.FleeRetry })
        {
            var f = new LFake { Safety = CombatSafety.Unsupported, Cat = ans == CombatHandAnswer.FleeRetry ? CombatFightCategory.OtherKind : CombatFightCategory.Melee1, Leave = true, LeaveAnswer = ans };
            f.St.BeginFight(1, 0f); f.St.Hold("held", f.Cat, 0f);
            var o = f.Run(f.In(1f, leave: true));
            Program.Check(o.Start && o.LeaveTake && o.Answered && !o.ReleasedNow && !f.St.Released && f.St.InCharge && !f.St.FleeOrder && f.St.PassAnswer == ans && f.St.HoldNoStrike == (ans == CombatHandAnswer.Hold) && f.St.FleeRetry == (ans == CombatHandAnswer.FleeRetry) && (ans != CombatHandAnswer.FleeRetry || f.St.FleeRetries == 1),
                $"CHO P1a (R2-B1 · R2-I4): a leave whose flight was planned at the take and found no way — answer {ans} in that frame, taken, Released 0");
            // the flight tried again is never 'stuck' (it does not strike) — no release by the no-progress door
            if (ans == CombatHandAnswer.FleeRetry) Program.Check(!f.St.Stuck(100f, f.Pm), "CHO P1a: the flight tried again is never 'stuck' (no release by the 15 s door)");
        }
        // the boss (3.5.1-7): taken to run away, not health, reported
        {
            var f = new LFake { Safety = CombatSafety.Unsupported, Cat = CombatFightCategory.Boss, Leave = true, Boss = true };
            var o = f.Run(f.In(0f));
            Program.Check(o.Start && o.LeaveTake && f.St.FleeOrder && !f.St.FleeHealth && f.St.BossFlee && f.St.BossFlees == 1 && f.St.LeaveHelds == 0 && !o.HeldNow,
                "CHO P1a (3.5.1-7, I10): a boss is not refused — taken to run away (FleeOrder, why boss, bossFlee=1)");
            string bh = Code(Src("AIBrain.CombatScript.cs"));
            Program.Check(bh.Contains("AIPlanner.AddEvent($\"보스 {bn}: 맞서지 않고 물러남(why=boss-flee)\");") && bh.Contains("bool boss = bossAt >= 0 && bossAt < run.MineFoes.Count;"),
                "CHO P1a wiring: the boss's flight is reported upward ('보스 <이름>: 맞서지 않고 물러남', why=boss-flee)");
        }
        // I8a: 3050 → ①, 3180 → ⑦a — from the game facts, as the safety valve and the category read them
        {
            var cav = FromFacts(3050, "Caveling"); var brute = FromFacts(3180, "MushroomBrute", true);
            var cc = AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = cav, HasMelee = true });
            var bc = AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = brute, HasMelee = true });
            var P = new CombatScriptParams();
            Program.Check(cc == CombatFightCategory.Melee1 && bc == CombatFightCategory.Charge && AICombatScript.Safety(new[] { cav }, 0, true, P, out _) == CombatSafety.Ok && AICombatScript.Safety(new[] { brute }, 0, true, P, out _) == CombatSafety.Ok
                && AICombatHandoff.ScriptTakes(cc) && AICombatHandoff.ScriptTakes(bc, true),
                $"CHO P1a regression (I8a): Caveling 3050 → ① ({AICombatHandoff.Word(cc)}), MushroomBrute 3180 → ⑦a ({AICombatHandoff.Word(bc)}) — both pass the valve and are taken");
        }
    }

    // ======================================================================================== CSE
    public static void RunCSE()
    {
        var P = new CombatScriptParams();
        // the third flight from the same enemy within 60 s (R2-I3)
        int foe = -1, n = 0; float at = -99f;
        bool r0 = AICombatFlee.RetreatFlight(foe, at, n, 7, 0f, P);
        AICombatFlee.NoteHealthEscape(ref foe, ref at, ref n, 7, 10f, P); bool r1 = AICombatFlee.RetreatFlight(foe, at, n, 7, 20f, P);
        AICombatFlee.NoteHealthEscape(ref foe, ref at, ref n, 7, 30f, P); bool r2 = AICombatFlee.RetreatFlight(foe, at, n, 7, 40f, P), other = AICombatFlee.RetreatFlight(foe, at, n, 8, 40f, P), late = AICombatFlee.RetreatFlight(foe, at, n, 7, 71f, P);
        Program.Check(!r0 && !r1 && r2 && n == 2 && !other && !late, "CSE P1a (3.5.1-6, R2-I3): two health escapes from one enemy within 60 s — the third flight walks to the retreat point; another enemy or after 60 s no");
        AICombatFlee.NoteHealthEscape(ref foe, ref at, ref n, 8, 50f, P);
        Program.Check(foe == 8 && n == 1, "CSE P1a: another enemy's escape starts the count over");
        Program.Check(AICombatFlee.RetreatHolds(true, false, true) && !AICombatFlee.RetreatHolds(true, true, true) && !AICombatFlee.RetreatHolds(true, false, false) && !AICombatFlee.RetreatHolds(false, false, true),
            "CSE P1a (R2-S5): RetreatToEnd holds the flight on until its retreat point is reached (with no retreat point it is an ordinary flight)");
        // an escape is the stretch's end, not a release; the Released(Escaped) event once
        {
            var st = new CombatScriptState(5); st.BeginFight(3, 0f); st.TakeOver(0f); st.FleeOrder = true; st.Fleeing = true; st.FleeHealth = true;
            st.EscapeEnd(5f);
            var ep = new CombatEpisode(); ep.Take(3, 9, 0f, 0f, 0f); ep.BeginFlight(1f, 0f, 0f); ep.EndFlight(CombatFlightEnd.Escaped);
            bool ev = AICombatFlee.EndEvent(CombatEndCause.Released, st.Released, ep.Escaped, ep.Fleeing, false, out var why);
            bool rel = ep.Release("m", why, out _), rel2 = ep.Release("m", why, out _);
            Program.Check(!st.Released && !st.InCharge && st.ObserveOwed && st.LeaveAsk && st.EndedByEscape && !st.FleeOrder && !st.Fleeing && ev && why == CombatReleaseWhy.Escaped && rel && !rel2,
                "CSE P1a (G8): an escape ends the stretch — not released, observed again at the next frame (the leave judged first); the Released(Escaped) event once");
        }
        // after an escape the same enemy targets me again: the first observation judges the leave BEFORE the safety valve
        {
            var f = new LFake { Safety = CombatSafety.Unsupported, Cat = CombatFightCategory.OtherKind, Leave = true };
            f.St.BeginFight(1, 0f); f.St.TakeOver(0f); f.St.EscapeEnd(4f);
            var o = f.Run(f.In(4.05f));
            Program.Check(o.Observed && f.LastAsk && o.Start && o.LeaveTake && f.St.FleeOrder && !o.HeldNow, "CSE P1a (R2-I3): the first look after an escape takes the leave before the valve's no (no 0.25 s wait)");
            f.Retreat = true; var g = new LFake { Safety = CombatSafety.Unsupported, Cat = CombatFightCategory.OtherKind, Leave = true, Retreat = true };
            var go = g.Run(g.In(0f));
            Program.Check(go.Start && g.St.RetreatToEnd && g.St.FleeOrder, "CSE P1a: the third flight's take marks RetreatToEnd");
        }
        string fl = Code(Src("AICombatScriptSkill.Flee.cs"));
        Program.Check(fl.Contains("_st.EscapeEnd(now);\n        return EndSelf(CombatSelfEnd.Released, \"달아남: \" + why);") && !fl.Contains("_st.Release(\"달아남 — \" + why, now);")
            && fl.Contains("bool retreating = AICombatFlee.RetreatHolds(_st.RetreatToEnd, _fRetreatDone, _fHasRetreat);") && fl.Contains("COMBAT-SCRIPT flee retreat none fight=#") && fl.Contains("retreatPlanned = FleePlan(server, player, sense, chaser, now, false, false, out string rwhy, true);"),
            "CSE P1a wiring (G8, R2-S5): FleeEnd ends the stretch (no Release); RetreatToEnd plans the retreat point only, its aggro / clear ends wait, no way → 'retreat none'");
        string bh = Code(Src("AIBrain.CombatScript.cs"));
        Program.Check(bh.Contains("AICombatFlee.NoteHealthEscape(ref run.HealthEscCountFoe, ref run.HealthEscFirstAt, ref run.HealthEscCount, ep.FoeId, now, CombatScriptParams.Default);")
            && bh.Contains("bool retreat = pass && flee && fleeHealth && AICombatFlee.RetreatFlight(") && bh.Contains("if (!boss) retreat = AICombatFlee.RetreatFlight(") && bh.Contains("!(cause == CombatEndCause.Released && st.EndedByEscape)"),
            "CSE P1a wiring (R2-I3): one count for the engage's and the leave's take; no round line at an escape's end (it comes at the fight's end)");
    }

    // ======================================================================================== CSW
    public static void RunCSW()
    {
        var P = new CombatScriptParams();
        // R2-S4: in charge with only the FleeOrder standing (the first tick has not started the flight): a refusal does not hold it
        {
            var f = new LFake(); var o = f.Run(f.In(0f));
            f.St.FleeOrder = true; f.Safety = CombatSafety.ManyThreats; f.Cat = CombatFightCategory.Many; f.Mine = 2;
            var o2 = f.Run(f.In(0.5f, mine: true, ev: true));
            Program.Check(o.Start && o2.Observed && !o2.HeldNow && f.St.InCharge && !f.St.SafetyHeld && o2.Handled, "CSW P1a (R2-S4): a FleeOrder alone (no flight yet) is not held by a safety refusal");
            var g = new LFake(); g.Run(g.In(0f)); g.Safety = CombatSafety.ManyThreats; g.Cat = CombatFightCategory.Many; g.Mine = 2;
            var gd = g.Run(g.In(0.5f, mine: true, ev: true, dodging: true)); bool gIn = g.St.InCharge;
            var gn = g.Run(g.In(1.2f, mine: true, ev: true));
            Program.Check(gd.Observed && !gd.HeldNow && gIn && gn.HeldNow && g.St.SafetyHeld, "CSW P2 (I9a): a refusal while dodging waits for the dodge's end — the next observation holds");
        }
        // the leave's take does not wait for the retake's stable stretch nor the model's request
        {
            var f = new LFake { Safety = CombatSafety.ManyThreats, Cat = CombatFightCategory.Many, Mine = 2 };
            f.Run(f.In(0f));
            f.Safety = CombatSafety.Ok; f.Cat = CombatFightCategory.Melee1; f.Mine = 1; f.Leave = true;
            var o = f.Run(f.In(1.0f, leave: true, busy: true));
            Program.Check(o.Start && o.LeaveTake && !o.RetakeWait && f.St.FleeOrder, "CSW P1a (3.5.1-5): the leave's take waits for no stable stretch and no request in flight");
        }
        Program.Check(AICombatScript.LeaveWaitsForEat(true, 0.1f, P) && !AICombatScript.LeaveWaitsForEat(true, 0.25f, P) && !AICombatScript.LeaveWaitsForEat(true, -1f, P) && !AICombatScript.LeaveWaitsForEat(false, 0.1f, P),
            "CSW P1a (3.5.1-5): the decision model's eat with the food held under 0.2 s finishes first; otherwise the leave takes at once");
        string sk = Code(Src("AICombatScriptSkill.cs")), fl = Code(Src("AICombatScriptSkill.Flee.cs")), bh = Code(Src("AIBrain.CombatScript.cs")), ea = Code(Src("AICombat.cs"));
        Program.Check(sk.Contains("if ((health || _st.LeaveTaken || _st.BossFlee || _st.Category == CombatFightCategory.Jump || !_st.HasArm) && _st.CannotFlee(now)) return CannotFleeAnswer(why, now);") && fl.Contains("var table = _st.FleeHealth || _st.LeaveTaken || _st.BossFlee || _st.Category == CombatFightCategory.Jump || !_st.HasArm ? AICombatHandoff.CannotFleeAnswer(_st.Category, _st.HasArm) : CombatHandAnswer.LetGo;")
            && fl.Contains("if (table == CombatHandAnswer.Hold || table == CombatHandAnswer.FleeRetry)") && sk.Contains("if (FleeRetryGo(server, player, sense, target, now)) return Flee(server, player, now);"),
            "CSW P1a wiring (R2-B1): the skill's Leave and the flight's FleeCannot answer a health / leave / boss flight with the table — no Release; the flight tried again every second");
        Program.Check(bh.Contains("if (AIBody.Current is EatSkill es && es.Status == SkillStatus.Running && AICombatScript.LeaveWaitsForEat(true, es.HeldFor(now), P))") && ea.Contains("internal float HeldFor(float now) => _ateAt > 0f ? -1f : now - StartTime - 0.4f;")
            && bh.Contains("CancelPendingChoices(\"전투 스크립트가 맡음\");"),
            "CSW P1a wiring (3.5.1-5): the leave's take is a takeover (the request in flight and the model's skill are cut); the eat about to finish goes first");
        Program.Check(sk.Contains("_st.EscapeEnd(now);") && sk.Contains("why=offTarget — the enemy turned away from this character for"), "CSW P1a (G7): the hold body whose enemy turned away ends the stretch (no release)");

        // ---- 검수 1 (code-review-1.md)
        // B1: the flight tried again never baits — its dodge stands, else back off within the zone + 1, else stand
        {
            var bait = new CombatBodyOut { State = CombatBodyState.Bait, MoveX = 1f, MoveY = 0f, Primary = true };
            AICombatScript.RetryKeepOut(ref bait, 0f, 0f, 1.5f, 0f, 2.0f, P);
            var far = new CombatBodyOut { State = CombatBodyState.Approach, MoveX = 1f, Primary = true };
            AICombatScript.RetryKeepOut(ref far, 0f, 0f, 6f, 0f, 2.0f, P);
            var dodge = new CombatBodyOut { State = CombatBodyState.Dodge, MoveX = 0f, MoveY = 1f, Primary = false };
            AICombatScript.RetryKeepOut(ref dodge, 0f, 0f, 1.5f, 0f, 2.0f, P);
            Program.Check(bait.MoveX < -0.9f && !bait.Primary && far.MoveX == 0f && far.MoveY == 0f && !far.Primary && dodge.MoveY == 1f && dodge.MoveX == 0f,
                "CSW 검수 1 B1: trying the flight again — inside the zone + 1 it backs off (no bait, no strike), outside it stands, a wind-up's dodge stands as the body made it");
            Program.Check(sk.Contains("if (_st.FleeRetry && target != null) AICombatScript.RetryKeepOut(ref o, sense.Me.x, sense.Me.z, target.Pos.x, target.Pos.z, AICombatScript.RetryKeepZone(target.Zone, target.Kind != null ? target.Kind.RangeMax : 0f, target.Blocked, P), P);"),
                "CSW 검수 1 B1 wiring: the melee body's output is kept out of reach while the flight is tried again");
        }
        // S5: the retry's gap 1 → 2 → 4 → 4 s and no line per failed try; S9: the retry ends when the enemy turned away; S6: the watch switch's release is an emergency one
        Program.Check(Math.Abs(AICombatScript.FleeRetryGap(0, P) - 1f) < 1e-4f && Math.Abs(AICombatScript.FleeRetryGap(1, P) - 2f) < 1e-4f && Math.Abs(AICombatScript.FleeRetryGap(2, P) - 4f) < 1e-4f && Math.Abs(AICombatScript.FleeRetryGap(5, P) - 4f) < 1e-4f
            && sk.Contains("if (AICombatRules.CannotFleeNow(sense, _st, now, true) || !FleeCanStart(server, player, sense, target, _st, now, true)) return false;"),
            "CSW 검수 1 S5: the flight is tried again 1, 2, 4, 4 … s apart, a failed try writes no cannotflee line");
        Program.Check(sk.Contains("COMBAT-SCRIPT fleeRetry end fight=#") && sk.Contains("_st.Release(\"지켜보기로 바뀜(combatwatch.on)\", now, true);"),
            "CSW 검수 1 S9 · S6: the flight tried again ends its stretch when the enemy turned away; combatwatch.on's release is not lifted by a leave");
        // S4: one boss report per boss per 3 minutes
        Program.Check(AICombatScript.BossReportDue(-999f, 5f, P) && !AICombatScript.BossReportDue(5f, 100f, P) && AICombatScript.BossReportDue(5f, 186f, P) && bh.Contains("run.BossReportAt[bossKey] = now;"),
            "CSW 검수 1 S4: the boss is reported upward once per BossReportSeconds (180 s), not at every take");
    }

    // ======================================================================================== TPC 실기 (2026-11-23, live-result.md 결함 1~5)
    public static void RunLive1()
    {
        var P = new CombatScriptParams();
        // 결함 1: the flight from a ranged enemy ends only outside its range (+1.5) or with its line shut
        AIGameFacts.Monster(3051, 0, out var sh); AIGameFacts.Monster(3050, 0, out var cv); AIGameFacts.Monster(3180, 0, out var br);
        float shR = AICombatFacts.KindRangeMax(sh);
        Program.Check(Math.Abs(shR - 15f) < 1e-3f && AICombatFacts.KindRangeMax(cv) == 0f && AICombatFlee.RangedThreat(10.9f, false, shR, P) && !AICombatFlee.RangedThreat(10.9f, true, shR, P)
            && AICombatFlee.RangedThreat(16.4f, false, shR, P) && !AICombatFlee.RangedThreat(16.6f, false, shR, P) && !AICombatFlee.RangedThreat(3f, false, 0f, P),
            $"CSE TPC 결함 1: Shaman's range {shR} from the record — 10.9 tiles with the line open still in reach (held #28 was shot there), behind a wall or past 16.5 not; a kind with no ranged attack never");
        Program.Check(Math.Abs(AICombatScript.RetryKeepZone(2f, shR, false, P) - (shR + 1.5f - 1f)) < 1e-3f && AICombatScript.RetryKeepZone(2f, shR, true, P) == 2f && AICombatScript.RetryKeepZone(2f, 0f, false, P) == 2f,
            "CSE TPC 결함 1: the flight tried again keeps out of a ranged enemy's range while its line is open (its zone otherwise)");
        string fl = Code(Src("AICombatScriptSkill.Flee.cs"));
        int iR = fl.IndexOf("var rn = RangedNear(sense, now);", StringComparison.Ordinal), iE = fl.IndexOf("_st.EscapeEnd(now);\n        return EndSelf(CombatSelfEnd.Released, \"달아남: \" + why);", StringComparison.Ordinal);
        Program.Check(iR > 0 && iE > iR && fl.Contains("case AICombatFlee.FlightEndStep.RangedClear: _fRangedWalk = false;") && fl.Contains("bool after = f.TargetsMe || now - Math.Max(f.TargetsMeAt, f.HitMeAt) <= P.RangedMemorySeconds;") && fl.Contains("COMBAT-SCRIPT flee ranged fight=#"),
            "CSE TPC 결함 1 wiring: every end of a flight (the 3 s aggro end, the 10-tile end, an arrival) waits while a ranged enemy after me has me in range and line — walking on away from it");
        // 결함 2: after an escape, while nobody targets me, the script holds the member (no decision model) for EscapeQuietSeconds
        {
            var f = new LFake { Safety = CombatSafety.NotYet, Mine = 0, Threats = 0 };
            f.St.BeginFight(1, 0f); f.St.TakeOver(0f); f.St.EscapeEnd(4f);
            var o1 = f.Run(f.In(4.05f));
            var o2 = f.Run(f.In(6.0f));
            var o3 = f.Run(f.In(9.5f, ev: true));
            var n = new LFake { Safety = CombatSafety.NotYet, Mine = 0 };
            var n1 = n.Run(n.In(0f));
            Program.Check(o1.Observed && o1.Waiting && o1.Handled && !o1.Start && o2.Handled && !o3.Handled && o3.Waiting && !n1.Handled && AICombatScript.EscapeQuiet(f.St, 8.9f, P) && !AICombatScript.EscapeQuiet(f.St, 9.1f, P),
                "CSE TPC 결함 2: right after an escape the lingering fight (nobody targets me) is held by the script for 5 s — no decision model request; after it, or a fight that was never escaped from, as before");
        }
        // 결함 3: the slow floor's edge — a hysteresis on the slow cell and after a relocation; the slow line at every change
        {
            var J = JumpProfile.Red; var m = new CombatJumpMemory(); var g = new CombatGround(7);
            g.Build(0f, 0f, 0f, (x, y) => CombatGround.Open, (x, y) => x <= 0);   // slow at x ≤ 0
            Func<float, float, CombatJumpOut> step = (t, mx) => AICombatJump.Step(new CombatJumpIn { Now = t, Me = new V2(mx, 0f), Foe = new V2(-6f, 0f), HasTarget = true, Walk = 5.7f, Ground = g, HandReady = true }, m, J);
            var a = step(0f, 0f); var b = step(0.1f, 0f); var c = step(0.3f, 0f);
            var d = step(0.5f, 1f);   // off it
            var e = step(0.9f, 1f); var h = step(1.6f, 1f);
            Program.Check(a.State != CombatJumpState.Relocate && b.State != CombatJumpState.Relocate && c.State == CombatJumpState.Relocate && d.MoveX == 0f && e.MoveX == 0f && h.MoveX < -0.9f,
                $"CJT TPC 결함 3: a slow cell counts after 0.25 s on it (no Relocate at 0 / 0.1 s), and after the move off it no approach back for 1 s ({a.State},{b.State},{c.State} | {d.State} {d.MoveX:F1} · {e.MoveX:F1} · {h.MoveX:F1})");
            Program.Check(AICombatJump.SlowLineDue(1f, 1f, "", 1f, 0.6f, "") && AICombatJump.SlowLineDue(1f, 0.6f, "", 0.6f, 0.6f, "SlowedBySlime:-400") && !AICombatJump.SlowLineDue(0.6f, 0.6f, "a", 0.6f, 0.6f, "a")
                && AICombatJump.EdgeState(CombatJumpState.Approach) && AICombatJump.EdgeState(CombatJumpState.Relocate) && !AICombatJump.EdgeState(CombatJumpState.Dodge),
                "CJT TPC 결함 3: the slow line when my multiplier, the cell's or my conditions change; the Approach ↔ Relocate lines are held to one a second");
            string se = Code(Src("AICombatSense.cs")), sj = Code(Src("AICombatScriptSkill.Jump.cs"));
            Program.Check(se.Contains("if (AICombatJump.SlowLineDue(st.MySlow, st.MySlowCell, st.MySlowText, m, cell, text))") && se.Contains("moveSpeedEffect={ms}") && sj.Contains("_jSlowT += now - _jSlowAt;"),
                "CJT TPC 결함 3 wiring: the slow line has the game's movement speed effect; the slow cell walk is summed over short stretches");
        }
        // 결함 4: hp onehit reckons the one hit as the script does (Shaman 102 range, not its melee 77)
        {
            var me = new CombatMyEffects { Armor = 34, Read = true };
            var ts = AICombatFacts.Taken(Apply(AICombatFacts.TakenInFromFacts(sh, "CavelingShaman"), me), P);
            var tc = AICombatFacts.Taken(Apply(AICombatFacts.TakenInFromFacts(cv, "Caveling"), me), P);
            var tb = AICombatFacts.Taken(Apply(AICombatFacts.TakenInFromFacts(br, "MushroomBrute"), me), P);
            var script = AICombatFacts.Taken(new CombatTakenIn { Field = 77, Data = 77, KindData = 102, KindDataKind = "range", RangedKind = true, BurnShot = true, Me = me }, P);
            Program.Check(ts.Base == 102 && ts.BaseSrc == "data:range" && ts.OneHit == script.OneHit && tc.Base == 102 && tb.BaseSrc == "charge-window"
                && Code(Src("AIBody.Commands.cs")).Contains("var ti = AICombatFacts.TakenInFromFacts(gm, kind.ToString());"),
                $"CSE TPC 결함 4: 'hp onehit' — Shaman {ts.Base} {ts.BaseSrc} one hit {ts.OneHit} = the script's {script.OneHit}; Caveling {tc.Base}; the brute {tb.BaseSrc}");
        }
        // 결함 5: the live run's scenes are in the repo
        {
            var names = new[] { "redslime", "slime-mix", "slime-ground", "slime-bow", "slime-noweapon", "hpleave-held", "hpleave-trap", "hpleave-slime", "fleerest-slime", "boss-flee" };
            var missing = new List<string>();
            foreach (var n in names)
            {
                string p = Path.Combine(Repo.Root, "Tools", "test-scripts", "cs-" + n + ".txt");
                if (!File.Exists(p) || !File.ReadAllText(p).StartsWith("# cs-" + n + " ", StringComparison.Ordinal)) missing.Add(n);
            }
            Program.Check(missing.Count == 0, $"CSE TPC 결함 5: the cs98 live run's scenes are in Tools/test-scripts (design 6.2 names){(missing.Count > 0 ? " missing: " + string.Join(",", missing) : "")}");
        }
    }
    static CombatTakenIn Apply(CombatTakenIn i, CombatMyEffects me) { i.Me = me; return i; }

    // ======================================================================================== 1378e7fe 4차 실기 (live-result.md 결함 2 · 3, 검수 7 S19)
    public static void RunLive4()
    {
        var P = new CombatScriptParams();
        // 결함 2: the burn's real ConditionID — 29 Burning in the game's condition data (16 is the ConditionEffect index of R20)
        bool c29 = AIGameFacts.Condition(29, out var g29), c16 = AIGameFacts.Condition(16, out var g16);
        Program.Check(c29 && g29.name == "Burning" && !(c16 && g16.name == "Burning") && AICombatFacts.BurningConditionId == 29
            && AICombatFacts.IsBurning(29, "") && AICombatFacts.IsBurning(0, "Burning") && !AICombatFacts.IsBurning(16, "Poisoned") && !AICombatFacts.IsBurning(30, "ApplyBurning"),
            $"CSF 1378e7fe 결함 2: the burn on me is ConditionID 29 '{(c29 ? g29.name : "?")}' (the id 16 read before is '{(c16 ? g16.name : "none")}', the effect index) — by id or name, not ApplyBurning");
        Program.Check(AICombatFacts.SeenBurnTicks(5f, P) == 3 && AICombatFacts.SeenBurnTicks(0.5f, P) == 1 && AICombatFacts.SeenBurnTicks(-1f, P) == P.RangedDotTicks,
            "CSF 1378e7fe 결함 2: the ticks of a seen burn — from its time left, else (not timed) the default");
        string se = Code(Src("AICombatSense.cs")), bh = Code(Src("AIBrain.CombatScript.cs"));
        Program.Check(se.Contains("var b = em.GetBuffer<ConditionsBuffer>(player, true);") && se.Contains("AICombatFacts.IsBurning((int)c.conditionData.conditionID, c.conditionData.conditionID.ToString())") && !se.Contains("(int)c.id != 16"),
            "CSF 1378e7fe 결함 2 wiring: the sense reads every ConditionsBuffer entry for the burn (as DMGPROBE's 'dot:Burning(condition)'), not RunningConditions' timed ones with id 16");
        // 결함 3: four ticks (13 × 4 = 52, held #2 'Burning 52(4번)')
        Program.Check(P.RangedDotTick == 13 && P.RangedDotTicks == 4 && P.RangedDotTick * P.RangedDotTicks == 52, "CSF 1378e7fe 결함 3: the default burn 13 × 4 = 52 (measured 2~4 ticks)");
        // S19: the burn seen is cleared at the fight's end
        Program.Check(bh.Contains("sense.DotSeen = 0;"), "CSF 1378e7fe S19: the burn seen belongs to its fight — cleared when the fight ends");
    }

    // ======================================================================================== ace247e3 3차 실기 (live-result.md 결함 1~4)
    public static void RunLive3()
    {
        var P = new CombatScriptParams();
        var me = new CombatMyEffects { Armor = 34, Read = true };
        AIGameFacts.Monster(3051, 0, out var sh);
        // 결함 1: the damage over time is tick × ticks (13 × 3 = 39, the measured 'Burning 39 (3번)'); a larger burn seen on me counts
        var t0 = AICombatFacts.Taken(Apply(AICombatFacts.TakenInFromFacts(sh, "CavelingShaman"), me), P);
        var seenIn = AICombatFacts.TakenInFromFacts(sh, "CavelingShaman"); seenIn.Me = me; seenIn.DotSeen = 65;
        var t1 = AICombatFacts.Taken(seenIn, P);
        var smallIn = AICombatFacts.TakenInFromFacts(sh, "CavelingShaman"); smallIn.Me = me; smallIn.DotSeen = 20;
        var t2 = AICombatFacts.Taken(smallIn, P);
        Program.Check(t0.Dot == 52 && t0.OneHit == 83 + 52 && t1.Dot == 65 && t1.OneHit == 83 + 65 && t2.Dot == 52
            && AICombatFacts.BurnTicks(5f) == 3 && AICombatFacts.BurnTicks(3f) == 2 && AICombatFacts.BurnTicks(1f) == 1 && AICombatFacts.BurnTicks(0f) == 0,
            $"CSF ace247e3 결함 1: the Shaman's one hit 83 + its burn 13 × 3 = {t0.OneHit} (the measured 74~82 + 26~39); a burn seen larger (52) counts ({t1.OneHit}), a smaller one does not; the ticks a burn's time left gives (5 s → 3)");
        string se = Code(Src("AICombatSense.cs")), ru = Code(Src("AICombatRules.cs")), cm = Code(Src("AIBody.Commands.cs"));
        Program.Check(se.Contains("int dot = c.conditionData.value * ticks;") && ru.Contains("DotSeen = AICombatSense.Cur.DotSeen,") && cm.Contains("ti.DotSeen = AICombatSense.Cur.DotSeen;"),
            "CSF ace247e3 결함 1 wiring: the sense reads a burn on me (Burning's value × its ticks left); the script's one hit and 'hp onehit' use the same");
        // 결함 2: the cause — the Shaman (range 15) was past the sense's 12 tiles at the aggro end; a ranged kind is read to 18 tiles
        Program.Check(P.RangedSenseTiles >= 15f + P.RangedClearPad && P.RangedSenseTiles > P.SenseTiles
            && se.Contains("if (d > P.SenseTiles && !(d <= P.RangedSenseTiles && RangedKindAt(em, ents[i]))) continue;") && se.Contains("return k.Known && (k.Range || k.RangeMax > 0f);"),
            $"CSE ace247e3 결함 2: a ranged kind stays in the sense to {P.RangedSenseTiles} tiles (≥ range 15 + 1.5) — held #5's end at 15.8 tiles from the take had no Shaman in a 12-tile sense");
        // 결함 4: the end line says why the ranged enemy no longer holds the flight
        Program.Check(AICombatFlee.RangedOutWhy(false, 0f, false, 0f, 15f, P) == "감각 밖" && AICombatFlee.RangedOutWhy(true, 11f, false, 10f, 15f, P) == "10초 기억 지남"
            && AICombatFlee.RangedOutWhy(true, 1f, true, 10f, 15f, P) == "탄 줄 막힘" && AICombatFlee.RangedOutWhy(true, 1f, false, 17f, 15f, P) == "사거리 밖 17.0칸" && AICombatFlee.RangedOutWhy(true, 1f, false, 10f, 15f, P) == "",
            "CSE ace247e3 결함 4: the reason a ranged enemy lets the flight end — out of the sense, its 10 s memory over, its line shut, out of its range (none while it holds)");
        string fl = Code(Src("AICombatScriptSkill.Flee.cs")), bh = Code(Src("AIBrain.CombatScript.cs"));
        Program.Check(fl.Contains("원거리 적의 사거리·탄 줄 밖({RangedOut(sense, now, _fRangedFoe)}; {_fRangedWhy})") && fl.Contains("{RangedNote(sense, now)}\", sense);"),
            "CSE ace247e3 결함 4 wiring: the ranged end line has its reason; the aggro / 10-tile end lines list each ranged kind in the sense with why it does not hold");
        // 결함 3: the leave line's light values are the light check's own take only (an escape's / a boss's take: -); a new fight clears them
        Program.Check(bh.Contains("light=[{(run.LeaveLight == \"\" || !wasHeld && !wasReleased ? \"-\" : run.LeaveLight)}]\"); run.LeaveLight = \"\";") && bh.Contains("run.LeaveEatSaid = false; run.LeaveLight = \"\"; }"),
            "CHO ace247e3 결함 3: the leave-held line shows the light check's values only for the take it brought; they are cleared after the line and at a new fight");
    }

    // ======================================================================================== e96808fd 재실기 (live-result.md 결함 1~4)
    public static void RunLive2()
    {
        var P = new CombatScriptParams();
        var me = new CombatMyEffects { Armor = 34, Read = true };
        AIGameFacts.Monster(3051, 0, out var sh); AIGameFacts.Monster(3050, 0, out var cv); AIGameFacts.Monster(3180, 0, out var br);
        // 결함 1: a ranged kind's one hit carries its damage over time (the margin) — the Shaman's 83 → 104 ≥ the measured 82 + 13; melee kinds and the brute as before
        var ts = AICombatFacts.Taken(Apply(AICombatFacts.TakenInFromFacts(sh, "CavelingShaman"), me), P);
        var tc = AICombatFacts.Taken(Apply(AICombatFacts.TakenInFromFacts(cv, "Caveling"), me), P);
        var tb = AICombatFacts.Taken(Apply(AICombatFacts.TakenInFromFacts(br, "MushroomBrute"), me), P);
        var tbOld = AICombatFacts.Taken(new CombatTakenIn { Field = -1, Data = 58, Me = me }, P);
        var cav = AICombatFacts.Taken(new CombatTakenIn { Field = 102, Data = 102, KindData = 102, KindDataKind = "melee", Me = me }, P);
        Program.Check(ts.Max == 83 && ts.OneHit == 135 && ts.Dot == 52 && ts.OneHit >= 82 + 52 && AICombatFacts.SrcWord(ts) == "data:range+dot52" && tc.OneHit == 83 && tc.Dot == 0 && cav.OneHit == 83 && tb.OneHit == tbOld.OneHit && tb.Dot == 0,
            $"CSF e96808fd 결함 1: the Shaman's one hit {ts.Max} + Burning {P.RangedDotTick}×{P.RangedDotTicks} = {ts.OneHit} (1378e7fe: the measured shot 82 + Burning 4 ticks 52 = 134 fits); the Caveling {tc.OneHit} and the brute {tb.OneHit} unchanged (regression)");
        Program.Check(AICombatFacts.HitsICanTake(83, ts.OneHit) == 1 && AICombatFacts.HitsICanTake(135, ts.OneHit) == 1 && AICombatFacts.HitsICanTake(136, ts.OneHit) == 2
            && Code(Src("AICombatRules.cs")).Contains("RangedKind = k.Range || k.RangeMax > 0f,") && Code(Src("Core/AICombatFacts.cs")).Contains("i.RangedKind = KindRangeMax(gm) > 0f || gm.attacks.Exists(x => x.kind == \"range\");"),
            "CSF e96808fd 결함 1: at 83 health one Shaman hit (with its fire) can down me — the 1대 leave acts there; the script and 'hp onehit' (from the record) mark a ranged kind alike");
        // 결함 2: a boss slime's jump target is read; an enemy that hit me lately targets me
        Program.Check(AICombatScript.HitTargetsMe(false, 1.5f, P) && !AICombatScript.HitTargetsMe(false, 2.5f, P) && !AICombatScript.HitTargetsMe(false, -1f, P) && AICombatScript.HitTargetsMe(true, -1f, P),
            "CHO e96808fd 결함 2: an enemy that hit me within 2 s targets me (the boss read 'notMe' while it hit 175 → 86)");
        string ed = Code(Src("AIEdge.Reach.cs")), bh = Code(Src("AIBrain.CombatScript.cs")), se = Code(Src("AICombatSense.cs"));
        int iBoss = ed.IndexOf("if (em.HasComponent<SlimeBossJumpStateCD>(e))", StringComparison.Ordinal), iState = ed.IndexOf("if (!AIBaseGuard.CombatStateName(em.GetComponentData<StateInfoCD>(e).currentState.ToString())) return false;", StringComparison.Ordinal);
        Program.Check(iBoss > 0 && iState > iBoss && ed.Contains("isTarget(AIJumpRead.Resolve(em, em.GetComponentData<SlimeBossJumpStateCD>(e).target))")
            && bh.Contains("AICombatScript.HitTargetsMe(false, hf0.HitMeAt > -900f ? now - hf0.HitMeAt : -1f, CombatScriptParams.Default)) targetsMe = true;") && se.Contains("if (AICombatScript.HitTargetsMe(f.TargetsMe, f.HitMeAt > -900f ? now - f.HitMeAt : -1f, P)) f.TargetsMe = true;"),
            "CHO e96808fd 결함 2 wiring: AIEdge.Targets reads the boss slime's jump target (design 1.1) before the state names; the observation and the sense count a recent hit as targeting me");
        // 결함 3: the quiet after an escape holds the decision model's ordinary requests too once the fight is over
        {
            var st = new CombatScriptState(5); st.BeginFight(1, 0f); st.TakeOver(0f); st.EscapeEnd(10f);
            Program.Check(AICombatScript.QuietAfterFight(st, false, 12.6f, P) && !AICombatScript.QuietAfterFight(st, true, 12.6f, P) && !AICombatScript.QuietAfterFight(st, false, 15.1f, P)
                && bh.Contains("if (AICombatScript.QuietAfterFight(st, AICombatChoices.On, now, P))"),
                "CSE e96808fd 결함 3: after the fight is over the 5 s quiet still holds the ordinary requests (held #1: '체력 감소' at +2.6 s); a fight on is the hook's; after 5 s as before");
        }
        // 결함 4: the scenes to see the ranged walk and the quiet eat
        {
            string sc(string n) => File.ReadAllText(Path.Combine(Repo.Root, "Tools", "test-scripts", n));
            string r = sc("cs-hpleave-held-ranged.txt"), f = sc("cs-hpleave-slime-food.txt");
            Program.Check(r.StartsWith("# cs-hpleave-held-ranged ") && r.Contains("mark begin cs-hpleave-held-ranged") && r.Contains("placetilearea WallExcavationBorderBlock -36 69 -12 93 ring") && r.Contains("hp onehit CavelingShaman")
                && f.StartsWith("# cs-hpleave-slime-food ") && f.Contains("mark begin cs-hpleave-slime-food") && f.Contains("/ai gemini give HeartBerry 3"),
                "CSE e96808fd 결함 4: the scenes cs-hpleave-held-ranged (a wall ring: away beyond the chase, within the range — flee ranged) and cs-hpleave-slime-food (food on hand — quiet eat)");
        }
    }

    // ======================================================================================== 검수 4 (code-review-4.md: B4, S14, S15)
    public static void RunReview4()
    {
        var P = new CombatScriptParams();
        // B4: the end order — the walk away comes before the aggro / 10-tile ends, on the very frame they are reached
        Program.Check(AICombatFlee.EndStep(false, true, false, true, false) == AICombatFlee.FlightEndStep.RangedWalk && AICombatFlee.EndStep(false, false, false, true, false) == AICombatFlee.FlightEndStep.AggroEnd
            && AICombatFlee.EndStep(false, true, false, false, true) == AICombatFlee.FlightEndStep.RangedWalk && AICombatFlee.EndStep(false, false, false, false, true) == AICombatFlee.FlightEndStep.ClearEnd
            && AICombatFlee.EndStep(true, true, false, true, true) == AICombatFlee.FlightEndStep.RangedWalk && AICombatFlee.EndStep(true, false, false, true, false) == AICombatFlee.FlightEndStep.RangedClear
            && AICombatFlee.EndStep(true, true, true, true, false) == AICombatFlee.FlightEndStep.Limit && AICombatFlee.EndStep(false, false, false, false, false) == AICombatFlee.FlightEndStep.Go,
            "CSE 검수 4 B4: the ends' order — the limit, then the walk away while a ranged enemy has me (also when the aggro / 10-tile end is due), its end once out, then the aggro / 10-tile ends");
        // the frames (held #28): the aggro end true from the first frame, the Shaman 10.9 tiles off with range 15 — walking from that frame on,
        // Escaped once past 16.5 well before the 30 s limit; a body that cannot move: the limit (not standing until then without walking)
        Func<float, (AICombatFlee.FlightEndStep first, AICombatFlee.FlightEndStep last, float at, int walked)> run = speed =>
        {
            bool walking = false; float dist = 10.9f; var first = AICombatFlee.FlightEndStep.Go; var last = first; int walked = 0; float t = 0f;
            for (int k = 0; k < 400; k++, t += 0.1f)
            {
                bool near = AICombatFlee.RangedThreat(dist, false, 15f, P);
                var s = AICombatFlee.EndStep(walking, near, t >= P.FleeMaxSeconds, true, false);
                if (k == 0) first = s;
                last = s;
                if (s == AICombatFlee.FlightEndStep.RangedWalk) { walking = true; walked++; dist += speed * 0.1f; continue; }
                break;
            }
            return (first, last, t, walked);
        };
        var go = run(5.7f); var stuck = run(0f);
        Program.Check(go.first == AICombatFlee.FlightEndStep.RangedWalk && go.last == AICombatFlee.FlightEndStep.RangedClear && go.at < P.FleeMaxSeconds && go.walked > 0
            && stuck.first == AICombatFlee.FlightEndStep.RangedWalk && stuck.last == AICombatFlee.FlightEndStep.Limit,
            $"CSE 검수 4 B4 frames: aggro end + in the Shaman's range — the body walks from the first frame ({go.first}), out of range at {go.at:F1}s → Escaped ({go.last}) before 30 s; a body that cannot move walks until the limit ({stuck.last} at {stuck.at:F1}s)");
        string fl = Code(Src("AICombatScriptSkill.Flee.cs"));
        int iSw = fl.IndexOf("switch (AICombatFlee.EndStep(_fRangedWalk, rn != null || rDodge && _fRangedWalk, now - _fStartAt >= limit, aggroOff && !rDodge, clearDue && !rDodge))", StringComparison.Ordinal)   /* R 몸: the ends wait for a shot being stepped out of (CRT) */, iSt = fl.IndexOf("bool stillNear = chaser != null && chaser.Dist < P.FleeClearTiles;", StringComparison.Ordinal);
        Program.Check(iSw > 0 && iSt > iSw && fl.Contains("var rw = RangedWalk(server, player, sense, rf, now);") && fl.Contains("return rw; }") && !fl.Contains("if (!retreating && AICombatFlee.AggroOff(now, lastAggro, _fStartAt, P)) return FleeEnd("),
            "CSE 검수 4 B4 wiring: the flight's ends go through EndStep; the ranged walk returns this frame's walk (the old aggro end that stood still is gone)");
        // S14: the walk away turns off another enemy's zone ahead
        {
            var others = new List<KeepAwayFoe> { new KeepAwayFoe(1.5f, 0f, 1.2f) };   // a Caveling right where straight away leads
            var d0 = AICombatFlee.RangedWalkDir(0f, 0f, 1f, 0f, new List<KeepAwayFoe>(), P.RangedWalkLook, out float t0);
            var d1 = AICombatFlee.RangedWalkDir(0f, 0f, 1f, 0f, others, P.RangedWalkLook, out float t1);
            float px = d1.x * P.RangedWalkLook, py = d1.y * P.RangedWalkLook;
            Program.Check(t0 == 0f && Math.Abs(d0.x - 1f) < 1e-4f && t1 != 0f && Math.Sqrt((px - 1.5f) * (px - 1.5f) + py * py) >= 1.2f && d1.x > 0f,
                $"CSE 검수 4 S14: straight away when it is free; another enemy's zone ahead → the smallest turn that stays out of it ({t1:F0}°)");
        }
        // S15: one eat in the quiet after a HEALTH flight's escape
        {
            var st = new CombatScriptState(3); st.BeginFight(1, 0f); st.TakeOver(0f); st.FleeHealth = true; st.EscapeEnd(4f);
            bool d1 = AICombatScript.QuietEatDue(st, 4.5f, -999f, P), d2 = AICombatScript.QuietEatDue(st, 5f, 4f, P), d3 = AICombatScript.QuietEatDue(st, 9.5f, -999f, P);
            var nh = new CombatScriptState(4); nh.BeginFight(1, 0f); nh.TakeOver(0f); nh.FleeHealth = false; nh.EscapeEnd(4f);
            string bh = Code(Src("AIBrain.CombatScript.cs"));
            Program.Check(d1 && !d2 && !d3 && !AICombatScript.QuietEatDue(nh, 4.5f, -999f, P) && bh.Contains("AIBody.StartSkill(server, player, new EatSkill(id, food.Variation), now);") && bh.Contains("int k = AICombatDecide.PickFoodOrPotion(foods, h.health, max, missing, P, out string potWhy, () => AICombatArms.HealBuffLeft(server, player, new CombatFood { HealsOverTime = true }, now));"),   // 전투 물약 2026-11-25: the no-waste pick with the potions kept
                "CSE 검수 4 S15: after a health flight's escape the script eats once in the 5 s quiet (the no-waste pick, by the eat skill); not twice, not after the quiet, not after a non-health flight");
        }
    }

    // ======================================================================================== 재검수 (code-review-2.md: B3, I5)
    public static void RunReview2()
    {
        var P = new CombatScriptParams();
        // B3: a ⑦b fight answers every no-progress door; ① keeps its one answer (then the 2b release, as before)
        Program.Check(AICombatScript.StuckAnswerDue(0, CombatFightCategory.Melee1, P) && !AICombatScript.StuckAnswerDue(1, CombatFightCategory.Melee1, P) && AICombatScript.StuckAnswerDue(1, CombatFightCategory.Jump, P) && AICombatScript.StuckAnswerDue(5, CombatFightCategory.Jump, P),
            "CHO 재검수 B3: the no-progress door's answer — ① once (then released as before), ⑦b every time (never released)");
        string sk = Code(Src("AICombatScriptSkill.cs")), sj = Code(Src("AICombatScriptSkill.Jump.cs"));
        Program.Check(sk.Contains("else if (a == CombatHandAnswer.FightOn) { _st.TargetHpAt = now; return BodyInput.Idle; }") && sj.Contains("_st.JumpKeepingAway = o.State == CombatJumpState.KeepAway || o.State == CombatJumpState.Relocate;"),
            "CHO 재검수 B3 wiring: the 'cannot flee' FightOn answer starts the progress clock again; a Relocate frame counts as keeping away (the door, the 8 s)");
        {
            // the door itself: after the FightOn answer the clock is new — no second 'stuck' in the next frame
            var st = new CombatScriptState(4); st.BeginFight(1, 0f); st.TakeOver(0f);
            bool s0 = st.Stuck(15f, P); st.TargetHpAt = 15f; bool s1 = st.Stuck(15.02f, P), s2 = st.Stuck(30.1f, P);
            st.JumpKeepingAway = true; bool s3 = st.Stuck(60f, P);
            Program.Check(s0 && !s1 && s2 && !s3, "CHO 재검수 B3: stuck at 15 s; the clock taken again → not stuck the next frame (15 s more); keeping away (KeepAway / Relocate) never stuck");
        }
        // I5: a hold with no melee weapon (or a jump kind's) tries the flight again — once the 15 s hold is over, then 1 → 2 → 4 s apart
        {
            var st = new CombatScriptState(6); st.BeginFight(1, 0f); st.TakeOver(0f); st.HoldNoStrike = true; st.MeleeSlot = -1; st.Category = CombatFightCategory.Melee1;
            st.LatchCannotFlee("① test", 0f, P);
            bool d0 = AICombatScript.HoldRetryDue(st, 10f, P), d1 = AICombatScript.HoldRetryDue(st, 15.1f, P);
            st.HoldRetryAt = 15.1f; st.HoldRetryTries = 1; st.LatchCannotFlee("again", 15.1f, P);
            bool d2 = AICombatScript.HoldRetryDue(st, 15.6f, P), d3 = AICombatScript.HoldRetryDue(st, 16.2f, P);
            st.HoldRetryAt = 16.2f; st.HoldRetryTries = 2; bool d4 = AICombatScript.HoldRetryDue(st, 17.5f, P), d5 = AICombatScript.HoldRetryDue(st, 18.3f, P);
            var armed = new CombatScriptState(7); armed.BeginFight(1, 0f); armed.TakeOver(0f); armed.HoldNoStrike = true; armed.MeleeSlot = 3; armed.Category = CombatFightCategory.Melee1;
            var jump = new CombatScriptState(8); jump.BeginFight(1, 0f); jump.TakeOver(0f); jump.HoldNoStrike = true; jump.MeleeSlot = 3; jump.Category = CombatFightCategory.Jump;
            Program.Check(!d0 && d1 && !d2 && d3 && !d4 && d5 && !AICombatScript.HoldRetryDue(armed, 99f, P) && AICombatScript.HoldRetryDue(jump, 99f, P),
                "CSW 재검수 I5: the hold with no melee weapon tries the flight again after the 15 s 'cannot flee' hold, then 1, 2 … s apart; an armed ① hold (the fleerest) does not; a jump kind's hold does");
            Program.Check(sk.Contains("if (HoldRetryGo(sense, target, now, server, player)) return Flee(server, player, now);") && sk.Contains("_st.HoldNoStrike = false; _st.FleeOrder = true; _st.HoldRetryTries = 0;") && sk.Contains("COMBAT-SCRIPT holdRetry go fight=#"),
                "CSW 재검수 I5 wiring: a way found ends the hold and the body runs (quiet tries, one line when it goes)");
        }
    }

    // ======================================================================================== 검수 1 (CHO · CSE)
    public static void RunReview1()
    {
        var P = new CombatScriptParams();
        // I4: a boss among several that target me — the boss's flight first
        {
            var minion = new CombatThreatInfo { Name = "Caveling", Known = true, Melee = true, Facts = GameFactsHit.Found };
            var boss = new CombatThreatInfo { Name = "Malugaz", Known = true, Melee = true, Boss = true, Facts = GameFactsHit.Found, OtherAttacks = "mortar" };
            Program.Check(AICombatScript.BossIndex(new[] { minion, boss }) == 1 && AICombatScript.BossIndex(new[] { minion, minion }) == -1 && AICombatScript.BossIndex(new CombatThreatInfo[0]) == -1
                && AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 2, Foe = default, HasMelee = true }) == CombatFightCategory.Many,
                "CHO 검수 1 I4: a boss with a minion (⑥ by the count) is found among those that target me — the boss's flight comes first");
            string bh = Code(Src("AIBrain.CombatScript.cs"));
            Program.Check(bh.Contains("int bossAt = AICombatScript.BossIndex(run.Mine);") && bh.Contains("if (boss) held = run.MineFoes[bossAt];"), "CHO 검수 1 I4 wiring: the leave judges the boss before the count, the flight is from the boss");
        }
        // I2: the leave whose answer is to try again keeps its health reason and the third flight's retreat
        {
            Program.Check(AICombatScript.LeaveRetreat(true, CombatHandAnswer.Flee) && AICombatScript.LeaveRetreat(true, CombatHandAnswer.FleeRetry) && !AICombatScript.LeaveRetreat(true, CombatHandAnswer.Hold) && !AICombatScript.LeaveRetreat(false, CombatHandAnswer.FleeRetry),
                "CSE 검수 1 I2: the third flight's retreat holds for the flight tried again too");
            var f = new CombatP1aTests.LFake { Safety = CombatSafety.Unsupported, Cat = CombatFightCategory.OtherKind, Leave = true, LeaveAnswer = CombatHandAnswer.FleeRetry, Retreat = true };
            f.St.BeginFight(1, 0f); f.St.FleeHealth = false; f.St.FleeWhy = "old"; f.St.Hold("held", f.Cat, 0f);
            var o = f.Run(f.In(1f, leave: true));
            Program.Check(o.Start && o.LeaveTake && f.St.FleeRetry && f.St.FleeHealth && f.St.FleeWhy == "이탈 규칙" && f.St.RetreatToEnd && !f.St.FleeOrder,
                "CSE 검수 1 I2: ⑦c rest → FleeRetry — the health reason and why are the leave's (the retry's flight counts as a health escape), RetreatToEnd set for its flight");
            string bh = Code(Src("AIBrain.CombatScript.cs"));
            Program.Check(bh.Contains("RetreatToEnd = AICombatScript.LeaveRetreat(retreat, ans),"), "CSE 검수 1 I2 wiring: the leave's take passes the retreat for Flee and FleeRetry");
        }
        // I3 (HEAD 결정, 설계 3.7 G2): no melee weapon (bow only / nothing) runs away in every category the valve passes; no way → the table (hold)
        {
            string bh = Code(Src("AIBrain.CombatScript.cs")), fl = Code(Src("AICombatScriptSkill.Flee.cs"));
            Program.Check(bh.Contains("if (taking && safety == CombatSafety.Ok && !retakeWaits && noMelee)") && bh.Contains("pass = true; fleeHealth = false; jumpFlee = true; noMelee = false;") && bh.Contains("if (jumpFlee && !flee) passAnswer = AICombatHandoff.CannotFleeAnswer(cat, CombatScriptSkill.LastResortPick(server, player, run.St, now, run.St.CannotFleeWhy));")
                && fl.Contains("|| _st.Category == CombatFightCategory.Jump || !_st.HasArm ? AICombatHandoff.CannotFleeAnswer"),
                "CHO 검수 1 I3: a bow-only (or arms-less) member runs away from every category the valve passes (not the decision model's: G2 closed from P2); no way to run → hold; its flight's 'cannot flee' is the table");
            Program.Check(AICombatHandoff.CannotFleeAnswer(CombatFightCategory.RangedOnly, false) == CombatHandAnswer.Hold && AICombatHandoff.CannotFleeAnswer(CombatFightCategory.Charge, false) == CombatHandAnswer.Hold,
                "CHO 검수 1 I3: ② (a melee kind, bow only) and ⑦a without a melee weapon hold when there is no way to run");
        }
    }
}
