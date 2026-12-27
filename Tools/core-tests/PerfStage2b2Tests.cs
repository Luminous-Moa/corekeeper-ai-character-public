using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

// Stage 2-b2 checks: one-time switch path caching, normal-period goal-check staggering and allocation-free food counts,
// 7-zone report timing and labels, byte-identical report/stock serialization fast paths, and hitch profiler recorders + step GC tags.
public static class PerfStage2b2Tests
{
    static string Src(string rel) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static void Check(bool ok, string msg) => Program.Check(ok, msg);

    static string MethodBody(string src, string signature)
    {
        int sigIdx = src.IndexOf(signature, StringComparison.Ordinal);
        if (sigIdx < 0) return "";
        int braceStart = src.IndexOf('{', sigIdx);
        if (braceStart < 0) return "";
        int depth = 0;
        for (int i = braceStart; i < src.Length; i++)
        {
            if (src[i] == '{') depth++;
            else if (src[i] == '}' && --depth == 0)
                return src.Substring(braceStart, i - braceStart + 1);
        }
        return "";
    }

    public static void Run()
    {
        CheckSwitchCacheAndStationIntent();
        CheckGoalStaggerAndFoodCount();
        CheckReportTimersAndLabels();
        CheckByteExactReportAndStock();
        CheckProfilerRecordersAndStepGc();
    }

    static void CheckSwitchCacheAndStationIntent()
    {
        string area = Src("AIBaseArea.cs");
        string plan = Src("AIBasePlan.cs");
        string firstRepair = Src("AIFirstRepair.cs");
        string place = Src("AIBasePlanPlace.cs");
        string station = Src("AIPlanner.StationIntent.cs");
        string wfields = Src(Path.Combine("Core", "AIWFields.cs"));

        bool areaCached = !area.Contains("_switchRoot")
            && area.Contains("static string _switchDir;")
            && area.Contains("if (_switchDir != null) return _switchDir;")
            && area.Contains("if (string.IsNullOrEmpty(root)) return Path.Combine(root ?? \"\", \"AIPlayers\");")
            && area.Contains("_switchDir = Path.Combine(root, \"AIPlayers\");");
        bool planCached = !plan.Contains("_switchRoot")
            && plan.Contains("static string _switchDir;")
            && plan.Contains("if (_switchDir != null) return _switchDir;")
            && plan.Contains("if (string.IsNullOrEmpty(root)) return Path.Combine(root ?? \"\", \"AIPlayers\");")
            && plan.Contains("_switchDir = Path.Combine(root, \"AIPlayers\");");
        bool repairCached = firstRepair.Contains("static string _offPath;")
            && firstRepair.Contains("string path = _offPath;")
            && firstRepair.Contains("if (!string.IsNullOrEmpty(root)) _offPath = path;")
            && firstRepair.Contains("on = !AIFileFlags.Exists(path);");
        Check(areaCached && planCached && repairCached,
            "S2B2-1: AIBaseArea, AIBasePlan, and AIFirstRepair cache non-empty persistentDataPath once and defer caching on empty root");

        bool stationWired = place.Contains("public static string DeferredSigFor(string member)")
            && place.Contains("internal static string DeferredSigForUnchecked(string member)")
            && station.Contains("string defSig = basePlanOn ? AIBasePlanPlace.DeferredSigForUnchecked(AIAgent.Cur.Name) : \"\";")
            && station.Contains("AIBasePlanPlace.DeferredSigFor(AIAgent.Cur.Name)");
        bool wfieldsAligned = !wfields.Contains("AIBaseArea._switchRoot")
            && !wfields.Contains("AIBasePlan._switchRoot")
            && wfields.Contains("\"AIFirstRepair._offPath\\tX\\t파일:")
            && wfields.Contains("AIShare._smeltOffRoot");
        Check(stationWired && wfieldsAligned,
            "S2B2-1 wiring: TickStationIntent uses DeferredSigForUnchecked after reading AIBasePlan.On, preserving DeferredSigFor and AIWFields alignment");
    }

    static void CheckGoalStaggerAndFoodCount()
    {
        // GoalCheckNow and invalid/single-member pass-through
        Check(AIRunGate.StaggeredCheckMark(12.3f, AIRunGate.GoalCheckNow, 1, 4) == 12.3f
            && AIRunGate.StaggeredCheckMark(12.3f, float.PositiveInfinity, 1, 4) == 12.3f
            && AIRunGate.StaggeredCheckMark(12.3f, 11.8f, 0, 1) == 12.3f
            && AIRunGate.StaggeredCheckMark(12.3f, 11.8f, 0, 0) == 12.3f
            && AIRunGate.StaggeredCheckMark(12.3f, 11.8f, -1, 4) == 12.3f,
            "S2B2-2: StaggeredCheckMark preserves now for GoalCheckNow, single-member, and non-joined slots");

        // Negative now, boundary values, and [0.25, 0.75) interval invariant
        bool boundsOk = true;
        float[] testNows = { -1.3f, -0.1f, 0f, 0.05f, 0.25f, 0.5f, 10.0f, 10.125f, 123.456f };
        foreach (float now in testNows)
        {
            for (int count = 2; count <= 4; count++)
            {
                for (int slot = 0; slot < count; slot++)
                {
                    float mark = AIRunGate.StaggeredCheckMark(now, now - 0.5f, slot, count);
                    double nextDue = mark + AIRunGate.GoalCheckSeconds;
                    double delta = nextDue - now;
                    if (double.IsNaN(mark) || double.IsInfinity(mark)
                        || delta < 0.25 - 1e-5 || delta > 0.75 + 1e-5
                        || AIRunGate.GoalCheckDue(now + 0.20f, mark)
                        || !AIRunGate.GoalCheckDue(now + 0.76f, mark))
                    {
                        boundsOk = false;
                    }
                }
            }
        }
        Check(boundsOk, "S2B2-2: StaggeredCheckMark keeps nextDue-now in [0.25, 0.75) across negative/boundary/positive timestamps and never fires at +0.2s");

        // 4-member 125ms phase convergence from simultaneous start
        double[] due4 = new double[4];
        for (int s = 0; s < 4; s++)
            due4[s] = AIRunGate.StaggeredCheckMark(10.0f, 9.5f, s, 4) + AIRunGate.GoalCheckSeconds;
        Array.Sort(due4);
        bool stagger4Ok = Math.Abs((due4[1] - due4[0]) - 0.125) < 1e-5
            && Math.Abs((due4[2] - due4[1]) - 0.125) < 1e-5
            && Math.Abs((due4[3] - due4[2]) - 0.125) < 1e-5;
        // Subsequent cycles remain 0.5s apart per member
        bool steadyOk = true;
        for (int s = 0; s < 4; s++)
        {
            float m1 = AIRunGate.StaggeredCheckMark(10.0f, 9.5f, s, 4);
            float t1 = m1 + AIRunGate.GoalCheckSeconds;
            float m2 = AIRunGate.StaggeredCheckMark(t1, m1, s, 4);
            float t2 = m2 + AIRunGate.GoalCheckSeconds;
            if (Math.Abs((t2 - t1) - 0.5f) > 1e-4f) steadyOk = false;
        }
        Check(stagger4Ok && steadyOk, "S2B2-2: 4-member normal checks converge to 125ms phase spacing and hold steady 0.5s periods");

        // Wiring checks: AIGoals, Stubs, AICombat, AIBase, AIBrain.GatherMore
        string goals = Src("AIGoals.cs");
        string aiBase = Src("AIBase.cs");
        string gm = Src("AIBrain.GatherMore.cs");
        string stubs = Repo.Read(Path.Combine(Repo.Root, "Tools", "execution-tests", "Stubs.cs")).Replace("\r\n", "\n");

        bool goalsWired = goals.Contains("var all = AIAgent.All;")
            && goals.Contains("!AIPlayerSpikeMod.IsJoined(a)")
            && goals.Contains("_lastGoalCheck = AIRunGate.StaggeredCheckMark(now, _lastGoalCheck, slotIndex, joinedCount);")
            && stubs.Contains("public static AIAgent[] All")
            && stubs.Contains("public static bool IsJoined(AIAgent a)");
        string healBody = MethodBody(gm, "private static int CountHealingInInventory(World server, Entity player)");
        bool healOk = healBody.Contains("for (int i = 0; i < buf.Length; i++)")
            && healBody.Contains("info == null || info.objectType != ObjectType.Eatable")
            && healBody.Contains("AIItems.HealInfo(server, id, buf[i].variation)")
            && healBody.Contains("info.isStackable ? buf[i].amount : 1")
            && !healBody.Contains("new List<") && !healBody.Contains("new Dictionary<");
        string foodBody = MethodBody(aiBase, "public static int CountInBag(World server, Entity player)");
        bool foodOk = foodBody.Contains("CraftingCD")
            && foodBody.Contains("outputSlotIndex")
            && foodBody.Contains("HungerAdd(server, id, buf[i].variation) <= 0")
            && foodBody.Contains("info != null && !info.isStackable ? 1 : buf[i].amount")
            && !foodBody.Contains("new List<") && !foodBody.Contains("new Dictionary<");
        bool gmOk = gm.Contains("try { f.HealFood = CountHealingInInventory(server, player); } catch { }")
            && gm.Contains("try { f.HungerFood = AIFood.CountInBag(server, player); } catch { }");
        Check(goalsWired && healOk && foodOk && gmOk,
            "S2B2-2 wiring: AIGoals staggers joined members via AIRunGate, Stubs synced, and GatherMoreFacts uses allocation-free CountHealingInInventory/CountInBag preserving exact stackable/bounds rules");
    }

    static void CheckReportTimersAndLabels()
    {
        var input = new FourZoneInput
        {
            Trigger = "goal_done",
            Unix = 1_700_000_500,
            NowT = 500f,
            Goal = new GoalFacts { Real = true, Text = "구리 캐기", By = "llm", Mode = "gather", Count = 10 },
            Stock = new ReportStockFacts(),
            World = new ReportWorldFacts
            {
                Unix = 1_700_000_500,
                CanDo = new CanDoCoreFacts
                {
                    Gather = new List<string> { "CopperOre" },
                    CraftGroups = new List<CanDoCraftGroupFact>
                    {
                        new CanDoCraftGroupFact
                        {
                            Where = "hand",
                            Items = new List<CraftRecipeLine>
                            {
                                new CraftRecipeLine { Item = "Torch", Mats = new List<(string, int, int)> { ("Wood", 1, 5) } },
                            },
                        },
                    },
                },
            },
            Chat = new ReportChatFacts(
                new List<ChatLineSnapshot>
                {
                    new ChatLineSnapshot(2, 495f, 1_700_000_495, "host", "Host", null, true, true, false, false, true, "안녕", timelineSeq: 10),
                },
                more: 0, maxSeq: 2, nowT: 500f, seenSeq: 1),
            Esc = AIReportStock.Esc,
        };
        var res = AIReportFourZone.Render(input);
        double sum = res.TimelineMs + res.WorkMs + res.BodyMs + res.TeamMs + res.WorldMs + res.RecentMs + res.JoinMs;
        bool timersOk = res.TimelineMs >= 0 && res.WorkMs >= 0 && res.BodyMs >= 0
            && res.TeamMs >= 0 && res.WorldMs >= 0 && res.RecentMs >= 0 && res.JoinMs >= 0
            && !double.IsNaN(sum) && !double.IsInfinity(sum) && sum > 0.0;
        Check(timersOk,
            $"S2B2-3: AIReportFourZone.Render populates all 7 zone timers >= 0 with strictly positive total ({sum:F4}ms)");

        string gather = Src("AIReportGather.cs");
        string report = Src("AIPlanReport.cs");
        bool labelsOk = gather.Contains("Lap.Mark(\"rg.facts\");")
            && report.Contains("lap?.Mark(\"rp.render\");")
            && !report.Contains("lap?.Mark(\"rp.mates\");")
            && report.Contains("Esc = AIReportStock.Esc,")
            && report.Contains("out FourZoneRenderResult rendered");
        bool mapOk = report.Contains("AIFrameProf.Add(\"rp.time\", rendered.TimelineMs);")
            && report.Contains("AIFrameProf.Add(\"rp.work\", rendered.WorkMs);")
            && report.Contains("AIFrameProf.Add(\"rp.body\", rendered.BodyMs);")
            && report.Contains("AIFrameProf.Add(\"rp.team\", rendered.TeamMs);")
            && report.Contains("AIFrameProf.Add(\"rp.world\", rendered.WorldMs);")
            && report.Contains("AIFrameProf.Add(\"rp.recent\", rendered.RecentMs);")
            && report.Contains("AIFrameProf.Add(\"rp.join\", rendered.JoinMs);")
            && report.Contains("totalMs >= 10.0")
            && report.Contains("REPORT-ZONES #");
        Check(labelsOk && mapOk,
            "S2B2-3 wiring: rg.facts and rp.render marks, AIReportStock.Esc direct delegate, 1:1 rp.time..rp.join mapping in Settle, and >=10ms REPORT-ZONES log line");
    }

    static void CheckByteExactReportAndStock()
    {
        // 1. ExpJson.Esc 0-alloc fast path & byte parity
        string clean = "CopperOre 12, 본 기지 (0,0)";
        string RefExpEsc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: if (c < 0x20) sb.Append(' '); else sb.Append(c); break;
                }
            }
            return sb.ToString();
        }
        string[] samples = { null, "", "plain", clean, "a\"b\\c\nd\re\tf\0g\x01h\x1fi", "\"\\\"", "\n\r\t", "한글 \"테스트\" \\경로\n줄바꿈" };
        Check(ReferenceEquals(ExpJson.Esc(clean), clean) && samples.All(x => ExpJson.Esc(x) == RefExpEsc(x)),
            "S2B2-4: ExpJson.Esc uses 0-alloc fast path on clean strings and matches legacy escaping byte-for-byte");

        // 2. AIReportStock.BridgeJson edge-case escaping, null handling, ordinal key sorting, <=0 exclusion, and full payload byte parity
        var edgeStock = new ReportStockFacts
        {
            StandingBaseId = null,
            Scopes = new List<StockPart>
            {
                new StockPart
                {
                    Scope = "base:edge", Label = "a\"b\\c\nd\re\tf\0g\x01h\x1fi", Summed = 1, Stale = false,
                    Items = new Dictionary<string, int> { ["Wood"] = 12, ["CopperOre"] = 5, ["Bad\"Key\n\x01"] = 2, ["Zero"] = 0, ["Neg"] = -3 },
                },
                new StockPart
                {
                    Scope = "all", Label = null, Summed = 0,
                    Items = new Dictionary<string, int> { ["Zero"] = 0, ["Neg"] = -1 },
                },
                new StockPart
                {
                    Scope = "empty", Label = "", Summed = 0,
                    Items = null,
                },
            },
        };
        string actualEdgeBridge = AIReportStock.BridgeJson(edgeStock);
        string expectedEdgeBridge = "{\"v\":2,\"scopes\":{\"base:edge\":{\"label\":\"a\\\"b\\\\c\\u000ad\\u000de\\u0009f\\u0000g\\u0001h\\u001fi\",\"summed\":1,\"stale\":false,\"items\":{\"Bad\\\"Key\\u000a\\u0001\":2,\"CopperOre\":5,\"Wood\":12},\"unseen\":[],\"noway\":[]},\"all\":{\"label\":\"\",\"summed\":0,\"items\":{},\"unseen\":[],\"noway\":[]},\"empty\":{\"label\":\"\",\"summed\":0,\"items\":{},\"unseen\":[],\"noway\":[]}},\"outside_lines\":[],\"stations\":[],\"chests\":[],\"standing\":\"\"}";
        Check(AIReportStock.BridgeJson(null) == "{\"v\":2,\"scopes\":{},\"outside_lines\":[],\"stations\":[],\"chests\":[]}"
            && actualEdgeBridge == expectedEdgeBridge,
            "S2B2-4: AIReportStock.BridgeJson preserves null/empty handling, quote+backslash+\\u00xx escaping, ordinal key order, and <=0 exclusion byte-for-byte");

        var stockFacts = new ReportStockFacts
        {
            StandingBaseId = "main",
            Scopes = new List<StockPart>
            {
                new StockPart
                {
                    Scope = "base:main", Label = "본 기지 \"중앙\"", Summed = 2, Stale = true,
                    Items = new Dictionary<string, int> { ["Wood"] = 10, ["CopperOre"] = 4 },
                    Unseen = new List<StockChest> { new StockChest { X = 1, Y = -2, BaseId = "main" } },
                    NoWay = new List<StockChest> { new StockChest { X = 3, Y = 4, Items = new Dictionary<string, int> { ["TinOre"] = 2 } } },
                },
            },
            OutsideLines = new List<StockOutsideLine>
            {
                new StockOutsideLine { X = -5, Y = 6, Line = 0, Items = new Dictionary<string, int> { ["Fiber"] = 7 } },
            },
            Stations = new List<StockStationRow>
            {
                new StockStationRow { Key = "st:1", Kind = "station", Id = "Workbench", X = 2, Y = 3, InView = true },
            },
            Chests = new List<StockChestRow>
            {
                new StockChestRow
                {
                    Key = "c:1", Id = "InventoryChest", X = 1, Y = 1, BaseId = "main", Opened = true, Free = 5, Slots = 18,
                    OpenedUnix = 100, Role = ChestRoleFact.Groups(new[] { ChestGroup.Mineral, ChestGroup.Food }, 1),
                    Items = new Dictionary<string, int> { ["CopperOre"] = 8, ["Berry"] = 3 },
                },
                new StockChestRow
                {
                    Key = "c:2", Id = "InventoryChest", X = 2, Y = 1, BaseId = "main", Opened = false, Free = 0, Slots = 18,
                    Role = ChestRoleFact.Keep,
                },
                new StockChestRow
                {
                    Key = "c:3", Id = "InventoryChest", X = 3, Y = 1, BaseId = "", Opened = true, GoalTargeted = true, Free = 1, Slots = 18,
                    Role = ChestRoleFact.UnusedAt(2),
                    Items = new Dictionary<string, int> { ["Wood"] = 1 },
                },
            },
            BaseBounds = new List<StockBaseBound>
            {
                new StockBaseBound { Id = "main", X = 0, Y = 0, R = 20, Boxes = new List<(int, int, int, int)> { (-5, -5, 5, 5) } },
            },
            Targeted = new List<(int, int)> { (3, 1) },
            TargetedTakes = new List<(string, int, int)> { ("Wood\n1", 3, 1) },
        };
        string actualBridge = AIReportStock.BridgeJson(stockFacts);
        string expectedBridge = "{\"v\":2,\"scopes\":{\"base:main\":{\"label\":\"본 기지 \\\"중앙\\\"\",\"summed\":2,\"stale\":true,\"items\":{\"CopperOre\":4,\"Wood\":10},\"unseen\":[{\"at\":[1,-2],\"base\":\"main\"}],\"noway\":[{\"at\":[3,4],\"items\":{\"TinOre\":2}}]}},\"outside_lines\":[{\"at\":[-5,6],\"line\":0,\"items\":{\"Fiber\":7}}],\"stations\":[{\"key\":\"st:1\",\"kind\":\"station\",\"id\":\"Workbench\",\"x\":2,\"y\":3,\"in_view\":true}],\"chests\":[{\"key\":\"c:1\",\"id\":\"InventoryChest\",\"x\":1,\"y\":1,\"base\":\"main\",\"opened\":true,\"free\":5,\"slots\":18,\"opened_unix\":100,\"noway\":false,\"from_table\":false,\"table_live\":false,\"table_stale\":false,\"prompt_visible\":true,\"role\":{\"kind\":\"groups\",\"groups\":[\"mineral\",\"food\"],\"tag\":\"[광물·음식]\"},\"items\":{\"Berry\":3,\"CopperOre\":8}},{\"key\":\"c:2\",\"id\":\"InventoryChest\",\"x\":2,\"y\":1,\"base\":\"main\",\"opened\":false,\"free\":0,\"slots\":18,\"opened_unix\":0,\"noway\":false,\"from_table\":false,\"table_live\":false,\"table_stale\":false,\"prompt_visible\":true,\"role\":{\"kind\":\"keep\",\"groups\":[],\"tag\":\"[뺌]\"}},{\"key\":\"c:3\",\"id\":\"InventoryChest\",\"x\":3,\"y\":1,\"base\":\"\",\"opened\":true,\"free\":1,\"slots\":18,\"opened_unix\":0,\"noway\":false,\"from_table\":false,\"table_live\":false,\"table_stale\":false,\"prompt_visible\":true,\"role\":{\"kind\":\"unused\",\"groups\":[],\"tag\":\"[안 씀2]\"},\"items\":{\"Wood\":1}}],\"standing\":\"main\",\"base_bounds\":[{\"id\":\"main\",\"x\":0,\"y\":0,\"r\":20,\"boxes\":[[-5,-5,5,5]]}],\"targeted\":[[3,1]],\"targeted_takes\":[{\"item\":\"Wood\\u000a1\",\"x\":3,\"y\":1}]}";
        Check(actualBridge == expectedBridge, "S2B2-4: AIReportStock.BridgeJson streaming output matches golden byte-for-byte");

        // 3. CraftRecipeLine.MatsText & CanDoObject4Zone byte parity across standard, null, identity, and custom escapers
        Check(CraftRecipeLine.MatsText(null) == "재료 정보 없음"
            && CraftRecipeLine.MatsText(new List<(string, int, int)>()) == "재료 정보 없음"
            && CraftRecipeLine.MatsText(new List<(string, int, int)> { ("Wood", 2, 5) }) == "Wood 5/2"
            && CraftRecipeLine.MatsText(new List<(string, int, int)> { ("Wood", 2, 5), ("CopperBar", 3, 1) }) == "Wood 5/2, CopperBar 1/3",
            "S2B2-4: CraftRecipeLine.MatsText matches legacy output across null/empty/single/multi lists");

        var world = new ReportWorldFacts
        {
            Farm = new FarmFacts { CanFarm = true },
            CanDo = new CanDoCoreFacts
            {
                Gather = new List<string> { "CopperOre", "Wood\"A\nB", null },
                CraftGroups = new List<CanDoCraftGroupFact>
                {
                    null,
                    new CanDoCraftGroupFact
                    {
                        Where = "hand",
                        Items = new List<CraftRecipeLine>
                        {
                            null,
                            new CraftRecipeLine { Item = null, Mats = null },
                            new CraftRecipeLine { Item = "Torch\"1", Mats = new List<(string, int, int)>() },
                            new CraftRecipeLine { Item = "Pickaxe\\2", Mats = new List<(string, int, int)> { ("Wood\nA", 4, 10), ("CopperBar", 2, 0) } },
                        },
                    },
                    new CanDoCraftGroupFact { Where = "Workbench@1,2", Items = new List<CraftRecipeLine>() },
                },
                CraftMore = 3,
                Place = new List<CanDoPlaceFact> { null, new CanDoPlaceFact { Item = "Torch\"X", Count = 5 }, new CanDoPlaceFact { Item = "Chest", Count = 1 } },
                PlaceMore = 2,
                StationsInView = new List<string> { "Workbench", "Anvil\t1" },
                Hunt = new List<string> { "Slime", "Larva\"1" },
                CanStore = true, CanHome = false, CanCook = true, CanSleep = true,
            },
        };

        string RefCanDoObject4Zone(ReportWorldFacts w, bool canRecoverGrave, Func<string, string> esc)
        {
            string EscLocal(string s) => esc == null ? (s ?? "") : esc(s ?? "");
            var c = w?.CanDo ?? new CanDoCoreFacts();
            var gatherParts = new List<string>();
            if (c.Gather != null) for (int i = 0; i < c.Gather.Count; i++) gatherParts.Add($"\"{EscLocal(c.Gather[i])}\"");
            var craftParts = new List<string>();
            var craftShortParts = new List<string>();
            if (c.CraftGroups != null)
            {
                for (int gi = 0; gi < c.CraftGroups.Count; gi++)
                {
                    var g = c.CraftGroups[gi];
                    if (g == null) continue;
                    if (g.Items != null && g.Items.Count > 0)
                    {
                        var itemParts = new List<string>();
                        for (int ii = 0; ii < g.Items.Count; ii++)
                        {
                            var ln = g.Items[ii];
                            string txt = "";
                            if (ln != null)
                            {
                                var mp = new List<string>();
                                if (ln.Mats != null) foreach (var x in ln.Mats) mp.Add($"{x.Id} {x.Have}/{x.Need}");
                                txt = $"{ln.Item}: {(mp.Count == 0 ? "재료 정보 없음" : string.Join(", ", mp))}";
                            }
                            itemParts.Add($"\"{EscLocal(txt)}\"");
                        }
                        craftParts.Add($"\"{EscLocal(g.Where)}\":[{string.Join(",", itemParts)}]");
                    }
                    if (g.ShortItems != null && g.ShortItems.Count > 0)
                    {
                        var sp = new List<string>();
                        for (int si = 0; si < g.ShortItems.Count; si++) sp.Add($"\"{EscLocal(g.ShortItems[si])}\"");
                        craftShortParts.Add($"\"{EscLocal(g.Where)}\":[{string.Join(",", sp)}]");
                    }
                }
            }
            var placeParts = new List<string>();
            if (c.Place != null) for (int i = 0; i < c.Place.Count; i++) { var p = c.Place[i]; if (p != null) placeParts.Add($"\"{EscLocal($"{p.Item}:{p.Count}")}\""); }
            var nearParts = new List<string>();
            if (c.StationsInView != null) for (int i = 0; i < c.StationsInView.Count; i++) nearParts.Add($"\"{EscLocal(c.StationsInView[i])}\"");
            var huntParts = new List<string>();
            if (c.Hunt != null) for (int hi = 0; hi < c.Hunt.Count; hi++) huntParts.Add($"\"{EscLocal(c.Hunt[hi])}\"");
            string smeltJson = AIReportWorld.SmeltCanDoJson(w, esc);

            var sb = new StringBuilder("{");
            if (gatherParts.Count > 0) sb.Append($"\"{AIGoalKinds.Of(GoalKind.Gather).WireName}\":[{string.Join(",", gatherParts)}],");
            sb.Append($"\"{AIGoalKinds.Of(GoalKind.Explore).WireName}\":{(c.CanExplore ? "true" : "false")},");
            if (!c.CanExplore && !string.IsNullOrEmpty(c.ExploreNote)) sb.Append($"\"explore_note\":\"{EscLocal(c.ExploreNote)}\",");
            sb.Append($"\"{AIGoalKinds.Of(GoalKind.Follow).WireName}\":true,");
            sb.Append($"\"{AIGoalKinds.Of(GoalKind.Goto).WireName}\":true,");
            sb.Append($"\"{AIGoalKinds.Of(GoalKind.Craft).WireName}\":{{{string.Join(",", craftParts)}}},");
            if (craftShortParts.Count > 0) sb.Append($"\"craft_short\":{{{string.Join(",", craftShortParts)}}},");
            if (!string.IsNullOrEmpty(c.CraftScope)) sb.Append($"\"craft_scope\":\"{EscLocal(c.CraftScope)}\",");
            if (c.CraftMore > 0) sb.Append($"\"craft_more\":{c.CraftMore},");
            sb.Append($"\"{AIGoalKinds.Of(GoalKind.Place).WireName}\":[{string.Join(",", placeParts)}],");
            if (c.PlaceMore > 0) sb.Append($"\"place_more\":{c.PlaceMore},");
            sb.Append($"\"stations_in_view\":[{string.Join(",", nearParts)}],");
            sb.Append($"\"{AIGoalKinds.Of(GoalKind.Store).WireName}\":{(c.CanStore ? "true" : "false")},");
            sb.Append($"\"{AIGoalKinds.Of(GoalKind.Home).WireName}\":{(c.CanHome ? "true" : "false")},");
            sb.Append($"\"{AIGoalKinds.Of(GoalKind.Farm).WireName}\":{(w?.Farm?.CanFarm == true ? "true" : "false")},");
            sb.Append($"\"{AIGoalKinds.Of(GoalKind.Cook).WireName}\":{(c.CanCook ? "true" : "false")},");
            sb.Append($"\"{AIGoalKinds.Of(GoalKind.Smelt).WireName}\":{smeltJson},");
            if (huntParts.Count > 0) sb.Append($"\"{AIGoalKinds.Of(GoalKind.Hunt).WireName}\":[{string.Join(",", huntParts)}],");
            sb.Append($"\"{AIGoalKinds.Of(GoalKind.Grave).WireName}\":{(canRecoverGrave ? "true" : "false")},");
            sb.Append($"\"{AIGoalKinds.Of(GoalKind.Sleep).WireName}\":{(c.CanSleep ? "true" : "false")}");
            sb.Append('}');
            return sb.ToString();
        }

        Func<string, string>[] escapers =
        {
            AIReportStock.Esc,
            null,
            s => s,
            s => "<" + s.Replace(":", ";").Replace("/", "|") + ">",
        };
        bool canDoAll = true;
        foreach (var fn in escapers)
        {
            if (AIReportWorld.CanDoObject4Zone(world, true, fn) != RefCanDoObject4Zone(world, true, fn)) canDoAll = false;
            if (AIReportWorld.CanDoObject4Zone(null, false, fn) != RefCanDoObject4Zone(null, false, fn)) canDoAll = false;
        }
        Check(canDoAll, "S2B2-4: CanDoObject4Zone matches independent legacy output byte-for-byte across standard, null, identity, and custom whole-line escapers");

        // 4. AIReportFourZone.Render full byte-for-byte parity (ReportJson, Team.Json, BaseFields, Exposure, and custom esc)
        var fullStock = new ReportStockFacts
        {
            AsOfUnix = 2000,
            StandingBaseId = "main",
            Base = new StockBaseFacts { HasWhere = true, MainSet = true, MainX = 0, MainY = 0, MainBy = "Host", Distance = 5 },
            Team = new TeamFacts(
                members: new[]
                {
                    new BoardMember { Name = "Alice", Index = 0, Goal = "광물 캐기", Now = "이동 중", Where = "동쪽 동굴" },
                },
                shownIds: new[] { "c:1" }),
            Scopes = stockFacts.Scopes,
            OutsideLines = stockFacts.OutsideLines,
            Stations = stockFacts.Stations,
            Chests = new List<StockChestRow>
            {
                new StockChestRow
                {
                    Key = "c:1", Id = "InventoryChest", X = 1, Y = 1, BaseId = "main", Opened = true, Free = 5, Slots = 18,
                    OpenedUnix = 100, ShownInTeam = true, Role = ChestRoleFact.Groups(new[] { ChestGroup.Mineral, ChestGroup.Food }, 1),
                    Items = new Dictionary<string, int> { ["CopperOre"] = 8, ["Berry"] = 3 },
                },
                stockFacts.Chests[1],
                stockFacts.Chests[2],
            },
            BaseBounds = stockFacts.BaseBounds,
            Targeted = stockFacts.Targeted,
            TargetedTakes = stockFacts.TargetedTakes,
        };
        world.Unix = 2000;
        var chatInput = new FourZoneInput
        {
            Trigger = "chat",
            Unix = 2000,
            NowT = 200f,
            LastAnsweredTimelineSeq = 1,
            Goal = new GoalFacts { Real = true, Text = "구리 \"광석\" 캐기", By = "llm", Mode = "gather", Count = 10 },
            Stock = fullStock,
            World = world,
            Chat = new ReportChatFacts(
                new List<ChatLineSnapshot>
                {
                    new ChatLineSnapshot(1, 190f, 1990, "host", "Host", null, true, true, false, false, false, "모두 모여", timelineSeq: 1),
                    new ChatLineSnapshot(2, 195f, 1995, "host", "Host", new[] { "blank" }, false, true, false, false, false, "빈이름", timelineSeq: 2),
                    new ChatLineSnapshot(3, 198f, 1998, "host", "Host", new[] { "nil" }, false, true, false, false, true, "널이름", timelineSeq: 3),
                    new ChatLineSnapshot(4, 199f, 1999, "host", "Host", new[] { "a", "b" }, false, true, false, false, true, "둘다", timelineSeq: 4),
                    new ChatLineSnapshot(5, 200f, 2000, "claude", "Claude", new[] { "a" }, false, false, true, false, true, "하나", timelineSeq: 5),
                },
                more: 0, maxSeq: 5, nowT: 200f, seenSeq: 2),
            ChatNameOf = id => id == "a" ? "Alice" : id == "b" ? "Bob" : id == "blank" ? "" : null,
            Esc = AIReportStock.Esc,
        };
        var renderedStd = AIReportFourZone.Render(chatInput);
        string expectedFullReport = "{\"wake\":{\"trigger\":\"chat\"},\"timeline\":[{\"kind\":\"chat\",\"id\":3,\"ago_s\":2,\"who\":\"Host\",\"text\":\"널이름\",\"host\":true},{\"kind\":\"chat\",\"id\":4,\"ago_s\":1,\"who\":\"Host\",\"text\":\"둘다\",\"to\":\"Alice,Bob\",\"host\":true},{\"kind\":\"chat\",\"id\":5,\"ago_s\":0,\"who\":\"Claude\",\"text\":\"하나\",\"to\":\"Alice\",\"is_me\":true}],\"state\":{\"work\":{\"goal_now\":{\"text\":\"구리 \\\"광석\\\" 캐기\",\"by\":\"llm\",\"for_s\":200,\"mode\":\"gather\",\"second\":\"\",\"count\":10,\"max_count\":null,\"max_order\":null}},\"body\":{\"me\":{\"hp\":\"0/0\",\"hunger\":0,\"hand\":\"맨손\",\"core_dist\":0,\"tile\":\"0,0\",\"bag\":{},\"enemies_in_view\":0,\"gear\":\"장비 상태를 읽지 못함\"},\"hunger_note\":\"알 수 없음.\",\"inventory_actions\":{\"bag_slots\":[],\"equipment\":\"\",\"chest_ids\":[],\"operations\":[\"equip\",\"unequip\",\"hold\",\"store\",\"take\",\"drop\",\"give\",\"use\",\"look\",\"sort_chest\"]},\"lock\":\"잠근 품목 없음\"},\"world\":{\"base\":{\"where\":\"(0,0), Host가 정함\",\"distance\":5},\"chests\":[\"InventoryChest (2,1) 0칸: 안을 아직 못 봄\",\"InventoryChest (3,1) 0칸: 안을 아직 못 봄\"],\"team\":{\"members\":[{\"name\":\"Alice\",\"goal\":\"광물 캐기\",\"now\":\"이동 중\",\"where\":\"동쪽 동굴\"}],\"base\":[],\"shared\":[]},\"cook\":{\"pots\":\"없음\",\"ingredients\":\"없음\"},\"farm\":{\"plots\":0,\"in_view\":0,\"empty\":0,\"growing\":0,\"dry\":0,\"ripe\":0,\"next_ripe_s\":-1,\"seeds\":\"없음\",\"seeds_in_chests\":0,\"hoe\":\"None\",\"water_can\":\"None\",\"water_known\":0},\"can_do\":{\"gather\":[\"CopperOre\",\"Wood\\\"A B\",\"\"],\"explore\":true,\"follow\":true,\"goto\":true,\"craft\":{\"hand\":[\"\",\": 재료 정보 없음\",\"Torch\\\"1: 재료 정보 없음\",\"Pickaxe\\\\2: Wood A 10/4, CopperBar 0/2\"]},\"craft_more\":3,\"place\":[\"Torch\\\"X:5\",\"Chest:1\"],\"place_more\":2,\"stations_in_view\":[\"Workbench\",\"Anvil 1\"],\"store\":true,\"home\":false,\"farm\":true,\"cook\":true,\"smelt\":{},\"hunt\":[\"Slime\",\"Larva\\\"1\"],\"recover_grave\":false,\"sleep\":true},\"places\":[\"base 본 기지 , 0칸\"],\"memory\":\"본 땅 0칸, 기억한 광석 0곳, 기억한 제작대 0곳\",\"host\":{\"in_world\":true,\"distance\":0}}},\"recent\":{\"chat\":[{\"id\":1,\"ago_s\":10,\"who\":\"Host\",\"text\":\"모두 모여\",\"to\":\"모두\",\"host\":true},{\"id\":2,\"ago_s\":5,\"who\":\"Host\",\"text\":\"빈이름\",\"host\":true}]}}";
        string expectedTeamJson = "\"team\":{\"members\":[{\"name\":\"Alice\",\"goal\":\"광물 캐기\",\"now\":\"이동 중\",\"where\":\"동쪽 동굴\"}],\"base\":[],\"shared\":[]}";
        string expectedBaseFields = "\"base\":{\"where\":\"(0,0), Host가 정함\",\"distance\":5},\"chests\":[\"InventoryChest (2,1) 0칸: 안을 아직 못 봄\",\"InventoryChest (3,1) 0칸: 안을 아직 못 봄\"]";
        var exp = renderedStd.Exposure;
        bool expOk = exp != null && !exp.LastEndInTimeline && !exp.HeldStoppedWhyInFull
            && exp.TimelineEndSeqs.Count == 0 && exp.SuppressedEndSeqs.Count == 0
            && exp.TimelineOrderChangedIds.Count == 0 && exp.ShownFailRefs.Count == 0
            && exp.FilteredExpRecentFacts.Count == 0 && exp.RecentFirstEnded == null;
        Check(renderedStd.ReportJson == expectedFullReport
            && renderedStd.TeamError == null
            && renderedStd.Team.Succeeded && renderedStd.Team.Json == expectedTeamJson
            && renderedStd.BaseFields == expectedBaseFields
            && expOk,
            "S2B2-4: AIReportFourZone.Render matches base-commit ReportJson, Team.Json, BaseFields, and Exposure byte-for-byte");

        chatInput.Esc = s => "[" + s + "]";
        var renderedCustom = AIReportFourZone.Render(chatInput);
        string expectedCustomReport = "{\"wake\":{\"trigger\":\"[chat]\"},\"timeline\":[{\"kind\":\"chat\",\"id\":3,\"ago_s\":2,\"who\":\"[Host]\",\"text\":\"[널이름]\",\"host\":true},{\"kind\":\"chat\",\"id\":4,\"ago_s\":1,\"who\":\"[Host]\",\"text\":\"[둘다]\",\"to\":\"[Alice,Bob]\",\"host\":true},{\"kind\":\"chat\",\"id\":5,\"ago_s\":0,\"who\":\"[Claude]\",\"text\":\"[하나]\",\"to\":\"[Alice]\",\"is_me\":true}],\"state\":{\"work\":{\"goal_now\":{\"text\":\"[구리 \"광석\" 캐기]\",\"by\":\"[llm]\",\"for_s\":200,\"mode\":\"[gather]\",\"second\":\"[]\",\"count\":10,\"max_count\":null,\"max_order\":null}},\"body\":{\"me\":{\"hp\":\"0/0\",\"hunger\":0,\"hand\":\"[맨손]\",\"core_dist\":0,\"tile\":\"0,0\",\"bag\":{},\"enemies_in_view\":0,\"gear\":\"[장비 상태를 읽지 못함]\"},\"hunger_note\":\"[알 수 없음.]\",\"inventory_actions\":{\"bag_slots\":[],\"equipment\":\"[]\",\"chest_ids\":[],\"operations\":[\"equip\",\"unequip\",\"hold\",\"store\",\"take\",\"drop\",\"give\",\"use\",\"look\",\"sort_chest\"]},\"lock\":\"[잠근 품목 없음]\"},\"world\":{\"base\":{\"where\":\"[(0,0), Host가 정함]\",\"distance\":5},\"chests\":[\"[InventoryChest (2,1) 0칸: 안을 아직 못 봄]\",\"[InventoryChest (3,1) 0칸: 안을 아직 못 봄]\"],\"team\":{\"members\":[{\"name\":\"[Alice]\",\"goal\":\"[광물 캐기]\",\"now\":\"[이동 중]\",\"where\":\"[동쪽 동굴]\"}],\"base\":[],\"shared\":[]},\"cook\":{\"pots\":\"[없음]\",\"ingredients\":\"[없음]\"},\"farm\":{\"plots\":0,\"in_view\":0,\"empty\":0,\"growing\":0,\"dry\":0,\"ripe\":0,\"next_ripe_s\":-1,\"seeds\":\"[없음]\",\"seeds_in_chests\":0,\"hoe\":\"[None]\",\"water_can\":\"[None]\",\"water_known\":0},\"can_do\":{\"gather\":[\"[CopperOre]\",\"[Wood\"A\nB]\",\"[]\"],\"explore\":true,\"follow\":true,\"goto\":true,\"craft\":{\"[hand]\":[\"[]\",\"[: 재료 정보 없음]\",\"[Torch\"1: 재료 정보 없음]\",\"[Pickaxe\\2: Wood\nA 10/4, CopperBar 0/2]\"]},\"craft_more\":3,\"place\":[\"[Torch\"X:5]\",\"[Chest:1]\"],\"place_more\":2,\"stations_in_view\":[\"[Workbench]\",\"[Anvil\t1]\"],\"store\":true,\"home\":false,\"farm\":true,\"cook\":true,\"smelt\":{},\"hunt\":[\"[Slime]\",\"[Larva\"1]\"],\"recover_grave\":false,\"sleep\":true},\"places\":[\"[base 본 기지 , 0칸]\"],\"memory\":\"[본 땅 0칸, 기억한 광석 0곳, 기억한 제작대 0곳]\",\"host\":{\"in_world\":true,\"distance\":0}}},\"recent\":{\"chat\":[{\"id\":1,\"ago_s\":10,\"who\":\"[Host]\",\"text\":\"[모두 모여]\",\"to\":\"[모두]\",\"host\":true},{\"id\":2,\"ago_s\":5,\"who\":\"[Host]\",\"text\":\"[빈이름]\",\"host\":true}]}}";
        Check(renderedCustom.ReportJson == expectedCustomReport,
            "S2B2-4: AIReportFourZone.Render with custom esc matches base-commit ReportJson byte-for-byte");
    }

    static void CheckProfilerRecordersAndStepGc()
    {
        string prep = Src("AIBrain.Preparation.cs");
        string agents = Src("AIAgents.cs");
        string prof = Src("AIFrameProf.cs");
        string mod = Src("AIPlayerSpikeMod.cs");
        string wfields = Src(Path.Combine("Core", "AIWFields.cs"));

        bool stepWiring = prep.Contains("private static void StepTimed(Preparation job, string phase, long t0, int g0)")
            && prep.Contains("long ts = Stopwatch.GetTimestamp();\n                int g0 = GC.CollectionCount(0);")
            && prep.Contains("StepTimed(job, \"start:memory\", ts, g0);")
            && prep.Contains("StepTimed(job, \"start:take\", ts, g0);")
            && prep.Contains("StepTimed(job, \"start:window\", ts, g0);")
            && prep.Contains("StepTimed(job, \"start:observe\", ts, g0);")
            && prep.Contains("string phase = AIFrameProf.Phase; long t0 = Stopwatch.GetTimestamp(); int g0 = GC.CollectionCount(0);")
            && prep.Contains("StepTimed(job, phase == AIFrameProf.Phase ? phase : phase + \">\" + AIFrameProf.Phase, t0, g0);")
            && prep.Contains("bool gcHit = GC.CollectionCount(0) != g0;")
            && prep.Contains("string tag = gcHit ? phase + \"(gc)\" : phase;")
            && prep.Contains("AIFrameProf.Steps.Add(tag, ms);")
            && prep.Contains("AIFrameProf.Note($\"prep step {ms:F1}ms at {tag}\");");
        Check(stepWiring, "S2B2-5: all 5 StepTimed calls capture GC.CollectionCount(0) at work start and tag both Steps and Note with spaceless phase(gc)");

        // Verify spaceless phase(gc) fits actual AIStepBands BUDGET output format
        var bands = new AIStepBands();
        bands.Add("cands(gc)", 22.5);
        bands.Add("start:take", 3.1);
        string bandTail = bands.TailAndReset();
        var bandMatch = Regex.Match(bandTail, @"step>15=\[(.*?)\]");
        var entryMatch = bandMatch.Success ? Regex.Match(bandMatch.Groups[1].Value, @"([^\s,\[]+) x(\d+) ([\d.]+)ms") : Match.Empty;
        Check(entryMatch.Success && entryMatch.Groups[1].Value == "cands(gc)",
            $"S2B2-5: phase(gc) emits intact in AIStepBands BUDGET output ({bandTail})");

        string shutdownBody = MethodBody(agents, "public static void Shutdown()");
        bool recWiring = agents.Contains("\"GC.Collect\"")
            && agents.Contains("\"WaitForJobGroupID\"")
            && agents.Contains("\"Semaphore.WaitForSignal\"")
            && agents.Contains("\"Gfx.WaitForPresentOnGfxThread\"")
            && agents.Contains("ProfilerRecorderOptions.Default")
            && agents.Contains("ProfilerMarkerDataUnit.TimeNanoseconds")
            && agents.Contains("CurrentValue") && agents.Contains("LastValue")
            && agents.Contains("rec={recSummary}")
            && shutdownBody.Contains("AIFrameProf.HitchRecorders = null;")
            && shutdownBody.Contains("_gcSaid = false;")
            && shutdownBody.Contains("_start = -1f;")
            && shutdownBody.Contains("_dt.Clear();")
            && mod.Contains("AIPerf.Shutdown();")
            && prof.Contains("public static Func<string> HitchRecorders;")
            && prof.Contains("AIHardFaults.Field() + HitchRecordersField()")
            && wfields.Contains("\"AIPerf._hitchRecs\\tX\\t통계:")
            && wfields.Contains("\"AIFrameProf.HitchRecorders\\tX\\t통계:");
        Check(recWiring, "S2B2-5 wiring: AIPerf manages 4 release ProfilerRecorders, logs rec= in GCSTAT start, exposes HitchRecorders only on HITCH, resets window state in Shutdown, and registers AIWFields");
    }
}
