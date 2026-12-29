// CMY: 여러 마리 원거리 ⑥r (2026-11-26; design: session 코어키퍼-AI-캐릭터 work/2026-11/2026-11-26-여러마리-원거리/design.md 3.1판).
// What is checked (design 7):
//   7.1 the category (CategoryOf / ScriptTakes / Answer / Word / HasBody), ManyRangedOk, KindOk = the old valve's answers, and the hook:
//       1:1 → ⑥r shift (no retake, no hold), the switch off = the SafetyHold of before, 2↔1 blinks stay ⑥r, 2 → 1 after ManySettleSeconds,
//       a dodge defers it, N2 (no shift to None / Many), R3 (가) the ranged weapon lost → SafetyHold
//   7.2 the escape (B2 / R1: the worst one hit of all, the swings summed, 'one swing left' only with one threat; 1:1 unchanged), the reopen
//       (ManyBackOk / ReopenDue, "many-corner" is no NoBackAfter word), the progress (the damage sum over the threats), the pure parts of
//       Core/AICombatMany.cs (AwayDir, KiteShotOk, DodgePick, PickTarget, the hysteresis, ModeHold)
//   7.3 the CSM model: a 2D ground with walls, N enemies (melee / jump slime / fast / charge / shooter / unknown), me with a bow (and a
//       sword) — the product's AICombatMany.Frame each 0.05 s, the escape by AICombatDecide.EscapeRule(ManyEscape(...))
//   7.4 the wiring in the Unity sources (the branch right after HoldRetryGo — 재검수 R2, the observation's '유효 safety', R3, the switch)
using System;
using System.Collections.Generic;
using System.IO;

public static partial class CombatManyTests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
    static CombatScriptParams P => CombatScriptParams.Default;

    public static void Run()
    {
        Category();
        Hook();
        Escape();
        Pure();
        Review1();
        Model();
        MeleeMany();
        LiveFix();
        ShotFix();
        PestFix();
        Orbit();
        Golden();
        Strike();
        Batch2GateAndStand();
        Batch2OneShot();
        Wiring();
    }

    static CombatThreatInfo Kind(string name, bool melee = true, string other = "", bool boss = false, bool known = true, GameFactsHit facts = GameFactsHit.Found, bool jump = false, float jumpTell = 0f, bool commit = false, bool range = false)
        => new CombatThreatInfo { Name = name, Known = known, Melee = melee, OtherAttacks = other, Boss = boss, Facts = facts, Jump = jump, JumpTell = jumpTell, CommitKnown = commit, Range = range, RangeKnown = range };

    // ---- 7.1 the category and the valve
    static void Category()
    {
        var cav = Kind("Caveling"); var slime = Kind("SlimeBlob", melee: false, other: "jump", jumpTell: 0.55f);
        var brute = Kind("MushroomBrute", melee: false, other: "charge", commit: true); var boss = Kind("Glurch", melee: false, other: "jump", boss: true, jumpTell: 0.55f);
        var odd = Kind("Mortar", melee: false, other: "mortar");
        Program.Check(AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 2, HasMelee = true, ManyBody = true }) == CombatFightCategory.ManyRanged
            && AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 2, HasMelee = true }) == CombatFightCategory.Many
            && AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = cav, HasMelee = true }) == CombatFightCategory.Melee1
            && AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = Kind("X", known: false), HasMelee = true, ManyBody = true }) == CombatFightCategory.ManyRanged,
            "CMY many body: CategoryOf — Mine ≥ 2 with ManyBody is the many body, without it ⑥many (a boss); one enemy is the many body's only when it is left of a many fight (ManyBody)");
        Program.Check(AICombatHandoff.ScriptTakes(CombatFightCategory.ManyRanged) && !AICombatHandoff.ScriptTakes(CombatFightCategory.Many) && AICombatHandoff.HasBody(CombatFightCategory.ManyRanged) && AICombatHandoff.Word(CombatFightCategory.ManyRanged) == "⑥r-manyRanged",
            "CMY ⑥r: the script takes ⑥r (a body, the word ⑥r-manyRanged); ⑥many stays refused");
        Program.Check(AICombatHandoff.Answer(CombatHandBranch.Stuck, CombatFightCategory.ManyRanged) == CombatHandAnswer.Flee && AICombatHandoff.Answer(CombatHandBranch.NonHealthCannotFlee, CombatFightCategory.ManyRanged) == CombatHandAnswer.FightOn
            && AICombatHandoff.Answer(CombatHandBranch.SafetyRefused, CombatFightCategory.ManyRanged) == CombatHandAnswer.None && AICombatHandoff.Answer(CombatHandBranch.Emergency, CombatFightCategory.ManyRanged) == CombatHandAnswer.HandBack,
            "CMY ⑥r (C3): Answer — no progress runs away, cannot flee fights on, refused is None (no hold), emergency hands back");
        var two = new List<CombatThreatInfo> { cav, slime };
        Program.Check(AICombatScript.ManyBodyOk(two, true, true, P, out bool r1, out _) && r1 && AICombatScript.ManyBodyOk(new List<CombatThreatInfo> { cav, slime, brute, cav, cav, slime, slime, cav, cav, slime, slime }, true, true, P, out _, out _),
            "CMY many body: melee + jump with a ranged weapon is ⑥r; eleven of melee / jump / charge (no upper limit)");
        Program.Check(AICombatScript.ManyBodyOk(two, false, true, P, out bool r2, out string w1) && !r2 && w1.Contains("⑥m") && AICombatScript.ManyBodyOk(two, true, false, P, out bool r3, out _) && !r3
            && !AICombatScript.ManyBodyOk(new List<CombatThreatInfo> { cav }, true, true, P, out _, out _) && !AICombatScript.ManyBodyOk(new List<CombatThreatInfo> { cav, boss }, true, true, P, out _, out string w2) && w2.Contains("보스")
            && AICombatScript.ManyBodyOk(new List<CombatThreatInfo> { cav, odd }, true, true, P, out _, out _) && AICombatScript.ManyBodyOk(new List<CombatThreatInfo> { cav, Kind("X", known: false) }, true, true, P, out _, out _),
            "CMY many body (근접여러마리 설계 1.1): no ranged weapon or the switch off is ⑥m (melee start); one enemy and a boss are refused; a mortar kind and an unread kind are taken (guessed melee)");
        Program.Check(AICombatMany.KindOf(Kind("X", known: false)) == ManyKind.Guess && AICombatMany.KindOf(boss) == ManyKind.Unknown && AICombatMany.KindWord(ManyKind.Guess) == "guess",
            "CMY 1.3: a kind no body reads is a guessed melee kind (Guess), a boss stays Unknown");
        // KindOk = the old loop: the same answer and the same why for each of the valve's rows
        bool same = true;
        foreach (var t in new[] { cav, slime, brute, boss, odd, Kind("X", known: false), Kind("Y", facts: GameFactsHit.None), Kind("Z", facts: GameFactsHit.Ambiguous), Kind("T", melee: true, other: "", boss: false) })
        {
            var s1 = AICombatScript.Safety(new List<CombatThreatInfo> { t }, 0, true, P, out string why1);
            bool ok = AICombatScript.KindOk(t, out var bad, out string why2);
            same &= ok ? s1 == CombatSafety.Ok : s1 == bad && why1 == why2;
        }
        Program.Check(same, "CMY ⑥r: KindOk taken out of Safety — the same answers and why texts (CombatCommitTests reads 'charge' in one)");
        Program.Check(AICombatMany.KindOf(cav) == ManyKind.Melee && AICombatMany.KindOf(slime) == ManyKind.Jump && AICombatMany.KindOf(brute) == ManyKind.Charge && AICombatMany.KindOf(odd) == ManyKind.Guess,
            "CMY ⑥r: KindOf — melee / jump / charge / unknown by the valve's reading");
        // ShiftDue
        Program.Check(AICombatHandoff.ShiftDue(CombatFightCategory.Jump, CombatFightCategory.ManyRanged, 0f, false, P) && !AICombatHandoff.ShiftDue(CombatFightCategory.Jump, CombatFightCategory.ManyRanged, 0f, true, P)
            && !AICombatHandoff.ShiftDue(CombatFightCategory.ManyRanged, CombatFightCategory.Melee1, 0.5f, false, P) && AICombatHandoff.ShiftDue(CombatFightCategory.ManyRanged, CombatFightCategory.Melee1, 0.75f, false, P)
            && !AICombatHandoff.ShiftDue(CombatFightCategory.ManyRanged, CombatFightCategory.None, 5f, false, P) && !AICombatHandoff.ShiftDue(CombatFightCategory.ManyRanged, CombatFightCategory.Many, 5f, false, P)
            && !AICombatHandoff.ShiftDue(CombatFightCategory.Melee1, CombatFightCategory.Jump, 5f, false, P),
            "CMY ⑥r ShiftDue: 1:1 → ⑥r at once (a dodge first), ⑥r → 1:1 after 0.75 s, never to None / Many (N2), 1:1 pairs as before (no shift)");
    }

    // ---- 7.1 the hook
    sealed class HFake
    {
        public readonly CombatScriptState St = new CombatScriptState(7);
        public CombatScriptParams Pm = new CombatScriptParams();
        public CombatSafety Safety = CombatSafety.Ok; public int Mine = 1; public CombatFightCategory Cat = CombatFightCategory.Jump;
        public CombatHookOut Run(float now, bool dodging = false, bool mine = true) => AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 1, SkillMine = mine, Event = true, Candidate = true, LightThreat = true, Now = now, Dodging = dodging }, St, Pm,
            taking => new CombatObserved { FightOn = true, FightN = 1, Threats = Mine, Mine = Mine, Safety = Safety, SafetyWhy = "why", Category = Cat }, () => true, () => false);
    }
    static void Hook()
    {
        // taken 1:1 (jump), then a second slime targets me
        var h = new HFake(); var o = h.Run(1f);
        bool took = o.Start && h.St.InCharge && h.St.Category == CombatFightCategory.Jump;
        h.Mine = 2; h.Cat = CombatFightCategory.ManyRanged; var o2 = h.Run(2f);
        Program.Check(took && o2.Shifted && o2.ShiftFrom == CombatFightCategory.Jump && o2.ShiftTo == CombatFightCategory.ManyRanged && h.St.Category == CombatFightCategory.ManyRanged && h.St.Retakes == 0 && !h.St.SafetyHeld && h.St.InCharge && !o2.Start,
            "CMY hook: 1:1 (⑦b) in charge, a second slime → shift to ⑥r at the next heavy observation (no retake, no hold, not started again)");
        // C3: safety refusal while in charge stays in charge (no SafetyHold, no decider hand-off)
        var off = new HFake(); off.Run(1f); off.Mine = 2; off.Cat = CombatFightCategory.Many; off.Safety = CombatSafety.ManyThreats; var oo = off.Run(2f);
        Program.Check(!oo.HeldNow && !off.St.SafetyHeld && off.St.InCharge && oo.Handled && off.St.Category == CombatFightCategory.Jump && !oo.Shifted,
            "CMY hook (C3): safety refusal while in charge keeps script in charge (no SafetyHold, no shift)");
        // 2 ↔ 1 blinks 0.3 s apart: stays ⑥r
        int shifts0 = h.St.CategoryShifts;
        for (int k = 0; k < 5; k++) { h.Mine = 1; h.Cat = CombatFightCategory.Jump; h.Run(3f + k * 0.6f); h.Mine = 2; h.Cat = CombatFightCategory.ManyRanged; h.Run(3.3f + k * 0.6f); }
        Program.Check(h.St.Category == CombatFightCategory.ManyRanged && h.St.CategoryShifts == shifts0 && !h.St.SafetyHeld && !h.St.Released && h.St.Retakes == 0,
            "CMY hook: 2→1→2 blinks (0.3 s) — ⑥r stays, no shift, no hold, no release");
        // 2 → 1 for 1 s: back to 1:1
        h.Mine = 1; h.Cat = CombatFightCategory.Jump; var a = h.Run(10f); var b = h.Run(10.5f); var c = h.Run(10.8f);
        Program.Check(!a.Shifted && !b.Shifted && c.Shifted && h.St.Category == CombatFightCategory.Jump && h.St.InCharge,
            "CMY hook: one enemy for 0.75 s (seen at 10.0 / 10.5 / 10.8) — ⑥r → ⑦b at the observation past ManySettleSeconds");
        // a dodge under way: 1 → 2 waits for its end
        h.Mine = 2; h.Cat = CombatFightCategory.ManyRanged; var d1 = h.Run(12f, dodging: true); var d2 = h.Run(12.3f);
        Program.Check(!d1.Shifted && d2.Shifted && h.St.Category == CombatFightCategory.ManyRanged, "CMY hook: a dodge under way — the shift waits for the observation after it");
        // N2: ⑥r and the observation sees nobody targeting me (None) — no shift (the fight's tail)
        h.Mine = 0; h.Cat = CombatFightCategory.None; h.Run(13f); h.Run(14f);
        Program.Check(h.St.Category == CombatFightCategory.ManyRanged, "CMY hook N2: ⑥r with nobody targeting me (None) — no shift");
        // C3: ranged weapon lost / ManyThreats while in charge stays in charge (no SafetyHold)
        h.Mine = 2; h.Cat = CombatFightCategory.Many; h.Safety = CombatSafety.ManyThreats; var r3 = h.Run(15f);
        Program.Check(!r3.HeldNow && !h.St.SafetyHeld && h.St.InCharge && r3.Handled, "CMY hook R3 (C3): ManyThreats while in charge keeps script in charge (no SafetyHold)");
        // the take of ⑥r itself: category ⑥r at the take
        var t = new HFake { Mine = 3, Cat = CombatFightCategory.ManyRanged }; var to = t.Run(1f);
        Program.Check(to.Start && t.St.Category == CombatFightCategory.ManyRanged && t.St.InCharge, "CMY hook: a ⑥r observation is taken as ⑥r");
    }

    // ---- 7.2 the escape (B2 / R1)
    static void Escape()
    {
        // the target a slime one swing from dead, another a caveling whose one hit downs me (worst 1), my health 45
        var one = new CombatEscapeFacts { Threats = 2, TargetHitsToKill = 1, WorstHitsICanTake = 2, SumHitsToKill = 1 };
        var many = AICombatDecide.ManyEscape(one, 1, 4, 1);
        var manyZeroOthers = AICombatDecide.ManyEscape(one, 1, 0, 1);
        var call = AICombatDecide.EscapeRule(many, P);
        var callZero = AICombatDecide.EscapeRule(manyZeroOthers, P);
        var callOne = AICombatDecide.EscapeRule(one, P);
        var two = new CombatEscapeFacts { Threats = 2, TargetHitsToKill = 2, WorstHitsICanTake = 2, SumHitsToKill = 2 };
        var manyTwo = AICombatDecide.ManyEscape(two, 1, 4, 1);
        var callTwo = AICombatDecide.EscapeRule(manyTwo, P);
        var manyGone = AICombatDecide.ManyEscape(one, 1, 4, 1, targetGone: true);
        var callGone = AICombatDecide.EscapeRule(manyGone, P);
        Program.Check(many.WorstHitsICanTake == 1 && many.SumHitsToKill == 5 && many.TargetHitsToKill == 1 && !call.Fight && call.Rule == "one-hit-down"
            && callZero.Fight && callZero.Rule == "one-swing-left"
            && callOne.Fight && callOne.Rule == "one-swing-left"
            && manyTwo.TargetHitsToKill == 2 && callTwo.Decided && !callTwo.Fight && callTwo.Rule == "one-hit-down"
            && manyGone.TargetHitsToKill == 4 && callGone.Decided && !callGone.Fight && callGone.Rule == "one-hit-down",
            "CMY escape: multi-foe 1-swing-left leaves when other threats remain (one-hit-down) and finishes only in 1v1 or when other hits == 0");
        var none = AICombatDecide.ManyEscape(one, 0, 0, 0);
        Program.Check(none.Equals(one), "CMY escape: no others — the facts as before (1:1 unchanged)");
        var sat = AICombatDecide.ManyEscape(new CombatEscapeFacts { Threats = 2, TargetHitsToKill = int.MaxValue, SumHitsToKill = int.MaxValue, WorstHitsICanTake = 3 }, 5, int.MaxValue, 1);
        Program.Check(sat.SumHitsToKill == int.MaxValue && sat.WorstHitsICanTake == 3, "CMY escape: an unknown count stays unknown (no overflow), the least hits I can take kept");
        // the reopen
        Program.Check(!AICombatFire.NoBackAfter("many-corner") && AICombatFire.ManyBackOk(true, 0, 2f, P) && !AICombatFire.ManyBackOk(true, P.MaxSwitchBacks, 2f, P) && !AICombatFire.ManyBackOk(false, 0, 2f, P) && !AICombatFire.ManyBackOk(true, 0, 0.5f, P),
            "CMY reopen: 'many-corner' is no NoBackAfter word; ManyBackOk = the arm, the back count, the swap's gap");
        var m = new ManyMemory();
        bool r1 = AICombatMany.ReopenDue(3f, false, m, 10f, true, 0, 5f, P), r2 = AICombatMany.ReopenDue(3f, false, m, 10.3f, true, 0, 5f, P), r3 = AICombatMany.ReopenDue(3f, false, m, 10.5f, true, 0, 5f, P);
        bool r4 = AICombatMany.ReopenDue(2f, false, m, 10.6f, true, 0, 5f, P), r5 = AICombatMany.ReopenDue(3f, false, m, 10.7f, true, 0, 5f, P);
        Program.Check(!r1 && !r2 && r3 && !r4 && !r5, "CMY reopen: the way open ReopenRun for 0.5 s → back; a shorter run starts the clock over");
    }

    // ---- 7.2 the pure parts
    static CombatGround Ground(float x, float y, Func<int, int, bool> wall, Func<int, int, bool> slow = null)
    {
        var g = new CombatGround(7);
        g.Build(x, y, 0f, (tx, ty) => wall(tx, ty) ? CombatGround.Tile : CombatGround.Open, slow);
        return g;
    }
    static ManyThreat Melee(int id, float x, float y, float meX, float meY, float chase = 4.8f, float zone = 2.0f)
    {
        float d = (float)Math.Sqrt((x - meX) * (x - meX) + (y - meY) * (y - meY));
        return new ManyThreat { Id = id, Name = "m" + id, Kind = ManyKind.Melee, X = x, Y = y, Dist = d, Zone = zone, Danger = zone, Band = AICombatMany.ManyBand(ManyKind.Melee, zone, 0f, P), Chase = chase, Hp = 100, HitsLeft = 4, LineOpen = true, TargetsMe = true, HitIn = 99f, ShotGateOk = true, MeleeQuiet = true };
    }
    static void Pure()
    {
        // AwayDir: two from the east → west; a wall on the west → another way; boxed in → none
        var open = Ground(0f, 0f, (x, y) => false);
        var t = new List<ManyThreat> { Melee(1, 3f, 0.5f, 0f, 0f), Melee(2, 3f, -0.5f, 0f, 0f) };
        bool a1 = AICombatMany.AwayDir(0f, 0f, t, open, P, out float dx, out float dy, out _, out string p1);
        var westWall = Ground(0f, 0f, (x, y) => x <= -1);
        bool a2 = AICombatMany.AwayDir(0f, 0f, t, westWall, P, out float dx2, out float dy2, out _, out string p2);
        var box = Ground(0f, 0f, (x, y) => Math.Abs(x) >= 1 || Math.Abs(y) >= 1);
        bool a3 = AICombatMany.AwayDir(0f, 0f, t, box, P, out _, out _, out float run3, out string p3);
        Program.Check(a1 && dx < -0.9f && p1 == "0" && a2 && dx2 > -0.5f && Math.Abs(dy2) > 0.5f && !a3 && p3 == "none",
            $"CMY AwayDir: west away from two in the east ({dx:F2},{dy:F2}); a west wall → a side way ({dx2:F2},{dy2:F2} '{p2}'); boxed in → none (run {run3:F2})");
        // the slow cells come last
        var slowWest = Ground(0f, 0f, (x, y) => false, (x, y) => x <= -1);
        AICombatMany.AwayDir(0f, 0f, t, slowWest, P, out float dx4, out _, out _, out _);
        Program.Check(dx4 > -0.99f, $"CMY AwayDir: the slow floor straight away is left for a way that is not slow ({dx4:F2})");
        // an Unknown's circle is not walked into
        var tu = new List<ManyThreat> { Melee(1, 3f, 0f, 0f, 0f), new ManyThreat { Id = 9, Kind = ManyKind.Unknown, X = -2.5f, Y = 0f, Dist = 2.5f, Band = P.UnknownAvoid, Zone = P.UnknownAvoid } };
        AICombatMany.AwayDir(0f, 0f, tu, open, P, out float ux, out float uy, out _, out string up);
        Program.Check(Math.Sqrt((ux * 2 + 2.5f) * (ux * 2 + 2.5f) + uy * 2 * uy * 2) >= P.UnknownAvoid - 0.6f || up == "none", $"CMY AwayDir I6: an Unknown's 3-tile circle is not walked deeper into ({ux:F2},{uy:F2})");
        // KiteShotOk: a slime 4 tiles off (chase 1.5) → a shot; a caveling at 3.2 (4.8) → no
        var slime = new ManyThreat { Kind = ManyKind.Jump, Dist = 3f, Chase = 1.5f, Danger = 1.73f };
        var cav = new ManyThreat { Kind = ManyKind.Melee, Dist = 2.6f, Chase = 4.8f, Danger = 2.0f };
        Program.Check(AICombatMany.KiteShotOk(new List<ManyThreat> { slime }, 5.7f, P, out _) && !AICombatMany.KiteShotOk(new List<ManyThreat> { slime, cav }, 5.7f, P, out int kw) && kw == 1,
            "CMY KiteShotOk: a slime 3 tiles off → a walking shot; a caveling at 2.6 shuts it (Dist + ShotLen × (KBow × walk − chase) < danger + pad)");
        // DodgePick: the urgent one in the east, another's area right on the straight way back (west) → not west
        var tw = new List<ManyThreat> { Melee(1, 1.5f, 0f, 0f, 0f), Melee(2, -2.2f, 0f, 0f, 0f) };
        var u0 = tw[0]; u0.Hazard = true; u0.HitIn = 0.3f; u0.PreferX = -1f; u0.PreferY = 0f; u0.Need = 1.5f; u0.AreaX = 1.5f; u0.AreaY = 0f; u0.AreaR = 2f; tw[0] = u0;
        var u1 = tw[1]; u1.AreaX = -2.2f; u1.AreaY = 0f; u1.AreaR = 2f; tw[1] = u1;
        AICombatMany.DodgePick(0f, 0f, tw, 0, open, P, out float px, out float py, out bool forced, out string pk);
        Program.Check(!forced && Math.Abs(py) > 0.7f, $"CMY DodgePick: the straight way back runs into another's zone — a side way ({px:F2},{py:F2} '{pk}')");
        // a shot's lane counts as an area
        var tl = new List<ManyThreat> { tw[0], new ManyThreat { Id = 3, Kind = ManyKind.Shooter, X = 0f, Y = 8f, HasLane = true, LaneX = -1f, LaneY = 5f, LaneDX = 0f, LaneDY = -1f, LaneW = 0.6f } };
        AICombatMany.DodgePick(0f, 0f, tl, 0, open, P, out float lx, out float ly, out _, out _);
        bool inLane = false; for (float s = 0.5f; s <= 1.5f; s += 0.5f) inLane |= AICombatMany.InArea(tl[1], lx * s, ly * s, P);
        Program.Check(!inLane, $"CMY DodgePick I7: another shooter's line is not stepped into ({lx:F2},{ly:F2})");
        // PickTarget: the line open first, a brute outside its window last, the fewest shots left, the nearest; held 0.5 s
        var m = new ManyMemory();
        var tp = new List<ManyThreat> { Melee(1, 5f, 0f, 0f, 0f), Melee(2, 3f, 0f, 0f, 0f), new ManyThreat { Id = 3, Kind = ManyKind.Charge, X = 2f, Y = 0f, Dist = 2f, LineOpen = true, HitsLeft = 1, Hp = 50 }, new ManyThreat { Id = 4, Kind = ManyKind.Unknown, Dist = 1f, LineOpen = true, HitsLeft = 0 } };
        var x0 = tp[0]; x0.HitsLeft = 2; tp[0] = x0; var x1 = tp[1]; x1.LineOpen = false; x1.HitsLeft = 1; tp[1] = x1;
        int pick1 = AICombatMany.PickTarget(tp, m, 1f, false, P);
        var x0b = tp[0]; x0b.HitsLeft = 9; tp[0] = x0b; int held = AICombatMany.PickTarget(tp, m, 1.3f, false, P);
        var tp2 = new List<ManyThreat>(tp); var y2 = tp2[2]; y2.Window = true; tp2[2] = y2;
        int after = AICombatMany.PickTarget(tp2, m, 1.6f, false, P);
        Program.Check(pick1 == 0 && held == 0 && after == 2, $"CMY PickTarget: line open > a brute out of its window last > fewest shots; held 0.5 s; the brute in its window then ({pick1},{held},{after})");
        // the hysteresis: near in < band, out > band + BandExit; fast out under 0.9 × walk for 1 s
        var mh = new ManyMemory(); float band = AICombatMany.ManyBand(ManyKind.Melee, 2f, 0f, P);
        var th = new List<ManyThreat> { Melee(1, band - 0.1f, 0f, 0f, 0f, 6f) };
        AICombatMany.Update(th, mh, 0f, 5.7f, P); bool n1 = mh.Foes[1].Near, f1 = mh.Foes[1].Fast;
        var h2 = th[0]; h2.Dist = band + 0.2f; h2.Chase = 5f; th[0] = h2; AICombatMany.Update(th, mh, 0.5f, 5.7f, P); bool n2 = mh.Foes[1].Near, f2 = mh.Foes[1].Fast;
        AICombatMany.Update(th, mh, 1.6f, 5.7f, P); bool f3 = mh.Foes[1].Fast;
        h2.Dist = band + 0.5f; th[0] = h2; AICombatMany.Update(th, mh, 1.7f, 5.7f, P); bool n3 = mh.Foes[1].Near;
        Program.Check(n1 && f1 && n2 && f2 && !f3 && !n3, "CMY hysteresis: near stays until band + BandExit; fast stays until under 0.9 × walk for 1 s (I4)");
        // the progress (N3): a threat leaving the sense changes nothing, a drop counts
        var mp = new ManyMemory();
        AICombatMany.Update(new List<ManyThreat> { Melee(1, 3f, 0f, 0f, 0f), Melee(2, 4f, 0f, 0f, 0f) }, mp, 0f, 5.7f, P);
        AICombatMany.Update(new List<ManyThreat> { Melee(1, 3f, 0f, 0f, 0f) }, mp, 1f, 5.7f, P);
        long s1 = mp.DamageSum; var dropped = Melee(1, 3f, 0f, 0f, 0f); dropped.Hp = 68; AICombatMany.Update(new List<ManyThreat> { dropped }, mp, 2f, 5.7f, P);
        Program.Check(s1 == 0 && mp.DamageSum == 32 && Math.Abs(mp.DmgAt - 2f) < 1e-4f, "CMY progress N3: a threat gone changes nothing; a drop of 32 counts (the clock at its time)");
        // ModeHold: kite → stand within 0.3 s is held
        var mm = new ManyMemory();
        var tk = new List<ManyThreat> { Melee(1, band - 0.5f, 0f, 0f, 0f, 3f), Melee(2, 9f, 0f, 0f, 0f, 3f) };
        var fi = new ManyFrameIn { Now = 0f, MeX = 0f, MeY = 0f, WalkEff = 5.7f, T = tk, G = open, CanShoot = true, ShootMax = 10f, HasMelee = true, ArmOk = true, SinceSwap = 9f };
        var f0 = AICombatMany.Frame(fi, mm, P);
        var k1 = tk[0]; k1.Dist = band + 1f; k1.X = band + 1f; tk[0] = k1; fi.Now = 0.1f; var fa = AICombatMany.Frame(fi, mm, P); fi.Now = 0.35f; var fb = AICombatMany.Frame(fi, mm, P);
        Program.Check(f0.Mode == ManyMode.Kite && f0.MoveX < -0.5f && fa.Mode == ManyMode.Kite && fb.Mode == ManyMode.Stand, $"CMY Frame ModeHold: kite held 0.3 s after the threat left its band, then stand ({f0.Mode},{fa.Mode},{fb.Mode})");
    }

    // ---- 코드 검수 1 (code-review-1.md): one check per finding
    static void Review1()
    {
        // 차단 1: the other enemy's one hit by ITS OWN seen record (none: the reckoned one) — the target's seen 8 made a caveling's 30 look like ~10
        var byTarget = AICombatFacts.Taken(new CombatTakenIn { Field = 30, Data = 30, SeenMax = 8, MyMaxHp = 100 }, P);
        var byOwn = AICombatFacts.Taken(new CombatTakenIn { Field = 30, Data = 30, SeenMax = 0, MyMaxHp = 100 }, P);
        int hp = 30;
        var one = new CombatEscapeFacts { Threats = 2, TargetHitsToKill = 3, WorstHitsICanTake = AICombatFacts.HitsICanTake(hp, 8), SumHitsToKill = 3 };
        var good = AICombatDecide.EscapeRule(AICombatDecide.ManyEscape(one, AICombatFacts.HitsICanTake(hp, byOwn.OneHit), 4, 1), P);
        var bad = AICombatDecide.EscapeRule(AICombatDecide.ManyEscape(one, AICombatFacts.HitsICanTake(hp, byTarget.OneHit), 4, 1), P);
        string rules = Src("AICombatRules.cs"), many = Src("AICombatScriptSkill.Many.cs"), brain = Src("AIBrain.CombatScript.cs");
        Program.Check(byOwn.OneHit >= 30 && byTarget.OneHit < 20 && good.Decided && !good.Fight && good.Rule == "one-hit-down" && !(bad.Decided && !bad.Fight)
            && rules.Contains("seenOf != null ? seenOf(o.E.Index) : 0") && rules.Contains("many ? seenOf(target.E.Index) : -1") && many.Contains("others, AIBrain.CombatScriptSeen") && brain.Contains("r.SeenBy.TryGetValue(index, out int v) ? v : 0"),
            $"CMY 검수 1 차단 1: after a 1:1 with a slime (seen 8) a caveling joins (reckoned {byOwn.OneHit}), health 30 — its own record → leave (the slime's seen 8 → {byTarget.OneHit}: stays); the escape reads run.SeenBy per enemy");
        // 재검수 2 차단 1: ⑥r with no others (the slime died) — the caveling (reckoned 33) by its own record, not the slime's seen 8; the held one's record follows it
        {
            var solo = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 3, WorstHitsICanTake = AICombatFacts.HitsICanTake(30, byOwn.OneHit), SumHitsToKill = 3 }, P);
            var soloBad = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 3, WorstHitsICanTake = AICombatFacts.HitsICanTake(30, byTarget.OneHit), SumHitsToKill = 3 }, P);
            Program.Check(solo.Decided && !solo.Fight && !(soloBad.Decided && !soloBad.Fight) && rules.Contains("bool many = seenOf != null;") && brain.Contains("r.St.OneHitSeen = e != Entity.Null && r.SeenBy.TryGetValue(e.Index, out int v) ? v : 0;") && many.Contains("if (target != null) AIBrain.CombatScriptSetHeld(target.E);"),
                "CMY 재검수 2 차단 1: ⑥r with no other threat and after ⑥r → 1:1 — the target by its own record (leave at 30 against a reckoned 33); SetHeld puts the new one's record into st.OneHitSeen");
        }
        // 중요 1 / 사소 4
        Program.Check(!AICombatMany.EngagePass(true, false) && AICombatMany.EngagePass(true, true) && !AICombatMany.EngagePass(false, true) && brain.Contains("if (!AICombatMany.EngagePass(lc.Leave || recLeave, canFlee)) return;") && brain.Contains("now, true);   // 검수 1 사소 4"),
            "CMY 검수 1 중요 1 / 사소 4: a ⑥r take's health leave with no way to run is taken (no Release); the engage leave sums the swings (R1)");
        // 중요 2: the corner's no-gain reads the longest way that does not go deeper, not the way picked
        var g = Ground(0f, 0f, (x, y) => x == -2 && y == 0);
        var tp = new List<ManyThreat> { Melee(1, 3f, 0.5f, 0f, 0f), Melee(2, 3f, -0.5f, 0f, 0f) };
        AICombatMany.AwayDir(0f, 0f, tp, g, P, out _, out _, out float runPicked, out _, out float best, P.ReopenLook);
        var mm = new ManyMemory(); bool melee = false;
        for (float now = 0f; now < 3f; now += 0.05f)
        {
            var o = AICombatMany.Frame(new ManyFrameIn { Now = now, MeX = 0f, MeY = 0f, WalkEff = 5.7f, T = tp, G = g, CanShoot = false, ShootMax = 10f, HasMelee = true, ArmOk = true, SinceSwap = 9f }, mm, P);
            melee |= o.ToMelee;
        }
        Program.Check(best >= P.ReopenRun && !melee, $"CMY 검수 1 중요 2: a pillar two tiles west — the picked way runs {runPicked:F2}, the longest open way {best:F2}: 3 s with no gain is no corner");
        // 중요 3: 1:1 ↔ ⑥r blinking every 2.4 s, ten times — at most one ⑥r → 1:1 (hold 2 s, cap 1), 1:1 → ⑥r never held back
        var h = new HFake(); h.Run(1f); int ups = 0, downs = 0; float t0 = 2f;
        for (int k = 0; k < 10; k++)
        {
            h.Mine = 2; h.Cat = CombatFightCategory.ManyRanged; var a = h.Run(t0 + k * 2.4f); if (a.Shifted && a.ShiftTo == CombatFightCategory.ManyRanged) ups++;
            h.Mine = 1; h.Cat = CombatFightCategory.Jump;
            for (float d = 0.3f; d < 2.4f - 1e-3f; d += 0.3f) { var b = h.Run(t0 + k * 2.4f + d); if (b.Shifted && b.ShiftTo == CombatFightCategory.Jump) downs++; }
        }
        Program.Check(downs <= 1 && ups <= 2 && h.St.DownShifts <= 1 && !h.St.SafetyHeld && !h.St.Released, $"CMY 검수 1 중요 3: 2 ↔ 1 blinking ten times — ⑥r → 1:1 at most once ({downs}), 1:1 → ⑥r {ups} (no weapon flutter), no hold, no release");
        // 중요 4: no progress = RangedStuckSeconds from the first shot after the last damage, a shot in it, none flying
        var ms = new ManyMemory { DmgAt = 5f };
        ms.NoteShots(3, 5f); ms.NoteShots(3, 12f); bool noShot = ms.RangedStuck(13.5f, false, P);
        ms.NoteShots(4, 13.9f); bool flying = ms.RangedStuck(21.95f, true, P), early = ms.RangedStuck(21.8f, false, P), due = ms.RangedStuck(21.95f, false, P);
        ms.DmgAt = 22f; ms.NoteShots(4, 22f); bool afterDmg = ms.RangedStuck(31f, false, P);
        Program.Check(!noShot && !flying && !early && due && !afterDmg, "CMY 검수 1 중요 4: 8 s with no shot is no 'no progress'; a shot at 13.9 counts from 13.9, not while its arrow flies; a new damage starts over");
        // HEAD 결정 D3: cornered melee with no 'every other quiet' window — relaxed after ManyMeleeRelaxSeconds; a foretold attack still dodged first
        {
            var tq = new List<ManyThreat> { Melee(1, 1.0f, 0f, 0f, 0f), Melee(2, 1.0f, 0.3f, 0f, 0f) };
            var q1 = tq[1]; q1.MeleeQuiet = false; tq[1] = q1;
            var mr = new ManyMemory(); bool rEarly = false, rLate = false;
            for (float now = 0f; now < 1.5f; now += 0.05f)
            {
                var o = AICombatMany.Frame(new ManyFrameIn { Now = now, MeX = 0f, MeY = 0f, WalkEff = 5.7f, T = tq, G = Ground(0f, 0f, (x, y) => false), InMelee = true, HasMelee = true, ArmOk = false, SinceSwap = 9f }, mr, P);
                if (now < P.ManyMeleeRelaxSeconds - 0.06f) rEarly |= o.MeleeStrikeOk; else rLate |= o.MeleeStrikeOk && o.MeleeRelaxed;
            }
            var tz = new List<ManyThreat>(tq); var z1 = tz[1]; z1.Hazard = true; z1.HitIn = 0.3f; tz[1] = z1;
            var oz = AICombatMany.Frame(new ManyFrameIn { Now = 1.6f, MeX = 0f, MeY = 0f, WalkEff = 5.7f, T = tz, G = Ground(0f, 0f, (x, y) => false), InMelee = true, HasMelee = true, ArmOk = false, SinceSwap = 9f }, mr, P);
            Program.Check(!rEarly && rLate && oz.Dodging && !oz.MeleeStrikeOk, "CMY HEAD 결정 D3: cornered melee — no swing while another is not quiet for ManyMeleeRelaxSeconds, then on the target's gate alone; another's foretold attack is dodged first");
        }
        // 검수 3: melee no-reach only when the melee body asked for a walk that did not move — a bait's stand (no walk asked) keeps the sword
        {
            var far = new List<ManyThreat> { Melee(1, 1.8f, 0f, 0f, 0f), Melee(2, 0f, 2.2f, 0f, 0f) };
            ManyFrameOut Run(bool walking)
            {
                var mn = new ManyMemory(); var last = new ManyFrameOut();
                for (float now = 0f; now < 2f; now += 0.05f) { last = AICombatMany.Frame(new ManyFrameIn { Now = now, MeX = 0f, MeY = 0f, WalkEff = 5.7f, T = far, G = Ground(0f, 0f, (x, y) => Math.Abs(x) >= 2 || Math.Abs(y) >= 2), InMelee = true, MeleeWalking = walking, HasMelee = true, ArmOk = true, SinceSwap = 9f }, mn, P); if (last.ToRanged) break; }
                return last;
            }
            var bait = Run(false); var blocked = Run(true);
            string mny = Src("AICombatScriptSkill.Many.cs");
            Program.Check(!bait.ToRanged && blocked.ToRanged && blocked.NoReach && mny.Contains("MeleeWalking = !_st.Ranged && _mMeleeWalked"),
                "CMY 검수 3: in melee with nothing in reach — standing on purpose (bait, no walk asked) keeps the sword 2 s; a walk asked that does not move goes back to the bow (NoReach)");
        }
        // 중요 5: the rest's hold shoots and takes no melee switch when cornered
        var box = Ground(0f, 0f, (x, y) => Math.Abs(x) >= 1 || Math.Abs(y) >= 1);
        var near = new List<ManyThreat> { Melee(1, 1.8f, 0f, 0f, 0f), Melee(2, 0f, 1.9f, 0f, 0f) };
        var mh = new ManyMemory(); bool toMelee = false, shot = false;
        for (float now = 0f; now < 1f; now += 0.05f)
        {
            var o = AICombatMany.Frame(new ManyFrameIn { Now = now, MeX = 0f, MeY = 0f, WalkEff = 5.7f, T = near, G = box, CanShoot = true, ShootMax = 10f, HasMelee = true, ArmOk = true, SinceSwap = 9f, NoCornerMelee = true }, mh, P);
            toMelee |= o.ToMelee; shot |= o.Shoot;
        }
        Program.Check(!toMelee && shot && many.Contains("NoStrike = (_st.FleeRetry && !bossFleeCanCounter) || noArmHold || _st.FleePending(now), NoCornerMelee = _st.HoldNoStrike"), "CMY 검수 1 중요 5: the health flight's rest (Hold) in ⑥r shoots (design 3.8) and takes no melee switch when boxed in");
    }

    // ---- 7.3 the model
    sealed class Foe
    {
        public int Id; public ManyKind Kind; public float X, Y, Chase, Reach = 1.5f, Zone = 2f; public int Hp = 100, Dmg = 20; public bool Alive = true, OnMe = true;
        public int Phase; public float PhaseLeft, Cd, LandX, LandY, AirLeft; public float LaneX, LaneY, LaneDX, LaneDY, Run; public bool Hit;
        public float ShotCd = 1.5f, ShotT = -1f; public float ShotX, ShotY, ShotDX, ShotDY; public float HomeX, HomeY; public float WindowLeft; public bool Lunge;
    }
    sealed class Scene
    {
        public string Name; public int Runs; public Func<int, Random, List<Foe>> Make; public Func<int, int, bool> Wall = (x, y) => false; public bool Melee = true; public Func<float, float, bool> Block = (x, y) => false; public float StartHp = 100f; public float MeX, MeY; public float Seconds = 60f; public bool Lunge;
        public Func<int, int, bool> Slow; public float SlowK = 0.5f;   // 검수 4 중요 3: slime floor (null: none — the old scenes unchanged), its walk factor
        public bool UseEngageClock; public float ClockOffset;        // production engage-clock mode for ManyEscape simulation checks
    }
    sealed class Tally { public int Downs, Hits, Overlap, Kills, Runs, Escapes, Shots, Corners, Switches, Reopens, MeleeRuns, UnknownIn, FoesTotal; public float Time, DodgeTime, Flips, ShotHits; public int SecondShotHits; public int ReopenRuns; public int Swings, RelaxedSwings, SwingRuns, RelaxedRuns, StuckCornerRuns, ShortWayCornerRuns, StuckSeenRuns, StandShots;
        // 결함 1 (orbit-measure): Zone 안 시간, 벽 1.75칸 안 시간, 출발점 최대 거리 합, 적 옆 비집기, kite 걸음 종류, FreeRun 수, Frame 시간(ticks)
        public float InZone, WallTime, FarSum, SlowTime; public int Squeeze, KiteFrames, WayWide, WayOrbit, WayNarrow, WayBack, FreeRunMax, OrbitTurns; public long FreeRunSum; public List<long> Ticks; }

    static readonly string Trace = Environment.GetEnvironmentVariable("CMY_TRACE");   // a scene name: its first run frame by frame (debugging only)
    static Tally Sim(Scene sc, int seed, CombatScriptParams pp = null, bool measure = false)
    {
        pp = pp ?? P;
        var rnd = new Random(seed); var ta = new Tally(); if (measure) ta.Ticks = new List<long>(1 << 16);
        var sw = new System.Diagnostics.Stopwatch();
        for (int run = 0; run < sc.Runs; run++)
        {
            var foes = sc.Make(run, rnd); ta.FoesTotal += foes.FindAll(f => f.Kind != ManyKind.Unknown).Count;
            if (sc.Lunge) foreach (var lf in foes) lf.Lunge = true;
            float far = 0f; bool squeezing = false;
            float meX = sc.MeX, meY = sc.MeY, hp = sc.StartHp; var mem = new ManyMemory(); bool melee = false; float shotCd = 0f, slowLeft = 0f, swingCd = 0f, lastHit = -9f; int backs = 0; float swapAt = -9f;
            bool cornered = false, reopened = false; bool escaped = false; bool swung = false, relaxed = false, stuckCorner = false, shortCorner = false, stuckSeen = false;
            var g = new CombatGround(7);
            float dt = 0.05f; int flips0 = 0; bool meleeWalked = false;
            for (float now = 0f; now < sc.Seconds; now += dt)
            {
                if (hp <= 0f) { ta.Downs++; break; }
                if (foes.TrueForAll(f => !f.Alive || f.Kind == ManyKind.Unknown)) break;
                g.Build(meX, meY, now, (x, y) => sc.Wall(x, y) ? CombatGround.Tile : CombatGround.Open, sc.Slow);
                float slowK = sc.Slow != null && g.IsSlowAt(meX, meY) ? sc.SlowK : 1f; if (slowK < 1f) ta.SlowTime += dt;
                var T = new List<ManyThreat>();
                foreach (var f in foes)
                {
                    if (!f.Alive) continue;
                    float dx = meX - f.X, dy = meY - f.Y, d = (float)Math.Sqrt(dx * dx + dy * dy);
                    var t = new ManyThreat { Id = f.Id, Name = f.Kind + "" + f.Id, Kind = f.Kind, X = f.X, Y = f.Y, Dist = d, Chase = f.Chase, Hp = f.Hp, HitsLeft = (f.Hp + 31) / 32, LineOpen = true, TargetsMe = f.OnMe, HitIn = 99f, MeleeQuiet = true };
                    if (f.Kind == ManyKind.Jump)
                    {
                        var J = JumpProfile.Red;
                        t.Zone = J.Range; t.Danger = J.Range; t.Band = AICombatMany.ManyBand(ManyKind.Jump, 0f, J.Range, P);
                        var ph = f.Phase == 1 ? CombatJumpPhase.Windup : f.Phase == 2 ? CombatJumpPhase.Air : CombatJumpPhase.Ready;
                        t.ShotGateOk = AICombatFire.JumpShotOk(ph, f.Phase == 1 ? f.PhaseLeft : -1f, J); t.MeleeQuiet = t.ShotGateOk;
                        float ld = f.Phase == 2 ? Dist(meX, meY, f.LandX, f.LandY) : 99f;
                        t.Hazard = f.Phase == 2 && ld < J.ClearTiles + 0.2f; t.HitIn = f.Phase == 2 ? f.PhaseLeft : 99f;
                        if (t.Hazard) { t.PreferX = meX - f.LandX; t.PreferY = meY - f.LandY; t.Need = J.ClearTiles + J.ClearPad - ld + 0.3f; }
                        t.AreaX = f.Phase == 2 ? f.LandX : f.X; t.AreaY = f.Phase == 2 ? f.LandY : f.Y; t.AreaR = f.Phase == 2 ? J.ClearTiles : J.Range;
                    }
                    else if (f.Kind == ManyKind.Charge)
                    {
                        t.Zone = P.KeepChargeMin; t.Danger = P.KeepShotMinTiles; t.Band = AICombatMany.ManyBand(ManyKind.Charge, 0f, 0f, P); t.Window = f.Phase == 3;
                        bool live = f.Phase == 1 || f.Phase == 2;
                        if (live) { t.HasLane = true; t.LaneX = f.LaneX; t.LaneY = f.LaneY; t.LaneDX = f.LaneDX; t.LaneDY = f.LaneDY; t.LaneW = AIChargeMath.HitReach + 0.3f; }
                        float side = Math.Abs((meX - f.LaneX) * f.LaneDY - (meY - f.LaneY) * f.LaneDX), along = (meX - f.LaneX) * f.LaneDX + (meY - f.LaneY) * f.LaneDY;
                        t.Hazard = live && along > -0.5f && side < AIChargeMath.HitReach + 0.5f; t.HitIn = f.Phase == 2 ? 0f : f.Phase == 1 ? f.PhaseLeft : 99f;
                        if (t.Hazard) { float s = (meX - f.LaneX) * f.LaneDY - (meY - f.LaneY) * f.LaneDX >= 0f ? 1f : -1f; t.PreferX = f.LaneDY * s; t.PreferY = -f.LaneDX * s; t.Need = 1.5f; }
                        t.ShotGateOk = !live || d > 6f; t.MeleeQuiet = !live; t.AreaX = f.X; t.AreaY = f.Y; t.AreaR = 1.2f;
                    }
                    else if (f.Kind == ManyKind.Unknown)
                    { t.Zone = P.UnknownAvoid; t.Danger = P.UnknownAvoid; t.Band = P.UnknownAvoid; t.ShotGateOk = true; }
                    else
                    {
                        t.Zone = f.Zone; t.Danger = f.Zone; t.Band = AICombatMany.ManyBand(ManyKind.Melee, f.Zone, 0f, P);
                        var r = new CombatFoeRead { Phase = f.Phase == 1 ? 1 : 0, PhaseLeft = f.Phase == 1 ? f.PhaseLeft : 0f, CooldownLeft = f.Cd, Anticipation = 0.55f, Range = f.Reach, BodyRadius = 0.3f, Dist = d, SinceTellEnd = f.Phase == 2 ? 0.55f - f.PhaseLeft : -1f, HitMeAgo = -1f, CooldownMin = 1f };
                        bool attacking = f.Phase >= 1;
                        t.Hazard = attacking && d <= f.Zone + P.DodgeReachPad + (mem.LastDodgeBy == f.Id ? P.DodgeEdgeHold : 0f); t.HitIn = f.Phase == 1 ? f.PhaseLeft + 0.2f : f.Phase == 2 ? f.PhaseLeft : 99f;
                        if (t.Hazard) { t.PreferX = meX - f.X; t.PreferY = meY - f.Y; t.Need = Math.Min(P.DodgeMaxTiles, Math.Max(1f, f.Zone - d + 0.3f)); }
                        t.AreaX = f.X; t.AreaY = f.Y; t.AreaR = f.Zone + (attacking ? 0.3f : 0f);
                        t.ShotGateOk = !attacking && AICombatMany.MeleeGateOk(r, d, f.Zone, f.Reach, f.Chase, 0f, !f.OnMe, P);
                        t.MeleeQuiet = !attacking && AICombatMany.MeleeGateOk(r, d, f.Zone, f.Reach, f.Chase, 0f, !f.OnMe, P, P.SwingSeconds + P.Margin);
                        if (f.Kind == ManyKind.Shooter)
                        {
                            if (f.ShotT >= 0f) { t.HasLane = true; t.LaneX = f.ShotX; t.LaneY = f.ShotY; t.LaneDX = f.ShotDX; t.LaneDY = f.ShotDY; t.LaneW = 0.6f; }
                            else if (f.Phase == 4) { float ddx = meX - f.X, ddy = meY - f.Y; float dl = Math.Max(1e-3f, d); t.HasLane = true; t.LaneX = f.X; t.LaneY = f.Y; t.LaneDX = ddx / dl; t.LaneDY = ddy / dl; t.LaneW = 0.6f; }
                            if (t.HasLane)
                            {
                                float side = (meX - t.LaneX) * t.LaneDY - (meY - t.LaneY) * t.LaneDX, along = (meX - t.LaneX) * t.LaneDX + (meY - t.LaneY) * t.LaneDY;
                                if (along > 0f && Math.Abs(side) < 0.8f && !t.Hazard) { float s = side >= 0f ? 1f : -1f; t.Hazard = true; t.PreferX = t.LaneDY * s; t.PreferY = -t.LaneDX * s; t.Need = 1f; t.HitIn = f.ShotT >= 0f ? 0.1f : 0.3f; t.ShotGateOk = false; }   // as the skill: the gate shuts while its shot is dodged (rd && the shooter)
                            }
                        }
                    }
                    T.Add(t);
                }
                // Escape rows using production target/others separation (actual TargetHitsToKill, no sum - tHits underflow).
                Foe escTgt = null; float escBestD = float.MaxValue;
                foreach (var f in foes)
                {
                    if (!f.Alive || f.Kind == ManyKind.Unknown || !f.OnMe) continue;
                    if (f.Id == mem.TargetId) { escTgt = f; break; }
                    float fd = Dist(meX, meY, f.X, f.Y);
                    if (fd < escBestD) { escBestD = fd; escTgt = f; }
                }
                if (escTgt != null)
                {
                    int tHits = (escTgt.Hp + 31) / 32;
                    int tTake = AICombatFacts.HitsICanTake((int)hp, escTgt.Dmg);
                    int otherWorst = int.MaxValue, otherSum = 0, otherCnt = 0;
                    foreach (var f in foes)
                    {
                        if (f == escTgt || !f.Alive || f.Kind == ManyKind.Unknown || !f.OnMe) continue;
                        otherCnt++;
                        otherWorst = Math.Min(otherWorst, AICombatFacts.HitsICanTake((int)hp, f.Dmg));
                        otherSum += (f.Hp + 31) / 32;
                    }
                    var one = new CombatEscapeFacts { Threats = 1 + otherCnt, TargetHitsToKill = tHits, WorstHitsICanTake = tTake, SumHitsToKill = tHits, HasEngageClock = sc.UseEngageClock, EngageElapsed = sc.ClockOffset + now };
                    var xf = otherCnt > 0 ? AICombatDecide.ManyEscape(one, otherWorst, otherSum, otherCnt) : one;
                    var call = AICombatDecide.EscapeRule(xf, P);
                    if (call.Decided && !call.Fight && call.Health) { ta.Escapes++; escaped = true; break; }
                }
                var fi = new ManyFrameIn { Now = now, MeX = meX, MeY = meY, WalkEff = P.Walk * slowK, T = T, G = g, CanShoot = !melee && shotCd <= 0f, ShootMax = 10f, InMelee = melee, MeleeWalking = melee && meleeWalked, HasMelee = sc.Melee, ArmOk = true, SwitchBacks = backs, SinceSwap = now - swapAt };
                ManyFrameOut o;
                if (measure) { sw.Restart(); o = AICombatMany.Frame(fi, mem, pp); sw.Stop(); ta.Ticks.Add(sw.ElapsedTicks); } else o = AICombatMany.Frame(fi, mem, pp);
                if (measure)
                {
                    foreach (var tz in T) if (tz.Kind != ManyKind.Unknown && tz.Dist < tz.Danger) { ta.InZone += dt; break; }
                    float wmin = 9f; for (int k8 = 0; k8 < 8; k8++) { double ra = k8 * Math.PI / 4; wmin = Math.Min(wmin, g.FreeRun(meX, meY, (float)Math.Cos(ra), (float)Math.Sin(ra), 1.75f)); }
                    if (wmin < 1.75f - 1e-3f) ta.WallTime += dt;
                    far = Math.Max(far, Dist(meX, meY, sc.MeX, sc.MeY));
                    if (o.Mode == ManyMode.Kite) { ta.KiteFrames++; if (o.WayKind == 1) ta.WayWide++; else if (o.WayKind == 2) ta.WayOrbit++; else if (o.WayKind == 3) ta.WayNarrow++; else if (o.WayKind == 4) ta.WayBack++; }
                    ta.FreeRunSum += o.FreeRuns; ta.FreeRunMax = Math.Max(ta.FreeRunMax, o.FreeRuns);
                    bool sq = false;
                    if (!o.Dodging && !melee && o.MoveX * o.MoveX + o.MoveY * o.MoveY > 1e-6f)
                        foreach (var tz in T) if (tz.Kind != ManyKind.Unknown && tz.Dist < tz.Zone + 0.5f && o.MoveX * (tz.X - meX) + o.MoveY * (tz.Y - meY) > 0f) { sq = true; break; }
                    if (sq && !squeezing) ta.Squeeze++;
                    squeezing = sq;
                }
                if (Trace == sc.Name && run == 0) Console.WriteLine($"      trace t={now:F2} me=({meX:F2},{meY:F2}) hp={hp} mode={o.Mode} run={o.Run:F2} near={o.NearN} shot={o.ShotWhy} move=({o.MoveX:F2},{o.MoveY:F2}) melee={melee} foes=[{string.Join(" ", foes.FindAll(x => x.Alive).ConvertAll(x => $"{x.Id}:({x.X:F1},{x.Y:F1})p{x.Phase}"))}]");
                if (o.Mode == ManyMode.Dodge) ta.DodgeTime += dt;
                if (o.Stuck) stuckSeen = true;
                if (o.ToMelee) { melee = true; cornered = true; ta.Corners++; ta.Switches++; swapAt = now; if (o.CornerWhy == "stuck") stuckCorner = true; if (o.CornerWhy == "shortWay") shortCorner = true; }
                if (o.ToRanged) { melee = false; reopened = true; backs++; ta.Reopens++; ta.Switches++; swapAt = now; }
                // my move
                float wx = o.MoveX, wy = o.MoveY; float speed = P.Walk * slowK * (slowLeft > 0f ? P.KBow : 1f);
                Foe tf = foes.Find(f => f.Alive && f.Id == o.TargetId);
                if (melee && tf != null && !o.Dodging)
                {
                    float dx = tf.X - meX, dy = tf.Y - meY, d = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (d > 1.1f) { wx = dx / d; wy = dy / d; } else { wx = 0f; wy = 0f; }
                    meleeWalked = wx != 0f || wy != 0f;
                    if (d <= 1.3f && swingCd <= 0f && o.MeleeStrikeOk) { tf.Hp -= 40; swingCd = 0.5f; slowLeft = 0.4f; ta.Swings++; swung = true; if (o.MeleeRelaxed) { ta.RelaxedSwings++; relaxed = true; } }
                }
                float wl = (float)Math.Sqrt(wx * wx + wy * wy);
                if (wl > 1e-4f)
                {
                    float nx = meX + wx / wl * speed * dt, ny = meY + wy / wl * speed * dt;
                    if (!sc.Wall(CombatGround.TileOf(nx), CombatGround.TileOf(ny)) && !sc.Block(nx, ny)) { meX = nx; meY = ny; }
                }
                if (o.Shoot && shotCd <= 0f && tf != null && tf.Kind != ManyKind.Unknown && Dist(meX, meY, tf.X, tf.Y) <= 10f) { tf.Hp -= tf.Kind == ManyKind.Charge && tf.Phase != 3 ? 8 : 32; shotCd = 0.5f; slowLeft = P.ShotLen; ta.Shots++; if (o.Stuck) ta.StandShots++; }
                shotCd -= dt; slowLeft -= dt; swingCd -= dt;
                foreach (var f in foes) if (f.Alive && f.Hp <= 0) { f.Alive = false; ta.Kills++; }
                foreach (var u in foes) if (u.Alive && u.Kind == ManyKind.Unknown && Dist(meX, meY, u.X, u.Y) < P.UnknownAvoid - 0.3f) { ta.UnknownIn++; break; }
                // the enemies
                foreach (var f in foes)
                {
                    if (!f.Alive) continue;
                    int dmg = StepFoe(f, meX, meY, dt, sc.Wall, rnd);
                    if (dmg > 0) { hp -= dmg; ta.Hits++; if (now - lastHit < 1f) ta.Overlap++; lastHit = now; if (f.Kind == ManyKind.Shooter && f.Phase == 0) ta.SecondShotHits++; }
                }
                ta.Time += dt;
            }
            ta.Flips += mem.ModeFlips - flips0; ta.Runs++; ta.FarSum += far; ta.OrbitTurns += mem.OrbitTurns;
            if (cornered) ta.MeleeRuns++; if (reopened) ta.ReopenRuns++; if (swung) ta.SwingRuns++; if (relaxed) ta.RelaxedRuns++; if (stuckCorner) ta.StuckCornerRuns++; if (shortCorner) ta.ShortWayCornerRuns++; if (stuckSeen) ta.StuckSeenRuns++;
        }
        return ta;
    }
    static float Dist(float ax, float ay, float bx, float by) { float x = ax - bx, y = ay - by; return (float)Math.Sqrt(x * x + y * y); }

    // one enemy's 0.05 s; returns the damage dealt to me
    static int StepFoe(Foe f, float meX, float meY, float dt, Func<int, int, bool> wall, Random rnd)
    {
        float dx = meX - f.X, dy = meY - f.Y, d = (float)Math.Sqrt(dx * dx + dy * dy);
        void walk(float vx, float vy, float sp)
        {
            float l = (float)Math.Sqrt(vx * vx + vy * vy); if (l < 1e-4f) return;
            float nx = f.X + vx / l * sp * dt, ny = f.Y + vy / l * sp * dt;
            if (!wall(CombatGround.TileOf(nx), CombatGround.TileOf(ny))) { f.X = nx; f.Y = ny; }
        }
        f.Cd = Math.Max(0f, f.Cd - dt);
        switch (f.Kind)
        {
            case ManyKind.Unknown:
            {
                float hx = f.HomeX + (float)Math.Cos(f.Run) * 2f, hy = f.HomeY + (float)Math.Sin(f.Run) * 2f; f.Run += dt * 0.6f;
                walk(hx - f.X, hy - f.Y, 1.5f); return 0;
            }
            case ManyKind.Jump:
            {
                var J = JumpProfile.Red;
                if (f.Phase == 0) { if (d <= J.Range && f.Cd <= 0f) { f.Phase = 1; f.PhaseLeft = J.Tell; } else walk(dx, dy, f.Chase); return 0; }
                f.PhaseLeft -= dt;
                if (f.Phase == 1 && f.PhaseLeft <= 0f) { f.Phase = 2; f.PhaseLeft = J.Air; f.LandX = meX; f.LandY = meY; return 0; }
                if (f.Phase == 2) { f.X += (f.LandX - f.X) * Math.Min(1f, dt / Math.Max(dt, f.PhaseLeft + dt)); f.Y += (f.LandY - f.Y) * Math.Min(1f, dt / Math.Max(dt, f.PhaseLeft + dt)); if (f.PhaseLeft <= 0f) { f.X = f.LandX; f.Y = f.LandY; f.Phase = 3; f.PhaseLeft = 0.5f /* the landing's pause (JumpAttackStateSystem.cs:268) */; f.Cd = 1.5f; return Dist(meX, meY, f.LandX, f.LandY) < 1.4f ? f.Dmg : 0; } return 0; }
                if (f.Phase == 3 && f.PhaseLeft <= 0f) f.Phase = 0;
                return 0;
            }
            case ManyKind.Charge:
            {
                if (f.Phase == 0) { if (d < 6f && f.Cd <= 0f) { f.Phase = 1; f.PhaseLeft = 0.8f; f.LaneX = f.X; f.LaneY = f.Y; f.LaneDX = dx / Math.Max(1e-3f, d); f.LaneDY = dy / Math.Max(1e-3f, d); } else walk(dx, dy, f.Chase); return 0; }
                f.PhaseLeft -= dt;
                if (f.Phase == 1 && f.PhaseLeft <= 0f) { f.Phase = 2; f.Run = 0f; f.Hit = false; return 0; }
                if (f.Phase == 2)
                {
                    float step = 12f * dt; f.X += f.LaneDX * step; f.Y += f.LaneDY * step; f.Run += step;
                    int dmg = 0; if (!f.Hit && Dist(meX, meY, f.X, f.Y) < AIChargeMath.HitReach) { f.Hit = true; dmg = f.Dmg; }
                    if (f.Run >= 8f || wall(CombatGround.TileOf(f.X), CombatGround.TileOf(f.Y))) { f.Phase = 3; f.PhaseLeft = 3.6f; }
                    return dmg;
                }
                if (f.Phase == 3 && f.PhaseLeft <= 0f) { f.Phase = 0; f.Cd = 1f; }
                return 0;
            }
            default:
            {
                int dmg = 0;
                if (f.Kind == ManyKind.Shooter)
                {
                    if (f.ShotT >= 0f)
                    {
                        float step = 10f * dt; f.ShotX += f.ShotDX * step; f.ShotY += f.ShotDY * step; f.ShotT += dt;
                        if (Dist(meX, meY, f.ShotX, f.ShotY) < 0.5f) { dmg = 30; f.ShotT = -1f; }
                        else if (f.ShotT > 1.5f) f.ShotT = -1f;
                    }
                    f.ShotCd -= dt;
                    if (f.Phase == 4) { f.PhaseLeft -= dt; if (f.PhaseLeft <= 0f) { f.Phase = 0; f.ShotT = 0f; f.ShotX = f.X; f.ShotY = f.Y; f.ShotDX = dx / Math.Max(1e-3f, d); f.ShotDY = dy / Math.Max(1e-3f, d); f.ShotCd = 2.5f; } return dmg; }
                    if (f.Phase == 0 && f.ShotCd <= 0f && d > 3f && d < 10f) { f.Phase = 4; f.PhaseLeft = 0.6f; return dmg; }
                }
                if (f.Phase == 0)
                {
                    if (d <= f.Reach + 0.3f && f.Cd <= 0f) { f.Phase = 1; f.PhaseLeft = 0.55f; }
                    else if (d > f.Reach) walk(dx, dy, f.Chase);
                    return dmg;
                }
                f.PhaseLeft -= dt;
                if (f.Phase == 1 && f.Lunge && d > 0.9f) walk(dx, dy, f.Chase * 0.5f);   // orbit-measure: the wind-up follows at half its run (review-1 LUNGE; no game measure)
                if (f.Phase == 1 && f.PhaseLeft <= 0f) { f.Phase = 2; f.PhaseLeft = 0.25f; f.Hit = false; }
                if (f.Phase == 2 && !f.Hit && f.PhaseLeft <= 0.05f) { f.Hit = true; if (d <= f.Zone - 0.1f) dmg += f.Dmg; }
                if (f.Phase == 2 && f.PhaseLeft <= 0f) { f.Phase = 0; f.Cd = 1f; }
                return dmg;
            }
        }
    }

    static Foe Cav(int id, float x, float y) => new Foe { Id = id, Kind = ManyKind.Melee, X = x, Y = y, Chase = 4.8f, Dmg = 20 };
    static Foe Fast(int id, float x, float y) => new Foe { Id = id, Kind = ManyKind.Melee, X = x, Y = y, Chase = 6.0f, Dmg = 20 };
    static Foe Slime(int id, float x, float y, int dmg = 29) => new Foe { Id = id, Kind = ManyKind.Jump, X = x, Y = y, Chase = 1.5f, Dmg = dmg, Hp = 150, Cd = 0.5f };
    static Foe Brute(int id, float x, float y) => new Foe { Id = id, Kind = ManyKind.Charge, X = x, Y = y, Chase = 0.5f, Dmg = 35, Hp = 120, Cd = 1f };
    static Foe Shaman(int id, float x, float y, float shotCd = 1.5f) => new Foe { Id = id, Kind = ManyKind.Shooter, X = x, Y = y, Chase = 3f, Dmg = 20, ShotCd = shotCd };
    static Foe Unknown(int id, float x, float y) => new Foe { Id = id, Kind = ManyKind.Unknown, X = x, Y = y, HomeX = x, HomeY = y, OnMe = false };

    static void Model()
    {
        var res = new List<string>();
        Tally Do(Scene s, int seed = 11) { var t = Sim(s, seed); res.Add($"{s.Name}: runs {t.Runs} downs {t.Downs} escapes {t.Escapes} hits {t.Hits} overlap {t.Overlap} kills {t.Kills}/{t.FoesTotal} shots/s {(t.Time > 0 ? t.Shots / t.Time : 0):F2} dodge {(t.Time > 0 ? t.DodgeTime / t.Time : 0):F2} flips/s {(t.Time > 0 ? t.Flips / t.Time : 0):F2} corners {t.Corners} reopens {t.Reopens} unknownIn {t.UnknownIn} paths: cornerRuns {t.MeleeRuns} swingRuns {t.SwingRuns} relaxedRuns {t.RelaxedRuns} stuckCornerRuns {t.StuckCornerRuns} shortWayRuns {t.ShortWayCornerRuns} stuckRuns {t.StuckSeenRuns} standShots {t.StandShots}"); return t; }
        float ang(Random r) => (float)(r.NextDouble() * Math.PI * 2);

        var s1 = Do(new Scene { Name = "slime2 open", Runs = 20, Make = (i, r) => { float a = ang(r); return new List<Foe> { Slime(1, 6f * (float)Math.Cos(a), 6f * (float)Math.Sin(a)), Slime(2, 6f * (float)Math.Cos(a + 0.7f), 6f * (float)Math.Sin(a + 0.7f)) }; } });
        Program.Check(s1.Downs == 0 && s1.Hits == 0 && s1.Kills == s1.FoesTotal && s1.Corners == 0, $"CMY model slime 2, open ground: hit 0, all killed, no melee switch — {res[res.Count - 1]}");
        var s2 = Do(new Scene { Name = "slime5 half ring", Runs = 20, Make = (i, r) => { var l = new List<Foe>(); for (int k = 0; k < 5; k++) { float a = (float)(k * Math.PI / 4); l.Add(Slime(k + 1, 5f * (float)Math.Cos(a), 5f * (float)Math.Sin(a))); } return l; } });
        Program.Check(s2.Downs == 0 && s2.Hits <= s2.Runs, $"CMY model slime 5 half ring: down 0, hits ≤ 1 a run — {res[res.Count - 1]}");
        var s3 = Do(new Scene { Name = "slime10", Runs = 10, Seconds = 90f, Make = (i, r) => { var l = new List<Foe>(); for (int k = 0; k < 10; k++) { float a = ang(r); float rr = 5f + (float)r.NextDouble() * 4f; l.Add(Slime(k + 1, rr * (float)Math.Cos(a), rr * (float)Math.Sin(a))); } return l; } });
        Program.Check(s3.Downs == 0 && (s3.Time > 0 ? s3.Shots / s3.Time : 0) >= 0.8f && (s3.Time > 0 ? s3.DodgeTime / s3.Time : 1) <= 0.4f, $"CMY model slime 10 (I3): down 0 (leave counted), ≥ 0.8 shots/s, dodge share ≤ 0.4 — {res[res.Count - 1]}");
        var s4 = Do(new Scene { Name = "caveling2 open", Runs = 20, Make = (i, r) => { float a = ang(r); return new List<Foe> { Cav(1, 7f * (float)Math.Cos(a), 7f * (float)Math.Sin(a)), Cav(2, 7f * (float)Math.Cos(a + 0.5f), 7f * (float)Math.Sin(a + 0.5f)) }; } });
        Program.Check(s4.Downs == 0 && s4.Overlap <= s4.Runs / 2 && (s4.Time > 0 ? s4.Flips / s4.Time : 9) <= 2f, $"CMY model caveling 2 (D1 kiting): down 0, overlapping hits ≤ 0.5 a run, walk↔stand ≤ 2/s (I4) — {res[res.Count - 1]}");
        res.Add($"  (caveling 2 kills {s4.Kills}/{s4.FoesTotal}, design 1st aim ≥ 16/20 runs)");
        var s5 = Do(new Scene { Name = "caveling1 slime2", Runs = 20, Make = (i, r) => { float a = ang(r); return new List<Foe> { Cav(1, 7f * (float)Math.Cos(a), 7f * (float)Math.Sin(a)), Slime(2, 5f * (float)Math.Cos(a + 1.5f), 5f * (float)Math.Sin(a + 1.5f)), Slime(3, 5f * (float)Math.Cos(a - 1.5f), 5f * (float)Math.Sin(a - 1.5f)) }; } });
        Program.Check(s5.Downs == 0, $"CMY model caveling 1 + slime 2: down 0 — {res[res.Count - 1]}");
        var s6 = Do(new Scene { Name = "fast1 slime1", Runs = 10, Make = (i, r) => { float a = ang(r); return new List<Foe> { Fast(1, 7f * (float)Math.Cos(a), 7f * (float)Math.Sin(a)), Slime(2, 5f * (float)Math.Cos(a + 2f), 5f * (float)Math.Sin(a + 2f)) }; } });
        Program.Check(s6.Downs == 0 && (s6.Time > 0 ? s6.Flips / s6.Time : 9) <= 2f, $"CMY model fast (chase 6.0) + slime: down 0, mode flips ≤ 2/s — {res[res.Count - 1]}");
        var s7 = Do(new Scene { Name = "brute1 slime1", Runs = 20, Make = (i, r) => { float a = ang(r); return new List<Foe> { Brute(1, 7f * (float)Math.Cos(a), 7f * (float)Math.Sin(a)), Slime(2, 5f * (float)Math.Cos(a + 2f), 5f * (float)Math.Sin(a + 2f)) }; } });
        Program.Check(s7.Downs == 0, $"CMY model MushroomBrute + slime (D4): down 0 — {res[res.Count - 1]}");
        var s8 = Do(new Scene { Name = "shaman1 caveling1", Runs = 20, Make = (i, r) => { float a = ang(r); return new List<Foe> { Shaman(1, 8f * (float)Math.Cos(a), 8f * (float)Math.Sin(a)), Cav(2, 7f * (float)Math.Cos(a + 1f), 7f * (float)Math.Sin(a + 1f)) }; } });
        Program.Check(s8.Downs == 0, $"CMY model CavelingShaman + caveling (D4): down 0 — {res[res.Count - 1]}");
        var s9 = Do(new Scene { Name = "shaman2", Runs = 10, Make = (i, r) => { float a = ang(r); return new List<Foe> { Shaman(1, 8f * (float)Math.Cos(a), 8f * (float)Math.Sin(a), 1.0f), Shaman(2, 8f * (float)Math.Cos(a + 1.2f), 8f * (float)Math.Sin(a + 1.2f), 1.5f) }; } });
        Program.Check(s9.Downs == 0, $"CMY model shaman 2, shots 0.5 s apart (I7): down 0 — {res[res.Count - 1]}");
        var s10 = Do(new Scene { Name = "unknown1 slime2", Runs = 10, Make = (i, r) => new List<Foe> { Unknown(9, -3.5f, 0f), Slime(1, 5f, 1f), Slime(2, 5f, -1f) } });
        Program.Check(s10.Downs == 0 && s10.UnknownIn == 0, $"CMY model an Unknown near + slime 2 (I6): never inside its circle, down 0 — {res[res.Count - 1]}");
        // the corner: a pocket open only toward the east, two cavelings come from the east
        Func<int, int, bool> pocket = (x, y) => x < -1 || Math.Abs(y) > 1 && x < 3;
        var s11 = Do(new Scene { Name = "corner caveling2 melee", Runs = 10, Wall = pocket, Make = (i, r) => new List<Foe> { Cav(1, 6f, 0.5f), Cav(2, 6.5f, -0.5f) } });
        Program.Check(s11.MeleeRuns == s11.Runs && s11.Downs == 0, $"CMY model corner + caveling 2 + a sword (D3): cornered → melee every run, down 0 — {res[res.Count - 1]}");
        // the same pocket, but open to the north too: back to the bow when the way is open
        // 검수 1 사소 5 (design 7.3 '위 장면, 구석 밖 길 열림'): the wall corner of s11 — cornered → melee; when the cavelings fall the way out opens → the bow
        // (HEAD 결정 D3 뒤: the corner is seen sooner and the melee kills both before any way opens — a third caveling comes later from afar: the way out
        // opens while it is still coming → the bow at it)
        var s12 = Do(new Scene { Name = "corner reopen", Runs = 10, Wall = pocket, Make = (i, r) => new List<Foe> { Cav(1, 6f, 0.5f), Cav(2, 6.5f, -0.5f), Cav(3, 16f, 0f) } });
        Program.Check(s12.MeleeRuns >= 8 && s12.ReopenRuns >= 8 && s12.Downs == 0, $"CMY model corner reopen (design 7.3 ≥ 8/10): cornered → melee, then back to the bow when the way opens (melee runs {s12.MeleeRuns}, reopen runs {s12.ReopenRuns}) — {res[res.Count - 1]}");
        // a short pocket whose one mouth both cavelings stand in — cornered; two attacking in turn are never both quiet, so after ManyMeleeRelaxSeconds the
        // melee swings on the target's own gate (HEAD 결정, D3 "물러날곳이 없으면 근접으로 바꿔서 공격"): kills happen, down 0 or the health leave
        Func<int, int, bool> pocketS = (x, y) => x < -1 || Math.Abs(y) > 1 && x < 1;
        // 재검수 2: the cavelings start close (they reach me before the bow kills one) — the pass needs the path itself: cornered, melee swings, a relaxed swing
        var s16 = Do(new Scene { Name = "short pocket", Runs = 10, Wall = pocketS, Make = (i, r) => new List<Foe> { Cav(1, 2.0f, 0.5f), Cav(2, 2.4f, -0.5f) } });
        Program.Check(s16.Downs == 0 && s16.MeleeRuns >= 1 && s16.Swings >= 1,   /* the coordinator's formula (cornered ≥ 1, melee swing ≥ 1, down 0); relaxed swings are reported (the relax itself: the unit check above) */ $"CMY model short pocket, both in its mouth (HEAD 결정 D3): the path taken — cornered {s16.MeleeRuns}/10, melee swings {s16.Swings} (runs {s16.SwingRuns}), relaxed swings {s16.RelaxedSwings} (runs {s16.RelaxedRuns}), down 0 (kills {s16.Kills}/{s16.FoesTotal}, escapes {s16.Escapes}) — {res[res.Count - 1]}");
        // 재검수 2 중요 1: the review's own case — the far start of the short pocket (the body stood still at (0.27,1.26) from 4.2 s, never cornered, never shot)
        var s19 = Do(new Scene { Name = "short pocket far", Runs = 10, Wall = pocketS, Make = (i, r) => new List<Foe> { Cav(1, 6f, 0.5f), Cav(2, 6.5f, -0.5f) } });
        /* HEAD 결정 (b58d4956 뒤): stuck with nothing within the sword's reach — the bow stays and shoots standing */ Program.Check(s19.Downs == 0 && s19.StuckSeenRuns >= 8 && s19.StandShots >= 1, $"CMY model 재검수 2 — the far-start short pocket: stuck seen {s19.StuckSeenRuns}/10, standing shots {s19.StandShots}, melee switches {s19.MeleeRuns}, kills {s19.Kills}/{s19.FoesTotal}, down 0 — {res[res.Count - 1]}");
        // 재검수 2 중요 1: the walk asked for does not move (a body the walk map does not know) — no way: cornered by "stuck" → melee; no sword: the stand's shots
        var s17 = Do(new Scene { Name = "stuck body", Runs = 10, Block = (x, y) => true, Make = (i, r) => new List<Foe> { Cav(1, 7f, 0.5f), Cav(2, 7.5f, -0.5f) } });
        Program.Check(s17.StandShots >= 1 && s17.Downs == 0, /* HEAD 결정: rooted and no enemy within the sword's reach — the bow stays, standing shots */ $"CMY model fully rooted (HEAD 결정): the bow stays while nothing is within the sword's reach — standing shots {s17.StandShots}, down 0 (stuck runs {s17.StuckSeenRuns}, melee switches {s17.Corners}, swings {s17.Swings}, kills {s17.Kills}/{s17.FoesTotal}, escapes {s17.Escapes}) — {res[res.Count - 1]}");
        var s18 = Do(new Scene { Name = "stuck body no sword", Runs = 10, Block = (x, y) => true, Melee = false, Make = (i, r) => new List<Foe> { Cav(1, 7f, 0.5f), Cav(2, 7.5f, -0.5f) } });
        Program.Check(s18.Shots > 0 && s18.Corners == 0 && s18.Downs == 0, $"CMY model 재검수 2 중요 1 — stuck, no melee weapon: the stand's shots ({s18.Shots}), down 0 — {res[res.Count - 1]}");
        // 검수 1 중요 2: a pillar two tiles west, the north-west / south-west open — never cornered
        var s15 = Do(new Scene { Name = "pillar caveling2", Runs = 20, Wall = (x, y) => x == -2 && y == 0, Make = (i, r) => { float a = (float)((r.NextDouble() - 0.5) * 0.6); return new List<Foe> { Cav(1, 7f * (float)Math.Cos(a), 7f * (float)Math.Sin(a) + 0.5f), Cav(2, 7.5f * (float)Math.Cos(a), 7.5f * (float)Math.Sin(a) - 0.5f) }; } });
        Program.Check(s15.Corners == 0 && s15.Downs == 0, $"CMY model 검수 1 중요 2 — a pillar behind, a side open: no melee switch — {res[res.Count - 1]}");
        var s13 = Do(new Scene { Name = "corner no sword", Runs = 10, Wall = pocket, Melee = false, Make = (i, r) => new List<Foe> { Cav(1, 6f, 0.5f), Cav(2, 6.5f, -0.5f) } });
        Program.Check(s13.Corners == 0 && s13.Shots > 0, $"CMY model corner, no melee weapon: the bow stays (shots, no switch) — {res[res.Count - 1]}");
        var s14 = Do(new Scene { Name = "weak start caveling1 slime2", Runs = 10, StartHp = 45f, Make = (i, r) => new List<Foe> { new Foe { Id = 1, Kind = ManyKind.Melee, X = 7f, Y = 0f, Chase = 4.8f, Dmg = 50 }, new Foe { Id = 2, Kind = ManyKind.Jump, X = -5f, Y = 1f, Chase = 1.5f, Dmg = 12, Hp = 40 }, new Foe { Id = 3, Kind = ManyKind.Jump, X = -5f, Y = -1f, Chase = 1.5f, Dmg = 12, Hp = 40 } } });
        Program.Check(s14.Downs == 0 && s14.Escapes >= 1, $"CMY model the strong one not the target (B2/R1): the leave by the caveling's one hit, down 0 — {res[res.Count - 1]}");
        var s14Clock = Do(new Scene { Name = "clocked low-hits many", Runs = 5, StartHp = 80f, UseEngageClock = true, ClockOffset = 10f, Make = (i, r) => new List<Foe> { new Foe { Id = 1, Kind = ManyKind.Melee, X = 7f, Y = 0f, Chase = 4.8f, Dmg = 45, Hp = 120 }, new Foe { Id = 2, Kind = ManyKind.Jump, X = -5f, Y = 1f, Chase = 1.5f, Dmg = 12, Hp = 60 } } });
        Program.Check(s14Clock.Downs == 0 && s14Clock.Escapes == s14Clock.Runs, $"CMY model clocked low-hits escape: after 10s with 2-hit non-target and 2-hit target, escapes every run — {res[res.Count - 1]}");
        foreach (var l in res) Console.WriteLine("    CMY " + l);
    }

    // ---- 7.4 the wiring in the Unity sources
    static void Wiring()
    {
        string skill = Src("AICombatScriptSkill.cs"), many = Src("AICombatScriptSkill.Many.cs"), brain = Src("AIBrain.CombatScript.cs"), shoot = Src("AICombatScriptSkill.Shoot.cs"), sw = Src("AICombatSwitch.cs"), rules = Src("AICombatRules.cs");
        int iHold = skill.IndexOf("if (HoldRetryGo(sense, target, now, server, player)) return Flee(server, player, now);", StringComparison.Ordinal);
        int iMany = skill.IndexOf("if (ManyShiftSeen(server, player, sense, target, now)) return ManyFight(server, player, now, sense, target);", StringComparison.Ordinal);
        int iRetry = skill.IndexOf("if (_st.FleeRetry)\n", StringComparison.Ordinal); if (iRetry < 0) iRetry = skill.IndexOf("if (_st.FleeRetry)\r\n", StringComparison.Ordinal);
        Program.Check(iHold > 0 && iMany > iHold && iRetry > iMany, "CMY wiring R2: the many body's branch right after HoldRetryGo, before the 1:1 flight-retry block");
        Program.Check(brain.Contains("AICombatScript.ManyBodyOk(run.Mine, hasRanged, true") && brain.Contains("run.Many = true; safety = CombatSafety.Ok; why = run.ManyWhy;") && brain.Contains("ManyBody = !anyBoss && run.Many")
            && brain.IndexOf("if (run.St.Ranged) noMelee = false;", StringComparison.Ordinal) > brain.IndexOf("CombatScriptManyTake(server, player, run);", StringComparison.Ordinal) && brain.Contains("if (run.Mine.Count != 1) return;"),
            "CMY wiring 2.2: the ranged read before the valve, the '유효 safety' (why = ManyWhy, N4), the !anyBoss-guarded category input, the skip only with the ranged weapon set (N5); the 1:1 ranged take untouched");
        Program.Check(!shoot.Contains("ManyArmLost") && !many.Contains("ManyArmLost") && shoot.Contains("_st.Category != CombatFightCategory.ManyRanged && _shStretchShots > 0") && many.Contains("bool noArmHold = _st.HoldNoStrike && !_st.Ranged && _st.MeleeSlot < 0;"),
            "CMY wiring (근접여러마리 설계 1.2) / I5: no ranged weapon left in ⑥r — the melee one (ToMelee, ⑥m), no melee either: the weapon leave; the no-weapon hold dodges and walks away; the 1:1 no-progress row skipped in ⑥r");
        Program.Check(!sw.Contains("combatmanyranged.off") && rules.Contains("IList<AICombatSense.Foe> others = null") && rules.Contains("AICombatDecide.ManyEscape(") && many.Contains("AICombatRules.Escape(server, player, target, sense, _st, now, others, AIBrain.CombatScriptSeen"),
            "CMY wiring: combatmanyranged.off removed (always enabled); the escape with the other threats only from the many body (others = null elsewhere)");
        Program.Check(many.Contains("_st.Progress(-2,") && many.Contains("RangedStuckSeconds") && many.Contains("ManyAllOff(now, P)"),
            "CMY wiring 3.8: the progress over every threat (id −2), 8 s no damage → leave, OffTarget = all threats");
    }

    static void Batch2GateAndStand()
    {
        var open = Ground(0f, 0f, (x, y) => false);
        AIGameFacts.Monster(3009, 0, out var gm3009);
        var cp3009 = CommitProfile.FromFacts(gm3009);

        // S12-1: wall-behind charger + open slime -> global gate opens, slime is targeted and shot
        var vWall = new ChargeView { phase = ChargePhase.Ready, cooldownLeft = 0.2f, aimAtMe = true, targetKnown = true };
        bool gWall = AICombatMany.ChargeGlobalShotGateOk(vWall, cp3009, 12.6f, false, false, P);
        var tS12_1 = new List<ManyThreat>
        {
            new ManyThreat { Id = 1, Name = "MushroomEnemy", Kind = ManyKind.Charge, X = 12.6f, Y = 0f, Dist = 12.6f, Zone = P.KeepChargeMin, Danger = P.KeepShotMinTiles, Band = AICombatMany.ManyBand(ManyKind.Charge, 1.5f, 0f, P), Hp = 100, HitsLeft = 4, LineOpen = false, TargetsMe = true, HitIn = 99f, ShotGateOk = false, HasGlobalGate = true, GlobalShotGateOk = gWall, MeleeQuiet = true },
            Melee(2, 6f, 0f, 0f, 0f, 1.5f, 1.5f),
        };
        var oS12_1 = AICombatMany.Frame(new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = tS12_1, G = open, CanShoot = true, ShootMax = 10f }, new ManyMemory(), P);
        Program.Check(gWall && oS12_1.TargetId == 2 && oS12_1.Shoot,
            $"CMY S12-1: wall-behind charger allows shooting open slime (global={gWall}, target={oS12_1.TargetId}, shoot={oS12_1.Shoot}, why='{oS12_1.ShotWhy}')");

        // S12-2: near imminent !NeedsCapOff charger blocks shooting other targets even when ShotGateOk is true
        float nearDist = Math.Min(2.0f, cp3009.SafeStart - 0.1f);
        var vNear = new ChargeView { phase = ChargePhase.Ready, cooldownLeft = 0.2f, aimAtMe = true, targetKnown = true };
        bool sNear = AICombatMany.ChargeShotGateOk(CommitBodyState.Keep, vNear, cp3009, nearDist, true, 10f, P);
        bool gNear = AICombatMany.ChargeGlobalShotGateOk(vNear, cp3009, nearDist, false, true, P);
        var slime2 = Melee(2, 6f, 0f, 0f, 0f, 1.5f, 1.5f); slime2.HitsLeft = 1;
        var tS12_2 = new List<ManyThreat>
        {
            new ManyThreat { Id = 1, Name = "MushroomEnemy", Kind = ManyKind.Charge, X = nearDist, Y = 0f, Dist = nearDist, Zone = P.KeepChargeMin, Danger = P.KeepShotMinTiles, Band = 1.5f, Hp = 100, HitsLeft = 4, LineOpen = true, TargetsMe = true, HitIn = 99f, ShotGateOk = sNear, HasGlobalGate = true, GlobalShotGateOk = gNear, MeleeQuiet = true },
            slime2,
        };
        var oS12_2 = AICombatMany.Frame(new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = tS12_2, G = open, CanShoot = true, ShootMax = 10f }, new ManyMemory(), P);
        Program.Check(sNear && !gNear && oS12_2.TargetId == 2 && !oS12_2.Shoot && oS12_2.ShotWhy == "gate:MushroomEnemy",
            $"CMY S12-2: near imminent !NeedsCapOff charger blocks other target (shot={sNear}, global={gNear}, target={oS12_2.TargetId}, shoot={oS12_2.Shoot}, why='{oS12_2.ShotWhy}')");

        // S12-3: own target blocked stays blocked even when GlobalShotGateOk is true; passed charger opens global gate
        var vChgAim = new ChargeView { phase = ChargePhase.Charging, aimAtMe = true, targetKnown = true };
        bool gChgLive = AICombatMany.ChargeGlobalShotGateOk(vChgAim, cp3009, 5f, false, true, P, chargePassed: false);
        bool gChgPassed = AICombatMany.ChargeGlobalShotGateOk(vChgAim, cp3009, 5f, false, true, P, chargePassed: true);
        var tS12_3 = new List<ManyThreat>
        {
            new ManyThreat { Id = 1, Name = "MushroomBrute", Kind = ManyKind.Charge, X = 6f, Y = 0f, Dist = 6f, Zone = P.KeepChargeMin, Danger = P.KeepShotMinTiles, Band = AICombatMany.ManyBand(ManyKind.Charge, 1.5f, 0f, P), Hp = 200, HitsLeft = 4, LineOpen = true, TargetsMe = true, HitIn = 99f, ShotGateOk = false, HasGlobalGate = true, GlobalShotGateOk = true, MeleeQuiet = true },
        };
        var oS12_3 = AICombatMany.Frame(new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = tS12_3, G = open, CanShoot = true, ShootMax = 10f }, new ManyMemory(), P);
        Program.Check(oS12_3.TargetId == 1 && !oS12_3.Shoot && oS12_3.ShotWhy == "gate:MushroomBrute" && !gChgLive && gChgPassed,
            $"CMY S12-3: charger target obeys ShotGateOk (shoot={oS12_3.Shoot}, why='{oS12_3.ShotWhy}') and ChargePassed opens global gate (live={gChgLive}, passed={gChgPassed})");

        // C20-1: Stand + !line finds line spot via FindLineSpot, holds spot across frames, clears when LineOpen becomes true
        var gPillar = Ground(0f, 0f, (x, y) => x == 3 && y == 0);
        var mLine = new ManyMemory();
        var foeBlocked = Melee(1, 6f, 0f, 0f, 0f, 1.5f, 1.5f); foeBlocked.LineOpen = false; foeBlocked.Band = 3.5f;
        var oL1 = AICombatMany.Frame(new ManyFrameIn { Now = 1.0f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = new List<ManyThreat> { foeBlocked }, G = gPillar, CanShoot = true, ShootMax = 10f }, mLine, P);
        int sx1 = mLine.LineSpotX, sy1 = mLine.LineSpotY;
        bool step1Ok = oL1.Mode == ManyMode.Stand && !oL1.Shoot && Math.Abs(oL1.MoveY) > 0.3f && oL1.MoveAsIs && mLine.LineSpotOn;
        float mx2 = oL1.MoveX * 0.25f, my2 = oL1.MoveY * 0.25f;
        var foeBlocked2 = foeBlocked; foeBlocked2.Dist = (float)Math.Sqrt((6f - mx2) * (6f - mx2) + my2 * my2);
        var oL2 = AICombatMany.Frame(new ManyFrameIn { Now = 1.1f, MeX = mx2, MeY = my2, WalkEff = P.Walk, T = new List<ManyThreat> { foeBlocked2 }, G = gPillar, CanShoot = true, ShootMax = 10f }, mLine, P);
        bool holdOk = mLine.LineSpotOn && mLine.LineSpotX == sx1 && mLine.LineSpotY == sy1 && oL2.MoveAsIs && oL2.MoveY * oL1.MoveY > 0f;
        var foeOpen = foeBlocked2; foeOpen.LineOpen = true;
        var oL3 = AICombatMany.Frame(new ManyFrameIn { Now = 1.2f, MeX = mx2, MeY = my2, WalkEff = P.Walk, T = new List<ManyThreat> { foeOpen }, G = gPillar, CanShoot = true, ShootMax = 10f }, mLine, P);
        Program.Check(step1Ok && holdOk && !mLine.LineSpotOn && oL3.Shoot,
            $"CMY C20-1: Stand !line seeks spot ({sx1},{sy1}), holds without flipping, clears on open (step1={step1Ok}, hold={holdOk}, on={mLine.LineSpotOn}, shoot={oL3.Shoot})");

        // C20-2: Stand !line safety guards (SafeRetreat/Reposition/NoStrike/ShotCost/band/damageFloor) and PickStandApproachDir damage-floor avoidance
        bool ZeroMove(ManyFrameIn fi) { var mm = new ManyMemory(); var oo = AICombatMany.Frame(fi, mm, P); return oo.MoveX == 0f && oo.MoveY == 0f && !mm.LineSpotOn; }
        var baseIn = new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = new List<ManyThreat> { foeBlocked }, G = gPillar, CanShoot = true, ShootMax = 10f };
        var inSafe = baseIn; inSafe.SafeRetreat = true;
        var inRepo = baseIn; inRepo.Reposition = true;
        var inNoSt = baseIn; inNoSt.NoStrike = true;
        var inCost = baseIn; inCost.ShotCost = (dx, dy) => 1;
        var gNorthDmg = new CombatGround(7);
        gNorthDmg.Build(0f, 0f, 0f, (x, y) => x == 3 && y == 0 ? CombatGround.Tile : CombatGround.Open, null, null, (x, y) => y > 0);
        var mDmg = new ManyMemory();
        var oDmg = AICombatMany.Frame(new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = new List<ManyThreat> { foeBlocked }, G = gNorthDmg, CanShoot = true, ShootMax = 10f }, mDmg, P);
        var foeNorthBand = Melee(2, 0f, 4.0f, 0f, 0f, 1.5f, 1.5f); foeNorthBand.Band = 3.5f; foeNorthBand.NoTarget = true;
        var mBand = new ManyMemory();
        var oBand = AICombatMany.Frame(new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = new List<ManyThreat> { foeBlocked, foeNorthBand }, G = gPillar, CanShoot = true, ShootMax = 10f }, mBand, P);
        var gFrontDmg = new CombatGround(7);
        gFrontDmg.Build(0f, 0f, 0f, (x, y) => x == 3 && y == 0 ? CombatGround.Tile : CombatGround.Open, null, null, (x, y) => x >= 1 && y == 0);
        var foeFar = Melee(1, 12f, 0f, 0f, 0f, 1.5f, 1.5f); foeFar.LineOpen = false; foeFar.Band = 3.5f;
        var oFarDmg = AICombatMany.Frame(new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = new List<ManyThreat> { foeFar }, G = gFrontDmg, CanShoot = true, ShootMax = 7f }, new ManyMemory(), P);
        Program.Check(ZeroMove(inSafe) && ZeroMove(inRepo) && ZeroMove(inNoSt) && ZeroMove(inCost)
            && oDmg.MoveY < -0.3f && mDmg.LineSpotOn && mDmg.LineSpotY < 0
            && oBand.MoveY < -0.3f && mBand.LineSpotOn && mBand.LineSpotY < 0
            && oFarDmg.MoveAsIs && Math.Abs(oFarDmg.MoveY) > 0.2f && !gFrontDmg.IsDamageFloor(CombatGround.TileOf(oFarDmg.MoveX * P.StepLook), CombatGround.TileOf(oFarDmg.MoveY * P.StepLook)),
            $"CMY C20-2: Stand !line guards + band/damage floor avoided (dmgY={oDmg.MoveY:F2}, bandY={oBand.MoveY:F2}, farMove=({oFarDmg.MoveX:F2},{oFarDmg.MoveY:F2}))");

        // C20-3: wall-gap detour uses BFS first walkable step instead of blocked direct vector + 0.25s fail cooldown
        var gGap = Ground(0f, 0f, (x, y) => (x <= 2 && y <= 0 && !(x == 0 && y == 0)) || x == -1 || y == 2);
        var foeGap = Melee(1, 5f, -2f, 0f, 0f, 1.5f, 1.5f); foeGap.LineOpen = false; foeGap.Band = 3.5f;
        var mGap = new ManyMemory();
        var oGap1 = AICombatMany.Frame(new ManyFrameIn { Now = 1.0f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = new List<ManyThreat> { foeGap }, G = gGap, CanShoot = true, ShootMax = 10f }, mGap, P);
        bool directBlocked = !gGap.StepOk(0f, 0f, mGap.LineSpotX, mGap.LineSpotY, P.StepLook, out _, out _, out _);
        var foeGap2 = foeGap; foeGap2.Dist = (float)Math.Sqrt(25f + 9f);
        var oGap2 = AICombatMany.Frame(new ManyFrameIn { Now = 1.1f, MeX = 0f, MeY = 1f, WalkEff = P.Walk, T = new List<ManyThreat> { foeGap2 }, G = gGap, CanShoot = true, ShootMax = 10f }, mGap, P);
        int failCalls = 0;
        var mCool = new ManyMemory();
        Func<int, float, float, bool> alwaysBlocked = (tid, fx, fy) => { failCalls++; return false; };
        AICombatMany.Frame(new ManyFrameIn { Now = 1.0f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = new List<ManyThreat> { foeBlocked }, G = gPillar, CanShoot = true, ShootMax = 10f, LineFrom = alwaysBlocked }, mCool, P);
        int c1 = failCalls;
        AICombatMany.Frame(new ManyFrameIn { Now = 1.1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = new List<ManyThreat> { foeBlocked }, G = gPillar, CanShoot = true, ShootMax = 10f, LineFrom = alwaysBlocked }, mCool, P);
        int c2 = failCalls;
        AICombatMany.Frame(new ManyFrameIn { Now = 1.3f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = new List<ManyThreat> { foeBlocked }, G = gPillar, CanShoot = true, ShootMax = 10f, LineFrom = alwaysBlocked }, mCool, P);
        int c3 = failCalls;
        AICombatMany.Frame(new ManyFrameIn { Now = 1.35f, MeX = 0f, MeY = 1f, WalkEff = P.Walk, T = new List<ManyThreat> { foeBlocked }, G = gPillar, CanShoot = true, ShootMax = 10f, LineFrom = alwaysBlocked }, mCool, P);
        int c4 = failCalls;
        Program.Check(mGap.LineSpotOn && mGap.LineSpotX >= 2 && mGap.LineSpotY == 1 && directBlocked && oGap1.MoveY > 0.9f && oGap1.MoveAsIs && oGap2.MoveX > 0.9f
            && c1 > 0 && c2 == c1 && c3 > c2 && c4 > c3,
            $"CMY C20-3: wall-gap detour first step ({oGap1.MoveX:F2},{oGap1.MoveY:F2}) -> corner ({oGap2.MoveX:F2},{oGap2.MoveY:F2}) to ({mGap.LineSpotX},{mGap.LineSpotY}), fail cooldown calls {c1}/{c2}/{c3}/{c4}");

        string many = Src("AICombatScriptSkill.Many.cs");
        Program.Check(many.Contains("t.HasGlobalGate = true;") && many.Contains("t.GlobalShotGateOk = AICombatMany.ChargeGlobalShotGateOk(")
            && many.Contains("AICombatCommit.ChargePassed(") && many.Contains("FireLineFrom(server, player, sense,") && many.Contains("ManyLineFrom("),
            "CMY S12/C20 wiring: GlobalShotGateOk (with ChargePassed) and FireLineFrom/ManyLineFrom wired in Many.cs");
    }

    static void Batch2OneShot()
    {
        var open = Ground(0f, 0f, (x, y) => false);

        // C18-1: GuessShotGateOk opens on Ready/After, closes on Windup when targeting me, stays overridden by ApplyRangeDodgeThreat
        var gThreat = new ManyThreat { Id = 1, Name = "CavelingSkirmisher", Kind = ManyKind.Guess, NoOneShot = true, ShotGateOk = AICombatMany.GuessShotGateOk(RangePhase.Ready, false) };
        bool readyOpen = gThreat.ShotGateOk;
        bool afterOpen = AICombatMany.GuessShotGateOk(RangePhase.After, false);
        bool windupShut = !AICombatMany.GuessShotGateOk(RangePhase.Windup, false);
        bool windupNotOnMe = AICombatMany.GuessShotGateOk(RangePhase.Windup, true);
        AICombatMany.ApplyRangeDodgeThreat(ref gThreat, true, true, false, 0f, 1f);
        Program.Check(readyOpen && afterOpen && windupShut && windupNotOnMe && !gThreat.ShotGateOk && gThreat.Hazard,
            $"CMY C18-1: GuessShotGateOk ready={readyOpen}, after={afterOpen}, windupShut={windupShut}, notOnMe={windupNotOnMe}, dodgeOverrides={!gThreat.ShotGateOk}");

        // C18-2: OneShotFinishOk allows Melee and plain Guess (HitsLeft==1, HitsICanTake>=3) to bypass own gate/kite while blocking special kinds and unsafe other threats
        var mOne = Melee(1, 5f, 0f, 0f, 0f, 3.0f, 2.0f); mOne.HitsLeft = 1; mOne.ShotGateOk = false; mOne.Band = 3.5f;
        var oStand = AICombatMany.Frame(new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = new List<ManyThreat> { mOne }, G = open, CanShoot = true, ShootMax = 10f, HitsICanTake = 3 }, new ManyMemory(), P);
        var gPlain = mOne; gPlain.Kind = ManyKind.Guess; gPlain.NoOneShot = false;
        var oGuess = AICombatMany.Frame(new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = new List<ManyThreat> { gPlain }, G = open, CanShoot = true, ShootMax = 10f, HitsICanTake = 3 }, new ManyMemory(), P);

        // Kite mode: target itself fails KiteShotOk margin, other threat is far and safe -> one-shot bypass shoots
        var mKiteOne = Melee(1, 2.5f, 0f, 0f, 0f, 4.8f, 2.0f); mKiteOne.HitsLeft = 1; mKiteOne.ShotGateOk = false;
        var mFarSafe = Melee(2, 8f, 0f, 0f, 0f, 1.5f, 1.5f); mFarSafe.HitsLeft = 4; mFarSafe.ShotGateOk = true;
        var oKiteOk = AICombatMany.Frame(new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = new List<ManyThreat> { mKiteOne, mFarSafe }, G = open, CanShoot = true, ShootMax = 10f, HitsICanTake = 3 }, new ManyMemory(), P);

        // Special kinds blocked: Charge (vuln end), Jump, Shooter, Guess with NoOneShot (GuessJump/GuessCharge/GuessShot)
        var chg = new ManyThreat { Id = 1, Name = "MushroomBrute", Kind = ManyKind.Charge, X = 5f, Y = 0f, Dist = 5f, Zone = 3f, Danger = 2.5f, Band = 4f, Hp = 10, HitsLeft = 1, LineOpen = true, TargetsMe = true, HitIn = 99f, ShotGateOk = false };
        var jmp = chg; jmp.Kind = ManyKind.Jump;
        var sht = chg; sht.Kind = ManyKind.Shooter;
        var gNo = gPlain; gNo.NoOneShot = true;
        ManyFrameIn MkIn(List<ManyThreat> list, int hits = 3, Func<float, float, int> cost = null)
            => new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = list, G = open, CanShoot = true, ShootMax = 10f, HitsICanTake = hits, ShotCost = cost };
        bool noSpecial = !AICombatMany.OneShotFinishOk(MkIn(new List<ManyThreat> { chg }), 0, P)
            && !AICombatMany.OneShotFinishOk(MkIn(new List<ManyThreat> { jmp }), 0, P)
            && !AICombatMany.OneShotFinishOk(MkIn(new List<ManyThreat> { sht }), 0, P)
            && !AICombatMany.OneShotFinishOk(MkIn(new List<ManyThreat> { gNo }), 0, P);

        // Safety blocks: HitsICanTake <= 2 / 0, other gate shut, other in Danger (Stand/StandFast/Cornered), other kite shortfall, ShotCost(0,0) > 0
        var oCareful = AICombatMany.Frame(MkIn(new List<ManyThreat> { mOne }, hits: 2), new ManyMemory(), P);
        var oUnknown = AICombatMany.Frame(MkIn(new List<ManyThreat> { mOne }, hits: 0), new ManyMemory(), P);
        var oShotCost = AICombatMany.Frame(MkIn(new List<ManyThreat> { mOne }, hits: 3, cost: (x, y) => 1), new ManyMemory(), P);
        var mOtherGateShut = Melee(2, 6f, 0f, 0f, 0f, 1.5f, 1.5f); mOtherGateShut.HitsLeft = 4; mOtherGateShut.ShotGateOk = false;
        var oOtherGate = AICombatMany.Frame(MkIn(new List<ManyThreat> { mOne, mOtherGateShut }), new ManyMemory(), P);
        var mStandDanger = Melee(2, 4.0f, 0f, 0f, 0f, 1.5f, 1.5f); mStandDanger.HitsLeft = 4; mStandDanger.ShotGateOk = true; mStandDanger.Band = 3.5f; mStandDanger.Danger = 4.5f; mStandDanger.TargetsMe = true;
        var oStandDanger = AICombatMany.Frame(MkIn(new List<ManyThreat> { mOne, mStandDanger }), new ManyMemory(), P);
        var mOtherDanger = Melee(2, 1.8f, 0f, 0f, 0f, 6.0f, 2.0f); mOtherDanger.HitsLeft = 4; mOtherDanger.ShotGateOk = true; mOtherDanger.TargetsMe = true;
        var oOtherDanger = AICombatMany.Frame(MkIn(new List<ManyThreat> { mOne, mOtherDanger }), new ManyMemory(), P);
        var gBox = Ground(0f, 0f, (x, y) => Math.Abs(x) >= 1 || Math.Abs(y) >= 1);
        var mCornerDanger = Melee(2, 1.8f, 0f, 0f, 0f, 3.0f, 2.0f); mCornerDanger.HitsLeft = 4; mCornerDanger.ShotGateOk = true; mCornerDanger.TargetsMe = true;
        var mCornerMem = new ManyMemory();
        var cornerIn = new ManyFrameIn { Now = 0f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = new List<ManyThreat> { mKiteOne, mCornerDanger }, G = gBox, CanShoot = true, ShootMax = 10f, HitsICanTake = 3, HasMelee = false };
        AICombatMany.Frame(cornerIn, mCornerMem, P);
        cornerIn.Now = P.ManyCornerSeconds + 0.1f;
        var oCornerDanger = AICombatMany.Frame(cornerIn, mCornerMem, P);
        var mOtherKiteBad = Melee(2, 2.6f, 0f, 0f, 0f, 4.8f, 2.0f); mOtherKiteBad.HitsLeft = 4; mOtherKiteBad.ShotGateOk = true;
        var oOtherKite = AICombatMany.Frame(MkIn(new List<ManyThreat> { mKiteOne, mOtherKiteBad }), new ManyMemory(), P);

        Program.Check(oStand.Shoot && oGuess.Shoot && oKiteOk.Mode == ManyMode.Kite && oKiteOk.Shoot && noSpecial
            && !oCareful.Shoot && !oUnknown.Shoot && !oShotCost.Shoot
            && oOtherGate.Mode == ManyMode.Stand && !oOtherGate.Shoot
            && oStandDanger.Mode == ManyMode.Stand && !oStandDanger.Shoot
            && oOtherDanger.Mode == ManyMode.StandFast && !oOtherDanger.Shoot
            && oCornerDanger.Mode == ManyMode.Cornered && !oCornerDanger.Shoot
            && !oOtherKite.Shoot,
            $"CMY C18-2: one-shot finish melee={oStand.Shoot}, guess={oGuess.Shoot}, kite={oKiteOk.Shoot}, noSpecial={noSpecial}, standBlock={!oOtherGate.Shoot && !oStandDanger.Shoot}, standFastBlock={!oOtherDanger.Shoot}, corneredBlock={oCornerDanger.Mode == ManyMode.Cornered && !oCornerDanger.Shoot}");

        string many = Src("AICombatScriptSkill.Many.cs");
        Program.Check(many.Contains("AICombatMany.GuessShotGateOk(") && many.Contains("t.NoOneShot = true;") && many.Contains("f.Kind != null && !f.Kind.Melee") && many.Contains("_st.HitsICanTakeNow"),
            "CMY C18 wiring: GuessShotGateOk, NoOneShot (incl. non-melee Guess), and _st.HitsICanTakeNow wired in Many.cs");
    }
}
