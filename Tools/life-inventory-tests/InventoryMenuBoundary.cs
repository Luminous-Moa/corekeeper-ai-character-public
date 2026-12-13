// The frame profiler the real inventory primitive times its sections with (no profiling here).
public static class AIFrameProf
{
    public static int Id(string name) => 0;
    public struct Scope : System.IDisposable { public Scope(int id) { } public void Dispose() { } }
    public static Scope S(string name) => default;
}
