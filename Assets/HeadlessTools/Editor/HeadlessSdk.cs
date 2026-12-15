// Headless helpers that drive the Mod SDK's own editor code from the command line:
//   Unity.exe -batchmode -quit -projectPath <sdk> -executeMethod HeadlessSdk.ImportGameFiles
//   Unity.exe -batchmode -quit -projectPath <sdk> -executeMethod HeadlessSdk.CreateMod
//   Unity.exe -batchmode -quit -projectPath <sdk> -executeMethod HeadlessSdk.BuildAndInstall
//   Unity.exe -batchmode -quit -projectPath <sdk> -executeMethod HeadlessSdk.CompileCheck   (compile only, no install)
// Everything is resolved by reflection so this assembly compiles even before the
// game assemblies are imported (when the SDK's own editor assembly cannot compile yet).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

public static class HeadlessSdk
{
    private const string GamePath = @"C:\Program Files (x86)\Steam\steamapps\common\Core Keeper";
    private const string GamePathPrefKey = "PugMod/SDKWindow/GamePath";
    private const string ModName = "AIPlayerSpike";

    private static Type FindType(string fullName)
    {
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            var t = asm.GetType(fullName, false);
            if (t != null) return t;
        }
        throw new Exception("Type not found: " + fullName);
    }

    private static void Fail(Exception e)
    {
        Debug.LogError("[HeadlessSdk] FAILED: " + e);
        EditorApplication.Exit(1);
    }

    // Equivalent of Mod SDK window > Update SDK > Update Game Files.
    public static void ImportGameFiles()
    {
        try
        {
            EditorPrefs.SetString(GamePathPrefKey, GamePath);

            var settingsType = FindType("PugMod.ImporterSettings");
            var settings = settingsType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static).GetValue(null);
            var importer = FindType("PugMod.ImporterWindow");
            var method = importer.GetMethod("UpdateFromGamePath", BindingFlags.Public | BindingFlags.Static);
            var args = new object[] { settings, GamePath, null };
            method.Invoke(null, args);
            var added = (System.Collections.Generic.List<string>)args[2];
            Debug.Log($"[HeadlessSdk] Imported {added?.Count ?? 0} game assemblies: {string.Join(", ", added ?? new System.Collections.Generic.List<string>())}");

            var target = UnityEditor.Build.NamedBuildTarget.Standalone;
            var defines = PlayerSettings.GetScriptingDefineSymbols(target);
            if (!defines.Contains("USE_PUG_OTHER"))
            {
                PlayerSettings.SetScriptingDefineSymbols(target, defines + ";USE_PUG_OTHER");
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[HeadlessSdk] ImportGameFiles done");
        }
        catch (Exception e) { Fail(e); }
    }

    // Registers the game version tag (needs the SDK editor assembly, i.e. after import compiled).
    // Equivalent of Mod SDK window > Create Mod > Create, for a mod named AIPlayerSpike.
    public static void CreateMod()
    {
        try
        {
            EditorPrefs.SetString(GamePathPrefKey, GamePath);
            try
            {
                FindType("PugMod.GameVersionTagRegistry").GetMethod("TryRegisterFromGamePath").Invoke(null, new object[] { GamePath });
            }
            catch (Exception e) { Debug.LogWarning("[HeadlessSdk] version tag registration failed: " + e.Message); }

            if (FindSettings() != null)
            {
                Debug.Log("[HeadlessSdk] Mod already exists");
                return;
            }
            var window = FindType("PugMod.ModBuilderWindow");
            var settings = window.GetMethod("CreateNewMod", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { ModName });
            if (settings == null) throw new Exception("CreateNewMod returned null");
            Debug.Log("[HeadlessSdk] CreateMod done");
        }
        catch (Exception e) { Fail(e); }
    }

    private static ScriptableObject FindSettings()
    {
        var settingsType = FindType("ModBuilderSettings");
        foreach (var guid in AssetDatabase.FindAssets("t:ModBuilderSettings"))
        {
            var so = AssetDatabase.LoadAssetAtPath(AssetDatabase.GUIDToAssetPath(guid), settingsType) as ScriptableObject;
            if (so == null) continue;
            var meta = settingsType.GetField("metadata").GetValue(so);
            var name = (string)meta.GetType().GetField("name").GetValue(meta);
            if (name == ModName) return so;
        }
        return null;
    }

    // Equivalent of Mod SDK window > Create Mod > "Install" (local export) into
    // <game>/CoreKeeper_Data/StreamingAssets/Mods/AIPlayerSpike.
    public static void BuildAndInstall()
    {
        try
        {
            var settings = FindSettings();
            if (settings == null) throw new Exception("Mod settings for " + ModName + " not found");
            var settingsType = settings.GetType();

            bool changed = false;
            foreach (string name in new[] { "buildBundles", "buildLinux" })
            {
                var field = settingsType.GetField(name);
                if (!(bool)field.GetValue(settings)) continue;
                field.SetValue(settings, false);
                changed = true;
            }

            var metaField = settingsType.GetField("metadata");
            var meta = metaField.GetValue(settings);
            var mt = meta.GetType();
            if (!(bool)mt.GetField("skipSafetyChecks").GetValue(meta))
                Debug.LogWarning("[HeadlessSdk] skipSafetyChecks is false in the mod settings.");
            if (!(bool)mt.GetField("accessesExtraAssemblies").GetValue(meta))
                Debug.LogWarning("[HeadlessSdk] accessesExtraAssemblies is false in the mod settings.");
            var displayName = mt.GetField("displayName");
            if (string.IsNullOrWhiteSpace((string)displayName.GetValue(meta)))
            {
                displayName.SetValue(meta, "AI Player Spike");
                metaField.SetValue(settings, meta);
                changed = true;
            }
            if (changed)
            {
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssets();
            }

            var modsPath = Path.Combine(GamePath, "CoreKeeper_Data", "StreamingAssets", "Mods");
            Directory.CreateDirectory(modsPath);

            bool ok = false;
            var builder = FindType("PugMod.ModBuilder");
            var build = builder.GetMethod("BuildMod", BindingFlags.Public | BindingFlags.Static);
            build.Invoke(null, new object[] { settings, modsPath, (Action<bool>)(s => ok = s), true });
            if (!ok) throw new Exception("ModBuilder.BuildMod reported failure");

            var manifest = Path.Combine(modsPath, ModName, "ModManifest.json");
            Debug.Log("[HeadlessSdk] BuildAndInstall done: " + manifest + "\n" + File.ReadAllText(manifest));
            WriteInstallMark(Path.Combine(modsPath, ModName));
        }
        catch (Exception e) { Fail(e); }
    }

    // scene replay S0b (AIInstallMark in the mod's Core): which code was installed — the commit, the branch, uncommitted
    // changes under Assets/AIPlayerSpike, and the installed scripts' hash; the game checks the hash and puts the commit
    // into every scene (hdr.code). A marker that cannot be written only logs a warning (the install itself stands).
    private static void WriteInstallMark(string modDir)
    {
        try
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string commit = Git(project, "rev-parse HEAD"), branch = Git(project, "rev-parse --abbrev-ref HEAD");
            // a change of content against the commit, or a new file (S0 live run: not a line-ending-only difference — Unity
            // rewrites AIPlayerSpike.asset with other line endings, which "status --porcelain" called dirty)
            bool dirty = Git(project, "diff HEAD --ignore-cr-at-eol --name-only -- Assets/AIPlayerSpike") != ""
                || Git(project, "ls-files --others --exclude-standard -- Assets/AIPlayerSpike") != "";
            string sources = SourcesHash(Path.Combine(modDir, "Scripts", "Scripts"));
            string time = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
            string json = "{\"commit\":\"" + commit + "\",\"branch\":\"" + branch.Replace("\"", "") + "\",\"dirty\":" + (dirty ? "true" : "false")
                + ",\"time\":\"" + time + "\",\"sources\":\"" + sources + "\"}";
            File.WriteAllText(Path.Combine(modDir, "install-mark.json"), json, new UTF8Encoding(false));
            Debug.Log("[HeadlessSdk] install mark: " + json);
        }
        catch (Exception e) { Debug.LogWarning("[HeadlessSdk] install mark not written: " + e.Message); }
    }

    private static string Git(string dir, string args)
    {
        var psi = new ProcessStartInfo("git", "-C \"" + dir + "\" " + args) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        using (var p = Process.Start(psi)) { string o = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return o.Trim(); }
    }

    // ---- SourcesHash BEGIN (same text in Assets/AIPlayerSpike/Scripts/Core/AIInstallMark.cs)
    public static string SourcesHash(string scriptsRoot)
    {
        var rel = new List<string>();
        string root = Path.GetFullPath(scriptsRoot).TrimEnd('\\', '/');
        foreach (var f in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            rel.Add(Path.GetFullPath(f).Substring(root.Length + 1).Replace('\\', '/'));
        rel.Sort(StringComparer.Ordinal);
        using (var sha = SHA256.Create())
        {
            foreach (var r in rel)
            {
                byte[] name = Encoding.UTF8.GetBytes(r + "\n");
                sha.TransformBlock(name, 0, name.Length, null, 0);
                byte[] body = File.ReadAllBytes(Path.Combine(root, r));
                sha.TransformBlock(body, 0, body.Length, null, 0);
                sha.TransformBlock(new byte[] { 10 }, 0, 1, null, 0);
            }
            sha.TransformFinalBlock(new byte[0], 0, 0);
            var sb = new StringBuilder();
            for (int i = 0; i < 8; i++) sb.Append(sha.Hash[i].ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString() + ":" + rel.Count.ToString(CultureInfo.InvariantCulture);
        }
    }
    // ---- SourcesHash END

    // Compile only: no build, no install, the game folder is not touched. Runs after the editor opened the project
    // (import + script compile). Exit 0 when every script assembly compiled, 1 otherwise; the log line says which.
    // If the scripts do not compile, Unity may also stop before calling this (non-zero exit): read the log's "error CS".
    public static void CompileCheck()
    {
        try
        {
            bool failed = EditorUtility.scriptCompilationFailed;
            Debug.Log("[HeadlessSdk] CompileCheck: " + (failed ? "FAILED (script compilation failed; see error CS above)" : "ok"));
            EditorApplication.Exit(failed ? 1 : 0);
        }
        catch (Exception e) { Fail(e); }
    }
}
