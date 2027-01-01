// FARMPLAN: 기지 설계 ①단계 B6 (design.md 2026-11-15-기지설계-1단계 5.2 · 9장 B6; Core/AIFarmPlanRules.cs, Tools/core-tests/BasePlanTool.cs).
// The farm_plan text and its check (a seed not in the facts, tiles 1~200, a seed twice, keep_seeds, a total over 400, ask again
// then None), and the offline tool of the B6 run: the synthetic cases in fixtures/baseplan/b6 are what --base-plan-make-cases
// writes, every case preps, and a hand answer of each synthetic case is read to Accept with the path walked again.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class FarmPlanTests
{
    public static void Run() { Rules(); PlantedSeeds(); RootSpreads(); RootSpreadFlow(); Text(); ToolCases(); G6Wall6(); ToolCheck(); Grounds(); Fit(); FitLines(); ApplyFit(); Triggers(); FirstField(); FirstFieldWait(); FarmDone(); CutWhy(); NotKnown(); FailRest(); RiseOnly(); LazySeen(); F6Rest(); StaleLast(); HostRefused(); UnfitFact(); MemberAsk(); MemberAskSame(); MemberAskWiring(); StuckNoRoom(); LiveFixWiring(); EmptyWordsRange(); EndsSeen(); LetGo(); ExpandRules(); DeepDataRoundTrip(); ApplyDesignCarryover(); UrgentExpandAndBlockLoop(); FarmDeepAcceptAndConsumed(); FarmExpandDoneF10(); ReviewGate2Fixes(); }

    // 밭 공용 T11: the fact of seeds that fit no plan tile also when the plan is all tilled and planted (Left 0) and the member's seeds
    // are past it — seeds of other crops (BombPepperSeed 1 tile done, HeartBerrySeed in hand) or more of its own crop; plan tiles left
    // that no tile can take now (Room 0, Left > 0) are the widening's while it is on its way, else the fact too. SeedsUnfit's condition is pinned by its source and read on the plan view's counts; it
    // says the fact and how the member asks ("farm_plan": "again", before the seed list), or that a member's ask was judged for those
    // seeds already, and starts nothing itself.
    static void UnfitFact()
    {
        FarmPlanView View(int total, (string seed, int n) have, params FarmPlanTile[] tiles)
        {
            var f = new BasePlanFarm { Total = total }; f.Crops.Add(new BasePlanCrop { Seed = "BombPepperSeed", Tiles = total });
            var i = new FarmPlanViewInput { Farm = f, ZonePlots = tiles.Length, ZoneInView = tiles.Length };
            i.Tiles.AddRange(tiles);
            i.Seeds[have.seed] = have.n;
            return FarmPlanView.Make(i);
        }
        FarmPlanTile Done(int x) => new FarmPlanTile { X = x, Y = 0, Seed = "BombPepperSeed", Tilled = true, Crop = true, Mine = true, InView = true };
        bool Unfit(FarmPlanView v) => v.Stuck(false) != FarmStuck.None;   // SeedsUnfit with no widening on its way (its source below)
        var other = View(1, ("HeartBerrySeed", 2), Done(0));
        var same = View(1, ("BombPepperSeed", 3), Done(0));
        var widen = View(3, ("BombPepperSeed", 3), Done(0));
        var left = View(2, ("HeartBerrySeed", 2), Done(0), new FarmPlanTile { X = 1, Y = 0, Seed = "BombPepperSeed", Room = true, InView = true });
        string book = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarmPlotBook.cs")).Replace("\r\n", "\n");
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")).Replace("\r\n", "\n");
        Program.Check(other.Room == 0 && other.Left == 0 && other.Want == 0 && !other.Plantable && Unfit(other)
                      && same.Room == 0 && same.Left == 0 && same.Want == 0 && !same.Plantable && Unfit(same)
                      && widen.Room == 0 && widen.Left == 2 && widen.Stuck(true) == FarmStuck.None && widen.Stuck(false) == FarmStuck.NoRoom && other.Stuck(false) == FarmStuck.Tilled && left.Stuck(false) == FarmStuck.Room && left.Room == 1 && left.Want == 0 && Unfit(left)
                      && book.Contains("var stuck = s.plan.Stuck(s.plan.Room == 0 && s.plan.Left > 0 && AIBasePlan.FarmWidenLine(AIBody.TileOf(s.me)) != \"\");") && book.Contains("if (stuck == FarmStuck.None) return null;") && book.Contains("칸은 지금 일굴 수 있는 칸이 없음(기지 넓히기 일감·판단도 없음)")
                      && book.Contains("\"밭 계획 칸은 다 일궈 이 씨앗을 심을 칸 없음\"") && book.Contains("return $\"{state} — {AskAgain(kinds.Keys)}, 남은 씨앗: {seeds}\";") && book.Contains("답에 \\\"farm_plan\\\": \\\"again\\\"")
                      && book.Contains("long ago = AIBasePlan.FarmMemberAskedAgo(seeds);") && book.Contains("return ago >= 0 ? $\"이 씨앗들을 보고 {ago}분 전 이미 다시 정한 계획임\" : FarmPlanAskHint;")
                      && !book.Contains("AIBasePlan.Note") && brief.Contains("밭 계획 칸에 맞는 씨앗 없음 안내 시 답 \"farm_plan\": \"again\"으로 재설계 요청 가능(이미 재설계됨이면 생략)"),
            $"FARMPLAN F8 fact: the plan all tilled and planted, other seeds in hand (Room {other.Room} Left {other.Left}) or more of its crop (Left {same.Left}) → the fact and the ask (before the seeds; or the ask already judged); plan tiles left with unfit seeds → the fact; Room 0 with Left {widen.Left} → the widening on its way, else the fact (no tile can take them); the fact marks nothing (no auto ask), the brief's farm line says the ask");
    }

    // 밭 공용 F8: a member's answer "farm_plan": "again" starts the base's
    // farm_plan as the first farm request does (HostAgain: the host gap, not the 15 min auto gap); Pending merges it; the 4 an hour hold
    // it; no field yet → nothing (the first farm request is the program's); the failed judgement's held seeds stay held. FarmLook has no
    // ask of its own for a member's seeds any more (F2 keeps the auto gap).
    static void MemberAsk()
    {
        bool Started(JudgeTrig? t) => t == JudgeTrig.Queued || t == JudgeTrig.Later;
        var w = new BasePlanFlowTests.W("llm");
        var bare = new BasePlanRecord { BaseX = 0, BaseY = 0 };
        var noField = w.B.FarmMemberAsk(bare, w.Look, w.Now, w.Unix, "Gemini", AskSeeds, out var noFieldEnd);
        Program.Check(noField == null && noFieldEnd == FarmAskEnd.NoField && w.F.Jobs.Count == 0, $"FARMPLAN F8: no field in the base yet → nothing ({noField} {noFieldEnd})");
        var r = FarmRec(); r.Farm = new BasePlanFarm { Unix = 100 }; r.Farm.Crops.Add(new BasePlanCrop { Seed = "BombPepperSeed", Tiles = 10 });
        r.Farm.Seen.AddRange(new[] { "BombPepperSeed", "HeartBerrySeed" });
        var t1 = w.B.FarmMemberAsk(r, w.Look, w.Now, w.Unix, "Gemini", AskSeeds, out _);
        Program.Check(Started(t1) && w.F.Jobs.Any(j => j.Kind == AIBasePlanFlow.FarmPlan && j.Why == JudgeWhy.HostAgain) && w.Logged("F8 member Gemini asks the farm plan again"),
            $"FARMPLAN F8: a member's ask → farm_plan HostAgain ({t1})");
        var merged = w.B.FarmMemberAsk(r, w.Look, w.Now, w.Unix, "Claude", AskSeeds, out _);
        Program.Check(merged == JudgeTrig.Merged && w.F.Jobs.Count(j => j.Kind == AIBasePlanFlow.FarmPlan) == 1,
            $"FARMPLAN F8: another member's ask while it is open joins it ({merged})");
        w.Tick();   // the runner takes the job: its start time is the gaps' (auto and host)
        w.F.Bump(AIBasePlanFlow.FarmPlan.Name, "base", "test: answered");
        var auto = w.B.FarmLook(r, w.Look, SeenOf("BombPepperSeed", "HeartBerrySeed", "CarrockSeed"), w.Now);
        var gap = w.B.FarmMemberAsk(r, w.Look, w.Now, w.Unix, "Gemini", AskSeeds, out _);
        var gapJob = w.F.Jobs.FirstOrDefault(j => j.Kind == AIBasePlanFlow.FarmPlan);
        Program.Check(auto == JudgeTrig.Limited && gap == JudgeTrig.Later && gapJob != null && gapJob.Why == JudgeWhy.HostAgain
                      && gapJob.NotBefore - w.Now <= AIBasePlanFlow.HostGapMs && w.Logged("(host gap)"),
            $"FARMPLAN F8: right after a judgement F2 keeps the auto gap ({auto}); a member's ask waits the host gap ({AIBasePlanFlow.HostGapMs / 1000} s) ({gap})");
        bool allStarted = true;
        for (int i = 2; i < AIBasePlanFlow.HourJudges; i++)
        {
            w.F.Bump(AIBasePlanFlow.FarmPlan.Name, "base", "test: answered");
            allStarted &= Started(w.B.FarmMemberAsk(r, w.Look, w.Now, w.Unix, "Gemini", AskSeeds, out _));
        }
        w.F.Bump(AIBasePlanFlow.FarmPlan.Name, "base", "test: answered");
        var cap = w.B.FarmMemberAsk(r, w.Look, w.Now, w.Unix, "Gemini", AskSeeds, out _);
        Program.Check(allStarted && cap == JudgeTrig.Limited && w.F.Jobs.Count == 0 && w.Logged($"farm_plan {AIBasePlanFlow.HourJudges} judgements this hour"),
            $"FARMPLAN F8: the {AIBasePlanFlow.HourJudges} an hour hold the members' asks ({allStarted} {cap})");
        // the failed judgement's rest: a member's ask starts, the held kinds stay held (not the host's F5)
        var w2 = new BasePlanFlowTests.W("llm");
        var r2 = FarmRec(); r2.Farm = new BasePlanFarm { Unix = 100 }; r2.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 10 });
        w2.B.FarmLook(r2, w2.Look, SeenOf("CarrockSeed", "HeartBerrySeed"), w2.Now);
        var d2 = BasePlanFlowTests.Judge(w2, "not json", "not json");
        w2.B.Done(w2.Set, d2, w2.Look, w2.Unix);
        w2.Pass(20 * 60_000);
        var ask2 = w2.B.FarmMemberAsk(r2, w2.Look, w2.Now, w2.Unix, "Gemini", AskSeeds, out _);
        w2.F.Bump(AIBasePlanFlow.FarmPlan.Name, "base", "test: answered");
        w2.Pass(20 * 60_000);
        var still = w2.B.FarmLook(r2, w2.Look, SeenOf("CarrockSeed", "HeartBerrySeed"), w2.Now);
        Program.Check(Started(ask2) && !w2.Logged("the failed judgement's seeds are open again") && still == null,
            $"FARMPLAN F8: during the failed judgement's rest a member's ask starts; the held kinds stay held ({ask2} {still})");
        // the answer's field read by the mod
        bool Read(string v) => AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"keep\",\"farm_plan\":" + v + "}}").Answer.FarmPlanAgain;
        Program.Check(Read("\"again\"") && Read("\" Again \"") && Read("true") && !Read("\"now\"") && !Read("false") && !Read("1")
                      && !AIPlanProtocol.Read("{\"ok\":true,\"answer\":{\"decision\":\"keep\"}}").Answer.FarmPlanAgain,
            "FARMPLAN F8: the answer's farm_plan \"again\" (or true) reads as the ask; anything else, or missing, not");
    }

    static readonly string[] AskSeeds = { "BombPepperSeed", "HeartBerrySeed" };

    // 밭 공용 F8, the same ask: once a member-asked judgement ended, the member who asked is told how it came out (MemberAskDone); the
    // same seeds on the plan it left start nothing (Same, the 4 an hour not used) and MemberAskedAgo says how long ago — a seed kind the
    // ask did not have, or another plan since, asks again.
    static void MemberAskSame()
    {
        var w = new BasePlanFlowTests.W("llm");
        var r = FarmRec(); r.Farm = new BasePlanFarm { Unix = 100, Total = 10 }; r.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 10 });
        w.Set.Put(r);
        var seeds = new[] { "CarrockSeed", "HeartBerrySeed" };
        var beforeHarvest = SeenOf("HeartBerrySeed");
        beforeHarvest.AddPlanSeeds(new FarmPlanInput { FarmRoom = 10 }, new[]
        {
            new FarmSeedFact { Seed = "HeartBerrySeed", Bag = 1, Planted = 2 },
            new FarmSeedFact { Seed = "CarrockSeed", Planted = 3 },
            new FarmSeedFact { Seed = "SunSeed" },
        });
        Program.Check(beforeHarvest.Seeds.Count == 2 && seeds.All(beforeHarvest.Seeds.Contains),
            "F8 includes a planted-only crop alongside stock once and ignores an extinct crop");
        long none = w.B.MemberAskedAgo("base", 100, seeds, w.Unix);
        var t1 = w.B.FarmMemberAsk(r, w.Look, w.Now, w.Unix, "gemini", beforeHarvest.Seeds, out var e1);
        long open = w.B.MemberAskedAgo("base", 100, seeds, w.Unix);
        var d = BasePlanFlowTests.Judge(w, "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":12,\"why\":\"체력\"}],\"keep_seeds\":[],\"why\":\"t\"}");
        var rec = w.B.Done(w.Set, d, w.Look, w.Unix);
        var told = w.B.MemberAskDone.ToList(); w.B.MemberAskDone.Clear();
        var rr = w.Set.Find("base") ?? r;
        w.Pass(5 * 60_000); w.Unix += 300;
        int jobs = w.F.Jobs.Count;
        var t2 = w.B.FarmMemberAsk(rr, w.Look, w.Now, w.Unix, "claude", seeds, out var e2);
        int jobs2 = w.F.Jobs.Count;
        long ago = w.B.MemberAskedAgo("base", rr.Farm.Unix, new[] { "HeartBerrySeed" }, w.Unix);
        long otherPlan = w.B.MemberAskedAgo("base", rr.Farm.Unix + 1, seeds, w.Unix);
        var t3 = w.B.FarmMemberAsk(rr, w.Look, w.Now, w.Unix, "gemini", new[] { "CarrockSeed", "HeartBerrySeed", "SunSeed" }, out var e3);
        Program.Check(none == -1 && (t1 == JudgeTrig.Queued || t1 == JudgeTrig.Later) && e1 == FarmAskEnd.Started && open == -1 && rec?.Farm?.Total == 12
                      && told.Count == 1 && told[0].Member == "gemini" && AIBasePlanFlow.FormatFarmAskDone(told[0].Done).StartsWith("밭 계획 다시 끝: 합계 10칸 → 12칸")
                      && t2 == null && e2 == FarmAskEnd.Same && jobs2 == jobs && ago == 5 && otherPlan == -1
                      && (t3 == JudgeTrig.Queued || t3 == JudgeTrig.Later) && e3 == FarmAskEnd.Started,
            $"FARMPLAN F8 same ask: the end told to the asker ({(told.Count > 0 ? AIBasePlanFlow.FormatFarmAskDone(told[0].Done) : "none")}); the same seeds on that plan start nothing ({t2} {e2}, {ago} min ago); another plan ({otherPlan}) or a new kind ({t3} {e3}) asks again");
        // a judgement that gave no plan: the plan stays, the asker told so, the same seeds then the same
        var w2 = new BasePlanFlowTests.W("llm");
        var r2 = FarmRec(); r2.Farm = new BasePlanFarm { Unix = 100, Total = 10 }; r2.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 10 });
        w2.Set.Put(r2);
        w2.B.FarmMemberAsk(r2, w2.Look, w2.Now, w2.Unix, "gemini", seeds, out _);
        var d2 = BasePlanFlowTests.Judge(w2, "not json", "not json");
        w2.B.Done(w2.Set, d2, w2.Look, w2.Unix);
        var told2 = w2.B.MemberAskDone.ToList();
        w2.Pass(2 * 60_000);
        var t4 = w2.B.FarmMemberAsk(r2, w2.Look, w2.Now, w2.Unix, "gemini", seeds, out var e4);
        Program.Check(d2.Final && told2.Count == 1 && AIBasePlanFlow.FormatFarmAskDone(told2[0].Done) == "밭 계획 다시 끝: 판단이 계획을 내지 못해 계획 그대로" && t4 == null && e4 == FarmAskEnd.Same,
            $"FARMPLAN F8 same ask: no plan from it → the asker told, the same seeds the same ({(told2.Count > 0 ? AIBasePlanFlow.FormatFarmAskDone(told2[0].Done) : "none")}; {t4} {e4})");
    }

    // 밭 공용 F8 wiring: the planner asks right after the base acts and not for a twice-stale answer; the ask's words and the
    // judgement's end go to the member's events
    static void MemberAskWiring()
    {
        string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
        string planner = Src("AIPlanner.cs"), ask = Src("AIPlanner.FarmPlanAsk.cs"), farm = Src("AIBasePlan.Farm.cs"), judge = Src("AIBasePlan.Judge.cs");
        bool ok = planner.Contains("        bool movedByThisAnswer = ApplyBase(server, player, an?.Base, baseOrder);\n        ApplyPlanPref(server, an?.PlanPref, prefOrder, prefDirectCands, movedByThisAnswer);\n        ApplyFarmPlanAsk(server, player, an, act == StaleAction.TalkOnly);")
                  && ask.Contains("if (talkOnly)") && ask.Contains("NoteRejected(") && ask.Contains("foreach (var x in AIFarm.SeedsInBag(server, player))") && ask.Contains("AIBasePlan.FarmMemberAsk(server, AIAgent.Cur, mine)") && ask.Contains("AddEventRecord(EventRecord.PolicyFarmPlanAsk(done,")
                  && farm.Contains("BasePlanFarmWords.SeedPlaces(rec.Farm, mine != null && mine.Count > 0 ? mine : kinds)") && Src("Core/AIBasePlanFarmWords.cs").Contains("이미 이 씨앗들을 보고 정했음: {SeedsText(r.Seeds)}")
                  && farm.Contains("using (AIAgent.Enter(a)) AIPlanner.AddEventRecord(EventRecord.BaseWorldFarmAskDone(done), force: true);") && judge.Contains("var rec = _brain.Done(") && judge.Contains("TellFarmAskDone();");
        Program.Check(ok, "FARMPLAN F8 wiring: ApplyFarmPlanAsk right after ApplyBase, a twice-stale answer refused, the ask's words and the judgement's end in the member's events");
    }

    // Plan tiles left that no tile can take now (Room 0, Left > 0) and seeds that fit nothing else — with no
    // widening on its way the member gets the fact and the ask (NoRoom); with the widening on its way, its own line (None).
    static void StuckNoRoom()
    {
        var f = new BasePlanFarm { Total = 3 }; f.Crops.Add(new BasePlanCrop { Seed = "RootSeed", Tiles = 3 });
        var i = new FarmPlanViewInput { Farm = f, ZonePlots = 2, ZoneInView = 2 };
        i.Tiles.Add(new FarmPlanTile { X = 0, Y = 0, Seed = "RootSeed", Tilled = true, Crop = true, Mine = true, InView = true });
        i.Tiles.Add(new FarmPlanTile { X = 1, Y = 0, Seed = "RootSeed", Tilled = true, Crop = true, Mine = true, InView = true });
        i.Tiles.Add(new FarmPlanTile { X = 2, Y = 0, Seed = "RootSeed", InView = true, Room = false });   // not tillable now (ground, blocked)
        i.Seeds["RootSeed"] = 0;
        var v = FarmPlanView.Make(i);
        Program.Check(v.Room == 0 && v.Left == 1 && v.Want == 0 && !v.Plantable && v.Stuck(false) == FarmStuck.NoRoom && v.Stuck(true) == FarmStuck.None,
            $"FARMPLAN F8 fix: plan tiles left that no tile can take (Room {v.Room}, Left {v.Left}) → the fact and the ask with no widening on its way ({v.Stuck(false)}), the widening's line while it is ({v.Stuck(true)})");
    }

    // Pinned by their sources: a named seed is planted only on the tilled ground it grows on and the plant step's words name that
    // ground; the plan's end (and CanFarm) wait until the plan's field is seen, inside a wide base too; a farm step's stall report carries
    // the reason noted for this goal only; one PlanWait (the widening, else the fact) for the end, the refusal and the hoe's room words; a replan asked while a report
    // was on the way is let go when its answer sets new steps or is a stopping hold, and kept when a request not about the old goal
    // waits behind it.
    // the plant step's "범위 안 심을 빈 칸 0(…)" words over the empty plots in view: split by the step's range, the range's ground by the
    // note (here a stand-in naming the tiles it got), the ones outside by ground
    static void EmptyWordsRange()
    {
        var crystal = new[] { (9, -6), (9, -5), (9, -4), (10, -6), (10, -5), (10, -4) };
        var empty = new List<(int x, int y, string ground)>();
        foreach (var (x, y) in crystal) empty.Add((x, y, "Crystal"));
        empty.Add((3, 3, "Dirt")); empty.Add((4, 3, "Dirt")); empty.Add((5, 3, "Dirt"));
        var grounds = new[] { "Dirt", "Grass" };
        Func<List<Unity.Mathematics.int2>, string> note = m => { int c = 0; foreach (var t in m) if (t.x >= 9) c++; return c == 0 ? "" : $", 빈 칸 {c}칸은 Crystal — …"; };
        string farm = AIFarmGroundWords.EmptyWords(empty, (x, y) => true, grounds, 28, note);
        Program.Check(farm == "빈 밭 칸 9, 씨앗 가방 28, 빈 칸 6칸은 Crystal — …", "FARMPLAN EW1. where farm: every empty plot in view is the range's, one count, the ground words over them — " + farm);
        string noCrystal = AIFarmGroundWords.EmptyWords(empty, (x, y) => x >= 11 && x <= 14 && y >= -6 && y <= -4, grounds, 24, note);
        Program.Check(noCrystal == "범위 안 빈 밭 칸 0, 씨앗 가방 24, 범위 밖 보이는 빈 밭 칸 9칸(이 씨앗이 자라는 땅 3칸, Crystal 6칸)",
            "FARMPLAN EW2. a rect with no Crystal tile: no Crystal words for the range; the plots outside it by ground (the seed's 3, Crystal 6) — " + noCrystal);
        string withCrystal = AIFarmGroundWords.EmptyWords(empty, (x, y) => x >= 9 && x <= 14 && y >= -6 && y <= -4, grounds, 24, note);
        Program.Check(withCrystal == "범위 안 빈 밭 칸 6, 씨앗 가방 24, 빈 칸 6칸은 Crystal — …, 범위 밖 보이는 빈 밭 칸 3칸(이 씨앗이 자라는 땅 3칸)",
            "FARMPLAN EW3. a rect holding the Crystal tiles: the range's ground words over its own tiles; outside only the seed's ground — " + withCrystal);
        string unknown = AIFarmGroundWords.EmptyWords(empty, (x, y) => x >= 9, null, 1, m => "");
        Program.Check(unknown == "범위 안 빈 밭 칸 6, 씨앗 가방 1, 범위 밖 보이는 빈 밭 칸 3칸", "FARMPLAN EW4. the seed's grounds not known: the count outside only — " + unknown);
    }

    static void LiveFixWiring()
    {
        string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
        string farm = Src("AIFarm.cs"), book = Src("AIFarmPlotBook.cs"), ground = Src("AIFarmSeedGround.cs"), plan = Src("AIBasePlan.Farm.cs");
        string planner = Src("AIPlanner.cs"), replan = Src("AIPlanner.ReplanAfterAnswer.cs");
        int plantAt = farm.IndexOf("            case \"plant\":", StringComparison.Ordinal), waterAt = farm.IndexOf("            case \"water\":", StringComparison.Ordinal);
        int leaveAt = farm.IndexOf("AIFarmSeedGround.LeaveOut(w, p, AIFarmSeedGround.SeedOf(request.Item), tiles, wet, out _);", StringComparison.Ordinal);
        var farmTree = RoslynRules.Parse("AIFarm.cs");
        var words = RoslynRules.FindMethod(RoslynRules.Parse("AIFarmSeedGround.cs"), "EmptyWords");
        bool seed = plantAt > 0 && leaveAt > plantAt && leaveAt < waterAt
                    && RoslynRules.HasCall(RoslynRules.FindMethod(farmTree, "EmptyFacts"), "AIFarmSeedGround.EmptyWords")
                    && RoslynRules.HasCall(words, "AIFarmGroundWords.EmptyWords") && RoslynRules.HasMemberAccess(words, ".Within") && RoslynRules.HasCall(words, "Note")
                    && ground.Contains("if (grounds == null || tiles.Count == 0) return 0;") && ground.Contains("tiles.RemoveAll(t => !g.Contains(((Tileset)tr.Top(t).tileset).ToString()))")
                    && plan.Contains("public static List<string> SeedGrounds(World server, Entity player, ObjectID seed)") && plan.Contains("return _seedUnread.Contains(seed) || g == null || g.Count == 0 ? null : g;");
        var done = RoslynRules.FindMethod(farmTree, "GoalDone");
        var refusal = RoslynRules.FindMethod(farmTree, "FarmRefusal");
        var bookTree = RoslynRules.Parse("AIFarmPlotBook.cs");
        var planWait = RoslynRules.FindMethod(bookTree, "PlanWait");
        bool away = book.Contains("s?.plan != null && s.plan.EndsSeen(s.ripe.Count, s.dry.Count, fieldSeen) && AIFarmRoots.ToCut(s).Count == 0;") && book.Contains("public static bool Away(AIFarm.Snap s) => s != null && BaseAt(AIBody.TileOf(s.me)) < 0;")
                    && book.Contains("if (s == null || s.plan != null || s.zoneOnly != null || !Away(s)) return false;")
                    && RoslynRules.HasCall(done, "AIFarmPlotBook.PlanEnds") && RoslynRules.HasCall(refusal, "AIFarmPlotBook.PlanEnds")
                    && !farm.Contains("AIFarmPlotBook.HostField(")
                    && !farm.Contains("AIFarmPlotBook.SeedsUnfit(") && !farm.Contains("s.plan.Ends(");
        bool wait = RoslynRules.HasCall(done, "AIFarmPlotBook.PlanWait") && RoslynRules.HasCall(refusal, "AIFarmPlotBook.PlanWait")
                    && RoslynRules.HasCall(RoslynRules.FindMethod(bookTree, "RoomFact"), "PlanWait")
                    && RoslynRules.HasMemberAccess(planWait, ".GroundFixNoShovel")
                    && RoslynRules.HasCall(planWait, "AIFarmGroundFixRun.ShovelFact")
                    && RoslynRules.HasCall(planWait, "AIBasePlan.FarmWidenLine") && RoslynRules.HasCall(planWait, "SeedsUnfit");
        // the let-go is where the plan is set (after the overlap keep and the limit owner's ask-again return) and before a hold is applied
        int effectAt = planner.IndexOf("var replanEffect = ReplanLetGo.Effect(a.decision, act == StaleAction.TalkOnly, refusedAll, holdMeaning == HoldMeaning.Stop);", StringComparison.Ordinal);
        int holdAt = planner.IndexOf("            LetGoReplanOfOldGoal(replanEffect);\n            ApplyHold(", StringComparison.Ordinal);
        int limitAt = planner.IndexOf("if (limitReject != null)", StringComparison.Ordinal), overlapAt = planner.IndexOf("if (overlapAnswer && steps.Count == 0)", StringComparison.Ordinal);
        int setAt = planner.IndexOf("        LetGoReplanOfOldGoal(replanEffect);\n        HostHeldRelease(\"set\");", StringComparison.Ordinal), planSetAt = planner.IndexOf("S.Plan.Set(src, steps);", StringComparison.Ordinal);
        bool letGo = effectAt > 0 && holdAt > effectAt && limitAt > holdAt && overlapAt > limitAt && setAt > overlapAt && planSetAt > setAt
                     && planner.Split(new[] { "LetGoReplanOfOldGoal(" }, StringSplitOptions.None).Length == 3 && !planner.Contains("public static void RequestReplan(")
                     && replan.Contains("box.W = ReplanWait.Put(box.W, _pendingTrigger, aboutGoal);") && replan.Contains("if (!ReplanLetGo.LetGo(effect, _pendingTrigger, box.W))")
                     && replan.Contains("_pendingTrigger = box.W.Before;")
                     && Src("AIMaintenance.cs").Split(new[] { "EventRecord.ReplanMaintenanceLost(lost);" }, StringSplitOptions.None).Length == 2 && Src("AIMaintenance.cs").Contains("AIPlanner.RequestReplan(world, player, ev, false);")
                     && Src("AIMaintenance.cs").IndexOf("EventRecord.ReplanMaintenanceLost(lost);", StringComparison.Ordinal) > Src("AIMaintenance.cs").IndexOf("internal static bool AutoAbandonLost(", StringComparison.Ordinal)
                     && !Src("AIMaintenance.cs").Contains("internal static string Abandon(")
                     && !Src("AIExpedition.cs").Contains("EventRecord.ReplanRareOpportunity(")
                     && !Src("AIExpedition.cs").Contains("유효한 현장 행동은 계속 판단.");
        bool groundRe = plan.Contains("else if (!t.Known) { _groundFailed = t; _groundRetryAt = tick + 60_000L; }")
                      && RoslynRules.HasCall(RoslynRules.FindMethod(farmTree, "AreaJudge"), "AIFarmSeedGround.Note");
        bool stall = ground.Contains("foreach (var t in AIFarm.HoeTiles(w, p, snap))") && farm.Contains("internal static List<int2> HoeTiles(World server, Entity player, Snap snap) => NewPlotTiles(server, player, snap.me, int.MaxValue, out _, snap);")
                     && ground.Contains("if (snap?.plan != null && !snap.plan.IsPlanSeed(seed.ToString()))") && ground.Contains("AIFarmGroundWords.OutOfPlan(n, cut, seed.ToString(), grounds, AIFarmPlotBook.AskAgain(new[] { seed.ToString() }))") && !ground.Contains("AIShareBases.MainAt(");
        Program.Check(seed && away && wait && letGo && groundRe && stall, $"FARMPLAN F8 fix wiring: a named seed on its ground only, the words name it, the area plant step's too ({seed} {groundRe}); the end once the field is seen, inside a wide base too; outside the base walk ({away}); one PlanWait ({wait}); the old goal's replan let go where the plan is set or a hold stops, the free requests marked ({letGo}); the seed ground words count the hoe step's own tiles, a seed out of the plan gets how to ask ({stall})");
    }

    // The plan's end once the field is known — ripe or dry in view never ends it; it waits while plots of the
    // zones are out of view and the field is not seen (checked or no way), inside a (wide) base too; every plot in view, or the field seen, ends.
    static void EndsSeen()
    {
        var f = new BasePlanFarm { Total = 1 }; f.Crops.Add(new BasePlanCrop { Seed = "RootSeed", Tiles = 1 });
        FarmPlanView View(int inView)
        {
            var i = new FarmPlanViewInput { Farm = f, ZonePlots = 3, ZoneInView = inView };
            i.Tiles.Add(new FarmPlanTile { X = 0, Y = 0, Seed = "RootSeed", Tilled = true, Crop = true, Mine = true, InView = true });
            i.Seeds["RootSeed"] = 0;
            return FarmPlanView.Make(i);
        }
        var part = View(1); var all = View(3);
        var rows = new (FarmPlanView v, int ripe, bool seen, bool want, string name)[]
        {
            (part, 0, false, false, "plots out of view, not seen (far from the field inside a wide base): waits"),
            (part, 0, true, true, "the field seen: ends"),
            (all, 0, false, true, "every plot in view: ends"),
            (part, 1, true, false, "ripe in view: never ends"),
        };
        var bad = new List<string>();
        foreach (var r in rows) if (r.v.EndsSeen(r.ripe, 0, r.seen) != r.want) bad.Add(r.name);
        Program.Check(part.NothingLeft && part.Plots == 3 && part.InView == 1 && bad.Count == 0,
            $"FARMPLAN F8 fix: the plan's end once the field is known ({rows.Length} rows{(bad.Count > 0 ? "; wrong: " + string.Join(" / ", bad) : "")})");
        // the words of a refused same-seeds ask name the asking member's seeds and what the plan made of them
        var plan = new BasePlanFarm { Total = 22 }; plan.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 12 }); plan.KeepSeeds.Add("CarrockSeed");
        string words = BasePlanFarmWords.SeedsOnPlan(plan, new[] { "CarrockSeed", "HeartBerrySeed", "SunSeed" });
        Program.Check(words == "CarrockSeed는 상자에 남길 씨앗, HeartBerrySeed는 계획 작물, SunSeed는 계획에 없음",
            $"FARMPLAN F8 fix: the same-seeds refusal names the asker's seeds ({words})");
        // a plant step cut by the seed's ground: the tiles' ground, the seed's, and that ground the hoe can till in the base in view
        var cutDirt = new Dictionary<string, int> { ["Dirt"] = 6 };
        string g0 = AIFarmGroundWords.Note(6, cutDirt, "CarrockSeed", new[] { "Stone" }, 0, null, AIFarmGroundWords.PlanRoom);
        string g2 = AIFarmGroundWords.Note(6, cutDirt, "CarrockSeed", new[] { "Stone" }, 2, new[] { new Unity.Mathematics.int2(3, 4), new Unity.Mathematics.int2(5, 4) }, AIFarmGroundWords.BaseRoom);
        string gq = AIFarmGroundWords.Note(2, new Dictionary<string, int> { ["Dirt"] = 1, ["Sand"] = 1 }, "CarrockSeed", new[] { "Stone" }, null, null, AIFarmGroundWords.PlanRoom);
        const string ask = "밭 계획을 이 씨앗에 맞게 다시 정하게 하려면 답에 \"farm_plan\": \"again\"";   // AIFarmPlotBook.FarmPlanAskHint
        string go = AIFarmGroundWords.OutOfPlan(6, cutDirt, "CarrockSeed", new[] { "Stone" }, ask);
        Program.Check(g0 == ", 빈 칸 6칸은 Dirt — CarrockSeed는 Stone에서만 자람 — 화면 안 밭 계획 칸 중 일굴 수 있는 Stone 땅 0칸"
                      && g2 == ", 빈 칸 6칸은 Dirt — CarrockSeed는 Stone에서만 자람 — 화면 안 기지 밭 자리 중 일굴 수 있는 Stone 땅 2칸(3,4 5,4)"
                      && gq == ", 빈 칸 2칸은 Dirt 1, Sand 1 — CarrockSeed는 Stone에서만 자람 — 화면 안 밭 계획 칸 중 일굴 수 있는 Stone 땅 모름"
                      && go == ", 빈 칸 6칸은 Dirt — CarrockSeed는 Stone에서만 자람 — CarrockSeed는 밭 계획 작물이 아니라 일굴 계획 칸 없음 — " + ask,
            $"FARMPLAN F8 fix: a plant step cut by the seed's ground names the tiles' ground, the seed's and the tiles of it the hoe step would till (the plan's tiles, else the base's farm room); a seed no plan crop: no ground count, how to ask for the plan again ({g0} / {g2} / {gq} / {go})");
    }

    // The replan asked while a report is on the way — what each answer does to it (a set with a step taken and a
    // stopping hold let it go; talk-only, a set with no step taken, keep, ask, a declining hold keep it); a free request behind it keeps it;
    // a let-go replan gives the slot back the smelt_overlap it went over.
    static void LetGo()
    {
        const string R = ReplanWait.Trigger, O = "smelt_overlap";
        var effects = new (string d, bool talk, bool none, bool stop, ReplanAnswer want)[]
        {
            ("set", false, false, false, ReplanAnswer.Replaces), ("set", true, false, false, ReplanAnswer.Leaves), ("set", false, true, false, ReplanAnswer.Leaves),
            ("keep", false, false, false, ReplanAnswer.Leaves), ("ask", false, false, false, ReplanAnswer.Leaves),
            ("hold", false, false, true, ReplanAnswer.PutsDown), ("hold", false, false, false, ReplanAnswer.Leaves), ("hold", true, false, true, ReplanAnswer.Leaves),
        };
        var bad = new List<string>();
        foreach (var e in effects) if (ReplanLetGo.Effect(e.d, e.talk, e.none, e.stop) != e.want) bad.Add($"{e.d} talk={e.talk} none={e.none} stop={e.stop}");
        var bound = ReplanWait.Put(default, null, true);
        var overBound = ReplanWait.Put(default, O, true);
        var thenFree = ReplanWait.Put(bound, R, false);
        var freeThenBound = ReplanWait.Put(ReplanWait.Put(default, null, false), R, true);
        bool slots = !bound.Free && bound.Before == null && overBound.Before == O && thenFree.Free && thenFree.Before == null && freeThenBound.Free
                     && ReplanWait.Put(overBound, R, true).Before == O;
        bool letGo = ReplanLetGo.LetGo(ReplanAnswer.Replaces, R, bound) && ReplanLetGo.LetGo(ReplanAnswer.PutsDown, R, overBound)
                     && !ReplanLetGo.LetGo(ReplanAnswer.Leaves, R, bound) && !ReplanLetGo.LetGo(ReplanAnswer.Replaces, R, thenFree)
                     && !ReplanLetGo.LetGo(ReplanAnswer.Replaces, O, bound) && !ReplanLetGo.LetGo(ReplanAnswer.Replaces, "host_said", bound) && !ReplanLetGo.LetGo(ReplanAnswer.Replaces, null, bound);
        Program.Check(bad.Count == 0 && slots && letGo,
            $"FARMPLAN F8 fix: the waiting replan — answers ({effects.Length} rows{(bad.Count > 0 ? "; wrong: " + string.Join(" / ", bad) : "")}), the slot keeps what it went over and a free request ({slots}), let go only for a replaced or put-down goal with no free request ({letGo})");
    }

    // ------------------------------------------------------------------ B10 (design 4.2 · 5.2 · 5.4 사실 1′, 9장 B10)

    static FarmGroundTable Table()
    {
        var t = new FarmGroundTable();
        t.Hoeable.AddRange(new[] { "Dirt", "Sand", "Stone" });
        t.Items["Dirt"] = new List<string> { "DugDirt", "WetDirt" }; t.Items["Sand"] = new List<string> { "DugSand" }; t.Items["Stone"] = new List<string> { "DugStone" };
        t.ItemAllows["DugSand"] = new List<string> { "CactusSeed" }; t.ItemAllows["DugDirt"] = new List<string>();
        t.Blocks["Dirt"] = "DirtBlock"; t.Blocks["Stone"] = "StoneBlock";
        return t;
    }

    // 5.4 사실 1′ (H2): the refuse list first, then the seed's own list, then the ground item's list; the hoeable order; no table → none
    static void Grounds()
    {
        var t = Table();
        var heart = AIFarmPlanFacts.Grows("HeartBerrySeed", new string[0], new[] { "WetDirt" }, t);
        var cactus = AIFarmPlanFacts.Grows("CactusSeed", null, null, t);
        var both = AIFarmPlanFacts.Grows("RockSeed", new[] { "DugStone" }, new[] { "DugStone", "DugDirt" }, t);
        var refused = AIFarmPlanFacts.Grows("CactusSeed", new[] { "DugSand" }, null, t);
        var order = AIFarmPlanFacts.Grows("AllSeed", null, new[] { "DugStone", "DugSand", "DugDirt" }, t);
        var unknown = AIFarmPlanFacts.Grows("HeartBerrySeed", null, new[] { "DugDirt" }, new FarmGroundTable());
        Program.Check(heart.SequenceEqual(new[] { "Dirt" }) && cactus.SequenceEqual(new[] { "Sand" }) && both.SequenceEqual(new[] { "Dirt" }) && refused.Count == 0
                      && order.SequenceEqual(new[] { "Dirt", "Sand", "Stone" }) && unknown.Count == 0
                      && AIFarmPlanFacts.ItemsOf(order, t).SequenceEqual(new[] { "DugDirt", "WetDirt", "DugSand", "DugStone" }) && AIFarmPlanFacts.GroundsText(heart) == "일군 Dirt",
            "FARMPLAN grounds (5.4 사실 1′): the seed's list (the watered item too), the ground item's list, the refuse list beats both; the hoeable order; no table → none; the record's items of the tilesets");
    }

    // a zone (one row, x 0..9): Dirt '.'×4 'd'×2, Stone '.'×2 ','×1, Stone '.' next to water; Heart → Dirt, Rock → Stone, Sun → Sand
    // (none here). review-b10 좋음 5 (5.4-2): x3 and x6 are beside the tilled x4 · x5 — never fixed, like x9 next to water
    static FarmFit FitOf(bool groundOn = true, bool digOn = true)
    {
        var f = new FarmFit { Known = true, GroundOn = groundOn, DigOn = digOn };
        f.SeedGrounds["HeartBerrySeed"] = new List<string> { "Dirt" }; f.SeedItems["HeartBerrySeed"] = new List<string> { "DugDirt", "WetDirt" };
        f.SeedGrounds["RockSeed"] = new List<string> { "Stone" }; f.SeedItems["RockSeed"] = new List<string> { "DugStone" };
        f.SeedGrounds["SunSeed"] = new List<string> { "Sand" }; f.SeedItems["SunSeed"] = new List<string> { "DugSand" };
        f.SeedGrounds["NoneSeed"] = new List<string>();
        int x = 0;
        foreach (var (code, ground, water) in new[] { ('.', "Dirt", false), ('.', "Dirt", false), ('.', "Dirt", false), ('.', "Dirt", false), ('d', "Dirt", false), ('d', "Dirt", false),
                                                     ('.', "Stone", false), ('.', "Stone", false), (',', "Stone", false), ('.', "Stone", true) })
            f.Zone.Add(new FarmZoneTile { X = x++, Y = 0, Code = code, Ground = ground, NearWater = water });
        f.Region.Add("Dirt"); f.Region.Add("Stone");
        f.Blocks["Dirt"] = 2; f.Blocks["Stone"] = 0; f.BlockItems["Dirt"] = "DirtBlock"; f.BlockItems["Stone"] = "StoneBlock";
        return f;
    }

    static FarmPlanVerdict Answer(params (string seed, int tiles)[] crops)
    {
        var v = new FarmPlanVerdict { Result = FarmPlanVerdict.Kind.Accept };
        foreach (var c in crops) v.Crops.Add((c.seed, c.tiles, "w"));
        return v;
    }
    // the crops' tiles (AIFarmBeds.Check): the crops in order take their ground's tiles; a fix tile only from a bed; short and widening
    // brings its ground → kept (S-farm widens); else cut (for blocks: the blocks to spare then, F6). No hoeable ground → 0. Not known → as answered
    static List<FarmFitCrop> Crops(FarmPlanVerdict v, FarmFit f) => AIFarmBeds.Check(v, AIFarmBeds.Valid(v.Beds, v, f, null), f, AIFarmBeds.StockOf(f)).Crops;
    static FarmPlanVerdict WithBed(FarmPlanVerdict v, string seed, string ground, int x1, int x2)
    {
        var b = new FarmBed { Seed = seed, Ground = ground }; b.Rects.Add((x1, 0, x2, 0)); v.Beds.Add(b);
        return v;
    }

    static void Fit()
    {
        var a = Crops(Answer(("HeartBerrySeed", 10), ("RockSeed", 3), ("SunSeed", 5), ("NoneSeed", 2)), FitOf());
        // Heart: Dirt x0..x5 (short, its ground in the region: kept); Rock: Stone x6 · x7 · x9; Sun: no Sand tile and none around (room)
        Program.Check(a.Count == 4 && a[0].Tiles == 10 && a[0].Short == 0 && a[0].Ground.SequenceEqual(new[] { "DugDirt", "WetDirt" }) && a[1].Tiles == 3 && a[1].Short == 0
                      && a[2].Tiles == 0 && a[2].Short == 5 && a[2].Blocks == -1 && a[2].Warning == "SunSeed: 밭 구역에 그 바닥도 바꿀 칸도 모자라 0칸만(5칸 중, 심는 바닥 Sand)"
                      && a[3].Tiles == 0 && a[3].Short == 2 && a[3].Blocks == -1 && a[3].Warning == "NoneSeed: 괭이로 일굴 수 있는 바닥 없음 — 0칸",
            $"FARMPLAN fit: short of tiles but its ground is in the region around the farm (digging on) → kept for widening; a ground nowhere → cut to 0 with the room words (no F6 blocks); no hoeable ground → 0 — {string.Join(" | ", a.ConvertAll(c => $"{c.Seed} {c.Tiles}/{c.Short}/{c.Blocks} {c.Warning}"))}");
        var noDig = Crops(Answer(("HeartBerrySeed", 10), ("RockSeed", 3)), FitOf(digOn: false));
        Program.Check(noDig[0].Tiles == 6 && noDig[0].Short == 4 && noDig[0].Blocks == -1 && noDig[0].Warning == "HeartBerrySeed: 밭 구역에 그 바닥도 바꿀 칸도 모자라 6칸만(10칸 중, 심는 바닥 Dirt)"
                      && noDig[1].Tiles == 3 && noDig[1].Short == 0,
            $"FARMPLAN fit: digging off (baseplan-dig.off) and no beds — no widening, no fix tile (the code picks none, HEAD (d)): cut to the ground tiles — {noDig[0].Tiles}/{noDig[1].Tiles}");
        var blk = FitOf(digOn: false); blk.Blocks["Dirt"] = 1;
        var oneBlock = Crops(WithBed(Answer(("HeartBerrySeed", 10)), "HeartBerrySeed", "Dirt", 0, 9), blk);
        // the bed over x0..x9: Dirt x0..x5, fix tiles x6 · x7 · x8 (x6 beside the tilled x5 too), x9 next to water never; one Dirt block → x6
        Program.Check(oneBlock[0].Tiles == 7 && oneBlock[0].Short == 3 && oneBlock[0].Blocks == 0 && oneBlock[0].Warning == "HeartBerrySeed: 바닥 블록이 모자라 7칸만(10칸 중, 심는 바닥 Dirt) — DirtBlock 2개 더 있으면 HeartBerrySeed 2칸",
            $"FARMPLAN fit: a bed's fix tiles stop with no block left → cut for blocks, the blocks to spare then kept for F6 — {oneBlock[0].Tiles}/{oneBlock[0].Blocks} {oneBlock[0].Warning}");
        var noGround = Crops(WithBed(Answer(("HeartBerrySeed", 10)), "HeartBerrySeed", "Dirt", 0, 9), FitOf(groundOn: false, digOn: false));
        var unknown = Crops(Answer(("HeartBerrySeed", 10), ("SunSeed", 5)), new FarmFit { Known = false });
        var none = Crops(Answer(("HeartBerrySeed", 10)), null);
        Program.Check(noGround[0].Tiles == 6 && noGround[0].Short == 4 && noGround[0].Blocks == -1 && noGround[0].Warning == "HeartBerrySeed: 바닥 고르기가 꺼져 있어(baseplan-ground.off) 6칸만(10칸 중, 심는 바닥 Dirt)"
                      && unknown.Count == 2 && unknown[1].Tiles == 5 && unknown[1].Short == 0 && unknown[1].Ground.Count == 0 && unknown[1].Warning == "" && none[0].Tiles == 10,
            "FARMPLAN fit: baseplan-ground.off — a bed's fix tiles dropped (no F6 blocks, the words say the switch); grounds not known or no fit → the crops as answered (the plan not shrunk on a missing read)");
        var f = FitOf();
        Program.Check(AIFarmPlanFacts.Ok(f, "HeartBerrySeed") == 6 && AIFarmPlanFacts.Ok(f, "RockSeed") == 3 && AIFarmPlanFacts.Ok(f, "SunSeed") == 0 && AIFarmPlanFacts.Ok(new FarmFit(), "HeartBerrySeed") == -1
                      && AIFarmPlanFacts.Room(f, true) == 9 && AIFarmPlanFacts.Room(f, false) == -1,
            "FARMPLAN fit: the fact line's numbers — its ground's tiles (. d p), -1 not known; the room (. d p), -1 with no farm zone");
        var parts = new FarmFit();
        parts.BlockParts.Add(new FarmBlockPart { Tileset = "Stone", Item = "GroundStoneBlock", Ground = true, Chest = 1, Bag = 0, Host = 2 });
        parts.BlockParts.Add(new FarmBlockPart { Tileset = "Stone", Item = "WallStoneBlock", Ground = false, Chest = 3, Bag = 1, Host = 5 });
        AIFarmPlanFacts.SumBlocks(parts);
        Program.Check(parts.Blocks["Stone"] == 5 && parts.HostBlocks["Stone"] == 7 && parts.BlockItems["Stone"] == "WallStoneBlock",
            "FARMPLAN blocks (G1): the usable blocks are the chests and the members' bags, Ground…Block and Wall…Block together; the host's bag apart; the words name the wall block");
    }

    // review-b10 꼭 1: F6 waits for blocks only on a crop cut for blocks — not one cut for room or with the ground fix off; the report
    // says why it was cut; F6 does nothing with the ground fix off now
    static void CutWhy()
    {
        var room = new BasePlanRecord(); AIBasePlanFlow.ApplyFarm(room, Answer(("HeartBerrySeed", 10), ("RockSeed", 3)), "h", 1, FitOf(digOn: false));
        var off = new BasePlanRecord(); AIBasePlanFlow.ApplyFarm(off, Answer(("HeartBerrySeed", 10)), "h", 1, FitOf(groundOn: false, digOn: false));
        var blk = FitOf(digOn: false); blk.Blocks["Dirt"] = 1;
        var forBlocks = new BasePlanRecord(); AIBasePlanFlow.ApplyFarm(forBlocks, WithBed(Answer(("HeartBerrySeed", 10)), "HeartBerrySeed", "Dirt", 0, 9), "h", 1, blk);
        var none = new BasePlanRecord(); AIBasePlanFlow.ApplyFarm(none, Answer(("NoneSeed", 2)), "h", 1, FitOf(digOn: false));
        Program.Check(AIFarmPlanFacts.MoreBlocks(room.Farm, s => 99).Count == 0 && AIFarmPlanFacts.MoreBlocks(off.Farm, s => 99).Count == 0
                      && AIFarmPlanFacts.MoreBlocks(forBlocks.Farm, s => 3).SequenceEqual(new[] { "HeartBerrySeed 0→3" }) && AIFarmPlanFacts.MoreBlocks(forBlocks.Farm, s => 2).Count == 0
                      && AIFarmPlanFacts.Report(room.Farm) == "밭 계획 9칸: HeartBerrySeed 6칸(심을 칸이 모자라 4칸 줄임), RockSeed 3칸"
                      && AIFarmPlanFacts.Report(off.Farm) == "밭 계획 6칸: HeartBerrySeed 6칸(심을 칸이 모자라 4칸 줄임)"
                      && AIFarmPlanFacts.Report(forBlocks.Farm) == "밭 계획 7칸: HeartBerrySeed 7칸(바닥 블록이 없어 3칸 줄임)"
                      && AIFarmPlanFacts.Report(none.Farm) == "밭 계획 0칸: NoneSeed 0칸(일굴 바닥이 없어 2칸 줄임)",
            $"FARMPLAN cut why (review-b10 꼭 1): blocks to spare call F6 only for a crop cut for blocks and only from min(its short, 5) (not for room, not with the ground fix off); the report says the cut's why — {AIFarmPlanFacts.Report(room.Farm)} | {AIFarmPlanFacts.Report(off.Farm)}");
        var set = new AIBasePlanSet(); room.BaseX = 0; room.BaseY = 0; set.Put(room);
        string t = set.Write();
        var back = AIBasePlanSet.TryRead(t, out var read) == AIBasePlanSet.ReadResult.Ok ? read.Find("base")?.Farm : null;
        Program.Check(t.Contains("\"tiles\":6,\"why\":\"w\",\"ground\":[\"DugDirt\",\"WetDirt\"],\"short\":4}") && back != null && back.Crops[0].Short == 4 && back.Crops[0].Blocks == -1 && read.Write() == t,
            "FARMPLAN record (꼭 1): a crop cut for room writes its short and no blocks, read back the same (no F6 after a load)");
        var w = new BasePlanFlowTests.W("llm");
        var r = new BasePlanRecord { BaseX = 0, BaseY = 0 }; var z = new BasePlanZone { Id = "farm1", Kind = "farm" }; z.Rects.Add((0, 0, 3, 3)); r.Zones.Add(z);
        r.Farm = new BasePlanFarm(); r.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 6, Short = 4, Blocks = 1 });
        var seenOff = new FarmSeen { GroundOn = false }; seenOff.Seeds.Add("HeartBerrySeed"); seenOff.BlocksFor = s => 9;
        Program.Check(w.B.FarmLook(r, w.Look, seenOff, w.Now) == null && w.F.Jobs.Count == 0,
            "FARMPLAN F6 (꼭 1): with baseplan-ground.off now more blocks call nothing");
    }

    // review-b10 확인 3 · 좋음 9: what was not read is 'not known' — a seed's lists, every seed empty, the zone not read whole
    static void NotKnown()
    {
        var f = FitOf(digOn: false); f.SeedUnknown.Add("SunSeed");
        var a = Crops(Answer(("HeartBerrySeed", 6), ("SunSeed", 5)), f);
        var s = new FarmSeedFact { Seed = "SunSeed", Bag = 2 }; AIFarmPlanFacts.Fill(s, f);
        Program.Check(a[1].Tiles == 5 && a[1].Short == 0 && a[1].Ground.Count == 0 && a[1].Warning == "" && AIFarmPlanFacts.Ok(f, "SunSeed") == -1
                      && s.Grounds == "" && s.GroundOk == -1 && AIFarmPlanFacts.Ok(f, "HeartBerrySeed") == 6,
            "FARMPLAN not known (확인 3): a seed whose lists were not read — its crop as answered, no ground numbers in its fact line (the others as before)");
        var all = new FarmFit { Known = true }; all.SeedGrounds["HeartBerrySeed"] = new List<string>(); all.SeedGrounds["SunSeed"] = new List<string>();
        all.Zone.Add(new FarmZoneTile { X = 0, Y = 0, Code = '.', Ground = "Dirt" });
        bool settled = AIFarmPlanFacts.Settle(all);
        var b = Crops(Answer(("HeartBerrySeed", 4)), all);
        Program.Check(settled && all.Unknown("HeartBerrySeed") && all.Unknown("SunSeed") && b[0].Tiles == 4 && b[0].Short == 0 && !AIFarmPlanFacts.Settle(FitOf()) && FitOf().SeedUnknown.Count == 0,
            "FARMPLAN not known (확인 3): every seed's ground empty → all taken as not read (as answered); one with a ground → nothing marked");
        var z = FitOf(digOn: false); z.ZoneKnown = false;   // digging off: a known zone would cut Heart to 8
        var c = Crops(Answer(("HeartBerrySeed", 20)), z);
        var input = new FarmPlanInput { Members = 2, FarmRoom = AIFarmPlanFacts.Room(z, true) };
        input.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Bag = 1 });
        Program.Check(AIFarmPlanFacts.Room(z, true) == -2 && AIFarmPlanFacts.Room(z, false) == -1 && c[0].Tiles == 20 && c[0].Short == 0 && AIFarmPlanFacts.Ok(z, "HeartBerrySeed") == -1
                      && AIFarmPlanRules.Prompt(input).Contains("밭 구역 자리 모름") && AIFarmPlanRules.Prompt(new FarmPlanInput { FarmRoom = -1 }).Contains("밭 구역 자리 아직 없음"),
            "FARMPLAN not known (좋음 9): the zone not read whole — the room '모름' (not 0, not '아직 없음'), the crops as answered");
    }

    static BasePlanRecord FarmRec()
    {
        var r = new BasePlanRecord { BaseX = 0, BaseY = 0 };
        var z = new BasePlanZone { Id = "farm1", Kind = "farm" }; z.Rects.Add((0, 0, 3, 3)); r.Zones.Add(z);
        return r;
    }
    static FarmSeen SeenOf(params string[] seeds) { var s = new FarmSeen(); s.Seeds.AddRange(seeds); return s; }

    // review-b10 확인 2: a farm_plan with no plan (two bad answers) holds its facts' seeds from F1 · F2 — a new kind calls, the rest
    // (60 min after it closed) ends it, the host opens them
    static void FailRest()
    {
        BasePlanFlowTests.W Failed(out BasePlanRecord r)
        {
            var w = new BasePlanFlowTests.W("llm");
            r = FarmRec();
            w.B.FarmLook(r, w.Look, SeenOf("CarrockSeed", "HeartBerrySeed"), w.Now);
            var d = BasePlanFlowTests.Judge(w, "not json", "not json");
            var done = w.B.Done(w.Set, d, w.Look, w.Unix);
            Program.Check(d.Act == JudgeAct.StandIn && d.Final && done == null && w.Logged("no plan (final"), $"FARMPLAN fail harness: two bad answers → a final stand-in ({d.Act} {d.Final})");
            return w;
        }
        var w1 = Failed(out var r1);
        w1.Pass(20 * 60_000);
        var same = w1.B.FarmLook(r1, w1.Look, SeenOf("CarrockSeed", "HeartBerrySeed"), w1.Now);
        int jobs = w1.F.Jobs.Count;
        var fresh = w1.B.FarmLook(r1, w1.Look, SeenOf("CarrockSeed", "HeartBerrySeed", "SunSeed"), w1.Now);
        Program.Check(same == null && jobs == 0 && (fresh == JudgeTrig.Queued || fresh == JudgeTrig.Later) && w1.Logged("F1 seeds 1 new kind(s) since the failed judgement: SunSeed"),
            $"FARMPLAN fail (확인 2): after two bad answers the same seeds call F1 no more past the 15 min gap; a new kind calls ({same} {jobs} {fresh})");
        var w2 = Failed(out var r2);
        w2.Pass(20 * 60_000);
        var held = w2.B.FarmLook(r2, w2.Look, SeenOf("CarrockSeed", "HeartBerrySeed"), w2.Now);
        w2.Pass(BasePlanBrain.FarmFailRestMs + 1000);
        var rested = w2.B.FarmLook(r2, w2.Look, SeenOf("CarrockSeed", "HeartBerrySeed"), w2.Now);
        Program.Check(held == null && (rested == JudgeTrig.Queued || rested == JudgeTrig.Later) && w2.Logged("the failed judgement's rest is over"),
            $"FARMPLAN fail (확인 2): the same seeds call again {BasePlanBrain.FarmFailRestMs / 60000} min after it closed ({held} {rested})");
        var w3 = Failed(out var r3);
        w3.Pass(2 * 60_000);
        var host = w3.B.Farm(w3.Look, JudgeWhy.HostAgain, w3.Now, "F5 host");
        Program.Check((host == JudgeTrig.Queued || host == JudgeTrig.Later) && w3.Logged("the host asks again"),
            $"FARMPLAN fail (확인 2): the host (F5) opens the held seeds ({host})");
        // F2: a plan, then a failed judgement for a new kind — that kind is held too
        var w4 = new BasePlanFlowTests.W("llm");
        var r4 = FarmRec(); r4.Farm = new BasePlanFarm(); r4.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 4 });
        w4.B.FarmLook(r4, w4.Look, SeenOf("CarrockSeed", "HeartBerrySeed"), w4.Now);
        var d4 = BasePlanFlowTests.Judge(w4, "not json", "not json");
        w4.B.Done(w4.Set, d4, w4.Look, w4.Unix);
        w4.Pass(20 * 60_000);
        Program.Check(w4.B.FarmLook(r4, w4.Look, SeenOf("CarrockSeed", "HeartBerrySeed"), w4.Now) == null && w4.F.Jobs.Count == 0,
            "FARMPLAN fail (확인 2): F2's new kind with no plan from its judgement is not asked again past the gap");
    }

    // review-b10 좋음 6: F6 releases the farm key's stuck when the blocks rose since the last look — not every look while they are more
    static void RiseOnly()
    {
        var w = new BasePlanFlowTests.W("llm");
        var r = FarmRec(); r.Farm = new BasePlanFarm(); r.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 6, Short = 4, Blocks = 1 });
        r.Signals.Add(new BasePlanSignal { Key = SignalNow.FarmKey, Tries = 2, Stuck = true });
        int blocks = 4;   // min(short 4, 5): F6 calls from 4 blocks to spare
        var s = SeenOf("HeartBerrySeed"); s.BlocksFor = seed => blocks;
        w.B.FarmLook(r, w.Look, s, w.Now);
        bool first = !r.Signal("farm").Stuck;
        w.F.Bump(AIBasePlanFlow.FarmPlan.Name, "base", "test: the judgement ended with no plan");
        r.Signal("farm").Stuck = true;
        w.Pass(10_000);
        w.B.FarmLook(r, w.Look, s, w.Now);
        bool again = !r.Signal("farm").Stuck;
        w.F.Bump(AIBasePlanFlow.FarmPlan.Name, "base", "test: the second ended with no plan too");
        blocks = 5; w.Pass(10_000);
        w.B.FarmLook(r, w.Look, s, w.Now);
        bool rose = !r.Signal("farm").Stuck;
        Program.Check(first && !again && rose, $"FARMPLAN F6 (좋음 6): the farm key released when the blocks to spare rose to the want (1→4, min(short 4, 5)), not again at the same 4, again at 5 ({first} {again} {rose})");
    }

    // review-b10-fix 꼭 1: the runner and the brain run 3 hours (1 s steps, a look every 10 s) with one crop cut for blocks (Short 4,
    // Blocks 1) and 3 blocks of its ground — every farm_plan ends with no plan (two bad answers, or the bridge down). F6 rests like
    // F1 · F2: at most one judgement an hour (not the runner's 8 an hour filled by the farm plan); blocks rising during the rest call once
    static FarmPlanInput F6In()
    {
        var f = new FarmPlanInput { FarmRoom = 40, Members = 3 };
        f.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 9, Chest = 5 });
        return f;
    }
    internal static (int sends, int starts, int maxHour, BasePlanFlowTests.W w) F6Loop(string mode, bool f6, long hours, Func<long, int> blocksAt = null)
    {
        var w = new BasePlanFlowTests.W("llm");
        var r = FarmRec();
        if (f6) { r.Farm = new BasePlanFarm(); r.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 6, Short = 4, Blocks = 1 }); r.Farm.Seen.Add("HeartBerrySeed"); }
        w.Set.Put(r);
        long t0 = w.Now;
        var seen = new FarmSeen(); seen.Seeds.Add("HeartBerrySeed"); seen.BlocksFor = s => blocksAt == null ? 4 : blocksAt(w.Now - t0);   // 4: min(short 4, 5), F6 calls
        int sends = 0, starts = 0, maxHour = 0;
        long end = w.Now + hours * 3600_000L, nextLook = w.Now;
        JudgeSend pending = null; long replyAt = 0;
        var sendAt = new List<long>();
        while (w.Now < end)
        {
            if (w.Now >= nextLook)
            {
                var t = w.B.FarmLook(w.Rec, w.Look, seen, w.Now);
                if (t == JudgeTrig.Queued || t == JudgeTrig.Later) starts++;
                nextLook = w.Now + 10_000;
            }
            if (pending != null && w.Now >= replyAt)
            {
                w.F.Replied(pending, mode == "bad" ? BasePlanFlowTests.Ok(pending, "not json") : BasePlanFlowTests.Err(0, "down"), w.Now);
                pending = null;
            }
            var d = w.Tick();
            if (d.Act == JudgeAct.Read) w.F.MapRead(d.Job, AIBasePlanFlow.MapOf(F6In()), w.Now);
            else if (d.Act == JudgeAct.Send)
            {
                sends++; pending = d.Send; replyAt = w.Now + 5000; sendAt.Add(w.Now);
                sendAt.RemoveAll(x => w.Now - x >= 3600_000L);
                maxHour = Math.Max(maxHour, sendAt.Count);
            }
            else if (d.Act == JudgeAct.StandIn || d.Act == JudgeAct.Accept) w.B.Done(w.Set, d, w.Look, w.Unix);
            w.Pass(1000);
        }
        return (sends, starts, maxHour, w);
    }
    static void F6Rest()
    {
        var f1 = F6Loop("bad", false, 3);
        var bad = F6Loop("bad", true, 3);
        Program.Check(bad.starts <= 3 && bad.sends <= 6 && bad.maxHour <= 4 && bad.sends <= f1.sends,
            $"FARMPLAN F6 rest (review-b10-fix 꼭 1): two bad answers each time, 3 hours — F6 judgements {bad.starts} (≤ 3), sends {bad.sends} (≤ 6, F1's {f1.sends}), at most {bad.maxHour} in an hour (≤ 4; the runner's limit 8 not filled by the farm plan)");
        var d1 = F6Loop("down", false, 3);
        var down = F6Loop("down", true, 3);
        Program.Check(down.starts <= 3 && down.sends <= d1.sends + 1 && down.maxHour < 8,
            $"FARMPLAN F6 rest (꼭 1): the bridge down, 3 hours — F6 judgements {down.starts} (≤ 3), sends {down.sends} (F1's {d1.sends}), at most {down.maxHour} in an hour (< 8: no new start the moment it gives up)");
        // blocks rise during the rest (4 → 5 at 30 min): F6 once more, then rests at 5 again
        var rise = F6Loop("bad", true, 1, ms => ms >= 30 * 60_000L ? 5 : 4);
        Program.Check(rise.starts == 2 && rise.w.Logged("F6 ground blocks since the failed judgement HeartBerrySeed 4→5"),
            $"FARMPLAN F6 rest (꼭 1): blocks rising above the failed judgement's (4 → 5) during the rest call F6 once, then it rests at 5 ({rise.starts})");
        // the host's F5 still opens it at once
        var w = F6Loop("bad", true, 0).w;
        var host = w.B.Farm(w.Look, JudgeWhy.HostAgain, w.Now, "F5 host");
        Program.Check(host == JudgeTrig.Queued || host == JudgeTrig.Later, $"FARMPLAN F6 rest (꼭 1): the host's F5 is not held by the rest ({host})");
    }

    // review-b10-fix 좋음 5: the host's F5 refused by the 4 an hour leaves the failed judgement's seeds held (F1 does not call them
    // once the hour frees up); a started F5 opens them
    static void HostRefused()
    {
        var w = new BasePlanFlowTests.W("llm");
        var r = FarmRec();
        var t0 = w.B.FarmLook(r, w.Look, SeenOf("CarrockSeed"), w.Now);
        var d0 = BasePlanFlowTests.Judge(w, "not json", "not json");
        w.B.Done(w.Set, d0, w.Look, w.Unix);
        for (int i = 1; i < AIBasePlanFlow.HourJudges; i++)
        {
            w.F.Bump(AIBasePlanFlow.FarmPlan.Name, "base", "test: answered");
            w.B.FarmMemberAsk(r, w.Look, w.Now, w.Unix, "Gemini", AskSeeds, out _);
        }
        w.F.Bump(AIBasePlanFlow.FarmPlan.Name, "base", "test: answered");
        w.Pass(2 * 60_000);
        var capped = w.B.Farm(w.Look, JudgeWhy.HostAgain, w.Now, "F5 non-host");
        bool kept = !w.Logged("the host asks again");
        w.Pass(16 * 60_000);
        var auto = w.B.FarmLook(r, w.Look, SeenOf("CarrockSeed", "HeartBerrySeed"), w.Now);
        var host = w.B.Farm(w.Look, JudgeWhy.HostAgain, w.Now, "F5 host", host: true);
        Program.Check(t0 == JudgeTrig.Queued && d0.Act == JudgeAct.StandIn && capped == JudgeTrig.Limited && kept && auto == null
                      && (host == JudgeTrig.Queued || host == JudgeTrig.Later) && w.Logged("the host asks again"),
            $"FARMPLAN fail: capped non-host Farm ({capped}) keeps failed seeds held ({kept}, auto={auto}); host:true F5 ({host}) bypasses the cap and opens them");
    }

    // review-b10-fix 좋음 3: the last look's blocks are of the recorded value they were seen with — a new record (Blocks 2) after 10
    // were seen, then 5: the stuck is released (5 > 2, not compared with the old 10)
    static void StaleLast()
    {
        var w = new BasePlanFlowTests.W("llm");
        var r = FarmRec(); r.Farm = new BasePlanFarm(); var c = new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 6, Short = 4, Blocks = 1 }; r.Farm.Crops.Add(c);
        r.Signals.Add(new BasePlanSignal { Key = SignalNow.FarmKey, Tries = 2, Stuck = true });
        int blocks = 10;
        var s = SeenOf("HeartBerrySeed"); s.BlocksFor = seed => blocks;
        w.B.FarmLook(r, w.Look, s, w.Now);
        bool first = !r.Signal("farm").Stuck;
        w.F.Bump(AIBasePlanFlow.FarmPlan.Name, "base", "test: ended");
        c.Blocks = 2; blocks = 2; w.Pass(10_000); w.B.FarmLook(r, w.Look, s, w.Now);
        r.Signal("farm").Stuck = true;
        blocks = 5; w.Pass(10_000); w.B.FarmLook(r, w.Look, s, w.Now);
        Program.Check(first && !r.Signal("farm").Stuck, $"FARMPLAN F6 (review-b10-fix 좋음 3): after a new record (Blocks 2) the rise 2 → 5 releases the stuck (not held by the old 10) ({first})");
    }

    // review-b10 좋음 7: the seeds are read (the Func called) only past the cheap checks
    static void LazySeen()
    {
        var w = new BasePlanFlowTests.W("llm");
        int calls = 0;
        Func<FarmSeen> f = () => { calls++; return SeenOf("HeartBerrySeed"); };
        var noZone = new BasePlanRecord { BaseX = 0, BaseY = 0 };
        var off = new BasePlanLook { On = false, BaseId = "base" };
        var noRange = new BasePlanLook { On = true, BaseId = "base", AreaOn = true };
        w.B.FarmLook(noZone, noRange, f, w.Now); w.B.FarmLook(FarmRec(), off, f, w.Now); w.B.FarmLook(null, w.Look, f, w.Now);
        int cheap = calls;
        var r = FarmRec();
        var t = w.B.FarmLook(r, w.Look, f, w.Now);
        int one = calls;
        w.B.FarmLook(r, w.Look, f, w.Now);   // its farm_plan is open now
        Program.Check(cheap == 0 && one == 1 && calls == 1 && (t == JudgeTrig.Queued || t == JudgeTrig.Later),
            $"FARMPLAN look (좋음 7): range unready before first field, the switch off, no record, a farm_plan open — the bags and chests are not read ({cheap} {one} {calls})");
    }

    // 5.2's fact line with the grounds, the base_plan's farm lines, the report — fixed words
    static void FitLines()
    {
        var f = FitOf();
        var s = new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 9, Chest = 5, GrowSec = 600, Raw = "배고픔 +8", Planted = 1 };
        AIFarmPlanFacts.Fill(s, f);
        var n = new FarmSeedFact { Seed = "NoneSeed", Bag = 2 };
        AIFarmPlanFacts.Fill(n, f);
        var u = new FarmSeedFact { Seed = "HeartBerrySeed", Bag = 1 };
        AIFarmPlanFacts.Fill(u, new FarmFit());
        Program.Check(AIFarmPlanRules.Line(s) == "HeartBerrySeed ×14(가방 9, 상자 5) → HeartBerry, 자람 약 600초, 날로: 배고픔 +8 / 심는 바닥: 일군 Dirt / 밭 구역에 맞는 바닥 6칸 / 지금 심은 칸 1 (바닥을 바꾸면 심을 수 있음: 쓸 수 있는 DirtBlock 2)"
                      && AIFarmPlanRules.Line(n) == "NoneSeed ×2(가방 2, 상자 0) → ?, 자람 시간 모름, 날로: 효과 모름 / 심는 바닥: 괭이로 일굴 수 있는 바닥 없음 / 밭 구역에 맞는 바닥 0칸 / 지금 심은 칸 0"
                      && AIFarmPlanRules.Line(u) == "HeartBerrySeed ×1(가방 1, 상자 0) → ?, 자람 시간 모름, 날로: 효과 모름 / 지금 심은 칸 0",
            "FARMPLAN text (B10): the seed line with its grounds and the zone's tiles of them (5.2), a seed with no hoeable ground said so, grounds not known left out");
        // the ground fix words at the line's end: the seed's ground blocks usable and a zone tile of another ground it could change; none
        // with no blocks, with the ground fix off, or with every changeable tile of its ground already
        FarmSeedFact Rock(FarmFit fit) { var r = new FarmSeedFact { Seed = "RockSeed", Bag = 3 }; AIFarmPlanFacts.Fill(r, fit); return r; }
        var six = FitOf(); six.Blocks["Stone"] = 6;
        var sixOff = FitOf(groundOn: false); sixOff.Blocks["Stone"] = 6;
        var dirtOnly = FitOf(); dirtOnly.Zone.RemoveAll(z => z.Ground != "Dirt" && !z.NearWater);   // the water-side Stone tile stays: not one to change
        var hb = new FarmSeedFact { Seed = "HeartBerrySeed", Bag = 1 }; AIFarmPlanFacts.Fill(hb, dirtOnly);
        Program.Check(AIFarmPlanRules.Line(Rock(six)) == "RockSeed ×3(가방 3, 상자 0) → ?, 자람 시간 모름, 날로: 효과 모름 / 심는 바닥: 일군 Stone / 밭 구역에 맞는 바닥 3칸 / 지금 심은 칸 0 (바닥을 바꾸면 심을 수 있음: 쓸 수 있는 StoneBlock 6)"
                      && Rock(f).Fixable == "" && Rock(sixOff).Fixable == "" && hb.Fixable == "" && AIFarmPlanRules.Line(hb).EndsWith(" / 지금 심은 칸 0"),
            "FARMPLAN text (씨앗 줄 힌트): '(바닥을 바꾸면 심을 수 있음: 쓸 수 있는 StoneBlock 6)' with the ground fix on, the seed's blocks usable and a zone tile to change; none with 0 blocks, the fix off, or nothing to change");
        var farm = new BasePlanFarm { Total = 13 };
        farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 10 }); farm.Crops[0].Ground.Add("DugDirt");
        farm.Crops.Add(new BasePlanCrop { Seed = "RockSeed", Tiles = 3 });
        farm.Crops.Add(new BasePlanCrop { Seed = "SunSeed", Tiles = 0, Short = 5, Blocks = 0 });
        farm.KeepSeeds.Add("BombPepperSeed");
        Program.Check(AIFarmPlanFacts.PlanLines(farm).SequenceEqual(new[] { "밭 계획 합계 13칸: HeartBerrySeed 10칸(심는 바닥 DugDirt), RockSeed 3칸" }) && AIFarmPlanFacts.PlanLines(null).Count == 0
                      && AIFarmPlanFacts.Report(farm) == "밭 계획 13칸: HeartBerrySeed 10칸, RockSeed 3칸, SunSeed 0칸(바닥 블록이 없어 5칸 줄임) · 상자에 남길 씨앗 BombPepperSeed" && AIFarmPlanFacts.Report((BasePlanFarm)null) == "" && AIFarmPlanFacts.Report((FarmPlanLine)null) == "",
            "FARMPLAN text (B10): the base_plan's farm line (the total, each crop's tiles and ground; a crop cut to 0 left out) and the one-line report (a cut said, the seeds kept)");
        var m = AIBasePlanFlow.MapOf(new FarmPlanInput { FarmRoom = 9 }, f);
        Program.Check(!m.CanJudge && m.Why == "씨앗 없음" && AIBasePlanFlow.MapOf(Input(), f).Payload is FarmPlanJudgeMap jm && jm.Fit == f,
            "FARMPLAN map (B10): facts with no seed are not judged (F1 needs one); the fit goes with the facts to the accept");
    }

    // ApplyFarm: the cut written (total after it), the seen kinds; the record's short · blocks · seen only when set, read back the same
    static void ApplyFit()
    {
        var rec = new BasePlanRecord { BaseX = 0, BaseY = 0 };
        // Heart takes its Dirt x0..x5; Sun's bed asks the Stone x6 · x7 to Sand with no Sand block → cut for blocks (blocks 0)
        var warn = AIBasePlanFlow.ApplyFarm(rec, WithBed(Answer(("HeartBerrySeed", 6), ("SunSeed", 5)), "SunSeed", "Sand", 6, 7), "h", 100, FitOf(), new[] { "HeartBerrySeed", "SunSeed", "BombPepperSeed" });
        var f = rec.Farm;
        Program.Check(f.Total == 6 && f.Crops.Count == 2 && f.Crops[1].Tiles == 0 && f.Crops[1].Short == 5 && f.Crops[1].Blocks == 0 && f.Crops[0].Blocks == -1 && f.Crops[0].Ground.SequenceEqual(new[] { "DugDirt", "WetDirt" })
                      && f.Seen.SequenceEqual(new[] { "HeartBerrySeed", "SunSeed", "BombPepperSeed" }) && warn.Count == 1 && warn[0].StartsWith("SunSeed:"),
            "FARMPLAN apply (B10): the crops after the fit (the total of their tiles), the cut crop's short and blocks, the kinds the judge saw, the warnings back");
        var set = new AIBasePlanSet(); set.Put(rec);
        string t = set.Write();
        var s2 = AIBasePlanSet.TryRead(t, out var read) == AIBasePlanSet.ReadResult.Ok ? read : null;
        var back = s2?.Find("base")?.Farm;
        var plain = new AIBasePlanSet(); var r0 = new BasePlanRecord(); AIBasePlanFlow.ApplyFarm(r0, Answer(("HeartBerrySeed", 4)), "h", 1); plain.Put(r0);
        string t0 = plain.Write();
        Program.Check(t.Contains("{\"seed\":\"SunSeed\",\"tiles\":0,\"why\":\"w\",\"ground\":[\"DugSand\"],\"short\":5,\"blocks\":0,\"need\":\"Sand 블록 2개 더 있으면 SunSeed 2칸\"}") && t.Contains("\"seen\":[\"HeartBerrySeed\",\"SunSeed\",\"BombPepperSeed\"]")
                      && back != null && back.Crops[1].Short == 5 && back.Crops[1].Blocks == 0 && back.Crops[0].Short == 0 && back.Crops[0].Blocks == -1 && back.Seen.Count == 3 && s2.Write() == t
                      && t.Contains("\"beds\":[{\"seed\":\"SunSeed\",\"ground\":\"Sand\",\"rects\":[[6,0,7,0]]}]") && back.Beds.Count == 1 && back.Beds[0].Rects[0] == (6, 0, 7, 0) && back.Fixes.Count == 0 && !t0.Contains("\"beds\"") && !t0.Contains("\"fixes\"")
                      && !t0.Contains("\"short\"") && !t0.Contains("\"blocks\"") && !t0.Contains("\"seen\""),
            "FARMPLAN record (B10): short · blocks only on a cut crop and seen only when there is one (an older file writes the same), read back the same");
    }

    // 4.2 F1 · F2 · F6 (FarmLook) and F5 (Farm, HostAgain)
    static void Triggers()
    {
        BasePlanRecord Rec(bool farmZone = true)
        {
            var r = new BasePlanRecord { BaseX = 0, BaseY = 0 };
            var z = new BasePlanZone { Id = farmZone ? "farm1" : "craft", Kind = farmZone ? "farm" : "craft" }; z.Rects.Add((0, 0, 3, 3)); r.Zones.Add(z);
            return r;
        }
        FarmSeen Seen(params string[] seeds) { var s = new FarmSeen(); s.Seeds.AddRange(seeds); return s; }
        var w = new BasePlanFlowTests.W("llm");
        var off = new BasePlanLook { On = false, BaseId = "base" };
        var away = new BasePlanLook { On = true, BaseId = "base", X = 5, Y = 0 };
        Program.Check(w.B.FarmLook(Rec(false), w.Look, Seen(), w.Now) == null && w.B.FarmLook(Rec(), off, Seen("HeartBerrySeed"), w.Now) == null
                      && w.B.FarmLook(Rec(), away, Seen("HeartBerrySeed"), w.Now) == null && w.B.FarmLook(null, w.Look, Seen("HeartBerrySeed"), w.Now) == null
                      && w.B.FarmLook(Rec(), w.Look, Seen(), w.Now) == null && w.F.Jobs.Count == 0,
            "FARMPLAN F1 (4.2): nothing without demand, with the switch off, a record of another base point, no record, or no seed");
        var r1 = Rec();
        var f1 = w.B.FarmLook(r1, w.Look, Seen("HeartBerrySeed"), w.Now);
        var again = w.B.FarmLook(r1, w.Look, Seen("HeartBerrySeed", "SunSeed"), w.Now);
        Program.Check((f1 == JudgeTrig.Queued || f1 == JudgeTrig.Later) && again == null && w.F.Jobs.Any(j => j.Kind == AIBasePlanFlow.FarmPlan && j.Why == JudgeWhy.First) && w.Logged("F1 seeds 1 kind(s)"),
            $"FARMPLAN F1: a design with a farm zone, no farm plan and a seed → farm_plan First ({f1}); none while it is open");
        var w2 = new BasePlanFlowTests.W("llm");
        var r2 = Rec(); r2.Farm = new BasePlanFarm(); r2.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 4 }); r2.Farm.KeepSeeds.Add("BombPepperSeed"); r2.Farm.Seen.Add("RockSeed");
        var known = w2.B.FarmLook(r2, w2.Look, Seen("BombPepperSeed", "HeartBerrySeed", "RockSeed"), w2.Now);
        var f2 = w2.B.FarmLook(r2, w2.Look, Seen("BombPepperSeed", "HeartBerrySeed", "RockSeed", "SunSeed"), w2.Now);
        Program.Check(known == null && (f2 == JudgeTrig.Queued || f2 == JudgeTrig.Later) && w2.F.Jobs.Any(j => j.Kind == AIBasePlanFlow.FarmPlan && j.Why == JudgeWhy.Changed) && w2.Logged("F2 new seed SunSeed"),
            $"FARMPLAN F2 (review-b0-b6 좋음 5): a kind in crops, keep_seeds or the kinds the judge saw calls nothing; a new kind → farm_plan Changed ({f2})");
        var w3 = new BasePlanFlowTests.W("llm");
        var r3 = Rec(); r3.Farm = new BasePlanFarm(); r3.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 6, Short = 4, Blocks = 1 });
        r3.Signals.Add(new BasePlanSignal { Key = SignalNow.FarmKey, Tries = 2, Stuck = true }); r3.Signals.Add(new BasePlanSignal { Key = "slot:station2x2", Tries = 2, Stuck = true });
        int blocks = 1;
        var s3 = Seen("HeartBerrySeed"); s3.BlocksFor = seed => seed == "HeartBerrySeed" ? blocks : 0;
        var same = w3.B.FarmLook(r3, w3.Look, s3, w3.Now);
        blocks = 4;   // min(short 4, 5)
        var f6 = w3.B.FarmLook(r3, w3.Look, s3, w3.Now);
        Program.Check(same == null && (f6 == JudgeTrig.Queued || f6 == JudgeTrig.Later) && w3.Logged("F6 ground blocks HeartBerrySeed 1→4") && !r3.Signal("farm").Stuck && r3.Signal("slot:station2x2").Stuck && w3.B.TakeChanged()
                      && w3.B.FarmLook(r3, w3.Look, new FarmSeen { }, w3.Now) == null,
            $"FARMPLAN F6 (4.2 · 4.3): blocks to spare of a cut crop's ground reaching min(its short, 5) → farm_plan Changed and the farm key's stuck released (the record to save); the same blocks → nothing ({f6})");
        var w4 = new BasePlanFlowTests.W("llm");
        var f5 = w4.B.Farm(w4.Look, JudgeWhy.HostAgain, w4.Now, "F5 host");
        Program.Check((f5 == JudgeTrig.Queued || f5 == JudgeTrig.Later) && w4.F.Jobs.Any(j => j.Kind == AIBasePlanFlow.FarmPlan && j.Why == JudgeWhy.HostAgain),
            "FARMPLAN F5 (4.2): the host's '/ai base 밭 다시' → farm_plan HostAgain");
    }

    static void FirstField()
    {
        var w = new BasePlanFlowTests.W("llm");
        var starter = new BasePlanRecord { BaseId = "base", Source = "code" };
        var craft = new BasePlanZone { Id = "craft", Kind = "craft" }; craft.Rects.Add((-9, 2, -2, 7)); starter.Zones.Add(craft);
        var store = new BasePlanZone { Id = "store", Kind = "store" }; store.Rects.Add((2, 2, 9, 7)); starter.Zones.Add(store);
        var path = new BasePlanZone { Id = "path1", Kind = "path" }; path.Rects.Add((-10, 0, 10, 1)); starter.Zones.Add(path);
        w.Set.Put(starter); w.In.Previous = starter; w.In.ForMainBase = true;
        var seeds = SeenOf("HeartBerrySeed");
        var want = w.B.FarmLook(starter, w.Look, seeds, w.Now);
        var repeat = w.B.FarmLook(starter, w.Look, seeds, w.Now);
        var host = w.B.FirstFarmHost(starter, w.Look, w.Now, w.Unix);
        Program.Check(want == JudgeTrig.Queued && repeat == null && host == JudgeTrig.Merged && w.F.Jobs.Count == 1
                      && w.F.Jobs[0].Kind == AIBasePlanFlow.BasePlan && !w.F.Jobs[0].More && w.B.SignalOf("base") == SignalNow.FirstFarmKey,
            "FARMPLAN starter: seeds queue one base_plan for the first field, and auto/host requests during it do not queue another");
        // 3판 2.7: keep:true is the design before as it is — the first field comes as the whole design with the farm added
        var verdict = BasePlanFlowTests.Judge(w, "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-9,2,-2,7]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[2,2,9,7]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[-10,0,10,1]]},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-5,-4,-5,-4]]}],\"slots\":[],\"digs\":[],\"keep\":false,\"why\":\"open soil\"}");
        var rec = w.B.Done(w.Set, verdict, w.Look, w.Unix);
        var next = w.B.FarmLook(rec, w.Look, () => seeds, w.Now, () => true, w.Unix);
        Program.Check(verdict.Act == JudgeAct.Accept && rec?.Zones.Count == 4 && rec.Signal(SignalNow.FirstFarmKey) == null
                      && next == JudgeTrig.Queued && w.F.Jobs.Count == 1 && w.F.Jobs[0].Kind == AIBasePlanFlow.FarmPlan,
            $"FARMPLAN starter: accepted one-tile field keeps the workshop, then queues normal crop planning ({verdict.Act} {verdict.Why}, {next})");

        var intent = new BasePlanFlowTests.W("llm");
        var empty = new BasePlanRecord();
        Program.Check(intent.B.FarmLook(empty, intent.Look, new FarmSeen { WantsField = true }, intent.Now) == JudgeTrig.Queued
                      && intent.F.Jobs.Single().Kind == AIBasePlanFlow.BasePlan,
            "FARMPLAN starter: a farming goal can request the first field before seeds arrive");
    }

    static void FirstFieldWait()
    {
        var w = new BasePlanFlowTests.W("llm");
        var rec = new BasePlanRecord(); w.Set.Put(rec);
        var baseJob = w.B.Host(rec, w.Look, w.Now);
        var host = w.B.FirstFarmHost(rec, w.Look, w.Now, w.Unix);
        Program.Check(baseJob == JudgeTrig.Queued && host == JudgeTrig.Merged && w.F.Jobs.Count == 1 && !w.F.Jobs[0].More,
            "FARMPLAN starter host: waits behind an unrelated base design without adding an untyped extra request");
        var unrelated = BasePlanFlowTests.Judge(w, "bad");
        w.B.Done(w.Set, unrelated, w.Look, w.Unix);
        var follow = w.B.FarmLook(rec, w.Look, new FarmSeen(), w.Now);
        Program.Check(follow == JudgeTrig.Later && w.B.SignalOf("base") == SignalNow.FirstFarmKey && w.F.Jobs[0].NotBefore > w.Now,
            $"FARMPLAN starter host: proceeds without seeds after the earlier design, with the ordinary host gap ({follow})");

        var x = new BasePlanFlowTests.W("llm");
        var field = FarmRec(); x.Set.Put(field);
        var first = new BasePlanSignal { Key = SignalNow.FirstFarmKey, Judged = true, Wait = "d1", Tries = 1 };
        field.Signals.Add(first);
        var dig = new BasePlanDig { Id = "d1", State = BasePlanDig.Doing }; field.Digs.Add(dig);
        var seen = SeenOf("HeartBerrySeed");
        int reads = 0;
        var waiting = x.B.FarmLook(field, x.Look, () => seen, x.Now, () => { reads++; return false; });
        dig.State = BasePlanDig.Stopped; dig.StopWhy = BasePlanDig.AllSkipped;
        var stuck = x.B.FarmLook(field, x.Look, () => seen, x.Now, () => false);
        var held = x.B.FarmLook(field, x.Look, () => seen, x.Now + AIBasePlanFlow.AutoGapMs, () => false);
        Program.Check(waiting == null && reads == 0 && stuck == null && held == null && first.Stuck && x.F.Jobs.Count == 0,
            "FARMPLAN starter: open excavation defers crops; a failed excavation with no open soil counts once and a stuck request stays held");
        var retry = x.B.FirstFarmHost(field, x.Look, x.Now, x.Unix);
        Program.Check(retry == JudgeTrig.Queued && !first.Stuck && first.Tries == 0 && x.F.Jobs.Single().Kind == AIBasePlanFlow.BasePlan,
            "FARMPLAN starter: explicit host retry releases only the first-field failure and requests the base design again");

        var y = new BasePlanFlowTests.W("llm");
        var dugField = FarmRec();
        dugField.Signals.Add(new BasePlanSignal { Key = SignalNow.FirstFarmKey, Judged = true, Wait = "d1" });
        dugField.Digs.Add(new BasePlanDig { Id = "d1", State = BasePlanDig.Done });
        Program.Check(y.B.FarmLook(dugField, y.Look, () => seen, y.Now, () => null) == null
                      && y.B.FarmLook(dugField, y.Look, () => seen, y.Now, () => true) == JudgeTrig.Queued
                      && y.F.Jobs.Single().Kind == AIBasePlanFlow.FarmPlan,
            "FARMPLAN starter: after excavation, unread soil waits and confirmed available soil starts the crop plan");

        var ordinary = FarmRec();
        var ordinaryPlot = ordinary.Zones.Find(z => z.Kind == "farm").Rects[0];
        var ordinaryDig = new BasePlanDig { Id = "d2", State = BasePlanDig.Planned };
        ordinaryDig.Todo.Add((ordinaryPlot.y1, ordinaryPlot.x1, ordinaryPlot.x1));
        ordinary.Digs.Add(ordinaryDig);
        bool? blocked = AIBasePlanFlow.FirstFarmReady(ordinary, () => false);
        ordinaryDig.State = BasePlanDig.Done;
        Program.Check(blocked == null && AIBasePlanFlow.FirstFarmReady(ordinary, () => true) == true,
            "FARMPLAN a first field proposed by an ordinary layout waits for its excavation even without a farm signal");
    }

    // the accept through the runner: the kinds of the facts become the plan's seen (F2 does not call again for one left out)
    static void FarmDone()
    {
        var w = new BasePlanFlowTests.W("llm");
        w.Set.Put(new BasePlanRecord { BaseX = 0, BaseY = 0 });
        w.B.Farm(w.Look, JudgeWhy.First, w.Now, "F1 test");
        var d = BasePlanFlowTests.Judge(w, "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":20,\"why\":\"체력\"}],\"keep_seeds\":[],\"why\":\"t\"}");
        var r = w.B.Done(w.Set, d, w.Look, w.Unix);
        Program.Check(r?.Farm != null && r.Farm.Total == 20 && r.Farm.Seen.SequenceEqual(new[] { "HeartBerrySeed", "CarrockSeed" }) && AIFarmPlanFacts.NewSeeds(r.Farm, new[] { "CarrockSeed", "HeartBerrySeed" }).Count == 0
                      && w.Logged("farm plan #") && w.Logged("(grounds not known: as answered)"),
            "FARMPLAN accept (B10): the facts' seed kinds kept as seen — CarrockSeed, left out of both lists, calls F2 no more; no fit → as answered (logged)");
    }

    static FarmPlanInput Input()
    {
        var f = new FarmPlanInput { Members = 3, FarmRoom = 40 };
        f.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 9, Chest = 5, GrowSec = 600, Raw = "배고픔 +8, 체력 +20", Grounds = "일군 Dirt", GroundOk = 28, Planted = 4 });
        f.Seeds.Add(new FarmSeedFact { Seed = "CarrockSeed", Crop = "Carrock", Bag = 3, Chest = 12 });
        f.Seeds.Add(new FarmSeedFact { Seed = "BombPepperSeed", Crop = "BombPepper", Bag = 4 });
        return f;
    }

    static void Rules()
    {
        var f = Input();
        var v = AIFarmPlanRules.Check(f, "```json\n{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":16,\"why\":\"체력\"},{\"seed\":\"Nope\",\"tiles\":3},{\"seed\":\"CarrockSeed\",\"tiles\":0},{\"seed\":\"CarrockSeed\",\"tiles\":201},{\"seed\":\"HeartBerrySeed\",\"tiles\":4},{\"seed\":\"CarrockSeed\",\"tiles\":12.5}],\"keep_seeds\":[\"BombPepperSeed\",\"HeartBerrySeed\",\"Nope\"],\"why\":\"t\"}\n```");
        Program.Check(v.Result == FarmPlanVerdict.Kind.Accept && v.Crops.Count == 1 && v.Crops[0] == ("HeartBerrySeed", 16, "체력") && v.Total == 16 && v.KeepSeeds.SequenceEqual(new[] { "BombPepperSeed" })
                      && v.Warnings.Exists(w => w.Contains("모르는 씨앗 'Nope'")) && v.Warnings.Count(w => w.Contains("1~200 정수가 아님")) == 3 && v.Warnings.Exists(w => w.Contains("같은 씨앗이 또 나옴"))
                      && v.Warnings.Exists(w => w.Contains("keep_seeds 'HeartBerrySeed' 버림: crops에 있음")),
            $"FARMPLAN check: an unknown seed, tiles 0 / 201 / 12.5, a seed twice dropped (each said); keep_seeds known and not in crops — {string.Join(" | ", v.Warnings)}");
        var over = AIFarmPlanRules.Check(f, "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":200},{\"seed\":\"CarrockSeed\",\"tiles\":200},{\"seed\":\"BombPepperSeed\",\"tiles\":1}]}");
        var over2 = AIFarmPlanRules.Check(f, "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":200},{\"seed\":\"CarrockSeed\",\"tiles\":200},{\"seed\":\"BombPepperSeed\",\"tiles\":1}]}", 2);
        var none = AIFarmPlanRules.Check(f, "{\"crops\":[{\"seed\":\"Nope\",\"tiles\":3}]}");
        var bad = AIFarmPlanRules.Check(f, "심을 것: 하트베리");
        var noCrops = AIFarmPlanRules.Check(f, "{\"plan\":[]}");
        Program.Check(over.Result == FarmPlanVerdict.Kind.AskAgain && over.Error == "합계 401칸 > 400" && over.RetryNote.Contains("합계 401칸 > 400") && over2.Result == FarmPlanVerdict.Kind.None
                      && none.Result == FarmPlanVerdict.Kind.AskAgain && none.Error == "쓸 수 있는 작물이 없음" && bad.Result == FarmPlanVerdict.Kind.AskAgain && bad.Error == "JSON 객체가 아님" && noCrops.Error.StartsWith("crops 칸"),
            "FARMPLAN check: a total over 400, no crop left, no JSON, no crops field → ask again with why; the second time None");
        // the plan at least 10 tiles: a total under 10 is asked again with why (as a total over 400), the second time None; 10 is taken
        var under = AIFarmPlanRules.Check(f, "{\"crops\":[{\"seed\":\"BombPepperSeed\",\"tiles\":1,\"why\":\"씨앗 1개\"}],\"keep_seeds\":[],\"why\":\"t\"}");
        var under2 = AIFarmPlanRules.Check(f, "{\"crops\":[{\"seed\":\"BombPepperSeed\",\"tiles\":1}]}", 2);
        var ten = AIFarmPlanRules.Check(f, "{\"crops\":[{\"seed\":\"BombPepperSeed\",\"tiles\":6},{\"seed\":\"HeartBerrySeed\",\"tiles\":4}]}");
        Program.Check(under.Result == FarmPlanVerdict.Kind.AskAgain && under.Error == $"합계 1칸 < {AIFarmPlanRules.MinTotal}" && under.RetryNote.Contains("합계 1칸 < 10") && under.RetryNote.Contains("합계 10~400칸으로 준다")
                      && under2.Result == FarmPlanVerdict.Kind.None && ten.Result == FarmPlanVerdict.Kind.Accept && ten.Total == 10,
            $"FARMPLAN check (밭 10칸 이상): a total of 1 → ask again with why ({under.Error}); the second time None; a total of 10 → Accept");
        // with 1 seed a 10-tile plan tills by the seeds (Want 1), not by the plan's tiles
        var plan = new BasePlanFarm { Total = 10 }; plan.Crops.Add(new BasePlanCrop { Seed = "BombPepperSeed", Tiles = 10 });
        var vi = new FarmPlanViewInput { Farm = plan };
        for (int x = 0; x < 10; x++) vi.Tiles.Add(new FarmPlanTile { X = x, Y = 0, Seed = "BombPepperSeed", Room = true, InView = true });
        vi.Seeds["BombPepperSeed"] = 1;
        var view = FarmPlanView.Make(vi);
        Program.Check(view.Want == 1 && view.Room == 10 && view.Left == 10 && view.Hoe.Count == 10,
            $"FARMPLAN check (밭 10칸 이상): 1 seed on a 10-tile plan — Want {view.Want} (the seeds), the hoe's candidates the plan's room tiles ({view.Hoe.Count})");
    }

    static void PlantedSeeds()
    {
        const string raw = "{\"crops\":[{\"seed\":\"CarrockSeed\",\"tiles\":10}],\"beds\":[{\"seed\":\"CarrockSeed\",\"ground\":\"Stone\",\"rects\":[[0,0,9,0]]}]}";
        var fit = new FarmFit { Known = true };
        fit.SeedGrounds["CarrockSeed"] = new List<string> { "Stone" };
        for (int x = 0; x < 10; x++)
            fit.Zone.Add(new FarmZoneTile { X = x, Y = 0, Code = 'p', Ground = "Stone", CropSeed = "CarrockSeed" });
        var input = new FarmPlanInput { FarmRoom = AIFarmPlanFacts.Room(fit, true) };
        var seed = new FarmSeedFact { Seed = "CarrockSeed", Crop = "Carrock", Planted = 10 };
        AIFarmPlanFacts.Fill(seed, fit);
        if (input.CanPlan(seed)) input.Seeds.Add(seed);
        var v = AIFarmPlanRules.Check(input, raw);
        var beds = AIFarmBeds.Valid(v.Beds, v, fit, v.Warnings);
        Program.Check(seed.Count == 0 && seed.GroundOk == 10 && input.Seeds.Count == 1
            && v.Result == FarmPlanVerdict.Kind.Accept && v.Crops.Single().seed == seed.Seed
            && beds.Single().Seed == seed.Seed && v.Warnings.Count == 0
            && AIFarmPlanRules.Prompt(input, fit).Contains("구역당 최대 16개"),
            "FARMPLAN planted crop with no spares keeps its ground, crop and bed");

        input.Previous.Add((seed.Seed, 10));
        seed.Planted = 0;
        var gone = AIFarmPlanRules.Check(input, raw);
        Program.Check(!input.CanPlan(seed) && gone.Crops.Count == 0 && gone.Result == FarmPlanVerdict.Kind.AskAgain
            && gone.Warnings.Exists(w => w.Contains("모르는 씨앗")) && AIFarmBeds.Valid(gone.Beds, gone, fit, null).Count == 0,
            "FARMPLAN fully read field rejects an extinct crop even in stale input");
        fit.ZoneKnown = false;
        input.FarmRoom = AIFarmPlanFacts.Room(fit, true);
        Program.Check(input.CanPlan(seed) && !input.CanPlan(new FarmSeedFact { Seed = "BloatOatSeed" })
            && AIFarmPlanRules.Check(input, raw).Result == FarmPlanVerdict.Kind.Accept,
            "FARMPLAN unread field protects only previous crops with no stock or observed plants");
    }

    static void RootSpreads()
    {
        var f = new FarmPlanInput { Members = 1, FarmRoom = 24 };
        f.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 6 });
        f.Seeds.Add(new FarmSeedFact { Seed = "RootPlantSeed", Crop = "RootPlant", Bag = 6, RootSpreads = true });

        string prompt = AIFarmPlanRules.Prompt(f);
        bool textOk = prompt.Contains("RootPlantSeed ×6") && prompt.Contains("[큰 뿌리 번식 — 일반 기지 밭 비권장]")
            && prompt.Contains("주변 칸으로 통행을 막는 큰 뿌리를 번식시키는 씨앗은 일반 기지 밭에 심지 않고 keep_seeds에 둔다");

        // 1) Mixed root + non-root on turn 1 -> no silent drop; 1-time confirmation AskAgain naming seed & tiles
        string mixedRaw = "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":12},{\"seed\":\"RootPlantSeed\",\"tiles\":6}],\"keep_seeds\":[],\"why\":\"t\"}";
        var mixed1 = AIFarmPlanRules.Check(f, mixedRaw, 1);
        bool mixed1Ok = mixed1.Result == FarmPlanVerdict.Kind.AskAgain && mixed1.RootConfirmAsked
            && mixed1.Crops.Count == 2
            && mixed1.RetryNote.Contains("[큰 뿌리 번식 씨앗 포함 1회 확인]")
            && mixed1.RetryNote.Contains("RootPlantSeed 6칸")
            && !mixed1.RetryNote.Contains("[앞 답을 쓰지 못함");

        // 2) Turn 2 re-choosing root seed -> accepted as-is (no code blocking or silent drop)
        var mixed2 = AIFarmPlanRules.Check(f, mixedRaw, 2);
        bool mixed2Ok = mixed2.Result == FarmPlanVerdict.Kind.Accept && !mixed2.RootConfirmAsked
            && mixed2.Crops.Count == 2 && mixed2.Crops[1].seed == "RootPlantSeed" && mixed2.Crops[1].tiles == 6;

        // 3) Root-only answer when non-root exists -> turn 1 asks once, turn 2 accepts if re-chosen
        string rootOnlyRaw = "{\"crops\":[{\"seed\":\"RootPlantSeed\",\"tiles\":12}],\"keep_seeds\":[],\"why\":\"t\"}";
        var rootOnly1 = AIFarmPlanRules.Check(f, rootOnlyRaw, 1);
        var rootOnly2 = AIFarmPlanRules.Check(f, rootOnlyRaw, 2);
        bool rootOnlyOk = rootOnly1.Result == FarmPlanVerdict.Kind.AskAgain && rootOnly1.RootConfirmAsked
            && rootOnly1.RetryNote.Contains("RootPlantSeed 12칸")
            && rootOnly2.Result == FarmPlanVerdict.Kind.Accept && rootOnly2.Crops.Count == 1 && rootOnly2.Crops[0].seed == "RootPlantSeed";

        // 4) Unrelated HostNotes ("작업실은 동쪽") and host root note behave identically: turn 1 asks once, turn 2 accepts
        var unrelatedHost = new FarmPlanInput { Members = 1, FarmRoom = 24 };
        unrelatedHost.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 6 });
        unrelatedHost.Seeds.Add(new FarmSeedFact { Seed = "RootPlantSeed", Crop = "RootPlant", Bag = 6, RootSpreads = true });
        unrelatedHost.HostNotes.Add("작업실은 동쪽에 둬줘");
        var u1 = AIFarmPlanRules.Check(unrelatedHost, rootOnlyRaw, 1);
        var u2 = AIFarmPlanRules.Check(unrelatedHost, rootOnlyRaw, 2);
        var withRootHost = new FarmPlanInput { Members = 1, FarmRoom = 24 };
        withRootHost.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 6 });
        withRootHost.Seeds.Add(new FarmSeedFact { Seed = "RootPlantSeed", Crop = "RootPlant", Bag = 6, RootSpreads = true });
        withRootHost.HostNotes.Add("RootPlantSeed도 심어줘");
        var h1 = AIFarmPlanRules.Check(withRootHost, rootOnlyRaw, 1);
        var h2 = AIFarmPlanRules.Check(withRootHost, rootOnlyRaw, 2);
        bool hostOk = u1.Result == FarmPlanVerdict.Kind.AskAgain && u1.RootConfirmAsked && u2.Result == FarmPlanVerdict.Kind.Accept
            && h1.Result == FarmPlanVerdict.Kind.AskAgain && h1.RootConfirmAsked && h2.Result == FarmPlanVerdict.Kind.Accept
            && h2.Crops.Count == 1 && h2.Crops[0].seed == "RootPlantSeed";

        // 5) Under MinTotal with root seed -> format/range error takes precedence without triggering RootConfirmAsked
        var underRoot = AIFarmPlanRules.Check(f, "{\"crops\":[{\"seed\":\"RootPlantSeed\",\"tiles\":4}],\"keep_seeds\":[],\"why\":\"t\"}", 1);
        bool underOk = underRoot.Result == FarmPlanVerdict.Kind.AskAgain && !underRoot.RootConfirmAsked && underRoot.Error.Contains("합계 4칸 < 10");

        // 6) Only root seeds available -> accepted immediately on turn 1 without reask
        var onlyRootIn = new FarmPlanInput { Members = 1, FarmRoom = 24 };
        onlyRootIn.Seeds.Add(new FarmSeedFact { Seed = "RootPlantSeed", Crop = "RootPlant", Bag = 6, RootSpreads = true });
        var onlyRootAns = AIFarmPlanRules.Check(onlyRootIn, rootOnlyRaw, 1);
        bool onlyRootOk = onlyRootAns.Result == FarmPlanVerdict.Kind.Accept && !onlyRootAns.RootConfirmAsked
            && onlyRootAns.Crops.Count == 1 && onlyRootAns.Crops[0].seed == "RootPlantSeed";

        Program.Check(textOk && mixed1Ok && mixed2Ok && rootOnlyOk && hostOk && underOk && onlyRootOk,
            $"FARMPLAN root-spread seeds: prompt={textOk}, mixed1={mixed1Ok}, mixed2={mixed2Ok}, rootOnly={rootOnlyOk}, host={hostOk}, under={underOk}, onlyRoot={onlyRootOk}");
    }

    static void RootSpreadFlow()
    {
        FarmPlanInput MakeInput(params string[] notes)
        {
            var f = new FarmPlanInput { Members = 2, FarmRoom = 24 };
            f.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 8 });
            f.Seeds.Add(new FarmSeedFact { Seed = "RootSeed", Crop = "RootPlant", Bag = 6, RootSpreads = true });
            f.HostNotes.AddRange(notes);
            return f;
        }
        (JudgeDo done, List<JudgeSend> sends) RunSeq(FarmPlanInput input, params Func<JudgeSend, JudgeReply>[] steps)
        {
            var w = new BasePlanFlowTests.W("llm");
            var sends = new List<JudgeSend>();
            w.B.Farm(w.Look, JudgeWhy.First, w.Now, "test: root confirm");
            var read = w.Until(30_000);
            Program.Check(read.Act == JudgeAct.Read, "FARMPLAN root flow: expected Read, got " + read.Act);
            w.F.MapRead(read.Job, AIBasePlanFlow.MapOf(input), w.Now);
            JudgeDo d = w.Tick();
            int i = 0;
            while (d.Act == JudgeAct.Send && i < steps.Length)
            {
                sends.Add(d.Send);
                w.Pass(5000);
                w.F.Replied(d.Send, steps[i++](d.Send), w.Now);
                d = w.Tick();
            }
            return (d, sends);
        }

        string rootRaw = "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":12},{\"seed\":\"RootSeed\",\"tiles\":8}],\"keep_seeds\":[],\"why\":\"t\"}";
        string cleanRaw = "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":20}],\"keep_seeds\":[\"RootSeed\"],\"why\":\"ok\"}";

        // A) Turn 1 root -> 1-time confirm reask -> Turn 2 re-chosen root -> Accept (100% respected)
        var a = RunSeq(MakeInput("작업실은 동쪽"), s => BasePlanFlowTests.Ok(s, rootRaw), s => BasePlanFlowTests.Ok(s, rootRaw));
        var aV = a.done.Verdict as FarmPlanVerdict;
        bool okA = a.done.Act == JudgeAct.Accept && a.sends.Count == 2
            && a.sends[1].Retry.Contains("[큰 뿌리 번식 씨앗 포함 1회 확인]") && a.sends[1].Retry.Contains("RootSeed 8칸")
            && aV != null && aV.Crops.Count == 2 && aV.Crops[1].seed == "RootSeed" && aV.Crops[1].tiles == 8;

        // B) Turn 1 root -> 1-time confirm reask -> Turn 2 switched to non-root -> Accept
        var b = RunSeq(MakeInput(), s => BasePlanFlowTests.Ok(s, rootRaw), s => BasePlanFlowTests.Ok(s, cleanRaw));
        var bV = b.done.Verdict as FarmPlanVerdict;
        bool okB = b.done.Act == JudgeAct.Accept && b.sends.Count == 2
            && bV != null && bV.Crops.Count == 1 && bV.Crops[0].seed == "HeartBerrySeed" && bV.KeepSeeds.Contains("RootSeed");

        // C) Turn 1 root (valid) -> Turn 2 broken JSON (1st bad answer) -> Turn 3 valid root -> Accept (3 sends max)
        var c = RunSeq(MakeInput(), s => BasePlanFlowTests.Ok(s, rootRaw), s => BasePlanFlowTests.Ok(s, "not json"), s => BasePlanFlowTests.Ok(s, rootRaw));
        var cV = c.done.Verdict as FarmPlanVerdict;
        bool okC = c.done.Act == JudgeAct.Accept && c.sends.Count == 3
            && c.sends[1].Retry.Contains("[큰 뿌리 번식 씨앗 포함 1회 확인]")
            && c.sends[2].Retry.Contains("[앞 답을 쓰지 못함:")
            && cV != null && cV.Crops.Count == 2 && cV.Crops[1].seed == "RootSeed";

        // D) Turn 1 root (valid) -> Turn 2 broken JSON -> Turn 3 broken JSON -> StandIn (capped at 3 sends)
        var d = RunSeq(MakeInput(), s => BasePlanFlowTests.Ok(s, rootRaw), s => BasePlanFlowTests.Ok(s, "not json"), s => BasePlanFlowTests.Ok(s, "still bad"));
        bool okD = d.done.Act == JudgeAct.StandIn && d.sends.Count == 3 && d.done.Why.Contains("나쁜 답 2번");

        // E) Turn 1 broken JSON -> Turn 2 valid root (still gets 1-time confirm!) -> Turn 3 valid root -> Accept
        var e = RunSeq(MakeInput(), s => BasePlanFlowTests.Ok(s, "not json"), s => BasePlanFlowTests.Ok(s, rootRaw), s => BasePlanFlowTests.Ok(s, rootRaw));
        var eV = e.done.Verdict as FarmPlanVerdict;
        bool okE = e.done.Act == JudgeAct.Accept && e.sends.Count == 3
            && e.sends[1].Retry.Contains("[앞 답을 쓰지 못함:")
            && e.sends[2].Retry.Contains("[큰 뿌리 번식 씨앗 포함 1회 확인]")
            && eV != null && eV.Crops.Count == 2 && eV.Crops[1].seed == "RootSeed";

        // F) Turn 1 broken JSON -> Turn 2 broken JSON -> StandIn (2 sends, unchanged)
        var f2 = RunSeq(MakeInput(), s => BasePlanFlowTests.Ok(s, "not json"), s => BasePlanFlowTests.Ok(s, "still bad"));
        bool okF = f2.done.Act == JudgeAct.StandIn && f2.sends.Count == 2 && f2.done.Why.Contains("나쁜 답 2번");

        // G) PassOn (503 login) on turn 1 switches member without consuming RootConfirmed or BadAnswers
        var g = RunSeq(MakeInput(), s => BasePlanFlowTests.Err(503, "login"), s => BasePlanFlowTests.Ok(s, rootRaw), s => BasePlanFlowTests.Ok(s, rootRaw));
        bool okG = g.done.Act == JudgeAct.Accept && g.sends.Count == 3
            && g.sends[0].Member == "claude" && g.sends[1].Member == "gpt" && g.sends[1].Retry == ""
            && g.sends[2].Retry.Contains("[큰 뿌리 번식 씨앗 포함 1회 확인]");

        Program.Check(okA && okB && okC && okD && okE && okF && okG,
            $"FARMPLAN root-spread JudgeFlow: A={okA}, B={okB}, C={okC}, D={okD}, E={okE}, F={okF}, G={okG}");
    }

    static void Text()
    {
        var f = Input();
        string p = AIFarmPlanRules.Prompt(f);
        Program.Check(p.Contains("모든 씨앗을 다 심지 말 것") && p.Contains("합계가 밭 구역 자리보다 커도 된다") && p.Contains("밭 구역 자리 40칸") && p.Contains("답은 JSON 하나만")
                      && p.Contains("- 합계는 10칸 이상으로 정한다(씨앗이 적어도 거두면 씨앗이 다시 나오니 밭을 미리 잡는다).")
                      && p.Contains("HeartBerrySeed ×14(가방 9, 상자 5) → HeartBerry, 자람 약 600초, 날로: 배고픔 +8, 체력 +20 / 심는 바닥: 일군 Dirt / 밭 구역에 맞는 바닥 28칸 / 지금 심은 칸 4")
                      && p.Contains("CarrockSeed ×15(가방 3, 상자 12) → Carrock, 자람 시간 모름, 날로: 효과 모름 / 지금 심은 칸 0"),
            "FARMPLAN text: the instructions of 5.2, the room, one line per seed in 5.2's form (unknown parts said so)");
        string h = AIFarmPlanRules.InputHash(f); f.Seeds[0].Bag++;
        Program.Check(h.Length == 16 && h != AIFarmPlanRules.InputHash(f) && AIFarmPlanRules.PromptRev == 5, "FARMPLAN text: the input hash changes with the facts; prompt rev 5");
        // the ground fix on: the beds lines, the block line and the zone's map in the text and the hash; off: none of them (the same text
        // as no fit), the rev the same
        var on = FitOf(); var off = FitOf(groundOn: false);
        on.BlockParts.Add(new FarmBlockPart { Tileset = "Dirt", Item = "WallDirtBlock", Chest = 2, Host = 3 }); AIFarmPlanFacts.SumBlocks(on);
        string pOn = AIFarmPlanRules.Prompt(f, on), pOff = AIFarmPlanRules.Prompt(f, off);
        Program.Check(pOn.Contains("beds에 작물·바닥·직사각형을 준다") && pOn.Contains("\"beds\":[{\"seed\"") && pOn.Contains("[바닥 블록] Dirt: WallDirtBlock 2(상자 2; 호스트 가방 3는 못 씀)")
                      && pOn.Contains("[밭 구역] x=0..9, y=0..0 (") && pOn.Contains("\n범례: d Dirt · s Stone(괭이 불가)") && pOn.Contains("\n       0123456789\n") && pOn.Contains("     0 ddddDDsss") && pOn.Contains("못 바꿈(물 옆·삽 불가): (9,0)")
                      && pOff == AIFarmPlanRules.Prompt(f) && !pOff.Contains("beds") && !pOff.Contains("[바닥 블록]")
                      && AIFarmPlanRules.InputHash(f, on) != AIFarmPlanRules.InputHash(f) && AIFarmPlanRules.InputHash(f, off) == AIFarmPlanRules.InputHash(f),
            "FARMPLAN text (ground fix): on — the beds lines and answer shape, the block line (the host's bag apart), the zone's map (legend, rows, the cannot-change line) in the text and the hash; off — none of them");
        var unknownZone = FitOf(); unknownZone.ZoneKnown = false;
        Program.Check(AIFarmPlanRules.Prompt(f, unknownZone).Contains("밭 구역 바닥: 모름"), "FARMPLAN text (ground fix): the zone not read whole — '밭 구역 바닥: 모름' for the map");
    }

    static string B6 => Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "baseplan", "b6");

    // the G6 case farm-ground-x14-wall6 (a Dirt zone at x 14..17, HeartBerrySeed and CarrockSeed, WallStoneBlock 6 in the chest): its
    // prompt gives the Carrock line the ground fix words and the HeartBerry line none
    static void G6Wall6()
    {
        string dir = Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "baseplan", "g6", "farm-ground-x14-wall6");
        string o = Path.Combine(Path.GetTempPath(), "g6-wall6-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        var save = Console.Out; Console.SetOut(TextWriter.Null);
        string p;
        try { BasePlanTool.Prep(dir, o); p = File.ReadAllText(Path.Combine(o, "prompt.txt")); }
        finally { Console.SetOut(save); }
        try { Directory.Delete(o, true); } catch { }
        Program.Check(p.Contains("\nCarrockSeed ×8(가방 8, 상자 0) → Carrock, 자람 약 600초, 날로: 배고픔 +7, HealOverTime +41 / 심는 바닥: 일군 Stone / 밭 구역에 맞는 바닥 0칸 / 지금 심은 칸 0 (바닥을 바꾸면 심을 수 있음: 쓸 수 있는 WallStoneBlock 6)\n")
                      && p.Contains("\nHeartBerrySeed ×10(가방 8, 상자 2) → HeartBerry, 자람 약 600초, 날로: 배고픔 +9, HealOverTime +28 / 심는 바닥: 일군 Dirt / 밭 구역에 맞는 바닥 16칸 / 지금 심은 칸 0\n")
                      && p.Contains("Stone: WallStoneBlock 6(상자 6)") && p.Contains("[밭 구역] x=14..17, y=-7..-4 ("),
            "FARMPLAN G6 farm-ground-x14-wall6: the Carrock line ends '(바닥을 바꾸면 심을 수 있음: 쓸 수 있는 WallStoneBlock 6)', the HeartBerry line has no such words, the block line and the map as the live prompt A");
    }

    static void ToolCases()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "b6-cases-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        var save = Console.Out; Console.SetOut(TextWriter.Null);
        try { BasePlanTool.MakeCases(tmp); } finally { Console.SetOut(save); }
        var diff = new List<string>();
        foreach (var c in new[] { "syn-room", "syn-narrow1", "syn-narrow2" })
            foreach (var f in new[] { "area-input.json", "case.json" })
            {
                string a = File.ReadAllText(Path.Combine(tmp, c, f)).Replace("\r\n", "\n"), b = File.Exists(Path.Combine(B6, c, f)) ? File.ReadAllText(Path.Combine(B6, c, f)).Replace("\r\n", "\n") : null;
                if (a != b) diff.Add($"{c}/{f}");
            }
        try { Directory.Delete(tmp, true); } catch { }
        Program.Check(diff.Count == 0, "FARMPLAN tool: the synthetic B6 cases in fixtures/baseplan/b6 are what --base-plan-make-cases writes — " + string.Join(", ", diff));
        var preps = new List<string>();
        save = Console.Out; Console.SetOut(TextWriter.Null);
        try
        {
            foreach (var d in Directory.GetDirectories(B6).OrderBy(x => x, StringComparer.Ordinal))
            {
                string o = Path.Combine(Path.GetTempPath(), "b6-prep-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                BasePlanTool.Prep(d, o);
                string p = File.ReadAllText(Path.Combine(o, "prompt.txt"));
                preps.Add($"{Path.GetFileName(d)}:{p.Length}:{(p.Contains("[답 형식] JSON 하나로 쓴다.") || p.Contains("답은 JSON 하나만") ? "ok" : "no")}");
                try { Directory.Delete(o, true); } catch { }
            }
        }
        finally { Console.SetOut(save); }
        Program.Check(preps.Count == 7 && preps.All(p => p.EndsWith(":ok")) && preps.All(p => int.Parse(p.Split(':')[1]) < 12000),
            "FARMPLAN tool: all 7 B6 cases prep (the prompt under 12000 chars, the answer shape in it) — " + string.Join(", ", preps));
    }

    static System.Collections.Generic.Dictionary<string, object> CheckRaw(string caseName, string raw, int asked = 1)
    {
        string o = Path.Combine(Path.GetTempPath(), "b6-check-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(o);
        File.WriteAllText(Path.Combine(o, "raw.txt"), raw);
        var save = Console.Out; Console.SetOut(TextWriter.Null);
        try { BasePlanTool.CheckOne(Path.Combine(B6, caseName), Path.Combine(o, "raw.txt"), asked, o); } finally { Console.SetOut(save); }
        var v = ExpJson.Parse(File.ReadAllText(Path.Combine(o, "verdict.json"))) as System.Collections.Generic.Dictionary<string, object>;
        v["__picture"] = File.Exists(Path.Combine(o, "picture.txt")) ? File.ReadAllText(Path.Combine(o, "picture.txt")) : "";
        v["__retry"] = File.Exists(Path.Combine(o, "retry-prompt.txt")) ? File.ReadAllText(Path.Combine(o, "retry-prompt.txt")) : "";
        try { Directory.Delete(o, true); } catch { }
        return v;
    }

    static void ToolCheck()
    {
        // syn-narrow1: the room x -3..3, y -3..2; a farm dug south (y -8..-4) and named in its rects too
        string good = "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-3,0,-1,2]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[2,1,3,2]]},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-3,-3,3,-2],[-3,-8,3,-4]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[0,-1,0,2]]}],\"slots\":[],\"digs\":[{\"for\":\"farm1\",\"rects\":[[-3,-8,3,-4]]}],\"keep\":false,\"why\":\"t\"}";
        var v = CheckRaw("syn-narrow1", good);
        Program.Check(ExpJson.GetS(v, "result") == "Accept" && ExpJson.GetI(v, "dig_tiles") == 35 && ExpJson.GetI(v, "farm_room") >= 20 && v["farm_ok"] is bool fo && fo && v["path_ok"] is bool po && po
                      && v["strict"] is bool st && st && v["overlay"] is bool ov && !ov && ExpJson.GetS(v, "farm_room_rule") == "marks .dg, dig tiles all" && ((string)v["__picture"]).Contains("칸 덧사실(레일·일군 땅·작물·괭이 못 씀): 없음")
                      && ((string)v["__picture"]).Contains("[검사 뒤 채운 자리]") && ((string)v["__picture"]).Contains("FFFFFFF") && ((string)v["__picture"]).Contains("길 이어짐"),
            "FARMPLAN tool: a narrow-room answer with digs → Accept, 35 dig tiles, farm room ≥ the plan (. d g, as the mod's hoe rule), the path walked again, strict pass; no overlay said in the verdict and the picture");
        var noDig = CheckRaw("syn-narrow1", "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-3,0,-1,2]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[2,1,3,2]]},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-3,-3,3,-2]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[0,-1,0,2]]}],\"slots\":[],\"digs\":[],\"keep\":false,\"why\":\"t\"}");
        Program.Check(ExpJson.GetS(noDig, "result") == "Accept" && noDig["strict"] is bool ns && !ns && noDig["farm_ok"] is bool nf && !nf,
            "FARMPLAN tool (HEAD B6 통과 정의): an Accept with no digs where the case needs them and too little farm room is not a strict pass");
        // the same answer shifted one tile east: the coordinate score names the shift
        string shifted = "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-2,0,0,2]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[3,1,4,2]]},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-2,-3,4,-2]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[1,-1,1,2]]}],\"slots\":[],\"digs\":[],\"keep\":false,\"why\":\"t\"}";
        var s = CheckRaw("syn-narrow1", shifted);
        var rects = (List<object>)s["rects"];
        var farm = rects.OfType<Dictionary<string, object>>().First(r => ExpJson.GetS(r, "kind") == "farm");
        var best = (List<object>)farm["best"];
        Program.Check((bool)farm["miscount"] && (double)best[0] == -1 && (double)best[1] == 0 && ExpJson.GetI(farm, "bad") == 2 && ((List<object>)farm["over"]).OfType<string>().Contains("x2+1"),
            $"FARMPLAN tool: a farm rect one tile too far east → miscount, best shift (-1,0), 2 bad tiles, overshoot x2+1 — {ExpJson.GetD(farm, "fit")} → {ExpJson.GetD(farm, "best_fit")}");
        // a bad answer: AskAgain with the retry prompt; asked twice → None
        var a = CheckRaw("syn-narrow1", "모르겠다");
        var b = CheckRaw("syn-narrow1", "모르겠다", 2);
        Program.Check(ExpJson.GetS(a, "result") == "AskAgain" && ((string)a["__retry"]).Contains("[앞 답을 읽지 못함: JSON 객체가 아님] [답 형식]대로 JSON 하나만 쓴다.") && ExpJson.GetS(b, "result") == "None" && (string)b["__retry"] == "",
            "FARMPLAN tool: no JSON → AskAgain and a retry prompt (Prompt + RetryNote); the second time None, no retry prompt");
        // the widen case: an answer that keeps nothing of the plan before → keep_lost counted
        var w = CheckRaw("s2-widen", "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[3,3,6,4]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[4,-4,10,-3]]},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-1,12,9,13]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[-5,-2,10,-2]]}],\"slots\":[],\"digs\":[],\"keep\":true,\"why\":\"t\"}", 2);
        // 3판 2.7 (J9): keep:true is the design before as it is — the answer's smaller zones are not used, nothing of the plan before lost
        Program.Check(ExpJson.GetI(w, "keep_lost", -1) == 0 && ExpJson.GetS(w, "result") == "Accept", $"FARMPLAN tool (3판 keep): a keep:true answer with smaller zones keeps the design before → keep_lost {ExpJson.GetI(w, "keep_lost", -1)} ({ExpJson.GetS(w, "keep_why")})");
    }

    static void ExpandRules()
    {
        var inp = Input();
        var ok = AIFarmPlanRules.Check(inp,
            "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":12,\"why\":\"체력\"}],\"keep_seeds\":[\"CarrockSeed\"],\"expand\":{\"need_tiles\":50,\"prefer_grounds\":[\"Stone\",\"Sea\",\"Stone\"],\"why\":\"보스전 공간 확보\"},\"why\":\"ok\"}", 1);
        bool okExpand = ok.Result == FarmPlanVerdict.Kind.Accept && ok.Expand != null
            && ok.Expand.NeedTiles == 50 && ok.Expand.PreferGrounds.SequenceEqual(new[] { "Stone", "Sea" }) && ok.Expand.Why == "보스전 공간 확보";

        // Small first field (1~9 tiles) + expand.need_tiles >= MinTotal -> Accept
        var smallOk = AIFarmPlanRules.Check(inp,
            "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":4,\"why\":\"첫 밭\"}],\"keep_seeds\":[],\"expand\":{\"need_tiles\":24,\"prefer_grounds\":[\"Dirt\"],\"why\":\"좁은 첫 밭\"},\"why\":\"ok\"}", 1);
        bool smallAccept = smallOk.Result == FarmPlanVerdict.Kind.Accept && smallOk.Total == 4 && smallOk.Expand != null && smallOk.Expand.NeedTiles == 24;

        // Small field with expand.need_tiles < MinTotal -> rejected (AskAgain)
        var smallBad = AIFarmPlanRules.Check(inp,
            "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":4}],\"keep_seeds\":[],\"expand\":{\"need_tiles\":8,\"prefer_grounds\":[]},\"why\":\"t\"}", 1);
        // Zero crops with expand -> rejected (AskAgain)
        var zeroCrops = AIFarmPlanRules.Check(inp,
            "{\"crops\":[],\"keep_seeds\":[],\"expand\":{\"need_tiles\":30,\"prefer_grounds\":[]},\"why\":\"t\"}", 1);
        // Out-of-range need_tiles -> rejected (AskAgain)
        var outRange = AIFarmPlanRules.Check(inp,
            "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":12}],\"keep_seeds\":[],\"expand\":{\"need_tiles\":500,\"prefer_grounds\":[]},\"why\":\"t\"}", 1);
        var badType = AIFarmPlanRules.Check(inp,
            "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":12}],\"keep_seeds\":[],\"expand\":\"big\",\"why\":\"t\"}", 1);
        var badGround = AIFarmPlanRules.Check(inp,
            "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":12}],\"keep_seeds\":[],\"expand\":{\"need_tiles\":30,\"prefer_grounds\":[123]},\"why\":\"t\"}", 1);

        // PlanLines expand line
        var pf = new BasePlanFarm { Total = 4, Expand = smallOk.Expand };
        pf.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 4 });
        var lines = AIFarmPlanFacts.PlanLines(pf);
        bool planLineOk = lines.Count == 2 && lines[1].Contains("확장 요청: 총 24칸 필요") && lines[1].Contains("선호 바닥: [Dirt]") && lines[1].Contains("이유: 좁은 첫 밭");

        // ComputeZoneCoordHash ignores tileset/code changes, detects added coordinates
        var fit1 = FitOf();
        string h1 = AIFarmBeds.ComputeZoneCoordHash(fit1, out int c1);
        var fit2 = FitOf();
        var z0 = fit2.Zone[0]; z0.Ground = "Sea"; z0.Code = 'p'; fit2.Zone[0] = z0;
        string h2 = AIFarmBeds.ComputeZoneCoordHash(fit2, out int c2);
        var fit3 = FitOf();
        fit3.Zone.Add(new FarmZoneTile { X = 10, Y = 0, Code = '.', Ground = "Dirt" });
        string h3 = AIFarmBeds.ComputeZoneCoordHash(fit3, out int c3);
        fit3.ZoneKnown = false;
        string hUnk = AIFarmBeds.ComputeZoneCoordHash(fit3, out int cUnk);
        bool hashOk = h1.Length == 16 && c1 == 10 && h1 == h2 && c2 == 10 && h3 != h1 && c3 == 11 && hUnk == "" && cUnk == 0;

        // FarmSnapshotData JSON serialization + DeepReply + BridgeJson farm.deep
        var snap = new FarmSnapshotData { Trigger = "F9 deep", MemberCount = 4, FarmRoom = 16, UnloadedChests = 1, BedMapText = "[밭 구역] x=0..1", PrevPlan = pf };
        snap.Members.Add("claude");
        snap.DeepRequests.Add(new BasePlanFarmDeepReq { Member = "claude", At = 1798400000123L, Why = "보스전 대비" });
        snap.Cooked.Add(new FarmSnapshotCooked { Food = "CookedPudding", Primary = "HeartBerry", Secondary = "BombPepper", Rarity = 1, GoldenPair = false, Count = 4 });
        snap.Blocks["Dirt"] = (10, 2, 0);
        snap.PrevWarnings.Add("warn1");
        var snapParsed = ExpJson.Parse(snap.ToJson()) as Dictionary<string, object>;
        bool snapOk = snapParsed != null && ExpJson.GetI(snapParsed, "v") == 1 && ExpJson.GetS(snapParsed, "trigger") == "F9 deep"
            && ExpJson.GetI(snapParsed, "unloaded_chests") == 1 && ExpJson.GetS(snapParsed, "bed_map_text") == "[밭 구역] x=0..1";

        var hubReply = AIPlanProtocol.Read("{\"ok\":true,\"hub\":{\"on\":true,\"rev\":2,\"skip\":[{\"item\":\"DirtBlock\",\"resume_below\":200}],\"farm_request\":{\"at\":1798400000123,\"why\":\"치유 물약 보충\"}}}");
        bool protoOk = hubReply.Hub != null && hubReply.Hub.On && hubReply.Hub.Rev == 2
            && hubReply.Hub.Skip.Count == 1 && hubReply.Hub.Skip[0].Item == "DirtBlock" && hubReply.Hub.Skip[0].ResumeBelow == 200
            && hubReply.Hub.FarmReqAt == 1798400000123L && hubReply.Hub.FarmReqWhy == "치유 물약 보충";

        var hubW = new BasePlanFlowTests.W("llm");
        var hubRec = FarmRec();
        hubRec.Farm = new BasePlanFarm { Unix = 100, Total = 10 };
        hubRec.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 10 });
        hubRec.FarmDeep = new BasePlanFarmDeep { LastRunUnix = 1_798_399_900L };
        hubW.Set.Put(hubRec);
        var trQueued = hubW.B.FarmDeepAccept(hubRec, hubW.Look, AIBasePlanFlow.HubFarmMember, hubReply.Hub.FarmReqAt, hubReply.Hub.FarmReqWhy, hubW.Now, 1_798_400_000L, out bool hubChanged);
        bool hubQueued = hubChanged && trQueued == null && hubRec.FarmDeep.Applied[AIBasePlanFlow.HubFarmMember] == 1798400000123L
            && hubRec.FarmDeep.Pending.Count == 1 && hubRec.FarmDeep.Pending[0].Member == AIBasePlanFlow.HubFarmMember;
        var trOff = hubW.B.FarmDeepLook(hubRec, hubW.Look, hubW.Now + 600_000L, 1_798_400_600L, hubOn: false);
        bool hubOffCleared = trOff == null && hubRec.FarmDeep.Pending.Count == 0 && hubW.F.Jobs.Count == 0;

        // Hub-only F9 job already in JudgeFlow (Queued/Waiting/Ready and JudgeAct.Send) is cancelled on hub.off and restores cooldown
        long prevCd = hubRec.FarmDeep.LastRunUnix;
        var trStarted = hubW.B.FarmDeepAccept(hubRec, hubW.Look, AIBasePlanFlow.HubFarmMember, 1798401000123L, "재요청", hubW.Now + 700_000L, 1_798_401_000L, out _);
        bool hubJobStarted = (trStarted == JudgeTrig.Queued || trStarted == JudgeTrig.Later) && hubW.F.Jobs.Count == 1 && hubRec.FarmDeep.LastRunUnix == 1_798_401_000L;
        bool hubJobCancelled = hubW.B.ClearPendingHubFarmRequests(hubRec) && hubW.F.Jobs.Count == 0 && hubRec.FarmDeep.Pending.Count == 0 && hubRec.FarmDeep.LastRunUnix == prevCd;

        // Hub-only F9 job reaching JudgeAct.Send right as hub.off happens is aborted without leaving _inflight stuck
        hubW.Pass(800_000L);
        var trSend = hubW.B.FarmDeepAccept(hubRec, hubW.Look, AIBasePlanFlow.HubFarmMember, 1798402000123L, "송신직전", hubW.Now, 1_798_402_000L, out _);
        var readAct = hubW.Until(30_000);
        var jmHub = AIBasePlanFlow.MapOf(Input());
        ((FarmPlanJudgeMap)jmHub.Payload).DeepConsumed = new List<(string Member, long At)> { (AIBasePlanFlow.HubFarmMember, 1798402000123L) };
        hubW.F.MapRead(readAct.Job, jmHub, hubW.Now);
        var sendAct = hubW.Tick();
        bool hubSendAborted = (trSend == JudgeTrig.Queued || trSend == JudgeTrig.Later)
            && sendAct.Act == JudgeAct.Send
            && hubW.B.AbortHubFarmSendIfOff(hubRec, sendAct.Send, hubW.Now)
            && hubW.F.Jobs.Count == 0
            && hubRec.FarmDeep.Pending.Count == 0
            && hubRec.FarmDeep.LastRunUnix == prevCd;

        protoOk = protoOk && hubQueued && hubOffCleared && hubJobStarted && hubJobCancelled && hubSendAborted;

        var wf = new ReportWorldFacts();
        string jWithout = AIReportWorld.BridgeJson(wf, ExpJson.Esc);
        wf.Farm.Deep = new WorldFarmDeepFacts { Applied = 1798400000123L, CooldownLeftS = 420, ExpandStatus = "stuck", ExpandWhy = "dig_off", PlanWhy = "방어 요리", PlanAt = 1798399820L };
        string jWith = AIReportWorld.BridgeJson(wf, ExpJson.Esc);
        bool worldJsonOk = !jWithout.Contains("\"deep\"") && jWith.Contains("\"applied\":1798400000123") && jWith.Contains("\"expand_status\":\"stuck\"") && jWith.Contains("\"plan_at\":1798399820");

        Program.Check(okExpand && smallAccept
            && smallBad.Result == FarmPlanVerdict.Kind.AskAgain && zeroCrops.Result == FarmPlanVerdict.Kind.AskAgain
            && outRange.Result == FarmPlanVerdict.Kind.AskAgain && badType.Result == FarmPlanVerdict.Kind.AskAgain && badGround.Result == FarmPlanVerdict.Kind.AskAgain
            && planLineOk && hashOk && snapOk && protoOk && worldJsonOk,
            $"FARMPLAN expand/snapshot/protocol: okExpand={okExpand} smallAccept={smallAccept} planLine={planLineOk} hash={hashOk} snap={snapOk} proto={protoOk} worldJson={worldJsonOk}");
    }

    static void DeepDataRoundTrip()
    {
        var set = new AIBasePlanSet();
        var rec = FarmRec();
        rec.Farm = new BasePlanFarm
        {
            Unix = 1798399820, By = "claude", PromptRev = 5, Total = 12, Why = "방어 요리",
            ZoneCoordHash = "0123456789abcdef", ZoneTileCount = 24, LastF10Hash = "fedcba9876543210",
            Expand = new BasePlanFarmExpand { NeedTiles = 48, Why = "더 넓은 밭", Asked = true },
        };
        rec.Farm.Expand.PreferGrounds.AddRange(new[] { "Dirt", "Stone" });
        rec.Farm.LastWarnings.Add("CarrockSeed: 블록 부족");
        rec.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 12 });
        rec.FarmDeep = new BasePlanFarmDeep { LastRunUnix = 1798400100, LastAttemptMaxAt = 1798400100750L };
        rec.FarmDeep.Applied["claude"] = 1798400000123L;
        rec.FarmDeep.Applied["gpt"] = 1798400005000L;
        rec.FarmDeep.Pending.Add(new BasePlanFarmDeepReq { Member = "gpt", At = 1798400005000L, Why = "물약 보충" });
        rec.FarmExpandBlock = new BasePlanFarmExpandBlock { Blocked = true, Why = AIBasePlanFlow.DigOffWhyKo, DigOff = true, Pick = 120 };
        set.Put(rec);

        string json = set.Write();
        var warnings = new List<string>();
        var res = AIBasePlanSet.TryRead(json, out var back, warnings);
        var br = back?.Find("base");
        bool rtOk = res == AIBasePlanSet.ReadResult.Ok && warnings.Count == 0 && br?.Farm != null
            && br.Farm.Expand != null && br.Farm.Expand.NeedTiles == 48 && br.Farm.Expand.Asked && br.Farm.Expand.Why == "더 넓은 밭"
            && br.Farm.Expand.PreferGrounds.SequenceEqual(new[] { "Dirt", "Stone" })
            && br.Farm.ZoneCoordHash == "0123456789abcdef" && br.Farm.ZoneTileCount == 24 && br.Farm.LastF10Hash == "fedcba9876543210"
            && br.Farm.LastWarnings.SequenceEqual(new[] { "CarrockSeed: 블록 부족" })
            && br.FarmDeep != null && br.FarmDeep.LastRunUnix == 1798400100 && br.FarmDeep.LastAttemptMaxAt == 1798400100750L
            && br.FarmDeep.Applied["claude"] == 1798400000123L && br.FarmDeep.Applied["gpt"] == 1798400005000L
            && br.FarmDeep.Pending.Count == 1 && br.FarmDeep.Pending[0].Member == "gpt" && br.FarmDeep.Pending[0].Why == "물약 보충"
            && br.FarmExpandBlock != null && br.FarmExpandBlock.Blocked && br.FarmExpandBlock.DigOff && br.FarmExpandBlock.Pick == 120 && br.FarmExpandBlock.Why == AIBasePlanFlow.DigOffWhyKo;

        // Legacy v1 JSON without any new fields reads cleanly with 0 warnings
        string legacyJson = "{\"v\":1,\"bases\":[{\"base\":{\"id\":\"base\",\"x\":0,\"y\":0},\"gen\":1,\"source\":\"llm\",\"by\":\"claude\",\"unix\":100,\"prompt_rev\":4,\"input\":{\"file\":\"\",\"map_hash\":\"\"},\"area_rev\":0,\"area_source\":\"llm\",\"zones\":[],\"slots\":[],\"farm_plan\":{\"unix\":100,\"by\":\"claude\",\"prompt_rev\":5,\"input_hash\":\"\",\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":10,\"why\":\"\",\"ground\":[]}],\"total\":10,\"keep_seeds\":[],\"why\":\"old\",\"patches\":[]},\"signals\":[],\"digs\":[],\"grounds\":[],\"walls_seen\":null,\"warnings\":[]}]}";
        var legWarn = new List<string>();
        var legRes = AIBasePlanSet.TryRead(legacyJson, out var legSet, legWarn);
        var lr = legSet?.Find("base");
        string legOut = legSet?.Write() ?? "";
        bool legOk = legRes == AIBasePlanSet.ReadResult.Ok && legWarn.Count == 0 && lr?.Farm != null
            && lr.Farm.Expand == null && lr.Farm.ZoneCoordHash == "" && lr.Farm.ZoneTileCount == 0 && lr.Farm.LastF10Hash == "" && lr.Farm.LastWarnings.Count == 0
            && lr.FarmDeep == null && lr.FarmExpandBlock == null
            && !legOut.Contains("farm_deep") && !legOut.Contains("farm_expand_blocked") && !legOut.Contains("zone_coord_hash");

        Program.Check(rtOk && legOk, $"FARMPLAN data round-trip: rtOk={rtOk} legOk={legOk} warnings={warnings.Count}");
    }

    static void ApplyDesignCarryover()
    {
        var prev = FarmRec();
        prev.FarmDeep = new BasePlanFarmDeep { LastRunUnix = 500 };
        prev.FarmDeep.Applied["claude"] = 1798400000123L;
        prev.FarmDeep.Pending.Add(new BasePlanFarmDeepReq { Member = "claude", At = 1798400000123L, Why = "재편" });
        prev.FarmExpandBlock = new BasePlanFarmExpandBlock { Blocked = true, Why = "벽 없음", Pick = 80 };

        var jobSame = new JudgeJob { Id = 1, Kind = AIBasePlanFlow.BasePlan, BaseId = "base", X = 0, Y = 0 };
        var v = new BasePlanVerdict { Result = BasePlanVerdict.Kind.Accept };
        v.Zones.Add(prev.Zones[0]);

        // Turn 1 partial -> carries over FarmDeep and FarmExpandBlock
        var part = AIBasePlanFlow.ApplyDesign(prev, jobSame, v, null, 200, "", partial: true);
        // Turn 2 keepPlaced (and Close) -> carries over FarmDeep and FarmExpandBlock
        var turn2 = AIBasePlanFlow.ApplyDesign(part, jobSame, v, null, 210, "", keepPlaced: true);
        var closed = AIBasePlanFlow.ApplyDesign(part, jobSame, v, null, 220, "");
        // Moved base point -> does NOT carry over FarmDeep or FarmExpandBlock
        var jobMoved = new JudgeJob { Id = 2, Kind = AIBasePlanFlow.BasePlan, BaseId = "base", X = 100, Y = 100 };
        var moved = AIBasePlanFlow.ApplyDesign(prev, jobMoved, v, null, 230, "");

        bool ok = part.FarmDeep == prev.FarmDeep && part.FarmExpandBlock == prev.FarmExpandBlock
            && turn2.FarmDeep == prev.FarmDeep && turn2.FarmExpandBlock == prev.FarmExpandBlock
            && closed.FarmDeep == prev.FarmDeep && closed.FarmExpandBlock == prev.FarmExpandBlock
            && moved.FarmDeep == null && moved.FarmExpandBlock == null;
        Program.Check(ok, $"FARMPLAN ApplyDesign carryover: partial={part.FarmDeep != null} turn2={turn2.FarmDeep != null} closed={closed.FarmDeep != null} movedNull={moved.FarmDeep == null && moved.FarmExpandBlock == null}");
    }

    static void UrgentExpandAndBlockLoop()
    {
        var w = new BasePlanFlowTests.W("llm");
        var rec = FarmRec();
        rec.Farm = new BasePlanFarm { Unix = 100, Total = 6, Expand = new BasePlanFarmExpand { NeedTiles = 36, Why = "공간 부족" } };
        rec.Farm.Expand.PreferGrounds.Add("Dirt");
        rec.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 6 });
        w.Set.Put(rec);

        // Urgent expand bypasses N<2, !Worker, and 20-min auto gap -> immediately starts P3 farm (HostAgain) and consumes Asked=true
        var sig = new[] { new SignalNow { Key = SignalNow.FarmKey, Stands = true, Short = 30, Worker = false, Urgent = true } };
        var c1 = w.B.Signals(rec, w.Look, sig, w.Now, w.Unix);
        bool firstUrgent = c1.SequenceEqual(new[] { SignalNow.FarmKey }) && rec.Farm.Expand.Asked
            && w.F.Jobs.Any(j => j.Kind == AIBasePlanFlow.BasePlan && j.Why == JudgeWhy.HostAgain);

        // After dig stops with no_worker, calling Signals again with Urgent=true must NOT re-trigger because Asked==true
        w.F.Bump(AIBasePlanFlow.BasePlan.Name, "base", "test");
        var dig = new BasePlanDig { Id = "d1", For = "farm1", State = BasePlanDig.Stopped, StopWhy = BasePlanDig.NoWorker };
        rec.Digs.Add(dig);
        rec.Signal(SignalNow.FarmKey).Wait = "d1";
        rec.Signal(SignalNow.FarmKey).Judged = true;
        w.Pass(120_000);
        var c2 = w.B.Signals(rec, w.Look, sig, w.Now, w.Unix + 120);
        bool noRepeatAfterNoWorker = c2.Count == 0 && w.F.Jobs.Count == 0;

        // Judged with DigTiles==0 -> sets FarmExpandBlock.Blocked = true
        w.B.Gear(rec, w.Look, 60);
        var noDigVerdict = new BasePlanVerdict { Result = BasePlanVerdict.Kind.Accept, SignalSolved = false, SignalWhy = "벽 없음", DigOff = false };
        w.B.Judged(rec, SignalNow.FarmKey, noDigVerdict, "");
        bool blockedSet = rec.Signal(SignalNow.FarmKey).Stuck && rec.FarmExpandBlock != null && rec.FarmExpandBlock.Blocked && rec.FarmExpandBlock.Pick == 60;

        // Accepting a new farm_plan calls Unstick(ByFarmPlan) -> signal.Stuck becomes false, BUT FarmExpandBlock.Blocked stays true!
        w.B.Farm(w.Look, JudgeWhy.HostAgain, w.Now, "F5");
        var dFarm = BasePlanFlowTests.Judge(w, "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":12,\"why\":\"체력\"}],\"keep_seeds\":[],\"expand\":{\"need_tiles\":40,\"prefer_grounds\":[\"Dirt\"],\"why\":\"재시도\"},\"why\":\"t\"}");
        w.B.Done(w.Set, dFarm, w.Look, w.Unix + 200);
        bool blockSurvivesFarmPlan = !rec.Signal(SignalNow.FarmKey).Stuck && rec.FarmExpandBlock != null && rec.FarmExpandBlock.Blocked && !rec.Farm.Expand.Asked;

        // With FarmExpandBlock.Blocked == true, Urgent expand signal is ignored (breaks stuck -> expand -> stuck loop!)
        w.Pass(120_000);
        var cBlocked = w.B.Signals(rec, w.Look, sig, w.Now, w.Unix + 320);
        bool urgentBlocked = cBlocked.Count == 0 && !rec.Farm.Expand.Asked && w.F.Jobs.Count == 0;

        // Release checks: ByFarmPlan refuses, ByGear with same pick refuses, ByGear with higher pick releases
        bool refFarm = !AIBasePlanFlow.ReleaseFarmExpandBlock(rec, AIBasePlanFlow.ByFarmPlan);
        w.B.Gear(rec, w.Look, 60);
        bool refSamePick = rec.FarmExpandBlock != null && rec.FarmExpandBlock.Blocked;
        w.B.Gear(rec, w.Look, 90);
        bool relBetterPick = rec.FarmExpandBlock == null;

        // DigOff block only releases on ByDigOn or ByHostAgain (not ByGear / ByArea / ByGround)
        rec.FarmExpandBlock = new BasePlanFarmExpandBlock { Blocked = true, Why = BasePlanSignal.DigOff, DigOff = true, Pick = 60 };
        bool digOffStay = !AIBasePlanFlow.ReleaseFarmExpandBlock(rec, AIBasePlanFlow.ByGear, 120)
            && !AIBasePlanFlow.ReleaseFarmExpandBlock(rec, AIBasePlanFlow.ByArea)
            && !AIBasePlanFlow.ReleaseFarmExpandBlock(rec, AIBasePlanFlow.ByGround)
            && rec.FarmExpandBlock != null && rec.FarmExpandBlock.Blocked;
        bool digOffRel = AIBasePlanFlow.ReleaseFarmExpandBlock(rec, AIBasePlanFlow.ByDigOn) && rec.FarmExpandBlock == null;

        // ByHostAgain, ByArea, ByGround release normal block
        rec.FarmExpandBlock = new BasePlanFarmExpandBlock { Blocked = true, Why = "wall" };
        bool relHost = AIBasePlanFlow.ReleaseFarmExpandBlock(rec, AIBasePlanFlow.ByHostAgain) && rec.FarmExpandBlock == null;
        rec.FarmExpandBlock = new BasePlanFarmExpandBlock { Blocked = true, Why = "wall" };
        bool relArea = AIBasePlanFlow.ReleaseFarmExpandBlock(rec, AIBasePlanFlow.ByArea) && rec.FarmExpandBlock == null;
        rec.FarmExpandBlock = new BasePlanFarmExpandBlock { Blocked = true, Why = "wall" };
        bool relGround = AIBasePlanFlow.ReleaseFarmExpandBlock(rec, AIBasePlanFlow.ByGround) && rec.FarmExpandBlock == null;

        Program.Check(firstUrgent && noRepeatAfterNoWorker && blockedSet && blockSurvivesFarmPlan && urgentBlocked
            && refFarm && refSamePick && relBetterPick && digOffStay && digOffRel && relHost && relArea && relGround,
            $"FARMPLAN urgent expand & block loop: first={firstUrgent} noRep={noRepeatAfterNoWorker} blocked={blockedSet} survive={blockSurvivesFarmPlan} urgBlk={urgentBlocked} gear={relBetterPick} digOff={digOffStay && digOffRel}");
    }

    static void FarmDeepAcceptAndConsumed()
    {
        var w = new BasePlanFlowTests.W("llm");
        var rec = FarmRec();
        rec.Farm = new BasePlanFarm { Unix = 100, Total = 10 };
        rec.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 10 });
        w.Set.Put(rec);

        long u0 = 1_798_400_000L;
        long atClaude = u0 * 1000L;
        var tr1 = w.B.FarmDeepAccept(rec, w.Look, "claude", atClaude, "보스전 방어 요리", w.Now, u0, out bool ch1);
        bool firstRun = ch1 && (tr1 == JudgeTrig.Queued || tr1 == JudgeTrig.Later)
            && rec.FarmDeep != null && rec.FarmDeep.LastRunUnix == u0
            && rec.FarmDeep.Applied["claude"] == atClaude && rec.FarmDeep.Pending.Count == 1;

        // Duplicate watermark ignored
        var trDup = w.B.FarmDeepAccept(rec, w.Look, "claude", atClaude, "중복", w.Now + 1000, u0 + 1, out bool chDup);
        bool dupIgnored = !chDup && trDup == null && rec.FarmDeep.Pending.Count == 1;

        // Run the in-flight judge; meanwhile gpt sends a new request mid-flight!
        var read = w.Until(30_000);
        var jm = AIBasePlanFlow.MapOf(Input());
        var fm = (FarmPlanJudgeMap)jm.Payload;
        fm.DeepConsumed = new List<(string Member, long At)> { ("claude", atClaude) };
        w.F.MapRead(read.Job, jm, w.Now);
        var send = w.Tick();

        long atGpt = (u0 + 60) * 1000L;
        var trGpt = w.B.FarmDeepAccept(rec, w.Look, "gpt", atGpt, "치유 물약 보충", w.Now + 60_000, u0 + 60, out bool chGpt);
        bool midQueued = chGpt && trGpt == null && rec.FarmDeep.Pending.Count == 2;

        // Complete in-flight judge -> ONLY claude's consumed entry is removed; gpt stays in Pending!
        w.Pass(5000);
        w.F.Replied(send.Send, BasePlanFlowTests.Ok(send.Send, "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":12}],\"keep_seeds\":[],\"why\":\"done\"}"), w.Now);
        var done = w.Tick();
        w.B.Done(w.Set, done, w.Look, u0 + 65);
        bool partialConsume = rec.FarmDeep.Pending.Count == 1 && rec.FarmDeep.Pending[0].Member == "gpt" && rec.FarmDeep.Pending[0].At == atGpt;

        // Within 10-min cooldown: FarmDeepLook does not fire; after 10-min cooldown: fires and updates LastRunUnix
        w.Pass(5 * 60_000);
        var waitCd = w.B.FarmDeepLook(rec, w.Look, w.Now, u0 + 365);
        w.Pass(6 * 60_000);
        long u2 = u0 + 725;
        var afterCd = w.B.FarmDeepLook(rec, w.Look, w.Now, u2);
        bool cooldownOk = waitCd == null && (afterCd == JudgeTrig.Queued || afterCd == JudgeTrig.Later) && rec.FarmDeep.LastRunUnix == u2;

        // Non-F9 trigger (e.g. F5 host) does NOT overwrite LastRunUnix
        w.F.Bump(AIBasePlanFlow.FarmPlan.Name, "base", "test");
        w.Pass(120_000);
        w.B.Farm(w.Look, JudgeWhy.HostAgain, w.Now, "F5 host", host: true);
        bool f5NoTouch = rec.FarmDeep.LastRunUnix == u2;

        // Failed F9 (StandIn) holds same pending entry during 60-min rest, but allows a newer request after LastRunUnix
        var dFail = BasePlanFlowTests.Judge(w, "not json", "not json");
        w.B.Done(w.Set, dFail, w.Look, u2 + 125);
        w.Pass(11 * 60_000);
        var stillHeld = w.B.FarmDeepLook(rec, w.Look, w.Now, u2 + 785);
        long atGemini = (u2 + 800) * 1000L;
        var newWakes = w.B.FarmDeepAccept(rec, w.Look, "gemini", atGemini, "새 요청", w.Now + 15_000, u2 + 800, out bool chGem);
        bool failRestOk = stillHeld == null && chGem && (newWakes == JudgeTrig.Queued || newWakes == JudgeTrig.Later) && rec.FarmDeep.LastRunUnix == u2 + 800;

        Program.Check(firstRun && dupIgnored && midQueued && partialConsume && cooldownOk && f5NoTouch && failRestOk,
            $"FARMPLAN F9 deep: first={firstRun} dup={dupIgnored} mid={midQueued} consume={partialConsume} cd={cooldownOk} f5={f5NoTouch} failRest={failRestOk}");
    }

    static void FarmExpandDoneF10()
    {
        var w = new BasePlanFlowTests.W("llm");
        var rec = FarmRec();
        rec.Farm = new BasePlanFarm { Unix = 100, Total = 10 };
        rec.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 10 });
        w.Set.Put(rec);

        // 1) Legacy empty ZoneCoordHash -> silent init, no F10 fired
        var fit1 = FitOf();
        string h1 = AIFarmBeds.ComputeZoneCoordHash(fit1, out int c1);
        var initTr = w.B.FarmExpandDone(rec, w.Look, h1, c1, hasOpenFarmDig: false, w.Now);
        bool legacyInit = initTr == null && rec.Farm.ZoneCoordHash == h1 && rec.Farm.ZoneTileCount == c1 && w.F.Jobs.Count == 0;

        // 2) Soil/tileset replacement (same hash & count) -> no F10
        var sameTr = w.B.FarmExpandDone(rec, w.Look, h1, c1, hasOpenFarmDig: false, w.Now + 10_000);
        // 3) Shrunk count with new hash -> no F10
        var shrinkTr = w.B.FarmExpandDone(rec, w.Look, "aaaaaaaaaaaaaaaa", c1 - 1, hasOpenFarmDig: false, w.Now + 20_000);
        // 4) Open farm dig -> blocked
        var fit2 = FitOf();
        fit2.Zone.Add(new FarmZoneTile { X = 10, Y = 0, Code = '.', Ground = "Dirt" });
        string h2 = AIFarmBeds.ComputeZoneCoordHash(fit2, out int c2);
        var digTr = w.B.FarmExpandDone(rec, w.Look, h2, c2, hasOpenFarmDig: true, w.Now + 30_000);

        // 5) Pending BasePlan or partial turn 1 -> blocked
        w.B.Host(rec, w.Look, w.Now + 40_000);
        var bpPendTr = w.B.FarmExpandDone(rec, w.Look, h2, c2, hasOpenFarmDig: false, w.Now + 45_000);
        w.F.Bump(AIBasePlanFlow.BasePlan.Name, "base", "test");

        var wPart = new BasePlanFlowTests.W("llm");
        var recPart = FarmRec();
        recPart.Farm = new BasePlanFarm { Unix = 100, Total = 10, ZoneCoordHash = h1, ZoneTileCount = c1 };
        recPart.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 10 });
        wPart.Set.Put(recPart);
        int bpGen = wPart.F.Gen(AIBasePlanFlow.BasePlan.Name, "base");
        var pJob = new JudgeJob { Id = 99, Kind = AIBasePlanFlow.BasePlan, BaseId = "base", X = 0, Y = 0, Gen = bpGen };
        var pVerdict = new BasePlanVerdict { Result = BasePlanVerdict.Kind.Accept };
        pVerdict.Zones.Add(recPart.Zones[0]);
        var pRec = wPart.B.Done(wPart.Set, new JudgeDo { Act = JudgeAct.Accept, Partial = true, Job = pJob, Gen = bpGen, Verdict = pVerdict }, wPart.Look, wPart.Unix);
        var partTr = wPart.B.FarmExpandDone(pRec, wPart.Look, h2, c2, hasOpenFarmDig: false, wPart.Now);
        bool partialBlocked = wPart.B.IsPartial("base") && partTr == null && wPart.F.Jobs.Count == 0;

        // 6) Limited (hourly cap) -> LastF10Hash NOT recorded (preserves retry)
        var wCap = new BasePlanFlowTests.W("llm");
        var recCap = FarmRec();
        recCap.Farm = new BasePlanFarm { Unix = 100, Total = 10, ZoneCoordHash = h1, ZoneTileCount = c1 };
        recCap.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 10 });
        wCap.Set.Put(recCap);
        for (int i = 0; i < AIBasePlanFlow.HourJudges; i++)
        {
            wCap.B.Farm(wCap.Look, JudgeWhy.HostAgain, wCap.Now, "fill");
            wCap.F.Bump(AIBasePlanFlow.FarmPlan.Name, "base", "clear");
        }
        var limTr = wCap.B.FarmExpandDone(recCap, wCap.Look, h2, c2, hasOpenFarmDig: false, wCap.Now);
        bool limitedPreserves = limTr == JudgeTrig.Limited && recCap.Farm.LastF10Hash == "";

        // 7) Expanded zone with no blockers -> fires F10 once and records LastF10Hash; second call does not re-fire
        var goTr = w.B.FarmExpandDone(rec, w.Look, h2, c2, hasOpenFarmDig: false, w.Now + 50_000);
        bool firedOnce = (goTr == JudgeTrig.Queued || goTr == JudgeTrig.Later) && rec.Farm.LastF10Hash == h2;
        w.F.Bump(AIBasePlanFlow.FarmPlan.Name, "base", "done");
        var dupTr = w.B.FarmExpandDone(rec, w.Look, h2, c2, hasOpenFarmDig: false, w.Now + 120_000);
        bool noDup = dupTr == null && w.F.Jobs.Count == 0;

        Program.Check(legacyInit && sameTr == null && shrinkTr == null && digTr == null && bpPendTr == null && partialBlocked && limitedPreserves && firedOnce && noDup,
            $"FARMPLAN F10 expand_done: init={legacyInit} same={sameTr == null} shrink={shrinkTr == null} dig={digTr == null} bpPend={bpPendTr == null} part={partialBlocked} lim={limitedPreserves} fired={firedOnce} noDup={noDup}");
    }

    static void ReviewGate2Fixes()
    {
        // 1) Two successful expansions cleared via Stands=false -> third expansion still fires normally without accumulating Tries/Stuck
        var w1 = new BasePlanFlowTests.W("llm");
        var r1 = FarmRec();
        r1.Farm = new BasePlanFarm { Unix = 100, Total = 10, Expand = new BasePlanFarmExpand { NeedTiles = 20, Why = "1차 확장" } };
        w1.Set.Put(r1);
        var urgSig = new[] { new SignalNow { Key = SignalNow.FarmKey, Stands = true, Short = 10, Worker = true, Urgent = true } };
        var clearSig = new[] { new SignalNow { Key = SignalNow.FarmKey, Stands = false, Worker = true } };

        var call1 = w1.B.Signals(r1, w1.Look, urgSig, w1.Now, w1.Unix);
        w1.F.Bump(AIBasePlanFlow.BasePlan.Name, "base", "done1");
        r1.Digs.Add(new BasePlanDig { Id = "d1", For = "farm1", State = BasePlanDig.Done });
        w1.B.Judged(r1, SignalNow.FarmKey, new BasePlanVerdict { Result = BasePlanVerdict.Kind.Accept, SignalSolved = true }, "d1");
        w1.Pass(120_000);
        w1.B.Signals(r1, w1.Look, clearSig, w1.Now, w1.Unix + 120);
        bool cleared1 = r1.Signal(SignalNow.FarmKey) == null;

        r1.Farm.Expand = new BasePlanFarmExpand { NeedTiles = 36, Why = "2차 확장" };
        var call2 = w1.B.Signals(r1, w1.Look, urgSig, w1.Now, w1.Unix + 180);
        w1.F.Bump(AIBasePlanFlow.BasePlan.Name, "base", "done2");
        r1.Digs.Add(new BasePlanDig { Id = "d2", For = "farm1", State = BasePlanDig.Done });
        w1.B.Judged(r1, SignalNow.FarmKey, new BasePlanVerdict { Result = BasePlanVerdict.Kind.Accept, SignalSolved = true }, "d2");
        w1.Pass(120_000);
        w1.B.Signals(r1, w1.Look, clearSig, w1.Now, w1.Unix + 300);
        bool cleared2 = r1.Signal(SignalNow.FarmKey) == null;

        r1.Farm.Expand = new BasePlanFarmExpand { NeedTiles = 52, Why = "3차 확장" };
        var call3 = w1.B.Signals(r1, w1.Look, urgSig, w1.Now, w1.Unix + 360);
        var s3 = r1.Signal(SignalNow.FarmKey);
        bool thirdOk = call1.SequenceEqual(new[] { SignalNow.FarmKey }) && cleared1
            && call2.SequenceEqual(new[] { SignalNow.FarmKey }) && cleared2
            && call3.SequenceEqual(new[] { SignalNow.FarmKey }) && s3 != null && s3.Tries == 0 && !s3.Stuck && r1.FarmExpandBlock == null;

        // 2) FarmExpandBlock.Blocked blocks ordinary waiting-worker S-farm too (even after Unstick(ByFarmPlan) clears signal.Stuck)
        var w2 = new BasePlanFlowTests.W("llm");
        var r2 = FarmRec();
        r2.Farm = new BasePlanFarm { Unix = 100, Total = 24 };
        r2.FarmExpandBlock = new BasePlanFarmExpandBlock { Blocked = true, Why = "벽 없음", Pick = 60 };
        w2.Set.Put(r2);
        var normalFarmSig = new[] { SignalNow.Farm(24, 10, true) };
        var n1 = w2.B.Signals(r2, w2.Look, normalFarmSig, w2.Now, w2.Unix);
        w2.Pass(60_000);
        var n2 = w2.B.Signals(r2, w2.Look, normalFarmSig, w2.Now, w2.Unix + 60);
        bool normalBlocked = n1.Count == 0 && n2.Count == 0 && w2.F.Jobs.Count == 0 && r2.Signal(SignalNow.FarmKey) == null;

        // 3) Small first field (1..9 tiles) + ExpandBlocked accepts Total=4 without expand and adjusts retry ranges to 1..FarmRoom
        var smallBlockedIn = new FarmPlanInput { Members = 2, FarmRoom = 6, ExpandBlocked = true };
        smallBlockedIn.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 8 });
        smallBlockedIn.Seeds.Add(new FarmSeedFact { Seed = "RootPlantSeed", Crop = "RootPlant", Bag = 4, RootSpreads = true });
        var sbAccept = AIFarmPlanRules.Check(smallBlockedIn, "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":4,\"why\":\"현 구역\"}],\"keep_seeds\":[],\"why\":\"ok\"}", 1);
        var sbOverRoom = AIFarmPlanRules.Check(smallBlockedIn, "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":8}],\"keep_seeds\":[],\"why\":\"t\"}", 1);
        var sbBadJson = AIFarmPlanRules.Check(smallBlockedIn, "not json", 1);
        var sbRoot = AIFarmPlanRules.Check(smallBlockedIn, "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":2},{\"seed\":\"RootPlantSeed\",\"tiles\":2}],\"keep_seeds\":[],\"why\":\"t\"}", 1);
        var smallUnblockedIn = new FarmPlanInput { Members = 2, FarmRoom = 6, ExpandBlocked = false };
        smallUnblockedIn.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 8 });
        var suReject = AIFarmPlanRules.Check(smallUnblockedIn, "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":4}],\"keep_seeds\":[],\"why\":\"t\"}", 1);
        bool smallBlockedOk = sbAccept.Result == FarmPlanVerdict.Kind.Accept && sbAccept.Total == 4 && sbAccept.Expand == null
            && sbOverRoom.Result == FarmPlanVerdict.Kind.AskAgain && sbOverRoom.RetryNote.Contains("합계 1~6칸")
            && sbBadJson.Result == FarmPlanVerdict.Kind.AskAgain && sbBadJson.RetryNote.Contains("합계 1~6칸")
            && sbRoot.Result == FarmPlanVerdict.Kind.AskAgain && sbRoot.RootConfirmAsked && sbRoot.RetryNote.Contains("합계 1~6칸")
            && suReject.Result == FarmPlanVerdict.Kind.AskAgain && suReject.Error.Contains("합계 4칸 < 10");

        // 4) F9 failure with same-second ms request (at = unix*1000 + 750) does NOT re-trigger as a "new" request after 10 min
        var w4 = new BasePlanFlowTests.W("llm");
        var r4 = FarmRec();
        r4.Farm = new BasePlanFarm { Unix = 100, Total = 10 };
        r4.Farm.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 10 });
        w4.Set.Put(r4);
        long u0 = 1_798_400_000L;
        long atSameSec = u0 * 1000L + 750L;
        var f9Start = w4.B.FarmDeepAccept(r4, w4.Look, "claude", atSameSec, "방어 요리", w4.Now, u0, out bool f9Ch);
        long maxAtAfterF9 = r4.FarmDeep.LastAttemptMaxAt;
        var f9Fail = BasePlanFlowTests.Judge(w4, "not json", "not json");
        w4.B.Done(w4.Set, f9Fail, w4.Look, u0 + 30);
        w4.Pass(11 * 60_000);
        var noRefire = w4.B.FarmDeepLook(r4, w4.Look, w4.Now, u0 + 660);
        long atNew = atSameSec + 100L;
        var realNew = w4.B.FarmDeepAccept(r4, w4.Look, "gpt", atNew, "새 요청", w4.Now + 1000, u0 + 661, out bool newCh);
        bool sameSecOk = f9Ch && (f9Start == JudgeTrig.Queued || f9Start == JudgeTrig.Later)
            && maxAtAfterF9 == atSameSec && noRefire == null
            && newCh && (realNew == JudgeTrig.Queued || realNew == JudgeTrig.Later) && r4.FarmDeep.LastAttemptMaxAt >= atNew;

        // 5) ApplyFarm preserves v.Warnings -> LastWarnings and inherits LastF10Hash; PrevBeds carries done + zone filter; dig_off localized
        var warnIn = Input();
        string spacedRects = string.Join(",", Enumerable.Range(0, 17).Select(x => $"[{2*x},0,{2*x},0]"));
        var warnVerdict = AIFarmPlanRules.Check(warnIn,
            "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":10}],\"beds\":[{\"seed\":\"HeartBerrySeed\",\"ground\":\"Dirt\",\"rects\":[" + spacedRects + "]}],\"keep_seeds\":[],\"why\":\"ok\"}", 1);
        var r5 = FarmRec();
        r5.Farm = new BasePlanFarm { Unix = 100, Total = 10, LastF10Hash = "1234567890abcdef" };
        var applyWarn = AIBasePlanFlow.ApplyFarm(r5, warnVerdict, "h", 200, FitOf());
        bool warnAndF10Ok = warnVerdict.Warnings.Count > 0
            && applyWarn.Exists(x => x.Contains("앞 16개만 씀"))
            && r5.Farm.LastWarnings.Exists(x => x.Contains("앞 16개만 씀"))
            && r5.Farm.LastF10Hash == "1234567890abcdef";

        // PrevBeds done & zone filter in FarmSnapshotData.ToJson()
        var snap = new FarmSnapshotData { PrevPlan = r5.Farm, HasPrevBeds = true };
        var inZoneBed = new FarmBed { Seed = "HeartBerrySeed", Ground = "Dirt" };
        inZoneBed.Rects.Add((0, 0, 3, 0));
        var outZoneBed = new FarmBed { Seed = "CarrockSeed", Ground = "Stone" };
        outZoneBed.Rects.Add((99, 99, 100, 100));
        r5.Farm.Beds.Add(outZoneBed);
        snap.PrevBeds.Add((inZoneBed, 3));
        var snapJson = snap.ToJson();
        bool prevBedsOk = snapJson.Contains("\"done\":3") && snapJson.Contains("\"HeartBerrySeed\"") && !snapJson.Contains("\"CarrockSeed\"");

        // DigOff why Korean in Judged and ExpandStatusOf (including legacy "dig_off")
        var wDig = new BasePlanFlowTests.W("llm");
        var rDig = FarmRec();
        wDig.B.Judged(rDig, SignalNow.FarmKey, new BasePlanVerdict { Result = BasePlanVerdict.Kind.Accept, SignalSolved = false, DigOff = true }, "");
        bool initDigWhyOk = rDig.FarmExpandBlock != null && rDig.FarmExpandBlock.Why == AIBasePlanFlow.DigOffWhyKo;
        AIBasePlanFlow.ExpandStatusOf(rDig, wDig.B, "base", out string st1, out string why1);
        rDig.FarmExpandBlock.Why = BasePlanSignal.DigOff;
        AIBasePlanFlow.ExpandStatusOf(rDig, wDig.B, "base", out string st2, out string why2);
        bool digOffKoOk = initDigWhyOk
            && st1 == "stuck" && why1 == AIBasePlanFlow.DigOffWhyKo
            && st2 == "stuck" && why2 == AIBasePlanFlow.DigOffWhyKo;

        // AIBasePlanWrites.OnSaved fires only on disk save success (never on failure)
        var savedEvents = new List<string>();
        var memDisk = new Dictionary<string, string>();
        bool failNext = false;
        var memIo = new AIBaseAreaFiles
        {
            Exists = memDisk.ContainsKey,
            Read = p => memDisk[p],
            Write = (p, t) => { if (failNext) throw new IOException("disk full"); memDisk[p] = t; },
            Move = (tmp, p) => { memDisk[p] = memDisk[tmp]; memDisk.Remove(tmp); },
            Replace = (tmp, p) => { memDisk[p] = memDisk[tmp]; memDisk.Remove(tmp); },
            Log = _ => { },
        };
        var writes = new AIBasePlanWrites(() => memIo, _ => { }, (_, __) => { });
        writes.OnSaved = (p, t) => savedEvents.Add(p + ":" + t);
        failNext = true;
        writes.Save(null, null, "w/base-plan.json", "{\"ok\":false}");
        System.Threading.SpinWait.SpinUntil(() => { writes.Pump(); return writes.Settled; }, 5000);
        writes.Pump();
        int afterFail = savedEvents.Count;
        failNext = false;
        writes.Save(null, null, "w/base-plan.json", "{\"ok\":true}");
        System.Threading.SpinWait.SpinUntil(() => { writes.Pump(); return writes.Settled; }, 5000);
        writes.Pump();
        bool onSavedOk = afterFail == 0 && savedEvents.Count == 1 && savedEvents[0] == "w/base-plan.json:{\"ok\":true}";

        Program.Check(thirdOk && normalBlocked && smallBlockedOk && sameSecOk && warnAndF10Ok && prevBedsOk && digOffKoOk && onSavedOk,
            $"FARMPLAN Gate 2 fixes: thirdExpand={thirdOk} normalBlk={normalBlocked} smallBlk={smallBlockedOk} sameSec={sameSecOk}(f9={f9Start},max={r4.FarmDeep?.LastAttemptMaxAt},noRe={noRefire},new={realNew}) warnF10={warnAndF10Ok} prevBeds={prevBedsOk} digOffKo={digOffKoOk} onSaved={onSavedOk}");
    }
}
