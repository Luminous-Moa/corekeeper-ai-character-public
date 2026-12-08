// CHO: 전투 스크립트 2c-p (2026-11-15; design-2c.md 개정 3 — 8.3 the hand-back branches, 16.2 the fight category, 11.3 the
// count lines; review design-2c-review.md 2판 재검수 중-B). What is checked:
//   - Core/AICombatHandoff.cs: CategoryOf over the safety valve's kinds (the same answer as the valve), ScriptTakes (⑦⑧ stay
//     the decision model's: 사용자 결정 E5 (b)), Answer = the 8.3 table
//   - the hook (Core/AICombatScript.Hook): a refused fight is HELD, not released — looked at again at events (a threat gone at
//     once), taken again when the valve passes (re-take after the third enemy of a 1:1 is gone), also when it was refused
//     while in charge; ⑦ (a charging kind) is never taken while the valve says no; SafetyRetakeOn = false is the 2b release
//   - a leave that cannot run: FightOn / Hold are taken (the script's answer), LetGo is released as before
//   - the state: the hold body is never 'stuck', its end starts the progress clock again; Release clears a hold
//   - the hold body in the duel model (the product's AICombatBody.Step with NoStrike): no swing, no hit taken
//   - the round line's downBy= (AIDownCause.DownByWord) and the wiring in the Unity sources, the scenes, the tally tool
//   - the decision model's attack options are NOT removed in 2c-p (no 16.1 site calls the category yet)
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
        public bool Pass, Flee, FleeHealth, NoMelee, Rested; public CombatHandAnswer Answer = CombatHandAnswer.LetGo; public bool LeaveNow, LeaveBoss; public CombatHandAnswer LeaveAnswer = CombatHandAnswer.Flee;
        public int Observes; public bool LastTaking;
        public CombatHookOut Run(CombatHookIn i) => AICombatScript.Hook(i, St, Pm, taking =>
        {
            Observes++; LastTaking = taking;
            return new CombatObserved { FightOn = FightOn, FightN = FightN, Threats = Threats, Mine = Mine, Safety = Safety, SafetyWhy = "why", NoMelee = NoMelee, Pass = Pass, PassWhy = "leave", Flee = Flee, FleeHealth = FleeHealth, PassAnswer = Answer, Category = Cat, Rested = Rested, LeaveNow = LeaveNow, LeaveBoss = LeaveBoss, LeaveAnswer = LeaveAnswer, LeaveWhy = LeaveNow ? "boss" : "" };
        }, () => FightOn, () => false);
        public bool Busy;   // the decision model's request in flight
        public CombatHookIn In(float now, bool mine = false, bool ev = false, bool urgent = false, bool cand = true)
            => new CombatHookIn { SwitchOn = true, Supported = true, FightOn = FightOn, FightN = FightN, SkillMine = mine, Event = ev, Urgent = urgent, Candidate = cand, LightThreat = true, Now = now, ModelBusy = Busy, TargetFlip = ev };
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
        var brute = T("MushroomBrute", melee: false, other: "charge"); var slime = T("AggressiveSlimeBlob", melee: false, jump: true, other: "jump");
        var slimeBoss = T("SlimeBoss", melee: false, boss: true, other: "bossJump,boss"); var otherBoss = T("Boss3058", boss: true, other: "mortar");
        var mortar = T("Mortar", other: "mortar"); var ranged = T("Ranged", range: true); var touch = T("Touch", touch: true); var offMelee = T("Off", off: true);
        var unread = T("Unread", known: false); var noData = T("NoData", facts: GameFactsHit.None); var many = T("Many", facts: GameFactsHit.Ambiguous); var voidBrute = T("VoidBrute", charge: true);
        Program.Check(C1(brute, true, false) == CombatFightCategory.Charge && C1(voidBrute, true, false) == CombatFightCategory.Charge && C1(slime, true, false) == CombatFightCategory.Jump
            && C1(slimeBoss, true, false) == CombatFightCategory.SlimeBoss && C1(otherBoss, true, false) == CombatFightCategory.Boss
            && C1(mortar, true, false) == CombatFightCategory.OtherKind && C1(ranged, true, false) == CombatFightCategory.OtherKind && C1(touch, true, false) == CombatFightCategory.OtherKind && C1(offMelee, true, false) == CombatFightCategory.OtherKind
            && C1(unread, true, false) == CombatFightCategory.UnknownKind && C1(noData, true, false) == CombatFightCategory.UnknownKind && C1(many, true, false) == CombatFightCategory.UnknownKind,
            "CHO category: MushroomBrute (charge only) and a melee kind that also charges ⑦a, a jumping slime ⑦b, SlimeBoss ⑧a, another boss ⑧b, mortar / ranged / touch / melee switched off ⑦c, not read or not in the data ⑨");
        {
            // the category and the safety valve give the same answer (one judgement — the valve is what takes / holds)
            bool same = true; string bad = "";
            foreach (var t in new[] { caveling, brute, slime, slimeBoss, otherBoss, mortar, ranged, touch, offMelee, unread, noData, many, voidBrute })
            {
                var sv = AICombatScript.Safety(new[] { t }, 0, true, P, out _);
                var c = C1(t, true, false);
                bool ok = sv == CombatSafety.Ok ? c == CombatFightCategory.Melee1 || c == CombatFightCategory.Jump : sv == CombatSafety.UnknownKind ? c == CombatFightCategory.UnknownKind : !AICombatHandoff.ScriptTakes(c);   // P2: ⑦b passes (the jump body)
                if (!ok) { same = false; bad += $" {t.Name}:{sv}/{c}"; }
            }
            var two = AICombatScript.Safety(new[] { caveling, caveling }, 0, true, P, out _);
            Program.Check(same && two == CombatSafety.ManyThreats, $"CHO category = the safety valve: Ok ⇔ ① (P2: or ⑦b), UnknownKind ⇔ ⑨, every other refusal is a category the script does not take{bad}");
        }
        Program.Check(AICombatHandoff.ScriptTakes(CombatFightCategory.Melee1) && AICombatHandoff.ScriptTakes(CombatFightCategory.NoWeapon)
            && !AICombatHandoff.ScriptTakes(CombatFightCategory.Charge) && AICombatHandoff.ScriptTakes(CombatFightCategory.Jump) && !AICombatHandoff.ScriptTakes(CombatFightCategory.SlimeBoss) && !AICombatHandoff.ScriptTakes(CombatFightCategory.Boss)
            && !AICombatHandoff.ScriptTakes(CombatFightCategory.Many) && AICombatHandoff.ScriptTakes(CombatFightCategory.RangedOnly) && AICombatHandoff.ScriptTakes(CombatFightCategory.MagicOnly) && !AICombatHandoff.ScriptTakes(CombatFightCategory.UnknownKind),
            "CHO ScriptTakes (2c-p; P2): ① ③ and ⑦b (the jump body) — ⑦a only for the charge body's kind, ⑧ bosses are not taken by a body (P1a: run away from), ② ④ from 원거리 R1 (② shoots, ④ runs away), ⑥ stage 5's");
        Program.Check(AICombatHandoff.Word(CombatFightCategory.Melee1) == "①melee" && AICombatHandoff.Word(CombatFightCategory.Charge) == "⑦a-charge" && AICombatHandoff.Word(CombatFightCategory.None) == "-", "CHO category words for the lines (cat=)");

        // ---- 8.3: the answers
        var M = CombatFightCategory.Melee1;
        Program.Check(AICombatHandoff.Answer(CombatHandBranch.SafetyRefused, CombatFightCategory.Many) == CombatHandAnswer.SafetyHold && AICombatHandoff.Answer(CombatHandBranch.SafetyRefused, CombatFightCategory.Charge) == CombatHandAnswer.SafetyHold
            && AICombatHandoff.Answer(CombatHandBranch.SafetyRefused, CombatFightCategory.Many, false) == CombatHandAnswer.LetGo,
            "CHO 8.3 safety refusal: held (taken again when the category is the script's again), whatever the category; SafetyRetakeOn = false: let go (2b)");
        Program.Check(AICombatHandoff.Answer(CombatHandBranch.Stuck, M) == CombatHandAnswer.Flee && AICombatHandoff.Answer(CombatHandBranch.NonHealthCannotFlee, M) == CombatHandAnswer.FightOn && AICombatHandoff.Answer(CombatHandBranch.FleeRest, M) == CombatHandAnswer.Hold,
            "CHO 8.3 (①): 15 s no progress → run away, a non-health leave with no way to run → fight on, the health flight's rest (fleerest) → hold the place");
        Program.Check(AICombatHandoff.Answer(CombatHandBranch.NoThreatHurt, M) == CombatHandAnswer.LetGo && AICombatHandoff.Answer(CombatHandBranch.Emergency, M) == CombatHandAnswer.HandBack,
            "CHO 8.3: hurt with no threat is no fight (let go), the emergency branch hands back");
        bool othersLetGo = true;
        foreach (CombatFightCategory c in Enum.GetValues(typeof(CombatFightCategory)))
            if (c != M && c != CombatFightCategory.Charge && c != CombatFightCategory.Ranged && c != CombatFightCategory.RangedOnly && c != CombatFightCategory.ManyRanged) foreach (var b in new[] { CombatHandBranch.Stuck, CombatHandBranch.NonHealthCannotFlee }) if (!(b == CombatHandBranch.Stuck && c == CombatFightCategory.Jump) && AICombatHandoff.Answer(b, c) != CombatHandAnswer.LetGo) othersLetGo = false;   // 검수 1 B2: ⑦b's stuck runs away (CJT)
        Program.Check(othersLetGo, "CHO 8.3: the stuck / non-health cannot-flee answers are ①'s (and, 2d-1a, ⑦a's — CMT; 원거리 R1: ②'s — CSR) only (no weapon: nothing to fight on with)");
        // P1a (전투 전종 설계 3.5.1-6, B2): the health flight's rest is answered in EVERY category — no LetGo
        bool restAll = true;
        foreach (CombatFightCategory c in Enum.GetValues(typeof(CombatFightCategory))) foreach (bool slow in new[] { false, true }) if (AICombatHandoff.FleeRestAnswer(c, slow) == CombatHandAnswer.LetGo || AICombatHandoff.FleeRestAnswer(c, slow) == CombatHandAnswer.HandBack) restAll = false;
        Program.Check(restAll && AICombatHandoff.Answer(CombatHandBranch.FleeRest, CombatFightCategory.OtherKind) == CombatHandAnswer.FleeRetry && AICombatHandoff.Answer(CombatHandBranch.FleeRest, CombatFightCategory.Boss) == CombatHandAnswer.FleeRetry,
            "CHO (P1a 3.5.1-6): the fleerest answer is never LetGo — ① ⑦a hold, a slow enemy is run from again, a fast one held with a body or the flight tried again");

        // ---- the hook: a refused fight is held and taken again (재검수 중-B)
        {
            var f = new HFake { Safety = CombatSafety.ManyThreats, Threats = 2, Mine = 2, Cat = CombatFightCategory.Many };
            var st = f.St;
            var o = f.Run(f.In(1f));
            Program.Check(o.Observed && o.HeldNow && !o.ReleasedNow && !o.Handled && !o.Start && st.SafetyHeld && !st.Released && !st.InCharge && st.SafetyHolds == 1 && st.HeldWhy.StartsWith("안 맡음") && st.HeldCategory == CombatFightCategory.Many,
                "CHO hook: two enemies target me at the take — HELD (not released): the decision model fights meanwhile");
            o = f.Run(f.In(1.2f, false, true));
            var o2 = f.Run(f.In(1.55f));
            Program.Check(!o.Observed && o2.Observed && !o2.HeldNow && st.SafetyHolds == 1 && f.Observes == 2, "CHO hook, held: an event is looked at, at most every HeldObserveSeconds (0.5 s); a second refusal is no new hold");
            o = f.Run(f.In(2.6f)); o2 = f.Run(f.In(4.6f));
            Program.Check(!o.Observed && o2.Observed && f.Observes == 3, "CHO hook, held: without an event at most every HeldHeavySeconds (3 s), not every second");
            f.Safety = CombatSafety.Ok; f.Threats = 1; f.Mine = 1; f.Cat = CombatFightCategory.Melee1;
            o = f.Run(f.In(4.7f, false, false, true));
            Program.Check(o.Observed && o.Start && o.StartWhy == "takeover" && o.Retake && o.Handled && st.InCharge && !st.SafetyHeld && st.Retakes == 1 && f.LastTaking && st.Category == CombatFightCategory.Melee1 && st.Starts == 1,
                "CHO hook: the third enemy is gone (a threat gone from the sense: looked at at once) and the valve passes — taken again (retake; the take's observation is a taking one, so the engage rules, fleerest and the re-entry count apply)");
            // … refused again while in charge (another one turns to me), and taken again
            f.Safety = CombatSafety.ManyThreats; f.Mine = 2; f.Threats = 2; f.Cat = CombatFightCategory.Many;
            o = f.Run(f.In(5f, true, true));
            Program.Check(o.Observed && o.HeldNow && !o.Handled && !st.InCharge && st.SafetyHeld && st.HeldWhy.StartsWith("안전판") && !st.Released && st.SafetyHolds == 2, "CHO hook: refused while in charge — let go AND held (the skill ends itself; not released for the rest of the fight)");
            // review-2cp 상-1: the other one only turned away (no threat gone) — not taken again before a stable 2 s
            f.Safety = CombatSafety.Ok; f.Mine = 1; f.Threats = 1; f.Cat = CombatFightCategory.Melee1;
            o = f.Run(f.In(5.6f, false, true));
            o2 = f.Run(f.In(6.6f));
            var o3 = f.Run(f.In(7.1f));
            var o4 = f.Run(f.In(7.65f));
            Program.Check(o.Observed && o.RetakeWait && !o.Start && o2.RetakeWait && !o3.Start && o4.Start && o4.Retake && st.Retakes == 2 && st.InCharge && Math.Abs(st.OkSince + 1f) < 1e-4f,
                "CHO hook (review-2cp 상-1): the other enemy only turned away — the retake waits until the valve has passed for RetakeStableSeconds (2 s; observed every 0.5 s meanwhile), then takes it (retakes 2)");
            // held, then nobody targets me (not yet) — the stable stretch starts over; after MaxRetakes the next refusal releases
            f.Safety = CombatSafety.ManyThreats; f.Mine = 2; o = f.Run(f.In(8f, true, true));
            Program.Check(o.ReleasedNow && st.Released && !st.SafetyHeld && st.ReleaseWhy.Contains("다시 맡기 한도") && st.SafetyHolds == 2, "CHO hook (review-2cp 상-1): the refusal after MaxRetakes (2) retakes releases the fight as in 2b — no hold ↔ retake without end");
            var w = new HFake { Safety = CombatSafety.ManyThreats, Mine = 2 }; w.Run(w.In(0f));
            w.Safety = CombatSafety.Ok; w.Mine = 1; w.Run(w.In(0.6f, false, true));
            w.Safety = CombatSafety.NotYet; w.Mine = 0; o = w.Run(w.In(1.2f, false, true)); bool wHeld = w.St.SafetyHeld;
            w.Safety = CombatSafety.Ok; w.Mine = 1; o2 = w.Run(w.In(1.8f, false, true)); o3 = w.Run(w.In(3f)); o4 = w.Run(w.In(3.85f));
            Program.Check(o.Waiting && wHeld && o2.RetakeWait && o3.RetakeWait && o4.Start && o4.Retake, "CHO hook: held, then nobody targets me ('not yet', the hold stays) — the stable stretch starts over when one turns to me alone");
            // the model's request in flight: the retake waits a little for its answer (at most RetakeBusyWaitSeconds more)
            var b = new HFake { Safety = CombatSafety.ManyThreats, Mine = 2, Busy = true }; b.Run(b.In(0f));
            b.Safety = CombatSafety.Ok; b.Mine = 1;
            var b1 = b.Run(b.In(0.5f, false, false, true)); var b2 = b.Run(b.In(1.0f)); var b3 = b.Run(b.In(1.6f));
            var nb = new HFake { Safety = CombatSafety.ManyThreats, Mine = 2 }; nb.Run(nb.In(0f)); nb.Safety = CombatSafety.Ok; nb.Mine = 1;
            var nb1 = nb.Run(nb.In(0.5f, false, false, true));
            Program.Check(b1.RetakeWait && !b1.Start && b2.RetakeWait && b3.Start && b3.Retake && nb1.Start && nb1.Retake, "CHO hook (review-2cp 상-1): a threat of the hold gone — taken again at once, unless the model's request is in flight: then it waits up to RetakeBusyWaitSeconds (1 s) for its answer");
            // review-2cp 재확인 중: RetakeDue (pure) says beforehand what the hook decides — the observation skips the engage decision
            // while it is false; over a retake that waits 2 s with observations every 0.5 s it is true at exactly one of them
            {
                var q = new HFake { Safety = CombatSafety.ManyThreats, Mine = 2 }; q.Run(q.In(0f)); q.Safety = CombatSafety.Ok; q.Mine = 1;
                int dueN = 0, agree = 0, frames = 0; bool taken = false;
                for (float t = 0.6f; t < 4f && !taken; t += 0.05f)
                {
                    bool pre = AICombatScript.RetakeDue(q.St, t, false, q.Pm, out _), was = q.St.SafetyHeld;
                    int obs = q.Observes; var qo = q.Run(q.In(t, false, t < 0.62f));
                    if (q.Observes > obs && was) { frames++; if (pre) dueN++; if (pre == qo.Start) agree++; }
                    taken = qo.Start;
                }
                bool sdBefore = AICombatScript.RetakeDue(new CombatScriptState(1) { OkSince = 1f, CauseGone = false }, 2.5f, false, P, out bool stab) == false && !stab;
                var bs = new CombatScriptState(2) { CauseGone = true }; bool busyNow = AICombatScript.RetakeDue(bs, 1f, true, P, out _); bs.ReadyAt = 1f; bool busyLater = AICombatScript.RetakeDue(bs, 2.05f, true, P, out _);
                Program.Check(taken && dueN == 1 && agree == frames && frames >= 4 && sdBefore && !busyNow && busyLater, $"CHO RetakeDue (재확인 중): over a waiting retake ({frames} held observations) it says 'due' once — at the observation that takes it (the engage decision runs once, not {frames} times); a stable stretch not yet, the model's request (1 s)");
            }
            // a new fight starts from nothing
            f.FightN = 2; f.Safety = CombatSafety.Ok; f.Mine = 1;
            o = f.Run(f.In(9f));
            Program.Check(o.Start && !o.Retake && st.FightN == 2 && st.Retakes == 0 && st.SafetyHolds == 0 && !st.SafetyHeld, "CHO hook: a new fight forgets the hold (BeginFight)");
        }

        // ---- 2bfix 위로 (2026-11-16): a brain block during a hold (결함 4 / 검수 중-A, AICombatMode.AfterBlock). The hook reads
        // nothing while the block runs (Held / Locked frames); the close after it ends the mode (AIBrain.CombatAfterBlock →
        // CombatModeEnd), so the held fight ends as at its 3 s quiet (heldAtEnd=1, the hand-back) and the next threat is a new
        // fight — a take, not a retake. A block the fight outlives (a hit during the detonation lock) keeps the hold: retaken.
        {
            var c = new HFake { Safety = CombatSafety.ManyThreats, Threats = 2, Mine = 2, Cat = CombatFightCategory.Many };
            c.Run(c.In(1f));
            int obs0 = c.Observes;
            var cb = c.In(2f); cb.Held = true; var cb1 = c.Run(cb);   // /ai hold from 1.5 s to 6 s: the hook reads nothing
            c.Safety = CombatSafety.Ok; c.Threats = 1; c.Mine = 1; c.Cat = CombatFightCategory.Melee1;
            float cmLast = 1.4f, sdLast = -999f;
            var close = AICombatMode.AfterBlock(true, ref cmLast, false, ref sdLast, "hold", -999f, 6f, out _);
            c.FightOn = false; var cOff = c.Run(c.In(6f));   // the mode ended at the close: the hook's frame with the fight off
            bool heldAtEnd = c.St.SafetyHeld && !c.St.Released && c.St.Retakes == 0 && c.St.FightN == 1;
            c.FightOn = true; c.FightN = 2; var cNew = c.Run(c.In(6.5f));
            Program.Check(close == AICombatMode.BlockClose.Closed && !cb1.Observed && c.Observes == obs0 + 1 && !cOff.Start && !cOff.Observed && heldAtEnd
                && cNew.Start && !cNew.Retake && c.St.FightN == 2 && c.St.Retakes == 0 && c.St.SafetyHolds == 0 && !c.St.SafetyHeld && c.St.InCharge,
                "CHO after a block: a hold closed after the block ends with its fight (heldAtEnd=1, no retake counted); the next enemy is a new fight, taken — not a retake of the old hold");

            var k = new HFake { Safety = CombatSafety.ManyThreats, Threats = 2, Mine = 2, Cat = CombatFightCategory.Many };
            k.Run(k.In(1f));
            var kb = k.In(2f); kb.Locked = true; var kb1 = k.Run(kb);   // the detonation lock 1.5 s → 5.5 s, hit at 5 s
            float kLast = 1.4f, kSd = -999f;
            var keep = AICombatMode.AfterBlock(true, ref kLast, false, ref kSd, "detonate-lock", 5f, 5.5f, out _);
            k.Safety = CombatSafety.Ok; k.Threats = 1; k.Mine = 1; k.Cat = CombatFightCategory.Melee1;
            var kr = k.Run(k.In(5.5f, false, false, true));   // the third enemy died meanwhile (a threat gone): taken again at once
            Program.Check(keep == AICombatMode.BlockClose.Kept && !kb1.Observed && kr.Start && kr.Retake && k.St.Retakes == 1 && k.St.FightN == 1 && !k.St.SafetyHeld && k.St.InCharge,
                "CHO after a block: a hold the block kept (a hit during the detonation lock) is retaken as before — the same fight, retakes 1");
        }
        {
            // ⑦ (MushroomBrute: charge only) stays the decision model's: held for a minute of events, never taken
            var f = new HFake { Safety = CombatSafety.Unsupported, Cat = CombatFightCategory.Charge };
            int starts = 0; for (int k = 0; k <= 600; k++) { var o = f.Run(f.In(k * 0.1f, false, k % 3 == 0)); if (o.Start || o.Handled) starts++; }
            Program.Check(starts == 0 && f.St.SafetyHeld && !f.St.Released && f.St.Retakes == 0 && f.St.SafetyHolds == 1 && f.Observes <= 125, $"CHO hook: MushroomBrute (⑦a) — held for 60 s of events, never taken (E5 (b)); observations {f.Observes} (≤ 2 / s)");
            // review-2cp 상-1: the other Caveling's target blinks (off 0.3 s every 0.6 s) for 60 s — no swap every 1~1.5 s
            var kb = new HFake { Safety = CombatSafety.ManyThreats, Mine = 2, Threats = 2, Cat = CombatFightCategory.Many };
            int takes = 0;
            for (int fr = 0; fr <= 1200; fr++)
            {
                float t = fr * 0.05f; bool off = ((t + 0.3f) % 0.6f) < 0.3f;   // two at the start (held), then off 0.3 s every 0.6 s
                bool want2 = !off; bool was = kb.Mine == 2;
                kb.Safety = want2 ? CombatSafety.ManyThreats : CombatSafety.Ok; kb.Mine = want2 ? 2 : 1; kb.Cat = want2 ? CombatFightCategory.Many : CombatFightCategory.Melee1;
                var ko = kb.Run(kb.In(t, kb.St.InCharge, was != want2));
                if (ko.Start) takes++;
            }
            Program.Check(takes == 0 && kb.St.Retakes == 0 && kb.St.SafetyHeld && !kb.St.Released, $"CHO hook (review-2cp 상-1): the other enemy's target blinks every 0.6 s for 60 s — never taken again (retakes {kb.St.Retakes}, takes {takes}): the decision model keeps the fight");
            var k2 = new HFake { Safety = CombatSafety.ManyThreats, Mine = 2, Threats = 2 };
            int takes2 = 0;
            for (int fr = 0; fr <= 1200; fr++)
            {
                float t = fr * 0.05f; bool alone = (t % 6f) >= 3f;   // 3 s alone, 3 s two — every stretch long enough
                bool was = k2.Mine == 1;
                k2.Safety = alone ? CombatSafety.Ok : CombatSafety.ManyThreats; k2.Mine = alone ? 1 : 2;
                var ko = k2.Run(k2.In(t, k2.St.InCharge, was != alone));
                if (ko.Start && ko.StartWhy == "takeover") takes2++;
            }
            Program.Check(k2.St.Retakes == 2 && k2.St.Released && k2.St.SafetyHolds == 2 && takes2 == 2, $"CHO hook (review-2cp 상-1): 3 s alone / 3 s two for 60 s — retakes {k2.St.Retakes} ≤ MaxRetakes, then released (holds {k2.St.SafetyHolds})");
            var g = new HFake { Safety = CombatSafety.ManyThreats, Mine = 2, Pm = new CombatScriptParams { SafetyRetakeOn = false } };
            var r = g.Run(g.In(1f)); g.Safety = CombatSafety.Ok; g.Mine = 1;
            var r2 = g.Run(g.In(2f, false, true, true));
            Program.Check(r.ReleasedNow && g.St.Released && !g.St.SafetyHeld && !r2.Start && !r2.Observed, "CHO hook: SafetyRetakeOn = false — released for the rest of the fight as in 2b");
        }
        {
            // a leave that cannot run (Pass without Flee): the script's answer
            var f = new HFake { Pass = true, Answer = CombatHandAnswer.FightOn };
            var o = f.Run(f.In(1f));
            Program.Check(o.Start && o.Answered && o.Handled && f.St.InCharge && f.St.PassAnswer == CombatHandAnswer.FightOn && !f.St.HoldNoStrike && f.St.Answers == 1 && !f.St.Released, "CHO hook: a non-health leave with no way to run — taken to fight on (before 2c-p: released to the decision model)");
            var h = new HFake { Pass = true, FleeHealth = true, Answer = CombatHandAnswer.Hold };
            o = h.Run(h.In(1f));
            Program.Check(o.Start && o.Answered && h.St.HoldNoStrike && h.St.PassAnswer == CombatHandAnswer.Hold, "CHO hook: the health flight's rest (fleerest) — taken to hold the place (no strike)");
            var l = new HFake { Pass = true, Answer = CombatHandAnswer.LetGo };
            o = l.Run(l.In(1f));
            Program.Check(!o.Start && o.ReleasedNow && l.St.Released && l.St.ReleaseWhy.StartsWith("안 맡음"), "CHO hook: no answer (not ①) — released as before");
            var n = new HFake { Pass = true, NoMelee = true, Answer = CombatHandAnswer.LetGo };
            o = n.Run(n.In(1f));
            Program.Check(!o.Start && o.ReleasedNow && n.St.ReleaseWhy.Contains("근접 무기"), "CHO hook: no melee weapon (② / ③) — released as before (2c-1 takes ②)");
            var fl = new HFake { Pass = true, Flee = true, Answer = CombatHandAnswer.FightOn };
            o = fl.Run(fl.In(1f));
            var fh = new HFake { Pass = true, Flee = true, FleeHealth = true, Answer = CombatHandAnswer.FightOn };
            fh.Run(fh.In(1f));
            Program.Check(o.Start && fl.St.FleeOrder && fl.St.FleeFightOn && !o.Answered && fh.St.FleeOrder && !fh.St.FleeFightOn, "CHO hook: a non-health leave that can run is taken to run, and fights on if the flight finds no way (FleeFightOn); a health leave keeps its own rule");
            // review-2cp 상-2: the take in the health flight's rest keeps the health leaves off (hold body, or the fighting body against
            // an enemy that cannot be dodged — the observation answers FightOn then)
            var rh = new HFake { Pass = true, FleeHealth = true, Rested = true, Answer = CombatHandAnswer.Hold };
            o = rh.Run(rh.In(3f));
            var rf = new HFake { Pass = true, FleeHealth = true, Rested = true, Answer = CombatHandAnswer.FightOn };
            var rfo = rf.Run(rf.In(3f));
            Program.Check(o.Start && rh.St.HoldNoStrike && rh.St.RestNoHealthLeave && Math.Abs(rh.St.HoldStartAt - 3f) < 1e-4f && rfo.Start && !rf.St.HoldNoStrike && rf.St.RestNoHealthLeave && rf.St.StuckIgnoresHurt && !fl.St.RestNoHealthLeave,
                "CHO hook (review-2cp 상-2): taken in the rest — the hold body (its start kept for HoldMaxSeconds) or the fighting body (an unavoidable enemy), both without a new health flight");
            var nt = new HFake();
            o = nt.Run(nt.In(1f));
            Program.Check(o.Start && !o.Answered && !o.Retake && nt.St.PassAnswer == CombatHandAnswer.LetGo && !nt.St.HoldNoStrike && nt.St.Answers == 0, "CHO hook: an ordinary take is no answer and no retake");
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
            Program.Check(sh.Stuck(15.1f, P) && !sn.Stuck(15.1f, P) && sn.Stuck(25.1f, P), "CHO state (review-2cp 중-1): after a 'fight on' answer being hit is no progress (stuck 15 s after the take although hit at 10 s); before, a hit counted");
            var s2 = new CombatScriptState(6); s2.BeginFight(1, 0f); s2.Hold("x", CombatFightCategory.Many, 1f);
            s2.Release("host", 2f);
            Program.Check(s2.Released && !s2.SafetyHeld, "CHO state: a release ends a hold (released wins: no retake after the host's stop)");
            var s3 = new CombatScriptState(7); s3.BeginFight(1, 0f); s3.Hold("x", CombatFightCategory.Many, 1f); s3.TakeOver(2f);
            Program.Check(s3.Retakes == 1 && !s3.SafetyHeld && s3.InCharge && s3.HeldAt == 1f, "CHO state: a take after a hold is a retake");
            Program.Check(s3.BeginFight(2, 3f) && s3.Retakes == 0 && s3.SafetyHolds == 0 && s3.Answers == 0 && s3.StuckAnswers == 0 && !s3.FleeFightOn && s3.PassAnswer == CombatHandAnswer.LetGo, "CHO state: a new fight clears the 2c-p numbers");
        }

        // ---- the hold body in the duel model (the product's AICombatBody.Step with NoStrike)
        {
            var d = new CombatBodyTests.BodyDuel { NoStrike = true };
            d.Run(30f);
            Program.Check(d.Swings == 0 && d.Hits == 0 && d.FoeHp == 510 && d.Tells >= 3 && !d.States.Contains(CombatBodyState.Strike), $"CHO duel: the hold body (fleerest) — 30 s against the Caveling: no swing, hit {d.Hits} times, {d.Tells} wind-ups baited and dodged");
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
        Program.Check(hookCode.Contains("var cat = AICombatHandoff.CategoryOf(cin);") && hookCode.Contains("PassAnswer = passAnswer, Category = cat, Rested = rested && passAnswer != CombatHandAnswer.LetGo };") && hookCode.Contains("AICombatHandoff.Answer(CombatHandBranch.FleeRest, cat)") && hookCode.Contains("AICombatHandoff.Answer(CombatHandBranch.NonHealthCannotFlee, cat)"),
            "CHO wiring: the heavy observation gives the hook the fight's category and the answer to a leave that cannot run (fleerest → hold, a non-health leave → fight on)");
        Program.Check(hookCode.Contains("COMBAT-SCRIPT safetyheld fight=#") && hookCode.Contains("COMBAT-SCRIPT retake fight=#") && hookCode.Contains("COMBAT-SCRIPT answer fight=#") && hookCode.Contains("cat={AICombatHandoff.Word(st.Category)} retakes={st.Retakes}"),
            "CHO wiring: the lines — safetyheld (why, cat), retake (why=, heldFor), answer, and the take line's cat= / retakes=");
        Program.Check(hookCode.Contains("&& !(cause == CombatEndCause.Released && st.SafetyHeld && !st.Released) && cause != CombatEndCause.Down) CombatScriptRound(") && hookCode.Contains("(st.Released || st.SafetyHeld && !st.InCharge) && st.FightN == run.Ep.FightN"),
            "CHO wiring: a hold's skill end writes no round line (the fight may be taken again; it comes at the fight's end) and the episode's sweep counts a hold as let go");
        int roundAt = hookCode.IndexOf("COMBAT-SCRIPT round fight=#", StringComparison.Ordinal), roundEnd = roundAt < 0 ? -1 : hookCode.IndexOf("AICombatRules.NoteOutcome(", roundAt, StringComparison.Ordinal);
        string round = roundAt > 0 && roundEnd > roundAt ? hookCode.Substring(roundAt, roundEnd - roundAt) : "";
        Program.Check(round.Contains(" holds={st.SafetyHolds} retakes={st.Retakes} heldAtEnd=") && round.Contains(" answers={st.Answers} stuckAnswers={st.StuckAnswers}") && round.TrimEnd().EndsWith("downByBoss={downBoss} downBy={downBy}\");")
            && hookCode.Contains("downBy = AIDownCause.DownByWord(ld.By, ld.Near);") && hookCode.Contains("if (AIVitals.Downs > run.Downs0 && ld != null)"),
            "CHO wiring (11.3): the round line ends with downByBoss= and downBy= (the down of THIS fight only), with holds= retakes= answers= before them");
        Program.Check(skillCode.Contains("if (_st.SafetyHeld && !_st.InCharge) return EndSelf(CombatSelfEnd.Released,") && skillCode.Contains("AICombatHandoff.Answer(CombatHandBranch.Stuck, _st.Category) == CombatHandAnswer.Flee)") && skillCode.Contains("return Leave(server, player, sense, target, sw, now, false, true);"),
            "CHO wiring: the skill ends itself at a hold; 15 s without progress runs away (a melee fight) instead of handing back");
        Program.Check(skillCode.Contains("if (fightOn && _st.HasArm && _st.CannotFlee(now))") && skillCode.Contains("_st.FleeFightOn = fightOn;") && fleeCode.Contains("bool fight = (_st.FleeHealth || _st.FleeFightOn) && _st.HasArm;"),
            "CHO wiring: that leave with no way to run fights on (at the leave and when the flight finds no way) — only with a weapon (원거리 R1: melee, or the ranged one the body shoots with)");
        Program.Check(skillCode.Contains("string end = hurt ? \"hit\" : now - _st.HoldStartAt >= P.HoldMaxSeconds ? \"cap\" : null;") && skillCode.Contains("else if (target != null && AICombatScript.OffTarget(target.TargetsMe, target.TargetsMeAt, StartTime, now, P))")
            && hookCode.Contains("run.St.FoeAvoid == CombatAvoid.Unavoidable ? AICombatHandoff.Answer(CombatHandBranch.NonHealthCannotFlee, cat)") && Code(Src("AICombatRules.cs")).Contains("if (call.Decided && !call.Fight && call.Health && st.RestNoHealthLeave) return CombatCall.None;"),
            "CHO wiring (review-2cp 상-2 · 중-2): the hold ends at a hit or after HoldMaxSeconds (then it strikes), lets go when the enemy turns away; no hold against an unavoidable enemy; in the rest the escape point neither decides nor logs a health leave");
        Program.Check(skillCode.Contains("if (AICombatScript.StuckAnswerDue(_st.StuckAnswers, _st.Category, P) && AICombatHandoff.Answer(CombatHandBranch.Stuck, _st.Category) == CombatHandAnswer.Flee)") && skillCode.Contains("_st.StuckIgnoresHurt = true;") && fleeCode.Contains("if (!_st.FleeHealth && !pending) _st.StuckIgnoresHurt = true;"),
            "CHO wiring (review-2cp 중-1): the no-progress answer once per fight (the next releases), and after a 'fight on' only my damage is progress");
        Program.Check(hookCode.Contains("bool retakeWaits = taking && safety == CombatSafety.Ok && run.St.SafetyHeld && !AICombatScript.RetakeDue(run.St, now, _req != null, CombatScriptParams.Default, out _);") && hookCode.Contains("if (taking && safety == CombatSafety.Ok && !retakeWaits) { try { pass = AICombatRules.Engage(")
            && Code(Src("Core/AICombatScript.cs")).Contains("bool retakeDue = RetakeDue(st, i.Now, i.ModelBusy, P, out bool stable);"),
            "CHO wiring (재확인 중): while a retake waits the observation runs no engage decision nor weapon pick — one engage / fleerest line per retake (the 11.3 engage count)");
        Program.Check(hookCode.Contains("&& cause != CombatEndCause.Down) CombatScriptRound(") && hookCode.Contains("ModelBusy = _req != null, TargetFlip = targetFlip,"),
            "CHO wiring (review-2cp 중-3 · 상-1): a down's round line waits for the fight's end (the down is on record then: downBy=), the hook knows the model's request and the target flips");
        Program.Check(skillCode.Contains("NoStrike = _st.HoldNoStrike,") && skillCode.Contains("if (call.Health && _st.RestNoHealthLeave) call = CombatCall.None;") && skillCode.Contains("if (!AIBrain.CombatScriptFleeRestNow(_st.HeldId, sense.Hp, now))") && skillCode.Contains("_st.EndHold(now);"),
            "CHO wiring: the hold body — no strike, no new health flight while the rest holds, back to striking when the rest is over");
        // 2c-p does NOT remove the decision model's attack options (the user's instruction: only for a category the script fully
        // handles, and the design's 16.3-1 step is left for later) — no 16.1 site reads the category yet
        foreach (string site in new[] { "AICombatOptions.cs", "AIBrain.Candidates.Combat.cs", "AIBrain.Candidates.Follow.cs", "AIBrain.CombatChoices.cs", "AIBrain.Loop.cs" })
            Program.Check(!Src(site).Contains("AICombatHandoff") && !Src(site).Contains("ModelMayAttack"), $"CHO 2c-p: {site} (a 16.1 site of the decision model's attack options) is untouched — the model still attacks in every category");
        Program.Check(arena.Contains("else if (sub == \"drop\") DropCommand(server);") && arena.Contains("TEST-ONLY arena drop removed=1 kind={kind}") && arena.Contains("_madeOrder.RemoveAll(x => !em.Exists(x)); _madeOrder.Add(e);"),
            "CHO test command: /ai arena drop removes the last living enemy the test made (cs-retake's third enemy)");

        // ---- the scenes and the tally tool
        // review-2cp 중-4: cs-retake has three rounds (held before the take / held while in charge / the model kills or turns the second)
        foreach (var (file, rounds) in new[] { ("cs-retake", new[] { "cs-retake-pre", "cs-retake-mid", "cs-retake-model" }), ("cs-brute-model", new[] { "cs-brute-model" }) })
        {
            string text = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "test-scripts", file + ".txt"));
            bool ok = AITestScriptRules.Parse(text, out var ls, out string er);
            Program.Check(ok && !ls.Exists(l => l.Kind == TestLineKind.Command && l.Text.Contains("nodeath")) && ls.Count(l => l.Text.Contains(" arena go ")) == rounds.Length && text.Contains("impl-2cp.md") && text.Contains("combat-script-tally.mjs") && text.Contains(@"AIPlayers\testcmds.on, AIPlayers\combatscript.off"),
                $"CHO scene {file}: a valid command script — one place per round (the same coordinates), no no-death, the 11.3 tally named, the switch files spelled right{(ok ? "" : ": " + er)}");
            foreach (string sc in rounds)
            {
                int Mk(bool b) => ls == null ? -1 : ls.FindIndex(l => l.Kind == TestLineKind.Mark && l.Begin == b && l.Name == sc);
                int bA = Mk(true), eA = Mk(false);
                int In(Predicate<TestLine> p) { if (ls == null || bA < 0 || eA < 0) return -1; for (int q = bA; q < eA; q++) if (p(ls[q])) return q; return -1; }
                int off = In(l => l.Text.EndsWith("hold off")), clr = In(l => l.Text.EndsWith("arena clear 100")), s1 = In(l => l.Text.EndsWith("arena spawn 1 Caveling 5")), s2 = In(l => l.Text.EndsWith(sc == "cs-retake-mid" ? "/ai gemini spawn Caveling ~2 ~0" : "arena spawn 1 Caveling 6 add")), drop = In(l => l.Text.EndsWith("arena drop"));
                bool shape = bA > 0 && eA > bA && off > bA && clr > off;
                if (sc == "cs-retake-pre") shape &= s1 > bA && s2 > s1 && off > s2 && drop > off && clr > drop;
                else if (sc == "cs-retake-mid") shape &= s1 > bA && off > s1 && s2 > off && drop > s2 && clr > drop;
                else if (sc == "cs-retake-model") shape &= s1 > bA && s2 > s1 && off > s2 && drop < 0;
                else shape &= In(l => l.Text.EndsWith("arena spawn 1 MushroomBrute 6")) > bA && ls.Exists(l => l.Text.EndsWith("give IronSword slot=0"));
                Program.Check(shape, $"CHO scene round {sc}: " + (sc == "cs-retake-pre" ? "two Cavelings, then the AI let go, then the second dropped (held before the take)" : sc == "cs-retake-mid" ? "one Caveling, the AI let go (1:1 taken), then a second added and later dropped (held while in charge)" : sc == "cs-retake-model" ? "two Cavelings, the AI let go, no drop (the model kills or the second turns away)" : "one MushroomBrute, the iron sword — the decision model fights it (no take)"));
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
        Program.Check(readme.Contains("cs-retake-mid") && readme.Contains("`cs-retake.txt`") && readme.Contains("`cs-brute-model.txt`") && readme.Contains("combat-script-tally.mjs"), "CHO README: the two 2c-p scenes and the 11.3 tally are described");
        string tally = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "combat-script-tally.mjs")), gates = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "core-tests", "gates.sh"));
        Program.Check(tally.Contains("downBy=") && tally.Contains("selftest") && gates.Contains("combat-script-tally.mjs\" selftest"), "CHO 11.3: Tools/combat-script-tally.mjs reads the count lines (selftest in the gates)");
    }
}
