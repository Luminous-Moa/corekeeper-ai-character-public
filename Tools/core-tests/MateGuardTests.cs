// 전투-동료보호 (user decision 2026-11-10 "호스트나 동료 인식한 적이 시야에 들어오면 전투모드 켜"; session 코어키퍼-AI-캐릭터,
// work/2026-11/2026-11-10-전투동료보호/1-구현.md): an enemy after the host / another AI character, in this AI's view, is a
// combat threat (the mode starts, ends by the same rules, the chest mode follows). And the taken-damage facts (live run 3
// down #1: "약 1/번" from two credited drops for a kind that downed the AI in one hit).
using System.IO;

public static class MateGuardTests
{
    public static void Run()
    {
        // the guard rule
        Program.Check(AIBaseGuard.IsGuardThreat(MateTarget.Host, true) && AIBaseGuard.IsGuardThreat(MateTarget.Ally, true),
            "MG1. an enemy after the host or an AI mate, in view: a combat threat");
        Program.Check(!AIBaseGuard.IsGuardThreat(MateTarget.Host, false) && !AIBaseGuard.IsGuardThreat(MateTarget.Ally, false),
            "MG2. out of view (or it left the view): no guard threat (the mode then ends by the 3 s rule)");
        Program.Check(!AIBaseGuard.IsGuardThreat(MateTarget.None, true), "MG3. it stopped targeting the mate (no target): no guard threat");
        Program.Check(AIBaseGuard.GuardThreatWhy(MateTarget.Host).Contains("호스트를 노림") && AIBaseGuard.GuardThreatWhy(MateTarget.Ally).Contains("동료를 노림"),
            "MG4. the entry words say whom it is after");
        // the same rule as the D2 first-strike exception: the attack options are open for exactly these enemies
        Program.Check(AIBaseGuard.IsGuardThreat(MateTarget.Host, true) == AIFirstStrike.GuardsMate(MateTarget.Host, true)
            && AIBaseGuard.IsGuardThreat(MateTarget.Ally, false) == AIFirstStrike.GuardsMate(MateTarget.Ally, false),
            "MG5. the guard threat is the D2 GuardsMate rule (an enemy that starts the mode also has its attack options)");

        // the end rules are the mode's own (AICombatMode.Step): a guard foe seen dead ends at once, otherwise 3 s quiet
        bool on = false; float last = 0f;
        var ev = AICombatMode.Step(ref on, ref last, true, false, 10f, false);
        Program.Check(ev == CombatModeEvent.Entered && on, "MG6. a guard threat starts the mode");
        ev = AICombatMode.Step(ref on, ref last, false, false, 10.5f, AICombatMode.AllKilled(1, 1));
        Program.Check(ev == CombatModeEvent.ExitedAllKilled && !on, "MG7. the foe after the mate seen dead, no other threat: the mode ends at once");
        on = false; last = 0f;
        AICombatMode.Step(ref on, ref last, true, false, 20f, false);
        Program.Check(AICombatMode.Step(ref on, ref last, false, false, 21f, false) == CombatModeEvent.Running && on
            && AICombatMode.Step(ref on, ref last, false, false, 20f + AICombatMode.QuietSeconds + 0.01f, false) == CombatModeEvent.Exited && !on,
            "MG8. it left the view / stopped targeting the mate: the mode stays, then ends after 3 s quiet");

        // wiring
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string reach = File.ReadAllText(Path.Combine(dir, "AIEdge.Reach.cs"));
        Program.Check(reach.Contains("if (dist > range) return GuardThreat(server, player, e, id, pos, dist) ? true : (bool?)null;")
            && reach.Contains("if (!t && GuardThreat(server, player, e, id, pos, dist)) { comes = AIBaseGuard.GuardComes(r); return true; }")
            && reach.Contains("TargetsMate(server, e, player)") && reach.Contains("AIVision.CanSee(AIBody.Pos(server, player), pos.xz)")
            && reach.Contains("AIBaseGuard.IsGuardThreat(mate, inView)") && reach.Contains("AIBaseGuard.GuardThreatWhy(mate)"),
            "MG9. AssessThreatWithinRange (every combat-threat reading: premise watch, idle watch, build, self-defence) adds the guard rule, in and beyond the combat range");
        string loop = Repo.Read(Path.Combine(dir, "AIBrain.Loop.cs"));
        Program.Check(loop.Contains("EnemiesWithin(server, player, math.max(Settings().combatRange, math.length(vh)))"),
            "MG10. the idle watch looks out to the view's corner (an enemy after the mate in view starts the mode while idle)");
        string inventory = File.ReadAllText(Path.Combine(dir, "AIInventory.cs"));   // 상자 트리 재설계 (2026-11-10): no chest open mode
        Program.Check(!File.Exists(Path.Combine(dir, "AIChestMode.cs")) && inventory.Contains("if (_move != null && AIInventory.Errand(_move.mode)) AIInventory.CloseChest();"),
            "MG11. no chest open mode; a chest errand stopped by the combat mode closes its chest");

        // taken-damage facts
        Program.Check(AITakenFacts.Credit(1, true, false) && !AITakenFacts.Credit(1, false, false) && !AITakenFacts.Credit(1, true, true) && !AITakenFacts.Credit(2, true, false),
            "MG12. a drop is a kind's hit only with one kind near that targets this AI and no damage-over-time on the AI");
        // review G1: few observations give no per-hit number; a one-hit down gives no hits-until-down whatever the average
        string few = AITakenFacts.Words(2, 1f, 0, 102, out int h1);   // 전투-근접결함 F3: with a one-hit down the one-hit sentence replaces "아직 적게 봄" (MF tests)
        Program.Check(h1 == -1 && !few.Contains("맞으면 쓰러짐") && few.Contains("아직 적게 봄") && !few.Contains("약 1/번") && !few.Contains("1/번"),
            $"MG13. two observations: said as few, no per-hit number, no hits-until-down ('{few}')");
        string lethalSeen = AITakenFacts.Words(3, 35f, 99, 102, out int h2);
        Program.Check(h2 == -1 && !lethalSeen.Contains("맞으면 쓰러짐") && lethalSeen.Contains("한 번 맞으면 쓰러질 수 있음") && lethalSeen.Contains("한 번에 99 이상"),   // 전투-근접결함 F3b wording
            $"MG14. the review G1 case (old 1+1 plus a counted 102: average 35, a one-hit down 99): no '3번 맞으면 쓰러짐' ('{lethalSeen}')");
        string ok = AITakenFacts.Words(5, 30f, 0, 102, out int h3);
        Program.Check(h3 == 4 && ok.Contains("약 4번 맞으면 쓰러짐"), $"MG15. enough observations and no one-hit down: hits-until-down as before ('{ok}')");
        Program.Check(AITakenFacts.Words(0, 0f, 0, 102, out int h4).Contains("모름") && h4 == -1
            && AITakenFacts.Short(false, 0, 0f) == "이 종류의 피해량 모름." && AITakenFacts.Short(true, 2, 1f).Contains("아직 적게 봄") && !AITakenFacts.Short(true, 2, 1f).Contains("1/번")
            && AITakenFacts.Short(true, 5, 30f) == "이 종류에게 받은 피해(관찰 5번) 약 30/번.",
            "MG16. unknown / few (no number) / enough in the short form");
        // review G1: the memory drops the old attribution's records (code 2) and keeps the rest
        Program.Check(!AITakenFacts.KeepOnLoad(AITakenFacts.OldLearnedCode) && AITakenFacts.KeepOnLoad(1) && AITakenFacts.KeepOnLoad(3) && AITakenFacts.KeepOnLoad(4)
            && AITakenFacts.KeepOnLoad(AITakenFacts.LearnedCode) && AITakenFacts.LearnedCode != AITakenFacts.OldLearnedCode,
            "MG18. memory: taken-damage records of the old attribution are dropped on load, hits/away/one-hit downs kept, new ones under a new code");
        string combat = File.ReadAllText(Path.Combine(dir, "AICombat.cs"));
        Program.Check(combat.Contains("l.Add(AITakenFacts.LearnedCode)") && combat.Contains("a[i] == AITakenFacts.LearnedCode && !_taken.ContainsKey(id)")
            && combat.Contains("!AITakenFacts.KeepOnLoad(a[i])") && !combat.Contains("a[i] == 2 && !_taken"),
            "MG19. ExportLearned / ImportLearned use the new code and drop the old one");
        // review G2: a shot or another kind's ranged attacker explains the drop
        Program.Check(!AITakenFacts.Credit(1, true, true), "MG20. a drop explained elsewhere (shot, ranged attacker, damage over time): no credit");
        Program.Check(combat.Contains("HitFromElsewhere(server, player, pos, o, near[0])") && combat.Contains("AIEnemyTell.IsRanged(em, x.entity, x.id)")
            && combat.Contains("ComponentType.ReadOnly<ProjectileCD>()") && combat.Contains("if (DamageOverTimeOn(server, player)) return true;"),
            "MG21. the attribution checks damage over time, another kind's ranged attacker in view, a projectile within 4 tiles (unless the near kind is ranged)");
        Program.Check(combat.Contains("AITakenFacts.Credit(1, near.Exists(e => TargetsMeSafe(server, e.entity, player)), HitFromElsewhere(")
            && loop.Contains("AITakenFacts.FightTail(has, n, per, AIVitals.LethalHit(e.id), myHp, gap,") && loop.Contains("AITakenFacts.Short(known, n, per, lethal, LethalCtxOf(")   // 전투-근접결함 review fix 6
            && !loop.Contains("int hits = (int)math.ceil(myHp / math.max(1f, per));"),
            "MG17. the attribution and both option texts use AITakenFacts");

        // review G3: a guard-only threat comes (walk reference, the preparation's threat set) only with a known way here
        Program.Check(AIBaseGuard.GuardComes(new EnemyReach { known = true }) && !AIBaseGuard.GuardComes(new EnemyReach { known = false }),
            "MG22. a guard-only threat with a known way to this AI comes; without one it does not");
        var hist = new AIThreatHistory<int>();
        hist.Record(7, true && AIBaseGuard.GuardComes(new EnemyReach { known = false }));
        Program.Check(hist.LastAssessedCannotCome(7), "MG23. the history marks a guard-only threat with no way here as cannot-come (the mode still starts on it)");
        Program.Check(reach.Contains("S.threatHistory.Record(e, assessment.Value && comes || AIApproachRules.IsPassing(e), way);") && reach.Contains("comes = AIBaseGuard.GuardComes(r); return true;")
            && reach.Contains("S.guardOnly.Contains(kv.Key)") && reach.Contains("S.guardOnly.Add(e);"),
            "MG24. ObserveThreat records 'comes'; ThreatWhyNow keeps a guard-only enemy's entry words");
    }
}
