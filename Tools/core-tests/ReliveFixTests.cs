// 선택지 정비 재실기 (2026-11-09, fix-merge 54e4e4c5) 결함 N1, N2, N4, N8, N9, N10, N11: the Core rules and the wiring of
// the option sites (source reads, as the other wiring checks do).
using System.IO;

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
        Program.Check(AIFirstStrike.WhyNote(true, false, false, false) == "이 적은 나를 노림." && AIFirstStrike.WhyNote(false, true, false, false) == "이 적은 방금 나를 때렸을 수 있음."
            && AIFirstStrike.WhyNote(false, false, true, false) == "이 적은 나와 싸우는 중." && AIFirstStrike.WhyNote(true, false, true, false) == "이 적은 나를 노림, 나와 싸우는 중."
            && AIFirstStrike.WhyNote(false, false, false, false) == "",
            "N11. the attack option says why the enemy is a target, in the host note's form");
        var known = new EnemyReach { kind = ReachKind.Open, comes = true, walks = true, known = true, flyReach = true };
        var near = new EnemyReach { kind = ReachKind.Open, comes = true, touch = true, flyReach = true };
        Program.Check(AIBaseGuard.CombatThreatWhy(known, 5.5f, false, true) == "나를 노림, 아는 길로 올 수 있음"
            && AIBaseGuard.CombatThreatWhy(near, 1.2f, false, true) == (AIBaseGuard.HitsAcross(near) ? "나를 노림, 지금 공격이 닿음" : "위협 아님")
            && AIBaseGuard.CombatThreatWhy(near, 1.2f, true, false) == (AIFirstStrike.MayHaveHurt(true, near, 1.2f) ? "방금 맞음, 이 적이 때렸을 수 있음" : "위협 아님"),
            "N11. the COMBAT start reason names the combat entry branch: targets me with a known way / a hit across, or hurt by it");
        foreach (var c in new[] { (known, 5.5f, false, true), (near, 1.2f, true, false), (known, 5.5f, false, false) })
            Program.Check(AIBaseGuard.IsCombatThreat(c.Item1, c.Item2, 8f, c.Item3, c.Item4) == (AIBaseGuard.CombatThreatWhy(c.Item1, c.Item2, c.Item3, c.Item4) != "위협 아님"),
                $"N11. CombatThreatWhy follows IsCombatThreat ({c.Item2} tiles, hurt {c.Item3}, targets me {c.Item4})");

        string opts = Src("AICombatOptions.cs"), reach = Src("AIEdge.Reach.cs"), loop = Src("AIBrain.Loop.cs");
        Program.Check(opts.Contains("if (AIFirstStrike.MayOpen(targetsMe, hurt, engaged, false)) { mateNote = AIFirstStrike.WhyNote(targetsMe, hurt, engaged, false); forMe = true; return true; }"),
            "N11. wiring: MayOpenFight gives the reason through the same note the host / teammate fact uses (attack, help, close-fight and brute options append it)");
        Program.Check(reach.Contains("tw[e] = ($\"{id} {AIFmt.F(dist, 1)}칸: {AIBaseGuard.CombatThreatWhy(r, dist, hurt, mine)}\", Time.realtimeSinceStartup);")   // 전투-동료보호 G4: AIFmt
            && loop.Contains("string entry = AIEdge.ThreatWhyNow(2f);") && !loop.Contains("start: enemy within {Settings().combatRange:F0} tiles (no re-decision"),
            "N11. wiring: the COMBAT start line says the entry reason and the enemy (id, distance)");
    }

    // N10: the dig toward an enemy did not follow D2. Live build #313 (t=1010.29, combat false): AggressiveSlimeBlob 12.7 tiles
    // behind a wall — no attack (blocked note "벽 너머라 지금 닿지 않음"), but "파 들어가기 — 적 AggressiveSlimeBlob (11,-9)" was
    // offered and chosen (#311 dug toward it).
    static void N10()
    {
        Program.Check(!AIFirstStrike.MayOpen(false, false, false, false, MateTarget.None, false),
            "N10. the live enemy (not targeting this AI, not hitting it, not fought, no teammate target) may not be engaged: no dig toward it");
        string cand = Src("AIBrain.Candidates.cs");
        int open = cand.IndexOf("                if (!open)", System.StringComparison.Ordinal);
        int gate = cand.IndexOf("if (unaware || cannot && k != curKey && !AICombatOptions.MayOpenFight(server, player, e, er)) continue;", open, System.StringComparison.Ordinal);
        int dig = cand.IndexOf("lDig.Add(new AICandidate { kind = \"dig\", key = $\"dig:{et.x},{et.y}\"", open, System.StringComparison.Ordinal);
        Program.Check(open > 0 && gate > open && dig > gate,
            "N10. wiring: the dig toward an enemy needs the D2 rule — unaware, or unreachable and not to be engaged, gives none");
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

        string grave = Src("AIGrave.cs"), loop = Src("AIBrain.Loop.cs");
        Program.Check(grave.Contains("bool known = lostOnDown.Contains(g.e);") && grave.Contains("if (!AIGraveRules.Offer(known, forStep, offered)) { if (known) far++; else old++; continue; }")
            && grave.Contains("if (t.grave != Entity.Null) { if (Alive(em, t.grave)) set.Add(t.grave); continue; }"),
            "N9. wiring: a grave is 'known' by the down's grave entity, else the one nearest the down's grave tile (one per down, so old graves beside it do not pass)");
        Program.Check(loop.Contains("string oldGraves = AIGrave.OldGravesLine();") && Src("AIPlanner.cs").Contains("AIGrave.CheckGoal(server, player, where)"),
            "N9. the decision input carries the fact line; the plan step recover_grave still takes any grave by where");
    }

    // N8: the input's 가방 counted the whole slot buffer while the bag actions use the main inventory; the test command give
    // put an item into slot 30 (live t1510.7: the store moved 0 of it).
    static void N8()
    {
        Program.Check(AIBagText.BagLine(new[] { ("Wood", 5), ("TinOre", 3) }) == "가방: Wood 5, TinOre 3." && AIBagText.BagLine(new (string, int)[0]) == "가방: 비어 있음.",
            "N8. the 가방 line names the main inventory's things");
        string outside = AIBagText.OutsideLine(new[] { ("CopperBar", 1, 30) }, 0, 30);
        Program.Check(outside == "본 가방 밖 칸: CopperBar 1(30번 칸). 꺼내 쓰기·보관·제작·먹기는 본 가방(0~29번 칸)만 씀." && AIBagText.OutsideLine(new (string, int, int)[0], 0, 30) == "",
            $"N8. the live case (t1502.8 give CopperBar x1 into slot 30): a thing past the bag is said apart with why no bag action uses it: '{outside}'");
        // S2 (독립 검수 2026-11-09): the gather goal's count is the whole carried buffer on purpose; when it differs from the
        // 가방 line's main count the goal line says so; the secondary goals' have is the same whole-buffer count
        Program.Check(AIBagText.GoalCountNote(4, 3) == " (목표 수량은 본 가방 밖 칸(주머니 등) 포함, 본 가방에는 3)" && AIBagText.GoalCountNote(3, 3) == "",
            "S2: the goal line says the goal count includes worn / outside slots only when it differs from the main inventory");
        string s2loop = Src("AIBrain.Loop.cs"), s2planner = Src("AIPlanner.cs");
        string s2brief = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        Program.Check(s2loop.Contains("if (Goal.kind == GoalKind.Gather) { AIBody.MainCounts(server, player).TryGetValue(Goal.item, out int m); prog += AIBagText.GoalCountNote(c, m); }")
            && s2planner.Contains("count in the whole carried slot buffer (AIBody.InventoryCounts") && !s2planner.Contains("count in the bag (main inventory, AIBody.InventoryCounts)")
            && s2brief.Contains("have 지금 지닌 수(착용 칸·본 가방 밖 칸 포함; me.bag과 다를 수 있음)") && s2brief.Contains("have가 count에 닿으면 filled가 된다"),
            "S2: the goal line wiring; the extra.have comment and the brief say the whole carried buffer, not the main inventory");

        string body = Src("AIBody.cs"), cmd = Src("AIBody.Commands.cs"), loop = Src("AIBrain.Loop.cs"), report = Src("AIPlanReport.cs");
        Program.Check(body.Contains("for (int i = AIInventory.MainStart(server, player); i < AIInventory.MainEnd(server, player); i++)")
            && body.Contains("if (AIInventory.IsGear(server, player, i) || AIInventory.IsPouch(server, player, i)) continue;"),
            "N8. MainCounts reads the store / take slots (MainStart..MainEnd); OutsideMain leaves out worn gear and pouches (said elsewhere)");
        // 치트모드-전투보완 5 (2026-11-10): the give code moved from AIBody.Commands.cs to AITestGear.cs (same loop over the
        // main inventory, same words; it returns at the first empty slot instead of the put flag)
        string gear = Src("AITestGear.cs");
        Program.Check(gear.Contains("for (int i = mainStart; i < math.min(mainEnd, buf.Length); i++)") && gear.Contains("본 가방({mainStart}~{mainEnd - 1}번 칸)에 빈 칸 없음 — 넣지 않음")
            && !gear.Contains("for (int i = 0; i < buf.Length") && !cmd.Contains("for (int i = 0; i < buf.Length && !put; i++)") && cmd.Contains("AITestGear.Command(server, player, arg, parts);"),
            "N8. give puts into an empty main-inventory slot only, and says when there is none");
        Program.Check(loop.Contains("foreach (var kv in AIBody.MainCounts(server, player)) invs.Add((kv.Key.ToString(), kv.Value));") && loop.Contains("sb.Append(AIBagText.BagLine(invs))")
            && !loop.Contains("sb.Append($\"가방: {(invs.Count == 0"),
            "N8. the decision input's 가방 line counts the main inventory (+ the outside line when there is something)");
        Program.Check(Src("AIReportGather.cs").Contains("foreach (var kv in AIBody.MainCounts(server, player)) F.Bag.Add(") && report.Contains("\\\"bag_outside\\\""),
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

        string opts = Src("AICombatOptions.cs"), cand = Src("AIBrain.Candidates.cs");
        int stepAt = opts.IndexOf("kind = \"step\"", System.StringComparison.Ordinal), gate = opts.IndexOf("if (!combatThreat(enemy)) continue;", System.StringComparison.Ordinal);
        Program.Check(gate > 0 && stepAt > gate && opts.Contains("string currentKey, System.Func<SeenEnemy, bool> combatThreat)"),
            "N4. AICombatOptions: the 8 short moves of an enemy are made only when it is a combat threat");
        Program.Check(cand.Contains("bool CombatThreat(SeenEnemy x) => x.dist <= Settings().combatRange && !AIEdge.LastAssessedCannotCome(x.entity);")
            && cand.Contains("AICombatOptions.Candidates(server, player, o, curKey, CombatThreat)")
            && cand.Contains("if (c.kind == \"step\" && !bruteThreat) return;") && cand.Contains("bool bruteThreat = CombatThreat(e);"),
            "N4. the build passes this build's combat-entry assessment; the brute's enemy-relative moves follow the same rule");
        int co = cand.IndexOf("public void CombatOptions()", System.StringComparison.Ordinal), obs = cand.IndexOf("inCombat = AIEdge.ObserveAnyThreat(server, player, o.enemies, Settings().combatRange);", co, System.StringComparison.Ordinal);
        string loop = Src("AIBrain.Loop.cs");
        Program.Check(co > 0 && obs > co && loop.IndexOf("b.CombatOptions();", System.StringComparison.Ordinal) < loop.IndexOf("b.Brute();", System.StringComparison.Ordinal),
            "N4. every enemy within range is assessed (ObserveAnyThreat) before the steps read it");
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
        Program.Check(agents.Contains("else if (!_offScreen && now - _lastSeen > 3f) return Finish(SkillStatus.Failed")
            && agents.Contains("AIFollowFar.AimTile((t.x, t.y), (mt.x, mt.y), (x, y) => AITravel.KnownWalkable(new Unity.Mathematics.int2(x, y)))")
            && agents.Contains("return Finish(SkillStatus.Failed, Carry(c, \"걷기 실패: \"), end);")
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
        Program.Check(agents.Contains("return AIFollowFar.Stood(Unity.Mathematics.math.distance(me.xz, StartPos.xz))")
            && agents.Contains("? Finish(SkillStatus.Failed, AIFollowFar.StoodText(_name, aim.x, aim.y, d), SkillEnd.NoPath)")
            && agents.Contains(": Finish(SkillStatus.Done, AIFollowFar.ArrivedText(_name, aim.x, aim.y, d));"),
            "S5: wiring — the follow's arrival at the known tile is a failure when the body did not move");
        int host = agents.IndexOf("public static bool Host(", System.StringComparison.Ordinal), seenFirst = agents.IndexOf("if (s.hostSeenAt >= 0f && s.hostSeen != player && em.Exists(s.hostSeen) && em.HasComponent<PlayerGhost>(s.hostSeen)", host, System.StringComparison.Ordinal),
            query = agents.IndexOf("using (var q = em.CreateEntityQuery(", host, System.StringComparison.Ordinal);
        Program.Check(host > 0 && seenFirst > host && query > seenFirst,
            "S5: with several human players the off-screen host is the one this AI saw last while still in the game (before any query order)");
    }

    // N1: an open bag menu during a gather goal skipped ExploreSteps, the only place that made gfacts, and the assembly
    // wrote into it (NullReferenceException at AIBrain.Candidates.cs:1231, 19 times every 2 s, no decision for 38 s).
    static void N1()
    {
        string cand = Src("AIBrain.Candidates.cs"), loop = Src("AIBrain.Loop.cs"), prep = Src("AIBrain.Preparation.cs");
        Program.Check(cand.Contains("List<string> gfacts = new List<string>();") && cand.Contains("public void FieldSkipped()")
            && loop.Contains("else b.FieldSkipped();"),
            "N1. the gather facts list exists in every build; the skipped field steps set their state in FieldSkipped");
        int skip = loop.IndexOf("if (!AIInventoryMenu.Active)", System.StringComparison.Ordinal), fs = loop.IndexOf("else b.FieldSkipped();", System.StringComparison.Ordinal),
            asm = loop.IndexOf("b.AssembleSteps(", System.StringComparison.Ordinal);
        Program.Check(skip > 0 && fs > skip && asm > fs, "N1. FieldSkipped runs when the bag menu skips the field steps, before the assembly");
        int body = cand.IndexOf("public void FieldSkipped()", System.StringComparison.Ordinal);
        string fsb = body < 0 ? "" : cand.Substring(body, cand.IndexOf("public IEnumerable<int> ExploreSteps()", body, System.StringComparison.Ordinal) - body);
        Program.Check(fsb.Contains("wantExplore = false") && fsb.Contains("S._pathBlockers.Clear()") && fsb.Contains("_exploreFrontierNote = \"\"") && fsb.Contains("gfacts = new List<string>()"),
            "N1. the state only the skipped steps set (explore wish, the follow way's blocked cells, explore notes, gather facts) is set for this build");
        Program.Check(cand.Contains("gfacts.Add(fieldSkipped ? \"가방 메뉴가 열려 있어 보이는 일·탐험은 따지지 않음\""),
            "N1. the gather facts say the field was not looked at while the bag menu is open");

        // the run of failed builds (safety net)
        Program.Check(!AIBuildFallback.Minimal(0, false) && !AIBuildFallback.Minimal(1, false) && AIBuildFallback.Minimal(2, false) && AIBuildFallback.Minimal(19, false),
            "N1. from the 2nd failed build in a row the next build is the minimal set");
        Program.Check(!AIBuildFallback.Minimal(2, true) && !AIBuildFallback.Minimal(3, true),
            "N1. after a minimal set the full build is tried again (minimal and full alternate while the full one fails)");
        Program.Check(!AIBuildFallback.Report(2) && AIBuildFallback.Report(3) && !AIBuildFallback.Report(4) && !AIBuildFallback.Report(19),
            "N1. the upper LLM / host hear of it once per run (at the 3rd)");
        // the stack of the live run (evidence/Player.log line 5683)
        string stack = "  at AIBrain+CandBuild+<AssembleSteps>d__106.MoveNext () [0x00903] in C:\\Users\\user\\AppData\\Local\\Temp\\Pugstorm\\Core Keeper\\ModLoader\\AIPlayerSpike\\Scripts\\Scripts\\AIBrain.Candidates.cs:1231 \n"
            + "  at AIBrain+<BuildCandidateSteps>d__165.MoveNext () [0x00609] in C:\\Users\\user\\AppData\\Local\\Temp\\Pugstorm\\Core Keeper\\ModLoader\\AIPlayerSpike\\Scripts\\Scripts\\AIBrain.Loop.cs:1373 ";
        string why = AIBuildFallback.Short("NullReferenceException", AIBuildFallback.FirstModFrame(stack));
        Program.Check(why == "NullReferenceException at AIBrain.Candidates.cs:1231" && AIBuildFallback.FirstModFrame("") == "" && AIBuildFallback.Short("X", "") == "X",
            $"N1. the error in a few words from the live stack: '{why}'");
        Program.Check(AIBuildFallback.Fact(2, why).Contains("2번 연속 실패") && AIBuildFallback.Fact(2, why).Contains("최소한의 선택지"),
            "N1. the minimal set's wait option says why the choices are few");
        Program.Check(prep.Contains("BuildFailed(e, now);") && prep.Contains("BuildFinished();")
            && loop.Contains("if (AIBuildFallback.MinimalNow(S._buildFails, S._buildMinimalLast, InnerRebuild)) { S._buildMinimalLast = true; complete(MinimalCandidates(server, player, o, prefetch)); yield break; }")
            && loop.Contains("if (s._buildMinimalLast) return;")
            && loop.Contains("AIPlanner.AddEvent(ev, true)") && loop.Contains("AddCommonControls(list, prefetch, w);"),
            "N1. wiring: the preparation counts failures and successes; the build goes minimal (continue, menu entries, wait, stop / request_plan); the report goes up once");
        // S3 (독립 검수 2026-11-09): 2 failed builds in a row, then a full build (last was minimal) that finds a new tool-short
        // block and rebuilds from inside: the outer full build cleared "last was minimal", so the inner call used to go out
        // as the minimal set and the finished build left the count (BuildFinished returns while the last was minimal)
        int fails = 2; bool minimalLast = true;
        bool outer = AIBuildFallback.MinimalNow(fails, minimalLast, false); minimalLast = false;   // the outer full build
        bool inner = AIBuildFallback.MinimalNow(fails, minimalLast, true);                         // the tool-short rebuild
        Program.Check(!outer && !inner && AIBuildFallback.Minimal(fails, minimalLast),
            "S3: the tool-short rebuild inside a full build is part of it, never the minimal set (the old rule would have said minimal)");
        Program.Check(AIBuildFallback.MinimalNow(2, false, false) && !AIBuildFallback.MinimalNow(2, true, false) && !AIBuildFallback.MinimalNow(1, false, false),
            "S3: an outer build keeps the N1 rule");
        int rebuild = cand.IndexOf("_rebuildingForTool = true;"), recursive = cand.IndexOf("try { foreach (var step in BuildCandidateSteps(server, player, o, prefetch, breachCall, complete)) yield return step; } finally { _rebuildingForTool = false; }");
        Program.Check(rebuild > 0 && recursive > rebuild, "S3: the recursive build runs with _rebuildingForTool set (the flag MinimalNow reads)");
    }
}
