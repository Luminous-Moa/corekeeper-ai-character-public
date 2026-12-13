// TestReportInputs — shared input builders and JSON fragment helpers for Core report/side-fact tests.
using System.Text.Json;

public static class TestReportInputs
{
    public static string Esc(string s) => AIReportStock.Esc(s);

    public static JsonDocument ParseField(string fieldFragment)
        => JsonDocument.Parse("{" + (fieldFragment ?? "").TrimEnd(',') + "}");

    public static GoalObsFact GoalObs(string comp = "", string blocked = "", string noChoice = "")
        => new GoalObsFact(
            string.IsNullOrEmpty(comp) ? GoalCompletionFact.Empty : GoalCompletionFact.Domain(comp),
            string.IsNullOrEmpty(blocked) ? GoalBlockedFact.Empty : new GoalBlockedFact(GoalBlockedKind.FeatureStall, domainNote: blocked),
            string.IsNullOrEmpty(noChoice) ? PlaceNoChoiceFact.Empty : new PlaceNoChoiceFact(false, PlaceNoChoiceKind.NoSpot, noChoice));

    public static ReportGearFacts MaintGear(MaintenanceStateSnapshot maint)
        => new ReportGearFacts { Maintenance = maint };
}
