// 첫채집 (2026-11-27; design work/2026-11/2026-11-27-첫채집-설계.md, review 2026-11-27-첫채집-검수.md): the rules of the two rare find
// groups in Assets/AIPlayerSpike/Scripts/Core/AIRareFinds.cs — PickFarm (gathered by the AI with a pick or bare hands) and TellOnly
// (the host keeps them; the AI does not choose to break them on its own and tells where it first saw one) — run as behaviour:
// the breakables scan as it is with the groups filled (BrkScene.FirstPickScene: gate, learned-drop narrowing, the ore boulder note),
// the told-once state (told only when sent for sure, owed when dropped, near ones of a kind once), the per-member keys mirroring the
// report alert, the tick's steps (bundle window, fight, upper off, not watching), the fact words (no way of saying them) and the
// fixed lines (얻었어, 을/를). A few wiring checks for what only the game runs (the planner's Reset and settle, the hook, the pick hand).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Unity.Mathematics;

public static class FirstPickTests
{
    static void C(bool ok, string what) => Program.Check(ok, "FP " + what);

    // the game's numbers (game build 26332184: graph.json, facts 설치물-기지.json drops)
    static readonly Dictionary<string, int> GameIds = new Dictionary<string, int>
    {
        ["GiantMushroom"] = 5501, ["AncientFeather"] = 5616, ["SeaShell"] = 5837, ["ScarabWingcover"] = 5878, ["AmberBoulder"] = 5606, ["CrystalMeteorBoulder"] = 5879,
        ["GoldOreBoulder"] = 2203, ["ScarletOreBoulder"] = 2204, ["OctarineOreBoulder"] = 2205, ["GalaxiteOreBoulder"] = 2206, ["SolariteOreBoulder"] = 2207,
        ["PandoriumOreBoulder"] = 2209, ["ReluciteOreBoulder"] = 2218,
        ["GiantMushroom2"] = 5502, ["AmberLarva2"] = 5503, ["CrystalMeteorShard"] = 9909,   // what the three give when broken (custom loot)
    };
    static int? R(string n) => GameIds.TryGetValue(n, out int v) ? v : (int?)null;

    public static void Run()
    {
        Split(); Words(); Told(); Mute(); Keys(); Tick(); BrkScene.FirstPickScene.Run(); Wiring(); BridgeParity();
    }

    static void Split()
    {
        var pick = AIRareFinds.PickFarmNames; var tell = AIRareFinds.TellOnlyNames;
        C(pick.Length == 3 && tell.Length == 10 && !pick.Intersect(tell).Any() && pick.Concat(tell).OrderBy(x => x).SequenceEqual(AIRareFinds.Names.OrderBy(x => x)),
            "FP1 the 13 kinds = 3 picked by the AI + 10 kept for the host, none in both");
        C(new HashSet<string>(pick).SetEquals(new[] { "SeaShell", "ScarabWingcover", "AncientFeather" }), "FP1 the picked ones are the grind materials (sea shell, scarab wingcover, ancient feather)");
        C(tell.Contains("GiantMushroom") && tell.Contains("AmberBoulder") && tell.Contains("CrystalMeteorBoulder") && tell.Count(n => n.EndsWith("OreBoulder", StringComparison.Ordinal)) == 7, "FP1 the host keeps the giant mushroom, amber and crystal meteor boulders and the 7 ore boulders");
        C(AIRareFinds.KoNames.Length == AIRareFinds.Names.Length && AIRareFinds.Ko("SeaShell") == "조가비" && AIRareFinds.Ko("AmberBoulder") == "호박 애벌레 바위" && AIRareFinds.Ko("Nope") == "Nope", "FP1 Korean names in Names' order");
        var tellIds = AIRareFinds.IdsOf(tell, R); var pickIds = AIRareFinds.IdsOf(pick, n => n == "SeaShell" ? 0 : R(n));
        C(tellIds.Count == 10 && tellIds.Contains(5606) && !tellIds.Contains(5837) && pickIds.SetEquals(new[] { 5616, 5878 }), "FP2 ids from names; a name the game lacks (or None) left out");
        var gives = AIRareFinds.TellGives(R);
        C(gives.Count == 3 && gives[5501] == 5502 && gives[5606] == 5503 && gives[5879] == 9909 && !gives.ContainsKey(2203), "FP2 what a host-kept object gives by hand (game data: GiantMushroom2, AmberLarva2, CrystalMeteorShard; ore boulders: none — a drill's)");
        C(AIRareFinds.OreOf("GoldOreBoulder") == "GoldOre" && AIRareFinds.OreOf("ReluciteOreBoulder") == "ReluciteOre" && AIRareFinds.OreOf("AmberBoulder") == null && AIRareFinds.OreOf("GiantMushroom") == null,
            "FP2 the ore an ore boulder gives (its name without Boulder)");
        var also = AIRareFinds.TellAlso(n => n == "AmberLarva" ? 5607 : R(n));
        C(also.Count == 1 && also[5606] == 5607, "FP2 재검수 N2: the amber boulder is wanted by AmberLarva (5607) too");
        C(AIRareFinds.GiveKoOf("GiantMushroom2") == "거대 버섯" && AIRareFinds.GiveKoOf("AmberLarva2") == "호박 애벌레" && AIRareFinds.GiveKoOf("CrystalMeteorShard") == "크리스털 운석 조각" && AIRareFinds.GiveKoOf("Wood") == null,
            "FP2 재검수 N3: the Korean names of what the three give, for a localization without them");
    }

    static void Words()
    {
        C(AIRareFinds.FromBase(new int2(10, 0), false, int2.zero) == "코어에서 동쪽 10칸" && AIRareFinds.FromBase(new int2(0, -5), false, int2.zero) == "코어에서 남쪽 5칸"
            && AIRareFinds.FromBase(new int2(5, 25), true, new int2(5, 5)) == "기지(5,5)에서 북쪽 20칸" && AIRareFinds.FromBase(new int2(1, 0), false, int2.zero) == "코어 바로 곁",
            "FP3 where from the base (or the core): 8 directions, tiles");
        string seen = AIRareFinds.SeenFact("AmberBoulder", 5606, new int2(-45, 23), new int2(1, 1), false, int2.zero);
        string seen2 = AIRareFinds.SeenFact("GiantMushroom", 5501, new int2(-35, 27), new int2(2, 2), true, new int2(-30, 20));
        C(seen.StartsWith("호박 애벌레 바위 o:5606 tile:-45,23, 코어에서 북서쪽 51칸") && seen.EndsWith(" — 처음 봄", StringComparison.Ordinal) && !seen.Contains("호스트가 직접 캐도록") && !seen.Contains("1x1") && seen2.Contains("tile:-35,27 2x2, 기지(-30,20)에서 "),
            $"FP4 the first-seen fact: name, id, tile, size when bigger than 1, from the base, first-seen marker without rule tail [{seen} | {seen2}]");
        Func<string, string> ko = n => n == "AmberLarva2" ? "호박 애벌레" : n == "Wood" ? "나무" : null;
        string gain = AIRareFinds.GainText("AmberLarva2 +2, Wood -1, Torch +1", ko);
        C(gain == "호박 애벌레 2개, Torch 1개" && AIRareFinds.GainText("변화 없음", ko) == "" && AIRareFinds.GainText("Wood -3", ko) == "" && AIRareFinds.GainText(null, ko) == "",
            $"FP5 the bag's gains in Korean names (what went up; an unnamed item by its id; nothing up: empty) [{gain}]");
        string got = AIRareFinds.GotFact("AmberBoulder", 5606, new int2(-45, 23), AIRareFinds.GainText("AmberLarva2 +2", ko), false);
        string got0 = AIRareFinds.GotFact("AmberBoulder", 5606, new int2(-45, 23), "", true);
        C(got == "길을 뚫다가 호박 애벌레 바위 o:5606 tile:-45,23 부숨 — 얻은 것: 호박 애벌레 2개" && got0.Contains("가방 변화 없음") && got0.Contains("바닥에 새로 떨어진"),
            $"FP5 the dug-way fact: what, where, what it gave (or the bag full) [{got} | {got0}]");
        var all = new[] { seen, seen2, got, got0 };
        C(all.All(t => !Regex.IsMatch(t, "버렸|아쉽|말해|말투|처럼|예:")), "FP5 the facts carry no way of saying them (user: 말투 강제하지 말 것)");
        C(AIRareFinds.Eul("거대 버섯") == "거대 버섯을" && AIRareFinds.Eul("호박 애벌레 바위") == "호박 애벌레 바위를" && AIRareFinds.Eul("호박 애벌레 2개") == "호박 애벌레 2개를" && AIRareFinds.Eul("Torch") == "Torch을(를)",
            "FP6 을/를 by the last syllable (검수 사소 4)");
        string say = AIRareFinds.GotSay("GiantMushroom", new int2(-35, 27), AIRareFinds.GainText("GiantMushroom2 +1", n => n == "GiantMushroom2" ? "거대 버섯" : null), false);
        string say0 = AIRareFinds.GotSay("AmberBoulder", new int2(-45, 23), "", true), seenSay = AIRareFinds.SeenSay("GoldOreBoulder", new int2(51, -28), false, int2.zero);
        C(say == "길 뚫다가 거대 버섯을 부숴 거대 버섯 1개를 얻었어 (-35,27)." && say0.StartsWith("길 뚫다가 호박 애벌레 바위를 부쉈어 (-45,23)") && !say.Contains("버렸") && !say0.Contains("버렸") && seenSay.StartsWith("금광석 바위 봤어 (51,-28), 코어에서 "),
            $"FP6 the fixed lines with the upper LLM off: plain, '얻었어', the right particle [{say} | {say0}]");
        C(AIRareFinds.Bundle(new List<string>()) == null && AIRareFinds.Bundle(new[] { "a" }) == "a" && AIRareFinds.Bundle(new[] { "a", "b", "c" }) == "a / b / c"
            && AIRareFinds.Bundle(new[] { "1", "2", "3", "4", "5", "6", "7" }) == "1 / 2 / 3 / 4 / 5 / 외 2건", "FP7 several in the bundle window: one line, at most 5, the rest counted");
    }

    static void Told()
    {
        var t = new AIFindTold();
        var k1 = (5606, -45, 23);
        bool a = t.Begin(5606, new int2(-45, 23)), b = t.Begin(5606, new int2(-45, 23)), near = t.Begin(5606, new int2(-40, 20)), far = t.Begin(5606, new int2(-30, 23)), other = t.Begin(2203, new int2(-44, 23));
        C(a && !b && !near && far && other && t.Count == 0 && t.Telling(5606, new int2(-45, 23)),
            "FP8 one per place, near ones once (user: 개체마다, 가까운 건 묶기): the same place or one of its kind within 10 tiles is not taken again; 15 tiles away or another kind is");
        C(t.Done(new[] { k1 }, 100) && t.Told(5606, new int2(-45, 23)) && !t.Telling(5606, new int2(-45, 23)) && !t.Done(new[] { k1 }, 200) && !t.Begin(5606, new int2(-41, 25)),
            "FP8 told only when said for sure (검수 중요 3): Done turns the telling into told (the file is written then); a told place keeps its near ones quiet");
        t.Drop(new[] { (5606, -30, 23) });
        C(!t.Told(5606, new int2(-30, 23)) && t.Owed(5606, new int2(-30, 23)) && !t.Telling(5606, new int2(-30, 23)) && t.Begin(5606, new int2(-30, 23)) && !t.Owed(5606, new int2(-30, 23)),
            "FP8 dropped before told (Reset, the join's end): owed — taken again at its next sighting");
        t.Done(new[] { (5606, -30, 23), (2203, -44, 23) }, 300);
        var back = AIFindTold.Parse(t.ToJson());
        C(back.Count == 3 && back.Told(5606, new int2(-45, 23)) && back.Told(2203, new int2(-44, 23)) && !back.Begin(2203, new int2(-44, 25)), $"FP8 finds-told.json keeps the told (not the telling) [{t.ToJson()}]");
        C(AIFindTold.Parse(null).Count == 0 && AIFindTold.Parse("{broken").Count == 0 && AIFindTold.Parse("{\"told\":[1,2]}").Count == 0, "FP8 a missing or broken file is nothing told (never throws)");
    }

    // 실기 결함 후보 2 (K1:9731·9738·10334·11114): a held, goal-less member (it cannot report) sees a host-kept boulder first, the
    // watched member sees it after — told once, by the one that can; a member that later can tell takes what it left owed
    static void Mute()
    {
        var t = new AIFindTold(); var at = new int2(-74, 46);
        bool grok = AIRareFinds.TryTake(t, 5879, at, true, false);      // Grok: held, no goal — cannot tell
        bool gemini = AIRareFinds.TryTake(t, 5879, at, true, true);     // Gemini: watched — tells it
        bool again = AIRareFinds.TryTake(t, 5879, at, false, true);     // Grok again, now watched: Gemini holds it
        C(!grok && t.Owed(5879, at) == false && gemini && t.Telling(5879, at) && !again, "FP15 a member that cannot report does not hold the place; the one that can tells it, once");
        var u = new AIFindTold();
        bool mute = AIRareFinds.TryTake(u, 5606, at, true, false), stillMute = AIRareFinds.TryTake(u, 5606, at, false, false), later = AIRareFinds.TryTake(u, 5606, at, false, true);
        C(!mute && !stillMute && u.Owed(5606, at) == false && later && u.Telling(5606, at), "FP15 the same member, once it can tell, takes the place it saw while it could not (owed, not remembered as new)");
        u.Done(new[] { (5606, at.x, at.y) }, 1);
        C(!AIRareFinds.TryTake(new AIFindTold(), 2203, at, false, true) && !u.Owed(5606, at) && !AIRareFinds.TryTake(u, 5606, at, false, true), "FP15 a sighting not new and not owed is not taken; a told place is not taken again");
        C(!AIRareFinds.HoldRelease(true, false, 0, 100) && !AIRareFinds.HoldRelease(false, true, 0, 100) && !AIRareFinds.HoldRelease(false, false, -1, 100)
            && !AIRareFinds.HoldRelease(false, false, 50, 100) && AIRareFinds.HoldRelease(false, false, 40, 100), "FP15 the safety valve: words held 60 s with nobody watching (upper on) go back, owed again");
    }

    static void Keys()
    {
        var q = new FindAlertQueue { World = "w1" };
        var a = (5606, 1, 1); var b = (2203, 50, 50); var c = (5501, 90, 90);
        q.Stage(FindAlertEvent.CreateSeen(a.Item1, "AmberBoulder", a.Item2, a.Item3, 1, 1, false, 0, 0));
        q.FlushStagedToPending();
        q.Take();
        q.Stage(FindAlertEvent.CreateSeen(b.Item1, "GoldOreBoulder", b.Item2, b.Item3, 1, 1, false, 0, 0));
        q.FlushStagedToPending();
        q.Lost();
        bool lostBack = q.HasPending && !q.HasInFlight && q.TotalKeyCount == 2;
        q.Take();
        var told = q.Answered();
        C(lostBack && told.Count == 2 && told.Contains(a) && told.Contains(b) && q.TotalKeyCount == 0, "FP10 the keys ride with the report's alerts: a lost report gives them back, a taken one tells them all");
        q.Stage(FindAlertEvent.CreateSeen(c.Item1, "GiantMushroom", c.Item2, c.Item3, 1, 1, false, 0, 0));
        q.Stage(FindAlertEvent.CreateSeen(a.Item1, "AmberBoulder", a.Item2, a.Item3, 1, 1, false, 0, 0));
        var said = q.FlushStagedForSay(out _);
        q.Stage(FindAlertEvent.CreateSeen(b.Item1, "GoldOreBoulder", b.Item2, b.Item3, 1, 1, false, 0, 0));
        q.FlushStagedToPending();
        q.Take();
        q.Stage(FindAlertEvent.CreateSeen(c.Item1, "GiantMushroom", c.Item2, c.Item3, 1, 1, false, 0, 0));
        var dropped = q.ReleaseAll(out string prevWorld);
        C(said.Count == 2 && dropped.Count == 2 && prevWorld == "w1" && q.World == null && q.TotalKeyCount == 0, "FP10 the fixed line takes the queue; Reset drops every key on its way (queue, pending, flight)");
    }

    static void Tick()
    {
        var S = AIRareFinds.TellStep.Say; var Rp = AIRareFinds.TellStep.Report; var K = AIRareFinds.TellStep.Keep; var W = AIRareFinds.TellStep.Wait; var F = AIRareFinds.TellStep.Combat;
        C(AIRareFinds.Next(0, 0, 100, false, false, true) == AIRareFinds.TellStep.None && AIRareFinds.Next(1, 10, 12, false, false, true) == W && AIRareFinds.Next(5, 10, 12, false, false, true) == Rp
            && AIRareFinds.Next(1, 10, 15.5f, false, false, true) == Rp, "FP11 the bundle window: wait 5 s for more, or go at once with 5 waiting");
        C(AIRareFinds.Next(2, 0, 30, true, false, true) == F && AIRareFinds.Next(2, 0, 30, true, true, true) == F, "FP11 in a fight it waits for the end (the fixed line too)");
        C(AIRareFinds.Next(2, 0, 30, false, true, true) == S && AIRareFinds.Next(2, 0, 30, false, true, false) == S, "FP11 the upper LLM off: the fixed line");
        C(AIRareFinds.Next(2, 0, 30, false, false, false) == K, "FP11 nobody watching: kept for the next report (not dropped)");
    }

    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    static void Wiring()
    {
        C(Src("AIBrain.Candidates.cs").Contains("(c.kind != \"break\" || (c.pickHand ? canRoot : canBreak))") && Src("AIBrain.Candidates.Gather.cs").Contains("pickHand = AIRareKinds.PickFarm(b.id)"),
            "FP12 a picked find's break asks for the root hand (a pick or a free hand)");
        string bs = Src("AIBreakSkills.cs");
        C(Regex.IsMatch(bs, @"AIRareKinds\.PickFarm\(_id\)\)\s*\{[^}]*AIBody\.HandSlot\(server, player, true, out tool, out string pswap, wall: false\)"), "FP12 BreakSkill hits a picked find with a pick or bare hands (a melee weapon passes over it)");
        C(bs.Contains("if (OnRoute && AIRareKinds.TellOnly(_id))") && bs.Contains("AIPlanner.FindGot(_id, _findTileSet ? _findTile : AIBody.TileOf(_lastTp)") && bs.Contains("_findTile = AIRareFinds.BaseTile(")
            && Src("AITunnelSkill.cs").Contains("new BreakSkill(bk.e) { OnRoute = true }"), "FP12 a host-kept find broken on a dug way is told with what it gave, at its base tile (검수 사소 3)");
        string mem = Src("AIMemory.cs"), pl = Src("AIPlanner.cs");
        C(mem.Contains("AIRareFinds.Sighted?.Invoke((int)od.objectID, bt, size, isNew);") && mem.Contains("AIRareFinds.Sighted = (id, t, s, isNew) => AIPlanner.FindSeen("), "FP13 every sighting goes to the planner's tell");
        C(pl.Contains("if (!AIRareFinds.TryTake(told, (int)id, tile, isNew, Watching || AITestControl.UpperOff)) return;") && pl.Contains("var keys = s.FindAlert.FlushStagedForSay(out var sayBundle);")
            && pl.Contains("FindTold(S.FindAlert.Answered());") && pl.Contains("S.FindAlert.Lost();") && pl.Contains("internal static FindEventFacts TakeFindAlertEvents() => new FindEventFacts(S.FindAlert.Take());"),
            "FP13 told once a place, only when sent for sure: the taken report's keys (or the fixed line's), lost ones back");
        C(Regex.IsMatch(pl, @"S\.GearAlert\.Clear\(\); S\.SmeltAlert\.Clear\(\);\s*FindReset\(\);") && pl.Contains("var keys = s.FindAlert.ReleaseAll(out string prevWorld);")
            && pl.Contains("FindToldOf(prevWorld ?? AIPlayerSpikeMod.WorldId).Drop(keys);"), "FP13 Reset clears the rare find alerts and keys; those not told stay owed in their world");
        C(pl.Contains("if (s.FindAlert.World != null && s.FindAlert.World != (w ?? \"\")) FindReset();") && pl.Contains("catch (Exception e) { s.FindAlert.RemoveStaged(ev); told.Drop(new[] { key });")
            && pl.Contains("string g = AIRareFinds.GiveKoOf(item);"), "FP13 failure after Begin gives the place back (owed); another world's alerts and keys go first; the gives' Korean names");
        int ftIdx = pl.IndexOf("private static void FindToldSave(", StringComparison.Ordinal);
        int ftEnd = ftIdx >= 0 ? pl.IndexOf("private static void FindTold(", ftIdx, StringComparison.Ordinal) : -1;
        string ftSave = ftIdx >= 0 && ftEnd > ftIdx ? pl.Substring(ftIdx, ftEnd - ftIdx) : "";
        C(ftSave.Contains("AIRecords.Writer.Replace(") && pl.Contains("var step = AIRareFinds.Next(") && Src("AIReportGather.cs").Contains("F.FindAlertFacts = AIPlanner.TakeFindAlertEvents();"),
            "FP13 finds-told.json written whole (temp + replace), the tick by Core's steps, the report's find_alert");
    }

    static void BridgeParity()
    {
        string md = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "memderive.mjs"));
        var m = Regex.Match(md, @"TELL_ONLY_FIND_IDS = new Set\(\[([\d,\s]+)\]\)");
        var bridge = m.Success ? new HashSet<int>(m.Groups[1].Value.Split(',').Select(x => int.Parse(x.Trim()))) : new HashSet<int>();
        C(bridge.SetEquals(AIRareFinds.IdsOf(AIRareFinds.TellOnlyNames, R)), "FP14 the bridge's TELL_ONLY_FIND_IDS = the mod's TellOnlyNames (memderive.mjs)");
    }
}
