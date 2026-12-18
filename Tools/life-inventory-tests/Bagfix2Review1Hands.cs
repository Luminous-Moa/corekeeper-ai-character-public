// 가방상자 실기결함 검수 1 (2026-11-10): the hands of a beam weapon on the production AIBody hand choices (BodyHands,
// extracted verbatim by ExtractBase.ps1) and the real AIInventory chosen-hand record. F2: a crop / crate is hit with
// ObjectHitSlot (BreakSkill and FarmSkill both); s1: the left-out chosen beam weapon is said; s3: the root / object hand
// (what the candidate build now checks apart from the walls'); s4: the only real pick is kept by the combat wield swap.
using Unity.Entities;
static partial class Program
{
    static void Review1HandCases()
    {
        // a chosen LaserDrillTool (held, V6 3: chosen weapon and chosen pick) with a MiningPick in the hotbar
        var (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
        b[2] = Item(ObjectID.MiningPick); b[6] = Item(ObjectID.LaserDrillTool); Held(w, p, 6, b[6]); HoldDone(w, p, 6);
        int root = BodyHands.HandSlot(w, p, true, out string rootWhat, out string rootSwap, wall: false);
        Check(root == 2 && rootWhat == "MiningPick" && rootSwap.Contains(AIHandCapabilities.BeamNotForTarget("LaserDrillTool")),
            $"검수1 s1: a root takes the pick and the fact says why the chosen LaserDrillTool was not used ({root} {rootWhat} '{rootSwap}')");
        Check(BodyHands.HandSlot(w, p, true, out _, out string wallSwap) == 6 && !wallSwap.Contains("광선"), "검수1 s1: a wall keeps the chosen beam weapon (no beam note)");
        bool rootOk = BodyHands.CanHold(w, p, true, out string rootTool, out _, wall: false), wallOk = BodyHands.CanHold(w, p, true, out string wallTool, out _);
        Check(rootOk && rootTool == "MiningPick" && wallOk && wallTool == "LaserDrillTool",
            $"검수1 tunnel: the route's root damage is priced with the pick (AITunnel.PlannedDamage wall:false asks CanHold: {rootTool}), walls with the beam ({wallTool})");
        // F2: the farm's hit harvest and BreakSkill — the attack weapon is the beam: the pick instead
        Check(BodyHands.WeaponSlotForAttack(w, p, out string attackWhat, out _) == 6 && attackWhat == "LaserDrillTool", "검수1 F2: the attack weapon is the chosen LaserDrillTool (what FarmSkill hit crops with before)");
        int hit = BodyHands.ObjectHitSlot(w, p, out string hitWhat, out string hitSwap, out string beamFact);
        Check(hit == 2 && hitWhat == "MiningPick" && beamFact.Contains("LaserDrillTool") && beamFact.Contains("MiningPick"), $"검수1 F2: a crop / crate is hit with the pick, the fact says so ({hit} {hitWhat} '{beamFact}')");
        Check(BodyHands.CanHitObject(w, p, out string canHitWhat, out _) && canHitWhat == "MiningPick", "검수1 F2: the read-only check names the same hand");
        // a melee weapon chosen: objects are hit with it, no beam fact
        (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
        b[2] = Item(ObjectID.MiningPick); b[5] = Item(ObjectID.CopperSword); b[6] = Item(ObjectID.LaserDrillTool); Held(w, p, 5, b[5]); HoldDone(w, p, 5);
        Check(BodyHands.ObjectHitSlot(w, p, out string swordWhat, out _, out string noBeam) == 5 && swordWhat == "CopperSword" && noBeam == "", "검수1 F2: a chosen melee weapon still hits objects (no change)");
        // 검수 2 n2: the first weapon is a beam weapon in the bag — it is not moved into the hotbar only to be put aside
        (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
        b[2] = Item(ObjectID.MiningPick); b[20] = Item(ObjectID.LaserDrillTool);
        int bagHit = BodyHands.ObjectHitSlot(w, p, out string bagWhat, out string bagSwap, out string bagFact);
        Check(bagHit == 2 && bagWhat == "MiningPick" && b[20].objectID == ObjectID.LaserDrillTool && !bagSwap.Contains("LaserDrillTool from bag") && bagFact.Contains("LaserDrillTool"),
            $"검수2 n2: a bag beam weapon stays in the bag; the object is hit with the pick ({bagHit} {bagWhat} slot20={b[20].objectID} '{bagSwap}')");
        // beam only, an empty hotbar slot: bare hands
        (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
        b[6] = Item(ObjectID.LaserDrillTool); Held(w, p, 6, b[6]); HoldDone(w, p, 6);
        int bare = BodyHands.ObjectHitSlot(w, p, out string bareWhat, out _, out string bareFact);
        Check(bare >= 0 && bare != 6 && b[bare].objectID == ObjectID.None && bareWhat == "맨손" && bareFact.Contains("맨손"), $"검수1 F2: no pick: bare hands, not the beam ({bare} {bareWhat} '{bareFact}')");
        // s3: beam only, hotbar and bag full: walls can be mined, a root / object cannot be — the build leaves those out
        for (int i = 0; i < 40; i++) if (i != 6) b[i] = Item(ObjectID.Wood, 0, 5);
        bool wallYes = BodyHands.CanHold(w, p, true, out _, out _), rootYes = BodyHands.CanHold(w, p, true, out _, out string noRoot, wall: false), objYes = BodyHands.CanHitObject(w, p, out _, out string noBreak);
        Check(wallYes && !rootYes && !objYes && noRoot != "" && noBreak != "",
            $"검수1 s3: beam only with no hand slot to free: walls yes, roots / objects no, with the reason ('{noRoot}')");
        // RangeWeapon (e.g. Bow / StoneScepter) excluded from ObjectHitSlot / CanHitObject: prefers MeleeWeapon, else pick/bare
        (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
        b[0] = Item(ObjectID.Bow); b[2] = Item(ObjectID.MiningPick); b[4] = Item(ObjectID.CopperSword); Held(w, p, 0, b[0]); HoldDone(w, p, 0);
        int bowMelee = BodyHands.ObjectHitSlot(w, p, out string bowMeleeW, out _, out string bowMeleeFact);
        Check(bowMelee == 4 && bowMeleeW == "CopperSword" && bowMeleeFact.Contains("Bow") && bowMeleeFact.Contains("CopperSword")
              && BodyHands.CanHitObject(w, p, out string canBowMelee, out _) && canBowMelee == "CopperSword",
            $"range weapon object hit prefers hotbar melee weapon ({bowMelee} {bowMeleeW} '{bowMeleeFact}')");
        (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
        b[0] = Item(ObjectID.Bow); b[2] = Item(ObjectID.MiningPick); Held(w, p, 0, b[0]); HoldDone(w, p, 0);
        int bowPick = BodyHands.ObjectHitSlot(w, p, out string bowPickW, out _, out string bowPickFact);
        Check(bowPick == 2 && bowPickW == "MiningPick" && bowPickFact.Contains("Bow") && bowPickFact.Contains("MiningPick")
              && BodyHands.CanHitObject(w, p, out string canBowPick, out _) && canBowPick == "MiningPick",
            $"range weapon object hit falls back to pick when no melee weapon ({bowPick} {bowPickW} '{bowPickFact}')");
        (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
        b[0] = Item(ObjectID.Bow); b[15] = Item(ObjectID.CopperSword); Held(w, p, 0, b[0]); HoldDone(w, p, 0);
        bool canBowBag = BodyHands.CanHitObject(w, p, out string canBowBagW, out _);
        int bowBag = BodyHands.ObjectHitSlot(w, p, out string bowBagW, out string bowBagSw, out _);
        Check(canBowBag && canBowBagW == "CopperSword" && bowBag >= 0 && bowBag < 10 && bowBagW == "CopperSword" && bowBagSw.Contains("CopperSword from bag slot 15"),
            $"range weapon object hit swaps bag melee weapon into hotbar (can={canBowBagW} slot={bowBag} sw='{bowBagSw}')");
        // FF-4: broken ranged weapon in bag + 9 gear + 1 empty hotbar slot must NOT swap broken ranged into hotbar; bare hands succeeds
        (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
        for (int i = 0; i < 9; i++) b[i] = Item(ObjectID.CopperHelm);
        b[10] = Item(ObjectID.Bow, 0, state: 0); // broken ranged weapon in bag
        bool canBrkRng = BodyHands.CanHitObject(w, p, out string canBrkRngW, out _);
        int brkRngHit = BodyHands.ObjectHitSlot(w, p, out string brkRngHitW, out string brkRngSwap, out string brkRngFact);
        Check(canBrkRng && canBrkRngW == "맨손" && brkRngHit == 9 && brkRngHitW == "맨손" && brkRngSwap == "" && b[9].objectID == ObjectID.None && b[10].objectID == ObjectID.Bow && brkRngFact.Contains("Bow"),
            $"FF-4 broken bag ranged weapon not swapped into last empty hotbar slot (can={canBrkRng}/{canBrkRngW} hit={brkRngHit}/{brkRngHitW} swap='{brkRngSwap}' s9={b[9].objectID} s10={b[10].objectID})");
        // s4: no eligible swap target while the full hotbar contains only equipment and tools.
        (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
        for (int i = 0; i < 10; i++) b[i] = Item(ObjectID.CopperHelm);
        b[2] = Item(ObjectID.LaserDrillTool); b[3] = Item(ObjectID.MiningPick); b[20] = Item(ObjectID.CopperSword);
        Check(BodyHands.WeaponSlotForAttack(w, p, out _, out _) == 2 && b[3].objectID == ObjectID.MiningPick && b[20].objectID == ObjectID.CopperSword,
            "s4: the available beam tool and the only real pick stay in the hotbar");
        b[3] = Item(ObjectID.CopperHelm);
        Check(BodyHands.WeaponSlotForAttack(w, p, out _, out _) == 2 && b[2].objectID == ObjectID.LaserDrillTool,
            "s4: the only mining tool stays in the hotbar");

        // Dynamic wall efficiency, 1-time bag swap, DPS tie / 0 DPS no-swap, farm keep protection, and SortCarried exclusion
        try
        {
            AIMiningData.TestData.Clear();
            AITunnel.ToolBonus.Clear();
            AIShare.TestSortCarried.Clear();
            AIMiningData.TestData[(ObjectID.MiningPick, 0)] = (42, 0.4f, false);
            AIMiningData.TestData[(ObjectID.MiningPick, 5)] = (417, 0.4f, false);
            AIMiningData.TestData[(ObjectID.Drill, 0)] = (327, 0.2f, false);

            // Stronger bag tool swaps into hotbar once; second call does zero swaps.
            (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
            b[0] = Item(ObjectID.MiningPick, 0); b[15] = Item(ObjectID.Drill, 0); Held(w, p, 0, b[0]);
            int s1 = BodyHands.HandSlot(w, p, true, out string w1, out string sw1, wall: true, wallReduction: 100);
            int s2 = BodyHands.HandSlot(w, p, true, out string w2, out string sw2, wall: true, wallReduction: 100);
            Check(s1 >= 0 && s1 < 10 && w1 == "Drill" && sw1.Contains("swapped Drill from bag slot 15")
                && s2 == s1 && w2 == "Drill" && sw2 == "",
                $"LH-body-1: stronger bag drill swaps once into hotbar and second call does 0 swaps (s1={s1} w1={w1} sw1='{sw1}' s2={s2} sw2='{sw2}')");

            // Exact wall DPS tie (Drill +327/0.2s in hotbar vs Octarine-level MiningPick var5 +417/0.4s in bag at red=257 -> both 450 DPS)
            // and both 0 DPS (red=500): must NOT swap bag item into hotbar.
            (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
            b[0] = Item(ObjectID.Drill, 0); b[15] = Item(ObjectID.MiningPick, 5); Held(w, p, 0, b[0]);
            int tieSlot = BodyHands.HandSlot(w, p, true, out string tieW, out string tieSw, wall: true, wallReduction: 257);
            int zeroSlot = BodyHands.HandSlot(w, p, true, out string zeroW, out string zeroSw, wall: true, wallReduction: 500);
            Check(tieSlot == 0 && tieW == "Drill" && tieSw == "" && zeroSlot == 0 && zeroW == "Drill" && zeroSw == "" && b[15].objectID == ObjectID.MiningPick,
                $"LH-body-2: DPS tie and 0-DPS impenetrable wall keep hotbar tool with zero bag swaps (tie={tieSlot}/{tieSw}, zero={zeroSlot}/{zeroSw})");

            // Farm keep protection: ObjectHitSlot with beam weapon + weak hotbar pick + kept Hoe + full gear hotbar + stronger bag Drill.
            // Must NOT evict kept Hoe slot 3; falls back to existing hotbar MiningPick at slot 2.
            (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
            for (int i = 0; i < 10; i++) b[i] = Item(ObjectID.CopperHelm);
            b[2] = Item(ObjectID.MiningPick, 0); b[3] = Item(ObjectID.Hoe); b[6] = Item(ObjectID.LaserDrillTool); b[20] = Item(ObjectID.Drill, 0);
            Held(w, p, 6, b[6]); HoldDone(w, p, 6);
            int keepHit = BodyHands.ObjectHitSlot(w, p, out string keepW, out string keepSw, out _, keep: 3);
            Check(keepHit == 2 && keepW == "MiningPick" && b[3].objectID == ObjectID.Hoe && b[20].objectID == ObjectID.Drill && !keepSw.Contains("swapped"),
                $"LH-body-3: ObjectHitSlot keep=3 protects farm Hoe slot from stronger bag drill swap (slot={keepHit} w={keepW} slot3={b[3].objectID} sw='{keepSw}')");

            // SortCarried bag drill is ignored by CanHold and HandSlot.
            AIShare.TestSortCarried.Add(ObjectID.Drill);
            (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
            b[0] = Item(ObjectID.MiningPick, 0); b[15] = Item(ObjectID.Drill, 0); Held(w, p, 0, b[0]);
            bool scCan = BodyHands.CanHold(w, p, true, out string scCanW, out _, wall: true, wallReduction: 100);
            int scSlot = BodyHands.HandSlot(w, p, true, out string scW, out string scSw, wall: true, wallReduction: 100);
            Check(scCan && scCanW == "MiningPick" && scSlot == 0 && scW == "MiningPick" && scSw == "" && b[15].objectID == ObjectID.Drill,
                $"LH-body-4: SortCarried bag mining tool is ignored (can={scCanW} slot={scSlot} w={scW} sw='{scSw}')");
            AIShare.TestSortCarried.Clear();

            // The slot of the planned mining tool (CanHoldAt, what AITunnel.PlannedDamage prices): of two picks of one id, the one the
            // choice takes — a weaker variation held and a stronger one in the bag: the bag's slot; the stronger one held: its slot
            (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
            b[0] = Item(ObjectID.MiningPick, 0); b[15] = Item(ObjectID.MiningPick, 5); Held(w, p, 0, b[0]);
            bool v1 = BodyHands.CanHoldAt(w, p, true, out string v1W, out _, out int v1Slot, wall: true);
            (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
            b[0] = Item(ObjectID.MiningPick, 5); b[15] = Item(ObjectID.MiningPick, 0); Held(w, p, 0, b[0]);
            bool v2 = BodyHands.CanHoldAt(w, p, true, out string v2W, out _, out int v2Slot, wall: true);
            Check(v1 && v1W == "MiningPick" && v1Slot == 15 && b[15].variation == 0 && v2 && v2W == "MiningPick" && v2Slot == 0,
                $"LH-body-5: of one id's two variations the planned tool's slot is the stronger one's (bag var5: slot {v1Slot}; held var5: slot {v2Slot})");
            // only a broken pick: its slot is given (the damage reads it as broken: bare hands), the name says it is broken
            (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
            b[2] = Item(ObjectID.MiningPick, 0, state: 0);
            bool br = BodyHands.CanHoldAt(w, p, true, out string brW, out _, out int brSlot, wall: true);
            Check(br && brSlot == 2 && brW.StartsWith("MiningPick(부서짐"), $"LH-body-6: a broken pick only: the slot is the broken pick's ({brSlot} '{brW}')");

            // what AITunnel.PlannedDamage prices (PlannedMiningTool): the item and variation of that slot, held or not, broken, the lasting bonus
            AIBasePlan.TestLasting = 7;
            (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
            b[0] = Item(ObjectID.MiningPick, 0); b[15] = Item(ObjectID.MiningPick, 5); Held(w, p, 0, b[0]);
            bool m1 = BodyHands.PlannedMiningTool(w, p, true, out string m1T, out ObjectID m1Id, out int m1Var, out bool m1Held, out bool m1Br, out int m1L);
            (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
            b[0] = Item(ObjectID.MiningPick, 5); b[15] = Item(ObjectID.MiningPick, 0); Held(w, p, 0, b[0]);
            bool m2 = BodyHands.PlannedMiningTool(w, p, true, out _, out ObjectID m2Id, out int m2Var, out bool m2Held, out bool m2Br, out _);
            (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
            b[2] = Item(ObjectID.MiningPick, 0, state: 0);
            bool m3 = BodyHands.PlannedMiningTool(w, p, true, out _, out ObjectID m3Id, out _, out _, out bool m3Br, out _);
            (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
            bool m4 = BodyHands.PlannedMiningTool(w, p, true, out string m4T, out ObjectID m4Id, out _, out _, out bool m4Br, out int m4L);
            Check(m1 && m1T == "MiningPick" && m1Id == ObjectID.MiningPick && m1Var == 5 && !m1Held && !m1Br && m1L == 7
                  && m2 && m2Id == ObjectID.MiningPick && m2Var == 5 && m2Held && !m2Br
                  && m3 && m3Id == ObjectID.MiningPick && m3Br && m4 && m4T == "맨손" && m4Id == ObjectID.None && !m4Br && m4L == 7,
                $"LH-body-7: the planned tool's item: bag var5 ({m1Id} var {m1Var} held {m1Held} lasting {m1L}); held var5 ({m2Id} var {m2Var} held {m2Held}); a broken pick ({m3Id} broken {m3Br}); none ({m4T} {m4Id})");
            AIBasePlan.TestLasting = 0;
        }
        finally
        {
            AIMiningData.TestData.Clear();
            AITunnel.ToolBonus.Clear();
            AIShare.TestSortCarried.Clear();
        }
    }
}
