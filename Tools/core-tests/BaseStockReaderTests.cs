using System;
using System.Collections.Generic;
using System.IO;

// 기지 자원 동기화 K2b (2026-11-14, design.md 개정 1 7장 K2b, share-review.md R1 · R5 · R8 · G2 · G3): the game reader's rules in Core
// (Core/AIBaseStock.cs UploadWayOf · GoneReread · Rows, ShareRegistry.ChestRead) and, by its source text, the game side
// (AIBaseStock.cs AIBaseStockReader and its call sites): every hook behind AITestSwitches.BaseStock (the switch off = the base commit).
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

        // BSTT-wiring: every hook is behind AITestSwitches.BaseStock (the switch off = the base commit's code path), at the places of
        // design.md 개정 1 2-1 (R1 · R2 · R3a · R3b · R3c) and 4-2 (#28 · #32 · R6 · G6), the reader's entry points check it again
        {
            string inv = Src("AIInventory.cs"), bas = Src("AIBase.cs"), share = Src("AIShare.cs"), board = Src("AIShare.WorldBoard.cs"), rep = Src("AIPlanReport.cs"), mat = Src("AIPlanner.Materials.cs"), dec = Src("AIDecisions.cs"), rd = Src("AIBaseStock.cs"), chat = Src("AIPlayerSpikeMod.Chat.cs"), body = Src("AIBody.cs");
            var bad = new List<string>(); int calls = 0;
            foreach (var f in new[] { "AIInventory.cs", "AIBase.cs", "AIShare.cs", "AIShare.WorldBoard.cs", "AIPlanReport.cs", "AIPlanner.Materials.cs", "AIDecisions.cs", "AIPlayerSpikeMod.Chat.cs", "AISmelt.cs", "AICraft.cs", "AIBrain.CraftScript.cs", "AIPlanner.Share.cs" })
                foreach (var line in Src(f).Split('\n'))
                {
                    string t = line.Trim(); int at = t.IndexOf("AIBaseStockReader.", StringComparison.Ordinal);
                    if (at < 0 || t.StartsWith("//", StringComparison.Ordinal)) continue;
                    calls++;
                    bool guarded = t.Contains("if (AITestSwitches.BaseStock) AIBaseStockReader.") || t.Contains("if (AITestSwitches.BaseStock && AIBaseStockReader.")
                        || t.Contains("AIBaseStockReader.State.Clear();")                                   // AIShare.Clear: the state empties with the board (empty while off)
                        || t.Contains("AIBaseStock.Rows(Board, AIBaseStockReader.State, AIBaseStockReader.BaseOf)")   // BaseChestRows: read API, no caller in K2b
                        || t.Contains("if (!bsOn) AIBaseStockReader.SwitchedOff();")                        // the switch itself turned off
                        || t.Contains("else AIBaseStockReader.Command(server, _serverPlayer, parts);")      // the TEST ONLY command (testcmds.on)
                        || t.Contains("views.ConvertAll(v => v.Row), (x, y) => AIBaseStockReader.BaseOf(x, y) != null);")   // K3 AIBase.KnownChests, behind its first line (BSTC-wiring)
                        || f == "AIBase.cs" && t.Contains("AIBaseStockReader.State.Ver")
                        // 기지 자원 원칙 재검수 하-16 (4659d4af): SpentTableChest's cache key — the line right after its off return (`!AITestSwitches.BaseStock … return null;`), so it never runs while off
                        || f == "AIInventory.cs" && t.Contains("tableVer = AIBaseStockReader.State.Ver, chestVer = AIBase.ChestVer, moved = S.moved;")
                            && inv.Contains("if (item == ObjectID.None || !AITestSwitches.BaseStock || !AIChestAreas.GoalChest(where, out int2 tile)) return null;\n        int frame = UnityEngine.Time.frameCount, tableVer = AIBaseStockReader.State.Ver,")
                        || t.Contains("AITestSwitches.BaseStock ? AIBaseStockReader.State : null");   // K4 TeamReport: the table only with the switch on   // KnownChests' frame cache key (share-review-k2 G-K3-1), behind the same line
                    if (!guarded) bad.Add($"{f}: {t}");
                }
            Program.Check(bad.Count == 0 && calls == 19,$"BSTT-wiring 1. every call of the reader in the game files is behind AITestSwitches.BaseStock (or is the switch / the clear / the test command): {calls} calls{(bad.Count > 0 ? " — not: " + string.Join(" | ", bad) : "")}");
            bool entries = true;
            foreach (var e in new[] { "public static void ReadDue(", "public static void ReadView(", "public static void ReadOne(", "public static void ReadChests(", "public static bool Upload(", "public static bool GoneIsReread(", "public static void BasesChanged(" })
                if (!Between(rd, e, "\n    }\n").Contains("if (!AITestSwitches.BaseStock")) entries = false;
            string opened = Between(bas, "public static ChestMem NoteOpened(", "\n    }\n"), button = Between(bas, "public static void NoteButtonChests(", "\n    }\n"), cap = Between(inv, "internal static int ShareTakeCap(World world, Entity chest", "\n    }\n");
            string transfer = Between(inv, "private BodyInput TransferTick(", "\n    }\n");
            int openedChest = transfer.IndexOf("AIBase.NoteOpened(", StringComparison.Ordinal);
            Program.Check(entries
                && opened.IndexOf("if (AITestSwitches.BaseStock) AIBaseStockReader.ReadView(v,") > opened.IndexOf("if (v == null) return null;") && opened.IndexOf("if (v == null) return null;") > 0
                && button.IndexOf("if (AITestSwitches.BaseStock) AIBaseStockReader.ReadChests(server, near, \"button\");") >= 0 && button.IndexOf("ReadChests(") < button.IndexOf("m.openedUnix <= 0) continue;")
                && cap.IndexOf("AIBaseStockReader.ReadOne(world, chest, \"take cap\");") > 0 && cap.IndexOf("AIBaseStockReader.ReadOne(") < cap.IndexOf("AIShare.ChestTakeAllowed(")
                && openedChest >= 0 && openedChest < transfer.IndexOf("AIInventory.Completed(", StringComparison.Ordinal),
                "BSTT-wiring 2. the reader's entry points check the switch again; R3a after NoteOpened's view and before Completed → NoteTaken (the real order); R3b before the memory filter; R3c before ChestTakeAllowed");
            Program.Check(rep.IndexOf("if (AITestSwitches.BaseStock) AIBaseStockReader.ReadDue(server, \"report\");") > 0 && rep.IndexOf("AIBaseStockReader.ReadDue(server, \"report\")") < rep.IndexOf("AIShare.TeamReport(")
                && Between(mat, "private static PlanWorld PlanWorldNow(", "var w = new PlanWorld").Contains("if (AITestSwitches.BaseStock) AIBaseStockReader.ReadDue(server, \"plan\");")
                && board.Contains("if (AITestSwitches.BaseStock && AIBaseStockReader.Upload(bc)) continue;") && board.IndexOf("AIBaseStockReader.Upload(bc)") < board.IndexOf("Board.PutChest(bc);")
                && board.Contains("if (AITestSwitches.BaseStock && AIBaseStockReader.GoneIsReread(key)) return; Board.MarkGone(key, NowMs);")
                && bas.IndexOf("if (AITestSwitches.BaseStock) AIBaseStockReader.BasesChanged();") > bas.IndexOf("AIShare.BasesChanged();   // 공용 다기지 검수 L4") && bas.IndexOf("AIShare.BasesChanged();   // 공용 다기지 검수 L4") > 0
                // 2026-11-17 기본 켬(사용자 결정, 합본): the switch is basestock.off — no file = on, the off file wins (was basestock.on)
                && dec.Contains("try { bsOff = File.Exists(Path.Combine(Dir, BaseStockOffFile)); } catch { }") && dec.Contains("bool bsOn = !bsOff;")
                && dec.Contains("BaseStockOffFile = \"basestock.off\"") && !dec.Contains("\"basestock.on\"") && dec.Contains("public static bool BaseStock;")
                && body.Contains("\"basestock\",") && chat.Contains("case \"basestock\":")
                && rd.Contains("AIShare.Registry.ChestRead(r.Key);") && rd.Contains("AIShare.Registry.ChestRead(row.Key);") && rd.Contains("AILoadArea.TileIn(circles, x, y, LoadRing.Immediate) && AILoadArea.EnableIn(cams, x, y) && Hold.Held($\"tile:{x},{y}\", now)") && rd.Contains("bool settled = Hold.Held(\"base:\" + b.Id, now);") && share.Contains("if (AITestSwitches.BaseStock) AIBaseStockReader.Watch(server);")
                && share.Contains("if (AITestSwitches.BaseStock) AIBaseStockReader.ReadDue(server, \"tick\");") && share.IndexOf("AIBaseStockReader.ReadDue(server, \"tick\")") < share.IndexOf("if (m.Gate.Due(sig, look, now) == null) return;")
                && share.IndexOf("AIBaseStockReader.Watch(server)") < share.IndexOf("if (m.Gate.Due(sig, look, now) == null) return;") && rd.Contains("AILoadArea.BaseIn(circles, AIBaseArea.ShareBox(b), b.X, b.Y, AIShareRules.BaseChestRadius)")   /* 기지범위 C8 + basestock: DiskIn → BaseIn (the range's box, no range = DiskIn) */ && rd.Contains("ComponentType.ReadOnly<KeepAreaLoadedCD>()") && !rd.Contains("new AITileReader(")
                && Between(rd, "public static bool Upload(", "\n    }\n").Contains("catch (Exception e) { AIPlayerSpikeMod.LogError(\"basestock: upload failed")
                && rd.Contains("AIFrameProf.S(\"basestock.read\")") && rd.Contains("AIFrameProf.S(\"basestock.one\")"),
                "BSTT-wiring 3. R1 before TeamReport, R2 at PlanWorldNow's top, the 1 s Watch and the 2 s tick read at AIShare.Tick's top (before the publish gate), the upload / gone / bases-changed hooks, the switch file, the TEST ONLY command, ChestRead on every read, the load circles (no tile reader), the upload's catch, the frame cost");
            // AITileReader.Loaded: the function of 기지범위 S2 (basearea-s2-20261114 a118f682), the same name and meaning
            string tr = Src("AITileReader.cs");
            Program.Check(tr.Contains("public bool Loaded(int2 p, out bool bare)") && Between(tr, "public bool Loaded(int2 p, out bool bare)", "\n    }\n").Contains("if (!SubMapOf(key, out var layers)) return false;"),
                "BSTT-wiring 4. AITileReader.Loaded(int2, out bare) as on 기지범위 S2 (a118f682)");
            // K5 결함 2 (live-k5/cause.md 2-5): 2A the table's chest query takes Disabled entities and counts them for the read line; 2B the
            // holds need an enable circle (PlayerGhost.cameraPosition, default query as the game's), the tile miss too; the diagnostic camera
            // list on 'loaded but no chest' / 'new'; Circles (KeepAreaLoadedCD) as it was
            string read = Between(rd, "private static void Read(World server, string why, bool force)", "\n    }\n"), hold = Between(rd, "private static void NoteHold(", "\n    }\n");
            string pts = Between(rd, "public static List<(float X, float Y)> EnablePoints(World server)", "\n    }\n"), circ = Between(rd, "public static List<LoadCircle> Circles(World server)", "\n    }\n");
            Program.Check(read.Contains("All = new[] { ComponentType.ReadOnly<InventoryAutoTransferEnabledCD>(), ComponentType.ReadOnly<LocalTransform>() },") && read.Contains("Options = EntityQueryOptions.IncludeDisabledEntities,")
                && read.Contains("using (var q = em.CreateEntityQuery(desc))") && !read.Contains("em.CreateEntityQuery(ComponentType.ReadOnly<InventoryAutoTransferEnabledCD>()")
                && read.Contains("if (em.HasComponent<Disabled>(e))") && read.Contains("tileMiss, BaseOf, now, settled, off);") && read.Contains("var cams = EnablePoints(server);") && read.Contains("NoteHold(circles, cams, now);")
                && read.Contains("res.NoneFound || res.Added.Count > 0 ? $\" cams {CameraWords(server)}\" : \"\"")
                && hold.Contains("AILoadArea.BaseIn(circles, box, b.X, b.Y, AIShareRules.BaseChestRadius, LoadRing.Immediate) && AILoadArea.EnableBaseIn(cams, box, b.X, b.Y, AIShareRules.BaseChestRadius)")   /* C8 + basestock: by the range's box */
                && hold.Contains("AILoadArea.TileIn(circles, c.X, c.Y, LoadRing.Immediate) && AILoadArea.EnableIn(cams, c.X, c.Y)")
                && rd.Contains("NoteHold(Circles(server), EnablePoints(server), now);")
                && pts.Contains("em.CreateEntityQuery(ComponentType.ReadOnly<PlayerGhost>())") && pts.Contains(".cameraPosition;") && !pts.Contains("IncludeDisabledEntities")
                && circ.Contains("em.CreateEntityQuery(ComponentType.ReadOnly<KeepAreaLoadedCD>(), ComponentType.ReadOnly<LocalTransform>())") && circ.Contains("l.Add(new LoadCircle(t.x, t.y, k.KeepLoadedRadius, k.StartLoadRadius, k.ImmediateLoadRadius));"),
                "BSTT-wiring 5 (K5 결함 2). the chest query takes Disabled entities (2A, counted for the read line); the base / tile holds and the tile miss need an enable circle round a PlayerGhost.cameraPosition (2B, enabled players as the game); the camera list on 'no chest' / 'new'; Circles unchanged");
        }
    }
}
