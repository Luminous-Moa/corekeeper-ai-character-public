// 선택지 정비 재실기 (2026-11-09, fix-merge 54e4e4c5) 결함 N1, N2, N4, N8, N9, N10, N11: the Core rules and the wiring of
// the option sites (source reads, as the other wiring checks do).
using System;
using System.IO;
using System.Reflection;

public static class ReliveFixTests
{
    static string Dir => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
    static string Src(string file) => Repo.Read(Path.Combine(Dir, file));

    public static void Run()
    {
        N1();
        N2();
        N4();
        N8();
        N9();
        N10();
        N11();
    }

    // N11: whether an enemy noticed this AI was not said: the attack options had no "나를 노림", and the COMBAT start line still
    // said "enemy within 8 tiles" (live t=334.9 COMBAT #2: the enemy's TargetsMe was the only reason left, not in the log).
    static void N11()
    {
        var known = new EnemyReach { kind = ReachKind.Open, comes = true, walks = true, known = true, flyReach = true };
        var near = new EnemyReach { kind = ReachKind.Open, comes = true, touch = true, flyReach = true };
        Program.Check(AIBaseGuard.CombatThreatWhy(known, 5.5f, false, true) == "나를 노림, 아는 길로 올 수 있음"
            && AIBaseGuard.CombatThreatWhy(near, 1.2f, false, true) == (AIBaseGuard.HitsAcross(near) ? "나를 노림, 지금 공격이 닿음" : "위협 아님")
            && AIBaseGuard.CombatThreatWhy(near, 1.2f, true, false) == (AIFirstStrike.MayHaveHurt(true, near, 1.2f) ? "방금 맞음, 이 적이 때렸을 수 있음" : "위협 아님"),
            "N11. the COMBAT start reason names the combat entry branch: targets me with a known way / a hit across, or hurt by it");
        foreach (var c in new[] { (known, 5.5f, false, true), (near, 1.2f, true, false), (known, 5.5f, false, false) })
            Program.Check(AIBaseGuard.IsCombatThreat(c.Item1, c.Item2, 8f, c.Item3, c.Item4) == (AIBaseGuard.CombatThreatWhy(c.Item1, c.Item2, c.Item3, c.Item4) != "위협 아님"),
                $"N11. CombatThreatWhy follows IsCombatThreat ({c.Item2} tiles, hurt {c.Item3}, targets me {c.Item4})");

        string reach = Src("AIEdge.Reach.cs"), loop = Src("AIBrain.Loop.cs");
        Program.Check(reach.Contains("tw[e] = ($\"{id} {AIFmt.F(dist, 1)}칸: {AIBaseGuard.CombatThreatWhy(r, dist, hurt, mine)}\", Time.realtimeSinceStartup);")
            && loop.Contains("string entry = AIEdge.ThreatWhyNow(2f);") && !loop.Contains("start: enemy within {Settings().combatRange:F0} tiles (no re-decision"),
            "N11. wiring: the COMBAT start line says the entry reason and the enemy (id, distance)");
    }

    // N10: the dig toward an enemy did not follow D2. Live build #313 (t=1010.29, combat false): AggressiveSlimeBlob 12.7 tiles
    // behind a wall — no attack (blocked note "벽 너머라 지금 닿지 않음"), but "파 들어가기 — 적 AggressiveSlimeBlob (11,-9)" was
    // offered and chosen (#311 dug toward it).
    static void N10()
    {
        Program.Check(!AIFirstStrike.MayOpen(false, false, MateTarget.None, false),
            "N10. an unaware enemy without a teammate target may not be engaged");
        string cand = Src("AIBrain.Candidates.cs");
        Program.Check(!cand.Contains("digCombat = true"),
            "N10. wiring: combat dig-toward-enemy candidate removed from candidate builder");
    }

    // N9: old own graves whose loss is unknown filled the choices (the live build #1, t=89, had 11 '내 무덤 열기(잃은 물건:
    // 모름)' options; 226 decisions had them, 4.2 on average).
    static void N9()
    {
        int offered = 0, old = 0;
        for (int i = 0; i < 11; i++) { if (AIGraveRules.Offer(false, false, offered)) offered++; else old++; }
        Program.Check(offered == 0 && old == 11 && AIGraveRules.OldGravesLine(old) == "화면 안의 내 옛 무덤 11개: 잃은 물건을 모름(이번 접속의 lost_on_down에 없음) — 선택지로 내지 않음.",
            "N9. live build #1: its 11 old graves (not in lost_on_down) give no choice, one fact line with the count");
        offered = 0; int far = 0;
        for (int i = 0; i < 5; i++) { if (AIGraveRules.Offer(true, false, offered)) offered++; else far++; }
        Program.Check(offered == AIGraveRules.MaxChoices && far == 5 - AIGraveRules.MaxChoices && AIGraveRules.OldGravesLine(0, far).Contains($"가까운 {AIGraveRules.MaxChoices}개 밖의 {far}개"),
            "N9. graves of this session's lost_on_down: the nearest MaxChoices are offered, the rest said by count");
        Program.Check(AIGraveRules.Offer(false, true, 99) && AIGraveRules.OldGravesLine(0) == "", "N9. the recover_grave step's grave is always offered; nothing to say, no line");

        string grave = Src("AIGrave.cs");
        Program.Check(grave.Contains("bool known = lostOnDown.Contains(g.e);") && grave.Contains("if (!AIGraveRules.Offer(known, forStep, offered)) { if (known) far++; else old++; continue; }")
            && grave.Contains("if (t.grave != Entity.Null) { if (Alive(em, t.grave)) set.Add(t.grave); continue; }"),
            "N9. wiring: a grave is 'known' by the down's grave entity, else the one nearest the down's grave tile (one per down, so old graves beside it do not pass)");
        Program.Check(Src("AIPlanner.cs").Contains("AIGrave.CheckGoal(server, player, where)"),
            "N9. the plan step recover_grave still takes any grave by where");
    }

    // N8: the input's 가방 counted the whole slot buffer while the bag actions use the main inventory; the test command give
    // put an item into slot 30 (live t1510.7: the store moved 0 of it).
    static void N8()
    {
        string outside = AIBagText.OutsideLine(new[] { ("CopperBar", 1, 30) }, 0, 30);
        Program.Check(outside == "본 가방 밖 칸: CopperBar 1(30번 칸). 꺼내 쓰기·보관·제작·먹기는 본 가방(0~29번 칸)만 씀." && AIBagText.OutsideLine(new (string, int, int)[0], 0, 30) == "",
            $"N8. the live case (t1502.8 give CopperBar x1 into slot 30): a thing past the bag is said apart with why no bag action uses it: '{outside}'");
        // The extra goal's have count includes the entire carried buffer.
        string s2planner = Src("AIPlanner.cs");
        string s2brief = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        Program.Check(s2planner.Contains("count in the whole carried slot buffer (AIBody.InventoryCounts") && !s2planner.Contains("count in the bag (main inventory, AIBody.InventoryCounts)")
            && s2brief.Contains("have 지금 지닌 수(착용 칸·본 가방 밖 칸 포함; me.bag과 다를 수 있음)") && s2brief.Contains("have가 count에 닿으면 filled가 된다"),
            "S2: the extra.have comment and the brief say the whole carried buffer, not the main inventory");

        string body = Src("AIBody.cs"), cmd = Src("AIBody.Commands.cs"), report = Src("AIPlanReport.cs");
        Program.Check(body.Contains("for (int i = AIInventory.MainStart(server, player); i < AIInventory.MainEnd(server, player); i++)")
            && body.Contains("if (AIInventory.IsGear(server, player, i) || AIInventory.IsPouch(server, player, i)) continue;"),
            "N8. MainCounts reads the store / take slots (MainStart..MainEnd); OutsideMain leaves out worn gear and pouches (said elsewhere)");
        // 치트모드-전투보완 5 (2026-11-10): the give code moved from AIBody.Commands.cs to AITestGear.cs (same loop over the
        // main inventory, same words; it returns at the first empty slot instead of the put flag)
        string gear = Src("AITestGear.cs");
        Program.Check(gear.Contains("for (int i = mainStart; i < math.min(mainEnd, buf.Length); i++)") && gear.Contains("본 가방({mainStart}~{mainEnd - 1}번 칸)에 빈 칸 없음 — 넣지 않음")
            && !gear.Contains("for (int i = 0; i < buf.Length") && !cmd.Contains("for (int i = 0; i < buf.Length && !put; i++)") && cmd.Contains("AITestGear.Command(server, player, arg, parts);"),
            "N8. give puts into an empty main-inventory slot only, and says when there is none");
        Program.Check(Src("AIReportGather.cs").Contains("foreach (var kv in AIBody.MainCounts(server, player)) bagItems.Add(") && report.Contains("AIReportGear.MeField(f.Me, f.Vitals, f.Gear, Esc)") && Src("Core/AIReportGear.cs").Contains("\\\"bag_outside\\\""),
            "N8. the upper report's me.bag is the main inventory; other slots go to me.bag_outside only when there are some");
    }

    // N4 (user decision 가): the short moves only around an enemy that is a combat threat. The live scene: build #368
    // (t=1115.71, smelt goal, combat false) had 48 steps of 63 options, 8 per enemy for six enemies 11.6-15.2 tiles away.
    static void N4()
    {
        var scene = new (string id, float dist)[] { ("MushroomBrute", 11.6f), ("MushroomEnemy", 11.7f), ("MushroomEnemy", 12.8f), ("AggressiveSlimeBlob", 14.5f), ("SlimeBlob", 14.8f), ("SlimeBlob", 15.2f) };
        var most = new EnemyReach { kind = ReachKind.Open, comes = true, walks = true, known = true, flyReach = true, touch = true };
        int steps = 0;
        foreach (var e in scene) if (AIBaseGuard.IsCombatThreat(most, e.dist, 8f, true, true)) steps += 8;
        Program.Check(steps == 0, $"N4. live build #368: none of its six enemies (11.6-15.2 tiles) can be a combat threat even targeting and hurting this AI, so its 48 steps go ({steps} left)");
        Program.Check(AIBaseGuard.IsCombatThreat(most, 3f, 8f, false, true) && !AIBaseGuard.IsCombatThreat(most, 3f, 8f, false, false),
            "N4. near: an enemy that targets this AI over a known way keeps its steps; one that has not noticed it gets none");

        var retreat = RoslynRules.FindMethod(RoslynRules.Parse("AIBrain.Candidates.Combat.cs"), "RetreatOptions", "CandBuild");
        Program.Check(RoslynRules.CountCalls(retreat, "AIEdge.ObserveAnyThreat") == 1,
            "N4. the retreat pass updates threat history once before healing");
    }

    // N2: the follow goal with the host off screen had no option toward the host (273 of 305 follow builds of the live run
    // had an empty follow list; AIAgents CanSee / FollowSteps over visible players only).
    static void N2()
    {
        // the aimed tile: the host's tile when known walkable, else the known tile nearest it, else one on the line to the AI
        var known = new System.Collections.Generic.HashSet<(int, int)> { (40, 10), (37, 12), (20, 5) };
        bool K(int x, int y) => known.Contains((x, y));
        Program.Check(AIFollowFar.AimTile((40, 10), (0, 0), K) == (40, 10), "N2. the host's own tile when this AI knows it is walkable");
        Program.Check(AIFollowFar.AimTile((38, 11), (0, 0), K) == (37, 12), "N2. else the known walkable tile nearest the host (within AimRadius)");
        Program.Check(AIFollowFar.AimTile((60, 15), (0, 0), (x, y) => x == 20 && y == 5) == (20, 5), "N2. else the first known tile on the line from the host to this AI");
        Program.Check(AIFollowFar.AimTile((60, 15), (0, 0), (x, y) => false) == null, "N2. no known tile: none (the follow fails as a way failure)");
        var tie = new System.Collections.Generic.HashSet<(int, int)> { (11, 10), (9, 10) };
        Program.Check(AIFollowFar.AimTile((10, 10), (0, 10), (x, y) => tie.Contains((x, y))) == (9, 10), "N2. equally near the host: the one nearer this AI");

        string live = AIFollowFar.Desc("Luminous", 40, 10, 41.2f, "동", true, 0f), last = AIFollowFar.Desc("Luminous", 40, 10, 41.2f, "동", false, 12.4f);
        Program.Check(live.StartsWith("호스트 쪽으로 가기 — Luminous, 화면 밖. 지금 위치 (40,10) 동쪽 41칸.") && live.Contains("화면 밖이어도 멈추지 않음"),
            $"N2. the option toward the off-screen host says where (the game's position) and how far: '{live.Substring(0, 50)}…'");
        Program.Check(last.Contains("마지막으로 본 위치(약 12초 전, 지금 위치는 모름) (40,10)") && !last.Contains("방향을 바꾸고"),
            "N2. with no readable host the last seen position, said so");

        string cand = Src("AIBrain.Candidates.cs"), agents = Src("AIAgents.cs"), act = Src("AIActions.cs");
        Program.Check(cand.Contains("if (Goal.kind == GoalKind.Follow && !mates.Exists(p => !p.isAi) && AITeammates.Host(server, player, out Entity he, out float3 hp, out string hn, out bool live, out float seenAt))")
            && cand.Contains("progress = true, offScreen = true, lastKnown = live ? (float3?)null : hp,")
            && cand.Contains("desc = AIFollowFar.Desc(hn, ht.x, ht.y, hd, DirName(hp.xz - o.pos.xz), live, Time.realtimeSinceStartup - seenAt) + Toward(o, ht)"),
            "N2. wiring: a follow goal whose host is not on screen gets the option toward the host (a goal step)");
        int n2 = cand.IndexOf("// N2 (재실기 2026-11-09): the follow goal's host off this AI's screen", System.StringComparison.Ordinal);
        Program.Check(n2 > 0 && cand.IndexOf("AIWayLayer.Choices.WayLost(k)", n2, System.StringComparison.Ordinal) > n2 && cand.IndexOf("S._pathBlockerGoal = \"따라가기\";", n2, System.StringComparison.Ordinal) > n2,
            "N2. a failed way to the off-screen host gives the same D16 blocked-cell facts as the visible one");
        Program.Check(agents.Contains("else if (!_offScreen && now - _lastSeen > 3f && !Holding)")
            && agents.Contains("AIFollowFar.AimTile((hostTile.x, hostTile.y), (mt.x, mt.y), standable)")
            && agents.Contains("Carry(c, \"걷기 실패: \")")
            && agents.Contains("return Finish(SkillStatus.Failed, reason, SkillEnd.NoPath);")
            && agents.Contains("if (!sp.isAi) { s.hostSeen = e; s.hostSeenPos = p; s.hostSeenAt = now; s.hostSeenName = sp.name; }")
            && act.Contains("new FollowSkill(c.entity, string.IsNullOrEmpty(c.targetLabel) ? \"호스트\" : c.targetLabel, c.offScreen, c.lastKnown)"),
            "N2. the follow walk: no stop for being off screen, a known tile near the host, a no-way end kept (D16), the last seen host kept");
        Program.Check(AIOutcomes.NoPath(SkillEnd.NoPath) && AIOutcomes.NoPath(SkillEnd.Stuck),
            "N2. the navigator's 'no way' end (its text has no '길 없음') reaches the follow's failure as a way failure by its end value (the failure memory's NoWayEnd)");
        // S5 (독립 검수 2026-11-09): already on the known tile nearest the off-screen host — the walk ends at once. Not moved:
        // a failure for want of a known way (D5 counts it; the same failure twice leaves the option out), not a 0 s done.
        Program.Check(AIFollowFar.Stood(0f) && AIFollowFar.Stood(0.4f) && !AIFollowFar.Stood(0.5f) && !AIFollowFar.Stood(6f),
            "S5: a follow that moved the body less than half a tile did nothing");
        string stood1 = AIFollowFar.StoodText("Luminous", 37, 12, 24.3f), stood2 = AIFollowFar.StoodText("Luminous", 37, 12, 25.1f);
        Program.Check(stood1 == "Luminous 쪽 아는 칸 (37,12)에 이미 서 있음 — 더 가까운 아는 칸이 없어 움직이지 못함(진척 없음), Luminous와 24.3칸"
            && AIFollowFar.ArrivedText("Luminous", 37, 12, 24.3f) == "Luminous 쪽 아는 칸 (37,12)까지 옴, Luminous와 24.3칸",
            "S5: the no-progress end says it stood on the nearest known tile — " + stood1);
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        var f1 = m.Note(WayPlace.Choice("follow:7", (37, 12)), WayReason.Failed, WayNotes.Shape(stood1), new WayEvidence { Blocks = stood1, NoWayEnd = AIOutcomes.NoPath(SkillEnd.NoPath) }, 1, "실패: " + stood1, 100f, me.Unix);
        var f2 = m.Note(WayPlace.Choice("follow:7", (38, 12)), WayReason.Failed, WayNotes.Shape(stood2), new WayEvidence { Blocks = stood2, NoWayEnd = AIOutcomes.NoPath(SkillEnd.NoPath) }, 1, "실패: " + stood2, 100.4f, me.Unix);
        me.T = 101f;
        Program.Check(ReferenceEquals(f1, f2) && f2.Count == 2 && m.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "follow", Key = "follow:7", HasTile = true, X = 38, Y = 12 }, me).Skip && m.LastByKey("follow:7", r => r.Ev.NoWayEnd, me) != null,
            "S5: two such ends (the host moved a little in between) are the same failure — the failure memory leaves the option out; a way failure (D16 then names the blocking cells)");
        Program.Check(agents.Contains("if (_offScreen && aimFound && aim.Equals(endedTarget) && !AIFollowFar.Stood(Unity.Mathematics.math.distance(me.xz, StartPos.xz)))")
            && agents.Contains("return Finish(SkillStatus.Done, AIFollowFar.ArrivedText(_name, aim.x, aim.y, d));")
            && agents.Contains("AIFollowFar.StoodText(_name, endedTarget.x, endedTarget.y, d)"),
            "S5: wiring — the follow's arrival at the known tile is Done only when moved; standing falls through to NoPath grace");
        int host = agents.IndexOf("public static bool Host(", System.StringComparison.Ordinal), seenFirst = agents.IndexOf("if (s.hostSeenAt >= 0f && s.hostSeen != player && em.Exists(s.hostSeen) && em.HasComponent<PlayerGhost>(s.hostSeen)", host, System.StringComparison.Ordinal),
            query = agents.IndexOf("using (var q = em.CreateEntityQuery(", host, System.StringComparison.Ordinal);
        Program.Check(host > 0 && seenFirst > host && query > seenFirst,
            "S5: with several human players the off-screen host is the one this AI saw last while still in the game (before any query order)");
    }

    // N1: a build that skipped ExploreSteps, the only place that made gfacts, left the assembly writing into a null list
    // (NullReferenceException at AIBrain.Candidates.cs:1231, 19 times every 2 s, no decision for 38 s). The gather facts list
    // now exists in every build and every build runs the field steps before the assembly.
    static void N1()
    {
        string cand = Src("AIBrain.Candidates.cs"), loop = Src("AIBrain.Loop.cs"), prep = Src("AIBrain.Preparation.cs");
        Program.Check(cand.Contains("List<string> gfacts = new List<string>();") && !cand.Contains("FieldSkipped") && !loop.Contains("FieldSkipped"),
            "N1. the gather facts list exists in every build; no build skips the field steps");
        int walls = loop.IndexOf("using (AIFrameProf.S(\"cand.walls\")) b.Walls();", System.StringComparison.Ordinal), explore = loop.IndexOf("foreach (var step in b.ExploreSteps()) yield return step;", System.StringComparison.Ordinal),
            asm = loop.IndexOf("b.AssembleSteps(", System.StringComparison.Ordinal);
        Program.Check(walls > 0 && explore > walls && asm > explore, "N1. the field steps (walls … explore) run in every build, before the assembly");
        Program.Check(loop.Contains("AITravelRules.GatherExploreFact(wantExplore, travelRunning, _exploreOptions, canMine, hasWalkExplore)"),
            "N1. the gather facts come from this build's explore wish, the running walk and the offered explore choices");

        // GatherExploreFact 8-row truth table + unified _exploreOptions / S._gatherFacts wiring.
        Program.Check(
            AITravelRules.GatherExploreFact(true, true, 0, true, false) == "탐험 이동 진행 중"
            && AITravelRules.GatherExploreFact(true, true, 1, true, false) == "탐험 후보 1개"
            && AITravelRules.GatherExploreFact(false, false, 0, true, false) == "탐험은 따지지 않음(보이는 곳에 목표 일이 있었음)"
            && AITravelRules.GatherExploreFact(true, false, 0, false, false) == "걸어서 갈 새 땅 없음(파서 가는 탐험은 곡괭이·빈 손 칸이 없어 못 함)"
            && AITravelRules.GatherExploreFact(true, false, 0, true, false) == "탐험할 새 땅 없음(걷기·파기 모두)"
            && AITravelRules.GatherExploreFact(true, false, 1, false, true) == "탐험 후보 1개"
            && AITravelRules.GatherExploreFact(true, false, 2, true, true) == "탐험 후보 2개",
            "N1. GatherExploreFact covers TravelSkill running (0 vs layer-2 dig), !wantExplore, no-pick, filtered-out 0, and positive walk/turn options");
        string buildSrc = Src("AIBrain.Loop.Build.cs"), cycleSrc = Src("AIBrain.Loop.Cycle.cs");
        int pickPos = cycleSrc.IndexOf("StepScriptPickSafe(server, player, now, prepared, o, cands)", StringComparison.Ordinal);
        int checkPos = cycleSrc.IndexOf("CheckGoalAfterBuild(server, player, now, cands);", StringComparison.Ordinal);
        Program.Check(buildSrc.Contains("RefreshExploreFacts(candidates, b.GatherOre, b.WantExplore, b.CanMine, b.GatherFactsBase)")
            && pickPos >= 0 && checkPos > pickPos && cycleSrc.Contains("HasProgress = cands.Exists(c => c.progress)")
            && RoslynRules.CountCalls(RoslynRules.Parse("AIBrain.Loop.Cycle.cs"), "AIGoals.CheckAfterBuild") == 1,
            "N1. the final script rows supply progress and exploration facts to the shared goal check");

        // Use the production counter and gather observation on consecutive builds.
        string countSrc = RoslynScene.Method("AIBrain.Loop.Build.cs", "AIBrain", "CountExploreOptions", 2);
        string refreshSrc = RoslynScene.Method("AIBrain.Loop.Build.cs", "AIBrain", "RefreshExploreFacts", 5);
        string factsScene = @"
using System;
using System.Collections.Generic;
namespace ExploreFactsSceneNS
{
    public enum SkillStatus { Running, Done }
    public class TravelSkill { public SkillStatus Status; }
    public static class AIBody { public static object Current; }
    public static class AIPlayerSpikeMod { public static void Log(string s) { } }
    public class AICandidate { public string kind, key; public int exploreDig; public bool digOut, progress; }
    public class BrainState { public string _gatherFacts = """"; }
    public static class AIBrain
    {
        public static BrainState S = new BrainState();
        public static int _exploreOptions;
        " + countSrc + @"
        " + refreshSrc + @"
        public static bool Run(out string detail)
        {
            var baseFacts = new List<string> { ""보이는 목표 품목 벽 0개(닿는 것)"" };
            var two = new List<AICandidate>
            {
                new AICandidate { kind = ""explore"", key = ""travel:area:1:1,0"", progress = true },
                new AICandidate { kind = ""explore"", key = ""travel:area:1:-1,0"", progress = true },
                new AICandidate { kind = ""wait"", key = ""wait"" }
            };
            RefreshExploreFacts(two, true, true, true, baseFacts);
            bool normalOk = _exploreOptions == 2 && S._gatherFacts.Contains(""탐험 후보 2개"");
            two.RemoveAll(c => c.kind == ""explore"");
            RefreshExploreFacts(two, true, true, true, baseFacts);
            bool emptyOk = _exploreOptions == 0 && S._gatherFacts.Contains(""탐험할 새 땅 없음(걷기·파기 모두)"");
            string empty = S._gatherFacts;
            RefreshExploreFacts(two, true, true, true, baseFacts);
            bool repeatOk = empty == S._gatherFacts && baseFacts.Count == 1;
            two.Add(new AICandidate { kind = ""dig"", digOut = true });
            RefreshExploreFacts(two, true, true, true, baseFacts);
            bool digOk = _exploreOptions == 1 && S._gatherFacts.Contains(""탐험 후보 1개"");
            RefreshExploreFacts(two, false, true, true, baseFacts);
            bool cleared = S._gatherFacts == """";
            detail = $""normal={normalOk}, empty={emptyOk}, repeated={repeatOk}, dig={digOk}, cleared={cleared}"";
            return normalOk && emptyOk && repeatOk && digOk && cleared;
        }
    }
}";
        var fAsm = RoslynScene.Compile("ExploreFactsScene", factsScene);
        var fArgs = new object[] { null };
        bool fOk = (bool)fAsm.GetType("ExploreFactsSceneNS.AIBrain").GetMethod("Run", BindingFlags.Public | BindingFlags.Static).Invoke(null, fArgs);
        Program.Check(fOk, $"N1 scene: real exploration counts and facts across normal, empty, repeated, dig and non-gather builds ({fArgs[0]})");

        // the run of failed builds (safety net)
        Program.Check(!AIBuildFallback.Report(1) && !AIBuildFallback.Report(2) && AIBuildFallback.Report(3) && !AIBuildFallback.Report(4) && !AIBuildFallback.Report(19),
            "N1. the upper LLM / host hear of it once per run (at the 3rd)");
        // the stack of the live run (evidence/Player.log line 5683)
        string stack = "  at AIBrain+CandBuild+<AssembleSteps>d__106.MoveNext () [0x00903] in C:\\Users\\user\\AppData\\Local\\Temp\\Pugstorm\\Core Keeper\\ModLoader\\AIPlayerSpike\\Scripts\\Scripts\\AIBrain.Candidates.cs:1231 \n"
            + "  at AIBrain+<BuildCandidateSteps>d__165.MoveNext () [0x00609] in C:\\Users\\user\\AppData\\Local\\Temp\\Pugstorm\\Core Keeper\\ModLoader\\AIPlayerSpike\\Scripts\\Scripts\\AIBrain.Loop.cs:1373 ";
        string frame = AIBuildFallback.FirstModFrame(stack);
        string why = AIBuildFallback.Short("NullReferenceException", frame);
        Program.Check(why == "NullReferenceException at AIBrain.Candidates.cs:1231" && AIBuildFallback.FirstModFrame("") == "" && AIBuildFallback.Short("X", "") == "X",
            $"N1. the error in a few words from the live stack: '{why}'");
        Program.Check(AIBuildFallback.Event(3, "NullReferenceException", frame) == $"선택지 준비 3번 연속 실패({why}). 잠시 뒤 다시 준비합니다."
            && AIBuildFallback.Event(3, "X", "") == "선택지 준비 3번 연속 실패(X). 잠시 뒤 다시 준비합니다.",
            "N1. the failure report names the cause and retry");
        Program.Check(prep.Contains("BuildFailed(server, player, e);") && prep.Contains("BuildFinished();")
            && buildSrc.Contains("AIPlanner.AddBuildFallbackEvent(server, player, s._buildFails, s._buildFailType, s._buildFailFrame)")
            && buildSrc.Contains("if (!AIBuildFallback.Report(s._buildFails)) return;"),
            "N1. the preparation counts failures and successes and reports through the shared threshold");
        int rebuild = cand.IndexOf("_rebuildingForTool = true;"), recursive = cand.IndexOf("try { foreach (var step in BuildCandidateSteps(server, player, o, breachCall, complete)) yield return step; } finally { _rebuildingForTool = false; }");
        Program.Check(rebuild > 0 && recursive > rebuild, "S3: the recursive build runs with _rebuildingForTool set");
    }
}
