// CSK: 전투 스크립트 2b — the weapon pick (Core/AICombatDecide.PickWeapon: weapons AND damaging tools of the hotbar and the
// bag, the shortest expected time to kill), the engage rows with a tool, the eat rows (EatRule — the user's no-waste rule, FoodHeal, PickFood) and the
// safe gap (EatGap), and the wiring of the body (S/AICombatScriptSkill.Kit.cs, S/AICombatArms.cs). design 2.5, 3.1.
using System;
using System.Collections.Generic;

public static class CombatKitTests
{
    static string Src(string name) => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static string Code(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"//[^\n]*", "");
    static CombatArm W(int slot, string id, int dmg, string type = "MeleeWeapon", bool broken = false, float swing = 0.4f, bool current = false)
        => new CombatArm { Slot = slot, Id = id, Type = type, Base = dmg, Broken = broken, SwingSeconds = swing, Current = current };

    public static void Run()
    {
        var P = new CombatScriptParams();
        var me = new CombatMyEffects();   // no % (the reckoning = the base damage)
        var noRed = new CombatDealtIn();
        string why;

        // ---- the weapon pick (design 2.5, HEAD 2b)
        var bagOnly = new List<CombatArm> { W(12, "IronSword", 132) };
        Program.Check(AICombatDecide.PickWeapon(bagOnly, 510, me, noRed, P, out why) == 0 && why.Contains("예상 처치"), "pick: the only weapon is in the bag (slot 12) — it is picked (HEAD: the model held bare hands with a sword in the bag) — " + why);
        var woodHotIronBag = new List<CombatArm> { W(0, "WoodSword", 40), W(14, "IronSword", 132) };
        Program.Check(AICombatDecide.PickWeapon(woodHotIronBag, 510, me, noRed, P, out why) == 1, "pick: the iron sword in the bag kills sooner (510/119 = 5 swings, 2.0 s) than the wood sword in the hotbar (510/36 = 15, 6.0 s) — the bag one");
        var brokenAndSpare = new List<CombatArm> { W(0, "IronSword", 132, broken: true, current: true), W(15, "IronSword", 132) };
        Program.Check(AICombatDecide.PickWeapon(brokenAndSpare, 510, me, noRed, P, out why) == 1, "pick: a broken sword is no candidate — the spare of the same kind in the bag (AIItems.ToHotbar by id would return the broken one)");
        var pickAndSword = new List<CombatArm> { W(0, "CopperMiningPick", 0, "MiningPick"), W(11, "IronSword", 132) };
        Program.Check(AICombatDecide.PickWeapon(pickAndSword, 510, me, noRed, P, out why) == 1, "pick: a reckoned weapon before a tool whose damage cannot be reckoned");
        var pickOnly = new List<CombatArm> { W(0, "CopperMiningPick", 0, "MiningPick"), W(1, "Wood", 0, "PlaceablePrefab") };
        Program.Check(AICombatDecide.PickWeapon(pickOnly, 510, me, noRed, P, out why) == 0 && why.Contains("셀 수 없음"), "pick: a pickaxe alone is picked (HEAD 2b: a damaging tool is a melee candidate) even with its damage unknown — " + why);
        var pickReckoned = new List<CombatArm> { W(0, "CopperMiningPick", 30, "MiningPick") };
        Program.Check(AICombatDecide.PickWeapon(pickReckoned, 510, me, noRed, P, out why) == 0 && why.Contains("예상 처치"), "pick: a tool is scored by its real damage (30 → low 27, 19 swings) — " + why);
        var brokenPickOnly = new List<CombatArm> { W(0, "CopperMiningPick", 30, "MiningPick", broken: true), W(3, "WoodBow", 20, "RangeWeapon") };
        Program.Check(AICombatDecide.PickWeapon(brokenPickOnly, 510, me, noRed, P, out why) == -1, "pick: a broken tool and a bow — no candidate (-1)");
        var sameTwo = new List<CombatArm> { W(11, "IronSword", 132), W(3, "IronSword", 132) };
        Program.Check(AICombatDecide.PickWeapon(sameTwo, 510, me, noRed, P, out why) == 1, "pick tie: the hotbar one before the bag one");
        var heldTie = new List<CombatArm> { W(2, "IronSword", 132), W(5, "IronSword", 132, current: true) };
        Program.Check(AICombatDecide.PickWeapon(heldTie, 510, me, noRed, P, out why) == 1, "pick tie: the weapon held now (no swap for nothing)");
        var toolTie = new List<CombatArm> { W(1, "IronSledge", 132, "Sledge"), W(4, "IronSword", 132) };
        Program.Check(AICombatDecide.PickWeapon(toolTie, 510, me, noRed, P, out why) == 1, "pick tie: a melee weapon before a tool");
        var ceilTie = new List<CombatArm> { W(1, "A", 60), W(2, "B", 70) };
        Program.Check(AICombatDecide.PickWeapon(ceilTie, 100, me, noRed, P, out why) == 1, "pick tie: the same swings (100/54 = 100/63 = 2) — the larger swing");
        var slowHeavy = new List<CombatArm> { W(1, "Quick", 100, swing: 0.4f), W(2, "Heavy", 120, swing: 0.8f) };
        Program.Check(AICombatDecide.PickWeapon(slowHeavy, 510, me, noRed, P, out why) == 0, "pick: the time, not the damage — 6 swings × 0.4 s = 2.4 s before 5 × 0.8 s = 4.0 s");
        var red = new CombatDealtIn { HasReduction = true, Reduction = 200 };
        var noDmg = new List<CombatArm> { W(0, "IronSword", 132), new CombatArm { Slot = 1, Id = "Pick", Type = "MiningPick", HasStats = true, StatsPerHit = 20f, SwingSeconds = 0.4f } };
        Program.Check(AICombatDecide.PickWeapon(noDmg, 510, me, red, P, out why) == 1, "pick: a weapon the reckoning says deals nothing (132 − 200) is not picked while another is there (a seen mean is never 'no damage')");
        Program.Check(AICombatDecide.PickWeapon(new List<CombatArm> { W(0, "IronSword", 132) }, 510, me, red, P, out why) == 0 && why.Contains("피해 없음"), "pick: only no-damage candidates — still the best one (the engage row 'no-damage' decides) — " + why);
        Program.Check(AICombatDecide.PickWeapon(new List<CombatArm>(), 510, me, noRed, P, out why) == -1 && AICombatDecide.PickWeapon(null, 510, me, noRed, P, out why) == -1, "pick: nothing — -1");
        var pct = new CombatMyEffects { Read = true, MeleeDamagePhysical = 176, AllDamage = 50 };
        Program.Check(AICombatDecide.ArmSwing(W(0, "IronSword", 132), pct, noRed).PerSwing == 162, "pick: a swing as the rules reckon it (132 × 1.226 = 162, the 2a-1 cross-check)");
        var seen = W(0, "IronSword", 132, current: true); seen.SeenSum = 300; seen.SeenN = 2;
        var notHeld = W(1, "IronSword", 132); notHeld.SeenSum = 300; notHeld.SeenN = 2;
        Program.Check(AICombatDecide.ArmSwing(seen, me, noRed).Src == "seen" && AICombatDecide.ArmSwing(notHeld, me, noRed).Src == "calc", "pick: this fight's seen swings count for the held weapon only");
        string txt = AICombatDecide.ArmsText(woodHotIronBag, 510, me, noRed, P);
        Program.Check(txt.Contains("slot14:IronSword(MeleeWeapon) 2.0s/5x119(calc)") && txt.Contains("slot0:WoodSword"), "pick line: each candidate with its seconds / swings × low swing — " + txt);

        // ---- the engage rows with the 2b candidates (HEAD): a tool is a melee weapon; ranged only → the model; nothing → run
        var tool = AICombatDecide.Engage(new CombatEngageFacts { HasWeapon = true, HitsToKill = 19, HitsICanTake = 2, Avoid = CombatAvoid.Avoidable, HpRatio = 1f }, P);
        Program.Check(tool.Fight && tool.Rule == "interim", "engage: a pickaxe as the weapon goes through the rows like a sword (interim: fight)");
        var rangedOnly = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = false, OtherArms = true }, P);
        var nothing = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = false, OtherArms = false }, P);
        Program.Check(rangedOnly.Rule == "no-melee" && rangedOnly.NoFlee && nothing.Rule == "no-weapon" && !nothing.NoFlee && nothing.Why.Contains("가방 포함"), "engage: ranged only → no-melee with NoFlee; no melee / tool / ranged anywhere → no-weapon (taken, run)");
        var esc = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 3, WorstHitsICanTake = 3, SumHitsToKill = 3, WeaponBroken = true, OtherWeapon = false }, P);
        var escSpare = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 3, WorstHitsICanTake = 3, SumHitsToKill = 3, WeaponBroken = true, OtherWeapon = true }, P);
        Program.Check(esc.Rule == "weapon-broken" && esc.Why.Contains("가방 포함") && !escSpare.Decided, "escape: broken and no candidate anywhere → leave; with a spare no rule (the body swaps before the rows)");

        // ---- the eat rows (design 3.1 먹기; numbers CombatScriptParams)
        Program.Check(P.EatWasteAllowed == 0 && P.EatBuffSeconds == 2f && P.BuffReadSeconds == 0.5f && P.EatNearTiles == 3f && P.InterimReleaseOn,
            "eat numbers in one place: waste allowed 0 (the user: no waste), buff 2 s (design 2.5), the buff read at most every 0.5 s, attached = 3 tiles; InterimReleaseOn on since 2026-11-15 (사용자 결정 켬; an eat is no leave, it does not read it)");
        // the full heal by the game rules (extraction item-eat, R20)
        var larva = new List<(string, int, float)> { ("HungerAddition", 11, 0f), ("HealOverTime", 28, 20f), ("None", 1, 0f) };
        Program.Check(AICombatDecide.FoodHeal(larva, 163) == 58 && AICombatDecide.FoodHeal(larva, 163, 0f, 0) == 56, "heal: LarvaMeat HealOverTime 28 / 20 s = 2.8 per tick x 21 ticks (재확인 S8: once at the start, then every second) = 58; 56 with 20 ticks (hunger and None not counted)");
        Program.Check(AICombatDecide.FoodHeal(new List<(string, int, float)> { ("HealthAdditionPercentage", 30, 0f) }, 163) == 49 && AICombatDecide.FoodHeal(new List<(string, int, float)> { ("HealthAddition", 40, 0f), ("HealOverTime", 21, 20f) }, 163) == 84,
            "heal: HealingPotion 30 % of 163 = round(48.9) = 49; instant 40 + a 21 / 20 s heal (2.1 x 21 = 44) = 84");
        Program.Check(AICombatDecide.FoodHeal(new List<(string, int, float)> { ("HealOverTime", 28, 20f) }, 163, 25f) == 73 && AICombatDecide.FoodHeal(new List<(string, int, float)> { ("HealOverTimePercentage", 20, 10.5f) }, 200) == 44 && AICombatDecide.FoodHeal(new List<(string, int, float)> { ("HealthReduction", -18, 0f) }, 163) == 0,
            "heal: the effectiveness % multiplies heal over time (3.5 x 21 = 73); HealOverTimePercentage 20 permille of 200 = 4 per tick x 11 = 44; a reduction heals nothing");
        // 재확인 S7: a cooked dish as the game makes it (GetConditionsOnConsume)
        var dish = new List<(string, int, float)> { ("HungerAddition", 22, 0f), ("HealOverTime", 28, 20f), ("CritChance", 6, 600f) };
        var ingA = new List<(string, int, float)> { ("HealOverTime", 42, 20f), ("IncreasedMaxHealthPermanent", 25, 0f) };
        var ingB = new List<(string, int, float)> { ("HealOverTime", 20, 20f), ("IncreasedMaxHealthPermanent", 25, 0f) };
        System.Func<string, bool> perm = c => c.EndsWith("Permanent", StringComparison.Ordinal);
        var plainCooked = AICombatDecide.CookedConditions(new[] { dish, ingA, ingB }, 1f, false, 0f, perm);
        var rare = AICombatDecide.CookedConditions(new[] { dish, ingA, ingB }, 1.25f, false, 0f, perm);
        var golden = AICombatDecide.CookedConditions(new[] { dish, ingA, ingB }, 1.25f, true, 50f, perm);
        int V(List<(string id, int value, float duration)> l, string id) { foreach (var c in l) if (c.id == id) return c.value; return -1; }
        float D(List<(string id, int value, float duration)> l, string id) { foreach (var c in l) if (c.id == id) return c.duration; return -1f; }
        Program.Check(V(plainCooked, "HealOverTime") == 42 && V(plainCooked, "IncreasedMaxHealthPermanent") == 50 && V(plainCooked, "CritChance") == 6,
            "cooked: the dish and its two ingredients' conditionDataWhenCooked - the same id keeps the larger (42), IncreasedMaxHealthPermanent adds (25 + 25)");
        Program.Check(V(rare, "HealOverTime") == 52 && V(rare, "IncreasedMaxHealthPermanent") == 50 && V(golden, "HealOverTime") == 60 && D(golden, "HealOverTime") == 30f && D(rare, "HealOverTime") == 20f,
            "cooked: x rarity (Rare 1.25: 42 -> round(52.5) = 52, to even), x 1.15 when both ingredients are primary (60.375 -> 60), a permanent condition unchanged, durations x (1 + LongerCookedFoodBuffs %) (20 -> 30)");
        Program.Check(AICombatDecide.FoodHeal(golden, 163) == 186,
            "cooked:the full heal is reckoned from the cooked values (60 / 10 x (30 + 1) ticks = 186)");
        {
            string armsM = Code(Src("AICombatArms.cs"));
            Program.Check(armsM.Contains("EntityUtility.GetConditionValue(ConditionID.IncreasedHealthRegenEffectiveness, player, server)") && !armsM.Contains("(ConditionEffect)105") && armsM.Contains("AICombatDecide.CookedConditions(") && armsM.Contains("em.HasComponent<CookedFoodCD>(prefab)") && armsM.Contains("left out of the eat candidates"),
                "재확인 M3 / S7 wiring: the heal multiplier is SummarizedConditionsBuffer's IncreasedHealthRegenEffectiveness (not effect 105 = minion damage); a cooked dish goes through CookedConditions, an unreadable one is left out with a line");
        }
        // the food pick: the largest full heal that still fits the missing health
        var foods = new List<CombatFood> { new CombatFood { Slot = 12, Id = "Mushroom", Heal = 42, HealsOverTime = true }, new CombatFood { Slot = 13, Id = "LarvaMeat", Heal = 56, HealsOverTime = true }, new CombatFood { Slot = 3, Id = "HealingPotion", Heal = 49 } };
        Program.Check(AICombatDecide.PickFood(foods, 41, P) == -1 && AICombatDecide.PickFood(foods, 42, P) == 0 && AICombatDecide.PickFood(foods, 55, P) == 2 && AICombatDecide.PickFood(foods, 56, P) == 1 && AICombatDecide.PickFood(foods, 200, P) == 1,
            "food pick: missing 41 - none fits; 42 - Mushroom; 55 - the potion (49, the largest that fits); 56 and more - LarvaMeat (56)");
        var one50 = new List<CombatFood> { new CombatFood { Slot = 0, Id = "F", Heal = 50 } };
        Program.Check(AICombatDecide.PickFood(one50, 49, P) == -1 && AICombatDecide.PickFood(one50, 50, P) == 0 && AICombatDecide.PickFood(one50, 49, new CombatScriptParams { EatWasteAllowed = 1 }) == 0,
            "food pick: heal 50 with 49 missing - no (1 would be wasted); 50 missing - yes; EatWasteAllowed 1 lets 49 through");
        Program.Check(AICombatDecide.PickFood(new List<CombatFood> { new CombatFood { Slot = 14, Id = "A", Heal = 50 }, new CombatFood { Slot = 2, Id = "B", Heal = 50 } }, 60, P) == 1, "food pick tie: the lower slot (the hotbar first)");
        // the rows
        CombatEatFacts E(int missing, int heal, bool food = true, float buff = 0f, bool attached = false, bool gap = false) => new CombatEatFacts { HasFood = food, Missing = missing, FoodHeal = heal, SmallestHeal = 50, BuffLeft = buff, Attached = attached, Gap = gap, GapWhy = gap ? "cd" : "tell" };
        Program.Check(AICombatDecide.EatRule(E(100, 0, food: false), P).Rule == "no-food", "eat: no healing food - no");
        var w = AICombatDecide.EatRule(E(49, 0), P);
        Program.Check(w.Decided && !w.Eat && w.Rule == "waste", "eat: no food fits (heal 50, missing 49) - no, eating would waste");
        var fit = AICombatDecide.EatRule(E(50, 50), P);
        Program.Check(fit.Decided && fit.Eat && fit.Rule == "no-waste", "eat: missing 50, heal 50 - eat (always when nothing is wasted: the user)");
        var buffy = AICombatDecide.EatRule(E(100, 56, buff: 2.5f), P);
        var buffEnd = AICombatDecide.EatRule(E(100, 56, buff: 2.0f), P);
        Program.Check(buffy.Decided && !buffy.Eat && buffy.Rule == "buff" && buffEnd.Eat, "eat: the chosen food's heal running more than 2 s - no (the user); 2.0 s left - eats");
        Program.Check(AICombatDecide.EatRule(E(160, 56), P).Eat && AICombatDecide.EatRule(E(57, 56), P).Eat, "eat: no health band any more - any missing health the food fits is eaten for (design 3.1's 30 % / 80 % replaced)");
        var gapEat = AICombatDecide.EatRule(E(80, 56, attached: true, gap: true), P);
        var gapWait = AICombatDecide.EatRule(E(80, 56, attached: true, gap: false), P);
        Program.Check(gapEat.Eat && gapEat.Rule == "no-waste-gap" && !gapWait.Eat && gapWait.Wait && gapWait.Decided && gapWait.Rule == "no-waste-wait", "eat: attached - only in a safe gap (eat), else wait for one");
        string eatRule = Code(Src("Core/AICombatDecide.cs"));
        int er = eatRule.IndexOf("public static CombatEatCall EatRule("), erEnd = eatRule.IndexOf("static CombatEatCall EatNo(");
        Program.Check(er > 0 && erEnd > er && !eatRule.Substring(er, erEnd - er).Contains("one-swing-left") && !eatRule.Substring(er, erEnd - er).Contains("HpRatio"), "eat: the target-one-swing-left row and the health-ratio rows are gone from EatRule (the user: 무조건)");

        // ---- the safe gap: the body's own timing (wind-up, the hit on its way, outside the zone, post-hit immunity, the cooldown)
        CombatFoeRead R(int phase, float dist, float cd = 1f, float since = -1f, float left = 0.3f, float hitAgo = -1f) => new CombatFoeRead { Phase = phase, Dist = dist, CooldownLeft = cd, SinceTellEnd = since, PhaseLeft = left, Anticipation = 0.35f, CooldownMin = 0.5f, Range = 1.5f, HitMeAgo = hitAgo };
        Program.Check(!AICombatDecide.EatGap(R(1, 4f), 2.9f, P, out why) && why == "전조 중", "gap: a wind-up running — no gap (even outside the zone: the dodge comes first)");
        Program.Check(!AICombatDecide.EatGap(R(2, 1.2f, since: 0.1f), 2.9f, P, out why) && why == "타격이 오는 중", "gap: its hit still on its way (0.1 s after the wind-up's end) — no gap");
        Program.Check(AICombatDecide.EatGap(R(0, 3.5f, cd: 0f), 2.9f, P, out why) && why == "구역 밖", "gap: outside its zone + pad — a gap (it cannot reach me before the eat is done)");
        Program.Check(AICombatDecide.EatGap(R(0, 1.2f, cd: 0.8f), 2.9f, P, out why) && !AICombatDecide.EatGap(R(0, 1.2f, cd: 0.2f), 2.9f, P, out _) && !AICombatDecide.EatGap(R(0, 1.2f, cd: -1f), 2.9f, P, out _),
            "gap: inside its zone — its cooldown 0.8 s ≥ 0.35 s is a gap; 0.2 s is not; a cooldown not read is not");
        Program.Check(AICombatDecide.EatGap(R(0, 1.2f, cd: -1f, hitAgo: 0.2f), 2.9f, P, out why) && why.Contains("피격 무적")
            && !AICombatDecide.EatGap(R(0, 1.2f, cd: -1f, hitAgo: 0.8f), 2.9f, P, out _)
            && !AICombatDecide.EatGap(R(1, 1.2f, cd: -1f, hitAgo: 0.1f), 2.9f, P, out _),
            "gap: post-hit immunity (1.0 - hitAgo >= 0.35) opens eat gap even with unknown cooldown; expired immunity or active wind-up does not");
        Program.Check(AICombatDecide.EatGap(R(2, 1.2f, since: 0.5f, left: 0.1f), 2.9f, P, out why), "gap: the attack over (its hit judged) — the rest + the lower cooldown (0.6 s) is a gap — " + why);

        // ---- 검수 반영: the gap through the body's TimeToHit (S2), the tool candidates (HEAD b), the slot choice (S4 / S5),
        // the weapon look (S3 / S4), the eat step (S4), my swing (S1)
        var unseen = R(2, 1.2f, since: -1f); unseen.HitDone = false;
        var unseenDone = R(2, 1.2f, since: -1f, left: 0.1f); unseenDone.HitDone = true;
        Program.Check(!AICombatDecide.EatGap(unseen, 2.9f, P, out why) && why == "타격이 오는 중" && AICombatDecide.EatGap(unseenDone, 2.9f, P, out _),
            "S2 gap: an attack first read inside its attack phase with the hit not done is a hit on its way (TimeToHit Striking); its hit done - the cooldown decides");
        Program.Check(AICombatDecide.ToolCandidate("MiningPick") && AICombatDecide.ToolCandidate("Sledge") && !AICombatDecide.ToolCandidate("DrillTool") && !AICombatDecide.ToolCandidate("Shovel") && !AICombatDecide.ToolCandidate("Hoe")
            && AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = AICombatDecide.MeleeArm("Shovel", false), OtherArms = AICombatDecide.OtherArm("Shovel", false) }, P).Rule == "no-weapon",
            "HEAD b: tool candidates are the pickaxe and the sledgehammer only until a live check; a shovel alone is no weapon (taken to run away)");
        CombatSlotItem Sl(bool empty = false, bool arm = false, bool broken = false, bool gear = false) => new CombatSlotItem { Empty = empty, Arm = arm, Broken = broken, Gear = gear };
        List<CombatSlotItem> Bar(params CombatSlotItem[] x) { var l = new List<CombatSlotItem>(x); while (l.Count < 10) l.Add(Sl()); return l; }
        var withEmpty = Bar(Sl(arm: true), Sl(), Sl(empty: true));
        Program.Check(AICombatDecide.HotbarRoom(withEmpty, 0, -1, 0, -1) == 2, "slot: the first empty hotbar slot");
        var plain = Bar(Sl(arm: true));
        Program.Check(AICombatDecide.HotbarRoom(plain, 0, -1, 0, -1) == 9 && AICombatDecide.HotbarRoom(plain, 0, 9, 0, -1) == 8 && AICombatDecide.HotbarRoom(plain, 0, -1, 9, -1) == 8,
            "slot: a full hotbar - the last plain slot; never the kept food slot (keep2, 검수 S3) or the held slot");
        var full = new List<CombatSlotItem>(); for (int i = 0; i < 10; i++) full.Add(i % 3 == 1 ? Sl(gear: true) : Sl(arm: true));
        Program.Check(AICombatDecide.HotbarRoom(full, 0, -1, 0, -1) == -1, "slot: a hotbar of good weapons / tools and gear - no room (none of them is pushed out)");
        var brokenBar = new List<CombatSlotItem>(); for (int i = 0; i < 10; i++) brokenBar.Add(i == 4 ? Sl(gear: true) : Sl(arm: true, broken: true));
        Program.Check(AICombatDecide.HotbarRoom(brokenBar, -1, -1, 0, -1) == 9 && AICombatDecide.HotbarRoom(brokenBar, -1, -1, 9, -1) == 8,
            "S5 slot: a hotbar full of BROKEN weapons / tools - the last broken one is pushed out (a good bag weapon is held, no run); never the held one or gear");
        var plainAndBroken = Bar(Sl(arm: true, broken: true)); plainAndBroken[9] = Sl(arm: true, broken: true);
        Program.Check(AICombatDecide.HotbarRoom(plainAndBroken, -1, -1, 0, -1) == 8, "slot: a plain slot before a broken weapon");
        Program.Check(AICombatDecide.HotbarRoom(plain, -1, -1, 3, 0) == 0 && AICombatDecide.HotbarRoom(plain, 0, -1, 3, 0) == 9,
            "slot: prefer (the broken one's slot) first - but never when it is the kept slot");
        var sameId = new List<CombatArm> { W(0, "IronSword", 132, broken: true, current: true), W(17, "IronSword", 132) };
        int sk = AICombatDecide.PickWeapon(sameId, 510, me, noRed, P, out why);
        Program.Check(sk == 1 && sameId[sk].Slot == 17 && AICombatDecide.HotbarRoom(Bar(Sl(arm: true, broken: true)), -1, -1, 0, 0) == 0,
            "same id: the pick names bag SLOT 17 (not the first IronSword, the broken slot 0) and it goes into the broken one's slot 0");
        Program.Check(AICombatDecide.WeaponCheck(12, false, false, false, false, false) == "bag" && AICombatDecide.WeaponCheck(3, false, true, false, true, false) == "broken" && AICombatDecide.WeaponCheck(3, false, false, false, true, false) == "gone"
            && AICombatDecide.WeaponCheck(3, false, true, false, false, false) == null && AICombatDecide.WeaponCheck(3, true, false, true, true, false) == "target" && AICombatDecide.WeaponCheck(3, true, false, true, false, false) == null
            && AICombatDecide.WeaponCheck(-1, false, false, false, true, false) == "none" && AICombatDecide.WeaponCheck(3, true, false, false, true, false) == null,
            "weapon look: bag at once; broken / gone / target / none only RuleSeconds after the last look; nothing when the held weapon is fine");
        Program.Check(AICombatDecide.WeaponCheck(12, false, false, true, true, true) == null && AICombatDecide.WeaponCheck(3, false, true, true, true, true) == null,
            "S3 weapon look: nothing while an eat runs (the food just moved is not pushed out again)");
        Program.Check(AICombatDecide.EatProgress(true, 0.1f, P) == CombatEatStep.Eaten && AICombatDecide.EatProgress(false, 2.9f, P) == CombatEatStep.Hold && AICombatDecide.EatProgress(false, 3.1f, P) == CombatEatStep.GiveUp && AICombatDecide.EatProgress(true, 5f, P) == CombatEatStep.Eaten,
            "eat step: eaten when the count dropped (even late), give up after 3 s, else hold");
        Program.Check(AICombatDecide.CountsAsSwing(0, 0, false) && !AICombatDecide.CountsAsSwing(9, 0, false) && !AICombatDecide.CountsAsSwing(0, 0, true) && !AICombatDecide.CountsAsSwing(0, -1, false),
            "S1 swing: a timer start counts as my swing only with the weapon slot in the hand and no eat (the eat itself, the food in the hand: no)");
        {
            string kitW = Code(Src("AICombatScriptSkill.Kit.cs")), skillW = Code(Src("AICombatScriptSkill.cs")), armsW = Code(Src("AICombatArms.cs"));
            Program.Check(kitW.Contains("AICombatDecide.WeaponCheck(s, isArm, broken, targetChanged, now - _armAt >= P.RuleSeconds, _ceStage == 1, replaced)") && kitW.Contains("AICombatDecide.EatProgress(") && kitW.Contains("!AICombatDecide.CountsAsSwing(AIBody.HeldHotbarSlot(server.EntityManager, player), _st.MeleeSlot, false)) _ceSeq0 = AIMotion.SwingSeq;")
                && skillW.Contains("AICombatDecide.CountsAsSwing(heldSlot, _slot, eat.Active || _ceStage == 1)") && armsW.Contains("int hot = AICombatDecide.HotbarRoom(bar, keep, keep2, held, prefer);"),
                "검수 반영 wiring: the body uses the Core decisions (weapon look, eat step, my swing, the slot choice)");
        }
        // ---- the hook: no melee weapon and no way to run → taken in Hold (never released to decider)
        {
            var st = new CombatScriptState(3);
            var ob = new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Melee1, NoMelee = true, Pass = true, Flee = false, PassWhy = "x" };
            var i = new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Now = 0f, Candidate = true };
            var o = AICombatScript.Hook(i, st, P, _ => ob, () => true, () => false);
            Program.Check(o.Start && !st.Released && st.HoldNoStrike && st.PassAnswer == CombatHandAnswer.Hold, "hook: no melee weapon / tool (hotbar and bag) and not running — taken in Hold without decider release");
            st.BeginFight(2, 1f);
            Program.Check(st.WeaponSwaps == 0 && st.Eats == 0, "state: a new fight clears the swaps and the eats");
        }

        // ---- wiring (the product's source)
        string skill = Code(Src("AICombatScriptSkill.cs")), kit = Code(Src("AICombatScriptSkill.Kit.cs")), arms = Code(Src("AICombatArms.cs")), flee = Code(Src("AICombatScriptSkill.Flee.cs")), hook = Code(Src("AIBrain.CombatScript.cs")), rules = Code(Src("AICombatRules.cs")), sense = Code(Src("AICombatSense.cs"));
        int iKeep = skill.IndexOf("string noArm = _st.Ranged ? KeepRanged(server, player, sense, target, now) : KeepWeapon(server, player, target, now);"), iEsc = skill.IndexOf("var call = AICombatRules.Escape(server, player, target, sense, _st, now);"), iEat = skill.IndexOf("var eat = EatStep(server, player, sense, target, now);"), iStep = skill.IndexOf("var o = AICombatBody.Step(bin, _body, P);");
        Program.Check(iKeep > 0 && iEsc > iKeep && iEat > iEsc && iStep > iEat, "fight wiring: the weapon is kept before the escape rows (a spare never meets 'weapon-broken'), the eat after them, the body steps after both");
        Program.Check(skill.Contains("bool handReady = !eat.Active && _slot >= 0 && _slot < 10 && AIBody.HeldHotbarSlot(em, player) == _slot;") && skill.Contains("bi.primary = o.Primary && !eat.Active && !missRepos;") && skill.Contains("bi.secondary = eat.Active && eat.Secondary;") && skill.Contains("if (eat.Active) bi.slot = eat.Slot; else if (_slot >= 0 && _slot < 10) bi.slot = _slot;"),
            "fight wiring: while eating the hand holds the food, the secondary from the frame it is in the hand, no primary; the body still steps (dodge)");
        Program.Check(skill.Contains("if (noArm != null) return Leave(server, player, sense, target, \"무기 — \" + noArm, now);"), "fight wiring: a weapon the body cannot hold at all leaves through the one Leave (not for health: runs away, or lets go)");
        Program.Check(kit.Contains("int prefer = (why == \"broken\" || why == \"gone\") && s >= 0 && s < 10 ? s : -1;") && kit.Contains("AICombatArms.ToHotbar(server, player, k, prefer >= 0 ? -1 : s, prefer, out swap, _st.RangedSlot);") && kit.Contains("if (before >= 0) _st.WeaponSwaps++;") && kit.Contains("private void NewWeapon() { _st.MyHitSum = 0; _st.MyHitN = 0; _st.PerSwingSeen = 0; }"),
            "weapon wiring: a spare from the bag takes the broken one's hotbar slot; a swap is counted and the old weapon's seen swings go");
        Program.Check(kit.Contains("_ceSlot = AICombatArms.ToHotbar(server, player, slot, _st.WeaponSlot, -1, out swap, _st.Ranged ? _st.MeleeSlot : _st.RangedSlot);") && kit.Contains("eo.Secondary = inHand;") && kit.Contains("AICombatDecide.EatProgress(CountOf(server, player, _ceId) < _ceCount0, now - _ceAt, P)")
            && kit.Contains("AIVitals.NoteAte(eatenId, now, wasInstant); AIExperience.Ate(server, player, eatenId, eatenVar);") && kit.Contains("AIVitals.ScheduleEatHealthCheck(eatenId, eatenHp0, true,") && kit.Contains("var c = AICombatDecide.EatRule(f, P);"),
            "eat wiring: food into hand, secondary held, count drop returns immediately to stage 0; NoteAte(..., wasInstant) / AIExperience.Ate / ScheduleEatHealthCheck; decided by EatRule");
        Program.Check(kit.Contains("COMBAT-MEASURE eatlock") && kit.Contains("if (AIMotion.SwingSeq != _ceSeq0)") && skill.Contains("EatLock(server, player, o, handReady, swingLeft, swingLen, now);"), "eat wiring: the attack lockout after an eat is measured (first press / first swing / the swing timer) — one line per eat");
        Program.Check(kit.Contains("int k = AICombatDecide.PickFoodOrPotion(list, hp, max, f.Missing, P, out f.PotionWhy, () => AICombatArms.HealBuffLeft(server, player, new CombatFood { HealsOverTime = true }, now), oneHit, dotNow);") && kit.Contains("f.BuffLeft = AICombatArms.HealBuffLeft(server, player, food, now);") && kit.Contains("f.Missing = Math.Max(0, max - hp);") && arms.Contains("now - r.at >= CombatScriptParams.Default.BuffReadSeconds") && arms.Contains("_running[who] = r = (now, AIItems.RunningConditions(server, player));"),
            "buff wiring: the running conditions are read only when the buff can matter, at most every BuffReadSeconds per member");
        Program.Check(flee.Contains("WithFleeEat(") && flee.Contains("PauseEatForDoor(now)") && flee.Contains("if (_st.WeaponSlot >= 0 && _st.WeaponSlot < 10) bi.slot = _st.WeaponSlot;"),
            "flee wiring: walking eat allowed during flee with InDoorStep yield/pause; a pick still in the bag is never a hand slot");
        Program.Check(hook.Contains("run.St.MeleeSlot = AICombatArms.PickAtTake(server, player, run.Held, run.St, now, out run.WeaponName);") && hook.Contains("weaponSwaps={st.WeaponSwaps} eats={st.Eats}") && rules.Contains(": AICombatArms.Spare(server, player, st.MeleeSlot);"),
            "hook / rules wiring: the pick at the take, the round line's swaps / eats, the escape row's spare over hotbar and bag, the count for the eat rows");
        Program.Check(!sense.Contains("public static int MeleeSlot(") && !sense.Contains("public static bool OtherArms("), "the hotbar-only pick and check of 1b-2 / 2a-2 are gone (one place: S/AICombatArms.cs)");
        var callers = new List<string>();
        foreach (var f in System.IO.Directory.GetFiles(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", System.IO.SearchOption.AllDirectories))
            if (System.Text.RegularExpressions.Regex.IsMatch(Code(System.IO.File.ReadAllText(f).Replace("\r\n", "\n")), @"AICombatArms\.[A-Z]")) callers.Add(System.IO.Path.GetFileName(f));
        callers.Sort(StringComparer.Ordinal);
        string reinforce = Code(Src("AIMaintenance.Reinforce.cs"));
        Program.Check(string.Join(",", callers) == "AIBrain.CombatScript.cs,AIBrain.StepScript.cs,AICombatBossRead.cs,AICombatRules.cs,AICombatScriptSkill.Boss.cs,AICombatScriptSkill.BossHoe.cs,AICombatScriptSkill.GuardApproach.cs,AICombatScriptSkill.Kit.cs,AICombatScriptSkill.Many.cs,AICombatScriptSkill.Shoot.cs,AICombatScriptSkill.cs,AIGearCalcFacts.cs,AIGearSets.cs,AIMaintenance.Reinforce.cs,AIPlanner.LowHp.cs,AIVitals.Facts.cs", "wiring: only the combat script's own files call AICombatArms (switch off: never reached) — and the step scripts' R3 (체력 먹기 2026-11-25) and low_hp (AIPlanner.LowHp.cs, also with the switch off), which read only the food heal numbers, and the gear a reinforcement of all takes (AIMaintenance.Reinforce.cs), which reads only the two quiet picks, and the gear sets (AIGearSets.cs), which count the unbroken ones of a weapon, and the gear calculator (AIGearCalcFacts.cs), which reads the ranged weapon the body picks and those it can shoot, and AIVitals.Facts.cs, which reads only the shared healing potion cooldown: " + string.Join(",", callers));
        Program.Check(System.Text.RegularExpressions.Regex.Matches(reinforce, @"AICombatArms\.").Count == 2 && reinforce.Contains("AICombatArms.Pick(") && reinforce.Contains("AICombatArms.PickRangedQuiet("), "wiring: the reinforcement's targets call the two picks that change and log nothing");
        string gearCalc = Code(Src("AIGearCalcFacts.cs"));
        Program.Check(System.Text.RegularExpressions.Regex.Matches(gearCalc, @"AICombatArms\.").Count == 2 && gearCalc.Contains("AICombatArms.PickRangedQuiet(") && gearCalc.Contains("AICombatArms.Shootable("), "wiring: the gear calculator calls the quiet ranged pick and the list of the weapons the body can shoot only");
        string gearSets = Code(Src("AIGearSets.cs"));
        Program.Check(System.Text.RegularExpressions.Regex.Matches(gearSets, @"AICombatArms\.").Count == 1 && gearSets.Contains("AICombatArms.SpareCount("), "wiring: the gear sets call the count of the unbroken ones only");
        string vitalsFacts = Code(Src("AIVitals.Facts.cs"));
        Program.Check(System.Text.RegularExpressions.Regex.Matches(vitalsFacts, @"AICombatArms\.").Count == 1 && vitalsFacts.Contains("AICombatArms.HealingPotionCooldownLeft("), "wiring: AIVitals.Facts calls only AICombatArms.HealingPotionCooldownLeft (read only)");
        // 체력 먹기 2026-11-25: the step scripts read only the foods' heal numbers (Foods, HealEffectiveness) — no weapon pick, no hotbar move, no buff cache
        var stepUse = System.Text.RegularExpressions.Regex.Matches(Code(System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.StepScript.cs")).Replace("\r\n", "\n")), @"AICombatArms\.([A-Za-z]+)");
        var stepNames = new SortedSet<string>(StringComparer.Ordinal); foreach (System.Text.RegularExpressions.Match m in stepUse) stepNames.Add(m.Groups[1].Value);
        Program.Check(string.Join(",", stepNames) == "Foods,GameConds,HealEffectiveness", "wiring: the step scripts call only AICombatArms.Foods / GameConds / HealEffectiveness (read only: the foods' heal and effects): " + string.Join(",", stepNames));

        // ---- F6: full-hotbar temporary eat swap & InventoryStamp-verified restore
        {
            CombatSlotItem SlW(bool arm = false, bool weapon = false, bool gear = false)
                => new CombatSlotItem { Arm = arm, Weapon = weapon, Gear = gear };
            var barGear = new List<CombatSlotItem>();
            for (int i = 0; i < 10; i++) barGear.Add(i == 5 ? SlW(gear: true) : i == 8 ? SlW(arm: true) : SlW(arm: true, weapon: true));
            int rGear = AICombatDecide.HotbarTempEatRoom(barGear, 0, 3, 0);
            bool hrUnchanged = AICombatDecide.HotbarRoom(barGear, 0, 3, 0, -1) == -1;
            var barTool = new List<CombatSlotItem>();
            for (int i = 0; i < 10; i++) barTool.Add(i == 7 ? SlW(arm: true) : SlW(arm: true, weapon: true));
            int rTool = AICombatDecide.HotbarTempEatRoom(barTool, 0, 3, 0);
            var barWep = new List<CombatSlotItem>();
            for (int i = 0; i < 10; i++) barWep.Add(SlW(arm: true, weapon: true));
            int rWep = AICombatDecide.HotbarTempEatRoom(barWep, 0, 9, 8);
            int rSkipKept = AICombatDecide.HotbarTempEatRoom(barGear, 5, 8, 9);
            Program.Check(hrUnchanged && rGear == 5 && rTool == 7 && rWep == 7 && rSkipKept == 7,
                $"F6-1 HotbarTempEatRoom priority: HotbarRoom=-1 ({hrUnchanged}), gear={rGear}, tool={rTool}, spareWep={rWep}, skipKept={rSkipKept}");

            var disp = new InventoryStamp(101, 0, 7, 100, 1, false);
            var food = new InventoryStamp(202, 3, 0, 4, 0, true);
            var empty = default(InventoryStamp);
            var wrongAux = new InventoryStamp(101, 0, 8, 100, 1, false);
            var wrongState = new InventoryStamp(101, 0, 7, 99, 1, false);
            var wrongId = new InventoryStamp(102, 0, 7, 100, 1, false);
            var otherHot = new InventoryStamp(303, 0, 0, 1, 0, false);
            bool okRemain = AICombatDecide.TempEatRestoreOk(disp, disp, food, 202, 3, out string w1) && w1 == "ok";
            bool okEmpty = AICombatDecide.TempEatRestoreOk(disp, disp, empty, 202, 3, out string w2) && w2 == "ok";
            bool badAux = !AICombatDecide.TempEatRestoreOk(wrongAux, disp, food, 202, 3, out string w3) && w3 == "bag-mismatch";
            bool badState = !AICombatDecide.TempEatRestoreOk(wrongState, disp, food, 202, 3, out string w4) && w4 == "bag-mismatch";
            bool badId = !AICombatDecide.TempEatRestoreOk(wrongId, disp, food, 202, 3, out string w5) && w5 == "bag-mismatch";
            bool badHot = !AICombatDecide.TempEatRestoreOk(disp, disp, otherHot, 202, 3, out string w6) && w6 == "hot-mismatch";
            int restoreHead = kit.IndexOf("private void RestoreTempEatSlot(World server, Entity player, string why)", StringComparison.Ordinal);
            int restoreEnd = restoreHead >= 0 ? kit.IndexOf("\n    }", restoreHead, StringComparison.Ordinal) : -1;
            string restoreBody = restoreHead >= 0 && restoreEnd > restoreHead ? kit.Substring(restoreHead, restoreEnd - restoreHead) : "";
            int clearIdx = restoreBody.IndexOf("_ceTempSwap = false;", StringComparison.Ordinal);
            int callIdx = restoreBody.IndexOf("AICombatArms.RestoreTempEatSlot(", StringComparison.Ordinal);
            bool idempotentOrder = clearIdx > 0 && callIdx > clearIdx;
            Program.Check(okRemain && okEmpty && badAux && badState && badId && badHot && idempotentOrder,
                $"F6-2 TempEatRestoreOk: remain={okRemain}, empty={okEmpty}, badAux={badAux}, badState={badState}, badId={badId}, badHot={badHot}, idempotentOrder={idempotentOrder}");

            Program.Check(kit.Contains("AICombatArms.ToHotbarTempEat(") && restoreHead > 0
                && kit.Contains("private void DropEat(string why, float now)") && kit.Contains("private void FinishEatConsumed(")
                && kit.Contains("FinishEatConsumed(server, player, sense, target, now, fleeing, \"eaten\", out bool wasInstant);")
                && kit.Contains("FinishEatConsumed(server, player, sense, null, now, fleeing, \"settle\", out _);")
                && kit.Contains("RestoreTempEatSlot(server, player, restoreWhy);")
                && kit.Contains("RestoreTempEatSlot(server, player, \"giveup\");")
                && kit.Contains("RestoreTempEatSlot(server, player, \"down\");")
                && kit.Contains("RestoreTempEatSlot(_ceWorld, _cePlayer, \"drop:\" + why);")
                && skill.Contains("RestoreTempEatSlot(server, player, \"down\");")
                && skill.Contains("RestoreTempEatSlot(server, Entity.Null, \"cleanup\");")
                && arms.Contains("private static List<CombatSlotItem> ReadHotbarSlots(") && arms.Contains("private static void NoteSlotSwap(")
                && arms.Contains("public static int ToHotbarTempEat(") && arms.Contains("public static bool RestoreTempEatSlot("),
                "F6-3 wiring: temp-eat swap and idempotent InventoryStamp restore wired across Kit (incl. down), Skill (Step down + Cleanup), and Arms");
        }

        // ---- Instant potion no-waste-wait bypass, DropEat non-locking, and CanStageToHotbar
        {
            var instAttached = AICombatDecide.EatRule(new CombatEatFacts { HasFood = true, Missing = 60, FoodHeal = 30, SmallestHeal = 30, FoodMed = true, FoodHot = false, Attached = true, Gap = false, GapWhy = "전조 중" }, P);
            var instCharge = AICombatDecide.EatRule(new CombatEatFacts { HasFood = true, Missing = 60, FoodHeal = 30, SmallestHeal = 30, FoodMed = true, FoodHot = false, Attached = false, ChargeDanger = true, ChargeDangerWhy = "돌진 중" }, P);
            var normalAttached = AICombatDecide.EatRule(new CombatEatFacts { HasFood = true, Missing = 60, FoodHeal = 30, SmallestHeal = 30, FoodMed = false, FoodHot = true, Attached = true, Gap = false, GapWhy = "전조 중" }, P);
            var hotMedCharge = AICombatDecide.EatRule(new CombatEatFacts { HasFood = true, Missing = 60, FoodHeal = 30, SmallestHeal = 30, FoodMed = true, FoodHot = true, Attached = false, ChargeDanger = true, ChargeDangerWhy = "돌진 중" }, P);
            Program.Check(instAttached.Eat && instAttached.Rule == "no-waste-potion"
                && instCharge.Eat && instCharge.Rule == "no-waste-potion"
                && !normalAttached.Eat && normalAttached.Wait && normalAttached.Rule == "no-waste-wait"
                && !hotMedCharge.Eat && hotMedCharge.Wait && hotMedCharge.Rule == "no-waste-wait",
                $"EatRule instant potion bypass: attached={instAttached.Rule}, charge={instCharge.Rule}, normal={normalAttached.Rule}, hotMed={hotMedCharge.Rule}");

            int dropStart = kit.IndexOf("private void DropEat(string why, float now)", StringComparison.Ordinal);
            int dropEnd = dropStart >= 0 ? kit.IndexOf("\n    }", dropStart, StringComparison.Ordinal) : -1;
            string dropBody = dropStart >= 0 && dropEnd > dropStart ? kit.Substring(dropStart, dropEnd - dropStart) : "";
            Program.Check(dropBody.Contains("_ceStage = 0;") && dropBody.Contains("_ceRuleAt = now - 99f;")
                && !dropBody.Contains("_ceRetryAt") && !dropBody.Contains("SettleEatenStage1"),
                "DropEat non-locking wiring: resets stage/rule clock without latching _ceRetryAt or settling");

            // CanStageToHotbar read-only room check: 10 tools stageable via HotbarTempEatRoom; protected-only bar yields -1 (HotbarFull)
            var tenTools = new List<CombatSlotItem>();
            for (int i = 0; i < 10; i++) tenTools.Add(new CombatSlotItem { Arm = true });
            bool toolsStageable = AICombatDecide.HotbarRoom(tenTools, 0, 1, 0, -1) >= 0 || AICombatDecide.HotbarTempEatRoom(tenTools, 0, 1, 0) >= 0;
            var allProtected = new List<CombatSlotItem> { new CombatSlotItem { Arm = true, Weapon = true }, new CombatSlotItem { Arm = true, Weapon = true } };
            bool fullBlocked = AICombatDecide.HotbarRoom(allProtected, 0, 1, 0, -1) < 0 && AICombatDecide.HotbarTempEatRoom(allProtected, 0, 1, 0) < 0;
            string bossSrc = Code(Src("AICombatScriptSkill.Boss.cs"));
            Program.Check(toolsStageable && fullBlocked
                && arms.Contains("public static bool CanStageToHotbar(World server, Entity player, int from, int keep, int keep2 = -1)")
                && bossSrc.Contains("AICombatArms.CanStageToHotbar(server, player, _bossFoodsCache[readyPotIdx].Slot, _st.WeaponSlot, otherWeaponSlot)")
                && bossSrc.Contains("BossEmergencyBlockKind.HotbarFull"),
                $"CanStageToHotbar & Boss HotbarFull wiring: toolsStageable={toolsStageable}, fullBlocked={fullBlocked}");
            int hpDrop = bossSrc.IndexOf("myHp < _bossRecoveryCheckHp", StringComparison.Ordinal);
            int eligible = bossSrc.IndexOf("HasReadyInstantPotionAtHp(_bossFoodsCache, myHp, myMaxHp, P, 0f", StringComparison.Ordinal);
            int eatStep = bossSrc.IndexOf("var eat = EatStep(", StringComparison.Ordinal);
            Program.Check(hpDrop >= 0 && eligible > hpDrop && eatStep > eligible
                && bossSrc.Contains("eligibleAtHp && CanStageBossPotion(server, player, cdPotIdx)")
                && bossSrc.Contains("if (finishPotionHold) _ceRuleAt = -99f;")
                && bossSrc.Contains("AbortBossHoe(server, player, \"potion-cd-hold\")"),
                "Boss recovery refreshes on damage and resumes eating on the cooldown boundary");
        }

        {
            var hoe = new InventoryStamp(303, 2, 0, 99, 1, false);
            var borrowed = new InventoryStamp(101, 4, 0, 6, 0, true);
            var changed = new InventoryStamp(101, 4, 0, 5, 0, true);
            var spareHoe = new InventoryStamp(404, 1, 0, 140, 1, false);
            Program.Check(AICombatDecide.TempToolRestoreOk(default, default, hoe, 303, 2, false, out _)
                && !AICombatDecide.TempToolRestoreOk(borrowed, default, hoe, 303, 2, false, out var occupied) && occupied == "bag-occupied"
                && AICombatDecide.TempToolRestoreOk(borrowed, borrowed, hoe, 303, 2, false, out _)
                && !AICombatDecide.TempToolRestoreOk(changed, borrowed, hoe, 303, 2, false, out var bag) && bag == "bag-mismatch"
                && !AICombatDecide.TempToolRestoreOk(borrowed, borrowed, hoe, 303, 1, false, out var hot) && hot == "hot-mismatch"
                && !AICombatDecide.TempToolRestoreOk(default, default, default, 303, 2, false, out _)
                && AICombatDecide.TempToolRestoreOk(borrowed, borrowed, spareHoe, 303, 2, true, out _)
                && !AICombatDecide.TempToolRestoreOk(changed, borrowed, spareHoe, 303, 2, true, out var moved) && moved == "bag-mismatch"
                && !AICombatDecide.TempToolRestoreOk(borrowed, borrowed, spareHoe, 303, 2, false, out var other) && other == "hot-mismatch",
                "F6-3. Restore empty or occupied tool loans only when the bag matches and the hand holds the original or a replacement hoe");
        }
    }
}
