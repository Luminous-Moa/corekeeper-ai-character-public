// FACILITYLEDGER: the base facility ledger's rules (Core/AIFacilityLedger.cs) and its part of placed-objects.json (Core/AIPlacedObjects.cs
// gone · next · looked) on a made-up world: what is confirmed gone or standing, paired, taken by the host, put away or left to wait, a
// member's placing and its plan's claim, a lower facility, the first look, a gap or a restart, a base design move; the wiring read from
// the sources. A facility broken with a breaker named is seen dying, with the bags as they are then (World.Break).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class FacilityLedgerTests
{
    const string Chest = "InventoryChest", Pot = "CookingPot", Furnace = "Furnace", Iron = "IronWorkBench", Wood = "WoodenWorkBench", Scarlet = "ScarletWorkBench", Kiln = "SmelterKiln";
    const string Main = "base", Out = "tile:100,0";
    static readonly Dictionary<string, HashSet<string>> Lists = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
    {
        { Iron, new HashSet<string> { Wood, "CopperWorkbench", "TinWorkbench" } },
        { Scarlet, new HashSet<string> { Wood, "CopperWorkbench", "TinWorkbench", Iron } },
    };

    static void Check(bool ok, string what) => Program.Check(ok, "FACILITYLEDGER " + what);

    sealed class World
    {
        public AIPlacedObjects Book = new AIPlacedObjects();
        public AIFacilityLedger Rules = new AIFacilityLedger();
        public readonly HashSet<(int x, int y, string item)> Stand = new HashSet<(int x, int y, string item)>(), Ground = new HashSet<(int x, int y, string item)>();
        public readonly Dictionary<string, int> Host = new Dictionary<string, int>(), Gemini = new Dictionary<string, int>();
        public readonly List<FacilityDeath> Deaths = new List<FacilityDeath>();
        public readonly Dictionary<string, FacilityPlan> Plans = new Dictionary<string, FacilityPlan>();   // member → its plan now
        public readonly List<ShareBase> Bases = new List<ShareBase> { new ShareBase(Main, true, 0, 0), new ShareBase(Out, false, 100, 0) };
        public readonly HashSet<string> Away = new HashSet<string>();   // the bases not loaded
        public bool HostRead = true, Settled = true, StationsTold = true;
        public Func<int, int, bool> Sure = (x, y) => true;
        public long Now = 1_797_000_000_000;
        public List<FacilityEvent> Events = new List<FacilityEvent>(); public bool Changed;
        ShareBoard _board = new ShareBoard(); BaseStockState _stock = new BaseStockState(); BaseStationState _stations = new BaseStationState();

        public World(params (int x, int y, string item)[] stand) { foreach (var s in stand) Stand.Add(s); }
        public string BaseOf(int x, int y) => AIBaseStock.BaseOf(Bases, null, x, y);
        bool TileSure(int x, int y) => Sure(x, y) && !Away.Contains(BaseOf(x, y) ?? "");
        static FacilityKind Kind(string item) => item.Contains("Chest") ? FacilityKind.Chest : item.Contains("Torch") ? FacilityKind.None : FacilityKind.Station;
        public FacilityFacts Facts()
        {
            var f = new FacilityFacts
            {
                Book = Book, NowMs = Now, Unix = Now / 1000, BaseOf = BaseOf, KindOf = Kind, TileSure = TileSure, Includes = Lists, Items = AIFacilityLedger.ItemsOf(Book),
                Host = HostRead ? Host : null, Dead = Deaths.FindAll(d => Now - d.AtMs <= 10_000), PlanOf = m => Plans.TryGetValue(m, out var p) ? p : null,
                LastItems = (x, y, item) => _board.Chests.TryGetValue(AIPlaces.ObjectId("chest", item, x, y), out var c) && c.Opened ? new Dictionary<string, int>(c.Items) : null,
                ReadGround = tiles => Ground.Where(g => tiles.Exists(t => Math.Abs(t.x - g.x) <= AIFacilityLines.GroundTiles && Math.Abs(t.y - g.y) <= AIFacilityLines.GroundTiles)).Select(g => new FacilityDrop { X = g.x, Y = g.y, Item = g.item, Count = 1 }).ToList(),
            };
            f.Members["Gemini"] = Gemini;
            foreach (var b in Bases) f.Points[b.Id] = (b.X, b.Y);
            return f;
        }
        // a base stock read after ms, of these bases (none named: every one), as AIBaseStockReader.Read makes it: the base stock table's own
        // answer says whether a base's chests and stations were read. The events in one line
        public string Look(long after = 2000, params string[] only)
        {
            Now += after;
            var f = Facts();
            foreach (var b in Bases)
            {
                if (only.Length > 0 && Array.IndexOf(only, b.Id) < 0) continue;
                bool loaded = !Away.Contains(b.Id);
                var chests = new List<BoardChest>(); var stations = new List<BoardStation>(); var l = new FacilityLookBase { Id = b.Id, Settled = Settled && loaded };
                if (loaded)
                    foreach (var s in Stand)
                    {
                        if (BaseOf(s.x, s.y) != b.Id) continue;
                        l.Seen.Add(s);
                        if (Kind(s.item) == FacilityKind.Chest) { var c = new BoardChest { Key = AIPlaces.ObjectId("chest", s.item, s.x, s.y), X = s.x, Y = s.y, Free = 17, Slots = 18 }; c.Items["IronHelm"] = 1; chests.Add(c); }
                        else stations.Add(new BoardStation { Key = AIPlaces.ObjectId("station", s.item, s.x, s.y), Kind = s.item, X = s.x, Y = s.y, SeenMs = Now });
                    }
                var res = AIBaseStock.Apply(_board, _stock, b.Id, chests, loaded, TileSure, BaseOf, Now, l.Settled, 0, AIFacilityLedger.Count(f, b.Id, FacilityKind.Chest));
                var sres = AIBaseStationSync.Apply(_board, _stations, b.Id, stations, loaded, TileSure, BaseOf, Now, l.Settled, !StationsTold, AIFacilityLedger.Count(f, b.Id, FacilityKind.Station));
                l.ChestsRead = !res.Unloaded; l.StationsRead = !sres.Unloaded && !sres.Deferred;
                f.Bases.Add(l);
            }
            Events = Rules.Look(f, out Changed);
            return Words();
        }
        public string Looks(int n) { var l = new List<string>(); for (int i = 0; i < n; i++) { string s = Look(); if (s != "") l.Add(s); } return string.Join("|", l); }
        // a member's confirmed placing (the object stands, its row noted as AIPlacedObjectBook does)
        public string Place(int x, int y, string item, bool byMove = false, bool far = false, int picked = 0)
        {
            Stand.Add((x, y, item));
            Events = Rules.Placed(Facts(), x, y, item, "Gemini", picked, byMove, () => Stand, () => !far && Book.Note(x, y, item, "Gemini", AIPlacedObjects.Ai, Now / 1000, 0, new[] { (0, 0) }));
            return Words();
        }
        string Words() => string.Join("|", Events.ConvertAll(e => e.Text));
        public World Ready() { Look(); Look(); return this; }   // the first look, and one more to have the counts
        // who: seen dying by it, right after the last look (null: no one saw it)
        public void Break(int x, int y, string item, string who = null)
        {
            Stand.Remove((x, y, item));
            if (who == null) return;
            var d = new FacilityDeath { X = x, Y = y, AtMs = Now + 1, Item = item, Who = who, Items = item == Chest ? new Dictionary<string, int> { { "Wood", 4 } } : null, Host = HostRead ? new Dictionary<string, int>(Host) : null };
            d.Members["Gemini"] = new Dictionary<string, int>(Gemini);
            Deaths.Add(d);
        }
        // the game started again: the file read back, nothing remembered
        public void Restart() { AIPlacedObjects.TryRead(Book.Write(), out Book); Rules = new AIFacilityLedger(); _board = new ShareBoard(); _stock = new BaseStockState(); _stations = new BaseStationState(); Deaths.Clear(); Now += 60_000; }
        public string Row(int x, int y) { var o = Book.At(x, y); return o == null ? "" : $"{o.Item}/{o.By}/{o.Origin}"; }
        public string Lines() => string.Join(" ", Book.Gone.ConvertAll(g => $"f{g.N}:{g.State}"));
        // the facts of now with the ground round the lines
        public FacilityFacts Told() { var f = Facts(); foreach (var g in Book.Gone) f.Watched.Add((g.X, g.Y)); return f; }
        public int Rows => Book.Rows.Count(o => o.X != Always);   // but the two that always stand
    }
    // these stand in the main base, and a chest and a station that always do: no read of it finds none of a kind
    const int Always = -9;
    static World Fresh(params (int x, int y, string item)[] stand) { var w = new World(stand); w.Stand.Add((Always, -9, "CopperChest")); w.Stand.Add((Always, -8, "EggIncubator")); return w; }
    static World At(params (int x, int y, string item)[] stand) => Fresh(stand).Ready();
    // these alone: with the last of a kind gone the base stock table does not trust the first two reads
    static World Alone(params (int x, int y, string item)[] stand) => new World(stand).Ready();

    public static void Run() { Confirm(); Together(); Host(); Risen(); Struck(); PutBack(); Order(); Close(); PutDownAgain(); Settle(); Placing(); Claims(); Lower(); FirstLook(); Gaps(); Moves(); File(); Spills(); Wiring(); }

    // T1 · T2: moved, one of two moved, 2 s and two looks
    static void Confirm()
    {
        var w = At((1, 1, Chest), (3, 1, Chest));
        w.Break(1, 1, Chest); w.Stand.Add((5, 5, Chest));
        string a = w.Look(), b = w.Look(); bool saved = w.Changed; string c = w.Looks(3);
        Check(a == "" && b == "moved - InventoryChest (1,1) → (5,5)" && saved && !w.Changed && c == "" && w.Book.Gone.Count == 0 && w.Row(1, 1) == "" && w.Row(5, 5) == Chest + "//seen",
            $"T1 one tile empty and another has it, seen so twice → moved, no line ({b})");
        w = At((1, 1, Chest), (3, 1, Chest));
        w.Break(1, 1, Chest); w.Break(3, 1, Chest); w.Stand.Add((5, 5, Chest));
        a = w.Look(); b = w.Look();
        Check(a == "" && b == "moved - InventoryChest (1,1) → (5,5)|wait f1 InventoryChest (3,1) who=unseen" && w.Lines() == "f1:wait", $"T1 two tiles empty, one more stands → one moved, one line ({b})");
        w = At((1, 1, Pot));
        w.Break(1, 1, Pot);
        a = w.Look(); b = w.Look(300); c = w.Look(1699); string d = w.Look(1);
        Check(a == "" && b == "" && c == "" && d == "wait f1 CookingPot (1,1) who=unseen", $"T2 two empty looks 0.3 s apart are not enough: 2 s after the first one ({d})");
        w = At((1, 1, Pot));
        w.Break(1, 1, Pot); w.Look(); w.Stand.Add((1, 1, Pot)); a = w.Look(); w.Break(1, 1, Pot); b = w.Look();
        Check(a == "" && b == "" && w.Look() != "" && w.Book.Gone.Count == 1, "T2 seen again between: counted anew");
        // it goes a look before it is seen on its new tile: not judged alone meanwhile
        w = At((1, 1, Chest));
        w.Break(1, 1, Chest, "host"); a = w.Look(); w.Stand.Add((5, 5, Chest)); b = w.Look(); c = w.Look();
        Check(a == "" && b == "" && c == "moved - InventoryChest (1,1) → (5,5)", $"R2 the host breaks one and puts it down a look later → moved ({c})");
        // a walkable generator under another facility: one row a tile, nothing told
        w = At((1, 1, "UndergroundElectricityGenerator")); w.Stand.Add((1, 1, Furnace));
        Check(w.Looks(4) == "" && w.Row(1, 1).StartsWith("UndergroundElectricityGenerator"), "two facilities on one tile: the row kept, no line");
    }

    // the empty rows and the new facilities of a base settled in one look
    static void Together()
    {
        var w = At((1, 1, Pot), (3, 1, Furnace));
        w.Break(1, 1, Pot); w.Break(3, 1, Furnace); w.Stand.Add((3, 1, Pot)); w.Stand.Add((1, 1, Furnace));
        string a = w.Look(), b = w.Look(), c = w.Looks(3);
        Check(a == "" && b == "moved - CookingPot (1,1) → (3,1)|moved - Furnace (3,1) → (1,1)" && c == "" && w.Rows == 2 && w.Row(1, 1) == Furnace + "//seen" && w.Row(3, 1) == Pot + "//seen", $"two changed places → both moved in one look ({b})");
        w = At((1, 1, Pot), (3, 1, Furnace), (5, 1, Kiln));
        w.Break(1, 1, Pot); w.Break(3, 1, Furnace); w.Break(5, 1, Kiln); w.Stand.Add((3, 1, Pot)); w.Stand.Add((5, 1, Furnace));
        a = w.Look(); w.Stand.Add((1, 1, Kiln)); b = w.Look(); c = w.Look(); string d = w.Looks(3);
        Check(a == "" && b == "" && c == "moved - CookingPot (1,1) → (3,1)|moved - Furnace (3,1) → (5,1)|moved - SmelterKiln (5,1) → (1,1)" && d == "" && w.Rows == 3 && w.Lines() == "", $"three went round, the last put down a look later → all three once it is confirmed ({c})");
        // another facility put on the emptied tile by the host
        w = At((1, 1, Pot));
        w.Break(1, 1, Pot, "enemy:CavelingBrute"); w.Stand.Add((1, 1, Furnace)); a = w.Look(); b = w.Look(); var e = w.Events.Find(x => x.Item == Pot);
        Check(a == "" && b == "stands - Furnace (1,1)|wait f1 CookingPot (1,1) who=enemy:CavelingBrute" && e.Taken && e.Opened && w.Row(1, 1) == Furnace + "//seen" && w.Looks(3) == "", $"another facility on the tile: the new one written, a line for the old one whose tile is taken ({b})");
        // N4: the design slots of the tiles left
        string Slots() => string.Join(" ", w.Events.ConvertAll(x => $"{x.Item}:{AIFacilityLedger.OldSlot(w.Book, x, out string there)}{(there != "" ? "=" + there : "")}"));
        w = At((1, 1, Pot)); w.Break(1, 1, Pot); w.Stand.Add((1, 1, Furnace)); w.Look(); w.Look(); string taken = Slots();
        w = At((1, 1, Pot), (3, 1, Furnace)); w.Break(1, 1, Pot); w.Break(3, 1, Furnace); w.Stand.Add((3, 1, Pot)); w.Stand.Add((1, 1, Furnace)); w.Look(); w.Look(); string swap = Slots();
        w = At((1, 1, Pot)); w.Break(1, 1, Pot); w.Stand.Add((5, 5, Pot)); w.Look(); w.Look(); string moved = Slots();
        w = At((1, 1, Pot)); w.Break(1, 1, Pot); w.Look(); w.Look(); string opened = Slots();
        Check(taken == "Furnace:None CookingPot:Stands=Furnace" && swap == "CookingPot:Stands=Furnace Furnace:Stands=CookingPot" && moved == "CookingPot:LetGo" && opened == "CookingPot:Keep", $"1-4 two changed places, or another took the tile: no slot is let go or told free; an empty tile's is ({swap} / {moved} / {opened})");
        w = At((1, 1, Chest)); w.Break(1, 1, Chest, "host"); w.Host[Chest] = 1; w.Look(); w.Look(); w.Place(1, 1, Chest); w.Host[Chest] = 0; w.Stand.Add((5, 5, Chest)); w.Look(); string closes = w.Look();
        Check(closes == "moved f1 InventoryChest (1,1) → (5,5)" && Slots() == "InventoryChest:Stands=InventoryChest" && w.Row(1, 1) == Chest + "/Gemini/ai", $"1-5 the host puts its chest down after a member put a new one on the old tile: the new one's slot stays its ({closes})");
        // the line of its own tile first, whatever the order of the tiles
        w = At((3, 3, Chest), (5, 5, Chest));
        w.Break(3, 3, Chest, "host"); w.Break(5, 5, Chest, "host"); w.Host[Chest] = 2; w.Look(); a = w.Look();
        w.Host[Chest] = 0; w.Stand.Add((1, 1, Chest)); w.Stand.Add((3, 3, Chest)); w.Look(); b = w.Look();
        Check(a == "host f1 InventoryChest (3,3) who=host|host f2 InventoryChest (5,5) who=host" && b == "stands f1 InventoryChest (3,3)|moved f2 InventoryChest (5,5) → (1,1)" && w.Lines() == "",
            $"two taken off, one put back on its tile and one on an earlier new tile: the own tile's line first ({b})");
    }

    // T3 · T4 · T5: the host's bag, put away, left to wait
    static void Host()
    {
        var w = At((1, 1, Chest));
        w.Break(1, 1, Chest, "enemy:CavelingBrute"); w.Host[Chest] = 1; w.Look();
        string a = w.Look(), b = w.Looks(900);
        w.Host[Chest] = 0; w.Stand.Add((7, 7, Chest)); w.Look(); string c = w.Look();
        Check(a == "wait f1 InventoryChest (1,1) who=enemy:CavelingBrute" && b == "" && c == "moved f1 InventoryChest (1,1) → (7,7)" && w.Book.Gone.Count == 0 && w.Book.Next == 2,
            $"T3 an enemy broke it, the host picked it up → it waits, 30 min too; put down → moved ({a} / {c})");
        w = At((1, 1, Chest), (2, 1, Chest));
        w.Break(1, 1, Chest, "host"); w.Look(); a = w.Look();
        w.Break(2, 1, Chest, "host"); w.Look(); b = w.Look();
        Check(a == "cleared - InventoryChest (1,1) who=host: put away by the host" && b == "cleared - InventoryChest (2,1) who=host: put away by the host" && w.Lines() == "",
            $"T4 taken off by the host and in no bag and not on the ground (in a chest, or put down outside) → put away, no line ({a} / {b})");
        w = At((1, 1, Chest), (2, 1, Chest), (3, 1, Chest));
        w.Break(1, 1, Chest, "host"); w.Gemini[Chest] = 1; w.Look(); a = w.Look();
        w.Break(2, 1, Chest, "host"); w.Ground.Add((2, 1, Chest)); w.Look(); b = w.Look();
        w.Break(3, 1, Chest, "host-blast"); w.Look(); c = w.Look();
        Check(a == "wait f1 InventoryChest (1,1) who=host got=Gemini" && b == "wait f2 InventoryChest (2,1) who=host" && c == "wait f3 InventoryChest (3,1) who=host-blast",
            $"T5 broken by the host but in a member's bag, on the ground, or by a bomb → waits ({a} / {b} / {c})");
        w = At((1, 1, Pot));
        w.Break(1, 1, Pot, "enemy:CavelingBrute"); w.Gemini[Pot] = 1; w.Look(); a = w.Look();
        Check(a == "wait f1 CookingPot (1,1) who=enemy:CavelingBrute got=Gemini", $"a member's bag grown says nothing of who broke it ({a})");
        // broken by an enemy: the host's bag closes nothing and changes no line
        w = At((1, 1, Chest), (3, 1, Chest));
        w.Break(1, 1, Chest, "enemy:CavelingBrute"); w.Break(3, 1, Chest, "enemy:CavelingBrute"); w.Host[Chest] = 1; w.Look(); a = w.Look();
        Check(a == "wait f1 InventoryChest (1,1) who=enemy:CavelingBrute|wait f2 InventoryChest (3,1) who=enemy:CavelingBrute" && w.Looks(3) == "", $"two gone, the host's bag up by one → both wait ({a})");
        w.Host[Chest] = 2; b = w.Look();
        Check(b == "" && w.Lines() == "f1:wait f2:wait", $"the other one picked up later → no line changed ({b})");
        w.Host[Chest] = 1; w.Stand.Add((8, 8, Chest)); w.Look(); c = w.Looks(4);
        Check(c == "moved f1 InventoryChest (1,1) → (8,8)" && w.Lines() == "f2:wait", $"one put down → one line closed, the other waits on ({c})");
        w.Host[Chest] = 0; c = w.Looks(10);
        Check(c == "" && w.Lines() == "f2:wait", "O2-2 the host's bag empty (it fell, or stored it) → the line waits on");
        // two bases: a line of one base is not closed by a facility in another
        w = At((1, 1, Chest));
        w.Break(1, 1, Chest); w.Look(); w.Look(); w.Stand.Add((102, 0, Chest)); w.Look(); a = w.Look();
        Check(a == "stands - InventoryChest (102,0)" && w.Lines() == "f1:wait", $"one standing in another base closes no line here ({a})");
    }

    // what a bag's count is compared with: the count when the facility broke, whenever its base is read or trusted; a line that waits: the look before
    static void Risen()
    {
        // the only chest of the base: the first two reads that find none are not trusted
        string Only(string who, Action<World> pick, out World w)
        {
            w = Alone((1, 1, Chest)); w.Break(1, 1, Chest, who); pick(w);
            string early = w.Looks(3); return early + ">" + w.Look();
        }
        string a = Only("host", x => x.Host[Chest] = 1, out var wa), b = Only("enemy:CavelingBrute", x => x.Host[Chest] = 1, out _), c = Only("host", x => x.Gemini[Chest] = 1, out _), d = Only("host", x => { }, out _);
        Check(a == ">host f1 InventoryChest (1,1) who=host" && b == ">wait f1 InventoryChest (1,1) who=enemy:CavelingBrute" && c == ">wait f1 InventoryChest (1,1) who=host got=Gemini" && d == ">cleared - InventoryChest (1,1) who=host: put away by the host",
            $"the base's only chest: in the host's bag, broken by the host → the host has it, by an enemy → waits; in a member's → waits; nowhere → put away ({a} / {b} / {c} / {d})");
        wa.Host[Chest] = 0; wa.Stand.Add((4, 4, Chest)); wa.Look(); string back = wa.Look();
        Check(back == "moved f1 InventoryChest (1,1) → (4,4)", $"… and put down again → moved ({back})");

        // the outpost read alone between
        var w2 = At((1, 1, Chest)); w2.Stand.Add((102, 0, Chest)); w2.Looks(3);
        w2.Break(1, 1, Chest, "host"); w2.Host[Chest] = 1; string s0 = w2.Look(500, Out), s1 = w2.Look(500, Out), s2 = w2.Look(1000), s3 = w2.Look();
        w2.Break(102, 0, Chest, "enemy:CavelingBrute"); string s4 = w2.Looks(5);
        Check(s0 + s1 + s2 == "" && s3 == "host f1 InventoryChest (1,1) who=host" && s4 == "wait f2 InventoryChest (102,0) who=enemy:CavelingBrute",
            $"the outpost read before the main base: the main base's count is from before still; the same rise is not used again for the outpost ({s3} / {s4})");
        w2 = At((1, 1, Chest)); w2.Stand.Add((102, 0, Chest)); w2.Looks(3);
        w2.Break(1, 1, Chest, "host"); w2.Host[Chest] = 1; w2.Look(); w2.Break(102, 0, Chest, "host"); w2.Host[Chest] = 2; s0 = w2.Looks(5);
        Check(s0 == "host f1 InventoryChest (1,1) who=host|host f2 InventoryChest (102,0) who=host", $"one taken off in each base a look apart → both the host's ({s0})");
        // a line that waits here is not given what may be the row of the other base
        w2 = At((1, 1, Chest)); w2.Stand.Add((102, 0, Chest)); w2.Looks(3);
        w2.Break(1, 1, Chest, "enemy:CavelingBrute"); w2.Look(); s0 = w2.Look(); w2.Break(102, 0, Chest, "host"); w2.Host[Chest] = 1; s1 = w2.Looks(5);
        Check(s0.StartsWith("wait f1") && s1 == "host f2 InventoryChest (102,0) who=host", $"one waits here, the host takes one off there → that one is the host's ({s1})");
        // N1 (1-7): broken by an enemy and left on the ground, and taken off by the host, settled together: the host's is the one it struck
        w2 = At((1, 1, Chest), (9, 1, Chest));
        w2.Break(1, 1, Chest, "enemy:CavelingBrute"); w2.Break(9, 1, Chest, "host"); w2.Ground.Add((1, 1, Chest)); w2.Host[Chest] = 1; w2.Look(); s0 = w2.Look();
        Check(s0 == "wait f1 InventoryChest (1,1) who=enemy:CavelingBrute|host f2 InventoryChest (9,1) who=host", $"1-7 an enemy's and the host's settled in one look: the count that rose is the host's own ({s0})");
        // N1: one of two taken off is put down again before they are settled
        w2 = At((1, 1, Chest), (3, 1, Chest));
        w2.Break(1, 1, Chest, "host"); w2.Host[Chest] = 1; w2.Break(3, 1, Chest, "host"); w2.Stand.Add((5, 5, Chest)); w2.Look(); s0 = w2.Look(); s1 = w2.Looks(4);
        Check(s0 == "moved - InventoryChest (1,1) → (5,5)|host f1 InventoryChest (3,1) who=host" && s1 == "", $"N1 two taken off, one put down: one moved, the host has the other ({s0})");
        w2 = At((1, 1, Chest), (3, 1, Chest)); w2.Stand.Add((102, 0, Chest)); w2.Looks(3);
        w2.Break(1, 1, Chest, "host"); w2.Host[Chest] = 1; w2.Break(102, 0, Chest, "host"); w2.Stand.Add((5, 5, Chest)); s0 = w2.Looks(5);
        Check(s0 == "moved - InventoryChest (1,1) → (5,5)|host f1 InventoryChest (102,0) who=host", $"N1 the same with the other one in another base, settled later ({s0})");
        // N1 (2-1): the first look alone, and it is gone at the next
        w2 = Fresh((1, 1, Chest)); w2.Look(); w2.Break(1, 1, Chest, "host"); w2.Host[Chest] = 1; w2.Look(); s0 = w2.Look();
        Check(s0 == "host f1 InventoryChest (1,1) who=host", $"2-1 taken off right after the first look → the host has it ({s0})");
        // N2 (1-1): the tile of a line is watched by no one (not loaded for the reader); the host picks it up much later, and another off meanwhile
        w2 = At((1, 1, Chest), (3, 1, Chest)); w2.Break(1, 1, Chest, "enemy:CavelingBrute"); w2.Look(); w2.Look(); w2.Sure = (x, y) => x != 1; s0 = w2.Looks(8);
        w2.Host[Chest] = 1; s1 = w2.Look(); w2.Break(3, 1, Chest, "host"); w2.Host[Chest] = 2; s2 = w2.Looks(4);
        Check(s0 + s1 == "" && s2 == "host f2 InventoryChest (3,1) who=host" && w2.Lines() == "f1:wait f2:host", $"1-1 a line waiting for long, picked up by the host → the line as it was; the next one it takes off itself → the host has it ({s2})");
        // N2: the host picks one up far from the line's base, that base not read
        w2 = At((1, 1, Pot)); w2.Break(1, 1, Pot, "enemy:CavelingBrute"); w2.Look(); w2.Look(); w2.Away.Add(Main); w2.Host[Pot] = 1; s0 = w2.Looks(3); w2.Away.Clear(); s1 = w2.Looks(3);
        Check(s0 + s1 == "" && w2.Lines() == "f1:wait", "N2 the host's count up while the base is not read: the line waits on");
        // no one saw the base meanwhile
        var w3 = At((1, 1, Chest)); w3.Away.Add(Main); w3.Look(); w3.Break(1, 1, Chest); w3.Host[Chest] = 1; w3.Looks(3); w3.Away.Clear(); w3.Look(); a = w3.Look();
        Check(a == "wait f1 InventoryChest (1,1) who=unseen", $"gone while the base was not loaded: the host's count up says nothing ({a})");
    }

    // the facilities the host takes off itself: how many of them it has is told of all of them together, whatever their order
    static void Struck()
    {
        // 1-1: enemies break one after another for longer than a death is kept; two lie on the ground, the host picks one of six up
        var w = At((-5, 1, Chest), (1, 1, Chest), (7, 1, Chest), (-5, 7, Chest), (1, 7, Chest), (7, 7, Chest)); string a = "";
        foreach (var (x, y) in new[] { (1, 1), (7, 1), (-5, 1), (-5, 7), (1, 7), (7, 7) }) { w.Break(x, y, Chest, "enemy:CavelingBrute"); w.Ground.Add((x, y, Chest)); a += w.Look(); }
        w.Ground.Remove((7, 1, Chest)); w.Host[Chest] = 1; string b = w.Look(), c = w.Looks(10);
        Check(a == "" && b.Split('|').Length == 6 && c == "" && w.Lines() == "f1:wait f2:wait f3:wait f4:wait f5:wait f6:wait", $"A1-1 six broken in a row, one picked up by the host: six lines, none put away ({w.Lines()})");
        w.Host[Chest] = 0; w.Stand.Add((1, -7, Chest)); w.Look(); a = w.Look();
        Check(a == "moved f3 InventoryChest (7,1) → (1,-7)", $"… put down elsewhere: that one's line closes ({a})");

        // 1-5: taken off in one order and in the other, with a spare of its own and without
        string Two(int spare, bool back, out World t)
        {
            t = At((1, 1, Chest), (5, 1, Chest)); if (spare > 0) t.Host[Chest] = spare; t.Look();
            foreach (int x in back ? new[] { 5, 1 } : new[] { 1, 5 }) { t.Break(x, 1, Chest, "host"); t.Host[Chest] = N(t) + 1; }
            t.Look(); return t.Look() + ">" + t.Looks(6);
        }
        int N(World t) => t.Host.TryGetValue(Chest, out int n) ? n : 0;
        const string both = "host f1 InventoryChest (1,1) who=host|host f2 InventoryChest (5,1) who=host>";
        a = Two(0, true, out var w0); b = Two(0, false, out _); c = Two(1, true, out var w1); string d = Two(1, false, out _);
        Check(a == both && b == both && c == both && d == both, $"A1-5 · O2-5 two taken off and both kept: both the host's and none put away, in either order, a spare of its own or not ({a} / {b} / {c} / {d})");
        w0.Host[Chest] = 1; a = w0.Looks(3); w1.Host[Chest] = 2; b = w1.Looks(3); w1.Host[Chest] = 1; c = w1.Looks(3);
        Check(a == "cleared f1 InventoryChest (1,1): put away by the host" && b == "" && c == a, $"… one put away → one line goes; with a spare it goes once the bag has fewer than the lines ({a} / {b} / {c})");

        // two taken off, one picked up: the one left on the ground waits, wherever it stands in the order
        foreach (int left in new[] { 1, 11 })
        {
            w = At((1, 1, Chest), (11, 1, Chest)); w.Break(1, 1, Chest, "host"); w.Break(11, 1, Chest, "host"); w.Ground.Add((left, 1, Chest)); w.Host[Chest] = 1; w.Look(); a = w.Look();
            Check(a == $"{(left == 1 ? "wait" : "host")} f1 InventoryChest (1,1) who=host|{(left == 1 ? "host" : "wait")} f2 InventoryChest (11,1) who=host" && w.Looks(4) == "", $"two taken off, ({left},1)'s left on the ground → that one waits, the host has the other ({a})");
        }
        // it holds one, takes another off and puts one down: still one in its bag
        w = At((1, 1, Chest), (11, 1, Chest)); w.Break(1, 1, Chest, "host"); w.Host[Chest] = 1; w.Look(); w.Look(); w.Break(11, 1, Chest, "host"); w.Stand.Add((5, 8, Chest)); w.Look(); a = w.Look(); b = w.Looks(4);
        Check(a == "moved f1 InventoryChest (1,1) → (5,8)|host f2 InventoryChest (11,1) who=host" && b == "", $"one held, another taken off, one put down → the first moved, the host has the other ({a})");
        // an enemy's, taken by a member, and the host's own, put down again, settled together
        w = At((1, 1, Chest), (11, 1, Chest)); w.Break(1, 1, Chest, "enemy:CavelingBrute"); w.Gemini[Chest] = 1; w.Break(11, 1, Chest, "host"); w.Stand.Add((5, 8, Chest)); w.Look(); a = w.Look();
        Check(a == "moved - InventoryChest (11,1) → (5,8)|wait f1 InventoryChest (1,1) who=enemy:CavelingBrute got=Gemini", $"what the host puts down is the one it took off, not the one a member picked up ({a})");

        // 2-2: broken by an enemy in the main base and taken off by the host in the outpost, settled in one look
        w = At((1, 1, Chest)); w.Stand.Add((102, 0, Chest)); w.Stand.Add((106, 0, "EggIncubator")); w.Looks(3);
        w.Break(1, 1, Chest, "enemy:CavelingBrute"); w.Ground.Add((1, 1, Chest)); w.Break(102, 0, Chest, "host"); w.Host[Chest] = 1; a = w.Looks(5);
        Check(a == "wait f1 InventoryChest (1,1) who=enemy:CavelingBrute|host f2 InventoryChest (102,0) who=host", $"A2-2 the main base's by an enemy, the outpost's by the host: the count that rose is the host's own ({a})");
    }

    // the host takes two off and puts the one back on its own tile before they are settled
    static void PutBack()
    {
        // first: the tile of the one taken off first; back: the one put back; lies: the other one was not picked up; spare: chests of its own
        string Two(int first, int back, int spare, bool lies)
        {
            int second = 6 - first, other = 6 - back, n = spare;
            var w = At((1, 1, Chest), (5, 1, Chest)); w.Host[Chest] = n; w.Look();
            foreach (int x in new[] { first, second }) { w.Break(x, 1, Chest, "host"); if (lies && x == other) w.Ground.Add((x, 1, Chest)); else w.Host[Chest] = ++n; }
            w.Host[Chest] = n - 1; w.Stand.Add((back, 1, Chest)); w.Look();
            return w.Look() + ">" + w.Looks(5);
        }
        bool has = true, waits = true; string bad = "";
        foreach (int first in new[] { 1, 5 }) foreach (int back in new[] { 1, 5 }) foreach (int spare in new[] { 0, 1 })
        {
            string at = $"InventoryChest ({6 - back},1) who=host>", a = Two(first, back, spare, false), b = Two(first, back, spare, true);
            if (a != "host f1 " + at) { has = false; bad += $" [{first} {back} {spare}: {a}]"; }
            if (b != "wait f1 " + at) { waits = false; bad += $" [{first} {back} {spare} lies: {b}]"; }
        }
        Check(has && waits, $"Q2 (1-2) two taken off, one put back on its tile: the host has the other, whichever went first and with a spare or not; one left on the ground waits{bad}");
        // a member's placing on that tile is not the host's putting it back
        var m = At((1, 1, Chest), (5, 1, Chest)); m.Break(1, 1, Chest, "host"); m.Host[Chest] = 1; m.Break(5, 1, Chest, "host"); m.Ground.Add((5, 1, Chest)); string p = m.Place(1, 1, Chest); m.Look(); string c = m.Look();
        Check(p == "" && c == "wait f1 InventoryChest (5,1) who=host", $"Q2 a member put a new one on the tile of the first: the second, on the ground, waits ({c})");
    }

    // the chests of a base stand side by side: whose a drop is, and the line of the one picked up
    static void Close()
    {
        const string e = "enemy:CavelingBrute";
        World Three(string claimed)
        {
            var x = At((1, 1, Chest), (10, 1, Chest), (13, 1, Chest));
            foreach (int at in new[] { 1, 10, 13 }) { x.Break(at, 1, Chest, e); x.Ground.Add((at, 1, Chest)); }
            x.Look(); x.Look(); foreach (var g in x.Book.Gone) if (claimed.Contains("f" + g.N)) g.ClaimBy = "Gemini";
            return x;
        }
        string Found(World x) => string.Join(" ", AIFacilityLines.ForPlace(x.Book, x.Told().Ground, Chest, Main, "Gemini", x.BaseOf).ConvertAll(d => $"f{d.line.N}@{d.drop.X}"));
        const string second = "moved f2 InventoryChest (10,1) → (5,9)";
        var w = Three("f1 f2 f3"); w.Ground.Remove((10, 1, Chest)); string a = w.Place(5, 9, Chest, picked: 2), left = Found(w);
        w = Three("f1 f2 f3"); w.Ground.Remove((10, 1, Chest)); string b = w.Place(5, 9, Chest);
        w = Three(""); w.Ground.Remove((10, 1, Chest)); w.Stand.Add((5, 9, Chest)); w.Look(); string c = w.Look();
        Check(a == second && b == second && c == second && left == "f1@1 f3@13", $"Q1 (1-1) three, two of them 3 tiles apart, one plan for all: the one picked up is the line that closes, by the host too, and both drops left are found ({a} / {b} / {c} / {left})");
        // the drop of the third fell nearer to the second's tile
        w = Three("f1 f2 f3"); w.Ground.Remove((10, 1, Chest)); w.Ground.Remove((13, 1, Chest)); w.Ground.Add((11, 1, Chest)); a = w.Place(5, 9, Chest, picked: 2); left = Found(w);
        Check(a == second && left == "f1@1 f3@11", $"Q1 the line whose drop it picked up closes wherever the others' lie ({a} / {left})");
        // the plan has the first alone, the second's was picked up
        w = Three("f1"); w.Ground.Remove((10, 1, Chest)); a = w.Place(5, 9, Chest, picked: 2); left = Found(w);
        Check(a == second && left == "f1@1 f3@13", $"Q1 (1-1) a plan for one of them that picked up another's: that other one's line closes, its own stays with its drop ({a} / {left})");
        w = Three("f1"); w.Ground.Remove((10, 1, Chest)); a = w.Place(13, 1, Chest, picked: 2);
        Check(a == "stands f3 InventoryChest (13,1)", $"Q1 placed on another line's own tile: that line first ({a})");
    }

    // 1-3: a line that waits, its facility picked up by the host and put down again while the base is not read
    static void PutDownAgain()
    {
        foreach (int x in new[] { 1, 6 })
        {
            var w = At((1, 1, Pot)); w.Break(1, 1, Pot, "enemy:CavelingBrute"); w.Ground.Add((1, 1, Pot)); w.Look(); w.Look(); w.Ground.Clear();
            w.Host[Pot] = 1; w.Look(); w.Host[Pot] = 0; w.Stand.Add((x, 1, Pot)); string far = "";
            for (int i = 0; i < 4; i++) far += w.Look(300, Out);   // the host's bag is read, the base is not
            string seen = w.Look(), done = w.Look();
            Check(far == "" && seen == "" && done == (x == 1 ? "stands f1 CookingPot (1,1)" : "moved f1 CookingPot (1,1) → (6,1)") && w.Lines() == "", $"Q3 (1-3) put down again at ({x},1): its line waits on until the base is read, then closes ({far} / {seen} / {done})");
        }
    }

    // which line the one that stands closes: the host's and a member's in one order
    static void Order()
    {
        const string e = "enemy:CavelingBrute";
        World Two() { var x = At((1, 1, Chest), (11, 1, Chest)); x.Break(1, 1, Chest, e); x.Break(11, 1, Chest, e); x.Ground.Add((1, 1, Chest)); x.Ground.Add((11, 1, Chest)); x.Look(); x.Look(); return x; }
        // O1: one of them picked up by the host and put back on its own tile, then the one of the lower number too
        var w = Two(); w.Ground.Remove((11, 1, Chest)); w.Host[Chest] = 1; string a = w.Looks(3); w.Host[Chest] = 0; w.Stand.Add((11, 1, Chest)); w.Look(); string b = w.Look(), c = w.Looks(8);
        Check(a == "" && b == "stands f2 InventoryChest (11,1)" && c == "" && w.Lines() == "f1:wait", $"O1 the host puts one of two back on its tile → the other line waits on ({b} / {w.Lines()})");
        // 1-4: picked up at the second one's tile and placed elsewhere — by the host, by a member with no line of its own, by one whose plan has both
        w = Two(); w.Ground.Remove((11, 1, Chest)); w.Stand.Add((5, 9, Chest)); w.Look(); a = w.Look();
        w = Two(); w.Ground.Remove((11, 1, Chest)); b = w.Place(5, 9, Chest);
        w = Two(); foreach (var g in w.Book.Gone) g.ClaimBy = "Gemini"; w.Ground.Remove((11, 1, Chest)); c = w.Place(5, 9, Chest);
        Check(a == "moved f2 InventoryChest (11,1) → (5,9)" && b == a && c == a && w.Lines() == "f1:wait", $"A1-4 the line of the tile it was picked up at closes, the one whose drop still lies there stays ({a} / {b} / {c})");
        var lies = AIFacilityLines.ForPlace(w.Book, w.Told().Ground, Chest, Main, "Gemini", w.BaseOf);
        Check(lies.Count == 1 && lies[0].line.N == 1, "A1-4 … and its drop is found for the next placing");
        // the steps before the ground: its own tile, then its own plan's line, then the lowest number
        w = Two(); a = w.Place(11, 1, Chest); w = Two(); w.Book.Gone[1].ClaimBy = "Gemini"; b = w.Place(5, 9, Chest); w = Two(); c = w.Place(5, 9, Chest);
        Check(a == "stands f2 InventoryChest (11,1)" && b == "moved f2 InventoryChest (11,1) → (5,9)" && c == "moved f1 InventoryChest (1,1) → (5,9)", $"the tile's own line, then the plan's, whatever lies there; nothing to tell them apart → the lowest number ({a} / {b} / {c})");
        // the same for the rows empty now, no line opened yet
        World Rows() { var x = At((1, 1, Chest), (11, 1, Chest)); x.Break(1, 1, Chest, e); x.Break(11, 1, Chest, e); x.Ground.Add((1, 1, Chest)); return x; }
        w = Rows(); a = w.Place(5, 9, Chest); w = Rows(); w.Stand.Add((5, 9, Chest)); w.Look(); b = w.Look();
        Check(a == "moved - InventoryChest (11,1) → (5,9)" && b == "moved - InventoryChest (11,1) → (5,9)|wait f1 InventoryChest (1,1) who=" + e, $"two empty tiles, a drop left at the first: the other one's row is taken, by a member and by the host ({a} / {b})");
        // O2-3: whose the one put back is
        w = Two(); w.Place(1, 1, Chest); string host = w.Row(1, 1); w.Place(5, 9, Chest); host += " " + w.Row(5, 9);
        w = At(); w.Place(1, 1, Chest); w.Look(); w.Break(1, 1, Chest, e); w.Look(); w.Look(); w.Place(5, 9, Chest); string ours = w.Row(5, 9);
        Check(host == "InventoryChest/Gemini/unknown InventoryChest/Gemini/unknown" && ours == "InventoryChest/Gemini/ai", $"O2-3 a facility no member had placed, put back by one: its owner is not known (a base design move asks first); a member's own stays an AI's ({host} / {ours})");
        w = Two(); w.Place(1, 1, Chest); var own = AIBasePlanMove.Owner(Chest, 1, 1, w.Book, null, null);
        Check(own.owner == BasePlanMove.OwnerUnknown, "O2-3 … so the base design's move reads it as a person's");
    }

    // the host no longer has it
    static void Settle()
    {
        var w = At((1, 1, Pot)); w.Host[Pot] = 1; w.Look();
        w.Break(1, 1, Pot, "host"); w.Host[Pot] = 2; w.Look(); string a = w.Look();
        w.Host[Pot] = 1; string b = w.Look(), c = w.Look();
        string kept = w.Looks(4); w.Host[Pot] = 0; string e0 = w.Look(), e1 = w.Look();
        Check(a == "host f1 CookingPot (1,1) who=host" && b + c + kept + e0 == "" && e1 == "cleared f1 CookingPot (1,1): put away by the host" && w.Book.Gone.Count == 0, $"put away with a spare of its own left: the line stays while the bag has as many as the lines; fewer, twice → put away ({e1})");
        w = At((1, 1, Pot));
        w.Break(1, 1, Pot, "host"); w.Host[Pot] = 1; w.Look(); w.Look(); w.Restart(); w.Host[Pot] = 3;
        a = w.Looks(3); w.Host[Pot] = 1; b = w.Looks(3); w.HostRead = false; w.Host[Pot] = 0; string n = w.Looks(3); w.HostRead = true; w.Look(); c = w.Look();
        Check(a == "" && b == "" && n == "" && c == "cleared f1 CookingPot (1,1): put away by the host", $"after a restart: put away only when the host has none; the host not read → left as it is ({c})");
        // N2 (1-2): one held of each of two bases, one put down in the outpost and left: the main base's line is not closed for it
        w = At((1, 1, Chest)); w.Stand.Add((102, 0, Chest)); w.Stand.Add((106, 0, "EggIncubator")); w.Looks(3);
        w.Break(1, 1, Chest, "host"); w.Host[Chest] = 1; w.Break(102, 0, Chest, "host"); w.Host[Chest] = 2; w.Looks(5); bool both = w.Lines() == "f1:host f2:host";
        w.Host[Chest] = 1; w.Stand.Add((104, 0, Chest)); w.Away.Add(Out); a = w.Looks(8); w.Away.Clear(); w.Look(); b = w.Look(); c = w.Looks(4);
        Check(both && a == "" && b == "moved f2 InventoryChest (102,0) → (104,0)" && c == "" && w.Lines() == "f1:host", $"1-2 one of the host's two put down in a base no one reads: neither line closed meanwhile, then that base's ({b})");
        // put down in the base, seen only when the base is read again
        w = At((1, 1, Chest));
        w.Break(1, 1, Chest, "host"); w.Host[Chest] = 1; w.Look(); w.Look(); w.Host[Chest] = 0; w.Stand.Add((7, 7, Chest)); w.Away.Add(Main); a = w.Looks(5); b = w.Look(500, Out) + w.Look(2000, Out);
        w.Away.Clear(); w.Settled = false; w.Stand.Remove((7, 7, Chest)); b += w.Looks(3); w.Settled = true; w.Stand.Add((7, 7, Chest)); w.Look(); c = w.Look();
        Check(a == "" && b == "" && c == "moved f1 InventoryChest (1,1) → (7,7)", $"the host's count down while the line's base is not read whole: not put away; the chest seen there → moved ({c})");
        w = At((1, 1, Pot));
        w.Break(1, 1, Pot); w.Look(); w.Look(); w.Bases.Clear(); w.Bases.Add(new ShareBase(Main, true, 60, 0)); a = w.Look();
        Check(a.StartsWith("cleared f1 CookingPot (1,1): outside every base") && !w.Book.Looked.ContainsKey(Out), $"a line whose tile is in no base goes; a base gone is looked at anew when it comes back ({a})");
        // an outpost given up with a row of it being confirmed gone
        w = At((1, 1, Chest)); w.Stand.Add((102, 0, Chest)); w.Stand.Add((104, 0, Chest)); w.Looks(3);
        w.Break(1, 1, Chest); w.Look(); w.Look(); w.Break(102, 0, Chest); w.Look(); w.Bases.RemoveAt(1); w.Stand.Add((5, 5, Chest)); w.Look(); a = w.Look();
        Check(a == "moved f1 InventoryChest (1,1) → (5,5)", $"what was counted in a base given up holds nothing back in the others ({a})");
    }

    // T6 · T7 · T8: a member's placing
    static void Placing()
    {
        var w = At((1, 1, Pot));
        w.Break(1, 1, Pot, "enemy:CavelingBrute"); w.Look();
        string a = w.Place(1, 1, Furnace); bool taken = w.Events.Count == 1 && w.Events[0].Taken; string b = w.Looks(3);
        Check(a == "wait f1 CookingPot (1,1) who=enemy:CavelingBrute" && taken && w.Row(1, 1) == Furnace + "/Gemini/ai" && b == "", $"T6 another facility placed on the tile before it is confirmed empty → the old one's line at once, the new one written ({a})");
        w = At((1, 1, Pot)); w.Break(1, 1, Pot, "host"); w.Look(); w.Host[Pot] = 1;
        Check(w.Place(1, 1, Furnace) == "host f1 CookingPot (1,1) who=host", "T6 the same with it in the host's bag → the host has it");
        w = At((1, 1, Pot)); w.Break(1, 1, Pot); w.Stand.Add((5, 5, Pot)); w.Look(); a = w.Place(1, 1, Furnace); bool person = !w.Events[0].ByMember;
        w = At((1, 1, Pot)); w.Break(1, 1, Pot); w.Stand.Add((5, 5, Pot)); w.Look(); w.Stand.Remove((5, 5, Pot)); b = w.Place(1, 1, Furnace);
        Check(a == "moved - CookingPot (1,1) → (5,5)" && person && b == "wait f1 CookingPot (1,1) who=unseen", $"T6 the old one seen once on another tile: moved while it stands there now, else a line ({a} / {b})");
        w = At((1, 1, Chest)); w.Break(1, 1, Chest, "host"); w.Stand.Add((5, 5, Chest)); a = w.Place(1, 1, Furnace); b = w.Looks(4);
        Check(a == "moved - InventoryChest (1,1) → (5,5)" && b == "" && w.Row(5, 5) == Chest + "//seen" && w.Row(1, 1) == Furnace + "/Gemini/ai", $"1-8 moved by the host and its tile taken by a member, all between two looks → moved ({a})");
        w = At((1, 1, Pot)); w.Break(1, 1, Pot); w.Look(); string was = w.Book.Write(); a = w.Place(1, 1, Furnace, far: true);
        Check(a == "" && w.Book.Write() == was, "2-2 a placing the ledger cannot keep (too far from every base) changes nothing of the old row");

        w = At((1, 1, Chest), (3, 1, Chest));
        w.Break(1, 1, Chest); w.Break(3, 1, Chest); w.Look(); w.Look(); bool two = w.Lines() == "f1:wait f2:wait";
        a = w.Place(3, 1, Chest); b = w.Place(6, 6, Chest); bool mine = w.Events[0].ByMember; int rows = w.Rows; string c = w.Looks(3);
        Check(two && a == "stands f2 InventoryChest (3,1)" && b == "moved f1 InventoryChest (1,1) → (6,6)" && mine && w.Lines() == "" && rows == 2 && c == "" && w.Rows == 2 && w.Row(6, 6) == Chest + "/Gemini/unknown",
            $"T7 a member's placing closes the line of its tile, else the lowest number, in the same tick; the new one is in the ledger once ({a} / {b})");
        // two broken, one placed back on its own tile before they are confirmed gone: one is back, not two
        w = At((1, 1, Chest), (3, 1, Chest));
        w.Break(1, 1, Chest); w.Break(3, 1, Chest); w.Look(); a = w.Place(1, 1, Chest); b = w.Looks(3);
        Check(a == "" && w.Row(1, 1) == Chest + "/Gemini/unknown" && b == "wait f1 InventoryChest (3,1) who=unseen", $"two broken, one placed on its own tile before a line is open → the other one still gets its line ({b})");
        w = At((1, 1, Chest), (3, 1, Chest));
        w.Break(3, 1, Chest); w.Look(); w.Look(); w.Break(1, 1, Chest); a = w.Place(1, 1, Chest);
        Check(a == "" && w.Lines() == "f1:wait" && w.Looks(3) == "", "… and an open line of the other stays open");
        w = At((1, 1, Chest));
        w.Break(1, 1, Chest); a = w.Place(6, 6, Chest);
        Check(a == "moved - InventoryChest (1,1) → (6,6)" && w.Row(1, 1) == "" && w.Looks(3) == "", $"2-3 ④ a row empty now, not confirmed yet → taken as moved ({a})");
        w = At((1, 1, Chest)); a = w.Place(6, 6, Chest);
        Check(a == "" && w.Rows == 2, "a new one placed with every row standing: nothing closed");
        w = At((1, 1, Chest));
        w.Break(1, 1, Chest, "host"); w.Host[Chest] = 1; w.Look(); w.Look(); a = w.Place(6, 6, Chest);
        Check(a == "" && w.Lines() == "f1:host", "a member's placing does not close a line the host has");

        w = At((1, 1, Chest), (3, 1, Chest));
        w.Break(1, 1, Chest); w.Look(); w.Look(); a = w.Place(6, 6, Chest, byMove: true);
        Check(a == "" && w.Lines() == "f1:wait" && w.Looks(3) == "", "T8 one carried for a base design move put down: another chest's line stays");
    }

    static FacilityPlan Plan(string src, params (string item, int n, string at)[] places) => new FacilityPlan { Source = src, Places = places.Select(p => new FacilityPlace { Item = p.item, Count = p.n, Base = p.at }).ToList() };

    // T15 · T16: whose plan has the placing of a line
    static void Claims()
    {
        SiBase B(string id) => id == null ? null : new SiBase { Id = id };
        var w = At((1, 1, Chest), (3, 1, Chest)); w.Stand.Add((102, 0, Chest)); w.Stand.Add((106, 0, "EggIncubator")); w.Looks(3);
        w.Break(1, 1, Chest, "enemy:CavelingBrute"); w.Break(3, 1, Chest, "enemy:CavelingBrute"); w.Gemini[Chest] = 1; w.Look(); string both = w.Look(); w.Break(102, 0, Chest, "enemy:CavelingBrute"); w.Looks(5);
        bool three = w.Lines() == "f1:wait f2:wait f3:wait" && both == "wait f1 InventoryChest (1,1) who=enemy:CavelingBrute got=Gemini|wait f2 InventoryChest (3,1) who=enemy:CavelingBrute got=Gemini";
        FacilityPlace P(string where, int n = 1, string standing = Main, bool later = false) => AIFacilityLines.PlaceOf(new PlanStep("place", Chest, n, where), x => x, (x, y) => B(w.BaseOf(x, y)), B(Main), standing == Main ? B(Main) : B(Out), B(standing), later);
        string Claim(string member, string src, params FacilityPlace[] places) => string.Join("|", AIFacilityLines.Claim(w.Book, member, src, places.ToList(), w.BaseOf).ConvertAll(e => e.Text));
        string Claimed() => string.Join(" ", w.Book.Gone.ConvertAll(g => $"f{g.N}:{g.ClaimBy}"));
        string a = Claim("Gemini", "llm:1#1", P("base"));
        Check(three && a == "claim f1 InventoryChest (1,1) who=Gemini" && Claimed() == "f1:Gemini f2: f3:", $"T15 two lines, the member's bag up by one, one placing → it is told of both lines, and one is claimed ({both} / {a})");
        Check(Claim("Grok", "llm:2#1", P("base")) == "claim f2 InventoryChest (3,1) who=Grok" && Claim("Grok", "llm:2#1", P("base")) == "" && P("base", standing: Out).Base == Out && P("tile:104,0").Base == Out && P("rect:1,1,3,3").Base == null && P("tile:60,60").Base == null
              && P("base", later: true).Base == FacilityPlace.AnyBase && P("here", standing: Out).Base == Out && AIFacilityLines.PlaceOf(new PlanStep("craft", Chest, 1), x => x, null, B(Main), null, B(Main), false) == null,
            "T15 another member's placing takes the next line; base is the outpost the member stands in; a shape or a tile outside every base is no line's");
        Check(Claim("Claude", "llm:3#1", P("base", 3)) == "" && Claim("Claude", "llm:3#1", P("base", 3, Out)) == "claim f3 InventoryChest (102,0) who=Claude", "T15 the same item in the main base and the outpost: the lines of the step's base alone");
        // an exact tile first, then by number
        foreach (var g in w.Book.Gone) g.ClaimBy = g.ClaimSrc = "";
        Check(Claim("Gemini", "llm:1#2", P("base"), P("tile:1,1")) == "claim f1 InventoryChest (1,1) who=Gemini|claim f2 InventoryChest (3,1) who=Gemini" && Claim("Grok", "llm:2#2", P("tile:3,1")) == "", "2-5 the step with the tile has that tile's line; one on a line another member has claims no other");

        // let go: the plan that has it is another one now, or has no placing left, or the member is gone; not while it is held or the member is down
        string Row(int n) { var g = w.Book.Gone.Find(x => x.N == n); return $"{g.ClaimBy}/{g.LastWhy}/{g.LastBy}"; }
        w.Plans["Gemini"] = Plan("llm:1#2", (Chest, 2, FacilityPlace.AnyBase)); a = w.Looks(4);
        Check(a == "" && Row(1) == "Gemini//" && Row(2) == "Gemini//", "T16 the plan runs or is held (a member down keeps it): the claims stay, wherever the member is");
        w.Plans["Gemini"] = Plan("llm:1#2", (Chest, 1, FacilityPlace.AnyBase)); a = w.Look();
        Check(a == "unclaim f2 InventoryChest (3,1) who=Gemini: ended" && Row(2) == "/ended/Gemini" && w.Changed, $"T16 one placing left of two → one let go ({a})");
        w.Plans["Gemini"] = Plan("llm:1#3", (Furnace, 1, Main)); a = w.Look();
        Check(a == "unclaim f1 InventoryChest (1,1) who=Gemini: ended", $"T16 the plan replaced right after → ended ({a})");
        Claim("Gemini", "llm:1#4", P("tile:1,1")); w.Plans.Clear(); w.Restart(); a = w.Look();
        Check(a == "unclaim f1 InventoryChest (1,1) who=Gemini: ended" && Row(1) == "/ended/Gemini", $"T16 the member gone from the world, or the game started again → ended ({a})");
        // the member's own claim before the lowest number; the host's picking one up changes no claim
        Claim("Grok", "llm:2#5", P("tile:1,1")); Claim("Gemini", "llm:1#5", P("tile:3,1")); w.Plans["Grok"] = Plan("llm:2#5", (Chest, 1, Main)); w.Plans["Gemini"] = Plan("llm:1#5", (Chest, 1, Main));
        a = w.Place(6, 6, Chest);
        Check(a == "moved f2 InventoryChest (3,1) → (6,6)" && Row(1) == "Grok/ended/Gemini", $"2-3 ② a member's placing closes the line its own plan has first ({a})");
        w.Look(); w.Host[Chest] = 1; a = w.Look();
        Check(a == "" && w.Lines() == "f1:wait f3:wait" && Row(1) == "Grok/ended/Gemini", $"2-2 the host picked it up → the line and its claim as they were ({w.Lines()})");

        // the answer's forget
        w = At((1, 1, Pot), (3, 1, Furnace)); w.Break(1, 1, Pot); w.Break(3, 1, Furnace); w.Look(); w.Look();
        w.Book.Gone[1].ClaimBy = "Grok";
        var no = new List<FacilityPlace>(); List<FacilityPlace> Puts(int x, string item) => new List<FacilityPlace> { new FacilityPlace { Item = item, Base = Main, Exact = true, X = x, Y = 1 } };
        string own = AIFacilityLines.Answer(w.Book, 2, "Grok", Puts(3, Furnace), w.BaseOf, out var e3), free = AIFacilityLines.Answer(w.Book, 1, "Gemini", Puts(1, Pot), w.BaseOf, out var e4);
        Check(own == "gone f2: 네 계획에 이 시설의 놓기가 있어 지우지 않음" && free == "gone f1: 네 계획에 이 시설의 놓기가 있어 지우지 않음" && e3 == null && e4 == null && w.Lines() == "f1:wait f2:wait", $"an answer that puts a facility back and forgets its line: the line stays, claimed yet or not ({own} / {free})");
        string none = AIFacilityLines.Answer(w.Book, 9, "Gemini", no, w.BaseOf, out var e0), other = AIFacilityLines.Answer(w.Book, 2, "Gemini", no, w.BaseOf, out var e1), mine = AIFacilityLines.Answer(w.Book, 2, "Grok", Puts(1, Pot), w.BaseOf, out var e2), again = AIFacilityLines.Answer(w.Book, 2, "Grok", no, w.BaseOf, out _);
        Check(none == "gone f9: 이미 정리됨" && e0 == null && other == "gone f2: Grok의 계획에 놓기가 있음" && e1 == null && mine == null && e2.Text == "forgot f2 Furnace (3,1) who=Grok" && again == "gone f2: 이미 정리됨" && w.Lines() == "f1:wait" && w.Looks(4) == "",
            $"T19 gone: a line forgotten goes; no such number, or another member's plan has it → nothing changed, and why ({none} / {other})");
        w.Stand.Add((8, 8, Furnace)); w.Look(); w.Look();
        Check(w.Book.Next == 3, "T19 a number is not used again");
    }

    // T9: only what no other does
    static void Lower()
    {
        var w = At((1, 1, Wood), (3, 1, Iron));
        w.Break(1, 1, Wood); w.Break(3, 1, Iron); w.Look(); string a = w.Look();
        Check(a == "wait f1 IronWorkBench (3,1) who=unseen|cleared - WoodenWorkBench (1,1) who=unseen: not needed (another does its work)" && w.Lines() == "f1:wait", $"T9 the iron and the wooden bench gone → a line for the iron one alone ({a})");
        w = At((1, 1, Wood), (3, 1, Iron)); w.Break(1, 1, Wood); w.Look(); a = w.Look();
        Check(a.StartsWith("cleared - WoodenWorkBench") && w.Lines() == "", $"T9 the wooden one alone, the iron one standing → none ({a})");
        w = At((1, 1, Scarlet), (3, 1, Iron)); w.Break(1, 1, Scarlet); w.Look(); a = w.Look();
        Check(a.StartsWith("wait f1 ScarletWorkBench"), $"T9 the scarlet one gone, an iron one standing → the scarlet one waits ({a})");
        w = At((1, 1, Furnace), (3, 1, Kiln)); w.Break(1, 1, Furnace); w.Look(); a = w.Look();
        Check(a.StartsWith("wait f1 Furnace"), $"T9 no list names them: the furnace waits with a kiln standing ({a})");
        w = At((1, 1, Furnace), (2, 1, Furnace), (3, 1, Furnace), (5, 1, Kiln), (6, 1, Kiln)); w.Break(1, 1, Furnace, "enemy:CavelingBrute"); w.Break(5, 1, Kiln, "enemy:CavelingBrute"); w.Look(); w.Look(); string one = w.Lines();
        w.Break(2, 1, Furnace, "enemy:CavelingBrute"); w.Look(); w.Look(); string two = w.Lines(); a = w.Place(1, 1, Furnace);
        Check(one == "f1:wait f2:wait" && two == "f1:wait f2:wait f3:wait" && a == "stands f1 Furnace (1,1)" && w.Lines() == "f2:wait f3:wait", $"the furnaces and kilns are put back to as many as stood: each one gone waits with others of it standing ({one} / {two} / {a})");
        w = At((1, 1, Iron), (2, 1, Iron)); w.Break(1, 1, Iron); w.Break(2, 1, Iron); w.Look(); a = w.Look();
        Check(a.StartsWith("wait f1 IronWorkBench (1,1)") && w.Lines() == "f1:wait", $"two of the same gone → one waits ({a})");
        w = At((1, 1, Wood)); w.Break(1, 1, Wood); w.Look(); w.Look(); bool waits = w.Lines() == "f1:wait";
        a = w.Place(5, 5, Iron);
        Check(waits && a == "cleared f1 WoodenWorkBench (1,1): not needed (another does its work)", $"a line that waits goes once a higher one stands ({a})");
    }

    // T11 · HEAD 5: the first look
    static void FirstLook()
    {
        var w = new World((1, 1, Chest), (3, 1, Pot));
        w.Book.Note(1, 1, Chest, "Gemini", AIPlacedObjects.Ai, 5, 0, new[] { (0, 0) }); w.Book.Note(9, 9, Furnace, "Grok", AIPlacedObjects.Ai, 5, 0, new[] { (0, 0) });
        w.Settled = false; string a = w.Looks(3); bool notYet = w.Book.Looked.Count == 0 && w.Book.Count == 2 && !w.Changed;
        w.Settled = true; w.StationsTold = false; a += w.Looks(2); bool notTold = w.Book.Looked.Count == 0;
        w.StationsTold = true; w.Sure = (x, y) => x != 9; a += w.Looks(2); bool notSure = !w.Book.Looked.ContainsKey(Main) && w.Row(9, 9) != "";
        w.Sure = (x, y) => true; a += w.Look();
        Check(notYet && notTold && notSure && a == "" && w.Changed && w.Book.Looked[Main].X == 0 && w.Book.Count == 2 && w.Row(1, 1) == Chest + "/Gemini/ai" && w.Row(3, 1) == Pot + "//seen" && w.Row(9, 9) == "" && w.Lines() == "" && w.Looks(3) == "",
            "T11 the first look waits for a settled read, every kind told and the tiles loaded; then what stands is written (a member's row kept), an old row with nothing there goes, no line");
        w.Bases[0] = new ShareBase(Main, true, 2, 0); w.Break(3, 1, Pot); a = w.Looks(2); bool held = w.Book.Looked[Main].X == 0; a += w.Look();
        Check(a == "" && held && w.Book.Looked[Main].X == 2 && w.Row(3, 1) == "" && w.Lines() == "", "another base point → the first look again, once its only station not found is trusted: no line");
        w = At((1, 1, Pot), (3, 1, Chest)); w.StationsTold = false; w.Break(1, 1, Pot); w.Break(3, 1, Chest); a = w.Looks(4);
        Check(a == "wait f1 InventoryChest (3,1) who=unseen" && w.Row(1, 1) != "", $"a read with a kind not told counts no station as gone, a chest as before ({a})");
        // L6: a base whose first look is not done is told of once, with why
        string Told() => string.Join("|", w.Rules.Unlooked.ConvertAll(u => $"{u.baseId}: {u.why}")); string Run(int looks) { string s = ""; for (int i = 0; i < looks; i++) { w.Look(); s += Told(); } return s; }
        w = Fresh((1, 1, Chest)); w.Settled = false; string early = Run(30), wide = Run(1), more = Run(60);
        Check(early == "" && wide == "base: its whole range is not loaded at once" && more == "" && w.Book.Looked.Count == 0, $"L6 read for 60 s with its range never whole: told once, why (an outpost with nothing in it: not) ({wide})");
        w = Fresh((1, 1, Chest)); w.StationsTold = false; a = Run(31); bool stations = a == "base: the read of its stations is not to be trusted"; w.StationsTold = true; w.Looks(3); bool looked = w.Book.Looked.ContainsKey(Main);
        w = Fresh((1, 1, Chest)); w.Book.Note(9, 9, Furnace, "Grok", AIPlacedObjects.Ai, 5, 0, new[] { (0, 0) }); w.Sure = (x, y) => x != 9; string tile = Run(31);
        Check(stations && looked && tile == "base: the tile (9,9) of its Furnace is not loaded", $"L6 the other reasons; the first look is done as before once it can be ({a} / {tile})");
        w = Fresh((1, 1, Chest)); w.Settled = false; a = Run(20); w.Now += 60_000; a += Run(20);
        Check(a == "", "L6 away for a minute between: counted anew");
        w = Fresh((1, 1, Chest)); a = Run(40); Check(a == "" && w.Book.Looked.ContainsKey(Main), "L6 the first look done: nothing told");
        // before it: the base design's read drops no row of a base
        Check(AIFacilityLedger.Judges(true, Main, null) && AIFacilityLedger.Judges(true, Main, FacilityKind.Station) && AIFacilityLedger.Judges(false, null, FacilityKind.Chest) && !AIFacilityLedger.Judges(true, null, FacilityKind.Chest) && !AIFacilityLedger.Judges(true, Main, FacilityKind.None),
            "a row in a base is left to the looks, its kind told or not, and every row while the bases are not read; one outside every base and one of no facility are not");
        var fr = new AIPlacedObjects(); fr.Stand(1, 1, Chest, 5); fr.Stand(8, 8, Furnace, 5);
        var gone = fr.ForgetRead(AreaInput.Blank("t", 0, 0, 10), o => !AIFacilityLedger.Judges(true, o.X == 8 ? null : Main, null));
        Check(gone.Count == 1 && gone[0] == (8, 8) && fr.At(1, 1) != null, "the base design's read before the first look: the base's empty row stays, the one outside goes");
    }

    // T10 · HEAD 6: a gap, a restart, far away
    static void Gaps()
    {
        var w = At((1, 1, Chest), (3, 1, Pot));
        w.Away.Add(Main); string a = w.Looks(900); w.Away.Clear(); a += w.Looks(3);
        Check(a == "" && w.Rows == 2, "HEAD 6 350 tiles away for 30 min (nothing of the base read), and back: no line");
        w.Break(3, 1, Pot); w.Sure = (x, y) => false; a = w.Looks(5);
        Check(a == "" && w.Lines() == "", "T10 its tile not surely loaded: not counted");
        w = At((1, 1, Chest), (3, 1, Pot)); w.Break(1, 1, Chest); w.Look(); w.Away.Add(Main); w.Look(); w.Away.Clear(); a = w.Look(); string b = w.Look();
        Check(a == "" && b.StartsWith("wait f1"), "T10 a read of an unloaded base between: counted anew");
        // moved while no member was there, the tiles loaded one after another
        w = At((1, 1, Chest), (3, 1, Pot)); w.Restart(); w.Break(1, 1, Chest); w.Stand.Add((5, 5, Chest)); w.Break(3, 1, Pot); w.Stand.Add((6, 5, Pot));
        w.Sure = (x, y) => false; a = w.Looks(4); w.Sure = (x, y) => true; w.Look(); b = w.Look();
        Check(a == "" && b == "moved - CookingPot (3,1) → (6,5)|moved - InventoryChest (1,1) → (5,5)", $"R7 moved by the host with no member there: not taken as new while the old tiles are not judged, then paired ({b})");
        // a gap: the bags of before are not compared with
        w = At((1, 1, Pot)); w.Now += 60_000; w.Break(1, 1, Pot); w.Host[Pot] = 1; w.Look(); a = w.Look();
        Check(a == "wait f1 CookingPot (1,1) who=unseen", $"gone while no one looked: the host's count is not called risen ({a})");
        // every facility gone while no member was there (R13): the ledger's rows keep the empty board's first two reads untrusted
        w = Alone((1, 1, Chest), (3, 1, Pot)); w.Restart(); w.Break(1, 1, Chest); w.Break(3, 1, Pot); a = w.Looks(3); b = w.Look();
        Check(a == "" && b == "wait f1 InventoryChest (1,1) who=unseen|wait f2 CookingPot (3,1) who=unseen", $"T10 every facility gone, the board empty: lines after the third settled read and one more ({b})");
        w = Alone((1, 1, Chest)); w.Restart(); w.Settled = false; w.Break(1, 1, Chest); a = w.Looks(6); w.Settled = true; w.Stand.Add((1, 1, Chest)); a += w.Looks(3);
        Check(a == "" && w.Rows == 1, "T10 none found while the base is not settled yet, then found: no line");
    }

    // the base design's moves: a facility struck for one is the move's from then on
    static void Moves()
    {
        var r = new BasePlanRecord(); var m = new BasePlanMove { Id = "m1", Item = Chest, EntX = 1, EntY = 1, Origin = "ai", Owner = "ai" }; r.Moves.Add(m);
        bool From(string state) { m.State = state; return AIBasePlanMove.FromItsTile(m); }
        Check(From("asked") && From("ok") && From("doing") && From("paused") && !From("carry") && !From("grave"), "N3 a move's object leaves the ledger on its way from its tile, not again once it is carried (its tile can be another one then)");
        m.State = "carry"; m.Phase = "restore";
        Check(AIBasePlanMove.PlacedByMove(r, 1, 1, Chest) && !AIBasePlanMove.MovedOrigin(r, 1, 1, Chest) && !AIBasePlanMove.PlacedByMove(r, 4, 0, Chest) && !AIBasePlanMove.PlacedByMove(null, 1, 1, Chest), "a move's own placing whoever's the object is");

        // asked only, and the host moves it itself
        var w = At((1, 1, Chest)); w.Break(1, 1, Chest, "host"); w.Stand.Add((5, 5, Chest)); w.Look(); string a = w.Look();
        Check(a == "moved - InventoryChest (1,1) → (5,5)", $"a facility only asked about, moved by the host → moved ({a})");
        // struck: off the ledger then; in a chest, carried for long or put down elsewhere, no line for the tile it left
        w = At((1, 1, Chest), (3, 1, Chest));
        w.Break(1, 1, Chest, "ai:Gemini"); bool left = AIFacilityLedger.Leave(w.Book, 1, 1, Chest, out var none); w.Gemini[Chest] = 1; a = w.Looks(8); w.Gemini[Chest] = 0; a += w.Looks(8);
        a += w.Place(6, 6, Chest, byMove: true) + w.Looks(3);
        Check(left && none == null && a == "" && w.Rows == 2 && w.Row(1, 1) == "" && w.Row(6, 6) == Chest + "/Gemini/ai", "1-6 one struck for a move, waiting in a chest, then put down elsewhere: no line, however long");
        // 1-3: to be put down on a tile with a line of the same item; not put down there after all
        w = At((1, 1, Chest), (4, 1, Chest)); w.Break(4, 1, Chest, "enemy:CavelingBrute"); w.Look(); w.Look(); bool waits = w.Lines() == "f1:wait";
        w.Break(1, 1, Chest, "ai:Gemini"); AIFacilityLedger.Leave(w.Book, 1, 1, Chest, out _); m.State = "carry"; m.EntX = 4; m.EntY = 1;
        if (AIBasePlanMove.FromItsTile(m)) AIFacilityLedger.Leave(w.Book, m.EntX, m.EntY, Chest, out _);
        a = w.Place(7, 7, Chest, byMove: true) + w.Looks(3);
        Check(waits && a == "" && w.Lines() == "f1:wait", "1-3 a carried one tried on another facility's tile: that one's line stays");
        w = At((1, 1, Chest)); w.Break(1, 1, Chest); w.Look(); w.Look(); bool opened = w.Lines() == "f1:wait";
        bool closed = AIFacilityLedger.Leave(w.Book, 1, 1, Chest, out var line) && line != null && line.N == 1 && line.Kind == FacilityChange.Cleared && w.Lines() == "" && !AIFacilityLedger.Leave(w.Book, 1, 1, Chest, out _) && !AIFacilityLedger.Leave(w.Book, Always, -9, Chest, out _);
        Check(opened && closed, "a line opened before the move had it is closed; another item's row is not touched");
        w = At((1, 1, Chest)); w.Break(1, 1, Chest, "host"); w.Host[Chest] = 1; w.Look(); w.Look(); w.Place(1, 1, Chest);
        Check(AIFacilityLedger.Leave(w.Book, 1, 1, Chest, out var kept) && kept == null && w.Lines() == "f1:host", "the new one on the tile of a facility the host has: its row goes, the host's line stays");
        // the design's worker reads the rows of one moment
        var now = w.Book.RowsNow(); int n = now.Count; w.Book.Stand(9, 9, Furnace, 5); w.Book.Remove(Always, -9);
        Check(now.Count == n && now.At(9, 9) == null && now.At(Always, -9) != null, "the rows given to the base design's worker do not change with the ledger");
    }

    // T11: the file
    static void File()
    {
        var w = At((1, 1, Chest), (3, 1, Pot)); w.Break(1, 1, Chest, "enemy:CavelingBrute"); w.Look(); w.Look();
        var g = w.Book.Gone[0]; string t = w.Book.Write();
        Check(g.Items.Count == 1 && g.Items["Wood"] == 4 && g.Origin == "seen" && t.Contains("\"gone\":[\n{\"n\":1,\"x\":1,\"y\":1,\"item\":\"InventoryChest\",\"by\":\"\",\"origin\":\"seen\"") && t.Contains("\"who\":\"enemy:CavelingBrute\",\"items\":{\"Wood\":4},\"claim\":null,\"last\":null}\n]")
              && t.Contains(",\"next\":2,\"looked\":{\"base\":{\"x\":0,\"y\":0,") && AIPlacedObjects.TryRead(t, out var back) == AIBasePlanSet.ReadResult.Ok && back.Write() == t && back.Gone[0].Who == g.Who && back.Looked.Count == 2,
            "3-1 a line with who broke it and what the chest held when it died; written and read back byte for byte");
        w = At((1, 1, Chest)); w.Break(1, 1, Chest); w.Look(); w.Look();
        Check(w.Book.Gone[0].Items["IronHelm"] == 1, "not seen dying: the chest's contents as last read");
        // whose plan has it, how the last one went: kept as read, through a change of the line too
        const string claim = "\"claim\":{\"m\":\"Grok\",\"src\":\"llm:1\"},\"last\":{\"why\":\"ended\",\"m\":\"Grok\"}";
        string l = "{\"v\":1,\"objects\":[],\"gone\":[\n{\"n\":12,\"x\":1,\"y\":1,\"item\":\"CookingPot\",\"by\":\"Gemini\",\"origin\":\"ai\",\"unix\":5,\"st\":\"wait\",\"at\":9,\"who\":\"none\",\"items\":null," + claim + "}\n],\"next\":13,\"looked\":{\"base\":{\"x\":0,\"y\":0,\"unix\":7}},\"firsts\":{\"Furnace\":4}}\n";
        bool same = AIPlacedObjects.TryRead(l, out var lb) == AIBasePlanSet.ReadResult.Ok && lb.Write() == l;
        lb.Gone[0].State = FacilityGone.Host;
        Check(same && lb.Write().Contains("\"st\":\"host\"") && lb.Write().Contains(claim) && lb.Gone[0].ClaimBy == "Grok" && lb.Gone[0].ClaimSrc == "llm:1" && lb.Gone[0].LastWhy == "ended" && lb.Gone[0].LastBy == "Grok", "3-1 claim · last read and written as they were");
        // an older build: it knows v and objects alone, drops a row of an origin it does not know and keeps every other field
        var d = (Dictionary<string, object>)ExpJson.Parse(t); var old = new System.Text.StringBuilder("{\"v\":1,\"objects\":[]"); BPJson.Extra(old, BPJson.Unknown(d, "v", "objects"));
        Check(AIPlacedObjects.TryRead(old.Append("}\n").ToString(), out var ob) == AIBasePlanSet.ReadResult.Ok && ob.Gone.Count == 1 && ob.Next == 2 && ob.Looked.Count == 2, "T11 read and written by an older build: gone · next · looked kept");
        var warn = new List<string>();
        AIPlacedObjects.TryRead("{\"v\":1,\"objects\":[[1,2,\"Furnace\",\"\",\"seen\",5,0]],\"gone\":[{\"n\":0,\"x\":1,\"y\":1,\"item\":\"A\",\"st\":\"wait\"},{\"n\":4,\"x\":1,\"y\":1,\"item\":\"A\",\"st\":\"odd\"},3,{\"n\":7,\"x\":1,\"y\":1,\"item\":\"A\",\"st\":\"host\"},{\"n\":7,\"x\":2,\"y\":1,\"item\":\"A\",\"st\":\"host\"}],\"next\":2,\"looked\":{\"base\":3}}", out var bad, warn);
        Check(bad.Count == 1 && bad.Gone.Count == 1 && bad.Gone[0].N == 7 && bad.Next == 8 && bad.Looked.Count == 0 && warn.Count == 5, $"a line out of shape is dropped alone; the next number is past every one used ({warn.Count} warnings)");
        var seen = new AIPlacedObjects(); seen.Stand(2, 2, Furnace, 5);
        Check(!seen.FirstFromRows(Furnace) && AIBasePlanMove.Owner(Furnace, 2, 2, seen, null, null).text == AIBasePlanMove.Owner(Furnace, 2, 2, new AIPlacedObjects(), null, null).text, "4 a facility only seen: its owner and the first placing read as with no row");
        var notes = new AIPlacedObjects(); notes.Note(1, 1, Chest, "Gemini", "ai", 99, 0, new[] { (0, 0) }); AIPlacedObjects.TryRead(t, out var merged); merged.Merge(notes);
        Check(merged.Gone.Count == 0 && merged.At(1, 1).By == "Gemini", "a placing noted before the file was read: the line of its tile and item goes");
        // the design read's forget leaves the rows the looks judge
        var a = AreaInput.Blank("t", 0, 0, 10); var fr = new AIPlacedObjects(); fr.Stand(1, 1, Furnace, 5); fr.Stand(2, 2, Furnace, 5);
        var gone = fr.ForgetRead(a, o => o.X == 2);
        Check(gone.Count == 1 && gone[0] == (2, 2) && fr.At(1, 1) != null, "the base design's read drops only the rows it may");
        Check(AIFacilityLedger.ParseKey("chest:InventoryChest@-4,7", out string item, out int x, out int y) && item == Chest && x == -4 && y == 7 && !AIFacilityLedger.ParseKey("tile:1,2", out _, out _, out _) && !AIFacilityLedger.ParseKey(null, out _, out _, out _),
            "a chest key read back as its item and tile");
    }

    static void Spills()
    {
        // Member recovery (same tile / moved tile / fast back==true) opens spill when ground drops exist; empty fast back emits nothing
        var w = At((1, 1, Chest));
        w.Break(1, 1, Chest, "enemy:CavelingBrute"); w.Ground.Add((1, 1, "Wood")); w.Look(); w.Look();
        var pf = w.Facts(); pf.PlaceSrc = "llm:Gemini#1";
        w.Stand.Add((1, 1, Chest));
        w.Events = w.Rules.Placed(pf, 1, 1, Chest, "Gemini", 0, false, () => w.Stand, () => w.Book.Note(1, 1, Chest, "Gemini", AIPlacedObjects.Ai, w.Now / 1000, 0, new[] { (0, 0) }));
        Check(w.Book.Spills.Count == 1 && w.Book.Spills[0].X == 1 && w.Book.Spills[0].Y == 1
            && w.Book.Spills[0].ClaimBy == "Gemini" && w.Book.Spills[0].ClaimSrc == "llm:Gemini#1"
            && w.Events.Exists(e => e.Kind == FacilityChange.SpillOpened && e.N == w.Book.Spills[0].N && !e.Opened && !e.Taken),
            "SPILL member same-tile recovery opens claimed spill");

        // Moved recovery when old tile is unloaded (!SpillSure) preserves spill until loaded & confirmed empty for 2 looks / 2s
        w = At((1, 1, Chest));
        w.Break(1, 1, Chest, "enemy:CavelingBrute"); w.Look(); w.Look();
        w.Sure = (x, y) => x != 1;
        string mv = w.Place(5, 5, Chest);
        Check(mv.Contains("spillopened") && w.Book.Spills.Count == 1 && w.Book.Spills[0].X == 1 && w.Book.Spills[0].Y == 1,
            "SPILL unloaded recovery opens spill to preserve unknown ground state");
        // 1 empty look when loaded -> unloaded resets _spillEmpty -> 1 empty look again must not close -> 2nd consecutive empty look closes
        w.Sure = (x, y) => true;
        w.Settled = false;   // SettleSpills does not require whole-base Settled
        string e1 = w.Look(2000);
        w.Sure = (x, y) => x != 1;
        string eUnloaded = w.Look(2000);
        w.Sure = (x, y) => true;
        string e2 = w.Look(2000);
        string e3 = w.Look(2000);
        Check(!e1.Contains("spillcleared") && !eUnloaded.Contains("spillcleared") && !e2.Contains("spillcleared") && e3.Contains("spillcleared") && w.Book.Spills.Count == 0,
            $"SPILL SettleSpills ignores base Settled, resets counter when unloaded, closes on 2 consecutive loaded empty looks ({e1}/{e2}/{e3})");

        // Fast back == true recovery opens spill when ground has drops; host PutDown in Watch opens unclaimed spill
        w = At((1, 1, Chest));
        w.Break(1, 1, Chest, "enemy:CavelingBrute"); w.Ground.Add((1, 1, "Wood"));
        string fast = w.Place(1, 1, Chest);
        Check(fast.Contains("spillopened") && w.Book.Spills.Count == 1 && w.Book.Spills[0].ClaimBy == "Gemini",
            $"SPILL fast same-tile recovery before gone confirmation opens spill ({fast})");

        w = At((1, 1, Chest));
        w.Break(1, 1, Chest, "enemy:CavelingBrute"); w.Ground.Add((1, 1, "Wood")); w.Stand.Add((1, 1, Chest));
        string hostBack = w.Look();
        Check(hostBack.Contains("spillopened") && w.Book.Spills.Count == 1 && w.Book.Spills[0].ClaimBy == "",
            $"SPILL host PutDown in Watch opens unclaimed spill ({hostBack})");

        // DropOutside does not delete open Spills even when BaseAt == null
        w.Bases.Clear();
        w.Bases.Add(new ShareBase(Main, true, 60, 0));
        w.Look();
        Check(w.Book.Spills.Count == 1, "SPILL DropOutside never deletes open spills when base moves away");

        // Merge at same (X, Y) preserves another member's claim and updates claim only when unclaimed or same member
        w = At((1, 1, Chest));
        w.Break(1, 1, Chest, "enemy:CavelingBrute"); w.Ground.Add((1, 1, "Wood")); w.Look(); w.Look();
        w.Book.Spills.Add(new FacilitySpill { N = w.Book.NextId(), X = 1, Y = 1, Item = Chest, Items = new Dictionary<string, int> { { "Torch", 2 } }, ClaimBy = "Alice", ClaimSrc = "llm:Alice#3" });
        w.Place(1, 1, Chest);
        Check(w.Book.Spills.Count == 1 && w.Book.Spills[0].ClaimBy == "Alice" && w.Book.Spills[0].ClaimSrc == "llm:Alice#3"
            && w.Book.Spills[0].Items.ContainsKey("Wood") && w.Book.Spills[0].Items.ContainsKey("Torch"),
            "SPILL merge preserves another member's claim while uniting items");

        // ReleaseSpills uses ActiveSource/ActivePickups/ActiveContentsTiles (held plan releases immediately with LastWhy="ended")
        w = At((1, 1, Chest));
        w.Ground.Add((1, 1, "Wood"));
        var sp = new FacilitySpill { N = w.Book.NextId(), X = 1, Y = 1, Item = Chest, Items = new Dictionary<string, int> { { "Wood", 4 } }, ClaimBy = "Gemini", ClaimSrc = "llm:G#1" };
        w.Book.Spills.Add(sp);
        w.Plans["Gemini"] = new FacilityPlan { Source = "llm:G#1", ActiveSource = "llm:G#1", ActivePickups = new List<FacilityPickup> { new FacilityPickup { X = 1, Y = 1 } } };
        w.Look();
        bool keptActive = sp.ClaimBy == "Gemini";
        w.Plans["Gemini"] = new FacilityPlan { Source = "llm:G#1", ActiveSource = "", ActivePickups = new List<FacilityPickup>() };   // held plan
        string rel = w.Look();
        Check(keptActive && rel.Contains("spillunclaim") && sp.ClaimBy == "" && sp.LastWhy == FacilityGone.Ended && sp.LastBy == "Gemini",
            $"SPILL ReleaseSpills keeps active pickup claim and releases held plan claim with LastWhy=ended ({rel})");

        // OldSlot ignores all Spill* events
        foreach (var kind in new[] { FacilityChange.SpillOpened, FacilityChange.SpillCleared, FacilityChange.SpillForgot, FacilityChange.SpillClaim, FacilityChange.SpillUnclaim })
            Check(AIFacilityLedger.OldSlot(w.Book, new FacilityEvent { Kind = kind, N = 1, X = 1, Y = 1, Item = Chest }, out _) == FacilitySlotAct.None,
                $"SPILL OldSlot returns None for {kind}");

        // Loaded tile (TileSure=true) with SpillSure=false and 0 ground drops must not open a spill
        w = At((1, 1, Chest));
        w.Break(1, 1, Chest, "enemy:CavelingBrute"); w.Look(); w.Look();
        var loadedFacts = w.Facts();
        loadedFacts.SpillSure = (x, y) => false;
        loadedFacts.TileSure = (x, y) => true;
        w.Stand.Add((1, 1, Chest));
        w.Events = w.Rules.Placed(loadedFacts, 1, 1, Chest, "Gemini", 0, false, () => w.Stand, () => w.Book.Note(1, 1, Chest, "Gemini", AIPlacedObjects.Ai, w.Now / 1000, 0, new[] { (0, 0) }));
        Check(w.Book.Spills.Count == 0 && !w.Events.Exists(e => e.Kind == FacilityChange.SpillOpened),
            "SPILL TileSure=true && SpillSure=false && ground=0 does not open spill");

        // Break -> no Look -> Place on another tile (EmptyRow) preserves DeathAt items/members and LastItems fallback
        w = At((1, 1, Chest));
        w.Gemini["Wood"] = 2;
        w.Break(1, 1, Chest, "enemy:CavelingBrute"); w.Ground.Add((1, 1, "Wood"));
        string movedDeath = w.Place(6, 6, Chest);
        var movedEv = w.Events.Find(e => e.Kind == FacilityChange.Moved);
        Check(movedDeath.Contains("spillopened") && movedEv != null && movedEv.Items != null && movedEv.Items["Wood"] == 4
            && movedEv.BagThen != null && movedEv.BagThen["Wood"] == 2
            && w.Book.Spills.Count == 1 && w.Book.Spills[0].X == 1 && w.Book.Spills[0].Y == 1,
            $"SPILL Break -> no Look -> Place elsewhere preserves DeathAt items/members and opens spill ({movedDeath})");

        w = At((1, 1, Chest));
        w.Break(1, 1, Chest); w.Ground.Add((1, 1, "IronHelm"));
        string movedLast = w.Place(6, 6, Chest);
        var movedLastEv = w.Events.Find(e => e.Kind == FacilityChange.Moved);
        Check(movedLast.Contains("spillopened") && movedLastEv != null && movedLastEv.Items != null && movedLastEv.Items["IronHelm"] == 1
            && w.Book.Spills.Count == 1 && w.Book.Spills[0].X == 1 && w.Book.Spills[0].Y == 1,
            $"SPILL Break (unseen) -> no Look -> Place elsewhere falls back to LastItems and opens spill ({movedLast})");
    }

    static string Src(string rel) => Regex.Replace(System.IO.File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n"), @"//[^\n]*", "");

    static void Wiring()
    {
        string book = Src("AIFacilityBook.cs"), placed = Src("AIPlacedObjectBook.cs"), stock = Src("AIBaseStock.cs");
        int apply = stock.IndexOf("var res = AIBaseStock.Apply(", StringComparison.Ordinal), add = stock.IndexOf("AIFacilityBook.Add(server, facts, b.Id, rows, stations[b.Id], settled, !res.Unloaded, !sres.Unloaded && !sres.Deferred);", StringComparison.Ordinal), look = stock.IndexOf("AIFacilityBook.Look(server, facts, tileMiss);", StringComparison.Ordinal);
        Check(apply > 0 && add > apply && look > add && stock.Contains("AIFacilityBook.Rows(facts, b.Id, FacilityKind.Station)") && stock.Contains("foreach (var o in AIFacilityBook.Standing()) if (BaseOf(o.X, o.Y) != null) Hold.Note("),
            "wiring: each base read goes to the ledger after its table, looked at once all are in; the ledger's rows count for the none-found safety and their tiles are watched");
        Check(placed.Contains("if (!(_read && !_broken ? AIFacilityBook.Placed(book, t.x, t.y, item, Put, out changes) : Put())) return;") && placed.Contains("book.ForgetRead(a, _read && !_broken ? o => !AIFacilityBook.Judges(o)"),
            "2-9 wiring: a ledger not read or broken → the note and the forget as without the looks");
        Check(!Regex.IsMatch(book, @"\.(SetComponentData|AddComponent|RemoveComponent|DestroyEntity|SetBuffer|Instantiate)\b|EntityCommandBuffer") && !book.Contains("StartSkill"),
            "wiring: the game side reads the world only");
        string follow = book.Substring(book.IndexOf("internal static void Follow(", StringComparison.Ordinal));
        Check(book.IndexOf("AIPlacedObjectBook.Changed(f.Book);", StringComparison.Ordinal) < book.IndexOf("Follow(ev);", StringComparison.Ordinal) && follow.IndexOf("AIShare.ChestMoved(", StringComparison.Ordinal) < follow.IndexOf("AIBasePlan.FacilitySlot(", StringComparison.Ordinal),
            "3-2 wiring: the ledger, then the chest roles, then the design slot");
        int letGo = follow.IndexOf("if (act == FacilitySlotAct.Stands) AIBasePlanPlace.Stands(IdOf(there), e.X, e.Y); else AIBasePlan.FacilitySlot(e.Item, e.X, e.Y, act == FacilitySlotAct.Keep);", StringComparison.Ordinal), mark = follow.IndexOf("AIBasePlanPlace.Stands(IdOf(e.Item), e.ToX, e.ToY);", StringComparison.Ordinal);
        string plan = Src("AIBasePlanPlace.cs"), run = Src("AIBaseTidyRun.cs");
        Check(letGo > 0 && mark > letGo && follow.IndexOf("if (e.ByMember || e.Kind != FacilityChange.Moved && e.Kind != FacilityChange.Stands) continue;", StringComparison.Ordinal) is int skip && skip > letGo && skip < mark
              && Regex.Matches(plan, @"SeenThere\(s, (there|item)\);").Count == 2 && plan.Contains("if (s.State == BasePlanSlot.Free && s.ForMove == \"\") SeenThere(s, item);") && plan.Contains("else if (s.State == BasePlanSlot.Placed && s.Seen != item.ToString()) { s.Seen = item.ToString(); s.PlacedBy = \"\"; s.Origin = \"\"; s.Moved = 0; AIBasePlan.SlotChanged("),
            "N4 (1-4 · 1-5) wiring: an old tile's slot let go only with no facility of the ledger on that tile — one there: the slot stays placed, by it, and no slot is told open; then the free slot where a person's facility stands now placed as one seen there; a member's placing marks its own. A1-2 another facility on a placed slot: the owner and the move of the one before go");
        BasePlanSlot Slot(string by) => new BasePlanSlot { Id = "s1", Item = "station", State = BasePlanSlot.Placed, Seen = Iron, PlacedBy = by, X = 1, Y = 1 };
        var seen = new AIPlacedObjects(); seen.Stand(1, 1, Iron, 5);
        Check(AIBasePlanMove.Owner(Iron, 1, 1, seen, new[] { Slot("Gemini") }, null).owner == BasePlanMove.OwnerAi && AIBasePlanMove.Owner(Iron, 1, 1, seen, new[] { Slot("") }, null).owner == BasePlanMove.OwnerUnknown, "A1-2 a facility the host put on the tile of a member's: with that member still in the slot it would be moved unasked; with none it is asked first");
        string watch = Src("AIBaseTidyWatch.cs");
        bool Before(string src, string off, string then) { int i = src.IndexOf(then, StringComparison.Ordinal); return i > 0 && src.LastIndexOf(off, i, StringComparison.Ordinal) is int o && o > 0 && i - o < 260; }
        Check(Regex.Matches(run, @"AIPlacedObjectBook\.Moved\(").Count == 1 && run.Contains("internal static void Off(BasePlanMove m) { if (AIBasePlanMove.FromItsTile(m)) AIPlacedObjectBook.Moved(m.EntX, m.EntY, m.Item); }")
              && run.Contains("if (_broke && (!there || em.HasComponent<EntityDestroyedCD>(_ent) && em.IsComponentEnabled<EntityDestroyedCD>(_ent))) AIBaseTidyRun.Off(m);") && Regex.Matches(run, @"AIBasePlanMove\.Picked\(m, Me, unix\)").Count == 2
              && Before(run, "AIBaseTidyRun.Off(m);", "AIBasePlanMove.Picked(m, Me, unix); _pickedAt = now;") && Before(run, "AIBaseTidyRun.Off(m);", "AIBasePlanMove.Picked(m, Me, unix); SaveChar(") && run.Contains("{ AIBaseTidyRun.Off(m); m.State = BasePlanMove.Carry; m.Carrier = Me; }")
              && Before(watch, "AIBaseTidyRun.Off(m);", "AIBasePlanMove.HandOver(m, x,") && Before(watch, "AIBaseTidyRun.Off(m);", "AIBasePlanMove.HandOver(m, who, AIBasePlanMove.HandBag0(bag, AIBasePlanMove.Reserved(rec, m.Item, who, m)), unix);\n                AIBasePlan.MoveChanged($\"BASEPLAN move {m.Id} picked up by") && Before(watch, "AIBaseTidyRun.Off(m);", "AIBasePlanMove.ChestWait(m, x, y, unix);"),
            "N3 wiring: the ledger lets go of a move's object where the move takes it off its tile or finds it off it, before the move's state changes; nowhere else");
        Check(book.Contains("foreach (var (id, why) in Rules.Unlooked) AIPlayerSpikeMod.Log($\"FACILITY base {id}"), "L6 wiring: told in the log");
        Check(placed.Contains("if (!AIFacilityLedger.Leave(book, x, y, item, out var line)) return;")
              && Src("AIBasePlan.Judge.cs").Contains("input.Ledger = AIPlacedObjectBook.Ledger(_world)?.RowsNow();") && book.Contains("return AIFacilityLedger.Judges(BasesKnown,"),
            "wiring: the design's worker is given a copy of the rows; the design read asks the rule");
    }
}
