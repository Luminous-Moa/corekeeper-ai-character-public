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
        // s4: no eligible swap target while the full hotbar contains only equipment and tools.
        (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
        for (int i = 0; i < 10; i++) b[i] = Item(ObjectID.CopperHelm);
        b[2] = Item(ObjectID.LaserDrillTool); b[3] = Item(ObjectID.MiningPick); b[20] = Item(ObjectID.CopperSword);
        Check(BodyHands.WeaponSlotForAttack(w, p, out _, out _) == 2 && b[3].objectID == ObjectID.MiningPick && b[20].objectID == ObjectID.CopperSword,
            "s4: the available beam tool and the only real pick stay in the hotbar");
        b[3] = Item(ObjectID.CopperHelm);
        Check(BodyHands.WeaponSlotForAttack(w, p, out _, out _) == 2 && b[2].objectID == ObjectID.LaserDrillTool,
            "s4: the only mining tool stays in the hotbar");
    }
}
