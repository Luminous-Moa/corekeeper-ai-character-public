// The registered targets of the candidate build (AIBrain.Candidates.cs DeferRoute, .Gather.cs DigOreSteps / RememberedOresSteps /
// CompleteRoute) run on stand-ins, against the code of 2318bf894 (Old below: a delegate per target) on the same random lists.
using System;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class CandRouteTests
{
    public static void Run()
    {
        const string cand = "AIBrain.Candidates.cs", gather = "AIBrain.Candidates.Gather.cs";
        string route = RoslynScene.Parse(cand).DescendantNodes().OfType<ClassDeclarationSyntax>().Single(x => x.Identifier.ValueText == "DeferredRoute").ToFullString();
        string now = route + "readonly List<DeferredRoute> deferredRoutes = new List<DeferredRoute>();\n"
            + RoslynScene.Method(cand, "CandBuild", "DirectRoute") + RoslynScene.Method(cand, "CandBuild", "HasKey") + RoslynScene.Method(cand, "CandBuild", "DeferRoute")
            + RoslynScene.Method(gather, "CandBuild", "DigOreSteps") + RoslynScene.Method(gather, "CandBuild", "CompleteRoute") + RoslynScene.Method(gather, "CandBuild", "RememberedOresSteps");
        now = now.Replace("public IEnumerable<int> ", "public override IEnumerable<int> ");
        var scene = RoslynScene.Compile("CandRouteScene", Stage
            .Replace("//NOW", now).Replace("//OLD", Old)
            .Replace("//COMPLETE_NOW", Complete.Replace("COMPLETE(", "CompleteRoute(r, ")).Replace("//COMPLETE_OLD", Complete.Replace("COMPLETE(", "r.Complete(")))
            .GetType("CandRouteScene.Scene");
        T Call<T>(string name, params object[] args)
        {
            try { return (T)scene.GetMethod(name).Invoke(null, args); }
            catch (TargetInvocationException e) { throw e.InnerException ?? e; }
        }
        string diff = Call<string>("Compare", 400);
        string seen = Call<string>("Seen");
        Program.Check(diff == "", $"CNR1. 400 random builds: the dig choices of walls and remembered ores, their order, the blocked lines, the tool-short reduction and the catalog are those of 2318bf894 {diff}");
        Program.Check(Call<bool>("SeenAll"), $"CNR2. those builds had every case: {seen}");
        const int ores = 660;
        long nowB = Call<long>("Bytes", true, ores) / ores, oldB = Call<long>("Bytes", false, ores) / ores;
        Program.Check(nowB <= 512 && oldB - nowB >= 300, $"CNR3. registering {ores} remembered ores: {nowB} B an ore (at most 512), {oldB} B in 2318bf894 without its sort text");
    }

    // PreparePublishedRoutes' use of a registered route, on the stand-in plans
    const string Complete = @"
        public override void Finish()
        {
            foreach (var r in deferredRoutes)
            {
                var plan = PlanC(server, player, r.Target, out string why);
                var says = AIWayLayer.Memory.PlanResult(r.Target, plan, r.Key, ref why);
                COMPLETE(says == WayPlanSays.None ? null : plan, why);
                if (says == WayPlanSays.None) query.ClearDeferred(r.Key); else query.MarkEvaluatedFound(r.Key);
                AIMemory.Now += 3;
            }
        }
        public override string Routes() { var sb = new StringBuilder(); foreach (var r in deferredRoutes) sb.Append(r.Key).Append('>').Append(r.Target.x).Append(',').Append(r.Target.y).Append(ReferenceEquals(query.Find(r.Key)?.Source, r)).Append(' '); return sb.ToString(); }
";

    const string Stage = @"
using System;
using System.Collections.Generic;
using System.Text;
using Unity.Mathematics;
using Random = System.Random;

namespace CandRouteScene
{
    public sealed class World { }
    public struct Entity : IEquatable<Entity>
    {
        public int Index;
        public static readonly Entity Null = default;
        public bool Equals(Entity e) => Index == e.Index;
        public override bool Equals(object x) => x is Entity e && Equals(e);
        public override int GetHashCode() => Index;
        public static bool operator ==(Entity a, Entity b) => a.Index == b.Index;
        public static bool operator !=(Entity a, Entity b) => a.Index != b.Index;
    }
    public enum ObjectID { None, CopperOre, TinOre, IronOre, Wood, WallDirtBlock }
    public sealed class LifeRow { }
    public sealed class AICandidate
    {
        public string kind = """", key = """", targetLabel = """", seenAgo = """"; public int2 tile; public bool digWall, progress;
        public ObjectID itemId; public Entity entity; public LifeRow life;
    }
    public sealed class TunnelPlan { }
    public static class AITunnel { public static int LastToolShortRed; }
    public static class AIPlayerSpikeMod { public static void LogError(string what, Exception e) => throw new Exception(what, e); }
    public sealed class ExtraView { public string Item = """"; public bool Filled; }
    public static class AIPlanner { public static List<ExtraView> Extra = new List<ExtraView>(); public static List<ExtraView> ExtraGoalsNow(World w, Entity p) => Extra; }
    public static class AIFrameProf
    {
        sealed class Nothing : IDisposable { public void Dispose() { } }
        static readonly Nothing _nothing = new Nothing();
        public static IDisposable S(string name) => _nothing;
    }
    public static class AIMemory
    {
        public struct Ore { public ObjectID ore; public int tileset; public long seenUnix; }
        public sealed class OreWords { public ObjectID Ore; public string Key, Label, Target, Item; }
        public static long Now;
        public static List<(int2 p, Ore o)> Ores = new List<(int2, Ore)>();
        static readonly Dictionary<int2, OreWords> _words = new Dictionary<int2, OreWords>();
        public static List<(int2 p, Ore o)> RememberedOres(float3 at, ObjectID want, int max) => Ores;
        public static OreWords WordsOf(int2 p, ObjectID ore)
        {
            if (_words.TryGetValue(p, out var w) && w.Ore == ore) return w;
            string item = ore.ToString();
            return _words[p] = new OreWords { Ore = ore, Key = $""dig:{p.x},{p.y}"", Item = item, Target = ""기억한 광석 "" + item, Label = $""기억한 광석 {item} ({p.x},{p.y})"" };
        }
        public static string Ago(long unix) => $""{Now - unix}초 전"";
    }
    public static class AIWayLayer
    {
        public sealed class Mem
        {
            public bool PlanNoneOut(int2 t, bool alsoTrip) => Build.Hash(t) % 5 == 0;
            public WayPlanSays PlanResult(int2 t, TunnelPlan plan, string key, ref string why)
            {
                if (plan == null) return WayPlanSays.None;
                int h = Build.Hash(t) % 16;
                if (h == 14) { why = ""막힌 곳 안의 첫 다리""; return WayPlanSays.None; }
                return h == 15 ? WayPlanSays.Leg : WayPlanSays.Found;
            }
            public void Planned(int2 t, WayPlanSays says, string why, string key) { }
        }
        public static readonly Mem Memory = new Mem();
    }
    public sealed class GoalRow { public GoalKind kind; }
    public sealed class View { public float3 pos; }
    public static class AIBrain { public static bool GatherScriptInCharge; }

    public abstract class Build
    {
        public static GoalRow Goal = new GoalRow();
        protected const int DirectGoalOres = 3;
        public World server = new World(); public Entity player; public string curKey = """"; public View o = new View();
        public List<AICandidate> lCraft = new List<AICandidate>(), lEdge = new List<AICandidate>(), lCont = new List<AICandidate>(), lLife, lCombat = new List<AICandidate>(),
            lDig = new List<AICandidate>(), lRemember = new List<AICandidate>();
        public List<string> blocks = new List<string>(); public int toolRed;
        public List<ObjectID> wanted = new List<ObjectID>(); public bool gatherOre; public ObjectID wantedFirst;
        public List<(float d, int2 p, ObjectID what, bool goal, bool main, bool isOre)> digOre = new List<(float, int2, ObjectID, bool, bool, bool)>();
        public ExpeditionQuery query = new ExpeditionQuery();
        public static int Hash(int2 t) => ((t.x * 73856093) ^ (t.y * 19349663)) & 0x7fffffff;
        protected static int MinRed(int a, int b) => b <= 0 ? a : a <= 0 ? b : math.min(a, b);
        protected static IEnumerable<int> PreparePlan(World w, Entity p, int2 t) { yield return 0; }
        protected static TunnelPlan PlanC(World w, Entity p, int2 t, out string why)
        {
            int h = Hash(t) % 16;
            AITunnel.LastToolShortRed = h < 4 ? 20 + Hash(t) % 31 : h == 4 ? 7 : 0;
            why = h < 6 ? (h < 3 || h == 5 ? ""벽: 도구 부족"" : ""길 없음"") : """";
            return h < 6 ? null : new TunnelPlan();
        }
        public abstract IEnumerable<int> DigOreSteps();
        public abstract IEnumerable<int> RememberedOresSteps();
        public abstract void Finish();
        public abstract string Routes();
    }
    public sealed class BuildNow : Build
    {
//NOW
//COMPLETE_NOW
    }
    public sealed class BuildOld : Build
    {
//OLD
//COMPLETE_OLD
    }

    public static class Scene
    {
        static int _walls, _ores, _blocked, _direct, _held, _selfDig, _noLife, _short;
        public static string Seen() => $""wall digs {_walls}, ore digs {_ores}, blocked lines {_blocked}, routes left to a direct choice {_direct}, not marked waiting {_held}, a dig row of the same key without an object {_selfDig}, no life list {_noLife}, tool short {_short}"";
        public static bool SeenAll() => _walls > 0 && _ores > 0 && _blocked > 0 && _direct > 0 && _held > 0 && _selfDig > 0 && _noLife > 0 && _short > 0;

        static void Fill(Build b, int seed)
        {
            var r = new Random(seed);
            int2 Cell() => new int2(r.Next(-9, 10), r.Next(-9, 10));
            ObjectID Ore() => (ObjectID)(1 + r.Next(3));
            Build.Goal.kind = r.Next(4) == 0 ? GoalKind.Explore : r.Next(2) == 0 ? GoalKind.Gather : GoalKind.Craft;
            AIBrain.GatherScriptInCharge = r.Next(2) == 0;
            AIPlanner.Extra = new List<ExtraView> { new ExtraView { Item = Ore().ToString(), Filled = r.Next(2) == 0 } };
            for (int i = r.Next(3); i > 0; i--) b.wanted.Add(Ore());
            b.gatherOre = b.wanted.Count > 0; b.wantedFirst = b.gatherOre ? b.wanted[0] : ObjectID.None;
            if (r.Next(3) > 0) b.lLife = new List<AICandidate>();
            foreach (var l in new[] { b.lCraft, b.lEdge, b.lCont, b.lLife, b.lCombat, b.lDig })
                if (l != null)
                    for (int i = r.Next(5); i > 0; i--)
                    {
                        var p = Cell();
                        l.Add(new AICandidate { kind = ""dig"", key = $""dig:{p.x},{p.y}"", tile = p, entity = new Entity { Index = r.Next(3) == 0 ? 5 : 0 }, life = r.Next(4) == 0 ? new LifeRow() : null });
                    }
            { var p = Cell(); b.curKey = $""dig:{p.x},{p.y}""; }
            for (int i = r.Next(25); i > 0; i--)
            {
                bool main = r.Next(3) == 0, goal = main || r.Next(3) == 0;
                b.digOre.Add((r.Next(12), Cell(), r.Next(2) == 0 ? Ore() : ObjectID.WallDirtBlock, goal, main, r.Next(2) == 0));
            }
            AIMemory.Ores = new List<(int2, AIMemory.Ore)>();
            var at = new HashSet<int2>();
            for (int i = r.Next(40); i > 0; i--) { var p = Cell(); if (at.Add(p)) AIMemory.Ores.Add((p, new AIMemory.Ore { ore = Ore(), seenUnix = 1000 - r.Next(500) })); }
            AIMemory.Now = 1000; AITunnel.LastToolShortRed = 0;
        }

        static string Play(Build b, int seed)
        {
            Fill(b, seed);
            var sb = new StringBuilder();
            foreach (var _ in b.DigOreSteps()) AIMemory.Now++;
            foreach (var _ in b.RememberedOresSteps()) AIMemory.Now++;
            b.query.SetGoal(new Dictionary<string, string> { [ObjectID.CopperOre.ToString()] = ""목표 품목"", [ObjectID.TinOre.ToString()] = ""목표 재료"", [ObjectID.IronOre.ToString()] = ""목표 재료"" });
            void Catalog()
            {
                foreach (var t in b.query.Targets) sb.Append($""{t.Key}|{t.Branch}|{t.Item}|{t.X},{t.Y}|{t.Description}|{t.SourceKind}|{t.Yields == null}|{t.ToolShort}|{b.query.IsPendingMainGoal(t.Key)};"");
                sb.Append('\n');
            }
            Catalog(); sb.Append(b.Routes()).Append('\n');
            b.Finish();
            Catalog();
            foreach (var l in new[] { b.lDig, b.lRemember })
            {
                foreach (var c in l) sb.Append($""{c.kind}|{c.key}|{c.tile.x},{c.tile.y}|{c.digWall}|{c.targetLabel}|{c.progress}|{c.itemId}|{c.seenAgo}|{c.entity.Index}|{c.life != null};"");
                sb.Append('\n');
            }
            foreach (var s in b.blocks) sb.Append(s).Append(';');
            return sb.Append('\n').Append(b.toolRed).ToString();
        }

        public static string Compare(int builds)
        {
            for (int k = 0; k < builds; k++)
            {
                var b = new BuildNow();
                string now = Play(b, k), old = Play(new BuildOld(), k);
                if (now != old)
                {
                    int i = 0; while (i < now.Length && i < old.Length && now[i] == old[i]) i++;
                    return $""(build {k}, char {i}: now '{now.Substring(i, Math.Min(80, now.Length - i))}' old '{old.Substring(i, Math.Min(80, old.Length - i))}')"";
                }
                foreach (var c in b.lDig) if (c.digWall) _walls++;
                _ores += b.lRemember.Count; _blocked += b.blocks.Count; if (b.lLife == null) _noLife++; if (b.toolRed > 0) _short++;
                foreach (var t in AIMemory.Ores)
                {
                    string key = $""dig:{t.Item1.x},{t.Item1.y}"";
                    if (key == b.curKey) continue;
                    if (!b.query.Contains(key)) _direct++;
                    foreach (var c in b.lDig) if (c.key == key && !c.digWall && c.entity == Entity.Null && c.life == null && b.query.Contains(key)) _selfDig++;
                }
                _held += Held(k);
            }
            return """";
        }
        // registered ores not marked as waiting (their vein has its direct way)
        static int Held(int seed)
        {
            var b = new BuildNow(); Fill(b, seed);
            foreach (var _ in b.RememberedOresSteps()) { }
            var roles = new Dictionary<string, string>(); foreach (var id in new[] { ObjectID.CopperOre, ObjectID.TinOre, ObjectID.IronOre }) roles[id.ToString()] = ""목표 품목"";
            b.query.SetGoal(roles);
            int n = 0; foreach (var t in b.query.Targets) if (!b.query.IsPendingMainGoal(t.Key)) n++;
            return n;
        }

        // what registering `ores` remembered ores allocates (no goal: none is planned at once), the words and the grouping made before
        public static long Bytes(bool now, int ores)
        {
            long best = long.MaxValue;
            for (int k = 0; k < 5; k++)
            {
                Build b = now ? (Build)new BuildNow() : new BuildOld();
                Fill(b, 1); b.wanted.Clear(); b.gatherOre = false; b.wantedFirst = ObjectID.None; Build.Goal.kind = GoalKind.Explore;
                b.curKey = """"; if (b.lLife == null) b.lLife = new List<AICandidate>();
                AIMemory.Ores = new List<(int2, AIMemory.Ore)>();
                for (int i = 0; i < ores; i++) AIMemory.Ores.Add((new int2(100 + i % 40, 100 + i / 40), new AIMemory.Ore { ore = ObjectID.TinOre, seenUnix = 900 }));
                foreach (var t in AIMemory.Ores) AIMemory.WordsOf(t.Item1, t.Item2.ore);
                long b0 = GC.GetAllocatedBytesForCurrentThread();
                foreach (var _ in b.RememberedOresSteps()) { }
                best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - b0);
                if (b.query.Count != ores) throw new Exception(""registered "" + b.query.Count);
            }
            return best;
        }
    }
}
";

    // DeferredRoute, DirectRoute, DeferRoute, DigOreSteps and RememberedOresSteps as they were at 2318bf894
    const string Old = @"
        private sealed class DeferredRoute
        {
            public string Key;
            public int2 Target;
            public Action<TunnelPlan, string> Complete;
        }
        readonly List<DeferredRoute> deferredRoutes = new List<DeferredRoute>();
        private bool DirectRoute(string key) =>
            lCraft.Exists(c => c.key == key) ||
            lEdge.Exists(c => c.key == key) || lCont.Exists(c => c.key == key) ||
            (lLife != null && lLife.Exists(c => c.key == key)) || lCombat.Exists(c => c.key == key) ||
            lDig.Exists(c => c.key == key && (c.entity != Entity.Null || c.life != null));
        private void DeferRoute(string key, int2 target, string label, Action<TunnelPlan, string> complete, bool pending = true)
        {
            if (DirectRoute(key)) return;
            var route = new DeferredRoute { Key = key, Target = target, Complete = complete };
            deferredRoutes.Add(route);
            query.Add(key, ""travel"", ""dig"", target.x, target.y, label, route);
            if (pending) query.MarkDeferred(key);
        }
        public override IEnumerable<int> DigOreSteps()
        {
            digOre.Sort((a, b) => a.d.CompareTo(b.d));
            foreach (var t in digOre)
            {
                string k = $""dig:{t.p.x},{t.p.y}"";
                if (k == curKey) continue;
                // 재실기 고칠 것 2 (Wood 목표에서 ""보이는 목표 광석 WallDirtBlock"" 24번): only a goal item's wall is a goal dig target
                // (""보이는 채집 대상 X"", counted as a goal way); another wall is ""보이는 벽 X(목표 품목 아님)"" and never a goal way
                string label = t.goal ? $""보이는 채집 대상 {t.what}"" : $""보이는 벽 {t.what}"";
                // 재실기 확인 작은 것: the header by kind (ore / wall) and goal (main step / secondary goal)
                string kindWord = t.isOre ? ""광석"" : ""벽"";
                string goalWord = t.main ? $""보이는 목표 {kindWord}"" : t.goal ? $""보이는 보조 목표 {kindWord}"" : """";
                DeferRoute(k, t.p, $""{label} ({t.p.x},{t.p.y})"", (plan, why) =>
                {
                if (plan == null) { blocks.Add($""{(t.goal ? goalWord : ""보이는 벽(목표 품목 아님)"")} ({t.p.x},{t.p.y}): {why}""); if (t.main && why.Contains(""도구 부족"") && AITunnel.LastToolShortRed > 0) toolRed = MinRed(toolRed, AITunnel.LastToolShortRed); return; }
                lDig.Add(new AICandidate { kind = ""dig"", key = k, tile = t.p, digWall = true, targetLabel = label, progress = t.main });
                });
                yield return 0;
            }
            yield return 0;
        }

        public override IEnumerable<int> RememberedOresSteps()
        {
            // Every ore in this character's own memory remains a choice; goal matching only marks progress.
            // 2026-11-08 목표 계층 2단계: the nearest DirectGoalOres remembered ores of the step's items or an unfilled secondary
            // goal are direct choices (their route is planned now, like a visible target); the rest stay in the gather/move
            // list. Three keeps the extra route planning per build small (one plan is ~5-10 ms, sliced by PreparePlan).
            {
                var extraItems = new HashSet<string>(StringComparer.Ordinal);
                try { foreach (var x in AIPlanner.ExtraGoalsNow(server, player)) if (!x.Filled) extraItems.Add(x.Item); }
                catch (Exception e) { AIPlayerSpikeMod.LogError(""brain: extra goals failed"", e); }
                int direct = 0, attempts = 0;
                int moreAttempts = AIBrain.GatherScriptInCharge ? DirectGoalOres * 2 : 0;   // 채집 스크립트 (실기 1 B1)
                // re-review a (2026-11-08): one direct route per vein, a vein being the connected group of remembered tiles of
                // one ore (AIGatheringRules.Components, diagonals touch); a failed nearest route lets the next tile of the same
                // vein try (attempts bounded to twice the direct count)
                List<(int2 p, AIMemory.Ore o)> ores;
                using (AIFrameProf.S(""cand.mem.list"")) ores = AIMemory.RememberedOres(o.pos, ObjectID.None, 0);   // nearest first   // 모드성능2 R0: the list and the veins apart
                int[] veins;   // the vein of each ore
                using (AIFrameProf.S(""cand.mem.veins"")) veins = AIGatheringRules.ComponentIds(ores, v => (int)v.o.ore, v => v.p.x, v => v.p.y);
                var veinDone = new HashSet<int>();
                for (int oi = 0; oi < ores.Count; oi++)
                {
                    var r = ores[oi];
                    var words = AIMemory.WordsOf(r.p, r.o.ore);
                    string k = words.Key;
                    if (k == curKey) continue;
                    Action<TunnelPlan, string> complete = (plan, why) =>
                    {
                    if (plan == null) { blocks.Add($""기억한 광석 ({r.p.x},{r.p.y}): {why}""); if (gatherOre && r.o.ore == wantedFirst && why.Contains(""도구 부족"") && AITunnel.LastToolShortRed > 0) toolRed = MinRed(toolRed, AITunnel.LastToolShortRed); return; }
                    lRemember.Add(new AICandidate { kind = ""dig"", key = k, tile = r.p, digWall = true, targetLabel = words.Target, itemId = r.o.ore, progress = gatherOre && wanted.Contains(r.o.ore),
                        seenAgo = AIMemory.Ago(r.o.seenUnix) });
                    };
                    bool goalOre = wanted.Contains(r.o.ore) || extraItems.Contains(words.Item);
                    // review 작은 것 4 (2026-11-08): direct routes only for a gather / craft step (follow, explore and others keep
                    // remembered ores in the list), and one per vein: an ore next to one already made direct is the same walk
                    bool stepUsesOres = AIFieldChoices.StepGathers(Goal.kind);   // D6: a smelt put short of ore too
                    int vein = veins[oi];
                    bool veinTaken = veinDone.Contains(vein);
                    // 채집 스크립트 (실기 1 B1): while the script decides, an ore whose way was not found from about here (or a far walk's
                    // stop) is not tried again (the tries go to the next ones) — the member's failure memory (AIWayLayer.Memory)
                    if (stepUsesOres && goalOre && !veinTaken && direct < DirectGoalOres && attempts < DirectGoalOres * 2 + moreAttempts && !(AIBrain.GatherScriptInCharge && AIWayLayer.Memory.PlanNoneOut(r.p, alsoTrip: true)))
                    {
                        attempts++;
                        foreach (var step in PreparePlan(server, player, r.p)) yield return step;
                        var p = PlanC(server, player, r.p, out string pwhy);
                        var says = AIWayLayer.Memory.PlanResult(r.p, p, k, ref pwhy);
                        if (says == WayPlanSays.None) p = null;   // a pocket's first leg is no way
                        if (p != null) { direct++; veinDone.Add(vein); }
                        complete(p, pwhy);   // a failed route is a block note; the vein's next tile may still try
                        AIWayLayer.Memory.Planned(r.p, says, pwhy, k);
                    }
                    else DeferRoute(k, r.p, words.Label, complete, pending: !veinTaken);
                    yield return 0;
                }
            }
            yield return 0;
        }

";
}
