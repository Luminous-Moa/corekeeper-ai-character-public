// FSPAN — one stretch of being engaged, as the record and the report's recent fights count it (Core/AIFightSpan.cs).
using System.Collections.Generic;
using System.Linq;

public static class FightSpanTests
{
    static AIFightSpan.Foe Slime(int index) => new AIFightSpan.Foe { Index = index, Version = 1, Id = "Slime" };
    static AIFightSpan.Foe Boss(int[] tile = null) => new AIFightSpan.Foe { Index = 9, Version = 1, Id = "SlimeBoss", IsBoss = true, Mark = "a.1:9:1", Tile = tile };
    static ExpMoment At(int x, params string[] near) => new ExpMoment { T = 1000 + x, Play = x, Tile = new[] { x, 0 }, With = near };
    static string Counts(Dictionary<string, int> d) => string.Join(",", d.Select(kv => kv.Key + ":" + kv.Value));

    // one scan a second from a to b (both in), the same enemies, the character at tile (second, 0)
    static List<AIFightSpan> Scans(ref AIFightSpan span, int a, int b, int hp, int downs, params AIFightSpan.Foe[] foes)
    {
        var closed = new List<AIFightSpan>();
        for (int t = a; t <= b; t++) { var c = AIFightSpan.Look(ref span, t, foes, foes.Length > 0 ? At(t) : null, hp, 200, downs); if (c != null) closed.Add(c); }
        return closed;
    }

    public static void Run()
    {
        Normal(); BossLeft(); Own();
    }

    // a normal fight: from the first look with an enemy to the last one, closed 5 s after it
    static void Normal()
    {
        AIFightSpan span = null;
        var none = Scans(ref span, 1, 9, 100, 0);
        Program.Check(none.Count == 0 && span == null, "FSPAN-1 nobody near: no span");
        AIFightSpan.Look(ref span, 10f, new[] { Slime(1), Slime(2) }, At(10, "Gemini(AI)"), 90, 200, 0);
        AIFightSpan.Look(ref span, 12f, new[] { Slime(1) }, At(12, "Gemini(AI)", "Luminous(호스트)"), 80, 200, 0);
        var early = Scans(ref span, 13, 16, 150, 0);
        var closed = Scans(ref span, 17, 17, 150, 0);
        var f = closed.Count == 1 ? closed[0] : null;
        Program.Check(early.Count == 0 && f != null && span == null && f.Secs == 2f && f.First.Tile[0] == 10 && f.At.Tile[0] == 12 && f.EndHp == 80 && Counts(f.Enemies) == "Slime:2" && string.Join(",", f.With) == "Gemini(AI),Luminous(호스트)" && f.Boss == "",
            "FSPAN-1 a normal fight closes 5 s after its last engaged look: its length, place, health and people are those of the engaged looks, not of the 5 s after");
    }

    // a boss left behind: its span ends at the last look it was engaged in; slimes met later are another span
    static void BossLeft()
    {
        AIFightSpan span = null;
        Scans(ref span, 10, 20, 100, 0, Boss(new[] { 3, 4 }));
        var closed = Scans(ref span, 21, 40, 100, 0);
        var f = closed.Count == 1 ? closed[0] : null;
        Program.Check(f != null && span == null && f.Boss == "SlimeBoss" && f.BossMark == "a.1:9:1" && f.Secs == 10f && f.At.Tile[0] == 20 && f.BossTile[0] == 3, "FSPAN-2 a boss no longer engaged does not keep the span going");
        // slimes still there when the boss is gone: the boss's span closes 5 s after the boss, the slimes open the next at that look
        AIFightSpan mixed = null;
        Scans(ref mixed, 10, 12, 100, 0, Slime(1), Boss());
        var first = Scans(ref mixed, 13, 17, 100, 0, Slime(1));
        Program.Check(first.Count == 1 && first[0].Boss == "SlimeBoss" && first[0].BossTile == null && mixed != null && mixed.Boss == "" && mixed.Start == 17f && Counts(mixed.Enemies) == "Slime:1",
            "FSPAN-3 a span with a boss closes 5 s after the boss; the enemies still there open the next one; no tile for a boss never on screen");
    }

    // damage, downs and the fallen are each span's own
    static void Own()
    {
        AIFightSpan span = null;
        Scans(ref span, 10, 12, 100, 3, Boss(), Slime(1));
        span.Hurt(40);
        span.Fall(1, 1); span.Fall(1, 1); span.Fall(7, 1); span.Leave(9, 1);
        var a = Scans(ref span, 13, 17, 60, 4, Slime(2)).Single();
        bool standing = span.Standing().Count == 1 && span.Standing()[0] == (2, 1);
        span.Hurt(5); span.Fall(1, 1); span.Fall(2, 1);
        var b = Scans(ref span, 18, 22, 60, 4).Single();
        Program.Check(a.Damage == 40 && a.Downs == 1 && Counts(a.Fell) == "Slime:1" && standing && b.Damage == 5 && b.Downs == 0 && Counts(b.Fell) == "Slime:1",
            "FSPAN-4 each span counts its own damage and downs; an enemy falls once and only in a span it was engaged in; one that left is not counted");
    }
}
