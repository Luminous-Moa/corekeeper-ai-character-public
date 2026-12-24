using System;
using System.Collections.Generic;
using System.IO;

// 기지 자원 동기화 K2b (2026-11-14, design.md 개정 1 7장 K2b, share-review.md R1 · R5 · R8 · G2 · G3): the game reader's rules in Core
// (Core/AIBaseStock.cs UploadWayOf · GoneReread · Rows, ShareRegistry.ChestRead) and, by its source text, the game side
// Verifies the base stock table reader wiring across game entry points.
public static class BaseStockReaderTests
{
    const string Main = "base";
    static readonly List<ShareBase> Bases = new List<ShareBase> { new ShareBase(Main, true, 0, 0), new ShareBase("tile:100,0", false, 100, 0) };
    static string BaseOfR(int x, int y) => AIBaseStock.BaseOf(Bases, null, x, y);
    static BoardChest C(int x, int y, params (string item, int n)[] items)
    {
        var c = new BoardChest { Key = $"chest:Chest@{x},{y}", X = x, Y = y, Free = 10, Slots = 18, Opened = true };
        foreach (var (item, n) in items) c.Items[item] = n;
        return c;
    }
    static BoardChest Mem(BoardChest c, string by, long ms) { c.SeenBy = by; c.SeenMs = ms; c.OpenedMs = ms; return c; }
    // AIShare.StockOf's chest part: opened rows inside a base
    static ShareStock StockOf(ShareBoard b, string item)
    {
        var s = new ShareStock { ChestsKnown = true };
        foreach (var c in b.Chests.Values)
        {
            if (!c.Opened || BaseOfR(c.X, c.Y) == null) continue;
            int n = c.Items.TryGetValue(item, out int v) ? v : 0;
            s.InChest[c.Key] = n; s.ChestNow += n;
        }
        return s;
    }
    static string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }
    static string Between(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return ""; int j = s.IndexOf(b, i + a.Length, StringComparison.Ordinal); return j < 0 ? s.Substring(i) : s.Substring(i, j - i); }

    public static void Run()
    {
        const long T0 = 5_000_000;
        string k = "chest:Chest@3,4";

        // BSTT-upload (#28, R8): a member's memory row of a chest of no base → PutChest as before; of a base never read → Seed; read once → Skip
        {
            var st = new BaseStockState();
            var w1 = AIBaseStock.UploadWayOf(st, BaseOfR, 60, 0, out string id1);
            var w2 = AIBaseStock.UploadWayOf(st, BaseOfR, 3, 4, out string id2);
            var b = new ShareBoard();
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C(3, 4, ("Wood", 4)) }, true, null, BaseOfR, T0);
            var w3 = AIBaseStock.UploadWayOf(st, BaseOfR, 3, 4, out string id3);
            var w4 = AIBaseStock.UploadWayOf(st, BaseOfR, 102, 3, out string id4);
            var w5 = AIBaseStock.UploadWayOf(null, BaseOfR, 3, 4, out _);
            Program.Check(w1 == AIBaseStock.UploadWay.Put && id1 == null && w2 == AIBaseStock.UploadWay.Seed && id2 == Main && w3 == AIBaseStock.UploadWay.Skip && id3 == Main
                && w4 == AIBaseStock.UploadWay.Seed && id4 == "tile:100,0" && w5 == AIBaseStock.UploadWay.Put,
                "BSTT-upload. no base: Put (as before); a base never read: Seed; a base read once: Skip (no memory row competes with the table); the outpost by its own read state");
            // the upload path as AIBaseStockReader.Upload runs it: Skip leaves the Live row as read; before the read the memory fills it
            var b2 = new ShareBoard(); var st2 = new BaseStockState();
            var mem = Mem(C(3, 4, ("Wood", 9)), "Gemini", T0 - 1000);
            if (AIBaseStock.UploadWayOf(st2, BaseOfR, mem.X, mem.Y, out string sid) == AIBaseStock.UploadWay.Seed) AIBaseStock.Seed(b2, st2, sid, new[] { mem }, BaseOfR);
            bool seeded = b2.Chests[k].Items["Wood"] == 9 && st2.Row(k).Seeded;
            AIBaseStock.Apply(b2, st2, Main, new List<BoardChest> { C(3, 4, ("Wood", 2)) }, true, null, BaseOfR, T0);
            var later = Mem(C(3, 4, ("Wood", 9)), "Gemini", T0 + 5000);   // a newer memory upload of the same chest
            bool skipped = AIBaseStock.UploadWayOf(st2, BaseOfR, later.X, later.Y, out _) == AIBaseStock.UploadWay.Skip;
            if (!skipped) b2.PutChest(later);
            Program.Check(seeded && skipped && b2.Chests[k].Items["Wood"] == 2 && st2.IsLive(k) && b2.Chests[k].SeenBy == "",
                "BSTT-upload 2. before the first read the memory row seeds the table; after it a newer memory upload does not overwrite the read row (PutChest is not reached)");
        }

        // BSTT-gone (#32, G2): a member saw a base chest gone — not off the board, its base read at the next R1 / R2; gone there with
        // its tile loaded: missed, twice: removed. A station or a chest of no base: MarkGone as before
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C(3, 4, ("Wood", 4)), C(5, 5) }, true, null, BaseOfR, T0);
            bool due0 = AIBaseStock.Due(st, Main, T0 + 100);
            bool rr = AIBaseStock.GoneReread(st, k, BaseOfR, out string gid);
            bool kept = b.Chests.ContainsKey(k) && !b.Gone.ContainsKey(k);
            bool due1 = AIBaseStock.Due(st, Main, T0 + 100);
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C(5, 5) }, true, null, BaseOfR, T0 + 100);
            bool missed = b.Chests.ContainsKey(k) && st.Row(k).Missed == 1 && !st.Of(Main).Forced;
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C(5, 5) }, true, null, BaseOfR, T0 + 2200);
            bool station = AIBaseStock.GoneReread(st, "station:Furnace@2,1", BaseOfR, out _), outside = AIBaseStock.GoneReread(st, "chest:Chest@60,0", BaseOfR, out _);
            Program.Check(!due0 && rr && gid == Main && kept && due1 && missed && !b.Chests.ContainsKey(k) && !station && !outside && !AIBaseStock.GoneReread(st, "", BaseOfR, out _),
                "BSTT-gone. a base chest seen gone: kept on the board, its base read at once (Forced), missed, then removed by the second read; a station / a chest of no base → MarkGone as before");
            // the off path is the base commit's: MarkGone drops the row, a newer read puts it back (K1 BSTK-merge 5)
            var b2 = new ShareBoard(); var st2 = new BaseStockState();
            AIBaseStock.Apply(b2, st2, Main, new List<BoardChest> { C(3, 4, ("Wood", 4)) }, true, null, BaseOfR, T0);
            b2.MarkGone(k, T0 + 10);
            bool dropped = !b2.Chests.ContainsKey(k);
            b2.PutChest(Mem(C(3, 4, ("Wood", 4)), "Gemini", T0 + 5));   // an older sighting: stays out
            bool heldOut = !b2.Chests.ContainsKey(k);
            AIBaseStock.Apply(b2, st2, Main, new List<BoardChest> { C(3, 4, ("Wood", 4)) }, true, null, BaseOfR, T0 + 20);
            Program.Check(dropped && heldOut && b2.Chests.ContainsKey(k) && !b2.Gone.ContainsKey(k), "BSTT-gone 2. MarkGone · PutChest · Gone with Apply: gone drops it, an older sighting stays out, the newer read puts it back");
        }

        // BSTT-order (R1, the real order): R3a (NoteOpened) reads the chest before Completed → NoteTaken records the take against the
        // board's count after it; the next take check reads the chest (R3c) and clears every record of it → unseen 0, MineGone 0, also
        // when the host took from it within the 30 s. Without the reads (switch off) the record stays and MineGone counts the host's take.
        {
            var b = new ShareBoard(); var st = new BaseStockState(); var reg = new ShareRegistry();
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C(3, 4, ("CopperBar", 3)) }, true, null, BaseOfR, T0);
            // Claude takes 2: the chest holds 1
            AIBaseStock.ApplyOne(b, st, C(3, 4, ("CopperBar", 1)), BaseOfR, T0 + 100); reg.ChestRead(k);          // R3a in NoteOpened
            int boardAfter = b.Chests[k].Items["CopperBar"];
            reg.NoteChestTake("Claude", "CopperBar", k, 2, boardAfter, T0 + 110);                                  // NoteTaken (Completed, after it)
            int unseenAt1 = reg.UnseenChestTake("Claude", "CopperBar", k, b.Chests[k].Items["CopperBar"], T0 + 120);
            // the host takes the 1 left within 30 s; the table does not know yet. Off: no read, the check sees board 1, chest 0
            int offUnseen = unseenAt1, offGone = AIShareRules.MineGone(0, boardAfter, offUnseen);
            // on: the take check reads the chest first (R3c) and clears the records
            AIBaseStock.ApplyOne(b, st, C(3, 4), BaseOfR, T0 + 5000); int cleared = reg.ChestRead(k);
            int boardNow = b.Chests[k].Items.TryGetValue("CopperBar", out int bn) ? bn : 0;
            int onUnseen = reg.UnseenChestTake("Claude", "CopperBar", k, boardNow, T0 + 5010), onGone = AIShareRules.MineGone(0, boardNow, onUnseen);
            Program.Check(boardAfter == 1 && unseenAt1 == 2 && offGone == 1 && cleared == 1 && boardNow == 0 && onUnseen == 0 && onGone == 0,
                $"BSTT-order 1. real order R3a → NoteTaken (board after = 1, record of 2 waits); host takes 1: without a read MineGone {offGone} (my take counted twice), with R3c the record goes, unseen {onUnseen}, MineGone {onGone}");
            // a full read (R1 / R2) clears every member's record of a chest it read, and only of chests it read
            reg.NoteChestTake("Claude", "CopperBar", k, 1, 0, T0 + 6000); reg.NoteChestTake("Gemini", "CopperBar", k, 1, 0, T0 + 6000); reg.NoteChestTake("Gemini", "Wood", "chest:Chest@60,0", 1, 0, T0 + 6000);
            var read = new List<BoardChest> { C(3, 4) };
            var res = AIBaseStock.Apply(b, st, Main, read, true, null, BaseOfR, T0 + 7000);
            int n = 0; if (!res.Unloaded) foreach (var r in read) n += reg.ChestRead(r.Key);
            Program.Check(n == 2 && reg.UnseenChestTake("Gemini", "Wood", "chest:Chest@60,0", 0, T0 + 7000) == 1 && reg.ChestRead("") == 0,
                "BSTT-order 2. a full read clears the records of every chest in the read list (both members'), not of a chest outside it");
        }

        // BSTT-deposit (R5): what was deposited for Claude in a base chest stays counted while that chest's tile is not loaded (kept
        // row); after two loaded misses the row goes and DepositNow is 0 (the chest is gone)
        {
            var b = new ShareBoard(); var st = new BaseStockState(); var reg = new ShareRegistry();
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C(3, 4, ("CopperBar", 4)), C(5, 5) }, true, null, BaseOfR, T0);
            reg.AddOwed("Grok", "CopperBar", 4, "Claude", k, "Claude 몫", T0);
            reg.StoreConfirmed("Grok", "CopperBar", 4, k, true, T0);
            int Dep() { int s = 0; foreach (var (d, now) in reg.DepositNow("CopperBar", StockOf(b, "CopperBar"))) if (d.Owner == "Claude") s += now; return s; }
            int before = Dep();
            Func<int, int, bool> edge = (x, y) => !(x == 3 && y == 4);
            for (int i = 1; i <= 3; i++) AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C(5, 5) }, true, edge, BaseOfR, T0 + 2000 * i);
            int unloadedTile = Dep();
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C(5, 5) }, true, null, BaseOfR, T0 + 10000);
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C(5, 5) }, true, null, BaseOfR, T0 + 12000);
            Program.Check(before == 4 && unloadedTile == 4 && Dep() == 0 && !b.Chests.ContainsKey(k),
                $"BSTT-deposit. a deposit counted 4 while its chest's tile is not loaded (3 reads), 0 after two loaded misses removed the row");
        }

        // BSTT-rows (#35, G3): the table's rows as copies with the table's facts, base rows only, by key
        {
            var b = new ShareBoard(); var st = new BaseStockState();
            AIBaseStock.Seed(b, st, "tile:100,0", new[] { Mem(C(102, 3, ("Wood", 1)), "Claude", T0) }, BaseOfR);
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C(3, 4, ("Wood", 4)), C(5, 5) }, true, null, BaseOfR, T0);
            AIBaseStock.Apply(b, st, Main, new List<BoardChest> { C(3, 4, ("Wood", 4)) }, true, null, BaseOfR, T0 + 2000);
            b.PutChest(Mem(C(60, 0, ("Stone", 3)), "Gemini", T0));
            var rows = AIBaseStock.Rows(b, st, BaseOfR);
            var r1 = rows.Find(r => r.Row.Key == k); var r2 = rows.Find(r => r.Row.Key == "chest:Chest@5,5"); var r3 = rows.Find(r => r.Row.Key == "chest:Chest@102,3");
            r1.Row.Items["Wood"] = 99;
            Program.Check(rows.Count == 3 && rows[0].Row.Key == "chest:Chest@102,3" && r1.Live && r1.ReadMs == T0 + 2000 && r1.BaseRead && !r1.Stale && r2.Missed == 1 && r3.Seeded && !r3.Live && r3.Base == "tile:100,0" && !r3.BaseRead
                && b.Chests[k].Items["Wood"] == 4 && rows.TrueForAll(r => r.Row.X != 60) && AIBaseStock.Rows(b, null, BaseOfR).Count == 3,
                "BSTT-rows. base rows only (the one outside left out), by key, with Live · ReadMs · Missed · Seeded · the base's read state; copies (a change does not reach the board)");
        }

        // BSTT-wiring: every reader hook is wired at its entry point (always active)
        {
            string inv = Src("AIInventory.cs"), bas = Src("AIBase.cs"), share = Src("AIShare.cs"), board = Src("AIShare.WorldBoard.cs"), rep = Src("AIReportGather.cs"), mat = Src("AIPlanner.Materials.cs"), dec = Src("AIDecisions.cs"), rd = Src("AIBaseStock.cs"), chat = Src("AIPlayerSpikeMod.Chat.cs"), body = Src("AIBody.cs");
            int calls = 0;
            foreach (var f in new[] { "AIInventory.cs", "AIBase.cs", "AIShare.cs", "AIShare.WorldBoard.cs", "AIPlanReport.cs", "AIReportGather.cs", "AIPlanner.Materials.cs", "AIDecisions.cs", "AIPlayerSpikeMod.Chat.cs", "AISmelt.cs", "AICraft.cs", "AIBrain.CraftScript.cs", "AIPlanner.Share.cs" })
                foreach (var line in Src(f).Split('\n'))
                {
                    string t = line.Trim(); int at = t.IndexOf("AIBaseStockReader.", StringComparison.Ordinal);
                    if (at < 0 || t.StartsWith("//", StringComparison.Ordinal)) continue;
                    calls++;
                }
            Program.Check(calls == 22, $"BSTT-wiring 1. reader call sites wired across game files: {calls} calls");
            string opened = Between(bas, "public static ChestMem NoteOpened(", "\n    }\n"), button = Between(bas, "public static void NoteButtonChests(", "\n    }\n"), cap = Between(inv, "internal static int ShareTakeCap(World world, Entity chest", "\n    }\n");
            string transfer = Between(inv, "private BodyInput TransferTick(", "\n    }\n");
            int openedChest = transfer.IndexOf("AIBase.NoteOpened(", StringComparison.Ordinal);
            Program.Check(opened.IndexOf("AIBaseStockReader.ReadView(v,", StringComparison.Ordinal) > opened.IndexOf("if (v == null) return null;", StringComparison.Ordinal) && opened.IndexOf("if (v == null) return null;", StringComparison.Ordinal) > 0
                && button.IndexOf("AIBaseStockReader.ReadChests(server, near, \"button\");", StringComparison.Ordinal) >= 0 && button.IndexOf("ReadChests(", StringComparison.Ordinal) < button.IndexOf("m.openedUnix <= 0) continue;", StringComparison.Ordinal)
                && cap.IndexOf("AIBaseStockReader.ReadOne(world, chest, \"take cap\");", StringComparison.Ordinal) > 0 && cap.IndexOf("AIBaseStockReader.ReadOne(", StringComparison.Ordinal) < cap.IndexOf("AIShare.ChestTakeAllowed(", StringComparison.Ordinal)
                && openedChest >= 0 && openedChest < transfer.IndexOf("AIInventory.Completed(", StringComparison.Ordinal),
                "BSTT-wiring 2. R3a after NoteOpened's view and before Completed -> NoteTaken; R3b before the memory filter; R3c before ChestTakeAllowed");
            Program.Check(rep.IndexOf("AIBaseStockReader.ReadDue(server, \"report\");", StringComparison.Ordinal) > 0 && rep.IndexOf("AIBaseStockReader.ReadDue(server, \"report\")", StringComparison.Ordinal) < rep.IndexOf("AIShare.TeamGather(", StringComparison.Ordinal)
                && Between(mat, "private static PlanWorld PlanWorldNow(", "var w = new PlanWorld").Contains("AIBaseStockReader.ReadDue(server, \"plan\");")
                && board.Contains("if (AIBaseStockReader.Upload(bc)) continue;") && board.IndexOf("AIBaseStockReader.Upload(bc)", StringComparison.Ordinal) < board.IndexOf("Board.PutChest(bc);", StringComparison.Ordinal)
                && board.Contains("if (AIBaseStockReader.GoneIsReread(key)) return; Board.MarkGone(key, NowMs);")
                && bas.IndexOf("AIBaseStockReader.BasesChanged();", StringComparison.Ordinal) > bas.IndexOf("AIShare.BasesChanged();   // 공용 다기지 검수 L4", StringComparison.Ordinal) && bas.IndexOf("AIShare.BasesChanged();   // 공용 다기지 검수 L4", StringComparison.Ordinal) > 0
                && !dec.Contains("\"basestock.on\"")
                && body.Contains("\"basestock\",") && chat.Contains("case \"basestock\":")
                && rd.Contains("AIShare.Registry.ChestRead(r.Key);") && rd.Contains("AIShare.Registry.ChestRead(row.Key);") && rd.Contains("AILoadArea.TileIn(circles, x, y, LoadRing.Immediate) && AILoadArea.EnableIn(cams, x, y) && Hold.Held($\"tile:{x},{y}\", now)") && rd.Contains("bool settled = Hold.Held(\"base:\" + b.Id, now);") && share.Contains("AIBaseStockReader.Watch(server);")
                && share.Contains("AIBaseStockReader.ReadDue(server, \"tick\");") && share.IndexOf("AIBaseStockReader.ReadDue(server, \"tick\")", StringComparison.Ordinal) < share.IndexOf("if (m.Gate.Due(sig, look, now) == null) return;", StringComparison.Ordinal)
                && share.IndexOf("AIBaseStockReader.Watch(server)", StringComparison.Ordinal) < share.IndexOf("if (m.Gate.Due(sig, look, now) == null) return;", StringComparison.Ordinal) && rd.Contains("AILoadArea.BaseIn(circles, AIBaseArea.ShareBox(b), b.X, b.Y, AIShareRules.BaseChestRadius)") && rd.Contains("ComponentType.ReadOnly<KeepAreaLoadedCD>()") && !rd.Contains("new AITileReader(")
                && Between(rd, "public static bool Upload(", "\n    }\n").Contains("catch (Exception e) { AIPlayerSpikeMod.LogError(\"basestock: upload failed")
                && rd.Contains("AIFrameProf.S(\"basestock.read\")") && rd.Contains("AIFrameProf.S(\"basestock.one\")"),
                "BSTT-wiring 3. R1 before TeamReport, R2 at PlanWorldNow's top, the 1 s Watch and the 2 s tick read at AIShare.Tick's top, the upload / gone / bases-changed hooks, the TEST ONLY command, ChestRead on every read, the load circles, the upload's catch, the frame cost");
            // AITileReader.Loaded: the function of 기지범위 S2 (basearea-s2-20261114 a118f682), the same name and meaning
            string tr = Src("AITileReader.cs");
            Program.Check(tr.Contains("public bool Loaded(int2 p, out bool bare)") && Between(tr, "public bool Loaded(int2 p, out bool bare)", "\n    }\n").Contains("if (!SubMapOf(key, out var layers)) return false;"),
                "BSTT-wiring 4. AITileReader.Loaded(int2, out bare) as on 기지범위 S2 (a118f682)");
            // K5 결함 2 (live-k5/cause.md 2-5): 2A the table's chest query takes Disabled entities and counts them for the read line; 2B the
            // holds need an enable circle (PlayerGhost.cameraPosition, default query as the game's), the tile miss too; the diagnostic camera
            // list on 'loaded but no chest' / 'new'; Circles (KeepAreaLoadedCD) as it was
            string read = Between(rd, "private static void Read(World server, string why, bool force)", "\n    }\n"), hold = Between(rd, "private static void NoteHold(", "\n    }\n");
            string chq = Between(rd, "public static List<Entity> ChestEntities(World server)", "\n    }\n");
            string pts = Between(rd, "public static List<(float X, float Y)> EnablePoints(World server)", "\n    }\n"), circ = Between(rd, "public static List<LoadCircle> Circles(World server)", "\n    }\n");
            Program.Check(chq.Contains("All = new[] { ComponentType.ReadOnly<InventoryAutoTransferEnabledCD>(), ComponentType.ReadOnly<LocalTransform>() },") && chq.Contains("Options = EntityQueryOptions.IncludeDisabledEntities,")
                && chq.Contains("using (var q = em.CreateEntityQuery(desc))") && read.Contains("foreach (var e in ChestEntities(server))") && !read.Contains("em.CreateEntityQuery(ComponentType.ReadOnly<InventoryAutoTransferEnabledCD>()")
                && read.Contains("if (em.HasComponent<Disabled>(e))") && read.Contains("tileMiss, BaseOf, now, settled, off, AIFacilityBook.Rows(facts, b.Id, FacilityKind.Chest));") && read.Contains("var cams = EnablePoints(server);") && read.Contains("NoteHold(circles, cams, now);")
                && read.Contains("res.NoneFound || res.Added.Count > 0 ? $\" cams {CameraWords(server)}\" : \"\"")
                && hold.Contains("AILoadArea.BaseIn(circles, box, b.X, b.Y, AIShareRules.BaseChestRadius, LoadRing.Immediate) && AILoadArea.EnableBaseIn(cams, box, b.X, b.Y, AIShareRules.BaseChestRadius)")   /* C8 + basestock: by the range's box */
                && hold.Contains("AILoadArea.TileIn(circles, c.X, c.Y, LoadRing.Immediate) && AILoadArea.EnableIn(cams, c.X, c.Y)")
                && hold.Contains("AIShare.Board.Stations.Values")
                && rd.Contains("NoteHold(Circles(server), EnablePoints(server), now);")
                && pts.Contains("em.CreateEntityQuery(ComponentType.ReadOnly<PlayerGhost>())") && pts.Contains(".cameraPosition;") && !pts.Contains("IncludeDisabledEntities")
                && circ.Contains("em.CreateEntityQuery(ComponentType.ReadOnly<KeepAreaLoadedCD>(), ComponentType.ReadOnly<LocalTransform>())") && circ.Contains("l.Add(new LoadCircle(t.x, t.y, k.KeepLoadedRadius, k.StartLoadRadius, k.ImmediateLoadRadius));"),
                "BSTT-wiring 5 (K5 결함 2). the chest query takes Disabled entities (2A, counted for the read line); the base / tile holds and the tile miss need an enable circle round a PlayerGhost.cameraPosition (2B, enabled players as the game); the camera list on 'no chest' / 'new'; Circles unchanged");

            // B3: ReadDue selects loaded base furnace slot reads on report even inside 2s due window without forcing chests/presence; tick/plan/farm keep due cadence.
            var stockSt = new BaseStockState();
            var stationSt = new BaseStationState();
            var boardB3 = new ShareBoard();
            AIBaseStock.Apply(boardB3, stockSt, Main, new List<BoardChest>(), true, null, BaseOfR, T0);
            AIBaseStock.Apply(boardB3, stockSt, "tile:100,0", new List<BoardChest>(), true, null, BaseOfR, T0);
            int loadChecksTick = 0;
            AIBaseStationSync.SelectReadTargets(Bases, stockSt, stationSt, isReport: false, force: false, T0 + 500, b => { loadChecksTick++; return true; }, out var tickDue, out _, out _, out var tickSlots);
            AIBaseStationSync.SelectReadTargets(Bases, stockSt, stationSt, isReport: true, force: false, T0 + 500, b => b.Id == Main, out var repDue, out _, out var repLoaded, out var repSlots);
            AIBaseStationSync.SelectReadTargets(Bases, stockSt, stationSt, isReport: true, force: false, T0 + 500, b => false, out var unlDue, out _, out _, out var unlSlots);
            AIBaseStationSync.SelectReadTargets(Bases, stockSt, stationSt, isReport: true, force: false, T0 + 3000, b => b.Id == Main, out var bothDue, out _, out _, out var bothSlots);
            string sharesSrc = Src("AIShare.Shares.cs");
            Program.Check(tickDue.Count == 0 && tickSlots.Count == 0 && loadChecksTick == 0
                && repDue.Count == 0 && repLoaded.Contains(Main) && repSlots.Contains(Main) && !repSlots.Contains("tile:100,0")
                && unlDue.Count == 0 && unlSlots.Count == 0
                && bothDue.Count == 2 && bothSlots.Count == 1 && bothSlots.Contains(Main)
                && rd.Contains("AIBaseStationSync.BeginReportRead(StationState);")
                && read.Contains("AIBaseStationSync.SelectReadTargets(")
                && read.Contains("AISmelt.TryReadBaseReportState(server, e, oid, t, now, out var slotState)")
                && read.Contains("AIBaseStationSync.ApplyReportStates(AIShare.Board, StationState, id, slotReads[id], BaseOf, markFresh: isReport, existingOnly: !ids.Contains(id));")
                && rep.Contains("F.BaseFurnaces = AISmelt.CaptureBaseFurnaceStates(F.Stations);")
                && rep.Contains("F.SmeltUsable = AIShare.CaptureSmeltUsable(F.SmeltStationFacts, reportNowMs, out F.ReportShareEvals, F.BaseFurnaces);")
                && rep.Contains("AIShare.TeamGather(F.ReportId, out F.TeamShown, out F.TeamNames, F.BaseFurnaces, reportNowMs, F.ReportShareEvals, coop)")
                && board.Contains("SharedRows(a.Name, baseFurnaces, ms, reportShareEvals)")
                && sharesSrc.Contains("Board.ChestStockOf(item, BoardBase, ChestNoWay)")
                && sharesSrc.Contains("AIShareClaims.ComputeReportSmeltUsable("),
                "BSTT-B3. ReadDue skips non-report within 2s, includes loaded bases for report slot reads without forcing chests/presence, combines due+report in one StationEntities pass, and wires E18a->E21 baseFurnaces + B4 smelt usable");
        }
    }
}
