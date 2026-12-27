// CHO: 전투 스크립트 2c-p (2026-11-15; design-2c.md 개정 3 — 8.3 the hand-back branches, 16.2 the fight category, 11.3 the
// count lines; review design-2c-review.md 2판 재검수 중-B). What is checked:
//   - Core/AICombatHandoff.cs: categories, supported kinds and the hand-back table
//   - the hook (Core/AICombatScript.Hook): a refused fight is HELD, not released — looked at again at events (a threat gone at
//     once), taken again when the valve passes (re-take after the third enemy of a 1:1 is gone), also when it was refused
//     while in charge; ⑦ (a charging kind) is never taken while the valve says no; SafetyRetakeOn = false is the 2b release
//   - a leave that cannot run: FightOn / Hold are taken (the script's answer), LetGo is released as before
//   - the state: the hold body is never 'stuck', its end starts the progress clock again; Release clears a hold
//   - the hold body in the duel model (the product's AICombatBody.Step with NoStrike): no swing, no hit taken
//   - the round line's downBy= (AIDownCause.DownByWord) and the wiring in the Unity sources, the scenes, the tally tool
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static partial class CombatHandoffTests
{
    static string Src(string name) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
    static string Code(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"//[^\n]*", "");

    sealed class HFake
    {
        public readonly CombatScriptState St = new CombatScriptState(7);
        public CombatScriptParams Pm = new CombatScriptParams();
        public bool FightOn = true; public int FightN = 1;
        public CombatSafety Safety = CombatSafety.Ok; public int Threats = 1, Mine = 1; public CombatFightCategory Cat = CombatFightCategory.Melee1;
        public bool Pass, Flee, FleeHealth, NoMelee; public CombatHandAnswer Answer = CombatHandAnswer.None; public bool LeaveNow, LeaveBoss; public CombatHandAnswer LeaveAnswer = CombatHandAnswer.Flee;
        public int Observes; public bool LastTaking;
        public CombatHookOut Run(CombatHookIn i) => AICombatScript.Hook(i, St, Pm, taking =>
        {
            Observes++; LastTaking = taking;
            return new CombatObserved { FightOn = FightOn, FightN = FightN, Threats = Threats, Mine = Mine, Safety = Safety, SafetyWhy = "why", NoMelee = NoMelee, Pass = Pass, PassWhy = "leave", Flee = Flee, FleeHealth = FleeHealth, PassAnswer = Answer, Category = Cat, LeaveNow = LeaveNow, LeaveBoss = LeaveBoss, LeaveAnswer = LeaveAnswer, LeaveWhy = LeaveNow ? "boss" : "" };
        }, () => FightOn, () => false);
        public CombatHookIn In(float now, bool mine = false, bool ev = false, bool urgent = false, bool cand = true)
            => new CombatHookIn { Supported = true, FightOn = FightOn, FightN = FightN, SkillMine = mine, Event = ev, Urgent = urgent, Candidate = cand, LightThreat = true, Now = now, TargetFlip = ev };
    }

    static CombatThreatInfo T(string name, bool melee = true, bool jump = false, bool range = false, bool charge = false, bool touch = false, bool boss = false, bool off = false, bool known = true, GameFactsHit facts = GameFactsHit.Found, string other = "")
        => new CombatThreatInfo { Name = name, Known = known, Melee = melee, Jump = jump, Range = range, Charge = charge, Touch = touch, Boss = boss, MeleeDisabled = off, Facts = facts, OtherAttacks = other };

    public static void Run()
    {
        var P = new CombatScriptParams();
        MeleeMany();

        // ---- 16.2: the category of one fight
        var caveling = T("Caveling");
        Func<CombatThreatInfo, bool, bool, CombatFightCategory> C1 = (t, melee, other) => AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = t, HasMelee = melee, HasOtherArm = other });
        Program.Check(C1(caveling, true, false) == CombatFightCategory.Melee1 && C1(caveling, false, true) == CombatFightCategory.RangedOnly && C1(caveling, false, false) == CombatFightCategory.NoWeapon,
            "CHO category: one melee-only kind targets me — ① with a melee weapon / tool, ② with only another arm (2c-1), ③ with nothing (the script runs away)");
        Program.Check(AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 2, HasMelee = true }) == CombatFightCategory.Many && AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 0, Others = 1 }) == CombatFightCategory.Guard && AICombatHandoff.CategoryOf(new CombatCategoryIn()) == CombatFightCategory.None,
            "CHO category: two that target me ⑥, only after the host or a mate ⑤, none —");
        var brute = T("MushroomBrute", melee: false, other: "charge"); brute.CommitKnown = true;
        var bruteOff = T("MushroomBrute", melee: false, other: "charge");
        var slime = T("AggressiveSlimeBlob", melee: false, jump: true, other: "jump");
        var slimeBoss = T("SlimeBoss", melee: false, boss: true, other: "bossJump,boss"); var otherBoss = T("Boss3058", boss: true, other: "mortar");
        var mortar = T("Mortar", other: "mortar"); var ranged = T("Ranged", range: true); var touch = T("Touch", touch: true); var offMelee = T("Off", off: true);
        var unread = T("Unread", known: false); var noData = T("NoData", facts: GameFactsHit.None); var many = T("Many", facts: GameFactsHit.Ambiguous); var voidBrute = T("VoidBrute", charge: true);
        Program.Check(C1(brute, true, false) == CombatFightCategory.Charge && C1(bruteOff, true, false) == CombatFightCategory.OtherKind && C1(voidBrute, true, false) == CombatFightCategory.OtherKind && C1(slime, true, false) == CombatFightCategory.Jump
            && C1(slimeBoss, true, false) == CombatFightCategory.SlimeBoss && C1(otherBoss, true, false) == CombatFightCategory.Boss
            && C1(mortar, true, false) == CombatFightCategory.OtherKind && C1(ranged, true, false) == CombatFightCategory.OtherKind && C1(touch, true, false) == CombatFightCategory.OtherKind && C1(offMelee, true, false) == CombatFightCategory.OtherKind
            && C1(unread, true, false) == CombatFightCategory.UnknownKind && C1(noData, true, false) == CombatFightCategory.UnknownKind && C1(many, true, false) == CombatFightCategory.UnknownKind,
            "CHO category: only CommitOk (MushroomBrute with CommitKnown) is ⑦a Charge; non-beast/uncommitted charge is ⑦c OtherKind; slime ⑦b; SlimeBoss ⑧a; other boss ⑧b; mortar/ranged/touch/offMelee ⑦c; unread/noData/ambiguous ⑨");
        {
            // the category and the safety valve give the same answer (one judgement — the valve is what takes / holds)
            bool same = true; string bad = "";
            foreach (var t in new[] { caveling, brute, bruteOff, slime, slimeBoss, otherBoss, mortar, ranged, touch, offMelee, unread, noData, many, voidBrute })
            {
                var sv = AICombatScript.Safety(new[] { t }, 0, true, P, out _);
                var c = C1(t, true, false);
                bool ok = sv == CombatSafety.Ok ? c == CombatFightCategory.Melee1 || c == CombatFightCategory.Jump || c == CombatFightCategory.Charge : sv == CombatSafety.UnknownKind ? c == CombatFightCategory.UnknownKind : !AICombatHandoff.ScriptTakes(c);
                if (!ok) { same = false; bad += $" {t.Name}:{sv}/{c}"; }
            }
            var two = AICombatScript.Safety(new[] { caveling, caveling }, 0, true, P, out _);
            Program.Check(same && two == CombatSafety.ManyThreats, $"CHO category = the safety valve: Ok ⇔ ①/⑦b/⑦a(CommitOk), UnknownKind ⇔ ⑨, every other refusal is a category the dedicated 1:1 bodies do not take{bad}");
        }
        Program.Check(AICombatHandoff.ScriptTakes(CombatFightCategory.Melee1) && AICombatHandoff.ScriptTakes(CombatFightCategory.NoWeapon)
            && !AICombatHandoff.ScriptTakes(CombatFightCategory.Charge) && AICombatHandoff.ScriptTakes(CombatFightCategory.Jump) && !AICombatHandoff.ScriptTakes(CombatFightCategory.SlimeBoss) && !AICombatHandoff.ScriptTakes(CombatFightCategory.Boss)
            && !AICombatHandoff.ScriptTakes(CombatFightCategory.Many) && AICombatHandoff.ScriptTakes(CombatFightCategory.RangedOnly) && AICombatHandoff.ScriptTakes(CombatFightCategory.MagicOnly) && !AICombatHandoff.ScriptTakes(CombatFightCategory.UnknownKind),
            "CHO ScriptTakes (2c-p; P2): ① ③ and ⑦b (the jump body) — ⑦a only for the charge body's kind, ⑧ bosses are not taken by a body (P1a: run away from), ② ④ from 원거리 R1 (② shoots, ④ runs away), ⑥ stage 5's");
        Program.Check(AICombatHandoff.Word(CombatFightCategory.Melee1) == "①melee" && AICombatHandoff.Word(CombatFightCategory.Charge) == "⑦a-charge" && AICombatHandoff.Word(CombatFightCategory.None) == "-", "CHO category words for the lines (cat=)");

        // ---- 8.3 (C3): no decider hand-off — Stuck always Flee, NonHealthCannotFlee uses CannotFleeAnswer, SafetyRefused/NoThreatHurt return None
        var M = CombatFightCategory.Melee1;
        Program.Check(AICombatHandoff.Answer(CombatHandBranch.SafetyRefused, CombatFightCategory.Many) == CombatHandAnswer.None
            && AICombatHandoff.Answer(CombatHandBranch.SafetyRefused, CombatFightCategory.Charge) == CombatHandAnswer.None
            && AICombatHandoff.Answer(CombatHandBranch.SafetyRefused, CombatFightCategory.Many, false) == CombatHandAnswer.None,
            "CHO 8.3 (C3) safety refusal: returns None (no SafetyHold / no decider hand-off)");
        Program.Check(AICombatHandoff.Answer(CombatHandBranch.Stuck, M) == CombatHandAnswer.Flee && AICombatHandoff.Answer(CombatHandBranch.NonHealthCannotFlee, M) == CombatHandAnswer.FightOn,
            "CHO 8.3 (①): 15 s no progress → run away, a non-health leave with no way to run → fight on");
        Program.Check(AICombatHandoff.Answer(CombatHandBranch.NoThreatHurt, M) == CombatHandAnswer.None && AICombatHandoff.Answer(CombatHandBranch.Emergency, M) == CombatHandAnswer.HandBack,
            "CHO 8.3 (C3): hurt with no threat returns None, the emergency branch returns HandBack");
        bool stuckAllFlee = true, nonHealthNoNone = true;
        foreach (CombatFightCategory c in Enum.GetValues(typeof(CombatFightCategory)))
        {
            if (AICombatHandoff.Answer(CombatHandBranch.Stuck, c) != CombatHandAnswer.Flee) stuckAllFlee = false;
            var nh = AICombatHandoff.Answer(CombatHandBranch.NonHealthCannotFlee, c);
            if (nh == CombatHandAnswer.None || nh == CombatHandAnswer.SafetyHold || nh == CombatHandAnswer.HandBack) nonHealthNoNone = false;
        }
        Program.Check(stuckAllFlee && nonHealthNoNone, "CHO 8.3 (C3): Stuck returns Flee for all categories (including Charge); NonHealthCannotFlee never returns None/SafetyHold/HandBack");

        // ---- the hook (C3 no-freeze): safety refusal never holds or releases; falls back to CannotFleeAnswer / stays in charge
        {
            var f = new HFake { Safety = CombatSafety.ManyThreats, Threats = 2, Mine = 2, Cat = CombatFightCategory.Many };
            var st = f.St;
            var o = f.Run(f.In(1f));
            Program.Check(o.Observed && !o.HeldNow && !o.ReleasedNow && o.Handled && o.Start && !st.SafetyHeld && !st.Released && st.InCharge && st.PassAnswer == CombatHandAnswer.FleeRetry,
                "CHO hook (C3): ManyThreats at take falls back to CannotFleeAnswer (FleeRetry), never SafetyHeld or Released");
            // Refused while in charge: stays in charge, never held or released
            f.Safety = CombatSafety.Unsupported; f.Mine = 2; f.Threats = 2; f.Cat = CombatFightCategory.OtherKind;
            o = f.Run(f.In(2f, true, true));
            Program.Check(o.Observed && !o.HeldNow && !o.ReleasedNow && o.Handled && st.InCharge && !st.SafetyHeld && !st.Released,
                "CHO hook (C3): safety refusal while in charge stays in charge (no SafetyHold, no Release)");
            // Pure RetakeDue helper checks preserved
            {
                var stable = new CombatScriptState(1) { OkSince = 1f };
                var gone = new CombatScriptState(2) { CauseGone = true };
                Program.Check(!AICombatScript.RetakeDue(stable, 1f + P.RetakeStableSeconds - 0.01f, P)
                    && AICombatScript.RetakeDue(stable, 1f + P.RetakeStableSeconds, P)
                    && AICombatScript.RetakeDue(gone, 1f, P),
                    "CHO retakes at the stable interval or immediately when the threat is gone");
            }
            // a new fight starts from nothing
            f.FightN = 2; f.Safety = CombatSafety.Ok; f.Mine = 1; f.Cat = CombatFightCategory.Melee1;
            o = f.Run(f.In(9f));
            Program.Check(o.Start && !o.Retake && st.FightN == 2 && st.Retakes == 0 && st.SafetyHolds == 0 && !st.SafetyHeld && st.InCharge, "CHO hook: a new fight starts cleanly (BeginFight)");
        }

        // ---- 2bfix: AfterBlock mode closure with new fight number
        {
            var c = new HFake { Safety = CombatSafety.Ok, Threats = 1, Mine = 1, Cat = CombatFightCategory.Melee1 };
            c.Run(c.In(1f));
            var cb = c.In(2f); cb.Held = true; var cb1 = c.Run(cb);
            float cmLast = 1.4f, sdLast = -999f;
            var close = AICombatMode.AfterBlock(true, ref cmLast, false, ref sdLast, "hold", -999f, 6f, out _);
            c.FightOn = false; var cOff = c.Run(c.In(6f));
            c.FightOn = true; c.FightN = 2; var cNew = c.Run(c.In(6.5f));
            Program.Check(close == AICombatMode.BlockClose.Closed && !cb1.Observed && !cOff.Start && !cOff.Observed && cNew.Start && c.St.FightN == 2 && c.St.InCharge,
                "CHO after a block: hold closes mode and next enemy opens a new fight cleanly");
            float kLast = 1.4f, kSd = -999f;
            var keep = AICombatMode.AfterBlock(true, ref kLast, false, ref kSd, "detonate-lock", 5f, 5.5f, out _);
            Program.Check(keep == AICombatMode.BlockClose.Kept, "CHO after a block: recent hit during detonation lock keeps fight");
        }
        {
            // a leave that cannot run (Pass without Flee): the script's answer (C3: never releases, uses fallback CannotFleeAnswer)
            var f = new HFake { Pass = true, Answer = CombatHandAnswer.FightOn };
            var o = f.Run(f.In(1f));
            Program.Check(o.Start && o.Answered && o.Handled && f.St.InCharge && f.St.PassAnswer == CombatHandAnswer.FightOn && !f.St.HoldNoStrike && f.St.Answers == 1 && !f.St.Released, "CHO hook: a non-health leave with no way to run — taken to fight on");
            var h = new HFake { Pass = true, FleeHealth = true, Answer = CombatHandAnswer.Hold };
            o = h.Run(h.In(1f));
            Program.Check(o.Start && o.Answered && h.St.HoldNoStrike && h.St.PassAnswer == CombatHandAnswer.Hold, "CHO hook: hold answer — taken to hold the place (no strike)");
            var l = new HFake { Pass = true, Answer = CombatHandAnswer.None };
            o = l.Run(l.In(1f));
            Program.Check(o.Start && o.Answered && !o.ReleasedNow && !l.St.Released && l.St.InCharge && l.St.PassAnswer == CombatHandAnswer.FightOn, "CHO hook (C3): Pass with None answer falls back to CannotFleeAnswer (FightOn), never released");
            var n = new HFake { Pass = true, NoMelee = true, Answer = CombatHandAnswer.None };
            o = n.Run(n.In(1f));
            Program.Check(o.Start && o.Answered && !o.ReleasedNow && !n.St.Released && n.St.HoldNoStrike && n.St.PassAnswer == CombatHandAnswer.Hold, "CHO hook (C3): NoMelee falls back to CannotFleeAnswer(cat, false) -> Hold, never released");
            var fl = new HFake { Pass = true, Flee = true, Answer = CombatHandAnswer.FightOn };
            o = fl.Run(fl.In(1f));
            var fh = new HFake { Pass = true, Flee = true, FleeHealth = true, Answer = CombatHandAnswer.FightOn };
            fh.Run(fh.In(1f));
            Program.Check(o.Start && fl.St.FleeOrder && fl.St.FleeFightOn && !o.Answered && fh.St.FleeOrder && !fh.St.FleeFightOn, "CHO hook: a non-health leave that can run is taken to run, and fights on if the flight finds no way (FleeFightOn); a health leave keeps its own rule");
            var rh = new HFake { Pass = true, FleeHealth = true, Answer = CombatHandAnswer.Hold };
            o = rh.Run(rh.In(3f));
            var rf = new HFake { Pass = true, FleeHealth = true, Answer = CombatHandAnswer.FightOn };
            var rfo = rf.Run(rf.In(3f));
            Program.Check(o.Start && rh.St.HoldNoStrike && Math.Abs(rh.St.HoldStartAt - 3f) < 1e-4f && rfo.Start && !rf.St.HoldNoStrike && rf.St.StuckIgnoresHurt,
                "CHO hook: cannot-flee hold sets HoldNoStrike/HoldStartAt; fight-on sets StuckIgnoresHurt");
            var nt = new HFake();
            o = nt.Run(nt.In(1f));
            Program.Check(o.Start && !o.Answered && !o.Retake && nt.St.PassAnswer == CombatHandAnswer.None && !nt.St.HoldNoStrike && nt.St.Answers == 0, "CHO hook: an ordinary take is no answer and no retake");
        }

        // ---- the state
        {
            var st = new CombatScriptState(5);
            st.BeginFight(1, 0f); st.TakeOver(0f); st.HoldNoStrike = true;
            Program.Check(!st.Stuck(30f, P), "CHO state: the hold body is never 'stuck' (it does not strike on purpose)");
            st.EndHold(30f);
            Program.Check(!st.HoldNoStrike && !st.Stuck(44f, P) && st.Stuck(45.1f, P), "CHO state: the hold's end starts the progress clock again (stuck 15 s after it)");
            var sh = new CombatScriptState(8); sh.BeginFight(1, 0f); sh.TakeOver(0f); sh.StuckIgnoresHurt = true;
            sh.Progress(3, 100, false, 0f); sh.Progress(3, 100, true, 10f);
            var sn = new CombatScriptState(9); sn.BeginFight(1, 0f); sn.TakeOver(0f); sn.Progress(3, 100, false, 0f); sn.Progress(3, 100, true, 10f);
            var sc = new CombatScriptState(10); sc.BeginFight(1, 0f); sc.TakeOver(0f); sc.LatchCannotFlee("①", 0f, P); sc.Progress(3, 100, false, 0f); sc.Progress(3, 100, true, 10f);
            Program.Check(sh.Stuck(15.1f, P) && !sn.Stuck(11.9f, P) && sn.Stuck(12.1f, P) && sn.StuckIsOneSided(12.1f, P) && !sc.Stuck(14.9f, P) && sc.Stuck(25.1f, P),
                "CHO state: one-sided no-damage hurt triggers stuck at 12s unless CannotFlee is latched (15s latch prevents 12s re-trigger loop)");
            var s2 = new CombatScriptState(6); s2.BeginFight(1, 0f); s2.Hold("x", CombatFightCategory.Many, 1f);
            s2.Release("host", 2f);
            Program.Check(s2.Released && !s2.SafetyHeld, "CHO state: a release ends a hold (released wins: no retake after the host's stop)");
            var s3 = new CombatScriptState(7); s3.BeginFight(1, 0f); s3.Hold("x", CombatFightCategory.Many, 1f); s3.TakeOver(2f);
            Program.Check(s3.Retakes == 1 && !s3.SafetyHeld && s3.InCharge && s3.HeldAt == 1f, "CHO state: a take after a hold is a retake");
            Program.Check(s3.BeginFight(2, 3f) && s3.Retakes == 0 && s3.SafetyHolds == 0 && s3.Answers == 0 && s3.StuckAnswers == 0 && !s3.FleeFightOn && s3.PassAnswer == CombatHandAnswer.None, "CHO state: a new fight clears the 2c-p numbers");
        }

        // ---- the hold body in the duel model (the product's AICombatBody.Step with NoStrike)
        {
            var d = new CombatBodyTests.BodyDuel { NoStrike = true };
            d.Run(30f);
            Program.Check(d.Swings == 0 && d.Hits == 0 && d.FoeHp == 510 && d.Tells >= 3 && !d.States.Contains(CombatBodyState.Strike), $"CHO duel: the hold body (NoStrike) — 30 s against the Caveling: no swing, hit {d.Hits} times, {d.Tells} wind-ups baited and dodged");
            d.NoStrike = false; d.Run(30f);
            Program.Check(d.FoeHp <= 0 && d.Hits == 0, $"CHO duel: … the rest is over (NoStrike off) — the same body kills it, hit {d.Hits} times");
            var late = new CombatBodyTests.BodyDuel { NoStrike = true, ReactTicks = 1 };
            late.Run(30f);
            Program.Check(late.Swings == 0 && late.Hits == 0, $"CHO duel: the hold body with its input one tick late — hit {late.Hits} times");
            // review-2cp 상-2: a body too late to dodge (6 ticks) — the skill's rule ends the hold at the first hit, then it strikes
            var slow = new CombatBodyTests.BodyDuel { NoStrike = true, ReactTicks = 12 };
            float holdEnd = -1f; int hitsInHold = 0;
            for (int n = 0; n < 1200 && slow.FoeHp > 0 && slow.Hp > 0; n++) { slow.Step(); if (slow.NoStrike && slow.Hits > 0) { slow.NoStrike = false; holdEnd = slow.T; hitsInHold = slow.Hits; } }
            Program.Check(hitsInHold == 1 && holdEnd > 0f && slow.Swings > 0 && slow.PerSwing > 0, $"CHO duel (review-2cp 상-2): a hold body that cannot dodge in time (input 0.6 s late) is hit once ({holdEnd:F1} s), then the hold ends and it fights ({slow.Swings} swings, foe hp {slow.FoeHp})");
            var one = AICombatBody.Step(new CombatBodyIn { Now = 1f, HasTarget = true, FoeX = 1.2f, Foe = new CombatFoeRead { Phase = 0, PhaseLeft = -1f, SinceTellEnd = -1f, CooldownLeft = 0.8f, Anticipation = 0.35f, CooldownMin = 1f, Range = 1.5f, Dist = 1.2f, HitMeAgo = -1f }, Zone = 2.88f, TargetsMe = true, SwingLen = 0.4f, HandReady = true, NoStrike = true }, new CombatBodyMemory(), P);
            Program.Check(one.State == CombatBodyState.Bait && !one.Primary && !one.GateOpen, "CHO body: NoStrike keeps the gate shut where the fighting body would strike (in reach, its cooldown 0.8 s)");
        }

        // ---- 11.3: downBy=
        {
            var e = new List<DownBy> { new DownBy { Kind = "enemy", Name = "MushroomBrute", Src = "game_attacker", Dmg = 58, N = 1 }, new DownBy { Kind = "enemy", Name = "Caveling", Dmg = 70, N = 1 } };
            var dot = new List<DownBy> { new DownBy { Kind = "dot", Name = "Poisoned(값 5)", Dmg = 5, N = 1 } };
            var unk = new List<DownBy> { new DownBy { Kind = "unknown", Name = AIDownCause.Unknown } };
            var sp = new List<DownBy> { new DownBy { Kind = "enemy", Name = "Slime Boss,x" } };
            Program.Check(AIDownCause.DownByWord(e, "") == "MushroomBrute" && AIDownCause.DownByWord(dot, "") == "dot:Poisoned" && AIDownCause.DownByWord(unk, "Caveling") == "Caveling"
                && AIDownCause.DownByWord(unk, "") == "unknown" && AIDownCause.DownByWord(null, "") == "unknown" && AIDownCause.DownByWord(sp, "") == "Slime_Boss_x",
                "CHO downBy= (11.3): the last hit's enemy kind (By lists it first), else what else it was (dot:Poisoned), else the one kind within reach, else unknown — one word");
        }

        // ---- the wiring in the Unity sources
        string hook = Src("AIBrain.CombatScript.cs"), skill = Src("AICombatScriptSkill.cs"), flee = Src("AICombatScriptSkill.Flee.cs"), arena = Src("AICombat.cs");
        string hookCode = Code(hook), skillCode = Code(skill), fleeCode = Code(flee);
        Program.Check(hookCode.Contains("var cat = CombatScriptCategoryOf(") && hookCode.Contains("return AICombatHandoff.CategoryOf(cin);") && hookCode.Contains("PassAnswer = passAnswer, Category = cat, RetreatToEnd = retreat };") && hookCode.Contains("AICombatHandoff.Answer(CombatHandBranch.NonHealthCannotFlee, cat)"),
            "CHO wiring: the heavy observation gives the hook the fight's category (via CombatScriptCategoryOf) and non-health cannot-flee answer");
        Program.Check(hookCode.Contains("COMBAT-SCRIPT safetyheld fight=#") && hookCode.Contains("COMBAT-SCRIPT retake fight=#") && hookCode.Contains("COMBAT-SCRIPT answer fight=#") && hookCode.Contains("cat={AICombatHandoff.Word(st.Category)} retakes={st.Retakes}"),
            "CHO wiring: the lines — safetyheld (why, cat), retake (why=, heldFor), answer, and the take line's cat= / retakes=");
        Program.Check(hookCode.Contains("&& !(cause == CombatEndCause.Released && st.SafetyHeld && !st.Released) && cause != CombatEndCause.Down) CombatScriptRound(") && hookCode.Contains("(st.Released || st.SafetyHeld && !st.InCharge) && st.FightN == run.Ep.FightN"),
            "CHO wiring: a hold's skill end writes no round line (the fight may be taken again; it comes at the fight's end) and the episode's sweep counts a hold as let go");
        int roundAt = hookCode.IndexOf("COMBAT-SCRIPT round fight=#", StringComparison.Ordinal), roundEnd = roundAt < 0 ? -1 : hookCode.IndexOf("AICombatRules.NoteOutcome(", roundAt, StringComparison.Ordinal);
        string round = roundAt > 0 && roundEnd > roundAt ? hookCode.Substring(roundAt, roundEnd - roundAt) : "";
        Program.Check(round.Contains(" holds={st.SafetyHolds} retakes={st.Retakes} heldAtEnd=") && round.Contains(" answers={st.Answers} stuckAnswers={st.StuckAnswers}") && round.TrimEnd().EndsWith("downByBoss={downBoss} downBy={downBy}\");")
            && hookCode.Contains("downBy = AIDownCause.DownByWord(ld.By, ld.Near);") && hookCode.Contains("if (AIVitals.Downs > run.Downs0 && ld != null)"),
            "CHO wiring (11.3): the round line ends with downByBoss= and downBy= (the down of THIS fight only), with holds= retakes= answers= before them");
        Program.Check(skillCode.Contains("if (_st.SafetyHeld && !_st.InCharge) return EndSelf(CombatSelfEnd.Released,") && skillCode.Contains("return HandleStuck(server, player, sense, target, sw, now, oneSided);") && skillCode.Contains("return Leave(server, player, sense, target, why, now, false, true, stuck: true);"),
            "CHO wiring (C3): 15 s without progress goes through HandleStuck -> Leave (no decider hand-off)");
        Program.Check(skillCode.Contains("if (fightOn && _st.HasArm && _st.CannotFlee(now))") && skillCode.Contains("_st.FleeFightOn = fightOn;") && fleeCode.Contains("bool fight = (_st.FleeHealth || _st.FleeFightOn) && _st.HasArm;"),
            "CHO wiring: that leave with no way to run fights on (at the leave and when the flight finds no way) — only with a weapon (원거리 R1: melee, or the ranged one the body shoots with)");
        Program.Check(skillCode.Contains("string end = hurt ? \"hit\" : now - _st.HoldStartAt >= P.HoldMaxSeconds ? \"cap\" : null;") && skillCode.Contains("else if (target != null && AICombatScript.OffTarget(target.TargetsMe, target.TargetsMeAt, StartTime, now, P))")
            && !Code(Src("AICombatRules.cs")).Contains("RestNoHealthLeave") && Code(Src("AICombatRules.cs")).Contains("RecoveryWait = AIBrain.CombatScriptRecoveryWait"),
            "CHO wiring: hold ends on hit or cap, ends stretch on offTarget; RecoveryWait replaces old FleeRest/RestNoHealthLeave");
        Program.Check(skillCode.Contains("private BodyInput HandleStuck(") && skillCode.Contains("_st.StuckIgnoresHurt = true;") && fleeCode.Contains("if (!_st.FleeHealth && !pending) _st.StuckIgnoresHurt = true;"),
            "CHO wiring (C3): HandleStuck unifies stuck handling without release; after a 'fight on' only my damage is progress");
        Program.Check(hookCode.Contains("bool retakeWaits = taking && safety == CombatSafety.Ok && run.St.SafetyHeld && !AICombatScript.RetakeDue(run.St, now, CombatScriptParams.Default);") && hookCode.Contains("if (taking && safety == CombatSafety.Ok && !retakeWaits) { try { pass = AICombatRules.Engage("),
            "CHO wiring: retakeWaits guard preserved for RetakeDue compatibility");
        Program.Check(hookCode.Contains("&& cause != CombatEndCause.Down) CombatScriptRound(") && hookCode.Contains("TargetFlip = targetFlip,"),
            "CHO wiring (review-2cp 중-3 · 상-1): a down's round line waits for the fight's end (the down is on record then: downBy=), the hook observes target flips");
        Program.Check(skillCode.Contains("NoStrike = _st.HoldNoStrike,") && !skillCode.Contains("RestNoHealthLeave") && !skillCode.Contains("CombatScriptFleeRestNow") && skillCode.Contains("_st.EndHold(now);")
            && !Code(Src("Core/AICombatScript.cs")).Contains("HealthFleeRestSeconds") && !Code(Src("Core/AICombatHandoff.cs")).Contains("FleeRestAnswer") && !Code(Src("Core/AICombatFlee.cs")).Contains("FleeRest("),
            "CHO wiring: hold body sets NoStrike and EndHold; all legacy FleeRest symbols removed");
        foreach (string site in new[] { "AIBrain.Candidates.Combat.cs", "AIBrain.Candidates.Follow.cs", "AIBrain.CombatChoices.cs", "AIBrain.Loop.cs" })
            Program.Check(!Src(site).Contains("AICombatHandoff") && !Src(site).Contains("ModelMayAttack"), $"CHO: {site} has no handoff attack branch");
        Program.Check(arena.Contains("else if (sub == \"drop\") DropCommand(server);") && arena.Contains("TEST-ONLY arena drop removed=1 kind={kind}") && arena.Contains("_madeOrder.RemoveAll(x => !em.Exists(x)); _madeOrder.Add(e);"),
            "CHO test command: /ai arena drop removes the last living enemy the test made (cs-retake's third enemy)");

        // ---- the scenes and the tally tool
        {
            const string file = "cs-retake";
            var rounds = new[] { "cs-retake-pre", "cs-retake-mid", "cs-retake-model" };
            string text = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "test-scripts", file + ".txt"));
            bool ok = AITestScriptRules.Parse(text, out var ls, out string er);
            Program.Check(ok && !ls.Exists(l => l.Kind == TestLineKind.Command && l.Text.Contains("nodeath")) && ls.Count(l => l.Text.Contains(" arena go ")) == rounds.Length && text.Contains("impl-2cp.md") && text.Contains("combat-script-tally.mjs") && text.Contains(@"AIPlayers\testcmds.on"),
                $"CHO scene {file}: a valid command script — one place per round (the same coordinates), no no-death, the 11.3 tally named, test commands enabled{(ok ? "" : ": " + er)}");
            foreach (string sc in rounds)
            {
                int Mk(bool b) => ls == null ? -1 : ls.FindIndex(l => l.Kind == TestLineKind.Mark && l.Begin == b && l.Name == sc);
                int bA = Mk(true), eA = Mk(false);
                int In(Predicate<TestLine> p) { if (ls == null || bA < 0 || eA < 0) return -1; for (int q = bA; q < eA; q++) if (p(ls[q])) return q; return -1; }
                int off = In(l => l.Text.EndsWith("hold off")), clr = In(l => l.Text.EndsWith("arena clear 100")), s1 = In(l => l.Text.EndsWith("arena spawn 1 Caveling 5")), s2 = In(l => l.Text.EndsWith(sc == "cs-retake-mid" ? "/ai gemini spawn Caveling ~2 ~0" : "arena spawn 1 Caveling 6 add")), drop = In(l => l.Text.EndsWith("arena drop"));
                bool WaitBetween(int first, int last) => first >= 0 && last > first && ls.FindIndex(first, last - first, l => l.Kind == TestLineKind.WaitSeconds) > first;
                bool shape = bA > 0 && s1 > bA && s2 > s1 && off > bA && clr > off && eA > clr && WaitBetween(clr, eA);
                if (sc == "cs-retake-pre") shape &= off > s2 && WaitBetween(off, drop) && WaitBetween(drop, clr);
                else if (sc == "cs-retake-mid") shape &= off > s1 && WaitBetween(off, s2) && WaitBetween(s2, drop) && WaitBetween(drop, clr);
                else shape &= off > s2 && drop < 0 && WaitBetween(off, clr);
                Program.Check(shape, $"CHO scene round {sc}: spawn, release, timed waits and cleanup in order, drop confined to the first two rounds");
            }
        }
        Program.Check(File.ReadAllText(Path.Combine(Repo.Root, "Tools", "test-scripts", "cs-retake.txt")).Contains("give CopperSword slot=0"), "CHO scene cs-retake: the copper sword (the first Caveling lives long enough)");
        // r2 2026-11-16 (plate B 11 of 14 thrown out: the second on the 6-tile ring was up to 11 tiles from the AI): plate B puts the
        // second 2 tiles beside the AI; the food the rounds drop (CavelingBread, Mushroom) is taken before plates B and C
        {
            AITestScriptRules.Parse(File.ReadAllText(Path.Combine(Repo.Root, "Tools", "test-scripts", "cs-retake.txt")), out var rl, out _);
            int Line(Predicate<TestLine> p, int from = 0) { for (int q = from; rl != null && q < rl.Count; q++) if (p(rl[q])) return q; return -1; }
            int bB = Line(l => l.Kind == TestLineKind.Mark && l.Begin && l.Name == "cs-retake-mid"), bC = Line(l => l.Kind == TestLineKind.Mark && l.Begin && l.Name == "cs-retake-model");
            int eA = Line(l => l.Kind == TestLineKind.Mark && !l.Begin && l.Name == "cs-retake-pre"), eB = Line(l => l.Kind == TestLineKind.Mark && !l.Begin && l.Name == "cs-retake-mid");
            bool Food(int a, int b) => Line(l => l.Text == "/ai gemini take CavelingBread", a) is int x && x > a && x < b && Line(l => l.Text == "/ai gemini take Mushroom", a) is int y && y > a && y < b;
            Program.Check(bB > 0 && Line(l => l.Text == "/ai gemini spawn Caveling ~2 ~0", bB) is int nb && nb > bB && nb < eB && Food(eA, bB) && Food(eB, bC)
                && Line(l => l.Text == "/ai gemini take CavelingBread") < eA,
                "CHO scene cs-retake r2: plate B's second Caveling 2 tiles from the AI; CavelingBread / Mushroom taken at the start and before plates B and C");
        }
        string readme = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "test-scripts", "README.md"));
        Program.Check(readme.Contains("cs-retake-mid") && readme.Contains("`cs-retake.txt`") && readme.Contains("combat-script-tally.mjs"), "CHO README: the retake rounds and the 11.3 tally are described");
        string tally = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "combat-script-tally.mjs")), gates = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "core-tests", "gates.sh"));
        Program.Check(tally.Contains("downBy=") && tally.Contains("selftest") && gates.Contains("combat-script-tally.mjs\" selftest"), "CHO 11.3: Tools/combat-script-tally.mjs reads the count lines (selftest in the gates)");
    }
}
