// ReportVitalsTests — unit tests for AIReportVitals, TrackHp/StillSeconds, AIFightLog.ShouldRecord/Unix, AIDownLog.DownEntry,
// AIGraveAsk.MarkCarried purity, BridgeJson v1, and wiring checks (RV5).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

public static class ReportVitalsTests
{
    static string Names(JsonElement o)
    {
        var l = new List<string>();
        foreach (var p in o.EnumerateObject()) l.Add(p.Name);
        return string.Join(",", l);
    }

    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    public static void Run()
    {
        TrackHpAndHpNote();
        FightShouldRecordAndUnix();
        DownEntryAndSlim();
        GraveAskPurityAndBridgeJson();
        RecoverySupply();
        BuffPotions();
        Wiring();
    }

    static void TrackHpAndHpNote()
    {
        // Pure TrackHp / StillSeconds: first sample at now=0f is valid; 59.9f hidden, 60.0f shown
        int seen = -1;
        float since = 0f;
        AIReportVitals.TrackHp(ref seen, ref since, 40, 0f);
        float s0 = AIReportVitals.StillSeconds(seen, since, 40, 59.9f, out bool has0);
        float s1 = AIReportVitals.StillSeconds(seen, since, 40, 60.0f, out bool has1);
        Program.Check(seen == 40 && since == 0f && has0 && s0 < 60f && has1 && s1 >= 60f,
            "RV5-1 TrackHp/StillSeconds: now=0f initial sample is valid; 59.9s vs 60.0s boundary");

        // Unsampled (-1) or mismatched HP reports hasSample=false
        float sUn = AIReportVitals.StillSeconds(-1, 0f, 40, 120f, out bool hasUn);
        float sMis = AIReportVitals.StillSeconds(40, 0f, 35, 120f, out bool hasMis);
        Program.Check(!hasUn && sUn == 0f && !hasMis && sMis == 0f,
            "RV5-2 StillSeconds: unsampled or changed HP yields hasSample=false and 0");

        // HP change resets since
        AIReportVitals.TrackHp(ref seen, ref since, 35, 70f);
        float s2 = AIReportVitals.StillSeconds(seen, since, 35, 195f, out bool has2);
        Program.Check(seen == 35 && since == 70f && has2 && Math.Abs(s2 - 125f) < 0.01f,
            "RV5-3 TrackHp resets timestamp on HP change");

        // HpNote: no leading "지금 a/b. ", HealthRegenerationCD 3 branches, SteadyRegen override, 59.9f vs 60.0f stillness
        var baseFact = new ReportVitalsFacts
        {
            Hp = new HpFact { Hp = 47, MaxHp = 124, TileX = 12, TileY = -8, HasHpSample = true, StillSeconds = 59.9f },
        };
        string nNone = AIReportVitals.HpNote(baseFact);
        Program.Check(!nNone.StartsWith("지금 ", StringComparison.Ordinal) && nNone.Contains("이 캐릭터에는 자연 회복이 없음") && nNone.Contains("가방의 회복 음식: 없음.") && !nNone.Contains("분째"),
            "RV5-4 HpNote: no HealthRegenerationCD, no leading hp dup, 59.9s does not print stillness");

        baseFact.Hp.HasRegenCd = true;
        baseFact.Hp.RegenPctPer5Sec = 0f;
        baseFact.Hp.StillSeconds = 60.0f;
        string nZero = AIReportVitals.HpNote(baseFact);
        Program.Check(nZero.Contains("자연 회복 0") && nZero.Contains("지금 체력은 1분째 47에서 그대로."),
            "RV5-5 HpNote: HealthRegenerationCD zero regen + 60.0s prints 1분째 stillness");

        baseFact.Hp.RegenDelaySec = 5f;
        baseFact.Hp.RegenPctPer5Sec = 3f;
        baseFact.Hp.BagHeals.Add(new BagHealFood { ItemId = "HeartBerry", Count = 4, HealInfo = "초당 +4.5, 10초" });
        string nPos = AIReportVitals.HpNote(baseFact);
        Program.Check(nPos.Contains("싸움에서 벗어나 5초 뒤부터 5초마다 최대 체력의 3%씩 저절로 참") && nPos.Contains("HeartBerry 4(초당 +4.5, 10초)"),
            "RV5-6 HpNote: positive HealthRegenerationCD + bag healing food");

        baseFact.Hp.SteadyRegenApplies = true;
        baseFact.Hp.SteadyRegenPerSec = 1.5f;
        string nSteady = AIReportVitals.HpNote(baseFact);
        Program.Check(nSteady.Contains("1초마다 약 1.5씩 참(분당 약 90)") && !nSteady.StartsWith("지금 ", StringComparison.Ordinal),
            "RV5-7 HpNote: SteadyRegen applies overrides regen text");

        Program.Check(AIReportVitals.MeHp(baseFact) == "47/124" && AIReportVitals.MeTile(baseFact) == "12,-8",
            "RV5-8 MeHp / MeTile formatting");
    }

    static void FightShouldRecordAndUnix()
    {
        Program.Check(AIFightLog.ShouldRecord(1.4f, 0, "", 48, 120),
            "RV5-9 ShouldRecord: <2s fight with endHp < 50% is recorded (T5)");
        Program.Check(!AIFightLog.ShouldRecord(1.4f, 0, "", 60, 120),
            "RV5-10 ShouldRecord: <2s fight at exactly 50% without down/boss is not recorded");
        Program.Check(AIFightLog.ShouldRecord(2.0f, 0, "", 120, 120) && AIFightLog.ShouldRecord(0.5f, 1, "", 120, 120) && AIFightLog.ShouldRecord(0.5f, 0, "SlimeBoss", 120, 120),
            "RV5-11 ShouldRecord: >=2s, downs>0, or boss fight is recorded");

        var recLegacy = new FightRecord { Unix = 0, At = 100f, Secs = 5f, Downs = 0, Damage = 20, EndHp = 80, MaxHp = 100, Enemies = new Dictionary<string, int> { ["Slime"] = 2 } };
        var recNew = new FightRecord { Unix = 1796484398, At = 150f, Secs = 1.4f, Downs = 0, Damage = 72, EndHp = 48, MaxHp = 120, Enemies = new Dictionary<string, int> { ["MushroomBrute"] = 1 } };
        var log = new AIFightLog();
        log.Add(recLegacy);
        log.Add(recNew);
        var snap = log.TallySnapshot();
        string lineViaStatic = AIFightLog.Line(recNew, 152f, k => snap.TryGetValue(k, out var t) ? t : (0, 0));
        string lineViaInst = log.Line(recNew, 152f);
        Program.Check(lineViaStatic == lineViaInst && lineViaStatic.Contains("2초 전 끝") && lineViaStatic.Contains("MushroomBrute"),
            "RV5-12 AIFightLog.Line static with tally snapshot matches instance Line");
    }

    static void DownEntryAndSlim()
    {
        // Broken short line guard (Length < 19)
        var broken = AIDownLog.ParseReportLine("깨진 줄");
        Program.Check(broken.ReportLine == "깨진 줄" && !broken.HasWall && !broken.HasSpot && broken.Unix == 0 && broken.Killer == "",
            "RV5-13 ParseReportLine guards Length < 19 without throwing");

        // Full raw line: Enemies from RawLine, Killer/Spot/Wall/Unix from ReportLine
        string raw = "2026-12-06 00:11:40 DOWN #1 at (-61.2,20.4) hp 0; by: [enemy:SlimeBoss 90x1]; cause: 적 SlimeBoss의 공격으로 쓰러짐";
        var entry = AIDownLog.ParseRawLine(raw);
        Program.Check(entry != null && entry.HasWall && entry.WallText == "2026-12-06 00:11:40" && entry.Unix > 0
            && entry.HasSpot && Math.Abs(entry.X - (-61.2)) < 1e-6 && Math.Abs(entry.Z - 20.4) < 1e-6
            && entry.Killer == "SlimeBoss" && entry.Enemies.Count == 1 && entry.Enemies[0] == "SlimeBoss",
            "RV5-14 ParseRawLine extracts Wall, Unix, double Spot, Killer, and RawLine Enemies");

        // Double 6-tile precision boundary (63.8 -> 69.8 = 6.0 <= 6; 63.7 -> 69.8 = 6.1 > 6)
        var now = new DateTime(2026, 12, 6, 12, 0, 0);
        var entries = new List<DownEntry>
        {
            AIDownLog.ParseReportLine("2026-12-06 01:00:00 (63.8,10.0) 적 Slime의 공격"),
            AIDownLog.ParseReportLine("2026-12-06 01:10:00 (63.7,10.0) 적 Slime의 공격"),
            AIDownLog.ParseReportLine("2026-12-06 02:00:00 (0.0,0.0) a"),
            AIDownLog.ParseReportLine("2026-12-06 02:10:00 (0.0,0.0) b"),
            AIDownLog.ParseReportLine("2026-12-06 02:20:00 (69.8,10.0) 적 Slime의 공격"),
        };
        var kept = AIReportSlim.Downs(entries, now, out int more);
        Program.Check(kept.Count == 4 && more == 1 && kept[0].X == 63.8 && kept[3].X == 69.8,
            $"RV5-15 AIReportSlim.Downs preserves double 6-tile precision (kept {kept.Count}, more {more})");

        // Feed with split unclosed line + TryReload sync with RecentEntries
        var dlog = new AIDownLog(null);
        dlog.Add(raw.Substring(0, 30), null);
        dlog.Add(raw.Substring(30) + "\nnot a down line\n", null);
        var recents = dlog.RecentEntries(10);
        var strs = dlog.Recent(10);
        Program.Check(recents.Count == 1 && strs.Count == 1 && recents[0].ReportLine == strs[0] && recents[0].Killer == "SlimeBoss",
            "RV5-16 AIDownLog.Feed split line + RecentEntries 1:1 with Recent");
    }

    static void GraveAskPurityAndBridgeJson()
    {
        var loss = new DownLoss
        {
            Down = 1, At = 100f, X = -61, Z = 20,
            GraveFound = true, Gone = false, GraveX = -62, GraveZ = 11, GraveSeen = 950f,
            Items = new Dictionary<string, int> { ["CopperOre"] = 5, ["Wood"] = 10, ["HeartBerry"] = 2 },
        };
        var ask = new GraveAsk
        {
            By = "Claude", X = -62, Z = 11, Downs = 3, Times = 1,
            Unix = 1796483600, SaidUnix = 1796483600, Said = "도와줘",
            Heard = true, Reply = "갈게", ReplyUnix = 1796483700,
        };
        var asks = new List<GraveAsk> { ask };
        string openJson = AIGraveAsk.Json(asks, 1796484400, s => s);
        Program.Check(openJson.Contains("\"reply\":\"갈게\"") && !ask.Carried,
            "RV5-17 AIGraveAsk.Json is pure read-only (does not set Carried)");
        AIGraveAsk.MarkCarried(asks);
        Program.Check(ask.Carried && AIGraveAsk.Answered(asks, false, new List<DownLoss> { loss }).Count == 0 && !ask.Carried && ask.Open,
            "RV5-18 MarkCarried + Answered(false) rolls back Carried");
        AIGraveAsk.MarkCarried(asks);
        Program.Check(AIGraveAsk.Answered(asks, true, new List<DownLoss> { loss }).Count == 1 && ask.State == AIGraveAsk.StAnswered,
            "RV5-19 MarkCarried + Answered(true) closes request as answered");

        var vf = new ReportVitalsFacts
        {
            Unix = 1796484400,
            NowT = 1000f,
            FightsNowT = 1000f,
            Hp = new HpFact
            {
                Hp = 47, MaxHp = 124, TileX = 12, TileY = -8,
                HasHpSample = true, StillSeconds = 125f,
                BagHeals = new List<BagHealFood> { new BagHealFood { ItemId = "HeartBerry", Count = 4, HealInfo = "초당 +4.5, 10초" } },
            },
            CanRecoverGrave = true,
            Fights = new List<FightFact>
            {
                new FightFact
                {
                    Unix = 1796484398, At = 998f, Secs = 1.4f, AgoSeconds = 2,
                    TopEnemy = "MushroomBrute",
                    Enemies = new Dictionary<string, int> { ["MushroomBrute"] = 1 },
                    Fell = new Dictionary<string, int>(),
                    Downs = 0, Damage = 77, EndHp = 47, MaxHp = 124,
                },
            },
            Downs = new List<DownFact>
            {
                new DownFact
                {
                    Unix = 1796483500, WallText = "2026-12-06 00:11:40",
                    HasSpot = true, X = -61.2, Z = 20.4,
                    SpotXText = "-61.2", SpotZText = "20.4", CauseText = "적 SlimeBoss의 공격",
                    Killer = "SlimeBoss", Enemies = new List<string> { "SlimeBoss" },
                    ReportLine = "2026-12-06 00:11:40 (-61.2,20.4) 적 SlimeBoss의 공격",
                },
            },
            Losses = new List<DownLossFact>
            {
                new DownLossFact
                {
                    Down = 1, At = 100f, AgoSeconds = 900, FellX = -61, FellZ = 20, ItemsCount = 3,
                    Items = AIReportVitals.CopyMap(loss.Items),
                    GraveFound = true, GraveGone = false, GraveState = "남아 있음(마지막으로 본 때 기준)",
                    GraveX = -62, GraveZ = 11, GraveSeen = 950f, RecoverDowns = 0,
                },
            },
            OpenRequests = new List<GraveAskFact>
            {
                new GraveAskFact { GraveTile = "tile:-62,11", AskedUnix = 1796483600, Times = 1, Downs = 3, Heard = false },
            },
        };
        string bj = AIReportVitals.BridgeJson(vf, s => s);
        using var doc = JsonDocument.Parse(bj);
        var root = doc.RootElement;
        Program.Check(root.GetProperty("v").GetInt32() == 1
            && root.GetProperty("unix").GetInt64() == 1796484400
            && root.GetProperty("hp").GetProperty("now").GetInt32() == 47
            && root.GetProperty("hp").GetProperty("max").GetInt32() == 124
            && root.GetProperty("can_recover_grave").GetBoolean()
            && root.GetProperty("fights")[0].GetProperty("unix").GetInt64() == 1796484398
            && root.GetProperty("downs")[0].GetProperty("spot")[0].GetDouble() == -61.2
            && root.GetProperty("downs")[0].GetProperty("spot")[1].GetDouble() == 20.4
            && root.GetProperty("losses")[0].GetProperty("items_count").GetInt32() == 3
            && root.GetProperty("open_requests")[0].GetProperty("grave").GetString() == "tile:-62,11",
            "RV5-20 BridgeJson v1 serializes hp, can_recover_grave, fights, double spot, items_count and open_requests");
        // the members sent, in order: nothing the bridge does not read (hp regen/still/heal foods, fights_more, downs_more,
        // a loss's recover_downs/ground_left/ground_near, a request's asked_unix) and nothing it reads missing
        string hpNames = Names(root.GetProperty("hp")), rootNames = Names(root), lossNames = Names(root.GetProperty("losses")[0]),
            graveNames = Names(root.GetProperty("losses")[0].GetProperty("grave")), askNames = Names(root.GetProperty("open_requests")[0]);
        Program.Check(hpNames == "now,max,tile"
            && rootNames == "v,unix,hp,can_recover_grave,fights,last_fight_downs,downs,losses,open_requests"
            && lossNames == "down,ago_s,fell,items_count,grave" && graveNames == "found,gone,state,at"
            && askNames == "grave,times,downs,heard",
            $"RV5-20b BridgeJson v1 sends only the read members: hp {hpNames} | {rootNames} | loss {lossNames} | grave {graveNames} | ask {askNames}");
    }

    static void RecoverySupply()
    {
        var facts = new ReportVitalsFacts { Hp = new HpFact { Hp = 120, MaxHp = 120 } };
        string note = AIReportVitals.HpNote(facts);
        var supply = facts.Supply = new RecoverySupplyFact { BaseId = "tile:3,-9" };
        using var missing = JsonDocument.Parse(AIReportVitals.BridgeJson(facts, s => s));
        var unknown = missing.RootElement.GetProperty("supply");
        facts.Supply = AIReportVitals.CaptureBagSupply(supply, Array.Empty<StockBagSlotFact>(), null, null);
        Program.Check(!supply.BagComplete && supply.Bag.Count == 0 && facts.Supply != supply,
            "RV5-25a: bag inspection leaves the gathered chest snapshot untouched");
        using var empty = JsonDocument.Parse(AIReportVitals.BridgeJson(facts, s => s));
        var zero = empty.RootElement.GetProperty("supply");
        Program.Check(!unknown.GetProperty("bag_complete").GetBoolean() && zero.GetProperty("bag_complete").GetBoolean()
            && zero.GetProperty("bag").GetArrayLength() == 0 && !zero.GetProperty("chests_complete").GetBoolean()
            && zero.GetProperty("chests").GetArrayLength() == 0,
            "RV5-25: empty confirmed bag differs from missing bag and partial chest knowledge");

        var slots = new List<StockBagSlotFact>
        {
            new StockBagSlotFact { Item = "HeartBerry", Count = 2 },
            new StockBagSlotFact { Item = "HeartBerry", Count = 1 },
            new StockBagSlotFact { Item = "HealingPotion", Count = 1 },
            new StockBagSlotFact { Item = "Dish", Variation = 123456, Count = 3 },
            new StockBagSlotFact { Item = "Dish", Variation = 234567, Count = 2 },
            new StockBagSlotFact { Item = "Unsafe", Count = 8 },
            new StockBagSlotFact { Item = "Unknown", Count = 1 }
        };
        int queries = 0;
        supply = facts.Supply = new RecoverySupplyFact { BaseId = "tile:3,-9" };
        supply = facts.Supply = AIReportVitals.CaptureBagSupply(supply, slots,
            (item, variant) => (item != "Unknown", item != "Unsafe", item != "HealingPotion"),
            item => { queries++; return item == "HeartBerry" ? 2 : 1; });
        var berry = supply.Bag.Find(x => x.ItemId == "HeartBerry");
        Program.Check(queries == 3 && supply.Bag.Count == 4 && !supply.BagComplete
            && berry != null && berry.Total == 3 && berry.Available == 1 && berry.Food
            && supply.Bag.Exists(x => x.ItemId == "HealingPotion" && x.Available == 0 && !x.Food)
            && supply.Bag.Exists(x => x.Variation == 123456 && x.Available == null)
            && supply.Bag.Exists(x => x.Variation == 234567 && x.Available == null),
            "RV5-26: count each item share once across stacks, never assign a partial debt to a guessed variation");

        supply.Chests.Add(new RecoverySupplyItem { ItemId = "HealingPotion", OpenedUnix = 1796484398, Total = 3, Available = 1 });
        using var doc = JsonDocument.Parse(AIReportVitals.BridgeJson(facts, s => s));
        var data = doc.RootElement.GetProperty("supply");
        var chest = data.GetProperty("chests")[0];
        bool variation = false;
        foreach (var row in data.GetProperty("bag").EnumerateArray())
            if (row.GetProperty("variation").GetInt32() == 123456)
                variation = row.GetProperty("available").ValueKind == JsonValueKind.Null && !row.TryGetProperty("opened_unix", out _);
        Program.Check(AIReportVitals.HpNote(facts) == note && data.GetProperty("base").GetString() == "tile:3,-9"
            && variation && chest.GetProperty("item").GetString() == "HealingPotion" && !chest.GetProperty("food").GetBoolean()
            && chest.GetProperty("total").GetInt32() == 3 && chest.GetProperty("available").GetInt32() == 1
            && chest.GetProperty("opened_unix").GetInt64() == 1796484398 && !chest.TryGetProperty("variation", out _),
            "RV5-27: full-health supply is optional in v1 and does not change hp_note");

        var allOwed = new RecoverySupplyFact { BaseId = "base" };
        allOwed = AIReportVitals.CaptureBagSupply(allOwed, slots, (item, variant) => (true, item == "Dish", true), item => 5);
        Program.Check(allOwed.BagComplete && allOwed.Bag.Count == 2 && allOwed.Bag.TrueForAll(x => x.Available == 0),
            "RV5-28: fully owed variants have a known zero available even without individual debt records");
    }

    static void BuffPotions()
    {
        // Positive timed buff specs pass and format with AIGearWords.Text
        var stoneConds = new[] { new BuffCondInput(169, "ArmorIncreaseFromPotion", 58, 60f, false, false) };
        bool okStone = AIReportVitals.TryFormatBuffPotionSpec(true, false, 0, false, false, stoneConds, out string stoneText);
        Program.Check(okStone && stoneText == "방어력 +58, 60초",
            $"RV5-29 TryFormatBuffPotionSpec StoneskinPotion: {okStone} / {stoneText}");

        var guardConds = new[] { new BuffCondInput(168, "ReducedDamageFromBossesFromPotion", 12, 60f, false, false) };
        bool okGuard = AIReportVitals.TryFormatBuffPotionSpec(true, false, 0, false, false, guardConds, out string guardText);
        Program.Check(okGuard && guardText == "보스에게 받는 피해 +12% 감소, 60초",
            $"RV5-30 TryFormatBuffPotionSpec GuardiansPotion: {okGuard} / {guardText}");

        var multiDiffDur = new[]
        {
            new BuffCondInput(169, "ArmorIncreaseFromPotion", 58, 60f, false, false),
            new BuffCondInput(166, "MeleeDamageIncreaseFromPotion", 300, 20f, false, false),
        };
        bool okMulti = AIReportVitals.TryFormatBuffPotionSpec(true, false, 0, false, false, multiDiffDur, out string multiText);
        Program.Check(okMulti && multiText == "방어력 +58(60초)·물리 근접 피해 +30.0%(20초)",
            $"RV5-31 TryFormatBuffPotionSpec multi-duration join: {okMulti} / {multiText}");

        // Rejections: non-eatable, cooked, hunger>0, heals, hurts, negative, permanent (even mixed), instant duration==0
        var negMixed = new[]
        {
            new BuffCondInput(169, "ArmorIncreaseFromPotion", 58, 60f, false, false),
            new BuffCondInput(14, "Poisoned", 1, 10f, true, false),
        };
        var permMixed = new[]
        {
            new BuffCondInput(169, "ArmorIncreaseFromPotion", 58, 60f, false, false),
            new BuffCondInput(199, "GiantMushroomBuff", 25, 60f, false, true),
        };
        var instantMana = new[] { new BuffCondInput(349, "ManaAdditionPercentage", 50, 0f, false, false) };
        Program.Check(
            !AIReportVitals.TryFormatBuffPotionSpec(false, false, 0, false, false, stoneConds, out _)
            && !AIReportVitals.TryFormatBuffPotionSpec(true, true, 0, false, false, stoneConds, out _)
            && !AIReportVitals.TryFormatBuffPotionSpec(true, false, 10, false, false, stoneConds, out _)
            && !AIReportVitals.TryFormatBuffPotionSpec(true, false, 0, true, false, stoneConds, out _)
            && !AIReportVitals.TryFormatBuffPotionSpec(true, false, 0, false, true, stoneConds, out _)
            && !AIReportVitals.TryFormatBuffPotionSpec(true, false, 0, false, false, negMixed, out _)
            && !AIReportVitals.TryFormatBuffPotionSpec(true, false, 0, false, false, permMixed, out _)
            && !AIReportVitals.TryFormatBuffPotionSpec(true, false, 0, false, false, instantMana, out _),
            "RV5-32 TryFormatBuffPotionSpec rejects non-eatable, cooked, hunger, heals, hurts, negative, permanent, and duration==0");

        // HpNote 4 cases: empty (byte-identical), bag only, chest only, both
        var baseEmpty = new ReportVitalsFacts { Hp = new HpFact { Hp = 200, MaxHp = 200 } };
        string noteEmpty = AIReportVitals.HpNote(baseEmpty);
        Program.Check(noteEmpty == "체력은 가만히 있거나 기지에 있어도 저절로 차지 않음(이 캐릭터에는 자연 회복이 없음). 가방의 회복 음식: 없음.",
            $"RV5-33 HpNote empty buff lists stay byte-identical: {noteEmpty}");

        var bagOnly = new ReportVitalsFacts
        {
            Hp = new HpFact
            {
                Hp = 200, MaxHp = 200,
                BagBuffPotions = new List<BuffPotionFact> { new BuffPotionFact { ItemId = "StoneskinPotion", Count = 2, EffectText = "방어력 +58, 60초" } },
            },
        };
        string noteBag = AIReportVitals.HpNote(bagOnly);
        Program.Check(noteBag == noteEmpty + " 가방의 버프 물약(전투 규칙 자동 미사용, 직접 use): StoneskinPotion 2(방어력 +58, 60초).",
            $"RV5-34 HpNote bag buff potions only: {noteBag}");

        var chestOnly = new ReportVitalsFacts
        {
            Hp = new HpFact
            {
                Hp = 200, MaxHp = 200,
                BaseChestBuffPotions = new List<BuffPotionFact> { new BuffPotionFact { ItemId = "StoneskinPotion", Count = 6, EffectText = "방어력 +58, 60초" } },
            },
        };
        string noteChest = AIReportVitals.HpNote(chestOnly);
        Program.Check(noteChest == noteEmpty + " 본 기지 상자 가용 버프 물약(동료 몫 제외, 전투 규칙 자동 미사용·직접 take 후 use): StoneskinPotion 6(방어력 +58, 60초).",
            $"RV5-35 HpNote base chest buff potions only: {noteChest}");

        var both = new ReportVitalsFacts
        {
            Hp = new HpFact
            {
                Hp = 200, MaxHp = 200,
                BagBuffPotions = new List<BuffPotionFact> { new BuffPotionFact { ItemId = "StoneskinPotion", Count = 2, EffectText = "방어력 +58, 60초" } },
                BaseChestBuffPotions = new List<BuffPotionFact> { new BuffPotionFact { ItemId = "GuardiansPotion", Count = 4, EffectText = "보스에게 받는 피해 +12% 감소, 60초" } },
            },
        };
        string noteBoth = AIReportVitals.HpNote(both);
        Program.Check(noteBoth == noteEmpty + " 가방의 버프 물약(전투 규칙 자동 미사용, 직접 use): StoneskinPotion 2(방어력 +58, 60초). 본 기지 상자 가용 버프 물약(동료 몫 제외, 직접 take 후 use): GuardiansPotion 4(보스에게 받는 피해 +12% 감소, 60초).",
            $"RV5-36 HpNote bag and base chest buff potions: {noteBoth}");
    }

    static void Wiring()
    {
        string combat = Src("AICombat.cs");
        string gather = Src("AIReportGather.cs");
        string report = Src("AIPlanReport.cs");
        string planner = Src("AIPlanner.cs") + "\n" + Src("AIPlanner.Delivery.cs");
        string vfacts = Src("AIVitals.Facts.cs");
        string vrep = Src("AIVitals.Report.cs");

        Program.Check(combat.Contains("TrackHp(h.health, now);") && combat.Contains("public static List<string> RecentDowns(int n)"),
            "RV5-21 AICombat.cs tracks HP on Tick and preserves RecentDowns(int n)");
        Program.Check(!planner.Contains("_hpSeen") && !planner.Contains("_hpSince")
            && planner.Contains("AIReportVitals.BridgeJson(built.Vitals, AIPlanReport.EscOf)")
            && planner.Contains("\\\"vitals_facts\\\":{vitalsFactsJson}"),
            "RV5-22 AIPlanner.cs removes _hpSeen/_hpSince and sends body.vitals_facts v1");
        string fz = Src("Core/AIReportFourZone.cs");
        Program.Check(gather.Contains("F.CanRecoverGrave = AIGrave.CanDo(server);") && !report.Contains("AIGrave.CanDo(") && fz.Contains("input.Vitals != null && input.Vitals.CanRecoverGrave"),
            "RV5-23 can_do.recover_grave uses single Gather snapshot F.CanRecoverGrave in 4-zone render");
        Program.Check(vrep.Contains("AIGraveAsk.MarkCarried(S.Asks);") && !vfacts.Contains("AIExperience.") && vfacts.IndexOf("DownLogFor(", vfacts.IndexOf("VitalsFactsGather(", StringComparison.Ordinal), StringComparison.Ordinal) < 0,
            "RV5-24 MarkCarried runs in SettleAsks; VitalsFactsGather never calls AIExperience or DownLogFor");
    }
}
