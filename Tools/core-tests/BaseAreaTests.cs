// BASEAREA: 호스트 기지 범위 LLM 판단 S1 (design.md 2026-11-14-기지범위LLM 3.1 · 3.2 · 3.4 · 3.5 · 7장 · 8장 S1 줄;
// Core/AIBaseAreaMap.cs, Core/AIBaseAreaRules.cs). Synthetic maps (area-input v1):
//   k3n     k3n-noore's room: inside (-86..-74, 26..38), a double dirt ring x=-87/-88 (no door), rock round it
//   ruins   a base room with a door to a ruins room (S walls, scene chests and a torch, the scene point inside)
//   doors   a base room with two doors: a storage room (placed chest, laid floor) and a natural cave out to the window's edge
//   edge    a torch-lit natural cave out to the window's edge at r=64 (NeedsWider), the same world at r=96
// plus bad answers, the JSON round trips (area-input, base-areas.json), the stand-in rules, the store, the prompt size.
// Nothing in the mod calls these yet (S4); the checks read the Core only.
using System;
using System.Collections.Generic;
using System.Linq;

public static class BaseAreaTests
{
    public static void Run() { K3n(); Ruins(); Doors(); Edge(); Ids(); BadAnswers(); Fallbacks(); InputJson(); AreasJson(); Store(); PromptSize(); NotWired(); Review(); Review2(); ProtectedGatherWall(); }

    // ------------------------------------------------------------------ builders

    static void Fill(AreaInput a, int x0, int y0, int x1, int y1, char c, string tileset = null)
    {
        for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) { a.Set(x, y, c); if (tileset != null) a.tilesets[AreaInput.TileKey(x, y)] = tileset; }
    }
    static void Ring(AreaInput a, int x0, int y0, int x1, int y1, char c, string tileset = null)
    {
        Fill(a, x0, y0, x1, y0, c, tileset); Fill(a, x0, y1, x1, y1, c, tileset); Fill(a, x0, y0, x0, y1, c, tileset); Fill(a, x1, y0, x1, y1, c, tileset);
    }
    static AreaObject Obj(AreaInput a, string id, string kind, int x, int y, bool scene = false, bool claimed = false)
    {
        var o = new AreaObject { id = id, kind = kind, scene = scene, claimed = claimed };
        o.tiles.Add((x, y)); a.objects.Add(o);
        a.Set(x, y, kind == "door" || kind == "owndoor" ? 'D' : 'O');
        return o;
    }

    // k3n-noore (live k3n-noore t=1165; basewall BWL-plan): the test room at (-80,33) in a double dirt ring, rock round it
    static AreaInput K3nMap(int r = AIBaseAreaMap.Radius)
    {
        var a = AreaInput.Blank("b39072f4-test", -80, 33, r);
        a.hasCore = true; a.coreX = 0; a.coreY = 0; a.hasHost = true; a.hostX = -80; a.hostY = 30; a.source = "game"; a.unix = 1794621560;
        Ring(a, -87, 25, -73, 39, '#', "Dirt"); Ring(a, -88, 24, -72, 40, '#', "Dirt");
        Fill(a, -86, 26, -74, 38, '.');
        Obj(a, "WorkBench", "station", -82, 35); Obj(a, "Furnace", "station", -78, 35);
        Obj(a, "WoodenChest", "chest", -84, 30); Obj(a, "WoodenChest", "chest", -76, 30); Obj(a, "Torch", "light", -80, 28);
        Fill(a, -60, 20, -30, 50, '.');            // a natural cave east, closed
        Fill(a, -144, 0, -120, 60, '.');           // a natural cave out to the window's west edge
        return a;
    }

    // ------------------------------------------------------------------ cases

    static void K3n()
    {
        var a = K3nMap(); var m = AIBaseAreaMap.Build(a);
        var A = m.Base;
        Program.Check(A != null && A.id == "A" && A.Area == 169 && A.x0 == -86 && A.x1 == -74 && A.y0 == 26 && A.y1 == 38 && !A.edge && A.hasHost && A.Placed == 5 && A.doors == 0,
            $"BASEAREA k3n: the room is zone A, 169 tiles (-86..-74, 26..38), the host in it, 5 placed objects, no door ({A?.id} {A?.Area} x{A?.x0}..{A?.x1} y{A?.y0}..{A?.y1} placed {A?.Placed})");
        Program.Check(A != null && A.byWall.Count == 0 && A.wallHash == 52 && A.hashSets.Count == 1 && A.hashSets[0] == "Dirt",
            $"BASEAREA k3n: the double ring keeps the room's neighbours more than one wall away; its walls 52 inner-ring tiles, Dirt ({A?.wallHash}, {string.Join(",", A?.hashSets ?? new List<string>())}, by wall {A?.byWall.Count})");
        string line = AIBaseAreaMap.ZoneLine(m, A);
        Program.Check(line.Contains("@스캔 시작") && !line.Contains("기지 지점") && line.Contains("작업대·화로2") && line.Contains("상자2") && line.Contains("횃불·등1") && line.Contains("#52(Dirt)") && !line.Contains("벽 너머"),
            $"BASEAREA k3n: zone A's clue line — {line}");
        var v = AIBaseAreaRules.Check(m, "{\"base\":[\"A\"],\"unsure\":[],\"why\":\"방\"}");
        var rg = AIBaseAreaRules.Range(m, v.Base);
        bool ring = rg.IsEdge(-87, 33) && !rg.IsEdge(-88, 33) && rg.IsEdge(-80, 25) && rg.IsEdge(-80, 39) && rg.IsEdge(-73, 33) && !rg.IsEdge(-87, 25);
        Program.Check(v.Ok && v.Warnings.Count == 0 && rg.Inside.Count == 169 && rg.Edge.Count == 52 && rg.Doors.Count == 0 && ring,
            $"BASEAREA k3n: answer A → inside 169, edge = the inner ring's 52 tiles (-87,33 yes; the outer -88,33 no; the corner no), no door ({rg.Inside.Count}/{rg.Edge.Count}/{rg.Doors.Count})");
        var shape = rg.ToBaseShape();
        Program.Check(AIBaseGuard.WallFact(shape, (-87, 33)).Kind == EdgeWallKind.BoundaryWall && AIBaseGuard.WallFact(shape, (-88, 33)).Kind == EdgeWallKind.None
                      && AIBaseGuard.WallFact(shape, (-80, 33)).Kind == EdgeWallKind.None && shape.Inside(-80, 33) && shape.IsEdge(-73, 30) && shape.edge.Count == 52,
            "BASEAREA k3n: as BaseShape — the inner ring wall is a boundary wall (AIBaseGuard.WallFact), the outer ring and the inside are not");
        var parts = rg.PlanParts();
        Program.Check(parts.inside.Count == 169 && parts.edge.Count == 52 && parts.inside.Contains((-86, 26)) && parts.edge.Contains((-87, 33)),
            $"BASEAREA k3n: as BasePlanMap parts (inside {parts.inside.Count}, edge {parts.edge.Count}) — From(inside, edge, null, null, \"area\") after the basewall merge");
        var fb = BaseAreaV2Tests.OldFallback(m, out string why);
        Program.Check(fb != null && fb.Source == "fallback" && fb.Zones.SequenceEqual(new[] { "A" }) && fb.Inside.SetEquals(rg.Inside) && fb.Edge.SequenceEqual(rg.Edge),
            $"BASEAREA k3n: the stand-in range is the room alone (no door) — {why}");
        Program.Check(AIBaseAreaMap.CanJudge(a, out _) && !AIBaseAreaMap.NeedsWider(m, out _),
            "BASEAREA k3n: loaded → judged; the cave at the window's edge has no person's trace → no wider window");
    }

    static AreaInput RuinsMap(bool hostChest)
    {
        var a = AreaInput.Blank("w", -80, 33, AIBaseAreaMap.Radius);
        Fill(a, -86, 28, -74, 38, '.'); Ring(a, -87, 27, -73, 39, '#', "Stone");
        Obj(a, "WorkBench", "station", -80, 36); Obj(a, "WoodenChest", "chest", -78, 30);
        // the ruins west: S walls (DesertTemple), its own floor, scene chests and torch, the scene's point inside
        Fill(a, -105, 28, -89, 38, '.'); Ring(a, -106, 27, -88, 39, 'S', "DesertTemple");
        a.Set(-87, 33, 'D'); a.Set(-88, 33, 'D');   // one door through the base wall and the temple wall (two tiles in a row)
        Obj(a, "ScarabChest", "chest", -100, 35, scene: true); Obj(a, "ScarabChest", "chest", -95, 30, scene: true); Obj(a, "TempleTorch", "light", -92, 36, scene: true);
        a.scenes.Add(new AreaScene { name = "DesertTemple1", x = -97, y = 33 });
        a.scenes.Add(new AreaScene { name = "ClayHiddenChest", x = -40, y = 80 });   // far: told nowhere near the base
        if (hostChest) Obj(a, "WoodenChest", "chest", -90, 30);
        return a;
    }

    static void Ruins()
    {
        var m = AIBaseAreaMap.Build(RuinsMap(false));
        var R = m.ZoneAt(-97, 33); var A = m.Base;
        string line = R == null ? "" : AIBaseAreaMap.ZoneLine(m, R);
        Program.Check(R != null && R != A && R.Placed == 0 && R.SceneObjects == 3 && R.wallS > 0 && !R.Human && line.Contains("놓은 물건 0") && line.Contains("장면물체3(상자2 횃불·등1)")
                      && line.Contains("둘레 장면 DesertTemple1(안)") && line.Contains($"둘레 S{R.wallS}") && !line.Contains("ClayHiddenChest") && R.byDoor.Contains(A.index),
            $"BASEAREA ruins: the temple room — no placed object, 3 scene objects apart, S walls, the scene inside, a door to A — {line}");
        var fb = BaseAreaV2Tests.OldFallback(m, out string why);
        Program.Check(fb != null && fb.Zones.SequenceEqual(new[] { "A" }) && !fb.IsInside(-97, 33) && fb.IsEdge(-87, 33) && fb.Doors.Contains((-87, 33)),
            $"BASEAREA ruins: the stand-in range leaves the scene-only ruins out (the door on the edge) — {why}");
        var m2 = AIBaseAreaMap.Build(RuinsMap(true));
        var fb2 = BaseAreaV2Tests.OldFallback(m2, out string why2);
        var R2 = m2.ZoneAt(-97, 33);
        Program.Check(fb2 != null && fb2.Zones.Count == 2 && fb2.IsInside(-97, 33) && fb2.IsInside(-87, 33) && fb2.IsInside(-88, 33) && fb2.IsEdge(-106, 33) && R2.Human,
            $"BASEAREA ruins: a chest the host placed in the ruins → a person's trace: in the stand-in range, the two door tiles inside — {why2}");
        string p = AIBaseAreaMap.Prompt(m);
        Program.Check(p.Contains("장면물체·구조물 벽만 있는 구역은 보통 기지가 아니다") && p.Contains("S 구조물 벽"),
            "BASEAREA ruins: the prompt says scene-only rooms are usually no base (설계 6장 규칙 한 줄) and the legend has S");
    }

    static AreaInput DoorsMap()
    {
        var a = AreaInput.Blank("w", -80, 33, AIBaseAreaMap.Radius);
        Fill(a, -90, 25, -70, 41, '.'); Ring(a, -91, 24, -69, 42, '#', "Dirt");
        Fill(a, -84, 30, -76, 36, '=');          // laid floor in the middle
        Obj(a, "WorkBench", "station", -80, 38); Obj(a, "Bed", "bed", -86, 27, claimed: true); Obj(a, "Torch", "light", -72, 40);
        // door 1 (two tiles) east to the storage room, door 2 north to the cave
        a.Set(-69, 33, 'D'); a.Set(-69, 34, 'D');
        Fill(a, -68, 30, -60, 37, '.'); Ring(a, -69, 29, -59, 38, '#', "Dirt"); a.Set(-69, 33, 'D'); a.Set(-69, 34, 'D');
        Obj(a, "WoodenChest", "chest", -62, 35); Obj(a, "WoodenChest", "chest", -62, 32);
        a.Set(-80, 42, 'D'); a.objects.Add(new AreaObject { id = "WoodDoor", kind = "door" }); a.objects[a.objects.Count - 1].tiles.Add((-80, 42));
        Fill(a, -110, 43, -50, 97, '.');         // the natural cave north, to the window's top edge (y=97)
        a.Set(-91, 30, '^');                     // lava in the west wall
        a.Set(-93, 35, '.'); a.Set(-93, 36, '.'); a.Set(-92, 35, '.'); a.Set(-92, 36, '.');   // a 4-tile pocket? no: 2×2 = 4 > Tiny → kept
        a.Set(-93, 20, '.'); a.Set(-93, 21, '.');                                          // a 2-tile pocket beside the outer wall only
        a.Set(-92, 28, '.');                                                               // a 1-tile pocket one wall from A
        return a;
    }

    static void Doors()
    {
        var m = AIBaseAreaMap.Build(DoorsMap());
        var A = m.Base; var St = m.ZoneAt(-64, 33); var Cv = m.ZoneAt(-80, 60);
        Program.Check(A != null && St != null && Cv != null && A.byDoor.Contains(St.index) && A.byDoor.Contains(Cv.index) && A.doors == 2 && Cv.edge && Cv.Wide && St.Human && !Cv.Human,
            $"BASEAREA doors: A has two doors — to the storage {St?.id} (a person's trace) and to the cave {Cv?.id} (at the window's edge, wide {Cv?.Area})");
        string line = AIBaseAreaMap.ZoneLine(m, A);
        Program.Check(line.Contains("깐 바닥 63") && line.Contains("침대1") && line.Contains("주인 있음 1") && line.Contains($"문 2개→{string.Join(",", new[] { St.id, Cv.id }.OrderBy(s => AIBaseAreaMap.Ids.IndexOf(s[0])))}"),
            $"BASEAREA doors: zone A's clue line — {line}");
        Program.Check(m.ZoneAt(-92, 28) == A && A.folded >= 1 && m.ZoneAt(-93, 35) != A && m.ZoneAt(-93, 35) != null,
            $"BASEAREA doors: a 1-tile pocket one wall from A is folded into A ({A.folded} folded); a 4-tile pocket keeps its own zone");
        Program.Check(m.ZoneAt(-93, 20) == null && m.ZoneAt(-93, 21) == null && m.TinyLeft >= 1, $"BASEAREA doors (검수 약한 시험): a 2-tile pocket with no zone one wall away is in no zone (TinyLeft {m.TinyLeft})");
        Program.Check(!AIBaseAreaMap.NeedsWider(m, out _), "BASEAREA doors (검수 약한 시험): at r=64 the person's zones end inside the window, only the natural cave reaches the edge → no wider window");
        var fb = BaseAreaV2Tests.OldFallback(m, out string why);
        Program.Check(fb != null && fb.Zones.Count == 2 && fb.Zones.Contains(St.id) && !fb.Zones.Contains(Cv.id) && fb.IsInside(-69, 33) && fb.IsInside(-69, 34) && fb.IsEdge(-80, 42) && fb.Doors.SequenceEqual(new[] { (-80, 42) }),
            $"BASEAREA doors: the stand-in range = A + the storage (door 1 inside), not the cave (door 2 on the edge) — {why}");
        var only = AIBaseAreaRules.Range(m, new[] { "A" });
        Program.Check(only.Doors.Contains((-69, 33)) && only.Doors.Contains((-69, 34)) && only.Doors.Contains((-80, 42)) && !only.IsEdge(-91, 30) && !only.IsInside(-91, 30) && only.IsEdge(-91, 31),
            "BASEAREA doors: A alone → three door tiles on the edge; the lava in the wall is no edge (the wall beside it is)");
        var v = AIBaseAreaRules.Check(m, "{\"base\":[\"A\",\"" + St.id + "\"],\"unsure\":[\"" + Cv.id + "\"],\"why\":\"방과 창고\"}");
        var rg = AIBaseAreaRules.Range(m, v.Base);
        Program.Check(v.Ok && v.Unsure.SequenceEqual(new[] { Cv.id }) && !rg.IsInside(-80, 60) && rg.IsInside(-64, 33) && rg.IsInside(-69, 34) && AIBaseAreaRules.Decide(v, 1, false) == AIBaseAreaRules.Next.Accept,
            "BASEAREA doors: unsure is kept apart (not in the range); the answer is accepted");
    }

    static AreaInput EdgeMap(int r)
    {
        var a = AreaInput.Blank("w", -80, 33, r);
        Fill(a, -86, 28, -74, 38, '.'); Ring(a, -87, 27, -73, 39, '#', "Dirt");
        Obj(a, "WorkBench", "station", -80, 36);
        a.Set(-73, 33, 'D');
        Fill(a, -72, 25, -10, 45, '.');          // a natural cave east; the host lit it with torches
        Obj(a, "Torch", "light", -60, 33); Obj(a, "Torch", "light", -40, 33);
        return a;
    }

    static void Edge()
    {
        var m = AIBaseAreaMap.Build(EdgeMap(AIBaseAreaMap.Radius));
        var Cv = m.ZoneAt(-40, 30);
        bool wider = AIBaseAreaMap.NeedsWider(m, out string whyW);
        Program.Check(Cv != null && Cv.edge && Cv.Human && Cv.Wide && !wider,
            $"BASEAREA edge: r=64 — the torch-lit cave reaches the window's edge (x=-16); a map without the enclosure asks no wider window (지도 판 3: only a linked trace near the edge does, BASEAREAENCLOSE) ({whyW})");
        var v = AIBaseAreaRules.Check(m, "{\"base\":[\"A\",\"" + Cv.id + "\"],\"why\":\"횃불 동굴\"}");
        Program.Check(v.Ok && v.Wide.SequenceEqual(new[] { Cv.id }) && v.AskWider && AIBaseAreaRules.Decide(v, 1, false) == AIBaseAreaRules.Next.AskWider && AIBaseAreaRules.Decide(v, 1, true) == AIBaseAreaRules.Next.Accept,
            $"BASEAREA edge: the cave chosen at r=64 is wide → ask once more with the wider window, then accept ({string.Join("; ", v.Warnings)})");
        var m96 = AIBaseAreaMap.Build(EdgeMap(AIBaseAreaMap.WideRadius));
        var C96 = m96.ZoneAt(-40, 30);
        var v96 = AIBaseAreaRules.Check(m96, "{\"base\":[\"A\",\"" + C96.id + "\"]}");
        Program.Check(m96.Input.n == 193 && !C96.edge && C96.Area == 1323 && C96.Wide && !C96.EdgeWide && v96.Ok && v96.Wide.SequenceEqual(new[] { C96.id }) && !v96.AskWider && AIBaseAreaRules.Decide(v96, 1, true) == AIBaseAreaRules.Next.Accept && v96.Warnings.Exists(w => w.StartsWith("넓음")),
            $"BASEAREA edge: r=96 (193×193) — the cave ends inside the window ({C96.Area} tiles), over WideTiles {AIBaseAreaMap.WideTiles}: wide (검수 중간 2), accepted with the warning, no wider window");
        // still wide at r=96 (at the edge): 기지범위 v2 (M6) — asked once more at 128 (the last step), then accepted with the warning
        var a2 = EdgeMap(AIBaseAreaMap.WideRadius); Fill(a2, -72, 25, 16, 45, '.');
        var m2 = AIBaseAreaMap.Build(a2); var C2 = m2.ZoneAt(-40, 30);
        var v2 = AIBaseAreaRules.Check(m2, "{\"base\":[\"A\",\"" + C2.id + "\"]}");
        Program.Check(v2.Ok && v2.Wide.Count == 1 && v2.AskWider && AIBaseAreaRules.Decide(v2, 1, false) == AIBaseAreaRules.Next.AskWider && AIBaseAreaRules.Decide(v2, 2, true) == AIBaseAreaRules.Next.Accept && v2.Warnings.Exists(w => w.StartsWith("넓음")),
            "BASEAREA edge: still wide at r=96 → 기지범위 v2: asked wider once more (128 is the last step), accepted after it, 'wide' kept in the warnings");
        // 검수 약한 시험: the window sizes come from r alone (another r: another n and grid, nothing else to change)
        var m80 = AIBaseAreaMap.Build(EdgeMap(80)); var g80 = AIBaseAreaMap.Grid(m80);
        Program.Check(m80.Input.n == 161 && g80.Count == 41 && g80.TrueForAll(r => r.Length == 41) && AIBaseAreaMap.MapText(m80).Contains("맨 윗줄 y=113..110, 왼쪽 x=-160..-157") && AIBaseAreaMap.Prompt(m80).Contains("161×161칸"),
            "BASEAREA edge: r=80 → 161×161, a 41×41 grid, the grid header and the brief from the window (the radius is one value)");
    }

    static AreaInput IdsMap()
    {
        var a = AreaInput.Blank("w", 0, 0, AIBaseAreaMap.Radius);
        Fill(a, -2, -2, 2, 2, '.');
        int k = 0;
        for (int gx = -60; gx <= 56 && k < 80; gx += 8)
            for (int gy = -60; gy <= 56 && k < 80; gy += 8)
            {
                if (Math.Abs(gx) < 8 && Math.Abs(gy) < 8) continue;
                int w = 2 + k % 4; Fill(a, gx, gy, gx + w - 1, gy + 1, '.'); k++;   // 4, 6, 8, 10 tiles
            }
        return a;
    }

    static void Ids()
    {
        var m = AIBaseAreaMap.Build(IdsMap());
        var named = m.Zones.Where(z => z.id != "*").ToList(); var rest = m.Zones.Where(z => z.id == "*").ToList();
        int minNamed = named.Where(z => !z.hasBase).Min(z => z.Area), maxRest = rest.Count == 0 ? 0 : rest.Max(z => z.Area);
        Program.Check(named.Count == 62 && AIBaseAreaMap.MaxIds == 62 && m.Unnamed == rest.Count && rest.Count == m.Zones.Count - 62 && m.Base.id == "A" && maxRest <= minNamed && m.ById.Count == 62 && m.ById.ContainsKey("z") && m.ById.ContainsKey("9") && m.Warnings.Count == 0,
            $"BASEAREA ids: {m.Zones.Count} zones → 62 named A…Z a…z 0…9 (the base's A), the smaller {rest.Count} '*' (largest '*' {maxRest} ≤ smallest named {minNamed})");
        string text = AIBaseAreaMap.MapText(m);
        Program.Check(text.Contains($"이름 없는 구역 {rest.Count}개") && !text.Contains("\n* "), "BASEAREA ids: the '*' zones are counted, not listed");
        var v = AIBaseAreaRules.Check(m, "{\"base\":[\"A\",\"*\"]}");
        Program.Check(v.Ok && v.Unknown.SequenceEqual(new[] { "*" }) && v.Base.SequenceEqual(new[] { "A" }), "BASEAREA ids: '*' is no id to choose");
    }

    static void BadAnswers()
    {
        var m = AIBaseAreaMap.Build(DoorsMap());
        string St = m.ZoneAt(-64, 33).id;
        var v1 = AIBaseAreaRules.Check(m, "기지는 A와 B입니다.");
        Program.Check(!v1.Ok && v1.Error == "JSON 객체가 아님" && AIBaseAreaRules.Decide(v1, 1, false) == AIBaseAreaRules.Next.AskAgain && AIBaseAreaRules.Decide(v1, 2, false) == AIBaseAreaRules.Next.Fallback
                      && AIBaseAreaRules.RetryNote(v1).Contains("JSON 객체가 아님"),
            "BASEAREA bad: words, no JSON → asked again once with the error, then the stand-in");
        var v2 = AIBaseAreaRules.Check(m, "{\"base\":[\"Q9\",\"ZZ\"],\"why\":\"?\"}");
        Program.Check(!v2.Ok && v2.Unknown.SequenceEqual(new[] { "Q9", "ZZ" }) && v2.Error.Contains("Q9"), $"BASEAREA bad: only unknown ids → failure ({v2.Error})");
        var v3 = AIBaseAreaRules.Check(m, "{\"base\":[\"" + St + "\",\"Q9\"],\"unsure\":[\"A\"],\"why\":\"창고\"}");
        Program.Check(v3.Ok && v3.Base.SequenceEqual(new[] { St }) && !v3.AddedBase && v3.Unknown.SequenceEqual(new[] { "Q9" }) && v3.Unsure.Contains("A") && v3.Warnings.Count == 1,
            $"BASEAREA bad: an unknown id dropped; 기지범위 v2: the base point's zone not put back (it stays unsure as answered) ({string.Join("; ", v3.Warnings)})");
        var v4 = AIBaseAreaRules.Check(m, "```json\n{\"base\": [\"A\", \"A\", \" " + St + " \"], \"why\": \"x\"}\n```");
        Program.Check(v4.Ok && v4.Base.SequenceEqual(new[] { "A", St }) && v4.Why == "x", "BASEAREA bad: a code fence round the JSON, a repeated id and spaces are read");
        var v5 = AIBaseAreaRules.Check(m, "{\"base\":\"A\"}"); var v6 = AIBaseAreaRules.Check(m, "{\"base\":[]}"); var v7 = AIBaseAreaRules.Check(m, ""); var v8 = AIBaseAreaRules.Check(m, "{\"base\":[\"a\"]}");
        Program.Check(!v5.Ok && v6.Ok && v6.Empty && v6.Base.Count == 0 && AIBaseAreaRules.Decide(v6, 1, false) == AIBaseAreaRules.Next.Accept && !v7.Ok && v7.Error == "빈 답" && (m.ById.ContainsKey("a") ? v8.Ok : !v8.Ok),
            "BASEAREA bad: base not a list, an empty answer fail; 기지범위 v2: an empty base is an answer (Empty, accepted); ids are case-sensitive (a ≠ A)");
        Program.Check(AIBaseAreaRules.Decide(null, 1, false) == AIBaseAreaRules.Next.AskAgain && AIBaseAreaRules.AskMax == 2, "BASEAREA bad: no answer text counts as a bad answer (a failed call is S4's own retry, not Decide: 검수 낮음 4)");
    }

    static void Fallbacks()
    {
        // the base point in a wall: no zone → no range, the radius rule
        var a = DoorsMap(); a.baseX = -91; a.baseY = 33;
        var m = AIBaseAreaMap.Build(a);
        var fb = BaseAreaV2Tests.OldFallback(m, out string why);
        var v = AIBaseAreaRules.Check(m, "{\"base\":[\"A\"]}");
        Program.Check(m.Base == null && fb == null && why.Contains("반경 20") && AIBaseAreaRules.RadiusRule == 20f && v.Ok && !v.AddedBase,
            $"BASEAREA fallback: the base point in a wall → no stand-in range, the radius rule ({why})");
        // not loaded: the base tile '?' → wait (기지범위 v2: the 5% gate is gone — '?' is masked on purpose, the zones say it)
        var u = DoorsMap(); u.Set(-80, 33, '?');
        var u2 = DoorsMap(); Fill(u2, -144, -31, -144 + 128, -31 + 8, '?');   // 9 rows of 129 = 7%
        var u3 = DoorsMap(); u3.unloaded = 900;
        bool j1 = AIBaseAreaMap.CanJudge(u, out string w1), j2 = AIBaseAreaMap.CanJudge(u2, out string w2), j3 = AIBaseAreaMap.CanJudge(u3, out _);
        Program.Check(!j1 && j2 && j3 && AIBaseAreaMap.CanJudge(DoorsMap(), out _),
            $"BASEAREA fallback: the base tile not loaded → no judging; 7% '?' and unloaded 900 are judged now (v2) ({w1}; {w2})");
        // a wide human zone by a door is not taken by the stand-in (the torch-lit cave)
        var me = AIBaseAreaMap.Build(EdgeMap(AIBaseAreaMap.Radius));
        var fe = BaseAreaV2Tests.OldFallback(me, out string whyE);
        Program.Check(fe != null && fe.Zones.SequenceEqual(new[] { "A" }) && fe.IsEdge(-73, 33), $"BASEAREA fallback: a wide cave with torches by the door is left out ({whyE})");
    }

    static void InputJson()
    {
        var a = DoorsMap(); a.hasHost = true; a.hostX = -78; a.hostY = 31; a.scenes.Add(new AreaScene { name = "Dirt\"Ruins\"1", x = -40, y = 10 }); a.unloaded = 3; a.source = "save";
        string t = AreaInput.Write(a);
        bool ok = AreaInput.TryRead(t, out var b, out string why);
        Program.Check(ok && AreaInput.Write(b) == t && AIBaseAreaMap.MapHash(b) == AIBaseAreaMap.MapHash(a) && b.objects.Count == a.objects.Count && b.objects.Exists(o => o.claimed) && b.scenes[0].name == "Dirt\"Ruins\"1" && b.n == 129 && b.loX == -144 && b.loY == -31,
            $"BASEAREA input: area-input v1 written and read back the same (n 129, lo (-144,-31), {t.Length} chars) {why}");
        var c = DoorsMap(); c.Set(-80, 30, 'X');
        bool badCode = !AreaInput.TryRead(AreaInput.Write(c), out _, out string w1);
        bool badV = !AreaInput.TryRead(t.Replace("{\"v\":1,", "{\"v\":2,"), out _, out string w2);
        bool badRows = !AreaInput.TryRead(t.Replace("\"lo\":{\"x\":-144,\"y\":-31},\"n\":129", "\"lo\":{\"x\":-144,\"y\":-31},\"n\":128"), out _, out string w3);
        bool badBase = !AreaInput.TryRead(t.Replace("\"x\":-80,\"y\":33}", "\"x\":80,\"y\":33}"), out _, out string w4);
        Program.Check(badCode && badV && badRows && badBase && !AreaInput.TryRead("nope", out _, out _), $"BASEAREA input: out of shape fails ({w1}; {w2}; {w3}; {w4})");
        var d = DoorsMap(); d.Set(-63, 33, '=');
        Program.Check(AIBaseAreaMap.MapHash(d) != AIBaseAreaMap.MapHash(DoorsMap()), "BASEAREA input: one tile changed → another map hash");
    }

    static void AreasJson()
    {
        var m = AIBaseAreaMap.Build(DoorsMap());
        string St = m.ZoneAt(-64, 33).id;
        var v = AIBaseAreaRules.Check(m, "{\"base\":[\"" + St + "\",\"Q\"],\"unsure\":[\"" + m.ZoneAt(-80, 60).id + "\"],\"why\":\"방 \\\"창고\\\"\\n둘\"}");
        var rg = AIBaseAreaRules.Range(m, v.Base);
        var rec = AIBaseAreaRules.Record(m, rg, v, "claude", "claude-opus-5-5", 1794621999);
        rec.Notes.Add(new AreaNote { Unix = 1, By = "호스트", Text = "동쪽 창고도 기지" });
        rec.Openings.Add(new AreaOpening { X = -70, Y = 33, Unix = 2, By = "gpt", Why = "광석", After = "close", State = "closed" });
        var set = new AIBaseAreaSet(); set.Put(rec);
        string t = set.Write();
        bool ok = AIBaseAreaSet.TryRead(t, out var back);
        var r2 = ok ? back.Find("base") : null;
        var range2 = r2?.ToRange();
        Program.Check(ok && back.Write() == t && r2.InsideTiles().SetEquals(rg.Inside) && range2.Edge.SequenceEqual(rg.Edge) && range2.Doors.SequenceEqual(rg.Doors) && r2.Why == "방 \"창고\"\n둘"
                      && r2.Unsure.Count == 1 && r2.Warnings.Count == 1 && r2.MapHash == AIBaseAreaMap.MapHash(m.Input) && r2.PromptRev == AIBaseAreaMap.PromptRev && r2.PromptRev == 7 && r2.Model == "claude-opus-5-5"
                      && r2.Notes[0].Text == "동쪽 창고도 기지" && r2.Openings[0].After == "close" && rec.Inside.Count < rg.Inside.Count,
            $"BASEAREA areas: base-areas.json v1 written and read back the same ({t.Length} chars, inside {rg.Inside.Count} tiles in {rec.Inside.Count} row runs)");
        Program.Check(!AIBaseAreaSet.TryRead(t.Replace("{\"version\":1,", "{\"version\":2,"), out _) && !AIBaseAreaSet.TryRead(t.Replace("\"inside\":[[", "\"inside\":[[\"x\","), out _) && !AIBaseAreaSet.TryRead("", out _)
                      && AIBaseAreaSet.TryRead("{\"version\":1,\"bases\":[]}", out var empty) && empty.Bases.Count == 0,
            "BASEAREA areas: another version or a broken run fails the read; an empty v1 reads");
        // a new judgement of the same base keeps the host's notes and openings
        var rec2 = AIBaseAreaRules.Record(m, BaseAreaV2Tests.OldFallback(m, out _), null, "", "", 5);
        back.Put(rec2);
        Program.Check(back.Bases.Count == 1 && back.Find("base").Source == "fallback" && back.Find("base").Notes.Count == 1 && back.Find("base").Openings.Count == 1,
            "BASEAREA areas: a later judgement replaces the base's record, the host's notes and the openings stay");
        Program.Check(AIBaseAreaSet.RelPath("g") == System.IO.Path.Combine("AIPlayers", "g", "base-areas.json") && AIBaseAreaSet.FileName != AIWorldBaseSet.FileName,
            "BASEAREA areas: AIPlayers/<world>/base-areas.json, beside bases.json (not it)");
    }

    static void Store()
    {
        var files = new Dictionary<string, string>(); var log = new List<string>(); bool fail = false;
        var io = new AIBaseAreaFiles
        {
            Exists = f => files.ContainsKey(f),
            Read = f => { if (fail) throw new System.IO.IOException("locked"); return files[f]; },
            Write = (f, s) => files[f] = s,
            Replace = (tmp, f) => { files[f] = files[tmp]; files.Remove(tmp); },
            Move = (a, b) => { files[b] = files[a]; files.Remove(a); },
            Log = log.Add,
        };
        const string P = "base-areas.json";
        var r0 = AIBaseAreaStore.TryLoad(P, io, out var s0);
        var m = AIBaseAreaMap.Build(K3nMap());
        s0.Put(AIBaseAreaRules.Record(m, AIBaseAreaRules.Range(m, new[] { "A" }), null, "claude", "m", 1));
        bool saved = AIBaseAreaStore.Save(P, s0, io);
        var r1 = AIBaseAreaStore.TryLoad(P, io, out var s1);
        Program.Check(r0 == AIBaseAreaStore.Load.None && s0 != null && saved && !files.ContainsKey(P + ".tmp") && r1 == AIBaseAreaStore.Load.Read && s1.Bases.Count == 1 && s1.Find("base").InsideTiles().Count == 169,
            "BASEAREA store: no file → an empty set; saved through path.tmp; read back");
        fail = true;
        var r2 = AIBaseAreaStore.TryLoad(P, io, out var s2);
        fail = false;
        Program.Check(r2 == AIBaseAreaStore.Load.Unreadable && s2 == null && files.ContainsKey(P) && log.Exists(l => l.Contains("not written over")),
            "BASEAREA store: an IO failure → Unreadable (nothing kept, the file not written over, read again later)");
        string good = files[P];
        files[P] = "{\"version\":1,\"bases\":[{\"id\":"; var r3 = AIBaseAreaStore.TryLoad(P, io, out var s3);
        Program.Check(r3 == AIBaseAreaStore.Load.None && s3.Bases.Count == 0 && files.ContainsKey(P + ".bad") && !files.ContainsKey(P), "BASEAREA store: a cut file is kept as .bad, the set starts empty");
        files.Clear(); files[P + ".tmp"] = good; var r4 = AIBaseAreaStore.TryLoad(P, io, out var s4);
        Program.Check(r4 == AIBaseAreaStore.Load.Read && s4.Bases.Count == 1 && files.ContainsKey(P) && !files.ContainsKey(P + ".tmp"), "BASEAREA store: a whole path.tmp beside no file (a save cut short) is taken");
        var bad = new AIBaseAreaFiles { Exists = f => false, Write = (f, s) => throw new UnauthorizedAccessException("ro"), Log = log.Add };
        Program.Check(!AIBaseAreaStore.Save(P, s4, bad) && log.Exists(l => l.Contains("not saved")), "BASEAREA store: a failed save says false and logs");
    }

    // a busy base world: the k3n room, a door to a storage room, ruins by a door, two caves to the edges, 40 rock pockets
    public static AreaInput BusyMap()
    {
        var a = AreaInput.Blank("busy", -80, 33, AIBaseAreaMap.Radius);
        a.hasHost = true; a.hostX = -80; a.hostY = 30;
        var rnd = new Random(7);
        for (int i = 0; i < 40; i++)
        {
            int x = -140 + rnd.Next(120), y = -27 + rnd.Next(120), w = 2 + rnd.Next(7), h = 2 + rnd.Next(5);
            if (Math.Abs(x + 80) < 45 && Math.Abs(y - 33) < 25) continue;
            Fill(a, x, y, x + w - 1, y + h - 1, '.');
        }
        Ring(a, -87, 25, -73, 39, '#', "Dirt"); Ring(a, -88, 24, -72, 40, '#', "Dirt");
        Fill(a, -86, 26, -74, 38, '.'); Fill(a, -84, 30, -76, 36, '=');
        Obj(a, "WorkBench", "station", -82, 35); Obj(a, "Furnace", "station", -78, 35); Obj(a, "Anvil", "station", -80, 37);
        Obj(a, "WoodenChest", "chest", -84, 30); Obj(a, "WoodenChest", "chest", -76, 30); Obj(a, "Torch", "light", -80, 28); Obj(a, "Bed", "bed", -85, 37, claimed: true);
        a.Set(-72, 33, 'D'); a.Set(-73, 33, 'D');
        Fill(a, -71, 28, -62, 38, '.'); Ring(a, -72, 27, -61, 39, 'B'); a.Set(-72, 33, 'D');
        Obj(a, "WoodenChest", "chest", -64, 35); Obj(a, "WoodenChest", "chest", -64, 31); Obj(a, "Torch", "light", -66, 37);
        Fill(a, -105, 28, -91, 38, '.'); Ring(a, -106, 27, -90, 39, 'S', "DesertTemple"); a.Set(-90, 33, 'D'); a.Set(-89, 33, 'D'); a.Set(-88, 33, 'D'); a.Set(-87, 33, 'D');
        Obj(a, "ScarabChest", "chest", -100, 35, scene: true); Obj(a, "TempleTorch", "light", -95, 30, scene: true); Obj(a, "TempleTorch", "light", -95, 36, scene: true);
        a.scenes.Add(new AreaScene { name = "DesertTemple1", x = -97, y = 33 }); a.scenes.Add(new AreaScene { name = "DirtRuins1", x = -40, y = 80 });
        Fill(a, -60, 45, -20, 97, '.'); Fill(a, -144, -31, -110, 10, '.');
        Fill(a, -50, -10, -30, 5, '.'); Obj(a, "Torch", "light", -40, 0);
        for (int x = -140; x <= -20; x += 9) for (int y = -25; y <= 95; y += 7) if (a.At(x, y) == '#') a.tilesets[AreaInput.TileKey(x, y)] = (x + y) % 2 == 0 ? "Stone" : "Clay";
        return a;
    }

    // tokens ≈ the CJK characters + the other characters / 3 (Claude's tokenizer is not here offline: 'ant' and an API key are not
    // used by the tests); the grid's letter runs and the numbers make the ASCII part dearer than English prose, so /3, not /4
    public static int TokenGuess(string s, out int cjk, out int other)
    {
        cjk = 0; other = 0;
        foreach (char c in s) { if (c >= 0x1100 && c <= 0xD7AF || c >= 0x3000 && c <= 0x9FFF) cjk++; else other++; }
        return cjk + (other + 2) / 3;
    }

    static void PromptSize()
    {
        var m = AIBaseAreaMap.Build(BusyMap());
        string p = AIBaseAreaMap.Prompt(m, new[] { "동쪽 창고도 기지" });
        int named = m.Zones.Count(z => z.id != "*"), tok = TokenGuess(p, out int cjk, out int other);
        var grid = AIBaseAreaMap.Grid(m);
        Program.Check(grid.Count == 33 && grid.TrueForAll(r => r.Length == 33) && grid.Exists(r => r.Contains("@")),
            "BASEAREA prompt: the coarse grid is 33×33 for r=64 (4×4 tiles a letter), the base point '@'");
        Program.Check(tok <= 4000 && named >= 20,
            $"BASEAREA prompt: the busy map's prompt is {p.Length} chars ({cjk} Hangul, {other} other), {named} named zones + {m.Unnamed} '*' — about {tok} tokens (target 2~4k)");
        // the most zone lines a map can have (52 named, the Ids map): still within the target
        var full = AIBaseAreaMap.Build(IdsMap());
        string pf = AIBaseAreaMap.Prompt(full);
        int tokF = TokenGuess(pf, out int cjkF, out int otherF);
        Program.Check(tokF <= 4000 && full.Zones.Count(z => z.id != "*") == 62,
            $"BASEAREA prompt: with every id used (62 named + {full.Unnamed} '*') the prompt is {pf.Length} chars ({cjkF} Hangul, {otherF} other) — about {tokF} tokens");
    }

    // S1 changes no behaviour: no file outside the two new Core files names them
    // 기지범위LLM S2: … but the S2 read (AIBaseAreaRead.cs, Core/AIBaseAreaScan.cs), which only '/ai basearea dump' reaches
    // (BASEAREAREAD wiring checks that)
    static void NotWired()
    {
        string dir = System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var users = new List<string>();
        foreach (var f in System.IO.Directory.GetFiles(dir, "*.cs", System.IO.SearchOption.AllDirectories))
        {
            string name = System.IO.Path.GetFileName(f);
            if (name == "AIBaseAreaMap.cs" || name == "AIBaseAreaEnclose.cs" || name == "AIBaseAreaStop.cs" || name == "AIBaseAreaRecheck.cs" || name == "AIBaseAreaGrow.cs" || name == "AIBaseAreaRules.cs" || name == "AIBaseAreaRead.cs" || name == "AIBaseAreaScan.cs" || name == "AIBaseAreaFlow.cs" || name == "AIBaseAreaAsk.cs" || name == "AIBaseAreaWatch.cs" || name == "AIBaseArea.cs") continue;   // S4 C1 · C2 · C3: the flow, asking and watch rules (Core; BASEAREAFLOW · BASEAREAASK · BASEAREAWATCH check nothing calls them)
            // 기지 설계 ①단계 B1~B4 (2026-11-15): the base-plan Core reads the S1 shapes (AreaInput, AIBaseAreaFiles); it is Core
            // (no behaviour) and no game file reaches it yet (BASEPLAN … not wired checks that)
            // 기지 넓히기 1차 X1 (plan-6 3.1): the widen Core (AIBaseWiden · AIBaseWidenData) reads the judged map's doors and open tiles (AreaInput, AIBaseAreaMap.IsOpen) for a job's snapshot — Core, no behaviour of its own
            if (f.Contains(System.IO.Path.DirectorySeparatorChar + "Core" + System.IO.Path.DirectorySeparatorChar) && (name.StartsWith("AIBasePlan", StringComparison.Ordinal) || name.StartsWith("AIBaseDig", StringComparison.Ordinal) || name.StartsWith("AIBaseWiden", StringComparison.Ordinal) || name == "AIPlacedWalls.cs" || name == "AIPlacedObjects.cs" || name == "AIFarmPlanRules.cs" || name == "AIFarmPlots.cs" || name == "AIWorldBook.cs")) continue;   // the farm ledger (Core AIFarmPlots) and generic world book (Core AIWorldBook) load files through the shared AIBaseAreaFiles
            // 기지 설계 B8a: the base design's game state (Scripts/AIBasePlan.cs, by its path) reads the S1 shapes (AreaInput, AIBaseAreaFiles, AIBaseAreaMap)
            if (BasePlanSources.IsFile(dir, f, "AIBasePlan.cs", "AIBasePlan.Judge.cs")) continue;
            // 기지 설계 ②단계 N0: the placed-object book (Scripts/AIPlacedObjectBook.cs) drops its rows by the base design's read (AreaInput) — from AIBasePlan.ReadDone only (PLACEDOBJ wiring)
            if (string.Equals(System.IO.Path.GetFullPath(f), System.IO.Path.GetFullPath(System.IO.Path.Combine(dir, "AIPlacedObjectBook.cs")), StringComparison.OrdinalIgnoreCase)) continue;
            string s = System.IO.File.ReadAllText(f);
            // 검수 약한 시험: every type name of the two files
            foreach (var t in new[] { "AIBaseAreaMap", "AIBaseAreaRules", "AIBaseAreaStore", "AIBaseAreaSet", "AIBaseAreaFiles", "AreaInput", "AreaObject", "AreaScene", "AreaZone", "AreaDoor", "AreaMap", "AreaVerdict", "AreaRange", "AreaRecord", "AreaNote", "AreaOpening", "AreaMoat" })
                if (System.Text.RegularExpressions.Regex.IsMatch(s, @"\b" + t + @"\b")) { users.Add(name + ":" + t); break; }
        }
        Program.Check(users.Count == 0, $"BASEAREA wiring: nothing in the mod calls the S1 code but the S2 dump ({string.Join(",", users)})");
    }

    // ------------------------------------------------------------------ 검수 반영 (review-s1.md): one check (or more) per finding

    static AreaInput PocketsMap(int pockets, bool torches, int r = AIBaseAreaMap.Radius)
    {
        var a = AreaInput.Blank("w", 0, 0, r);
        Fill(a, -3, -3, 3, 3, '.');                       // the base room A, 49 tiles
        a.Set(4, 0, 'D'); Fill(a, 5, -1, 6, 1, '.');      // a door (4,0) to a 6-tile closet …
        Obj(a, "WoodenChest", "chest", 5, 0); Obj(a, "WoodenChest", "chest", 6, 0);   // … with two chests (review probe [3])
        int k = 0;
        for (int gx = -60; gx <= 54 && k < pockets; gx += 6)
            for (int gy = -60; gy <= 54 && k < pockets; gy += 6)
            {
                if (Math.Abs(gx) < 12 && Math.Abs(gy) < 12) continue;
                Fill(a, gx, gy, gx + 3, gy + 1, '.'); if (torches) Obj(a, "Torch", "light", gx, gy); k++;   // 8 tiles
            }
        return a;
    }

    static void Review()
    {
        // 중간 1: 82 zones — the 6-tile closet with two chests by the base's door was '*' (review probe [3])
        var m1 = AIBaseAreaMap.Build(PocketsMap(80, false));
        var closet = m1.ZoneAt(5, 0);
        var v1 = AIBaseAreaRules.Check(m1, "{\"base\":[\"A\",\"" + closet.id + "\"]}");
        var r1 = AIBaseAreaRules.Range(m1, v1.Base);
        Program.Check(m1.Zones.Count == 82 && closet.id != "*" && closet.Area == 6 && closet.Human && AIBaseAreaMap.ZoneLine(m1, m1.Base).Contains("문 1개→" + closet.id)
                      && AIBaseAreaMap.MapText(m1).Contains("\n" + closet.id + ": 6칸") && v1.Ok && r1.IsInside(5, 0) && r1.IsInside(4, 0) && r1.IsEdge(7, 0) && m1.Warnings.Count == 0,
            $"BASEAREA review 중간 1: 82 zones — the 6-tile closet with two chests gets a name ({closet.id}) before the bigger rock pockets, is chosen and in the range");
        // the order: the base's, a person's, by the base's door, then the largest — a natural pocket by the base's door gets a name too
        var a2 = PocketsMap(80, false); a2.Set(-4, 0, 'D'); Fill(a2, -6, -1, -5, 1, '.');   // a 6-tile empty pocket behind a second door
        var m2 = AIBaseAreaMap.Build(a2); var pocket = m2.ZoneAt(-5, 0);
        Program.Check(pocket.id != "*" && !pocket.Human && m2.Base.byDoor.Contains(pocket.index) && m2.ZoneAt(5, 0).id != "*",
            $"BASEAREA review 중간 1: a small natural pocket a door joins to the base's zone is named ({pocket.id}) ahead of the larger pockets");
        // more person's zones than ids: the rest '*' with a warning (the Check and the record carry it)
        var m3 = AIBaseAreaMap.Build(PocketsMap(80, true));
        int humanStars = m3.Zones.Count(z => z.id == "*" && z.Human);
        var v3 = AIBaseAreaRules.Check(m3, "{\"base\":[\"A\"]}");
        Program.Check(humanStars > 0 && m3.Warnings.Count == 1 && m3.Warnings[0].Contains($"사람 흔적 구역 {humanStars}개") && v3.Warnings.Exists(w => w.StartsWith("사람 흔적 구역"))
                      && AIBaseAreaRules.Record(m3, BaseAreaV2Tests.OldFallback(m3, out _), null, "", "", 1).Warnings.Exists(w => w.StartsWith("사람 흔적 구역")),
            $"BASEAREA review 중간 1: 81 torch-lit pockets — {humanStars} person's zones left '*' are a warning in the map, the verdict and the record");
        Program.Check(AIBaseAreaMap.Legend.Contains("영문자·숫자 = 구역 이름") && AIBaseAreaMap.Grid(m1).TrueForAll(r => r.All(c => char.IsLetterOrDigit(c) || "#+?@*".IndexOf(c) >= 0)) && "#+?@*".All(c => AIBaseAreaMap.Ids.IndexOf(c) < 0),
            "BASEAREA review 중간 1: the grid's marks (# + ? @ *) are no id; the legend says letters and digits are zone names");

        // 중간 2: the torch-lit cave closes at r=96 (1323 tiles, probe [1]) — wide by size, left out of the stand-in range
        var m96 = AIBaseAreaMap.Build(EdgeMap(AIBaseAreaMap.WideRadius)); var c96 = m96.ZoneAt(-40, 30);
        var f96 = BaseAreaV2Tests.OldFallback(m96, out string why96);
        Program.Check(c96.Area == 1323 && !c96.edge && c96.Wide && c96.Human && f96 != null && f96.Zones.SequenceEqual(new[] { "A" }) && !f96.IsInside(-40, 30) && why96.Contains("넓거나 창 끝이라 뺀")
                      && AIBaseAreaMap.ZoneLine(m96, c96).Contains("넓음"),
            $"BASEAREA review 중간 2: r=96, the closed torch-lit cave of 1323 tiles is wide (told in its line), the stand-in range is A alone — {why96}");
        // a base with no walls in a big cave (141×41, probe [2]): 5781 tiles at r=96. 검수 2 반영 (HEAD 결정): with torches only it
        // is wide → the radius rule; the LLM may still choose it (a warning). With a chest and a workbench (a strong trace) the size bar
        // does not apply: the whole closed cave is the base's zone (review2 2 keeps the walled rooms; this is the rule's other side)
        var nw = AreaInput.Blank("w", 0, 0, AIBaseAreaMap.WideRadius); Fill(nw, -70, -20, 70, 20, '.'); Obj(nw, "Torch", "light", 2, 2); Obj(nw, "Torch", "light", -2, 2);
        var mn = AIBaseAreaMap.Build(nw);
        var fn = BaseAreaV2Tests.OldFallback(mn, out string whyN);
        var vn = AIBaseAreaRules.Check(mn, "{\"base\":[\"A\"]}");
        Program.Check(mn.Base.Area == 5781 && mn.Base.Wide && fn == null && whyN.Contains("반경 20") && vn.Ok && vn.Wide.SequenceEqual(new[] { "A" }) && !vn.AskWider && AIBaseAreaRules.Decide(vn, 1, true) == AIBaseAreaRules.Next.Accept,
            $"BASEAREA review 중간 2: a base without walls (5781 tiles, torches only) — no stand-in zone range ({whyN}); the LLM's answer is accepted with 'wide' in the warnings");
        Obj(nw, "WorkBench", "station", 4, 4); Obj(nw, "WoodenChest", "chest", -4, 4);
        var ms = AIBaseAreaMap.Build(nw); var fs = BaseAreaV2Tests.OldFallback(ms, out _);
        var ns = AreaInput.Blank("w", 0, 0, AIBaseAreaMap.Radius); Fill(ns, -70, -20, 70, 20, '.'); Obj(ns, "WorkBench", "station", 4, 4);
        Program.Check(ms.Base.Strong && !ms.Base.Wide && fs != null && fs.Inside.Count == 5781 && BaseAreaV2Tests.OldFallback(AIBaseAreaMap.Build(ns), out _) == null,
            "BASEAREA review2 2 (규칙의 다른 쪽): the same wall-less base with a chest and a workbench is not wide at r=96 — the stand-in range is the whole closed cave; at r=64 it reaches the window's edge → the radius rule");
        Program.Check(AIBaseAreaMap.WideTiles == 1024 && new AreaZone().Wide == false && AIBaseAreaMap.Legend.Contains($"{AIBaseAreaMap.WideTiles}칸 넘고"),
            "BASEAREA review 중간 2: the size bar is one constant (WideTiles 1024, S3.5 tunes it), told in the legend");

        // 중간 3: an unknown object (a root) in a natural cave by the base's door (probe [4]) is no person's trace
        var a4 = AreaInput.Blank("w", -80, 33, AIBaseAreaMap.Radius);
        Fill(a4, -86, 28, -74, 38, '.'); Obj(a4, "WorkBench", "station", -80, 36); a4.Set(-73, 33, 'D');
        Fill(a4, -72, 20, -50, 40, '.'); var root = Obj(a4, "Root", "object", -60, 30);
        Fill(a4, -144, 0, -130, 20, '.'); Obj(a4, "Boulder", "object", -140, 10);   // a natural cave at the window's edge with a rock
        var m4 = AIBaseAreaMap.Build(a4); var cave = m4.ZoneAt(-60, 25); string l4 = AIBaseAreaMap.ZoneLine(m4, cave);
        var f4 = BaseAreaV2Tests.OldFallback(m4, out string why4);
        Program.Check(!cave.Human && cave.Placed == 0 && cave.Other == 1 && l4.Contains("놓은 물건 0") && l4.Contains("기타 물체 1개") && f4.Zones.SequenceEqual(new[] { "A" }) && !AIBaseAreaMap.NeedsWider(m4, out _),
            $"BASEAREA review 중간 3: kind 'object' (a root, a rock) is 기타 물체 — no person's trace, not in the stand-in range, no wider window — {l4}");
        root.kind = "placeable"; var m4b = AIBaseAreaMap.Build(a4); var cb = m4b.ZoneAt(-60, 25);
        var a4c = AreaInput.Blank("w", 0, 0, 20); Fill(a4c, -5, -5, 5, 5, '.'); Obj(a4c, "Shrine", "statue", 1, 1); Obj(a4c, "Chest", "chest", 2, 2, scene: true);
        var zc = AIBaseAreaMap.Build(a4c).Base;
        Program.Check(cb.Human && cb.Placed == 1 && !zc.Human && zc.Other == 1 && zc.SceneObjects == 1 && AIBaseAreaMap.HumanKinds.SetEquals(new[] { "chest", "station", "light", "bed", "plant", "pot", "placeable" }),
            "BASEAREA review 중간 3: 'placeable' (another PlaceablePrefab) is a person's trace; a statue or a scene chest is not; HumanKinds is the list in the area-input notes");

        // 낮음 1: two JSON objects (corrected half way), a comma left out, words with braces before the JSON (probe [5a] [5c] [5b])
        var md = AIBaseAreaMap.Build(DoorsMap()); string st = md.ZoneAt(-64, 33).id;
        var x1 = AIBaseAreaRules.Check(md, "{\"base\":[\"A\",\"" + st + "\"]} 아니, 고쳐서: {\"base\":[\"A\"]}");
        var x2 = AIBaseAreaRules.Check(md, "{\"base\":[\"A\"] \"unsure\":[\"" + st + "\"]}");
        var x3 = AIBaseAreaRules.Check(md, "구역 {A}만 기지다. {\"base\":[\"A\"],\"why\":\"방\"} 끝.");
        var x4 = AIBaseAreaRules.Check(md, "{\"base\":[\"A\",],\"why\":\"x\"}");
        var x5 = AIBaseAreaRules.Check(md, "답: {\"base\":[\"A\"],\"unsure\":[],\"why\":\"중괄호 } 하나\",\"n\":-1.5e2,\"ok\":true,\"x\":null}");
        Program.Check(!x1.Ok && x1.Error == "JSON 객체가 둘 이상" && !x2.Ok && x2.Error == "JSON 문법이 틀림" && x3.Ok && x3.Base.SequenceEqual(new[] { "A" }) && x3.Why == "방" && !x4.Ok && x5.Ok && x5.Why == "중괄호 } 하나",
            $"BASEAREA review 낮음 1: one whole JSON object only — two objects ({x1.Error}), a comma left out ({x2.Error}), a trailing comma fail; words with braces round one object read");

        // 낮음 2: a '?' tile in the room's wall (probe [6]) — not edge, but counted and warned in the record
        var a6 = K3nMap(); a6.Set(-87, 33, '?');
        var m6 = AIBaseAreaMap.Build(a6); var r6 = AIBaseAreaRules.Range(m6, new[] { "A" });
        var rec6 = AIBaseAreaRules.Record(m6, r6, AIBaseAreaRules.Check(m6, "{\"base\":[\"A\"]}"), "", "", 1);
        Program.Check(AIBaseAreaMap.CanJudge(a6, out _) && r6.Edge.Count == 51 && !r6.IsEdge(-87, 33) && r6.Unloaded == 1 && rec6.Warnings.Exists(w => w.Contains("로드 안 된 칸 1개")),
            "BASEAREA review 낮음 2: a '?' in the base's wall is no edge tile; the range counts it and the record warns (S4 judges again once loaded)");

        // 낮음 3: a broken file beside a whole path.tmp (probe [10]) — the tmp is taken, as bases.json
        var files = new Dictionary<string, string>();
        var io = new AIBaseAreaFiles { Exists = files.ContainsKey, Read = f => files[f], Write = (f, s) => files[f] = s, Replace = (t, f) => { files[f] = files[t]; files.Remove(t); }, Move = (x, y) => { files[y] = files[x]; files.Remove(x); }, Log = _ => { } };
        var set = new AIBaseAreaSet(); var mk = AIBaseAreaMap.Build(K3nMap()); set.Put(AIBaseAreaRules.Record(mk, AIBaseAreaRules.Range(mk, new[] { "A" }), null, "", "", 1));
        files["p"] = "garbage"; files["p.tmp"] = set.Write();
        var l3 = AIBaseAreaStore.TryLoad("p", io, out var s3);
        Program.Check(l3 == AIBaseAreaStore.Load.Read && s3.Bases.Count == 1 && files.ContainsKey("p.bad") && files.ContainsKey("p") && !files.ContainsKey("p.tmp"),
            "BASEAREA review 낮음 3: a broken file is kept as .bad and the whole .tmp beside it is read");

        // 낮음 5: a stand-in range keeps its reason in the record (probe [12])
        var rf = BaseAreaV2Tests.OldFallback(md, out string whyF);
        var recF = AIBaseAreaRules.Record(md, rf, null, "", "", 1);
        var recV = AIBaseAreaRules.Record(md, rf, AIBaseAreaRules.Check(md, "x"), "", "", 1);
        Program.Check(recF.Why == whyF && whyF.StartsWith("임시 범위") && recV.Why == whyF && recF.Source == "fallback",
            $"BASEAREA review 낮음 5: the stand-in record's why is its reason ({recF.Why})");

        // 낮음 6: Build(null) is null, as the other entries
        Program.Check(AIBaseAreaMap.Build(null) == null && BaseAreaV2Tests.OldFallback(null, out _) == null && !AIBaseAreaMap.NeedsWider(null, out _) && !AIBaseAreaRules.Check(null, "{}").Ok,
            "BASEAREA review 낮음 6: null in → null / false out at every entry");

        // 검수 '빠진 경우': water is open, a fence and the unloaded part zones, the grid's '+' and letters, the host is not in the hash, 5%
        var wm = AreaInput.Blank("w", 0, 0, 20); Fill(wm, -6, -2, 6, 2, '.'); Fill(wm, -1, -2, 1, 2, '~'); Fill(wm, 3, -2, 3, 2, 'f'); Fill(wm, -4, -2, -4, 2, '?');
        var mw = AIBaseAreaMap.Build(wm);
        Program.Check(mw.ZoneAt(0, 0) == mw.Base && mw.Base.Area == 30 && mw.ZoneAt(5, 0) != null && mw.ZoneAt(5, 0) != mw.Base && mw.ZoneAt(-5, 0) != null && mw.ZoneAt(-5, 0) != mw.Base && mw.ZoneAt(3, 0) == null && mw.Base.wallF == 5,
            "BASEAREA review 빠진 경우: water belongs to the zone; a fence line and an unloaded line split zones");
        var gk = AIBaseAreaMap.Grid(AIBaseAreaMap.Build(K3nMap()));
        var gd = AIBaseAreaMap.Grid(md);
        Program.Check(gk[(97 - 33) / 4][(-80 + 144) / 4] == '@' && gk[(97 - 30) / 4][(-84 + 144) / 4] == 'A' && gd.Exists(r => r.Contains('+')) && gd[(97 - 33) / 4][(-64 + 144) / 4] == st[0] && gd[(97 - 60) / 4][(-80 + 144) / 4] == md.ZoneAt(-80, 60).id[0],
            "BASEAREA review 빠진 경우: the grid has '@' at the base, the room's letter beside it, '+' at a door, the storage's and the cave's letters where they lie");
        var h1 = DoorsMap(); var h2 = DoorsMap(); h2.hasHost = true; h2.hostX = -75; h2.hostY = 30;
        var q1 = DoorsMap(); Fill(q1, -144, -31, -144 + 127, -31 + 5, '?'); q1.Set(-144, -25, '?'); for (int i = 0; i < 64; i++) q1.Set(-144 + i, -25, '?');   // 6×128 + 64 = 832
        var q2 = DoorsMap(); Fill(q2, -144, -31, -144 + 127, -31 + 5, '?'); for (int i = 0; i < 65; i++) q2.Set(-144 + i, -25, '?');                          // 833
        int Q(AreaInput a) { int n = 0; foreach (var r in a.rows) foreach (char c in r) if (c == '?') n++; return n; }
        Program.Check(AIBaseAreaMap.MapHash(h1) == AIBaseAreaMap.MapHash(h2) && Q(q1) == 832 && Q(q2) == 833 && AIBaseAreaMap.CanJudge(q1, out _) && AIBaseAreaMap.CanJudge(q2, out _),
            "BASEAREA review 빠진 경우: the host's place is not in the map hash; 832 and 833 of 16641 unloaded are both judged (기지범위 v2: no 5% gate)");
        // the prompt at r=96 (the busy world read wider) stays within the target
        var bw = BusyMap(); var big = AreaInput.Blank("busy", -80, 33, AIBaseAreaMap.WideRadius);
        for (int y = bw.loY; y < bw.loY + bw.n; y++) for (int x = bw.loX; x < bw.loX + bw.n; x++) big.Set(x, y, bw.At(x, y));
        foreach (var o in bw.objects) big.objects.Add(o); foreach (var s in bw.scenes) big.scenes.Add(s); foreach (var kv in bw.tilesets) big.tilesets[kv.Key] = kv.Value;
        var mb = AIBaseAreaMap.Build(big); string pb = AIBaseAreaMap.Prompt(mb); int tb = TokenGuess(pb, out int cb2, out int ob2);
        Program.Check(tb <= 4000 && AIBaseAreaMap.Grid(mb).Count == 49,
            $"BASEAREA review 약한 시험: the busy world at r=96 (49×49 grid, {mb.Zones.Count(z => z.id != "*")} named) — {pb.Length} chars ({cb2} Hangul, {ob2} other), about {tb} tokens");
    }

    // ------------------------------------------------------------------ 검수 2 반영 (review-s1-2.md, HEAD 결정)

    static void Review2()
    {
        // 1. a digit id answered as a JSON number (probe2 [A]) is read as that id; any other element is dropped and said
        var m = AIBaseAreaMap.Build(IdsMap());
        var z3 = m.ById["3"]; var z4 = m.ById["4"];
        var v = AIBaseAreaRules.Check(m, "{\"base\":[\"A\",3],\"unsure\":[4]}");
        Program.Check(v.Ok && v.Base.SequenceEqual(new[] { "A", "3" }) && v.Unsure.SequenceEqual(new[] { "4" }) && v.Warnings.Exists(w => w == "숫자로 온 구역 이름을 글자로 읽음: 3,4")
                      && AIBaseAreaRules.Range(m, v.Base).IsInside(z3.tiles[0].x, z3.tiles[0].y) && !AIBaseAreaRules.Range(m, v.Base).IsInside(z4.tiles[0].x, z4.tiles[0].y),
            $"BASEAREA review2 1: {{\"base\":[\"A\",3],\"unsure\":[4]}} → zone 3 in the range, 4 unsure ({string.Join("; ", v.Warnings)})");
        var v2 = AIBaseAreaRules.Check(m, "{\"base\":[\"A\",true,{\"id\":\"B\"},null,1.5,[\"C\"],12]}");
        Program.Check(v2.Ok && v2.Base.SequenceEqual(new[] { "A" }) && v2.Warnings.Exists(w => w == "구역 이름이 아닌 원소 버림: true, {객체}, null, 1.5, [목록]") && v2.Unknown.SequenceEqual(new[] { "12" }),
            $"BASEAREA review2 1: true, an object, null, 1.5, a list are dropped with a warning; 12 is read as the unknown id '12' ({string.Join("; ", v2.Warnings)})");
        Program.Check(AIBaseAreaMap.Prompt(m).Contains("숫자라도 따옴표로") && AIBaseAreaMap.PromptRev >= 3, "BASEAREA review2 1: the brief asks for digit ids in quotes (PromptRev 3+)");
        Program.Check(AIBaseAreaMap.Prompt(m).Contains("일군 땅에 작물을 심은 공간(화분·밭)은 문이 없어도 호스트가 만든 밭이다") && AIBaseAreaMap.Prompt(m).Contains("자연 식물은 '기타 물체'로") && AIBaseAreaMap.PromptRev == 7,
            "BASEAREA S3.5: the brief counts a sealed field of crops on tilled ground (화분·밭) as base without a door; wild plants are 기타 물체 (PromptRev 5 since 기지범위 v2; 7 since 구현 3: the core room always in)");

        // 2. a walled 40×30 base room with a chest and a workbench (probe2 [B]) is no wide zone; it is the stand-in range
        var a = AreaInput.Blank("w", 0, 0, AIBaseAreaMap.WideRadius);
        Fill(a, -20, -15, 19, 14, '='); Ring(a, -21, -16, 20, 15, 'B');
        Obj(a, "WorkBench", "station", 2, 2); Obj(a, "WoodenChest", "chest", -2, 2);
        var mr = AIBaseAreaMap.Build(a); var fr = BaseAreaV2Tests.OldFallback(mr, out string whyR);
        Program.Check(mr.Base.Area == 1200 && mr.Base.Strong && !mr.Base.Wide && fr != null && fr.Inside.Count == 1200 && fr.IsEdge(-21, 0) && fr.IsEdge(-21, 14) && !AIBaseAreaMap.ZoneLine(mr, mr.Base).Contains("넓음")
                      && AIBaseAreaRules.Check(mr, "{\"base\":[\"A\"]}").Wide.Count == 0,
            $"BASEAREA review2 2: a 40×30 B-walled room with a chest and a workbench (1200 tiles) is not wide — the stand-in range holds it ({whyR})");
        // a 1200-tile storage hall with a chest behind the base's door (probe2 [C]) is in the stand-in range
        var h = AreaInput.Blank("w", 0, 0, AIBaseAreaMap.WideRadius);
        Fill(h, -3, -3, 3, 3, '.'); Obj(h, "WorkBench", "station", 0, 2); h.Set(4, 0, 'D');
        Fill(h, 5, -15, 44, 14, '='); Obj(h, "WoodenChest", "chest", 20, 0);
        var mh = AIBaseAreaMap.Build(h); var hall = mh.ZoneAt(20, 5); var fh = BaseAreaV2Tests.OldFallback(mh, out string whyH);
        Program.Check(hall.Area == 1200 && !hall.Wide && fh != null && fh.Zones.Contains(hall.id) && fh.IsInside(4, 0) && fh.IsInside(44, 14),
            $"BASEAREA review2 2: a 1200-tile storage hall with a chest behind the door is in the stand-in range ({whyH})");
        // the torch-lit cave of 1323 tiles (lights only: no strong trace) stays wide
        var c96 = AIBaseAreaMap.Build(EdgeMap(AIBaseAreaMap.WideRadius)).ZoneAt(-40, 30);
        Program.Check(c96.Area == 1323 && c96.Human && !c96.Strong && c96.Wide, "BASEAREA review2 2: the torch-lit cave (1323 tiles, torches only) is still wide");
        Program.Check(AIBaseAreaMap.StrongKinds.SetEquals(AIBaseAreaMap.HumanKinds.Where(k => k != "light")) && AIBaseAreaMap.Legend.Contains("횃불 말고는 놓은 물건이 없음"),
            "BASEAREA review2 2: the strong kinds are the person's kinds but light; the legend says the rule");

        // 3. a narrow torch-lit tunnel from the base's door to the window's edge (probe2 [D], 180 tiles) is never in the stand-in range
        var t = AreaInput.Blank("w", 0, 0, AIBaseAreaMap.WideRadius);
        Fill(t, -3, -3, 3, 3, '.'); Obj(t, "WorkBench", "station", 0, 2); t.Set(4, 0, 'D');
        Fill(t, 5, 0, 96, 1, '.'); Obj(t, "Torch", "light", 30, 0); Obj(t, "Torch", "light", 60, 0);
        var mt = AIBaseAreaMap.Build(t); var tun = mt.ZoneAt(50, 1); var ft = BaseAreaV2Tests.OldFallback(mt, out string whyT);
        Program.Check(tun.edge && tun.Human && !tun.Wide && tun.Area == 184 && ft != null && ft.Zones.SequenceEqual(new[] { "A" }) && !ft.IsInside(50, 1) && ft.Doors.Contains((4, 0)) && whyT.Contains("창 끝")
                      && !AIBaseAreaMap.ZoneLine(mt, tun).Contains("넓음"),
            $"BASEAREA review2 3: the narrow torch tunnel to the window's edge ({tun.Area} tiles) is left out of the stand-in range, its line shows no 'wide' ({whyT})");
        // the base point's own zone at the window's edge → the radius rule
        var e = AreaInput.Blank("w", 0, 0, AIBaseAreaMap.Radius); Fill(e, -3, -1, 64, 1, '.'); Obj(e, "WoodenChest", "chest", 0, 0);
        var me = AIBaseAreaMap.Build(e); var fe = BaseAreaV2Tests.OldFallback(me, out string whyE);
        Program.Check(me.Base.edge && !me.Base.Wide && fe == null && whyE.Contains("창 끝") && whyE.Contains("반경 20"),
            $"BASEAREA review2 3: the base point's zone at the window's edge → no stand-in zone range ({whyE})");
    }

    static void ProtectedGatherWall()
    {
        var m = AIBaseAreaMap.Build(K3nMap());
        var rg = AIBaseAreaRules.Range(m, new[] { "A" });
        var disk = AIBaseAreaRules.Disk(-80, 33, AIBaseAreaMap.DiskR, "llm", (x, y) => x == -101 && y == 33 ? '#' : '.');
        bool inside = AIBaseAreaRules.IsProtectedGatherWall(rg, -80, 33);
        bool edge = AIBaseAreaRules.IsProtectedGatherWall(rg, -87, 33);
        bool outside = AIBaseAreaRules.IsProtectedGatherWall(rg, -88, 33);
        bool diskIn = AIBaseAreaRules.IsProtectedGatherWall(disk, -80, 33);
        bool diskEdge = AIBaseAreaRules.IsProtectedGatherWall(disk, -101, 33);
        bool nullRange = AIBaseAreaRules.IsProtectedGatherWall(null, -80, 33);
        Program.Check(inside && edge && !outside && !diskIn && !diskEdge && !nullRange,
            $"BASEAREA gather wall guard: non-disk inside={inside} edge={edge} outside={outside}; disk inside={diskIn} edge={diskEdge}; null={nullRange}");
    }
}
