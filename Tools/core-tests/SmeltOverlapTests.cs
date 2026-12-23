// 제련 겹침 (2026-11-15 제련겹침계획 design.md 5-3, session 코어키퍼-AI-캐릭터): the Unity-free rules (Core/AISmeltDefer.cs,
// Core/AISmeltOverlap.cs) and the game wiring read from the sources (AIPlanner.SmeltOverlap.cs and the hooks).
//   SD  안전망 A — the defer rule, the smelt batch key, the plan's Defer, the wiring (4-3)
//   SR  smelt_ready — S2: a deferred batch's time put later and its words (4-2)
//   SO  겹침 셈 — the step times, the line and the wait (the 2026-11-14 22:10 scene as overlap-sim.mjs counts it), the plan board (2-1 ~ 2-4)
//   SOC 겹침 호출 — when to call and the limits, the send-time count, the words, G2 on an overlap answer, the wiring (2-5, 3-1, 3-3, 4-1)
using System;
using System.Collections.Generic;
using System.IO;

public static class SmeltOverlapTests
{
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static string Between(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return ""; int j = s.IndexOf(b, i + a.Length, StringComparison.Ordinal); return j < 0 ? s.Substring(i) : s.Substring(i, j - i); }
    static PlanStep St(string d, string item, int n = 0, string where = null, string mode = null, int slot = -1) => new PlanStep(d, item, n, where, slot: slot, mode: mode);
    const string F = "station:Furnace@-3,0";
    static IList<string> Mats(string item) => item == "CopperWorkbench" ? new List<string> { "CopperBar", "Wood" } : item == "WoodenChest" ? new List<string> { "Wood" } : null;
    static List<(string Do, string Item, string Mode, string Text, int Slot)> Rest(params PlanStep[] s) { var l = new List<(string, string, string, string, int)>(); foreach (var x in s) l.Add((x.Do, x.Item, x.Mode, x.Text, x.Slot)); return l; }

    // ---------------------------------------------------------------- SD
    public static void RunDefer()
    {
        // the later steps (4-3 조건 3, M1: PlanRest — what a step done first used is not counted)
        Program.Check(DeferRule.OnlyStores("CopperBar", Rest(St("store", "CopperBar")), Mats, out string u1) && u1 == "store CopperBar"
            && DeferRule.OnlyStores("CopperBar", Rest(St("store", null, where: "base")), Mats, out string u1b) && u1b == "store base"
            && DeferRule.OnlyStores("CopperBar", Rest(St("store", null, slot: 7)), Mats, out string u1c) && u1c == ""
            && DeferRule.OnlyStores("CopperBar", Rest(), Mats, out string u2) && u2 == "",
            "SD1 a later store (named or generic batch) of the result only, a slot-targeted store, or last step → no later step uses it");
        Program.Check(!DeferRule.OnlyStores("CopperBar", Rest(St("craft", "CopperWorkbench", 1)), Mats, out string u3) && u3 == "craft CopperWorkbench 1"
            && DeferRule.OnlyStores("CopperBar", Rest(St("craft", "WoodenChest", 1), St("store", "Wood")), Mats, out _)
            && !DeferRule.OnlyStores("CopperBar", Rest(St("store", "CopperBar"), St("give", "CopperBar", 3, "host")), Mats, out _),
            "SD2 a later craft that uses it (3 deep), a give of it → used; a craft of something else, a store of another item → not");
        // 4-3 조건 1 · 2 · 4
        Program.Check(DeferRule.Ok(true, false, 103f, true, "store CopperBar", false, out string w1) && w1 == "뒤 단계는 'store CopperBar'뿐이라 결과물을 쓰지 않음"
            && DeferRule.Ok(true, false, 60f, true, "", false, out string w0) && w0 == "뒤 단계가 결과물을 쓰지 않음",
            "SD3 wait, no candidate, 60 s or more left, no later use, not deferred before → deferred: " + w1);
        Program.Check(!DeferRule.Ok(true, false, 59f, true, "", false, out string w2) && w2.StartsWith("남은 시간이 60초 아래(")
            && !DeferRule.Ok(true, true, 200f, true, "", false, out _) && !DeferRule.Ok(false, false, 200f, true, "", false, out _)
            && !DeferRule.Ok(true, false, 200f, false, "craft CopperWorkbench 1", false, out string w3) && w3 == "뒤 단계가 결과물을 씀('craft CopperWorkbench 1')"
            && !DeferRule.Ok(true, false, 200f, true, "", true, out string w4) && w4 == "이 제련 묶음은 이미 한 번 미룸",
            "SD4 59 s left, K1 has a candidate or does a step first, a later craft uses it, the batch deferred once already → stood beside as before");
        // L5: a take with a count no more than my put — the seconds until my count is out, not the station's
        var line = SmeltOverlap.Queue(new List<SmeltPut> { new SmeltPut { Who = "Claude", At = 1000, N = 6, Done = true }, new SmeltPut { Who = "Gemini", At = 1001, N = 24, Done = true } }, 7f);
        var own = SmeltOverlap.WaitModel(line, new SmeltTakeAt { Who = "Claude", At = 1002, Count = 6 }, 7f);
        var all = SmeltOverlap.WaitModel(line, new SmeltTakeAt { Who = "Claude", At = 1002 }, 7f);
        var more = SmeltOverlap.WaitModel(line, new SmeltTakeAt { Who = "Claude", At = 1002, Count = 10 }, 7f);
        Program.Check(own.Model == SmeltOverlap.OwnBatch && own.W == 40f && all.Model == SmeltOverlap.QueueEnd && all.W == 208f && !more.Known
            && !DeferRule.Ok(true, false, own.W, true, "", false, out _) && DeferRule.Ok(true, false, all.W, true, "", false, out _),
            $"SD5 (L5) a take of 6 with my 6 put: 40 s to my count (the station 208 s) → not deferred; no count → the line's end; a count beyond my put → not known ({more.Why})");
        var half = SmeltOverlap.WaitModel(line, new SmeltTakeAt { Who = "Claude", At = 1030, Count = 6, Received = 4 }, 7f);
        Program.Check(half.Model == SmeltOverlap.OwnBatch && half.W == 0f, "SD5b what the step received already counts off the count (2 left, both out by now)");

        // the smelt batch key (2-5, M4 · M7c · N2)
        var book = new SmeltBatchBook();
        var b = book.Touch(F, "CopperBar", 100);
        (bool, long) Load(bool has, long put) => (has, put);
        Program.Check(b != null && b.No == 1 && SmeltBatchBook.Key("Gemini", b) == "Gemini|" + F + "|CopperBar#1" && ReferenceEquals(book.Touch(F, "CopperBar", 150), b),
            "SD6 a batch opens when my plan first names the station and result; naming it again is the same batch (a new plan too)");
        book.Tick(160, (s, o) => Load(true, 140), (s, o) => false);
        book.Defer(b, 170, 140, 103f, 0);
        book.Tick(500, (s, o) => Load(true, 140), (s, o) => false);
        Program.Check(ReferenceEquals(book.Get(F, "CopperBar"), b) && b.Deferred && b.Listed && !DeferRule.Ok(true, false, 200f, true, "", book.Touch(F, "CopperBar", 510).Deferred, out _),
            "SD7 (M7c · N2) deferred, 330 s later with the same put and not in the plan: the batch stays open — no second defer in it, a new plan too");
        var said = book.Tick(520, (s, o) => Load(true, 515), (s, o) => false);
        var nb = book.Get(F, "CopperBar");
        Program.Check(nb != null && nb.No == 2 && !nb.Deferred && nb.HadLoad && said.Count == 1 && said[0].Contains("#1 → #2"),
            "SD8 (N2) a new confirmed put after the deferred batch opens the next batch (its wait may be deferred again)");
        book.Tick(530, (s, o) => Load(false, 0), (s, o) => false);
        Program.Check(book.Get(F, "CopperBar") == null && book.Touch(F, "CopperBar", 540).No == 3, "SD9 my put record there ended (LoadOver) → the batch closes; the next one is #3");
        book.Touch("station:Furnace@9,9", "TinBar", 1000);
        book.Tick(1299, (s, o) => Load(false, 0), (s, o) => false);
        bool openAt1299 = book.Get("station:Furnace@9,9", "TinBar") != null;
        book.Tick(1300, (s, o) => Load(false, 0), (s, o) => false);
        book.Touch("station:Furnace@9,8", "TinBar", 1000); book.Tick(1400, (s, o) => s.EndsWith("9,8") ? Load(true, 999) : Load(false, 0), (s, o) => false);
        Program.Check(openAt1299 && book.Get("station:Furnace@9,9", "TinBar") == null && book.Get("station:Furnace@9,8", "TinBar") != null,
            "SD10 300 s not named by my plan, no put record, not deferred → closed; with my put record still there → kept");
        book.Touch("station:Furnace@1,1", "IronBar", 1000); book.Tick(1200, (s, o) => Load(false, 0), (s, o) => true); book.Tick(1450, (s, o) => Load(false, 0), (s, o) => false);
        Program.Check(book.Get("station:Furnace@1,1", "IronBar") != null, "SD10b the plan naming it keeps it open (300 s from the last time it was named)");
        book.Clear();
        Program.Check(book.Get(F, "CopperBar") == null && book.Touch(F, "CopperBar", 1).No == 1, "SD11 the planner's Reset (the world) clears the batches and their numbers");
        // 검수 하1: deferred with no put record of mine (another's put, a take with no count) — the 300 s rule never closes it; the board saying
        // the station holds none of the result does (then A may defer there again)
        var nb2 = new SmeltBatchBook(); var d = nb2.Touch(F, "TinBar", 100); nb2.Defer(d, 110, 0, 90f, 0);
        nb2.Tick(500, (s, o) => Load(false, 0), (s, o) => false, (s, o) => false);
        nb2.Tick(900, (s, o) => Load(false, 0), (s, o) => false);
        bool kept2 = ReferenceEquals(nb2.Get(F, "TinBar"), d) && d.Deferred;
        var said2 = nb2.Tick(910, (s, o) => Load(false, 0), (s, o) => false, (s, o) => true);
        var again = nb2.Touch(F, "TinBar", 920);
        Program.Check(kept2 && said2.Count == 1 && said2[0].Contains("넣은 기록 없이 미룸") && again.No == 2 && !again.Deferred && DeferRule.Ok(true, false, 200f, true, "", again.Deferred, out _),
            "SD17 (검수 하1) a batch deferred with no put record: 390 s and 790 s later not closed (deferred, not the 300 s rule); the board says empty → closed, the next batch may be deferred");
        var nd = new SmeltBatchBook(); nd.Touch(F, "TinBar", 100); nd.Tick(450, (s, o) => Load(false, 0), (s, o) => false, (s, o) => false);
        Program.Check(nd.Get(F, "TinBar") == null, "SD17b not deferred, no put record, 350 s out of the plan → closed by the 300 s rule as before");

        // the plan's Defer (4-3 동작 1): the stores of the result after the take come out; another store stays; the take is the step now
        var q = new AIPlanQueue();
        var take = St("smelt", "CopperBar", 0, F, "take");
        q.Set("llm:gemini#20", new List<PlanStep> { St("smelt", "CopperBar", 20, F, "put"), take, St("store", "CopperBar"), St("store", "Wood"), St("store", "CopperBar", 5) });
        q.Advance();
        var ties = q.Defer(take, "CopperBar");
        Program.Check(ties.Count == 2 && ties[0].Text == "store CopperBar" && ties[1].Text == "store CopperBar 5" && ReferenceEquals(q.Current, take) && q.Count == 3 && q.Rest().Count == 1 && q.Rest()[0].Text == "store Wood",
            "SD12 Defer: both stores of CopperBar after the take come out (in order), store Wood stays, the take is still the step now");
        Program.Check(q.Defer(q.Rest()[0], "CopperBar").Count == 0 && new AIPlanQueue().Defer(take, "CopperBar").Count == 0, "SD12b only the running take; no plan → nothing");
        // N5: the open K1 wait closes once
        var k1 = new K1State(); k1.Reset("k"); K1Flow.Next(k1, "k", new K1Screen { Verdict = K1Verdict.Wait, Why = "x" }, "key1", 0, 10f, null, null, out _);
        string closed = K1Flow.TakeDone(k1, true, 40f, out float waited);
        Program.Check(closed == "key1" && waited == 30f && k1.CloseWait(42f, out _) == null, "SD13 (N5) the take ends: its open wait is closed once (the next tick's CloseWait finds none)");
        // the words (N3 · N4)
        var back = new SmeltWaitEst { W = 250f, Model = SmeltOverlap.QueueEnd };
        string ev = DeferRule.EventText(F, "CopperBar", 103f, "뒤 단계는 'store CopperBar'뿐이라 결과물을 쓰지 않음", "smelt take CopperBar → store CopperBar", back, "같은 용광로에 Claude 12개분이 더 들어올 계획");
        Program.Check(ev == "station:Furnace@-3,0 CopperBar 꺼내기를 미룸(약 103초 남음, 뒤 단계는 'store CopperBar'뿐이라 결과물을 쓰지 않음). 미룬 단계: smelt take CopperBar → store CopperBar. 지금 다시 꺼내러 가면 곁에서 약 250초 섬(같은 용광로에 Claude 12개분이 더 들어올 계획). 다 구워지면 smelt_ready로 알림. 바로 꺼내려면 set에 smelt take를 다시 넣음",
            "SD14 the event (N3: the seconds stood beside if it went back now): " + ev);
        Program.Check(DeferRule.Line(F, "CopperBar", 20, new SmeltWaitEst { W = 40f, Model = SmeltOverlap.OwnBatch }, -1) == "station:Furnace@-3,0 CopperBar 꺼내기 미룸 — 내 몫 약 20개, 지금 돌아가면 약 40초 섬"
            && DeferRule.Line(F, "CopperBar", 20, new SmeltWaitEst { W = -1f, Model = SmeltOverlap.Unknown }, 185) == "station:Furnace@-3,0 CopperBar 꺼내기 미룸 — 내 몫 약 20개, 시설을 마지막으로 본 지 3분",
            "SD15 the smelt_deferred line: my share, the wait if it went back now; nothing known of the station lately → how long ago it was seen");
        var empty = new BoardStation { Key = F, StateKnown = true, OutputItem = "CopperBar", OutputN = 0, Coming = 0, InputItem = "", InputN = 0 };
        var full = new BoardStation { Key = F, StateKnown = true, OutputItem = "CopperBar", OutputN = 3 };
        var coming = new BoardStation { Key = F, StateKnown = true, OutputItem = "CopperBar", Coming = 4, InputItem = "CopperOre", InputN = 4 };
        Program.Check(DeferRule.BoardEmpty(empty, "CopperBar", "CopperOre") && !DeferRule.BoardEmpty(full, "CopperBar", "CopperOre") && !DeferRule.BoardEmpty(coming, "CopperBar", "CopperOre")
            && !DeferRule.BoardEmpty(new BoardStation { Key = F }, "CopperBar", "CopperOre") && !DeferRule.BoardEmpty(null, "CopperBar", null),
            "SD16 (N4) the board's row with none of the result out or coming and none of its material in → the line goes; state not known → it stays");

        // the wiring (read from the sources)
        string pl = Src("AIPlanner.cs"), ca = Src("AIPlanner.CraftAsk.cs"), so = Src("AIPlanner.SmeltOverlap.cs"), rp = Src("AIPlanReport.cs"), dc = Src("AIDecisions.cs"), sm = Src("AISmelt.cs");
        string tick = Between(ca, "private static void TickSmeltWait(", "private static void K1Apply(");
        int dHook = tick.IndexOf("if (act == K1Act.Wait && cand == null && sc.Verdict == K1Verdict.Wait && K1Defer(server, player, now, take, takeKey, station, output, f)) return;", StringComparison.Ordinal);
        Program.Check(dHook > tick.IndexOf("var act = K1Flow.Next(", StringComparison.Ordinal) && dHook < tick.IndexOf("if (act != K1Act.Do || cand?.Ref == null) return;", StringComparison.Ordinal) && tick.IndexOf("AIBrain.InCombatNow || _req != null") < dHook,
            "SD-W1 TickSmeltWait: A is looked at after K1's decision is noted (its wait opened), only when it waits with no candidate — not in a fight, not while a report is on the way");
        string defer = Between(so, "private static bool K1Defer(", "\n    }\n");
        Program.Check(defer.Contains("if (!SmeltDeferOn ||") && so.Contains("private static bool SmeltBatchesOn => SmeltDeferOn || OverlapOn;")
            && defer.Contains("var restSteps = PlanRest();") && defer.Contains("var rest = restSteps.ConvertAll(") && !defer.Contains("PlanRestWithEarly")
            && so.Contains("private static bool SmeltDeferOn => AITestSwitches.SmeltDefer;")
            && defer.Contains("DeferRule.Ok(true, false, left, only, users, b.Deferred, out string why)") && !Between(defer, "DeferRule.Ok(", "out string why)").Contains("HostOrder"),
            "SD-W2 K1Defer: behind craftscript + smeltdefer.on; the later steps by PlanRest (M1); the host's instructions are not a condition (H1)");
        int mark = defer.IndexOf("Ov.DeferEnd = bkey;"), end = defer.IndexOf("try { AIGoals.EndGoal(server, player, now, deferEnd, EndOrder.ClearStopReport, \"꺼내기 미룸\"); }") * (defer.Contains("AIGoals.EndIn(StepPath.Defer, \"꺼내기 미룸 — \" + why, \"꺼내기 미룸: \" + why)") ? 1 : -1);
        Program.Check(mark > 0 && end > mark && defer.Contains("finally { Ov.DeferEnd = null; }") && defer.IndexOf("S.Plan.Defer(take, output)") < mark && defer.IndexOf("AISmelt.DropK1Held();") < end
            && defer.Contains("AIYesNo.NoteCode(AIAgent.Cur, \"defer|\" + bkey, DeferRule.QuestionId, facts, true);") && defer.Contains("AddEventRecord(EventRecord.CraftSmeltDefer("),
            "SD-W3 (M6 · N5) the take ends cancelled with trigger goal_done (OnGoalEnded's done branch as it is: 공용 끝 정리, next step or plan_done, owed, idle work, report), marked while it runs; one NoteCode and the event");
        string ended = Src("AIPlanner.StepResult.cs");
        Program.Check(ended.Contains("string unused = AISmelt.UnusedAfterStep(r.Source, r.Step);\n        if (S.SmeltOv.DeferEnd != null) unused = null;")
            && ca.Contains("K1Json.WaitOutcome(waited, S.SmeltOv.DeferEnd != null ? DeferWaitEnd : K1Rule.WaitEnd(true))") && ended.Contains("K1TakeDone(now);") && ended.Contains("bool done = r.Outcome == \"completed\" || r.Path == StepPath.Defer;"),
            "SD-W4 (M6 · N5) the done branch: the K1 wait closes as '미룸' (not '가공 끝'), no N7 pause; the rest of the branch unchanged");
        Program.Check(Between(pl, "public static void Reset(string why", "\n    }\n").Contains("S.SmeltOv.Clear();") && pl.Split(new[] { "SmeltOv.Clear()" }, StringSplitOptions.None).Length == 2
            && !Between(Src(Path.Combine("Core", "AIPlanRules.cs")), "public void Set(string source, IList<PlanStep> steps)", "\n    }\n").Contains("Batches"),
            "SD-W5 (M7c) the batches (what was deferred) are cleared by the planner's Reset only — not by a new plan or K1's reset");
        Program.Check(Src("AIReportGather.cs").Contains("F.SmeltDeferredRows = AIPlanner.CaptureSmeltDeferred(server, player);")
            && rp.Contains("AIReportFourZone.Render(input)")
            && Src(Path.Combine("Core", "AIReportFourZone.cs")).Contains("AIReportWorld.SmeltDeferredField(input.World, esc)")
            && Src(Path.Combine("Core", "AIReportWorld.cs")).Contains("\\\"smelt_deferred\\\":")
            && Between(so, "internal static List<SmeltDeferredRowFact> CaptureSmeltDeferred(", "\n    }\n").Contains("if (!SmeltDeferOn) return rows;")
            && Between(so, "internal static List<SmeltDeferredRowFact> CaptureSmeltDeferred(", "\n    }\n").Contains("PlanTakesSmelt(b.Station, b.Output, b.TakeStep)"),
            "SD-W6 (M7d · N4) the report's smelt_deferred: none with the switch off; a line stops when the plan takes it again (the deferred step itself not counted) or the board says it is empty");
        Program.Check(dc.Contains("File.Exists(Path.Combine(Dir, \"smeltdefer.on\"))") && dc.Contains("SWITCH-FILE smelt defer:") && pl.Contains("        TickSmeltBatches(server, player, now);")
            && Between(so, "private static void TickSmeltBatches(", "\n    }\n").Contains("if (!SmeltBatchesOn || now < Ov.BatchAt) return;"),
            "SD-W7 (3-6) smeltdefer.on (default off), the batches ticked every 2 s behind it");
        Program.Check(Between(sm, "internal static List<(string who, string output, int expected, int taken, long putUnix, int per, float sec)> LoadsAt(", "\n    }\n").Contains("foreach (var a in AIAgent.All)"),
            "SD-W8 the line now reads every member's put record at the station (who put what, when)");
    }

    // ---------------------------------------------------------------- SR
    public static void RunReady()
    {
        var a = new SmeltLoad { Key = F, Output = "CopperBar", Expected = 20, PutUnix = 1000, ReadyUnix = 1140 };
        var b = new SmeltLoad { Key = "station:Furnace@9,9", Output = "TinBar", Expected = 5, PutUnix = 1000, ReadyUnix = 1035 };
        Func<SmeltLoad, long> later = l => l.Key == F ? 1300 : 0;
        Program.Check(AISmeltRules.ReadyNow(new[] { a, b }, 1200, null, later).Count == 1 && AISmeltRules.ReadyNow(new[] { a, b }, 1200, null, later)[0] == b
            && AISmeltRules.ReadyNow(new[] { a, b }, 1300, null, later).Count == 2 && AISmeltRules.ReadyNow(new[] { a, b }, 1200, null).Count == 2,
            "SR1 (S2) a deferred batch's load is ready not before its wait's end (the later of the two); another load as before; no function → as before");
        var skipped = AISmeltRules.ReadyNow(new[] { a, b }, 1400, null, null, l => l.Key == F);
        Program.Check(skipped.Count == 1 && skipped[0] == b && !a.Alerted, "SR2 (S1) a load passed over is not in the list and not marked (looked at again in 2 s)");
        // 검수 중3: a take behind a step with no end (explore, follow, a farm with no count) is not 'ahead' — smelt_ready calls (G4's words)
        var tk = St("smelt", "CopperBar", 0, F, "take");
        Program.Check(SmeltOverlap.TakeAheadKnown(P(St("smelt", "CopperBar", 12, F, "put"), St("gather", "Wood", 5), tk), 0, F, "CopperBar", null)
            && !SmeltOverlap.TakeAheadKnown(P(St("smelt", "CopperBar", 12, F, "put"), St("explore", null), tk), 0, F, "CopperBar", null)
            && !SmeltOverlap.TakeAheadKnown(P(St("follow", "host"), tk), 0, F, "CopperBar", null)
            && SmeltOverlap.TakeAheadKnown(P(St("farm", null, 4, "farm", "water"), tk), 0, F, "CopperBar", null)
            && !SmeltOverlap.TakeAheadKnown(P(St("gather", "Wood", 5), tk), 0, F, "CopperBar", tk)
            && !SmeltOverlap.TakeAheadKnown(P(tk), 0, "station:Furnace@9,9", "CopperBar", null) && SmeltOverlap.TakeAheadKnown(P(St("smelt", null, 0, null, "take")), 0, F, "CopperBar", null),
            "SR5 (검수 중3) S1 passes over only a take that comes back by itself: put → gather → take yes; put → explore → take, follow → take no; a farm with a count yes; the deferred step not counted; another station no; a take naming neither yes");
        string so = Src("AIPlanner.SmeltOverlap.cs"), sm = Src("AISmelt.cs"), pl = Src("AIPlanner.cs");
        string rt = Between(so, "private static List<SmeltAlertEvent> SmeltReadyEvents(", "\n    }\n");
        string ownFn = Between(so, "private static bool IsSmeltLoadOwned(", "\n    }\n");
        Program.Check(!rt.Contains("if (!SmeltBatchesOn)")
            && rt.Contains("AISmelt.TakeReadyEvents(readyAt, backWait, IsSmeltLoadOwned,")
            && rt.Contains("if (SmeltDeferOn)") && rt.Contains("WaitAt(")
            && ownFn.Contains("AISmeltRules.IsOwnedLoad(")
            && Src(Path.Combine("Core", "AIReportWorld.cs")).Contains("지금 돌아가면 약 {SmeltOverlap.Sec(ev.BackWaitSec)}초 더 섬")
            && pl.Contains("try { ready = SmeltReadyEvents(server, player); }")
            && sm.Contains("AISmeltRules.ReadyNowOwned(") && sm.Contains("out markAlerted"),
            "SR3. smelt_ready routes through IsSmeltLoadOwned/AISmeltRules.IsOwnedLoad and ReadyNowOwned with batch Alerted sync regardless of defer/overlap switches");
    }

    // ---------------------------------------------------------------- SO
    static double T(string hms) { var p = hms.Split(':'); return int.Parse(p[0]) * 3600 + int.Parse(p[1]) * 60 + int.Parse(p[2]); }
    static float? Sec(PlanStep s, int i) => SmeltOverlap.StepSeconds(s);
    // one member's plan from its step now (started at t0), as the game projects it: its puts on the line and its first take
    static (List<SmeltPut> puts, SmeltTakeAt take) Project(string who, List<PlanStep> plan, int idx, double t0, double now)
    {
        var times = SmeltOverlap.StartTimes(plan, idx, t0, now, Sec);
        var puts = new List<SmeltPut>(); SmeltTakeAt take = null;
        for (int i = idx; i < plan.Count; i++)
        {
            if (!times[i].HasValue) break;
            var s = plan[i];
            if (s.Do == "smelt" && s.Mode == "put" && s.Count > 0) puts.Add(new SmeltPut { Who = who, At = times[i].Value, N = s.Count, StepIndex = i });
            if (s.Do == "smelt" && s.Mode == "take") { take = new SmeltTakeAt { Who = who, At = times[i].Value, Count = s.Count }; break; }
        }
        return (puts, take);
    }
    static Dictionary<string, SmeltWaitEst> Scene(string now, (string who, string at, int n)[] done, params (string who, List<PlanStep> plan, int idx, string t0)[] state)
    {
        double nw = T(now);
        var puts = new List<SmeltPut>(); var takes = new Dictionary<string, SmeltTakeAt>();
        foreach (var d in done) puts.Add(new SmeltPut { Who = d.who, At = T(d.at), N = d.n, Done = true });
        foreach (var m in state) { var pr = Project(m.who, m.plan, m.idx, T(m.t0), nw); puts.AddRange(pr.puts); takes[m.who] = pr.take; }
        var q = SmeltOverlap.Queue(puts, 7f);
        var res = new Dictionary<string, SmeltWaitEst>();
        foreach (var kv in takes) res[kv.Key] = SmeltOverlap.WaitModel(q, kv.Value, 7f);
        return res;
    }
    static bool Near(SmeltWaitEst e, float w) => e.Known && Math.Abs(e.W - w) <= 3f;
    static List<PlanStep> P(params PlanStep[] s) => new List<PlanStep>(s);

    public static void RunOverlap()
    {
        // SO1 the step times (2-2) and the start of each step (2-3 3)
        Program.Check(SmeltOverlap.StepSeconds(St("gather", "CopperOre", 12)) == 96f && SmeltOverlap.StepSeconds(St("gather", "Wood", 10)) == 20f && SmeltOverlap.StepSeconds(St("gather", "Mushroom", 10)) == 30f
            && SmeltOverlap.StepSeconds(St("gather", "CopperOre", 12), 0) == 0f && SmeltOverlap.StepSeconds(St("home", null)) == 12f && SmeltOverlap.StepSeconds(St("smelt", "CopperBar", 12, F, "put")) == 2f
            && SmeltOverlap.StepSeconds(St("smelt", "CopperBar", 12, F, "put"), -1, 31) == 2f + 31f / 4f && SmeltOverlap.StepSeconds(St("craft", "CopperHelm", 1)) == 3f && SmeltOverlap.StepSeconds(St("store", "CopperBar")) == 1f
            && SmeltOverlap.StepSeconds(St("maintain", null)) == 3f && SmeltOverlap.StepSeconds(St("explore", null)) == null && SmeltOverlap.StepSeconds(St("follow", "host")) == null
            && SmeltOverlap.StepSeconds(St("farm", null, 0, "farm", "water")) == null && SmeltOverlap.StepSeconds(St("goto", null, 0, "tile:1,1")) == null && SmeltOverlap.StepSeconds(St("smelt", "CopperBar", 0, F, "take")) == null,
            "SO1 step times: ore 8 s, wood 2 s, other 3 s per item (a total gather with nothing to add 0), home 12, put 2 (+ tiles ÷ 4 past 15), craft 3, short 1, maintain 3; explore · follow · farm · goto · a smelt take not known");
        var times = SmeltOverlap.StartTimes(P(St("gather", "Wood", 10), St("explore", null), St("smelt", "CopperBar", 5, F, "put"), St("smelt", "CopperBar", 0, F, "take")), 0, 100, 130, Sec);
        Program.Check(times[0] == 100 && times[1] == 130 && !times[2].HasValue && !times[3].HasValue,
            "SO1b the step now's end not before now (100 + 20 → 130); after a step whose time is not known the times are not known (EtaKnown false)");

        // SO2 the 2026-11-14 22:07~22:22 scene at each plan received, with what was known then (overlap-sim.mjs, design 2-4) — ±3 s
        var gemini20 = P(St("smelt", "CopperBar", 20, F, "put"), St("gather", "Wood", 20), St("craft", "WoodenChest", 1), St("craft", "Torch", 1), St("craft", "WoodPickaxe", 1), St("craft", "WoodSword", 1),
            St("equip", "WoodPickaxe"), St("equip", "WoodSword"), St("equip", "Torch"), St("smelt", "CopperBar", 0, F, "take"), St("store", "CopperBar"));
        var claude21 = P(St("gather", "CopperOre", 12), St("gather", "Wood", 10), St("smelt", "CopperBar", 12, F, "put"), St("smelt", "CopperBar", 0, F, "take"), St("craft", "CopperWorkbench", 1));
        var gpt22 = P(St("store", "Wood"), St("smelt", "CopperBar", 0, F, "put"), St("gather", "Wood", 13), St("home", null), St("smelt", "CopperBar", 11, F, "take"));   // put 11 → 0: P1 short (가정)
        var gpt24 = P(St("gather", "CopperOre", 3), St("smelt", "CopperBar", 3, F, "put"), St("gather", "Wood", 5), St("home", null), St("smelt", "CopperBar", 5, F, "take"));
        var gpt29 = P(St("gather", "Wood", 9), St("home", null), St("smelt", "CopperBar", 5, F, "take"));
        var grok31 = P(St("take", "Wood"), St("craft", "WoodenChest", 1), St("hold", "Torch"), St("gather", "Wood", 15), St("craft", "A", 1), St("craft", "B", 1), St("craft", "C", 1),
            St("equip", "A"), St("equip", "B"), St("equip", "C"), St("smelt", "CopperBar", 10, F, "put"), St("smelt", "CopperBar", 10, F, "take"));
        var none = new (string, string, int)[0];
        var s1 = Scene("22:10:32", none, ("gemini", gemini20, 0, "22:10:32"));
        var s2 = Scene("22:10:40", new[] { ("gemini", "22:10:34", 20) }, ("gemini", gemini20, 1, "22:10:34"), ("claude", claude21, 0, "22:10:40"), ("gpt", gpt22, 0, "22:10:40"));
        var s3 = Scene("22:11:01", new[] { ("gemini", "22:10:34", 20) }, ("gemini", gemini20, 1, "22:10:34"), ("claude", claude21, 0, "22:10:40"), ("gpt", gpt24, 0, "22:11:01"));
        var s4 = Scene("22:12:37", new[] { ("gemini", "22:10:34", 20), ("gpt", "22:11:58", 3) }, ("gemini", gemini20, 9, "22:11:24"), ("claude", claude21, 2, "22:12:26"), ("gpt", gpt29, 0, "22:12:37"));
        var s5 = Scene("22:13:05", new[] { ("gemini", "22:10:34", 20), ("gpt", "22:11:58", 3), ("claude", "22:12:42", 12) }, ("gemini", gemini20, 9, "22:11:24"), ("claude", claude21, 3, "22:12:42"), ("gpt", gpt29, 2, "22:13:01"), ("grok", grok31, 0, "22:13:05"));
        Program.Check(Near(s1["gemini"], 83), $"SO2 22:10:32 gemini's own plan: 83 s (line's end) — got {s1["gemini"].W}");
        Program.Check(Near(s2["gemini"], 169) && Near(s2["claude"], 100) && !s2["gpt"].Known && s2["gpt"].Why == "수 있는 take 11 > 내 넣기 0: 근거 없음",
            $"SO2 22:10:40 gemini 169 · claude 100 · gpt not known (count 11 > put 0) — got {s2["gemini"].W} · {s2["claude"].W} · {s2["gpt"].Why}");
        Program.Check(Near(s3["gemini"], 190) && Near(s3["claude"], 121) && !s3["gpt"].Known, $"SO2 22:11:01 gemini 190 · claude 121 · gpt not known (5 > 3) — got {s3["gemini"].W} · {s3["claude"].W}");
        Program.Check(Near(s4["gemini"], 195) && Near(s4["claude"], 122) && !s4["gpt"].Known, $"SO2 22:12:37 gemini 195 · claude 122 — got {s4["gemini"].W} · {s4["claude"].W}");
        Program.Check(Near(s5["gemini"], 265) && Near(s5["claude"], 187) && Near(s5["grok"], 115) && s5["grok"].Model == SmeltOverlap.OwnBatch && s5["gemini"].Model == SmeltOverlap.QueueEnd && !s5["gpt"].Known,
            $"SO2 22:13:05 gemini 265 · claude 187 (line's end) · grok 115 (my batch) — got {s5["gemini"].W} · {s5["claude"].W} · {s5["grok"].W}");

        // SO3 the models: a take with no count = the line's end; a count ≤ my put = my batch; a count > my put = not known (never called).
        // With the put order shared out (공용 C4) only WaitModel changes: gemini at 22:13:05 counted to its own 20 → about 90 s
        var q5 = SmeltOverlap.Queue(new List<SmeltPut> { new SmeltPut { Who = "gemini", At = T("22:10:34"), N = 20, Done = true }, new SmeltPut { Who = "gpt", At = T("22:11:58"), N = 3, Done = true }, new SmeltPut { Who = "claude", At = T("22:12:42"), N = 12, Done = true } }, 7f);
        var asOrder = SmeltOverlap.WaitModel(q5, new SmeltTakeAt { Who = "gemini", At = T("22:11:24"), Count = 20 }, 7f);
        Program.Check(asOrder.Model == SmeltOverlap.OwnBatch && Math.Abs(asOrder.W - 90f) <= 3f, $"SO3 the put-order model swapped in at one place: gemini 22:13:05 → {asOrder.W} s (about 90)");
        Program.Check(!SmeltOverlap.WaitModel(q5, null, 7f).Known && !SmeltOverlap.WaitModel(q5, new SmeltTakeAt { Who = "gemini", At = 0 }, 0f).Known, "SO3b no take, no seconds per piece → not known");
        // the station's content as seen is a lower bound of the line's end (a host's own put is seen only so)
        var fixedLine = SmeltOverlap.Queue(new List<SmeltPut> { new SmeltPut { Who = "", At = 1000, Done = true, FixedEnd = 1300 }, new SmeltPut { Who = "Claude", At = 1100, N = 10 } }, 7f);
        Program.Check(fixedLine[1].Start == 1300 && fixedLine[1].End == 1370 && SmeltOverlap.WaitModel(fixedLine, new SmeltTakeAt { Who = "Claude", At = 1110 }, 7f).W == 260f,
            "SO3c the content seen (300 s left) goes first: a put after it starts at its end");

        // SO4 what goes on the line: the P1 shortage off the count, the input slot's room; another material and a put whose time is not
        // known go to the words only (L3)
        Program.Check(SmeltOverlap.PutCount(11, 11, -1) == 0 && SmeltOverlap.PutCount(12, 2, -1) == 10 && SmeltOverlap.PutCount(12, 0, 5) == 5 && SmeltOverlap.PutCount(-3, 0, -1) == 0,
            "SO4 a put short by P1 counts 0 (gpt L22's put 11), less the shortage, no more than the input slot takes");
        var board = new SmeltPlanBoard();
        var rowG = new SmeltPlanRow { Member = "Gemini", Source = "llm:gemini#20", Index = 0, Total = 3, PublishedMs = 1000000 };
        rowG.Steps.Add(new SmeltPlanStep { StepIndex = 0, Mode = "put", Station = F, Output = "CopperBar", Count = 20, EtaSec = 0, EtaKnown = true });
        rowG.Steps.Add(new SmeltPlanStep { StepIndex = 2, Mode = "put", Station = F, Output = "CopperBar", Count = 5, EtaKnown = false });
        rowG.Steps.Add(new SmeltPlanStep { StepIndex = 1, Mode = "take", Station = F, Output = "CopperBar", Count = 0, EtaSec = 57, EtaKnown = true });
        var rowK = new SmeltPlanRow { Member = "Grok", Source = "llm:grok#31", Index = 4, Total = 9, PublishedMs = 1000000 };
        rowK.Steps.Add(new SmeltPlanStep { StepIndex = 6, Mode = "put", Station = F, Output = "TinBar", Count = 4, EtaSec = 30, EtaKnown = true });
        rowK.Steps.Add(new SmeltPlanStep { StepIndex = 7, Mode = "put", Station = "station:Furnace@9,9", Output = "CopperBar", Count = 8, EtaSec = 30, EtaKnown = true });
        Program.Check(board.Put(rowG) && board.Put(rowK) && board.Version == 2, "SO4b the board: each member's row; a new row moves the version");
        var bp = board.Puts(F, "CopperBar", out var unk, out var other);
        Program.Check(bp.Count == 1 && bp[0].Who == "Gemini" && bp[0].At == 1000 && bp[0].N == 20 && unk.Count == 1 && unk[0] == "Gemini의 계획 3단계 put 5개분(넣는 때 모름)" && other.Count == 1 && other[0] == "Grok의 계획 7단계 put TinBar 4개분",
            "SO4c the line takes the puts of that station and result with a known time; not known / another material → words only; another station → none");
        string o0 = board.OthersSig("Gemini");
        var rowK2 = new SmeltPlanRow { Member = "Grok", Source = "llm:grok#31", Index = 4, Total = 9, PublishedMs = 1010000 };
        foreach (var s in rowK.Steps) rowK2.Steps.Add(new SmeltPlanStep { StepIndex = s.StepIndex, Mode = s.Mode, Station = s.Station, Output = s.Output, Count = s.Count, EtaSec = s.EtaSec - 10, EtaKnown = true });
        bool moved = board.Put(rowK2); string o1 = board.OthersSig("Gemini");
        var rowK3 = new SmeltPlanRow { Member = "Grok", Source = "llm:grok#33", Index = 0, Total = 2, PublishedMs = 1020000 };
        bool moved3 = board.Put(rowK3); string o2 = board.OthersSig("Gemini");
        var ch = SmeltPlanBoard.Changed(o1, o2);
        Program.Check(!moved && o0 == o1 && moved3 && o2 != o1 && ch.Count == 1 && ch[0] == "Grok" && board.OthersSig("Grok") == "Gemini=1;",
            "SO4d the 10 s refresh (only the times moved) moves no version; another member's new plan does — and says whose");
        board.Remove("Grok");
        Program.Check(board.Row("Grok") == null && board.OthersSig("Gemini") != o2, "SO4e a member's row off the board (its Reset) is a change too");

        // the wiring (K-3: counted and logged only)
        string pl = Src("AIPlanner.cs"), so = Src("AIPlanner.SmeltOverlap.cs"), dc = Src("AIDecisions.cs");
        Program.Check(so.Contains("private static bool OverlapOn => AITestSwitches.SmeltOverlap;") && dc.Contains("File.Exists(Path.Combine(Dir, \"smeltoverlap.on\"))") && dc.Contains("File.Exists(Path.Combine(Dir, \"smeltoverlap.dry\"))")
            && Between(so, "private static void OverlapOwnPlan(", "\n    }\n").Contains("if (!OverlapOn) return;") && Between(so, "private static void TickOverlap(", "\n    }\n").Contains("if (!OverlapOn || now < Ov.OvAt) return;"),
            "SO-W1 (3-6, L7) the board, the count and the log only with craftscript + smeltoverlap.on (default off: no row, no Resolve, nothing)");
        int wait = pl.IndexOf("            SmeltWaitNote(server, player, S.Plan.Steps());"), own = pl.IndexOf("            OverlapOwnPlan(server, player, overlapAnswer);");
        Program.Check(wait > 0 && own > wait && pl.Contains("        TickOverlap(server, player, now);") && Between(pl, "public static void Reset(string why", "\n    }\n").Contains("SmeltBoard.Remove(AIAgent.Cur.Name);"),
            "SO-W2 (3-1 ① ②) my plan received: my row and the count beside SmeltWaitNote; the 2 s tick: my row and the count when another's row changed; Reset takes my row off");
        string pub = Between(so, "private static void PublishSmeltRow(", "\n    }\n");
        Program.Check(pub.Contains("SmeltOverlap.StartTimes(steps, from,") && pub.Contains("IsCode = S.Plan.ByCode.Contains(s)") && pub.Contains("SmeltOverlap.PutCount(s.Count, sp.shortBy, -1)") && pub.Contains("AISmelt.Resolve(server, player, s.Mode, id, null, out string key)")
            && Between(so, "private static Dictionary<int, (int shortBy, int per, string station)> PutShortByStep(", "\n    }\n").Contains("if (!fresh && Ov.OvShortSig == sig && Ov.OvShort != null) return Ov.OvShort;"),
            "SO-W3 (2-1) a row: the steps from the step now with their start, the code's steps too (사용자 결정), the P1 shortage off a put (walked at a new plan or step only), a step with no where resolved in that member's scope");
        Program.Check(Between(so, "private static SmeltWaitEst WaitAt(", "\n    }\n").Contains("if (OverlapOn) puts.AddRange(SmeltBoard.Puts(station, output, out _, out _).FindAll(p => p.Who != AIAgent.Cur.Name));"),
            "SO-W4 the wait if a deferred take went back now (안전망 A, S2, smelt_deferred) counts the other members' plan puts too when the board is on — not my own later puts (검수 하6)");
    }

    // ---------------------------------------------------------------- SOC
    static SmeltWaitEst W(float w) => new SmeltWaitEst { W = w, Model = SmeltOverlap.QueueEnd };
    static string SrcSo() => Src("AIPlanner.SmeltOverlap.cs");
    public static void RunCall()
    {
        // SO5 when to call (2-5): 90 s [결정], +60 s to call again, 1 + 1 per batch, 2 per member in 300 s
        var b = new SmeltBatch { Station = F, Output = "CopperBar", No = 1 };
        var calls = new List<double>();
        Program.Check(SmeltOverlap.Decide(W(89f), true, false, false, b, calls, 1000, false) == OverlapAct.Under && SmeltOverlap.Decide(W(90f), true, false, false, b, calls, 1000, false) == OverlapAct.Call
            && SmeltOverlap.Decide(new SmeltWaitEst { W = -1f, Model = SmeltOverlap.Unknown }, true, false, false, b, calls, 1000, false) == OverlapAct.Unknown,
            "SO5 89 s → not called; 90 s → called; not known (a count beyond my put, an unbounded step before the take) → never");
        SmeltOverlap.Noted(OverlapAct.Call, W(100f), true, b, calls, 1000);
        Program.Check(b.OwnCalls == 1 && b.ToldW == 100f && calls.Count == 1, "SO5b a call counts against the batch (at my plan) and the member, and tells the wait");
        Program.Check(SmeltOverlap.Decide(W(159f), false, false, false, b, calls, 1010, false) == OverlapAct.Same && SmeltOverlap.Decide(W(60f), false, false, false, b, calls, 1010, false) == OverlapAct.Under
            && SmeltOverlap.Decide(W(95f), false, false, false, b, calls, 1010, false) == OverlapAct.Same,
            "SO5c told 100: 159 (not +60) → not again; a smaller wait → not called");
        Program.Check(SmeltOverlap.Decide(W(169f), false, false, false, b, calls, 1010, false) == OverlapAct.Call && SmeltOverlap.Decide(W(169f), true, false, false, b, calls, 1010, false) == OverlapAct.Limit,
            "SO5d +60 at another member's plan → called (its own 1); at my plan again → the limit (an event)");
        SmeltOverlap.Noted(OverlapAct.Call, W(169f), false, b, calls, 1010);
        Program.Check(b.OthersCalls == 1 && SmeltOverlap.Decide(W(265f), false, false, false, b, calls, 1020, false) == OverlapAct.Limit,
            "SO5e the batch's 1 + 1 used: 265 later → the limit (an event: 'Grok 10개분이 더 들어올 계획 — 약 265초')");
        var b2 = new SmeltBatch { Station = "station:Furnace@9,9", Output = "TinBar", No = 1 };
        Program.Check(SmeltOverlap.Decide(W(120f), true, false, false, b2, calls, 1030, false) == OverlapAct.Limit && SmeltOverlap.Decide(W(120f), true, false, false, b2, calls, 1311, false) == OverlapAct.Call,
            "SO5f 2 calls in 300 s for the member → another batch waits (the limit); 301 s after the first → called");
        Program.Check(SmeltOverlap.Decide(W(120f), true, true, false, new SmeltBatch(), new List<double>(), 0, false) == OverlapAct.Limit
            && SmeltOverlap.Decide(W(120f), false, false, true, new SmeltBatch(), new List<double>(), 0, false) == OverlapAct.AtTake
            && SmeltOverlap.Decide(W(120f), true, false, false, new SmeltBatch(), new List<double>(), 0, true) == OverlapAct.Dry,
            "SO5g a plan set by an overlap answer is not called for at my plan (its new wait an event); the take running now → an event only (L2); dry → counted only");
        SmeltOverlap.Noted(OverlapAct.Limit, W(265f), false, b, calls, 1020);
        Program.Check(b.ToldW == 265f && b.OthersCalls == 1, "SO5h an event tells the wait too (no call counted)");
        var book = new SmeltBatchBook(); var kb = book.Touch(F, "CopperBar", 0); kb.OwnCalls = 1;
        Program.Check(ReferenceEquals(book.Touch(F, "CopperBar", 50), kb) && SmeltOverlap.Decide(W(200f), true, false, false, book.Touch(F, "CopperBar", 60), new List<double>(), 60, false) == OverlapAct.Limit,
            "SO5i (M4) the limit is the smelt batch's: a new plan naming the same station and result keeps it");

        // SO6 the waiting alerts counted again as they go (L1): replaced, or dropped when under; the report on the way keeps its own
        var al = new AlertEventQueue<string>(); al.Add("a"); al.Take(); al.Add("b"); al.ReplacePending(new[] { "c" });
        bool keep = al.Pending.Count == 1 && al.Pending[0] == "c" && al.InFlight.Count == 1 && al.InFlight[0] == "a"; al.ReplacePending(null);
        Program.Check(keep && !al.HasPending && al.InFlight.Count == 1 && al.InFlight[0] == "a", "SO6 ReplacePending: the next report's alerts replaced or dropped; InFlight stays");
        // SO6b (검수 중1) smelt_overlap is the lowest kind with periodic: another trigger always wins and the words ride on its report; a
        // trigger that goes only when nothing waits goes over a waiting smelt_overlap
        var ib = new PlanInbox(); ib.Put(new PlanTrigger("smelt_overlap")); ib.Put(new PlanTrigger("plan_step_failed"));
        var ib2 = new PlanInbox(); ib2.Put(new PlanTrigger("plan_done")); ib2.Put(new PlanTrigger("smelt_overlap"));
        string plI = Src("AIPlanner.cs") + "\n" + Src("AIPlanner.Delivery.cs");
        Program.Check(PlanInbox.Priority("smelt_overlap") == 1 && ib.Pending.Kind == "plan_step_failed" && ib2.Pending.Kind == "plan_done"
            && plI.Contains("private static bool PendingFree => _pendingTrigger == null || _pendingTrigger == SmeltOverlap.Trigger || ")
            && Src("AIPlanner.ReplanAfterAnswer.cs").Contains("        if (_req != null)\n        {\n            if (!PendingFree) return;") && Src("AIPlanner.ReplanAfterAnswer.cs").Contains("            _pendingTrigger = ReplanWait.Trigger;\n            return;\n        }\n        if (!PendingFree) return;")            && plI.Contains("if (PendingFree) { _pendingTrigger = S._ansOwed; _retryAt = now; }") && plI.Contains("else if (PendingFree) { _pendingTrigger = \"retry\"; _retryAt = now; S._pendingIsReask = true; queued = true; }")
            && !plI.Contains("_pendingTrigger == null) { _pendingTrigger = S._ansOwed"),
            "SO6b (검수 중1) a waiting smelt_overlap never holds another trigger: plan_step_failed / plan_done win over it; action_replan, retry and the owed call go over it — so a smelt_overlap not sent after its count drops nothing else");
        // SO6c overlap batch keys and events travel in one OverlapAlertQueue: lost puts them back, answered ends only in-flight
        var oq = new OverlapAlertQueue();
        oq.Add(new OverlapAlertEvent(1, 100, 1, "k1", "", 100, "", -1f, 100f, new OverlapFacts { Station = F, Output = "CopperBar", W = 100f }), 100);
        oq.Take(105); bool flying = !oq.HasPending && oq.PendingKeyCount == 0 && oq.HasInFlight && oq.ContainsInFlightKey("k1");
        oq.Lost(140); bool back = oq.ContainsPendingKey("k1") && !oq.HasInFlight && oq.QueuedAt == 140;
        oq.Take(150);
        oq.Add(new OverlapAlertEvent(2, 151, 1, "k2", "h", 151, "", -1f, 110f, new OverlapFacts { Station = F, Output = "CopperBar", W = 110f }), 151);
        oq.Answered();
        Program.Check(flying && back && !oq.HasInFlight && oq.InFlightKeyCount == 0 && oq.PendingKeyCount == 1 && oq.TryGetPendingHead("k2", out string kh) && kh == "h"
            && SrcSo().Contains("S.OverlapAlert.Take(UnixNowF);")
            && Between(plI, "private static void AlertsSettled(", "\n    }\n").Contains("S.OverlapAlert.Answered();") && Between(plI, "private static void AlertsSettled(", "\n    }\n").Contains("S.OverlapAlert.Lost(UnixNowF);"),
            "SO6c Take -> Lost puts keys and events back; Answered ends only the report answered (one queued meanwhile stays)");
        // SmeltOverlapState.Clear clears all world-scoped fields while preserving BatchAt and OvAt
        var st = new SmeltOverlapState { DeferEnd = "b1", BatchAt = 12.5f, OvAt = 34.5f, OvPubAt = 999, OvSig = "sig", OvOthers = "o1", OvOthersBefore = "o0", OvShortSig = "ss", OvShort = new Dictionary<int, (int, int, string)> { [0] = (1, 1, F) } };
        st.Batches.Touch(F, "CopperBar", 10); st.OvCalls.Add(100); st.PutCredits.Add(new SmeltPutCredit { Source = "s", Station = F, Output = "CopperBar", Results = 2 });
        st.Clear();
        Program.Check(new List<SmeltBatch>(st.Batches.Open).Count == 0 && st.DeferEnd == null && st.OvPubAt == 0 && st.OvSig == null && st.OvOthers == null && st.OvOthersBefore == null && st.OvShortSig == null && st.OvShort == null
            && st.OvCalls.Count == 0 && st.PutCredits.Count == 0 && st.BatchAt == 12.5f && st.OvAt == 34.5f,
            "SO6e SmeltOverlapState.Clear resets world-scoped fields and preserves BatchAt and OvAt");
        // SO6d (검수 하3) every step of an overlap answer done already → kept as keep (not set as given, not put again)
        Program.Check(plI.Contains("if (overlapAnswer && steps.Count == 0)") && plI.IndexOf("if (overlapAnswer && steps.Count == 0)") < plI.IndexOf("S.Plan.Set(src, steps); S.PlanTrigger = _reqTrigger;")
            && Between(plI, "if (overlapAnswer && steps.Count == 0)", "S.Plan.Set(src, steps);").Contains("AddEventRecord(EventRecord.CraftSmeltAllCredited(_reqReport, S.Plan.Source), force: true);") && Between(plI, "if (overlapAnswer && steps.Count == 0)", "S.Plan.Set(src, steps);").Contains("return;")
            && SmeltOverlap.CreditPuts(P(St("smelt", "CopperBar", 12, F, "put")), new List<SmeltPutCredit> { new SmeltPutCredit { Source = "s", Station = F, Output = "CopperBar", Results = 12 } }, "s", null, out _).Count == 0,
            "SO6d (검수 하3) G2 that leaves no step → the plan stays (keep), with an event");
        // SO7 that station's put running: not now, 30 s at most (L9)
        Program.Check(SmeltOverlap.HoldForPut(true, 100, 120) && !SmeltOverlap.HoldForPut(true, 100, 130) && !SmeltOverlap.HoldForPut(false, 100, 101), "SO7 a put there running: held, 30 s at most");

        // SO8 the words (3-3), claude at 22:10:40
        var line = SmeltOverlap.Queue(new List<SmeltPut> { new SmeltPut { Who = "Gemini", At = T("22:10:34"), N = 20, Done = true }, new SmeltPut { Who = "Claude", At = T("22:12:36"), N = 12, StepIndex = 2 } }, 7f);
        var facts = new OverlapFacts { Me = "Claude", TakeNo = 4, PlanCount = 5, TakeText = "smelt take CopperBar", Station = F, Output = "CopperBar", Model = SmeltOverlap.QueueEnd, W = 100f, Per = 7f, Now = T("22:10:40"), Line = line,
            Unknown = new List<string>(), Other = new List<string>(), Between = "", After = "craft CopperWorkbench 1(결과물을 씀)", OtherStations = "" };
        string text = SmeltOverlap.Text(facts);
        Program.Check(text == "계획 4/5단계 'smelt take CopperBar'(station:Furnace@-3,0)에서 약 100초 서서 기다리게 될 것 같음(코드 어림. 단계 시간을 어림하고, 아직 계획에 없는 넣기는 몰라서 실제보다 짧게 나오는 편). "
            + "같은 시설 줄(1개 7초): 지금 시설에 든 Gemini의 CopperBar 20개분(약 134초 남음) → 네 계획 3단계 put 12개분(약 116초 뒤 넣을 것으로 봄). "
            + "네 꺼내기는 수가 없어 네 몫이 다 나올 때까지 이어짐. 지금 규칙에서는 같은 곁에 선 멤버가 나오는 것을 나눠 가져 줄 끝까지 갈 수 있음. "
            + "넣기와 꺼내기 사이 단계: 없음. 꺼내기 뒤 단계: craft CopperWorkbench 1(결과물을 씀). 다른 시설: 아는 것 없음.", "SO8 the words (3-3 draft): " + text);
        facts.Head = SmeltOverlap.AgainHead("Grok", 169f, 265f); facts.Unknown.Add("Gemini의 계획 6단계 put 5개분(넣는 때 모름)"); facts.Other.Add("Grok의 계획 7단계 put TinBar 4개분");
        string again = SmeltOverlap.Text(facts);
        Program.Check(again.StartsWith("같은 시설에 Grok의 계획이 새로 들어와 예상 기다림이 약 169초 → 265초로 늘어남. 계획 4/5단계") && again.Contains(" 넣는 때를 모르는 넣기: Gemini의 계획 6단계 put 5개분(넣는 때 모름).")
            && again.Contains(" 같은 시설의 다른 재료 넣기(한 칸에 한 재료라 그 앞뒤로 줄이 밀림): Grok의 계획 7단계 put TinBar 4개분.") && !again.Contains("판단:"),
            "SO8b the call again's head, the puts whose time is not known and another material's in the words only; no judgement prose in the report field");
        Program.Check(SmeltOverlap.LimitEvent(F, "CopperBar", "같은 시설에 Grok 10개분이 더 들어올 계획", 265f) == "station:Furnace@-3,0 CopperBar: 같은 시설에 Grok 10개분이 더 들어올 계획 — 예상 기다림 약 265초(코드 어림; 다시 묻는 한도라 따로 묻지 않음)",
            "SO8c the limit's event");

        // SO9 G2 (4-1, M3 · N1): the puts this plan did already come off the overlap answer's steps
        const string Src0 = "llm:claude#21";
        var credits = new List<SmeltPutCredit> { new SmeltPutCredit { Source = Src0, Station = F, Output = "CopperBar", Results = 12 } };
        var a1 = SmeltOverlap.CreditPuts(P(St("smelt", "CopperBar", 12, F, "put"), St("gather", "Wood", 10), St("smelt", "CopperBar", 0, F, "take")), credits, Src0, null, out var s1);
        Program.Check(a1.Count == 2 && a1[0].Text == "gather Wood 10" && s1.Count == 1 && s1[0].Contains("이미 넣은 CopperBar 12개분이라 건너뜀"), "SO9 a put this plan did (before the report) again in the answer → passed over");
        var a2 = SmeltOverlap.CreditPuts(P(St("smelt", "CopperBar", 18, F, "put"), St("smelt", "CopperBar", 0, F, "take")), credits, Src0, null, out var s2);
        Program.Check(a2.Count == 2 && a2[0].Count == 6 && a2[0].Where == F && a2[0].Mode == "put" && s2[0].Contains("6개분으로 줄임"), "SO9b a put of 12 done + the answer's put of 18 → 6");
        var a3 = SmeltOverlap.CreditPuts(P(St("smelt", "CopperBar", 12, "station:Furnace@9,9", "put"), St("smelt", "CopperBar", 0, null, "take")), credits, Src0, null, out var s3);
        var a4 = SmeltOverlap.CreditPuts(P(St("smelt", "CopperBar", 12, null, "put"), St("smelt", "CopperBar", 0, null, "take")), credits, Src0, null, out _);
        var a5 = SmeltOverlap.CreditPuts(P(St("smelt", "CopperBar", 0, F, "take"), St("smelt", "CopperBar", 12, F, "put")), credits, Src0, null, out var s5);
        var a6 = SmeltOverlap.CreditPuts(P(St("smelt", "CopperBar", 12, F, "put")), credits, "llm:claude#30", null, out var s6);
        Program.Check(a3[0].Count == 12 && s3.Count == 0 && a4.Count == 1 && a5.Count == 2 && s5.Count == 0 && a6.Count == 1 && s6.Count == 0,
            "SO9c another station's put stays; a put with no where is taken as that station; a put after the first take stays; another plan's credit counts nothing");
        var a7 = SmeltOverlap.CreditPuts(P(St("smelt", "CopperBar", 12, F, "put"), St("smelt", "CopperBar", 0, F, "take")), credits, Src0, "CopperBar|" + F, out var s7);
        Program.Check(a7[0].Count == 12 && s7.Count == 0, "SO9d (N1) the answer's first step is the put running now (6 of 12 in): 12 stays — the step's own carry counts the 6");
        string sm = Src("AISmelt.cs"), so = Src("AIPlanner.SmeltOverlap.cs"), pl = Src("AIPlanner.cs");
        Program.Check(sm.Contains("sp.putDoneResults = put / Math.Max(1, r.PerOutput);") && Src("AIPlanner.StepResult.cs").Contains("OverlapPutDone(r.Source, r.Step);")
            && Between(so, "private static void OverlapPutDone(", "\n    }\n").Contains("if (!AISmelt.PutDoneAfterStep(source, goalText, out string station, out string output, out int results)) return;"),
            "SO9e (N1) a put step's credit is written once when its goal ends done — its sum (units ÷ PerOutput); a running put is not credited");

        // SO9f G1 (L4): a step between the put and the take that uses the result and is short now goes right after the take; covered by the bag → stays
        var g1 = P(St("smelt", "CopperBar", 12, F, "put"), St("craft", "CopperWorkbench", 1), St("gather", "Wood", 10), St("smelt", "CopperBar", 0, F, "take"), St("store", "Wood"));
        var m1 = SmeltOverlap.MoveShortUsers(g1, (i, o) => i == 1 && o == "CopperBar", Mats, out var gs1);
        var m2 = SmeltOverlap.MoveShortUsers(g1, (i, o) => false, Mats, out var gs2);
        var m4 = SmeltOverlap.MoveShortUsers(g1, (i, o) => i == 1 && o == "Wood", Mats, out var gs4);   // 검수 하7: Wood short, the bars in the bag
        Program.Check(m4[1] == g1[1] && gs4.Count == 0, "SO9f-b (검수 하7) a step short of another material (Wood) but not of the result stays");
        var m3 = SmeltOverlap.MoveShortUsers(P(St("smelt", "CopperBar", 12, F, "put"), St("craft", "WoodenChest", 1), St("smelt", "CopperBar", 0, F, "take")), (i, o) => true, Mats, out var gs3);
        Program.Check(m1.Count == 5 && ReferenceEquals(m1[1], g1[2]) && ReferenceEquals(m1[2], g1[3]) && ReferenceEquals(m1[3], g1[1]) && ReferenceEquals(m1[4], g1[4]) && gs1.Count == 1 && gs1[0].Contains("꺼내기 바로 뒤로 옮김")
            && m2[1] == g1[1] && gs2.Count == 0 && m3[1].Item == "WoodenChest" && gs3.Count == 0,
            "SO9f G1: craft CopperWorkbench short between put and take → right after the take; the bag covers it → stays; a step not using the result → stays");
        // SO9g G3 · G4 (after Set, words only) · G6 (no take: nothing)
        var notes = SmeltOverlap.AfterSetNotes(P(St("smelt", "CopperBar", 12, F, "put"), St("smelt", "CopperBar", 5, null, "put"), St("explore", null), St("farm", null, 0, "farm", "water"), St("smelt", "CopperBar", 0, F, "take")), 0);
        Program.Check(notes.Count == 3 && notes[0].StartsWith("계획 2단계 'smelt CopperBar 5 mode=put'가 1단계 넣기와 5단계 꺼내기 사이에 같은 시설 넣기로 또 있어") && notes[1].StartsWith("계획 5단계 꺼내기 앞에 끝이 정해지지 않은 단계 'explore'")
            && SmeltOverlap.AfterSetNotes(P(St("smelt", "CopperBar", 12, F, "put"), St("gather", "Wood", 10)), 0).Count == 0
            && SmeltOverlap.AfterSetNotes(P(St("smelt", "CopperBar", 12, F, "put"), St("farm", null, 4, "farm", "water"), St("smelt", "CopperBar", 0, F, "take")), 0).Count == 0,
            "SO9g G3 another put there between them, G4 explore / a farm step with no count → words; a farm step with a count, no take (G6) → nothing: " + string.Join(" | ", notes));

        // SO10 the wiring
        string recount = Between(so, "private static void OverlapRecount(", "\n    }\n"), ownPlan = Between(so, "private static void OverlapOwnPlan(", "\n    }\n");
        string check = Between(so, "private static List<PlanStep> OverlapCheckBeforeSet(", "\n    }\n");
        Program.Check(check.IndexOf("SmeltOverlap.MoveShortUsersEntries(steps,") > 0 && check.IndexOf("SmeltOverlap.CreditPutsEntries(moved,") > check.IndexOf("SmeltOverlap.MoveShortUsersEntries(steps,") && check.Contains("AIPlanMaterials.Walk(steps, PlanWorldNow(")
            && pl.IndexOf("if (overlapAnswer) OverlapNotesAfterSet();") > pl.IndexOf("S.Plan.Set(src, steps); S.PlanTrigger = _reqTrigger;"),
            "SO10e G1 (the P1 walk of the answer's steps) then G2 before Set; G3 · G4 after it");
        string ready = Between(so, "private static List<SmeltAlertEvent> SmeltReadyEvents(", "\n    }\n");
        Program.Check(!ready.Contains("if (!SmeltBatchesOn)")
            && ready.Contains("AISmelt.TakeReadyEvents(readyAt, backWait, IsSmeltLoadOwned,")
            && ready.Contains("l => S.Plan.Active && SmeltOverlap.TakeAheadKnown(S.Plan.KeepsSteps(), S.Plan.KeepsIndex, l.Key, l.Output, SmeltBatchesOn ? Ov.Batches.Get(l.Key, l.Output)?.TakeStep : null));"),
            "SR4. smelt_ready checks ownership and always suppresses active plans with deterministic take ahead (while still waking held plans and deferred/unbounded takes)");
        // the count's log (HEAD 결정 2026-11-15): a line when the wait moved more than 10 s; the first count and a count that calls always
        Program.Check(SmeltOverlap.SayCount(true, OverlapAct.Under, W(40f), -1f) && SmeltOverlap.SayCount(false, OverlapAct.Call, W(120f), 118f)
            && !SmeltOverlap.SayCount(false, OverlapAct.Same, W(110f), 100f) && SmeltOverlap.SayCount(false, OverlapAct.Same, W(110.5f), 100f) && !SmeltOverlap.SayCount(false, OverlapAct.Under, W(70f), 75f)
            && !SmeltOverlap.SayCount(false, OverlapAct.Unknown, new SmeltWaitEst { W = -1f, Model = SmeltOverlap.Unknown }, 100f) && SmeltOverlap.SayCount(false, OverlapAct.Under, W(50f), -1f)
            && recount.Contains("bool say = SmeltOverlap.SayCount(c.Batch == null || !c.Batch.Counted, act, c.Est, before);") && recount.Contains("if (say) AIPlayerSpikeMod.Log("),
            "SO10f the overlap log: first count, a call → a line; a move of 10 s or less → none; more than 10 s → a line");
        Program.Check(!recount.Contains("Report(") && !ownPlan.Contains("Report(") && recount.Contains("S.OverlapAlert.Add(OverlapEventFor(server, player, c, head, nowU,") && recount.Contains("_pendingTrigger = SmeltOverlap.Trigger;"),
            "SO10 (M5) inside Apply (Answer) no report is sent: the alerts go to OverlapAlert and the trigger waits (the tick sends it)");
        int ov = pl.IndexOf("bool overlapAnswer = OverlapOn && S.OverlapAlert.HasInFlight;"), g2 = pl.IndexOf("if (overlapAnswer) steps = OverlapCheckBeforeSet(server, player, steps);"), set = pl.IndexOf("S.Plan.Set(src, steps); S.PlanTrigger = _reqTrigger;");
        Program.Check(ov > 0 && g2 > ov && set > g2 && !pl.Substring(ov, g2 - ov).Contains("_reqTrigger"),
            "SO10b (M2 · M4) G2 on the answer's steps before Set; an overlap answer is one whose report carried the alerts (HasInFlight), not one of a trigger name");
        Program.Check(pl.Contains("else if (t == SmeltOverlap.Trigger && !OverlapSendNow(server, player, now)) { }")
            && Between(so, "private static bool OverlapSendNow(", "\n    }\n").Contains("S.OverlapAlert.ReplacePendingVisible(events);")
            && Between(so, "private static bool OverlapSendNow(", "\n    }\n").Contains("SmeltOverlap.HoldForPut(putThere,"),
            "SO10c (3-1 ③ ④, L1 · L9) the waiting smelt_overlap is counted again as it goes: replaced / dropped, held while that station's put runs");
        Program.Check(Src("AIReportGather.cs").Contains("F.OverlapAlertEvents = AIPlanner.TakeOverlapAlertEvents();") && Between(pl, "private static void AlertsSettled(", "\n    }\n").Contains("S.OverlapAlert.Answered();")
            && Between(pl, "private static void AlertsSettled(", "\n    }\n").Contains("S.OverlapAlert.Lost(UnixNowF);") && Between(pl, "public static void Reset(string why", "\n    }\n").Contains("S.OverlapAlert.Clear();"),
            "SO10d the report's smelt_overlap once, kept until an answer to it is taken (a lost report sends it again), cleared by Reset");
    }
}
