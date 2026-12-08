// BasePlanTool — 기지 설계 ①단계 B6 (design.md 2026-11-15-기지설계-1단계 9장 B6 줄, 3.2~3.4 · 5.2 · 6A.3): the base_plan and farm_plan
// judgements offline, for Tools/ai-bridge/judge-run.mjs --kind base_plan|farm_plan. Every answer is read with the Core code the mod
// will use (AIBasePlanMap / AIBasePlanRules.Check with B4's dig rule, AIFarmPlanRules.Check), so the score never drifts from the mod.
//   dotnet run -c Release --project Tools/core-tests -- --base-plan-make-cases <dir>
//       the synthetic cases (syn-room, syn-narrow1, syn-narrow2: area-input.json + case.json); the S2 and farm cases are hand-written
//   dotnet run -c Release --project Tools/core-tests -- --base-plan-prep <case-dir> <out-dir>
//       out-dir/prompt.txt (the whole judge text), out-dir/meta.json {kind, world, base, map_hash, prompt_rev, prompt_chars}
//   dotnet run -c Release --project Tools/core-tests -- --base-plan-check <case-dir> <raw.txt> <asked> <out-dir> [turn]
//       out-dir/verdict.json  the verdict as the mod reads it, and the scores (path walked again, farm room, keep, coordinates);
//                             3판 2.2: "next" — Accept · AcceptThenAsk (turn 2 asked: out-dir/turn2-prompt.txt, the whole text sent) ·
//                             AskAgain · None; turn 2 (turn = 2): Close ({"confirm":true}, unreadable) or Accept
//       out-dir/picture.txt   the map with the answer as asked and with the zones · slots · digs the check kept (people look at
//                             '몰리지 않음' there)
//       out-dir/retry-prompt.txt  when the verdict is AskAgain: the text to ask again with (Prompt + RetryNote)
// case.json (base_plan): {"kind":"base_plan", "area":"area-input.json" (relative to the case), "range":{"zones":[ids]} |
//   {"rects":[[x1,y1,x2,y2]]} | null, "members":3, "signal":"" | "farm" | "slot:station2x2", "farm_total":20, "farm_lines":[…],
//   "to_place":[["Workbench",2,2]], "sizes":{"Workbench":[2,2]}, "previous":{"zones":[{id,kind,rects}]}, "notes":[…],
//   "ledger":[[x,y]] (walls the AI placed: H), "dig_facts":"ready" | "none", "need_digs":true, "base_name":"…"}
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
        public BasePlanInput In; public BasePlanAsk Ask = new BasePlanAsk(); public bool NeedDigs; public int FarmTotal; public string RoomMarks = FarmRoomMarks;
        public FarmPlanInput Farm; public FarmFit Fit;   // fit: the case's "fit" (null: none — the prompt without the ground fix parts)
        public int BaseX, BaseY;
    }

    static BaseDigFacts Facts() => new BaseDigFacts { Ledger = new AIPlacedWalls(), MadeTileset = ts => false, WallData = ts => ((int, int)?)(50, 0), Explosive = ts => false, BestDamage = 25 };

    static List<(int x1, int y1, int x2, int y2)> Rects(object o)
    {
        var l = new List<(int, int, int, int)>();
        if (o is List<object> rl)
            foreach (var r in rl)
                if (r is List<object> p && p.Count == 4 && p.All(q => q is double))
                {
                    int a = (int)(double)p[0], b = (int)(double)p[1], c = (int)(double)p[2], e = (int)(double)p[3];
                    l.Add((Math.Min(a, c), Math.Min(b, e), Math.Max(a, c), Math.Max(b, e)));
                }
        return l;
    }

    static Case Load(string dir)
    {
        var c = new Case { Dir = Path.GetFullPath(dir), Name = Path.GetFileName(Path.GetFullPath(dir).TrimEnd('\\', '/')) };
        c.J = ExpJson.Parse(File.ReadAllText(Path.Combine(dir, "case.json"), Encoding.UTF8)) as Dictionary<string, object>;
        if (c.J == null) throw new InvalidDataException($"{dir}/case.json: not JSON");
        c.Kind = ExpJson.GetS(c.J, "kind");
        var notes = ExpJson.GetSA(c.J, "notes");
        if (c.Kind == "farm_plan")
        {
            var f = new FarmPlanInput { Members = ExpJson.GetI(c.J, "members", 3), FarmRoom = ExpJson.GetI(c.J, "farm_room", -1) };
            if (c.J.TryGetValue("seeds", out var sv) && sv is List<object> sl)
                foreach (var o in sl.OfType<Dictionary<string, object>>())
                    f.Seeds.Add(new FarmSeedFact { Seed = ExpJson.GetS(o, "seed"), Crop = ExpJson.GetS(o, "crop"), Raw = ExpJson.GetS(o, "raw"), Grounds = ExpJson.GetS(o, "grounds"), Bag = ExpJson.GetI(o, "bag"), Chest = ExpJson.GetI(o, "chest"),
                        GrowSec = ExpJson.GetI(o, "grow_sec"), GroundOk = ExpJson.GetI(o, "ground_ok", -1), Planted = ExpJson.GetI(o, "planted") });
            if (c.J.TryGetValue("previous", out var pv) && pv is List<object> pl)
                foreach (var p in pl.OfType<List<object>>()) if (p.Count == 2 && p[0] is string s && p[1] is double t) f.Previous.Add((s, (int)t));
            f.HostNotes.AddRange(notes);
            c.Farm = f;
            if (c.J.TryGetValue("fit", out var fv) && fv is Dictionary<string, object> fd) { c.Fit = FitOf(fd); foreach (var s in f.Seeds) s.Fixable = AIFarmPlanFacts.FixableText(c.Fit, s.Seed); }   // the seed line's ground fix words, as the game's Fill
            c.World = ExpJson.GetS(c.J, "world");
            return c;
        }
        if (c.Kind != "base_plan") throw new InvalidDataException($"{dir}/case.json: kind must be base_plan or farm_plan");
        string areaFile = Path.GetFullPath(Path.Combine(dir, ExpJson.GetS(c.J, "area") is string af && af != "" ? af : "area-input.json"));
        string text = File.ReadAllText(areaFile, Encoding.UTF8);
        if (!AreaInput.TryRead(text, out var a, out string why)) throw new InvalidDataException($"{areaFile}: not area-input v1 ({why})");
        c.World = a.world; c.BaseX = a.baseX; c.BaseY = a.baseY;
        var input = new BasePlanInput { Area = a, Members = ExpJson.GetI(c.J, "members", 3), Signal = ExpJson.GetS(c.J, "signal") };
        input.DigFacts = ExpJson.GetS(c.J, "dig_facts") == "none" ? null : Facts();
        if (c.J.TryGetValue("ledger", out var lv) && lv is List<object> ll && input.DigFacts != null)
            foreach (var p in ll.OfType<List<object>>()) if (p.Count == 2) input.DigFacts.Ledger.Note((int)(double)p[0], (int)(double)p[1], "WallDirtBlock", "Gemini", 1, new[] { (a.baseX, a.baseY) });
        var dump = ExpJson.GetO(ExpJson.Parse(text) as Dictionary<string, object>, "dump");
        input.CraftableCatalog = ExpJson.GetI(c.J, "craftable_catalog", dump != null ? ExpJson.GetI(dump, "craftable_catalog", -1) : 543);
        var range = ExpJson.GetO(c.J, "range");
        if (range != null)
        {
            input.Range = new HashSet<(int x, int y)>();
            var zones = ExpJson.GetSA(range, "zones");
            if (zones.Count > 0) foreach (var t in AIBaseAreaRules.Range(AIBaseAreaMap.Build(a, ExpJson.GetI(range, "map_ver", 1)), zones).Inside) input.Range.Add(t);   // 가상 벽 검수 중요 4: the zones name the map of the range's map_ver (absent 1, no gaps — the cases of before)
            foreach (var r in Rects(range.TryGetValue("rects", out var rr) ? rr : null))
                for (int x = r.x1; x <= r.x2; x++) for (int y = r.y1; y <= r.y2; y++) input.Range.Add((x, y));
        }
        if (c.J.TryGetValue("to_place", out var tp) && tp is List<object> tl)
            foreach (var p in tl.OfType<List<object>>()) if (p.Count == 3 && p[0] is string s) input.ToPlace.Add((s, (int)(double)p[1], (int)(double)p[2]));
        input.FarmLines.AddRange(ExpJson.GetSA(c.J, "farm_lines"));
        input.HostNotes.AddRange(notes);
        var prev = ExpJson.GetO(c.J, "previous");
        if (prev != null && prev.TryGetValue("zones", out var pz) && pz is List<object> pzl)
        {
            input.Previous = new BasePlanRecord();
            foreach (var z in pzl.OfType<Dictionary<string, object>>())
            {
                var bz = new BasePlanZone { Id = ExpJson.GetS(z, "id"), Kind = ExpJson.GetS(z, "kind") };
                bz.Rects.AddRange(Rects(z.TryGetValue("rects", out var zr) ? zr : null));
                input.Previous.Zones.Add(bz);
            }
        }
        c.In = input;
        c.FarmTotal = ExpJson.GetI(c.J, "farm_total", 0);
        c.NeedDigs = c.J.TryGetValue("need_digs", out var nd) && nd is bool nb && nb;
        var sizes = new Dictionary<string, (int w, int h)>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in input.ToPlace) sizes[p.item] = (p.w, p.h);
        var sz = ExpJson.GetO(c.J, "sizes");
        if (sz != null) foreach (var kv in sz) if (kv.Value is List<object> wh && wh.Count == 2) sizes[kv.Key] = ((int)(double)wh[0], (int)(double)wh[1]);
        foreach (var o in a.objects) if ((o.kind == "station" || o.kind == "chest" || o.kind == "pot") && !sizes.ContainsKey(o.id) && o.tiles.Count > 0) { var b = AIBasePlanMap.Box(o.tiles); sizes[o.id] = (b.x1 - b.x0 + 1, b.y1 - b.y0 + 1); }
        // 검수 좋음 4: 3.4 12's farm room as the mod will count it (FarmRoom = the hoe's rule, H9 / 6A.8): free ground the hoe takes —
        // '.' ground, 'd' tilled and empty, 'g' dug — not 'p' (a crop on it) nor ',' (a ground fix first, S0 · B5); case.json
        // "farm_room_ok" (marks) may say otherwise. The dig tiles' ground (DigGroundOk) is not known offline: each counts (S0 전 기본)
        string marks = ExpJson.GetS(c.J, "farm_room_ok"); if (marks != "") c.RoomMarks = marks;
        c.Ask = new BasePlanAsk { FarmTotal = c.FarmTotal, SizeOf = item => sizes.TryGetValue(item ?? "", out var s) ? s : ((int, int)?)null };
        // ②단계 N4: "near" · "move" (the two switches, both off when absent: as ①), "now", "ledger_objects" [[x,y,item,by,origin,unix,moved]],
        // "inner" [[x,y,items]] (a chest's inside read), "asked_objects" [[x,y,item]]; a workbench's chest group 블록 (Q3-1, the game reads the recipe)
        input.Move = c.J.TryGetValue("move", out var mvv) && mvv is bool mvb && mvb;   // 3판: "near" is gone (the near fill removed)
        // 3판 2.3 · 3.1-2: the main base's own judgement unless "for_main_base": false; a case with a "situation" (the vision sim's
        // redesign cases) or "redesign": true is the host's '설계 다시'
        input.ForMainBase = !(c.J.TryGetValue("for_main_base", out var fmb) && fmb is bool fmbb && !fmbb);
        input.Redesign = c.J.ContainsKey("situation") || c.J.TryGetValue("redesign", out var rdv) && rdv is bool rdb && rdb;
        input.Now = c.J.TryGetValue("now", out var nw) && nw is double nwd ? (long)nwd : 1794800000;
        if (input.Move)
        {
            input.Ledger = new AIPlacedObjects();
            if (c.J.TryGetValue("ledger_objects", out var lo) && lo is List<object> lol)
                foreach (var p in lol.OfType<List<object>>()) if (p.Count == 7) input.Ledger.Note((int)(double)p[0], (int)(double)p[1], (string)p[2], (string)p[3], (string)p[4], (long)(double)p[5], (long)(double)p[6], new[] { (a.baseX, a.baseY) });
        }
        if (c.J.TryGetValue("inner", out var iv) && iv is List<object> il)
            foreach (var p in il.OfType<List<object>>()) if (p.Count == 3) input.ObjFacts[((int)(double)p[0], (int)(double)p[1])] = new PlanObjectFact { InnerKnown = true, Inner = (int)(double)p[2] };
        if (c.J.TryGetValue("asked_objects", out var ao) && ao is List<object> aol)
        {
            if (input.Previous == null) input.Previous = new BasePlanRecord();
            foreach (var p in aol.OfType<List<object>>()) if (p.Count == 3) input.Previous.AskedObjects.Add(new AskedObject { X = (int)(double)p[0], Y = (int)(double)p[1], Item = (string)p[2], Answer = AskedObject.No, Unix = input.Now - 100 });
        }
        return c;
    }

    public const string FarmRoomMarks = ".dg";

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
        else { var g = AIBasePlanMap.Build(c.In); prompt = AIBasePlanMap.Prompt(g); hash = AIBasePlanMap.InputHash(g); rev = AIBasePlanMap.PromptRev; }
        File.WriteAllText(Path.Combine(outDir, "prompt.txt"), prompt, Utf8);
        File.WriteAllText(Path.Combine(outDir, "meta.json"), $"{{\"kind\":{ExpJson.S(c.Kind)},\"world\":{ExpJson.S(WorldOf(c))},\"base\":{{\"id\":\"base\",\"x\":{I(c.BaseX)},\"y\":{I(c.BaseY)}}},\"map_hash\":{ExpJson.S(hash)},\"prompt_rev\":{I(rev)},\"prompt_chars\":{I(prompt.Length)}}}\n", Utf8);
        Console.WriteLine($"BASEPLAN PREP OK: {c.Name} {c.Kind} ({prompt.Length} chars, input {hash}, prompt rev {rev})");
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
            var g = AIBasePlanMap.Build(c.In);
            // 3판 2.2-5: turn 2 — {"confirm":true} before the check (Close), else the whole answer read once (unreadable: Close)
            if (turn == 2 && AIBasePlanRules.Confirm(raw))
            {
                File.WriteAllText(Path.Combine(outDir, "verdict.json"), $"{{\"kind\":\"base_plan\",\"case\":{ExpJson.S(c.Name)},\"turn\":2,\"asked\":{I(asked)},\"result\":\"Close\",\"next\":\"Close\",\"why\":\"confirm\"}}\n", Utf8);
                Console.WriteLine($"BASEPLAN CHECK {c.Name} turn 2: Close (confirm)");
                return 0;
            }
            c.Ask.Asked = turn == 2 ? AIBasePlanRules.AskMax : asked;
            c.Ask.FarmRoomOk = (x, y) => c.RoomMarks.IndexOf(g.At(x, y)) >= 0;
            var v = AIBasePlanRules.Check(g, raw, c.Ask);
            var s = Score(c, g, v, raw);
            json = VerdictJson(c, g, v, s, asked);
            string next = turn == 2 ? (v.Result == BasePlanVerdict.Kind.Accept ? "Accept" : "Close") : v.Result == BasePlanVerdict.Kind.Accept && v.NeedsTurn2 ? "AcceptThenAsk" : v.Result.ToString();
            json = json.TrimEnd().TrimEnd('}') + $",\"turn\":{I(turn)},\"next\":{ExpJson.S(next)}}}\n";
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
        public bool PathOk = true; public string PathWhy = "";
        public int FarmRoom, DigAsked, KeepLost = -1; public string KeepWhy = "";
        public readonly List<RectScore> Rects = new List<RectScore>();
        public readonly Dictionary<string, int> Skips = new Dictionary<string, int>(StringComparer.Ordinal);
        public HashSet<(int x, int y)> DigTiles = new HashSet<(int x, int y)>();
        public int SlotsDropped;
    }

    static Scores Score(Case c, BasePlanGrid g, BasePlanVerdict v, string raw)
    {
        var s = new Scores();
        foreach (var dg in v.Digs) foreach (var t in dg.tiles) s.DigTiles.Add(t);
        foreach (var k in v.DigSkips) { string w = k.Why.Length > 40 ? k.Why.Substring(0, 40) : k.Why; s.Skips[w] = (s.Skips.TryGetValue(w, out int n) ? n : 0) + 1; }
        s.SlotsDropped = v.Warnings.Count(w => w.StartsWith("slots ") && w.Contains("버림"));
        char Post(int x, int y) => s.DigTiles.Contains((x, y)) ? 'g' : g.At(x, y);
        // farm room (3.4 12's count: dig tiles count, else . d p g)
        foreach (var z in v.Zones)
            if (z.Kind == "farm" && v.ZoneTiles.TryGetValue(z.Id, out var ft))
                foreach (var t in ft) if (s.DigTiles.Contains(t) || c.RoomMarks.IndexOf(Post(t.x, t.y)) >= 0 && !AIBasePlanRules.NearRailOrFloor(g, t.x, t.y)) s.FarmRoom++;   // 3판 C4b: as the mod counts the room
        // the path walked again (independent of the Filler): after the digs, the slots blocked
        if (v.Result == BasePlanVerdict.Kind.Accept) Walk(c, g, v, s);
        // the raw rects (coordinates)
        var d = AIBaseAreaRules.Object(raw, out _);
        if (d != null)
        {
            var digCover = new HashSet<(int x, int y)>();
            var digRects = new List<(string, (int x1, int y1, int x2, int y2))>();
            if (d.TryGetValue("digs", out var dv) && dv is List<object> dl)
                foreach (var o in dl.OfType<Dictionary<string, object>>())
                    foreach (var r in Rects(o.TryGetValue("rects", out var rr) ? rr : null))
                    {
                        digRects.Add((ExpJson.GetS(o, "for"), r));
                        for (int x = r.x1; x <= r.x2; x++) for (int y = r.y1; y <= r.y2; y++) if (AIBasePlanMap.IsWall(g.At(x, y))) { if (digCover.Add((x, y))) s.DigAsked++; }
                    }
            if (d.TryGetValue("zones", out var zv) && zv is List<object> zl)
                foreach (var o in zl.OfType<Dictionary<string, object>>())
                {
                    string kind = ExpJson.GetS(o, "kind");
                    if (Array.IndexOf(AIBasePlanRules.Kinds, kind) < 0) continue;
                    foreach (var r in Rects(o.TryGetValue("rects", out var rr) ? rr : null)) s.Rects.Add(Rate(g, ExpJson.GetS(o, "id"), kind, r, digCover));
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
            default: return ".,dpg=rNT".IndexOf(c) >= 0 || c == 'D';
        }
    }

    static RectScore Rate(BasePlanGrid g, string zone, string kind, (int x1, int y1, int x2, int y2) r, HashSet<(int x, int y)> digCover)
    {
        var s = new RectScore { Zone = zone, Kind = kind, R = r, Tiles = (r.x2 - r.x1 + 1) * (r.y2 - r.y1 + 1) };
        if (s.Tiles > 4096) { s.Valid0 = s.ValidBest = double.NaN; return s; }
        double Share(int dx, int dy)
        {
            int ok = 0;
            for (int x = r.x1; x <= r.x2; x++) for (int y = r.y1; y <= r.y2; y++) if (FitsKind(g, kind, x + dx, y + dy, digCover)) ok++;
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
        double Line(bool vertical, int at, int from, int to) { int ok = 0, n = 0; for (int k = from; k <= to; k++) { n++; if (FitsKind(g, kind, vertical ? at : k, vertical ? k : at, digCover)) ok++; } return n == 0 ? 1 : (double)ok / n; }
        double Inner(int x1, int y1, int x2, int y2) { int ok = 0, n = 0; for (int x = x1; x <= x2; x++) for (int y = y1; y <= y2; y++) { n++; if (FitsKind(g, kind, x, y, digCover)) ok++; } return n == 0 ? 0 : (double)ok / n; }
        void Side(string name, bool vertical, int outer, int step, int w, Func<int, (int, int, int, int)> rest)
        {
            if (w < 3) return;
            int k = 0;
            while (k < 2 && k < w - 1 && Line(vertical, outer + step * k, vertical ? r.y1 : r.x1, vertical ? r.y2 : r.x2) <= 0.2) k++;
            if (k > 0 && Inner(rest(k).Item1, rest(k).Item2, rest(k).Item3, rest(k).Item4) >= 0.9) s.Over.Add($"{name}+{k}");
        }
        int wx = r.x2 - r.x1 + 1, wy = r.y2 - r.y1 + 1;
        Side("x1", true, r.x1, 1, wx, k => (r.x1 + k, r.y1, r.x2, r.y2));
        Side("x2", true, r.x2, -1, wx, k => (r.x1, r.y1, r.x2 - k, r.y2));
        Side("y1", false, r.y1, 1, wy, k => (r.x1, r.y1 + k, r.x2, r.y2));
        Side("y2", false, r.y2, -1, wy, k => (r.x1, r.y1, r.x2, r.y2 - k));
        return s;
    }

    static void Walk(Case c, BasePlanGrid g, BasePlanVerdict v, Scores s)
    {
        var block = new HashSet<(int x, int y)>();
        foreach (var sl in v.Slots) if (sl.By != "seen") for (int x = sl.X; x < sl.X + sl.W; x++) for (int y = sl.Y; y < sl.Y + sl.H; y++) block.Add((x, y));
        // a tile one walks on, the slots' footprints left out (the mod's Walkable before any slot is placed)
        bool Floor(int x, int y, bool after)
        {
            if (!g.InPlan(x, y)) return false;
            char ch = after && s.DigTiles.Contains((x, y)) ? 'g' : g.At(x, y);
            if (ch == 'x') { char rc = g.A.At(x, y); return rc == '.' || rc == '='; }
            return ".,dpg=rNT".IndexOf(ch) >= 0 || ch == 'D';
        }
        HashSet<(int x, int y)> Reach(bool after)
        {
            bool Open(int x, int y) => !block.Contains((x, y)) && Floor(x, y, after);
            var seen = new HashSet<(int x, int y)>(); var q = new Queue<(int x, int y)>();
            void Seed(int x, int y) { if (Open(x, y) && seen.Add((x, y))) q.Enqueue((x, y)); }
            Seed(g.A.baseX, g.A.baseY);
            if (q.Count == 0) for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) Seed(g.A.baseX + dx, g.A.baseY + dy);
            if (q.Count == 0 && g.ObjAt.TryGetValue((g.A.baseX, g.A.baseY), out var o)) foreach (var t in o.tiles) { Seed(t.x + 1, t.y); Seed(t.x - 1, t.y); Seed(t.x, t.y + 1); Seed(t.x, t.y - 1); }
            while (q.Count > 0)
            {
                var t = q.Dequeue();
                Seed(t.x + 1, t.y); Seed(t.x - 1, t.y); Seed(t.x, t.y + 1); Seed(t.x, t.y - 1);
            }
            return seen;
        }
        bool StandReached(BasePlanSlot sl, HashSet<(int x, int y)> r)
        {
            for (int x = sl.X; x < sl.X + sl.W; x++) if (r.Contains((x, sl.Y - 1)) || r.Contains((x, sl.Y + sl.H))) return true;
            for (int y = sl.Y; y < sl.Y + sl.H; y++) if (r.Contains((sl.X - 1, y)) || r.Contains((sl.X + sl.W, y))) return true;
            return false;
        }
        // 검수 9100398d 꼭 1 (the mod's rule 7): a zone tile is reached, or it is floor and a 4-neighbour of it is — the neighbour of a
        // wall or object tile in the zone does not count
        bool Touch(HashSet<(int x, int y)> r, (int x, int y) t) => r.Contains(t) || Floor(t.x, t.y, true) && (r.Contains((t.x + 1, t.y)) || r.Contains((t.x - 1, t.y)) || r.Contains((t.x, t.y + 1)) || r.Contains((t.x, t.y - 1)));
        var why = new List<string>();
        var ra = Reach(true);
        if (ra.Count == 0) why.Add("기지 지점에서 걸을 칸이 없음");
        foreach (var sl in v.Slots) if (sl.By != "seen" && !StandReached(sl, ra)) why.Add($"자리 {sl.Item} ({sl.X},{sl.Y}) 설 칸에 못 감(캔 뒤)");
        foreach (var z in v.Zones) if (z.Kind != "path" && v.ZoneTiles.TryGetValue(z.Id, out var zt) && zt.Count > 0 && !zt.Any(t => Touch(ra, t))) why.Add($"구역 {z.Id} 에 못 감(캔 뒤)");
        if (s.DigTiles.Count > 0)
        {
            var rb = Reach(false);
            foreach (var sl in v.Slots)
            {
                bool onDig = false;
                for (int x = sl.X; x < sl.X + sl.W; x++) for (int y = sl.Y; y < sl.Y + sl.H; y++) if (s.DigTiles.Contains((x, y))) onDig = true;
                if (sl.By != "seen" && !onDig && !StandReached(sl, rb)) why.Add($"자리 {sl.Item} ({sl.X},{sl.Y}) 설 칸에 못 감(캐기 전)");
            }
        }
        s.PathOk = why.Count == 0; s.PathWhy = string.Join("; ", why);
    }

    static string VerdictJson(Case c, BasePlanGrid g, BasePlanVerdict v, Scores s, int asked)
    {
        var sb = new StringBuilder();
        sb.Append("{\"kind\":\"base_plan\",\"case\":").Append(ExpJson.S(c.Name)).Append(",\"asked\":").Append(I(asked)).Append(",\"result\":").Append(ExpJson.S(v.Result.ToString()))
          .Append(",\"error\":").Append(ExpJson.S(v.Error)).Append(",\"why\":").Append(ExpJson.S(v.Why)).Append(",\"keep\":").Append(v.Keep ? "true" : "false")
          .Append(",\"signal\":").Append(ExpJson.S(c.In.Signal)).Append(",\"signal_solved\":").Append(v.SignalSolved ? "true" : "false").Append(",\"signal_why\":").Append(ExpJson.S(v.SignalWhy));
        sb.Append(",\"zones\":[").Append(string.Join(",", v.Zones.Select(z => $"{{\"id\":{ExpJson.S(z.Id)},\"kind\":{ExpJson.S(z.Kind)},\"rects\":{AIBasePlanMap.Rects(z.Rects)},\"tiles\":{I(v.ZoneTiles.TryGetValue(z.Id, out var t) ? t.Count : 0)}}}"))).Append(']');
        sb.Append(",\"slots\":[").Append(string.Join(",", v.Slots.Select(x => $"{{\"id\":{ExpJson.S(x.Id)},\"zone\":{ExpJson.S(x.Zone)},\"item\":{ExpJson.S(x.Item)},\"x\":{I(x.X)},\"y\":{I(x.Y)},\"w\":{I(x.W)},\"h\":{I(x.H)},\"by\":{ExpJson.S(x.By)}}}"))).Append(']');
        sb.Append(",\"unplaced\":").Append(ExpJson.Arr(v.Unplaced)).Append(",\"slots_dropped\":").Append(I(s.SlotsDropped));
        sb.Append(",\"digs\":[").Append(string.Join(",", v.Digs.Select(x => $"{{\"for\":{ExpJson.S(x.forZone)},\"tiles\":{I(x.tiles.Count)},\"runs\":[{string.Join(",", AIBasePlanRules.ToRuns(x.tiles).Select(rn => $"[{I(rn.y)},{I(rn.x0)},{I(rn.x1)}]"))}]}}"))).Append(']');
        sb.Append(",\"dig_tiles\":").Append(I(v.DigTiles)).Append(",\"dig_asked\":").Append(I(s.DigAsked)).Append(",\"dig_skips\":{").Append(string.Join(",", s.Skips.Select(kv => $"{ExpJson.S(kv.Key)}:{I(kv.Value)}"))).Append('}');
        sb.Append(",\"need_digs\":").Append(c.NeedDigs ? "true" : "false");
        // 검수 좋음 3: no tile overlay (rail, tilled ground, crops, not hoeable) in the input → '=' may be rail, '.' may be tilled or
        // planted: slots and farm room may be more than the mod will find (optimistic)
        sb.Append(",\"overlay\":").Append(c.In.Tiles.Count > 0 ? "true" : "false").Append(",\"farm_room_rule\":").Append(ExpJson.S($"marks {c.RoomMarks}, dig tiles all"));
        bool strict = v.Result == BasePlanVerdict.Kind.Accept && s.PathOk && (!c.NeedDigs || v.DigTiles > 0) && (c.FarmTotal <= 0 || s.FarmRoom >= c.FarmTotal);
        sb.Append(",\"strict\":").Append(strict ? "true" : "false");
        sb.Append(",\"farm_total\":").Append(I(c.FarmTotal)).Append(",\"farm_room\":").Append(I(s.FarmRoom)).Append(",\"farm_ok\":").Append(c.FarmTotal <= 0 || s.FarmRoom >= c.FarmTotal ? "true" : "false");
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
        sb.Append(",\"moves\":[").Append(string.Join(",", v.Moves.Select(m => $"{{\"n\":{I(m.N)},\"item\":{ExpJson.S(m.Item)},\"owner\":{ExpJson.S(m.Owner)},\"to_zone\":{ExpJson.S(m.ToZone)},\"to\":{ExpJson.S(m.To)},\"misfit\":{(objs.Exists(o => o.N == m.N && o.Misfit.Count > 0) ? "true" : "false")}}}"))).Append(']');
        sb.Append(",\"moves_blocked\":").Append(I(MovesBlocked(v.Warnings))).Append(",\"moves_dropped\":").Append(I(MovesDropped(v.Warnings)));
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
        sb.Append("# 그림 부호: F 밭 · c 제작 구역 · s 상자 구역 · + 길 · Q 시설 자리 · U 상자 자리 · ! 캘 칸(남음) · % 캐라 했으나 뺀 벽 · 나머지는 지도 글 부호\n");
        var asked = new Dictionary<(int x, int y), char>();
        var d = AIBaseAreaRules.Object(raw, out _);
        if (d != null)
        {
            if (d.TryGetValue("digs", out var dv) && dv is List<object> dl)
                foreach (var o in dl.OfType<Dictionary<string, object>>())
                    foreach (var r in Rects(o.TryGetValue("rects", out var rr) ? rr : null))
                        for (int x = r.x1; x <= r.x2 && x - r.x1 < 200; x++) for (int y = r.y1; y <= r.y2 && y - r.y1 < 200; y++) asked[(x, y)] = AIBasePlanMap.IsWall(g.At(x, y)) ? '!' : '%';
            if (d.TryGetValue("zones", out var zv) && zv is List<object> zl)
            {
                var order = zl.OfType<Dictionary<string, object>>().OrderByDescending(o => { string k = ExpJson.GetS(o, "kind"); return k == "path" ? 0 : k == "farm" ? 1 : k == "craft" ? 2 : 3; }).ToList();
                foreach (var o in order)
                {
                    string k = ExpJson.GetS(o, "kind"); char m = k == "farm" ? 'F' : k == "craft" ? 'c' : k == "store" ? 's' : k == "path" ? '+' : '\0';
                    if (m == '\0') continue;
                    foreach (var r in Rects(o.TryGetValue("rects", out var rr) ? rr : null))
                        for (int x = r.x1; x <= r.x2 && x - r.x1 < 200; x++) for (int y = r.y1; y <= r.y2 && y - r.y1 < 200; y++) asked[(x, y)] = m;
                }
            }
        }
        var kept = new Dictionary<(int x, int y), char>();
        foreach (var k in v.DigSkips) kept[(k.X, k.Y)] = '%';
        foreach (var t in s.DigTiles) kept[t] = '!';
        foreach (var z in v.Zones)
        {
            char m = z.Kind == "farm" ? 'F' : z.Kind == "craft" ? 'c' : z.Kind == "store" ? 's' : '+';
            if (v.ZoneTiles.TryGetValue(z.Id, out var zt)) foreach (var t in zt) kept[t] = m;
        }
        foreach (var sl in v.Slots) if (sl.By != "seen") for (int x = sl.X; x < sl.X + sl.W; x++) for (int y = sl.Y; y < sl.Y + sl.H; y++) kept[(x, y)] = v.Zones.Find(z => z.Id == sl.Zone)?.Kind == "store" ? 'U' : 'Q';
        void Rows(string title, Dictionary<(int x, int y), char> over, (int x0, int y0, int x1, int y1) r)
        {
            sb.Append($"\n[{title}] x={r.x0}..{r.x1}, y={r.y0}..{r.y1}\n      ");
            for (int x = r.x0; x <= r.x1; x++) sb.Append((char)('0' + Math.Abs(x) % 10));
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
        sb.Append($"\n밭 자리 {s.FarmRoom}칸 / 계획 {c.FarmTotal}칸 · 캘 칸 {v.DigTiles} (답이 덮은 벽 {s.DigAsked}) · 자리 {v.Slots.Count(x => x.By != "seen")}(+이미 있던 {v.Slots.Count(x => x.By == "seen")}) · 길 {(v.Result != BasePlanVerdict.Kind.Accept ? "-" : s.PathOk ? "이어짐" : "끊김: " + s.PathWhy)}\n");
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
