// CCO: 전투 스크립트 마감 회귀·배선 시험.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Watch = CombatGuardScene.AIBrain;

public static class CombatCloseoutTests
{
    static string Src(string name) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
    static string Code(string s) => Regex.Replace(s, @"//[^\n]*", "");

    static CombatThreatInfo ThreatFromFacts(int id, int variation, string name, bool bossOverride = false)
    {
        var hit = AIGameFacts.Monster(id, variation, out var gm);
        var ks = gm != null ? gm.attacks.ConvertAll(a => a.kind) : new List<string>();
        bool boss = (gm != null && gm.isBoss == true) || bossOverride || AICombatHandoff.IsBossName(name);
        return new CombatThreatInfo
        {
            Name = name,
            Known = true,
            Melee = ks.Contains("melee"),
            Jump = ks.Contains("jump") || ks.Contains("bossJump"),
            Range = ks.Contains("range"),
            Charge = ks.Contains("charge"),
            Touch = ks.Contains("touch"),
            Boss = boss,
            Facts = hit,
            OtherAttacks = AICombatScript.OtherAttacks(ks),
            CommitKnown = AICombatCommit.Takes(name) || AICombatCommit.PureCharge(ks.Contains("charge"), ks.Contains("melee"), ks.Contains("jump") || ks.Contains("bossJump"), ks.Contains("range"), ks.Contains("touch"), boss, hit, AICombatScript.OtherAttacks(ks)),
            JumpTell = gm != null && ks.Contains("jump") ? JumpProfile.FromFacts(gm).Tell : 0f,
            RangeKnown = gm != null && RangeProfile.FromFacts(gm) != null && RangeProfile.FromFacts(gm).Straight,
        };
    }

    public static void Run()
    {
        RunC1();
        RunC1T1();
        RunC2();
        RunC3();
        RunC4();
        RunC5();
    }

    static void RunC1()
    {
        var P = new CombatScriptParams();

        // ---- 1. 보스 3층 판별: Found 22종 + 3003:0 Ambiguous + 3025:0 KingSlime + BossCD 단독 + 부위 4종 + 일반 매미 음성
        var foundBosses = new (int id, int v, string name, bool slime)[]
        {
            (3005, 0, "LarvaHiveBoss", false),
            (3010, 0, "LarvaHiveHalloweenBoss", false),
            (3020, 0, "SlimeBoss", true),
            (3023, 0, "PoisonSlimeBoss", true),
            (3024, 0, "SlipperySlimeBoss", true),
            (3025, 0, "KingSlime", true),
            (3028, 0, "LavaSlimeBoss", true),
            (3058, 0, "ShamanBoss", false),
            (3090, 0, "BirdBoss", false),
            (3090, 1, "BirdBoss", false),
            (3110, 0, "OctopusBoss", false),
            (3131, 0, "ScarabBoss", false),
            (3145, 0, "HydraBossNature", false),
            (3146, 0, "HydraBossSea", false),
            (3147, 0, "HydraBossDesert", false),
            (3148, 0, "SnakeBossSegment", false),
            (3149, 0, "HydraBossVoid", false),
            (3157, 0, "CoreBoss", false),
            (3168, 0, "WallBoss", false),
            (3183, 0, "GiantCicadaBoss", false),
            (3190, 0, "RobotBoss", false),
            (3190, 1, "RobotBoss", false),
        };
        bool all22Ok = true; string bad22 = "";
        foreach (var b in foundBosses)
        {
            var hit = AIGameFacts.Monster(b.id, b.v, out var gm);
            var t = ThreatFromFacts(b.id, b.v, b.name);
            var cat1 = AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = t, HasMelee = true });
            var catMany = AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 3, Foe = t, HasMelee = true, ManyBody = true });
            var expect = b.slime ? CombatFightCategory.SlimeBoss : CombatFightCategory.Boss;
            if (hit != GameFactsHit.Found || gm == null || gm.isBoss != true || !t.Boss || cat1 != expect || catMany != expect)
            {
                all22Ok = false; bad22 += $" {b.id}:{b.v}({b.name})={hit}/{cat1}/{catMany}";
            }
        }
        Program.Check(foundBosses.Length == 22 && all22Ok, $"CCO C1 bosses: all 22 Found bosses detected and classified as Boss/SlimeBoss even with Mine>1 & ManyBody=true{bad22}");

        // 3025:0 KingSlime has no "Boss" in name, relies on gm.isBoss == true
        Program.Check(!AICombatHandoff.IsBossName("KingSlime") && ThreatFromFacts(3025, 0, "KingSlime").Boss
            && AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = ThreatFromFacts(3025, 0, "KingSlime"), HasMelee = true }) == CombatFightCategory.SlimeBoss,
            "CCO C1 KingSlime (3025:0): no 'Boss' in name, detected via AIGameFacts isBoss=true and classified as SlimeBoss");

        // 3003:0 BossLarva is Ambiguous in AIGameFacts; detected via IsBossName / BossCD and classified as Boss before !Found
        var hit3003 = AIGameFacts.Monster(3003, 0, out var gm3003);
        var larva = ThreatFromFacts(3003, 0, "BossLarva");
        var larvaCat = AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = larva, HasMelee = true, ManyBody = true });
        Program.Check(hit3003 == GameFactsHit.Ambiguous && gm3003 == null && AICombatHandoff.IsBossName("BossLarva") && larva.Boss && larvaCat == CombatFightCategory.Boss,
            $"CCO C1 BossLarva (3003:0): Ambiguous record falls back to IsBossName -> Boss (not UnknownKind/ManyRanged), got {larvaCat}");

        // BossCD standalone positive (Boss=true, Known=false, Facts=None, non-Boss name)
        var cdOnly = new CombatThreatInfo { Name = "CustomGuardian", Known = false, Facts = GameFactsHit.None, Boss = true };
        var cdJump = new CombatThreatInfo { Name = "CustomJumper", Known = false, Facts = GameFactsHit.None, Boss = true, Jump = true };
        Program.Check(!AICombatHandoff.IsBossName(cdOnly.Name)
            && AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = cdOnly, HasMelee = true }) == CombatFightCategory.Boss
            && AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 2, Foe = cdOnly, HasMelee = true, ManyBody = true }) == CombatFightCategory.Boss
            && AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = cdJump, HasMelee = true }) == CombatFightCategory.SlimeBoss,
            "CCO C1 BossCD standalone: Boss=true with Known=false & Facts=None still classifies as Boss/SlimeBoss");

        // 4 boss parts: Found with isBoss != true, caught by IsBossName
        var bossParts = new (int id, string name)[]
        {
            (3092, "BirdBossBeam"),
            (3158, "CoreBossBeam"),
            (3159, "CoreBossOrb"),
            (3170, "WallBossHead"),
        };
        bool partsOk = true; string badParts = "";
        foreach (var bp in bossParts)
        {
            var h = AIGameFacts.Monster(bp.id, 0, out var gm);
            var t = ThreatFromFacts(bp.id, 0, bp.name);
            var c = AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = t, HasMelee = true });
            if (h != GameFactsHit.Found || gm == null || gm.isBoss == true || !AICombatHandoff.IsBossName(bp.name) || !t.Boss || c != CombatFightCategory.Boss || AICombatHandoff.CannotFleeAnswer(c, true) != CombatHandAnswer.FleeRetry)
            {
                partsOk = false; badParts += $" {bp.id}:{bp.name}";
            }
        }
        Program.Check(partsOk, $"CCO C1 boss parts (4): BirdBossBeam/CoreBossBeam/CoreBossOrb/WallBossHead have isBoss!=true in facts but are caught by IsBossName -> Boss & FleeRetry{badParts}");

        // Negative controls: normal cicadas 3181 / 3182 must NOT be flagged as bosses
        var cic1 = ThreatFromFacts(3181, 0, "NatureCicadaEnemy");
        var cic2 = ThreatFromFacts(3182, 0, "DesertCicadaEnemy");
        Program.Check(!AICombatHandoff.IsBossName("NatureCicadaEnemy") && !AICombatHandoff.IsBossName("DesertCicadaEnemy") && !cic1.Boss && !cic2.Boss
            && AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = cic1, HasMelee = true }) == CombatFightCategory.OtherKind
            && AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = cic2, HasMelee = true }) == CombatFightCategory.OtherKind,
            "CCO C1 negative controls: normal cicadas 3181/3182 are not bosses (Boss=false, OtherKind)");

        // ---- 2. KindOneHit: 646 split (attack-only vs explosion-only), 3004:0/1 (64/102), active/disabled snake, two mortar paths
        var attackOnly646 = new GameFactsMonster();
        attackOnly646.attacks.Add(new GameFactsAttack { kind = "explode", damage = 646 });
        int dAt646 = AICombatFacts.KindOneHit(attackOnly646, out string kAt646);

        var explosionOnly646 = new GameFactsMonster();
        explosionOnly646.explosions.Add(new GameFactsExplosion { source = "explodeState", damage = 646 });
        int dEx646 = AICombatFacts.KindOneHit(explosionOnly646, out string kEx646);

        AIGameFacts.Monster(3130, 0, out var g3130);
        int d3130 = AICombatFacts.KindOneHit(g3130, out string k3130);
        var t3130 = AICombatFacts.Taken(AICombatFacts.TakenInFromFacts(g3130, "BombScarab"), P);
        Program.Check(dAt646 == 646 && kAt646 == "explode" && dEx646 == 646 && kEx646 == "explode" && d3130 == 646 && k3130 == "explode" && t3130.Base == 646 && t3130.BaseSrc == "data:explode",
            $"CCO C1 KindOneHit 646: attack-only={dAt646}({kAt646}), explosion-only={dEx646}({kEx646}), 3130={d3130}({k3130}) -> Taken base={t3130.Base} {t3130.BaseSrc}");

        // 3004:0 (64) vs 3004:1 (102) in both orders + disabled patternDamage ignored
        AIGameFacts.Monster(3004, 0, out var g3004v0);
        AIGameFacts.Monster(3004, 1, out var g3004v1);
        int d3004v0 = AICombatFacts.KindOneHit(g3004v0, out string k3004v0);
        int d3004v1 = AICombatFacts.KindOneHit(g3004v1, out string k3004v1);
        int d3004v0b = AICombatFacts.KindOneHit(g3004v0, out _);
        var disabledImpact = new GameFactsMonster();
        disabledImpact.patternDamages.Add(new GameFactsPatternDamage { pattern = "explodeOnImpact.damage", damage = 500, disabled = true });
        int dDisImpact = AICombatFacts.KindOneHit(disabledImpact, out _);
        Program.Check(d3004v0 == 64 && k3004v0 == "explode" && d3004v1 == 102 && k3004v1 == "explode" && d3004v0b == 64 && dDisImpact == 0,
            $"CCO C1 KindOneHit 3004 variation: 3004:0={d3004v0}({k3004v0}), 3004:1={d3004v1}({k3004v1}), disabled={dDisImpact}");

        // Active snake 3153:0 = 189 vs disabled snake 3167:0 = 0
        AIGameFacts.Monster(3153, 0, out var g3153);
        AIGameFacts.Monster(3167, 0, out var g3167);
        int d3153 = AICombatFacts.KindOneHit(g3153, out string k3153);
        int d3167 = AICombatFacts.KindOneHit(g3167, out string k3167);
        Program.Check(d3153 == 189 && k3153 == "snake" && d3167 == 0 && k3167 == "",
            $"CCO C1 KindOneHit snake: active 3153:0={d3153}({k3153}), disabled 3167:0={d3167}('{k3167}')");

        // Both mortar paths preserved + damageObject skipped
        var mortarAtOnly = new GameFactsMonster();
        mortarAtOnly.attacks.Add(new GameFactsAttack { kind = "mortar", damage = 240 });
        mortarAtOnly.attacks.Add(new GameFactsAttack { kind = "damageObject", damage = 999 });
        int dMAt = AICombatFacts.KindOneHit(mortarAtOnly, out string kMAt);

        var mortarFieldOnly = new GameFactsMonster { mortar = new GameFactsMortar { damage = 120 } };
        int dMFld = AICombatFacts.KindOneHit(mortarFieldOnly, out string kMFld);
        AIGameFacts.Monster(3058, 0, out var g3058);
        int d3058 = AICombatFacts.KindOneHit(g3058, out _);
        Program.Check(dMAt == 240 && kMAt == "mortar" && dMFld == 120 && kMFld == "mortar" && d3058 >= 60,
            $"CCO C1 KindOneHit mortar preserved: at.kind==mortar {dMAt}({kMAt}), gm.mortar.damage {dMFld}({kMFld}), ShamanBoss 3058={d3058}");

        // ---- 3. 돌진 분류: 순수 비-보스 돌진 3종(3180/3009/3152) Charge + 혼합 돌진 7종 OtherKind/Guess/GuessCharge
        var pureChargers = new (int id, string name, bool capWindow)[]
        {
            (3180, "MushroomBrute", true),
            (3009, "MushroomEnemy", false),
            (3152, "Mimite", false),
        };
        bool allPureOk = true; string badPure = "";
        foreach (var pc in pureChargers)
        {
            var t = ThreatFromFacts(pc.id, 0, pc.name);
            var tOff = t; tOff.CommitKnown = false;
            var cat = AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = t, HasMelee = true });
            var catOff = AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = tOff, HasMelee = true });
            var sv = AICombatScript.Safety(new[] { t }, 0, true, P, out _);
            var mk = AICombatMany.KindOf(t);
            if (!AICombatCommit.Takes(pc.name) || AICombatCommit.HasCapWindow(pc.name) != pc.capWindow
                || !AICombatScript.CommitOk(t) || cat != CombatFightCategory.Charge || sv != CombatSafety.Ok
                || mk != ManyKind.Charge || AICombatMany.GuessCharge(t)
                || AICombatScript.CommitOk(tOff) || catOff != CombatFightCategory.OtherKind)
            {
                allPureOk = false; badPure += $" {pc.id}:{pc.name}(cat={cat},sv={sv},mk={mk})";
            }
        }
        Program.Check(pureChargers.Length == 3 && allPureOk,
            $"CCO C1 pure chargers (3 IDs: 3180/3009/3152): Takes -> CommitOk -> Charge / ManyKind.Charge; HasCapWindow only on 3180{badPure}");

        var mixedChargers = new (int id, string name)[]
        {
            (3130, "BombScarab"),
            (3140, "DesertBrute"),
            (3181, "NatureCicadaEnemy"),
            (3182, "DesertCicadaEnemy"),
            (3188, "GoldenBombScarab"),
            (3191, "RobotMiner"),
            (3553, "VoidCavelingBrute"),
        };
        bool all7Ok = true; string bad7 = "";
        foreach (var nc in mixedChargers)
        {
            var h = AIGameFacts.Monster(nc.id, 0, out var gm);
            bool hasCharge = gm != null && gm.attacks.Exists(a => a.kind == "charge");
            var t = ThreatFromFacts(nc.id, 0, nc.name);
            var cat = AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = t, HasMelee = true });
            var sv = AICombatScript.Safety(new[] { t }, 0, true, P, out _);
            bool guessMany = AICombatScript.SingleGuessMany(1, t.Boss, sv);
            var catMany = AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = t, HasMelee = true, ManyBody = guessMany });
            var mk = AICombatMany.KindOf(t);
            if (h != GameFactsHit.Found || !hasCharge || AICombatCommit.Takes(nc.name) || AICombatScript.CommitOk(t) || cat != CombatFightCategory.OtherKind || sv != CombatSafety.Unsupported || !guessMany || catMany != CombatFightCategory.ManyRanged || mk != ManyKind.Guess || !AICombatMany.GuessCharge(t))
            {
                all7Ok = false; bad7 += $" {nc.id}:{nc.name}(cat={cat},sv={sv},mk={mk},gc={AICombatMany.GuessCharge(t)})";
            }
        }
        Program.Check(mixedChargers.Length == 7 && all7Ok, $"CCO C1 mixed chargers (7 IDs): all classify as OtherKind -> SingleGuessMany -> ManyRanged / ManyKind.Guess + GuessCharge{bad7}");

        // ---- 4. 1:1 Guess (SingleGuessMany) + 도주/재시도 중 최초 1회 보스 합류 승격 및 재승격 시계 보존
        Program.Check(AICombatScript.SingleGuessMany(1, false, CombatSafety.Unsupported) && AICombatScript.SingleGuessMany(1, false, CombatSafety.UnknownKind)
            && !AICombatScript.SingleGuessMany(1, true, CombatSafety.Unsupported) && !AICombatScript.SingleGuessMany(1, true, CombatSafety.UnknownKind)
            && !AICombatScript.SingleGuessMany(1, false, CombatSafety.Ok) && !AICombatScript.SingleGuessMany(1, false, CombatSafety.NotYet)
            && !AICombatScript.SingleGuessMany(2, false, CombatSafety.ManyThreats),
            "CCO C1 SingleGuessMany: only mine==1 && !anyBoss && (Unsupported|UnknownKind)");

        // Boss joins while already fleeing from a non-boss: promoted once to BossFlee=true, Category=Boss; CannotFleeAnswer -> FleeRetry
        {
            var st = new CombatScriptState(11);
            var obs = new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Melee1 };
            var hi0 = new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Event = true, Candidate = true, LightThreat = true, Now = 1f };
            AICombatScript.Hook(hi0, st, P, _ => obs, () => true, () => false);
            st.Fleeing = true; st.FleeOrder = true; st.FleeHealth = true;
            obs = new CombatObserved { FightOn = true, FightN = 1, Threats = 2, Mine = 2, Safety = CombatSafety.ManyThreats, Category = CombatFightCategory.Boss, LeaveNow = true, LeaveBoss = true, LeaveWhy = "보스 합류", LeaveAnswer = CombatHandAnswer.Flee };
            var hi1 = new CombatHookIn { Supported = true, FightOn = true, FightN = 1, SkillMine = true, Event = true, Candidate = true, LightThreat = true, Now = 2f };
            var o1 = AICombatScript.Hook(hi1, st, P, _ => obs, () => true, () => false);
            Program.Check(o1.Handled && o1.LeaveTake && st.BossFlee && st.BossFlees == 1 && st.Category == CombatFightCategory.Boss && !st.FleeHealth && st.FleeOrder
                && AICombatHandoff.CannotFleeAnswer(st.Category, true, st.BossFlee) == CombatHandAnswer.FleeRetry,
                "CCO C1 boss join during non-boss flee: promoted once to BossFlee=true & Category=Boss; CannotFleeAnswer -> FleeRetry");

            // Re-observing the same boss while already BossFlee=true must NOT re-promote or clobber FleeRetry clock
            st.Fleeing = false; st.FleeOrder = false; st.FleeRetry = true; st.FleeRetryAt = 5f; st.FleeRetryTries = 2; st.FleeRetries = 1;
            obs.LeaveAnswer = CombatHandAnswer.FleeRetry;
            var hi2 = new CombatHookIn { Supported = true, FightOn = true, FightN = 1, SkillMine = true, Event = true, Candidate = true, LightThreat = true, Now = 8f };
            var o2 = AICombatScript.Hook(hi2, st, P, _ => obs, () => true, () => false);
            Program.Check(o2.Handled && !o2.LeaveTake && st.BossFlee && st.BossFlees == 1 && st.FleeRetry && Math.Abs(st.FleeRetryAt - 5f) < 1e-4f && st.FleeRetryTries == 2 && st.FleeRetries == 1 && !st.SafetyHeld,
                "CCO C1 already BossFlee: second boss observation does not re-promote and preserves FleeRetryAt / FleeRetryTries / FleeRetries");
        }

        // Boss joins while already in non-boss FleeRetry: promotes once to SlimeBoss & preserves existing retry clock if still FleeRetry
        {
            var st = new CombatScriptState(12);
            var obs = new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.ManyRanged };
            AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Event = true, Candidate = true, LightThreat = true, Now = 1f }, st, P, _ => obs, () => true, () => false);
            st.FleeRetry = true; st.FleeRetryAt = 3f; st.FleeRetryTries = 1; st.FleeRetries = 1;
            obs = new CombatObserved { FightOn = true, FightN = 1, Threats = 2, Mine = 2, Safety = CombatSafety.ManyThreats, Category = CombatFightCategory.SlimeBoss, LeaveNow = true, LeaveBoss = true, LeaveWhy = "슬라임 보스 합류", LeaveAnswer = CombatHandAnswer.FleeRetry };
            var o = AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 1, SkillMine = true, Event = true, Candidate = true, LightThreat = true, Now = 4f }, st, P, _ => obs, () => true, () => false);
            Program.Check(o.Handled && o.LeaveTake && st.BossFlee && st.BossFlees == 1 && st.Category == CombatFightCategory.SlimeBoss && st.FleeRetry && Math.Abs(st.FleeRetryAt - 3f) < 1e-4f && st.FleeRetryTries == 1 && st.FleeRetries == 1,
                "CCO C1 slime boss joins during non-boss FleeRetry: promoted once to SlimeBoss while preserving FleeRetry clock");
        }

        // ---- 5. Unity 소스 배선 검증 (AICombatSense / AIBrain.CombatScript / Skill / Flee)
        string sense = Code(Src("AICombatSense.cs"));
        int idxVar = sense.IndexOf("var key = (id, variation);", StringComparison.Ordinal);
        int idxLookup = sense.IndexOf("if (_kinds.TryGetValue(key, out var k))", StringComparison.Ordinal);
        int idxFound = sense.IndexOf("if (hit == GameFactsHit.Found && gm != null)", StringComparison.Ordinal);
        int idxBoss = sense.IndexOf("k.Boss = k.Boss || IsBossEntity(em, e, id);", StringComparison.Ordinal);
        Program.Check(sense.Contains("Dictionary<(ObjectID id, int variation), KindInfo> _kinds")
            && sense.Contains("Dictionary<(ObjectID id, int variation), (KindInfo k, float at)> _kindFailed")
            && idxVar > 0 && idxLookup > idxVar
            && idxFound > 0 && idxBoss > idxFound
            && sense.Contains("internal static bool IsBossEntity(EntityManager em, Entity e, ObjectID id)")
            && sense.Contains("em.HasComponent<BossCD>(e)") && sense.Contains("AICombatHandoff.IsBossName(id.ToString())"),
            "CCO C1 wiring (AICombatSense): (ObjectID, variation) keys on _kinds/_kindFailed read before cache lookup; IsBossEntity runs outside Found block");

        string brain = Code(Src("AIBrain.CombatScript.cs")), skill = Code(Src("AICombatScriptSkill.cs")), flee = Code(Src("AICombatScriptSkill.Flee.cs"));
        int catCalls = 0, ci = 0;
        while ((ci = brain.IndexOf("AICombatHandoff.CategoryOf(", ci, StringComparison.Ordinal)) >= 0) { catCalls++; ci += 10; }
        Program.Check(catCalls == 1 && brain.Contains("private static CombatFightCategory CombatScriptCategoryOf(")
            && brain.Contains("if (!anyBoss && (run.Mine.Count > 1 || AICombatScript.SingleGuessMany(run.Mine.Count, anyBoss, safety)))")
            && brain.Contains("AICombatArms.PickRangedQuiet(server, player, -1)")
            && brain.Contains("if (!taking && !(boss && st.FightN == AICombatChoices.N && !st.BossFlee)) return none;")
            && brain.Contains("if (!boss && run.Many) { try { CombatScriptManyTake(server, player, run); }")
            && brain.Contains("AICombatHandoff.CannotFleeAnswer(cat, false, run.St.BossFlee)")
            && brain.Contains("AICombatHandoff.CannotFleeAnswer(cat, CombatScriptSkill.LastResortPick(server, player, run.St, now, run.St.CannotFleeWhy), run.St.BossFlee)")
            && brain.Contains("AICombatHandoff.CannotFleeAnswer(cat, st.HasArm, st.BossFlee)")
            && skill.Contains("AICombatHandoff.CannotFleeAnswer(_st.Category, _st.HasArm, _st.BossFlee)")
            && flee.Contains("AICombatHandoff.CannotFleeAnswer(_st.Category, _st.HasArm, _st.BossFlee)"),
            $"CCO C1 wiring (Brain/Skill/Flee): unified CombatScriptCategoryOf ({catCalls} direct CategoryOf call), !anyBoss guard, LeaveAsk ranged equip, and all 5 CannotFleeAnswer sites pass bossFlee");
    }

    static void RunC2()
    {
        var P = new CombatScriptParams();
        Program.Check(P.GuardMinHitsICanTake == 3 && P.EscapeMaxHitsToLeave == 2 && P.RecoveryMinHitsICanTake == 4
            && Math.Abs(P.RecoveryFullHpRatio - 0.95f) < 1e-4f && Math.Abs(P.MinEngageSeconds - 10.0f) < 1e-4f,
            "CCO C2 params: hits-axis defaults (GuardMin=3, EscapeMax=2, RecoveryMin=4, FullHp=0.95, MinEngage=10s)");

        // ---- 1. After 10s at <=2 hits-to-down: 2 swings left escapes, 1 swing left finishes (single & many) + HeldLeave compatibility
        {
            var s2 = new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 2, WorstHitsICanTake = 2, SumHitsToKill = 2, HasEngageClock = true, EngageElapsed = 10.0f };
            var s1 = s2; s1.TargetHitsToKill = 1; s1.SumHitsToKill = 1;
            var s2OneHit = s2; s2OneHit.WorstHitsICanTake = 1;
            var cS2 = AICombatDecide.EscapeRule(s2, P);
            var cS1 = AICombatDecide.EscapeRule(s1, P);
            var cS2One = AICombatDecide.EscapeRule(s2OneHit, P);
            Program.Check(!cS2.Fight && cS2.Decided && cS2.Health && cS2.Rule == "low-hits-escape"
                && cS1.Fight && cS1.Decided && cS1.Rule == "one-swing-left"
                && !cS2One.Fight && cS2One.Decided && cS2One.Health && cS2One.Rule == "one-hit-down",
                $"CCO C2 single escape: after 10s at <=2 hits, 2-swing-left escapes ({cS2.Rule}/{cS2One.Rule}) while 1-swing-left finishes ({cS1.Rule})");

            var m2 = AICombatDecide.ManyEscape(s2, 2, 5, 1);
            var m1 = AICombatDecide.ManyEscape(s1, 2, 5, 1);
            var m1Last = AICombatDecide.ManyEscape(s1, 2, 0, 1);
            var m1Gone = AICombatDecide.ManyEscape(s1, 2, 5, 1, targetGone: true);
            var cM2 = AICombatDecide.EscapeRule(m2, P);
            var cM1 = AICombatDecide.EscapeRule(m1, P);
            var cM1Last = AICombatDecide.EscapeRule(m1Last, P);
            var cM1G = AICombatDecide.EscapeRule(m1Gone, P);
            Program.Check(m2.TargetHitsToKill == 2 && !cM2.Fight && cM2.Rule == "low-hits-escape"
                && m1.TargetHitsToKill == 1 && !cM1.Fight && cM1.Rule == "low-hits-escape"
                && m1Last.TargetHitsToKill == 1 && cM1Last.Fight && cM1Last.Rule == "one-swing-left"
                && m1Gone.TargetHitsToKill == 5 && !cM1G.Fight && cM1G.Rule == "low-hits-escape",
                $"CCO C2 many escape: multi-foe 1-swing-left finishes only when no other hits remain (others=5 -> {cM1.Rule}, others=0 -> {cM1Last.Rule}, 2-swing -> {cM2.Rule}, targetGone -> {cM1G.Rule})");

            var hlLeave = AICombatDecide.HeldLeave(1, 5, P);
            var hlTwo = AICombatDecide.HeldLeave(1, 2, P);
            var hlOne = AICombatDecide.HeldLeave(1, 1, P);
            var hlSafe = AICombatDecide.HeldLeave(2, 5, P);
            Program.Check(hlLeave.Decided && !hlLeave.Fight && hlLeave.Rule == "one-hit-down"
                && hlTwo.Decided && !hlTwo.Fight && hlTwo.Rule == "one-hit-down"
                && !hlOne.Decided && !hlSafe.Decided,
                "CCO C2 HeldLeave unified boundary: 1-hit-down leaves on >=2 swings left (including 2 swings), stays on 1 swing, ignores 2-hit");
        }

        // ---- 2. RecoveryAllows scope (4+ hits or strong-foe >=95% HP) and uncomputed MaxHp safety
        {
            bool ok4 = AICombatDecide.RecoveryAllows(4, 5, 0.50f, P);
            bool strongFull = AICombatDecide.RecoveryAllows(3, 3, 0.95f, P);
            bool normalFull = AICombatDecide.RecoveryAllows(3, 4, 0.95f, P);
            bool strongLow = AICombatDecide.RecoveryAllows(3, 3, 0.949f, P);
            bool uncompMaxInt = AICombatDecide.RecoveryAllows(3, int.MaxValue, 1.0f, P);
            bool uncompZero = AICombatDecide.RecoveryAllows(3, 0, 1.0f, P);
            bool uncompCur = AICombatDecide.RecoveryAllows(int.MaxValue, 3, 1.0f, P);
            bool zeroRatio = AICombatDecide.RecoveryAllows(3, 3, 0f, P);
            Program.Check(ok4 && strongFull && !normalFull && !strongLow && !uncompMaxInt && !uncompZero && !uncompCur && !zeroRatio,
                "CCO C2 RecoveryAllows: >=4 true, strong-foe full-HP (3/3 @95%) true, normal 4-hit foe @95% false, 94.9% false, uncomputed MaxHp with hpRatio=1 false");

            Program.Check(!AICombatDecide.IsRecoveryFlight(false, false, false)
                && AICombatDecide.IsRecoveryFlight(false, true, false)
                && AICombatDecide.IsRecoveryFlight(false, false, true)
                && AICombatDecide.IsRecoveryFlight(false, true, true),
                "CCO C2 recovery wait stays active while a flee order or flight is active");

            var foughtOn = new CombatScriptState(105) { BaseFight = true, Fleeing = true };
            Program.Check(foughtOn.CancelBaseGeneralFlight(1f)
                && !AICombatDecide.IsRecoveryFlight(false, foughtOn.FleeOrder, foughtOn.Fleeing),
                "CCO C2 FoughtOn resumes recovery checks after base flight cancellation");

            Program.Check(!AICombatDecide.IsRecoveryFlight(true, false, false)
                && !AICombatDecide.IsRecoveryFlight(true, true, false)
                && !AICombatDecide.IsRecoveryFlight(true, false, true)
                && !AICombatDecide.IsRecoveryFlight(true, true, true),
                "CCO C2 a new combat takeover ignores previous flight flags");

            var rwBlock = new CombatEngageFacts { HasWeapon = true, HitsToKill = 4, HitsICanTake = 3, MaxHpHitsICanTake = 4, HpRatio = 0.95f, RecoveryWait = true };
            var rwStrong = rwBlock; rwStrong.MaxHpHitsICanTake = 3;
            var rwDefaultZero = new CombatEngageFacts { HasWeapon = true, HitsToKill = 4, HitsICanTake = 3, HpRatio = 1.0f, RecoveryWait = true };
            var cBlock = AICombatDecide.EngageRule(rwBlock, P);
            var cStrong = AICombatDecide.EngageRule(rwStrong, P);
            var cDef = AICombatDecide.EngageRule(rwDefaultZero, P);
            Program.Check(cBlock.Decided && !cBlock.Fight && cBlock.Health && cBlock.Rule == "recovery-wait-flee"
                && !cStrong.Decided
                && cDef.Decided && !cDef.Fight && cDef.Rule == "recovery-wait-flee",
                "CCO C2 EngageRule recovery-wait: blocks normal foe & struct-default MaxHpHitsICanTake=0, allows strong foe at 95% HP");
        }

        // ---- 3. 10s engage clock, 3 new-foe join scenes (with independent A-only negative), and EntityKey Index+Version reuse
        {
            var keyA = new CombatEntityKey(10, 1);
            var keyB = new CombatEntityKey(20, 1);
            var keyAReused = new CombatEntityKey(10, 2);
            Program.Check(keyA != keyAReused && keyA == new CombatEntityKey(10, 1) && CombatEntityKey.Null.IsNull && !keyA.IsNull,
                "CCO C2 CombatEntityKey: distinguishes Index+Version reuse and Null");

            // Scene 1: B joins and one-hit-downs at join -> immediate escape under 10s
            var st1 = new CombatScriptState(101); st1.BeginFight(1, 0f);
            st1.BeginEngageClock(10f, new[] { keyA });
            bool latched1 = st1.NoteNewThreat(keyB, 1, P);
            var call1 = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 2, TargetHitsToKill = 4, WorstHitsICanTake = 1, SumHitsToKill = 8, HasEngageClock = true, EngageElapsed = 5f, NewFoeOneHitDown = st1.NewFoeOneHitDown }, P);
            Program.Check(latched1 && st1.NewFoeOneHitDown && !call1.Fight && call1.Health && call1.Rule == "new-foe-one-hit-down",
                "CCO C2 new-threat scene 1: new foe B one-hit-down at join latches NewFoeOneHitDown and escapes under 10s");

            // Scene 2: B joins safely (3 hits), later A drops HP so B would 1-hit -> NewFoeOneHitDown stays false, while <=1 immediate escape fires; 2-hit stays held under 10s
            var st2 = new CombatScriptState(102); st2.BeginFight(1, 0f);
            st2.BeginEngageClock(10f, new[] { keyA });
            bool joinSafe = st2.NoteNewThreat(keyB, 3, P);
            bool laterHit = st2.NoteNewThreat(keyB, 1, P);
            var call2 = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 2, TargetHitsToKill = 4, WorstHitsICanTake = 1, SumHitsToKill = 8, HasEngageClock = true, EngageElapsed = 5f, NewFoeOneHitDown = st2.NewFoeOneHitDown }, P);
            var call2Two = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 2, TargetHitsToKill = 4, WorstHitsICanTake = 2, SumHitsToKill = 8, HasEngageClock = true, EngageElapsed = 5f, NewFoeOneHitDown = st2.NewFoeOneHitDown }, P);
            Program.Check(!joinSafe && !laterHit && !st2.NewFoeOneHitDown && call2.Decided && !call2.Fight && call2.Rule == "one-hit-down" && !call2Two.Decided,
                "CCO C2 new-threat scene 2: B joined safely then HP dropped -> NewFoeOneHitDown stays false, <=1 escapes immediately via one-hit-down, ==2 stays held under 10s");

            // Scene 3 (independent negative): Only A (already in TakeFoes) drops HP to 1-hit under 10s -> never latches NewFoeOneHitDown, escapes via one-hit-down; 2-hit stays held
            var st3 = new CombatScriptState(103); st3.BeginFight(1, 0f);
            st3.BeginEngageClock(10f, new[] { keyA });
            bool selfA = st3.NoteNewThreat(keyA, 1, P);
            var callA = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 4, WorstHitsICanTake = 1, SumHitsToKill = 4, HasEngageClock = true, EngageElapsed = 5f, NewFoeOneHitDown = st3.NewFoeOneHitDown }, P);
            var callATwo = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 4, WorstHitsICanTake = 2, SumHitsToKill = 4, HasEngageClock = true, EngageElapsed = 5f, NewFoeOneHitDown = st3.NewFoeOneHitDown }, P);
            Program.Check(!selfA && !st3.NewFoeOneHitDown && callA.Decided && !callA.Fight && callA.Rule == "one-hit-down" && !callATwo.Decided,
                "CCO C2 new-threat scene 3 (independent A-only negative): original A dropping to 1-hit under 10s does not latch, escapes via one-hit-down; 2-hit stays held");

            // Separate state: same Index with bumped Version is recognized as a distinct new threat
            var st3b = new CombatScriptState(104); st3b.BeginFight(1, 0f);
            st3b.BeginEngageClock(10f, new[] { keyA });
            bool reused = st3b.NoteNewThreat(keyAReused, 1, P);
            Program.Check(reused && st3b.NewFoeOneHitDown,
                "CCO C2 EntityKey version reuse: same-index new-version entity is treated as a newly joined threat");
        }

        // ---- 4. Mate-guard pure rules: GuardRule, GuardHelpStop, Pursued/CannotFlee exceptions, GuardTarget lifecycle
        {
            var g3 = new CombatEngageFacts { HasWeapon = true, HitsToKill = 20, HitsICanTake = 3, HpRatio = 0.3f, OnlyOthers = true };
            var g2 = g3; g2.HitsICanTake = 2;
            var gRw3 = g3; gRw3.RecoveryWait = true; gRw3.MaxHpHitsICanTake = 4; gRw3.HpRatio = 0.95f;
            var gRw4 = gRw3; gRw4.HitsICanTake = 4;
            var gRwStrong = gRw3; gRwStrong.MaxHpHitsICanTake = 3;
            var gBoss = g3; gBoss.Boss = true;
            var gNoDmg = g3; gNoDmg.NoDamage = true;
            var gNoWep = g3; gNoWep.HasWeapon = false;
            Program.Check(AICombatDecide.GuardRule(g3, P).Rule == "guard-help" && AICombatDecide.GuardRule(g3, P).Fight
                && AICombatDecide.GuardRule(g2, P).Rule == "guard-avoid" && !AICombatDecide.GuardRule(g2, P).Health
                && AICombatDecide.GuardRule(gRw3, P).Rule == "guard-avoid"
                && AICombatDecide.GuardRule(gRw4, P).Rule == "guard-help"
                && AICombatDecide.GuardRule(gRwStrong, P).Rule == "guard-help"
                && AICombatDecide.GuardRule(gBoss, P).Rule == "guard-avoid"
                && AICombatDecide.GuardRule(gNoDmg, P).Rule == "guard-avoid"
                && AICombatDecide.GuardRule(gNoWep, P).Rule == "guard-avoid",
                "CCO C2 GuardRule: 3-hit allowed (no swings/hp% cap), 2-hit refused, recovery-wait enforces RecoveryAllows, boss/no-damage/no-weapon refused");

            Program.Check(!AICombatDecide.GuardHelpStop(2, 9.9f, P) && AICombatDecide.GuardHelpStop(2, 10.0f, P)
                && AICombatDecide.GuardHelpStop(1, 10.0f, P) && !AICombatDecide.GuardHelpStop(3, 12.0f, P)
                && !AICombatDecide.GuardHelpStop(int.MaxValue, 12.0f, P),
                "CCO C2 GuardHelpStop: continues at 9.9s (2 hits), stops at 10.0s (<=2 hits), continues at >=3 or unknown");

            var pEng = new CombatEngageFacts { HasWeapon = true, HitsToKill = 5, HitsICanTake = 3, MaxHpHitsICanTake = 4, HpRatio = 0.5f, RecoveryWait = true, Pursued = true };
            var cfEng = pEng; cfEng.Pursued = false; cfEng.CannotFlee = true;
            var pEsc = new CombatEscapeFacts { Threats = 2, TargetHitsToKill = 5, WorstHitsICanTake = 1, SumHitsToKill = 9, HasEngageClock = true, EngageElapsed = 12f, NewFoeOneHitDown = true, Pursued = true };
            var cfEsc = pEsc; cfEsc.Pursued = false; cfEsc.CannotFlee = true;
            var pBroken = pEsc; pBroken.WeaponBroken = true;
            Program.Check(AICombatDecide.EngageRule(pEng, P).Rule == "ranged-pursuit" && AICombatDecide.EngageRule(cfEng, P).Rule == "cannot-flee"
                && AICombatDecide.EscapeRule(pEsc, P).Rule == "ranged-pursuit" && AICombatDecide.EscapeRule(cfEsc, P).Rule == "cannot-flee"
                && AICombatDecide.EscapeRule(pBroken, P).Rule == "weapon-broken" && !AICombatDecide.EscapeRule(pBroken, P).Fight,
                "CCO C2 Pursued/CannotFlee: blocks every health leave (including recovery-wait, low-hits, new-foe one-hit) while weapon-broken still leaves");

            var stG = new CombatScriptState(106); stG.BeginFight(1, 0f);
            stG.BeginGuard(new CombatEntityKey(7, 3)); stG.GuardFoes.Add(new CombatEntityKey(8, 1)); stG.GuardMany = true; stG.GuardFailFoe = new CombatEntityKey(8, 1);
            stG.BeginFight(2, 1f);
            Program.Check(!stG.GuardOnly && stG.GuardFoes.Count == 0 && stG.GuardFirst.IsNull && !stG.GuardMany && stG.GuardFailFoe.IsNull, "CCO C2 guard fight's joined enemies: cleared on BeginFight");
        }

        // ---- 5. Production-path scenes via CombatCloseoutScene (SrcCut real brain & skill methods)
        {
            var w = new CombatCloseoutScene.World();
            var pl = new CombatCloseoutScene.Entity { Index = 1, Version = 1 };
            var foeA = new CombatCloseoutScene.Entity { Index = 10, Version = 1 };
            var foeB = new CombatCloseoutScene.Entity { Index = 20, Version = 1 };
            var foeFar = new CombatCloseoutScene.Entity { Index = 30, Version = 1 };
            var foeBoss = new CombatCloseoutScene.Entity { Index = 40, Version = 1 };

            // 5a. Clock 4 transitions + pending FleeCannot -> FightOn resume via production entry points
            {
                var run = new CombatCloseoutScene.CombatScriptRun();
                run.St.BeginFight(1, 1f);
                run.MineFoes.Add(foeA); run.Held = foeA;
                CombatCloseoutScene.AIBrain.ResetBrain(run);

                // (1) Flee takeover -> clock stays unset & health flee sets RecoveryWait; EscapeEnd clears -> attack re-take starts clock
                run.St.FleeOrder = true; run.St.FleeHealth = true;
                CombatCloseoutScene.AIBrain.ApplyTakeoverState(run, 5f);
                bool fleeNoClock = run.St.EngageStartedAt < 0f && run.RecoveryWait;

                run.St.EscapeEnd(9f);
                bool escCleared = run.St.EngageStartedAt < 0f && run.St.TakeFoes.Count == 0 && !run.St.NewFoeOneHitDown;

                run.St.FleeOrder = false; run.St.FleeHealth = false;
                CombatCloseoutScene.AIBrain.ApplyTakeoverState(run, 12f);
                bool retakeClock = Math.Abs(run.St.EngageStartedAt - 12f) < 1e-4f && run.St.TakeFoes.Contains(new CombatEntityKey(10, 1));
                Program.Check(fleeNoClock && escCleared && retakeClock,
                    "CCO C2 production clock (1): flee takeover leaves clock unset & sets RecoveryWait, EscapeEnd clears, re-take starts fresh clock");

                // (3) External restart via Hook does not call ApplyTakeoverState -> preserves EngageStartedAt, TakeFoes, NewFoeOneHitDown
                run.St.InCharge = true;
                run.St.NoteNewThreat(new CombatEntityKey(20, 1), 1, P);
                var obsOk = new CombatObserved { FightOn = true, FightN = 1, Threats = 2, Mine = 2, Safety = CombatSafety.Ok, Category = CombatFightCategory.ManyRanged };
                var oRestart = AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 1, SkillMine = false, Now = 14f }, run.St, P, _ => obsOk, () => true, () => false);
                Program.Check(oRestart.Start && oRestart.StartWhy == "restart"
                    && Math.Abs(run.St.EngageStartedAt - 12f) < 1e-4f
                    && run.St.TakeFoes.Contains(new CombatEntityKey(10, 1))
                    && run.St.TakeFoes.Contains(new CombatEntityKey(20, 1))
                    && run.St.NewFoeOneHitDown,
                    "CCO C2 production clock (3): external restart preserves EngageStartedAt, TakeFoes, and NewFoeOneHitDown");

                // FleeCannot(pending=false) resets clock immediately; FleeCannot(pending=true) defers clock until pending expires,
                // then real Fight/ManyFight escape-order slices run EnsureEngageClock BEFORE Escape so old >10s clock never falsely flees.
                var skill = new CombatCloseoutScene.CombatScriptSkill(run.St);
                run.MineFoes.Clear(); run.MineFoes.Add(foeA); run.MineFoes.Add(foeB);
                skill.RunFleeCannotClock(pending: false, now: 20f);
                bool nonPendingOk = Math.Abs(run.St.EngageStartedAt - 20f) < 1e-4f && !run.St.NewFoeOneHitDown && !run.St.EngageClockPending && run.St.TakeFoes.Count == 2;

                // Single-target pending -> resume via real Fight escape-order slice (EnsureEngageClock -> Escape)
                var runPend = new CombatCloseoutScene.CombatScriptRun();
                runPend.St.BeginFight(2, 10f);
                runPend.MineFoes.Add(foeA); runPend.Held = foeA;
                CombatCloseoutScene.AIBrain.ResetBrain(runPend);
                CombatCloseoutScene.AICombatRules.EscapeTargetHitsToKill = 2;
                CombatCloseoutScene.AICombatRules.EscapeWorstHitsICanTake = 2;
                var skillPend = new CombatCloseoutScene.CombatScriptSkill(runPend.St);
                var tgtPend = new CombatCloseoutScene.AICombatSense.Foe { E = foeA, Name = "Caveling", Dist = 3f, TargetsMe = true };
                var sensePend = new CombatCloseoutScene.AICombatSense.Reads { Hp = 60 };
                sensePend.Foes.Add(tgtPend); sensePend.By[foeA] = tgtPend;

                runPend.St.BeginEngageClock(10f, new[] { new CombatEntityKey(10, 1) });
                runPend.St.NoteNewThreat(new CombatEntityKey(20, 1), 1, P);
                runPend.St.LatchFleePending("① pending", 22f, P);
                skillPend.RunFleeCannotClock(pending: true, now: 22f);
                skillPend.RunFightEscapeOrder(w, pl, sensePend, tgtPend, 22.1f);
                bool keptOldDuringPending = Math.Abs(runPend.St.EngageStartedAt - 10f) < 1e-4f && runPend.St.EngageClockPending && skillPend.LeaveCalls == 0;
                // At 22.4f both pending (0.25s) and CannotFlee expire on a rule tick (>=0.25s after 22.1f): EnsureEngageClock MUST run before Escape.
                skillPend.RunFightEscapeOrder(w, pl, sensePend, tgtPend, 22.4f);
                bool fightResetBeforeEscape = skillPend.LeaveCalls == 0
                    && CombatCloseoutScene.AICombatRules.EscapeCalls == 1
                    && Math.Abs(CombatCloseoutScene.AICombatRules.LastEscapeElapsed) < 1e-4f
                    && Math.Abs(runPend.St.EngageStartedAt - 22.4f) < 1e-4f
                    && !runPend.St.EngageClockPending && !runPend.St.NewFoeOneHitDown;

                // Many-target pending -> resume via real ManyFight escape-order slice (EnsureEngageClock -> Escape)
                var runManyPend = new CombatCloseoutScene.CombatScriptRun();
                runManyPend.St.BeginFight(21, 10f);
                runManyPend.MineFoes.Add(foeA); runManyPend.MineFoes.Add(foeB); runManyPend.Held = foeA;
                CombatCloseoutScene.AIBrain.ResetBrain(runManyPend);
                CombatCloseoutScene.AICombatRules.EscapeTargetHitsToKill = 2;
                CombatCloseoutScene.AICombatRules.EscapeWorstHitsICanTake = 2;
                var skillManyPend = new CombatCloseoutScene.CombatScriptSkill(runManyPend.St);
                var tgtManyB = new CombatCloseoutScene.AICombatSense.Foe { E = foeB, Name = "Caveling", Dist = 4f, TargetsMe = true };
                skillManyPend._mF.Add(tgtPend); skillManyPend._mF.Add(tgtManyB);
                runManyPend.St.BeginEngageClock(10f, new[] { new CombatEntityKey(10, 1) });
                runManyPend.St.LatchFleePending("① pending", 22f, P);
                skillManyPend.RunFleeCannotClock(pending: true, now: 22f);
                skillManyPend.RunManyEscapeOrder(w, pl, sensePend, tgtPend, 22.1f);
                skillManyPend.RunManyEscapeOrder(w, pl, sensePend, tgtPend, 22.4f);
                bool manyResetBeforeEscape = skillManyPend.LeaveCalls == 0
                    && Math.Abs(CombatCloseoutScene.AICombatRules.LastEscapeElapsed) < 1e-4f
                    && Math.Abs(runManyPend.St.EngageStartedAt - 22.4f) < 1e-4f
                    && !runManyPend.St.EngageClockPending;

                Program.Check(nonPendingOk && keptOldDuringPending && fightResetBeforeEscape && manyResetBeforeEscape,
                    "CCO production clock resume: Fight and ManyFight run EnsureEngageClock before Escape on pending expiry so old >10s clock never falsely flees");
            }

            // 5b. Mate-guard production scenes: first-attack BodyInput slot/primary, RecoveryWait clear on takeover, real CheckNewThreatsFor promotion, 3s/10s stop, 8-tile exit, weapon-broken vs 8-tile priority, real KeepRanged no-progress & bag-bow no-room
            {
                // First attack slot handoff runs real Fight / ShootFight slot selection and CombatBody.Step (melee slot 3 & ranged slot 4) + RecoveryWait cleared only on takeover
                var runM = new CombatCloseoutScene.CombatScriptRun();
                runM.St.BeginFight(3, 0f); runM.RecoveryWait = true;
                CombatCloseoutScene.AIBrain.ResetBrain(runM);
                CombatCloseoutScene.AICombatArms.Reset(rangedSlot: 4, meleeSlot: 3);
                CombatCloseoutScene.AIBrain.AssignGuardTake(w, pl, runM, foeA, ThreatFromFacts(3050, 0, "Caveling"), new CombatCloseoutScene.CombatGuardEval { UseRanged = false, ArmSlot = 3 });
                bool meleeAssignedNoClear = runM.St.GuardOnly && runM.St.MeleeSlot == 3 && !runM.St.Ranged && runM.RecoveryWait && runM.St.GuardFoes.Contains(new CombatEntityKey(10, 1)) && runM.St.GuardFirst == new CombatEntityKey(10, 1);
                CombatCloseoutScene.AIBrain.ApplyTakeoverState(runM, 1f);
                var skillM = new CombatCloseoutScene.CombatScriptSkill(runM.St);
                var foeM = new CombatCloseoutScene.AICombatSense.Foe { E = foeA, Name = "Caveling", Pos = new Unity.Mathematics.float3(1.1f, 0f, 0f), Dist = 1.1f, TargetsMe = true, Zone = 2f, CooldownLeft = 2f };
                var senseM = new CombatCloseoutScene.AICombatSense.Reads { Me = Unity.Mathematics.float3.zero, Hp = 100 };
                CombatCloseoutScene.AIBody.HeldSlot = 3;
                var biM = skillM.RunFirstMeleeInput(w, pl, senseM, foeM, default, 1f);
                CombatCloseoutScene.AIBody.HeldSlot = 0;
                var biMWrongHand = skillM.RunFirstMeleeInput(w, pl, senseM, foeM, default, 1.05f);
                bool meleeClearedAndInput = !runM.RecoveryWait && Math.Abs(runM.St.EngageStartedAt - 1f) < 1e-4f
                    && biM.slot == 3 && biM.primary && biMWrongHand.slot == 3 && !biMWrongHand.primary;

                var runR = new CombatCloseoutScene.CombatScriptRun();
                runR.St.BeginFight(4, 0f); runR.RecoveryWait = true;
                CombatCloseoutScene.AIBrain.ResetBrain(runR);
                CombatCloseoutScene.AICombatArms.Reset(rangedSlot: 4, meleeSlot: 3);
                CombatCloseoutScene.AIBrain.AssignGuardTake(w, pl, runR, foeA, ThreatFromFacts(3050, 0, "Caveling"), new CombatCloseoutScene.CombatGuardEval { UseRanged = true, ArmSlot = 4 });
                bool rangedAssigned = runR.St.GuardOnly && runR.St.Ranged && runR.St.RangedSlot == 4 && runR.St.RangedWhy == "guard" && runR.RecoveryWait;
                CombatCloseoutScene.AIBrain.ApplyTakeoverState(runR, 2f);
                var skillR = new CombatCloseoutScene.CombatScriptSkill(runR.St);
                var tgtR = new CombatCloseoutScene.AICombatSense.Foe { E = foeA, Name = "Caveling", Pos = new Unity.Mathematics.float3(5f, 0f, 0f), Dist = 5f, TargetsMe = true, Zone = 2f, CooldownLeft = 2f };
                var senseR = new CombatCloseoutScene.AICombatSense.Reads { Me = Unity.Mathematics.float3.zero, Hp = 100 };
                CombatCloseoutScene.AIBody.HeldSlot = 4;
                var biR = skillR.RunFirstRangedInput(w, pl, senseR, tgtR, default, 2f);
                CombatCloseoutScene.AIBody.HeldSlot = 0;
                var biRWrongHand = skillR.RunFirstRangedInput(w, pl, senseR, tgtR, default, 2.05f);
                bool rangedClearedAndInput = !runR.RecoveryWait && Math.Abs(runR.St.EngageStartedAt - 2f) < 1e-4f
                    && biR.slot == 4 && biR.primary && biRWrongHand.slot == 4 && !biRWrongHand.primary;
                Program.Check(meleeAssignedNoClear && meleeClearedAndInput && rangedAssigned && rangedClearedAndInput,
                    $"CCO production guard takeover: real Fight / ShootFight slot assignment and body step produce first-attack BodyInput (slot & primary) and clear RecoveryWait only on takeover (mA={meleeAssignedNoClear} m={biM.slot}:{biM.primary}/{biMWrongHand.slot}:{biMWrongHand.primary} rA={rangedAssigned} r={biR.slot}:{biR.primary}/{biRWrongHand.slot}:{biRWrongHand.primary})");

                // GuardOnly -> self-defence promotion via real CombatScriptCheckNewThreatsFor: inherits clock, checks only MineFoes using real Taken/HitsICanTake
                runM.St.InCharge = true;
                runM.MineFoes.Clear(); runM.MineFoes.Add(foeB);
                CombatCloseoutScene.AIBrain.ResetBrain(runM);
                var senseProm = new CombatCloseoutScene.AICombatSense.Reads { Hp = 80 };
                var fPromB = new CombatCloseoutScene.AICombatSense.Foe { E = foeB, Name = "HeavyFoe", Dist = 3f, TargetsMe = true, OneHitDamage = 85 };
                var fPromFar = new CombatCloseoutScene.AICombatSense.Foe { E = foeFar, Name = "FarFoe", Dist = 9f, TargetsMe = false, OneHitDamage = 99 };
                senseProm.Foes.Add(fPromB); senseProm.By[foeB] = fPromB;
                senseProm.Foes.Add(fPromFar); senseProm.By[foeFar] = fPromFar;
                CombatCloseoutScene.AIBrain.ObserveGuardPromote(w, pl, senseProm, runM, taking: false, now: 4f);
                Program.Check(!runM.St.GuardOnly && runM.St.GuardFoes.Count == 0 && runM.Held == foeB
                    && Math.Abs(runM.St.EngageStartedAt - 1f) < 1e-4f
                    && runM.St.TakeFoes.Contains(new CombatEntityKey(10, 1))
                    && runM.St.TakeFoes.Contains(new CombatEntityKey(20, 1))
                    && !runM.St.TakeFoes.Contains(new CombatEntityKey(30, 1))
                    && runM.St.NewFoeOneHitDown,
                    "CCO production guard promotion: real CheckNewThreatsFor inherits clock, keeps A known, switches held to B, and latches one-hit-down only for MineFoes");

                // Helper 3s continue vs 10s GuardHelpStop (0 flee, RecoveryWait=true, mode ended)
                var runG = new CombatCloseoutScene.CombatScriptRun();
                runG.St.BeginFight(5, 0f);
                CombatCloseoutScene.AIBrain.ResetBrain(runG);
                CombatCloseoutScene.AICombatArms.Reset(rangedSlot: -1, meleeSlot: 0);
                CombatCloseoutScene.AICombatChoices.Reset(on: true);
                CombatCloseoutScene.AIEdge.TargetsMateFn = e => e == foeA ? MateTarget.Host : MateTarget.None;
                CombatCloseoutScene.AIBrain.AssignGuardTake(w, pl, runG, foeA, ThreatFromFacts(3050, 0, "Caveling"), new CombatCloseoutScene.CombatGuardEval { UseRanged = false, ArmSlot = 0 });
                CombatCloseoutScene.AIBrain.ApplyTakeoverState(runG, 0f);
                var skillG = new CombatCloseoutScene.CombatScriptSkill(runG.St);
                var tgtA = new CombatCloseoutScene.AICombatSense.Foe { E = foeA, Name = "Caveling", Dist = 4f, TargetsMe = false };
                var senseG = new CombatCloseoutScene.AICombatSense.Reads { Hp = 60 }; senseG.Foes.Add(tgtA);
                CombatCloseoutScene.AICombatRules.NextFacts = new CombatFightFacts { Ok = true, HitsICanTake = 2 };

                bool stopAt3s = skillG.RunGuardOnlyStep(w, pl, senseG, ref tgtA, 3f, out _);
                bool contAt3sOk = !stopAt3s && runG.St.GuardOnly && !runG.RecoveryWait && skillG.LeaveCalls == 0 && CombatCloseoutScene.AICombatChoices.EndCalls == 0;

                bool stopAt10s = skillG.RunGuardOnlyStep(w, pl, senseG, ref tgtA, 10f, out _);
                bool stopAt10sOk = stopAt10s && !runG.St.GuardOnly && runG.RecoveryWait && !runG.St.FleeOrder && skillG.LeaveCalls == 0
                    && CombatCloseoutScene.AICombatChoices.EndCalls == 1 && CombatCloseoutScene.AIBrain.SyncOffCalls == 1 && skillG.LastSelfEnd == CombatSelfEnd.ModeEnded;
                Program.Check(contAt3sOk && stopAt10sOk,
                    "CCO production guard scene: continues at 3s (2 hits), stops at 10s with RecoveryWait=true, mode ended, and 0 flee");

                // V4 maintenance: target at 9~13 tiles in view continues (still re-reads TargetsMate), out of view → the quiet: no flight, the common 3 s rule closes the mode
                var runFar = new CombatCloseoutScene.CombatScriptRun();
                runFar.St.BeginFight(6, 0f);
                CombatCloseoutScene.AIBrain.ResetBrain(runFar);
                CombatCloseoutScene.AICombatArms.Reset(rangedSlot: -1, meleeSlot: 0);
                CombatCloseoutScene.AICombatChoices.Reset(on: true);
                int mateReads = 0;
                CombatCloseoutScene.AIEdge.TargetsMateFn = e => { mateReads++; return e == foeA ? MateTarget.Host : MateTarget.None; };
                CombatCloseoutScene.AIBrain.AssignGuardTake(w, pl, runFar, foeA, ThreatFromFacts(3050, 0, "Caveling"), new CombatCloseoutScene.CombatGuardEval { UseRanged = false, ArmSlot = 0 });
                var skillFar = new CombatCloseoutScene.CombatScriptSkill(runFar.St);
                var tgtInView9 = new CombatCloseoutScene.AICombatSense.Foe { E = foeA, Name = "Caveling", Pos = new Unity.Mathematics.float3(9f, 0f, 0f), Dist = 9f, TargetsMe = false };
                var senseFar = new CombatCloseoutScene.AICombatSense.Reads(); senseFar.Foes.Add(tgtInView9);
                bool keptAt9 = !skillFar.RunGuardOnlyStep(w, pl, senseFar, ref tgtInView9, 2f, out _) && runFar.St.GuardOnly && mateReads == 1;
                var tgtInView13 = new CombatCloseoutScene.AICombatSense.Foe { E = foeA, Name = "Caveling", Pos = new Unity.Mathematics.float3(13f, 0f, 0f), Dist = 13f, TargetsMe = false };
                senseFar.Foes.Clear(); senseFar.Foes.Add(tgtInView13);
                bool keptAt13 = !skillFar.RunGuardOnlyStep(w, pl, senseFar, ref tgtInView13, 2.5f, out _) && runFar.St.GuardOnly && mateReads == 2;
                var tgtOutView = new CombatCloseoutScene.AICombatSense.Foe { E = foeA, Name = "Caveling", Pos = new Unity.Mathematics.float3(15f, 0f, 0f), Dist = 15f, TargetsMe = false };
                senseFar.Foes.Clear(); senseFar.Foes.Add(tgtOutView);
                bool outQuiet = skillFar.RunGuardOnlyStep(w, pl, senseFar, ref tgtOutView, 3f, out var biQuiet) && tgtOutView == null && runFar.St.GuardOnly
                    && runFar.Held == CombatCloseoutScene.Entity.Null && !biQuiet.primary && CombatCloseoutScene.AICombatChoices.EndCalls == 0;
                CombatCloseoutScene.AICombatChoices.UseModeRule = true;
                bool onAt54 = CombatCloseoutScene.AICombatChoices.Observe(w, false, 5.4f, "script"), offAt55 = !CombatCloseoutScene.AICombatChoices.Observe(w, false, 5.5f, "script");
                Program.Check(keptAt9 && keptAt13 && outQuiet && onAt54 && offAt55 && !runFar.St.FleeOrder && !runFar.RecoveryWait && skillFar.LeaveCalls == 0,
                    "CCO production guard V4 view exit: target at 9 & 13 tiles in view continues (re-reading TargetsMate); out of view strikes nobody, does not flee, and the common rule closes the mode 3 s after the last frame it was helped against");

                // Priority check: weapon broken (no melee/ranged spare) overlapping with out-of-view exit -> step 3 flees BEFORE step 4
                var runBrk = new CombatCloseoutScene.CombatScriptRun();
                runBrk.St.BeginFight(7, 0f);
                CombatCloseoutScene.AIBrain.ResetBrain(runBrk);
                CombatCloseoutScene.AICombatArms.Reset(rangedSlot: -1, meleeSlot: 0, meleeBroken: true);
                CombatCloseoutScene.AICombatChoices.Reset(on: true);
                CombatCloseoutScene.AIBrain.AssignGuardTake(w, pl, runBrk, foeA, ThreatFromFacts(3050, 0, "Caveling"), new CombatCloseoutScene.CombatGuardEval { UseRanged = false, ArmSlot = 0 });
                var skillBrk = new CombatCloseoutScene.CombatScriptSkill(runBrk.St);
                var tgtBrk = new CombatCloseoutScene.AICombatSense.Foe { E = foeA, Name = "Caveling", Pos = new Unity.Mathematics.float3(15f, 0f, 0f), Dist = 15f, TargetsMe = false };
                var senseBrk = new CombatCloseoutScene.AICombatSense.Reads(); senseBrk.Foes.Add(tgtBrk);
                bool brkFled = skillBrk.RunGuardOnlyStep(w, pl, senseBrk, ref tgtBrk, 2f, out _);
                Program.Check(brkFled && runBrk.St.FleeOrder && skillBrk.LeaveCalls == 1 && CombatCloseoutScene.AICombatChoices.EndCalls == 0,
                    "CCO production guard priority: all weapons broken with no spare flees even when overlapping with out-of-view exit");

                // Healthy ranged weapon + ranged no-progress via real KeepRanged -> this foe alone is held off 15 s, 0 flee, the mode's own rule ends the fight
                var runNoProg = new CombatCloseoutScene.CombatScriptRun();
                runNoProg.St.BeginFight(8, 0f);
                CombatCloseoutScene.AIBrain.ResetBrain(runNoProg);
                CombatCloseoutScene.AICombatArms.Reset(rangedSlot: 1, meleeSlot: -1, rangedBroken: false);
                CombatCloseoutScene.AICombatChoices.Reset(on: true);
                CombatCloseoutScene.AIEdge.TargetsMateFn = e => e == foeA ? MateTarget.Host : MateTarget.None;
                CombatCloseoutScene.AIBrain.AssignGuardTake(w, pl, runNoProg, foeA, ThreatFromFacts(3050, 0, "Caveling"), new CombatCloseoutScene.CombatGuardEval { UseRanged = true, ArmSlot = 1 });
                runNoProg.St.TargetHpAt = 0f;
                var skillNoProg = new CombatCloseoutScene.CombatScriptSkill(runNoProg.St);
                skillNoProg.SetRangedStretch(shots: 3, stretchAt: 0f);
                var tgtNP = new CombatCloseoutScene.AICombatSense.Foe { E = foeA, Name = "Caveling", Dist = 5f, TargetsMe = false };
                var senseNP = new CombatCloseoutScene.AICombatSense.Reads(); senseNP.Foes.Add(tgtNP);
                bool npFailed = skillNoProg.RunGuardOnlyStep(w, pl, senseNP, ref tgtNP, 9f, out _);
                Program.Check(npFailed && !runNoProg.St.FleeOrder && skillNoProg.LeaveCalls == 0 && CombatCloseoutScene.AICombatChoices.EndCalls == 0
                    && runNoProg.St.GuardOnly && runNoProg.St.GuardFoes.Count == 0 && runNoProg.St.GuardFailFoe == new CombatEntityKey(10, 1)
                    && runNoProg.GuardBreachCooldowns.IsApproachHeld(new CombatEntityKey(10, 1), 23.9f) && !runNoProg.GuardBreachCooldowns.IsApproachHeld(new CombatEntityKey(10, 1), 24.1f),
                    "CCO production guard ranged no-progress: real KeepRanged with healthy bow holds that foe off for 15 s without fleeing or closing the mode");

                // Healthy bow in bag (slot 12) when hotbar is full (ToHotbar=-1) -> weaponLost=false -> the help against this foe fails, 0 flee; broken bag bow -> flee
                var runBagBow = new CombatCloseoutScene.CombatScriptRun();
                runBagBow.St.BeginFight(81, 0f);
                CombatCloseoutScene.AIBrain.ResetBrain(runBagBow);
                CombatCloseoutScene.AICombatArms.Reset(rangedSlot: 12, meleeSlot: -1, rangedBroken: false, hotbarMoveResult: -1);
                CombatCloseoutScene.AICombatChoices.Reset(on: true);
                CombatCloseoutScene.AIEdge.TargetsMateFn = e => e == foeA ? MateTarget.Host : MateTarget.None;
                CombatCloseoutScene.AIBrain.AssignGuardTake(w, pl, runBagBow, foeA, ThreatFromFacts(3050, 0, "Caveling"), new CombatCloseoutScene.CombatGuardEval { UseRanged = true, ArmSlot = 12 });
                var skillBagBow = new CombatCloseoutScene.CombatScriptSkill(runBagBow.St);
                var tgtBag = new CombatCloseoutScene.AICombatSense.Foe { E = foeA, Name = "Caveling", Dist = 5f, TargetsMe = false };
                var senseBag = new CombatCloseoutScene.AICombatSense.Reads(); senseBag.Foes.Add(tgtBag);
                bool bagBowFailed = skillBagBow.RunGuardOnlyStep(w, pl, senseBag, ref tgtBag, 2f, out _);
                bool healthyBagNoFlee = bagBowFailed && !runBagBow.St.FleeOrder && !runBagBow.RecoveryWait && skillBagBow.LeaveCalls == 0 && CombatCloseoutScene.AICombatChoices.EndCalls == 0
                    && runBagBow.St.GuardOnly && runBagBow.St.GuardFoes.Count == 0;

                var runBagBroken = new CombatCloseoutScene.CombatScriptRun();
                runBagBroken.St.BeginFight(82, 0f);
                CombatCloseoutScene.AIBrain.ResetBrain(runBagBroken);
                CombatCloseoutScene.AICombatArms.Reset(rangedSlot: 12, meleeSlot: -1, rangedBroken: true, hotbarMoveResult: -1);
                CombatCloseoutScene.AICombatChoices.Reset(on: true);
                CombatCloseoutScene.AIEdge.TargetsMateFn = e => e == foeA ? MateTarget.Host : MateTarget.None;
                CombatCloseoutScene.AIBrain.AssignGuardTake(w, pl, runBagBroken, foeA, ThreatFromFacts(3050, 0, "Caveling"), new CombatCloseoutScene.CombatGuardEval { UseRanged = true, ArmSlot = 12 });
                var skillBagBroken = new CombatCloseoutScene.CombatScriptSkill(runBagBroken.St);
                bool bagBrokenFled = skillBagBroken.RunGuardOnlyStep(w, pl, senseBag, ref tgtBag, 2f, out _);
                bool brokenBagFlees = bagBrokenFled && runBagBroken.St.FleeOrder && skillBagBroken.LeaveCalls == 1;
                Program.Check(healthyBagNoFlee && brokenBagFlees,
                    "CCO production bag bow with full hotbar: healthy bag bow fails the help against this foe with 0 flee (weaponLost=false), broken bag bow flees");

                // Boss join overrides weapon-broken in the same frame (step 1 before step 3)
                var runBoss = new CombatCloseoutScene.CombatScriptRun();
                runBoss.St.BeginFight(9, 0f);
                CombatCloseoutScene.AIBrain.ResetBrain(runBoss);
                CombatCloseoutScene.AICombatArms.Reset(rangedSlot: -1, meleeSlot: 0, meleeBroken: true);
                CombatCloseoutScene.AICombatChoices.Reset(on: true);
                CombatCloseoutScene.AIBrain.AssignGuardTake(w, pl, runBoss, foeA, ThreatFromFacts(3050, 0, "Caveling"), new CombatCloseoutScene.CombatGuardEval { UseRanged = false, ArmSlot = 0 });
                var skillBoss = new CombatCloseoutScene.CombatScriptSkill(runBoss.St);
                var tgtB1 = new CombatCloseoutScene.AICombatSense.Foe { E = foeA, Name = "Caveling", Dist = 4f, TargetsMe = false };
                var bossFoe = new CombatCloseoutScene.AICombatSense.Foe { E = foeBoss, Id = CombatCloseoutScene.ObjectID.SlimeBoss, Name = "SlimeBoss", Dist = 6f, TargetsMe = true, Kind = new CombatCloseoutScene.AICombatSense.KindInfo { Boss = true, Jump = true } };
                var senseBoss = new CombatCloseoutScene.AICombatSense.Reads(); senseBoss.Foes.Add(tgtB1); senseBoss.Foes.Add(bossFoe);
                bool bossFled = skillBoss.RunGuardOnlyStep(w, pl, senseBoss, ref tgtB1, 2f, out _);
                Program.Check(bossFled && runBoss.St.BossFlee && runBoss.St.LeaveRule == "boss:leave" && runBoss.St.Category == CombatFightCategory.SlimeBoss && skillBoss.LeaveCalls == 1,
                    "CCO production guard priority: boss join takes precedence over weapon-broken");
            }

            // 5c. Non-combat 95% RecoveryWait clear (real threat observation) & no resurrection on health flight end
            {
                // Health flight escape must NOT re-enable RecoveryWait if it was cleared mid-flight
                var runEsc = new CombatCloseoutScene.CombatScriptRun();
                runEsc.St.BeginFight(10, 0f);
                runEsc.St.FleeOrder = true; runEsc.St.FleeHealth = true;
                CombatCloseoutScene.AIBrain.ResetBrain(runEsc);
                CombatCloseoutScene.AIBrain.ApplyTakeoverState(runEsc, 1f);
                bool setOnStart = runEsc.RecoveryWait;
                runEsc.Ep.Take(10, 10, 1f, 0f, 0f);
                runEsc.Ep.BeginFlight(1f, 0f, 0f, CombatFleeCause.Health);
                CombatCloseoutScene.AIBrain.SetCombatRecoveryWait(false, "combat-worst-allows");
                CombatCloseoutScene.AIBrain.FlightEndAt(runEsc, CombatFlightEnd.Escaped, "어그로 풀림", 5f, 10f, 0f, "self");
                bool stayedClearedOnEscape = !runEsc.RecoveryWait;
                Program.Check(setOnStart && stayedClearedOnEscape,
                    "CCO production RecoveryWait lifecycle: set on health-flee start, not resurrected when flight ends with Escaped");

                var runNc = new CombatCloseoutScene.CombatScriptRun { RecoveryWait = true };
                CombatCloseoutScene.AIBrain.ResetBrain(runNc, maxHp: 100);
                CombatCloseoutScene.AICombatChoices.Reset(on: false);

                // Scene 2: mate-targeting foe B within 8 tiles (even if ObserveThreat returns false due to guard-avoid) keeps RecoveryWait=true at 95% HP
                CombatCloseoutScene.AIEdge.ObserveThreatFn = (e, d) => false;
                CombatCloseoutScene.AIEdge.TargetsMateFn = e => e == foeB ? MateTarget.Host : MateTarget.None;
                var senseMateNear = new CombatCloseoutScene.AICombatSense.Reads { Hp = 95 };
                senseMateNear.Foes.Add(new CombatCloseoutScene.AICombatSense.Foe { E = foeB, Dist = 6f, TargetsMe = false });
                CombatCloseoutScene.AIBrain.CheckNonCombatRecovery(w, pl, senseMateNear, runNc, 10f);
                bool keptWithMateNear = runNc.RecoveryWait;

                // Scene 3: open-line straight shooter C (ObserveThreat=false, TargetsMate=None) keeps RecoveryWait=true at 95% and 100% HP
                CombatCloseoutScene.AIEdge.ObserveThreatFn = (e, d) => false;
                CombatCloseoutScene.AIEdge.TargetsMateFn = null;
                var shooterKind = new CombatCloseoutScene.AICombatSense.KindInfo { Known = true, Melee = true, Range = true, RangeMax = 12f, RangeP = new RangeProfile { Straight = true, RangeMax = 12f } };
                var senseShooterC = new CombatCloseoutScene.AICombatSense.Reads { Hp = 95 };
                senseShooterC.Foes.Add(new CombatCloseoutScene.AICombatSense.Foe { E = foeFar, Name = "CavelingScholar", Dist = 9f, TargetsMe = true, Blocked = false, RangeStraight = true, RangeRead = true, Kind = shooterKind });
                CombatCloseoutScene.AIBrain.CheckNonCombatRecovery(w, pl, senseShooterC, runNc, 10.5f);
                bool keptWithOpenShooter95 = runNc.RecoveryWait;
                senseShooterC.Hp = 100;
                CombatCloseoutScene.AIBrain.CheckNonCombatRecovery(w, pl, senseShooterC, runNc, 10.8f);
                bool keptWithOpenShooter100 = runNc.RecoveryWait;

                // Reachable combat threat (ObserveThreat=true) keeps RecoveryWait=true at 100% HP
                CombatCloseoutScene.AIEdge.ObserveThreatFn = (e, d) => e == foeB;
                var senseThreat = new CombatCloseoutScene.AICombatSense.Reads { Hp = 100 };
                senseThreat.Foes.Add(new CombatCloseoutScene.AICombatSense.Foe { E = foeB, Dist = 5f, TargetsMe = true });
                CombatCloseoutScene.AIBrain.CheckNonCombatRecovery(w, pl, senseThreat, runNc, 11f);
                bool keptWithThreat = runNc.RecoveryWait;

                // 94% HP with 0 threats keeps RecoveryWait=true
                CombatCloseoutScene.AIEdge.ObserveThreatFn = (e, d) => false;
                var senseLowHp = new CombatCloseoutScene.AICombatSense.Reads { Hp = 94 };
                CombatCloseoutScene.AIBrain.CheckNonCombatRecovery(w, pl, senseLowHp, runNc, 12f);
                bool keptUnder95 = runNc.RecoveryWait;

                // Scene 1: unreachable melee foe A 10 tiles away (ObserveThreat=false, TargetsMate=None, non-shooter) at 95% HP clears RecoveryWait
                var senseUnreachableA = new CombatCloseoutScene.AICombatSense.Reads { Hp = 95 };
                senseUnreachableA.Foes.Add(new CombatCloseoutScene.AICombatSense.Foe { E = foeA, Dist = 10f, TargetsMe = true });
                CombatCloseoutScene.AIBrain.CheckNonCombatRecovery(w, pl, senseUnreachableA, runNc, 13f);
                bool clearedWithUnreachableA = !runNc.RecoveryWait;

                Program.Check(keptWithMateNear && keptWithOpenShooter95 && keptWithOpenShooter100 && keptWithThreat && keptUnder95 && clearedWithUnreachableA,
                    "CCO production non-combat 95% recovery clear: unreachable 10-tile melee A clears, while 8-tile mate threat B and open-line straight shooter C keep RecoveryWait");
            }
        }

        // ---- 6. Unity source wiring checks (C2 boundaries, bounded method guards, single latch, legacy FleeRest removal)
        {
            string coreScript = Code(Src("Core/AICombatScript.cs"));
            string coreFlee = Code(Src("Core/AICombatFlee.cs"));
            string coreHandoff = Code(Src("Core/AICombatHandoff.cs"));
            Program.Check(!coreScript.Contains("Unity.Entities")
                && coreScript.Contains("public readonly struct CombatEntityKey")
                && coreScript.Contains("public readonly HashSet<CombatEntityKey> GuardFoes = new HashSet<CombatEntityKey>();") && !coreScript.Contains("GuardTarget")
                && !coreScript.Contains("HealthFleeRestSeconds") && !coreScript.Contains("RestNoHealthLeave") && !coreScript.Contains("FleeAgains")
                && !coreFlee.Contains("FleeRest(")
                && !coreHandoff.Contains("FleeRestAnswer") && !coreHandoff.Contains("FleeRest"),
                "CCO C2 Core boundary & FleeRest removal: Unity-free CombatEntityKey and all legacy FleeRest symbols removed");

            string rules = Code(Src("AICombatRules.cs"));
            Program.Check(rules.Contains("public static bool EvaluateGuardHelp(")
                && rules.Contains("if (reach.kind == ReachKind.Open)")
                && rules.Contains("int rslot = AICombatArms.PickRangedQuiet(server, player, -1);")
                && rules.Contains("!d.NoDamage && d.PerSwingLow > 0")
                && rules.Contains("!rd.NoDamage && rd.PerSwingLow > 0")
                && rules.Contains("myMaxHp > 0 ? AICombatFacts.HitsICanTake(myMaxHp, oneHit) : int.MaxValue")
                && rules.Contains("COMBAT-SCRIPT min-hold")
                && !rules.Contains("SetCombatRecoveryWait(")
                && !rules.Contains("RestNoHealthLeave"),
                "CCO C2 wiring (AICombatRules): EvaluateGuardHelp, min-hold log, no eager SetCombatRecoveryWait inside Escape, RestNoHealthLeave removed");

            string reach = Code(Src("AIEdge.Reach.cs"));
            Program.Check(reach.Contains("if (dist > range && !keepingGuard && !baseBypassRange) return null;")
                && reach.Contains("if (!AIBrain.CombatScriptIsGuarding(e))")
                && reach.Contains("AICombatRules.EvaluateGuardHelp(server, player, e, id, pos, dist, reach, now, AIBrain.CombatScriptRecoveryWait, out var ev)")
                && reach.Contains("EDGE guard-avoid"),
                "CCO C2 wiring (AIEdge.Reach): 8-tile cap for new entry, V4 in-view maintenance skips EvaluateGuardHelp via CombatScriptIsGuarding, entry avoids with EDGE guard-avoid");

            string apr = Code(Src("AIApproachRules.cs"));
            int jp = apr.IndexOf("static bool JudgePre(", StringComparison.Ordinal);
            int jl = apr.IndexOf("static bool JudgeLoop(", StringComparison.Ordinal);
            int jEnd = jl > 0 ? apr.IndexOf("static void SaySkip(", jl, StringComparison.Ordinal) : -1;
            int jpGuard = jp > 0 && jl > jp ? apr.IndexOf("if (AIBrain.CombatScriptRecoveryWait) return false;", jp, jl - jp, StringComparison.Ordinal) : -1;
            int jlGuard = jl > 0 && jEnd > jl ? apr.IndexOf("if (AIBrain.CombatScriptRecoveryWait) return false;", jl, jEnd - jl, StringComparison.Ordinal) : -1;
            Program.Check(jpGuard > jp && jpGuard < jl && jlGuard > jl && jlGuard < jEnd,
                "CCO C2 wiring (AIApproachRules): RecoveryWait guard present inside both JudgePre and JudgeLoop method bodies");

            string brain = Code(Src("AIBrain.CombatScript.cs"));
            Program.Check(brain.Contains("internal static bool CombatScriptRecoveryWait")
                && brain.Contains("internal static bool CombatScriptIsGuarding(Entity e)")
                && brain.Contains("internal static void SyncCombatModeOff()")
                && brain.Contains("internal static void ReportCombatUpper(World server, Entity player, string text, bool immediate)")
                && brain.Contains("AIPlanner.RequestReplan(server, player, ev, aboutGoal: false)")
                && brain.Contains("AIPlanner.AddEventRecord(ev, force: true, preserveGoalRev: true)")
                && brain.Contains("if (holding && !st.GuardOnly && (name == \"targetsMeOff\" || (name == \"targetsMe\" && !newTargetsMe))) continue;")
                && brain.Contains("guardOnly=1")
                && brain.Contains("RecoveryFleeRepeats")
                && brain.Contains("4대 이상 또는 95% 완충(강적) 전 재교전 보류")
                && !brain.Contains("CombatScriptCheckNewThreats(")
                && !brain.Contains("CombatScriptMineKeysNow(")
                && !brain.Contains("CombatScriptFleeRestNow") && !brain.Contains("AICombatFlee.FleeRest(") && !brain.Contains("fleerest"),
                "CCO C2 wiring (AIBrain.CombatScript): single MineFoes new-threat latch, GuardOnly takeover/promotion, RecoveryFleeRepeats, legacy FleeRest removed");

            string skill = Code(Src("AICombatScriptSkill.cs")), flee = Code(Src("AICombatScriptSkill.Flee.cs")), many = Code(Src("AICombatScriptSkill.Many.cs")), jump = Code(Src("AICombatScriptSkill.Jump.cs")), shoot = Code(Src("AICombatScriptSkill.Shoot.cs"));
            Program.Check(skill.Contains("private bool GuardOnlyStep(")
                && skill.Contains("private BodyInput EndGuardHelp(")
                && skill.Contains("private void EnsureEngageClock(")
                && skill.Contains("AIBrain.SetCombatRecoveryWait(true, \"health-flee-start\")")
                && skill.Contains("AIBrain.SetCombatRecoveryWait(true, \"guard-help-stop\")")
                && skill.Contains("AIBrain.SyncCombatModeOff();")
                && !skill.Contains("CombatScriptCheckNewThreats(")
                && !skill.Contains("RestNoHealthLeave") && !skill.Contains("CombatScriptFleeRestNow") && !skill.Contains("fleerest")
                && flee.Contains("FleeCannotClock(pending, now);")
                && many.Contains("if (_st.GuardOnly && GuardOnlyStep(")
                && many.Contains("return HandleGuardApproachFail(")
                && many.Contains("EnsureEngageClock(now);")
                && many.Contains("bool guardT = _st.GuardOnly && GuardHelpables(server, player, sense, now).Contains(f);") && many.Contains("NoTarget = (_st.GuardOnly && f.E != AIBrain.CombatScriptHeld) || dodgeOnlySide")
                && jump.Contains("if (_st.GuardOnly)") && jump.Contains("return HandleGuardApproachFail(")
                && shoot.Contains("if (_st.GuardOnly) return EndGuardHelp(")
                && !many.Contains("RestNoHealthLeave") && !many.Contains("CombatScriptFleeRestNow"),
                "CCO C2 wiring (Skill/Flee/Many/Jump/Shoot): GuardOnlyStep 5-priority exit, EndGuardHelp for jump/ranged no-progress, health-flee RecoveryWait on start, EnsureEngageClock after pending");
        }
        RunBossLeaveRecords(P);
    }

    static void RunC1T1()
    {
        var w = new CombatCloseoutScene.World();
        var p = new CombatCloseoutScene.Entity { Index = 1, Version = 1 };
        var foeE = new CombatCloseoutScene.Entity { Index = 42, Version = 1 };
        var foeBossE = new CombatCloseoutScene.Entity { Index = 43, Version = 1 };
        var noGuard = new List<(CombatCloseoutScene.Entity e, CombatCloseoutScene.ObjectID id, Unity.Mathematics.float3 pos, float dist)>();

        // (1) Mixed pack with a boss (Mine and MineFoes aligned in identical order): real ObserveTail + real CombatScriptLeave returns Boss flight without equipping ranged ManyTake
        {
            var run = new CombatCloseoutScene.CombatScriptRun();
            run.St.BeginFight(1, 0f);
            CombatCloseoutScene.AIBrain.ResetBrain(run);
            CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 1);
            CombatCloseoutScene.AICombatArms.Reset(rangedSlot: 1, meleeSlot: 0);
            run.Mine.Add(ThreatFromFacts(3050, 0, "Caveling"));
            run.Mine.Add(ThreatFromFacts(3003, 0, "BossLarva"));
            run.MineEntity = foeE;
            run.MineFoes.Add(foeE);
            run.MineFoes.Add(foeBossE);
            var fNormal = new CombatCloseoutScene.AICombatSense.Foe { E = foeE, Id = CombatCloseoutScene.ObjectID.Caveling, Name = "Caveling", Dist = 3f, TargetsMe = true };
            var fBoss = new CombatCloseoutScene.AICombatSense.Foe { E = foeBossE, Id = CombatCloseoutScene.ObjectID.BossLarva, Name = "BossLarva", Dist = 5f, TargetsMe = true, Kind = new CombatCloseoutScene.AICombatSense.KindInfo { Boss = true } };
            CombatCloseoutScene.AICombatSense.Cur.Foes.Add(fNormal); CombatCloseoutScene.AICombatSense.Cur.By[foeE] = fNormal;
            CombatCloseoutScene.AICombatSense.Cur.Foes.Add(fBoss); CombatCloseoutScene.AICombatSense.Cur.By[foeBossE] = fBoss;

            var obs = CombatCloseoutScene.AIBrain.ObserveTail(w, p, 1f, run, taking: true, noGuard);
            bool fleePathOk = !run.Many && !run.ManyRanged && run.ManySlot == -1
                && obs.LeaveNow && obs.LeaveBoss && obs.LeaveAnswer == CombatHandAnswer.Flee
                && obs.Safety == CombatSafety.ManyThreats && obs.Category == CombatFightCategory.Boss
                && run.Held == foeBossE && run.BossId == foeBossE.Index && run.BossName == "BossLarva"
                && !run.St.Ranged && run.St.RangedSlot == -1 && run.St.MeleeSlot == 0 && CombatCloseoutScene.AICombatArms.ManyTakePickCalls == 0;

            // Blocked boss escape in mixed pack returns FleeRetry through real CombatScriptLeave
            var runBlocked = new CombatCloseoutScene.CombatScriptRun();
            runBlocked.St.BeginFight(11, 0f);
            CombatCloseoutScene.AIBrain.ResetBrain(runBlocked);
            CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 11);
            CombatCloseoutScene.AICombatArms.Reset(rangedSlot: 1, meleeSlot: 0);
            CombatCloseoutScene.CombatScriptSkill.NextFleeCanStart = false;
            runBlocked.Mine.Add(ThreatFromFacts(3050, 0, "Caveling"));
            runBlocked.Mine.Add(ThreatFromFacts(3003, 0, "BossLarva"));
            runBlocked.MineEntity = foeE;
            runBlocked.MineFoes.Add(foeE);
            runBlocked.MineFoes.Add(foeBossE);
            CombatCloseoutScene.AICombatSense.Cur.Foes.Add(fNormal); CombatCloseoutScene.AICombatSense.Cur.By[foeE] = fNormal;
            CombatCloseoutScene.AICombatSense.Cur.Foes.Add(fBoss); CombatCloseoutScene.AICombatSense.Cur.By[foeBossE] = fBoss;
            var obsBlocked = CombatCloseoutScene.AIBrain.ObserveTail(w, p, 1.5f, runBlocked, taking: true, noGuard);
            bool retryPathOk = obsBlocked.LeaveNow && obsBlocked.LeaveBoss && obsBlocked.LeaveAnswer == CombatHandAnswer.FleeRetry
                && obsBlocked.Category == CombatFightCategory.Boss && !runBlocked.St.Ranged && runBlocked.St.RangedSlot == -1 && runBlocked.St.MeleeSlot == 0;

            Program.Check(fleePathOk && retryPathOk,
                $"CCO ObserveTail + real CombatScriptLeave mixed pack with boss: LeaveNow={obs.LeaveNow}, LeaveBoss={obs.LeaveBoss}, ans={obs.LeaveAnswer}/{obsBlocked.LeaveAnswer}, cat={obs.Category}, melee={run.St.MeleeSlot}, ranged={run.St.RangedSlot}");
        }

        // (2a) Single unsupported non-boss (BombScarab) WITH bow -> ObserveTail itself invokes CombatScriptManyTake and returns ManyRanged with slot 1
        {
            var run = new CombatCloseoutScene.CombatScriptRun();
            run.St.BeginFight(2, 0f);
            CombatCloseoutScene.AIBrain.ResetBrain(run);
            CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 2);
            CombatCloseoutScene.AICombatArms.Reset(rangedSlot: 1, meleeSlot: 0);
            run.Mine.Add(ThreatFromFacts(3130, 0, "BombScarab"));
            run.MineEntity = foeE; run.MineFoes.Add(foeE);
            var obs = CombatCloseoutScene.AIBrain.ObserveTail(w, p, 2f, run, taking: true, noGuard);
            Program.Check(run.Many && run.ManyRanged && run.ManySlot == 1
                && !obs.LeaveNow
                && obs.Safety == CombatSafety.Ok && obs.SafetyWhy.Contains("공용 원거리 몸")
                && obs.Category == CombatFightCategory.ManyRanged
                && CombatCloseoutScene.AICombatArms.ManyTakePickCalls == 1
                && run.St.Ranged && run.St.RangedSlot == 1 && run.St.RangedWhy == "many",
                $"CCO ObserveTail single unsupported with bow: Many={run.Many}, ManyRanged={run.ManyRanged}, ManySlot={run.ManySlot}, cat={obs.Category}, equipped={run.St.RangedSlot}");
        }

        // (2b) Single unsupported non-boss (BombScarab) WITHOUT bow -> ObserveTail itself chooses melee Many/Guess without equipping ranged
        {
            var run = new CombatCloseoutScene.CombatScriptRun();
            run.St.BeginFight(3, 0f);
            CombatCloseoutScene.AIBrain.ResetBrain(run);
            CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 3);
            CombatCloseoutScene.AICombatArms.Reset(rangedSlot: -1, meleeSlot: 0);
            run.Mine.Add(ThreatFromFacts(3130, 0, "BombScarab"));
            run.MineEntity = foeE; run.MineFoes.Add(foeE);
            var obs = CombatCloseoutScene.AIBrain.ObserveTail(w, p, 3f, run, taking: true, noGuard);
            Program.Check(run.Many && !run.ManyRanged && run.ManySlot == -1
                && !obs.LeaveNow
                && obs.Safety == CombatSafety.Ok && obs.SafetyWhy.Contains("공용 근접 몸")
                && obs.Category == CombatFightCategory.ManyRanged
                && !run.St.Ranged && run.St.RangedSlot == -1 && run.St.MeleeSlot == 0,
                $"CCO ObserveTail single unsupported without bow: Many={run.Many}, ManyRanged={run.ManyRanged}, cat={obs.Category}, melee={run.St.MeleeSlot}");
        }

        // (3) Real CombatScriptLeave on LeaveAsk: non-boss Many equips ranged slot and returns LeaveNow; boss LeaveAsk returns LeaveBoss and skips ManyTake
        {
            var run = new CombatCloseoutScene.CombatScriptRun();
            run.St.BeginFight(4, 0f);
            run.St.LeaveAsk = true;
            CombatCloseoutScene.AIBrain.ResetBrain(run);
            CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 4);
            CombatCloseoutScene.AICombatArms.Reset(rangedSlot: 2, meleeSlot: 0);
            run.Mine.Add(ThreatFromFacts(3130, 0, "BombScarab"));
            run.MineEntity = foeE; run.MineFoes.Add(foeE);
            var fScarab = new CombatCloseoutScene.AICombatSense.Foe { E = foeE, Id = CombatCloseoutScene.ObjectID.BombScarab, Name = "BombScarab", Dist = 4f, TargetsMe = true };
            CombatCloseoutScene.AICombatSense.Cur.Foes.Add(fScarab); CombatCloseoutScene.AICombatSense.Cur.By[foeE] = fScarab;
            CombatCloseoutScene.AICombatRules.NextLeaveCheck = new CombatLeaveFacts
            {
                Leave = true, Worst = "BombScarab", WorstId = foeE.Index, TargetId = foeE.Index, OneHit = 90, Hp = 60, HitsICanTake = 1, HitsToKill = 4, Threats = 1,
                Call = new CombatCall { Decided = true, Fight = false, Health = true, Rule = "one-hit-down", Why = "한 대" },
            };
            var obsNonBoss = CombatCloseoutScene.AIBrain.ObserveTail(w, p, 5f, run, taking: true, noGuard);
            bool nonBossOk = obsNonBoss.LeaveNow && !obsNonBoss.LeaveBoss && obsNonBoss.LeaveAnswer == CombatHandAnswer.Flee
                && obsNonBoss.Category == CombatFightCategory.ManyRanged
                && CombatCloseoutScene.AICombatArms.ManyTakePickCalls == 1 && run.St.Ranged && run.St.RangedSlot == 2 && run.St.MeleeSlot == 0;

            var runBoss = new CombatCloseoutScene.CombatScriptRun();
            runBoss.St.BeginFight(5, 0f);
            runBoss.St.LeaveAsk = true;
            CombatCloseoutScene.AIBrain.ResetBrain(runBoss);
            CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 5);
            CombatCloseoutScene.AICombatArms.Reset(rangedSlot: 2, meleeSlot: 0);
            runBoss.Mine.Add(ThreatFromFacts(3003, 0, "BossLarva"));
            runBoss.MineEntity = foeBossE; runBoss.MineFoes.Add(foeBossE);
            var fBoss = new CombatCloseoutScene.AICombatSense.Foe { E = foeBossE, Id = CombatCloseoutScene.ObjectID.BossLarva, Name = "BossLarva", Dist = 5f, TargetsMe = true, Kind = new CombatCloseoutScene.AICombatSense.KindInfo { Boss = true } };
            CombatCloseoutScene.AICombatSense.Cur.Foes.Add(fBoss); CombatCloseoutScene.AICombatSense.Cur.By[foeBossE] = fBoss;
            var obsBoss = CombatCloseoutScene.AIBrain.RunCombatScriptLeave(w, p, 6f, runBoss, taking: true, CombatSafety.Unsupported, retakeWaits: false);
            bool bossSkips = obsBoss.LeaveNow && obsBoss.LeaveBoss && obsBoss.LeaveAnswer == CombatHandAnswer.Flee
                && obsBoss.Category == CombatFightCategory.Boss
                && CombatCloseoutScene.AICombatArms.ManyTakePickCalls == 0 && !runBoss.St.Ranged && runBoss.St.RangedSlot == -1 && runBoss.St.MeleeSlot == 0;

            Program.Check(nonBossOk && bossSkips,
                "CCO real CombatScriptLeave on LeaveAsk: non-boss Many equips ranged slot and returns LeaveNow; boss returns LeaveBoss and skips ManyTake");
        }
    }

    static void RunBossLeaveRecords(CombatScriptParams P)
    {
        var w = new CombatCloseoutScene.World();
        var p = new CombatCloseoutScene.Entity { Index = 1, Version = 1 };
        var boss = new CombatCloseoutScene.Entity { Index = 43, Version = 1 };

        CombatCloseoutScene.CombatScriptRun Begin(int n)
        {
            var run = new CombatCloseoutScene.CombatScriptRun();
            run.St.BeginFight(n, 0f);
            CombatCloseoutScene.AIBrain.ResetBrain(run);
            CombatCloseoutScene.AICombatChoices.Reset(on: true, n: n);
            CombatCloseoutScene.AICombatArms.Reset(rangedSlot: -1, meleeSlot: 0);
            return run;
        }

        void AddBoss(CombatCloseoutScene.CombatScriptRun run, int hp)
        {
            var sense = CombatCloseoutScene.AICombatSense.Cur;
            sense.Hp = hp;
            var threat = ThreatFromFacts(3003, 0, "BossLarva");
            threat.BossAllowed = false;
            run.Threats.Add(boss);
            run.Mine.Add(threat);
            run.MineEntity = boss;
            run.MineFoes.Add(boss);
            var foe = new CombatCloseoutScene.AICombatSense.Foe {
                E = boss, Id = CombatCloseoutScene.ObjectID.BossLarva, Name = "BossLarva", Dist = 5f,
                TargetsMe = true, Kind = new CombatCloseoutScene.AICombatSense.KindInfo { Boss = true }
            };
            sense.Foes.Add(foe);
            sense.By[boss] = foe;
        }

        {
            var run = Begin(6);
            var st = run.St;
            var input = new CombatHookIn { Supported = true, FightOn = true, FightN = 6, Event = true, Candidate = true, LightThreat = true, Now = 1f };
            var first = new CombatObserved { FightOn = true, FightN = 6, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Melee1 };
            AICombatScript.Hook(input, st, P, _ => first, () => true, () => false);
            Program.Check(st.InCharge, "CCO boss grace starts in an active fight");
            st.EngageNoted = true; st.EngageRule = "interim:fight"; st.HpAtFight = 100; st.LeaveRule = "";
            st.BossAllowed = true; st.BossAllowGraceUntil = 10f;
            AddBoss(run, 80);
            input.SkillMine = true;
            input.Now = 6f;
            var during = CombatCloseoutScene.AIBrain.RunCombatScriptLeave(w, p, 6f, run, taking: false, CombatSafety.ManyThreats, retakeWaits: false);
            Program.Check(during.LeaveNow && during.LeaveBoss && st.LeaveRule == "", "CCO boss observation during grace leaves the record untouched");
            var grace = AICombatScript.Hook(input, st, P, _ => during, () => true, () => false);
            Program.Check(grace.Observed && !st.BossFlee && st.LeaveRule == "" && st.EngageRule == "interim:fight" && st.HpAtFight == 100,
                "CCO boss grace keeps the original engage without recording a leave");

            input.Now = 11f;
            var after = CombatCloseoutScene.AIBrain.RunCombatScriptLeave(w, p, 11f, run, taking: false, CombatSafety.ManyThreats, retakeWaits: false);
            Program.Check(after.LeaveNow && after.LeaveBoss && st.LeaveRule == "", "CCO boss observation after grace still waits for Hook");
            var flight = AICombatScript.Hook(input, st, P, _ => after, () => true, () => false);
            Program.Check(flight.LeaveTake && st.BossFlee && st.LeaveRule == "boss:leave" && st.EngageRule == "interim:fight" && st.HpAtFight == 100,
                "CCO Hook records the boss leave after grace and preserves the engage");
        }
        {
            var run = Begin(7);
            var st = run.St;
            st.EngageNoted = true; st.EngageRule = "interim:fight"; st.HpAtFight = 100; st.LeaveAsk = true;
            AddBoss(run, 60);
            CombatCloseoutScene.AIBrain.RunCombatScriptLeave(w, p, 6f, run, taking: true, CombatSafety.ManyThreats, retakeWaits: false);
            Program.Check(st.LeaveRule == "boss:leave" && st.EngageRule == "interim:fight" && st.HpAtFight == 100,
                "CCO boss retake preserves the original engage and health");
        }
        {
            var run = Begin(8);
            var st = run.St;
            AddBoss(run, 95);
            Program.Check(!st.EngageNoted && st.HpAtFight == -1, "CCO first boss take starts without an engage");
            CombatCloseoutScene.AIBrain.RunCombatScriptLeave(w, p, 6f, run, taking: true, CombatSafety.ManyThreats, retakeWaits: false);
            Program.Check(st.LeaveRule == "boss:leave" && st.EngageRule == "boss:leave" && st.HpAtFight == 95
                && CombatCloseoutScene.AICombatRules.LeaveEngageCalls == 1 && st.EngageNoted && st.EngageNoteKey == AICombatDecide.EngageRecordKey(st.HeldId, st.FightN, 0),
                "CCO first boss leave records the rule, starting health, and observable NoteLeaveEngage state");
        }
        {
            var run = Begin(9);
            var st = run.St;
            var guardFoe = new CombatCloseoutScene.Entity { Index = 77, Version = 1 };
            CombatCloseoutScene.AICombatSense.Cur.Hp = 120;
            CombatCloseoutScene.AICombatRules.EvaluateGuardHelpFn = e => e == guardFoe ? new CombatCloseoutScene.CombatGuardEval { UseRanged = false, ArmSlot = 0 } : (CombatCloseoutScene.CombatGuardEval?)null;
            var guardList = new List<(CombatCloseoutScene.Entity e, CombatCloseoutScene.ObjectID id, Unity.Mathematics.float3 pos, float dist)>
            {
                (guardFoe, CombatCloseoutScene.ObjectID.Caveling, new Unity.Mathematics.float3(3f, 0f, 0f), 3f)
            };
            var oGuard = AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 9, Candidate = true, Now = 2f },
                st, P, taking => CombatCloseoutScene.AIBrain.ObserveTail(w, p, 2f, run, taking, guardList), () => true, () => false);
            bool guardNoted = oGuard.Start && st.GuardOnly && CombatCloseoutScene.AICombatRules.GuardEngageCalls == 1
                && st.EngageNoted && st.EngageRule == "guard-help:fight" && st.HpAtFight == 120;
            // Down followed by immediate newFight closeout before BeginFight resets prior fight state
            st.ApplyEnd(CombatEndCause.Down, P, 4f, "사망");
            bool closedDown = AICombatDecide.CloseEngageStretch(st, closingPrior: false, taken: st.TookAt >= 0f, fightKilledAt: -1f, fightAt: st.FightSeenAt, hpNow: 0, hitsNow: 2, downed: st.Downed, fled: false, escaped: false, released: false, releaseWhy: "", out string downKey, out string downJson);
            st.BeginFight(10, 5f);
            Program.Check(guardNoted && closedDown && downKey == AICombatDecide.EngageRecordKey(guardFoe.Index, 9, 0)
                && downJson.Contains("\"downed\":true") && downJson.Contains("\"hpEnd\":0") && !st.Downed && !st.EngageNoted,
                "CCO guard engage + Down closeout before newFight: NoteGuardEngage records stretch and death outcome is flushed before BeginFight resets state");
        }
        CombatCloseoutScene.AIBrain.ResetBrain();
    }

    static void RunC3()
    {
        var P = new CombatScriptParams();

        // ---- 1. AIHazardStep.IsDamageFloor: 17 (AcidDamage) & 29 (Burning) positive; dirt / mold / slow-only / unknown negative
        {
            bool acid = AIHazardStep.IsDamageFloor(132, 6);    // groundSlime LarvaHive: Slow 302 + AcidDamage 17
            bool burn = AIHazardStep.IsDamageFloor(132, 3);    // groundSlime Lava: Burning 29
            bool dirt = AIHazardStep.IsDamageFloor(46, 0);     // plain dirt: no effects
            bool mold = AIHazardStep.IsDamageFloor(46, 9);     // mold ground: condition 35 only
            bool slowOnly = AIHazardStep.IsDamageFloor(132, 0);// regular slime ground: Slow only (not 17 or 29)
            bool unknown = AIHazardStep.IsDamageFloor(9999, 0);
            Program.Check(acid && burn && !dirt && !mold && !slowOnly && !unknown,
                $"CCO IsDamageFloor: acid(132,6)={acid}, burn(132,3)={burn}, dirt={dirt}, mold={mold}, slowOnly={slowOnly}, unknown={unknown}");
        }

        // ---- 2. AIHazardStep.PickSafeStep: safe tile in 1.2..2.2; fallback to most-open tile when all damage; false when boxed
        {
            bool OpenAll(int x, int y) => Math.Abs(x) <= 5 && Math.Abs(y) <= 5;
            bool SafeEastOnly(int x, int y) => !(x == 2 && y == 0);
            bool okSafe = AIHazardStep.PickSafeStep((0, 0), OpenAll, SafeEastOnly, out var destSafe);
            double dSafe = Math.Sqrt(destSafe.x * destSafe.x + destSafe.y * destSafe.y);

            // All tiles damage: east (2,0) has 4 open neighbors; west (-2,0) is in a dead-end with 1 open neighbor
            bool OpenCorridor(int x, int y) => (y == 0 && x >= -2 && x <= 3) || (x == 2 && Math.Abs(y) <= 1);
            bool okOpen = AIHazardStep.PickSafeStep((0, 0), OpenCorridor, (x, y) => true, out var destOpen);

            bool okBoxed = AIHazardStep.PickSafeStep((0, 0), (x, y) => x == 0 && y == 0, (x, y) => true, out _);

            Program.Check(okSafe && destSafe == (2, 0) && dSafe >= 1.2 && dSafe <= 2.2
                && okOpen && destOpen == (2, 0)
                && !okBoxed,
                $"CCO PickSafeStep: safe={destSafe} (ok={okSafe}), all-damage most-open={destOpen} (ok={okOpen}), boxed={okBoxed}");
        }

        // ---- 3. NoThreatStepState pure stage transitions (0s immediate without target, 0.6s/1.2 tiles step-off, eat done/skip/timeout, cancel)
        {
            var s1 = new NoThreatStepState();
            s1.Start(10f, 0f, 0f, true, 2f, 0f);
            bool atStart = s1.Stage == NoThreatStage.StepOff && s1.Active;
            var mid = s1.TickStepOff(10.3f, 0.5f, 0f);
            var moved = s1.TickStepOff(10.4f, 1.3f, 0f);
            var ateDone = s1.TickEat(10.8f, true, true);
            Program.Check(atStart && mid == NoThreatStage.StepOff && moved == NoThreatStage.EatOnce && s1.Moved >= 1.2f && ateDone == NoThreatStage.Done && s1.Ate,
                "CCO NoThreatStepState: StepOff -> EatOnce on >=1.2 tiles moved -> Done on ateNow");

            var s2 = new NoThreatStepState();
            s2.Start(20f, 0f, 0f, true, 2f, 0f);
            var byTime = s2.TickStepOff(20.6f, 0.2f, 0f);
            var skipEat = s2.TickEat(20.6f, false, false);
            Program.Check(byTime == NoThreatStage.EatOnce && skipEat == NoThreatStage.Done && !s2.Ate,
                "CCO NoThreatStepState: StepOff timeout 0.6s -> EatOnce -> immediate Done when no food");

            var s3 = new NoThreatStepState();
            s3.Start(30f, 0f, 0f, false, 0f, 0f);
            bool noTargetImmediateEat = s3.Stage == NoThreatStage.EatOnce;
            var waitEat = s3.TickEat(31.5f, true, false, 3f);
            var eatTimeout = s3.TickEat(33.0f, true, false, 3f);
            s3.Cancel();
            Program.Check(noTargetImmediateEat && waitEat == NoThreatStage.EatOnce && eatTimeout == NoThreatStage.Done && !s3.Ate && s3.Stage == NoThreatStage.Idle,
                "CCO NoThreatStepState: no target jumps to EatOnce at 0s, 3s EatGiveUp timeout -> Done, Cancel -> Idle");
        }

        // ---- 4. Hook NotYet table (HurtNow -> NoThreatOnly, cooling -> CloseModeNoThreat, !HurtNow -> CloseModeNoThreat)
        {
            var obsNotYet = new CombatObserved { FightOn = true, FightN = 1, Threats = 0, Mine = 0, Safety = CombatSafety.NotYet, SafetyWhy = "위협 적 0" };
            var st2 = new CombatScriptState(31);
            var o2 = AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Candidate = true, HurtNow = true, NoThreatCooling = false, Now = 1f }, st2, P, _ => obsNotYet, () => true, () => false);
            Program.Check(o2.Start && o2.StartWhy == "takeover" && o2.Handled && !o2.CloseModeNoThreat && st2.InCharge && st2.NoThreatOnly,
                "CCO NotYet hurt without cooldown: starts NoThreatOnly immediately");

            var st2b = new CombatScriptState(32);
            var o2b = AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Candidate = true, HurtNow = true, NoThreatCooling = true, Now = 2f }, st2b, P, _ => obsNotYet, () => true, () => false);
            Program.Check(!o2b.Start && !o2b.Handled && o2b.CloseModeNoThreat && !st2b.NoThreatOnly && !st2b.InCharge,
                "CCO NotYet hurt during 5s cooldown: closes mode immediately (CloseModeNoThreat)");

            var st3 = new CombatScriptState(33);
            var o3 = AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Candidate = true, HurtNow = false, Now = 3f }, st3, P, _ => obsNotYet, () => true, () => false);
            Program.Check(!o3.Start && !o3.Handled && o3.CloseModeNoThreat && !st3.NoThreatOnly && !st3.InCharge,
                "CCO NotYet no hurt: closes mode immediately (CloseModeNoThreat)");

            var stMin = new CombatScriptState(34);
            var obsOk = new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Melee1 };
            var oMin = AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Candidate = true, Now = 1f }, stMin, P, _ => obsOk, () => true, () => false);
            Program.Check(oMin.Start && oMin.Handled && stMin.InCharge,
                "CCO a supported threat starts the script and takes ownership");
        }

        // ---- 5. EndCause 6-arg throw vs normal Failed, MaxEmergencyStops=3, RestartBurst separation, EmergencyBackDir
        {
            Program.Check(AICombatScript.EndCause(false, true, true, false, false, CombatSelfEnd.None) == CombatEndCause.Exception
                && AICombatScript.EndCause(false, true, false, false, false, CombatSelfEnd.None) == CombatEndCause.OutsideStop
                && AICombatScript.EndCause(false, true, true, true, false, CombatSelfEnd.None) == CombatEndCause.Down,
                "CCO EndCause 6-arg: real throw -> Exception, non-throwing Failed -> OutsideStop, Down -> Down");

            // Burst window separation: 5 outside stops in <=1s -> 1st/2nd strike cooldown (1), 3rd strike safe-stop (2); st.Exceptions untouched
            var st = new CombatScriptState(35); st.BeginFight(1, 0f); st.TakeOver(0f);
            var q = new Queue<float>(); int strikes = 0; int b1 = 0, b2 = 0, b3 = 0;
            for (int k = 0; k < 5; k++) b1 = AICombatScript.NoteRestartBurst(q, ref strikes, 1.0f + k * 0.1f, P);
            for (int k = 0; k < 5; k++) b2 = AICombatScript.NoteRestartBurst(q, ref strikes, 3.0f + k * 0.1f, P);
            for (int k = 0; k < 5; k++) b3 = AICombatScript.NoteRestartBurst(q, ref strikes, 5.0f + k * 0.1f, P);
            // Spaced outside stops (>1s apart) never trigger a strike
            var qSlow = new Queue<float>(); int slowStrikes = 0; int bSlow = 0;
            for (int k = 0; k < 10; k++) bSlow = AICombatScript.NoteRestartBurst(qSlow, ref slowStrikes, k * 0.5f, P);
            var oBurst = AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 1, BurstStopped = true, Now = 6f }, st, P, _ => default, () => true, () => false);
            Program.Check(b1 == 1 && b2 == 1 && b3 == 2 && strikes == 3 && st.Exceptions == 0 && bSlow == 0 && slowStrikes == 0 && oBurst.Handled && oBurst.EmergencyBack && !oBurst.Start,
                "CCO RestartBurst: 3 bursts trigger separate BurstStopped without touching st.Exceptions; spaced stops do not strike");

            // EmergencyBackDir: dot(move, me - foe) > 0 in all 4 quadrants & false on zero distance
            bool dirOk = true;
            foreach (var (mx, my, fx, fy) in new[] { (5f, 3f, 2f, 1f), (-4f, 2f, 1f, -1f), (-3f, -5f, 0f, 0f), (2f, -4f, -1f, 3f) })
            {
                bool ok = AICombatScript.EmergencyBackDir(mx, my, fx, fy, out float dx, out float dy);
                float dot = dx * (mx - fx) + dy * (my - fy);
                float len = (float)Math.Sqrt(dx * dx + dy * dy);
                if (!ok || dot <= 0f || Math.Abs(len - 1f) > 1e-3f) dirOk = false;
            }
            bool zeroFalse = !AICombatScript.EmergencyBackDir(1f, 1f, 1f, 1f, out _, out _);
            Program.Check(dirOk && zeroFalse,
                "CCO EmergencyBackDir: dot(move, me - foe) > 0 across all quadrants with unit length; zero distance returns false");
        }

        // ---- 6. StuckPass 14.9s / 15.0s boundary & per-foe hit release
        {
            float markedAt = 10f, until = markedAt + P.StuckPassSeconds;
            Program.Check(AICombatScript.StuckPassActive(until, 24.9f)
                && !AICombatScript.StuckPassActive(until, 25.0f)
                && !AICombatScript.StuckPassHitReleases(markedAt, 9.9f)
                && !AICombatScript.StuckPassHitReleases(markedAt, 10.0f)
                && AICombatScript.StuckPassHitReleases(markedAt, 10.05f),
                "CCO StuckPass: active at 14.9s, expired at 15.0s; releases strictly when hitMeAt > markedAt");
        }

        // ---- 7. Production counterexamples: no-threat-hurt with rejected foe & SelfDefence guard, burst auto-clear & continuous reset, boss vs non-boss limit reports, cooldown reportedAt preservation
        {
            var w = new CombatCloseoutScene.World();
            var pl = new CombatCloseoutScene.Entity { Index = 1, Version = 1 };
            var rejA = new CombatCloseoutScene.Entity { Index = 11, Version = 1 };
            var guardB = new CombatCloseoutScene.Entity { Index = 12, Version = 1 };
            var threatC = new CombatCloseoutScene.Entity { Index = 13, Version = 1 };

            // (a) No-threat-hurt with rejected foe A and unreachable targeting foe B: never cancelled by rejected A or unreachable B; completes step-off (0 primary) -> eat -> 5s cooldown -> EndSelf
            {
                var run = new CombatCloseoutScene.CombatScriptRun();
                run.St.BeginFight(101, 0f);
                run.Threats.Add(rejA);
                CombatCloseoutScene.AIBrain.ResetBrain(run);
                CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 101);
                CombatCloseoutScene.AIEdge.ObserveThreatFn = (e, d) => false;
                CombatCloseoutScene.AITileReader.TileFn = (x, y) => x == 0 && y == 0 ? new CombatCloseoutScene.TileCD { tileType = CombatCloseoutScene.TileType.groundSlime, tileset = 6 } : default;
                var guardList = new List<(CombatCloseoutScene.Entity e, CombatCloseoutScene.ObjectID id, Unity.Mathematics.float3 pos, float dist)>
                {
                    (rejA, CombatCloseoutScene.ObjectID.Caveling, new Unity.Mathematics.float3(2f, 0f, 0f), 2f)
                };
                // EvaluateGuardHelp refuses rejA -> ObserveTail returns NotYet -> Hook enters NoThreatOnly
                var oEnter = AICombatScript.Hook(
                    new CombatHookIn { Supported = true, FightOn = true, FightN = 101, Candidate = true, HurtNow = true, NoThreatCooling = false, Now = 10f },
                    run.St, P, taking => CombatCloseoutScene.AIBrain.ObserveTail(w, pl, 10f, run, taking, guardList), () => true, () => false);
                bool enteredNoThreat = oEnter.Start && run.St.NoThreatOnly && run.St.Threats == 1;

                var skill = new CombatCloseoutScene.CombatScriptSkill(run.St);
                var foeA = new CombatCloseoutScene.AICombatSense.Foe { E = rejA, Name = "Caveling", Dist = 2f, TargetsMe = false, HitMeAt = -999f };
                var foeUnreachB = new CombatCloseoutScene.AICombatSense.Foe { E = guardB, Name = "Caveling", Dist = 10f, TargetsMe = true, HitMeAt = -999f };
                var sense = new CombatCloseoutScene.AICombatSense.Reads { Me = new Unity.Mathematics.float3(0f, 0f, 0f), Hp = 70, HurtNow = true };
                sense.Foes.Add(foeA); sense.By[rejA] = foeA;
                sense.Foes.Add(foeUnreachB); sense.By[guardB] = foeUnreachB;

                // Tick 1: step off acid floor, primary=false; neither rejected A nor unreachable targeting B cancels NoThreatHurt
                var bi1 = skill.RunNoThreatFront(w, pl, sense, foeA, 10.05f);
                bool tick1Step = bi1.HasValue && !bi1.Value.primary && (bi1.Value.move.x != 0f || bi1.Value.move.y != 0f) && skill.NoThreatActive && run.St.NoThreatOnly && CombatCloseoutScene.AIBrain.WakeObserveCalls == 0;

                // Mid-step heavy observe with still-rejected A preserves NoThreatOnly
                var oMid = CombatCloseoutScene.AIBrain.ObserveTail(w, pl, 10.2f, run, taking: false, guardList);
                bool midKeepsNoThreat = run.St.NoThreatOnly && oMid.Safety == CombatSafety.Ok;

                // Tick 2: moved 1.5 tiles -> enters EatOnce; eat consumes 1 item -> completes next tick
                sense.Me = new Unity.Mathematics.float3(1.5f, 0f, 0f); sense.HurtNow = false;
                bool ateTriggered = false;
                skill.EatStepFn = t =>
                {
                    if (!ateTriggered) { ateTriggered = true; run.St.Eats++; return new CombatCloseoutScene.EatOut { Active = true, Slot = 5, Secondary = true }; }
                    return default;
                };
                var bi2 = skill.RunNoThreatFront(w, pl, sense, foeA, 10.3f);
                bool doneClean = bi2.HasValue && !bi2.Value.primary && !run.St.NoThreatOnly && !skill.NoThreatActive
                    && skill.SelfEndCalls == 1 && skill.LastSelfEnd == CombatSelfEnd.ModeEnded
                    && CombatCloseoutScene.AICombatChoices.EndCalls == 1 && CombatCloseoutScene.AIBrain.SyncOffCalls == 1
                    && CombatCloseoutScene.AIBrain.CombatScriptNoThreatCooling(12f)
                    && CombatCloseoutScene.AIBrain.CombatScriptSuppressesHurt(10.3f + AIBaseGuard.HurtSeconds - 0.1f)
                    && !CombatCloseoutScene.AIBrain.CombatScriptSuppressesHurt(10.3f + AIBaseGuard.HurtSeconds + 0.1f);

                // Same-tick normal completion (boxed in with no safe tile and no food) also sets NoThreatSuppressUntil
                var runBox = new CombatCloseoutScene.CombatScriptRun();
                runBox.St.BeginFight(1011, 0f);
                runBox.St.NoThreatOnly = true;
                CombatCloseoutScene.AIBrain.ResetBrain(runBox);
                CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 1011);
                var skillBox = new CombatCloseoutScene.CombatScriptSkill(runBox.St);
                var gBox = new CombatGround(7);
                gBox.Build(0f, 0f, 10f, (x, y) => x == 0 && y == 0 ? CombatGround.Open : CombatGround.Tile);
                skillBox.GroundStub = gBox;
                skillBox.EatStepFn = _ => default;
                var senseBox = new CombatCloseoutScene.AICombatSense.Reads { Me = new Unity.Mathematics.float3(0f, 0f, 0f), Hp = 70, HurtNow = true };
                var biBox = skillBox.RunNoThreatFront(w, pl, senseBox, null, 10f);
                bool sameTickDoneSuppress = biBox.HasValue && skillBox.SelfEndCalls == 1 && !runBox.St.NoThreatOnly && !skillBox.NoThreatActive
                    && Math.Abs(CombatCloseoutScene.AIBrain.NoThreatSuppressUntil - (10f + AIBaseGuard.HurtSeconds)) < 1e-4f
                    && CombatCloseoutScene.AIBrain.CombatScriptNoThreatCooling(12f);

                // Short-circuit: regular combat frame (!NoThreatOnly && !_nth.Active) skips HasRealThreatForNoThreat
                var runNorm = new CombatCloseoutScene.CombatScriptRun();
                runNorm.St.BeginFight(1012, 0f);
                runNorm.St.Threats = 1;
                CombatCloseoutScene.AIBrain.ResetBrain(runNorm);
                int threatProbes = 0;
                CombatCloseoutScene.AIEdge.ObserveThreatFn = (e, d) => { threatProbes++; return true; };
                var skillNorm = new CombatCloseoutScene.CombatScriptSkill(runNorm.St);
                var foeNorm = new CombatCloseoutScene.AICombatSense.Foe { E = threatC, Name = "Caveling", Dist = 3f, TargetsMe = true };
                var senseNorm = new CombatCloseoutScene.AICombatSense.Reads { Hp = 90 };
                senseNorm.Foes.Add(foeNorm); senseNorm.By[threatC] = foeNorm;
                var frontNorm = skillNorm.RunNoThreatFront(w, pl, senseNorm, foeNorm, 10f);
                bool shortCircuitOk = !frontNorm.HasValue && threatProbes == 0;

                Program.Check(enteredNoThreat && tick1Step && midKeepsNoThreat && doneClean && sameTickDoneSuppress && shortCircuitOk,
                    "CCO production no-threat-hurt: sets cooldown and hurt suppression on step-off/same-tick done; regular combat short-circuits threat probe");
            }

            // (b) Mid-NoThreatOnly promotion: approved mate-guard target B, reachable self-targeting threat C, or open-line straight shooter D cancels NoThreatOnly and promotes with approved slot
            {
                var runG = new CombatCloseoutScene.CombatScriptRun();
                runG.St.BeginFight(102, 0f);
                CombatCloseoutScene.AIBrain.ResetBrain(runG);
                CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 102);
                CombatCloseoutScene.AICombatArms.Reset(rangedSlot: -1, meleeSlot: 3);
                runG.St.NoThreatOnly = true; runG.St.TakeOver(10f);
                CombatCloseoutScene.AICombatRules.EvaluateGuardHelpFn = e => e == guardB ? new CombatCloseoutScene.CombatGuardEval { UseRanged = false, ArmSlot = 3 } : (CombatCloseoutScene.CombatGuardEval?)null;
                var guardListB = new List<(CombatCloseoutScene.Entity e, CombatCloseoutScene.ObjectID id, Unity.Mathematics.float3 pos, float dist)>
                {
                    (guardB, CombatCloseoutScene.ObjectID.Caveling, new Unity.Mathematics.float3(3f, 0f, 0f), 3f)
                };
                var oGuardProm = AICombatScript.Hook(
                    new CombatHookIn { Supported = true, FightOn = true, FightN = 102, SkillMine = true, Event = true, Now = 10.5f },
                    runG.St, P, taking => CombatCloseoutScene.AIBrain.ObserveTail(w, pl, 10.5f, runG, taking, guardListB), () => true, () => false);
                bool guardPromoted = oGuardProm.Start && oGuardProm.StartWhy == "takeover" && !runG.St.NoThreatOnly && runG.St.GuardOnly && runG.St.MeleeSlot == 3 && runG.Held == guardB;

                var runT = new CombatCloseoutScene.CombatScriptRun();
                runT.St.BeginFight(103, 0f);
                CombatCloseoutScene.AIBrain.ResetBrain(runT);
                CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 103);
                CombatCloseoutScene.AICombatArms.Reset(rangedSlot: -1, meleeSlot: 2);
                CombatCloseoutScene.AIEdge.ObserveThreatFn = (e, d) => e == threatC;
                runT.St.NoThreatOnly = true; runT.St.TakeOver(20f);
                var skillT = new CombatCloseoutScene.CombatScriptSkill(runT.St);
                var foeC = new CombatCloseoutScene.AICombatSense.Foe { E = threatC, Name = "Caveling", Dist = 3f, TargetsMe = true };
                var senseT = new CombatCloseoutScene.AICombatSense.Reads { Hp = 90 };
                senseT.Foes.Add(foeC); senseT.By[threatC] = foeC;
                var frontC = skillT.RunNoThreatFront(w, pl, senseT, foeC, 20.1f);
                bool cancelledForThreat = !frontC.HasValue && !runT.St.NoThreatOnly && !skillT.NoThreatActive && runT.St.NoThreatPromoting && CombatCloseoutScene.AIBrain.WakeObserveCalls == 1;
                runT.Mine.Add(ThreatFromFacts(3050, 0, "Caveling")); runT.MineEntity = threatC; runT.MineFoes.Add(threatC);
                var oThreatProm = AICombatScript.Hook(
                    new CombatHookIn { Supported = true, FightOn = true, FightN = 103, SkillMine = true, Event = true, Now = 20.2f },
                    runT.St, P, taking => CombatCloseoutScene.AIBrain.ObserveTail(w, pl, 20.2f, runT, taking, new List<(CombatCloseoutScene.Entity, CombatCloseoutScene.ObjectID, Unity.Mathematics.float3, float)>()), () => true, () => false);
                bool threatPromoted = oThreatProm.Start && oThreatProm.StartWhy == "takeover" && !runT.St.NoThreatPromoting && runT.St.MeleeSlot == 2 && runT.Held == threatC;

                // Open-line straight shooter D (ObserveThreat=false, RangedOpenFoe=true) also cancels NoThreatOnly
                var runS = new CombatCloseoutScene.CombatScriptRun();
                runS.St.BeginFight(1031, 0f);
                CombatCloseoutScene.AIBrain.ResetBrain(runS);
                CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 1031);
                CombatCloseoutScene.AIEdge.ObserveThreatFn = (e, d) => false;
                runS.St.NoThreatOnly = true; runS.St.TakeOver(30f);
                var skillS = new CombatCloseoutScene.CombatScriptSkill(runS.St);
                var foeD = new CombatCloseoutScene.AICombatSense.Foe
                {
                    E = threatC, Name = "CavelingScholar", Dist = 9f, TargetsMe = true, Blocked = false, RangeStraight = true, RangeRead = true,
                    Kind = new CombatCloseoutScene.AICombatSense.KindInfo { Known = true, Melee = true, Range = true, RangeMax = 12f, RangeP = new RangeProfile { Straight = true, RangeMax = 12f } },
                };
                var senseS = new CombatCloseoutScene.AICombatSense.Reads { Hp = 90 };
                senseS.Foes.Add(foeD); senseS.By[threatC] = foeD;
                var frontD = skillS.RunNoThreatFront(w, pl, senseS, foeD, 30.1f);
                bool cancelledForOpenShooter = !frontD.HasValue && !runS.St.NoThreatOnly && runS.St.NoThreatPromoting && CombatCloseoutScene.AIBrain.WakeObserveCalls == 1;

                Program.Check(guardPromoted && cancelledForThreat && threatPromoted && cancelledForOpenShooter,
                    "CCO production no-threat-hurt promotion: approved mate-guard target B, reachable threat C, or open-line shooter D cancels hazard step and promotes with approved slot");
            }

            // (c) Directly exercise both exits through the idle and running watches.
            {
                var gw = new CombatGuardScene.World();
                var gp = new CombatGuardScene.Entity { Index = 1, Version = 1 };
                var gRejA = new CombatGuardScene.Entity { Index = 11, Version = 1 };

                void SetupGuardScene(bool running, bool sdOn)
                {
                    CombatGuardScene.AIBrain.Reset(combatModeOn: true, inCombat: true);
                    CombatGuardScene.AIBrain.Goal.kind = running ? GoalKind.Gather : GoalKind.None;
                    CombatGuardScene.AIBody.Current = running ? new CombatGuardScene.SkillStub { Key = "work" } : null;
                    CombatGuardScene.AIBrain._hpAtLastCall = 100;
                    CombatGuardScene.AIVitals.LastHurtAt = 10f;
                    CombatGuardScene.AIObservation.Next.health = 70;
                    CombatGuardScene.AIBrain.VisibleEnemies.Add((gRejA, CombatGuardScene.ObjectID.Caveling, 3f));
                    CombatGuardScene.AIObservation.Next.enemies.Add(new CombatGuardScene.SeenEnemy { entity = gRejA, id = CombatGuardScene.ObjectID.Caveling, pos = new Unity.Mathematics.float3(3f, 0f, 0f), dist = 3f });
                    gw.EntityManager.Positions[gRejA] = new Unity.Mathematics.float3(3f, 0f, 0f);
                    CombatGuardScene.AIEdge.ObserveThreatFn = (e, d) => false;
                    CombatGuardScene.AIBrain._sd = sdOn;
                }

                SetupGuardScene(running: false, sdOn: false);
                Program.Check(!Watch.CallSelfDefence(gw, gp, 10f) && !Watch._sd && !Watch._needCall
                    && !Watch._issuePending && Watch.S._issueSeq == 0,
                    "CCO existing combat ownership blocks a second defence episode");

                foreach (bool close in new[] { false, true })
                foreach (bool running in new[] { false, true })
                {
                    void Exit()
                    {
                        SetupGuardScene(running, sdOn: false);
                        if (close)
                        {
                            Watch.S.Preparation = new CombatGuardScene.Preparation();
                            Watch._needCall = true;
                            Watch.RunCloseModeNoThreat(gw, gp, 10f, noThreatCooling: true);
                        }
                        else Watch.RunNoThreatDone(10f);
                    }

                    Exit();
                    bool closed = !CombatGuardScene.AICombatChoices.On && !Watch._inCombat && !Watch._needCall
                        && !Watch._issuePending && Watch.S.Preparation == null && Watch.CancelPrepCalls == (close ? 1 : 0);
                    foreach (float t in new[] { 10f, 10.6f, 11.2f, 11.8f })
                    {
                        if (!running) Watch.CallSelfDefence(gw, gp, t);
                        Watch.RunIdleWatchAndPrepare(gw, gp, t, 70, running);
                    }
                    Program.Check(closed && !Watch._sd && Watch.ReobserveCalls == 0 && Watch.StepPrepCalls == 0
                        && Watch.S._issueSeq == 0 && Watch._hpAtLastCall == 70 && Watch._seenEnemies.Contains(gRejA)
                        && CombatGuardScene.AICombatChoices.EnterCalls == 0,
                        $"CCO no-threat exit close={close} running={running} absorbs the old hit and foe without re-observation");

                    Exit();
                    Watch.ActiveRun.NoThreatSuppressUntil = -99f;
                    Watch._seenEnemies.Add(gRejA);
                    if (!running) Watch.CallSelfDefence(gw, gp, 10.6f);
                    Watch.RunIdleWatchAndPrepare(gw, gp, 10.6f, 70, running);
                    Program.Check(!Watch._sd && Watch.StepPrepCalls == 1 && Watch.S.Preparation.Trigger.Contains("체력 감소")
                        && Watch.S.Preparation.Emergency == running && Watch.S._issueSeq == (running ? 0 : 1),
                        $"CCO fresh HP loss after close={close} running={running} starts preparation without a defence episode");

                    if (running) continue;
                    Exit();
                    CombatGuardScene.AIEdge.ObserveThreatFn = (e, d) => true;
                    Program.Check(Watch.CallSelfDefence(gw, gp, 10.6f) && Watch._sd && !Watch._needCall && !Watch._issuePending
                        && Watch.S._issueSeq == 1 && Watch._sdEpisodes == 1 && CombatGuardScene.AIPlanner.Events.Count == 1,
                        $"CCO real threat after close={close} starts defence and consumes that episode's trigger");
                }

                SetupGuardScene(running: false, sdOn: false);
                Watch.RunCloseModeNoThreat(gw, gp, 10f, noThreatCooling: true);
                Watch.RangedOpenAnyResult = true;
                Watch.RunIdleWatchAndPrepare(gw, gp, 10.6f, 70);
                Program.Check(CombatGuardScene.AICombatChoices.EnterCalls == 1 && CombatGuardScene.AICombatChoices.On
                    && Watch._inCombat && Watch.StepPrepCalls == 0, "CCO open-line shooter takes priority during hit suppression");

                foreach (bool sdOn in new[] { false, true })
                {
                    SetupGuardScene(running: false, sdOn);
                    Watch.WakeNoneIssue();
                    Watch.S.Preparation = new CombatGuardScene.Preparation();
                    Watch._held = new object();
                    Watch.PendingPick = true;
                    Watch.RunCloseModeNoThreat(gw, gp, 10f, noThreatCooling: true);
                    Program.Check(!Watch._sd && !Watch._inCombat && !CombatGuardScene.AICombatChoices.On
                        && Watch.ReobserveCalls == (sdOn ? 1 : 0) && Watch.S.Preparation == null && Watch.CancelPrepCalls == 1
                        && (!sdOn || (Watch._held == null && !Watch.PendingPick))
                        && Watch._issuePending && Watch._needCall && Watch.S._issueSeq == 1,
                        $"CCO close with defence={sdOn} preserves a newer event, only a real defence end requests re-observation");
                    Watch.RunIdleWatchAndPrepare(gw, gp, 10.6f, 70);
                    Watch.RunIdleWatchAndPrepare(gw, gp, 11.2f, 70);
                    Program.Check(Watch.StepPrepCalls == 1 && Watch.S._issueSeq == 1 && Watch.ReobserveCalls == (sdOn ? 1 : 0),
                        $"CCO close with defence={sdOn} starts one preparation for the pending event");
                }
            }

            // (d) Continuous outside-stop burst -> BurstStopped -> CombatEmergencyBackSkill.Tick (holds on open-line shooter C, clears on 3s quiet or all-killed) & 3s clean attack reset
            {
                var runB = new CombatCloseoutScene.CombatScriptRun();
                runB.St.BeginFight(104, 0f); runB.St.TakeOver(0f);
                CombatCloseoutScene.AIBrain.ResetBrain(runB);
                CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 104);
                CombatCloseoutScene.AICombatChoices.UseModeRule = true;
                CombatCloseoutScene.AICombatChoices.LastThreat = 6f;

                // Drive 3 outside-stop bursts through the real production outside-stop handler (no manual BurstStopped injection)
                for (int k = 0; k < 5; k++) CombatCloseoutScene.AIBrain.RecordOutsideStopBurst(runB, 1.0f + k * 0.1f);
                bool afterBurst1 = runB.RestartBurstStrikes == 1 && !runB.BurstStopped && runB.BurstCooldownUntil > 1.4f;
                for (int k = 0; k < 5; k++) CombatCloseoutScene.AIBrain.RecordOutsideStopBurst(runB, 3.0f + k * 0.1f);
                bool afterBurst2 = runB.RestartBurstStrikes == 2 && !runB.BurstStopped && runB.BurstCooldownUntil > 3.4f;
                for (int k = 0; k < 5; k++) CombatCloseoutScene.AIBrain.RecordOutsideStopBurst(runB, 5.0f + k * 0.1f);
                bool afterBurst3 = runB.RestartBurstStrikes == 3 && runB.BurstStopped && runB.St.Exceptions == 0;

                var oHookBurst = AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 104, BurstStopped = runB.BurstStopped, Now = 6f }, runB.St, P, _ => default, () => true, () => false);
                bool hookRequestsBack = oHookBurst.Handled && oHookBurst.EmergencyBack && !oHookBurst.Start;

                // Real CombatEmergencyBackSkill.Tick with ObserveAnyThreat=false but open-line shooter C still present -> stays active
                var shooterC = new CombatCloseoutScene.AICombatSense.Foe
                {
                    E = threatC, Name = "CavelingScholar", Dist = 9f, TargetsMe = true, Blocked = false, RangeStraight = true, RangeRead = true,
                    Kind = new CombatCloseoutScene.AICombatSense.KindInfo { Known = true, Melee = true, Range = true, RangeMax = 12f, RangeP = new RangeProfile { Straight = true, RangeMax = 12f } },
                };
                CombatCloseoutScene.AIEdge.ObserveAnyThreatFn = () => false;
                CombatCloseoutScene.AICombatSense.Cur.Now = 10f;
                CombatCloseoutScene.AICombatSense.Cur.Foes.Add(shooterC);
                w.EntityManager.QueryEnemies.Clear();
                w.EntityManager.QueryEnemies.Add((100, new Unity.Mathematics.float3(9f, 0f, 0f)));

                var backSkill = new CombatCloseoutScene.AIBrain.CombatEmergencyBackSkill(runB);
                backSkill.Tick(w, pl, 10f);
                CombatCloseoutScene.AICombatSense.Cur.Now = 12f;
                backSkill.Tick(w, pl, 12f);
                bool heldWhileShooterC = runB.BurstStopped && CombatCloseoutScene.AICombatChoices.On && backSkill.Status == CombatCloseoutScene.SkillStatus.Running;

                // Shooter C disappears: stays active before 3s quiet (13s, 14.5s), then auto-clears & ends mode at 15.0s (3s after LastThreat=12s)
                CombatCloseoutScene.AICombatSense.Cur.Foes.Clear();
                w.EntityManager.QueryEnemies.Clear();
                CombatCloseoutScene.AICombatSense.Cur.Now = 13f;
                backSkill.Tick(w, pl, 13f);
                bool heldAt1sQuiet = runB.BurstStopped && CombatCloseoutScene.AICombatChoices.On && backSkill.Status == CombatCloseoutScene.SkillStatus.Running;
                CombatCloseoutScene.AICombatSense.Cur.Now = 14.5f;
                backSkill.Tick(w, pl, 14.5f);
                bool heldAt25sQuiet = runB.BurstStopped && CombatCloseoutScene.AICombatChoices.On && backSkill.Status == CombatCloseoutScene.SkillStatus.Running;
                CombatCloseoutScene.AICombatSense.Cur.Now = 15.0f;
                backSkill.Tick(w, pl, 15.0f);
                bool clearedAt3sQuiet = !runB.BurstStopped && runB.RestartBurstStrikes == 0 && !runB.St.EmergencyStopped
                    && !CombatCloseoutScene.AICombatChoices.On && CombatCloseoutScene.AIBrain.SyncOffCalls == 1
                    && backSkill.Status == CombatCloseoutScene.SkillStatus.Done;

                // All-killed branch clears immediately on the next 0.5s check
                var runKill = new CombatCloseoutScene.CombatScriptRun();
                runKill.St.BeginFight(1041, 0f); runKill.St.TakeOver(0f);
                CombatCloseoutScene.AIBrain.ResetBrain(runKill);
                CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 1041);
                CombatCloseoutScene.AICombatChoices.UseModeRule = true;
                CombatCloseoutScene.AICombatChoices.LastThreat = 10f;
                for (int b = 0; b < 3; b++) for (int k = 0; k < 5; k++) CombatCloseoutScene.AIBrain.RecordOutsideStopBurst(runKill, 1f + b * 2f + k * 0.1f);
                CombatCloseoutScene.AIEdge.ObserveAnyThreatFn = () => false;
                CombatCloseoutScene.AICombatChoices.FoesAllKilled = true;
                CombatCloseoutScene.AICombatSense.Cur.Now = 10.5f;
                var backKill = new CombatCloseoutScene.AIBrain.CombatEmergencyBackSkill(runKill);
                backKill.Tick(w, pl, 10.5f);
                bool clearedOnAllKilled = !runKill.BurstStopped && !CombatCloseoutScene.AICombatChoices.On && backKill.Status == CombatCloseoutScene.SkillStatus.Done;

                // Continuous 3s clean attack ticks through real Tick guard reset RestartBurstStrikes even when Exceptions==0; an OutsideStop resets the 3s clock
                var runC = new CombatCloseoutScene.CombatScriptRun();
                runC.St.BeginFight(105, 0f); runC.St.TakeOver(0f);
                CombatCloseoutScene.AIBrain.ResetBrain(runC);
                for (int b = 0; b < 2; b++) for (int k = 0; k < 5; k++) CombatCloseoutScene.AIBrain.RecordOutsideStopBurst(runC, 1f + b * 2f + k * 0.1f);
                var skillC = new CombatCloseoutScene.CombatScriptSkill(runC.St);
                skillC.RunCleanAttackTickGuard(10f);
                skillC.RunCleanAttackTickGuard(11.5f);
                runC.St.ApplyEnd(CombatEndCause.OutsideStop, P, 11.6f, "외부 중단");
                bool cleanResetOnOutsideStop = runC.St.AttackSkillCleanSince < 0f && runC.RestartBurstStrikes == 2;
                skillC.RunCleanAttackTickGuard(13.0f);
                bool notClearedEarly = runC.RestartBurstStrikes == 2;
                skillC.RunCleanAttackTickGuard(16.0f);
                bool clearedAfterContinuous3s = runC.RestartBurstStrikes == 0 && runC.St.Exceptions == 0;

                Program.Check(afterBurst1 && afterBurst2 && afterBurst3 && hookRequestsBack
                    && heldWhileShooterC && heldAt1sQuiet && heldAt25sQuiet && clearedAt3sQuiet && clearedOnAllKilled
                    && cleanResetOnOutsideStop && notClearedEarly && clearedAfterContinuous3s,
                    "CCO production BurstStopped flow: 3 outside-stop bursts -> CombatEmergencyBackSkill holds on open-line shooter C -> auto-clears on 3s quiet or all-killed; 3s continuous clean ticks reset strikes");
            }

            // (e) Continuous boss vs non-boss flee limit flow through real HandleFleeLimit -> real FleeCannot & boss name resolution
            {
                // Boss hitting flee limit twice with a normal Caveling as closest chaser: transitions into FleeRetry through real FleeCannot, 0 stuck-pass, 1 boss-blocked report naming SlimeBoss
                var runBL = new CombatCloseoutScene.CombatScriptRun { BossName = "SlimeBoss" };
                runBL.St.BeginFight(106, 0f);
                runBL.St.MeleeSlot = 0;
                runBL.St.BossFlee = true; runBL.St.BossFleeStartAt = 0f; runBL.St.Category = CombatFightCategory.SlimeBoss; runBL.St.FleeWhy = "보스 회피";
                CombatCloseoutScene.AIBrain.ResetBrain(runBL);
                CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 106);
                var skillBL = new CombatCloseoutScene.CombatScriptSkill(runBL.St);
                var normalChaser = new CombatCloseoutScene.AICombatSense.Foe { E = rejA, Name = "Caveling", Dist = 2f, Kind = new CombatCloseoutScene.AICombatSense.KindInfo { Boss = false } };
                var bossTarget = new CombatCloseoutScene.AICombatSense.Foe { E = guardB, Name = "SlimeBoss", Dist = 5f, Kind = new CombatCloseoutScene.AICombatSense.KindInfo { Boss = true } };
                var senseBL = new CombatCloseoutScene.AICombatSense.Reads { Hp = 80 };
                senseBL.Foes.Add(normalChaser); senseBL.Foes.Add(bossTarget);
                skillBL.RunHandleFleeLimit(w, pl, senseBL, normalChaser, bossTarget, guardB, 30f, 30f);
                bool bossAfter1 = runBL.St.FleeRetry && runBL.St.FleeRetries == 1 && runBL.St.Answers == 1 && runBL.St.Stance == "달아남 다시 시도" && CombatCloseoutScene.AIBrain.UpperReports.Count == 1;
                skillBL.RunHandleFleeLimit(w, pl, senseBL, normalChaser, bossTarget, guardB, 30f, 65f);
                bool bossLimitOk = bossAfter1 && runBL.St.FleeRetry && runBL.St.FleeRetries == 2 && runBL.St.Answers == 2 && skillBL.FightCalls == 2
                    && CombatCloseoutScene.AIBrain.UpperReports.Count == 1
                    && CombatCloseoutScene.AIBrain.UpperReports[0].text.Contains("보스 도주 경로 차단(대상 SlimeBoss")
                    && CombatCloseoutScene.AIBrain.UpperReports[0].text.Contains("회피·재시도 유지")
                    && !CombatCloseoutScene.AIBrain.UpperReports[0].text.Contains("Caveling")
                    && !CombatCloseoutScene.AIBrain.UpperReports[0].text.Contains("15초 지나치기")
                    && CombatCloseoutScene.AIApproachRules.MarkStuckPassCalls == 0
                    && CombatCloseoutScene.AICombatChoices.EndCalls == 0;

                // Non-boss hitting flee limit once resumes fighting via real FleeCannot; 2nd limit sends stuck-pass report, marks 15s stuck-pass, and closes mode
                var runNL = new CombatCloseoutScene.CombatScriptRun();
                runNL.St.BeginFight(107, 0f);
                runNL.St.MeleeSlot = 0; runNL.St.FleeHealth = true;
                runNL.St.Category = CombatFightCategory.Melee1; runNL.St.FleeWhy = "체력 이탈";
                CombatCloseoutScene.AIBrain.ResetBrain(runNL);
                CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 107);
                var skillNL = new CombatCloseoutScene.CombatScriptSkill(runNL.St);
                var senseNL = new CombatCloseoutScene.AICombatSense.Reads { Hp = 60 };
                senseNL.Foes.Add(normalChaser);
                skillNL.RunHandleFleeLimit(w, pl, senseNL, normalChaser, normalChaser, rejA, 30f, 30f);
                bool nonBossAfter1 = runNL.St.Stance == "싸움" && skillNL.FightCalls == 1 && CombatCloseoutScene.AIBrain.UpperReports.Count == 0 && CombatCloseoutScene.AICombatChoices.EndCalls == 0;
                skillNL.RunHandleFleeLimit(w, pl, senseNL, normalChaser, normalChaser, rejA, 30f, 65f);
                bool nonBossLimitOk = nonBossAfter1 && CombatCloseoutScene.AIBrain.UpperReports.Count == 1
                    && CombatCloseoutScene.AIBrain.UpperReports[0].text.Contains("전투 도주 한도 2회 반복(대상 Caveling, HP 60/100, 사유 체력 이탈) — 15초 지나치기 후 비전투 복귀")
                    && CombatCloseoutScene.AIApproachRules.MarkStuckPassCalls == 1
                    && CombatCloseoutScene.AIApproachRules.LastStuckPassEntity == rejA
                    && CombatCloseoutScene.AICombatChoices.EndCalls == 1
                    && CombatCloseoutScene.AIBrain.SyncOffCalls == 1
                    && skillNL.LastSelfEnd == CombatSelfEnd.ModeEnded;

                Program.Check(bossLimitOk && nonBossLimitOk,
                    "CCO production flee-limit flow: boss enters FleeRetry with 1 boss-blocked report (0 stuck-pass), non-boss fights on at 1st limit then sends stuck-pass report & closes mode at 2nd limit");
            }

            // (f) Per-foe report cooldown reportedAt is preserved across aggregation window rollover (no duplicate report within 60s)
            {
                var runCd = new CombatCloseoutScene.CombatScriptRun();
                CombatCloseoutScene.AIBrain.ResetBrain(runCd);
                CombatCloseoutScene.AIBrain.NoteCombatStuckRepeat(w, pl, rejA, "Caveling", 80, 10f);
                CombatCloseoutScene.AIBrain.NoteCombatStuckRepeat(w, pl, rejA, "Caveling", 80, 50f); // reports at t=50
                int afterFirst = CombatCloseoutScene.AIBrain.UpperReports.Count;
                // New aggregation window starts at t=75 (75-10 > 60), 2nd event at t=80 (80-50 = 30 < 60 -> cooldown suppresses duplicate)
                CombatCloseoutScene.AIBrain.NoteCombatStuckRepeat(w, pl, rejA, "Caveling", 80, 75f);
                CombatCloseoutScene.AIBrain.NoteCombatStuckRepeat(w, pl, rejA, "Caveling", 80, 80f);
                int duringCooldown = CombatCloseoutScene.AIBrain.UpperReports.Count;
                // After 60s cooldown expires at t=115 (115-50 >= 60): reports again
                CombatCloseoutScene.AIBrain.NoteCombatStuckRepeat(w, pl, rejA, "Caveling", 80, 115f);
                int afterCooldown = CombatCloseoutScene.AIBrain.UpperReports.Count;
                Program.Check(afterFirst == 1 && duringCooldown == 1 && afterCooldown == 2,
                    $"CCO production report cooldown: preserves reportedAt across window rollover (count {afterFirst} -> {duringCooldown} -> {afterCooldown})");
            }
            // (g) Combat takeover gap telemetry: phase=start logged once per fight with obsStart/activeAt/gapMs/skill, phase=end logged once on fight end
            {
                var runGap = new CombatCloseoutScene.CombatScriptRun { FightAt = 10f };
                CombatCloseoutScene.AIBrain.ResetBrain(runGap);
                CombatCloseoutScene.AIBrain.LogGapStart(runGap, 108, 10.05f, "combat");
                CombatCloseoutScene.AIBrain.LogGapStart(runGap, 108, 10.20f, "combat");
                CombatCloseoutScene.AIBrain.LogGapEnd(runGap, 108, 14.25f);
                CombatCloseoutScene.AIBrain.LogGapEnd(runGap, 108, 14.50f);
                var gapStarts = CombatCloseoutScene.AIPlayerSpikeMod.Logs.FindAll(l => l.Contains("COMBAT-GAP fight=#108 phase=start "));
                var gapEnds = CombatCloseoutScene.AIPlayerSpikeMod.Logs.FindAll(l => l.Contains("COMBAT-GAP fight=#108 phase=end "));
                bool gapOk = gapStarts.Count == 1
                    && gapStarts[0].Contains("obsStart=10.000 activeAt=10.050 gapMs=50.0 skill=combat")
                    && gapEnds.Count == 1
                    && gapEnds[0].Contains("obsStart=10.000 endAt=14.250 activeSkill=combat");
                Program.Check(gapOk,
                    "CCO production COMBAT-GAP telemetry: logs phase=start once with gapMs and skill, and phase=end once with activeSkill");
            }
        }

        // ---- 8. Unity source wiring checks
        {
            string hazard = Code(Src("Core/AIHazardStep.cs"));
            Program.Check(!hazard.Contains("Unity.Entities") && hazard.Contains("AIGameFacts.StepEffects(") && hazard.Contains("AIKeepAwayPick.Reachable(")
                && hazard.Contains("AcidDamageConditionId = 17") && hazard.Contains("BurningConditionId = 29"),
                "CCO wiring (Core/AIHazardStep): Unity-free, uses AIGameFacts.StepEffects (17/29) and AIKeepAwayPick.Reachable");

            string apr = Code(Src("AIApproachRules.cs")), reach = Code(Src("AIEdge.Reach.cs")), mot = Code(Src("AIBrain.Loop.Motion.cs")), cmd = Code(Src("AIBody.Commands.cs"));
            Program.Check(apr.Contains("Dictionary<Entity, (float markedAt, float until)> StuckPass")
                && apr.Contains("public static void MarkStuckPass(")
                && apr.Contains("public static bool IsStuckPassed(")
                && apr.Contains("public static void CheckStuckPassHitRelease(")
                && reach.Contains("if (AIApproachRules.IsStuckPassed(e, Time.realtimeSinceStartup)) return false;")
                && reach.Contains("if (hurt && AIBrain.CombatScriptSuppressesHurt(Time.realtimeSinceStartup)) hurt = false;")
                && mot.Contains("if (StepScriptBlockedByCombat) return _sd;")
                && mot.Contains("if (hurt && CombatScriptSuppressesHurt(now)) hurt = false;"),
                "CCO wiring (Approach/Reach/Motion): StuckPass table + 3-path block + SelfDefence combat guard + dual CombatScriptSuppressesHurt");

            int iClear = cmd.IndexOf("AIBrain.ClearGoal(", StringComparison.Ordinal);
            int iSalv = cmd.IndexOf("AIBrain.SalvTakeHostStop();", iClear > 0 ? iClear : 0, StringComparison.Ordinal);
            int iCbStop = cmd.IndexOf("AIBrain.CombatScriptHostStop(now);", iSalv > 0 ? iSalv : 0, StringComparison.Ordinal);
            Program.Check(iClear > 0 && iSalv > iClear && iCbStop > iSalv,
                "CCO wiring (/ai stop order): ClearGoal -> SalvTakeHostStop -> CombatScriptHostStop");

            string brain = Code(Src("AIBrain.CombatScript.cs")), skill = Code(Src("AICombatScriptSkill.cs")), flee = Code(Src("AICombatScriptSkill.Flee.cs")), many = Code(Src("AICombatScriptSkill.Many.cs"));
            int iNoThreat = skill.IndexOf("return NoThreatHurtStep(server, player, sense, now);", StringComparison.Ordinal);
            int iManyShift = skill.IndexOf("if (ManyShiftSeen(server, player, sense, target, now)) return ManyFight(", StringComparison.Ordinal);
            int iFightClk = skill.IndexOf("EnsureEngageClock(now);", StringComparison.Ordinal);
            int iFightEsc = skill.IndexOf("var call = AICombatRules.Escape(server, player, target, sense, _st, now);", StringComparison.Ordinal);
            int iManyClk = many.IndexOf("EnsureEngageClock(now);", StringComparison.Ordinal);
            int iManyEsc = many.IndexOf("var call = AICombatRules.Escape(server, player, target, sense, _st, now, others, AIBrain.CombatScriptSeen", StringComparison.Ordinal);
            Program.Check(iNoThreat > 0 && iManyShift > iNoThreat
                && iFightClk > 0 && iFightEsc > iFightClk
                && iManyClk > 0 && iManyEsc > iManyClk
                && skill.Contains("internal bool ThrewException;")
                && skill.Contains("ThrewException = true;")
                && skill.Contains("COMBAT-SCRIPT hazard-step start")
                && skill.Contains("COMBAT-SCRIPT hazard-step done")
                && skill.Contains("AIBrain.SetCombatNoThreatSuppress(now + AIBaseGuard.HurtSeconds);")
                && skill.Contains("if ((_st.NoThreatOnly || _nth.Active) && HasRealThreatForNoThreat(")
                && skill.Contains("private BodyInput HandleStuck(")
                && skill.Contains("private void CheckBossBlockedReport(")
                && many.Contains("return HandleStuck(server, player, sense, target, sw, now, oneSided);")
                && flee.Contains("AIBrain.NoteCombatFleeLimitRepeat(")
                && flee.Contains("return FleeCannot(server, player, now, lw);")
                && !skill.Contains("_st.Release(") && !flee.Contains("_st.Release(") && !many.Contains("_st.Release("),
                "CCO wiring (Skill/Flee/Many): ThrewException catch, NoThreatHurt ahead of Fight/ManyFight, EnsureEngageClock before Escape, shared HandleStuck, Limit->FleeCannot, boss-blocked report, zero _st.Release");

            int iStartSkill = brain.IndexOf("try { AIBody.StartSkill(server, player, skill, now); }", StringComparison.Ordinal);
            int iGapStart = brain.IndexOf("CombatScriptLogGapStart(run, st.FightN, now, skill.Key);", iStartSkill > 0 ? iStartSkill : 0, StringComparison.Ordinal);
            Program.Check(brain.Contains("private sealed class CombatEmergencyBackSkill : AISkill")
                && brain.Contains("bool mine = AIBody.Current is CombatScriptSkill && AIBody.Current.Status == SkillStatus.Running;")
                && brain.Contains("internal static void CombatScriptHostStop(float now)")
                && brain.Contains("NoThreatCooldownUntil") && brain.Contains("NoThreatSuppressUntil")
                && brain.Contains("internal static void SetCombatNoThreatSuppress(float until)")
                && brain.Contains("!CombatScriptSuppressesHurt(now)")
                && brain.Contains("AIVitals.HurtRecently(AIBaseGuard.HurtSeconds, now)")
                && iStartSkill > 0 && iGapStart > iStartSkill
                && brain.Contains("CombatScriptLogGapEnd(run, run.OpenFight, now);")
                && brain.Contains("CombatScriptLogGapEnd(run, st.FightN, now);")
                && brain.Contains("RestartBurstTimes") && brain.Contains("StuckRepeats") && brain.Contains("FleeLimitRepeats")
                && brain.Contains("private static void CombatScriptDropWalkObservations(")
                && brain.Contains("var cause = AICombatScript.EndCause(")
                && brain.Contains("if (fx.HandBack || cause == CombatEndCause.Down) CombatScriptDropWalkObservations(s, st);")
                && !brain.Contains("run.St.Release(") && !brain.Contains("st.Release("),
                "CCO wiring (AIBrain.CombatScript): CombatEmergencyBackSkill outside SkillMine, persistent run state, HostStop, COMBAT-GAP start after StartSkill and end on fight close, zero Release");
        }
    }

    static void RunC4()
    {
        var w = new CombatGuardScene.World();
        var p = new CombatGuardScene.Entity { Index = 1, Version = 1 };

        // Either combat marker independently blocks preparation and cancels in-flight work.
        foreach (bool mode in new[] { false, true })
        foreach (bool inCombat in new[] { false, true })
        {
            bool blocked = mode || inCombat;
            Watch.Reset(mode, inCombat);
            Watch.RunBeginPreparation(w, p, 10f, "work", false, false);
            Program.Check(Watch.StepPrepCalls == (blocked ? 0 : 1) && (Watch.S.Preparation == null) == blocked,
                $"CCO preparation entrance respects mode={mode}, inCombat={inCombat}");

            Watch.Reset();
            Watch.StepScriptInChargeResult = true;
            Watch.RunBeginPreparation(w, p, 10f, "work", false, false);
            var prep = Watch.S.Preparation;
            prep.Observation = CombatGuardScene.AIObservation.Next;
            using (var it = Watch.RunCompletePreparation(w, p, 10f, prep).GetEnumerator())
            {
                bool split = it.MoveNext();
                CombatGuardScene.AICombatChoices.On = mode;
                Watch._inCombat = inCombat;
                Program.Check(split && !it.MoveNext() && Watch.PickAttempts == (blocked ? 0 : 1),
                    $"CCO last split rechecks both markers before picking mode={mode}, inCombat={inCombat}");
            }

            Watch.S._lastWatch = 10f;
            Watch._held = new object();
            Watch.PendingPick = true;
            Watch.RunIdleWatchAndPrepare(w, p, 10f, 100);
            Program.Check((Watch.S.Preparation == null) == blocked && (Watch._held == null) == blocked
                && Watch.PendingPick != blocked && Watch.StepScriptDropPicksCalls == (blocked ? 1 : 0),
                $"CCO late entry cancels preparation, held action and pending pick mode={mode}, inCombat={inCombat}");
        }

        // The first takeover consumes only the trigger observed for the same goal revision.
        foreach (int change in new[] { 0, 1, 2 })
        {
            Watch.Reset();
            Watch._hpAtLastCall = 100;
            Watch.RunIdleWatchAndPrepare(w, p, 10f, 70);
            var state = Watch.ActiveRun.St;
            bool pending = Watch._issuePending && Watch.S._issueSeq == 1 && Watch.S.Preparation != null;
            if (change == 1) Watch.WakeNoneIssue();
            if (change == 2) Watch.Revision++;
            Watch._held = new object();
            Watch.PendingPick = true;
            Watch.RunCombatScriptCancelPendingChoices(state);
            Program.Check(pending && state.FirstTakeHandled && Watch.S.Preparation == null && Watch._held == null
                && !Watch.PendingPick && Watch._issuePending == (change != 0) && Watch._needCall == (change != 0),
                $"CCO takeover consumes the matching combat trigger only (0=same, 1=new event, 2=new goal) change={change}");
            int beforeRestart = Watch.S._issueSeq;
            Watch.RunIdleWatchAndPrepare(w, p, 11f, 40);
            Watch.RunCombatScriptCancelPendingChoices(state);
            Program.Check(Watch._issuePending && Watch._needCall && Watch.S._issueSeq == beforeRestart + 1
                && (Watch.S._combatIssueSeq == Watch.S._issueSeq) == (change == 0),
                $"CCO restart preserves the next threat and only isolated threats can be consumed (change={change})");
        }

        Watch.Reset();
        var grave = new CombatGuardScene.Entity { Index = 3, Version = 1 };
        CombatGuardScene.AIVitals.Graves.Add(grave.Index);
        CombatGuardScene.AIGrave.LostGraves.Add(new CombatGuardScene.AIGrave.Lost { e = grave, dist = 2f });
        Watch.RangedOpenAnyResult = true;
        Watch.RunIdleWatchAndPrepare(w, p, 10f, 100);
        bool skipped = Watch._inCombat && Watch.S._issueSeq == 0 && Watch.S._seenGraves.Count == 0;
        Watch.RangedOpenAnyResult = false;
        Watch.RunIdleWatchAndPrepare(w, p, 11f, 100);
        Watch.RunIdleWatchAndPrepare(w, p, 12f, 100);
        Program.Check(skipped && Watch.S._issueSeq == 1 && Watch.StepPrepCalls == 1 && Watch.S._seenGraves.Contains(grave)
            && Watch.S.Preparation.Trigger.Contains("내 무덤"), "CCO a grave skipped in combat wakes once when the watch resumes");

        // ---- 6. 11 switches removed, 2 kept (combatorbit.on, combatmeasure.on), AIGameFacts.Warm + COMBAT-FACTS warmed preserved
        {
            string swCode = Code(Src("AICombatSwitch.cs"));
            string decCode = Code(Src("AIDecisions.cs"));
            string[] deletedSwitches =
            {
                "combatscript.off", "combatwatch.on", "combatcommit.off", "combatrange.off", "combatranged.off",
                "combatmanyranged.off", "passby.off", "prestrike.off", "retreatloop.off", "closefight.off", "combattrim.off",
            };
            bool all11Gone = true; string lingering = "";
            foreach (var f in deletedSwitches)
            {
                if (swCode.Contains(f) || decCode.Contains(f)) { all11Gone = false; lingering += " " + f; }
            }
            bool kept2AndWarm = swCode.Contains("combatorbit.on")
                && swCode.Contains("combatmeasure.on")
                && swCode.Contains("AIGameFacts.Warm()")
                && swCode.Contains("AIGameFacts.LoadError")
                && swCode.Contains("COMBAT-FACTS warmed")
                && !decCode.Contains("CloseFightOff")
                && !decCode.Contains("TrimOff")
                && !decCode.Contains("CombatScript");
            Program.Check(all11Gone && kept2AndWarm,
                $"CCO switches: all 11 combat switches deleted{lingering}; combatorbit.on + combatmeasure.on + AIGameFacts.Warm (LoadError-checked) + COMBAT-FACTS warmed kept");
        }

        // ---- 7. AIBrain.Loop.cs: EmergencyNow call, ChargeTrigger, combatContinuous removed; AIChargeWatch.Frame preserved
        {
            string loopCode = Code(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Loop.cs")).Replace("\r\n", "\n"));
            string brain = Code(Src("AIBrain.CombatScript.cs"));
            int take = loopCode.IndexOf("if (CombatScriptTick(server, player, now)) return;", StringComparison.Ordinal);
            int held = loopCode.IndexOf("TryApplyHeld(server, player, now)", StringComparison.Ordinal);
            Program.Check(!loopCode.Contains("EmergencyNow(") && !loopCode.Contains("ChargeTrigger(")
                && !loopCode.Contains("combatContinuous") && loopCode.Contains("AIChargeWatch.Frame(server)")
                && take >= 0 && held > take
                && brain.Contains("CombatScriptCancelPendingChoices(run.St);")
                && brain.Contains("CombatScriptCancelPendingChoices(st);"),
                "CCO watch and takeover precede held actions, normal and emergency starts cancel pending choices");
        }

        // ---- 8. Combat-closeout commits since f7c3423fd leave locked 4 files untouched & GitDiffLocked rejects non-zero git exit
        {
            string lockedDiff = GitDiffLocked("f7c3423fd");
            string badDiff = GitDiffLocked("0000000000000000000000000000000000000000");
            Program.Check(lockedDiff == "" && badDiff.StartsWith("git-failed:", StringComparison.Ordinal),
                $"CCO locked 4 files unchanged in combat-closeout commits since f7c3423fd and non-zero git exit fails closed{(lockedDiff == "" ? "" : ": " + lockedDiff)} (bad='{badDiff}')");
        }
    }

    static void RunC5()
    {
        string scriptsDir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");

        // ---- 1. AICombatOptions removed and zero references to AICombatOptions / ChoiceLog / ICombatBuild across production code
        {
            bool optsGone = !File.Exists(Path.Combine(scriptsDir, "AICombatOptions.cs"))
                && !File.Exists(Path.Combine(scriptsDir, "AICombatOptions.cs.meta"));
            var lingering = new List<string>();
            foreach (string f in Directory.GetFiles(scriptsDir, "*.cs", SearchOption.AllDirectories))
            {
                string code = Code(File.ReadAllText(f));
                string rel = Path.GetRelativePath(scriptsDir, f).Replace('\\', '/');
                if (code.Contains("AICombatOptions")) lingering.Add(rel + ":AICombatOptions");
                if (code.Contains("ChoiceLog")) lingering.Add(rel + ":ChoiceLog");
                if (code.Contains("ICombatBuild")) lingering.Add(rel + ":ICombatBuild");
            }
            Program.Check(optsGone && lingering.Count == 0,
                $"CCO combat-options cleanup: AICombatOptions.cs/.meta removed ({optsGone}), zero production references to AICombatOptions/ChoiceLog/ICombatBuild{(lingering.Count == 0 ? "" : ": " + string.Join(", ", lingering))}");
        }

        // ---- 2. Non-combat retreat, keep-away, fill route and healing remain available to scripts.
        {
            string combat = Code(Src("AIBrain.Candidates.Combat.cs"));
            string follow = Code(Src("AIBrain.Candidates.Follow.cs"));
            string build = Code(Src("AIBrain.Loop.Build.cs"));
            int observe = build.IndexOf("b.EnemiesSteps(", StringComparison.Ordinal);
            int retreat = build.IndexOf("b.RetreatOptions();", StringComparison.Ordinal);
            int heal = build.IndexOf("b.Healing();", StringComparison.Ordinal);
            int eat = build.IndexOf("b.Food();", StringComparison.Ordinal);
            Program.Check(observe >= 0 && retreat > observe && heal > retreat && eat > heal
                && !follow.Contains("ObserveEnemyAwareness(")
                && combat.Contains("AheadRetreat(spawn)") && combat.Contains("CombatAwayFar();")
                && combat.Contains("kind = \"retreat\"") && combat.Contains("kind = \"away\"")
                && combat.Contains("TunnelPlan.FillRetreat(") && combat.Contains("digFillOnly = true")
                && combat.Contains("AIEdge.ObserveAnyThreat(") && combat.Contains("inCombat = AICombatChoices.On;"),
                "CCO enemy history and R1 retreat/away/fill precede healing and hunger food");
        }

        // ---- 3. AIBrain.Candidates.cs preserves shared AssembleSteps (AICandidateAssembler.Select + list restores) without ICombatBuild or combat trim fields
        {
            string candRaw = File.ReadAllText(Path.Combine(scriptsDir, "AIBrain.Candidates.cs"));
            string candCode = Code(candRaw);
            string buildCode = Code(File.ReadAllText(Path.Combine(scriptsDir, "AIBrain.Loop.Build.cs")));
            bool sharedAssemble = candCode.Contains("public IEnumerable<int> AssembleSteps(Action<List<AICandidate>> complete)")
                && candCode.Contains("AICandidateAssembler.Select(")
                && candCode.Contains("Back(lMine, ain.lMine); Back(lDig, ain.lDig);")
                && candCode.Contains("Back(lCraft, ain.lCraft); Back(lLife, ain.lLife);")
                && candCode.Contains("Back(lDoor, ain.lDoor); Back(lEdge, ain.lEdge);")
                && buildCode.Contains("foreach (var step in b.AssembleSteps(complete)) yield return step;");
            bool combatStripped = !candCode.Contains("ICombatBuild")
                && !candCode.Contains("lBrute = new List<AICandidate>()")
                && !candCode.Contains("bool trim,")
                && !buildCode.Contains("AICombatChoices.CombatOnly(")
                && !buildCode.Contains("AICombatChoices.CombatModeNow(")
                && !buildCode.Contains("AICombatChoices.HandWeaponFirst(")
                && !buildCode.Contains("AICombatChoices.PostExitFacts(")
                && !buildCode.Contains("b.Brute();")
                && !buildCode.Contains("b.Help();");
            Program.Check(sharedAssemble && combatStripped,
                $"CCO Candidates.cs & Loop.Build: shared AssembleSteps preserved ({sharedAssemble}); ICombatBuild, trim fields, and combat menu hooks removed ({combatStripped})");
        }

        // ---- 4. AIBrain.CombatChoices.cs keeps combat mode state machine, removes menu/trim/ChoiceLog
        {
            string ccCode = Code(File.ReadAllText(Path.Combine(scriptsDir, "AIBrain.CombatChoices.cs")));
            string cycleCode = Code(File.ReadAllText(Path.Combine(scriptsDir, "AIBrain.Loop.Cycle.cs")));
            bool stateMachine = ccCode.Contains("internal static bool On => S.On;")
                && ccCode.Contains("internal static int N => S.N;")
                && ccCode.Contains("internal static float AllKilledAt => S.AllKilledAt;")
                && ccCode.Contains("internal static bool Observe(World server, bool threat, float now, string where)")
                && ccCode.Contains("internal static void End(string why)")
                && ccCode.Contains("internal static void AfterBlock(World server, Entity player, float now)");
            bool menuGone = !ccCode.Contains("CombatMenu(")
                && !ccCode.Contains("CombatOnly(")
                && !ccCode.Contains("ChoiceLog(")
                && !ccCode.Contains("PostExitFacts(")
                && !ccCode.Contains("CombatModeNow(")
                && !ccCode.Contains("HandWeaponFirst(")
                && !cycleCode.Contains("ChoiceLog(");
            Program.Check(stateMachine && menuGone,
                $"CCO CombatChoices: state machine (On/N/AllKilledAt/Observe/End/AfterBlock) preserved ({stateMachine}); menu/trim/ChoiceLog removed ({menuGone})");
        }

        // ---- 5. Non-combat healing rows
        {
            var aw = new CombatGuardScene.World();
            var ap = new CombatGuardScene.Entity { Index = 1, Version = 1 };

            CombatGuardScene.AIBrain.Reset(false, false);
            var obs1 = new CombatGuardScene.AIObservation { health = 65, maxHealth = 100 };
            var cb1 = new CombatGuardScene.AIBrain.CandBuild(aw, ap, obs1);
            CombatGuardScene.AIItems.Bag.Add((CombatGuardScene.ObjectID.HeartBerry, 2, 1, "체력 회복"));
            CombatGuardScene.AIItems.Bag.Add((CombatGuardScene.ObjectID.HealingPotion, 0, 1, "체력 회복"));
            CombatGuardScene.AIItems.Bag.Add((CombatGuardScene.ObjectID.Mushroom, 1, 3, "체력 회복"));
            CombatGuardScene.AIItems.OverTime.Add((CombatGuardScene.ObjectID.Mushroom, 1));
            cb1.curKey = "eat:HealingPotion";
            cb1.Healing();
            bool healRows = cb1.lCombat.Count == 2 && cb1.lCombat.TrueForAll(c => c.kind == "eat" && c.combatHeal)
                && cb1.lCombat[0].key == "eat:HeartBerry" && cb1.lCombat[0].itemId == CombatGuardScene.ObjectID.HeartBerry
                && cb1.lCombat[0].itemVariation == 2 && cb1.lCombat[1].key == "eat:Mushroom" && cb1.lCombat[1].itemVariation == 1
                && !cb1.lCombat[0].healOverTime && cb1.lCombat[1].healOverTime;
            Program.Check(healRows, "CCO healing keeps inventory order and item variants and skips an eat already running");
            var full = new Watch.CandBuild(aw, ap, new CombatGuardScene.AIObservation { health = 100, maxHealth = 100 });
            full.Healing();
            Program.Check(full.lCombat.Count == 0, "CCO full HP leaves the healing list empty");
        }

        // ---- 6. Locked 4 files 0-byte unchanged in combat-closeout commits since f7c3423fd
        {
            string lockedDiff = GitDiffLocked("f7c3423fd");
            Program.Check(lockedDiff == "",
                $"CCO locked 4 files (AICombat.cs, AIBrain.Loop.Input.cs, AILife.cs, Core/AIChoiceTails.cs) unchanged in combat-closeout commits since f7c3423fd{(lockedDiff == "" ? "" : ": " + lockedDiff)}");
        }
    }

    static string GitDiffLocked(string baseCommit)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("git",
                $"log --no-merges --grep=\"^combat-closeout\" --grep=\"^전투 마감\" --name-only --format= {baseCommit}..HEAD -- Assets/AIPlayerSpike/Scripts/AICombat.cs Assets/AIPlayerSpike/Scripts/AIBrain.Loop.Input.cs Assets/AIPlayerSpike/Scripts/AILife.cs Assets/AIPlayerSpike/Scripts/Core/AIChoiceTails.cs")
            {
                WorkingDirectory = Repo.Root,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
            };
            using (var p = System.Diagnostics.Process.Start(psi))
            {
                if (p == null) return "git-failed: process did not start";
                string o = p.StandardOutput.ReadToEnd().Trim();
                string err = p.StandardError.ReadToEnd().Trim();
                if (!p.WaitForExit(10000)) return "git-failed: timeout";
                return p.ExitCode == 0 ? o : $"git-failed: exit={p.ExitCode} {err}";
            }
        }
        catch (Exception ex) { return $"git-failed: {ex.GetType().Name}: {ex.Message}"; }
    }
}
