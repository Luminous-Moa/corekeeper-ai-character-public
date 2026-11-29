// monohost — runs a Mono-compiled exe in Unity's embedded 64-bit Mono (EmbedRuntime\mono-2.0-bdwgc.dll, the runtime the
// 64-bit game embeds) from a .NET x64 process: the 64-bit counterpart of monocheck.sh's 32-bit mono.exe (기억 통합 SQLite 단계 A,
// runtime-provider.md 4절). Used by mono64check.sh.
// x64 host for Unity's embedded Mono (mono-2.0-bdwgc.dll, the same runtime the 64-bit game embeds): runs a Mono-compiled exe
using System;
using System.Runtime.InteropServices;

static class H
{
    const string M = "mono-2.0-bdwgc.dll";
    [DllImport(M)] static extern void mono_set_dirs(string assemblyDir, string configDir);
    [DllImport(M)] static extern void mono_set_assemblies_path(string path);
    [DllImport(M)] static extern IntPtr mono_jit_init_version(string name, string version);
    [DllImport(M)] static extern IntPtr mono_domain_assembly_open(IntPtr domain, string path);
    [DllImport(M)] static extern int mono_jit_exec(IntPtr domain, IntPtr assembly, int argc, string[] argv);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool SetDllDirectoryW(string p);

    static int Main(string[] a)
    {
        // a[0] = EmbedRuntime dir, a[1] = lib dir (…/lib), a[2] = etc dir, a[3] = corlib dir (unityjit-win32), a[4] = exe, rest = args
        SetDllDirectoryW(a[0]);
        mono_set_dirs(a[1], a[2]);
        mono_set_assemblies_path(a[3]);
        IntPtr d = mono_jit_init_version("host", "v4.0.30319");
        IntPtr asm = mono_domain_assembly_open(d, a[4]);
        if (asm == IntPtr.Zero) { Console.WriteLine("assembly open failed"); return 9; }
        var argv = new string[a.Length - 4];
        Array.Copy(a, 4, argv, 0, argv.Length);
        return mono_jit_exec(d, asm, argv.Length, argv);
    }
}
