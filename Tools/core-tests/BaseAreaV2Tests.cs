// BaseAreaV2Tests — 기지범위 v2 (2026-11-26, design-v2.md; 사용자 결정 "기지점은 기지 스캔을 시작하는 위치다", "끝없이 넓어서 이번같은
// 일이 생기면 호스트에게 오류 메세지를 알려", "어차피 20칸 해놔도 20칸 이상으로 넓으면 추가스캔 하지?"): the base range judgement reads
// from 20 and widens by steps up to 128; the base point's zone is never put in by the code (no stand-in of it either); an empty answer
// is an answer (the disk of 20, for every 'inside the base' test and the base design too); an endless zone chosen is told to the host
// ('기지 범위 오류:'); the load waits for the window in the Start circles, then 60 s a step, then the disk (the read masks the rest
// '?'); a partial record and an empty one are judged again when the unseen is seen / the disk fills up; a rev 4 llm record is judged
// once more; rev 5 of the judge's words.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class BaseAreaV2Tests
{
    /// <summary>
    /// The old (rev 4, aca26db7) stand-in range — the base point's zone and the person's zones a door joins to it — kept HERE only, so the
    /// S1 · S4 tests that took it as a made-up range to work on (Record, the moat, the rails' HumanNoRail, the score tool's column) still
    /// have one. The game no longer has it (기지범위 v2: AIBaseAreaRules.Fallback is gone — V2 'no Fallback' checks that).
    /// </summary>
    public static AreaRange OldFallback(AreaMap m, out string why)
    {
        why = "";
        float rr = AIBaseAreaRules.RadiusRule;
        var bz = m?.Base;
        if (bz == null) { why = $"기지 지점이 구역 안이 아님(벽·문·로드 안 됨) — 범위 없음, 반경 {rr:F0} 규칙"; return null; }
        if (bz.Wide) { why = $"기지 지점 구역 {bz.id}가 넓음({bz.Area}칸) — 구역 범위를 쓰지 않음, 반경 {rr:F0} 규칙"; return null; }
        if (bz.edge) { why = $"기지 지점 구역 {bz.id}가 창 끝에 닿음({bz.Area}칸) — 구역 범위를 쓰지 않음, 반경 {rr:F0} 규칙"; return null; }
        var ids = new List<string> { bz.id };
        var by = new List<string>(); var wide = new List<string>();
        foreach (int zi in bz.byDoor)
        {
            var z = m.Zones[zi];
            if (!z.HumanNoRail) continue;
            if (z.Wide || z.edge) { wide.Add($"{z.id} {z.Area}칸" + (z.edge ? " 창 끝" : "")); continue; }
            if (!ids.Contains(z.id)) { ids.Add(z.id); by.Add(z.id); }
        }
        why = $"임시 범위: 기지 지점 구역 {bz.id}" + (by.Count > 0 ? $" + 문으로 이어진 사람 흔적 구역 {string.Join(",", by)}" : "")
            + (wide.Count > 0 ? $" (넓거나 창 끝이라 뺀 사람 흔적 구역 {string.Join(", ", wide)})" : "");
        var r = AIBaseAreaRules.Range(m, ids, "fallback");
        r.Why = why;
        return r;
    }

    public static void Run() { Steps(); Load(); Mask(); Answers(); Disk(); StandIn(); Endless(); AskWiderSteps(); Prompt(); Watch(); FirstWhy(); Record(); OtherKinds(); Tools(); Game(); }

    static string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }
    static void Fill(AreaInput a, int x0, int y0, int x1, int y1, char c) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) a.Set(x, y, c); }
    static void Obj(AreaInput a, string id, string kind, int x, int y) { var o = new AreaObject { id = id, kind = kind }; o.tiles.Add((x, y)); a.objects.Add(o); a.Set(x, y, 'O'); }

    // a flow on a fake clock (as BaseAreaFlowTests' W)
    sealed class W
    {
        public readonly JudgeFlow F = new JudgeFlow();
        public readonly List<string> L = new List<string>();
        public long Now = 10_000_000;
        public IList<LoadCircle> C;
        public W(IList<LoadCircle> c) { C = c; F.Log = s => L.Add(s); }
        public JudgeDo Tick() => F.Tick(Now, () => C);
        public JudgeDo Until(long maxMs, long step = 1000) { for (long t = 0; t <= maxMs; t += step) { var d = Tick(); if (d.Act != JudgeAct.None) return d; Now += step; } return JudgeDo.Nothing; }
        public bool Logged(string part) => L.Exists(s => s.Contains(part));
    }
    static List<LoadCircle> Circle(int x, int y, float keep, float start, float imm) => new List<LoadCircle> { new LoadCircle(x, y, keep, start, imm) };

    // a closed room (7×7) round the base in rock, a chest in it, window r
    static AreaInput Room(int r, int bx = 0, int by = 0)
    {
        var a = AreaInput.Blank("w", bx, by, r);
        Fill(a, bx - 3, by - 3, bx + 3, by + 3, '.');
        Obj(a, "InventoryChest", "chest", bx + 2, by + 2);
        return a;
    }
    // an open cave (everything ground) round the base, a chest at (2,2): the base point's zone reaches the window's edge
    static AreaInput Cave(int r) { var a = AreaInput.Blank("w", 0, 0, r, '.'); Obj(a, "InventoryChest", "chest", 2, 2); return a; }

    // ------------------------------------------------------------------ 2-1 steps

    static void Steps()
    {
        var k = AIBaseAreaFlow.BaseArea();
        Program.Check(k.Staged && k.NextR(20) == 40 && k.NextR(40) == 64 && k.NextR(64) == 96 && k.NextR(96) == 128 && k.NextR(128) == 0 && k.MaxR == 128 && k.Radius == 20,
            "BASEAREAV2 steps: base_area reads 20 → 40 → 64 → 96 → 128 → none");
        var w = new W(Circle(0, 0, 300f, 250f, 200f));
        w.F.Register(k);
        w.F.Trigger(k, "base", 0, 0, JudgeWhy.First, w.Now, 0);
        var rs = new List<int>(); bool waitReset = true;
        for (int i = 0; i < 6; i++)
        {
            var d = w.Until(30_000);
            if (d.Act != JudgeAct.Read) break;
            rs.Add(d.Job.R);
            var a = Cave(d.Job.R); for (int x = 10; x <= 120; x += 10) Obj(a, "InventoryChest", "chest", x, 0);   // 지도 판 3: a trail of chests to the edge (a linked trace near it widens)
            w.F.MapRead(d.Job, AIBaseAreaFlow.MapOf(a, AIBaseAreaMap.Build(a, AIBaseAreaMap.MapVer)), w.Now);
            if (d.Job.R < 128) waitReset &= d.Job.WaitSince == -1 && d.Job.R == k.NextR(rs[rs.Count - 1]);
            if (d.Job.State == JudgeState.Ready) break;
        }
        var s = w.Tick();
        Program.Check(string.Join(",", rs) == "20,40,64,96,128" && waitReset && s.Act == JudgeAct.Send && s.Send.R == 128 && w.Logged("needs_wider → r=40") && w.Logged("needs_wider → r=128"),
            $"BASEAREAV2 steps (M8; 지도 판 3): a trail of linked chests to the edge widens step by step, the load waited for again each step (WaitSince reset), sent at 128 — reads [{string.Join(",", rs)}]");
        // a closed room is judged at the first step
        var w2 = new W(Circle(0, 0, 300f, 250f, 200f)); w2.F.Register(k);
        w2.F.Trigger(k, "base", 0, 0, JudgeWhy.First, w2.Now, 0);
        var d2 = w2.Until(30_000); var room = Room(20);
        w2.F.MapRead(d2.Job, AIBaseAreaFlow.MapOf(room, AIBaseAreaMap.Build(room)), w2.Now);
        var s2 = w2.Tick();
        Program.Check(d2.Job.R == 20 && s2.Act == JudgeAct.Send && s2.Send.R == 20, "BASEAREAV2 steps: a closed room (7×7) is judged at r=20");
        // one more after a judgement starts from 20 again (the r is not carried on)
        var w3 = new W(Circle(0, 0, 300f, 250f, 200f)); w3.F.Register(k);
        w3.F.Trigger(k, "base", 0, 0, JudgeWhy.Test, w3.Now, 128);
        var d3 = w3.Until(30_000); var c3 = Cave(128); var m3 = AIBaseAreaMap.Build(c3);
        w3.F.MapRead(d3.Job, AIBaseAreaFlow.MapOf(c3, m3), w3.Now);
        var s3 = w3.Tick();
        w3.F.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, w3.Now);   // joined: once more after it
        w3.F.Replied(s3.Send, JudgeReply.Of(200, "{\"ok\":true,\"member\":\"claude\",\"kind\":\"base_area\",\"base\":{\"id\":\"base\",\"x\":0,\"y\":0},\"map_hash\":" + ExpJson.S(s3.Send.MapHash) + ",\"prompt_rev\":7,\"raw\":\"{\\\"base\\\":[]}\",\"error\":null}"), w3.Now);
        var acc = w3.Tick();
        var again = w3.F.Jobs.Count == 1 ? w3.F.Jobs[0] : null;
        Program.Check(d3.Job.R == 128 && acc.Act == JudgeAct.Accept && again != null && again.R == 20,
            $"BASEAREAV2 steps (M8): the 'once more' after a judgement at 128 starts again from 20 (r {again?.R})");
    }

    // ------------------------------------------------------------------ 2-2 load

    static void Load()
    {
        // DiskAllIn: a circle smaller than the disk never answers for it (DiskIn did, with the base tile)
        var small = Circle(0, 0, 30f, 25f, 15f);
        Program.Check(AILoadArea.DiskIn(small, 0, 0, 20f, LoadRing.Immediate) && !AILoadArea.DiskAllIn(small, 0, 0, 20, LoadRing.Immediate) && AILoadArea.DiskAllIn(small, 0, 0, 20, LoadRing.Start)
                      && AILoadArea.DiskAllIn(new List<LoadCircle> { new LoadCircle(-10, 0, 30, 25, 15), new LoadCircle(10, 0, 30, 25, 15) }, 0, 0, 20, LoadRing.Immediate) == false
                      && AILoadArea.DiskAllIn(new List<LoadCircle> { new LoadCircle(-8, 0, 30, 25, 22), new LoadCircle(8, 0, 30, 25, 22) }, 0, 0, 20, LoadRing.Immediate),
            "BASEAREAV2 load: DiskAllIn — every tile of the disk of 20 in the union (a circle of 15 does not hold it though it holds the base tile; two circles of 22 side by side do)");
        var k = AIBaseAreaFlow.BaseArea();
        // the window r=40 not in the Start circle (25): waits 60 s, then the disk (Immediate 22) is enough
        var w = new W(Circle(0, 0, 30f, 25f, 22f)); w.F.Register(k);
        w.F.Trigger(k, "base", 0, 0, JudgeWhy.Test, w.Now, 40);
        var early = w.Until(55_000);
        var d = w.Until(20_000);
        Program.Check(early.Act == JudgeAct.None && d.Act == JudgeAct.Read && d.Job.R == 40 && w.Logged("(disk: the window not whole after"),
            "BASEAREAV2 load (2-2 3): a window past the Start circles waits 60 s, then the disk of 20 in the Immediate circles is enough (logged)");
        // the disk not in either: waits on (and says so after 5 min)
        var w2 = new W(Circle(0, 0, 30f, 25f, 15f)); w2.F.Register(k);
        w2.F.Trigger(k, "base", 0, 0, JudgeWhy.Test, w2.Now, 40);
        var none = w2.Until(6 * 60_000, 5000);
        Program.Check(none.Act == JudgeAct.None && w2.Logged("held=false since") && w2.Logged(" disk"), "BASEAREAV2 load: the disk not loaded either — no read (the 5-minute line says disk)");
        // the window whole in the Start circles: read at once (3 s hold), no 60 s
        var w3 = new W(Circle(0, 0, 300f, 250f, 10f)); w3.F.Register(k);
        w3.F.Trigger(k, "base", 0, 0, JudgeWhy.Test, w3.Now, 40);
        var d3 = w3.Until(10_000);
        Program.Check(d3.Act == JudgeAct.Read && !w3.Logged("(disk:"), "BASEAREAV2 load: the window in the Start circles (the Immediate ring small) → read after the 3 s hold");
        // the base design's kinds wait as before (the window in the Immediate circles; no disk)
        var plan = AIBasePlanFlow.BasePlan;
        Program.Check(!plan.Staged && plan.NextR(64) == 96 && plan.NextR(96) == 0 && plan.MaxR == 96, "BASEAREAV2 load: base_plan stays 64 → 96 (not staged)");
    }

    // ------------------------------------------------------------------ 2-2 1 the mask

    static void Mask()
    {
        var a = AreaInput.Blank("w", 0, 0, 10, '.');
        Obj(a, "InventoryChest", "chest", 1, 0); Obj(a, "InventoryChest", "chest", 8, 0);
        a.tilesets[AreaInput.TileKey(9, 9)] = "Dirt"; a.Set(9, 9, '#');
        int n = AIBaseAreaScan.MaskUnloaded(a, Circle(0, 0, 10f, 5f, 3f));
        int q = 0; foreach (var r in a.rows) foreach (char c in r) if (c == '?') q++;
        Program.Check(n > 0 && q == n && a.unloaded == n && a.At(8, 0) == '?' && a.At(1, 0) == 'O' && a.objects.Count == 1 && a.objects[0].tiles[0] == (1, 0) && !a.tilesets.ContainsKey(AreaInput.TileKey(9, 9))
                      && AIBaseAreaScan.MaskUnloaded(Room(10), null) == 0,
            $"BASEAREAV2 mask (B2): tiles past every Start circle are '?' ({n}), their objects and tilesets dropped (a far chest is not 'no objects'); no circles: nothing");
        var m = AIBaseAreaMap.Build(a);
        Program.Check(m.Base.unloadedEdge && AIBaseAreaMap.ZoneLine(m, m.Base).Contains("아직 못 본 칸에 닿음"), "BASEAREAV2 mask: a zone next to a '?' says '아직 못 본 칸에 닿음(더 이어질 수 있음)'");
    }

    // ------------------------------------------------------------------ 3장 · 5장 answers

    static void Answers()
    {
        var a = Room(20); Fill(a, 6, -1, 9, 1, '.'); Obj(a, "WoodenWorkBench", "station", 8, 0);   // a second room B east, through a wall
        a.Set(5, 0, '#'); a.Set(4, 0, '#');
        var m = AIBaseAreaMap.Build(a); var A = m.Base; var B = m.ZoneAt(8, 0);
        var e = AIBaseAreaRules.Check(m, "{\"base\":[],\"why\":\"아직 기지 아님\"}");
        var b = AIBaseAreaRules.Check(m, "{\"base\":[\"" + B.id + "\"]}");
        var u = AIBaseAreaRules.Check(m, "{\"base\":[\"ZZ\"]}");
        Program.Check(e.Ok && e.Empty && e.Base.Count == 0 && AIBaseAreaRules.Decide(e, 1, false) == AIBaseAreaRules.Next.Accept
                      && b.Ok && b.Base.SequenceEqual(new[] { B.id }) && !b.AddedBase && !b.Warnings.Exists(x => x.Contains("빠져"))
                      && !u.Ok && u.Error.Contains("ZZ"),
            "BASEAREAV2 answers (3장 · 5장): base [] is an answer (Empty, accepted); the base point's zone left out stays out (nothing put back, no warning); only unknown ids fail");
        Program.Check(typeof(AIBaseAreaRules).GetMethod("Fallback") == null, "BASEAREAV2 answers: the base point's zone stand-in (AIBaseAreaRules.Fallback) is gone");
        // the host's drop of the base point's zone takes it out (ApplyPins · Dropped)
        var range = AIBaseAreaRules.Range(m, new[] { A.id, B.id });
        var drop = new AreaPins(); drop.PinZone(A.tiles, false, "호스트", 1);
        var w = new List<string>();
        var r = AIBaseAreaRules.ApplyPins(m, range, drop, w);
        Program.Check(!r.Inside.Contains((0, 0)) && r.Inside.Contains((8, 0)) && w.Count == 0 && AIBaseAreaRules.Dropped(m, drop)(1, 1),
            "BASEAREAV2 answers (3장): the host's drop of the base point's zone takes it out (ApplyPins · Dropped), no warning");
        // Strange 2: a person's zone joined by a door to a chosen zone, left out
        var dm = Room(20); Fill(dm, 5, -1, 9, 1, '.'); dm.Set(4, 0, 'D'); Obj(dm, "Bed", "bed", 8, 0);
        var mm = AIBaseAreaMap.Build(dm); var room = mm.Base; var bed = mm.ZoneAt(8, 0);
        var v1 = AIBaseAreaRules.Check(mm, "{\"base\":[\"" + room.id + "\"]}"); var v0 = AIBaseAreaRules.Check(mm, "{\"base\":[]}");
        var p1 = AIBaseAreaAsk.Pick(mm, v1, AIBaseAreaRules.Range(mm, v1.Base), null, null); var p0 = AIBaseAreaAsk.Pick(mm, v0, null, null, null);
        Program.Check(p1.Count == 1 && p1[0].Zone == bed && p1[0].Why == "dropped" && p0.Count == 0,
            $"BASEAREAV2 answers (3장 Strange 2): a person's zone a door joins to a chosen zone, left out, is asked; none chosen → none asked ([{string.Join(",", p1.Select(p => p.Why + ":" + p.Zone?.id))}])");
    }

    // ------------------------------------------------------------------ 5장 the disk

    static void Disk()
    {
        var d = AIBaseAreaRules.Disk(0, 0);
        int n = 0; for (int x = -20; x <= 20; x++) for (int y = -20; y <= 20; y++) if (x * x + y * y <= 400) n++;
        bool same = true; for (int x = -22; x <= 22; x++) for (int y = -22; y <= 22; y++) same &= d.IsInside(x, y) == AIShareRules.InRadius(x, y, 0, 0, 20);
        Program.Check(d.IsDisk && d.Inside.Count == n && n == 1257 && same, $"BASEAREAV2 disk: the disk of 20 = AIShareRules.InRadius's tiles ({d.Inside.Count})");
        // an empty record: ToRange is the disk with the dug tiles (a drop tile out); no inside kept in the file
        var a = Room(20); var m = AIBaseAreaMap.Build(a);
        var v = AIBaseAreaRules.Check(m, "{\"base\":[]}");
        var disk = AIBaseAreaRules.Disk(0, 0, AIBaseAreaMap.DiskR, "llm", m.Input.At);
        var rec = AIBaseAreaRules.Record(m, disk, v, "claude", "", 1);
        rec.Pins.PinTiles(new List<(int y, int x0, int x1)> { (0, 25, 26) }, "dig:d1", 1);
        rec.Pins.PinZone(new[] { (1, 1) }, false, "호스트", 1);
        var tr = rec.ToRange();
        Program.Check(rec.IsEmpty && rec.Inside.Count == 0 && rec.Edge.Count > 0 && tr.IsDisk && tr.Inside.Contains((25, 0)) && tr.Inside.Contains((26, 0)) && !tr.Inside.Contains((1, 1)) && tr.Inside.Contains((0, 0)) && tr.Inside.Count == 1257 + 2 - 1
                      && rec.DiskSeenSet && rec.DiskStrong == 1 && rec.DiskFloor == 0,
            $"BASEAREAV2 disk (5장 · M3): an empty record keeps no inside, ToRange = the disk + the dug tiles − the drop tiles ({tr.Inside.Count}); disk_seen counts the chest");
        // ApplyPins over the disk: a drop zone out, an add makes a zone range
        var drop = new AreaPins(); drop.PinZone(m.Base.tiles, false, "호스트", 1);
        var r1 = AIBaseAreaRules.ApplyPins(m, disk, drop, null);
        var add = new AreaPins(); add.PinZone(m.Base.tiles, true, "호스트", 1);
        var r2 = AIBaseAreaRules.ApplyPins(m, disk, add, null);
        Program.Check(r1.IsDisk && !r1.Inside.Contains((0, 0)) && r1.Inside.Contains((10, 10)) && r2.IsDisk && r2.Zones.SequenceEqual(new[] { m.Base.id }) && r2.Inside.Contains((0, 0)) && r2.Inside.Contains((10, 10)),
            "BASEAREAV2 disk (M3): the host's drop over the disk takes the zone's tiles out (still the disk); an add lies over the disk (검수 v2 중요 2: still the disk, the zone in)");
        // the shared judgement reads the disk as the radius did
        Program.Check(AIBaseAreaRules.Covers(tr, null, 0, 19) && !AIBaseAreaRules.Covers(tr, null, 0, 22) && AIBaseAreaRules.Covers(tr, null, 26, 0), "BASEAREAV2 disk: Covers on the disk (19 in, 22 out, a dug tile in)");
    }

    static void StandIn()
    {
        var m = AIBaseAreaMap.Build(Room(20));
        var none = AIBaseAreaFlow.StandIn(null, m, out var r0, out string w0);
        var old = AIBaseAreaFlow.StandIn(new AreaRecord { Source = "fallback" }, m, out var r1, out _);
        Program.Check(none == AIBaseAreaFlow.StandInUse.Save && r0.IsDisk && r0.Source == "fallback" && r0.Zones.Count == 0 && w0.Contains("20칸") && old == AIBaseAreaFlow.StandInUse.Keep && r1 == null,
            "BASEAREAV2 stand-in (M7 · D6): no record → the empty stand-in (the disk, source fallback); a record of this point (an old stand-in too) kept");
    }

    // ------------------------------------------------------------------ 4장 endless

    static void Endless()
    {
        var c = Cave(128); var m = AIBaseAreaMap.Build(c);
        var v = AIBaseAreaRules.Check(m, "{\"base\":[\"" + m.Base.id + "\"]}");
        Program.Check(v.Ok && !v.AskWider && v.Endless.Count == 1 && v.Endless[0].kind == "edge" && v.Warnings.Exists(x => x.StartsWith("끝없이 넓음")),
            "BASEAREAV2 endless (4장 가): a zone at the edge of the 128 window chosen → endless (edge), no wider ask");
        var picks = AIBaseAreaAsk.Pick(m, v, AIBaseAreaRules.Range(m, v.Base), null, null);
        var rec = new AreaRecord();
        var opened = AIBaseAreaAsk.Open(rec, m, picks, "claude", 1);
        var lines = AIBaseAreaAsk.Lines(opened, "Claude");
        Program.Check(picks.Count >= 1 && picks[0].Why == "endless" && picks[0].Order == 0 && lines[0].StartsWith("기지 범위 오류: 1번") && lines[0].Contains("128칸 넘게 이어져") && lines.Contains(AIBaseAreaAsk.EndlessThen(opened[0].No, "Claude")) && AIBaseAreaAsk.EndlessThen("1번", "Claude").Contains("'@Claude 1번 빼'") && lines.TrueForAll(x => x.Length <= 80),
            $"BASEAREAV2 endless: asked first (order 0), the '기지 범위 오류:' lines — {string.Join(" / ", lines)}");
        // with a question open, an endless one still goes (numbered after it), others wait
        var hist = new List<AreaAsk> { new AreaAsk { No = "①", State = AIBaseAreaAsk.StOpen, Why = "unsure", X0 = 900, Y0 = 900, X1 = 901, Y1 = 901, N = 4 } };
        var rec2 = new AreaRecord(); rec2.Asks.AddRange(hist);
        var p2 = AIBaseAreaAsk.Pick(m, v, AIBaseAreaRules.Range(m, v.Base), null, rec2.Asks);
        var o2 = AIBaseAreaAsk.Open(rec2, m, p2, "claude", 1);
        Program.Check(p2.Count == 1 && p2[0].Why == "endless" && o2.Count == 1 && o2[0].No == "2번", "BASEAREAV2 endless: an open question does not hold the endless one back (numbered 2번 after an old ①: read as 1번)");
        // (나) not seen whole and big at r=40; a closed big zone at 64: no endless
        var u = AreaInput.Blank("w", 0, 0, 40, '.'); Fill(u, 20, -40, 40, 40, '?'); Fill(u, -40, -40, -38, 40, '#'); Fill(u, -40, -40, 19, -38, '#'); Fill(u, -40, 38, 19, 40, '#');
        var mu = AIBaseAreaMap.Build(u); var vu = AIBaseAreaRules.Check(mu, "{\"base\":[\"" + mu.Base.id + "\"]}");
        var cl = AreaInput.Blank("w", 0, 0, 64); Fill(cl, -30, -30, 30, 30, '.');
        var mc = AIBaseAreaMap.Build(cl); var vc = AIBaseAreaRules.Check(mc, "{\"base\":[\"" + mc.Base.id + "\"]}");
        var lu = AIBaseAreaAsk.Lines(AIBaseAreaAsk.Open(new AreaRecord(), mu, AIBaseAreaAsk.Pick(mu, vu, null, null, null), "claude", 1), "Claude");
        Program.Check(vu.Endless.Count == 1 && vu.Endless[0].kind == "unseen" && lu[0].Contains("아직 다 못 봤지만") && vc.Endless.Count == 0 && vc.Wide.Count == 1,
            $"BASEAREAV2 endless (4장 나 · D2): a big zone touching tiles not seen yet → endless (unseen) '{lu[0]}'; a closed big zone → the 넓음 warning only");
        // Settle: an endless question answered is resolved after the judgement
        var a = new AreaAsk { No = "①", State = AIBaseAreaAsk.StOpen, Why = "endless", Heard = true, Took = "out", X0 = m.Base.x0, Y0 = m.Base.y0, X1 = m.Base.x1, Y1 = m.Base.y1, N = m.Base.Area };
        var r3 = new AreaRecord(); r3.Asks.Add(a);
        var closed = AIBaseAreaAsk.Settle(r3, m, AIBaseAreaRules.Check(m, "{\"base\":[]}"), null, null);
        Program.Check(closed.Count == 1 && a.State == AIBaseAreaAsk.StResolved, "BASEAREAV2 endless: an answered endless question is resolved by the judgement after it");
    }

    static void AskWiderSteps()
    {
        var m96 = AIBaseAreaMap.Build(Cave(96)); var v96 = AIBaseAreaRules.Check(m96, "{\"base\":[\"" + m96.Base.id + "\"]}");
        Program.Check(v96.AskWider && v96.Endless.Count == 0, "BASEAREAV2 ask wider (M6): an edge wide zone chosen at 96 asks once more (128)");
        // the runner asks wider at every step up to 128 (a made-up staged kind)
        var k = new JudgeKind
        {
            Name = "k", LoadTag = "k", Order = 0, PassOn = false, Members = new[] { "claude" }, PromptRev = 1, AutoGapMs = 1, HostGapMs = 1, Radius = 20, WideRadius = 128, Steps = AIBaseAreaMap.AreaSteps,
            Read = x => new JudgeRead { Next = x.WiderTried ? JudgeNext.Accept : JudgeNext.AskWider, Verdict = "v" },
        };
        var w = new W(Circle(0, 0, 300f, 250f, 200f)); w.F.Register(k);
        w.F.Trigger(k, "base", 0, 0, JudgeWhy.Test, w.Now);
        var rs = new List<int>(); JudgeDo last = null;
        for (int i = 0; i < 14; i++)
        {
            var d = w.Until(30_000);
            if (d.Act == JudgeAct.Read) { w.F.MapRead(d.Job, new JudgeMap { Payload = "m", Hash = "h" + d.Job.R, Objects = 1 }, w.Now); continue; }
            if (d.Act == JudgeAct.Send) { rs.Add(d.Send.R); w.F.Replied(d.Send, JudgeReply.Of(200, "{\"ok\":true,\"member\":\"claude\",\"kind\":\"k\",\"base\":{\"id\":\"base\",\"x\":0,\"y\":0},\"map_hash\":" + ExpJson.S(d.Send.MapHash) + ",\"prompt_rev\":1,\"raw\":\"x\",\"error\":null}"), w.Now); continue; }
            last = d; break;
        }
        Program.Check(string.Join(",", rs) == "20,40,64,96,128" && last != null && last.Act == JudgeAct.Accept, $"BASEAREAV2 ask wider (M6): asked again at every step up to 128, then accepted — sends [{string.Join(",", rs)}]");
    }

    // ------------------------------------------------------------------ 6장 rev 5

    static void Prompt()
    {
        var m = AIBaseAreaMap.Build(Room(20)); string p = AIBaseAreaMap.Prompt(m);
        var m128 = AIBaseAreaMap.Build(Cave(128));
        Program.Check(AIBaseAreaMap.PromptRev == 7 && p.Contains("- @는 스캔을 시작한 위치다.\n") && !p.Contains("기지 지점(@)이 든 구역은 기지다") && p.Contains("반경 20칸)") && !p.Contains("가장 큰 창")
                      && AIBaseAreaMap.Brief(m128.Input.n, null).Contains("반경 128칸, 가장 큰 창") && p.Contains("기지로 볼 곳이 없으면 base를 빈 목록으로 둔다") && p.Contains("구역을 고르면 그 구역 전체가 기지가 된다")
                      && p.Contains("기지가 있으면 그 범위를 정한다") && !p.Contains("기지 지점") && !p.Contains("기지까지") && p.Contains("@ 스캔 시작 위치") && p.Contains("? 아직 못 본 칸") && p.Contains("[구역] 스캔 시작 위치 (0,0)")
                      && !p.Contains("넣지 않는다. 기지인지는") && !p.Contains("한쪽에만"),
            "BASEAREAV2 prompt (6장, M5): rev 5 — '@는 스캔을 시작한 위치다' alone (no 'the base point's zone is the base', no pulling line), r and '가장 큰 창' at 128, the empty base line, the map's words '스캔 시작 위치'");
        var far = Room(40); Fill(far, 20, 20, 24, 24, '.');
        var mf = AIBaseAreaMap.Build(far); string lf = AIBaseAreaMap.ZoneLine(mf, mf.ZoneAt(22, 22));
        Program.Check(lf.Contains("스캔 시작 위치까지 ") && !lf.Contains("기지까지"), $"BASEAREAV2 prompt (M5): a zone's distance is 'to the scan's start' — {lf}");
    }

    // ------------------------------------------------------------------ 9장 watch p · q

    static void Watch()
    {
        // q: an empty record — the disk fills up (4 chests, then floor)
        var a = Room(20); var m = AIBaseAreaMap.Build(a);
        var rec = AIBaseAreaRules.Record(m, AIBaseAreaRules.Disk(0, 0, 20, "llm", a.At), AIBaseAreaRules.Check(m, "{\"base\":[]}"), "claude", "", 1);
        var same = AIBaseAreaWatch.Changed(rec, AIBaseAreaMap.Build(Room(20)));
        var more = Room(20); for (int i = -3; i <= 0; i++) Obj(more, "InventoryChest", "chest", i, -3);
        var w = AIBaseAreaWatch.Changed(rec, AIBaseAreaMap.Build(more));
        var fl = Room(20); Fill(fl, -10, 10, 6, 10, '=');
        var wf = AIBaseAreaWatch.Changed(rec, AIBaseAreaMap.Build(fl));
        Program.Check(rec.IsEmpty && same.Cases.Count == 0 && w.Cases.SequenceEqual(new[] { "q" }) && w.Rejudge && wf.Cases.SequenceEqual(new[] { "q" }) && wf.Rejudge,
            $"BASEAREAV2 watch q (B3): an empty record is judged again when the disk gets more than 3 strong things or 16 floor tiles — {string.Join(" / ", w.Why.Concat(wf.Why))}");
        // p: a partial record — the unseen tiles seen now
        var pa = Room(20); Fill(pa, -3, 4, 3, 9, '.'); Fill(pa, 4, -3, 4, 9, '?');   // the room (made 13 tall) — its east side not seen: 13 tiles (bu02: p wants 8 at least)
        var pm = AIBaseAreaMap.Build(pa);
        var prec = AIBaseAreaRules.Record(pm, AIBaseAreaRules.Range(pm, new[] { pm.Base.id }), AIBaseAreaRules.Check(pm, "{\"base\":[\"" + pm.Base.id + "\"]}"), "claude", "", 1);
        var still = AIBaseAreaWatch.Changed(prec, AIBaseAreaMap.Build(pa));
        var seen = AIBaseAreaWatch.Changed(prec, AIBaseAreaMap.Build(Room(20)));
        Program.Check(prec.Partial && prec.Unseen.Count > 0 && !still.Cases.Contains("p") && seen.Cases.Contains("p") && seen.Rejudge,
            "BASEAREAV2 watch p (B2): a partial record (a chosen zone touching '?') is judged again once those tiles are seen");
    }

    static void FirstWhy()
    {
        Program.Check(AIBaseAreaFlow.FirstWhy(new AreaRecord { Source = "llm", PromptRev = 4 }, 0, 0) == "옛 판단 문구(rev 4)" && AIBaseAreaFlow.FirstWhy(new AreaRecord { Source = "host", PromptRev = 4 }, 0, 0) == null
                      && AIBaseAreaFlow.FirstWhy(new AreaRecord { Source = "llm", PromptRev = 5 }, 0, 0) == "옛 판단 문구(rev 5)" && AIBaseAreaFlow.FirstWhy(new AreaRecord { Source = "llm", PromptRev = AIBaseAreaMap.PromptRev }, 0, 0) == null,
            "BASEAREAV2 T1 (M1): an llm record of an older rev (4, 5) is judged once more on entering (rev 6: the enclosure; 7: the core room always the base); a host record, one of the rev now are not");
    }

    static void Record()
    {
        var rec = new AreaRecord { Id = "base", X = 1, Y = 2, Source = "llm", Partial = true, DiskSeenSet = true, DiskStrong = 2, DiskFloor = 7 };
        rec.Unseen.Add((3, 4, 9)); rec.Inside.Add((2, 0, 3)); rec.ZonesChosen.Add("A");   // 검수 v2 중요 2: a zone record (no inside, no zone reads as the disk)
        var set = new AIBaseAreaSet(); set.Put(rec);
        string t = set.Write();
        bool ok = AIBaseAreaSet.TryRead(t, out var back); var r = ok ? back.Find("base") : null;
        var plain = new AIBaseAreaSet(); plain.Put(new AreaRecord { Id = "base", Source = "llm" });
        Program.Check(ok && r.Partial && r.Unseen.Count == 1 && r.Unseen[0] == (3, 4, 9) && r.DiskSeenSet && r.DiskStrong == 2 && r.DiskFloor == 7 && back.Write() == t && !plain.Write().Contains("partial") && !plain.Write().Contains("disk_seen"),
            "BASEAREAV2 record: partial · unseen · disk_seen written and read back (only when there)");
    }

    static void Tools()
    {
        string dir = Path.Combine(Path.GetTempPath(), "basearea-v2-" + Guid.NewGuid().ToString("N").Substring(0, 8)); Directory.CreateDirectory(dir);
        try
        {
            string src = Path.Combine(dir, "in.json"), cut = Path.Combine(dir, "r20.json"), cj = Path.Combine(dir, "c.json"), mk = Path.Combine(dir, "mask.json");
            var big = Cave(64); Obj(big, "InventoryChest", "chest", 50, 50);
            File.WriteAllText(src, AreaInput.Write(big));
            int rc = BaseAreaTool.Crop(src, 20, cut); AreaInput.TryRead(File.ReadAllText(cut), out var c, out _);
            File.WriteAllText(cj, "[[0,0,10]]");
            int rm = BaseAreaTool.Mask(src, cj, mk); AreaInput.TryRead(File.ReadAllText(mk), out var mm, out _);
            Program.Check(rc == 0 && c != null && c.n == 41 && c.objects.Count == 1 && rm == 0 && mm != null && mm.objects.Count == 1 && mm.At(50, 50) == '?' && mm.At(0, 0) == '.',
                "BASEAREAV2 tools (7-2): --base-area-crop cuts a 41×41 window (the far chest left out), --base-area-mask masks past the circles (the far chest dropped)");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    static void OtherKinds()
    {
        var bp = AIBasePlanFlow.BasePlan; var fp = AIBasePlanFlow.FarmPlan;
        Program.Check(!bp.Staged && !fp.Staged && bp.Radius == 64 && bp.WideRadius == 96 && fp.Radius == 64 && AIBaseAreaMap.Radius == 64 && AIBaseAreaMap.WideRadius == 96,
            "BASEAREAV2 other kinds (2-1): base_plan · farm_plan keep 64 / 96 (no steps)");
    }

    // ------------------------------------------------------------------ the game side, from the sources

    static void Game()
    {
        string s = Src("AIBaseArea.cs"), rd = Src("AIBaseAreaRead.cs");
        Program.Check(!s.Contains("AIBaseAreaWatch.ReadR(rec))") && !s.Contains("JudgeWhy.First, NowMs, rec != null") && s.Contains("_flow.Trigger(Kind, Main, p.x, p.y, JudgeWhy.First, NowMs);")
                      && System.Text.RegularExpressions.Regex.Matches(s, @"mask: true\)").Count == 2 && rd.Contains("AIBaseAreaScan.MaskUnloaded(a, run.circles)")
                      && !s.Contains("기지 지점이 있는 구역이라 뺄 수 없음") && !s.Contains("AIBaseAreaRules.Fallback(") && s.Contains("range = AIBaseAreaRules.Accepted(m, v, pins, warnings, DugCodes(pins, m), out emptyCore);") && s.Contains("if (rec == null || r == null || r.IsDisk) return null;")
                      && s.Contains("기지점 둘레를 봤는데 기지로 고른 곳이 없어 둘레"),
            "BASEAREAV2 game: the triggers start from 20 (no ReadR), the judgement's and the watch's reads masked, the base point's zone may be dropped, no Fallback, an empty answer = the disk (no moat), the empty answer said");
    }
}
