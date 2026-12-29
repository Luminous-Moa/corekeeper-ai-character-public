// DET: 폭발 벽 '한 번 치고 물러나 터뜨리기' 1차 (2026-11-12, work/2026-11/2026-11-11-채집스크립트/explosive-detonate-design.md 개정 2).
// Core/AIDetonateRules (cluster, stand, retreat, judge, end, move filter) and the lock's wiring in the Unity sources (read as text).
using System;
using System.Collections.Generic;
using System.IO;

public static class DetonateTests
{
    static string Src(string name) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");

    // An open floor from -20..20 with walls (not walkable) where `solid` says; explosive walls in `boom`.
    static Func<(int x, int y), bool> Floor(HashSet<(int x, int y)> solid) => c => Math.Abs(c.x) <= 20 && Math.Abs(c.y) <= 20 && !solid.Contains(c);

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

    public static void Run()
    {
        // ---- constants (0절, M4·M7)
        Program.Check(Math.Abs(AIDetonateRules.RLink(2f) - 2.75f) < 1e-4 && Math.Abs(AIDetonateRules.DSafe(2f) - 3.75f) < 1e-4,
            "M7: R_link = R + 0.75, D_safe = R_link + 1.0 (R 2.0: 2.75 / 3.75)");
        Program.Check(Math.Abs(AIDetonateRules.WalkBudget - 1.1f) < 1e-4 && Math.Abs(AIDetonateRules.MaxRetreatTiles - 4.4f) < 1e-4,
            "M4: T_run 1.5 minus the 0.4 s start delay = 1.1 s of walking = 4.4 tiles at 4.0 tiles/s");
        Program.Check(Math.Abs(AIDetonateRules.TWait(0f) - 4.2f) < 1e-4 && Math.Abs(AIDetonateRules.TWait(5f) - 6f) < 1e-4 && Math.Abs(AIDetonateRules.TWait(1f) - 4.2f) < 1e-4,
            "M4: T_wait = max(measured 3.2, data) + 1.0 — a data value only makes it longer");
        Program.Check(AIDetonateRules.FailSafe >= AIDetonateRules.TWait(0f), "R3: the lock's breakdown guard is not before the wait's end");

        // ---- cluster (M7, D0-chain distances)
        var boom = new HashSet<(int x, int y)> { (0, 0), (2, 1), (5, 0) };   // 2.24 links, 5 does not
        var cl = AIDetonateRules.Cluster((0, 0), c => boom.Contains(c), AIDetonateRules.RLink(2f), 10, out bool of);
        Program.Check(cl.Count == 2 && cl.Contains((2, 1)) && !cl.Contains((5, 0)) && !of, "cluster: a wall 2.24 away links (R_link 2.75), one 5 away does not");
        var chain = new HashSet<(int x, int y)> { (0, 0), (2, 2), (4, 4), (6, 6) };   // 2.83 apart: no link
        cl = AIDetonateRules.Cluster((0, 0), c => chain.Contains(c), AIDetonateRules.RLink(2f), 10, out of);
        Program.Check(cl.Count == 1, "cluster: 2.83 is beyond R_link 2.75 (D0-chain decides; the rule follows the measured value)");
        var line = new HashSet<(int x, int y)>(); for (int i = 0; i <= 12; i++) line.Add((i * 2, 0));
        cl = AIDetonateRules.Cluster((0, 0), c => line.Contains(c), AIDetonateRules.RLink(2f), 10, out of);
        Program.Check(of, "cluster: a chain reaching the edge of the read square is not known (overflow -> refused)");

        // ---- retreat (M2·R3): walk-only, ends on the first cell D_safe from every wall, at most 4.4 tiles
        var solid = new HashSet<(int x, int y)> { (0, 0) };
        var walk = Floor(solid);
        var one = new List<(int x, int y)> { (0, 0) };
        var r = AIDetonateRules.PickRetreat((-1, 0), walk, one, 3.75f, 4.4f, null);
        Program.Check(r != null && r.Count == 3 && r[r.Count - 1].Equals((-4, 0)) && AIDetonateRules.MinDist(-4, 0, one) >= 3.75f,
            "retreat: from the stand beside a lone wall, 3 cells straight back to 4.0 tiles");
        {
            // TCD1-5 (합의 1-8①): a desert explosive wall (blast radius 4.5) needs 6.25 tiles; the walk budget 4.4 never gets there
            // on an open floor — the judge refuses it as '물러날 자리 없음' (no hit), so its unlit path is only reached here in core-tests
            var rd = AIDetonateRules.PickRetreat((-1, 0), walk, one, AIDetonateRules.DSafe(4.5f), AIDetonateRules.MaxRetreatTiles, null);
            var fd = OkFacts(); fd.Radius = 4.5f; fd.RetreatFound = rd != null; fd.WallId = "WallDesertExplosiveBlock"; fd.ToolGross = 65; fd.WallReduction = 0; fd.WallMaxPerHit = 1; fd.WallHp = 988;
            Program.Check(Math.Abs(AIDetonateRules.DSafe(4.5f) - 6.25f) < 1e-4 && rd == null && !AIDetonateRules.Judge(fd, out string dwhy) && dwhy.Contains("물러날 자리가 없음") && dwhy.Contains("6.25칸"),
                "TCD1-5 a desert explosive wall (R 4.5, D_safe 6.25) on an open floor: no retreat within 4.4 tiles -> the judge refuses it ('물러날 자리 없음')");
        }
        // a dead-end corridor (D3): walls all round except toward the explosive wall
        var box = new HashSet<(int x, int y)> { (0, 0) };
        for (int x = -6; x <= 1; x++) { box.Add((x, 1)); box.Add((x, -1)); }
        box.Add((-3, 0));   // the corridor ends 2 cells behind the stand
        r = AIDetonateRules.PickRetreat((-1, 0), Floor(box), one, 3.75f, 4.4f, null);
        Program.Check(r == null, "D3: a stand in a dead-end corridor has no way back -> no hit");
        // another cluster's reach on the short way (D8): the way avoids it or there is none
        var other = new List<(int x, int y)> { (-3, 2) };
        r = AIDetonateRules.PickRetreat((-1, 0), walk, one, 3.75f, 4.4f, c => AIDetonateRules.MinDist(c.x, c.y, other) < 2.75f);
        bool clear = true; if (r != null) foreach (var c in r) if (AIDetonateRules.MinDist(c.x, c.y, other) < 2.75f) clear = false;
        Program.Check(clear, "D8: the way back never enters another cluster's linked reach");
        // the stand with the shortest way back wins
        bool ok = AIDetonateRules.PickStand((0, 0), walk, c => true, c => AIDetonateRules.PickRetreat(c, walk, one, 3.75f, 4.4f, null), -5f, 0f, out var stand, out var way);
        Program.Check(ok && way != null && way.Count == 3, "stand: a 4-neighbour of the wall with a way back of 3 cells");
        ok = AIDetonateRules.PickStand((0, 0), walk, c => false, c => AIDetonateRules.PickRetreat(c, walk, one, 3.75f, 4.4f, null), -5f, 0f, out _, out _);
        Program.Check(!ok, "M8: a stand the walk-only plan cannot reach is no stand");

        // ---- greedy step (2-2-4)
        Program.Check(AIDetonateRules.GreedyStep((-1, 0), walk, one, out var nx) && AIDetonateRules.MinDist(nx.x, nx.y, one) > 1f,
            "greedy: a blocked way steps to the neighbour farthest from the cluster");
        var cage = new HashSet<(int x, int y)> { (0, 0), (-2, 0), (-1, 1), (-1, -1), (-2, 1), (-2, -1) };
        Program.Check(!AIDetonateRules.GreedyStep((-1, 0), Floor(cage), one, out _), "greedy: no better cell -> none (the skill then pushes straight away)");

        // ---- judge (2-1): each refusal and the pass
        Program.Check(AIDetonateRules.Judge(OkFacts(), out string why) && why == "", "judge: all facts fine -> hit");
        var f = OkFacts(); f.Explosive = false; Program.Check(!AIDetonateRules.Judge(f, out why) && why.Contains("폭발성 벽이 아님"), "judge: not an explosive wall");
        f = OkFacts(); f.ClusterOverflow = true; Program.Check(!AIDetonateRules.Judge(f, out why) && why.Contains("범위"), "judge: cluster not known");
        f = OkFacts(); f.StandFound = false; Program.Check(!AIDetonateRules.Judge(f, out why) && why.Contains("걷기만"), "judge: no walk-only stand (M8)");
        f = OkFacts(); f.RetreatFound = false; Program.Check(!AIDetonateRules.Judge(f, out why) && why.Contains("물러날 자리"), "judge: no way back (D3)");
        // 사용자 결정 2026-11-13 ("플레이어 보호는 꺼", "차라리 ai 보호도 끄고"): nobody near refuses the hit any more (the 1차 R4·M9 refusals)
        Program.Check(!AIDetonateRules.PeopleProtect, "사용자 결정: the people refusals are off (PeopleProtect false)");
        f = OkFacts(); f.People.Clear(); Program.Check(AIDetonateRules.Judge(f, out why), "사용자 결정: nobody read -> still a hit");
        f = OkFacts(); f.People.Add(new AIDetonateRules.Person { Name = "다른 AI 캐릭터", Read = false }); Program.Check(AIDetonateRules.Judge(f, out why), "사용자 결정: a position not read -> still a hit");
        f = OkFacts(); f.People[0].Dist = 1.5f; Program.Check(AIDetonateRules.Judge(f, out why), "사용자 결정: a person 1.5 tiles from the cluster -> still a hit (the chat warning stays)");
        f = OkFacts(); f.People.Add(new AIDetonateRules.Person { Name = "다른 AI 캐릭터", Read = true, Dist = 5f }); Program.Check(AIDetonateRules.Judge(f, out why), "사용자 결정 (X14 a): another AI character 5 tiles away -> still a hit; it backs off by the dodge");
        f = OkFacts(); f.People[0].Dist = 15f; f.People[0].HasHistory = true; f.People[0].Approach = 2f; f.CheckApproach = true;
        Program.Check(AIDetonateRules.Judge(f, out why), "사용자 결정: someone coming closer at the stand -> still a hit");
        f = OkFacts(); f.BaseNearest = 3.5f; f.BaseWhat = "놓인 물체"; Program.Check(!AIDetonateRules.Judge(f, out why) && why.Contains("놓은 물건"), "S2: a placed object 3.5 tiles from the cluster -> refused (D5)");
        f = OkFacts(); f.BaseNearest = 3.8f; Program.Check(AIDetonateRules.Judge(f, out _), "S2: 3.8 tiles is beyond R_link + 1 (3.75)");
        f = OkFacts(); f.EnemyNearest = 6f; Program.Check(!AIDetonateRules.Judge(f, out why) && why.Contains("적"), "S1: an enemy within 8 tiles -> refused");
        f = OkFacts(); f.InCombat = true; Program.Check(!AIDetonateRules.Judge(f, out why) && why.Contains("전투"), "S1: in combat -> refused");
        f = OkFacts(); f.HpFrac = 0.6f; Program.Check(!AIDetonateRules.Judge(f, out why) && why.Contains("체력"), "health under 70% -> refused");
        f = OkFacts(); Program.Check(AIDetonateRules.Judge(f, out why), "S3: the best carried tool (CopperMiningPick, net 3 on reduction 26) on a 287 wall -> a hit");
        f = OkFacts(); f.ToolFound = false; f.ToolId = ""; f.ToolGross = 0; Program.Check(!AIDetonateRules.Judge(f, out why) && why == "가진 캐는 도구가 없음", "S3: no carried mining tool -> refused");
        f = OkFacts(); f.ToolId = "TinMiningPick"; f.ToolGross = 40; f.WallReduction = 40; Program.Check(!AIDetonateRules.Judge(f, out why) && why.Contains("줄지 않음(추정 한 번 피해 40 ≤ 감소 40)"), "S3: the best tool does not lower the wall -> refused");
        f = OkFacts(); f.WallHp = 3; Program.Check(!AIDetonateRules.Judge(f, out why) && why.Contains("한 번에"), "S3: a wall one hit breaks (net 3 on 3 left) -> refused");
        f = OkFacts(); f.WallHp = 5; Program.Check(AIDetonateRules.Judge(f, out _), "TCD1 1-8①: two hits that may break it are no refusal (net 3 on 5 left)");
        Program.Check(AIDetonateRules.ToolWhy(false, "", 0, "", 0, 0, 0, 0, 287) == "가진 캐는 도구가 없음", "ToolWhy: no tool");
        Program.Check(AIDetonateRules.ToolWhy(true, "TinMiningPick", 0, "W", 40, 40, 0, 0, 287) == "가진 캐는 도구 가운데 가장 나은 TinMiningPick(으)로도 이 벽이 줄지 않음(추정 한 번 피해 40 ≤ 감소 40)", "ToolWhy: the net hit is 0");
        Program.Check(AIDetonateRules.ToolWhy(true, "CopperMiningPick", 0, "W", 29, 26, 0, 0, 3) == "한 번에 부서질 수 있음(추정 한 번 피해 3 ≥ 벽 체력 3)", "ToolWhy: one hit breaks it");
        Program.Check(AIDetonateRules.ToolWhy(true, "CopperMiningPick", 0, "W", 29, 26, 0, 0, 287) == null && AIDetonateRules.ToolWhy(true, "CopperMiningPick", 0, "W", 29, 26, 0, 0, -1) == null, "ToolWhy: all hold (an unread hp passes the break check)");

        // ---- TCD1 1-8①: the net hit through the wall's DamageReductionCD (TCD1 실측: 폭발벽-게임규칙-조사 3절), the fuse, the unlit memory
        Program.Check(AIHandCapabilities.NetHit(65, 0, 1, 0) == 1 && AIHandCapabilities.NetHit(203, 0, 1, 0) == 1,
            "1-8① natural explosive wall (hp 287, reduction 0, maxDamagePerHit 1): copper 65 and iron 203 both take 1 a hit");
        Program.Check(AIDetonateRules.ToolWhy(true, "IronMiningPick", 0, "WallNaturalExplosiveBlock", 203, 0, 1, 0, 287) == null,
            "1-8① iron (203) on a natural explosive wall (287, max 1): net 1 < 287 -> no refusal (the old hit × 2 ≥ hp refused it)");
        Program.Check(AIHandCapabilities.NetHit(65, 1, 0, 0) == 64 && AIDetonateRules.ToolWhy(true, "CopperMiningPick", 0, "WallDirtBlock", 65, 1, 0, 0, 135) == null,
            "1-8① a dirt wall (135, reduction 1, no cap) with copper: net 64 as measured — max 0 is no cap");
        {
            bool same = true;
            for (int g = 0; g <= 300; g += 7) for (int rd = 0; rd <= 120; rd += 13) if (AIHandCapabilities.NetHit(g, rd, 0, 0) != Math.Max(0, g - rd)) same = false;
            Program.Check(same, "1-8① with no per-hit bounds (max 0, min 0) the net hit is gross − reduction (not below 0), as ordinary wall mining reckons it");
        }
        Program.Check(AIHandCapabilities.NetHit(10, 40, 0, 5) == 5 && AIHandCapabilities.NetHit(10, 40, 0, 0) == 0, "1-8① minDamagePerHit lifts the net hit");
        Program.Check(AIDetonateRules.FuseState(-1, 286, 287, 0.18f) == AIDetonateRules.Fuse.Lit && AIDetonateRules.FuseState(-1, -1, 287, 0.3f) == AIDetonateRules.Fuse.Waiting
            && AIDetonateRules.FuseState(-1, -1, 287, 0.49f) == AIDetonateRules.Fuse.Waiting && AIDetonateRules.FuseState(-1, -1, 287, 0.5f) == AIDetonateRules.Fuse.Unlit
            && AIDetonateRules.FuseState(-1, 287, 287, 0.3f) == AIDetonateRules.Fuse.Waiting && AIDetonateRules.FuseState(-1, 287, 287, 0.5f) == AIDetonateRules.Fuse.Unlit,
            "1-8① the fuse: first damage +0.18 s (TCD1) is lit; no tile damage 0.5 s after the swing is unlit; a tile entity at full health (made, not hurt: TCD1-4) is no damage");
        {
            // TCD1 t6d·t6e: copper on a desert explosive wall (988, max 1) — net 1 by the data, no first damage in the game
            Program.Check(AIDetonateRules.ToolWhy(true, "CopperMiningPick", 0, "WallDesertExplosiveBlock", 65, 0, 1, 0, 988) == null, "1-8① desert × copper passes the data rule before it was tried");
            AIDetonateRules.UnlitWorld("tcd1-world-a");
            if (AIDetonateRules.FuseState(-1, -1, 988, 0.5f) == AIDetonateRules.Fuse.Unlit) AIDetonateRules.NoteUnlit("CopperMiningPick", 0, "WallDesertExplosiveBlock");
            string uw = AIDetonateRules.ToolWhy(true, "CopperMiningPick", 0, "WallDesertExplosiveBlock", 65, 0, 1, 0, 988);
            Program.Check(uw == AIDetonateRules.UnlitText("CopperMiningPick", 0, "WallDesertExplosiveBlock") && uw.Contains("불이 안 붙었음") && uw.Contains("0.5초"),
                "1-8① after the unlit hit the same tool on the same wall is refused for the run");
            Program.Check(AIDetonateRules.ToolWhy(true, "TinMiningPick", 0, "WallDesertExplosiveBlock", 106, 0, 1, 0, 988) == null
                && AIDetonateRules.ToolWhy(true, "CopperMiningPick", 1, "WallDesertExplosiveBlock", 65, 0, 1, 0, 988) == null
                && AIDetonateRules.ToolWhy(true, "CopperMiningPick", 0, "WallNaturalExplosiveBlock", 65, 0, 1, 0, 287) == null,
                "1-8① only that (tool id + variation, wall) pair: tin on desert, another variation, copper on natural still pass");
            var uf = OkFacts(); uf.ToolId = "CopperMiningPick"; uf.ToolVariation = 0; uf.WallId = "WallDesertExplosiveBlock"; uf.ToolGross = 65; uf.WallReduction = 0; uf.WallMaxPerHit = 1; uf.WallHp = 988;
            Program.Check(uf.ToolHit == 1 && !AIDetonateRules.Judge(uf, out string ujw) && ujw.Contains("불이 안 붙었음"), "1-8① the judge refuses the remembered pair (net 1 in its facts)");
            AIDetonateRules.UnlitWorld("tcd1-world-a");
            bool sameWorldKeeps = AIDetonateRules.Unlit("CopperMiningPick", 0, "WallDesertExplosiveBlock");
            AIDetonateRules.UnlitWorld("tcd1-world-b");
            Program.Check(sameWorldKeeps && !AIDetonateRules.Unlit("CopperMiningPick", 0, "WallDesertExplosiveBlock")
                && AIDetonateRules.ToolWhy(true, "CopperMiningPick", 0, "WallDesertExplosiveBlock", 65, 0, 1, 0, 988) == null,
                "TCD1-4 the unlit memory is per world: the same world again keeps it, another world forgets it");
        }

        // ---- first damage (M3), end (M6), move filter (R2)
        Program.Check(AIDetonateRules.FirstDamage(-1, 284, 287) && AIDetonateRules.FirstDamage(287, 284, 287) && !AIDetonateRules.FirstDamage(284, 284, 287) && !AIDetonateRules.FirstDamage(-1, -1, 287)
            && !AIDetonateRules.FirstDamage(-1, 287, 287) && AIDetonateRules.FirstDamage(-1, 287, 0),
            "M3: no tile entity before the hit (-1) then a value below full health is the first damage (TCD1-4: full health is not; unknown max: any value); a lower value too");
        Program.Check(AIDetonateRules.EndState(3, 3, 0f, 3f, 3.3f, 4.2f) == AIDetonateRules.End.Running && AIDetonateRules.EndState(3, 3, 0f, 3f, 3.7f, 4.2f) == AIDetonateRules.End.AllGone,
            "M6: all walls gone -> done 0.6 s after the last one (gone -> damage 0.5 s)");
        Program.Check(AIDetonateRules.EndState(3, 1, 0f, 2.7f, 5f, 4.2f) == AIDetonateRules.End.Running && AIDetonateRules.EndState(3, 1, 0f, 2.7f, 6.95f, 4.2f) == AIDetonateRules.End.Quiet,
            "M6: walls left -> quiet only after T_wait with no new wall gone since the last one");
        Program.Check(AIDetonateRules.EndState(1, 0, 0f, 0f, 4.1f, 4.2f) == AIDetonateRules.End.Running && AIDetonateRules.EndState(1, 0, 0f, 0f, 4.25f, 4.2f) == AIDetonateRules.End.Quiet,
            "M5·M6: nothing gone -> not exploded after T_wait from the first swing (no second hit)");
        Program.Check(AIDetonateRules.BlocksMove(-3.8f, 0f, 1f, 0f, one, 3.75f) && !AIDetonateRules.BlocksMove(-3.8f, 0f, -1f, 0f, one, 3.75f) && !AIDetonateRules.BlocksMove(-4f, 0f, 1f, 0f, one, 3.75f) && !AIDetonateRules.BlocksMove(-8f, 0f, 1f, 0f, one, 3.75f),
            "R2: the zone cuts a step toward a wall within D_safe, not one away nor one far outside");
        Program.Check(!AIDetonateRules.BlocksMove(-2f, 0f, -1f, 0.5f, one, 3.75f) && !AIDetonateRules.BlocksMove(-4f, 0f, 1f, 0f, new List<(int x, int y)>(), 3.75f),
            "R2: inside the reach a step away is free; no walls left -> nothing cut");

        // ---- wiring (2-3, R1·R2·R4, the lock's doors), read as text
        string body = Src("AIBody.cs"), loop = Src("AIBrain.Loop.cs"), det = Src("AIDetonate.cs"), cmd = Src("AIBody.Commands.cs");
        // (B13 fix: the predicate is AITestControl.HoldsBody, shared with the W9 audience — the same expression)
        Program.Check(body.Contains("if (AITestControl.HoldsBody) return HeldTick(server, player, now);") && Src("AITestControl.cs").Contains("public static bool HoldsBody => Held && !AIDetonate.Locked;"), "R1: the hold frame branch is skipped while the lock holds");
        Program.Check(body.IndexOf("AIDetonate.Frame(server, player, now);") >= 0 && body.IndexOf("AIDetonate.Frame(server, player, now);") < body.IndexOf("return HeldTick(server, player, now);"),
            "the zone and the lock's guards run every frame, the hold too");
        {
            int fm = body.IndexOf("bi.move = AIDetonate.FilterMove(server, player, bi.move, now);");
            int em = fm < 0 ? -1 : body.IndexOf("return Emit(server, player, bi, now);", fm);
            Program.Check(fm >= 0 && em > fm && body.Substring(fm, em - fm).Split('\n').Length == 2, "R2: the move filter sits just before Emit");
        }
        Program.Check(body.Contains("if (AIDetonate.RefuseStart(s, now)) return;") && body.Contains("if (AIDetonate.DeferStop(server, player, now, reason, hard)) return;"),
            "2-3: a new skill is refused and a stop (hard too) waits while locked");
        Program.Check(loop.Contains("if (AITestControl.BlocksBrain(server, player, now)) return;") && loop.Contains("if (AIDetonate.Locked) return;"), "2-3: the loop returns on both test control and detonation lock");
        Program.Check(det.Contains("reason.StartsWith(\"AI leaving\"") && det.Contains("aborted(AI 나감)"), "2-3: the AI leaving is the exception (lock and zone close, the stop goes on)");
        Program.Check(det.Contains("ComponentType.ReadOnly<PlayerGhost>()") && !det.Contains("HostPosition("), "R4: every PlayerGhost is read on the server; HostPosition (zero when not found) is not used");
        Program.Check(det.Contains("AIDetonate.Lock(Run, now);") && det.IndexOf("AIDetonate.Lock(Run, now);") < det.IndexOf("primary = true };\n            }\n            case Phase.Swing"),
            "M1·M3: the lock is on with the first swing input");
        Program.Check(det.Contains("if (minD >= dSafe && !otherLit)") && det.Contains("AIDetonate.Unlock(server, player, now, \"arrived\");"), "R3: arrived = standing D_safe from every cluster wall; the lock goes then");
        Program.Check(det.Contains("tp-moved") && det.Contains("if (s.Locked && now - s.LockAt > (s.LockKind == \"dodge\" ? Math.Max(AIDetonateRules.FailSafe, s.LockGuard + 0.5f) : AIDetonateRules.FailSafe))"), "R3: a teleport drops the planned way; the time guard is the breakdown guard only");
        Program.Check(cmd.Contains("case \"detonate\":") && cmd.Contains("case \"detprobe\":") && body.Contains("\"detonate\", \"detprobe\","), "1-2: the two TEST-ONLY commands are registered");
        {
            string b1Rules = Src("Core/AIDetonateRules.cs");
            bool b1Old = true;
            foreach (var b1s in new[] { "CopperMiningPick", "WallNaturalExplosiveBlock", "구리 곡괭이", "MeasuredHit", "ToolMeasured" }) if (det.Contains(b1s) || b1Rules.Contains(b1s)) b1Old = false;
            Program.Check(b1Old, "B1: no copper pick × natural explosive wall pair, no measured table in AIDetonate / AIDetonateRules");
            string b1Row = DetBody(det, "internal static bool ScriptRow(");
            Program.Check(b1Row.Contains("AIDetonateRules.ToolWhy(") && b1Row.Contains("TileEntityHealth"), "B1: the gather script's row uses the judge's tool conditions on the wall's data (net hit, hp)");
            int b1Ap = det.IndexOf("case Phase.Approach:"), b1An = b1Ap < 0 ? -1 : det.IndexOf("case Phase.Announce:", b1Ap);
            string b1Approach = b1Ap < 0 || b1An < 0 ? "" : det.Substring(b1Ap, b1An - b1Ap);
            int b1Sw = det.IndexOf("case Phase.Swing:", b1An < 0 ? 0 : b1An);
            string b1Announce = b1An < 0 || b1Sw < 0 ? "" : det.Substring(b1An, b1Sw - b1An);
            string b1Holds = DetBody(det, "private bool HoldsPlanTool(");
            int b1Judge = b1Announce.IndexOf("AIDetonate.Judge("), b1Check = b1Announce.IndexOf("if (!HoldsPlanTool(server, player))"), b1Lock = b1Announce.IndexOf("AIDetonate.Lock(Run, now);");
            Program.Check(b1Approach.Contains("if (!HoldsPlanTool(server, player))") && b1Judge >= 0 && b1Check > b1Judge && b1Lock > b1Check
                && b1Holds.Contains("item.objectID == _plan.Tool && item.variation == _plan.ToolVariation") && b1Holds.Contains("PlayerController.ItemIsBroken(item.objectData)")
                && det.Contains("plan.ToolVariation = f.ToolFound && AIInventory.Read(server, player, toolSlot, out var toolItem) ? toolItem.variation : 0;"),
                "B1: the hand slot must hold the tool the judge priced (id and variation, not broken) before the hit and again after the last judge before the lock, else cancelled");
            Program.Check(det.Contains("inHand.objectID != id || inHand.variation != variation") && det.Contains("AIDetonate.StartProbe(server, player, _t, _mode, now, id, variation, b, red, lasting, est, maxPerHit, AIHandCapabilities.NetHit(gross, red, maxPerHit, minPerHit));")
                && det.Contains("tool={tool} variation={variation} bonus={bonus}"),
                "B1: DETPROBE swings the item it priced (id and variation) and records its variation");
        }

        // ---- TCD1 1-8①: the wiring of the net hit and the unlit end
        {
            string tile = Src("AITileReader.cs");
            Program.Check(tile.Contains("reduction = dr.reduction; maxPerHit = dr.maxDamagePerHit; minPerHit = dr.minDamagePerHit;"), "1-8① the wall data reads reduction, maxDamagePerHit and minDamagePerHit from the same prefab DamageReductionCD");
            string judgeR = DetBody(det, "internal static bool Judge(World server");
            Program.Check(judgeR.Contains("out wallRed, out wallMax, out wallMin, out ObjectID obj") && judgeR.Contains("f.WallMaxPerHit = wallMax; f.WallMinPerHit = wallMin; f.WallId = plan.Wall;")
                && judgeR.Contains("f.ToolVariation = plan.ToolVariation;") && !judgeR.Contains("- f.WallReduction") && judgeR.Contains("max={f.WallMaxPerHit}") && judgeR.Contains("net={f.ToolHit}"),
                "1-8① the judge's facts carry the wall's per-hit bounds, its id and the tool's variation; its line shows max and net");
            string row = DetBody(det, "internal static bool ScriptRow(");
            Program.Check(row.Contains("AIDetonateRules.ToolWhy(has, tid.ToString(), tvar, wallObj.ToString(), gross, red, maxPerHit, minPerHit, hp)"), "1-8① the gather script's row asks the same tool conditions with the bounds, variation and wall");
            string pick = DetBody(det, "private static bool PickTool(");
            string body2 = Src("AIBody.cs"), best = DetBody(body2, "internal static bool BestMiningFor(");
            string approach = DetBody(det, "case Phase.Approach:");
            Program.Check(row.Contains("bool has = PickTool(server, player, red, wallObj.ToString(),") && judgeR.Contains("f.ToolFound = PickTool(server, player, f.WallReduction, plan.Wall,")
                && pick.Contains("(o, v) => AIDetonateRules.Unlit(o.ToString(), v, wall))") && pick.Contains("|| AIBody.BestMiningFor(server, player, red, out slot, out id, out bonus);")
                && best.Contains("(skip == null || !skip(buf[i].objectID, buf[i].variation))")
                && approach.IndexOf("AIItems.ToHotbar(server, player, _plan.Tool, _plan.ToolVariation, out string moved)") > approach.IndexOf("AIBody.HandSlot(")
                && approach.IndexOf("AIItems.ToHotbar(") < approach.IndexOf("_hand = new AIHandLease("),
                "TCD1-4 the judge and the row pick the best tool that did not fail this wall (only those carried: the best, refused as unlit); the hand takes the priced tool to the hotbar when the hand rule picks another");
            Program.Check(Src("AIMemory.cs").Contains("AIBlastWatch.Clear(); AIDetonateRules.UnlitWorld(w);"), "TCD1-4 another world forgets the unlit hits (AIMemory's world change)");
            Program.Check(det.Contains("max={maxPerHit} net={net}"), "1-8① the DETPROBE start line shows max and net");
            Program.Check(det.Contains("            default:\n                WatchFuse(server, now);\n                return Walk(server, player, now, pos);"),
                "1-8① while walking out the fuse is watched");
            string fuse = DetBody(det, "private void WatchFuse(");
            Program.Check(fuse.Contains("_fuse = AIDetonateRules.FuseState(_tileHpFirst, hp, _plan.WallMaxHp, now - _swingAt);") && DetBody(det, "case Phase.Swing:").Contains("WatchFuse(server, now);")
                && fuse.IndexOf("AIDetonateRules.NoteUnlit(_plan.Tool.ToString(), _plan.ToolVariation, _plan.Wall);") > fuse.IndexOf("else if (_fuse == AIDetonateRules.Fuse.Unlit)")
                && DetBody(det, "internal static bool Judge(World server").Contains("plan.WallMaxHp = maxHp;"),
                "1-8①·TCD1-4 the swing and the walk out keep the fuse by the one rule (FirstDamage below the wall's full health, 0.5 s); unlit is remembered when it is known");
            string walkSrc = DetBody(det, "private BodyInput Walk(World server, Entity player, float now, float3 pos)");
            int safe = walkSrc.IndexOf("if (minD >= dSafe && !otherLit)"), wait = walkSrc.IndexOf("if (_fuse == AIDetonateRules.Fuse.Waiting) return new BodyInput { slot = _slot };"),
                eu = walkSrc.IndexOf("if (_fuse == AIDetonateRules.Fuse.Unlit) return EndUnlit(server, player, now);"), dn = walkSrc.IndexOf("var done = Finish(SkillStatus.Done,");
            string unlit = DetBody(det, "private BodyInput EndUnlit(");
            int cz = unlit.IndexOf("AIDetonate.CloseUnlit(now);"), fi = unlit.IndexOf("Finish(SkillStatus.Failed, \"불 안 붙음: \""), ul = unlit.IndexOf("AIDetonate.Unlock(server, player, now, \"unlit\");");
            Program.Check(safe >= 0 && wait > safe && eu > wait && dn > eu && cz >= 0 && fi > cz && ul > fi && CountOf(det, "EndUnlit(server, player, now)") == 1,
                "TCD1-4 unlit ends the hit only at the safe distance (the zone closes, the skill fails '불 안 붙음', then the lock goes); arrived before the fuse is known: it stands until it is");
        }

        // ---- 검수 1 (detonate-impl-review-1.md 5절): F1~F4 and the public judge
        {
            int fin = det.IndexOf("var done = Finish(SkillStatus.Done,");
            int unl = det.IndexOf("AIDetonate.Unlock(server, player, now, \"arrived\");");
            Program.Check(fin >= 0 && unl > fin && det.IndexOf("return done;", unl) > unl, "F1: at the arrival the skill ends first, then the lock goes (a deferred stop finds no running skill)");
        }
        Program.Check(body.Contains("if (Current != null && Current.Status != SkillStatus.Running)"), "F1: AIBody.Tick reads Current again after its tick (a stop inside may have ended it)");
        {
            int rs = det.IndexOf("internal static bool RefuseStart(");
            string refuse = rs < 0 ? "" : det.Substring(rs, det.IndexOf("return true;", rs) - rs);
            Program.Check(rs >= 0 && !refuse.Contains("is DetonateSkill"), "F2: a second detonate is refused while locked too");
        }
        Program.Check(det.Contains("if (AIDetonate.ZoneOpen) { Status = SkillStatus.Failed;"), "F2: a detonate does not start while a blast zone is open");
        Program.Check(det.Contains("cur.Run == s.RetreatRun") && det.Contains("!AIBody.TailRunning") && !det.Contains("if (AIBody.Current is DetonateSkill && AIBody.Current.Status == SkillStatus.Running) return move;"),
            "F2: only the lighting skill's own walk out is not filtered (not a new detonate, not the closing tail)");
        string tc = Src("AITestControl.cs"), cb = Src("AICombat.cs");
        {
            int tp = tc.IndexOf("private static void Teleport(World server, Entity player, string[] parts, float now)");
            Program.Check(tp >= 0 && tc.IndexOf("if (AIDetonate.Locked)", tp) > tp && tc.IndexOf("if (AIDetonate.Locked)", tp) - tp < 300, "F3: /ai tp is refused while the lock holds");
        }
        Program.Check(cb.Contains("if ((sub == \"go\" || sub == \"return\") && AIDetonate.Locked)"), "F3: /ai arena go|return are refused while the lock holds");
        Program.Check(det.Contains("AIObjects.PlacedByPeopleInView(server, player)") && !det.Contains("AIObjects.OccupiedInView(server, player)") && det.Contains("if (!AIVision.CanSee(pos, new float2(t.x, t.y))) { f.BaseOutOfView = true;"),
            "F4 + 2차 C1: the base check reads the objects people placed in view (PlacedByPeopleInView, not every collider) and refuses when a checked cell is out of view");
        f = OkFacts(); f.BaseOutOfView = true; Program.Check(!AIDetonateRules.Judge(f, out why) && why.Contains("시야 밖"), "F4: a base check cell out of view -> refused");
        Program.Check(det.Contains("public static bool LockedFor(AIAgent a)"), "the public judge for another owner (설계 6 2차 전제)");
        Program.Check(det.Contains("Math.Max(r, AIDetonateRules.DefaultRadius)"), "좋을 것 4: a game radius only makes the reach larger");
        Program.Check(AIDetonateRules.BlocksMove(-4.2f, 0f, 1f, 0f, one, 3.75f, 0.5f) && !AIDetonateRules.BlocksMove(-4.2f, 0f, 1f, 0f, one, 3.75f, 0.1f),
            "좋을 것 5: a long frame's step (0.5 tile) from just outside D_safe is cut; the fixed 0.1 would let it through");
        Program.Check(det.Contains("float step = Math.Max(AIDetonateRules.FilterMinStep, AIBody.WalkSpeed * Time.deltaTime * 2f);"), "좋을 것 5: the filter's step uses FilterMinStep (0.5) or 2x frame walk to prevent 1-tick overshoot");
        Program.Check(det.Contains("DETONATE held-skip"), "좋을 것 9: the hold waiting for the lock is logged (D9 b)");
        Run2C1();
        RunReview1();
        Run2C2();
        Run2C3();
        Run2Cause();
        Run2C4();
        RunFix13();
        Run2C5();
        RunPrecheckAndFormat();
    }

    // ---- 2차 C5 (3절): the gather script lights an explosive wall on a dig's way (R6x)
    static GatherRow R(string kind, string key, bool progress, float dist, int x, int y)
        => new GatherRow { Kind = kind, Key = key, Progress = progress, Dist = dist, ExKey = GatherScriptState.ExKeyOf(kind, key, "CopperOre", x, y), X = x, Y = y, HasPos = true };
    static GatherFacts GF(float now, string running = "") => new GatherFacts { Now = now, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f, SeenCells = 100, RunningKey = running };
    static GatherRow Lit(int x, int y, float dist, string cluster = "cluster:0,0")
    {
        var r = R("dig", $"dig:{x},{y}", true, dist, x, y); r.Explosive = true; r.Walk = (int)dist; r.Walls = 1;
        r.Detonate = true; r.DetonateCost = GatherScriptState.DetonateCostTiles; r.DetonateKey = "detonate:1,0"; r.ClusterKey = cluster;
        return r;
    }
    static void Run2C5()
    {
        var P = GatherScriptParams.Default;
        string K(List<GatherRow> rows, GatherPick p) => p.Index < 0 ? "none" : rows[p.Index].Key;
        // E1: only the ore behind the explosive wall -> R6x, the commit run key is the DetonateSkill's
        var st = new GatherScriptState(1);
        var rows = new List<GatherRow> { Lit(3, 0, 3f), R("wait", "wait", false, 1f, 0, 0) };
        var p = st.Decide(rows, GF(0f), P);
        Program.Check(K(rows, p) == "dig:3,0" && p.Rule == "R6x-터뜨려엶" && p.Detonate && st.CommitRunKey == "detonate:1,0" && p.DetonateNote.Contains("cluster:0,0 1/2"),
            "C5 E1: the only goal target behind an explosive wall is taken by R6x; CommitRunKey = the DetonateSkill's key (F4): " + p.Rule + " " + st.CommitRunKey);
        // E1b: a plain ore within 20 tiles more is taken first
        st = new GatherScriptState(1);
        var plain = R("mine", "mine:9,0", true, 9f, 9, 0); plain.Walk = 9;
        rows = new List<GatherRow> { Lit(3, 0, 3f), plain, R("wait", "wait", false, 1f, 0, 0) };
        p = st.Decide(rows, GF(0f), P);
        Program.Check(K(rows, p) == "mine:9,0" && !p.Detonate, "C5 E1b: an ore 8 tiles off without an explosive wall comes first (cost + 20)");
        // not Detonate (switch off or a precondition): left out as before
        st = new GatherScriptState(1);
        var noDet = Lit(3, 0, 3f); noDet.Detonate = false;
        rows = new List<GatherRow> { noDet, R("wait", "wait", false, 1f, 0, 0) };
        p = st.Decide(rows, GF(0f), P);
        Program.Check(K(rows, p) != "dig:3,0" && p.Rule != "R6x-터뜨려엶", "C5: without the switch / the preconditions an explosive dig stays left out (사용자 플레이 2)");
        // a refused judge: the cluster out 60 s, no failure count, the target not left out (R6 '취소: ' too)
        foreach (var reason in new[] { "안 침: 적이 6.0칸(한도 8칸)", "취소: 전투 중", "취소(알림 뒤): 체력 60%(최소 70%)" })
        {
            st = new GatherScriptState(1);
            rows = new List<GatherRow> { Lit(3, 0, 3f), R("wait", "wait", false, 1f, 0, 0) };
            st.Decide(rows, GF(0f), P);
            st.NoteEnd("detonate:1,0", 1, reason, 1f, P);
            Program.Check(st.FailsInRow == 0 && !st.Excluded("dig:3,0", 2f) && st.DetonateOut("cluster:0,0", 30f) && !st.DetonateOut("cluster:0,0", 62f) && st.DetonateOutNote != null && st.DetonateOutNote.Contains("cluster:0,0 60s"),
                $"C5 F4·R6: '{reason.Substring(0, 5)}…' leaves the cluster out 60 s, no failure, the target stays");
            // another wall of the same cluster as E: the same key, still out
            var other = Lit(3, 0, 3f); other.DetonateKey = "detonate:2,1";
            rows = new List<GatherRow> { other, R("wait", "wait", false, 1f, 0, 0) };
            p = st.Decide(rows, GF(2f), P);
            Program.Check(p.Rule != "R6x-터뜨려엶", "C5 F4: the cluster stays out whichever of its walls is E (no restart)");
        }
        // 2 starts per 5 min per cluster
        st = new GatherScriptState(1);
        rows = new List<GatherRow> { Lit(3, 0, 3f), R("wait", "wait", false, 1f, 0, 0) };
        st.Decide(rows, GF(0f), P); st.NoteEnd("detonate:1,0", 0, "물러남", 4f, P);
        p = st.Decide(rows, GF(10f), P); st.NoteEnd("detonate:1,0", 0, "물러남", 14f, P);
        var p3 = st.Decide(rows, GF(20f), P);
        var p4 = st.Decide(rows, GF(311f), P);
        Program.Check(p.Rule == "R6x-터뜨려엶" && p3.Rule != "R6x-터뜨려엶" && p4.Rule == "R6x-터뜨려엶", "C5 F4: at most 2 starts per cluster in 5 minutes");
        // a real failure of the skill (not a refusal) is a failure of the target
        st = new GatherScriptState(1);
        st.Decide(new List<GatherRow> { Lit(3, 0, 3f), R("wait", "wait", false, 1f, 0, 0) }, GF(0f), P);
        st.NoteEnd("detonate:1,0", 1, "치는 자리로 못 감: 길 없음", 1f, P);
        Program.Check(st.FailsInRow == 1, "C5: a DetonateSkill that failed after the judge counts as the target's failure");
        // the upward note (232)
        Program.Check(Src("../Scripts/Core/AIGatherScript.cs").Contains("(그중 {pick.NDetonate}개는 터뜨려 열 수 있음)"), "3절: the upward note says how many may be lit open");
        // the switch: off wins, then on, else the default (DetonateDefaultOn false until the live run)
        Program.Check(!AIDetonateRules.AutoOn(false, false, false) && AIDetonateRules.AutoOn(false, true, false) && !AIDetonateRules.AutoOn(false, true, true) && AIDetonateRules.AutoOn(true, false, false) && !AIDetonateRules.AutoOn(true, false, true),
            "C5: detonate.off wins, detonate.on turns it on, else the default");
        Program.Check(AIDetonateRules.ClusterKey(new List<(int x, int y)> { (2, 1), (0, 3), (0, 1) }) == "cluster:0,1", "F4: the cluster key is its first cell sorted (x, then y)");
        string dec = Src("AIDecisions.cs"), gs = Src("AIBrain.GatherScript.cs"), act = Src("AIActions.cs"), det = Src("AIDetonate.cs");
        // 실기 12판 뒤 기본 켬(사용자 결정 "켜"): on with no file, detonate.off really turns it off (also over detonate.on)
        Program.Check(dec.Contains("public const bool DetonateDefaultOn = true;") && dec.Contains("\"detonate.on\"") && dec.Contains("\"detonate.off\"")
            && AIDetonateRules.AutoOn(true, false, false) && !AIDetonateRules.AutoOn(true, false, true) && !AIDetonateRules.AutoOn(true, true, true),
            "C5 (12판 뒤): on by default; detonate.off turns it off, over detonate.on too");
        {
            int test = dec.IndexOf("Test = test;"), offRead = dec.IndexOf("detOffFile = File.Exists(Path.Combine(Dir, \"detonate.off\"))"), use = dec.IndexOf("detOn = AIDetonateRules.AutoOn(DetonateDefaultOn, detOnFile, detOffFile);");
            Program.Check(test > 0 && offRead > test && use > offRead && dec.Contains("if (detOn != DetonateAuto || !_detLogged) { DetonateAuto = detOn;"),
                "C5 (12판 뒤): detonate.off is read every refresh with or without testcmds.on, and it is what DetonateAuto (the gather rows' switch) follows");
        }
        Program.Check(gs.Contains("if (r.Explosive && t.kind == \"dig\" && t.exploreDig == 0 && AITestSwitches.DetonateAuto)") && gs.Contains("c = AIDetonate.ScriptCandidate(c, row.DetonateKey, row.ClusterKey);"),
            "C5 S9: only a dig row may be lit open; R6x's pick starts the DetonateSkill");
        Program.Check(act.Contains("[\"detonate\"] = new AIAction { Make = c => new DetonateSkill(c.tile)"), "C5: the detonate action");
        Program.Check(det.Contains("if (overflow) { why = \"무리가 읽은 범위 밖까지 이어짐\"; return false; }") && det.Contains("DETONATE drops t=+"), "R5: an overflowing cluster is no row; 5-2 the drops line");
        // 실기 12판 E1b (2448.3 R6a mine:-85,30 → 2449.4 캐기 DONE → 2449.5 R6x on cluster:-78,34, tries 1/2, the warning, 2450.9 goal done):
        // right after a target ended well its drop is not seen yet — no R6x then, the script waits (no warning, no try)
        {
            var e1b = new GatherScriptState(1);
            var ore = R("mine", "mine:-85,30", true, 4.1f, -85, 30);
            var behind = Lit(-77, 35, 12f, "cluster:-78,34"); behind.DetonateKey = "detonate:-78,35"; behind.Walk = 12; behind.Walls = 2;
            var waitRow = R("wait", "wait", false, 1f, 0, 0);
            var r1 = new List<GatherRow> { ore, behind, waitRow };
            var q1 = e1b.Decide(r1, GF(2448.3f), P);
            Program.Check(K(r1, q1) == "mine:-85,30" && q1.Rule.StartsWith("R6a"), "12판 E1b: the plain ore first (as in the live run): " + q1.Rule);
            e1b.NoteEnd("mine:-85,30", 0, "벽 (-85,30) 부숨 · 가방 Mushroom +1", 2449.4f, P);
            var r2 = new List<GatherRow> { behind, waitRow };
            var q2 = e1b.Decide(r2, GF(2449.5f), P);
            Program.Check(q2.Rule == "R6x-캔것기다림" && K(r2, q2) == "wait" && !q2.Detonate && e1b.DetonateTriesIn("cluster:-78,34", 2449.5f) == 0,
                "12판 E1b: 0.1 s after the mine ended well, with only the lit-open way left, the script waits for the drop — no R6x, no warning, no try spent: " + q2.Rule);
            var drop = R("pickup", "pickup:-85,30", true, 3f, -85, 30);
            var r3 = new List<GatherRow> { behind, drop, waitRow };
            var q3 = e1b.Decide(r3, GF(2450.0f), P);
            Program.Check(K(r3, q3) == "pickup:-85,30" && !q3.Detonate, "12판 E1b: once the drop is seen it is taken (R6a), not the lit-open way: " + q3.Rule);
            var q4 = e1b.Decide(r2, GF(2452.6f), P);
            Program.Check(q4.Rule == "R6x-터뜨려엶" && q4.Detonate, "12판 E1b: when nothing came 3 s after, the lit-open way is taken as before: " + q4.Rule);
            var noDone = new GatherScriptState(1);
            Program.Check(noDone.Decide(r2, GF(10f), P).Rule == "R6x-터뜨려엶", "12판 E1b: with no target just ended the hold does not apply (E1)");
        }
        // 반영 2 (앞 검수 5): the limits are the character's — a new goal's state shares them (ShareLimits), so they are not counted again
        var lim = new DetonateLimits();
        var g1 = new GatherScriptState(1); g1.ShareLimits(lim);
        var lr = new List<GatherRow> { Lit(3, 0, 3f), R("wait", "wait", false, 1f, 0, 0) };
        g1.Decide(lr, GF(0f), P); g1.NoteEnd("detonate:1,0", 1, "안 침: 적이 6.0칸(한도 8칸)", 1f, P);
        var g2 = new GatherScriptState(2); g2.ShareLimits(lim);   // the next goal of the same character
        var pg2 = g2.Decide(lr, GF(5f), P);
        Program.Check(g2.DetonateOut("cluster:0,0", 30f) && pg2.Rule != "R6x-터뜨려엶", "반영 2: a cluster left out after a refused judge stays out when the goal changes");
        var g3 = new GatherScriptState(3); g3.ShareLimits(lim);
        g3.Decide(lr, GF(70f), P); g3.NoteEnd("detonate:1,0", 0, "물러남", 74f, P);
        var g4 = new GatherScriptState(4); g4.ShareLimits(lim);
        var pg4 = g4.Decide(lr, GF(80f), P);
        Program.Check(g4.DetonateTriesIn("cluster:0,0", 80f) == 2 && pg4.Rule != "R6x-터뜨려엶", "반영 2: two R6x picks of a cluster in 5 minutes over two goals reach the limit (no third)");
        var fresh = new GatherScriptState(5);
        Program.Check(fresh.DetonateTriesIn("cluster:0,0", 80f) == 0, "반영 2: a state with no shared limits (the tests, the frame's NewState) has its own");
        string gsb = Src("AIBrain.GatherScript.cs");
        Program.Check(gsb.Contains("public readonly DetonateLimits Det = new DetonateLimits();") && gsb.Contains("run.St = new GatherScriptState(seed); run.St.ShareLimits(run.Det);"),
            "반영 2: the brain gives every new gather state of the character its one DetonateLimits");
    }

    static void RunPrecheckAndFormat()
    {
        // ScriptRowPrecheck: all refusal branches and success
        bool outView = !AIDetonateRules.ScriptRowPrecheck(false, true, true, true, false, true, out string w1) && w1.Contains("시야 밖");
        bool blockedFront = !AIDetonateRules.ScriptRowPrecheck(true, false, true, true, false, true, out string w2) && w2.Contains("앞에 먼저 부술 벽");
        bool clusterUnseen = !AIDetonateRules.ScriptRowPrecheck(true, true, true, true, true, true, out string w3) && w3.Contains("무리 연결 범위");
        bool perimUnseen = !AIDetonateRules.ScriptRowPrecheck(true, true, true, true, false, false, out string w4) && w4.Contains("기지 판정 범위");
        bool noStand = !AIDetonateRules.ScriptRowPrecheck(true, true, false, false, false, true, out string w5) && w5.Contains("옆에 설 수 있는 칸");
        bool noRetreat = !AIDetonateRules.ScriptRowPrecheck(true, true, true, false, false, true, out string w6) && w6.Contains("물러날 자리");
        bool ok = AIDetonateRules.ScriptRowPrecheck(true, true, true, true, false, true, out string w7) && w7 == "";
        Program.Check(outView && blockedFront && clusterUnseen && perimUnseen && noStand && noRetreat && ok,
            $"DET precheck: outOfView={outView} frontWall={blockedFront} clusterUnseen={clusterUnseen} perimUnseen={perimUnseen} noStand={noStand} noRetreat={noRetreat} ok={ok}");

        // ClusterInView: never queries isExplosive on out-of-view cells and marks outOfView when RLink crosses view edge
        float rl = AIDetonateRules.RLink(AIDetonateRules.DefaultRadius);
        var boom = new HashSet<(int x, int y)> { (0, 0), (2, 0) };
        bool queriedOutOfView = false;
        var clPart = AIDetonateRules.ClusterInView(
            (0, 0),
            c => c.x <= 1 && Math.Abs(c.x) <= 5 && Math.Abs(c.y) <= 5,
            c => { if (c.x > 1) queriedOutOfView = true; return boom.Contains(c); },
            rl, AIDetonateRules.ScanRadius, out bool ovPart, out bool oovPart);
        bool clusterOutOfViewOk = oovPart && !ovPart && !queriedOutOfView && clPart.Count == 1;

        var clSeedOov = AIDetonateRules.ClusterInView(
            (0, 0),
            c => false,
            c => { queriedOutOfView = true; return true; },
            rl, AIDetonateRules.ScanRadius, out _, out bool oovSeed);
        bool seedOovOk = oovSeed && !queriedOutOfView && clSeedOov.Count == 1;

        var clFull = AIDetonateRules.ClusterInView(
            (0, 0),
            c => Math.Abs(c.x) <= 6 && Math.Abs(c.y) <= 6,
            c => boom.Contains(c),
            rl, AIDetonateRules.ScanRadius, out bool ovFull, out bool oovFull);
        bool clusterFullOk = !oovFull && !ovFull && clFull.Count == 2;

        // ClusterPerimeterInView: base check radius (rl + 1f) must be entirely in view
        bool perimMissing = !AIDetonateRules.ClusterPerimeterInView(clFull, rl + 1f, c => c.x <= 4 && c.x >= -4 && Math.Abs(c.y) <= 4);
        bool perimComplete = AIDetonateRules.ClusterPerimeterInView(clFull, rl + 1f, c => Math.Abs(c.x) <= 6 && Math.Abs(c.y) <= 6);

        // Dead-end pocket with standable neighbor (-1,0) but no retreat blocks precheck before DetonateSkill starts
        var deadBox = new HashSet<(int x, int y)> { (0, 0), (1, 0), (-3, 0) };
        for (int x = -6; x <= 1; x++) { deadBox.Add((x, 1)); deadBox.Add((x, -1)); }
        var deadWalk = Floor(deadBox);
        var lone = new List<(int x, int y)> { (0, 0) };
        bool deadRetreatFound = AIDetonateRules.PickStand(
            (0, 0), deadWalk, c => true,
            c => AIDetonateRules.PickRetreat(c, deadWalk, lone, AIDetonateRules.DSafe(AIDetonateRules.DefaultRadius), AIDetonateRules.MaxRetreatTiles, null),
            -1f, 0f, out _, out _);
        bool deadBlocked = !deadRetreatFound && !AIDetonateRules.ScriptRowPrecheck(true, true, true, deadRetreatFound, false, true, out string dw) && dw.Contains("물러날 자리");

        Program.Check(clusterOutOfViewOk && seedOovOk && clusterFullOk && perimMissing && perimComplete && deadBlocked,
            $"DET in-view cluster/perimeter & retreat precheck: oov={clusterOutOfViewOk} seed={seedOovOk} full={clusterFullOk} perim={perimMissing}/{perimComplete} dead={deadBlocked}");

        // Mid-run explosive stop wording & HardFail compatibility
        string atStart = AIDetonateRules.ExplosiveStopFor(0);
        string midRun = AIDetonateRules.ExplosiveStopFor(1);
        var st = new GatherScriptState(1);
        var rows = new List<GatherRow> { R("dig", "dig:5,5", true, 5f, 5, 5), R("wait", "wait", false, 1f, 0, 0) };
        st.Decide(rows, GF(0f), GatherScriptParams.Default);
        st.NoteEnd("dig:5,5", 1, midRun + " · 벽 1개 뚫음", 1f, GatherScriptParams.Default);
        Program.Check(atStart == AIExploreJudge.ExplosiveStopText && midRun == AIDetonateRules.ExplosiveMidStopText
            && atStart.Contains("시작하지 않음") && !midRun.Contains("시작하지 않음") && midRun.Contains("진행 중 다음 구간")
            && AIDetonateRules.IsExplosiveStop(atStart) && AIDetonateRules.IsExplosiveStop(midRun)
            && st.Excluded("dig:5,5", 20f) && st.Retries == 0,
            "DET mid-run stop: step 0 says '시작하지 않음', step >= 1 says mid-run stop, and GatherScript treats both as HardFail");

        // Detour length delta format (+4, -6, 0)
        Program.Check(AIDetonateRules.FormatDelta(4) == "+4" && AIDetonateRules.FormatDelta(-6) == "-6" && AIDetonateRules.FormatDelta(0) == "0",
            $"DET detour delta format: +4='{AIDetonateRules.FormatDelta(4)}', -6='{AIDetonateRules.FormatDelta(-6)}', 0='{AIDetonateRules.FormatDelta(0)}'");

        // Wiring in AIDetonate.cs and AITunnelSkill.cs
        string det = Src("AIDetonate.cs"), tsk = Src("AITunnelSkill.cs");
        string row = DetBody(det, "internal static bool ScriptRow(");
        int canSeeIdx = row.IndexOf("AIVision.CanSee(pos, w.p)", StringComparison.Ordinal);
        int expIdx = row.IndexOf("ExplosiveAt(server, tr, (w.p.x, w.p.y), rt)", StringComparison.Ordinal);
        bool canSeeBeforeExplosive = canSeeIdx >= 0 && expIdx > canSeeIdx;
        bool noBlockedCatchFallback = row.Contains("var blocked = AIObjects.BlockedInView(server, player, out _);")
            && !row.Contains("catch { blocked = new HashSet");
        bool rowWired = canSeeBeforeExplosive && noBlockedCatchFallback
            && row.Contains("AIDetonateRules.ClusterInView(")
            && row.Contains("AIDetonateRules.ClusterPerimeterInView(cl, rl + 1f, cellInView)")
            && row.Contains("AIDetonateRules.PickStand(")
            && row.Contains("AIDetonateRules.PickRetreat(")
            && row.Contains("AIDetonateRules.ScriptRowPrecheck(true, firstWallIsExplosive, hasStand, hasRetreat, clusterOutOfView, perimeterInView, out why)");
        Program.Check(rowWired
            && tsk.Contains("AIDetonateRules.ExplosiveStopFor(_steps)")
            && tsk.Contains("AIDetonateRules.FormatDelta(diff)"),
            $"DET wiring: ScriptRow checks CanSee before ExplosiveAt, removes BlockedInView catch fallback, and validates cluster/perimeter/retreat (canSeeFirst={canSeeBeforeExplosive} noCatch={noBlockedCatchFallback} rowWired={rowWired})");
    }

    // ---- 2차 C4 (3절): the way round explosive walls first, with or without detonate.on
    static void Run2C4()
    {
        string tun = Src("AITunnel.Job.cs"), tunSkill = Src("AITunnelSkill.cs"), prep = Src("AIBrain.Preparation.cs"), cand = Src("AIBrain.Candidates.cs"), act = Src("AIActions.cs");
        Program.Check(tun.Contains("if (noExplosive && f.Wall && cost >= 0 && ExplosiveObj(f.Object)) { sawExplosive = true; visited.Add(t); return -1; }") && tun.Contains("if (noExplosive) useShared = false;"),
            "C4: the plan option closes every explosive wall (cost -1) in its own local search, never the shared trees");
        Program.Check(prep.Contains("case PlanPolicy.NoExplosive: return NoExplosiveKey(k);") && prep.Contains("long k = PlanKey(target, policy);") && prep.Contains("BeginSinglePlan(target, noExplosive: true, maxFills: maxFills)"),
            "C4: the plan cache keeps each policy apart (its own key), a single search inside a build");
        {
            int a = cand.IndexOf("string risk = AIWallRisk.RouteText(plan, p => p.RiskText(server));");
            int b = cand.IndexOf("var round = PlanC(server, player, c.tile, out _, noExplosive: true);");
            int d = cand.IndexOf("c.digExplosive = risk != \"\";");
            Program.Check(a >= 0 && b > a && d > b && cand.Contains("if (risk != \"\")") && cand.Contains("c.digAvoidExplosive = true; risk = \"\";") && cand.Contains("TUNNEL avoid-explosive"),
                "C4: only a dig option whose way crosses an explosive wall is planned again with them closed; a way round is offered without the hazard fact");
        }
        Program.Check(act.Contains("AvoidExplosive = c.digAvoidExplosive,") && tunSkill.Contains("AITunnel.Plan(server, player, _target, out string why, allowEdge: wasFenced && _fw.Escaped ? _initAllowEdge : _allowEdge, walkOnly: WalkOnly, noExplosive: AvoidExplosive, closeWall: CloseWall, legHint: _trip?.Hint ?? _walkHint, banFill: BanFillNow, maxFills: RemainingMaxFills, extraAvoidZones: AvoidFled ? ExtraAvoidZonesNowFor(server, player, _target) : null);"),
            "C4: the dig walk keeps the explosive walls closed in every plan of its own (it walks the way it offered)");
    }

    // ---- 2차 원인 말하기 (사용자 결정 2026-11-13 "누구가 터뜨린 벽에 죽었다고 말하면"; 1차 설계 6절 S5): Src "detonated"
    static void Run2Cause()
    {
        var hits = new List<HurtHit>(); var marks = new List<BlastMark>();
        var m = AIDownCause.Mark(marks, 3, 0, "WallNaturalExplosiveBlock", 10f, false); m.By = "Grok"; m.BySure = true;
        var h = AIDownCause.Note(hits, marks, new HurtEvidence(), 1f, 0f, 10.4f, 60, 108, 48);
        Program.Check(h.Kind == "explosion" && h.Src == "detonated" && h.By == "Grok" && h.BySure, "S5: a drop on the mark of a wall Grok's own swing lit is Src 'detonated' with Grok, sure");
        var h2 = AIDownCause.Note(hits, marks, new HurtEvidence(), 1f, 0f, 11.5f, 48, 48, 0);
        Program.Check(h2.Src == "detonated" && h2.By == "Grok", "S5·검수 3: within the 2.5 s window a second blast-sized drop is put on the same lit wall (a chain, one blast landing twice)");
        string sentence = AIDownCause.Sentence(hits, 11.5f, "", 50);
        Program.Check(sentence.Contains("Grok이(가) 터뜨린 폭발성 벽 WallNaturalExplosiveBlock") && sentence.Contains("Grok이(가) 터뜨림"), "S5: the down's cause names who lit it (the chat line, the upper report's event, deaths.log)");
        var by = AIDownCause.By(hits, 11.5f);
        Program.Check(by.Count == 1 && by[0].Src == "detonated" && by[0].By == "Grok" && AIDownCause.ByJson(by, x => "\"" + x + "\"").Contains("\"lit_by\":\"Grok\",\"lit_how\":\"hit\""), "S5: d.by keeps who lit it (lit_by, lit_how hit)");
        // 검수 3: the window is the 1차 2.5 s from the wall's going, and a small drop (a hunger tick) or an arrow is not the blast
        hits.Clear(); marks.Clear();
        m = AIDownCause.Mark(marks, 3, 0, "WallNaturalExplosiveBlock", 10f, false); m.By = "Grok"; m.BySure = true;
        AIDownCause.Note(hits, marks, new HurtEvidence(), 1f, 0f, 10.4f, 60, 108, 48);
        h = AIDownCause.Note(hits, marks, new HurtEvidence { Hunger = 0 }, 1f, 0f, 12.0f, 2, 48, 46);
        Program.Check(h.Src != "detonated", "검수 3: a hunger tick 1.6 s after the blast is not put on the lit wall: " + h.Src);
        var arrow = new HurtEvidence(); arrow.Shots.Add("WoodArrowProjectile 1.0칸");
        h = AIDownCause.Note(hits, marks, arrow, 1f, 0f, 12.2f, 30, 46, 16);
        Program.Check(h.Src != "detonated", "검수 3: an arrow's drop in the window is not the blast: " + h.Src);
        h = AIDownCause.Note(hits, marks, new HurtEvidence(), 1f, 0f, 13.5f, 40, 46, 6);
        Program.Check(h.Src != "detonated", "검수 3: 3.5 s after the wall went the lit mark no longer explains a drop (2.5 s window)");
        // 검수 3: a name only next to the wall at first sight is not said as the one that lit it
        hits.Clear(); marks.Clear();
        m = AIDownCause.Mark(marks, 3, 0, "WallNaturalExplosiveBlock", 10f, false); m.By = "Gemini"; m.BySure = false;
        h = AIDownCause.Note(hits, marks, new HurtEvidence(), 1f, 0f, 10.4f, 108, 108, 0);
        string unsure = AIDownCause.Sentence(hits, 10.4f, "", 50);
        Program.Check(h.Src == "detonated" && !h.BySure && unsure.Contains("누가 쳤는지 확실치 않은 폭발성 벽") && unsure.Contains("곁에 Gemini이(가) 있었음") && !unsure.Contains("Gemini이(가) 터뜨린")
            && AIDownCause.ByJson(AIDownCause.By(hits, 10.4f), x => "\"" + x + "\"").Contains("\"lit_how\":\"near\""),
            "검수 3: a name from the body next to the wall is said as 'not sure who hit it, X was next to it' (lit_how near)");
        Program.Check(AIDownCause.DetonatedText("나", false, "W", "").Contains("곁에 내가 있었음") && AIDownCause.DetonatedText("나", true, "W", "").Contains("내가 터뜨린"),
            "검수 3: itself next to the wall is not 'I lit it' unless its own swing hit it");
        // a plain gone wall keeps the 1차 window and the one-drop use
        hits.Clear(); marks.Clear();
        AIDownCause.Mark(marks, 3, 0, "WallNaturalExplosiveBlock", 10f, false);
        h = AIDownCause.Note(hits, marks, new HurtEvidence(), 1f, 0f, 13.5f, 101, 108, 7);
        Program.Check(h.Src != "wall_gone" && h.Src != "detonated", "S5: a gone wall nobody was seen lighting keeps its 2.5 s window (1차)");
        Program.Check(!AIDownCause.ByJson(AIDownCause.By(hits, 13.5f), x => "\"" + x + "\"").Contains("lit_by"), "S5: d.by of another cause is as before (no lit_by)");
        // the blast entity of a lit cluster; the AI itself; nobody known
        var e = new HurtEvidence { BlastName = "ExplosiveWallExplosion", BlastDist = 1.2f, BlastBy = "" };
        h = AIDownCause.Classify(e, 1f, 90, 100, 10);
        Program.Check(h.Src == "detonated" && AIDownCause.LitBy(h.By) == "누군가가", "S5: an explosion of a cluster lit by someone not known: '누군가가 터뜨린'");
        e = new HurtEvidence { BlastName = "ExplosiveWallExplosion", BlastDist = 1.2f, BlastBy = "나" };
        Program.Check(AIDownCause.Classify(e, 1f, 90, 100, 10).Src == "detonated" && AIDownCause.LitBy("나") == "내가", "S5: its own lit wall: '내가 터뜨린'");
        e = new HurtEvidence { BlastName = "Bomb", BlastDist = 1.2f };
        Program.Check(AIDownCause.Classify(e, 1f, 90, 100, 10).Src == "explosion_near", "S5: another explosion stays explosion_near");
        string cb = Src("AICombat.cs"), det = Src("AIDetonate.cs");
        Program.Check(cb.Contains("bm.By = AIBlastWatch.LitByFor((kv.Key.x, kv.Key.y), AIAgent.Cur.Name, out bm.BySure);") && cb.Contains("if (!x.cameFromBomb) ev.BlastBy = AIBlastWatch.LitByNear(xp.x, xp.z, AIAgent.Cur.Name, out ev.BlastBySure);")
            && det.Contains("{ l.By = h.name; l.ByHow = \"친 쪽\"; l.BySure = true; }"),
            "S5: the vitals put who lit it on the gone wall's mark and on the blast near");
        Program.Check(det.Contains("AIBlastWatch.NoteHitter((_e.x, _e.y), AIAgent.Cur.Name, server);") && det.Contains("l.ByHow = \"곁에 있던 쪽(추정)\""),
            "S5: who lit it — the AI that swung (DetonateSkill, the probe), else the one body next to the wall at first sight (추정)");
    }

    // ---- 2차 C3 (2절): the dodge
    static void Run2C3()
    {
        // budget, guard
        Program.Check(Math.Abs(AIDetonateRules.DodgeBudget(2.3f) - 6.4f) < 1e-3 && AIDetonateRules.DodgeBudget(0.5f) == 0f,
            "2-3: budget 4.0 × (left − 0.4 − 0.3): a natural wall first seen with 2.3 s left gives 6.4 tiles; the desert wall's 0.5 s gives 0 (2-4)");
        Program.Check(Math.Abs(AIDetonateRules.DodgeLimit(3.5f) - 4.0f) < 1e-4 && Math.Abs(AIDetonateRules.DodgeLimit(0.5f) - 2.0f) < 1e-4,
            "F2: the guard = latest expected end − start + 0.5, at least 2.0 s");
        // skip order (2-1)
        Program.Check(AIDetonateRules.DodgeSkip(true, true, true, true) == "off" && AIDetonateRules.DodgeSkip(false, true, true, true) == "down"
            && AIDetonateRules.DodgeSkip(false, false, true, true) == "own-retreat" && AIDetonateRules.DodgeSkip(false, false, false, true) == "locked"
            && AIDetonateRules.DodgeSkip(false, false, false, false) == "",
            "2-1: the skips in order off, down, own DetonateSkill walking out (F1), the lock (G5); none: the dodge starts");
        // restarts (F2)
        Program.Check(AIDetonateRules.DodgeAgain(0, 0f) == AIDetonateRules.DodgeGo.Start && AIDetonateRules.DodgeAgain(1, 0.2f) == AIDetonateRules.DodgeGo.Wait
            && AIDetonateRules.DodgeAgain(1, 0.3f) == AIDetonateRules.DodgeGo.Start && AIDetonateRules.DodgeAgain(3, 1f) == AIDetonateRules.DodgeGo.Start
            && AIDetonateRules.DodgeAgain(4, 1f) == AIDetonateRules.DodgeGo.GiveUp,
            "F2: the first start, restarts 0.3 s apart, at most 3 restarts per cluster, then give-up");
        // the way out (2-3): one lit wall, several, G8
        var one = new List<(int x, int y)> { (0, 0) };
        var g1 = new List<AIDetonateRules.Group> { new AIDetonateRules.Group { Cells = one, DSafe = 3.75f } };
        var walk = Floor(new HashSet<(int x, int y)> { (0, 0) });
        var p = AIDetonateRules.PickDodge((-1, 0), walk, g1, 6.4f, null);
        Program.Check(p != null && p.Count == 3 && AIDetonateRules.GroupMargin(p[p.Count - 1].x, p[p.Count - 1].y, g1) >= 0f, "2-3: from 1 tile off a lone lit wall, 3 cells out to 3.75");
        Program.Check(AIDetonateRules.PickDodge((-1, 0), walk, g1, 2.4f, null) == null, "2-3: no way within the budget -> null (the greedy step then)");
        Program.Check(AIDetonateRules.PickDodge((-5, 0), walk, g1, 6.4f, null).Count == 0, "2-3: already out -> an empty way");
        var two = new List<AIDetonateRules.Group> { g1[0], new AIDetonateRules.Group { Cells = new List<(int x, int y)> { (-6, 0) }, DSafe = 3.75f } };
        var wall2 = Floor(new HashSet<(int x, int y)> { (0, 0), (-6, 0) });
        p = AIDetonateRules.PickDodge((-3, 0), wall2, two, 6.4f, null);
        bool clearBoth = p != null && p.Count > 0 && AIDetonateRules.GroupMargin(p[p.Count - 1].x, p[p.Count - 1].y, two) >= 0f;
        Program.Check(clearBoth, "2-3: between two lit clusters the way ends outside both (each with its D_safe)");
        // G8: a corridor that forks: the way that keeps farther from the lit wall wins at the same length
        var fork = new HashSet<(int x, int y)>();
        for (int x = -20; x <= 20; x++) for (int y = -20; y <= 20; y++) fork.Add((x, y));
        foreach (var c in new[] { (0, 0), (1, 0), (2, 0), (3, 0), (4, 0), (5, 0), (0, 1), (0, 2), (0, 3), (0, 4), (0, 5), (1, 1), (2, 2), (3, 3), (1, 2), (2, 1), (3, 2), (2, 3) }) fork.Remove(c);
        var lit = new List<AIDetonateRules.Group> { new AIDetonateRules.Group { Cells = new List<(int x, int y)> { (-1, -1) }, DSafe = 3.75f } };
        p = AIDetonateRules.PickDodge((0, 0), c => !fork.Contains(c), lit, 8f, null);
        float minM = float.MaxValue; if (p != null) foreach (var c in p) minM = Math.Min(minM, AIDetonateRules.MinDist(c.x, c.y, new List<(int x, int y)> { (-1, -1) }));
        Program.Check(p != null && p.Count > 0 && minM >= 1.41f, "G8: among ways of the same length the cells keep as far from the lit wall as they can");
        Program.Check(AIDetonateRules.GreedyDodge((-1, 0), walk, g1, out var gn) && AIDetonateRules.MinDist(gn.x, gn.y, one) > 1f, "2-3: the greedy step against the lit groups");
        Program.Check(AIDetonateRules.BlocksMove(-3.6f, 0f, 1f, 0f, g1, 0.1f) && !AIDetonateRules.BlocksMove(-3.6f, 0f, -1f, 0f, g1, 0.1f) && !AIDetonateRules.BlocksMove(-3.6f, 0f, 1f, 0f, new List<AIDetonateRules.Group>(), 0.1f),
            "2-2: the watch filter cuts a step toward a lit wall within its D_safe, not one away");
        // brain wait (F3, R7)
        Program.Check(AIDetonateRules.BrainWaitEnd(true, false, false, false) == "" && AIDetonateRules.BrainWaitEnd(false, false, false, false) == "closed"
            && AIDetonateRules.BrainWaitEnd(true, true, false, false) == "combat" && AIDetonateRules.BrainWaitEnd(true, false, true, false) == "self-defence"
            && AIDetonateRules.BrainWaitEnd(true, false, false, true) == "down",
            "2-5 F3·R7: the wait holds while the area is open out of combat; it ends at the close, combat, self-defence (R7) or a down");
        // wiring
        string det = Src("AIDetonate.cs"), loop = Src("AIBrain.Loop.cs"), ss = Src("AIBrain.StepScript.cs"), pl = Src("AIPlanner.cs"), cmd = Src("AIBody.Commands.cs"), gate = Src("Core/AIPlanLockGate.cs");
        {
            int df = det.IndexOf("private static void DodgeFrame(");
            string frame = df < 0 ? "" : det.Substring(df, det.IndexOf("internal static void NoteDodged(", df) - df);
            int c1 = frame.IndexOf("AIBrain.CancelPendingChoices(\"폭발 피하기\");"), c2 = frame.IndexOf("AIBrain.StepScriptDropPicks(\"폭발 피하기\");"), c3 = frame.IndexOf("AIBody.StartSkill(server, player, new DodgeSkill(");
            Program.Check(c1 >= 0 && c2 > c1 && c3 > c2, "2-5 G6·R2: the dodge drops the waiting choices, the request in flight and the scripts' picks, then starts (StartSkill cancels the running skill, not Stop)");
            Program.Check(frame.Contains("cur is DetonateSkill && cur.Run == s.LockRun && cur.Status == SkillStatus.Running") && frame.Contains("DODGE skip"),
                "F1: only the own DetonateSkill running under its lock skips the dodge (one that failed hands the walk out to it: X12)");
        }
        Program.Check(det.Contains("if (s.LockKind == \"dodge\")") && det.Contains("DODGE deferred-dropped"), "F2: the stops deferred under the dodge lock are dropped at its end");
        Program.Check(det.Contains("if (cur is DodgeSkill && cur.Status == SkillStatus.Running && !AIBody.TailRunning) return move;") && det.Contains("src={src}"),
            "2-2: the watch filter holds for every skill but the dodge's own walk; the line says own|watch");
        Program.Check(det.Contains("var res = Finish(st,") && det.IndexOf("AIDetonate.Unlock(server, player, now, why);") > det.IndexOf("var res = Finish(st,"), "F1: the dodge ends first, then the lock goes");
        Program.Check(det.Contains("AIDetonateRules.DodgeLimit(") && det.Contains("if (joined && lits.Count > 0) SetLimit(lits);"), "R3: a cluster that joins counts the guard again");
        Program.Check(loop.Contains("bool blastWait = AIDetonate.BrainWait(_inCombat || CombatModeOn, _sd, hpNow <= 0);") && loop.Contains("if (!_needCall || blastWait || now < _retryAt) return;")
            && ss.Contains("if (AIDetonate.Waiting) return;")
            && loop.IndexOf("bool blastWait") < loop.IndexOf("StepScriptApply(server, player, now);")
            && loop.IndexOf("if (!_needCall || blastWait || now < _retryAt) return;") < loop.IndexOf("BeginPreparation(server, player, now, _needReason,"),
            "2-5 F3: blast wait holds both script application and new preparation while preserving the pending request");
        Program.Check(loop.IndexOf("SelfDefence(server, player, now);") < loop.IndexOf("bool blastWait"), "F3: self-defence runs before the wait (it is not held)");
        Program.Check(!gate.Contains("detonate.on, off by default"), "4-1: the plan lock gate's comment names the dodge too");
        Program.Check(cmd.Contains("FailAfterSwing = parts.Length >= 5 && parts[4].ToLowerInvariant() == \"failswing\"") && det.Contains("if (FailAfterSwing)"), "X12: the TEST ONLY 'detonate x z failswing'");
        Program.Check(det.Contains("bool otherLit = !AITestSwitches.DodgeOff && AIBlastWatch.InsideAny(pos.x, pos.z, _plan.Cluster);"), "2-1: the DetonateSkill walk out also clears another cluster lit meanwhile");
    }

    // ---- 2차 C2 (1-1): the watch of lit walls
    static void Run2C2()
    {
        float rl = AIDetonateRules.RLink(2f);
        var line3 = new HashSet<(int x, int y)> { (0, 0), (2, 0), (4, 0) };
        var cl = AIDetonateRules.Cluster((0, 0), c => line3.Contains(c), rl, 10, out bool of, out int hops);
        Program.Check(cl.Count == 3 && hops == 2 && !of, "C2: three walls 2 apart in a line, lit at the end: cluster 3, chain depth 2 (X4 'BLAST lit hops=2')");
        cl = AIDetonateRules.Cluster((2, 0), c => line3.Contains(c), rl, 10, out of, out hops);
        Program.Check(cl.Count == 3 && hops == 1, "C2: lit in the middle: depth 1");
        cl = AIDetonateRules.Cluster((0, 0), c => c.Equals((0, 0)), rl, 10, out of, out hops);
        Program.Check(cl.Count == 1 && hops == 0, "C2: a lone wall: depth 0");
        // the time left (G1, R1): the game's timer when it is running and not above anticipation − since + 0.1
        float left = AIDetonateRules.BlastLeft(true, true, 2.3f, 2.5f, 0f, out bool used);
        Program.Check(used && Math.Abs(left - 2.3f) < 1e-4, "G1: a running timer read 2.3 at first sight is taken as it is");
        left = AIDetonateRules.BlastLeft(true, true, 2.3f, 2.5f, 0.5f, out used);
        Program.Check(!used && Math.Abs(left - 1.8f) < 1e-4, "R1: 0.5 s after first sight a read of 2.3 (> 2.5 − 0.5 + 0.1) is a stopped or wrong value: the estimate 1.8");
        left = AIDetonateRules.BlastLeft(false, false, -1f, 2.5f, 0f, out used);
        Program.Check(!used && Math.Abs(left - 2.3f) < 1e-4, "G1: no read: the estimate anticipation − since − 0.2");
        left = AIDetonateRules.BlastLeft(true, false, 1f, 2.5f, 0f, out used);
        Program.Check(!used, "G1: a timer not running is not read");
        left = AIDetonateRules.BlastLeft(true, true, -0.5f, 2.5f, 0f, out used);
        Program.Check(!used, "G1: a value below 0 is not taken");
        Program.Check(AIDetonateRules.Estimate(0.7f, 1f) == 0f, "the estimate never goes below 0 (the desert wall)");
        Program.Check(Math.Abs(AIDetonateRules.ExpectedAfter(2.3f, 2) - (2.3f + 0.62f + 0.6f)) < 1e-4, "1-1: expected end = left + 0.31 × hops + 0.6");
        // G2: closed walls
        Program.Check(!AIDetonateRules.Reopens(true, false) && AIDetonateRules.Reopens(true, true) && AIDetonateRules.Reopens(false, false),
            "G2: the same entity still lit is not opened again; state 0 seen there, or another entity (hit anew), opens it");
        // R4 and the end
        Program.Check(AIDetonateRules.WatchEnd(1, 0, 4.3f, 0f, 4.2f, false, 0f) == AIDetonateRules.End.Quiet && AIDetonateRules.WatchEnd(1, 0, 4.3f, 0f, 4.2f, true, 0.4f) == AIDetonateRules.End.Running,
            "R4: quiet after T_wait, but not while the lit wall's own timer still runs with time left");
        Program.Check(AIDetonateRules.WatchEnd(3, 3, 3.2f, 2.7f, 4.2f, false, 0f) == AIDetonateRules.End.Running && AIDetonateRules.WatchEnd(3, 3, 3.3f, 2.8f, 4.2f, false, 0f) == AIDetonateRules.End.Running
            && AIDetonateRules.WatchEnd(3, 3, 3.5f, 2.8f, 4.2f, false, 0f) == AIDetonateRules.End.AllGone,
            "1-1: all gone -> closed 0.6 s after the last one");
        Program.Check(Math.Abs(AIDetonateRules.TWait(2.5f) - 4.2f) < 1e-4 && Math.Abs(AIDetonateRules.TWait(5f) - 6f) < 1e-4, "1-1: T_wait = max(anticipation, 3.2) + 1.0");
        // wiring
        string det = Src("AIDetonate.cs"), mem = Src("AIMemory.cs"), dec = Src("AIDecisions.cs");
        Program.Check(det.Contains("em.CreateEntityQuery(ComponentType.ReadOnly<ExplodeStateCD>(), ComponentType.ReadOnly<TileCD>(), ComponentType.ReadOnly<LocalTransform>())"),
            "1-1: only the tile entities that carry ExplodeStateCD are read (not every TileCD; TileCD keeps exploding enemies out)");
        Program.Check(det.Contains("if (Time.frameCount == _frame) return;") && det.Contains("now - _last < AIDetonateRules.WatchEvery"), "1-1: read at most once a frame and every 0.1 s, for every character");
        Program.Check(det.Contains("server.Time.ElapsedTime") && det.Contains("GetRemainingTime(simNow)") && !det.Contains("GetRemainingTime(now)"), "G1 (fix13): the game's timer is read with the simulation clock; the watch's own spans with the server world clock");
        Program.Check(mem.Contains("AIBlastWatch.Clear();") && det.Contains("if (!ReferenceEquals(server, _world)) { Clear();"), "G3: another world empties the watch");
        Program.Check(det.Contains("if (!AITestSwitches.DodgeOff) { AIBlastWatch.Update(server); DodgeFrame(server, player, now, hp); }") && dec.Contains("\"dodge.off\""), "2-8: dodge.off turns the watch off");
        Program.Check(det.Contains("BLAST lit (") && det.Contains("BLAST close (") && det.Contains("BLAST pre (") && det.Contains("left={(left >= 0f && running ?") && det.Contains("est={AIDetonateRules.Estimate("),
            "6-4: BLAST lit (left= read, est=), close, pre lines");
    }

    // ---- 검수 반영 (detonate2-impl-1-review): 1 the watch's cap and R4 on the checked value
    static void RunReview1()
    {
        Program.Check(Math.Abs(AIDetonateRules.WatchCap(2.5f, 0, 4.2f) - 6.7f) < 1e-4 && Math.Abs(AIDetonateRules.WatchCap(2.5f, 2, 4.2f) - 7.32f) < 1e-4,
            "검수 1: a lit cluster closes at the latest at anticipation + 0.31 × hops + T_wait from first sight (6.7 s natural, no chain)");
        // a timer stuck at 2.3 (it does not count down): from 0.5 s on it fails R1, so R4 does not hold the quiet end
        AIDetonateRules.BlastLeft(true, true, 2.3f, 2.5f, 4.3f, out bool used);
        Program.Check(!used && AIDetonateRules.WatchEnd(1, 0, 4.3f, 0f, 4.2f, used, 2.3f) == AIDetonateRules.End.Quiet,
            "검수 1: a stuck timer value fails R1 and no longer keeps the cluster open (quiet at T_wait)");
        string det = Src("AIDetonate.cs");
        Program.Check(det.Contains("l.TimerRunning = l.LeftRead && l.Left > 0f;   // 검수 반영 1") && det.Contains("since >= AIDetonateRules.WatchCap(l.Ant, l.Hops, l.TWait)") && det.Contains("\"quiet-cap\""),
            "검수 1: R4 waits on the R1-checked value only; every cluster is closed at its cap (BLAST close result=quiet-cap)");
        Program.Check(det.Contains("if (AITestSwitches.DodgeOff) s.Dodged.Clear();"), "검수 9: dodge.off ends a brain wait on clusters the stopped watch still lists");
        // 2: the way round explosive walls — its own cost in the gather rows, and a length limit
        Program.Check(AIDetonateRules.AvoidWayOk(30, 10) && !AIDetonateRules.AvoidWayOk(31, 10) && AIDetonateRules.AvoidExtraTiles == (int)GatherScriptState.DetonateCostTiles,
            "검수 2: a way round at most 20 tiles longer than the plain one is offered (the same 20 as the lighting's extra cost); a longer one keeps the hazard fact (Explosive)");
        string cand = Src("AIBrain.Candidates.cs"), gs = Src("AIBrain.GatherScript.cs");
        Program.Check(cand.Contains("if (round != null && AIDetonateRules.AvoidWayOk(round.path.Count, plan.path.Count)) { c.digAvoidExplosive = true; risk = \"\";") && cand.Contains("\"too-long\"")
            && gs.Contains("if (t.kind == \"dig\" && t.digAvoidExplosive && prepared.Context.Plans.TryGetValue(NoExplosiveKey(") && gs.IndexOf("t.digAvoidExplosive && prepared.Context.Plans") > gs.IndexOf("r.Walk = planned.plan.path.Count;"),
            "검수 2: a dig on the way round is costed by that way (Walk / Walls of the NoExplosiveKey plan), not by the short way through the walls");
        // 4: an overflowing cluster (2-4) and the move filter's failures
        var east = new List<(int x, int y)>(); for (int i = 0; i <= 32; i += 2) east.Add((i, 0));
        var od = AIDetonateRules.OverflowDir((0, 0), east, AIDetonateRules.WatchScan);
        Program.Check(Math.Abs(od.x - 1f) < 1e-4 && Math.Abs(od.y) < 1e-4 && AIDetonateRules.OverflowDir((0, 0), new List<(int x, int y)> { (0, 0), (2, 0) }, AIDetonateRules.WatchScan) == (0f, 0f),
            "검수 4 (2-4): a chain going on east past the read square overflows east; a small cluster none");
        Program.Check(AIDetonateRules.TowardOverflow((0, 0), (1, 0), od) && !AIDetonateRules.TowardOverflow((0, 0), (-1, 0), od) && !AIDetonateRules.TowardOverflow((0, 0), (0, 1), od),
            "검수 4 (2-4): the dodge's way takes no cell toward the overflow side (away or sideways only)");
        var walk = Floor(new HashSet<(int x, int y)> { (0, 0), (2, 0), (4, 0) });
        var g = new List<AIDetonateRules.Group> { new AIDetonateRules.Group { Cells = new List<(int x, int y)> { (0, 0), (2, 0), (4, 0) }, DSafe = 3.75f } };
        var way = AIDetonateRules.PickDodge((3, 1), walk, g, 8f, c => AIDetonateRules.TowardOverflow((3, 1), c, (1f, 0f)));
        bool west = way != null && way.Count > 0; if (west) foreach (var c in way) if (c.x > 3) west = false;
        Program.Check(west, "검수 4 (2-4): with the cluster overflowing east the way out never goes east");
        Program.Check(det.Contains("AIDetonateRules.WatchScan, out l.Overflow, out l.Hops);") && det.Contains("ov.Exists(d => AIDetonateRules.TowardOverflow(here0, c, d))"),
            "검수 4 (2-4): the watch reads 30 tiles for its cluster; the dodge avoids the overflow side");
        string gs2 = Src("AIBrain.GatherScript.cs");
        Program.Check(AIDetonateRules.HeldByBlast(1, "dig:3,0", 10f, 12.5f) && !AIDetonateRules.HeldByBlast(1, "dig:3,0", 10f, 13.5f) && !AIDetonateRules.HeldByBlast(1, "detonate:1,0", 10f, 11f) && !AIDetonateRules.HeldByBlast(0, "dig:3,0", 10f, 11f) && !AIDetonateRules.HeldByBlast(1, "dig:3,0", -99f, 11f),
            "반영 2 R-a: only a failure within 3 s of a cut by the blast move filter counts as cancelled — not a cut long before, never the script's own DetonateSkill (its refused judge still leaves the cluster out 60 s)");
        Program.Check(det.Contains("s.BlastBlockAt = now;") && gs2.Contains("if (AIDetonateRules.HeldByBlast(endStatus, s.Key, AIDetonate.BlastBlockAt, now)) { endStatus = 2;"),
            "검수 4 (6): a skill the blast move filter held, that then failed, is no failure of the gather script (counted as cancelled)");
    }

    // ---- 2차 C1 (detonate2-design 4-2): the base judge's natural objects
    static void Run2C1()
    {
        // PlacedByPeople(hasInv, canCraft, door, craftable, crop, naturalMark, critter)
        Program.Check(AIDetonateRules.PlacedByPeople(true, false, false, false, false, false, false) && AIDetonateRules.PlacedByPeople(false, true, false, false, false, false, false)
            && AIDetonateRules.PlacedByPeople(false, false, true, false, false, false, false) && AIDetonateRules.PlacedByPeople(false, false, false, true, false, false, false)
            && AIDetonateRules.PlacedByPeople(false, false, false, false, true, false, false),
            "C1: a chest, a station, a door, anything someone can make (a torch), a crop on tilled ground — each alone is placed by people (D5 a·b)");
        Program.Check(!AIDetonateRules.PlacedByPeople(false, false, false, false, false, true, false) && !AIDetonateRules.PlacedByPeople(false, false, false, false, false, false, false),
            "C1: a natural mark alone (a mushroom root, a destructible) or nothing known is nature — no refusal (D5 c)");
        Program.Check(AIDetonateRules.PlacedByPeople(true, false, false, false, false, true, false) && AIDetonateRules.PlacedByPeople(false, false, false, true, false, true, false),
            "C1 G11: a natural mark loses to any of the five (a dungeon chest with a destructible mark is still refused)");
        Program.Check(!AIDetonateRules.PlacedByPeople(false, false, false, true, false, false, true), "C1: a critter (a firefly) is out first, even when its id were craftable");
        string det = Src("AIDetonate.cs"), obj = Src("AIObjects.cs"), mem = Src("AIMemory.cs");
        Program.Check(det.Contains("BuiltWall(server, tr, t, craftable, out ObjectID wid) ? $\"지은 벽 {wid}\"") && det.Contains("$\"놓인 물체 {pid}\""),
            "C1 G11: built walls (a wall id someone can make) within reach + 1 refuse too; the judge line names the ObjectID");
        Program.Check(obj.Contains("public static Dictionary<int2, ObjectID> PlacedByPeopleInView(") && obj.Contains("AIDetonateRules.PlacedByPeople(") && obj.Contains("_craftable = null;"),
            "C1: the placed objects in view go through the Core rule; the craftable catalog is built once per world (ClearMemory)");
        Program.Check(mem.Contains("AIObjects.ClearMemory();"), "C1: another world clears the objects' memory (AIMemory.Ensure)");
    }

    // ---- fix13 (기준판 13 live-result.md 결함 1): the timer's clock, the fresh-sight floor, the farthest way, the down, the cause
    static void RunFix13()
    {
        // the simulation clock from the tick (L8: attacker tick 66600 ≈ server t 3332.41 − the 2.2 s lag)
        Program.Check(Math.Abs(AIDetonateRules.SimSeconds(66604, 20) - 3330.2) < 1e-6 && AIDetonateRules.SimSeconds(5, 0) < 0,
            "fix13: the simulation clock from the server tick is ticks / tick rate (no rate: not known)");
        // L8 (1,77): read 0.24 at first sight, the watch's last read 0.1 s before (BLAST pre at 3436.4) — the wall cannot have
        // burnt 2.2 s already: the read is a wrong clock (skew), the estimate is used
        float left = AIDetonateRules.BlastLeft(true, true, 0.24f, 2.5f, 0f, 0.1f, out bool used, out bool skew);
        Program.Check(skew && !used && Math.Abs(left - 2.3f) < 1e-4, "fix13 L8: a fresh wall read 0.24 (lit within 0.1 s) is skew: the estimate 2.3");
        left = AIDetonateRules.BlastLeft(true, true, 2.36f, 2.5f, 0f, 0.1f, out used, out skew);
        Program.Check(!skew && used && Math.Abs(left - 2.36f) < 1e-4, "fix13: a read that fits the fresh sight (2.36 of 2.5, lit within 0.1 s) is taken as it is");
        left = AIDetonateRules.BlastLeft(true, true, 0.24f, 2.5f, 0f, -1f, out used, out skew);
        Program.Check(!skew && used && Math.Abs(left - 0.24f) < 1e-4, "fix13: a wall not seen fresh (lit before the watch read, or no read before) keeps its read — it may really be late");
        left = AIDetonateRules.BlastLeft(true, true, 1.0f, 2.5f, 1.0f, 0.1f, out used, out skew);
        Program.Check(skew && !used && Math.Abs(left - 1.3f) < 1e-4, "fix13: 1 s after a fresh sight a read of 1.0 is under the floor 1.25 (2.5 − 1.0 − 0.1 − 0.15): skew, the estimate 1.3");
        left = AIDetonateRules.BlastLeft(true, true, 1.3f, 2.5f, 1.0f, 0.1f, out used, out skew);
        Program.Check(!skew && used && Math.Abs(left - 1.3f) < 1e-4, "fix13: 1 s after a fresh sight a read of 1.3 fits (floor 1.25, R1 top 1.6)");
        Program.Check(Math.Abs(AIDetonateRules.EndLeft(0.24f, 2.5f, 0f) - 2.3f) < 1e-4 && Math.Abs(AIDetonateRules.EndLeft(2.4f, 2.5f, 0f) - 2.4f) < 1e-4,
            "fix13: the end the dodge's guard counts from is never before the estimate (L8: guard +2.0 s, blast +2.46 s)");
        Program.Check(AIDetonateRules.DodgeLimit(AIDetonateRules.ExpectedAfter(AIDetonateRules.EndLeft(0.24f, 2.5f, 0f), 2)) > 2.46f + 0.6f,
            "fix13 L8: with a short read the guard still comes after the last blast (+2.46 s) and its damage");

        // the farthest way when no way gets out in time (2-6)
        float rl = AIDetonateRules.DSafe(2f);
        var lit = new List<(int x, int y)> { (0, 0) };
        var groups = new List<AIDetonateRules.Group> { new AIDetonateRules.Group { Cells = lit, DSafe = rl } };
        var open = Floor(new HashSet<(int x, int y)>(lit));
        var p = AIDetonateRules.PickDodgeFarthest((-1, 0), open, groups, 3, null);
        Program.Check(p != null && p.Count == 3 && p[2].Equals((-4, 0)), "fix13 2-6: 3 steps on open ground go straight away to the farthest cell (-4,0)");
        Program.Check(AIDetonateRules.PickDodge((-1, 0), open, groups, AIDetonateRules.DodgeBudget(0.24f), null) == null,
            "fix13: with 0.24 s left the budget gives no way out (cannot-clear) — the farthest way is what is left");
        // a pocket (L8 꼴): the body at (-1,1) with walls west and north; the way out goes east past the lit wall
        var pocket = new HashSet<(int x, int y)>(lit) { (-2, 1), (-2, 0), (-2, 2), (-1, 2), (0, 2), (-1, -1), (-2, -1) };
        var pw = Floor(pocket);
        p = AIDetonateRules.PickDodgeFarthest((-1, 1), pw, groups, 6, null);
        Program.Check(p == null, "fix13 2-6: in a pocket whose only exits pass the lit wall the farthest way is none (no cell more than 0.25 closer than here) — the greedy push is left");
        var side = new HashSet<(int x, int y)>(lit) { (-1, 1), (-1, -1) };
        p = AIDetonateRules.PickDodgeFarthest((-1, 0), Floor(side), groups, 3, null);
        Program.Check(p != null && p[p.Count - 1].Equals((-4, 0)), "fix13 2-6: a corridor straight back is walked to its farthest cell in the steps there are");
        p = AIDetonateRules.PickDodgeFarthest((-1, 0), open, groups, 0, null);
        Program.Check(p == null, "fix13: no steps, no way");
        Program.Check(AIDetonateRules.FarSteps(0.24f) == 3 && AIDetonateRules.FarSteps(2f) == 8 && AIDetonateRules.FarSteps(9f) == AIDetonateRules.ScanRadius,
            "fix13: the farthest search walks at least 3 steps, else 4 tiles a second of the time left, at most the read square");

        // the cause: a wall's own blast (cameFromExplosive false) of a lit cluster, with an enemy next to the AI (L8)
        var e = new HurtEvidence { BlastName = "ExplosiveWallExplosion", BlastDist = 1.7f, BlastBy = "", FoeName = "MushroomBrute", FoeDist = 1.3f };
        var h = AIDownCause.Classify(e, 1f, 90, 69, 0);
        Program.Check(h.Src == "detonated" && AIDownCause.DetonatedText(h.By, h.BySure, h.Name, "").Contains("누군가가 터뜨린 폭발성 벽"),
            "fix13 L8: the blast of a lit cluster nobody is sure of, an enemy next to the AI — '누군가가 터뜨린 폭발성 벽'");

        // wiring
        string det = Src("AIDetonate.cs"), cb = Src("AICombat.cs");
        Program.Check(det.Contains("GetField(\"ElapsedNetworkTime\"") && det.Contains("AIDetonateRules.SimSeconds(nt.ServerTick.TickIndexForValidTick, r.SimulationTickRate)") && det.Contains("GetRemainingTime(simNow)"),
            "fix13: the timer is read with NetworkTime.ElapsedNetworkTime (else tick / rate), not the world clock");
        Program.Check(det.Contains("_litLast.Contains(c) ? -1f : sinceLastRead") && det.Contains("clock={_clock} lag={_lag:F2} fresh=") && det.Contains("BLAST skew ("),
            "fix13: a wall lit at the last read is no fresh sight; the lit line names the clock, the lag and the fresh gap; a skew is logged");
        Program.Check(det.Contains("AIDetonateRules.ExpectedAfter(AIDetonateRules.EndLeft(l.Left, l.Ant, since), l.Hops)") && det.Contains("AIDetonateRules.ExpectedAfter(AIDetonateRules.EndLeft(l.Left, ant, 0f), l.Hops)"),
            "fix13: the expected end (the dodge's guard) never comes before the estimate");
        Program.Check(det.Contains("_path = AIDetonateRules.PickDodgeFarthest((here.x, here.y), walkable, baseGroups, far, avoid);") && det.Contains("DODGE farthest to ("),
            "fix13 2-6: no way out in time: the dodge walks to the farthest reachable cell (DODGE farthest)");
        Program.Check(det.Contains("Math.Max(0, em.GetComponentData<HealthCD>(player).health) : -1;"), "fix13: a down that reads below 0 (L8 69 -> -21) is down (no dodge restarts while down)");
        Program.Check(cb.Contains("if (!x.cameFromBomb) ev.BlastBy = AIBlastWatch.LitByNear("), "fix13: a wall's own blast (no cameFromExplosive) is looked up among the lit clusters; a bomb is not");
    }

    static int CountOf(string src, string call) { int n = 0, i = 0; while ((i = src.IndexOf(call, i, StringComparison.Ordinal)) >= 0) { n++; i += call.Length; } return n; }
    static string DetBody(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal);
        if (i < 0) return "";
        int b = src.IndexOf('{', i), d = 0;
        for (int j = b; j < src.Length; j++) { if (src[j] == '{') d++; else if (src[j] == '}' && --d == 0) return src.Substring(i, j - i + 1); }
        return src.Substring(i);
    }
}
