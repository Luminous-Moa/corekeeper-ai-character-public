// Offline tests for value-based stall recording in ExpRecorder and its rendering in ExpReport.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class StallTests
{
    const string WAIT = "할 수 있는 행동이 기다리기뿐(5번 연속) · 잠시 뺀 대상: mine:3,4(길 없음)";
    const string GATHER_TOOL = "모을 방법이 없음 — 보이는 목표 품목 벽 1개(닿는 것, 그중 도구 부족 1개)";
    const string GATHER_NOSRC = "모을 방법이 없음 — 보이는 목표 품목 벽 0개(닿는 것), 탐험할 새 구역 없음(걷기·파기·기억한 탐색 끝 모두)";
    const string CRAFT_WAITNOTE = "만들 방법이 없음 — 되풀이 실패로 뺀 행동: x(할 수 있는 행동이 기다리기뿐)";

    static long _clock = 1_800_000_000;
    static ExpCond C() => new ExpCond { toolLv = 1, weaponLv = 1, armorLv = 1, hpMax = 110, area = "Slime", cell = "0,0", seen = 100 };

    static (ExpRecorder r, List<string> logs) NewRec(string root, string name)
    {
        string dir = Path.Combine(root, name);
        var logs = new List<string>();
        var r = new ExpRecorder(dir, "w1", "claude") { Clock = () => _clock };
        r.Log = s => logs.Add(s);
        r.Load();
        return (r, logs);
    }

    // One goal run of the upper LLM ("llm:claude#4") that ends with explicit outcome/cls values; returns the recorded row.
    static ExpRun End(ExpRecorder r, string key, string why, string outcome, string cls)
    {
        var g = new object(); string kind = key.Split(':')[0]; string item = key.Contains(":") ? key.Split(':')[1] : "";
        r.GoalStart(g, null, key, kind, item, 5, "llm:claude#4", C());
        r.Play += 60; _clock += 60;
        bool ok = r.GoalEnd(g, why, outcome, cls, 0, C());
        return ok ? r.Book.Rows[r.Book.Rows.Count - 1] : null;
    }

    public static void Run()
    {
        // per process (2026-11-17): two core-tests at once (parallel runs, two worktrees running gates) shared one folder and
        // one deleted the other's files under it (IOException exp_state.json.tmp)
        string root = Path.Combine(Path.GetTempPath(), "core-tests-stall-" + Environment.ProcessId);
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);

        // ---- the wait-only stall of an LLM goal: blocked / only_wait, the sentence kept as the cause, the source kept
        {
            var (r, logs) = NewRec(root, "wait");
            var row = End(r, "gather:Wood", WAIT, "blocked", "only_wait");
            Program.Check(row != null && row.outcome == "blocked" && row.cls == "only_wait", $"wait-only stall recorded blocked/only_wait (got {row?.outcome}/{row?.cls})");
            Program.Check(row != null && row.cause.StartsWith("할 수 있는 행동이 기다리기뿐") && row.sourceRaw == "llm:claude#4", "wait-only stall: cause keeps reason sentence, LLM source kept");
            Program.Check(logs.Count == 0, "wait-only stall: no unexpected recorder logs");
            string rep = ExpReport.Build(r.Book, C(), r.Play, "gather:Wood", new[] { "gather:Wood" });
            Program.Check(rep.Contains("\"key\":\"gather:Wood\"") && rep.Contains("\"blocked\":1") && rep.Contains("할 행동 없음"),
                $"the next report's experience part names the wait-only block of gather:Wood: {ExpRun.Trim(rep, 400)}");
            Program.Check(ExpResolve.Wait("only_wait", 1) == ExpResolve.WaitRetrySec, "a wait-only block is judged again after the short wait (10 min)");
        }

        // ---- an LLM gather stall with explicit tool_weak / no_source values
        {
            var (r, logs) = NewRec(root, "gather");
            var a = End(r, "gather:TinOre", GATHER_TOOL, "blocked", "tool_weak");
            var b = End(r, "gather:Wood", GATHER_NOSRC, "blocked", "no_source");
            Program.Check(a?.cls == "tool_weak" && b?.cls == "no_source", $"LLM gather stalls: explicit cls kept (got {a?.cls}, {b?.cls})");
            Program.Check(logs.Count == 0, "LLM gather stalls: no unexpected recorder logs");
            string rep = ExpReport.Build(r.Book, C(), r.Play, "gather:TinOre", new[] { "gather:TinOre", "gather:Wood" });
            Program.Check(rep.Contains("도구 부족") && rep.Contains("모을 곳 못 찾음"), "the next report names both blocks (도구 부족, 모을 곳 못 찾음)");
        }

        // ---- explicit outcome/cls values decide directly regardless of sentence wording
        {
            var (r, logs) = NewRec(root, "edge");
            var craft = End(r, "craft:TinMiningPick", CRAFT_WAITNOTE, "blocked", "cannot_craft");
            Program.Check(craft?.outcome == "blocked" && craft?.cls == "cannot_craft" && logs.Count == 0, $"explicit cannot_craft kept despite '기다리기뿐' in cause (got {craft?.cls})");
            var ex = End(r, "explore", "nothing left to explore", "exhausted", "");
            Program.Check(ex?.outcome == "exhausted" && ex.cls == "" && ex.cause == "", "explore end: exhausted, empty cls and cause");
            var sys = End(r, "gather:Wood", "3 consecutive failures: HTTP 500 ", "system", "");
            Program.Check(sys?.outcome == "system" && sys.cause == "3 consecutive failures: HTTP 500 " && sys.cls == "", "system end: explicit outcome and cause preserved");
        }
        try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }   // a file still held: left in TEMP, not a failed run
    }
}
