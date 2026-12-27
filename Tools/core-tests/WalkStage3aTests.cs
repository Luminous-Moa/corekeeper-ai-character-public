using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class WalkStage3aTests
{
    public static void Run()
    {
        CanArriveRules();
        HardTimeoutRules();
        BaseDigOutcomeRules();
        EndEvidenceRules();
        SrcCutCarryRules();
        StructuralNoLegacyCode();
        StructuralStepCallSites();
        BaseDigNoNextAndBypassWiring();
        K5FailPropagationAndTakeMemory();
        K3SixtySecondStallPolicyWiring();
        StuckRealProgressResetRules();
        BodyStuckDetourAndCapRules();
        ImmobileEnemyRulesAndWiring();
        RecentStuckEdgeInheritanceRules();
    }

    static void CanArriveRules()
    {
        bool ok = !AIWalkStepRules.CanArrive(false, false, false)
            && !AIWalkStepRules.CanArrive(false, false, true)
            && !AIWalkStepRules.CanArrive(false, true, false)
            && !AIWalkStepRules.CanArrive(false, true, true)
            && AIWalkStepRules.CanArrive(true, false, false)
            && AIWalkStepRules.CanArrive(true, false, true)
            && !AIWalkStepRules.CanArrive(true, true, false)
            && AIWalkStepRules.CanArrive(true, true, true);
        Program.Check(ok, "W3A-1. CanArrive allows arrival when reached unless holding a door without bypass");
    }

    static void HardTimeoutRules()
    {
        var def = StallPolicy.Default;
        var p60 = StallPolicy.HardSeconds(60f);
        var pCustom = StallPolicy.HardSeconds(15f, "커스텀 제한");
        var pZero = StallPolicy.HardSeconds(0f);
        var pNeg = StallPolicy.HardSeconds(-10f);

        bool ok = !def.HasHardTimeout
            && !AIWalkStepRules.HardTimeoutReached(in def, 999f)
            && p60.HasHardTimeout
            && p60.TimeoutReason == "60초 안에 못 감"
            && !AIWalkStepRules.HardTimeoutReached(in p60, 0f)
            && !AIWalkStepRules.HardTimeoutReached(in p60, 60.0f)
            && AIWalkStepRules.HardTimeoutReached(in p60, 60.01f)
            && AIWalkStepRules.HardTimeoutReached(in p60, 60.1f)
            && pCustom.HasHardTimeout
            && pCustom.TimeoutReason == "커스텀 제한"
            && !AIWalkStepRules.HardTimeoutReached(in pCustom, 15.0f)
            && AIWalkStepRules.HardTimeoutReached(in pCustom, 15.1f)
            && !pZero.HasHardTimeout && !AIWalkStepRules.HardTimeoutReached(in pZero, 100f)
            && !pNeg.HasHardTimeout && !AIWalkStepRules.HardTimeoutReached(in pNeg, 100f);
        Program.Check(ok, "W3A-2. HardTimeoutReached triggers strictly past HardTimeoutSeconds with formatted default reason");
    }

    static void BaseDigOutcomeRules()
    {
        // Branch 1: 0 dug + walk fail -> Failed + CarryWalk (regardless of jobEnd)
        var r1a = AIWalkStepRules.BaseDigOutcome(0, true, BaseDigJobEnd.StillOpen, "지금 캘 칸 없음", "설 칸까지 못 감: 길 없음");
        var r1b = AIWalkStepRules.BaseDigOutcome(0, true, BaseDigJobEnd.StoppedOther, "중단", "설 칸까지 못 감: 60초 안에 못 감");
        // Branch 2: 0 dug + no walk fail + StoppedSkipped -> Failed, no CarryWalk
        var r2 = AIWalkStepRules.BaseDigOutcome(0, false, BaseDigJobEnd.StoppedSkipped, "일감 끝", "");
        // Branch 3: 0 dug + no walk fail + DoneOrSeal -> Done (already open)
        var r3 = AIWalkStepRules.BaseDigOutcome(0, false, BaseDigJobEnd.DoneOrSeal, "일감 끝", "");
        // Branch 4: 0 dug + no walk fail + StillOpen -> Done (waitingOnly distinguishes hold/occupied wait)
        var r4a = AIWalkStepRules.BaseDigOutcome(0, false, BaseDigJobEnd.StillOpen, "지금 캘 칸 없음", "");
        var r4b = AIWalkStepRules.BaseDigOutcome(0, false, BaseDigJobEnd.StillOpen, "지금 캘 칸 없음", "", waitingOnly: false);
        var r4c = AIWalkStepRules.BaseDigOutcome(0, false, BaseDigJobEnd.StillOpen, "곡괭이 부족", "");
        // Branch 4b: 0 dug + no walk fail + StoppedOther -> Done with preserved nextWhy
        var r4d = AIWalkStepRules.BaseDigOutcome(0, false, BaseDigJobEnd.StoppedOther, "호스트 중단", "");
        var r4e = AIWalkStepRules.BaseDigOutcome(0, false, BaseDigJobEnd.StoppedOther, "지금 캘 칸 없음", "");
        // Branch 5: >0 dug + walk fail -> Done with dug count and remaining blocked reason
        var r5 = AIWalkStepRules.BaseDigOutcome(2, true, BaseDigJobEnd.StillOpen, "지금 캘 칸 없음", "설 칸까지 못 감: 길 없음");
        // Branch 6: >0 dug + no walk fail -> Done with existing wording (waitingOnly on StillOpen)
        var r6a = AIWalkStepRules.BaseDigOutcome(3, false, BaseDigJobEnd.StillOpen, "한 차례 3칸 캠", "");
        var r6b = AIWalkStepRules.BaseDigOutcome(1, false, BaseDigJobEnd.StillOpen, "지금 캘 칸 없음", "");
        var r6c = AIWalkStepRules.BaseDigOutcome(1, false, BaseDigJobEnd.StillOpen, "지금 캘 칸 없음", "", waitingOnly: false);
        var r6d = AIWalkStepRules.BaseDigOutcome(1, false, BaseDigJobEnd.StoppedOther, "일감 중단", "");

        bool ok = r1a.Failed && r1a.CarryWalk && r1a.Reason == "설 칸까지 못 감: 길 없음"
            && r1b.Failed && r1b.CarryWalk && r1b.Reason == "설 칸까지 못 감: 60초 안에 못 감"
            && r2.Failed && !r2.CarryWalk && r2.Reason == "캐지 못하고 일감 중단(전부 보호·건너뜀)"
            && !r3.Failed && !r3.CarryWalk && r3.Reason == "일감 끝(이미 열려 완료)"
            && !r4a.Failed && !r4a.CarryWalk && r4a.Reason == "지금 캘 칸 없음(보류·대기 중)"
            && !r4b.Failed && !r4b.CarryWalk && r4b.Reason == "지금 캘 칸 없음"
            && !r4c.Failed && !r4c.CarryWalk && r4c.Reason == "곡괭이 부족"
            && !r4d.Failed && !r4d.CarryWalk && r4d.Reason == "호스트 중단"
            && !r4e.Failed && !r4e.CarryWalk && r4e.Reason == "지금 캘 칸 없음"
            && !r5.Failed && !r5.CarryWalk && r5.Reason == "2칸 캠 · 나머지 막힘(설 칸까지 못 감: 길 없음)"
            && !r6a.Failed && !r6a.CarryWalk && r6a.Reason == "한 차례 3칸 캠"
            && !r6b.Failed && !r6b.CarryWalk && r6b.Reason == "지금 캘 칸 없음(보류·대기 중)"
            && !r6c.Failed && !r6c.CarryWalk && r6c.Reason == "지금 캘 칸 없음"
            && !r6d.Failed && !r6d.CarryWalk && r6d.Reason == "일감 중단";
        Program.Check(ok, "W3A-3. BaseDigOutcome covers all 6 branches, StoppedOther, and waitingOnly without overlap");
    }

    static void EndEvidenceRules()
    {
        var evDoor = WayNotes.EndEvidence(new WalkEnd { End = SkillEnd.None, Stop = WalkStop.None, NavFail = NavFail.DoorStep, FailHead = "문 막힘" });
        var evNoWay = WayNotes.EndEvidence(new WalkEnd { End = SkillEnd.None, Stop = WalkStop.None, NavFail = NavFail.NoWay });
        var evSearch = WayNotes.EndEvidence(new WalkEnd { End = SkillEnd.None, Stop = WalkStop.None, NavFail = NavFail.SearchNone });
        var evTripDoorNone = WayNotes.EndEvidence(new WalkEnd { End = SkillEnd.None, Stop = WalkStop.TripNoGain, NavFail = NavFail.DoorStep });
        var evTripDoorNoPath = WayNotes.EndEvidence(new WalkEnd { End = SkillEnd.NoPath, Stop = WalkStop.TripNoGain, NavFail = NavFail.DoorStep });
        var evTimeout = WayNotes.EndEvidence(new WalkEnd { End = SkillEnd.Timeout, Stop = WalkStop.None, NavFail = NavFail.None });
        var evNone = WayNotes.EndEvidence(new WalkEnd { End = SkillEnd.None, Stop = WalkStop.None, NavFail = NavFail.None });

        bool ok = evDoor.NoWayEnd && evDoor.Blocks == "문 막힘"
            && evNoWay.NoWayEnd
            && evSearch.NoWayEnd
            && !evTripDoorNone.NoWayEnd
            && evTripDoorNoPath.NoWayEnd
            && evTimeout.NoWayEnd
            && !evNone.NoWayEnd;
        Program.Check(ok, "W3A-4. WayNotes.EndEvidence marks NavFail with Stop==None and Timeout as NoWayEnd while blocking Trip+DoorStep+End=None pollution");
    }

    sealed class WalkKid : SrcCut.AISkill { public override bool IsWalkSkill => true; }
    sealed class ActKid : SrcCut.AISkill { }
    sealed class ParentSkill : SrcCut.AISkill { }

    static void SrcCutCarryRules()
    {
        Program.Check(SrcCut.AISkill.Missing == null, "W3A-5. SrcCut found AISkill.Carry / CarryStop: " + (SrcCut.AISkill.Missing ?? "ok"));
        if (SrcCut.AISkill.Missing != null) return;

        var nw = new NoWayFacts { Start = (0, 0), Goal = (4, 0) };
        var walkWords = WalkFailWords.Of("걷기: ", "길 없음(벽)", "길 없음[벽]", "길 없음(벽)", "", NavFail.NoWay, nw);
        var facts = new WalkStopFacts { Kind = WalkStop.TripDrift, Best = 8 };

        var wKid = new WalkKid { Reason = walkWords.Reason, Walk = walkWords, End = SkillEnd.NoPath, Stop = WalkStop.TripDrift, StopFacts = facts };
        var p1 = new ParentSkill();
        string r1 = p1.Carry(wKid, "부모: ");
        bool c1 = p1.End == SkillEnd.NoPath && p1.Stop == WalkStop.TripDrift && p1.StopFacts == facts
            && p1.Walk != null && p1.Walk.Owns(r1) && p1.Walk.NavFail == NavFail.NoWay && p1.Walk.NoWay == nw;

        var aKid = new ActKid { Reason = "놓을 수 없음", End = SkillEnd.None };
        var p2 = new ParentSkill { Walk = walkWords, End = SkillEnd.NoPath, Stop = WalkStop.TripNoGain, StopFacts = facts };
        string r2 = p2.Carry(aKid, "배치: ");
        bool c2 = r2 == "배치: 놓을 수 없음" && p2.Walk == null && p2.End == SkillEnd.None && p2.Stop == WalkStop.None && p2.StopFacts == null;

        var aWalkKid = new ActKid { Reason = walkWords.Reason, Walk = walkWords, End = SkillEnd.Timeout };
        var p3 = new ParentSkill();
        string r3 = p3.Carry(aWalkKid, "상자: ");
        bool c3 = p3.End == SkillEnd.Timeout && p3.Walk != null && p3.Walk.Owns(r3) && p3.Walk.NavFail == NavFail.NoWay;

        var aStaleKid = new ActKid { Reason = "빈 칸 없음", Walk = walkWords, End = SkillEnd.None };
        var p4 = new ParentSkill { Walk = walkWords, End = SkillEnd.NoPath };
        string r4 = p4.Carry(aStaleKid, "심부름: ");
        bool c4 = r4 == "심부름: 빈 칸 없음" && p4.Walk == null && p4.End == SkillEnd.None;

        var p5 = new ParentSkill { Walk = walkWords, End = SkillEnd.Timeout, Stop = WalkStop.TripNoGain, StopFacts = facts };
        string r5 = p5.Carry(null, "취소: ", " 끝");
        bool c5 = r5 == "취소:  끝" && p5.Walk == null && p5.End == SkillEnd.None && p5.Stop == WalkStop.None && p5.StopFacts == null;

        // N6: WalkSkill child (Tunnel) failing with non-walk cause (Walk==null, End==None) stays non-walk in parent.
        var wNonWalkKid = new WalkKid { Reason = "도구 부족: 곡괭이 없음", Walk = null, End = SkillEnd.None, Stop = WalkStop.None };
        var p6 = new ParentSkill { Walk = walkWords, End = SkillEnd.NoPath, Stop = WalkStop.TripDrift, StopFacts = facts };
        string r6 = p6.Carry(wNonWalkKid, "상자: ");
        bool c6 = r6 == "상자: 도구 부족: 곡괭이 없음" && p6.Walk == null && p6.End == SkillEnd.None && p6.Stop == WalkStop.None && p6.StopFacts == null;

        // N6: Non-walk child carrying stale NoPath + Trip clears parent Walk/NoPath/Trip; Down is preserved.
        var staleActKid = new ActKid { Reason = "재료 부족", End = SkillEnd.NoPath, Stop = WalkStop.TripNoGain, StopFacts = facts };
        var p7 = new ParentSkill { Walk = walkWords, End = SkillEnd.Timeout, Stop = WalkStop.TripDrift, StopFacts = facts };
        p7.Carry(staleActKid, "실패: ");
        bool c7 = p7.Walk == null && p7.End == SkillEnd.None && p7.Stop == WalkStop.None && p7.StopFacts == null;

        var downKid = new ActKid { Reason = "쓰러짐", End = SkillEnd.Down };
        var p8 = new ParentSkill { Walk = walkWords, End = SkillEnd.NoPath };
        p8.Carry(downKid, "중단: ");
        bool c8 = p8.Walk == null && p8.End == SkillEnd.Down && p8.Stop == WalkStop.None;

        Program.Check(c1 && c2 && c3 && c4 && c5 && c6 && c7 && c8,
            $"W3A-5. SrcCut AISkill.Carry preserves real walk End/Walk and clears stale walk evidence on non-walk/null/Tunnel-nonwalk (c1..c8={c1}/{c2}/{c3}/{c4}/{c5}/{c6}/{c7}/{c8})");
    }

    static string ScriptsRoot => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");

    static void StructuralNoLegacyCode()
    {
        var forbiddenIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "AINavigator", "CreateHelper", "LastAStarCapped", "NavDoorStep"
        };
        var hits = new List<string>();
        bool navFileExists = File.Exists(Path.Combine(ScriptsRoot, "AINavigator.cs"));
        if (navFileExists) hits.Add("AINavigator.cs still exists");

        foreach (var file in Directory.GetFiles(ScriptsRoot, "*.cs", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(ScriptsRoot, file).Replace('\\', '/');
            var root = RoslynRules.ParseFullPath(file);
            foreach (var tok in root.DescendantTokens())
            {
                if (tok.IsKind(SyntaxKind.IdentifierToken) && forbiddenIds.Contains(tok.ValueText))
                    hits.Add($"{rel}:{tok.GetLocation().GetLineSpan().StartLinePosition.Line + 1} id={tok.ValueText}");
                else if (tok.IsKind(SyntaxKind.StringLiteralToken) && tok.ValueText.Contains("game-bfs", StringComparison.Ordinal))
                    hits.Add($"{rel}:{tok.GetLocation().GetLineSpan().StartLinePosition.Line + 1} str=game-bfs");
            }
        }
        Program.Check(hits.Count == 0,
            "W3A-6. Zero legacy AINavigator/CreateHelper/LastAStarCapped/game-bfs/NavDoorStep in executable Scripts code: " + string.Join("; ", hits));
    }

    static void StructuralStepCallSites()
    {
        var stepCalls = new List<(string file, string cls, string method, InvocationExpressionSyntax inv, MethodDeclarationSyntax decl)>();
        foreach (var file in Directory.GetFiles(ScriptsRoot, "*.cs"))
        {
            string name = Path.GetFileName(file);
            var root = RoslynRules.ParseFullPath(file);
            foreach (var inv in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (!RoslynRules.MatchesCall(inv, "_walk.Step") && !RoslynRules.MatchesCall(inv, "_fWalk.Step") && !RoslynRules.MatchesCall(inv, "_gWalk.Step")) continue;
                var decl = inv.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                var cls = inv.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
                stepCalls.Add((name, cls?.Identifier.ValueText ?? "", decl?.Identifier.ValueText ?? "", inv, decl));
            }
        }

        // 1. Every Step call site returns the out BodyInput on Moving (never replaced with Idle or .move-only copy)
        var moveOnlyBad = new List<string>();
        var returnBad = new List<string>();
        foreach (var c in stepCalls)
        {
            var args = c.inv.ArgumentList.Arguments;
            if (args.Count < 4) { moveOnlyBad.Add($"{c.file}:{c.cls}.{c.method} missing out arg"); continue; }
            string outName = null;
            var outExpr = args[3].Expression;
            if (outExpr is DeclarationExpressionSyntax de && de.Designation is SingleVariableDesignationSyntax sv) outName = sv.Identifier.ValueText;
            else if (outExpr is IdentifierNameSyntax id) outName = id.Identifier.ValueText;
            if (string.IsNullOrEmpty(outName) || c.decl == null) continue;

            // Verify the method actually returns `outName` (or copies all 4 door fields in AIFarm.Skills.cs, or wraps full input in AIFastWalk.cs).
            if (c.file == "AIFarm.Skills.cs")
            {
                string compact = RoslynRules.Compact(c.decl);
                bool copiesAll = compact.Contains("Move=bi.move") && compact.Contains("Face=bi.face")
                    && compact.Contains("UsePress=bi.usePress") && compact.Contains("Nudge=bi.nudge");
                if (!copiesAll) returnBad.Add("AIFarm.Skills.cs missing full 4-field door forward");
            }
            else if (c.file == "AIFastWalk.cs")
            {
                string compact = RoslynRules.Compact(c.decl);
                bool wrapsInput = compact.Contains($"returnnewFastWalkStepResult(WalkStatus.Moving,{outName});")
                    && !compact.Contains("==WalkStatus.Moving)returnBodyInput.Idle;");
                if (!wrapsInput) returnBad.Add($"AIFastWalk.cs:{c.cls}.{c.method} does not return FastWalkStepResult(Moving, {outName})");
            }
            else
            {
                bool isOutParam = c.decl.ParameterList.Parameters.Any(p =>
                    p.Identifier.ValueText == outName && p.Modifiers.Any(m => m.IsKind(SyntaxKind.OutKeyword)));
                bool returnsOut = isOutParam || c.decl.DescendantNodes().OfType<ReturnStatementSyntax>()
                    .Any(r => r.Expression != null && RoslynRules.Compact(r.Expression) == outName);
                if (!returnsOut)
                    returnBad.Add($"{c.file}:{c.cls}.{c.method} never returns {outName}");
                if (isOutParam && c.file == "AITravel.cs")
                {
                    string navStep = RoslynRules.Compact(RoslynRules.FindMethod(RoslynRules.Parse("AITravel.cs"), "NavStep", "TravelSkill"));
                    if (!navStep.Contains("if(r==WalkStatus.Moving)returninput;"))
                        returnBad.Add("AITravel.cs:TravelSkill.NavStep does not return input on Moving");
                }
                // Also detect explicit `if (<status> == WalkStatus.Moving) return BodyInput.Idle;`
                string compact = RoslynRules.Compact(c.decl);
                if (compact.Contains("==WalkStatus.Moving)returnBodyInput.Idle;"))
                    returnBad.Add($"{c.file}:{c.cls}.{c.method} overwrites Moving with BodyInput.Idle");
            }

            // Check any `<outName>.move` used to build/assign a BodyInput (except Flee after InDoorStep early return)
            var badMoveUses = c.decl.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                .Where(ma => ma.Name.Identifier.ValueText == "move" && RoslynRules.Compact(ma.Expression) == outName)
                .Where(ma =>
                {
                    if (ma.Ancestors().OfType<ObjectCreationExpressionSyntax>().Any(oc => oc.Type.ToString().Contains("BodyInput"))) return true;
                    if (ma.Ancestors().OfType<AssignmentExpressionSyntax>().Any(a => RoslynRules.Compact(a.Left).EndsWith(".move", StringComparison.Ordinal))) return true;
                    if (ma.Ancestors().OfType<VariableDeclaratorSyntax>().Any()) return true;
                    return false;
                })
                .ToList();
            if (badMoveUses.Count == 0) continue;

            if (c.file == "AICombatScriptSkill.Flee.cs")
            {
                string compact = RoslynRules.Compact(c.decl);
                if (!compact.Contains("if(ns==WalkStatus.Moving&&_fWalk.InDoorStep)") || !compact.Contains("returnwalkIn;"))
                    moveOnlyBad.Add("AICombatScriptSkill.Flee.cs missing InDoorStep direct return before walkIn.move");
            }
            else if (c.file == "AIFarm.Skills.cs")
            {
                string compact = RoslynRules.Compact(c.decl);
                bool copiesAll = compact.Contains("Move=bi.move") && compact.Contains("Face=bi.face")
                    && compact.Contains("UsePress=bi.usePress") && compact.Contains("Nudge=bi.nudge");
                if (!copiesAll) moveOnlyBad.Add("AIFarm.Skills.cs does not forward full door input (Move/Face/UsePress/Nudge)");
            }
            else
            {
                moveOnlyBad.Add($"{c.file}:{c.cls}.{c.method} rebuilds BodyInput from {outName}.move");
            }
        }

        // 1b. Every _segWalk.Step call site forwards result.Input directly on Moving (never replaced with Idle or .move-only copy).
        var segStepCalls = new List<(string file, string cls, string method, InvocationExpressionSyntax inv, MethodDeclarationSyntax decl)>();
        foreach (var file in Directory.GetFiles(ScriptsRoot, "*.cs"))
        {
            string name = Path.GetFileName(file);
            var root = RoslynRules.ParseFullPath(file);
            foreach (var inv in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (!RoslynRules.MatchesCall(inv, "_segWalk.Step")) continue;
                var decl = inv.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                var cls = inv.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
                segStepCalls.Add((name, cls?.Identifier.ValueText ?? "", decl?.Identifier.ValueText ?? "", inv, decl));
            }
        }
        if (segStepCalls.Count < 2) returnBad.Add($"expected >=2 _segWalk.Step sites, found {segStepCalls.Count}");
        foreach (var sc in segStepCalls)
        {
            if (sc.decl == null) continue;
            string resVar = null;
            if (sc.inv.Parent is EqualsValueClauseSyntax evc && evc.Parent is VariableDeclaratorSyntax vds)
                resVar = vds.Identifier.ValueText;
            else if (sc.inv.Parent is AssignmentExpressionSyntax aes && aes.Left is IdentifierNameSyntax id)
                resVar = id.Identifier.ValueText;
            if (string.IsNullOrEmpty(resVar)) { returnBad.Add($"{sc.file}:{sc.cls}.{sc.method} _segWalk.Step result not captured"); continue; }
            bool returnsResInput = sc.decl.DescendantNodes().OfType<ReturnStatementSyntax>()
                .Any(r => r.Expression != null && RoslynRules.Compact(r.Expression) == $"{resVar}.Input");
            if (!returnsResInput) returnBad.Add($"{sc.file}:{sc.cls}.{sc.method} never returns {resVar}.Input");
            string compact = RoslynRules.Compact(sc.decl);
            if (compact.Contains($"{resVar}.Status==WalkStatus.Moving)returnBodyInput.Idle;"))
                returnBad.Add($"{sc.file}:{sc.cls}.{sc.method} overwrites _segWalk Moving with BodyInput.Idle");
            bool rebuildsMove = sc.decl.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                .Any(ma => ma.Name.Identifier.ValueText == "move" && RoslynRules.Compact(ma.Expression) == $"{resVar}.Input");
            if (rebuildsMove) moveOnlyBad.Add($"{sc.file}:{sc.cls}.{sc.method} rebuilds BodyInput from {resVar}.Input.move");
        }

        // 2. All 14 work-arrival classes pass non-constant arriveNow: (not constant false or true);
        // only PickupSkill's dedicated HoldsDoor finish block may pass arriveNow: true.
        var workArrivalClasses = new[]
        {
            ("AIBase.cs", "StoreSkill"),
            ("AIBase.cs", "TakeSkill"),
            ("AICraft.cs", "CraftSkill"),
            ("AICook.cs", "CookSkill"),
            ("AISmelt.cs", "SmeltSkill"),
            ("AIBed.cs", "SleepSkill"),
            ("AIInventory.cs", "InventorySkill"),
            ("AIBaseTidyRun.cs", "BaseMoveSkill"),
            ("AIBaseWidenRun.cs", "BaseDigSkill"),
            ("AIFarmGroundFixRun.cs", "GroundFixSkill"),
            ("AIBreakSkills.cs", "RootSkill"),
            ("AIBreakSkills.cs", "BreakSkill"),
            ("AIPlace.cs", "PlaceSkill"),
            ("AIFarm.Skills.cs", "FarmSkill"),
        };
        var arriveBad = new List<string>();
        foreach (var (file, cls) in workArrivalClasses)
        {
            var hits = stepCalls.Where(x => x.file == file && x.cls == cls).ToList();
            if (hits.Count == 0) { arriveBad.Add($"{file}:{cls} no Step call"); continue; }
            foreach (var h in hits)
            {
                var arg = h.inv.ArgumentList.Arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == "arriveNow");
                if (arg == null) arriveBad.Add($"{file}:{cls}.{h.method} missing arriveNow:");
                else if (arg.Expression is LiteralExpressionSyntax lit && (lit.IsKind(SyntaxKind.FalseLiteralExpression) || lit.IsKind(SyntaxKind.TrueLiteralExpression)))
                    arriveBad.Add($"{file}:{cls}.{h.method} has constant arriveNow: {lit.Token.ValueText}");
            }
        }
        // Check EVERY other Step call site too: constant arriveNow:true is forbidden outside PickupSkill's _walk.HoldsDoor guard.
        foreach (var h in stepCalls)
        {
            var arg = h.inv.ArgumentList.Arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == "arriveNow");
            if (arg?.Expression is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.TrueLiteralExpression))
            {
                bool allowedPickupHold = h.file == "AIPickupSkill.cs" && h.inv.Ancestors().OfType<IfStatementSyntax>()
                    .Any(ifs => RoslynRules.Compact(ifs.Condition).Contains("_walk.HoldsDoor"));
                if (!allowedPickupHold) arriveBad.Add($"{h.file}:{h.cls}.{h.method} has constant arriveNow: true");
            }
        }

        // 3. Bypass door-hold guards + N3 HoldsDoor propagation & KeepAway/Pickup/Root/Break + N2 Emit guard
        var invTick = RoslynRules.Compact(RoslynRules.FindMethod(RoslynRules.Parse("AIInventory.cs"), "ErrandTick", "InventorySkill"));
        bool invGuard = invTick.Contains("boolholdsDoor=_errandWalk?.HoldsDoor==true;")
            && invTick.Contains("!holdsDoor&&AIInventoryRules.ErrandOpenNow(")
            && invTick.Contains("varfastInput=_errandWalk.TickFast(world,player,now,arriveNow:reached);")
            && invTick.Contains("returnfastInput;");

        var brkTree = RoslynRules.Parse("AIBreakSkills.cs");
        var brkTick = RoslynRules.Compact(RoslynRules.FindMethod(brkTree, "Tick", "BreakSkill"));
        bool brkGuard = brkTick.Contains("if(_clock!=null&&inReach&&!_firstChecked&&!_walk.HoldsDoor)")
            && brkTick.Contains("if(_clock!=null&&!_walk.HoldsDoor)");
        bool rootBreakHoldsDoor = brkTree.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Where(cd => cd.Identifier.ValueText == "RootSkill" || cd.Identifier.ValueText == "BreakSkill")
            .All(cd => cd.Members.OfType<PropertyDeclarationSyntax>().Any(p => p.Identifier.ValueText == "HoldsDoor" && RoslynRules.Compact(p).Contains("_walk.HoldsDoor")));
        bool noUnusedHoldsDoor = !RoslynRules.Compact(RoslynRules.Parse("AIEdgeSkills.cs")).Contains("overrideboolHoldsDoor")
            && !RoslynRules.Compact(RoslynRules.Parse("AIPickupSkill.cs")).Contains("overrideboolHoldsDoor")
            && !RoslynRules.Compact(RoslynRules.Parse("AITravel.cs")).Contains("overrideboolHoldsDoor");

        var pickTick = RoslynRules.Compact(RoslynRules.FindMethod(RoslynRules.Parse("AIPickupSkill.cs"), "Tick", "PickupSkill"));
        bool pickGuard = pickTick.Contains("if(!((o.walk||o.swing)&&there)&&_walk.Active&&_walk.HoldsDoor){vardns=_walk.Step(")
            && pickTick.Contains("arriveNow:true,holdSlot:_slot)");

        var kaTick = RoslynRules.Compact(RoslynRules.FindMethod(RoslynRules.Parse("AICombat.cs"), "Tick", "KeepAwaySkill"));
        bool kaGuard = kaTick.Contains("boolinDoor=_walk.Active&&_walk.InDoorStep;")
            && kaTick.Contains("if(!inDoor)while(_way!=null")
            && kaTick.Contains("if(st==WalkStatus.Moving&&(inDoor||_walk.InDoorStep))returnwalkIn;");

        var tunTree = RoslynRules.Parse("AITunnelSkill.cs");
        bool tunnelHoldsDoor = tunTree.DescendantNodes().OfType<PropertyDeclarationSyntax>()
            .Any(p => p.Identifier.ValueText == "HoldsDoor"
                && RoslynRules.Compact(p).Contains("_segWalk.HoldsDoor")
                && RoslynRules.Compact(p).Contains("_child.HoldsDoor"));

        var bodyTick = RoslynRules.Compact(RoslynRules.FindMethod(RoslynRules.Parse("AIBody.cs"), "Tick", "AIBody"));
        bool n2Guard = bodyTick.Contains("AIWalkStepRules.ShouldDropFrameInput(")
            && bodyTick.IndexOf("ShouldDropFrameInput(", StringComparison.Ordinal) < bodyTick.IndexOf("returnEmit(", StringComparison.Ordinal);

        Program.Check(stepCalls.Count >= 27 && segStepCalls.Count >= 2 && moveOnlyBad.Count == 0 && returnBad.Count == 0 && arriveBad.Count == 0
            && invGuard && brkGuard && rootBreakHoldsDoor && noUnusedHoldsDoor && pickGuard && kaGuard && tunnelHoldsDoor && n2Guard,
            $"W3A-7. All {stepCalls.Count} Step + {segStepCalls.Count} _segWalk.Step call sites return door-safe BodyInput with non-constant arriveNow and N2/N3 guards (moveBad=[{string.Join(",", moveOnlyBad)}] retBad=[{string.Join(",", returnBad)}] arriveBad=[{string.Join(",", arriveBad)}] g={invGuard}/{brkGuard}/{rootBreakHoldsDoor}/{noUnusedHoldsDoor}/{pickGuard}/{kaGuard}/{tunnelHoldsDoor}/{n2Guard})");
    }

    static void BaseDigNoNextAndBypassWiring()
    {
        // N8 + N9-2: Real Core BasePlanDig value tests across all 3 scenes + TurnLimitText + mixed NoNextWhy.
        var ctx = new DigContext { Code = (x, y) => (x == 0 && y == 0) ? '.' : '#' };
        ctx.Base.Add((0, 0));

        // Scene 1: Last remaining tile already open -> AIBaseWiden.Dug + Finish -> DoneOrSeal -> Done("일감 끝(이미 열려 완료)"), WorkerFailed not called.
        var dOpen = new BasePlanDig { Id = "d-open", State = BasePlanDig.Doing, Phase = AIBaseWiden.PhDig };
        AIBaseWiden.SetTodo(dOpen, new List<(int x, int y)> { (1, 0) });
        var wsOpen = new WidenState();
        AIBaseWiden.Dug(dOpen, wsOpen, (1, 0), "A", 100);
        AIBaseWiden.Finish(dOpen, 100);
        var jeOpen = AIWalkStepRules.JobEndOf(dOpen.Open, dOpen.Phase, dOpen.State, dOpen.StopWhy);
        var outOpen = AIWalkStepRules.BaseDigOutcome(0, false, jeOpen, "일감 끝", "", waitingOnly: false);
        bool scene1 = jeOpen == BaseDigJobEnd.DoneOrSeal && !outOpen.Failed && outOpen.Reason == "일감 끝(이미 열려 완료)" && wsOpen.MemberFails("A").n == 0;

        // Scene 2: Arrived then skipped by protection -> AIBaseWiden.Skip + Finish -> StoppedSkipped -> Failed("캐지 못하고 일감 중단(전부 보호·건너뜀)").
        var dProt = new BasePlanDig { Id = "d-prot", State = BasePlanDig.Doing, Phase = AIBaseWiden.PhDig };
        AIBaseWiden.SetTodo(dProt, new List<(int x, int y)> { (1, 0) });
        AIBaseWiden.Skip(dProt, (1, 0), "보호 칸");
        AIBaseWiden.Finish(dProt, 100);
        var jeProt = AIWalkStepRules.JobEndOf(dProt.Open, dProt.Phase, dProt.State, dProt.StopWhy);
        var outProt = AIWalkStepRules.BaseDigOutcome(0, false, jeProt, "일감 끝", "", waitingOnly: false);
        bool scene2 = jeProt == BaseDigJobEnd.StoppedSkipped && outProt.Failed && !outProt.CarryWalk && outProt.Reason == "캐지 못하고 일감 중단(전부 보호·건너뜀)";

        // Scene 3: NoNextWhy solo & mixed causes (hold-only, claim-only, hold+tool, hold+noAdj, tool+noAdj, tool-only, noAdj-only).
        var d1 = new BasePlanDig { Id = "d1", State = BasePlanDig.Doing, Phase = AIBaseWiden.PhDig };
        AIBaseWiden.SetTodo(d1, new List<(int x, int y)> { (1, 0) });
        var ws = new WidenState();
        AIBaseWiden.TileFailed(d1, ws, (1, 0), "막힘", 100);
        string wHold = AIBaseWiden.NoNextWhy(ctx, d1, ws, "A", 100, (x, y) => 10, 110, 10f, out bool waitHold);
        var outHold = AIWalkStepRules.BaseDigOutcome(0, false, AIWalkStepRules.JobEndOf(d1.Open, d1.Phase, d1.State, d1.StopWhy), wHold, "", waitHold);

        var ws2 = new WidenState();
        ws2.Claims.Claim((1, 0), "B", 10f);
        string wClaim = AIBaseWiden.NoNextWhy(ctx, d1, ws2, "A", 100, (x, y) => 10, 110, 10f, out bool waitClaim);

        // Mixed hold + tool-short: waitingOnly must be false and tool-short preserved!
        var dMix = new BasePlanDig { Id = "dMix", State = BasePlanDig.Doing, Phase = AIBaseWiden.PhDig };
        AIBaseWiden.SetTodo(dMix, new List<(int x, int y)> { (1, 0), (0, 1) });
        var wsMix = new WidenState();
        AIBaseWiden.TileFailed(dMix, wsMix, (1, 0), "막힘", 100);
        string wMixTool = AIBaseWiden.NoNextWhy(ctx, dMix, wsMix, "A", 20, (x, y) => (x == 0 && y == 1) ? 50 : 10, 110, 10f, out bool waitMixTool);

        var ws3 = new WidenState();
        string wTool = AIBaseWiden.NoNextWhy(ctx, d1, ws3, "A", 10, (x, y) => 50, 110, 10f, out bool waitTool);
        var outTool = AIWalkStepRules.BaseDigOutcome(0, false, BaseDigJobEnd.StillOpen, wTool, "", waitTool);

        var dFar = new BasePlanDig { Id = "d2", State = BasePlanDig.Doing, Phase = AIBaseWiden.PhDig };
        AIBaseWiden.SetTodo(dFar, new List<(int x, int y)> { (5, 5) });
        string wNoAdj = AIBaseWiden.NoNextWhy(ctx, dFar, ws3, "A", 100, (x, y) => 10, 110, 10f, out bool waitNoAdj);

        bool turnTextOk = AIWalkStepRules.TurnLimitText(6, 6) == "한 차례 6칸 캠"
            && AIWalkStepRules.TurnLimitText(1, 6) == "한 차례 1칸 캠 · 이미 열린 5칸 정리"
            && AIWalkStepRules.TurnLimitText(0, 6) == "이미 열린 6칸 정리";

        bool coreOk = scene1 && scene2 && turnTextOk
            && waitHold && wHold == "지금 캘 칸 없음(보류·대기 중)" && outHold.Reason == "지금 캘 칸 없음(보류·대기 중)"
            && waitClaim && wClaim == "지금 캘 칸 없음(보류·대기 중)"
            && !waitMixTool && wMixTool == "지금 캘 칸 없음(보류 중 · 일부 도구 부족)"
            && !waitTool && wTool == "지금 캘 칸 없음(도구 부족)" && outTool.Reason == "지금 캘 칸 없음(도구 부족)"
            && !waitNoAdj && wNoAdj == "지금 캘 칸 없음(열린 기지와 인접한 칸 없음)";

        // Wiring check for pre-Mine !HasWall, 6-tile loop cap, MineSkill.DugByMe, and AIBaseDigRules.IsOpenCode reuse.
        var widenTree = RoslynRules.Parse("AIBaseWidenRun.cs");
        string startSkill = RoslynRules.Compact(RoslynRules.FindMethod(widenTree, "StartSkill", "AIBaseWidenRun"));
        string digNext = RoslynRules.Compact(RoslynRules.FindMethod(widenTree, "Next", "BaseDigSkill"));
        string digTick = RoslynRules.Compact(RoslynRules.FindMethod(widenTree, "Tick", "BaseDigSkill"));
        string mineSrc = RoslynRules.Compact(RoslynRules.Parse("AIMineSkill.cs"));
        string widenCoreSrc = RoslynRules.Compact(RoslynRules.Parse("Core/AIBaseWiden.cs"));

        bool wired = startSkill.Contains("if(s.Status==SkillStatus.Done)") && startSkill.IndexOf("SkillStatus.Done", StringComparison.Ordinal) < startSkill.IndexOf("WorkerFailed", StringComparison.Ordinal)
            && digNext.Contains("AIWalkStepRules.TurnLimitText(_dugByMe,_done)")
            && digTick.Contains("if(!tr.HasWall(newint2(_t.x,_t.y),out_,out_,out_)){")
            && digTick.Contains("booldugByMe=mine.DugByMe;")
            && mineSrc.Contains("internalboolDugByMe=>")
            && !mineSrc.Contains("_swungAtWall")
            && widenCoreSrc.Contains("AIBaseDigRules.IsOpenCode(");

        Program.Check(coreOk && wired,
            $"W3A-9. BaseDig real-value scenes (open/prot/mixed-NoNextWhy/TurnLimitText) + pre-Mine HasWall & MineSkill.DugByMe (core={coreOk} wired={wired})");
    }

    static void K5FailPropagationAndTakeMemory()
    {
        // 1 (N7). Real Core AIWayMemory Take pre-record across 4 scenes:
        // (a) immediate end, (b) next-frame end after door-close tail, (c) no wayTile (Choice fallback blocked), (d) Take inside parent.
        var me = new GatherWayTests.Here(); me.M.B = (0, 0); me.M.T = 0f;
        bool TakeSceneCountOne(int endFrame, WalkPlace endPlace, bool isTakeSkill, bool expectPreNeeded)
        {
            var mem = new AIWayMemory();
            var rec = mem.NoteTakeWalk(me, 8, 8, "상자로 가지 못함: 문 막힘", WayNotes.ActOther, noWayEnd: true, failKey: "상자로 가지 못함: 문 막힘", blocks: "문 막힘");
            int preId = rec?.Id ?? -1;
            var e = new WalkEnd { RunKey = isTakeSkill ? "take:3:Wood" : "craft:1:Torch", ChoiceKey = isTakeSkill ? "take:3:Wood" : "craft:1:Torch", Status = WalkEndStatus.Failed, End = SkillEnd.NoPath, NavFail = NavFail.DoorStep, Place = endPlace, Reason = "상자로 가지 못함: 문 막힘", FailKey = "상자로 가지 못함: 문 막힘" };
            var p = WayNotes.PlaceOfEnd(e, false);
            bool preSkip = AIWayMemory.TakePreRecorded(isTakeSkill, preId);
            bool frameSkip = p.Some && AIWayMemory.TakeEndNoted(isTakeSkill, 42, endFrame, (8, 8), p);
            if (!preSkip && !frameSkip && p.Some)
                mem.Note(p, WayReason.Failed, "end", WayNotes.EndEvidence(e), WayNotes.ActOther, e.Reason, me.Now, me.Unix);
            int tileRows = 0, choiceRows = 0;
            foreach (var x in mem.Live)
            {
                if (x.Place.Kind == WayPlaceKind.Tile && x.Place.X == 8 && x.Place.Y == 8) tileRows += x.Count;
                else if (x.Place.Kind == WayPlaceKind.Choice) choiceRows += x.Count;
            }
            bool preDistinction = expectPreNeeded ? (preSkip && !frameSkip) : true;
            return rec != null && rec.Ev.NoWayEnd && preDistinction && tileRows == 1 && (isTakeSkill ? choiceRows == 0 : true);
        }
        bool takeS1 = TakeSceneCountOne(42, new WalkPlace { Kind = WalkPlaceKind.Tile, X = 8, Y = 8 }, isTakeSkill: true, expectPreNeeded: false);
        bool takeS2 = TakeSceneCountOne(45, new WalkPlace { Kind = WalkPlaceKind.Tile, X = 8, Y = 8 }, isTakeSkill: true, expectPreNeeded: true);
        bool takeS3 = TakeSceneCountOne(42, new WalkPlace { Kind = WalkPlaceKind.None }, isTakeSkill: true, expectPreNeeded: true);
        bool takeS4 = TakeSceneCountOne(42, new WalkPlace { Kind = WalkPlaceKind.None }, isTakeSkill: false, expectPreNeeded: false);
        bool takeNeg = !AIWayMemory.TakePreRecorded(true, -1) && !AIWayMemory.TakePreRecorded(false, 7);
        bool takeOk = takeS1 && takeS2 && takeS3 && takeS4 && takeNeg;

        // 2. PlaceSkill WalkFailWords.Of preserves Owns(finalReason) + NavFail + NoWay + Key
        var nw = new NoWayFacts { Start = (0, 0), Goal = (3, 0) };
        var w0 = WalkFailWords.Of("설 칸으로 못 감: ", "길 없음(벽)", "길 없음[벽]", "길 없음(벽)", "", NavFail.NoWay, nw);
        var wrapped = WalkFailWords.Of("놓을 자리 없음 · ", w0.Reason, w0.Key, w0.Head, "", w0.NavFail, w0.NoWay);
        bool placeWordsOk = wrapped.Owns(wrapped.Reason) && wrapped.NavFail == NavFail.NoWay && wrapped.NoWay == nw && wrapped.KeyFor(wrapped.Reason) == "놓을 자리 없음 · 설 칸으로 못 감: 길 없음[벽]";

        // 3. Structural wiring for Place, Retreat, BaseMove, BaseDoorStore, PlaceTiles, Maintenance, GroundFix, K8 WAY-END-MEM + N7 PreRecordedWayId + Rec3 run=/logKey
        var placeTree = RoslynRules.Parse("AIPlace.cs");
        string placeRetry = RoslynRules.Compact(RoslynRules.FindMethod(placeTree, "Retry", "PlaceSkill"));
        string placeTick = RoslynRules.Compact(RoslynRules.FindMethod(placeTree, "Tick", "PlaceSkill"));
        bool placeWired = placeRetry.Contains("_lastWalk=walk;_lastEnd=end;")
            && placeRetry.Contains("stringfinalReason=NoteWalk(WalkFailWords.Of(note+\" · \",_lastWalk.Reason,_lastWalk.Key,_lastWalk.Head,\"\",_lastWalk.NavFail,_lastWalk.NoWay,(noteShape??note)+\" · \",_lastWalk.KeyShape,_lastWalk.KeyShape,\"\",noteTarget??_lastWalk.ReasonTarget));returnFinish(SkillStatus.Failed,finalReason,_lastEnd);")
            && placeTick.Contains("Retry(server,player,\"설 칸으로 못 감: \"+_walk.FailReason,_walk.Words(\"설 칸으로 못 감: \"),_walk.FailCode)")
            && placeTick.Contains("if(po.fail!=null)returnRetry(server,player,po.fail);")
            && placeTick.Contains("returnRetry(server,player,AIBaseWiden.KeepOpenWhy+\"라 비워 둠\");");

        var cbtTree = RoslynRules.Parse("AICombat.cs");
        string retStartWalk = RoslynRules.Compact(RoslynRules.FindMethod(cbtTree, "StartWalk", "RetreatSkill"));
        string retWait = RoslynRules.Compact(RoslynRules.FindMethod(cbtTree, "WaitForOldLeg", "RetreatSkill"));
        string retFinish = RoslynRules.Compact(RoslynRules.FindMethod(cbtTree, "FinishStraightWait", "RetreatSkill"));
        string retOld = RoslynRules.Compact(RoslynRules.FindMethod(cbtTree, "OldLeg", "RetreatSkill"));
        bool retreatWired = retStartWalk.Contains("Carry(failedWalk,\"걷기 시작 실패: \")")
            && retWait.Contains("_straightEnd=ended?.End??SkillEnd.None;") && retWait.Contains("_straightStop=ended?.Stop??WalkStop.None;")
            && retFinish.Contains("Stop=_straightStop;StopFacts=_straightStopFacts;") && retFinish.Contains("returnFinish(SkillStatus.Failed,why,_straightEnd);")
            && retOld.Contains("_straightWalk=null;_straightEnd=SkillEnd.None;");

        string maintTick = RoslynRules.Compact(RoslynRules.FindMethod(RoslynRules.Parse("AIMaintenance.Skills.cs"), "WorkTick", "MaintenanceSkill"));
        string doorStoreStart = RoslynRules.Compact(RoslynRules.FindMethod(RoslynRules.Parse("AIBaseWidenDoorRun.cs"), "Start", "BaseDoorStoreSkill"));
        string placeTilesTick = RoslynRules.Compact(RoslynRules.FindMethod(RoslynRules.Parse("AIPlaces.cs"), "Tick", "PlaceTilesSkill"));
        string gfixTick = RoslynRules.Compact(RoslynRules.FindMethod(RoslynRules.Parse("AIFarmGroundFixRun.cs"), "Tick", "GroundFixSkill"));
        string gfixStopped = RoslynRules.Compact(RoslynRules.FindMethod(RoslynRules.Parse("AIFarmGroundFixRun.cs"), "Stopped", "GroundFixSkill"));
        bool othersWired = maintTick.Contains("returnFinish(SkillStatus.Failed,Carry(_move,\"\"));")
            && doorStoreStart.Contains("returnFail(Carry(_store,\"\"));")
            && placeTilesTick.Contains("returnFinish(SkillStatus.Failed,Carry(cur,\"멈춤: \",")
            && gfixTick.Contains("Carry(mine,\"벽을 캐지 못함: \")")
            && gfixTick.Contains("if(mineWalkFail){Stop=ms0;StopFacts=mf0;returnFinish(SkillStatus.Failed,NoteWalk(mw0),me0);}returnFinish(SkillStatus.Failed,\"벽이 남음\");")
            && gfixStopped.Contains("if(_childWalk!=null){Stop=_childStop;StopFacts=_childStopFacts;returnFinish(SkillStatus.Failed,NoteWalk(_childWalk),_childEnd);}");

        string wlMem = File.ReadAllText(Path.Combine(ScriptsRoot, "AIWayLayer.Memory.cs"));
        string wlTgt = File.ReadAllText(Path.Combine(ScriptsRoot, "AIWayLayer.Targets.cs"));
        string fromEndCompact = RoslynRules.Compact(RoslynRules.FindMethod(RoslynRules.Parse("AIWayLayer.Memory.cs"), "FromEnd", "Memory"));
        int preIdx = fromEndCompact.IndexOf("if(AIWayMemory.TakePreRecorded(sisTakeSkill,preId)){e.WayId=preId;return;}", StringComparison.Ordinal);
        int noteIdx = fromEndCompact.IndexOf("h.Mem.Note(", StringComparison.Ordinal);
        bool k8Wired = wlMem.Contains("WAY-END-MEM id={r.Id} run={e.Run}") && wlMem.Contains("noWayEnd={(ev.NoWayEnd ? 1 : 0)}")
            && preIdx >= 0 && noteIdx > preIdx
            && wlMem.Contains("|| s.IsWalkSkill;") && !wlMem.Contains("s is TravelSkill || s is TunnelSkill || s is GotoSkill")
            && wlTgt.Contains("WAY-END-MEM id={r.Id} key={(string.IsNullOrEmpty(logKey)") && wlTgt.Contains("noWayEnd={(r.Ev.NoWayEnd ? 1 : 0)}");

        // 4 (X1). Tunnel route-plan failure (plan==null, e.g. unseen ground) -> ErrandWalkFailed & structured unseen handoff;
        // Tunnel->Mine non-walk execution failure (Walk==null) -> Other/ActFailed.
        var nwUnseen = new NoWayFacts { Start = (0, 0), Goal = (8, 8), Closest = (5, 5), GoalOpen = true };
        nwUnseen.Blocks.Add((NoWayBlock.Unseen, "", "", new List<(int x, int y)> { (6, 5) }));
        var nwObservedAll = new NoWayFacts { Start = (0, 0), Goal = (8, 8), Closest = (5, 5), GoalOpen = true };
        nwObservedAll.Blocks.Add((NoWayBlock.Wall, "WallStone", "", new List<(int x, int y)> { (6, 5) }));
        nwObservedAll.Blocks.Add((NoWayBlock.Water, "Water", "", new List<(int x, int y)> { (5, 6) }));
        var planFailWords = WalkFailWords.Of("", "아직 못 본 곳을 지나야 함", null, null, noWay: nwUnseen);
        bool x1PlanIsWalk = AIWalkStepRules.IsErrandWalkFailure(planFailWords.Owns(planFailWords.Reason), SkillEnd.None, WalkStop.None);
        bool x1UnseenHandoff = AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.WalkBlocked, planUnseen: false, planFailWords.NoWay, false)
            && !AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.WalkBlocked, planUnseen: false, nwObservedAll, false)
            && !AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.Other, planUnseen: false, planFailWords.NoWay, false);
        bool x1MineIsOther = !AIWalkStepRules.IsErrandWalkFailure(false, SkillEnd.None, WalkStop.None);
        var tunTree = RoslynRules.Parse("AITunnelSkill.cs");
        string tunStart = RoslynRules.Compact(RoslynRules.FindMethod(tunTree, "StartWith", "TunnelSkill"));
        string tunNext = RoslynRules.Compact(RoslynRules.FindMethod(tunTree, "NextStep", "TunnelSkill"));
        string tunCleanup = RoslynRules.Compact(RoslynRules.FindMethod(tunTree, "Cleanup", "TunnelSkill"));
        string tunSource = File.ReadAllText(Path.Combine(ScriptsRoot, "AITunnelSkill.cs"));
        var invTree = RoslynRules.Parse("AIInventory.cs");
        string invErrandChild = RoslynRules.Compact(RoslynRules.FindMethod(invTree, "ErrandChildFailed", "InventorySkill"));
        string invErrandFail = RoslynRules.Compact(RoslynRules.FindMethod(invTree, "ErrandWalkFailed", "InventorySkill"));
        int nextPlanNullCount = 0;
        for (int pos = 0; (pos = tunNext.IndexOf("NoteWalk(WalkFailWords.Of(\"\",why+FillWhyText+sTail,null,null,\"\",NavFail.None,null,\"\",(_lastPlanShape??why)+FillWhyShape+sTailShape))", pos, StringComparison.Ordinal)) >= 0; pos++)
            nextPlanNullCount++;
        bool x1Wired = tunStart.Contains("NoteWalk(WalkFailWords.Of(\"\",why+FillWhyText,null,null,\"\",NavFail.None,null,\"\",(_lastPlanShape??why)+FillWhyShape))")
            && nextPlanNullCount >= 2
            && tunSource.Contains("_tripStopUnseen")
            && tunCleanup.Contains("if(_trip.Stop!=null&&_lastFacts.Unknown>0)_tripStopUnseen=true;")
            && invErrandChild.Contains("AIWalkStepRules.IsErrandWalkFailure(walk.Walk!=null&&walk.Walk.Owns(walk.Reason),walk.End,walk.Stop)")
            && invErrandChild.Contains("walk.FailedUnseen")
            && invErrandFail.Contains("ERRAND-WALK-FAILED");
        bool x1Ok = x1PlanIsWalk && x1UnseenHandoff && x1MineIsOther && x1Wired;

        Program.Check(takeOk && placeWordsOk && placeWired && retreatWired && othersWired && k8Wired && x1Ok,
            $"W3A-10. K5 fail propagation & N7/X2 TakePreRecorded & K8 WAY-END-MEM & X1 Tunnel plan-fail vs Mine-fail verified (take={takeOk} placeW={placeWordsOk} place={placeWired} retreat={retreatWired} others={othersWired} k8={k8Wired} x1={x1Ok})");
    }

    static void K3SixtySecondStallPolicyWiring()
    {
        var seekPolicy = StallPolicy.HardSeconds(60f);
        bool boundaryOk = !AIWalkStepRules.HardTimeoutReached(in seekPolicy, 60.0f)
            && AIWalkStepRules.HardTimeoutReached(in seekPolicy, 60.1f)
            && seekPolicy.TimeoutReason == "60초 안에 못 감";

        string tidy = File.ReadAllText(Path.Combine(ScriptsRoot, "AIBaseTidyRun.cs"));
        string widen = File.ReadAllText(Path.Combine(ScriptsRoot, "AIBaseWidenRun.cs"));
        string gfix = File.ReadAllText(Path.Combine(ScriptsRoot, "AIFarmGroundFixRun.cs"));
        string walkStep = File.ReadAllText(Path.Combine(ScriptsRoot, "AIWalkStep.cs"));

        bool noDupWalkAt = !tidy.Contains("_walkAt") && !widen.Contains("_walkAt") && !gfix.Contains("_walkAt");
        bool noDeadSeek = !tidy.Contains("SeekPolicy") && !walkStep.Contains("WalkStart =>");
        bool tidyWired = tidy.Contains("_walk.Start(server, player, _stand, 0.45f, now, WalkPolicy)")
            && tidy.Contains("_walk.Start(server, player, to, SeekArrive, now, WalkPolicy)");
        bool widenWired = widen.Contains("_walk.Start(server, player, _stand, 0.45f, now, WalkPolicy)");
        bool gfixWired = gfix.Contains("_walk.Start(server, player, _stand, 0.45f, now, WalkPolicy)");

        Program.Check(boundaryOk && noDupWalkAt && noDeadSeek && tidyWired && widenWired && gfixWired,
            $"W3A-11. K3 60s StallPolicy wired in BaseMove(Walk/Seek), BaseDig, FarmGroundFix with dead SeekPolicy/WalkStart removed (bound={boundaryOk} noWalkAt={noDupWalkAt} noDead={noDeadSeek} tidy={tidyWired} widen={widenWired} gfix={gfixWired})");
    }

    static void StuckRealProgressResetRules()
    {
        int obs = 4, body = 5;
        bool jitterZeroGain = AIWalkStepRules.ResetStucksOnRealProgress(0.55f, 0.0f, ref obs, ref body);
        bool jitterNearGain = AIWalkStepRules.ResetStucksOnRealProgress(0.55f, 0.59f, ref obs, ref body);
        bool nearEscape = AIWalkStepRules.ResetStucksOnRealProgress(1.19f, 0.59f, ref obs, ref body);
        bool nanSafe = AIWalkStepRules.ResetStucksOnRealProgress(float.NaN, float.NaN, ref obs, ref body);
        bool keptAfterJitter = !jitterZeroGain && !jitterNearGain && !nearEscape && !nanSafe && obs == 4 && body == 5;

        bool anchorEscape = AIWalkStepRules.ResetStucksOnRealProgress(1.2f, -0.5f, ref obs, ref body);
        bool resetOnAnchor = anchorEscape && obs == 0 && body == 0;

        obs = 3; body = 4;
        bool targetGain = AIWalkStepRules.ResetStucksOnRealProgress(0.35f, 0.6f, ref obs, ref body);
        bool resetOnTarget = targetGain && obs == 0 && body == 0;

        string walkStep = File.ReadAllText(Path.Combine(ScriptsRoot, "AIWalkStep.cs"));
        string walkRules = File.ReadAllText(Path.Combine(ScriptsRoot, "Core", "AIWalkStepRules.cs"));
        bool wired = walkStep.Contains("AIWalkStepRules.ResetStucksOnRealProgress(")
            && walkStep.Contains("CaptureStuckAnchor(pos);")
            && !walkStep.Contains("ResetStucksOnProgress(")
            && !walkRules.Contains("ResetStucksOnProgress(");

        Program.Check(keptAfterJitter && resetOnAnchor && resetOnTarget && wired,
            $"W3A-12. Stuck counters stay across 0.55-tile jitter, reset on >=1.2 anchor escape or >=0.6 target gain, and legacy ResetStucksOnProgress is removed (kept={keptAfterJitter} anchor={resetOnAnchor} target={resetOnTarget} wired={wired})");
    }

    static void BodyStuckDetourAndCapRules()
    {
        bool capOk = AIWalkStepRules.DefaultMaxBodyStucks >= 5 && AIWalkStepRules.DefaultMaxBodyStucks <= 6
            && AIWalkStepRules.BodyBypassEdgeTtlSeconds > 0f
            && AIWalkStepRules.BodyBypassEdgeTtlSeconds <= WalkStuckMemory.DefaultTtlSeconds;

        // Open side tile with a verified bypass path: immediately detours, still caps at DefaultMaxBodyStucks if trapped locally.
        int openStucks = 0;
        var firstOpen = AIWalkStepRules.DecideBodyStuck(true, true, ref openStucks, out SkillEnd code1);
        bool openDetours = firstOpen == BodyStuckAction.Detour && openStucks == 1 && code1 == SkillEnd.None;
        BodyStuckAction lastOpen = firstOpen;
        SkillEnd lastOpenCode = code1;
        for (int i = 1; i < AIWalkStepRules.DefaultMaxBodyStucks; i++)
            lastOpen = AIWalkStepRules.DecideBodyStuck(true, true, ref openStucks, out lastOpenCode);
        bool openCaps = lastOpen == BodyStuckAction.Fail && lastOpenCode == SkillEnd.Stuck && openStucks == AIWalkStepRules.DefaultMaxBodyStucks;

        // Dead-end 1-tile side alcove (hasOpenEscape=true, hasBypassPath=false): waits instead of detouring into alcove, then fails at cap.
        int alcoveStucks = 0;
        bool alcoveWaits = true;
        SkillEnd alcoveCode = SkillEnd.None;
        for (int i = 0; i < AIWalkStepRules.DefaultMaxBodyStucks - 1; i++)
        {
            var act = AIWalkStepRules.DecideBodyStuck(true, false, ref alcoveStucks, out alcoveCode);
            if (act != BodyStuckAction.Wait || alcoveCode != SkillEnd.None) alcoveWaits = false;
        }
        var finalAlcove = AIWalkStepRules.DecideBodyStuck(true, false, ref alcoveStucks, out alcoveCode);
        bool alcoveFailsAtCap = alcoveWaits && finalAlcove == BodyStuckAction.Fail && alcoveCode == SkillEnd.Stuck
            && alcoveStucks == AIWalkStepRules.DefaultMaxBodyStucks;

        // 1-tile corridor/door (no side escape): waits until DefaultMaxBodyStucks, then fails cleanly with SkillEnd.Stuck.
        int narrowStucks = 0;
        bool waitedBeforeCap = true;
        SkillEnd narrowCode = SkillEnd.None;
        for (int i = 0; i < AIWalkStepRules.DefaultMaxBodyStucks - 1; i++)
        {
            var act = AIWalkStepRules.DecideBodyStuck(false, false, ref narrowStucks, out narrowCode);
            if (act != BodyStuckAction.Wait || narrowCode != SkillEnd.None) waitedBeforeCap = false;
        }
        var finalNarrow = AIWalkStepRules.DecideBodyStuck(false, false, ref narrowStucks, out narrowCode);
        bool narrowFailsAtCap = waitedBeforeCap && finalNarrow == BodyStuckAction.Fail && narrowCode == SkillEnd.Stuck
            && narrowStucks == AIWalkStepRules.DefaultMaxBodyStucks;

        string walkStep = File.ReadAllText(Path.Combine(ScriptsRoot, "AIWalkStep.cs"));
        bool wired = walkStep.Contains("lateralOnly: true")
            && walkStep.Contains("var tries = BodyBypassTries(sides, cur, intendedNext);") && walkStep.Contains("BodyStuckNext(server, player, true, side, cur, intendedNext, intendedPassableDoor)")
            && walkStep.Contains("AIWalkStepRules.DecideBodyStuck(hasAnyLateral, side.HasValue, ref _bodyStucks, out SkillEnd bodyFailCode)")
            && walkStep.Contains("_stuckMem.BlockEdge(entry.x, entry.y, intendedNext.x, intendedNext.y, now, AIWalkStepRules.BodyBypassEdgeTtlSeconds)");

        Program.Check(capOk && openDetours && openCaps && alcoveFailsAtCap && narrowFailsAtCap && wired,
            $"W3A-13. Body-blocked stuck detours only with verified bypass path, waits on dead-end side alcoves and narrow lanes, and fails at cap (cap={capOk} detour={openDetours} openCap={openCaps} alcove={alcoveFailsAtCap} narrow={narrowFailsAtCap} wired={wired})");
    }

    static void ImmobileEnemyRulesAndWiring()
    {
        bool noSpeedComp = AIWalkStepRules.IsImmobileEnemy(true, false, true, 50, false, 0f, false);
        bool zeroOrigSpeed = AIWalkStepRules.IsImmobileEnemy(true, false, true, 50, true, 0f, false);
        bool tinyOrigSpeed = AIWalkStepRules.IsImmobileEnemy(true, false, true, 50, true, 0.01f, false);
        bool nanOrigSpeed = AIWalkStepRules.IsImmobileEnemy(true, false, true, 50, true, float.NaN, false);
        bool noHealthNoSpeed = AIWalkStepRules.IsImmobileEnemy(true, false, false, 0, false, 0f, false);
        bool mobileOrigSpeedExcluded = !AIWalkStepRules.IsImmobileEnemy(true, false, true, 50, true, 0.02f, false)
            && !AIWalkStepRules.IsImmobileEnemy(true, false, true, 50, true, 3.5f, false);
        bool altMoveExcluded = !AIWalkStepRules.IsImmobileEnemy(true, false, true, 500, false, 0f, true)
            && !AIWalkStepRules.IsImmobileEnemy(true, false, true, 500, true, 0f, true);
        bool deadOrDestroyedExcluded = !AIWalkStepRules.IsImmobileEnemy(true, false, true, 0, false, 0f, false)
            && !AIWalkStepRules.IsImmobileEnemy(true, false, true, -5, true, 0f, false)
            && !AIWalkStepRules.IsImmobileEnemy(true, true, true, 50, false, 0f, false)
            && !AIWalkStepRules.IsImmobileEnemy(false, false, true, 50, false, 0f, false);

        string objects = File.ReadAllText(Path.Combine(ScriptsRoot, "AIObjects.cs"));
        int queryIdx = objects.IndexOf("private static EntityQuery BlockedQueryOf(", StringComparison.Ordinal);
        int computeIdx = objects.IndexOf("private static HashSet<int2> Compute(", Math.Max(0, queryIdx), StringComparison.Ordinal);
        string queryBody = queryIdx >= 0 && computeIdx > queryIdx ? objects.Substring(queryIdx, computeIdx - queryIdx) : "";
        bool queryWired = queryBody.Contains("ComponentType.ReadOnly<PlayerGhost>()")
            && !queryBody.Contains("ComponentType.ReadOnly<EnemyCD>()");
        bool computeWired = objects.Contains("internal static bool IsImmobileEnemy(EntityManager em, Entity e)")
            && objects.Contains("em.GetComponentData<MovementSpeedCD>(e).originalSpeed")
            && !objects.Contains("em.GetComponentData<MovementSpeedCD>(e).speed")
            && objects.Contains("em.HasComponent<BossCD>(e)")
            && objects.Contains("em.HasComponent<SlimeBossJumpStateCD>(e)")
            && objects.Contains("em.HasComponent<JumpAttackStateCD>(e)")
            && objects.Contains("em.HasComponent<ChargeAttackStateCD>(e)")
            && objects.Contains("em.HasComponent<SnakeMovementStateCD>(e)")
            && objects.Contains("em.HasComponent<TeleportStateCD>(e)")
            && objects.Contains("em.HasComponent<ChaseStateCD>(e)")
            && objects.Contains("em.HasComponent<RandomWalkStateCD>(e)")
            && objects.Contains("em.HasComponent<RoamingStateCD>(e)")
            && objects.Contains("if (isEnemy && !IsImmobileEnemy(em, e)) continue;")
            && objects.Contains("bool natural = !isEnemy && (em.HasComponent<RootCD>(e) || em.HasComponent<DestructibleObjectCD>(e));")
            && objects.Contains("if (size.x * size.y > 1 && !critter && !isEnemy)");
        bool bodyNearWired = objects.Contains("if (e == player || IsDestroyed(em, e)) continue;")
            && objects.Contains("if (em.GetComponentData<HealthCD>(e).health <= 0) continue;")
            && objects.Contains("if (isEnemy && IsImmobileEnemy(em, e)) continue;");

        Program.Check(noSpeedComp && zeroOrigSpeed && tinyOrigSpeed && nanOrigSpeed && noHealthNoSpeed
            && mobileOrigSpeedExcluded && altMoveExcluded && deadOrDestroyedExcluded && queryWired && computeWired && bodyNearWired,
            $"W3A-14. Immobile living EnemyCD uses originalSpeed + alt-movement exclusions and skips BigSeen (rules={noSpeedComp}/{zeroOrigSpeed}/{tinyOrigSpeed}/{nanOrigSpeed}/{noHealthNoSpeed}/{mobileOrigSpeedExcluded}/{altMoveExcluded}/{deadOrDestroyedExcluded} wired={queryWired}/{computeWired}/{bodyNearWired})");
    }

    static void RecentStuckEdgeInheritanceRules()
    {
        var recent = new RecentStuckEdgeMemory();
        recent.ResetForMember("world1", "agentA");
        recent.Record("agentA", 3, 0, 4, 0, now: 10f);
        recent.Record("agentA", 3, 0, 3, 0, now: 10f); // self-edge ignored

        var nextMem = new WalkStuckMemory();
        int copiedSame = recent.CopyTo("agentA", 3, 0, now: 10.2f, nextMem);
        bool blockedBeforeExpiry = nextMem.IsEdgeBlocked(3, 0, 4, 0, 27.9f);
        bool expiredAtTtl = !nextMem.IsEdgeBlocked(3, 0, 4, 0, 28.0f);

        var otherMem = new WalkStuckMemory();
        int copiedOtherAgent = recent.CopyTo("agentB", 3, 0, now: 10.2f, otherMem);

        var nearMem = new WalkStuckMemory();
        int copiedDist1 = recent.CopyTo("agentA", 4, 0, now: 10.5f, nearMem);
        var farMem = new WalkStuckMemory();
        int copiedDist2 = recent.CopyTo("agentA", 5, 0, now: 10.5f, farMem);

        // Revalidation callback: cleared edges are dropped immediately and not copied; still-blocked edges are inherited.
        recent.Record("agentA", 3, 0, 3, 1, now: 10.5f);
        var filteredMem = new WalkStuckMemory();
        int copiedFiltered = recent.CopyTo(
            "agentA", 3, 0, now: 11f, filteredMem,
            stillBlocked: (fx, fy, tx, ty) => tx == 3 && ty == 1);
        bool filterKeptBlocked = copiedFiltered == 1
            && filteredMem.IsEdgeBlocked(3, 0, 3, 1, 11.5f)
            && !filteredMem.IsEdgeBlocked(3, 0, 4, 0, 11.5f)
            && recent.CountFor("agentA", 11.5f) == 1;

        var clearAllFilterMem = new WalkStuckMemory();
        int copiedNone = recent.CopyTo("agentA", 3, 0, now: 11.5f, clearAllFilterMem, stillBlocked: (fx, fy, tx, ty) => false);
        bool filterDroppedLast = copiedNone == 0 && recent.CountFor("agentA", 11.6f) == 0;

        // Multi-AI isolation: joining member B in same world clears only B and preserves A; switching world clears all.
        recent.Record("agentA", 1, 1, 2, 1, now: 30f);
        recent.Record("agentB", 1, 1, 2, 1, now: 30f);
        recent.ResetForMember("world1", "agentB");
        bool sameWorldIsolates = recent.CountFor("agentA", 31f) == 1 && recent.CountFor("agentB", 31f) == 0;
        recent.ResetForMember("world2", "agentB");
        bool worldChangeClearsAll = recent.CountFor("agentA", 31f) == 0 && recent.CountFor("agentB", 31f) == 0;

        recent.Record("agentA", 3, 0, 4, 0, now: 40f);
        var expiredMem = new WalkStuckMemory();
        int copiedAfterTtl = recent.CopyTo("agentA", 3, 0, now: 58.0f, expiredMem);
        bool prunedAfterTtl = recent.CountFor("agentA", 58.0f) == 0;

        string walkStep = File.ReadAllText(Path.Combine(ScriptsRoot, "AIWalkStep.cs"));
        string objects = File.ReadAllText(Path.Combine(ScriptsRoot, "AIObjects.cs"));
        string memory = File.ReadAllText(Path.Combine(ScriptsRoot, "AIMemory.cs"));
        int clearFailedIdx = walkStep.IndexOf("public static void ClearFailedDoorCache()", StringComparison.Ordinal);
        int clearFailedEnd = clearFailedIdx >= 0 ? walkStep.IndexOf("public static void ClearFailedDoorCacheFor(", clearFailedIdx, StringComparison.Ordinal) : -1;
        string clearFailedBody = clearFailedIdx >= 0 && clearFailedEnd > clearFailedIdx ? walkStep.Substring(clearFailedIdx, clearFailedEnd - clearFailedIdx) : "";
        bool wired = walkStep.Contains("stillBlocked: (fx, fy, tx, ty) => IsRecentStuckEdgeStillBlocked(")
            && walkStep.Contains("AIObjects.BodyAtTile(server, player, to)")
            && walkStep.Contains("int2 entry = intendedNext + CardinalDirs[i];")
            && walkStep.Contains("_stuckMem.BlockEdge(entry.x, entry.y, intendedNext.x, intendedNext.y, now, AIWalkStepRules.BodyBypassEdgeTtlSeconds);")
            && walkStep.Contains("input = new BodyInput { slot = holdSlot };")
            && walkStep.Contains("ProbeDirectionBlocked(server, player, probePos, to - from, out Entity he, out _) == ProbeResult.Blocked")
            && walkStep.Contains("!IsPassableDoorHit(server, player, pos, he, to)")
            && walkStep.Split("_recentStuckEdges.Record(").Length >= 3
            && walkStep.Contains("public static void ResetRecentStuckEdgesForMember(string worldId, string memberId)")
            && !walkStep.Contains("ClearRecentStuckEdgesFor(")
            && !clearFailedBody.Contains("_recentStuckEdges.ClearAll()")
            && !objects.Contains("AIWalkStep.ClearRecentStuckEdges();")
            && memory.Contains("AIWalkStep.ResetRecentStuckEdgesForMember(w, AIAgent.Cur?.Id);");

        Program.Check(copiedSame == 1 && blockedBeforeExpiry && expiredAtTtl
            && copiedOtherAgent == 0 && copiedDist1 == 1 && copiedDist2 == 0
            && filterKeptBlocked && filterDroppedLast
            && sameWorldIsolates && worldChangeClearsAll
            && copiedAfterTtl == 0 && prunedAfterTtl && wired,
            $"W3A-15. RecentStuckEdgeMemory revalidates edges on inheritance and isolates members within same world (same={copiedSame} ttl={blockedBeforeExpiry}/{expiredAtTtl} other={copiedOtherAgent} dist={copiedDist1}/{copiedDist2} filt={filterKeptBlocked}/{filterDroppedLast} iso={sameWorldIsolates}/{worldChangeClearsAll} exp={copiedAfterTtl}/{prunedAfterTtl} wired={wired})");
    }
}
