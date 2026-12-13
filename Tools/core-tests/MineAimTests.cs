// MAIM: 허공 곡괭이질 (실플레이 2026-11-23, Player.log L2819~L4281 · L4515~L5270 · L6850~L7999; work/2026-11/2026-11-23-mine-aim-impl.md).
// Claude stood at (11.75,-36.86) on the stand (12,-37) of the wall (12,-38) — 0.14 north of the centre, the wall to the south —
// and swung 17.6 s (the dig's own mine before it 30 s) with tileHp -1→-1; the only damaged tile near was its own ground cell
// (12,-37). 1: every mining swing aims along the facing (Core/AIMineAim.cs: the game's hit is then 0.95 ahead, not 0.6) and the
// step back while swinging starts at 0.35. 2: the no-progress step of the gather script left out 'dig:12,-38' and the same look
// took 'mine:12,-38'; a stall now leaves out the cell, whatever the key's prefix.
using System;
using System.Collections.Generic;

public static class MineAimTests
{
    public static void Run()
    {
        Model();
        FourWays();
        Wiring();
        CellScene();
        CellReverse();
        CellGroup();
        CellKeys();
    }

    // the live position: the 0.6 point rounds to the stand (the defect), the aimed 0.95 point to the wall
    static void Model()
    {
        var plain = AIMineAim.HitCell(11.75f, -36.86f, 0f, -1f, false);
        var aimed = AIMineAim.HitCell(11.75f, -36.86f, 0f, -1f, true);
        Program.Check(plain == (12, -37), $"MAIM model: the live swing without aim from (11.75,-36.86) facing south hits the own cell (12,-37) — the defect ({plain})");
        Program.Check(aimed == (12, -38) && AIMineAim.HitsTarget(11.75f, -36.86f, 12, -37, 12, -38), $"MAIM model: the same swing aimed hits the wall (12,-38) ({aimed})");
        // the other two live stalls of the same log (L4515~L5270 t=272–300 (26,-36) from (25.79,-34.90); L6850~L7999 t=341–378
        // (62,-43) from (61.77,-41.88)): also a south wall, also behind the stand's centre — aimed both hit the wall
        Program.Check(AIMineAim.HitsTarget(25.79f, -34.90f, 26, -35, 26, -36) && AIMineAim.HitsTarget(61.77f, -41.88f, 62, -42, 62, -43) && AIMineAim.HitCell(61.77f, -41.88f, 0f, -1f, false) == (62, -42),
            "MAIM model: the log's other stalls ((26,-36) from (25.79,-34.90), (62,-43) from (61.77,-41.88)) hit the wall aimed; the latter without aim its own cell");
        // 검수 사소 1: the rounding into the own cell is no sure miss — Gemini's west wall (-15,-19) from (-13.72,-19.00) (stand
        // (-14,-19), 0.28 back) took health in the live run although its 0.6 point rounds to the stand; aimed it is in the wall cell
        Program.Check(AIMineAim.HitCell(-13.72f, -19.00f, -1f, 0f, false) == (-14, -19) && AIMineAim.HitsTarget(-13.72f, -19.00f, -14, -19, -15, -19),
            "MAIM model: Gemini's live west hit from 0.28 back — the 0.6 point in the own cell, yet health was taken (the own-cell rounding is a risk, not a sure miss); aimed: the wall cell");
        Program.Check(AIMineAim.AimReach == 0.95f && AIMineAim.FaceReach == 0.6f && AIMineAim.Arrive <= AIMineAim.StepBack && AIMineAim.AimReach - AIMineAim.StepBack >= 0.6f - 1e-4f,
            "MAIM model: the game's 0.95 / 0.6 reaches; the arrival radius is inside the step back, which keeps the aimed point ≥ 0.6 ahead of the stand's centre (0.1 short of the rounding edge)");
        Program.Check(!AIMineAim.NeedStepBack(12.2f, -36.75f, 12, -37) && AIMineAim.NeedStepBack(12f, -36.6f, 12, -37) && !AIMineAim.NeedStepBack(12f, -36.66f, 12, -37),
            "MAIM model: the step back starts past 0.35 (0.32 no, 0.4 yes; before: 0.45)");
    }

    // every place the body may swing from — within the step back radius of the stand, in the four directions — hits the target
    // with the aim; without it the 0.6 point of a part of the arrival radius rounds into the own cell. That is a risk, not a
    // sure miss: the live misses were south walls, and Gemini took health off a west wall from such a place (the floor hit
    // also needs :5994 flag6); the aim takes the point out of the own cell in all four
    static void FourWays()
    {
        var dirs = new[] { (0, -1, "south"), (0, 1, "north"), (1, 0, "east"), (-1, 0, "west") };
        foreach (var (dx, dy, name) in dirs)
        {
            int sx = 12, sy = -37, tx = sx + dx, ty = sy + dy;
            int n = 0, miss = 0, plainOwn = 0; string firstMiss = "";
            for (float ox = -AIMineAim.StepBack; ox <= AIMineAim.StepBack + 1e-4f; ox += 0.025f)
                for (float oy = -AIMineAim.StepBack; oy <= AIMineAim.StepBack + 1e-4f; oy += 0.025f)
                {
                    if (ox * ox + oy * oy > AIMineAim.StepBack * AIMineAim.StepBack + 1e-6f) continue;
                    float px = sx + ox, py = sy + oy; n++;
                    if (!AIMineAim.HitsTarget(px, py, sx, sy, tx, ty)) { miss++; if (firstMiss == "") firstMiss = $"({px:F3},{py:F3})"; }
                    if (ox * ox + oy * oy <= AIMineAim.Arrive * AIMineAim.Arrive && AIMineAim.HitCell(px, py, dx, dy, false) == (sx, sy)) plainOwn++;
                }
            Program.Check(n > 300 && miss == 0, $"MAIM four ways {name}: all {n} places within {AIMineAim.StepBack} of the stand hit the target aimed (misses {miss} {firstMiss})");
            Program.Check(plainOwn > 0, $"MAIM four ways {name}: without the aim the 0.6 point of {plainOwn} places inside the arrival radius rounds into the own cell (where a floor hit can take the swing; the aim removes it)");
        }
    }

    static void Wiring()
    {
        string m = BagTidyTests.Src("AIMineSkill.cs");
        Program.Check(m.Contains("return new BodyInput { move = move, face = face, slot = _slot, primary = handReady, aim = true };"),
            "MAIM wiring: the swing input aims (AIMineSkill Swing phase)");
        Program.Check(m.Contains("return new BodyInput { face = face, slot = _slot, primary = true, aim = true };"),
            "MAIM wiring: the first press (end of Equip) aims too");
        Program.Check(m.Contains("if (AIMineAim.NeedStepBack(pos.x, pos.z, _stand.x, _stand.y)) move = AIBody.DirTo(pos, (float2)_stand);") && !m.Contains("> 0.45f) move"),
            "MAIM wiring: the step back while swinging is AIMineAim.NeedStepBack (0.35), not the old 0.45");
        Program.Check(m.Contains("_walk.Start(server, player, _stand, AIMineAim.Arrive, now);"), "MAIM wiring: the arrival radius is AIMineAim.Arrive (0.3, as before)");
        // the aim is not lost on the way out: the parents return the child's input as it is, AIBody.Emit sends bi.aim
        string body = BagTidyTests.Src("AIBody.cs"), tun = BagTidyTests.Src("AITunnelSkill.cs"), gat = BagTidyTests.Src("AIGathering.cs");
        Program.Check(body.Contains("ci.wasAiming = bi.aim;") && body.Contains("ci.aimDirection = _lastFace;") && tun.Contains("try { bi = _child.Tick(server, player, now); }") && tun.Contains("return bi;")
            && gat.Contains("BodyInput input = _child.Tick(server, player, now);") && gat.Contains("if (_child.Status == SkillStatus.Running) return input;"),
            "MAIM wiring: the tunnel and the gather group pass the mine's input on; Emit sends wasAiming with the facing as the aim");
    }

    static GatherRow Dig(int x, int y, float d) => new GatherRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Progress = true, HasPos = true, X = x, Y = y, Dist = d };
    static GatherRow Mine(int x, int y, float d) => new GatherRow { Kind = "mine", Key = $"mine:{x},{y}", ExKey = $"mine:{x},{y}", Progress = true, HasPos = true, X = x, Y = y, Dist = d };
    static GatherRow Ctl(string k) => new GatherRow { Kind = k, Key = k, ExKey = k };
    static GatherFacts F(float now, string running = "", bool objects = true)
        => new GatherFacts { Now = now, X = 11.75f, Y = -36.86f, Hp = 100, MaxHp = 100, Hunger = 65, RunningKey = running, StallObjects = objects, GoalCount = 5 };
    static string Took(GatherPick p, List<GatherRow> r) => p.Index >= 0 ? r[p.Index].Key : "-";

    // the live scene (#40 → #41): the dig to the ore (12,-38) stalls; the look that steps away sees 'mine:12,-38' (the body at its stand)
    static void CellScene()
    {
        var P = new GatherScriptParams();
        var rows = new List<GatherRow> { Dig(12, -38, 1.2f), Mine(16, -40, 6.5f), Ctl("continue"), Ctl("wait") };
        var s = new GatherScriptState(3860537959);
        var p0 = s.Decide(rows, F(200f), P);
        Program.Check(Took(p0, rows) == "dig:12,-38", $"MAIM cell scene: the dig to the ore is taken first ({p0.Rule} {Took(p0, rows)})");
        // the dig runs with no progress; from the stand the build also offers the standing mine of the same cell
        var rows2 = new List<GatherRow> { Dig(12, -38, 1.2f), Mine(12, -38, 1.2f), Mine(16, -40, 6.5f), Ctl("continue"), Ctl("wait") };
        GatherPick p = p0; float t = 202.5f;
        for (; t < 200f + P.StallSeconds + 10f; t += 2.5f)
        {
            p = s.Decide(rows2, F(t, "dig:12,-38"), P);
            if (p.Why != null && p.Why.Contains("자체 복구")) break;
        }
        Program.Check(p.Why != null && p.Why.Contains("자체 복구 1단계") && p.Why.Contains("'dig:12,-38'"), $"MAIM cell scene: the stall step comes ({t - 200f:F1} s): {p.Why}");
        Program.Check(Took(p, rows2) != "mine:12,-38" && Took(p, rows2) != "dig:12,-38", $"MAIM cell scene: the next pick is not the same cell under another prefix (was #41 mine:12,-38): took {Took(p, rows2)} ({p.Rule})");
        Program.Check(s.Excluded(GatherScriptState.CellKey(12, -38), t) && !s.Excluded(GatherScriptState.CellKey(16, -40), t) && !s.Excluded("mine:12,-38", t),
            "MAIM cell scene: the cell (12,-38) is left out (cell:12,-38), the other ore's is not; the mine key itself is not (the cell is)");
        var p2 = s.Decide(rows2, F(t + 5f), P);
        Program.Check(Took(p2, rows2) != "mine:12,-38" && Took(p2, rows2) != "dig:12,-38", $"MAIM cell scene: a later look still does not take it ({Took(p2, rows2)} {p2.Rule})");
        var p3 = s.Decide(rows2, F(t + P.StallExcludeSeconds + 1f), P);
        Program.Check(!s.Excluded(GatherScriptState.CellKey(12, -38), t + P.StallExcludeSeconds + 1f), $"MAIM cell scene: after StallExcludeSeconds the cell is free again ({Took(p3, rows2)} {p3.Rule})");
        Program.Check(s.ExcludedText(t + 1f).Contains("칸 (12,-38)") && !s.ExcludedText(t + 1f).Contains("cell:"), "MAIM cell scene: the leave-out is said in the excluded list (the cell in game words, no inner key): " + s.ExcludedText(t + 1f));

        // StallObjects off: as before — the mine of the same cell is taken
        var o = new GatherScriptState(3860537959);
        o.Decide(rows, F(200f, "", false), P);
        GatherPick q = null; float u = 202.5f;
        for (; u < 200f + P.StallSeconds + 10f; u += 2.5f)
        {
            q = o.Decide(rows2, F(u, "dig:12,-38", false), P);
            if (q.Why != null && q.Why.Contains("자체 복구")) break;
        }
        Program.Check(q != null && Took(q, rows2) == "mine:12,-38" && !o.Excluded(GatherScriptState.CellKey(12, -38), u),
            $"MAIM cell scene: with StallObjects off the step is as before (the live #41 pick mine:12,-38): took {Took(q, rows2)}");
    }

    // the reverse: a standing mine stalls — neither a dig to that cell nor the mine is taken again
    static void CellReverse()
    {
        var P = new GatherScriptParams();
        var rows = new List<GatherRow> { Mine(12, -38, 1.2f), Dig(12, -38, 1.3f), Dig(16, -40, 6.5f), Ctl("continue"), Ctl("wait") };
        var s = new GatherScriptState(7);
        var p0 = s.Decide(rows, F(300f), P);
        Program.Check(Took(p0, rows) == "mine:12,-38", $"MAIM cell reverse: the near mine is taken ({Took(p0, rows)})");
        GatherPick p = p0; float t = 302.5f;
        for (; t < 300f + P.StallSeconds + 10f; t += 2.5f)
        {
            p = s.Decide(rows, F(t, "mine:12,-38"), P);
            if (p.Why != null && p.Why.Contains("자체 복구")) break;
        }
        Program.Check(p.Why != null && p.Why.Contains("자체 복구") && Took(p, rows) == "dig:16,-40", $"MAIM cell reverse: after the mine's stall the dig to the same cell is not taken; the other ore's is: took {Took(p, rows)} ({p.Rule})");
    }

    // a gather group holding the stalled cell is left out with it (its members' cells), one without it is not
    static void CellGroup()
    {
        var P = new GatherScriptParams();
        var rows = new List<GatherRow> { Dig(12, -38, 1.2f), Ctl("continue"), Ctl("wait") };
        var s = new GatherScriptState(11);
        s.Decide(rows, F(400f), P);
        var withIt = new GatherRow { Kind = "gather_group", Key = "gather:mine:12,-38|mine:13,-38", ExKey = "group:CopperOre@12,-38", Progress = true, HasPos = true, X = 12, Y = -38, Dist = 1.2f, Group = 2 };
        var other = new GatherRow { Kind = "gather_group", Key = "gather:mine:16,-40|mine:17,-40", ExKey = "group:CopperOre@16,-40", Progress = true, HasPos = true, X = 16, Y = -40, Dist = 6.5f, Group = 2 };
        var rows2 = new List<GatherRow> { Dig(12, -38, 1.2f), withIt, other, Ctl("continue"), Ctl("wait") };
        GatherPick p = null; float t = 402.5f;
        for (; t < 400f + P.StallSeconds + 10f; t += 2.5f)
        {
            p = s.Decide(rows2, F(t, "dig:12,-38"), P);
            if (p.Why != null && p.Why.Contains("자체 복구")) break;
        }
        Program.Check(p != null && Took(p, rows2) == other.Key, $"MAIM cell group: the group holding (12,-38) is not taken; the other group is: took {Took(p, rows2)} ({p?.Rule})");
    }

    static void CellKeys()
    {
        string Cells(string k) => string.Join(" ", GatherScriptState.KeyCells(k));
        Program.Check(Cells("dig:12,-38") == "(12, -38)" && Cells("mine:12,-38") == "(12, -38)" && Cells("root:-13,-10") == "(-13, -10)" && Cells("goto:1,2") == "(1, 2)",
            "MAIM cell keys: dig / mine / root / goto name their cell");
        Program.Check(Cells("gather:mine:-37,7|mine:-37,8") == "(-37, 7) (-37, 8)" && Cells("group:CopperOre@12,-38") == "" && Cells("break:58970") == "" && Cells("exit:3,4") == "" && Cells("continue") == "" && Cells(null) == "",
            "MAIM cell keys: a group run key each member; a group ex key, a break, an exit, a control none");
        Program.Check(string.Join(" ", GatherScriptState.StallCells("gather:mine:-37,7|mine:-37,8", "group:CopperOre@-37,7", "mine:-37,8")) == "(-37, 8)",
            "MAIM cell keys: a stalled group leaves out the cell of the member worked on (as ObjectKeys)");
    }
}
