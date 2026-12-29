// CS2F: 전투 스크립트 2b 실기 뒤 고침 (2026-11-15, work/2026-11/2026-11-15-전투2b-결함조사.md → 2026-11-15-전투2b-고침.md).
//   중-2  the game's own swap of a broken weapon (ChangeDurabilitySystem → TryReplaceBrokenObject) is seen (HeldReplaced,
//         WeaponCheck "replaced"), counted as a swap, the seen swings start again, the pick runs once more (사용자 결정 3 '나');
//         the script's own swap is never counted again (the slot is remembered after every look)
//   낮-2  the round line's leaveRule: the last leave of the fight that acted (a later stay does not clear it)
//   낮-1  an eat about to start on a heal buff read from the cache reads it again (the cache is up to BuffReadSeconds old)
//   낮-4  a drop that only follows a lower max health, or the test command 'hp', is no hit (hitValues)
using System;
using System.Collections.Generic;
using System.Linq;

public static class Combat2bFixTests
{
    static string Src(string name) => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static string Code(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"//[^\n]*", "");
    static string Scene(string name) => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Tools", "test-scripts", name + ".txt")).Replace("\r\n", "\n");
    static CombatArm W(int slot, string id, int dmg, string type = "MeleeWeapon", bool broken = false, bool current = false)
        => new CombatArm { Slot = slot, Id = id, Type = type, Base = dmg, Broken = broken, SwingSeconds = 0.4f, Current = current };

    public static void Run()
    {
        Weapon();
        WeaponFrames();
        LeaveRule();
        BuffAgain();
        HurtDrop();
    }

    // ---- 낮-4: no hit from a lower max health or the test command 'hp'
    static void HurtDrop()
    {
        Program.Check(AICombatDecide.HitDrop(174, 95, 174, 79, -1, -1) == 79 && AICombatDecide.HitDrop(100, 30, 166, 70, -1, -1) == 70,
            "낮-4 drop: a plain hit is its drop");
        Program.Check(AICombatDecide.HitDrop(174, 166, 166, 8, -1, -1) == 0,
            "낮-4 drop: a max health buff that ended (174 → 166 with the max of THIS frame 166; AIVitals' max was still 174, so it said 8) is no hit — e4's 8");
        Program.Check(AICombatDecide.HitDrop(174, 100, 166, 74, -1, -1) == 66,
            "낮-4 drop: a hit on the same frame as a lower max counts only its own part (166 → 100)");
        Program.Check(AICombatDecide.HitDrop(166, 100, 166, 66, 100, 1) == 0 && AICombatDecide.HitDrop(166, 100, 166, 66, 100, 0) == 0 && AICombatDecide.HitDrop(174, 80, 174, 94, 80, 3) == 0,
            "낮-4 drop: the test command 'hp' set exactly this value at most TestHpFrames frames ago — no hit (e4's 66, cs-hpleave's hp 80)");
        Program.Check(AICombatDecide.HitDrop(166, 100, 166, 66, 100, AICombatDecide.TestHpFrames + 1) == 66 && AICombatDecide.HitDrop(166, 90, 166, 76, 100, 1) == 76 && AICombatDecide.HitDrop(166, 100, 166, 66, 100, -1) == 66,
            "낮-4 drop: an older 'hp', another value, or none — the drop is a hit as before");
        Program.Check(AICombatDecide.HitDrop(100, 75, 75, 0, -1, -1) == 0 && AICombatDecide.HitDrop(0, 50, 100, 0, -1, -1) == 0 && AICombatDecide.HitDrop(50, 60, 100, 0, -1, -1) == 0,
            "낮-4 drop: hunger's lower max (AIVitals says 0), no earlier read, or a rise — no hit (as before)");

        // ---- 검수 낮-5 (2026-11-16): 'hp 80' → 'wait 2' → 'hold off' — nothing reads the sense while held, the first read is ~120
        // frames on; the mark holds until that read (as AICombatSense.Read runs it), then it is gone
        {
            int to = 80, frame = 1000;
            Program.Check(AICombatDecide.HitDrop(174, 80, 174, 94, 80, 1120 - 1000) == 94,
                "낮-5: (the old frame window) the drop to 80 read 120 frames after the command was a hit of 94");
            int age = AICombatDecide.TestHpFirstRead(ref to, ref frame, out int markTo);
            Program.Check(age == 0 && markTo == 80 && AICombatDecide.HitDrop(174, 80, 174, 94, markTo, age) == 0 && to == -1 && frame == -1,
                "낮-5: the first read after the command, however late, takes it as the command's (no hit); the mark is gone");
            int age2 = AICombatDecide.TestHpFirstRead(ref to, ref frame, out int markTo2);
            Program.Check(age2 == -1 && markTo2 == -1 && AICombatDecide.HitDrop(80, 60, 174, 20, markTo2, age2) == 20,
                "낮-5: the next read has no mark — a Caveling's hit 80 → 60 is a hit of 20");
        }

        // ---- 검수 중-B (2026-11-16): the game scales the health when the max with conditions changes (UpdateHealthByMaxHealthSystem)
        Program.Check(AICombatDecide.MaxScaledHp(120, 174, 166) == 114 && AICombatDecide.MaxScaledHp(174, 174, 166) == 166 && AICombatDecide.MaxScaledHp(100, 166, 174) == 105
            && AICombatDecide.MaxScaledHp(60, 100, 75) == 45 && AICombatDecide.MaxScaledHp(0, 174, 166) == 0,
            "중-B scale: the game's proportional health (round(hp × max / prevMax), clamped to 0..max)");
        Program.Check(AICombatDecide.MaxScaledHp(5, 100, 50) == 2 && AICombatDecide.MaxScaledHp(7, 100, 50) == 4 && AICombatDecide.MaxScaledHp(3, 4, 2) == 2 && AICombatDecide.MaxScaledHp(9, 10, 5) == 4 && AICombatDecide.MaxScaledHp(9, 4, 2) == 2,
            "중-B scale: a half rounds to even as math.round (System.Math.Round): 2.5 → 2, 3.5 → 4, 1.5 → 2, 4.5 → 4; above the new max it is clamped");
        Program.Check(AICombatDecide.HitDrop(120, 114, 166, 6, -1, -1, 174) == 0,
            "중-B drop: a max health buff that ended with the health not full (120/174 → 114/166, the game's scaling) is no hit — the old rule took 6");
        Program.Check(AICombatDecide.HitDrop(120, 100, 166, 20, -1, -1, 174) == 14,
            "중-B drop: … a drop below the scaled health is the hit's (120/174 → 100/166: 114 − 100 = 14)");
        Program.Check(AICombatDecide.HitDrop(174, 166, 166, 8, -1, -1, 174) == 0 && AICombatDecide.HitDrop(174, 100, 166, 74, -1, -1, 174) == 66,
            "중-B drop: the full case stays (174 → 166 no hit; a hit on that frame only its own part)");
        Program.Check(AICombatDecide.HitDrop(60, 45, 75, 15, -1, -1, 100) == 0 && AICombatDecide.HitDrop(60, 40, 75, 20, -1, -1, 100) == 5,
            "중-B drop: hunger's lower max scales the same way (60/100 → 45/75 no hit; 40 → 5)");
        Program.Check(AICombatDecide.HitDrop(120, 100, 166, 20, -1, -1, 166) == 20 && AICombatDecide.HitDrop(120, 100, 166, 20, -1, -1, 0) == 20,
            "중-B drop: the same max as the last read, or none known — the drop as before");
        {
            // the sense's chain of reads (AICombatSense.Read: PrevHp / PrevMax carried) over a fight with LarvaMeat's buff:
            // full 174/174, two hits, the buff ends at 120/174, then a Caveling hit
            var frames = new[] { (174, 174), (150, 174), (120, 174), (114, 166), (114, 166), (100, 166) };
            int prevHp = -1, prevMax = 0; var drops = new List<int>();
            foreach (var (hp, max) in frames)
            {
                int vitals = AIBaseGuard.HurtAmount(prevHp, hp, max);
                drops.Add(AICombatDecide.HitDrop(prevHp, hp, max, prevHp > 0 ? vitals : 0, -1, -1, prevMax));
                prevHp = hp; prevMax = max;
            }
            Program.Check(string.Join(",", drops) == "0,24,30,0,0,14",
                "중-B chain: the hits of the fight are 24, 30, 14 and the buff's end adds none (hitValues, OneHitSeen, the hurt event) — got " + string.Join(",", drops));
        }

        string sense = Code(Src("AICombatSense.cs")), cmds = Code(Src("AIBody.Commands.cs"));
        Program.Check(sense.Contains("try { maxNow = AIExperience.MaxHp(em, player, hc); } catch { maxNow = 0; }")
            && sense.Contains("int testAge = AICombatDecide.TestHpFirstRead(ref st.TestHpTo, ref st.TestHpFrame, out int testTo);")
            && sense.Contains("st.Drop = AICombatDecide.HitDrop(st.PrevHp, hp, maxNow, AIVitals.LostSince(st.PrevHp, hp), testTo, testAge, st.PrevMax);") && sense.Contains("st.HurtNow = st.Drop > 0;")
            && sense.Contains("st.PrevHp = hp; st.Hp = hp; st.PrevMax = maxNow;")
            && sense.Contains("HpIsHit = st.HurtNow"),
            "낮-4 wiring: the sense reads this frame's max with conditions and takes the hit from Core's HitDrop (the measure's HpIsHit and the hook's hitValues follow it)");
        int iSet = cmds.IndexOf("em.SetComponentData(player, h);"), iNote = cmds.IndexOf("AICombatSense.NoteTestHp(hpv);");
        Program.Check(iSet > 0 && iNote > iSet && iNote - iSet < 120 && sense.Contains("public static void NoteTestHp(int hp) { var s = Cur; s.TestHpTo = hp; s.TestHpFrame = Time.frameCount; }"),
            "낮-4 wiring: the test command 'hp' notes the value it set (only with the combat script on), per member, with the frame");
    }

    // ---- 낮-1: the buff read again before an eat
    static void BuffAgain()
    {
        var P = new CombatScriptParams();
        var eat = new CombatEatCall { Decided = true, Eat = true, Rule = "no-waste" };
        var wait = new CombatEatCall { Decided = true, Wait = true, Rule = "no-waste-wait" };
        var no = new CombatEatCall { Decided = true, Rule = "buff" };
        Program.Check(AICombatDecide.EatReadBuffAgain(eat, 0.3f, P) && AICombatDecide.EatReadBuffAgain(eat, 0.01f, P),
            "낮-1 buff: an eat on a buff read from the cache (0 < age < BuffReadSeconds) reads it again");
        Program.Check(!AICombatDecide.EatReadBuffAgain(eat, 0f, P) && !AICombatDecide.EatReadBuffAgain(eat, -1f, P) && !AICombatDecide.EatReadBuffAgain(eat, P.BuffReadSeconds, P),
            "낮-1 buff: not when it was read this frame, never read, or older than the cache (HealBuffLeft read it afresh)");
        Program.Check(!AICombatDecide.EatReadBuffAgain(wait, 0.3f, P) && !AICombatDecide.EatReadBuffAgain(no, 0.3f, P),
            "낮-1 buff: only for an eat — a wait for a gap or a no does nothing yet (one extra read per eat at most)");
        // the eat rows on the fresh read: a buff seen running → no eat (eb2: buffLeft 0.0 from the cache, 7.5 a moment later)
        var f0 = new CombatEatFacts { HasFood = true, Missing = 63, FoodHeal = 58, SmallestHeal = 58, BuffLeft = 0f, Attached = false, Gap = true, GapWhy = "" };
        var f1 = f0; f1.BuffLeft = 7.5f;
        var c0 = AICombatDecide.EatRule(f0, P); var c1 = AICombatDecide.EatRule(f1, P);
        Program.Check(c0.Eat && !c1.Eat && c1.Rule == "buff", "낮-1 buff: on the fresh read (7.5 s left) the rows say buff (no eat), where the cached 0.0 said eat — " + c0.Rule + " / " + c1.Rule);
        // 검수 낮-9: the member ate LarvaMeat at 10.00; the script's rows at 10.10 read buffLeft 0 (not on yet, even read again)
        // → held; at 10.35 still held; at 10.60 the buff is on (19.5 s) → buff, no eat. Without the hold 10.10 ate a second one.
        {
            float ateAt = 10f; var calls = new List<string>();
            foreach (var (t, buff) in new[] { (10.10f, 0f), (10.35f, 0f), (10.60f, 19.5f) })
            {
                var fx = f0; fx.BuffLeft = buff;
                var cx = AICombatDecide.EatRule(fx, P);
                calls.Add(cx.Eat && AICombatDecide.EatJustAte(t - ateAt, P) ? "held" : cx.Eat ? "eat" : cx.Rule);
            }
            Program.Check(string.Join(",", calls) == "held,held,buff", "낮-9: an eat right after another (< BuffReadSeconds) waits for its buff — got " + string.Join(",", calls));
            Program.Check(!AICombatDecide.EatJustAte(-1f, P) && !AICombatDecide.EatJustAte(P.BuffReadSeconds, P) && AICombatDecide.EatJustAte(0f, P)
                && !AICombatDecide.EatJustAteFor(true, 0.1f, -1f, P)
                && !AICombatDecide.EatJustAteFor(true, 0.1f, P.BuffReadSeconds, P)
                && AICombatDecide.EatJustAteFor(true, 0.1f, 0.1f, P)
                && AICombatDecide.EatJustAteFor(false, 0.1f, -1f, P)
                && AICombatDecide.EatJustAteFor(false, 0.1f, 0.1f, P),
                "낮-9: EatJustAteFor allows instant potion right after normal food while holding regular food and holding instant potion during instant potion settle");
            string kit9 = Code(Src("AICombatScriptSkill.Kit.cs"));
            int iE = kit9.IndexOf("if (!c.Eat) return eo;"), iJ = kit9.IndexOf("if (AICombatDecide.EatJustAteFor(isInstantPot, ateAgo, potAgo, P))"), iH = kit9.IndexOf("_ceSlot = AICombatArms.ToHotbar(");
            Program.Check(iE > 0 && iJ > iE && iH > iJ
                && kit9.Contains("float ateAgo = AIVitals.LastAteAgo(now);")
                && kit9.Contains("float potAgo = AIVitals.LastInstantPotionAteAgo(now);")
                && kit9.Contains("AICombatDecide.EatJustAteFor(f.FoodMed && !f.FoodHot, AIVitals.LastAteAgo(now), AIVitals.LastInstantPotionAteAgo(now), P)"),
                "낮-9 wiring: EatStep and PrepareNonCombatEat gate eats with EatJustAteFor using LastAteAgo and LastInstantPotionAteAgo");
        }

        string kit = Code(Src("AICombatScriptSkill.Kit.cs")), arms = Code(Src("AICombatArms.cs"));
        int iRule = kit.IndexOf("var c = AICombatDecide.EatRule(f, P);"), iAgain = kit.IndexOf("if (f.FoodHeal > 0 && AICombatDecide.EatReadBuffAgain(c, AICombatArms.BuffReadAge(now), P))"),
            iForget = kit.IndexOf("AICombatArms.ForgetBuff();"), iFacts = kit.IndexOf("f = EatFacts(server, player, sense, eatTarget, now, out id, out variation, out slot, out foods, !fleeing);"), iEat = kit.IndexOf("if (!c.Eat) return eo;");
        Program.Check(iRule > 0 && iAgain > iRule && iForget > iAgain && iFacts > iForget && iEat > iFacts && kit.Contains("buffReread=1"),
            "낮-1 wiring: after the rows, before the eat starts — the cache forgotten, the facts and the rows once more (the eatrule line says buffReread=1)");
        Program.Check(arms.Contains("public static void ForgetBuff() => _running.Remove(AIAgent.Cur.Id ?? \"\");") && arms.Contains("_running.TryGetValue(AIAgent.Cur.Id ?? \"\", out var r) ? now - r.at : -1f;"),
            "낮-1 wiring: the cache age and its forgetting are per member");
        foreach (string name in new[] { "cs-eatbuff", "cs-eatbuff-cu" })
        {
            string sc = Scene(name);
            bool ok = AITestScriptRules.Parse(sc, out var ls, out string er);
            int iBuff = ok ? ls.FindIndex(l => l.Text.EndsWith("buff HealOverTime 1 8")) : -1, iHp = ok ? ls.FindIndex(l => l.Text.EndsWith(" hp 100")) : -1, iOff = ok ? ls.FindIndex(l => l.Text.EndsWith("hold off")) : -1;
            Program.Check(ok && iBuff > 0 && ls[iBuff + 1].Kind == TestLineKind.WaitSeconds && Math.Abs(ls[iBuff + 1].Seconds - 1f) < 0.01f && iHp > iBuff + 1 && iOff > iHp,
                $"낮-1 scene {name}: wait 1 after the buff (the game puts it on later than the command), then hp 100, then the AI let go{(ok ? "" : ": " + er)}");
        }
        // the copper-sword copies of the eat scenes (2b live e3·e4·eb2·eb3, taken in 2026-11-16): the same scene as the iron one but slot 0 and their own marks
        foreach (string name in new[] { "cs-eat", "cs-eatbuff" })
        {
            string iron = Scene(name), cu = Scene(name + "-cu");
            bool ok = AITestScriptRules.Parse(cu, out var ls, out string er);
            Func<string, string> body = t => string.Join("\n", Array.FindAll(t.Split('\n'), l => !l.StartsWith("#") && !l.StartsWith("mark ") && l != "wait 1" && !l.Contains("give IronSword slot=0") && !l.Contains("give CopperSword slot=0")));
            Program.Check(ok && ls.Exists(l => l.Kind == TestLineKind.Mark && l.Begin && l.Name == name + "-cu") && ls.Exists(l => l.Kind == TestLineKind.Mark && !l.Begin && l.Name == name + "-cu")
                && cu.Contains("\n/ai gemini give CopperSword slot=0\n") && !cu.Contains("give IronSword") && !ls.Exists(l => l.Text.Contains("nodeath")) && body(iron) == body(cu),
                $"scene {name}-cu: parses, marks its scene by its own name, CopperSword in slot 0, otherwise the commands of {name}{(ok ? "" : ": " + er)}");
        }
    }

    // ---- 낮-2: leaveRule
    static void LeaveRule()
    {
        var leave = new CombatCall { Decided = true, Fight = false, Rule = "one-hit-down", Health = true };
        var stay = new CombatCall { Decided = true, Fight = true, Rule = "no-threat" };
        var cannot = new CombatCall { Decided = true, Fight = true, Rule = "cannot-flee" };
        // h1 판 B: one-hit-down:leave (acted) → the flight → ① → FoughtOn → cannot-flee / no-threat stays
        var st = new CombatScriptState(5); st.BeginFight(1, 0f);
        int said = -1;
        string Step(in CombatCall c, bool acts)
        {
            if (AICombatDecide.RetreatRecord(ref said, st.RetreatRule, c, acts, out _)) st.RetreatRule = c.Rule + (c.Fight ? ":fight" : acts ? ":leave" : ":leave-held");
            st.LeaveRule = AICombatDecide.LeaveRuleAfter(st.LeaveRule, c, acts);
            return st.LeaveRule;
        }
        Program.Check(Step(stay, true) == "" && st.RetreatRule == "no-threat:fight", "낮-2 leaveRule: a stay leaves it empty");
        Step(leave, true); Step(cannot, true);
        Program.Check(st.LeaveRule == "one-hit-down:leave" && st.RetreatRule == "cannot-flee:fight",
            "낮-2 leaveRule: leave (acted) → fight — leaveRule keeps one-hit-down:leave, retreatRule is the last row recorded (cannot-flee:fight, 2b 실기 #10·#20) as before");
        var stB = new CombatScriptState(7); stB.BeginFight(1, 0f); int saidB = -1;
        foreach (var cc in new[] { leave, stay })
        {
            if (AICombatDecide.RetreatRecord(ref saidB, stB.RetreatRule, cc, true, out _)) stB.RetreatRule = cc.Rule + (cc.Fight ? ":fight" : ":leave");
            stB.LeaveRule = AICombatDecide.LeaveRuleAfter(stB.LeaveRule, cc, true);
        }
        Program.Check(stB.LeaveRule == "one-hit-down:leave" && stB.RetreatRule == "no-threat:fight",
            "낮-2 leaveRule: h1 판 B (one-hit-down:leave → … → no-threat:fight) — leaveRule=one-hit-down:leave where retreatRule says no-threat:fight");
        var st2 = new CombatScriptState(6); st2.BeginFight(1, 0f);
        st2.LeaveRule = AICombatDecide.LeaveRuleAfter(st2.LeaveRule, leave, false);
        Program.Check(st2.LeaveRule == "", "낮-2 leaveRule: a held-back leave (acted=0) is no leave that acted");
        st2.LeaveRule = AICombatDecide.LeaveRuleAfter(st2.LeaveRule, new CombatCall { Decided = true, Fight = false, Rule = "weapon-broken" }, true);
        st2.LeaveRule = AICombatDecide.LeaveRuleAfter(st2.LeaveRule, CombatCall.None, false);
        Program.Check(st2.LeaveRule == "weapon-broken:leave", "낮-2 leaveRule: the last leave that acted; no rule (None) changes nothing");
        st2.BeginFight(2, 1f);
        Program.Check(st2.LeaveRule == "", "낮-2 leaveRule: a new fight clears it");

        string rules = Code(Src("AICombatRules.cs")), hook = Code(Src("AIBrain.CombatScript.cs"));
        int iEng = rules.IndexOf("AICombatDecide.BeginEngageStretch(st, now, sense.Hp, sense.Measure.HitsCounted, Word(call, acts),"), iEngL = rules.IndexOf("st.LeaveRule = AICombatDecide.LeaveRuleAfter(st.LeaveRule, call, acts);"),
            iEsc = rules.IndexOf("var call = AICombatDecide.Escape(xf, P);"), iEscL = iEsc < 0 ? -1 : rules.IndexOf("st.LeaveRule = AICombatDecide.LeaveRuleAfter(st.LeaveRule, call, acts);", iEsc), iRec = rules.IndexOf("if (AICombatDecide.RetreatRecord(ref st.RetreatSaid, st.RetreatRule, call, acts, out bool answer))");
        Program.Check(iEng > 0 && iEngL > iEng && iEngL < iEsc && iEscL > iEsc && iEscL < iRec,
            "낮-2 wiring: the engage's final call (after the cannot-flee recount) and every escape call that acts set leaveRule — outside the record's change gate");
        Program.Check(hook.Contains("retreatRule={(st.RetreatRule == \"\" ? \"-\" : st.RetreatRule)} leaveRule={(st.LeaveRule == \"\" ? \"-\" : st.LeaveRule)} heldBack="),
            "낮-2 wiring: the round line has leaveRule= right after retreatRule=");
        string hl = Scene("cs-hpleave"), readme = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Tools", "test-scripts", "README.md"));
        Program.Check(hl.Contains("round 줄 `leaveRule=one-hit-down:leave heldBack=0 fled=1`") && !hl.Contains("round 줄 `retreatRule=one-hit-down:leave") && readme.Contains("`leaveRule=one-hit-down:leave heldBack=0 fled=1`"),
            "낮-2 scene cs-hpleave / README: round B's expectation is leaveRule (retreatRule is the last row decided)");
    }

    // ---- 검수 낮-6 · 낮-1 (2026-11-16): KeepWeapon frame by frame as Kit runs it — the compare (AICombatDecide.ArmReplaced), the
    // look (WeaponCheck), the memory after the look (ArmRemember: this frame's item, the one before while an eat runs)
    struct ArmFrame { public int Slot, Id, Dur, Broken, Spare; public bool Eating, Due; public int ASlot, AId, ADur; }   // A*: the slot after the script's own move this frame (AId 0: none)
    static string ArmRun(IEnumerable<ArmFrame> frames, int fight = 1)
    {
        var seen = AICombatDecide.ArmNone; var whys = new List<string>();
        foreach (var f in frames)
        {
            bool isArm = f.Id != 0;
            bool counted = isArm && seen.Broken >= 0 && f.Id == seen.Id;   // Kit counts only then
            int curBroken = counted ? f.Broken : -1, curSpare = counted ? f.Spare : -1;
            bool replaced = AICombatDecide.ArmReplaced(seen, f.Slot, fight, isArm, f.Id, 0, f.Dur, curBroken, curSpare);
            whys.Add(AICombatDecide.WeaponCheck(f.Slot, isArm, false, false, f.Due, f.Eating, replaced) ?? "-");
            int ms = f.AId != 0 ? f.ASlot : f.Slot, mi = f.AId != 0 ? f.AId : f.Id, md = f.AId != 0 ? f.ADur : f.Dur;
            var now = new AICombatDecide.CombatArmSeen { Slot = ms, Fight = fight, Id = mi, Dur = md, Broken = AICombatDecide.ArmCountBroken(mi, md) ? f.Broken : -1, Spare = AICombatDecide.ArmCountBroken(mi, md) ? f.Spare : -1 };
            seen = AICombatDecide.ArmRemember(seen, f.Eating, now);
        }
        return string.Join(",", whys);
    }
    static ArmFrame F(int slot, int id, int dur, int broken = 0, bool eating = false, int spare = 0) => new ArmFrame { Slot = slot, Id = id, Dur = dur, Broken = broken, Eating = eating, Spare = spare };   // spare: unbroken ones of that id elsewhere
    static void WeaponFrames()
    {
        const int Iron = 101, Scarlet = 103;
        // wear 3 → 2 → the hit that breaks it: the game swaps the bag's iron sword (dur 350) into slot 0 and the broken one goes
        // to slot 14 → replaced once; the frames after (no move by the game) nothing
        Program.Check(ArmRun(new[] { F(0, Iron, 3), F(0, Iron, 2), F(0, Iron, 350, 1), F(0, Iron, 350, 1), F(0, Iron, 349, 1) }) == "-,-,replaced,-,-",
            "낮-6 frames: wear → the game's swap → replaced once → wear again is nothing");
        // the script's own move right after the replaced look, in the same frame (Pick once more): into the weapon slot itself
        // (낮-3: the broken one went to the bag — the bag's ScarletSword takes slot 0) or into another slot (3, the weapon slot
        // now 3). The memory is taken after the move, so the next frame is no second replacement
        var own = F(0, Iron, 350, 1); own.ASlot = 0; own.AId = Scarlet; own.ADur = 500;
        var own3 = F(0, Iron, 350, 1); own3.ASlot = 3; own3.AId = Scarlet; own3.ADur = 500;
        Program.Check(ArmRun(new[] { F(0, Iron, 2), own, F(0, Scarlet, 500), F(0, Scarlet, 499) }) == "-,replaced,-,-"
            && ArmRun(new[] { F(0, Iron, 2), own3, F(3, Scarlet, 500), F(3, Scarlet, 500) }) == "-,replaced,-,-",
            "낮-6 frames: the script's own move (into the same slot or another) is never counted again as the game's");
        {
            // 낮-3: the hotbar after the game's swap with the broken one in the bag: slot 0 the game's iron sword, 1..9 food and blocks.
            // The replaced pick of a better bag weapon now prefers the weapon slot (as why=broken does): no food pushed to the bag
            var bar = new List<CombatSlotItem>();
            for (int i = 0; i < 10; i++) bar.Add(i == 0 ? new CombatSlotItem { Arm = true } : new CombatSlotItem());
            Program.Check(AICombatDecide.HotbarRoom(bar, -1, -1, 0, 0) == 0 && AICombatDecide.HotbarRoom(bar, 0, -1, 0, -1) == 9,
                "낮-3: prefer = the weapon slot puts the bag pick there (the game's pick goes to the bag); the old keep-the-slot call pushed slot 9's item out");
        }
        var noAfter = F(0, Iron, 350, 1);   // the same frames remembered BEFORE the move would count the script's own move as the game's
        Program.Check(ArmRun(new[] { F(0, Iron, 2), noAfter, F(0, Scarlet, 500) }) == "-,replaced,replaced",
            "낮-6 frames: (control) a memory of the slot before the script's move would say replaced twice — why it is taken after the moves");
        // an eat runs while the game swaps: nothing is looked at (eating), the memory stays the worn one, the first look after
        // the eat sees the swap once
        Program.Check(ArmRun(new[] { F(0, Iron, 2), F(0, Iron, 2, 0, true), F(0, Iron, 350, 1, true), F(0, Iron, 350, 1), F(0, Iron, 350, 1) }) == "-,-,-,replaced,-",
            "낮-6 frames: a swap during an eat is seen once, after the eat");
        // another fight starts the memory again (a new skill per take, but the fight number guards it too)
        var seen = new AICombatDecide.CombatArmSeen { Slot = 0, Fight = 1, Id = Iron, Dur = 2, Broken = 0 };
        Program.Check(!AICombatDecide.ArmReplaced(seen, 0, 2, true, Iron, 0, 350, 1, 0) && !AICombatDecide.ArmReplaced(seen, 1, 1, true, Iron, 0, 350, 1, 0) && AICombatDecide.ArmReplaced(seen, 0, 1, true, Iron, 0, 350, 1, 0),
            "낮-6 frames: only the same slot of the same fight compares");
        // 낮-1: the spare is as worn as the held one (2 → 2, or 2 → 1): no durability rise, but a broken iron sword appeared in the bag
        Program.Check(ArmRun(new[] { F(0, Iron, 2, spare: 1), F(0, Iron, 2, 1), F(0, Iron, 2, 1) }) == "-,replaced,-" && ArmRun(new[] { F(0, Iron, 2, spare: 1), F(0, Iron, 1, 1) }) == "-,replaced",
            "낮-1 frames: a worn spare of the same id swapped in (a broken one appeared elsewhere) is replaced once");
        Program.Check(ArmRun(new[] { F(0, Iron, 2), F(0, Iron, 1), F(0, Iron, 1) }) == "-,-,-" && ArmRun(new[] { F(0, Iron, 2, 1), F(0, Iron, 1, 1) }) == "-,-",
            "낮-1 frames: plain wear, or an old broken one carried all along, is no replacement");
        Program.Check(ArmRun(new[] { F(0, Iron, 300), F(0, Iron, 300, 1) }) == "-,-" && !AICombatDecide.ArmCountBroken(Iron, AICombatDecide.ArmBreakWatch + 1) && AICombatDecide.ArmCountBroken(Iron, AICombatDecide.ArmBreakWatch),
            "낮-1 frames: broken ones are counted only while the held one may break (durability ArmBreakWatch or less)");
        // 검수 새-1 (2026-11-16): fighting with an iron sword at dur 12, a broken iron sword is picked up from the ground into an
        // empty slot — the held one stays (12 → 12) or wears (12 → 11), the spare iron sword (if any) stays where it was. The old
        // compare (a broken one more is enough) said replaced here: a swap counted, the seen swings dropped, the pick once more
        Program.Check(ArmRun(new[] { F(0, Iron, 12, spare: 1), F(0, Iron, 12, 1, spare: 1), F(0, Iron, 12, 1, spare: 1) }) == "-,-,-"
            && ArmRun(new[] { F(0, Iron, 12), F(0, Iron, 12, 1) }) == "-,-" && ArmRun(new[] { F(0, Iron, 12, spare: 1), F(0, Iron, 11, 1, spare: 1) }) == "-,-",
            "새-1 frames: a broken one of the same id picked up while the held weapon stays or only wears is no replacement");
        // …and the game's swap of a worn spare after that pickup is still seen once (the broken one 1 → 2, the spare 1 → 0)
        Program.Check(ArmRun(new[] { F(0, Iron, 12, spare: 1), F(0, Iron, 12, 1, spare: 1), F(0, Iron, 1, 1, spare: 1), F(0, Iron, 1, 2), F(0, Iron, 1, 2) }) == "-,-,-,replaced,-",
            "새-1 frames: after a broken one was picked up, the game's swap of a worn spare (a spare fewer, a broken one more) is replaced once");
        string kitS = Code(Src("AICombatScriptSkill.Kit.cs"));
        Program.Check(kitS.Contains("seen.Spare = AICombatArms.SpareCount(server, player, seen.Id, seen.Slot);") && kitS.Contains("curSpare = AICombatArms.SpareCount(server, player, curId, s);"),
            "새-1 wiring: Kit counts the unbroken ones of that id with the broken ones, at the look and in the memory");
    }

    // ---- 중-2
    static void Weapon()
    {
        const int Iron = 101, Wood = 102;
        Program.Check(!AICombatDecide.HeldReplaced(Iron, 0, 2, Iron, 0, 1) && !AICombatDecide.HeldReplaced(Iron, 0, 1, Iron, 0, 1),
            "중-2 replaced: wear (durability 2 → 1) or nothing changed is no replacement");
        Program.Check(AICombatDecide.HeldReplaced(Iron, 0, 1, Iron, 0, 350) && AICombatDecide.HeldReplaced(Iron, 0, 0, Iron, 0, 348),
            "중-2 replaced: the same id with MORE durability (1 → 350, the game swapped a fresh one in) is a replacement — also after a frame that saw it broken (0)");
        Program.Check(AICombatDecide.HeldReplaced(Iron, 0, 1, Wood, 0, 100) && AICombatDecide.HeldReplaced(Iron, 0, 50, Iron, 3, 50),
            "중-2 replaced: another id (the game put the first unbroken melee weapon in: a wood sword) or another variation is a replacement");
        Program.Check(!AICombatDecide.HeldReplaced(0, 0, 0, Iron, 0, 350) && !AICombatDecide.HeldReplaced(Iron, 0, 1, 0, 0, 0),
            "중-2 replaced: an empty memory (empty slot → weapon: the bag path's) or an emptied slot (the gone path's) is no replacement");

        Program.Check(AICombatDecide.WeaponCheck(0, true, false, false, false, false, true) == "replaced",
            "중-2 weapon look: replaced at once (not after RuleSeconds — the swap is seen on one frame)");
        Program.Check(AICombatDecide.WeaponCheck(0, true, false, false, true, true, true) == null,
            "중-2 weapon look: nothing while an eat runs, replaced or not (the memory is kept and compared after the eat)");
        Program.Check(AICombatDecide.WeaponCheck(0, false, true, false, true, false, true) == "broken" && AICombatDecide.WeaponCheck(12, false, false, false, false, false, true) == "bag",
            "중-2 weapon look: a slot that holds no candidate is still broken / gone; a bag pick still goes to the hotbar first");
        Program.Check(AICombatDecide.WeaponCheck(0, true, false, true, false, false, true) == "replaced" && AICombatDecide.WeaponCheck(3, true, false, false, true, false) == null && AICombatDecide.WeaponCheck(3, true, false, true, true, false) == "target",
            "중-2 weapon look: replaced comes before the target's RuleSeconds gate; without it the old answers hold (default false)");

        // the weak scene (cs-breakmid-weak): the game put the wood sword (slot 3) into slot 0, the broken iron sword went to slot 3;
        // the pick once more takes the bag's iron sword into slot 3 (the broken one's), the wood sword stays in slot 0
        var P = new CombatScriptParams(); var me = new CombatMyEffects(); var noRed = new CombatDealtIn();
        var afterGame = new List<CombatArm> { W(0, "WoodSword", 40, current: true), W(3, "IronSword", 132, broken: true), W(14, "IronSword", 132) };
        int k = AICombatDecide.PickWeapon(afterGame, 510, me, noRed, P, out string why);
        var bar = new List<CombatSlotItem>();
        for (int i = 0; i < 10; i++) bar.Add(i == 0 ? new CombatSlotItem { Arm = true } : i == 3 ? new CombatSlotItem { Arm = true, Broken = true } : new CombatSlotItem());   // the others: plain (wood) slots
        Program.Check(k == 2 && afterGame[k].Slot == 14 && AICombatDecide.HotbarRoom(bar, -1, -1, 0, 3) == 3,
            "중-2 weak spare: after the game's swap the pick takes the bag's iron sword (not the wood sword the game put in), into the broken one's slot 3 — " + why);
        var sameKind = new List<CombatArm> { W(0, "IronSword", 132, current: true), W(14, "IronSword", 132, broken: true) };
        Program.Check(AICombatDecide.PickWeapon(sameKind, 510, me, noRed, P, out _) == 0,
            "중-2 same kind (cs-breakmid): after the game's swap the held iron sword is the pick — no second move");

        // ---- wiring (the product's source)
        string kit = Code(Src("AICombatScriptSkill.Kit.cs")), arms = Code(Src("AICombatArms.cs"));
        int iStep = kit.IndexOf("string r = KeepWeaponStep(server, player, target, now);"), iRem = kit.IndexOf("RememberArm(server, player);", Math.Max(0, iStep)), iRet = kit.IndexOf("return r;", Math.Max(0, iStep));
        Program.Check(iStep > 0 && iRem > iStep && iRet > iRem && kit.Contains("_armSeen = AICombatDecide.ArmRemember(_armSeen, _ceStage == 1, seen);"),
            "중-2 wiring: after every look (the script's own moves included) the weapon slot is remembered — its own swap never counts again as the game's; not during an eat");
        Program.Check(kit.Contains("bool replaced = AICombatDecide.ArmReplaced(_armSeen, s, _st.FightN, isArm, curId, curVar, curDur, curBroken, curSpare);")
            && kit.Contains("AICombatDecide.WeaponCheck(s, isArm, broken, targetChanged, now - _armAt >= P.RuleSeconds, _ceStage == 1, replaced)"),
            "중-2 wiring: replaced only against the same slot of the same fight (a new slot or a new fight starts the memory)");
        int iRep = kit.IndexOf("if (why == \"replaced\")"), iSw = kit.IndexOf("_st.WeaponSwaps++;", Math.Max(0, iRep)), iNew = kit.IndexOf("NewWeapon();", Math.Max(0, iRep)), iLine = kit.IndexOf("why=replaced slot{s}", Math.Max(0, iRep)),
            iPick = kit.IndexOf("k = AICombatArms.Pick(server, player, target, _st, now, out string name, out string pw, out string list);");
        Program.Check(iRep > 0 && iSw > iRep && iNew > iSw && iLine > iNew && iPick > iLine,
            "중-2 wiring: replaced → WeaponSwaps++ → NewWeapon() (the seen swings start again) → the why=replaced line → the pick once more (사용자 결정 3 '나')");
        Program.Check(kit.Contains("if (why == \"replaced\" && brokenAt >= 0 && brokenAt < 10) prefer = brokenAt;") && kit.Contains("brokenAt = AICombatArms.BrokenOf(server, player, _armSeen.Id, s);") && kit.Contains("else if (why == \"replaced\" && brokenAt >= 10 && s >= 0 && s < 10) prefer = s;")
            && kit.Contains("if (before >= 0) _st.WeaponSwaps++;"),
            "중-2 wiring: a better bag pick takes the broken one's hotbar slot (the game's pick stays), and that move is counted too");
        Program.Check(arms.Contains("id = (int)buf[slot].objectID; variation = buf[slot].variation; amount = buf[slot].amount;") && arms.Contains("if (k != notSlot && (int)buf[k].objectID == id && PlayerController.ItemIsBroken(buf[k].objectData)) return k;"),
            "중-2 wiring: the slot's item is its id / variation / amount (a weapon's amount is its durability); the broken one is looked for by id over hotbar and bag");

        // ---- the scenes
        foreach (string sc in new[] { "cs-breakmid", "cs-breakmid-pick", "cs-breakmid-weak" })
        {
            string text = Scene(sc);
            bool ok = AITestScriptRules.Parse(text, out var ls, out string er);
            bool marks = ok && ls.Exists(l => l.Kind == TestLineKind.Mark && l.Begin && l.Name == sc) && ls.Exists(l => l.Kind == TestLineKind.Mark && !l.Begin && l.Name == sc);
            string bad = null;
            foreach (var l in ls ?? new List<TestLine>())
            {
                string[] w = l.Text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (l.Kind != TestLineKind.Command || w.Length < 4 || w[2] != "give" && w[2] != "equip") continue;
                if (!AITestRules.ParseItemArgs(new List<string>(w).GetRange(3, w.Length - 3), w[2] == "give", out var ia, out string ie) || AITestRules.ItemArgsProblem(false, ia, 20) != null) bad = l.Text + (ie != null ? ": " + ie : "");
            }
            bool dur2 = ok && ls.Exists(l => l.Text.EndsWith("give IronSword dur=2 slot=0"));
            bool takeFirst = ok && ls.FindIndex(l => l.Text.EndsWith("take IronSword")) is int ti && ti >= 0 && ti < ls.FindIndex(l => l.Text.EndsWith("give IronSword dur=2 slot=0"));
            Program.Check(ok && marks && bad == null && dur2 && takeFirst && !text.Contains("nodeath on") && ls.Count(l => l.Text.Contains(" arena go ")) == 1,
                $"중-2 scene {sc}: a valid command script with its own marks, an iron sword of durability 2 in slot 0 after the bag is cleared, no no-death{(ok ? "" : ": " + er)}{(bad != null ? ": " + bad : "")}");
        }
        {
            string bm = Scene("cs-breakmid"), bp = Scene("cs-breakmid-pick"), bw = Scene("cs-breakmid-weak");
            Program.Check(bm.Contains("why=replaced slot0 (the game swapped IronSword dur 350 in from slot14; the broken one is in slot14) swaps=1") && !bm.Contains("why=broken slot0->slot0:IronSword") && bm.Contains("\n/ai gemini give IronSword slot=14\n"),
                "중-2 scene cs-breakmid: the expectation is why=replaced (the game swaps a same-kind spare itself — why=broken cannot show there)");
            Program.Check(bp.Contains("\n/ai gemini give CopperMiningPick slot=14\n") && !bp.Contains("\n/ai gemini give IronSword slot=14\n") && bp.Contains("why=broken slot0->slot0:CopperMiningPick"),
                "중-2 scene cs-breakmid-pick: the only spare is a pickaxe (another ObjectType: the game does not swap) — why=broken");
            Program.Check(bw.Contains("\n/ai gemini give WoodSword slot=3\n") && bw.Contains("\n/ai gemini give IronSword slot=14\n") && bw.Contains("why=replaced slot0->slot3:IronSword") && bw.Contains("swaps=2"),
                "중-2 scene cs-breakmid-weak: a wood sword before the bag's iron sword — the game puts the wood sword in, the pick once more takes the iron sword");
        }
    }
}
