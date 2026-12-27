using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class WalkStage3bTests
{
    static string ScriptsRoot => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");

    public static void Run()
    {
        W3b1_IsAsTunnelSkillSitesAndNoGotoSkill();
        W3b2_TunnelSegmentWalkAndFailContracts();
        W3b3_ErrandSingleWalkAndDoorContract();
        W3b4_FastWalkBlockedTargetContract();
        W3b5_FollowNearStandableAndStateMachine();
        W3b6_FollowFailureMemoryClassification();
        W3b7_FollowSkillStructureAndWording();
        W3b8_WalkOnlyWiringAndFastWalkZeroPlan();
        FollowScene.FollowTickTests.Run();
    }

    // Checks the exact 1:1 per-method count of `is`/`as TunnelSkill` type-test sites in Scripts/,
    // ensures GotoSkill is removed, and verifies !IsFastWalk guards where planned tunnels and FastWalk differ.
    static void W3b1_IsAsTunnelSkillSitesAndNoGotoSkill()
    {
        var expectedCounts = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["AIApproachRules.cs:DestWalk:is"] = 1,
            ["AIBrain.Candidates.Combat.cs:RetreatOptions:is"] = 1,
            ["AIBrain.Candidates.Explore.cs:DigOutSteps:is"] = 1,
            ["AIBrain.Candidates.Explore.cs:JudgeDigs:is"] = 1,
            ["AIBrain.Candidates.Explore.cs:ExploreSteps:is"] = 1,
            ["AIBrain.Candidates.cs:AssembleSteps:is"] = 1,
            ["AIBrain.MoveScript.cs:MoveScriptEnded:is"] = 1,
            ["AIBrain.MoveScript.cs:DigExploreSummary:as"] = 1,
            ["AIBrain.MoveScript.cs:MoveScriptPick:is"] = 1,
            ["AIBrain.NoProgress.cs:InstantDoneNote:is"] = 1,
            ["AIBrain.StepScript.cs:RunningPlannedRoute:is"] = 2,
            ["AIBreakSkills.cs:Begin:is"] = 1,
            ["AIFarExplore.cs:<ctor>:is"] = 1,
            ["AIFarExplore.cs:WalkEnded:is"] = 1,
            ["AIFarmFetch.cs:Ended:is"] = 1,
            ["AIFarmSeedFetch.cs:Ended:is"] = 1,
        };

        var foundCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        int totalFound = 0;
        var gotoHits = new List<string>();
        foreach (var file in Directory.GetFiles(ScriptsRoot, "*.cs", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(ScriptsRoot, file).Replace('\\', '/');
            var root = RoslynRules.ParseFullPath(file);

            foreach (var tok in root.DescendantTokens())
            {
                if (tok.IsKind(SyntaxKind.IdentifierToken) && tok.ValueText == "GotoSkill")
                    gotoHits.Add($"{rel}:{tok.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
            }

            if (rel.StartsWith("Core/", StringComparison.Ordinal)) continue;

            foreach (var node in root.DescendantNodes())
            {
                string kind = null;
                if (node is BinaryExpressionSyntax bin && (bin.IsKind(SyntaxKind.IsExpression) || bin.IsKind(SyntaxKind.AsExpression))
                    && bin.Right.ToString() == "TunnelSkill")
                    kind = bin.IsKind(SyntaxKind.IsExpression) ? "is" : "as";
                else if (node is IsPatternExpressionSyntax pat && pat.Pattern is DeclarationPatternSyntax dp && dp.Type.ToString() == "TunnelSkill")
                    kind = "is";
                if (kind == null) continue;

                var method = node.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText ?? "<ctor>";
                string key = $"{rel}:{method}:{kind}";
                foundCounts.TryGetValue(key, out int c);
                foundCounts[key] = c + 1;
                totalFound++;
            }
        }

        var mismatches = new List<string>();
        foreach (var kv in expectedCounts.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            foundCounts.TryGetValue(kv.Key, out int got);
            if (got != kv.Value) mismatches.Add($"{kv.Key}(want={kv.Value},got={got})");
        }
        foreach (var kv in foundCounts.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            if (!expectedCounts.ContainsKey(kv.Key)) mismatches.Add($"{kv.Key}(extra={kv.Value})");
        }
        int expectedTotal = expectedCounts.Values.Sum();
        bool gotoFileGone = !File.Exists(Path.Combine(ScriptsRoot, "AIGotoSkill.cs"));

        // Verify !IsFastWalk guards at all sites whose behavior must distinguish planned tunnels from FastWalk.
        string explore = File.ReadAllText(Path.Combine(ScriptsRoot, "AIBrain.Candidates.Explore.cs"));
        bool exploreOk = explore.Contains("if (why == null || !wantExplore || (cur is TunnelSkill ts && !ts.IsFastWalk) || !canMine) yield break;")
            && explore.Contains("if (!wantExplore || (cur is TunnelSkill ts && !ts.IsFastWalk) || !canMine) return;");

        string combat = File.ReadAllText(Path.Combine(ScriptsRoot, "AIBrain.Candidates.Combat.cs"));
        bool combatOk = combat.Contains("!(cur is TunnelSkill rft && !rft.IsFastWalk && rft.FillRetreat && rft.Key == $\"dig:{spawn.x},{spawn.y}\")");

        string brk = File.ReadAllText(Path.Combine(ScriptsRoot, "AIBreakSkills.cs"));
        bool brkOk = brk.Contains("AIBody.Current is TunnelSkill ts && !ts.IsFastWalk ? \"tunnel\"");

        string approach = File.ReadAllText(Path.Combine(ScriptsRoot, "AIApproachRules.cs"));
        bool approachOk = approach.Contains("if (cur is TunnelSkill ts)")
            && approach.Contains("if (!ts.IsFastWalk && ts.PlanNow != null && ts.PlanNow.path.Count > 0)")
            && approach.Contains("else if (ts.IsFastWalk)");

        Program.Check(gotoFileGone && gotoHits.Count == 0 && totalFound == expectedTotal && mismatches.Count == 0
            && exploreOk && combatOk && brkOk && approachOk,
            $"W3B-1. Global 1:1 is/as TunnelSkill inventory fixed (total={totalFound}/{expectedTotal} diff=[{string.Join(",", mismatches)}]), GotoSkill deleted ({gotoFileGone}, hits={gotoHits.Count}), !IsFastWalk guards (explore={exploreOk} combat={combatOk} break={brkOk} approach={approachOk})");
    }

    // Verifies TunnelSkill single-runner planned-mode segment wiring and failure contract classification.
    static void W3b2_TunnelSegmentWalkAndFailContracts()
    {
        string tun = File.ReadAllText(Path.Combine(ScriptsRoot, "AITunnelSkill.cs")).Replace("\r\n", "\n");
        var tunTree = RoslynRules.Parse("AITunnelSkill.cs");

        bool nonPartial = tun.Contains("public class TunnelSkill : AISkill");
        var targetProps = tunTree.DescendantNodes().OfType<PropertyDeclarationSyntax>()
            .Where(p => p.Identifier.ValueText == "Target").ToList();
        bool singleTarget = targetProps.Count == 1 && targetProps[0].Modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword));

        // A4 checks: HasRunningStep on all pending/next/critter guards, MaybeAhead before _segWalk.Step Moving return,
        // Cleanup stops the running segment and Progress shows the walking phase.
        var tickMethod = RoslynRules.FindMethod(tunTree, "Tick", "TunnelSkill");
        string tickText = tickMethod.ToFullString().Replace("\r\n", "\n");
        int maybeAheadIdx = tickText.IndexOf("MaybeAhead(server, player);", StringComparison.Ordinal);
        int segStepIdx = tickText.IndexOf("_segWalk.Step(", StringComparison.Ordinal);
        int movingReturnIdx = tickText.IndexOf("if (res.Status == WalkStatus.Moving) return res.Input;", StringComparison.Ordinal);
        bool tickGuardsOk = tun.Contains("private bool HasRunningStep => _segWalk.Active || _child != null;")
            && tickText.Contains("if (_fw.FillMode && _fw.Dug.Count > 0 && _segWalk.Active)")
            && tickText.Contains("if (!HasRunningStep && _critterRetry.Waiting(now)) return BodyInput.Idle;")
            && tickText.Contains("else if (!HasRunningStep && !NextStep(server, player, now, null)) return BodyInput.Idle;")
            && tickText.Contains("if (!HasRunningStep)\n        {\n            if (!NextStep(server, player, now, null)) return BodyInput.Idle;\n            if (!HasRunningStep) return BodyInput.Idle;")
            && maybeAheadIdx > 0 && segStepIdx > maybeAheadIdx && movingReturnIdx > segStepIdx;

        string cleanup = RoslynRules.FindMethod(tunTree, "Cleanup", "TunnelSkill").ToFullString();
        bool cleanupOk = cleanup.Contains("_segWalk.Stop();");
        string progText = RoslynRules.FindMethod(tunTree, "Progress", "TunnelSkill").ToFullString();
        bool progOk = progText.Contains("_segWalk.Active ? \", 지금 단계: 걷기\"");

        // A3 contract 1 (start rejection: End=None, Walk=null), contract 2 (segment failure: Carry WalkFailWords + FailEnd),
        // contract 3 (plan==null: End=None, Walk!=null).
        string startSeg = RoslynRules.FindMethod(tunTree, "StartWalkSegment", "TunnelSkill").ToFullString();
        bool startRejectOk = startSeg.Contains("Walk = null;") && startSeg.Contains("SkillEnd.None") && !startSeg.Contains("NoteWalk(");
        string walkFail = RoslynRules.FindMethod(tunTree, "WalkSegmentFailed", "TunnelSkill").ToFullString();
        bool segFailOk = walkFail.Contains("NoteWalk(WalkFailWords.Carry(res.FailWords, reason, lead, tail, leadShape, tailShape, $\"({at.x},{at.y})\")), res.FailEnd")
            && walkFail.Contains("CritterRetry(server, player, now, \"the walk found no way\", blockedAt.Value)")
            && walkFail.Contains("ObjectRetry(server, player, now, \"the walk found no way\", blockedAt.Value)");
        bool planNullOk = tun.Contains("if (plan == null) { Status = SkillStatus.Failed; Reason = NoteWalk(WalkFailWords.Of(\"\", why + FillWhyText, null, null, \"\", NavFail.None, null, \"\", (_lastPlanShape ?? why) + FillWhyShape)); return false; }")
            && tun.Contains("if (plan == null) { SummaryTail(server, player, out string sTail, out string sTailShape); Finish(SkillStatus.Failed, NoteWalk(WalkFailWords.Of(\"\", why + FillWhyText + sTail, null, null, \"\", NavFail.None, null, \"\", (_lastPlanShape ?? why) + FillWhyShape + sTailShape))); return false; }");

        // Core value comparison across the 6 A3 failure categories using WalkFailWords + WayNotes.OfEnd + AIWayMemory.
        var nw = new NoWayFacts { Start = (0, 0), Goal = (6, 0), Closest = (2, 0) };
        nw.Blocks.Add((NoWayBlock.Wall, "WallDirtBlock", "보이는 벽", new List<(int, int)> { (3, 0) }));
        var segWalkWords = WalkFailWords.Of("", nw.Reason("길 없음"), nw.KeyWords, nw.VisibleHead, " (길찾기 mod-astar)", NavFail.NoWay, nw);
        string lead = "(0,0)에 서서 (6,0) 쪽으로 가다가 같은 곳에서 실행 실패: ";
        string tail = " · 벽 0개 뚫음 · 가방 변화 없음";
        var carriedSeg = WalkFailWords.Carry(segWalkWords, segWalkWords.Reason, lead, tail);
        var planNullWords = WalkFailWords.Of("", "아직 못 본 곳을 지나야 함", null, null);

        var eStartReject = new WalkEnd { RunKey = "goto:9,9", ChoiceKey = "goto:9,9", Status = WalkEndStatus.Failed, End = SkillEnd.None, Reason = "목표 칸의 통행 가능성을 직접 관측한 정확한 기억이 없음", FailKey = "목표 칸의 통행 가능성을 직접 관측한 정확한 기억이 없음" };
        var eSegNoPath = new WalkEnd { RunKey = "dig:6,0", ChoiceKey = "dig:6,0", Status = WalkEndStatus.Failed, End = SkillEnd.NoPath, NavFail = carriedSeg.NavFail, NoWay = carriedSeg.NoWay, Reason = carriedSeg.Reason, FailKey = carriedSeg.KeyFor(carriedSeg.Reason) };
        var ePlanNull = new WalkEnd { RunKey = "dig:6,0", ChoiceKey = "dig:6,0", Status = WalkEndStatus.Failed, End = SkillEnd.None, Reason = planNullWords.Reason, FailKey = planNullWords.KeyFor(planNullWords.Reason) };
        var eMineFail = new WalkEnd { RunKey = "dig:6,0", ChoiceKey = "dig:6,0", Status = WalkEndStatus.Failed, End = SkillEnd.None, Reason = "같은 칸 (3,0)에서 실행 실패: 곡괭이 부족", FailKey = "같은 칸 (3,0)에서 실행 실패: 곡괭이 부족" };
        var eDown = new WalkEnd { RunKey = "dig:6,0", ChoiceKey = "dig:6,0", Status = WalkEndStatus.Failed, End = SkillEnd.Down, Reason = "AI가 쓰러짐", FailKey = "AI가 쓰러짐" };
        var tripStopFacts = new WalkStopFacts { Kind = WalkStop.TripNoGain };
        var eTripStop = new WalkEnd { RunKey = "dig:6,0", ChoiceKey = "dig:6,0", Status = WalkEndStatus.Failed, End = SkillEnd.None, Stop = WalkStop.TripNoGain, StopFacts = tripStopFacts, Reason = "먼 길 멈춤", FailKey = "먼 길 멈춤" };

        // Direct TunnelSkill ends carry IsWalkSkill=true (so FromEnd sets walkSkill=true); a non-walk parent carrying a Walk=null Mine failure gets ActFailed.
        var whyStartReject = WayNotes.OfEnd(eStartReject, walkSkill: true, notWalk: false, blastHeld: false);
        var whySegNoPath = WayNotes.OfEnd(eSegNoPath, walkSkill: true, notWalk: false, blastHeld: false);
        var whyPlanNull = WayNotes.OfEnd(ePlanNull, walkSkill: true, notWalk: false, blastHeld: false);
        var whyMineFail = WayNotes.OfEnd(eMineFail, walkSkill: true, notWalk: false, blastHeld: false);
        var whyMineFailInNonWalkParent = WayNotes.OfEnd(eMineFail, walkSkill: false, notWalk: false, blastHeld: false);
        var whyDown = WayNotes.OfEnd(eDown, walkSkill: true, notWalk: false, blastHeld: false);
        var whyTripStop = WayNotes.OfEnd(eTripStop, walkSkill: true, notWalk: false, blastHeld: false);

        bool coreMatrixOk = carriedSeg.Owns(carriedSeg.Reason)
            && carriedSeg.NavFail == NavFail.NoWay
            && carriedSeg.NoWay == nw
            && carriedSeg.Reason.EndsWith(tail, StringComparison.Ordinal)
            && carriedSeg.KeyFor(carriedSeg.Reason).Contains(nw.KeyWords)
            && whyStartReject == WayReason.Failed && !WayNotes.EndEvidence(eStartReject).NoWayEnd
            && whySegNoPath == WayReason.Failed && WayNotes.EndEvidence(eSegNoPath).NoWayEnd
            && whyPlanNull == WayReason.Failed && !WayNotes.EndEvidence(ePlanNull).NoWayEnd
            && whyMineFail == WayReason.Failed && !WayNotes.EndEvidence(eMineFail).NoWayEnd
            && whyMineFailInNonWalkParent == WayReason.ActFailed
            && whyDown == WayReason.None
            && whyTripStop == WayReason.Failed && !WayNotes.EndEvidence(eTripStop).NoWayEnd && eTripStop.StopFacts == tripStopFacts;

        Program.Check(nonPartial && singleTarget && tickGuardsOk && cleanupOk && progOk
            && startRejectOk && segFailOk && planNullOk && coreMatrixOk,
            $"W3B-2. TunnelSkill single-runner _segWalk wiring (nonPartial={nonPartial} singleTarget={singleTarget} tickGuards={tickGuardsOk} cleanup={cleanupOk} prog={progOk}) and A3 fail contracts (startReject={startRejectOk} segFail={segFailOk} planNull={planNullOk} coreMatrix={coreMatrixOk})");
    }

    // Verifies InventorySkill errand uses single _errandWalk with strict _walk separation, door guard, and real AIWalkStep coverage.
    static void W3b3_ErrandSingleWalkAndDoorContract()
    {
        string inv = File.ReadAllText(Path.Combine(ScriptsRoot, "AIInventory.cs")).Replace("\r\n", "\n");
        var invTree = RoslynRules.Parse("AIInventory.cs");

        var legacyHits = new List<string>();
        foreach (var tok in invTree.DescendantTokens())
        {
            if (tok.IsKind(SyntaxKind.IdentifierToken)
                && (tok.ValueText == "_errandNear" || tok.ValueText == "DropErrandNav" || tok.ValueText == "ErrandApproach"))
                legacyHits.Add(tok.ValueText);
        }

        string errandTick = RoslynRules.FindMethod(invTree, "ErrandTick", "InventorySkill").ToFullString().Replace("\r\n", "\n");
        string errandEnd = RoslynRules.FindMethod(invTree, "ErrandEnd", "InventorySkill").ToFullString().Replace("\r\n", "\n");
        string errandWalkFailed = RoslynRules.FindMethod(invTree, "ErrandWalkFailed", "InventorySkill").ToFullString().Replace("\r\n", "\n");
        string cleanup = RoslynRules.FindMethod(invTree, "Cleanup", "InventorySkill").ToFullString().Replace("\r\n", "\n");

        // _walk is strictly separated from errand execution/termination.
        bool walkSeparated = !errandTick.Contains("_walk.") && !errandEnd.Contains("_walk.")
            && errandEnd.Contains("if (_errandWalk != null) { _errandWalk.Cleanup(world); _errandWalk = null; }");

        // Door guard checks only _errandWalk.
        bool holdsDoorOk = errandTick.Contains("bool holdsDoor = _errandWalk?.HoldsDoor == true;");

        // Both fast-walk entries check Start() and use the open-stand distance/tolerance constants (caller-level allowBlockedTarget=false, withNavTail=false is verified by Roslyn in W3B-4).
        bool fastStartChecked = errandTick.Contains("if (!_errandWalk.Start(world, player, now))")
            && inv.Contains("internal const float FastChestStandMaxDist = AIBase.ChestReach - 0.35f;")
            && inv.Contains("internal const float FastChestStandTol = 0.30f;");
        string outOfReach = RoslynRules.FindMethod(invTree, "ErrandOutOfReach", "InventorySkill").ToFullString().Replace("\r\n", "\n");

        // B1 (C15 aligned): FastWalk failure routes through ErrandWalkFailed (logging ERRAND-WALK-FAILED + calling ErrandEnd with NoteWalk & fast.End, never ErrandChildFailed).
        int fastBlockIdx = errandTick.IndexOf("if (_errandPhase == \"go\" && _errandWalk != null && _errandWalk.IsFastWalk)", StringComparison.Ordinal);
        string fastBlock = fastBlockIdx > 0 ? errandTick.Substring(fastBlockIdx) : "";
        bool b1Ok = fastBlock.Contains("if (fast.Status == SkillStatus.Failed)")
            && fastBlock.Contains("return ErrandWalkFailed(world, player, where, WalkFailWords.Carry(fast.Walk, fast.Reason, $\"기억한 상자 {where}로 가지 못함: 보이는 상자까지 걷지 못함: \", \"\", $\"기억한 상자 {whereShape}로 가지 못함: 보이는 상자까지 걷지 못함: \", \"\", null, null, ff.Shape, ff.ReasonTarget), fast.End, fast.Stop, fast.StopFacts, unseen);")
            && errandWalkFailed.Contains("AIPlayerSpikeMod.Log($\"ERRAND-WALK-FAILED where={where} unseen={(unseen ? 1 : 0)}")
            && errandWalkFailed.Contains("return ErrandEnd(world, SkillStatus.Failed, NoteWalk(walk), ErrandFailKind.WalkBlocked, end, unseen);")
            && !fastBlock.Contains("ErrandChildFailed(");

        // B2: same-tick open/input flow, out-of-reach arrival failure via ErrandOutOfReach -> ErrandWalkFailed(unseen: false), door-guarded view loss, Cleanup Errand(_move.mode) CloseChest guard.
        bool b2Ok = fastStartChecked
            && fastBlock.Contains("if (view == null && !_errandWalk.HoldsDoor)")
            && fastBlock.Contains("var fastInput = _errandWalk.TickFast(world, player, now, arriveNow: reached);")
            && fastBlock.Contains("if (d > AIBase.ChestReach)")
            && fastBlock.Contains("return ErrandOutOfReach(world, player, where, whereShape, d);")
            && outOfReach.Contains("return ErrandWalkFailed(world, player, where, WalkFailWords.Of(\"\", reachWhy, null, null, \"\", NavFail.None, null, \"\", reachShape), SkillEnd.None, WalkStop.None, null, unseen: false);")
            && cleanup.Contains("if (_move != null && AIInventory.Errand(_move.mode)) AIInventory.CloseChest();");

        // ErrandWalkFailed & ErrandChildFailed stay wired without legacy AIErrandLook.
        bool boundary5aOk = !inv.Contains("private TunnelSkill _lookWalk;")
            && inv.Contains("private BodyInput ErrandWalkFailed(")
            && inv.Contains("private BodyInput ErrandChildFailed(")
            && !inv.Contains("ErrandLookTile")
            && !inv.Contains("ErrandLooks");

        // B3: NavigatorTests compiles and exercises real AIWalkStep through AIFastWalkRunner with arriveNow and withNavTail: false.
        string navProg = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "travel-tests", "navigator", "Program.cs"));
        string navProj = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "travel-tests", "navigator", "NavigatorTests.csproj"));
        bool navRealStepOk = navProj.Contains("AIFastWalk.cs")
            && navProg.Contains("TestFastWalkRunnerDoorHoldAndNoNavTail")
            && navProg.Contains("withNavTail: false")
            && navProg.Contains("arriveNow: inReach");

        Program.Check(legacyHits.Count == 0 && walkSeparated && holdsDoorOk
            && b1Ok && b2Ok && boundary5aOk && navRealStepOk,
            $"W3B-3. Errand single _errandWalk (legacy={legacyHits.Count} walkSep={walkSeparated} holdsDoor={holdsDoorOk} B1={b1Ok} B2={b2Ok} 5a={boundary5aOk} realNavStep={navRealStepOk})");
    }

    // Verifies FastWalk allowBlockedTarget default=false rejects blocked tiles and all production callers (including InventorySkill.ErrandTick) keep allowBlockedTarget=false.
    static void W3b4_FastWalkBlockedTargetContract()
    {
        string fw = File.ReadAllText(Path.Combine(ScriptsRoot, "AIFastWalk.cs")).Replace("\r\n", "\n");
        string tun = File.ReadAllText(Path.Combine(ScriptsRoot, "AITunnelSkill.cs")).Replace("\r\n", "\n");

        bool runnerContract = fw.Contains("if (!allowBlockedTarget && !AITravel.KnownWalkable(target))")
            && !fw.Contains("Finish(") && !fw.Contains("FinishWalkFail(");
        bool factoryDefaultFalse = tun.Contains("public static TunnelSkill FastWalk(int2 target, string what, float tolerance = AIFarDest.OldTolerance, bool allowBlockedTarget = false, bool withNavTail = true)");
        bool startSetsEndNone = tun.Contains("if (!_segWalk.Start(server, player, _target, _what, _fastTol, _allowBlockedTarget, now, out string startFact, out string failReason))")
            && tun.Contains("Status = SkillStatus.Failed;\n                Reason = failReason;\n                End = SkillEnd.None;\n                return false;");

        // Confirm production TunnelSkill.FastWalk callers: InventorySkill.ErrandTick passes allowBlockedTarget: false (withNavTail: false)
        // at both open-stand walk sites, and zero production callers pass allowBlockedTarget: true.
        int generalCalls = 0, errandOpenNoTailCalls = 0, unexpectedBlockedTrue = 0;
        foreach (var file in Directory.GetFiles(ScriptsRoot, "*.cs"))
        {
            string name = Path.GetFileName(file);
            var root = RoslynRules.ParseFullPath(file);
            foreach (var inv in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (!RoslynRules.MatchesCall(inv, "TunnelSkill.FastWalk")) continue;
                bool isBlockedTrue = false, isBlockedFalse = false, isNoTail = false;
                foreach (var arg in inv.ArgumentList.Arguments)
                {
                    if (arg.NameColon?.Name.Identifier.ValueText == "allowBlockedTarget")
                    {
                        string val = RoslynRules.Compact(arg.Expression);
                        if (val == "true") isBlockedTrue = true;
                        else if (val == "false") isBlockedFalse = true;
                    }
                    if (arg.NameColon?.Name.Identifier.ValueText == "withNavTail" && RoslynRules.Compact(arg.Expression) == "false")
                        isNoTail = true;
                }
                if (isBlockedTrue)
                {
                    unexpectedBlockedTrue++;
                }
                else
                {
                    var method = inv.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText ?? "";
                    if (name == "AIInventory.cs" && method == "ErrandTick" && isBlockedFalse && isNoTail) errandOpenNoTailCalls++;
                    else generalCalls++;
                }
            }
        }

        // Confirm both TravelTests D4 and NavigatorTests W3B-3c execute AIFastWalkRunner.Start on the same blocked tile with false vs true.
        string travelProg = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "travel-tests", "Program.cs"));
        string navProg = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "travel-tests", "navigator", "Program.cs"));
        bool travelRunsBoth = travelProg.Contains("allowBlockedTarget:false") && travelProg.Contains("allowBlockedTarget:true")
            && travelProg.Contains("new AIFastWalkRunner()");
        bool navRunsBoth = navProg.Contains("allowBlockedTarget: false") && navProg.Contains("allowBlockedTarget: true")
            && navProg.Contains("new AIFastWalkRunner()");

        Program.Check(runnerContract && factoryDefaultFalse && startSetsEndNone
            && generalCalls >= 11 && errandOpenNoTailCalls == 2 && unexpectedBlockedTrue == 0
            && travelRunsBoth && navRunsBoth,
            $"W3B-4. AIFastWalkRunner allowBlockedTarget contract (runner={runnerContract} defaultFalse={factoryDefaultFalse} endNone={startSetsEndNone} general={generalCalls} errandOpenNoTail={errandOpenNoTailCalls} unexpectedTrue={unexpectedBlockedTrue} travelD4={travelRunsBoth} navReal={navRunsBoth})");
    }

    // Verifies WalkOnly wiring from AIActions into WayJob/PlanWay and FastWalk zero-plan isolation.
    static void W3b8_WalkOnlyWiringAndFastWalkZeroPlan()
    {
        string actions = File.ReadAllText(Path.Combine(ScriptsRoot, "AIActions.cs")).Replace("\r\n", "\n");
        string tun = File.ReadAllText(Path.Combine(ScriptsRoot, "AITunnelSkill.cs")).Replace("\r\n", "\n");
        string fw = File.ReadAllText(Path.Combine(ScriptsRoot, "AIFastWalk.cs")).Replace("\r\n", "\n");
        var tunTree = RoslynRules.Parse("AITunnelSkill.cs");

        bool actionsWired = actions.Contains("[\"dig\"] = new AIAction { Make = c => new TunnelSkill(c.tile, c.digWall, c.digOpenEnough, c.targetLabel)")
            && actions.Contains("WalkOnly = c.digWalkOnly");

        string wayJob = RoslynRules.FindMethod(tunTree, "WayJob", "TunnelSkill").ToFullString();
        string planWay = RoslynRules.FindMethod(tunTree, "PlanWay", "TunnelSkill").ToFullString();
        bool walkOnlyWired = wayJob.Contains("walkOnly: WalkOnly") && planWay.Contains("walkOnly: WalkOnly");

        // Verify Start, Tick, Cleanup and Progress all return early on _fastWalk before any WalkPolicy/Plan call.
        string startBody = RoslynRules.FindMethod(tunTree, "Start", "TunnelSkill").ToFullString();
        int fastStartIdx = startBody.IndexOf("if (_fastWalk)", StringComparison.Ordinal);
        int policyIdx = startBody.IndexOf("AIWayLayer.WalkPolicy(", StringComparison.Ordinal);
        int tryPlanIdx = startBody.IndexOf("TryPlan(", StringComparison.Ordinal);
        bool fastBeforePlan = fastStartIdx > 0 && policyIdx > fastStartIdx && tryPlanIdx > fastStartIdx;

        string tickBody = RoslynRules.FindMethod(tunTree, "Tick", "TunnelSkill").ToFullString();
        bool tickFastFirst = tickBody.IndexOf("if (_fastWalk) return TickFast(server, player, now, false);", StringComparison.Ordinal) > 0
            && tickBody.IndexOf("if (_fastWalk)", StringComparison.Ordinal) < tickBody.IndexOf("NextStep(", StringComparison.Ordinal);

        string cleanupBody = RoslynRules.FindMethod(tunTree, "Cleanup", "TunnelSkill").ToFullString();
        bool cleanupFastFirst = cleanupBody.IndexOf("_segWalk.Stop();", StringComparison.Ordinal) > 0
            && cleanupBody.IndexOf("if (_fastWalk) return;", StringComparison.Ordinal) > 0
            && cleanupBody.IndexOf("if (_fastWalk) return;", StringComparison.Ordinal) < cleanupBody.IndexOf("DropTicket(", StringComparison.Ordinal);

        // AIFastWalk.cs must remain standalone (zero MineSkill / PlaceSkill / AITunnel / AIWayLayer dependencies).
        bool standalone = !fw.Contains("AITunnel") && !fw.Contains("MineSkill") && !fw.Contains("PlaceSkill") && !fw.Contains("AIWayLayer");

        Program.Check(actionsWired && walkOnlyWired && fastBeforePlan && tickFastFirst && cleanupFastFirst && standalone,
            $"W3B-8. WalkOnly wiring (actions={actionsWired} wayJob/planWay={walkOnlyWired}) and FastWalk 0-plan isolation (start={fastBeforePlan} tick={tickFastFirst} cleanup={cleanupFastFirst} standalone={standalone})");
    }

    // Verifies NearStandable and FollowStateMachine state transitions.
    static void W3b5_FollowNearStandableAndStateMachine()
    {
        // NearStandable: blocked host tile (door/water/corner) resolves in ring 1..2 with tie-break toward me, honoring excludeMe.
        var ring1 = new HashSet<(int, int)> { (9, 10), (11, 10), (10, 11) };
        var near1 = AIFollowFar.NearStandable((10, 10), (5, 10), (x, y) => ring1.Contains((x, y)), excludeMe: true);
        var ring2 = new HashSet<(int, int)> { (8, 10), (12, 10) };
        var near2 = AIFollowFar.NearStandable((10, 10), (5, 10), (x, y) => ring2.Contains((x, y)), excludeMe: true);
        var selfOnly = AIFollowFar.NearStandable((10, 10), (10, 10), (x, y) => x == 10 && y == 10, excludeMe: true);
        var selfAllowed = AIFollowFar.NearStandable((10, 10), (10, 10), (x, y) => x == 10 && y == 10, excludeMe: false);
        var selfExcludedPickNeighbor = AIFollowFar.NearStandable((10, 10), (9, 10), (x, y) => (x == 9 && y == 10) || (x == 11 && y == 10), excludeMe: true);
        var noneInRadius = AIFollowFar.NearStandable((10, 10), (0, 0), (x, y) => x == 7 && y == 10, excludeMe: true);
        bool nearOk = near1 == (9, 10)
            && near2 == (8, 10)
            && selfOnly == null
            && selfAllowed == (10, 10)
            && selfExcludedPickNeighbor == (11, 10)
            && noneInRadius == null;

        // Scene 1: AI stationary while host shuttles toward/away -> grace never resets, expires once at 4s.
        var sm1 = new FollowStateMachine();
        sm1.Reset(0f, (0f, 0f));
        sm1.MarkTriedFast();
        sm1.EnterNoWay(0f, (0f, 0f), "걷기 실패: 길 없음", WalkFailWords.Of("", "걷기 실패: 길 없음", null, null));
        int exp1 = 0;
        var hostShuttle = new[] { (10f, 0f), (6f, 0f), (3.5f, 0f), (8f, 0f), (3f, 0f), (9f, 0f), (4f, 0f), (7f, 0f), (3.2f, 0f) };
        for (int i = 1; i <= 8; i++)
        {
            float t = i * 0.5f;
            sm1.NoteProgress(t, (0f, 0f), hostShuttle[i]);
            if (sm1.IsNoWayExpired(t)) { exp1++; break; }
        }
        bool scene1Ok = exp1 == 1 && sm1.InNoWay;

        // Scene 2: 2s no approach -> AI moves 0.6 tiles toward host -> resets to Fast -> re-enters no-way -> 2s not expired -> +2s expires once.
        var sm2 = new FollowStateMachine();
        sm2.Reset(0f, (0f, 0f));
        sm2.EnterNoWay(0f, (0f, 0f), "걷기 실패: 막힘", WalkFailWords.Of("", "걷기 실패: 막힘", null, null));
        // Perpendicular motion (0, 2.0) does not unlock grace.
        bool perpUnlocked = sm2.NoteProgress(1.0f, (0f, 2f), (10f, 0f));
        bool beforeUnlockExp = sm2.IsNoWayExpired(2.0f);
        // Self movement 0.6 tiles toward host unlocks grace and forces Mode = Fast.
        bool selfUnlocked = sm2.NoteProgress(2.25f, (0.6f, 0f), (10f, 0f));
        bool afterUnlockState = !sm2.InNoWay && sm2.Mode == FollowMode.Fast;
        sm2.EnterNoWay(2.5f, (0.6f, 0f), "걷기 실패: 막힘", WalkFailWords.Of("", "걷기 실패: 막힘", null, null));
        bool at2sAfterReenter = sm2.IsNoWayExpired(4.5f);
        bool at4sAfterReenter = sm2.IsNoWayExpired(6.5f);
        bool scene2Ok = !perpUnlocked && !beforeUnlockExp && selfUnlocked && afterUnlockState && !at2sAfterReenter && at4sAfterReenter;

        // Scene 3: Re-check / async Tunnel planning running (Mode == TryTunnel) when 4s elapses -> all-mode check expires at 4s once.
        var sm3 = new FollowStateMachine();
        sm3.Reset(10f, (0f, 0f));
        sm3.EnterNoWay(10f, (0f, 0f), "걷기 실패: 계획 없음", WalkFailWords.Of("", "걷기 실패: 계획 없음", null, null));
        bool recheckAt1 = sm3.ShouldRecheck(11f);
        sm3.Mode = FollowMode.TryTunnel; // simulates Fast -> TryTunnel async plan Start==true
        sm3.MarkTriedTunnel();
        int exp3 = 0;
        for (float t = 11.5f; t <= 14.5f; t += 0.5f)
        {
            sm3.NoteProgress(t, (0f, 0f), (10f, 0f));
            if (sm3.IsNoWayExpired(t)) { exp3++; break; }
        }
        bool scene3Ok = recheckAt1 && sm3.Mode == FollowMode.TryTunnel && exp3 == 1 && !sm3.IsNoWayExpired(13.9f);

        // Scene 4: Early 1-tile approach then blocked; host alone approaches before 30s -> Check30s == FailNoPath.
        var sm4 = new FollowStateMachine();
        sm4.Reset(0f, (0f, 0f));
        bool earlyMove = sm4.NoteProgress(1f, (1f, 0f), (10f, 0f));
        // Host moves closer at 29.5s while AI stays at (1, 0) -> single _approachRefPos rejects host-only motion.
        bool hostOnlyAt29 = sm4.NoteProgress(29.5f, (1f, 0f), (3.5f, 0f));
        var limHold = sm4.Check30s(30.1f, 0f, holding: true);
        var limNoProgress = sm4.Check30s(30.1f, 0f, holding: false);
        // Contrast: self approach within last 4s before 30s -> Check30s == Done.
        var sm4Done = new FollowStateMachine();
        sm4Done.Reset(0f, (0f, 0f));
        sm4Done.NoteProgress(28f, (1f, 0f), (10f, 0f));
        var limDone = sm4Done.Check30s(30.1f, 0f, holding: false);
        bool scene4Ok = earlyMove && !hostOnlyAt29
            && limHold == Limit30Result.Continue
            && limNoProgress == Limit30Result.FailNoPath
            && limDone == Limit30Result.Done;

        // Scene 5: Work progress (wall mined / gap filled) during Tunnel clears grace timer and saved failure while keeping TryTunnel mode.
        var sm5 = new FollowStateMachine();
        sm5.Reset(0f, (0f, 0f));
        sm5.EnterNoWay(0f, (0f, 0f), "걷기 실패: 막힘", WalkFailWords.Of("", "걷기 실패: 막힘", null, null), WalkStop.TripNoGain, new WalkStopFacts { Kind = WalkStop.TripNoGain });
        sm5.Mode = FollowMode.TryTunnel;
        sm5.NoteWorkProgress(2.5f, (0f, 0f));
        bool scene5Ok = !sm5.InNoWay && sm5.Mode == FollowMode.TryTunnel && !sm5.IsNoWayExpired(4.5f)
            && sm5.LastApproachAt == 2.5f && sm5.SavedWalk == null && sm5.SavedStop == WalkStop.None && sm5.SavedStopFacts == null;

        // Scene 6: Sideways step then stationary while host orbits never unlocks grace; multi-tick 0.2x3 genuine approach unlocks and clears saved failure.
        var sm6 = new FollowStateMachine();
        sm6.Reset(0f, (0f, 0f));
        sm6.EnterNoWay(0f, (0f, 0f), "목표 A 막힘", WalkFailWords.Of("", "목표 A 막힘", null, null), WalkStop.TripNoGain, new WalkStopFacts { Kind = WalkStop.TripNoGain });
        bool sideStep = sm6.NoteProgress(0.5f, (0f, 2f), (10f, 0f));
        bool orbit1 = sm6.NoteProgress(1.0f, (0f, 2f), (0f, 10f));
        bool orbit2 = sm6.NoteProgress(2.0f, (0f, 2f), (0f, 6f));
        bool stillBlocked = sm6.InNoWay && sm6.LastApproachAt == 0f && sm6.IsNoWayExpired(4.0f);
        bool step1 = sm6.NoteProgress(4.5f, (0f, 2.2f), (0f, 10f));
        bool step2 = sm6.NoteProgress(5.0f, (0f, 2.4f), (0f, 10f));
        bool step3 = sm6.NoteProgress(5.5f, (0f, 2.6f), (0f, 10f));
        bool clearedAfterUnlock = !sm6.InNoWay && sm6.Mode == FollowMode.Fast && sm6.SavedWalk == null && sm6.SavedStop == WalkStop.None && sm6.SavedStopFacts == null;
        bool scene6Ok = !sideStep && !orbit1 && !orbit2 && stillBlocked && !step1 && !step2 && step3 && clearedAfterUnlock;

        Program.Check(nearOk && scene1Ok && scene2Ok && scene3Ok && scene4Ok && scene5Ok && scene6Ok,
            $"W3B-5. Follow NearStandable & FollowStateMachine (near={nearOk} s1={scene1Ok} s2={scene2Ok} s3={scene3Ok} s4={scene4Ok} s5={scene5Ok} s6={scene6Ok})");
    }

    // Verifies failure memory classification through WayNotes.OfEnd + AIWayMemory.
    static void W3b6_FollowFailureMemoryClassification()
    {
        (WayReason why, bool noWayEnd, bool wayLost, int count) ClassifyAndRecord(AIWayMemory mem, WayMemoryTests.Me me, string key, string reason, SkillEnd end, WalkFailWords walk, WalkStop stop, WalkStopFacts stopFacts, bool isWalkSkill = false)
        {
            var e = new WalkEnd
            {
                RunKey = key,
                ChoiceKey = key,
                Status = WalkEndStatus.Failed,
                End = end,
                Stop = stop,
                StopFacts = stopFacts,
                NavFail = walk != null && walk.Owns(reason) ? walk.NavFail : NavFail.None,
                NoWay = walk != null && walk.Owns(reason) ? walk.NoWay : null,
                Reason = reason,
                FailKey = walk != null ? walk.KeyFor(reason) : reason,
                FailHead = walk != null ? walk.HeadFor(reason) : reason,
                At = (0, 0),
                AtKnown = true
            };
            bool isWalk = (walk != null && walk.Owns(reason)) || isWalkSkill;
            var why = WayNotes.OfEnd(e, isWalk, notWalk: false, blastHeld: false);
            var ev = WayNotes.EndEvidence(e);
            int count = 0;
            if (why != WayReason.None)
            {
                var place = WayNotes.PlaceOfEnd(e, why == WayReason.ActFailed);
                var rec = mem.Note(place, why, WayNotes.Shape(e.FailKey), ev, WayNotes.ActOther, "실패: " + reason, me.Now, me.Unix);
                count = rec?.Count ?? 0;
            }
            bool wayLost = mem.LastByKey(key, r => r.Ev.NoWayEnd, me) != null;
            return (why, ev.NoWayEnd, wayLost, count);
        }

        // Case 1: Host gone / teammate 3s off-screen while grace was active inside state machine -> End=None, Walk=null -> ActFailed, NoWayEnd=false, WayLost=false.
        var smGone = new FollowStateMachine();
        smGone.Reset(0f, (0f, 0f));
        smGone.EnterNoWay(0f, (0f, 0f), "걷기 실패: 길 없음", WalkFailWords.Of("", "걷기 실패: 길 없음", null, null));
        var mem1 = new AIWayMemory(); var me1 = new WayMemoryTests.Me { T = 10f };
        var rGone = ClassifyAndRecord(mem1, me1, "follow:7", "호스트이(가) 없어짐", SkillEnd.None, null, WalkStop.None, null);
        var rOff = ClassifyAndRecord(mem1, me1, "follow:8", "동료이(가) 화면 밖으로 감", SkillEnd.None, null, WalkStop.None, null);
        bool case1Ok = smGone.InNoWay
            && rGone.why == WayReason.ActFailed && !rGone.noWayEnd && !rGone.wayLost
            && rOff.why == WayReason.ActFailed && !rOff.noWayEnd && !rOff.wayLost;

        // Case 2: Pure non-walk failure (e.g. pickaxe short: End=None, Walk=null, Stop=None) -> ActFailed, NoWayEnd=false, WayLost=false.
        var mem2 = new AIWayMemory(); var me2 = new WayMemoryTests.Me { T = 20f };
        var rNonWalk = ClassifyAndRecord(mem2, me2, "follow:7", "걷기 실패: 곡괭이가 약함", SkillEnd.None, null, WalkStop.None, null);
        bool case2Ok = rNonWalk.why == WayReason.ActFailed && !rNonWalk.noWayEnd && !rNonWalk.wayLost;

        // Case 3a: NoPath expiration with carried child WalkFailWords -> Walk.Owns(reason)==true, why==Failed, NoWayEnd==true, WayLost==true, count==1.
        var nw = new NoWayFacts { Start = (0, 0), Goal = (8, 0), Closest = (2, 0) };
        nw.Blocks.Add((NoWayBlock.Water, "", "보이는 물", new List<(int, int)> { (3, 0) }));
        var childWalk = WalkFailWords.Of("", nw.Reason("길 없음"), nw.KeyWords, nw.VisibleHead, " (길찾기 mod-astar)", NavFail.NoWay, nw);
        var carried = WalkFailWords.Carry(childWalk, childWalk.Reason, "걷기 실패: ");
        var smChild = new FollowStateMachine();
        smChild.Reset(0f, (0f, 0f));
        smChild.MarkTriedFast();
        smChild.MarkTriedTunnel();
        smChild.EnterNoWay(0f, (0f, 0f), carried.Reason, carried);
        string childFinalReason = smChild.FormatNoWayReason(smChild.SavedWalk.Reason);
        var mem3a = new AIWayMemory(); var me3a = new WayMemoryTests.Me { T = 30f };
        var rChildExp = ClassifyAndRecord(mem3a, me3a, "follow:7", childFinalReason, SkillEnd.NoPath, smChild.SavedWalk, smChild.SavedStop, smChild.SavedStopFacts);

        // Case 3b: NoPath expiration without child (WalkFailWords.Of) -> Walk.Owns(reason)==true, why==Failed, NoWayEnd==true, WayLost==true, count==1.
        var smNoChild = new FollowStateMachine();
        smNoChild.Reset(0f, (0f, 0f));
        smNoChild.MarkTriedFast();
        string noChildBase = AIFollowFar.StoodText("Luminous", 5, 5, 10.2f);
        smNoChild.EnterNoWay(0f, (0f, 0f), noChildBase, WalkFailWords.Of("", noChildBase, null, null));
        string noChildFinalReason = smNoChild.FormatNoWayReason(smNoChild.SavedWalk.Reason);
        var mem3b = new AIWayMemory(); var me3b = new WayMemoryTests.Me { T = 40f };
        var rNoChildExp = ClassifyAndRecord(mem3b, me3b, "follow:7", noChildFinalReason, SkillEnd.NoPath, smNoChild.SavedWalk, smNoChild.SavedStop, smNoChild.SavedStopFacts);

        // Contrast check: prepending text before Walk.Reason breaks Walk.Owns and degrades classification to ActFailed.
        string brokenPrefix = "열린 길 시도 후: " + noChildBase;
        var memBroken = new AIWayMemory(); var meBroken = new WayMemoryTests.Me { T = 41f };
        var rBroken = ClassifyAndRecord(memBroken, meBroken, "follow:7", brokenPrefix, SkillEnd.NoPath, smNoChild.SavedWalk, WalkStop.None, null);

        bool case3Ok = smChild.SavedWalk.Owns(childFinalReason)
            && rChildExp.why == WayReason.Failed && rChildExp.noWayEnd && rChildExp.wayLost && rChildExp.count == 1
            && smNoChild.SavedWalk.Owns(noChildFinalReason)
            && rNoChildExp.why == WayReason.Failed && rNoChildExp.noWayEnd && rNoChildExp.wayLost && rNoChildExp.count == 1
            && !smNoChild.SavedWalk.Owns(brokenPrefix) && rBroken.why == WayReason.ActFailed;

        // Case 4: Tunnel TripStop (Stop != None, StopFacts != null) preserved through grace to expiration.
        var stopFacts = new WalkStopFacts { Kind = WalkStop.TripNoGain };
        var smTrip = new FollowStateMachine();
        smTrip.Reset(0f, (0f, 0f));
        smTrip.MarkTriedFast();
        smTrip.MarkTriedTunnel();
        string tripReason = "걷기 실패: 먼 길 멈춤";
        smTrip.EnterNoWay(0f, (0f, 0f), tripReason, WalkFailWords.Of("", tripReason, null, null), WalkStop.TripNoGain, stopFacts);
        string tripFinalReason = smTrip.FormatNoWayReason(smTrip.SavedWalk.Reason);
        var mem4 = new AIWayMemory(); var me4 = new WayMemoryTests.Me { T = 50f };
        var rTrip = ClassifyAndRecord(mem4, me4, "follow:7", tripFinalReason, SkillEnd.NoPath, smTrip.SavedWalk, smTrip.SavedStop, smTrip.SavedStopFacts);
        bool case4Ok = smTrip.SavedStop == WalkStop.TripNoGain
            && ReferenceEquals(smTrip.SavedStopFacts, stopFacts)
            && smTrip.SavedWalk.Owns(tripFinalReason)
            && rTrip.why == WayReason.Failed && rTrip.noWayEnd && rTrip.wayLost && rTrip.count == 1;

        Program.Check(case1Ok && case2Ok && case3Ok && case4Ok,
            $"W3B-6. Follow failure memory classification (gone/off={case1Ok} nonWalk={case2Ok} noPath/owns={case3Ok} tripStop={case4Ok})");
    }

    // Verifies FollowSkill structural guards, AttemptedNote combinations, 4s vs 30s formatting, R9 diagnosis cache reset, and candidate wording.
    static void W3b7_FollowSkillStructureAndWording()
    {
        var agTree = RoslynRules.Parse("AIAgents.cs");
        var followClass = agTree.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "FollowSkill");
        string followText = followClass.ToFullString().Replace("\r\n", "\n");

        bool isWalkFalse = followText.Contains("public override bool IsWalkSkill => false;");
        bool holdsDoor = followText.Contains("public override bool HoldsDoor => _child != null && _child.HoldsDoor;");
        bool holdingFill = followText.Contains("private bool Holding => HoldsDoor || (_child != null && _child.FillPendingDug);");
        bool openNotEnough = followText.Contains("new TunnelSkill(target, targetIsWall: false, openIsEnough: false, _name)");
        bool noCombatOpenWay = !followText.Contains("HasCombatOpenWay");
        bool noForceAvoidExplosive = !followText.Contains("AvoidExplosive");
        bool noExplosiveWired = followText.Contains("NoExplosive = AIBrain.GatherScriptGoal");
        bool noCarryNull = !followText.Contains("WalkFailWords.Carry(null");
        bool obsDedup = followText.Contains("_obsFrame");
        bool workProgress = followText.Contains("NoteWorkProgress(") && followText.Contains("WallsMined");
        bool noExactOpen = !followText.Contains("exactOpen");
        bool recheckSkip = followText.Contains("_recheckBlockedAim");

        string walkStep = File.ReadAllText(Path.Combine(ScriptsRoot, "AIWalkStep.cs"));
        bool diagResetOk = walkStep.Contains("_noWayReach = null;") && walkStep.Contains("_noWayEst = -1;");

        // AttemptedNote 4 combinations and 4s vs 30s limit wording.
        var sm00 = new FollowStateMachine(); sm00.Reset(0f, (0f, 0f));
        var sm10 = new FollowStateMachine(); sm10.Reset(0f, (0f, 0f)); sm10.MarkTriedFast();
        var sm01 = new FollowStateMachine(); sm01.Reset(0f, (0f, 0f)); sm01.MarkTriedTunnel();
        var sm11 = new FollowStateMachine(); sm11.Reset(0f, (0f, 0f)); sm11.MarkTriedFast(); sm11.MarkTriedTunnel();
        string r10 = sm10.FormatNoWayReason("걷기 실패: 막힘", is30sLimit: false);
        string r11Limit30 = sm11.FormatNoWayReason("걷기 실패: 막힘", is30sLimit: true);
        bool notesOk = sm00.AttemptedNote() == ""
            && sm10.AttemptedNote() == "열린 길 시도 후" && !r10.Contains("파기") && r10.Contains("4초간 다가가지 못함")
            && sm01.AttemptedNote() == "벽 파기·물 메우기 시도 후"
            && sm11.AttemptedNote() == "열린 길·벽 파기·물 메우기 시도 후"
            && r11Limit30.StartsWith("걷기 실패: 막힘", StringComparison.Ordinal)
            && r11Limit30.Contains("열린 길·벽 파기·물 메우기 시도 후")
            && r11Limit30.Contains("30초 동안 다가가지 못함")
            && !r11Limit30.Contains("4초간 다가가지 못함");

        // Follow description wording check on AIFollowFar.Desc.
        string farDesc = AIFollowFar.Desc("Luminous", 20, 10, 15f, "동", true, 0f);
        const string expectedClause = "열린 길로 먼저 가고, 막히면 평소 규칙대로 벽 파기·좁은 물 메우기를 시도한 뒤 4초간 다가가지 못하면 길 막힘으로 보고.";
        bool wordingOk = farDesc.Contains(expectedClause);

        Program.Check(isWalkFalse && holdsDoor && holdingFill && openNotEnough
            && noCombatOpenWay && noForceAvoidExplosive && noExplosiveWired && noCarryNull && obsDedup && workProgress
            && noExactOpen && recheckSkip && diagResetOk && notesOk && wordingOk,
            $"W3B-7. FollowSkill guards (isWalkFalse={isWalkFalse} holdsDoor={holdsDoor} holdingFillDug={holdingFill} openIsEnoughFalse={openNotEnough} noCombatOpen={noCombatOpenWay} noForceAvoidExp={noForceAvoidExplosive} noExp={noExplosiveWired} noCarryNull={noCarryNull} obsDedup={obsDedup} workProg={workProgress} noExactOpen={noExactOpen} recheckSkip={recheckSkip} diagReset={diagResetOk}) notes={notesOk} wording={wordingOk}");
    }
}
