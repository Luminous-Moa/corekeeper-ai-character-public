// SrcCut — an MSBuild task (RoslynCodeTaskFactory, CoreTests.csproj) that copies a few members of brain files outside Core
// into obj/srccut.g.cs before core-tests compiles, so their real code runs on stubs (SrcCutStubs.cs) instead of being read as
// text (요리·물뿌리개 시험 보강 2026-11-17; fix-1-review.md M1: the cook load filter was guarded by a source string only).
// The brain files are not changed for it. Each cut is a class in namespace SrcCut; when a marker is not found the class says
// so in Missing (its members then throw) and SrcCutTests fails with the name of the cut — move the marker with the code.
// The cut text is compiled as it is: a cut that grows a call to a game type no stub has fails the core-tests compile.
using System;
using System.IO;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public class SrcCut : Task
{
    [Required] public string Scripts { get; set; }
    [Required] public string OutFile { get; set; }

    string Read(string f) => File.ReadAllText(Path.Combine(Scripts, f)).Replace("\r\n", "\n");

    // the text between the end of a and the next b (exclusive), or null
    static string Between(string s, string a, string b)
    {
        int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return null;
        i += a.Length; int j = s.IndexOf(b, i, StringComparison.Ordinal);
        return j < 0 ? null : s.Substring(i, j - i);
    }

    // a whole member from its head: the signature's parentheses, then "=> …;" or "{ … }" (braces counted; no brace in its strings)
    static string Member(string s, string head)
    {
        int i = s.IndexOf(head, StringComparison.Ordinal); if (i < 0) return null;
        int k = head.EndsWith("(", StringComparison.Ordinal) ? i + head.Length - 1 : s.IndexOf('(', i);
        if (k < 0) return null;
        int d = 0;
        for (; k < s.Length; k++) { if (s[k] == '(') d++; else if (s[k] == ')' && --d == 0) break; }
        k++;
        // Generic slot accessors have a where constraint between the parameters and the body.
        while (k < s.Length && s[k] != '=' && s[k] != '{' && s[k] != ';') k++;
        if (k + 1 < s.Length && s[k] == '=' && s[k + 1] == '>')
        {
            for (d = 0; k < s.Length; k++) { char c = s[k]; if (c == '(' || c == '{') d++; else if (c == ')' || c == '}') d--; else if (c == ';' && d == 0) return s.Substring(i, k - i + 1); }
            return null;
        }
        if (k >= s.Length || s[k] != '{') return null;
        for (d = 0; k < s.Length; k++) { if (s[k] == '{') d++; else if (s[k] == '}' && --d == 0) return s.Substring(i, k - i + 1); }
        return null;
    }

    string RequiredMember(string file, string head)
    {
        string source = Read(file);
        if (source.IndexOf(head, StringComparison.Ordinal) != source.LastIndexOf(head, StringComparison.Ordinal))
            throw new InvalidDataException(file + ": ambiguous declaration " + head);
        return Member(source, head) ?? throw new InvalidDataException(file + ": missing or incomplete declaration " + head);
    }

    // an initializer's value from "Name = " to the next comma outside parentheses
    static string Value(string s, string head)
    {
        int i = s.IndexOf(head, StringComparison.Ordinal); if (i < 0) return null;
        i += head.Length; int d = 0;
        for (int k = i; k < s.Length; k++) { char c = s[k]; if (c == '(') d++; else if (c == ')') d--; else if ((c == ',' || c == '\n') && d == 0) return c == ',' ? s.Substring(i, k - i) : null; }
        return null;
    }

    // the brain's part of a guard fight's target: the frame's entry checks, the joined enemies, the body's assignment
    static readonly string[] GuardBrainHeads =
    {
        "internal static void CombatScriptNoteGuardEval(", "internal static bool CombatScriptGuardEvalNow(", "private static bool CombatScriptGuardEntry(",
        "private static void CombatScriptJoinGuard(", "private static void CombatScriptObserveGuardFoes(", "internal static void CombatScriptGuardAssign(",
        "private static void CombatScriptGuardArm(", "internal static void CombatScriptGuardPromote(",
    };

    readonly StringBuilder _out = new StringBuilder();
    void Class(string head, string from, (string text, string fallback)[] members)
    {
        string missing = null;
        foreach (var m in members) if (m.text == null) missing = (missing == null ? "" : missing + "; ") + m.fallback.Split('\n')[0].Trim();
        _out.Append(head).Append("\n{\n");
        _out.Append("    public static readonly string Missing = ").Append(missing == null ? "null" : "\"" + from + ": not found — " + missing.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"").Append(";\n");
        foreach (var m in members)
            _out.Append(m.text ?? m.fallback + " => throw new InvalidOperationException(Missing);").Append("\n");
        _out.Append("}\n\n");
    }

    public override bool Execute()
    {
        try
        {
            _out.Append("// <auto-generated> by Tools/core-tests/srccut/SrcCut.cs from the brain files of this tree — do not edit\n#pragma warning disable\nusing System;\nusing System.Collections.Generic;\nusing System.Text;\n\nnamespace SrcCut\n{\n");
            // 1. AIBrain.CraftScript.cs — CraftScriptLoad after the step's rows are made (the load filter, fix-1) and the Loaded flag of
            //    CraftScriptPick's rows
            string cs = Read("AIBrain.CraftScript.cs");
            string tail = Between(cs, "catch (Exception e) { AIPlayerSpikeMod.LogError(\"① rules: loading the step's rows failed\", e); }", "\n    }\n");
            string loaded = Value(Between(cs, "private static void CraftScriptPick(", "\n    }\n") ?? "", "Loaded = ");
            Class("static partial class CraftScriptCut", "AIBrain.CraftScript.cs", new[]
            {
                (tail == null ? null : "    internal static void LoadTail(GoalSlot Goal, List<AICandidate> add, List<AICandidate> cands, HashSet<string> _csLoaded)\n    {" + tail + "\n    }",
                    "    internal static void LoadTail(GoalSlot Goal, List<AICandidate> add, List<AICandidate> cands, HashSet<string> _csLoaded)"),
                (loaded == null ? null : "    internal static bool RowLoaded(AICandidate c, HashSet<string> _csLoaded) => " + loaded + ";",
                    "    internal static bool RowLoaded(AICandidate c, HashSet<string> _csLoaded)"),
            });
            // 2. AIInventory.cs — what one bag slot counts as (Info, Quantity): an empty water can (amount 0) is one
            string inv = Read("AIInventory.cs");
            Class("static partial class AIInventory", "AIInventory.cs", new[]
            {
                (Member(inv, "internal static ObjectInfo Info(ContainedObjectsBuffer item)"), "    internal static ObjectInfo Info(ContainedObjectsBuffer item)"),
                (Member(inv, "internal static int Quantity(ContainedObjectsBuffer item)"), "    internal static int Quantity(ContainedObjectsBuffer item)"),
            });
            // 3. AICraft.cs — the main bag's count of an item after a craft (MainCount, read by CraftSkill's receipt)
            string craft = Read("AICraft.cs");
            Class("static partial class AICraft", "AICraft.cs", new[]
            {
                (Member(craft, "public static int MainCount(World world, Entity player, ObjectID item)"), "    public static int MainCount(World world, Entity player, ObjectID item)"),
            });
            // 4. AIInventoryMenu.cs — the bag slot a goal's store errand moves (ChestErrand's carried pick; unusedfix-8 결함 B: a store
            //    pinned to a slot moved another slot of the same item first)
            string menu = Read("AIInventoryMenu.cs");
            string pickLambda = Between(Member(menu, "private static AICandidate StoreRow(") ?? "", "var carried = Items(world, player).Find(", ");");
            Class("static partial class ChestErrandCut", "AIInventoryMenu.cs", new[]
            {
                (pickLambda == null ? null : "    internal static bool StoreCarried(World world, Entity player, AIGoal g, ObjectID it, MenuItem i) { var item = it; int slot = g.slot; return ((Func<MenuItem, bool>)(" + pickLambda + "))(i); }",
                    "    internal static bool StoreCarried(World world, Entity player, AIGoal g, ObjectID it, MenuItem i)"),
            });
            // 5. AISkill.cs — a step's end carried up into its parent's reason with its stop (Carry, CarryStop: core-tests WE2)
            string skill = Read("AISkill.cs");
            Class("partial class AISkill", "AISkill.cs", new[]
            {
                (Member(skill, "protected void CarryStop(AISkill child)")?.Replace("protected ", "internal "), "    internal void CarryStop(AISkill child)"),
                (Member(skill, "protected string Carry(AISkill child, string lead, string tail = \"\")")?.Replace("protected ", "internal "), "    internal string Carry(AISkill child, string lead, string tail = \"\")"),
            });
            _out.Append("}\n");
            // Compile the three actual step starts with controlled gate decisions and goal/plan state.
            string planner = Read("AIPlanner.cs");
            _out.Append("static partial class PlannerStartScene\n{\n");
            var enumText = System.Text.RegularExpressions.Regex.Match(planner, @"private enum StepStart\s*\{[^}]*\}");
            if (!enumText.Success) throw new InvalidDataException("Missing planner start outcomes");
            _out.AppendLine(enumText.Value);
            foreach (var entry in new[] { (planner, "DeferReceivedFirstStep"), (planner, "PreparePlannedStep"), (planner, "StartNextStep"),
                (Read("AIPlanner.StoreRoute.cs"), "IsPlannedTidy"), (Read("AIPlanner.StoreRoute.cs"), "TidyGate"),
                (Read("AIPlanner.CraftAsk.cs"), "StartMovedStep"), (Read("AIPlanner.Materials.cs"), "StartCurrentStep"), (Read("AIPlanner.Materials.cs"), "CoveredTakeGate") })
            {
                var declaration = System.Text.RegularExpressions.Regex.Match(entry.Item1, @"(?m)^\s*private\s+static\s+[^\r\n{;]+?\s+" + entry.Item2 + @"\(");
                var method = declaration.Success ? Member(entry.Item1, declaration.Value.TrimStart()) : null;
                _out.AppendLine(method ?? throw new InvalidDataException("Missing planner entry " + entry.Item2));
            }
            _out.Append("}\n");
            // Replay the actual sight query and state updates in a small ECS scene.
            string agents = Read("AIAgents.cs");
            string vision = Read("AIVision.cs");
            string mod = Read("AIPlayerSpikeMod.cs");
            _out.Append("namespace TeammateScene\n{\nusing Unity.Entities;\nusing UnityEngine;\nusing global::Unity.Mathematics;\n")
                .Append(vision.Substring(vision.IndexOf("public static class AIVision", StringComparison.Ordinal)))
                .Append("public static partial class AIPlayerSpikeMod {\n")
                .Append(Member(mod, "internal static State StateOf(")).Append("\n")
                .Append(Member(mod, "internal static bool IsAiPlayer(")).Append("\n")
                .Append(Member(mod, "internal static bool IsKnownAiPlayer(")).Append("\n")
                .Append(Member(mod, "internal static AIAgent AiAgentOf(")).Append("\n}\n")
                .Append("public partial class AIAgent {\n")
                .Append(Member(agents, "internal T Get<T>(")).Append("\n")
                .Append(Member(agents, "internal T Peek<T>(")).Append("\n}\n");
            foreach (string declaration in new[] { "public class SeenPlayer", "public static class AITeammates" })
            {
                string body = Between(agents, declaration, "\n}\n") ?? throw new InvalidOperationException(declaration);
                _out.Append(declaration).Append(body.Replace("Unity.Mathematics.", "global::Unity.Mathematics.")).Append("\n}\n");
            }
            _out.Append("}\n");
            // 희귀 자연 채집물 검수 중요-1 (2026-11-23): AIMemory.ScanFinds as it is and AIVision's rectangle test, on the find scene's
            // ECS stand-ins (FindScene.cs) — a find at the edge of the view is seen or not looked at, never missed while it stands
            string memory = Read("AIMemory.cs");
            string scan = Member(memory, "private static void ScanFinds(") ?? throw new InvalidOperationException("AIMemory.ScanFinds");
            string canSee = Member(vision, "internal static bool CanSee(float3 aiPos, float2 point, float2 h)") ?? throw new InvalidOperationException("AIVision.CanSee");
            string canSee1 = Member(vision, "public static bool CanSee(float3 aiPos, float2 point)") ?? throw new InvalidOperationException("AIVision.CanSee/2");
            _out.Append("namespace FindScene\n{\nusing Unity.Entities;\nusing Unity.Collections;\nusing Unity.Transforms;\nusing global::Unity.Mathematics;\n")
                .Append("public static partial class AIVision {\n").Append(canSee1).Append("\n").Append(canSee).Append("\n}\n")
                .Append("public static partial class AIMemory {\n").Append(scan).Append("\n}\n}\n");
            // 모드성능2 R1 P2 (design-2.md 3-①): the breakables' world scan (BreakablesSteps' entity loop) and AIFoodSource.Visible as
            // they are and as they were at 254a5837 (srccut/old-254a5837.txt), on the breakables scene's stand-ins (BrkScene.cs)
            {
                string gNow = Read("AIBrain.Candidates.Gather.cs"), bNow = Read("AIBase.cs");
                string oldText = File.ReadAllText(Path.Combine(Scripts, "..", "..", "..", "Tools", "core-tests", "srccut", "old-254a5837.txt")).Replace("\r\n", "\n");
                const string loopHead = "using (var ents = q.ToEntityArray(Unity.Collections.Allocator.Temp))\n                {";
                string loopNow = Between(gNow, loopHead, "\n                }\n                brk.Sort") ?? throw new InvalidOperationException("BreakablesSteps entity loop");
                string loopOld = Between(oldText, "//== breakables-loop\n", "\n//== food-visible") ?? throw new InvalidOperationException("old breakables loop");
                // the old scan's rows carry the two texts it built; the scan as it is builds none, so each fills its own list (BrkScene.Build)
                if (!loopOld.Contains("brk.Add(")) throw new InvalidOperationException("old breakables loop: brk.Add");
                loopOld = loopOld.Replace("brk.Add(", "brkOld.Add(");
                const string visHead = "public static List<(Entity e, ObjectID id, float3 pos, float dist, Info info, string how)> Visible(";
                string visNow = Member(bNow, visHead) ?? throw new InvalidOperationException("AIFoodSource.Visible");
                string visOld = Between(oldText, "//== food-visible\n", "\n//== end") ?? throw new InvalidOperationException("old Visible");
                _out.Append("namespace BrkScene\n{\nusing Unity.Entities;\nusing Unity.Collections;\nusing Unity.Transforms;\nusing global::Unity.Mathematics;\n")
                    .Append("public sealed partial class Build {\n")
                    .Append("    public void ScanNow(NativeArray<Entity> ents) { var em0 = server.EntityManager;\n").Append(loopNow).Append("\n    }\n")
                    .Append("    public void ScanOld(NativeArray<Entity> ents) { var em0 = server.EntityManager;\n").Append(loopOld).Append("\n    }\n}\n")
                    .Append("public static partial class FoodNow {\n").Append(visNow).Append("\n}\n")
                    .Append("public static partial class FoodOld {\n").Append(visOld).Append("\n}\n}\n");
            }
            // look → the report's chest lines: AIBase.NoteLooked / JustLooked and the chest rows, outside lines and area lines of
            // AIBase.StockFactsGather as they are (from the sorted pairs to the stations), with the whole AIChestAreas, on the look
            // report scene's stand-ins (LookReportScene.cs)
            {
                string lookBase = Read("AIBase.cs"), lookFacts = Read("AIBase.Facts.cs"), lookAreas = Read("AIChestAreas.cs");
                string lookNote = Member(lookBase, "internal static void NoteLooked(") ?? throw new InvalidOperationException("AIBase.NoteLooked");
                string lookJust = Member(lookBase, "internal static bool JustLooked(") ?? throw new InvalidOperationException("AIBase.JustLooked");
                string lookRows = Between(lookFacts, "        paired.Sort((a, b) => a.dist.CompareTo(b.dist));\n", "\n        // stations: 4-source union")
                    ?? throw new InvalidOperationException("AIBase.StockFactsGather chest rows");
                int lookOpen = lookAreas.IndexOf("public static class AIChestAreas", StringComparison.Ordinal);
                int lookBrace = lookOpen >= 0 ? lookAreas.IndexOf('{', lookOpen) : -1, lookClose = lookAreas.LastIndexOf('}');
                if (lookBrace < 0 || lookClose <= lookBrace) throw new InvalidOperationException("AIChestAreas body");
                _out.Append("namespace LookReportScene\n{\nusing System;\nusing System.Collections.Generic;\nusing global::Unity.Mathematics;\n")
                    .Append("public static partial class AIChestAreas\n{\n").Append(lookAreas.Substring(lookBrace + 1, lookClose - lookBrace - 1)).Append("\n}\n")
                    .Append("public static partial class AIBase\n{\n    ").Append(lookNote).Append("\n    ").Append(lookJust).Append("\n")
                    .Append("    internal static ReportStockFacts ChestRows(Facts f, List<(StockChest sc, ChestMem mem, float dist)> paired, float3 pos)\n    {\n        var stock = new ReportStockFacts { AsOfUnix = f.Unix };\n")
                    .Append(lookRows).Append("\n        return stock;\n    }\n}\n}\n");
            }
            // 상자-후보-기지밖 F1 (2026-11-26): AIInventoryMenu.ScriptChestErrand as it is, with AIInventory.OwnsGoal · GoalChestWhere ·
            // IsBaseWhere and AIChestAreas.GoalChest · IsArea, on the errand scene's stand-ins (ErrandScene.cs) — a bare store gets a base
            // chest's errand, and with sorting on no chest outside every base
            {
                string menuF = Read("AIInventoryMenu.cs"), invF = Read("AIInventory.cs"), areasF = Read("AIChestAreas.cs");
                string se = Member(menuF, "internal static AICandidate ScriptChestErrand(") ?? throw new InvalidOperationException("AIInventoryMenu.ScriptChestErrand");
                string takeFirst = Member(menuF, "private static AICandidate TakeFirst(") ?? throw new InvalidOperationException("AIInventoryMenu.TakeFirst");
                string errand = Member(menuF, "private static AICandidate ChestErrandCore(") ?? throw new InvalidOperationException("AIInventoryMenu.ChestErrandCore");
                // 기지 선택 (2026-11-26): its picked-base branch as it is
                string pbe = Member(menuF, "internal static AICandidate PickedBaseErrand(") ?? throw new InvalidOperationException("AIInventoryMenu.PickedBaseErrand");
                // 이동 재구축 3c-3: the chest order it takes (the failure memory's order, then the nearest) as it is
                string sco = Member(menuF, "internal static List<AIBase.ChestMem> ScriptChestOrder(") ?? throw new InvalidOperationException("AIInventoryMenu.ScriptChestOrder");
                string owns = Member(invF, "public static bool OwnsGoal(") ?? throw new InvalidOperationException("AIInventory.OwnsGoal");
                string gcw = Member(invF, "internal static string GoalChestWhere(") ?? throw new InvalidOperationException("AIInventory.GoalChestWhere");
                string ibw = Member(invF, "internal static bool IsBaseWhere(") ?? throw new InvalidOperationException("AIInventory.IsBaseWhere");
                string gch = Member(areasF, "public static bool GoalChest(") ?? throw new InvalidOperationException("AIChestAreas.GoalChest");
                string isa = Member(areasF, "public static bool IsArea(") ?? throw new InvalidOperationException("AIChestAreas.IsArea");
                // F1 검수 중요 1: AIBase.BaseRoomForStore as it is (made internal here for the scene) — a store naming a chest / an area keeps the old count
                string brs = Member(Read("AIBase.cs"), "static bool BaseRoomForStore(") ?? throw new InvalidOperationException("AIBase.BaseRoomForStore");
                // 기지 선택 검수 중요 1: AIBase.StoreChestFor as it is — the chest filter of AIBase.Candidates' store in view and walk to a remembered chest
                string scf = Member(Read("AIBase.cs"), "internal static bool StoreChestFor(") ?? throw new InvalidOperationException("AIBase.StoreChestFor");
                // 기지 선택 base 범위 (재검수 중요 A · B): AIInventory.ChestWhere as it is (the progress test the chest errand's row needs: the scene's
                // ChestErrand asks it, as AIInventoryMenu.ChestErrand drops a row that is no progress), AIBase.InMainBase and StoreRoomChests (the
                // old count's chests) as they are, AIChestAreas.Parse · Holds for its areas
                string baseF = Read("AIBase.cs");
                string scopeF = Read("AIInventory.StockScope.cs");
                string cw = Member(invF, "internal static bool ChestWhere(World world, Entity player, string where, AIBase.ChestMem chest") ?? throw new InvalidOperationException("AIInventory.ChestWhere");
                string tcbi = Member(scopeF, "internal static string TakeChestBaseId(") ?? throw new InvalidOperationException("AIInventory.TakeChestBaseId");
                string iatc = Member(scopeF, "internal static bool IsActiveTakeChest(") ?? throw new InvalidOperationException("AIInventory.IsActiveTakeChest");
                string imb = Member(baseF, "internal static bool InMainBase(") ?? throw new InvalidOperationException("AIBase.InMainBase");
                string src = Member(baseF, "internal static List<ChestMem> StoreRoomChests(") ?? throw new InvalidOperationException("AIBase.StoreRoomChests");
                // 보관base-통합 (2026-11-26): the one chest rule (AIInventory.BaseWhereChest, both forms), the one gate (AIInventory.AtBaseFor →
                // Core AIBaseStockTake.BaseGate) and AIBase.StoreAwayFromBase (the home walk / place line's 'outside the main base') as they are
                string bwc1 = Member(invF, "internal static bool BaseWhereChest(World world, Entity player, bool store") ?? throw new InvalidOperationException("AIInventory.BaseWhereChest(store)");
                string bwc2 = Member(invF, "internal static bool BaseWhereChest(World world, Entity player, AIGoal g") ?? throw new InvalidOperationException("AIInventory.BaseWhereChest(g)");
                string abf = Member(invF, "internal static bool AtBaseFor(") ?? throw new InvalidOperationException("AIInventory.AtBaseFor");
                // 보관base-통합 검수 사소 3 · 1: the chest rule with the goal's where (a base area keeps to its area) and AIBase.StoreSpotTiles (the
                // place line's boundary: the spot inside the main base's range) as they are
                string bwc3 = Member(invF, "internal static bool BaseWhereChest(World world, Entity player, bool store, string where") ?? throw new InvalidOperationException("AIInventory.BaseWhereChest(where)");
                string bah = Member(invF, "internal static bool BaseAreaHolds(") ?? throw new InvalidOperationException("AIInventory.BaseAreaHolds");
                string sst = Member(baseF, "internal static HashSet<int2> StoreSpotTiles(") ?? throw new InvalidOperationException("AIBase.StoreSpotTiles");
                string saw = Member(baseF, "internal static bool StoreAwayFromBase(") ?? throw new InvalidOperationException("AIBase.StoreAwayFromBase");
                string apar = Member(areasF, "public static bool Parse(string where, out int2 min, out int size)") ?? throw new InvalidOperationException("AIChestAreas.Parse");
                string ahol = Member(areasF, "public static bool Holds(") ?? throw new InvalidOperationException("AIChestAreas.Holds");
                _out.Append("namespace ErrandScene\n{\nusing global::Unity.Mathematics;\n")
                    .Append("public static partial class AIBase {\ninternal ").Append(brs).Append("\n").Append(scf).Append("\n").Append(imb).Append("\n").Append(src).Append("\n").Append(saw).Append("\n").Append(sst).Append("\n}\n")
                    .Append("public static partial class AIInventoryMenu {\n").Append(se).Append("\n").Append(takeFirst).Append("\n").Append(errand).Append("\n").Append(sco).Append("\n").Append(pbe).Append("\n}\n")
                    .Append("public static partial class AIInventory {\n").Append(owns).Append("\n").Append(gcw).Append("\n").Append(ibw).Append("\n").Append(tcbi).Append("\n").Append(iatc).Append("\n").Append(cw).Append("\n").Append(bwc1).Append("\n").Append(bwc2).Append("\n").Append(bwc3).Append("\n").Append(bah).Append("\n").Append(abf).Append("\n}\n")
                    .Append("public static partial class AIChestAreas {\n").Append(gch).Append("\n").Append(isa).Append("\n").Append(apar).Append("\n").Append(ahol).Append("\n}\n}\n");
            }
            // On the take scene's stand-ins (TakeScene.cs): AIBrain.CraftScript's take block note as it is (the try body after its first line) and the
            // tried take's other chests (TakeOthersWords · Seen),
            // AIBase.StoredRow · StoredChestOk · StoredChestKnown · TakeOrGo (and StoredRows · StoredTried when there) as they are, AIShare.PickByWay
            // and MaxPlans as they are
            {
                string csT = Read("AIBrain.CraftScript.cs"), baseT = Read("AIBase.cs"), depT = Read("AIShare.Deposits.cs");
                string note = Member(csT, "private static ChestBlock CandidateChestBlock(") ?? throw new InvalidOperationException("AIBrain.CraftScript CandidateChestBlock");
                string far = Member(csT, "private static string BuildFarTakeHint(") ?? throw new InvalidOperationException("AIBrain.CraftScript BuildFarTakeHint");
                string tow = Member(csT, "private static string TakeOthersWords(World server, Entity player, int2 skip, long nowUnix, string head, string itemName)") ?? throw new InvalidOperationException("AIBrain.CraftScript TakeOthersWords");
                string seenF = Member(csT, "private static string Seen(AIBase.ChestMem m, bool store, long nowUnix)") ?? throw new InvalidOperationException("AIBrain.CraftScript Seen");
                string sOk = Member(baseT, "static bool StoredChestOk(ChestMem c, ObjectID ci)") ?? throw new InvalidOperationException("AIBase.StoredChestOk");
                string sKnown = Member(baseT, "static bool StoredChestKnown(ObjectID ci)") ?? throw new InvalidOperationException("AIBase.StoredChestKnown");
                string sRow = Member(baseT, "internal static StoredChestRow StoredRow(ObjectID id, int x, int y, int n, bool routeCheck)") ?? throw new InvalidOperationException("AIBase.StoredRow");
                string sRows = Member(baseT, "static List<StoredChestRow> StoredRows(") ?? "", sTried = Member(baseT, "static bool StoredTried(StoredChestRow r)") ?? "";
                string tog = Member(baseT, "private static bool TakeOrGo(") ?? throw new InvalidOperationException("AIBase.TakeOrGo");
                string pbw = Member(depT, "internal static ShareChestSpot PickByWay(") ?? throw new InvalidOperationException("AIShare.PickByWay");
                var maxPlans = System.Text.RegularExpressions.Regex.Match(depT, @"public const int MaxPlans = \d+;");
                if (!maxPlans.Success) throw new InvalidOperationException("AIShare.MaxPlans");
                _out.Append("namespace TakeScene\n{\nusing global::Unity.Mathematics;\n")
                    .Append("public static partial class TakeNoteCut {\n").Append(note).Append("\n").Append(far)
                    .Append("\n").Append(tow).Append("\n").Append(seenF).Append("\n}\n")
                    .Append("public static partial class AIBase {\n").Append(sOk).Append("\n").Append(sRows).Append("\n").Append(sTried).Append("\n").Append(tog).Append("\n").Append(sKnown).Append("\n").Append(sRow).Append("\n}\n")
                    .Append("public static partial class AIShare {\n").Append(maxPlans.Value).Append("\n").Append(pbw).Append("\n}\n}\n");
            }
            // Whole production types, scoped to the trade scene's game API stand-ins.
            foreach (string file in new[] { "AIInventoryMove.cs", "AIMaintenance.Pending.cs" })
                _out.Append("namespace TradeScene {\n").Append(Read(file)).Append("\n}\n");
            // Real store-route, chest-report, deposit, and owed-store entry points on minimal game stand-ins (StoreRouteScene.cs).
            {
                string sr = Read("AIShare.StoreRoute.cs"), cr = Read("AIShare.ChestReport.cs"), dp = Read("AIShare.Deposits.cs"), ow = Read("AIShare.OwedStore.cs"), td = Read("AIShare.Tidy.cs"), pr = Read("AIPlanner.StoreRoute.cs"), ps = Read("AIPlanner.Share.cs"), ca = Read("AIChestAreas.cs");
                int caOpen = ca.IndexOf("public static class AIChestAreas", StringComparison.Ordinal);
                if (caOpen < 0) throw new InvalidOperationException("StoreRouteScene AIChestAreas");
                var roledMin = System.Text.RegularExpressions.Regex.Match(sr, @"public const long RoledMinMs = \d+;");
                var maxPlans = System.Text.RegularExpressions.Regex.Match(dp, @"public const int MaxPlans = \d+;");
                if (!roledMin.Success || !maxPlans.Success) throw new InvalidOperationException("StoreRouteScene constants");
                string[] srMembers = new[]
                {
                    "private static (List<SortChest> rows, ChestRoleTable roles, bool live) RoledFacts(",
                    "private static void RoledDrop(",
                    "private static bool RoledOn(",
                    "private static bool RoledDepositIn(",
                    "internal static bool StoreBase(",
                    "internal static string StoreItemName(",
                    "internal static ExpandResult StoreRouteExpand(",
                    "private static ExpandResult ExpandIn(",
                    "internal static string CodeStoreRepick(",
                    "public static bool StoreRoledChests(",
                    "public static bool StoreRoledChestsMain(",
                    "public static bool StoreRoledChestsFor(",
                    "private static bool StoreRoledChestsOf(",
                    "internal static bool SortFullAt(",
                };
                var sb = new StringBuilder();
                sb.Append("namespace StoreRouteScene\n{\nusing System;\nusing System.Collections.Generic;\nusing global::Unity.Mathematics;\npublic static partial class AIShare\n{\n")
                  .Append("    ").Append(roledMin.Value).Append("\n")
                  .Append("    public static int ChestRolesVer { get; private set; }\n")
                  .Append("    ").Append(maxPlans.Value).Append("\n")
                  .Append("    private static readonly Dictionary<string, (List<SortChest> rows, ChestRoleTable roles, bool live, int ver, long ms)> _roledAt = new Dictionary<string, (List<SortChest>, ChestRoleTable, bool, int, long)>(StringComparer.Ordinal);\n")
                  .Append("    private static readonly HashSet<string> _overSaid = new HashSet<string>(StringComparer.Ordinal);\n");
                foreach (var h in srMembers)
                    sb.Append(Member(sr, h) ?? throw new InvalidOperationException("StoreRouteScene " + h)).Append("\n");
                sb.Append(Member(cr, "public static void ChestSortTeamPrep(") ?? throw new InvalidOperationException("StoreRouteScene ChestSortTeamPrep")).Append("\n");
                sb.Append(Member(dp, "public static ShareChestSpot DepositChestIn(") ?? throw new InvalidOperationException("StoreRouteScene DepositChestIn")).Append("\n");
                sb.Append(Member(dp, "internal static ShareChestSpot DepositChestInInternal(") ?? throw new InvalidOperationException("StoreRouteScene DepositChestInInternal")).Append("\n");
                sb.Append(Member(dp, "internal static ShareChestSpot PickByWay(") ?? throw new InvalidOperationException("StoreRouteScene PickByWay")).Append("\n");
                sb.Append(Member(ow, "internal static OwedStorePick OwedStoreTurn(") ?? throw new InvalidOperationException("StoreRouteScene OwedStoreTurn")).Append("\n");
                sb.Append(Member(td, "private static void TidyItemSteps(") ?? throw new InvalidOperationException("StoreRouteScene TidyItemSteps")).Append("\n");
                sb.Append(Member(td, "private static ShareChestSpot TidyChest(") ?? throw new InvalidOperationException("StoreRouteScene TidyChest")).Append("\n");
                sb.Append("}\npublic static partial class AIPlanner\n{\n");
                sb.Append(Member(pr, "private static bool CodeStoreRecheck(") ?? throw new InvalidOperationException("StoreRouteScene CodeStoreRecheck")).Append("\n");
                sb.Append(Member(ps, "private static void SoftSide(") ?? throw new InvalidOperationException("StoreRouteScene SoftSide")).Append("\n");
                sb.Append("}\n").Append(ca.Substring(caOpen)).Append("\n}\n");
                _out.Append(sb);
            }
            // The bag rows of a store, the deposits and the carried list under a lock, and the step's lock check (BagLockScene.cs).
            {
                var sb = new StringBuilder("namespace BagLockScene\n{\nusing System;\nusing System.Collections.Generic;\npublic static partial class AIShare\n{\n");
                foreach (var (file, head) in new[]
                {
                    ("AIShare.BagTidy.cs", "private static Dictionary<ObjectID, int> TidyBag("),
                    ("AIShare.Tidy.cs", "private static List<(int id, int n)> AvailWallBagOf("),
                    ("AIShare.Tidy.cs", "private static List<TidyItem> ReadTidyItems("),
                    ("AIShare.Tidy.cs", "private static TidyItem TidyRowOf("),
                    ("AIShare.Deposits.cs", "public static int OwedCount("),
                    ("AIShare.Deposits.cs", "internal static int LockCap("),
                    ("AIShare.Deposits.cs", "public static List<PlanStep> DepositSteps("),
                    ("AIShare.StoreRoute.cs", "internal static string StoreItemName("),
                    ("AIShare.StoreRoute.cs", "internal static bool StoreSlotLacksItem("),
                    ("AIShare.ChestSortDefer.cs", "internal static void DeferLock("),
                    ("AIShare.ChestSortDefer.cs", "internal static List<PlanStep> DeferReturnSteps("),
                    ("AIShare.ChestSortDefer.cs", "private static void DeferRecount("),
                    ("AIShare.ChestSortDefer.cs", "internal static List<(string item, int n)> DeferDeposits("),
                    ("AIShare.ChestSortDefer.cs", "internal static bool DeferAny("),
                    ("AIShare.ChestSortDefer.cs", "internal static bool DeferCarriedOnly("),
                })
                    sb.Append(RequiredMember(file, head)).Append("\n");
                sb.Append("}\npublic static partial class AIPlanner\n{\n").Append(RequiredMember("AIPlanner.StoreRoute.cs", "private static bool LockRecheck(")).Append("\n")
                  .Append(RequiredMember("AIPlanner.StoreRoute.cs", "private static string StoreStepItem(")).Append("\n")
                  .Append(RequiredMember("AIPlanner.StoreRoute.cs", "internal static HashSet<string> LlmStoreItems(")).Append("\n}\n}\n");
                _out.Append(sb);
            }
            // The whole AIPlanner.UnusedCarry.cs, the match before a send (UnusedMatch), the lifted [안 씀], the deep thought's judgments (DeepGearApply · SalvageOk · DeepKeepConfirm), the report's bag slots a step names (PinSlots · SlotPinWhy) and the pins that follow their pieces (FollowPins, the salvage goal's own), the surface's gear question (UnusedGearGather), the base's chests for a deep thought (DeepStockGather) and the [안 씀] room check on minimal game stand-ins (UnusedTripScene.cs).
            _out.Append("namespace UnusedTripScene\n{\n")
                .Append(Read("AIPlanner.UnusedCarry.cs").Replace("using Unity.Entities;\n", "").Replace("using Unity.Mathematics;", "using global::Unity.Mathematics;"))
                .Append("\npublic static partial class AIShare\n{\n").Append(Member(Read("AIShare.Unused.cs"), "internal static void UnusedChestRoom(") ?? throw new InvalidOperationException("UnusedTripScene UnusedChestRoom"))
                .Append("\n}\npublic static partial class AIPlanner\n{\n").Append(RequiredMember("AIPlanner.Unused.cs", "internal static GearFacts UnusedMatch(")).Append("\n")
                .Append(RequiredMember("AIPlanner.Unused.cs", "private static void UnusedLook(")).Append("\n")
                .Append(RequiredMember("AIPlanner.Unused.cs", "internal static void DeepGearApply(")).Append("\n")
                .Append(RequiredMember("AIPlanner.Unused.cs", "internal static bool SalvageOk(")).Append("\n")
                .Append(RequiredMember("AIPlanner.Unused.cs", "private static string DeepKeepConfirm(")).Append("\n")
                .Append(RequiredMember("AIPlanner.Unused.cs", "private static UnusedGearDraft UnusedGearGather(")).Append("\n")
                .Append(RequiredMember("AIPlanner.Unused.cs", "private static DeepStockFacts DeepStockGather(")).Append("\n")
                .Append(RequiredMember("AIPlanner.cs", "private static Dictionary<int, SlotPin> BagSlotsNow(")).Append("\n")
                .Append(RequiredMember("AIPlanner.cs", "private static SlotPin SlotNow(")).Append("\n")
                .Append(RequiredMember("AIPlanner.cs", "private static void PinSlots(")).Append("\n")
                .Append(RequiredMember("AIPlanner.cs", "private static string SlotPinWhy(")).Append("\n")
                .Append(RequiredMember("AIPlanner.cs", "internal static void FollowPins(")).Append("\n")
                .Append(RequiredMember("AIPlanner.Unused.cs", "internal static void UnusedLifted(")).Append("\n}\npublic static partial class AIInventory\n{\n")
                .Append(RequiredMember("AIInventory.WatchSlots.cs", "internal static void PinReturned(")).Append("\n}\npublic static partial class AIMaintenance\n{\n");
            foreach (string head in new[] { "internal static bool IsBatchSalvage(", "private static bool ActiveSalvageTarget(", "private static SalvageEnd EndedFor(", "private static SalvageBatchPin PinAt(", "internal static void FollowPins(",
                "internal static bool InStation(", "internal static (int slot, int[] slots) SlotsShown(", "public static void PinSalvage(", "private static string PinWhy(", "private static string ResumeWhy(" })
                _out.Append(RequiredMember("AIMaintenance.Salvage.cs", head)).Append("\n");
            _out.Append("}\n}\n");
            // Real smelt confirmation, OrderBack, and GoalDone paths on minimal game stand-ins (SmeltScene.cs).
            {
                string sm = Read("AISmelt.cs");
                string[] smMembers = new[]
                {
                    "private static void Progress(",
                    "internal static void Confirmed(",
                    "private static BackFacts Back(",
                    "private static string BackKey(",
                    "private static SmeltBackEnd OrderBack(",
                    "private static bool PickWaitOver(",
                    "internal static PickPending PickupAfterStep(",
                    "internal static string ActiveStationKeyOrGoal(",
                    "public static bool GoalDone(",
                };
                var sb = new StringBuilder();
                sb.Append("namespace SmeltScene\n{\nusing System;\nusing System.Collections.Generic;\nusing global::Unity.Mathematics;\npublic static partial class AISmelt\n{\n");
                foreach (var h in smMembers)
                    sb.Append(Member(sm, h) ?? throw new InvalidOperationException("SmeltScene " + h)).Append("\n");
                sb.Append("}\n}\n");
                _out.Append(sb);
            }
            // Real AIFarmPlotBook (Note, Adopt, MakeBaseAt, BaseAt, Pick, Field, Spots, OutsideFarmRoom) and
            // AIBasePlan farm-zone helpers (ActiveMainRecord, IsFarmZone, InUsableFarmZone, FarmRecAt, InBaseOrFarm,
            // MainFarmZonePred, FarmRoomOfMain, FarmZonesOfMain, ZonesOfMain, FarmPlanAt) on minimal stand-ins (FarmPlotScene.cs).
            {
                string fpb = Read("AIFarmPlotBook.cs"), bpf = Read("AIBasePlan.Farm.cs");
                string[] bookMembers = new[]
                {
                    "public static bool Note(",
                    "static bool TryReadOccupancy(",
                    "public static void Adopt(",
                    "static List<ShareBase> BaseList(",
                    "private static Func<int2, int> MakeBaseAt(List<ShareBase> bases)",
                    "private static Func<int2, int> MakeBaseAt(List<ShareBase> bases, out Func<int2, bool> mainFarm)",
                    "public static int BaseAt(",
                    "public static AIFarmScope.Pick Pick(",
                    "public static List<int2> Field(int2 me)",
                    "public static List<int2> Field(int2 me, out AIFarmScope.Pick pick)",
                    "public static string OutsideFarmRoom(",
                    "public static Func<int2, bool> Spots(",
                };
                string[] planMembers = new[]
                {
                    "internal static BasePlanRecord ActiveMainRecord(",
                    "internal static bool IsFarmZone(",
                    "internal static bool InUsableFarmZone(",
                    "static BasePlanRecord FarmRecAt(",
                    "internal static bool InBaseOrFarm(",
                    "public static Func<Unity.Mathematics.int2, bool> MainFarmZonePred(",
                    "static IEnumerable<(int x1, int y1, int x2, int y2)> FarmRects(",
                    "public static Func<int, int, bool> FarmRoomOfMain(",
                    "public static List<(int x1, int y1, int x2, int y2)> FarmZonesOfMain(",
                    "static List<(int x1, int y1, int x2, int y2)> ZonesOfMain(",
                    "public static FarmPlanNow FarmPlanAt(",
                };
                var sb = new StringBuilder();
                sb.Append("namespace FarmPlotScene\n{\nusing System;\nusing System.Collections.Generic;\nusing global::Unity.Mathematics;\npublic static partial class AIFarmPlotBook\n{\n");
                foreach (var h in bookMembers)
                    sb.Append(Member(fpb, h) ?? throw new InvalidOperationException("FarmPlotScene book " + h)).Append("\n");
                sb.Append("}\npublic static partial class AIBasePlan\n{\n");
                foreach (var h in planMembers)
                {
                    string m = Member(bpf, h) ?? throw new InvalidOperationException("FarmPlotScene plan " + h);
                    sb.Append(m.Replace("Unity.Mathematics.", "global::Unity.Mathematics.")).Append("\n");
                }
                sb.Append("}\n}\n");
                _out.Append(sb);
            }
            // Real AIPlanner.PlanShortGather, WalkStepsReadOnly, and RunningDoneReadOnly on minimal stand-ins (PlanShortScene.cs).
            {
                string ps = Read("AIPlanner.PlanShort.cs");
                var sb = new StringBuilder();
                sb.Append("namespace PlanShortScene\n{\nusing System;\nusing System.Collections.Generic;\npublic static partial class AIPlanner\n{\n")
                  .Append(Member(ps, "internal static string PlanShortGather(") ?? throw new InvalidOperationException("PlanShortScene PlanShortGather")).Append("\n")
                  .Append(Member(ps, "private static List<PlanStep> WalkStepsReadOnly(") ?? throw new InvalidOperationException("PlanShortScene WalkStepsReadOnly")).Append("\n")
                  .Append(Member(ps, "private static long RunningDoneReadOnly(") ?? throw new InvalidOperationException("PlanShortScene RunningDoneReadOnly")).Append("\n")
                  .Append("}\n}\n");
                _out.Append(sb);
            }
            // Real AISkill, FollowSkill, and FastWalk caller sites (AIActions pickup / AIBody.Commands /ai goto) on minimal stand-ins (FollowTickScene.cs).
            {
                string sk = Read("AISkill.cs");
                int biIdx = sk.IndexOf("public struct BodyInput", StringComparison.Ordinal);
                if (biIdx < 0) throw new InvalidOperationException("FollowScene BodyInput");
                string skillBody = sk.Substring(biIdx);

                string ag = Read("AIAgents.cs");
                int fsIdx = ag.IndexOf("public class FollowSkill : AISkill", StringComparison.Ordinal);
                if (fsIdx < 0) throw new InvalidOperationException("FollowScene FollowSkill");
                int fsOpen = ag.IndexOf('{', fsIdx);
                int fsDepth = 0, fsEnd = -1;
                for (int k = fsOpen; k < ag.Length; k++)
                {
                    if (ag[k] == '{') fsDepth++;
                    else if (ag[k] == '}' && --fsDepth == 0) { fsEnd = k + 1; break; }
                }
                if (fsEnd < 0) throw new InvalidOperationException("FollowScene FollowSkill unbalanced");
                string followBody = ag.Substring(fsIdx, fsEnd - fsIdx).Replace("Unity.Mathematics.", "");

                string act = Read("AIActions.cs");
                string pickupExpr = Between(act, "[\"pickup\"] = new AIAction { Make = c => ", ", Stale = PickupStale }")
                    ?? throw new InvalidOperationException("FollowScene AIActions pickup");
                string cmds = Read("AIBody.Commands.cs");
                string gotoExpr = Between(cmds, "else if (parts.Length >= 4 && int.TryParse(parts[2], out int x) && int.TryParse(parts[3], out int z))\n                {\n                    StartSkill(server, player, ", ", now);")
                    ?? throw new InvalidOperationException("FollowScene AIBody.Commands goto");

                var sb = new StringBuilder();
                sb.Append("namespace FollowScene\n{\nusing System;\nusing System.Collections.Generic;\nusing global::Unity.Mathematics;\nusing Unity.Entities;\nusing Unity.Transforms;\nusing UnityEngine;\n")
                  .Append(skillBody).Append("\n")
                  .Append(followBody).Append("\n")
                  .Append("public sealed class PickupCand { public int2 tile; }\n")
                  .Append("public static class FastWalkCallerCut\n{\n")
                  .Append("    public static TunnelSkill MakePickup(int2 tile) { var c = new PickupCand { tile = tile }; return ").Append(pickupExpr).Append("; }\n")
                  .Append("    public static TunnelSkill MakeGotoCoords(int x, int z) => ").Append(gotoExpr).Append(";\n")
                  .Append("}\n}\n");
                _out.Append(sb);
            }
            // Real combat closeout production paths on minimal stand-ins (CombatCloseoutScene.cs).
            {
                string cb = Read("AIBrain.CombatScript.cs");
                string sk = Read("AICombatScriptSkill.cs");
                string mn = Read("AICombatScriptSkill.Many.cs");
                string sh = Read("AICombatScriptSkill.Shoot.cs");
                string fl = Read("AICombatScriptSkill.Flee.cs");
                string rg = Read("AICombatScriptSkill.Range.cs");
                string catOf = Member(cb, "private static CombatFightCategory CombatScriptCategoryOf(") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptCategoryOf");
                string manyTake = Member(cb, "private static void CombatScriptManyTake(") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptManyTake");
                string mineKeys = Member(cb, "private static List<CombatEntityKey> CombatScriptMineKeys(") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptMineKeys");
                string ncRec = Member(cb, "private static void CombatScriptCheckNonCombatRecovery(") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptCheckNonCombatRecovery");
                string newThreats = Member(cb, "private static void CombatScriptCheckNewThreatsFor(") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptCheckNewThreatsFor");
                string guardProm = Member(cb, "private static void CombatScriptObserveGuardPromote(") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptObserveGuardPromote");
                string guardAssign = Member(cb, "private static void CombatScriptAssignGuardTake(") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptAssignGuardTake");
                string applyTakeover = Member(cb, "private static void CombatScriptApplyTakeoverState(") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptApplyTakeoverState");
                string flightEndAt = Member(cb, "private static void CombatScriptFlightEndAt(") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptFlightEndAt");
                string rangedOpenAny1 = Member(cb, "internal static bool CombatScriptRangedOpenAny(float now)") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptRangedOpenAny/1");
                string rangedOpenAny2 = Member(cb, "internal static bool CombatScriptRangedOpenAny(AICombatSense.Reads sense, float now)") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptRangedOpenAny/2");
                string rangedOpenFoePub = Member(cb, "internal static bool CombatScriptRangedOpenFoe(") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptRangedOpenFoe");
                string rangedOpenFoePriv = Member(cb, "private static bool RangedOpenFoe(") ?? throw new InvalidOperationException("CombatCloseoutScene RangedOpenFoe");
                string leaveMethod = Member(cb, "private static CombatObserved CombatScriptLeave(") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptLeave");
                string emergencyAutoClear = Member(cb, "private static bool CombatScriptCheckEmergencyAutoClear(") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptCheckEmergencyAutoClear");
                string burstOutside = Between(cb, "        if (cause == CombatEndCause.OutsideStop && !fx.HandBack)\n        {\n", "\n        }\n        if (cause == CombatEndCause.Down)") ?? throw new InvalidOperationException("CombatCloseoutScene BurstOutside");
                string emergencyBackBody = Between(cb, "    private sealed class CombatEmergencyBackSkill : AISkill\n    {\n", "\n    }\n}") ?? throw new InvalidOperationException("CombatCloseoutScene CombatEmergencyBackSkill");
                string noteStuck = Member(cb, "internal static int NoteCombatStuckRepeat(") ?? throw new InvalidOperationException("CombatCloseoutScene NoteCombatStuckRepeat");
                string noteFleeLim = Member(cb, "internal static int NoteCombatFleeLimitRepeat(") ?? throw new InvalidOperationException("CombatCloseoutScene NoteCombatFleeLimitRepeat");
                string noteRecFlee = Member(cb, "internal static void CombatScriptNoteRecoveryFlee(") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptNoteRecoveryFlee");
                string gapStart = Member(cb, "private static void CombatScriptLogGapStart(") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptLogGapStart");
                string gapEnd = Member(cb, "private static void CombatScriptLogGapEnd(") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptLogGapEnd");
                const string obsTailHead = "        // Promote from NoThreatOnly only when a real targeting threat or an approved mate-guard target is present.\n";
                string obsTail = Between(cb, obsTailHead, "\n    }\n\n    private static void CombatScriptObserveGuardPromote(") ?? throw new InvalidOperationException("CombatCloseoutScene ObserveTail");
                string cleanTickGuard = Between(sk, "            using (AIFrameProf.S(\"combat.step\")) res = Step(server, player, now);\n", "\n            return res;") ?? throw new InvalidOperationException("CombatCloseoutScene CleanTickGuard");
                string noteClean = Member(sk, "private void NoteCleanAttackTick(") ?? throw new InvalidOperationException("CombatCloseoutScene NoteCleanAttackTick");
                string resolveBoss = Member(sk, "private static string ResolveBossName(") ?? throw new InvalidOperationException("CombatCloseoutScene ResolveBossName");
                string bossBlocked = Member(sk, "private void CheckBossBlockedReport(") ?? throw new InvalidOperationException("CombatCloseoutScene CheckBossBlockedReport");
                string hasRealThreat = Member(sk, "private bool HasRealThreatForNoThreat(") ?? throw new InvalidOperationException("CombatCloseoutScene HasRealThreatForNoThreat");
                string noThreatStep = Member(sk, "private BodyInput NoThreatHurtStep(") ?? throw new InvalidOperationException("CombatCloseoutScene NoThreatHurtStep");
                string ensureClk = Member(sk, "private void EnsureEngageClock(") ?? throw new InvalidOperationException("CombatCloseoutScene EnsureEngageClock");
                string endGuard = Member(sk, "private BodyInput EndGuardHelp(") ?? throw new InvalidOperationException("CombatCloseoutScene EndGuardHelp");
                string guardBroken = Member(sk, "private bool GuardCurrentWeaponBroken(") ?? throw new InvalidOperationException("CombatCloseoutScene GuardCurrentWeaponBroken");
                string guardWeapons = Member(sk, "private string GuardCheckWeapons(") ?? throw new InvalidOperationException("CombatCloseoutScene GuardCheckWeapons");
                string guardStep = Member(sk, "private bool GuardOnlyStep(") ?? throw new InvalidOperationException("CombatCloseoutScene GuardOnlyStep");
                string guardRange = Member(sk, "private static bool InSelfDefenceRange(") ?? throw new InvalidOperationException("CombatCloseoutScene InSelfDefenceRange");
                string guardFollow = Member(sk, "private void GuardFollowPromotion(") ?? throw new InvalidOperationException("CombatCloseoutScene GuardFollowPromotion");
                string walksIn = Member(sk, "private bool WalksIn(") ?? throw new InvalidOperationException("CombatCloseoutScene WalksIn");
                string oneHitOf = Member(mn, "private int OneHitOf(") ?? throw new InvalidOperationException("CombatCloseoutScene OneHitOf");
                // the guard fight's target, its change, a help that failed and the quiet; the breach executor stays a stand-in here
                string gaSrc = Read("AICombatScriptSkill.GuardApproach.cs");
                var guardTarget = new StringBuilder();
                foreach (var head in new[]
                {
                    "private List<AICombatSense.Foe> GuardHelpables(", "private AICombatSense.Foe GuardSettle(", "private void GuardLeaveHeld(", "private bool GuardSwitch(",
                    "private bool GuardRecheck(", "private void ClearFoeBoundState(", "private void GuardDrop(", "private BodyInput GuardFail(",
                    "private BodyInput GuardQuietInput(", "private void GuardQuietEnd(", "private BodyInput GuardHandInput(",
                })
                    guardTarget.Append(Member(gaSrc, head) ?? throw new InvalidOperationException("CombatCloseoutScene " + head)).Append("\n");
                var guardBrain = new StringBuilder();
                foreach (var head in GuardBrainHeads)
                    guardBrain.Append(Member(cb, head) ?? throw new InvalidOperationException("CombatCloseoutScene " + head)).Append("\n");
                string allKilled = Member(cb, "private static bool CombatScriptAllKilled(") ?? throw new InvalidOperationException("CombatCloseoutScene CombatScriptAllKilled");
                string mateInView = Member(Read("AIEdge.Reach.cs"), "internal static bool MateThreatInView(") ?? throw new InvalidOperationException("CombatCloseoutScene MateThreatInView");
                string noThreatFront = Between(sk, "        // NoThreatHurt runs ahead of both 1:1 Fight and ManyFight; only a real targeting threat or approved guard target cancels it.\n", "\n        if (HoldRetryGo(") ?? throw new InvalidOperationException("CombatCloseoutScene NoThreatFront");
                string fightEscOrder = Between(sk, "        if (!_st.GuardOnly)\n        {\n            string noArm = _st.Ranged ? KeepRanged(server, player, sense, target, now) : KeepWeapon(server, player, target, now);\n            if (noArm != null) return Leave(server, player, sense, target, \"무기 — \" + noArm, now);\n        }\n", "\n        // 2b: the eat") ?? throw new InvalidOperationException("CombatCloseoutScene FightEscapeOrder");
                string meleeFightBody = Between(sk, "        if (_st.Ranged && !commit) return ShootFight(server, player, now, sense, target, eat, hurt, commit, safeCombat);\n", "\n    }\n\n    // Shared 15s stuck handler") ?? throw new InvalidOperationException("CombatCloseoutScene MeleeFightBody");
                string manyEscOrder = Between(mn, "        // the escape rows with the other threats (3.10)\n", "\n        var eat = EatStep(") ?? throw new InvalidOperationException("CombatCloseoutScene ManyEscapeOrder");
                string keepRanged5 = Member(sh, "private string KeepRanged(World server, Entity player, AICombatSense.Reads sense, AICombatSense.Foe target, float now)") ?? throw new InvalidOperationException("CombatCloseoutScene KeepRanged/5");
                string keepRanged6 = Member(sh, "private string KeepRanged(World server, Entity player, AICombatSense.Reads sense, AICombatSense.Foe target, float now, out bool weaponLost)") ?? throw new InvalidOperationException("CombatCloseoutScene KeepRanged/6");
                string tryKiteBreak = Member(sk, "private bool TryKiteBreakLeave(") ?? throw new InvalidOperationException("CombatCloseoutScene TryKiteBreakLeave");
                string resetFightOn = Member(sk, "private void ResetFightOnClocks(") ?? throw new InvalidOperationException("CombatCloseoutScene ResetFightOnClocks");
                string recordCannotFleeAns = Member(sk, "private void RecordCannotFleeAnswer(") ?? throw new InvalidOperationException("CombatCloseoutScene RecordCannotFleeAnswer");
                string cannotFleeAns = Member(sk, "private BodyInput CannotFleeAnswer(") ?? throw new InvalidOperationException("CombatCloseoutScene CannotFleeAnswer");
                string shootFight = Member(sh, "private BodyInput ShootFight(") ?? throw new InvalidOperationException("CombatCloseoutScene ShootFight");
                string shooter = Member(rg, "internal static bool Shooter(") ?? throw new InvalidOperationException("CombatCloseoutScene Shooter");
                string fleeCannot = Member(fl, "private BodyInput FleeCannot(") ?? throw new InvalidOperationException("CombatCloseoutScene FleeCannot");
                string handleFleeLim = Member(fl, "private BodyInput HandleFleeLimit(") ?? throw new InvalidOperationException("CombatCloseoutScene HandleFleeLimit");
                string fleeClk = Member(fl, "private void FleeCannotClock(") ?? throw new InvalidOperationException("CombatCloseoutScene FleeCannotClock");
                string ccBossFleeHelpers = RequiredMember("AICombatScriptSkill.Many.cs", "private bool BossFleeEscapeDir(") + "\n"
                    + RequiredMember("AICombatScriptSkill.Many.cs", "private static bool IsBossFleeBlockingMeleeAdd(") + "\n"
                    + RequiredMember("AICombatScriptSkill.Many.cs", "private bool HasValidBossFleeMeleeArm(");
                var sb = new StringBuilder();
                sb.Append("namespace CombatCloseoutScene\n{\nusing System;\nusing System.Collections.Generic;\nusing global::Unity.Mathematics;\npublic static partial class AIBrain\n{\n")
                  .Append("    private static float _rangedOpenSaidAt = -99f;\n")
                  .Append(catOf).Append("\n")
                  .Append(manyTake).Append("\n")
                  .Append(mineKeys).Append("\n")
                  .Append(ncRec).Append("\n")
                  .Append(newThreats).Append("\n")
                  .Append(guardProm).Append("\n")
                  .Append(guardAssign).Append("\n")
                  .Append(guardBrain)
                  .Append(allKilled).Append("\n")
                  .Append("    public static bool AllKilled(CombatScriptRun run) => CombatScriptAllKilled(run, run.St);\n")
                  .Append(applyTakeover).Append("\n")
                  .Append(flightEndAt).Append("\n")
                  .Append(rangedOpenAny1).Append("\n")
                  .Append(rangedOpenAny2).Append("\n")
                  .Append(rangedOpenFoePub).Append("\n")
                  .Append(rangedOpenFoePriv).Append("\n")
                  .Append(leaveMethod).Append("\n")
                  .Append(emergencyAutoClear).Append("\n")
                  .Append(noteStuck).Append("\n")
                  .Append(noteFleeLim).Append("\n")
                  .Append(noteRecFlee).Append("\n")
                  .Append(gapStart).Append("\n")
                  .Append(gapEnd).Append("\n")
                  .Append("    public static void LogGapStart(CombatScriptRun run, int fightN, float now, string skillName) => CombatScriptLogGapStart(run, fightN, now, skillName);\n")
                  .Append("    public static void LogGapEnd(CombatScriptRun run, int fightN, float now) => CombatScriptLogGapEnd(run, fightN, now);\n")
                  .Append("    internal static CombatObserved ObserveTail(World server, Entity player, float now, CombatScriptRun run, bool taking, List<(Entity e, ObjectID id, float3 pos, float dist)> guardFoes)\n    {\n        Time.frameCount++;\n        var em = server.EntityManager;\n")
                  .Append(obsTailHead).Append(obsTail).Append("\n    }\n")
                  .Append("    public static CombatObserved RunCombatScriptLeave(World server, Entity player, float now, CombatScriptRun run, bool taking, CombatSafety safety, bool retakeWaits)\n        => CombatScriptLeave(server, player, now, run, taking, safety, retakeWaits);\n")
                  .Append("    public static void RecordOutsideStopBurst(CombatScriptRun run, float now)\n    {\n        var st = run.St;\n        var cause = CombatEndCause.OutsideStop;\n        var fx = st.ApplyEnd(cause, CombatScriptParams.Default, now, \"외부 중단\");\n        if (cause == CombatEndCause.OutsideStop && !fx.HandBack)\n        {\n")
                  .Append(burstOutside).Append("\n        }\n    }\n")
                  .Append("    public sealed class CombatEmergencyBackSkill : AISkill\n    {\n")
                  .Append(emergencyBackBody).Append("\n    }\n")
                  .Append("}\npublic sealed partial class CombatScriptSkill\n{\n")
                  .Append(noteClean).Append("\n")
                  .Append("    public void RunCleanAttackTickGuard(float now)\n    {\n")
                  .Append(cleanTickGuard).Append("\n    }\n")
                  .Append(resolveBoss).Append("\n")
                  .Append(bossBlocked).Append("\n")
                  .Append(hasRealThreat).Append("\n")
                  .Append(noThreatStep).Append("\n")
                  .Append(ensureClk).Append("\n")
                  .Append(endGuard).Append("\n")
                  .Append(guardBroken).Append("\n")
                  .Append(guardWeapons).Append("\n")
                  .Append(guardStep).Append("\n")
                  .Append(guardRange).Append("\n")
                  .Append(guardFollow).Append("\n")
                  .Append(walksIn).Append("\n")
                  .Append(oneHitOf).Append("\n")
                  .Append(guardTarget)
                  .Append(keepRanged5).Append("\n")
                  .Append(keepRanged6).Append("\n")
                  .Append(tryKiteBreak).Append("\n")
                  .Append(resetFightOn).Append("\n")
                  .Append(recordCannotFleeAns).Append("\n")
                  .Append(cannotFleeAns).Append("\n")
                  .Append(shootFight).Append("\n")
                  .Append(shooter).Append("\n")
                  .Append(fleeCannot).Append("\n")
                  .Append(handleFleeLim).Append("\n")
                  .Append(fleeClk).Append("\n")
                  .Append(ccBossFleeHelpers).Append("\n")
                  .Append("    public BodyInput? RunNoThreatFront(World server, Entity player, AICombatSense.Reads sense, AICombatSense.Foe target, float now)\n    {\n        var P = CombatScriptParams.Default;\n")
                  .Append(noThreatFront).Append("\n        return null;\n    }\n")
                  .Append("    public BodyInput RunFightEscapeOrder(World server, Entity player, AICombatSense.Reads sense, AICombatSense.Foe target, float now)\n    {\n        var P = CombatScriptParams.Default;\n")
                  .Append(fightEscOrder).Append("\n        return BodyInput.Idle;\n    }\n")
                  .Append("    public BodyInput RunManyEscapeOrder(World server, Entity player, AICombatSense.Reads sense, AICombatSense.Foe target, float now)\n    {\n        var P = CombatScriptParams.Default;\n")
                  .Append(manyEscOrder).Append("\n        return BodyInput.Idle;\n    }\n")
                  .Append("    public BodyInput RunFirstMeleeInput(World server, Entity player, AICombatSense.Reads sense, AICombatSense.Foe target, EatOut eat, float now)\n    {\n        var P = CombatScriptParams.Default;\n        var em = server.EntityManager;\n        bool commit = false, hurt = false;\n        object cview = null; int chargeN = 0;\n")
                  .Append(meleeFightBody).Append("\n    }\n")
                  .Append("    public BodyInput RunFirstRangedInput(World server, Entity player, AICombatSense.Reads sense, AICombatSense.Foe target, EatOut eat, float now)\n        => ShootFight(server, player, now, sense, target, eat, false, false);\n")
                  .Append("}\npublic static partial class AIEdge\n{\n").Append(mateInView).Append("\n}\n}\n");
                _out.Append(sb);
            }
            string stepScript = Read("AIBrain.StepScript.cs");
            var blocked = System.Text.RegularExpressions.Regex.Matches(stepScript, @"(?m)^    private static bool StepScriptBlockedByCombat => [^;]+;");
            if (blocked.Count != 1) throw new InvalidDataException("AIBrain.StepScript.cs: expected one StepScriptBlockedByCombat, found " + blocked.Count);

            // Actual running and idle watches, preparation gate, defence and hazard handling (CombatGuardScene).
            {
                string cb = Read("AIBrain.CombatScript.cs");
                string sk = Read("AICombatScriptSkill.cs");
                string hz = Read("AIHazardStepSkill.cs");
                string tick = RequiredMember("AIBrain.Loop.cs", "public static void Tick(");
                const string watchStart = "        if (!running && !_needCall)";
                string watch = Between(tick, watchStart, "\n        if (AIEdge.PlanActive)") ?? throw new InvalidOperationException("CombatGuardScene Tick watch");
                string combatGate = Between(tick, "        CombatTrack(now, _inCombat, \"적이 범위 밖\");\n", "\n        if (autoTidyActive) return;\n")
                    ?? throw new InvalidOperationException("CombatGuardScene Tick combat takeover");
                string noGoalWatch = RequiredMember("AIBrain.Loop.cs", "private static void NoGoalWatch(");
                string begin = RequiredMember("AIBrain.Loop.Cycle.cs", "private static void BeginPreparation(");
                string complete = RequiredMember("AIBrain.Loop.Cycle.cs", "private static IEnumerable<int> CompletePreparationSteps(");
                string idleHold = RequiredMember("AIBrain.Loop.cs", "private static bool IdleHold(");
                string tryBegin = RequiredMember("AIBrain.Loop.cs", "private static void TryBeginPreparation(");
                string wake = RequiredMember("AIBrain.cs", "internal static void WakeNoneIssue(");
                string threat = RequiredMember("AIBrain.cs", "private static void WakeThreatIssue(");
                string consume = RequiredMember("AIBrain.cs", "private static void ConsumeCombatIssue(");
                string sdMethod = RequiredMember("AIBrain.Loop.Motion.cs", "private static bool SelfDefence(");
                string sdEnd = RequiredMember("AIBrain.Loop.Motion.cs", "internal static void SelfDefenceEnd(");
                string cancel = RequiredMember("AIBrain.cs", "internal static void CancelPendingChoices(");
                string takeover = RequiredMember("AIBrain.CombatScript.cs", "private static void CombatScriptCancelPendingChoices(");
                string closeNoThreat = Between(cb, "        if (o.CloseModeNoThreat)\n        {\n", "\n        }\n        if (o.EmergencyBack)") ?? throw new InvalidOperationException("CombatGuardScene CloseModeNoThreat");
                string ncHasThreat = RequiredMember("AIBrain.CombatScript.cs", "private static bool CombatScriptHasAnyThreat(");
                string ncFloorNear = RequiredMember("AIBrain.CombatScript.cs", "private static bool HasDamageFloorNear(");
                string ncHazardTick = RequiredMember("AIBrain.CombatScript.cs", "private static bool NonCombatHazardTick(");
                string ncRangedFoePub = RequiredMember("AIBrain.CombatScript.cs", "internal static bool CombatScriptRangedOpenFoe(");
                string ncRangedFoePriv = RequiredMember("AIBrain.CombatScript.cs", "private static bool RangedOpenFoe(");
                string ncShooter = RequiredMember("AICombatScriptSkill.Range.cs", "internal static bool Shooter(");
                const string nthDoneHead = "        AIPlayerSpikeMod.Log($\"COMBAT-SCRIPT hazard-step done";
                string nthDoneTail = Between(sk, nthDoneHead, "\n        return EndSelf(CombatSelfEnd.ModeEnded, \"무위협 피격 정리 뒤 비전투 복귀\");") ?? throw new InvalidOperationException("CombatGuardScene NoThreatDone");
                string healing = RequiredMember("AIBrain.Candidates.Food.cs", "public void Healing(");
                string hzBody = Between(hz, "public sealed class HazardStepSkill : AISkill\n{", "\n}\n") ?? throw new InvalidOperationException("HazardSkillScene HazardStepSkill");
                string walkOnGround = Member(sk, "internal static float2 WalkOnGround(") ?? throw new InvalidOperationException("HazardSkillScene WalkOnGround");
                var sb = new StringBuilder();
                sb.Append("namespace CombatGuardScene\n{\nusing System;\nusing System.Collections.Generic;\nusing System.Text;\nusing global::Unity.Mathematics;\npublic static partial class AIBrain\n{\n")
                  .Append(blocked[0].Value).Append("\n")
                  .Append(wake).Append("\n").Append(threat).Append("\n").Append(consume).Append("\n")
                  .Append(begin).Append("\n").Append(complete).Append("\n")
                  .Append("    public static void RunBeginPreparation(World server, Entity player, float now, string trigger, bool emergency, bool breach) => BeginPreparation(server, player, now, trigger, emergency, breach);\n")
                  .Append("    public static IEnumerable<int> RunCompletePreparation(World server, Entity player, float now, Preparation prepared) => CompletePreparationSteps(server, player, now, prepared);\n")
                  .Append(noGoalWatch).Append("\n").Append(idleHold).Append("\n").Append(tryBegin).Append("\n")
                  .Append("    public static void RunIdleWatchAndPrepare(World server, Entity player, float now, int hpNow, bool running = false)\n    {\n")
                  .Append(watchStart).Append(watch).Append("\n").Append(combatGate).Append("\n")
                  .Append("        if (S.Preparation == null) TryBeginPreparation(server, player, now, running, false);\n    }\n")
                  .Append(sdMethod).Append("\n").Append(sdEnd).Append("\n")
                  .Append(cancel).Append("\n").Append(takeover).Append("\n")
                  .Append("    public static void RunCombatScriptCancelPendingChoices(CombatScriptState st) => CombatScriptCancelPendingChoices(st);\n")
                  .Append("    public static bool CallSelfDefence(World server, Entity player, float now) => SelfDefence(server, player, now);\n")
                  .Append(ncRangedFoePub).Append("\n")
                  .Append(ncRangedFoePriv).Append("\n")
                  .Append(ncHasThreat).Append("\n")
                  .Append(ncFloorNear).Append("\n")
                  .Append(ncHazardTick).Append("\n")
                  .Append("    public static bool CallNonCombatHazardTick(World server, Entity player, float now) => NonCombatHazardTick(server, player, now);\n")
                  .Append("    public static void RunCloseModeNoThreat(World server, Entity player, float now, bool noThreatCooling)\n    {\n        var run = ActiveRun; var st = run.St; var i = new CombatHookIn { NoThreatCooling = noThreatCooling };\n")
                  .Append(closeNoThreat).Append("\n    }\n")
                  .Append("    public static void RunNoThreatDone(float now)\n    {\n        var _st = ActiveRun.St; var P = CombatScriptParams.Default; var _nth = new NoThreatStepState();\n")
                  .Append(nthDoneHead).Append(nthDoneTail).Append("\n    }\n")
                  .Append("    public sealed partial class CandBuild\n    {\n")
                  .Append(healing).Append("\n")
                  .Append("    }\n")
                  .Append("}\npublic static class CombatScriptSkill\n{\n")
                  .Append(ncShooter).Append("\n")
                  .Append("}\n}\n")
                  .Append("namespace HazardSkillScene\n{\nusing System;\nusing System.Collections.Generic;\nusing global::Unity.Mathematics;\npublic sealed partial class HazardStepSkill : AISkill\n{")
                  .Append(hzBody).Append("\n}\npublic static partial class CombatScriptSkill\n{\n")
                  .Append(walkOnGround.Replace("WalkOnGround(", "RealWalkOnGround(")).Append("\n}\npublic static partial class AIBrain\n{\n")
                  .Append(RequiredMember("AIBrain.CombatScript.cs", "internal static float2 FilterNonCombatProjectileMove(")).Append("\n}\n}\n");
                _out.Append(sb);
            }
            // Real guard fight: the whole AICombatScriptSkill.GuardApproach.cs (target, change, failure, quiet, breach executor), GuardOnlyStep and its
            // place in Fight, the shift to the many body, the observation's mate-guard part, EndGuardHelp, PendingBaseWallBook, and
            // AIBrain.OnSkillEnded extracted verbatim on minimal game stand-ins (GuardApproachScene.cs).
            {
                string ga = Read("AICombatScriptSkill.GuardApproach.cs");
                int gaOpen = ga.IndexOf("public sealed partial class CombatScriptSkill", StringComparison.Ordinal);
                int gaBrace = gaOpen >= 0 ? ga.IndexOf('{', gaOpen) : -1;
                int gaClose = ga.LastIndexOf('}');
                if (gaBrace < 0 || gaClose <= gaBrace) throw new InvalidOperationException("GuardApproachScene GuardApproach body");
                string gaBody = ga.Substring(gaBrace + 1, gaClose - gaBrace - 1);

                string sk = Read("AICombatScriptSkill.cs");
                string endGuard = Member(sk, "private BodyInput EndGuardHelp(") ?? throw new InvalidOperationException("GuardApproachScene EndGuardHelp");
                string guardStep = Member(sk, "private bool GuardOnlyStep(") ?? throw new InvalidOperationException("GuardApproachScene GuardOnlyStep");
                string guardBroken = Member(sk, "private bool GuardCurrentWeaponBroken(") ?? throw new InvalidOperationException("GuardApproachScene GuardCurrentWeaponBroken");
                string guardWeapons = Member(sk, "private string GuardCheckWeapons(") ?? throw new InvalidOperationException("GuardApproachScene GuardCheckWeapons");
                string resetFightOnGa = Member(sk, "private void ResetFightOnClocks(") ?? throw new InvalidOperationException("GuardApproachScene ResetFightOnClocks");
                var guardSkill = new StringBuilder();
                foreach (var head in new[]
                {
                    "private static bool InSelfDefenceRange(", "private void SuppressFailedGuardEnd(", "private BodyInput HandleGuardApproachFail(", "private void ClearLocalDetour(",
                    "private AICombatSense.Foe TargetForFight(", "private void GuardFollowPromotion(", "private bool WalksIn(", "private float2 WalkToAttack(",
                    "private void PauseQuietClockForDetour(",
                })
                    guardSkill.Append(Member(sk, head) ?? throw new InvalidOperationException("GuardApproachScene " + head)).Append("\n");
                const string fightGuardHead = "        if (_st.GuardOnly && target != null && target.E != AIBrain.CombatScriptHeld) target = null;";
                string fightGuard = Between(sk, fightGuardHead, "\n        // P1a (3.5.1-4): the flight tried again") ?? throw new InvalidOperationException("GuardApproachScene Fight guard part");

                string bw = Read("AIBrain.BaseWalls.cs");
                int pbStart = bw.IndexOf("internal static class PendingBaseWallBook", StringComparison.Ordinal);
                if (pbStart < 0) throw new InvalidOperationException("GuardApproachScene PendingBaseWallBook");
                string pbBody = bw.Substring(pbStart);

                string mn = Read("AICombatScriptSkill.Many.cs");
                string manyGuardBody = Between(mn, "        ManyThreats(server, player, now, sense, hurt);\n", "\n        // ---- the frame")
                    ?? throw new InvalidOperationException("GuardApproachScene ManyFight guard body");
                string manyThreatLoop = Between(mn, "        foreach (var f in sense.Foes)\n        {\n", "\n            t.LineOpen = ManyLineOpen(")
                    ?? throw new InvalidOperationException("GuardApproachScene ManyThreats loop");

                string manyShift = Member(mn, "private bool ManyShiftSeen(") ?? throw new InvalidOperationException("GuardApproachScene ManyShiftSeen");
                string oneMelee = Member(mn, "private bool OneMelee(") ?? throw new InvalidOperationException("GuardApproachScene OneMelee");
                string manyStart = RequiredMember("AICombatScriptSkill.Many.cs", "private void ManyStart(");
                string gaBossFleeHelpers = RequiredMember("AICombatScriptSkill.Many.cs", "private bool BossFleeManyActive(") + "\n"
                    + RequiredMember("AICombatScriptSkill.Many.cs", "private bool BossFleeEscapeDir(") + "\n"
                    + RequiredMember("AICombatScriptSkill.Many.cs", "private static bool IsBossFleeBlockingMeleeAdd(") + "\n"
                    + RequiredMember("AICombatScriptSkill.Many.cs", "private bool HasValidBossFleeCounterArm(") + "\n"
                    + RequiredMember("AICombatScriptSkill.Many.cs", "private bool HasValidBossFleeMeleeArm(") + "\n"
                    + RequiredMember("AICombatScriptSkill.Many.cs", "private static bool BossBlocksLineToTarget(");
                // the many body's frame to the input it returns; the scene sees whom it fights (Fights)
                const string manyTargetEnd = "        // the switches (3.6)\n";
                string manyFrame = Between(mn, "        // ---- the frame\n", "\n    }\n\n    // the threats of this frame (design 3.1)") ?? throw new InvalidOperationException("GuardApproachScene many frame");
                if (!manyFrame.Contains(manyTargetEnd)) throw new InvalidOperationException("GuardApproachScene many target");
                manyFrame = manyFrame.Replace(manyTargetEnd, "        Fights = tf;\n" + manyTargetEnd);
                string manyHits = RequiredMember("AICombatScriptSkill.Many.cs", "private int OneHitOf(") + "\n" + RequiredMember("AICombatScriptSkill.Many.cs", "private void TellsNow(");
                // passing a boss: the one walk of the bodies, and the flight's frame of it
                string passBy = RequiredMember("AICombatScriptSkill.cs", "private bool TryPassByBossDodge(") + "\n" + RequiredMember("AICombatScriptSkill.cs", "private float2 PassByWalk(");
                string fleePass = Between(Read("AICombatScriptSkill.Flee.cs"), "        if (bossPassBy && now - _fStartAt < limit)\n        {\n", "\n        }\n        switch (AICombatFlee.EndStep(") ?? throw new InvalidOperationException("GuardApproachScene flight pass-by");
                // the one reading of the attacks foretold near me, and the non-combat step on it beside the scene's stand-in of the same name
                string readTells = RequiredMember("AIBrain.CombatScript.cs", "internal static void ReadTells(") + "\n"
                    + RequiredMember("AIBrain.CombatScript.cs", "internal static bool TryReadNonCombatTellSidestep(").Replace("TryReadNonCombatTellSidestep(", "RealTellSidestep(");
                string chargeOn = RequiredMember("AICombatScriptSkill.Commit.cs", "internal static bool ChargeOn(");
                string kiteLineShut = Member(Read("AICombatScriptSkill.Shoot.cs"), "private void UpdateKiteLineShut(") ?? throw new InvalidOperationException("GuardApproachScene UpdateKiteLineShut");

                // the shot's dodge and the rule of a step while a shot comes: the whole AICombatScriptSkill.Range.cs. The scene stands before the two
                // it may answer itself (RangeDodge, RangeKeepsClear).
                string rgSrc = Read("AICombatScriptSkill.Range.cs");
                int rgOpen = rgSrc.IndexOf("public sealed partial class CombatScriptSkill", StringComparison.Ordinal);
                int rgBrace = rgOpen >= 0 ? rgSrc.IndexOf('{', rgOpen) : -1, rgClose = rgSrc.LastIndexOf('}');
                if (rgBrace < 0 || rgClose <= rgBrace) throw new InvalidOperationException("GuardApproachScene Range body");
                string rangeBody = rgSrc.Substring(rgBrace + 1, rgClose - rgBrace - 1);
                foreach (var name in new[] { "RangeDodge(World server", "RangeKeepsClear(AICombatSense.Reads sense" })
                {
                    if (!rangeBody.Contains("private bool " + name)) throw new InvalidOperationException("GuardApproachScene " + name);
                    rangeBody = rangeBody.Replace("private bool " + name, "private bool Real" + name);
                }
                string manyShot = Between(mn, "        // the straight shot's dodge (the most urgent shooter, AICombatScriptSkill.Range.cs) — once a frame\n", "\n        int shotPer = _st.Ranged") ?? throw new InvalidOperationException("GuardApproachScene many shot's dodge");
                // the one who shot it among the threats: its lane and the dodge as its hazard
                string manyShooter = Between(mn, "                    // a straight shooter, and a guessed kind whose only attack is a straight shot: the shot's lane and its dodge\n", "\n                    // Mixed non-boss charger") ?? throw new InvalidOperationException("GuardApproachScene many shooter");

                // the walk's door step and its clocks (the scene's walk with Real): what a dodge leaves out of them, the running door step, the walk that
                // does not move
                var walkReal = new StringBuilder();
                foreach (var head in new[] { "public void Waited(", "private void ShiftClocks(", "private bool TryStartDoorStep(", "private bool RunDoorStep(", "private WalkStatus FinishFailed(", "private WalkStatus FailTimeout(" })
                    walkReal.Append(RequiredMember("AIWalkStep.cs", head)).Append("\n");
                string wkSrc = Read("AIWalkStep.cs");
                const string wkMoveHead = "        if (math.distance(pos.xz, _lastWalkMovePos.xz) >= 0.4f)\n", wkStuckHead = "        float movedSinceProgress = ";
                string wkMove = Between(wkSrc, wkMoveHead, "\n        // Within path tolerance while waiting on caller work reach") ?? throw new InvalidOperationException("GuardApproachScene walk clocks");
                string wkStuck = Between(wkSrc, wkStuckHead, "\n            CaptureStuckAnchor(pos);") ?? throw new InvalidOperationException("GuardApproachScene walk stuck clock");
                walkReal.Append("    private WalkStatus RealClocks(World server, Entity player, float3 pos, int2 cur, float now, out BodyInput input)\n    {\n        bool reachedAtEntry = false, bypassDoorWait = false; int holdSlot = -1;\n        input = new BodyInput { slot = holdSlot };\n")
                    .Append(wkMoveHead).Append(wkMove).Append("\n").Append(wkStuckHead).Append(wkStuck).Append("\n        }\n        return WalkStatus.Moving;\n    }\n");

                string br = Read("AIBrain.cs");
                const string onEndHead = "        bool suppressGuardEnd = ConsumeSuppressGuardEndCall(s);\n";
                string onEndTail = Between(br, onEndHead, "\n    public static void HandleGoalCommand(") ?? throw new InvalidOperationException("GuardApproachScene OnSkillEnded tail");

                string csSrc = Read("AIBrain.CombatScript.cs");
                string supNext = Member(csSrc, "internal static void SuppressNextGuardEndCall(") ?? throw new InvalidOperationException("GuardApproachScene SuppressNextGuardEndCall");
                string supConsume = Member(csSrc, "internal static bool ConsumeSuppressGuardEndCall(") ?? throw new InvalidOperationException("GuardApproachScene ConsumeSuppressGuardEndCall");
                var guardObs = new StringBuilder();
                foreach (var head in GuardBrainHeads)
                    guardObs.Append(Member(csSrc, head) ?? throw new InvalidOperationException("GuardApproachScene " + head)).Append("\n");
                foreach (var head in new[]
                {
                    "internal static bool CombatScriptIsGuarding(", "internal static void CombatScriptSetHeld(", "private static void CombatScriptObserveGuardPromote(",
                    "private static void CombatScriptAssignGuardTake(", "private static Entity CombatScriptNearestMine(", "private static CombatFightCategory CombatScriptCategoryOf(",
                })
                    guardObs.Append(Member(csSrc, head) ?? throw new InvalidOperationException("GuardApproachScene " + head)).Append("\n");
                string obsLoop = Between(csSrc, "            if (enemy.d > scanRange) continue;\n", "\n        _inCombat = AICombatChoices.Observe(server, run.Threats.Count > 0, now, \"script\");")
                    ?? throw new InvalidOperationException("GuardApproachScene observation loop");
                const string obsRestHead = "        // Promote from NoThreatOnly only when a real targeting threat or an approved mate-guard target is present.\n";
                string obsRest = Between(csSrc, obsRestHead, "\n    }\n\n    private static void CombatScriptObserveGuardPromote(") ?? throw new InvalidOperationException("GuardApproachScene observation rest");
                string reachSrc = Read("AIEdge.Reach.cs");
                string mateInViewGa = Member(reachSrc, "internal static bool MateThreatInView(") ?? throw new InvalidOperationException("GuardApproachScene MateThreatInView");
                string guardThreat = Member(reachSrc, "private static bool GuardThreat(") ?? throw new InvalidOperationException("GuardApproachScene GuardThreat");
                string noteThreat = Member(Read("AIBrain.CombatChoices.cs"), "internal static void NoteThreat(") ?? throw new InvalidOperationException("GuardApproachScene NoteThreat");

                var sb = new StringBuilder();
                sb.Append("namespace GuardApproachScene\n{\nusing System;\nusing System.Collections.Generic;\nusing PugTilemap;\nusing Unity.Entities;\nusing global::Unity.Mathematics;\nusing UnityEngine;\n")
                  .Append("public sealed partial class CombatScriptSkill\n{\n")
                  .Append(gaBody).Append("\n")
                  .Append(rangeBody).Append("\n")
                  .Append(endGuard).Append("\n")
                  .Append(guardBroken).Append("\n")
                  .Append(guardWeapons).Append("\n")
                  .Append(guardStep).Append("\n")
                  .Append(resetFightOnGa).Append("\n")
                  .Append(guardSkill)
                  .Append(manyShift).Append("\n")
                  .Append(oneMelee).Append("\n")
                  .Append(manyStart).Append("\n")
                  .Append(gaBossFleeHelpers).Append("\n")
                  .Append(kiteLineShut).Append("\n")
                  .Append(manyHits).Append("\n")
                  .Append(chargeOn).Append("\n")
                  .Append(passBy).Append("\n")
                  .Append("    public BodyInput RunFleePass(World server, Entity player, float now, AICombatSense.Reads sense)\n    {\n        if (!AICombatBossRead.TryReadNonTargetPassByDodge(server, player, sense, now, out _, out Entity passBoss, out string passName, includeNonAllowedTargets: true)) return BodyInput.Idle;\n")
                  .Append(fleePass).Append("\n    }\n")
                  .Append("    public void RunFailedGuardEnd() => SuppressFailedGuardEnd();\n")
                  .Append("    public BodyInput RunGuardFrame(World server, Entity player, float now, AICombatSense.Reads sense)\n    {\n        Fights = null;\n        var em = server.EntityManager;\n        var target = TargetForFight(sense, em);\n        GuardApproachPreCheck(server, player, sense, target, now);\n")
                  .Append(fightGuardHead).Append(fightGuard)
                  .Append("\n        var eat = EatStep(server, player, sense, target, now);\n        if (GuardApproachTick(server, player, now, sense, target, eat, out var gaIn)) return gaIn;\n        if (TryPassByBossDodge(server, player, sense, eat, now, out var passOut)) return passOut;\n        _st.Dodging = BodyDodges;\n        Fights = target;\n        return BodyInput.Idle;\n    }\n")
                  .Append("    private BodyInput RunManyFrame(World server, Entity player, float now, AICombatSense.Reads sense, AICombatSense.Foe target, EatOut eat)\n    {\n        var P = CombatScriptParams.Default;\n        var em = server.EntityManager;\n        bool hurt = false;\n        bool bossFleeRetry = _st.BossFlee && _st.FleeRetry;\n")
                  .Append(manyFrame).Append("\n    }\n")
                  .Append("    public void RunPreCheck(World server, Entity player, AICombatSense.Reads sense, AICombatSense.Foe target, float now) => GuardApproachPreCheck(server, player, sense, target, now);\n")
                  .Append("    public bool RunApproachTick(World server, Entity player, float now, AICombatSense.Reads sense, AICombatSense.Foe target, EatOut eat, out BodyInput outIn) => GuardApproachTick(server, player, now, sense, target, eat, out outIn);\n")
                  .Append("    public bool RunGuardOnlyStep(World server, Entity player, AICombatSense.Reads sense, ref AICombatSense.Foe target, float now, out BodyInput endOut) => GuardOnlyStep(server, player, sense, ref target, now, out endOut);\n")
                  .Append("    public void RunAbort(World server, Entity player, float now, string why, bool restoreWeapon) => AbortGuardApproach(server, player, now, why, restoreWeapon);\n")
                  .Append("    public void RunFail(World server, Entity player, AICombatSense.Reads sense, AICombatSense.Foe target, float now, string why, out BodyInput failOut) => FailGuardApproach(server, player, sense, target, now, why, out failOut);\n    public BodyInput RunHelpFail(World server, Entity player, AICombatSense.Reads sense, AICombatSense.Foe target, float now, string why) => HandleGuardApproachFail(server, player, sense, target, why, now, allowAltDetour: false);\n")
                  .Append("    public void RunCleanup(World server, float now) => GuardApproachCleanup(server, now);\n")
                  .Append("    private void ManyThreats(World server, Entity player, float now, AICombatSense.Reads sense, bool hurt)\n    {\n        var P = CombatScriptParams.Default;\n        _mT.Clear(); _mF.Clear();\n")
                  .Append(manyShot).Append("\n        int shotPer = 0;\n        bool bossFleeRetry = _st.BossFlee && _st.FleeRetry;\n        float2 escDir = float2.zero;\n        bool hasEscDir = bossFleeRetry && BossFleeEscapeDir(sense, out escDir);\n        foreach (var f in sense.Foes)\n        {\n")
                  .Append(manyThreatLoop).Append("\n            if (ThreatFill != null) t = ThreatFill(f, t);\n").Append(manyShooter).Append("\n            _mT.Add(t); _mF.Add(f);\n        }\n    }\n")
                  .Append("    public BodyInput RunManyFightGuardApproach(World server, Entity player, float now, AICombatSense.Reads sense, AICombatSense.Foe target, out bool returnedEarly)\n    {\n        var P = CombatScriptParams.Default;\n        var em = server.EntityManager;\n        bool hurt = false;\n        bool bossFleeRetry = _st.BossFlee && _st.FleeRetry;\n        returnedEarly = true;\n        ManyThreats(server, player, now, sense, hurt);\n")
                  .Append(manyGuardBody).Append("\n        returnedEarly = false;\n        return BodyInput.Idle;\n    }\n")
                  .Append("    public bool IsRestoringWeapon => _gRestoringWeapon;\n")
                  .Append("    public bool IsApproachActive => GuardApproachActive;\n")
                  .Append("    public bool TookHand => _gTookHand;\n")
                  .Append("    public byte PhaseCode => (byte)_gPhase;\n")
                  .Append("    public float ApproachStartAt => _gApproachStartAt;\n")
                  .Append("    public GuardBreachPlan ActivePlan => _guardPlan;\n")
                  .Append("    public AIWalkStep WalkDriver => _gWalk;\n")
                  .Append("    public SwungBaseWallRecord SwungWall => _gSwungBaseWall;\n")
                  .Append("}\n")
                  .Append("public sealed partial class AIWalkStep\n{\n").Append(walkReal).Append("}\n")
                  .Append(pbBody).Append("\n")
                  .Append("public static partial class AIEdge\n{\n").Append(mateInViewGa).Append("\n").Append(guardThreat).Append("\n}\n")
                  .Append("public static partial class AICombatChoices\n{\n").Append(noteThreat).Append("\n}\n")
                  .Append("public static partial class AIBrain\n{\n")
                  .Append(guardObs)
                  .Append("    public static CombatObserved ObserveGuard(World server, Entity player, float now, bool taking, List<(Entity e, ObjectID id, float d)> enemies)\n    {\n        var run = Run;\n        var em = server.EntityManager;\n        run.Threats.Clear(); run.Mine.Clear(); run.Names.Clear(); run.Others = 0; run.MineFoes.Clear(); run.BaseIdleFoes.Clear();\n        var guardFoes = new List<(Entity e, ObjectID id, float3 pos, float dist)>();\n        float range = 8f;\n        foreach (var enemy in enemies)\n        {\n            var epos = AICombatSense.Cur.By[enemy.e].Pos;\n")
                  .Append(obsLoop)
                  .Append("\n        _inCombat = AICombatChoices.Observe(server, run.Threats.Count > 0, now, \"script\");\n        CombatScriptObserveGuardPromote(server, player, AICombatSense.Cur, run, taking, now);\n")
                  .Append(obsRestHead).Append(obsRest).Append("\n    }\n")
                  .Append(readTells).Append("\n")
                  .Append(supNext).Append("\n")
                  .Append(supConsume).Append("\n")
                  .Append("    public static void OnSkillEnded(AISkill s, float now)\n    {\n        string st = s.Status == SkillStatus.Done ? \"완료\" : s.Status == SkillStatus.Failed ? \"실패\" : \"취소\";\n")
                  .Append(onEndHead).Append(onEndTail).Append("\n")
                  .Append("}\n}\n");
                _out.Append(sb);
            }
            // Real AICombatBossRead.TryReadNonTargetPassByDodge on minimal stand-ins (PassByReadScene.cs).
            {
                var sb = new StringBuilder("namespace PassByReadScene\n{\nusing System;\nusing System.Collections.Generic;\nusing global::Unity.Mathematics;\npublic static partial class AICombatBossRead\n{\n");
                foreach (var h in new[] { "private static PassByMemory PassByMem(", "private static float2 ReadPassByPrev(", "private static void ReadSnakeMotion(", "private static void CollectSnakeSegmentPositions(", "public static bool TryReadNonTargetPassByDodge(" })
                    sb.Append(RequiredMember("AICombatBossRead.cs", h)).Append("\n");
                _out.Append(sb).Append("}\n}\n");
            }
            // Real AICombatRules.EvaluateGuardHelp + PlanGuardBreach + TakenIn extracted verbatim on minimal stand-ins (GuardRulesScene in GuardApproachScene.cs).
            {
                string rl = Read("AICombatRules.cs");
                string takenIn = Member(rl, "public static CombatTakenIn TakenIn(") ?? throw new InvalidOperationException("GuardRulesScene TakenIn");
                string eval1 = Member(rl, "public static bool EvaluateGuardHelp(World server, Entity player, Entity foe, ObjectID id, float3 pos, float dist, EnemyReach reach, float now, bool recoveryWait, out CombatGuardEval eval)") ?? throw new InvalidOperationException("GuardRulesScene EvaluateGuardHelp/1");
                string eval2 = Member(rl, "public static bool EvaluateGuardHelp(World server, Entity player, Entity foe, ObjectID id, float3 pos, float dist, EnemyReach reach, float now, bool recoveryWait, out CombatGuardEval eval, bool recheckWhileGuarding)") ?? throw new InvalidOperationException("GuardRulesScene EvaluateGuardHelp/2");
                string planGb = Member(rl, "private static GuardBreachPlan PlanGuardBreach(") ?? throw new InvalidOperationException("GuardRulesScene PlanGuardBreach");
                var sb = new StringBuilder();
                sb.Append("namespace GuardRulesScene\n{\nusing System;\nusing System.Collections.Generic;\nusing Unity.Entities;\nusing global::Unity.Mathematics;\nusing UnityEngine;\n")
                  .Append("public static partial class AICombatRules\n{\n")
                  .Append(takenIn).Append("\n")
                  .Append(eval1).Append("\n")
                  .Append(eval2).Append("\n")
                  .Append(planGb).Append("\n")
                  .Append("    public static GuardBreachPlan RunPlanGuardBreach(World server, Entity player, float3 mePos, int2 meTile, int2 foeTile, EnemyReach reach, int keepMeleeSlot, int keepRangedSlot, float now, bool bypassCache)\n        => PlanGuardBreach(server, player, mePos, meTile, foeTile, reach, keepMeleeSlot, keepRangedSlot, now, bypassCache);\n")
                  .Append("}\n}\n");
                _out.Append(sb);
            }
            // Real AIDigFillDebtBook, AITunnelSkill.Owe, AIShare.Tidy debt keep, PendingBaseWallBook, and hosted=false leave block (DebtBookScene in GuardApproachScene.cs).
            {
                string db = Read("AIDigFillDebtBook.cs");
                int dbOpen = db.IndexOf("public static class AIDigFillDebtBook", StringComparison.Ordinal);
                int dbBrace = dbOpen >= 0 ? db.IndexOf('{', dbOpen) : -1;
                int dbClose = db.LastIndexOf('}');
                if (dbBrace < 0 || dbClose <= dbBrace) throw new InvalidOperationException("DebtBookScene AIDigFillDebtBook body");
                string dbBody = db.Substring(dbBrace + 1, dbClose - dbBrace - 1);

                string tun = Read("AITunnelSkill.cs");
                string oweMethod = Member(tun, "private void Owe(") ?? throw new InvalidOperationException("DebtBookScene AITunnelSkill.Owe");

                string tidy = Read("AIShare.Tidy.cs");
                string tidyKeepBlock = Between(tidy, "        var availWallBag = AvailWallBagOf(plain, me, keepCarried);\n", "\n        int widenLeft = -1")
                    ?? throw new InvalidOperationException("DebtBookScene AIShare.Tidy debtKeep block");

                string bw = Read("AIBrain.BaseWalls.cs");
                int pbStart = bw.IndexOf("internal static class PendingBaseWallBook", StringComparison.Ordinal);
                if (pbStart < 0) throw new InvalidOperationException("DebtBookScene PendingBaseWallBook");
                string pbBody = bw.Substring(pbStart);

                string modSrc = Read("AIPlayerSpikeMod.cs");
                string hostedLeaveBlock = Between(modSrc, "        } finally { if (!hosted) LeaveGroupEnd(\"left the hosted game\"); }\n", "\n        try { using (AIFrameProf.Top(\"ui.hint\"))")
                    ?? throw new InvalidOperationException("DebtBookScene hosted=false leave block");

                var sb = new StringBuilder();
                sb.Append("namespace DebtBookScene\n{\nusing System;\nusing System.Collections.Generic;\nusing System.IO;\nusing global::Unity.Mathematics;\nusing Unity.Entities;\nusing UnityEngine;\n")
                  .Append("public static partial class AIDigFillDebtBook\n{\n")
                  .Append(dbBody).Append("\n")
                  .Append("    public static void ResetForTest()\n    {\n        _store = null; _activeWorld = null; _loadedExtra = null; _dirty = false; _hooked = false;\n        lock (_failedGate) { _failedWorlds.Clear(); _failedGen = 0; }\n        DigFillDebt.OnChanged = null; DigFillDebt.OnEnsureWorldFor = null;\n    }\n")
                  .Append("    public static AIWorldBookStore<DigFillDebtBookData> StoreForTest => _store;\n")
                  .Append("    public static bool HasFailedWorldForTest(string world) => HasFailedWorld(world);\n")
                  .Append("    public static int FailedWorldCountForTest { get { lock (_failedGate) return _failedWorlds.Count; } }\n")
                  .Append("}\n")
                  .Append(pbBody).Append("\n")
                  .Append("public sealed partial class TunnelOweProbe\n{\n")
                  .Append(oweMethod).Append("\n")
                  .Append("    public void RunOwe(DigFillCell c, DigFillWhyKind whyKind, string whyDetail = \"\") => Owe(c, whyKind, whyDetail);\n")
                  .Append("    public int OwedN => _fw.OwedN;\n")
                  .Append("}\n")
                  .Append("public static class TidyDebtKeepProbe\n{\n")
                  .Append("    public static Dictionary<int, int> Compute(List<(int id, int n)> availWallBag)\n    {\n")
                  .Append(tidyKeepBlock).Append("\n        return debtKeep;\n    }\n}\n")
                  .Append("public static class HostedLeaveProbe\n{\n")
                  .Append("    public static bool _wasHostedForDebt;\n")
                  .Append("    public static void Step(bool hosted)\n    {\n")
                  .Append(hostedLeaveBlock).Append("\n    }\n}\n}\n");
                _out.Append(sb);
            }
            // Real DebtWorkReady, TryPickBaseFill, ownership, StepScriptPickSafe, and DigFillRows on minimal stand-ins (DebtIdleScene in GuardApproachScene.cs).
            {
                string debtStateBlock = Between(stepScript, "    private sealed class DebtPickState\n", "\n    private const float DebtStaleBackoff")
                    ?? throw new InvalidOperationException("DebtIdleScene DebtPickState");
                string invDebt = RequiredMember("AIBrain.StepScript.cs", "internal static void InvalidateDebtReady(");
                string idleHold = RequiredMember("AIBrain.Loop.cs", "private static bool IdleHold(");
                string workReady = RequiredMember("AIBrain.StepScript.cs", "internal static bool DebtWorkReady(");
                string tryPick = RequiredMember("AIBrain.StepScript.cs", "private static bool TryPickBaseFill(");
                string owner = RequiredMember("AIBrain.StepScript.cs", "private static StepArea StepScriptOwner(");
                string inCharge = RequiredMember("AIBrain.StepScript.cs", "private static bool StepScriptInCharge(");
                string pickSafe = RequiredMember("AIBrain.StepScript.cs", "private static bool StepScriptPickSafe(");
                string isDebtCand = RequiredMember("AIBrain.BaseWalls.cs", "internal static bool IsDebtCandidate(");
                string digFillRows = RequiredMember("AIBrain.BaseWalls.cs", "internal static List<AICandidate> DigFillRows(");
                string digFillDrop = RequiredMember("AIBrain.BaseWalls.cs", "private static void DigFillDrop(");
                var sb = new StringBuilder();
                sb.Append("namespace DebtIdleScene\n{\nusing System;\nusing System.Collections.Generic;\nusing global::Unity.Mathematics;\nusing Unity.Entities;\n")
                  .Append("public static partial class AIBrain\n{\n")
                  .Append(blocked[0].Value).Append("\n")
                  .Append("    private sealed class DebtPickState\n").Append(debtStateBlock).Append("\n")
                  .Append(invDebt).Append("\n")
                  .Append(idleHold).Append("\n")
                  .Append(workReady).Append("\n")
                  .Append(tryPick).Append("\n")
                  .Append(owner).Append("\n").Append(inCharge).Append("\n")
                  .Append(pickSafe).Append("\n")
                  .Append(isDebtCand).Append("\n")
                  .Append(digFillRows).Append("\n")
                  .Append(digFillDrop).Append("\n")
                  .Append("    public static void BindServerPlayer(World server, Entity player) { var st = DebtStateOf(MbWho); st.Server = server; st.Player = player; }\n")
                  .Append("    public static AICandidate LastPickedDebt => _debtPicks.TryGetValue(MbWho, out var st) ? st.Pick : null;\n")
                  .Append("    public static void ClearLastPickedDebt() { if (_debtPicks.TryGetValue(MbWho, out var st)) st.Pick = null; }\n")
                  .Append("    public static bool RunStepScriptInCharge() => StepScriptInCharge();\n")
                  .Append("    public static bool RunStepScriptPickSafe(World server, Entity player, float now, Preparation prepared, AIObservation o, List<AICandidate> cands) => StepScriptPickSafe(server, player, now, prepared, o, cands);\n")
                  .Append("}\n}\n");
                _out.Append(sb);
            }
            // Real destination approach probes (Smelt/Craft/Place/Cook) and smelt offscreen resolution on minimal stand-ins (WalkStage5aScene.cs; Store/Take probes run on full AIInventoryMenu in inventory-menu-tests).
            {
                string smA = Read("AISmelt.Approach.cs");
                string cr = Read("AICraft.cs");
                string pl = Read("AIPlaces.cs");
                string ck = Read("AICook.cs");
                string mt = Read("AIMaintenance.cs");
                var sb = new StringBuilder();
                sb.Append("namespace ApproachScene\n{\nusing System;\nusing System.Collections.Generic;\nusing global::Unity.Mathematics;\n")
                  .Append("public static partial class AISmelt\n{\n");
                foreach (var h in new[] {
                    "private static bool IsPutConfirmedShort(",
                    "private static List<Known> OrderedCompatibleStations(",
                    "private static Known FindReachableAlternative(",
                    "internal static DestApproachProbe EvaluateSmeltApproach(",
                    "internal static string ApproachBlockFact(",
                    "private static TunnelPlan ResolveOffscreenStation(",
                })
                    sb.Append(Member(smA, h) ?? throw new InvalidOperationException("ApproachScene AISmelt " + h)).Append("\n");
                sb.Append("}\npublic static partial class AICraft\n{\n");
                foreach (var h in new[] {
                    "internal static bool IsMaterialShortAt(",
                    "internal static List<AIMemory.Station> RememberedStationsFor(",
                    "internal static bool CanReachVisibleStationWalkOnly(",
                    "internal static bool TryApproachPlan(",
                    "internal static DestApproachProbe EvaluateCraftApproach(",
                })
                    sb.Append(Member(cr, h) ?? throw new InvalidOperationException("ApproachScene AICraft " + h)).Append("\n");
                sb.Append("}\npublic static partial class AIPlaceGoal\n{\n");
                foreach (var h in new[] {
                    "private static bool IsDirectNamedPlace(",
                    "private static bool AllFootprintVisible(",
                    "private static int ProbeGoRoute(",
                    "private static int ProbeAreaGoRoute(",
                    "internal static DestApproachProbe EvaluatePlaceApproach(",
                    "private static DestApproachProbe EvaluatePlaceApproachCore(",
                    "internal static string ApproachBlockFact(",
                    "private static void Go(",
                })
                    sb.Append(Member(pl, h) ?? throw new InvalidOperationException("ApproachScene AIPlaceGoal " + h)).Append("\n");
                sb.Append("}\npublic static partial class AICook\n{\n");
                sb.Append(Member(ck, "internal static DestApproachProbe EvaluateCookApproach(") ?? throw new InvalidOperationException("ApproachScene AICook EvaluateCookApproach")).Append("\n");
                sb.Append("}\npublic static partial class AIMaintenance\n{\n");
                foreach (var h in new[] {
                    "internal static bool CanActAtVisibleStation(",
                    "private static void BuildStationOptions(",
                    "internal static DestApproachProbe ProbeDestApproach(",
                })
                    sb.Append(Member(mt, h) ?? throw new InvalidOperationException("ApproachScene AIMaintenance " + h)).Append("\n");
                sb.Append("}\n}\n");
                _out.Append(sb);
            }
            // Delta-1 N2 & C7: Real AIPlaceGoal shape/exact-tile/plan candidate assembly + real AIBasePlanPlace Options & ProbePlanSlot (PlacePlanScene.cs).
            {
                string pl = Read("AIPlaces.cs");
                string bp = Read("AIBasePlanPlace.cs");
                string bpProbe = Read("AIBasePlanPlace.Probe.cs");
                var sb = new StringBuilder();
                sb.Append("namespace PlacePlanScene\n{\nusing System;\nusing System.Collections.Generic;\nusing global::Unity.Mathematics;\n")
                  .Append("public static partial class AIPlaceGoal\n{\n");
                foreach (var h in new[] {
                    "private static List<(int x, int y, string why)> SkipList(",
                    "private static bool IsSkipped(",
                    "private static List<int2> ShapeList(",
                    "public static void NoteSkip(",
                    "private static string TileRefusal(",
                    "private static bool Holds(",
                    "private static string ExactTileVisibleRefusal(",
                    "private static List<int2> Remaining(",
                    "public static bool GoalDone(",
                    "private static bool IsDirectNamedPlace(",
                    "private static bool AllFootprintVisible(",
                    "private static int ProbeGoRoute(",
                    "private static int ProbeAreaGoRoute(",
                    "internal static DestApproachProbe EvaluatePlaceApproach(",
                    "private static DestApproachProbe EvaluatePlaceApproachCore(",
                    "internal static int PlacedSinceStart(",
                    "private static bool ChestToPlace(",
                    "private static bool ChestsLeft(",
                    "internal static void NoteChestBack(",
                    "private static string ChestBackTail(",
                    "private static void TakeLater(",
                    "private static List<(int2 tile, float2 at, ObjectID item)> ContentsLeft(",
                    "private static bool ContentsGoing(",
                    "private static bool GoContents(",
                    "private static void FinishContents(",
                    "internal static void EndContents(",
                    "private static bool GoDrop(",
                    "private static List<(int2 tile, float2 at, FacilityDrop drop, FacilityGone line)> DropsToPick(",
                    "private static DestApproachProbe ProbeDrop(",
                    "private static string DropLabel(",
                    "private static PlaceTarget DropTarget(",
                    "private static bool InPickupReach(",
                    "private static int GoPickUp(",
                    "private static bool WouldChestSkipReadOnly(",
                    "private static string ChestSkip(",
                    "internal static string ApproachBlockFact(",
                    "private static List<AICandidate> CandidatesNow(",
                })
                    sb.Append(Member(pl, h) ?? throw new InvalidOperationException("PlacePlanScene AIPlaceGoal " + h)).Append("\n");
                sb.Append("}\npublic static partial class AIBasePlanPlace\n{\n");
                string structDecl = Between(bpProbe, "public static partial class AIBasePlanPlace\n{\n", "\n    // Read-only probe");
                if (structDecl == null) throw new InvalidOperationException("PlacePlanScene PlanSlotProbeResult");
                sb.Append(structDecl).Append("\n");
                foreach (var h in new[] {
                    "public static List<AICandidate> Options(",
                    "static AICandidate Walk(",
                    "static AICandidate RootCutCandidate(",
                    "internal static bool TryBasePlaceRootCut(",
                })
                    sb.Append(Member(bp, h) ?? throw new InvalidOperationException("PlacePlanScene AIBasePlanPlace " + h)).Append("\n");
                sb.Append(Member(bpProbe, "internal static PlanSlotProbeResult ProbePlanSlot(") ?? throw new InvalidOperationException("PlacePlanScene ProbePlanSlot")).Append("\n");
                sb.Append("}\n}\n");
                _out.Append(sb);
            }
            // Real AIShare.ChestSort.cs ChestPlaceCheck / Judge (ChestSortProbeScene.cs).
            {
                string chestSortSrc = Read("AIShare.ChestSort.cs");
                var sb = new StringBuilder();
                sb.Append("namespace ChestSortProbeScene\n{\nusing System;\nusing System.Collections.Generic;\n")
                  .Append("public static partial class AIShare\n{\n");
                foreach (var h in new[] {
                    "public static ChestSortScope ScopeOfBase(",
                    "public static ChestPlaceDecision ChestPlaceCheck(",
                    "private static ChestPlaceDecision Judge(",
                })
                    sb.Append(Member(chestSortSrc, h) ?? throw new InvalidOperationException("ChestSortProbeScene AIShare " + h)).Append("\n");
                sb.Append("}\n}\n");
                _out.Append(sb);
            }
            // Real AIReportGather.CapturePeerBaseLive (PeerBaseLiveScene.cs).
            {
                string gatherSrc = Read("AIReportGather.cs");
                string cap = Member(gatherSrc, "private static PeerBaseLivePayload CapturePeerBaseLive(")
                    ?? throw new InvalidOperationException("PeerBaseLiveScene CapturePeerBaseLive");
                var sb = new StringBuilder();
                sb.Append("namespace PeerBaseLiveScene\n{\nusing System;\nusing System.Collections.Generic;\nusing global::Unity.Mathematics;\n")
                  .Append("public static partial class AIReportGather\n{\n")
                  .Append(cap).Append("\n")
                  .Append("internal static PeerBaseLivePayload Capture(ReportFacts f) => CapturePeerBaseLive(f);\n")
                  .Append("}\n}\n");
                _out.Append(sb);
            }
            string text = _out.ToString();
            if (!File.Exists(OutFile) || File.ReadAllText(OutFile) != text) { Directory.CreateDirectory(Path.GetDirectoryName(OutFile)); File.WriteAllText(OutFile, text); }
            return true;
        }
        catch (Exception e) { Log.LogError("SrcCut: " + e.Message); return false; }
    }
}
