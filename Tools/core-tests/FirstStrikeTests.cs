// D2: enemy awareness follows the observed target, possible damage and visible threats to teammates.
using System.IO;

public static class FirstStrikeTests
{
    public static void Run()
    {
        Program.Check(AIFirstStrike.MayOpen(true, false), "D2. an enemy that targets this AI (TargetsMe): threat observed");
        Program.Check(AIFirstStrike.MayOpen(false, true), "D2. an enemy that may have hurt this AI just now (hurt rule): threat observed");
        Program.Check(!AIFirstStrike.MayOpen(false, false), "D2. an enemy that has not noticed this AI: no attack (no first strike)");

        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string cand = Repo.Read(Path.Combine(dir, "AIBrain.Candidates.cs"));
        Program.Check(!File.Exists(Path.Combine(dir, "AICombatOptions.cs")),
            "D2. AICombatOptions removed; combat entry is owned by CombatScript");
        HurtByIt();
        Noise(cand);
        Mates(File.ReadAllText(Path.Combine(dir, "AIEdge.Reach.cs")));
    }

    // 검수 작은 것 8: per-build logs only on change
    static void Noise(string cand)
    {
        string last = "";
        bool a = AIInputTrim.LogChanged(ref last, "공격 — 적 Slime (3,4) 4.9칸: 벽 너머");
        bool b = AIInputTrim.LogChanged(ref last, "공격 — 적 Slime (3,5) 5.2칸: 벽 너머");
        bool c = AIInputTrim.LogChanged(ref last, "공격 — 적 Slime (3,5) 5.2칸: 벽 너머 / 캐기 — 도구 부족");
        bool d = AIInputTrim.LogChanged(ref last, "");
        bool e = AIInputTrim.LogChanged(ref last, "공격 — 적 Slime (3,5) 5.2칸: 벽 너머 / 캐기 — 도구 부족");
        Program.Check(a && !b && c && !d && e, "검수 작은 것 8: a per-build log line only when it changes (numbers aside); gone then back is written again");
        Program.Check(cand.Contains("AIInputTrim.LogChanged(ref S._blockLogged, _blockNote)"),
            "D2. blocked targets are logged on change only");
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
    static void Mates(string reach)
    {
        Program.Check(AIFirstStrike.MayOpen(false, false, MateTarget.Host, true)
            && AIFirstStrike.MayOpen(false, false, MateTarget.Ally, true),
            "D2+. a visible threat to the host or another AI counts");
        Program.Check(!AIFirstStrike.MayOpen(false, false, MateTarget.Host, false)
            && !AIFirstStrike.MayOpen(false, false, MateTarget.Ally, false)
            && !AIFirstStrike.MayOpen(false, false, MateTarget.None, true),
            "D2+. an unseen target or a visible enemy with no target is not a threat to a teammate");
        Program.Check(reach.Contains("public static bool TargetsMe(World server, Entity e, Entity player)")
            && reach.Contains("TryReadTarget(server.EntityManager, e, out var t, out _) && t == player")
            && reach.Contains("ChaseStateCD>(e).targetEntity") && reach.Contains("MeleeAttackStateCD>(e).aimingAtEntity")
            && reach.Contains("ChargeAttackStateCD>(e).targetEntity") && reach.Contains("JumpAttackStateCD>(e).target")
            && reach.Contains("em.HasComponent<PlayerGhost>(whom)") && reach.Contains("AIPlayerSpikeMod.IsAiPlayer(whom) ? MateTarget.Ally : MateTarget.Host"),
            "D2+. TargetsMate reads the same unified TryReadTarget fields as TargetsMe (one function); a player target is host or AI teammate");
    }
}
