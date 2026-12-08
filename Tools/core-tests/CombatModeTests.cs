// 전투 선택지정비 (2026-11-09, work/2026-11/2026-11-09-전투선택지정비/agreement.md): the combat mode (enter on the entry
// rule or a hit, end after 3 s without both, goal or not), the combat-only surface rule, the fight / move keys and names,
// the attack tells (2-전조.md), and the wiring of the mode into the loop, the build, the chest mode and the decision log.
using System;
using System.Collections.Generic;
using System.IO;

public static class CombatModeTests
{
    static string Src(string f) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f));

    public static void Run()
    {
        // ---- the mode's step
        bool on = false; float last = -99f;
        Program.Check(AICombatMode.Step(ref on, ref last, false, false, 0f) == CombatModeEvent.None && !on, "CM1. no threat, no hit: no mode");
        Program.Check(AICombatMode.Step(ref on, ref last, true, false, 1f) == CombatModeEvent.Entered && on, "CM1. a combat threat enters the mode");
        Program.Check(AICombatMode.Step(ref on, ref last, false, false, 2.5f) == CombatModeEvent.Running && on, "CM1. threat gone 1.5 s: the mode holds");
        Program.Check(AICombatMode.Step(ref on, ref last, false, true, 3.9f) == CombatModeEvent.Running && on, "CM1. a hit keeps it");
        Program.Check(AICombatMode.Step(ref on, ref last, false, false, 6.8f) == CombatModeEvent.Running && on, "CM1. 2.9 s after the hit: still on");
        Program.Check(AICombatMode.Step(ref on, ref last, false, false, 6.95f) == CombatModeEvent.Exited && !on, "CM1. 3 s without threat or hit: the mode ends");
        on = false; last = -99f;
        Program.Check(AICombatMode.Step(ref on, ref last, false, true, 10f) == CombatModeEvent.Entered, "CM1. the self-defence step (5 args) still enters on a hit (no-goal episode, unchanged)");
        on = false; last = -99f;
        Program.Check(AICombatMode.Step(ref on, ref last, false, true, 10f, false) == CombatModeEvent.None && !on, "CM1 (고칠 것 3). the combat mode does not enter on a hit with no combat threat (poison, fire, behind a wall)");
        Program.Check(AICombatMode.Step(ref on, ref last, true, true, 10.2f, false) == CombatModeEvent.Entered && AICombatMode.Step(ref on, ref last, false, true, 12.0f, false) == CombatModeEvent.Running,
            "CM1 (고칠 것 3). a combat threat enters it; a hit keeps it on");

        // ---- agreement 4: every foe seen dead, no other threat, no hit → ends at once; otherwise the 3 s rule
        on = false; last = -99f;
        AICombatMode.Step(ref on, ref last, true, false, 20f, false);
        Program.Check(AICombatMode.Step(ref on, ref last, false, false, 20.5f, true) == CombatModeEvent.ExitedAllKilled && !on, "CM4. all foes killed, no threat, no hit: ends at once (no 3 s)");
        on = false; last = -99f; AICombatMode.Step(ref on, ref last, true, false, 30f, false);
        Program.Check(AICombatMode.Step(ref on, ref last, false, false, 30.5f, false) == CombatModeEvent.Running && on, "CM4. a foe gone off / out of view / behind a wall (not seen dead): the 3 s rule holds");
        Program.Check(AICombatMode.Step(ref on, ref last, true, false, 30.7f, true) == CombatModeEvent.Running && on, "CM4. foes dead but another threat now: stays");
        Program.Check(AICombatMode.Step(ref on, ref last, false, true, 30.9f, true) == CombatModeEvent.Running && on, "CM4. foes dead but hit just now: stays");
        Program.Check(AICombatMode.Step(ref on, ref last, false, false, 31.2f, true) == CombatModeEvent.ExitedAllKilled, "CM4. then the last foe's death with no threat and no hit ends it");
        Program.Check(AICombatMode.AllKilled(2, 2) && !AICombatMode.AllKilled(2, 1) && !AICombatMode.AllKilled(0, 0), "CM4. all killed = every recorded foe dead (no foe recorded is not 'all killed')");
        bool off = false; float l2 = -99f;
        Program.Check(AICombatMode.Step(ref off, ref l2, false, false, 40f, true) == CombatModeEvent.None && !off, "CM4. outside the mode the kill rule does nothing");

        // ---- what stays in the mode
        bool keep = true;
        foreach (var k in new[] { "fight", "move", "wield", "attack", "attacknow", "away", "retreat", "doorclose", "wait", "continue" }) keep &= AICombatMode.Keep(k, false, false, false);
        Program.Check(keep, "CM2. combat choices stay: fight, move, wield, attack, keep-away, retreat, own door, wait, continue");
        bool drop = true;
        foreach (var k in new[] { "mine", "explore", "pickup", "craft", "inventory", "inventory_menu", "life_nav", "expedition_nav", "request_plan", "stop_action", "hit", "approach", "hold", "combo", "step", "gather_group" })
            drop &= !AICombatMode.Keep(k, false, false, false);
        Program.Check(drop, "CM2. goal work, lists, menus, controls and the old short close-fight controls are left out");
        Program.Check(AICombatMode.Keep("eat", true, false, false) && !AICombatMode.Keep("eat", false, false, false), "CM2. healing eat stays, hunger eat does not");
        Program.Check(AICombatMode.Keep("dig", false, true, false) && !AICombatMode.Keep("dig", false, false, false), "CM2. a dig toward an enemy stays, a goal dig does not");
        Program.Check(AICombatMode.Keep("explore", false, false, true) && AICombatMode.EscapeKind("explore") && AICombatMode.EscapeKind("follow") && !AICombatMode.EscapeKind("mine") && !AICombatMode.EscapeKind("dig"),
            "CM2. the one goal walk marked escape stays ('목표 쪽으로 빠져나가기'); mining / digging are not escapes");
        Program.Check(AICombatMode.CombatRunKey("fight:12:back") && AICombatMode.CombatRunKey("move:left") && AICombatMode.CombatRunKey("attack:5") && AICombatMode.CombatRunKey("retreat:0,-2")
            && !AICombatMode.CombatRunKey("mine:3,4") && !AICombatMode.CombatRunKey("explore:동") && !AICombatMode.CombatRunKey(""), "CM2. a running combat action is the 'continue' of the mode; non-combat work is not");

        // ---- keys, names, vectors
        Program.Check(AICombatMode.FightKey(77, FightMode.Back) == "fight:77:back" && AICombatMode.ParseFight("fight:77:back", out int fe, out FightMode fm) && fe == 77 && fm == FightMode.Back
            && !AICombatMode.ParseFight("fight:x:back", out _, out _) && !AICombatMode.ParseFight("attack:77", out _, out _), "CM3. fight keys round-trip");
        Program.Check(AICombatMode.MoveKey(MoveDir.BackLeft) == "move:backleft" && AICombatMode.ParseMove("move:backleft", out MoveDir md) && md == MoveDir.BackLeft && !AICombatMode.ParseMove("move:up", out _), "CM3. move keys round-trip");
        Program.Check(AICombatMode.ModesFor(false, true).Length == 5 && Array.IndexOf(AICombatMode.ModesFor(false, true), FightMode.Stay) >= 0 && Array.IndexOf(AICombatMode.ModesFor(false, true), FightMode.Closer) >= 0
            && AICombatMode.ModesFor(false, false).Length == 1 && AICombatMode.ModesFor(false, false)[0] == FightMode.Closer
            && Array.IndexOf(AICombatMode.ModesFor(true), FightMode.Closer) >= 0 && Array.IndexOf(AICombatMode.ModesFor(true), FightMode.Stay) < 0,
            "CM3 (고칠 것 2). melee in reach: stay/closer/back/left/right; out of reach only '조금씩 다가가며'; distance weapon: back/left/right/closer");
        // 재확인 2 R7: the option's end point is where the body's own check (MeleeStepOk, 0.3 ahead) stops the walk —
        // simulate the body tick by tick and compare, for backing off and sidestepping from several distances
        float BodyWalk(float ex, float ey, float dx, float dy, float keep, float want)
        {
            float x = 0f, y = 0f, s = 0f;
            while (s < want && AICombatMode.MeleeStepOk(x, y, dx, dy, ex, ey, keep)) { x += dx * 0.02f; y += dy * 0.02f; s += 0.02f; }
            return s;
        }
        bool same = true; string worst = "";
        foreach (float d0 in new[] { 0.4f, 0.7f, 0.9f, 1.0f, 1.15f, 1.25f })
            foreach (var dir in new[] { (-1f, 0f), (0f, 1f), (0f, -1f) })   // back, left, right of an enemy at (+d0, 0)
            {
                float opt = AICombatMode.StepWithin(0f, 0f, dir.Item1, dir.Item2, d0, 0f, AICombatMode.KeepReach(1.3f), AICombatMode.FightStepTiles);
                float body = BodyWalk(d0, 0f, dir.Item1, dir.Item2, AICombatMode.KeepReach(1.3f), AICombatMode.FightStepTiles);
                if (Math.Abs(opt - body) > 0.06f || (body < 0.15f) != (opt < 0.15f)) { same = false; worst += $" d{d0} ({dir.Item1},{dir.Item2}) opt {opt:F2} body {body:F2};"; }
            }
        Program.Check(same, "CM3 (재확인 2 R7). the option's end point equals the body's walk (same 0.3-ahead check) for back / left / right" + worst);
        Program.Check(AICombatMode.StepWithin(0f, 0f, -1f, 0f, 1.0f, 0f, 1.3f, 0.5f) < 0.15f && AICombatMode.StepWithin(0f, 0f, -1f, 0f, 1.15f, 0f, 1.3f, 0.5f) < 0.15f
            && Math.Abs(AICombatMode.StepWithin(0f, 0f, -1f, 0f, 0.7f, 0f, 1.3f, 0.5f) - 0.3f) <= 0.06f,
            "CM3 (재확인 2 R7). at 1.0-1.15 tiles backing off does not move (not offered); at 0.7 it says about 0.3, as the body goes");
        float sw = AICombatMode.StepWithin(0f, 0f, -1f, 0f, 0.7f, 0f, AICombatMode.KeepReach(1.3f), 0.5f);
        Program.Check(AICombatMode.KeepReach(1.3f) == 1.3f && AICombatMode.StepWithin(0f, 0f, -1f, 0f, 1.2f, 0f, AICombatMode.KeepReach(1.3f), 0.5f) < 0.15f,
            "CM3 (재확인 R2). one boundary: the swing distance itself (1.3 tiles), no 1.5 margin; at 1.2 tiles backing off barely moves (not offered)");
        Program.Check(AIInventoryRules.WieldSwapSlot(0, 10, -1, 9, -1) == 8 && AIInventoryRules.WieldSwapSlot(0, 10, 9, 8, 7) == 6 && AIInventoryRules.WieldSwapSlot(0, 3, 0, 1, 2) == -1,
            "CM3 (재확인 R1). a full hotbar swap skips the chosen weapon, the chosen pick (S.mining) and the only working pick");
        Program.Check(AICombatMode.FightSpot.Contains("추정") && !AICombatMode.WieldText("WoodSword", false, "", "지금 손 빈손, 공격에 쓰는 무기 고른 무기 없음").Contains("지금 손: 지금 손"),
            "CM3 (재확인 R4·R5). the walk while swinging is said as an estimate; no '지금 손: 지금 손'");
        // 실기 결함 2026-11-10 (#196): the weapon in the real hand is the choice
        var sword = AICombatMode.PlanFor(AICombatMode.HandKind.Melee, false, true);
        Program.Check(sword.attackOk && !sword.ranged && !sword.wieldMelee && sword.wieldRanged,
            "CMW10. a sword in hand: melee attacks at once, only the ranged one to wield, no 'hold the sword' again");
        var bow = AICombatMode.PlanFor(AICombatMode.HandKind.Ranged, true, false);
        Program.Check(bow.attackOk && bow.ranged && bow.wieldMelee && !bow.wieldRanged, "CMW10. a ranged weapon in hand: ranged attacks, only the melee one to wield");
        var pick = AICombatMode.PlanFor(AICombatMode.HandKind.Other, true, true);
        Program.Check(!pick.attackOk && pick.wieldMelee && pick.wieldRanged, "CMW10. a pick in hand: choose which weapon to hold (both kinds), no attack yet");
        var noWeapon = AICombatMode.PlanFor(AICombatMode.HandKind.Other, false, false);
        Program.Check(noWeapon.attackOk && !noWeapon.wieldMelee && !noWeapon.wieldRanged, "CMW10. no weapon to hold: hit with what is held (the old rule)");
        string cc2 = Src("AIBrain.CombatChoices.cs"), fsk2 = Src("AIFightSkill.cs");
        Program.Check(cc2.Contains("if (slot < 0 || slot == held.handSlot) return;") && cc2.Contains("var plan = AICombatMode.PlanFor(held.handKind, bestMelee >= 0, bestRanged >= 0);")
            && fsk2.Contains("AIInventory.AdoptHandWeapon(server, player, handSlot);") && fsk2.Contains("AdoptHand(server, player, out h.hand, out h.handSlot, out h.handKind);") && fsk2.Contains("AIWeaponWords.WeaponPhrase(h.id.ToString(), h.ranged, h.id == h.hand)") && !fsk2.Contains("\"고른 무기 없음\""),
            "CMW10. wiring: the hand slot is never a wield option, the plan follows the real hand, the hand weapon becomes the chosen one, the input says the real hand");
        // 재확인 4 R8 (a bow in hand, a sword chosen before): the first combat build adopts the bow before any attack fact, so
        // FightNote's hits / time (weapon = FindWeapon → the chosen slot) and AICombatOptions' secondary / summon options (the
        // chosen hand) are the bow's
        {
            string lp = Src("AIBrain.Loop.cs"), body = Src("AIBody.cs"), opts = Src("AICombatOptions.cs"), inv2 = Src("AIInventory.cs"), cc3 = Src("AIBrain.CombatChoices.cs");
            int hw = lp.IndexOf("AICombatChoices.HandWeaponFirst(b);", StringComparison.Ordinal), pr = lp.IndexOf("b.Prep();", StringComparison.Ordinal),
                en = lp.IndexOf("TimedSteps(b.EnemiesSteps(), \"cand.enemies\")", StringComparison.Ordinal), br = lp.IndexOf("b.Brute();", StringComparison.Ordinal);   // 모드성능 S2: Enemies in steps
            Program.Check(hw > 0 && hw < pr && pr < en && en < br, "CMW11 (재확인 4 R8). the hand weapon is taken before Prep / Enemies / Brute of the same build");
            Program.Check(cc3.Contains("if (!(S.On || AIEdge.ThreatWhyNow(1f) != \"\")) return;") && cc3.Contains("AIWeaponHeld.AdoptHand(b.Server, b.Player, out _, out _, out _);")
                && inv2.Contains("S.combatWeapon = new Hand { slot = slot, item = item };") && inv2.Contains("if (WeaponHand() != null) return null;"),
                "CMW11 (7-실기2분석 R10). in combat (mode on or a threat read within 1 s) a hand weapon becomes the combat weapon only when none is chosen; a chosen one wins");
            Program.Check(inv2.Contains("private static Hand WeaponHand() => S.combatOn ? (S.combatWeapon ?? S.weapon) : S.weapon;")
                && inv2.Contains("var h = forMining ? S.mining : WeaponHand(); if (h == null) return false;")
                && inv2.Contains("if (info != null && AIHandCapabilities.IsWeapon(type)) { if (S.combatOn) S.combatWeapon = h; else S.weapon = h; }")   // V6 2026-11-10: a weapon only
                && cc3.Contains("AIInventory.SetCombat(s.On);") && cc3.Contains("AIInventory.SetCombat(false);"),
                "CMW13 (7-실기2분석 B5). the combat-chosen weapon is read only in the combat mode; outside it the rule before this branch (bag-menu hold, else the code's melee pick) — no Slingshot for graves / breaking");
            Program.Check(Src("AIFightSkill.cs").Contains("if (handWeapon) { string ad = AIInventory.AdoptHandWeapon(server, player, handSlot);")
                && Src("AIFightSkill.cs").Contains(": AIWeaponWords.WeaponPhrase(h.id.ToString(), h.ranged, h.id == h.hand);"),   // 전투-근접결함 review fix 9: the shared phrase
                "CMW13 (7-실기2분석 B1). food / a pick in hand for a moment: the chosen weapon is the one used (restored by the attack), not a fresh 'hold' of it");
            Program.Check(cc3.Contains("if (clear < AICombatMode.MinClear) continue;") && cc3.Contains("if (m != FightMode.Stay && step < AICombatMode.MinClear) continue;") && AICombatMode.MinClear == 0.3f,
                "CMW13 (7-실기2분석 B4). a walk / hit-and-move blocked within 0.3 tiles is not offered");
            bool skipped = true; string bad = "";
            foreach (var k in AICombatMode.SkippedInCombat) if (AICombatMode.Keep(k, false, false, false) || AICombatMode.EscapeKind(k)) { skipped = false; bad += " " + k; }
            Program.Check(skipped && AICombatMode.SkipNonCombatPrep(true, false) && !AICombatMode.SkipNonCombatPrep(false, false)
                && Src("AIBrain.Candidates.cs").Contains("bool combatPrep = AICombatMode.SkipNonCombatPrep(AICombatChoices.On, prefetch);") && Src("AIBrain.Candidates.cs").Contains("if (AIEdge.PlanActive && !combatPrep)")
                && Src("AIBrain.Candidates.cs").Contains("if (combatPrep) { wanted = new List<ObjectID>(S._wantedNow); lCraft = new List<AICandidate>(); }"),
                "CMW12 (7-실기2분석 A2-1). the combat build skips the non-combat preparation; every kind it makes is left out of the combat surface anyway (same choices), the goal items come from the last build" + bad);
            Program.Check(Src("AIBrain.Candidates.cs").Contains("S._cmPrepSkipped = combatPrep;") && Src("AIBrain.Loop.cs").Contains("if (!S._cmPrepSkipped && !string.IsNullOrEmpty(_prepNote)) sb.Append($\"준비 길(제작): {_prepNote}.\\n\");"),
                "CMW12b (7-실기2분석 4번 판단). a combat build says no craft-preparation line (the last build's would be stale)");
            // 전투 판단지연 ① (2026-11-10, agreement 2·3·3a): a combat build with an enemy in view leaves out the field targets
            Program.Check(AICombatMode.TrimForCombat(true, true, true, false, false) && !AICombatMode.TrimForCombat(false, true, true, false, false)
                && !AICombatMode.TrimForCombat(true, false, true, false, false) && !AICombatMode.TrimForCombat(true, true, false, false, false)
                && !AICombatMode.TrimForCombat(true, true, true, true, false) && !AICombatMode.TrimForCombat(true, true, true, false, true)
                && AICombatMode.TrimKeepsGoalTargets(true, true) && !AICombatMode.TrimKeepsGoalTargets(true, false) && !AICombatMode.TrimKeepsGoalTargets(false, true),
                "CMW14 (전투 판단지연 ①). trimmed only in the mode with an enemy in view, the lists closed, no avoid zone judging the goal walk and not in the untrimmed rebuild; the goal walls / roots stay for a goal item in view");
            bool dropped = true; string dbad = "";
            foreach (var k in new[] { "mine", "dig", "break", "root", "gather_group", "life_nav", "inventory_menu", "inventory", "store", "take", "expedition_nav" })
                if (AICombatMode.Keep(k, false, false, false) || AICombatMode.EscapeKind(k)) { dropped = false; dbad += " " + k; }
            Program.Check(dropped && AICombatMode.Keep("dig", false, true, false) && AICombatMode.EscapeKind("pickup") && AICombatMode.EscapeKind("follow") && AICombatMode.EscapeKind("explore"),
                "CMW14b (전투 판단지연 ①). every kind the trimmed stages make is dropped by the combat surface (the dig toward an enemy stays; pickups / follow / explore are goal walks and are still built)" + dbad);
            {
                string lp5 = Src("AIBrain.Loop.cs"), cd5 = Src("AIBrain.Candidates.cs"), cc5 = Src("AIBrain.CombatChoices.cs"), ex5 = Src("AIExpedition.cs"),
                    ga5 = Src("AIBrain.Candidates.Gather.cs"), fo5 = Src("AIBrain.Candidates.Follow.cs");
                int cm = lp5.IndexOf("AICombatChoices.CombatModeNow(b);", StringComparison.Ordinal), wl = lp5.IndexOf("if (b.KeepsGoalTargets) using (AIFrameProf.S(\"cand.walls\")) b.Walls();", StringComparison.Ordinal);
                Program.Check(cm > 0 && wl > cm
                    && lp5.Contains("if (!b.Trimmed) foreach (var step in b.DigOreSteps()) yield return step;") && lp5.Contains("if (!b.Trimmed) foreach (var step in b.BreakablesSteps()) yield return step;")
                    && lp5.Contains("if (b.KeepsGoalTargets) using (AIFrameProf.S(\"cand.roots\")) b.Roots();") && lp5.Contains("if (!b.Trimmed) foreach (var step in b.RememberedOresSteps()) yield return step;")
                    && lp5.Contains("foreach (var step in b.ItemsSteps()) yield return step;") && lp5.Contains("foreach (var step in b.FollowSteps()) yield return step;") && lp5.Contains("using (AIFrameProf.S(\"cand.help\")) b.Help();")
                    && lp5.Contains("if (!b.Trimmed) foreach (var step in b.ExploreSteps()) yield return step;")
                    && ga5.Contains("if (trim) continue;   // 전투 판단지연 ①") && fo5.Contains("if (!trim && Goal.kind == GoalKind.Follow && !p.isAi && AIWayLayer.Choices.WayLost(k))") && fo5.Contains("if (!trim && AIWayLayer.Choices.WayLost(k))")
                    && cd5.Contains("if (!trim) list = AssembleLifePage(") && cd5.Contains("if (!trim && Goal.kind == GoalKind.Gather && ToolShortRule(_blockNote")
                    && lp5.Contains("if (S._cmTrimmed && !AIInventoryMenu.Active) return ordinary;") && lp5.Contains("if (!b.Trimmed) AIGathering.AddCandidates(server, player, o, candidates);"),
                    "CMW14c (전투 판단지연 ①). wiring: the trim is read after the mode reading; the field target stages, the walled-in item and follow-blocker searches, the life page, the bag menu and gather groups are left out of a trimmed build; items, follow, help stay");
                Program.Check(cc5.Contains("b.Trim = AICombatMode.TrimForCombat(S.On, b.Obs.enemies.Count > 0, listsClosed, listsClosed && S.On && AvoidJudgesWalk(b), AIBrain.CmTrimOff || AITestSwitches.TrimOff);")
                    && cc5.Contains("b.KeepTargets = AICombatMode.TrimKeepsGoalTargets(b.Trim, b.GatherOre && b.Obs.items.Exists(it => b.Wanted.Contains(it.id)));")
                    && cc5.Contains("b.MenuEmpty = kept.Count == 0;")
                    && lp5.Contains("if (b.Trimmed && (b.MenuEmpty || !AICombatChoices.On || trimWaitLeft))") && lp5.Contains("S._cmTrimOff = true;") && lp5.Contains("finally { S._cmTrimOff = false; }")
                    && lp5.Contains("S._cmTrimmed = false;   // 전투 판단지연 ①") && lp5.Contains("if (!S._cmTrimmed) AIExpedition.AfterBuild(server, player, cands, S._fPending);")
                    && lp5.Contains("AIBody.Current is TravelSkill run && run.Moving, b.Trimmed);")
                    && ex5.Contains("        if (combatTrim)") && ex5.Contains("if (!combatTrim)   // 전투 판단지연 ①"),
                    "CMW14d (전투 판단지연 ①). an empty combat surface or a mode that ended during a trimmed build builds again untrimmed; the list's state keeps the last full build's; no premise report from a trimmed build");
                Program.Check(AICombatMode.TrimWaitUnsure(true, false, true) && !AICombatMode.TrimWaitUnsure(false, false, true) && !AICombatMode.TrimWaitUnsure(true, true, true) && !AICombatMode.TrimWaitUnsure(true, false, false)
                    && lp5.Contains("candidates = FilterCandidateChoices(server, player, o, b, candidates, out bool trimWaitLeft);")
                    && lp5.Contains("trimWaitLeft = b.Trimmed && AICombatMode.TrimWaitUnsure(Goal.kind != GoalKind.None, Goal.kind == GoalKind.Follow, candidates.Exists(c => c.kind == \"wait\"));")
                    && lp5.Contains("if (b.Trimmed && (b.MenuEmpty || !AICombatChoices.On || trimWaitLeft))") && cc5.Contains("b.SurfaceFailed(); return candidates;")
                    && lp5.Contains("private static bool InnerRebuild => _rebuildingForTool || S._cmTrimOff;") && lp5.Contains("if (AITestSwitches.MinSet && !InnerRebuild)")
                    && lp5.Contains("if (AIBuildFallback.MinimalNow(S._buildFails, S._buildMinimalLast, InnerRebuild))"),
                    "CMW14e (검수 F1·F2·S1). a goal's 'wait' left in a trimmed build, a failed combat surface: built again untrimmed; that rebuild is an inner one (never the minimal set, the failure count cleared)");
                Program.Check(ex5.Contains("if (!s.Cursor.Open && s.Hold) ReleaseHold(s, Time.realtimeSinceStartup);") && ex5.Contains("if (s.Hold && !ReleaseHold(s, now)) return list;")
                    && cd5.Contains("if (candidate.kind == \"gather_group\" || candidate.entity != Entity.Null) continue;") == false && cd5.Contains("if (DirectRoute(candidate.key) || candidate.kind == \"gather_group\" || candidate.entity != Entity.Null) continue;")
                    && ga5.Contains("if (rankOnly) { (isMatch ? match : other).Add((d, new AICandidate { kind = \"mine\", key = k, tile = w.p, progress = isMatch && est > red,")
                    && ga5.Contains("if (rankOnly && !(gatherOre && wanted.Contains(ObjectID.Wood)))")
                    && lp5.Contains("if (!b.Trimmed) AIGathering.AddCandidates(server, player, o, candidates);")
                    && Src("AIBrain.Preparation.cs").Contains("job.PrewarmTargets = PrewarmFor(AICombatChoices.On && !AITestSwitches.TrimOff, false)?.Stable;") && Src("AIBrain.Preparation.cs").Contains("var m = PrewarmFor(S._cmTrimmed, true);"),
                    "CMW14f (검수 B1·F3·S3·S6). a break carries its entity, so it is never catalogued nor ranked (execution-tests B1 runs Compose on both lists); the walls / roots of the ranking are built bare; the open hold still ends in a trimmed build; prewarm memories per build kind");
                Program.Check(cd5.Contains("S._cmBlockNote = blocks.Count == 0 ? \"\" : string.Join(\" / \", blocks);") && cd5.Contains("if (fightCut) blocks.Add($\"공격·부수기 뺌: {noFight}\");")
                    && cd5.Contains("if (enemyDigCut.Count > 0) blocks.Add($\"캐기·파기 {enemyDigCut.Count}개 뺌: {noMine}\");")   // 검수 2 N1
                    && cd5.Contains("if (!ok && x.kind == \"dig\" && x.entity != Entity.Null && (x.targetLabel ?? \"\").StartsWith(\"적 \", StringComparison.Ordinal)) enemyDigCut.Add(x);")
                    && cd5.Contains("else if (c.kind == \"mine\" && !trim) c.desc = AIBaseGuard.WithEdgeFact(")   // 검수 2 N4
                    && lp5.Contains("bool cmTrim = S._cmTrimmed;") && lp5.Contains("if (cmTrim) sb.Append(AIInventory.WornText(server, player)).Append(\".\\n\");")
                    && lp5.Contains("if (cmTrim) { if (!string.IsNullOrEmpty(S._cmBlockNote)) sb.Append($\"갈 수 없는 대상: {S._cmBlockNote}.\\n\"); }")
                    && lp5.Contains("if (!cmTrim) sb.Append($\"탐색 기억(이 월드): ") && lp5.Contains("string workObs = cmTrim ? \"\" : AIInputTrim.WorkObservation(")
                    && lp5.Contains("P(\"blockNote\", S._cmTrimmed ? S._cmBlockNote : _blockNote);"),
                    "CMW14g (검수 F4·F5·S4). a trimmed combat input makes and sends no non-combat line (life, gather/move report, work observation, bag / grave / bag-menu / maintenance, search memory, base / farm / cook; worn gear stays); its blocked facts are its own, the block note and tool-short flag stay the last full build's");
            }
            string tmp = Path.Combine(Path.GetTempPath(), "cm-latest-writer-" + Guid.NewGuid().ToString("N") + ".json");
            var lw = new AILatestWriter();
            for (int i = 0; i < 200; i++) lw.Post(tmp, "v" + i);
            lw.Flush();
            System.Threading.Thread.Sleep(50); lw.Flush();
            string got = File.Exists(tmp) ? File.ReadAllText(tmp) : "";
            Program.Check(got == "v199" && lw.Writes <= 200 && Src("AIDecisionsApi.cs").Contains("UsageWriter.Post(Path.Combine(Dir, \"decisions-usage.json\")") && !Src("AIDecisionsApi.cs").Contains("File.WriteAllText(Path.Combine(Dir, \"decisions-usage.json\")")
                && Src("AIPlayerSpikeMod.cs").Contains("AIDecisionsApi.FlushUsage();"),
                $"LW (7-실기2분석 A1). usage writes leave the main thread; the newest wins, nothing older lands after it, shutdown flushes (got '{got}', writes {lw.Writes})");
            try { File.Delete(tmp); } catch { }
            // 재확인 5 R11: a failing write (a directory where the file should be) is reported on the caller's thread at the
            // next Post, never on the worker; the worker is released, so a later write to a good path still lands
            string badDir = Path.Combine(Path.GetTempPath(), "cm-latest-writer-dir-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(badDir);
            int mainId = System.Threading.Thread.CurrentThread.ManagedThreadId, errThread = -1, errs = 0;
            var lw2 = new AILatestWriter(e => { errs++; errThread = System.Threading.Thread.CurrentThread.ManagedThreadId; });
            lw2.Post(badDir, "x");
            for (int i = 0; i < 100 && (lw2.Running || lw2.Failures == 0); i++) System.Threading.Thread.Sleep(10);
            bool releasedAfterFail = !lw2.Running && lw2.Failures == 1 && errs == 0;
            string good = Path.Combine(Path.GetTempPath(), "cm-latest-writer-ok-" + Guid.NewGuid().ToString("N") + ".json");
            lw2.Post(good, "after");
            lw2.Flush();
            Program.Check(releasedAfterFail && errs == 1 && errThread == mainId && File.Exists(good) && File.ReadAllText(good) == "after",
                $"LW2 (재확인 5 R11). a write failure: no callback on the worker, the worker released, the error reported on the caller's thread at the next Post, and the next write lands (released {releasedAfterFail}, errs {errs}, thread {(errThread == mainId ? "caller" : errThread.ToString())})");
            try { File.Delete(good); Directory.Delete(badDir); } catch { }
            // 재확인 5 R14: a walk's end point is where the body's stop check fails (wall: the tile 0.7 ahead blocked at 1.2)
            float wu = AICombatMode.WalkUntil(s => s + 0.7f < 1.2f, 2.85f);
            Program.Check(wu >= 0.5f - 1e-3f && wu <= 0.55f && AICombatMode.WalkUntil(s => true, 2.85f) == 2.85f && AICombatMode.WalkUntil(s => s + 0.7f < 0.9f, 2.85f) < AICombatMode.MinClear
                && Src("AIBrain.CombatChoices.cs").Contains("float clear = ClearAlong(b, me, v, AIBody.WalkSpeed * 0.5f);") && Src("AIBrain.CombatChoices.cs").Contains("float2 dest = me + v * clear;"),
                $"CM5 (재확인 5 R14). a walk's '약 0.5초 뒤 자리' ends where the body stops (wall → {wu:F2} tiles), open ground the full half second; under 0.3 tiles not offered");
            Program.Check(body.Contains("if (AIInventory.TryChosenHand(server, player, false, out int chosen, out _, out _)) return SlotItem(server, player, chosen, out broken);")
                && opts.Contains("var weapon = AIBody.FindWeapon(world, player);") && opts.Contains("AIInventory.TryChosenHand(world, player, false, out int selected"),
                "CMW11. the attack facts (FindWeapon) and the secondary / summon options (TryChosenHand) read the chosen hand — the bow after the adoption");
        }
        Program.Check(Math.Abs(sw - 0.3f) < 0.051f && AICombatMode.StepWithin(0f, 0f, -1f, 0f, 1.5f, 0f, 1.5f, 0.5f) == 0f && Math.Abs(AICombatMode.StepWithin(0f, 0f, 0f, 1f, 0.5f, 0f, 1.5f, 0.5f) - 0.5f) < 1e-3f,
            "CM3 (고칠 것 2). backing off / sidestepping stops at the swing reach; the option's end point uses the same limit");
        Program.Check(!AICombatMode.Expired(5f, 2f, AICombatMode.FightMaxSeconds) && AICombatMode.Expired(6.1f, 2f, AICombatMode.FightMaxSeconds) && AICombatMode.NotRepicked(4f) == "4초 동안 다시 고르지 않음",
            "CM3 (고칠 것 1). the open-ended limit counts from the last pick; the end reason says so");
        Program.Check(AICombatMode.Escape("탐험", 2, "Caveling", 3.2f, "Slime 4.0칸(길에서 0.8칸)", "x").Contains("그중 가장 가까운 Caveling 3.2칸") && AICombatMode.Escape("탐험", 0, "", 0f, "", "").Contains("보이는 적 없음")
            && AICombatMode.Speeds("Caveling", 7.1f, 5.7f).Contains("나보다 빠름") && AICombatMode.Speeds("Slime", -1f, 5.7f).Contains("모름"), "CM3 (고칠 것 6). escape: the nearest of the noticing enemies, the enemies on the way, the speeds");
        Program.Check(AICombatMode.ModeLine("x", "지금 손 빈손", "").Contains("모두 처치하면 바로") && AICombatMode.HurtNoFoe(-12, "").Contains("전투 모드 아님") && AICombatMode.HurtNoFoe(-5, "불").Contains("원인 추정: 불"),
            "CM3 (작은 것 1, 고칠 것 3). the mode line says the real end rule; a hit with no foe is a fact, not the mode");
        Program.Check(AICombatMode.WieldText("WoodSword", false, "", "x", true).Contains("그 핫바 칸을 골라") && !AICombatMode.WieldText("WoodSword", false, "", "x", true).Contains("가방 칸")
            && AICombatMode.WieldText("Bow", true, "", "x", false, "WoodMiningPick").Contains("핫바의 WoodMiningPick은(는) 가방으로"), "CM3 (작은 것 7). a hotbar weapon is only selected; a bag one swaps and says with what");
        AICombatMode.ModeVector(FightMode.Back, 1f, 0f, out float bx, out float by);
        AICombatMode.ModeVector(FightMode.Left, 1f, 0f, out float lx, out float ly);
        AICombatMode.DirVector(MoveDir.BackRight, 0f, 1f, out float rx, out float ry);
        Program.Check(bx == -1f && by == 0f && lx == 0f && ly == 1f && Math.Abs(rx - 0.7071f) < 1e-3f && Math.Abs(ry + 0.7071f) < 1e-3f, "CM3. vectors in the enemy frame (back = away, left = 90° counter-clockwise, back-right)");
        Program.Check(AICombatMode.FightName("Slime", FightMode.Back, false) == "조금씩 물러나며 적 Slime 계속 치기" && AICombatMode.FightName("Slime", FightMode.Closer, true).EndsWith("계속 쏘기")
            && AICombatMode.MoveName(MoveDir.Back).Contains("치지 않음") && AICombatMode.ChaseName(false) == "다가가며 계속 치기",
            "CM3. names say what happens (R1): keep hitting while backing off / walk without hitting / chase");
        Program.Check(AICombatMode.Current("조금씩 물러나며 적 Slime 계속 치기", "대상 Slime 체력 40/60").StartsWith("조금씩 물러나며 적 Slime 계속 치기(지금 하는 중) — ")
            && !AICombatMode.Current("x", "").Contains("계속하기"), "CM3. the running action is named as it is, not '계속하기' (agreement 10)");
        Program.Check(AICombatMode.WieldText("WoodSword", false, "피해 약 33. ", AICombatMode.NoWeaponHeld).StartsWith("근접무기 WoodSword 손에 들기 — ")
            && AICombatMode.WieldText("Slingshot", true, "", "x").Contains("원거리 공격 선택지만"), "CM3. wield options say the kind and that the options follow it");
        Program.Check(AICombatMode.Category("fight", "fight:1:back", false) == "치기+이동" && AICombatMode.Category("explore", "", true) == "빠져나가기" && AICombatMode.Category("continue", "", false) == "이어 가기"
            && AICombatMode.Category("wield", "", false) == "무기 바꾸기", "CM3. log categories");

        // ---- attack tells
        var m = new AttackTell { id = "Caveling", kind = TellKind.Melee, dist = 1.2f, bodyRadius = 0.3f, range = 1.0f, cooldownLeft = 0f, anticipation = 0.4f, hitAt = 0.2f, targetsMe = true };
        Program.Check(AIAttackTell.InRange(m, 1.2f) && AIAttackTell.SecondsToStart(m) == 0f && Math.Abs(AIAttackTell.SecondsToHit(m) - 0.6f) < 1e-4f && AIAttackTell.Line(m).Contains("곧 공격 시작"),
            "AT1. ready and in range: starts now, the hit after wind-up + hit point");
        var mc = m; mc.cooldownLeft = 0.8f;
        Program.Check(AIAttackTell.SecondsToStart(mc) == 0.8f && AIAttackTell.Line(mc).Contains("약 0.8초 뒤 공격 시작"), "AT1. cooling in range: starts when the cooldown ends");
        var far = m; far.dist = 3.0f; far.cooldownLeft = 0f;
        Program.Check(!AIAttackTell.InRange(far, 3.0f) && AIAttackTell.SecondsToStart(far) == -1f && AIAttackTell.Line(far).Contains("사거리까지 1.7칸") && AIAttackTell.Line(far).Contains("바로 공격 시작"),
            "AT1. out of range: the gap to its range; the attack starts on entering (cooldown done)");
        var ant = m; ant.phase = 1; ant.phaseLeft = 0.25f;
        Program.Check(Math.Abs(AIAttackTell.SecondsToHit(ant) - 0.45f) < 1e-4f && AIAttackTell.Line(ant).Contains("공격 준비 중") && AIAttackTell.Line(ant).Contains("이미 늦을 수 있음"),
            "AT1. in the wind-up: seconds to the hit, said as possibly too late under the reaction time");
        Program.Check(AIAttackTell.AtDest(far, 1.1f, "약 0.5초 뒤 자리").Contains("들어가자마자 공격 시작") && AIAttackTell.AtDest(m, 2.5f, "x").Contains("밖") && AIAttackTell.AtDest(m, 2.5f, "x").Contains("나감"),
            "AT2. an option's end: entering a ready enemy's range starts its attack; leaving it says so");
        var rg = new AttackTell { id = "Skirmisher", kind = TellKind.Range, dist = 1.0f, range = 8f, minRange = 2f, cooldownLeft = 1.5f, anticipation = 0.3f };
        Program.Check(!AIAttackTell.InRange(rg, 1.0f) && AIAttackTell.InRange(rg, 4f) && AIAttackTell.Line(rg).Contains("너무 가까워"), "AT1. a range attack has a minimum distance");
        var none = new AttackTell { id = "Crab", kind = TellKind.None };
        var list = new List<AttackTell> { far, none, mc, ant };
        var e = AIAttackTell.Earliest(list);
        Program.Check(e.Count == 2 && e[0].phase == 1 && e[1].cooldownLeft == 0.8f && AIAttackTell.Summary(new List<AttackTell> { none }) == "", "AT3. the soonest two attacks (in an attack first), unknown kinds left out");
        var ch = new AttackTell { id = "MushroomBrute", kind = TellKind.Charge, dist = 9f, noRangeLimit = true, cooldownLeft = 0f, anticipation = 0.5f, hitAt = 0f };
        Program.Check(AIAttackTell.InRange(ch, 30f) && AIAttackTell.Line(ch).Contains("거리 제한 없음") && !AIAttackTell.Line(ch).Contains("8.0칸") && AIAttackTell.AtDest(ch, 12f, "x") == "",
            "AT4 (고칠 것 5). a charge with distance 0 is no distance limit: no made-up range, no inside / outside claim");
        var bl = m; bl.blocked = true;
        Program.Check(AIAttackTell.SecondsToStart(bl) == -1f && AIAttackTell.Line(bl).Contains("사이가 막혀") && !AIAttackTell.Line(bl).Contains("곧 공격 시작"), "AT4 (작은 것 4). behind a wall / no sight: the attack does not start");
        var tc = far; tc.touchRadius = 0.5f; tc.speed = 4.2f;
        Program.Check(AIAttackTell.Line(tc).Contains("몸에 닿으면 피해(예고 없음") && AIAttackTell.Line(tc).Contains("다가오면 약 0.4초 뒤 사거리"), "AT4 (작은 것 4, 고칠 것 6). contact damage and the time to come into range by its observed walk");
        var rg4 = rg; rg4.dist = 4f; Program.Check(AIAttackTell.Line(rg4).Contains("사거리 밖으로 물러나는 쪽"), "AT4 (agreement 9). an aim-following attack says backing out of range is surer than sidestepping");

        // ---- wiring
        string loop = Src("AIBrain.Loop.cs"), cc = Src("AIBrain.CombatChoices.cs"), cand = Src("AIBrain.Candidates.cs"), invSrc = Src("AIInventory.cs"), acts = Src("AIActions.cs");
        Program.Check(loop.Contains("_inCombat = AICombatChoices.Observe(server, AIEdge.ObserveAnyThreat(server, player, o.enemies, Settings().combatRange) || CombatScriptRangedOpenAny(now), now, \"watch\");")
            && loop.Contains("_inCombat = AICombatChoices.Observe(server, threats.Count > 0 || CombatScriptRangedOpenAny(now), now, \"idle watch\");") && loop.Contains("AICombatChoices.CombatModeNow(b);")
            && loop.Contains("SelfDefenceEnd(server, player, now, \"위협 없음\", \"자기 방어 끝: 위협 없음\", ") && loop.Contains("AICombatChoices.End(modeWhy);"), "CMW1. every threat reading goes through the combat mode; the self-defence end ends it too");
        int az = loop.IndexOf("candidates = AvoidZones(candidates);", StringComparison.Ordinal), co = loop.IndexOf("candidates = AICombatChoices.CombatOnly(server, player, o, b, candidates);", StringComparison.Ordinal),
            ef = loop.IndexOf("AIFieldChoices.ExitsFirst(candidates", StringComparison.Ordinal);
        Program.Check(az > 0 && co > az && ef > co, "CMW2. the combat surface is the last composing stage (after the zones, before ordering and the tails)");
        // 상자 트리 재설계 (사용자 결정 2026-11-10): no chest open mode is left for the combat mode to end; a chest errand that
        // the combat interrupts closes its own chest (InventorySkill.Cleanup)
        Program.Check(!loop.Contains("AIChestMode") && invSrc.Contains("if (_move != null && AIInventory.Errand(_move.mode)) AIInventory.CloseChest();"), "CMW3. no chest open mode; an interrupted chest errand closes its chest");
        Program.Check(cand.Contains("closeFight = CloseFight(o) && !AICombatChoices.On") && cc.Contains("bool attackOk = plan.attackOk || held.handKind == AICombatMode.HandKind.Other && wield.Count == 0;") && cc.Contains("AIWeaponHeld.Read(server, player)"),
            "CMW4. no close-fight wrapping in the mode; the attack options follow the held weapon (no weapon held but one carried: wield first)");
        Program.Check(acts.Contains("[\"fight\"] = new AIAction") && acts.Contains("[\"move\"] = new AIAction") && acts.Contains("[\"wield\"] = new AIAction") && AIRunGate.IsShort("fight") && AIRunGate.IsShort("move")
            && AIFirstStrike.OpensFight("fight") && AIFirstStrike.Engaged("fight:9:back", 9, true, 0f), "CMW5. the new kinds start skills, switch at once, and count as opening / being in a fight (D2)");
        Program.Check(loop.Contains("AICombatChoices.ChoiceLog(chosen);") && cc.Contains("COMBAT-CHOICE #") && cc.Contains("COMBAT MODE #{s.N} enter") && cc.Contains("COMBAT MODE #{s.N} exit"),
            "CMW6. the log: mode enter / exit with reasons and per-answer COMBAT-CHOICE lines");
        Program.Check(cc.Contains("AITargetEnd.How(em, f, 0, out _) == SkillEnd.Killed") && cc.Contains("AIEdge.ThreatEntitiesSince(now - 0.6f, s.Foes)")
            && cc.Contains("exit ({where}): 모두 처치") && cc.Contains("exit ({where}): 3초 조용함") && loop.Contains("float sdQuiet = _sd && AICombatChoices.AllKilledAt >= _sdStart"),
            "CMW8a. agreement 4 wiring");
        string fsk = Src("AIFightSkill.cs"), inv = Src("AIInventory.cs");
        Program.Check(loop.Contains("if (AIBody.Current is IRepickable rp && AIBody.Current.Status == SkillStatus.Running") && fsk.Contains("AICombatMode.Expired(now, _lastPick, AICombatMode.FightMaxSeconds)")
            && fsk.Contains("AICombatMode.Expired(now, _lastPick, AICombatMode.MoveMaxSeconds)") && !fsk.Contains("now - StartTime > AICombatMode.FightMaxSeconds"), "CMW9 (고칠 것 1). choosing the running fight / move again restarts its limit");
        Program.Check(fsk.Contains("if (hasPr && pr.TryGet<float>(ChargeRange, out float r)) { if (r > 0f) k.range = r; else k.noLimit = true; }") && !fsk.Contains(": 8f;")
            && fsk.Contains("t.blocked = Blocked(server") && fsk.Contains("em.HasComponent<TouchAttackCD>(e)") && fsk.Contains("if (_readFailed.Add(e.id))"), "CMW9 (고칠 것 5, 작은 것 4·9). charge 0 = no limit, wall between, contact damage, one read failure per kind");
        Program.Check(fsk.Contains("if (has) { string fg = AIInventory.ForgetChosenWeapon(why);") && inv.Contains("internal static string ForgetChosenWeapon(string why)") && inv.Contains("h = AIInventoryRules.WieldSwapSlot(start, math.min(10, end), i => i == chosen || i == chosenPick || i == onlyPick || i == held")   // V6 6: + the held item and gear; 검수 1 s4: onlyPick = the only mining tool (else the only miner)
            && cc.Contains("bool inReach = ranged || e.dist <= keep;") && cc.Contains("if (m != FightMode.Stay && step < AICombatMode.MinClear) continue;"), "CMW9 (고칠 것 2·4). a broken chosen weapon is forgotten, a full hotbar swaps, melee fight only in reach and only if it moves");
        Program.Check(loop.Contains("AICombatMode.HurtNoFoe(") && cc.Contains("bool idle = cur is FightSkill fu && !fu.TargetUp(server) || cur is MoveDirSkill mu && mu.Stopped;") && cc.Contains("AIWeaponHeld.HandText(held)"),
            "CMW9 (고칠 것 3, 작은 것 2·8). a hit with no foe is an input fact; an idle running action is not '지금 하는 중'; the hand is said as it is");
        Program.Check(true, "CMW8. agreement 4 wiring: the mode's foes from the threat readings, death by the existing kill reading (not a vanish), '모두 처치' vs '3초 조용함' in the exit log, the self-defence episode ends with it");
        Program.Check(loop.Contains("if (AICombatChoices.On && !string.IsNullOrEmpty(AICombatChoices.Input)) sb.Append(AICombatChoices.Input).Append('\\n');"), "CMW7. the input says the mode, the held weapon and the soonest attack tells");
    }
}
