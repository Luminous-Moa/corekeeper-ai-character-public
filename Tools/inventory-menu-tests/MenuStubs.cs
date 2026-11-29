// N3 (2026-11-09 재실기): the clock and the log the actual menu's look memory reads (not part of the shared life-inventory stubs).
using System.Collections.Generic;
namespace UnityEngine { public static class Time { public static float realtimeSinceStartup; } }
public static class AIPlayerSpikeMod { public static readonly List<string> Lines = new List<string>(); public static void Log(string s) => Lines.Add(s); public static void LogError(string s, System.Exception e) => Lines.Add("ERROR " + s + " " + e.Message); }

// 검수 2 N-F6: the frame profiler section (production AIFrameProf.S); this one adds the wall time of each section offline
public static class AIFrameProf {public static readonly Dictionary<string,(double ms,int n)> Sections=new();public readonly struct Scope:IDisposable {readonly string _n;readonly long _t0;public Scope(string n){_n=n;_t0=System.Diagnostics.Stopwatch.GetTimestamp();}public void Dispose(){double ms=(System.Diagnostics.Stopwatch.GetTimestamp()-_t0)*1000.0/System.Diagnostics.Stopwatch.Frequency;Sections.TryGetValue(_n,out var x);Sections[_n]=(x.ms+ms,x.n+1);}}public static Scope S(string name)=>new Scope(name);}
