// FACILITYLINES: what the base facility ledger's lines are said with (Core/AIFacilityLines.cs, AIFacilityLedger.Blocked): the report's rows
// (state.world.base_gone), the fact in front of a blocked step's reason, the words once a chest is back, its contents picked up before the
// place goal ends (the goal's own code: PlacePlanScene), a press that put a facility down, the drops a place step picks up first; where the planner, the report and the place goal use them, read from the sources.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class FacilityLinesTests
{
    const string Chest = "InventoryChest", Anvil = "IronAnvil", Saw = "TableSaw", Pot = "CookingPot", Iron = "IronWorkBench", Wood = "WoodenWorkBench", Main = "base", Out = "tile:100,0";
    const long Noon = 1_796_958_000;   // the same day 12 minutes and 3 hours before it, in any time zone the tests run in here
    static void Check(bool ok, string what) => Program.Check(ok, "FACILITYLINES " + what);

    // a made-up world of now: the ledger, the bags, the ground, the chests, what is on a tile
    static FacilityFacts Facts(AIPlacedObjects book)
    {
        var f = new FacilityFacts
        {
            Book = book, Unix = Noon, NowMs = Noon * 1000, BaseOf = (x, y) => Math.Abs(x) <= 20 && Math.Abs(y) <= 20 ? Main : Math.Abs(x - 100) <= 20 && Math.Abs(y) <= 20 ? Out : null,
            KindOf = item => item.Contains("Chest") ? FacilityKind.Chest : FacilityKind.Station, Includes = new Dictionary<string, HashSet<string>> { { Iron, new HashSet<string> { Wood } } }, TileSure = (x, y) => true,
            Host = new Dictionary<string, int>(), BaseLabel = id => id == Main ? "본 기지" : "전초기지(tile:100,0)", TileWord = (x, y) => "", Ground = new List<FacilityDrop>(),
        };
        f.Members["ChatGPT"] = new Dictionary<string, int>(); f.Members["Gemini"] = new Dictionary<string, int>();
        return f;
    }
    static FacilityGone Line(AIPlacedObjects book, int n, string item, int x, int y, string state, string who, long ago)
    {
        var g = new FacilityGone { N = n, Item = item, X = x, Y = y, State = state, Who = who, At = Noon - ago };
        book.Gone.Add(g);
        return g;
    }
    static FacilityDrop Drop(string item, float x, float y, int n = 1) => new FacilityDrop { Item = item, X = x, Y = y, Count = n };

    public static void Run() { Rows(); Drops(); Blocked(); Placing(); Back(); Contents(); SpillsAndTidy(); PickUp(); WayToDrop(); Press(); Ground(); Answer(); Wiring(); }

    static void Rows()
    {
        var book = new AIPlacedObjects(); var f = Facts(book);
        var g = Line(book, 12, Anvil, 16, -4, FacilityGone.Wait, "enemy:CavelingBrute", 720); f.Members["ChatGPT"][Anvil] = 1;
        string t = AIFacilityLines.Line(f, g);
        Check(t == "f12 IronAnvil — 본 기지 tile:16,-4에서 12분 전 사라짐. 마지막으로 친 이: 적 CavelingBrute. 지금: ChatGPT 가방 1. 그 칸: 비어 있음. 놓기를 맡은 멤버: 없음.", t);
        g = Line(book, 13, Chest, 4, -7, FacilityGone.Wait, "none", 180); g.ClaimBy = "Gemini"; g.Items = Enumerable.Range(1, 14).ToDictionary(i => $"Item{i:00}", i => i); f.Ground = new List<FacilityDrop> { Drop(Chest, 5.3f, -6.1f), Drop(Chest, 9f, -7f) };
        t = AIFacilityLines.Line(f, g);
        Check(t == "f13 InventoryChest — 본 기지 tile:4,-7에서 3분 전 사라짐. 마지막으로 친 이: 모름. 지금: 그 칸 둘레 바닥 1. 그 칸: 비어 있음. 안에 있던 것(마지막으로 읽은 것): Item01 1·Item02 2 외 12종. 놓기를 맡은 멤버: Gemini.", t);
        g = Line(book, 9, Saw, 105, -2, FacilityGone.Host, "host", 1200); f.Host[Saw] = 1;
        t = AIFacilityLines.Line(f, g);
        Check(t == "f9 TableSaw — 전초기지(tile:100,0) tile:105,-2에서 20분 전 호스트가 뗌. 지금: 호스트 가방 1.", t);
        g = Line(book, 7, Pot, 0, -3, FacilityGone.Wait, AIFacilityLedger.Unseen, 5000); g.LastWhy = FacilityGone.Ended; g.LastBy = "Grok"; f.TileWord = (x, y) => "Furnace가 있음";
        t = AIFacilityLines.Line(f, g);
        Check(t == "f7 CookingPot — 본 기지 tile:0,-3에서 못 보는 사이 사라짐. 지금: 보이는 곳에 없음. 그 칸: Furnace가 있음. 앞서 맡은 Grok의 계획이 끝났으나 서지 않음.", t);
        g.Who = "ai:Grok"; f.TileWord = (x, y) => null; string ai = AIFacilityLines.Line(f, g); g.Who = "host-blast"; string blast = AIFacilityLines.Line(f, g);
        Check(ai.Contains("83분 전 사라짐. 마지막으로 친 이: Grok.") && ai.Contains("그 칸: 미확인.") && blast.Contains("마지막으로 친 이: 호스트(폭발)."), $"a member's shot, the host's bomb, a tile not loaded ({ai})");

        // T20: the plain store took it from the member's bag into a chest: the line stays, its now is the chest
        f.TileWord = (x, y) => ""; f.Members["ChatGPT"].Clear(); f.InChests = (id, item) => id == Main && item == Anvil ? new List<(int x, int y, int n)> { (5, 3, 1), (7, 3, 1), (9, 3, 1), (11, 3, 2) } : new List<(int x, int y, int n)>();
        t = AIFacilityLines.Line(f, book.Gone[0]);
        Check(t.Contains("지금: 기지 상자 chest:5,3 1·chest:7,3 1·chest:9,3 1 외 상자 1개. 그 칸:") && book.Gone[0].State == FacilityGone.Wait, $"T20 stored: the row's now is the base's chests ({t})");

        // the report's rows, by number; one the host has is left out while another does its work
        book = new AIPlacedObjects(); f = Facts(book); Check(AIFacilityLines.Lines(f) == null, "no line: no rows");
        Line(book, 1, Wood, 1, 1, FacilityGone.Host, "host", 60); Line(book, 2, Chest, 2, 1, FacilityGone.Host, "host", 60); Line(book, 3, Chest, 3, 1, FacilityGone.Wait, "none", 60); Line(book, 4, Saw, 4, 1, FacilityGone.Host, "host", 60);
        string Heads() => string.Join(" ", AIFacilityLines.Lines(f).ConvertAll(x => x.Substring(0, x.IndexOf(' '))));
        string all = Heads(); book.Stand(9, 9, Iron, 5); book.Stand(100, 0, Saw, 5); string bench = Heads(); book.Stand(8, 8, "CopperChest", 5); string chest = Heads();
        Check(all == "f1 f2 f3 f4" && bench == "f2 f3 f4" && chest == "f3 f4", $"4-1 what the host has is left out while a facility of the same base does its work: one whose list has it, another chest; one in another base does not ({all} / {bench} / {chest})");
        var w = new ReportWorldFacts { BaseGone = new[] { "f1 a\"b", "f2 c" } };
        Check(AIReportWorld.BaseGoneField(w, s => s.Replace("\"", "\\\"")) == "\"base_gone\":[\"f1 a\\\"b\",\"f2 c\"]," && AIReportWorld.BaseGoneField(new ReportWorldFacts(), s => s) == "" && AIReportWorld.BaseGoneField(new ReportWorldFacts { BaseGone = new string[0] }, s => s) == "",
            "4-1 state.world.base_gone: a list of the rows; no row, no field");
    }

    // L4: a drop counts in one line's now
    static void Drops()
    {
        var book = new AIPlacedObjects(); var f = Facts(book); int Of(FacilityGone g) { var m = Regex.Match(AIFacilityLines.Line(f, g), @"그 칸 둘레 바닥 (\d+)"); return m.Success ? int.Parse(m.Groups[1].Value) : 0; }
        var a = Line(book, 22, Chest, 5, -12, FacilityGone.Wait, "none", 60); var b = Line(book, 23, Chest, 6, -12, FacilityGone.Wait, "none", 60);
        f.Ground = new List<FacilityDrop> { Drop(Chest, 4.6f, -12f), Drop(Chest, 5.2f, -11.5f), Drop(Chest, 6.3f, -12f), Drop(Chest, 7f, -13f), Drop("Wool", 5, -12) };
        Check(Of(a) == 2 && Of(b) == 2, $"L4 four chests on the ground round two lines: two and two, not four each ({Of(a)}/{Of(b)})");
        b.ClaimBy = "Grok"; var h = Line(book, 24, Chest, 6, -13, FacilityGone.Host, "host", 60); f.Ground.Add(Drop(Chest, 6f, -17f));
        Check(Of(a) == 2 && Of(b) == 2 && Of(h) == 1, $"L4 a line another member's plan has keeps its own; what the host took off gets only a drop no waiting line has round it ({Of(a)}/{Of(b)}/{Of(h)})");
        var row = new AIPlacedObjects(); f = Facts(row); row.Stand(5, -12, Chest, 5); Line(row, 23, Chest, 6, -12, FacilityGone.Wait, "none", 60); f.Ground = new List<FacilityDrop> { Drop(Chest, 5, -12), Drop(Chest, 6, -12) };
        string t = new AIFacilityLedger().Blocked(f, new FacilityNeed { Named = true, Item = Chest, X = 5, Y = -12, Base = Main }, () => new HashSet<(int x, int y, string item)>());
        Check(t.EndsWith("(지금 그 칸 둘레 바닥 1)."), $"L4 a row just found empty, no line yet: its own drop alone ({t})");
    }

    // T17: the fact of a gone facility the blocked step needs
    static void Blocked()
    {
        var book = new AIPlacedObjects(); var f = Facts(book); var rules = new AIFacilityLedger(); var standing = new HashSet<(int x, int y, string item)>();
        var g = Line(book, 12, Anvil, 16, -4, FacilityGone.Host, "host", 720); f.Host[Anvil] = 1;
        FacilityNeed Work(string at = Main) => new FacilityNeed { Makes = item => item == Anvil || item == "CopperAnvil", Base = at };
        FacilityNeed Named(string item, int x, int y) => new FacilityNeed { Named = true, Item = item, X = x, Y = y, Base = Main };
        string Say(FacilityNeed n) => rules.Blocked(f, n, () => standing);
        string t = Say(Work()), named = Say(Named(Anvil, 16, -4));
        Check(t == "(16,-4)에 있던 IronAnvil을 호스트가 들고 있음(12분 전부터)." && named == t && Say(Named(Anvil, 1, 1)) == "" && Say(new FacilityNeed { Base = Main }) == "" && Say(new FacilityNeed { Makes = x => x == Pot, Base = Main }) == "", $"T17 the host has it: said for a craft it makes, and for a where that names it ({t})");
        g.State = FacilityGone.Wait; g.Who = "enemy:CavelingBrute"; f.Members["ChatGPT"][Anvil] = 1; f.Host.Clear(); t = Say(Work()); g.Who = "host"; string host = Say(Work()); g.Who = AIFacilityLedger.Unseen; string unseen = Say(Work());
        Check(t == "(16,-4)에 있던 IronAnvil이 12분 전 사라짐(지금 ChatGPT 가방 1)." && host == "(16,-4)에 있던 IronAnvil을 12분 전 호스트가 뗌(지금 ChatGPT 가방 1)." && unseen == "(16,-4)에 있던 IronAnvil이 못 보는 사이 사라짐(지금 ChatGPT 가방 1).", $"T17 it waits: when, and where it is now ({t} / {host})");
        // broken by an enemy and picked up by the host: when it broke and where it is, not since when the host has it
        g.Who = "enemy:CavelingBrute"; f.Members["ChatGPT"].Clear(); f.Host[Anvil] = 1; string picked = Say(Work());
        // taken off by the host, its bag empty since (stored in a base not read now)
        g.State = FacilityGone.Host; g.Who = "host"; f.Host.Clear(); f.InChests = (id, item) => item == Anvil ? new List<(int x, int y, int n)> { (5, 3, 1) } : new List<(int x, int y, int n)>(); string stored = Say(Work()); f.InChests = (id, item) => new List<(int x, int y, int n)>();
        Check(picked == "(16,-4)에 있던 IronAnvil이 12분 전 사라짐(지금 호스트 가방 1)." && stored == "(16,-4)에 있던 IronAnvil을 12분 전 호스트가 뗌(지금 기지 상자 chest:5,3 1).", $"O2-4 · A2-4 held only what the host took off itself and has now ({picked} / {stored})");
        g.State = FacilityGone.Wait; g.Who = AIFacilityLedger.Unseen;
        // another that does the work stands in the base: not said, but for a where that names the gone one
        book.Stand(3, 3, "CopperAnvil", 5); standing.Add((3, 3, "CopperAnvil"));
        Check(Say(Work()) == "" && Say(Named(Anvil, 16, -4)) != "" && Say(Work(Out)) == "", "T17 another anvil stands there: only a step that names the gone one is told");
        standing.Clear(); Check(Say(Work()) != "", "… the ledger's row alone does not count: it must stand now");
        // taken off in the middle of the work, before a look has settled it
        book = new AIPlacedObjects(); f = Facts(book); book.Stand(16, -4, Anvil, 5);
        f.Dead = new[] { new FacilityDeath { X = 16, Y = -4, Item = Anvil, Who = "host", Host = new Dictionary<string, int>() } }; f.Host[Anvil] = 1; t = Say(Work()); f.Host.Clear(); f.Ground = new List<FacilityDrop> { Drop(Anvil, 16, -4) }; string lying = Say(Work());
        standing.Add((16, -4, Anvil));
        Check(t == "(16,-4)에 있던 IronAnvil을 호스트가 들고 있음(방금부터)." && lying == "(16,-4)에 있던 IronAnvil을 방금 호스트가 뗌(지금 그 칸 둘레 바닥 1)." && Say(Work()) == "" && Say(Named(Anvil, 16, -4)) == "", $"T17 gone this moment, no line yet: said the same way; standing: nothing ({t} / {lying})");
        standing.Clear(); f.Dead[0].Who = "enemy:CavelingBrute"; f.Ground.Clear(); f.Host[Anvil] = 1; string enemy = Say(Work());
        Check(enemy == "(16,-4)에 있던 IronAnvil이 방금 사라짐(지금 호스트 가방 1).", $"T17 … broken by an enemy, already in the host's bag: as its line will say ({enemy})");
        // an outpost's line while the member is in the main base with none
        book = new AIPlacedObjects(); f = Facts(book); standing.Clear(); Line(book, 1, Anvil, 101, 0, FacilityGone.Wait, "none", 60); Line(book, 2, "CopperAnvil", 5, 5, FacilityGone.Wait, "none", 60);
        Check(Say(Work()).StartsWith("(5,5)에 있던 CopperAnvil") && Say(Work(Out)).StartsWith("(101,0)에 있던 IronAnvil"), "the lines of the member's own base first");
        Check(Say(new FacilityNeed { Named = true, X = 5, Y = 5, Base = Main }) == "", "a chest named by its tile alone is no anvil's");

        // in front of the reason, whichever way it is said; what the step is classed as stays
        StepResult R(string fact) { var r = AIStepResult.Decide(new StepEndIn { Path = StepPath.CannotStart, Step = "craft IronSword 1", GoalDo = "craft", Detail = "제작대를 보지도 기억하지도 않았음" }); r.Facility = fact; return r; }
        var with = R("(16,-4)에 있던 IronAnvil을 호스트가 들고 있음(12분 전부터)."); var plain = R("");
        Check(AIStepResult.EffectiveWhat(with) == "(16,-4)에 있던 IronAnvil을 호스트가 들고 있음(12분 전부터). 제작대를 보지도 기억하지도 않았음" && AIStepResult.EffectiveWhat(plain) == plain.What && with.What == plain.What && with.Cls == plain.Cls && with.Trigger == plain.Trigger && with.Outcome == plain.Outcome
              && AIStepResult.WhyEnded(with, Noon).Contains("— (16,-4)에 있던") && AIStepResult.EventLine(with, true).Contains("— (16,-4)에 있던") && AIStepResult.EffectiveWhat(with.Copy()) == AIStepResult.EffectiveWhat(with) && AIStepResult.WithFacility("", "까닭") == "까닭" && AIStepResult.WithFacility(null, null) == null,
            "T17 the fact goes in front of the reason in every place it is said; What and the class are as without it");
    }

    // L3: a place step needs the item itself
    static void Placing()
    {
        var book = new AIPlacedObjects(); var f = Facts(book); var rules = new AIFacilityLedger(); var standing = new HashSet<(int x, int y, string item)>();
        Line(book, 12, Anvil, 16, -4, FacilityGone.Host, "host", 720); f.Host[Anvil] = 1;
        string Say(string item = Anvil, string at = Main, int have = 0, (int x, int y)? tile = null) => rules.Blocked(f, new FacilityNeed { Itself = true, Item = item, Makes = x => x == item, Base = at, Have = have, Named = tile.HasValue, X = tile?.x ?? 0, Y = tile?.y ?? 0 }, () => standing);
        string t = Say(); const string held = "(16,-4)에 있던 IronAnvil을 호스트가 들고 있음(12분 전부터).";
        Check(t == held && Say(tile: (16, -4)) == held && Say(tile: (5, 5)) == "" && Say(at: Out) == "" && Say(Saw) == "" && Say(at: null) == "", $"L3 placing what the host has: said for its base and for its own tile; not for another tile, another base or another item ({t})");
        book.Stand(3, 3, Anvil, 5); standing.Add((3, 3, Anvil));
        Check(Say() == held && Say(have: 1) == "" && Say(have: 1, tile: (16, -4)) == "", "L3 another one standing does not do for a placing; with one in the bag it is not what the step lacks");
        book = new AIPlacedObjects(); f = Facts(book); book.Stand(16, -4, Anvil, 5); f.Dead = new[] { new FacilityDeath { X = 16, Y = -4, Item = Anvil, Who = "host", Host = new Dictionary<string, int>() } }; f.Host[Anvil] = 1; standing.Clear();
        Check(Say() == "(16,-4)에 있던 IronAnvil을 호스트가 들고 있음(방금부터).", $"L3 taken off this moment, no line yet ({Say()})");
    }

    static void Back()
    {
        var items = Enumerable.Range(1, 8).ToDictionary(i => $"Item{i}", i => 1);
        var e = new FacilityEvent { Kind = FacilityChange.Moved, Item = Chest, Chest = true, ByMember = true, X = 4, Y = -7, ToX = 6, ToY = 6, Items = items, BagThen = new Dictionary<string, int> { { "Item1", 3 } } };
        var ground = new List<FacilityDrop> { Drop("Item5", 4, -7), Drop("Item5", 5, -7), Drop("Item6", 3, -6), Drop("Wool", 4, -7), Drop("Item7", 20, 20) }; var bag = new Dictionary<string, int> { { "Item1", 3 }, { "Item2", 1 }, { "Item3", 1 }, { "Wood", 9 } };
        string t = AIFacilityLines.ChestBack(e, ground, bag); e.BagThen = null; string unknown = AIFacilityLines.ChestBack(e, ground, bag);
        Check(t == "이 상자에 있던 것: Item1 1·Item2 1·Item3 1·Item4 1·Item5 1·Item6 1 외 2종. 지금 tile:4,-7 둘레 바닥에 2종, 내 가방에 늘어난 것 2종." && unknown.EndsWith("내 가방에 있는 것 3종."), $"2-4 a chest is back: what it held, how many kinds lie there and came into the bag since it broke ({t})");
        e.Items = new Dictionary<string, int>(); string empty = AIFacilityLines.ChestBack(e, ground, bag); e.Items = items; e.ByMember = false;
        Check(empty == "" && AIFacilityLines.ChestBack(e, ground, bag) == "", "2-4 an empty chest, or one the host put down: nothing");
    }

    static FacilityEvent PutBack(int x, int y, params string[] items) => new FacilityEvent { Kind = FacilityChange.Stands, Item = Chest, Chest = true, ByMember = true, X = x, Y = y, ToX = x, ToY = y, Items = items.ToDictionary(i => i, i => 1) };

    // L5: which drops are a put back chest's contents
    static void Contents()
    {
        var book = new AIPlacedObjects(); Line(book, 23, Chest, 6, -12, FacilityGone.Wait, "none", 60).Items = new Dictionary<string, int> { { "Wood", 3 }, { "IronSword", 1 } }; Line(book, 24, Iron, 6, -11, FacilityGone.Wait, "none", 60);
        FacilityDrop mine = Drop("Wood", 5, -12), its = Drop("Wood", 6.4f, -12), helm = Drop("IronHelm", 6.4f, -12), bench = Drop(Iron, 6, -11), other = Drop("Torch", 5, -12), far = Drop("Wood", 5, -20);
        var ground = new List<FacilityDrop> { mine, its, helm, bench, other, far }; var e = PutBack(5, -12, "Wood", "IronHelm", Iron);
        var got = AIFacilityLines.ContentsOf(book, ground, e, d => false);
        Check(got.SequenceEqual(new[] { mine, helm }), $"L5 of what the chest held, round its tile: not the drop nearer a waiting chest that held the item too, not another line's own facility, nothing else ({got.Count})");
        e.ByMember = false; bool none = AIFacilityLines.ContentsOf(book, ground, e, d => false).Count == 0; e.ByMember = true; e.Items = null;
        Check(none && AIFacilityLines.ContentsOf(book, ground, e, d => false).Count == 0, "L5 one the host put down, or its contents not known: none");
        // six chests side by side with the same things in them, put back a step each, nothing picked up between
        book = new AIPlacedObjects(); ground = new List<FacilityDrop>(); var taken = new HashSet<FacilityDrop>(); bool own = true;
        for (int i = 0; i < 6; i++) { Line(book, i + 1, Chest, i, 0, FacilityGone.Wait, "none", 60).Items = new Dictionary<string, int> { { "Wood", 1 } }; ground.Add(Drop("Wood", i + 0.3f, 0)); }
        for (int i = 0; i < 6; i++)
        {
            book.Gone.RemoveAt(0);
            got = AIFacilityLines.ContentsOf(book, ground, PutBack(i, 0, "Wood"), taken.Contains); own &= got.Count == 1 && got[0] == ground[i]; taken.UnionWith(got);
        }
        Check(own, "L5 six chests a plan puts back one by one: each step has its own chest's contents, also what an earlier step left lying");
    }

    static void SpillsAndTidy()
    {
        // Lines(f) merges Gone + Spills by N, handles BaseAt==null ("기지 밖"), !SpillSure, and LastWhy="ended"
        var book = new AIPlacedObjects();
        var f = Facts(book);
        Line(book, 2, Anvil, 16, -4, FacilityGone.Wait, "enemy:CavelingBrute", 60);
        var s1 = new FacilitySpill { N = 1, X = 4, Y = 5, Item = Chest, At = Noon - 30, Items = new Dictionary<string, int> { { "Wood", 3 }, { "Torch", 2 } } };
        var s3 = new FacilitySpill { N = 3, X = 50, Y = 50, Item = Chest, At = Noon - 20, Items = new Dictionary<string, int> { { "CopperOre", 5 } }, LastWhy = FacilityGone.Ended, LastBy = "Bob" };
        book.Spills.Add(s1); book.Spills.Add(s3);
        f.Ground = new List<FacilityDrop> { Drop("Wood", 4.2f, 5f, 3), Drop("Torch", 4f, 5.4f, 2), Drop("CopperOre", 50f, 50f, 5) };
        f.SpillSure = (x, y) => x == 4 && y == 5;
        var rows = AIFacilityLines.Lines(f);
        s1.LastWhy = FacilityGone.Ended; s1.LastBy = "Alice";
        string knownEnded = AIFacilityLines.SpillLine(f, s1, new List<FacilityDrop> { Drop("Wood", 4.2f, 5f, 3) });
        Check(rows != null && rows.Count == 3
            && rows[0].StartsWith("f1 InventoryChest 내용물 — 본 기지 tile:4,5 상자는 다시 섰으나 안에 있던 것 중 2종이 둘레 바닥에 남음(Torch 2·Wood 3). 줍기를 맡은 멤버: 없음.")
            && rows[1].StartsWith("f2 IronAnvil")
            && rows[2].StartsWith("f3 InventoryChest 내용물 — 기지 밖 tile:50,50 상자는 다시 섰으나 안에 있던 것(CopperOre 5)의 바닥 잔존 여부는 아직 확인 못 함. 이전 Bob의 줍기 계획이 끝남. 줍기를 맡은 멤버: 없음.")
            && knownEnded.EndsWith("이전 Alice의 줍기 계획이 끝났으나 바닥에 아직 남음. 줍기를 맡은 멤버: 없음."),
            $"SPILL Lines merges Gone+Spills by N, supports 기지 밖 and !SpillSure ({string.Join(" || ", rows ?? new List<string>())})");

        // Shared attribution: unrecovered Gone wins over Spill, ExcludeDrop excludes drops, two adjacent Spills never double-count
        var b2 = new AIPlacedObjects();
        Line(b2, 1, Chest, 5, 5, FacilityGone.Wait, "none", 60).Items = new Dictionary<string, int> { { "Wood", 2 } };
        var spA = new FacilitySpill { N = 2, X = 5, Y = 5, Item = Chest, Items = new Dictionary<string, int> { { "Wood", 2 }, { "Torch", 1 } } };
        var spB = new FacilitySpill { N = 3, X = 7, Y = 5, Item = Chest, Items = new Dictionary<string, int> { { "Torch", 1 } } };
        b2.Spills.Add(spA); b2.Spills.Add(spB);
        var dWood = Drop("Wood", 5f, 5f, 1);
        var dTorch = Drop("Torch", 6.2f, 5f, 1);
        var dGrave = Drop("Torch", 5f, 5f, 1);
        var attr = AIFacilityLines.AttributeSpillDrops(b2, new List<FacilityDrop> { dWood, dTorch, dGrave }, d => ReferenceEquals(d, dGrave));
        Check(attr[2].Count == 0 && attr[3].Count == 1 && ReferenceEquals(attr[3][0], dTorch),
            "SPILL AttributeSpillDrops gives ties to unrecovered Gone, applies exclude, and attributes overlapping drop to one spill");

        // SpillDropsInRange limits pickup drops to GroundTiles of requested (x, y) including overlapping 5..8 tile spills
        var bRange = new AIPlacedObjects();
        bRange.Spills.Add(new FacilitySpill { N = 1, X = 0, Y = 0, Item = Chest, Items = new Dictionary<string, int> { { "Wood", 1 } } });
        bRange.Spills.Add(new FacilitySpill { N = 2, X = 4, Y = 0, Item = Chest, Items = new Dictionary<string, int> { { "Torch", 2 } } });
        bRange.Spills.Add(new FacilitySpill { N = 3, X = 6, Y = 0, Item = Chest, Items = new Dictionary<string, int> { { "CopperOre", 1 } } });
        bRange.Spills.Add(new FacilitySpill { N = 4, X = 3, Y = 0, Item = Chest, Items = new Dictionary<string, int> { { "TinOre", 1 } }, ClaimBy = "Bob", ClaimSrc = "llm:B#1" });
        var dInNear = Drop("Torch", 2f, 0f, 1);
        var dOutFar = Drop("Torch", 7f, 0f, 1);
        var dOverlap6 = Drop("CopperOre", 3f, 0f, 1);
        var dOtherClaim = Drop("TinOre", 2f, 0f, 1);
        var inRange = AIFacilityLines.SpillDropsInRange(bRange, new List<FacilityDrop> { dInNear, dOutFar, dOverlap6, dOtherClaim }, 0, 0, "Alice");
        Check(inRange.Count == 2 && inRange.Contains(dInNear) && inRange.Contains(dOverlap6) && !inRange.Contains(dOutFar) && !inRange.Contains(dOtherClaim),
            $"SPILL SpillDropsInRange keeps only drops within GroundTiles of target across unclaimed/self-claimed spills ({inRange.Count})");

        // PickupOf, AssignSpills, ClaimSpills, and Answer(forget) on spills
        var pk = AIFacilityLines.PickupOf(new PlanStep("pickup", null, -1, "tile:5,5"));
        var pkBad = AIFacilityLines.PickupOf(new PlanStep("pickup", null, -1, "base"));
        var claimEv = AIFacilityLines.ClaimSpills(b2, "Alice", "llm:A#1", new List<FacilityPickup> { pk }, f.BaseOf);
        string forgetOther = AIFacilityLines.Answer(b2, 2, "Bob", null, null, f.BaseOf, out var eOther);
        string forgetSelfPlan = AIFacilityLines.Answer(b2, 2, "Alice", null, new List<FacilityPickup> { pk }, f.BaseOf, out var eSelf);
        string forgetOk = AIFacilityLines.Answer(b2, 2, "Alice", null, new List<FacilityPickup>(), f.BaseOf, out var eOk);
        Check(pk != null && pk.X == 5 && pk.Y == 5 && pkBad == null
            && claimEv.Count == 1 && claimEv[0].Kind == FacilityChange.SpillClaim && spA.ClaimBy == "Alice"
            && forgetOther == "gone f2: Alice의 계획에 줍기가 있음" && eOther == null
            && forgetSelfPlan == "gone f2: 네 계획에 이 잔존 내용물 줍기가 있어 지우지 않음" && eSelf == null
            && forgetOk == null && eOk != null && eOk.Kind == FacilityChange.SpillForgot && !b2.Spills.Contains(spA),
            "SPILL PickupOf / ClaimSpills / Answer(forget) obey claim and active-plan rules");

        // FacilityPile + PlacePlanScene: 1-time auto bag tidy wait does not call EndContents from CandidatesNow, resumes after tidy or times out at 6s
        var w = new PlacePlanScene.World(); var p = new PlacePlanScene.Entity { Index = 1 }; var obs = new PlacePlanScene.AIObservation();
        PlacePlanScene.SceneReset.All();
        PlacePlanScene.AIBrain.Goal = new PlacePlanScene.AIGoal { kind = GoalKind.Place, item = PlacePlanScene.ObjectID.Chest, count = 1, where = "tile:1,0", whereExplicit = true };
        PlacePlanScene.AIPlaceGoal.CurrentTarget = new PlacePlanScene.AIPlaceGoal.PlaceTarget { Ref = new PlaceRef { Kind = "tile", X = 1, Y = 0 }, Label = "(1,0)", Center = new Unity.Mathematics.int2(1, 0), ExactTile = true };
        PlacePlanScene.AIPlaceGoal.S.Start = 90f;
        PlacePlanScene.AIPlaceGoal.S.Placed.Add((PlacePlanScene.ObjectID.Chest, 100f, new Unity.Mathematics.int2(1, 0)));
        var woodDrop = Drop("Wood", 3, 0);
        PlacePlanScene.AIFacilityBook.Lying.Add(woodDrop);
        PlacePlanScene.AIBrain.Plans[new Unity.Mathematics.int2(3, 0)] = new PlacePlanScene.TunnelPlan(3);
        PlacePlanScene.AIPlaceGoal.RunNoteChestBack(PlacePlanScene.ObjectID.Chest, PutBack(3, 0, "Wood"), new List<FacilityDrop> { woodDrop });
        PlacePlanScene.AIBody.NoRoomFor.Add(PlacePlanScene.ObjectID.Wood);
        PlacePlanScene.AIBrain.AutoBagTidyPendingNow = true;
        PlacePlanScene.Time.realtimeSinceStartup = 100f;
        bool waitGoing = !PlacePlanScene.AIPlaceGoal.GoalDone(w, p, out _);
        var waitCands = PlacePlanScene.AIPlaceGoal.RunCandidatesNow(w, p, obs);
        bool stillWaiting = PlacePlanScene.AIPlaceGoal.S.Contents.WaitingTidy && PlacePlanScene.AIPlaceGoal.S.Contents.On && PlacePlanScene.AIFacilityBook.SyncSpillCalls == 0;
        // Tidy finishes and frees space -> resumes pickup with shifted clock
        PlacePlanScene.AIBrain.AutoBagTidyPendingNow = false;
        PlacePlanScene.AIBody.NoRoomFor.Clear();
        PlacePlanScene.Time.realtimeSinceStartup = 102f;
        bool resumedGoing = !PlacePlanScene.AIPlaceGoal.GoalDone(w, p, out _);
        var resumedCands = PlacePlanScene.AIPlaceGoal.RunCandidatesNow(w, p, obs);
        bool resumedOk = !PlacePlanScene.AIPlaceGoal.S.Contents.WaitingTidy && PlacePlanScene.AIPlaceGoal.S.Contents.TidyWaited && resumedCands.Count == 1 && resumedCands[0].key == "dig:3,0";
        Check(waitGoing && waitCands.Count == 0 && stillWaiting && resumedGoing && resumedOk,
            "SPILL TidyWait holds ContentsGoing without ending in CandidatesNow and resumes after auto bag tidy frees space");

        // Tidy wait 6s timeout ends with bag full and syncs spills
        PlacePlanScene.SceneReset.All();
        PlacePlanScene.AIBrain.Goal = new PlacePlanScene.AIGoal { kind = GoalKind.Place, item = PlacePlanScene.ObjectID.Chest, count = 1, where = "tile:1,0", whereExplicit = true };
        PlacePlanScene.AIPlaceGoal.CurrentTarget = new PlacePlanScene.AIPlaceGoal.PlaceTarget { Ref = new PlaceRef { Kind = "tile", X = 1, Y = 0 }, Label = "(1,0)", Center = new Unity.Mathematics.int2(1, 0), ExactTile = true };
        PlacePlanScene.AIPlaceGoal.S.Start = 90f;
        PlacePlanScene.AIPlaceGoal.S.Placed.Add((PlacePlanScene.ObjectID.Chest, 100f, new Unity.Mathematics.int2(1, 0)));
        PlacePlanScene.AIFacilityBook.Lying.Add(woodDrop);
        PlacePlanScene.AIPlaceGoal.RunNoteChestBack(PlacePlanScene.ObjectID.Chest, PutBack(3, 0, "Wood"), new List<FacilityDrop> { woodDrop });
        PlacePlanScene.AIBody.NoRoomFor.Add(PlacePlanScene.ObjectID.Wood);
        PlacePlanScene.AIBrain.AutoBagTidyPendingNow = true;
        PlacePlanScene.Time.realtimeSinceStartup = 100f;
        bool t0 = !PlacePlanScene.AIPlaceGoal.GoalDone(w, p, out _);
        PlacePlanScene.Time.realtimeSinceStartup = 106.1f;
        bool tTimeout = PlacePlanScene.AIPlaceGoal.GoalDone(w, p, out _);
        Check(t0 && tTimeout && PlacePlanScene.AIFacilityBook.SyncSpillCalls == 1,
            "SPILL TidyWait ends after 6s timeout and invokes SyncSpillsAfterContents");

        // Running auto bag tidy waits beyond 6s (7s+) without timing out and resumes after completion
        PlacePlanScene.SceneReset.All();
        PlacePlanScene.AIBrain.Goal = new PlacePlanScene.AIGoal { kind = GoalKind.Place, item = PlacePlanScene.ObjectID.Chest, count = 1, where = "tile:1,0", whereExplicit = true };
        PlacePlanScene.AIPlaceGoal.CurrentTarget = new PlacePlanScene.AIPlaceGoal.PlaceTarget { Ref = new PlaceRef { Kind = "tile", X = 1, Y = 0 }, Label = "(1,0)", Center = new Unity.Mathematics.int2(1, 0), ExactTile = true };
        PlacePlanScene.AIPlaceGoal.S.Start = 90f;
        PlacePlanScene.AIPlaceGoal.S.Placed.Add((PlacePlanScene.ObjectID.Chest, 100f, new Unity.Mathematics.int2(1, 0)));
        PlacePlanScene.AIFacilityBook.Lying.Add(woodDrop);
        PlacePlanScene.AIBrain.Plans[new Unity.Mathematics.int2(3, 0)] = new PlacePlanScene.TunnelPlan(3);
        PlacePlanScene.AIPlaceGoal.RunNoteChestBack(PlacePlanScene.ObjectID.Chest, PutBack(3, 0, "Wood"), new List<FacilityDrop> { woodDrop });
        PlacePlanScene.AIBody.NoRoomFor.Add(PlacePlanScene.ObjectID.Wood);
        PlacePlanScene.AIBrain.AutoBagTidyRunning = true;
        PlacePlanScene.Time.realtimeSinceStartup = 100f;
        bool runStart = !PlacePlanScene.AIPlaceGoal.GoalDone(w, p, out _);
        PlacePlanScene.Time.realtimeSinceStartup = 107.5f;
        bool runStillWaiting = !PlacePlanScene.AIPlaceGoal.GoalDone(w, p, out _) && PlacePlanScene.AIPlaceGoal.S.Contents.WaitingTidy && PlacePlanScene.AIFacilityBook.SyncSpillCalls == 0;
        PlacePlanScene.AIBrain.AutoBagTidyRunning = false;
        PlacePlanScene.AIBody.NoRoomFor.Clear();
        PlacePlanScene.Time.realtimeSinceStartup = 108f;
        bool runResumed = !PlacePlanScene.AIPlaceGoal.GoalDone(w, p, out _) && !PlacePlanScene.AIPlaceGoal.S.Contents.WaitingTidy && PlacePlanScene.AIPlaceGoal.S.Contents.TidyWaited;
        Check(runStart && runStillWaiting && runResumed,
            "SPILL TidyWait pauses timer indefinitely while auto bag tidy is running (7s+) and resumes cleanly");

        // First ContentsGoing with 0 alive drops still runs End(), SyncSpillsAfterContents, and ChestBack
        PlacePlanScene.SceneReset.All();
        PlacePlanScene.AIBrain.Goal = new PlacePlanScene.AIGoal { kind = GoalKind.Place, item = PlacePlanScene.ObjectID.Chest, count = 1, where = "tile:1,0", whereExplicit = true };
        PlacePlanScene.AIPlaceGoal.CurrentTarget = new PlacePlanScene.AIPlaceGoal.PlaceTarget { Ref = new PlaceRef { Kind = "tile", X = 1, Y = 0 }, Label = "(1,0)", Center = new Unity.Mathematics.int2(1, 0), ExactTile = true };
        PlacePlanScene.AIPlaceGoal.S.Start = 90f;
        PlacePlanScene.AIPlaceGoal.S.Placed.Add((PlacePlanScene.ObjectID.Chest, 100f, new Unity.Mathematics.int2(1, 0)));
        PlacePlanScene.AIPlaceGoal.RunNoteChestBack(PlacePlanScene.ObjectID.Chest, PutBack(3, 0, "Wood"), new List<FacilityDrop>());
        bool firstEmptyDone = PlacePlanScene.AIPlaceGoal.GoalDone(w, p, out string firstEmptyText);
        Check(firstEmptyDone && PlacePlanScene.AIPlaceGoal.S.Contents.Over && PlacePlanScene.AIFacilityBook.SyncSpillCalls == 1 && firstEmptyText.EndsWith(" · 1 chest(s), 0 left"),
            $"SPILL first ContentsGoing with 0 drops finishes, syncs spills, and attaches ChestBack ({firstEmptyText})");

        // First ContentsGoing with full bag and no tidy wait still runs End(), SyncSpillsAfterContents, and ChestBack
        PlacePlanScene.SceneReset.All();
        PlacePlanScene.AIBrain.Goal = new PlacePlanScene.AIGoal { kind = GoalKind.Place, item = PlacePlanScene.ObjectID.Chest, count = 1, where = "tile:1,0", whereExplicit = true };
        PlacePlanScene.AIPlaceGoal.CurrentTarget = new PlacePlanScene.AIPlaceGoal.PlaceTarget { Ref = new PlaceRef { Kind = "tile", X = 1, Y = 0 }, Label = "(1,0)", Center = new Unity.Mathematics.int2(1, 0), ExactTile = true };
        PlacePlanScene.AIPlaceGoal.S.Start = 90f;
        PlacePlanScene.AIPlaceGoal.S.Placed.Add((PlacePlanScene.ObjectID.Chest, 100f, new Unity.Mathematics.int2(1, 0)));
        PlacePlanScene.AIFacilityBook.Lying.Add(woodDrop);
        PlacePlanScene.AIPlaceGoal.RunNoteChestBack(PlacePlanScene.ObjectID.Chest, PutBack(3, 0, "Wood"), new List<FacilityDrop> { woodDrop });
        PlacePlanScene.AIBody.NoRoomFor.Add(PlacePlanScene.ObjectID.Wood);
        bool firstFullDone = PlacePlanScene.AIPlaceGoal.GoalDone(w, p, out string firstFullText);
        Check(firstFullDone && PlacePlanScene.AIPlaceGoal.S.Contents.Over && PlacePlanScene.AIFacilityBook.SyncSpillCalls == 1 && firstFullText.EndsWith(" · 1 chest(s), 1 left"),
            $"SPILL first ContentsGoing with full bag and no tidy finishes, syncs spills, and attaches ChestBack ({firstFullText})");

        // Replaced drop entity on floor refreshes c.Drops and enters WaitTidy instead of ending as empty
        PlacePlanScene.SceneReset.All();
        PlacePlanScene.AIBrain.Goal = new PlacePlanScene.AIGoal { kind = GoalKind.Place, item = PlacePlanScene.ObjectID.Chest, count = 1, where = "tile:1,0", whereExplicit = true };
        PlacePlanScene.AIPlaceGoal.CurrentTarget = new PlacePlanScene.AIPlaceGoal.PlaceTarget { Ref = new PlaceRef { Kind = "tile", X = 1, Y = 0 }, Label = "(1,0)", Center = new Unity.Mathematics.int2(1, 0), ExactTile = true };
        PlacePlanScene.AIPlaceGoal.S.Start = 90f;
        PlacePlanScene.AIPlaceGoal.S.Placed.Add((PlacePlanScene.ObjectID.Chest, 100f, new Unity.Mathematics.int2(1, 0)));
        var staleDrop = Drop("Wood", 3, 0);
        var freshDrop = Drop("Wood", 3, 0);
        PlacePlanScene.AIFacilityBook.Lying.Add(freshDrop);
        PlacePlanScene.AIBrain.Plans[new Unity.Mathematics.int2(3, 0)] = new PlacePlanScene.TunnelPlan(3);
        PlacePlanScene.AIPlaceGoal.RunNoteChestBack(PlacePlanScene.ObjectID.Chest, PutBack(3, 0, "Wood"), new List<FacilityDrop> { staleDrop });
        PlacePlanScene.AIBody.NoRoomFor.Add(PlacePlanScene.ObjectID.Wood);
        PlacePlanScene.AIBrain.AutoBagTidyPendingNow = true;
        PlacePlanScene.Time.realtimeSinceStartup = 100f;
        bool bounceWaiting = !PlacePlanScene.AIPlaceGoal.GoalDone(w, p, out _)
            && PlacePlanScene.AIPlaceGoal.S.Contents.WaitingTidy
            && PlacePlanScene.AIPlaceGoal.S.Contents.Drops.Contains(freshDrop)
            && !PlacePlanScene.AIPlaceGoal.S.Contents.Drops.Contains(staleDrop);
        PlacePlanScene.AIBrain.AutoBagTidyPendingNow = false;
        PlacePlanScene.AIBody.NoRoomFor.Clear();
        PlacePlanScene.Time.realtimeSinceStartup = 101f;
        bool bounceResumed = !PlacePlanScene.AIPlaceGoal.GoalDone(w, p, out _);
        var bounceCands = PlacePlanScene.AIPlaceGoal.RunCandidatesNow(w, p, obs);
        Check(bounceWaiting && bounceResumed && bounceCands.Count == 1 && bounceCands[0].key == "dig:3,0",
            "SPILL ContentsGoing refreshes live drops when tracked entity dies and waits for tidy before resuming");
        PlacePlanScene.SceneReset.All();
    }

    // L5: a place goal that put a chest back, run by its own GoalDone and CandidatesNow
    static void PickUp()
    {
        var w = new PlacePlanScene.World(); var p = new PlacePlanScene.Entity { Index = 1 }; var obs = new PlacePlanScene.AIObservation(); FacilityDrop near = null, far = null;
        const string Done = "Chest";
        void Scene(int spare = 0)
        {
            PlacePlanScene.SceneReset.All(); PlacePlanScene.AIBrain.Goal = new PlacePlanScene.AIGoal { kind = GoalKind.Place, item = PlacePlanScene.ObjectID.Chest, count = 1, where = "tile:1,0", whereExplicit = true };
            PlacePlanScene.AIPlaceGoal.CurrentTarget = new PlacePlanScene.AIPlaceGoal.PlaceTarget { Ref = new PlaceRef { Kind = "tile", X = 1, Y = 0 }, Label = "(1,0)", Center = new Unity.Mathematics.int2(1, 0), ExactTile = true };
            PlacePlanScene.AIPlaceGoal.S.Start = 90f; PlacePlanScene.AIPlaceGoal.S.Placed.Add((PlacePlanScene.ObjectID.Chest, 100f, new Unity.Mathematics.int2(1, 0)));
            if (spare > 0) PlacePlanScene.AIBody.Bag[PlacePlanScene.ObjectID.Chest] = spare;
            near = Drop("Wood", 3, 0); far = Drop("Torch", 6, 0); PlacePlanScene.AIFacilityBook.Lying.Add(near); PlacePlanScene.AIFacilityBook.Lying.Add(far);
            PlacePlanScene.AIBrain.Plans[new Unity.Mathematics.int2(3, 0)] = new PlacePlanScene.TunnelPlan(3);
            PlacePlanScene.AIPlaceGoal.RunNoteChestBack(PlacePlanScene.ObjectID.Chest, PutBack(3, 0, "Wood", "Torch"), new List<FacilityDrop> { near, far });
        }
        bool Ends(out string text) => PlacePlanScene.AIPlaceGoal.GoalDone(w, p, out text);
        void At(float x, float now) { PlacePlanScene.AIBody.PosValue = new Unity.Mathematics.float3(x, 0, 0); PlacePlanScene.Time.realtimeSinceStartup = now; }
        string Next() { var l = PlacePlanScene.AIPlaceGoal.RunCandidatesNow(w, p, obs); return string.Join("|", l.ConvertAll(c => c.key)); }

        Scene(spare: 2);
        bool going = !Ends(out _); string first = Next(); bool noProbe = !PlacePlanScene.AIPlaceGoal.EvaluatePlaceApproach(w, p, obs, PlacePlanScene.AIBrain.Goal, "", 0, 3).Eligible;
        At(3, 101f); string wait = Next();
        PlacePlanScene.AIFacilityBook.Lying.Remove(near); At(3, 102f); bool still = !Ends(out _); string none = Next(); bool asked = PlacePlanScene.AIGoals.ChecksAsked == 1; bool end = Ends(out string said);
        Check(going && first == "dig:3,0" && wait == "dropwait:3,0" && still, $"L5 placed: the goal goes on, walks to the nearest of its chest's contents and waits there for it to come into the bag ({first} / {wait})");
        Check(noProbe && none == "" && asked && end && said.Contains(Done) && said.EndsWith(" · 1 chest(s), 1 left"), $"L5 no way to the rest: the goal ends as placed, no other chest of the bag is put down, and the words are of then ({said})");
        Check(Ends(out string again) && again == said, "L5 its end reads the same when asked again");

        Scene(); going = !Ends(out _); At(3, 104f); going &= !Ends(out _); At(3, 106.9f); going &= !Ends(out _); At(3, 107.1f);
        Check(going && Ends(out said) && said.EndsWith("2 left"), "L5 beside one that does not come: over after 3 s of nothing picked up, counted from when it was reached; the placing is done all the same");
        Scene(); going = !Ends(out _); for (float t = 101f; t < 115f; t += 1f) { At(-20, t); going &= !Ends(out _); } At(-20, 115.1f);
        Check(going && Ends(out _), "L5 never reached: over 15 s after the start");
        Scene(); going = !Ends(out _); PlacePlanScene.AIFacilityBook.Lying.Clear(); At(0, 100.5f);
        Check(going && Ends(out said) && said.EndsWith("0 left"), "L5 all picked up, by it or by another member on the way: over at once");
        Scene(); PlacePlanScene.AIBody.NoRoomFor.Add(PlacePlanScene.ObjectID.Wood); going = !Ends(out _); PlacePlanScene.AIBody.NoRoomFor.Add(PlacePlanScene.ObjectID.Torch);
        Check(going && Ends(out _), "L5 no room in the bag for any of them: over");
        Scene(); PlacePlanScene.AIPlaceGoal.RunEndContents(w, "x"); going = !Ends(out _); PlacePlanScene.AIPlaceGoal.RunEndContents(w, "x");
        Check(going && Ends(out _), "L5 the script finds the walk blocked: over, the placing done; asked before the placing was done it ends nothing");
        // the plan's next step puts another one back: the step ends at once, and that step picks the contents up after its own
        Scene(); PlacePlanScene.AIPlanner.NextPutsBackNow = true; var left = PlacePlanScene.AIPlaceGoal.S.Contents; bool ends = Ends(out said) && PlacePlanScene.AIPlaceGoal.S.Contents == null && !said.Contains("chest(s)");
        PlacePlanScene.AIPlaceGoal.RunTakeLater(new PlacePlanScene.AIGoal { kind = GoalKind.Take }); bool kept = PlacePlanScene.AIPlaceGoal.S.Contents == null; PlacePlanScene.AIPlaceGoal.RunTakeLater(PlacePlanScene.AIBrain.Goal); bool taken = ReferenceEquals(PlacePlanScene.AIPlaceGoal.S.Contents, left);
        PlacePlanScene.AIPlaceGoal.RunNoteChestBack(PlacePlanScene.ObjectID.Chest, PutBack(5, 0, "Wood"), new List<FacilityDrop>()); PlacePlanScene.AIPlanner.NextPutsBackNow = false; going = !Ends(out _); PlacePlanScene.AIFacilityBook.Lying.Clear();
        Check(ends && kept && taken && going && Ends(out said) && said.Contains("2 chest(s)"), $"1-2 a chest a step: the contents wait for the last of them, through a step between that is no placing ({ends} {kept} {taken} {going})");
        Scene(); PlacePlanScene.AIPlanner.NextPutsBackNow = true; Ends(out _); PlacePlanScene.AIPlaceGoal.RunTakeLater(new PlacePlanScene.AIGoal { kind = GoalKind.Place, source = "llm:Alice#2" });
        Check(PlacePlanScene.AIPlaceGoal.S.Contents == null && PlacePlanScene.AIPlaceGoal.S.Later.pile == null, "1-2 another plan's goal: the contents stay where they lie");
        // two to place: the contents wait until both are down
        Scene(spare: 1); PlacePlanScene.AIBrain.Goal.count = 2; PlacePlanScene.AIPlaceGoal.CurrentTarget.ExactTile = false; bool more = !Ends(out _) && !PlacePlanScene.AIPlaceGoal.S.Contents.On;
        PlacePlanScene.AIPlaceGoal.S.Placed.Add((PlacePlanScene.ObjectID.Chest, 101f, new Unity.Mathematics.int2(2, 0))); PlacePlanScene.AIPlaceGoal.RunNoteChestBack(PlacePlanScene.ObjectID.Chest, PutBack(5, 0, "Wood"), new List<FacilityDrop>()); going = !Ends(out _); PlacePlanScene.AIFacilityBook.Lying.Clear();
        Check(more && going && Ends(out said) && said.Contains("2 chest(s)"), "L5 two chests in one goal: both down first, then the contents of both");
        PlacePlanScene.SceneReset.All();
    }

    // the destination approach of a place goal whose facility lies on the ground: it is to go to the drops GoDrop picks, and to hand back to it
    static void WayToDrop()
    {
        var w = new PlacePlanScene.World(); var p = new PlacePlanScene.Entity { Index = 1 }; var obs = new PlacePlanScene.AIObservation(); var book = new AIPlacedObjects();
        FacilityDrop named = Drop("Chest", 10, 0), near = Drop("Chest", 6, 0); PlacePlanScene.SceneReset.All();
        PlacePlanScene.AIBrain.Goal = new PlacePlanScene.AIGoal { kind = GoalKind.Place, item = PlacePlanScene.ObjectID.Chest, count = 1, where = "tile:10,0", whereExplicit = true };
        PlacePlanScene.AIPlaceGoal.CurrentTarget = new PlacePlanScene.AIPlaceGoal.PlaceTarget { Ref = new PlaceRef { Kind = "tile", X = 10, Y = 0 }, Label = "(10,0)", Center = new Unity.Mathematics.int2(10, 0), ExactTile = true };
        PlacePlanScene.AIPlaceGoal.Drops.Add((near, Line(book, 1, Chest, 6, 0, FacilityGone.Wait, "none", 60))); PlacePlanScene.AIPlaceGoal.Drops.Add((named, Line(book, 2, Chest, 10, 0, FacilityGone.Wait, "none", 60)));
        PlacePlanScene.AIFacilityBook.Lying.Add(near); PlacePlanScene.AIFacilityBook.Lying.Add(named);
        DestApproachProbe Probe(string sticky = "") => PlacePlanScene.AIPlaceGoal.EvaluatePlaceApproach(w, p, obs, PlacePlanScene.AIBrain.Goal, sticky, 0, 3);
        string Next() => string.Join("|", PlacePlanScene.AIPlaceGoal.RunCandidatesNow(w, p, obs).ConvertAll(c => c.key));
        var s = PlacePlanScene.AIPlaceGoal.S; var st = new DestApproachState();
        bool Begin(DestApproachProbe a, float dist, out bool back) => AIDestApproachRules.BeginBuild(st, 1, "craft", in a, dist, out _, out back, out _);

        var none = Probe(); bool clean = s.LastWhy.IsEmpty && s.Went.line == null;
        Check(none.Eligible && none.TargetKey == "place:drop:10,0" && none.X == 10 && none.RouteSteps == -1 && !none.CanActNow && !none.HasAlternative && none.DirectNamed && none.RouteWhy != "" && clean && Probe("place:drop:6,0").TargetKey == "place:drop:6,0",
            $"no way to any drop: the approach is to go to the first of them, or to the one it was going to; the asking writes nothing ({none.TargetKey} steps={none.RouteSteps} why='{none.RouteWhy}')");
        PlacePlanScene.AIFacilityBook.SpareInBase = true; bool directly = !Probe().HasAlternative; PlacePlanScene.AIBrain.Goal.whereExplicit = false; bool spare = Probe().HasAlternative; PlacePlanScene.AIFacilityBook.SpareInBase = false; bool alone = !Probe().HasAlternative; PlacePlanScene.AIBrain.Goal.whereExplicit = true;
        Check(directly && spare && alone, "1-3 no place named and one in a chest of the base: no approach to a drop with no way; the place named, or none elsewhere: the approach goes");
        bool on = Begin(none, 10f, out _);
        PlacePlanScene.AIBrain.Plans[new Unity.Mathematics.int2(6, 0)] = new PlacePlanScene.TunnelPlan(4); var way = Probe("place:drop:10,0"); clean = s.Went.line == null; bool off = !Begin(way, 10f, out bool back); string walk = Next();
        Check(on && off && back && way.TargetKey == "place:drop:6,0" && way.RouteSteps == 4 && way.RouteWhy == "" && clean && walk == "dig:6,0" && s.Went.line.N == 1, $"a way to one of them: handed back, and the goal walks to that very drop ({way.TargetKey} / {walk})");
        PlacePlanScene.AIBody.PosValue = new Unity.Mathematics.float3(10, 0, 0); var here = Probe(); string wait = Next();
        Check(here.Eligible && here.CanActNow && here.TargetKey == "place:drop:10,0" && wait == "dropwait:10,0", $"within the pickup reach of the first: handed back, the goal waits for it ({wait})");
        PlacePlanScene.AIBody.PosValue = Unity.Mathematics.float3.zero; PlacePlanScene.AIBrain.Plans.Clear();
        PlacePlanScene.AIBody.NoRoomFor.Add(PlacePlanScene.ObjectID.Chest); bool full = !Probe().Eligible; PlacePlanScene.AIBody.NoRoomFor.Clear();
        PlacePlanScene.AIBody.Bag[PlacePlanScene.ObjectID.Chest] = 1; string place = Probe("place:drop:10,0").TargetKey; PlacePlanScene.AIBody.Bag.Clear();
        PlacePlanScene.AIFacilityBook.Lying.Clear(); bool gone = !Probe().Eligible;
        Check(full && gone && place == "place:10,0", $"no room in the bag, or none lies there: no approach; one in the bag: the place's own tile again ({place})");
        PlacePlanScene.SceneReset.All();
    }

    // L1: a press put it down
    static void Press()
    {
        bool Down(int before, int have, bool facility = true, int presses = 1, uint then = 40, uint now = 90, bool stands = true) => AIPlaces.WentDown(before, have, facility, presses, then, now, () => stands);
        Check(Down(2, 1, stands: false) && Down(2, 1, facility: false, now: 40), "L1 the bag has one fewer: down, whatever it is");
        // two in the bag, the press taken, three of the ground picked up at once: 2 → 4 → 5, never below 2
        int before = 2, presses = 0, seenAt = -1; uint tick = 40, then = 0;
        foreach (var (at, have, taken, stands) in new[] { (0, 2, 40u, false), (1, 2, 40u, false), (2, 4, 90u, false), (3, 5, 90u, true), (4, 5, 90u, true) })
        {
            tick = taken;
            if (AIPlaces.WentDown(before, have, true, presses, then, tick, () => stands)) { seenAt = at; break; }
            if (presses == 0 && at == 1) { then = tick; before = Math.Max(before, have); presses++; }
        }
        Check(seenAt == 3 && presses == 1, $"L1 the same item comes into the bag as it goes down: seen as placed once it stands, at the first press ({seenAt})");
        Check(!Down(2, 2, stands: false) && !Down(2, 5, facility: false) && !Down(2, 2, presses: 0), "L1 nothing new on the spot, a tile item, or no press yet: not by what stands there");
        Check(!Down(2, 2, now: 40), "L1 one of the item another player put on that very tile first: the game took no placing of this member — not its own");
    }

    // T18: a drop round a line's tile counts as in the bag for a place step
    static void Ground()
    {
        var book = new AIPlacedObjects(); var f = Facts(book); var g = Line(book, 12, Anvil, 16, -4, FacilityGone.Wait, "none", 60); var near = Drop(Anvil, 17.4f, -3f); var ground = new List<FacilityDrop> { near, Drop(Anvil, 5, 5), Drop(Chest, 16, -4) };
        int N(string item, string baseId, string me) => AIFacilityLines.ForPlace(book, ground, item, baseId, me, f.BaseOf).Count;
        bool mine = N(Anvil, Main, "Gemini") == 1 && ReferenceEquals(AIFacilityLines.ForPlace(book, ground, Anvil, Main, "Gemini", f.BaseOf)[0].drop, near) && N(Anvil, Out, "Gemini") == 0 && N(Chest, Main, "Gemini") == 0 && N(Anvil, null, "Gemini") == 0;
        g.ClaimBy = "Grok"; bool others = N(Anvil, Main, "Gemini") == 0 && N(Anvil, Main, "Grok") == 1; g.ClaimBy = ""; g.State = FacilityGone.Host; bool held = N(Anvil, Main, "Gemini") == 0; g.State = FacilityGone.Wait;
        Line(book, 13, Anvil, 15, -4, FacilityGone.Wait, "none", 60); bool once = N(Anvil, Main, "Gemini") == 1;
        Check(mine && others && held && once, "T18 the drops of a place step: round a waiting line of its item and base; not a line another member's plan has; one drop is one, however many lines are near");
        // A1-6: a drop is the nearest line's; what that line's member goes for is no one else's
        g.ClaimBy = "Grok"; bool nearest = N(Anvil, Main, "Gemini") == 0 && N(Anvil, Main, "Grok") == 1; ground.Add(Drop(Anvil, 14f, -4f)); var its = AIFacilityLines.ForPlace(book, ground, Anvil, Main, "Gemini", f.BaseOf); g.ClaimBy = "";
        Check(nearest && its.Count == 1 && its[0].drop.X == 14f && its[0].line.N == 13, "A1-6 two lines side by side, the first another member's: the drop at its tile is left to it, the one at the second's is free");
        var edge = new AIPlacedObjects(); Line(edge, 1, Anvil, 20, 0, FacilityGone.Wait, "none", 60); Line(edge, 2, Anvil, 23, 0, FacilityGone.Wait, "none", 60); var between = new List<FacilityDrop> { Drop(Anvil, 22.6f, 0f) };
        int Of(string id) => AIFacilityLines.ForPlace(edge, between, Anvil, id, "Gemini", (x, y) => x <= 20 ? Main : Out).Count;
        Check(Of(Main) == 0 && Of(Out) == 1, "A1-6 the nearest line is another base's: not picked up for this one's");
        Check(AIFacilityLines.NoRoom(g) == "tile:16,-4 둘레 바닥에 IronAnvil이 있으나 가방에 빈 칸이 없어 주울 수 없음", "T18 no free slot: " + AIFacilityLines.NoRoom(g));

        PlanWorld W(int lying) { var w = new PlanWorld { Ground = (where, item) => item == Anvil ? (Main, lying) : ("", 0) }; w.Chests.Add(new PlanChest { Key = "5,3", X = 5, Y = 3, Items = { [Anvil] = 1 } }); return w; }
        var one = new List<PlanStep> { new PlanStep("place", Anvil, 1, "tile:16,-4") }; var two = new List<PlanStep> { new PlanStep("place", Anvil, 1, "tile:16,-4"), new PlanStep("place", Anvil, 1) };
        var a = AIPlanMaterials.Fill(one, W(1)); var b = AIPlanMaterials.Fill(two, W(1)); var c = AIPlanMaterials.Fill(one, W(0)); var short3 = AIPlanMaterials.Walk(new List<PlanStep> { new PlanStep("place", Anvil, 3) }, W(1));
        Check(!a.Inserted && !a.Before.Short && b.Inserts.Count == 1 && ReferenceEquals(b.Inserts[0].before, two[1]) && b.Inserts[0].steps[0].Text.Contains("chest:5,3") && !b.After.Short && c.Inserts.Count == 1 && short3.Direct[0].Have == 1 && short3.Direct[0].HaveText == "가방 0, 바닥 1",
            "T18 one on the ground and a spare in a chest: the ground's is picked up (no take put in); a second placing takes the chest's; none on the ground: the chest's");
        var give = AIPlanMaterials.Walk(new List<PlanStep> { new PlanStep("give", Anvil, 1, "host") }, W(1));
        Check(give.Short && AIPlaces.ShortFact(Anvil, 0, 1, false, 1) == "" && AIPlaces.ShortFact(Anvil, 1, 3, false, 1) == "가방에 IronAnvil 1개, 바닥에 1개, 3개 놓기 — 2개만 놓임" && AIPlaces.ShortFact(Anvil, 1, 3, false) == "가방에 IronAnvil 1개, 3개 놓기 — 1개만 놓임", "T18 only a place step picks it up; the goal's own note counts it");
        // Q1: which of them it goes for first
        var other = new FacilityGone { N = 1, X = 1, Y = 1, ClaimBy = "" }; var own = new FacilityGone { N = 2, X = 9, Y = 1, ClaimBy = "Gemini" };
        Check(AIFacilityLines.DropRank(own, "Gemini", 5, 5) < AIFacilityLines.DropRank(other, "Gemini", 5, 5) && AIFacilityLines.DropRank(other, "Gemini", 1, 1) < AIFacilityLines.DropRank(own, "Gemini", 1, 1) && AIFacilityLines.DropRank(other, "", 5, 5) == 2, "Q1 the drop of the tile it places on, then those of its own plan's lines, then the others");
        // A2-3: the next chest still on the ground counts as one to place (the base's placing mark goes on)
        PlacePlanScene.SceneReset.All(); PlacePlanScene.AIPlaceGoal.S.Start = 10f; PlacePlanScene.AIPlaceGoal.S.Placed.Add((PlacePlanScene.ObjectID.Chest, 12f, new Unity.Mathematics.int2(1, 0)));
        var goal = new PlacePlanScene.AIGoal { kind = GoalKind.Place, item = PlacePlanScene.ObjectID.Chest, count = 2, where = "base" }; var target = new PlacePlanScene.AIPlaceGoal.PlaceTarget { Label = "base" };
        bool Left() => PlacePlanScene.AIPlaceGoal.RunChestsLeft(new PlacePlanScene.World(), new PlacePlanScene.Entity { Index = 1 }, goal, target);
        bool empty = Left(); PlacePlanScene.AIPlaceGoal.DropsLying = 1; bool lies = Left(); goal.count = 1; bool enough = Left(); goal.count = 2; PlacePlanScene.AIPlaceGoal.DropsLying = 0; PlacePlanScene.AIBody.Bag[PlacePlanScene.ObjectID.Chest] = 1; bool inBag = Left(); PlacePlanScene.SceneReset.All();
        Check(!empty && lies && !enough && inBag, $"A2-3 one of two chests down, none in the bag: chests are left while one lies on the ground (nothing={empty} ground={lies} count met={enough} bag={inBag})");
        // where to stand for it: the pickup reach covers the drop from where the walk ends
        bool reach = true;
        foreach (var (px, py) in new[] { (16f, -4f), (16.4f, -3.6f), (15.6f, -4.4f) })
        {
            var st = AIPlaces.DropStands(16, -4, px, py, 1.4f);
            if (st.Count < 4 || st[0] != (16, -4)) reach = false;
            foreach (var s in st) { float d = (float)Math.Sqrt((s.x - px) * (s.x - px) + (s.y - py) * (s.y - py)), ends = AIPlaces.DropArrive(d, 1.4f); if (d + ends > 1.401f || ends < AIPlaces.DropArriveLeast || ends > AIPlaces.StandWalkArrive) reach = false; }
        }
        Check(reach, "T18 the stands for a drop: its own tile first, then the ones beside it; from the end of each walk it is within the pickup reach");
    }

    // T19: the answer as the mod reads it (the ledger's side: FACILITYLEDGER; the bridge's: protocol.test.mjs)
    static void Answer()
    {
        var a = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"keep\",\"gone\":{\"f12\":\" Forget \",\"f7\":\"leave\",\"F3\":\"forget\",\"f1234567\":\"forget\",\"f\":\"forget\",\"f2\":true,\"f999999\":\"forget\"}}}").Answer;
        Check(a.Gone.SequenceEqual(new[] { 12, 999999 }) && a.GoneBad.SequenceEqual(new[] { "f7", "F3", "f1234567", "f", "f2" }) && AIPlanProtocol.Read("{\"answer\":{\"decision\":\"keep\",\"gone\":[\"f12\"]}}").Answer.Gone == null && AIPlanProtocol.Read("{\"answer\":{\"decision\":\"keep\"}}").Answer.Gone == null,
            "T19 · L2 gone: f numbers with forget (case and spaces off); a bad key or value — leave too — is named, the rest goes on; no object → nothing");
    }

    static string Src(string rel) => Regex.Replace(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n"), @"//[^\n]*", "");

    static void Wiring()
    {
        string planner = Src("AIPlanner.cs"), result = Src("AIPlanner.StepResult.cs"), side = Src("AIPlanner.Facility.cs"), places = Src("AIPlaces.cs"), book = Src("AIFacilityBook.cs");
        int apply = planner.IndexOf("private static void Apply(World server", StringComparison.Ordinal), dropped = planner.IndexOf("if (reject != null || act == StaleAction.Drop", apply, StringComparison.Ordinal), gone = planner.IndexOf("ApplyGone(an, a.decision == \"set\" && act == StaleAction.Apply && !refusedAll ? cut > 0 ? steps.GetRange(0, cut) : steps : null);", apply, StringComparison.Ordinal), set = planner.IndexOf("S.Plan.Set(src, steps);", apply, StringComparison.Ordinal), claim = planner.IndexOf("FacilityClaim(src);", apply, StringComparison.Ordinal);
        Check(dropped > apply && gone > dropped && set > gone && claim > set && Regex.Matches(planner, @"\bFacilityClaim\(").Count == 1, "4-2 · 2-5 wiring: gone is applied whatever the decision, not of a dropped answer, before the plan is set; the claims once it is set");
        Check(planner.Contains("if (cut == 0) cutWhy = AIStepResult.WithFacility(FacilityFact(steps[0].Do, steps[0].Item, steps[0].Where, steps[0].Mode), cutWhy);") && result.Contains("if (r.Outcome == \"blocked\") r.Facility = FacilityFact(x.GoalDo, x.Ended?.Item,"), "2-8 wiring: the fact with the refusal of an answer's first step and with every blocked result");
        Check(book.Contains("ReadGround = tiles => ReadGround(server, tiles)") && book.Contains("var ground = ReadGround(server, chests.ConvertAll(e => (e.X, e.Y)));") && book.Contains("if (f.Book.Gone.Count > 0 || f.Book.Spills.Count > 0) Drops.AddRange(f.Ground);") && book.Contains("f.Ground = Drops.FindAll(d => Alive(server, d, out _));"), "the ground is read once a look, while there are lines or open spills, and shared, less what lies there no more");
        Check(places.Contains("if (have <= 0) { if (!GoDrop(server, player, curKey, g.item, t, res)) s.LastWhy") && places.Contains("if (noRoom != null) return noRoom;") && Src("AIPlanner.Materials.cs").Contains("w.Ground = FacilityGround;") && Src("AIPlanner.PlanShort.cs").Contains("w.Ground = FacilityGround;")
              && Src("AIActions.cs").Contains("[\"dropwait\"] = new AIAction { Make = c => new WaitSkill(c.waitSeconds) { Key = c.key } }") && Src("AIBrain.CraftScript.cs").Contains("k == \"dropwait\") && c.progress) return CraftRole.StationWalk;"), "T18 wiring: the check, the step and the plan's material walks see the same drops");
        string place = Src("AIPlace.cs"); int raise = place.IndexOf("_before = Math.Max(_before, have);", StringComparison.Ordinal);
        Check(raise > 0 && Regex.IsMatch(place, @"if \(secondary && !_pressSent\)\s*\{\s*_pressSent = true;\s*_before = Math\.Max\(_before, have\);\s*if \(_presses == 0\) _tookThen = PlacingTick\(server, player\);\s*_presses\+\+;") && Regex.Matches(place, @"\b_before = ").Count == 1 && place.Contains("inv.TryGetValue(_item, out _before);") && place.IndexOf("if (AIPlaces.WentDown(_before, have, _facility, _presses, _tookThen, _facility ? PlacingTick(server, player) : 0, () => Stands(server)))", StringComparison.Ordinal) is int down && down > 0 && down < raise
              && place.Contains("_facility = !FillMode && AIBasePlanPlace.SlotOccupantItem(server, _item);") && Regex.Matches(place, @"\.Find\(\w => OnSpot\(\w\.pos\)\) \?\?").Count == 2,
            "A1-3 · L1 wiring: right before each press the count to compare with goes up to what the bag has now, never down, and the first one notes the game's last placing of the member; the one on the spot is the one placed");
        Check(places.Contains("PlacedSinceStart(g.item) + 1 < g.count && ChestToPlace(server, player, g, Target(server, player, out _));") && places.Contains("have > 0 || DropCount(server, g.item, t) > 0;"), "A2-3 wiring: the chest just put down leaves more to place while one lies on the ground");
        Check(book.Contains("l.RemoveAll(o => !Alive(server, o.drop, out float3 at) || AIBasePlan.MoveDropAt(AIBody.TileOf(at), item));"), "A1-6 wiring: a drop a base design move looks for is left to it");
        Check(book.Contains("return placed = AIEdge.PlacedOn(server, tiles);") && !book.Contains("AIEdge.PlacedAt("), "A2-8 wiring: what stands on the lines' tiles is read once a report");
        Check(places.Contains("if (went >= 0) s.Went = (drops[went].drop, drops[went].line);") && places.Contains("s.Contents = null; s.ChestBack = \"\"; s.Went = default;") && places.Contains("!AIFacilityBook.Alive(server, went.drop, out _) ? went.line.N : 0;") && book.Contains("me, AIPlaceGoal.Picked(server, item), "),
            "Q1 wiring: the drop the goal went for is kept with its line, and its line goes with the placing once it lies there no more");
        Check(book.Contains("AIFacilityLines.AttributedGroundForCandidate(book, f.Ground, back.X, back.Y, back.Items, d => (d is Drop o && PutBack.Contains(o.E)) || IsExcludedGroundDrop(server, d));") && book.Contains("foreach (var d in its) PutBack.Add(((Drop)d).E);") && book.Contains("PutBack.Clear();"), "L5 wiring: a drop given out as one chest's contents uses shared attribution and is no other chest's");
        Check(book.Contains("AIInventory.Quantity(buf[i]) > 0") && !book.Contains("buf[i].amount > 0") && !book.Contains("SpillContextTiles") && !Src("Core/AIPlanProtocol.cs").Contains("ChestPointOtherField"),
            "SPILL wiring: Alive reuses AIInventory.Quantity, redundant SpillContextTiles and ChestPointOtherField are absent");
        Check(places.Contains("if (AIFacilityBook.PutsBack(g.item, t.Center) >= Math.Max(1, s.ShareCount0)) return null;") && places.IndexOf("if (AIFacilityBook.PutsBack(", StringComparison.Ordinal) < places.IndexOf("AIShareBoard.PlaceCheck(kind", StringComparison.Ordinal) && book.Contains("g.State == FacilityGone.Wait && g.ClaimBy == me && g.Item == name && AIBaseStockReader.BaseOf(g.X, g.Y) == id).Count;"),
            "2-2 wiring: a facility the member's plan puts back is none the base got new since its report: the one its step before put back does not take its place");
        Check(side.Contains("need.Itself = true; need.Item = p.Item; need.Base = p.Base;") && side.Contains("if (p.Exact) { need.Named = true; need.X = p.X; need.Y = p.Y; }"), "L3 wiring: a place step needs its own item, on the tile its where names or in the base it places in");
        string gather = Src("AIReportGather.cs"); int due = gather.IndexOf("AIBaseStockReader.ReadDue(server, \"report\");", StringComparison.Ordinal);
        Check(due > 0 && gather.IndexOf("F.BaseGone = AIFacilityBook.ReportLines(server);", StringComparison.Ordinal) > due && Src("AIReportWorld.Facts.cs").Contains("BaseGone = f.BaseGone,") && Src("Core/AIReportFourZone.cs").Contains("AIReportWorld.BaseGoneField(input.World, esc)") && Src("AIFirstRepair.cs").Contains("f.LineOpen = AIFacilityBook.HasLine(Item);"),
            "4-1 wiring: the rows are made after the report's base stock read; the repair station's own note asks for its line");
        Check(side.Contains("using (AIAgent.Enter(a))") && side.Contains("S.Plan.Keeps ?") && Src("AIFacilityBook.cs").Contains("f.PlanOf = AIPlanner.FacilityPlanOf;"), "2-5 wiring: a claim is held against the member's plan, running or held");
    }
}
