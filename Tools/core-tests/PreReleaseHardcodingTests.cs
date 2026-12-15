using System;
using System.IO;
using System.Text.RegularExpressions;

internal static class PreReleaseHardcodingTests
{
    private static string Between(string source, string start, string end)
    {
        int i = source.IndexOf(start, StringComparison.Ordinal);
        int j = i < 0 ? -1 : source.IndexOf(end, i + start.Length, StringComparison.Ordinal);
        return j < 0 ? "" : source.Substring(i, j - i);
    }

    public static void Run()
    {
        string sdk = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "HeadlessTools", "Editor", "HeadlessSdk.cs"));
        string build = Regex.Replace(Between(sdk, "public static void BuildAndInstall()", "catch (Exception"), @"\s+", " ");
        Program.Check(build.Contains("var displayName = mt.GetField(\"displayName\");")
            && build.Contains("if (string.IsNullOrWhiteSpace((string)displayName.GetValue(meta))) { displayName.SetValue(meta, \"AI Player Spike\"); metaField.SetValue(settings, meta); changed = true; }")
            && Regex.Matches(build, @"\.SetValue\(meta,").Count == 1,
            "HeadlessSdk fills only a blank display name and preserves all other metadata");
        foreach (string flag in new[] { "skipSafetyChecks", "accessesExtraAssemblies" })
            Program.Check(build.Contains("if (!(bool)mt.GetField(\"" + flag + "\").GetValue(meta)) Debug.LogWarning("),
                "HeadlessSdk warns when disabled: " + flag);
        Program.Check(build.Contains("bool changed = false;")
            && build.Contains("new[] { \"buildBundles\", \"buildLinux\" }")
            && build.Contains("if (!(bool)field.GetValue(settings)) continue; field.SetValue(settings, false); changed = true;")
            && build.Contains("if (changed) { EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets(); }")
            && Regex.Matches(build, @"EditorUtility\.SetDirty|AssetDatabase\.SaveAssets").Count == 2,
            "HeadlessSdk disables enabled build options and saves only changed settings");

        string commands = Between(BagTidyTests.Src("AIBody.cs"), "string[] TestCommands =", "};");
        Program.Check(commands.Contains("\"unused\"") && commands.Contains("\"maintlost\""),
            "unused and maintlost are test commands");
        string chat = BagTidyTests.Src("AIPlayerSpikeMod.Chat.cs");
        Refusal(Between(chat, "if (AIBody.IsTestCommand(arg) && !AIBody.TestCommandsOn", "switch (arg)"), "{arg}");
        string size = Between(BagTidyTests.Src("AIBody.Commands.cs"), "public static void ToolSizeCommand(", "\n    }");
        Refusal(Between(size, "if (!TestCommandsOn)", "\n        }"), "farm size");
        foreach (string cmd in new[] { "farm", "cook" })
        {
            string src = BagTidyTests.Src(cmd == "farm" ? "AIFarm.cs" : "AICook.cs");
            string forget = Between(src, "if (a == \"잊기\" || a == \"forget\")", "int n =");
            Program.Check(Regex.IsMatch(forget, @"forget""\)\s*\{\s*if \(!AIBody\.TestCommandsOn\)"),
                cmd + " forget checks the switch before clearing memory");
            Refusal(Between(forget, "if (!AIBody.TestCommandsOn)", "\n            }"), cmd + " 잊기");
        }
        string pending = Between(BagTidyTests.Src("AIMaintenance.TestPut.cs"), "public static string TestOnlyCorruptPending(", "mode = string.");
        Program.Check(Regex.IsMatch(pending, @"\)\s*\{\s*if \(!AIBody\.TestCommandsOn\)")
            && pending.Contains("log = \"result='test commands off'\"; return \"시험용 명령이 꺼져 있음\";"),
            "maintlost refuses before reading pending state");
    }

    private static void Refusal(string block, string command)
    {
        string reply = Between(block, "Reply(", ");");
        Program.Check(block.Contains("Log(") && block.Contains("return;") && reply.Contains("/ai " + command)
            && !reply.Contains("testcmds.on") && !reply.Contains("TestSwitchPath"),
            "Refusal logs and replies without a switch filename for /ai " + command);
    }
}
