// FINAL2: the wording rules adopted from the judged replay (work/2026-11/2026-11-09-선택지-재전송/report.md 7절,
// final-choice-v2.json) — AIChoiceTails texts as the replay sent them, and the places in the brain that use them.
using System;
using System.Collections.Generic;
using System.IO;

public static class FinalWordingTests
{
    public static void Run()
    {
        // D_eatEffects
        Program.Check(AIChoiceTails.EatHead("Mushroom", 9, "20초 동안 체력 회복(값 21)", 31) == "먹기 — Mushroom 하나: 20초 동안 체력 회복(값 21), 배고픔 +9, 가방에 31개."
            && AIChoiceTails.EatHead("BombPepper", 6, "", 2) == "먹기(배고픔) — BombPepper 하나에 배고픔 +6, 가방에 2개.",
            "D_eatEffects: a healing food leads with the healing; a food without healing keeps the hunger header");
        // F_eatHp / F_hpFight
        Program.Check(AIChoiceTails.Health(23, 100) == " 지금 체력 23/100.",
            "F_eatHp: the health sentence; only a healing eat option gets it");
        StructuredMeanings();
        // F_eatRisk
        Program.Check(AIChoiceTails.NearEnemy("SlimeBlob", 3.24f) == " 가장 가까운 적 SlimeBlob 3.2칸." && AIChoiceTails.NearEnemy("SlimeBlob", 8.04f) == " 가장 가까운 적 SlimeBlob 8.0칸."
            && AIChoiceTails.NearEnemy("SlimeBlob", 8.2f) == "",
            "F_eatRisk: the nearest enemy within 8 tiles as written (F1), nothing beyond");
        // F_threat
        var aware = new List<(string, float)> { ("MushroomEnemy", 5.04f), ("AggressiveSlimeBlob", 2.31f), ("SlimeBlob", 7f) };
        Program.Check(AIChoiceTails.Threat(aware, true) == " 나를 인식한 적: AggressiveSlimeBlob 2.3칸, MushroomEnemy 5.0칸."
            && AIChoiceTails.Threat(new List<(string, float)>(), true) == " 나를 인식한 적 없음(보이는 적은 선제공격 안 함)."
            && AIChoiceTails.Threat(new List<(string, float)>(), false) == "" && AIChoiceTails.Threat(null, false) == "",
            "F_threat: the two nearest that noticed this AI; none but held enemies; nothing when no enemy");
        Program.Check(AIChoiceTails.ThreatKind("eat") && AIChoiceTails.ThreatKind("retreat") && AIChoiceTails.ThreatKind("away") && !AIChoiceTails.ThreatKind("step") && !AIChoiceTails.ThreatKind("attack"),
            "F_threat: on eat, retreat and keep-away");
        // D_stopPlain
        Program.Check(AIChoiceTails.Stop(true) == "지금 동작 중단 — 지금 하는 몸 동작만 멈춤(멈춘 뒤 서서 다시 판단). 원래 부탁과 목표는 유지."
            && AIChoiceTails.Stop(false) == "지금 동작 중단 — 지금 하는 일 없음: 고르면 변화 없이 다시 판단.",
            "D_stopPlain: what stopping changes, and nothing when nothing runs");
        // the brain uses them (source checks)
        string root = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string food = Repo.Read(Path.Combine(root, "AIBase.cs")), cands = Repo.Read(Path.Combine(root, "AIBrain.Candidates.cs")), loop = Repo.Read(Path.Combine(root, "AIBrain.Loop.cs"));
        Program.Check(food.Contains("AIChoiceTails.EatHead(f.id.ToString(), f.hunger, f.heal, f.count)") && food.Contains("dup.factTail = tail;") && !food.Contains("$\"먹기(배고픔) — {f.id}"),
            "AIBase.cs: the hunger eat option uses EatHead; its running effect is the factTail");
        Program.Check(cands.Contains("factTail = AIItems.RunningTail(server, player, hi.id, hi.variation, runningFx)") && cands.Contains("desc = AIChoiceTails.Stop(true)") && cands.Contains("desc = AIChoiceTails.Stop(running)")
            && cands.Contains("if (!cannot && forMe) Aware.Add((e.id.ToString(), e.dist));")
            && !cands.Contains("현재 행동 중단 —"),
            "Candidates.cs: the combat eat's running effect is the factTail, the stop texts, the noticing enemies");
        Program.Check(loop.Contains("ChoiceTails(o, candidates, b.Aware, b.HeldAny);") && loop.Contains("AIExpedition.ChoicesSent();")
            && loop.Contains("if (!string.IsNullOrEmpty(c.factTail)) { c.desc += c.factTail; c.factTail = \"\"; }")
            && !loop.Contains("AIChoiceTails.ListPeek(") && !loop.Contains("AIExpedition.InsideCounts("),
            "Loop.cs: the tails (factTail last, used once); no list peek tail");
        Review();
    }

    // 검수 반영 (2026-11-09-선택지-규칙검수.md): 고칠 것 1~3 and the small ones taken
    static void Review()
    {
        // 고칠 것-1: the resume target keeps the original choice time and formats live way values
        var r1Target = new ResumeTarget { Kind = "dig", Key = "dig:38,0", Label = "이동", HasTile = true, X = 38, Y = 0 };
        Program.Check(ExpeditionResumeText.Desc(r1Target, AIWayRules.FromKnown(38, new WayWalls(0), 0f, 0, 0f, 40f), 40f).StartsWith("원작업 재개 — 이동 @(38,0) (40초 전 보류, 지금 기준 아는 길 38칸", StringComparison.Ordinal),
            "R1: the resume text keeps original age and live way value");
        string root = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string exp = File.ReadAllText(Path.Combine(root, "AIExpedition.cs"));
        Program.Check(exp.Contains("float chosenAt = s.Suspended != null && ReferenceEquals(c, s.Suspended) ? s.SuspendedAt : Time.realtimeSinceStartup;")
            && exp.Contains("s.Suspended = s.Current; s.SuspendedAt = s.CurrentAt; }") && exp.Contains("s.Current = c; s.CurrentAt = chosenAt;")
            && exp.Contains("ExpeditionResumeText.Desc(target, way, now - s.SuspendedAt)") && !exp.Contains("s.Suspended.desc"),
            "R1: the choice time is recorded at the start, carried into the suspension and kept on a resume");
        // 고칠 것-2: the 'health went down after eating it' record
        Program.Check(AIFoodEffectText.HarmKept(40, 32, false, false) && !AIFoodEffectText.HarmKept(40, 32, true, false) && AIFoodEffectText.HarmKept(28, 20, true, true)
            && !AIFoodEffectText.HarmKept(30, 30, false, false) && !AIFoodEffectText.HarmKept(30, 35, false, true),
            "R2: kept only when health went down with no enemy near, or the food's own data lowers health");
        Program.Check(AIFoodEffectText.HarmText("BombPepper", 28, 20, 30f) == " 지난번(30초 전) BombPepper를 먹은 1초 뒤 체력 28→20(줄었음)."
            && AIFoodEffectText.HarmText("BombPepper", 28, 20, 121f) == "" && AIFoodEffectText.HarmText("BombPepper", 28, 28, 5f) == "",
            "R2: said for HarmMaxAgeSeconds (120 s) only, with its age");
        string combat = File.ReadAllText(Path.Combine(root, "AICombat.cs"));
        Program.Check(combat.Contains("AIVitals.NoteAteHealth(_id, _hpBefore, hp, near, FoodHurts(server, _id, _variation), now);") && combat.Contains("_enemyNear = EnemyNear(server, player);")
            && combat.Contains("if (AIFoodEffectText.HarmKept(before, after, enemyNear, foodHurts)) _ateHp[id] = (before, after, now); else _ateHp.Remove(id);"),
            "R2: the eat skill checks for an enemy near at the start and at the record, and the food data");
        // 작은 것 12: the host on this AI's tile has no direction
        string same = AIFollowFar.ExitHostNote(30, -8, 27, -8, 27, -8, "동", true);
        Program.Check(same == " 호스트는 내 위치 바로 곁, 이 출구에서는 3칸(3칸 멀어짐)." && !same.Contains("0칸"), $"S12: '{same}'");
        string loop = Repo.Read(Path.Combine(root, "AIBrain.Loop.cs")), bas = Repo.Read(Path.Combine(root, "AIBase.cs")), xp = Repo.Read(Path.Combine(root, "AIExperience.cs"));
        Program.Check(xp.Contains("GetBuffer<SummarizedConditionEffectsBuffer>(player, true)"), "S5: the max health reads the condition buffer read-only");
        Program.Check(bas.Contains("ToUnixTimeSeconds(); m.reread = true;") && bas.Contains("ToUnixTimeSeconds(); m.reread = false;") && bas.Contains("({ContentsWhen(c)} {has}개)")
            && bas.Contains("\"열지 않고 다시 읽었을 때(근처 레시피 버튼 사용 뒤)\""),
            "S10: a chest read again after a recipe button is not said as opened");
    }

    // §4.3: the four meanings the scripts used to read from a choice's words are fields set where the choice is made
    static void StructuredMeanings()
    {
        string S(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
        string items = S("AICombat.cs"), food = S("AIBrain.Candidates.Food.cs"), bas = S("AIBase.cs"), build = S("AIBrain.Loop.Build.cs"),
            gather = S("AIBrain.Candidates.Gather.cs"), group = S("AIGathering.cs"), hand = S("AIBrain.GatherHand.cs"),
            craft = S("AICraft.cs"), prep = S("AIBrain.Prep.cs"), cs = S("AIBrain.CraftScript.cs"), tails = S(Path.Combine("Core", "AIChoiceTails.cs"));
        bool select = true;
        foreach (var f in new[] { "AIBrain.GatherScript.cs", "AIBrain.CraftScript.cs", "AIBrain.MoveScript.cs" })
            select &= S(f).Contains("Heal = c.kind == \"eat\" && (c.combatHeal || c.healOverTime)") && !S(f).Contains("Heals(");
        Program.Check(select && build.Contains("if (c.healOverTime) c.desc += hp;   // F_eatHp") && !tails.Contains("Heals(")
            && items.Contains("public static string HealInfo(World server, ObjectID id, int variation) => Heal(server, id, variation).text;")
            && items.Contains("public static bool HealOverTime(World server, ObjectID id, int variation) => Heal(server, id, variation).overTime;")
            && items.Contains("if (cd.conditionID == ConditionID.HealOverTime) { parts.Add(")
            && food.Contains("combatHeal = true, healOverTime = AIItems.HealOverTime(server, hi.id, hi.variation),")
            && bas.Contains("if (dup != null) { dup.desc = d; dup.factTail = tail; dup.healOverTime = AIItems.HealOverTime(server, f.id, f.variation); continue; }")
            && bas.Contains("healOverTime = AIItems.HealOverTime(server, f.id, f.variation), desc = d, factTail = tail });")
            && bas.Contains("public static List<(ObjectID id, int variation, int count, int hunger, string heal)> InBag("),
            "D recovery: selection = combatHeal || healOverTime, the health tail = healOverTime; a duplicate keeps combatHeal and takes the shown variant's healOverTime; InBag keeps its five values");
        Program.Check(gather.Contains("bool explosive = AIWallData.IsExplosive(server, obj);") && gather.Contains("string risk = AIWallRisk.Text(explosive);")
            && gather.Contains("explosiveWall = explosive, toolShort = est <= red,") && group.Contains("groupExplosive |= m.explosiveWall;")
            && group.Contains("explosiveWall = groupExplosive,") && hand.Contains("if (c.kind != \"mine\" || c.progress || c.toolShort) return ObjectID.None;") && !hand.Contains("\"도구 부족\""),
            "D explosive / tool short: the mine's wall is read once for its words and its field, a group ORs its members, the off-goal ore filter reads toolShort (est = red is short)");
        Program.Check(craft.Contains("walk.craftWalk = CraftRole.CheckWalk;") && prep.Contains("walk.craftWalk = CraftRole.StationWalk;")
            && cs.Contains("if (k == \"dig\" && c.craftWalk == CraftRole.CheckWalk) return CraftRole.CheckWalk;")
            && cs.IndexOf("c.craftWalk == CraftRole.CheckWalk", StringComparison.Ordinal) < cs.IndexOf("c.craftWalk == CraftRole.StationWalk", StringComparison.Ordinal)
            && !cs.Contains("로 가서 확인 —") && !cs.Contains("기억한 제작대로 가기"),
            "D station walk: the remembered-station check and the enough-materials walk carry their role; CraftRoleOf reads it (check first), not the words");
    }
}
