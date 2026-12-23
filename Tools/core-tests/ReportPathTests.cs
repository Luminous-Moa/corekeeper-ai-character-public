// 실기 2026-11-09 (선택지정비-실기 analysis.md): the upper-report path — D8 gear/smelt alert kept until an answer is taken; D3 a refused plan for the host asked again; D13 the same host words again are one instruction; D14 one 'thinking' line a request; D9 what a down took from the bag.
using System.Collections.Generic;

public static class ReportPathTests
{
    public static void Run()
    {
        Alerts();
        RefusedHost();
        SameWordsAgain();
        ThinkingOnce();
        DownLossFacts();
    }

    // D8: report #9 (gear_worn) answer dropped -> #10 had no gear_alert; #12 cut by /ai hold -> #13 (gear_worn) had none.
    // AIPlanner: Take when a report is built, Answered when its answer is applied, Lost on drop / failure / hold / stop.
    private static void Alerts()
    {
        var g = new AlertEventQueue<string>();
        g.Add("곡괭이(slot 0) 내구도 25% — 닳음", s => s);
        var r9 = g.Take(keyOf: s => s);
        Program.Check(r9.Count == 1 && r9[0] == "곡괭이(slot 0) 내구도 25% — 닳음" && !g.HasPending && g.HasInFlight && g.InFlight[0] == r9[0], "D8: the report takes the words; they ride with it");
        g.Lost(s => s);   // #9's answer dropped
        var r10 = g.Take(keyOf: s => s);
        Program.Check(r10.Count == 1 && r10[0] == r9[0], "D8: the answer was dropped: the next report carries the same words again");
        g.Answered();   // #10's answer applied
        Program.Check(g.Take(keyOf: s => s).Count == 0 && !g.HasPending && !g.HasInFlight, "D8: once an answer is taken the words do not come again");

        // the request is cut (/ai hold) while a newer call came meanwhile: the older words go first, both once
        var h = new AlertEventQueue<string>();
        h.Add("곡괭이 25%", s => s);
        h.Take(keyOf: s => s);
        h.Add("검 0% — 부서짐", s => s);
        h.Lost(s => s);
        Program.Check(string.Join(" / ", h.Pending) == "곡괭이 25% / 검 0% — 부서짐" && !h.HasInFlight, "D8: a cut report puts its words back in front of newer ones");
        Program.Check(string.Join(" / ", h.Take(keyOf: s => s)) == "곡괭이 25% / 검 0% — 부서짐", "D8: the report after the cut carries both");
        h.Lost(s => s); h.Lost(s => s);
        Program.Check(string.Join(" / ", h.Take(keyOf: s => s)) == "곡괭이 25% / 검 0% — 부서짐", "D8: lost twice: still one copy of each, never joined twice");
        h.Answered();

        // an unsettled report (built but never sent, e.g. a throw): the next Take still carries its words
        var u = new AlertEventQueue<string>();
        u.Add("a", s => s);
        u.Take(keyOf: s => s);
        var u2 = u.Take(keyOf: s => s);
        Program.Check(u2.Count == 1 && u2[0] == "a" && u.HasInFlight && u.InFlight[0] == "a", "D8: words of a report never settled go with the next one");
        u.Answered();
        Program.Check(u.Take(keyOf: s => s).Count == 0, "D8: nothing left after the answer");

        // the smelt events use the same structured carrier
        var sq = new AlertEventQueue<SmeltAlertEvent>();
        var se = new SmeltAlertEvent { StationKey = "station:Furnace@36,-12", Output = "CopperBar", Expected = 4, PutUnix = 1000, AlertedAtUnix = 1030 };
        sq.Add(se, e => e.DedupKey);
        sq.Take(e => e.Clone(), e => e.DedupKey);
        sq.Lost(e => e.DedupKey);
        var back = sq.Take(e => e.Clone(), e => e.DedupKey);
        Program.Check(back.Count == 1 && AIReportWorld.RenderSmeltAlert(back).Contains("station:Furnace@36,-12: 내가 넣어 둔 CopperBar 4개분"), "D8: smelt_alert comes back after a lost report too");
        sq.Clear();
        Program.Check(!sq.HasPending && !sq.HasInFlight, "Clear (world reset): nothing left");
    }

    // D3: report #3 (host_said '용광로에 구리 주괴 4개 제련할 재료 넣어 줘') answered set smelt put + order follow; the step was
    // refused (no ore) while '호스트 따라가기' ran -> no re-ask, the request waited 48 s for the host to say it again.
    private static void RefusedHost()
    {
        Program.Check(AIPlanRules.RefusedForHost("host_said", "follow", null, hasOpenLatest: true, hasOpenEarlier: true), "D3: the host speaking: the refused plan was for the host");
        Program.Check(AIPlanRules.RefusedForHost("host_goal", null, null, hasOpenLatest: true, hasOpenEarlier: true), "D3: a host /ai goal report too");
        Program.Check(AIPlanRules.RefusedForHost("periodic", "follow", null, hasOpenLatest: true, hasOpenEarlier: true), "D3: a periodic report whose answer follows the latest instruction");
        Program.Check(AIPlanRules.RefusedForHost("retry", null, new Dictionary<int, string> { { 2, "follow" } }, hasOpenLatest: true, hasOpenEarlier: true), "D3: an earlier instruction followed through orders");
        Program.Check(!AIPlanRules.RefusedForHost("periodic", null, null, hasOpenLatest: true, hasOpenEarlier: true) && !AIPlanRules.RefusedForHost("gear_worn", "defer", new Dictionary<int, string> { { 1, "drop" } }, hasOpenLatest: true, hasOpenEarlier: true), "D3: the member's own plan (no host trigger, no follow): not for the host");
        // Ghost follow guard: order="follow" / orders follow counts only when a matching open host order actually exists
        Program.Check(!AIPlanRules.RefusedForHost("retry", "follow", null, hasOpenLatest: false, hasOpenEarlier: false)
            && !AIPlanRules.RefusedForHost("periodic", "follow", null, hasOpenLatest: false, hasOpenEarlier: true)
            && AIPlanRules.RefusedForHost("periodic", "follow", null, hasOpenLatest: true, hasOpenEarlier: false)
            && !AIPlanRules.RefusedForHost("retry", null, new Dictionary<int, string> { { 2, "follow" } }, hasOpenLatest: false, hasOpenEarlier: false)
            && AIPlanRules.RefusedForHost("retry", null, new Dictionary<int, string> { { 2, "follow" } }, hasOpenLatest: false, hasOpenEarlier: true)
            && AIPlanRules.RefusedForHost("host_said", null, null, hasOpenLatest: false, hasOpenEarlier: false)
            && AIPlanRules.RefusedForHost("host_goal", null, null, hasOpenLatest: false, hasOpenEarlier: false),
            "D3b: RefusedForHost ignores ghost order='follow' / orders follow when no matching open host instruction exists");
        string plannerSrc = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIPlanner.cs"));
        string craftSrc = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AICraft.cs"));
        string memSrc = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIMemory.cs"));
        Program.Check(plannerSrc.Contains("AIPlanRules.RefusedForHost(_reqTrigger, a.order, a.orders, hasOpenLatest, hasOpenEarlier)")
            && craftSrc.Contains("IsCattleEntity(em, e)") && craftSrc.Contains("IsCattlePrefab(World server, ObjectID id)")
            && memSrc.Contains("PurgeCattleStationsOnce(server, changes)"),
            "D3b + Cattle station guard wiring: AIPlanner passes open-order flags; AICraft/AIMemory filter and purge cattle via ECS components");
        // the run: a follow goal runs (goalReal), no plan, not asked yet
        Program.Check(AIPlanRules.RefusedAskAgain(0, true, false, false, false, true), "D3: for the host, a follow goal running: asked again at once");
        Program.Check(AIPlanRules.RefusedAskAgain(0, true, true, false, false, true), "D3: for the host, another plan running: asked again at once too");
        Program.Check(!AIPlanRules.RefusedAskAgain(0, true, false, false, false, false), "D3: the member's own plan under a goal: unchanged, no re-ask");
        Program.Check(!AIPlanRules.RefusedAskAgain(0, true, false, false, true, true), "D3: for the host but asked again already: not a second time (no loop)");
        Program.Check(!AIPlanRules.RefusedAskAgain(1, true, false, false, false, true), "D3: some steps were taken: no re-ask");
        // the cap over a run of refusals, as AIPlanner keeps it: askedBefore = _askedAgain before the answer; a refused answer
        // sets it; a taken answer clears it
        bool asked = false; int reasks = 0;
        for (int i = 0; i < 5; i++)
        {
            bool askedBefore = asked; asked = true;   // the refused branch: _askedAgain = true
            if (AIPlanRules.RefusedAskAgain(0, true, false, false, askedBefore, true)) reasks++;
        }
        Program.Check(reasks == 1, $"D3: five refusals in a row for the host: one re-ask at once ({reasks}); the rest wait for the next look");
        asked = false;   // a taken answer
        Program.Check(AIPlanRules.RefusedAskAgain(0, true, false, false, asked, true), "D3: after an answer was taken, a new refusal for the host is asked again once more");
    }

    // D13: '@Gemini 용광로에 구리 주괴 4개 제련할 재료 넣어 줘' said at t427 (#2, left 받음 after the refused plan) and again at
    // t489 (#3): both stayed open and the expedition line showed the request twice.
    private static void SameWordsAgain()
    {
        var changes = new List<string>();
        OrderChanged cb = (o, was, why, _) => changes.Add($"#{o.Id} {was}->{o.State}: {why}");
        const string line = "@Gemini 용광로에 구리 주괴 4개 제련할 재료 넣어 줘";
        var b = new AIHostOrders();
        var o2 = new HostOrder { Id = 2, Text = line, At = 427f, State = "받음" }; b.Add(o2, cb);
        var o3 = new HostOrder { Id = 3, Text = line, At = 489f, State = "받음" }; b.Add(o3, cb);
        Program.Check(b.OpenAll().Count == 1 && b.Latest == o3 && o3.State == "받음", "D13: the same words again: one open instruction, the new one is the latest");
        Program.Check(o2.State == "밀려남" && b.EarlierOpen().Count == 0 && changes.Count == 1 && changes[0].StartsWith("#2 받음->밀려남") && changes[0].Contains("#3"), "D13: the earlier one closes as 밀려남, named in the change (an event for the report)");
        string fourZoneOrders = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", NowT = 500f, Unix = 1000L, Goal = new GoalFacts { NowT = 500f, Unix = 1000L, Orders = b }, Esc = x => x }).ReportJson;
        Program.Check(!fourZoneOrders.Contains("\"id\":2") && fourZoneOrders.Contains("\"id\":3"), "D13: host_orders no longer carries the repeat");

        // spaces and case do not make it a new request; other words do
        var c = new AIHostOrders();
        var p1 = new HostOrder { Id = 1, Text = "@Gemini  구리 10개 캐 와 ", State = "미룸" }; c.Add(p1, cb);
        var p2 = new HostOrder { Id = 2, Text = "@gemini 구리 10개 캐 와", State = "받음" }; c.Add(p2, cb);
        Program.Check(p1.State == "밀려남" && p2.State == "받음" && c.OpenAll().Count == 1, "D13: a put-off request said again: one open, fresh (받음)");
        var p3 = new HostOrder { Id = 3, Text = "@Gemini 구리 20개 캐 와", State = "받음" }; c.Add(p3, cb);
        Program.Check(p2.State == "받음" && c.OpenAll().Count == 2, "D13: different words stay two instructions");

        // a request being followed by a plan: the repeat takes its state and source, the plan still carries it
        var d = new AIHostOrders();
        var f1 = new HostOrder { Id = 1, Text = "@Gemini 구리 곡괭이 만들어 줘", State = "따름", Source = "llm:gemini#4", Note = "제련부터" }; d.Add(f1, cb);
        var f2 = new HostOrder { Id = 2, Text = "@Gemini 구리 곡괭이 만들어 줘", State = "받음" }; d.Add(f2, cb);
        Program.Check(f2.State == "따름" && f2.Source == "llm:gemini#4" && f1.State == "밀려남" && f1.Source == null && d.Carried("llm:gemini#4").Count == 1 && d.Carried("llm:gemini#4")[0] == f2, "D13: a followed request said again: the plan carries the repeat, one open");
        d.GoalEnded("llm:gemini#4", false, "막힘", cb);
        Program.Check(f2.State == "막힘" && f2.Open, "D13: the plan getting stuck reaches the repeat (막힘, open)");
        // a closed latest with the same words is not reopened; the new one simply is the latest
        var e = new AIHostOrders();
        var q1 = new HostOrder { Id = 1, Text = "@Gemini 뭐 해?", State = "답함" }; e.Add(q1, cb);
        var q2 = new HostOrder { Id = 2, Text = "@Gemini 뭐 해?", State = "받음" }; e.Add(q2, cb);
        Program.Check(q1.State == "답함" && e.Count == 1 && e.Latest == q2, "D13: a closed earlier one with the same words is only pruned");
        Program.Check(AIHostOrders.SameWords(null) == "" && AIHostOrders.SameWords(" A  b ") == "a b", "SameWords: empty, spaces folded, case ignored");
        // what was keyed by the earlier id goes to the repeat: the replaced callback, explicit limits, plan max_order
        var r = new AIHostOrders();
        var pairs = new List<string>();
        var k1 = new HostOrder { Id = 4, Text = "@Gemini 구리 10개까지만 캐 와", State = "따름", Source = "llm:gemini#6" }; r.Add(k1, cb, (w, n) => pairs.Add($"{w.Id}->{n.Id}"));
        var k2 = new HostOrder { Id = 7, Text = "@Gemini 구리 10개까지만 캐 와", State = "받음" }; r.Add(k2, cb, (w, n) => pairs.Add($"{w.Id}->{n.Id}"));
        Program.Check(pairs.Count == 1 && pairs[0] == "4->7", "D13: the planner hears which instruction the repeat replaced");
        var limits = new Dictionary<string, long> { { "4|CopperOre", 6 }, { "40|CopperOre", 1 }, { "5|TinOre", 2 } };
        AIHostOrders.RenameKeys(limits, 4, 7);
        Program.Check(limits.Count == 3 && limits["7|CopperOre"] == 6 && limits.ContainsKey("40|CopperOre") && limits.ContainsKey("5|TinOre") && !limits.ContainsKey("4|CopperOre"), "D13: the explicit limit's count moves to the repeat's id (other ids, 40 included, stay)");
        var pq = new AIPlanQueue();
        pq.Set("llm:gemini#6", new List<PlanStep> { new PlanStep("gather", "CopperOre", 4, maxCount: 10, maxOrder: 4), new PlanStep("gather", "TinOre", 2, maxCount: 5, maxOrder: 5) });
        pq.RenameOrder(4, 7);
        Program.Check(pq.Current.MaxOrder == 7 && pq.Rest()[0].MaxOrder == 5, "D13: plan steps bound to the earlier instruction's limit follow the repeat");
    }

    // D14: the '생각하는 중' line came up to 7 times for one request (the old window held on frames with the same time).
    private static void ThinkingOnce()
    {
        // frames of one request as AIPlanner.Tick sees them: several frames share a time, some are long
        float[] waited = { 0.5f, 9.99f, 10.01f, 10.01f, 10.01f, 10.01f, 10.02f, 10.02f, 10.04f, 10.3f, 25f, 120f };
        bool told = false; int lines = 0;
        foreach (float w in waited) if (AIPlanRules.ThinkingNotice(w, told)) { told = true; lines++; }
        Program.Check(lines == 1, $"D14: one request, one '생각하는 중' line ({lines})");
        Program.Check(!AIPlanRules.ThinkingNotice(9.9f, false), "D14: not before 10 s");
        Program.Check(AIPlanRules.ThinkingNotice(12.5f, false), "D14: a long frame past the old 10.05 s window still shows it once");
        // the next request starts untold (AIPlanner.Report resets the flag)
        told = false; lines = 0;
        foreach (float w in new[] { 3f, 10.5f, 10.5f, 11f }) if (AIPlanRules.ThinkingNotice(w, told)) { told = true; lines++; }
        Program.Check(lines == 1, "D14: the next request gets its own one line");
    }

    // D9: 1차-3 — after the down CopperOre 16, Slime 2, GlowingTulipSeed 1 were gone (slots 10+ moved into the grave, 0-9
    // kept); neither the report nor the choices said so. AIVitals counts the loss at the stand-up, the report carries it.
    private static void DownLossFacts()
    {
        var before = new Dictionary<string, int> { { "CopperOre", 20 }, { "Slime", 2 }, { "GlowingTulipSeed", 1 }, { "WoodMiningPick", 1 }, { "Wood", 5 } };
        var after = new Dictionary<string, int> { { "CopperOre", 4 }, { "WoodMiningPick", 1 }, { "Wood", 5 }, { "Torch", 1 } };
        var lost = AIDownLossRules.Lost(before, after);
        Program.Check(lost.Count == 3 && lost["CopperOre"] == 16 && lost["Slime"] == 2 && lost["GlowingTulipSeed"] == 1, "D9: the loss is the bag before minus the bag after (CopperOre 16, Slime 2, GlowingTulipSeed 1)");
        Program.Check(!lost.ContainsKey("Torch") && !lost.ContainsKey("Wood") && AIDownLossRules.Lost(null, after).Count == 0, "D9: gains and kept items are not losses; no bag before: nothing claimed");

        var list = new List<DownLoss>();
        var l = new DownLoss { Down = 3, At = 600f, X = 36, Z = -12, Items = lost, GraveFound = true, GraveX = 36, GraveZ = -12, GraveSeen = 605f };
        AIDownLossRules.Add(list, l);
        string j = AIDownLossRules.Json(list, 650f, x => x);
        Program.Check(j.StartsWith("[{\"down\":3,\"ago_s\":50,\"fell_at\":\"tile:36,-12\",\"items\":{\"CopperOre\":16,\"GlowingTulipSeed\":1,\"Slime\":2},") && j.Contains("\"grave\":{\"at\":\"tile:36,-12\",\"seen_ago_s\":45,\"state\":\"남아 있음"), $"D9: the report field: items, the grave tile, last seen ({j})");
        Program.Check(ReportEsc(j), "D9: the field is valid JSON");
        // 검수 작은 것 7: grave.at and fell_at are place identifiers the where of recover_grave / goto takes as they are
        Program.Check(AIPlaces.Parse("tile:36,-12", out var gat, out _) && gat.HasTile && gat.X == 36 && gat.Y == -12 && AIGraveRules.WhereForm("tile:36,-12") == null
            && !AIPlaces.Parse("36,-12", out _, out _),
            "D9 (검수 작은 것 7): grave.at / fell_at 'tile:x,y' is accepted as a where (the old bare 'x,y' was refused)");
        string brief = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        Program.Check(brief.Contains("fell_at tile:x,y") && brief.Contains("grave: at tile:x,y") && brief.Contains("grave.at·fell_at은 where에 그대로 사용"),
            "D9 (검수 작은 것 7): the brief says both are tile:x,y and usable as where");
        l.GraveSeen = -1f;
        Program.Check(AIDownLossRules.Json(list, 650f, x => x).Contains("\"seen_ago_s\":null"), "D9: not seen since standing up: seen_ago_s null");
        var noGrave = new DownLoss { Down = 4, At = 700f, X = 1, Z = 2, Items = new Dictionary<string, int> { { "Wood", 3 } } };
        AIDownLossRules.Add(list, noGrave);
        Program.Check(AIDownLossRules.Json(list, 710f, x => x).Contains("\"grave\":null"), "D9: a grave not found is null, the loss is still told");
        AIDownLossRules.Add(list, new DownLoss { Down = 5, At = 800f });
        Program.Check(list.Count == 2, "D9: a down that lost nothing and left no grave (casual mode) adds nothing");
        Program.Check(AIDownLossRules.Json(new List<DownLoss>(), 0f, x => x) == "[]", "D9: nothing lost: []");

        // the grave picked up (or gone): told for a while, then dropped
        l.Gone = true; l.GoneAt = 900f;
        Program.Check(AIDownLossRules.Json(list, 905f, x => x).Contains("없어짐"), "D9: a grave no longer there is told as 없어짐");
        AIDownLossRules.Prune(list, 905f);
        Program.Check(list.Count == 2, "D9: still told right after");
        AIDownLossRules.Prune(list, 900f + AIDownLossRules.GoneShownFor + 1f);
        Program.Check(list.Count == 1 && list[0] == noGrave, "D9: dropped after a while");
        for (int i = 0; i < 10; i++) AIDownLossRules.Add(list, new DownLoss { Down = 10 + i, Items = new Dictionary<string, int> { { "Wood", 1 } } });
        Program.Check(list.Count == AIDownLossRules.Keep && list[list.Count - 1].Down == 19, "D9: only the latest few are kept");
    }

    private static bool ReportEsc(string json)
    {
        try { return ExpJson.Parse("{\"x\":" + json + "}") != null; } catch { return false; }
    }
}
