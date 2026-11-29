// D2 (user decision 2026-11-09 "d2는 일단 적이 캐릭터를 인식한게 아니면 선제공격하지 않게 조치"): the options that open a fight
// are offered only for an enemy that has noticed this AI (TargetsMe, or the hurt rule), one already being fought, or one
// an order names. AIFirstStrike holds the rule; the wiring checks read the option sites.
using System.IO;

public static class FirstStrikeTests
{
    public static void Run()
    {
        // the four cases
        Program.Check(AIFirstStrike.MayOpen(true, false, false, false), "D2. an enemy that targets this AI (TargetsMe): attack offered");
        Program.Check(AIFirstStrike.MayOpen(false, true, false, false), "D2. an enemy that may have hurt this AI just now (hurt rule): attack offered");
        Program.Check(!AIFirstStrike.MayOpen(false, false, false, false), "D2. an enemy that has not noticed this AI: no attack (no first strike)");
        Program.Check(AIFirstStrike.MayOpen(false, false, true, false), "D2. an enemy already being fought: attack stays");
        Program.Check(AIFirstStrike.MayOpen(false, false, false, true), "D2. an enemy an order names (hunt): attack offered");

        // already being fought: the last action aimed at it, running or started within EngagedSeconds
        Program.Check(AIFirstStrike.Engaged("attack:123", 123, true, 30f) && AIFirstStrike.Engaged("hit:123", 123, false, 0.6f)
            && AIFirstStrike.Engaged(AIRunGate.HitAgainPrefix + "123", 123, false, 1f) && AIFirstStrike.Engaged("approach:123", 123, false, 2f)
            && AIFirstStrike.Engaged("attack:123:summon", 123, true, 9f) && AIFirstStrike.Engaged("attacknow:123", 123, true, 9f),
            "D2. fighting: a running attack (any mode), or a hit / approach on it that started just now");
        Program.Check(!AIFirstStrike.Engaged("hit:123", 123, false, AIFirstStrike.EngagedSeconds + 0.1f)
            && !AIFirstStrike.Engaged("attack:1234", 123, true, 0f) && !AIFirstStrike.Engaged("attack:12", 123, true, 0f)
            && !AIFirstStrike.Engaged("mine:1,23", 123, true, 0f) && !AIFirstStrike.Engaged("", 123, true, 0f) && !AIFirstStrike.Engaged(null, 123, true, 0f),
            "D2. not fighting: an old finished hit, another enemy's index, a non-fight action, nothing");

        bool opens = true;
        foreach (var k in new[] { "attack", "hit", "approach", "combo" }) opens &= AIFirstStrike.OpensFight(k);
        foreach (var k in new[] { "attacknow", "continue", "step", "away", "retreat", "hold", "doorclose", "eat", "wait", null }) opens &= !AIFirstStrike.OpensFight(k);
        Program.Check(opens, "D2. fight-opening kinds: attack, hit, approach, combo; moves, continue and 'hit now' of a running attack are not");
        Program.Check(AIFirstStrike.HeldNote.Length <= 30, $"D2. the left-out note is short: '{AIFirstStrike.HeldNote}'");

        // wiring: every fight-opening option site asks the rule
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string cand = Repo.Read(Path.Combine(dir, "AIBrain.Candidates.cs"));
        string opts = File.ReadAllText(Path.Combine(dir, "AICombatOptions.cs"));
        Program.Check(opts.Contains("AIEdge.TargetsMe(world, enemy.entity, player)") && opts.Contains("AIVitals.HurtRecently(AIBaseGuard.HurtSeconds, now)")
            && opts.Contains("&& AIFirstStrike.MayHaveHurt(true, reach ?? AIEdge.ReachOf(world, player, AIEdge.EnemyTile(world, enemy.pos), enemy.id, enemy.entity), enemy.dist);")
            && !opts.Contains(".flyReach)") && opts.Contains("AIFirstStrike.MayOpen(targetsMe, hurt, engaged, false)"),
            "D2. MayOpenFight uses the existing judgments: TargetsMe and the hurt rule (HurtSeconds + MayHaveHurt over the enemy's reach and distance); no hunt goal kind exists");
        HurtByIt();
        Noise(cand, Repo.Read(Path.Combine(dir, "AIBrain.Loop.cs")), Repo.Read(Path.Combine(dir, "AIExpedition.cs")));
        Program.Check(opts.Contains("bool fight = canFight && MayOpenFight(world, player, enemy, out mateNote);") && !opts.Contains("if (canFight && distanceWeapon)")
            && !opts.Contains("if (canFight && hasSecondary)") && !opts.Contains("if (canFight && !distanceWeapon")
            && opts.Contains("if (mateNote != \"\") for (int i = fightFrom; i < result.Count; i++) result[i].desc += \" \" + mateNote;"),
            "D2. close-fight set: hit, approach, aimed use, summon and charged use need the rule (with the host/teammate fact); moves do not");
        Program.Check(cand.Contains("bool unaware = k != curKey && !cannot && !AICombatOptions.MayOpenFight(server, player, e, out mateNote, out forMe, er);")
            && cand.Contains("if (k != curKey && !cannot && !unaware)") && cand.Contains("if (unaware) held.Add($\"{e.id} {e.dist:F1}칸\");")
            && !cand.Contains("{AIFirstStrike.HeldNote}")
            && cand.Contains("if (mateNote != \"\") lEnemy[lEnemy.Count - 1].desc += \" \" + mateNote;"),
            "D2. enemy attack option: left out for an unaware enemy (said in the notes); offered for one that targets the host / a teammate, with that fact");
        Program.Check(cand.Contains("if (!AICombatOptions.MayOpenFight(server, player, ne, out string helpNote)) continue;") && cand.Contains("{(helpNote != \"\" ? \" \" + helpNote : \"\")}"),
            "D2. help-a-teammate attack: same rule, so an enemy that targets the teammate passes again (with the fact)");
        Program.Check(cand.Contains("if (!bruteFight && AIFirstStrike.OpensFight(c.kind)) return;") && cand.Contains("bool bruteFight = curKey.StartsWith(\"combo:\") || AICombatOptions.MayOpenFight(server, player, e, out bruteNote);")
            && cand.Contains("if (bruteNote != \"\" && AIFirstStrike.OpensFight(c.kind)) c.desc += \" \" + bruteNote;"),
            "D2. brute set: hit, approach and composite hits only when the brute noticed this AI, a combo on it runs, or it targets the host / a teammate");
        Mates(opts, File.ReadAllText(Path.Combine(dir, "AIEdge.Reach.cs")));
    }

    // 검수 작은 것 8: the held enemies are their own short line (not "갈 수 없는 대상"); per-build logs only on change
    static void Noise(string cand, string loop, string exp)
    {
        Program.Check(AIFirstStrike.HeldLine(new[] { "Slime 9.4칸", "MushroomBrute 12.0칸" }) == "선제공격 안 하는 적: Slime 9.4칸, MushroomBrute 12.0칸 (나를 인식하지 않음)."
            && AIFirstStrike.HeldLine(new string[0]) == "" && AIFirstStrike.HeldLine(null) == "",
            "D2 (검수 작은 것 8): one short line names the enemies left out of a first strike; none -> no line");
        Program.Check(loop.Contains("if (!string.IsNullOrEmpty(S._heldNote)) sb.Append(S._heldNote).Append('\\n');")
            && cand.Contains("S._heldNote = AIFirstStrike.HeldLine(held);"),
            "D2 (검수 작은 것 8): the input carries the held line apart from '갈 수 없는 대상'");
        string last = "";
        bool a = AIInputTrim.LogChanged(ref last, "공격 — 적 Slime (3,4) 4.9칸: 벽 너머");
        bool b = AIInputTrim.LogChanged(ref last, "공격 — 적 Slime (3,5) 5.2칸: 벽 너머");
        bool c = AIInputTrim.LogChanged(ref last, "공격 — 적 Slime (3,5) 5.2칸: 벽 너머 / 캐기 — 도구 부족");
        bool d = AIInputTrim.LogChanged(ref last, "");
        bool e = AIInputTrim.LogChanged(ref last, "공격 — 적 Slime (3,5) 5.2칸: 벽 너머 / 캐기 — 도구 부족");
        Program.Check(a && !b && c && !d && e, "검수 작은 것 8: a per-build log line only when it changes (numbers aside); gone then back is written again");
        Program.Check(cand.Contains("if (AIInputTrim.LogChanged(ref S._blockLogged, _blockNote)) AIPlayerSpikeMod.Log($\"BRAIN: blocked targets: {_blockNote}\");")
            && cand.Contains("if (AIInputTrim.LogChanged(ref S._heldLogged, S._heldNote))")
            && exp.Contains("if (AIInputTrim.LogChanged(ref s.HoldLogged, hold ? \"held \" + s.CatalogSig : \"\")) AIPlayerSpikeMod.Log(\"EXPEDITION: list open look unchanged"),
            "검수 작은 것 8: 'BRAIN: blocked targets', the held line and 'EXPEDITION: list open look unchanged' are logged on change only");
    }

    // 검수 고칠 것 1: the "hurt by it just now" exception only for an enemy that could have been the one hitting (not every
    // enemy in the same open space): its tile joins the AI's (flyReach) and it hits from where it is (HitReach + HitsAcross, or ranged)
    static void HurtByIt()
    {
        var open = new EnemyReach { kind = ReachKind.Open, flyReach = true, touch = true, comes = true, known = true };
        var far = new EnemyReach { kind = ReachKind.Open, flyReach = true, comes = true, known = true };   // same open space, not close
        Program.Check(AIFirstStrike.MayHaveHurt(true, open, AIBaseGuard.HitReach) && AIFirstStrike.MayHaveHurt(true, open, 1.0f),
            "D2 hurt. a walker within HitReach with nothing between, AI hurt just now: may be the one hitting");
        Program.Check(!AIFirstStrike.MayHaveHurt(true, far, 6f) && !AIFirstStrike.MayHaveHurt(true, far, AIBaseGuard.HitReach + 0.1f),
            "D2 hurt (검수 고칠 것 1). a walker in the same open space but beyond HitReach: no first strike just because the AI was hurt");
        var shooter = far; shooter.move = EnemyMove.Ranged;
        Program.Check(AIFirstStrike.MayHaveHurt(true, shooter, 7f), "D2 hurt. a ranged attacker whose tile joins the AI's: may have shot it from afar");
        var sealedShooter = shooter; sealedShooter.flyReach = false;
        Program.Check(!AIFirstStrike.MayHaveHurt(true, sealedShooter, 1f), "D2 hurt. sealed off (no flyReach): never the one hitting, even close");
        var breaker = far; breaker.breaker = true;
        Program.Check(AIFirstStrike.MayHaveHurt(true, breaker, 1.2f) && !AIFirstStrike.MayHaveHurt(true, breaker, 4f),
            "D2 hurt. a breaker within HitReach (HitsAcross) may be hitting; farther it is not");
        Program.Check(!AIFirstStrike.MayHaveHurt(false, open, 1f) && !AIFirstStrike.MayHaveHurt(false, shooter, 3f),
            "D2 hurt. not hurt: the exception does not apply");
        var flier = far; flier.move = EnemyMove.Fly;
        Program.Check(!AIFirstStrike.MayHaveHurt(true, flier, 5f), "D2 hurt. a flier over open space beyond HitReach (not ranged): not the one hitting");
    }

    // D2 addition (user decision 2026-11-09 "호스트나 동료 노리는 적이 시야 범위 내에 있으면 공격 선택지 띄워")
    static void Mates(string opts, string reach)
    {
        Program.Check(AIFirstStrike.MayOpen(false, false, false, false, MateTarget.Host, true)
            && AIFirstStrike.MateNote(false, false, false, false, MateTarget.Host, true) == "이 적은 호스트를 노림.",
            "D2+. an enemy in view that targets the host: attack offered, with '이 적은 호스트를 노림.'");
        Program.Check(AIFirstStrike.MayOpen(false, false, false, false, MateTarget.Ally, true)
            && AIFirstStrike.MateNote(false, false, false, false, MateTarget.Ally, true) == "이 적은 AI 동료를 노림.",
            "D2+. an enemy in view that targets an AI teammate: attack offered, with '이 적은 AI 동료를 노림.'");
        Program.Check(!AIFirstStrike.MayOpen(false, false, false, false, MateTarget.Host, false) && !AIFirstStrike.MayOpen(false, false, false, false, MateTarget.Ally, false)
            && AIFirstStrike.MateNote(false, false, false, false, MateTarget.Host, false) == "",
            "D2+. an enemy that targets the host / a teammate but is out of this AI's view: no attack");
        Program.Check(!AIFirstStrike.MayOpen(false, false, false, false, MateTarget.None, true) && AIFirstStrike.MateNote(false, false, false, false, MateTarget.None, true) == "",
            "D2+. an enemy in view that targets nobody: no attack, no note");
        Program.Check(AIFirstStrike.MateNote(true, false, false, false, MateTarget.Host, true) == "" && AIFirstStrike.MateNote(false, false, true, false, MateTarget.Ally, true) == "",
            "D2+. the note only when this exception alone offers the attack (not when it targets me or I fight it)");
        Program.Check(reach.Contains("public static bool TargetsMe(World server, Entity e, Entity player) => Targets(server, e, t => t == player);")
            && reach.Contains("ChaseStateCD>(e).targetEntity)") && reach.Contains("MeleeAttackStateCD>(e).aimingAtEntity)")
            && reach.Contains("ChargeAttackStateCD>(e).targetEntity)") && reach.Contains("JumpAttackStateCD>(e).target)")
            && reach.Contains("em.HasComponent<PlayerGhost>(t)") && reach.Contains("AIPlayerSpikeMod.IsAiPlayer(whom) ? MateTarget.Ally : MateTarget.Host"),
            "D2+. TargetsMate reads the same four target fields as TargetsMe (one function); a player target is host or AI teammate");
        Program.Check(opts.Contains("AIEdge.TargetsMate(world, enemy.entity, player)") && opts.Contains("AIVision.CanSee(AIBody.Pos(world, player), enemy.pos.xz)"),
            "D2+. 'in view' is AIVision.CanSee, the screen box the enemy and player observations use (no new distance)");
    }
}
