using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

// Unit and source-contract checks for dynamic mining-weapon detection, efficiency-based mining slot selection,
// dynamic craftable pick-tier selection, and host Korean item name parsing.
public static class LateHardcodeTests
{
    public static void Run()
    {
        TestMiningWeaponPredicate();
        TestMiningEfficiencySelection();
        TestDynamicPickTierSelection();
        TestHostKoreanItemParsing();
        TestSourceWiring();
    }

    private static void TestMiningWeaponPredicate()
    {
        Program.Check(
            AIHandCapabilities.IsMiningWeaponData("BeamWeapon", 800, false)
            && AIHandCapabilities.IsMiningWeaponData("BeamWeapon", 1000, false)
            && AIHandCapabilities.IsMiningWeaponData("BeamWeapon", 1200, false),
            "LH1a. BeamWeapon with MiningIncrease > 0 and no mana cost is a mining weapon");

        Program.Check(
            !AIHandCapabilities.IsMiningWeaponData("BeamWeapon", 421, true)
            && !AIHandCapabilities.IsMiningWeaponData("BeamWeapon", 18, true)
            && !AIHandCapabilities.IsMiningWeaponData("BeamWeapon", 0, false)
            && !AIHandCapabilities.IsMiningWeaponData("RangeWeapon", 800, false),
            "LH1b. mana-consuming beam weapons, 0-mining beams, and non-beam weapons are excluded");

        try
        {
            AIHandCapabilities.RegisterMiningWeaponCheck(id =>
                id == "FutureBeamDrill" ? true :
                id == "LegendaryStaff" ? false :
                (bool?)null);

            Program.Check(
                AIHandCapabilities.IsMiningWeaponId("FutureBeamDrill")
                && AIHandCapabilities.Mines("BeamWeapon", "FutureBeamDrill")
                && AIHandCapabilities.MinesTarget("BeamWeapon", "FutureBeamDrill", true)
                && !AIHandCapabilities.MinesTarget("BeamWeapon", "FutureBeamDrill", false)
                && !AIHandCapabilities.IsMiningWeaponId("LegendaryStaff")
                && AIHandCapabilities.IsMiningWeaponId("LaserDrillTool"),
                "LH1c. dynamic mining-weapon check supports future items and falls back cleanly on null");
        }
        finally
        {
            AIHandCapabilities.RegisterMiningWeaponCheck(null);
        }
    }

    private static void TestMiningEfficiencySelection()
    {
        // Hotbar order independence: stronger pick in slot 4 beats weaker pick in slot 0 (even if slot 0 is held).
        var picks = new List<MiningToolCandidate>
        {
            new MiningToolCandidate { Slot = 0, MiningBonus = 15, CooldownSec = 0.4f, IsHeld = true, IsBag = false },
            new MiningToolCandidate { Slot = 4, MiningBonus = 735, CooldownSec = 0.4f, IsHeld = false, IsBag = false },
        };
        Program.Check(
            AIHandCapabilities.PickBestMiningSlot(picks, -1) == 4
            && AIHandCapabilities.PickBestMiningSlot(picks, 200) == 4,
            "LH2a. stronger pick in later hotbar slot beats weaker held pick");

        // Wall-specific net DPS vs piercing: DrillToolScarlet (+327, 0.2s) vs OctarineMiningPick (+417, 0.4s).
        var drillVsOctarine = new List<MiningToolCandidate>
        {
            new MiningToolCandidate { Slot = 1, MiningBonus = 327, CooldownSec = 0.2f, IsHeld = false, IsBag = false },
            new MiningToolCandidate { Slot = 2, MiningBonus = 417, CooldownSec = 0.4f, IsHeld = false, IsBag = false },
        };
        // On a reduction=100 wall: Drill net DPS = (347-100)/0.2 = 1235 > Octarine (437-100)/0.4 = 842.5.
        Program.Check(AIHandCapabilities.PickBestMiningSlot(drillVsOctarine, 100) == 1,
            "LH2b. faster drill wins when both tools pierce the target wall");
        // On a reduction=350 wall: Drill net = 0, Octarine net = (437-350)/0.4 = 217.5.
        Program.Check(AIHandCapabilities.PickBestMiningSlot(drillVsOctarine, 350) == 2,
            "LH2c. higher-pierce pick wins when faster drill cannot pierce target wall");
        // General (wallReduction < 0): highest pierce wins so planning never under-estimates wall reachability.
        Program.Check(AIHandCapabilities.PickBestMiningSlot(drillVsOctarine, -1) == 2,
            "LH2d. general mining choice prefers higher mining bonus to preserve piercing tier");

        // Mining beam weapon vs late pick: LightningGun (+1000, 0.2s) beats SolariteMiningPick (+735, 0.4s).
        var beamVsPick = new List<MiningToolCandidate>
        {
            new MiningToolCandidate { Slot = 0, MiningBonus = 735, CooldownSec = 0.4f, IsHeld = true, IsBag = false },
            new MiningToolCandidate { Slot = 5, MiningBonus = 1000, CooldownSec = 0.2f, IsHeld = false, IsBag = false },
        };
        Program.Check(
            AIHandCapabilities.PickBestMiningSlot(beamVsPick, -1) == 5
            && AIHandCapabilities.PickBestMiningSlot(beamVsPick, 600) == 5,
            "LH2e. stronger mining beam weapon beats pick on walls");

        // Exact DPS tie across DIFFERENT bonus/cooldown: held hotbar Drill (+327, 0.2s) vs bag Octarine (+417, 0.4s) at red=257 -> both 450 DPS!
        // Must NOT swap bag item into hotbar.
        var dpsTieDiffTools = new List<MiningToolCandidate>
        {
            new MiningToolCandidate { Slot = 0, MiningBonus = 327, CooldownSec = 0.2f, IsHeld = true, IsBag = false },
            new MiningToolCandidate { Slot = 15, MiningBonus = 417, CooldownSec = 0.4f, IsHeld = false, IsBag = true },
        };
        Program.Check(AIHandCapabilities.PickBestMiningSlot(dpsTieDiffTools, 257) == 0,
            "LH2f. wall DPS tie between different bonus/cooldown tools keeps hotbar/held slot without bag swap");

        // Both 0 DPS (neither pierces reduction=500): must keep hotbar/held slot without swapping bag item.
        Program.Check(AIHandCapabilities.PickBestMiningSlot(dpsTieDiffTools, 500) == 0,
            "LH2g. both 0 DPS on impenetrable wall keeps hotbar/held slot without bag swap");

        // Bag stronger tool beats weaker hotbar tool when net DPS is strictly higher.
        var bagStronger = new List<MiningToolCandidate>
        {
            new MiningToolCandidate { Slot = 0, MiningBonus = 42, CooldownSec = 0.4f, IsHeld = true, IsBag = false },
            new MiningToolCandidate { Slot = 15, MiningBonus = 576, CooldownSec = 0.4f, IsHeld = false, IsBag = true },
        };
        Program.Check(AIHandCapabilities.PickBestMiningSlot(bagStronger, 300) == 15,
            "LH2h. strictly stronger bag tool beats weaker hotbar tool");

        // Invalid cooldowns (NaN, Infinity, non-positive) fall back to DefaultPickCooldownSec (0.4s).
        float expected = (20 + 180) / AIHandCapabilities.DefaultPickCooldownSec;
        Program.Check(
            Math.Abs(AIHandCapabilities.MiningEfficiency(180, float.NaN, -1) - expected) < 0.01f
            && Math.Abs(AIHandCapabilities.MiningEfficiency(180, float.PositiveInfinity, -1) - expected) < 0.01f
            && Math.Abs(AIHandCapabilities.MiningEfficiency(180, float.NegativeInfinity, -1) - expected) < 0.01f
            && Math.Abs(AIHandCapabilities.MiningEfficiency(180, 0f, -1) - expected) < 0.01f
            && Math.Abs(AIHandCapabilities.MiningEfficiency(180, -1f, -1) - expected) < 0.01f,
            "LH2i. NaN, Infinity, and non-positive cooldowns fall back safely to DefaultPickCooldownSec");
    }

    private static void TestDynamicPickTierSelection()
    {
        var tiers = new List<PickTierCandidate>
        {
            new PickTierCandidate { Id = "PandoriumMiningPick", DataBonus = 950 },
            new PickTierCandidate { Id = "WoodMiningPick", DataBonus = 15 },
            new PickTierCandidate { Id = "CopperMiningPick", DataBonus = 42 },
            new PickTierCandidate { Id = "IronMiningPick", DataBonus = 180 },
            new PickTierCandidate { Id = "ScarletMiningPick", DataBonus = 289 },
            new PickTierCandidate { Id = "OctarineMiningPick", DataBonus = 417 },
            new PickTierCandidate { Id = "SolariteMiningPick", DataBonus = 735 },
        };

        // Owned AncientMiningPick (+385, drop-only) facing needRed=420 (20+385=405 <= 420) -> picks Octarine (+417, 437).
        string next1 = AIHandCapabilities.SelectNextPickTier(385, true, 420, tiers, out string note1);
        Program.Check(next1 == "OctarineMiningPick" && note1.Contains("437"),
            $"LH3a. carrying drop-only AncientMiningPick (+385) recommends OctarineMiningPick for red=420 (got {next1}, {note1})");

        // Owned SolariteMiningPick (+735) facing late wall needRed=800 -> picks future PandoriumMiningPick (+950).
        string next2 = AIHandCapabilities.SelectNextPickTier(735, true, 800, tiers, out string note2);
        Program.Check(next2 == "PandoriumMiningPick" && note2.Contains("970"),
            $"LH3b. dynamic tier list recommends post-Solarite craftable pick (got {next2}, {note2})");

        // Owned LightningGun (+1000) facing needRed=800 -> already beats wall, returns empty.
        string next3 = AIHandCapabilities.SelectNextPickTier(1000, true, 800, tiers, out string note3);
        Program.Check(next3 == "" && note3.Contains("1020"),
            $"LH3c. carrying sufficient mining weapon skips pick upgrade (got '{next3}', {note3})");

        // Unowned facing needRed=100 -> skips Wood and Copper, picks Iron (+180=200).
        string next4 = AIHandCapabilities.SelectNextPickTier(-1, false, 100, tiers, out _);
        Program.Check(next4 == "IronMiningPick",
            $"LH3d. no owned pick skips insufficient tiers and picks lowest tier beating needRed (got {next4})");

        // Unknown-bonus (bonus=0) candidate must NOT preempt verified candidate beating needRed, and already-owned ID is skipped.
        var withUnknown = new List<PickTierCandidate>
        {
            new PickTierCandidate { Id = "MysteryPick", DataBonus = 0, HasRemembered = false },
            new PickTierCandidate { Id = "OwnedMysteryPick", DataBonus = 0, HasRemembered = false },
            new PickTierCandidate { Id = "OctarineMiningPick", DataBonus = 417 },
        };
        string next5 = AIHandCapabilities.SelectNextPickTier(200, true, 400, withUnknown, out _, new[] { "OwnedMysteryPick" });
        Program.Check(next5 == "OctarineMiningPick",
            $"LH3e. verified candidate beats unknown bonus=0 candidate (got {next5})");

        // When no verified candidate beats needRed, falls back to unowned unknown candidate (never re-requesting owned ID).
        string next6 = AIHandCapabilities.SelectNextPickTier(200, true, 900, withUnknown, out _, new[] { "OwnedMysteryPick" });
        Program.Check(next6 == "MysteryPick",
            $"LH3f. unknown unowned candidate used only as fallback and owned ID is skipped (got {next6})");

        string next7 = AIHandCapabilities.SelectNextPickTier(200, true, 900, new[] { new PickTierCandidate { Id = "OwnedMysteryPick", DataBonus = 0 } }, out _, new[] { "OwnedMysteryPick" });
        Program.Check(next7 == "",
            $"LH3g. already-owned unknown candidate is not re-requested (got '{next7}')");
    }

    private static void TestHostKoreanItemParsing()
    {
        var exact = new Dictionary<string, List<(string idName, string displayName)>>(StringComparer.OrdinalIgnoreCase)
        {
            ["원기 베리"] = new List<(string, string)> { ("HeartBerry", "원기 베리") },
            ["태양석 광석"] = new List<(string, string)> { ("SolariteOre", "태양석 광석") },
            ["구리 광석"] = new List<(string, string)> { ("CopperOre", "구리 광석") },
            ["구리 곡괭이"] = new List<(string, string)> { ("CopperMiningPick", "구리 곡괭이") },
            ["이끼 블록"] = new List<(string, string)> { ("WallTurfBlock", "이끼 블록"), ("WallMossBlock", "이끼 블록") },
        };
        var compact = new Dictionary<string, List<(string idName, string displayName)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in exact) compact[AIHostItemNames.NormalizeKoreanKey(kv.Key)] = kv.Value;

        Func<string, (bool, string, string)> aliasOrDeclared = s =>
        {
            if (s == "구리") return (true, "CopperOre", "구리 광석");
            if (s == "흙") return (true, "WallDirtBlock", "흙벽 블록");
            if (s == "CopperOre") return (true, "CopperOre", "CopperOre");
            return (false, "", "");
        };
        Func<string, KoreanItemMatch> korean = q => AIHostItemNames.LookupKoreanMap(q, exact, compact);

        // /ai goal 태양석 광석 3 -> SolariteOre, count=3, more
        var p1 = new[] { "/ai", "goal", "태양석", "광석", "3" };
        bool ok1 = AIHostItemNames.TryParseHostItem(p1, 2, aliasOrDeclared, korean, out string id1, out string nm1, out int next1, out string amb1);
        int n1 = 0; string mode1 = "";
        bool cnt1 = ok1 && AIHostItemNames.TryParseCountAndMode(p1, next1, out n1, out mode1, out _);
        Program.Check(ok1 && cnt1 && amb1 == null && id1 == "SolariteOre" && nm1 == "태양석 광석" && next1 == 4 && n1 == 3 && mode1 == AIGoalCount.More,
            $"LH4a. multi-word '/ai goal 태양석 광석 3' resolves SolariteOre x3 (id={id1} next={next1} n={n1})");

        // /ai goal 구리 광석 5 합계 -> CopperOre, count=5, total (does not stop at alias '구리' and swallow '광석')
        var p2 = new[] { "/ai", "goal", "구리", "광석", "5", "합계" };
        bool ok2 = AIHostItemNames.TryParseHostItem(p2, 2, aliasOrDeclared, korean, out string id2, out _, out int next2, out _);
        int n2 = 0; string mode2 = "";
        bool cnt2 = ok2 && AIHostItemNames.TryParseCountAndMode(p2, next2, out n2, out mode2, out _);
        Program.Check(ok2 && cnt2 && id2 == "CopperOre" && next2 == 4 && n2 == 5 && mode2 == AIGoalCount.Total,
            $"LH4b. '/ai goal 구리 광석 5 합계' resolves multi-word before alias and keeps count=5 total (id={id2} next={next2} n={n2} mode={mode2})");

        // /ai goal 만들기 구리 곡괭이 2 -> CopperMiningPick, count=2 (NOT CopperOre x1)
        var p3 = new[] { "/ai", "goal", "만들기", "구리", "곡괭이", "2" };
        bool ok3 = AIHostItemNames.TryParseHostItem(p3, 3, aliasOrDeclared, korean, out string id3, out _, out int next3, out _);
        int n3 = 0; string mode3 = "";
        bool cnt3 = ok3 && AIHostItemNames.TryParseCountAndMode(p3, next3, out n3, out mode3, out _);
        Program.Check(ok3 && cnt3 && id3 == "CopperMiningPick" && next3 == 5 && n3 == 2 && mode3 == AIGoalCount.More,
            $"LH4c. '/ai goal 만들기 구리 곡괭이 2' resolves CopperMiningPick x2 (id={id3} next={next3} n={n3})");

        // /ai goal 구리 없는단어 -> rejected by trailing arg validation (never silently count=1)
        var p4 = new[] { "/ai", "goal", "구리", "없는단어" };
        bool ok4 = AIHostItemNames.TryParseHostItem(p4, 2, aliasOrDeclared, korean, out _, out _, out int next4, out _);
        string err4 = null;
        bool cnt4 = ok4 && AIHostItemNames.TryParseCountAndMode(p4, next4, out _, out _, out err4);
        Program.Check(ok4 && !cnt4 && !string.IsNullOrEmpty(err4),
            "LH4d. unrecognized trailing word after alias is rejected instead of silently defaulting to count=1");

        // Homonym '/ai goal 이끼 블록 2' -> rejected with ambiguous error naming both ObjectIDs
        var p5 = new[] { "/ai", "goal", "이끼", "블록", "2" };
        bool ok5 = AIHostItemNames.TryParseHostItem(p5, 2, aliasOrDeclared, korean, out _, out _, out _, out string amb5);
        Program.Check(!ok5 && amb5 != null && amb5.Contains("WallTurfBlock") && amb5.Contains("WallMossBlock"),
            $"LH4e. homonym '이끼 블록' is rejected with candidate ObjectIDs ('{amb5}')");

        // Space-stripped single-token lookup still works
        var p6 = new[] { "/ai", "goal", "원기베리", "4개" };
        bool ok6 = AIHostItemNames.TryParseHostItem(p6, 2, aliasOrDeclared, korean, out string id6, out string nm6, out int next6, out _);
        int n6 = 0;
        bool cnt6 = ok6 && AIHostItemNames.TryParseCountAndMode(p6, next6, out n6, out _, out _);
        Program.Check(ok6 && cnt6 && id6 == "HeartBerry" && nm6 == "원기 베리" && n6 == 4,
            "LH4f. space-stripped single-token Korean name '원기베리 4개' resolves cleanly");
    }

    private static void TestSourceWiring()
    {
        string scripts = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts");
        string prep = File.ReadAllText(Path.Combine(scripts, "AIBrain.Prep.cs"));
        string mine = File.ReadAllText(Path.Combine(scripts, "AIMineSkill.cs"));
        string goals = File.ReadAllText(Path.Combine(scripts, "AIGoals.cs"));
        string body = File.ReadAllText(Path.Combine(scripts, "AIBody.cs"));
        string arms = File.ReadAllText(Path.Combine(scripts, "AICombatArms.cs"));
        string mod = File.ReadAllText(Path.Combine(scripts, "AIPlayerSpikeMod.cs"));
        string caps = File.ReadAllText(Path.Combine(scripts, "Core", "AIHandCapabilities.cs"));

        Program.Check(!prep.Contains("PickTiers =") && prep.Contains("CraftableMiningTiers") && prep.Contains("SelectNextPickTier")
            && prep.Contains("AIShare.SortCarried(buf, it.objectID)") && prep.Contains("ownedIds"),
            "LH5a. AIBrain.Prep.cs removes PickTiers, skips SortCarried, and passes ownedIds to SelectNextPickTier");

        Program.Check(Regex.IsMatch(mine, @"AIBody\.HandSlot\([^\n;]*wallReduction:\s*_reduction")
            && Regex.IsMatch(mine, @"AIBody\.CanHold\([^\n;]*wallReduction:\s*_reduction"),
            "LH5b. AIMineSkill.cs passes wallReduction: _reduction to both AIBody.HandSlot and AIBody.CanHold");

        int tryItemStart = goals.IndexOf("private static bool TryItem(", StringComparison.Ordinal);
        string tryItemBody = tryItemStart >= 0 ? goals.Substring(tryItemStart, Math.Min(700, goals.Length - tryItemStart)) : "";
        Program.Check(!caps.Contains("RegisterKoreanItemLookup")
            && !tryItemBody.Contains("HostKoreanItemLookup") && !tryItemBody.Contains("AIHostItemNames")
            && goals.Contains("TryHostItem(parts,"),
            "LH5c. Korean item lookup is isolated to host /ai goal parsing; Core/AIHandCapabilities and TryItemPublic stay pure");

        Program.Check(Regex.IsMatch(body, @"HandSlot\(server,\s*player,\s*true,\s*out\s+what,\s*out\s+string\s+pickSwap,\s*wall:\s*false,\s*keep:\s*keep\)")
            && body.Contains("HotbarRoom(EntityManager em, Entity player, DynamicBuffer<ContainedObjectsBuffer> buf, int keep = -1)")
            && arms.Contains("if (AIShare.SortCarried(buf, it.objectID)) continue;"),
            "LH5d. ObjectHitSlot propagates keep to HandSlot/HotbarRoom and AICombatArms.PeekPick skips SortCarried");

        Program.Check(mod.Contains("RegisterMiningWeaponCheck(AIMiningData.TryCheckMiningWeapon)")
            && mod.Contains("ExtraDataMiningBonus = AIMiningData.DataMiningBonus")
            && mod.Contains("AIGoals.HostKoreanItemLookup = AIKoreanItems.Lookup")
            && mod.Contains("RegisterMiningWeaponCheck(null)")
            && mod.Contains("ExtraDataMiningBonus = null")
            && mod.Contains("AIGoals.HostKoreanItemLookup = null"),
            "LH5e. AIPlayerSpikeMod.cs wires all 3 hooks in EarlyInit and clears them in Shutdown");
    }
}
