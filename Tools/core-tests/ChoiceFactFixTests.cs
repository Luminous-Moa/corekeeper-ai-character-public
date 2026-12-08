// FX: 선택지 사실 결함 (2026-11-10, 가방상자-결함수정; 진단 work/2026-11/2026-11-10-선택지사실-진단/diagnosis.md) — the words
// that say when a fact was true and what a count counts (Core ExpeditionReportText and the other pure rules).
using System.Collections.Generic;

public static class ChoiceFactFixTests
{
    public static void Run()
    {
        // ② trim #870: a 24 s old reason with "체력 54" while the AI had 81; mate #470: the reason of the step before
        string same = ExpeditionReportText.Guidance("싸움 후 체력 54지만 계속 채집", 24f, true, "나무(Wood) 100개 모으기");
        string before = ExpeditionReportText.Guidance("무덤 회수 단계 유지", 0.2f, false, "내 무덤 열기");
        Program.Check(same == "(24초 전 상위 판단, 수치는 그때 기준) 싸움 후 체력 54지만 계속 채집"
            && before.StartsWith("(0초 전 앞 단계 '내 무덤 열기' 때의 상위 판단 — 지금 단계 아님") && ExpeditionReportText.Guidance("", 3f, true, "x") == "",
            "FX2. the upper reason says its age, and the step it was given for when the step changed since");
        // ⑧ trim #1264: the resume target uses live ResumeTarget + WayValue instead of stale choice text
        var rt8 = new ResumeTarget { Kind = "root", Key = "root:-25,37", Label = "Wood", Item = "Wood", HasTile = true, X = -25, Y = 37 };
        Program.Check(ExpeditionReportText.Resume(rt8, null, 95f) == "Wood @(-25,37) (1분 35초 전 보류, 지금 길 모름)"
            && ExpeditionReportText.Resume(null, null, 1f) == "현재 작업 맥락 유지", "FX8. the resume target shows its age and live way state");
        // ③ trim #503 / #1264: "지금 0/100" beside "가방 Wood 32" read as the bag count
        Program.Check(ExpeditionReportText.Progress(0, 100, 32, 32, true) == "이 단계 시작 뒤 확보 0/100(시작 때 가진 수 32, 지금 32) — 같은 목표를 다시 시작한 단계라 앞 단계 확보분은 세지 않음"
            && ExpeditionReportText.Progress(8, 100, 1, 9, false) == "이 단계 시작 뒤 확보 8/100(시작 때 가진 수 1, 지금 9)", "FX3. the goal count says it counts since this step started, with the count then and now");
        string work = ExpeditionReportText.Work("CopperOre 100개 모으기; 실제 누적 8", new List<(string, long, int)> { ("CopperOre 100개 모으기", 0, 100) });
        // ④ melee #251: the walk saw Mushroom @-32,51 at the screen edge; at the decision it was off the screen and in no choice
        string why = "이동 중 새로 보인 관련 자원 Mushroom(계획 품목) @-32,51; 새로 보인 관련 자원 Wood(계획 품목) @-17,40";
        string noted = TravelSightingText.Note(why, (x, y) => x == -17);
        Program.Check(noted == "이동 중 새로 보인 관련 자원 Mushroom(계획 품목) @-32,51(지금은 화면 밖이라 선택지 없음 — 본 곳 @-32,51); 새로 보인 관련 자원 Wood(계획 품목) @-17,40"
            && TravelSightingText.Note("할 일 없음", (x, y) => false) == "할 일 없음", "FX4. a sighting reason off the screen at the decision says it has no choice now");
        // ⑨ melee #242: a Mushroom goal, the pick broken, the root said "(주요 목표 재료 Wood 나옴)" for the pick's Wood
        var root = new FieldChoice { kind = "root", products = new List<string> { "Wood" } };
        var fg = new FieldGoal { kind = GoalKind.Gather, item = "Mushroom" }; fg.wanted.Add("Mushroom"); fg.wanted.Add("Wood"); fg.prepFor["Wood"] = "WoodMiningPick";
        var craftGoal = new FieldGoal { kind = GoalKind.Craft, item = "" }; craftGoal.wanted.Add("Wood");
        Program.Check(AIFieldChoices.Tag(root, fg) == " (준비 재료 Wood 나옴 — WoodMiningPick 제작용)" && AIFieldChoices.Tag(root, craftGoal) == " (주요 목표 재료 Wood 나옴)",
            "FX9. a preparation craft's material is said as such, a goal craft's material stays the goal material");
        // V6 (사용자 결정 2026-11-10): the mining weapons by item, gear kinds, the swap-slot rule with what must stay
        Program.Check(AIHandCapabilities.Mines("BeamWeapon", "LaserDrillTool") && AIHandCapabilities.Mines("BeamWeapon", "LightningGun") && !AIHandCapabilities.Mines("BeamWeapon", "Flamethrower")
            && AIHandCapabilities.IsHandTool("BeamWeapon", "LightningGun") && !AIHandCapabilities.IsHandTool("Helm", "IronHelm") && !AIHandCapabilities.IsHandTool("Offhand", "IronShield")
            && AIHandCapabilities.IsGearKind("Offhand") && AIHandCapabilities.IsGearKind("Pet") && !AIHandCapabilities.IsGearKind("MeleeWeapon"), "FXV6. the two mining weapons mine and fight; helm and shield are no hand tool; gear kinds");
        Program.Check(AIInventoryRules.WieldSwapSlot(0, 10, i => i >= 8) == 7 && AIInventoryRules.WieldSwapSlot(0, 10, i => true) == -1, "FXV6. the swap slot skips what must stay; none left: no swap");
        Program.Check(work == "지금: CopperOre 100개 모으기; 실제 누적 8 / 지난 단계 CopperOre 100개 모으기: 확보 0/100", "FX3. the work records name the current step first, earlier ones by their count only");
    }
}
