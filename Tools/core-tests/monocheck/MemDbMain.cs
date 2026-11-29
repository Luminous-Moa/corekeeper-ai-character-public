// 기억 통합 SQLite 단계 A: the entry of mono64check.sh (MemDbCheck.cs on the 64-bit embedded Mono)
using System;

// the entry of the 64-bit check (mono64check.sh runs this exe in the embedded 64-bit Mono)
public static class MemDbCheckMain
{
    public static int Main()
    {
        Console.WriteLine("memory database (AIMemWriter / winsqlite3) on the 64-bit embedded Mono");
        int fail = MemDbCheck.Run();
        Console.WriteLine(fail == 0 ? "MONO64 MEMDB OK" : "MONO64 MEMDB FAILED " + fail);
        return fail;
    }
}
