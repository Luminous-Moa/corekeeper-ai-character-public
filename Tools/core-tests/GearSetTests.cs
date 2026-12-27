// The gear sets' pure rules (Core/AIGearSetBook.cs): the received list and its file, when a set is worn, and the swaps that fill the presets;
// and the set's weapon in the weapon pick (Core/AICombatDecide.cs).
using System;
using System.Collections.Generic;
using System.Linq;

public static class GearSetTests
{
    static readonly Dictionary<string, string> Types = new Dictionary<string, string>
    {
        ["HelmA"] = "Helm", ["HelmB"] = "Helm", ["HelmC"] = "Helm", ["ChestA"] = "BreastArmor", ["ChestB"] = "BreastArmor", ["LegsA"] = "PantsArmor", ["LegsB"] = "PantsArmor",
        ["RingA"] = "Ring", ["RingB"] = "Ring", ["RingC"] = "Ring", ["NeckA"] = "Necklace", ["OffA"] = "Offhand", ["Sword"] = "MeleeWeapon", ["Bow"] = "RangeWeapon", ["Slime"] = "Creature",
    };
    static (string id, string type) Item(string name) => Types.TryGetValue(name, out var t) ? (name, t) : (null, "");
    static string Armor(string x) => $"\"head\":\"Helm{x}\",\"chest\":\"Chest{x}\",\"legs\":\"Legs{x}\"";
    static string Written(string name, bool def, string parts, string rest = "") => $"{{\"name\":\"{name}\",\"default\":{(def ? "true" : "false")},\"parts\":{{{parts}}}{rest}}}";
    // … with every accessory and the offhand that parts does not write as "비움"
    static string Set(string name, bool def, string parts, string rest = "")
        => Written(name, def, parts + string.Concat(GearParts.All.Where(p => !GearParts.Armor(p) && !parts.Contains($"\"{p}\"")).Select(p => $",\"{p}\":\"비움\"")), rest);
    static string List(params string[] sets) => "{\"sets\":[" + string.Join(",", sets) + "]}";
    static GearSetBook Book(int worn, params string[] sets)
    {
        var b = new GearSetBook(); var why = new List<string>();
        Program.Check(b.Receive(List(sets), worn, Item, why), "GEARSET scene: the list is taken" + (why.Count == 0 ? "" : " — " + string.Join(" / ", why)));
        return b;
    }

    public static void Run()
    {
        Received();
        File();
        Fill();
        Stops();
        Worn();
        Pick();
        Hand();
        Weapon();
    }

    static void Received()
    {
        string Refused(string json) { var b = Book(0, Set("평소용", true, Armor("A"))); string was = b.Write(); var why = new List<string>(); bool took = b.Receive(json, 0, Item, why); return !took && b.Write() == was ? string.Join(" / ", why) : "taken"; }
        string A = Set("평소용", true, Armor("A"));
        Program.Check(Refused(List(A, Set("b", false, Armor("A")), Set("c", false, Armor("A")), Set("d", false, Armor("A")))) == "세팅은 3개까지", "GEARSET 1. four sets are refused and nothing changes");
        Program.Check(Refused(List(A, Set("평소용", false, Armor("B")))).StartsWith("세팅 이름 '평소용':", StringComparison.Ordinal) && Refused(List(Set("a→b", true, Armor("A")))).StartsWith("세팅 이름 'a→b':", StringComparison.Ordinal)
            && Refused(List(Set(new string('가', 21), true, Armor("A")))) != "taken", "GEARSET 2. a name twice, a name with an arrow and a name over 20 characters are refused");
        Program.Check(Refused(List(Set("a", false, Armor("A")))) == "기본 세팅은 하나여야 함" && Refused(List(A, Set("b", true, Armor("B")))) == "기본 세팅은 하나여야 함", "GEARSET 3. exactly one default");
        Program.Check(Refused(List(Set("a", true, "\"head\":\"HelmA\",\"chest\":\"ChestA\""))) == "a: 머리·상의·하의를 모두 정해야 함(빠진 것: 하의)", "GEARSET 4. head, chest and legs are all named");
        Program.Check(Refused(List(Written("a", true, Armor("A") + ",\"ring1\":\"RingA\",\"ring2\":\"\",\"offhand\":\"비움\""))) == "a: 적지 않은 칸: 목걸이·반지2(끼울 것이 없으면 \"비움\")", "GEARSET 61. an accessory or offhand not written is refused by its name");
        var empty = Book(0, Set("a", true, Armor("A"))).Named("a");
        Program.Check(empty.Parts.Count == 3 && empty.Want("offhand") == "" && Refused(List(Set("a", true, "\"head\":\"HelmA\",\"chest\":\"ChestA\",\"legs\":\"비움\""))) == "a: 머리·상의·하의를 모두 정해야 함(빠진 것: 하의)",
            "GEARSET 62. an accessory or offhand written as 비움 is taken and stays unset, armor so written is refused");
        Program.Check(Refused(List(Set("a", true, Armor("A") + ",\"ring1\":\"NeckA\""))) != "taken" && Refused(List(Set("a", true, Armor("A") + ",\"ring3\":\"RingA\""))) != "taken" && Refused(List(Set("a", true, Armor("A") + ",\"ring1\":\"Nope\""))) != "taken",
            "GEARSET 5. an item of another kind, an unknown part and an unknown item are refused");
        Program.Check(Refused(List(Set("a", true, Armor("A"), ",\"weapon\":\"Bow\""))) == "a 무기 Bow: 근접 무기만", "GEARSET 6. the weapon is a melee one");
        bool Bad(string when) => Refused(List(Set("a", true, Armor("A"), ",\"when\":[" + when + "]"))) != "taken";
        Program.Check(Bad("{}") && Bad("{\"fight\":{}}") && Bad("{\"fight\":{\"min\":0}}") && Bad("{\"fight\":{\"foe\":\"Nope\"}}") && Bad("{\"hp_below\":0}") && Bad("{\"hp_below\":100}") && Bad("{\"do\":[]}") && Bad("{\"do\":[\"dance\"]}")
            && Bad("{\"area\":[\"None\"]}") && Bad("{\"rain\":true}"), "GEARSET 7. an empty condition, a value out of range and an unknown name are refused");
        var why2 = new List<string>(); new GearSetBook().Receive(List(Set("a", false, "\"head\":\"HelmA\"")), 0, Item, why2);
        Program.Check(why2.Count == 2, "GEARSET 8. every reason is told at once");

        // presets: the same name keeps its own, the default takes the worn one, the rest the lowest left
        var p = Book(1, Set("전투용", false, Armor("B")), A, Set("사막용", false, Armor("A")));
        Program.Check(p.Named("평소용").Preset == 1 && p.Named("전투용").Preset == 0 && p.Named("사막용").Preset == 2, "GEARSET 9. the default takes the worn preset, the others the lowest left");
        p.Receive(List(Set("새것", false, Armor("A")), Set("사막용", true, Armor("A"))), 1, Item, new List<string>());
        Program.Check(p.Named("사막용").Preset == 2 && p.Named("새것").Preset == 0, "GEARSET 10. a set whose name stays keeps its preset");

        // the field's choices
        var h = Book(0, A, Set("전투용", false, Armor("B") + ",\"ring1\":\"RingA\""));
        h.Named("전투용").Hand["head"] = "HelmC"; h.Named("전투용").Hand["ring1"] = ""; h.Named("평소용").Hand["head"] = "HelmC";
        h.Receive(List(A, Set("전투용", false, "\"head\":\"HelmB\",\"chest\":\"ChestA\",\"legs\":\"LegsB\",\"ring1\":\"RingB\"")), 0, Item, new List<string>());
        Program.Check(h.Named("전투용").Want("head") == "HelmC" && h.Named("전투용").Want("ring1") == "RingB" && h.Named("전투용").Want("chest") == "ChestA" && h.Named("평소용").Want("head") == "HelmC",
            "GEARSET 11. a new list clears the field's choice only of a part whose item it changes");
        string same = h.Write(); h.Receive(List(A, Set("전투용", false, "\"head\":\"HelmB\",\"chest\":\"ChestA\",\"legs\":\"LegsB\",\"ring1\":\"RingB\"")), 0, Item, new List<string>());
        Program.Check(h.Write() == same, "GEARSET 12. the same list again changes nothing");
        Program.Check(Refused(List(Set("Sword용", true, Armor("A")))) == "세팅 이름 'Sword용': 품목 이름은 쓸 수 없음" && Refused(List(Set("Swords", true, Armor("A")))) == "taken", "GEARSET 52. a name with an item's name in it is refused");
    }

    static void File()
    {
        var b = Book(0, Set("평소용", true, Armor("A"), ",\"note\":\"채굴 \\\"두루\\\"\",\"when\":[{\"hp_below\":50,\"do\":[\"hunt\"]},{\"area\":[\"Desert\",\"Mold\"]}]"),
            Set("전투용", false, Armor("B") + ",\"offhand\":\"OffA\"", ",\"weapon\":\"Sword\",\"when\":[{\"fight\":{\"min\":3,\"boss\":true,\"foe\":\"Slime\",\"helping\":true}},{\"fight\":true}]"));
        b.Named("전투용").Hand["head"] = "HelmC"; b.Named("전투용").Hand["offhand"] = "";
        string text = b.Write(); var r = GearSetBook.TryRead(text);
        Program.Check(r != null && r.Write() == text && r.Named("전투용").Want("offhand") == "" && r.Named("전투용").When[0].Min == 3 && r.Named("평소용").When[1].Area.Count == 2, "GEARSET 13. the file read back is the same book");
        Program.Check(GearSetBook.TryRead("{\"version\":1,\"sets\":[]}")?.Sets.Count == 0, "GEARSET 14. a file with no set is a book");
        string old = "{\"version\":1,\"sets\":[{\"name\":\"평소용\",\"preset\":0,\"default\":true,\"parts\":{" + Armor("A") + "}}]}";
        Program.Check(GearSetBook.TryRead(old)?.Write() == old, "GEARSET 63. a file whose set names no accessory is read as it is");
        Program.Check(GearSetBook.TryRead("") == null && GearSetBook.TryRead("{\"sets\":[]}") == null && GearSetBook.TryRead(text.Replace("\"version\":1", "\"version\":2")) == null && GearSetBook.TryRead(text.Replace("\"preset\":1", "\"preset\":0")) == null
            && GearSetBook.TryRead(text.Substring(0, text.Length / 2)) == null, "GEARSET 15. no text, no or another version, a preset twice and a cut file are not read");
    }

    // ---- the fill: presets 0..2 at slots 50 + 10 * preset + the part's place, the bag at 0..19
    static GearFillState State(GearSetBook b, int worn, string slots, string bag, int bagSlots = 20)
    {
        var f = new GearFillState { Sets = b.Sets, Worn = worn };
        for (int p = 0; p < 3; p++) for (int i = 0; i < 7; i++) f.Slots.Add(new GearSlotNow { Slot = 50 + 10 * p + i, Part = GearParts.All[i], Preset = p });
        for (int i = 0; i < bagSlots; i++) f.Bag.Add(new GearSlotNow { Slot = i });
        // "0.head=HelmA 1.ring1=RingA:0" / "12=HelmB:80:1" — item:durability:variation, durability 0 broken, "!" not free
        foreach (var x in slots.Split(' ', StringSplitOptions.RemoveEmptyEntries)) { var kv = x.Split('='); f.Slots.Find(s => s.Preset + "." + s.Part == kv[0]).Thing = Thing(kv[1]); }
        foreach (var x in bag.Split(' ', StringSplitOptions.RemoveEmptyEntries)) { var kv = x.Split('='); f.Bag.Find(s => s.Slot == int.Parse(kv[0])).Thing = Thing(kv[1]); }
        return f;
    }
    static GearThing Thing(string t)
    {
        bool free = !t.StartsWith("!", StringComparison.Ordinal); var a = t.TrimStart('!').Split(':'); int dur = a.Length > 1 ? int.Parse(a[1]) : 100;
        return new GearThing { Item = a[0], Dur = dur, Broken = dur <= 0, Variation = a.Length > 2 ? int.Parse(a[2]) : 0, Free = free };
    }
    static string Step(GearFillState f)
    {
        if (!GearSetFill.Next(f, out var sw)) return "-";
        string Name(GearSlotNow s) => s.Preset < 0 ? s.Slot.ToString() : s.Preset + "." + s.Part;
        string t = $"{Name(sw.From)}>{Name(sw.To)}";
        var x = sw.From.Thing; sw.From.Thing = sw.To.Thing; sw.To.Thing = x;
        return t;
    }
    static string Steps(GearFillState f) { var l = new List<string>(); for (int i = 0; i < 64; i++) { string s = Step(f); if (s == "-") return string.Join(" ", l); l.Add(s); } return "no end"; }

    static void Fill()
    {
        var two = Book(0, Set("평소용", true, Armor("A") + ",\"necklace\":\"NeckA\""), Set("전투용", false, Armor("B") + ",\"ring1\":\"RingA\",\"ring2\":\"RingB\""));
        Program.Check(Steps(State(two, 0, "", "10=ChestB 11=LegsA 12=HelmA 13=RingB")) == "12>0.head 11>0.legs 10>1.chest 13>1.ring2", "GEARSET 16. the worn set first, head to offhand; a part whose item is nowhere is passed over");
        Program.Check(Steps(State(two, 1, "", "12=HelmA 13=HelmB")) == "13>1.head 12>0.head", "GEARSET 17. the worn set comes before the list's order");
        Program.Check(Steps(State(two, 0, "", "10=!HelmA 11=HelmA:0 12=HelmA:40 13=HelmA:90 14=HelmA:10:2")) == "14>0.head", "GEARSET 18. a piece not free or broken is left; of the same item the higher variation, then the more durability");
        Program.Check(Steps(State(two, 0, "0.head=HelmB 1.head=HelmA", "")) == "1.head>0.head", "GEARSET 19. two pieces in each other's place are swapped once");
        var both = Book(0, Set("평소용", true, Armor("A")), Set("전투용", false, Armor("A")));
        Program.Check(Steps(State(both, 1, "0.head=HelmA 1.head=HelmB", "")) == "", "GEARSET 20. a piece in its own set's place is not taken by another set");
        Program.Check(Steps(State(two, 0, "1.head=HelmA", "")) == "" && Steps(State(two, 0, "0.head=HelmC:0 1.head=HelmA", "")) == "", "GEARSET 21. armor is not taken from a set when an empty slot or a broken piece would take its place");
        Program.Check(Steps(State(two, 0, "2.head=HelmA", "")) == "2.head>0.head", "GEARSET 22. a preset with no set gives its armor to an empty slot");
        Program.Check(Steps(State(two, 0, "1.ring1=RingB 1.ring2=RingA", "")) == "" && Steps(State(two, 0, "1.ring1=RingB 1.ring2=RingC", "10=RingA")) == "10>1.ring2", "GEARSET 23. two rings stand either way round; the one left over makes room");
        Program.Check(Steps(State(two, 0, "0.necklace=NeckA 0.offhand=OffA 0.ring1=RingC 1.necklace=NeckA 1.ring1=RingC 1.ring2=RingC", "10=Wood")) == "0.offhand>11 0.ring1>12 1.necklace>13",
            "GEARSET 24. what a set names nothing for goes into the bag, past the hotbar; a piece where a missing one is wanted stays");
        Program.Check(Steps(State(two, 0, "1.head=HelmC 2.head=HelmC 2.ring1=RingC", "", 11)) == "2.head>10 2.ring1>0", "GEARSET 25. armor in a set's preset stays; a preset with no set is emptied, the hotbar last");
        var full = State(two, 0, "0.head=HelmC 2.ring1=RingC", "0=HelmA 1=Wood", 2);
        Program.Check(Steps(full) == "0>0.head", "GEARSET 26. a full bag still swaps; nothing is taken out");
        var rest = State(two, 0, "", "10=HelmA 11=LegsA"); rest.Rest.Add(50);
        Program.Check(Steps(rest) == "11>0.legs", "GEARSET 27. a resting slot is left alone");
        var hand = Book(0, Set("평소용", true, Armor("A") + ",\"ring1\":\"RingA\"")); hand.Sets[0].Hand["head"] = "HelmC"; hand.Sets[0].Hand["ring1"] = "";
        Program.Check(Steps(State(hand, 0, "0.ring2=RingA", "10=HelmA 11=HelmC")) == "11>0.head 0.ring2>11", "GEARSET 28. the field's choice is what is wanted, an emptied part stays empty");
        var ready = State(two, 0, "1.head=HelmC 1.chest=ChestB 1.legs=LegsB:0", "");
        Program.Check(!GearSetFill.Ready(two.Named("전투용"), ready.Slots) && GearSetFill.NotReadyText(two.Named("전투용"), ready.Slots) == "하의 LegsB 부서짐", "GEARSET 29. a broken piece makes the set not ready, another item does not");
        Program.Check(GearSetFill.CanReady(State(two, 0, "1.head=HelmC 1.chest=ChestB", "10=LegsB"), two.Named("전투용")) && !GearSetFill.CanReady(State(two, 0, "1.head=HelmC 1.chest=ChestB", "10=!LegsB"), two.Named("전투용")),
            "GEARSET 30. a set the bag completes can be made ready");
        bool Keeps(params PlanStep[] left) => GearSetFill.StepKeeps(new GearPiece { Item = "HelmA", Amount = 50, Max = 100, At = GearAt.Bag, Slot = 12 }, left.ToList());
        Program.Check(Keeps(new PlanStep("store", null, -1, slot: 12)) && Keeps(new PlanStep("craft", "HelmA", 2)) && Keeps(new PlanStep("gather", "HelmA", 1)), "GEARSET 53. a bag piece stays for a step left that names its slot alone, or makes or gathers its item");
        Program.Check(!Keeps() && !Keeps(new PlanStep("store", null, -1, slot: 13), new PlanStep("craft", "HelmB", 2), new PlanStep("take", "HelmA", 1)), "GEARSET 54. another slot, another item and a take leave it to the fill");
        string Told(string set, string bag)
        {
            var f = State(both, 1, "0.chest=ChestA 0.legs=LegsA 1.chest=ChestA 1.legs=LegsA", bag); var (filled, kept, _) = GearSetFill.FromBag(f);
            return GearSetReport.Line(both.Named(set), true, "", f.Slots, filled, kept, true, null);
        }
        Program.Check(Told("전투용", "10=HelmA").Contains("가방에 있음: 머리 HelmA(다음 단계 전에 채움)") && Told("평소용", "10=HelmA").Contains(" · 없음: 머리 HelmA") && !Told("평소용", "10=HelmA").Contains("가방에 있음"),
            "GEARSET 55. one piece two sets want: the report gives it to the set the fill puts it in, to the other it is missing");
        Program.Check(Told("전투용", "10=!HelmA").EndsWith("가방에 있음: 머리 HelmA", StringComparison.Ordinal) && Told("평소용", "10=!HelmA").Contains(" · 없음: 머리 HelmA"), "GEARSET 56. a piece that stays in the bag is told once, not as one to be filled");
        string Missing(GearSetBook b, string slots, string bag) => string.Join(" ", GearSetFill.FromBag(State(b, 0, slots, bag)).missing);
        var pair = Book(0, Set("평소용", true, Armor("A") + ",\"ring1\":\"RingA\",\"ring2\":\"RingA\"")); var plain = Book(0, Set("평소용", true, Armor("A")), Set("전투용", false, Armor("B")));
        Program.Check(Missing(pair, "0.head=HelmA 0.chest=ChestA 0.legs=LegsA", "10=RingA") == "RingA", "GEARSET 59. of two rings of one kind with one in the bag, one is missing");
        Program.Check(Missing(plain, "0.head=HelmB 0.chest=ChestA 0.legs=LegsA 1.head=HelmA 1.chest=ChestB 1.legs=LegsB", "") == "", "GEARSET 60. a piece in another preset's slot that the fill puts right is not missing");
        var armed = Book(0, Set("평소용", true, Armor("A"), ",\"weapon\":\"Sword\""), Set("전투용", false, Armor("B"), ",\"weapon\":\"Sword\""));
        string Waits(string slots, bool sword) => string.Join(" ", GearSetFill.Missing(State(armed, 0, slots, ""), _ => sword));
        const string worn = "0.head=HelmA 0.chest=ChestA 0.legs=LegsA 1.head=HelmB 1.chest=ChestB";
        Program.Check(Waits(worn, false) == "LegsB Sword" && Waits(worn, true) == "LegsB" && Waits(worn + " 1.legs=LegsB", true) == "",
            "GEARSET 64. the sets wait for a weapon that is not here, once however many name it; a piece in its own slot is not waited for");
    }

    // from any state the fill ends, and what it left is where it would leave it again
    static void Stops()
    {
        var r = new Random(41); string[] names = { "HelmA", "HelmB", "HelmC", "ChestA", "ChestB", "LegsA", "LegsB", "RingA", "RingB", "RingC", "NeckA", "OffA" };
        string of(string type) { var l = names.Where(n => Types[n] == type).ToList(); return l[r.Next(l.Count)]; }
        int worst = 0; bool lost = false;
        for (int run = 0; run < 4000; run++)
        {
            int n = r.Next(0, 4), at = 0; var sets = new List<string>();
            for (int i = 0; i < n; i++)
            {
                var parts = new List<string>();
                foreach (var part in GearParts.All) if (GearParts.Armor(part) || r.Next(2) == 0) parts.Add($"\"{part}\":\"{of(GearParts.TypeOf(part))}\"");
                sets.Add(Set("s" + i, i == 0, string.Join(",", parts)));
            }
            var b = new GearSetBook(); b.Receive(List(sets.ToArray()), r.Next(3), Item, new List<string>());
            foreach (var s in b.Sets) if (r.Next(3) == 0) s.Hand[GearParts.All[r.Next(7)]] = "";
            var f = State(b, r.Next(3), "", "", r.Next(1, 16));
            foreach (var s in f.Slots) if (r.Next(3) > 0) s.Thing = Thing(of(GearParts.TypeOf(s.Part)) + ":" + r.Next(0, 4));
            foreach (var s in f.Bag) if (r.Next(2) == 0) s.Thing = Thing((r.Next(4) == 0 ? "!" : "") + names[r.Next(names.Length)] + ":" + r.Next(0, 4) + ":" + r.Next(2));
            string Things() => string.Join(" ", f.Slots.Concat(f.Bag).Where(s => s.Thing != null).Select(s => s.Thing.Item + s.Thing.Dur).OrderBy(x => x, StringComparer.Ordinal));
            bool Armored(int p) => f.Slots.Count(s => s.Preset == p && GearParts.Armor(s.Part) && s.Thing != null && !s.Thing.Broken) == 3;
            string had = Things(); var was = b.Sets.Where(s => Armored(s.Preset)).ToList();
            while (at < 100 && Step(f) != "-") { at++; if (was.Exists(s => !Armored(s.Preset))) lost = true; }
            worst = Math.Max(worst, at);
            if (Things() != had || GearSetFill.Next(f, out _)) lost = true;
        }
        Program.Check(worst <= 42 && !lost, $"GEARSET 31. from 4000 states the fill ends (at most {worst} swaps), loses nothing, never makes a ready set unready and then has nothing left to do");
    }

    static void Worn()
    {
        var b = Book(0, Set("전투용", false, Armor("B"), ",\"when\":[{\"fight\":{\"min\":3}},{\"fight\":{\"boss\":true}}]"), Set("평소용", true, Armor("A")), Set("사냥용", false, Armor("A"), ",\"when\":[{\"do\":[\"hunt\"]},{\"fight\":true}]"));
        int fight = b.Named("전투용").Preset, plain = b.Named("평소용").Preset, hunt = b.Named("사냥용").Preset;
        var j = new GearSetJudge(); int worn = plain; var unready = new HashSet<string>();
        string At(float now, bool on = false, int threats = 0, bool boss = false, string act = "", bool held = false)
        {
            var to = j.Next(b, new GearSetNow { Now = now, Fight = on, Threats = threats, Boss = boss, Do = act, Worn = worn, Held = held, Hp = 100, MaxHp = 100, Ready = s => !unready.Contains(s.Name) }, out _);
            if (to != null) worn = to.Preset;
            return b.On(worn).Name;
        }
        Program.Check(At(0f) == "평소용" && At(1f, on: true, threats: 1) == "사냥용" && At(2f, on: true, threats: 3) == "전투용", "GEARSET 32. a condition that holds is worn at once, in a fight one that comes before the worn one");
        Program.Check(At(3f, on: true, threats: 1) == "전투용", "GEARSET 33. in the fight a later set does not take over");
        Program.Check(At(4f) == "전투용" && At(7.9f) == "전투용" && At(8.1f) == "평소용", "GEARSET 34. five seconds after the last reason the default is worn again");
        unready.Add("전투용");
        Program.Check(At(10f, on: true, threats: 5) == "사냥용", "GEARSET 35. a set not ready is not chosen");
        unready.Add("평소용");
        Program.Check(At(30f) == "사냥용", "GEARSET 36. with the default not ready the worn one stays");
        unready.Clear();
        Program.Check(At(31f, on: true, threats: 5, held: true) == "사냥용" && At(33f) == "사냥용" && At(36.1f) == "평소용", "GEARSET 37. while the field's choice holds nothing changes; after it the default waits five seconds");
        At(40f, act: "hunt"); unready.Add("사냥용");
        Program.Check(At(60f, act: "hunt") == "사냥용" && At(66f) == "평소용", "GEARSET 38. the worn set's armor broken: it stays while its condition holds");
        Program.Check(At(70f, act: "hunt") == "평소용", "GEARSET 39. once left it is not worn again before it is ready");
        var none = Book(0, Set("평소용", true, Armor("A")), Set("전투용", false, Armor("B")));
        Program.Check(new GearSetJudge().Next(none, new GearSetNow { Now = 99f, Fight = true, Worn = 1, Ready = _ => true }, out _) == null, "GEARSET 40. with no condition written nothing changes by itself");
        Program.Check(new GearSetJudge().Next(none, new GearSetNow { Now = 99f, Worn = 2, Ready = _ => true }, out _)?.Name == "평소용" && new GearSetJudge().Next(none, new GearSetNow { Now = 99f, Worn = 2 }, out _) == null,
            "GEARSET 41. the worn set gone from the list: the default when it is ready");
        var own = Book(0, Set("평소용", true, Armor("A"), ",\"when\":[{\"do\":[\"craft\"]}]"), Set("전투용", false, Armor("B"), ",\"when\":[{\"fight\":true}]")); var o = new GearSetJudge();
        GearSet Own(float now, string act = "", bool on = false) => o.Next(own, new GearSetNow { Now = now, Do = act, Fight = on, Worn = 0, Ready = _ => true }, out _);
        bool kept = Own(0f, "craft") == null && Own(4f) == null && o.Rule == "평소용", over = Own(5.1f) == null && o.Rule == "" && o.Why == "";
        Program.Check(kept && over && Own(9f, on: true)?.Name == "전투용", "GEARSET 57. the default worn by its own condition: five seconds after it is over it holds nothing back");
        o = new GearSetJudge(); Own(20f, "craft");
        Program.Check(Own(21f, on: true) == null && Own(24.9f, on: true) == null && Own(25.1f, on: true)?.Name == "전투용", "GEARSET 58. a fight begun within those five seconds does not make the wait longer");
        var w = new GearSetWhen { HpBelow = 50 }; w.Area.Add("Mold");
        Program.Check(w.Holds(new GearSetNow { Hp = 49, MaxHp = 100, Area = "Desert", OnMold = true }) && !w.Holds(new GearSetNow { Hp = 50, MaxHp = 100, OnMold = true }) && !w.Holds(new GearSetNow { Hp = 1, MaxHp = 100, Area = "Desert" }),
            "GEARSET 42. every item of a condition must hold");
    }

    static void Pick()
    {
        var p = new GearSetPick { Set = "전투용", Source = "llm:a#1" };
        Program.Check(p.Holds("llm:a#1") && !p.Holds("llm:a#2") && !p.Holds(null), "GEARSET 43. the field's choice holds until its plan ends");
        var last = new GearSetPick { Set = "전투용", Source = "llm:a#1", UntilNext = true };
        Program.Check(last.Holds("llm:a#1") && last.Holds(null) && last.Holds("llm:a#2") && last.Holds("llm:a#2") && !last.Holds("llm:a#3") && !last.Holds(null), "GEARSET 44. chosen in the last step it holds until the next plan ends");
    }

    static void Hand()
    {
        var b = Book(0, Set("평소용", true, Armor("A") + ",\"ring1\":\"RingA\",\"ring2\":\"RingB\"")); var s = b.Sets[0];
        List<GearSlotNow> Now(string slots) => State(b, 0, slots, "").Slots;
        bool Note(bool off, string item, string where, string slots) => GearSetBook.NoteHand(s, off, item, x => where == null || x.Part == where, where == null, Now(slots));
        Program.Check(Note(false, "HelmC", null, "0.head=HelmC") && s.Want("head") == "HelmC" && !Note(false, "HelmC", null, "0.head=HelmC"), "GEARSET 45. another item put on is what the part wants; noted twice it is the same");
        Program.Check(Note(false, "HelmA", null, "0.head=HelmA") && s.Hand.Count == 0, "GEARSET 46. the set's own item back clears it");
        Program.Check(Note(true, "HelmA", null, "0.chest=ChestA") && s.Want("head") == "" && s.Want("legs") == "LegsA" && s.Hand.Count == 1, "GEARSET 47. taken off by its item: only that part is left empty");
        Program.Check(Note(true, "None", "legs", "0.chest=ChestA") && s.Want("legs") == "", "GEARSET 48. taken off by its place");
        Program.Check(Note(false, "RingC", null, "0.ring1=RingB 0.ring2=RingC") && s.Want("ring1") == "RingC" && s.Want("ring2") == "RingB", "GEARSET 49. rings standing crosswise: the ring in its place stays wanted");
    }

    static void Weapon()
    {
        CombatArm W(int slot, string id, int dmg, bool broken = false) => new CombatArm { Slot = slot, Id = id, Type = "MeleeWeapon", Base = dmg, Broken = broken, SwingSeconds = 0.4f };
        var P = new CombatScriptParams(); var arms = new List<CombatArm> { W(0, "Strong", 200), W(1, "Own", 60, broken: true), W(12, "Own", 60) };
        int Pick(List<CombatArm> a, CombatDealtIn red, string first) => AICombatDecide.PickWeapon(a, 500, new CombatMyEffects(), red, P, out _, first);
        Program.Check(Pick(arms, default, null) == 0 && Pick(arms, default, "Own") == 2 && Pick(arms, default, "Other") == 0, "GEARSET 50. the set's weapon is picked before a stronger one, a broken one not; without it the rule as ever");
        Program.Check(Pick(arms, new CombatDealtIn { HasReduction = true, Reduction = 150 }, "Own") == 0, "GEARSET 51. a set weapon that deals nothing here leaves the pick to the rest");
    }
}
