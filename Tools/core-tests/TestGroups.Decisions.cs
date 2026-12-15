using System;

internal static partial class TestGroups
{
    static readonly (string, Action)[] GoalAndActionRules =
    {
        ("GATHER-LIMIT", ExplicitGatherLimitTests.Run),
        ("EG", ExtraGoalTests.Run),
        ("FC", FieldChoiceTests.Run),
        ("CF9", ChoiceFixTests.Run),
        ("LR9", ListRepeatTests.Run),
        ("CE", CombatEntryTests.Run),
        ("PB", PathBreakTests.Run),
        ("GW", GearWearTests.Run),
        ("GC", GearWearTests.RunCompare),   // 공용생활 커밋 11: the maintenance comparison (Core/AIGearCompare, design.md 6-3 · 6-4)
        ("SM", SmeltRulesTests.Run),
        ("IT", NonCombatTrimTests.Run),
        ("R1", GoalContractTests.Run),
        ("SU6", SleepUseSkillTests.Run),   // sleep row and SleepSkill (AIBed.cs compiled on doubles), the use input wiring
        ("CP", ChestPointTests.Run),   // look / sort_chest: the where forms, the chest pick, the end kinds, the wiring
    };

    static readonly (string, Action)[] DecisionSafety =
    {
        ("JD5", ScriptOnlyTests.Run),
        ("D1", PrepRestartTests.Run),
        ("D2", FirstStrikeTests.Run),
        ("AV", AvoidZoneTests.Run),
    };

    static readonly (string, Action)[] ChoiceAndPlanRegressions =
    {
        ("FX", ChoiceFactFixTests.Run),
        ("RELIVE", ReliveFixTests.Run),
        ("UP", UpperPlanFixTests.Run),
        ("SRES", StepResultTests.Run),   // 막힘 결과 (the name SR is the smelt_ready group): the step result in one place, the held plan, the real-clock words
        ("SR7B", StepResult7bTests.Run),
        ("L3", LiveThreeTests.Run),
        ("FACT", FactFixTests.Run),
        ("FINAL2", FinalWordingTests.Run),
    };
}
