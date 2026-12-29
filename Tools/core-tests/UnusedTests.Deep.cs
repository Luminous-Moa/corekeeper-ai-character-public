// The deep thought's judgments of gear: the ledger's src · why · deep (Core/AIGearJudged.cs), what a report shows it and its judgments applied
// (Core/AIUnusedAsk.cs AIDeepGear), the reply's "deep" (Core/AIPlanProtocol.cs) — by value; the real AIPlanner.Unused.cs DeepGearApply with the
// chest gear's takes and puts on game stand-ins (UnusedTripScene); a plan that takes gear it keeps (DeepKeepConfirm) and the bag slots a step names
// (Core/AIPlanRules.cs AISlotPins, AIPlanner.cs PinSlots · SlotPinWhy) on the same; the rest of the wiring by its calls.
using System;
using System.Collections.Generic;
using System.Linq;
using Trip = UnusedTripScene.AIPlanner;
using Maint = UnusedTripScene.AIMaintenance;

public static partial class UnusedTests
{
    public static void RunDeep()
    {
        bool was = ChestRoleTable.UnusedOn; ChestRoleTable.UnusedOn = true;
        try { DeepFile(); DeepOverSurface(); DeepTable(); DeepLists(); DeepWords(); DeepTrip(); DeepKept(); SlotsPinned(); SlotsFollowed(); SlotsOnePiece(); SlotsOtherActs(); SlotsUseSwapped(); DeepShortAsk(); DeepShort(); DeepStock(); DeepStockDue(); DeepWiring(); }
        finally { ChestRoleTable.UnusedOn = was; }
    }

    static DeepPieceAnswer D(int n, string item, string what, string why = "") => new DeepPieceAnswer { N = n, Item = item, Do = what, Why = why };
    static DeepBatch Batch(long at, params DeepPieceAnswer[] pieces) => new DeepBatch { At = at, Pieces = pieces.ToList() };
    static GearFacts Mine(params GearPiece[] pieces) => new GearFacts { Me = "Grok", Members = { "Grok" }, Pieces = pieces.ToList() };

    // a file with no src · why · deep reads as the surface's; written and read again it is the same, with a deep judgment in it too
    static void DeepFile()
    {
        var j = GearJudged.Parse("{\"v\":1,\"next\":8,\"pieces\":{\"bag:Grok|3|CopperMiningPick|0\":{\"n\":7,\"v\":\"씀\",\"dur\":80,\"kind\":\"MiningPick\",\"best\":40,\"asks\":0,\"asked\":0,\"unix\":5,\"seen\":5,\"by\":\"Grok\"}}}");
        var e = j?.ByNumber(7, out _);
        bool old = e != null && e.Src == "" && e.Why == "" && j.DeepOf("Grok") == null && !j.TakeChanged() && GearJudged.Parse(j.Write()).Write() == j.Write();
        bool did = j.DeepPiece(7, "CopperMiningPick", Judge.Unused, "더 좋은 \"철\" 곡괭이", "Grok", 9); j.SetSeen("Grok", 1798178480, 456); j.SetApplied("Grok", 1798178400123);
        bool changed = j.TakeChanged(); j.SetSeen("Grok", 1798178480, 456); j.SetApplied("Grok", 1798178400123); bool still = !j.TakeChanged();
        var back = GearJudged.Parse(j.Write()); var b = back.ByNumber(7, out string key); var d = back.DeepOf("Grok");
        Check(old && did && changed && still && back.Write() == j.Write() && key == "bag:Grok|3|CopperMiningPick|0" && b.Src == GearJudged.Deep && b.Why == "더 좋은 \"철\" 곡괭이" && b.Value == Judge.Unused && b.Dur == 80
            && d.At == 1798178400123 && d.Seen == 1798178480 && d.Next == 456 && back.DeepOf("Claude") == null, "DEEP-1 a file of before reads as the surface's judgments; src · why · deep are written and read back the same");
    }

    // what the deep thought judged is not the surface's to change: an answer is refused, no answer changes nothing, a risen best asks nothing
    static void DeepOverSurface()
    {
        var p = Bag("CopperMiningPick", 7, 90); var j = new GearJudged(); j.Look(new[] { p }, "Grok", null, 100); int n = j.Get(p.Key).N;
        var asked = new AIUnusedAsked(); asked.Asked(41, new GearLines { Asked = new List<GearPiece> { p }, Sig = "s" }, 0f);
        j.DeepPiece(n, p.Item, Judge.Use, "곡괭이는 둘 둔다", "Grok", 110);
        var r = AIUnusedAsk.Take(asked, 41, new Dictionary<string, string> { ["u1"] = "unused" }, null, _ => p, x => j.Get(x.Key));
        Check(r.Taken.Count == 0 && r.NoAnswer.Count == 0 && r.Refused.Single().Kind == GearRefuseKind.DeepDecided && r.Event == "gear: u1 거절(심층이 이미 정함(남김 — \"곡괭이는 둘 둔다\"))",
            "DEEP-2 judged by the deep thought while it was asked: the surface's answer is refused and told: " + r.Event);
        var silent = AIUnusedAsk.Take(asked, 41, null, null, _ => p, x => j.Get(x.Key));
        foreach (var x in silent.NoAnswer) j.NoAnswer(x, 60, 200);
        var e = j.Get(p.Key);
        Check(silent.NoAnswer.Count == 1 && e.N == n && e.Value == Judge.Use && GearJudged.IsDeep(e) && e.Why == "곡괭이는 둘 둔다" && e.By == "Grok" && e.Unix == 110 && e.Asks == 0, "DEEP-2 not answered: its judgment stays as it is");
        Check(!j.Due(p, 999, 9999, true) && j.Due(p, 999, 9999) && j.Due(Bag("CopperMiningPick", 7, 95), 999, 9999, true), "DEEP-2 the kind's best rose: not asked while the deep thought is on, asked as ever when it is off; another piece in the slot is asked");
        // off: the answer it gives then is the surface's
        j.Answer(p, Judge.Unused, 999, "Grok", 300);
        Check(e.Value == Judge.Unused && e.Src == "" && e.Why == "", "DEEP-2 the surface's answer clears whose judgment it was and its words");
        // a mark of the deep thought used since is nobody's judgment
        j.DeepPiece(n, p.Item, Judge.Unused, "낡음", "Grok", 310); j.Look(new[] { Bag("CopperMiningPick", 7, 60) }, "Grok", null, 320);
        Check(e.Value == Judge.Use && e.Src == "" && e.Why == "" && e.By == "표시 뒤 씀", "DEEP-2 a piece it marked 안씀, used since: 씀, no more its judgment");
        // the same second: a later judgment is still told from the one before
        j.DeepPiece(n, p.Item, Judge.Use, "", "Grok", 400); long u1 = e.Unix; j.DeepPiece(n, p.Item, Judge.Use, "", "Grok", 400);
        Check(e.Unix == u1 + 1, "DEEP-2 judged twice in one second: Unix moves on");
    }

    // the cells of the table: where the piece is × keep / share / unused
    static void DeepTable()
    {
        GearPiece Free() => Bag("CopperMiningPick", 7, 90);
        GearPiece Held() { var p = Free(); p.Guard = true; return p; }
        GearPiece Planned() { var p = Free(); p.PlanUse = GearPlanUse.Step("give", "CopperMiningPick"); return p; }
        GearPiece Worn() { var p = Free(); p.At = GearAt.Worn; return p; }
        var chest = P("CopperMiningPick", "MiningPick", 40, GearAt.Chest, "", 2, 90, 100, Box, -5, -1);
        string Cell(GearPiece p, string item, string what)
        {
            var j = new GearJudged(); j.Answer(p, Judge.UseNoAnswer, 40, "답 없음", 5); int n = j.Get(p.Key).N;
            var taken = AIDeepGear.Apply(j, p.At == GearAt.Chest ? Mine() : Mine(p), Batch(1, D(n, item, what, "까닭")), 10, out int passed);
            var e = j.Get(p.Key);
            if (taken.Count == 0) return passed == 1 && e.Value == Judge.UseNoAnswer && e.Src == "" && e.Unix == 5 ? "-" : "?";
            return passed == 0 && GearJudged.IsDeep(e) && e.Why == "까닭" && e.By == "Grok" && e.Unix == 10 && e.N == n && e.Dur == 90 ? GearJudged.Word(e.Value) : "?";
        }
        string Row(Func<GearPiece> p, string item = "CopperMiningPick") => string.Join(" ", new[] { "keep", "share", "unused" }.Select(w => Cell(p(), item, w)));
        string free = Row(Free), held = Row(Held), planned = Row(Planned), worn = Row(Worn), box = Row(() => chest), other = Row(Free, "TinMiningPick"), mate = Row(() => Bag("CopperMiningPick", 7, 90, "Gemini"));
        Check(free == "씀 나눔 안씀" && held == "씀 - -" && planned == "씀 - -" && worn == "씀 - -" && box == "씀 씀 안씀" && other == "- - -" && mate == "- - -",
            $"DEEP-3 keep · share · unused: in my bag {free}; in hand {held}; a plan's {planned}; worn {worn}; in a chest {box}; another item {other}; another member's bag {mate}");
        // the kind's best value then goes with it: asked again by a member whose deep thought is off only when it rose
        var led = new GearJudged(); var own = Free(); led.Look(new[] { own }, "Grok", null, 5); AIDeepGear.Apply(led, Mine(own), Batch(1, D(led.Get(own.Key).N, own.Item, "keep")), 10, out _);
        Check(!led.Due(own, 40, 20) && led.Due(own, 60, 20), "DEEP-3 a piece it keeps is asked again elsewhere only when the kind's best rose");
        var none = new GearJudged(); AIDeepGear.Apply(none, Mine(), Batch(1, D(99, "CopperMiningPick", "keep")), 10, out int gone);
        Check(gone == 1 && none.Count == 0, "DEEP-3 a number no more there is passed over");
    }

    // which pieces a report shows the deep thought, and how
    static void DeepLists()
    {
        GearPiece Helm(string item, int slot, GearAt at = GearAt.Bag) { var p = P(item, "Helm", 5, at, "Grok", slot, 100, 100, eff: "최대 체력 +7"); return p; }
        var iron = Helm("IronHelm", 60, GearAt.Worn); var santa = Helm("SantaHelm", 12); var snow = Helm("SnowmanHelm", 14); var hand = Bag("CopperMiningPick", 0, 90); hand.Guard = true;
        var j = new GearJudged(); var f = Mine(santa, snow, hand, iron);
        DeepGearFacts Facts(long unix, int free = 9) { j.Look(f.LedgerPieces(), "Grok", null, unix); return AIDeepGear.Facts(j, f, unix, free, 30, (item, v, dur) => Helm(item, -1), key => key == K(5, 3)); }
        string New(DeepGearFacts x) => string.Join("|", x.New.Select(l => l.Text)); int N(GearPiece p) => j.Get(p.Key).N;
        // the first turn: the whole bag with effects and what is in use of the kind; the hand is not in it
        j.Look(f.LedgerPieces(), "Grok", null, 100); j.Answer(santa, Judge.Unused, 5, "Grok", 100);
        var a = Facts(100, 2); var line = a.New.Find(l => l.Item == "SantaHelm");
        Check(a.First && a.New.Count == 2 && a.Bag.Count == 2 && a.At == 100 && a.Next == j.Next && a.Applied == 0 && a.BagLine == "" && line.N == N(santa)
            && line.Text == $"g{N(santa)} SantaHelm 방어 +5 내구 100% {{최대 체력 +7}} · 가방 · 현장: 안 씀\n  지금 쓰는 것: IronHelm 방어 +5 내구 100% {{최대 체력 +7}}" && a.New.Any(l => l.Text.Contains("SnowmanHelm") && l.Text.Contains("· 아직 안 정함\n")),
            "DEEP-4 the first turn: said to be the whole bag (no line to look it up, though few slots are free), every bag piece with its effects, its judgment and what is in use: " + New(a));
        // seen; then a new one the surface judged at once, one seen before judged since
        j.SetSeen("Grok", a.At, a.Next); var b = Facts(110);
        var cave = Helm("CavelingHelm", 15); f.Pieces.Add(cave); j.Look(f.LedgerPieces(), "Grok", null, 120); j.Answer(cave, Judge.Unused, 5, "Grok", 121); j.Answer(snow, Judge.Use, 5, "Grok", 122);
        var c = Facts(130);
        Check(!b.First && b.New.Count == 0 && b.Bag.Count == 2 && c.New.Count == 2 && c.New.Any(l => l.Text.StartsWith($"g{N(cave)} CavelingHelm 방어 +5") && l.Text.Contains("· 현장: 안 씀\n  지금 쓰는 것: IronHelm")) && c.New.Any(l => l.Text == $"g{N(snow)} SnowmanHelm: 현장 가짐"),
            "DEEP-4 since the last list: a new piece with its effects though the surface judged it first, one shown before in short; nothing else: " + New(c));
        // the new one went into [안 씀] before the turn; one shown before went into a gear chest
        int nc = N(cave), ns = N(snow); j.Move(cave.Key, GearJudged.ChestKey(K(5, 3), 4, "CavelingHelm", 0)); j.Move(snow.Key, GearJudged.ChestKey(K(-5, -1), 2, "SnowmanHelm", 0)); f.Pieces.Remove(cave); f.Pieces.Remove(snow);
        var d = Facts(140);
        Check(d.New.Count == 2 && d.Bag.Count == 1 && d.New.Any(l => l.N == nc && l.Text.Contains("CavelingHelm 방어 +5") && l.Text.Contains("· [안 씀] 상자 · 현장: 안 씀\n")) && d.New.Any(l => l.Text == $"g{ns} SnowmanHelm: 현장 가짐"),
            "DEEP-4 already put into a chest: still shown, a new one with its effects and the chest it is in: " + New(d));
        Check(AIDeepGear.Facts(j, f, 140, 9, 30, (item, v, dur) => Helm(item, -1), null).New.Count == 0 && d.New.All(l => l.Judged > 0) && a.New.Find(l => l.Item == "SnowmanHelm").Judged == 0, "DEEP-4 the base's roles not known: no chest record is shown; when the surface judged a piece goes with it");
        // what the deep thought judged itself is not shown again; put on since, it is
        j.SetSeen("Grok", d.At, d.Next); j.DeepPiece(N(santa), "SantaHelm", Judge.Unused, "", "Grok", 150); var g = Facts(160, 3);
        santa.At = GearAt.Worn; santa.Slot = 61; var h = Facts(170);
        Check(g.New.Count == 0 && g.Bag.Single().Text.EndsWith(" · 가방 · 심층: 안 씀") && g.BagLine == "가방 30칸 중 빈칸 3 · 장비 1개. 목록은 lookup \"gear:bag\"" && h.New.Single().Text == $"g{N(santa)} SantaHelm: 현장 가짐" && h.Bag.Count == 0,
            "DEEP-4 its own judgment is not shown again; the piece it marked put on since is; the bag line at 3 free slots: " + g.BagLine + " / " + New(h));
        // in the side value only, a text's second line kept
        var gear = new ReportGearFacts { Deep = a }; string json = AIReportGear.BridgeJson(gear, s => s);
        var o = ExpJson.GetO(ExpJson.Parse(json) as Dictionary<string, object>, "deep"); var first = (o["new"] as List<object>)?[0] as Dictionary<string, object>;
        Check(ExpJson.GetL(o, "at") == 100 && ExpJson.GetL(o, "seen") == 0 && ExpJson.GetL(ExpJson.GetO(ExpJson.Parse(AIReportGear.BridgeJson(new ReportGearFacts { Deep = b }, s => s)) as Dictionary<string, object>, "deep"), "seen") == 100 && ExpJson.GetI(o, "next") == a.Next && ExpJson.GetL(o, "applied") == 0 && ExpJson.GetS(first, "id") == "g" + a.New[0].N && ExpJson.GetS(first, "item") == a.New[0].Item && ExpJson.GetS(first, "text") == a.New[0].Text
            && (ExpJson.GetO(o, "bag")["items"] as List<object>).Count == 2 && json.Contains("\"first\":true") && !json.Contains("\"stock\"") && !AIReportGear.BridgeJson(new ReportGearFacts { Deep = b }, s => s).Contains("\"first\"") && !AIReportGear.BridgeJson(new ReportGearFacts(), s => s).Contains("\"deep\""), "DEEP-4 gear_facts.deep: the lists as made; none → no key");
    }

    static void DeepWords()
    {
        var r = AIPlanProtocol.Read("{\"ok\":false,\"answer\":null,\"error\":\"parse\",\"deep\":{\"on\":true,\"seen\":{\"at\":1798178480,\"next\":456},\"gear\":[{\"at\":1798178490123,\"pieces\":["
            + "{\"id\":\"g412\",\"item\":\"SoaringPantsArmor\",\"do\":\"keep\",\"why\":\"상승 세트\"},{\"id\":\"412\",\"item\":\"A\",\"do\":\"keep\"},{\"id\":\"g5\",\"item\":\"A\",\"do\":\"melt\"},{\"id\":\"g6\",\"item\":\"A\"}]}]},\"recall_summary\":\"\"}");
        var off = AIPlanProtocol.Read("{\"ok\":true,\"error\":null,\"answer\":null,\"deep\":{\"on\":false}}");
        var one = r.Deep.Gear.Single().Pieces.Single();
        Check(r.ErrorRaw == "parse" && r.Deep.On && r.Deep.SeenAt == 1798178480 && r.Deep.SeenNext == 456 && r.Deep.Gear[0].At == 1798178490123 && one.N == 412 && one.Item == "SoaringPantsArmor" && one.Do == "keep" && one.Why == "상승 세트"
            && !off.Deep.On && off.Deep.SeenAt == 0 && off.Deep.Gear.Count == 0 && AIPlanProtocol.Read("{\"ok\":true}").Deep == null, "DEEP the reply's deep: read beside an error; a bad id or value left out; no key → null");
        string told = AIReportEvents.RenderEvent(EventRecord.StorageDeepGearDecided(new[] { new DeepGearTaken("SoaringPantsArmor", Judge.Use, false, "상승 세트를 모으는 중"), new DeepGearTaken("SnowmanHelm", Judge.Unused, false, "낡음"),
            new DeepGearTaken("IronHelm", Judge.Share, false, ""), new DeepGearTaken("SantaHelm", Judge.Unused, true, ""), new DeepGearTaken("TinHelm", Judge.Use, true, "") }), 0, 0);
        Check((int)StorageEventKind.DeepGearDecided == 37 && new[] { "SoaringPantsArmor 남김", "SnowmanHelm 안 씀", "IronHelm 나눔", "SantaHelm 안 씀", "TinHelm 남김" }.All(told.Contains), "DEEP the event names each piece and its judgment: " + told);
    }

    static List<string> Lines(UnusedGearDraft d) => AIReportGear.UnusedGearLines(new ReportGearFacts { UnusedGear = new UnusedGearSnapshot { Facts = d.Facts, KindOrder = d.KindOrder, KeptByKind = d.KeptByKind, CutByKind = d.CutByKind, AskedKeys = d.AskedKeys, Short = d.Short } });

    // the surface's gear question while the deep thought is on: its own new bag pieces, a line each, nothing compared
    static void DeepShortAsk()
    {
        var bag = UnusedTripScene.AIInventory.Bag; var j = TripBase(out _); var w = new UnusedTripScene.World();
        bag[3] = Sword(90); bag[4] = Tin(80); bag[5] = Sword(70); bag[6] = Sword(60); UnusedTripScene.AIUnusedGearFacts.Guarded.Add(6);
        UnusedTripScene.AIInventory.Boxes[K(-5, -1)] = new SortedDictionary<int, UnusedTripScene.ContainedObjectsBuffer> { [2] = Sword(40), [7] = Tin(50) };
        var off = Trip.Ask(asker: true);
        var f = UnusedTripScene.AIUnusedGearFacts.Read(w, default, true, out _);
        var plain = RenderUnusedLines(f, p => !p.Guard && j.Due(p, AIUnusedGear.KindBest(f.Pieces, p.Kind), 0));
        Check(!off.Short && off.Asked.Count == 4 && Lines(off).SequenceEqual(plain.Lines) && off.Sig == plain.Sig && plain.Lines.Single().Contains("[상자 "), "DEEP-8 the deep thought off: the question of ever, chest pieces and the comparison in it");
        j.DeepPiece(j.Get(GearJudged.BagKey("Grok", 5, "CopperSword", 0)).N, "CopperSword", Judge.Use, "", "Grok", 5); Trip.S.DeepOn = true;
        var on = Trip.Ask(); var l = Lines(on);
        Check(on.Short && on.KindOrder.Count == 1 && on.Asked.Count == 2 && l.SequenceEqual(new[] { "u1 CopperSword 내구 90% [내 가방 칸 3] (용도 정보 없음)", "u2 TinSword 내구 80% [내 가방 칸 4] (용도 정보 없음)" }) && Trip.S.UnusedAsked.Shown["u2"].Slot == 4,
            "DEEP-8 on: a line for each bag piece nobody judged, no chest piece, no comparison: " + string.Join(" | ", l));
        j.Answer(Bag("CopperSword", 3, 90), Judge.Use, 0, "Grok", 5); bool judged = Trip.Ask().Asked.Single().Slot == 4;
        // two alike, the older one judged before the kind's best rose: the answer is for the one asked about, though the deep thought judged that meanwhile
        var led = new GearJudged(); var old = Bag("CopperMiningPick", 3, 90); var asked8 = Bag("CopperMiningPick", 8, 90); var better = P("TinMiningPick", "MiningPick", 60, GearAt.Bag, "Grok", 9);
        led.Answer(old, Judge.Use, 40, "Grok", 5); led.Look(new[] { old, asked8, better }, "Grok", null, 6); var now = new List<GearPiece> { old, asked8, better };
        var q = new AIUnusedAsked(); q.Asked(7, new GearLines { Asked = new List<GearPiece> { asked8 }, Sig = "s", Short = true }, 0f); led.DeepPiece(led.Get(asked8.Key).N, asked8.Item, Judge.Use, "", "Grok", 8);
        var at = AIUnusedAsk.Locate(q.Shown.Values, now, led, 9, q.Short); var res = AIUnusedAsk.Take(q, 7, new Dictionary<string, string> { ["u1"] = "unused" }, null, x => at.TryGetValue(x, out var y) ? y : null, x => led.Get(x.Key));
        Check(led.Due(old, 60, 9) && at.Single().Value == asked8 && res.Taken.Count == 0 && res.Refused.Single().Kind == GearRefuseKind.DeepDecided, "DEEP-8 the answer to a short question goes to the piece it asked about, not to one alike the long question would ask");
        for (int i = 10; i < 35; i++) bag[i] = Sword(i);
        Check(judged && Trip.Ask().Asked.Count == AIUnusedAsk.GearMax && Lines(Trip.Ask()).Count == 20, "DEEP-8 one the surface judged is not asked again; 20 at most in a report");
        var two = Lines(AIReportGear.SelectShortGear(Mine(P("GoldRing", "Ring", -1, GearAt.Bag, "Grok", 1, 0, 0, eff: "최대 체력 +7"), P("IronHelm", "Helm", 5, GearAt.Bag, "Grok", 2)), _ => true));
        Check(two.SequenceEqual(new[] { "u1 IronHelm 방어 +5 내구 100% [내 가방 칸 2]", "u2 GoldRing {최대 체력 +7} [내 가방 칸 1]" }), "DEEP-8 by kind, with its value or effects: " + string.Join(" | ", two));
    }

    // when the base's chests are nearly full
    static void DeepShort()
    {
        var rows = new List<SortChest>(); for (int i = 0; i < 10; i++) rows.Add(new SortChest { Key = K(i, 0), X = i, Slots = 18, Free = 0 });
        var roles = new ChestRoleTable(); var un = roles.Of(K(9, 0)); un.Keep = true; un.Unused = true; var j = new GearJudged();
        bool Is(int free0, int free9, out string at) { rows[0].Free = free0; rows[9].Free = free9; bool s = AIDeepGear.ChestsShort(rows, roles, j, out int slots, out int free); at = $"{free}/{slots}"; return s; }
        // 180 slots: 162 used without what [안 씀] holds
        bool full = Is(0, 18, out string a), under = Is(1, 18, out _), boxed = Is(0, 10, out string b), none = AIDeepGear.ChestsShort(new List<SortChest>(), roles, j, out _, out _);
        rows.Add(new SortChest { Key = K(50, 0), Opened = false, Slots = 18, Free = 18 }); bool unopened = Is(0, 18, out string c); rows.RemoveAt(10);
        Check(full && a == "18/180" && !under && boxed && b == "10/180" && unopened && c == a && !none, "DEEP-9 90 % of the opened chests' slots used, [안 씀]'s own left out; a chest never opened is not counted");
        // a piece judged 안씀 still in a general chest is a slot to come; one in [안 씀] or in a chest no more there is not another
        GearPiece In(string chest, int slot) => P("SnowmanHelm", "Helm", 12, GearAt.Chest, "", slot, 100, 100, chest);
        j.Answer(In(K(9, 0), 1), Judge.Unused, 0, "Grok", 5); j.Answer(In(K(99, 0), 1), Judge.Unused, 0, "Grok", 5); bool still = Is(0, 18, out _);
        j.Answer(In(K(3, 0), 1), Judge.Unused, 0, "Grok", 5);
        Check(still && !Is(0, 18, out _), "DEEP-9 judged 안씀: no more short before it is moved");
        roles.Of(K(4, 0)).Keep = true; rows[4].Free = 18; Is(1, 18, out string d); Check(d == "19/162", "DEEP-9 a chest the host left out of the sorting is not counted: " + d);
    }

    static DeepBatch StockBatch(long at, long list, params (int n, string item, int keep)[] keeps) => new DeepBatch { At = at, StockAt = list, Stock = keeps.Select(k => new DeepStockAnswer { N = k.n, Item = k.item, Keep = k.keep }).ToList() };
    // the base's chest gear shown by item, and how many of an item stay
    static void DeepStock()
    {
        const long was = 1_000_000; long ms = Trip.Ms; Trip.Ms = was;   // 1,000 s
        try
        {
            var w = new UnusedTripScene.World(); var j = TripBase(out string marked); Trip.S.DeepOn = true;
            var box = UnusedTripScene.AIInventory.Boxes[K(-5, -1)] = new SortedDictionary<int, UnusedTripScene.ContainedObjectsBuffer> { [2] = Sword(40), [3] = Sword(90), [4] = Sword(70), [5] = Sword(20), [6] = Tin(50), [7] = Tin(60) };
            UnusedTripScene.AIInventory.Boxes[K(5, 3)] = new SortedDictionary<int, UnusedTripScene.ContainedObjectsBuffer> { [1] = Sword(10) };
            JudgedEntry At(int slot, string item = "CopperSword") => j.Get(GearJudged.ChestKey(K(-5, -1), slot, item, 0));
            GearFacts Read() { var x = UnusedTripScene.AIUnusedGearFacts.Read(w, default, true, out var unused); j.Look(x.LedgerPieces(), "Grok", x.ChestsRead, 10, null, unused); return x; }
            var f = Read(); int n = At(2).N, m = Math.Min(At(6, "TinSword").N, At(7, "TinSword").N); j.DeepPiece(At(5).N, "CopperSword", Judge.Use, "특별한 검", "Claude", 20);
            var s = AIDeepGear.Stock(j, f, 378, 27);
            Check(s.Pieces == 6 && s.Items.Count == 2 && s.Items[0].N == n && new[] { "×4", "내구 90%", "남김 1(Claude", "정함 1" }.All(s.Items[0].Text.Contains) && s.Items[1].N == m && s.Items[1].Text.Contains("×2") && s.Line.Contains("2가지(장비 6개)") && s.Line.Contains("27/378"),
                "DEEP-10 the chests by item: how many, the best one, what is judged already; [안 씀]'s own not in it: " + s.Line + " | " + string.Join(" | ", s.Items.Select(x => x.Text)));
            string json = AIReportGear.BridgeJson(new ReportGearFacts { Deep = new DeepGearFacts { Stock = s } }, x => x); var o = ExpJson.GetO(ExpJson.GetO(ExpJson.Parse(json) as Dictionary<string, object>, "deep"), "stock");
            Check(ExpJson.GetS(o, "line") == s.Line && ExpJson.GetI(o, "pieces") == 6 && ExpJson.GetS((o["items"] as List<object>)[1] as Dictionary<string, object>, "id") == "g" + m, "DEEP-10 gear_facts.deep.stock as made");
            // the answer: two of the swords stay, one came after the list
            box[8] = Sword(95); Trip.DeepGearApply(w, default, Reply(StockBatch(100, 30, (n, "CopperSword", 2), (m, "CopperSword", 0), (9999, "TinSword", 0))));
            string Now() => string.Join(" ", new[] { 2, 3, 4, 5, 8 }.Select(x => GearJudged.Word(At(x).Value) + (GearJudged.IsDeep(At(x)) ? "!" : "")));
            Check(Now() == "안씀! 안씀! 안씀! 씀! 씀!" && At(5).Why == "특별한 검" && At(5).By == "Claude" && At(8).By == "Grok" && At(8).Unix >= 1000 && At(6, "TinSword").Value == Judge.Asked && At(7, "TinSword").Value == Judge.Asked
                && j.Get(GearJudged.ChestKey(K(5, 3), 1, "CopperSword", 0)).Src == "" && j.StockBy == "Grok" && j.StockUnix == 1000 && Trip.Events.Single().Contains("CopperSword 5개 중 2개"),
                "DEEP-11 two stay: the one a deep thought keeps, then the most durable, one put in after the list too; the rest 안씀; an item not named, a number of another item or of none: not touched: " + Now() + " / " + string.Join(" | ", Trip.Events));
            var back = GearJudged.Parse(j.Write()); Check(back.StockBy == "Grok" && back.StockUnix == 1000 && back.Write() == j.Write() && GearJudged.Parse(new GearJudged().Write()).StockBy == "", "DEEP-11 when and by whom is kept in the file");
            // my own older batch does not hold the next; another member's newer judgment does
            Trip.DeepGearApply(w, default, Reply(StockBatch(200, 30, (n, "CopperSword", 1)))); bool mine = Now() == "안씀! 안씀! 안씀! 안씀! 씀!";
            UnusedTripScene.AIAgent.Cur = new UnusedTripScene.AIAgent.Member { Name = "Claude" }; UnusedTripScene.AIInventory.Bag.Clear();
            Trip.DeepGearApply(w, default, Reply(StockBatch(100, 999, (m, "TinSword", 0)))); bool late = At(6, "TinSword").Value == Judge.Asked && j.DeepOf("Claude").At == 100 && j.StockBy == "Grok";
            Trip.DeepGearApply(w, default, Reply(StockBatch(200, 1000, (m, "TinSword", 0)))); bool all = At(6, "TinSword").Value == Judge.Unused && At(7, "TinSword").Value == Judge.Unused && j.StockBy == "Claude";
            Check(mine && late && all && Trip.Events.Count == 3, "DEEP-12 my batches go one after the other; another member's list from before my judgment is not taken, one from after it is; 0: every one 안씀");
            // every item judged: the whole list from then on, the ones all 안씀 at its end; a number for one of them takes it back
            bool left = AIDeepGear.StockLeft(j, Read()), nothing = AIDeepGear.Stock(j, Read(), 378, 27) == null; j.SetStockDone(); var whole = AIDeepGear.Stock(j, Read(), 378, 27);
            Trip.DeepGearApply(w, default, Reply(StockBatch(250, 1000, (m, "TinSword", 1))));
            Check(!left && nothing && whole.Items.Count == 2 && whole.Items[0].N == n && whole.Items[1].N == m && whole.Line.Contains("(품목 1가지)") && At(7, "TinSword").Value == Judge.Use && At(6, "TinSword").Value == Judge.Unused && GearJudged.Parse(j.Write()).StockDone,
                "DEEP-10 an item whose every piece is 안씀 is shown last, not counted, and a number takes it back: " + string.Join(" | ", whole.Items.Select(x => x.Text)));
            // no chest read: the batch waits
            UnusedTripScene.AIInventory.Boxes.Clear(); Trip.DeepGearApply(w, default, Reply(StockBatch(300, 1000, (n, "CopperSword", 0))));
            Check(j.DeepOf("Claude").At == 250 && Trip.Events.Count == 4 && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0, "DEEP-11 no chest of the base read: the batch waits for the next reply");
            var r = AIPlanProtocol.Read("{\"ok\":true,\"deep\":{\"on\":true,\"gear\":[{\"at\":5,\"pieces\":[],\"stock\":{\"at\":3,\"keep\":[{\"id\":\"g88\",\"item\":\"SnowmanHelm\",\"n\":2},{\"id\":\"g93\",\"item\":\"A\",\"n\":0},{\"id\":\"g94\",\"item\":\"A\"},{\"id\":\"g95\",\"item\":\"A\",\"n\":-1},{\"id\":\"g96\",\"item\":\"A\",\"n\":1.5},{\"id\":\"97\",\"item\":\"A\",\"n\":1}]}}]}}").Deep.Gear.Single();
            Check(r.StockAt == 3 && r.Stock.Count == 2 && r.Stock[0].N == 88 && r.Stock[0].Item == "SnowmanHelm" && r.Stock[0].Keep == 2 && r.Stock[1].Keep == 0 && r.Pieces.Count == 0, "DEEP the reply's chest numbers: a bad id or count, or none, left out");
        }
        finally { Trip.Ms = ms; Trip.UnusedTripClear(); }
    }

    // when the base's chest gear is shown: item by item until every one was judged, with room left too; from then on only when the chests are nearly full
    static void DeepStockDue()
    {
        var w = new UnusedTripScene.World(); var j = TripBase(out string marked); j.Forget(marked); Trip.S.DeepOn = true;
        var roles = UnusedTripScene.AIShare.Roles; roles.Of(K(4, 1)).Keep = true;   // left out by the host
        foreach (var c in UnusedTripScene.AIShare.Rows) c.Free = 9;   // half full
        SortedDictionary<int, UnusedTripScene.ContainedObjectsBuffer> Box(params (int slot, UnusedTripScene.ContainedObjectsBuffer x)[] at) { var b = new SortedDictionary<int, UnusedTripScene.ContainedObjectsBuffer>(); foreach (var (slot, x) in at) b[slot] = x; return b; }
        var none = Trip.Stock();   // no gear in the chests
        UnusedTripScene.AIInventory.Boxes[K(4, 1)] = Box((1, Sword(99))); var outOnly = Trip.Stock();
        var box = UnusedTripScene.AIInventory.Boxes[K(-5, -1)] = Box((3, Sword(90)), (4, Sword(70)), (6, Tin(50)));
        var first = Trip.Stock(); int n = first?.Items.Find(x => x.Item == "CopperSword")?.N ?? 0, m = first?.Items.Find(x => x.Item == "TinSword")?.N ?? 0;
        bool Hidden(Action<bool> set) { set(true); bool no = Trip.Stock() == null; set(false); return no; }
        bool held = Hidden(x => Trip.HostHoldOpen = x), other = Hidden(x => Trip.OtherAsks = x), away = Hidden(x => UnusedTripScene.AIShare.Away = x), off = Hidden(x => Trip.S.DeepOn = !x);
        Check(none == null && outOnly == null && first != null && first.Items.Count == 2 && first.Pieces == 3 && Trip.Stock() != null && held && other && away && off,
            "DEEP-13 never judged: shown though there is room, again until it is judged, a chest the host left out not in it; not with no gear to judge, the host's stop open, another member's, away from the base, or the deep thought off: " + first?.Line);
        Trip.DeepGearApply(w, default, Reply(StockBatch(100, 30, (n, "CopperSword", 1)))); var rest = Trip.Stock();
        string outKey = GearJudged.ChestKey(K(4, 1), 1, "CopperSword", 0); bool untouched = j.Get(outKey).Value == Judge.Asked && j.Get(GearJudged.ChestKey(K(-5, -1), 4, "CopperSword", 0)).Value == Judge.Unused;
        Check(rest != null && rest.Items.Single().N == m && !j.StockDone && untouched, "DEEP-13 one item judged: the others are shown again, that one is not; the piece in the left out chest is not judged with it");
        Trip.DeepGearApply(w, default, Reply(StockBatch(200, 30, (m, "TinSword", 1)))); bool roomy = Trip.Stock() == null && j.StockDone;
        box[8] = Sword(95); roomy &= Trip.Stock() == null;
        UnusedTripScene.AIShare.Rows.RemoveAll(c => roles.IsUnused(c.Key)); foreach (var c in UnusedTripScene.AIShare.Rows) c.Free = 0;
        var full = Trip.Stock();
        Check(roomy && full != null && full.Items.Count == 2 && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0, "DEEP-13 every item judged: not shown while there is room, a new piece there too; the whole list when the chests are nearly full: " + full?.Line);
        // the idle work takes no marked piece out of a left out chest
        j = TripBase(out marked); bool taken = Trip.Look().Action == "unused"; UnusedTripScene.AIShare.Roles.Of(K(-5, -1)).Keep = true;
        Check(taken && Trip.Look().Action == "wait", "DEEP-13 a piece marked 안씀 in a chest the host left out stays there");
        Trip.UnusedTripClear();
    }

    static DeepReply Reply(params DeepBatch[] batches) => new DeepReply { On = true, SeenAt = 50, SeenNext = 9, Gear = batches.ToList() };
    static void DeepTrip()
    {
        var w = new UnusedTripScene.World(); const UnusedTripScene.ObjectID cs = UnusedTripScene.ObjectID.CopperSword;
        // batches in the order of their times, each once; the bag not read → that one waits
        var j = TripBase(out string marked); int nm = j.Get(marked).N; UnusedTripScene.AIInventory.Bag[3] = Sword(90); Trip.UnusedMatch(w, default);
        string k3 = GearJudged.BagKey("Grok", 3, "CopperSword", 0); int n3 = j.Get(k3).N;
        UnusedTripScene.AIUnusedGearFacts.NoBag = true; Trip.DeepGearApply(w, default, Reply(Batch(100, D(n3, "CopperSword", "unused"))));
        bool waits = j.Get(k3).Value == Judge.Asked && j.DeepOf("Grok").At == 0 && j.DeepOf("Grok").Seen == 50 && j.DeepOf("Grok").Next == 9 && Trip.S.DeepOn;
        UnusedTripScene.AIUnusedGearFacts.NoBag = false;
        var both = Reply(Batch(200, D(n3, "CopperSword", "keep", "좋은 검")), Batch(100, D(n3, "CopperSword", "unused"), D(nm, "TinSword", "keep")));
        Trip.DeepGearApply(w, default, both);
        bool order = j.Get(k3).Value == Judge.Use && j.Get(k3).Why == "좋은 검" && j.DeepOf("Grok").At == 200 && Trip.Events.Count == 2 && j.Get(marked).Src == "";
        j.Answer(Bag("CopperSword", 3, 90), Judge.Unused, 60, "Grok", 0); Trip.DeepGearApply(w, default, both);
        bool once = j.Get(k3).Value == Judge.Unused && Trip.Events.Count == 2;
        Trip.DeepGearApply(w, default, null);
        Check(waits && order && once && !Trip.S.DeepOn && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0,
            "DEEP-3 the batches: by time, each once; my bag not read → it waits and the list seen is kept; another item is passed over; no deep in the reply → off: " + string.Join(" | ", Trip.Events));
        // a step made for a 안씀 bag piece, then kept: the ledger no more says what the step says, and no new step is made
        j = TripBase(out _); var mine = Bag("CopperSword", 3, 90); UnusedTripScene.AIInventory.Bag[3] = Sword(90); j.Answer(mine, Judge.Unused, 60, "Grok", 0); n3 = j.Get(k3).N;
        var mv = AIUnusedMove.BagMoves(j, new[] { mine }, "Grok", () => C(5, 3), p => null, null, null, out _).Single();
        Trip.DeepGearApply(w, default, Reply(Batch(100, D(n3, "CopperSword", "keep"))));
        Check(AIUnusedMove.StepCheck(mv, mine, true) == AIUnusedMove.StepWhy.Go && j.Get(mv.Key).Value != mv.Value && AIUnusedMove.BagMoves(j, new[] { mine }, "Grok", () => C(5, 3), p => null, null, null, out _).Count == 0, "DEEP-5 kept after its step was made: the step's judgment is no more the ledger's");
        // … while the idle work takes it out of its chest, and while it is on its way in the bag: it goes no further
        j = TripBase(out marked); nm = j.Get(marked).N; Trip.StartTake(Trip.Look().Unused);
        Trip.DeepGearApply(w, default, Reply(Batch(100, D(nm, "CopperSword", "keep", "모아 둔다"))));
        UnusedTripScene.AIInventory.Bag[15] = Sword(40); Trip.UnusedTakeConfirmed(w, default, K(-5, -1), cs, 2, 15, 0, false); Trip.UnusedTakeEnded(true, ""); UnusedTripScene.AIBody.Current = null;
        string k15 = GearJudged.BagKey("Grok", 15, "CopperSword", 0); var e = j.Get(k15);
        bool taking = e?.N == nm && e.Value == Judge.Use && e.Why == "모아 둔다" && AIUnusedMove.Moving(j, "Grok") == null && Trip.Look().Action == "wait";
        j = TripTaken(15); nm = j.Get(k15).N; bool way = Trip.Look().Action == "deposit";
        Trip.DeepGearApply(w, default, Reply(Batch(100, D(nm, "CopperSword", "keep"))));
        Check(taking && way && AIUnusedMove.Moving(j, "Grok") == null && Trip.Look().Action == "wait", "DEEP-5 kept while the idle work carries it: not put into [안 씀]");
        // one it keeps in [안 씀], taken out on purpose: its judgment and words stay; it is left out of the batch salvage
        j = TripBase(out marked); string boxed = GearJudged.ChestKey(K(5, 3), 3, "CopperSword", 0); j.Move(marked, boxed); nm = j.Get(boxed).N; bool before = Trip.SalvageOk(boxed, true);
        Trip.DeepGearApply(w, default, Reply(Batch(100, D(nm, "CopperSword", "keep", "특별한 검")))); bool keeps = !Trip.SalvageOk(boxed, true);
        UnusedTripScene.AIInventory.Bag[20] = Sword(40); Trip.UnusedTakeConfirmed(w, default, K(5, 3), cs, 3, 20, 0, false);
        e = j.Get(GearJudged.BagKey("Grok", 20, "CopperSword", 0));
        Check(before && keeps && e?.N == nm && GearJudged.IsDeep(e) && e.Why == "특별한 검" && e.Value == Judge.Use && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0, "DEEP-6 a [안 씀] piece it keeps, taken out: its src · why stay");
        Trip.UnusedTripClear();
    }

    static PlanStep Salvage(params int[] slots) => new PlanStep("maintain", null, -1, mode: "salvage") { Slots = slots };
    static PlanStep SalvageOne(string item, int slot) => new PlanStep("maintain", item, -1, slot: slot, mode: "salvage");
    static PlanStep DropOf(string item, int count, int slot = -1) => new PlanStep("drop", item, count, slot: slot);
    static UnusedTripScene.ContainedObjectsBuffer Tin(int amount, int variation = 0) => new UnusedTripScene.ContainedObjectsBuffer { objectID = UnusedTripScene.ObjectID.TinSword, amount = amount, variation = variation };

    // a plan that salvages or drops gear the deep thought keeps is asked about once
    static void DeepKept()
    {
        var bag = UnusedTripScene.AIInventory.Bag; var j = TripBase(out _);
        bag[12] = Sword(90); bag[16] = Tin(80); bag[20] = Tin(70); Trip.UnusedMatch(new UnusedTripScene.World(), default);
        int n12 = j.Get(GearJudged.BagKey("Grok", 12, "CopperSword", 0)).N, n16 = j.Get(GearJudged.BagKey("Grok", 16, "TinSword", 0)).N, n20 = j.Get(GearJudged.BagKey("Grok", 20, "TinSword", 0)).N;
        j.DeepPiece(n12, "CopperSword", Judge.Use, "특별한 검은 모아 둔다", "Grok", 100); j.DeepPiece(n16, "TinSword", Judge.Use, "", "Grok", 100); j.DeepPiece(n20, "TinSword", Judge.Unused, "", "Grok", 100);
        var plan = new[] { new PlanStep("hold", "CopperSword", -1), Salvage(12, 16, 20), new PlanStep("store", null, -1) };
        string off = Trip.KeepAsk(3, plan); Trip.S.DeepOn = true;
        string cut = Trip.KeepAsk(1, plan), other = Trip.KeepAsk(4, new PlanStep("give", "CopperSword", 1, "Claude"), new PlanStep("store", "CopperSword", 1), Salvage(20), new PlanStep("maintain", null, -1, mode: "salvage") { From = "unused" });
        string first = Trip.KeepAsk(3, plan), again = Trip.KeepAsk(3, plan);
        Check(off == null && cut == null && other == null && first.Contains($"칸 12 CopperSword(g{n12})") && first.Contains("특별한 검은 모아 둔다") && first.Contains($"칸 16 TinSword(g{n16})") && !first.Contains($"(g{n20})") && again == null,
            "DEEP-7 two kept pieces in one plan: both asked about at once, the same plan again goes; not while the deep thought is off, past the cut, for a give · a store · its own 안씀 · from:unused: " + first);
        j.DeepPiece(n16, "TinSword", Judge.Use, "", "Grok", 100); string anew = Trip.KeepAsk(1, SalvageOne("TinSword", 16)), once = Trip.KeepAsk(1, DropOf("TinSword", 1, 16));
        Check(anew?.Contains($"칸 16 TinSword(g{n16})") == true && once == null, "DEEP-7 judged again: asked once more, by an item and its slot too");
        // sorted since: the piece is known where it is now
        bag.Remove(12); bag[30] = Sword(90); j.DeepPiece(n12, "CopperSword", Judge.Use, "", "Grok", 100); string moved = Trip.KeepAsk(1, Salvage(30));
        // a drop with no slot: the pieces it would put down, the most worn first
        j = TripBase(out _); bag[3] = Sword(30); bag[8] = Sword(90); Trip.UnusedMatch(new UnusedTripScene.World(), default); Trip.S.DeepOn = true;
        int n8 = j.Get(GearJudged.BagKey("Grok", 8, "CopperSword", 0)).N; j.DeepPiece(n8, "CopperSword", Judge.Use, "", "Grok", 100);
        string worn = Trip.KeepAsk(1, DropOf("CopperSword", -1)), both = Trip.KeepAsk(1, DropOf("CopperSword", 2));
        Check(moved?.Contains($"칸 30 CopperSword(g{n12})") == true && worn == null && both?.Contains($"칸 8 CopperSword(g{n8})") == true && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0,
            "DEEP-7 a piece moved by a sort is asked about at its slot now; a drop of one puts down the worn one: not asked, of two: asked");
        // more than the bag holds comes out of a chest: the ones kept there are asked about, once
        j = TripBase(out _); Trip.S.DeepOn = true; UnusedTripScene.AIInventory.Boxes[K(-5, -1)] = new SortedDictionary<int, UnusedTripScene.ContainedObjectsBuffer> { [2] = Sword(40), [5] = Sword(95) };
        Trip.UnusedMatch(new UnusedTripScene.World(), default, chests: true); int n5 = j.Get(GearJudged.ChestKey(K(-5, -1), 5, "CopperSword", 0)).N; string mark = $"상자 -5,-1 CopperSword(g{n5})";
        void Anew() => j.DeepPiece(n5, "CopperSword", Judge.Use, "", "Grok", 100);
        var take = new PlanStep("take", "CopperSword", 1, "chest:-5,-1");
        Anew(); string fill = Trip.KeepAsk(1, DropOf("CopperSword", 1)), fillAgain = Trip.KeepAsk(1, DropOf("CopperSword", 1));
        Anew(); string alone = Trip.KeepAsk(1, SalvageOne("CopperSword", 9)), tin = Trip.KeepAsk(1, DropOf("TinSword", 1)), planned = Trip.KeepAsk(2, take, SalvageOne("CopperSword", 9)), plannedAgain = Trip.KeepAsk(2, take, SalvageOne("CopperSword", 9));
        Anew(); bag[9] = Sword(30); string enough = Trip.KeepAsk(1, DropOf("CopperSword", 1)), twice = Trip.KeepAsk(2, DropOf("CopperSword", 1), DropOf("CopperSword", 1));
        Check(fill?.Contains(mark) == true && fillAgain == null && alone == null && tin == null && planned?.Contains(mark) == true && plannedAgain == null && enough == null && twice?.Contains(mark) == true && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0,
            "DEEP-7 a drop of more than the bag holds, or a salvage after a take of it: the kept piece in the chest is asked about once; not when the bag has enough: " + fill);
        // a stack counts as what it holds (12-27 play, B18: 89 snowballs in one slot, a mate's 2 kept in a chest)
        UnusedTripScene.ContainedObjectsBuffer Snow(int n) => new UnusedTripScene.ContainedObjectsBuffer { objectID = UnusedTripScene.ObjectID.Snowball, amount = n };
        j = TripBase(out _); Trip.S.DeepOn = true; bag[4] = Snow(89); UnusedTripScene.AIInventory.Boxes[K(-5, -1)] = new SortedDictionary<int, UnusedTripScene.ContainedObjectsBuffer> { [2] = Snow(2) };
        Trip.UnusedMatch(new UnusedTripScene.World(), default, chests: true); int s2 = j.Get(GearJudged.ChestKey(K(-5, -1), 2, "Snowball", 0)).N; string snowMark = $"상자 -5,-1 Snowball(g{s2})";
        void SnowAnew() => j.DeepPiece(s2, "Snowball", Judge.Use, "", "ChatGPT", 100);
        SnowAnew(); string whole = Trip.KeepAsk(1, DropOf("Snowball", 89)), parts = Trip.KeepAsk(2, DropOf("Snowball", 50), DropOf("Snowball", 39)), over = Trip.KeepAsk(1, DropOf("Snowball", 90));
        SnowAnew(); string partsOver = Trip.KeepAsk(2, DropOf("Snowball", 50), DropOf("Snowball", 40));
        bag[7] = Snow(11); SnowAnew(); string twoStacks = Trip.KeepAsk(1, DropOf("Snowball", 100)), twoOver = Trip.KeepAsk(1, DropOf("Snowball", 101));
        Check(whole == null && parts == null && over?.Contains(snowMark) == true && partsOver?.Contains(snowMark) == true && twoStacks == null && twoOver?.Contains(snowMark) == true && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0,
            "DEEP-7 a drop of a stack in the bag, whole or in two steps or over two stacks: the ones kept in a chest are not asked about; of one more than the bag holds: asked: " + whole + " / " + parts + " / " + over);
        // a drop that names its slot takes from the same stack
        bag.Remove(7); SnowAnew(); string named = Trip.KeepAsk(2, DropOf("Snowball", 50, 4), DropOf("Snowball", 39)), last = Trip.KeepAsk(3, DropOf("Snowball", 50), DropOf("Snowball", 39, 4), DropOf("Snowball", 1));
        SnowAnew(); string namedOver = Trip.KeepAsk(1, DropOf("Snowball", 90, 4)); bag[7] = Snow(11); SnowAnew(); string beside = Trip.KeepAsk(1, DropOf("Snowball", 90, 4)), besideOver = Trip.KeepAsk(2, DropOf("Snowball", 89, 4), DropOf("Snowball", 12));
        Check(named == null && last?.Contains(snowMark) == true && namedOver?.Contains(snowMark) == true && beside == null && besideOver?.Contains(snowMark) == true && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0,
            "DEEP-7 a drop that names a slot leaves less of that stack to the next, one that names none leaves less to it: asked only when the steps together are more than the bag holds: " + named + " / " + last);
    }

    // the bag slots a salvage or drop step names hold what the report showed, or the step does not start
    static void SlotsPinned()
    {
        var bag = UnusedTripScene.AIInventory.Bag; TripBase(out _); bag[12] = Sword(90); bag[16] = Tin(80); Trip.Report();
        // hold → salvage slots → store: the hold's swap changes a slot
        var st = Trip.Answered(new PlanStep("hold", "CopperSword", -1), Salvage(12, 16, 20), new PlanStep("store", null, -1))[1];
        string same = Trip.WhyNot(st); (bag[12], bag[16]) = (bag[16], bag[12]); bag[20] = Tin(5); string swapped = Trip.WhyNot(st), copied = Trip.WhyNot(st.Copy());
        Check(same == null && swapped != null && new[] { "칸 12: 보고 때 CopperSword, 지금 TinSword", "칸 16: ", "칸 20: " }.All(swapped.Contains) && copied == swapped
            && !st.Text.Contains("CopperSword"), "SLOTS-1 slots changed since the report: the salvage does not start and every changed slot is told; unchanged: it starts: " + swapped);
        // the bag changed while the answer was made: the report's bag counts, not the one the answer came to
        TripBase(out _); bag[12] = Sword(90); Trip.Report(); bag[12] = Tin(80); st = Trip.Answered(Salvage(12))[0];
        Check(Trip.WhyNot(st)?.StartsWith("칸 12: 보고 때 CopperSword, 지금 TinSword — ") == true, "SLOTS-1 a slot changed before the answer came: told too");
        // take X → salvage X at the slot it fills; a piece already put into the station leaves its slot empty
        TripBase(out _); bag[16] = Tin(80); Trip.Report(); var l = Trip.Answered(new PlanStep("take", "CopperSword", 1, "chest:-5,-1"), SalvageOne("CopperSword", 5), SalvageOne("TinSword", 16));
        bag[5] = Sword(40); bag.Remove(16);
        Check(l[1].SlotPins == null && Trip.WhyNot(l[1]) == null && l[2].SlotPins?.Count == 1 && Trip.WhyNot(l[2]) == null, "SLOTS-2 a slot an earlier step fills, and one emptied into the station, are left to the start check");
        // the same item of another variation
        TripBase(out _); bag[12] = Tin(80); bag[14] = Tin(80); bag[16] = Tin(80); Trip.Report(); l = Trip.Answered(Salvage(12), SalvageOne("TinSword", 14), DropOf("TinSword", 1, 16), DropOf("TinSword", 1));
        foreach (int slot in new[] { 12, 14, 16 }) bag[slot] = Tin(80, 1);
        Check(Trip.WhyNot(l[0])?.StartsWith("칸 12: ") == true && Trip.WhyNot(l[1])?.StartsWith("칸 14: ") == true
            && Trip.WhyNot(l[2])?.StartsWith("칸 16: ") == true && Trip.WhyNot(l[3]) == null, "SLOTS-3 the same item of another variation in the slot: not salvaged, not dropped; a drop that names no slot is not held to one");
        TripBase(out _); bag[12] = Tin(80); l = Trip.Answered(Salvage(12)); bag[12] = Sword(80);
        Check(l[0].SlotPins == null && Trip.WhyNot(l[0]) == null && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0, "SLOTS no report bag known: nothing to compare");
    }

    // the member's bag looked at again (AIInventory.WatchSlots): the pins of the report, the plan and the goal follow their pieces
    static void Watch(SlotLook look)
    {
        var bag = UnusedTripScene.AIInventory.Bag; var now = new InventoryStamp[50];
        foreach (var kv in bag) now[kv.Key] = new InventoryStamp((int)kv.Value.objectID, kv.Value.variation, 0, kv.Value.amount, 0, false);
        look.Was = look.Now ?? now; look.Now = now; look.To.Clear(); look.Turn++;
        look.FindMoves(_ => true); UnusedTripScene.AIInventory.S.look = look;
        UnusedTripScene.AIMaintenance.FollowPins(look); Trip.FollowPins(look);
    }
    // a salvage goes for the piece the report showed, wherever the bag has it now, and for no other
    static void SlotsFollowed()
    {
        var bag = UnusedTripScene.AIInventory.Bag;
        // two of one kind trade places; a pin held by the report and by a step moves once
        TripBase(out _); bag[12] = Sword(90); bag[13] = Sword(40); Trip.Report(); var look = new SlotLook(); Watch(look);
        var st = Trip.Answered(Salvage(12, 13))[0]; SlotPin a = st.SlotPins[0], b = st.SlotPins[1];
        (bag[12], bag[13]) = (bag[13], bag[12]); Watch(look); foreach (var pin in st.SlotPins) pin.Follow(look);
        Check(a.Shown == 12 && a.Slot == 13 && b.Shown == 13 && b.Slot == 12 && !a.Out && !b.Out && ReferenceEquals(Trip.S.Delivery.BagShown[12], a) && Trip.WhyNot(st) == null,
            "SLOTS-4 two swords of one kind trade slots: each pin goes with its own piece, once however many hold it");
        // it leaves the bag and another of its kind comes to its slot
        TripBase(out _); bag[12] = Sword(90); bag[13] = Sword(40); Trip.Report(); look = new SlotLook(); Watch(look);
        var l = Trip.Answered(Salvage(12, 13), SalvageOne("CopperSword", 12));
        bag.Remove(12); Watch(look); bag[12] = Sword(30); Watch(look);
        string list = Trip.WhyNot(l[0]), one = Trip.WhyNot(l[1]);
        UnusedTripScene.AIMaintenance.Put(l[1].SlotPins[0], Sword(90)); string listThere = Trip.WhyNot(l[0]), oneThere = Trip.WhyNot(l[1]);
        Check(list?.StartsWith("칸 12: CopperSword이(가) 가방에 없음 — ") == true && one == list && listThere == list && oneThere == null,
            "SLOTS-5 a piece gone from the bag is not replaced by one of its kind in its slot: the salvage does not start; one put into the station goes on, a list with it does not: " + list);
        // a tool breaks in the hand and the game puts the spare there
        TripBase(out _); bag[3] = Sword(1); bag[20] = Sword(90); Trip.Report(); look = new SlotLook(); Watch(look);
        bag[3] = Sword(90); bag[20] = Sword(0); Watch(look);
        SlotPin broken = Trip.S.Delivery.BagShown[3], spare = Trip.S.Delivery.BagShown[20];
        Check(broken.Out && broken.Slot == 3 && !spare.Out && spare.Slot == 3, "SLOTS-6 a broken tool that changed places with its spare: its pin does not take the spare for it");
        // the bag is sorted while the answer is made
        var j = TripBase(out _); bag[12] = Sword(90); bag[16] = Sword(40); bag[20] = Tin(80); bag[21] = Tin(80, 1); Trip.UnusedMatch(new UnusedTripScene.World(), default); Trip.Report(); look = new SlotLook(); Watch(look);
        int kept = j.Get(GearJudged.BagKey("Grok", 12, "CopperSword", 0)).N; j.DeepPiece(kept, "CopperSword", Judge.Use, "", "Grok", 100); Trip.S.DeepOn = true;
        (bag[12], bag[16]) = (bag[16], bag[12]); (bag[20], bag[21]) = (bag[21], bag[20]); Watch(look);
        l = Trip.Answered(SalvageOne("CopperSword", 12), SalvageOne("CopperSword", 16), DropOf("TinSword", 1, 20));
        string other = Trip.KeepAsk(1, l[1]), asked = Trip.KeepAsk(1, l[0]), drop = Trip.WhyNot(l[2]);
        Check(other == null && asked?.Contains($"칸 16 CopperSword(g{kept})") == true && Trip.WhyNot(l[0]) == null && Trip.WhyNot(l[1]) == null && l[0].Slot == 12 && AISlotPins.SlotNow(l[0]) == 16
            && drop?.StartsWith("칸 20: ") == true && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0,
            "SLOTS-7 an answer to a report made before a sort: asked about and started for the piece the report showed, at its slot now; a drop looks at the slot it named: " + asked);
    }

    // a salvage step started again means the piece it took the first time; a piece put into the station is one piece for every report that showed it
    static void SlotsOnePiece()
    {
        var bag = UnusedTripScene.AIInventory.Bag;
        // take X → salvage X at a slot empty in the report; blocked, the bag sorted, kept
        TripBase(out _); Trip.Report(); var look = new SlotLook(); Watch(look);
        var st = Trip.Answered(new PlanStep("take", "CopperSword", 1, "chest:-5,-1"), SalvageOne("CopperSword", 5))[1]; Trip.S.Plan.Set("llm:grok#1", new[] { st });
        bag[5] = Sword(40); Watch(look); bool unpinned = st.SlotPins == null; var g = Maint.Start(st); bool first = Maint.SlotOf(g) == 5 && Maint.TakeWhy(g) == null;
        bag[30] = Sword(40); bag[5] = Sword(90); Watch(look);
        string why = Trip.WhyNot(st); g = Maint.Start(st); bool again = why == null && Maint.SlotOf(g) == 30 && Maint.TakeWhy(g) == null && st.Slot == 5;
        bag.Remove(30); Watch(look); bag[30] = Sword(40); Watch(look);
        why = Trip.WhyNot(st); g = Maint.Start(st); string other = Maint.TakeWhy(g);
        Check(unpinned && first && again && why?.StartsWith("칸 5: CopperSword이(가) 가방에 없음 — ") == true && other != null,
            "SLOTS-8 a salvage of a slot an earlier step filled, started again after a sort: the piece it took first, at its slot now; once that left the bag no other of its kind is taken: " + why);

        // two reports show X in slot 12 before it goes into the station; Y of its kind comes to that slot later and leaves too
        TripBase(out _); bag[12] = Sword(90); Trip.Report(); look = new SlotLook(); Watch(look);
        var a = Trip.Answered(SalvageOne("CopperSword", 12))[0]; Trip.S.Plan.Set("llm:grok#1", new[] { a }); g = Maint.Start(a); Trip.Report();
        bag.Remove(12); Watch(look); Maint.Put(a.SlotPins[0], Sword(90));
        var b = Trip.Answered(SalvageOne("CopperSword", 12))[0]; why = Trip.WhyNot(b); string goOn = Maint.GoOnWhy(Maint.Start(b));
        Trip.Report(); var c = Trip.Answered(SalvageOne("CopperSword", 12))[0]; string goOnNew = Maint.GoOnWhy(Maint.Start(c));   // a report made after the put: the slot is empty
        bag[12] = Sword(90); Watch(look); Trip.Report(); var d = Trip.Answered(SalvageOne("CopperSword", 12))[0]; Trip.S.Plan.Set("llm:grok#2", new[] { a, b, c, d }); bag.Remove(12); Watch(look);
        string whyY = Trip.WhyNot(d), goOnY = Maint.GoOnWhy(Maint.Start(d));
        Check(!ReferenceEquals(a.SlotPins[0], b.SlotPins[0]) && why == null && goOn == null && goOnNew == null && whyY != null && goOnY == AIMaintenanceRules.ResumeNotThisGoal,
            "SLOTS-9 the piece in the station is gone on with by an answer to any report that showed it, or its slot emptied; another of its kind that left the same slot later is not it: " + whyY);
        // X is taken back to another slot while Y's kind stands in slot 12
        bag[20] = Sword(90); bag[12] = Sword(10); Watch(look); UnusedTripScene.AIInventory.PinReturned(a.SlotPins[0], 20); Maint.Now.Salvage = null;
        bool back = new[] { a, b, c }.All(s => Trip.WhyNot(s) == null && Maint.Start(s) is var again20 && Maint.SlotOf(again20) == 20 && Maint.TakeWhy(again20) == null) && d.SlotPins[0].Out && Trip.WhyNot(d) != null;
        Check(back, "SLOTS-9 taken back: every step that meant it means it at its slot now, the other one's step stays refused");
        // a posted repair whose goal is gone by now: its pin still follows the piece
        TripBase(out _); bag[12] = Sword(90); look = new SlotLook(); Watch(look);
        var posted = new SlotPin(12, "CopperSword", 0, (int)Sword(90).objectID); Maint.Now.Repair = new Maint.Pending { Request = new UnusedTripScene.MaintenanceRequest { Pin = posted } };
        bag.Remove(12); bag[20] = Sword(90); Watch(look); Maint.Now.Repair = null;
        Check(posted.Slot == 20 && posted.Shown == 12 && !posted.Out, "SLOTS-9b a posted repair's piece is followed to the slot it is confirmed in");

        // what a report draws: the steps an answer left out, the plan's and the goal; nothing left in the bag: no number
        TripBase(out _); bag[12] = Sword(90); bag[13] = Sword(40); Trip.Report(); look = new SlotLook(); Watch(look);
        var l = Trip.Answered(Salvage(12, 13), SalvageOne("CopperSword", 13)); Trip.S.PlanDrop.Set(AIPlanDropped.FromPlan, 1, l, null, null, "llm:grok#1"); Trip.S.Delivery = null;
        g = Maint.Start(l[1]); var list = new UnusedTripScene.AIGoal { slots = l[0].Slots }; var sg = Maint.Now.SalvageGoal = new GoalSalvageState { GoalRev = UnusedTripScene.AIGoals.GoalRevision };
        foreach (var pin in l[0].SlotPins) sg.Queue.Add(new SalvageBatchPin(pin, default));
        string Goal(UnusedTripScene.AIGoal of) { var at = Maint.SlotsShown(of); return new GoalRefFact(GoalKind.Maintenance, of.item.ToString(), of.item != UnusedTripScene.ObjectID.None, "", 1, -1, -1, -1, at.slot, at.slots, false, "", "salvage", "", false).Text; }
        bag[20] = bag[12]; bag[31] = bag[13]; bag[12] = Sword(5); bag[13] = Sword(6); Watch(look);
        string moved = string.Join(" | ", PlanDroppedNote.CloneOf(Trip.S.PlanDrop).StepTexts()), goalMoved = Goal(g) + " | " + Goal(list);
        bag.Remove(20); bag.Remove(31); Watch(look); Trip.S.Plan.Set("llm:grok#1", l);
        string gone = string.Join(" | ", PlanDroppedNote.CloneOf(Trip.S.PlanDrop).StepTexts()) + " | " + string.Join(" | ", AIPlanQueue.CloneOf(Trip.S.Plan).Steps().ConvertAll(x => x.Text)), goalGone = Goal(g) + " | " + Goal(list);
        Check(moved.Contains("slots=20,31") && moved.Contains("slot=31") && goalMoved.Contains("slots=20,31") && goalMoved.Contains("slot=31") && l[0].Slots.SequenceEqual(new[] { 12, 13 })
            && !gone.Contains("slot") && !goalGone.Contains("slot") && goalGone.Contains("가방에 남은 대상 없음"),
            "SLOTS-10 a report says where the pieces are now, for the steps an answer left out too, and no slot once none is in the bag: " + moved + " / " + gone + " / " + goalGone);
    }

    // a repair, a reinforcement, an upgrade and a use go for the piece the report showed too
    static void SlotsOtherActs()
    {
        var bag = UnusedTripScene.AIInventory.Bag;
        UnusedTripScene.ContainedObjectsBuffer Snow(int n, int variation = 0) => new UnusedTripScene.ContainedObjectsBuffer { objectID = UnusedTripScene.ObjectID.Snowball, amount = n, variation = variation };
        PlanStep On(string mode, string item, int slot, params int[] slots) => new PlanStep("maintain", item, -1, slot: slot, mode: mode) { Slots = slots.Length > 0 ? slots : null };
        int Drawn(PlanStep st) { var c = st.Copy(); AISlotPins.Draw(c); return c.Slot; }
        // the bag is sorted, and other things of the same kinds come to the slots they were in
        TripBase(out _); bag[12] = Sword(40); bag[13] = Tin(50); bag[35] = Snow(5); Trip.Report(); var look = new SlotLook(); Watch(look);
        var l = Trip.Answered(On("repair", "CopperSword", 12), On("reinforce", "CopperSword", 12), On("repair", null, 13), On("repair", null, -1, 12, 13, 30), new PlanStep("use", "Snowball", 1, slot: 35),
            On("upgrade", "CopperSword", 12), On("reinforce", "CopperSword", 12), DropOf("Snowball", 1, 35), On("reinforce", "CopperSword", 13), On("recover", "CopperSword", 12));
        bag[20] = bag[12]; bag[21] = bag[13]; bag[3] = bag[35]; bag[12] = Sword(90); bag[13] = Tin(80); bag[35] = Snow(7, 1); bag[30] = Tin(5); Watch(look);
        Check(AISlotPins.SlotNow(l[0]) == 20 && AISlotPins.SlotNow(l[1]) == 20 && AISlotPins.SlotNow(l[2]) == 21 && AISlotPins.SlotsNow(l[3]).SequenceEqual(new[] { 20, 21, 30 }) && AISlotPins.SlotNow(l[4]) == 3 && AISlotPins.SlotNow(l[5]) == 20
            && l.Take(6).All(st => Trip.WhyNot(st) == null && AISlotPins.ForGoal(st) == null) && Drawn(l[0]) == 20 && Drawn(l[4]) == 3 && l[0].Slot == 12
            && AIGearWear.RepairPlanCovers(20, "CopperSword", false, false, -1, null, null, new[] { l[0] }, 0) && !AIGearWear.RepairPlanCovers(12, "CopperSword", false, false, -1, null, null, new[] { l[0] }, 0),
            "SLOTS-11 a sort after the report: a repair, a reinforcement, an upgrade and a use start at the slot their piece is in now; a slot empty in the report stays as it is");
        Check(AISlotPins.SlotNow(l[7]) == 35 && Drawn(l[7]) == 35 && Trip.WhyNot(l[7])?.StartsWith("칸 35: ") == true && l[6].SlotPins == null && l[8].SlotPins == null && l[9].SlotPins == null,
            "SLOTS-11 a drop still looks at the slot it named; a step after an upgrade of its slot, one whose item was not there, and a recover are the start check's alone");
        // it leaves the bag and its like comes to its slot
        bag.Remove(20); bag.Remove(3); Watch(look); bag[20] = Sword(40); bag[3] = Snow(5); Watch(look); Maint.Put(l[0].SlotPins[0], Sword(40));
        Check(new[] { l[0], l[1], l[3], l[4], l[5] }.All(st => Trip.WhyNot(st)?.Contains("가방에 없음") == true && !Trip.WhyNot(st).Contains("분해")) && Trip.WhyNot(l[2]) == null && Drawn(l[0]) == -1,
            "SLOTS-12 a piece gone from the bag is not replaced by one of its kind, put into the salvage station or not: " + Trip.WhyNot(l[0]) + " / " + Trip.WhyNot(l[4]));
        // blocked, the bag sorted while the plan is held, kept
        TripBase(out _); bag[12] = Sword(40); bag[35] = Snow(5); Trip.Report(); look = new SlotLook(); Watch(look);
        l = Trip.Answered(new PlanStep("use", "Snowball", 1, slot: 35), On("reinforce", "CopperSword", 12)); Trip.S.Plan.Set("llm:grok#1", l); Trip.S.Delivery = null;
        Trip.S.Plan.Hold(new StepResult { Outcome = "blocked" }, 1f); bag[20] = bag[12]; bag[3] = bag[35]; bag.Remove(12); bag.Remove(35); Watch(look); Trip.S.Plan.ResumeHeld();
        Check(ReferenceEquals(Trip.S.Plan.RestartStep, l[0]) && AISlotPins.SlotNow(l[0]) == 3 && AISlotPins.SlotNow(l[1]) == 20 && l.All(st => Trip.WhyNot(st) == null) && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0,
            "SLOTS-13 a held step started again goes for its piece at its slot now");
    }

    // the same use is taken again while it runs, its piece swapped into the hotbar until it ends
    static void SlotsUseSwapped()
    {
        var bag = UnusedTripScene.AIInventory.Bag;
        TripBase(out _); bag[35] = Sword(40); bag[2] = Tin(50); Trip.Report(); var look = new SlotLook(); Watch(look);
        PlanStep Use(string item, int slot) => new PlanStep("use", item, 3, slot: slot);
        var l = Trip.Answered(Use("CopperSword", 35), Use("TinSword", 2), Use("CopperSword", 20));
        (bag[35], bag[2]) = (bag[2], bag[35]); Watch(look); (int from, int to) swap = (35, 2), none = (-1, -1);
        Trip.Report(); var during = Trip.Answered(Use("CopperSword", 2), Use("CopperSword", 35));   // a report made meanwhile: the bag shows 2, the goal says 35
        Check(AISlotPins.GoalSlot(l[0], swap) == 35 && AISlotPins.GoalSlot(during[0], swap) == 35 && during[1].SlotPins == null && AISlotPins.GoalSlot(during[1], swap) == 35,
            "SLOTS-14 the use whose piece the running use holds in the hotbar is set at the slot the goal has: it goes on");
        bag.Remove(2); Trip.S.Plan.Set("llm:grok#1", l); Watch(look);
        Check(l[0].SlotPins[0].Out && AISlotPins.GoalSlot(l[0], swap) == 35, "SLOTS-14 used up in the hotbar: still the slot the goal has");
        Check(AISlotPins.GoalSlot(l[1], swap) == 2 && AISlotPins.GoalSlot(l[2], swap) == 20 && AISlotPins.GoalSlot(l[0], none) == 2,
            "SLOTS-14 the thing it put aside is set at the slot it comes back to; a slot of neither, and a piece a sort moved, as they are");
    }

    static void DeepWiring()
    {
        string pl = BagTidyTests.Src("AIPlanner.cs"), un = BagTidyTests.Src("AIPlanner.Unused.cs"), rg = BagTidyTests.Src("AIReportGather.cs"), mf = BagTidyTests.Src("AIMaintenance.Facts.cs"), ma = BagTidyTests.Src("AIMaintenance.cs"), sa = BagTidyTests.Src("AIMaintenance.Salvage.cs");
        int busy = pl.IndexOf("if (code == 409) {", StringComparison.Ordinal), apply = pl.IndexOf("DeepGearApply(server, player, reply.Deep);", StringComparison.Ordinal), error = pl.IndexOf("if (!string.IsNullOrEmpty(error) && error != \"null\")", StringComparison.Ordinal);
        Check(busy > 0 && apply > busy && error > apply && un.Contains("if (S.DeepOn) judged = p => j?.Get(p.Key);"), "DEEP wiring: the reply's deep is applied after the busy check and before the error branch, so before the surface's answer");
        string set = BagTidyTests.Body(pl, "private static void Apply(World server"), start = BagTidyTests.Body(pl, "private static string CheckGoal(");
        int pin = set.IndexOf("if (steps != null) PinSlots(steps);", StringComparison.Ordinal);
        Check(pin > 0 && pin < set.IndexOf("reject = CheckReason(", StringComparison.Ordinal)
            && BagTidyTests.Src("AIPlanner.Delivery.cs").Contains("BagShown = BagSlotsNow(server, player),") && start.Contains("where, slots, all, st.From) ?? SlotPinWhy(server, player, st);") && start.Contains("where, keep, slot, st.GearSet) ?? SlotPinWhy(server, player, st);")
            && BagTidyTests.Body(pl, "private static void SetGoalFrom(").Contains("pins != null ? st.Slot : GoalSlot(server, player, st)") && pl.Contains("previousGoal.slot == GoalSlot(server, player, steps[0])")
            && pl.Contains("S.DeepOn = false; S.DeepAsked.Clear();"),
            "SLOTS wiring: the report's bag goes with its delivery and onto the steps before they are checked; a step that names slots is compared when it is checked and when it starts, and its goal is set at the slots now");
        int tidy = rg.IndexOf("F.BagTidyDraft = AIPlanner.BagTidyGather(", StringComparison.Ordinal), deep = rg.IndexOf("F.DeepGear = AIPlanner.DeepGearGather(server, player);", StringComparison.Ordinal);
        Check(tidy > 0 && deep > tidy && mf.Contains("Deep = f.DeepGear,") && un.Contains("AIUnusedGearFacts.ReadMine(server, player, Entity.Null, out var unusedChests);"), "DEEP wiring: every report's list is made after the gear question, from the member's own bag, into the gear facts");
        int match = ma.IndexOf("AIPlanner.UnusedMatch(world, player, chests: true);", StringComparison.Ordinal);
        int scan = match < 0 ? -1 : ma.IndexOf("var scan = ScanUnusedChests(world, player, item);", match, StringComparison.Ordinal);
        Check(scan > match && scan - match < 100 && ma.Contains("if (scan.Ready) bg.Left = scan.Left;")
            && sa.Contains("string key = GearJudged.ChestKey(chestKey, i - v.start, it.objectID.ToString(), it.variation);") && sa.Contains("if (!inUnused && !others.Contains(key)) continue;")
            && sa.Contains("if (!AIPlanner.SalvageOk(key, inUnused)) { deepKept++; continue; }"),
            "DEEP wiring: a batch salvage leaves out what the deep thought keeps in [안 씀] and all but the marked pieces of the other chests, by records matched when the goal is taken");
    }
}
