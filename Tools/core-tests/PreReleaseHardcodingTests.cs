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
        BridgePort();
        string yesNo = BagTidyTests.Src("AIYesNo.cs");
        Program.Check(Between(yesNo, "W.E = new AIYesNoEngine", "};").Contains("RecordOn = false")
            && yesNo.Contains("RecordOnFile = \"yesno-record.on\"")
            && yesNo.Contains("rec = Has(RecordOnFile) && !Has(RecordOffFile);"),
            "Yes/no recording starts disabled and requires yesno-record.on without yesno-record.off");
        string engine = Between(yesNo, "private static AIYesNoEngine Engine(", "\n    }");
        string refresh = Between(yesNo, "private static void Refresh()", "\n    }");
        string hash = Between(refresh, "if (rec && !W.CodeCheckStarted)", "\n        }");
        Program.Check(yesNo.Contains("public bool CodeCheckStarted;") && engine.Contains("Refresh();")
            && !engine.Contains("AIInstallMark.Check") && hash.Contains("W.CodeCheckStarted = true;")
            && hash.Contains("QueueUserWorkItem") && hash.Contains("AIInstallMark.Check(modDir)"),
            "Yes/no checks the installed code only when recording is first enabled");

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
        Program.Check(!commands.Contains("\"kgdump\"")
            && Regex.IsMatch(chat, @"case ""kgdump"":\s*if \(order > 0\) break;\s*AIKnowledge\.Dump\(server\);"),
            "kgdump is available without test commands and runs once for a group");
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

    private static void BridgePort()
    {
        Program.Check(AIBridgeConfig.TryParsePort(" \uFEFF1\r\n", out int low) && low == 1
            && AIBridgeConfig.TryParsePort("65535", out int high) && high == 65535,
            "Port text accepts BOM, whitespace and both bounds");
        const string decoys = "{\"nested\":[{\"port\":123}],\"note\":\"\\\"port\\\":456\"";
        Program.Check(!AIBridgeConfig.TryReadPortFromConfigJson(decoys + "}", out _)
            && AIBridgeConfig.TryReadPortFromConfigJson(decoys + ",\"port\": 9000}", out int port) && port == 9000,
            "Only a top-level port is used, ignoring nested keys and strings");
        string dir = Path.Combine(Path.GetTempPath(), "bridge-port-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string file = Path.Combine(dir, "bridge-port.txt"), config = Path.Combine(dir, "config.json");
            File.WriteAllText(file, " 9010\n");
            File.WriteAllText(config, "{\"port\":9000}");
            Program.Check(AIBridgeConfig.ResolvePort(dir, config, out string source) == 9010 && source == "bridge-port.txt",
                "Port file overrides config");
            File.WriteAllText(file, "0");
            Program.Check(AIBridgeConfig.ResolvePort(dir, config, out source) == 9000 && source == "config.json",
                "Invalid port file falls back to config");
            foreach (string bad in new[] { "0", "-1", "65536", "4294976296", "12.5", "\"9000\"", "null", "" })
            {
                File.WriteAllText(config, "{\"port\":" + bad + "}");
                Program.Check(AIBridgeConfig.ResolvePort(dir, config, out source) == 8331 && source == "default",
                    "Invalid config port falls back to 8331: " + bad);
            }
        }
        finally { Directory.Delete(dir, true); }
        string planner = BagTidyTests.Src("AIPlanner.cs");
        Program.Check(planner.Contains("if (_bridgeUrl == null) ReloadBridgeUrl();")
            && planner.Contains("GetEnvironmentVariable(\"AI_BRIDGE_HOME\")")
            && planner.Contains("GetEnvironmentVariable(\"AI_BRIDGE_CONFIG\")")
            && planner.Contains("AIBridgeConfig.ResolvePort(aiPlayersDir, bridgeConfigPath, out string src)")
            && planner.Contains("_bridgeUrl = AIBridgeConfig.UrlForPort(port);")
            && AIBridgeConfig.UrlForPort(9000) == "http://127.0.0.1:9000",
            "Planner resolves the local bridge URL on first use");
    }

    private static void Refusal(string block, string command)
    {
        string reply = Between(block, "Reply(", ");");
        Program.Check(block.Contains("Log(") && block.Contains("return;") && reply.Contains("/ai " + command)
            && !reply.Contains("testcmds.on") && !reply.Contains("TestSwitchPath"),
            "Refusal logs and replies without a switch filename for /ai " + command);
    }
}
