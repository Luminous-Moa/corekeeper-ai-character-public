// 접속 끝 지시 처리 (2026-11-15; work/2026-11/2026-11-15-접속끝-지시/design.md 2판 5절-1): Core/AIJoinEnd.cs — every open host
// instruction closes as 접속끝 at the join's end (with the note of the state it was in), the order event's d keeps its old
// bytes when nothing is added, the close's extra fields and session_end's shape as ExpRecorder writes them, and the
// wiring in the mod (pinned by its source text: Reset closes first, OnReset writes session_end into s.rec only, the
// joined mark is set at Walking).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class JoinEndTests
{
    static string Between(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return ""; int j = s.IndexOf(b, i + a.Length, StringComparison.Ordinal); return j < 0 ? s.Substring(i) : s.Substring(i, j - i); }

    public static void Run()
    {
        // ---- JE1 CloseAll: 받음 · 따름 · 미룸 · 막힘 close as 접속끝; closed ones stay as they were
        var ho = new AIHostOrders();
        ho.Add(new HostOrder { Id = 1, Text = "구리 광석 10개 캐 와", At = 100f, State = "따름", Note = "구리부터 캔다", Source = "llm:gemini#3" }, null);
        ho.Add(new HostOrder { Id = 2, Text = "/ai goal 나무 30", At = 200f, State = "미룸", Note = "곡괭이가 약해 미룸" }, null);
        ho.Add(new HostOrder { Id = 3, Text = "다리 놓아 줘", At = 250f, State = "막힘", Note = "길이 없음" }, null);
        ho.Add(new HostOrder { Id = 4, Text = "상자 하나 만들어 줘", At = 290f, State = "받음" }, null);
        var seen = new List<string>();
        var closed = AIJoinEnd.CloseAll(ho, "left the hosted game", 300f, (o, c) => seen.Add($"{o.Id}:{c.Was}->{o.State}"));
        Program.Check(closed.Count == 4 && string.Join(",", seen) == "1:따름->접속끝,2:미룸->접속끝,3:막힘->접속끝,4:받음->접속끝",
            "JE1a. every open instruction closes as 접속끝, oldest first, the callback after each change — got " + string.Join(",", seen));
        Program.Check(closed[0].Note == "구리부터 캔다" && closed[1].Note == "곡괭이가 약해 미룸" && closed[3].Note == "" && closed[0].Text == "구리 광석 10개 캐 와"
            && Math.Abs(closed[0].AgoS - 200) < 0.01 && Math.Abs(closed[3].AgoS - 10) < 0.01,
            "JE1b. each close keeps the note of the state it was in (Change overwrites it), its words and the seconds since given");
        Program.Check(closed.All(c => c.Why == "접속이 끝나 지시 목록을 비움(left the hosted game)") && AIJoinEnd.Why(null) == "접속이 끝나 지시 목록을 비움(reset)",
            "JE1c. the why is the game's fact with the leave's reason");
        Program.Check(ho.OpenAll().Count == 0 && ho.Count == 1 && ho.Latest.Id == 4 && ho.Latest.State == "접속끝" && ho.Latest.Source == null && ho.Latest.Note == AIJoinEnd.Note
            && !AIHostOrders.IsOpen(AIJoinEnd.State) && AIPlanRules.OrderState(AIJoinEnd.State) == null,
            "JE1d. nothing open after it (the latest stays for context, closed), 접속끝 is closed and never an answer's order word");

        var ho2 = new AIHostOrders();
        ho2.Add(new HostOrder { Id = 7, Text = "철 캐 와", At = 10f, State = "미룸", Note = "나중에" }, null);
        ho2.Add(new HostOrder { Id = 8, Text = "고마워", At = 20f, State = "받음" }, null);
        AIHostOrders.Change(ho2.Latest, "답함", "인사", "talk", null);
        var c2 = AIJoinEnd.CloseAll(ho2, "turned off by host (/ai off)", 30f, null);
        Program.Check(c2.Count == 1 && c2[0].Id == 7 && ho2.Latest.Id == 8 && ho2.Latest.State == "답함" && ho2.Find(7) == null,
            "JE1e. the latest already closed (답함) is not touched; the earlier open one closes and drops out");
        Program.Check(AIJoinEnd.CloseAll(new AIHostOrders(), "x", 0f, (o, c) => throw new Exception("no call")).Count == 0 && AIJoinEnd.CloseAll(null, "x", 0f, null).Count == 0,
            "JE1f. nothing open: nothing closes, no callback");

        // ---- JE2 the order event's d: no extra = the bytes AIExperience.Order wrote before this feature
        string old = "{\"text\":\"구리 광석 10개 캐 와\",\"was\":\"받음\",\"now\":\"따름\",\"why\":\"호스트 \\\"부탁\\\"\",\"report\":3,\"trigger\":\"host_said\",\"host\":\"Luminous\",\"tile\":[1,2],\"about\":[\"o:1\"]}";
        string got = AIJoinEnd.OrderD("구리 광석 10개 캐 와", "받음", "따름", "호스트 \"부탁\"", 3, "host_said", "Luminous", ",\"tile\":[1,2]", "", ",\"about\":[\"o:1\"]");
        Program.Check(got == old, "JE2a. OrderD without extra is the old order d, byte for byte — got " + got);
        string withId = AIJoinEnd.OrderD("구리 광석 10개 캐 와", "받음", "따름", "호스트 \"부탁\"", 3, "host_said", "Luminous", ",\"tile\":[1,2]", AIJoinEnd.OrderIdExtra(7), ",\"about\":[\"o:1\"]");
        Program.Check(withId == old.Replace(",\"about\":", ",\"id\":7,\"about\":") && AIJoinEnd.OrderIdExtra(0) == "" && AIJoinEnd.OrderIdExtra(-1) == "",
            "JE2c. ordinary order changes add one positive instruction id while keeping place and about");
        Program.Check(AIJoinEnd.OrderD("a", "따름", "끝남", "", 0, "goal_done", "", "", null, "") == "{\"text\":\"a\",\"was\":\"따름\",\"now\":\"끝남\",\"why\":\"\",\"report\":0,\"trigger\":\"goal_done\",\"host\":\"\"}",
            "JE2b. no place, no host, no about: the old shape too");

        // ---- JE3 the close's extra and session_end as ExpRecorder writes them
        var cl = new AIJoinEnd.Closed { Id = 7, Text = "구리 광석 10개 캐 와", Was = "따름", Note = new string('가', 130), Why = AIJoinEnd.Why("left the hosted game"), AgoS = 1830.4 };
        string extra = AIJoinEnd.CloseExtra(cl, 41);
        Program.Check(extra == ",\"id\":7,\"note\":\"" + new string('가', 120) + "…\",\"ago_s\":1830,\"last_report\":41",
            "JE3a. the extra fields: id, the note cut to 120 here, whole seconds, last_report — got " + extra);
        string sd = AIJoinEnd.SessionEndD("left the hosted game", 41, new List<int> { 7, 9 });
        Program.Check(sd == "{\"reason\":\"left the hosted game\",\"last_report\":41,\"closed\":2,\"orders\":[7,9]}", "JE3b. session_end d — got " + sd);
        Program.Check(AIJoinEnd.SessionEndD("restart after /ai on", 0, null) == "{\"reason\":\"restart after /ai on\",\"last_report\":0,\"closed\":0,\"orders\":[]}",
            "JE3c. a join that closed nothing still writes its boundary (closed 0)");
        Program.Check(AIJoinEnd.LogLine("left the hosted game", 2) == "EXP: session end (left the hosted game): closed 2", "JE3d. the Player.log line of the boundary");
        string dir = Path.Combine(Path.GetTempPath(), "joinend-" + Guid.NewGuid().ToString("N"));
        try
        {
            var rec = new ExpRecorder(dir, "w1", "gemini") { Clock = () => 1_800_000_000 };
            rec.Load();
            rec.Event("order", null, new List<string> { "player:Luminous" }, "game",
                AIJoinEnd.OrderD(cl.Text, cl.Was, AIJoinEnd.State, cl.Why, 38, AIJoinEnd.Trigger, "Luminous", ",\"tile\":[12,-3]", AIJoinEnd.CloseExtra(cl, 41), ""));
            rec.Event("session_end", null, null, "game", AIJoinEnd.SessionEndD("left the hosted game", 41, new List<int> { 7 }));
            var lines = File.ReadAllLines(Path.Combine(dir, "events.jsonl"));
            var o = ExpJson.Parse(lines.First(l => l.Contains("\"kind\":\"order\""))) as Dictionary<string, object>;
            var od = ExpJson.GetO(o, "d");
            Program.Check(ExpJson.GetS(o, "src") == "game" && ExpJson.GetS(od, "now") == "접속끝" && ExpJson.GetS(od, "was") == "따름" && ExpJson.GetS(od, "trigger") == "session_end"
                && ExpJson.GetI(od, "report") == 38 && ExpJson.GetI(od, "last_report") == 41 && ExpJson.GetI(od, "id") == 7 && ExpJson.GetI(od, "ago_s") == 1830
                && ExpJson.GetS(od, "host") == "Luminous" && ExpJson.GetS(od, "why") == "접속이 끝나 지시 목록을 비움(left the hosted game)" && ExpJson.GetS(od, "note").Length == 121,
                "JE3e. the close's order event reads back (src game, 접속끝, session_end, report = last sent, last_report, id, ago_s, note)");
            Program.Check(lines.Any(l => l.Contains("\"kind\":\"order\"") && l.Contains("\"d\":{\"text\":\"구리 광석 10개 캐 와\",\"was\":\"따름\",\"now\":\"접속끝\",\"why\":\"접속이 끝나 지시 목록을 비움(left the hosted game)\",\"report\":38,\"trigger\":\"session_end\",\"host\":\"Luminous\",\"tile\":[12,-3],\"id\":7,")),
                "JE3f. the old fields first in the old order, then the place, then the new ones (design 2.1)");
            var se = ExpJson.Parse(lines.First(l => l.Contains("\"kind\":\"session_end\""))) as Dictionary<string, object>;
            var sdd = ExpJson.GetO(se, "d");
            Program.Check(ExpJson.GetS(se, "src") == "game" && lines.Last().Contains("\"run\":null,\"ents\":[],\"src\":\"game\",\"d\":{\"reason\":\"left the hosted game\",\"last_report\":41,\"closed\":1,\"orders\":[7]}")
                && ExpJson.GetI(sdd, "closed") == 1 && ExpJson.GetL(se, "id") > ExpJson.GetL(o, "id") && lines.Count(l => l.Contains("\"kind\":\"session_start\"")) == 1,
                "JE3g. session_end: run null, ents [], src game, after the closes; the load's one session_start only");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }

        // ---- JE4 the wiring (source text)
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string pl = File.ReadAllText(Path.Combine(scripts, "AIPlanner.cs")), exp = File.ReadAllText(Path.Combine(scripts, "AIExperience.cs")), mod = File.ReadAllText(Path.Combine(scripts, "AIPlayerSpikeMod.cs"));
        string reset = Between(pl, "public static void Reset(string why", "S.Orders.Clear();");
        int iClose = reset.IndexOf("bool joined = AIJoinEnd.ResetStep(S.Orders, S.Join, why, Time.realtimeSinceStartup, OnOrderClosedAtEnd,", StringComparison.Ordinal),
            iOnReset = reset.IndexOf("AIExperience.OnReset(why, _reportId, closedIds, joined);", StringComparison.Ordinal), iAbort = reset.IndexOf("d.Req.Abort()", StringComparison.Ordinal);
        Program.Check(iClose > 0 && iOnReset > iClose && iAbort > iOnReset && !reset.Substring(0, iClose).Contains("S.Orders") && pl.Contains("public static void MarkJoined() => S.Join.Set();"),
            "JE4a. AIPlanner.Reset: the closing step first (inside ResetStep's try, the mark taken there), then OnReset (the run's end, session_end), then the rest");
        Program.Check(AIJoinEnd.ShouldRecord() && Between(pl, "private static void OnOrderClosedAtEnd(", "\n    }").Contains("if (AIJoinEnd.ShouldRecord()) AIExperience.Order(")
            && Between(exp, "public static void OnReset(", "s.failedWorld = null;").Contains("if (joined && AIJoinEnd.ShouldRecord())"),
            "JE4f. 검수 M1: one switch for the join-end records (ShouldRecord, now always true) guards both writes");
        string change = "AIExperience.Order(o.Text, was, o.State, why, _reqReport, _reqTrigger, S._orderAbout, extra: AIJoinEnd.OrderIdExtra(o.Id));";
        string facts = File.ReadAllText(Path.Combine(scripts, "AIPlanner.GoalFacts.cs"));
        Program.Check(pl.Contains("AIExperience.Order(o.Text, c.Was, o.State, c.Why, _reqReport, AIJoinEnd.Trigger, null, \"game\", AIJoinEnd.CloseExtra(c, _reportId), noLoad: true);")
            && !Between(pl, "private static void OnOrderClosedAtEnd(", "\n    }").Contains("AddEventRecord(")
            && Between(pl, "private static void OnOrderChanged(", "\n    }").Contains(change)
            && Between(facts, "private static void OnOrderStopped(", "\n    }").Contains(change),
            "JE4b. join end writes to the held recorder only. Changes and /ai stop pass the instruction id to the existing event");
        string onReset = Between(exp, "public static void OnReset(", "s.failedWorld = null;");
        Program.Check(onReset.IndexOf("s.rec.End(", StringComparison.Ordinal) > 0 && onReset.IndexOf("held.Event(\"session_end\"", StringComparison.Ordinal) > onReset.IndexOf("s.rec.End(", StringComparison.Ordinal)
            && onReset.IndexOf("s.rec.SaveState();", StringComparison.Ordinal) > onReset.IndexOf("held.Event(\"session_end\"", StringComparison.Ordinal)
            && !onReset.Contains("Rec(") && Between(exp, "private static ExpRecorder RecHeld()", "\n    }").Contains("s.world == w ? s.rec : null"),
            "JE4c. OnReset: the run's end, then session_end (only when joined, into s.rec of this world: never a Rec() load), then the save");
        Program.Check(exp.Contains("string src = \"llm\", string extra = null, bool noLoad = false)") && exp.Contains("r.Event(\"order\", r.Open?.run, ents, src, AIJoinEnd.OrderD(instruction, was, now, why, report, trigger, host, place, extra ?? \"\", AboutJson(about)));"),
            "JE4d. Order's defaults write what it wrote before (src llm, no extra; AIJoinEnd.OrderD = the old d)");
        int walk = mod.IndexOf("AIPlanner.MarkJoined();", StringComparison.Ordinal);
        Program.Check(walk > 0 && mod.IndexOf("SetStage(Stage.Walking);", walk, StringComparison.Ordinal) > walk && mod.Split(new[] { "AIPlanner.MarkJoined();" }, StringSplitOptions.None).Length == 2
            && mod.Contains("AIPlanner.Reset(why);") && mod.Contains("private static void ResetState(string why = \"reset\")")
            && mod.Contains("ResetState(reason);") && mod.Contains("ResetState(\"left the hosted game\");") && mod.Contains("ResetState(\"restart after /ai on\");") && mod.Contains("ResetState(\"turned off by host (/ai off)\");")
            && !mod.Contains("ResetState();"),
            "JE4e. the joined mark is set once, as the stage becomes Walking; every ResetState passes why the join ended");

        // ---- JE5 ResetStep (검수 권고 1, HEAD 결정 3·6): a leave calls Reset two or three times; an exception in the closing
        var mark = new AIJoinEnd.JoinMark();
        var ho5 = new AIHostOrders();
        ho5.Add(new HostOrder { Id = 1, Text = "구리 캐 와", At = 0f, State = "따름", Note = "n" }, null);
        ho5.Add(new HostOrder { Id = 2, Text = "상자 만들어 줘", At = 5f, State = "받음" }, null);
        mark.Set();
        int each5 = 0, err5 = 0;
        bool j1 = AIJoinEnd.ResetStep(ho5, mark, "left the hosted game", 10f, (o, c) => each5++, e => err5++, out var ids1);
        ho5.Clear();   // what Reset does next (S.Orders.Clear())
        bool j2 = AIJoinEnd.ResetStep(ho5, mark, "left the hosted game", 11f, (o, c) => each5++, e => err5++, out var ids2);
        bool j3 = AIJoinEnd.ResetStep(ho5, mark, "reset", 12f, (o, c) => each5++, e => err5++, out var ids3);
        Program.Check(j1 && string.Join(",", ids1) == "1,2" && !j2 && !j3 && ids2.Count == 0 && ids3.Count == 0 && each5 == 2 && err5 == 0 && !mark.On,
            "JE5a. three Resets of one leave: the first closes 2 and takes the join mark (session_end once), the second and third find nothing and the mark off");
        var ho6 = new AIHostOrders();
        ho6.Add(new HostOrder { Id = 3, Text = "a", At = 0f, State = "따름" }, null);
        ho6.Add(new HostOrder { Id = 4, Text = "b", At = 0f, State = "미룸" }, null);
        var mark6 = new AIJoinEnd.JoinMark(); mark6.Set();
        Exception seen6 = null; bool threw = false, j6 = false; List<int> ids6 = null;
        try { j6 = AIJoinEnd.ResetStep(ho6, mark6, "x", 1f, (o, c) => { if (o.Id == 3) throw new InvalidOperationException("log failed"); }, e => seen6 = e, out ids6); }
        catch { threw = true; }
        Program.Check(!threw && seen6 is InvalidOperationException && j6 && !mark6.On && ids6 != null && ids6.Count == 1 && ids6[0] == 3,
            "JE5b. an exception in the closing callback: ResetStep does not throw (one error to the log), the mark is still taken, the ids closed so far kept — the rest of Reset runs");
        Program.Check(!AIJoinEnd.ResetStep(new AIHostOrders(), new AIJoinEnd.JoinMark(), "restart after /ai on", 0f, null, null, out var ids7) && ids7.Count == 0
            && !AIJoinEnd.ResetStep(null, null, "x", 0f, null, e => throw e, out var ids8) && ids8.Count == 0,
            "JE5c. a reset without a join (no mark: /ai on before Walking, a guid mismatch) writes no boundary; null lists / marks / a throwing error sink are borne");
    }
}
