// 모드성능2 R2: structural invariants and R2Sig execution scene for decision-preparation split points (yield return R2Split).
// Legacy R2S1 9dacf6f6 SHA-256 file pins were retired in 걷기-실행-통합 단계 1a (e67b09e7d);
// R2S1 guards 0-split files + BuildCandidateSteps >= 1 split point, R2S2-R2S5 run via Roslyn AST + R2Sig scene.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class R2SplitTests
{
    static IEnumerable<YieldStatementSyntax> R2Splits(SyntaxNode node)
        => node.DescendantNodes().OfType<YieldStatementSyntax>()
            .Where(y => y.IsKind(SyntaxKind.YieldReturnStatement)
                && y.Expression is IdentifierNameSyntax id
                && id.Identifier.ValueText == "R2Split");

    static bool InsideUsing(SyntaxNode node)
        => node.Ancestors().OfType<UsingStatementSyntax>().Any();

    public static void Run()
    {
        // R2S1: 0-split files stay split-free, and BuildCandidateSteps keeps at least one split point (A7)
        foreach (var noSplitFile in new[] { "AIBrain.Loop.cs", "AIBrain.Loop.Motion.cs" })
        {
            int n = R2Splits(RoslynRules.Parse(noSplitFile)).Count();
            Program.Check(n == 0, $"R2S1 {noSplitFile}: split points {n} (want 0)");
        }
        var buildRoot = RoslynRules.Parse("AIBrain.Loop.Build.cs");
        var buildMethod = RoslynRules.FindMethod(buildRoot, "BuildCandidateSteps", "AIBrain");
        int buildSplits = R2Splits(buildMethod).Count();
        Program.Check(buildSplits >= 1, $"R2S1 BuildCandidateSteps keeps >= 1 yield return R2Split ({buildSplits})");

        // R2S2: every split point is outside any using-statement scope
        var splitFiles = new[] { "AIBrain.Preparation.cs", "AIBrain.Loop.Build.cs", "AIBrain.Loop.Cycle.cs", "AIBrain.Candidates.Combat.cs", "AIBrain.Candidates.Follow.cs", "AIBrain.Candidates.Explore.cs" };
        var badUsing = new List<string>();
        foreach (var f in splitFiles)
            foreach (var y in R2Splits(RoslynRules.Parse(f)))
                if (InsideUsing(y)) badUsing.Add($"{f}:{y.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
        Program.Check(badUsing.Count == 0,
            $"R2S2: every yield return R2Split sits outside using scopes{(badUsing.Count > 0 ? ": " + string.Join(", ", badUsing) : "")}");

        // R2S3: ComposeCandidateMenus -> FilterCandidateChoices has no R2Split between them; ComposeCandidateMenus has no yield,
        // clears ExtraGoalItems, and resets KeepGoalDirect in finally; Prep() pairs BlockedInView with ReachableInView; R2Sig scene executes.
        int composeCall = RoslynRules.CallSpan(buildMethod, "ComposeCandidateMenus");
        int filterCall = RoslynRules.CallSpan(buildMethod, "FilterCandidateChoices");
        bool noSplitBetween = composeCall > 0 && filterCall > composeCall
            && !R2Splits(buildMethod).Any(y => y.SpanStart > composeCall && y.SpanStart < filterCall);

        var composeMethod = RoslynRules.FindMethod(buildRoot, "ComposeCandidateMenus", "AIBrain");
        bool composeNoYield = !composeMethod.DescendantNodes().OfType<YieldStatementSyntax>().Any();
        bool composeClear = RoslynRules.HasCall(composeMethod, "AIExpedition.ExtraGoalItems.Clear");
        bool composeFinally = composeMethod.DescendantNodes().OfType<FinallyClauseSyntax>()
            .Any(f => RoslynRules.HasAssignmentTo(f, "AIExpedition.KeepGoalDirect"));

        var candRoot = RoslynRules.Parse("AIBrain.Candidates.cs");
        var prepA = RoslynRules.FindMethod(candRoot, "Prep", "CandBuild");
        bool prepAOks = RoslynRules.HasCall(prepA, "AIObjects.BlockedInView") && RoslynRules.HasCall(prepA, "ReachableInView");

        var prepRoot = RoslynRules.Parse("AIBrain.Preparation.cs");
        bool prepSigWired = RoslynRules.HasCall(prepRoot, "R2Sig") && RoslynRules.HasCall(prepRoot, "CancelPreparation");

        Program.Check(noSplitBetween && composeNoYield && composeClear && composeFinally && prepAOks && prepSigWired,
            $"R2S3 AST: no R2Split compose->filter ({noSplitBetween}), ComposeCandidateMenus no yield/clear/finally ({composeNoYield}/{composeClear}/{composeFinally}), Prep BlockedInView+ReachableInView ({prepAOks}), Preparation R2Sig+Cancel ({prepSigWired})");

        RunR2SigScene();

        // R2S4: Prep order in BuildCandidateSteps and CandBuild; ObserveView -> Travel.Compose -> ComposeCandidateMenus after b.Rebuilt
        bool buildOrder = RoslynRules.OrderOk(buildMethod,
            n => RoslynRules.CallSpan(n, "PrepareCandidateBuild"),
            n => RoslynRules.CallSpan(n, "b.PrepGoal"),
            n => RoslynRules.CallSpan(n, "b.PrepEdge"),
            n => RoslynRules.CallSpan(n, "b.PrepHold"),
            n => RoslynRules.CallSpan(n, "CollectCandidateSteps"));
        bool composeOrder = RoslynRules.OrderOk(buildMethod,
            n => RoslynRules.MemberAccessSpan(n, "b.Rebuilt"),
            n => RoslynRules.CallSpan(n, "AITravel.ObserveView"),
            n => RoslynRules.CallSpan(n, "AITravel.Compose"),
            n => RoslynRules.CallSpan(n, "ComposeCandidateMenus"));
        bool travelOnce = RoslynRules.CountCalls(buildMethod, "AITravel.Compose") == 1;

        var travelRoot = RoslynRules.Parse("AITravel.cs");
        var travelCompose = RoslynRules.FindMethod(travelRoot, "Compose", "AITravel");
        var travelObserve = RoslynRules.FindMethod(travelRoot, "ObserveView", "AITravel");
        bool travelCallsObserve = RoslynRules.HasCall(travelCompose, "ObserveView");
        bool observeGuard = RoslynRules.HasMemberAccess(travelObserve, "s.NextObserve")
            && RoslynRules.HasAssignmentTo(travelObserve, "s.NextObserve");

        var prepGoal = RoslynRules.FindMethod(candRoot, "PrepGoal", "CandBuild");
        var prepEdge = RoslynRules.FindMethod(candRoot, "PrepEdge", "CandBuild");
        var prepHold = RoslynRules.FindMethod(candRoot, "PrepHold", "CandBuild");
        bool declOrder = prepA.SpanStart < prepGoal.SpanStart && prepGoal.SpanStart < prepEdge.SpanStart && prepEdge.SpanStart < prepHold.SpanStart;

        Program.Check(buildOrder && composeOrder && travelOnce && travelCallsObserve && observeGuard && declOrder,
            $"R2S4 AST: Prep build order ({buildOrder}), Rebuilt->ObserveView->Compose->Menus ({composeOrder}, travelOnce={travelOnce}), Travel.Compose calls ObserveView ({travelCallsObserve}), NextObserve guard ({observeGuard}), CandBuild decl order ({declOrder})");

        // R2S5: R2Split == 2 constant, R2Through checks job.Combat || AICombatChoices.On, and no literal `yield return 2;` in brain files
        var r2SplitField = prepRoot.DescendantNodes().OfType<VariableDeclaratorSyntax>()
            .FirstOrDefault(v => v.Identifier.ValueText == "R2Split");
        bool r2Const2 = r2SplitField?.Initializer?.Value is LiteralExpressionSyntax lit && lit.Token.Value is int iv && iv == 2;
        var r2Through = RoslynRules.FindMethod(prepRoot, "R2Through", "AIBrain");
        bool r2ThroughOk = RoslynRules.HasMemberAccess(r2Through, "job.Combat")
            && RoslynRules.HasMemberAccess(r2Through, "AICombatChoices.On")
            && RoslynRules.HasCall(prepRoot, "R2Through");

        var allBrainFiles = new[]
        {
            "AIBrain.Preparation.cs", "AIBrain.Loop.cs", "AIBrain.Loop.Motion.cs", "AIBrain.Loop.Cycle.cs",
            "AIBrain.Loop.Build.cs", "AIBrain.Candidates.cs",
            "AIBrain.Candidates.Combat.cs", "AIBrain.Candidates.Follow.cs", "AIBrain.Candidates.Explore.cs"
        };
        int literalTwo = 0;
        foreach (var f in allBrainFiles)
            literalTwo += RoslynRules.Parse(f).DescendantNodes().OfType<YieldStatementSyntax>()
                .Count(y => y.IsKind(SyntaxKind.YieldReturnStatement)
                    && y.Expression is LiteralExpressionSyntax l && l.Token.Value is int v && v == 2);

        Program.Check(r2Const2 && r2ThroughOk && literalTwo == 0,
            $"R2S5 AST: R2Split=2 ({r2Const2}), R2Through ({r2ThroughOk}), literal yield return 2 count={literalTwo}");
    }

    // 원문: AIBrain.Loop.Build.cs R2Sig(Preparation) / 드라이버: AICombatChoices·S·AITestControl·_stepAreas 스텁 (no menu state)
    static void RunR2SigScene()
    {
        string r2SigSrc = RoslynScene.Method("AIBrain.Loop.Build.cs", "AIBrain", "R2Sig", 1);
        string driver = @"
using System;

namespace R2SigSceneNS
{
    public class Preparation { }
    public static class AICombatChoices { public static bool On; }
    public static class AITestControl { public static bool Held; }
    public class StepArea { public Func<bool> InCharge; }
    public class BrainState { public bool _inCombat; }

    public static class AIBrain
    {
        public static BrainState S = new BrainState();
        public static bool Area0InCharge, Area1InCharge;
        static readonly StepArea[] _stepAreas = new[]
        {
            new StepArea { InCharge = () => Area0InCharge },
            new StepArea { InCharge = () => Area1InCharge },
        };

        " + r2SigSrc + @"

        public static long Call() => R2Sig(new Preparation());
        public static void Reset()
        {
            AICombatChoices.On = false; S._inCombat = false;
            AITestControl.Held = false;
            Area0InCharge = false; Area1InCharge = false;
        }
        public static bool RunChecks(out string detail)
        {
            Reset();
            long baseSig = Call();
            if (baseSig != 0L) { detail = $""baseline={baseSig}""; return false; }

            var sigs = new System.Collections.Generic.HashSet<long> { baseSig };
            void Flip(string name, Action setOn, Action setOff)
            {
                setOn();
                long v = Call();
                setOff();
                long back = Call();
                if (back != baseSig) throw new Exception($""{name}: did not return to baseline"");
                if (!sigs.Add(v)) throw new Exception($""{name}: sig {v} collided or unchanged"");
            }

            try
            {
                Flip(""AICombatChoices.On"", () => AICombatChoices.On = true, () => AICombatChoices.On = false);
                Flip(""S._inCombat"", () => S._inCombat = true, () => S._inCombat = false);
                Flip(""AITestControl.Held"", () => AITestControl.Held = true, () => AITestControl.Held = false);
                Flip(""Area0 InCharge"", () => { Area0InCharge = true; }, () => { Area0InCharge = false; });
                Flip(""Area1 InCharge"", () => { Area1InCharge = true; }, () => { Area1InCharge = false; });
                detail = $""{sigs.Count - 1} distinct bit flips verified"";
                return true;
            }
            catch (Exception ex) { detail = ex.Message; return false; }
        }
    }
}
";
        var asm = RoslynScene.Compile("R2SigScene", driver);
        var mi = asm.GetType("R2SigSceneNS.AIBrain").GetMethod("RunChecks", BindingFlags.Public | BindingFlags.Static);
        var args = new object[] { null };
        bool ok = (bool)mi.Invoke(null, args);
        Program.Check(ok, $"R2S3 scene R2Sig: 3 flags + stepAreas each flip a distinct bit, no menu state read ({args[0]})");
    }
}
