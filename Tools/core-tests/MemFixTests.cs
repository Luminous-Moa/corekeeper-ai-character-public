// 기억고침묶음 (사용자 결정 2026-11-25): 2 — the report's chat shows a member only the talk said while it was in the world
// (Core/AIChatLog PresentNow · Heard, the mod's IsJoined); 4 — travel-memory.json saved where memory.json is (AIBrain.Reset,
// AITravel.Ensure), when dirty.
using System.Collections.Generic;
using System.IO;

public static class MemFixTests
{
    static void Check(bool ok, string what) => Program.Check(ok, what);
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static int Count(string json) => json.Split(new[] { "{\"from\"" }, System.StringSplitOptions.None).Length - 1;

    public static void Run()
    {
        // ---- 2. who was in the world when a line was said
        var inWorld = new List<string> { "claude", "gpt" };
        var log = new AIChatLog { PresentNow = () => new List<string>(inWorld) };
        log.Add(10f, "host", "Luminous", new List<string> { "claude", "gpt" }, true, "@모두 기지로 와");      // both there
        inWorld.Remove("gpt");                                                                               // /ai gpt off
        log.Add(20f, "host", "Luminous", new List<string> { "claude" }, false, "@Claude 구리 캐 와");          // gpt away
        log.Add(30f, "claude", "Claude", null, false, "알겠어");                                              // gpt away
        inWorld.Add("gpt");                                                                                  // /ai gpt on, joined
        log.Add(40f, "host", "Luminous", new List<string> { "gpt" }, false, "@ChatGPT 나무 좀");
        string gj = log.ReportJson(50f, "gpt", 0, s => s, id => id), cj = log.ReportJson(50f, "claude", 0, s => s, id => id);
        Check(Count(gj) == 2 && gj.Contains("@모두 기지로 와") && gj.Contains("@ChatGPT 나무 좀") && !gj.Contains("구리 캐 와") && !gj.Contains("알겠어") && gj.StartsWith("[{") && gj.EndsWith("}]") && !gj.Contains(",,") && !gj.Contains("[,"),
            "MF2-1 a member off for a while (/ai off) does not see the talk said meanwhile — the lines before and after it, joined by commas as before");
        Check(Count(cj) == 4, "MF2-2 a member in the world all along sees every line");
        var off = new List<string> { "claude" };
        var log2 = new AIChatLog { PresentNow = () => new List<string>(off) };
        log2.Add(10f, "gpt", "ChatGPT", null, false, "내 말");   // (said while not in the list: its own line all the same)
        Check(log2.ReportJson(20f, "gpt", 0, s => s, id => id).Contains("내 말") && AIChatLog.Heard(log2.Lines[0], "gpt"), "MF2-3 a member's own say is always its own (FromId)");
        // no PresentNow (the tests, a log made without the mod): every member sees every line, byte for byte as before
        var a = new AIChatLog(); var b = new AIChatLog { PresentNow = () => new List<string> { "claude", "gpt", "gemini", "grok" } };
        foreach (var l in new[] { a, b }) { l.Add(1f, "host", "Luminous", new List<string> { "gemini" }, false, "@Gemini 안녕"); l.Add(2f, "gemini", "Gemini", null, false, "안녕!"); }
        Check(a.Lines[0].Present == null && a.ReportJson(5f, "grok", 0, s => s, id => id) == b.ReportJson(5f, "grok", 0, s => s, id => id) && Count(a.ReportJson(5f, "grok", 0, s => s, id => id)) == 2,
            "MF2-4 PresentNow null: Present null, every member sees every line (the report as before); everyone present: the same bytes");
        var thr = new AIChatLog { PresentNow = () => throw new System.InvalidOperationException("x") };
        thr.Add(1f, "host", "Luminous", new List<string> { "claude" }, false, "@Claude x");
        Check(thr.Lines.Count == 1 && thr.Lines[0].Present == null && Count(thr.ReportJson(2f, "gpt", 0, s => s, id => id)) == 1, "MF2-5 PresentNow throws: the line is kept, for everyone");
        // the slim chat: of the heard lines only — the last SlimLast and chat_more count those
        var sl = new AIChatLog { PresentNow = () => new List<string>(inWorld) };
        inWorld.Clear(); inWorld.Add("claude");
        for (int i = 0; i < 15; i++) sl.Add(100f + i, "claude", "Claude", null, false, "c" + i);           // gpt away
        inWorld.Add("gpt");
        for (int i = 0; i < 12; i++) sl.Add(200f + i, "claude", "Claude", null, false, "h" + i);           // gpt there
        string ss = sl.ReportJsonSlim(300f, "gpt", int.MaxValue, s => s, id => id, null, out int more);
        Check(Count(ss) == AIChatLog.SlimLast && more == 12 - AIChatLog.SlimLast && ss.Contains("\"h11\"") && !ss.Contains("\"c14\"") && !ss.Contains("\"h1\""),
            $"MF2-6 slim: the last {AIChatLog.SlimLast} of the lines it heard, chat_more {more} counts the heard ones left out (not the 15 said while away)");
        string sc = sl.ReportJsonSlim(300f, "claude", int.MaxValue, s => s, id => id, null, out int moreC);
        string scOld = sl.ReportJsonSlim(3000f, "claude", int.MaxValue, s => s, id => id, null, out int moreCOld);
        Check(Count(sc) == 27 && moreC == 0 && Count(scOld) == AIChatLog.SlimLast && moreCOld == 27 - AIChatLog.SlimLast,
            "MF2-7 slim for the member there all along: recent own say preserved within window; past window keeps last 10");
        string mod = Src("AIPlayerSpikeMod.cs"), rep = Src("AIPlanReport.cs"), ev = Src("AIPlanner.Events.cs");
        Check(mod.Contains("if (!IsJoined(a)) continue;\n                bool held; using (AIAgent.Enter(a)) held = AITestControl.HoldsBody;\n                if (AIChatReplay.ClockRuns(true, held)) l.Add(a.Id);")
            && mod.IndexOf("AIPlanner.Chat.PresentNow", System.StringComparison.Ordinal) > mod.IndexOf("AIPlanner.Chat.File = chatFile;", System.StringComparison.Ordinal)
            && ev.Contains("Chat.Capture(") && ev.Contains("AIAgent.Cur?.Id ?? \"\"") && rep.Contains("ChatNameOf = id => AIAgent.ById(id)?.Name ?? id") && Src("Core/AIReportFourZone.cs").Contains("if (chat?.Lines != null)"),
            "MF2-8 wiring: the mod's PresentNow = the members joined (IsJoined) and not held by /ai hold (ClockRuns, as the memory's audience), set beside Chat.File; EventsFactsGather captures Chat for the member in scope and 4-zone Render draws via AIReportFourZone");
        Check(AIChatReplay.ClockRuns(true, false) && !AIChatReplay.ClockRuns(true, true), "MF2-9 a held member's clock does not run: it is left out of a line's Present (the same rule as the memory database's audience)");

        // ---- 4. travel-memory.json where memory.json is saved
        string brain = Src("AIBrain.cs"), travel = Src("AITravel.cs");
        int r0 = brain.IndexOf("public static void Reset()", System.StringComparison.Ordinal);
        string reset = r0 < 0 ? "" : brain.Substring(r0, System.Math.Min(800, brain.Length - r0));
        Check(reset.Contains("AIMemory.Save(false);\n        AITravel.SaveNow();"), "MF4-1 AIBrain.Reset (a leave, /ai off, the game's exit through the leave) saves travel-memory.json right after memory.json");
        Check(travel.Contains("internal static void SaveNow() => SaveSafe(S, \"reset\");") && travel.Contains("private static void Save(State s) { if (!s.Dirty || s.Path == null) return;")
            && travel.Contains("if (s.World == world) return s;\n        Save(s); // retain the last observation before switching worlds"),
            "MF4-2 AITravel.SaveNow: the dirty check of Save (nothing when nothing changed or no world file); another world saves first (Ensure, as before)");
        int nr = travel.IndexOf("internal static void NoteExitResult(", System.StringComparison.Ordinal), ne = travel.IndexOf("internal static void SaveAtMoveEnd()", System.StringComparison.Ordinal);
        string note = nr < 0 || ne < nr ? "" : travel.Substring(nr, ne - nr), moveEnd = ne < 0 ? "" : travel.Substring(ne, System.Math.Min(400, travel.Length - ne));
        Check(note.Contains("r.Outcome = outcome; r.Kind = kind; r.Steps = steps; r.Seq = ++s.ExitSeq; s.Dirty = true; s.ExitDirty = true;") && !note.Contains("SaveSafe(")
            && travel.Contains("r.Visits++; r.Seq = ++s.ExitSeq; s.Dirty = true; s.ExitDirty = true;")
            && moveEnd.Contains("if (!s.Dirty || s.Path == null) return;") && moveEnd.Contains("if (!s.ExitDirty && now < s.NextSave) return;") && !travel.Contains("LastSaveAt") && moveEnd.Contains("s.NextSave = now + SaveIntervalSecs;") && moveEnd.Contains("SaveSafe(s, \"move end\");")
            && travel.Contains("CloseBranch(outcome, ExitOutcomes.OfHalt(kind));\n        AITravel.SaveAtMoveEnd();") && travel.Contains("CloseBranch(\"결과 전에 다른 행동으로 바꿈\", ExitOutcome.Aborted, true); _walk.Stop();\n        AITravel.SaveAtMoveEnd();")
            && travel.Contains("internal static void SaveNow() => SaveSafe(S, \"reset\");") && travel.Contains("try { Save(s); }") && travel.Contains("TRAVEL: travel-memory.json not saved ({why}; said once)"),
            "MF4-3 exit taken/result mark Dirty+ExitDirty; SaveAtMoveEnd saves immediately on ExitDirty or when SaveIntervalSecs elapsed; Reset saves always; saves outside Observe never throw");
    }
}
