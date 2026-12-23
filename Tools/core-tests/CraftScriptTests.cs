// CS: 실행층 정비 ① 커밋 2 — the ① area's rules (Core/AICraftScript.cs): the pick order per step kind (design 2-1 ~ 2-5),
// the step progress meaning (2-0), the '막힘' candidate, the place tile limit, the frame's interrupts and clocks.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class CraftScriptTests
{
    static readonly CraftScriptParams P = CraftScriptParams.Default;
    static CraftRow R(string role, string key, string kind = "x", float score = 0f) => new CraftRow { Kind = kind, Key = key, ExKey = key, Role = role, Score = score };
    static CraftRow Cont(string key) => new CraftRow { Kind = "continue", Key = key, ExKey = key };
    static CraftFacts F(GoalKind step, float now, string mode = "", int done = 0, string running = "", string stepKey = "s1")
        => new CraftFacts { Step = step, Mode = mode, Now = now, Done = done, RunningKey = running, StepKey = stepKey, Hp = 100, MaxHp = 100, Hunger = 80 };
    static string K(List<CraftRow> rows, CraftPick p) => p.Index < 0 ? (p.Blocked ? "blocked" : "none") : rows[p.Index].Key;

    public static void Run()
    {
        AIBrain.CheckScriptPicks("craft");
        Func<GoalKind, string> owner = StepAreaWiringTests.OwnerOf;
        Program.Check(StepAreaWiringTests.AreaNames().Take(5).SequenceEqual(new[] { "gather", "craft", "move", "farm", "maintenance" })
            && owner(GoalKind.Craft) == "craft" && owner(GoalKind.Give) == "craft" && owner(GoalKind.Hold) == "craft"
            && owner(GoalKind.Gather) == "gather" && owner(GoalKind.Explore) == "move" && owner(GoalKind.Goto) == "move" && owner(GoalKind.Grave) == "move" && owner(GoalKind.Follow) == "move" && owner(GoalKind.Maintenance) == "maintenance"
            && owner(GoalKind.Cook) == "craft" && owner(GoalKind.Farm) == "farm"
            && Enum.GetValues(typeof(GoalKind)).Cast<GoalKind>().Where(k => k != GoalKind.None && k != GoalKind.Free).All(k => owner(k) != ""),
            "frame: 5 areas in order (gather, craft, move, farm, maintenance) own every real GoalKind");
        FacilityAccess(); Craft(); Smelt(); Place(); Chest(); Give(); Equip(); Clocks(); Interrupts(); Iface(); Wiring(); Cook();
    }

    // 요리 스크립트 (2026-11-14, 2026-11-14-요리기다림판단.md 방안 2 · 실기 L8 t=3854~3878: a cook take with no where, 60 model calls in
    // 24 s on the life list): the cook step's order, its clock, and the wiring (AIBrain.CraftScript.cs, AICook.ScriptRows / ScriptFacts)
    static void Cook()
    {
        // take: the output first, then the wait beside the cooking pot (rows in AICook.ScriptRows' nearest-first order)
        var rows = new List<CraftRow> { R(CraftRole.CookWait, "cookwait:1:1", "cookwait"), R(CraftRole.CookTake, "cook:take:2", "cook"), R(CraftRole.CookWalk, "dig:9,9", "dig") };
        var p = new CraftScriptState(1).Decide(rows, F(GoalKind.Cook, 0, "take"), P);
        Program.Check(K(rows, p) == "cook:take:2" && p.Rule == "C9-요리꺼내기", "cook take: two pots — the farther one's output is taken before the nearer one is waited for: " + K(rows, p));
        rows = new List<CraftRow> { R(CraftRole.CookTake, "cook:take:1", "cook"), R(CraftRole.CookTake, "cook:take:2", "cook") };
        Program.Check(K(rows, new CraftScriptState(1).Decide(rows, F(GoalKind.Cook, 0, "take"), P)) == "cook:take:1", "cook take: two pots with output — the first (nearest) row");
        rows = new List<CraftRow> { R(CraftRole.CookWait, "cookwait:1:1", "cookwait"), R(CraftRole.CookWalk, "dig:9,9", "dig") };
        var f = F(GoalKind.Cook, 0, "take"); f.SmeltLeft = 7f;
        p = new CraftScriptState(1).Decide(rows, f, P);
        Program.Check(K(rows, p) == "cookwait:1:1" && p.Rule == "C9-솥곁에서기다림" && p.Why.Contains("7초"), "cook take: no output, the pot cooks → wait beside it (not the walk to another pot): " + p.Why);
        rows = new List<CraftRow> { R(CraftRole.CookWalk, "dig:9,9", "dig"), R("", "life_nav:1:open", "life_nav") };
        p = new CraftScriptState(1).Decide(rows, F(GoalKind.Cook, 0, "take"), P);
        Program.Check(K(rows, p) == "dig:9,9" && p.Rule == "C9-솥으로", "cook take: only a remembered pot out of view → walk to it (the life list's open is never picked)");
        rows = new List<CraftRow> { R("", "life_nav:1:open", "life_nav"), R("", "explore:x", "explore") };
        f = F(GoalKind.Cook, 0, "take"); f.CookNote = "솥 CookingPot (-80,35) 2.0칸: 입력 [빈 칸, 빈 칸], 출력 빈 칸";
        p = new CraftScriptState(1).Decide(rows, f, P);
        Program.Check(p.Blocked && p.BlockedWhy.StartsWith("꺼낼 요리도 기다릴 요리도 없음") && p.BlockedWhy.Contains("(-80,35)"), "cook take: nothing to take nor to wait for → blocked with the pot's words (the upper LLM decides; no list walking): " + p.BlockedWhy);
        // 솥 공용 2-4b: my dish was taken out of its pot (by a member that needed it) → C9-상자에서찾기, blocked with where to look; a take row
        // or my own dish cooking comes first; a put step does not read it
        rows = new List<CraftRow> { R("", "life_nav:1:open", "life_nav") };
        f = F(GoalKind.Cook, 0, "take"); f.CookMineGone = "Gemini가 꺼내 공용 상자에 맡김(곧 넣음) — 내가 넣은 CookedSoup가 솥 pot:CookingPot@2,0에 없음. 기지 상자에서 찾으려면 take where=base item=CookedSoup";
        p = new CraftScriptState(1).Decide(rows, f, P);
        Program.Check(p.Blocked && p.Rule == CraftScriptState.CookChestRule && p.Rule == "C9-상자에서찾기" && p.BlockedWhy.Contains("take where=base item=CookedSoup"), "pot shared: my dish gone into a shared chest (or nobody known) → C9-상자에서찾기, blocked with where to look: " + p.Rule + " " + p.BlockedWhy);
        var fb = F(GoalKind.Cook, 0, "take"); fb.CookMineGone = "ChatGPT가 꺼내 가방에 가져감 — 내가 넣은 CookedSoup가 솥 pot:CookingPot@7,-7에 없음(공용 상자에는 없음)"; fb.CookGoneToBag = true;
        p = new CraftScriptState(1).Decide(rows, fb, P);
        Program.Check(p.Blocked && p.Rule == CraftScriptState.CookTakenRule && p.Rule == "C9-남이가져감" && p.BlockedWhy.StartsWith("ChatGPT가 꺼내 가방에 가져감") && !p.BlockedWhy.Contains("take where=base"), "pot shared: another member took my dish into its bag → C9-남이가져감, blocked with who, no chest take: " + p.Rule + " " + p.BlockedWhy);
        rows = new List<CraftRow> { R(CraftRole.CookTake, "cook:take:3", "cook") };
        Program.Check(K(rows, new CraftScriptState(1).Decide(rows, f, P)) == "cook:take:3", "pot shared: a take row of another pot comes before the words");
        rows = new List<CraftRow> { R(CraftRole.CookWalk, "dig:9,9", "dig") };
        Program.Check(K(rows, new CraftScriptState(1).Decide(rows, f, P)) == "dig:9,9", "pot shared: the walk to a known pot out of view comes before the words");
        rows = new List<CraftRow> { R("", "life_nav:1:open", "life_nav") };
        var fc = F(GoalKind.Cook, 0, "take", done: 2); fc.Countless = true; fc.CookMineGone = f.CookMineGone;
        p = new CraftScriptState(1).Decide(rows, fc, P);
        Program.Check(p.Completed && p.Rule == "C9-단계끝", "pot shared: a take with no count that took 2 completes before the words: " + p.Rule);
        rows = new List<CraftRow> { R("", "life_nav:1:open", "life_nav") };
        f = F(GoalKind.Cook, 0, "put"); f.CookMineGone = "누가 꺼냄(호스트일 수 있음), 상자에 있을 수 있음";
        p = new CraftScriptState(1).Decide(rows, f, P);
        Program.Check(p.Blocked && p.Rule != CraftScriptState.CookChestRule && p.BlockedWhy.StartsWith("넣기 후보 없음"), "pot shared: a put step does not end on those words: " + p.BlockedWhy);
        // wait: the wait; a finished pot's output is not the wait's to take
        rows = new List<CraftRow> { R(CraftRole.CookTake, "cook:take:1", "cook"), R(CraftRole.CookWait, "cookwait:2:1", "cookwait") };
        Program.Check(K(rows, new CraftScriptState(1).Decide(rows, F(GoalKind.Cook, 0, "wait"), P)) == "cookwait:2:1", "cook wait: the wait row, never the take");
        rows.RemoveAt(1);
        p = new CraftScriptState(1).Decide(rows, F(GoalKind.Cook, 0, "wait"), P);
        Program.Check(p.Blocked && p.BlockedWhy.StartsWith("기다릴 요리 없음"), "cook wait: nothing cooks → blocked (the output stays for the take step): " + p.BlockedWhy);
        // put / fill: the exact row; a cooking pot is no put's wait
        rows = new List<CraftRow> { R(CraftRole.CookWait, "cookwait:1:1", "cookwait"), R(CraftRole.CookPut, "cook:put:2", "cook") };
        Program.Check(K(rows, new CraftScriptState(1).Decide(rows, F(GoalKind.Cook, 0, "put"), P)) == "cook:put:2" && K(rows, new CraftScriptState(1).Decide(rows, F(GoalKind.Cook, 0, "fill"), P)) == "cook:put:2", "cook put / fill: the put row");
        rows.RemoveAt(1);
        p = new CraftScriptState(1).Decide(rows, F(GoalKind.Cook, 0, "put"), P);
        Program.Check(p.Blocked && p.BlockedWhy.StartsWith("넣기 후보 없음"), "cook put: only a cooking pot → blocked, not a wait: " + p.BlockedWhy);
        // no mode: take, put, wait, place the pot in the bag
        rows = new List<CraftRow> { R(CraftRole.CookWait, "cookwait:1:1", "cookwait"), R(CraftRole.CookPut, "cook:put:2", "cook"), R(CraftRole.CookTake, "cook:take:3", "cook") };
        var order = new List<string>(); var st = new CraftScriptState(1);
        while (rows.Count > 0) { p = new CraftScriptState(1).Decide(rows, F(GoalKind.Cook, 0, ""), P); order.Add(p.Rule); rows.RemoveAt(p.Index); }
        rows = new List<CraftRow> { R(CraftRole.PlaceStation, "place:CookingPot@1,0", "place", 2f), R(CraftRole.PlaceStation, "place:CookingPot@3,0", "place", 5f) };
        p = new CraftScriptState(1).Decide(rows, F(GoalKind.Cook, 0, ""), P);
        Program.Check(string.Join(",", order) == "C9-요리꺼내기,C9-요리넣기,C9-솥곁에서기다림" && K(rows, p) == "place:CookingPot@3,0" && p.Rule == "C9-솥놓기",
            "cook with no mode: take, then put, then wait; no pot → the pot in the bag placed on the best tile: " + string.Join(",", order));
        // the clock: a wait whose pot counts down (or gives output) is never a stall; a pot that stopped is blocked as a stall
        st = new CraftScriptState(1); bool stalled = false;
        for (int t = 0; t <= 200; t += 5)
        {
            f = F(GoalKind.Cook, t, "take", running: st.CommitRunKey); f.SmeltLeft = t % 10 == 0 ? 10f : 5f; f.SmeltOut = t / 10;
            rows = new List<CraftRow> { R(CraftRole.CookWait, "cookwait:1:1", "cookwait"), Cont(st.CommitRunKey) };
            p = st.Decide(rows, f, P); stalled |= p.Blocked || st.StallSteps > 0;
        }
        Program.Check(!stalled && K(rows, p) != "blocked", "cook take: 200 s beside a pot that counts down and gives dishes → never a stall");
        st = new CraftScriptState(1); p = null;
        for (int t = 0; t <= 40 && (p == null || !p.Blocked); t += 5)
        {
            f = F(GoalKind.Cook, t, "take", running: st.CommitRunKey); f.SmeltLeft = 8f; f.CookNote = "솥 …";
            rows = new List<CraftRow> { R(CraftRole.CookWait, "cookwait:1:1", "cookwait"), Cont(st.CommitRunKey) };
            p = st.Decide(rows, f, P);
        }
        Program.Check(p.Blocked && p.BlockedWhy.StartsWith("요리 정체") && st.StallSteps == 1, "cook take: a pot whose time left stays for 30 s → the wait is left out and the step blocked as a stalled pot: " + p.BlockedWhy);
        Program.Check(CraftScriptState.Progressed(new CraftFacts { Step = GoalKind.Cook, Mode = "take", SmeltLeft = 9f }, new CraftFacts { Step = GoalKind.Cook, Mode = "take", SmeltLeft = 4f })
            && CraftScriptState.Progressed(new CraftFacts { Step = GoalKind.Cook, Mode = "", SmeltOut = 1 }, new CraftFacts { Step = GoalKind.Cook, Mode = "", SmeltOut = 2 })
            && !CraftScriptState.Progressed(new CraftFacts { Step = GoalKind.Cook, Mode = "put", SmeltLeft = 9f }, new CraftFacts { Step = GoalKind.Cook, Mode = "put", SmeltLeft = 4f })
            && CraftScriptState.Progressed(new CraftFacts { Step = GoalKind.Cook, Mode = "put", Done = 1 }, new CraftFacts { Step = GoalKind.Cook, Mode = "put", Done = 3 }),
            "cook progress: a take / no mode — the time left down or the output up; a put — only its confirmed pairs");
        CookReview();
        CookLive14f();
        // the wiring (read from the sources): the rows are loaded only by the ① wiring; roles; facts; the ordinary build unchanged
        string cs = Src("AIBrain.CraftScript.cs"), cook = Src("AICook.cs");
        Program.Check(cs.Contains("case GoalKind.Cook: add.AddRange(AICook.ScriptRows(server, player, o, cur)); break;")
            && cs.Contains("if (k == \"cook\") return c.actionMode == \"take\" ? CraftRole.CookTake : CraftRole.CookPut;") && cs.Contains("if (k == \"cookwait\") return CraftRole.CookWait;")
            && cs.Contains("label.StartsWith(AICook.PotWalkLabel, StringComparison.Ordinal)) return CraftRole.CookWalk;")
            && cs.Contains("AICook.ScriptFacts(server, player, out int cookOut, out float cookLeft, out string cookNote, out string cookLost, out bool cookToBag, out bool cookPuttingWait); f.SmeltOut = cookOut; f.SmeltLeft = cookLeft; f.CookNote = cookNote; f.CookMineGone = cookLost; f.CookGoneToBag = cookToBag; f.CookPuttingWait = cookPuttingWait;")
            && cs.Contains("if (d.Rule == CraftScriptState.CookChestRule || d.Rule == CraftScriptState.CookTakenRule) AICook.LostSaid();"),
            "cook wiring: ScriptRows loaded for a cook step (CraftScriptLoad), the roles of AICook's rows, the pot facts the rules read");
        string others = string.Join("\n", Directory.GetFiles(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", SearchOption.AllDirectories).Where(x => !x.EndsWith("AIBrain.CraftScript.cs")).Select(File.ReadAllText));
        Program.Check(!others.Contains("AICook.ScriptRows(") && !others.Contains("AICook.ScriptFacts(") && cook.Split(new[] { "ScriptRows(" }, StringSplitOptions.None).Length == 2
            && cook.Contains("public const string PotWalkLabel = \"요리 솥\";"),
            "ScriptRows / ScriptFacts belong to the craft script and are not called from AICook.Candidates");
    }

    // Use the production settlement statement with a skill whose starting goal can predate the active step.
    delegate int CookWork(int started, int current, int work, bool clearout = false, GoalKind kind = GoalKind.Cook);
    static CookWork CookWorkFromEnd()
    {
        var ended = RoslynRules.FindMethod(RoslynScene.Parse("AIBrain.CraftScript.cs"), "CraftScriptEnded");
        var count = ended.Body.Statements.Single(s => RoslynRules.HasAssignmentTo(s, "run.CookWork"));
        string source = @"
using System;
public static class CookWorkScene
{
    class Skill { public int ObservationGoalRevision; }
    sealed class CookSkill : Skill, ILifeResult
    {
        public bool IsClearout;
        public int ConfirmedWork { get; set; }
        public int ConfirmedReceived => 0;
        public int RequestedWork => ConfirmedWork;
        public string ResultStage => """";
    }
    public static int Count(int started, int current, int work, bool clearout, GoalKind kind)
    {
        var Goal = new { kind };
        var run = (GoalRev: current, CookWork: 0);
        Skill s = new CookSkill { ObservationGoalRevision = started, ConfirmedWork = work, IsClearout = clearout };
        " + count + @"
        return run.CookWork;
    }
}";
        return (CookWork)RoslynScene.Compile("CookWorkScene", source)
            .GetType("CookWorkScene").GetMethod("Count").CreateDelegate(typeof(CookWork));
    }

    // 요리 스크립트 검수 (review.md M1 · L1 · L2): a cook step with no count ends as a smelt take with no count (done when nothing is
    // left and some was done; none done → blocked, 빈손); a take's blocked words say what it took; a row left out for a while is not a block
    static void CookReview()
    {
        var none = new List<CraftRow> { R("", "life_nav:1:open", "life_nav") };
        var count = CookWorkFromEnd();
        int late = count(21, 22, 2);
        Program.Check(late == 0 && count(22, 22, 2, clearout: true) == 0 && count(22, 22, -1) == 0
            && count(22, 22, 2, kind: GoalKind.Smelt) == 0,
            "K12: only work from the current cook step counts, excluding clearout and negative work");
        // M1: take with no count — 2 dishes taken, nothing left to take nor cooking → done (goal_done in the wiring)
        var f = F(GoalKind.Cook, 0, "take", done: count(22, 22, 2)); f.Countless = true;
        var p = new CraftScriptState(1).Decide(none, f, P);
        Program.Check(p.Completed && !p.Blocked && p.Index < 0 && p.Rule == "C9-단계끝" && p.CompletedWhy.Contains("가방 확보 2접시"), "M1: cook take with no count, 2 taken, nothing left → completed (as a smelt take with no count): " + p.CompletedWhy);
        f = F(GoalKind.Cook, 0, "take", done: late); f.Countless = true;
        p = new CraftScriptState(1).Decide(none, f, P);
        Program.Check(p.Blocked && !p.Completed && p.BlockedWhy.Contains("빈손"), "M1: cook take with no count, none taken → blocked (빈손, as smelt's empty take): " + p.BlockedWhy);
        // … while something still cooks it waits (not done yet)
        var rows = new List<CraftRow> { R(CraftRole.CookWait, "cookwait:1:1", "cookwait") };
        f = F(GoalKind.Cook, 0, "take", done: 2); f.Countless = true;
        Program.Check(K(rows, new CraftScriptState(1).Decide(rows, f, P)) == "cookwait:1:1", "M1: cook take with no count, a pot still cooks → waits (not done)");
        // put with no count: some pairs confirmed and nothing more to put → done; none → blocked
        f = F(GoalKind.Cook, 0, "put", done: count(22, 22, 3)); f.Countless = true;
        p = new CraftScriptState(1).Decide(none, f, P);
        Program.Check(p.Completed && p.CompletedWhy.Contains("3짝"), "M1: cook put with no count, 3 pairs confirmed, nothing more to put → completed: " + p.CompletedWhy);
        f = F(GoalKind.Cook, 0, "put"); f.Countless = true;
        Program.Check(new CraftScriptState(1).Decide(none, f, P).Blocked, "M1: cook put with no count, nothing put → blocked");
        // wait (never a count): it waited, nothing cooks now → done; it never waited → blocked
        var st = new CraftScriptState(1);
        f = F(GoalKind.Cook, 0, "wait"); f.Countless = true;
        st.Decide(rows, f, P);
        f = F(GoalKind.Cook, 6, "wait"); f.Countless = true;
        p = st.Decide(none, f, P);
        Program.Check(p.Completed && p.CompletedWhy.StartsWith("기다림 끝"), "M1: cook wait that waited, nothing cooks now → completed (기다림 끝): " + p.CompletedWhy);
        f = F(GoalKind.Cook, 0, "wait"); f.Countless = true;
        p = new CraftScriptState(1).Decide(none, f, P);
        Program.Check(p.Blocked && !p.Completed && p.BlockedWhy.StartsWith("기다릴 요리 없음"), "M1: cook wait that never waited (nothing cooked) → blocked");
        // a step with a count is never completed by the rules (AIGoals.CheckDone does it by the count)
        f = F(GoalKind.Cook, 0, "take", done: 2); f.TakeCount = 3;
        p = new CraftScriptState(1).Decide(none, f, P);
        Program.Check(p.Blocked && !p.Completed && p.BlockedWhy.Contains("이번 단계에 2/3접시는 꺼내 가방에 있음"), "L1: cook take 3 with 2 taken and nothing left → blocked, saying the 2/3 taken: " + p.BlockedWhy);
        // L2: the take row left out for a while (looked at again: 5 s) → no pick now, not blocked; back after it
        rows = new List<CraftRow> { R(CraftRole.CookTake, "cook:take:1", "cook") };
        st = new CraftScriptState(1);
        p = st.Decide(rows, F(GoalKind.Cook, 0, "take"), P);
        st.Leave("cook:take:1", 5f, "고른 뒤 다시 보니 못 함: 커서에 물품이 있음", 0.5f);
        p = st.Decide(rows, F(GoalKind.Cook, 1, "take"), P);
        Program.Check(!p.Blocked && !p.Completed && p.Index < 0 && p.Rule == "C9-잠시뺀줄기다림" && p.Why.Contains("커서"), "L2: a take row left out for 5 s → no pick and no block (looked at again): " + p.Why);
        p = st.Decide(rows, F(GoalKind.Cook, 6, "take"), P);
        Program.Check(K(rows, p) == "cook:take:1", "L2: the take row back after its 5 s → taken");
        // A real execution failure (45 s) blocks immediately with its failure reason instead of waiting silently.
        rows = new List<CraftRow> { R(CraftRole.CookWait, "cookwait:1:1", "cookwait") };
        st = new CraftScriptState(1); st.Decide(rows, F(GoalKind.Cook, 0, "take"), P);
        st.NoteEnd(st.CommitRunKey, 1, "선택한 솥이 현재 관측 밖", false, 1f, P);
        p = st.Decide(rows, F(GoalKind.Cook, 2, "take"), P);
        Program.Check(p.Blocked && p.BlockedWhy.StartsWith("요리 실행 실패 — ") && p.BlockedWhy.Contains("선택한 솥이 현재 관측 밖"),
            "L2: a failed wait blocks immediately with its real failure reason: " + p.BlockedWhy);
        // … but the clock's own leave-out still ends as a stall: a take that is left out each time it comes back is judged by the clock
        rows = new List<CraftRow> { R(CraftRole.CookTake, "cook:take:1", "cook") };
        st = new CraftScriptState(1); p = null; float endAt = -1f;
        for (int t = 0; t <= 90 && (p == null || !p.Blocked); t++)
        {
            p = st.Decide(rows, F(GoalKind.Cook, t, "take"), P);
            if (p.Index >= 0) st.Leave("cook:take:1", 5f, "고른 뒤 다시 보니 못 함: 커서에 물품이 있음", t + 0.2f);
            endAt = t;
        }
        Program.Check(p.Blocked && p.BlockedWhy.StartsWith("꺼내기가 30초 동안 진척 없음") && endAt <= 35f, $"L2: a take left out every time it comes back → blocked by the clock at {endAt:F0} s (no endless wait): " + p.BlockedWhy);
        Program.Check(CraftScriptState.StallWhy == "진척 없음" && CraftScriptState.CookWaitRule == "C9-솥곁에서기다림", "L2: the clock's why and the wait rule name the rules read");
        // wiring: the completed end in the brain, the countless facts, the step's confirmed work
        string cs = Src("AIBrain.CraftScript.cs");
        Program.Check(cs.Contains("if (d.Completed)") && cs.Contains("var doneEnd = AIGoals.EndIn(StepPath.Finished, d.CompletedWhy, ExpRun.ProgramCompletedWhy);") && cs.Contains("AIGoals.EndGoal(server, player, now, doneEnd, EndOrder.ClearStopReport, \"단계 완료 조건 충족(프로그램이 완료)\");")
            && cs.Contains("f.Countless = !string.IsNullOrEmpty(Goal.mode) && Goal.count <= 0; f.TakeCount = Goal.count;") && cs.Contains("if (f.Countless) f.Done = run.CookWork;"),
            "M1 wiring: a completed pick ends the step as AIGoals.CheckDone does (goal_done, ProgramCompletedWhy), the countless facts, the step's confirmed work from its life results");
    }

    // 요리 스크립트 fix-1 (base14f 실기 cw-a: 'cook put 3 → cook take 3', where 없음). t=3123.6 the take waited 5 s beside the pot
    // (cookwait:33141:51); t=3128.7 the heartbeat's build, begun while that wait still ran, held its "continue" row under the wait's
    // own key, so the loaded wait row was dropped (loaded=0); the wait ended before the pick (running=-) → blocked '꺼낼 요리도 기다릴
    // 요리도 없음' beside '요리 중(이번 접시 5초 남음)'. The same at t=3149.7 for the wait step (completed '요리가 끝남') and in L8 ×3.
    static void CookLive14f()
    {
        const string key = "cookwait:33141:51";
        var wait = R(CraftRole.CookWait, key, "cookwait");
        CraftFacts At(float t, string mode, float left, string running = "", bool countless = false)
        {
            var x = F(GoalKind.Cook, t, mode, running: running); x.SmeltLeft = left; x.Countless = countless;
            x.CookNote = "솥 CookingPot (-80,35) 1.2칸: 입력 [Mushroom 3, Mushroom 3], 출력 빈 칸, 요리 중(이번 접시 5초 남음). 가방 재료 없음"; return x;
        }
        // the build as the wiring loads it now: the wait row beside the continue row of the same key
        var st = new CraftScriptState(1);
        var p = st.Decide(new List<CraftRow> { wait }, At(3123.6f, "take", 10f), P);
        Program.Check(p.Rule == CraftScriptState.CookWaitRule && st.CommitRunKey == key, "fix-1: cook take 3, the pot cooks (10 s) → the wait beside it");
        var rows = new List<CraftRow> { Cont(key), wait, R("", "life_nav:1:open", "life_nav") };
        p = st.Decide(rows, At(3128.7f, "take", 5f), P);
        Program.Check(!p.Blocked && K(rows, p) == key && p.Index == 1 && p.Rule == CraftScriptState.CookWaitRule,
            $"fix-1 (cw-a t=3128.7): the build begun while the wait ran (its continue row, same key), the wait over at the pick → the wait row again, not blocked: {p.Rule} {K(rows, p)} {p.BlockedWhy}");
        p = st.Decide(rows, At(3129.0f, "take", 4.7f, running: key), P);
        Program.Check(!p.Blocked && p.Index == 0 && p.Rule == "C-하던일계속", "fix-1: … and while that wait still runs at the pick → the continue row (its own wait row is not picked again): " + p.Rule);
        // the build as the live run had it (loaded=0: only the continue row) — a dish cooks → looked at again, never blocked at once
        st = new CraftScriptState(1);
        st.Decide(new List<CraftRow> { wait }, At(3123.6f, "take", 10f), P);
        var stale = new List<CraftRow> { Cont(key), R("", "life_nav:1:open", "life_nav") };
        p = st.Decide(stale, At(3128.7f, "take", 5f), P);
        Program.Check(!p.Blocked && !p.Completed && p.Index < 0 && p.Rule == CraftScriptState.CookLookAgainRule && p.Rule == "C9-요리중다시봄" && p.Why.Contains("5초") && st.CookLookAgain == 1,
            "fix-1 (loaded=0): the pot cooks (5 s left) but the build has no wait row → no pick, not blocked, looked at again: " + p.Rule + " " + p.Why + " " + p.BlockedWhy);
        p = st.Decide(new List<CraftRow> { wait }, At(3129.2f, "take", 4.5f), P);
        Program.Check(K(new List<CraftRow> { wait }, p) == key && st.CookLookAgain == 0, "fix-1: the next build has the wait row → the wait (the look-again count starts over)");
        // … bounded: a wait row that never comes back ends blocked, with words that say the pot cooks
        st = new CraftScriptState(1);
        st.Decide(new List<CraftRow> { wait }, At(3123.6f, "take", 10f), P);
        var rules = new List<string>();
        for (int i = 0; i < 3; i++) { p = st.Decide(stale, At(3128.7f + 0.3f * i, "take", 5f), P); rules.Add(p.Blocked ? "blocked" : p.Rule); }
        Program.Check(string.Join(",", rules) == "C9-요리중다시봄,C9-요리중다시봄,blocked" && p.BlockedWhy.StartsWith("요리 중(이번 접시 약 5초 남음)인데 솥 곁 기다림 줄을 2번 다시 봐도 만들지 못함") && p.BlockedWhy.Contains("(-80,35)")
            && CraftScriptParams.Default.CookLookAgainMax == 2,
            "fix-1: no wait row for 3 builds in a row while the pot cooks → blocked (no endless look), saying it cooks: " + string.Join(",", rules) + " " + p.BlockedWhy);
        // the wait step (cw-a t=3149.7: completed '기다림 끝: 요리 중인 자기 솥 없음(요리가 끝남)' beside '요리 중(이번 접시 5초 남음)')
        st = new CraftScriptState(1);
        p = st.Decide(new List<CraftRow> { wait }, At(3144.6f, "wait", 10f, countless: true), P);
        Program.Check(p.Rule == CraftScriptState.CookWaitRule, "fix-1: cook wait, the pot cooks → the wait");
        p = st.Decide(new List<CraftRow> { Cont(key), wait }, At(3149.7f, "wait", 5f, countless: true), P);
        Program.Check(!p.Completed && !p.Blocked && p.Index == 1 && p.Rule == CraftScriptState.CookWaitRule, "fix-1 (cw-a t=3149.7): cook wait, the wait over at the pick, its row beside the continue row → waits again, not done: " + p.Rule + " " + p.CompletedWhy);
        p = st.Decide(new List<CraftRow> { Cont(key) }, At(3149.9f, "wait", 4.8f, countless: true), P);
        Program.Check(!p.Completed && !p.Blocked && p.Rule == CraftScriptState.CookLookAgainRule, "fix-1: cook wait, the pot cooks, no wait row in this build → looked at again, not '요리가 끝남': " + p.Rule + " " + p.CompletedWhy);
        p = st.Decide(new List<CraftRow> { R("", "life_nav:1:open", "life_nav") }, At(3155.0f, "wait", -1f, countless: true), P);
        Program.Check(p.Completed && p.CompletedWhy.StartsWith("기다림 끝"), "fix-1: cook wait, the dish done (nothing cooks) → done as before: " + p.CompletedWhy);
        // a pot that does not cook keeps the blocked words it had (nothing to take nor to wait for)
        p = new CraftScriptState(1).Decide(stale, At(10f, "take", -1f), P);
        Program.Check(p.Blocked && p.BlockedWhy.StartsWith("꺼낼 요리도 기다릴 요리도 없음"), "fix-1: nothing cooks, no row → blocked at once as before: " + p.BlockedWhy);
        // a put step never waits nor looks again for a cooking pot
        p = new CraftScriptState(1).Decide(stale, At(10f, "put", 5f), P);
        Program.Check(p.Blocked && p.BlockedWhy.StartsWith("넣기 후보 없음"), "fix-1: cook put beside a cooking pot → blocked as before (no look again): " + p.BlockedWhy);
        // another member sending into a shared pot defers across repeated checks without hitting CookLookAgainMax or completing early
        st = new CraftScriptState(1); st.ByRule[CraftScriptState.CookWaitRule] = 1;
        bool allPutWait = true;
        for (int i = 0; i < 4; i++)
        {
            var fw = At(20f + 2f * i, "wait", -1f, countless: true); fw.CookPuttingWait = true;
            p = st.Decide(new List<CraftRow>(), fw, P);
            if (p.Blocked || p.Completed || p.Rule != CraftScriptState.CookPuttingWaitRule || st.CookLookAgain != 0) allPutWait = false;
        }
        Program.Check(allPutWait, "shared pot putting wait: defers across 4 checks without Stalled, early completion, or burning CookLookAgain");
        // the wiring: the wait skill's key is its row's key (so the continue row of a build begun while it runs has that key)
        string actions = Src("AIActions.cs");
        Program.Check(actions.Contains("[\"cookwait\"] = new AIAction { Make = c => new WaitSkill(c.waitSeconds) { Key = c.key }"),
            "fix-1 wiring: the cook wait skill runs under its row's key");
        CookLive14fLoad();
    }

    // 요리·물뿌리개 시험 보강 (2026-11-17, fix-1-review.md M1): fix-1's own change — CraftScriptLoad keeps the cook step's loaded row
    // beside the continue row of the same key, and CraftScriptPick does not count that continue row as loaded — run as the brain
    // file has it (cut from AIBrain.CraftScript.cs into obj/srccut.g.cs by srccut/SrcCut.cs, on the stubs of SrcCutStubs.cs), then
    // the rows it gives picked as above. Before (a source string only) a reshaped line failed and the same drop made elsewhere
    // in the load passed; now what is checked is the rows the load leaves.
    static void CookLive14fLoad()
    {
        Program.Check(SrcCut.CraftScriptCut.Missing == null, "fix-1 load: the load tail and the Loaded flag are cut from AIBrain.CraftScript.cs: " + SrcCut.CraftScriptCut.Missing);
        if (SrcCut.CraftScriptCut.Missing != null) return;
        const string key = "cookwait:33141:51";
        SrcCut.AICandidate C(string kind, string k) => new SrcCut.AICandidate { kind = kind, key = k };
        // the step's rows (AICook.ScriptRows: the wait row) loaded into a build; returns the build's rows and the loaded keys
        (List<SrcCut.AICandidate> cands, HashSet<string> loaded) Load(GoalKind step, SrcCut.AICandidate[] build, params SrcCut.AICandidate[] add)
        {
            var cands = new List<SrcCut.AICandidate>(build); var loaded = new HashSet<string>(StringComparer.Ordinal);
            SrcCut.CraftScriptCut.LoadTail(new SrcCut.GoalSlot { kind = step }, new List<SrcCut.AICandidate>(add), cands, loaded);
            return (cands, loaded);
        }
        string Shown(List<SrcCut.AICandidate> cands, HashSet<string> loaded) => string.Join(" | ", cands.Select(c => c + (SrcCut.CraftScriptCut.RowLoaded(c, loaded) ? " (loaded)" : "")));
        // cw-a t=3128.7: the heartbeat's build begun while the 5 s wait still ran (its continue row under the wait's key)
        var (cands, loaded) = Load(GoalKind.Cook, new[] { C("continue", key), C("life_nav", "life_nav:1:open") }, C("cookwait", key));
        int nLoaded = cands.Count(c => SrcCut.CraftScriptCut.RowLoaded(c, loaded));
        Program.Check(cands.Count == 3 && cands[2].kind == "cookwait" && cands[2].key == key && nLoaded == 1 && SrcCut.CraftScriptCut.RowLoaded(cands[2], loaded) && !SrcCut.CraftScriptCut.RowLoaded(cands[0], loaded),
            "fix-1 load (cw-a t=3128.7): a cook step's wait row is loaded beside the continue row of its key (loaded=1, the continue row not counted): " + Shown(cands, loaded));
        // … and those rows, as CraftScriptPick turns them into CraftRows (CraftRoleOf: cookwait → CookWait), picked when the wait is over
        CraftFacts At(float t, float left, string running = "")
        {
            var x = F(GoalKind.Cook, t, "take", running: running); x.SmeltLeft = left;
            x.CookNote = "솥 CookingPot (-80,35) 1.2칸: 입력 [Mushroom 3, Mushroom 3], 출력 빈 칸, 요리 중(이번 접시 5초 남음). 가방 재료 없음"; return x;
        }
        var rows = cands.Select(c => new CraftRow { Kind = c.kind, Key = c.key, ExKey = c.key, Role = c.kind == "cookwait" ? CraftRole.CookWait : "", Loaded = SrcCut.CraftScriptCut.RowLoaded(c, loaded) }).ToList();
        var st = new CraftScriptState(1);
        st.Decide(new List<CraftRow> { R(CraftRole.CookWait, key, "cookwait") }, At(3123.6f, 10f), P);
        var p = st.Decide(rows, At(3128.7f, 5f), P);
        Program.Check(!p.Blocked && !p.Completed && p.Index == 2 && K(rows, p) == key && p.Rule == CraftScriptState.CookWaitRule && st.CookLookAgain == 0,
            $"fix-1 load → pick (cw-a t=3128.7): the loaded build, the wait over at the pick → the wait row again (not '요리중다시봄', not blocked): {p.Rule} {K(rows, p)} {p.BlockedWhy}");
        // the count-less wait step (cw-a t=3149.7): the same load
        (cands, loaded) = Load(GoalKind.Cook, new[] { C("continue", key) }, C("cookwait", key));
        Program.Check(cands.Count == 2 && cands[1].kind == "cookwait" && SrcCut.CraftScriptCut.RowLoaded(cands[1], loaded), "fix-1 load (cw-a t=3149.7): cook wait, only the continue row in the build → the wait row loaded beside it: " + Shown(cands, loaded));
        // a row already in the build under that key (the ordinary build's own wait row, where given) is not loaded twice
        (cands, loaded) = Load(GoalKind.Cook, new[] { C("continue", key), C("cookwait", key) }, C("cookwait", key));
        Program.Check(cands.Count == 2 && cands.Count(c => SrcCut.CraftScriptCut.RowLoaded(c, loaded)) == 0, "fix-1 load: cook, the wait row already in the build (where given) → not loaded again: " + Shown(cands, loaded));
        // other steps as before: a continue row of the same key keeps the loaded row out (give, store)
        (cands, loaded) = Load(GoalKind.Give, new[] { C("continue", "give:Torch:2") }, C("give", "give:Torch:2"));
        var (cands2, loaded2) = Load(GoalKind.Store, new[] { C("continue", "chest:open:3") }, C("chest", "chest:open:3"));
        Program.Check(cands.Count == 1 && loaded.Count == 0 && cands2.Count == 1 && loaded2.Count == 0,
            "fix-1 load: give / store, a continue row of the same key → the row is not loaded (as before fix-1): " + Shown(cands, loaded) + " / " + Shown(cands2, loaded2));
        (cands, loaded) = Load(GoalKind.Give, new[] { C("continue", "give:Torch:2") }, C("give", "give:Torch:3"));
        Program.Check(cands.Count == 2 && SrcCut.CraftScriptCut.RowLoaded(cands[1], loaded) && !SrcCut.CraftScriptCut.RowLoaded(cands[0], loaded), "fix-1 load: give, a row of another key → loaded: " + Shown(cands, loaded));
    }

    static void FacilityAccess()
    {
        CraftPick Fail(GoalKind step, string mode, string role, bool walk, bool named = true, bool changed = false)
        {
            var state = new CraftScriptState(3);
            var row = R(role, "chosen"); row.NamedFacility = named;
            var rows = new List<CraftRow> { row };
            var first = state.Decide(rows, F(step, 0, mode), P);
            Program.Check(first.Index == 0 && !first.FacilityAccess, "no act at selection " + role);
            state.NoteEnd("chosen", 1, "reason", false, 1, P, walkFailure: walk);
            return state.Decide(rows, F(step, 2, mode, stepKey: changed ? "s2" : "s1"), P);
        }
        foreach (var entry in new[] {
            (GoalKind.Craft, "", CraftRole.Exact), (GoalKind.Cook, "put", CraftRole.CookPut),
            (GoalKind.Cook, "take", CraftRole.CookTake), (GoalKind.Smelt, "put", CraftRole.SmeltPut),
            (GoalKind.Smelt, "take", CraftRole.SmeltTake) })
        {
            var (kind, mode, role) = entry;
            var walk = Fail(kind, mode, role, true);
            var use = Fail(kind, mode, role, false);
            Program.Check(walk.Blocked && walk.FacilityAccess && walk.WorkWay.id == 0 && walk.BlockedWhy == use.BlockedWhy
                && !use.FacilityAccess && !Fail(kind, mode, role, true, false).FacilityAccess
                && !Fail(kind, mode, role, true, changed: true).FacilityAccess, "walk vs use, binding and unchanged report " + role);
        }
        Program.Check(Fail(GoalKind.Craft, "", CraftRole.CheckWalk, false).FacilityAccess
            && Fail(GoalKind.Cook, "put", CraftRole.CookWalk, false).FacilityAccess
            && Fail(GoalKind.Smelt, "take", CraftRole.StationWalk, false).FacilityAccess,
            "selected side walks carry the facility, not the stand");
        var near = R(CraftRole.StationNear, "dig:1,0"); near.NamedFacility = true;
        var wait = R(CraftRole.SmeltWait, "wait:1"); wait.Dist = 10;
        var stateNear = new CraftScriptState(1);
        var options = new List<CraftRow> { near, wait };
        var pick = stateNear.Decide(options, F(GoalKind.Smelt, 0, "take"), P);
        stateNear.NoteEnd(near.Key, 1, "reason", false, 1, P);
        var blockedNear = stateNear.Decide(new List<CraftRow> { near }, F(GoalKind.Smelt, 2, "take"), P);
        Program.Check(pick.Index == 0 && blockedNear.Blocked && !blockedNear.FacilityAccess && blockedNear.WorkWay == default,
            "station near walk failed and waiting disappeared: final block without facility access failure");
        var resumed = stateNear.Decide(options, F(GoalKind.Smelt, 2, "take"), P);
        Program.Check(pick.Index == 0 && resumed.Index == 1 && !resumed.FacilityAccess, "near walk failure falls back to waiting");
        var prep = F(GoalKind.Craft, 1); prep.CraftNoWay = true;
        Program.Check(new CraftScriptState(1).Decide(new List<CraftRow>(), prep, P).FacilityAccess, "pinned recipe with no route");
        prep.MaterialShort = true;
        Program.Check(!new CraftScriptState(1).Decide(new List<CraftRow>(), prep, P).FacilityAccess, "shortage wins over route");

        foreach (var chestStep in new[] { GoalKind.Store, GoalKind.Take })
        {
            var errNoWay = F(chestStep, 1); errNoWay.ErrandFailed = true; errNoWay.ChestNoWay = true;
            errNoWay.ChestFailure = ChestBlock.FromErrand(ErrandFailKind.WalkBlocked, "가지 못함");
            var pErrNoWay = new CraftScriptState(1).Decide(new List<CraftRow>(), errNoWay, P);
            Program.Check(pErrNoWay.Blocked && pErrNoWay.FacilityAccess && pErrNoWay.MoveBlocked && pErrNoWay.WorkWay == default,
                "chest errand WalkBlocked sets FacilityAccess: " + chestStep);

            var errOther = F(chestStep, 1); errOther.ErrandFailed = true;
            errOther.ChestFailure = ChestBlock.FromErrand(chestStep == GoalKind.Store ? ErrandFailKind.ChestFull : ErrandFailKind.MissingItem, "품목 부족 또는 가득 참");
            var pErrOther = new CraftScriptState(1).Decide(new List<CraftRow>(), errOther, P);
            Program.Check(pErrOther.Blocked && !pErrOther.FacilityAccess && !pErrOther.MoveBlocked,
                "chest errand non-walk failure leaves FacilityAccess false: " + chestStep);

            var noCandNoWay = F(chestStep, 1); noCandNoWay.ChestNoWay = true;
            noCandNoWay.ChestFailure = new ChestBlock(StepWhy.ChestNoWay, "가는 길 없음", true);
            var pNoCandNoWay = new CraftScriptState(1).Decide(new List<CraftRow>(), noCandNoWay, P);
            Program.Check(pNoCandNoWay.Blocked && pNoCandNoWay.FacilityAccess && pNoCandNoWay.MoveBlocked && pNoCandNoWay.WorkWay == default,
                "chest no-candidate route failure sets FacilityAccess: " + chestStep);

            var noCandFull = F(chestStep, 1);
            noCandFull.ChestFailure = new ChestBlock(chestStep == GoalKind.Store ? StepWhy.NoChestRoom : StepWhy.BagNoRoom, "빈 칸 없음");
            var pNoCandFull = new CraftScriptState(1).Decide(new List<CraftRow>(), noCandFull, P);
            Program.Check(pNoCandFull.Blocked && !pNoCandFull.FacilityAccess && pNoCandFull.BlockedKind == noCandFull.ChestFailure.Kind,
                "chest no-candidate full leaves FacilityAccess false: " + chestStep);

            var missing = F(chestStep, 1); missing.ChestNoWay = true;
            var fallback = new CraftScriptState(1).Decide(new List<CraftRow>(), missing, P);
            Program.Check(fallback.BlockedKind == StepWhy.ChestUnknown && !fallback.MoveBlocked && !fallback.FacilityAccess,
                "no candidate diagnosis yields an unknown reason even with a named access flag: " + chestStep);
        }
    }

    static void Craft()
    {
        // 2-1 1: the exact craft
        var rows = new List<CraftRow> { R("", "gather:mine:1,1|mine:2,1", "gather_group"), R(CraftRole.CheckWalk, "walk:anvil"), R(CraftRole.Exact, "craft:CopperSword") };
        var p = new CraftScriptState(1).Decide(rows, F(GoalKind.Craft, 0), P);
        Program.Check(K(rows, p) == "craft:CopperSword" && p.Rule == "C1-정확제작", "craft: the exact craft first: " + K(rows, p));
        // 2-1 2: short for sure → blocked (user play 828.2: CopperBar 2/5, the walk '모루로 가서 확인' was picked 3 times instead)
        rows = new List<CraftRow> { R("", "dig:2,-22", "dig"), R(CraftRole.CheckWalk, "walk:anvil"), R("", "travel:area:1:0,3", "explore") };
        var f = F(GoalKind.Craft, 0); f.MaterialShort = true; f.ShortText = "CopperBar 2/5(가방 2, 모루 곁 상자 0)";
        p = new CraftScriptState(1).Decide(rows, f, P);
        Program.Check(p.Blocked && p.Index < 0 && p.BlockedWhy.Contains("CopperBar 2/5") && p.Rule == "C-막힘", "craft: short for sure (bag + the known chests beside the station) → blocked, not the walk to the anvil nor ore digging: " + p.BlockedWhy);
        // … unless a chest beside the station was never read: go and look
        f.ChestUnknown = true;
        p = new CraftScriptState(1).Decide(rows, f, P);
        Program.Check(K(rows, p) == "walk:anvil" && p.Rule == "C3-제작대로", "craft: short but a chest beside the station is unknown → the walk to look (2-1 2 예외)");
        // 2-1 3 / 4 / 5
        rows = new List<CraftRow> { R(CraftRole.StationWalk, "walk:remembered") };
        Program.Check(K(rows, new CraftScriptState(1).Decide(rows, F(GoalKind.Craft, 0), P)) == "walk:remembered", "craft: the remembered station walk when the materials are enough");
        rows = new List<CraftRow> { R(CraftRole.PlaceStation, "place:Anvil@1,0", score: 2f), R(CraftRole.PlaceStation, "place:Anvil@2,0", score: 5f) };
        p = new CraftScriptState(1).Decide(rows, F(GoalKind.Craft, 0), P);
        Program.Check(K(rows, p) == "place:Anvil@2,0" && p.Rule == "C4-제작대놓기", "craft: the station in the bag → the place row of the best score");
        rows = new List<CraftRow> { R("", "gather:mine:1,1", "gather_group"), R("", "travel:x", "explore") };
        p = new CraftScriptState(1).Decide(rows, F(GoalKind.Craft, 0), P);
        Program.Check(p.Blocked, "craft: only gathering / exploring rows → blocked (the rules never pick them in a ① step)");
    }

    static void Smelt()
    {
        var rows = new List<CraftRow> { R(CraftRole.SmeltPut, "smelt:put:1"), R(CraftRole.SmeltTake, "smelt:take:1"), R(CraftRole.SmeltWait, "smeltwait:1") }; string last = "";
        Program.Check(K(rows, new CraftScriptState(1).Decide(rows, F(GoalKind.Smelt, 0, "put"), P)) == "smelt:put:1", "smelt put: the put row");
        var f = F(GoalKind.Smelt, 0, "take"); f.SmeltBusy = true; f.SmeltLeft = 40f;
        var st = new CraftScriptState(1);
        var p = st.Decide(rows, f, P);
        Program.Check(K(rows, p) == "smeltwait:1" && p.Rule == "C2-곁에서기다림", "smelt take: processing → wait beside the station");
        f = F(GoalKind.Smelt, 9, "take"); f.SmeltOutput = true;
        p = new CraftScriptState(1).Decide(rows, f, P);
        Program.Check(K(rows, p) == "smelt:take:1", "smelt take: an output → take it");
        // the wait is never cut by a clock (39.7 s without a bag gain in user play 1 were right): only the stall verdict blocks
        st = new CraftScriptState(1);
        for (int t = 0; t <= 200; t += 8) { f = F(GoalKind.Smelt, t, "take", running: st.CommitRunKey); f.SmeltBusy = true; f.SmeltLeft = 300 - t; rows.Add(Cont(st.CommitRunKey)); p = st.Decide(rows, f, P); last = K(rows, p); rows.RemoveAt(rows.Count - 1); }
        Program.Check(!p.Blocked && st.StallSteps == 0, "smelt take: 200 s of waiting with the time left going down is never a stall");
        f = F(GoalKind.Smelt, 300, "take"); f.SmeltStalled = true; f.SmeltAlertAt = 250f; f.SmeltBusy = true;
        p = new CraftScriptState(1).Decide(rows, f, P);
        Program.Check(!p.Blocked, "smelt take: stalled, 50 s after the alert → still waits");
        f.Now = 311f;
        p = new CraftScriptState(1).Decide(rows, f, P);
        Program.Check(p.Blocked && p.BlockedWhy.Contains("꺼내기 정체"), "smelt take: stalled 60 s after the alert (a keep answer) → blocked (2-2, 검수 C1): " + p.BlockedWhy);
        SmeltTakeLive14g();
    }

    // smelttake (base14g 실기 결함 3, smelt-take-cause.md 3절 · 4절): a take step blocked '꺼낼 것도 기다릴 가공도 없음' while its own ore
    // still smelted (C: the same step set again over a running wait) or with the real why dropped (A: the bag full, B: the way failed / none).
    static void SmeltTakeLive14g()
    {
        const string key = "smeltwait:30433:129", take = "smelt:take:30433:129:3";
        var wait = R(CraftRole.SmeltWait, key, "smeltwait");
        CraftFacts At(float t, string running = "", string stepKey = "22:take", bool busy = true, bool output = false, string why = "")
        {
            var x = F(GoalKind.Smelt, t, "take", running: running, stepKey: stepKey); x.SmeltBusy = busy; x.SmeltOutput = output; x.SmeltLeft = busy ? 21f : -1f; x.SmeltWhy = why; return x;
        }
        // C — K3 t=1455.1 #82 (rev 22): the wait beside the furnace starts; t=1458.0 the same step set again (rev 23: a new state,
        // its commit empty); #83 t=1458.2 the build holds that wait's continue row and its own row under the running key
        var st22 = new CraftScriptState(1);
        var p = st22.Decide(new List<CraftRow> { wait, R("", "travel:x", "explore") }, At(1455.1f), P);
        Program.Check(p.Rule == "C2-곁에서기다림" && st22.CommitRunKey == key, "smelttake C: K3 #82 — the wait beside the furnace (rev 22): " + p.Rule);
        var rows = new List<CraftRow> { Cont(key), wait, R("", "travel:x", "explore") };
        var st = new CraftScriptState(2);
        p = st.Decide(rows, At(1458.2f, key, "23:take"), P);
        Program.Check(!p.Blocked && p.Index == 0 && p.Rule == "C-하던일계속" && p.Tier == CraftRole.SmeltWait && st.CommitRunKey == key && st.CommitCat == CraftScriptState.CatStep
            && p.Why == $"도는 기다림({key})을 이어 감",   // 검수 하-2: only what the rule checked (no 'same words set again')
            $"smelttake C (K3 #83 t=1458.2): rev 23 over the running wait of rev 22 → the wait goes on, not blocked: {p.Rule} {p.Why} {p.BlockedWhy}");
        p = st.Decide(rows, At(1460.0f, key, "23:take"), P);
        Program.Check(!p.Blocked && p.Index == 0 && p.Rule == "C-하던일계속" && p.Why.StartsWith("하던 일(" + key), "smelttake C: the next look holds it as its own (own commit): " + p.Why);
        st.NoteEnd(key, 0, "", false, 1476.0f, P);
        p = st.Decide(new List<CraftRow> { wait }, At(1476.1f, "", "23:take"), P);
        Program.Check(K(new List<CraftRow> { wait }, p) == key && p.Rule == "C2-곁에서기다림", "smelttake C: that wait ended, the furnace still smelts → the wait row again: " + p.Rule);
        // … the output there (mine) goes first, as before
        p = new CraftScriptState(2).Decide(new List<CraftRow> { Cont(key), wait, R(CraftRole.SmeltTake, take, "smelt") }, At(1458.2f, key, "23:take", output: true), P);
        Program.Check(p.Rule == "C2-꺼내기" && p.Index == 2, "smelttake C: an output to take beside the running wait → C2-꺼내기 first: " + p.Rule);
        // … a running skill that is no smelt wait of this step is no hold (blocked as before)
        p = new CraftScriptState(2).Decide(new List<CraftRow> { Cont("dig:-82,34"), R("", "travel:x", "explore") }, At(1458.2f, "dig:-82,34", "23:take", busy: false), P);
        Program.Check(p.Blocked && p.BlockedWhy == "꺼낼 것도 기다릴 가공도 없음", "smelttake C: another running skill (no wait row under its key) → blocked as before: " + p.Rule + " " + p.BlockedWhy);

        // A — O 판 0 t=5270.7 #1734: beside the furnace, its output CopperBar 13 mine, the bag with no free slot (no take row, no wait row)
        const string bagWhy = "가방에 CopperBar을(를) 받을 자리 없음";
        p = new CraftScriptState(1).Decide(new List<CraftRow> { R("", "travel:x", "explore") }, At(5270.7f, busy: false, why: bagWhy), P);
        Program.Check(p.Blocked && p.BlockedWhy == "꺼낼 것도 기다릴 가공도 없음: " + bagWhy, "smelttake A (O 판 0 t=5270.7): the bag full → still blocked, with the why the build had: " + p.BlockedWhy);
        // B — L8 t=4157.9 #941: the furnace out of view and no way to it (no walk row; AISmelt's why)
        const string wayWhy = "station:Furnace@-81,33로 갈 길 없음(아는 길 없음)";
        p = new CraftScriptState(1).Decide(new List<CraftRow>(), At(4157.9f, busy: false, why: wayWhy), P);
        Program.Check(p.Blocked && p.BlockedWhy == "꺼낼 것도 기다릴 가공도 없음: " + wayWhy, "smelttake B (L8 t=4157.9): no way to the station → blocked with that why: " + p.BlockedWhy);
        // B — L8 t=4119.5 #922 → #923: the walk to the furnace failed (no way) and is left out → blocked, saying the walk is left out and why
        var walk = new List<CraftRow> { R(CraftRole.StationWalk, "dig:-82,34", "dig") };
        st = new CraftScriptState(1);
        p = st.Decide(walk, At(4110.0f, busy: false), P);
        Program.Check(p.Rule == "C2-시설로", "smelttake B: the furnace out of view → the walk to it: " + p.Rule);
        st.NoteEnd(st.CommitRunKey, 1, "파들어가기 FAILED: 길 없음", false, 4119.4f, P);
        p = st.Decide(walk, At(4119.5f, busy: false), P);
        Program.Check(p.Blocked && p.BlockedWhy.StartsWith("꺼낼 것도 기다릴 가공도 없음: 시설 곁 자리 (-82,34)로 가기를 잠시 뺌(실패: 파들어가기 FAILED: 길 없음 — ") && p.BlockedWhy.EndsWith("초 뒤 다시 고름)") && !p.BlockedWhy.Contains("dig:"),
            "smelttake B (L8 t=4119.5 #923): the failed walk left out → blocked with its why: " + p.BlockedWhy);
        // the build's why goes first (it is this look's); none and nothing left out → the words as before; a put step's words as before
        p = st.Decide(walk, At(4119.6f, busy: false, why: wayWhy), P);
        Program.Check(p.Blocked && p.BlockedWhy == "꺼낼 것도 기다릴 가공도 없음: " + wayWhy, "smelttake B: the build's why before the left-out walk: " + p.BlockedWhy);
        p = new CraftScriptState(1).Decide(new List<CraftRow>(), At(10f, busy: false), P);
        Program.Check(p.Blocked && p.BlockedWhy == "꺼낼 것도 기다릴 가공도 없음", "smelttake: no why → the words as before: " + p.BlockedWhy);
        var put = F(GoalKind.Smelt, 10f, "put"); put.SmeltWhy = "재료 CopperOre 부족";
        p = new CraftScriptState(1).Decide(new List<CraftRow>(), put, P);
        Program.Check(p.Blocked && p.BlockedWhy == "넣기 후보 없음: 재료 CopperOre 부족", "smeltput: a put step propagates SmeltWhy when present: " + p.BlockedWhy);
        var putEmpty = F(GoalKind.Smelt, 10f, "put");
        p = new CraftScriptState(1).Decide(new List<CraftRow>(), putEmpty, P);
        Program.Check(p.Blocked && p.BlockedWhy == "넣기 후보 없음", "smeltput: no why keeps base wording: " + p.BlockedWhy);

        string cs = Src("AIBrain.CraftScript.cs").Replace("\r\n", "\n"), sm = Src("AISmelt.cs").Replace("\r\n", "\n");
        int smeltFacts = cs.IndexOf("if (Goal.kind == GoalKind.Smelt)\n        {\n            f.SmeltOutput", StringComparison.Ordinal), cookFacts = cs.IndexOf("if (Goal.kind == GoalKind.Cook)\n        {", StringComparison.Ordinal);
        int whyAt = cs.IndexOf("f.SmeltWhy = AISmelt.ScriptWhy;", StringComparison.Ordinal);
        Program.Check(smeltFacts > 0 && whyAt > smeltFacts && whyAt < cookFacts && whyAt < cs.IndexOf("var d = st.Decide(rows, f, P);", StringComparison.Ordinal),
            "smelttake wiring: the smelt facts copy AISmelt.ScriptWhy for both put and take before the pick");
        Program.Check(sm.Contains("internal static string ScriptWhy => S.whyEmpty ? \"\" : S.why ?? \"\";") && sm.Contains("s.why = \"\"; s.whyEmpty = false;")
            && sm.Contains("string noRow = AISmeltRules.TakeNoRowWhy(output, v.OutputItem == output && v.OutputN > 0, bagRoom, ts != null && ts.On, ts?.OutN ?? 0, ts?.Takeable ?? 0, ts?.Note ?? \"\", out bool emptyWhy);")
            && sm.Contains("if (noRow != null) { s.why = noRow; s.whyEmpty = emptyWhy; }") && !sm.Contains("bagRoom <= 0) s.why = $\"가방에"),
            "smelttake wiring: ScriptWhy is the build's why (the bag's room, the way …), not the empty take's share note; the no-row why is AISmeltRules.TakeNoRowWhy's");
        SmeltTakeNoRowWhy();
    }

    // 검수 중-1 (smelt-take-review.md): an empty take (nothing here mine) with the bag full said the bag's why ('가방을 비우거나(store)')
    // — Takeable is counted by the shares, not the bag, so a bag emptied takes nothing. The no-row why (AISmeltRules.TakeNoRowWhy, what
    // AISmelt.Candidates sets) through ScriptWhy (empty → "") into the ① take's block words.
    static void SmeltTakeNoRowWhy()
    {
        const string note = "이 시설의 CopperBar은(는) 남이 넣은 것의 결과 20 — 내가 꺼낼 수 있는 수 지금 0·나올 것 0";
        const string bag = "가방에 CopperBar을(를) 받을 자리 없음";
        string clear = AISmeltRules.ClearLabel("CopperBar", 2, "출력 칸", "Furnace", "다른 재료");
        Program.Check(clear.Contains("기지 공용 자원") && !clear.Contains("store"), "smelt clear retains the shared ownership fact without a storage suggestion");
        string Block(string why, bool empty)
        {
            var f = F(GoalKind.Smelt, 7868f, "take"); f.SmeltWhy = empty ? "" : why ?? "";   // AISmelt.ScriptWhy
            var d = new CraftScriptState(1).Decide(new List<CraftRow> { R("", "travel:x", "explore") }, f, P);
            return d.Blocked ? d.BlockedWhy : "not blocked: " + d.Rule;
        }
        // O 판 D Claude #2473 (t=7868.0): output 20 all another's, the bag full → the empty take's note (empty), never the bag's words
        string w = AISmeltRules.TakeNoRowWhy("CopperBar", true, 0, true, 20, 0, note, out bool e);
        Program.Check(w == note && e && Block(w, e) == "꺼낼 것도 기다릴 가공도 없음", "smelttake 중-1: an empty take with the bag full → the share note as the empty take's (the ① words as before, R5 says it): " + w + " | " + Block(w, e));
        // … the bag with room: the same
        w = AISmeltRules.TakeNoRowWhy("CopperBar", true, 5, true, 20, 0, note, out e);
        Program.Check(w == note && e && Block(w, e) == "꺼낼 것도 기다릴 가공도 없음", "smelttake 중-1: an empty take, the bag with room → the same");
        // O 판 D Gemini #2476 / O 판 0 #1734: mine 20 there, the bag full → the bag's words
        w = AISmeltRules.TakeNoRowWhy("CopperBar", true, 0, true, 20, 20, "", out e);
        Program.Check(w == bag && !e && Block(w, e) == "꺼낼 것도 기다릴 가공도 없음: " + bag, "smelttake 중-1: mine there and the bag full → the bag's why alone: " + Block(w, e));
        // no TakeShare → the bag's words as before; nothing there → none
        w = AISmeltRules.TakeNoRowWhy("CopperBar", true, 0, false, 0, 0, "", out e);
        Program.Check(w == bag && !e, "smelttake 중-1: no share and the bag full → the bag's words as before");
        w = AISmeltRules.TakeNoRowWhy("CopperBar", false, 0, true, 0, 0, "", out e);
        Program.Check(w == null && !e, "smelttake 중-1: nothing in the output → no why from here (as before)");
    }

    static void Place()
    {
        var rows = new List<CraftRow> { R(CraftRole.PlaceTile, "place:Torch@1,0", score: 1f), R(CraftRole.PlaceTile, "place:Torch@2,0", score: 9f), R(CraftRole.PlaceTile, "place:Torch@3,0", score: 5f), R(CraftRole.PlaceTile, "place:Torch@4,0", score: 4f) };
        var st = new CraftScriptState(1);
        var p = st.Decide(rows, F(GoalKind.Place, 0), P);
        Program.Check(K(rows, p) == "place:Torch@2,0", "place: the best-scored tile");
        var seen = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            seen.Add(K(rows, p));
            st.NoteEnd(st.CommitRunKey, 1, "칸 탓: 놓을 수 없음", true, i + 0.5f, P);
            p = st.Decide(rows, F(GoalKind.Place, i + 1), P);
        }
        Program.Check(string.Join(",", seen) == "place:Torch@2,0,place:Torch@3,0,place:Torch@4,0" && p.Blocked && p.BlockedWhy.Contains("3곳"),
            "place: a tile failed for the tile's sake is left out and the next tile tried; 3 in a row → blocked: " + string.Join(",", seen) + " / " + p.BlockedWhy);
        st = new CraftScriptState(1); p = st.Decide(rows, F(GoalKind.Place, 0), P);
        st.NoteEnd(st.CommitRunKey, 1, "칸 탓", true, 0.5f, P); p = st.Decide(rows, F(GoalKind.Place, 1), P);
        st.NoteEnd(st.CommitRunKey, 0, "", false, 1.5f, P);
        Program.Check(st.PlaceFails == 0, "place: a placed tile ends the run of tile failures");
    }

    static void Chest()
    {
        var observed = new ChestBlocks();
        observed.Note(2, 1, "Wood", 8, 0, 42, false, new ChestBlock(StepWhy.ShareShort, "내 몫 부족"));
        observed.Note(2, 1, "Wood", 4, 3, 0, true, new ChestBlock(StepWhy.BagNoRoom, "가방 공간 부족"));
        observed.Note(2, 1, "Wood", 8, 0, 43, false, new ChestBlock(StepWhy.ShareShort, "내 몫 부족"));
        observed.Note(7, 1, "Wood", 5, 0, 44, false, new ChestBlock(StepWhy.ShareShort, "내 몫 부족"));
        var summary = observed.Summary(false, "상자", 100);
        Program.Check(summary.Kind == StepWhy.BagNoRoom && summary.Words.Contains("재고 9개") && summary.Words.Contains("내 몫 3개")
            && summary.Words.Contains("(7,1)") && !summary.MoveBlocked, "chest observations count a visible chest once and keep the furthest failure");
        var unknown = new ChestBlocks();
        unknown.Note(1, 1, "Wood", 0, 0, 23, false, new ChestBlock(StepWhy.NotInChest, "확인한 품목 없음"));
        unknown.Note(2, 1, "Wood", -1, -1, 0, false, ChestBlock.Unknown());
        Program.Check(unknown.Summary(false, "상자", 100).Kind == StepWhy.ChestUnknown, "an unread chest rules out a global stockout");
        foreach (var (kind, cls) in new[] { (ErrandFailKind.BagNoRoom, "bag_no_room"), (ErrandFailKind.ShareShort, "share_short"),
            (ErrandFailKind.WalkBlocked, "chest_no_way"), (ErrandFailKind.Other, "chest_unknown"), (ErrandFailKind.MissingItem, "no_source"),
            (ErrandFailKind.ChestFull, "no_place"), (ErrandFailKind.NoItem, "no_item") })
        {
            var failure = ChestBlock.FromErrand(kind, "사유");
            var f = F(GoalKind.Take, 0); f.ChestFailure = failure; f.TakeMoved = 2; f.TakeCount = 5;
            var blocked = new CraftScriptState(1).Decide(new List<CraftRow>(), f, P);
            var start = AIStepResult.Decide(new StepEndIn { Path = StepPath.CannotStart, GoalDo = "store", Why = failure.Kind, MoveBlocked = failure.MoveBlocked });
            Program.Check(blocked.Blocked && blocked.BlockedWhy.Contains("나머지 3개") && AIStepResult.ClsOf(blocked.BlockedKind) == cls &&
                start.Cls == cls && start.MoveBlocked == (kind == ErrandFailKind.WalkBlocked), $"candidate and pre-start block share class {cls}");
        }
        var rows = new List<CraftRow> { R(CraftRole.Chest, "chest:take:1,1") };
        var p = new CraftScriptState(1).Decide(rows, F(GoalKind.Take, 0), P);
        Program.Check(K(rows, p) == "chest:take:1,1" && p.Rule == "C6-상자심부름", "take: the chest errand first (the targeted chest's direct row or the loaded one)");
        rows = new List<CraftRow>();
        p = new CraftScriptState(1).Decide(rows, F(GoalKind.Take, 0), P);
        Program.Check(p.Blocked && p.BlockedKind == StepWhy.ChestUnknown, "take: no chest errand row → blocked at once (no chest is opened to look; the words say the scope)");
        rows = new List<CraftRow> { R(CraftRole.ChestPrep, "prep:chest") };
        Program.Check(K(rows, new CraftScriptState(1).Decide(rows, F(GoalKind.Store, 0), P)) == "prep:chest" && new CraftScriptState(1).Decide(rows, F(GoalKind.Take, 0), P).Blocked,
            "store: no chest → the chest preparation way; take never builds a chest (blocked)");
        // CS-1 (이동 재구축 3c-3): a chest errand of this goal failed — tried once: blocked though a chest row (another chest) is there, the
        // failure classification and words are from the attempted errand.
        rows = new List<CraftRow> { R(CraftRole.Chest, "chest:take:2,2"), R(CraftRole.ChestPrep, "prep:chest") };
        var ft = F(GoalKind.Take, 0); ft.ErrandFailed = true;
        var fs = F(GoalKind.Store, 0); fs.ErrandFailed = true;
        ft.ChestFailure = ChestBlock.FromErrand(ErrandFailKind.WalkBlocked, AIStockWords.TriedChestWords(1, 1, "Wood", false, "길 막힘", ErrandFailKind.WalkBlocked));
        fs.ChestFailure = ChestBlock.FromErrand(ErrandFailKind.ChestFull, AIStockWords.TriedChestWords(1, 1, "Wood", true, "빈 칸 없음", ErrandFailKind.ChestFull));
        var pt = new CraftScriptState(1).Decide(rows, ft, P); var ps = new CraftScriptState(1).Decide(rows, fs, P);
        var ok = new CraftScriptState(1).Decide(rows, F(GoalKind.Take, 0), P);
        Program.Check(pt.Blocked && pt.BlockedWhy == ft.ChestFailure.Words && pt.BlockedKind == StepWhy.ChestNoWay && pt.MoveBlocked && !pt.FacilityAccess
                      && ps.Blocked && ps.BlockedWhy == fs.ChestFailure.Words && ps.BlockedKind == StepWhy.NoChestRoom
                      && !ok.Blocked && ok.Rule == "C6-상자심부름",
            $"CS-1 a failed chest errand of this goal: tried once — blocked with the tried chest's words though another chest row stands ({pt.BlockedWhy}); not failed: the errand row as before");
    }

    static void Give()
    {
        var rows = new List<CraftRow> { R(CraftRole.Give, "give:CopperHelm:Luminous"), R(CraftRole.Drop, "drop:CopperHelm") };
        var f = F(GoalKind.Give, 0);
        Program.Check(K(rows, new CraftScriptState(1).Decide(rows, f, P)) == "give:CopperHelm:Luminous", "give: the recipient is in view → the give row");
        f.RecipientVisible = false;
        var p = new CraftScriptState(1).Decide(rows, f, P);
        Program.Check(p.Blocked && p.BlockedWhy.Contains("안 보임"), "give: the recipient out of view → blocked (no search: the plan's give-first handles it, 2-5 2)");
        f = F(GoalKind.Give, 0); f.InBag = false;
        Program.Check(new CraftScriptState(1).Decide(rows, f, P).Blocked, "give: the item not in the bag and not handed over → blocked (2-5 4)");
        Program.Check(K(rows, new CraftScriptState(1).Decide(rows, F(GoalKind.Drop, 0), P)) == "drop:CopperHelm", "drop: the drop row");
        GiveTrack();
    }

    static void GiveTrack()
    {
        CraftFacts TrackFacts(float now, bool visible = false, bool trackable = true, float rx = 25f, float ry = 0f,
            string running = "", string stepKey = "give-1", bool oneHit = false, string goneWhy = "")
        {
            var f = F(GoalKind.Give, now, running: running, stepKey: stepKey);
            f.X = 0f; f.Y = 0f;
            f.RecipientVisible = visible;
            f.RecipientTrackable = trackable;
            f.HasRecipientPos = true;
            f.RecipientX = rx; f.RecipientY = ry;
            f.RecipientOneHitEnemy = oneHit;
            f.RecipientGoneWhy = goneWhy;
            return f;
        }

        // 1) "follow:<id>" key match & C7-수령자추적 selection when !RecipientVisible && RecipientTrackable
        var appRow = R(CraftRole.GiveApproach, "follow:42", "follow");
        var giveRow = R(CraftRole.Give, "inventory:give:42", "inventory");
        var stPick = new CraftScriptState(11);
        var pApp = stPick.Decide(new List<CraftRow> { appRow, giveRow }, TrackFacts(0f), P);
        string csSrc = Src("AIBrain.CraftScript.cs");
        bool pickAndKeyOk = pApp.Index == 0 && pApp.Rule == "C7-수령자추적"
            && stPick.CommitRunKey == "follow:42" && stPick.CommitTier == CraftRole.GiveApproach
            && csSrc.Contains("if (k == \"follow\" && (_csLoaded.Contains(c.key ?? \"\") || c.progress)) return CraftRole.GiveApproach;");

        // 2) FollowSafetyRules.CheckTargetDanger (Unwinnable / Boss fled spots & OneHitEnemy) blocks before pick AND while running GiveApproach
        var memUnw = new AIWayMemory();
        memUnw.NoteFlight(24f, 0f, CombatFleeCause.Unwinnable, 0f, FightSpotParams.Default);
        var stUnw = new CraftScriptState(12) { Way = memUnw };
        var pUnwPre = stUnw.Decide(new List<CraftRow> { appRow }, TrackFacts(5f, rx: 25f, ry: 0f), P);

        var memBoss = new AIWayMemory();
        memBoss.NoteFlight(24f, 0f, CombatFleeCause.Boss, 0f, FightSpotParams.Default);
        var stBoss = new CraftScriptState(13) { Way = memBoss };
        var pBossPre = stBoss.Decide(new List<CraftRow> { appRow }, TrackFacts(5f, rx: 25f, ry: 0f), P);

        var oneHitRow = new CraftRow { Kind = "follow", Key = "follow:42", ExKey = "follow:42", Role = CraftRole.GiveApproach, OneHitEnemy = true };
        var pOneHitPre = new CraftScriptState(14).Decide(new List<CraftRow> { oneHitRow }, TrackFacts(5f), P);

        // Pre-guard while running GiveApproach (beats C-하던일계속)
        var memRun = new AIWayMemory();
        var stRunDanger = new CraftScriptState(15) { Way = memRun };
        var pRunStart = stRunDanger.Decide(new List<CraftRow> { appRow }, TrackFacts(0f, rx: 25f, ry: 0f), P);
        memRun.NoteFlight(24f, 0f, CombatFleeCause.Unwinnable, 2f, FightSpotParams.Default);
        var pRunBlocked = stRunDanger.Decide(new List<CraftRow> { Cont("follow:42"), appRow }, TrackFacts(3f, rx: 25f, ry: 0f, running: "follow:42"), P);
        bool dangerBlocksOk = pUnwPre.Blocked && pUnwPre.BlockedKind == StepWhy.NoRecipient && pUnwPre.BlockedWhy.Contains("치명 위협")
            && pBossPre.Blocked && pBossPre.BlockedKind == StepWhy.NoRecipient
            && pOneHitPre.Blocked && pOneHitPre.BlockedKind == StepWhy.NoRecipient
            && pRunStart.Rule == "C7-수령자추적"
            && pRunBlocked.Blocked && pRunBlocked.BlockedKind == StepWhy.NoRecipient && pRunBlocked.BlockedWhy.Contains("치명 위협");

        // 3) 45s cumulative GiveTrackElapsed across multiple runs, preserved across combat Away(), reset only on StepKey change
        var stBudget = new CraftScriptState(16);
        stBudget.Decide(new List<CraftRow> { appRow }, TrackFacts(0f, stepKey: "g-budget"), P);
        var pCont10 = stBudget.Decide(new List<CraftRow> { Cont("follow:42") }, TrackFacts(10f, running: "follow:42", stepKey: "g-budget"), P);
        stBudget.NoteEnd("follow:42", 0, "", false, 20f, P); // 20s accumulated
        stBudget.Away(); // combat interruption must NOT reset GiveTrackElapsed
        var pAfterAway = stBudget.Decide(new List<CraftRow> { appRow }, TrackFacts(40f, stepKey: "g-budget"), P);
        bool preservedAcrossAway = Math.Abs(stBudget.GiveTrackElapsed - 20f) < 1e-3f && pAfterAway.Rule == "C7-수령자추적";
        var pCont55 = stBudget.Decide(new List<CraftRow> { Cont("follow:42") }, TrackFacts(55f, running: "follow:42", stepKey: "g-budget"), P); // 20 + 15 = 35s
        float elapsedAt55 = stBudget.GiveTrackElapsed;
        var pOver65 = stBudget.Decide(new List<CraftRow> { Cont("follow:42") }, TrackFacts(65f, running: "follow:42", stepKey: "g-budget"), P); // 35 + 10 = 45s -> Block!
        var pNewStep = stBudget.Decide(new List<CraftRow> { appRow }, TrackFacts(66f, stepKey: "g-budget-2"), P);
        bool budgetOk = pCont10.Rule == "C-하던일계속" && preservedAcrossAway
            && pCont55.Rule == "C-하던일계속" && Math.Abs(elapsedAt55 - 35f) < 1e-3f
            && pOver65.Blocked && pOver65.BlockedKind == StepWhy.NoRecipient && pOver65.BlockedWhy.Contains("45초")
            && pNewStep.Rule == "C7-수령자추적" && Math.Abs(stBudget.GiveTrackElapsed) < 1e-3f;

        // 4) Pre-send sight-loss FailRest exemption bounded by GiveSightLostRetries and 45s budget
        var stSight = new CraftScriptState(17);
        var pGive1 = stSight.Decide(new List<CraftRow> { giveRow, appRow }, TrackFacts(0f, visible: true, trackable: false, stepKey: "g-sight"), P);
        stSight.NoteEnd(giveRow.Key, 1, "수령자 시야 이탈", false, 2f, P, preSendSightLost: true);
        bool exemptFirst = !stSight.Excluded(giveRow.Key, 3f) && stSight.GiveSightLost == 1;
        var pResumeApp = stSight.Decide(new List<CraftRow> { giveRow, appRow }, TrackFacts(3f, visible: false, trackable: true, stepKey: "g-sight"), P);
        stSight.NoteEnd("follow:42", 0, "", false, 6f, P);
        var pGiveAgain = stSight.Decide(new List<CraftRow> { giveRow, appRow }, TrackFacts(7f, visible: true, trackable: false, stepKey: "g-sight"), P);
        // Exhaust remaining GiveSightLostRetries (1..5), then 6th failure applies FailRest defer
        for (int i = 1; i < P.GiveSightLostRetries; i++)
        {
            stSight.NoteEnd(giveRow.Key, 1, "수령자 시야 이탈", false, 8f + i, P, preSendSightLost: true);
            stSight.Decide(new List<CraftRow> { giveRow }, TrackFacts(8.5f + i, visible: true, trackable: false, stepKey: "g-sight"), P);
        }
        stSight.NoteEnd(giveRow.Key, 1, "수령자 시야 이탈", false, 20f, P, preSendSightLost: true);
        bool cappedByRetries = stSight.Excluded(giveRow.Key, 21f);

        // Also denied exemption when 45s budget is already exhausted
        var stSightOver = new CraftScriptState(18);
        stSightOver.Decide(new List<CraftRow> { giveRow }, TrackFacts(0f, visible: true, trackable: false, stepKey: "g-sight2"), P);
        stSightOver.GiveTrackElapsed = AIGiveFacts.GiveTrackMaxSeconds;
        stSightOver.NoteEnd(giveRow.Key, 1, "수령자 시야 이탈", false, 2f, P, preSendSightLost: true);
        bool cappedByBudget = stSightOver.Excluded(giveRow.Key, 3f);
        bool sightExemptOk = pGive1.Rule == "C7-건네기" && exemptFirst && pResumeApp.Rule == "C7-수령자추적"
            && pGiveAgain.Rule == "C7-건네기" && cappedByRetries && cappedByBudget;

        // 5) NoPath exclusion -> Block(NoRecipient, MoveBlocked=true); dead / >60 tiles / absent -> Block(RecipientGoneWhy, NoRecipient)
        var stNoPath = new CraftScriptState(19);
        stNoPath.Decide(new List<CraftRow> { appRow }, TrackFacts(0f, stepKey: "g-nopath"), P);
        stNoPath.NoteEnd("follow:42", 1, "길 없음", false, 4f, P, walkFailure: true);
        var pNoPath = stNoPath.Decide(new List<CraftRow> { appRow }, TrackFacts(5f, stepKey: "g-nopath"), P);
        bool noPathOk = pNoPath.Blocked && pNoPath.BlockedKind == StepWhy.NoRecipient && pNoPath.MoveBlocked;

        const string farWhy = "받는 사람 Claude이(가) 60칸 밖에 있어 추적 불가";
        var pGonePre = new CraftScriptState(20).Decide(new List<CraftRow> { appRow }, TrackFacts(0f, visible: false, trackable: false, goneWhy: farWhy), P);
        var stGoneRun = new CraftScriptState(21);
        stGoneRun.Decide(new List<CraftRow> { appRow }, TrackFacts(0f, visible: false, trackable: true), P);
        var pGoneRun = stGoneRun.Decide(new List<CraftRow> { Cont("follow:42") }, TrackFacts(3f, visible: false, trackable: false, running: "follow:42", goneWhy: "받는 사람 Claude이(가) 쓰러져 있음"), P);
        bool goneOk = pGonePre.Blocked && pGonePre.BlockedKind == StepWhy.NoRecipient && pGonePre.BlockedWhy == farWhy
            && pGoneRun.Blocked && pGoneRun.BlockedKind == StepWhy.NoRecipient && pGoneRun.BlockedWhy == "받는 사람 Claude이(가) 쓰러져 있음";

        Program.Check(pickAndKeyOk && dangerBlocksOk && budgetOk && sightExemptOk && noPathOk && goneOk,
            $"CS-GiveTrack: keyPick={pickAndKeyOk} danger={dangerBlocksOk} budget45={budgetOk} sightExempt={sightExemptOk} noPath={noPathOk} gone={goneOk}");
    }

    static void Equip()
    {
        var rows = new List<CraftRow> { R("", "inventory-menu:1:root:open", "inventory_menu"), R(CraftRole.Direct, "equip:CopperHelm") };
        var p = new CraftScriptState(1).Decide(rows, F(GoalKind.Equip, 0), P);
        Program.Check(K(rows, p) == "equip:CopperHelm", "equip: the direct leaf row, never the bag menu");
        rows.RemoveAt(1);
        Program.Check(new CraftScriptState(1).Decide(rows, F(GoalKind.Hold, 0), P).Blocked, "hold: no direct row → blocked (the menu is not walked)");
    }

    static void Clocks()
    {
        // craft: 30 s without progress → left out, the next row; three steps → blocked
        var rows = new List<CraftRow> { R(CraftRole.CheckWalk, "walk:a"), R(CraftRole.StationWalk, "walk:b") };
        var st = new CraftScriptState(1);
        var f = F(GoalKind.Craft, 0); f.TargetDist = 20f; f.Going = true;
        var p = st.Decide(rows, f, P);
        string first = K(rows, p), last = "";
        // going nearer is progress
        for (int t = 5; t <= 40; t += 5) { f = F(GoalKind.Craft, t, running: st.CommitRunKey); f.Going = true; f.TargetDist = 20f - t * 0.4f; rows.Add(Cont(st.CommitRunKey)); p = st.Decide(rows, f, P); last = K(rows, p); rows.RemoveAt(rows.Count - 1); }
        Program.Check(first == "walk:a" && st.StallSteps == 0 && last == "walk:a" && p.Rule == "C-하던일계속", "clock: craft — a smaller distance to the station while going is progress (kept 40 s)");
        // standing: no progress for 30 s → a self-recovery step (left out, the next row)
        for (int t = 45; t <= 75; t += 5) { f = F(GoalKind.Craft, t, running: st.CommitRunKey); f.Going = true; f.TargetDist = 4f; rows.Add(Cont(st.CommitRunKey)); p = st.Decide(rows, f, P); last = K(rows, p); rows.RemoveAt(rows.Count - 1); }
        Program.Check(st.StallSteps == 1 && last == "walk:b" && st.Excluded("walk:a", 76f), "clock: craft — 30 s without progress → the pick is left out and the next one taken: " + last + " steps " + st.StallSteps);
        // a made item resets the steps
        f = F(GoalKind.Craft, 80, done: 1); st.Decide(rows, f, P);
        Program.Check(st.StallSteps == 0, "clock: a made item is progress and ends the self-recovery steps");
        // the self-recovery limit → blocked
        st = new CraftScriptState(1); var one = new List<CraftRow> { R(CraftRole.StationWalk, "walk:1"), R(CraftRole.StationWalk, "walk:2"), R(CraftRole.StationWalk, "walk:3"), R(CraftRole.StationWalk, "walk:4"), R(CraftRole.StationWalk, "walk:5") }; float now = 0f; p = null;
        for (int k = 0; k < 40 && (p == null || !p.Blocked); k++) { now += 11f; f = F(GoalKind.Craft, now, running: st.CommitRunKey); var rr = new List<CraftRow>(one) { Cont(st.CommitRunKey) }; p = st.Decide(rr, f, P); }
        Program.Check(p.Blocked && p.BlockedWhy.Contains("자체 복구 한도"), "clock: after MaxSelfSteps steps without progress → blocked: " + p.BlockedWhy);
        // equip: 10 s, a hand change is progress
        Program.Check(CraftScriptState.Progressed(new CraftFacts { Step = GoalKind.Equip, HandState = "" }, new CraftFacts { Step = GoalKind.Equip, HandState = "CopperHelm" })
            && !CraftScriptState.Progressed(new CraftFacts { Step = GoalKind.Craft, TargetDist = 5f }, new CraftFacts { Step = GoalKind.Craft, TargetDist = 2f })
            && CraftScriptState.Progressed(new CraftFacts { Step = GoalKind.Store, TargetDist = 5f }, new CraftFacts { Step = GoalKind.Store, TargetDist = 2f })
            && CraftScriptState.Progressed(new CraftFacts { Step = GoalKind.Smelt, Mode = "take", SmeltLeft = 30f }, new CraftFacts { Step = GoalKind.Smelt, Mode = "take", SmeltLeft = 20f })
            && !CraftScriptState.Progressed(new CraftFacts { Step = GoalKind.Smelt, Mode = "put", SmeltLeft = 30f }, new CraftFacts { Step = GoalKind.Smelt, Mode = "put", SmeltLeft = 20f }),
            "progress meaning (2-0): a hand change for equip; distance only while going for craft; distance for store; the time left for a smelt take, not for a put");
        // a new step starts the clocks over
        st = new CraftScriptState(1); st.Decide(rows, F(GoalKind.Craft, 0), P); st.StallSteps = 2;
        st.Decide(rows, F(GoalKind.Craft, 1, stepKey: "s2"), P);
        Program.Check(st.StallSteps == 0, "clock: a new step starts the self-recovery count over");
    }

    static void Interrupts()
    {
        var rows = new List<CraftRow> { R(CraftRole.Exact, "craft:x"), new CraftRow { Kind = "retreat", Key = "retreat", ExKey = "retreat" }, new CraftRow { Kind = "eat", Key = "eat:1", ExKey = "eat:1", Heal = true } };
        var f = F(GoalKind.Craft, 0); f.Hp = 20; f.EnemyDist = 3f;
        var p = new CraftScriptState(1).Decide(rows, f, P);
        Program.Check(K(rows, p) == "retreat" && p.Rule == "R1-위급물러남", "interrupts: danger → retreat (the frame's R1 in the ① area too, 2-7)");
        f = F(GoalKind.Craft, 0); f.Hp = 20;
        p = new CraftScriptState(1).Decide(rows, f, P);
        Program.Check(K(rows, p) == "eat:1" && p.Rule == "R3-체력낮아먹음", "interrupts: low health, no enemy → eat a healing food");
    }

    static void Iface()
    {
        var st = new CraftScriptState(3);
        var rows = new List<CraftRow> { R(CraftRole.Give, "give:x") };
        var f = F(GoalKind.Give, 0); f.RecipientVisible = false;
        var p = st.Decide(rows, f, P);
        Program.Check(p.Blocked && !new CraftPick().Blocked,
            "state: the ① rules' Decide marks a give with no recipient in view blocked (its BlockedWhy is what goes upward); a new pick is not blocked");
    }

    static string Src(string f) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f));
    static void Wiring()
    {
        string loop = Src("AIBrain.Loop.cs"), ss = Src("AIBrain.StepScript.cs"), cs = Src("AIBrain.CraftScript.cs"), inv = Src("AIInventory.cs"), menu = Src("AIInventoryMenu.cs"), goals = Src("AIGoals.cs");
        Program.Check(cs.Contains("internal static bool CraftScriptGoal => Goal.IsReal && CraftStepRules.It.Owns(Goal.kind);")
            && cs.Contains("internal static bool CraftScriptInCharge => CraftScriptGoal && !DestApproachOn && !AICombatChoices.On && !S._inCombat && !AITestControl.Held;"),
            "scope: an owned goal outside destination approach, combat and host hold");
        Program.Check(ss.Contains("InCharge = () => CraftScriptInCharge || IdleInCharge,")
            && ss.Contains("PickSafe = CraftScriptPickSafe, Apply = CraftScriptApply, Frame = CraftScriptFrame, Ended = CraftScriptEnded,"),
            "craft owns regular, idle and tidy work and its supporting inventory rules stay enabled");
        var safe = RoslynRules.FindMethod(RoslynRules.Parse("AIBrain.CraftScript.cs"), "CraftScriptPickSafe", "AIBrain");
        Program.Check(RoslynRules.OrderOk(safe, n => RoslynRules.CallSpan(n, "CraftScriptPick"),
                n => RoslynRules.CallSpan(n, "ClearCraftPick"), n => RoslynRules.CallSpan(n, "DropHeld"))
            && safe.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ThrowStatementSyntax>().Any(t => t.Expression == null),
            "regular craft selection failures clear pending work and propagate to preparation");
        Program.Check(cs.Contains("internal static bool CraftScriptGive(AIGoal g) => (g != null && ReferenceEquals(g, Goal) && g.kind == GoalKind.Give && CraftScriptInCharge);")
            && inv.Split(new[] { "AIGiveLimits.Over(AIBrain.CraftScriptGive(_move.goal)" }, StringSplitOptions.None).Length == 3,
            "give limits (2-5 3): the approach 20 s and the receipt 6 s hold for a give step the ① rules run");
        // the new entries are called only from craft/farm/maintenance/gather script wiring (AIGoals.EndBlocked is shared by craft, farm, maintenance and gather scripts)
        string[] allCs = Directory.GetFiles(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", SearchOption.AllDirectories);
        string allNonCraft = string.Join("\n", allCs.Where(f => !f.EndsWith("AIBrain.CraftScript.cs")).Select(File.ReadAllText));
        string allNonBlocked = string.Join("\n", allCs.Where(f => !f.EndsWith("AIBrain.CraftScript.cs") && !f.EndsWith("AIBrain.FarmScript.cs") && !f.EndsWith("AIBrain.MaintenanceScript.cs") && !f.EndsWith("AIBrain.GatherScript.cs")).Select(File.ReadAllText));
        Program.Check(!allNonBlocked.Contains("AIGoals.EndBlocked(") && !allNonCraft.Contains("AIInventory.ScriptDropRows(") && !allNonCraft.Contains("AIInventoryMenu.ScriptDirectLeaf(") && !allNonCraft.Contains("AIInventoryMenu.ScriptChestErrand(")
            && cs.Contains("AIGoals.EndBlocked(server, player, now, why, d.BlockedKind, againN, again, d.MoveBlocked, d.RelatedItems") && cs.Contains("SCRIPT-BLOCKED step='") && cs.Contains("recheck=none area=craft"),
            "wiring: AIGoals.EndBlocked is called only from craft/farm/maintenance/gather script wiring and craft-loaded rows only from ① wiring; the blocked line says recheck=none");
        Program.Check(goals.Contains("var x = EndIn(StepPath.ExecBlocked, why, BlockedWhy + \": \" + why);") && goals.Contains("EndGoal(server, player, now, x, EndOrder.ClearStopReport,"),
            "blocked end: the step ends not done through EndGoal (the plan's give-first and its report follow in AIPlanner.OnGoalEnded), trigger goal_stalled");
        Program.Check(loop.Replace("\r\n", "\n").Contains("candidates = InventoryChoiceSurface(server, player, o, candidates);\n        if (CraftScriptInCharge) CraftScriptLoad(server, player, o, candidates);\n        ClearDestApproachChestPin();\n        StepScriptLoad(server, player, o, b, candidates);")
            && loop.Replace("\r\n", "\n").IndexOf("candidates = AIExpedition.Compose(", StringComparison.Ordinal) < loop.Replace("\r\n", "\n").IndexOf("candidates = InventoryChoiceSurface(server, player, o, candidates);", StringComparison.Ordinal)
            && cs.Contains("foreach (var c in add) if (!cands.Exists(x => x.key == c.key && !(cook && x.kind == \"continue\"))) { _csLoaded.Add(c.key ?? \"\"); cands.Add(c); }"),
            "rows: the gather filter, the bag surface with the first chest errand, then the loaded rows (a key already offered is not loaded again), the pin cleared, the step script's load");
        var frame = RoslynRules.FindMethod(RoslynRules.Parse("AIBrain.CraftScript.cs"), "CraftScriptFrame", "AIBrain");
        Program.Check(!cs.Contains("AIExpedition.Active") && !cs.Contains("AIExpedition.CloseList") && !cs.Contains("AILife.LeaveNavigation()") && !cs.Contains("AIInventoryMenu.Reset(")
            && !RoslynRules.HasMemberAccess(frame, "AIExpedition.Active") && RoslynRules.HasIdentifier(frame, "IdleInCharge")
            && cs.Contains("internal static bool IdleInCharge => !Goal.IsReal && AIPlanner.Idle.Active && !AICombatChoices.On && !S._inCombat && !AITestControl.Held;"),
            "menus: combat and test holds stay in the idle work ownership check");
        Program.Check(menu.Contains("        return ChestErrand(world, player, observation, currentKey, g, memory, blocks: blocks);") && menu.Contains("private static AICandidate ChestErrand(World world, Entity player, AIObservation observation, string currentKey, AIGoal g, AIBase.ChestMem memory, ObjectID item = ObjectID.None, ChestBlocks blocks = null)"),
            "the goal chest errand is the same code split at its chest (the ① rules use the second half for a chest they choose)");
    }
}
