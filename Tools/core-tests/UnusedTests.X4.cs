// 안 쓰는 물건 정리 X4 (design.md 4-4 · 2-7 · 6장, 7-2 X4 1 ~ 4): the gear facts lines (Core/AIUnusedGear.cs) and the judged ledger
// (Core/AIGearJudged.cs) on made-up pieces — Grok's bag of the 7-3 scene 3 (CopperMiningPick 2 · WoodMiningPick · TinMiningPick at Gemini).
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class UnusedTests
{
    static GearPiece P(string item, string kind, int value, GearAt at, string owner, int slot, int amount = 100, int max = 100, string chest = "", int x = 0, int y = 0, int level = 0, params string[] eff)
        => new GearPiece { Item = item, Kind = kind, Value = value, ValueWord = value < 0 ? "" : kind == "MiningPick" ? "캐기" : kind == "MeleeWeapon" ? "피해" : "방어", At = at, Owner = owner, Slot = slot, Amount = amount, Max = max,
            Chest = chest, X = x, Y = y, Level = level, Effects = eff.ToList() };
    // the ledger numbers and what each record follows
    static void X4Ledger(long t0)
    {
        GearPiece Pick(int slot, int amount) => P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", slot, amount, 100);
        // a file with no numbers: given at the first look, the same after a write and a read; a number of a removed record is never given again
        var j = GearJudged.Parse("{\"v\":1,\"pieces\":{\"bag:Grok|3|CopperMiningPick|0\":{\"v\":\"씀\",\"dur\":80,\"kind\":\"MiningPick\",\"best\":40,\"asks\":0,\"asked\":0,\"unix\":5,\"seen\":5,\"by\":\"Grok\"},\"bag:Grok|4|CopperMiningPick|0\":{\"v\":\"안씀\",\"dur\":70,\"kind\":\"MiningPick\",\"best\":40,\"asks\":0,\"asked\":0,\"unix\":5,\"seen\":5,\"by\":\"Grok\"}}}");
        bool plain = j != null && j.Count == 2 && !j.TakeChanged();
        j.Look(new[] { Pick(3, 80), Pick(4, 70) }, "Grok", null, 10);
        int a = j.Get(Pick(3, 0).Key).N, b = j.Get(Pick(4, 0).Key).N; bool changed = j.TakeChanged() && !j.TakeChanged();
        var back = GearJudged.Parse(j.Write());
        bool same = back.Write() == j.Write() && back.Get(Pick(3, 0).Key).N == a && back.Get(Pick(4, 0).Key).N == b && back.Get(Pick(4, 0).Key).Value == Judge.Unused;
        back.Forget(Pick(4, 0).Key); back = GearJudged.Parse(back.Write()); back.Look(new[] { Pick(3, 80), Pick(4, 70) }, "Grok", null, 11);
        Check(plain && a > 0 && b > 0 && a != b && changed && same && back.Get(Pick(4, 0).Key).N > Math.Max(a, b),
            $"X4-6 a file with no n / next: numbers {a} · {b} given at the look, kept through the file; a removed record's number is not given again ({back.Get(Pick(4, 0).Key).N})");

        // a 씀 pick used to 60, then a new one of 100 picked up: the record stays on the 60, the 100 is new
        j = new GearJudged(); j.Answer(Pick(3, 100), Judge.Use, 40, "Grok", t0); int n = j.Get(Pick(3, 0).Key).N;
        j.Look(new[] { Pick(3, 60) }, "Grok", null, t0 + 1); j.TakeChanged();
        j.Look(new[] { Pick(3, 60) }, "Grok", null, t0 + 2); bool quiet = !j.TakeChanged();
        j.Look(new[] { Pick(3, 100), Pick(9, 60) }, "Grok", null, t0 + 3);
        Check(quiet && j.Get(Pick(9, 0).Key)?.N == n && j.Get(Pick(9, 0).Key).Value == Judge.Use && j.Get(Pick(3, 0).Key)?.Value == Judge.Asked && j.Get(Pick(3, 0).Key).N != n
            && j.Due(Pick(3, 100), 40, t0 + 3) && !j.Due(Pick(9, 60), 40, t0 + 3), "X4-7 a used pick keeps its record when a new one of the item comes into its slot; the new one is asked");

        // … the same with no look while it was used: the record stays on the piece in its slot (worn too), the new one is asked
        foreach (var at in new[] { GearAt.Bag, GearAt.Worn })
        {
            GearPiece Used(int amount) => P("CopperMiningPick", "MiningPick", 40, at, "Grok", 3, amount, 100);
            j = new GearJudged(); j.Answer(Pick(3, 100), Judge.Use, 40, "Grok", t0); n = j.Get(Pick(3, 0).Key).N;
            j.Look(new[] { Used(60), Pick(9, 100) }, "Grok", null, t0 + 1);
            Check(j.Get(Pick(3, 0).Key)?.N == n && j.Get(Pick(3, 0).Key).Dur == 60 && j.Get(Pick(3, 0).Key).Value == Judge.Use && j.Get(Pick(9, 0).Key)?.Value == Judge.Asked && j.Due(Pick(9, 100), 40, t0 + 1),
                $"X4-7 used 100 → 60 with no look, then a new 100 picked up: the record stays on the used one ({at}), the new one is asked");
        }

        // two of one item change places in a sort: each number goes with its own
        j = new GearJudged(); j.Answer(Pick(3, 80), Judge.Use, 40, "Grok", t0); j.Answer(Pick(4, 30), Judge.Unused, 40, "Grok", t0);
        int n80 = j.Get(Pick(3, 0).Key).N, n30 = j.Get(Pick(4, 0).Key).N;
        var ev = j.Look(new[] { Pick(3, 30), Pick(4, 80) }, "Grok", null, t0 + 1);
        Check(ev.Count == 0 && j.Count == 2 && j.Get(Pick(4, 0).Key).N == n80 && j.Get(Pick(4, 0).Key).Value == Judge.Use && j.Get(Pick(3, 0).Key).N == n30 && j.Get(Pick(3, 0).Key).Value == Judge.Unused,
            "X4-8 two of one item swapped by a sort: each record follows its durability");

        // a confirmed salvage / drop ends the record: the same item in that slot later is new, no event
        j = new GearJudged(); j.Answer(Pick(3, 80), Judge.Unused, 40, "Grok", t0); n = j.Get(Pick(3, 0).Key).N; j.TakeChanged();
        j.Forget(Pick(3, 0).Key); bool ended = j.TakeChanged();
        ev = j.Look(new[] { Pick(3, 80) }, "Grok", null, t0 + 1);
        Check(ended && ev.Count == 0 && j.Get(Pick(3, 0).Key).Value == Judge.Asked && j.Get(Pick(3, 0).Key).N > n && j.Due(Pick(3, 80), 40, t0 + 1), "X4-9 a salvaged piece's record ends without an event; the same item in its slot is a new piece");

        // a 안씀 piece put on is 씀, with a durability or with none; taken off it stays 씀
        foreach (int max in new[] { 100, 0 })
        {
            GearPiece Gear(GearAt at, int slot) => P("SpeedRing", "Ring", -1, at, "Grok", slot, max == 0 ? 1 : 90, max);
            j = new GearJudged(); j.Answer(Gear(GearAt.Bag, 12), Judge.Unused, -1, "Grok", t0); n = j.Get(Gear(GearAt.Bag, 12).Key).N;
            ev = j.Look(new[] { Gear(GearAt.Worn, 60) }, "Grok", null, t0 + 1);
            bool worn = ev.Count == 1 && ev[0].Contains("SpeedRing 가방 칸 12 표시 뒤 씀 — 옮기지 않음") && j.Get(Gear(GearAt.Worn, 60).Key)?.Value == Judge.Use;
            var off = Gear(GearAt.Bag, 13); ev = j.Look(new[] { off }, "Grok", null, t0 + 2);
            var moves = AIUnusedMove.BagMoves(j, new[] { off }, "Grok", () => C(5, 3), p => "chest:-5,-1", null, null, out _);
            Check(worn && ev.Count == 0 && j.Get(off.Key)?.N == n && j.Get(off.Key).Value == Judge.Use && moves.Count == 0, $"X4-10 a 안씀 piece worn (durability {max}) is 씀; taken off it is not moved");
        }

        // a chest not read (far away, not loaded): its record is left while another one is read; one read and empty: its record goes
        var box = P("CopperMiningPick", "MiningPick", 40, GearAt.Chest, "", 3, 100, 100, Box, -5, -1); var far = P("CopperMiningPick", "MiningPick", 40, GearAt.Chest, "", 3, 100, 100, K(9, 9), 9, 9);
        j = new GearJudged(); j.Answer(box, Judge.Unused, 40, "Grok", t0); j.Answer(far, Judge.Use, 40, "Grok", t0);
        ev = j.Look(new GearPiece[0], "Grok", null, t0 + 1); bool left = ev.Count == 0 && j.Count == 2;
        ev = j.Look(new GearPiece[0], "Grok", new[] { K(9, 9) }, t0 + 2); left &= ev.Count == 0 && j.Count == 1 && j.Get(box.Key)?.Value == Judge.Unused;
        ev = j.Look(new GearPiece[0], "Grok", new[] { Box }, t0 + 3);
        Check(left && ev.Count == 1 && j.Count == 0, "X4-11 a chest not read keeps its records; a chest read and empty loses them, a mark with its event");

        // a repair keeps the record
        j = new GearJudged(); j.Answer(Pick(3, 60), Judge.Use, 40, "Grok", t0); n = j.Get(Pick(3, 0).Key).N;
        j.TakeChanged(); j.RaiseDur(Pick(3, 0).Key, 100); bool saved = j.TakeChanged(); ev = j.Look(new[] { Pick(3, 100) }, "Grok", null, t0 + 1);
        Check(saved && ev.Count == 0 && j.Count == 1 && j.Get(Pick(3, 0).Key).N == n && j.Get(Pick(3, 0).Key).Value == Judge.Use && !j.Due(Pick(3, 100), 40, t0 + 1), "X4-12 a 씀 piece repaired (60 → 100) keeps its number and judgment, and is written");
    }

    static readonly string Box = "chest:InventoryChest@-5,-1";
    static GearFacts Scene3()
    {
        var f = new GearFacts { Me = "Grok", Members = { "Gemini", "Grok", "ChatGPT", "Claude" } };
        f.Pieces.Add(P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 7, 12, 100));
        f.Pieces.Add(P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 8, 100, 100));
        f.Pieces.Add(P("WoodMiningPick", "MiningPick", 20, GearAt.Bag, "Grok", 9, 80, 100));
        f.Pieces.Add(P("TinMiningPick", "MiningPick", 60, GearAt.Bag, "Gemini", 3, 90, 100));
        f.Pieces.Add(P("WoodMiningPick", "MiningPick", 20, GearAt.Bag, "ChatGPT", 2, 50, 100));
        f.Pieces.Add(P("CopperMiningPick", "MiningPick", 40, GearAt.Chest, "", 2, 70, 100, Box, -5, -1));
        return f;
    }
    static Func<GearPiece, bool> MineAsk(GearFacts f, GearJudged j, long unix) => p => p.At == GearAt.Bag && p.Owner == f.Me && !p.Guard && j.Due(p, AIUnusedGear.KindBest(f.Pieces, p.Kind), unix);

    internal static GearLines RenderUnusedLines(GearFacts f, Func<GearPiece, bool> ask, RepairStationSnapshot rs = null, Dictionary<string, int> brokenRepairCosts = null)
    {
        var draft = AIReportGear.SelectUnusedGear(f, ask);
        var snap = new UnusedGearSnapshot
        {
            Facts = draft.Facts,
            KindOrder = draft.KindOrder,
            KeptByKind = draft.KeptByKind,
            CutByKind = draft.CutByKind,
            AskedKeys = draft.AskedKeys,
            BrokenRepairCosts = brokenRepairCosts ?? new Dictionary<string, int>(StringComparer.Ordinal),
        };
        var lines = AIReportGear.UnusedGearLines(new ReportGearFacts { UnusedGear = snap, RepairStation = rs });
        return new GearLines { Lines = lines, Asked = draft.Asked, Sig = draft.Sig };
    }

    public static void RunX4()
    {
        // ---- 1 the facts line
        var f = Scene3(); var j = new GearJudged(); long t0 = 1_000_000;
        var gl = RenderUnusedLines(f, MineAsk(f, j, t0));
        string l = gl.Lines.Count == 1 ? gl.Lines[0] : "";
        Check(gl.Asked.Count == 3 && gl.Asked.All(p => p.Owner == "Grok") && l.StartsWith("MiningPick(캐기 값 큰 순): TinMiningPick 캐기 +60 내구 90% [Gemini 가방] (이 종류에서 값 가장 큼) > ")
            && l.Contains("> u1 CopperMiningPick 캐기 +40 내구 100% [내 가방 칸 8] · CopperMiningPick 캐기 +40 내구 70% [상자 -5,-1 칸 2] · u2 CopperMiningPick 캐기 +40 내구 12% [내 가방 칸 7]")
            && l.Contains("> u3 WoodMiningPick 캐기 +20 내구 80% [내 가방 칸 9]") && !l.Contains("u4"),
            $"X4-1 one kind line: by value, u on my own bag pieces only (the chest and another's bag pieces compared, no number), the best marked: {l}");
        Check(l.Contains(". 쓸 수 있는 MiningPick 6개 / AI 멤버 4명. 멤버별 가장 좋은 것: Gemini TinMiningPick +60 · Grok(나) CopperMiningPick +40 · ChatGPT WoodMiningPick +20 · Claude 없음. 효과 없음"),
            "X4-1 · X4-3 the tail: usable count / AI members, each member's best (me (나), none 없음), 효과 없음");
        // levels shown when one item comes at two levels; an effect piece with a low value; accessories by effects; worn pieces; the set
        var f2 = new GearFacts { Me = "Grok", Members = { "Grok", "Gemini" } };
        f2.Pieces.Add(P("CopperSword", "MeleeWeapon", 30, GearAt.Bag, "Grok", 4, level: 3));
        f2.Pieces.Add(P("CopperSword", "MeleeWeapon", 22, GearAt.Bag, "Grok", 5, level: 1));
        f2.Pieces.Add(P("SlimeSword", "MeleeWeapon", 12, GearAt.Worn, "Gemini", 0, eff: "Poison+4"));
        f2.Pieces.Add(P("LuckRing", "Ring", -1, GearAt.Bag, "Grok", 11, 0, 0, eff: new[] { "Luck+3" }));
        f2.Pieces.Add(P("SpeedRing", "Ring", -1, GearAt.Worn, "Gemini", 1, 0, 0, eff: new[] { "Speed+5", "Luck+1" }));
        var helm = P("CopperHelm", "HelmArmor", 4, GearAt.Bag, "Grok", 12); helm.Set = "[구리 세트]"; f2.Pieces.Add(helm);
        var g2 = RenderUnusedLines(f2, MineAsk(f2, new GearJudged(), t0));
        string melee = g2.Lines.Find(x => x.StartsWith("MeleeWeapon")) ?? "", ring = g2.Lines.Find(x => x.StartsWith("Ring")) ?? "", hl = g2.Lines.Find(x => x.StartsWith("HelmArmor")) ?? "";
        Check(melee.Contains("CopperSword Lv3 피해 +30") && melee.Contains("CopperSword Lv1 피해 +22") && melee.Contains("SlimeSword 피해 +12 내구 100% {Poison+4} [Gemini 착용]") && !melee.Contains("효과 없음"),
            $"X4-1 same item at two levels shows Lv, an effect piece of low value keeps its effect, a worn piece compared with no number: {melee}");
        Check(ring.StartsWith("Ring(효과 순): SpeedRing {Speed+5, Luck+1} [Gemini 착용] > u") && ring.Contains("LuckRing {Luck+3} [내 가방 칸 11]") && !ring.Contains("가장 큼") && ring.Contains("Gemini SpeedRing {Speed+5, Luck+1}"),
            $"X4-1 · X4-3 an accessory: effects only (no value, no best mark), the member's best by its effects: {ring}");
        Check(hl.Contains("CopperHelm 방어 +4 내구 100% [구리 세트] [내 가방 칸 12]") && g2.Lines.Count == 3 && string.Join("", g2.Lines.Select(x => x.Substring(0, 4))) == "Helm" + "Mele" + "Ring",
            "X4-1 the set said; one line per kind (ordinal kinds)");
        // guarded (the hand, the only pick) and a plan's piece
        var f3 = Scene3(); f3.Pieces[1].Guard = true; f3.Pieces[2].PlanUse = GearPlanUse.Step("give", "WoodMiningPick");
        var g3 = RenderUnusedLines(f3, MineAsk(f3, new GearJudged(), t0));
        Check(g3.Asked.Count == 2 && !g3.Lines[0].Contains("[내 가방 칸 8]") && g3.Lines[0].Contains("WoodMiningPick 캐기 +20 내구 80% [내 가방 칸 9] (남은 단계가 씀)"),
            "X4-1 (2-7) a guarded piece of mine is not in the line; a piece a plan uses is asked with (남은 단계가 씀)");
        // the cap: 6 lines (kinds); no character cap since unusedfix-8b (사용자 결정 2026-11-20) — every piece of a kind is in its line
        var big = new GearFacts { Me = "Grok", Members = { "Grok", "Gemini", "ChatGPT", "Claude" } };
        string[] kinds = { "MiningPick", "MeleeWeapon", "HelmArmor", "BreastArmor", "PantsArmor", "RangeWeapon", "Shovel" };
        foreach (var k in kinds) for (int i = 0; i < 9; i++) big.Pieces.Add(P(k + "Item" + i, k, 10 + i, i < 2 ? GearAt.Bag : GearAt.Chest, i < 2 ? "Grok" : "", i + (Array.IndexOf(kinds, k) * 10), 100, 100, Box, -5, -1));
        var gb = RenderUnusedLines(big, MineAsk(big, new GearJudged(), t0));
        Check(gb.Lines.Count == AIUnusedGear.LinesMax && gb.Lines.All(x => x.Contains("멤버별 가장 좋은 것: ")) && gb.Asked.Count == 12,
            $"X4-1 the cap: {gb.Lines.Count} = 6 lines (7 kinds), every line keeps the members' best; {gb.Asked.Count} pieces asked (2 per kind shown)");
        Check(gb.Lines.All(x => Enumerable.Range(0, 9).All(i => x.Contains(x.Substring(0, x.IndexOf('(')) + "Item" + i + " "))) && !gb.Lines.Any(x => x.Contains("비교 조각")), $"X4-1 no character cap (unusedfix-8b): all 9 pieces of each kind in its line, nothing cut ({gb.Chars} chars in all)");
        // the signature: durability words only
        var fa = Scene3(); var fb = Scene3(); fb.Pieces[2].Amount = 60; fb.Pieces[3].Amount = 85;
        var fc = Scene3(); fc.Pieces[0].Amount = 0;
        string sa = RenderUnusedLines(fa, MineAsk(fa, new GearJudged(), t0)).Sig, sb = RenderUnusedLines(fb, MineAsk(fb, new GearJudged(), t0)).Sig, sc = RenderUnusedLines(fc, MineAsk(fc, new GearJudged(), t0)).Sig;
        Check(sa != "" && sa == sb && sa != sc, "X4-1 · H4 the signature: a pick used (80 → 60 %, same words) keeps it; broken (부서짐) changes it");

        // ---- 2 the ledger: slot keys, no durability in the key (H4), Q2 (a)
        var c1 = P("CopperMiningPick", "MiningPick", 40, GearAt.Chest, "", 3, 100, 100, Box, -5, -1); var c2 = P("CopperMiningPick", "MiningPick", 40, GearAt.Chest, "", 4, 100, 100, Box, -5, -1);
        j = new GearJudged(); j.Answer(c1, Judge.Unused, 40, "Grok", t0);
        Check(c1.Key != c2.Key && j.Get(c1.Key).Value == Judge.Unused && j.Get(c2.Key) == null && j.Due(c2, 40, t0) && !j.Due(c1, 40, t0), "X4-2 the key is the slot: two same picks in one chest are two pieces");
        var mine = P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 8, 100, 100);
        j.Answer(mine, Judge.Use, 40, "Grok", t0); mine.Amount = 60;
        var fu = Scene3(); fu.Pieces[1].Amount = 60;
        Check(!j.Due(mine, 40, t0 + 10) && j.Look(new[] { mine }, "Grok", null, t0 + 10).Count == 0 && j.Get(mine.Key).Value == Judge.Use && j.Get(mine.Key).Dur == 60,
            "X4-2 H4: a 씀 pick used (100 → 60) is the same record, its durability the one last seen, not asked again");
        mine.Amount = 100; var m2 = P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 8, 100, 100); mine.Amount = 60;
        var up = P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 8, 100, 100); j.Answer(up, Judge.Use, 40, "Grok", t0); up.Amount = 50; j.Look(new[] { up }, "Grok", null, t0); int upN = j.Get(up.Key).N; up.Amount = 120;
        Check(j.Due(up, 40, t0) && j.Look(new[] { up }, "Grok", null, t0 + 1).Count == 0 && j.Get(up.Key)?.Value == Judge.Asked && j.Get(up.Key).N > upN && j.Due(up, 40, t0 + 1), "X4-2 the durability above the record: another piece — the old record goes, a new number, asked");
        // Q2 (a): no answer → 30 min → once → 씀(답 없음)
        j = new GearJudged(); var q = P("WoodMiningPick", "MiningPick", 20, GearAt.Bag, "Grok", 9, 80, 100);
        j.NoAnswer(q, 60, t0);
        bool d1 = j.Due(q, 60, t0 + 60), d2 = j.Due(q, 60, t0 + 1800);
        j.NoAnswer(q, 60, t0 + 1800);
        Check(!d1 && d2 && j.Get(q.Key).Value == Judge.UseNoAnswer && !j.Due(q, 60, t0 + 9999), "X4-2 Q2 (a): no answer → not before 30 min, once more at 30 min → 씀(답 없음), then not asked");
        // the best rises: 씀 · 씀(나눔) · 씀(답 없음) once each; 씀(꺼내 씀) never (L5)
        var a = P("A", "MiningPick", 20, GearAt.Bag, "Grok", 1); var b = P("B", "MiningPick", 20, GearAt.Chest, "", 1, chest: Box); var c = P("C", "MiningPick", 20, GearAt.Chest, "", 2, chest: Box);
        j.Answer(a, Judge.Use, 60, "Grok", t0); j.Answer(b, Judge.UseShared, 60, "나눔", t0); j.TakenOut(c, 60, t0);
        bool rose = j.Due(a, 70, t0) && j.Due(b, 70, t0) && j.Due(q, 70, t0) && !j.Due(c, 70, t0);
        j.NoAnswer(a, 70, t0 + 1); j.Answer(b, Judge.Use, 70, "Grok", t0 + 1);
        Check(rose && !j.Due(a, 70, t0 + 2) && j.Get(a.Key).Value == Judge.Use && !j.Due(b, 70, t0 + 2) && !j.Due(a, 60, t0 + 2) && !j.Due(c, 99, t0 + 2),
            "X4-2 Q2 (a) · L5: the kind's best rose (60 → 70): 씀 · 씀(나눔) · 씀(답 없음) asked once (no answer keeps 씀), 씀(꺼내 씀) never");
        // 30 days; another form of file
        var old = P("Old", "MiningPick", 5, GearAt.Bag, "Grok", 20); j.Answer(old, Judge.Use, 5, "Grok", t0);
        j.Look(new GearPiece[0], "Gemini", null, t0 + GearJudged.ForgetSeconds + 10);
        var back = GearJudged.Parse(j.Write());
        Check(j.Get(old.Key) == null && back != null && back.Write() == j.Write() && GearJudged.Parse("{\"v\":2}") == null && GearJudged.Parse("{\"v\":1,\"pieces\":{\"x\":{\"v\":\"모름\"}}}") == null && GearJudged.Parse("").Count == 0,
            "X4-2 a record unseen 30 days goes; the file reads back the same; another form → null (never saved over)");
        // 2b a 안씀 / 나눔 mark used since (durability down) is taken back as 씀
        j = new GearJudged(); var mk = P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 7, 12, 100); j.Answer(mk, Judge.Unused, 60, "Grok", t0);
        var sh = P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 8, 100, 100); j.Answer(sh, Judge.Share, 60, "Grok", t0);
        mk.Amount = 10; var ev = j.Look(new[] { mk, sh }, "Grok", null, t0 + 5);
        Check(j.Get(mk.Key).Value == Judge.Use && j.Get(sh.Key).Value == Judge.Share && ev.Count == 1 && ev[0].Contains("표시 뒤 씀 — 옮기지 않음"), $"X4-2b a marked piece used since: 씀, one event ({string.Join(" | ", ev)}); the other mark stays");
        // 2c a 씀 record follows its piece to another slot; two records never take one slot
        j = new GearJudged(); var s7 = P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 7, 80, 100); var s8 = P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 8, 30, 100);
        j.Answer(s7, Judge.Use, 40, "Grok", t0); j.Answer(s8, Judge.Use, 40, "Grok", t0);
        var n2 = P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 2, 75, 100); var n3 = P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 3, 30, 100);
        j.Look(new[] { n2, n3 }, "Grok", null, t0 + 5);
        Check(j.Get(n2.Key)?.Dur == 75 && j.Get(n3.Key)?.Dur == 30 && j.Get(s7.Key) == null && j.Get(s8.Key) == null && !j.Due(n2, 40, t0 + 6) && !j.Due(n3, 40, t0 + 6),
            "X4-2c L3-2: the 씀 records moved with their picks (slots 7 · 8 → 2 · 3: the same durability first, then the one used since), not asked again");
        // a piece in a [안 씀] chest keeps its record; one there with no record is 안씀 (it is there already): not asked
        j.Answer(c1, Judge.Unused, 40, "Grok", t0); int n1 = j.Get(c1.Key).N; c1.InUnused = true; c2.InUnused = true;
        var inBox = j.Look(new[] { c1, c2 }, null, new[] { Box }, t0 + 7);
        Check(inBox.Count == 0 && j.Get(c1.Key)?.Value == Judge.Unused && j.Get(c1.Key).N == n1 && j.Get(c2.Key)?.Value == Judge.Unused && j.Get(c2.Key).N != n1 && !j.Due(c2, 99, t0 + 8), "X4-2 a piece in a [안 씀] chest keeps its record while it is there; a piece there with no record is 안씀, not asked");
        inBox = j.Look(new GearPiece[0], null, new[] { Box }, t0 + 9, null, new[] { Box });
        Check(inBox.Count == 0 && j.Get(c1.Key) == null && j.Get(c2.Key) == null, "X4-2 a [안 씀] chest emptied: its records go with no event");

        X4Ledger(t0);

        // ---- 3 the members' best: an unread member 모름, the host not a member, kept under the cap (above)
        var f4 = Scene3(); f4.Unread.Add("Claude");
        string mb = AIUnusedGear.MembersBest(f4, "MiningPick");
        Check(mb == "멤버별 가장 좋은 것: Gemini TinMiningPick +60 · Grok(나) CopperMiningPick +40 · ChatGPT WoodMiningPick +20 · Claude 모름" && !mb.Contains("Host"),
            $"X4-3 the members' best: each AI member (the host is not one), an unread one 모름: {mb}");
        // ---- 4 a confirmed store moves the record into the chest as it is; the record left at that chest slot was another piece's
        j = new GearJudged(); j.Answer(sh, Judge.Share, 60, "Grok", t0);
        var into = P("CopperMiningPick", "MiningPick", 40, GearAt.Chest, "", 5, 100, 100, Box, -5, -1); j.Answer(into, Judge.Unused, 60, "Gemini", t0);
        int shN = j.Get(sh.Key).N; var went = j.Move(sh.Key, into.Key);
        Check(went != null && j.Get(sh.Key) == null && ReferenceEquals(j.Get(into.Key), went) && went.N == shN && went.Value == Judge.Share && went.By == "Grok" && j.Count == 1
            && j.Move(sh.Key, into.Key) == null && j.Count == 0, "X4-4 Move: the record goes along with its number, the one at the target goes; a piece with no record leaves none there");

        // ---- 5 comparison-only chest piece deduplication (asked, bag/worn, plan-used, broken/usable, variation, repair, and distinct stats stay separate)
        var fc5 = new GearFacts { Me = "Grok", Members = { "Grok", "Gemini" } };
        var myBag1 = P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 7, 90, 100);
        var myBag2 = P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Grok", 8, 50, 100);
        var mateBag1 = P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Gemini", 1, 80, 100);
        var mateBag2 = P("CopperMiningPick", "MiningPick", 40, GearAt.Bag, "Gemini", 2, 60, 100);
        var chAsked = P("WoodMiningPick", "MiningPick", 20, GearAt.Chest, "", 0, 75, 100, Box, -7, -4);
        var chPlan = P("WoodMiningPick", "MiningPick", 20, GearAt.Chest, "", 9, 45, 100, Box, -7, -4);
        chPlan.PlanUse = GearPlanUse.Step("take", "WoodMiningPick");
        var chComp1 = P("WoodMiningPick", "MiningPick", 20, GearAt.Chest, "", 1, 95, 100, Box, -7, -4);
        var chComp2 = P("WoodMiningPick", "MiningPick", 20, GearAt.Chest, "", 2, 40, 100, Box, -7, -4);
        var chCompBroken = P("WoodMiningPick", "MiningPick", 20, GearAt.Chest, "", 3, 0, 100, Box, -7, -4);
        chCompBroken.Repair = "수리: Wood 1";
        var chDiffVar = P("WoodMiningPick", "MiningPick", 20, GearAt.Chest, "", 10, 80, 100, Box, -7, -4);
        chDiffVar.Variation = 2;
        var chDiffLv = P("WoodMiningPick", "MiningPick", 20, GearAt.Chest, "", 4, 88, 100, Box, -7, -4, level: 2);
        var chBrokenA = P("TinMiningPick", "MiningPick", 60, GearAt.Chest, "", 5, 0, 100, Box, -7, -4);
        var chBrokenB = P("TinMiningPick", "MiningPick", 60, GearAt.Chest, "", 6, 0, 100, Box, -7, -4);
        var chBrokenDiffRep = P("TinMiningPick", "MiningPick", 60, GearAt.Chest, "", 11, 0, 100, Box, -7, -4);
        var brokenCosts = new Dictionary<string, int>(StringComparer.Ordinal) { [chBrokenDiffRep.Key] = 9 };
        fc5.Pieces.AddRange(new[] { myBag1, myBag2, mateBag1, mateBag2, chAsked, chPlan, chComp1, chComp2, chCompBroken, chDiffVar, chDiffLv, chBrokenA, chBrokenB, chBrokenDiffRep });
        var g5 = RenderUnusedLines(fc5, p => ReferenceEquals(p, myBag1) || ReferenceEquals(p, myBag2) || ReferenceEquals(p, chAsked), brokenRepairCosts: brokenCosts);
        string l5 = g5.Lines.Count == 1 ? g5.Lines[0] : "";
        int mateCount = l5.Split(new[] { "[Gemini 가방]" }, StringSplitOptions.None).Length - 1;
        // Changing a non-representative chest piece from usable to broken still changes Sig (all pieces counted in Sig)
        var fc5b = new GearFacts { Me = "Grok", Members = { "Grok", "Gemini" } };
        foreach (var p in fc5.Pieces)
        {
            var cp = P(p.Item, p.Kind, p.Value, p.At, p.Owner, p.Slot, ReferenceEquals(p, chComp2) ? 0 : p.Amount, p.Max, p.Chest, p.X, p.Y, p.Level, p.Effects.ToArray());
            cp.Variation = p.Variation;
            cp.Repair = p.Repair;
            fc5b.Pieces.Add(cp);
        }
        fc5b.Pieces[5].PlanUse = GearPlanUse.Step("take", "WoodMiningPick");
        var g5b = RenderUnusedLines(fc5b, p => p.Slot == 7 || p.Slot == 8 || (p.At == GearAt.Chest && p.Slot == 0), brokenRepairCosts: brokenCosts);
        // Usable 0%-rounded (1/200) and broken (0/200) stay separate (Usable differs)
        var fTiny = new GearFacts { Me = "Grok", Members = { "Grok" } };
        var tinyAsked = P("IronPick", "MiningPick", 50, GearAt.Bag, "Grok", 1, 100, 100);
        var tinyBroken = P("WoodMiningPick", "MiningPick", 20, GearAt.Chest, "", 0, 0, 200, Box, -7, -4);
        var tinyUsable = P("WoodMiningPick", "MiningPick", 20, GearAt.Chest, "", 1, 1, 200, Box, -7, -4);
        fTiny.Pieces.AddRange(new[] { tinyAsked, tinyBroken, tinyUsable });
        string lTiny = RenderUnusedLines(fTiny, p => ReferenceEquals(p, tinyAsked)).Lines.FirstOrDefault() ?? "";
        Check(g5.Asked.Count == 3
            && l5.Contains("[내 가방 칸 7]") && l5.Contains("[내 가방 칸 8]") && mateCount == 2
            && l5.Contains("u3 WoodMiningPick") && l5.Contains("[상자 -7,-4 칸 0]")
            && l5.Contains("[상자 -7,-4 칸 9] (남은 단계가 씀)")
            && l5.Contains("WoodMiningPick 캐기 +20 내구 95% [상자 -7,-4 칸 1 등 ×2]")
            && !l5.Contains("[상자 -7,-4 칸 2]")
            && l5.Contains("WoodMiningPick 캐기 +20 부서짐(") && l5.Contains("[상자 -7,-4 칸 3]")
            && l5.Contains("WoodMiningPick 캐기 +20 내구 80% [상자 -7,-4 칸 10]")
            && l5.Contains("WoodMiningPick Lv2 캐기 +20 내구 88% [상자 -7,-4 칸 4]")
            && l5.Contains("TinMiningPick 캐기 +60 부서짐(수리: 폐품 조각 2(가방 0·상자 몫 0)) [상자 -7,-4 칸 5 등 ×2]") && !l5.Contains("[상자 -7,-4 칸 6]")
            && l5.Contains("TinMiningPick 캐기 +60 부서짐(수리: 폐품 조각 9(가방 0·상자 몫 0)) [상자 -7,-4 칸 11]")
            && l5.Contains(". 쓸 수 있는 MiningPick 10개 / AI 멤버 2명.")
            && g5.Sig != g5b.Sig
            && lTiny.Contains("WoodMiningPick 캐기 +20 내구 0% [상자 -7,-4 칸 1]")
            && lTiny.Contains("WoodMiningPick 캐기 +20 부서짐(") && lTiny.Contains("[상자 -7,-4 칸 0]"),
            $"X4-5 comparison-only chest dedup groups identical stats to highest usable rep with ×N, keeps broken/usable, variation, repair, asked, bag/mate, plan, and distinct stats separate: {l5}");
    }
}
