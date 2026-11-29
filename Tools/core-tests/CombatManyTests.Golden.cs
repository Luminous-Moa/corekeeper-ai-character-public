// CMY 검수 4 중요 1 (2026-11-26; session 코어키퍼-AI-캐릭터 work/2026-11/2026-11-26-여러마리-원거리/code-review-4.md): the switch off
// (no AIPlayers/combatorbit.on, P = Default, ManyWay 0) walks exactly as d18ef53b. GoldenD18 below was printed by d18ef53b's own Frame and
// CSM (this file dropped into a d18ef53b checkout, `dotnet run -c Release -- --golden-print`); the off path must give the very same counts
// and times, run for run. A change of the CSM itself (its foes, its body) changes them too — then print again from d18ef53b, never from here.
using System;
using System.Collections.Generic;
using System.Globalization;

public static partial class CombatManyTests
{
    static List<Scene> GoldenScenes()
    {
        float ang(Random r) => (float)(r.NextDouble() * Math.PI * 2);
        float cs(float a) => (float)Math.Cos(a); float sn(float a) => (float)Math.Sin(a);
        Func<int, int, bool> room12 = (x, y) => x < -6 || x > 5 || y < -6 || y > 5;
        Func<int, int, bool> pocket = (x, y) => x < -1 || Math.Abs(y) > 1 && x < 3;
        return new List<Scene>
        {
            new Scene { Name = "g open cav2", Runs = 8, Make = (i, r) => { float a = ang(r); return new List<Foe> { Cav(1, 7f * cs(a), 7f * sn(a)), Cav(2, 7f * cs(a + 0.5f), 7f * sn(a + 0.5f)) }; } },
            new Scene { Name = "g west wall cav2", Runs = 8, Wall = (x, y) => x <= -3, Make = (i, r) => { float a = (float)((r.NextDouble() - 0.5) * 1.2); return new List<Foe> { Cav(1, 7f * cs(a), 7f * sn(a) + 0.5f), Cav(2, 7.5f * cs(a), 7.5f * sn(a) - 0.5f) }; } },
            new Scene { Name = "g NW corner cav2", Runs = 8, Wall = (x, y) => x <= -3 || y >= 3, Make = (i, r) => { float a = (float)(-Math.PI / 4 + (r.NextDouble() - 0.5) * 1.0); return new List<Foe> { Cav(1, 7f * cs(a), 7f * sn(a)), Cav(2, 7.5f * cs(a + 0.3f), 7.5f * sn(a + 0.3f)) }; } },
            new Scene { Name = "g tunnel4 dead end cav2", Runs = 8, MeX = -2f, MeY = -0.5f, Wall = (x, y) => y > 1 || y < -2 || x < -6, Make = (i, r) => new List<Foe> { Cav(1, 6f, 0f), Cav(2, 6.8f, -1f) } },
            new Scene { Name = "g slime3 r3", Runs = 8, Make = (i, r) => { float a = ang(r); return new List<Foe> { Slime(1, 3f * cs(a), 3f * sn(a)), Slime(2, 3f * cs(a + 2.1f), 3f * sn(a + 2.1f)), Slime(3, 3f * cs(a + 4.2f), 3f * sn(a + 4.2f)) }; } },
            new Scene { Name = "g room12 cav3", Runs = 8, MeX = -0.5f, MeY = -0.5f, Wall = room12, Make = (i, r) => { float a = ang(r); return new List<Foe> { Cav(1, -0.5f + 5f * cs(a), -0.5f + 5f * sn(a)), Cav(2, -0.5f + 5f * cs(a + 2.1f), -0.5f + 5f * sn(a + 2.1f)), Cav(3, -0.5f + 5f * cs(a + 4.2f), -0.5f + 5f * sn(a + 4.2f)) }; } },
            new Scene { Name = "g corner reopen", Runs = 6, Wall = pocket, Make = (i, r) => new List<Foe> { Cav(1, 6f, 0.5f), Cav(2, 6.5f, -0.5f), Cav(3, 16f, 0f) } },
            new Scene { Name = "g shaman1 caveling1", Runs = 6, Make = (i, r) => { float a = ang(r); return new List<Foe> { Shaman(1, 8f * cs(a), 8f * sn(a)), Cav(2, 7f * cs(a + 1f), 7f * sn(a + 1f)) }; } },
        };
    }
    static string GoldenLine(string name, Tally t)
    {
        string R(float v) => v.ToString("R", CultureInfo.InvariantCulture);
        return $"{name}|d{t.Downs} h{t.Hits} o{t.Overlap} k{t.Kills} s{t.Shots} c{t.Corners} w{t.Switches} r{t.Reopens} sw{t.Swings} ss{t.StandShots} t{R(t.Time)} dg{R(t.DodgeTime)} f{R(t.Flips)}";
    }
    public static int GoldenPrint() { foreach (var s in GoldenScenes()) Console.WriteLine(GoldenLine(s.Name, Sim(s, 11))); return 0; }

    static readonly string[] GoldenD18 =
    {
        // GOLDEN-D18-BEGIN (printed by d18ef53b, 2026-11-26)
        "g open cav2|d0 h0 o0 k16 s64 c0 w0 r0 sw0 ss0 t45.59959 dg0 f8",
        "g west wall cav2|d0 h0 o0 k16 s64 c0 w0 r0 sw0 ss0 t53.949463 dg0 f14",
        "g NW corner cav2|d0 h10 o4 k16 s64 c0 w0 r0 sw0 ss0 t70.4997 dg8.900016 f8",
        "g tunnel4 dead end cav2|d0 h16 o8 k16 s64 c0 w0 r0 sw0 ss0 t71.999794 dg14.400037 f56",
        "g slime3 r3|d0 h0 o0 k24 s120 c0 w0 r0 sw0 ss0 t56.399426 dg0 f92",
        "g room12 cav3|d0 h2 o0 k24 s96 c0 w0 r0 sw0 ss0 t320.44528 dg12.150028 f10",
        "g corner reopen|d0 h18 o6 k18 s30 c6 w12 r6 sw24 ss0 t71.699776 dg21.299961 f6",
        "g shaman1 caveling1|d0 h0 o0 k12 s48 c0 w0 r0 sw0 ss0 t39.04969 dg9.350018 f12",
        // GOLDEN-D18-END
    };

    static void Golden()
    {
        var sc = GoldenScenes(); var bad = new List<string>();
        for (int k = 0; k < sc.Count; k++)
        {
            string now = GoldenLine(sc[k].Name, Sim(sc[k], 11, CombatScriptParams.Default));
            string then = k < GoldenD18.Length ? GoldenD18[k] : "(none)";
            if (now != then) bad.Add($"now [{now}] d18ef53b [{then}]");
        }
        Program.Check(GoldenD18.Length == sc.Count && bad.Count == 0, $"CMY 검수 4 중요 1: the switch off (P = Default, ManyWay 0) walks run for run as d18ef53b — counts and times the same in {sc.Count} CSM scenes {string.Join(" · ", bad)}");
        Program.Check(ReferenceEquals(CombatScriptParams.ManyOf(false), CombatScriptParams.Default), "CMY 검수 4 중요 1: ManyOf(false) is Default itself");
    }
}
