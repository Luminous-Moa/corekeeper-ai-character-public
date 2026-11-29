// MV · MVH: 이동탐험 커밋 4 (2026-11-13-이동탐험-설계 2-1 ~ 2-4, 4장) — the move area's own rules for the exploration step
// (Core/AIMoveRun.cs: MoveRunState, MoveStepRules) and their wiring.
//   MV   the rules one by one: the names M-…, keep what runs, answer an exit question, walk / dig / a known exit, folding and
//        what is said upward, self-recovery, the interrupts, M-포기한땅뿐 (the alternatives, none, off for a gather-like caller),
//        the way in of a room asked ahead (넘겨받은 결함 2), the exit picks' record (NoteExitPick: the wander watch works),
//        the registry (gather, craft, move)
//   MVH  the halt table (설계 2-3): what each halt of the running exploration leaves in the memory, once per halt, and the
//        halt's value read from AITravel.cs's own keys and words (MoveRunState.HaltOf)
//   wiring (source text): the area table's move entry and order, the checks 커밋 1's review asked for (review-1 M1: every
//        table loop but DropPicks starts with a.On(), gather before craft before move, the gather heartbeat, the Send key
//        line), the move wiring's scope, AITravel.cs's three places behind MoveScriptInCharge
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class MoveRunTests
{
    static readonly MoveRunParams P = MoveRunParams.Default;
    // 이동 문 고침 G15 (2026-11-16): the map verdict's plan filter in JudgeDigs names MoveStepRules on six lines, each behind planFilter
    // (false unless moveOthers — AIBrain.MoveRulesWalk — read the plans: off, the verdict as before; MDF3 checks them)
    // 이동 갇힘 파나감 (2026-11-16): seven — the trapped verdict and its digs offered, inside the same block
    // 이동기지벽 (2026-11-17): three — the band filter (BasePlanMap.InAnyBaseWall), the reach test and the trapped read (BasePlanMap.WayOut /
    // Trapped) name no move rule; the key, the look without the filter and its digs offered still do (all behind planFilter)
    static readonly string[] PlanFilterLines =
    {
        "var digs = look.Digs(hits, planFilter ? MoveStepRules.JudgeKeyOthers(digKey, basePlans, \"\", true) : digKey);",
        "var withoutDigs = look.Digs(hits, MoveStepRules.JudgeKeyTrapped(digKey)); int without = withoutDigs.Count;",   // 이동 갇힘 파나감 2: both filters let go
        "digs = MoveStepRules.JudgeDigsOffered(digs, withoutDigs, trapped);",
    };
    static bool PlanFilterLine(string l) => Array.Exists(PlanFilterLines, p => l.StartsWith(p, StringComparison.Ordinal));
    // 이동 갇힘 파나감 검수 1 하4: the code lines outside AIBrain.MoveScript.cs / Core/AIMoveRun.cs that name the trapped branch (the first
    // one twice: the verdict's dig and the watch's end). Each is inert while MoveRulesWalk is false (the check under "off = as before")
    static readonly string[] TrappedLines =
    {
        "AIBrain.Candidates.Explore.cs: AIBrain.MoveCommonTrappedMark(lDigExplore[lDigExplore.Count - 1]);",
        "AIBrain.Candidates.Explore.cs: var withoutDigs = look.Digs(hits, MoveStepRules.JudgeKeyTrapped(digKey)); int without = withoutDigs.Count;",
        "AIBrain.Candidates.Explore.cs: digs = MoveStepRules.JudgeDigsOffered(digs, withoutDigs, trapped);",
        "AIBrain.Candidates.Explore.cs: AIBrain.MoveCommonJudgeTrapped(trapped, judged: true);",
        "AIBrain.Candidates.Explore.cs: AIBrain.MoveCommonJudgeTrapped(false);",
        "AIBrain.cs: public bool Trapped;",
        "AIBrain.BaseWalls.cs: bool moveTrapped = move && sk != null && _mcTrapped.Open(MbWho, sk.Key, UnityEngine.Time.realtimeSinceStartup);",   // 이동기지벽: inert unless the move rules walk (move)
        "AIBrain.BaseWalls.cs: => sk != null && !sk.UserCommand && AIEdge.PlanActive && MoveRulesWalk && _mcTrapped.Open(MbWho, sk.Key, UnityEngine.Time.realtimeSinceStartup);",   // 이동기지벽 검수 1 하1: inert unless the move rules walk
    };

    static MoveRow Exit(int gx, int gy, int gateSteps, int path, int fx, int fy, string kind = "explore", bool known = false, bool entrance = false, bool cell = true, int[] to = null, string keyHead = "travel:area:1:")
    {
        string key = kind == "travel_turn" ? $"travel:turn:7:1#7#1:{gx},{gy}" : keyHead + gx + "," + gy;
        var r = new MoveRow { Kind = kind, Key = key, ExKey = MoveRunState.ExKeyOf(kind, key, gx, gy), Dist = gateSteps, X = gx, Y = gy, GateSteps = gateSteps, Path = path,
            ExitMark = known ? AIExploreJudge.ExitKnown : AIExploreJudge.ExitNew, Entrance = entrance, Visits = 0, ToRooms = to };
        if (cell && !known) { r.FX = fx; r.FY = fy; r.HasFrontier = true; }
        return r;
    }
    static MoveRow Dig(int x, int y, bool nw) => new MoveRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Dist = 6f, X = x, Y = y, DigMark = nw ? AIExploreJudge.DigNew : AIExploreJudge.DigOut, DigOut = !nw, Path = 9 };
    static MoveRow Ctl(string kind, string key = null) => new MoveRow { Kind = kind, Key = key ?? kind, ExKey = key ?? kind };
    static MoveRunFacts F(float now, float x, float y, string running = "", int seen = 100, int room = 0, MoveHalt halt = MoveHalt.None, string haltId = "", bool standing = false, int hp = 100, int hunger = 80, float enemy = -1f)
        => new MoveRunFacts { Now = now, X = x, Y = y, Hp = hp, MaxHp = 100, Hunger = hunger, EnemyDist = enemy, RunningKey = running, SeenCells = seen, Room = room, Halt = halt, HaltId = haltId, Standing = standing };
    static string K(List<MoveRow> rows, MovePick p) => p.Index < 0 ? "none" : rows[p.Index].Key;
    static List<MoveRow> L(params MoveRow[] r) => new List<MoveRow>(r);

    public static void Run()
    {
        Registry(); Names(); KeepAndAnswer(); DigAndKnown(); Fold(); SelfRecovery(); Interrupts(); GivenUpOnly(); AheadWayIn(); PickRecord(); EndNote();
        HaltTable(); HaltValues(); Wiring(); Review4();
    }

    static void Registry()
    {
        var rules = AIStepScripts.Rules;
        Program.Check(rules.Count == 3 && rules[0] == GatherStepRules.It && rules[1] == CraftStepRules.It && rules[2] == MoveStepRules.It && MoveStepRules.It.Area == "move"
            && AIStepScripts.For(GoalKind.Explore) == MoveStepRules.It && AIStepScripts.For(GoalKind.Gather) == GatherStepRules.It && AIStepScripts.For(GoalKind.Craft) == CraftStepRules.It,
            "MV registry: the move rules are the third area (gather, craft, move) and the exploration step is theirs");
        var owned = new List<GoalKind>(); foreach (GoalKind k in Enum.GetValues(typeof(GoalKind))) if (MoveStepRules.It.Owns(k)) owned.Add(k);
        Program.Check(owned.Count == 4 && owned.Contains(GoalKind.Explore) && owned.Contains(GoalKind.Goto) && owned.Contains(GoalKind.Home) && owned.Contains(GoalKind.Grave)
            && AIStepScripts.For(GoalKind.Goto) == MoveStepRules.It && AIStepScripts.For(GoalKind.Home) == MoveStepRules.It && AIStepScripts.For(GoalKind.Grave) == MoveStepRules.It && AIStepScripts.For(GoalKind.Follow) == null,
            "MV registry: 커밋 4 the exploration step, 커밋 5 goto · home · the grave — follow stays the decision model's (커밋 6): " + string.Join(",", owned));
        var st = MoveStepRules.It.NewState(11);
        var rows = new List<StepRow> { Exit(10, 0, 5, 20, 30, 0), Ctl("wait") };
        var p = MoveStepRules.It.Pick(rows, F(0f, 0f, 0f), st);
        Program.Check(st is MoveRunState && p is MoveRunPick && p.Index == 0 && p.Rule == "M-걸어서새곳" && MoveStepRules.It.BlockedWhy(st, p) == null
            && MoveStepRules.It.Progress(st, F(0f, 0f, 0f, seen: 10), F(1f, 0f, 0f, seen: 11)) && MoveStepRules.It.Progress(st, F(0f, 0f, 0f), F(1f, 12f, 0f)) && !MoveStepRules.It.Progress(st, F(0f, 0f, 0f), F(1f, 5f, 5f)),
            "MV registry: through the frame's interface — a state of the move rules, a pick, progress = a newly seen cell or 12 tiles moved");
    }

    static void Names()
    {
        var st = new MoveRunState(3);
        var rows = L(Exit(10, 0, 5, 20, 30, 0), Exit(0, 9, 4, 40, 0, 50), Ctl("wait"));
        var p = st.Decide(rows, F(0f, 0f, 0f), P);
        Program.Check(p.Index == 0 && p.Rule == "M-걸어서새곳" && p.Tier == "walk-new" && p.Why.StartsWith("탐험: 걸어서 갈 새 곳으로 — 출구 2개 가운데 점수가 가장 낮은 것", StringComparison.Ordinal) && st.HeadOn && st.HeadX == 30f && st.CommitKey == "exit:10,0" && st.CommitRunKey == rows[0].Key,
            $"MV 2-1: the walk to new ground with the lowest score, under the move area's name, sets the head: {p.Rule} '{p.Why}'");
        // the next look elsewhere: the other exit is nearer now, the head's way is kept
        var rows2 = L(Exit(10, 0, 9, 24, 30, 0, keyHead: "travel:restart:8:"), Exit(0, 9, 1, 30, 0, 50, keyHead: "travel:restart:8:"));
        var p2 = st.Decide(rows2, F(3f, 0f, 8f), P);
        Program.Check(p2.Index == 0 && p2.Rule == "M-갈래유지" && p2.Why.Contains("정한 갈래 끝(30,0"), $"MV 2-1: with a head held the exit on its way is kept (M-갈래유지), not the nearer one: {p2.Rule} '{p2.Why}'");
        Program.Check(st.ByRule.Keys.All(k => k.StartsWith("M-", StringComparison.Ordinal)) && !p.Why.Contains("R6") && !p2.Why.Contains("캘 대상"), "MV 2-0: every rule of an exploration pick is named M-…, no gather word in the reason: " + string.Join(", ", st.ByRule.Keys));
    }

    static void KeepAndAnswer()
    {
        var st = new MoveRunState(4);
        var x = Exit(10, 0, 5, 20, 30, 0);
        st.Decide(L(x), F(0f, 0f, 0f), P);
        var cont = Ctl("continue", x.Key);
        var p1 = st.Decide(L(cont, Ctl("stop_action")), F(1f, 1f, 0f, running: x.Key), P);
        var p2 = st.Decide(L(cont, Ctl("stop_action")), F(3f, 3f, 0f, running: x.Key), P);
        Program.Check(p1.Index == 0 && p1.Rule == "M-최소유지" && p2.Index == 0 && p2.Rule == "M-탐험계속", $"MV 2-4 2: the exploration the script started goes on (the first 2 s: the minimum hold): {p1.Rule}, {p2.Rule}");
        // the run asks for an exit (travel_turn rows): answered at once, not "continue"
        var t1 = Exit(20, 0, 8, 30, 33, 0, kind: "travel_turn"); var t2 = Exit(20, 6, 9, 12, 20, 30, kind: "travel_turn");
        var p3 = st.Decide(L(cont, t1, t2), F(4f, 4f, 0f, running: x.Key), P);
        Program.Check(p3.Index == 1 && p3.Rule == "M-갈래유지" && st.CommitRunKey == x.Key && st.CommitKey == "exit:20,0", $"MV 2-3 0: an exit question of the run is answered now, with the head's way; the run stays the committed one: {p3.Rule} {K(L(cont, t1, t2), p3)}");
        var p3b = st.Decide(L(cont, t1, t2), F(6f, 6f, 0f, running: x.Key), P);
        int picks = st.ByRule.TryGetValue("M-갈래유지", out int nk) ? nk : 0;
        Program.Check(p3b.Index == 0 && p3b.Rule == "M-탐험계속" && p3b.Why.Contains("고른 출구로 가는 중") && picks == 1,
            $"MV 2-4 2: while the body crosses to the exit it answered with, the room's exits are not picked among again (no question waits): {p3b.Rule} '{p3b.Why}'");
        st.Leave("exit:20,0", 60f, "시험", 7f);
        var p3c = st.Decide(L(cont, t1, t2), F(8f, 6f, 0f, running: x.Key), P);
        Program.Check(p3c.Index == 2 && st.CommitKey == "exit:20,6", "MV 2-4 2: … but when the exit it took is left out, the question is open again and another exit is picked: " + K(L(cont, t1, t2), p3c));
        // 2-3 0-1: the asked exits are all left out and the run only stands — it is stopped (no standing for an answer that does not come)
        var st2 = new MoveRunState(4);
        st2.Decide(L(x), F(0f, 0f, 0f), P);
        st2.Leave("exit:20,0", 100f, "시험", 1f); st2.Leave("exit:20,6", 100f, "시험", 1f);
        var rows = L(t1, t2, Ctl("stop_action", "control:stop:7"), Ctl("wait"));
        var p4 = st2.Decide(rows, F(5f, 4f, 0f, running: x.Key, standing: true), P);
        // 실기 1 D3 (B1 #396, 검수 4 K2): the stop itself says nothing upward — the next look, on the start rows where the body
        // stands, says it if there is still nothing (MoveLive1Tests.D3b)
        Program.Check(p4.Index == 2 && p4.Rule == "M-탐색멈춤" && !p4.Nothing && !p4.Replan && st2.CommitKey == "", $"MV 2-3 0-1: every asked exit left out, the run standing — the run is stopped, nothing said upward at the stop: {p4.Rule} replan {p4.Replan}");
        var p5 = st2.Decide(L(t1, t2, Ctl("stop_action", "control:stop:7"), Ctl("wait"), Dig(3, 3, true)), F(6f, 4f, 0f, running: x.Key, standing: true), P);
        Program.Check(p5.Rule == "M-파서새곳", "MV 2-3 0-1: … with a dig to new ground offered, the dig first: " + p5.Rule);
    }

    static void DigAndKnown()
    {
        var st = new MoveRunState(5);
        var known = Exit(-4, 0, 3, 0, 0, 0, known: true); var known2 = Exit(0, -6, 4, 0, 0, 0, known: true);
        var p = st.Decide(L(known, Dig(3, 3, true), Dig(8, 8, false)), F(0f, 0f, 0f), P);
        Program.Check(p.Rule == "M-파서새곳" && p.Tier == "dig-new" && p.Why.Contains("걸어서 갈 새 곳도 없어"), $"MV 2-2 1: no new ground on foot — dig to new ground: {p.Rule} '{p.Why}'");
        var st2 = new MoveRunState(5);
        var p2 = st2.Decide(L(known, Dig(8, 8, false)), F(0f, 0f, 0f), P);
        Program.Check(p2.Rule == "M-파서나감" && p2.Tier == "dig-out", "MV 2-2 4: no new ground at all — dig out to known ground: " + p2.Rule);
        var st3 = new MoveRunState(5);
        var walk = Exit(10, 0, 5, 20, 30, 0);
        var p3 = st3.Decide(L(walk, Dig(3, 3, true)), F(0f, 0f, 0f), P);
        st3.PreferDig = true;
        var p4 = st3.Decide(L(Exit(10, 0, 5, 20, 30, 0, keyHead: "travel:restart:9:"), Dig(3, 3, true)), F(1f, 0f, 0f), P);
        Program.Check(p3.Rule == "M-걸어서새곳" && p4.Rule == "M-파서새곳" && p4.Why.Contains("걸어서는 맴돌아"), $"MV 2-2 2·3: walking first; digging first once the self-recovery says so (PreferDig): {p3.Rule} → {p4.Rule}");
        // 2-4 5: known exits, KnownExitTries times, then folding
        var st4 = new MoveRunState(5); var rules = new List<string>();
        var rows = L(known, known2, Ctl("wait"));
        MoveRunPick last = null;
        for (int i = 0; i < 4; i++) { last = st4.Decide(rows, F(i, 0f, 0f), P); rules.Add(last.Rule); }
        Program.Check(rules[0] == "M-가본출구" && rules[1] == "M-가본출구" && rules[2] == "M-가본출구" && rules[3] == "M-기다리며걸음" && st4.KnownExitPicks == 3 && last.Nothing,
            "MV 2-4 5·6: a known exit three times (M-가본출구), then folding — a known exit is still walked while the answer is awaited: " + string.Join(", ", rules));
    }

    static void Fold()
    {
        var st = new MoveRunState(6);
        var known = Exit(-4, 0, 3, 0, 0, 0, known: true);
        var rows = L(known, Ctl("wait"));
        MoveRunPick p = null; for (int i = 0; i < 4; i++) p = st.Decide(rows, F(i, i * 5f, 0f), P);   // the body moves between the looks (in place the wander watch would leave the exit out)
        Program.Check(p.Replan && p.ReplanReason.StartsWith("탐험: 본 땅 둘레에 걸어서 갈 새 곳 없음, 지도 판정(본 땅까지 벽 4개·걸음 포함 30칸 안)으로 파서 갈 새 곳 없음, 가 본 출구 1개를 3번 다녀옴", StringComparison.Ordinal) && p.ReplanReason.Contains("못 본 곳 파기 0번 해 봄") && p.ReplanReason.Contains("스스로 바꿔 본 횟수 0") && p.ReplanReason.Contains("'M-기다리며걸음'(으)로 움직임")
            && MoveStepRules.It.BlockedWhy(st, p) == p.ReplanReason,
            "MV 2-4-1: folding is said upward as facts (what is walkable, diggable, the known exits and how often): " + p.ReplanReason);
        var p2 = st.Decide(rows, F(10f, 0f, 0f), P);
        Program.Check(!p2.Replan && p2.Nothing && st.Replans == 1, "MV 2-0: at most once per ReplanGapSeconds (120 s)");
        var p3 = st.Decide(rows, F(125f, 0f, 0f, running: ""), P);
        Program.Check(p3.Replan && st.Replans == 2, "MV 2-0: … and again after the gap");
        // in danger with no way back: stands (no walk of a known exit)
        var st2 = new MoveRunState(6);
        for (int i = 0; i < 3; i++) st2.Decide(rows, F(i, i * 5f, 0f), P);
        var p4 = st2.Decide(rows, F(3f, 15f, 0f, hp: 20, enemy: 5f), P);
        Program.Check(p4.Rule == "M-기다림" && p4.Why.Contains("물러날 선택지가 없음") && p4.Replan && p4.ReplanReason.Contains("위급"), $"MV 2-4-1: in danger without a retreat the body does not walk on — it waits and says so upward: {p4.Rule} '{p4.Why}'");
        // a choice left out only for a short while is waited for, not said upward
        var st3 = new MoveRunState(6);
        var x = Exit(10, 0, 5, 20, 30, 0);
        st3.Decide(L(x, Ctl("wait")), F(0f, 0f, 0f), P);
        st3.NoteEnd(x.Key, 1, "길 없음", 1f, P);
        var p5 = st3.Decide(L(x, Ctl("wait")), F(2f, 0f, 0f), P);
        Program.Check(p5.Rule == "M-기다림" && !p5.Nothing && !p5.Replan && p5.Why.Contains("잠시 뺀 것 1개가 풀리기를 기다림"), $"MV 2-4-1: an exit left out for 45 s after a failure is waited for, not said upward: {p5.Rule} '{p5.Why}'");
    }

    static void SelfRecovery()
    {
        var st = new MoveRunState(7);
        var x = Exit(10, 0, 5, 20, 30, 0); var y = Exit(0, 9, 4, 40, 0, 50);
        st.Decide(L(x), F(0f, 0f, 0f), P);
        var cont = Ctl("continue", x.Key);
        st.Decide(L(cont), F(10f, 1f, 0f, running: x.Key), P);
        st.Decide(L(cont), F(20f, 1f, 0f, running: x.Key), P);
        // 검수 4 K2: the rows are what the game builds while the run goes — continue and stop, no start row (AITravel.Compose)
        var live = L(cont, Ctl("stop_action", "control:stop:7"));
        var p = st.Decide(live, F(31f, 1f, 0f, running: x.Key), P);
        var pn = st.Decide(L(x, y), F(32f, 1f, 0f), P);
        Program.Check(p.Index == 1 && p.Rule == "M-탐색멈춤" && !p.Nothing && !p.Replan && st.Replans == 0 && pn.Index == 1 && pn.Rule == "M-걸어서새곳",
            $"MV 2-0 self-recovery (검수 4 K2): the step lets the running exploration's exit go — the run is stopped (not kept on, nothing said upward), and the next look takes another exit from where the body stands: {p.Rule} → {pn.Rule} {K(L(x, y), pn)}");
        Program.Check(st.StallSteps == 1 && st.Excluded("exit:10,0", 90f) && !st.Excluded("exit:10,0", 92f) && p.Why.Contains("자체 복구 1단계: 'exit:10,0'을(를) 31초 진척 없어 60초 뺌"),
            $"MV 2-0 self-recovery: 30 s without a new cell or 12 tiles — the exit is left out 60 s and the next one taken: {K(L(cont, x, y), p)} '{p.Why}'");
        // a newly seen cell is progress: no step
        var st2 = new MoveRunState(7);
        st2.Decide(L(x), F(0f, 0f, 0f, seen: 100), P);
        st2.Decide(L(cont), F(20f, 1f, 0f, running: x.Key, seen: 120), P);
        var q = st2.Decide(L(cont, y), F(45f, 1f, 0f, running: x.Key, seen: 120), P);
        Program.Check(st2.StallSteps == 0 && q.Rule == "M-탐험계속", "MV 2-0: newly seen cells are progress (the clock starts again): " + q.Rule);
        // the third step: digging is looked at first; GlobalStallSeconds without a new cell: the limit
        var st3 = new MoveRunState(7); bool sawDigFirst = false, sawLimit = false, falseNone = false; string run = "", said = "";
        for (int t = 0; t <= 200; t += 5)
        {
            // another exit at every look: walking never runs out. The rows as the game builds them (검수 4 K2): while a travel
            // goes — continue, stop, the digs, no start row; while a dig goes the start rows are there too
            var exit = Exit(10 + t, 0, 5, 20, 30 + t, 0, keyHead: "travel:r" + t + ":");
            var rows = run.StartsWith("travel:", StringComparison.Ordinal) ? L(Ctl("continue", run), Ctl("stop_action", "control:stop:7"), Dig(3, 3, true))
                : run != "" ? L(Ctl("continue", run), Ctl("stop_action", "control:stop:7"), exit, Dig(3, 3, true)) : L(exit, Dig(3, 3, true));
            var d = st3.Decide(rows, F(t, 1f, 0f, running: run), P);
            if (d.Index >= 0 && rows[d.Index].Kind == "stop_action") run = ""; else if (d.Index >= 0 && rows[d.Index].Kind != "continue") run = rows[d.Index].Key;
            if (d.Replan && d.ReplanReason.Contains("걸어서 갈 새 곳 없음") && run.StartsWith("travel:", StringComparison.Ordinal)) falseNone = true;
            if (st3.PreferDig && d.Rule == "M-파서새곳" && d.Why.Contains("걸어서는 맴돌아")) sawDigFirst = true;
            if (d.Replan && said == "") said = d.ReplanReason;
        }
        Program.Check(!falseNone && st3.ByRule.ContainsKey("M-탐색멈춤") && !st3.ByRule.ContainsKey("M-하던일유지") && sawDigFirst && st3.StallSteps > P.MaxSelfSteps && st3.Replans >= 1 && said.StartsWith("탐험: 새로 본 칸 없이 ", StringComparison.Ordinal) && said.Contains("스스로 바꿔 본 횟수 4(한도 3)"),
            $"MV 2-0: exits that bring nothing — a step every 30 s, digging first from the third, and past the limit of three it is said upward as facts: steps {st3.StallSteps}, replans {st3.Replans}, '{said}', rules {string.Join(", ", st3.ByRule.Select(kv => kv.Key + " " + kv.Value))}");
        // 150 s without a new cell is the limit too, whatever was tried
        var st4 = new MoveRunState(7); MoveRunPick lim = null;
        for (int t = 0; t <= 150 && !sawLimit; t += 10) { lim = st4.Decide(L(Ctl("wait")), F(t, 1f, 0f), P); if (lim.Why.Contains("새로 본 칸 없이 150초: 자체 복구 한도로 봄")) sawLimit = true; }
        Program.Check(sawLimit && st4.StallSteps == P.MaxSelfSteps + 1, "MV 2-0: 150 s without a newly seen cell counts as the self-recovery limit: steps " + st4.StallSteps);
    }

    static void Interrupts()
    {
        var st = new MoveRunState(8);
        var x = Exit(10, 0, 5, 20, 30, 0);
        var rows = L(x, Ctl("retreat", "retreat:1"), new MoveRow { Kind = "eat", Key = "eat:1", ExKey = "eat:1", Heal = false }, Ctl("wait"));
        var p = st.Decide(rows, F(0f, 0f, 0f, hp: 20, enemy: 5f), P);
        Program.Check(p.Index == 1 && p.Rule == "R1-위급물러남" && st.CommitCat == StepScriptState.CatRetreat, "MV 2-0: the frame's interrupts come first — low health and an enemy near: retreat (" + p.Rule + ")");
        var st2 = new MoveRunState(8);
        var p2 = st2.Decide(rows, F(0f, 0f, 0f, hunger: 20), P);
        Program.Check(p2.Index == 2 && p2.Rule == "R4-배고파먹음", "MV 2-0: hungry — eat (" + p2.Rule + ")");
        // in the danger state an exit beside an enemy is left out
        var st3 = new MoveRunState(8);
        var near = Exit(10, 0, 5, 20, 30, 0); near.EnemyDist = 3f; var far = Exit(0, 9, 4, 40, 0, 50); far.EnemyDist = 20f;
        var p3 = st3.Decide(L(near, far), F(0f, 0f, 0f, hp: 20, enemy: 15f), P);
        Program.Check(p3.Index == 1 && st3.Excluded("exit:10,0", 59f) && p3.Why.Length > 0, "MV: in the danger state an exit within 8 tiles of an enemy is left out 60 s, the other is taken");
    }

    // the state of M-포기한땅뿐's scenes: in room 1 an exit toward (30,0) was taken and failed (that ground is given up until
    // t=121), then the body is in room 2 (the room stood in before: 1)
    static MoveRunState AfterGiveUp()
    {
        var st = new MoveRunState(21);
        var x = Exit(10, 0, 5, 20, 30, 0);
        st.Decide(L(x), F(0f, 0f, 0f, room: 1), P);
        st.NoteEnd(x.Key, 1, "길 없음", 1f, P);
        return st;
    }
    sealed class Probe : MoveScriptState   // a gather-like caller: ExploreStep without the move area's flags
    {
        public Probe(uint seed) : base(seed) { }
        public MovePick Step(List<MoveRow> rows, MoveFacts f, bool givenUpOnly)
            => ExploreStep(rows, f, P, new ExploreAsk { Words = "시험", Usable = r => !Excluded(r.ExKey, f.Now), GivenUpOnly = givenUpOnly,
                Take = (i, rule, why, cat, tier) => { NoteExitPick(rows[i].ExKey, f.Now, f.X, f.Y, cat == CatExplore, P); CommitKey = rows[i].ExKey; CommitCat = cat; CommitRunKey = rows[i].Key; return new MovePick { Index = i, Rule = rule, Why = why, Tier = tier }; } }, new MovePick(), out _);
        public void GiveUp(float now) => DropHead("시험: 포기", now, true, P);
    }

    static void GivenUpOnly()
    {
        var back = Exit(3, 3, 2, 25, 31, 1, to: new[] { 1 }, keyHead: "travel:area:2:");   // leads back into room 1, to the ground given up
        // (1) with a dig to new ground: the dig, not the exit
        var st = AfterGiveUp();
        var rows = L(back, Dig(5, 5, true), Ctl("wait"));
        var p = st.Decide(rows, F(2f, 2f, 2f, room: 2), P);
        Program.Check(st.PrevRoom == 1 && st.Room == 2 && p.Rule == "M-파서새곳" && p.Why.Contains("M-포기한땅뿐: 출구 'exit:3,3'") && !st.Excluded("exit:3,3", 2f),
            $"MV M-포기한땅뿐: an exit that leads back into the room stood in before, to ground given up, is not walked — the dig to new ground is taken: {p.Rule} '{p.Why}'");
        // (2) with a known exit elsewhere: that one
        st = AfterGiveUp();
        var other = Exit(-5, 0, 3, 0, 0, 0, known: true, to: new[] { 3 }, keyHead: "travel:area:2:");
        var backKnown = Exit(0, -5, 3, 0, 0, 0, known: true, to: new[] { 1 }, keyHead: "travel:area:2:");
        rows = L(back, backKnown, other, Ctl("wait"));
        var p2 = st.Decide(rows, F(2f, 2f, 2f, room: 2), P);
        Program.Check(p2.Index == 2 && p2.Rule == "M-가본출구" && p2.Similar == 1 && p2.Why.Contains("M-포기한땅뿐"), $"MV M-포기한땅뿐: … then a known exit — never the known exit back into that room while another is there: {K(rows, p2)} {p2.Rule}");
        // (3) no alternative: left out until that ground's give-up ends, said upward, the body stands
        st = AfterGiveUp();
        rows = L(back, Ctl("wait"));
        var p3 = st.Decide(rows, F(2f, 2f, 2f, room: 2), P);
        Program.Check(p3.Rule == "M-기다림" && p3.Nothing && st.BackOnly && st.Excluded("exit:3,3", 120.5f) && !st.Excluded("exit:3,3", 121.5f) && p3.Replan && p3.ReplanReason.Contains("M-포기한땅뿐") && p3.Why.Contains("서 있음"),
            $"MV M-포기한땅뿐, no alternative: the exit is left out until the ground's give-up ends (t=121, one release time), the body stands and it is said upward: {p3.Rule} '{p3.ReplanReason}'");
        var p3b = st.Decide(rows, F(122f, 2f, 2f, room: 2), P);
        Program.Check(p3b.Index == 0 && p3b.Rule == "M-걸어서새곳", "MV M-포기한땅뿐: once the give-up ended the exit is walked again: " + p3b.Rule);
        // (4) only a known exit back into that room is left: walked KnownExitTries times (M-가본출구 has its limit), then the body stands
        st = AfterGiveUp();
        rows = L(back, backKnown, Ctl("wait")); var seq = new List<string>();
        for (int i = 0; i < 4; i++) seq.Add(st.Decide(rows, F(2f + i, 2f, 2f, room: 2), P).Rule);
        Program.Check(seq[0] == "M-가본출구" && seq[2] == "M-가본출구" && seq[3] == "M-기다림", "MV M-포기한땅뿐: a known exit back into that room is all that is left — three times within M-가본출구, then the body stands (no walking it while waiting): " + string.Join(", ", seq));
        // (5) the same new ground through an exit into another room: walked (with the given-up score)
        st = AfterGiveUp();
        var on = Exit(3, 3, 2, 25, 31, 1, to: new[] { 3 }, keyHead: "travel:area:2:");
        var p5 = st.Decide(L(on, Dig(5, 5, true)), F(2f, 2f, 2f, room: 2), P);
        Program.Check(p5.Index == 0 && p5.Rule == "M-걸어서새곳" && p5.Why.Contains("포기한 갈래 근처") && !st.HeadOn, "MV M-포기한땅뿐: an exit to the given-up ground that does not lead back into the room before is walked as before (no head set): " + p5.Rule);
        // (6) not on a corridor (room 0): the room stood in before does not change
        st = AfterGiveUp();
        st.Decide(L(Ctl("wait")), F(2f, 2f, 2f, room: 0), P);
        st.Decide(L(Ctl("wait")), F(3f, 2f, 2f, room: 2), P);
        st.Decide(L(Ctl("wait")), F(4f, 2f, 2f, room: 0), P);
        Program.Check(st.PrevRoom == 1 && st.Room == 2, $"MV PrevRoom: a corridor (room 0) changes nothing; kept in the state over runs: room {st.Room}, before {st.PrevRoom}");
        // (7) a corridor way (no rooms on the row): it is the exit picked before the last one
        var s7 = new MoveRunState(22);
        var x1 = Exit(10, 0, 5, 20, 30, 0);
        s7.Decide(L(x1), F(0f, 0f, 0f), P); s7.NoteEnd(x1.Key, 1, "길 없음", 1f, P);
        s7.Decide(L(Exit(0, 4, 2, 30, 60, 60, keyHead: "travel:explore:a:")), F(2f, 0f, 0f), P);
        s7.Decide(L(Exit(4, 4, 2, 30, 60, 61, keyHead: "travel:explore:b:")), F(3f, 0f, 3f), P);
        var a2 = Exit(0, 4, 2, 30, 31, 1, keyHead: "travel:explore:c:");
        var p7 = s7.Decide(L(a2, Dig(5, 5, true)), F(4f, 3f, 3f), P);
        var s7b = new MoveRunState(22);
        s7b.Decide(L(x1), F(0f, 0f, 0f), P); s7b.NoteEnd(x1.Key, 1, "길 없음", 1f, P);
        var p7b = s7b.Decide(L(Exit(7, 7, 2, 30, 31, 1, keyHead: "travel:explore:c:"), Dig(5, 5, true)), F(4f, 3f, 3f), P);
        Program.Check(p7.Rule == "M-파서새곳" && p7.Why.Contains("M-포기한땅뿐") && p7b.Rule == "M-걸어서새곳", $"MV M-포기한땅뿐, no rooms on the row: caught when it is the exit picked before the last (A → B → A), else walked: {p7.Rule}, {p7b.Rule}");
        // (8) off for a gather-like caller (설계 8-3 ③: the gather script gets it in 커밋 8): the same rows, the exit is walked, the gather names
        var pr = new Probe(21);
        pr.Step(L(Exit(10, 0, 5, 20, 30, 0)), F(0f, 0f, 0f), false); pr.GiveUp(1f); pr.NoteRoom(1); pr.NoteRoom(2);
        var g = pr.Step(L(back, Dig(5, 5, true)), F(2f, 2f, 2f), false);
        var pr2 = new Probe(21);
        pr2.Step(L(Exit(10, 0, 5, 20, 30, 0)), F(0f, 0f, 0f), true); pr2.GiveUp(1f); pr2.NoteRoom(1); pr2.NoteRoom(2);
        var g2 = pr2.Step(L(back, Dig(5, 5, true)), F(2f, 2f, 2f), true);
        Program.Check(g.Index == 0 && g.Rule == "R6c-걸어서새곳" && !g.Why.Contains("M-포기한땅뿐") && !pr.BackOnly && g2.Index == 1 && g2.Rule == "R6d-파서새곳",
            $"MV M-포기한땅뿐 is the move area's only: without ExploreAsk.GivenUpOnly the same look walks the exit, under the gather names ({g.Rule}); with it the dig ({g2.Rule})");
    }

    // 넘겨받은 결함 2 (fix13 L8, 2878.2~2881.5): the run in the corridor between rooms 441 and 445 was asked ahead for 445's
    // exits; 445's exit (-38,51) is the mouth of that very corridor — walked, it turns the run round — and its verdict (the
    // walk from its gate without 445) reached new ground 149 steps back through 441. The wiring marks it the way in.
    static void AheadWayIn()
    {
        var st = new MoveRunState(31);
        var start = Exit(-45, 50, 2, 67, -30, 80, keyHead: "travel:area:441:");
        st.Decide(L(start), F(0f, -47f, 50f, room: 441), P);
        var cont = Ctl("continue", start.Key);
        var wayIn = Exit(-38, 51, 2, 149, -106, -6, kind: "travel_turn", entrance: true, to: new[] { 441 });
        var onward = Exit(-30, 55, 12, 40, -20, 70, kind: "travel_turn", to: new[] { 450 });
        var rows = L(cont, wayIn, onward);
        var p = st.Decide(rows, F(1f, -40f, 51f, running: start.Key, room: 0), P);
        Program.Check(p.Index == 2 && st.HeadX == -20f, $"MV 넘겨받은 결함 2: of a room asked ahead the exit the corridor comes in through is the way in — not picked as new ground, no head set back behind the body: {K(rows, p)} head ({st.HeadX},{st.HeadY})");
        var st2 = new MoveRunState(31);
        st2.Decide(L(start), F(0f, -47f, 50f, room: 441), P);
        var asNew = Exit(-38, 51, 2, 20, -106, -6, kind: "travel_turn", to: new[] { 441 });
        var p2 = st2.Decide(L(cont, asNew, onward), F(1f, -40f, 51f, running: start.Key, room: 0), P);
        Program.Check(p2.Index == 1, "MV 넘겨받은 결함 2 (the look as the gather wiring gives it: no way-in mark): that exit is taken when its way reads shorter — the alternation's first half");
        // the way in is the last known exit only
        var st3 = new MoveRunState(31);
        st3.Decide(L(start), F(0f, -47f, 50f, room: 441), P);
        var p3 = st3.Decide(L(cont, wayIn), F(1f, -40f, 51f, running: start.Key, room: 0), P);
        Program.Check(p3.Index == 1 && p3.Rule == "M-가본출구", "MV: with nothing else the way in is walked as a known exit (M-가본출구, 3 times at most): " + p3.Rule);
    }

    // 검수 2 고치면 좋음 3: the move area's Take records its exit picks (NoteExitPick) — the two wander watches work
    static void PickRecord()
    {
        var st = new MoveRunState(41);
        var rows = L(Exit(5, 5, 3, 20, 30, 30, keyHead: "travel:restart:1:"), Ctl("wait"));
        var rules = new List<string>(); MoveRunPick p = null;
        for (int i = 0; i < 4; i++) { p = st.Decide(rows, F(i, 0f, 0f), P); rules.Add(p.Rule); }
        Program.Check(rules[0] == "M-걸어서새곳" && rules[2] == "M-갈래유지" && p.Index == 1 && p.Why.Contains("같은 출구 'exit:5,5'을(를) 3번 잇달아 골랐는데") && st.Excluded("exit:5,5", 62f) && st.StallSteps == 1,
            $"MV wander watch 1: one exit picked three times in place is left out 60 s (the picks are recorded by the move area's Take): {string.Join(", ", rules)} '{p.Why}'");
        var st2 = new MoveRunState(41); string note = "";
        for (int i = 0; i < 8 && note == ""; i++)
        {
            var a = Exit(5, 5, 3, 20 + (i % 2) * 10, 30, 30, keyHead: "travel:r" + i + ":", cell: false); var b = Exit(-5, 5, 3, 25, -30, 30, keyHead: "travel:r" + i + ":", cell: false);
            var d = st2.Decide(L(a, b, Dig(2, 2, true)), F(i * 2f, 0f, 0f), P);
            if (d.Why.Contains("번갈아 골랐는데")) note = d.Rule + " '" + d.Why + "'";
        }
        Program.Check(note.StartsWith("M-파서새곳", StringComparison.Ordinal) && st2.PreferDig && st2.Excluded("exit:5,5", 100f) && st2.Excluded("exit:-5,5", 100f),
            "MV wander watch 2: two exits picked in turn inside 12 tiles — both left out 120 s and digging first: " + note);
    }

    static void EndNote()
    {
        var st = new MoveRunState(51);
        var x = Exit(10, 0, 5, 20, 30, 0);
        st.Decide(L(x), F(0f, 0f, 0f), P);
        st.NoteEnd("something:else", 1, "실패", 1f, P);
        bool untouched = st.CommitKey == "exit:10,0" && st.HeadOn;
        st.NoteEnd(x.Key, 1, "선택한 출발 통로가 지금 열려 있지 않음", 2f, P);
        Program.Check(untouched && st.CommitKey == "" && !st.HeadOn && st.GaveUpNear(30f, 0f, 100f, P) && !st.GaveUpNear(30f, 0f, 123f, P) && st.Excluded("exit:10,0", 46f) && !st.Excluded("exit:10,0", 48f),
            "MV 2-3 (출발 실패): a failed exploration — its exit is left out 45 s and its new ground given up 120 s; another skill's end changes nothing");
        var st2 = new MoveRunState(51);
        st2.Decide(L(x), F(0f, 0f, 0f), P);
        st2.NoteEnd(x.Key, 2, "다른 행동으로 바꿈", 2f, P);
        Program.Check(st2.CommitKey == "" && st2.HeadOn && !st2.Excluded("exit:10,0", 3f), "MV: a cancelled exploration leaves nothing out and keeps the head");
        st2.Leave("exit:10,0", 5f, "고른 뒤 다시 보니 못 함", 3f);
        Program.Check(st2.Excluded("exit:10,0", 7f) && !st2.Excluded("exit:10,0", 9f), "MV 2-3 (고른 뒤 다시 보니 못 함): the pick is left out 5 s");
    }

    // ---- MVH: 설계 2-3's table. A run the script started (the exit (10,0), head (30,0)) halts at t=5 at (4,0); the build then
    // offers the restarts: the way back (the way in) and a wait.
    static (MoveRunState st, MoveRunPick pick, List<MoveRow> rows) Halted(MoveHalt h, bool head = true, MoveRunState st = null, float now = 5f, string id = null, string running = null)
    {
        var x = Exit(10, 0, 5, 20, 30, 0, cell: head);
        if (st == null) { st = new MoveRunState(61); st.Decide(L(x), F(0f, 0f, 0f, room: 1), P); }
        var rows = L(Exit(1, 0, 1, 0, 0, 0, known: true, entrance: true, keyHead: "travel:restart:7:"), Ctl("wait"));
        var p = st.Decide(rows, F(now, 4f, 0f, running: running ?? st.CommitRunKey, halt: h, haltId: id ?? "7:" + h + ":4,0", standing: true), P);
        return (st, p, rows);
    }
    static bool Out(MoveRunState st, float from, float seconds) => st.Excluded("exit:10,0", from + seconds - 1f) && !st.Excluded("exit:10,0", from + seconds + 1f);
    static bool GaveUp(MoveRunState st, float from) => st.GaveUpNear(30f, 0f, from + 119f, P) && !st.GaveUpNear(30f, 0f, from + 121f, P);

    static void HaltTable()
    {
        foreach (var h in new[] { MoveHalt.Gone, MoveHalt.Blocked, MoveHalt.ArrivedNothing, MoveHalt.Relost })   // 막힘 말 나누기: Relost is handled as Blocked was
        {
            var (st, p, rows) = Halted(h);
            Program.Check(p.Halt == h.ToString() && Out(st, 5f, 45f) && st.HeadOn == false && !st.GaveUpNear(30f, 0f, 6f, P) && p.Why.Contains($"[멈춤({MoveRunState.HaltWords(h)}): 출구 'exit:10,0'을(를) 45초 뺌]") && p.Rule == "M-가본출구" && p.Index == 0,
                $"MVH 1·3·6 {h}: the exit is left out 45 s (nothing given up) and the next way is picked at once: {p.Rule} '{p.Why}'");
        }
        {
            var (st, p, rows) = Halted(MoveHalt.NavFail);
            bool first = Out(st, 5f, 45f) && GaveUp(st, 5f) && !st.PreferDig;
            // the same exit again, failing again: digging first
            var x2 = Exit(10, 0, 5, 20, 60, 0, keyHead: "travel:restart:8:");
            st.Decide(L(x2), F(60f, 0f, 0f, room: 1), P);
            var again = st.Decide(L(Exit(1, 0, 1, 0, 0, 0, known: true, entrance: true, keyHead: "travel:restart:9:"), Dig(3, 3, true)), F(65f, 4f, 0f, running: x2.Key, halt: MoveHalt.NavFail, haltId: "8:nav", standing: true), P);
            Program.Check(first && st.PreferDig && again.Rule == "M-파서새곳" && again.Why.Contains("같은 출구에서 2번째라 파기를 먼저 봄"),
                $"MVH 2 NavFail: the exit 45 s, its new ground given up 120 s; the same exit failing twice — digging is looked at first: {again.Rule} '{again.Why}'");
        }
        foreach (var h in new[] { MoveHalt.DarkEdge, MoveHalt.SideNone, MoveHalt.DarkWay })
        {
            var (st, p, rows) = Halted(h);
            var (st2, p2, _) = Halted(h, head: false);
            Program.Check(p.Halt == h.ToString() && GaveUp(st, 5f) && !st.Excluded("exit:10,0", 6f) && p.Why.Contains("갈래 끝(30,0)을 120초 포기") && Out(st2, 5f, 120f),
                $"MVH 4·5·8 {h}: that side's new ground is given up 120 s (with no head held: the exit is left out 120 s): '{p.Why}'");
        }
        foreach (var h in new[] { MoveHalt.SideMany, MoveHalt.Fork })
        {
            var (st, p, rows) = Halted(h);
            Program.Check(p.Halt == h.ToString() && st.ExcludedCount(6f) == 0 && !st.GaveUpNear(30f, 0f, 6f, P) && p.Why.Contains("갈래 가운데 다시 고름") && st.Halts == 1,
                $"MVH 5·9 {h}: nothing is remembered — the ways on are picked among: '{p.Why}'");
        }
        foreach (var h in new[] { MoveHalt.Loop, MoveHalt.DeadEnd })
        {
            var (st, p, rows) = Halted(h);
            Program.Check(p.Halt == h.ToString() && Out(st, 5f, 120f) && p.Index == 0 && p.Rule == "M-가본출구" && p.Why.Contains("120초 빼고 온 쪽으로 되돌아 나감"),
                $"MVH 10·11 {h}: the exit is left out 120 s and the body goes back the way it came (the way in, as a known exit): {p.Rule} '{p.Why}'");
        }
        {
            // 11: with a dig to new ground at the dead end, the dig comes first (2-2: no walk to new ground)
            var st = new MoveRunState(61); var x = Exit(10, 0, 5, 20, 30, 0);
            st.Decide(L(x), F(0f, 0f, 0f), P);
            var rows = L(Exit(1, 0, 1, 0, 0, 0, known: true, entrance: true, keyHead: "travel:restart:7:"), Dig(6, 1, true));
            var p = st.Decide(rows, F(5f, 4f, 0f, running: x.Key, halt: MoveHalt.DeadEnd, haltId: "7:end:4,0", standing: true), P);
            Program.Check(p.Rule == "M-파서새곳", "MVH 11: at a dead end a dig to new ground is taken before walking back: " + p.Rule);
        }
        {
            var (st, p, rows) = Halted(MoveHalt.Lost);
            bool first = st.ExcludedCount(6f) == 0 && st.HeadOn == false && !st.GaveUpNear(30f, 0f, 6f, P) && p.Why.Contains("선 자리에서 다시 살펴 고름");
            // the pick was the way back; halted 'lost' again within 30 s: like a failed walk
            var p2 = st.Decide(L(Ctl("wait")), F(12f, 4f, 0f, running: rows[0].Key, halt: MoveHalt.Lost, haltId: "8:lost:3,0", standing: true), P);
            Program.Check(first && st.Excluded("exit:1,0", 56f) && !st.Excluded("exit:1,0", 58f) && p2.Why.Contains("또 자리를 확인 못 함"),
                $"MVH 7 Lost: the first time nothing is left out (looked at again from the cell stood on); again within 30 s: 45 s like a failed walk: '{p2.Why}'");
        }
        {
            // once per halt: the same halt seen at the next look leaves nothing more; a halt of a run that is not the script's leaves nothing
            var (st, p, rows) = Halted(MoveHalt.DeadEnd);
            int n = st.ExcludedCount(6f);
            var p2 = st.Decide(L(Ctl("wait")), F(6f, 4f, 0f, running: "travel:area:1:10,0", halt: MoveHalt.DeadEnd, haltId: "7:DeadEnd:4,0", standing: true), P);
            var other = new MoveRunState(61);
            var po = other.Decide(L(Ctl("wait")), F(5f, 4f, 0f, running: "travel:area:9:1,1", halt: MoveHalt.DeadEnd, haltId: "3:end:4,0", standing: true), P);
            Program.Check(st.Halts == 1 && p2.Halt == "" && st.ExcludedCount(7f) == n && other.Halts == 0 && po.Halt == "" && other.ExcludedCount(6f) == 0 && st.ByHalt["DeadEnd"] == 1,
                "MVH: a halt leaves its memory once (HaltId), and only for the exploration the script started");
        }
    }

    // the halt's value from the travel skill's own halt keys and words (AITravel.cs is read as text: every Halt(...) call maps)
    static void HaltValues()
    {
        string t = NoProgressTests.Src("AITravel.cs");
        var calls = Regex.Matches(t, @"return Halt\(server, [^;]*?, ""(\w+):"" \+ [^,]*?, (""[^;]*?|AITravelRules\.RelostReason)\);");   // 막힘 말 나누기: the crossing's re-find says AITravelRules.RelostReason
        var got = new List<string>();
        foreach (Match m in calls)
        {
            string key = m.Groups[1].Value + ":1,2", reason = m.Groups[2].Value == "AITravelRules.RelostReason" ? AITravelRules.RelostReason : m.Groups[2].Value;
            got.Add(m.Groups[1].Value + "→" + MoveRunState.HaltOf(key, reason, true) + "/" + MoveRunState.HaltOf(key, reason, false));
        }
        string all = string.Join(" ", got);
        Program.Check(calls.Count == 11 && !all.Contains("None"), $"MVH values: each of the 11 places TravelSkill halts at gives a halt value (read from its key and words, nothing written for it): {all}");
        Program.Check(MoveRunState.HaltOf("gone:(3,4)", "고른 출구가 지금 이 공간의 출구로 보이지 않음(막힘 또는 모양이 바뀜). 다른 출구는 실행 쪽(이동 규칙·채집 스크립트, 그 밖의 목표면 판단기)이 다시 고름.", false) == MoveHalt.Gone
            && MoveRunState.HaltOf("gone:(3,4)", "고른 출구가 지금 공간 분석에서 이 공간의 출구로 보이지 않음(모양이 바뀜, 벽·막힘을 확인한 것은 아님). 다른 출구는 실행 쪽(이동 규칙·채집 스크립트, 그 밖의 목표면 판단기)이 다시 고름.", false) == MoveHalt.Gone
            && MoveRunState.HaltOf("gone:(3,4)", AITravelRules.RelostReason, true) == MoveHalt.Relost
            && MoveRunState.HaltOf("gone:(3,4)", "고른 출구가 건너는 중에 막히거나 다르게 보임. 다른 출구는 실행 쪽(이동 규칙·채집 스크립트, 그 밖의 목표면 판단기)이 다시 고름.", true) == MoveHalt.Blocked
            && MoveRunState.HaltOf("gone:(3,4)", "고른 출구에 도착했지만 이어지는 통로·공간이 보이지 않음. 다른 출구는 실행 쪽(이동 규칙·채집 스크립트, 그 밖의 목표면 판단기)이 다시 고름.", true) == MoveHalt.ArrivedNothing
            && MoveRunState.HaltOf("nav:(3,4):no path", "탐색 이동 실패: no path. 다음 수단은 실행 쪽(이동 규칙·채집 스크립트, 그 밖의 목표면 판단기)이 다시 고름.", true) == MoveHalt.NavFail
            && MoveRunState.HaltOf("dark:(3,4)", "", true) == MoveHalt.DarkEdge && MoveRunState.HaltOf("dark:(3,4)", "", false) == MoveHalt.DarkWay
            && MoveRunState.HaltOf("seen:(3,4)", "고른 못 본 쪽이 다 보였고 그쪽으로 이어지는 통로가 없음. 공간의", true) == MoveHalt.SideNone
            && MoveRunState.HaltOf("seen:(3,4)", "고른 못 본 쪽이 다 보였고 그쪽으로 이어지는 통로가 여럿임. 공간의", true) == MoveHalt.SideMany
            && MoveRunState.HaltOf("lost:(3,4)", "", false) == MoveHalt.Lost && MoveRunState.HaltOf("fork:(3,4)", "", false) == MoveHalt.Fork
            && MoveRunState.HaltOf("cycle:(3,4)", "", false) == MoveHalt.Loop && MoveRunState.HaltOf("end:(3,4)", "", false) == MoveHalt.DeadEnd
            && MoveRunState.HaltOf("something", "", false) == MoveHalt.None && MoveRunState.HaltOf(null, null, false) == MoveHalt.None,
            "MVH values: the eleven places by their key and words (gone ×3, nav, dark ×2 by crossing / following, seen ×2, lost, fork, cycle, end); an unknown key is no halt value");
        Program.Check(t.Contains("internal MoveHalt HaltWhy => Halted ? MoveRunState.HaltOf(_haltObservationKey, _haltObservationReason, _mode == Mode.Cross) : MoveHalt.None;")
            && t.Contains("internal string HaltId => Halted ? Run + \":\" + _haltObservationKey : \"\";"), "MVH wiring: the halt value and its id are read-only properties of the run");
    }

    // ---- 검수 4 (review-4.md): K1 an explosive way out, K2 a run the script did not start, the step back into the room just left
    // while following (넘겨받은 결함 2의 원인 나), G2 the halt words, G3 the shared exit measurements
    static void Review4()
    {
        var known = Exit(-4, 0, 3, 0, 0, 0, known: true);
        MoveRunRow Out(bool explosive) => new MoveRunRow { Kind = "dig", Key = "dig:9,9", ExKey = "dig:9,9", DigOut = true, Explosive = explosive, Dist = 6f };
        var st = new MoveRunState(71) { PreferDig = true };
        var rows = L(known, Out(true), Ctl("wait"));
        var p = st.Decide(rows, F(0f, 0f, 0f), P);
        var st1 = new MoveRunState(71) { PreferDig = true };
        var p1 = st1.Decide(L(known, Out(false), Ctl("wait")), F(0f, 0f, 0f), P);
        var st2 = new MoveRunState(71) { PreferDig = true };
        var p2 = st2.Decide(L(Out(true), Ctl("wait")), F(0f, 0f, 0f), P);
        Program.Check(p1.Rule == "M-파서나감" && p.Index == 0 && p.Rule == "M-가본출구" && p.Why.Contains("폭발성 벽을 부수는 길이라 뺀 선택지 1개") && p2.Rule == "M-기다림" && p2.Index == 1,
            $"MV K1: a way out whose planned way breaks an explosive wall is never picked — the same dig without the mark is M-파서나감; with it the known exit ({p.Rule}), and alone the body waits ({p2.Rule})");
        string ms = NoProgressTests.Src("AIBrain.MoveScript.cs"), gs = NoProgressTests.Src("AIBrain.GatherScript.cs"), t = NoProgressTests.Src("AITravel.cs");
        Program.Check(ms.Contains("if (c.kind == \"dig\" && c.exploreDig == 0 && (c.desc ?? \"\").Contains(AIWallRisk.Note)) r.Explosive = true;") && ms.Contains("var r = new MoveRunRow")
            && gs.Contains("(c.desc ?? \"\").Contains(AIWallRisk.Note)"),
            "MV K1 wiring: the move wiring marks a dig that is not the map verdict's by the build's hazard fact (AIWallRisk.Note), as the gather wiring does");
        // K2: a travel the script did not start runs (the goal changed while it ran): no start rows — it goes on, nothing is said upward, and it is the script's own from then on
        var s = new MoveRunState(72); string run = "travel:area:5:1,1";
        var live = L(Ctl("continue", run), Ctl("stop_action", "control:stop:3"));
        var a = s.Decide(live, F(0f, 0f, 0f, running: run), P);
        var b = s.Decide(live, F(3f, 1f, 0f, running: run), P);
        s.Decide(live, F(12f, 1f, 0f, running: run), P); s.Decide(live, F(22f, 1f, 0f, running: run), P);
        var c = s.Decide(live, F(31f, 1f, 0f, running: run), P);
        Program.Check(a.Index == 0 && a.Rule == "M-하던일유지" && !a.Nothing && !a.Replan && b.Rule == "M-탐험계속" && c.Index == 1 && c.Rule == "M-탐색멈춤" && !c.Nothing && s.StallSteps == 1 && s.Replans == 0,
            $"MV K2: a running travel the script did not start is kept on without saying 'no new ground' upward, counts as its own from then on, and after 30 s without progress the self-recovery stops it: {a.Rule} → {b.Rule} → {c.Rule}, replans {s.Replans}");
        // 검수 4b: taken over under the exit's own key — after the stop the same gate's start row is left out, another exit is taken
        var sameGate = Exit(1, 1, 2, 10, 20, 20, keyHead: "travel:area:5:"); var otherGate = Exit(8, 1, 6, 30, 40, 20, keyHead: "travel:area:5:");
        var after = s.Decide(L(sameGate, otherGate), F(32f, 1f, 0f), P);
        Program.Check(s.Excluded("exit:1,1", 90f) && !s.Excluded("exit:1,1", 92f) && after.Index == 1 && c.Why.Contains("'exit:1,1'을(를) 31초 진척 없어 60초 뺌")
            && MoveRunState.RunExitKey("travel:area:12:-45,50") == "exit:-45,50" && MoveRunState.RunExitKey("travel:restart:7:3,4") == "exit:3,4" && MoveRunState.RunExitKey("travel:explore:-69,50:-69,51") == "exit:-69,51"
            && MoveRunState.RunExitKey("travel:odd") == null && MoveRunState.RunExitKey("dig:3,4") == null && MoveRunState.RunExitKey("") == null,
            $"MV K2 (검수 4b): a run taken over is held under its exit's own key (the gate cell at the end of the run's key) — stopped by the self-recovery, that gate is left out 60 s and the next look takes another exit: {K(L(sameGate, otherGate), after)}");
        var sOdd = new MoveRunState(72);
        sOdd.Decide(L(Ctl("continue", "travel:odd"), Ctl("stop_action")), F(0f, 0f, 0f, running: "travel:odd"), P);
        Program.Check(sOdd.CommitKey == "run:travel:odd" && sOdd.CommitRunKey == "travel:odd", "MV K2 (검수 4b): a run key with no cell at its end is taken over under 'run:…' as before");
        var s2 = new MoveRunState(72) { PreferDig = true };
        var e = s2.Decide(live, F(0f, 0f, 0f, running: run), P);
        Program.Check(e.Index == 0 && !e.Nothing && !e.Replan && e.Why.Contains("탐색이 도는 동안에는"), $"MV K2: with digging first and no dig offered, a running travel still means nothing is said upward: {e.Rule} '{e.Why}'");
        // the step back into the room just left while following a corridor
        Program.Check(AITravelRules.FollowReentry(true, 441, 441, 0.5f, 1) && AITravelRules.FollowReentry(true, 441, 441, 1.9f, 2)
            && !AITravelRules.FollowReentry(false, 441, 441, 0.5f, 1) && !AITravelRules.FollowReentry(true, 445, 441, 0.5f, 1) && !AITravelRules.FollowReentry(true, 441, 441, 2.1f, 1)
            && !AITravelRules.FollowReentry(true, 441, 441, 0.5f, 3) && !AITravelRules.FollowReentry(true, 441, 441, -1f, 1) && !AITravelRules.FollowReentry(true, 0, 0, 0.5f, 1),
            "MV 원인 나: following a corridor, a step back on a cell of the room just left (within 2 s of leaving, at most 2 cells from the last cell walked in it) is not a new visit; another room, later, deeper, not following or no leave time: a visit");
        int iRe = t.IndexOf("&& AITravelRules.FollowReentry(true, id, _visitArea, _followLeftAt < 0f ? -1f : now - _followLeftAt, AIAreaRules.Dist(here, _visitCell)))", StringComparison.Ordinal);
        Program.Check(iRe > 0 && iRe < t.IndexOf("if (entering && id != _visitArea)", StringComparison.Ordinal) && iRe > t.IndexOf("bool entering = area != null && id != 0 && (id != _visitArea || _mode == Mode.Follow && _leftArea), bounce = false;", StringComparison.Ordinal)
            && t.Contains("if (entering && id == _visitArea && _mode == Mode.Follow && AIBrain.MoveRulesWalk")   // 이동 공용화: MoveRulesWalk (MoveScriptInCharge without movecommon.on; core-tests MVC)
            && t.Contains("if (!(_mode == Mode.Follow && _leftArea && AIBrain.MoveRulesWalk)) _followLeftAt = -1f; else if (_followLeftAt < 0f) _followLeftAt = now;")
            && t.Contains("bounce = AITravelRules.BounceBack(_mode == Mode.Wander || _mode == Mode.Wait, id, leftNow, now - _leaveAt, AIAreaRules.Dist(here, _leaveCell));")
            && System.Text.RegularExpressions.Regex.Matches(t, "_followLeftAt").Count == 7
            && t.Contains("AIPlayerSpikeMod.Log($\"TRAVEL-ENTER {_visitArea}->{id} at ({here.X},{here.Y}) mode={_mode} step-back-ignored (left {now - _followLeftAt:F1}s ago, {AIAreaRules.Dist(here, _visitCell)} cell from ({_visitCell.X},{_visitCell.Y}))\");")
            && System.Text.RegularExpressions.Regex.Matches(t, "step-back-ignored").Count == 1,
            "MV 원인 나 wiring (off = as before): the entry line is as it was; the step back is asked after it, only behind MoveScriptInCharge, with its own leave clock (BounceBack's _leaveAt / _leaveCell untouched)");
        // G2: the words HaltOf reads are the words the halts are said with
        Program.Check(t.Contains("\"고른 못 본 쪽이 다 보였고 그쪽으로 이어지는 통로가 \" + (passages.Count == 0 ? \"없음\" : \"여럿임\") + \". 공간의 다른 출구는 실행 쪽(이동 규칙·채집 스크립트, 그 밖의 목표면 판단기)이 다시 고름.\"")
            && t.Contains("return Halt(server, AITravelRules.RelostHalt, \"gone:\" + _crossing.Gate, AITravelRules.RelostReason);") && AITravelRules.RelostReason.Contains(AITravelRules.RelostMark)
            && t.Contains("\"고른 출구에 도착했지만 이어지는 통로·공간이 보이지 않음.")
            && MoveRunState.HaltOf("seen:(1,2)", "고른 못 본 쪽이 다 보였고 그쪽으로 이어지는 통로가 없음. 공간의 다른 출구는 실행 쪽(이동 규칙·채집 스크립트, 그 밖의 목표면 판단기)이 다시 고름.", true) == MoveHalt.SideNone
            && MoveRunState.HaltOf("seen:(1,2)", "고른 못 본 쪽이 다 보였고 그쪽으로 이어지는 통로가 여럿임. 공간의 다른 출구는 실행 쪽(이동 규칙·채집 스크립트, 그 밖의 목표면 판단기)이 다시 고름.", true) == MoveHalt.SideMany,
            "MVH G2: the three words the halt value is told by ('여럿', '건너는 중', '도착했지만') are in AITravel.cs's halt sentences as they are read — a changed word fails here instead of turning SideMany into SideNone");
        var here = new AITravelRules.Cell(0, 0);
        var gate = new AITravelRules.Cell(1, 0);
        var view = AIExploreJudge.LookFrom(here, cell => cell.Y == 0 && cell.X >= -3 && cell.X <= 3 ? 1 : 0, 5);
        var head = new MoveRunState(73);
        head.Decide(L(Exit(-1, 0, 1, 3, -3, 0)), F(0, 0, 0, room: 1), P);
        var verdict = new AIExploreJudge.ExitVerdict { Judged = true, New = true, Cell = new AITravelRules.Cell(3, 0), Steps = 2 };
        foreach (var row in new MoveRow[] { new MoveRunRow(), new GatherRow() })
        {
            int headWalk = -2;
            row.ReadExit(view, verdict, gate, here, null, head, ref headWalk);
            Program.Check(row.X == 1 && row.Y == 0 && row.ExitMark == AIExploreJudge.ExitNew && row.GateSteps == 1 && row.Path == 3
                && row.HasFrontier && row.FX == 3 && row.FY == 0 && row.ToHead == 4 && row.ToHeadOut == -2 && headWalk == 3,
                row.GetType().Name + ": a gate reaches a frontier but the held target is reachable only back through the body cell");
        }
        int cachedWalk = 3;
        var blockedGate = new AITravelRules.Cell(2, 2);
        var unreachable = new MoveRow();
        unreachable.ReadExit(view, default, blockedGate, here, null, new MoveRunState(71), ref cachedWalk);
        Program.Check(unreachable.ExitMark == AIExploreJudge.ExitKnown && !unreachable.HasFrontier && unreachable.GateSteps == 4 && unreachable.Path == 4
            && unreachable.ToHead == -1 && unreachable.ToHeadOut == -1 && cachedWalk == 3, "unreachable gate uses the Manhattan distance and preserves the cached body walk");
    }

    static void Wiring()
    {
        string ss = NoProgressTests.Src("AIBrain.StepScript.cs"), loop = NoProgressTests.Src("AIBrain.Loop.cs"), ms = NoProgressTests.Src("AIBrain.MoveScript.cs"), t = NoProgressTests.Src("AITravel.cs"),
            d = NoProgressTests.Src("AIDecisions.cs"), core = NoProgressTests.Src("Core/AIStepScript.cs"), gather = NoProgressTests.Src("Core/AIGatherScript.cs"), mv = NoProgressTests.Src("Core/AIMoveScript.cs");
        // ---- the table: the move entry, behind its own switch, third
        Program.Check(ss.Contains("Name = \"move\", On = () => AITestSwitches.MoveScript,")
            && ss.Contains("Decides = MoveScriptDecides, PickSafe = MoveScriptPickSafe, Apply = MoveScriptApply, Frame = MoveScriptFrame, Ended = MoveScriptEnded,")
            && ss.Contains("Heartbeat = () => MoveScriptInCharge, HeartbeatSeconds = MoveScriptHeartbeatSeconds, HeartbeatWhy = \"이동탐험 스크립트 점검\",")
            && ss.Contains("InCharge = () => MoveScriptInCharge,") && ss.Contains("KeepGoalDirect = () => MoveScriptInCharge,"),
            "wiring: the area table has the move rules' entry — its switch AITestSwitches.MoveScript (on by default; movescript.off), the five hooks, the heartbeat, in charge, the goal's choices direct");
        int ig = ss.IndexOf("Name = \"gather\"", StringComparison.Ordinal), ic = ss.IndexOf("Name = \"craft\"", StringComparison.Ordinal), im = ss.IndexOf("Name = \"move\"", StringComparison.Ordinal);
        Program.Check(ig > 0 && ig < ic && ic < im && Regex.Matches(ss, "Name = \"").Count == 3
            && core.Contains("new List<IStepRules> { GatherStepRules.It, CraftStepRules.It, MoveStepRules.It };"),
            "wiring (review-1 M1 · N6): the table asks gather before craft before move — the order of the Core registry");
        // review-1 M1: every loop over the table starts with the area's switch, but DropPicks (as before: on or off)
        var loops = ss.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("foreach (var a in _stepAreas)", StringComparison.Ordinal)).ToList();
        var noSwitch = loops.Where(l => !l.StartsWith("foreach (var a in _stepAreas) if (a.On()", StringComparison.Ordinal)).ToList();
        Program.Check(loops.Count == 9 && noSwitch.Count == 1 && noSwitch[0] == "foreach (var a in _stepAreas) if (a.DropPick != null) a.DropPick(why);",
            $"wiring (review-1 M1): every loop over the area table asks a.On() first — an area whose switch is off is never entered; only DropPicks asks every area ({loops.Count} loops, {noSwitch.Count} without the switch)");
        Program.Check(Regex.Matches(ss, @"KeepGoalDirect = \(\) =>").Count == 2 && ss.Contains("KeepGoalDirect = () => GatherScriptInCharge,") && !Regex.IsMatch(ss, @"KeepGoalDirect = \(\) => Craft"),
            "wiring (review-1 M1): the goal's choices stay direct for the gather script and the move rules only (the ① rules never turn it on)");
        // review-1 M1: the gather script's 5 s heartbeat — read before the frame hook, the loop's line, the table's values
        Program.Check(loop.IndexOf("var ssBeat = StepScriptHeartbeat();", StringComparison.Ordinal) > 0
            && loop.IndexOf("var ssBeat = StepScriptHeartbeat();", StringComparison.Ordinal) < loop.IndexOf("StepScriptFrame(server, player, now, running);", StringComparison.Ordinal)
            && loop.Contains("if (ssBeat != null && running && !_needCall && S.Preparation == null && now - _lastCallStart >= ssBeat.HeartbeatSeconds) { _needCall = true; _needReason = ssBeat.HeartbeatWhy; }")
            && ss.Contains("Heartbeat = () => GatherScriptInCharge, HeartbeatSeconds = GatherScriptHeartbeatSeconds, HeartbeatWhy = \"채집 스크립트 점검\",")
            && NoProgressTests.Src("AIBrain.GatherScript.cs").Contains("public const float GatherScriptHeartbeatSeconds = 5f;")
            && ss.Contains("foreach (var a in _stepAreas) if (a.On() && a.Heartbeat != null && a.Heartbeat()) return a;"),
            "wiring (review-1 M1): the gather script's running action is looked at again every 5 s ('채집 스크립트 점검') — the heartbeat is read before the frame hook and its seconds and words are the table's");
        // review-1 M1: Send's key line and what follows it
        var ll = loop.Split('\n').Select(l => l.Trim()).ToList();
        int ik = ll.FindIndex(l => l.StartsWith("if (string.IsNullOrEmpty(key) && StepScriptDecides(prefetch)) key = \"\";", StringComparison.Ordinal));
        Program.Check(ik > 0 && ll[ik + 1] == "else if (string.IsNullOrEmpty(key))" && ll[ik - 1] == "string key = ApiKey();",
            "wiring (review-1 M1): with no API key a build is made only when a step script picks it (the key line of Send, then the 'no key' stop)");
        // ---- the move wiring's scope
        Program.Check(ms.Contains("internal static bool MoveScriptGoal => AITestSwitches.MoveScript && Goal.IsReal && MoveStepRules.It.Owns(Goal.kind);")
            && ms.Contains("internal static bool MoveScriptInCharge => MoveScriptGoal && !S._cmOn && !S._inCombat && !AIInventoryMenu.Active && !AILife.Cursor.Open && !AITestControl.Held && !AITestSwitches.MinSet;")
            && ms.Contains("private static bool MoveScriptDecides(bool prefetch) => !prefetch && MoveScriptInCharge;"),
            "scope: only while the move script is on (by default; movescript.off turns it off), only a step the move rules own, never in the combat mode, with a bag menu / life list open, held by a test, the minimal set, or a prefetch");
        AIBrain.CheckScriptPicks("move");
        Program.Check(!ms.Contains("AIDecisionsApi.Post") && !ms.Contains(" Calls++") && ms.Contains("AIPlanner.RequestReplan(server, player, reason)"),
            "ordinary move picks incur no model call and replans go to the planner");
        var logLines = ms.Split('\n').Select(l => l.Trim()).Where(l => l.Contains("AIPlayerSpikeMod.Log($\"") && l.Contains("\");") && (l.Contains("DECISION #") || l.Contains("SCRIPT-") || l.Contains("SCRIPT move"))).ToList();   // (the pick line goes on in the next source line: checked by its end below)
        Program.Check(logLines.Count >= 5 && logLines.All(l => l.Contains(" area=move")) && ms.Contains("prep={prepMs:F1}ms area=move\");") && ms.Contains("AIScene.F(\"area\", \"move\")") && ms.Contains("SCRIPT-REPLAN #") && ms.Contains("SCRIPT-STATS ("),
            $"record: every line of the move rules carries area=move ({logLines.Count} lines; the pick line ends with it), a scene event, the requests upward, the per-minute counts");
        Program.Check(ms.Contains("r.Entrance = c.exploreEntrance; r.DeadEnd = c.exploreDeadEnd; r.Visits = c.exploreVisits; r.ToRooms = c.exploreTo;") && ms.Split(new[] { "(c.desc ?? \"\").Contains(" }, StringSplitOptions.None).Length == 2 && ms.Contains("(c.desc ?? \"\").Contains(AIWallRisk.Note)) r.Explosive = true;")
            && ms.Contains("f.Room = AITravel.AreaId(areas?.AreaAt(at));") && ms.Contains("f.Halt = ts.HaltWhy; f.HaltId = ts.HaltId; f.Standing = ts.Halted || ts.WaitingForExit;"),
            "wiring (설계 4-2): the move rules read the way in, the dead end, the visits and the rooms of an exit as values, not from its text; the room stood in and the halt come as values too");
        // ---- off = as before: the switch is read by the table, the wiring and three places of AITravel.cs only, each behind MoveScriptInCharge
        foreach (var name in new[] { "AIBrain.Loop.cs", "AIBrain.cs", "AIBrain.Candidates.Explore.cs", "AIBrain.Candidates.cs", "AIExpedition.cs", "AIBrain.NoProgress.cs", "AIActions.cs", "AIBrain.GatherScript.cs", "AIBrain.CraftScript.cs" })
        {
            // 커밋 5 (설계 2-0): the one branch that builds the map verdict's digs for a goto / home / grave step — behind
            // MoveScriptInCharge inside MoveStepRules.DestDigs (MVG checks that branch and its condition)
            const string destDigs = "else if (AIBrain.MoveScriptDestDigs(lCraft))", destDigsJudge = "try { using (AIFrameProf.S(\"cand.judge\")) JudgeDigs(AIBrain.MoveScriptWayOut); }";
            const string othersFlag = "bool moveOthers = AIBrain.MoveRulesWalk;", othersHit = "if (moveOthers && AIBrain.MoveScriptOthersWall(server, player, t, w.tileset)) return 0;";   // 커밋 5 검수 1 · 사용자 결정 3: the map verdict crosses no wall someone else made while the move rules decide
            var hit = NoProgressTests.Src(name).Split('\n').Select(l => l.Trim()).Where(l => !l.StartsWith("//", StringComparison.Ordinal) && Regex.IsMatch(l.Split(new[] { "//" }, StringSplitOptions.None)[0], @"MoveScript[A-Z(]|\.MoveScript\b|MoveRun|MoveStepRules")
                && l != destDigs && l != destDigsJudge && !l.StartsWith(othersFlag, StringComparison.Ordinal) && !l.StartsWith(othersHit, StringComparison.Ordinal) && !PlanFilterLine(l)
                && !l.Contains("AIBrain.MoveScriptBlind")).ToList();   // 못 본 곳 파기: the six lines of AIBrain.Candidates.Explore.cs (read with the files split from it; MVG 못 본 곳 파기 10 checks them and their gate)
            Program.Check(hit.Count == 0, $"off = as before: {name} does not name the move rules (커밋 4 touches the table, the wiring and AITravel.cs only; 커밋 5 the one dig branch){(hit.Count > 0 ? ": " + hit[0] : "")}");
        }
        {
            var ex = NoProgressTests.Src("AIBrain.Candidates.Explore.cs").Split('\n').Select(l => l.Trim()).Where(l => !l.StartsWith("//", StringComparison.Ordinal) && Regex.IsMatch(l, @"MoveScript[A-Z(]|\.MoveScript\b|MoveRun|MoveStepRules") && !l.Contains("AIBrain.MoveScriptBlind") && !PlanFilterLine(l)).ToList();   // 못 본 곳 파기: checked apart (MVG 못 본 곳 파기 10)
            // 이동 공용화: the flag line reads AIBrain.MoveRulesWalk (no move rules name in the regex's sense) — checked apart, once
            Program.Check(ex.Count == 3 && Regex.Matches(NoProgressTests.Src("AIBrain.Candidates.Explore.cs"), Regex.Escape("bool moveOthers = AIBrain.MoveRulesWalk;")).Count == 1 && ex[0].StartsWith("if (moveOthers && AIBrain.MoveScriptOthersWall(server, player, t, w.tileset)) return 0;", StringComparison.Ordinal) && ex[1] == "else if (AIBrain.MoveScriptDestDigs(lCraft))" && ex[2].Contains("JudgeDigs(AIBrain.MoveScriptWayOut)"),
                $"off = as before (커밋 5): AIBrain.Candidates.Explore.cs names the move rules at its one dig branch only — the condition line and its JudgeDigs ({ex.Count})");
        }
        // 이동 갇힘 파나감 검수 1 하4: the trapped branch and its walk keys, off = as before. Every code line of the scripts (but where they are
        // made: AIBrain.MoveScript.cs, Core/AIMoveRun.cs) that names them is one of TrappedLines (a new one fails here), and each does
        // nothing while the move rules do not walk (movecommon off and the move script not in charge: MoveRulesWalk false → moveOthers
        // false → planFilter false → trapped never set → nothing noted, the closer returns first)
        {
            var trapRe = new Regex(@"MoveCommon(JudgeTrapped|TrappedMark)|TrappedDigs|_mcTrapped|WalkStaysIn|JudgeKeyTrapped|JudgeDigsOffered|DigOutKeep|(?<!BasePlanMap)\.Trapped\b|bool Trapped;");   // gathermove-g1 merge: the gather side's BasePlanMap.Trapped (채집 G-1 고침 4, 갇히면 파고 나감) is another rule, not this branch
            var found = new List<string>();
            string root = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
            string Norm(string path) => File.ReadAllText(path).Replace("\r\n", "\n");
            foreach (var path in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
            {
                string name = path.Substring(root.Length + 1).Replace(Path.DirectorySeparatorChar, '/');
                if (name == "AIBrain.MoveScript.cs" || name == "Core/AIMoveRun.cs") continue;   // where they are made (checked below and in MTO)
                found.AddRange(Norm(path).Split('\n').Select(l => l.Trim()).Where(l => !l.StartsWith("//", StringComparison.Ordinal) && trapRe.IsMatch(l.Split(new[] { "//" }, StringSplitOptions.None)[0]))
                    .Select(l => name + ": " + l.Split(new[] { "   //" }, StringSplitOptions.None)[0]));
            }
            var unknown = found.Where(f => !TrappedLines.Contains(f)).ToList();
            Program.Check(unknown.Count == 0 && found.Count == TrappedLines.Length + 1 && found.Count(f => f == TrappedLines[0]) == 2,
                $"off = as before (이동 갇힘 파나감): the trapped branch is named on its {TrappedLines.Length} known lines only ({found.Count}){(unknown.Count > 0 ? ": " + unknown[0] : "")}");
            string jx = Norm(Path.Combine(root, "AIBrain.Candidates.Explore.cs")), mx = Norm(Path.Combine(root, "AIBrain.MoveScript.cs"));
            string jd = jx.Substring(Math.Max(0, jx.IndexOf("private void JudgeDigs(bool wayOut)", StringComparison.Ordinal)));
            int blockAt = jd.IndexOf("if (planFilter && digs.Count == 0 && BasePlanMap.InAnyReach(basePlans, me.x, me.y))", StringComparison.Ordinal),
                setAt = jd.IndexOf("trapped = without > 0 && (BasePlanMap.Trapped(baseOut, false) || AIBrain.MoveBaseStopHeld(server, player, baseOut));", StringComparison.Ordinal), tellAt = jd.IndexOf("AIBrain.MoveCommonJudgeTrapped(trapped, judged: true);", StringComparison.Ordinal);
            bool offAll = true;
            foreach (bool sw in new[] { false, true }) foreach (bool g in new[] { false, true }) offAll &= !MoveStepRules.RulesWalk(false, sw, false, g);
            Program.Check(offAll && tellAt > 0 && Regex.Matches(jd.Substring(0, tellAt), @"\btrapped = ").Count == 2 && jd.Contains("bool trapped = false;") && blockAt > 0 && setAt > blockAt && tellAt > setAt
                && Regex.Matches(jx, Regex.Escape("planFilter = bandWall != null;")).Count == 1 && jx.Contains("if (AIBrain.WalkBandOn) { try { basePlans = AIEdge.BasePlans(); if (basePlans.Count > 0) bandWall = AIBrain.MoveWallReader(server); }")
                && NoProgressTests.Src("AIBrain.BaseWalls.cs").Contains("bool move = BasePlanMap.MoveWalkCloseOn(WalkBandOn, sk != null && sk.UserCommand);") && !BasePlanMap.MoveWalkCloseOn(false, false) && !BasePlanMap.AnyWalkCloseOn(false, true, false) && NoProgressTests.Src("AIBrain.BaseWalls.cs").Contains("internal static bool WalkBandOn => BasePlanMap.AnyWalkCloseOn(MoveRulesWalk, GatherScriptInCharge, AITestControl.Held);")   // 이동기지벽 (하5): a walk the gather script owns keeps its own gate (the trapped keys stay inert: no verdict marks them)
                && mx.Contains("if (c != null && _building != null && _building.Trapped) _mcTrapped.Mark(") && mx.Contains("if (MoveStepRules.DigOutKeep(group, ctx != null && ctx.Trapped)) return plan;")
                && mx.Contains("if (!MoveRulesWalk) return null;\n        if (sk != null && _mcTrapped.Open(") && Regex.Matches(mx, @"_mcTrapped\.(Open|Mark|Judged)\(").Count == 3,
                "off = as before (이동 갇힘 파나감): movecommon off and the move script not in charge — MoveRulesWalk false, so no plans read, the trapped verdict never set (only inside the planFilter block), nothing noted (Mark and DigOutKeep need it), and the walk's closer returns before the noted keys");
        }
        var tl = t.Split('\n').Select(l => l.Trim()).Where(l => !l.StartsWith("//", StringComparison.Ordinal) && l.Contains("AIBrain.MoveScript")).ToList();
        // 이동 공용화 (2026-11-15): five of the seven read AIBrain.MoveRulesWalk now (MoveScriptInCharge without movecommon.on — MVC),
        // the door wait and the exits' verdict stay MoveScriptInCharge
        var tw = t.Split('\n').Select(l => l.Trim()).Where(l => !l.StartsWith("//", StringComparison.Ordinal) && l.Contains("AIBrain.MoveRulesWalk")).ToList();
        Program.Check(tl.Count == 2 && tl.All(l => l.Contains("AIBrain.MoveScriptInCharge")) && tw.Count == 5
            && t.Contains("if (entering && id == _visitArea && _mode == Mode.Follow && AIBrain.MoveRulesWalk")
            && t.Contains("if (entering && id != _visitArea && _mode == Mode.Cross && _crossing != null && AIBrain.MoveRulesWalk")
            && t.Contains("if (AIBrain.MoveScriptInCharge) { _mode = Mode.Wait; _navActive = false; _nav.Dispose(server); return; }")
            && t.IndexOf("if (AIBrain.MoveScriptInCharge) { _mode = Mode.Wait;", StringComparison.Ordinal) < t.IndexOf("_mode = Mode.Wander; _wander.Clear(); _wanderIndex = 0;", StringComparison.Ordinal)
            && t.Contains("AIBrain.MoveRulesWalk && !cameFrom.Equals(here) ? cameFrom : (AITravelRules.Cell?)null);")
            && t.Contains("bool aheadIn = _askedArea != _visitArea && AIBrain.MoveRulesWalk;"),
            $"off = as before: AITravel.cs reads the move rules at seven places — the step back while following (its clock and its test), a corner of the room beside while crossing (실기 1 D1), a corridor way's 'came from', the way in of a room asked ahead while the move rules walk (MoveRulesWalk: in charge, or for the gather script with movecommon.on); no walking in while the answer is awaited and the exits' verdict only while they are in charge ({tl.Count} + {tw.Count})");
        Program.Check(t.Contains("internal static bool JudgeExits => AIBrain.Goal.kind == GoalKind.Explore || AIBrain.MoveScriptInCharge;") && Regex.Matches(t, @"JudgeExits =>").Count == 1,
            "off = as before: the exits' verdicts are for the exploration goal, and (커밋 5) a goto / home / grave step only while the move rules are in charge of it");
        Program.Check(Regex.Matches(t, @"FillExitValues\(").Count == 5 && t.Contains("try { FillExitValues1(list, from, map, area, at, entrance, current, cameFrom); }") && d.Contains("public bool exploreEntrance, exploreDeadEnd; public int exploreVisits; public int[] exploreTo;")
            && t.Contains("c.exploreDeadEnd = facts.Contains(\"막다른\"); c.exploreVisits = MoveScriptState.VisitsOf(facts);")
            && t.Contains("string facts = cur ? \"\" : e != null ? ExitFacts(e.Gate, e.GateOut, e) : ExitFacts(gate, AITravelRules.DirIndex(at, gate));"),
            "wiring (설계 4-2): the exit choices carry their facts as values at the four places they are made (start, corridor start, restart, turn) — from the same record sentence the text has; no text and no order changes");
        // 실기 2 뒤 기본 켬 (사용자 결정; the form of detonate.off, 91270c92): on with no file, movescript.off turns it off (over
        // movescript.on too), movescript.on turns it on when the default is off; read every refresh with or without testcmds.on
        Program.Check(d.Contains("public const bool MoveScriptDefaultOn = true;") && d.Contains("bool msOn = MoveScriptDefaultOn, msOnFile = false, msOffFile = false;")
            && d.Contains("try { msOnFile = File.Exists(Path.Combine(Dir, \"movescript.on\")); msOffFile = File.Exists(Path.Combine(Dir, \"movescript.off\")); } catch { }")
            && d.Contains("msOn = MoveStepRules.SwitchOn(MoveScriptDefaultOn, msOnFile, msOffFile);") && d.Contains("if (msOn != MoveScript || !_msLogged) { MoveScript = msOn; _msLogged = true;")
            && d.Split(new[] { "MoveScript = " }, StringSplitOptions.None).Length == 2
            && MoveStepRules.SwitchOn(true, false, false) && !MoveStepRules.SwitchOn(true, false, true) && !MoveStepRules.SwitchOn(true, true, true) && MoveStepRules.SwitchOn(true, true, false)
            && !MoveStepRules.SwitchOn(false, false, false) && MoveStepRules.SwitchOn(false, true, false) && !MoveStepRules.SwitchOn(false, true, true),
            "switch (실기 2 뒤 기본 켬): the move rules are on with no file; AIPlayers/movescript.off turns them off (over movescript.on too), movescript.on turns them on when the default is off — the one place AITestSwitches.MoveScript is set");
        {
            int test = d.IndexOf("Test = test;"), offRead = d.IndexOf("msOffFile = File.Exists(Path.Combine(Dir, \"movescript.off\"))"), use = d.IndexOf("msOn = MoveStepRules.SwitchOn(");
            Program.Check(test > 0 && offRead > test && use > offRead && d.Contains("AIPlayerSpikeMod.Log($\"SWITCH-FILE move script: {(msOn ? \"ON (the move rules pick the exploration, goto, home and grave steps; AIPlayers/movescript.off turns it off)\""),
                "switch (실기 2 뒤 기본 켬): movescript.off is read every refresh with or without testcmds.on, and the switch's line is written for the first state and at every change (ON names movescript.off)");
        }
        // ---- the exit picks' record in one place
        Program.Check(mv.Contains("protected void NoteExitPick(string exKey, float now, float x, float y, bool explore, MoveScriptParams P)")
            && gather.Contains("NoteExitPick(r.ExKey, now, f.X, f.Y, cat == CatExplore, P);") && !gather.Contains("_loop.Add(") && NoProgressTests.Src("Core/AIMoveRun.cs").Contains("NoteExitPick(r.ExKey, now, f.X, f.Y, cat == CatExplore, P);"),
            "wiring (review-2 고치면 좋음 3): the gather script's Take and the move rules' Take record an exit pick through the one function (MoveScriptState.NoteExitPick)");
    }
}
