// BASEDIG: 기지 설계 ①단계 B4 (design.md 2026-11-15-기지설계-1단계 6A.2 · 6A.3 · 6A.4, 9장 B4 줄; Core/AIBaseDigRules.cs). Synthetic
// maps (BasePlanMapTests.Room: the base room x -10..10, y -8..8 in dirt rock): a ledger wall not dug, the other evidence (a made
// tileset, an edge memory wall, open on the map before, laid floor / a door / a person's object next to it, a partition one tile
// thick), one layer kept to a cave, '?', the window's edge, 128 tiles (S4's window end), water, explosive, a weak pickaxe, not
// breakable, 80 tiles and 10 minutes, not reached; Next and the 30 s claims; Recheck; the two hooks of B3.
using System;
using System.Collections.Generic;
using System.Linq;

public static class BaseDigTests
{
    public static void Run() { Natural(); Evidence(); OneLayer(); Edges(); Tool(); Caps(); NextAndClaims(); Recheck(); Hooks(); Closed(); AnyObject(); Diagonal(); UserWalls(); NotWired(); }

    // 검수 G1: a fact the dig cannot go without missing (the ledger not read, no wall data …) → nothing dug, and said
    static void Closed()
    {
        var input = BasePlanMapTests.Room();
        var none = Check(input, new BaseDigFacts(), Rect(11, -2, 14, 2), out var sk);
        Program.Check(none.Count == 0 && sk.Count == 20 && sk.All(s => s.Why == "캐기 사실 없음: 놓은 벽 장부를 아직 읽지 못함, 레시피 벽 판정 없음, 벽 자료 없음, 폭발 벽 판정 없음"),
            "BASEDIG closed (검수 G1): empty facts dig nothing — every tile skipped with what is missing");
        var f = Facts(); f.Ledger = null;
        var c = AIBaseDigRules.Context(input, f);
        var noLedger = AIBaseDigRules.Check(c, Rect(11, -2, 14, 2), new List<BasePlanSkip>());
        string re = AIBaseDigRules.Recheck(c, null, 11, 0, new HashSet<(int x, int y)> { (11, 0) });
        Program.Check(noLedger.Count == 0 && !f.Ready && f.Missing().Count == 1 && re == "캐기 사실 없음: 놓은 벽 장부를 아직 읽지 못함" && AIBaseDigRules.KeepWall(c)(12, 0) && !AIBaseDigRules.KeepWall(c)(0, 0),
            "BASEDIG closed (검수 G1): the ledger not read yet (AIPlacedWallBook.Ledger null) → Check digs nothing, Recheck stops, the map draws every wall H");
        BasePlanMapTests.Fill(input.Area, 11, 3, 11, 3, '#', "Dirt"); input.Area.tilesets.Remove(AreaInput.TileKey(11, 3));
        Check(input, Facts(), new[] { (11, 3) }, out var sk2);
        Program.Check(Why(sk2, 11, 3) == "재료를 모르는 벽", "BASEDIG closed: a wall whose tileset is not known is not dug");
        string book = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIPlacedWallBook.cs")).Replace("\r\n", "\n");
        Program.Check(book.Contains("public static AIPlacedWalls Ledger(string world)") && book.Contains("return _read && !_broken ? b : null;") && book.Contains("public static string State =>"),
            "BASEDIG closed (검수 G1): the book tells whether its ledger is read (Ledger null while not; State: not read yet / unreadable now / newer version)");
    }

    // 검수 G2: any object not of a scene (an 'object' when the recipe catalogue was not read, the core, a statue) keeps the wall next to it
    static void AnyObject()
    {
        var input = BasePlanMapTests.Room();
        BasePlanMapTests.Obj(input.Area, "WoodenChest", "object", 10, -6);
        BasePlanMapTests.Obj(input.Area, "Core", "core", 10, -3);
        var scene = BasePlanMapTests.Obj(input.Area, "RuinsChest", "chest", 10, 3); scene.scene = true;
        BasePlanMapTests.Obj(input.Area, "WoodDoor", "owndoor", 10, 6);
        var c = AIBaseDigRules.Context(input, Facts());
        Program.Check(AIBaseDigRules.Classify(c, 11, -6).Why == "놓은 물체 옆" && AIBaseDigRules.Classify(c, 11, -3).Why == "놓은 물체 옆" && AIBaseDigRules.Classify(c, 11, 3).Natural && AIBaseDigRules.Classify(c, 11, 6).Why == "문 옆",
            "BASEDIG evidence 5 (검수 G2): the recipe catalogue not read — a chest read as 'object', the core — kept; a scene object is no person's; a door is 'door' as before");
        // 재검수 G9: the catalogue read → only a person's kinds (and the core, a statue); a mushroom is no person's
        input.CraftableCatalog = 543;
        BasePlanMapTests.Obj(input.Area, "Mushroom", "object", 10, 0);
        BasePlanMapTests.Obj(input.Area, "Chest", "chest", -10, 0);
        BasePlanMapTests.Obj(input.Area, "SpawnBed", "respawn", -10, 4);
        var k = AIBaseDigRules.Context(input, Facts());
        Program.Check(AIBaseDigRules.Classify(k, 11, 0).Natural && AIBaseDigRules.Classify(k, 11, -6).Natural && AIBaseDigRules.Classify(k, 11, -3).Why == "놓은 물체 옆" && AIBaseDigRules.Classify(k, -11, 0).Why == "놓은 물체 옆"
                      && AIBaseDigRules.Classify(k, -11, 4).Natural,
            "BASEDIG evidence 5 (재검수 G9): the catalogue read — a mushroom / an 'object' is natural, the core and a chest keep the wall; a respawn point never counts");
        // the review's scene: mushrooms every second tile in front of the east wall, a 4×17 job
        var m = BasePlanMapTests.Room();
        for (int y = -8; y <= 8; y += 2) BasePlanMapTests.Obj(m.Area, "Mushroom", "object", 10, y);
        m.CraftableCatalog = 543;
        var read = Check(m, Facts(), Rect(11, -8, 14, 8), out _);
        m.CraftableCatalog = 0;
        var notRead = Check(m, Facts(), Rect(11, -8, 14, 8), out _);
        Program.Check(read.Count == 68 && notRead.Count == 0, $"BASEDIG evidence 5 (재검수 G9): mushrooms along the wall — catalogue read: the job digs {read.Count}/68; not read: {notRead.Count} (unsure → kept)");
    }

    // 검수 G7: a cave touching a dug tile only on the diagonal is a breach too (8 ways)
    static void Diagonal()
    {
        var input = BasePlanMapTests.Room();
        BasePlanMapTests.Fill(input.Area, 15, 3, 18, 6, '.');   // a cave north-east of the job's corner
        var keep = Check(input, Facts(), Rect(11, -1, 14, 2), out var sk);
        Program.Check(!keep.Contains((14, 2)) && Why(sk, 14, 2).StartsWith("한 겹 남김: 기지 밖 열린 칸 옆") && keep.Contains((14, 1)) && keep.Contains((13, 2)),
            "BASEDIG one layer (검수 G7): a tile touching the cave only on the diagonal is left; its neighbours that touch none are dug");
    }

    static BaseDigFacts Facts() => new BaseDigFacts
    {
        WallData = ts => ts == "Dirt" ? (50, 0) : ts == "Stone" ? (100, 30) : ts == "Clay" ? (60, 0) : ts == "Hard" ? (1000, 0) : ts == "Explosive" ? (40, 0) : ((int, int)?)null,
        Explosive = ts => ts == "Explosive",
        BestDamage = 25,
        Ledger = new AIPlacedWalls(), MadeTileset = ts => false,
    };
    static IEnumerable<(int x, int y)> Rect(int x0, int y0, int x1, int y1) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) yield return (x, y); }
    static List<(int x, int y)> Check(BasePlanInput input, BaseDigFacts f, IEnumerable<(int x, int y)> tiles, out List<BasePlanSkip> skipped)
    {
        skipped = new List<BasePlanSkip>();
        return AIBaseDigRules.Check(AIBaseDigRules.Context(input, f), tiles, skipped);
    }
    static string Why(List<BasePlanSkip> s, int x, int y) => s.Find(k => k.X == x && k.Y == y)?.Why ?? "";

    static void Natural()
    {
        var input = BasePlanMapTests.Room();
        var keep = Check(input, Facts(), Rect(11, -2, 14, 2), out var sk);
        Program.Check(keep.Count == 20 && sk.Count == 0 && keep[0].x == 11, "BASEDIG natural: dirt rock east of the room — all 20 tiles kept, nearest the base first");
        var c = AIBaseDigRules.Context(input, Facts());
        var k = AIBaseDigRules.Classify(c, 12, 0);
        Program.Check(k.Natural && k.Evidence == 0 && !AIBaseDigRules.Classify(c, 0, 0).Natural, "BASEDIG classify: a dirt wall in the rock is natural; an open tile is no wall");
    }

    static void Evidence()
    {
        var input = BasePlanMapTests.Room();
        var a = input.Area;
        var f = Facts();
        f.Ledger = new AIPlacedWalls(); f.Ledger.Note(11, 0, "WallDirtBlock", "Gemini", 1, new[] { (0, 0) });
        f.Remembered = new HashSet<(int x, int y)> { (11, 1) };
        BasePlanMapTests.Fill(a, 11, -3, 11, -3, '#', "Clay"); f.MadeTileset = ts => ts == "Clay";
        f.PrevCode = (x, y) => x == 11 && y == -2 ? '.' : '\0';
        a.Set(10, 5, '=');                                                   // laid floor in the room
        BasePlanMapTests.Obj(a, "WoodDoor", "door", 0, 8);                  // a door on the room's top row
        BasePlanMapTests.Obj(a, "WoodenChest", "chest", -10, -6);          // a person's object by the west wall
        BasePlanMapTests.Fill(a, -13, -1, -12, 1, '.');                     // a pocket west: the wall x=-11 between is one thick
        var keep = Check(input, f, new[] { (11, 0), (11, 1), (11, -3), (11, -2), (11, 5), (0, 9), (-11, -7), (-11, 0), (11, -1) }, out var sk);
        Program.Check(Why(sk, 11, 0).StartsWith("놓은 벽 장부(WallDirtBlock, Gemini)") && Why(sk, 11, 1) == "멤버 둘레 기억의 놓은 벽" && Why(sk, 11, -3) == "레시피로 만드는 벽(Clay)" && Why(sk, 11, -2) == "앞 판 지도에서 열린 칸이었음",
            $"BASEDIG evidence 2 · 3 · 4: a made tileset, the placed-wall ledger (B2), a member's edge memory, open on the map before — not dug ({string.Join(" | ", sk.Select(s => $"({s.X},{s.Y}) {s.Why}"))})");
        Program.Check(Why(sk, 11, 5) == "깐 바닥·레일 옆" && Why(sk, 0, 9) == "문 옆" && Why(sk, -11, -7) == "놓은 물체 옆" && Why(sk, -11, 0) == "두께 1 칸막이" && keep.Count == 1 && keep[0] == (11, -1),
            "BASEDIG evidence 5 · 6: unsure next to laid floor, a door, a person's object, a partition one tile thick — not dug; the plain dirt tile is");
        var c = AIBaseDigRules.Context(input, f);
        Program.Check(AIBaseDigRules.Classify(c, -4, 9).Natural && AIBaseDigRules.Classify(input.Area.At(0, 0) == '.' ? c : c, 11, 0).Evidence == 3, "BASEDIG classify: the evidence row is told (3 for the ledger)");
        a.Set(5, 9, 'B'); a.Set(6, 9, 'S'); a.Set(7, 9, 'f');
        Check(input, f, new[] { (5, 9), (6, 9), (7, 9) }, out var sk2);
        Program.Check(Why(sk2, 5, 9) == "만든 벽(B)" && Why(sk2, 6, 9) == "구조물 벽(S)" && Why(sk2, 7, 9) == "울타리(f)", "BASEDIG evidence 1: B, S, f are never dug");
    }

    static void OneLayer()
    {
        // a cave east (outside the range) behind the rock x 11..19: the last layer (x = 19) stays
        var input = BasePlanMapTests.Room();
        BasePlanMapTests.Fill(input.Area, 20, -5, 30, 5, '.');
        var keep = Check(input, Facts(), Rect(11, -1, 19, 1), out var sk);
        Program.Check(keep.Count == 24 && keep.All(t => t.x <= 18) && sk.Count == 3 && sk.All(s => s.X == 19 && s.Why.StartsWith("한 겹 남김: 기지 밖 열린 칸 옆")),
            "BASEDIG one layer: with all dug, a tile next to the cave (out of the base) is kept — x 11..18 dug, x 19 left");
        // a tile not loaded next to the job
        var u = BasePlanMapTests.Room(); u.Area.Set(15, 3, '?');
        var k2 = Check(u, Facts(), Rect(11, 2, 14, 3), out var sk2);
        Program.Check(Why(sk2, 14, 3).Contains("로드 안 된 칸 옆") && Why(sk2, 14, 2).Contains("로드 안 된 칸 옆") && k2.Count == 6, "BASEDIG one layer: a tile next to '?' is not dug");
        // not reached from the base's open tiles (rock in between)
        var k3 = Check(BasePlanMapTests.Room(), Facts(), Rect(25, 25, 27, 27), out var sk3);
        Program.Check(k3.Count == 0 && sk3.Count == 9 && sk3.All(s => s.Why == "기지 안 열린 칸에서 이어 닿지 않음"), "BASEDIG 8: tiles not reached 4 ways from the base through the job are not dug");
        // water, lava, pit 4-next
        var w = BasePlanMapTests.Room(); w.Area.Set(10, -5, '~'); w.Area.Set(10, -3, '^');
        Check(w, Facts(), new[] { (11, -5), (11, -3), (11, -4) }, out var sk4);
        Program.Check(Why(sk4, 11, -5) == "물·용암·구덩이 옆" && Why(sk4, 11, -3) == "물·용암·구덩이 옆" && Why(sk4, 11, -4) == "", "BASEDIG 3: no tile 4-next to water, lava or a pit (8-next is fine)");
        // rail on the overlay
        var r = BasePlanMapTests.Room(); r.Area.Set(10, 0, '='); r.Tiles[(10, 0)] = new PlanTile { Rail = true };
        Check(r, Facts(), new[] { (11, 1) }, out var sk5);
        Program.Check(Why(sk5, 11, 1) == "깐 바닥·레일 옆", "BASEDIG 2: no tile 8-next to rail");
    }

    static void Edges()
    {
        // the window's edge: a room in a small window
        var a = AreaInput.Blank("small", 0, 0, 13);
        BasePlanMapTests.Fill(a, -13, -13, 13, 13, '#', "Dirt"); BasePlanMapTests.Fill(a, -10, -8, 10, 8, '.');
        var input = new BasePlanInput { Area = a, Range = new HashSet<(int x, int y)>(Rect(-10, -8, 10, 8)) };
        var keep = Check(input, Facts(), Rect(11, -1, 13, 1), out var sk);
        Program.Check(keep.Count == 6 && sk.Count == 3 && sk.All(s => s.X == 13 && s.Why.Contains("창 가장자리")), "BASEDIG one layer: a tile at the window's edge is not dug");
        // 128 tiles from the base point (the tile read's MaxRadius, S4's window end)
        var big = AreaInput.Blank("big", 0, 0, 140);
        BasePlanMapTests.Fill(big, -140, -140, 140, 140, '#', "Dirt"); BasePlanMapTests.Fill(big, -10, -8, 10, 8, '.'); BasePlanMapTests.Fill(big, 11, 0, 125, 0, '.');
        var bin = new BasePlanInput { Area = big, Range = new HashSet<(int x, int y)>(Rect(-10, -8, 10, 8).Concat(Rect(11, 0, 125, 0))) };
        var kb = Check(bin, Facts(), Rect(126, 0, 131, 0), out var skb);
        Program.Check(kb.Count == 3 && kb.All(t => t.x <= 128) && skb.Count == 3 && skb.All(s => s.Why == "기지 지점 128칸 밖"), "BASEDIG 10: tiles beyond 128 of the base point are not dug (126..128 dug)");
    }

    static void Tool()
    {
        var input = BasePlanMapTests.Room();
        BasePlanMapTests.Fill(input.Area, 11, 3, 11, 3, '#', "Stone"); BasePlanMapTests.Fill(input.Area, 11, 4, 11, 4, '#', "Explosive"); BasePlanMapTests.Fill(input.Area, 11, 5, 11, 5, '#', "Unbreakable");
        var f = Facts(); f.Immune = new HashSet<(int x, int y)> { (11, 6) };
        Check(input, f, new[] { (11, 3), (11, 4), (11, 5), (11, 6) }, out var sk);
        Program.Check(Why(sk, 11, 3) == "도구 부족: 추정 피해 25 ≤ 감소 30" && Why(sk, 11, 4) == "폭발 벽" && Why(sk, 11, 5) == "부술 수 없는 벽" && Why(sk, 11, 6) == "보호 칸(immune)",
            "BASEDIG 4 · 5 · 6: an explosive wall, an unbreakable one, an immune tile, a wall the best pickaxe cannot hurt (damage ≤ reduction) — not dug");
        f.BestDamage = 40;
        var k = Check(input, f, new[] { (11, 3) }, out _);
        Program.Check(k.Count == 1, "BASEDIG 6 · 11: with a better pickaxe the stone wall is dug");
        // review-b8b 좋음 5 (HEAD): the tiles whose layers were read (ImmuneRead) — a tile not read (past the read boxes, not loaded):
        // its immune layer is not known, not dug; null (not given): Immune is all there is (the rule before)
        var fr = Facts(); fr.ImmuneRead = new HashSet<(int x, int y)> { (11, 0) };
        var kr = Check(input, fr, new[] { (11, 0), (11, 1) }, out var skr);
        var kn = Check(input, Facts(), new[] { (11, 0), (11, 1) }, out _);
        Program.Check(kr.Count == 1 && kr[0] == (11, 0) && Why(skr, 11, 1) == "보호 칸인지 모름(읽지 않은 칸)" && kn.Count == 2,
            "BASEDIG 5 (review-b8b 좋음 5): a dig tile whose layers were not read is not dug (its immune layer not known); with no read set given the rule is as before");
    }

    static void Caps()
    {
        var input = BasePlanMapTests.Room();
        var keep = Check(input, Facts(), Rect(-9, 9, 10, 18), out var sk);
        Program.Check(keep.Count == 80 && keep.Take(20).All(t => t.y == 9) && sk.Count == 120 && sk.All(s => s.Why == "한 일감 80칸 넘음" && s.Y >= 12),
            "BASEDIG 9: 80 tiles a job, the nearest the base first (the first row by the room), the rest skipped");
        var hard = BasePlanMapTests.Room(); BasePlanMapTests.Fill(hard.Area, -9, 9, 10, 18, '#', "Hard");
        var kh = Check(hard, Facts(), Rect(-9, 9, 10, 18), out var skh);
        float each = AIMoveEstimate.Seconds(1f, 40);
        Program.Check(kh.Count == (int)(600f / each) && skh.Exists(s => s.Why == "한 일감 약 10분 넘음"), $"BASEDIG 9: about 10 minutes a job — a hard wall of 40 hits a tile keeps {kh.Count} tiles");
    }

    static void NextAndClaims()
    {
        var input = BasePlanMapTests.Room();
        var c = AIBaseDigRules.Context(input, Facts());
        var todo = Rect(11, -1, 14, 1).ToList();
        var dug = new HashSet<(int x, int y)> { (11, 0) };
        var claims = new AIBaseDigRules.Claims();
        var a = AIBaseDigRules.Next(c, todo, dug, claims, "Gemini", 10, 0, 0f);
        Program.Check(a == (11, -1), $"BASEDIG Next: the nearest tile 4-next to the base or a dug tile, not dug ({a})");
        claims.Claim(a.Value, "Gemini", 0f);
        var b = AIBaseDigRules.Next(c, todo, dug, claims, "Claude", 10, 0, 1f);
        var a2 = AIBaseDigRules.Next(c, todo, dug, claims, "Gemini", 10, 0, 1f);
        Program.Check(b == (11, 1) && a2 == (11, -1) && !claims.Claim((11, -1), "Claude", 1f), "BASEDIG claims: another's claimed tile is passed over (own claim not); a second claim on it fails");
        var b2 = AIBaseDigRules.Next(c, todo, dug, claims, "Claude", 10, 0, 31f);
        Program.Check(b2 == (11, -1) && claims.Claim((11, -1), "Claude", 31f) && claims.By((11, -1), 31f) == "Claude", "BASEDIG claims: a claim ends after 30 s");
        var far = AIBaseDigRules.Next(c, new[] { (14, 0) }, dug, claims, "Gemini", 10, 0, 40f);
        Program.Check(far == null, "BASEDIG Next: a tile not next to the base or a dug tile is not given yet");
    }

    static void Recheck()
    {
        var input = BasePlanMapTests.Room();
        var c = AIBaseDigRules.Context(input, Facts());
        var job = new HashSet<(int x, int y)>(Rect(11, 0, 14, 0));
        string ok = AIBaseDigRules.Recheck(c, null, 14, 0, job);
        // a cave opened at (15,0) since the plan (a member broke through elsewhere): digging (14,0) would breach
        string breach = AIBaseDigRules.Recheck(c, (x, y) => x == 15 && y == 0 ? '.' : input.Area.At(x, y), 14, 0, job);
        string open = AIBaseDigRules.Recheck(c, (x, y) => x == 12 && y == 0 ? '.' : input.Area.At(x, y), 12, 0, job);
        Program.Check(ok == null && breach == "캐면 뚫림: 기지 밖 열린 칸 옆(뚫림)" && open == "벽이 아님" && c.Code(15, 0) == '#',
            "BASEDIG Recheck: right before a hit, on the live codes — a newly opened cave next to it (would breach), a tile already open; the context's codes are given back");
        // 검수 K1: tiles of the same job dug first (two members sharing it) never make the tile between them a 'partition'
        var job23 = new HashSet<(int x, int y)>(Rect(11, -1, 12, 1));
        string mid = AIBaseDigRules.Recheck(c, (x, y) => (x, y) == (11, -1) || (x, y) == (11, 1) ? '.' : input.Area.At(x, y), 11, 0, job23);
        var row3 = new HashSet<(int x, int y)>(Rect(11, 0, 13, 0));
        string mid3 = AIBaseDigRules.Recheck(c, (x, y) => (x, y) == (11, 0) || (x, y) == (13, 0) ? '.' : input.Area.At(x, y), 12, 0, row3);
        Program.Check(mid == null && mid3 == null, $"BASEDIG Recheck (검수 K1): a 2×3 job with (11,-1) (11,1) dug first, then (11,0) — '{mid}'; a 3-tile row with both ends dug, then the middle — '{mid3}': both still dug (the evidence on the job's map)");
        // … but a tile the live map opened outside the job beside it still stops the hit (7)
        string side = AIBaseDigRules.Recheck(c, (x, y) => (x, y) == (12, 2) ? '.' : input.Area.At(x, y), 12, 1, job23);
        Program.Check(side == "캐면 뚫림: 기지 밖 열린 칸 옆(뚫림)", $"BASEDIG Recheck (검수 K1): an opening outside the job seen live still stops it — '{side}'");
        // 재검수 K3: after the job was made the host hung a door at (10,1) / laid floor at (10,0) / placed a made wall on the tile itself
        var job1 = new HashSet<(int x, int y)>(Rect(11, -1, 12, 1));
        string door = AIBaseDigRules.Recheck(c, (x, y) => (x, y) == (10, 1) ? 'D' : input.Area.At(x, y), 11, 0, job1);
        string floor = AIBaseDigRules.Recheck(c, (x, y) => (x, y) == (10, 0) ? '=' : input.Area.At(x, y), 11, 0, job1);
        string made = AIBaseDigRules.Recheck(c, (x, y) => (x, y) == (11, 0) ? 'B' : input.Area.At(x, y), 11, 0, job1);
        Program.Check(door == "문 옆" && floor == "깐 바닥·레일 옆" && made == "만든 벽(B)",
            $"BASEDIG Recheck (재검수 K3): a door / laid floor put next to it after the job was made, a made wall on it — stopped on the live codes ('{door}', '{floor}', '{made}')");
    }

    static void Hooks()
    {
        var input = BasePlanMapTests.Room();
        var f = Facts(); f.Ledger = new AIPlacedWalls(); f.Ledger.Note(11, 0, "WallDirtBlock", "Gemini", 1, new[] { (0, 0) });
        BasePlanMapTests.Fill(input.Area, 20, -5, 30, 5, '.');
        var c = AIBaseDigRules.Context(input, f);
        input.KeepWall = AIBaseDigRules.KeepWall(c);
        var g = AIBasePlanMap.Build(input);
        Program.Check(g.At(11, 0) == 'H' && g.At(12, 0) == '1' && g.At(19, 0) == 'H', "BASEDIG hooks: the map draws the ledger wall and the rim to the cave as H, the plain dirt as 1");
        string answer = "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-9,2,-2,7]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[2,2,9,7]]},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-9,-7,9,-3],[11,-3,19,3]]}," +
                        "{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[-10,0,10,1]]}],\"digs\":[{\"for\":\"farm1\",\"rects\":[[11,-3,19,3]]}],\"why\":\"동쪽으로 밭을 넓힘\"}";
        var v = AIBasePlanRules.Check(g, answer.Replace("[[11,-3,19,3]]}]", "[[11,-3,19,3]],\"user_walls\":false}]"), new BasePlanAsk { DigFilter = AIBaseDigRules.Filter(c) });
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.DigTiles > 0 && !v.Digs[0].tiles.Contains((11, 0)) && !v.Digs[0].tiles.Exists(t => t.x == 19)
                      && v.DigSkips.Exists(s => s.X == 11 && s.Y == 0 && s.Why.StartsWith("놓은 벽 장부")) && v.DigSkips.Exists(s => s.X == 19 && s.Why.StartsWith("한 겹 남김")),
            $"BASEDIG hooks: the plan check takes the dig rule — user_walls false: no ledger wall, no rim tile; {v.DigTiles} dig tiles");
        // B7: the same answer, user_walls absent (on) — the given rule digs the ledger wall too and tells it; the context is given back
        var on = AIBasePlanRules.Check(g, answer, new BasePlanAsk { DigFilter = AIBaseDigRules.Filter(c) });
        Program.Check(on.DigTiles == v.DigTiles + 1 && on.Digs[0].tiles.Contains((11, 0)) && on.UserWallTiles.SetEquals(new[] { (11, 0) }) && !on.Digs[0].tiles.Exists(t => t.x == 19) && c.UserWalls == null,
            $"BASEDIG hooks (B7): user_walls absent → the ledger wall dug as a person's wall, the rim still not ({on.DigTiles} dig tiles); DigContext.UserWalls given back (null)");
        var runs = AIBasePlanRules.ToRuns(v.Digs[0].tiles);
        Program.Check(runs.Count > 0 && runs.Sum(r => r.x1 - r.x0 + 1) == v.DigTiles, "BASEDIG hooks: the dig tiles as runs [y,x0,x1] (the digs' todo, S4 pins)");
    }

    // B7 (사용자 결정 2026-11-15): DigContext.UserWalls on — the evidence of a person's wall (1 for B, 2–6) no longer keeps the
    // wall; 7 (one layer), rail next to it (also from AreaInput.rails, G4), water 4-next, S, f, the material unknown still do
    static void UserWalls()
    {
        var input = BasePlanMapTests.Room();
        var a = input.Area;
        var f = Facts();
        var wd = f.WallData; f.WallData = ts => ts == "BaseBuildingWood" ? ((int, int)?)(50, 0) : wd(ts);
        f.Ledger.Note(11, 0, "WallDirtBlock", "Gemini", 1, new[] { (0, 0) });
        f.Remembered = new HashSet<(int x, int y)> { (11, 1) };
        BasePlanMapTests.Fill(a, 11, -3, 11, -3, '#', "Clay"); f.MadeTileset = ts => ts == "Clay";
        f.PrevCode = (x, y) => x == 11 && y == -2 ? '.' : '\0';
        a.Set(10, 5, '=');                                                   // laid floor
        BasePlanMapTests.Obj(a, "WoodDoor", "door", 0, 8);
        BasePlanMapTests.Obj(a, "WoodenChest", "chest", -10, -6);
        BasePlanMapTests.Fill(a, -13, -1, -12, 1, '.');                     // the partition x=-11 one thick
        a.Set(5, 9, 'B'); a.tilesets[AreaInput.TileKey(5, 9)] = "BaseBuildingWood"; a.Set(6, 9, 'S'); a.tilesets[AreaInput.TileKey(6, 9)] = "City"; a.Set(7, 9, 'f');
        var tiles = new[] { (11, 0), (11, 1), (11, -3), (11, -2), (11, 5), (0, 9), (-11, -7), (-11, 0), (5, 9), (6, 9), (7, 9) };
        var off = AIBaseDigRules.Context(input, f);
        var keptOff = AIBaseDigRules.Check(off, tiles, new List<BasePlanSkip>());
        var c = AIBaseDigRules.Context(input, f); c.UserWalls = (x, y) => true;
        var sk = new List<BasePlanSkip>();
        var keptOn = AIBaseDigRules.Check(c, tiles, sk);
        var want = new[] { (11, 0), (11, 1), (11, -3), (11, -2), (11, 5), (0, 9), (-11, -7), (5, 9) };
        Program.Check(keptOff.Count == 0 && want.All(t => keptOn.Contains(t)) && keptOn.Count == want.Length && c.UserDug.SetEquals(want)
                      && Why(sk, 6, 9) == "구조물 벽(S)" && Why(sk, 7, 9) == "울타리(f)" && Why(sk, -11, 0).StartsWith("한 겹 남김: 기지 밖 열린 칸 옆"),
            $"BASEDIG user walls (B7): on → the ledger, edge memory, recipe wall, open before, next to floor / a door / an object, a made wall B — dug (UserDug says so); the partition one thick to an open pocket out of the base stays (one layer); S and f never; off (null) → none ({string.Join(" | ", sk.Select(s => $"({s.X},{s.Y}) {s.Why}"))})");
        // what still keeps a wall with user walls on: the one layer to the outside, rail next to it (6A.3 2, the area-input's rails too), water 4-next, no material known
        var r = BasePlanMapTests.Room(); var ra = r.Area;
        BasePlanMapTests.Fill(ra, 20, -5, 30, 5, '.');                                 // a cave east
        ra.Set(10, 6, '='); ra.rails.Add((10, 6));                                     // a rail in AreaInput.rails only
        ra.Set(10, -5, '~');
        BasePlanMapTests.Fill(ra, 11, -7, 11, -7, '#', "Dirt"); ra.tilesets.Remove(AreaInput.TileKey(11, -7));
        var rf = Facts(); rf.Ledger.Note(19, 0, "WallDirtBlock", "Gemini", 1, new[] { (0, 0) });
        var rc = AIBaseDigRules.Context(r, rf); rc.UserWalls = (x, y) => true;
        var rsk = new List<BasePlanSkip>();
        var rk = AIBaseDigRules.Check(rc, Rect(11, -1, 19, 1).Concat(new[] { (11, 7), (11, -5), (11, -7) }), rsk);
        Program.Check(!rk.Exists(t => t.x == 19) && Why(rsk, 19, 0).StartsWith("한 겹 남김") && Why(rsk, 11, 7) == "레일 옆" && Why(rsk, 11, -5) == "물·용암·구덩이 옆" && Why(rsk, 11, -7) == "재료를 모르는 벽" && rk.Contains((18, 0)),
            $"BASEDIG user walls (B7): still kept with them on — the ledger wall on the rim to the cave (one layer), a wall next to rail (AreaInput.rails, G4), next to water, of no known material ('{Why(rsk, 19, 0)}', '{Why(rsk, 11, 7)}', '{Why(rsk, 11, -5)}', '{Why(rsk, 11, -7)}')");
        // Recheck with the job's user_walls (JobUserWalls): a door hung next to (11,0) after the job was made — on: still dug; a tile
        // of an item that said off (keep_user_walls): stopped
        var job = new BasePlanDig { Id = "d1" }; job.Todo.Add((0, 11, 12)); job.KeepUserWalls.Add((1, 11, 12));
        var jc = AIBaseDigRules.Context(BasePlanMapTests.Room(), Facts()); jc.UserWalls = AIBaseDigRules.JobUserWalls(job);
        var jobTiles = new HashSet<(int x, int y)>(Rect(11, -1, 12, 1));
        string doorOn = AIBaseDigRules.Recheck(jc, (x, y) => (x, y) == (10, 0) || (x, y) == (10, 1) ? 'D' : jc.A.At(x, y), 11, 0, jobTiles);
        string doorOff = AIBaseDigRules.Recheck(jc, (x, y) => (x, y) == (10, 0) || (x, y) == (10, 1) ? 'D' : jc.A.At(x, y), 11, 1, jobTiles);
        string madeOn = AIBaseDigRules.Recheck(jc, (x, y) => (x, y) == (11, 0) ? 'B' : jc.A.At(x, y), 11, 0, jobTiles);
        var none = AIBaseDigRules.Context(BasePlanMapTests.Room(), Facts());
        string doorNull = AIBaseDigRules.Recheck(none, (x, y) => (x, y) == (10, 0) ? 'D' : none.A.At(x, y), 11, 0, jobTiles);
        Program.Check(doorOn == null && doorOff == "문 옆" && madeOn == null && doorNull == "문 옆",
            $"BASEDIG Recheck (B7): the job's user_walls — a door next to it since: on '{doorOn}', its keep_user_walls tile '{doorOff}'; a made wall on it, on '{madeOn}'; no UserWalls (B4 as before) '{doorNull}'");
    }

    static void NotWired()
    {
        string dir = System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var users = new List<string>();
        foreach (var f in System.IO.Directory.GetFiles(dir, "*.cs", System.IO.SearchOption.AllDirectories))
        {
            if (f.Contains(System.IO.Path.DirectorySeparatorChar + "Core" + System.IO.Path.DirectorySeparatorChar)) continue;
            string s = System.Text.RegularExpressions.Regex.Replace(System.IO.File.ReadAllText(f), @"//[^\n]*", "");
            if (System.Text.RegularExpressions.Regex.IsMatch(s, @"\b(AIBaseDigRules|BaseDigFacts|DigContext|DigClass)\b")) users.Add(System.IO.Path.GetFileName(f));
        }
        // 기지 넓히기 W2 (B14): the widen dig run alone calls the dig rules (its context, Recheck, the test command's Check)
        Program.Check(users.Count == 1 && users[0] == "AIBaseWidenRun.cs", "BASEDIG wired (기지 넓히기 W2): the one game file that calls the dig rules is AIBaseWidenRun.cs — " + string.Join(", ", users));
    }
}
