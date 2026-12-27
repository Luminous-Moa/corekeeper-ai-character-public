// BAGMATCH — what the game moved into a bag and out of which holder (Core/AIBagMatch.cs), and which broken thing an item on the ground
// came from and what a thing picked up after merging on the ground still came from (Core/AILootMatch.cs); the source an item_from event
// says (Core/AIItemSource.cs).
using System.Collections.Generic;
using System.Linq;

public static class BagMatchTests
{
    const int Ore = 10, Sword = 20;

    static AIBagMatch.Side Side((int item, int variation, int n)[] before, (int item, int variation, int n)[] after)
    {
        var s = new AIBagMatch.Side();
        foreach (var x in before) s.Before[(x.item, x.variation)] = x.n;
        foreach (var x in after) s.After[(x.item, x.variation)] = x.n;
        return s;
    }
    static (int, int, int)[] C(params (int, int, int)[] items) => items;
    static string Text(List<AIBagMatch.Row> rows) => string.Join(" ", rows.Select(r => $"{r.Item.id}.{r.Item.variation}:{(r.Gave == null ? "-" : string.Join("+", r.Gave))}({r.Out}/{r.In})"));

    public static void Run() { Bag(); FullBag(); PartIn(); Crafts(); BossChest(); Ground(); FellAgain(); Merged(); Sources(); }

    static void Bag()
    {
        // a grave whose sword found its slot taken: the ore came, the sword stayed in it
        var grave = Side(C((Ore, 0, 12), (Sword, 2, 1)), C((Sword, 2, 1)));
        Program.Check(Text(AIBagMatch.Settle(Side(C((Ore, 0, 3)), C((Ore, 0, 15))), new[] { grave })) == "10.0:12(12/12)",
            "BAGMATCH-1 the bag gained what the grave lost: recorded; what stayed in the grave is no row");

        // two holders of the same item, and an item of another variation
        var a = Side(C((Ore, 0, 4)), C()); var b = Side(C((Ore, 0, 6), (Sword, 1, 1)), C((Ore, 0, 1)));
        Program.Check(Text(AIBagMatch.Settle(Side(C((Sword, 2, 1)), C((Ore, 0, 9), (Sword, 2, 1), (Sword, 1, 1))), new[] { a, b })) == "10.0:4+5(9/9) 20.1:0+1(1/1)",
            "BAGMATCH-2 two holders together lost what came in: each its own part; a variation is an item of its own");

        // a full bag: 5 left the item on the ground, 3 came in, 2 fell again
        Program.Check(Text(AIBagMatch.Settle(Side(C((Ore, 0, 996)), C((Ore, 0, 999))), new[] { Side(C((Ore, 0, 5)), C()) })) == "10.0:-(5/3)"
            && Text(AIBagMatch.Settle(Side(C(), C((Ore, 0, 7))), new[] { Side(C((Ore, 0, 5)), C()) })) == "10.0:-(5/7)"
            && Text(AIBagMatch.Settle(Side(C(), C()), new[] { Side(C((Ore, 0, 5)), C()) })) == "10.0:-(5/0)",
            "BAGMATCH-3 more left than came in, more came in than left, or nothing came in: left out");

        // one count that does not agree leaves the others recorded; a holder gone after the step leaves everything out
        var mixed = Side(C((Ore, 0, 5), (Sword, 0, 1)), C());
        var gone = Side(C((Ore, 0, 5)), C()); gone.Lost = true;
        Program.Check(Text(AIBagMatch.Settle(Side(C(), C((Ore, 0, 3), (Sword, 0, 1))), new[] { mixed })) == "10.0:-(5/3) 20.0:1(1/1)"
            && AIBagMatch.Settle(Side(C(), C((Ore, 0, 5))), new[] { gone }).All(r => r.Gave == null && r.Why != ""),
            "BAGMATCH-4 each item is settled by its own counts; a holder that could not be read again settles nothing");
    }

    // a grave opened with every slot taken: nothing moved, so there is no row, and what it gave is nothing
    static void FullBag()
    {
        var grave = Side(C((Ore, 0, 12), (Sword, 2, 1)), C((Ore, 0, 12), (Sword, 2, 1)));
        var rows = AIBagMatch.Settle(Side(C((Ore, 0, 3)), C((Ore, 0, 3))), new[] { grave });
        var some = AIBagMatch.Settle(Side(C(), C((Ore, 0, 12))), new[] { Side(C((Ore, 0, 12), (Sword, 2, 1)), C((Sword, 2, 1))) });
        Program.Check(rows.Count == 0 && AIBagMatch.GaveOf(rows, 0).Count == 0 && grave.After.Count == 2 && string.Join(",", AIBagMatch.GaveOf(some, 0).Select(kv => $"{kv.Key.id}:{kv.Value}")) == "10:12",
            "BAGMATCH-7 a grave nothing came out of gave nothing and still holds it all; one that gave some says what");
    }

    // three helmets off the ground and room for one: what came in is told when all that gave some are of one source
    static void PartIn()
    {
        AIBagMatch.Row Row(AIBagMatch.Side bag, params int[] of)
        {
            var row = AIBagMatch.Settle(bag, of.Select((_, i) => Side(C((Sword, 0, i + 1)), C())).ToArray())[0];
            AIBagMatch.PartIn(row, (i, j) => of[i] != 0 && of[i] == of[j]);
            return row;
        }
        string T(AIBagMatch.Row r) => r.Gave == null ? "-" + (r.Why != "" ? "" : "?") : string.Join("+", r.Gave);
        var one = Side(C(), C((Sword, 0, 1))); var two = Side(C(), C((Sword, 0, 2)));
        Program.Check(T(Row(one, 7, 7)) == "1+0" && T(Row(two, 7, 7)) == "1+1" && T(Row(one, 7, 8)) == "-" && T(Row(one, 7, 0)) == "-" && T(Row(one, 0, 0)) == "-" && T(Row(Side(C(), C()), 7, 7)) == "-",
            "BAGMATCH-9 less came in than left: that much is told of one source; of two, of one not known, or nothing in: left out");
    }

    static void Crafts()
    {
        string One(AIBagMatch.Side bag, int id, int asked) => AIBagMatch.Made(bag, id, asked, out var item, out int n) ? $"{item.id}.{item.variation}:{n}" : "-";
        Program.Check(One(Side(C((Ore, 0, 5)), C((Ore, 0, 3), (Sword, 0, 1))), Sword, 1) == "20.0:1" && One(Side(C((Ore, 0, 1)), C((Ore, 0, 5))), Ore, 2) == "10.0:4",
            "BAGMATCH-5 one craft: what the bag gained of its result (its materials went), as many as asked for or more");
        Program.Check(One(Side(C(), C((Sword, 0, 1))), Sword, 2) == "-" && One(Side(C(), C((Sword, 0, 1), (Ore, 0, 1))), Sword, 1) == "-" && One(Side(C(), C((Ore, 0, 1))), Sword, 1) == "-" && One(Side(C(), C()), Sword, 1) == "-",
            "BAGMATCH-5 fewer than asked for, something else beside it, another item, or nothing gained: not told");
    }

    // a boss's chest with 5 ore, a sword and 2 of another ore
    static void BossChest()
    {
        const int Gold = 30;
        var held = Side(C((Ore, 0, 5), (Sword, 0, 1), (Gold, 0, 2)), C()).Before;
        string Left(AIBagMatch.Remains l) => string.Join(",", new[] { Ore, Sword, Gold }.Where(i => l.Has((i, 0))));
        (int, int)[] No = new (int, int)[0], OreIn = { (Ore, 0) }, All = { (Ore, 0), (Sword, 0), (Gold, 0) };
        AIBagMatch.Remains Step(AIBagMatch.Remains l, AIBagMatch.Side s) { l.Check(s, No, All); l.Settle(s); return l; }

        var chest = Step(new AIBagMatch.Remains(held), Side(C((Ore, 0, 5), (Sword, 0, 1), (Gold, 0, 2)), C((Ore, 0, 2), (Gold, 0, 2))));
        bool taken = Left(chest) == "10,30";   // 3 ore and the sword went out: 2 ore and the gold are still the boss's
        Step(chest, Side(C((Ore, 0, 2), (Gold, 0, 2)), C((Ore, 0, 3), (Gold, 0, 2))));
        bool put = Left(chest) == "30";        // one ore put in: no ore of it is known to be the boss's any more, the gold is
        chest.Check(Side(C((Ore, 0, 3), (Gold, 0, 1)), C()), No, No);
        Program.Check(taken && put && Left(chest) == "" && chest.Kinds == 0,
            "BAGMATCH-6 a boss's chest: what is taken leaves the rest its own; an item put in, or one whose count is not what is left (moved unseen), is not told as the boss's from then on, the others are");
        // one slot changed with a hand: ore of another's put in where a sword was taken out — the ore is not known any more, the gold is
        var swapped = new AIBagMatch.Remains(held); var swap = Side(C((Ore, 0, 5), (Sword, 0, 1), (Gold, 0, 2)), C((Ore, 0, 7), (Gold, 0, 2)));
        swapped.Check(swap, OreIn, new[] { (Sword, 0) }); swapped.Settle(swap);
        // the same ore put in and taken out in one step, the count as it was: only the ore is not known
        var both = new AIBagMatch.Remains(held); var same = Side(C((Ore, 0, 5), (Sword, 0, 1), (Gold, 0, 2)), C((Ore, 0, 5), (Sword, 0, 1), (Gold, 0, 2)));
        both.Check(same, OreIn, OreIn); both.Settle(same);
        Program.Check(Left(swapped) == "30" && Left(both) == "20,30", $"BAGMATCH-8 a swap touches the items it moves alone, each by its own count; an item both put in and taken out in one step is not told as the boss's [{Left(swapped)}] [{Left(both)}]");
        var gone = Side(C((Ore, 0, 5)), C()); gone.Lost = true;
        Program.Check(Step(new AIBagMatch.Remains(held), gone).Kinds == 0, "BAGMATCH-6 a chest that could not be read again: nothing in it is told as the boss's");

        // RewardRemains preserves boss-reward tracking when extra copies of a tracked item are stored, and clears once original loot is taken or chest is emptied/lost.
        var reward = new AIBagMatch.RewardRemains(held);
        reward.Settle(Side(C((Ore, 0, 5), (Sword, 0, 1), (Gold, 0, 2)), C((Ore, 0, 8), (Sword, 0, 1), (Gold, 0, 2))));
        bool keepOnStore = reward.Kinds == 3 && reward.LeftOf((Ore, 0)) == 5;
        reward.Settle(Side(C((Ore, 0, 8), (Sword, 0, 1), (Gold, 0, 2)), C((Ore, 0, 8))));
        bool keepAfterOthersTaken = reward.Kinds == 1 && reward.LeftOf((Ore, 0)) == 5 && reward.LeftOf((Sword, 0)) == 0 && reward.LeftOf((Gold, 0)) == 0;
        reward.Settle(Side(C((Ore, 0, 8)), C((Ore, 0, 3))));
        bool clearedAfterOriginalTaken = reward.Kinds == 0 && reward.LeftOf((Ore, 0)) == 0;
        var rewardGone = new AIBagMatch.RewardRemains(held);
        rewardGone.Settle(gone);
        Program.Check(keepOnStore && keepAfterOthersTaken && clearedAfterOriginalTaken && rewardGone.Kinds == 0,
            "BAGMATCH-9 RewardRemains keeps boss reward flag when storing extra copies of tracked loot and clears when original loot is taken or chest is lost");
    }

    static AILootMatch.Dead Dead(string kind, float x, bool one, params int[] items) => new AILootMatch.Dead
    {
        Kind = kind, One = one, Boxes = new[] { new AILootMatch.Box { X = x, Z = 0f, Half = AILootMatch.HalfOf(1) } }, Items = new HashSet<(int, int)>(items.Select(i => (i, 0))),
    };
    static string Of(float x, int item, params AILootMatch.Dead[] dead) { var fit = new List<int>(); AILootMatch.Match(dead, x, 0f, (item, 0), fit, out int one, out string kind); return $"{one}/{kind ?? "-"}{(fit.Count > 1 ? "/" + string.Join("+", fit) : "")}"; }

    static void Ground()
    {
        var slime = Dead("Slime", 0f, false, Ore); var slime2 = Dead("Slime", 0.2f, false, Ore); var larva = Dead("Larva", 0.1f, false, Ore);
        var grave = Dead("grave", 0f, true, Ore, Sword); var grave2 = Dead("grave", 0.1f, true, Ore);
        Program.Check(Of(0.1f, Ore, slime, Dead("Larva", 5f, false, Ore)) == "0/Slime" && Of(0.3f, Sword, larva, grave) == "1/grave", "LOOTMATCH-1 one dead thing fits the place and the item: that one");
        Program.Check(Of(0.1f, Ore, slime, slime2) == "-1/Slime/0+1" && Of(0.05f, Ore, grave, grave2) == "-1/-/0+1", "LOOTMATCH-2 several of one kind: the kind; nothing when it matters which one it was (a grave)");
        Program.Check(Of(0.1f, Ore, slime, larva) == "-1/-/0+1", "LOOTMATCH-3 several of different kinds: nothing");
        Program.Check(Of(0.1f, Sword, slime) == "-1/-", "LOOTMATCH-4 the place fits, the item does not: nothing");
        Program.Check(AILootMatch.Appeared(new[] { 7 }, new[] { 7, 9 }, out int one) && one == 9 && !AILootMatch.Appeared(new[] { 7 }, new[] { 7 }, out _) && !AILootMatch.Appeared(new int[0], new[] { 7, 9 }, out _),
            "LOOTMATCH-6 a boss's chest is the one that was not there before; one that stood there is not, and of two new ones neither");
        Program.Check(Of(0.5f, Ore, slime) == "-1/-" && AILootMatch.HalfOf(3) > 0.89f, "LOOTMATCH-5 the item fits, the place does not: nothing (0.3 tiles for each tile of width)");
    }

    // the new things on the ground that keep the origin of what a full bag let fall again
    static void FellAgain()
    {
        string Kept(int fell, (float, float, int, string)[] from, params (int thing, float x, int n)[] now)
        {
            var r = new AILootMatch.Refall<int, string>((a, b) => a == b);
            r.Add(fell, from);
            string near = string.Join("", now.Select(t => r.Back(t.thing, t.x, 0f, t.n) ? "" : "x" + t.thing));
            return string.Join(" ", r.Settled().Select(s => $"{s.thing}:{s.of}")) + near;
        }
        (float, float, int, string)[] From(params (float x, int n, string of)[] l) => l.Select(f => (f.x, 0f, f.n, f.of)).ToArray();
        Program.Check(Kept(3, From((1f, 3, "grave")), (5, 1f, 3)) == "5:grave" && Kept(1, From((1f, 1, "grave"), (2f, 1, "slime")), (5, 2f, 1)) == "5:slime" && Kept(3, From((1f, 1, "grave"), (2f, 2, null)), (5, 1f, 1), (6, 2f, 2)) == "5:grave",
            "REFALL-1 a new thing where the one picked up lay keeps its origin; of two that gave some, the place says which fell; one of no known origin gives none");
        Program.Check(Kept(3, From((1f, 3, "grave")), (5, 1f, 2)) == "" && Kept(1, From((1f, 1, "grave")), (5, 1f, 1), (6, 1f, 1)) == "" && Kept(1, From((1f, 1, "grave"))) == "",
            "REFALL-2 not as many as fell (another count, one more beside it, none): nothing");
        Program.Check(Kept(2, From((1f, 1, "grave"), (1f, 1, "slime")), (5, 1f, 1), (6, 1f, 1)) == "" && Kept(2, From((1f, 1, "grave"), (1f, 1, null)), (5, 1f, 1), (6, 1f, 1)) == "" && Kept(2, From((1f, 1, "grave"), (1f, 1, "grave")), (5, 1f, 1), (6, 1f, 1)) == "5:grave 6:grave",
            "REFALL-3 two origins at one place: nothing; the same one: kept");
        Program.Check(Kept(1, From((1f, 1, "grave")), (5, 1.5f, 1), (6, 1f, 1)) == "6:gravex5", "REFALL-4 a new thing at another place is no part of it");
        var two = From((1f, 1, "grave"), (2f, 5, "slime"));
        Program.Check(Kept(6, two, (5, 1f, 1), (6, 2f, 5)) == "5:grave 6:slime" && Kept(6, two, (5, 1f, 5), (6, 2f, 1)) == "" && Kept(4, two, (5, 1f, 1), (6, 2f, 3)) == "5:grave 6:slime" && Kept(4, two, (5, 1f, 2), (6, 2f, 2)) == "",
            "REFALL-5 as many as fell in all, but more at one place than lay there: nothing, whether none of it or some of it came in");
    }

    // things of one item told an origin on one tile (5,5); the game merged some of them into one that is picked up
    static void Merged()
    {
        AIItemSource From(string k, string name, int x) => new AIItemSource { K = k, Name = name, Tile = new[] { x, 4 } };
        var slime = From("enemy", "OrangeSlime", 1); var slime2 = From("enemy", "OrangeSlime", 9); var grave = From("grave", "ChatGPT", 2); var grave2 = From("grave", "Luminous", 3);
        AILootMatch.Laid<int, AIItemSource> Laid(params (int thing, AIItemSource of, int n)[] l)
        {
            var laid = new AILootMatch.Laid<int, AIItemSource>((a, b) => a.Fits(b), (a, b) => a.With(b));
            foreach (var t in l) laid.Tell(t.thing, t.of, (Ore, 0), t.n, 5, 5);
            return laid;
        }
        var on = new HashSet<int>();   // the things on the ground now
        bool There(int t) => on.Contains(t);
        AIBagMatch.Side Holds(int n) => Side(C((Ore, 0, n)), C());
        string Picked(AILootMatch.Laid<int, AIItemSource> laid, int thing, int n) { var of = laid.Picked(thing, Holds(n), There, out string why); return of != null ? of.ToString() : "-" + (why != "" ? " " + why : ""); }

        on.Clear(); on.Add(1);
        var three = Laid((1, slime, 1), (2, slime2, 1), (3, slime, 1));
        Program.Check(Picked(three, 1, 1) == "enemy OrangeSlime (1,4)" && Picked(three, 1, 3) == "enemy OrangeSlime",
            "MERGED-1 picked up holding what it was told: its own origin; 1+1+1 of one kind that died at different tiles, two gone from its tile: all of them, with no tile");
        on.Clear(); on.Add(1);
        Program.Check(Picked(Laid((1, grave, 7)), 1, 13) == "- merged on the ground with others: 13, 7 of them known" && Picked(Laid((1, grave, 7), (2, grave2, 5)), 1, 12) == "- merged on the ground with things of another origin: 12"
            && Picked(Laid((1, grave, 7), (2, grave, 5)), 1, 13) == "- merged on the ground with others: 13, 12 of them known" && Picked(Laid((1, grave, 7)), 1, 5) == "- 5 on the ground, 7 when its origin was told" && Picked(Laid(), 1, 3) == "-",
            "MERGED-2 a grave's 7 with 6 of no known origin, two graves' things, a count that is not all of them, fewer than told: no origin, and why; a thing told none: none");
        on.Clear(); on.Add(3);
        Program.Check(Picked(Laid((1, slime, 2), (2, slime2, 3), (3, slime, 4)), 3, 9) == "enemy OrangeSlime",
            "MERGED-3 merged one after another (1 into 2, 2 into 3): the things gone make up the rest, all of them");

        on.Clear(); on.Add(1); on.Add(2);
        var taken = Laid((1, slime, 1), (2, slime, 1));
        taken.Taken(2, Side(C((Ore, 0, 1)), C()), There); on.Remove(2);
        Program.Check(Picked(taken, 1, 2) == "- merged on the ground with others: 2, 1 of them known",
            "MERGED-4 a thing a bag took from is gone, but not merged: not counted");
        on.Clear(); on.Add(1); on.Add(3);
        var used = Laid((1, slime, 1), (2, slime, 1), (3, slime, 1));
        bool first = Picked(used, 1, 2) == "enemy OrangeSlime (1,4)";
        used.Taken(1, Holds(2), There); on.Remove(1);
        var still = Laid((1, slime, 1), (2, slime, 1), (3, slime, 1)); on.Add(1);
        still.Taken(1, Side(C((Ore, 0, 1)), C()), There); on.Remove(1);
        Program.Check(first && Picked(used, 3, 2) == "- merged on the ground with others: 2, 1 of them known" && Picked(still, 3, 2) == "enemy OrangeSlime (1,4)",
            "MERGED-5 what went into a thing picked up is not counted again; a thing picked up holding what it was told leaves the gone ones");
        on.Clear(); on.Add(1); on.Add(3);
        var kept = Laid((1, slime, 1), (2, slime, 1)); kept.Forget(There);
        var alone = Laid((2, slime, 1)); alone.Forget(There); alone.Tell(3, slime, (Ore, 0), 1, 5, 5);
        Program.Check(Picked(kept, 1, 2) == "enemy OrangeSlime (1,4)" && Picked(alone, 3, 2) == "- merged on the ground with others: 2, 1 of them known",
            "MERGED-6 a thing gone is kept while one of its item with an origin lies on its tile, forgotten when none does");

        // a grave's 7 and 6 of no known origin picked up into a bag with room for 10: none of it keeps an origin, after it fell again either
        on.Clear(); on.Add(1);
        var mixed = Laid((1, grave, 7));
        var none = mixed.Picked(1, Holds(13), There, out _);
        var again = new AILootMatch.Refall<int, AIItemSource>((a, b) => a == b);
        again.Add(3, new[] { (1f, 1f, 13, none) });
        bool back = again.Back(4, 1f, 1f, 3);
        Program.Check(none == null && back && again.Settled().Count == 0, "MERGED-7 what had no origin when picked up has none when it falls again");
    }

    static void Sources()
    {
        AIItemSource From(string k, string name, int x, string foe = "", string via = "") => new AIItemSource { K = k, Name = name, Foe = foe, Via = via, Tile = new[] { x, 4 } };
        var slime = From("enemy", "OrangeSlime", 1); var slime2 = From("enemy", "OrangeSlime", 9);
        var boss = From("boss", "SlimeBoss", 1, "ab.1:7:1"); var bossChest = From("boss", "SlimeBoss", 2, "ab.1:7:1", "chest"); var boss2 = From("boss", "SlimeBoss", 1, "ab.1:8:1");
        var chest = From("chest", "Chest", 1); var chest2 = From("chest", "Chest", 2); var bench = From("make", "WoodenWorkBench", 1); var hand = From("make", "hand", 1);
        Program.Check(slime.Key("Slime") == slime2.Key("Slime") && slime.Key("Slime") != slime.Key("Wood") && boss.Key("Slime") == bossChest.Key("Slime") && boss.Key("Slime") != boss2.Key("Slime") && chest.Key("Wood") != chest2.Key("Wood") && bench.Key("Torch") != hand.Key("Torch"),
            "ITEMFROM-1 told once for an item and its source: a kind of enemy anywhere, a boss's kill (its chest too), a chest at its tile, a kind of station");
        Program.Check(string.Join(" ", boss.Ents("SlimeSword")) == "item:SlimeSword enemy:SlimeBoss boss:ab.1:7:1" && string.Join(" ", bench.Ents("Torch")) == "item:Torch item:WoodenWorkBench" && string.Join(" ", hand.Ents("Torch")) == "item:Torch" && string.Join(" ", From("break", "Wood", 1).Ents("Wood")) == "item:Wood",
            "ITEMFROM-2 the event's keys: the item and its source; made by hand is no thing of the game");
        string Read(AIItemSource f) => AIItemSource.KeyOf((Dictionary<string, object>)ExpJson.Parse($"{{\"item\":\"Slime\",\"count\":2,\"src\":{f.Json()},\"tile\":[{f.Tile[0]},{f.Tile[1]}],\"me\":[0,0]{(f.Foe != "" ? $",\"foe\":{ExpJson.S(f.Foe)}" : "")}}}"));
        Program.Check(new[] { slime, boss, bossChest, chest, bench, hand }.All(f => Read(f) == f.Key("Slime")) && AIItemSource.KeyOf(new Dictionary<string, object> { ["item"] = "Slime" }) == null,
            "ITEMFROM-3 the pair read back from a saved event is the one it was written for");
        var grave = From("grave", "ChatGPT", 1);
        Program.Check(grave.EachTime && !slime.EachTime && !boss.EachTime && Read(grave) == null && string.Join(" ", grave.Ents("Slime")) == "item:Slime player:ChatGPT" && grave.Key("Slime") != From("grave", "ChatGPT", 2).Key("Slime") && grave.Key("Slime") != From("grave", "Luminous", 1).Key("Slime"),
            "ITEMFROM-4 out of someone else's grave: told each time, so a saved one is no pair told already; its key is the owner; two graves are two sources");
    }
}
