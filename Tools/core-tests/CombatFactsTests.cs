// CSF: 전투 스크립트 2a-1 — the damage reckoning (Core/AICombatFacts.cs), the decision points (Core/AICombatDecide.cs:
// the rules code decides first, the interim rule, the escape rows, which leave acts), the enemy that cannot be dodged,
// the yes/no record's JSON, the per-kind measure tally. design 4, 3.1, 3.2, 2.4, 2.3 / 9.3-5.
using System;
using System.Collections.Generic;
using System.Text.Json;

public static class CombatFactsTests
{
    static string StripComments(string source)
    {
        const string pattern = @"""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'|//[^\n]*|/\*[\s\S]*?\*/";
        return System.Text.RegularExpressions.Regex.Replace(source, pattern, m => m.Value[0] == '/' ? " " : m.Value);
    }

    static string MethodBody(string source, string signature)
    {
        int start = source.IndexOf("\n    " + signature, StringComparison.Ordinal);
        int end = start < 0 ? -1 : source.IndexOf("\n    }", start, StringComparison.Ordinal);
        return end < 0 ? "" : source.Substring(start, end - start);
    }

    static bool InOrder(string body, params string[] fragments)
    {
        int previous = -1;
        foreach (string fragment in fragments)
        {
            int index = body.IndexOf(fragment, previous + 1, StringComparison.Ordinal);
            if (index < 0) return false;
            previous = index;
        }
        return true;
    }

    static bool Strict(string json) { try { using (JsonDocument.Parse(json)) return true; } catch { return false; } }

    static void EngageRecords()
    {
        var rows = new List<string>();
        var engine = new AIYesNoEngine { Record = rows.Add };
        var st = new CombatScriptState(7);
        void Engage(int heldId)
        {
            st.HeldId = heldId;
            st.EngageNoteKey = AICombatDecide.RecordKey("engage", st.HeldId, st.FightN);
            engine.NoteCode("member", st.EngageNoteKey, "combat.engage", "{}", true, rows.Count);
        }
        void Finish(int heldId, string expectedKey, int codes)
        {
            st.HeldId = heldId;
            string key = AICombatDecide.EngageOutcomeKey(st.EngageNoteKey, st.HeldId, st.FightN);
            engine.Note("member", key, "{}", rows.Count);
            var code = JsonSerializer.Deserialize<JsonElement>(rows[codes - 1]);
            var note = JsonSerializer.Deserialize<JsonElement>(rows[codes]);
            long id = code.GetProperty("id").GetInt64();
            Program.Check(rows.Count == codes + 1 && code.GetProperty("ev").GetString() == "code" && note.GetProperty("ev").GetString() == "note"
                && id > 0 && note.GetProperty("id").GetInt64() == id
                && code.GetProperty("key").GetString() == expectedKey && note.GetProperty("key").GetString() == expectedKey,
                "record: a target change must keep the last engage id and key " + expectedKey);
            rows.Clear();
        }

        st.BeginFight(15, 0f);
        Engage(78777);
        Finish(78786, "engage:e78777:15", 1);
        st.BeginFight(28, 1f);
        Program.Check(st.EngageNoteKey == "" && AICombatDecide.EngageOutcomeKey(st.EngageNoteKey, 108829, st.FightN)
            == AICombatDecide.RecordKey("engage", 108829, 28), "record: a new fight clears the engage key and falls back to the current target");
        Engage(108829);
        Engage(62828);
        Finish(54337, "engage:e62828:28", 2);
    }

    static void OutcomeHealth()
    {
        void CheckHp(int start, int observed, bool downed, int end, int lost)
        {
            string json = AICombatFacts.OutcomeJson(true, false, -1f, start, observed, 1, downed, false, "", "", "");
            var result = JsonSerializer.Deserialize<JsonElement>(json);
            Program.Check(result.GetProperty("hpEnd").GetInt32() == end && result.GetProperty("hpLost").GetInt32() == lost
                && result.GetProperty("downed").GetBoolean() == downed && result.GetProperty("leaveRule").GetString() == "",
                $"record: hpStart={start}, observed={observed}, downed={downed} must yield hpEnd={end}, hpLost={lost}");
        }
        CheckHp(47, 86, true, 0, 47);
        CheckHp(1, 132, true, 0, 1);
        CheckHp(156, 156, true, 0, 156);
        CheckHp(-1, 100, true, 0, 0);
        CheckHp(47, 32, false, 32, 15);
        CheckHp(47, 86, false, 86, 0);
    }

    static void BossJoinsFight()
    {
        var st = new CombatScriptState(7);
        var p = new CombatScriptParams();
        var input = new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Candidate = true, LightThreat = true };
        var ob = new CombatObserved { FightOn = true, FightN = 1, Safety = CombatSafety.Ok, Threats = 1, Mine = 1, Category = CombatFightCategory.Melee1 };
        AICombatScript.Hook(input, st, p, taking => ob, () => true, () => false);
        st.EngageNoted = true;
        st.EngageRule = "interim:fight";
        st.RetreatRule = "one-hit-down:leave";
        input.Now = 1f;
        input.SkillMine = input.Event = input.TargetFlip = true;
        ob.Safety = CombatSafety.ManyThreats;
        ob.Category = CombatFightCategory.Many;
        ob.Threats = ob.Mine = 2;
        ob.LeaveNow = ob.LeaveBoss = true;
        ob.LeaveAnswer = CombatHandAnswer.Flee;
        bool takingAgain = true;
        AICombatScript.Hook(input, st, p, taking => { takingAgain = taking; return ob; }, () => true, () => false);
        Program.Check(!takingAgain && st.BossFlee && st.LeaveRule == "boss:leave" && st.EngageRule == "interim:fight",
            "record: a boss joining an active fight must preserve the original engage decision");
        string json = AICombatFacts.OutcomeJson(true, false, -1f, 47, 32, 1, false, false, "", st.EngageRule, st.RetreatRule, st.LeaveRule);
        var result = JsonSerializer.Deserialize<JsonElement>(json);
        Program.Check(result.GetProperty("engageRule").GetString() == "interim:fight"
            && result.GetProperty("retreatRule").GetString() == "one-hit-down:leave" && result.GetProperty("leaveRule").GetString() == "boss:leave",
            "record: the outcome must distinguish engage, retreat and leave rules");
    }

    public static void Run()
    {
        var P = new CombatScriptParams();
        var PI = new CombatScriptParams { InterimReleaseOn = true };
        var P0 = new CombatScriptParams { InterimReleaseOn = false };   // the held-back behaviour of 1b-2 .. 2b (still a switch)
        Program.Check(P.InterimReleaseOn && CombatScriptParams.Default.InterimReleaseOn, "InterimReleaseOn: on by default (사용자 결정 2026-11-15 \"켬\": a leave for a health reason acts)");

        // ---- the armour value and a hit through it (R02, R06, R07)
        Program.Check(AICombatFacts.ArmorValue(new CombatMyEffects { Armor = 34 }) == 34 && AICombatFacts.ArmorValue(new CombatMyEffects { Armor = 34, ArmorPct = 100 }) == 37
            && AICombatFacts.ArmorValue(new CombatMyEffects { Armor = 34, ArmorByMove = 500, MoveSpeed = 200 }) == 37 && AICombatFacts.ArmorValue(new CombatMyEffects { Armor = 34, ArmorByMove = 500, MoveSpeed = -300 }) == 34,
            "armour value (R02): Armor, + the part that follows my speed (only for a positive speed), × (1 + ArmorPercentage / 1000)");
        Program.Check(AICombatFacts.AfterArmor(102, 34, 0, 0, false) == 76 && AICombatFacts.AfterArmor(102, 0, 0, 0, false) == 102 && AICombatFacts.AfterArmor(20, 100, 0, 0, false) == 5,
            "after armour (R06): trunc(d − min(d, y) × 0.75) — the armour takes at most three quarters of the hit");
        AICombatFacts.Spread(76, out int mn, out int mx);
        Program.Check(mn == 69 && mx == 83, "spread (R07 ③): ±trunc(10 %) — the Caveling's 102 through armour 34 is 69~83, the range the 1b-2 run saw (69~83: design 4's first cross-check, armour of the iron set assumed ~34)");
        Program.Check(AICombatFacts.AfterArmor(102, 34, 500, 0, false) == 114 && AICombatFacts.AfterArmor(102, 34, 2000, 0, false) == 144 && AICombatFacts.AfterArmor(102, 34, 0, 50, true) == 38 && AICombatFacts.AfterArmor(102, 34, 0, 50, false) == 76,
            "after armour (R07 ① ②): damage taken % (1000 = +100 %, capped at 900), less from a boss only when the attacker is one");

        var me = new CombatMyEffects { Armor = 34, Read = true };
        var t = AICombatFacts.Taken(new CombatTakenIn { Field = 102, Data = 90, Me = me, MyMaxHp = 170 }, P);
        Program.Check(t.Base == 102 && t.BaseSrc == "field" && t.Centre == 76 && t.Max == 83 && t.OneHit == 83 && t.Src == "calc" && t.Ratio < 0f, "taken: the field first; the one hit the rules count is the spread's high end");
        t = AICombatFacts.Taken(new CombatTakenIn { Field = -1, Data = 102, Me = me, MyMaxHp = 170 }, P);
        Program.Check(t.BaseSrc == "data:melee" && t.OneHit == 83, "taken: no field — the game facts' value (P1a: its source word data:<kind>)");
        t = AICombatFacts.Taken(new CombatTakenIn { Field = -1, Data = -1, Me = me, MyMaxHp = 171 }, P);
        Program.Check(t.BaseSrc == "estimate:mygear1" && t.Base == 20 && t.OneHit == 6 && !t.Src.StartsWith("unknown"), $"taken (P1a 3.5.1-2 ⑥): no damage known — the level estimate with my weapon's level (none read: 1 → 20), not half my max health ({t.BaseSrc} {t.Base} → {t.OneHit})");
        t = AICombatFacts.Taken(new CombatTakenIn { Field = 102, Me = me, MyMaxHp = 170, SeenMax = 82 }, P);
        Program.Check(t.Src == "calc" && t.OneHit == 83 && Math.Abs(t.Ratio - 82f / 76f) < 1e-3f, "taken: a seen hit within 0.7~1.4 of the centre — the reckoning stands");
        t = AICombatFacts.Taken(new CombatTakenIn { Field = 102, Me = me, MyMaxHp = 170, SeenMax = 40 }, P);
        var t2 = AICombatFacts.Taken(new CombatTakenIn { Field = 102, Me = me, MyMaxHp = 170, SeenMax = 120 }, P);
        Program.Check(t.Src == "seen" && t.OneHit == 44 && t2.Src == "seen" && t2.OneHit == 132 && AICombatFacts.SeenHigh(69) == 75, "taken: a seen hit outside 0.7~1.4 of the centre — the seen hit counts, at the high end of the spread around it (검수 S3: 40 → 44, 120 → 132)");
        t = AICombatFacts.Taken(new CombatTakenIn { Field = 102, Me = new CombatMyEffects { Armor = 34, Read = false }, MyMaxHp = 170 }, P);
        Program.Check(t.ArmorValue == 0 && t.OneHit == 112, "taken: my effects could not be read — armour 0 (the hit is reckoned larger, the safe side)");

        // ---- a swing of mine (R04 without crit, R11)
        Program.Check(AICombatFacts.Dealt(100, 30, 50, 0) == 50 && AICombatFacts.Dealt(100, 30, 0, 0) == 70 && AICombatFacts.Dealt(10, 30, 0, 5) == 5 && AICombatFacts.Dealt(10, 30, 0, 0) == 0,
            "dealt (R11): max(min per hit, min(damage − reduction, max per hit))");
        var mine = new CombatMyEffects { Read = true, AllDamage = 176, MeleeDamage = 50 };
        var d = AICombatFacts.PerSwing(new CombatDealtIn { WeaponBase = 132, Me = mine });
        Program.Check(d.Src == "calc" && d.PerSwing == 162 && d.PerSwingLow == 146 && !d.NoDamage, "per swing: the weapon's base × (1 + my damage % / 1000) — the iron sword's 132 with the iron set and well fed is 162 (seen 148~174)");
        Program.Check(AICombatFacts.PerSwing(new CombatDealtIn { SeenSum = 330, SeenN = 2, HasStats = true, StatsPerHit = 99f, WeaponBase = 132 }).PerSwing == 165 && AICombatFacts.PerSwing(new CombatDealtIn { SeenSum = 174, SeenN = 1, HasStats = true, StatsPerHit = 99f, WeaponBase = 132 }).Src == "stats"
            && AICombatFacts.PerSwing(new CombatDealtIn { SeenSum = 174, SeenN = 1, WeaponBase = 132 }).Src == "calc",
            "per swing: seen in this fight (2 or more) → seen with this weapon before → the reckoning");
        d = AICombatFacts.PerSwing(new CombatDealtIn { WeaponBase = 10, HasReduction = true, Reduction = 20 });
        var d0 = AICombatFacts.PerSwing(new CombatDealtIn { WeaponBase = 0 });
        Program.Check(d.NoDamage && d.PerSwing == 0 && !d0.NoDamage && d0.Src == "unknown", "per swing: a reduction above my damage with no minimum — no damage; an unknown weapon is unknown, not 'no damage'");
        Program.Check(AICombatFacts.HitsToKill(510, 162) == 4 && AICombatFacts.HitsToKill(510, 0) == int.MaxValue && AICombatFacts.HitsToKill(162, 162) == 1
            && AICombatFacts.HitsICanTake(163, 83) == 2 && AICombatFacts.HitsICanTake(81, 83) == 1 && AICombatFacts.HitsICanTake(83, 83) == 1 && AICombatFacts.HitsICanTake(50, 0) == int.MaxValue,
            "counts: ceil(its health / a swing), ceil(my health / one hit) — 1 means one hit can down me");
        Program.Check(AICombatFacts.SumHitsToKill(new[] { 2, 3 }) == 5 && AICombatFacts.SumHitsToKill(new[] { 2, int.MaxValue }) == int.MaxValue && AICombatFacts.HitsICanTakeAll(170, new[] { 83, 83 }) == 2,
            "several enemies (design 4, for later): Σ hitsToKill, ceil(my health / Σ one hits)");

        // 재확인 R1: the stats mean is observed health losses (already after a reduction) — no reduction again, never "no damage";
        // "no damage" only from the reckoning. S4: the counts use the low end
        var ds = AICombatFacts.PerSwing(new CombatDealtIn { HasStats = true, StatsPerHit = 42f, HasReduction = true, Reduction = 120 });
        var dc0 = AICombatFacts.PerSwing(new CombatDealtIn { WeaponBase = 132, HasReduction = true, Reduction = 200 });
        var dseen = AICombatFacts.PerSwing(new CombatDealtIn { SeenSum = 340, SeenN = 2, HasReduction = true, Reduction = 120 });
        var eng = AICombatDecide.Engage(new CombatEngageFacts { HasWeapon = true, NoDamage = ds.NoDamage, HitsToKill = AICombatFacts.HitsToKill(510, ds.PerSwingLow), HitsICanTake = 3, Avoid = CombatAvoid.Avoidable, HpRatio = 1f }, P);
        Program.Check(ds.Src == "stats" && ds.PerSwing == 42 && !ds.NoDamage && eng.Rule != "no-damage" && eng.Fight && dc0.Src == "calc" && dc0.NoDamage && dc0.PerSwing == 0 && dseen.PerSwing == 170 && dseen.PerSwingLow == 153,
            "per swing (재확인 R1): reduction 120 and the iron sword's seen mean 42 — 42 stands (not 42 − 120), no 'no-damage', the enemy is taken; the reckoning 132 − 200 is 'no damage'; a swing seen on this target is used as is (170, low 153)");
        Program.Check(AICombatFacts.HitsToKill(160, 162) == 1 && AICombatFacts.HitsToKill(160, AICombatFacts.PerSwing(new CombatDealtIn { WeaponBase = 132, Me = mine }).PerSwingLow) == 2,
            "counts (검수 S4): a 160-health target is one swing at the centre 162 but two at the low end 146 — 'one swing kills' is not claimed on the centre");

        // ---- the enemy that cannot be dodged (design 2.4)
        var cav = AICombatFacts.Avoidable(1.5f, 2.88f, 0.35f, 1f, 0.4f, P, out string why);
        Program.Check(cav == CombatAvoid.Avoidable && why.Contains("0.55"), "avoidable: the Caveling (start range 1.5, zone 2.88, wind-up 0.35 + 0.2, cooldown ≥ 1) — out in 0.30 s of 0.55: avoidable");
        var fast = AICombatFacts.Avoidable(1.0f, 4.0f, 0.1f, 0.2f, 0.4f, P, out _);
        var longCycle = AICombatFacts.Avoidable(1.0f, 4.0f, 0.1f, 2.0f, 0.4f, P, out _);
        Program.Check(fast == CombatAvoid.Unavoidable && longCycle == CombatAvoid.Avoidable, "avoidable: no time to get out of the zone AND no strike-and-out between its attacks — cannot be dodged; a long cooldown leaves strike-and-out — avoidable (both halves of design 2.4)");
        Program.Check(AICombatFacts.Avoidable(1.5f, 2.88f, -1f, 1f, 0.4f, P, out _) == CombatAvoid.Unknown && AICombatFacts.Avoidable(-1f, 2.88f, 0.35f, 1f, 0.4f, P, out _) == CombatAvoid.Unknown,
            "avoidable: a wind-up or a start range not read — unknown");

        // ---- the engage decision point: the rules in their order, then the interim rule
        CombatEngageFacts E(int htk, int hict, CombatAvoid av = CombatAvoid.Avoidable) => new CombatEngageFacts { HasWeapon = true, HitsToKill = htk, HitsICanTake = hict, Avoid = av, HpRatio = 1f };
        var c = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = false, HitsToKill = 1, HitsICanTake = 9 }, P);
        Program.Check(c.Decided && !c.Fight && !c.Health && c.Rule == "no-weapon" && AICombatDecide.Acts(c, P) && AICombatDecide.Acts(c, P0), "engage: no weapon — leave (not a health reason: acts with InterimReleaseOn off too)");
        var eb = E(1, 9); eb.Boss = true; var en = E(4, 9); en.NoDamage = true;
        Program.Check(AICombatDecide.EngageRule(eb, P).Rule == "boss" && AICombatDecide.EngageRule(en, P).Rule == "no-damage" && !AICombatDecide.EngageRule(en, P).Fight, "engage: a boss — leave; no damage goes in — leave");
        c = AICombatDecide.EngageRule(E(1, 1), P);
        Program.Check(c.Decided && c.Fight && c.Rule == "one-swing", "engage: one swing kills — fight, even if one hit can down me (decided)");
        c = AICombatDecide.EngageRule(E(3, 1), P);
        Program.Check(c.Decided && !c.Fight && c.Health && c.Rule == "one-hit-down" && AICombatDecide.Acts(c, P) && !AICombatDecide.Acts(c, P0), "engage: one hit can down me and three swings — leave, a health reason: acts by default (2026-11-15 \"켬\"); held back only with InterimReleaseOn off (1b-2's decision)");
        Program.Check(AICombatDecide.EngageRule(E(int.MaxValue, 1), P).Rule == "one-hit-down", "engage: swings unknown and one hit can down me — leave (as the 1b rule)");
        c = AICombatDecide.EngageRule(E(2, 2), P);
        Program.Check(c.Decided && c.Fight && c.Rule == "two-swings" && !AICombatDecide.EngageRule(E(2, 2, CombatAvoid.Unavoidable), P).Decided, "engage: two swings left and two hits to take — fight; not against one that cannot be dodged (design 2.4: only 'one swing' / 'cannot flee')");
        var ecf = E(4, 2, CombatAvoid.Unavoidable); ecf.CannotFlee = true;
        Program.Check(AICombatDecide.EngageRule(ecf, P).Rule == "cannot-flee" && AICombatDecide.EngageRule(ecf, P).Fight, "engage: cannot flee — fight (2a-2 makes the fact)");
        var g1 = E(10, 3); g1.OnlyOthers = true; g1.HpRatio = 0.5f; var g2 = E(2, 2); g2.OnlyOthers = true; var g3 = E(4, 3); g3.OnlyOthers = true; g3.RecoveryWait = true; g3.MaxHpHitsICanTake = 4; g3.HpRatio = 0.95f;
        Program.Check(AICombatDecide.EngageRule(g1, P).Rule == "guard-help" && AICombatDecide.EngageRule(g2, P).Rule == "guard-avoid" && AICombatDecide.EngageRule(g3, P).Rule == "guard-avoid" && !AICombatDecide.EngageRule(g3, P).Health,
            "engage: only after the host or a mate — hits-to-down single axis (3+ helps regardless of swings/hp%; 2 avoids; recovery-wait requires RecoveryAllows)");
        Program.Check(!AICombatDecide.EngageRule(E(4, 2), P).Decided, "engage: four swings, two hits to take — no rule (the question's place)");
        c = AICombatDecide.Engage(E(4, 2), P); var cu = AICombatDecide.Engage(E(4, 2, CombatAvoid.Unknown), P); var cx = AICombatDecide.Engage(E(4, 2, CombatAvoid.Unavoidable), P);
        Program.Check(c.Fight && c.Rule == "interim" && cu.Fight && cu.Rule == "interim" && !cx.Fight && cx.Rule == "unavoidable" && cx.Health && AICombatDecide.Acts(cx, P) && !AICombatDecide.Acts(cx, P0),
            "engage (no rule): the interim rule — fight what can be dodged (and what cannot be reckoned, as 1b); leave what cannot be dodged (health: acts by default, held back only with InterimReleaseOn off)");
        Program.Check(!AICombatDecide.Acts(c, P) && !AICombatDecide.Acts(CombatCall.None, PI), "acts: a fight call or no call changes nothing");

        // ---- the escape decision point
        CombatEscapeFacts X(int threats, int htk, int hict) => new CombatEscapeFacts { Threats = threats, TargetHitsToKill = htk, WorstHitsICanTake = hict, SumHitsToKill = htk };
        Program.Check(AICombatDecide.Escape(X(0, 4, 1), P).Rule == "no-threat" && AICombatDecide.Escape(X(0, 4, 1), P).Fight && AICombatDecide.Escape(X(1, 1, 1), P).Rule == "one-swing-left",
            "escape: no threat — stay; the target has one swing left — stay");
        c = AICombatDecide.Escape(X(1, 3, 1), P);
        Program.Check(c.Decided && !c.Fight && c.Health && c.Rule == "one-hit-down" && AICombatDecide.Acts(c, P) && !AICombatDecide.Acts(c, P0) && !AICombatDecide.Escape(X(1, 2, 1), P).Decided,
            "escape: one hit can down me and three swings — leave (health: acts by default, held back only with InterimReleaseOn off); two swings — no rule");
        var xb = X(1, 4, 3); xb.WeaponBroken = true; var xo = xb; xo.OtherWeapon = true;
        Program.Check(AICombatDecide.Escape(xb, P).Rule == "weapon-broken" && AICombatDecide.Acts(AICombatDecide.Escape(xb, P), P) && !AICombatDecide.Escape(xo, P).Decided && !AICombatDecide.Escape(X(1, 4, 3), P).Decided,
            "escape: the weapon broke and no other — leave (acts); another weapon — no rule (switching is stage 2b); else no rule (Q2's place: fight on)");

        // ---- the record (검수 S1, S5): engage = what was done; escape = what the rule said, written on a change or an acting leave
        Program.Check(AICombatDecide.EngageAnswer(false, false) && !AICombatDecide.EngageAnswer(true, false) && !AICombatDecide.EngageAnswer(false, true) && AICombatDecide.RecordKey("retreat", 31357, 3) == "retreat:e31357:3",
            "record: engage's answer is 'taken' (a held-back leave is taken); the key is <question>:e<enemy>:<fight>");
        {
            int said = -1; bool ans;
            // the held-back leave exists only with InterimReleaseOn off (P0) since 2026-11-15
            var stay = AICombatDecide.Escape(X(0, 4, 1), P0); var held = AICombatDecide.Escape(X(1, 4, 1), P0); var stay2 = AICombatDecide.Escape(X(1, 1, 1), P0);
            bool w1 = AICombatDecide.RetreatRecord(ref said, stay, AICombatDecide.Acts(stay, P0), out bool a1);
            bool w2 = AICombatDecide.RetreatRecord(ref said, held, AICombatDecide.Acts(held, P0), out bool a2);
            bool w3 = AICombatDecide.RetreatRecord(ref said, held, AICombatDecide.Acts(held, P0), out _);
            bool w4 = AICombatDecide.RetreatRecord(ref said, stay2, AICombatDecide.Acts(stay2, P0), out bool a4);
            bool w5 = AICombatDecide.RetreatRecord(ref said, CombatCall.None, false, out ans);
            Program.Check(w1 && !a1 && w2 && a2 && !w3 && w4 && !a4 && !w5 && !ans && said == 0,
                "record (검수 S1): stay (no) → a held-back leave is written as the rule's 'leave' (yes), not 'no' like a stay, so the common caller's 30 s guard on the same answer keeps it; the same again is not written; back to stay is; no rule writes nothing");
            int said2 = 1; var leaveActs = AICombatDecide.Escape(X(1, 4, 1), PI);
            Program.Check(AICombatDecide.RetreatRecord(ref said2, leaveActs, AICombatDecide.Acts(leaveActs, PI), out bool a6) && a6, "record: a leave that acts is written even after a held-back one (yes)");
            string hj = AICombatFacts.FactsJson(new CombatFightFacts { Foe = "Caveling" }, held, false, 3), aj = AICombatFacts.FactsJson(new CombatFightFacts { Foe = "Caveling" }, leaveActs, true, 3);
            Program.Check(Strict(hj) && hj.Contains("\"acted\":false") && hj.Contains("\"heldBack\":true") && aj.Contains("\"acted\":true") && aj.Contains("\"heldBack\":false"), "record facts: acted and heldBack carried (the data for deciding InterimReleaseOn)");
        }

        // ---- the hook's pass branch (C3): defensive fallback via CannotFleeAnswer, never releases to decider
        {
            var st = new CombatScriptState(5); int obs = 0;
            Func<bool, CombatObserved> observe = taking => { obs++; return new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, SafetyWhy = "", Category = CombatFightCategory.Boss, Pass = taking, PassWhy = "보스 (규칙 boss)" }; };
            CombatHookIn In(float now, bool ev) => new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Event = ev, Candidate = true, LightThreat = true, Now = now };
            var o = AICombatScript.Hook(In(1f, false), st, P, observe, () => true, () => false);
            Program.Check(obs == 1 && !o.ReleasedNow && o.Start && o.Handled && o.Answered && !st.Released && st.InCharge && st.PassAnswer == CombatHandAnswer.FleeRetry,
                "hook pass (C3): engage leave without flee falls back to CannotFleeAnswer (FleeRetry for Boss), never released");
            var st2 = new CombatScriptState(6);
            Func<bool, CombatObserved> noPass = taking => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, SafetyWhy = "", Category = CombatFightCategory.Melee1 };
            Func<bool, CombatObserved> passAlways = taking => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, SafetyWhy = "", Category = CombatFightCategory.Melee1, Pass = true, PassWhy = "x" };
            var t1 = AICombatScript.Hook(In(1f, false), st2, P, noPass, () => true, () => false);
            var t2h = AICombatScript.Hook(In(1.5f, true), st2, P, passAlways, () => true, () => false);
            Program.Check(t1.Start && t1.StartWhy == "takeover" && st2.InCharge && t2h.Observed && !t2h.ReleasedNow && !st2.Released && t2h.Handled,
                "hook pass: a Pass seen while the script already holds the fight (not taking) is ignored");
            var st3 = new CombatScriptState(7);
            Func<bool, CombatObserved> both = taking => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, SafetyWhy = "", Category = CombatFightCategory.Melee1, NoMelee = true, Pass = true, PassWhy = "x" };
            var o3 = AICombatScript.Hook(In(1f, false), st3, P, both, () => true, () => false);
            Program.Check(o3.Start && !st3.Released && st3.InCharge && st3.HoldNoStrike && st3.PassAnswer == CombatHandAnswer.Hold, "hook pass (C3): no melee weapon falls back to Hold (never released)");
        }

        // ---- 2026-11-15 (사용자 결정 "켬", InterimReleaseOn on): a leave for a health reason ACTS at both decision points
        {
            CombatHookIn HIn(float now) => new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Event = false, Candidate = true, LightThreat = true, Now = now };
            // engage: one-hit-down (a rule) and unavoidable (the interim rule) — acts; with a way to run the hook takes the fight
            // to run away (FleeOrder, a health flight), as AICombatRules.Engage hands it on (flee = WouldFlee, fleeHealth = Health)
            foreach (var ef in new[] { E(3, 1), E(4, 2, CombatAvoid.Unavoidable) })
            {
                var call = AICombatDecide.Engage(ef, P); bool acts = AICombatDecide.Acts(call, P), flee = AICombatFlee.WouldFlee(call, acts, false);
                var st = new CombatScriptState(8);
                Func<bool, CombatObserved> obs = taking => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, SafetyWhy = "", Pass = taking && acts, PassWhy = call.Why + " (규칙 " + call.Rule + ")", Flee = taking && flee, FleeHealth = call.Health };
                var o = AICombatScript.Hook(HIn(1f), st, P, obs, () => true, () => false);
                Program.Check(call.Health && acts && flee && o.Start && o.StartWhy == "takeover" && st.InCharge && st.FleeOrder && st.FleeHealth && !st.Released && st.FleeWhy.Contains(call.Rule),
                    $"InterimReleaseOn on, engage {call.Rule}: the health leave acts — taken to run away (FleeOrder, health flight), not held back");
                // with P0 the same call is held back: no pass, the hook takes the fight to fight it (1b-2 .. 2b)
                bool acts0 = AICombatDecide.Acts(call, P0);
                var st0 = new CombatScriptState(9);
                Func<bool, CombatObserved> obs0 = taking => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, SafetyWhy = "", Pass = taking && acts0, Flee = taking && AICombatFlee.WouldFlee(call, acts0, false), FleeHealth = call.Health };
                var o0 = AICombatScript.Hook(HIn(1f), st0, P0, obs0, () => true, () => false);
                Program.Check(!acts0 && o0.Start && st0.InCharge && !st0.FleeOrder && !st0.Released, $"InterimReleaseOn off, engage {call.Rule}: held back — taken and fought (the old behaviour)");
                // no way to run: the engage decides again with CannotFlee and the rules' cannot-flee row fights (design 3.1)
                var cf = ef; cf.CannotFlee = true; var again = AICombatDecide.Engage(cf, P);
                Program.Check(again.Decided && again.Fight && again.Rule == "cannot-flee" && !AICombatDecide.Acts(again, P) && !AICombatFlee.WouldFlee(again, false, true),
                    $"InterimReleaseOn on, engage {call.Rule} with no way to run: cannot-flee — the fight is taken and fought (a health leave has nothing to do then)");
            }
            // escape: one-hit-down during the fight — acts (the skill's Leave: a flight, or fights on when it cannot flee)
            var esc = AICombatDecide.Escape(X(1, 3, 1), P); var escNo = X(1, 3, 1); escNo.CannotFlee = true; var escCf = AICombatDecide.Escape(escNo, P);
            Program.Check(esc.Rule == "one-hit-down" && esc.Health && AICombatDecide.Acts(esc, P) && AICombatFlee.WouldFlee(esc, true, false) && !AICombatDecide.Acts(esc, P0),
                "InterimReleaseOn on, escape one-hit-down: the health leave acts (the body runs away) — held back only with the switch off");
            Program.Check(escCf.Rule == "cannot-flee" && escCf.Fight && !AICombatDecide.Acts(escCf, P), "InterimReleaseOn on, escape one-hit-down with no way to run: cannot-flee — fight on");
            {
                int said = -1;
                Program.Check(AICombatDecide.RetreatRecord(ref said, esc, true, out bool ans) && ans && AICombatFacts.FactsJson(new CombatFightFacts { Foe = "MushroomBrute" }, esc, true, 2).Contains("\"heldBack\":false"),
                    "InterimReleaseOn on, escape: the acting leave is written (yes, acted, not held back)");
            }
            // the Unity wiring the two points go through (read as text): the escape's acting call goes to Leave with its health
            // flag; Leave runs away when it can, fights on for a health leave that cannot flee, else lets go; the engage hands
            // flee / fleeHealth to the hook
            string sk = Src("AICombatScriptSkill.cs"), ru = Src("AICombatRules.cs");
            Program.Check(sk.Contains("if (AICombatDecide.Acts(call, P)) return Leave(server, player, sense, target, \"이탈 규칙 — \" + call.Why + \" (규칙 \" + call.Rule + \")\", now, call.Health, false, call.Unwinnable, call.UnwinnableFoe);")
                && sk.Contains("_st.FleeOrder = true; _st.FleeHealth = health; _st.FleeWhy = why ?? \"\";")
                && sk.Contains("if ((health || _st.LeaveTaken || _st.BossFlee || _st.Category == CombatFightCategory.Jump || !_st.HasArm) && _st.CannotFlee(now)) return CannotFleeAnswer(why, now);")   // P1a (3.5.1-4): the answer table (with a melee weapon: fights on, as before)
                && ru.Contains("flee = acts && !ef.CannotFlee && !call.NoFlee; fleeHealth = call.Health;"),
                "InterimReleaseOn on, wiring: escape → Leave(…, call.Health) → a health flight (or fights on when it cannot flee); engage → the hook's flee / fleeHealth");
        }

        // ---- 검수 review-defon-hpleave (2026-11-15)
        {
            // 중1: the unavoidable leave's reach is one number; int.MaxValue (default) = today's behaviour, also at full health
            // and with hitsICanTake unknown; 1 = only when one hit can down me (else the interim fight)
            var PU = new CombatScriptParams { UnavoidableLeaveMaxHitsICanTake = 1 };
            var full = E(4, 2, CombatAvoid.Unavoidable); var unknown = E(4, int.MaxValue, CombatAvoid.Unavoidable); var weak = E(2, 1, CombatAvoid.Unavoidable);
            var strong = E(4, 4, CombatAvoid.Unavoidable); var three = E(4, 3, CombatAvoid.Unavoidable);
            Program.Check(P.UnavoidableLeaveMaxHitsICanTake == 3 && AICombatDecide.Engage(strong, P).Fight && AICombatDecide.Engage(strong, P).Rule == "interim" && AICombatDecide.Engage(unknown, P).Fight
                && AICombatDecide.Engage(three, P).Rule == "unavoidable" && !AICombatDecide.Engage(three, P).Fight && AICombatDecide.Engage(three, P).Health && AICombatDecide.Engage(full, P).Rule == "unavoidable",
                "중1 default 3 (사용자 결정 '나'): an unavoidable enemy is fought while 4+ hits can be taken (or unknown), left (health) at 3 or fewer");
            Program.Check(AICombatDecide.Engage(full, PU).Fight && AICombatDecide.Engage(full, PU).Rule == "interim" && AICombatDecide.Engage(unknown, PU).Fight
                && AICombatDecide.InterimRule(weak, PU).Rule == "unavoidable" && AICombatDecide.InterimRule(weak, PU).Health,
                "중1 UnavoidableLeaveMaxHitsICanTake = 1: two hits to take (or unknown) → the interim fight; one hit can down me → the unavoidable leave (health)");
            // Re-entry after health escape is governed by RecoveryWait (4-hit or strong-foe 95% HP computed from HP and one-hit damage).
            int maxHp = 100, normalOne = 33, strongOne = 35;
            var rwBlock = new CombatEngageFacts
            {
                HasWeapon = true, HitsToKill = 4,
                HitsICanTake = AICombatFacts.HitsICanTake(95, normalOne),
                MaxHpHitsICanTake = AICombatFacts.HitsICanTake(maxHp, normalOne),
                HpRatio = 95f / maxHp, RecoveryWait = true
            };
            var rwStay = new CombatEngageFacts
            {
                HasWeapon = true, HitsToKill = 4,
                HitsICanTake = AICombatFacts.HitsICanTake(100, normalOne),
                MaxHpHitsICanTake = AICombatFacts.HitsICanTake(maxHp, normalOne),
                HpRatio = 100f / maxHp, RecoveryWait = true
            };
            var rwStrong = new CombatEngageFacts
            {
                HasWeapon = true, HitsToKill = 4,
                HitsICanTake = AICombatFacts.HitsICanTake(95, strongOne),
                MaxHpHitsICanTake = AICombatFacts.HitsICanTake(maxHp, strongOne),
                HpRatio = 95f / maxHp, RecoveryWait = true
            };
            var rwStrongLow = new CombatEngageFacts
            {
                HasWeapon = true, HitsToKill = 4,
                HitsICanTake = AICombatFacts.HitsICanTake(94, strongOne),
                MaxHpHitsICanTake = AICombatFacts.HitsICanTake(maxHp, strongOne),
                HpRatio = 94f / maxHp, RecoveryWait = true
            };
            Program.Check(!AICombatDecide.EngageRule(rwStay, P).Decided && !AICombatDecide.EngageRule(rwStrong, P).Decided
                && AICombatDecide.EngageRule(rwBlock, P).Rule == "recovery-wait-flee" && AICombatDecide.EngageRule(rwBlock, P).Health
                && AICombatDecide.EngageRule(rwStrongLow, P).Rule == "recovery-wait-flee",
                "RecoveryWait re-entry: computed from HP/oneHit — allows 4+ hits or strong-foe >=95% HP, blocks normal foe at 3 hits and strong foe under 95%");
            // C3: hook with Pass && !Flee takes via fallback CannotFleeAnswer (never releases)
            var st = new CombatScriptState(12);
            CombatHookIn RIn(float now) => new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Candidate = true, LightThreat = true, Now = now };
            Func<bool, CombatObserved> rest = taking => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, SafetyWhy = "", Category = CombatFightCategory.Melee1, Pass = taking, Flee = false, FleeHealth = true, PassWhy = "회복 대기 중 — 도주 불가" };
            var ro = AICombatScript.Hook(RIn(1f), st, P, rest, () => true, () => false);
            Program.Check(!ro.ReleasedNow && ro.Start && ro.Answered && !st.FleeOrder && !st.Released && st.InCharge && st.PassAnswer == CombatHandAnswer.FightOn,
                "C3 hook: Pass without Flee takes via fallback CannotFleeAnswer (FightOn), never released");
            string bh = Src("AIBrain.CombatScript.cs"), kit = Src("AICombatScriptSkill.Kit.cs"), fl = Src("AICombatScriptSkill.Flee.cs"), sk2 = Src("AICombatScriptSkill.cs"), ru2 = Src("AICombatRules.cs");
            int engAt = bh.IndexOf("pass = AICombatRules.Engage(server, player, now, run.St, run.Held, noMelee, out passWhy, out flee, out fleeHealth, out fleeUnwinnable, out fleeFoeName);", StringComparison.Ordinal);
            Program.Check(engAt > 0 && bh.Contains("SetCombatRecoveryWait(true, \"engage-health-flee\")") && sk2.Contains("AIBrain.SetCombatRecoveryWait(true, \"health-flee-start\")")
                && ru2.Contains("RecoveryWait = AIBrain.CombatScriptRecoveryWait") && !ru2.Contains("SetCombatRecoveryWait(") && !bh.Contains("CombatScriptFleeRestNow"),
                "RecoveryWait wiring: Engage reads CombatScriptRecoveryWait; health flee sets RecoveryWait only when flight starts (not inside Escape)");
            // 중2: an eat under way is dropped by a leave and by the way back to the fight after a flight that could not be made
            int leaveAt = sk2.IndexOf("private BodyInput Leave(", StringComparison.Ordinal), dropAt = sk2.IndexOf("DropEat(\"leave\", now);", StringComparison.Ordinal), fleeOrderAt = sk2.IndexOf("_st.FleeOrder = true; _st.FleeHealth = health;", StringComparison.Ordinal);
            int fcAt = fl.IndexOf("private BodyInput FleeCannot(", StringComparison.Ordinal), fcDrop = fl.IndexOf("DropEat(\"cannotflee\", now);", StringComparison.Ordinal), fcFight = fl.IndexOf("return Fight(server, player, now);", fcAt, StringComparison.Ordinal);
            Program.Check(leaveAt > 0 && dropAt > leaveAt && dropAt < fleeOrderAt && fcAt > 0 && fcDrop > fcAt && fcDrop < fcFight
                && kit.Contains("if (_ceStage != 1) return;") && kit.Contains("_ceStage = 0; _ceRuleSaid = \"\"; _ceRuleAt = now - 99f;"),
                "중2 wiring: Leave drops an eat under way before anything else (a leave wins over an eat); FleeCannot drops it before fighting again; only stage 1 is dropped and the next eat goes through EatRule and its gap at once");
            int escAt = sk2.IndexOf("var call = AICombatRules.Escape(server, player, target, sense, _st, now);", StringComparison.Ordinal), eatAt = sk2.IndexOf("var eat = EatStep(server, player, sense, target, now);", StringComparison.Ordinal);
            Program.Check(escAt > 0 && eatAt > escAt, "중2 order: the escape rows run before the eat on one frame (the leave wins; with no way to run the cannot-flee row fights on and the eat has its turn)");
        }

        // ---- the 1b-2 run, round on03 (evidence-1b2/seg-on03.log): hp 163 at the take, hit for 82 → 81, the Caveling at 510
        var take = new CombatEngageFacts { HasWeapon = true, HitsToKill = AICombatFacts.HitsToKill(510, 146), HitsICanTake = AICombatFacts.HitsICanTake(163, 83), Avoid = cav, HpRatio = 163f / 172f };
        var atTake = AICombatDecide.Engage(take, P);
        var afterHit = AICombatDecide.Escape(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 4, WorstHitsICanTake = AICombatFacts.HitsICanTake(81, 83), SumHitsToKill = 4 }, P);
        var afterSwing = AICombatDecide.Escape(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = AICombatFacts.HitsToKill(171, 153), WorstHitsICanTake = 1, SumHitsToKill = AICombatFacts.HitsToKill(171, 153) }, P);
        Program.Check(atTake.Fight && atTake.Rule == "interim" && afterHit.Rule == "one-hit-down" && AICombatDecide.Acts(afterHit, P) && !AICombatDecide.Acts(afterHit, P0) && !afterSwing.Decided,
            "1b-2 on03 replayed: taken (163 takes two hits of 83); after the hit (81 left, four swings) the rule says leave and it acts now (InterimReleaseOn on since 2026-11-15; off held it back in 1b-2); after two swings landed (171 left, seen 174 + 165 → 170 a swing: two swings) no rule");

        // ---- the record's JSON (AIYesNo.NoteCode / Note): strict JSON, quotes escaped
        EngageRecords();
        OutcomeHealth();
        BossJoinsFight();
        var ff = new CombatFightFacts { Ok = true, Foe = "Cave\"ling\\x", FoeHp = 510, MyHp = 163, MyMaxHp = 172, HitsToKill = int.MaxValue, HitsICanTake = 2, Taken = new CombatHitTaken { OneHit = 83, Src = "calc", BaseSrc = "field", Ratio = -1f }, Dealt = new CombatDealt { Src = "unknown" }, Avoid = CombatAvoid.Avoidable, HasWeapon = true };
        string fj = AICombatFacts.FactsJson(ff, afterHit, false, 7);
        string oj = AICombatFacts.OutcomeJson(true, true, 1.52f, 163, 81, 1, false, false, "a \"quoted\"\nline", "interim:fight", "one-hit-down:leave-held");
        Program.Check(Strict(fj) && fj.Contains("\"hitsToKill\":null") && fj.Contains("\"seenRatio\":null") && fj.Contains("\"ruleAnswer\":\"leave\"") && fj.Contains("\"acted\":false") && fj.Contains("\"fight\":7"),
            "record facts: strict JSON (unknown counts are null), the rule, its answer and whether it acted");
        Program.Check(Strict(oj) && oj.Contains("\"hpLost\":82") && oj.Contains("\"secondsToKill\":1.52") && Strict(AICombatFacts.OutcomeJson(false, false, -1f, 0, 0, 0, false, false, null, "", "")),
            "record outcome: strict JSON (a quote and a line break in the release reason are escaped), the health lost");
        Program.Check(AICombatFacts.Text(ff).Contains("hitsToKill=?") && AICombatFacts.Text(ff).Contains("oneHit=83(calc"), "facts text for the lines: unknown is '?'");

        // ---- the wiring (Unity sources): where the decision points are called, the measure mode, the one leave place
        string Src(string name) => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
        string hook = Src("AIBrain.CombatScript.cs"), skill = Src("AICombatScriptSkill.cs"), rules = Src("AICombatRules.cs");
        Program.Check(hook.Contains("if (taking && safety == CombatSafety.Ok && !retakeWaits) { try { pass = AICombatRules.Engage(server, player, now, run.St, run.Held, noMelee, out passWhy, out flee, out fleeHealth, out fleeUnwinnable, out fleeFoeName); }") && hook.Contains("Pass = pass, PassWhy = passWhy, Flee = flee, FleeHealth = fleeHealth, FleeUnwinnable = fleeUnwinnable, FleeFoeName = fleeFoeName"),
            "wiring: the engage decision runs at the heavy observation only when the fight would be taken (taking, the safety valve passed) — the watch never observes, so it never asks");
        string ruleCode = StripComments(rules), brainCode = StripComments(hook);
        string engageBody = MethodBody(ruleCode, "public static bool Engage(");
        Program.Check(InOrder(engageBody, "if (AICombatSwitch.Measure) return false;", "st.EngageRule = Word(call, acts);",
            "st.EngageNoteKey = Key(\"engage\", st);", "st.LeaveRule = AICombatDecide.LeaveRuleAfter(st.LeaveRule, call, acts);",
            "AIYesNo.NoteCode(AIAgent.Cur, st.EngageNoteKey, \"combat.engage\""),
            "wiring: Engage skips measure mode and sets the rule, key and leave before recording");
        Program.Check(MethodBody(ruleCode, "public static CombatCall Escape(").IndexOf(
            "AIYesNo.NoteCode(AIAgent.Cur, Key(\"retreat\", st), \"combat.retreat\"", StringComparison.Ordinal) >= 0,
            "wiring: Escape records the retreat decision");
        Program.Check(InOrder(MethodBody(ruleCode, "public static void NoteOutcome("),
            "AICombatDecide.EngageOutcomeKey(st.EngageNoteKey, st.HeldId, st.FightN)", "st.EngageNoteKey = \"\";",
            "AIYesNo.Note(AIAgent.Cur, key,", "st.EngageRule, st.RetreatRule, st.LeaveRule"),
            "wiring: NoteOutcome consumes the engage key and records all three rules");
        Program.Check(InOrder(MethodBody(brainCode, "private static void CombatScriptRound("),
            "int roundHp = downed ? 0 : sense.Hp;", "hp={roundHp} downed=", "AICombatRules.NoteOutcome(st, taken,", "roundHp, m.HitsCounted, downed);"),
            "wiring: the round log and outcome use the same health, zero on down");

        string leaveBody = MethodBody(brainCode, "private static CombatObserved CombatScriptLeave(");
        int takingBlock = leaveBody.IndexOf("if (taking)\n        {", StringComparison.Ordinal);
        int takingEnd = takingBlock < 0 ? -1 : leaveBody.IndexOf("\n        }", takingBlock, StringComparison.Ordinal);
        Program.Check(takingEnd > takingBlock && leaveBody.IndexOf("st.LeaveRule =", StringComparison.Ordinal) > takingBlock
            && InOrder(leaveBody.Substring(takingBlock, takingEnd - takingBlock), "st.LeaveRule = leaveRule;",
                "if (!st.EngageNoted) st.EngageRule = leaveRule;", "if (st.HpAtFight < 0) st.HpAtFight = sense.Hp;"),
            "wiring: only a take writes the leave rule here and preserves an existing engage and health");
        Program.Check(InOrder(MethodBody(brainCode, "private static void CombatScriptManyEngage("),
            "pass = true; fleeHealth = true; flee = true;", "run.St.LeaveRule = recLeave ? \"recovery-wait-flee:leave\" : \"one-hit-down:leave\";"),
            "wiring: a many-foe flight records its health reason");
        Program.Check(InOrder(MethodBody(StripComments(skill), "private bool GuardOnlyStep("),
            "_st.BossFlee = true;", "_st.LeaveRule = \"boss:leave\";", "Leave("),
            "wiring: a boss joining guard duty sets the flight and records its reason before Leave");
        Program.Check(skill.Contains("private BodyInput Leave(World server, Entity player, AICombatSense.Reads sense, AICombatSense.Foe target, string why, float now, bool health = false, bool fightOn = false, bool unwinnable = false, string unwinnableFoe = \"\")") && skill.Contains("if (AICombatDecide.Acts(call, P)) return Leave(") && !skill.Contains("AICombatBody.InterimRule") && hook.Contains("AICombatRules.NoteOutcome(st, taken,"),
            "wiring: one place lets a fight go during it (Leave — 2a-2: it runs away there, or lets go when it cannot flee); the outcome is noted at the round line");
        var callers = new List<string>();
        foreach (var f in System.IO.Directory.GetFiles(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", System.IO.SearchOption.AllDirectories))
            if (System.Text.RegularExpressions.Regex.IsMatch(System.IO.File.ReadAllText(f), @"AICombatRules\.[A-Z]")) callers.Add(System.IO.Path.GetFileName(f));
        callers.Sort(StringComparer.Ordinal);
        Program.Check(string.Join(",", callers) == "AIApproachRules.cs,AIBody.Commands.cs,AIBrain.CombatScript.cs,AICombatArms.cs,AICombatScriptSkill.Commit.cs,AICombatScriptSkill.Flee.cs,AICombatScriptSkill.GuardApproach.cs,AICombatScriptSkill.Many.cs,AICombatScriptSkill.Shoot.cs,AICombatScriptSkill.cs,AIEdge.Reach.cs", /* ⑥r 2026-11-26: the many body's escape with others; 2d-1a review: the charge body reads my armour; 재실기 3: the test command hp onehit (testcmds.on only) reads my effects; C2 guard-help evaluation in AIEdge.Reach; guard-breach C4 re-evaluation in AICombatScriptSkill.GuardApproach */ "wiring: only the combat script's own files (and the hp onehit test command) call AICombatRules (switch off: never reached): " + string.Join(",", callers));

        // ---- the per-kind measure tally (design 2.3, 9.3-5): the lunge and the hit's delay per kind, kept over fights
        var m = new CombatMeasure();
        int hp = 170; double T = 0;
        void Fr(int phase, float left, float foeX, string name = "Caveling") { m.Frame(new CombatMeSample { T = T, Tick = (long)Math.Round(T * 20), TickRate = 20f, Hp = hp, HpIsHit = true, X = 0f, Y = 0f }, new List<CombatFoeSample> { new CombatFoeSample { Id = 5, Name = name, Phase = phase, PhaseLeft = left, Anticipation = 0.35f, AttackLen = 0.35f, X = foeX, Y = 0f, Zone = 2.9f, RecTick = -1 } }); m.Lines.Clear(); T += 0.05; }
        void Attack(bool hitMe)
        {
            for (int k = 0; k < 2; k++) Fr(0, -1f, 1.5f);
            for (int k = 0; k < 7; k++) Fr(1, 0.35f - k * 0.05f, 1.5f);
            for (int k = 0; k < 7; k++) { if (hitMe && k == 4) hp -= 76; Fr(2, 0.35f - k * 0.05f, 1.5f - Math.Min(1.0f, k * 0.25f)); }
            for (int k = 0; k < 8; k++) Fr(0, -1f, 0.5f);
        }
        Attack(true);
        var kl = m.KindLines();
        Program.Check(kl.Count == 1 && kl[0].StartsWith("kind-tally id=Caveling attacks=1 hitAttacks=1") && kl[0].Contains("hitAfterTellEnd_ticks=4.0/4.0/4.0") && kl[0].Contains("lunge_tiles=1.00/1.00/1.00"),
            "kind tally: one line per kind whose attacks moved — its lunge and the hit's delay in ticks after the wind-up's end: " + (kl.Count > 0 ? kl[0] : "none"));
        Program.Check(m.KindLines().Count == 0, "kind tally: no new attack — no line");
        m.ResetSamples(); Attack(false);
        kl = m.KindLines();
        Program.Check(kl.Count == 1 && kl[0].Contains("attacks=2 hitAttacks=1") && m.Tells == 1, "kind tally: a new fight (ResetSamples) does not clear it — the counts are since the game started");
    }
}
