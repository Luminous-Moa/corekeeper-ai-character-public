// BASEPLANHOSTNOTES: the base_plan and farm_plan judges get the host's words the range judge gets — the notes kept on the
// base's range record (AIBaseAreaAsk.NotesFor), read through AIBaseArea.HostNotes. With notes: both prompts' '호스트 말:' line
// carries them as the range judge's text does; none: '없음'. The wiring from the sources (the game side is not run here).
using System;
using System.IO;
using System.Text.RegularExpressions;

public static class BasePlanHostNotesTests
{
    public static void Run() { Prompts(); Hashes(); BasePlanFlowTests.OnlyClaude(Reread); Wired(); }

    static AreaRecord WithNotes()
    {
        var rec = new AreaRecord();
        var from = new HostOrder { Id = 7, Text = "@Gemini 남쪽 굴까지 기지로 하고 거기에 밭 만들어", HasHostTile = true, HostX = 4, HostY = -18 };
        AIBaseAreaAsk.AddNote(rec, new AreaNote { Unix = 1, By = "호스트", Text = AIBaseAreaAsk.RedoNote("Gemini", from, "남쪽 굴도 기지, 그곳에 밭") });
        AIBaseAreaAsk.AddNote(rec, new AreaNote { Unix = 2, By = "호스트", Text = "호스트(자리 4,-18)가 /ai base 범위 여기 넣기: 코어 남쪽 굴(40칸)" });
        return rec;
    }

    static string HostLine(string text) { foreach (var l in text.Split('\n')) if (l.StartsWith("호스트 말: ", StringComparison.Ordinal)) return l; return null; }

    static void Prompts()
    {
        var notes = AIBaseAreaAsk.NotesFor(WithNotes());
        var none = AIBaseAreaAsk.NotesFor(new AreaRecord());
        string want = "호스트 말: " + string.Join(" / ", notes);

        var farm = new FarmPlanInput { FarmRoom = 40, Members = 2 }; farm.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 9 });
        farm.HostNotes.AddRange(notes);
        var farm0 = new FarmPlanInput { FarmRoom = 40, Members = 2 }; farm0.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 9 });
        farm0.HostNotes.AddRange(none);
        string fp = AIFarmPlanRules.Prompt(farm), fp0 = AIFarmPlanRules.Prompt(farm0);

        var bp = BasePlanMapTests.Room(); bp.HostNotes.AddRange(notes);
        var bp0 = BasePlanMapTests.Room(); bp0.HostNotes.AddRange(none);
        string pp = AIBasePlanMap.Prompt(AIBasePlanMap.Build(bp)), pp0 = AIBasePlanMap.Prompt(AIBasePlanMap.Build(bp0));

        string area = AIBaseAreaMap.Brief(40, notes);
        Program.Check(notes.Count == 2 && notes[0].Contains("거기에 밭 만들어") && HostLine(fp) == want && HostLine(pp) == want && area.Contains(string.Join(" / ", notes)),
            $"BASEPLANHOSTNOTES with notes: the farm_plan and base_plan prompts carry the range judge's notes on their '호스트 말:' line — {want}");
        Program.Check(none.Count == 0 && HostLine(fp0) == "호스트 말: 없음" && HostLine(pp0) == "호스트 말: 없음",
            "BASEPLANHOSTNOTES none: both prompts say '호스트 말: 없음'");
        Program.Check(AIFarmPlanRules.InputHash(farm) != AIFarmPlanRules.InputHash(farm0) && AIBasePlanMap.InputHash(AIBasePlanMap.Build(bp)) != AIBasePlanMap.InputHash(AIBasePlanMap.Build(bp0)),
            "BASEPLANHOSTNOTES: visible host notes change both hashes");
    }

    static void Hashes()
    {
        (string farm, string layout, string fp, string bp) Inputs(params string[] notes)
        {
            var farm = new FarmPlanInput();
            farm.HostNotes.AddRange(notes);
            var input = BasePlanMapTests.Room();
            input.HostNotes.AddRange(notes);
            var grid = AIBasePlanMap.Build(input);
            return (AIFarmPlanRules.InputHash(farm), AIBasePlanMap.InputHash(grid), AIFarmPlanRules.Prompt(farm), AIBasePlanMap.Prompt(grid));
        }
        var pair = Inputs("a", "b");
        var changed = Inputs("a", "c");
        var joined = Inputs("aÿb");
        Program.Check(pair == Inputs("a", "b") && pair == Inputs("a / b")
            && changed.farm != pair.farm && changed.layout != pair.layout
            && joined.farm != pair.farm && joined.layout != pair.layout,
            "BASEPLANHOSTNOTES both hashes follow displayed text including separators and ÿ");
        string last = new string('x', 599);
        Program.Check(Inputs("old", "1", "2", "3", "4", "5", "6") == Inputs("new", "1", "2", "3", "4", "5", "6")
            && Inputs("ab", last) == Inputs("ac", last) && HostLine(Inputs("ab", last).fp) == "호스트 말: a / " + last,
            "BASEPLANHOSTNOTES both prompts and hashes ignore text outside six entries and 600 characters");
    }

    static void Reread()
    {
        foreach (var kind in new[] { AIBasePlanFlow.BasePlan, AIBasePlanFlow.FarmPlan })
        {
            var w = new BasePlanFlowTests.W();
            var farm = new FarmPlanInput { FarmRoom = 40, Members = 2 };
            farm.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 9 });
            var notes = kind == AIBasePlanFlow.BasePlan ? w.In.HostNotes : farm.HostNotes;
            JudgeMap Read() => kind == AIBasePlanFlow.BasePlan ? AIBasePlanFlow.MapOf(w.In, w.Look, w.Ask) : AIBasePlanFlow.MapOf(farm);
            notes.Add("남쪽");
            w.F.Trigger(kind, "base", 0, 0, JudgeWhy.First, w.Now);
            var job = w.Until(30_000).Job;
            if (job == null) { Program.Check(false, $"BASEPLANHOSTNOTES {kind.Name} initial read missing"); continue; }
            w.F.MapRead(job, Read(), w.Now);
            string first = job.MapHash;
            job.Asked = 1;
            job.Retry = "다시";
            foreach (bool change in new[] { false, true })
            {
                if (change) notes[0] = "북쪽";
                w.F.Trigger(kind, "base", 0, 0, JudgeWhy.HostAnswer, w.Now, minR: job.R + 1);
                var read = w.Until(30_000);
                w.F.MapRead(read.Job, Read(), w.Now);
                Program.Check(read.Act == JudgeAct.Read && read.Job == job && job.State == JudgeState.Ready
                    && (change ? job.MapHash != first && job.Asked == 0 && job.Retry == ""
                               : job.MapHash == first && job.Asked == 1 && job.Retry == "다시"),
                    $"BASEPLANHOSTNOTES {kind.Name} reread resets Asked/Retry only for changed notes (changed={change})");
            }
        }
    }

    static string Src(string rel) => Regex.Replace(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n"), @"//[^\n]*", "");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal);
        if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int j = b; j < src.Length; j++) { if (src[j] == '{') depth++; else if (src[j] == '}' && --depth == 0) return src.Substring(i, j - i + 1); }
        return "";
    }

    static void Wired()
    {
        string area = Src("AIBaseArea.cs");
        string input = Body(BasePlanSources.Judge, "static BasePlanInput InputOf(AreaInput a, JudgeJob job, BasePlanLook look)");
        string read = Body(BasePlanSources.Farm, "static void FarmRead(World server, JudgeFlow flow, JudgeJob job, long now)");
        int fill = read.IndexOf("if (AIBaseArea.On) facts.HostNotes.AddRange(AIBaseArea.HostNotes(job.BaseId));", StringComparison.Ordinal), map = read.IndexOf("var jm = AIBasePlanFlow.MapOf(facts, fit);", StringComparison.Ordinal);
        Program.Check(area.Contains("public static List<string> HostNotes(string baseId) => _shareRead ? new List<string>() : AIBaseAreaAsk.NotesFor(Live(baseId));")
                      && Body(area, "static void Send(JudgeDo d)").Contains("var notes = AIBaseAreaAsk.NotesFor(_set?.Find(d.Send.BaseId));")
                      && input.Contains("if (look.AreaOn) input.HostNotes.AddRange(AIBaseArea.HostNotes(job.BaseId));")
                      && fill > 0 && map > fill
                      && Regex.Matches(BasePlanSources.AllCode, @"HostNotes\.Add").Count == 2,
            "BASEPLANHOSTNOTES wired: AIBaseArea.HostNotes = NotesFor of the record Range reads; the base_plan input (range on) and the farm_plan read (before its text is made) fill HostNotes from it, nowhere else");
    }
}
