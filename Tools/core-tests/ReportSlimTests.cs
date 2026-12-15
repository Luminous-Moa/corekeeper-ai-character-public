// 보고 줄이기 M1 (2026-11-16, work/2026-11/2026-11-16-보고줄이기-M1B3): the slim report's rules part by part (Core/AIReportSlim,
// AIPlaces.Pick slim, ExpReport.Build slim, AIChatLog / AIFightLog ReportJsonSlim) — caps, the recent part, the lines kept past
// it and the "N개 더 있음" count lines — and that each part's old call gives what it gave (the off path; the bytes against the
// base commit are compared by work/…/2026-11-16-보고줄이기-M1B3/offcheck, impl.md).
using System;
using System.Collections.Generic;
using System.Linq;

public static class ReportSlimTests
{
    static PlaceLine P(string group, string sub, float dist, string text) => new PlaceLine { Group = group, Sub = sub, Dist = dist, Text = text };

    public static void Run()
    {
        Places();
        Experience();
        Chat();
        Fights();
        Downs();
        Expedition();
        Pins();
        string slimWake = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Slim = true, Unix = 1000L, Esc = s => s }).ReportJson;
        Program.Check(slimWake.Contains("\"wake\":{\"trigger\":\"periodic\",\"slim\":true") && AIReportSlim.More(3, "싸움") == "(싸움 3개 더 있음 — 기억 검색으로)", "wake.slim and the count line's words");
        Program.Check(AIReportSlim.SwitchOn(true, false, false) && !AIReportSlim.SwitchOn(true, false, true) && !AIReportSlim.SwitchOn(true, true, true) && AIReportSlim.SwitchOn(false, true, false) && !AIReportSlim.SwitchOn(false, false, false), "switch: on by default, reportslim.off wins, reportslim.on turns it on");
    }

    static void Places()
    {
        var lines = new List<PlaceLine>
        {
            P("fixed", null, -3, "base 본 기지"), P("fixed", null, -2, "core 코어 (0,0), 50칸"),
            P("mine", "chest", 300, "chest:WoodenChest@300,0 내가 놓은 상자, 300칸"), P("other", "station", 250, "station:Furnace@250,0 제작대, 250칸"),
            P("other", "pot", 400, "pot:CookingPot@400,0 요리 솥, 400칸"),
        };
        for (int i = 0; i < 10; i++) lines.Add(P("ore", "CopperOre", 10 + i, $"ore:CopperOre@{10 + i},0 광석 벽, {10 + i}칸"));
        for (int i = 0; i < 4; i++) lines.Add(P("ore", "TinOre", 30 + i, $"ore:TinOre@{30 + i},0 광석 벽, {30 + i}칸"));
        for (int i = 0; i < 8; i++) lines.Add(P("ore", "IronOre", 5 + i, $"ore:IronOre@{5 + i},0 광석 벽, {5 + i}칸"));
        for (int i = 0; i < 5; i++) lines.Add(P("water", null, 40 - i, $"water:{40 - i},0 아는 물, {40 - i}칸"));
        var off = AIPlaces.Pick(lines, out var moreOff);
        Program.Check(off.Count == lines.Count && moreOff.Count == 0 && AIPlaces.Pick(lines, out _, slim: false).SequenceEqual(off), "places off: every line as before, nothing counted");
        var s = AIPlaces.Pick(lines, out var more, slim: true);
        Program.Check(s.Contains("base 본 기지") && s.Contains("core 코어 (0,0), 50칸") && s.Any(x => x.StartsWith("chest:")) && s.Any(x => x.StartsWith("station:")) && s.Any(x => x.StartsWith("pot:")), "places slim: fixed, chest, station and pot lines stay however far");
        int Ore(string k) => s.Count(x => x.StartsWith("ore:" + k + "@"));
        Program.Check(Ore("CopperOre") == 6 && Ore("IronOre") == 6 && Ore("TinOre") == 4, $"places slim: the nearest 6 of each ore kind (Copper {Ore("CopperOre")}, Iron {Ore("IronOre")}, Tin {Ore("TinOre")})");
        Program.Check(s.Contains("ore:CopperOre@15,0 광석 벽, 15칸") && !s.Contains("ore:CopperOre@16,0 광석 벽, 16칸"), "places slim: an ore kind keeps its nearest, not its first");
        Program.Check(s.Count(x => x.StartsWith("water:")) == 3 && s.Contains("water:36,0 아는 물, 36칸") && !s.Contains("water:39,0 아는 물, 39칸"), "places slim: the nearest 3 water tiles");
        var tail = s.Skip(s.Count - 3).ToList();
        Program.Check(tail.SequenceEqual(new[] { "(ore:IronOre 8곳 중 가까운 6곳만 실음 — 나머지는 기억 검색으로)", "(ore:CopperOre 10곳 중 가까운 6곳만 실음 — 나머지는 기억 검색으로)", "(아는 물 5칸 중 가까운 3칸만 실음 — 나머지는 기억 검색으로)" }),
            $"places slim: one count line per cut kind at the end, nearest kind first, none for a kind kept whole: {string.Join(" | ", tail)}");
        Program.Check(s.Count == 5 + 16 + 3 + 3 && more.TryGetValue("ore", out int mo) && mo == 6 && more.TryGetValue("water", out int mw) && mw == 2, "places slim: places_more counts what went, by group as before");
    }

    static ExpRun Row(int n, string key, string outcome, double play1, int downs = 0, string cls = "")
        => new ExpRun { run = "r" + n, key = key, kind = key.Split(':')[0], item = key.Contains(":") ? key.Split(':')[1] : "", outcome = outcome, cls = cls, play0 = play1 - 30, play1 = play1, secs = 30, ev1 = n, downs = downs, count = 1, got = 1 };

    static List<string> Arr(string json, string field)
    {
        var d = ExpJson.Parse(json) as Dictionary<string, object>;
        var a = d != null && d.TryGetValue(field, out var v) ? v as List<object> : null;
        return a == null ? null : a.Select(x => x is string str ? str : ExpJson.GetS(x as Dictionary<string, object>, "key")).ToList();
    }

    static int fullRec0(string full) => Arr(full, "recent").Count(x => x.Contains("craft:WoodenTable"));

    static void Experience()
    {
        var now = new ExpCond { toolLv = 1, weaponLv = 1, armorLv = 1, hpMax = 100, area = "Slime", cell = "0,0", seen = 10 };
        // 30 ended goals 5 play minutes apart; the goal now (craft:WoodenTable) last ran long ago (rows 0..3)
        var book = new ExpBook();
        double t = 100000;
        for (int i = 0; i < 30; i++) book.Add(Row(i, i < 4 ? "craft:WoodenTable" : $"gather:Item{i % 7}", "completed", t + i * 300));
        double playNow = t + 29 * 300 + 60;
        string full = ExpReport.Build(book, now, playNow, "craft:WoodenTable", new[] { "craft:WoodenTable" });
        Program.Check(full == ExpReport.Build(book, now, playNow, "craft:WoodenTable", new[] { "craft:WoodenTable" }, null, null, null, null) && Arr(full, "recent").Count == 30, "experience off: every ended goal as before");
        string s = ExpReport.Build(book, now, playNow, "craft:WoodenTable", new[] { "craft:WoodenTable" }, slim: new ExpSlim());
        var rec = Arr(s, "recent");
        Program.Check(rec.Count == 12 + 3 + 1 && rec.Last() == "(끝난 목표 15개 더 있음 — 기억 검색으로)", $"experience slim recent: the last 12 + the goal now's last 3 + one count line ({rec.Count}: {rec.Last()})");
        Program.Check(rec.Count(x => x.Contains("craft:WoodenTable")) == 3 && fullRec0(full) == 4, "experience slim recent: the goal now's last 3 runs stay though old (of its 4)");
        var fullRec = Arr(full, "recent");
        Program.Check(rec.Take(rec.Count - 1).All(x => fullRec.Contains(x)) && rec.Take(12).SequenceEqual(fullRec.Take(12)), "experience slim recent: kept lines are the old lines, newest first");
        // the play-time rule: 40 goals a minute apart, all within 20 play minutes but the oldest
        var b2 = new ExpBook();
        for (int i = 0; i < 40; i++) b2.Add(Row(i, "gather:Wood", "completed", t + i * 60));
        var r2 = Arr(ExpReport.Build(b2, now, t + 39 * 60, "", null, slim: new ExpSlim()), "recent");
        Program.Check(r2.Count == 21 + 1 && r2.Last() == "(끝난 목표 19개 더 있음 — 기억 검색으로)", $"experience slim recent: everything ended within 20 play minutes stays ({r2.Count - 1})");
        var r3 = Arr(ExpReport.Build(b2, now, t + 39 * 60 + 100000, "", null, slim: new ExpSlim()), "recent");
        Program.Check(r3.Count == 13, "experience slim recent: nothing recent: the last 12 + the count line");
        // by_goal: the goal now (1), two blocked within 3 play hours (4), 20 completed keys (6), a plan key among them
        var b3 = new ExpBook();
        int n = 0;
        for (int i = 0; i < 20; i++) b3.Add(Row(n++, $"gather:Old{i}", "completed", t + i));
        b3.Add(Row(n++, "gather:Hot", "blocked", t + 5000, cls: "no_source"));
        b3.Add(Row(n++, "gather:Hurt", "completed", t + 5100, downs: 1));
        b3.Add(Row(n++, "craft:Now", "completed", t + 5200));
        double pn = t + 5300;
        var cand = new List<string> { "craft:Now" };
        for (int i = 0; i < 20; i++) cand.Add($"gather:Old{i}");
        var keysOff = ExpReport.PickKeys(b3, "craft:Now", cand, pn, now, null, null);
        Program.Check(keysOff.SequenceEqual(ExpReport.PickKeys(b3, "craft:Now", cand, pn, now, null, null, out int urg)) && urg == 3 && keysOff.Count == 23, $"PickKeys: the same keys with the count of 1–4 ({urg})");
        var bg = Arr(ExpReport.Build(b3, now, pn, "craft:Now", cand, slim: new ExpSlim { PinKeys = new[] { "gather:Old7", "gather:None", "craft:Now" } }), "by_goal");
        Program.Check(bg.SequenceEqual(new[] { "craft:Now", "gather:Hurt", "gather:Hot", "gather:Old7", "(목표 키 19개 더 있음 — 기억 검색으로)" }), $"experience slim by_goal: 1–4 + the plan key, the rest counted: {string.Join(" | ", bg)}");
        var bgOff = Arr(ExpReport.Build(b3, now, pn, "craft:Now", cand), "by_goal");
        Program.Check(bgOff.Count == 23 && !bgOff.Any(x => x.StartsWith("(")), "experience off by_goal: every key, no count line");
        // the cap: 30 keys blocked within 3 hours
        var b4 = new ExpBook();
        for (int i = 0; i < 30; i++) b4.Add(Row(i, $"gather:B{i}", "blocked", t + i, cls: "no_source"));
        var bg4 = Arr(ExpReport.Build(b4, now, t + 100, "", null, slim: new ExpSlim { PinKeys = new[] { "gather:B0" } }), "by_goal");
        Program.Check(bg4.Count == 24 + 1 + 1 && bg4[24] == "gather:B0" && bg4.Last() == "(목표 키 5개 더 있음 — 기억 검색으로)", $"experience slim by_goal: at most 24 of 1–4, and (검수 G3) the plan / extra keys past that cap ({string.Join(" | ", bg4.Skip(23))})");
        var d = ExpJson.Parse(s) as Dictionary<string, object>;
        Program.Check(d != null && d.ContainsKey("now") && d.ContainsKey("play_hours") && d["goal_runs"] is double gr && gr == 30 && d.ContainsKey("running"), "experience slim: now, play_hours, goal_runs (all runs) and running stay");
    }

    static void Chat()
    {
        var log = new AIChatLog();
        // 30 lines a minute apart (now = 3000): host lines to claude, to gpt, members' say
        for (int i = 1; i <= 30; i++)
        {
            float at = 3000 - (31 - i) * 100;   // line 1 at 0, line 30 at 2900
            if (i % 3 == 0) log.Add(at, "host", "Luminous", new List<string> { "claude" }, false, $"@클로드 일 {i}");
            else if (i % 3 == 1) log.Add(at, "host", "Luminous", new List<string> { "gpt" }, false, $"@지피티 일 {i}");
            else log.Add(at, i % 2 == 0 ? "gpt" : "claude", i % 2 == 0 ? "ChatGPT" : "Claude", null, false, $"말 {i}");
        }
        Func<string, string> esc = x => x.Replace("\"", "\\\"");
        Func<string, string> name = id => id;
        string full = log.ReportJson(3000, "claude", 26, esc, name);
        string s = log.ReportJsonSlim(3000, "claude", 26, esc, name, new[] { 4 }, out int chatMore);
        var fa = ExpJson.Parse(full) as List<object>; var sa = ExpJson.Parse(s) as List<object>;
        Program.Check(fa != null && fa.Count == 30 && sa != null, "chat: both forms are JSON arrays");
        var texts = sa.Select(x => ExpJson.GetS(x as Dictionary<string, object>, "text")).ToList();
        // kept: 21..30 (last 10), host to claude and claude's own say within 1800 s (at >= 1200: lines 13..20), pin 4
        var want = new List<string> { "@지피티 일 4" };
        for (int i = 13; i <= 20; i++) if (i % 3 == 0) want.Add($"@클로드 일 {i}"); else if (i % 3 == 2 && i % 2 == 1) want.Add($"말 {i}");
        for (int i = 21; i <= 30; i++) want.Add(i % 3 == 0 ? $"@클로드 일 {i}" : i % 3 == 1 ? $"@지피티 일 {i}" : $"말 {i}");
        Program.Check(texts.SequenceEqual(want), $"chat slim: the last 10, host lines to me and my own say within 30 min, the open order's line, oldest first: {string.Join(" | ", texts)}");
        Program.Check(chatMore == 30 - want.Count && sa.All(x => x is Dictionary<string, object>) && ExpJson.GetS(sa.Last() as Dictionary<string, object>, "text") == "@클로드 일 30", $"chat slim (검수 K1): only real lines, the last one the latest; the count beside it ({chatMore})");
        string body = s.Substring(1, s.Length - 2);
        var parts = body.Split(new[] { "},{" }, StringSplitOptions.None);
        bool same = parts.Length == want.Count;
        for (int i = 0; i < parts.Length; i++) { string p = (i == 0 ? "" : "{") + parts[i] + (i < parts.Length - 1 ? "}" : ""); if (!full.Contains(p)) same = false; }
        Program.Check(same, "chat slim: every kept line is written as the full chat writes it");
        // new lines older than the last 10 stay (including my own new say without the "new" flag)
        string s2 = log.ReportJsonSlim(3000, "claude", 5, esc, name, null, out _);
        var d2 = (ExpJson.Parse(s2) as List<object>).OfType<Dictionary<string, object>>().ToList();
        var t2 = d2.Select(x => ExpJson.GetS(x, "text")).ToList();
        var own11 = d2.FirstOrDefault(x => ExpJson.GetS(x, "text") == "말 11");
        var other8 = d2.FirstOrDefault(x => ExpJson.GetS(x, "text") == "말 8");
        Program.Check(t2.Contains("@지피티 일 7") && !t2.Contains("말 5") && t2.Contains("말 8") && t2.Contains("말 11") && t2.Contains("@지피티 일 10")
            && own11 != null && !own11.ContainsKey("new") && other8 != null && other8.ContainsKey("new"),
            "chat slim: new lines stay (another member's, host's, and my own say pushed past last 10), while my own say carries no new flag");
        // self say pushed outside last 10 and even past SlimHostSec stays when seq > seenSeq, without "new":true
        var selfLog = new AIChatLog();
        selfLog.Add(10f, "claude", "Claude", null, false, "내 옛말");
        for (int i = 0; i < 12; i++) selfLog.Add(2000f + i, "gpt", "ChatGPT", null, false, "남의 말 " + i);
        string selfSlim = selfLog.ReportJsonSlim(2100f, "claude", 0, esc, name, null, out _);
        Program.Check(selfSlim.Contains("\"내 옛말\"") && !selfSlim.Contains("\"new\":true,\"text\":\"내 옛말\""),
            "chat slim: own say pushed outside last 10 is preserved after seenSeq without marking new");
        Program.Check(log.ReportJsonSlim(3000, "grok", 0, esc, name, null, out int gm) == log.ReportJson(3000, "grok", 0, esc, name) && gm == 0, "chat slim: every line new to me: the full chat, nothing counted");
        var orderSeqOrders = new[] { new HostOrder { ChatSeq = 3, Line = "chat#3" }, new HostOrder { ChatSeq = 0, Line = "cmd#2" }, new HostOrder { ChatSeq = 0, Line = "" }, new HostOrder { ChatSeq = 12, Line = "chat#12" } };
        var pinnedSeqs = new List<int>();
        for (int i = 0; i < orderSeqOrders.Length; i++) if (orderSeqOrders[i].ChatSeq > 0) pinnedSeqs.Add(orderSeqOrders[i].ChatSeq);
        Program.Check(pinnedSeqs.SequenceEqual(new[] { 3, 12 }) && HostOrder.CopyOf(orderSeqOrders[3]).ChatSeq == 12, "chat: open orders expose ChatSeq directly without Line parsing");
        var small = new AIChatLog(); small.Add(10, "host", "Luminous", new List<string> { "claude" }, false, "@클로드 안녕");
        Program.Check(small.ReportJsonSlim(20, "claude", 0, esc, name, null, out _) == small.ReportJson(20, "claude", 0, esc, name), "chat slim: a short chat is the full chat");
    }

    static void Fights()
    {
        var fl = new AIFightLog();
        for (int i = 0; i < 10; i++) fl.Add(new FightRecord { At = 10000 - (10 - i) * 120, Enemies = new Dictionary<string, int> { { "Slime", 1 } }, Secs = 5, EndHp = 50, MaxHp = 100 });
        Func<string, string> esc = x => x;
        string full = fl.ReportJson(10000, esc), s = fl.ReportJsonSlim(10000, esc, out int fm);
        var fa = ExpJson.Parse(full) as List<object>; var sa = ExpJson.Parse(s) as List<object>;
        // ended 1200..120 s ago: within 600 s are the last 5 (600, 480, 360, 240, 120)
        Program.Check(fa.Count == 10 && sa.Count == 5 && sa.SequenceEqual(fa.Skip(5)) && fm == 5, $"fights slim: the last 4 and those ended within 10 min; the count beside the list ({sa.Count}, more {fm})");
        Program.Check((string)sa.Last() == (string)fa.Last() && ((string)sa.Last()).StartsWith("120초 전 끝"), "fights slim (검수 K1): the last element is the latest fight, not a count line");
        string s2 = fl.ReportJsonSlim(20000, esc, out int fm2);
        Program.Check((ExpJson.Parse(s2) as List<object>).Count == 4 && fm2 == 6 && s2.Contains("이 월드 전적: Slime 싸움 10번"), "fights slim: nothing recent: the last 4, 6 counted; each line keeps the world tally");
        var one = new AIFightLog(); one.Add(new FightRecord { At = 1, Enemies = new Dictionary<string, int> { { "Slime", 1 } } });
        Program.Check(one.ReportJsonSlim(5000, esc, out int fm3) == one.ReportJson(5000, esc) && fm3 == 0, "fights slim: few fights: the full list");
    }

    static void Downs()
    {
        var now = new DateTime(2026, 11, 16, 12, 0, 0);
        string L(int minAgo) => $"{now.AddMinutes(-minAgo):yyyy-MM-dd HH:mm:ss} (1.0,2.0) 원인 {minAgo}";
        string A(int minAgo, double x, double y) => $"{now.AddMinutes(-minAgo):yyyy-MM-dd HH:mm:ss} ({x:F1},{y:F1}) 원인 {minAgo}";
        List<DownEntry> E(IEnumerable<string> ls) => ls.Select(AIDownLog.ParseReportLine).ToList();
        var lines = new List<string> { A(300, 90, 90), A(29, 1, 2), A(20, 1, 2), A(10, 50, 2), A(5, 50, 2), A(1, 50, 2) };
        var s = AIReportSlim.Downs(E(lines), now, out int dm).Select(x => x.ReportLine).ToList();
        Program.Check(s.SequenceEqual(lines.Skip(1)) && dm == 1, $"downs slim: the last 3 and those within 30 min; the count beside the list: {string.Join(" | ", s)} (more {dm})");
        Program.Check(s.Last() == lines.Last(), "downs slim (검수 K1): the last element is the latest down");
        var old = new List<string> { A(1500, 0, 0), A(1400, 0, 0), A(300, 30, 0), A(200, 60, 0), A(100, 90, 0) };
        Program.Check(AIReportSlim.Downs(E(old), now, out int om).Select(x => x.ReportLine).SequenceEqual(old.Skip(2)) && om == 2, "downs slim: nothing within 30 min, the others far: the last 3, 2 counted");
        Program.Check(AIReportSlim.Downs(E(new[] { L(100), "깨진 줄" }), now, out int bm).Select(x => x.ReportLine).SequenceEqual(new[] { L(100), "깨진 줄" }) && bm == 0 && AIReportSlim.Downs(new List<DownEntry>(), now, out _).Count == 0, "downs slim: few lines as they are");
        // 검수 K2 (the reviewer's probe): six downs at one place 9:00..11:10 → all six stay (the latest down's place, 6 tiles, 24 h)
        string D(int h, int m, double x = 10, double y = 20) => $"2026-11-16 {h:00}:{m:00}:00 ({x:F1},{y:F1}) enemy:Caveling";
        var six = new List<string> { D(9, 0), D(9, 30), D(10, 0), D(10, 30), D(11, 0), D(11, 10) };
        Program.Check(AIReportSlim.Downs(E(six), new DateTime(2026, 11, 16, 12, 0, 0), out int sm).Select(x => x.ReportLine).SequenceEqual(six) && sm == 0, "downs slim (검수 K2): the downs around the latest one (6 tiles, 24 h before it) all stay — the bridge's repeated-down count is the same");
        var mix = new List<string> { D(2, 0, 10, 20), D(9, 0, 30, 20), D(9, 30, 14, 23), D(10, 0, 17, 20), D(10, 30, 90, 90), D(11, 0, 90, 90), D(11, 10, 10, 20) };
        var mk = AIReportSlim.Downs(E(mix), new DateTime(2026, 11, 17, 3, 0, 0), out int mm).Select(x => x.ReportLine).ToList();
        Program.Check(mk.SequenceEqual(new[] { mix[0], mix[2], mix[4], mix[5], mix[6] }) && mm == 2, $"downs slim (검수 K2): within 6 tiles (5 yes, 7 no) and 24 h before the latest; another place no: {string.Join(" | ", mk)}");
    }

    static List<string> ExpNear(ExpeditionObsFact obs, bool slim)
    {
        string json = "{" + AIReportObs.ExpeditionField(obs, slim, s => s).TrimEnd(',') + "}";
        var root = ExpJson.Parse(json) as Dictionary<string, object>;
        var exp = root["expedition_observation"] as Dictionary<string, object>;
        var arr = exp["near"] as List<object>;
        return arr.Select(x => x as string).ToList();
    }

    static void Expedition()
    {
        // Priority items keep all kinds with representative coordinates; slim caps non-priority kinds to NearNormalKindCap (6)
        // with terrain walls sorted after non-wall resources, and appends ExpSlim.More(omitted, "관측 대상").
        var entries = new List<ExpeditionNearEntry>
        {
            new ExpeditionNearEntry("CopperOre", "", 13, 0, 33.5, isPriority: true, isTerrainWall: false),
            new ExpeditionNearEntry("CopperOre", "", 14, 0, 35.0, isPriority: true, isTerrainWall: false),
        };
        for (int i = 0; i < 8; i++)
        {
            entries.Add(new ExpeditionNearEntry($"Plant{i}", "", i, 1, 2.0 + i, isPriority: false, isTerrainWall: false));
            entries.Add(new ExpeditionNearEntry($"Plant{i}", "", i, 2, 3.0 + i, isPriority: false, isTerrainWall: false));
        }
        entries.Add(new ExpeditionNearEntry("WallDirtBlock", "", 0, 0, 1.0, isPriority: false, isTerrainWall: true));
        entries.Add(new ExpeditionNearEntry("WallDirtBlock", "", 1, 0, 1.5, isPriority: false, isTerrainWall: true));

        var obs = new ExpeditionObsFact("1,2", 1000, entries, Array.Empty<ExpeditionLimitFact>());
        var slimNear = ExpNear(obs, slim: true);
        Program.Check(slimNear.Count == 1 + AIReportObs.NearNormalKindCap + 1
            && slimNear[0] == "CopperOre 2곳(최소 34칸, 대표 13,0)"
            && slimNear[1] == "Plant0 2곳(최소 2칸)"
            && slimNear[6] == "Plant5 2곳(최소 7칸)"
            && slimNear[7] == ExpSlim.More(6, "관측 대상"),
            $"expedition slim structured near: priority first with rep tile, 6 normal kinds, omitted count (Plant6 2 + Plant7 2 + WallDirtBlock 2 = 6): {string.Join(" | ", slimNear)}");

        var fullNear = ExpNear(obs, slim: false);
        Program.Check(fullNear.Count == 10
            && fullNear[0] == "CopperOre 2곳(최소 34칸, 대표 13,0)"
            && fullNear[8] == "Plant7 2곳(최소 9칸)"
            && fullNear[9] == "WallDirtBlock 2곳(최소 1칸)"
            && !fullNear.Any(x => x.Contains("더 있음")),
            $"expedition full structured near: all 10 groups kept, terrain wall after non-wall resources: {string.Join(" | ", fullNear)}");

        // Priority terrain wall stays in priority tier; no omitted marker when normal kinds <= 6
        var smallObs = new ExpeditionObsFact("1,2", 1000, new[]
        {
            new ExpeditionNearEntry("WallDirtBlock", "", 5, 9, 50.5, isPriority: true, isTerrainWall: true),
            new ExpeditionNearEntry("Wood", "root", 2, 0, 3.0, isPriority: false, isTerrainWall: false),
            new ExpeditionNearEntry("TinOre", "pickup", 4, 0, 4.0, isPriority: false, isTerrainWall: false),
        }, Array.Empty<ExpeditionLimitFact>());
        var smallSlim = ExpNear(smallObs, slim: true);
        Program.Check(smallSlim.SequenceEqual(new[] { "WallDirtBlock 1곳(최소 50칸, 대표 5,9)", "Wood(큰 뿌리) 1곳(최소 3칸)", "TinOre(바닥) 1곳(최소 4칸)" }),
            $"expedition slim short: priority wall kept first, root/pickup labels intact, no More line: {string.Join(" | ", smallSlim)}");

        var emptySlim = ExpNear(ExpeditionObsFact.Empty, slim: true);
        Program.Check(emptySlim.Count == 0, "expedition slim empty: empty near array");
    }

    static void Pins()
    {
        var k = AIReportSlim.PinKeys(new[] { ("gather", "CopperOre"), ("craft", "CopperBar"), ("explore", (string)null), ("nope", "X"), ("gather", "CopperOre") }, new[] { "TinOre", "" });
        Program.Check(k.SequenceEqual(new[] { "gather:CopperOre", "craft:CopperBar", "explore", "gather:TinOre", "craft:TinOre" }), $"pin keys: the plan's steps and the extra items (gather and craft), each once: {string.Join(", ", k)}");
        var km = AIReportSlim.PinKeys(new[] { ("explore", (string)null, "dig"), ("explore", (string)null, (string)null), ("gather", "Wood", (string)null) }, null);
        Program.Check(km.SequenceEqual(new[] { "explore:dig", "explore", "gather:Wood" }), $"pin keys with mode: explore+dig maps to explore:dig: {string.Join(", ", km)}");
        Program.Check(AIReportSlim.PinKeys((IEnumerable<(string, string)>)null, null).Count == 0 && AIReportSlim.PinKeys((IEnumerable<(string, string, string)>)null, null).Count == 0, "pin keys: none");
    }
}
