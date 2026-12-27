// FACILITYDEATH: who broke a base facility (AIFacilityDeath.cs), read from the sources — its one caller, where the watch system is put,
// what is read on which tick, and that nothing of the measuring switch and its lines is left.
using System;
using System.IO;
using System.Text.RegularExpressions;

public static class FacilityDeathTests
{
    static string Src(string name) => Regex.Replace(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n"), @"//[^\n]*", "");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal);
        if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int j = b; j < src.Length; j++) { if (src[j] == '{') depth++; else if (src[j] == '}' && --depth == 0) return src.Substring(i, j - i + 1); }
        return "";
    }

    public static void Run()
    {
        string s = Src("AIFacilityDeath.cs"), update = Body(Src("AIPlayerSpikeMod.cs"), "public void Update()");
        string frame = Body(s, "public static void Frame(World server)"), read = Body(s, "static void ReadDead(World server, NativeArray<Entity> dead)"), who = Body(s, "static string WhoOf(World server, EntityManager em, Entity e)");
        int hosted = update.IndexOf("        if (hosted)\n        {\n", StringComparison.Ordinal), hoe = update.IndexOf("AIFarmPlotBook.ObserveHostHoe(server);", StringComparison.Ordinal);
        int call = update.IndexOf("try { AIFacilityDeath.Frame(server); } catch (Exception e)", StringComparison.Ordinal), members = update.IndexOf("foreach (var a in AIAgent.All)", StringComparison.Ordinal);
        bool caller = hosted > 0 && hoe > hosted && call > hoe && members > call && Regex.Matches(update, @"AIFacilityDeath\.").Count == 1;
        int same = frame.IndexOf("if (_world == server) return;", StringComparison.Ordinal), there = frame.IndexOf("if (server.GetExistingSystemManaged<FacilityDeathWatchSystem>() != null) return;", StringComparison.Ordinal), make = frame.IndexOf("server.GetOrCreateSystemManaged<FacilityDeathWatchSystem>()", StringComparison.Ordinal);
        bool put = same > 0 && there > same && make > there && Regex.Matches(s, @"GetOrCreateSystemManaged<FacilityDeathWatchSystem>").Count == 1 && frame.Contains("simulation.AddSystemToUpdateList(watch);") && frame.Contains("simulation.SortSystems();")
            && s.Contains("AIFacilityDeath.Tick(World, dead);\n        AIDeathWatch.Tick(World, dead, _ground, _holders);") && Regex.Matches(s, @"_dead\.ToEntityArray\(").Count == 1
            && s.Contains("[DisableAutoCreation]\n[UpdateInGroup(typeof(Unity.NetCode.PredictedSimulationSystemGroup))]\n[UpdateAfter(typeof(SetEntitiesDestroyedSystem))]\n[UpdateBefore(typeof(DropLootSystem))]\npublic sealed partial class FacilityDeathWatchSystem : SystemBase");
        Program.Check(caller && put, $"FACILITYDEATH wiring: called once in Update, hosted, after the host hoe and before the members (caller={caller}); the system made once a world, between the destroyed flag and the loot drop, the dead listed once for the facilities and then for what fell out of what (put={put})");

        bool first = read.StartsWith("static void ReadDead(World server, NativeArray<Entity> dead)\n    {\n        if (dead.Length == 0)", StringComparison.Ordinal) && Regex.Matches(read, @"Contents\(server, e\)").Count == 1 && read.IndexOf("Contents(server, e)", StringComparison.Ordinal) > read.IndexOf("d = new Death {", StringComparison.Ordinal);
        bool names = read.Contains("if (d.Who == \"\" && _round - d.NameAt >= NameTicks)") && s.Contains("const int NameTicks = 10;") && who.Contains("!em.Exists(a)") && who.Contains("id == ObjectID.None ? \"\"");
        bool cattle = read.Contains("AIBaseStockReader.IsCattle(em, e)") && Regex.Matches(Src("AIBaseStock.cs"), @"CraftingType\.Cattle").Count == 1 && !s.Contains("CraftingType.");
        Program.Check(first && names && cattle, $"FACILITYDEATH what is read: nothing with no dead entity, a chest's contents on the first tick seen alone (first={first}); a name looked for 10 ticks apart till one is read, then kept (names={names}); cattle left out by the one test of the base stock read (cattle={cattle})");

        bool gone = !s.Contains("facility-watch") && !s.Contains("AIFileFlags") && !s.Contains("DescriptionBuffer") && !s.Contains("PaintableObjectCD") && !s.Contains("\"FACILITY");
        Program.Check(gone, "FACILITYDEATH no measuring switch and no measuring line left");
    }
}
