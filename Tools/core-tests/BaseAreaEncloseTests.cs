// BaseAreaEncloseTests — the base range judgement's enclosure (Core/AIBaseAreaEnclose.cs, map version 3; 사용자 결정 2026-11-29 '흔적
// 둘레 경계', S 16 · M 6 · L 12): the traces linked from the base point, the land outside the enclosure closed, the necks inside it cut
// (natural walls too), the next window only while a linked trace is near the window's edge, the core room as the range with no trace,
// the 11-29 world's map (fixtures/basearea/r128-82e660-area-input.json.gz) as the Node prototype counted it.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

public static class BaseAreaEncloseTests
{
    public static void Run() { Neck(); Corridor(); Link(); NotTraces(); Wider(); Niche(); World(); Hole(); Between(); Record(); Local(); AiPlaced(); AiOutside(); Members0(); PreHeld(); MembersLines(); AlwaysCore(); }

    // the game's own hold of the main base's windows (JudgeFlow.PreHeld): a job waiting for a window held already reads at its first look
    static void PreHeld()
    {
        long now = 1_000_000;
        var circles = new List<LoadCircle>();
        JudgeDo FirstLook(Func<bool, string, int, int, int, long, bool> pre)
        {
            var f = new JudgeFlow { PreHeld = pre }; var k = AIBaseAreaFlow.BaseArea(); f.Register(k);
            f.Trigger(k, "base", 0, 0, JudgeWhy.First, now);
            return f.Tick(now, () => circles);
        }
        bool asked = false;
        var held = FirstLook((start, id, x, y, r, t) => { asked = start && id == "base" && x == 0 && y == 0 && r == 20; return true; });
        var not = FirstLook((start, id, x, y, r, t) => false);
        var none = FirstLook(null);
        Check(held.Act == JudgeAct.Read && asked && not.Act == JudgeAct.None && none.Act == JudgeAct.None,
            "3: a window the game holds already (the Start ring for the base range) is read at the job's first look; not held / no hook — the job holds its own 3 s");
    }

    // a design before any member: the members line and the request for slots later members take; the redesign's own [상황]
    static void MembersLines()
    {
        var input = BasePlanMapTests.Room(); input.Members = 0; input.MembersComing = 4;
        var facts = AIBasePlanMap.Facts(AIBasePlanMap.Build(input));
        var joined = BasePlanMapTests.Room(); joined.MembersJoined = true;
        var host = BasePlanMapTests.Room(); host.Redesign = true;
        string sj = AIBasePlanMap.Situation(AIBasePlanMap.Build(joined)), sh = AIBasePlanMap.Situation(AIBasePlanMap.Build(host));
        Check(facts.Exists(l => l.Contains("멤버 접속 전(곧 들어올 멤버 4명)")) && facts.Contains(AIBasePlanMap.MembersLater) && !AIBasePlanMap.Facts(AIBasePlanMap.Build(BasePlanMapTests.Room())).Contains(AIBasePlanMap.MembersLater)
              && sj == AIBasePlanMap.MembersJoinedLine && !sj.Contains("호스트") && sh.Contains("호스트가 기지 설계를 다시 하라고 했다"),
            "2.4: no member yet — the members line says so and asks for slots later members take; the members' redesign says why (no host request in it)");
    }

    // The base point's zone (the core room, map version 3) is always the base — an answer that left it out (including an empty
    // base [] with no unknown id) gets it put in; unknown-only ids are still rejected; the host's drop does not take it out.
    static void AlwaysCore()
    {
        var a = AreaInput.Blank("encl", 0, 0, 40, '#');
        Fill(a, -5, -5, 5, 5, '.'); Fill(a, 6, 0, 11, 0, '.'); Fill(a, 12, -5, 22, 5, '.'); Obj(a, "WoodenChest", "chest", 12, 0);
        var m = V3(a); var A = m.Base; var B = m.ZoneAt(15, 1);
        if (A == null || B == null || A == B) { Check(false, "always core: harness rooms not as meant"); return; }
        var v = AIBaseAreaRules.Check(m, "{\"base\":[\"" + B.id + "\"],\"unsure\":[\"" + A.id + "\"],\"why\":\"x\"}");
        var e = AIBaseAreaRules.Check(m, "{\"base\":[],\"unsure\":[\"" + B.id + "\"],\"why\":\"x\"}");
        var eu = AIBaseAreaRules.Check(m, "{\"base\":[],\"unsure\":[\"" + A.id + "\"],\"why\":\"x\"}");
        var bad = AIBaseAreaRules.Check(m, "{\"base\":[\"Q9\"],\"why\":\"x\"}");
        var m2 = AIBaseAreaMap.Build(a, 2);
        var e2 = AIBaseAreaRules.Check(m2, "{\"base\":[],\"why\":\"x\"}");
        Check(v.Ok && v.AddedBase && v.Base.Contains(A.id) && v.Base.Contains(B.id) && !v.Unsure.Contains(A.id) && v.Warnings.Exists(x => x.Contains("늘 기지")) && v.Endless.Count == 0
              && e.Ok && !e.Empty && e.AddedBase && e.Base.Count == 1 && e.Base[0] == A.id && e.Unsure.Contains(B.id)
              && eu.Ok && !eu.Empty && eu.AddedBase && eu.Base.Count == 1 && eu.Base[0] == A.id && !eu.Unsure.Contains(A.id)
              && !bad.Ok && bad.Error.Contains("Q9")
              && AIBaseAreaMap.AlwaysBase(m) == A && AIBaseAreaMap.MapText(m).Contains("[기지점 구역] " + A.id + "는")
              && AIBaseAreaMap.AlwaysBase(m2) == null && !AIBaseAreaMap.MapText(m2).Contains("[기지점 구역]") && e2.Ok && e2.Empty && !e2.AddedBase,
            $"always core: omitted core room (with other zones or empty base []) → {A.id} put in (not Empty, out of unsure); unknown-only rejected; map v2 empty stays Empty — [{string.Join(",", e.Base)}]");
        var r1 = AIBaseAreaRules.Accepted(m, v, null, new List<string>(), null, out bool ec1);
        var drop = new AreaPins(); drop.PinZone(A.tiles, false, "호스트", 1);
        var w2 = new List<string>(); var r2 = AIBaseAreaRules.Accepted(m, v, drop, w2, null, out bool ec2);
        var w3 = new List<string>(); var r3 = AIBaseAreaRules.Accepted(m, e, drop, w3, null, out bool ec3);
        var r4 = AIBaseAreaRules.Accepted(m, e, null, new List<string>(), null, out bool ec4);
        var r2d = AIBaseAreaRules.Accepted(m2, e2, null, new List<string>(), null, out bool ec2d);
        var rec4 = AIBaseAreaRules.Record(m, r4, e, "claude", "", 100);
        rec4.EmptyCore = ec4;
        var legacy = AIBaseAreaRules.Record(m, r4, e, "claude", "", 100);
        legacy.EmptyCore = true;
        string area4 = AIBaseAreaReport.Area(rec4, 160, "");
        string areaLegacy = AIBaseAreaReport.Area(legacy, 160, "");
        Check(r1.Inside.Contains((0, 0)) && r1.Inside.Contains((15, 1)) && !ec1 && r2.Inside.Contains((0, 0)) && r2.Inside.Contains((15, 1)) && !ec2 && !r2.IsDisk
              && !ec4 && !r4.IsDisk && r4.Inside.Contains((0, 0)) && !r4.Inside.Contains((15, 1))
              && !r3.IsDisk && r3.Inside.Contains((0, 0)) && r3.Inside.Count == r4.Inside.Count && !ec3 && !w3.Exists(x => x.Contains("0칸"))
              && r2d.IsDisk && !ec2d
              && area4.Contains("구역 1개") && !area4.Contains("고른 곳 없음")
              && areaLegacy.Contains("구역 1개") && !areaLegacy.Contains("고른 곳 없음"),
            $"always core: empty base [] with core room → normal 1-zone range (emptyCore {ec4}, area '{area4}'); legacy empty_core record also renders normally; map v2 empty → disk");
        // Door-connected room omitted from empty base []: PutBase puts A in v.Base so Order 2 ('dropped') still catches the door room.
        var ad = AreaInput.Blank("encl-door", 0, 0, 40, '#');
        Fill(ad, -5, -5, 5, 5, '.'); Obj(ad, "WoodenChest", "chest", 0, 2);
        ad.Set(6, 0, 'D');
        Fill(ad, 7, -4, 15, 4, '.'); Obj(ad, "WoodenChest", "chest", 10, 0);
        var md = V3(ad); var D = md.ZoneAt(10, 0);
        var ed = AIBaseAreaRules.Check(md, "{\"base\":[],\"why\":\"core only\"}");
        var rd = AIBaseAreaRules.Accepted(md, ed, null, new List<string>(), null, out _);
        var picks = AIBaseAreaAsk.Strange(md, ed, rd, null);
        Check(D != null && ed.Ok && !ed.Empty && ed.Base.Contains(md.Base.id) && picks.Exists(p => p.Why == "dropped" && p.Zone == D),
            $"always core door: empty base [] still catches door-linked human room {D?.id} as 'dropped' ({picks.Count} picks)");
    }

    static void Check(bool ok, string what) => Program.Check(ok, "BASEAREAENCLOSE " + what);
    static void Fill(AreaInput a, int x0, int y0, int x1, int y1, char c) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) a.Set(x, y, c); }
    static void Obj(AreaInput a, string id, string kind, int x, int y, bool scene = false) { var o = new AreaObject { id = id, kind = kind, scene = scene }; o.tiles.Add((x, y)); a.objects.Add(o); }
    static AreaMap V3(AreaInput a) => AIBaseAreaMap.Build(a, AIBaseAreaMap.MapVer);

    // a room ±5 round the base point, a 2-tall natural neck x 6..9 y 0..1 to a big room x 10..25 (partly past the enclosure)
    static AreaInput NeckRooms()
    {
        var a = AreaInput.Blank("encl", 0, 0, 30, '#');
        Fill(a, -5, -5, 5, 5, '.'); Fill(a, 6, 0, 9, 1, '.'); Fill(a, 10, -8, 25, 8, '.');
        return a;
    }

    static void Neck()
    {
        var m = V3(NeckRooms());
        Check(m.Ver == 3 && m.Encl != null && m.Encl.NoTrace && m.Base != null && m.Base.Area == 121 && m.Necks.Count == 1 && m.IsNeck(7, 0) && !m.IsNeck(0, 0)
              && m.ZoneAt(12, 0) != null && m.ZoneAt(12, 0) != m.Base && m.ZoneAt(20, 0) == null && m.IsRing(20, 0) && m.ZoneAt(12, 0).ring,
            "① a room joined by a 2-tile natural neck: the neck cut (natural walls), the base point's zone = the room; past the enclosure the land is the ring (no zone)");
        var old = AIBaseAreaMap.Build(NeckRooms(), 2);
        Check(old.Ver == 2 && old.Encl == null && old.Base.Area > 121 && old.Necks.Count == 0, "① map version 2 (a host's record, an old one) is built as before: no enclosure, no neck");
    }

    // a 1-wide corridor from the room out past the enclosure
    static void Corridor()
    {
        var a = AreaInput.Blank("encl", 0, 0, 30, '#');
        Fill(a, -5, -5, 5, 5, '.'); Fill(a, 6, 0, 28, 0, '.');
        var m = V3(a); var r = AIBaseAreaRules.Range(m, new[] { m.Base.id });
        Check(m.Base.Area == 121 && m.IsNeck(10, 0) && !r.Inside.Contains((10, 0)) && !r.Inside.Contains((6, 0)) && m.ZoneAt(20, 0) == null,
            "②③ a long 1-wide corridor out: a neck (the enclosure wall counts as a region of no end), not in the range (longer than 4), its tail past the enclosure no zone");
    }

    static void Link()
    {
        var a = AreaInput.Blank("encl", 0, 0, 60, '.');
        Obj(a, "WoodenChest", "chest", 10, 0); Obj(a, "WoodenChest", "chest", 40, 0);
        var e = AIBaseAreaEnclose.Of(a, null);
        Check(e.LinkedStrong.Count == 1 && e.LinkedStrong[0] == (10, 0) && e.X1 == 16 && !e.NoTrace,
            "④ a chest 10 tiles from the base point is linked (E reaches 10 + 6), one 40 tiles off is not (no chain to it)");
        Obj(a, "WoodenChest", "chest", 22, 0); Obj(a, "WoodenChest", "chest", 33, 0);
        var e2 = AIBaseAreaEnclose.Of(a, null);
        Check(e2.LinkedStrong.Count == 4 && e2.X1 == 46, "④ chests 12 apart chain on: 10 → 22 → 33 → 40 (E to 46)");
    }

    static void NotTraces()
    {
        var a = AreaInput.Blank("encl", 0, 0, 40, '.');
        Obj(a, "Torch", "light", 10, 0);
        a.scenes.Add(new AreaScene { name = "Ruin", x = 12, y = 12 }); a.Set(14, 12, 'B');
        var e = AIBaseAreaEnclose.Of(a, null);
        Check(e.NoTrace && e.Linked.Count == 0, "⑤ a torch is no trace; a made wall next to a ruin's scene point is no trace");
        a.Set(5, 5, '='); a.rails.Add((6, 6)); a.Set(6, 6, '=');
        var e2 = AIBaseAreaEnclose.Of(a, null);
        Check(e2.LinkedFloor.Count == 1 && e2.LinkedFloor[0] == (5, 5), "⑤ laid floor is a trace, a rail is not");
    }

    static void Wider()
    {
        var a = AreaInput.Blank("encl", 0, 0, 20, '.');
        Obj(a, "WoodenChest", "chest", 5, 0);
        Check(!AIBaseAreaMap.NeedsWider(V3(a), out _, AIBaseAreaMap.AreaMaxR), "⑥ a linked trace 15 tiles from the window's edge (more than 12): no wider window");
        var b = AreaInput.Blank("encl", 0, 0, 20, '.');
        Obj(b, "WoodenChest", "chest", 10, 0);
        Check(AIBaseAreaMap.NeedsWider(V3(b), out string why, AIBaseAreaMap.AreaMaxR) && why.Contains("창"), "⑥ a linked trace 10 tiles from the window's edge (12 or nearer): the next window (a trace past the window may link to it)");
        var c = AreaInput.Blank("encl", 0, 0, AIBaseAreaMap.AreaMaxR, '.');
        Obj(c, "WoodenChest", "chest", 120, 0); for (int x = 10; x <= 120; x += 10) Obj(c, "WoodenChest", "chest", x, 0);
        var mc = V3(c);
        Check(!AIBaseAreaMap.NeedsWider(mc, out _, AIBaseAreaMap.AreaMaxR) && mc.Encl.Wider, "⑥ at 128 no wider window — the enclosure still says the traces go on (endless)");
        var vc = AIBaseAreaRules.Check(mc, "{\"base\":[\"" + mc.Base.id + "\"]}");
        Check(vc.Ok && vc.Endless.Count == 1 && vc.Endless[0].kind == "edge", "⑥ at 128 with the traces going on past the window: the chosen zone is endless");
        var d = AreaInput.Blank("encl", 0, 0, 12, '.');
        Check(AIBaseAreaMap.NeedsWider(V3(d), out _, AIBaseAreaMap.AreaMaxR), "⑥ a window smaller than the seed (r ≤ 16): the next window");
        Check(!AIBaseAreaMap.NeedsWider(AIBaseAreaMap.Build(b, 2), out _, AIBaseAreaMap.AreaMaxR), "⑥ a map without the enclosure never asks a wider window (the old rule is gone)");
    }

    static void Niche()
    {
        // a niche of 6 tiles off the room by a 2-wide opening: not cut (under NeckSideMin it is opened again)
        var a = AreaInput.Blank("encl", 0, 0, 30, '#');
        Fill(a, -5, -5, 5, 5, '.'); Fill(a, 6, 0, 8, 1, '.');
        var m = V3(a);
        Check(m.Base.Area == 121 + 6 && m.Necks.Count == 0, "⑦ a wall niche (fewer than 16 tiles) is not cut off");
        // a lone pillar in the room: the 2 tiles between it and the room wall are no neck
        var b = AreaInput.Blank("encl", 0, 0, 30, '#');
        Fill(b, -5, -5, 5, 5, '.'); b.Set(2, 3, '#');
        var mb = V3(b);
        Check(mb.Base.Area == 120 && mb.Necks.Count == 0, "⑦ a pillar 2 tiles from the room wall cuts nothing");
    }

    static AreaInput _w;
    static AreaInput WorldR128()
    {
        if (_w != null) return _w;
        string path = Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "basearea", "r128-82e660-area-input.json.gz");
        using (var gz = new GZipStream(File.OpenRead(path), CompressionMode.Decompress))
        using (var rd = new StreamReader(gz)) AreaInput.TryRead(rd.ReadToEnd(), out _w, out _);
        return _w;
    }
    // the same window with no person's trace: the person kinds' objects out, '=' ground, B · f natural walls
    static AreaInput NoTrace(AreaInput a)
    {
        var b = AreaInput.TryRead(AreaInput.Write(a), out var c, out _) ? c : null;
        b.objects.RemoveAll(o => !o.scene && (AIBaseAreaMap.HumanKinds.Contains(o.kind) || o.kind == "door" || o.kind == "owndoor"));
        for (int i = 0; i < b.rows.Count; i++) b.rows[i] = b.rows[i].Replace('=', '.').Replace('B', '#').Replace('f', '#');
        b.placedWalls.Clear();
        return b;
    }
    // the window of r round the base point cut out of a wider one
    static AreaInput Crop(AreaInput a, int r)
    {
        var b = AreaInput.Blank(a.world, a.baseX, a.baseY, r, '?');
        b.baseId = a.baseId; b.hasCore = a.hasCore; b.coreX = a.coreX; b.coreY = a.coreY; b.hasHost = a.hasHost; b.hostX = a.hostX; b.hostY = a.hostY;
        for (int y = b.loY; y < b.loY + b.n; y++) for (int x = b.loX; x < b.loX + b.n; x++) b.Set(x, y, a.At(x, y));
        foreach (var o in a.objects) if (o.tiles.Exists(t => b.In(t.x, t.y))) b.objects.Add(o);
        foreach (var s in a.scenes) b.scenes.Add(s);
        foreach (var t in a.rails) if (b.In(t.x, t.y)) b.rails.Add(t);
        return b;
    }
    static string Box(AreaZone z) => z == null ? "-" : $"{z.Area} x{z.x0}..{z.x1} y{z.y0}..{z.y1}";
    // the prototype's count (no small zone folded in): the zone's tiles less what folded into it (3 tiles at most a fold), its box ±1
    static bool About(AreaZone z, int n, int x0, int x1, int y0, int y1) => z != null && z.Area >= n && z.Area <= n + 3 * z.folded && Math.Abs(z.x0 - x0) <= 1 && Math.Abs(z.x1 - x1) <= 1 && Math.Abs(z.y0 - y0) <= 1 && Math.Abs(z.y1 - y1) <= 1;

    static void World()
    {
        var a = WorldR128();
        if (a == null) { Check(false, "⑧ the 11-29 fixture reads"); return; }
        var m = V3(a);
        var south = m.ZoneAt(0, -9); var east = m.ZoneAt(15, -2);
        Check(About(m.Base, 241, -11, 10, -4, 12) && About(south, 85, -4, 14, -12, -6) && About(east, 76, 9, 23, -7, 3)
              && m.Encl.X0 == -16 && m.Encl.X1 == 23 && m.Encl.Y0 == -18 && m.Encl.Y1 == 16 && !m.Encl.Wider,
            $"⑧ the 11-29 world (r=128, the traces as they were): the core room 241 x−11..10 y−4..12, the south cave 85, the east 76, E x−16..23 y−18..16, not wider (base {Box(m.Base)} · south {Box(south)} · east {Box(east)})");
        var n = V3(NoTrace(a));
        Check(n.Encl.NoTrace && About(n.Base, 241, -11, 10, -4, 12) && n.ZoneAt(0, -9) != n.Base,
            $"⑧ the same world with no trace (the first judgement of 11-28): the core room alone (241), cut from the south cave at the 2-tile neck (base {Box(n.Base)})");
        Check(AIBaseAreaMap.NeedsWider(V3(Crop(a, 20)), out _, AIBaseAreaMap.AreaMaxR) && !AIBaseAreaMap.NeedsWider(V3(Crop(a, 40)), out _, AIBaseAreaMap.AreaMaxR)
              && !AIBaseAreaMap.NeedsWider(V3(Crop(NoTrace(a), 20)), out _, AIBaseAreaMap.AreaMaxR),
            "⑧ the window needed: r=20 widens once (a linked trace within 12 of its edge), r=40 holds it; with no trace r=20 holds (20 → 128 before)");
    }

    static void Hole()
    {
        // a made-wall room x 20..36 y −8..8 with a door, a chest between it and the base point: its empty middle (more than 6 from any wall)
        // is surrounded by E on all four sides — it joins E (a zone tile, not the ring)
        var a = AreaInput.Blank("encl", 0, 0, 50, '.');
        for (int x = 20; x <= 36; x++) { a.Set(x, -8, 'B'); a.Set(x, 8, 'B'); }
        for (int y = -8; y <= 8; y++) { a.Set(20, y, 'B'); a.Set(36, y, 'B'); }
        a.Set(20, 0, 'D'); Obj(a, "WoodenChest", "chest", 10, 0);
        var m = V3(a);
        Check(m.Encl.Holes > 0 && !m.IsRing(28, 0) && m.ZoneAt(28, 0) != null && m.ZoneAt(28, 0) == m.ZoneAt(22, 0), "⑨ a built room's empty middle joins the enclosure (no hole of ring in it)");
    }

    static void Between()
    {
        // two rooms (each a chest), a 1-wide corridor of 6 between them; a 6-long corridor from room A to an empty room C
        var a = AreaInput.Blank("encl", 0, 0, 40, '#');
        Fill(a, -5, -5, 5, 5, '.'); Fill(a, 6, 0, 11, 0, '.'); Fill(a, 12, -5, 22, 5, '.'); Obj(a, "WoodenChest", "chest", 12, 0);
        Fill(a, -11, 0, -6, 0, '.'); Fill(a, -22, -5, -12, 5, '.');
        var m = V3(a); var A = m.Base; var B = m.ZoneAt(15, 1); var Cz = m.ZoneAt(-15, 0);
        var both = AIBaseAreaRules.Range(m, new[] { A.id, B.id }); var one = AIBaseAreaRules.Range(m, new[] { A.id });
        Check(A != null && B != null && Cz != null && A != B && A != Cz && m.IsNeck(8, 0) && m.IsNeck(-8, 0)
              && both.Inside.Contains((8, 0)) && !one.Inside.Contains((8, 0)) && !one.Inside.Contains((-8, 0)),
            "⑩ a corridor between two chosen rooms is the range's whatever its length; one to a room not chosen (6 long) is not");
    }

    static void Record()
    {
        var a = WorldR128(); var m = V3(a);
        var range = AIBaseAreaRules.Range(m, new[] { m.Base.id });
        var rec = AIBaseAreaRules.Record(m, range, new AreaVerdict { Ok = true }, "code", "", 1);
        rec.Local = true; rec.EmptyCore = true;
        var set = new AIBaseAreaSet(); set.Put(rec);
        bool ok = AIBaseAreaSet.TryRead(set.Write(), out var back);
        var b = ok ? back.Find(rec.Id) : null;
        Check(rec.MapVer == 3 && rec.EnclSet && rec.EnclX1 == 23 && rec.OutStrong > 0 && b != null && b.MapVer == 3 && b.Local && b.EmptyCore && b.EnclSet && b.EnclX0 == rec.EnclX0 && b.EnclY1 == rec.EnclY1 && b.OutStrong == rec.OutStrong && b.OutFloor == rec.OutFloor,
            $"record: map_ver 3, local, empty_core and the enclosure's box with the linked traces outside the inside written and read back (out strong {rec.OutStrong}, floor {rec.OutFloor})");
        // the watch: t when the linked traces outside grew, l on a local record once a strong trace is linked
        var more = AreaInput.TryRead(AreaInput.Write(a), out var c, out _) ? c : null;
        for (int i = 0; i < 4; i++) Obj(more, "WoodenChest", "chest", 3 + i, -10);
        var w = AIBaseAreaWatch.Changed(rec, V3(more));
        Check(w.Rejudge && w.Cases.Contains("l"), "watch l: a code-decided record (local) and linked strong traces now → judged once by the judge");
        rec.Local = false;
        var wt = AIBaseAreaWatch.Changed(rec, V3(more));
        Check(wt.Rejudge && wt.Cases.Contains("t"), $"watch t: four more strong traces linked outside the inside → judged again ({string.Join(" / ", wt.Why)})");
        var same = AIBaseAreaWatch.Changed(rec, m);
        Check(!same.Cases.Contains("t") && !same.Cases.Contains("l"), "watch t: the same traces → nothing");
        rec.R = 20;
        Check(AIBaseAreaWatch.WatchR(rec) == 40, "watch window: a record judged at r=20 whose enclosure reaches 23 from the base point: 23 + 12 + 1 → r=40");
    }

    // 설계 4.7: the zone line tells the AI members' stations (the read marks their anchors from the placed-object ledger)
    static void AiPlaced()
    {
        var a = AreaInput.Blank("encl", 0, 0, 30, '#');
        Fill(a, -5, -5, 5, 5, '.'); Obj(a, "Furnace", "station", 2, 2); Obj(a, "WoodenChest", "chest", 3, 2); Obj(a, "Torch", "light", 1, 1);
        a.aiPlaced.Add((2, 2)); a.aiPlaced.Add((3, 2));
        var m = V3(a); string line = AIBaseAreaMap.ZoneLine(m, m.Base);
        var b = AreaInput.Blank("encl", 0, 0, 30, '#'); Fill(b, -5, -5, 5, 5, '.'); Obj(b, "Furnace", "station", 2, 2);
        var mb = V3(b);
        Check(m.Base.aiPlaced == 2 && line.Contains("AI가 놓은 시설 2개") && !AIBaseAreaMap.ZoneLine(mb, mb.Base).Contains("AI가 놓은") && AIBaseAreaMap.MapHash(a) != "" && !AreaInput.Write(a).Contains("ai_placed"),
            $"4.7: the zone line says 'AI가 놓은 시설 2개' (the ledger's AI stations; a torch not), none without the marks; the marks are not in the file — {line}");
    }

    // 설계 4.7 (검수 I8): a range that shrank under an AI member's station — the move facts list it ('기지 범위 밖', movable from the open land
    // round it), a person's (or not known) object outside the range is not listed
    static void AiOutside()
    {
        long now = 1_800_000_000;
        var input = BasePlanMapTests.Room(); input.Move = true; input.Now = now;
        var a = input.Area;
        BasePlanMapTests.Fill(a, 11, -2, 14, 2, '.');
        BasePlanMapTests.Obj(a, "Furnace", "station", 12, 0); BasePlanMapTests.Obj(a, "Anvil", "station", 12, 2);
        var led = new AIPlacedObjects(); led.Note(12, 0, "Furnace", "Claude", "ai", now - 9000, 0, new[] { (0, 0) });
        input.Ledger = led;
        var objs = AIBasePlanMove.Objects(AIBasePlanMap.Build(input));
        var fur = objs.Find(o => o.Obj.id == "Furnace");
        Check(fur != null && fur.Outside && fur.Misfit.Contains("기지 범위 밖") && fur.Movable && fur.Owner == BasePlanMove.OwnerAi && !objs.Exists(o => o.Obj.id == "Anvil") && AIBasePlanMove.Line(fur).Contains("기지 범위 밖"),
            $"4.7: an AI's furnace outside the range is a move fact (misfit '기지 범위 밖', movable — struck from the open land outside); a not-known anvil outside is not ({(fur == null ? "none" : AIBasePlanMove.Line(fur))})");
    }

    // 설계 2.4-5 (검수 I3): members0 kept in base-plan.json; the first S-slot after it designs again once (the brain's source)
    static void Members0()
    {
        var set = new AIBasePlanSet(); var r = new BasePlanRecord { BaseId = "base", Members0 = true }; set.Put(r);
        string t = set.Write();
        bool ok = AIBasePlanSet.TryRead(t, out var back) == AIBasePlanSet.ReadResult.Ok;
        var set2 = new AIBasePlanSet(); set2.Put(new BasePlanRecord { BaseId = "base" });
        Check(ok && back.Find("base").Members0 && t.Contains("\"members0\":true") && !set2.Write().Contains("members0"), "2.4-5: members0 written only when set, read back");
        string flow = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIBasePlanFlow.cs")).Replace("\r\n", "\n");
        int m0 = flow.IndexOf("if (!farm && rec.Members0)", StringComparison.Ordinal), p3 = flow.IndexOf("farm ? \"P3 farm\" : $\"P3 {n.Key} (S-slot: no auto gap)\"", StringComparison.Ordinal);
        Check(m0 > 0 && p3 > m0 && flow.Contains("rec.Members0 = false; rec.Signals.Remove(s);") && flow.Contains("r.Members0 = read?.Input != null ? read.Input.ForMainBase && read.Input.Members == 0 && read.Input.MembersComing > 0 : partial && prev != null && prev.Members0;"),
            "2.4-5: a design made with no member marks members0; its first S-slot starts a redesign (no widen signal) before the P3 line, once (the mark and the key cleared)");
    }

    static void Local()
    {
        var a = NoTrace(WorldR128()); var m = V3(a);
        var j = AIBaseAreaFlow.MapOf(a, m, -1, true);
        var v = j.Local?.Verdict as AreaVerdict;
        Check(j.Local != null && j.Local.Next == JudgeNext.Accept && v != null && v.Local && v.Base.Count == 1 && v.Base[0] == m.Base.id, "local: an automatic judgement with no trace → the core room accepted by the code (no call)");
        Check(AIBaseAreaFlow.MapOf(a, m, -1, false).Local == null && AIBaseAreaFlow.MapOf(WorldR128(), V3(WorldR128()), -1, true).Local == null,
            "local: not for a host's / test's judgement (local false), nor when traces are linked (the judge decides)");
        Check(AIBaseAreaFlow.LocalWhyOk(JudgeWhy.First) && AIBaseAreaFlow.LocalWhyOk(JudgeWhy.Moved) && AIBaseAreaFlow.LocalWhyOk(JudgeWhy.Changed) && !AIBaseAreaFlow.LocalWhyOk(JudgeWhy.HostAnswer) && !AIBaseAreaFlow.LocalWhyOk(JudgeWhy.HostAgain) && !AIBaseAreaFlow.LocalWhyOk(JudgeWhy.Test),
            "local: T1 · T2 · T3 only (재검수 N4)");
        var core = AIBaseAreaRules.CoreRoom(m, "fallback");
        var st = AIBaseAreaFlow.StandIn(null, m, out var sr, out string why);
        Check(core != null && core.Inside.Count >= 241 && !core.IsDisk && st == AIBaseAreaFlow.StandInUse.Save && sr != null && !sr.IsDisk && why.Contains("방"),
            "4.6b: the stand-in with no record (and an empty answer) is the core room, not the disk of 20");
        var wall = AreaInput.Blank("encl", 0, 0, 20, '#');
        var wl = AIBaseAreaFlow.MapOf(wall, V3(wall), -1, true); var wv = wl.Local?.Verdict as AreaVerdict;
        Check(wl.Local != null && wv != null && wv.Local && wv.Empty && wv.Base.Count == 0, "local: no trace and no core room (the base point in a wall) → an empty verdict by the code (the disk of 20), still no call");
        Check(AIBaseAreaRules.CoreRoom(V3(wall), "llm") == null && AIBaseAreaFlow.StandIn(null, V3(wall), out var wr, out _) == AIBaseAreaFlow.StandInUse.Save && wr.IsDisk,
            "4.6b: the base point in a wall (no core room) → the disk of 20 as before");
    }
}
