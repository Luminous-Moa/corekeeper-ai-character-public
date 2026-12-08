// BaseAreaGapTests — 가상 벽 (기지범위 v2, 사용자 결정 2026-11-26 "코드가 해줘야 할거 같은데? 밖이랑 연결되어있어도 고를 수 있게",
// design-gapwall.md): the base area judgement's map closes a 1~2 tile gap between walls · fences · doors · lava (no more than 2 deep),
// so a fenced base with a broken fence tile is its own zone; a 3 tile gap, a long 1 wide corridor and a pillar in a cave stay open; the
// base design's maps (Build(a)) have no gaps; a range takes the gap that touches its zone.
using System;
using System.Collections.Generic;
using System.IO;

public static class BaseAreaGapTests
{
    public static void Run() { Gaps(); Shapes(); RangeTakes(); Text(); Wiring(); Natural(); Iterate(); Rooms(); MapVer(); Minor(); }

    static void Fill(AreaInput a, int x0, int y0, int x1, int y1, char c) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) a.Set(x, y, c); }
    static string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }

    // an open cave r 20 round (0,0) with a fence square ±5 round the base (0,0); open: the fence tiles made ground
    static AreaInput Fenced(int bx = 0, int by = 0, params (int x, int y)[] open)
    {
        var a = AreaInput.Blank("gap", bx, by, 20, '.');
        a.baseX = 0; a.baseY = 0;
        for (int i = -5; i <= 5; i++) { a.Set(i, -5, 'f'); a.Set(i, 5, 'f'); a.Set(-5, i, 'f'); a.Set(5, i, 'f'); }
        foreach (var t in open) a.Set(t.x, t.y, '.');
        return a;
    }
    static bool Apart(AreaMap m, int x0, int y0, int x1, int y1) { var z0 = m.ZoneAt(x0, y0); var z1 = m.ZoneAt(x1, y1); return z0 != null && z1 != null && z0 != z1; }

    static void Gaps()
    {
        // one tile out of the fence: the old map joins in and out; the gap map keeps the base's room apart, the tile a gap
        var one = Fenced(open: new[] { (5, 0) });
        var old1 = AIBaseAreaMap.Build(one); var gap1 = AIBaseAreaMap.Build(one, 2);
        Program.Check(!Apart(old1, 0, 0, 10, 0) && Apart(gap1, 0, 0, 10, 0) && gap1.Base != null && gap1.Base.Area == 81
                      && gap1.Gaps.Count == 1 && gap1.Gaps[0].tiles.Count == 1 && gap1.Gaps[0].tiles[0] == (5, 0) && gap1.Gaps[0].zones.Count == 2
                      && gap1.ZoneAt(5, 0) == null && !old1.GapsOn && gap1.GapsOn,
            $"BASEAREAGAP one: a fence with one tile out — old map one zone ({old1.ZoneAt(0, 0)?.Area}), gap map the room {gap1.Base?.Area} tiles apart from the cave, the tile (5,0) a gap of two zones");
        // two tiles: both closed
        var two = Fenced(open: new[] { (5, 0), (5, 1) });
        var gap2 = AIBaseAreaMap.Build(two, 2);
        Program.Check(Apart(gap2, 0, 0, 10, 0) && gap2.Gaps.Count == 1 && gap2.Gaps[0].tiles.Count == 2 && gap2.Base?.Area == 81,
            $"BASEAREAGAP two: a two tile gap is closed (both tiles one gap), the room apart ({gap2.Base?.Area})");
        // three tiles: open (a way in, not a gap)
        var three = Fenced(open: new[] { (5, -1), (5, 0), (5, 1) });
        var gap3 = AIBaseAreaMap.Build(three, 2);
        Program.Check(!Apart(gap3, 0, 0, 10, 0) && gap3.Gaps.Count == 0,
            $"BASEAREAGAP three: a three tile gap stays open — the room and the cave one zone, no gap ({gap3.Gaps.Count})");
        // a double fence (two thick) with a hole through both: a gap 2 deep is closed
        var dbl = Fenced(open: new[] { (5, 0) });
        for (int i = -6; i <= 6; i++) { dbl.Set(i, -6, 'f'); dbl.Set(i, 6, 'f'); dbl.Set(-6, i, 'f'); dbl.Set(6, i, 'f'); }
        dbl.Set(6, 0, '.');
        var gapD = AIBaseAreaMap.Build(dbl, 2);
        Program.Check(Apart(gapD, 0, 0, 10, 0) && gapD.Gaps.Count == 1 && gapD.Gaps[0].tiles.Count == 2,
            $"BASEAREAGAP deep: a hole through a two thick fence (2 deep) is one gap of 2 tiles ({(gapD.Gaps.Count > 0 ? gapD.Gaps[0].tiles.Count : 0)})");
        // the base point on the gap: that gap stays open (the scan's start keeps a zone)
        var onGap = Fenced(open: new[] { (5, 0) }); onGap.baseX = 5; onGap.baseY = 0;
        var gapB = AIBaseAreaMap.Build(onGap, 2);
        Program.Check(gapB.Gaps.Count == 0 && gapB.Base != null && !Apart(gapB, 0, 0, 10, 0),
            "BASEAREAGAP base: the base point on the gap tile — that gap is left open, the base point's zone there");
        // a closed room: nothing changes
        var closed = Fenced();
        var oc = AIBaseAreaMap.Build(closed); var gc = AIBaseAreaMap.Build(closed, 2);
        Program.Check(AIBaseAreaMap.GapTiles(closed).Count == 0 && gc.Gaps.Count == 0 && oc.Zones.Count == gc.Zones.Count && oc.Base.Area == gc.Base.Area,
            $"BASEAREAGAP closed: a closed fence room — no gap, the same zones ({oc.Zones.Count}/{gc.Zones.Count})");
    }

    static void Shapes()
    {
        // a 1 wide corridor 7 long between two caves: a corridor, not a gap (deeper than 2) — the caves stay one zone
        var cor = AreaInput.Blank("gap", 0, 0, 20, '#');
        Fill(cor, -15, -5, -5, 5, '.'); Fill(cor, 5, -5, 15, 5, '.'); Fill(cor, -4, 0, 4, 0, '.');
        cor.baseX = -10; cor.baseY = 0;
        var mc = AIBaseAreaMap.Build(cor, 2);
        Program.Check(AIBaseAreaMap.GapTiles(cor).Count == 0 && !Apart(mc, -10, 0, 10, 0),
            $"BASEAREAGAP corridor: a 1 wide corridor 9 long is no gap ({AIBaseAreaMap.GapTiles(cor).Count}) — the two caves one zone");
        // a pillar (one wall tile) in an open cave: no gap round it
        var pil = AreaInput.Blank("gap", 0, 0, 20, '.'); pil.Set(3, 3, '#');
        Program.Check(AIBaseAreaMap.GapTiles(pil).Count == 0, "BASEAREAGAP pillar: one wall tile in an open cave makes no gap");
        // two pillars 2 apart in an open cave: the tiles between are narrow across x but open along y both ways (depth 1 ≤ 2) — a gap, yet
        // the cave goes round it: the zones stay one (a gap only cuts where walls carry on)
        var two = AreaInput.Blank("gap", 0, 0, 20, '.'); two.Set(2, 3, '#'); two.Set(5, 3, '#');
        var m2 = AIBaseAreaMap.Build(two, 2);
        Program.Check(m2.Zones.Count == 1, $"BASEAREAGAP pillars: two pillars 2 apart in a cave — the cave stays one zone ({m2.Zones.Count})");
        Program.Check(AIBaseAreaMap.GapTiles(two).Count == 0, "BASEAREAGAP cut only: the tiles between two pillars cut nothing (the cave goes round) — no gap kept");
        // a small shed (3×3 inside) with a hole: the inside is under GapSideMin — no cut (a niche, a farm row stay open)
        var shed = AreaInput.Blank("gap", 0, 0, 20, '.'); shed.baseX = 10; shed.baseY = 10;
        for (int i = -2; i <= 2; i++) { shed.Set(i, -2, 'f'); shed.Set(i, 2, 'f'); shed.Set(-2, i, 'f'); shed.Set(2, i, 'f'); }
        shed.Set(2, 0, '.');
        var shedM = AIBaseAreaMap.Build(shed, 2);
        Program.Check(AIBaseAreaMap.GapTiles(shed).Count == 1 && AIBaseAreaMap.GapSideMin == 4 && Apart(shedM, 0, 0, 5, 0) && shedM.ZoneAt(0, 0).Area == 9,
            "BASEAREAGAP small side (검수 중요 2): a 9 tile shed with a hole in its fence — the hole is closed (GapSideMin 4), the shed its own zone");
        // a 3 tile niche behind a fence hole is no room: the hole stays open
        var niche = AreaInput.Blank("gap", 0, 0, 20, '.'); niche.baseX = 10; niche.baseY = 10;
        for (int i = -5; i <= 5; i++) niche.Set(i, 0, 'f');            // a fence line y=0 with a hole at (0,0) …
        niche.Set(0, 0, '.');
        for (int i = -2; i <= 2; i++) niche.Set(i, 2, 'f');            // … behind it a 3×1 niche (x -1..1, y 1)
        niche.Set(-2, 1, 'f'); niche.Set(2, 1, 'f');
        Program.Check(AIBaseAreaMap.GapTiles(niche).Count == 0, "BASEAREAGAP niche: a 3 tile niche behind a fence hole is under GapSideMin 4 — the hole stays open");
        // water and objects are open (no gap end): a fence with water in the hole is still a 1 tile gap; an object beside the hole is no end
        var wat = Fenced(open: new[] { (5, 0) }); wat.Set(5, 0, '~');
        Program.Check(AIBaseAreaMap.GapTiles(wat).Count == 1 && Apart(AIBaseAreaMap.Build(wat, 2), 0, 0, 10, 0),
            "BASEAREAGAP water: water in the fence's hole is a gap like ground");
        var obj = Fenced(open: new[] { (5, 0), (5, 1), (5, -1) }); obj.Set(5, 1, 'O');
        Program.Check(AIBaseAreaMap.GapTiles(obj).Count == 0, "BASEAREAGAP object: an object tile is open (no gap end) — a 3 tile hole with an object in it stays open");
    }

    static void RangeTakes()
    {
        var one = Fenced(open: new[] { (5, 0) });
        var m = AIBaseAreaMap.Build(one, 2);
        var r = AIBaseAreaRules.Range(m, new[] { m.Base.id });
        Program.Check(r.Inside.Contains((5, 0)) && r.Inside.Contains((0, 0)) && !r.Inside.Contains((6, 0)) && !r.Inside.Contains((10, 0)) && r.Inside.Count == 82,
            $"BASEAREAGAP range: the base's room chosen — the range is the room and its gap tile (82 = {r.Inside.Count}), not the cave past it");
        var outZ = m.ZoneAt(10, 0);
        var ro = AIBaseAreaRules.Range(m, new[] { outZ.id });
        Program.Check(ro.Inside.Contains((5, 0)) && !ro.Inside.Contains((0, 0)),
            "BASEAREAGAP range out: the cave chosen — the gap goes with it (it touches the cave too), not the room");
    }

    static void Text()
    {
        var one = Fenced(open: new[] { (5, 0) });
        string tg = AIBaseAreaMap.MapText(AIBaseAreaMap.Build(one, 2)), to = AIBaseAreaMap.MapText(AIBaseAreaMap.Build(one));
        Program.Check(tg.Contains(AIBaseAreaMap.GapLegend) && tg.Contains("가상 벽 1칸→") && !to.Contains("가상 벽") && tg.Contains("|"),
            "BASEAREAGAP text: the gap map's text has the legend line, '가상 벽 1칸→' on the zones and '|' in the grid; the old map's none");
        Program.Check(AIBaseAreaMap.PromptRev == 7 && !AIBaseAreaMap.Brief(41, null).Contains("가상 벽"),
            "BASEAREAGAP rev: the brief has no gap words (rev 6: the enclosure's legend, 7: the core room always the base) — the gap is told by the legend only");
    }

    static void Wiring()
    {
        string area = Src("AIBaseArea.cs"), read = Src("AIBaseAreaRead.cs"), plan = Src("Core/AIBasePlanMap.cs"), dig = Src("Core/AIBaseDigRules.cs"), judge = Src("AIBasePlan.Judge.cs");
        Program.Check(area.Contains("int ver = AIBaseAreaMap.VerOf(rec);") && area.Contains("AIBaseAreaMap.Build(a, ver), \"\")") && area.Contains("var m = AIBaseAreaMap.Build(a, AIBaseAreaMap.MapVer);")
                      && area.Contains("var wrec = Live(Main); int ver = wrec == null ? AIBaseAreaMap.MapVer : AIBaseAreaMap.VerOf(wrec);") && area.Contains("_watchBuild = Task.Run(() => AIBaseAreaMap.Build(a, ver));")
                      && read.Contains("var m = AIBaseAreaMap.Build(a, AIBaseAreaMap.MapVer);") && read.Contains("AIPlacedWallBook.Ledger(a.world)") && read.Contains("a.placedWalls.Add((w.X, w.Y))")
                      && !area.Contains("AIBaseAreaMap.Build(a)") && !read.Contains("AIBaseAreaMap.Build(a)"),
            "BASEAREAGAP wiring: the judge's and the dump's maps have gaps (and the enclosure: map version 3); the saved map and the watch's map as the record's map_ver (검수 중요 4); the read gives the placed walls (중요 1)");
        Program.Check(plan.Contains("AIBaseAreaMap.Build(a);") && dig.Contains("AIBaseAreaMap.Build(a)?.Base") && judge.Contains("AIBaseAreaMap.Build(a).BaseZone"),
            "BASEAREAGAP plan: the base design's maps (plan window, dig rules, the S1 base zone check) stay without gaps");
        Program.Check(AIBaseAreaMap.GapsFor(2) && AIBaseAreaMap.GapsFor(3) && !AIBaseAreaMap.GapsFor(1) && !AIBaseAreaMap.GapsFor(AIBaseAreaMap.VerOf(null)) && AIBaseAreaMap.MapVer == 3 && AIBaseAreaMap.EncloseFor(3) && !AIBaseAreaMap.EncloseFor(2) && AIBaseAreaMap.VerOf(null) == 1,
            "BASEAREAGAP map ver: map_ver 2 and 3 have gaps, 3 the enclosure too, 1 (and no record) neither");
    }

    // 검수 중요 1 (HEAD 결정): a gap needs a person's end (B · f · D, or a '#' of the placed-wall ledger) — a natural neck is not cut
    static AreaInput Neck()
    {
        var a = AreaInput.Blank("gap", 0, 0, 20, '#');
        Fill(a, -15, -5, -1, 5, '.'); Fill(a, 1, -5, 15, 5, '.'); a.Set(0, 0, '.'); a.Set(0, 1, '.');   // two caves, a 2 tall neck at x=0
        a.baseX = -10; a.baseY = 0;
        return a;
    }
    static int Ix(AreaInput a, int x, int y) => (y - a.loY) * a.n + (x - a.loX);

    static void Natural()
    {
        // a narrow cave (5 tall, natural walls) with a natural stone in the middle: wall, 2, stone, 2, wall — not cut any more
        var st = AreaInput.Blank("gap", 0, 0, 20, '#'); Fill(st, -15, -2, 15, 2, '.'); st.Set(0, 0, '#'); st.baseX = -10; st.baseY = 0;
        var mst = AIBaseAreaMap.Build(st, 2);
        Program.Check(AIBaseAreaMap.GapTiles(st).Count == 0 && !Apart(mst, -10, 0, 10, 0),
            $"BASEAREAGAP natural stone (검수 중요 1): a stone in a 5 tall natural cave cuts nothing ({AIBaseAreaMap.GapTiles(st).Count} gap tiles)");
        var nat = Neck();
        Program.Check(AIBaseAreaMap.GapTiles(nat).Count == 0 && !Apart(AIBaseAreaMap.Build(nat, 2), -10, 0, 10, 0),
            "BASEAREAGAP natural neck: a 2 tile neck between natural walls is left open — the two caves one zone");
        var placed = Neck(); placed.placedWalls.Add((0, 2));
        var mp = AIBaseAreaMap.Build(placed, 2);
        Program.Check(AIBaseAreaMap.GapTiles(placed).Count == 2 && Apart(mp, -10, 0, 10, 0),
            "BASEAREAGAP placed end: the neck's top '#' in the placed-wall ledger — a person's end, the 2 tiles closed, the caves apart");
        var made = Neck(); made.Set(0, -1, 'B');
        Program.Check(AIBaseAreaMap.GapTiles(made).Count == 2 && Apart(AIBaseAreaMap.Build(made, 2), -10, 0, 10, 0),
            "BASEAREAGAP made end: a made wall (B) at one end — the neck is a gap");
        // the ledger's walls go with the input: the file and the hash (none: as before)
        var back = AreaInput.TryRead(AreaInput.Write(placed), out var rb, out _) ? rb : null;
        Program.Check(back != null && back.placedWalls.Contains((0, 2)) && AIBaseAreaMap.MapHash(back) == AIBaseAreaMap.MapHash(placed)
                      && AIBaseAreaMap.MapHash(placed) != AIBaseAreaMap.MapHash(Neck()) && !AreaInput.Write(Neck()).Contains("placed_walls"),
            "BASEAREAGAP placed file: placed_walls written and read back, in the hash; an input with none written and hashed as before");
    }

    // 검수 중요 2: the filter runs until nothing changes, one failing group a round (the one inside the base before the door)
    static void Iterate()
    {
        // a fenced base (81) with its door (5,0) on a 3 tile vestibule (x 4, y -1..1) behind an inner fence (x 3) with a hole (3,0)
        var v = Fenced(open: new[] { (5, 0) });
        for (int y = -2; y <= 2; y++) v.Set(3, y, 'f');
        v.Set(4, -2, 'f'); v.Set(4, 2, 'f'); v.Set(3, 0, '.');
        var g = AIBaseAreaMap.GapTiles(v); var mv = AIBaseAreaMap.Build(v, 2);
        Program.Check(g.Contains(Ix(v, 5, 0)) && !g.Contains(Ix(v, 3, 0)) && Apart(mv, 0, 0, 10, 0) && mv.ZoneAt(0, 0) == mv.ZoneAt(4, 0),
            "BASEAREAGAP iterate: the vestibule's inner hole is opened first (it joins two rooms of the base), the door to the cave stays a gap — the base apart");
        // 검수 중요 2 실패 상황 3 (d′): a 12 tile room walled off beside the door inside the base — the door stays a gap, the base no wide zone
        var d = Fenced(open: new[] { (5, 0) });
        for (int y = -4; y <= 2; y++) d.Set(2, y, 'f');
        d.Set(3, 2, 'f'); d.Set(4, 2, 'f'); d.Set(2, -2, '.');
        var gd = AIBaseAreaMap.GapTiles(d); var md = AIBaseAreaMap.Build(d, 2);
        Program.Check(gd.Contains(Ix(d, 5, 0)) && gd.Contains(Ix(d, 2, -2)) && Apart(md, 0, 0, 10, 0) && Apart(md, 0, 0, 4, 0) && md.ZoneAt(4, 0)?.Area == 12 && md.Base != null && !md.Base.Wide && !md.Base.edge,
            $"BASEAREAGAP d′: a 12 tile room walled off beside the door — the door stays a gap, the base's zone not wide ({md.Base?.Area} tiles): no hole to the cave told [{gd.Contains(Ix(d, 5, 0))} {gd.Contains(Ix(d, 2, -2))} {Apart(md, 0, 0, 10, 0)} {Apart(md, 0, 0, 4, 0)} {md.ZoneAt(4, 0)?.Area} {md.Base?.Wide} {md.Base?.edge}]");
    }

    // 검수 중요 3: rooms joined by 1 tile ways (no door) are zones apart, every one named; a range of all takes the ways
    static void Rooms()
    {
        var a = AreaInput.Blank("gap", 0, 0, 20, '.');
        for (int x = -9; x <= 9; x++) { a.Set(x, -3, 'f'); a.Set(x, 3, 'f'); }
        for (int y = -3; y <= 3; y++) { a.Set(-9, y, 'f'); a.Set(9, y, 'f'); a.Set(-3, y, 'f'); a.Set(3, y, 'f'); }
        a.Set(-3, 0, '.'); a.Set(3, 0, '.');
        var m = AIBaseAreaMap.Build(a, 2);
        var ids = new[] { m.ZoneAt(-6, 0)?.id, m.ZoneAt(0, 0)?.id, m.ZoneAt(6, 0)?.id };
        bool named = Array.TrueForAll(ids, i => i != null && i != "*");
        var r = named ? AIBaseAreaRules.Range(m, ids) : null;
        Program.Check(named && ids[0] != ids[1] && ids[1] != ids[2] && m.Gaps.Count == 2 && r != null && r.Inside.Contains((-3, 0)) && r.Inside.Contains((3, 0)) && r.Inside.Count == 77,
            $"BASEAREAGAP rooms: three rooms joined by 1 tile ways — three named zones ({string.Join(",", ids)}), two gaps; the three chosen take both ways (77 = {r?.Inside.Count})");
        Program.Check(AIBaseAreaMap.GapLegend.Contains("기지 안 방 사이 통로나 부서진 울타리일 수 있다") && !AIBaseAreaMap.GapLegend.Contains("구역을 나눔)"),
            "BASEAREAGAP legend (검수 중요 3): the line says a gap may be a way between the base's rooms or a broken fence");
    }

    // 검수 중요 4: the record says its map (map_ver); a file without it is 1; the tools score each side on its own map
    static void MapVer()
    {
        var one = Fenced(open: new[] { (5, 0) });
        var mg = AIBaseAreaMap.Build(one, 2); var mo = AIBaseAreaMap.Build(one);
        var rg = AIBaseAreaRules.Record(mg, AIBaseAreaRules.Range(mg, new[] { mg.Base.id }), null, "claude", "", 1);
        var ro = AIBaseAreaRules.Record(mo, AIBaseAreaRules.Range(mo, new[] { mo.Base.id }), null, "claude", "", 1);
        var set = new AIBaseAreaSet(); set.Put(rg);
        string txt = set.Write();
        var back = AIBaseAreaSet.TryRead(txt, out var s2) ? s2.Find(rg.Id) : null;
        var set1 = new AIBaseAreaSet(); set1.Put(ro); string t1 = set1.Write();
        var back1 = AIBaseAreaSet.TryRead(t1, out var s3) ? s3.Find(ro.Id) : null;
        Program.Check(rg.MapVer == 2 && ro.MapVer == 1 && txt.Contains("\"map_ver\":2") && !t1.Contains("map_ver") && back?.MapVer == 2 && back1?.MapVer == 1
                      && AIBaseAreaMap.GapsFor(AIBaseAreaMap.VerOf(back)) && !AIBaseAreaMap.GapsFor(AIBaseAreaMap.VerOf(back1)),
            "BASEAREAGAP record map_ver: a gap map's record writes map_ver 2 and reads it back; a no-gap record (and every file of before) is 1 — its map rebuilt without gaps");
        // the score tool: the answers' map by meta.json's map_ver, the truth's by its own (absent 1) — zones taken by tiles across maps
        string dir = Path.Combine(Path.GetTempPath(), "basearea-gap-score-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(dir);
        try
        {
            string inp = Path.Combine(dir, "area-input.json"); File.WriteAllText(inp, AreaInput.Write(one));
            File.WriteAllText(Path.Combine(dir, "meta.json"), "{\"map_ver\":2}");
            File.WriteAllText(Path.Combine(dir, "truth.json"), "{\"v\":1,\"base\":[\"" + mo.Base.id + "\"]}");
            string raw = "{\\\"base\\\":[\\\"" + mg.Base.id + "\\\"],\\\"unsure\\\":[],\\\"why\\\":\\\"x\\\"}";
            File.WriteAllText(Path.Combine(dir, "answers.jsonl"), "{\"case\":\"c\",\"member\":\"claude\",\"rep\":1,\"status\":200,\"raw\":\"" + raw + "\"}\n");
            string outF = Path.Combine(dir, "score.json");
            BaseAreaTool.Score(inp, Path.Combine(dir, "answers.jsonl"), Path.Combine(dir, "truth.json"), outF);
            string sc = File.ReadAllText(outF);
            Program.Check(BaseAreaTool.MetaMapVer(Path.Combine(dir, "meta.json")) == 2 && BaseAreaTool.MetaMapVer(Path.Combine(dir, "none.json")) == 1
                          && sc.Contains("\"map_ver\":2") && sc.Contains("truth on map_ver 1, answers on map_ver 2") && sc.Contains("\"ok\":true"),
                "BASEAREAGAP score: answers scored on meta.json's map (map_ver 2), the old truth on its own map (1) — its zones taken by tiles, said in the note");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // 검수 사소 1 · 3 · 4 · 8
    static void Minor()
    {
        var w = new WatchVerdict { Rejudge = true }; w.Cases.Add("p"); w.Cases.Add("a");
        var w2 = new WatchVerdict { Rejudge = true }; w2.Cases.Add("p"); w2.Cases.Add("b");
        Program.Check(AIBaseAreaWatch.PqLimited(w, 1000, 1000 + 60) && !AIBaseAreaWatch.PqLimited(w2, 1000, 1000 + 60),
            "BASEAREAGAP pq limit (검수 사소 1): p with a (told only) is still limited to once an hour; p with b (judged again) is not");
        var one = Fenced(open: new[] { (5, 0) }); var m = AIBaseAreaMap.Build(one, 2);
        Program.Check(m.IsGap(5, 0) && !m.IsGap(0, 0) && !AIBaseAreaMap.Build(one).IsGap(5, 0),
            "BASEAREAGAP is gap (검수 사소 3): the map says a tile is a gap (the stand-here command tells it)");
        string area = Src("AIBaseArea.cs"), map = Src("Core/AIBaseAreaMap.cs");
        Program.Check(area.Contains("m.IsGap(h.x, h.y)") && area.Contains("가상 벽(벽·울타리 사이 틈) 칸"), "BASEAREAGAP stand on gap: '여기 넣기/빼기' on a gap tile says so");
        Program.Check(map.Contains("un * 2 > tiles ? '?' : hasGap ? '|'"), "BASEAREAGAP grid (검수 사소 4): a cell mostly unseen reads '?' before '|'");
        // 사소 8: no 'changed' question against a record of an older map (the code changed, not the world)
        var mo = AIBaseAreaMap.Build(one);
        var prevOld = AIBaseAreaRules.Record(mo, AIBaseAreaRules.Range(mo, new[] { mo.Base.id }), null, "claude", "", 1);
        var v = AIBaseAreaRules.Check(m, "{\"base\":[\"" + m.Base.id + "\"],\"unsure\":[],\"why\":\"x\"}");
        var range = AIBaseAreaRules.Range(m, v.Base);
        var picksOld = AIBaseAreaAsk.Strange(m, v, range, prevOld);
        var prevNew = AIBaseAreaRules.Record(m, AIBaseAreaRules.Range(m, new[] { m.ZoneAt(10, 0).id }), null, "claude", "", 1);
        var picksNew = AIBaseAreaAsk.Strange(m, v, range, prevNew);
        Program.Check(!picksOld.Exists(p => p.Why == "changed") && picksNew.Exists(p => p.Why == "changed"),
            "BASEAREAGAP changed (검수 사소 8): a much smaller range against a no-gap record asks nothing; against a gap record of this map it asks");
    }
}
