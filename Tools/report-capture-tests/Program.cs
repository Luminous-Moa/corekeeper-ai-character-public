// Offline execution harness for AISmelt.Facts, AICook.Facts, and AIReportWorld.Facts capture helpers.
using System;
using System.Collections.Generic;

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

    public static int Main()
    {
        CaptureTests.Run();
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
