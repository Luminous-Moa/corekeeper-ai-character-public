// AICombatHandoff — 전투 스크립트 2c-p (2026-11-15; design: session 코어키퍼-AI-캐릭터 work/2026-11/
// 2026-11-15-원거리스크립트-설계/design-2c.md 개정 3, 8.3 · 16.2; review design-2c-review.md 2판 재검수 중-B). Unity-free (CHO).
//
//   CategoryOf   design 16.2: the category of ONE fight (the enemy that targets me, how many do, my arms) — the same inputs the
//                heavy observation's safety valve reads. 2c-p only needs it for "is this fight the script's now" (the take /
//                the re-take after a safety hold) and for the lines; the decision model's choices do NOT call it yet
//                (removing the model's attack options per category is a later step — ModelMayAttack is not here).
//   ScriptTakes  whether the script takes that category at this stage (2c-p: ① melee 1:1 and ③ no weapon at all — it runs).
//                2d-1a (design-2d.md 개정 2, 4.7 / H13): ⑦a too when the kind is the charge body's (commitKnown: MushroomBrute and
//                no combatcommit.off). ⑦b jump kinds wait for 2d-2, ⑧ bosses stay the decision model's (사용자 결정 E5 (b), A2).
//   Answer       design 8.3: the script's own answer for a branch where it used to hand the fight back to the decision model.
//                Only answers that need no new body (2c-p): the safety hold (re-take when the category is the script's
//                again), 'no progress' → run away, a non-health leave with no way to run → fight on, the health flight's rest
//                (fleerest) → hold the place (dodge and bait, no strike). The emergency branch (exceptions, restarts, the
//                host's stop) still hands back; a hurt with no threat is no fight. Ranged rows (② / 8.2-4) are 2c-1's.
//                2d-1a (제안 6, 정함 2026-11-19): ⑦a charge — the health flight's rest → Hold (the charge body's rest: it strikes
//                only a window within 3 tiles it can reach), a non-health leave with no way to run → fight on, 15 s no progress
//                → let go as before (the open ground of 제안 8 is 2d-1b's).
using System;

// design 16.2. ④ (magic weapons only) needs the 2c-1 ranged candidate; until then a magic weapon is an "other arm" (②).
public enum CombatFightCategory
{
    None,          // no enemy targets me and none is after the host or a mate
    Melee1,        // ① one melee-only kind targets me, I have a melee weapon / damaging tool
    RangedOnly,    // ② … no melee weapon but another arm (2c-1 takes it)
    NoWeapon,      // ③ … no arm at all (the script runs away)
    MagicOnly,     // ④ (2c-1)
    Guard,         // ⑤ enemies after the host or a mate only
    Many,          // ⑥ two or more target me and the many body does not take it (a boss among them: the boss's flight)
    Charge,        // ⑦a a charging kind (2d-1)
    Jump,          // ⑦b a jumping kind (2d-2)
    OtherKind,     // ⑦c ranged / mortar / touch / no attack / its melee switched off (stage 7)
    SlimeBoss,     // ⑧a a jumping boss (2d-3)
    Boss,          // ⑧b any other boss
    UnknownKind,   // ⑨ the components not read, or the game facts do not know it (or know several)
    Ranged,        // ⑦r (R 몸 2026-11-23, 설계 3.3 R): a melee + straight-shot kind the R body takes (AICombatRange.Ok) — before it ⑦c
    ManyRanged,    // the many body (Core/AICombatMany.cs): two or more target me, no boss — it starts with a straight-shot ranged weapon (⑥r) or in melee (⑥m); also one enemy left of a many fight
}

// design 8.3: the branches where the script handed the fight back before 2c-p
public enum CombatHandBranch
{
    SafetyRefused,          // the safety valve (ManyThreats / Unsupported / UnknownKind) at the take or while in charge
    Stuck,                  // 15 s: the target's health unchanged and no hit on me (StuckReleaseSeconds)
    NonHealthCannotFlee,    // a leave not for health (no damage, no progress, …) and no way to run
    FleeRest,               // a health leave from the enemy a health flight escaped from lately, my health not risen (AICombatFlee.FleeRest)
    NoThreatHurt,           // hurt for 2 s with no threat (poison, a floor) — no fight
    Emergency,              // the second exception, the restart limit, the host's /ai stop
}

public enum CombatHandAnswer
{
    LetGo,         // released: the decision model's flow until the fight ends (as before 2c-p)
    SafetyHold,    // not taken / let go while the valve says no; looked at again at events and taken again when it passes (retake)
    Flee,          // the script runs away (the flight body; with no way to run the NonHealthCannotFlee answer follows)
    FightOn,       // the script takes / keeps the fight with the fighting body
    Hold,          // the script takes the fight and holds its place: dodge and bait, never strike
    HandBack,      // let go AND said as a hand-back (the emergency branch: the decision model fights it)
    FleeRetry,     // P1a (3.5.1-4): no way to run and no body for the category — the script keeps the fight, tries the flight again every second and dodges meanwhile
}

public struct CombatCategoryIn
{
    public int Mine;                 // threat enemies that target me (read afresh at the observation)
    public int Others;               // threat enemies after the host or a mate
    public CombatThreatInfo Foe;     // the one that targets me (Mine == 1)
    public bool HasMelee;            // a usable melee weapon or damaging tool (hotbar or bag)
    public bool HasOtherArm;         // 원거리 R1: a ranged candidate (Core/AICombatFire.RangedOk, not worn — AICombatArms.Ranged)
    public bool HasOddArm;           // 원거리 R1: another unbroken distance weapon that is no candidate (a staff, a mortar, a tome …): ④
    public bool ManyBody;            // the many body takes it (the observation's run.Many: ManyBodyOk, or one enemy left of a many fight)
}

public static class AICombatHandoff
{
    // the categories the script takes at this stage (2c-p)
    // P2 (전투 전종 설계 3.3 J): ⑦b too — the jump body (Core/AICombatJump.cs) takes a kind whose only attack is a jump
    public static bool ScriptTakes(CombatFightCategory c, bool commitKnown = false) => c == CombatFightCategory.Melee1 || c == CombatFightCategory.NoWeapon || c == CombatFightCategory.RangedOnly || c == CombatFightCategory.MagicOnly || c == CombatFightCategory.Charge && commitKnown || c == CombatFightCategory.Jump || c == CombatFightCategory.Ranged || c == CombatFightCategory.ManyRanged;   // ⑥r: 여러 마리 원거리

    // design 16.2 — in the order of the safety valve (AICombatScript.Safety): count first, then the kind, then my arms
    public static CombatFightCategory CategoryOf(in CombatCategoryIn c)
    {
        if (c.Mine <= 0) return c.Others > 0 ? CombatFightCategory.Guard : CombatFightCategory.None;
        if (c.Mine > 1) return c.ManyBody ? CombatFightCategory.ManyRanged : CombatFightCategory.Many;
        if (c.ManyBody) return CombatFightCategory.ManyRanged;
        var t = c.Foe;
        if (!t.Known || t.Facts != GameFactsHit.Found) return CombatFightCategory.UnknownKind;
        string other = t.OtherAttacks ?? "";
        bool jumps = t.Jump || Has(other, "jump") || Has(other, "bossJump");
        if (t.Boss) return jumps ? CombatFightCategory.SlimeBoss : CombatFightCategory.Boss;
        if (t.Charge || Has(other, "charge")) return CombatFightCategory.Charge;
        // 검수 1 I1: a jump kind whose wind-up is not longer than the jump body's stop (Electro-Pest 6839: 0.4 ≤ 0.45) is not the jump
        // body's before it is measured — ⑦c as before (the safety valve holds it; the 1대 leave runs)
        if (jumps) return AICombatKind.JumpTellOk(t.JumpTell) ? CombatFightCategory.Jump : CombatFightCategory.OtherKind;
        if (AICombatRange.Ok(t)) return CombatFightCategory.Ranged;   // R 몸: with no melee weapon the take runs away (검수 1 I3, MeleeSlot < 0)
        if (other != "" || t.Range || t.Touch || !t.Melee || t.MeleeDisabled) return CombatFightCategory.OtherKind;
        return c.HasMelee ? CombatFightCategory.Melee1 : c.HasOtherArm ? CombatFightCategory.RangedOnly : c.HasOddArm ? CombatFightCategory.MagicOnly : CombatFightCategory.NoWeapon;   // 원거리 R1: ④ (design-2c 3.1 E4: a magic weapon only = no weapon, runs away)
    }
    static bool Has(string list, string kind)
    {
        foreach (var k in list.Split(',')) if (k.Trim() == kind) return true;
        return false;
    }

    // design 8.3 (the melee column; the ranged column is 2c-1's). retakeOn = CombatScriptParams.SafetyRetakeOn.
    public static CombatHandAnswer Answer(CombatHandBranch b, CombatFightCategory c, bool retakeOn = true)
    {
        bool mine = c == CombatFightCategory.Melee1;
        bool charge = c == CombatFightCategory.Charge;   // 2d-1a: only a fight the script took against the charge body's kind reaches these branches
        switch (b)
        {
            case CombatHandBranch.SafetyRefused: return retakeOn ? CombatHandAnswer.SafetyHold : CombatHandAnswer.LetGo;
            case CombatHandBranch.Stuck: return mine || c == CombatFightCategory.ManyRanged || c == CombatFightCategory.Jump || c == CombatFightCategory.Ranged || c == CombatFightCategory.RangedOnly ? CombatHandAnswer.Flee : CombatHandAnswer.LetGo;   // 원거리 R1: ② runs away too (design-2c 8.3)   // R 몸: ⑦r runs away too (never the decision model)   // ⑦a: let go (제안 6, 정함: as before); 검수 1 B2: ⑦b runs away (a slime is slow)
            case CombatHandBranch.NonHealthCannotFlee: return mine || charge || c == CombatFightCategory.ManyRanged || c == CombatFightCategory.Ranged || c == CombatFightCategory.RangedOnly ? CombatHandAnswer.FightOn : CombatHandAnswer.LetGo;   // 원거리 R1: ② fights on (shoots and dodges where it stands — design-2c 8.3)   // ⑦a: fight on (제안 6, 정함)
            case CombatHandBranch.FleeRest: return FleeRestAnswer(c, false);   // ⑦a: the charge body's rest (제안 6, 정함); P1a: no category lets it go
            case CombatHandBranch.Emergency: return CombatHandAnswer.HandBack;
            default: return CombatHandAnswer.LetGo;   // NoThreatHurt: no enemy — not a fight
        }
    }

    // ---- P1a (전투 전종 설계 개정 2, 3.5.1-4 · 6). Whether the category has a body the script fights it with at this stage: the melee
    // body (a melee-only kind: ① and the arms-less ② ③ ④ — the body dodges, it strikes only with a melee weapon), the charge body
    // (⑦a), and from P2 the jump body (⑦b). ⑦c ⑧ ⑨ have none before P3 / P4.
    public static bool HasBody(CombatFightCategory c)
    {
        switch (c)
        {
            case CombatFightCategory.Melee1: case CombatFightCategory.RangedOnly: case CombatFightCategory.NoWeapon: case CombatFightCategory.MagicOnly: case CombatFightCategory.Charge: return true;
            case CombatFightCategory.Jump: return true;   // P2: the jump body
            case CombatFightCategory.Ranged: return true;   // R 몸: the fighting body with the shot's dodge over it
            case CombatFightCategory.ManyRanged: return true;   // ⑥r: the many body (Core/AICombatMany.cs)
            default: return false;
        }
    }

    // ⑥r (design 3.1판 2.3, N2): a category one enemy that targets me makes, with a body (the ⑥r → 1:1 shift goes only to one of these)
    public static bool OneOnOne(CombatFightCategory c)
        => c == CombatFightCategory.Melee1 || c == CombatFightCategory.RangedOnly || c == CombatFightCategory.MagicOnly || c == CombatFightCategory.NoWeapon
           || c == CombatFightCategory.Charge || c == CombatFightCategory.Jump || c == CombatFightCategory.Ranged;

    // ⑥r (design 3.1판 2.3, B1 — HEAD 결정): the shift of a fight in charge between 1:1 and ⑥r, inside the script (no retake, no hold).
    //   1:1 → ⑥r at once (a dodge under way first: dodging → wait); ⑥r → 1:1 when a real 1:1 category has been seen ManySettleSeconds in a row
    //   (seenSince: when it was first seen so, -1 not); anything else (None, Guard, Many, other 1:1 pairs): no shift.
    public static bool ShiftDue(CombatFightCategory now, CombatFightCategory seen, float seenFor, bool dodging, CombatScriptParams P)
    {
        if (dodging || now == seen) return false;
        if (seen == CombatFightCategory.ManyRanged) return OneOnOne(now);
        if (now == CombatFightCategory.ManyRanged) return OneOnOne(seen) && seenFor >= P.ManySettleSeconds - 1e-4f;
        return false;
    }

    // 3.5.1-4: a health leave (or a boss's) that cannot run — never the decision model: a body and a melee weapon fight on, a body
    // without one holds (dodge, no strike), no body tries the flight again every second (and dodges a melee wind-up meanwhile)
    public static CombatHandAnswer CannotFleeAnswer(CombatFightCategory c, bool hasMelee)
        => HasBody(c) ? (hasMelee ? CombatHandAnswer.FightOn : CombatHandAnswer.Hold) : CombatHandAnswer.FleeRetry;

    // 3.5.1-6: the health flight's rest (the same enemy again, my health not risen) — in every category something the script does:
    // ① ⑦a hold as before; an enemy slower than FleeSlowerShare × my walk is run away from again; a fast one is held with the body,
    // or the flight is tried again when there is none
    public static CombatHandAnswer FleeRestAnswer(CombatFightCategory c, bool slower)
    {
        if (c == CombatFightCategory.Melee1 || c == CombatFightCategory.Charge) return CombatHandAnswer.Hold;
        if (slower) return CombatHandAnswer.Flee;
        return HasBody(c) ? CombatHandAnswer.Hold : CombatHandAnswer.FleeRetry;
    }

    // the category's word on the lines (cat=①…)
    public static string Word(CombatFightCategory c)
    {
        switch (c)
        {
            case CombatFightCategory.Melee1: return "①melee";
            case CombatFightCategory.RangedOnly: return "②rangedOnly";
            case CombatFightCategory.NoWeapon: return "③noWeapon";
            case CombatFightCategory.MagicOnly: return "④magicOnly";
            case CombatFightCategory.Guard: return "⑤guard";
            case CombatFightCategory.Many: return "⑥many";
            case CombatFightCategory.ManyRanged: return "⑥r-manyRanged";
            case CombatFightCategory.Charge: return "⑦a-charge";
            case CombatFightCategory.Jump: return "⑦b-jump";
            case CombatFightCategory.OtherKind: return "⑦c-other";
            case CombatFightCategory.Ranged: return "⑦r-range";
            case CombatFightCategory.SlimeBoss: return "⑧a-slimeBoss";
            case CombatFightCategory.Boss: return "⑧b-boss";
            case CombatFightCategory.UnknownKind: return "⑨unknown";
            default: return "-";
        }
    }
}
