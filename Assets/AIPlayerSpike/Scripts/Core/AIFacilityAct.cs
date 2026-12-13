public static class AIFacilityAct
{
    public static string Act(GoalKind kind, string mode)
    {
        if (kind == GoalKind.Craft) return "craft";
        if (kind == GoalKind.Smelt && (mode == "put" || mode == "take")) return "smelt." + mode;
        if (kind == GoalKind.Cook && (mode == "put" || mode == "fill" || mode == "take")) return "cook." + mode;
        return "";
    }

    public static AIActFact Failure(GoalKind kind, string mode, string item, string second, string where,
        string why, (int id, int x, int y) way)
    {
        string act = Act(kind, mode), type = kind == GoalKind.Cook ? "pot" : "station";
        if (act == "" || !AILifeGoalForm.Facility(where, type) || !WayNotes.WhereTile(where, out int x, out int y)) return null;
        int start = type.Length + 1;
        return new AIActFact {
            Act = act, Item = AIActFact.ItemName(item), StepItem = AIActFact.ItemName(item), Second = act == "cook.put" ? AIActFact.ItemName(second) : "",
            TargetType = type, TargetName = where.Substring(start, where.IndexOf('@') - start), Where = where,
            HasTile = true, X = x, Y = y, Why = why, Way = way, WhyCode = way.id > 0 ? "approach_no_path" : "approach"
        };
    }

    public static bool CookConfirmed(string mode, ILifeResult r)
        => mode == "take" ? r.ResultStage == "received" && r.ConfirmedReceived > 0
            : (mode == "put" || mode == "fill") && r.ResultStage == "inserted" && r.ConfirmedWork > 0;
}
