// Offline checks of the mod's Unity-free core. Domain registrations and execution order are in TestGroups*.cs.
// dotnet run -c Release --project Tools/core-tests [-- <group>]
using System;
using System.Collections.Generic;
using System.Linq;

public static class Program
{
    static int _fail, _ok, _warn;
    // 2026-11-23 (시험흔들림): the failed checks by group and text, repeated under the summary line, so a run that says
    // "FAILED n" also says which (a tail of the output, or a summary of the gates, then names them)
    static readonly List<string> _failed = new List<string>();
    static string _group = "";
    static readonly object _gate = new object();
    internal static void Check(bool ok, string what)
    {
        lock (_gate)
        {
            Console.WriteLine($"  [{(ok ? "OK" : "FAIL")}] {what}");
            if (ok) _ok++; else { _fail++; _failed.Add($"{_group}: {what}"); }
        }
    }

    /// <summary>
    /// A check that reports and never fails the run (사용자 결정 2026-11-09: the scene replay source rules and the W check
    /// list do not block other branches): [WARN] with what it found; the summary line counts them.
    /// </summary>
    internal static void Warn(bool ok, string what)
    {
        Console.WriteLine($"  [{(ok ? "OK" : "WARN")}] {what}");
        if (!ok) _warn++;
    }

    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--only-chp") { ChestPairTests.Run(); Console.WriteLine(_fail == 0 ? $"CHP OK ({_ok})" : $"CHP FAILED {_fail} of {_ok + _fail}"); return _fail; }   // the chest pick group alone
        if (args.Length > 0 && args[0] == "--only-cmy") { CombatManyTests.Run(); Console.WriteLine(_fail == 0 ? $"CMY OK ({_ok})" : $"CMY FAILED {_fail} of {_ok + _fail}"); return _fail; }   // ⑥r 2026-11-26: the many group alone (CMY_TRACE=<scene> for a frame trace)
        if (args.Length > 0 && args[0] == "--only-bos") { BossCombatTests.Run(); Console.WriteLine(_fail == 0 ? $"BOS OK ({_ok})" : $"BOS FAILED {_fail} of {_ok + _fail}"); return _fail; }
        if (args.Length > 0 && args[0] == "--orbit-measure") return CombatManyTests.Measure(args.Length > 1 ? int.Parse(args[1]) : 40);   // ⑥r 결함 1 (design-orbit-2.md): the walking-way candidates side by side in the CSM (not a pass / fail)
        if (args.Length > 0 && args[0] == "--golden-print") return CombatManyTests.GoldenPrint();   // 검수 4 중요 1: the golden lines of CombatManyTests.Golden.cs (print them from a d18ef53b checkout only)
        if (args.Length > 0 && args[0] == "--write-allow") return SourceRulesTests.WriteAllow();   // scene replay 3.4: the machine-made allow lists
        if (args.Length > 0 && args[0] == "--list-fields") return WFieldsTests.List();
        if (args.Length > 3 && args[0] == "--share-r0") return ShareR0Tool.Run(args[1], args[2], args[3]);   // 공용생활 R0: recorded reports in the old and the new form (design.md 4-4)
        if (args.Length > 1 && args[0] == "--explore-judge") return ExploreJudgeTests.Dump(args[1], args.Length > 2 && args[2] == "stalled");   // 탐험 지도 판정: what the Core rules say per scene of a fixture (the decision-model simulation reads it)   // scene replay S0w: the state fields of the W check list
        if (args.Length > 1 && args[0] == "--base-area-prompt") { System.IO.File.WriteAllText(args[1], AIBaseAreaMap.Prompt(AIBaseAreaMap.Build(BaseAreaTests.BusyMap()), new[] { "동쪽 창고도 기지" })); return 0; }   // 기지범위LLM S1: the busy map's judge prompt, to count its tokens
        if (args.Length > 2 && args[0] == "--base-area-prep") return BaseAreaTool.Prep(args[1], args[2], new List<string>(args).GetRange(3, args.Length - 3));   // 기지범위LLM S3: judge-run.mjs — the prompt and meta of an area-input v1
        if (args.Length > 3 && args[0] == "--base-area-crop") return BaseAreaTool.Crop(args[1], int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture), args[3]);   // 기지범위 v2 7-2: a smaller window of a saved input
        if (args.Length > 3 && args[0] == "--base-area-mask") return BaseAreaTool.Mask(args[1], args[2], args[3]);   // … the tiles past the Start circles masked
        if (args.Length > 4 && args[0] == "--base-area-score") return BaseAreaTool.Score(args[1], args[2], args[3], args[4]);   // … the answers read by the mod's rules and scored against a truth file
        if (args.Length > 1 && args[0] == "--base-plan-make-cases") return BasePlanTool.MakeCases(args[1]);   // 기지 설계 ①단계 B6: the synthetic base_plan cases (judge-run --kind base_plan)
        if (args.Length > 1 && args[0] == "--base-plan-make-cases-2") return BasePlanTool.MakeCases2(args[1]);   // 기지 설계 ②단계 N4: the near · move cases (b2-scatter, b2-fresh, b2-host)
        if (args.Length > 2 && args[0] == "--base-plan-prep") return BasePlanTool.Prep(args[1], args[2]);   // … the prompt and meta of a base_plan / farm_plan case
        if (args.Length > 3 && args[0] == "--base-plan-prep-arm") return BasePlanTool.PrepArm(args[1], args[2], args[3]);   // M1a: arm prefix/turn/meta for baseline|precomputed|combined|pure
        if (args.Length > 4 && args[0] == "--base-plan-tool-exec") return BasePlanTool.ToolExec(args[1], args[2], args[3], args[4]);   // M1a: execute tool batch / commit / final check on immutable snapshot
        if (args.Length > 4 && args[0] == "--base-plan-check") return BasePlanTool.CheckOne(args[1], args[2], int.Parse(args[3]), args[4], args.Length > 5 ? int.Parse(args[5]) : 1);   // … one answer read by the mod rules: verdict, picture, retry prompt
        if (args.Length > 2 && args[0] == "--memdb-e2e") return MemDbTests.E2E(args[1], args[2]);   // 기억 통합 SQLite A·B: one real flow (producer -> writer -> DB) for the bridge reader
        if (args.Length > 4 && args[0] == "--memdb-stream") return MemDbTests.Stream(args[1], args[2], int.Parse(args[3]), int.Parse(args[4]));   // the node reader's WAL test: a writer writing while it reads
        if (args.Length > 2 && args[0] == "--memdb-catalog") return MemCatalogTests.Mode(args[1], args[2], args.Length > 3 ? args[3] : null);   // 기억 통합 SQLite C: the writer side of the node test of the member-scoped catalog query
        if (args.Length > 2 && args[0] == "--memdb-migrate") return MemRulesTests.Migrate(args[1], args[2]);   // 기억 SQLite B2: a COPY of a real schema-3 database migrated to 4 (Tools/ai-bridge/test/memrules-migrate.mjs)
        if (args.Length > 2 && args[0] == "--memdb-talk-snapshot") return MemDbReplay.TalkSnapshot(args[1], args[2]);   // 기억 SQLite B11 review 중요-1: the attach snapshot talk part on an existing database
        if (args.Length > 2 && args[0] == "--memdb-attach-recover") return MemDbReplay.AttachRecover(args[1], args[2]);
        if (args.Length > 2 && args[0] == "--memdb-talk-measure") return MemDbReplay.TalkMeasure(args[1], args[2], args.Length > 3 ? int.Parse(args[3]) : AIMemDb.TalkChunkLinesDefault, args.Length > 4 ? int.Parse(args[4]) : 100);   // chatinc: the attach talk part timed in chunks (0: whole) with a probe batch every probeMs (the other records' wait)
        if (args.Length > 2 && args[0] == "--memdb-replay") return MemDbReplay.Run(args[1], args[2], args.Length > 3 ? args[3] : null);   // 기억 SQLite B6: a world folder replayed into a new memory database (events, the attach snapshot of memory.json / avoid-zones.json, known.json, chat.jsonl) — its rows counted and ordered against the files
        if (args.Length > 0 && args[0] == "--sidefacts-dump") return SideFactsDumpTool.Run();
        string only = args.Length > 0 ? args[0] : null;
        var groups = TestGroups.InRunOrder().Concat(new (string name, Action run)[] { ("BOS", BossCombatTests.Run), ("BH", BossHuntTests.Run), ("MT", MoveTacticTests.Run), ("PRE-RELEASE", PreReleaseHardcodingTests.Run), ("PERF-STAGE1", PerfStage1Tests.Run), ("COOK-SKILL", CookSkillTests.Run), ("HUB-POLICY", HubPolicyTests.Run), ("HF", HoeFloorTests.Run) });
        bool matched = false;
        foreach (var g in groups)
        {
            if (only != null && only != g.name) continue;
            matched = true;
            Console.WriteLine($"== {g.name}");
            _group = g.name;
            // a group that throws is one failed check named by its group, and the other groups still run (before: the
            // process ended with an unhandled exception and no summary line)
            try { g.run(); }
            catch (Exception e) { Check(false, $"group {g.name} threw {e.GetType().Name}: {e.Message}"); Console.WriteLine(e.StackTrace); }
        }
        if (only != null && !matched)
        {
            Console.Error.WriteLine($"Unknown test group '{only}'.");
            Console.Error.WriteLine("Registered groups: " + string.Join(", ", groups.Select(g => g.name).Distinct()));
            return 1;
        }
        string warn = $"; scene rule warnings {_warn}";
        Console.WriteLine(_fail == 0 ? $"ALL CHECKS OK ({_ok}){warn}" : $"FAILED {_fail} of {_ok + _fail}{warn}");
        if (_fail > 0)
        {
            // "- " (not "[FAIL]"): tools that count the [FAIL] lines count each failed check once
            Console.WriteLine("failed checks:");
            foreach (var f in _failed) Console.WriteLine("  - " + (f.Length > 300 ? f.Substring(0, 300) + " ..." : f).Replace("\n", " / "));
            Console.WriteLine($"FAILED {_fail}: {string.Join(", ", _failed.ConvertAll(Short))}");
        }
        return _fail;
    }

    // "RW: RW13. a wait ran out: ..." -> "RW: RW13." (the group and the check's first word, its name in most checks)
    static string Short(string f)
    {
        int colon = f.IndexOf(": ", StringComparison.Ordinal);
        int start = colon < 0 ? 0 : colon + 2, sp = f.IndexOf(' ', start);
        if (sp > 0 && f.Substring(start, sp - start) == "group") sp = f.IndexOf(' ', f.IndexOf(' ', sp + 1) + 1);   // "group X threw"
        string head = sp < 0 ? f : f.Substring(0, sp);
        return head.Length > 60 ? head.Substring(0, 60) : head;
    }
}

// S0: the project links Core/ and AIExpCore.cs, and ExpJson behaves as the plan's S1 assumes (null, escapes, nesting).
public static class S0Tests
{
    public static void Run()
    {
        Program.Check(typeof(AIPlanProtocol) != null, "Core/ is linked (AIPlanProtocol)");
        var d = ExpJson.Parse("{\"ok\":true,\"error\":null,\"answer\":{\"say\":\"그는 \\\"이동\\\"이라고\n말함\",\"memo\":{\"why\":\"x\"},\"why\":\"y\"}}") as Dictionary<string, object>;
        Program.Check(d != null && d.ContainsKey("error") && d["error"] == null, "ExpJson: JSON null is a present key with a null value");
        var a = ExpJson.GetO(d, "answer");
        Program.Check(ExpJson.GetS(a, "say") == "그는 \"이동\"이라고\n말함", "ExpJson: escaped quote and newline are decoded");
        Program.Check(ExpJson.GetS(a, "why") == "y", "ExpJson: a nested key of the same name does not shadow the top-level one");
        Program.Check(ExpJson.Parse("{\"a\":1") == null && ExpJson.Parse("") == null && ExpJson.Parse("<html>") == null, "ExpJson: cut, empty and non-JSON bodies give null");
        Program.Check(ExpJson.Parse("{\"n\":3}") is Dictionary<string, object> n && n["n"] is double, "ExpJson: numbers are double");
    }
}
