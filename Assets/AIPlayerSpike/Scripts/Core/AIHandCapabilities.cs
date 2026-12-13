using System;

// Holding is an inventory operation available to every actual main-inventory item. An attack still needs a weapon.
// Use the game's type family rather than an allow-list of two historical types or particular item IDs.
public static class AIHandCapabilities
{
    // farmfix R3 (2026-11-14, farmfix-14e2-review.md): a hotbar slot an item may be moved out of to make room (into the bag
    // for an empty hand, or for a weapon from the bag): it holds something, it is not the held one, not a weapon / tool /
    // gear, and not the slot a running skill keeps (FarmSkill's hoe while it hits a RootPlant). keep = -1: none.
    public static bool SwapTargetOk(bool occupied, bool held, bool toolOrGear, bool kept) => occupied && !held && !toolOrGear && !kept;
    // the last hotbar slot (of count, at most 10) ok takes — the search order of AIBody.FreeHand and WeaponSlotForAttack; -1 = none
    public static int LastSwapTarget(int count, Func<int, bool> ok)
    {
        for (int i = Math.Min(9, count - 1); i >= 0; i--) if (ok(i)) return i;
        return -1;
    }
    public static bool IsWeapon(string objectType) => !string.IsNullOrEmpty(objectType) && objectType.EndsWith("Weapon", StringComparison.Ordinal);
    public static bool IsDistanceWeapon(string objectType) => IsWeapon(objectType) && objectType != "MeleeWeapon";
    public static bool IsMiningTool(string objectType) => objectType == "MiningPick" || objectType == "DrillTool" || objectType == "Sledge";
    // V6 (사용자 결정 2026-11-10): the Obliteration Ray (ObjectID LaserDrillTool = 91, MiningIncrease +800) and the
    // Stormbringer (LightningGun = 9135, MiningIncrease +1000) are BeamWeapons that also mine (game data dump 26332184,
    // equip condition 9 = ConditionID.MiningIncrease). Judged by item, not by type: two other BeamWeapons carry a
    // MiningIncrease too (LegendaryStaff 9157 +421, AcidBeam 18802 +18) and are not counted here (not in the decision).
    public static bool IsMiningWeaponId(string objectId) => objectId == "LaserDrillTool" || objectId == "LightningGun";
    // What mines: a mining tool, or one of the mining weapons above.
    public static bool Mines(string objectType, string objectId) => IsMiningTool(objectType) || IsMiningWeaponId(objectId);
    // 가방상자 실기결함 1 (2026-11-10): a beam weapon mines WALLS only. Its ray stops at the first wall tile on its way
    // (BeamTargetUpdateSystem.CheckCollisionWithWalls: TileType.IsWallTile — wall, thinWall, greatWall, ore, ancientCrystal)
    // or at a collider its own collide filter takes, and the hit lands at the beam's end (PlayerController.TryRayCastAttack →
    // TryDealDamageToAnyEntity isBeam). A big root (TileType.bigRoot) is no wall tile: the ray went on over it (the live run:
    // 80 s of LaserDrillTool at a root 1.14 tiles away and no damage; a Mushroom 5 s unhurt while the walls behind gave
    // WallDirtBlock +3). So a root or an object is cut with a mining tool (pick, drill, sledge), never a beam weapon.
    // wall: true for a wall / ore tile, false for a big root or an object.
    public static bool MinesTarget(string objectType, string objectId, bool wall) => wall ? Mines(objectType, objectId) : IsMiningTool(objectType);
    // the fact when the chosen beam weapon does not serve a root / object (the choice stays for walls)
    public static string BeamNotForTarget(string objectId) => $"고른 {objectId}은(는) 광선 무기라 벽만 캠(광선은 벽 칸에서만 멈춰 뿌리·물체를 지나침) — 뿌리·물체는 곡괭이로";
    // 검수 1 F2: the fact when an object (a crate, a crop hit to harvest) is hit with the pick / bare hands instead of the beam weapon
    public static string BeamObjectText(string beam, string hand) => $"광선 무기 {beam}은(는) 물체를 지나쳐 {(string.IsNullOrEmpty(hand) ? "곡괭이" : hand)}(으)로 침";
    // 가방상자 실기결함 1: a root cut that has not cut in this long while swinging in reach ends as failed (the reason is
    // said) instead of going on: the live run continued 20 times after "12초 동안 휘둘러도 안 캐짐".
    public const float RootNoProgressSeconds = 12f;
    public static string RootNoProgressText(string tool, int x, int y) => $"{RootNoProgressSeconds:F0}초 동안 휘둘러도 큰 뿌리 ({x},{y})가 안 캐짐(손 {(string.IsNullOrEmpty(tool) ? "맨손" : tool)}) — 이 손으로는 이 뿌리를 못 캘 수 있음";
    public static string RootNoProgressShape(string tool) => $"#초 동안 휘둘러도 큰 뿌리 (#,#)가 안 캐짐(손 {(string.IsNullOrEmpty(tool) ? "맨손" : tool)}) — 이 손으로는 이 뿌리를 못 캘 수 있음";
    // 검수 1 s2: the no-progress clock of a root cut. It runs only while swinging in reach: leaving reach (pushed back by an
    // enemy, a knock-back) starts it again on return, and a drop of the root's health (hp >= 0 when the game shows a damaged
    // root tile entity; -1 unknown) starts it again too, so a weak pick still cutting a hard root is not stopped.
    public sealed class RootCutClock
    {
        private float _since = -1f;
        private int _hp = -1;
        public bool NoProgress(bool inReach, float now, int hp)
        {
            if (!inReach) { _since = -1f; return false; }
            if (_since < 0f || hp >= 0 && _hp >= 0 && hp < _hp) _since = now;
            if (hp >= 0) _hp = hp;
            return now - _since > RootNoProgressSeconds;
        }
    }
    // A hand item the AI uses as such: a weapon or something that mines (anything else in the hand is "무기 아님").
    public static bool IsHandTool(string objectType, string objectId) => IsWeapon(objectType) || Mines(objectType, objectId);
    // 가방상자 실기3 결함 8 (necklace / shield '손에 들기' before wearing, 3b-noswap: IronBar held into the helm's hotbar slot): what
    // the bag menu offers to hold — a hand tool, or a tool used from the hand (the menu's '도구' kinds); never gear or a material
    public static bool Holdable(string objectType, string objectId)
    {
        if (IsHandTool(objectType, objectId)) return true;
        switch (objectType)
        {
            case "Shovel": case "Hoe": case "PaintTool": case "FishingRod": case "BugNet": case "RoofingTool": case "WaterCan": case "Bucket": case "Seeder": return true;
            default: return false;
        }
    }
    // V6 6: a hotbar slot holding gear (wearable kinds) is never taken to bring a weapon or tool into the hotbar.
    public static bool IsGearKind(string objectType)
    {
        switch (objectType)
        {
            case "Helm": case "BreastArmor": case "PantsArmor": case "Necklace": case "Ring": case "Offhand": case "Bag": case "Lantern": case "Pouch": case "Pet": return true;
            default: return false;
        }
    }
}
