// Offline execution harness for AISmelt.Facts, AICook.Facts, and AIReportWorld.Facts capture helpers.
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

public static class Program
{
    static int _ok, _fail;
    static readonly List<string> _failed = new List<string>();

    internal static void Check(bool cond, string what)
    {
        Console.WriteLine($"  [{(cond ? "OK" : "FAIL")}] {what}");
        if (cond) _ok++;
        else { _fail++; _failed.Add(what); }
    }

    static void TestBossMarkerCapture()
    {
        AICombatBossRead.ActiveMarkers.Clear();
        AICombatBossRead.CollectCalls = 0;
        AIMemory.RememberedBosses.Clear();
        AIPlayerSpikeMod.Errors.Clear();

        var world = new World();
        AICombatBossRead.ActiveMarkers.Add(new AICombatBossRead.ActiveBossMarker
        {
            BossId = ObjectID.BossLarva,
            Pos = new float3(180.2f, 0f, -40.4f),
        });
        AICombatBossRead.ActiveMarkers.Add(new AICombatBossRead.ActiveBossMarker
        {
            BossId = ObjectID.SlimeBoss,
            Pos = new float3(100f, 0f, 100f),
        });
        AIMemory.RememberedBosses.Add(new AIMemory.Boss { id = ObjectID.BossLarva, tile = new int2(-200, 0), seenUnix = 900 });
        AIMemory.RememberedBosses.Add(new AIMemory.Boss { id = ObjectID.SlimeBoss, tile = new int2(110, 100), seenUnix = 800 });
        AIMemory.RememberedBosses.Add(new AIMemory.Boss { id = ObjectID.SlimeBoss, tile = new int2(300, 100), seenUnix = 700 });
        AIMemory.RememberedBosses.Add(new AIMemory.Boss { id = ObjectID.LarvaHiveBoss, tile = new int2(-50, 80), seenUnix = 600 });

        var bossPlaces = AIReportWorldGather.CaptureBossPlaces(world);
        var huntTargets = AIReportWorldGather.HuntTargetsFromBossPlaces(bossPlaces);
        var rf = new ReportFacts
        {
            Unix = 1000,
            O = new AIObservation { pos = new float3(0f, 0f, 0f) },
            BaseTile = new int2(0, 0),
            BossPlaces = bossPlaces,
            HuntTargets = huntTargets,
            Stock = new ReportStockFacts(),
        };
        rf.PlacesSnap = AIReportWorldGather.CapturePlaces(world, rf);
        var wf = AIReportWorldGather.WorldFactsGather(rf);
        string placesJson = AIReportWorld.PlacesFields(wf, (ICollection<string>)null, slim: false, s => s);
        string canDoJson = AIReportWorld.CanDoField(wf, canRecoverGrave: false, s => s);
        string canDo4Zone = AIReportWorld.CanDoObject4Zone(wf, canRecoverGrave: false, s => s);

        Check(
            AICombatBossRead.CollectCalls == 1
            && wf.Places.Bosses.Count == 4
            && placesJson.Contains("boss:BossLarva@180,-40")
            && !placesJson.Contains("boss:BossLarva@-200,0")
            && placesJson.Contains("boss:SlimeBoss@100,100")
            && placesJson.Contains("boss:SlimeBoss@300,100")
            && !placesJson.Contains("boss:SlimeBoss@110,100")
            && placesJson.Contains("boss:LarvaHiveBoss@-50,80")
            && canDoJson.Contains("boss:BossLarva@180,-40")
            && !canDoJson.Contains("boss:BossLarva@-200,0")
            && canDoJson.Contains("boss:SlimeBoss@100,100")
            && canDoJson.Contains("boss:SlimeBoss@300,100")
            && !canDoJson.Contains("boss:SlimeBoss@110,100")
            && canDoJson.Contains("boss:LarvaHiveBoss@-50,80")
            && canDo4Zone.Contains("boss:BossLarva@180,-40")
            && !canDo4Zone.Contains("boss:BossLarva@-200,0")
            && canDo4Zone.Contains("boss:SlimeBoss@100,100")
            && canDo4Zone.Contains("boss:SlimeBoss@300,100")
            && !canDo4Zone.Contains("boss:SlimeBoss@110,100")
            && canDo4Zone.Contains("boss:LarvaHiveBoss@-50,80")
            && AIPlayerSpikeMod.Errors.Count == 0,
            "RC20 active boss marker capture merges once for places and can_do.hunt, overriding BossLarva by ID and preserving distant stationary bosses");

        AICombatBossRead.ActiveMarkers.Clear();
        AICombatBossRead.CollectCalls = 0;
        AIMemory.RememberedBosses.Clear();
    }

    public static int Main()
    {
        CaptureTests.Run();
        TestBossMarkerCapture();
        Console.WriteLine(_fail == 0
            ? $"REPORT CAPTURE CHECKS OK ({_ok})"
            : $"REPORT CAPTURE FAILED {_fail} of {_ok + _fail}");
        if (_fail > 0)
        {
            foreach (var f in _failed) Console.WriteLine("  - " + f);
        }
        return _fail;
    }
}
