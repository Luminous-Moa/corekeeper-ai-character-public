// unusedfix-8b (2026-11-20): the gear judgement words the LLM reads.
//   1 tidy_ask.how's gear sentence (AIBagTidy.HowGear; review-gear-judgement.md 5장 1): keep = as it is (no '내가 씀' — a chest piece's keep
//     read as 'mine' made the models answer share for chest pieces); a chest piece: keep = stays, unused = [안 씀], share = keep
//   2 no judging rule and no negative form (사용자 2026-11-20: the unused rule of 5장 2 taken out — the LLM judges from the facts)
//   3 every piece of a kind in its line (사용자 결정 2026-11-20); only a line past 10,000 chars (a safety cap) is cut, said "(비교 조각 n개 줄임)"
//   4 a kind with neither a value nor an effect (ShamanBossCrystalShard): its use from the knowledge graph ("말루가즈 소환 우상 재료");
//     none known: '용도 정보 없음 — 모르면 keep', not '효과 없음' (5장 4)
//   W the effects in the knowledge graph's words (사용자 결정: AIGearWords over Core/AIGearKgData.cs, made by Tools/knowledge/gear-words.mjs):
//     "{IncreasedMaxHealth+25,AllDamageIncrease+72}" → "{최대 체력 +25, 피해 +7.2%}" — the same strings Tools/knowledge/test/gear-words.test.mjs
//     gets from kg.mjs condText; hide, same, dev, noSign; a condition the graph lacks (or no table at all): the raw id+value
//   S the set tag ("[철제 세트]") and the repair sentence (r:gear-broken · r:repair-scrap) in the how
// The words are written out here (not read from the constants) so the checks fail on the old text.
using System;
using System.Collections.Generic;
using System.Linq;

public static class UnusedFix8bTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "UF8B " + what);
    static GearPiece P(string item, string kind, int value, GearAt at, string owner, int slot, int amount = 100, int max = 100, params string[] eff)
        => new GearPiece { Item = item, Kind = kind, Value = value, ValueWord = value < 0 ? "" : kind == "MiningPick" ? "캐기" : "방어", At = at, Owner = owner, Slot = slot, Amount = amount, Max = max, Effects = eff.ToList() };

    public static void Run()
    {
        // ---- 1 · 2 the gear rule lives in brief.md (- state.world.bag_storable:), positive form, no judging rule, no prose in report code
        string brief = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")).Replace("\r\n", "\n");
        string bagLine = brief.Split('\n').FirstOrDefault(x => x.StartsWith("- state.world.bag_storable:", StringComparison.Ordinal)) ?? "";
        int gearAt = bagLine.IndexOf("답 \"gear\":", StringComparison.Ordinal);
        string gearPart = gearAt >= 0 ? bagLine.Substring(gearAt) : "";
        Check(gearPart == "답 \"gear\":{\"u1\":\"keep\"|\"share\"|\"unused\"}: keep=그대로 둠(가방 조각은 내가 가짐), share=장비 상자(타 멤버 사용), unused=[안 씀] 상자(공용). 상자 조각: keep=그대로 둠(누구나 꺼내 씀), unused=[안 씀]으로 옮김(share는 keep과 같음). 가방 장비의 share·unused 표시는 단독 이동 없이 본 기지 일괄 store 단계에서 옮겨지며, 상자 조각의 unused는 대기 중 옮겨짐. 부서진(내구 0) 장비는 분해 및 수리 작업대에서 폐품 조각으로 수리하면 효과·세트 효과가 돌아옴.",
            "1 the gear rule sentence in brief.md, word for word: " + gearPart);
        Check(!gearPart.Contains("keep=내가 씀") && !gearPart.Contains("상자 조각은 keep/unused만"), "1 keep is 'as it is' (그대로 둠), no longer 'mine' (내가 씀); the chest pieces' answers spelt out");
        Check(!gearPart.Contains("아님") && !gearPart.Contains("하지 마") && !gearPart.Contains("안 씀(") && !gearPart.Contains("효과가 없지만") && !gearPart.Contains("이보다 못한"),
            "2 no judging rule and no negative form in the gear sentence");
        Check(gearPart.Contains("수리하면 효과·세트 효과가 돌아옴") && gearPart.Contains("분해 및 수리 작업대에서 폐품 조각으로"), "S the repair sentence in the positive form");
        Check(!BagTidyTests.Src("Core/AIBagTidy.cs").Contains("HowGear") && !BagTidyTests.Src("Core/AIReportGear.cs").Contains("\\\"how\\\":"),
            "report code emits no tidy_ask.how prose");

        // ---- 3 every distinct piece in its line; duplicate comparison-only chest pieces compact; only the 10,000-char safety cap cuts, with '(비교 조각 n개 줄임)'
        var f = new GearFacts { Me = "Grok", Members = { "Grok", "Gemini", "ChatGPT", "Claude" } };
        for (int i = 0; i < 4; i++) f.Pieces.Add(P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 10 + i, 100 - i * 10));
        for (int i = 0; i < 14; i++) f.Pieces.Add(P("WoodMiningPick" + i, "MiningPick", 20, GearAt.Chest, "", i, 50 + i));
        foreach (var p in f.Pieces.Where(p => p.At == GearAt.Chest)) { p.Chest = "chest:InventoryChest@-5,-1"; p.X = -5; p.Y = -1; }
        var gl = UnusedTests.RenderUnusedLines(f, p => p.At == GearAt.Bag && p.Owner == "Grok");
        string l = gl.Lines.Count == 1 ? gl.Lines[0] : "";
        int shown = f.Pieces.Count(p => p.At == GearAt.Bag ? l.Contains($"[내 가방 칸 {p.Slot}]") : l.Contains($"[상자 -5,-1 칸 {p.Slot}]"));
        Check(shown == f.Pieces.Count && l.Length > 900 && !l.Contains("비교 조각") && gl.Asked.Count == 4,
            $"3 no character cap: all {f.Pieces.Count} distinct pieces in the line ({shown} shown, {l.Length} chars, past the old 900), nothing cut, my 4 asked");
        // identical comparison-only chest pieces compact into one highest-durability representative with ×N
        var fDup = new GearFacts { Me = "Grok", Members = { "Grok", "Gemini", "ChatGPT", "Claude" } };
        for (int i = 0; i < 4; i++) fDup.Pieces.Add(P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 10 + i, 100 - i * 10));
        for (int i = 0; i < 14; i++) { var c = P("WoodMiningPick", "MiningPick", 20, GearAt.Chest, "", i, 50 + i); c.Chest = "chest:InventoryChest@-5,-1"; c.X = -5; c.Y = -1; fDup.Pieces.Add(c); }
        var glDup = UnusedTests.RenderUnusedLines(fDup, p => p.At == GearAt.Bag && p.Owner == "Grok");
        string lDup = glDup.Lines.Count == 1 ? glDup.Lines[0] : "";
        Check(lDup.Contains("WoodMiningPick 캐기 +20 내구 63% [상자 -5,-1 칸 13 등 ×14]") && !lDup.Contains("[상자 -5,-1 칸 0]")
            && lDup.Contains(". 쓸 수 있는 MiningPick 18개 / AI 멤버 4명.") && glDup.Asked.Count == 4,
            $"3 duplicate comparison-only chest pieces compact to highest durability with ×14 while keeping total usable count: {lDup}");
        // the safety cap: a late base's chests full of one kind (300 distinct chest pieces) — cut to 10,000 from the end, the chest (not asked) pieces
        // first, my asked ones kept, the cut said
        var huge = new GearFacts { Me = "Grok", Members = { "Grok", "Gemini", "ChatGPT", "Claude" } };
        for (int i = 0; i < 3; i++) huge.Pieces.Add(P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 10 + i, 100 - i));
        for (int i = 0; i < 300; i++) { var c = P("WoodMiningPick" + i, "MiningPick", 20, GearAt.Chest, "", i, 1 + i % 99); c.Chest = "chest:InventoryChest@-5,-1"; c.X = -5; c.Y = -1; huge.Pieces.Add(c); }
        var gh = UnusedTests.RenderUnusedLines(huge, p => p.At == GearAt.Bag && p.Owner == "Grok");
        string lh0 = gh.Lines.FirstOrDefault() ?? "";
        int chestShown = huge.Pieces.Count(p => p.At == GearAt.Chest && lh0.Contains($"[상자 -5,-1 칸 {p.Slot}]")), cutN = 300 - chestShown;
        Check(lh0.Length <= AIUnusedGear.LineChars && cutN > 0 && lh0.EndsWith($" (비교 조각 {cutN}개 줄임)") && gh.Asked.Count == 3 && lh0.Contains("u1 ") && lh0.Contains("u3 ") && lh0.Contains("멤버별 가장 좋은 것: "),
            $"3 the safety cap: 303 distinct pieces → {lh0.Length} ≤ {AIUnusedGear.LineChars} chars, {cutN} chest pieces cut from the end, said '(비교 조각 {cutN}개 줄임)'; my 3 still asked, the members' best kept");
        Check(AIUnusedGear.LineChars == 10000 && AIUnusedGear.CutWords(4) == " (비교 조각 4개 줄임)", "3 the cap is 10,000 chars a line; the words");

        // ---- 하-3 a broken piece: its effects / set come back once repaired (r:gear-broken), said beside 부서짐
        var b = new GearFacts { Me = "Claude", Members = { "Claude" } };
        var bh = P("IronHelm", "Helm", 8, GearAt.Bag, "Claude", 3, 0, 90, "최대 체력 +1"); bh.Set = "[철제 세트]"; b.Pieces.Add(bh);
        var bp = P("WoodMiningPick", "MiningPick", 20, GearAt.Bag, "Claude", 4, 0, 100); b.Pieces.Add(bp);
        var bs = P("CopperHelm", "Helm", 4, GearAt.Bag, "Claude", 5, 0, 90); bs.Set = "[구리 세트]"; b.Pieces.Add(bs);
        var gbr = UnusedTests.RenderUnusedLines(b, p => p.Owner == "Claude"); string all = string.Join("\n", gbr.Lines);
        Check(all.Contains("IronHelm 방어 +8 부서짐(수리하면 효과·세트 돌아옴; 수리: 폐품 조각 11(가방 0·상자 몫 0)) {최대 체력 +1} [철제 세트]")
              && all.Contains("CopperHelm 방어 +4 부서짐(수리하면 세트 돌아옴; 수리: 폐품 조각 5(가방 0·상자 몫 0)) [구리 세트]")
              && all.Contains("WoodMiningPick 캐기 +20 부서짐(수리: 폐품 조각 1(가방 0·상자 몫 0)) [내 가방"),
            "하-3 broken: '부서짐(수리하면 효과·세트 돌아옴; 수리: …)' with effects and a set, '…세트 돌아옴; 수리: …' with a set only, '(수리: …)' with neither: " + all);
        // ---- 하-6 the game side's wiring (AIUnusedGearFacts.Piece, read as text: no game here)
        string facts = BagTidyTests.Src("AIUnusedGearFacts.cs");
        Check(facts.Contains("if (main != ConditionID.None && c.id == main) { mainSum += c.value; mainSeen = true; }") && facts.Contains("else conds.Add(((int)c.id, c.id.ToString(), c.value));")
            && facts.Contains("p.Effects = AIGearWords.Effects(conds, AIGearWords.Cond, EffectsMax);") && facts.Contains("p.Set = AIGearWords.SetTag(p.Item); p.Use = AIGearWords.Use(p.Item);"),
            "하-6 wiring: the main condition kept as the value, the others gathered and worded by AIGearWords (3 at most); the set tag and the use from the graph's table");

        // ---- 4 no value and no effect: the use, else 모르면 keep
        var g = new GearFacts { Me = "Gemini", Members = { "Claude", "ChatGPT", "Gemini", "Grok" } };
        var shard = P("ShamanBossCrystalShard", "CastingItem", -1, GearAt.Bag, "Gemini", 8, 0, 0); g.Pieces.Add(shard);
        string lc0 = UnusedTests.RenderUnusedLines(g, p => p.Owner == "Gemini").Lines.FirstOrDefault() ?? "";
        Check(lc0 == "CastingItem(효과 순): u1 ShamanBossCrystalShard [내 가방 칸 8]. 쓸 수 있는 CastingItem 1개 / AI 멤버 4명. 멤버별 가장 좋은 것: Claude 없음 · ChatGPT 없음 · Gemini(나) ShamanBossCrystalShard · Grok 없음. 용도 정보 없음 — 모르면 keep",
            "4 no use known (no graph words): '용도 정보 없음 — 모르면 keep' instead of '효과 없음': " + lc0);
        shard.Use = AIGearWords.Use("ShamanBossCrystalShard");
        string lc = UnusedTests.RenderUnusedLines(g, p => p.Owner == "Gemini").Lines.FirstOrDefault() ?? "";
        Check(shard.Use == "말루가즈 소환 우상 재료" && lc == "CastingItem(효과 순): u1 ShamanBossCrystalShard (용도: 말루가즈 소환 우상 재료) [내 가방 칸 8]. 쓸 수 있는 CastingItem 1개 / AI 멤버 4명. 멤버별 가장 좋은 것: Claude 없음 · ChatGPT 없음 · Gemini(나) ShamanBossCrystalShard · Grok 없음",
            "4 the live shard (Gemini #10) with the graph's use (the recipe it is the material of); no '모르면 keep' then: " + lc);
        var e = new GearFacts { Me = "Gemini", Members = { "Gemini" } };
        e.Pieces.Add(P("RingOfStone", "Ring", -1, GearAt.Bag, "Gemini", 5, 0, 0, "방어 +2"));
        string le = UnusedTests.RenderUnusedLines(e, p => p.Owner == "Gemini").Lines.FirstOrDefault() ?? "";
        Check(le != "" && !le.Contains("용도") && !le.Contains("효과 없음"), "4 a kind with an effect: no use, no 효과 없음, as before: " + le);
        var small = new GearFacts { Me = "Grok", Members = { "Grok", "Gemini" } };
        small.Pieces.Add(P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 7)); small.Pieces.Add(P("TinMiningPick", "MiningPick", 60, GearAt.Bag, "Gemini", 3));
        string ls = UnusedTests.RenderUnusedLines(small, p => p.Owner == "Grok").Lines.FirstOrDefault() ?? "";
        Check(ls.EndsWith("Gemini TinMiningPick +60. 효과 없음"), "4 values but no effects: 효과 없음 as before: " + ls);

        // ---- W the effects in the graph's words (the committed table: the same strings as kg.mjs condText, gear-words.test.mjs WANT)
        string W(params (int, string, int)[] l) => string.Join(AIGearWords.Join, AIGearWords.Effects(l.ToList(), AIGearWords.Cond, 3));
        Check(W((6, "IncreasedMaxHealth", 25), (150, "AllDamageIncrease", 72)) == "최대 체력 +25, 피해 +7.2%", "W the user's example: {IncreasedMaxHealth+25,AllDamageIncrease+72} → 최대 체력 +25, 피해 +7.2% (dec: value / 10)");
        Check(W((129, "GainMoreFoodFromPlants", 30)) == "식물을 먹거나 식물로 요리한 음식을 먹을 때 획득하는 음식 수치 +30%", "W unit unknown (c:129): the ko text, no dec (the graph has none)");
        Check(W((18, "ApplySlowedBySlime", -150)) == "대상의 이동 속도 4초간 15.0% 감소", "W noSign: the absolute value, no sign (c:18)");
        Check(W((334, "ApplyExplodeCursedEnemy", 30)) == "저주받은 적이 사망 시 폭발해 27-33의 폭발물 피해", "W dev: the tooltip's damage range (c:334)");
        Check(W((150, "AllDamageIncrease", 72), (76, "DamageIncreaseFromRunning", 28)) == "피해 +10.0%", "W same: DamageIncreaseFromRunning shares 피해's description — summed into one text (+7.2 + 2.8)");
        Check(W((234, "PetBuffsIncrease", 10), (6, "IncreasedMaxHealth", 5)) == "최대 체력 +5", "W hide: a hidden condition left out");
        Check(W((99999, "Mystery", 7), (6, "IncreasedMaxHealth", -3)) == "Mystery+7, 최대 체력 -3", "W a condition the graph lacks: the raw id+value; a negative value its own sign");
        var none = AIGearWords.Load("", "");
        Check(string.Join(AIGearWords.Join, AIGearWords.Effects(new List<(int, string, int)> { (6, "IncreasedMaxHealth", 25), (150, "AllDamageIncrease", 72) }, id => none.Conds.TryGetValue(id, out var c) ? c : null, 3)) == "IncreasedMaxHealth+25, AllDamageIncrease+72",
            "W no table (no graph): the raw words for all, nothing breaks");
        Check(W((6, "a", 1), (150, "b", 1), (129, "c", 1), (9, "d", 1)).Split(new[] { AIGearWords.Join }, StringSplitOptions.None).Length == 3, "W at most 3 effects per piece, as before");
        var tb = AIGearWords.Load("6\tIncreasedMaxHealth\t최대 체력 {0}\t\t0\nbad line", "IronHelm\t\t[철제 세트]");
        Check(tb.Conds.Count == 1 && tb.Items["IronHelm"].Tag == "[철제 세트]", "W a table line that does not parse is skipped");

        // ---- S the set tag in the piece text, the effects joined by ', '
        var h = new GearFacts { Me = "Claude", Members = { "Claude" } };
        var helm = P("IronHelm", "Helm", 8, GearAt.Bag, "Claude", 3, 90, 90, "최대 체력 +1", "피해 +0.8%"); helm.Set = AIGearWords.SetTag("IronHelm"); h.Pieces.Add(helm);
        string lh = UnusedTests.RenderUnusedLines(h, p => p.Owner == "Claude").Lines.FirstOrDefault() ?? "";
        Check(helm.Set == "[철제 세트]" && lh.Contains("u1 IronHelm 방어 +8 내구 100% {최대 체력 +1, 피해 +0.8%} [철제 세트] [내 가방 칸 3]"), "S the set tag from the graph after the effects: " + lh);
        Check(AIGearWords.SetTag("RingOfStone") == "[암석 반지 등 세트 2벌: 채굴 피해 +49]" && AIGearWords.SetTag("WoodMiningPick") == "", "S a short bonus kept in the tag; a piece in no set: none");
    }
}
