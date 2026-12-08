// BASEPLANMOVE (way cut, N7): a move whose object no stand of is reached on the filled map is dropped with a warning that says what
// happened, why, the facts and how to fix it. Reached before this answer's slots and rows: the rows and slots that cut the way named
// (the fewest, freed in order and taken back), the tiles the way went through, the open land outside the range walkable, the moves
// checked again when given with the rows moved; one warning per cut (the same rows with other tiles: apart). Not reached before
// either: one warning that moving the rows opens nothing. BasePlanTool counts the moves of these warnings (moves_blocked). A real turn-1
// answer with its map, range and ledger (fixtures/baseplan/l4-neck): its chest row covers the only neck to the south cave.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static partial class BasePlanMoveTests
{
    static void WayCut() { WayScenes(); WayPockets(); WayFiller(); WayUnknown(); WayNeckCase(); }

    // the plan room (x -10..10, y -8..8) with a neck south (0,-10..-9) to a cave outside the range (x -4..4, y -13..-11), three AI
    // workbenches in the cave (moves 1 · 2 · 3); neck false: the cave closed
    static BasePlanInput NeckRoom(bool neck = true)
    {
        var input = BasePlanMapTests.Room();
        input.Move = true; input.Now = Now; input.Previous = Prev(); input.Ledger = new AIPlacedObjects();
        var a = input.Area;
        if (neck) BasePlanMapTests.Fill(a, 0, -10, 0, -9, '.');
        BasePlanMapTests.Fill(a, -4, -13, 4, -11, '.');
        Bench(input, -2, -12, true); Bench(input, 0, -12, true); Bench(input, 2, -12, true);
        return input;
    }
    // the answer with rows added after its three (the 4th on), and its moves
    static string WayAns(string moves, params string[] rows) => With(moves).Replace(Rows, Rows.Substring(0, Rows.Length - 1) + string.Concat(rows.Select(r => "," + r)) + "]");
    static string Chest(int x0, int y0, int x1, int y1, char front) => BasePlanMapTests.Row("store", "chest", x0, y0, x1, y1, front);
    static (BasePlanGrid g, BasePlanVerdict v, string raw, List<string> drops) Way(BasePlanInput input, Func<string, string> raw, BasePlanAsk ask = null)
    {
        var g = AIBasePlanMap.Build(input);
        string r = raw(MovesOf(AIBasePlanMove.Objects(g).Select(o => o.N)));
        var v = AIBasePlanRules.Check(g, r, ask ?? new BasePlanAsk());
        return (g, v, r, v.Warnings.FindAll(w => w.Contains(AIBasePlanMove.StandWhy)));
    }
    static string Say(List<string> l) => string.Join(" | ", l);

    static void WayScenes()
    {
        // 1. a chest row over the neck: the three dropped, one warning naming the row and the tile the way went through
        var s1 = Way(NeckRoom(), m => WayAns(m, Chest(-1, -8, 1, -8, 'N')));
        string w1 = s1.drops.FirstOrDefault() ?? "";
        Program.Check(s1.v.Moves.Count == 0 && s1.drops.Count == 1 && w1.StartsWith("moves 1·2·3 버림(3개: ") && w1.Contains("rows 4번째 줄(store chest [-1,-8]→[1,-8])")
                      && w1.Contains("기지 지점에서 (0,-8)을 지나 걸어서 닿았음") && w1.Contains("이 물건들은 기지 범위 밖이라 지도에 x로 보이지만, 범위 밖 열린 땅도 걸어 지날 수 있음")
                      && w1.Contains("고치려면: (0,-8) 칸만 비어도 길이 열림") && w1.Contains("moves 1·2·3을 다시 넣으면 다시 검사함") && !w1.Contains("(-1,-8)")
                      && s1.v.Mine(w1) && s1.v.NeedsTurn2 && BasePlanV3Tests.Scan(AIBasePlanMap.Turn2Text(s1.g, s1.v, s1.raw)).Count == 0,
            $"BASEPLANMOVE way cut 1: a chest row over the only neck — moves 1·2·3 dropped in one warning (the row by its rows place, the tile (0,-8), outside walkable, given again checked again), turn 2, no banned word — {w1}");

        // 2. the row beside the neck: all three kept, no such warning
        var s2 = Way(NeckRoom(), m => WayAns(m, Chest(2, -8, 4, -8, 'N')));
        Program.Check(s2.v.Moves.Count == 3 && s2.drops.Count == 0,
            $"BASEPLANMOVE way cut 2: the row beside the neck — the three kept, no drop warning — {Say(s2.v.Warnings)}");

        // 3. no neck: no way before this answer either — one warning, moving the rows opens nothing
        var s3 = Way(NeckRoom(false), m => WayAns(m, Chest(-1, -8, 1, -8, 'N')));
        string w3 = s3.drops.FirstOrDefault() ?? "";
        Program.Check(s3.v.Moves.Count == 0 && s3.drops.Count == 1 && w3.StartsWith("moves 1·2·3 버림(3개: ") && w3.Contains("놓기 전부터 기지 지점에서 그 곁까지 지도 안으로 걸어갈 길이 없음")
                      && w3.Contains("이 물건들은 기지 범위 밖이라 지도에 x로 보이며") && w3.Contains("다시 버려짐") && !w3.Contains("rows 4번째 줄"),
            $"BASEPLANMOVE way cut 3: no way before the answer — one warning, the rows not named, given again dropped again — {w3}");

        // 4. two rows together: a wall with one gap (0,-6), a row over its north side and a row over the neck
        var in4 = NeckRoom();
        BasePlanMapTests.Fill(in4.Area, -10, -6, 10, -6, '#'); BasePlanMapTests.Fill(in4.Area, 0, -6, 0, -6, '.');
        var s4 = Way(in4, m => WayAns(m, Chest(-1, -5, 1, -5, 'N'), Chest(-1, -8, 1, -8, 'N')));
        string w4 = s4.drops.FirstOrDefault() ?? "";
        Program.Check(s4.drops.Count == 1 && w4.Contains("rows 4번째 줄(store chest [-1,-5]→[1,-5])과 rows 5번째 줄(store chest [-1,-8]→[1,-8])이 함께")
                      && w4.Contains("이 줄들이 모두 길에서 비켜야 길이 열림 — 한 줄만 비키면 여전히 막힘") && w4.Contains("4번째 줄 (0,-5), 5번째 줄 (0,-8)") && w4.Contains("moves 1·2·3을 다시 넣으면 다시 검사함"),
            $"BASEPLANMOVE way cut 4: two rows together — both named, both to move, the tile of each — {w4}");

        // 5. two causes: the south three behind the 4th row, a north bench behind the 5th row — two warnings
        var in5 = NeckRoom();
        BasePlanMapTests.Fill(in5.Area, 0, 9, 0, 10, '.'); BasePlanMapTests.Fill(in5.Area, -4, 11, 4, 13, '.'); Bench(in5, 0, 12, true);
        var s5 = Way(in5, m => WayAns(m, Chest(-1, -8, 1, -8, 'N'), Chest(-1, 8, 1, 8, 'S')));
        var south = s5.drops.Find(w => w.StartsWith("moves 1·2·3 버림(3개: ")) ?? ""; var north = s5.drops.Find(w => w.StartsWith("moves 4 버림(1개: 4 WoodenWorkBench (0,12))")) ?? "";
        Program.Check(s5.drops.Count == 2 && south.Contains("rows 4번째 줄") && !south.Contains("rows 5번째 줄") && north.Contains("rows 5번째 줄(store chest [-1,8]→[1,8])") && north.Contains("(0,8)을 지나")
                      && north.Contains("이 물건은 기지 범위 밖이라") && north.Contains("moves 4를 다시 넣으면"),
            $"BASEPLANMOVE way cut 5: two causes — two warnings, each its row — {Say(s5.drops)}");

        // 6. a slot of the answer over the neck
        var s6 = Way(NeckRoom(), m => With(m).Replace("\"slots\":[]", "\"slots\":[{\"item\":\"chest\",\"x\":0,\"y\":-8}]"));
        string w6 = s6.drops.FirstOrDefault() ?? "";
        Program.Check(s6.drops.Count == 1 && w6.Contains("이 답의 slots의 chest (0,-8) 자리가 기지 지점에서") && w6.Contains("(0,-8)을 지나") && w6.Contains("이 자리를 길에서 비킨 답에"),
            $"BASEPLANMOVE way cut 6: a slot of the answer named as a slot — {w6}");

        // 7. the stand itself covered: the bench in the wall south of the room, its one stand (0,-8) under the row
        var in7 = BasePlanMapTests.Room(); in7.Move = true; in7.Now = Now; in7.Previous = Prev(); in7.Ledger = new AIPlacedObjects();
        Bench(in7, 0, -9, true);
        var s7 = Way(in7, m => WayAns(m, Chest(-1, -8, 1, -8, 'N')));
        string w7 = s7.drops.FirstOrDefault() ?? "";
        Program.Check(s7.drops.Count == 1 && w7.Contains("rows 4번째 줄(store chest [-1,-8]→[1,-8])") && w7.Contains("(0,-8)을 지나") && !w7.Contains("찾지 못함"),
            $"BASEPLANMOVE way cut 7: the stand under the row — the row named, its tile the stand — {w7}");

        // 8. no one tile opens it: a row filling a tunnel lengthwise; the bench inside the range (no outside words)
        var in8 = BasePlanMapTests.Room(); in8.Move = true; in8.Now = Now; in8.Previous = Prev(); in8.Ledger = new AIPlacedObjects();
        BasePlanMapTests.Fill(in8.Area, -10, -7, 10, -5, '#'); BasePlanMapTests.Fill(in8.Area, 0, -7, 0, -5, '.');
        Bench(in8, 5, -8, true);
        var s8 = Way(in8, m => WayAns(m, Chest(0, -5, 0, -7, 'E')));
        string w8 = s8.drops.FirstOrDefault() ?? "";
        Program.Check(s8.drops.Count == 1 && w8.Contains("rows 4번째 줄(store chest [0,-5]→[0,-7])이") && w8.Contains("이 줄을 놓기 전에는 걸어서 닿았음.")
                      && w8.Contains("이 줄 칸 하나만 비워서는 길이 열리지 않음 — 이 줄을 길에서 통째로 비키면 길이 열림") && !w8.Contains("기지 범위 밖이라"),
            $"BASEPLANMOVE way cut 8: no one tile opens the way — the whole row to move; inside the range no outside words — {w8}");

        // 9. turn 2: a turn-1 slot placed since on the neck's tile — no way before this answer (the answer's row beside it)
        var ask9 = new BasePlanAsk { Asked = AIBasePlanRules.AskMax, Placed = () => new List<BasePlanSlot> { new BasePlanSlot { Item = "chest", X = 0, Y = -8, W = 1, H = 1, State = BasePlanSlot.Placed } } };
        var s9 = Way(NeckRoom(), m => WayAns(m, Chest(2, -8, 4, -8, 'N')), ask9);
        string w9 = s9.drops.FirstOrDefault() ?? "";
        Program.Check(s9.drops.Count == 1 && w9.StartsWith("moves 1·2·3 버림(3개: ") && w9.Contains("놓기 전부터") && !w9.Contains("rows 4번째 줄") && !w9.Contains("막음"),
            $"BASEPLANMOVE way cut 9: turn 2 with a placed slot on the neck — no way before this answer, no row named — {w9}");

        // 10. one row, two necks (south (0,-8), east (10,-8)): two warnings, each with its own tile
        var in10 = NeckRoom();
        BasePlanMapTests.Fill(in10.Area, 10, -10, 10, -9, '.'); BasePlanMapTests.Fill(in10.Area, 8, -13, 12, -11, '.'); Bench(in10, 10, -12, true);
        var s10 = Way(in10, m => WayAns(m, Chest(0, -8, 10, -8, 'N')));
        var s10s = s10.drops.Find(w => w.StartsWith("moves 1·2·3 버림")) ?? ""; var s10e = s10.drops.Find(w => w.StartsWith("moves 4 버림")) ?? "";
        Program.Check(s10.drops.Count == 2 && s10s.Contains("rows 4번째 줄(store chest [0,-8]→[10,-8])") && s10e.Contains("rows 4번째 줄(store chest [0,-8]→[10,-8])")
                      && s10s.Contains("(0,-8)을 지나") && !s10s.Contains("(10,-8)") && s10e.Contains("(10,-8)을 지나") && !s10e.Contains("(0,-8)"),
            $"BASEPLANMOVE way cut 10: the same row cutting two ways — apart by their tiles (no tile said for both) — {Say(s10.drops)}");

        // 11. both kinds: the south three cut by the row, a north bench in a closed cave — one warning each; BasePlanTool counts 4
        var in11 = NeckRoom();
        BasePlanMapTests.Fill(in11.Area, -4, 11, 4, 13, '.'); Bench(in11, 0, 12, true);
        var s11 = Way(in11, m => WayAns(m, Chest(-1, -8, 1, -8, 'N')));
        var cut11 = s11.drops.Find(w => w.StartsWith("moves 1·2·3 버림")) ?? ""; var none11 = s11.drops.Find(w => w.StartsWith("moves 4 버림")) ?? "";
        Program.Check(s11.drops.Count == 2 && cut11.Contains("rows 4번째 줄") && none11.Contains("놓기 전부터") && BasePlanTool.MovesBlocked(s11.v.Warnings) == 4 && BasePlanTool.MovesDropped(s11.v.Warnings) == 4
                      && BasePlanTool.MoveCount(cut11) == 3 && BasePlanTool.MoveCount("moves 버림: 목록이 아님") == 1 && BasePlanTool.MoveCount("moves 3: Anvil는 24시간 안에 옮긴 물건") == 1,
            $"BASEPLANMOVE way cut 11: a cut and no way at once — two warnings; moves_blocked and moves_dropped count the moves (4) — {Say(s11.drops)}");
    }

    // 13. two pockets joined only by the 6th row's tiles, each walled from the base by its own row (4th west, 5th east); a bench on the
    // 6th row's stand, looked at first: its cause frees the 5th and 6th rows, and the pockets' moves still name each its own row
    static void WayPockets()
    {
        var input = BasePlanMapTests.Room(); input.Move = true; input.Now = Now; input.Previous = Prev(); input.Ledger = new AIPlacedObjects();
        var a = input.Area;
        BasePlanMapTests.Fill(a, -10, -5, 10, -5, '#'); BasePlanMapTests.Fill(a, -5, -5, -5, -5, '.'); BasePlanMapTests.Fill(a, 5, -5, 5, -5, '.');
        BasePlanMapTests.Fill(a, -1, -8, 1, -8, '#'); BasePlanMapTests.Fill(a, 0, -8, 0, -8, '.');
        Bench(input, 0, -8, true); Bench(input, -8, -7, true); Bench(input, 8, -7, true);
        var s = Way(input, m => WayAns(m, Chest(-6, -4, -4, -4, 'N'), Chest(4, -4, 6, -4, 'N'), Chest(0, -7, 0, -6, 'E')));
        string one = s.drops.Find(w => w.StartsWith("moves 1 버림(1개: ")) ?? "", west = s.drops.Find(w => w.StartsWith("moves 2 버림(1개: ")) ?? "", east = s.drops.Find(w => w.StartsWith("moves 3 버림(1개: ")) ?? "";
        Program.Check(s.v.Moves.Count == 0 && s.drops.Count == 3 && one.Contains("rows 5번째 줄(store chest [4,-4]→[6,-4])과 rows 6번째 줄(store chest [0,-7]→[0,-6])이 함께")
                      && west.Contains("rows 4번째 줄(store chest [-6,-4]→[-4,-4])") && !west.Contains("5번째 줄") && !west.Contains("6번째 줄")
                      && east.Contains("rows 5번째 줄(store chest [4,-4]→[6,-4])") && !east.Contains("4번째 줄") && !east.Contains("6번째 줄"),
            $"BASEPLANMOVE way cut 13: two pockets joined only by a row's tiles — each pocket's move names its own row (the cause found before does not leak into the next) — {Say(s.drops)}");
    }

    // 14. the cut not found: CutWays fails on a target no freeing reaches, and the words say the cause was not found
    static void WayUnknown()
    {
        var g = AIBasePlanMap.Build(NeckRoom(false));
        var f = new AIBasePlanRules.Filler(g, g.Sym);
        f.Begin(new BasePlanVerdict(), new BasePlanAsk());
        f.TryPlace("chest", 0, -8, 1, 1, out _);
        var r0 = f.Reach();
        bool threw = false;
        try { f.CutWays(new List<List<int>> { new List<int> { g.Idx(0, -11) } }); } catch (InvalidOperationException) { threw = true; }
        var r1 = f.Reach();
        string one = AIBasePlanMove.CutUnknownText(new List<(int n, string item, int x, int y, bool outside)> { (2, "Furnace", 6, -7, true) });
        string two = AIBasePlanMove.CutUnknownText(new List<(int n, string item, int x, int y, bool outside)> { (1, "Furnace", 6, -7, true), (3, "CookingPot", 3, 3, false) });
        Program.Check(threw && r0.SequenceEqual(r1)
                      && one.StartsWith("moves 2 버림(1개: 2 Furnace (6,-7)). 까닭: " + AIBasePlanMove.StandWhy) && one.Contains("어느 줄·자리가 막는지는 찾지 못함") && one.Contains("이 물건은 기지 범위 밖이라")
                      && one.Contains("이 물건으로 가는 길 위의 줄·자리를 비킨 답에 moves 2를 다시 넣으면 다시 검사함")
                      && two.Contains("이 가운데 1은 기지 범위 밖이라") && two.Contains("이 물건들로 가는 길") && two.Contains("moves 1·3을 다시 넣으면") && BasePlanV3Tests.Scan(one + "\n" + two).Count == 0,
            $"BASEPLANMOVE way cut 14: no freeing reaches the target — CutWays fails with the blocks put back; the words say the cause was not found — {one} | {two}");
    }

    // 12. the blocks are put back as they were: the reach before and after CutWays the same, the slot's tile named
    static void WayFiller()
    {
        var g = AIBasePlanMap.Build(NeckRoom());
        var f = new AIBasePlanRules.Filler(g, g.Sym);
        f.Begin(new BasePlanVerdict(), new BasePlanAsk());
        var slot = f.TryPlace("chest", 0, -8, 1, 1, out _);
        var r0 = f.Reach();
        var cuts = f.CutWays(new List<List<int>> { new List<int> { g.Idx(0, -11) } });
        var r1 = f.Reach();
        var u = cuts.Count == 1 && cuts[0].Units.Count == 1 ? cuts[0].Units[0] : null;
        Program.Check(slot != null && f.ReachedBefore(0, -11) && !r0[g.Idx(0, -11)] && r0.SequenceEqual(r1) && u != null && !u.Row && u.Necks.Count == 1 && u.Necks[0].x == 0 && u.Necks[0].y == -8
                      && cuts[0].Moves.SequenceEqual(new[] { 0 }),
            "BASEPLANMOVE way cut 12: CutWays puts every block back (the reach the same before and after), the slot over the neck named with its tile");
    }

    // a real turn-1 answer (fixtures/baseplan/l4-neck: its map, range and ledger): the chest row over the neck to the south cave
    static void WayNeckCase()
    {
        string dir = Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "baseplan", "l4-neck");
        string o = Path.Combine(Path.GetTempPath(), "l4-neck-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(o);
        var save = Console.Out; Console.SetOut(TextWriter.Null);
        try { BasePlanTool.CheckOne(dir, Path.Combine(dir, "raw-turn1.txt"), 1, o); } finally { Console.SetOut(save); }
        var v = ExpJson.Parse(File.ReadAllText(Path.Combine(o, "verdict.json"))) as Dictionary<string, object>;
        string t2File = Path.Combine(o, "turn2-prompt.txt"), t2 = File.Exists(t2File) ? File.ReadAllText(t2File) : "";
        try { Directory.Delete(o, true); } catch { }
        if (v == null) { Program.Check(false, "BASEPLANMOVE way cut l4-neck: no verdict"); return; }
        // the fill of that turn 1: the llm slots on the tiles of the design it made (s1 … s15)
        var want = new HashSet<(int x, int y)>();
        for (int x = -5; x <= -2; x++) want.Add((x, -3));
        for (int x = -7; x <= -2; x++) want.Add((x, -1));
        for (int x = -1; x <= 1; x++) want.Add((x, -3));
        want.Add((3, -2)); want.Add((3, -1));
        var got = new HashSet<(int x, int y)>();
        foreach (var s in ((v.TryGetValue("slots", out var sv) ? sv : null) as List<object> ?? new List<object>()).OfType<Dictionary<string, object>>())
            if (ExpJson.GetS(s, "by") == "llm") got.Add((ExpJson.GetI(s, "x"), ExpJson.GetI(s, "y")));
        Program.Check(got.SetEquals(want), $"BASEPLANMOVE way cut l4-neck: the case fills as its turn 1 did (the llm slots s1 … s15) — got {string.Join(" ", got.OrderBy(t => t.y).ThenBy(t => t.x))}");
        var warnings = ((v.TryGetValue("warnings", out var wv) ? wv : null) as List<object> ?? new List<object>()).OfType<string>().ToList();
        var drops = warnings.FindAll(x => x.Contains(AIBasePlanMove.StandWhy));
        string w = drops.FirstOrDefault() ?? "";
        int at = t2.IndexOf("=====\n[2턴]", StringComparison.Ordinal);
        var bad = at >= 0 ? BasePlanV3Tests.Scan(t2.Substring(at)) : new List<string> { "no turn 2 text" };
        Program.Check(ExpJson.GetS(v, "next") == "AcceptThenAsk" && (v.TryGetValue("moves", out var mv) && mv is List<object> ml && ml.Count == 0) && ExpJson.GetI(v, "moves_blocked") == 9
                      && drops.Count == 1 && w.StartsWith("moves 1·2·3·4·5·6·7·8·9 버림(9개: ") && w.Contains("rows 5번째 줄(store chest [-1,-3]→[1,-3])")
                      && w.Contains("(-1,-3)·(0,-3)·(1,-3)을 지나 걸어서 닿았음") && w.Contains("범위 밖 열린 땅도 걸어 지날 수 있음") && w.Contains("moves 1·2·3·4·5·6·7·8·9를 다시 넣으면 다시 검사함")
                      && !w.Contains("rows 1번째 줄") && bad.Count == 0,
            $"BASEPLANMOVE way cut l4-neck: the nine dropped in one warning naming the 5th row and its three tiles, moves_blocked 9, turn 2 asked with no banned word — {w} {string.Join(" / ", bad)}");
    }
}
