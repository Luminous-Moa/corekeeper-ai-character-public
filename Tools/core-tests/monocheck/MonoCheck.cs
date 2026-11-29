// The scene replay checks that must run on the game's own runtime (Unity Mono 6.13 with the game's mscorlib, md5 7dd1e2f3…):
// S0 code review M1 — a copy-constructed list starts at version 0 whatever it holds, so the W text cache must also
// compare the object (AIWTextCache). Run by monocheck.sh (gates.sh runs it when the Unity editor's Mono is there).
using System; using System.Collections.Generic; using System.Reflection;
class P {
  static int V(object c){ var f=c.GetType().GetField("_version",BindingFlags.Instance|BindingFlags.NonPublic); return f==null?-999:(int)f.GetValue(c); }
  static int Main(){
    int fail=0; void Check(bool ok,string w){ Console.WriteLine((ok?"  [OK] ":"  [FAIL] ")+w); if(!ok) fail++; }
    Console.WriteLine("corlib: "+typeof(object).Assembly.Location+" runtime: "+Type.GetType("Mono.Runtime")?.GetMethod("GetDisplayName",BindingFlags.NonPublic|BindingFlags.Static)?.Invoke(null,null));
    var first=new List<int>(new List<int>{1,2,3}); var second=new List<int>(new List<int>{9});
    Check(V(first)==V(second), "copy-constructed lists share version "+V(first)+" "+V(second));
    var c=new AIWTextCache<string>(); c.Put("ai1",first,V(first),"[1,2,3]");
    Check(!c.TryGet("ai1",second,V(second),out _), "M1 fixed cache: a new list is not served the old text");
    Check(c.TryGet("ai1",first,V(first),out var t)&&t=="[1,2,3]", "M1 fixed cache: the same unchanged list keeps its text");
    first.Add(4); Check(!c.TryGet("ai1",first,V(first),out _), "M1 fixed cache: a change moves the version");
    Console.WriteLine("S0 live run: the frozen W fields' text (AIWText.Freeze / Of)"); fail+=FreezeCheck.Run();
    Console.WriteLine("game facts data layer (AIGameFacts): unpack and lookups"); fail+=GameFactsCheck.Run();
    Console.WriteLine("record writer (AIRecordWriter): File.Replace and the thread on Mono"); fail+=RecWriterCheck.Run();
    Console.WriteLine("memory database (AIMemWriter, winsqlite3 P/Invoke) on 32-bit Mono"); fail+=MemDbCheck.Run();   // 기억 통합 SQLite 단계 A
    Console.WriteLine(fail==0?"MONOCHECK OK":"MONOCHECK FAILED "+fail); return fail;
  }
}
