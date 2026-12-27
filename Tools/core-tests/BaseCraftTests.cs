// BC: 제작쪽 실기결함 (2026-11-13, cause.md 1~4 · 사용자 결정 '기지는 월드에 하나 + 여러 기지') — the Core values of the
// scenes and the wiring's source order (Unity code does not run here).
//   1  L4: the one place option overlapped by a body (Mushroom) → no option left; the overlapped spot is refused and the
//      options picked again (AIPlaceGrid.GoalOptionsClear, AIPlace.Candidates).
//   2  the world's bases: one main base (the host's, else the core) + outposts, one set per world (Core/AIWorldBases.cs, AIBase),
//      changed by the host only (/ai base, or the upper LLM's base action of a host instruction).
//   3  L2b: the give first handed over the pickaxe from before the plan (AIPlanQueue.Salvage stopped / done).
//   4  sp-idle: the idle work with no goal saw no single ore wall (AIExpedition.Compose keeps the nearest direct).
//   5  L8: a store naming no item had no row of the ① rules (AIInventoryMenu.ScriptChestErrand: a storable bag item in turn).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class BaseCraftTests
{
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void RunPlace()
    {
        // the scene (seg-k-sp-l4b 754~763): an empty room, every spot 'ok' → Pick keeps one, (-82,32), a Mushroom's body on it
        var spots = new List<PlaceOption>();
        for (int x = -84; x <= -78; x++)
            for (int y = 30; y <= 35; y++)
                spots.Add(new PlaceOption { ax = x, ay = y, sx = 2, sy = 2, EffectKey = "ok", score = Math.Abs(x + 82) + Math.Abs(y - 32) });
        int builds = 0;
        List<PlaceOption> PickWith(HashSet<(int x, int y)> refused)
        {
            builds++;
            return AIPlaceGrid.GoalOptions(spots.Where(o => !refused.Contains((o.ax, o.ay))).ToList(), false, out _);
        }
        var before = AIPlaceGrid.GoalOptions(spots, false, out _);
        // the Mushroom at (-82,32): a 2x2 footprint covering it overlaps (anchors (-83..-82, 31..32))
        bool Mush(int x, int y) => x == -82 && y == 32;
        var after = AIPlaceGrid.GoalOptionsClear(PickWith, Mush, out int dropped);
        bool covers(PlaceOption o, int x, int y) => x >= o.ax && x < o.ax + o.sx && y >= o.ay && y < o.ay + o.sy;
        Program.Check(before.Count == 1 && before[0].ax == -82 && before[0].ay == 32 && after.Count == 1 && !covers(after[0], -82, 32) && dropped >= 1 && builds >= 2,
            $"BC 1 scene: one 'ok' option (-82,32) overlapped by a body → refused, picked again: ({after[0].ax},{after[0].ay}) (dropped {dropped}, builds {builds})");
        // nothing overlapped: one build, the same options; every spot overlapped: none left after the rounds (not an endless loop)
        builds = 0;
        var same = AIPlaceGrid.GoalOptionsClear(PickWith, (x, y) => false, out int d0);
        int b0 = builds; builds = 0;
        var none = AIPlaceGrid.GoalOptionsClear(PickWith, (x, y) => true, out int dAll);
        Program.Check(same.Count == 1 && same[0].ax == -82 && d0 == 0 && b0 == 1 && none.Count == 0 && builds == AIPlaceGrid.OverlapRepicks + 1,
            $"BC 1: no overlap = one build, the same option; all overlapped = none after {AIPlaceGrid.OverlapRepicks} more picks (builds {builds})");
        string pl = Src("AIPlace.cs");
        int clear = pl.IndexOf("var pick = AIPlaceGrid.GoalOptionsClear(refusedNow =>"), ovAt = pl.IndexOf("ov[t] = v = OverlapAt(server, player, item, t, out _, out _);"), none0 = pl.IndexOf("if (pick.Count == 0)", Math.Max(clear, 0));
        Program.Check(clear > 0 && ovAt > clear && none0 > ovAt && pl.Contains("note += $\"; 몸이 겹친 칸 {overlapped}곳 뺌\";"),
            "BC 1 wiring: AIPlace.Candidates picks the goal options through GoalOptionsClear with OverlapAt (the check before pressing), before 'no spot'; the log says how many");
    }

    static string Between(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return ""; int j = s.IndexOf(b, i + a.Length, StringComparison.Ordinal); return j < 0 ? "" : s.Substring(i, j - i); }
    // a member's memory.json as JsonUtility writes it (pretty arrays, the other fields around)
    static string Mem(int set, int x, int y, string by, long seen) => "{\n    \"version\": 1,\n    \"seen\": [\n        1,\n        2\n    ],\n    \"baseSet\": " + set + ",\n    \"baseXY\": [\n        " + x + ",\n        " + y + "\n    ],\n    \"baseBy\": \"" + by + "\",\n    \"baseSeen\": " + seen + ",\n    \"chestId\": []\n}";

    // 2: the world's bases (사용자 결정 2026-11-13: one main base per world + outposts; changed by the host only)
    public static void RunBase()
    {
        // the main base by default: the core, exactly one main entry, by ""
        var w = new AIWorldBaseSet();
        var l0 = w.List(); var m0 = w.MainBase();
        Program.Check(l0.Count == 1 && l0[0].main && l0[0].x == 0 && l0[0].y == 0 && l0[0].by == "" && l0[0].id == "base" && !m0.set && m0.x == 0 && w.MainText() == "코어 구역 귀환 지점 (0,0), 기본값",
            "BC 2 default: the main base is the return point (0,0), by '', one main entry, no outposts");
        // the host moves it and takes it back (the command and the answer share AIWorldBaseRules.Apply)
        string mv = Ap(w, "move_main", -81, 32, false, 100, float.MaxValue, out string why1, out bool ch1);
        string same = Ap(w, "move_main", -81, 32, false, 101, float.MaxValue, out string why2, out bool ch2);
        var m1 = w.MainBase();
        string back = Ap(w, "move_main", 0, 0, true, 102, float.MaxValue, out _, out bool ch3);
        Program.Check(ch1 && mv.Contains("(-81,32)") && m1.set && m1.x == -81 && m1.y == 32 && m1.unix == 100 && !ch2 && same == null && why2.Contains("이미") && ch3 && back.Contains("코어") && !w.MainBase().set,
            $"BC 2 host: the main base moved to the host's tile ({mv}), the same tile again changes nothing ({why2}), back to the core ({back})");
        // outposts: add, the same place again (two members answering one line) is not a second one, remove the nearest
        var o = new AIWorldBaseSet();
        Ap(o, "move_main", -81, 32, false, 1, float.MaxValue, out _, out _);
        string a1 = Ap(o, "add_outpost", -32, 30, false, 2, float.MaxValue, out _, out bool ca1);
        string a2 = Ap(o, "add_outpost", -30, 31, false, 3, float.MaxValue, out string wa2, out bool ca2);
        string a3 = Ap(o, "add_outpost", 60, 2, false, 4, float.MaxValue, out _, out bool ca3);
        string a4 = Ap(o, "add_outpost", -81, 32, false, 5, float.MaxValue, out string wa4, out bool ca4);
        var l1 = o.List();
        Program.Check(ca1 && !ca2 && wa2.Contains("(-32,30)") && ca3 && !ca4 && wa4.Contains("본 기지") && l1.Count == 3 && l1[0].main && l1[0].x == -81 && !l1[1].main && l1[1].id == "tile:-32,30" && l1[2].id == "tile:60,2" && l1[1].by == "호스트",
            $"BC 2 outposts: added ({a1} / {a3}); one 2 tiles from an outpost is that one ({wa2}); not on the main base ({wa4}); list = main first, then the outposts with tile ids");
        string r1 = Ap(o, "remove_outpost", 50, 0, false, 6, AIBase_StandRadius, out _, out bool cr1);
        string r2 = Ap(o, "remove_outpost", 0, 0, false, 7, AIBase_StandRadius, out string wr2, out bool cr2);
        string r3 = Ap(o, "remove_outpost", 0, 0, false, 8, float.MaxValue, out _, out bool cr3);
        string r4 = Ap(o, "remove_outpost", 0, 0, false, 9, float.MaxValue, out string wr4, out bool cr4);
        Program.Check(cr1 && r1.Contains("(60,2)") && !cr2 && wr2.Contains("20칸 안") && wr2.Contains("tile:-32,30") && cr3 && r3.Contains("(-32,30)") && !cr4 && wr4 == "전초기지가 없음" && o.Outposts.Count == 0 && o.MainBase().x == -81,
            $"BC 2 remove: the nearest outpost within 20 of the answer's at ({r1}); none within 20: unchanged ({wr2}); the host command: the nearest at any distance ({r3}); none left ({wr4}); the main base stays");
        // the change as values: the kind, the tile, the bases before and after copied (a later change leaves them)
        var vs = new AIWorldBaseSet();
        var cm = AIWorldBaseRules.Apply(vs, "move_main", 4, 5, false, 1, "호스트", float.MaxValue);
        var ca = AIWorldBaseRules.Apply(vs, "add_outpost", 40, 5, false, 2, "호스트", float.MaxValue);
        var cn = AIWorldBaseRules.Apply(vs, "add_outpost", 42, 6, false, 3, "호스트", float.MaxValue);
        var cr = AIWorldBaseRules.Apply(vs, "remove_outpost", 41, 5, false, 4, "호스트", 20f);
        var cu = AIWorldBaseRules.Apply(vs, "jump", 0, 0, false, 5, "호스트", 20f);
        Program.Check(cm.Changed && cm.Kind == BaseChangeKind.MainMoved && cm.X == 4 && !cm.Before.MainSet && cm.After.MainSet && cm.After.MainX == 4
            && ca.Changed && ca.Kind == BaseChangeKind.OutpostAdded && ca.Before.Outposts.Count == 0 && ca.After.Outposts.Count == 1
            && !cn.Changed && cn.Keep == BaseKeepKind.OutpostNear && cn.NearX == 40 && cn.After == cn.Before
            && cr.Changed && cr.Kind == BaseChangeKind.OutpostRemoved && cr.X == 40 && cr.Y == 5 && cr.Before.Outposts.Count == 1 && cr.After.Outposts.Count == 0
            && ca.After.Outposts.Count == 1 && AIWorldBaseRules.BasesText(ca.After) == "본 기지 (4,5), 호스트가 정함 · 전초기지 1곳: (40,5)" && vs.Text() == AIWorldBaseRules.BasesText(cr.After)
            && !cu.Changed && cu.Keep == BaseKeepKind.UnknownAction && AIWorldBaseRules.KeepText(cu) == "모르는 기지 행동 'jump'(move_main·add_outpost·remove_outpost)",
            "BC 2 values: a base change keeps its kind, tile and the bases before and after as copies; a later change does not move an earlier change's bases");
        Program.Check(AIWorldBaseRules.AtText(new BaseAtFact(BaseAtKind.HostAtOrder, 3, -4, 7)) == "호스트가 지시 #7를 말할 때 선 자리 (3,-4)" && AIWorldBaseRules.AtText(new BaseAtFact(BaseAtKind.HostNow, 3, -4)) == "호스트 자리 (3,-4, 지시 때 자리 기록 없음)"
            && AIWorldBaseRules.AtText(new BaseAtFact(BaseAtKind.Me, 1, 2, name: "Gemini")) == "Gemini 자리 (1,2)" && AIWorldBaseRules.AtText(new BaseAtFact(BaseAtKind.Member, 5, 6, name: "Claude")) == "Claude 자리 (5,6)"
            && AIWorldBaseRules.AtText(new BaseAtFact(BaseAtKind.Core)) == "코어 구역 귀환 지점 (0,0)" && AIWorldBaseRules.AtText(new BaseAtFact(BaseAtKind.Tile, -9, 8)) == "(-9,8)"
            && !new BaseAtFact(BaseAtKind.HostAbsent).Resolved && AIWorldBaseRules.AtText(new BaseAtFact(BaseAtKind.HostAbsent)) == "호스트가 월드에 없음"
            && !new BaseAtFact(BaseAtKind.UnknownName, name: "Bob").Resolved && AIWorldBaseRules.AtText(new BaseAtFact(BaseAtKind.UnknownName, name: "Bob")) == "'Bob' — 월드에 있는 호스트나 멤버의 이름이 아님"
            && AIWorldBaseRules.AtText(new BaseAtFact(BaseAtKind.HostAtOrder, 3, -4, 7)) != AIWorldBaseRules.AtText(new BaseAtFact(BaseAtKind.HostNow, 3, -4)),
            "BC 2 at values (N2): the same host tile told apart by whether the instruction kept it (its number) or the host's tile now; a member by its shown name; core and a tile apart; a host not in the world and an unknown name are not resolved");
        // the store: written and read back; a bad file is not read
        var s = new AIWorldBaseSet(); s.SetMain(-81, 32, 1700000000, "호스트"); s.AddOutpost(-32, 30, 1700000100, "호스트", out _);
        bool rd = AIWorldBaseSet.TryRead(s.Write(), out var s2);
        var e0 = new AIWorldBaseSet();
        bool rd0 = AIWorldBaseSet.TryRead(e0.Write(), out var e1);
        Program.Check(rd && s2.MainSet && s2.Main.X == -81 && s2.Main.Unix == 1700000000 && s2.Main.By == "호스트" && s2.Outposts.Count == 1 && s2.Outposts[0].Y == 30 && rd0 && !e1.MainSet && e1.Outposts.Count == 0
            && !AIWorldBaseSet.TryRead("{\"version\":2,\"main\":null}", out _) && !AIWorldBaseSet.TryRead("{\"version\":1,\"outposts\":[{\"x\":1.5,\"y\":2}]}", out _) && !AIWorldBaseSet.TryRead("", out _),
            $"BC 2 store: bases.json written and read back ({s.Write()}); another version, a bad entry or nothing is not read");
        // the first read: every member's memory.json of the world (on or not) — the latest base the host set; a member's own
        // base set by someone else does not count; none: the core
        var files = new[] { Mem(1, -89, 59, "호스트", 1000), Mem(1, -81, 32, "호스트", 2000), Mem(1, 5, 5, "게임", 3000), Mem(0, 7, 7, "", 0), "not json" };
        var bases = new List<(bool set, string by, int x, int y, long unix)>();
        foreach (var f in files) if (AIWorldBaseSet.MemberBase(f, out var b)) bases.Add(b);
        var first = AIWorldBaseSet.FromMembers(bases);
        var none = AIWorldBaseSet.FromMembers(new List<(bool, string, int, int, long)> { (false, "", 7, 7, 0L), (true, "게임", 5, 5, 3000L) });
        Program.Check(bases.Count == 4 && first.MainSet && first.Main.X == -81 && first.Main.Y == 32 && first.Main.Unix == 2000 && first.Outposts.Count == 0 && !none.MainSet,
            "BC 2 first read: from the members' memory.json files, the latest base the host set ((-81,32) over the older (-89,59) and a base not set by the host); none: the core");
        // where-less place: the base the member stands in (main or outpost, within 20), else the main base
        var p = new AIWorldBaseSet(); p.SetMain(-81, 32, 1, "호스트"); p.AddOutpost(-32, 30, 2, "호스트", out _);
        var inMain = p.StandingBase(-75, 35, AIBase_StandRadius); var inOut = p.StandingBase(-40, 28, AIBase_StandRadius); var outside = p.StandingBase(100, 100, AIBase_StandRadius);
        var both = new AIWorldBaseSet(); both.AddOutpost(10, 0, 1, "호스트", out _);   // main = the core; an outpost 10 tiles away; standing at 7: the nearer one
        var nearer = both.StandingBase(7, 0, AIBase_StandRadius);
        Program.Check(AIPlaces.Parse(null, out var pr, out _) && pr.Kind == "base" && inMain.main && inMain.x == -81 && !inOut.main && inOut.id == "tile:-32,30" && outside.main && outside.x == -81 && !nearer.main && nearer.x == 10,
            "BC 2 place without where: base; standing within 20 of the main base → the main base, of an outpost → that outpost, in neither → the main base; in both → the nearer");
        // the upper LLM's base actions: only for a host instruction the answer follows or ends
        var ho = new AIHostOrders();
        ho.Add(new HostOrder { Id = 1, Text = "@Gemini 구리 캐 와", State = "끝남" }, null);
        ho.Add(new HostOrder { Id = 2, Text = "@Gemini 여기를 전초기지로 하자", State = "받음" }, null);
        var fFollow = AIWorldBaseRules.OrderFor("follow", null, ho, 2); var fDone = AIWorldBaseRules.OrderFor("done", null, ho, 2);
        var fDefer = AIWorldBaseRules.OrderFor("defer", null, ho, 2); var fNone = AIWorldBaseRules.OrderFor(null, null, ho, 2);
        var fLater = AIWorldBaseRules.OrderFor("follow", null, ho, 1);   // the report was sent before instruction 2 came
        var fClosed = AIWorldBaseRules.OrderFor(null, new Dictionary<int, string> { { 1, "follow" } }, ho, 2);   // instruction 1 was closed before
        ho.Add(new HostOrder { Id = 3, Text = "@Gemini 고마워", State = "받음" }, null);
        var fEarlier = AIWorldBaseRules.OrderFor("answered", new Dictionary<int, string> { { 2, "done" } }, ho, 3);
        // K1 실기 결함 2 (2026-11-13): an answer following a closed instruction (#1) while the report carried the open base one (#2) takes #2
        var hoC = new AIHostOrders(); hoC.Add(new HostOrder { Id = 1, Text = "@Gemini 여기 전초기지로 하자", State = "끝남" }, null);
        var fClosedOnly = AIWorldBaseRules.OrderFor(null, new Dictionary<int, string> { { 1, "follow" } }, hoC, 1);
        Program.Check(fFollow?.Id == 2 && fDone?.Id == 2 && fDefer == null && fNone == null && fLater == null && fClosed?.Id == 2 && fClosedOnly == null && fEarlier?.Id == 2 && AIWorldBaseRules.OrderFor("follow", null, new AIHostOrders(), 0) == null,
            "BC 2 host gate: a base action applies only with order follow / done of the host instruction the report carried, or orders follow / done of an earlier open one (or, those not about a base, the latest open base instruction it carried); defer, none, a closed one alone, no instruction: not applied (the AI never sets a base itself)");
        // 검수 1 S1: the host's "여기" / here is the host's tile; the member's own only as me (the host pointing at the member)
        bool pa = AIWorldBaseRules.ParseAt(null, out var at0, out _) && at0.Kind == "host" && AIWorldBaseRules.ParseAt("here", out var at1, out _) && at1.Kind == "host"
            && AIWorldBaseRules.ParseAt("여기", out var at1b, out _) && at1b.Kind == "host" && AIWorldBaseRules.ParseAt("me", out var at1c, out _) && at1c.Kind == "me" && AIWorldBaseRules.ParseAt("네 자리", out var at1d, out _) && at1d.Kind == "me"
            && AIWorldBaseRules.ParseAt("core", out var at2, out _) && at2.Kind == "core" && AIWorldBaseRules.ParseAt("tile:-32,30", out var at3, out _) && at3.Kind == "tile" && at3.X == -32 && at3.Y == 30
            && AIWorldBaseRules.ParseAt("station:Furnace@-82,32", out var at4, out _) && at4.Kind == "tile" && at4.X == -82 && AIWorldBaseRules.ParseAt("p:Claude", out var at5, out _) && at5.Kind == "name" && at5.Name == "Claude"
            && AIWorldBaseRules.ParseAt("@Luminous", out var at6, out _) && at6.Kind == "name" && at6.Name == "Luminous" && !AIWorldBaseRules.ParseAt("rect:1,1,2,2", out _, out string pe) && pe.Contains("칸이 있는 장소가 아님")
            && !AIWorldBaseRules.ParseAt("tile:1", out _, out _) && AIWorldBaseRules.IsAction("add_outpost") && !AIWorldBaseRules.IsAction("set_base");
        Program.Check(pa, "BC 2 at: the host by default and for here / 여기 (검수 1 S1), me only when named, core, tile:x,y, a place identifier with a tile, a name (p:<name> / @name); a shape or a bad tile is not a place");
        // 검수 1 S2: the host's tile when the instruction came is kept on it and is the host's place of its base actions
        string pn2 = Src("AIPlanner.cs"), rb = Between(pn2, "private static BaseAtFact ResolveBaseAt(World server, Entity player, BaseAt at, HostOrder from,", "var a = AIAgent.Find(at.Name);");
        Program.Check(pn2.Contains("S.Orders.Add(HostTileNow(server, player, new HostOrder { Id = S.HostOrderSeq, Text = text, At = now, State = \"받음\", Line = ")
            && pn2.Contains("S.Orders.Add(HostTileNow(server, player, new HostOrder { Id = S.HostOrderSeq, Text = \"/ai goal \" + text,")
            && rb.IndexOf("if (from != null && from.HasHostTile) { tile = new int2(from.HostX, from.HostY);") >= 0 && rb.IndexOf("if (from != null && from.HasHostTile)") < rb.IndexOf("AIBody.HostPosition(server, player)")
            && pn2.Contains("var where = ResolveBaseAt(server, player, at, from, out int2 tile);") && typeof(HostOrder).GetField("HostX") != null,
            "BC 2 S2: a host instruction keeps the host's tile when it came (a mention and /ai goal); a base action's host place is that tile, the host now only when none was kept");
        // the answer's base field as the game reads it (one object alone is one action)
        var rep = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"keep\",\"order\":\"done\",\"base\":[{\"do\":\"add_outpost\"},{\"do\":\"remove_outpost\",\"at\":\"tile:-32,30\"},7]}}");
        var rep1 = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"keep\",\"base\":{\"do\":\"move_main\",\"at\":\"host\"}}}");
        var rep0 = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"keep\"}}");
        Program.Check(rep.Answer.Base.Count == 3 && rep.Answer.Base[0].Do == "add_outpost" && rep.Answer.Base[0].At == null && rep.Answer.Base[1].At == "tile:-32,30" && rep.Answer.Base[2].Do == null
            && rep1.Answer.Base.Count == 1 && rep1.Answer.Base[0].Do == "move_main" && rep0.Answer.Base == null,
            "BC 2 protocol: the answer's base read as a list (an object alone is one action, an entry that is not an object kept with no do), none: null");

        // wiring (the Unity side does not run here)
        string ab = Src("AIBase.cs"), pls = Src("AIPlaces.cs"), pn = Src("AIPlanner.cs"), chat = Src("AIPlayerSpikeMod.Chat.cs");
        Program.Check(ab.Contains("internal static (bool set, string by, int x, int y, long unix) BaseFact() { var s = S; return (s.baseSet, s.baseBy ?? \"\", s.baseTile.x, s.baseTile.y, s.baseUnix); }")
            && ab.Contains("public static int2 BaseTile { get { var m = WorldBase(); return new int2(m.x, m.y); } }") && ab.Contains("public static string BaseText => Bases().MainText();")
            && ab.Contains("public static float BaseDist(float3 pos) => math.distance(pos.xz, (float2)BaseTile);") && ab.Contains("internal static bool BaseStand(World server, Entity player, out int2 stand) => StandNear(server, player, BaseTile, out stand);"),
            "BC 2 wiring: BaseFact is the member's raw record as before; BaseTile / BaseText / BaseDist / AtBase / ArrivedAtBase / BaseStand are the world's main base");
        // hitchport (mainfile A5 on the official cache): Bases() is the cache's Ensure (+ the retried save's line); the cache's load
        // takes the read ahead (TakeBasesRead), whose pool thread runs Load (StartBasesRead)
        Program.Check(ab.Contains("var set = WorldBaseCache.Ensure(w);") && Between(ab, "private static AIWorldBaseSet Bases()", "\n    }\n").Contains("string w = AIPlayerSpikeMod.WorldId;")
            && ab.Contains("foreach (var dir in System.IO.Directory.GetDirectories(root))") && ab.Contains("r.Set = AIWorldBaseLoad.Load(path, BaseFiles(root, strict, r));") /* mainfile A5: Load on the read ahead (StartBasesRead) */
            && !Between(ab, "public static void ClearMemory()", "\n").Contains("WorldBaseCache"),
            "BC 2 wiring: the bases are keyed by the world only (no member: a member's /ai off or first tick changes nothing), filled once from every member folder's memory.json and saved at once (AIWorldBaseLoad); a member's ClearMemory leaves them");
        RunBaseFiles(ab);
        BasePersistenceTests.WorldBases();
        Program.Check(pls.Contains("var pb = place ? PlaceBase(r, me) :") && pls.Contains("string err = Resolve(server, player, r, out var t, true);") && pls.Contains("err = Resolve(server, player, r, out var t, g.kind == GoalKind.Place);")
            && pls.Contains("s.BasePin = AIBase.StandingBase(AIBody.Pos(server, player)); s.BaseRef = r;") && pls.Contains("public static string Resolve(World server, Entity player, PlaceRef r, out PlaceTarget t) => Resolve(server, player, r, out t, false);")
            && Src("Core/AIReportWorld.cs").Contains("Text = $\"base 본 기지 {p.BaseText}"),
            "BC 2 wiring: a place goal's base is the base it stood in when set (pinned), a goto / home base is the main base; the places line says base = the main base and the outposts follow");
        string apply = Between(pn, "private static bool ApplyBase(", "private static BaseAtFact ResolveBaseAt(");
        int notice = apply.IndexOf("bool noticeOpen = from != null && acts.TrueForAll("), gate = apply.IndexOf("var gate = AIWorldBaseRules.Gate(from, _baseOrdersApplied, noticeOpen);"), change = apply.IndexOf("AIBase.ChangeWorldBase("), mark = apply.IndexOf("if (tried) _baseOrdersApplied.Add(AIWorldBaseRules.OrderKey(from));");
        Program.Check(pn.Contains("HostOrder baseOrder = an?.Base != null ? AIWorldBaseRules.OrderFor(a.order, a.orders, S.Orders, S._reqOrderSeq, _baseOrdersApplied) : null;")
            && pn.IndexOf("HostOrder baseOrder") < pn.IndexOf("try { followed = OnOrder(") && pn.Contains("ApplyBase(server, player, an?.Base, baseOrder);")
            && notice > 0 && gate > notice && change > gate && mark > change && Between(apply, "if (gate != null)", "foreach").Contains("return false;") && apply.Contains("AIBase.StandRadius") && !apply.Contains("_baseLineRemoved"),
            "BC 2 wiring: the base actions' host instruction is read before the answer changes the instructions; the gate (host instruction about a base, once per instruction) before any change, the instruction marked after; an outpost goes only within 20 of at");
        // 검수 1 B3 (탐침 D): one host instruction about a base changes the bases once, whichever member answers; an instruction
        // not about a base (follow me) does not; the words are the bridge brief rule's own (select-brief.mjs 'b.base')
        var ho3 = new AIHostOrders();
        var baseOrder = new HostOrder { Id = 4, Text = "@Gemini 여기 전초기지로 하고 구리 캐 와", At = 812.25f, State = "따름" }; ho3.Add(baseOrder, null);
        var sameLine = new HostOrder { Id = 9, Text = "@Gemini 여기 전초기지로 하고 구리 캐 와", At = 812.25f, State = "받음" };   // another member's copy of the @모두 line
        var follow = new HostOrder { Id = 5, Text = "@Gemini 계속 따라와", At = 900f, State = "따름" };
        var applied = new HashSet<string>();
        string g0 = GateT(baseOrder, applied); applied.Add(AIWorldBaseRules.OrderKey(baseOrder));
        string g1 = GateT(baseOrder, applied), g2 = GateT(sameLine, applied), g3 = GateT(follow, applied), g4 = GateT(null, applied);
        var again = new HostOrder { Id = 6, Text = "@Gemini 여기 전초기지로 하고 구리 캐 와", At = 1500f, State = "받음" };   // the host says it again later: a new request
        string bs = Src("../../../Tools/ai-bridge/select-brief.mjs".Replace("/", "" + Path.DirectorySeparatorChar));
        Program.Check(g0 == null && g1 != null && g1.Contains("이미 기지를 바꿈") && g2 != null && g2.Contains("이미") && g3 != null && g3.Contains("기지 말") && g4 != null && GateT(again, applied) == null
            && AIWorldBaseRules.TalksOfBase("본진 옮기자") && AIWorldBaseRules.TalksOfBase("make an OUTPOST here") && !AIWorldBaseRules.TalksOfBase("구리 캐 와")
            && bs.Contains("/" + AIWorldBaseRules.BaseWordPattern + "/i.test(J(work.host_orders))") && bs.Contains(") && !filled(world.base?.area_notice)) drop.add('b.base');")
            && GateT(follow, applied, noticeOpen: true) == null && GateT(follow, applied, false) == g3 && GateT(baseOrder, applied, noticeOpen: true) == g1,
            $"BC 2 B3: once per host instruction (same line by another member: not again — {g2}); not for an instruction without base words ({g3}) unless the mod's range notice was open (noticeOpen, still once); the host saying it again later is new; the words = select-brief's, and an open notice opens both");
        // 검수 2 N1 (review-2 탐침 G2): an @모두 line reaches each member tens of ms apart (At differs); the line key (HostOrder.Line,
        // the host's Chat seq) makes it one instruction — the second member's copy is not applied again
        var copyA = new HostOrder { Id = 7, Text = "@모두 여기 전초기지 빼", At = 2010.512f, State = "받음", Line = "chat#41" };
        var copyB = new HostOrder { Id = 3, Text = "@모두 여기 전초기지 빼", At = 2010.531f, State = "받음", Line = "chat#41" };
        var noLine = new HostOrder { Id = 3, Text = "@모두 여기 전초기지 빼", At = 2010.531f, State = "받음" };
        var applied2 = new HashSet<string>();
        string ga = GateT(copyA, applied2); applied2.Add(AIWorldBaseRules.OrderKey(copyA));
        string gb = GateT(copyB, applied2);
        var laterLine = new HostOrder { Id = 8, Text = "@모두 여기 전초기지 빼", At = 2100f, State = "받음", Line = "chat#57" };
        string chatSrc = Src("AIPlayerSpikeMod.Chat.cs");
        Program.Check(ga == null && gb != null && gb.Contains("이미 기지를 바꿈") && AIWorldBaseRules.OrderKey(copyA) == AIWorldBaseRules.OrderKey(copyB) && AIWorldBaseRules.OrderKey(noLine) != AIWorldBaseRules.OrderKey(copyA)
            && GateT(laterLine, applied2) == null
            && chatSrc.Contains("var hostLine = AIPlanner.Chat.Add(") && chatSrc.Contains("AIPlanner.OnHostSaid(server, _serverPlayer, said, hostLine.Seq, ") && chatSrc.Contains("string said = text;")   // 기지범위 S4 C6: the line as AIBaseArea.HostSaid hands it on (the text itself unless it is an answer to an open question)
            && chatSrc.Contains("HostCommandSeq++;")
            && pn2.Contains("Line = lineSeq > 0 ? \"chat#\" + lineSeq : \"\", ChatSeq = lineSeq > 0 ? lineSeq : 0 })") && pn2.Contains("Line = \"cmd#\" + AIPlayerSpikeMod.HostCommandSeq })"),
            $"BC 2 N1: one @모두 line, two members' copies 19 ms apart — one key (the line's Chat seq), the second not applied ({gb}); the line said again later is new; /ai goal keyed by its command");
        // 검수 2 N2: the base instruction (#4) is not hidden by a later one about something else (#5) the answer also follows
        var ho4 = new AIHostOrders();
        ho4.Add(new HostOrder { Id = 4, Text = "@Gemini 여기 전초기지로 하자", At = 10f, State = "받음", Line = "chat#4" }, null);
        ho4.Add(new HostOrder { Id = 5, Text = "@Gemini 그리고 구리 좀 캐 와", At = 12f, State = "받음", Line = "chat#5" }, null);
        var both45 = AIWorldBaseRules.OrderFor("follow", new Dictionary<int, string> { { 4, "done" } }, ho4, 5);
        var only5 = AIWorldBaseRules.OrderFor("follow", null, ho4, 5);
        var only4 = AIWorldBaseRules.OrderFor("defer", new Dictionary<int, string> { { 4, "follow" } }, ho4, 5);
        // K1 실기 결함 2: following #5 alone now takes the open base instruction #4 the report carried (it was refused for no base words)
        var only5Applied = AIWorldBaseRules.OrderFor("follow", null, ho4, 5, new HashSet<string> { AIWorldBaseRules.OrderKey(ho4.Find(4)) });
        Program.Check(both45?.Id == 4 && GateT(both45, new HashSet<string>()) == null && only5?.Id == 4 && only5Applied?.Id == 5 && GateT(only5Applied, new HashSet<string>()).Contains("기지 말") && only4?.Id == 4,
            "BC 2 N2: order follow #5 (copper) + orders {4: done} (outpost here) → the base instruction #4 is the one (applied); following #5 alone → the open base #4 (K1 실기 결함 2), or #5 refused for no base words once #4's base action was applied; #4 by orders alone → #4");
        Program.Check(Regex(ab, "ChangeWorldBase\\(").Count == 1 + 1 && pn.Contains("AIBase.ChangeWorldBase(") && Between(ab, "public static void Command(", "\n    }\n").Contains("ChangeWorldBase(server, player, act, h,")
            && Between(chat, "case \"기지\":", "AIBase.Command(server").Contains("if (order > 0) break;") && ab.Contains("public const string CommandHelp = \"/ai base 여기|해제 · /ai base 전초기지 여기|해제 · /ai base 목록\";"),
            "BC 2 wiring: the world's bases change only through ChangeWorldBase — the host's /ai base (once for several members) and a base action of a host instruction");
    }
    // 4: sp-idle (seg-k-sp-idle 830~1614) — the idle work outside the base stood ('wait') beside single ore walls 3-9 tiles away:
    // AIExpedition.Compose had moved every lone mine row into the list (no goal: no goal targets kept direct)
    public static void RunIdleOres()
    {
        var P = IdleWorkParams.Default;
        // the scene: 9 ore walls around the room (squared distances), the nearest DirectOres stay direct, nearest first
        var ores = new List<(string key, float d2)> { ("mine:-87,28", 81f), ("mine:-87,32", 49f), ("mine:-87,36", 64f), ("mine:-80,39", 16f), ("mine:-76,39", 9f), ("mine:-73,30", 25f), ("mine:-73,34", 18f), ("mine:-82,25", 100f), ("mine:-78,25", 90f) };
        var keep = IdleWorkParams.NearestOreKeys(ores, P.DirectOres);
        Program.Check(P.DirectOres == 4 && keep.Count == 4 && keep[0] == "mine:-76,39" && keep[1] == "mine:-80,39" && keep[2] == "mine:-73,34" && keep[3] == "mine:-73,30"
            && IdleWorkParams.NearestOreKeys(null, 4).Count == 0 && IdleWorkParams.NearestOreKeys(ores, 0).Count == 0,
            $"BC 4 scene: the nearest {P.DirectOres} of 9 single ore walls stay direct ({string.Join(", ", keep)}); none / 0: none");
        // those rows reach the idle work as ores, and R-b (12 tiles from where it started) still decides which it mines
        var st = new IdleWorkState(); st.Start("멈춤", 0f, null); st.NoteHome(-76, 36);
        IdleRow Ore(int x, int y, float d) => new IdleRow { Kind = "mine", Key = $"mine:{x},{y}", Item = "CopperOre", Members = 1, OreWalls = 1, Dist = d, HasTile = true, X = x, Y = y };
        var rows = new List<IdleRow> { Ore(-76, 39, 3f), Ore(-80, 39, 4f), Ore(-60, 36, 16f), new IdleRow { Kind = "wait", Key = "wait" } };
        var f = new IdleFacts { InBase = false, InBag = i => 0, WaitRow = 3, Now = 1f }; foreach (var o in AIIdleWork.OreRows(rows, st, 1f, P)) f.Ores.Add(o);
        var d = AIIdleWork.Decide(st, f, P);
        Program.Check(d.Action == "gather" && d.Row == 0 && st.FarOres == 1, $"BC 4: with the ore rows in the build the idle work mines the near one (R-b leaves out the one 16 tiles from the start): {d.Line}");
        string ex = Src("AIExpedition.cs");
        int extra = ex.IndexOf("for (int i = 0; i < nearX.Count && i < DirectExtraTargets; i++) goalDirect.Add(nearX[i]);"), idle = ex.IndexOf("if (s.Goal.kind == GoalKind.None && AIBrain.IdleInCharge)"), browse = ex.IndexOf("var browseable = list.FindAll(");
        string blk = idle > 0 && browse > idle ? ex.Substring(idle, browse - idle) : "";
        Program.Check(extra > 0 && idle > extra && browse > idle && blk.Contains("c.kind == \"mine\"") && blk.Contains("tr.HasWall(c.tile, out _, out bool ore, out _) && ore") && blk.Contains("IdleWorkParams.NearestOreKeys(ores, IdleWorkParams.Default.DirectOres)") && blk.Contains("goalDirect.Add(c)"),
            "BC 4 wiring: Compose keeps the nearest single ore-wall mine rows direct while the idle work picks with no goal, before the list takes the rest");
    }

    // 5: L8 (Player-main-live2 10312 · 35653 · 37146 · 37773 · 38169): a store naming no item ('기지 상자에 보관', the bag full of
    // storable things) had no row of the ① rules → '넣을 상자 없음' (Gemini in the base too: not the base's place)
    public static void RunStoreAll()
    {
        string m = Src("AIInventoryMenu.cs");
        string se = Between(m, "internal static AICandidate ScriptChestErrand(", "// 공용생활 (share-design-craft-review R3 2b)");
        string ce = Between(m, "private static AICandidate ChestErrand(", "\n    }\n");
        Program.Check(se.Contains("g.item == ObjectID.None && g.kind != GoalKind.Store) return null;") && se.Contains("foreach (var x in AIBase.Storable(world, player, ObjectID.None)) if (!items.Contains(x.id)) items.Add(x.id);")
            && se.Contains("if (named && g.item != ObjectID.None) return null;") && se.Contains("if (named) chests = chests.FindAll(m => math.all(m.tile == tile));")
            && se.Contains("ChestErrandCore(world, player, observation, currentKey, g, memory, it, pass == 1, blocks)") && ce.Contains("var it = item != ObjectID.None ? item : g.item;") && ce.Split(new[] { "g.item" }, StringSplitOptions.None).Length == 2,
            "BC 5 wiring: a store with no item gets the errand of a storable bag item in turn (a named chest: that chest only); the errand uses that item, not the goal's empty one");
        string cs = Src("AIBrain.CraftScript.cs");
        Program.Check(cs.Contains("var d = AIInventoryMenu.ScriptChestErrand(server, player, o, cur, blocks: _buildingJob?.ChestBlocks);") && m.Contains("(g.item == ObjectID.None || g.item == item);"),
            "BC 5 wiring: the ① rules load it (CraftScriptLoad) and an errand of any item is progress of a store with no item (ErrandLeaf)");
    }

    // 검수 1 S4: bases.json read with fake file operations — an IO failure keeps nothing and writes nothing; a bad file is kept
    // as .bad; a whole .tmp of a cut save is taken; the first fill saves once
    static void RunBaseFiles(string ab)
    {
        const string P = "W/bases.json";
        var disk = new Dictionary<string, string>(); var locked = new HashSet<string>(); int saves = 0; var log = new List<string>();
        var members = new List<(string name, string text)> { ("claude", Mem(1, -89, 59, "호스트", 1000)), ("grok", Mem(1, -81, 32, "호스트", 2000)) };
        AIWorldBaseFiles Io() => new AIWorldBaseFiles
        {
            Exists = f => disk.ContainsKey(f),
            Read = f => { if (locked.Contains(f)) throw new IOException("locked"); return disk[f]; },
            Move = (a, b) => { disk[b] = disk[a]; disk.Remove(a); },
            Members = () => members,
            Save = s => { saves++; disk[P] = s.Write(); },
            Log = log.Add,
        };
        var good = new AIWorldBaseSet(); good.SetMain(5, 6, 7, "호스트"); good.AddOutpost(40, 0, 8, "호스트", out _);
        disk[P] = good.Write(); locked.Add(P);
        var failed = AIWorldBaseLoad.Load(P, Io());
        bool untouched = disk[P] == good.Write() && saves == 0;
        locked.Clear();
        var again = AIWorldBaseLoad.Load(P, Io());
        Program.Check(failed == null && untouched && again != null && again.MainBase().x == 5 && again.Outposts.Count == 1 && saves == 0,
            "BC 2 S4: a locked bases.json (IO failure) gives null — nothing kept, the file not written over (no save); read again later it has the main base and the outpost");
        disk.Clear(); disk[P] = "{\"version\":1,\"main\":{\"x\":1.5}"; saves = 0;
        var refill = AIWorldBaseLoad.Load(P, Io());
        bool bad = disk.ContainsKey(P + ".bad") && refill.MainBase().x == 0 && refill.MainBase().y == 0 && saves == 1;
        // BaseFact 정리: a bad file beside a whole .tmp takes the tmp; a world that had its file (only .bad left) is the core too
        disk.Clear(); disk[P] = "{ broken"; disk[P + ".tmp"] = good.Write(); saves = 0;
        var badTmp = AIWorldBaseLoad.Load(P, Io()); bool badTmpOk = badTmp != null && badTmp.MainBase().x == 5 && saves == 0;
        disk.Clear(); disk[P + ".bad"] = "{ broken"; saves = 0;
        var onlyBad = AIWorldBaseLoad.Load(P, Io()); bool onlyBadOk = onlyBad != null && onlyBad.MainBase().x == 0 && saves == 1;
        disk.Clear(); disk[P + ".old"] = good.Write(); saves = 0;   // a save cut between its two moves
        var old = AIWorldBaseLoad.Load(P, Io());
        Program.Check(old != null && old.MainBase().x == 5 && old.Outposts.Count == 1 && saves == 0, "BC 2 S4: bases.json left only as .old: the main base and the outpost read from it, not a first fill from the members (which knows no outposts)");
        disk.Clear(); saves = 0;
        var first = AIWorldBaseLoad.Load(P, Io()); bool firstOk = first != null && first.MainBase().x == -81 && saves == 1;
        // 기준판 합본 확인 B1: a member folder mid-replace (no memory.json, a whole .tmp or .old) is read from that file; a file
        // there that does not read or parse waits (strict throws → Load null, nothing saved); after the tries it is skipped
        var mf = new Dictionary<string, string>(); var skipLog = new List<string>();
        string D(string n) => System.IO.Path.Combine("W/claude", n);
        mf[D("memory.json.old")] = Mem(1, -89, 59, "호스트", 1000);
        bool fromOld = AIWorldBaseLoad.MemberMemory("W/claude", mf.ContainsKey, f => mf[f], true) == mf[D("memory.json.old")];
        mf.Clear(); mf[D("memory.json.tmp")] = Mem(1, -89, 59, "호스트", 1000);
        bool fromTmp = AIWorldBaseLoad.MemberMemory("W/claude", mf.ContainsKey, f => mf[f], true) == mf[D("memory.json.tmp")];
        mf.Clear(); bool none = AIWorldBaseLoad.MemberMemory("W/claude", mf.ContainsKey, f => mf[f], true) == null;
        mf[D("memory.json")] = "{ half";
        bool strictThrows = false; try { AIWorldBaseLoad.MemberMemory("W/claude", mf.ContainsKey, f => mf[f], true); } catch (IOException) { strictThrows = true; }
        bool skipped = AIWorldBaseLoad.MemberMemory("W/claude", mf.ContainsKey, f => mf[f], false, skipLog.Add) == null && skipLog.Count == 1;
        disk.Clear(); saves = 0;
        var waitIo = Io(); waitIo.Members = () => { var t = AIWorldBaseLoad.MemberMemory("W/claude", mf.ContainsKey, f => mf[f], true); return new List<(string, string)>(); };
        bool waits = AIWorldBaseLoad.Load(P, waitIo) == null && saves == 0 && !disk.ContainsKey(P);
        Program.Check(fromOld && fromTmp && none && strictThrows && skipped && waits,
            "BC 2 B1: memory.json missing mid-replace reads the whole .old / .tmp; no memory file → skipped; an unreadable one waits (strict: Load null, bases.json not written) and is skipped only after the tries (logged)");
        Program.Check(ab.Contains("AIWorldBaseLoad.MemberMemory(dir,") && ab.Contains("strict, r.Lines.Add);")   // mainfile A5: the lines kept for the main thread
            && ab.Contains("(world, set) => { _basesLastPost = SaveBases(world, set); return true; }, () => Time.realtimeSinceStartup, AIPlayerSpikeMod.Log,") && ab.Contains("WorldBaseCache.SaveChange(w, set);"),
            "BC 2 B1·B2 wiring: the first fill passes the cache's strict-read setting to MemberMemory; a change not saved is retried on a later query");
        Program.Check(badTmpOk && onlyBadOk && firstOk,
            "BC 2 BaseFact 정리: memory.json seeds only a world that never had bases.json (-81 from the members); a bad file with a whole .tmp takes the tmp; a lost file (.bad only) is the core (0,0), not the members' old host bases");
        disk.Clear(); disk[P + ".tmp"] = good.Write(); saves = 0;
        var tmp = AIWorldBaseLoad.Load(P, Io()); bool tmpOk = tmp != null && tmp.MainBase().x == 5 && disk.ContainsKey(P) && !disk.ContainsKey(P + ".tmp");
        disk.Clear(); saves = 0; members.Add(("gpt", "{ locked"));
        locked.Add("member"); var lockedMembers = new AIWorldBaseFiles { Exists = f => false, Read = f => "", Move = (a, b) => { }, Members = () => throw new IOException("member file locked"), Save = s => saves++, Log = log.Add };
        var noFill = AIWorldBaseLoad.Load(P, lockedMembers);
        Program.Check(bad && tmpOk && noFill == null && saves == 0,
            "BC 2 S4: a bad bases.json is kept as .bad and is the core (saved once, BaseFact 정리); a whole .tmp of a cut save is taken and moved in; a member file that cannot be read: null, nothing saved");
        string change = Between(ab, "internal static BaseChange ChangeWorldBase(", "var set = Bases();");
        Program.Check(ab.Contains("private static long SaveBases(string w, AIWorldBaseSet s) => AIRecords.Writer.Replace(BasesPath(w), s.Write(), AIRecordWriter.Utf8, null, BasesNotSaved);") /* mainfile A5: the writer's Replace: tmp + File.Replace, Move when new (RW tests) */
            && ab.Contains("internal static bool BasesLoaded(string w) { Bases(); return WorldBaseCache.IsLoaded(w); }") && change.Contains("if (!BasesLoaded(w)) return BaseChange.Kept(act, BaseKeepKind.NotLoaded,"),
            "BC 2 S4 wiring: saved through a tmp file and File.Replace (Move when new); a failed read is not cached (tried again after 5 s) and no change is made or saved meanwhile");
    }

    const float AIBase_StandRadius = AIShareRules.BaseChestRadius;   // AIBase.StandRadius (Unity side)
    // AIWorldBaseRules.Apply's change as its words: what changed (null: nothing), why not, changed
    static string Ap(AIWorldBaseSet set, string act, int x, int y, bool core, long unix, float removeR, out string why, out bool changed)
    { var c = AIWorldBaseRules.Apply(set, act, x, y, core, unix, "호스트", removeR); why = AIWorldBaseRules.KeepText(c); changed = c.Changed; return AIWorldBaseRules.DoneText(c); }
    static string GateT(HostOrder from, ICollection<string> applied, bool noticeOpen = false) => AIWorldBaseRules.GateText(AIWorldBaseRules.Gate(from, applied, noticeOpen));
    static List<int> Regex(string s, string pat) { var l = new List<int>(); foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(s, pat)) l.Add(m.Index); return l; }

    // 합본 실기 결함 5 (2026-11-13 live-result.md 5): base chests are the remembered chests inside any of the world's bases, whoever placed them
    public static void RunBaseChests()
    {
        var w = new AIWorldBaseSet();   // the host set no main base: the core (0,0)
        var chests = new List<(string id, int x, int y, bool placed)> { ("mine far", -32, 30, true), ("host's near", 5, 5, false), ("mine near", -3, 12, true) };
        var r = AIShareRules.BaseChestRadius;
        string Names(List<(string id, int x, int y, bool placed)> l) => string.Join(",", l.ConvertAll(c => c.id));
        var l0 = w.InBases(chests, c => ((float)c.x, (float)c.y), r);
        Program.Check(Names(l0) == "host's near,mine near", "BC6: no outpost left — the chest this member placed 44 tiles off (-32,30) is no base chest; a host's chest inside the base is one");
        w.AddOutpost(-30, 31, 1700000000, "호스트", out _);
        Program.Check(Names(w.InBases(chests, c => ((float)c.x, (float)c.y), r)) == "mine far,host's near,mine near" && w.InAnyBase(-32, 30, r), "BC6: with an outpost at (-30,31) the chest by it is a base chest");
        w.RemoveOutpost(w.Outposts[0]);
        Program.Check(!w.InAnyBase(-32, 30, r) && w.InAnyBase(0, 20, r) && !w.InAnyBase(0, 20.5f, r), "BC6: the outpost removed — not any more; the radius is the shared side's BaseChestRadius (20)");
        w.SetMain(-81, 32, 1700000000, "호스트");
        Program.Check(!w.InAnyBase(5, 5, r) && w.InAnyBase(-70, 30, r), "BC6: the main base moved — base chests follow it");
        Program.Check(AIBase_StandRadiusIsShared(), "BC6: AIBase.StandRadius is AIShareRules.BaseChestRadius (one rule for base chests on both sides)");
    }
    static bool AIBase_StandRadiusIsShared() => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBase.cs")).Contains("public const float StandRadius = AIShareRules.BaseChestRadius;")
        && System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBase.cs")).Contains("public static List<ChestMem> BaseChests() => Bases().InBases(KnownChests(), c => ((float)c.tile.x, (float)c.tile.y), StandRadius);");

    // 검수 review-3 H3 · 이동 재구축 3b B7 (BC7′): a base chest whose way was not found lately (the member's failure memory) does not keep
    // the member from making / placing its own; the record holds 3 minutes, lets go at once when a way is found (a plan, a recheck),
    // reads wherever the member stands; a walk there that failed is the walk failure's 45 s
    public static void RunChestRoutes()
    {
        var me = new GatherWayTests.Here(); me.M.B = (0, 0); var m = new AIWayMemory();
        bool Room(int x, int y, long openedUnix, int free, float now) { me.M.T = now; return !m.ChestWayAt(me, x, y).NoWay && (openedUnix == 0 || free > 0); }
        Program.Check(Room(5, 5, 0, 0, 0f), "BC7′: a never-opened base chest may have room (as before)");
        me.M.T = 0f; m.NotePlanNone(me, 5, 5, "목표 쪽 도구 부족 벽 22개", "chest:5,5", (1, 2), false, 1);
        var w = m.ChestWayAt(me, 5, 5);
        Program.Check(w.NoWay && w.HasFrom && w.FromX == 1 && w.FromY == 2 && w.Why == "목표 쪽 도구 부족 벽 22개" && w.AtUnix == me.Unix,
            "BC7′: a way not found — the chest's way says when, where the member stood and the walk's words");
        Program.Check(!Room(5, 5, 0, 0, 179f) && !Room(5, 5, 1700000000, 4, 150f) && Room(5, 5, 0, 0, 181f), "BC7′: not counted as room for 3 minutes, then it counts again");
        // noted again 5 s on: the clock starts again
        me.M.T = 200f; m.NotePlanNone(me, 5, 5, "x", "chest:5,5", (1, 2), false, 1); me.M.T = 206f; m.NotePlanNone(me, 5, 5, "y", "chest:5,5", (1, 2), false, 1);
        Program.Check(!Room(5, 5, 0, 0, 206f + 179f) && Room(5, 5, 0, 0, 206f + 181f), "BC7′: noted again 5 s on — the 3 minutes from the last");
        // the map round it changed, a better tool: still no way (a recheck's due, not a release); a recheck that found a way: room again
        me.M.T = 400f; var r = m.NotePlanNone(me, 5, 5, "x", "chest:5,5", (1, 2), false, 1);
        me.M.Fill(0, 0, 10, 10, WayRing.Walk); me.M.ToolV = 90; bool held = !Room(5, 5, 0, 0, 420f);
        me.M.B = (200, 0); bool far = !Room(5, 5, 0, 0, 421f); me.M.B = (0, 0);
        bool recheck = m.RecheckResult(r, true, me) && Room(5, 5, 0, 0, 422f) && r.ReleasedBy == "recheck";
        me.M.T = 500f; var r2 = m.NotePlanNone(me, 5, 5, "x", "chest:5,5", null, false, 1); m.FoundWay(me, 5, 5);
        Program.Check(held && far && recheck && Room(5, 5, 0, 0, 501f) && r2.ReleasedBy == "found",
            $"BC7′: the map round it changed and a better tool alone keep it ({held}); the body far still reads it (a fact read: {far}); a recheck's way lets it go ({recheck}); a way found lets it go");
        // a walk to the chest that failed (the take's walk, at its offered cell): the walk failure's 45 s, no recheck of it
        var m2 = new AIWayMemory(); me.M.T = 0f;
        var fr = m2.Note(WayPlace.Tile(7, 7, 0f, false, "take:3:Wood"), WayReason.Failed, "k", new WayEvidence { Blocks = "상자로 가지 못함: 막힘" }, WayNotes.ActOther, "실패: 상자로 가지 못함", 0f, me.Unix);
        me.M.T = 44f; bool fw = m2.ChestWayAt(me, 7, 7).NoWay && m2.ChestWayAt(me, 7, 7).Why == "상자로 가지 못함: 막힘"; me.M.T = 46f; bool fgone = !m2.ChestWayAt(me, 7, 7).NoWay;
        me.M.T = 1f; bool noRecheck = m2.RecheckPick(me, 99, 10).Count == 0;
        Program.Check(fw && fgone && noRecheck, $"BC7′: a walk to the chest that failed — no way for 45 s ({fw} {fgone}), not rechecked ({noRecheck})");
        // the stamp and the first end by time: the one-cell PlanNone / Failed records only
        var m3 = new AIWayMemory(); me.M.T = 0f; int v0 = m3.ChestVer;
        m3.NoteTripStop(me, (90, 0), (10, 0), (20, 0), 70, "x", "k"); m3.Note(WayPlace.Gate(3, 3, 0), WayReason.DeadEnd, "", new WayEvidence(), 1, "막다른 길", 0f, me.Unix);
        int v1 = m3.ChestVer; m3.NotePlanNone(me, 5, 5, "x", "chest:5,5", null, false, 1); int v2 = m3.ChestVer; me.M.T = 10f; m3.NotePlanNone(me, 6, 6, "x", "chest:6,6", null, false, 1);
        float e1 = m3.ChestExpiry(20f); int v25 = m3.ChestVer; m3.FoundWay(me, 5, 5); int v3 = m3.ChestVer; float e2 = m3.ChestExpiry(20f);
        var r6 = m3.PlanNoneFact(me, 6, 6, false); int v35 = m3.ChestVer; m3.RecheckResult(r6, true, me); int v4 = m3.ChestVer;
        var m4 = new AIWayMemory(); me.M.T = 0f; m4.NoteTakeWalk(me, 9, 9, "상자로 가지 못함", WayNotes.ActOther); m4.NotePlanNone(me, 1, 1, "x", "chest:1,1", null, false, 1);
        float e3 = m4.ChestExpiry(1f);
        Program.Check(v1 == v0 && v2 > v1 && v3 > v25 && v4 > v35 && e1 == 180f && e2 == 190f && float.IsPositiveInfinity(m3.ChestExpiry(200f)) && e3 == 45f,
            $"BC7′: ChestVer moves at a one-cell PlanNone noted and at its let-go (found, recheck), not at a far walk's stop or an exit's dead end ({v0} {v1} {v2} / {v25}→{v3} / {v35}→{v4}); ChestExpiry is the earliest end of their time, a walk failure's 45 s too ({e1} {e2} {e3})");
        string bas = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBase.cs")).Replace("\r\n", "\n");
        string st = bas.Substring(bas.IndexOf("internal static int StoredTakeNoRoute(", StringComparison.Ordinal), 700);
        Program.Check(!st.Substring(0, st.IndexOf("\n    }", StringComparison.Ordinal)).Contains("AIChestWay.NotFound") && !bas.Contains("ChestRouteBook") && !bas.Contains("chestRoutes"),
            "BC7′ wiring: StoredTakeNoRoute notes no way (the walk failure is the way layer's), AIBase keeps no chest route book");
        TakeWalk(bas);
    }

    // BC8 (이동 재구축 3b B8, HEAD 결정 11절 17): a take's walk to a chest that failed is a walk failure at the chest's cell, noted by
    // StoredTakeNoRoute too — a take inside another run (the base widening's) whose end never reaches the entrance; the entrance's end of
    // the same take in the same frame is that record (one record, Count 1)
    static void TakeWalk(string bas)
    {
        var me = new GatherWayTests.Here(); me.M.B = (0, 0); var m = new AIWayMemory();
        var r = m.NoteTakeWalk(me, 8, 8, "상자로 가지 못함", WayNotes.ActOther);
        me.M.T = 44f; bool out44 = m.ChestWayAt(me, 8, 8).NoWay; me.M.T = 46f; bool back46 = !m.ChestWayAt(me, 8, 8).NoWay;
        me.M.T = 1f; bool kind = r.Reason == WayReason.Failed && m.RecheckPick(me, 99, 10).Count == 0;
        var m2 = new AIWayMemory(); me.M.T = 0f; var a = m2.NoteTakeWalk(me, 8, 8, "상자로 가지 못함", WayNotes.ActOther);
        var end = WayPlace.Tile(8, 8, 0f, false, "take:3:Wood");
        if (!AIWayMemory.TakeEndNoted(true, 77, 77, (8, 8), end)) m2.Note(end, WayReason.Failed, "상자로 가지 못함: 막힘", new WayEvidence(), WayNotes.ActOther, "실패", 0f, me.Unix);
        int failed = 0; foreach (var x in m2.Live) if (x.Reason == WayReason.Failed) failed++;
        bool once = failed == 1 && a.Count == 1;
        bool rule = !AIWayMemory.TakeEndNoted(false, 77, 77, (8, 8), end) && !AIWayMemory.TakeEndNoted(true, 76, 77, (8, 8), end) && !AIWayMemory.TakeEndNoted(true, 77, 77, (8, 9), end);
        string st = bas.Substring(bas.IndexOf("internal static int StoredTakeNoRoute(", StringComparison.Ordinal), 700);
        string wl = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIWayLayer.Memory.cs")), tg = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIWayLayer.Targets.cs"));
        bool wired = st.Contains("AIWayLayer.Memory.NoteTakeWalk(tile, walk != null ? walk.Reason : \"상자로 가지 못함\", walk, end, logKey);") && bas.Contains("r.NoRoute = routeCheck && AIChestWay.Of(new int2(x, y)).NoWay;")
            && wl.Contains("if (AIWayMemory.TakePreRecorded(s is TakeSkill, preId)) { e.WayId = preId; return; }")
            && wl.Contains("if (AIWayMemory.TakeEndNoted(s is TakeSkill, h.TakeFrame, Time.frameCount, h.TakeAt, place)) { e.WayId = h.TakeId; return; }")
            && tg.Contains("var r = h.Mem.NoteTakeWalk(NowHere(), chest.x, chest.y, why, ActOf(AIGoals.Goal.kind), noWayEnd, key, blk);") && tg.Contains("h.TakeAt = (chest.x, chest.y); h.TakeId = id; h.TakeFrame = Time.frameCount;");
        // opened or a way to it found (AIChestWay.Found → ChestFound): the walk failure at its cell lets go at once, with its way not found
        var m3 = new AIWayMemory(); me.M.T = 0f; m3.NoteTakeWalk(me, 8, 8, "상자로 가지 못함", WayNotes.ActOther); m3.NotePlanNone(me, 8, 8, "x", "chest:8,8", null, false, 1);
        me.M.T = 2f; bool held2 = m3.ChestWayAt(me, 8, 8).NoWay; int let = m3.ChestFound(me, 8, 8); bool opened = held2 && let == 2 && !m3.ChestWayAt(me, 8, 8).NoWay;
        string cw = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIChestWay.cs"));
        wired &= cw.Contains("internal static void Found(int2 tile) => AIWayLayer.Memory.ChestFound(tile);") && bas.Contains("AIChestWay.Found(t);   // opened: the chest was reached");
        Program.Check(out44 && back46 && kind && once && rule && wired && opened,
            $"BC8: StoredTakeNoRoute alone (a take inside another run) — the chest a walk failure: StoredRow's NoRoute 44 s, back at 46 s ({out44} {back46}), no PlanNone and no recheck ({kind}); the entrance's end of the same take this frame is that record — one, Count 1 ({once} {rule}); the chest opened or a way found lets the walk failure go at once ({opened}); wired ({wired})");
    }
}
