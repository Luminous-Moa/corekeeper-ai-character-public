public static class AIContinueText
{
    // Preserve the action name when displaying an older continue record.
    public const string EndsFirstStart = "계속하기 — 답이 오기 전에 끝남: ";
    const string WarnEnd = "'지금 하는 행동이 여전히 알맞으면 이어 간다'는 이 선택지에 해당하지 않음. ";
    public static string ForShow(string desc)
    {
        if (desc == null || !desc.StartsWith(EndsFirstStart)) return desc;
        int i = desc.IndexOf(WarnEnd);
        if (i < 0) return desc;
        string warn = desc.Substring("계속하기 — ".Length, i + WarnEnd.Length - "계속하기 — ".Length).TrimEnd();
        return "계속하기 — " + desc.Substring(i + WarnEnd.Length) + " " + warn;
    }
}
