// BaseAreaShareTests — 기지범위 C8 (design-s4.md 12장, 2026-11-16; 사용자 확인 "기본 켬으로", 끄기는 basearea-share.off): the shared
// side's one base judgement (AIShareBases.InBase, K2a) asks the base area through the hook AIShareBases.Area. Off (no hook: Core, or
// basearea-share.off in the game) every judgement is the radius as before — compared with copies of the code before C8 on grids.
// On, a base at the main base's point with a range: inside or edge tiles are in (beyond the radius too), the rest out (inside the
// radius too); an outpost / another point / no range: the radius. The callers that hold a base point only (LeavesBase, InBaseStep,
// TeamStationToSee, the memory side's StandingBase) go through it too. 12장 7: a range with the 넓음 warning is not used unless the
// host took it. The switch file. The game side read from the sources (the hook set, the read for the shared side alone, Range() kept
// null then, the snapshot handed over whole, cleared on leaving).
using System;
using System.Collections.Generic;
using System.IO;

public static class BaseAreaShareTests
{
    public static void Run()
    {
        try { Off(); On(); Callers(); Uses(); CopyOnPin(); Switch(); Game(); Stock(); }
        finally { AIShareBases.Area = null; }
    }

    // ---- the code before C8 (ba873970: Core/AIPlanShare.cs LeavesBase · InBaseStep · TeamStationToSee, Core/AIWorldBases.cs StandingBase)
    static bool OldLeaves(PlanStep s, float bx, float by, float r)
    {
        if (s == null) return false;
        bool known = AIPlanShare.TileOf(s.Where, out int x, out int y);
        bool outside = known && !AIShareRules.InRadius(x, y, bx, by, r);
        switch (s.Do) { case "explore": return true; case "gather": return !known || outside; case "goto": return outside; case "recover_grave": return !known || outside; default: return false; }
    }
    static (string id, bool main, int x, int y) OldStanding(AIWorldBaseSet w, float px, float py, float r)
    {
        float D(float ax, float ay, float bx, float by) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
        var mb = w.MainBase();
        (string, bool, int, int) best = (AIWorldBaseSet.MainId, true, mb.x, mb.y);
        float bd = D(px, py, mb.x, mb.y);
        if (!(bd <= r)) bd = float.MaxValue;
        foreach (var o in w.Outposts) { float d = D(px, py, o.X, o.Y); if (d <= r && d < bd) { bd = d; best = (AIWorldBaseSet.OutpostId(o.X, o.Y), false, o.X, o.Y); } }
        return best;
    }

    static List<ShareBase> Bases() => new List<ShareBase> { new ShareBase(AIWorldBaseSet.MainId, true, 0, 0), new ShareBase("tile:30,0", false, 30, 0), new ShareBase("tile:-12,5", false, -12, 5) };
    static PlanStep Step(string kind, string where) => new PlanStep(kind, null, 0, where);

    // a range at the main base (0,0): a hall x -30..30 · y -3..3 (inside), its edge the ring round it — wider than 20 east-west,
    // narrower north-south
    static AreaRange Hall()
    {
        var r = new AreaRange();
        for (int x = -30; x <= 30; x++) for (int y = -3; y <= 3; y++) r.Inside.Add((x, y));
        for (int x = -31; x <= 31; x++) { r.Edge.Add((x, -4)); r.Edge.Add((x, 4)); }
        for (int y = -3; y <= 3; y++) { r.Edge.Add((-31, y)); r.Edge.Add((31, y)); }
        return r;
    }
    // the game's ShareArea in Core terms: the main base's point (0,0) with the hall
    static bool? Fake(ShareBase b, float x, float y)
        => b.X == 0 && b.Y == 0 ? AIBaseAreaRules.Covers(Hall(), null, (int)Math.Round(x), (int)Math.Round(y)) : (bool?)null;

    static void Off()
    {
        AIShareBases.Area = null;
        var bases = Bases(); int n = 0, bad = 0; string first = "";
        var w = new AIWorldBaseSet(); w.AddOutpost(30, 0, 1, "호스트", out _); w.AddOutpost(-12, 5, 2, "호스트", out _);
        foreach (var r in new[] { AIShareRules.BaseChestRadius, AIShareRules.TidyRadius, 7f })
            for (float x = -55f; x <= 55f; x += 0.5f)
                for (float y = -30f; y <= 30f; y += 1f)
                {
                    n++;
                    var st = Step("goto", $"tile:{(int)x},{(int)y}");
                    bool same = OldLeaves(st, 0, 0, r) == AIPlanShare.LeavesBase(st, 0, 0, r)
                        && AIShareBases.InBaseAt(0, 0, x, y, r) == AIShareRules.InRadius(x, y, 0, 0, r)
                        && AIShareBases.InBaseAt(0.5f, 0, x, y, r) == AIShareRules.InRadius(x, y, 0.5f, 0, r)
                        && OldStanding(w, x, y, r) == w.StandingBase(x, y, r);
                    if (!same) { bad++; if (first == "") first = $"r{r} ({x},{y})"; }
                }
        Program.Check(bad == 0 && n > 30000, $"BASHARE-off. no hook (basearea-share.off): LeavesBase · InBaseAt · the memory side's StandingBase give the code before C8 on {n} cases (r 20 / tidy / 7, overlapping bases){(bad > 0 ? $" — {bad} differ, first {first}" : "")}");
    }

    static void On()
    {
        AIShareBases.Area = Fake;
        var bases = Bases();
        var main = bases[0];
        bool farIn = AIShareBases.InBase(main, 25, 0);              // in the hall, 25 from the point: beyond the radius
        bool nearOut = AIShareBases.InBase(main, 0, 10);            // 10 from the point: inside the radius, outside the hall
        bool edgeIn = AIShareBases.InBase(main, 31, 0);             // the edge ring: in
        bool wallOut = AIShareBases.InBase(main, 32, 0);            // past the edge: out
        bool tie = AIShareBases.InBase(main, 24.5f, 0.5f);          // rounds to (24,0) (to even, as AIBody.TileOf)
        int at25 = AIShareBases.IndexAt(bases, 25, 0);              // C8 검수 L7 (HEAD 결정): in the hall — the main, though the outpost at 30 is nearer (5 vs 25)
        int at28_6 = AIShareBases.IndexAt(bases, 28, 6);            // out of the hall (its edge y 4), 6.3 from the outpost at 30: the outpost (the nearer rule out of the range)
        int at10 = AIShareBases.IndexAt(bases, 0, 10);              // outside the hall; the outpost at (-12,5) is 13 away: it
        int at0_12 = AIShareBases.IndexAt(bases, 0, -18);           // out of the hall, 25.9 from (-12,5): none
        bool inMain = AIShareBases.InMain(bases, -28, 2), notMain = AIShareBases.InMain(bases, 0, -8);
        var outp = bases[1];
        bool outRadius = AIShareBases.InBase(outp, 45, 0) && !AIShareBases.InBase(outp, 51, 0);   // an outpost: its radius 20 as before
        Program.Check(farIn && !nearOut && edgeIn && !wallOut && tie && at25 == 0 && at28_6 == 1 && at10 == 2 && at0_12 == -1 && inMain && !notMain && outRadius,
            $"BASHARE-on. a range at the main base: in it beyond the radius (25,0) {farIn}, out of it inside the radius (0,10) {!nearOut}, the edge in {edgeIn}, past it out {!wallOut}, rounding to even {tie}; IndexAt (25,0) in the hall the main over the nearer outpost {at25}, (28,6) out of the hall the nearer outpost {at28_6}, (0,10) the outpost {at10}, (0,-18) none {at0_12}; InMain on the range; an outpost keeps its radius {outRadius}");
    }

    static void Callers()
    {
        AIShareBases.Area = Fake;
        const float R = AIShareRules.TidyRadius;
        bool leaveFar = AIPlanShare.LeavesBase(Step("goto", "tile:25,0"), 0, 0, R);    // in the hall: does not leave
        bool leaveNear = AIPlanShare.LeavesBase(Step("goto", "tile:0,10"), 0, 0, R);   // out of the hall: leaves
        bool stepIn = AIPlanShare.InBaseStep(Step("take", "chest:25,0"), 0, 0, R) && !AIPlanShare.InBaseStep(Step("take", "chest:0,10"), 0, 0, R);
        var st = new List<BoardStation> { new BoardStation { Key = "station:Furnace@28,1", Kind = "Furnace", X = 28, Y = 1 }, new BoardStation { Key = "station:Furnace@0,12", Kind = "Furnace", X = 0, Y = 12 } };
        var see = AIPlanShare.TeamStationToSee(st, new HashSet<string>(), 0, 0, AIShareRules.BaseChestRadius, 0, 11);
        var w = new AIWorldBaseSet();   // main = the core (0,0)
        var s25 = w.StandingBase(25, 0, AIShareRules.BaseChestRadius); var s10 = w.StandingBase(0, 10, AIShareRules.BaseChestRadius);
        var w2 = new AIWorldBaseSet(); w2.AddOutpost(5, 10, 1, "호스트", out _);
        var s2 = w2.StandingBase(1, 10, AIShareRules.BaseChestRadius);   // out of the hall, 4 from the outpost: the outpost
        var s3 = w2.StandingBase(1, 2, AIShareRules.BaseChestRadius);    // in the hall (and near the outpost): nearer = the main (1 vs 8.9)
        var w3 = new AIWorldBaseSet(); w3.AddOutpost(0, 25, 1, "호스트", out _);
        var s4 = w3.StandingBase(0, 10, AIShareRules.BaseChestRadius);   // 10 from the main point but out of the hall, 15 from the outpost: the outpost (the radius alone: the main)
        var w4 = new AIWorldBaseSet(); w4.AddOutpost(20, 8, 1, "호스트", out _);
        var s5 = w4.StandingBase(20, 3, AIShareRules.BaseChestRadius);   // C8 검수 L7: in the hall, 5 from the outpost and 20.2 from the main point: the main
        var s6 = w4.StandingBase(20, 6, AIShareRules.BaseChestRadius);   // out of the hall (edge y 4), 2 from the outpost: the outpost
        Program.Check(!leaveFar && leaveNear && stepIn && see != null && see.X == 28 && s25.main && s10.main && !s2.main && s2.x == 5 && s3.main && !s4.main && s4.y == 25 && s5.main && !s6.main && s6.x == 20,
            $"BASHARE-callers. with a range: a goto in the hall does not leave the base, one out of it (inside 20) does; a base step by the range; the team station to see is the one in the hall (28,1), not the one 12 away out of it; StandingBase in the hall → main, out of it near an outpost → the outpost, in both → the nearer, inside the radius but out of the hall → the outpost 15 away, not the main 10 away; in the hall with an outpost nearer → main (L7), just out of the hall → that outpost");
    }

    static void Uses()
    {
        var r = Hall();
        var mo = new AreaMoat(); mo.Tiles.Add((0, 9)); bool moatOut = !AIBaseAreaRules.Covers(r, null, 0, 9) && AIBaseAreaRules.Covers(r, mo, 0, 9) && !AIBaseAreaRules.Covers(null, mo, 0, 9);   // 기지범위-판정-통일: the shared side takes the moat (Covers)
        Program.Check(moatOut,
            "BASHARE-uses (기지범위-판정-통일: 12장 7's ShareUses / WideIds gone — a 넓음 range is the range too): Covers takes the moat only when given, none for no range");
        Wide();
    }

    // C8 검수 H1 · M1 · L3: the real flow, by the functions the mod calls — Check · Range · Record · Pick · Open (asked), Heard (the
    // host's @line), Put + Settle (the judgement after it), Write + TryRead + Close (a reload) — on a map with a wide cave C (x 12..55)
    static void Wide()
    {
        var m = AIBaseAreaMap.Build(BaseAreaAskTests.Base(rails: false, cave: true));
        var A = m.ZoneAt(0, 0); var B = m.ZoneAt(8, 1); var C = m.ZoneAt(30, 0);
        string raw = "{\"base\":[\"" + A.id + "\",\"" + B.id + "\",\"" + C.id + "\"]}";
        long unix = 1;
        AreaRecord Judge(AIBaseAreaSet set, AreaRecord prev)
        {
            var v = AIBaseAreaRules.Check(m, raw); var rg = AIBaseAreaRules.Range(m, v.Base);
            var rec = AIBaseAreaRules.Record(m, rg, v, "claude", "fake", unix++);
            set.Put(rec);
            AIBaseAreaAsk.Settle(rec, m, v, rg, prev);
            var picks = AIBaseAreaAsk.Pick(m, v, rg, prev, rec.Asks, rec.Pins);   // as AIBaseArea.Apply → Ask → OpenAsks
            AIBaseAreaAsk.Open(rec, m, picks, "claude", unix++);
            return rec;
        }
        AreaRecord Reload(AIBaseAreaSet set) { AIBaseAreaSet.TryRead(set.Write(), out var back); var rec = back.Find("base"); AIBaseAreaAsk.Close(rec, AIBaseAreaAsk.StSessionEnd); return rec; }

        // put in: asked (the radius) → "넣어" → used at once → judged again (the cave kept: resolved, Heard off) → used → reload → used
        var s1 = new AIBaseAreaSet(); var r1 = Judge(s1, null);
        var q = r1.Asks.Find(a => a.Why == "wide");
        bool asked = C.Wide && q != null && q.Open;
        AIBaseAreaAsk.Heard(r1, "claude", "@Claude ①은 넣어", 0, 0, unix++);
        bool usedAnswer = q != null && q.Took == "in";
        var r1b = Judge(s1, r1);
        bool usedAfter = q != null && q.State == AIBaseAreaAsk.StResolved && !q.Heard && r1b.Warnings.Exists(w => w.StartsWith("넓음(", StringComparison.Ordinal));
        var r1c = Reload(s1);
        bool usedReload = r1c.Asks.Exists(a => a.Why == "wide" && a.Took == "in");

        // taken out: "빼" → not used at once (before the judgement after it) → judged again (the judge keeps it anyway) → not used → reload → not used
        var s2 = new AIBaseAreaSet(); var r2 = Judge(s2, null);
        AIBaseAreaAsk.Heard(r2, "claude", "@Claude ①은 빼", 0, 0, unix++);
        var q2 = r2.Asks.Find(a => a.Why == "wide");
        bool outAnswer = q2 != null && q2.Took == "out";
        // 기지범위-판정-통일: the gate checks (the range used or not after the answer, a pin, the host taking the cave out) went with ShareUses
        // an old file (no "took") reads as no answer
        var oldFile = s1.Write().Replace(",\"took\":\"in\"", "");
        AIBaseAreaSet.TryRead(oldFile, out var old);
        bool oldNone = !oldFile.Contains("took") && old.Find("base").Asks.TrueForAll(a => a.Took == "");

        Program.Check(asked && usedAnswer && usedAfter && usedReload && outAnswer && oldNone,
            $"BASHARE-wide (C8 검수 H1 · L3, the real flow; 기지범위-판정-통일: the answer's Took only — no gate now). a wide cave asked {asked}; '넣어' heard: Took in {usedAnswer}, kept after the judgement that kept it (resolved, Heard off, the warning left) {usedAfter}, after a reload {usedReload}; '빼': Took out {outAnswer}; an old file without took: no answer {oldNone}");
    }

    // C8 검수 M2: Pin widens a copy — the range another thread holds keeps its tiles and edge
    static void CopyOnPin()
    {
        var r = Hall(); int inside = r.Inside.Count, edge = r.Edge.Count; bool edgeBefore = r.IsEdge(31, 0);
        var c = r.Copy();
        int n = AIBaseAreaRules.AddLive(c, AreaTileRuns.Of(new[] { (31, 0), (32, 0) }), (x, y) => x == 33 ? 'B' : '.');
        bool held = r.Inside.Count == inside && r.Edge.Count == edge && r.IsEdge(31, 0) && !r.IsInside(31, 0) && edgeBefore;
        bool widened = n == 2 && c.IsInside(32, 0) && !c.IsEdge(31, 0) && c.Source == r.Source && !ReferenceEquals(c.Inside, r.Inside);
        string a = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBaseArea.cs")).Replace("\r\n", "\n");
        int copyAt = a.IndexOf("r = r.Copy(); _ranges[rec.Id] = r;", StringComparison.Ordinal), liveAt = a.IndexOf("n = AIBaseAreaRules.AddLive(r, ", StringComparison.Ordinal);
        bool pinCopies = copyAt >= 0 && liveAt > copyAt;
        Program.Check(held && widened && pinCopies,
            $"BASHARE-copy (C8 검수 M2). Pin widens a copy put in the old one's place: the held range unchanged (tiles {inside}, edge {edge}) {held}; the copy widened {widened}; AIBaseArea.Pin copies before AddLive {pinCopies}");
    }

    static void Switch()
    {
        string dir = Path.Combine(Path.GetTempPath(), "bashare-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        try
        {
            bool onNoFile = AIBaseAreaFlow.ShareSwitchOn(dir, File.Exists);
            File.WriteAllText(AIBaseAreaFlow.ShareOffPath(dir), "");
            bool offFile = !AIBaseAreaFlow.ShareSwitchOn(dir, File.Exists);
            bool areaStill = AIBaseAreaFlow.SwitchOn(dir, File.Exists);   // basearea-share.off does not turn the base area off
            File.WriteAllText(AIBaseAreaFlow.OffPath(dir), ""); File.Delete(AIBaseAreaFlow.ShareOffPath(dir));
            bool shareWithAreaOff = AIBaseAreaFlow.ShareSwitchOn(dir, File.Exists) && !AIBaseAreaFlow.SwitchOn(dir, File.Exists);
            bool throws = !AIBaseAreaFlow.ShareSwitchOn(dir, p => throw new IOException("x"));
            Program.Check(onNoFile && offFile && areaStill && shareWithAreaOff && throws && AIBaseAreaFlow.ShareOffFile == "basearea-share.off",
                "BASHARE-switch. on with no file (기본 켬), off with basearea-share.off, the two switches apart (each file turns one off), a look that throws is off");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    static void Game()
    {
        string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p) : ""; }
        string a = Src("AIBaseArea.cs").Replace("\r\n", "\n"), rules = Src("Core/AIShareRules.cs");
        bool hook = a.Contains("if (AIShareBases.Area == null) AIShareBases.Area = ShareArea;")
                    && rules.Contains("public static bool InBase(ShareBase b, float x, float y, float r = R) => Area?.Invoke(b, x, y) ?? AIShareRules.InRadius(x, y, b.X, b.Y, r);");
        bool offPath = a.Contains("if (!on && !_used) { if (share) ShareRead(w, now); else _share = null; }") && a.Contains("if (!shareOn || _set == null) { _share = null; return; }")
                       && a.Contains("if (s == null || b.X != s.X || b.Y != s.Y) return null;");
        bool readAlone = a.Contains("if (!_loaded) { if (!EnsureLoaded(now)) { _share = null; return; } _shareRead = true; Log(")
                         && a.Contains("public static AreaRange Range(string baseId) => _shareRead ? null : RangeOf(baseId);")
                         && a.Contains("_shareRead = false;\n        if (!EnsureLoaded(now)) { _share = null; return; }\n        ShareSnap(share);");
        bool wholeRef = a.Contains("static volatile ShareRange _share;") && a.Contains("r.IsEdge(int.MinValue, int.MinValue);") && a.Contains("_share = new ShareRange { X = rec.X, Y = rec.Y, R = r, Moat = moat };")
                        && a.Contains("if (rec == null || r == null) { _share = null; return; }") && !a.Contains("AIBaseAreaRules.ShareUses(")   // 기지범위-판정-통일: a 넓음 range used too
                        && a.Contains("var moat = _shareRead ? null : MoatOf(rec, r);") && a.Contains("ReferenceEquals(s.Moat, moat)")
                        && a.Contains("return AIBaseAreaRules.Covers(s.R, s.Moat, (int)math.round(x), (int)math.round(y));") && a.Contains("s.Box = AIBaseAreaRules.ShareBox(s.R, s.Moat);");
        bool leave = a.Contains("_loaded = false; _used = false; _shareRead = false; _share = null;");
        bool keptLines = a.Contains("AIPlacedWallBook.HostedFrame(hosted && server != null && server.IsCreated);") && a.Contains("if (!on && !_used && (AIBasePlan.Wanted || AIBasePlan.Live)) { PlanOnly(server, w); return; }");
        // C8 검수 L8 · L4: the snapshot made again at the frame's end (a range put in by this frame's judgement, not the next); a test command sees the range from its first use
        bool lateSnap = a.Contains("WatchNext(null); } }   // C7 (10장)\n        ShareSnap(share);   ")
                        && !a.Contains("basearea: judge frame failed\", e); }\n        ShareSnap(share);   ");
        bool cmdSees = a.Contains("_used = true; _shareRead = false;");
        Program.Check(hook && offPath && readAlone && wholeRef && leave && keptLines && lateSnap && cmdSees,
            $"BASHARE-game. the hook set once (InBase asks it, null answers the radius) {hook}; basearea-share.off: no snapshot, ShareArea null (the radius, as before) {offPath}; basearea.off with the shared side on: the record read for it alone and Range() kept null then (the base design and CoversAny as with the switch off) {readAlone}; the snapshot one reference made on the game thread (the edge set built first; 기지범위-판정-통일: the moat in it, Covers the test, a 넓음 range used too) {wholeRef}; cleared on leaving {leave}; the base design's lines kept (HostedFrame, PlanOnly) {keptLines}; the snapshot again at the frame's end (L8) {lateSnap}; a test command sees the range at once (L4) {cmdSees}");
        // C8 + basestock (2026-11-16): one Circles (the base stock reader's), the reader's load look by the range's box, the
        // KnownChests cache made again when the snapshot changes
        string rd = Src("AIBaseStock.cs").Replace("\r\n", "\n"), bas = Src("AIBase.cs").Replace("\r\n", "\n");
        bool oneCircles = !a.Contains("static List<LoadCircle> Circles(World server)") && a.Contains("var d = _flow.Tick(now, () => AIBaseStockReader.Circles(server));")
                          && a.Contains("var cs = AIBaseStockReader.Circles(server);") && rd.Contains("public static List<LoadCircle> Circles(World server)");
        bool box = rd.Contains("bool loaded = AILoadArea.BaseIn(circles, AIBaseArea.ShareBox(b), b.X, b.Y, AIShareRules.BaseChestRadius);")
                   && rd.Contains("var box = AIBaseArea.ShareBox(b); Hold.Note(\"base:\" + b.Id, AILoadArea.BaseIn(circles, box, b.X, b.Y, AIShareRules.BaseChestRadius, LoadRing.Immediate) && AILoadArea.EnableBaseIn(cams, box, b.X, b.Y, AIShareRules.BaseChestRadius), now);")
                   && !rd.Contains("AILoadArea.DiskIn(") && !rd.Contains("AILoadArea.EnableDiskIn(");
        bool cache = bas.Contains("var share = AIBaseArea.ShareNow; if (!ReferenceEquals(share, _knownShare)) { _knownShare = share; _known.Clear(); }")
                     && bas.IndexOf("_known.Clear(); }", StringComparison.Ordinal) < bas.IndexOf("if (_known.TryGet(who, ver, tver, out var hit))", StringComparison.Ordinal);
        Program.Check(oneCircles && box && cache,
            $"BASHARE-stock-game. one KeepAreaLoadedCD circles function (AIBaseStockReader.Circles; AIBaseArea's copy gone) {oneCircles}; the reader's base load look and hold by the range's box (no DiskIn left) {box}; KnownChests' cache emptied when the shared range snapshot changes, before the hit {cache}");
    }

    // ---- C8 + basestock (2026-11-16; C8 재확인 R1, 12장 알릴 것 3): the base stock table's BaseOf gives IndexAt's base, the main
    // base by its range first (L7); the load look by the range's bounding box
    static void Stock()
    {
        var bases = Bases();
        string Id(int i) => i < 0 ? null : bases[i].Id;
        int n = 0, bad = 0; string first = "";
        foreach (var hook in new Func<ShareBase, float, float, bool?>[] { null, Fake })
        {
            AIShareBases.Area = hook;
            for (int x = -60; x <= 60; x++)
                for (int y = -30; y <= 30; y++)
                {
                    n++;
                    string want = Id(AIShareBases.IndexAt(bases, x, y, AIShareRules.BaseChestRadius));
                    string got = AIBaseStock.BaseOf(bases, null, x, y);
                    // the explicit area argument (Core callers) with no hook gives the same as the hook
                    AIShareBases.Area = null;
                    string viaArg = AIBaseStock.BaseOf(bases, hook == null ? null : (Func<ShareBase, int, int, bool?>)((b, px, py) => Fake(b, px, py)), x, y);
                    AIShareBases.Area = hook;
                    if (got != want || viaArg != want) { bad++; if (first == "") first = $"{(hook == null ? "off" : "on")} ({x},{y}) IndexAt {want} BaseOf {got} arg {viaArg}"; }
                }
        }
        AIShareBases.Area = Fake;
        string at25 = AIBaseStock.BaseOf(bases, null, 25, 0), at28_6 = AIBaseStock.BaseOf(bases, null, 28, 6);
        AIShareBases.Area = null;
        string off25 = AIBaseStock.BaseOf(bases, null, 25, 0);
        Program.Check(bad == 0 && n > 14000 && at25 == AIWorldBaseSet.MainId && at28_6 == "tile:30,0" && off25 == "tile:30,0",
            $"BASHARE-baseof. AIBaseStock.BaseOf = AIShareBases.IndexAt (radius 20) on {n} tiles, hook off and on, the area argument too{(bad > 0 ? $" — {bad} differ, first {first}" : "")}; (25,0) in the hall: the main over the nearer outpost {at25} (off: the outpost {off25}); (28,6) out of the hall: the outpost {at28_6}");

        var hb = AIBaseAreaRules.ShareBox(Hall());
        var moatB = new AreaMoat(); moatB.Tiles.Add((0, 7)); moatB.Tiles.Add((-33, 0));   // 기지범위-판정-통일: the box takes the moat
        var hbm = AIBaseAreaRules.ShareBox(Hall(), moatB);
        bool boxOk = hb.HasValue && hb.Value == (-31, -4, 31, 4) && AIBaseAreaRules.ShareBox(null) == null && AIBaseAreaRules.ShareBox(new AreaRange()) == null && hbm.HasValue && hbm.Value == (-33, -4, 31, 7);
        var big = new List<LoadCircle> { new LoadCircle(0, 0, 40, 40, 40) };     // holds the hall's box (corner 31.3)
        var small = new List<LoadCircle> { new LoadCircle(0, 0, 25, 25, 25) };   // holds the base disk (r 20 → the point within 5) but not the box
        var two = new List<LoadCircle> { new LoadCircle(-16, 0, 20, 20, 20), new LoadCircle(16, 0, 20, 20, 20) };   // the box in their union, in neither alone
        bool loadOk = AILoadArea.BaseIn(big, hb, 0, 0, 20) && !AILoadArea.BaseIn(small, hb, 0, 0, 20) && AILoadArea.BaseIn(small, null, 0, 0, 20) == AILoadArea.DiskIn(small, 0, 0, 20)
                      && AILoadArea.BaseIn(two, hb, 0, 0, 20) && !AILoadArea.RectInOne(two, -31, -4, 31, 4)
                      && AILoadArea.BaseIn(big, hb, 0, 0, 20, LoadRing.Immediate) && !AILoadArea.BaseIn(small, hb, 0, 0, 20, LoadRing.Immediate);
        var cams = new List<(float X, float Y)> { (0f, 0f) }; var far = new List<(float X, float Y)> { (75f, 0f) };
        bool enableOk = AILoadArea.EnableBaseIn(cams, hb, 0, 0, 20) && !AILoadArea.EnableBaseIn(far, hb, 0, 0, 20) && AILoadArea.EnableBaseIn(far, null, 0, 0, 20) == AILoadArea.EnableDiskIn(far, 0, 0, 20)
                        && !AILoadArea.EnableRectIn(null, 0, 0, 1, 1);
        Program.Check(boxOk && loadOk && enableOk,
            $"BASHARE-stock-load. the range's bounding box (inside and edge) {boxOk}; a base with a range is loaded when its box is inside the circles (one or their union), the disk alone not enough; no box = DiskIn {loadOk}; the enable look by the box, no box = EnableDiskIn {enableOk}");

        // 검수 c8bstk 확인 1: the enable look is the union of the camera circles tile by tile (as the game's), not one circle for the box
        {
            var box = (0, 0, 149, 149);   // 150 × 150: its diagonal 211, no one circle of 100 holds it
            var cams2 = new List<(float X, float Y)> { (37f, 75f), (112f, 75f) };
            var one = new List<(float X, float Y)> { (74.5f, 74.5f) };
            float need = 0f;   // the least radius that covers every tile by the two
            for (int x = 0; x <= 149; x++) for (int y = 0; y <= 149; y++)
            {
                float best = float.MaxValue;
                foreach (var c in cams2) { float d = (float)Math.Sqrt((x - c.X) * (x - c.X) + (y - c.Y) * (y - c.Y)); if (d < best) best = d; }
                if (best > need) need = best;
            }
            bool twoCover = need < AILoadArea.EnableRadius && AILoadArea.EnableRectIn(cams2, 0, 0, 149, 149) && AILoadArea.EnableBaseIn(cams2, box, 74, 74, 20);
            bool oneTileOut = !AILoadArea.EnableRectIn(cams2, 0, 0, 149, 149, need - 0.01f) && AILoadArea.EnableRectIn(cams2, 0, 0, 149, 149, need + 0.01f);   // ± 0.01: the float square of the radius
            bool oneCam = !AILoadArea.EnableRectIn(one, 0, 0, 149, 149) && !AILoadArea.EnableBaseIn(new List<(float X, float Y)>(), box, 74, 74, 20);
            bool upside = AILoadArea.EnableRectIn(cams2, 149, 149, 0, 0);
            // no range: the disk look as before, on a grid of camera places
            int diff = 0;
            for (float cx = -130f; cx <= 130f; cx += 5f) for (float cy = -130f; cy <= 130f; cy += 5f)
            {
                var cs = new List<(float X, float Y)> { (cx, cy) };
                if (AILoadArea.EnableBaseIn(cs, null, 0, 0, 20) != AILoadArea.EnableDiskIn(cs, 0, 0, 20)) diff++;
            }
            // 재검수 c8bstk-b: a camera at one corner holds that corner alone — the quick look must want all four
            bool cornerCam = !AILoadArea.EnableRectIn(new List<(float X, float Y)> { (0f, 0f) }, 0, 0, 149, 149);
            // 재검수 c8bstk-b: random boxes and cameras (seed fixed) against the tile-by-tile union
            var rnd = new Random(20261116); int cases = 0, mism = 0, yes = 0, no = 0; string firstMis = "";
            for (int i = 0; i < 400; i++)
            {
                int x0 = rnd.Next(-120, 120), y0 = rnd.Next(-120, 120), x1 = x0 + rnd.Next(0, 170), y1 = y0 + rnd.Next(0, 170);
                var cs = new List<(float X, float Y)>();
                int nc = rnd.Next(0, 4);
                for (int k = 0; k < nc; k++) cs.Add((x0 + (float)rnd.NextDouble() * (x1 - x0 + 60) - 30, y0 + (float)rnd.NextDouble() * (y1 - y0 + 60) - 30));
                bool want = nc > 0;
                for (int x = x0; want && x <= x1; x++) for (int y = y0; want && y <= y1; y++) if (!AILoadArea.EnableIn(cs, x, y)) want = false;
                bool got = AILoadArea.EnableRectIn(cs, x0, y0, x1, y1);
                cases++; if (want) yes++; else no++;
                if (got != want) { mism++; if (firstMis == "") firstMis = $"({x0},{y0})…({x1},{y1}) cams {cs.Count}: {got} vs {want}"; }
            }
            bool randomOk = mism == 0 && yes >= 20 && no >= 20;
            Program.Check(twoCover && oneTileOut && oneCam && upside && diff == 0 && cornerCam && randomOk,
                $"BASHARE-enable-union. a 150 × 150 box two camera circles cover together is enabled {twoCover}; one tile out of them (the radius {need:0.00} − 0.01; + 0.01 covers) is not {oneTileOut}; one camera at its middle, or none, is not {oneCam}; a box given upside down {upside}; no range = EnableDiskIn on {53 * 53} camera places ({diff} differ); one camera at a corner (0,0) is not {cornerCam}; {cases} random boxes = the tile-by-tile union ({yes} yes, {no} no, {mism} differ{(mism > 0 ? ", first " + firstMis : "")})");
        }

        // 검수 c8bstk 확인 2: the range changed → Prune as for a base list change (rows now of no base go, every base Forced)
        {
            const long T0 = 1_000_000;
            var only = new List<ShareBase> { new ShareBase(AIWorldBaseSet.MainId, true, 0, 0) };
            AreaRange shrunkR = new AreaRange();
            for (int x = -10; x <= 10; x++) for (int y = -3; y <= 3; y++) shrunkR.Inside.Add((x, y));
            bool useSmall = false;
            AIShareBases.Area = (b, x, y) => b.X == 0 && b.Y == 0 ? AIBaseAreaRules.Covers(useSmall ? shrunkR : Hall(), null, (int)Math.Round(x), (int)Math.Round(y)) : (bool?)null;
            Func<int, int, string> of = (x, y) => AIBaseStock.BaseOf(only, null, x, y);
            BoardChest Ch(int x, int y) => new BoardChest { Key = $"chest:Chest@{x},{y}", X = x, Y = y, Free = 18, Slots = 18 };
            var board = new ShareBoard(); var st = new BaseStockState();
            AIBaseStock.Apply(board, st, AIWorldBaseSet.MainId, new List<BoardChest> { Ch(25, 0), Ch(5, 0) }, true, null, of, T0);
            bool both = board.Chests.ContainsKey("chest:Chest@25,0") && board.Chests.ContainsKey("chest:Chest@5,0") && !AIBaseStock.Due(st, AIWorldBaseSet.MainId, T0 + 100);
            useSmall = true;   // the range shrinks: (25,0) out of it and 25 from the point (no radius either)
            var gone = AIBaseStock.Prune(board, st, of);
            bool shrunk = gone.Count == 1 && gone[0] == "chest:Chest@25,0" && !board.Chests.ContainsKey("chest:Chest@25,0") && board.Chests.ContainsKey("chest:Chest@5,0");
            AIBaseStock.Apply(board, st, AIWorldBaseSet.MainId, new List<BoardChest> { Ch(5, 0) }, true, null, of, T0 + 200);
            bool readNow = !AIBaseStock.Due(st, AIWorldBaseSet.MainId, T0 + 300);
            useSmall = false;  // the range grows again: the next look reads the base at once (Forced), not 2 s later
            AIBaseStock.Prune(board, st, of);
            bool grown = readNow && st.Of(AIWorldBaseSet.MainId).Forced && AIBaseStock.Due(st, AIWorldBaseSet.MainId, T0 + 300);
            AIShareBases.Area = null;
            string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }
            string rd = Src("AIBaseStock.cs"), watch = rd.Substring(Math.Max(0, rd.IndexOf("public static void Watch(World server)", StringComparison.Ordinal)));
            string rw = rd.Substring(Math.Max(0, rd.IndexOf("private static void RangeWatch()", StringComparison.Ordinal)));
            rw = rw.Substring(0, Math.Max(0, rw.IndexOf("\n    }\n", StringComparison.Ordinal)));
            bool wired = watch.IndexOf("RangeWatch();", StringComparison.Ordinal) > 0 && watch.IndexOf("RangeWatch();", StringComparison.Ordinal) < watch.IndexOf("if (now - _watchAt < 1000", StringComparison.Ordinal)
                         && rw.Contains("if (!AITestSwitches.BaseStock) return;") && rw.Contains("var share = AIBaseArea.ShareNow;") && rw.Contains("if (ReferenceEquals(share, _rangeSeen)) return;")
                         && rw.Contains("AIBaseStock.Prune(AIShare.Board, State, BaseOf);");
            Program.Check(both && shrunk && grown && wired,
                $"BASHARE-range-prune. rows of the range read {both}; the range shrinks → the row now out of it (25,0) is dropped, (5,0) kept {shrunk}; it grows → the base is Forced, read at the next look {grown}; the reader prunes once per new snapshot, every frame before the 1 s gate, behind the switch {wired}");
        }
    }
}
