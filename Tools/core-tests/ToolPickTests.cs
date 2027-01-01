// TOOLPICK — Core/AIToolPick.cs, AIToolFacts.cs: the best tool of a kind, the blocked step's tool words, and
// the wiring that no tool is prepared by the script any more (a gather step ends blocked, a farm step names the tool it lacks).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

public static class ToolPickTests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal);
        if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int k = b; k < src.Length; k++)
        {
            if (src[k] == '{') depth++;
            else if (src[k] == '}' && --depth == 0) return src.Substring(i, k - i + 1);
        }
        return src.Substring(i);
    }
    static List<(string Item, int Need, int Have)> M(params (string, int, int)[] m) => new List<(string Item, int Need, int Have)>(m);

    public static void Run()
    {
        // 1. the best: the larger Score1, then the larger Score2, then the smaller id
        var opts = new List<ToolOption>
        {
            new ToolOption { Id = "WoodMiningPick", Score1 = 9, Score2 = 72f },
            new ToolOption { Id = "CopperMiningPick", Score1 = 23, Score2 = 107f },
            new ToolOption { Id = "CopperDrill", Score1 = 23, Score2 = 180f },
        };
        int best = AIToolPick.Best(opts);
        Program.Check(best == 2 && AIToolPick.Best(new List<ToolOption>()) == -1
            && AIToolPick.Best(new List<ToolOption> { new ToolOption { Id = "B", Score1 = 1 }, new ToolOption { Id = "A", Score1 = 1 } }) == 1,
            $"TOOLPICK-1 the best is bonus 23 with the larger efficiency ({(best >= 0 ? opts[best].Id : "none")}); none -1; a tie by id");

        var copper = new ToolOption { Id = "CopperMiningPick", Score1 = 42, PlaceWords = "station:CopperWorkbench@4,-7, 기억·화면 밖", Mats = M(("CopperBar", 5, 1), ("Wood", 4, 4)) };
        // 2. weak: the F1 sentence, no 'cannot break with it' tail
        string w2 = AIToolPick.ShortWords("WoodMiningPick", 35, 40, copper, 62, "", "", "", "");
        Program.Check(w2 == "지금 가진 캐는 도구로 못 캠 — 가장 나은 WoodMiningPick(추정 한 번 피해 35)으로도 감소 40인 벽이 줄지 않음; 더 좋은 캐는 도구: 지금 만들 수 있는 가장 좋은 CopperMiningPick(만드는 곳 station:CopperWorkbench@4,-7, 기억·화면 밖) 재료 CopperBar 1/5 모자람 4·Wood 4/4",
            $"TOOLPICK-2 weak tool: {w2}");
        // 3. bare hands, a broken pick and its repair words
        string w3 = AIToolPick.ShortWords("", 20, 26, copper, 62, "", "", "TinMiningPick", "수리: 폐품 조각 3(가방 1·상자 몫 4) · 수리대 station:SalvageAndRepairStation@-80,33 앎");
        Program.Check(w3.StartsWith("지금 가진 캐는 도구로 못 캠 — 가장 나은 맨손(추정 한 번 피해 20)으로도 감소 26인 벽이 줄지 않음; 더 좋은 캐는 도구: ")
            && w3.EndsWith("; 가방의 TinMiningPick은(는) 망가짐(내구도 0) — 수리: 폐품 조각 3(가방 1·상자 몫 4) · 수리대 station:SalvageAndRepairStation@-80,33 앎"),
            $"TOOLPICK-3 bare hands + broken + repair: {w3}");
        // 4. the better one cannot break it either: said, with the known tool's chain
        string w4 = AIToolPick.ShortWords("WoodMiningPick", 35, 80, copper, 62, "TinMiningPick", "TinMiningPick은(는) TinWorkbench에서 만듦(재료 정보 없음)", "", "");
        Program.Check(w4.Contains("— CopperMiningPick(으)로도 못 캠(추정 62 ≤ 감소 80); 아는 것 가운데 가장 좋은 TinMiningPick: TinMiningPick은(는) TinWorkbench에서 만듦(재료 정보 없음)"),
            $"TOOLPICK-4 the better one is not enough: {w4}");
        // 5. nothing better to make: the known one's chain
        string w5 = AIToolPick.ShortWords("WoodMiningPick", 35, 40, null, 0, "TinMiningPick", "TinMiningPick은(는) TinWorkbench에서 만듦(재료 정보 없음)", "", "");
        Program.Check(w5.EndsWith("; 지금 가진 것보다 좋은 캐는 도구를 만들 곳이 없음; 아는 것 가운데 가장 좋은 TinMiningPick: TinMiningPick은(는) TinWorkbench에서 만듦(재료 정보 없음)"),
            $"TOOLPICK-5 nothing better to make: {w5}");
        // 6. a missing hoe: the F2 sentence; none to make with the known one's chain; without the head
        var hoe = new ToolOption { Id = "CopperHoe", Score1 = 2, PlaceWords = "station:CopperWorkbench@4,-7, 기억·화면 밖", Mats = M(("CopperBar", 4, 0)) };
        string m6a = AIToolPick.MissingWords(ToolKind.Hoe, hoe, "", "", "", "");
        string m6b = AIToolPick.MissingWords(ToolKind.Hoe, null, "TinHoe", "TinHoe은(는) TinWorkbench에서 만듦(재료 정보 없음)", "", "");
        string m6c = AIToolPick.MissingWords(ToolKind.Hoe, hoe, "", "", "", "", head: false);
        string m6d = AIToolPick.MissingWords(ToolKind.WaterCan, null, "", "", "WaterCan", "");
        Program.Check(m6a == "괭이 없음 — 지금 만들 수 있는 가장 좋은 괭이: CopperHoe(만드는 곳 station:CopperWorkbench@4,-7, 기억·화면 밖) 재료 CopperBar 0/4 모자람 4"
            && m6b == "괭이 없음 — 만들 곳이 있는 괭이 레시피 없음; 아는 것 가운데 가장 좋은 TinHoe: TinHoe은(는) TinWorkbench에서 만듦(재료 정보 없음)"
            && m6c.StartsWith("지금 만들 수 있는 가장 좋은 괭이: CopperHoe(") && !m6c.Contains("괭이 없음")
            && m6d == "물뿌리개 없음 — 만들 곳이 있는 물뿌리개 레시피 없음; 가방의 WaterCan은(는) 망가짐(내구도 0)",
            $"TOOLPICK-6 missing tool words: '{m6a}' / '{m6b}' / '{m6c}' / '{m6d}'");

        // 7. the words' damage is the build's (the same tool and estimate as the tool-short mark)
        string facts = Src("AIToolFacts.cs");
        var shovel = new ToolOption { Id = "CopperShovel", Score1 = 30, PlaceWords = "station:CopperWorkbench", Mats = M(("CopperBar", 2, 1)) };
        string shovelWords = AIToolPick.MissingWords(ToolKind.Shovel, shovel, "", "", "WoodShovel", "수리대 있음", head: false);
        Program.Check(AIToolPick.KindWord(ToolKind.Shovel) == "삽"
            && AIToolPick.MissingWords(ToolKind.Shovel, null, "", "", "", "") == "삽 없음 — 만들 곳이 있는 삽 레시피 없음"
            && shovelWords == "지금 만들 수 있는 가장 좋은 삽: CopperShovel(만드는 곳 station:CopperWorkbench) 재료 CopperBar 1/2 모자람 1; 가방의 WoodShovel은(는) 망가짐(내구도 0) — 수리대 있음"
            && RoslynRules.HasCall(RoslynRules.FindMethod(RoslynRules.Parse("AIToolFacts.cs"), "Score"), "AIFarmGroundFixRun.ShovelDamage"),
            $"TOOLPICK-6b shovel kind, digging score and craft/repair facts: {shovelWords}");
        string mining = Body(facts, "internal static string MiningShort(");
        Program.Check(mining.Contains("AITunnel.PlannedDamage(server, player, out _, out _, out string tool)") && !mining.Contains("BestMiningFor"),
            "TOOLPICK-7 MiningShort reads the tool and damage through AITunnel.PlannedDamage");
        // 7b. one damage rule for the block and its words: the planned tool's slot (its variation; a broken one is bare hands), a carried
        //     tool and bare hands with the lasting bonus as the held one has it; a tool to make priced the same; no block at apply when
        //     the damage now passes the wall (LH-body-5~7 in life-inventory-tests: the slot of one id's variations, a broken pick; the run
        //     of PlannedDamage itself: merge-search-tests ToolShortCheck)
        string tunnel = Src("AITunnel.cs");
        string planned = Body(tunnel, "public static int PlannedDamage(World server, Entity player, out int eff, out string note, out string tool");
        Program.Check(planned.Contains("AIBody.PlannedMiningTool(server, player, wall, out tool, out ObjectID toolId, out int variation, out bool held, out bool broken, out int lasting)")
            && planned.Contains("if (toolId == ObjectID.None || broken)") && planned.Contains("if (held) return cur;")
            && planned.Contains("DataMiningBonus(server, toolId, variation, out int b)") && planned.Contains("AIHandCapabilities.Gross(AIMiningData.Bare, b, lasting)")
            && planned.Contains("ToolBonus.TryGetValue(toolId, out int measured)") && planned.Contains("AIHandCapabilities.Gross(AIMiningData.Bare, 0, measured)")
            && System.Text.RegularExpressions.Regex.Matches(planned, @"AIHandCapabilities\.Gross\(AIMiningData\.Bare, 0, lasting\)").Count == 2
            && Src("AIBody.cs").Contains("lasting = AIBasePlan.LastingMining(server, player);")
            && mining.Contains("AIHandCapabilities.Gross(AIMiningData.Bare, b.Score1, lasting)") && mining.Contains("Math.Max(haveGross - AIMiningData.Bare - lasting, bestScore)")
            && Body(Src("AIBrain.GatherScript.cs"), "private static void GatherScriptBlocked(").Contains("if (haveGross > _toolShortRed)"),
            "TOOLPICK-7b PlannedDamage prices the planned slot's variation (broken = bare hands) with the lasting bonus, as MiningShort's candidates; no block when the damage now passes");
        // 8. a broken one of the kind is named whatever its level (no filter against the tool held)
        string broken = Body(facts, "static string Broken(");
        Program.Check(broken.Contains("PlayerController.ItemIsBroken(") && !broken.Contains("PlannedDamage") && !broken.Contains("aboveScore1")
            && mining.Contains("Broken(server, player, ToolKind.Mining, out int slot)"),
            "TOOLPICK-8 Broken: the best broken piece of the kind, no filter against the tool held");

        // 13. the build's tool-short reduction is the main goal item's only; the gather facts read it, not the words
        string gather = Src("AIBrain.Candidates.Gather.cs"), exped = Src("AIExpedition.cs"), gs = Src("AIBrain.GatherScript.cs");
        string toolShortLine = Regex.Match(gs, @"f\.ToolShort = [^\n]*").Value;
        Program.Check(gather.Contains("((objMatch && obj == wantedFirst) || (oreMatch && ore == wantedFirst)) && est <= red")
            && gather.Contains("o.ore == wantedFirst && why.Contains(\"도구 부족\")")
            && Body(exped, "public static int ExcludedToolRed(").Contains("q.GoalItemOf(t) == AIGoals.Goal.item.ToString()")
            && toolShortLine.Contains("Goal.kind == GoalKind.Gather && _toolShortRed > 0") && !toolShortLine.Contains("ToolShortText") && !toolShortLine.Contains("ToolShortRule"),
            "TOOLPICK-13 _toolShortRed is the main goal item's; GatherFacts.ToolShort reads it (no words match)");
        // 13b. a failed plan stopped at its search cap gives no tool-short reduction (its walls are not known to be on the way), set before
        //      it is published (the runs: merge-search-tests ToolShortCheck, standalone and shared tree)
        string finish = Body(Src("AITunnel.Job.cs"), "private void FinishSearch(");
        int capReset = finish.IndexOf("if (found == null && allCapped) plan.toolShortRed = 0;", StringComparison.Ordinal);
        Program.Check(capReset > 0 && finish.IndexOf("LastToolShortRed = plan.toolShortRed;", StringComparison.Ordinal) > capReset
            && System.Text.RegularExpressions.Regex.Matches(Src("AITunnel.Job.cs"), @"plan\.toolShortRed = 0;").Count == 1,
            "TOOLPICK-13b no tool-short reduction from a capped search's walls (one reset, before LastToolShortRed is published)");

        // 14. the gather block is classed tool_weak; a tool level rise undoes it
        var run = new ExpRun { outcome = "blocked", cls = AIStepResult.ClsOf(StepWhy.ToolWeak), c1 = new ExpCond { toolLv = 1, hpMax = 100 } };
        var up = ExpResolve.Judge(new List<ExpRun> { run }, new ExpCond { toolLv = 2, hpMax = 100 }, 10, -1, -1, -1, out string whyUp, out _);
        var same = ExpResolve.Judge(new List<ExpRun> { run }, new ExpCond { toolLv = 1, hpMax = 100 }, 10, -1, -1, -1, out string whySame, out _);
        Program.Check(AIStepResult.ClsOf(StepWhy.ToolWeak) == "tool_weak" && up == ExpVerdict.Changed && same == ExpVerdict.Standing,
            $"TOOLPICK-14 StepWhy.ToolWeak → tool_weak; level 1→2 Changed ({whyUp}), 1→1 Standing ({whySame})");

        // 15. the blocked end checks the goal done first (ToolWeak and NothingToDo share the tail)
        string blocked = Body(gs, "private static void GatherScriptBlocked(");
        Program.Check(Regex.IsMatch(blocked, @"AIGoals\.CheckSoon\(\);\s*\n\s*if \(AIGoals\.CheckDone\("),
            "TOOLPICK-15 GatherScriptBlocked checks CheckSoon then CheckDone before EndBlocked");

        // 16. a farm step without its tool: one read a missing tool names it in the block's words and related items (explicit nocan / tool,
        //     auto mode's stall block when the field has that tool's work); the boundary run is execution-tests FarmBoundaryTests 'farm auto …'
        string farm = Src("AIFarm.cs"), farmBrain = Src("AIBrain.FarmScript.cs");
        string missing = Body(farmBrain, "private static void FarmMissingToolFacts(");
        Program.Check(farm.Contains("case \"nocan\": why = \"물뿌리개 없음\"; break;") && !farm.Contains("AIToolFacts.")
            && missing.Contains("hoe = !box.HasHoe && snap.Want > 0; can = !box.HasCan && (snap.dry.Count > 0 || snap.bare.Count > 0 || snap.SeedsAvail);")
            && missing.Contains("AIToolFacts.Missing(server, player, ToolKind.Hoe, out var rh, head: auto)") && missing.Contains("AIToolFacts.Missing(server, player, ToolKind.WaterCan, out var rc, head: auto)")
            && farmBrain.Contains("FarmMissingToolFacts(server, player, f, box, snap, mode);") && System.Text.RegularExpressions.Regex.Matches(farmBrain, @"AIToolFacts\.Missing\(").Count == 2,
            "TOOLPICK-16 farm: a missing hoe / water can is read once, where the block is known (nocan · tool · auto stall), into the words and NeedToolItems");

        // 21. nothing prepares or rebuilds for a tool any more
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var gone = new List<string>();
        foreach (var file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(file);
            foreach (var word in new[] { "NextPickTier", "SelectNextPickTier", "CraftableMiningTiers", "_rebuildingForTool", "HasWorkingPick", "HasUsableWeapon", "public bool Rebuilt" })
                if (Regex.IsMatch(text, @"(?<![A-Za-z0-9_])" + Regex.Escape(word) + @"(?![A-Za-z0-9_])")) gone.Add(Path.GetFileName(file) + ":" + word);
        }
        string prep = Src("AIBrain.Prep.cs");
        if (prep.Contains("ObjectID.WoodMiningPick") || prep.Contains("ObjectID.WoodSword")) gone.Add("AIBrain.Prep.cs: wood pick / sword");
        foreach (var f in new[] { Path.Combine("Core", "AIFarmScript.cs"), "AIFarmFetch.cs", "AIBrain.FarmScript.cs", "AIFarm.cs" })
        {
            string t = Src(f);
            if (t.Contains("\"WoodHoe\"") || t.Contains("\"WaterCan\"") || t.Contains("ObjectID.WoodHoe")) gone.Add(f + ": WoodHoe / WaterCan by name");
        }
        Program.Check(gone.Count == 0, "TOOLPICK-21 no tool preparation, rebuild or farm tool name left: " + string.Join(", ", gone));
    }
}
