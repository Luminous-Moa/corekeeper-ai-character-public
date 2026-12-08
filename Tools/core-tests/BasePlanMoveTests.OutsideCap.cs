// BASEPLANMOVE (outside cap): an AI member's station outside the base range is not counted in the answer's move cap (three) nor its
// warning; a person's or not-known object still is, and its question still holds three. The facts put the outside AI stations first
// among the objects not fitting, ten lines at most; the objects left over (moves_left, P7) are counted before that cut.
using System.Collections.Generic;
using System.Linq;

public static partial class BasePlanMoveTests
{
    // two make rows of eight in the craft zone (sixteen targets) and the chest row
    const string ManyRows = "[{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[-9,7],\"to\":[-2,7],\"front\":\"S\"},{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[-9,3],\"to\":[-2,3],\"front\":\"N\"}," +
                              "{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[2,7],\"to\":[6,7],\"front\":\"S\"}]";
    static string WithMany(string moves) => With(moves).Replace(Rows, ManyRows);

    // the plan room with one open row south (y -9) and north (y 9) of the range (x -10..10, y -8..8), the design before as Prev()
    static BasePlanInput OutRoom()
    {
        var input = BasePlanMapTests.Room();
        input.Move = true; input.Now = Now; input.Previous = Prev(); input.Ledger = new AIPlacedObjects();
        BasePlanMapTests.Fill(input.Area, -10, -9, 10, -9, '.');
        BasePlanMapTests.Fill(input.Area, -10, 9, 10, 9, '.');
        return input;
    }
    static void Bench(BasePlanInput input, int x, int y, bool ai)
    {
        BasePlanMapTests.Obj(input.Area, "WoodenWorkBench", "station", x, y);
        if (ai) input.Ledger.Note(x, y, "WoodenWorkBench", "Gemini", "ai", Now - 9000, 0, Bases);
    }
    static string MovesOf(IEnumerable<int> ns) => "[" + string.Join(",", ns.Select(n => $"{{\"n\":{n},\"to\":\"craft\"}}")) + "]";
    static int Over(BasePlanVerdict v) => v.Warnings.Count(w => w.Contains("넘게 옮김"));

    static void OutsideCap()
    {
        // 1. five AI stations outside the range, none inside: all five kept, no cap warning, no turn 2 from the moves
        var in1 = OutRoom();
        foreach (int x in new[] { -8, -4, 0, 4, 8 }) Bench(in1, x, -9, true);
        var g1 = AIBasePlanMap.Build(in1);
        var o1 = AIBasePlanMove.Objects(g1);
        var v1 = AIBasePlanRules.Check(g1, WithMany(MovesOf(o1.Select(o => o.N))), new BasePlanAsk());
        var v1none = AIBasePlanRules.Check(g1, WithMany(null), new BasePlanAsk());
        Program.Check(o1.Count == 5 && o1.All(o => o.Outside && o.Uncapped) && v1.Moves.Count == 5 && Over(v1) == 0 && !v1.Warnings.Exists(w => v1.Mine(w) && w.StartsWith("moves")) && v1.NeedsTurn2 == v1none.NeedsTurn2,
            $"BASEPLANMOVE outside cap: five AI stations outside the range all kept, no '3개 넘게' warning, no turn 2 from the moves — {string.Join(" | ", v1.Warnings)}");

        // 2. two outside AI + four inside AI (on the path): six kept, the outside ones first in the facts, the warning once (the fourth inside)
        var in2 = OutRoom();
        Bench(in2, -4, -9, true); Bench(in2, 4, -9, true);
        foreach (int x in new[] { 3, 5, 7, 9 }) Bench(in2, x, 0, true);
        var g2 = AIBasePlanMap.Build(in2);
        var o2 = AIBasePlanMove.Objects(g2);
        var v2 = AIBasePlanRules.Check(g2, WithMany(MovesOf(o2.Select(o => o.N))), new BasePlanAsk());
        var v2three = AIBasePlanRules.Check(g2, WithMany(MovesOf(o2.Take(5).Select(o => o.N))), new BasePlanAsk());
        var warn = v2.Warnings.Find(w => w.Contains("넘게 옮김")) ?? "";
        Program.Check(o2.Count == 6 && o2[0].Uncapped && o2[1].Uncapped && !o2.Skip(2).Any(o => o.Uncapped) && v2.Moves.Count == 6 && Over(v2) == 1 && Over(v2three) == 0
                      && warn == "moves: 한 답에 3개 넘게 옮김(범위 밖 AI 시설은 세지 않음)",
            $"BASEPLANMOVE outside cap: 2 outside + 4 inside AI — six kept, outside first, warned once at the fourth inside (2 + 3: none) — {string.Join(" | ", v2.Warnings)}");

        // 3. four inside, a person's or not known: warned once as before, the question holds three
        var in3 = OutRoom();
        foreach (int x in new[] { 3, 5, 7, 9 }) Bench(in3, x, 0, false);
        var g3 = AIBasePlanMap.Build(in3);
        var o3 = AIBasePlanMove.Objects(g3);
        var v3 = AIBasePlanRules.Check(g3, WithMany(MovesOf(o3.Select(o => o.N))), new BasePlanAsk());
        var r3 = Applied(null, v3, Now);
        var q3 = AIBasePlanAsk.Open(r3, "Gemini", Now, true);
        Program.Check(o3.Count == 4 && !o3.Any(o => o.Uncapped) && v3.Moves.Count == 4 && Over(v3) == 1 && q3 != null && q3.Moves.Count == 3,
            $"BASEPLANMOVE outside cap: four inside, not known — warned once, the question asks three ({q3?.Moves.Count ?? 0}) — {string.Join(" | ", v3.Warnings)}");

        // 4. twelve AI stations outside: ten fact lines (all outside), ten moves kept, two left (counted before the cut) → P7 due once all end
        var in4 = OutRoom();
        for (int x = -9; x <= 9; x += 2) Bench(in4, x, -9, true);
        Bench(in4, -3, 9, true); Bench(in4, 3, 9, true);
        var g4 = AIBasePlanMap.Build(in4);
        var o4 = AIBasePlanMove.Objects(g4);
        var all4 = AIBasePlanMove.AllObjects(g4);
        var v4 = AIBasePlanRules.Check(g4, WithMany(MovesOf(o4.Select(o => o.N))), new BasePlanAsk());
        var r4 = Applied(null, v4, Now);
        foreach (var m in r4.Moves) { m.State = BasePlanMove.Done; m.Unix = r4.Unix + 10; }
        Program.Check(all4.Count == 12 && all4.All(o => o.N == 0) && o4.Count == 10 && o4.All(o => o.Outside) && v4.Moves.Count == 10 && Over(v4) == 0 && v4.MovesLeft == 2 && r4.MovesLeft == 2 && AIBasePlanMove.P7Due(r4),
            $"BASEPLANMOVE outside cap: twelve outside AI — ten lines, ten kept, moves_left {v4.MovesLeft} (before the cut), P7 due — {string.Join(" | ", v4.Warnings)}");

        // 5. a person's object outside the range is not in the facts (as before)
        var in5 = OutRoom();
        Bench(in5, 0, -9, false); Bench(in5, 4, -9, true);
        var o5 = AIBasePlanMove.Objects(AIBasePlanMap.Build(in5));
        Program.Check(o5.Count == 1 && o5[0].X == 4 && o5[0].Owner == BasePlanMove.OwnerAi,
            "BASEPLANMOVE outside cap: outside the range only an AI member's station is told (a person's not)");
    }
}
