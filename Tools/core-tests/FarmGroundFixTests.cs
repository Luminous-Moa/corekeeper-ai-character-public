// GROUNDFIX: the ground fix's rules (Core/AIFarmGroundFix.cs) — a new tile (the member's conditions, the blocks, the tile's read,
// bed order), the record (the pit row first, one open row a base), the dig (the press limit, 12 s, the stall), the fill (water,
// done, misfit, a wall, the put back), the pit fill (the owner, taking over, the filler, the first tick, the blocks) and the book.
using System;
using System.Collections.Generic;
using System.Linq;

public static class FarmGroundFixTests
{
    public static void Run()
    {
        NoBlockNoDig(); TakeOrder(); PitFirst(); OnePit(); PressLimit(); TwelveSeconds(); Stall(); CutTwice(); UnsafeTile(); NearWater();
        PressMine(); Cancel(); FillDone(); Misfit(); WallStood(); PutBack(); NextInOrder();
        PitFillAnyGoal(); LetGo(); Busy(); FillBlocks(); FirstTick(); WaterPit(); NoRecord(); WallPick(); Handover(); Touch(); StopRelease(); NoBlockSay();
        Report(); View(); Wired(); NeedSaved(); SeedGroundWords(); FillBan(); RunReads(); StartClosed(); StopRead(); NoTake();
        HostFarm(); TestPitCommand(); MapX(); PitBlocks(); LavaFiller(); HostStopHold(); DoneWords();
        WayInFarm(); PrevBedsShown(); GoalKeeps(); FilledUnderPit(); MemberFailBan(); DefenceEndKeeps();
        TakeKept(); FirstFailSeconds(); FilledPlotTills(); ShovelAutoSize();
    }

    const long U = 1800000000;
    static GroundFixTile Ground(string ts) => new GroundFixTile { Ground = ts, Walkable = true };
    static GroundFixTile PitTile() => new GroundFixTile { Ground = "", Pit = true };
    static GroundFixBlock B(string name, string ts, bool ground, bool chest, int n = 1) => new GroundFixBlock(name, ts, ground, chest, n);
    static GroundFixMember M(string name, float x = 0, float y = 0, bool bag = true, bool pick = false) => new GroundFixMember { Name = name, InBase = true, BagBlock = bag, Pick = pick, X = x, Y = y, OffFor = 0 };
    static List<BasePlanGround> Rows(params BasePlanGround[] g) => g.ToList();

    // no block of the target in the bag or the base chests: no new tile is dug (the host's bag is never in the list)
    static void NoBlockNoDig()
    {
        var c = new GroundFixCell(1, 2, "Stone");
        var dirt = new List<GroundFixBlock> { B("WallDirtBlock", "Dirt", false, false, 9) };
        var stone0 = new List<GroundFixBlock> { B("WallStoneBlock", "Stone", false, true, 0) };
        var stone = new List<GroundFixBlock> { B("WallStoneBlock", "Stone", false, true, 1) };
        Program.Check(!AIFarmGroundFix.Doable(c, "", dirt, null, U) && !AIFarmGroundFix.Doable(c, "", stone0, null, U) && !AIFarmGroundFix.Doable(c, "", null, null, U)
                      && AIFarmGroundFix.Doable(c, "", stone, null, U)
                      && AIFarmGroundFix.Next(new[] { c }, (x, y) => Ground("Dirt"), "", dirt, null, U) == null,
            "GF1 블록 없으면 안 팜: no block of the target (another ground's block, a count of 0, none) — not doable, Next gives none; one Stone block — doable");
        Program.Check(AIFarmGroundFix.MemberWhy(false, true, true, null) != "" && AIFarmGroundFix.MemberWhy(true, false, true, null) != "" && AIFarmGroundFix.MemberWhy(true, true, false, null) != ""
                      && AIFarmGroundFix.MemberWhy(true, true, true, null) == "" && !AIFarmGroundFix.Doable(c, "삽 없음", stone, null, U),
            "GF1b 새 칸 조건: ground.off, out of the main base, no shovel — no new tile; all met — none in the way");
    }

    // take order: the base chests first, then my bag; in each a Ground…Block before a Wall…Block; other grounds left out
    static void TakeOrder()
    {
        var blocks = new List<GroundFixBlock> { B("WallStoneBlock", "Stone", false, false), B("GroundStoneBlock", "Stone", true, false), B("WallStoneBlock", "Stone", false, true),
            B("GroundStoneBlock", "Stone", true, true), B("WallDirtBlock", "Dirt", false, true), B("GroundStoneBlock", "Stone", true, true, 0) };
        var o = AIFarmGroundFix.TakeOrder(blocks, "Stone");
        Program.Check(o.Count == 4 && o[0].InChest && o[0].Ground && o[1].InChest && !o[1].Ground && !o[2].InChest && o[2].Ground && !o[3].InChest && !o[3].Ground,
            "GF2 꺼내는 차례: chest Ground → chest Wall → bag Ground → bag Wall; a Dirt block and a count of 0 not taken — " + string.Join(", ", o.Select(b => (b.InChest ? "chest " : "bag ") + b.Name)));
    }

    // the pit row is written before the first press: state pit, by me, the unix now, was the ground before
    static void PitFirst()
    {
        var g = AIFarmGroundFix.NewPit(3, -4, "Dirt", "Claude", U);
        var dig = new GroundFixDig(AIFarmGroundFix.Expected("Dirt", 20));
        Program.Check(g.State == AIFarmGroundFix.Pit && g.By == "Claude" && g.Unix == U && g.Was == "Dirt" && g.X == 3 && g.Y == -4 && g.Now == ""
                      && AIFarmGroundFix.PressWhy(null, "Claude", Ground("Dirt"), "Stone", true) != "" && AIFarmGroundFix.PressWhy(g, "Claude", Ground("Dirt"), "Stone", true) == "" && dig.Presses == 0,
            "GF3 pit 먼저 적음: NewPit is the open row (pit, by, unix, was); no row — no shovel press; with it — the press");
    }

    // one open row a base: a pit or a wall row stops every new dig; done and water rows do not
    static void OnePit()
    {
        var pit = new BasePlanGround { X = 0, Y = 0, State = AIFarmGroundFix.Pit };
        var wall = new BasePlanGround { X = 0, Y = 0, State = AIFarmGroundFix.Wall };
        var done = new BasePlanGround { X = 0, Y = 0, State = AIFarmGroundFix.Done };
        var water = new BasePlanGround { X = 0, Y = 0, State = AIFarmGroundFix.Water };
        Program.Check(AIFarmGroundFix.MemberWhy(true, true, true, Rows(done, pit)) != "" && AIFarmGroundFix.MemberWhy(true, true, true, Rows(wall)) != ""
                      && AIFarmGroundFix.MemberWhy(true, true, true, Rows(done, water)) == "" && AIFarmGroundFix.OpenRow(Rows(done, water, wall)) == wall,
            "GF4 기지당 구덩이 하나: an open pit or wall row — no new dig for anyone; closed done · water rows — none in the way");
    }

    // the press limit: the expected count + 3 (Dirt wood 3, Stone wood 9, copper 2 / 6, not known 12; hp read: ceil(hp ÷ damage))
    static void PressLimit()
    {
        int dW = AIFarmGroundFix.Expected("Dirt", 20), dC = AIFarmGroundFix.Expected("Dirt", 30), sW = AIFarmGroundFix.Expected("Stone", 20), sC = AIFarmGroundFix.Expected("Stone", 30);
        int unk = AIFarmGroundFix.Expected("Sand", 20), unk2 = AIFarmGroundFix.Expected("Stone", 45), hp = AIFarmGroundFix.Expected("Sand", 30, 100);
        var d = new GroundFixDig(dW);
        float t = 0f; string cut = null; int n = 0;
        while (cut == null && n < 20) { d.Pressed(t); n++; cut = d.Cut(t); t += 0.55f; }
        Program.Check(dW == 3 && dC == 2 && sW == 9 && sC == 6 && unk == 12 && unk2 == 12 && hp == 4 && d.Limit == 6 && new GroundFixDig(sW).Limit == 12 && new GroundFixDig(unk).Limit == 15 && n == 6 && cut != null,
            $"GF5 누름 한도: Dirt wood 3+3, Stone wood 9+3, copper 2 / 6, not in the table 12 (+3), hp 100 ÷ 30 → 4; a Dirt tile not broken after 6 presses 0.55 s apart is cut ({n}: {cut})");
    }

    // 12 s from the first press (the walk and the aim before it not counted)
    static void TwelveSeconds()
    {
        var d = new GroundFixDig(AIFarmGroundFix.PressesUnknown);
        d.Tick(0f); d.Tick(30f);   // walking: no press yet
        bool before = d.Cut(30f) == null;
        float t = 30f; string cut = null;
        while (cut == null && t < 60f) { d.Pressed(t); cut = d.Cut(t); if (cut == null) t += 1.5f; }
        Program.Check(before && cut != null && cut.Contains("12초") && d.Presses < d.Limit && t > 42f && t < 45f,
            $"GF6 12초는 첫 누름부터: 30 s of walk is not counted; presses 1.5 s apart are cut past 12 s after the first one, under the press limit ({d.Presses}/{d.Limit}, {cut})");
    }

    // a stop over 2 s (a fight, down) starts the count again
    static void Stall()
    {
        var d = new GroundFixDig(3);
        d.Pressed(0f); d.Pressed(0.55f); d.Pressed(1.1f);
        int before = d.Presses;
        d.Tick(3.2f); int after = d.Presses;
        d.Pressed(3.4f); d.Pressed(3.95f);
        var e = new GroundFixDig(3);
        e.Pressed(0f); e.Pressed(1.9f);
        var f = new GroundFixDig(3);
        f.Pressed(0f); f.Pressed(2.5f);
        Program.Check(before == 3 && after == 0 && d.Presses == 2 && d.Cut(3.95f) == null && e.Presses == 2 && f.Presses == 1,
            "GF7 2초 멈추면 셈 0: three presses, no press for 2.1 s — the count 0; the next presses count from 1 (the clock too); a 1.9 s gap keeps the count, a 2.5 s one starts it again");
    }

    // a cut: 3 min out; the second cut — skip (the row of a tile not broken is removed)
    static void CutTwice()
    {
        var b = new GroundFixBook();
        bool s1 = b.Cut(1, 1, U);
        bool out1 = b.Out(1, 1, U + 179), back = !b.Out(1, 1, U + 181);
        bool s2 = b.Cut(1, 1, U + 200);
        var c = new GroundFixCell(1, 1, "Stone"); var blocks = new List<GroundFixBlock> { B("WallStoneBlock", "Stone", false, true) };
        Program.Check(!s1 && out1 && back && s2 && b.Skipped(1, 1) && b.Out(1, 1, U + 100000) && !AIFarmGroundFix.Doable(c, "", blocks, b, U + 100000)
                      && AIFarmGroundFix.OnCancel(true, false) == AIFarmGroundFix.Cancel.Remove,
            "GF8 두 번 → skip: the first cut 3 min out (back after), the second skipped for good; the pit row of a tile not broken is removed");
    }

    // nothing on the shovel's tile: a floor, a rail, an object, a crop, a player — no press; a player on it — 3 min out
    static void UnsafeTile()
    {
        GroundFixTile With(Func<GroundFixTile, GroundFixTile> f) => f(Ground("Dirt"));
        var g = AIFarmGroundFix.NewPit(0, 0, "Dirt", "A", U);
        var bad = new[] { With(t => { t.Floor = true; return t; }), With(t => { t.Rail = true; return t; }), With(t => { t.Thing = true; return t; }),
            With(t => { t.Crop = true; return t; }), With(t => { t.Player = true; return t; }), With(t => { t.NoDig = true; return t; }) };
        var b = new GroundFixBook(); b.Ban(0, 0, U);
        Program.Check(bad.All(t => AIFarmGroundFix.PressWhy(g, "A", t, "Stone", true) != "") && AIFarmGroundFix.PressWhy(g, "A", Ground("Dirt"), "Stone", false) != ""
                      && AIFarmGroundFix.PressWhy(g, "A", Ground("Dirt"), "Stone", true) == "" && b.Out(0, 0, U + 10) && !b.Out(0, 0, U + 181) && !b.Skipped(0, 0),
            "GF9 범위 안전: a floor · rail · object · crop · player · a ground the shovel cannot dig on the tile, or no target block in the bag — no press; a ban is 3 min, not a cut");
    }

    // a tile next to water or lava is never dug (not chosen, no press)
    static void NearWater()
    {
        var t = Ground("Dirt"); t.NearWater = true;
        var c = new GroundFixCell(0, 0, "Stone"); var blocks = new List<GroundFixBlock> { B("WallStoneBlock", "Stone", false, true) };
        Program.Check(AIFarmGroundFix.TileWhy(t, "Stone") != "" && AIFarmGroundFix.Next(new[] { c }, (x, y) => t, "", blocks, null, U) == null
                      && AIFarmGroundFix.PressWhy(AIFarmGroundFix.NewPit(0, 0, "Dirt", "A", U), "A", t, "Stone", true) != "",
            "GF10 물 옆 안 팜: a tile 4-next to water is not chosen and not pressed");
    }

    // right before every press the row must be mine (another member's row: the skill stops)
    static void PressMine()
    {
        var g = AIFarmGroundFix.NewPit(0, 0, "Dirt", "A", U);
        bool mine = AIFarmGroundFix.Mine(g, "A");
        AIFarmGroundFix.TakeOver(g, "B", U + 70);
        Program.Check(mine && !AIFarmGroundFix.Mine(g, "A") && AIFarmGroundFix.Mine(g, "B") && AIFarmGroundFix.PressWhy(g, "A", Ground("Dirt"), "Stone", true) != ""
                      && !AIFarmGroundFix.Mine(new BasePlanGround { By = "A", State = AIFarmGroundFix.Done }, "A") && !AIFarmGroundFix.Mine(new BasePlanGround { By = "", State = AIFarmGroundFix.Pit }, ""),
            "GF11 누르기 전에 by==Me: taken over by B — A's next press (shovel or fill) is not made; a closed row is nobody's");
    }

    // a cancel: before the row nothing; the row and the tile still ground — the row removed; the tile a pit — kept
    static void Cancel()
    {
        Program.Check(AIFarmGroundFix.OnCancel(false, false) == AIFarmGroundFix.Cancel.Nothing && AIFarmGroundFix.OnCancel(true, false) == AIFarmGroundFix.Cancel.Remove
                      && AIFarmGroundFix.OnCancel(true, true) == AIFarmGroundFix.Cancel.Keep,
            "GF12 취소·Cleanup 세 때: before the record nothing, the record with the tile not broken removed, a pit kept for the pit fill");
    }

    // the fill: walkable with no wall and the target ground — done with the ground read; not filled in 10 s — failed
    static void FillDone()
    {
        var g = AIFarmGroundFix.NewPit(0, 0, "Dirt", "A", U); var b = new GroundFixBook();
        var stone = Ground("Stone");
        bool mis = AIFarmGroundFix.Filled(g, "Stone", "Stone", b);
        Program.Check(AIFarmGroundFix.BeforeFill(PitTile()) == AIFarmGroundFix.Step.Fill && AIFarmGroundFix.AfterFill(stone, "Stone", 1f) == AIFarmGroundFix.After.Done
                      && AIFarmGroundFix.AfterFill(PitTile(), "Stone", 5f) == AIFarmGroundFix.After.Wait && AIFarmGroundFix.AfterFill(PitTile(), "Stone", 10.5f) == AIFarmGroundFix.After.Failed
                      && !mis && g.State == AIFarmGroundFix.Done && g.Now == "Stone" && !b.Out(0, 0, U) && AIFarmGroundFix.BeforeFill(stone) == AIFarmGroundFix.Step.Done,
            "GF13 메우기: a pit is pressed; filled and Stone — done (now Stone); a pit after 10 s — failed; already walkable before the press — done without one");
    }

    // a filled tile whose ground is not its target: done with the real ground, out until the next judgement; the second time skipped
    static void Misfit()
    {
        var b = new GroundFixBook(); var g = AIFarmGroundFix.NewPit(2, 2, "Dirt", "A", U);
        bool m1 = AIFarmGroundFix.AfterFill(Ground("Sand"), "Stone", 1f) == AIFarmGroundFix.After.Misfit && AIFarmGroundFix.Filled(g, "Sand", "Stone", b);
        bool out1 = b.Out(2, 2, U) && !b.Skipped(2, 2);
        b.Judged(); bool back = !b.Out(2, 2, U);
        var g2 = AIFarmGroundFix.NewPit(2, 2, "Sand", "A", U);
        AIFarmGroundFix.Filled(g2, "Sand", "Stone", b);
        Program.Check(m1 && g.State == AIFarmGroundFix.Done && g.Now == "Sand" && out1 && back && b.Skipped(2, 2) && b.Out(2, 2, U),
            "GF14 tileset 다르면 뺌·skip: a Sand fill for Stone — done, now Sand, out until the next judgement; after it the same misfit — skipped");
    }

    // a wall stood on the filled tile: mined at once with a pickaxe, the tile read again; without one the row is wall
    static void WallStood()
    {
        var w = new GroundFixTile { Ground = "Stone", Wall = true };
        var g = AIFarmGroundFix.NewPit(0, 0, "Dirt", "A", U); var h = AIFarmGroundFix.NewPit(0, 0, "Dirt", "A", U);
        bool mine = AIFarmGroundFix.WallStood(g, true), mark = AIFarmGroundFix.WallStood(h, false);
        Program.Check(AIFarmGroundFix.AfterFill(w, "Stone", 1f) == AIFarmGroundFix.After.WallStood && mine && g.State == AIFarmGroundFix.Pit && !mark && h.State == AIFarmGroundFix.Wall
                      && AIFarmGroundFix.Look(Ground("Stone")) == AIFarmGroundFix.Step.Done && AIFarmGroundFix.Look(PitTile()) == AIFarmGroundFix.Step.Fill
                      && AIFarmGroundFix.IsOpen(h) && AIFarmGroundFix.BeforeFill(w) == AIFarmGroundFix.Step.Wall,
            "GF15 메운 칸에 벽이 섬: a pickaxe — mine it (the row still open), then the tile read again: ground done, a pit filled again; no pickaxe — the row wall (still open)");
    }

    // the fill failed: the target block once more, then the dug block put back; a full bag (no dug block) — the target block; none — stop
    static void PutBack()
    {
        var both = AIFarmGroundFix.PutBack("Stone", "Dirt", true, true);
        var lost = AIFarmGroundFix.PutBack("Stone", "Dirt", false, true);
        var full = AIFarmGroundFix.PutBack("Stone", "Dirt", true, false);
        var none = AIFarmGroundFix.PutBack("Stone", "Dirt", false, false);
        Program.Check(both.SequenceEqual(new[] { "Stone", "Dirt" }) && lost.SequenceEqual(new[] { "Dirt" }) && full.SequenceEqual(new[] { "Stone" }) && none.Count == 0
                      && AIFarmGroundFix.StopText(1, 2).Contains("(1,2)"),
            "GF16 실패 때 되놓기: target then the dug block; the target taken — the dug block; a full bag — the target; neither — the fix stops with a chat line (the row stays)");
    }

    // the next tile in bed order: one already right, out of view, or left out is passed
    static void NextInOrder()
    {
        var fixes = new[] { new GroundFixCell(0, 0, "Stone"), new GroundFixCell(1, 0, "Stone"), new GroundFixCell(2, 0, "Stone"), new GroundFixCell(3, 0, "Stone") };
        var b = new GroundFixBook(); b.Ban(2, 0, U);
        var blocks = new List<GroundFixBlock> { B("WallStoneBlock", "Stone", false, true) };
        GroundFixTile? Read(int x, int y) => x == 0 ? Ground("Stone") : x == 1 ? (GroundFixTile?)null : Ground("Dirt");
        var n = AIFarmGroundFix.Next(fixes, Read, "", blocks, b, U);
        Program.Check(n != null && n.Value.X == 3 && AIFarmGroundFix.Next(fixes, Read, "기지에 메우지 않은 구덩이가 있음", blocks, b, U) == null,
            "GF17 다음 칸: bed order, past a tile already Stone, one out of view and one 3 min out; a member condition unmet — none");
    }

    // the pit fill takes an open row whatever the goal, the switch or a shovel: those are not its inputs (MemberWhy is not read)
    static void PitFillAnyGoal()
    {
        var g = AIFarmGroundFix.NewPit(0, 0, "Dirt", "", U);
        var a = M("A", 1, 0);
        var t = AIFarmGroundFix.Turn(Rows(g), "A", new[] { a }, 0, U + 10);
        Program.Check(t == g && g.By == "A" && g.Unix == U + 10 && AIFarmGroundFix.MemberWhy(false, true, false, Rows(g)) != "",
            "GF18 4A 맨 앞: a member with no shovel and ground.off (no new tile for it) still takes the open row; by and unix written together");
    }

    // down, a fight, danger, the host's work: let go (the row kept); a goal change is no reason
    static void LetGo()
    {
        var g = AIFarmGroundFix.NewPit(0, 0, "Dirt", "A", U);
        var free = M("A"); var down = M("A"); down.Down = true; var fight = M("A"); fight.Combat = true; var danger = M("A"); danger.Danger = true; var host = M("A"); host.Host = true;
        Program.Check(!AIFarmGroundFix.LetGo(free) && AIFarmGroundFix.LetGo(down) && AIFarmGroundFix.LetGo(fight) && AIFarmGroundFix.LetGo(danger) && AIFarmGroundFix.LetGo(host)
                      && AIFarmGroundFix.Turn(Rows(g), "A", new[] { down }, 5, U) == null && g.By == "A" && g.State == AIFarmGroundFix.Pit,
            "GF19 놓는 때: down · combat · danger · host work let go and take nothing, the row kept as it was; nothing else (a new goal) lets go");
    }

    // another skill running: not taken
    static void Busy()
    {
        var g = AIFarmGroundFix.NewPit(0, 0, "Dirt", "", U);
        var a = M("A"); a.Busy = true; var o = M("O"); o.InBase = false;
        Program.Check(AIFarmGroundFix.Turn(Rows(g), "A", new[] { a }, 5, U) == null && g.By == "" && AIFarmGroundFix.Turn(Rows(g), "O", new[] { o }, 5, U) == null,
            "GF20 다른 기술이 돌면 안 잡음: a member with another skill running or out of the base takes nothing");
    }

    // the pit fill's blocks: my bag first, then the chests; to → was → any other ground; Ground before Wall
    static void FillBlocks()
    {
        var blocks = new List<GroundFixBlock> { B("WallSandBlock", "Sand", false, false), B("WallDirtBlock", "Dirt", false, false), B("WallStoneBlock", "Stone", false, true),
            B("GroundStoneBlock", "Stone", true, false), B("WallStoneBlock", "Stone", false, false) };
        var o = AIFarmGroundFix.FillOrder(blocks, "Stone", "Dirt");
        var names = o.Select(b => (b.InChest ? "c:" : "b:") + b.Name).ToList();
        Program.Check(names.SequenceEqual(new[] { "b:GroundStoneBlock", "b:WallStoneBlock", "b:WallDirtBlock", "b:WallSandBlock", "c:WallStoneBlock" }),
            "GF21 4A 블록: bag Stone (Ground first) → bag Dirt (was) → bag Sand → chest — " + string.Join(", ", names));
        var near = M("N", 1, 0, bag: false); var far = M("F", 9, 0, bag: true); var g = AIFarmGroundFix.NewPit(0, 0, "Dirt", "", U);
        Program.Check(AIFarmGroundFix.PickFiller(g, new[] { near, far }, 3) == "F" && AIFarmGroundFix.PickFiller(g, new[] { near }, 3) == "N" && AIFarmGroundFix.PickFiller(g, new[] { near }, 0) == null,
            "GF21b 4A 누가: a member with a block in its bag before a nearer one with chest blocks only; no block anywhere — nobody");
    }

    // the first tick: walkable with no wall — done at once (no fill press); a wall — the wall row; a pit — filled
    static void FirstTick()
    {
        var filled = Ground("Dirt");
        Program.Check(AIFarmGroundFix.Look(filled) == AIFarmGroundFix.Step.Done && AIFarmGroundFix.Look(new GroundFixTile { Wall = true, Ground = "Dirt" }) == AIFarmGroundFix.Step.Wall
                      && AIFarmGroundFix.Look(PitTile()) == AIFarmGroundFix.Step.Fill && AIFarmGroundFix.Look(new GroundFixTile { Water = true, Lava = true }) == AIFarmGroundFix.Step.Fill,
            "GF22 첫 틱 다시 읽기: walkable with no wall — done at once; a wall — wall; a pit or lava — filled");
    }

    // a recorded pit that took water: not filled, closed water (first tick and right before the press), no block on the next fix, out
    // until the next judgement, the report line once; lava is filled
    static void WaterPit()
    {
        var water = new GroundFixTile { Water = true };
        var lava = new GroundFixTile { Water = true, Lava = true };
        var b = new GroundFixBook(); var g = AIFarmGroundFix.NewPit(4, 5, "Dirt", "A", U);
        string l1 = AIFarmGroundFix.Look(water) == AIFarmGroundFix.Step.Water ? AIFarmGroundFix.CloseWater(g, "water/0", b) : null;
        string l2 = AIFarmGroundFix.CloseWater(g, "water/0", b);
        var next = new GroundFixCell(9, 9, "Stone"); var blocks = new List<GroundFixBlock> { B("WallStoneBlock", "Stone", false, true) };
        Program.Check(l1 == "바닥 고르기 칸 (4,5)에 물이 차 메우지 않음" && l2 == null && g.State == AIFarmGroundFix.Water && g.Now == "water/0" && !AIFarmGroundFix.IsOpen(g)
                      && AIFarmGroundFix.MemberWhy(true, true, true, Rows(g)) == "" && AIFarmGroundFix.Doable(next, "", blocks, b, U) && b.Out(4, 5, U)
                      && AIFarmGroundFix.BeforeFill(water) == AIFarmGroundFix.Step.Water && AIFarmGroundFix.BeforeFill(lava) == AIFarmGroundFix.Step.Fill
                      && AIFarmGroundFix.Turn(Rows(g), "A", new[] { M("A") }, 5, U) == null,
            "GF23 물이 찬 기록 pit: closed water, not filled (the first tick and right before the press; lava not so), no block on the next fix, that tile out until the next judgement, the line once");
        b.Judged();
        Program.Check(!b.Out(4, 5, U), "GF23b the water tile back after the next judgement");
    }

    // a pit with no row (the host's, one there before) is never the pit fill's: only grounds rows are read
    static void NoRecord()
    {
        var done = new BasePlanGround { X = 0, Y = 0, State = AIFarmGroundFix.Done };
        Program.Check(AIFarmGroundFix.Turn(Rows(done), "A", new[] { M("A") }, 5, U) == null && AIFarmGroundFix.Turn(Rows(), "A", new[] { M("A") }, 5, U) == null
                      && AIFarmGroundFix.Turn(null, "A", new[] { M("A") }, 5, U) == null,
            "GF24 기록 없는 pit·물 칸은 안 고름: the pit fill reads only open grounds rows");
    }

    // a wall row: only a member with a pickaxe
    static void WallPick()
    {
        var g = new BasePlanGround { X = 0, Y = 0, State = AIFarmGroundFix.Wall, By = "", Unix = U };
        var noPick = M("A", 0, 0, bag: true); var pick = M("P", 9, 0, bag: false, pick: true);
        Program.Check(AIFarmGroundFix.Turn(Rows(g), "A", new[] { noPick, pick }, 5, U) == null && AIFarmGroundFix.PickFiller(g, new[] { noPick, pick }, 5) == "P"
                      && AIFarmGroundFix.Turn(Rows(g), "P", new[] { noPick, pick }, 5, U) == g && g.By == "P",
            "GF25 wall은 곡괭이 멤버만: the near member with blocks and no pickaxe does not take the wall row, the far one with a pickaxe does");
        var mine = new BasePlanGround { X = 0, Y = 0, State = AIFarmGroundFix.Wall, By = "A", Unix = U };
        Program.Check(AIFarmGroundFix.Turn(Rows(mine), "A", new[] { noPick }, 5, U) == null,
            "GF25b a wall row set by me without a pickaxe is not mine to go on with");
    }

    // taking over: the owner gone (at once), its skill off over 5 s, its unix not touched for 60 s; by and unix written together
    static void Handover()
    {
        BasePlanGround Row() => new BasePlanGround { X = 0, Y = 0, State = AIFarmGroundFix.Pit, By = "O", Unix = U };
        var me = M("A");
        var gone = new GroundFixMember { Name = "O", InWorld = false };
        var off4 = new GroundFixMember { Name = "O", InBase = true, Running = false, OffFor = 4f };
        var off6 = new GroundFixMember { Name = "O", InBase = true, Running = false, OffFor = 6f, Busy = true };
        var run = new GroundFixMember { Name = "O", InBase = true, Running = true, Busy = true };
        var g1 = Row(); var g2 = Row(); var g3 = Row(); var g4 = Row(); var g5 = Row();
        bool a = AIFarmGroundFix.Turn(Rows(g1), "A", new[] { me, gone }, 5, U + 1) == g1 && g1.By == "A" && g1.Unix == U + 1;
        bool bOff4 = AIFarmGroundFix.Turn(Rows(g2), "A", new[] { me, off4 }, 5, U + 1) == null && g2.By == "O";
        bool cOff6 = AIFarmGroundFix.Turn(Rows(g3), "A", new[] { me, off6 }, 5, U + 1) == g3 && g3.By == "A";
        bool dRun = AIFarmGroundFix.Turn(Rows(g4), "A", new[] { me, run }, 5, U + 60) == null && AIFarmGroundFix.Turn(Rows(g5), "A", new[] { me, run }, 5, U + 61) == g5 && g5.By == "A" && g5.Unix == U + 61;
        var w = new GroundFixWatch();
        float w0 = w.Seen("O", true, 0f), w1 = w.Seen("O", false, 10f), w2 = w.Seen("O", false, 15.5f), w3 = w.Seen("O", true, 16f), w4 = w.Seen("O", false, 20f);
        Program.Check(a && bOff4 && cOff6 && dRun && w0 == 0f && w1 == 0f && Math.Abs(w2 - 5.5f) < 0.01f && w3 == 0f && w4 == 0f,
            $"GF26 넘겨받기: the owner gone — at once; its skill off 4 s — not, 6 s — taken; running with the unix 60 s old — not, 61 s — taken; by and unix together; the watch counts from the first off look ({a} {bOff4} {cOff6} {dRun} {w2})");
    }

    // the owner touches its row's unix every second; another member's touch changes nothing
    static void Touch()
    {
        var g = AIFarmGroundFix.NewPit(0, 0, "Dirt", "A", U);
        bool t1 = AIFarmGroundFix.Touch(g, "A", U + 1), same = AIFarmGroundFix.Touch(g, "A", U + 1), other = AIFarmGroundFix.Touch(g, "B", U + 2);
        Program.Check(t1 && !same && !other && g.Unix == U + 1, "GF27 주인이 매초 unix 고침: the owner's touch moves the unix, another member's does not");
    }

    // '/ai stop': my hold let go, the row stays open for any member
    static void StopRelease()
    {
        var g = AIFarmGroundFix.NewPit(0, 0, "Dirt", "A", U);
        bool r = AIFarmGroundFix.Release(g, "A"), r2 = AIFarmGroundFix.Release(g, "A");
        var t = AIFarmGroundFix.Turn(Rows(g), "B", new[] { M("A", 9, 0, bag: false), M("B", 1, 0) }, 0, U + 1);
        Program.Check(r && !r2 && g.State == AIFarmGroundFix.Pit && t == g && g.By == "B", "GF28 /ai stop: the hold let go (the row kept, open), another member takes it at once");
    }

    // no block anywhere: the chat line once, looked for again after 2 min; a block found — said again the next time
    static void NoBlockSay()
    {
        var b = new GroundFixBook();
        bool s1 = b.NoBlock(U), wait = b.NoBlockWaits(U + 119), look = !b.NoBlockWaits(U + 120), s2 = b.NoBlock(U + 120);
        b.BlocksSeen(); bool s3 = b.NoBlock(U + 500);
        Program.Check(s1 && wait && look && !s2 && s3 && AIFarmGroundFix.NoBlockText() != "",
            "GF29 블록 없음 알림 한 번: said the first time, looked for again after 120 s and not said again; after a block was seen — said again");
    }

    // the farm report's ground fix part: the fix tiles left and their targets, the crops cut for blocks, the water lines
    static void Report()
    {
        string all = AIFarmGroundFix.ReportLine(4, new[] { "Stone" }, new[] { "WallStoneBlock 3개 더 있으면 CarrockSeed 3칸(호스트 가방에 5)" }, new[] { AIFarmGroundFix.WaterLine(1, 2) });
        Program.Check(all == "바닥 고르기 남은 4칸(Stone) · 블록 모자람: WallStoneBlock 3개 더 있으면 CarrockSeed 3칸(호스트 가방에 5) · 바닥 고르기 칸 (1,2)에 물이 차 메우지 않음"
                      && AIFarmGroundFix.ReportLine(0, new string[0], new string[0], new string[0]) == "",
            "GF30 보고 줄: the fix tiles left, the crops cut for blocks, a water line; none — \"\"");
        var peers = new[] { "모아", "하루" };
        var pick = new GroundFixChestShovel();
        pick.Consider("TinShovel", 41, true);
        pick.Consider("IronShovel", 66, true);
        string blocked = AIFarmGroundFix.ShovelFact(pick, null, "");
        Program.Check(blocked == "내 가방 삽 없음, 기지 상자에 IronShovel 있음(가는 길 없음)"
                      && AIFarmGroundFix.ShovelFact(pick, null, "WoodShovel") == blocked + ", 가방의 WoodShovel 망가짐"
                      && AIFarmGroundFix.ShovelFact(pick, peers, "") == "내 가방 삽 없음, 동료 모아·하루 보유(기지 상자에 IronShovel 있음·가는 길 없음)",
            "길이 막힌 상자의 삽과 동료가 가진 삽을 구별");
        pick.Consider("WoodShovel", 20, false);
        pick.Consider("CopperShovel", 30, false);
        pick.Consider("IronShovel", 66, true);
        string chest = AIFarmGroundFix.ShovelFact(pick, peers, "");
        string none = AIFarmGroundFix.ShovelFact(default, null, null);
        Program.Check(chest == "내 가방 삽 없음, 기지 상자에 CopperShovel 있음"
                      && AIFarmGroundFix.ShovelFact(default, peers, "") == "내 가방·기지 상자에 삽 없음, 동료 모아·하루 보유"
                      && none == "가방·기지 상자·동료 모두 삽 없음"
                      && AIFarmGroundFix.ShovelFact(pick, null, "WoodShovel") == chest + ", 가방의 WoodShovel 망가짐"
                      && AIFarmGroundFix.ShovelFact(default, peers, "TinShovel") == "내 가방·기지 상자에 삽 없음, 동료 모아·하루 보유, 가방의 TinShovel 망가짐"
                      && AIFarmGroundFix.ShovelFact(default, new string[0], "IronShovel") == none + ", 가방의 IronShovel 망가짐",
            "GF30a 갈 수 있는 상자의 가장 좋은 삽 우선, 동료·망가진 삽 구별");
        var targets = new[] { "Sea", "Stone" };
        Program.Check(AIFarmGroundFix.ReportLine(0, targets, null, null, none) == ""
                      && AIFarmGroundFix.ReportLine(0, targets, new[] { "흙" }, new[] { "물" }, none) == "블록 모자람: 흙 · 물"
                      && AIFarmGroundFix.ReportLine(11, targets, null, null, null) == "바닥 고르기 남은 11칸(Sea·Stone)"
                      && AIFarmGroundFix.ReportLine(11, targets, null, null, "") == AIFarmGroundFix.ReportLine(11, targets, null, null)
                      && AIFarmGroundFix.ReportLine(11, targets, null, new[] { "물" }, chest) == $"바닥 고르기 남은 11칸(Sea·Stone · {chest}) · 물",
            "GF30b 남은 칸이 있을 때만 삽 사실을 괄호 안에 넣고 다른 보고는 보존");
        var run = RoslynRules.Parse("AIFarmGroundFixRun.cs");
        var lookup = RoslynRules.FindMethod(run, "ShovelFact");
        var report = RoslynRules.FindMethod(run, "ReportPart");
        Program.Check(RoslynRules.HasMemberAccess(report, "AIBasePlan.GroundOn")
                      && RoslynRules.HasCallWithArg(report, "ShovelFact", 2, "false")
                      && RoslynRules.HasCall(lookup, "AIFarmSeedFetch.Counted")
                      && RoslynRules.HasCall(lookup, "AIFarmSeedFetch.CountedReachable")
                      && RoslynRules.HasCall(lookup, "AIPlayerSpikeMod.IsJoined")
                      && RoslynRules.HasCallWithArg(lookup, "AIToolFacts.Missing", 2, "ToolKind.Shovel"),
            "GF30c 매 턴 보고는 보유 사실만 조회하며 상자 보유와 접근 가능성을 구분");
    }

    // the plan view: a fix tile is not tilled, empty or room; the ones this member can do are GroundTodo (in view / out); the goal does
    // not end while there are some; a fix tile it cannot do (no shovel, no block, a pit open, left out, ground.off) ends it
    static void View()
    {
        var f = new BasePlanFarm { Total = 4 }; f.Crops.Add(new BasePlanCrop { Seed = "CarrockSeed", Tiles = 4 });
        FarmPlanViewInput In(bool doable)
        {
            var i = new FarmPlanViewInput { Farm = f };
            i.Tiles.Add(new FarmPlanTile { X = 0, Y = 0, Seed = "CarrockSeed", InView = true, Tilled = true, Mine = true, Fix = true, FixDo = doable });
            i.Tiles.Add(new FarmPlanTile { X = 1, Y = 0, Seed = "CarrockSeed", InView = false, Fix = true, FixDo = doable });
            i.Seeds["CarrockSeed"] = 4; i.Bag["CarrockSeed"] = 4;
            return i;
        }
        var v = FarmPlanView.Make(In(true)); var n = FarmPlanView.Make(In(false));
        Program.Check(v.Tilled == 0 && v.Empty.Count == 0 && v.Room == 0 && !v.PlantOn((0, 0), "CarrockSeed") && v.GroundTodo == 2 && v.GroundHere.Count == 1 && v.GroundOut.Count == 1
                      && !v.NothingLeft && n.GroundTodo == 0 && n.NothingLeft && n.Tilled == 0,
            $"GF31 밭 셈(FARMVIEW): a tilled fix tile of the wrong ground is not tilled / empty / plantable; GroundTodo {v.GroundTodo} (here 1, out 1) keeps the goal; none doable — the goal ends");
    }

    // the wiring: the pit fill right after the widen line; AIFarm calls the run in one line (the plan tile), the farm script offers the fix; the shovel's and the fill's own
    // skills unchanged; the pit fill reads the record whatever the switch (MoveRecordAny); the new dig asks GroundOn
    static void Wired()
    {
        string S(string n) => Repo.Read(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", n)).Replace("\r\n", "\n");
        string loop = S("AIBrain.Loop.cs"), farm = S("AIFarm.cs"), run = S("AIFarmGroundFixRun.cs"), mine = S("AIMineSkill.cs"), flow = S(System.IO.Path.Combine("Core", "AIFarmFlow.cs"));
        int widen = loop.IndexOf("if (AIBaseWidenRun.Owns(server, player, now)) return;", StringComparison.Ordinal), gf = loop.IndexOf("if (AIFarmGroundFixRun.Owns(server, player, now)) return;", StringComparison.Ordinal);
        int calls = System.Text.RegularExpressions.Regex.Matches(System.Text.RegularExpressions.Regex.Replace(farm, @"//[^\n]*", ""), @"AIFarmGroundFixRun\.").Count;
        Program.Check(widen > 0 && gf > widen && loop.IndexOf('\n', widen) + 1 == gf - 8 && calls == 1
                      && farm.Contains("AIFarmGroundFixRun.Mark(server, player, now.Farm, t, tr, ref ft);")
                      && !farm.Contains("AIFarmGroundFixRun.Offer(") && !run.Contains("internal static bool Offer(")
                      && S("AIBrain.FarmScript.cs").Contains("AIFarmGroundFixRun.OfferForScript(server, player, o, snap.plan, curKey, gfOffers, out bool gfRun, out bool gfBud);")
                      && run.Contains("var rec = AIBasePlan.MoveRecordAny();") && run.Contains("AIFarmGroundFix.MemberWhy(AIBasePlan.GroundOn,")
                      && run.Contains("rec.Grounds.Add(AIFarmGroundFix.NewPit(_t.x, _t.y, _was, Me, unix, _to));") && run.Contains("{ FillMode = true, GroundFix = true,")
                      && !mine.Contains("GroundFix") && !flow.Contains("GroundFix"),
            "GF32 배선: the pit fill right after the widen line; AIFarm calls the run in one place (the plan tile), the hoe step's option is the farm script's OfferForScript; the fill reads the record whatever the switch, a new dig asks GroundOn; the row written before the dig; MineSkill and AIFarmFlow unchanged");
    }

    // a crop cut for blocks: the judgement's words (the blocks short, what they would give, the host's bag apart) saved on the crop and
    // read back the same — the farm report carries them (an older record without them: the tiles short)
    static void NeedSaved()
    {
        var fit = new FarmFit { Known = true, DigOn = false };
        fit.SeedGrounds["CarrockSeed"] = new List<string> { "Stone" };
        for (int x = 0; x < 4; x++) fit.Zone.Add(new FarmZoneTile { X = x, Y = 0, Code = '.', Ground = "Dirt" });
        fit.BlockParts.Add(new FarmBlockPart { Tileset = "Stone", Item = "WallStoneBlock", Chest = 2, Host = 5 });
        AIFarmPlanFacts.SumBlocks(fit);
        var v = new FarmPlanVerdict { Result = FarmPlanVerdict.Kind.Accept }; v.Crops.Add(("CarrockSeed", 4, "w"));
        var b = new FarmBed { Seed = "CarrockSeed", Ground = "Stone" }; b.Rects.Add((0, 0, 3, 0)); v.Beds.Add(b);
        var rec = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0 };
        AIBasePlanFlow.ApplyFarm(rec, v, "h", 1, fit);
        var set = new AIBasePlanSet(); set.Put(rec); string t = set.Write();
        var back = AIBasePlanSet.TryRead(t, out var read) == AIBasePlanSet.ReadResult.Ok ? read.Find("base")?.Farm : null;
        const string need = "WallStoneBlock 2개 더 있으면 CarrockSeed 2칸(호스트 가방에 5)";
        var old = new BasePlanFarm(); old.Crops.Add(new BasePlanCrop { Seed = "CarrockSeed", Tiles = 2, Short = 2, Blocks = 0 });
        Program.Check(rec.Farm.Crops[0].Need == need && rec.Farm.Crops[0].Short == 2 && t.Contains("\"need\":\"" + need + "\"") && back != null && back.Crops[0].Need == need && read.Write() == t
                      && AIFarmGroundFix.ReportLine(2, new[] { "Stone" }, new[] { back.Crops[0].Need }, null).Contains("블록 모자람: " + need) && old.Crops[0].Need == "",
            $"GF33 블록 모자람 보고: the cut crop's words saved (\"need\") and read back, the report line carries them with the host's bag — {rec.Farm.Crops[0].Need}");
    }

    // the plant step's words of a seed's ground: the fix tiles left to that ground added (the seed count unchanged); none left — as before
    static void SeedGroundWords()
    {
        var cut = new Dictionary<string, int> { ["Dirt"] = 6 };
        string before = AIFarmGroundWords.Note(6, cut, "CarrockSeed", new[] { "Stone" }, 2, new[] { new Unity.Mathematics.int2(3, 4), new Unity.Mathematics.int2(5, 4) }, AIFarmGroundWords.PlanRoom);
        string with = AIFarmGroundWords.Note(6, cut, "CarrockSeed", new[] { "Stone" }, 2, new[] { new Unity.Mathematics.int2(3, 4), new Unity.Mathematics.int2(5, 4) }, AIFarmGroundWords.PlanRoom, 3);
        Program.Check(before == ", 빈 칸 6칸은 Dirt — CarrockSeed는 Stone에서만 자람 — 화면 안 밭 계획 칸 중 일굴 수 있는 Stone 땅 2칸(3,4 5,4)"
                      && with == before + " — 바닥 고르기 남은 3칸(Stone으로 바꿀 칸)",
            $"GF34 씨앗 땅 줄: the fix tiles left to the seed's ground added ('{with}'); 0 — the words as before");
    }

    // a recorded pit the fill could not fill is left FillBanSeconds (the pit fill does not try it again at once), a person's ban 3 min
    static void FillBan()
    {
        var b = new GroundFixBook();
        b.Ban(1, 1, U, AIFarmGroundFix.FillBanSeconds); b.Ban(2, 2, U);
        Program.Check(AIFarmGroundFix.FillBanSeconds == 120 && b.Out(1, 1, U + 119) && !b.Out(1, 1, U + 121) && b.Out(2, 2, U + 179) && !b.Skipped(1, 1)
                      && AIFarmGroundFix.OnCancel(true, true) == AIFarmGroundFix.Cancel.Keep && AIFarmGroundFix.OnCancel(true, false) == AIFarmGroundFix.Cancel.Remove,
            "GF35 메우기 실패 뒤 빼기: a pit not filled left 120 s (not a cut), a person's ban 180 s; a stop keeps the row on a pit / water, removes it on ground");
    }

    // the game side: the crop read from the crop entities (the farm zone read's source); 'can I do it now' decided in Mark (the tile in view
    // too), OfferForScript reading it — a block in my bag first, the fetch only without one, a full bag leaves the tile out; the stop by the tile read
    // whoever holds the row; a failed fill left 120 s and said once; a refused fill stops at once; a lava pit only with a block that takes lava
    static void RunReads()
    {
        string S(string n) => Repo.Read(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", n)).Replace("\r\n", "\n");
        string run = S("AIFarmGroundFixRun.cs"), farm = S("AIBasePlan.Farm.cs");
        int mark = run.IndexOf("internal static void Mark(", StringComparison.Ordinal), offer = run.IndexOf("internal static void OfferForScript(", StringComparison.Ordinal);
        string offerBody = offer > 0 ? run.Substring(offer, run.IndexOf("internal static AISkill Make(", offer, StringComparison.Ordinal) - offer) : "";
        int clean = run.IndexOf("public override void Cleanup(World server)", StringComparison.Ordinal);
        string cleanBody = clean > 0 ? run.Substring(clean, run.IndexOf("public override string Progress(", clean, StringComparison.Ordinal) - clean) : "";
        Program.Check(run.Contains("var crops = CropsNow(server); r.Crop = crops == null || crops.ContainsKey((t.x, t.y));") && run.Contains("_crops = AIBasePlan.AllCrops(server);")
                      && farm.Contains("internal static Dictionary<(int x, int y), (ObjectID id, ObjectID harvest)> AllCrops(World server)")
                      && mark > 0 && run.IndexOf("tileWhy = AIFarmGroundFix.TileWhy(Read(server, player, tr, t), farm.Fixes[i].To);", mark, StringComparison.Ordinal) > mark && run.IndexOf("if (tileWhy != \"\") ft.FixDo = false;", mark, StringComparison.Ordinal) > mark
                      && !offerBody.Contains("TileWhy") && offerBody.Contains("if (bagByTileset.TryGetValue(ts, out int bagCount) && bagCount > 0)")
                      && offerBody.IndexOf("if (bagByTileset.TryGetValue(ts, out int bagCount) && bagCount > 0)", StringComparison.Ordinal) < offerBody.IndexOf("AIFarmFetch.GroundFixBlockCandidate(", StringComparison.Ordinal)
                      && offerBody.Contains("if (bagFull)\n            {\n                book.Ban(f.X, f.Y, unix);")
                      && cleanBody.Contains("bool open = !ground;") && !cleanBody.Contains("row.By == Me")
                      && run.Contains("var rows = rec == null ? new List<BasePlanGround>() : rec.Grounds.FindAll(g => !book.Out(g.X, g.Y, unix));") && run.Contains("var row = AIFarmGroundFix.Turn(rows, Me, members, 0, unix);") && run.Contains("else if (Status == SkillStatus.Failed && End != SkillEnd.TargetGone) Book.MemberFailed(Me, _t.x, _t.y, AIBasePlan.Unix, Reason);")
                      && run.Contains("if (book.SayOnce($\"stop|{_t.x}|{_t.y}\"))") && run.Contains("if (look == AIFarmGroundFix.Step.Refuse || _fillTry >= _fills.Count) return Stopped();")
                      && run.Contains("if (LavaNow(server)) _fills.RemoveAll(id => !AIFillCrossGame.CanGoOnLava(id));") && run.Contains("&& AIFillCrossGame.CanGoOnPit(kv.Key)")
                      && farm.Contains("(g.To == \"\" || g.To == x.To) && (g.State == BasePlanGround.Done || g.State == BasePlanGround.Water)"),
            "GF36 게임 쪽 읽기: crops from the crop entities; FixDo in Mark with the tile read in view, OfferForScript uses it (bag block first, the fetch without one, a full bag left out); the stop by the tile; a failed fill left 120 s and said once; Refuse stops; lava only with a lava block; pit blocks only; a closed row of the fix's target");
    }

    static string RunSrc() => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarmGroundFixRun.cs")).Replace("\r\n", "\n");
    static string Between(string s, string from, string to) { int a = s.IndexOf(from, StringComparison.Ordinal); int b = a < 0 ? -1 : s.IndexOf(to, a, StringComparison.Ordinal); return a < 0 || b < 0 ? "" : s.Substring(a, b - a); }

    // the pit fill's first look closed the row (done, water): Start gives false with Done — no ban, no note, no failure line; only a failed
    // start is left FillBanSeconds and said
    static void StartClosed()
    {
        string owns = Between(RunSrc(), "public static bool Owns(", "static List<GroundFixMember> Members(");
        int closed = owns.IndexOf("if (s.Status != SkillStatus.Failed || s.End == SkillEnd.TargetGone) {", StringComparison.Ordinal), ban = owns.IndexOf("book.MemberFailed(Me, row.X, row.Y, unix, s.Reason);", StringComparison.Ordinal);
        int note = owns.IndexOf("Note($\"바닥 고르기 구덩이", StringComparison.Ordinal);
        Program.Check(closed > 0 && ban > closed && note > closed && owns.Contains("— closed at the first look\"); return false; }"),
            "GF37 첫 틱에 닫힘: a fill whose first look closed the row (done / water) is no failure — the ban and the note only after a failed start");
    }

    // the stop: the row removed only on a tile read as ground (ground, tilled, watered; loaded, no wall); not read (the default tile) — kept
    static void StopRead()
    {
        string clean = Between(RunSrc(), "public override void Cleanup(World server)", "public override string Progress(");
        Program.Check(clean.Contains("bool loaded = tr.Loaded(_t, out bool bare) && !bare;")
                      && clean.Contains("bool ground = loaded && (top.tileType == TileType.ground || top.tileType == TileType.dugUpGround || top.tileType == TileType.wateredGround) && !tr.HasWall(_t, out _, out _, out _);")
                      && clean.Contains("if (AIFarmGroundFix.OnCancel(true, open) == AIFarmGroundFix.Cancel.Remove)") && AIFarmGroundFix.OnCancel(true, true) == AIFarmGroundFix.Cancel.Keep,
            "GF38 정리 때 칸 읽기: the row removed only when the tile reads as ground (loaded, ground / tilled / watered, no wall); a tile not read is kept like a pit");
    }

    // the take of a chest block: no take option now — the tile left 3 min (out of GroundTodo, the goal can end); a full bag said once a block kind
    static void NoTake()
    {
        string offer = Between(RunSrc(), "internal static void OfferForScript(", "internal static AISkill Make(");
        var b = new GroundFixBook(); b.Ban(3, 3, U);
        Program.Check(offer.Contains("if (ok) continue;\n            if (run || bud) continue;") && offer.Contains("else\n            {\n                book.Ban(f.X, f.Y, unix);\n            }")
                      && offer.Contains("if (book.SayOnce($\"bagfull|{ts}\"))")
                      && b.Out(3, 3, U + 100) && !AIFarmGroundFix.Doable(new GroundFixCell(3, 3, "Stone"), "", new List<GroundFixBlock> { B("WallStoneBlock", "Stone", false, true) }, b, U + 100),
            "GF39 꺼내기 후보 없음: no take option — the tile left 3 min, so it is not doable (out of GroundTodo); the full bag line once a block kind");
    }

    // the host's work: a farm goal is the ground fix's own work — not let go, the pit fill taken; other host work lets go as before
    static void HostFarm()
    {
        var farm = M("A"); farm.Host = true; farm.HostFarm = true;
        var other = M("A"); other.Host = true;
        var g = AIFarmGroundFix.NewPit(0, 0, "Dirt", "", U);
        string run = RunSrc(), widen = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBaseWidenRun.cs"));
        Program.Check(!AIFarmGroundFix.LetGo(farm) && AIFarmGroundFix.LetGo(other) && AIFarmGroundFix.CanFill(farm, g, 0) && !AIFarmGroundFix.CanFill(other, g, 0)
                      && run.Contains("Host = AIBaseWidenRun.HostWork(), HostFarm = AIBrain.Goal != null && AIBrain.Goal.kind == GoalKind.Farm,") && !widen.Contains("HostFarm"),
            "GF40 호스트 농사 목표: the host's farm goal does not let go of the ground fix nor keep it from the pit fill; other host work lets go; the widening unchanged");
    }

    // '/ai baseplan groundpit x y tileset' (testcmds): a pit row on a pit tile, refused on a tile not a pit, with an open row or an unknown tileset
    static void TestPitCommand()
    {
        string run = RunSrc(), cmd = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBasePlan.Commands.cs"));
        string pit = Between(run, "internal static string TestPit(", "public static void HostStop()");
        Program.Check(cmd.Contains("\"widen\", \"groundpit\" }, sub) < 0)") && cmd.Contains("case \"groundpit\":") && cmd.Contains("| groundpit <x> <y> <바닥>\";")
                      && cmd.Contains("string no = AIFarmGroundFixRun.TestPit(server, rec, gx, gy, parts[5], UnixSec);")
                      && pit.Contains("if (open != null) return") && pit.Contains("if (top.tileType != TileType.pit) return") && pit.Contains("rec.Grounds.Add(AIFarmGroundFix.NewPit(x, y, string.IsNullOrEmpty(was) ? \"Dirt\" : was, \"\", unix, to));"),
            "GF41 시험 명령 groundpit: a pit row with no owner on a pit tile; refused on a tile not a pit, with an open row in the base or an unknown tileset; in the usage line");
    }

    // the farm zone's map names its x range (two-digit x too) and the rules ask for world coordinates: a bed in the map's x is kept, one
    // in the digits of the head line (4..7 for 14..17) is outside the zone
    static void MapX()
    {
        var fit = new FarmFit { Known = true, DigOn = false };
        fit.SeedGrounds["CarrockSeed"] = new List<string> { "Stone" };
        for (int y = -7; y <= -5; y++) for (int x = 14; x <= 17; x++) fit.Zone.Add(new FarmZoneTile { X = x, Y = y, Code = '.', Ground = "Dirt" });
        fit.Zone.Sort((a, b) => a.Y != b.Y ? b.Y.CompareTo(a.Y) : a.X.CompareTo(b.X));
        fit.BlockParts.Add(new FarmBlockPart { Tileset = "Stone", Item = "WallStoneBlock", Chest = 9 }); AIFarmPlanFacts.SumBlocks(fit);
        string map = AIFarmBeds.MapText(fit, null);
        var input = new FarmPlanInput { Members = 1, FarmRoom = 12 }; input.Seeds.Add(new FarmSeedFact { Seed = "CarrockSeed", Bag = 4 });
        string p = AIFarmPlanRules.Prompt(input, fit);
        var v = new FarmPlanVerdict { Result = FarmPlanVerdict.Kind.Accept }; v.Crops.Add(("CarrockSeed", 4, "w"));
        var right = new FarmBed { Seed = "CarrockSeed", Ground = "Stone" }; right.Rects.Add((14, -7, 17, -7));
        var digits = new FarmBed { Seed = "CarrockSeed", Ground = "Stone" }; digits.Rects.Add((4, -7, 7, -7));
        var r1 = AIFarmBeds.Check(v, new[] { right }, fit, AIFarmBeds.StockOf(fit));
        var r2 = AIFarmBeds.Check(v, new[] { digits }, fit, AIFarmBeds.StockOf(fit));
        Program.Check(map.StartsWith("[밭 구역] x=14..17, y=-7..-5 (") && map.Contains("x는 x=14부터 한 칸에 1씩 센다") && map.Contains("\n       4567\n") && map.Contains("\n    -5 dddd\n")
                      && p.Contains("[밭 구역] 지도의 월드 칸 좌표로 준다") && p.Contains("맨 윗줄의 끝자리 숫자를 그대로 좌표로 쓰지 않는다") && AIFarmPlanRules.PromptRev == 5
                      && r1.Fixes.Count == 4 && r2.Fixes.Count == 0 && r2.Warnings.Exists(w => w.Contains("밭 구역 안에 쓸 칸이 없음")),
            $"GF42 밭 지도 x: the head names x=14..17 and counts from 14, the digits stand over their columns; the rules ask for world coordinates; a bed at 14..17 takes 4 fixes, one at the digits 4..7 is outside — {map.Split('\n')[0]}");
    }

    // the judgement's blocks are the ones the fill takes: the game lets them on a pit and they make ground (Ground…Block: no)
    static void PitBlocks()
    {
        string farm = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBasePlan.Farm.cs")).Replace("\r\n", "\n");
        Program.Check(farm.Contains("static bool PitBlock(string item) => Enum.TryParse(item ?? \"\", out ObjectID id) && id != ObjectID.None && AIFillCrossGame.GroundFillOf(id, out _) && AIFillCrossGame.CanGoOnPit(id);")
                      && farm.Contains("|| string.IsNullOrEmpty(item) || !PitBlock(item)) continue;") && farm.Contains("if (map.TryGetValue(ts, out var item) && PitBlock(item) && blocks.TryGetValue(item, out var n))"),
            "GF43 판단 블록 = 메우기 블록: the fit's block parts and F6's blocks to spare count only blocks the game lets on a pit and that make ground, as the fill's BlocksOf");
    }

    // a lava pit: only a member with a block that takes lava in its bag fills it (its BagBlock counts those); the lava read from any layer
    // (a pit with lava reads pit on top); the walk to a pit stays in the main base
    static void LavaFiller()
    {
        var g = AIFarmGroundFix.NewPit(0, 0, "Dirt", "", U);
        var noLava = M("A", 1, 0, bag: false); var lava = M("B", 9, 0, bag: true);
        string run = RunSrc(), owns = Between(run, "public static bool Owns(", "static List<GroundFixMember> Members(");
        Program.Check(AIFarmGroundFix.PickFiller(g, new[] { noLava, lava }, 0) == "B" && AIFarmGroundFix.PickFiller(g, new[] { noLava }, 0) == null
                      && owns.Contains("lava = open != null && LavaAt(new AITileReader(server), new int2(open.X, open.Y));")
                      && owns.Contains("m.BagBlock = BlocksOf(server, player, false).Exists(b => !lava || Enum.TryParse(b.Name, out ObjectID bid) && AIFillCrossGame.CanGoOnLava(bid));")
                      && run.Contains("static bool LavaIn(List<TileCD> layers) { foreach (var l in layers) if (l.tileType == TileType.water && l.tileset == AIFillCross.LavaTileset) return true; return false; }")
                      && run.Contains("Water = top.tileType == TileType.water || c.HasWater, Lava = lava,") && run.Contains("bool LavaNow(World server) => AIFarmGroundFixRun.LavaAt(new AITileReader(server), _t);")
                      && run.Contains("if (AIBasePlan.InBaseOrFarm(rec, p)) continue;") && run.Contains("var way = _walk.Active ? _walk.PathTiles : null;"),
            "GF44 용암 구덩이: a member whose bag has no block that takes lava is not the filler (BagBlock by the pit's kind, lava in any layer); the walk's planned way through a tile out of the main base is not walked");
    }

    // '/ai stop': that member does not take that pit again for HostStopSeconds; another member does; after it, it may again
    static void HostStopHold()
    {
        var b = new GroundFixBook();
        b.HostStopped("A", 1, 2, U);
        var a = M("A"); a.Off = b.StoppedBy("A", 1, 2, U + 1); var other = M("B", 5, 0);
        var g = AIFarmGroundFix.NewPit(1, 2, "Dirt", "", U);
        string stop = Between(RunSrc(), "public static void HostStop()", "/// <summary>The plant step's seed ground words");
        Program.Check(AIFarmGroundFix.HostStopSeconds == 180 && b.StoppedBy("A", 1, 2, U + 179) && !b.StoppedBy("A", 1, 2, U + 181) && !b.StoppedBy("B", 1, 2, U + 1) && !b.StoppedBy("A", 3, 3, U + 1)
                      && !AIFarmGroundFix.CanFill(a, g, 0) && AIFarmGroundFix.PickFiller(g, new[] { a, other }, 0) == "B"
                      && stop.Contains("Book(rec).HostStopped(Me, row.X, row.Y, AIBasePlan.Unix);"),
            "GF45 /ai stop 뒤: the stopped member does not take that pit for 180 s (Off), another member does; other pits and other members are not held");
    }

    // the fill's words: a pit this run filled says so; one found filled at the first look says '이미 메워짐'
    static void DoneWords()
    {
        string run = RunSrc();
        Program.Check(run.Contains("Reason = how == \"\" ? \"이미 메워짐\" : misfit ?") && run.Contains("Settle(server, player, AIFarmGroundFix.Step.Done, out _, $\"({_t.x},{_t.y})을(를) {_to}(으)로 메움\");")
                      && run.Contains("Settle(server, player, look, out _, $\"({_t.x},{_t.y}) 벽을 캐 땅이 됨\");"),
            "GF46 메움 글: done after this run's fill — '(x,y)을(를) Stone(으)로 메움'; after a wall mined — '벽을 캐 땅이 됨'; only the first look's done says '이미 메워짐'");
    }

    // the walk's way: a tile of the main base or of a farm zone of the record (a zone may reach past the main base) is in; a way planned
    // again is read again; a pit's walk out of the base said once; the lava pit's no-block line; a new tile the host stopped me at is not
    // mine to do for HostStopSeconds
    static void WayInFarm()
    {
        string run = RunSrc(), farm = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBasePlan.Farm.cs")).Replace("\r\n", "\n");
        string inb = Between(farm, "internal static bool InBaseOrFarm(", "static IEnumerable<(int x1, int y1, int x2, int y2)> FarmRects(");
        string helper = Between(farm, "internal static bool IsFarmZone(", "static BasePlanRecord FarmRecAt(");
        Program.Check(inb.Contains("AIBasePlanPlace.InMain(t)") && inb.Contains("InUsableFarmZone(rec.Zones, t)")
                      && helper.Contains("z.Kind == \"farm\"") && helper.Contains("ContainsUsable(t.x, t.y)")
                      && run.Contains("if (way != null && !ReferenceEquals(way, _wayChecked))") && run.Contains("else if (Book.SayOnce($\"way|{_t.x}|{_t.y}\")) AIFarmGroundFixRun.Note(")
                      && run.Contains("lava ? AIFarmGroundFix.LavaNoBlockText(open.X, open.Y) : AIFarmGroundFix.NoBlockText()") && AIFarmGroundFix.LavaNoBlockText(1, 2).Contains("용암을 받는 블록이 가방에 없음")
                      && run.Contains("bool hostStopped = ft.FixDo && book.StoppedBy(Me, t.x, t.y, unix);") && run.Contains("if (hostStopped) ft.FixDo = false;")
                      && run.Contains("m.Off = open != null && (book.StoppedBy(Me, open.X, open.Y, unix) || book.MemberOut(Me, open.X, open.Y, unix));"),
            "GF47 길·멈춤: the way may pass the main base or a farm zone of the record (FarmRecAt's rule); read again when planned again; a pit's out-of-base walk said once; the lava pit's no-block words; a tile the host stopped me at is not doable for 180 s; Off by the same rows as Turn");
    }

    // the previous beds shown: only the ones holding a zone tile now (an old answer outside the zone — x at the map head's digits — not
    // again, nor pulling the map's window off the zone); a plan judged before BedsCoordsRev gives none
    static void PrevBedsShown()
    {
        var fit = new FarmFit { Known = true, DigOn = false };
        fit.SeedGrounds["CarrockSeed"] = new List<string> { "Stone" };
        for (int x = 14; x <= 17; x++) fit.Zone.Add(new FarmZoneTile { X = x, Y = -5, Code = '.', Ground = "Dirt" });
        var input = new FarmPlanInput { Members = 1, FarmRoom = 4 }; input.Seeds.Add(new FarmSeedFact { Seed = "CarrockSeed", Bag = 4 });
        var oldBed = new FarmBed { Seed = "CarrockSeed", Ground = "Stone" }; oldBed.Rects.Add((4, -5, 7, -5));
        var newBed = new FarmBed { Seed = "CarrockSeed", Ground = "Stone" }; newBed.Rects.Add((14, -5, 15, -5));
        input.PreviousBeds.Add((oldBed, 0)); input.PreviousBeds.Add((newBed, 1));
        string p = AIFarmPlanRules.Prompt(input, fit);
        string farm = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBasePlan.Farm.cs"));
        Program.Check(!p.Contains("[[4,-5,7,-5]]") && p.Contains("앞 beds: CarrockSeed Stone [[14,-5,15,-5]] (바꾼 칸 1)") && p.Contains("[밭 구역] x=14..17, y=-5..-5")
                      && !AIFarmBeds.InZone(fit, oldBed) && AIFarmBeds.InZone(fit, newBed) && AIFarmPlanRules.BedsCoordsRev == 3
                      && farm.Contains("if (rec.Farm != null && rec.Farm.PromptRev >= AIFarmPlanRules.BedsCoordsRev)"),
            "GF48 앞 beds: a previous bed outside the zone now is not shown (nor moves the map's window); one inside is; a plan judged before rev 3 gives no previous beds");
    }

    // the farm goal does not end while fix tiles are left for me: NothingLeft and the goal's end below the plan (the field's own rule) read
    // the one rule (GroundKeeps); a running ground fix skill is not ended by the goal's end check
    static void GoalKeeps()
    {
        var f = new BasePlanFarm { Total = 2 }; f.Crops.Add(new BasePlanCrop { Seed = "CarrockSeed", Tiles = 2 });
        var i = new FarmPlanViewInput { Farm = f };
        i.Tiles.Add(new FarmPlanTile { X = 0, Y = 0, Seed = "CarrockSeed", InView = true, Fix = true, FixDo = true });
        var v = FarmPlanView.Make(i);
        string S(string n) => Repo.Read(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", n)).Replace("\r\n", "\n");
        string done = Between(S("AIFarm.cs"), "public static bool GoalDone(World server, Entity player, out FarmGoalDoneFact fact)", "private static AIFarmPlotOrder.AreaEnd AreaJudge(");
        int guard = done.IndexOf("if ((AIBody.Current is FarmSkill || AIBody.Current is GroundFixSkill) && AIBody.Current.Status == SkillStatus.Running)", StringComparison.Ordinal);
        int ends = done.IndexOf("if (AIFarmPlotBook.PlanEnds(s, FieldSeen(s)))", StringComparison.Ordinal), keeps = done.IndexOf("if (AIFarmPlotBook.PlanKeeps(s))", StringComparison.Ordinal);
        int field = done.IndexOf("if (s.plots == 0 || !FieldSeen(s))", StringComparison.Ordinal);
        Program.Check(v.GroundKeeps && !v.NothingLeft && guard > 0 && ends > guard && keeps > ends && field > keeps
                      && S("AIFarmPlotBook.cs").Contains("public static bool PlanKeeps(AIFarm.Snap s) => s?.plan != null && s.plan.GroundKeeps;"),
            "GF49 목표 끝: fix tiles left for me keep the farm goal — NothingLeft and GoalDone's field rule read GroundKeeps; a running ground fix skill is not cut by the end check");
    }

    // a pit with ground under it (a hand or a block filled it, the pit layer not gone yet): the first look and the read before a press take it
    // as done, the check after a press too — not refused and stopped
    static void FilledUnderPit()
    {
        var under = new GroundFixTile { Pit = true, GroundOrBridge = true, Ground = "Dirt" };
        var dug = PitTile();
        var g = AIFarmGroundFix.NewPit(0, 0, "Dirt", "A", U, "Stone");
        string run = RunSrc();
        Program.Check(AIFarmGroundFix.FilledUnder(under) && !AIFarmGroundFix.FilledUnder(dug) && AIFarmGroundFix.Look(under) == AIFarmGroundFix.Step.Done
                      && AIFarmGroundFix.BeforeFill(under) == AIFarmGroundFix.Step.Done && AIFarmGroundFix.BeforeFill(dug) == AIFarmGroundFix.Step.Fill
                      && AIFarmGroundFix.AfterFill(under, "Stone", 1f) == AIFarmGroundFix.After.Misfit && AIFarmGroundFix.AfterFill(new GroundFixTile { Pit = true, GroundOrBridge = true, Ground = "Stone" }, "Stone", 1f) == AIFarmGroundFix.After.Done
                      && !AIFarmGroundFix.FilledUnder(new GroundFixTile { Pit = true, GroundOrBridge = true, Water = true })
                      && run.Contains("top.tileType == TileType.pit ? GroundUnder(layers) : \"\""),
            "GF50 땅이 깔린 pit: a pit top with ground under (filled, the pit layer not gone yet) is done at the first look and before a press (not refused), and after a press; its ground read from the layer under; with water: not");
    }

    // a member that fails to fill a pit leaves it — longer each time the same why comes again (120, 240, 480 … up to 1800 s); another member
    // may take it at once; another why starts from 120
    static void MemberFailBan()
    {
        var b = new GroundFixBook();
        long s1 = b.MemberFailed("A", 1, 1, U, "설 칸까지 못 감: 길 없음 (12,-5)");
        long s2 = b.MemberFailed("A", 1, 1, U + 200, "설 칸까지 못 감: 길 없음 (11,-6)");
        long s3 = b.MemberFailed("A", 1, 1, U + 500, "구덩이를 메우지 못함");
        for (int i = 0; i < 8; i++) b.MemberFailed("B", 2, 2, U, "x");
        var a = M("A"); a.Off = b.MemberOut("A", 1, 1, U + 501); var c = M("C", 9, 0);
        var g = AIFarmGroundFix.NewPit(1, 1, "Dirt", "", U);
        Program.Check(s1 == 120 && s2 == 240 && s3 == 120 && b.MemberOut("A", 1, 1, U + 619) && !b.MemberOut("A", 1, 1, U + 621) && !b.MemberOut("C", 1, 1, U + 501)
                      && b.MemberFailed("B", 2, 2, U, "x") == AIFarmGroundFix.FillBanMaxSeconds && !b.Out(1, 1, U + 501)
                      && AIFarmGroundFix.PickFiller(g, new[] { a, c }, 0) == "C" && AIFarmGroundFix.WhyKey("(12,-5) 길 3칸") == "(#,#) 길 #칸",
            $"GF51 맡을 수 없는 pit: the failing member leaves it 120 s, 240 s for the same why again, 120 s for another; at most 1800 s; the tile is not left for others, another member takes it ({s1}/{s2}/{s3})");
    }

    // the end of a fight with no goal stops a fight action left running — not the pit fill (its own hold, AIFarmGroundFixRun.Owns)
    static void DefenceEndKeeps()
    {
        string end = RoslynScene.Method("AIBrain.Loop.Motion.cs", "AIBrain", "SelfDefenceEnd", 6);
        Program.Check(end.Contains("if (Goal.kind == GoalKind.None && AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running && !(AIBody.Current is GroundFixSkill))")
                      && end.Contains("AIBody.Stop(server, player, now, stopWhy);"),
            "GF52 싸움 끝: the self-defence end with no goal does not stop a running pit fill");
    }

    // 실기 3회차 결함 1, now the farm script's ground fix offer (OfferForScript): a fix tile whose target block is not in the bag fetches
    // it out of a counted chest — the block by TakeOrder (the tile's target only, chests first, a Ground… block before a Wall… block) and the
    // count asked for every fix tile of that ground in and out of view, clamped to the bag's room (AskCount: no room → bag full, none
    // asked); one fetch a ground; a block already in the bag fixes the tile in view at once; the take's words name the tile and the block
    static void TakeKept()
    {
        var blocks = new List<GroundFixBlock> { B("WallStoneBlock", "Stone", false, true, 9), B("GroundStoneBlock", "Stone", true, false, 2), B("GroundStoneBlock", "Stone", true, true, 4), B("GroundDirtBlock", "Dirt", true, true, 5) };
        var order = AIFarmGroundFix.TakeOrder(blocks, "Stone");
        bool material = order.Count == 3 && order[0].Name == "GroundStoneBlock" && order[0].InChest && order[1].Name == "WallStoneBlock" && order[2].Name == "GroundStoneBlock" && !order[2].InChest
            && AIFarmGroundFix.TakeOrder(blocks, "Clay").Count == 0;
        bool amount = FarmGroundFixBatchRules.AskCount(3, 10, out bool full3) == 3 && !full3
            && FarmGroundFixBatchRules.AskCount(3, 2, out bool full2) == 2 && !full2
            && FarmGroundFixBatchRules.AskCount(3, 0, out bool full0) == 0 && full0;
        string S(string n) => Repo.Read(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", n)).Replace("\r\n", "\n");
        string offer = Between(RunSrc(), "internal static void OfferForScript(", "internal static AISkill Make(");
        string fetch = Between(S("AIFarmFetch.cs"), "internal static bool GroundFixBlockCandidate(", "\n}");   // the last member of AIFarmFetch
        bool wired = offer.Contains("if (!plan.GroundHere.Contains((f.X, f.Y)) && !plan.GroundOut.Contains((f.X, f.Y))) continue;") && offer.Contains("needByTileset[ts] = curNeed + 1;")
            && offer.Contains("if (here) offers.Add(new ScriptOffer { Candidate = MakeFixCandidate(f) });")
            && offer.Contains("if (fetchByTileset.TryGetValue(ts, out var cached))")
            && offer.Contains("int wantCount = needByTileset.TryGetValue(ts, out int needN) && needN > 0 ? needN : 1;")
            && offer.Contains("ok = AIFarmFetch.GroundFixBlockCandidate(server, player, o, curKey, t, ts, blocks, out var fetchOffer, out run, out bud, out bagFull, needCount: wantCount);")
            && fetch.Contains("var order = AIFarmGroundFix.TakeOrder(blocks, targetTileset);") && fetch.Contains("int ask = FarmGroundFixBatchRules.AskCount(needCount, bagRoom, out bool itemBagFull);")
            && fetch.Contains("id => id == want, ask, $\"밭 바닥 고르기 ({fixTile.x},{fixTile.y})에 쓸 {name}이 기지 상자에 있음\", true,")
            && !offer.Contains("c.life =") && !RunSrc().Contains("TakeLife(") && !S("Core/AIFarmGroundFix.cs").Contains("TakeLife(");
        Program.Check(material && amount && wired,
            $"GF53 바닥 재료·수령량: the fix tile's block by TakeOrder (chest Ground…, chest Wall…, bag Ground…; another ground none) {material}; asked every fix tile of the ground clamped to the bag's room, none with no room {amount}; OfferForScript counts the ground's fix tiles in and out of view, one fetch a ground, a bag block fixes at once, the take names the tile and block, no life selection of its own {wired}");
    }

    // 실기 3회차 결함 3 (K:20115 'not mine for -1 s'): a failed start of the pit fill whose Cleanup already noted the failure says the seconds
    // left (120 the first time), not -1, and is not noted twice; with nothing noted yet Owns notes it
    static void FirstFailSeconds()
    {
        var b = new GroundFixBook();
        long cleaned = b.MemberFailed("A", 4, 4, U, "설 칸 없음");
        long left = b.MemberLeft("A", 4, 4, U), later = b.MemberLeft("A", 4, 4, U + 20), other = b.MemberLeft("B", 4, 4, U), over = b.MemberLeft("A", 4, 4, U + 121);
        long again = b.MemberFailed("A", 4, 4, U + 121, "설 칸 없음");
        string owns = Between(RunSrc(), "public static bool Owns(", "static List<GroundFixMember> Members(");
        int read = owns.IndexOf("long secs = book.MemberLeft(Me, row.X, row.Y, unix);", StringComparison.Ordinal), note = owns.IndexOf("if (secs == 0) secs = book.MemberFailed(Me, row.X, row.Y, unix, s.Reason);", StringComparison.Ordinal);
        Program.Check(cleaned == 120 && left == 120 && later == 100 && other == 0 && over == 0 && again == 240
                      && read > 0 && note > read && !owns.Contains("? -1 :") && owns.IndexOf("not mine for {secs} s", note, StringComparison.Ordinal) > note,
            $"GF54 첫 실패 남은 시간: Cleanup noted the failure — Owns reads its seconds left ({left}, 20 s on {later}), notes it only when none; the same why again doubles ({again})");
    }

    // 실기 4회차 결함: a fix tile that was a tilled plot ((14,-6) Dirt) filled — the farm goal ended at once with its hoe and plant left. The
    // ledger kept it as a plot until ObserveGone's two looks, so the plan view counted it as neither tilled nor the hoe's room (Want 0,
    // GroundTodo 0: NothingLeft). The fill's done forgets the plot at once when the tile has no dug-up ground, and the plan view then
    // counts it as the hoe's room with its seed (the goal goes on to till and plant it)
    static void FilledPlotTills()
    {
        var f = new BasePlanFarm { Total = 1 }; f.Crops.Add(new BasePlanCrop { Seed = "CarrockSeed", Tiles = 1 });
        FarmPlanView PlanOf(bool plot)
        {
            var i = new FarmPlanViewInput { Farm = f };
            i.Seeds["CarrockSeed"] = 6; i.Bag["CarrockSeed"] = 6;
            i.Tiles.Add(new FarmPlanTile { X = 14, Y = -6, Seed = "CarrockSeed", InView = true, Mine = plot, Room = AIFarmPlotOrder.PlanRoom(plot, false, true, true, true, true) });
            return FarmPlanView.Make(i);
        }
        var stale = PlanOf(true); var now = PlanOf(false);
        var book = new AIFarmPlots(); var t = new Unity.Mathematics.int2(14, -6);
        book.Note(t, U); bool forgot = book.Forget(t);
        string settle = Between(RunSrc(), "bool Settle(World server, Entity player, AIFarmGroundFix.Step look, out string why, string how = \"\")", "case AIFarmGroundFix.Step.Water:");
        int filled = settle.IndexOf("bool misfit = AIFarmGroundFix.Filled(row, read.Ground, _to, Book);", StringComparison.Ordinal);
        int forget = settle.IndexOf("if (!AIFarm.IsDug(tr, _t)) AIFarmPlotBook.ForgetFilled(_t);", StringComparison.Ordinal);
        int done = settle.IndexOf("Status = SkillStatus.Done;", StringComparison.Ordinal);
        string plotBook = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarmPlotBook.cs")).Replace("\r\n", "\n");
        string forgetFn = Between(plotBook, "public static bool ForgetFilled(int2 t)", "/// <summary>The test command");
        Program.Check(stale.NothingLeft && stale.Want == 0 && stale.Hoe.Count == 0 && stale.GroundTodo == 0
                      && !now.NothingLeft && now.Want == 1 && now.Hoe.SequenceEqual(new[] { (14, -6) }) && !now.Ends(0, 0)
                      && forgot && !book.Has(t) && !book.ObserveGone(t, false)
                      && filled > 0 && forget > filled && done > forget
                      && forgetFn.Contains("if (!Book().Forget(t)) return false;") && forgetFn.Contains("Save();"),
            "GF55 메운 밭 칸 일구기(실기 4회차): a filled fix tile still in the ledger is neither tilled nor room (the goal ended); the fill's done forgets the plot when the tile has no dug-up ground — then it is the hoe's room with its seed and the goal does not end");
    }

    static void ShovelAutoSize()
    {
        bool dmgTable = AIFarmGroundFix.ShovelDamageByName("WoodShovel") == 20
            && AIFarmGroundFix.ShovelDamageByName("CopperShovel") == 30
            && AIFarmGroundFix.ShovelDamageByName("TinShovel") == 41
            && AIFarmGroundFix.ShovelDamageByName("IronShovel") == 66
            && AIFarmGroundFix.ShovelDamageByName("ScarletShovel") == 94
            && AIFarmGroundFix.ShovelDamageByName("OctarineShovel") == 165
            && AIFarmGroundFix.ShovelDamageByName("GalaxiteShovel") == 201
            && AIFarmGroundFix.ShovelDamageByName("MysteryShovel") == 0;
        bool expHigher = AIFarmGroundFix.Expected("Dirt", 41) == 2
            && AIFarmGroundFix.Expected("Dirt", 66) == 1
            && AIFarmGroundFix.Expected("Stone", 41) == 5
            && AIFarmGroundFix.Expected("Stone", 66) == 3
            && AIFarmGroundFix.Expected("Stone", 94) == 2
            && AIFarmGroundFix.Expected("Stone", 165) == 2
            && AIFarmGroundFix.Expected("Stone", 201) == 1
            && AIFarmGroundFix.Expected("Stone", 45) == AIFarmGroundFix.PressesUnknown;

        // 2x2 (TinShovel) and 3x3 (IronShovel) resize down to 1x1 via AIToolSize.Turner
        var t2 = new AIToolSize.Turner(1, 2);
        var s2a = t2.Next(new AIToolSize.Turner.Obs { now = 1f, read = true, var = AIToolSize.Unset, resizable = true, tickRead = true, serverTick = 10, nextId = 1, lastPressAt = -1f });
        var s2b = t2.Next(new AIToolSize.Turner.Obs { now = 1.1f, read = true, var = AIToolSize.Unset, resizable = true, tickRead = true, serverTick = 10, nextId = 2, sent = true, sentTick = 10, lastPressAt = -1f });
        var s2c = t2.Next(new AIToolSize.Turner.Obs { now = 1.2f, read = true, var = 0, resizable = true, tickRead = true, serverTick = 11, nextId = 2, sent = true, sentTick = 10, lastPressAt = -1f });
        bool turn2 = s2a.Kind == AIToolSize.Turner.Kind.Ask && s2b.Kind == AIToolSize.Turner.Kind.Wait && s2c.Kind == AIToolSize.Turner.Kind.Reached;

        var t3 = new AIToolSize.Turner(1, 3);
        var s3a = t3.Next(new AIToolSize.Turner.Obs { now = 1f, read = true, var = 1, resizable = true, tickRead = true, serverTick = 20, nextId = 3, lastPressAt = -1f });
        t3.Next(new AIToolSize.Turner.Obs { now = 1.1f, read = true, var = 1, resizable = true, tickRead = true, serverTick = 20, nextId = 4, sent = true, sentTick = 20, lastPressAt = -1f });
        var s3b = t3.Next(new AIToolSize.Turner.Obs { now = 1.2f, read = true, var = 2, resizable = true, tickRead = true, serverTick = 21, nextId = 4, sent = true, sentTick = 20, lastPressAt = -1f });
        var s3c = t3.Next(new AIToolSize.Turner.Obs { now = 1.3f, read = true, var = 2, resizable = true, tickRead = true, serverTick = 21, nextId = 4, lastPressAt = -1f });
        t3.Next(new AIToolSize.Turner.Obs { now = 1.4f, read = true, var = 2, resizable = true, tickRead = true, serverTick = 21, nextId = 5, sent = true, sentTick = 21, lastPressAt = -1f });
        var s3d = t3.Next(new AIToolSize.Turner.Obs { now = 1.5f, read = true, var = 0, resizable = true, tickRead = true, serverTick = 22, nextId = 5, sent = true, sentTick = 21, lastPressAt = -1f });
        bool turn3 = s3a.Kind == AIToolSize.Turner.Kind.Ask && s3b.Kind == AIToolSize.Turner.Kind.Wait && s3c.Kind == AIToolSize.Turner.Kind.Ask && s3d.Kind == AIToolSize.Turner.Kind.Reached;

        // FarmPlanView exposes GroundFixLeft and GroundFixBlockedWhy when Fix > 0 and FixDo == 0
        var f = new BasePlanFarm { Total = 2 }; f.Crops.Add(new BasePlanCrop { Seed = "CarrockSeed", Tiles = 2 });
        var vi = new FarmPlanViewInput { Farm = f };
        AIFarmGroundFix.MemberWhy(false, true, false, null, out bool off);
        AIFarmGroundFix.MemberWhy(true, false, false, null, out bool away);
        AIFarmGroundFix.MemberWhy(true, true, false, null, out bool missing);
        vi.Tiles.Add(new FarmPlanTile { X = 0, Y = 0, Seed = "CarrockSeed", InView = true, Fix = true, FixNoShovel = missing, FixWhy = "사용 가능한 삽이 없음" });
        vi.Tiles.Add(new FarmPlanTile { X = 1, Y = 0, Seed = "CarrockSeed", InView = true, Fix = true, FixNoShovel = missing, FixWhy = "사용 가능한 삽이 없음" });
        var pv = FarmPlanView.Make(vi);
        bool viewWhy = pv.GroundFixLeft == 2 && pv.GroundTodo == 0 && pv.GroundFixBlockedWhy == "사용 가능한 삽이 없음";
        vi.Tiles[1] = new FarmPlanTile { X = 1, Seed = "CarrockSeed", InView = true, Fix = true, FixDo = true };
        var doable = FarmPlanView.Make(vi);
        Program.Check(!off && !away && missing && pv.GroundFixNoShovel
                      && doable.GroundTodo == 1 && !doable.GroundFixNoShovel && doable.GroundFixBlockedWhy == "",
            "삽 부족 판정은 문구와 독립적이며 실행 가능한 칸이 있으면 해제");

        string S(string n) => Repo.Read(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", n)).Replace("\r\n", "\n");
        string farm = S("AIFarm.cs"), body = S("AIBody.cs"), run = RunSrc();
        string digCase = Between(run, "case Ph.Dig:", "case Ph.Fill:");
        string fillCase = Between(run, "case Ph.Fill:", "default:");
        int preWhyAt = digCase.IndexOf("string preWhy = AIFarmGroundFix.TileWhy(read, _to);", StringComparison.Ordinal);
        int newPitAt = digCase.IndexOf("rec.Grounds.Add(AIFarmGroundFix.NewPit(_t.x, _t.y, _was, Me, unix, _to));", StringComparison.Ordinal);
        bool wired = farm.Contains("else if (info.objectType == ObjectType.Shovel) { slot = EquipmentSlotType.ShovelSlot; name = \"shovel\"; }")
            && body.Contains("st == PlayerEquipment.EquipmentSlotType.ShovelSlot")
            && !run.Contains("info.prefabTileSize.x > 1 || info.prefabTileSize.y > 1")
            && run.Contains("_shovelSlot = AICraft.HotbarSlotFor(server, player, shovelId, out string swap, shovelSlot);")
            && run.Contains("case Ph.Size:")
            && run.Contains("if (!sr.Read)")
            && run.Contains("if (sr.K != 1)")
            && run.Contains("AIFarmTurn.Drop(")
            && digCase.Contains("if (!_written || !AIFarmGroundFix.Mine(row, Me))")
            && preWhyAt > 0 && newPitAt > preWhyAt
            && fillCase.Contains("if (!_written || !AIFarmGroundFix.Mine(row, Me))")
            && run.Contains("else if (book.Out(t.x, t.y, unix)) ft.FixWhy =")
            && run.Contains("else if (hostStopped) ft.FixWhy =");
        Program.Check(dmgTable && expHigher && turn2 && turn3 && viewWhy && wired,
            $"GF56 모든 삽 1×1 자동 조절: dmgTable={dmgTable}, expected={expHigher}, turn2={turn2}, turn3={turn3}, viewWhy={viewWhy}, wired={wired}");
    }
}
