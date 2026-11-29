// 아군 화살 오인 (2026-11-12): the cause of a health drop from the game's own damage record (AIDownCause.GameAttacker),
// and the projectiles that are a player's left out while PvP is off (AIShots). Live play 2026-11-12, SlimeBoss fight
// (investigation.md, Player.log copy): 16 drops were written "투사체 WoodArrowProjectile(보이지 않는 곳에서 쏜 것일 수 있음)"
// — the allies' arrows flying at the boss next to the AI —, while the PlayerRecentAttackersBuffer slot whose tick was the
// LastDamageTakenTimeCD tick named SlimeBoss at every one of them that was in the log.
using System;
using System.Collections.Generic;

public static class ArrowFixTests
{
    // Claude, line 55803 of the log copy: health 94 -> 64 at t=2960.3, damage tick 56761; the slots as the probe showed
    // them (the four it printed) plus four older ones; SlimeBoss 2.4 tiles away; a WoodArrowProjectile of the host (or
    // another AI) within 4 tiles. ServerTick: a frame or two after the hit.
    static HurtEvidence Boss(long dmgTick = 56761, long prev = 56724, long server = 56763)
    {
        var e = new HurtEvidence { Hunger = 80, DamageTick = dmgTick, PrevDamageTick = prev, ServerTick = server };
        long[] ticks = { 56502, 56539, 56576, 56613, 56650, 56687, 56724, 56761 };
        foreach (long t in ticks) e.Attackers.Add(new RecentAttacker { Tick = t, Kind = t == 56761 ? "enemy" : "gone", Name = t == 56761 ? "SlimeBoss" : "사라짐", Dist = t == 56761 ? 2.4f : -1f });
        return e;
    }
    static ShotSeen Arrow(int ownerPlayer = 1, int side = 1, float d = 1.6f) => new ShotSeen { Name = "WoodArrowProjectile", Dist = d, OwnerPlayer = ownerPlayer, Side = side };

    public static void Run()
    {
        // -- 1. the boss's tick matches, an ally's arrow is near
        var e1 = Boss();
        Program.Check(!AIShots.Add(e1, Arrow(), 0) && e1.Shots.Count == 0, "AF1a. PvP off: an arrow whose owner is a player (faction Player) is left out of the evidence");
        var h1 = AIDownCause.Classify(e1, 2960.3f, 30, 94, 64);
        string s1 = AIDownCause.Sentence(new List<HurtHit> { h1 }, 2960.3f, "SlimeBoss 2.4 hp1900", 80);
        Program.Check(h1.Kind == "enemy" && h1.Name == "SlimeBoss" && h1.Src == "game_attacker" && Math.Abs(h1.Dist - 2.4f) < 0.01f,
            $"AF1b. live 55803: the slot of the damage tick names SlimeBoss: the cause is the boss, from the game's record ({h1.Kind}:{h1.Name} {h1.Src})");
        Program.Check(s1.StartsWith("적 SlimeBoss의 공격(게임 피해 기록, 2.4칸)") && !s1.Contains("투사체") && !s1.Contains("WoodArrow"),
            $"AF1c. its sentence names the boss, no projectile ('{s1}')");
        var by1 = AIDownCause.By(new List<HurtHit> { h1 }, 2960.3f);
        Program.Check(by1.Count == 1 && by1[0].Kind == "enemy" && by1[0].Name == "SlimeBoss" && by1[0].Src == "game_attacker" && AIDownCause.FirstName(by1) == "SlimeBoss"
            && AIDownCause.Enemies(by1).Count == 1 && AIDownCause.ByLog(by1) == "by: [enemy:SlimeBoss 30x1]" && AIDownCause.ByJson(by1, ExpJson.S).Contains("\"src\":\"game_attacker\""),
            "AF1d. d.by / deaths.log: enemy SlimeBoss (kind enemy as before, so the bridge's memory graph counts the down for it)");
        // the arrow kept (PvP not read): the game's record still comes first
        var e1b = Boss();
        Program.Check(AIShots.Add(e1b, Arrow(), -1) && e1b.Shots.Count == 1 && e1b.Shots[0] == "WoodArrowProjectile 1.6칸(플레이어 편)" && e1b.PlayerShots == 1
            && AIDownCause.Classify(e1b, 2960.3f, 30, 94, 64).Src == "game_attacker",
            "AF1e. PvP not read: the player's arrow stays (as before, marked a player's), and the boss of the record still comes before it");
        // a slime blob that targets the AI within reach (live 46261, 46899, 46964: written AggressiveSlimeBlob, the record said SlimeBoss)
        var e1c = Boss(); e1c.FoeName = "AggressiveSlimeBlob"; e1c.FoeDist = 1.0f;
        var h1c = AIDownCause.Classify(e1c, 1f, 30, 94, 64);
        Program.Check(h1c.Name == "SlimeBoss" && h1c.Src == "game_attacker" && !AIDownCause.TakenMayCredit(h1c, "AggressiveSlimeBlob") && AIDownCause.TakenMayCredit(h1c, "SlimeBoss")
            && AIDownCause.TakenMayCredit(AIDownCause.Classify(new HurtEvidence { FoeName = "Caveling", FoeDist = 1f }, 1f, 9, 50, 41), "Caveling"),
            "AF1f. the record comes before a slime blob that targets the AI: the boss's hit, not the blob's taken damage (a targets_me drop is credited as before)");
        Program.Check(AIDownCause.LethalKind(h1c, new List<string> { "AggressiveSlimeBlob" }) == "SlimeBoss" && AIDownCause.LethalKind(AIDownCause.Classify(new HurtEvidence(), 1f, 30, 30, 0), new List<string> { "Goat", "Goat" }) == "Goat"
            && AIDownCause.LethalKind(null, new List<string> { "Goat", "Caveling" }) == "" && AIDownCause.LethalKind(null, null) == "",
            "AF1g. one-hit memory: the enemy of the record, else the one kind within reach (as before), none with two kinds");
        // several slots of the damage tick: the nearest; a dead (gone) attacker, a player, the AI itself: not taken
        var e1d = Boss(); e1d.Attackers.Add(new RecentAttacker { Tick = 56761, Kind = "enemy", Name = "AggressiveSlimeBlob", Dist = 0.8f });
        Program.Check(AIDownCause.Classify(e1d, 1f, 30, 94, 64).Name == "AggressiveSlimeBlob", "AF1h. two slots of the same tick: the nearer attacker");
        foreach (var k in new[] { "gone", "player", "self", "none", "other", "explosion" })
        {
            var ek = Boss(); ek.Attackers[7].Kind = k;
            Program.Check(AIDownCause.GameAttacker(ek) == null && AIDownCause.Classify(ek, 1f, 30, 94, 64).Kind == "unknown", $"AF1i. the slot of the tick holds '{k}': no attacker from the record, the drop is read as before (unknown here)");
        }

        // -- 2. the tick does not match (the 7 'hidden' drops: no slot of that tick, e.g. live 56503 with tick 57308)
        var e2 = Boss(57308, 57271, 57309);
        AIShots.Add(e2, Arrow(), 0);
        var h2 = AIDownCause.Classify(e2, 2984.1f, 34, 128, 94);
        Program.Check(AIDownCause.DamageTickNew(e2) && AIDownCause.GameAttacker(e2) == null && h2.Kind == "unknown" && h2.Src == "none",
            $"AF2a. no slot of the damage tick, the ally's arrow left out (PvP off): unknown, no longer the arrow ({h2.Kind}:{h2.Name})");
        var nearFoe = AIDownCause.NearFoe(AIDownCause.By(new List<HurtHit> { h2 }, 2984.1f), new List<string> { "SlimeBoss" });
        Program.Check(nearFoe == "SlimeBoss", "AF2b. a down of such drops with the boss alone within reach: counted 'near' the boss (검수 1-2), not a cause");
        var e2b = Boss(57308, 57271, 57309);
        AIShots.Add(e2b, Arrow(-1, -1), 0);
        var h2b = AIDownCause.Classify(e2b, 1f, 34, 128, 94);
        Program.Check(h2b.Kind == "projectile" && h2b.Name == "WoodArrowProjectile" && e2b.Shots[0] == "WoodArrowProjectile 1.6칸(주인 모름)",
            "AF2c. an arrow whose owner and faction cannot be read stays (as before), marked '주인 모름'");

        // -- 3. a condition's tick and hunger do not move the damage tick: the last enemy's slot is not matched again
        var e3 = Boss(56761, 56761, 56790); e3.Dots.Add("Poisoned(값 5)"); e3.DotValue = 5f;
        var h3 = AIDownCause.Classify(e3, 1f, 5, 64, 59);
        Program.Check(!AIDownCause.DamageTickNew(e3) && h3.Kind == "dot" && h3.Name == "Poisoned", $"AF3a. the damage tick is the one read at the drop before: a poison tick stays the condition's ({h3.Kind}:{h3.Name})");
        var e3b = Boss(56761, 56761, 56790); e3b.Hunger = 0;
        Program.Check(AIDownCause.Classify(e3b, 1f, 3, 59, 56).Kind == "hunger", "AF3b. hunger 0 with the damage tick unchanged: hunger, not the boss");
        var e3c = Boss(56761, -1, 57000); e3c.Hunger = 0;
        var e3d = Boss(56761, -1, -1); e3d.Hunger = 0;
        Program.Check(AIDownCause.Classify(e3c, 1f, 3, 59, 56).Kind == "hunger" && AIDownCause.Classify(e3d, 1f, 3, 59, 56).Kind == "hunger"
            && AIDownCause.Classify(Boss(56761, -1, 56770), 1f, 30, 94, 64).Src == "game_attacker",
            "AF3c. no drop before: the damage tick counts only within 40 ticks of the server tick (239 behind or the server tick unread: not; 9 behind: yes)");
        Program.Check(AIDownCause.Classify(Boss(56761, 56724, 56900), 1f, 30, 94, 64).Kind == "unknown" && AIDownCause.Classify(Boss(56761, 56724, -1), 1f, 30, 94, 64).Src == "game_attacker"
            && AIDownCause.Classify(Boss(-1, 56724, 56763), 1f, 30, 94, 64).Kind == "unknown",
            "AF3d. a new tick 139 behind the server tick is stale (not taken); the server tick unread: newer than the one before is enough; an invalid damage tick: nothing");
        // through Note: the boss's hit, then a poison tick a second later (same damage tick) — the caller passes the tick it read
        var hits = new List<HurtHit>(); var marks = new List<BlastMark>();
        var n1 = AIDownCause.Note(hits, marks, Boss(56761, 56724, 56762), 0f, 0f, 10f, 30, 94, 64);
        var p = Boss(56761, 56761, 56782); p.Dots.Add("Poisoned(값 5)"); p.DotValue = 5f;
        var n2 = AIDownCause.Note(hits, marks, p, 0f, 0f, 11f, 5, 64, 59);
        Program.Check(n1.Src == "game_attacker" && n2.Kind == "dot" && !n2.Followed, "AF3e. Note: the boss's hit, then a poison tick 1 s later with the damage tick unchanged: the condition's");

        // -- 4. an enemy's projectile
        var e4 = new HurtEvidence { RangedName = "CavelingShaman", RangedDist = 6f };
        var enemyShot = new ShotSeen { Name = "CavelingShamanProjectile", Dist = 1.2f, OwnerPlayer = 0, Side = 0 };
        Program.Check(AIShots.Add(e4, enemyShot, 0) && e4.Shots[0] == "CavelingShamanProjectile 1.2칸" && e4.PlayerShots == 0 && AIDownCause.Classify(e4, 1f, 11, 15, 4).Src == "ranged_shot",
            "AF4a. an enemy's shot (owner an enemy, faction not Player) stays with PvP off: the ranged enemy that targets the AI is the cause");
        var e4b = new HurtEvidence(); AIShots.Add(e4b, enemyShot, 0);
        Program.Check(AIDownCause.Classify(e4b, 1f, 11, 15, 4).Kind == "projectile" && AIDownCause.Classify(e4b, 1f, 11, 15, 4).Name == "CavelingShamanProjectile",
            "AF4b. an enemy's shot near with no shooter seen: the projectile, as before");
        var e4c = new HurtEvidence { RangedName = "CavelingShaman", RangedDist = 6f };
        AIShots.Add(e4c, Arrow(), 0);
        Program.Check(e4c.Shots.Count == 0 && AIDownCause.Classify(e4c, 1f, 11, 15, 4).Kind == "unknown", "AF4c. this AI's own arrow near a ranged enemy (PvP off): no longer put on that enemy");
        var e4d = new HurtEvidence { RangedName = "CavelingShaman", RangedDist = 6f };
        AIShots.Add(e4d, Arrow(), 1);
        var h4d = AIDownCause.Classify(e4d, 1f, 11, 15, 4);
        Program.Check(e4d.PlayerShots == 1 && h4d.Kind == "projectile" && h4d.Name == "WoodArrowProjectile", "AF4d. PvP on: a player's arrow stays (it may hit), but it explains no ranged enemy's hit");
        var e4e = new HurtEvidence { RangedName = "CavelingShaman", RangedDist = 6f };
        AIShots.Add(e4e, Arrow(-1, -1), 0);
        Program.Check(AIDownCause.Classify(e4e, 1f, 11, 15, 4).Src == "ranged_shot", "AF4e. a shot whose owner and faction are unread with a ranged enemy: as before (ranged_shot)");
        Program.Check(AIShots.Drop(Arrow(1, -1), 0) && AIShots.Drop(Arrow(-1, 1), 0) && AIShots.Drop(Arrow(0, 1), 0) && !AIShots.Drop(Arrow(0, 0), 0) && !AIShots.Drop(Arrow(1, 1), 1) && !AIShots.Drop(Arrow(1, 1), -1) && !AIShots.Drop(null, 0),
            "AF4f. left out: a player's owner or a Player faction, only with PvP known off");
        // 검수 1 F3: this AI's own arrow is left out whatever PvP says (it does not hit the one who shot it)
        var mine = new ShotSeen { Name = "WoodArrowProjectile", Dist = 0.5f, OwnerPlayer = 1, Side = 1, OwnerMe = true };
        var e4f = new HurtEvidence { RangedName = "CavelingShaman", RangedDist = 6f };
        Program.Check(AIShots.Drop(mine, 1) && AIShots.Drop(mine, -1) && AIShots.Drop(mine, 0) && !AIShots.Add(e4f, mine, 1) && e4f.Shots.Count == 0
            && AIDownCause.Classify(e4f, 1f, 11, 15, 4).Kind == "unknown" && !AIShots.Drop(Arrow(1, 1), 1),
            "AF4h. 검수 1 F3: my own arrow is left out with PvP on, unread or off (another player's arrow stays with PvP on)");
        // 검수 1 F2: a projectile with no ObjectDataCD (no name) is never a cause, as the readings required before
        var noName = new ShotSeen { Name = "", Dist = 1f, OwnerPlayer = 0, Side = 0 };
        var e4g = new HurtEvidence();
        Program.Check(!AIShots.Candidate(noName, 0) && !AIShots.Drop(noName, 0) && !AIShots.Add(e4g, noName, 0) && e4g.Shots.Count == 0 && AIDownCause.Classify(e4g, 1f, 11, 15, 4).Kind == "unknown"
            && AIShots.Candidate(enemyShot, 0),
            "AF4i. 검수 1 F2: a nameless projectile is no cause candidate (not 'left out' either: the learning still counts it as before)");
        var cap = new HurtEvidence();
        for (int i = 0; i < 5; i++) AIShots.Add(cap, enemyShot, 0);
        Program.Check(cap.Shots.Count == AIShots.Max, "AF4g. at most 3 shots kept (as before)");

        // -- 5. the game-side wiring (AICombat.cs is not compiled here): held by its text
        string combat = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AICombat.cs"));
        Program.Check(combat.Contains("foreach (var s in ShotsNear(em, pos, player, 16)) AIShots.Add(ev, s.shot, pvp);") && combat.Contains("ReadDamageRecord(server, player, pos, ev);")
            && combat.Contains("ev.PrevDamageTick = S._lastDmgTick;") && combat.Contains("if (ev.DamageTick >= 0) S._lastDmgTick = ev.DamageTick;"),
            "AF5a. Evidence: the shots through AIShots, the game's damage record with the tick of the drop before (kept after each drop)");
        Program.Check(combat.Contains("foreach (var s in ShotsNear(em, pos, player, 16)) if (!AIShots.Drop(s.shot, pvp)) return true;") && combat.Contains("if (!AIShots.Candidate(s.shot, pvp)) continue;") && combat.Contains("s.OwnerMe = o == player;") && combat.Contains("objectID.ToString() : \"\", Dist = d };")
            && combat.Contains("&& AIDownCause.TakenMayCredit(hit, near[0].id.ToString()))") && combat.Contains("AIDownCause.LethalKind(hit, near.ConvertAll(e => e.id.ToString()))"),
            "AF5b. the taken-damage learning (HitFromElsewhere) and the hurt with no enemy in view (HurtWhy) leave the same shots out; the learning and the one-hit memory follow the record");
        Program.Check(combat.Contains("for (int i = 0; i < b.Length; i++)") && !combat.Contains("math.max(0, b.Length - 4)") && combat.Contains("NextIndex") && combat.Contains("서버틱") && combat.Contains("PvP {(pvp == 1 ? \"켜짐\"")
            && combat.Contains("주인 {s.owner} 편 {s.side}"),
            "AF5c. DMGPROBE: every attacker slot, the pointer, the server tick, PvP, the projectiles' owner and faction");
    }
}
