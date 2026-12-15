// ReportGoalTests — GoalFacts snapshot, 4-zone goal/plan/order rendering, and body.goal_facts BridgeJson v6.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class ReportGoalTests
{
    static string Esc(string s) { var j = JsonSerializer.Serialize(s ?? ""); return j.Substring(1, j.Length - 2); }
    static void Check(bool ok, string what) => Program.Check(ok, what);
    static PropertyDeclarationSyntax FindProp(SyntaxNode root, string name)
        => root.DescendantNodes().OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == name);

    static JsonElement Render4Zone(GoalFacts g, ReportEventsFacts ef = null, long cursor = 0)
        => JsonDocument.Parse(AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic",
            Unix = g?.Unix ?? Unix,
            NowT = g?.NowT ?? Now,
            LastAnsweredTimelineSeq = cursor,
            Goal = g,
            Events = ef,
            Esc = Esc,
        }).ReportJson).RootElement;

    static JsonElement? FindTimeline(JsonElement root, string kind)
    {
        if (!root.TryGetProperty("timeline", out var tl)) return null;
        foreach (var item in tl.EnumerateArray())
            if (item.TryGetProperty("kind", out var k) && k.GetString() == kind) return item;
        return null;
    }

    // ---- fixed values
    const float Now = 500f; const long Unix = 1794320000;
    static StepResult Result(string step, string source, StepPath path = StepPath.Finished, float at = 470f, string detail = "요청 수량 확보 \"10/10\"", long agoS = 30)
        => AIStepResult.Decide(new StepEndIn { Path = path, Step = step, Source = source, GoalDo = "gather", Detail = detail, At = at, Unix = Unix - agoS, InPlan = true, PlanAt = 1, PlanOf = 2, DoneN = -1, GroundCut = -1, HeldCut = -1, TimelineSeq = 1 });
    static GoalFacts Facts()
    {
        var plan = new AIPlanQueue();
        plan.Set("llm:gpt#4", new List<PlanStep> { new PlanStep("gather", "Wood", 10), new PlanStep("store", "Wood", 0, "base"), new PlanStep("home", null, 0) });
        var orders = new AIHostOrders();
        orders.Add(new HostOrder { Id = 1, Text = "@ChatGPT 나무 \"10\"개", At = 300f, State = "따름", Note = "나무 모을게" }, null);
        orders.Add(new HostOrder { Id = 2, Text = "/ai goal gather Wood 5", At = 420f, State = "받음" }, null);
        var running = new PlanStep("take", "Wood", 10, "base");
        var dropped = new PlanDroppedNote(); dropped.Set("plan", 3, new List<PlanStep> { running, new PlanStep("home", null, 0) }, running, "6개 꺼냄", "llm:gpt#2");
        var ended = new List<AIGoalCount.EndedRow>
        {
            new AIGoalCount.EndedRow { Do = "gather", Item = "CopperOre", CountIs = "total", End = "completed", Count = 5, HaveThen = 6, Got = 6, At = 400f, Unix = Unix - 100, Orders = new List<int> { 1 } },
            new AIGoalCount.EndedRow { Do = "gather", Item = "Wood", CountIs = "more", End = "replaced", By = "craft WoodHelm 1", Count = 10, HaveThen = -1, Got = -1, At = 480f, Unix = Unix - 20, Over = 4, MoreStop = "bag" },
            new AIGoalCount.EndedRow { Do = "craft", Item = "WoodHelm", CountIs = "total", End = "blocked", Count = 1, HaveThen = 0, Got = 0, At = 490f, Unix = Unix - 10, Over = -1, MoreStop = "heal" },
        };
        return new GoalFacts
        {
            NowT = Now, Unix = Unix, Real = true, Source = "llm:gpt#4", Text = "나무(Wood) 10개 모으기", Mode = "", Second = "", Where = "", Note = "", CountIs = "total",
            Count = 10, MaxCount = 30, MaxOrder = 1, StartTime = 460.5f, By = "me",
            LastEnd = Result("store CopperOre base", "llm:gpt#3"), DownGoal = null,
            StepOk = true, StepHave = new AIGoalCount.HaveResult { Total = 7, Bag = 5, Chests = 2, ChestsOn = true, Broken = 1 }, StepGot = 3, StepBag = 5, GatherMoreWord = "on",
            Ended = ended, HaveNow = new Dictionary<string, int> { [GoalFacts.HaveKey("gather", "CopperOre")] = 9, [GoalFacts.HaveKey("gather", "Wood")] = 14 },
            Extra = new List<ExtraGoalView> { new ExtraGoalView { Item = "Stone", Count = 5, Have = 0, Filled = false, Why = "" } },
            Plan = plan, Dropped = dropped, Orders = orders,
            LastDecision = new DecisionFacts { Decision = "set", Steps = new List<PlanStep> { new PlanStep("gather", "Wood", 10), new PlanStep("store", "Wood", 0, "base") }, Order = "follow", Why = "\"나무\" 부탁", Report = 3, At = 455.2f, Unix = Unix - 45, AppliedSeq = 1 },
        };
    }

    public static void Run()
    {
        Rg0(); Rg1(); Rg2(); Rg3(); Rg5(); Rg6(); Rg8(); Rg9(); Rg10(); Stage9bA21Extra(); Stage9bB1FailRefs();
    }

    static void Stage9bA21Extra()
    {
        // Parity between AIExtraGoalList.ReportJson and Core RenderJson(Seen(have), esc), including escaping and filled marks
        var list = new AIExtraGoalList();
        Check(AIExtraGoalList.RenderJson(null, Esc) == "[]" && AIExtraGoalList.RenderJson(list.Seen(_ => 0), Esc) == "[]",
            "9b-A21 extra 1. empty/null extra views render as []");
        list.Replace(new List<ExtraGoal>
        {
            new ExtraGoal { Item = "Wood", Count = 10, Why = "횃불 \"준비\"\n급함" },
            new ExtraGoal { Item = "TinOre", Count = 5, Why = "" },
        });
        Func<string, int> have = it => it == "Wood" ? 12 : 2;
        list.Fill(have);
        var views = list.Seen(have);
        string byList = list.ReportJson(have, Esc);
        string byRender = AIExtraGoalList.RenderJson(views, Esc);
        Check(byRender == byList
            && byRender == "[{\"item\":\"Wood\",\"count\":10,\"have\":12,\"filled\":true,\"why\":\"\\uD683\\uBD88 \\u0022\\uC900\\uBE44\\u0022\\n\\uAE09\\uD568\"},{\"item\":\"TinOre\",\"count\":5,\"have\":2,\"filled\":false,\"why\":\"\"}]",
            $"9b-A21 extra 2. RenderJson(Seen) matches ReportJson bytes (filled/unfilled/escaped): {byRender}");

        // GoalFacts.CloneSnapshot detaches Extra so mutating the draft list or live AIExtraGoalList does not change 4-zone output
        var raw = Facts();
        var draftExtra = new List<ExtraGoalView>(views);
        raw.Extra = draftExtra;
        var snap = GoalFacts.CloneSnapshot(raw);
        string beforeJson = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Goal = snap, NowT = snap.NowT, Unix = snap.Unix, Esc = Esc }).ReportJson;
        draftExtra.Clear();
        list.Clear();
        string afterJson = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Goal = snap, NowT = snap.NowT, Unix = snap.Unix, Esc = Esc }).ReportJson;
        Check(beforeJson == afterJson && beforeJson.Contains($"\"extra\":{byRender}"),
            "9b-A21 extra 3. GoalFacts.CloneSnapshot detaches Extra values from caller list and live AIExtraGoalList");

        // Producer wiring: AIPlanner.GoalFactsGather passes Extra values, Core/AIReportFourZone renders via AIExtraGoalList.RenderJson
        var gf = RoslynRules.Parse("AIPlanner.GoalFacts.cs");
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var fz = RoslynRules.Parse("Core/AIReportFourZone.cs");
        Check(RoslynRules.HasCall(gf, "ExtraReportFacts") && !RoslynRules.HasIdentifier(gf, "ExtraReportJson")
            && RoslynRules.FindMethod(pl, "ExtraReportFacts") != null && !RoslynRules.HasIdentifier(pl, "ExtraReportJson")
            && RoslynRules.HasCall(fz, "AIExtraGoalList.RenderJson") && !RoslynRules.HasIdentifier(fz, "ExtraJson"),
            "9b-A21 extra 4. GoalFactsGather hands over ExtraGoalView values via ExtraReportFacts and Core/AIReportFourZone renders via AIExtraGoalList.RenderJson");
    }

    static void Stage9bB1FailRefs()
    {
        const string furnace = "station:Furnace@3,-7";
        string wk = AIFacilityNoPath.WorkKey("smelt.put", "CopperBar", "", furnace);
        var live = new List<(int id, int x, int y)> { (42, 3, -7) };
        ReportFailRefSnapshot SnapFor(long actId, IReadOnlyList<(int id, int x, int y)> liveList)
        {
            var dict = new Dictionary<string, FacilityNoPathRef>(StringComparer.Ordinal)
            {
                [wk] = new FacilityNoPathRef { WorkKey = wk, Where = furnace, Way = (42, 3, -7), ActId = actId }
            };
            return new ReportFailRefSnapshot(null, dict, liveList);
        }

        // 1. Live follow-up facility block: appends StillLiveLine + emits fail_refs on last (last_ended, goal fallback) and stopped (pointer + inline)
        StepResult MakeFollowUp(long actId) => AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked, Step = "smelt CopperBar 1 station:Furnace@3,-7 mode=put", Source = "llm:gpt#4",
            GoalDo = "smelt",
            Detail = "선택한 시설로 가지 못함", At = 470f, Unix = Unix - 10, DoneN = -1, GroundCut = -1, HeldCut = -1,
            HasFacilityAccessBlock = true,
            LiveNoPath = new FacilityNoPathRef { WorkKey = wk, Where = furnace, Way = (42, 3, -7), ActId = actId },
        });

        string BridgeJsonRendered(GoalFacts gf, long cursor = 0)
            => gf == null
                ? AIReportGoal.BridgeJson(null, Esc, null)
                : AIReportGoal.BridgeJson(gf, Esc, AIReportFourZone.Render(new FourZoneInput { Goal = gf, NowT = gf.NowT, Unix = gf.Unix, LastAnsweredTimelineSeq = cursor, Esc = Esc }).Exposure);

        var gLast = Facts(); gLast.LastEnd = MakeFollowUp(100); gLast.LastEnd.TimelineSeq = 1;
        var snapLast = GoalFacts.CloneSnapshot(gLast, SnapFor(100, live));
        string whyLast = AIStepResult.WhyEnded(snapLast.LastEnd, snapLast.Unix);
        string bridgeLast = BridgeJsonRendered(snapLast);
        Check(whyLast.Contains("선택한 시설로 가지 못함") && whyLast.Contains(AIFacilityNoPath.StillLiveLine)
            && bridgeLast.Contains("\"fail_refs\":[{\"id\":100}]"),
            "9b-B1 goal 1. live follow-up renders original cause + StillLiveLine and emits last.fail_refs:[{id:100}]");

        // N12': actId == 0 (actlog off / -1) still renders StillLiveLine while omitting fail_refs
        var gOff = Facts(); gOff.LastEnd = MakeFollowUp(0); gOff.LastEnd.TimelineSeq = 1;
        var snapOff = GoalFacts.CloneSnapshot(gOff, SnapFor(0, live));
        string whyOff = AIStepResult.WhyEnded(snapOff.LastEnd, snapOff.Unix);
        string bridgeOff = BridgeJsonRendered(snapOff);
        Check(whyOff.Contains("선택한 시설로 가지 못함") && whyOff.Contains(AIFacilityNoPath.StillLiveLine)
            && !bridgeOff.Contains("\"fail_refs\""),
            "9b-B1 goal 2 (N12'). actId=0 renders StillLiveLine via live triple without emitting fail_refs");

        // Released or unreadable liveNoPaths: omits both StillLiveLine and fail_refs
        var snapRel = GoalFacts.CloneSnapshot(gLast, SnapFor(100, new List<(int id, int x, int y)>()));
        var snapUnr = GoalFacts.CloneSnapshot(gLast, SnapFor(100, null));
        string whyRel = AIStepResult.WhyEnded(snapRel.LastEnd, snapRel.Unix);
        string whyUnr = AIStepResult.WhyEnded(snapUnr.LastEnd, snapUnr.Unix);
        Check(!whyRel.Contains(AIFacilityNoPath.StillLiveLine) && !BridgeJsonRendered(snapRel).Contains("\"fail_refs\"")
            && !whyUnr.Contains(AIFacilityNoPath.StillLiveLine) && !BridgeJsonRendered(snapUnr).Contains("\"fail_refs\""),
            "9b-B1 goal 3. released or unreadable no_path_live omits both StillLiveLine and fail_refs");

        // Current-interval LastEnd emits fail_refs; prior-interval LastEnd and SameAgain replacement omit fail_refs
        var gGoal = Facts(); gGoal.Real = false; gGoal.By = "none"; gGoal.LastEnd = MakeFollowUp(101); gGoal.LastEnd.TimelineSeq = 1;
        var gDown = Facts(); gDown.Real = false; gDown.By = "none"; gDown.DownGoal = "구리 광석 5개 모으기"; gDown.LastEnd = MakeFollowUp(102); gDown.LastEnd.TimelineSeq = 0;
        var gSame = Facts(); gSame.LastEnd = MakeFollowUp(103); gSame.LastEnd.TimelineSeq = 2; gSame.LastEnd.EndSeq = 503; gSame.LastEnd.SameAgain = true; gSame.LastEnd.By = EndBy.Replace; gSame.LastEnd.Answer = 1; gSame.LastEnd.At = gSame.StartTime;
        gSame.LastDecision = new DecisionFacts { Report = 1, Decision = "set", AppliedSeq = 2, Unix = Unix };
        Check(BridgeJsonRendered(GoalFacts.CloneSnapshot(gGoal, SnapFor(101, live))).Contains("\"fail_refs\":[{\"id\":101}]")
            && !BridgeJsonRendered(GoalFacts.CloneSnapshot(gDown, SnapFor(102, live))).Contains("\"fail_refs\"")
            && !BridgeJsonRendered(GoalFacts.CloneSnapshot(gSame, SnapFor(103, live))).Contains("\"fail_refs\""),
            "9b-B1 goal 4. current-interval LastEnd emits fail_refs; prior-interval and suppressed SameAgain omit fail_refs");

        // Held plan stopped: matching step emits stopped.fail_refs for pointer-to-why_ended and inline held; mismatched step or DroppedWhy omits
        PlanStep SmeltStep() => new PlanStep("smelt", "CopperBar", 1, furnace, mode: "put");
        var gHoldPtr = Facts();
        gHoldPtr.Plan = new AIPlanQueue(); gHoldPtr.Plan.Set("llm:gpt#4", new List<PlanStep> { SmeltStep() });
        gHoldPtr.LastEnd = MakeFollowUp(104); gHoldPtr.LastEnd.TimelineSeq = 1; gHoldPtr.LastEnd.EndSeq = 504; gHoldPtr.LastEnd.Ended = new EndedGoal { Do = "smelt", Item = "CopperBar", Mode = "put" };
        gHoldPtr.Plan.Hold(gHoldPtr.LastEnd, 480f);
        string bHoldPtr = BridgeJsonRendered(GoalFacts.CloneSnapshot(gHoldPtr, SnapFor(104, live)));
        var gHoldInline = Facts();
        gHoldInline.Plan = new AIPlanQueue(); gHoldInline.Plan.Set("llm:gpt#4", new List<PlanStep> { SmeltStep() });
        var heldRes = MakeFollowUp(105); heldRes.Ended = new EndedGoal { Do = "smelt", Item = "CopperBar", Mode = "put" };
        gHoldInline.Plan.Hold(heldRes, 480f);
        gHoldInline.LastEnd = Result("gather Wood 10", "llm:gpt#5", StepPath.Finished, detail: "완료");
        string bHoldInline = BridgeJsonRendered(GoalFacts.CloneSnapshot(gHoldInline, SnapFor(105, live)));
        // Negative: held plan step is gather Wood while heldRes is smelt CopperBar -> omits stopped.fail_refs
        var gHoldMismatch = Facts();
        gHoldMismatch.LastEnd = MakeFollowUp(107); gHoldMismatch.LastEnd.TimelineSeq = 1; gHoldMismatch.LastEnd.Ended = new EndedGoal { Do = "smelt", Item = "CopperBar", Mode = "put" };
        gHoldMismatch.Plan.Hold(gHoldMismatch.LastEnd, 480f);
        var bHoldMismatchDoc = JsonDocument.Parse(BridgeJsonRendered(GoalFacts.CloneSnapshot(gHoldMismatch, SnapFor(107, live)))).RootElement;
        var gDropped = Facts(); gDropped.Plan.Stop("버림(호스트 취소)"); gDropped.LastEnd = MakeFollowUp(106); gDropped.LastEnd.TimelineSeq = 1;
        var bDroppedDoc = JsonDocument.Parse(BridgeJsonRendered(GoalFacts.CloneSnapshot(gDropped, SnapFor(106, live)))).RootElement;
        Check(bHoldPtr.IndexOf("\"fail_refs\":[{\"id\":104}]", StringComparison.Ordinal) != bHoldPtr.LastIndexOf("\"fail_refs\":[{\"id\":104}]", StringComparison.Ordinal)
            && bHoldInline.Contains("\"fail_refs\":[{\"id\":105}]")
            && !bHoldMismatchDoc.GetProperty("stopped").TryGetProperty("fail_refs", out _)
            && !bDroppedDoc.GetProperty("stopped").TryGetProperty("fail_refs", out _),
            "9b-B1 goal 5. stopped.fail_refs emitted for matching pointer/inline held, omitted for mismatched step title and DroppedWhy");

        // Deferred token resolution: matches only same-reason range acts and shown tiles; excludes unrelated ExecBlocked, other-reason range acts, and truncated tiles
        var tokenMap = new Dictionary<long, FailRefEntry[]>
        {
            [77] = new[]
            {
                new FailRefEntry(201, false, 0, 0, "범위 안 심을 빈 칸 0"),
                new FailRefEntry(202, true, 3, 4, "땅이 맞지 않음"),
                new FailRefEntry(203, false, 0, 0, "다른 사유"),
            },
            [78] = new[]
            {
                new FailRefEntry(211, true, 3, 3, "땅 불일치"),
                new FailRefEntry(212, true, 3, 4, "땅 불일치"),
                new FailRefEntry(213, true, 3, 5, "땅 불일치"),
                new FailRefEntry(214, true, 3, 6, "땅 불일치"),
                new FailRefEntry(215, false, 0, 0, "땅이 맞지 않아 못 심음"),
            },
        };
        var farmSnap = new ReportFailRefSnapshot(tokenMap, null, null);
        var gFarm = Facts();
        gFarm.LastEnd = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked, Step = "farm HeartBerrySeed farm mode=plant", Source = "llm:gpt#4",
            GoalDo = "farm",
            Detail = "범위 안 심을 빈 칸 0", At = 470f, Unix = Unix - 10, DoneN = -1, GroundCut = -1, HeldCut = -1, FailToken = 77, TimelineSeq = 1,
        });
        string bFarm = BridgeJsonRendered(GoalFacts.CloneSnapshot(gFarm, farmSnap));
        var gFarmOther = Facts();
        gFarmOther.LastEnd = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked, Step = "farm HeartBerrySeed farm mode=plant", Source = "llm:gpt#4",
            GoalDo = "farm",
            Detail = "씨앗 부족", At = 470f, Unix = Unix - 10, DoneN = -1, GroundCut = -1, HeldCut = -1, FailToken = 77, TimelineSeq = 1,
        });
        string bFarmOther = BridgeJsonRendered(GoalFacts.CloneSnapshot(gFarmOther, farmSnap));
        // AreaEnd with duplicate cut tile (3,3) + 4 distinct tiles: TilesWords deduplicates cut and truncates (3,6); only (3,3),(3,4),(3,5) + matching basis 215 emitted
        var gArea = Facts();
        gArea.LastEnd = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.AreaEnd, AreaStep = true, Step = "farm HeartBerrySeed rect:3,3,3,6 mode=plant", Source = "llm:gpt#4",
            GoalDo = "farm", DoneN = 0, GroundCut = 4, HeldCut = 0, RootCut = 0, Basis = "땅이 맞지 않아 못 심음",
            CutTiles = new List<(int x, int y, string ground)> { (3, 3, "Crystal"), (3, 3, "Crystal"), (3, 4, "Crystal"), (3, 5, "Crystal"), (3, 6, "Crystal") },
            At = 470f, Unix = Unix - 10, FailToken = 78, TimelineSeq = 1,
        });
        string bArea = BridgeJsonRendered(GoalFacts.CloneSnapshot(gArea, farmSnap));
        Check(bFarm.Contains("\"fail_refs\":[{\"id\":201}]") && !bFarm.Contains("202") && !bFarm.Contains("203")
            && !bFarmOther.Contains("\"fail_refs\"")
            && gArea.LastEnd.Where == "안 된 칸 (3,3) (3,4) (3,5) 외 1칸"
            && bArea.Contains("{\"id\":211}") && bArea.Contains("{\"id\":212}") && bArea.Contains("{\"id\":213}") && bArea.Contains("{\"id\":215}")
            && !bArea.Contains("{\"id\":214}"),
            "9b-B1 goal 6. FailToken scopes refs to matching reason and shown tiles, deduplicates TilesWords cut tiles, excludes unrelated ExecBlocked and truncated tiles");

        // JS safe integer boundary (1 .. 2^53-1): -1, 0, 2^53 rejected; 2^53-1 emitted
        var gBounds = Facts();
        gBounds.LastEnd = MakeFollowUp(0);
        gBounds.LastEnd.TimelineSeq = 1;
        gBounds.LastEnd.FailRefIds = new[] { -1L, 0L, 9007199254740991L, 9007199254740992L };
        string bBounds = BridgeJsonRendered(gBounds);
        Check(bBounds.Contains("\"fail_refs\":[{\"id\":9007199254740991}]") && !bBounds.Contains("9007199254740992"),
            "9b-B1 goal 7. goal_facts fail_refs enforces JS safe integer range [1, 2^53-1]");

        // StepBasisWay AreaEnd failure-memory tail preserves BaseWords -> BasisCore so area fail_refs still match rendered reason
        var areaMem = new AIWayMemory();
        var areaNow = new FarmTestNow { U = Unix - 10, T = 0f };
        areaMem.NoteFarmGroundMismatch(areaNow, 14, -6, "HeartBerrySeed", 8001, 13, "Crystal", "Dirt");
        areaMem.NoteFarmGroundMismatch(areaNow, 15, -6, "HeartBerrySeed", 8001, 13, "Crystal", "Dirt");
        var stepBasis = new StepBasisWay(() => areaMem);
        string rawAreaWhy = "범위 다 봄 — mode plant, rect:14,-6,15,-6 지금 할 칸 0, 빈 칸 2칸은 Crystal — HeartBerrySeed는 Dirt에서만 자람";
        var areaIn = new StepEndIn
        {
            Path = StepPath.AreaEnd, AreaStep = true, Step = "farm HeartBerrySeed rect:14,-6,15,-6 mode=plant", Source = "llm:gpt#4",
            GoalDo = "farm", DoneN = 0, GroundCut = 2, HeldCut = 0, RootCut = 0, Basis = rawAreaWhy,
            CutTiles = new List<(int x, int y, string ground)> { (14, -6, "Crystal"), (15, -6, "Crystal") },
            Ended = new EndedGoal { Do = "farm", Mode = "plant", Item = "HeartBerrySeed" },
            At = 470f, Unix = Unix - 10, FailToken = 79, TimelineSeq = 1, EndSeq = 579,
        };
        var areaBasis = stepBasis.Of(areaIn);
        areaIn.Basis = areaBasis.Words;
        areaIn.BasisCore = areaBasis.BaseWords;
        areaIn.BasisReason = areaBasis.Reason;
        var areaSnap = new ReportFailRefSnapshot(new Dictionary<long, FailRefEntry[]>
        {
            [79] = new[] { new FailRefEntry(669, false, 14, -6, rawAreaWhy) },
        }, null, null);
        var gAreaTail = Facts();
        var farmStep = new PlanStep("farm", "HeartBerrySeed", 0, "rect:14,-6,15,-6", mode: "plant");
        gAreaTail.Plan = new AIPlanQueue(); gAreaTail.Plan.Set("llm:gpt#4", new List<PlanStep> { farmStep });
        areaIn.Step = farmStep.Text;
        gAreaTail.LastEnd = AIStepResult.Decide(areaIn);
        gAreaTail.Plan.Hold(gAreaTail.LastEnd, 470f);
        string bAreaTail = BridgeJsonRendered(GoalFacts.CloneSnapshot(gAreaTail, areaSnap));
        // Empty input basis fallback does not set BaseWords and must not match arbitrary area act why
        var emptyIn = areaIn;
        emptyIn.Basis = "";
        emptyIn.BasisCore = "";
        var emptyBasis = stepBasis.Of(emptyIn);
        // Guard: mutated Basis no longer starting with BasisCore must not match BasisCore
        var gMutated = Facts();
        gMutated.LastEnd = AIStepResult.Decide(areaIn);
        gMutated.LastEnd.Basis = "다른 근거 문구";
        string bMutated = BridgeJsonRendered(GoalFacts.CloneSnapshot(gMutated, areaSnap));
        Check(areaBasis.Words.StartsWith(rawAreaWhy + " (실패 기억 2칸", StringComparison.Ordinal)
            && areaBasis.BaseWords == rawAreaWhy
            && bAreaTail.Contains("\"last\":") && bAreaTail.Contains("\"stopped\":")
            && bAreaTail.IndexOf("\"fail_refs\":[{\"id\":669}]", StringComparison.Ordinal) >= 0
            && bAreaTail.IndexOf("\"fail_refs\":[{\"id\":669}]", bAreaTail.IndexOf("\"stopped\":", StringComparison.Ordinal), StringComparison.Ordinal) >= 0
            && string.IsNullOrEmpty(emptyBasis.BaseWords)
            && !bMutated.Contains("\"fail_refs\""),
            "9b-B1 goal 8. StepBasisWay AreaEnd provenance tail preserves BasisCore for last/stopped fail_refs and guards fallback/mutated Basis");
    }

    static void Rg0()
    {
        var g0 = Facts();
        var o0 = Render4Zone(g0);
        var w0 = o0.GetProperty("state").GetProperty("work");
        var step0 = w0.GetProperty("step");
        var plan0 = w0.GetProperty("plan");
        var orders0 = w0.GetProperty("host_orders");
        var rec0 = o0.GetProperty("recent").GetProperty("ended");
        Check(w0.GetProperty("goal_now").GetProperty("text").GetString() == "나무(Wood) 10개 모으기"
              && w0.GetProperty("goal_now").GetProperty("max_count").GetInt32() == 30
              && step0.GetProperty("count_is").GetString() == "total" && step0.GetProperty("more").GetString() == "on"
              && w0.GetProperty("extra")[0].GetProperty("item").GetString() == "Stone"
              && plan0.GetProperty("step").GetInt32() == 1 && plan0.GetProperty("of").GetInt32() == 3
              && orders0.GetArrayLength() == 2 && rec0.GetArrayLength() == 3
              && FindTimeline(o0, "my_decision").HasValue && FindTimeline(o0, "step_end").HasValue,
            "RG-0 running goal, step(more=on), extra, active plan, host_orders, recent_ended, timeline my_decision & step_end");

        var gMore = Facts(); gMore.GatherMoreWord = "ready"; gMore.CountIs = "more"; gMore.StepHave.Broken = 0;
        var stepMore = Render4Zone(gMore).GetProperty("state").GetProperty("work").GetProperty("step");
        Check(stepMore.GetProperty("count_is").GetString() == "more" && stepMore.GetProperty("more").GetString() == "ready",
            "RG-0 step count_is=more, more=ready");

        var gIdle = Facts(); gIdle.Real = false; gIdle.By = "none"; gIdle.StepOk = false; gIdle.Ended = new List<AIGoalCount.EndedRow>();
        gIdle.LastEnd = null; gIdle.LastDecision = null; gIdle.Plan = new AIPlanQueue(); gIdle.Orders = new AIHostOrders(); gIdle.Dropped = new PlanDroppedNote();
        var oIdle = Render4Zone(gIdle);
        var wIdle = oIdle.GetProperty("state").GetProperty("work");
        Check(wIdle.GetProperty("goal_now").GetProperty("text").GetString() == "없음"
              && !wIdle.TryGetProperty("step", out _) && !wIdle.TryGetProperty("plan", out _) && !wIdle.TryGetProperty("host_orders", out _)
              && oIdle.GetProperty("timeline").GetArrayLength() == 0,
            "RG-0 idle state omits step/plan/host_orders and has empty timeline");

        var gHeld = Facts();
        gHeld.LastEnd = Result("gather Wood 10", "llm:gpt#4", StepPath.ExecBlocked, detail: "나무가 \"안\" 보임");
        gHeld.Plan.Hold(gHeld.LastEnd, 480f);
        gHeld.Note = "짧은 가방"; gHeld.MaxCount = -1; gHeld.MaxOrder = -1;
        var oHeld = Render4Zone(gHeld);
        var wHeld = oHeld.GetProperty("state").GetProperty("work");
        Check(wHeld.GetProperty("goal_now").GetProperty("note").GetString() == "짧은 가방"
              && wHeld.GetProperty("plan").GetProperty("stopped").GetProperty("why").GetString() == "붙잡힘"
              && FindTimeline(oHeld, "step_end").Value.GetProperty("what").GetString() == "나무가 \"안\" 보임",
            "RG-0 held plan emits concise '붙잡힘' when cause is in timeline step_end");

        var gOrdRes = Facts();
        var blocked = Result("store Wood base", "llm:gpt#4", StepPath.ExecBlocked, detail: "넣을 상자 없음");
        gOrdRes.Orders.Find(1).Source = "llm:gpt#4"; gOrdRes.Orders.GoalEnded("llm:gpt#4", false, blocked, null);
        var oOrdRes = Render4Zone(gOrdRes);
        Check(oOrdRes.GetProperty("state").GetProperty("work").GetProperty("host_orders")[0].GetProperty("note").GetString() == "store Wood base 막힘(계획 1/2단계)",
            "RG-0 host order stuck by a result renders OrderNote in state.work.host_orders");
    }

    // ---- RG-1: every end is the one last end
    static void Rg1()
    {
        // the Cleared result of each end outside Settle: its word by who ended it, no trigger, no hold, its sentence in full
        var cases = new (EndBy by, string outcome, string why, string word)[]
        {
            (EndBy.Replace, "replaced", "새 목표: 구리 광석(CopperOre) 5개 모으기", "다른 목표로 바뀜"),
            (EndBy.Replace, "replaced", "같은 목표를 다시 받음", "다른 목표로 바뀜"),
            (EndBy.Hold, "cancelled", "체력이 낮아 기지부터", "내려놓음(hold)"),
            (EndBy.Host, "cancelled", "/ai stop", "호스트가 취소"),
            (EndBy.Host, "cancelled", "/ai goal 없음", "호스트가 취소"),
            (EndBy.Upper, "cancelled", "새 계획을 받았으나 1단계를 시작할 수 없어 하던 목표를 끝냄", "코드가 바꿈"),
            (EndBy.Code, "cancelled", "실행기 막힘 직전 재확인: 준비 단계를 넣어 다시 시작", "코드가 바꿈"),
        };
        foreach (var c in cases)
        {
            var r = AIStepResult.Cleared(c.outcome, c.by, c.why, "gather Wood 10 (코드: 맡기기)", "llm:gpt#4", 470f, Unix - 12, new[] { 2 }, timelineSeq: 2);
            var g = Facts(); g.Real = false; g.By = "none"; g.LastEnd = r;
            g.Ended = new List<AIGoalCount.EndedRow> { new AIGoalCount.EndedRow { Do = "gather", Item = "Wood", CountIs = "total", End = c.outcome, Count = 10, HaveThen = 3, Got = 3, At = 470f, Unix = Unix - 12 } };
            var o = Render4Zone(g);
            var se = FindTimeline(o, "step_end").Value;
            string why = AIStepResult.WhyEnded(r, Unix);
            long ago = se.GetProperty("ago_s").GetInt64(), recentAgo = o.GetProperty("recent").GetProperty("ended")[0].GetProperty("ago_s").GetInt64();
            Check(r.Path == StepPath.Cleared && r.Word == c.word && r.Trigger == null && !r.Holds && !r.GoesOn && r.What == c.why && r.By == c.by && r.Orders.Length == 1 && r.Shown == "gather Wood 10 (코드: 맡기기)"
                  && se.GetProperty("step").GetString() == r.Shown && se.GetProperty("what").GetString() == c.why
                  && why == $"{c.word} · {AIClockWords.Rel(Unix - 12, Unix)} — {c.why}" && ago == 12 && recentAgo == 12 && o.GetProperty("recent").GetProperty("ended")[0].GetProperty("end").GetString() == c.outcome,
                $"RG-1 Cleared {c.by} ({c.why}): step_end · WhyEnded · recent.ended[0] agree ({se.GetProperty("step").GetString()} / {why} / {ago}s, {recentAgo}s)");
        }
        // a Settled result is rendered in timeline step_end; SameAgain replacement by the same decision without count change is suppressed
        {
            var g = Facts(); var settled = Result("gather Wood 10", "llm:gpt#4", StepPath.ExecBlocked, at: 450f, detail: "나무가 안 보임", agoS: 50);
            g.LastEnd = settled; var o = Render4Zone(g);
            var se = FindTimeline(o, "step_end").Value;
            Check(se.GetProperty("step").GetString() == "gather Wood 10" && AIStepResult.WhyEnded(settled, Unix) == $"막힘 · {AIClockWords.Rel(Unix - 50, Unix)} — 나무가 안 보임",
                "RG-1 Settle: the last end shown as timeline step_end");
            var same = AIStepResult.Cleared("replaced", EndBy.Replace, "같은 목표를 다시 받음", "나무(Wood) 10개 모으기", "llm:gpt#4", 460.5f, Unix, null, timelineSeq: 2); same.SameAgain = true; same.Answer = 3;
            var other = AIStepResult.Cleared("replaced", EndBy.Replace, "같은 목표를 다시 받음", "나무(Wood) 10개 모으기", "llm:gpt#3", 460.5f, Unix, null, timelineSeq: 2); other.SameAgain = true; other.Answer = 2;
            var countChg = AIStepResult.Cleared("replaced", EndBy.Replace, "같은 목표를 다시 받음", "나무(Wood) 10개 모으기", "llm:gpt#4", 460.5f, Unix, null, timelineSeq: 2, countChanged: true); countChg.SameAgain = true; countChg.Answer = 3;
            bool Shows(StepResult r) { var f = Facts(); f.LastEnd = r; return FindTimeline(Render4Zone(f), "step_end").HasValue; }
            Check(!Shows(same) && Shows(other) && Shows(countChg), "RG-1 SameAgain suppressed only when replaced by current my_decision without count change");
        }
        // an Orphaned result: made as before (path, reason, word, trigger, hold), then it takes only the Cleared end's Shown · By · Orders
        {
            var x = new StepEndIn { Path = StepPath.Orphaned, Step = "gather Wood 10", Source = "llm:gpt#4", GoalDo = "gather", Detail = "목표가 계획 밖에서 지워짐", ClearedOutcome = "cancelled", ClearedCls = "",
                EndWhy = "실행기 막힘 직전 재확인: 준비 단계를 넣어 다시 시작", ClearedBy = EndBy.Code, InPlan = true, PlanAt = 2, PlanOf = 3, DoneN = -1, GroundCut = -1, HeldCut = -1 };
            var o = AIStepResult.Decide(x);
            bool before = o.Path == StepPath.Orphaned && o.What == "목표가 계획 밖에서 지워짐" && o.Word == "코드가 바꿈" && o.Trigger == "plan_step_failed" && o.Holds && !o.GoesOn && o.Outcome == "cancelled" && o.Step == "gather Wood 10";
            var cleared = AIStepResult.Cleared("cancelled", EndBy.Code, x.EndWhy, "gather Wood 10 (코드: 준비)", "llm:gpt#4", 470f, Unix - 5, new[] { 1, 3 });
            AIStepResult.TakeCleared(o, cleared);
            Check(before && o.Path == StepPath.Orphaned && o.What == "목표가 계획 밖에서 지워짐" && o.Word == "코드가 바꿈" && o.Trigger == "plan_step_failed" && o.Holds && o.Step == "gather Wood 10"
                  && o.Shown == cleared.Shown && o.By == EndBy.Code && o.Orders.Length == 2,
                "RG-1 Orphaned: the result as before (path · what · word · trigger · holds · step), Shown · By · Orders from the Cleared end");
            var host = AIStepResult.Decide(new StepEndIn { Path = StepPath.Orphaned, Step = "home", Source = "llm:gpt#4", Detail = "목표가 계획 밖에서 지워짐", ClearedOutcome = "cancelled", ClearedBy = EndBy.Host, DoneN = -1, GroundCut = -1, HeldCut = -1 });
            var none = AIStepResult.Decide(new StepEndIn { Path = StepPath.Orphaned, Step = "home", Source = "llm:gpt#4", Detail = "목표가 계획 밖에서 지워짐", DoneN = -1, GroundCut = -1, HeldCut = -1 });
            Check(host.Word == "호스트가 취소" && none.Word == "막힘" && none.Outcome == "blocked", "RG-1 Orphaned word by who cleared it (Host: 호스트가 취소), not mine: 막힘 as before");
        }
        // the wiring: the ends outside Settle go to NoteCleared (ClearGoal without a result, SetGoal over a running goal); Settle's go to
        // RecordLast; the Orphaned takeover only of the end that is still the last; HeldWhy compares the last end
        var goals = RoslynRules.Parse("AIGoals.cs");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var coreGoal = RoslynRules.Parse("Core/AIReportGoal.cs");
        var resetEnded = RoslynRules.FindMethod(goals, "ResetEnded");
        var clearGoal = RoslynRules.FindMethod(goals, "ClearGoal", null, 1);
        var setGoal = goals.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == "SetGoal" && RoslynRules.HasCall(m, "AIPlanner.NoteCleared"));
        var noteCleared = RoslynRules.FindMethod(sr, "NoteCleared");
        var decideNow = RoslynRules.FindMethod(sr, "DecideNow");
        var settle = RoslynRules.FindMethod(sr, "Settle");
        var plReset = RoslynRules.FindMethod(pl, "Reset");
        Check(RoslynRules.HasIdentifier(goals, "LastCleared")
              && RoslynRules.HasMemberAccess(resetEnded, "S.LastCleared") && RoslynRules.HasCall(resetEnded, "S.Ended.Clear"),
            "RG-1 wiring: AIGoals.LastCleared is stored per member in AIGoals.State and cleared by ResetEnded");
        bool setGoalOrder = RoslynRules.OrderOk(setGoal,
            n => RoslynRules.CallSpan(n, "AIPlanner.NoteCleared"),
            n =>
            {
                var assign = n.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                    .FirstOrDefault(a => RoslynRules.Compact(a.Left) == "Goal" && RoslynRules.Compact(a.Right) == "g");
                return assign == null ? -1 : assign.SpanStart;
            });
        Check(RoslynRules.HasCall(clearGoal, "AIPlanner.NoteCleared") && setGoalOrder
              && RoslynRules.HasCall(setGoal, "AIPlanner.IsAnswerSource"),
            "RG-1 wiring: ClearGoal without a result and SetGoal over a running goal (before it is replaced) record the end (NoteCleared)");
        Check(RoslynRules.HasCall(noteCleared, "K3SideOwns") && RoslynRules.HasAssignmentTo(noteCleared, "r.SameAgain")
              && RoslynRules.HasAssignmentTo(sr, "LastEnd")
              && RoslynRules.HasCall(noteCleared, "AIStepResult.Cleared") && RoslynRules.HasCall(noteCleared, "AIStepResult.OrdersOf")
              && RoslynRules.HasCall(decideNow, "AIStepResult.TakeCleared")
              && RoslynRules.HasCall(coreGoal, "ReferenceEquals") && RoslynRules.HasMemberAccess(coreGoal, "g.LastEnd")
              && !sr.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv => RoslynRules.MatchesCall(inv, "ReferenceEquals") && RoslynRules.HasMemberAccess(inv.ArgumentList, "S.Last")),
            "RG-1 wiring: NoteCleared (not the K3 side gather; the step's words or the goal's), RecordLast writes the last end, the Orphaned takeover, heldWhy on the last end");
        bool settleOrder = RoslynRules.OrderOk(settle,
            n => RoslynRules.CallSpan(n, "K3SideOwns"),
            n => RoslynRules.CallSpan(n, "HostStoreGoOn"),
            n => RoslynRules.CallSpan(n, "RunSteps"));
        var k3File = RoslynRules.Parse("AIPlanner.CraftK3.cs");
        Check(settleOrder && RoslynRules.HasCall(goals, "ClearGoal")
              && RoslynRules.HasCall(k3File, "AIGoals.ClearGoal") && RoslynRules.HasMemberAccess(k3File, "EndBy.Code"),
            "RG-1 the two ends not recorded (named exceptions): the K3 side gather (no result, no By, NoteCleared skips K3SideOwns) and a host store going on (Settle returns before RecordLast)");
        // who ended it, at each ClearGoal without a result
        var cmds = RoslynRules.Parse("AIBody.Commands.cs");
        var mats = RoslynRules.Parse("AIPlanner.Materials.cs");
        var cask = RoslynRules.Parse("AIPlanner.CraftAsk.cs");
        var share = RoslynRules.Parse("AIPlanner.Share.cs");
        Check(RoslynRules.HasCall(cmds, "AIBrain.ClearGoal") && RoslynRules.HasMemberAccess(cmds, "EndBy.Host")
              && RoslynRules.HasStringLiteral(goals, "/ai goal 없음", false) && RoslynRules.HasMemberAccess(goals, "EndBy.Host")
              && RoslynRules.HasMemberAccess(pl, "EndBy.Hold") && RoslynRules.HasMemberAccess(pl, "EndBy.Upper")
              && RoslynRules.HasMemberAccess(mats, "EndBy.Upper") && RoslynRules.HasMemberAccess(mats, "EndBy.Code")
              && RoslynRules.CountMemberAccess(cask, "EndBy.Code") >= 2
              && RoslynRules.HasMemberAccess(share, "EndBy.Code")
              && RoslynRules.HasAssignmentTo(pl, "ClearedBy"),
            "RG-1 By at every ClearGoal without a result: Host (/ai stop, /ai goal 없음) · Hold · Upper (two) · Code (four); the Orphaned result reads it from LastCleared");
        Check(RoslynRules.HasAssignmentTo(plReset, "S.LastEnd") && RoslynRules.HasAssignmentTo(plReset, "S.LastDecision") && RoslynRules.HasCall(plReset, "S.Orders.Clear"),
            "RG-1 a reset clears the last end and the last decision with the last result");
    }

    // ---- RG-2: the shown words and the key words
    static void Rg2()
    {
        StepEndIn In(StepPath p, string step, bool fromGoal, string goalStep) => new StepEndIn { Path = p, Step = step, Source = "llm:gpt#4", GoalDo = "gather", InPlan = true, PlanAt = 1, PlanOf = 2, FromGoal = fromGoal, GoalStep = goalStep, Detail = "d", DoneN = -1, GroundCut = -1, HeldCut = -1 };
        var done = AIStepResult.Decide(In(StepPath.Finished, "나무(Wood) 10개 모으기", true, "gather Wood 10"));
        var code = AIStepResult.Decide(In(StepPath.Finished, "기지 상자에 Wood 보관", true, "store Wood base (코드: 맡기기)"));
        var off = AIStepResult.Decide(In(StepPath.Finished, "나무(Wood) 10개 모으기", true, ""));
        var cannot = AIStepResult.Decide(In(StepPath.CannotStart, "craft CopperHelm 1", false, null));
        var marked = AIStepResult.Decide(In(StepPath.Finished, "store CopperOre base (미룸)", false, null));
        Check(done.Shown == "gather Wood 10" && done.Step == "나무(Wood) 10개 모으기" && code.Shown == "store Wood base (코드: 맡기기)" && off.Shown == off.Step
              && cannot.Shown == "craft CopperHelm 1" && marked.Shown == "store CopperOre base (미룸)",
            "RG-2 Shown: a plan step's goal shows its step (with the code's mark), a goal outside a plan its words; StepCannotStart / StepMet / OnGoalEnded keep their words and marks; Step (the key) is the end path's");
        Check(AIStepResult.EventLine(done, false) == "계획 1/2단계 완료: gather Wood 10" && AIStepResult.OrderNote(done) == "gather Wood 10 완료(계획 1/2단계)",
            "RG-2 events and host_order.note read Shown");
        // a plan step that ended without its goal (it could not start, its aim already held): its words with the code's mark, as other ends show it
        var x0 = In(StepPath.CannotStart, "store Wood base", false, null); x0.Shown = "store Wood base (코드: 맡기기)";
        var marked0 = AIStepResult.Decide(x0);
        Check(marked0.Shown == "store Wood base (코드: 맡기기)" && marked0.Step == "store Wood base" && AIStepResult.EventLine(marked0, false) == "계획 1/2단계 막힘: store Wood base (코드: 맡기기)" && AIStepResult.OrderNote(marked0) == "store Wood base (코드: 맡기기) 막힘(계획 1/2단계)",
            "RG-2 a step that could not start / was met already: Shown its words with the code's mark (StepShown), Step the key words");
        var goals = RoslynRules.Parse("AIGoals.cs");
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var smelt = RoslynRules.Parse("AISmelt.cs");
        var share = RoslynRules.Parse("AIPlanner.Share.cs");
        var cask = RoslynRules.Parse("AIPlanner.CraftAsk.cs");
        var setGoal = goals.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == "SetGoal" && RoslynRules.HasCall(m, "AIPlanner.StepTextOf"));
        var stepShown = RoslynRules.FindMethod(sr, "StepShown");
        var stepTextOf = RoslynRules.FindMethod(sr, "StepTextOf");
        bool stepTextBeforeAssign = RoslynRules.OrderOk(setGoal,
            n => RoslynRules.CallSpan(n, "AIPlanner.StepTextOf"),
            n =>
            {
                var assign = n.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                    .FirstOrDefault(a => RoslynRules.Compact(a.Left) == "Goal" && RoslynRules.Compact(a.Right) == "g");
                return assign == null ? -1 : assign.SpanStart;
            });
        Check(RoslynRules.HasMemberAccess(goals, "Goal.stepText") && RoslynRules.HasCall(pl, "StepShown")
              && stepTextBeforeAssign
              && RoslynRules.HasCall(stepShown, "AIPlanCode.ReportMark") && RoslynRules.HasCall(stepTextOf, "StepShown")
              && RoslynRules.HasCall(cask, "SetGoalFrom"),
            "RG-2 stepText: a goal set for the plan takes the plan's step now (StartMovedStep's SetGoalFrom too), ApplyStepExtras the step it started; EndIn carries it");
        // the key words: the modules that compare the step's words get Step (the goal's text), as before
        Check(RoslynRules.HasCall(sr, "AISmelt.UnusedAfterStep") && RoslynRules.HasCall(sr, "OverlapPutDone") && RoslynRules.HasCall(sr, "ShareAfterDone")
              && RoslynRules.HasAssignmentTo(smelt, "s.unusedText") && RoslynRules.HasMemberAccess(smelt, "s.unusedText")
              && RoslynRules.HasMemberAccess(smelt, "s.putDoneText") && RoslynRules.HasMemberAccess(smelt, "s.owedText")
              && RoslynRules.HasCall(share, "AISmelt.OwedAfterStep") && RoslynRules.HasCall(share, "PickupAfterDone"),
            "RG-2 key words: PauseNow (N7) · OverlapPutDone (G2) · ShareAfterDone (OwedAfterStep · PickupAfterDone) get r.Step, compared with the goal's text as before");
    }

    // ---- RG-3: no cut in the ten places
    static void Rg3()
    {
        string w300 = new string('가', 150) + new string('b', 150);
        // host_orders.note: an answer's why in full when not in timeline
        var orders = new AIHostOrders(); var o = new HostOrder { Id = 1, Text = "x", At = 0f, State = "받음" }; orders.Add(o, null);
        orders.ApplyAnswer("defer", null, "host_said", 1, false, OrderNoteValue.OfAnswer(7, w300), w300, null, null);
        var gOrd = Facts(); gOrd.Orders = orders; gOrd.LastDecision = new DecisionFacts { Decision = "keep", Why = w300, Report = 7, Unix = Unix, AppliedSeq = 1 };
        var oOrd = Render4Zone(gOrd);
        Check(oOrd.GetProperty("state").GetProperty("work").GetProperty("host_orders")[0].GetProperty("note").GetString() == w300
              && FindTimeline(oOrd, "my_decision").Value.GetProperty("why").GetString() == w300,
            "RG-3 host_orders.note and timeline my_decision.why carry 300-char why in full");
        // plan.stopped.why of a plan a hold stopped, why_ended of a hold / a skipped soft step / an empty take / a skipped chest
        var q = new AIPlanQueue(); q.Set("llm:a#1", new List<PlanStep> { new PlanStep("gather", "Wood", 1) }); q.Stop("hold: " + w300);
        Check(q.ReportJson(s => s).Contains("hold: " + w300), "RG-3 plan.stopped.why: the hold's why in full");
        var hold = AIStepResult.Cleared("cancelled", EndBy.Hold, w300, "gather Wood 1", "llm:a#1", 0f, Unix, null);   // the hold's Said: its why without the record's head
        var soft = AIStepResult.Decide(new StepEndIn { Path = StepPath.SoftFail, Step = "store Wood base (코드: 맡기기)", Detail = "맡기기 건너뜀 — " + w300, DoneN = -1, GroundCut = -1, HeldCut = -1 });
        var empty = AIStepResult.Decide(new StepEndIn { Path = StepPath.EmptyPass, Step = "take Wood 1", Detail = w300, DoneN = -1, GroundCut = -1, HeldCut = -1 });
        var chest = AIStepResult.Decide(new StepEndIn { Path = StepPath.Finished, Step = "store Wood base (상자 건너뜀)", Detail = "상자 건너뜀 — " + w300, DoneN = -1, GroundCut = -1, HeldCut = -1 });
        Check(AIStepResult.WhyEnded(hold, Unix).EndsWith(" — " + w300, StringComparison.Ordinal) && !AIStepResult.WhyEnded(hold, Unix).Contains(ExpRun.UpperHoldWhy) && AIStepResult.WhyEnded(soft, Unix).EndsWith("건너뜀 — " + w300, StringComparison.Ordinal)
              && AIStepResult.WhyEnded(empty, Unix).EndsWith(w300, StringComparison.Ordinal) && AIStepResult.WhyEnded(chest, Unix).EndsWith("상자 건너뜀 — " + w300, StringComparison.Ordinal),
            "RG-3 why_ended: a hold's, a skipped soft step's, an empty take's and a skipped chest's reason in full");
        // the ten places in the source: no Trim left on them
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var share = RoslynRules.Parse("AIPlanner.Share.cs");
        var cs = RoslynRules.Parse("AIPlanner.ChestSort.cs");
        var setOrder = RoslynRules.FindMethod(pl, "SetOrder");
        var applyHold = RoslynRules.FindMethod(pl, "ApplyHold");
        var addOrderEv = RoslynRules.FindMethod(sr, "AddOrderEvent");
        var softSkip = RoslynRules.FindMethod(share, "SoftSkip");
        bool noTrimIn(SyntaxNode node) => !RoslynRules.HasCall(node, "Trim");
        Check(RoslynRules.HasCall(setOrder, "AIHostOrders.Change") && noTrimIn(setOrder)
              && RoslynRules.HasCall(pl, "OrderNoteValue.OfAnswer")
              && RoslynRules.HasCall(applyHold, "AIHostOrders.Change") && RoslynRules.HasCall(applyHold, "S.Plan.Stop")
              && RoslynRules.HasCall(applyHold, "AIGoals.ClearGoal") && noTrimIn(applyHold)
              && RoslynRules.HasCall(pl, "AddOrderEvent")
              && RoslynRules.HasCall(addOrderEv, "EventRecord.FromOrderChanged") && noTrimIn(addOrderEv)
              && RoslynRules.HasCall(softSkip, "AIPlanShare.Label") && noTrimIn(softSkip)
              && RoslynRules.HasMemberAccess(share, "StepPath.EmptyPass") && RoslynRules.HasStringLiteral(share, "빈손 꺼내기")
              && RoslynRules.HasCall(cs, "AIChestSort.FormatPlace") && noTrimIn(cs),
            "RG-3 the ten places of 2-5 carry their words whole (no Trim)");
    }

    // ---- RG-5: one wall clock for the ended things
    static void Rg5()
    {
        var g = Facts(); g.Real = false; g.By = "none";
        g.LastEnd = Result("store CopperOre base", "llm:gpt#3", at: 100f, agoS: 42);   // its realtime says 400 s ago, its wall clock 42
        g.LastDecision.Unix = Unix - 77; g.LastDecision.At = 1f; g.LastDecision.AppliedSeq = 2;
        g.Ended[2].Unix = Unix - 9; g.Ended[2].At = 10f;
        var o = Render4Zone(g);
        Check(FindTimeline(o, "step_end").Value.GetProperty("ago_s").GetInt64() == 42
              && FindTimeline(o, "my_decision").Value.GetProperty("ago_s").GetInt64() == 77
              && o.GetProperty("recent").GetProperty("ended")[0].GetProperty("ago_s").GetInt64() == 9,
            "RG-5 timeline step_end, my_decision, and recent.ended: ago_s = report unix - end unix (not realtime)");
    }

    // ---- RG-6: an ended goal's orders = the orders it was set with ∪ the ones its source followed just before the end
    static void Rg6()
    {
        const string Src4 = "llm:gpt#4";
        int[] Ids(AIHostOrders o, string src) => o.Carried(src).ConvertAll(h => h.Id).ToArray();
        string Join(int[] a) => string.Join(",", a ?? new int[0]);
        string StepEndOrders(GoalFacts g)
        {
            var se = FindTimeline(Render4Zone(g), "step_end");
            return se.HasValue && se.Value.TryGetProperty("orders", out var v) ? v.GetRawText() : null;
        }
        GoalFacts Ended(StepResult r) { var g = Facts(); g.Real = false; g.By = "none"; g.LastEnd = r; return g; }
        GoalFacts Beside(StepResult r) { var g = Facts(); g.LastEnd = r; return g; }
        HostOrder Order(AIHostOrders l, int id, string text, string state, string src) { var o = new HostOrder { Id = id, Text = text, At = 300f + id, State = state, Source = src }; l.Add(o, null); return o; }
        StepResult EndOf(StepPath path, string step, int[] set, int[] carried, string goalStep = "gather Wood 10")
            => AIStepResult.Decide(new StepEndIn { Path = path, Step = step, Source = Src4, GoalDo = "gather", Detail = "요청 수량 확보", FromGoal = path != StepPath.CannotStart, GoalStep = path != StepPath.CannotStart ? goalStep : null,
                                                   GoalOrders = set, Carried = carried, At = 470f, Unix = Unix - 30, InPlan = true, PlanAt = 1, PlanOf = 2, DoneN = -1, GroundCut = -1, HeldCut = -1, TimelineSeq = 1 });

        Check(Join(AIStepResult.OrdersOf(new[] { 3, 1 }, new[] { 1, 4 }, null)) == "1,3,4" && AIStepResult.OrdersOf().Length == 0 && AIStepResult.OrdersOf(null, null).Length == 0,
            "RG-6 OrdersOf: every id of the lists once, the oldest first; none given: []");
        var journal = RoslynRules.FindMethod(RoslynRules.Parse("AIWText.cs"), "FieldsOfLocked");
        Check(RoslynRules.Compact(journal).Contains("!(fi.DeclaringType==typeof(AIGoal)&&fi.Name==nameof(AIGoal.ordersBeforeTransfer))"),
            "RG-6 the scene journal excludes the transient goal field");
        var memoryKeys = new[] { "ordersBeforeTransfer", "ordersSet", "ordersEnd", "orders_set", "orders_end" };
        bool NoMemoryKeys(string text) => !memoryKeys.Any(key => text.Contains(key, StringComparison.OrdinalIgnoreCase));
        foreach (string file in new[] { "Core/AIReportGoal.cs", "Core/AIStepResult.cs" })
            Check(NoMemoryKeys(RoslynRules.Compact(RoslynRules.Parse(file))), "RG-6 " + file + " keeps memory-only keys out of its data and renderers");

        // a plan step: the plan's source followed order #1 when the step's goal was set and still at its end; Settle's OrderNote closes it after
        {
            var l = new AIHostOrders(); Order(l, 1, "@ChatGPT 나무 10개", "따름", Src4);
            int[] set = Ids(l, Src4);
            var r = EndOf(StepPath.ExecBlocked, "나무(Wood) 10개 모으기", set, Ids(l, Src4));
            l.GoalEnded(Src4, false, r, null);
            Check(Join(r.Orders) == "1" && l.Find(1).State == "막힘" && Ids(l, Src4).Length == 0 && StepEndOrders(Ended(r)) == "[1]" && StepEndOrders(Beside(r)) == "[1]",
                $"RG-6 a plan step: its result's orders [1] (set ∪ at Decide), kept after Settle closes the order; timeline step_end carries them ({StepEndOrders(Ended(r))})");
        }
        // a host /ai goal: set with its own order; ended by a result, and replaced by the next /ai goal (the end is recorded before OnHostGoal stops the order)
        {
            var l = new AIHostOrders(); Order(l, 5, "/ai goal gather Wood 5", "따름", "host");
            int[] set = Ids(l, "host");
            var done = AIStepResult.Decide(new StepEndIn { Path = StepPath.Finished, Step = "나무(Wood) 5개 모으기", Source = "host", FromGoal = true, GoalStep = "", GoalOrders = set, Carried = Ids(l, "host"), At = 470f, Unix = Unix - 30, DoneN = -1, GroundCut = -1, HeldCut = -1, TimelineSeq = 1 });
            var replaced = AIStepResult.Cleared("replaced", EndBy.Replace, "새 목표: 구리 광석(CopperOre) 5개 모으기", "나무(Wood) 5개 모으기", "host", 470f, Unix - 30, AIStepResult.OrdersOf(set, Ids(l, "host"), null), timelineSeq: 1);
            AIHostOrders.Change(l.Find(5), "멈춤", "호스트가 새 /ai goal로 바꿈", "host /ai goal", null);   // OnHostGoal, after the end was recorded
            var goals = RoslynRules.Parse("AIGoals.cs");
            var setGoal = goals.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Single(m => m.Identifier.ValueText == "SetGoal" && RoslynRules.HasCall(m, "AIPlanner.OnHostGoal"));
            bool notedBeforeHost = RoslynRules.OrderOk(setGoal,
                n => RoslynRules.CallSpan(n, "AIPlanner.NoteCleared"),
                n => RoslynRules.CallSpan(n, "AIPlanner.OnHostGoal"));
            Check(Join(set) == "5" && Join(done.Orders) == "5" && Join(replaced.Orders) == "5" && StepEndOrders(Ended(done)) == "[5]" && StepEndOrders(Beside(replaced)) == "[5]" && notedBeforeHost,
                "RG-6 a host /ai goal: its order #5 on its end and on its replace (SetGoal records the end before OnHostGoal stops the order)");
        }
        // /ai stop: Disable closes every open order (멈춤) before the goal is cleared — the stop reads them first and passes them on
        {
            var l = new AIHostOrders(); Order(l, 1, "@ChatGPT 나무 10개", "따름", Src4);
            int[] set = new int[0];   // the goal was set before the order was followed (a keep answer's follow): only the end reads it
            int[] before = Ids(l, Src4);
            string owed = null, endedSrc = null; bool next = false, watch = false;
            var stopRes = AIPlanStop.Apply(new AIPlanQueue(), l, "/ai stop", null, ref owed, ref endedSrc, ref next, ref watch, out bool stopAny);
            string ev = stopAny ? AIPlanStop.EventText(stopRes.Why, stopRes.ClosedIds, stopRes.HadPlan) : null;
            int[] after = Ids(l, Src4);
            var lost = AIStepResult.Cleared("cancelled", EndBy.Host, "/ai stop", "gather Wood 10", Src4, 470f, Unix - 5, AIStepResult.OrdersOf(set, after, null), timelineSeq: 1);
            var r = AIStepResult.Cleared("cancelled", EndBy.Host, "/ai stop", "gather Wood 10", Src4, 470f, Unix - 5, AIStepResult.OrdersOf(set, after, before), timelineSeq: 1);
            Check(ev != null && l.Find(1).State == "멈춤" && after.Length == 0 && lost.Orders.Length == 0 && Join(r.Orders) == "1" && StepEndOrders(Ended(r)) == "[1]" && r.Word == "호스트가 취소",
                $"RG-6 /ai stop: read after Disable the orders are [] (closed); read before it the end carries orders [1] ({StepEndOrders(Ended(r))})");
            var cmds = RoslynRules.Parse("AIBody.Commands.cs");
            var goals = RoslynRules.Parse("AIGoals.cs");
            var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
            var stopCmd = cmds.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Single(m => RoslynRules.HasCall(m, "AIPlanner.Disable"));
            bool stopOrder = RoslynRules.OrderOk(stopCmd,
                n => RoslynRules.CallSpan(n, "AIPlanner.CarriedIds"),
                n => RoslynRules.CallSpan(n, "AIPlanner.Disable"),
                n => RoslynRules.CallSpan(n, "AIBrain.ClearGoal"));
            var noteCleared = RoslynRules.FindMethod(sr, "NoteCleared");
            var carriedIds = RoslynRules.FindMethod(sr, "CarriedIds");
            Check(stopOrder && RoslynRules.HasCall(goals, "AIPlanner.NoteCleared")
                  && RoslynRules.HasCall(noteCleared, "AIStepResult.OrdersOf")
                  && RoslynRules.HasCall(carriedIds, "S.Orders.Carried"),
                "RG-6 /ai stop wiring: the orders read before Disable, passed in GoalEnd.Orders to ClearGoal, NoteCleared adds them to the set ones and the ones followed now");
        }
        // a step that could not start: no goal ran — the orders its source followed at Decide
        {
            var l = new AIHostOrders(); Order(l, 3, "@ChatGPT 상자에 넣어", "따름", Src4);
            var r = EndOf(StepPath.CannotStart, "store Wood base", null, Ids(l, Src4));
            var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
            var pl = RoslynRules.Parse("AIPlanner.cs");
            var decideNow = RoslynRules.FindMethod(sr, "DecideNow");
            var scs = RoslynRules.FindMethod(pl, "StepCannotStart");
            Check(Join(r.Orders) == "3" && r.Shown == "store Wood base" && StepEndOrders(Ended(r)) == "[3]"
                  && RoslynRules.HasAssignmentTo(decideNow, "x.Carried") && RoslynRules.HasCall(decideNow, "CarriedIds")
                  && RoslynRules.HasCall(scs, "DecideNow") && RoslynRules.HasMemberAccess(scs, "StepPath.CannotStart"),
                "RG-6 a step that could not start: the orders followed at Decide (DecideNow reads them for every result)");
        }
        // an order a keep answer's follow joined while the goal ran: bound through ApplyAnswer + BindKeepFollow (never manually assigned)
        {
            var l = new AIHostOrders(); Order(l, 1, "@ChatGPT 나무 10개", "따름", Src4);
            int[] set = Ids(l, Src4);
            var joined = Order(l, 4, "@ChatGPT 돌도 챙겨", "받음", "");
            l.ApplyAnswer("follow", null, "host_said", 4, false, OrderNoteValue.OfAnswer(6, "나무와 함께"), "keep follow", null, null, out var expFollow);
            bool bound = l.BindKeepFollow(expFollow, HeldAnswerOutcome.NotHandled, Src4, null, null);
            var r = EndOf(StepPath.Finished, "나무(Wood) 10개 모으기", set, Ids(l, Src4));
            var held = AIStepResult.Cleared("cancelled", EndBy.Hold, "체력이 낮아 기지부터", "gather Wood 10", Src4, 470f, Unix - 30, AIStepResult.OrdersOf(set, Ids(l, Src4), null), timelineSeq: 1);
            var pl = RoslynRules.Parse("AIPlanner.cs");
            var applyHold = RoslynRules.FindMethod(pl, "ApplyHold");
            bool clearBeforePutOff = RoslynRules.OrderOk(applyHold,
                n => RoslynRules.CallSpan(n, "AIGoals.ClearGoal"),
                n => RoslynRules.CallSpan(n, "S.Orders.PutOff"));
            Check(bound && joined.Source == Src4 && Join(set) == "1" && Join(r.Orders) == "1,4" && Join(held.Orders) == "1,4" && StepEndOrders(Beside(r)) == "[1,4]" && clearBeforePutOff,
                $"RG-6 an order followed while the goal ran (keep): bound via BindKeepFollow and carried with the set one ({Join(r.Orders)}); a hold clears the goal before it puts the orders off");
            var memory = new ExpEndExtra();
            memory.SelectOrders(true, set, r.ToGoalEnd().Orders, null, Ids(l, Src4));
            var snapshot = GoalFacts.CloneSnapshot(Beside(r));
            var report = Render4Zone(snapshot);
            var side = JsonDocument.Parse(AIReportGoal.BridgeJson(snapshot, Esc, AIReportFourZone.Render(new FourZoneInput { Goal = snapshot, NowT = snapshot.NowT, Unix = snapshot.Unix, Esc = Esc }).Exposure)).RootElement;
            var result = JsonSerializer.SerializeToElement(snapshot.LastEnd, new JsonSerializerOptions { IncludeFields = true });
            Check(Join(memory.ordersSet) == "1" && Join(memory.ordersEnd) == "1,4"
                && FindTimeline(report, "step_end").Value.GetProperty("orders").GetRawText() == "[1,4]"
                && result.GetProperty("Orders").GetRawText() == "[1,4]" && side.GetProperty("last").GetProperty("do").GetString() == "gather"
                && new[] { report, side, result }.All(row => NoMemoryKeys(row.GetRawText())),
                "RG-6 the real result, 4-zone report and goal_facts preserve the report's union without exposing the transient field or memory snapshots");

            // 5-branch BindKeepFollow contract:
            // (1) follow omitted: existing followed/orphan order ownership untouched
            var b1 = new AIHostOrders();
            var b1Owned = Order(b1, 1, "기존 계획 지시", "따름", "llm:other#1");
            var b1Orphan = Order(b1, 2, "기존 고아", "따름", "");
            b1.ApplyAnswer(null, null, "periodic", 2, false, OrderNoteValue.OfAnswer(7, "계속"), "keep", null, null, out var exp1);
            b1.BindKeepFollow(exp1, HeldAnswerOutcome.Resumed, "llm:gpt#9", null, null);
            Check(b1Owned.Source == "llm:other#1" && b1Orphan.Source == "" && b1Orphan.State == "따름",
                "RG-6 keep/ask follow omitted leaves existing followed orders untouched");

            // (2a) Resumed: explicit follow binds to resumed plan source; another plan's owned order stays untouched
            var b2 = new AIHostOrders();
            var b2Other = Order(b2, 1, "다른 계획", "따름", "llm:other#1");
            var b2Stuck = Order(b2, 2, "막힌 지시", "막힘", "");
            b2.ApplyAnswer("follow", new Dictionary<int, string> { [1] = "follow" }, "goal_stalled", 2, false, OrderNoteValue.OfAnswer(8, "다시 시도"), "keep", null, null, out var exp2);
            b2.BindKeepFollow(exp2, HeldAnswerOutcome.Resumed, "llm:gpt#4", null, null);
            var b2Blocked = EndOf(StepPath.ExecBlocked, "나무(Wood) 10개 모으기", Ids(b2, "llm:gpt#4"), Ids(b2, "llm:gpt#4"));
            b2.GoalEnded("llm:gpt#4", false, b2Blocked, null);
            Check(b2Other.Source == "llm:other#1" && Join(b2Blocked.Orders) == "2" && b2Stuck.State == "막힘",
                "RG-6 Resumed binds explicit follow to resumed plan source (propagating to goal.orders and 막힘 on failure) while keeping other-plan ownership");

            // (2b) AcceptedNext: explicit follow binds to resumed plan source for the next step and transitions to 막힘 on failure
            var b3 = new AIHostOrders();
            var b3Other = Order(b3, 1, "다른 계획", "따름", "llm:other#1");
            var b3Next = Order(b3, 2, "후속 단계 지시", "막힘", "");
            b3.ApplyAnswer("follow", new Dictionary<int, string> { [1] = "follow" }, "goal_stalled", 2, false, OrderNoteValue.OfAnswer(8, "다음 단계 진행"), "keep", null, null, out var exp3);
            bool b3Bound = b3.BindKeepFollow(exp3, HeldAnswerOutcome.AcceptedNext, "llm:gpt#5", null, null);
            string b3SrcBeforeFail = b3Next.Source;
            var b3Blocked = EndOf(StepPath.ExecBlocked, "호스트 따라가기", Ids(b3, "llm:gpt#5"), Ids(b3, "llm:gpt#5"));
            b3.GoalEnded("llm:gpt#5", false, b3Blocked, null);
            Check(b3Bound && b3Other.Source == "llm:other#1" && b3SrcBeforeFail == "llm:gpt#5" && Join(b3Blocked.Orders) == "2" && b3Next.State == "막힘",
                "RG-6 AcceptedNext binds explicit follow to resumed plan source (propagating to goal.orders and 막힘 on failure) while keeping other-plan ownership");

            // (3) AcceptedClosed / no target: newly-followed empty-source order reverts to 미룸 with noteRejected (zero orphans)
            var b4 = new AIHostOrders();
            var b4Order = Order(b4, 3, "마지막 단계 지시", "막힘", "");
            string rej4 = null;
            b4.ApplyAnswer("follow", null, "goal_stalled", 3, false, OrderNoteValue.OfAnswer(9, "받아들임"), "accept", null, null, out var exp4);
            b4.BindKeepFollow(exp4, HeldAnswerOutcome.AcceptedClosed, null, null, msg => rej4 = msg);
            Check(b4Order.State == "미룸" && b4Order.Source == null && rej4 != null,
                "RG-6 AcceptedClosed / no target reverts newly-followed order to 미룸 without leaving an orphan");

            // (4) Rejected held answer: never binds to held plan source, reverts newly-followed order to 미룸, preserves existing owner
            var b5 = new AIHostOrders();
            var b5Owned = Order(b5, 1, "다른 계획", "따름", "llm:other#2");
            var b5New = Order(b5, 2, "재개 거절 지시", "막힘", "");
            string rej5 = null;
            b5.ApplyAnswer("follow", new Dictionary<int, string> { [1] = "follow" }, "goal_stalled", 2, false, OrderNoteValue.OfAnswer(10, "거절"), "keep", null, null, out var exp5);
            b5.BindKeepFollow(exp5, HeldAnswerOutcome.Rejected, "llm:gpt#4", null, msg => rej5 = msg);
            Check(b5Owned.Source == "llm:other#2" && b5Owned.State == "따름" && b5New.State == "미룸" && b5New.Source == null && rej5 != null,
                "RG-6 Rejected held answer never binds to held source and reverts newly-followed order to 미룸");
        }
        // every goal keeps the orders it was set with (not only a counted one); the end of a running goal reads them (EndIn); a down goal has no end's orders
        {
            var goals = RoslynRules.Parse("AIGoals.cs");
            var setGoal = goals.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Single(m => m.Identifier.ValueText == "SetGoal" && RoslynRules.HasAssignmentTo(m, "g.hostOrders"));
            bool hostOrdersUnconditional = !setGoal.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
                RoslynRules.HasMemberAccess(i.Condition, "g.countIs") && RoslynRules.HasAssignmentTo(i.Statement, "g.hostOrders"));
            var g = Facts(); g.Real = false; g.By = "none"; g.DownGoal = "구리 광석(CopperOre) 5개 모으기";
            Check(RoslynRules.HasCall(setGoal, "AIPlanner.Cur.Orders.Carried") && hostOrdersUnconditional
                  && RoslynRules.HasMemberAccess(goals, "Goal.hostOrders")
                  && RoslynRules.HasMemberAccess(goals, "GoalKind.Gather") && RoslynRules.HasMemberAccess(goals, "GoalKind.Craft")
                  && StepEndOrders(g) == null && StepEndOrders(Ended(null)) == null,
                "RG-6 every goal keeps its set orders (recent_ended still rows only gather / craft); EndIn passes them; no end or empty orders: no orders key");
        }
        // B8: body report_unix is the report's Gather clock (ReportFacts.Unix, returned on BuiltReport); B3: a reset clears the last end and decision
        {
            var gf = RoslynRules.Parse("AIPlanner.GoalFacts.cs");
            var pl = RoslynRules.Parse("AIPlanner.cs");
            var plDel = RoslynRules.Parse("AIPlanner.Delivery.cs");
            var plEv = RoslynRules.Parse("AIPlanner.Events.cs");
            var rp = RoslynRules.Parse("AIPlanReport.cs");
            var rg = RoslynRules.Parse("AIReportGather.cs");
            var plReset = RoslynRules.FindMethod(pl, "Reset");
            var plState = pl.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "State");
            Check(RoslynRules.HasMemberAccess(gf, "f.NowT") && RoslynRules.HasMemberAccess(gf, "f.Unix")
                  && rp.DescendantNodes().OfType<ClassDeclarationSyntax>().Any(c => c.Identifier.ValueText == "BuiltReport")
                  && RoslynRules.FindMethod(rp, "BuildReport") != null
                  && RoslynRules.HasMemberAccess(rp, "f.Unix")
                  && RoslynRules.HasAssignmentTo(rg, "F.ReportId") && RoslynRules.HasAssignmentTo(rg, "reportId")
                  && !RoslynRules.HasIdentifier(plState, "ReportGoal") && !RoslynRules.HasIdentifier(plState, "ReportGear") && !RoslynRules.HasIdentifier(plState, "ReportStock")
                  && !RoslynRules.HasMemberAccess(pl, "S.ReportGoal") && !RoslynRules.HasMemberAccess(pl, "S.ReportGear") && !RoslynRules.HasMemberAccess(pl, "S.ReportStock"),
                "RG-6 B8: body report_unix = BuiltReport.Unix from Gather, reportId is written via out immediately on increment, and State has no Report* snapshot fields");
            Check(RoslynRules.HasAssignmentTo(plReset, "S.LastEnd") && RoslynRules.HasAssignmentTo(plReset, "S.LastDecision"),
                "RG-6 B3: AIPlanner.Reset clears the last end and the last decision (WORLDSWAP too)");
            var plTrees = new[] { pl, plDel, plEv };
            bool hasClearEventsAfterCalls = plTrees.Any(t => t.DescendantNodes().OfType<BlockSyntax>().Any(b =>
            {
                for (int i = 0; i + 1 < b.Statements.Count; i++)
                    if (RoslynRules.HasIdentifier(b.Statements[i], "Calls") && RoslynRules.HasCall(b.Statements[i + 1], "ClearEvents")) return true;
                return false;
            }));
            Check(RoslynRules.HasCall(rg, "AIPlanner.TakeEventsForReport")
                  && RoslynRules.HasCall(rg, "AIPlanner.EventsFactsGather")
                  && RoslynRules.HasAssignmentTo(rg, "F.SentChestHostGen")
                  && RoslynRules.HasCall(rp, "AIReportFourZone.Render")
                  && RoslynRules.HasMemberAccess(rp, "f.ChatFacts") && RoslynRules.HasMemberAccess(rp, "f.SentChestHostGen")
                  && !hasClearEventsAfterCalls
                  && RoslynRules.HasMemberAccess(plDel, "d.ChestHostGenSnapshot") && RoslynRules.HasAssignmentTo(plDel, "S.ChestHostEvent")
                  && RoslynRules.FindMethod(plDel, "SettleDelivery") != null
                  && RoslynRules.FindMethod(plDel, "SendHeldRequest") != null
                  && RoslynRules.FindMethod(plDel, "FinishAnswer") != null
                  && RoslynRules.HasMemberAccess(plDel, "S._inAnswer")
                  && RoslynRules.HasAssignmentTo(plReset, "S._inAnswer"),
                "RG-6 delivery settlement captures TakenEvents/EventsFacts/ChatFacts/ChestHostGenSnapshot, settles only via SettleDelivery, and FinishAnswer guards synchronous Report via _inAnswer");
        }
    }

    // ---- RG-8: result words by stored EndBy value match legacy record conversion on load
    static void Rg8()
    {
        var pairs = new (EndBy by, string cause, string word)[]
        {
            (EndBy.Host, "/ai stop", "호스트가 취소"), (EndBy.Host, "/ai goal 없음", "호스트가 취소"),
            (EndBy.Hold, ExpRun.UpperHoldWhy + "기다림", "내려놓음(hold)"),
            (EndBy.Upper, "새 계획을 받았으나 1단계를 시작할 수 없어 하던 목표를 끝냄", "코드가 바꿈"),
            (EndBy.Code, "실행기 막힘 직전 재확인: 준비 단계를 넣어 다시 시작", "코드가 바꿈"), (EndBy.Code, "먼저 하던 뒤 단계를 원래 차례로 되돌림", "코드가 바꿈"),
            (EndBy.Code, "제련 기다리는 동안 뒤 단계 먼저", "코드가 바꿈"), (EndBy.Code, "공용: 가방의 남의 몫을 먼저 맡김 — 맡기기 단계를 앞에 넣어 다시 시작", "코드가 바꿈"),
            (EndBy.None, "꺼내기 미룸: x", "코드가 바꿈"),
        };
        bool ok = true; string bad = "";
        foreach (var p in pairs)
        {
            string byValue = AIStepResult.OutcomeWord("cancelled", p.by), expBy = ExpReport.OutcomeKo("cancelled", p.by);
            var legacyJson = $"{{\"run\":\"r1\",\"key\":\"gather:Wood\",\"outcome\":\"cancelled\",\"cause\":{ExpJson.S(p.cause)}}}";
            var legacy = ExpRun.From(ExpJson.Parse(legacyJson) as Dictionary<string, object>);
            string expLegacy = legacy != null ? ExpReport.OutcomeKo(legacy.outcome, legacy.by) : "";
            if (byValue != p.word || expBy != p.word || expLegacy != p.word) { ok = false; bad += $" {p.by}:{byValue}/{expBy}/{expLegacy}"; }
        }
        foreach (var o in new[] { "completed", "blocked", "exhausted", "replaced", "system", "unknown", "empty" })
        {
            string baseWord = AIStepResult.OutcomeWord(o, EndBy.None);
            foreach (var by in new[] { EndBy.None, EndBy.Host, EndBy.Hold, EndBy.Code, EndBy.Upper, EndBy.Replace })
                if (AIStepResult.OutcomeWord(o, by) != baseWord || ExpReport.OutcomeKo(o, by) != baseWord) { ok = false; bad += $" {o}/{by}"; }
        }
        Check(ok && AIStepResult.OutcomeWord("replaced", EndBy.Replace) == ExpReport.OutcomeKo("replaced"), "RG-8 OutcomeWord(outcome, by) and ExpReport.OutcomeKo(outcome, by) agree with legacy load conversion across all 9 pairs" + bad);
        var core = RoslynRules.Parse("Core/AIStepResult.cs");
        bool hasCauseOutcomeWord = core.DescendantNodes().OfType<MethodDeclarationSyntax>().Any(m =>
            m.Identifier.ValueText == "OutcomeWord" && m.ParameterList.Parameters.Count == 2
            && m.ParameterList.Parameters[1].Type.ToString() == "string");
        Check(!hasCauseOutcomeWord && !RoslynRules.HasIdentifier(core, "ByOfCause")
              && RoslynRules.HasMemberAccess(core, "x.ClearedBy") && RoslynRules.HasCall(core, "OutcomeWord"),
            "RG-8 AIStepResult drops cause-based OutcomeWord/ByOfCause; result words select solely by EndBy value");
    }

    // ---- RG-9: body goal_facts — the values the bridge's fact lines take beside the report
    static void Rg9()
    {
        JsonElement Side(GoalFacts g) => JsonDocument.Parse(AIReportGoal.BridgeJson(g, Esc, AIReportFourZone.Render(new FourZoneInput { Goal = g, NowT = g.NowT, Unix = g.Unix, Esc = Esc }).Exposure)).RootElement;
        string StepsOf(JsonElement j)
        {
            var l = new List<string>();
            foreach (var s in j.GetProperty("plan").EnumerateArray())
                l.Add($"{s.GetProperty("at").GetString()}/{s.GetProperty("do").GetString()}/{s.GetProperty("item").GetString()}/{s.GetProperty("count").GetInt32()}/{s.GetProperty("count_is").GetString()}/{s.GetProperty("mode").GetString()}");
            return string.Join(" | ", l);
        }
        List<PlanStep> Four() => new List<PlanStep> { new PlanStep("gather", "Wood", 10), new PlanStep("craft", "WoodHelm", 2) { CountIs = "more" }, new PlanStep("smelt", "CopperBar", 5, "station:Furnace@3,4", mode: "take"), new PlanStep("home", null, 0) };
        GoalFacts With(Action<GoalFacts> f)
        {
            var g = Facts(); g.Plan.Set("llm:gpt#4", Four()); g.Do = "gather"; g.Item = "Wood";
            g.Orders.Find(2).Goal = new OrderGoal { Do = "gather", Item = "Wood", Count = 5 };
            f?.Invoke(g);
            g.Steps = AIReportGoal.StepsOf(g.Plan); g.SideOrders = AIReportGoal.OrdersOf(g.Orders, g.NowT);
            return g;
        }
        string Want(string at) => $"{at}/craft/WoodHelm/2/more/ | {at}/smelt/CopperBar/5//take | {at}/home//0//";

        var g0 = With(null); var j = Side(g0); var plan = Render4Zone(g0).GetProperty("state").GetProperty("work").GetProperty("plan");
        var now = j.GetProperty("now");
        Check(j.GetProperty("v").GetInt32() == AIReportGoal.SideV && AIReportGoal.SideV == 6
              && j.GetProperty("shown_fail_refs").ValueKind == JsonValueKind.Array && j.GetProperty("shown_fail_refs").GetArrayLength() == 0
              && now.GetProperty("do").GetString() == "gather" && now.GetProperty("item").GetString() == "Wood"
              && now.GetProperty("count").GetInt32() == 10 && !now.TryGetProperty("count_is", out _) && now.GetProperty("mode").GetString() == "" && now.GetProperty("slot").GetInt32() == -1,
            "RG-9 now: the running goal's kind (wire word), item, count, mode and slot (v6, shown_fail_refs)");
        var gSlot = With(g => { g.Do = "maintain"; g.Item = "CopperMiningPick"; g.Mode = "repair"; g.Slot = 14; });
        Check(Side(gSlot).GetProperty("now").GetProperty("slot").GetInt32() == 14, "RG-9 now.slot carries the running goal slot");
        var planNow = j.GetProperty("plan_now");
        Check(planNow.GetProperty("do").GetString() == "gather" && planNow.GetProperty("item").GetString() == "Wood"
              && StepsOf(j) == Want("next") && plan.GetProperty("next").GetArrayLength() == 3 && !plan.TryGetProperty("stopped", out _)
              && !j.GetProperty("plan")[0].TryGetProperty("where", out _),
            $"RG-9 plan: active plan exposes current step in plan_now and only next steps in plan[] (without where): {StepsOf(j)}");
        var o = j.GetProperty("orders");
        Check(j.GetProperty("latest_order_id").GetInt32() == 2 && o.GetArrayLength() == 2
              && o[0].GetProperty("id").GetInt32() == 1 && o[0].GetProperty("state").GetString() == "따름" && o[0].GetProperty("is_cmd").GetBoolean() == false && o[0].GetProperty("goal").ValueKind == JsonValueKind.Null
              && o[1].GetProperty("id").GetInt32() == 2 && o[1].GetProperty("state").GetString() == "받음" && o[1].GetProperty("is_cmd").GetBoolean() == true && o[1].GetProperty("ago_s").GetInt32() == (int)(g0.NowT - g0.Orders.Find(2).At) && o[1].GetProperty("goal").GetProperty("do").GetString() == "gather"
              && o[1].GetProperty("goal").GetProperty("item").GetString() == "Wood" && o[1].GetProperty("goal").GetProperty("count").GetInt32() == 5,
            "RG-9 orders: latest_order_id, id/state/text/is_cmd/ago_s/unix/goal values");
        var gs = With(g => g.Plan.Stop("hold: W10", answerReport: 10, head: "hold"));
        gs.LastDecision = new DecisionFacts { Report = 10, Decision = "hold", Order = "defer", Why = "W10", Steps = new List<PlanStep> { new PlanStep("gather", "Wood", 10) }, AppliedSeq = 1 };
        var js = Side(gs); var ps = Render4Zone(gs).GetProperty("state").GetProperty("work").GetProperty("plan");
        var stoppedEl = js.GetProperty("stopped");
        var ldEl = js.GetProperty("last_decision");
        string stoppedWhyDrawn = ps.GetProperty("stopped").GetProperty("why").GetString();
        Check(StepsOf(js) == Want("left") && js.GetProperty("plan_now").ValueKind == JsonValueKind.Null && ps.GetProperty("stopped").GetProperty("left").GetArrayLength() == 3 && !ps.TryGetProperty("next", out _)
              && stoppedEl.GetProperty("at_do").GetString() == "gather" && stoppedEl.GetProperty("at_item").GetString() == "Wood"
              && stoppedEl.GetProperty("answer_report").GetInt32() == 10
              && stoppedWhyDrawn == "hold"
              && !stoppedEl.TryGetProperty("ptr_pre", out _) && !stoppedEl.TryGetProperty("ptr_post", out _)
              && stoppedEl.GetProperty("move_blocked").GetBoolean() == false && stoppedEl.GetProperty("items").GetArrayLength() == 0
              && ldEl.GetProperty("report").GetInt32() == 10
              && ldEl.GetProperty("head").GetString() == "hold gather Wood 10, 호스트 지시 defer"
              && ldEl.GetProperty("why").GetString() == "W10"
              && !ldEl.TryGetProperty("decision", out _) && !ldEl.TryGetProperty("order", out _) && !ldEl.TryGetProperty("steps", out _),
            $"RG-9 plan stopped + last_decision: v6 omits ptr_pre/ptr_post, 4-zone stopped.why uses head when my_decision matches, last_decision keeps only report/head/why: {StepsOf(js)}");
        var gh = With(g => { g.Plan.Hold(Result("gather Wood 10", "llm:gpt#4", StepPath.ExecBlocked), 480f); }); var jh = Side(gh); var ph = Render4Zone(gh).GetProperty("state").GetProperty("work").GetProperty("plan");
        Check(gh.Plan.IsHeld && jh.GetProperty("plan_now").ValueKind == JsonValueKind.Null && StepsOf(jh) == "held/gather/Wood/10// | " + Want("left") && jh.GetProperty("plan")[0].GetProperty("slot").GetInt32() == -1
              && jh.GetProperty("stopped").GetProperty("at_do").GetString() == "gather" && jh.GetProperty("stopped").GetProperty("at_item").GetString() == "Wood"
              && jh.GetProperty("stopped").GetProperty("answer_report").GetInt32() == 0
              && ph.GetProperty("stopped").GetProperty("left").GetArrayLength() == 3,
            $"RG-9 plan: a held plan has null plan_now and includes its held step followed by plan.stopped.left (with slot) and stopped at_do/at_item: {StepsOf(jh)}");
        var gn = With(g => { g.Real = false; g.By = "none"; g.Plan.Clear(); }); var jn = Side(gn);
        Check(jn.GetProperty("now").ValueKind == JsonValueKind.Null && jn.GetProperty("plan_now").ValueKind == JsonValueKind.Null && jn.GetProperty("plan").GetArrayLength() == 0 && jn.GetProperty("stopped").ValueKind == JsonValueKind.Null && AIReportGoal.BridgeJson(null, Esc, null) == "{\"v\":0}",
            "RG-9 no goal: now null; no plan: plan_now null and no steps; no stopped: null; no goal facts at all: {\"v\":0}");
        var gq = With(g => g.LastDecision = new DecisionFacts { Report = 7, Decision = "keep", Why = "tile:1,2\"x\\y" });
        Check(Side(gq).GetProperty("last_decision").GetProperty("why").GetString() == "tile:1,2\"x\\y", "RG-9 escaped values read back verbatim");
        JsonElement LastEl(GoalFacts g) => Side(g).GetProperty("last");
        var maint = new PlanStep("maintain", "CopperMiningPick", 0, "station:SalvageAndRepairStation@-40,15", slot: 14, mode: "repair");
        var cannot = AIStepResult.Decide(new StepEndIn { Path = StepPath.CannotStart, Step = maint.Text, Source = "llm:gemini#3", GoalDo = "maintain", Detail = "ScrapPart 1개 부족(main 0/1)", DoneN = -1, GroundCut = -1, HeldCut = -1, Ended = EndedGoal.Of(maint), TimelineSeq = 1 });
        var gm = With(g => { g.Real = false; g.By = "none"; g.LastEnd = cannot; g.Plan.Hold(cannot, 480f); });
        var om = Render4Zone(gm);
        var lm = LastEl(gm);
        Check(lm.GetProperty("do").GetString() == "maintain" && lm.GetProperty("item").GetString() == "CopperMiningPick" && lm.GetProperty("mode").GetString() == "repair" && lm.GetProperty("slot").GetInt32() == 14
              && lm.GetProperty("where").GetString() == "station:SalvageAndRepairStation@-40,15"
              && lm.GetProperty("outcome").GetString() == "blocked"
              && lm.GetProperty("in_timeline").GetBoolean()
              && !lm.TryGetProperty("by", out _) && !lm.TryGetProperty("ptr_pre", out _) && !lm.TryGetProperty("ptr_post", out _)
              && lm.GetProperty("answer_report").GetInt32() == 0
              && lm.GetProperty("move_blocked").GetBoolean() == false && lm.GetProperty("items").GetArrayLength() == 0
              && FindTimeline(om, "step_end").Value.GetProperty("step").GetString() == maint.Text && Side(gm).GetProperty("now").ValueKind == JsonValueKind.Null,
            $"RG-9 last: a held plan's maintain step carries v6 where/outcome/in_timeline without ptr_pre/ptr_post: {lm.GetRawText()}");
        var goalEnd = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "장비 정비 repair 1회 · item=WoodSword · slot=6", Source = "host", GoalDo = "maintain", DoneN = -1, GroundCut = -1, HeldCut = -1, FromGoal = true,
            Ended = new EndedGoal { Do = "maintain", Item = "WoodSword", Mode = "repair", Slot = 6 } });
        var known = AIStepResult.Cleared("cancelled", EndBy.Hold, "", "gather Wood 10", "llm:gpt#4", 470f, Unix, null, timelineSeq: 1); known.Answer = 10; known.AnswerWhy = "W10"; known.Ended = new EndedGoal { Do = "gather", Item = "Wood" };
        var orphan = AIStepResult.Decide(new StepEndIn { Path = StepPath.Orphaned, Step = "gather Wood 10", Source = "llm:gpt#4", GoalDo = "gather", Detail = "목표가 계획 밖에서 지워짐", DoneN = -1, GroundCut = -1, HeldCut = -1 });
        AIStepResult.TakeCleared(orphan, known);
        var bare = Result("store CopperOre base", "llm:gpt#3");
        var gPtr = With(g => { g.LastEnd = known; g.LastDecision = new DecisionFacts { Report = 10, Decision = "hold", Why = "W10", AppliedSeq = 1 }; });
        var lPtr = LastEl(gPtr);
        var hiddenExp = new FourZoneExposure { LastEndInTimeline = false };
        hiddenExp.ShownFailRefs.Add(777);
        var gExp = With(g => { g.LastEnd = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "gather Wood 10", Source = "llm:gpt#4", GoalDo = "gather", Detail = "나무 없음", DoneN = -1, GroundCut = -1, HeldCut = -1, DirectFailActId = 555 }); g.LastEnd.FailRefIds = new[] { 555L }; });
        var jExp = JsonDocument.Parse(AIReportGoal.BridgeJson(gExp, Esc, hiddenExp)).RootElement;
        Check(LastEl(With(g => g.LastEnd = goalEnd)).GetProperty("slot").GetInt32() == 6
              && !lPtr.TryGetProperty("by", out _) && lPtr.GetProperty("outcome").GetString() == "cancelled"
              && lPtr.GetProperty("where").GetString() == "" && lPtr.GetProperty("in_timeline").GetBoolean()
              && !lPtr.TryGetProperty("ptr_pre", out _) && !lPtr.TryGetProperty("ptr_post", out _)
              && lPtr.GetProperty("answer_report").GetInt32() == 10
              && !jExp.GetProperty("last").GetProperty("in_timeline").GetBoolean()
              && !jExp.GetProperty("last").TryGetProperty("fail_refs", out _)
              && jExp.GetProperty("shown_fail_refs").GetArrayLength() == 1 && jExp.GetProperty("shown_fail_refs")[0].GetProperty("id").GetInt64() == 777
              && ReferenceEquals(orphan.Ended, known.Ended)
              && LastEl(With(g => g.LastEnd = bare)).GetProperty("do").GetString() == "gather"
              && LastEl(With(g => g.LastEnd = null)).ValueKind == JsonValueKind.Null,
            "RG-9 last: v6 carries where/outcome/in_timeline and exposure-driven shown_fail_refs without ptr_pre/ptr_post");
        var ok0 = EndedGoal.Of(new PlanStep("gather", "null", 3));
        Check(EndedGoal.Of(null) == null && ok0.Item == "" && ok0.Slot == -1 && ok0.Mode == "", "RG-9 EndedGoal.Of: a step's do, item (none: \"\"), mode and slot (-1 none)");

        var pl = RoslynRules.Parse("AIPlanner.cs");
        var plDel = RoslynRules.Parse("AIPlanner.Delivery.cs");
        var gf = RoslynRules.Parse("AIPlanner.GoalFacts.cs");
        var rp = RoslynRules.Parse("AIPlanReport.cs");
        var goals = RoslynRules.Parse("AIGoals.cs");
        var coreGoal = RoslynRules.Parse("Core/AIReportGoal.cs");
        var reportImpl = RoslynRules.FindMethod(plDel, "ReportImpl");
        var cloneSnap = RoslynRules.FindMethod(coreGoal, "CloneSnapshot");
        Check(RoslynRules.HasCall(reportImpl, "BuildReport") && RoslynRules.HasMemberAccess(reportImpl, "AIBrain.GoalRevision")
              && RoslynRules.HasCall(reportImpl, "AIReportGoal.BridgeJson") && RoslynRules.HasCall(reportImpl, "AIReportEvents.BridgeJson")
              && RoslynRules.HasCall(reportImpl, "AIReportGear.BridgeJson")
              && RoslynRules.HasCall(reportImpl, "AIReportVitals.BridgeJson") && RoslynRules.HasCall(reportImpl, "AIReportWorld.BridgeJson")
              && RoslynRules.HasCall(reportImpl, "AIReportStock.BridgeJson")
              && RoslynRules.HasMemberAccess(rp, "f.Goal") && RoslynRules.HasMemberAccess(rp, "f.EventsFacts")
              && RoslynRules.HasMemberAccess(rp, "f.Gear")
              && RoslynRules.HasMemberAccess(rp, "f.Stock") && RoslynRules.HasMemberAccess(rp, "f.World")
              && RoslynRules.HasCall(gf, "GoalFacts.CloneSnapshot")
              && RoslynRules.HasCall(cloneSnap, "AIPlanQueue.CloneOf") && RoslynRules.HasCall(cloneSnap, "AIHostOrders.CloneOf")
              && RoslynRules.HasCall(cloneSnap, "AIReportGoal.StepsOf") && RoslynRules.HasCall(cloneSnap, "AIReportGoal.OrdersOf")
              && RoslynRules.HasCall(gf, "AIGoalKinds.Of"),
            "RG-9 wiring: Gather takes goal/events/side facts, BuildReport returns them locally in BuiltReport, and ReportImpl serializes them beside report");
        var setGoal = goals.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == "SetGoal" && RoslynRules.HasCall(m, "AIPlanner.OnHostGoal"));
        bool goalBeforeHost = RoslynRules.OrderOk(setGoal,
            n =>
            {
                var assign = n.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                    .FirstOrDefault(a => RoslynRules.Compact(a.Left) == "Goal" && RoslynRules.Compact(a.Right) == "g");
                return assign == null ? -1 : assign.SpanStart;
            },
            n => RoslynRules.CallSpan(n, "AIPlanner.OnHostGoal"));
        var orderGoalOf = RoslynRules.FindMethod(gf, "OrderGoalOf");
        Check(RoslynRules.HasCall(pl, "OrderGoalOf") && RoslynRules.HasMemberAccess(pl, "AIPlayerSpikeMod.HostCommandSeq")
              && RoslynRules.HasStringLiteral(pl, "chat#", false) && goalBeforeHost
              && RoslynRules.HasCall(orderGoalOf, "AIGoalKinds.Of") && RoslynRules.HasMemberAccess(orderGoalOf, "g.count"),
            "RG-9 wiring: the /ai goal order keeps the goal just set (SetGoal sets Goal before OnHostGoal), a chat order none");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        Check(RoslynRules.HasCall(goals, "AIPlanner.EndedOf") && RoslynRules.HasAssignmentTo(sr, "r.Ended")
              && RoslynRules.HasCall(pl, "EndedGoal.Of") && RoslynRules.HasCall(sr, "EndedGoal.Of")
              && RoslynRules.HasMemberAccess(sr, "g.slot"),
            "RG-9 wiring: last's values — a goal's end (EndIn), a Cleared end (NoteCleared), a step that cannot start or is met already (its PlanStep)");
    }

    // ---- RG-10: single-source answer why in 4-zone rendering
    static void Rg10()
    {
        string W = "체력이 낮고 \"구리\"가 모자라 기지부터 들러 회복하고 다시 감";
        const int K = 12;
        int Count(string s, string w) { int n = 0; for (int i = s.IndexOf(w, StringComparison.Ordinal); i >= 0; i = s.IndexOf(w, i + 1, StringComparison.Ordinal)) n++; return n; }

        GoalFacts Hold(int lastDecision, out EventRecord orderEv)
        {
            var g = Facts(); g.Real = false; g.By = "none";
            var r = AIStepResult.Cleared("cancelled", EndBy.Hold, "", "gather Wood 10", "llm:gpt#4", 470f, Unix - 3, null, timelineSeq: 2);
            r.Answer = K; r.AnswerWhy = W;
            g.LastEnd = r;
            g.Plan.Stop($"hold: {W}", K, "hold");
            var orders = new AIHostOrders(); var o = new HostOrder { Id = 5, Text = "@ChatGPT 나무", At = 300f, State = "따름" }; orders.Add(o, null);
            EventRecord captured = null;
            AIHostOrders.Change(o, "미룸", OrderNoteValue.OfAnswer(K, W), "hold: " + W, (ho, was, why, ws) => captured = EventRecord.FromOrderChanged(ho, why, ws, unix: Unix - 2, goalRev: 2, causeSeq: 1, timelineSeq: 1));
            orderEv = captured;
            g.Orders = orders;
            g.LastDecision = new DecisionFacts { Decision = "hold", Order = "defer", Why = W, Report = lastDecision, Unix = Unix - 2, AppliedSeq = 1 };
            return g;
        }

        // Same answer (#12): my_decision carries W once; plan.stopped.why uses head "hold"; host_order omits redundant note
        var g12 = Hold(K, out var ev12);
        string raw12 = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Unix = Unix, NowT = Now, Goal = g12, Events = new ReportEventsFacts(new[] { ev12 }, 0, K), Esc = Esc }).ReportJson;
        var o12 = JsonDocument.Parse(raw12).RootElement;
        var dec12 = FindTimeline(o12, "my_decision").Value;
        var se12 = FindTimeline(o12, "step_end").Value;
        var ord12 = o12.GetProperty("state").GetProperty("work").GetProperty("host_orders")[0];
        Check(dec12.GetProperty("report").GetInt32() == K && dec12.GetProperty("why").GetString() == W
              && !se12.TryGetProperty("what", out _)
              && o12.GetProperty("state").GetProperty("work").GetProperty("plan").GetProperty("stopped").GetProperty("why").GetString() == "hold"
              && ord12.GetProperty("answer_report").GetInt32() == K && !ord12.TryGetProperty("note", out _)
              && Count(raw12, Esc(W)) == 1,
            $"RG-10 same answer in 4-zone: why appears once (my_decision), plan.stopped.why uses head, host_orders omits duplicate note");

        // Later answer (#13): plan.stopped.why carries full "hold: W", multiple orders sharing NoteReport #12 emit note once
        var g13 = Hold(K + 1, out _);
        var three = new HostOrder { Id = 3, Text = "@ChatGPT 돌", At = 200f, State = "따름" };
        var five = new HostOrder { Id = 5, Text = "@ChatGPT 나무", At = 300f, State = "따름" };
        var twoOrders = new AIHostOrders(); twoOrders.Add(three, null); twoOrders.Add(five, null);
        AIHostOrders.Change(three, "미룸", OrderNoteValue.OfAnswer(K, W), "hold", null);
        AIHostOrders.Change(five, "미룸", OrderNoteValue.OfAnswer(K, W), "hold: " + W, null);
        g13.Orders = twoOrders;
        var o13 = Render4Zone(g13);
        var ords13 = o13.GetProperty("state").GetProperty("work").GetProperty("host_orders");
        Check(o13.GetProperty("state").GetProperty("work").GetProperty("plan").GetProperty("stopped").GetProperty("why").GetString() == "hold: " + W
              && ords13[0].GetProperty("note").GetString() == W
              && !ords13[1].TryGetProperty("note", out _)
              && ords13[1].GetProperty("answer_report").GetInt32() == K,
            "RG-10 later answer in 4-zone: plan.stopped.why in full, and multiple orders of the same older answer emit note once");

        // Structured OrderState/Changed & HoldRefused preserve pre-clear CauseId and render clean event text
        var blocked = Result("gather Wood 10", "llm:gpt#4", StepPath.ExecBlocked, detail: "나무가 안 보임");
        var l = new AIHostOrders(); var h = new HostOrder { Id = 5, Text = "x", At = 0f, State = "따름", Source = "llm:a#5" }; l.Add(h, null);
        EventRecord lastRec = null; string capturedSource = null;
        OrderChanged cb = (o, was, why, ws) => { capturedSource = ws; lastRec = EventRecord.FromOrderChanged(o, why, ws, unix: 1000, goalRev: 2); };
        AIHostOrders.Change(h, "미룸", OrderNoteValue.OfAnswer(K, W), "hold: " + W, cb); var holdRec = lastRec; string holdSrc = capturedSource;
        var l2 = new AIHostOrders(); var d = new HostOrder { Id = 6, Text = "y", At = 0f, State = "받음" }; l2.Add(d, null);
        l2.ApplyAnswer("drop", null, "host_said", 6, false, OrderNoteValue.OfAnswer(K, W), W, cb, null); var dropRec = lastRec;
        var p = new HostOrder { Id = 7, Text = "z", At = 0f, State = "따름", Source = "llm:a#1" }; var l3 = new AIHostOrders(); l3.Add(p, null);
        l3.PutOff("llm:a#1", null, "hold로 내려놓음: 다녀올게", "hold", cb); var putRec = lastRec;
        p.State = "따름"; p.Source = "llm:a#1"; l3.GoalEnded("llm:a#1", false, blocked, cb); var resRec = lastRec;
        var refuseRec = EventRecord.OrderHoldRefused(new HostOrder { Id = 5, State = "미룸" }, K, W, HoldRunningKind.Plan, planAt: 1, planOf: 2, unix: 1002, goalRev: 2);
        Check(holdSrc == "llm:a#5" && holdRec.CauseId == "llm:a#5" && h.Source == null
              && AIReportEvents.RenderEvent(holdRec, 0, K) == $"호스트 지시 #5을 미룸(hold: {W})"
              && AIReportEvents.RenderEvent(dropRec, 0, K) == $"호스트 지시 #6을 포기({W})"
              && AIReportEvents.RenderEvent(putRec, 0, K) == "호스트 지시 #7을 미룸(hold)"
              && AIReportEvents.RenderEvent(resRec, 0, K) == "호스트 지시 #7을 막힘(따르던 단계 막힘)"
              && AIReportEvents.RenderEvent(refuseRec, 0, K) == $"호스트 부탁 #5을(를) 지금 하지 않음(미룸, hold: {W}). 하던 계획 1/2단계은(는) 그대로 계속함",
            "RG-10 structured OrderState/Changed and HoldRefused preserve pre-clear CauseId and render full event text without legacy pointers");

        // /ai stop: one event line naming every order it closed; the closings write no line each (OnOrderStopped)
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var applyHold = RoslynRules.FindMethod(pl, "ApplyHold");
        var so = new AIHostOrders(); so.Add(new HostOrder { Id = 1, Text = "a", At = 0f, State = "따름", Source = "llm:a#1" }, null); so.Add(new HostOrder { Id = 3, Text = "b", At = 0f, State = "미룸" }, null);
        var sq = new AIPlanQueue(); sq.Set("llm:a#1", new List<PlanStep> { new PlanStep("gather", "Wood", 1) });
        string ow = null, es = null; bool nx = false, hw = false; var seen = new List<int>();
        var stopRes = AIPlanStop.Apply(sq, so, "/ai stop", (o, was, why, _) => seen.Add(o.Id), ref ow, ref es, ref nx, ref hw, out bool stopAny);
        string stopEv = stopAny ? AIPlanStop.EventText(stopRes.Why, stopRes.ClosedIds, stopRes.HadPlan) : null;
        var gfStop = RoslynRules.Parse("AIPlanner.GoalFacts.cs");
        var onOrderStopped = RoslynRules.FindMethod(gfStop, "OnOrderStopped");
        Check(stopEv == "호스트가 멈춤(/ai stop, 열린 지시 2개 닫음: #1 #3, 계획 버림)" && string.Join(",", seen) == "1,3"
              && RoslynRules.HasCall(pl, "AIPlanStop.Apply") && RoslynRules.HasIdentifier(pl, "OnOrderStopped")
              && !RoslynRules.HasCall(onOrderStopped, "AddEventRecord")
              && RoslynRules.HasCall(applyHold, "AddEventRecord") && RoslynRules.HasCall(applyHold, "EventRecord.OrderHoldRefused"),
            $"RG-10 /ai stop: one event line with every order it closed ({stopEv}); the closings are logged and recorded, no line each");

        // the wiring: last_decision set before hold and set apply; 4-zone renders via AIStepResult.WhyEnded and AIPlanQueue.RenderFourZoneJson
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var goals = RoslynRules.Parse("AIGoals.cs");
        var fz = RoslynRules.Parse("Core/AIReportFourZone.cs");
        var apply = RoslynRules.FindMethod(pl, "Apply");
        bool applyOrder = RoslynRules.OrderOk(apply,
            n => RoslynRules.CallSpan(n, "OnOrder"),
            n =>
            {
                var a = n.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                    .FirstOrDefault(x => RoslynRules.Compact(x.Left) == "S.LastDecision");
                return a == null ? -1 : a.SpanStart;
            },
            n => RoslynRules.CallSpan(n, "ApplyHold"));
        int ldSpan = apply.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .FirstOrDefault(x => RoslynRules.Compact(x.Left) == "S.LastDecision")?.SpanStart ?? -1;
        int setSrcSpan = apply.DescendantNodes().OfType<VariableDeclaratorSyntax>()
            .FirstOrDefault(v => v.Identifier.ValueText == "src" && v.Initializer != null && RoslynRules.HasStringLiteral(v.Initializer, "llm:"))?.SpanStart ?? -1;
        var noteCleared = RoslynRules.FindMethod(sr, "NoteCleared");
        var isAnswerSource = RoslynRules.FindMethod(sr, "IsAnswerSource");
        var addOrderEv = RoslynRules.FindMethod(sr, "AddOrderEvent");
        var lastAnswerProp = FindProp(gfStop, "LastAnswer");
        Check(applyOrder && ldSpan >= 0 && setSrcSpan > ldSpan
              && RoslynRules.HasAssignmentTo(noteCleared, "r.Answer") && RoslynRules.HasAssignmentTo(noteCleared, "r.AnswerWhy")
              && RoslynRules.HasMemberAccess(lastAnswerProp, "S.LastDecision")
              && RoslynRules.HasMemberAccess(isAnswerSource, "LastAnswer.Report")
              && RoslynRules.HasCall(pl, "AddOrderEvent")
              && RoslynRules.HasCall(addOrderEv, "EventRecord.FromOrderChanged") && RoslynRules.HasCall(addOrderEv, "AddEventRecord") && !RoslynRules.HasCall(addOrderEv, "EventRecord.ExecObserved")
              && RoslynRules.HasCall(applyHold, "S.Plan.Stop") && RoslynRules.HasMemberAccess(applyHold, "EndBy.Hold")
              && RoslynRules.HasCall(goals, "AIPlanner.IsAnswerSource")
              && RoslynRules.HasCall(fz, "AIStepResult.WhyEnded") && RoslynRules.HasCall(fz, "AIPlanQueue.RenderFourZoneJson"),
            "RG-10 wiring: last_decision is set after the order changes and before the hold and the set apply; 4-zone renders via WhyEnded and RenderFourZoneJson");
    }
}
