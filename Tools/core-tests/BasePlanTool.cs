// BasePlanTool — 기지 설계 ①단계 B6 (design.md 2026-11-15-기지설계-1단계 9장 B6 줄, 3.2~3.4 · 5.2 · 6A.3): the base_plan and farm_plan
// judgements offline, for Tools/ai-bridge/judge-run.mjs --kind base_plan|farm_plan. Every answer is read with the Core code the mod
// will use (AIBasePlanMap / AIBasePlanRules.Check with B4's dig rule, AIFarmPlanRules.Check), so the score never drifts from the mod.
//   dotnet run -c Release --project Tools/core-tests -- --base-plan-make-cases <dir>
//       the synthetic cases (syn-room, syn-narrow1, syn-narrow2: area-input.json + case.json); the S2 and farm cases are hand-written
//   dotnet run -c Release --project Tools/core-tests -- --base-plan-prep <case-dir> <out-dir>
//       out-dir/prompt.txt (the whole judge text), out-dir/meta.json {kind, world, base, map_hash, prompt_rev, prompt_chars}
//   dotnet run -c Release --project Tools/core-tests -- --base-plan-check <case-dir> <raw.txt> <asked> <out-dir> [turn]
//       out-dir/verdict.json  the verdict as the mod reads it, and the scores (access, farm room, keep, coordinates);
//                             3판 2.2: "next" — Accept · AcceptThenAsk (turn 2 asked: out-dir/turn2-prompt.txt, the whole text sent) ·
//                             AskAgain · None; turn 2 (turn = 2): Close ({"confirm":true}, unreadable) or Accept
//       out-dir/picture.txt   the map with the answer as asked and with the zones · slots · digs the check kept (people look at
//                             '몰리지 않음' there)
//       out-dir/retry-prompt.txt  when the verdict is AskAgain: the text to ask again with (Prompt + RetryNote)
// case.json (base_plan): {"kind":"base_plan", "area":"area-input.json" (relative to the case), "range":{"zones":[ids]} |
//   {"rects":[[x1,y1,x2,y2]]} | null, "members":3, "signal":"" | "farm" | "slot:station2x2", "farm_total":20, "farm_lines":[…],
//   "to_place":[["Workbench",2,2]], "sizes":{"Workbench":[2,2]}, "previous":{"zones":[{id,kind,rects}]}, "notes":[…],
//   "ledger":[[x,y]] (walls the AI placed: H), "dig_facts":"ready" | "none", "need_digs":true, "crop_tiles":[[x,y]], "dug_tiles":[[x,y]], "base_name":"…"}
// case.json (farm_plan): {"kind":"farm_plan", "members":3, "farm_room":40, "seeds":[{seed,crop,bag,chest,grow_sec,raw,grounds,
//   ground_ok,planted}], "previous":[["HeartBerrySeed",12]], "notes":[…], "fit":{…} (optional: FitOf below — the zone, the blocks,
//   the switches; with it the prompt has the beds parts and the check cuts the beds with AIFarmBeds)}
// Coordinates (B6 '좌표를 틀리게 세는지'): each rect of the answer as asked is tried shifted by up to 3 tiles each way; the share of its
// tiles that fit its kind (farm: ground, craft · store: ground · floor, path: walkable, dig: a natural-material wall; a tile under a
// dig rect counts for a zone) at the shift that fits best tells a miscount (best shift ≠ 0, fits 90%+, frees 2+ tiles and a tenth), and a side whose whole
// line does not fit while the rest does tells an overshoot by one or two.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

public static class BasePlanTool
{
    static string I(int v) => v.ToString(CultureInfo.InvariantCulture);
    static string F(double d) => double.IsNaN(d) ? "null" : d.ToString("0.###", CultureInfo.InvariantCulture);
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

    sealed class Case
    {
        public string Name = "", Dir = "", Kind = "", World = "";
        public Dictionary<string, object> J;
        public BasePlanInput In; public BasePlanGrid Grid; public BasePlanAsk Ask;
        public bool NeedDigs => BasePlanCaseOverlay.NeedDigs(J);
        public int FarmTotal => Ask.FarmTotal;
        public string RoomMarks => BasePlanCaseOverlay.RoomMarks(J);
        public FarmPlanInput Farm; public FarmFit Fit;   // fit: the case's "fit" (null: none — the prompt without the ground fix parts)
        public int BaseX, BaseY;
    }

    static Case Load(string dir)
    {
        var c = new Case { Dir = Path.GetFullPath(dir), Name = Path.GetFileName(Path.GetFullPath(dir).TrimEnd('\\', '/')) };
        c.J = ExpJson.Parse(File.ReadAllText(Path.Combine(dir, "case.json"), Encoding.UTF8)) as Dictionary<string, object>;
        if (c.J == null) throw new InvalidDataException($"{dir}/case.json: not JSON");
        c.Kind = ExpJson.GetS(c.J, "kind");
        if (c.Kind == "farm_plan")
        {
            var f = new FarmPlanInput { Members = ExpJson.GetI(c.J, "members", 3), FarmRoom = ExpJson.GetI(c.J, "farm_room", -1) };
            if (c.J.TryGetValue("seeds", out var sv) && sv is List<object> sl)
                foreach (var o in sl.OfType<Dictionary<string, object>>())
                    f.Seeds.Add(new FarmSeedFact { Seed = ExpJson.GetS(o, "seed"), Crop = ExpJson.GetS(o, "crop"), Raw = ExpJson.GetS(o, "raw"), Grounds = ExpJson.GetS(o, "grounds"), Bag = ExpJson.GetI(o, "bag"), Chest = ExpJson.GetI(o, "chest"),
                        GrowSec = ExpJson.GetI(o, "grow_sec"), GroundOk = ExpJson.GetI(o, "ground_ok", -1), Planted = ExpJson.GetI(o, "planted") });
            if (c.J.TryGetValue("previous", out var pv) && pv is List<object> pl)
                foreach (var p in pl.OfType<List<object>>()) if (p.Count == 2 && p[0] is string s && p[1] is double t) f.Previous.Add((s, (int)t));
            f.HostNotes.AddRange(ExpJson.GetSA(c.J, "notes"));
            c.Farm = f;
            if (c.J.TryGetValue("fit", out var fv) && fv is Dictionary<string, object> fd) { c.Fit = FitOf(fd); foreach (var s in f.Seeds) s.Fixable = AIFarmPlanFacts.FixableText(c.Fit, s.Seed); }   // the seed line's ground fix words, as the game's Fill
            c.World = ExpJson.GetS(c.J, "world");
            return c;
        }
        if (c.Kind != "base_plan") throw new InvalidDataException($"{dir}/case.json: kind must be base_plan or farm_plan");
        c.In = BasePlanCaseOverlay.ReadInput(dir, c.J);
        if (c.J.TryGetValue("full_moves", out var fmv) && fmv is bool fmb && fmb) c.In.OfflineAllMoves = true;
        c.World = c.In.Area.world; c.BaseX = c.In.Area.baseX; c.BaseY = c.In.Area.baseY;
        c.Grid = AIBasePlanMap.Build(c.In);
        c.Ask = BasePlanCaseOverlay.AskOf(c.Grid, c.J, 1);
        return c;
    }

    public const string FarmRoomMarks = BasePlanCaseOverlay.FarmRoomMarks;

    // a farm_plan case's "fit": {"ground_on":true, "dig_on":false, "seed_grounds":{"CarrockSeed":["Stone"]}, "region":["Dirt"],
    //   "zone":[{"rect":[x1,y1,x2,y2], "code":".", "ground":"Dirt"}] (later rects over earlier ones), "near_water":[[x,y]],
    //   "no_dig":[[x,y]], "near_rail":[[x,y]], "blocks":[{"tileset":"Stone","item":"WallStoneBlock","ground":false,"chest":3,"bag":1,"host":5}]}
    internal static FarmFit FitOf(Dictionary<string, object> d)
    {
        var fit = new FarmFit { Known = true, GroundOn = !(d.TryGetValue("ground_on", out var go) && go is bool gb && !gb), DigOn = d.TryGetValue("dig_on", out var dg) && dg is bool db && db };
        if (d.TryGetValue("seed_grounds", out var sg) && sg is Dictionary<string, object> sgd)
            foreach (var kv in sgd) fit.SeedGrounds[kv.Key] = (kv.Value as List<object> ?? new List<object>()).OfType<string>().ToList();
        foreach (var r in ExpJson.GetSA(d, "region")) fit.Region.Add(r);
        var tiles = new Dictionary<(int x, int y), FarmZoneTile>();
        var order = new List<(int x, int y)>();
        if (d.TryGetValue("zone", out var zv) && zv is List<object> zl)
            foreach (var z in zl.OfType<Dictionary<string, object>>())
            {
                if (!(z.TryGetValue("rect", out var rv) && rv is List<object> r && r.Count == 4)) continue;
                int x1 = (int)(double)r[0], y1 = (int)(double)r[1], x2 = (int)(double)r[2], y2 = (int)(double)r[3];
                string code = ExpJson.GetS(z, "code"); char ch = code.Length > 0 ? code[0] : '.';
                for (int y = Math.Max(y1, y2); y >= Math.Min(y1, y2); y--)
                    for (int x = Math.Min(x1, x2); x <= Math.Max(x1, x2); x++)
                    {
                        if (!tiles.ContainsKey((x, y))) order.Add((x, y));
                        tiles[(x, y)] = new FarmZoneTile { X = x, Y = y, Code = ch, Ground = ExpJson.GetS(z, "ground") };
                    }
            }
        void Mark(string key, Func<FarmZoneTile, FarmZoneTile> f)
        {
            if (!(d.TryGetValue(key, out var mv) && mv is List<object> ml)) return;
            foreach (var p in ml.OfType<List<object>>()) if (p.Count == 2 && tiles.TryGetValue(((int)(double)p[0], (int)(double)p[1]), out var t)) tiles[(t.X, t.Y)] = f(t);
        }
        Mark("near_water", t => { t.NearWater = true; return t; }); Mark("no_dig", t => { t.NoDig = true; return t; }); Mark("near_rail", t => { t.NearRail = true; return t; });
        order.Sort((a, b) => a.y != b.y ? b.y.CompareTo(a.y) : a.x.CompareTo(b.x));
        foreach (var k in order) fit.Zone.Add(tiles[k]);
        if (d.TryGetValue("blocks", out var bv) && bv is List<object> bl)
            foreach (var b in bl.OfType<Dictionary<string, object>>())
                fit.BlockParts.Add(new FarmBlockPart { Tileset = ExpJson.GetS(b, "tileset"), Item = ExpJson.GetS(b, "item"), Ground = b.TryGetValue("ground", out var gv) && gv is bool g && g,
                                                       Chest = ExpJson.GetI(b, "chest"), Bag = ExpJson.GetI(b, "bag"), Host = ExpJson.GetI(b, "host") });
        AIFarmPlanFacts.SumBlocks(fit);
        return fit;
    }

    static string WorldOf(Case c) => c.World != null && c.World.Length == 32 && c.World.All(ch => "0123456789abcdef".IndexOf(ch) >= 0) ? c.World : "";

    public static int Prep(string caseDir, string outDir)
    {
        var c = Load(caseDir);
        Directory.CreateDirectory(outDir);
        string prompt, hash; int rev;
        if (c.Kind == "farm_plan") { prompt = AIFarmPlanRules.Prompt(c.Farm, c.Fit); hash = AIFarmPlanRules.InputHash(c.Farm, c.Fit); rev = AIFarmPlanRules.PromptRev; }
        else { var g = c.Grid; prompt = AIBasePlanMap.Prompt(g); hash = AIBasePlanMap.InputHash(g); rev = AIBasePlanMap.PromptRev; }
        File.WriteAllText(Path.Combine(outDir, "prompt.txt"), prompt, Utf8);
        File.WriteAllText(Path.Combine(outDir, "meta.json"), $"{{\"kind\":{ExpJson.S(c.Kind)},\"world\":{ExpJson.S(WorldOf(c))},\"base\":{{\"id\":\"base\",\"x\":{I(c.BaseX)},\"y\":{I(c.BaseY)}}},\"map_hash\":{ExpJson.S(hash)},\"prompt_rev\":{I(rev)},\"prompt_chars\":{I(prompt.Length)}}}\n", Utf8);
        Console.WriteLine($"BASEPLAN PREP OK: {c.Name} {c.Kind} ({prompt.Length} chars, input {hash}, prompt rev {rev})");
        return 0;
    }

    // M1a offline arm preparation: --base-plan-prep-arm <case-dir> <arm:baseline|precomputed|combined|pure> <out-dir>
    public static int PrepArm(string caseDir, string arm, string outDir)
    {
        var c = Load(caseDir);
        if (c.Kind != "base_plan") throw new InvalidDataException($"PrepArm only supports base_plan cases (got {c.Kind})");
        Directory.CreateDirectory(outDir);
        string mode = (arm ?? "baseline").Trim().ToLowerInvariant();
        var g = c.Grid;
        string hash = AIBasePlanMap.InputHash(g);
        AIBasePlanMap.PromptForArm(g, mode, out string prefix, out string turn, c.Ask);
        bool toolsMode = (mode == "combined" || mode == "pure") && !c.In.FirstDesign;
        string sysMode = toolsMode ? "base_plan_tools" : "";
        File.WriteAllText(Path.Combine(outDir, "prefix.txt"), prefix, Utf8);
        File.WriteAllText(Path.Combine(outDir, "turn.txt"), turn, Utf8);
        File.WriteAllText(Path.Combine(outDir, "meta.json"),
            $"{{\"kind\":\"base_plan\",\"case\":{ExpJson.S(c.Name)},\"arm\":{ExpJson.S(mode)},\"world\":{ExpJson.S(WorldOf(c))}," +
            $"\"base\":{{\"id\":\"base\",\"x\":{I(c.BaseX)},\"y\":{I(c.BaseY)}}},\"map_hash\":{ExpJson.S(hash)}," +
            $"\"prompt_rev\":{I(AIBasePlanMap.PromptRev)},\"first_design\":{(c.In.FirstDesign ? "true" : "false")}," +
            $"\"system_mode\":{ExpJson.S(sysMode)},\"prefix_chars\":{I(prefix.Length)},\"turn_chars\":{I(turn.Length)}}}\n", Utf8);
        Console.WriteLine($"BASEPLAN PREP-ARM OK: {c.Name} arm={mode} prefix={prefix.Length} turn={turn.Length} first={c.In.FirstDesign} hash={hash}");
        return 0;
    }

    // M1a offline tool execution: --base-plan-tool-exec <case-dir> <session-state.json> <raw-reply.txt> <out-dir>
    public static int ToolExec(string caseDir, string sessionStatePath, string rawReplyPath, string outDir)
    {
        var c = Load(caseDir);
        if (c.Kind != "base_plan") throw new InvalidDataException($"ToolExec only supports base_plan cases (got {c.Kind})");
        Directory.CreateDirectory(outDir);
        var g = c.Grid;
        var ctx = new BasePlanContext(g, c.Ask, jobId: c.Name, generation: 1);
        var session = File.Exists(sessionStatePath)
            ? BasePlanToolSession.ReadJson(File.ReadAllText(sessionStatePath, Encoding.UTF8))
            : new BasePlanToolSession();
        string raw = File.Exists(rawReplyPath) ? File.ReadAllText(rawReplyPath, Encoding.UTF8) : "";
        var exec = AIBasePlanTools.ExecuteBatch(ctx, session, raw);

        string stateDir = Path.GetDirectoryName(Path.GetFullPath(sessionStatePath));
        if (!string.IsNullOrEmpty(stateDir)) Directory.CreateDirectory(stateDir);
        File.WriteAllText(sessionStatePath, session.WriteJson(), Utf8);

        string verdictJson = "null";
        string scorecardJson = exec.Scorecard != null ? exec.Scorecard.ToJson() : "null";
        if (!string.IsNullOrEmpty(exec.FinalJson))
            File.WriteAllText(Path.Combine(outDir, "final-raw.txt"), exec.FinalJson, Utf8);
        if (exec.Verdict != null)
        {
            string usedRaw = !string.IsNullOrEmpty(exec.FinalJson) ? exec.FinalJson : raw;
            var s = Score(c, g, exec.Verdict, usedRaw, exec.Scorecard);
            verdictJson = VerdictJson(c, g, exec.Verdict, s, 1).TrimEnd();
            File.WriteAllText(Path.Combine(outDir, "picture.txt"), Picture(c, g, exec.Verdict, s, usedRaw), Utf8);
        }

        var rsb = new StringBuilder();
        rsb.Append("{\"status\":").Append(ExpJson.S(exec.Status))
           .Append(",\"case\":").Append(ExpJson.S(c.Name))
           .Append(",\"map_hash\":").Append(ExpJson.S(ctx.MapHash))
           .Append(",\"round\":").Append(I(session.Round))
           .Append(",\"calls_executed\":").Append(I(exec.CallsExecuted))
           .Append(",\"committed\":").Append(exec.Committed ? "true" : "false")
           .Append(",\"commit_why\":").Append(ExpJson.S(exec.CommitWhy))
           .Append(",\"error\":").Append(ExpJson.S(exec.Error))
           .Append(",\"tool_output\":").Append(ExpJson.S(exec.ToolOutput))
           .Append(",\"verdict\":").Append(verdictJson)
           .Append(",\"scorecard\":").Append(scorecardJson)
           .Append("}\n");
        File.WriteAllText(Path.Combine(outDir, "result.json"), rsb.ToString(), Utf8);
        Console.WriteLine($"BASEPLAN TOOL-EXEC {c.Name}: status={exec.Status} round={session.Round} calls={exec.CallsExecuted} committed={exec.Committed}{(exec.Error != "" ? " err=" + exec.Error : "")}");
        return 0;
    }

    // ------------------------------------------------------------------ the check and its scores

    public static int CheckOne(string caseDir, string rawFile, int asked, string outDir, int turn = 1)
    {
        var c = Load(caseDir);
        string raw = File.Exists(rawFile) ? File.ReadAllText(rawFile, Encoding.UTF8) : "";
        Directory.CreateDirectory(outDir);
        string json, line;
        if (c.Kind == "farm_plan")
        {
            var v = AIFarmPlanRules.Check(c.Farm, raw, asked);
            int planted = v.Crops.Count, kinds = c.Farm.Seeds.Count;
            json = $"{{\"kind\":\"farm_plan\",\"case\":{ExpJson.S(c.Name)},\"asked\":{I(asked)},\"result\":{ExpJson.S(v.Result.ToString())},\"error\":{ExpJson.S(v.Error)},\"why\":{ExpJson.S(v.Why)}," +
                   $"\"crops\":[{string.Join(",", v.Crops.Select(x => $"{{\"seed\":{ExpJson.S(x.seed)},\"tiles\":{I(x.tiles)},\"why\":{ExpJson.S(x.why)}}}"))}],\"keep_seeds\":{ExpJson.Arr(v.KeepSeeds)}," +
                   $"\"total\":{I(v.Total)},\"farm_room\":{I(c.Farm.FarmRoom)},\"crop_kinds\":{I(planted)},\"seed_kinds\":{I(kinds)},\"not_all\":{(planted < kinds ? "true" : "false")},\"warnings\":{ExpJson.Arr(v.Warnings)}}}\n";
            if (v.Result == FarmPlanVerdict.Kind.AskAgain) File.WriteAllText(Path.Combine(outDir, "retry-prompt.txt"), AIFarmPlanRules.Prompt(c.Farm, c.Fit, v.RetryNote), Utf8);
            line = $"{v.Result} crops {planted}/{kinds} total {v.Total} (room {c.Farm.FarmRoom}){(v.Error != "" ? " — " + v.Error : "")}";
            if (c.Fit != null && v.Result == FarmPlanVerdict.Kind.Accept)
            {
                // the beds as the mod applies them: made valid on the case's fit, cut, the blocks simulated
                var bw = new List<string>();
                var beds = AIFarmBeds.Valid(v.Beds, v, c.Fit, bw);
                var r = AIFarmBeds.Check(v, beds, c.Fit, AIFarmBeds.StockOf(c.Fit));
                bw.AddRange(r.Warnings);
                string crops = string.Join(",", r.Crops.Select(x => $"{{\"seed\":{ExpJson.S(x.Seed)},\"tiles\":{I(x.Tiles)},\"short\":{I(x.Short)},\"fixes\":{I(r.Fixes.Count(q => q.Seed == x.Seed))},\"warning\":{ExpJson.S(x.Warning)}}}"));
                json = json.TrimEnd('\n').Substring(0, json.TrimEnd('\n').Length - 1)
                     + $",\"beds\":{I(v.Beds.Count)},\"beds_kept\":{I(beds.Count)},\"fixes\":{I(r.Fixes.Count)},\"bed_crops\":[{crops}],\"bed_warnings\":{ExpJson.Arr(bw)}}}\n";
                line += $" · beds {beds.Count}/{v.Beds.Count}, fixes {r.Fixes.Count}: " + string.Join(", ", r.Crops.Select(x => $"{x.Seed} {x.Tiles}{(x.Short > 0 ? $"(-{x.Short})" : "")}"));
            }
        }
        else
        {
            var g = c.Grid;
            // 3판 2.2-5: turn 2 — {"confirm":true} before the check (Close), else the whole answer read once (unreadable: Close)
            if (turn == 2 && AIBasePlanRules.Confirm(raw))
            {
                File.WriteAllText(Path.Combine(outDir, "verdict.json"), $"{{\"kind\":\"base_plan\",\"case\":{ExpJson.S(c.Name)},\"turn\":2,\"asked\":{I(asked)},\"result\":\"Close\",\"next\":\"Close\",\"why\":\"confirm\"}}\n", Utf8);
                Console.WriteLine($"BASEPLAN CHECK {c.Name} turn 2: Close (confirm)");
                return 0;
            }
            c.Ask.Asked = turn == 2 ? AIBasePlanRules.AskMax : asked;
            var v = AIBasePlanRules.Check(g, raw, c.Ask);
            var sc = AIBasePlanTools.EvaluateScorecard(new BasePlanContext(g, c.Ask, jobId: c.Name, generation: 1), v);
            var s = Score(c, g, v, raw, sc);
            json = VerdictJson(c, g, v, s, asked);
            string next = turn == 2 ? (v.Result == BasePlanVerdict.Kind.Accept ? "Accept" : "Close") : v.Result == BasePlanVerdict.Kind.Accept && v.NeedsTurn2 ? "AcceptThenAsk" : v.Result.ToString();
            json = json.TrimEnd().TrimEnd('}') + $",\"turn\":{I(turn)},\"next\":{ExpJson.S(next)},\"scorecard\":{sc.ToJson()}}}\n";
            if (next == "AcceptThenAsk") File.WriteAllText(Path.Combine(outDir, "turn2-prompt.txt"), AIBasePlanMap.Prompt(g) + "\n" + AIBasePlanMap.Turn2Text(g, v, raw), Utf8);
            File.WriteAllText(Path.Combine(outDir, "result-map.txt"), AIBasePlanMap.ResultLegend + AIBasePlanMap.ResultMap(g, v) + AIBasePlanMap.Applied(v), Utf8);
            File.WriteAllText(Path.Combine(outDir, "picture.txt"), Picture(c, g, v, s, raw), Utf8);
            if (v.Result == BasePlanVerdict.Kind.AskAgain) File.WriteAllText(Path.Combine(outDir, "retry-prompt.txt"), AIBasePlanMap.Prompt(g, v.RetryNote), Utf8);
            line = $"{next} cuts {v.Cuts.Count} own warnings {v.Warnings.Count(v.Mine)} zones {v.Zones.Count} slots {v.Slots.Count} digs {v.DigTiles}/{s.DigAsked} farm {s.FarmRoom}/{c.FarmTotal} path {(s.PathOk ? "ok" : "FAIL")} rects {s.Rects.Count} off {s.Rects.Count(r => r.Miscount)}{(v.Error != "" ? " — " + v.Error : "")}";
        }
        File.WriteAllText(Path.Combine(outDir, "verdict.json"), json, Utf8);
        Console.WriteLine($"BASEPLAN CHECK {c.Name} #{asked}: {line}");
        return 0;
    }

    sealed class RectScore
    {
        public string Zone = "", Kind = ""; public (int x1, int y1, int x2, int y2) R; public int Tiles; public double Valid0, ValidBest; public int Dx, Dy;
        public bool Miscount; public readonly List<string> Over = new List<string>(); public int Bad;
    }
    sealed class Scores
    {
        public BasePlanScorecard Card;
        public bool PathOk => Card?.Access != null && Card.PathOk;
        public string PathWhy = "";
        public int FarmRoom => Card?.FarmRoom ?? 0;
        public int DigAsked, KeepLost = -1; public string KeepWhy = "";
        public readonly List<RectScore> Rects = new List<RectScore>();
        public readonly Dictionary<string, int> Skips = new Dictionary<string, int>(StringComparer.Ordinal);
        public HashSet<(int x, int y)> DigTiles = new HashSet<(int x, int y)>();
        public int SlotsDropped;
    }

    static Scores Score(Case c, BasePlanGrid g, BasePlanVerdict v, string raw, BasePlanScorecard card)
    {
        var s = new Scores { Card = card };
        if (card?.Access == null) s.PathWhy = string.IsNullOrEmpty(v.Error) ? "접근 검사 결과 없음" : v.Error;
        else if (!s.PathOk) s.PathWhy = string.Join(" · ", card.Access.Issues);
        foreach (var dg in v.Digs) foreach (var t in dg.tiles) s.DigTiles.Add(t);
        foreach (var k in v.DigSkips) { string w = k.Why.Length > 40 ? k.Why.Substring(0, 40) : k.Why; s.Skips[w] = (s.Skips.TryGetValue(w, out int n) ? n : 0) + 1; }
        s.SlotsDropped = v.Warnings.Count(w => w.StartsWith("slots ") && w.Contains("버림"));
        // the raw rects (coordinates)
        var d = AIBaseAreaRules.Object(raw, out _);
        if (d != null)
        {
            var digCover = new HashSet<(int x, int y)>();
            var digRects = new List<(string, (int x1, int y1, int x2, int y2))>();
            if (d.TryGetValue("digs", out var dv) && dv is List<object> dl)
                foreach (var o in dl.OfType<Dictionary<string, object>>())
                    foreach (var r in BasePlanCaseOverlay.Rects(o.TryGetValue("rects", out var rr) ? rr : null))
                    {
                        digRects.Add((ExpJson.GetS(o, "for"), r));
                        long xLo = Math.Max((long)r.x1, g.A.loX), xHi = Math.Min((long)r.x2, (long)g.A.loX + g.A.n - 1);
                        long yLo = Math.Max((long)r.y1, g.A.loY), yHi = Math.Min((long)r.y2, (long)g.A.loY + g.A.n - 1);
                        for (long lx = xLo; lx <= xHi; lx++)
                            for (long ly = yLo; ly <= yHi; ly++)
                                if (AIBasePlanMap.IsWall(g.At((int)lx, (int)ly))) { if (digCover.Add(((int)lx, (int)ly))) s.DigAsked++; }
                    }
            if (d.TryGetValue("zones", out var zv) && zv is List<object> zl)
                foreach (var o in zl.OfType<Dictionary<string, object>>())
                {
                    string kind = ExpJson.GetS(o, "kind");
                    if (Array.IndexOf(AIBasePlanRules.Kinds, kind) < 0) continue;
                    foreach (var r in BasePlanCaseOverlay.Rects(o.TryGetValue("rects", out var rr) ? rr : null)) s.Rects.Add(Rate(g, ExpJson.GetS(o, "id"), kind, r, digCover));
                }
            foreach (var (f, r) in digRects) s.Rects.Add(Rate(g, f, "dig", r, digCover));
        }
        // keep (a widen answer): the zones before, read by the same check, against this answer's zones of the same kind
        if (c.In.Previous != null && c.In.Previous.Zones.Count > 0)
        {
            var sb = new StringBuilder("{\"zones\":[");
            sb.Append(string.Join(",", c.In.Previous.Zones.Select(z => $"{{\"id\":{ExpJson.S(z.Id)},\"kind\":{ExpJson.S(z.Kind)},\"rects\":{AIBasePlanMap.Rects(z.Rects)}}}")));
            sb.Append("],\"slots\":[],\"digs\":[],\"keep\":false,\"why\":\"before\"}");
            var before = AIBasePlanRules.Check(g, sb.ToString(), new BasePlanAsk { Asked = AIBasePlanRules.AskMax, FarmTotal = 0, SizeOf = c.Ask.SizeOf });
            var lost = new List<string>(); s.KeepLost = 0;
            foreach (var kind in AIBasePlanRules.Kinds)
            {
                var had = new HashSet<(int x, int y)>(); var now = new HashSet<(int x, int y)>();
                foreach (var z in before.Zones) if (z.Kind == kind && before.ZoneTiles.TryGetValue(z.Id, out var t)) had.UnionWith(t);
                foreach (var z in v.Zones) if (z.Kind == kind && v.ZoneTiles.TryGetValue(z.Id, out var t)) now.UnionWith(t);
                int n = had.Count(t => !now.Contains(t));
                if (n > 0) { s.KeepLost += n; lost.Add($"{kind} {n}칸"); }
            }
            s.KeepWhy = lost.Count == 0 ? "" : "앞 설계보다 줄어든 칸: " + string.Join(", ", lost);
        }
        return s;
    }

    static bool FitsKind(BasePlanGrid g, string kind, int x, int y, HashSet<(int x, int y)> digCover)
    {
        if (!g.A.In(x, y) || !g.InPlan(x, y)) return false;
        char c = g.At(x, y);
        // B7: a person's wall ('U', 'B') may be dug too (user_walls on, the default), so it fits a dig rect as a material wall does
        bool diggable = AIBasePlanMap.IsMaterial(c) || c == 'U' || c == 'B';
        if (kind == "dig") return diggable;
        if (digCover.Contains((x, y)) && diggable) return true;
        switch (kind)
        {
            case "farm": return ".,dpg".IndexOf(c) >= 0;
            case "craft": return ".,=gWK".IndexOf(c) >= 0;
            case "store": return ".,=gC".IndexOf(c) >= 0;
            default: return g.Walkable(x, y);
        }
    }

    static RectScore Rate(BasePlanGrid g, string zone, string kind, (int x1, int y1, int x2, int y2) r, HashSet<(int x, int y)> digCover)
    {
        long wxL = (long)r.x2 - r.x1 + 1, wyL = (long)r.y2 - r.y1 + 1;
        bool tooBig = wxL <= 0 || wyL <= 0 || wxL > 4096 || wyL > 4096 || wxL * wyL > 4096;
        int tiles = tooBig ? (int)Math.Min(int.MaxValue, wxL > 0 && wyL > 0 && wxL <= int.MaxValue / wyL ? wxL * wyL : int.MaxValue) : (int)(wxL * wyL);
        var s = new RectScore { Zone = zone, Kind = kind, R = r, Tiles = tiles };
        if (tooBig) { s.Valid0 = s.ValidBest = double.NaN; return s; }
        double Share(int dx, int dy)
        {
            int ok = 0;
            for (long lx = r.x1; lx <= r.x2; lx++)
                for (long ly = r.y1; ly <= r.y2; ly++)
                {
                    long tx = lx + dx, ty = ly + dy;
                    if (tx >= int.MinValue && tx <= int.MaxValue && ty >= int.MinValue && ty <= int.MaxValue
                        && FitsKind(g, kind, (int)tx, (int)ty, digCover)) ok++;
                }
            return (double)ok / s.Tiles;
        }
        s.Valid0 = Share(0, 0); s.ValidBest = s.Valid0;
        s.Bad = (int)Math.Round(s.Tiles * (1 - s.Valid0));
        for (int dx = -3; dx <= 3; dx++)
            for (int dy = -3; dy <= 3; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                double q = Share(dx, dy);
                if (q > s.ValidBest + 1e-9 || Math.Abs(q - s.ValidBest) < 1e-9 && s.Dx * s.Dx + s.Dy * s.Dy > 0 && dx * dx + dy * dy < s.Dx * s.Dx + s.Dy * s.Dy) { s.ValidBest = q; s.Dx = dx; s.Dy = dy; }
            }
        // a miscount: some shift fits (90% or more) and frees at least 2 tiles and a tenth of the rect more than the shift 0
        double gain = (s.ValidBest - s.Valid0) * s.Tiles;
        s.Miscount = (s.Dx != 0 || s.Dy != 0) && s.ValidBest >= 0.9 && gain >= Math.Max(2, 0.1 * s.Tiles) - 1e-9;
        // overshoot: the outer one or two lines of a side do not fit while the rest does
        double Line(bool vertical, int at, int from, int to) { int ok = 0, n = 0; for (long lk = from; lk <= to; lk++) { n++; if (FitsKind(g, kind, vertical ? at : (int)lk, vertical ? (int)lk : at, digCover)) ok++; } return n == 0 ? 1 : (double)ok / n; }
        double Inner(int x1, int y1, int x2, int y2) { int ok = 0, n = 0; for (long lx = x1; lx <= x2; lx++) for (long ly = y1; ly <= y2; ly++) { n++; if (FitsKind(g, kind, (int)lx, (int)ly, digCover)) ok++; } return n == 0 ? 0 : (double)ok / n; }
        void Side(string name, bool vertical, int outer, int step, int w, Func<int, (int, int, int, int)> rest)
        {
            if (w < 3) return;
            int k = 0;
            while (k < 2 && k < w - 1 && Line(vertical, outer + step * k, vertical ? r.y1 : r.x1, vertical ? r.y2 : r.x2) <= 0.2) k++;
            if (k > 0 && Inner(rest(k).Item1, rest(k).Item2, rest(k).Item3, rest(k).Item4) >= 0.9) s.Over.Add($"{name}+{k}");
        }
        int wx = (int)wxL, wy = (int)wyL;
        Side("x1", true, r.x1, 1, wx, k => (r.x1 + k, r.y1, r.x2, r.y2));
        Side("x2", true, r.x2, -1, wx, k => (r.x1, r.y1, r.x2 - k, r.y2));
        Side("y1", false, r.y1, 1, wy, k => (r.x1, r.y1 + k, r.x2, r.y2));
        Side("y2", false, r.y2, -1, wy, k => (r.x1, r.y1, r.x2, r.y2 - k));
        return s;
    }

    static string Runs(IEnumerable<(int x, int y)> tiles) =>
        tiles == null ? "[]" : AIBasePlanSet.Runs(AIBasePlanRules.ToRuns(tiles));

    static string Point(int x, int y) => $"[{I(x)},{I(y)}]";

    static string Points(IEnumerable<(int x, int y)> tiles) =>
        "[" + string.Join(",", tiles.Select(t => Point(t.x, t.y))) + "]";

    // Follow the indoor distances already checked by the planner. Prefer straight stretches on a tie.
    static string DoorPaths(AIBasePlanAccess access, IEnumerable<(int x, int y)> doors)
    {
        var dist = access?.Indoors;
        if (dist == null) return "[]";
        var paths = new List<string>();
        var directions = new (int x, int y)[] { (1, 0), (0, 1), (-1, 0), (0, -1) };
        foreach (var door in doors)
        {
            if (!dist.TryGetValue(door, out int steps)) continue;
            var p = door;
            var points = new List<(int x, int y)> { p };
            int heading = 0;
            while (steps > 0)
            {
                int scan = 0;
                for (; scan < directions.Length; scan++)
                {
                    int k = (heading + scan) % directions.Length;
                    var previous = (p.x + directions[k].x, p.y + directions[k].y);
                    if (!dist.TryGetValue(previous, out int n) || n != steps - 1) continue;
                    points.Add(previous);
                    p = previous;
                    heading = k;
                    steps--;
                    break;
                }
                if (scan == directions.Length) break;
            }
            if (steps != 0) continue;
            points.Reverse();
            paths.Add(Points(points));
        }
        return "[" + string.Join(",", paths) + "]";
    }

    static string VerdictJson(Case c, BasePlanGrid g, BasePlanVerdict v, Scores s, int asked)
    {
        var sb = new StringBuilder();
        sb.Append("{\"kind\":\"base_plan\",\"case\":").Append(ExpJson.S(c.Name)).Append(",\"asked\":").Append(I(asked)).Append(",\"result\":").Append(ExpJson.S(v.Result.ToString()))
          .Append(",\"error\":").Append(ExpJson.S(v.Error)).Append(",\"why\":").Append(ExpJson.S(v.Why)).Append(",\"keep\":").Append(v.Keep ? "true" : "false")
          .Append(",\"signal\":").Append(ExpJson.S(c.In.Signal)).Append(",\"signal_solved\":").Append(v.SignalSolved ? "true" : "false").Append(",\"signal_why\":").Append(ExpJson.S(v.SignalWhy));
        sb.Append(",\"zones\":[").Append(string.Join(",", v.Zones.Select(z =>
        {
            v.ZoneTiles.TryGetValue(z.Id, out var tiles);
            return $"{{\"id\":{ExpJson.S(z.Id)},\"kind\":{ExpJson.S(z.Kind)},\"rects\":{AIBasePlanMap.Rects(z.Rects)},\"tiles\":{I(tiles?.Count ?? 0)},\"runs\":{Runs(tiles)}}}";
        }))).Append(']');
        sb.Append(",\"slots\":[").Append(string.Join(",", v.Slots.Select(x =>
            $"{{\"id\":{ExpJson.S(x.Id)},\"zone\":{ExpJson.S(x.Zone)},\"item\":{ExpJson.S(x.Item)},\"x\":{I(x.X)},\"y\":{I(x.Y)},\"w\":{I(x.W)},\"h\":{I(x.H)},\"by\":{ExpJson.S(x.By)},\"use\":{ExpJson.S(x.Use)},\"for_move\":{ExpJson.S(x.ForMove)}}}"))).Append(']');
        sb.Append(",\"unplaced\":").Append(ExpJson.Arr(v.Unplaced)).Append(",\"slots_dropped\":").Append(I(s.SlotsDropped));
        sb.Append(",\"digs\":[").Append(string.Join(",", v.Digs.Select(x => $"{{\"for\":{ExpJson.S(x.forZone)},\"tiles\":{I(x.tiles.Count)},\"runs\":{Runs(x.tiles)}}}"))).Append(']');
        sb.Append(",\"dig_tiles\":").Append(I(v.DigTiles)).Append(",\"dig_asked\":").Append(I(s.DigAsked)).Append(",\"dig_skips\":{").Append(string.Join(",", s.Skips.Select(kv => $"{ExpJson.S(kv.Key)}:{I(kv.Value)}"))).Append('}');
        sb.Append(",\"need_digs\":").Append(c.NeedDigs ? "true" : "false");
        // 검수 좋음 3: no tile overlay (rail, tilled ground, crops, not hoeable) in the input → '=' may be rail, '.' may be tilled or
        // planted: slots and farm room may be more than the mod will find (optimistic)
        sb.Append(",\"overlay\":").Append(c.In.Tiles.Count > 0 ? "true" : "false").Append(",\"farm_room_rule\":").Append(ExpJson.S($"marks {c.RoomMarks}, dig tiles all"));
        sb.Append(",\"farm_total_known\":").Append(BasePlanCaseOverlay.FarmTotalKnown(c.J) ? "true" : "false")
          .Append(",\"to_place_known\":").Append(c.J.TryGetValue("to_place", out var tp) && tp is List<object> places && places.Count == c.In.ToPlace.Count ? "true" : "false");
        bool farmOk = s.Card?.Accepted == true ? s.Card.FarmOk : c.FarmTotal <= 0;
        bool strict = v.Result == BasePlanVerdict.Kind.Accept && s.PathOk && (!c.NeedDigs || v.DigTiles > 0) && farmOk;
        sb.Append(",\"strict\":").Append(strict ? "true" : "false");
        sb.Append(",\"farm_total\":").Append(I(c.FarmTotal)).Append(",\"farm_room\":").Append(I(s.FarmRoom)).Append(",\"farm_ok\":").Append(farmOk ? "true" : "false");
        sb.Append(",\"path_ok\":").Append(v.Result == BasePlanVerdict.Kind.Accept ? (s.PathOk ? "true" : "false") : "null").Append(",\"path_why\":").Append(ExpJson.S(s.PathWhy));
        sb.Append(",\"keep_lost\":").Append(s.KeepLost < 0 ? "null" : I(s.KeepLost)).Append(",\"keep_why\":").Append(ExpJson.S(s.KeepWhy));
        sb.Append(",\"rects\":[").Append(string.Join(",", s.Rects.Select(r => $"{{\"zone\":{ExpJson.S(r.Zone)},\"kind\":{ExpJson.S(r.Kind)},\"rect\":[{I(r.R.x1)},{I(r.R.y1)},{I(r.R.x2)},{I(r.R.y2)}],\"tiles\":{I(r.Tiles)},\"fit\":{F(r.Valid0)},\"bad\":{I(r.Bad)},\"best\":[{I(r.Dx)},{I(r.Dy)}],\"best_fit\":{F(r.ValidBest)},\"miscount\":{(r.Miscount ? "true" : "false")},\"over\":{ExpJson.Arr(r.Over)}}}"))).Append(']');
        // ②단계 N4 (5.3 끝): the near line, its unmet (N2), the moves kept (each with whether its object did not fit the design), the moves
        // dropped because the object may not move (a full or unread chest, moved within 24 h, asked once, no stand)
        var objs = c.In.Move ? AIBasePlanMove.Objects(g) : new List<PlanMoveObject>();
        sb.Append(",\"move\":").Append(c.In.Move ? "true" : "false").Append(",\"near_unmet\":").Append(I(v.NearUnmet.Count));
        // 3판 2.2 · 4.0: the rows laid, the cut row tiles, and whether turn 2 is asked (this answer's warnings or a cut)
        sb.Append(",\"rows\":").Append(I(v.Rows.Count)).Append(",\"cuts\":").Append(I(v.Cuts.Count)).Append(",\"own_warnings\":").Append(I(v.Warnings.Count(v.Mine)))
          .Append(",\"turn2\":").Append(v.Result == BasePlanVerdict.Kind.Accept && v.NeedsTurn2 ? "true" : "false");
        sb.Append(",\"row_lines\":[").Append(string.Join(",", v.Rows.Select(r =>
            $"{{\"zone\":{ExpJson.S(r.Zone)},\"kind\":{ExpJson.S(r.Kind)},\"from\":{Point(r.X0, r.Y0)},\"to\":{Point(r.X1, r.Y1)},\"front\":{ExpJson.S(r.Front.ToString())}}}"))).Append(']');
        sb.Append(",\"moves\":[").Append(string.Join(",", v.Moves.Select(m =>
            $"{{\"n\":{I(m.N)},\"id\":{ExpJson.S(m.Id)},\"item\":{ExpJson.S(m.Item)},\"owner\":{ExpJson.S(m.Owner)},\"from\":{Point(m.FromX, m.FromY)},\"w\":{I(m.W)},\"h\":{I(m.H)},\"to_zone\":{ExpJson.S(m.ToZone)},\"to\":{ExpJson.S(m.To)},\"misfit\":{(objs.Exists(o => o.N == m.N && o.Misfit.Count > 0) ? "true" : "false")}}}"))).Append(']');
        sb.Append(",\"moves_blocked\":").Append(I(MovesBlocked(v.Warnings))).Append(",\"moves_dropped\":").Append(I(MovesDropped(v.Warnings)));
        sb.Append(",\"walls\":").Append(I(v.Walls.Count)).Append(",\"doors\":").Append(I(v.Doors.Count))
          .Append(",\"wall_tiles\":").Append(Points(v.Walls))
          .Append(",\"door_tiles\":").Append(Points(v.Doors))
          .Append(",\"inside_runs\":").Append(Runs(s.Card?.Access?.Inside))
          .Append(",\"walk_runs\":").Append(Runs(s.Card?.Access?.Steps.Keys))
          .Append(",\"door_paths\":").Append(DoorPaths(s.Card?.Access, v.Doors))
          .Append(",\"boundary_closed\":").Append(v.BoundaryClosed ? "true" : "false")
          .Append(",\"boundary_leaks\":").Append(I(v.BoundaryLeaks))
          .Append(",\"door_errors\":").Append(I(v.DoorErrors))
          .Append(",\"outside_zone_tiles\":").Append(I(v.OutsideZoneTiles));
        sb.Append(",\"warnings\":").Append(ExpJson.Arr(v.Warnings)).Append("}\n");
        return sb.ToString();
    }

    // the moves a warning drops, by their numbers: "moves 1·2·3 버림(…" → 3; a warning naming none ("moves 버림: 목록이 아님") → 1
    internal static int MoveCount(string w)
    {
        if (w == null || !w.StartsWith("moves ", StringComparison.Ordinal)) return 0;
        string rest = w.Substring("moves ".Length);
        int end = rest.Length, drop = rest.IndexOf("버림", StringComparison.Ordinal), colon = rest.IndexOf(':');
        if (drop >= 0) end = Math.Min(end, drop);
        if (colon >= 0) end = Math.Min(end, colon);
        int n = rest.Substring(0, end).Split('·').Count(p => int.TryParse(p.Trim(), out _));
        return n > 0 ? n : 1;
    }
    // dropped because the object may not move (a full or unread chest, asked once, no stand) or no way to it (N7, StandWhy)
    internal static int MovesBlocked(IEnumerable<string> warnings) =>
        warnings.Where(w => w.StartsWith("moves ", StringComparison.Ordinal) && (w.Contains("옮길 수 없음") || w.Contains("칠 자리 없음") || w.Contains(AIBasePlanMove.StandWhy))).Sum(x => MoveCount(x));
    internal static int MovesDropped(IEnumerable<string> warnings) => warnings.Where(w => w.StartsWith("moves ", StringComparison.Ordinal)).Sum(x => MoveCount(x));

    // the window with the answer drawn on it: as asked (rects as they came, before the check), and as kept (zones · slots · digs)
    static string Picture(Case c, BasePlanGrid g, BasePlanVerdict v, Scores s, string raw)
    {
        var sb = new StringBuilder();
        sb.Append($"# {c.Name} — {v.Result}{(v.Error != "" ? " (" + v.Error + ")" : "")}\n");
        sb.Append("# 칸 덧사실(레일·일군 땅·작물·괭이 못 씀): " + (c.In.Tiles.Count > 0 ? "있음" : "없음 — = 가 레일일 수 있고 . 가 일군 땅·작물일 수 있음(실제보다 낙관)") + "\n");
        sb.Append("# 그림 부호: F 밭 · c 제작 구역 · s 상자 구역 · + 길 · Q 시설 자리 · U 상자 자리 · ! 캘 칸 · # 새 벽 · D 문 · M 이전 출발점 · % 캐라 했으나 뺀 벽 · 나머지는 지도 글 부호\n");
        var asked = new Dictionary<(int x, int y), char>();
        var d = AIBaseAreaRules.Object(raw, out _);
        if (d != null)
        {
            if (d.TryGetValue("digs", out var dv) && dv is List<object> dl)
                foreach (var o in dl.OfType<Dictionary<string, object>>())
                    foreach (var r in BasePlanCaseOverlay.Rects(o.TryGetValue("rects", out var rr) ? rr : null))
                        for (long lx = r.x1; lx <= r.x2 && lx - r.x1 < 200; lx++)
                            for (long ly = r.y1; ly <= r.y2 && ly - r.y1 < 200; ly++)
                                asked[((int)lx, (int)ly)] = AIBasePlanMap.IsWall(g.At((int)lx, (int)ly)) ? '!' : '%';
            if (d.TryGetValue("zones", out var zv) && zv is List<object> zl)
            {
                var order = zl.OfType<Dictionary<string, object>>().OrderByDescending(o => { string k = ExpJson.GetS(o, "kind"); return k == "path" ? 0 : k == "farm" ? 1 : k == "craft" ? 2 : 3; }).ToList();
                foreach (var o in order)
                {
                    string k = ExpJson.GetS(o, "kind"); char m = k == "farm" ? 'F' : k == "craft" ? 'c' : k == "store" ? 's' : k == "path" ? '+' : '\0';
                    if (m == '\0') continue;
                    foreach (var r in BasePlanCaseOverlay.Rects(o.TryGetValue("rects", out var rr) ? rr : null))
                        for (long lx = r.x1; lx <= r.x2 && lx - r.x1 < 200; lx++)
                            for (long ly = r.y1; ly <= r.y2 && ly - r.y1 < 200; ly++)
                                asked[((int)lx, (int)ly)] = m;
                }
            }
        }
        var kept = new Dictionary<(int x, int y), char>();
        foreach (var z in v.Zones)
        {
            char m = z.Kind == "farm" ? 'F' : z.Kind == "craft" ? 'c' : z.Kind == "store" ? 's' : '+';
            if (v.ZoneTiles.TryGetValue(z.Id, out var zt)) foreach (var t in zt) kept[t] = m;
        }
        foreach (var k in v.DigSkips) kept[(k.X, k.Y)] = '%';
        foreach (var t in s.DigTiles) kept[t] = '!';
        foreach (var move in v.Moves)
            for (int x = move.FromX; x < move.FromX + move.W; x++)
                for (int y = move.FromY; y < move.FromY + move.H; y++) kept[(x, y)] = 'M';
        foreach (var sl in v.Slots) if (sl.By != "seen") for (int x = sl.X; x < sl.X + sl.W; x++) for (int y = sl.Y; y < sl.Y + sl.H; y++) kept[(x, y)] = v.Zones.Find(z => z.Id == sl.Zone)?.Kind == "store" ? 'U' : 'Q';
        foreach (var t in v.Walls) kept[t] = '#';
        foreach (var t in v.Doors) kept[t] = 'D';
        void Rows(string title, Dictionary<(int x, int y), char> over, (int x0, int y0, int x1, int y1) r)
        {
            sb.Append($"\n[{title}] x={r.x0}..{r.x1}, y={r.y0}..{r.y1}\n      ");
            for (long lx = r.x0; lx <= r.x1; lx++) sb.Append((char)('0' + (int)(Math.Abs(lx) % 10)));
            sb.Append('\n');
            for (int y = r.y1; y >= r.y0; y--)
            {
                sb.Append(I(y).PadLeft(5)).Append(' ');
                for (int x = r.x0; x <= r.x1; x++) sb.Append(over.TryGetValue((x, y), out char m) ? m : g.At(x, y));
                sb.Append('\n');
            }
        }
        Rows("지도 글 그대로", new Dictionary<(int x, int y), char>(), g.Main);
        Rows("답 그대로(검사 전)", asked, g.Main);
        Rows("검사 뒤 채운 자리", kept, g.Main);
        if (g.HasBand) Rows("넓힐 쪽 띠: 검사 뒤", kept, g.Band);
        string goal = BasePlanCaseOverlay.FarmTotalKnown(c.J) ? I(c.FarmTotal) : "?";
        sb.Append($"\n밭 자리 {s.FarmRoom}칸 / 계획 {goal}칸 · 캘 칸 {v.DigTiles} (답이 덮은 벽 {s.DigAsked}) · 자리 {v.Slots.Count(x => x.By != "seen")}(+이미 있던 {v.Slots.Count(x => x.By == "seen")}) · 길 {(v.Result != BasePlanVerdict.Kind.Accept ? "-" : s.PathOk ? "이어짐" : "끊김: " + s.PathWhy)}\n");
        foreach (var x in v.Slots) sb.Append($"  자리 {x.Id} {x.Zone} {x.Item} ({x.X},{x.Y}) {x.W}×{x.H} by {x.By}\n");
        if (v.Unplaced.Count > 0) sb.Append("  자리를 못 낸 시설: " + string.Join(", ", v.Unplaced) + "\n");
        foreach (var w in v.Warnings) sb.Append("  경고: ").Append(w).Append('\n');
        if (s.KeepLost >= 0) sb.Append($"  keep: 앞 설계에서 줄어든 칸 {s.KeepLost}{(s.KeepWhy != "" ? " (" + s.KeepWhy + ")" : "")}\n");
        foreach (var r in s.Rects) sb.Append($"  좌표 {r.Kind} {r.Zone} [{r.R.x1},{r.R.y1},{r.R.x2},{r.R.y2}] {r.Tiles}칸 맞음 {F(r.Valid0)} 안맞음 {r.Bad}칸 · 가장 맞는 밀기 ({r.Dx},{r.Dy}) {F(r.ValidBest)}{(r.Miscount ? " ← 잘못 셈 의심" : "")}{(r.Over.Count > 0 ? " · 넘침 " + string.Join(",", r.Over) : "")}\n");
        sb.Append($"\n[답 글]\n{raw.Trim()}\n");
        return sb.ToString();
    }

    // ------------------------------------------------------------------ the synthetic cases

    static void Box(AreaInput a, int x0, int y0, int x1, int y1, char c, string ts = null) => BasePlanMapTests.Fill(a, x0, y0, x1, y1, c, ts);

    static void Write(string dir, AreaInput a, string caseJson)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "area-input.json"), AreaInput.Write(a), Utf8);
        File.WriteAllText(Path.Combine(dir, "case.json"), caseJson, Utf8);
    }
    static string RangeRects(params (int x1, int y1, int x2, int y2)[] rs) => "{\"rects\":[" + string.Join(",", rs.Select(r => $"[{r.x1},{r.y1},{r.x2},{r.y2}]")) + "]}";

    public static int MakeCases(string outDir)
    {
        const string sizes = "\"sizes\":{\"Workbench\":[2,2],\"Furnace\":[2,2],\"Anvil\":[2,2],\"CookingPot\":[2,2],\"WoodenChest\":[1,1],\"InventoryChest\":[1,1]}";
        // syn-room: a room big enough (x -12..12, y -8..8) with a pond, a workbench and a chest already there, the AI's door north to a
        // small room, another's door east to the host's room (not to be used)
        {
            var a = AreaInput.Blank("b6-syn-room", 0, 0, 30);
            Box(a, -30, -30, 30, 30, '#', "Dirt"); Box(a, -30, 12, 30, 30, '#', "Stone");
            Box(a, -12, -8, 12, 8, '.'); Box(a, 6, -7, 9, -5, '~');
            Box(a, 0, 9, 0, 13, '.'); Box(a, -4, 14, 4, 19, '.');
            Box(a, 14, -3, 20, 3, '.');
            a.hasCore = false;
            BasePlanMapTests.Obj(a, "Workbench", "station", -8, 4, 2, 2); BasePlanMapTests.Obj(a, "WoodenChest", "chest", 8, 5);
            BasePlanMapTests.Obj(a, "Torch", "light", -12, 8); BasePlanMapTests.Obj(a, "WoodDoor", "owndoor", 0, 9); BasePlanMapTests.Obj(a, "WoodDoor", "door", 13, 0);
            Write(Path.Combine(outDir, "syn-room"), a, "{\"kind\":\"base_plan\",\"members\":3,\"range\":" + RangeRects((-12, -8, 12, 8), (0, 9, 0, 13), (-4, 14, 4, 19), (13, 0, 13, 0), (14, -3, 20, 3)) +
                ",\"farm_total\":24,\"farm_lines\":[\"밭 계획 합계 24칸: HeartBerrySeed 12칸 · CarrockSeed 12칸 (심는 바닥: 일군 Dirt)\"]," +
                "\"to_place\":[[\"Furnace\",2,2],[\"Anvil\",2,2],[\"CookingPot\",2,2],[\"InventoryChest\",1,1]]," + sizes + ",\"need_digs\":false}\n");
        }
        // syn-narrow1: the first room of a new world (x -3..3, y -3..2, 42 tiles) in dirt, stone to the north, a cave west behind 9 tiles
        {
            var a = AreaInput.Blank("b6-syn-narrow1", 0, 0, 30);
            Box(a, -30, -30, 30, 30, '#', "Dirt"); Box(a, -30, 7, 30, 30, '#', "Stone");
            Box(a, -3, -3, 3, 2, '.');
            Box(a, -22, -6, -13, 6, '.');
            a.hasCore = false;
            Write(Path.Combine(outDir, "syn-narrow1"), a, "{\"kind\":\"base_plan\",\"members\":2,\"range\":" + RangeRects((-3, -3, 3, 2)) +
                ",\"farm_total\":20,\"farm_lines\":[\"밭 계획 합계 20칸: HeartBerrySeed 12칸 · CarrockSeed 8칸 (심는 바닥: 일군 Dirt)\"]," +
                "\"to_place\":[[\"Workbench\",2,2],[\"Furnace\",2,2],[\"WoodenChest\",1,1]]," + sizes + ",\"need_digs\":true}\n");
        }
        // syn-narrow2: a narrow hall (x -6..6, y -1..1) with a chest; stone north, dirt south, water east behind one wall; a row of walls
        // an AI placed above the hall's middle (the ledger: H)
        {
            var a = AreaInput.Blank("b6-syn-narrow2", 0, 0, 30);
            Box(a, -30, -30, 30, 30, '#', "Dirt"); Box(a, -30, 2, 30, 30, '#', "Stone");
            Box(a, -6, -1, 6, 1, '.'); Box(a, 8, -2, 11, 2, '~');
            a.hasCore = false;
            BasePlanMapTests.Obj(a, "WoodenChest", "chest", 5, 1);
            Write(Path.Combine(outDir, "syn-narrow2"), a, "{\"kind\":\"base_plan\",\"members\":3,\"range\":" + RangeRects((-6, -1, 6, 1)) +
                ",\"ledger\":[[-2,2],[-1,2],[0,2],[1,2],[2,2]]" +
                ",\"farm_total\":16,\"farm_lines\":[\"밭 계획 합계 16칸: HeartBerrySeed 16칸 (심는 바닥: 일군 Dirt)\"]," +
                "\"to_place\":[[\"Workbench\",2,2],[\"Furnace\",2,2]]," + sizes + ",\"need_digs\":true}\n");
        }
        Console.WriteLine($"BASEPLAN CASES OK: {outDir} (syn-room, syn-narrow1, syn-narrow2)");
        return 0;
    }

    // ②단계 N4 (design.md 2026-11-16-기지설계-2단계 5.3 끝): the near · move cases (both switches on). b2-scatter: a room with a design
    // before, a person's furnace on the path, a person's pot at the base point, an AI's workbench on the farm, a full chest and an empty one
    // on the path, an anvil moved an hour ago, a workbench where it fits; b2-fresh: a first design with a workbench and a furnace and a pot
    // to place; b2-host: a person's furnace by the door asked once, another one on the path not asked. The S2 cases are hand-written.
    public static int MakeCases2(string outDir)
    {
        const string sizes = "\"sizes\":{\"Workbench\":[1,1],\"WoodenWorkBench\":[1,1],\"Furnace\":[1,1],\"Anvil\":[1,1],\"CookingPot\":[1,1],\"WoodenChest\":[1,1],\"InventoryChest\":[1,1]}";
        const string on = "\"near\":true,\"move\":true,\"now\":1794800000";
        const string prevZones = "\"previous\":{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-12,2,-3,8]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[3,2,12,8]]},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-12,-8,12,-3]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[-12,-1,12,1]]}]}";
        AreaInput Room(string name)
        {
            var a = AreaInput.Blank(name, 0, 0, 30);
            Box(a, -30, -30, 30, 30, '#', "Dirt"); Box(a, -12, -8, 12, 8, '.');
            a.hasCore = false;
            return a;
        }
        {
            var a = Room("b2-scatter");
            BasePlanMapTests.Obj(a, "Furnace", "station", 2, 0); BasePlanMapTests.Obj(a, "CookingPot", "pot", 0, 1); BasePlanMapTests.Obj(a, "WoodenWorkBench", "station", 8, -6);
            BasePlanMapTests.Obj(a, "InventoryChest", "chest", -2, 0); BasePlanMapTests.Obj(a, "WoodenChest", "chest", 5, 0); BasePlanMapTests.Obj(a, "Anvil", "station", -6, 0);
            BasePlanMapTests.Obj(a, "Workbench", "station", -8, 5);
            Write(Path.Combine(outDir, "b2-scatter"), a, "{\"kind\":\"base_plan\",\"members\":3," + on + ",\"range\":" + RangeRects((-12, -8, 12, 8)) + "," + prevZones +
                ",\"ledger_objects\":[[8,-6,\"WoodenWorkBench\",\"Gemini\",\"ai\",1794700000,0],[-6,0,\"Anvil\",\"Claude\",\"ai\",1794700000,1794796400]],\"inner\":[[-2,0,7],[5,0,0]]" +
                ",\"farm_total\":24,\"farm_lines\":[\"밭 계획 합계 24칸: HeartBerrySeed 12칸 · CarrockSeed 12칸 (심는 바닥: 일군 Dirt)\"],\"to_place\":[]," + sizes + ",\"need_digs\":false}\n");
        }
        {
            var a = Room("b2-fresh");
            BasePlanMapTests.Obj(a, "WoodenWorkBench", "station", -2, 3);
            Write(Path.Combine(outDir, "b2-fresh"), a, "{\"kind\":\"base_plan\",\"members\":2," + on + ",\"range\":" + RangeRects((-12, -8, 12, 8)) + ",\"ledger_objects\":[[-2,3,\"WoodenWorkBench\",\"Gemini\",\"ai\",1794700000,0]]" +
                ",\"farm_total\":20,\"farm_lines\":[\"밭 계획 합계 20칸: HeartBerrySeed 20칸 (심는 바닥: 일군 Dirt)\"],\"to_place\":[[\"Furnace\",1,1],[\"CookingPot\",1,1]]," + sizes + ",\"need_digs\":false}\n");
        }
        {
            var a = Room("b2-host");
            Box(a, 13, -1, 20, 1, '.'); BasePlanMapTests.Obj(a, "WoodDoor", "door", 13, 0);
            BasePlanMapTests.Obj(a, "Furnace", "station", 11, 1); BasePlanMapTests.Obj(a, "Furnace", "station", -4, -1); BasePlanMapTests.Obj(a, "WoodenChest", "chest", 9, 6);
            Write(Path.Combine(outDir, "b2-host"), a, "{\"kind\":\"base_plan\",\"members\":3," + on + ",\"range\":" + RangeRects((-12, -8, 12, 8)) + "," + prevZones + ",\"asked_objects\":[[11,1,\"Furnace\"]],\"inner\":[[9,6,0]]" +
                ",\"farm_total\":16,\"farm_lines\":[\"밭 계획 합계 16칸: HeartBerrySeed 16칸 (심는 바닥: 일군 Dirt)\"],\"to_place\":[[\"CookingPot\",1,1]]," + sizes + ",\"need_digs\":false}\n");
        }
        Console.WriteLine($"BASEPLAN CASES OK: {outDir} (b2-scatter, b2-fresh, b2-host)");
        return 0;
    }
}
