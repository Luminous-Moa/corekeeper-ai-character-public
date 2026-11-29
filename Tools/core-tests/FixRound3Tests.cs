// G3f3 — 실측결함수정3 (21-실측결함수정3.md; the facts are 20-실측.md, raw data C:\Dev\_scratch\base-s3m). One group per
// new defect N1-N8; where the code allows, the logged situation is rebuilt and the old reading is shown next to the new.
using System;
using System.Collections.Generic;

public static class FixRound3Tests
{
    public static void Run()
    {
        N1(); N2(); N3(); N4(); N5(); N6(); N7(); N8();
    }

    // ------------------------------------------------------------------ N1: which kinds break walls (game data first)

    // run1 t=858-948: a Caveling broke a natural wall 1 s after it was spawned and a placed dirt wall 2.5 s after, then 14
    // edge places; its fact said "벽을 부수는 종류로 알려지지 않음" (it was not on the name list)
    static void N1()
    {
        var none = default(TileBreak);
        string cav = AIBaseGuard.BreakerNote("Caveling", none);
        Program.Check(AIBaseGuard.IsBreaker("Caveling") && cav.Contains("실측") && !cav.Contains("알려지지 않음"),
            $"N1a. Caveling (no data read): a wall breaker from the live run, said so ('{cav}')");
        Program.Check(!AIBaseGuard.IsBreaker("MushroomEnemy") && AIBaseGuard.BreakerNote("MushroomEnemy") == AIBaseGuard.KnownNoBreaker,
            "N1b. a kind with no data, no measurement and no report stays 'not known'");
        // the game data: DamageObjectState damage 30 hits dirt (135/1: 30-1 >= 27) and wood (150/1: 29 >= 30? no)
        var bump = new TileBreak { known = true, bump = 30 };
        string nb = AIBaseGuard.BreakerNote("SomeEnemy", bump);
        Program.Check(AIBaseGuard.IsBreaker("SomeEnemy", bump) && nb.Contains("게임 데이터") && nb.Contains("진흙 블록은 때림") && !nb.Contains("나무 벽") && !nb.Contains("문은 체력 2"),
            $"N1c. data: bump damage 30 meets dirt (hp/5 = 27 + 1) but not wood (30 + 1); the door is not said from the tile key (합치기 전 수정 C1: the object key): '{nb}'");
        var melee = new TileBreak { known = true, melee = 50 };
        Program.Check(AIBaseGuard.IsBreaker("X", melee) && AIBaseGuard.BreakerNote("X", melee).Contains("근접 공격이 칸에도 타일 피해 50"), "N1d. data: a melee tile damage makes a breaker");
        var zero = new TileBreak { known = true, chase = true, bump = 0, obj = 0, melee = 0, charge = 0 };   // 합치기 전 수정 C1: every key read
        string nz = AIBaseGuard.BreakerNote("MushroomEnemy", zero);
        Program.Check(!AIBaseGuard.IsBreaker("MushroomEnemy", zero) && nz.Contains("게임 데이터에 벽·문 피해 없음") && !nz.Contains("알려지지 않음"),
            $"N1e. data read, no tile damage: said as data, not 'not known' ('{nz}')");
        // the data comes first, the measurement stays with it
        string both = AIBaseGuard.BreakerNote("Caveling", new TileBreak { known = true, bump = 40 });
        Program.Check(both.IndexOf("게임 데이터") >= 0 && both.IndexOf("실측") > both.IndexOf("게임 데이터"), "N1f. Caveling with data: the data, then the measurement");
        Program.Check(AIBaseGuard.BumpHits(28, 135, 1) && !AIBaseGuard.BumpHits(27, 135, 1) && AIBaseGuard.BumpHits(115, 300, 55) && !AIBaseGuard.BumpHits(114, 300, 55),
            "N1g. the bump rule (damage − reduction ≥ hp/5) gives the table of 1-게임조사 2.3 (dirt 28, stone 115)");
        // the 1.5-tile rule across a shut door: a Caveling 1.4 tiles off past the door is a threat, a walker is not
        (int, int) door = (-4, -6);
        var g = GuardGrid.Make(-16, -18, 25, GuardCell.Closed);
        for (int x = -6; x <= -2; x++) for (int y = -5; y <= -1; y++) g.cell[g.Idx(x, y)] = GuardCell.Open;
        for (int x = -12; x <= 4; x++) for (int y = -14; y <= -7; y++) g.cell[g.Idx(x, y)] = GuardCell.Open;
        g.cell[g.Idx(door.Item1, door.Item2)] = GuardCell.OwnDoor;
        var m = AIBaseGuard.Reach(g, (-4, -5));
        var r = AIBaseGuard.ReachOf(m, (-4, -7));
        var walker = r; walker.breaker = AIBaseGuard.IsBreaker("MushroomEnemy", walker.tileBreak);
        var caveling = r; caveling.breaker = AIBaseGuard.IsBreaker("Caveling", caveling.tileBreak);
        Program.Check(!AIBaseGuard.IsThreat(walker, 1.4f, 8f) && AIBaseGuard.IsThreat(caveling, 1.4f, 8f) && AIBaseGuard.CloseNote(caveling, 1.4f).Contains("벽·문을 부수는 종류"),
            "N1h. past the shut door 1.4 tiles: a walker is no threat, a Caveling is (a breaker: hits across), with the fact why");
        string kf = AIBaseGuard.KillFacts(null, (-4, -7), caveling, "Caveling", 1.4f);
        Program.Check(kf.Contains("실측") && !kf.Contains("알려지지 않음"), $"N1i. its kill facts (no base) carry the breaker fact: '{kf}'");
    }

    // ------------------------------------------------------------------ N2: the running action's door

    // block test 1 #16: the attack's door step was passing the door (-4,-6) and a separate "close (-4,-6)" option was
    // offered and chosen; block test 2 #33: "keep away" chosen — both broke the attack off with the door open
    static void N2()
    {
        string note = AIDoorPass.LeftOpenNote(-4, -6);
        Program.Check(note.Contains("문 (-4,-6)") && note.Contains("열린 채 남음") && note.Length < 40, $"N2a. the short fact for the other options: '{note.Trim()}'");
        string cur = "attack:29297";
        Program.Check(!AIDoorPass.GetsLeftOpenNote("continue", cur, cur) && !AIDoorPass.GetsLeftOpenNote("attack", cur, cur) && !AIDoorPass.GetsLeftOpenNote("attacknow", "attacknow:29297", cur)
            && AIDoorPass.GetsLeftOpenNote("away", "away:near", cur) && AIDoorPass.GetsLeftOpenNote("retreat", "retreat:-4,-5", cur) && AIDoorPass.GetsLeftOpenNote("eat", "eat:FoodRation", cur)
            && AIDoorPass.GetsLeftOpenNote("wait", "wait", cur) && AIDoorPass.GetsLeftOpenNote("attack", "attack:11", cur),
            "N2b. it goes on every other option (keep away, retreat, eat, wait, another target); not on going on, nor on 'hit now' (that one says the door stays open)");
        // the "continue" option keeps the door's state (F7) — the only place the door step is said
        var ps = new DoorPassState { phase = DoorPhase.Pass };
        string cont = AIDoorPass.StepNote(ps, -4, -6, true, true);
        Program.Check(cont.Contains("지나가기 → 닫기") && cont.Contains("열린 채 남음") && cont.Contains("닫기를 먼저 마치고 침"), "N2c. the running action's own option carries the door step (open, through, close)");
    }

    // ------------------------------------------------------------------ N3: the door step leaves its trace

    static void N3()
    {
        // the inside start pressed on the door (-4,-6) at (-4.00,-5.65) — the clearing / mining starts of t=1250 / t=1781
        var s = new DoorPassState(); var b = new RemeasureTests.Body { x = -4f, y = -5.65f };
        bool open = false, pressDone = true; float t = 0f;
        for (int k = 0; k < 900 && s.phase != DoorPhase.Done && s.phase != DoorPhase.Failed; k++, t += RemeasureTests.Body.Dt)
        {
            var o = AIDoorPass.Step(s, DoorKind.Manual, -4f, -6f, 0f, -1f, b.x, b.y, open, pressDone, t);
            if (!pressDone) pressDone = true;
            if (o.press) { pressDone = false; if (RemeasureTests.Taken(b.x, b.y, o.fx, o.fy, -4f, -6f)) open = !open; }
            b.Step(o.mx, o.my, -4f, -6f, false, !open);
        }
        Program.Check(s.phase == DoorPhase.Done && s.trace.Contains("열기") && s.trace.Contains("press 1 @") && s.trace.Contains("지나가기") && s.trace.Contains("닫기"),
            $"N3a. a door step keeps its trace (phases, presses with the distance): '{s.trace}'");
        var f = new DoorPassState { phase = DoorPhase.Open }; float tf = 0f;
        for (int k = 0; k < 400 && f.phase == DoorPhase.Open; k++, tf += RemeasureTests.Body.Dt) AIDoorPass.Step(f, DoorKind.Manual, 0f, 0f, 1f, 0f, -0.62f, 0f, false, true, tf);
        var waiting = AIDoorPass.Step(f, DoorKind.Manual, 0f, 0f, 1f, 0f, -0.62f, 0f, false, true, tf);
        Program.Check(f.phase == DoorPhase.Open && f.trace.Contains("press 2") && !f.trace.EndsWith("failed") && waiting.observation.Contains("문이 열리지 않음"), $"N3b. an unanswered step keeps its press trace and reports '{waiting.observation}'");
    }

    // ------------------------------------------------------------------ N4: a door seen gone, out of view

    // 결정 B base: the door (-4,-6) hung in the one-tile gap; the AI dug its side wall out from outside (the door fell,
    // t=1997.3), then went 15 tiles away: "(−5,−6) side wall gone (memory)" stayed, "(−4,−6) the door is gone" was dropped
    // (the door tile is a gap tile, and an unseen gap tile was skipped as "not built yet")
    static void N4()
    {
        var ins = new List<(int x, int y)>(); for (int x = 0; x <= 4; x++) for (int y = 0; y <= 4; y++) ins.Add((x, y));
        var gap = (-1, 2);
        var shape = AIBaseGuard.Shape(ins, new List<(int x, int y)> { gap });
        var doors = new List<(int x, int y)> { gap };
        var seen = new EdgeLastSeen();
        EdgeNow Now(bool inView, (int x, int y) t) => t == gap ? (inView ? EdgeNow.Open : EdgeNow.Unseen) : EdgeNow.Closed;
        var inV = AIBaseGuard.Breaches(shape, new List<(int, int)>(), doors, t => Now(true, t), seen);
        var outV = AIBaseGuard.Breaches(shape, new List<(int, int)>(), doors, t => Now(false, t), seen);
        var gone = outV.list.Find(x => x.kind == BreachKind.DoorGone);
        Program.Check(inV.list.Exists(x => x.kind == BreachKind.DoorGone && !x.remembered) && gone != null && gone.remembered && gone.Text.Contains("달았던 문이 없어짐") && gone.Text.Contains("기억"),
            $"N4a. the door seen gone stays 'the door is gone (memory)' out of view: '{(gone != null ? gone.Text : "(dropped)")}'");
        // a gap tile never built (no door, no wall) is still open by plan, not a breach, out of view as in view
        var notBuilt = AIBaseGuard.Breaches(shape, new List<(int, int)>(), new List<(int, int)>(), t => Now(false, t), seen);
        Program.Check(notBuilt.list.Count == 0, "N4b. a gap tile with nothing built stays 'not built' (no repair), even seen open");
        // the reach map out of view: the door seen gone is open (an enemy outside comes); seen hanging, it is the door
        GuardGrid G()
        {
            var g = GuardGrid.Make(-8, -8, 21, GuardCell.Open); g.view = new bool[g.n * g.n];
            for (int i = 0; i < g.cell.Length; i++) { int x = g.loX + i / g.n, y = g.loY + i % g.n; if (shape.IsEdge(x, y)) g.cell[i] = GuardCell.Closed; g.view[i] = x >= 0 && x <= 4 && y >= 0 && y <= 4; }
            g.cell[g.Idx(gap.Item1, gap.Item2)] = GuardCell.OwnDoor;   // the game side: an own door out of view is the remembered door
            return g;
        }
        var memGone = new BaseMemory(shape, null, doors, seen);
        var rGone = AIBaseGuard.ReachOf(AIBaseGuard.Reach(G(), (2, 2), memGone), (-4, 2));
        var seenHang = new EdgeLastSeen(); seenHang.Note(3, 3, false);
        var rHang = AIBaseGuard.ReachOf(AIBaseGuard.Reach(G(), (2, 2), new BaseMemory(shape, null, doors, seenHang)), (-4, 2));
        Program.Check(rGone.comes && !rHang.comes, $"N4c. out of view: the door seen gone lets the enemy outside come ({rGone.kind}); a door seen hanging does not ({rHang.kind})");
    }

    // ------------------------------------------------------------------ N5: the close right after a swing

    // t=1563.7: the attack ended next to its open door; the tail pressed at 0.70 at 1564.1 and 1565.1, "2번 눌러도 문이
    // 닫히지 않음(열린 채)" at 1566.1; the next tail closed it with one press at 1567.6 (the measurement's "closed 51 s
    // later"). The game takes no interact press in Release (the state after a melee swing): the body now holds a press
    // until the state takes it, and the door is watched WaitOpen from when it went out (not from when it was asked).
    static void N5()
    {
        var s = new DoorPassState { phase = DoorPhase.Close };
        bool open = true, pending = false; int asked = 0; var due = new List<float>();
        for (int k = 0; k < 300 && s.phase != DoorPhase.Done && s.phase != DoorPhase.Failed; k++)
        {
            float t = k / 30f;
            if (pending && t >= 1.5f) { pending = false; due.Add(t + 0.1f); }   // Release until 1.5 s: the press goes out then
            for (int i = due.Count - 1; i >= 0; i--) if (t >= due[i]) { open = !open; due.RemoveAt(i); }
            var o = AIDoorPass.Step(s, DoorKind.Manual, 0f, 0f, 1f, 0f, 0.63f, 0f, open, !pending, t);
            if (o.press) { pending = true; asked++; }
        }
        Program.Check(s.phase == DoorPhase.Done && !open && asked == 1, $"N5a. a press held 1.4 s (Release) then sent: the door gets its second after sending; one press, closed ({s.facts}{s.fail}, presses {asked})");
    }

    // ------------------------------------------------------------------ N6: the stand search from the spawn pad

    // run2 t=226.6: a repair of (-5,-6) chosen at the core (0,-0.14) failed in 0.0 s "설 칸이 없음"; the same tile got a
    // stand from (-3,0) at t=267.5. The spawn pad (3x3 round the core spawn) reads as no walk for the game's path search;
    // the stand search started on it and reached nothing.
    static void N6()
    {
        PlaceGridInput G(bool padMarked)
        {
            int n = 21; var g = new PlaceGridInput { n = n, loX = -10, loY = -10, pass = new bool[n * n], meX = 0, meY = 0, meFx = 0f, meFy = -0.14f };
            if (padMarked) g.noStand = new bool[n * n];
            g.noPlace = new bool[n * n];   // as the game side: the pad is never a spot (AICraft.Grid)
            for (int x = -10; x <= 10; x++) for (int y = -10; y <= 10; y++)
            {
                int i = (x + 10) * n + (y + 10);
                bool pad = AIPlaceGrid.SpawnPad(x, y);
                g.pass[i] = !pad && !(x == -5 && y == -6);   // (-5,-6) the tile to place (open, not a way here)
                if (padMarked) g.noStand[i] = pad;
                g.noPlace[i] = pad;
            }
            return g;
        }
        bool oldFound = AIPlaceGrid.StandFor(G(false), -5, -6, 1, 1, null, null, out _, out _);
        bool found = AIPlaceGrid.StandFor(G(true), -5, -6, 1, 1, null, null, out int sx, out int sy);
        Program.Check(!oldFound && found && Math.Abs(sx + 5) + Math.Abs(sy + 6) == 1 && !AIPlaceGrid.SpawnPad(sx, sy),
            $"N6a. from the pad: the old search (pad = no walk) found no stand (the 0.0 s failure); the pad walked off, a side stand ({sx},{sy})");
        var opts = AIPlaceGrid.All(G(true), out _, out _);
        Program.Check(opts.Count > 0 && !opts.Exists(o => AIPlaceGrid.SpawnPad(o.standX, o.standY) || AIPlaceGrid.SpawnPad(o.ax, o.ay)), $"N6b. the place options from the pad: {opts.Count}, none on the pad");
    }

    // ------------------------------------------------------------------ N7: where the press is taken

    static void N7()
    {
        // run1 t=992 / t=1033: the door (-4,-6) pressed from (-4.00,-4.87), 3 presses each, not taken — and taken from there
        // at t=1058. 합치기 전 수정 1: the reach is 1.2 (inside the game's aim box), the press made standing still
        // (AIPlaceGrid.PressStep; MergeFixTests M1); 1.22 (22-짧은확인 t=616.6) is out
        Program.Check(!AIPlaceGrid.PressFrom(-4, -6, 1, 1, -4.00f, -4.78f) && AIPlaceGrid.PressFrom(-4, -6, 1, 1, -4.00f, -4.87f) && AIPlaceGrid.PressFrom(-4, -6, 1, 1, -4.00f, -5.0f),
            "N7a. the door (-4,-6): no press from (-4.00,-4.78) (1.22 off), yes from (-4.00,-4.87) (1.13, taken at t=1058), the stand centre (-4,-5) and nearer");
        // run2 t=267.5 / 335.9: the wall (-5,-6) pressed from the diagonal stand (-4,-5) at (-4.00,-5.17) / (-4.00,-5.31)
        Program.Check(!AIPlaceGrid.PressFrom(-5, -6, 1, 1, -4.00f, -5.17f) && !AIPlaceGrid.PressFrom(-5, -6, 1, 1, -4.00f, -5.31f) && AIPlaceGrid.PressFrom(-5, -6, 1, 1, -4.00f, -6.01f),
            "N7b. the wall (-5,-6): no press from the diagonal places (-4.00,-5.17), (-4.00,-5.31); from the side (-4.00,-6.01) yes");
        Program.Check(!AIPlaceGrid.PressFrom(-5, -6, 1, 1, -5.0f, -6.2f) && AIPlaceGrid.PressFrom(0, 0, 2, 2, 2.0f, 1.0f) && !AIPlaceGrid.PressFrom(0, 0, 2, 2, 2.2f, 2.2f),
            "N7c. not on the footprint; a 2x2 from its side yes, from its corner no");
        // the stand pick: the run2 tiles — (-5,-6) to place, (-4,-6) the door spot (door gone, in view: ground), (-4,-5)
        // inside the diagonal, (-5,-7) / (-4,-7) outside; walls elsewhere round (-5,-6)
        PlaceGridInput G(bool doorRemembered)
        {
            int n = 11; var g = new PlaceGridInput { n = n, loX = -9, loY = -10, pass = new bool[n * n], door = new bool[n * n], meX = -4, meY = -3, meFx = -4f, meFy = -3f };
            foreach (var t in new[] { (-4, -1), (-4, -2), (-4, -3), (-4, -4), (-4, -5), (-3, -5), (-4, -6), (-4, -7), (-5, -7), (-3, -7) }) g.pass[(t.Item1 + 9) * n + (t.Item2 + 10)] = true;
            if (doorRemembered) { int i = (-4 + 9) * n + (-6 + 10); g.door[i] = true; g.pass[i] = false; }
            return g;
        }
        bool ok = AIPlaceGrid.StandFor(G(false), -5, -6, 1, 1, null, null, out int sx, out int sy);
        Program.Check(ok && sx == -4 && sy == -6, $"N7d. the door seen gone (ground): the side stand (-4,-6) next to the tile, not the diagonal (-4,-5): ({sx},{sy})");
        bool ok2 = AIPlaceGrid.StandFor(G(true), -5, -6, 1, 1, null, null, out int sx2, out int sy2);
        Program.Check(ok2 && sx2 == -5 && sy2 == -7, $"N7e. read as a door (the old memory reading): through the door to the outside side stand (-5,-7), never the diagonal: ({sx2},{sy2})");
    }

    // ------------------------------------------------------------------ N8: health falling with no enemy in view

    // run2 t=146-154: CavelingShaman fight, "enemy out of range" at 152.7, health 15 -> 4 -> 0 while retreating, the down
    // record "보이는 적 없음, 원인 모름"
    static void N8()
    {
        // 쓰러진 원인 (2026-11-11): the sentences N8a-c fixed are gone with AIOutcomes.DownCause — it named "적 근처" for any
        // enemy in the last sample however far (live down 3: slimes 10 tiles away while a wall blew) and never an
        // explosion. The cause is now what the health drops of the last seconds were put on (AIDownCause); the same three
        // situations are asked of it. HurtWithoutEnemy stays (the fight facts' "hurt with no enemy in view").
        string why = AIOutcomes.HurtWithoutEnemy(new List<string> { "Poisoned(값 5)" }, new List<string> { "9201 1.2칸" });
        Program.Check(why.Contains("Poisoned") && why.Contains("9201") && AIOutcomes.HurtWithoutEnemy(null, new List<string>()) == "", $"N8a. what was found when the health fell with no enemy in view: '{why}'; no finding is empty");
        var poisoned = new HurtEvidence { Hunger = 99 }; poisoned.Dots.Add("Poisoned(값 5)"); poisoned.Shots.Add("9201 1.2칸");
        var hp = AIDownCause.Classify(poisoned, 10f, 4, 4, 0);
        string c1 = AIDownCause.Sentence(new List<HurtHit> { hp }, 10f, "", 99);
        Program.Check(hp.Kind == "dot" && hp.Name == "Poisoned" && c1.Contains("지속 피해 상태 Poisoned") && c1.Contains("보이는 적 없음"), $"N8a2. the down record names the condition found when the health fell: '{c1}'");
        var hn = AIDownCause.Classify(new HurtEvidence { Hunger = 99 }, 10f, 4, 4, 0);
        string c2 = AIDownCause.Sentence(new List<HurtHit> { hn }, 10f, "", 99);
        Program.Check(hn.Kind == "unknown" && c2.StartsWith("원인 모름") && c2.Contains("모두 없었음"), $"N8b. nothing found: said so ('{c2}')");
        var hh = AIDownCause.Classify(new HurtEvidence { Hunger = 0 }, 10f, 4, 4, 0);
        Program.Check(hh.Kind == "hunger" && AIDownCause.Sentence(new List<HurtHit> { hh }, 10f, "", 0).StartsWith("배고픔 0")
            && AIDownCause.Sentence(new List<HurtHit>(), 10f, "", 0).StartsWith("배고픔 0"), "N8c. hunger 0 with nothing else found (also when no drop was seen)");
        DownCause();
    }

    // ------------------------------------------------------------------ 쓰러진 원인 (2026-11-11)

    // Live play 2026-11-11 (world ece09945, Gemini; down-cause-investigation.md): down 2 — health 77, the AI had just
    // mined WallNaturalExplosiveBlock (-19,62), 0.4 s later 77 -> -14 with no enemy in view, written "보이는 적 없음, 원인
    // 모름". Down 3 — health 128, mined (5,48), 0.5 s later 128 -> 0 with three enemies 10+ tiles away that had not
    // noticed the AI, written "적 근처(마지막으로 본 적: AggressiveSlimeBlob 10.2 hp150, …)".
    static void DownCause()
    {
        const string Wall = "WallNaturalExplosiveBlock";
        // -- down 2
        var e2 = new HurtEvidence { MinedName = Wall, MinedAgo = 0.4f, MinedDist = 0.7f, Hunger = 42 };
        var h2 = AIDownCause.Classify(e2, 1605.2f, 91, 77, -14);
        var l2 = new List<HurtHit> { h2 };
        string s2 = AIDownCause.Sentence(l2, 1605.2f, "", 42);
        var by2 = AIDownCause.By(l2, 1605.2f);
        Program.Check(h2.Kind == "explosion" && h2.Name == Wall && h2.Src == "mined", $"DC1a. live down 2: the drop is the explosion of the wall just mined ({h2.Kind}:{h2.Name} {h2.Src})");
        Program.Check(s2.StartsWith("폭발: 방금 내가 캔 폭발성 벽 " + Wall) && s2.Contains("한 번에 피해 91(체력 77 → 0)") && s2.EndsWith("보이는 적 없음") && !s2.Contains("원인 모름") && !s2.Contains(";"),
            $"DC1b. its sentence: the explosion, one hit of 91 from 77, no enemy in view, no ';' ('{s2}')");
        Program.Check(by2.Count == 1 && by2[0].Kind == "explosion" && by2[0].Name == Wall && by2[0].Dmg == 91 && by2[0].N == 1 && AIDownCause.FirstName(by2) == Wall && AIDownCause.Enemies(by2).Count == 0,
            "DC1c. its causes: one explosion of 91; the run's down_by is the wall; no enemy counted");
        // -- down 3: enemies in view, far and not targeting the AI (no foe within reach in the evidence)
        const string Seen3 = "AggressiveSlimeBlob 10.2 hp150, MushroomEnemy 10.7 hp105, MushroomEnemy 11.3 hp105";
        var e3 = new HurtEvidence { MinedName = Wall, MinedAgo = 0.5f, MinedDist = 0.8f, Hunger = 63 };
        var h3 = AIDownCause.Classify(e3, 1682.8f, 128, 128, 0);
        var l3 = new List<HurtHit> { h3 };
        string s3 = AIDownCause.Sentence(l3, 1682.8f, Seen3, 63);
        Program.Check(h3.Kind == "explosion" && s3.StartsWith("폭발: 방금 내가 캔 폭발성 벽") && s3.Contains("한 번에 피해 128(체력 128 → 0)")
            && s3.Contains("쓰러질 때 보이던 적(원인이라는 뜻 아님): " + Seen3) && !s3.Contains("적 근처") && !s3.Contains("마지막으로 본 적"),
            $"DC2a. live down 3: the explosion is the cause; the enemies 10 tiles away are only 'in view' ('{s3}')");
        Program.Check(AIDownCause.Enemies(AIDownCause.By(l3, 1682.8f)).Count == 0 && !AIDownCause.EnemyMayOwn(h3) && s3.Length > 90,
            "DC2b. no enemy kind is counted for this down, nor remembered as 'can do 128 in one hit'; the sentence is longer than the old 90-character cut");
        // the same drop with an enemy next to the AI that targets it: the wall just mined, because 128 is far above that
        // enemy's usual 25 (검수 1-1 changed this check: the wall no longer comes before such an enemy whatever the drop —
        // a drop the enemy explains is the enemy's and the wall's mark waits for the blast; R1a-R1g below)
        var e3b = new HurtEvidence { MinedName = Wall, MinedAgo = 0.5f, MinedDist = 0.8f, FoeName = "MushroomEnemy", FoeDist = 1.2f, FoeUsual = 25f, FoeUsualN = 2 };
        Program.Check(AIDownCause.Classify(e3b, 1f, 128, 128, 0).Kind == "explosion", "DC2c. a wall just mined comes before an enemy within reach when the drop is too large for that enemy");
        // -- the window and the reach of an explosion
        Program.Check(AIDownCause.Classify(new HurtEvidence { MinedName = Wall, MinedAgo = 3f, MinedDist = 1f }, 1f, 10, 50, 40).Kind == "unknown"
            && AIDownCause.Classify(new HurtEvidence { MinedName = Wall, MinedAgo = 0.5f, MinedDist = 5f }, 1f, 10, 50, 40).Kind == "unknown"
            && AIDownCause.Classify(new HurtEvidence { MinedName = Wall, MinedAgo = 2.5f, MinedDist = 4f }, 1f, 10, 50, 40).Kind == "explosion",
            "DC3a. a wall mined more than 2.5 s ago or more than 4 tiles away explains no drop; at 2.5 s and 4 tiles it does");
        var hg = AIDownCause.Classify(new HurtEvidence { GoneName = Wall, GoneAgo = 0.3f, GoneDist = 1.8f }, 1f, 91, 93, 2);
        var hb = AIDownCause.Classify(new HurtEvidence { BlastName = "Bomb", BlastDist = 2f }, 1f, 50, 80, 30);
        Program.Check(hg.Kind == "explosion" && hg.Src == "wall_gone" && AIDownCause.Sentence(new List<HurtHit> { hg }, 1f, "", 50).StartsWith("폭발: 가까이 있던 폭발성 벽 " + Wall + " 1.8칸이(가) 터짐")
            && hb.Kind == "explosion" && hb.Src == "explosion_near" && hb.Name == "Bomb" && AIDownCause.Sentence(new List<HurtHit> { hb }, 1f, "", 50).StartsWith("폭발: 가까운 폭발 Bomb 2.0칸"),
            "DC3b. an explosive wall that vanished near the AI and an explosion entity near are explosions too");
        // live down 1: 93 -> 2 at the blast, 2 -> 0 on the next frame with nothing new around
        var l1 = new List<HurtHit> { hg };
        var h1b = AIDownCause.Follow(hg, AIDownCause.Classify(new HurtEvidence(), 1.02f, 2, 2, 0));
        l1.Add(h1b);
        string s1 = AIDownCause.Sentence(l1, 1.02f, "", 50);
        var by1 = AIDownCause.By(l1, 1.02f);
        Program.Check(h1b.Kind == "explosion" && h1b.Name == Wall && by1.Count == 1 && by1[0].Dmg == 93 && by1[0].N == 2 && s1.StartsWith("폭발: 가까이 있던 폭발성 벽 " + Wall) && s1.Contains("마지막 피해 2(체력 2 → 0)") && s1.Contains(Wall + " 93(2번)") && !s1.Contains("원인 모름"),
            $"DC3c. live down 1 as it would read: the last 2 is the same blast still landing, 93 in all on the wall ('{s1}')");
        var late = AIDownCause.Follow(hg, AIDownCause.Classify(new HurtEvidence(), 2.5f, 2, 2, 0));
        var known = AIDownCause.Follow(hg, AIDownCause.Classify(new HurtEvidence { FoeName = "Caveling", FoeDist = 1f }, 1.02f, 2, 2, 0));
        Program.Check(late.Kind == "unknown" && known.Kind == "enemy" && AIDownCause.Follow(null, AIDownCause.Classify(new HurtEvidence(), 1f, 2, 2, 0)).Kind == "unknown",
            "DC3d. only an unexplained drop within 1 s of an explained one follows it; a later one stays unknown, an explained one keeps its own cause");
        // -- enemies
        var ef = new HurtEvidence { FoeName = "CavelingBrute", FoeDist = 1.2f };
        var hf = AIDownCause.Classify(ef, 5f, 40, 40, 0);
        string sf = AIDownCause.Sentence(new List<HurtHit> { hf }, 5f, "Caveling 0.9 hp50, CavelingBrute 1.2 hp300", 80);
        Program.Check(hf.Kind == "enemy" && hf.Name == "CavelingBrute" && sf.StartsWith("적 CavelingBrute의 공격(나를 노림, 1.2칸)") && AIDownCause.Enemies(AIDownCause.By(new List<HurtHit> { hf }, 5f)).Count == 1 && AIDownCause.EnemyMayOwn(hf),
            $"DC4a. two kinds next to the AI: the one that targets it within reach is the cause, not the nearer one ('{sf}')");
        var hs = AIDownCause.Classify(new HurtEvidence { Hunger = 80 }, 5f, 30, 30, 0);
        string ss = AIDownCause.Sentence(new List<HurtHit> { hs }, 5f, "Goat 9.6 hp60", 80);
        Program.Check(hs.Kind == "unknown" && ss.StartsWith("원인 모름") && ss.Contains("쓰러질 때 보이던 적") && AIDownCause.Enemies(AIDownCause.By(new List<HurtHit> { hs }, 5f)).Count == 0 && AIDownCause.FirstName(AIDownCause.By(new List<HurtHit> { hs }, 5f)) == "원인 모름",
            $"DC4b. an enemy in view that did not hit (the 9.6-tile Goat of b39 grok e:68): unknown, the enemy only seen ('{ss}')");
        Program.Check(AIDownCause.Classify(new HurtEvidence { FoeName = "Caveling", FoeDist = 3f }, 5f, 5, 9, 4).Kind == "unknown", "DC4c. a targeting enemy beyond 2.5 tiles is not within reach");
        var er = new HurtEvidence { RangedName = "CavelingShaman", RangedDist = 6f }; er.Shots.Add("9201 1.2칸");
        var hr = AIDownCause.Classify(er, 5f, 11, 15, 4);
        Program.Check(hr.Kind == "enemy" && hr.Name == "CavelingShaman" && hr.Src == "ranged_shot" && AIDownCause.Classify(new HurtEvidence { RangedName = "CavelingShaman", RangedDist = 6f }, 5f, 11, 15, 4).Kind == "unknown",
            "DC4d. a ranged enemy that targets the AI with its shot near is the cause; without a shot near it is not");
        var ep = new HurtEvidence(); ep.Shots.Add("9201 1.2칸");
        Program.Check(AIDownCause.Classify(ep, 5f, 11, 15, 4).Kind == "projectile" && AIDownCause.Classify(ep, 5f, 11, 15, 4).Name == "9201" && AIDownCause.Classify(new HurtEvidence { ReadFailed = true }, 5f, 1, 2, 1).Src == "read_failed",
            "DC4e. a projectile near with no one seen shooting: the projectile; a failed read is unknown and says the read failed");
        // -- a down sums the hits of the last 12 s: the last hit's cause first, then by damage
        var poisoned = new HurtEvidence(); poisoned.Dots.Add("Poisoned(값 5)");
        var seq = new List<HurtHit>
        {
            AIDownCause.Classify(new HurtEvidence { FoeName = "Caveling", FoeDist = 1f }, 80f, 99, 200, 101),      // 20 s before: outside
            AIDownCause.Classify(new HurtEvidence { FoeName = "Caveling", FoeDist = 1f }, 91f, 20, 100, 80),
            AIDownCause.Classify(poisoned, 92f, 3, 80, 77),
            AIDownCause.Classify(new HurtEvidence { FoeName = "Caveling", FoeDist = 1.1f }, 93f, 20, 77, 57),
            AIDownCause.Classify(new HurtEvidence { MinedName = Wall, MinedAgo = 0.4f, MinedDist = 1f }, 100f, 57, 57, 0),
        };
        var byq = AIDownCause.By(seq, 100f);
        string sq = AIDownCause.Sentence(seq, 100f, "Caveling 1.1 hp40", 70);
        Program.Check(byq.Count == 3 && byq[0].Kind == "explosion" && byq[0].Dmg == 57 && byq[1].Kind == "enemy" && byq[1].Name == "Caveling" && byq[1].Dmg == 40 && byq[1].N == 2 && byq[2].Kind == "dot" && byq[2].Dmg == 3,
            "DC5a. the causes: the last hit's first (explosion 57), then Caveling 40 in 2 hits, then the condition 3; the hit 20 s before is out");
        Program.Check(sq.StartsWith("폭발:") && sq.Contains("마지막 피해 57(체력 57 → 0)") && sq.Contains("최근 9초 동안 받은 피해") && sq.Contains("Caveling 40(2번)") && sq.Contains("지속 피해 상태 Poisoned 3(1번)") && !sq.Contains("99"),
            $"DC5b. the sentence says the last hit and the sum before it ('{sq}')");
        Program.Check(AIDownCause.Enemies(byq).Count == 1 && AIDownCause.Enemies(byq)[0] == "Caveling", "DC5c. the enemy that did hit within the 12 s is counted for this down");
        // the last hit's cause leads even when an earlier cause took more (되돌려 보기: sorting by damage alone passed DC5a)
        var small = new List<HurtHit>
        {
            AIDownCause.Classify(new HurtEvidence { GoneName = Wall, GoneAgo = 0.2f, GoneDist = 2f }, 90f, 91, 100, 9),
            AIDownCause.Classify(new HurtEvidence { FoeName = "Caveling", FoeDist = 1f }, 95f, 9, 9, 0),
        };
        var bys = AIDownCause.By(small, 95f);
        string sms = AIDownCause.Sentence(small, 95f, "Caveling 1.0 hp40", 70);
        Program.Check(bys.Count == 2 && bys[0].Kind == "enemy" && bys[0].Name == "Caveling" && bys[0].Dmg == 9 && bys[1].Kind == "explosion" && bys[1].Dmg == 91 && AIDownCause.FirstName(bys) == "Caveling"
            && sms.StartsWith("적 Caveling의 공격") && sms.Contains("마지막 피해 9(체력 9 → 0)") && sms.Contains(Wall + " 91(1번)"),
            $"DC5e. the last hit's cause is first though the blast before it took more; the sentence says both ('{sms}')");
        var none = AIDownCause.By(new List<HurtHit>(), 5f);
        Program.Check(none.Count == 1 && none[0].Kind == "unknown" && none[0].Name == "원인 모름" && AIDownCause.Sentence(null, 5f, "", 50).StartsWith("원인 모름(체력이 준 순간을 보지 못함)"),
            "DC5d. a down with no drop on record: one unknown cause (never empty), said so");
        // -- the record's d.by and the deaths.log line read back
        string js = AIDownCause.ByJson(byq, ExpJson.S);
        Program.Check(js.StartsWith("[{\"kind\":\"explosion\",\"name\":\"" + Wall + "\",\"dmg\":57,\"n\":1,\"src\":\"mined\"},{\"kind\":\"enemy\",\"name\":\"Caveling\",\"dmg\":40,\"n\":2,\"src\":\"targets_me\"}") && ExpJson.Parse(js) != null,
            $"DC6a. d.by: kind, name, dmg, n, src per cause ({js})");
        string line = $"2026-11-11 23:24:04 DOWN #3 at (5.8,48.0) hunger 63; health [1s ago 128]; {AIDownCause.ByLog(byq)}; cause: {sq}; running skill: 파들어가기 x; goal: gather CopperOre; last choices: [a | b]";
        Program.Check(AIDownCause.ReportLine(line) == $"2026-11-11 23:24:04 (5.8,48.0) {sq}" && AIDownCause.LineEnemies(line).Count == 1 && AIDownCause.LineEnemies(line)[0] == "Caveling",
            "DC6b. the new deaths.log line: recent_downs carries the whole cause; the down counts for the enemy among its causes only");
        string line2 = $"2026-11-11 23:22:47 DOWN #2 at (-19.0,61.3) hunger 42; health [1s ago 77]; {AIDownCause.ByLog(by2)}; cause: {s2}; running skill: 없음; goal: x; last choices: []";
        Program.Check(AIDownCause.LineEnemies(line2).Count == 0 && AIDownCause.ReportLine(line2).EndsWith(s2), "DC6c. an explosion's line counts for no enemy kind");
        // the old lines (before 2026-11-11) read as before, without the cut
        const string Old3 = "2026-11-11 23:24:04 DOWN #3 at (5.8,48.0) hunger 63; health [12s ago 128, 1s ago 128]; cause: 적 근처(마지막으로 본 적: AggressiveSlimeBlob 10.2 hp150, MushroomEnemy 10.7 hp105, MushroomEnemy 11.3 hp105); running skill: 파들어가기 dig; goal: gather CopperOre 25; last choices: [x]";
        const string OldDot = "2026-11-05 10:00:00 DOWN #1 at (1.0,2.0) hunger 50; health [1s ago 4]; cause: 보이는 적 없음; 체력이 줄 때 지속 피해 상태 Poisoned(값 5); running skill: 없음; goal: x; last choices: []";
        Program.Check(AIDownCause.LineEnemies(Old3).Count == 1 && AIDownCause.LineEnemies(Old3)[0] == "AggressiveSlimeBlob"
            && AIDownCause.ReportLine(Old3) == "2026-11-11 23:24:04 (5.8,48.0) 적 근처(마지막으로 본 적: AggressiveSlimeBlob 10.2 hp150, MushroomEnemy 10.7 hp105, MushroomEnemy 11.3 hp105)",
            "DC6d. an old line: counted for the first enemy last seen as before; its cause is no longer cut at 90 characters (it ended '…MushroomEnemy 11')");
        Program.Check(AIDownCause.ReportLine(OldDot) == "2026-11-05 10:00:00 (1.0,2.0) 보이는 적 없음; 체력이 줄 때 지속 피해 상태 Poisoned(값 5)" && AIDownCause.ReportLine("not a down line") == null
            && AIDownCause.ReportLine("2026-11-05 10:00:00 DOWN #1 at (1.0,2.0) hunger 5; cause: " + new string('가', 400) + "; running skill: x").Length < 300,
            "DC6e. an old line whose cause has a ';': what was found is kept (it was cut at '보이는 적 없음'); other lines are skipped; a runaway cause is capped");
        DownCauseReview1();
    }

    // 쓰러진 원인 독립 검수 1 (2026-11-12, downcause-review-1.md): the points it found, and the game-side lines its
    // revert runs found no test for (the mark used once, the taken-damage and one-hit conditions, the ';').
    static void DownCauseReview1()
    {
        const string Wall = "WallNaturalExplosiveBlock";
        HurtEvidence Foe(float usual = 0f, int n = 0) => new HurtEvidence { FoeName = "MushroomEnemy", FoeDist = 1.2f, FoeUsual = usual, FoeUsualN = n };
        // -- 1. the wall's mark is not spent on an enemy's hit or a condition's tick before the blast
        var hits = new List<HurtHit>(); var marks = new List<BlastMark>();
        AIDownCause.Mark(marks, 5, 48, Wall, 100f, true);
        var a = AIDownCause.Note(hits, marks, Foe(25f, 3), 5.8f, 48f, 100.2f, 24, 128, 104);
        Program.Check(a.Kind == "enemy" && a.Name == "MushroomEnemy" && !marks[0].Used,
            $"R1a. 0.2 s after the wall broke an enemy within reach hits for its usual 24: the enemy's hit, the wall's mark kept ({a.Kind}:{a.Name}, used {marks[0].Used})");
        var b = AIDownCause.Note(hits, marks, Foe(25f, 3), 5.8f, 48f, 100.5f, 104, 104, 0);
        Program.Check(b.Kind == "explosion" && b.Name == Wall && b.Src == "mined" && marks[0].Used,
            $"R1b. then the blast (104, the enemy still there, its usual hit 25): the explosion takes the mark ({b.Kind}:{b.Name} {b.Src})");
        var byab = AIDownCause.By(hits, 100.5f);
        Program.Check(byab[0].Kind == "explosion" && byab[0].Dmg == 104 && byab[1].Kind == "enemy" && byab[1].Dmg == 24 && !AIDownCause.EnemyMayOwn(b) && !AIDownCause.TakenMayCredit(b) && AIDownCause.TakenMayCredit(a),
            "R1c. the down: the explosion first, the enemy's 24 after it; the blast is neither that kind's one hit nor in its taken average, its own hit is");
        Program.Check(!AIDownCause.TooBigForFoe(50, 25f, 3) && AIDownCause.TooBigForFoe(51, 25f, 3) && !AIDownCause.TooBigForFoe(11, 5f, 2) && AIDownCause.TooBigForFoe(20, 5f, 2) && !AIDownCause.TooBigForFoe(500, 0f, 0) && !AIDownCause.TooBigForFoe(500, 25f, 0),
            "R1d. too big for an enemy: more than twice its usual hit and at least 15 over it; never without a learned hit");
        var hn = new List<HurtHit>(); var mn = new List<BlastMark>();
        AIDownCause.Mark(mn, 5, 48, Wall, 100f, true);
        var n1 = AIDownCause.Note(hn, mn, Foe(), 5.8f, 48f, 100.5f, 104, 104, 0);
        Program.Check(n1.Kind == "enemy" && !mn[0].Used, "R1e. an enemy within reach whose hit is not learned yet: the drop is its, however large (nothing to compare with) — the known limit of this rule");
        var hd = new List<HurtHit>(); var md = new List<BlastMark>();
        AIDownCause.Mark(md, 5, 48, Wall, 100f, true);
        var dot = new HurtEvidence { DotValue = 5f }; dot.Dots.Add("Poisoned(값 5)");
        var d1 = AIDownCause.Note(hd, md, dot, 5.8f, 48f, 100.2f, 5, 96, 91);
        var dot2 = new HurtEvidence { DotValue = 5f }; dot2.Dots.Add("Poisoned(값 5)");
        var d2 = AIDownCause.Note(hd, md, dot2, 5.8f, 48f, 100.5f, 91, 91, 0);
        Program.Check(d1.Kind == "dot" && d2.Kind == "explosion" && d2.Src == "mined" && md[0].Used && !AIDownCause.TooBigForDot(15, 5f) && AIDownCause.TooBigForDot(16, 5f) && !AIDownCause.TooBigForDot(30, 10f) && AIDownCause.TooBigForDot(31, 10f),
            "R1f. a condition's tick of 5 keeps the mark, the 91 after it is the blast; too big for a condition: over max(15, 3 x its value)");
        var vanished = new HurtEvidence { GoneName = Wall, GoneAgo = 0.2f, GoneDist = 1f, FoeName = "MushroomEnemy", FoeDist = 1f, FoeUsual = 25f, FoeUsualN = 2 };
        Program.Check(AIDownCause.Classify(vanished, 1f, 20, 100, 80).Kind == "enemy" && AIDownCause.Classify(vanished, 1f, 91, 100, 9).Kind == "explosion", "R1g. the same for a wall that vanished near the AI");
        // -- one mark explains one drop (the review's revert of 'Used = true' passed every test)
        var ho = new List<HurtHit>(); var mo = new List<BlastMark>();
        AIDownCause.Mark(mo, 0, 0, Wall, 10f, true);
        var o1 = AIDownCause.Note(ho, mo, new HurtEvidence(), 0.5f, 0f, 10.4f, 91, 128, 37);
        var o2 = AIDownCause.Note(ho, mo, new HurtEvidence(), 0.5f, 0f, 11.9f, 30, 37, 7);   // 1.5 s later: past the follow second, inside the blast window
        Program.Check(o1.Kind == "explosion" && mo[0].Used && o2.Kind == "unknown" && !o2.Followed, $"R2a. the mark is used once: a second unexplained drop 1.5 s later is not the same wall's ({o2.Kind})");
        AIDownCause.Mark(mo, 3, 0, Wall, 12f, false);
        Program.Check(AIDownCause.Note(ho, mo, new HurtEvidence(), 0.5f, 0f, 12.1f, 7, 7, 0).Src == "wall_gone" && mo.Count == 2 && mo[1].Used, "R2b. another wall that goes has its own mark (a chain)");
        // the pick: within 2.5 s and 4 tiles, a mined mark before a nearer vanished one, a used or late or far one never
        var mp = new List<BlastMark>();
        AIDownCause.Mark(mp, 0, 1, "Near", 10f, false); AIDownCause.Mark(mp, 3, 0, "Mined", 10f, true);
        Program.Check(AIDownCause.Pick(mp, 0f, 0f, 10.5f).Name == "Mined" && AIDownCause.Pick(mp, 0f, 0f, 12.6f) == null && AIDownCause.Pick(mp, 9f, 0f, 10.5f) == null, "R2c. pick: the mined wall before a nearer vanished one; none past 2.5 s or beyond 4 tiles");
        mp[1].Used = true;
        var again = AIDownCause.Mark(mp, 0, 1, "Near", 10.3f, true);
        Program.Check(AIDownCause.Pick(mp, 0f, 0f, 10.5f).Name == "Near" && again == mp[0] && mp[0].Mined && mp.Count == 2 && AIDownCause.Marked(mp, 0, 1, 10.5f) && !AIDownCause.Marked(mp, 0, 1, 16f) && !AIDownCause.Marked(mp, 7, 7, 10.5f),
            "R2d. a used mark is passed over; a tile marked again within 5 s is the same mark (mined once it was mined)");
        // -- 3. the follow second is counted from the last drop read at its own frame
        var hc = new List<HurtHit>(); var mc = new List<BlastMark>();
        AIDownCause.Mark(mc, 0, 0, Wall, 20f, true);
        var c0 = AIDownCause.Note(hc, mc, new HurtEvidence(), 0.5f, 0f, 20.4f, 91, 128, 37);
        var c1 = AIDownCause.Note(hc, mc, new HurtEvidence(), 0.5f, 0f, 21.2f, 3, 37, 34);   // 0.8 s after the blast: follows
        var c2 = AIDownCause.Note(hc, mc, new HurtEvidence(), 0.5f, 0f, 22.0f, 3, 34, 31);   // 0.8 s after c1, 1.6 s after the blast
        var c3 = AIDownCause.Note(hc, mc, new HurtEvidence(), 0.5f, 0f, 22.3f, 3, 31, 28);   // 0.3 s after c2 (read, unknown)
        Program.Check(c0.Kind == "explosion" && !c0.Followed && c1.Kind == "explosion" && c1.Followed && c2.Kind == "unknown" && !c2.Followed && c3.Kind == "unknown" && AIDownCause.LastRead(hc) == c3,
            $"R3a. unexplained drops 0.8 s apart after one blast (an acid floor): only the one within 1 s of the blast follows it ({c1.Kind}, {c2.Kind}, {c3.Kind})");
        var byc = AIDownCause.By(hc, 22.3f);
        Program.Check(byc[0].Kind == "unknown" && byc[0].Dmg == 6 && byc[1].Kind == "explosion" && byc[1].Dmg == 94, "R3b. the down sums them apart: unknown 6 (the last), the explosion 94");
        // -- 2. a down nothing explains, one enemy kind within reach
        var unk = new List<HurtHit> { AIDownCause.Classify(new HurtEvidence(), 5f, 40, 40, 0) };
        var byu = AIDownCause.By(unk, 5f);
        string near = AIDownCause.NearFoe(byu, new List<string> { "CavelingBrute", "CavelingBrute" });
        Program.Check(near == "CavelingBrute" && AIDownCause.NearFoe(byu, new List<string> { "CavelingBrute", "Caveling" }) == "" && AIDownCause.NearFoe(byu, new List<string>()) == "" && AIDownCause.NearFoe(byab, new List<string> { "CavelingBrute" }) == ""
            && AIDownCause.NearFoe(AIDownCause.By(new List<HurtHit>(), 5f), new List<string> { "Goat" }) == "Goat",
            "R4a. the near enemy: every cause unknown and one kind only within reach; not with two kinds, none, or a known cause");
        string su = AIDownCause.Sentence(unk, 5f, "CavelingBrute 1.2 hp300, Goat 9.6 hp60", 80, "CavelingBrute 1.2칸");
        Program.Check(su.StartsWith("원인 모름") && su.Contains(" / 가까이 있던 적(때렸는지는 모름): CavelingBrute 1.2칸 / 쓰러질 때 보이던 적(원인이라는 뜻 아님): CavelingBrute 1.2 hp300, Goat 9.6 hp60") && AIDownCause.FirstName(byu) == "원인 모름" && AIDownCause.Enemies(byu).Count == 0,
            $"R4b. its sentence names that enemy apart from the cause and from the enemies seen; the cause (d.by, down_by) stays unknown ('{su}')");
        string lu = $"2026-11-12 00:10:00 DOWN #4 at (1.0,2.0) hunger 80; health [1s ago 40]; {AIDownCause.ByLog(byu, "CavelingBrute")}; cause: {su}; running skill: 없음; goal: x; last choices: []";
        string lx = $"2026-11-12 00:11:00 DOWN #5 at (1.0,2.0) hunger 80; health [1s ago 40]; {AIDownCause.ByLog(byu)}; cause: 원인 모름; running skill: 없음; goal: x; last choices: []";
        Program.Check(lu.Contains("; by: [unknown:원인_모름 40x1]; near: CavelingBrute; cause: ") && AIDownCause.LineEnemies(lu).Count == 1 && AIDownCause.LineEnemies(lu)[0] == "CavelingBrute" && AIDownCause.LineEnemies(lx).Count == 0 && AIDownCause.ReportLine(lu).EndsWith(su),
            "R4c. the deaths.log line carries 'near: X': the down counts for X; an unknown down with no one within reach counts for none");
        // -- the sentence never has a ';' (the deaths.log line splits on it), whatever comes in
        string semi = AIDownCause.Sentence(unk, 5f, "A 1.0 hp5; B 2.0 hp6", 80, "A; 1.0칸");
        Program.Check(!semi.Contains(";") && !AIDownCause.Sentence(null, 5f, "A 1.0 hp5; B", 0, "A;").Contains(";"), $"R5. no ';' in the sentence even when one comes in with the enemies ('{semi}')");
        // -- the game-side lines (AICombat.cs, AIMineSkill.cs: not compiled here) are held by their text
        string scripts = System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string combat = System.IO.File.ReadAllText(System.IO.Path.Combine(scripts, "AICombat.cs")), mine = System.IO.File.ReadAllText(System.IO.Path.Combine(scripts, "AIMineSkill.cs"));
        Program.Check(combat.Contains("if (lost > 0 && h.health > 0 && AIDownCause.TakenMayCredit(hit))"), "R6a. AIVitals: the taken-damage average takes a drop only when AIDownCause.TakenMayCredit says so");
        Program.Check(combat.Contains("if (_prevHp > 0 && h.health <= 0 && AIDownCause.EnemyMayOwn(hit))"), "R6b. AIVitals: the one-hit memory takes a down only when AIDownCause.EnemyMayOwn says so");
        Program.Check(combat.Contains("var ev = Evidence(server, player, pos, now, o, hunger);") && combat.Contains("AIDownCause.Note(S._hits, S._blasts, ev, ") /* 아군 화살 오인 2026-11-12: ev also goes to the probe */ && !combat.Contains(".Used = true") && combat.Contains("AIDownCause.Mark(S._blasts, tile.x, tile.y, wallObj.ToString(), now, true)"),
            "R6c. AIVitals: every drop goes through AIDownCause.Note (the mark's pick and its one use are there, not in the game-side code)");
        Program.Check(mine.Contains("if (_phase == Phase.Swing) AIVitals.NoteMined(server, _target, _wallObj, now);") && mine.Split(new[] { "AIVitals.NoteMined(" }, StringSplitOptions.None).Length == 2,
            "R6d. MineSkill: a wall is 'mined by this AI' only when it went during its own swings");
        Program.Check(combat.Contains("_explosiveTileset[tileset] = (n, read ? float.MaxValue : now + ExplosiveRetry);") && combat.Contains("if (!S._evidenceErr) { S._evidenceErr = true;"),
            "R6e. AIVitals: a failed wall-data read is not kept for good; the evidence error is logged once per character");
    }
}
