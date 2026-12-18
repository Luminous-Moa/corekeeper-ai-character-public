// RAIL: 레일 보호 조각 R (2026-11-15, work/2026-11/2026-11-14-기지범위LLM/design-s4.md 14장, 사용자 결정 3 + 사용자 사실
// 2026-11-15): a rail cell is the user's wherever it is. Core/AIRail (AnyRail on every layer, the value check, the refusal
// tag, the swing rules: which hand takes a rail, which cells a swing hits, the verdict), the blast judge's rail line
// (reach + 1), and the wiring in the Unity sources (read as text: AIBody.Emit's one press place, AIRailRead, the blast
// judge loop; no switch).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

public static class RailTests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static string Body(string src, string head, int len = 6000)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal);
        return i < 0 ? "" : src.Substring(i, Math.Min(len, src.Length - i));
    }

    public static void Run()
    {
        Core();
        Detonate();
        Swing();
        MineBlast();
        Wiring();
    }

    static void Core()
    {
        Program.Check(AIRail.TileRail == 73 && AIRail.RefuseTag == "rail", "R core: TileRail 73 (the game's TileType.rail), the refusal value 'rail'");
        Program.Check(AIRail.AnyRail(new List<int> { 73 }), "R core: a rail on top");
        Program.Check(AIRail.AnyRail(new List<int> { 0, 73, 34 }), "R core: a rail under another layer counts (every layer, not the top only)");
        Program.Check(!AIRail.AnyRail(new List<int> { 0, 34, 1 }) && !AIRail.AnyRail(new List<int>()) && !AIRail.AnyRail(null), "R core: no rail layer, no layers, null: no rail");
        // the value check (14.2): the same value → no line; a different one → the line, and the game's value is used
        Program.Check(AIRail.UseGameValue(73) == null && AIRail.Rail == 73 && AIRail.IsRailType(73), "R core: the game's value agrees: no log line, 73 is the rail");
        string diff = AIRail.UseGameValue(80);
        bool usesGame = AIRail.IsRailType(80) && !AIRail.IsRailType(73) && AIRail.AnyRail(new List<int> { 0, 80 });
        AIRail.UseGameValue(73);   // back to the game's real value for the other checks
        Program.Check(diff != null && diff.StartsWith("rail:") && diff.Contains("80") && usesGame && AIRail.IsRailType(73),
            $"R core: a different game value is logged and used (not 'no cell is a rail'): {diff}");
        string r = AIRail.Refuse("레일 칸이라 놓지 않음");
        Program.Check(r == "rail: 레일 칸이라 놓지 않음" && AIRail.IsRefusal(r) && AIRail.IsRefusal("막힘: (3,4) " + r + "; 0칸 메운 뒤") && !AIRail.IsRefusal("레일 없음") && !AIRail.IsRefusal(null),
            "R core: the reason carries 'rail: …' and a parent skill's finish text that wraps it is still read as a rail refusal");
    }

    static AIDetonateRules.Facts OkFacts()
    {
        var f = new AIDetonateRules.Facts
        {
            Explosive = true, ClusterCount = 1, StandFound = true, RetreatFound = true, RetreatTiles = 3,
            HpFrac = 1f, ToolFound = true, ToolId = "CopperMiningPick", WallReduction = 26, ToolGross = 29, WallHp = 287,
        };
        f.People.Add(new AIDetonateRules.Person { Name = "호스트(사람)", Read = true, Dist = 30f });
        return f;
    }

    static void Detonate()
    {
        float lim = AIDetonateRules.RLink(AIDetonateRules.DefaultRadius) + 1f;
        var f = OkFacts();
        Program.Check(AIDetonateRules.Judge(f, out string why0), $"R det: the base facts pass ({why0})");
        f = OkFacts(); f.RailNearest = lim; f.RailX = 5; f.RailY = -2;
        bool okAt = AIDetonateRules.Judge(f, out string whyAt);
        Program.Check(!okAt && whyAt.StartsWith("rail: ") && whyAt.Contains("레일 (5,-2)"), $"R det: a rail at reach + 1 ({lim}) refuses with the rail tag: {whyAt}");
        f = OkFacts(); f.RailNearest = 0f; f.RailX = 1; f.RailY = 0;
        Program.Check(!AIDetonateRules.Judge(f, out string whyIn) && whyIn.StartsWith("rail: "), $"R det: a rail next to the cluster refuses: {whyIn}");
        f = OkFacts(); f.RailNearest = lim + 0.01f;
        Program.Check(AIDetonateRules.Judge(f, out string whyOut), $"R det: a rail beyond reach + 1 is no reason ({whyOut})");
        f = OkFacts(); f.RailNearest = -1f;
        Program.Check(AIDetonateRules.Judge(f, out _), "R det: no rail (-1) is no reason");
        // a rail and a base cell both near: the rail sentence (with its tag) comes first; out of view still first of all
        f = OkFacts(); f.RailNearest = 1f; f.BaseNearest = 0.5f; f.BaseWhat = "놓인 물체 Chest (0,0)";
        Program.Check(!AIDetonateRules.Judge(f, out string whyBoth) && whyBoth.StartsWith("rail: "), $"R det: rail before the base line: {whyBoth}");
        f = OkFacts(); f.RailNearest = 1f; f.BaseOutOfView = true;
        Program.Check(!AIDetonateRules.Judge(f, out string whyView) && !whyView.StartsWith("rail:"), $"R det: a cell out of view is refused first as before: {whyView}");
    }


    static void Swing()
    {
        // the hand (user 2026-11-15: sword and pickaxe do not take a rail, bare hands and any other item do)
        Program.Check(AIRail.SwingSafe("MeleeWeapon", false) && AIRail.SwingSafe("MiningPick", false), "R swing: an unbroken sword / pickaxe swing never takes a rail");
        Program.Check(!AIRail.SwingSafe("", false) && !AIRail.SwingSafe("PlaceablePrefab", false) && !AIRail.SwingSafe("Eatable", false) && !AIRail.SwingSafe("NonUsable", false),
            "R swing: bare hands, a block, food, a material may take a rail");
        Program.Check(!AIRail.SwingSafe("MeleeWeapon", true) && !AIRail.SwingSafe("MiningPick", true), "R swing: a broken sword / pickaxe counts as no weapon (the game's heldItemIsBroken)");
        Program.Check(!AIRail.SwingSafe("Sledge", false) && !AIRail.SwingSafe("Shovel", false) && !AIRail.SwingSafe("RangeWeapon", false),
            "R swing: other tools and weapons are not confirmed safe (judged)");
        // 검수 M1: only an instrument is left out; a hoe / water can / seeder swung with the left button (a fight) is judged
        Program.Check(AIRail.SwingJudgedElsewhere("Instrument") && !AIRail.SwingJudgedElsewhere("Hoe") && !AIRail.SwingJudgedElsewhere("WaterCan") && !AIRail.SwingJudgedElsewhere("Seeder")
                      && !AIRail.SwingJudgedElsewhere("Shovel") && !AIRail.SwingJudgedElsewhere(""),
            "R swing M1: only an instrument is not judged; a hoe, water can, seeder, shovel and bare hands are");
        // 검수 M2: the cells (PlayerController.CalculateTargetHitPosition): aim less than 110° off the facing → the aimed point only
        var c = AIRail.SwingCells(-0.3f, 0f, 1f, 0f, true, 1f, 0f, 1f, 0f);
        Program.Check(c.Count == 1 && c[0].Equals((1, 0)), $"R swing M2: aiming east from (-0.3,0) while facing east: the aimed point (0.65,0) only — cell (1,0), not the own cell ({string.Join(" ", c)})");
        c = AIRail.SwingCells(0f, 0f, 1f, 0f, false, 1f, 0f, 1f, 0f);
        Program.Check(c.Count == 1 && c[0].Equals((1, 0)), $"R swing: not aiming, facing east from (0,0): (0.6,0) → cell (1,0) ({string.Join(" ", c)})");
        c = AIRail.SwingCells(0f, 0f, 0.7071f, 0.7071f, true, 1f, 0f, 0f, 1f);
        Program.Check(c.Count == 1 && c[0].Equals((1, 1)), $"R swing M2: aiming north-east, 45° off both facings: (0.67,0.67) → (1,1) only ({string.Join(" ", c)})");
        c = AIRail.SwingCells(0f, 0f, -1f, 0f, true, 1f, 0f, 1f, 0f);
        Program.Check(c.Count == 1 && c[0].Equals((1, 0)), $"R swing M2: aiming west while facing east (180°, not < 110°): the game hits 0.6 east → (1,0) ({string.Join(" ", c)})");
        c = AIRail.SwingCells(0f, 0f, -1f, 0f, true, -1f, 0f, 1f, 0f);
        Program.Check(c.Count == 2 && c.Contains((-1, 0)) && c.Contains((1, 0)), $"R swing M2: the sent facing west takes the aim (-1,0); the server still facing east hits 0.6 east (1,0) ({string.Join(" ", c)})");
        c = AIRail.SwingCells(0f, 0f, 0.3f, 0f, true, 1f, 0f, 1f, 0f);
        Program.Check(c.Count == 1 && c[0].Equals((0, 0)), $"R swing: an aimed point inside the own cell is the own cell (a rail under the AI counts) ({string.Join(" ", c)})");
        var sp = AIRail.Spread(new List<(int x, int y)> { (0, 0) }, AIRail.SwingSpread("Sledge"));
        Program.Check(AIRail.SwingSpread("Sledge") == 2 && sp.Count == 25 && sp.Contains((2, -2)) && AIRail.SwingSpread("") == 0 && AIRail.Spread(new List<(int x, int y)> { (3, 4) }, 0).Count == 1,
            "R swing: a sledge looks at the cells within 2 of its hit cell (its area hit, not confirmed safe); other hands the hit cell only");
        // 검수 H2: an enemy hit keeps the swing off the cell (PlayerController :5292, :5535-5545, :5994)
        var rails = new HashSet<(int x, int y)> { (1, 0) };
        Func<(int x, int y), bool> isRail = t => rails.Contains(t);
        var pts = AIRail.SwingPoints(0f, 0f, 1f, 0f, true, 1f, 0f, 1f, 0f);   // (0.95,0) → cell (1,0), a rail
        var foe = new List<(float x, float y)> { (1.2f, 0.1f) };
        Func<float, float, bool> near = (x, y) => foe.Exists(e => AIRail.EnemyShields(0f, 0f, x, y, e.x, e.y));
        Func<float, float, bool> none = (x, y) => false;
        Program.Check(AIRail.RailHit(pts, 0, isRail, none, AIRail.EnemyBlocksTileHit("", false)).Equals(((int x, int y)?)(1, 0)),
            "R swing H2: bare hands at a rail cell with no enemy there (a miss) → the rail would be hit");
        Program.Check(!AIRail.RailHit(pts, 0, isRail, near, AIRail.EnemyBlocksTileHit("", false)).HasValue && !AIRail.RailHit(pts, 0, isRail, near, AIRail.EnemyBlocksTileHit("Hoe", false)).HasValue
                      && !AIRail.RailHit(pts, 0, isRail, near, AIRail.EnemyBlocksTileHit("Sledge", true)).HasValue,
            "R swing H2: an enemy in reach of the hit point → the swing hits it and not the cell (bare hands, a hoe, a broken item = NonUsable)");
        Program.Check(AIRail.RailHit(pts, 0, isRail, near, AIRail.EnemyBlocksTileHit("DrillTool", false)).HasValue && AIRail.RailHit(pts, 0, isRail, near, AIRail.EnemyBlocksTileHit("BeamWeapon", false)).HasValue,
            "R swing H2: a drill / beam weapon may hit the cell past some enemies (DontBlock… :5537-5539) → still held");
        Program.Check(AIRail.RailHit(pts, 2, isRail, near, true).HasValue, "R swing H2: a sledge's area hits the cells whatever the enemy (TryDealSledgeDamage does not ask) → still held");
        var farFoe = new List<(float x, float y)> { (2.0f, 0f) };
        Func<float, float, bool> far = (x, y) => farFoe.Exists(e => AIRail.EnemyShields(0f, 0f, x, y, e.x, e.y));
        Program.Check(AIRail.RailHit(pts, 0, isRail, far, true).HasValue, $"R swing H2: an enemy 1.05 from the hit point (beyond {AIRail.EnemyReach}) is not taken as hit → held");
        // 재검수 3: only an enemy in front of the AI and within 0.6 of the hit point is a shield
        Program.Check(AIRail.EnemyReach <= 0.6f && AIRail.EnemyShields(0f, 0f, 0.95f, 0f, 1.3f, 0.2f) && !AIRail.EnemyShields(0f, 0f, 0.95f, 0f, 1.6f, 0f)
                      && !AIRail.EnemyShields(0f, 0f, 0.3f, 0f, -0.2f, 0f) && !AIRail.EnemyShields(0f, 0f, 0.3f, 0f, 0f, 0.55f),
            "R swing 재검수 3: a shield is in front of the AI (< 90° off the swing) within 0.6 of the hit point — not 0.65 off, not behind, not beside the AI");
        // 재검수 2: the rail is asked first; no enemy read where no rail is hit
        int asked = 0;
        Func<float, float, bool> counting = (x, y) => { asked++; return true; };
        var noRail = AIRail.RailHit(AIRail.SwingPoints(0f, 0f, 0f, 1f, true, 0f, 1f, 1f, 0f), 0, isRail, counting, true);
        int askedNoRail = asked;
        var kept = AIRail.RailHit(pts, 0, isRail, counting, true);
        Program.Check(!noRail.HasValue && askedNoRail == 0 && !kept.HasValue && asked == 1,
            $"R swing 재검수 2: no rail at the hit points → the enemies are not asked (asked {askedNoRail}); a rail → asked once ({asked - askedNoRail})");
        asked = 0;
        AIRail.RailHit(pts, 2, isRail, counting, true);
        Program.Check(asked == 0, "R swing 재검수 2: a sledge's square never asks the enemies (its area hits whatever the enemy)");
        Program.Check(!AIRail.RailHit(AIRail.SwingPoints(0f, 0f, 0f, 1f, true, 0f, 1f, 0f, 1f), 0, isRail, none, true).HasValue, "R swing: a swing at a cell without rail → nothing to hold");
        // the verdict
        Program.Check(AIRail.Judge(true, true, false) == AIRail.SwingVerdict.Swing && AIRail.Judge(false, false, false) == AIRail.SwingVerdict.Swing,
            "R swing: a safe hand, or no rail cell hit → the swing goes out");
        Program.Check(AIRail.Judge(false, true, false) == AIRail.SwingVerdict.Hold, "R swing: bare hands / a block at a rail cell outside a fight → held back");
        Program.Check(AIRail.Judge(false, true, true) == AIRail.SwingVerdict.Hold && AIRail.CombatSwingBlocks,
            "R swing: in a fight a miss that would fall on a rail cell is held back too (HEAD 결정: CombatSwingBlocks true; an enemy hit goes out, H2)");
        // 검수 M4: held for RailHoldSeconds in one run → the skill ends with the rail reason
        void Series(AIRail.Hold hh, int run, float from, float to) { for (float x = from; x <= to + 1e-4f; x += 0.5f) hh.Held(run, x, "rail: x"); }
        var h = new AIRail.Hold();
        Series(h, 7, 10f, 12.5f); h.Held(7, 12.9f, "rail: x");
        bool before = h.TooLong(7, 12.9f) == null;
        h.Held(7, 13.0f, "rail: x");
        Program.Check(before && h.TooLong(7, 13.0f) == "rail: x" && h.TooLong(8, 13.0f) == null && h.Recent(7, 13.5f) == "rail: x" && h.Recent(7, 14.5f) == null,
            $"R swing M4: {AIRail.RailHoldSeconds} s of holds (every 0.5 s) in the same run ends it (not at 2.9 s; not another run); recent for {AIRail.RailHoldGap} s");
        h = new AIRail.Hold(); Series(h, 7, 10f, 11.5f); Series(h, 7, 13f, 13.5f);
        bool gap = h.TooLong(7, 13.5f) == null;
        h = new AIRail.Hold(); Series(h, 7, 10f, 12.5f); h.Sent(7); Series(h, 7, 12.8f, 13.3f);
        bool sent = h.TooLong(7, 13.3f) == null;
        var h2 = new AIRail.Hold(); Series(h2, 7, 10f, 12.5f); Series(h2, 7, 12.8f, 13.3f);
        bool unsent = h2.TooLong(7, 13.3f) != null;
        h = new AIRail.Hold(); Series(h, 7, 10f, 12.5f); Series(h, 9, 13f, 13.3f);
        bool other = h.TooLong(9, 13.3f) == null;
        Program.Check(gap && sent && unsent && other, $"R swing M4: a gap over {AIRail.RailHoldGap} s, a swing let through, or a new run starts the clock again (gap {gap} sent {sent} unsent {unsent} other {other})");
        Program.Check(AIRail.RailHoldSeconds < 5f, "R swing M4: the hold ends the skill before its own no-progress notes (BreakSkill 5 s, MineSkill 6 s, RootSkill 12 s)");
    }

    static void Wiring()
    {
        string body = Src("AIBody.cs"), det = Src("AIDetonate.cs"), read = Src("AIRailRead.cs"), mine = Src("AIMineSkill.cs"), tun = Src("AITunnelSkill.cs"), brk = Src("AIBreakSkills.cs");
        string emit = Body(body, "private static ClientInput Emit(", 9000);
        int hook = emit.IndexOf("if (bi.primary && !AIRailRead.SwingOk(server, player, bi, ci, _slot, _lastFace, now)) bi.primary = false;", StringComparison.Ordinal);
        int press = emit.IndexOf("ci.SetButtonState(CommandInputButtonStateNames.Interact_HeldDown, true);", StringComparison.Ordinal);
        Program.Check(hook > 0 && press > hook && emit.IndexOf("_slot = bi.slot", StringComparison.Ordinal) < hook,
            "R wiring: the one place a primary press goes out (AIBody.Emit) asks SwingOk after the slot and facing are set, before the button");
        string held = Body(read, "private static string HeldReason(", 5000);
        Program.Check(read.Contains("if (!bi.primary || bi.hasPoint) return true;") && held.Contains("if (AIRail.SwingJudgedElsewhere(type)) return null;")
                      && held.IndexOf("if (safe) return null;", StringComparison.Ordinal) > 0 && held.IndexOf("if (safe) return null;", StringComparison.Ordinal) < held.IndexOf("new AITileReader(server)", StringComparison.Ordinal),
            "R wiring: SwingOk reads tiles only for a press with a hand that is not safe (a weapon / pickaxe costs nothing)");
        Program.Check(held.Contains("if (enemies == null) enemies = EnemiesNear(server, player, p);") && held.Contains("if (AIRail.EnemyShields(p.x, p.z, x, y, e.x, e.y)) return true;") && held.Contains("AIRail.RailHit(points, AIRail.SwingSpread(riskType), c => At(tr, new int2(c.x, c.y)), EnemyNear, AIRail.EnemyBlocksTileHit(riskType, riskBroken));")
                      && read.Contains("!AIEnemyFilter.IsHostileEnemy(em, e, player)") && read.Contains("using (var ents = AIReadQuery<EnemyCD>.Of(server).ToEntityArray(")
                      && read.Contains("em.GetComponentData<ImmuneToDamageCD>(e).Value == ImmuneToDamageState.Immune) continue;") && !read.Contains("CreateEntityQuery("),
            "R wiring H2 / 재검수 2·3: the enemies are read lazily through the kept query (no query made per press); cattle and immune enemies are no shield; a shield is in front");
        // 재검수 1: a fight skill is never ended by the hold
        Program.Check(!AIRail.EndsOnHold(true) && AIRail.EndsOnHold(false)
                      && Body(read, "public static string HoldEnd(", 600).Contains("if (s == null || !AIRail.EndsOnHold(InFight()) || !_holds.TryGetValue(player, out var h)) return null;"),
            "R wiring 재검수 1: HoldEnd never ends a fight skill (combat script, attack, close fight, combat mode): its misses are held and it goes on");
        Program.Check(read.Contains("catch (Exception e) { AIPlayerSpikeMod.LogError(\"rail: swing check failed\", e); return true; }"),
            "R wiring: a failure of the check never stops the body (the press goes out, the error is logged)");
        // M4: the body ends a held skill; RootSkill's no-progress sentence says the rail
        string tick = Body(body, "bi = Current.Tick(server, player, now);", 1200);
        Program.Check(tick.Contains("string railEnd = Current != null && Current.Status == SkillStatus.Running ? AIRailRead.HoldEnd(player, Current, now) : null;")
                      && tick.IndexOf("AIRailRead.HoldEnd(", StringComparison.Ordinal) < tick.IndexOf("if (Current != null && Current.Status != SkillStatus.Running)", StringComparison.Ordinal),
            "R wiring M4: after the skill's tick the body ends a skill held at a rail for RailHoldSeconds (then the usual end: failure memory per key)");
        Program.Check(brk.Contains("return Finish(SkillStatus.Failed, AIRailRead.HeldRecently(player, now) ?? AIHandCapabilities.RootNoProgressText(_tool, _t.x, _t.y));"),
            "R wiring M4: a root cut held at a rail ends with the rail reason, not 'this hand cannot cut it'");
        // H1: an explosive wall is not mined with a rail in its blast reach; a dig's tunnel child is a MineSkill too
        string start = Body(mine, "public override bool Start(", 6000);
        int rb = start.IndexOf("string railBlast = AIDetonate.MineRail(server, _target, now);", StringComparison.Ordinal);
        Program.Check(rb > start.IndexOf("Key = $\"mine:{_target.x},{_target.y}\";", StringComparison.Ordinal) && rb < start.IndexOf("_slot = AIBody.HandSlot(", StringComparison.Ordinal)
                      && start.Contains("if (railBlast != null) { AIPlayerSpikeMod.Log($\"SKILL 캐기: {railBlast}\"); Status = SkillStatus.Failed; Reason = railBlast; return false; }"),
            "R wiring H1: MineSkill.Start refuses an explosive wall with a rail in reach (after its key, before the hand), reason 'rail: …'");
        Program.Check(tun.Contains("_child = !brk ? new MineSkill(w.p, false)") && tun.Contains("string lead = $\"{where} 실행 실패: \", leadShape = $\"{whereShape} 실행 실패: \";") && tun.Contains("Finish(SkillStatus.Failed, Carry(c, lead, tail, leadShape, tailShape, leadTarget), c.End);")
                      && Body(det, "internal static string MineRail(", 2500).Contains("AIDetonateRules.RailInReach(cl, radius, t => AIRailRead.At(tr, new int2(t.x, t.y)), out var at, out float d)"),
            "R wiring H1: a dig's wall is mined by a MineSkill child, whose 'rail: …' start failure ends the dig with that reason");
        string judge = Body(det, "f.BaseNearest = -1f; f.BaseWhat = \"\"; f.BaseOutOfView = false; f.RailNearest = -1f;", 3000);
        Program.Check(judge.Length > 0 && judge.Contains("if (AIRailRead.At(tr, t))") && judge.IndexOf("if (AIRailRead.At(tr, t))", StringComparison.Ordinal) < judge.IndexOf("if (what == null) continue;", StringComparison.Ordinal),
            "R wiring: the blast judge reads every cell within reach + 1 for a rail (before the base 'what' line skips the cell)");
        Program.Check(read.Contains("tr.Read(p, out _, scratch);") && read.Contains("AIRail.IsRailType((int)scratch[i].tileType)") && read.Contains("AIRail.UseGameValue((int)TileType.rail)"),
            "R wiring: AIRailRead reads every layer of the cell (Read with a layer list) and checks the value against the game's enum");
        Program.Check(!Regex.IsMatch(read + Src("Core/AIRail.cs"), @"AIFileFlags|AITestSwitches") && !Regex.IsMatch(Src("AIDecisions.cs"), @"\b[Rr]ail\b"),
            "R wiring: no switch (always on)");
    }

    // 검수 H1: the rail reach of a mined explosive wall (the judge's: R_link + 1 round each wall of the cluster)
    static void MineBlast()
    {
        var cl = new List<(int x, int y)> { (0, 0), (2, 0) };
        float lim = AIDetonateRules.RLink(AIDetonateRules.DefaultRadius) + 1f;   // 3.75
        var rails = new HashSet<(int x, int y)> { (5, 0), (9, 9) };
        bool hit = AIDetonateRules.RailInReach(cl, AIDetonateRules.DefaultRadius, t => rails.Contains(t), out var at, out float d);
        Program.Check(hit && at.Equals((5, 0)) && Math.Abs(d - 3f) < 1e-4f, $"R mine H1: a rail 3 from the cluster's far wall (limit {lim}) is in the blast reach ({at} {d})");
        rails = new HashSet<(int x, int y)> { (6, 0), (0, 4) };
        Program.Check(!AIDetonateRules.RailInReach(cl, AIDetonateRules.DefaultRadius, t => rails.Contains(t), out _, out _), "R mine H1: rails 4 away (beyond 3.75) are not");
        rails = new HashSet<(int x, int y)> { (-3, 2) };
        Program.Check(AIDetonateRules.RailInReach(cl, AIDetonateRules.DefaultRadius, t => rails.Contains(t), out at, out d) && Math.Abs(d - (float)Math.Sqrt(13)) < 1e-4f, $"R mine H1: a diagonal 3.61 is ({d})");
        string why = AIDetonateRules.MineRailText((0, 0), (5, 0), 3f, AIDetonateRules.DefaultRadius);
        Program.Check(why.StartsWith("rail: ") && AIRail.IsRefusal("파들어가기 … 실행 실패: " + why) && why.Contains("(0,0)") && why.Contains("(5,0)"),
            $"R mine H1: the reason carries 'rail:' and survives the dig's wrap: {why}");
    }
}
