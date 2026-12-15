using System;
using System.Collections.Generic;

public struct MiningToolCandidate
{
    public int Slot;
    public int MiningBonus;
    public float CooldownSec;
    public bool IsHeld;
    public bool IsBag;
}

public struct PickTierCandidate
{
    public string Id;
    public int DataBonus;
    public int RememberedBonus;
    public bool HasRemembered;
}

// Holding is an inventory operation available to every actual main-inventory item. An attack still needs a weapon.
// Use the game's type family rather than an allow-list of two historical types or particular item IDs.
public static class AIHandCapabilities
{
    public const float DefaultPickCooldownSec = 0.4f;
    private static Func<string, bool?> _miningWeaponCheck;

    public static void RegisterMiningWeaponCheck(Func<string, bool?> check) => _miningWeaponCheck = check;

    public static bool SwapTargetOk(bool occupied, bool held, bool toolOrGear, bool kept) => occupied && !held && !toolOrGear && !kept;
    public static int LastSwapTarget(int count, Func<int, bool> ok)
    {
        for (int i = Math.Min(9, count - 1); i >= 0; i--) if (ok(i)) return i;
        return -1;
    }
    public static bool IsWeapon(string objectType) => !string.IsNullOrEmpty(objectType) && objectType.EndsWith("Weapon", StringComparison.Ordinal);
    public static bool IsDistanceWeapon(string objectType) => IsWeapon(objectType) && objectType != "MeleeWeapon";
    public static bool IsMiningTool(string objectType) => objectType == "MiningPick" || objectType == "DrillTool" || objectType == "Sledge";

    // A beam weapon counts as a mining weapon when it grants MiningIncrease and does not consume mana.
    public static bool IsMiningWeaponData(string objectType, int miningIncrease, bool consumesMana)
        => objectType == "BeamWeapon" && miningIncrease > 0 && !consumesMana;

    public static bool IsMiningWeaponId(string objectId)
    {
        if (string.IsNullOrEmpty(objectId)) return false;
        var check = _miningWeaponCheck;
        if (check != null)
        {
            bool? res = check(objectId);
            if (res.HasValue) return res.Value;
        }
        return objectId == "LaserDrillTool" || objectId == "LightningGun";
    }

    public static bool Mines(string objectType, string objectId) => IsMiningTool(objectType) || IsMiningWeaponId(objectId);

    // A beam weapon stops on wall tiles only and passes over big roots and objects.
    public static bool MinesTarget(string objectType, string objectId, bool wall) => wall ? Mines(objectType, objectId) : IsMiningTool(objectType);

    // Wall-breaking efficiency (damage per second). When wallReduction >= 0, uses net damage above reduction.
    public static float MiningEfficiency(int miningBonus, float cooldownSec, int wallReduction = -1)
    {
        int gross = 20 + Math.Max(0, miningBonus);
        float cd = !float.IsNaN(cooldownSec) && !float.IsInfinity(cooldownSec) && cooldownSec > 0.05f
            ? cooldownSec
            : DefaultPickCooldownSec;
        if (wallReduction >= 0)
        {
            int net = gross - wallReduction;
            return net > 0 ? net / cd : 0f;
        }
        return gross / cd;
    }

    // Compares two mining tool candidates without list allocation.
    public static bool IsBetterMining(in MiningToolCandidate cur, in MiningToolCandidate best, int wallReduction = -1)
    {
        float curEff = MiningEfficiency(cur.MiningBonus, cur.CooldownSec, wallReduction);
        float bestEff = MiningEfficiency(best.MiningBonus, best.CooldownSec, wallReduction);
        return IsBetterMiningCandidate(cur, curEff, best, bestEff, wallReduction);
    }

    // Picks the best mining slot: net wall DPS when wallReduction >= 0, else highest mining bonus then gross DPS.
    public static int PickBestMiningSlot(IReadOnlyList<MiningToolCandidate> cands, int wallReduction = -1)
    {
        if (cands == null || cands.Count == 0) return -1;
        MiningToolCandidate best = cands[0];
        float bestEff = MiningEfficiency(best.MiningBonus, best.CooldownSec, wallReduction);
        for (int i = 1; i < cands.Count; i++)
        {
            var cur = cands[i];
            float curEff = MiningEfficiency(cur.MiningBonus, cur.CooldownSec, wallReduction);
            if (IsBetterMiningCandidate(cur, curEff, best, bestEff, wallReduction))
            {
                best = cur;
                bestEff = curEff;
            }
        }
        return best.Slot;
    }

    private static bool IsBetterMiningCandidate(MiningToolCandidate a, float aEff, MiningToolCandidate b, float bEff, int wallReduction)
    {
        const float eps = 0.01f;
        if (wallReduction >= 0)
        {
            if (Math.Abs(aEff - bEff) > eps) return aEff > bEff;
        }
        else
        {
            if (a.MiningBonus != b.MiningBonus) return a.MiningBonus > b.MiningBonus;
            if (Math.Abs(aEff - bEff) > eps) return aEff > bEff;
        }
        if (a.IsBag != b.IsBag) return !a.IsBag;
        if (a.IsHeld != b.IsHeld) return a.IsHeld;
        return a.Slot < b.Slot;
    }

    // Selects the lowest craftable mining tool stronger than bestOwnedBonus that beats needRed.
    // Verified candidates (known bonus > 0) are evaluated before unknown-bonus candidates, and already-owned IDs are skipped.
    public static string SelectNextPickTier(
        int bestOwnedBonus,
        bool hasOwnedTool,
        int needRed,
        IReadOnlyList<PickTierCandidate> craftableTiers,
        out string note,
        IReadOnlyCollection<string> ownedIds = null)
    {
        note = "";
        if (hasOwnedTool && 20 + bestOwnedBonus > needRed)
        {
            note = $"추정 피해 {20 + bestOwnedBonus} > 감소 {needRed}";
            return "";
        }
        if (craftableTiers == null || craftableTiers.Count == 0) return "";
        var sorted = new List<PickTierCandidate>(craftableTiers.Count);
        for (int i = 0; i < craftableTiers.Count; i++)
            if (!string.IsNullOrEmpty(craftableTiers[i].Id)) sorted.Add(craftableTiers[i]);
        sorted.Sort((x, y) =>
        {
            int bx = x.HasRemembered ? x.RememberedBonus : x.DataBonus;
            int by = y.HasRemembered ? y.RememberedBonus : y.DataBonus;
            int cmp = bx.CompareTo(by);
            return cmp != 0 ? cmp : string.CompareOrdinal(x.Id, y.Id);
        });
        HashSet<string> ownedSet = null;
        if (ownedIds != null && ownedIds.Count > 0) ownedSet = new HashSet<string>(ownedIds, StringComparer.Ordinal);

        string unknownFallback = "";
        for (int i = 0; i < sorted.Count; i++)
        {
            var t = sorted[i];
            if (ownedSet != null && ownedSet.Contains(t.Id)) continue;
            int bonus = t.HasRemembered ? t.RememberedBonus : t.DataBonus;
            if (!t.HasRemembered && bonus <= 0)
            {
                if (unknownFallback.Length == 0) unknownFallback = t.Id;
                continue;
            }
            if (hasOwnedTool && bonus <= bestOwnedBonus) continue;
            if (20 + bonus > needRed)
            {
                note = $"{t.Id} {(t.HasRemembered ? "기억한" : "게임 자료")} 추정 피해 {20 + bonus} > 감소 {needRed}";
                return t.Id;
            }
            note += $"{t.Id}(추정 {20 + bonus})는 모자람; ";
        }
        if (unknownFallback.Length > 0)
        {
            note += $"{unknownFallback}는 들어 본 적이 없어 피해 모름";
            return unknownFallback;
        }
        return "";
    }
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
