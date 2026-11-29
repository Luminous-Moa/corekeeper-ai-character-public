// BaseAreaTool — 기지범위LLM S3: the Core rules as command-line steps for Tools/ai-bridge/judge-run.mjs (no Unity, no game).
// The judge run reads every answer with the same C# code the mod uses (AIBaseAreaRules.Check / Decide / Range / Fallback), so
// the score never drifts from the mod's reading.
//   dotnet run -c Release --project Tools/core-tests -- --base-area-prep <area-input.json> <out-dir> [host note …]
//       out-dir/prompt.txt  the whole judge prompt (AIBaseAreaMap.Prompt)
//       out-dir/meta.json   {world, base, map_hash, prompt_rev, n, can_judge, can_judge_why, needs_wider, needs_wider_why, zones:[…]}
//   dotnet run -c Release --project Tools/core-tests -- --base-area-score <area-input.json> <answers.jsonl> <truth.json|-> <out.json>
//       answers.jsonl: one line per call {case, member, rep, status, ok, error, ms, raw, …} (judge-run writes it)
//       truth.json:    {"v":1, "map_hash":"…" (optional: checked), "base":["A","C"] (ids), "tiles":[[x,y],…] (tiles the user
//                      marked as base: their zones), "not":["F"] (optional, zones that must stay out), "map_ver":2 (optional: the
//                      map its ids name — absent 1, no gaps; 가상 벽 검수 중요 4: the answers' map is meta.json's map_ver beside out.json)}
//       out.json:      per answer the verdict (as the mod reads it) and the metrics; per member the means; the stand-in range's
//                      metrics beside them
// Metrics (design 4장 / investigate 4.1): edge_recall (the truth range's edge walls inside the chosen edge — the most important),
// false_tiles (inside tiles of chosen zones outside the truth zones), zone_recall / zone_precision, iou (inside tiles), bad (a
// call that came back whose answer the mod cannot use), call_failed (no answer: timeout, limit, busy …), ms, agree (the share
// of a member's usable answers equal to its most common choice).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

public static class BaseAreaTool
{
    static readonly HashSet<string> JsonErrors = new HashSet<string> { "빈 답", "JSON 객체가 아님", "JSON 문법이 틀림", "JSON 객체가 둘 이상", "JSON을 읽지 못함" };
    // the answer was one JSON object the mod read: usable, or refused for what it says (ids, base empty). 검수 S3 반영 낮음 2: a text
    // the shape check passed but ExpJson could not read gives Check's error "JSON을 읽지 못함" (S4 C1; "" before it) — no JSON either
    static bool JsonOk(AreaVerdict v) => v.Ok || v.Error != "" && !JsonErrors.Contains(v.Error);
    static string F(double d) => double.IsNaN(d) ? "null" : d.ToString("0.###", CultureInfo.InvariantCulture);

    // 가상 벽 검수 중요 4: the map_ver of a Prep meta.json (no file, no field: 1)
    public static int MetaMapVer(string metaFile)
    {
        if (!File.Exists(metaFile)) return 1;
        var d = ExpJson.Parse(File.ReadAllText(metaFile, Encoding.UTF8).TrimStart('﻿')) as Dictionary<string, object>;
        return d != null && d.TryGetValue("map_ver", out var v) && v is double dv && dv >= 1 ? (int)dv : 1;
    }
    // the zones of m more than half inside tiles
    public static HashSet<int> ZonesByTiles(AreaMap m, HashSet<(int x, int y)> tiles)
    {
        var res = new HashSet<int>();
        foreach (var z in m.Zones) { int c = 0; foreach (var t in z.tiles) if (tiles.Contains(t)) c++; if (c * 2 > z.tiles.Count) res.Add(z.index); }
        return res;
    }

    static AreaInput ReadInput(string file)
    {
        if (!AreaInput.TryRead(File.ReadAllText(file, Encoding.UTF8), out var a, out string why)) throw new InvalidDataException($"{file}: not area-input v1 ({why})");
        return a;
    }

    public static int Prep(string inputFile, string outDir, IList<string> notes)
    {
        var a = ReadInput(inputFile);
        var m = AIBaseAreaMap.Build(a, true);   // 가상 벽: as the mod's base area judgement
        Directory.CreateDirectory(outDir);
        File.WriteAllText(Path.Combine(outDir, "prompt.txt"), AIBaseAreaMap.Prompt(m, notes), new UTF8Encoding(false));
        bool can = AIBaseAreaMap.CanJudge(a, out string canWhy), wider = AIBaseAreaMap.NeedsWider(m, out string widerWhy);
        var sb = new StringBuilder();
        sb.Append("{\"world\":").Append(ExpJson.S(a.world)).Append(",\"base\":{\"id\":").Append(ExpJson.S(a.baseId)).Append(",\"x\":").Append(a.baseX).Append(",\"y\":").Append(a.baseY).Append('}')
          .Append(",\"map_hash\":").Append(ExpJson.S(AIBaseAreaMap.MapHash(a))).Append(",\"prompt_rev\":").Append(AIBaseAreaMap.PromptRev).Append(",\"map_ver\":").Append(AIBaseAreaMap.MapVer).Append(",\"n\":").Append(a.n)
          .Append(",\"can_judge\":").Append(can ? "true" : "false").Append(",\"can_judge_why\":").Append(ExpJson.S(canWhy))
          .Append(",\"needs_wider\":").Append(wider ? "true" : "false").Append(",\"needs_wider_why\":").Append(ExpJson.S(widerWhy)).Append(",\"zones\":[");
        var named = AIBaseAreaMap.Named(m);
        for (int i = 0; i < named.Count; i++)
        {
            var z = named[i];
            sb.Append(i > 0 ? "," : "").Append("{\"id\":").Append(ExpJson.S(z.id)).Append(",\"area\":").Append(z.Area).Append(",\"human\":").Append(z.Human ? "true" : "false")
              .Append(",\"wide\":").Append(z.Wide ? "true" : "false").Append(",\"edge\":").Append(z.edge ? "true" : "false").Append('}');
        }
        sb.Append("]}\n");
        File.WriteAllText(Path.Combine(outDir, "meta.json"), sb.ToString(), new UTF8Encoding(false));
        Console.WriteLine($"BASEAREA PREP OK: {outDir} ({named.Count} zones, map {AIBaseAreaMap.MapHash(a)}, prompt rev {AIBaseAreaMap.PromptRev})");
        return 0;
    }

    sealed class Metrics { public double zoneRecall = double.NaN, zonePrecision = double.NaN, edgeRecall = double.NaN, iou = double.NaN; public int falseTiles = -1; }

    static Metrics Measure(AreaMap m, AreaRange chosen, HashSet<int> truthZones, AreaRange truth)
    {
        var x = new Metrics();
        if (chosen == null || truth == null) return x;
        var cz = new HashSet<int>(); foreach (var id in chosen.Zones) if (m.ById.TryGetValue(id, out var z)) cz.Add(z.index);
        int hit = cz.Count(truthZones.Contains);
        x.zoneRecall = truthZones.Count == 0 ? double.NaN : (double)hit / truthZones.Count;
        x.zonePrecision = cz.Count == 0 ? double.NaN : (double)hit / cz.Count;
        x.falseTiles = 0; foreach (int zi in cz) if (!truthZones.Contains(zi)) x.falseTiles += m.Zones[zi].Area;
        var ce = new HashSet<(int, int)>(chosen.Edge);
        x.edgeRecall = truth.Edge.Count == 0 ? double.NaN : (double)truth.Edge.Count(ce.Contains) / truth.Edge.Count;
        int inter = chosen.Inside.Count(truth.Inside.Contains), union = chosen.Inside.Count + truth.Inside.Count - inter;
        x.iou = union == 0 ? double.NaN : (double)inter / union;
        return x;
    }
    static string MetricsJson(Metrics x) => $"{{\"zone_recall\":{F(x.zoneRecall)},\"zone_precision\":{F(x.zonePrecision)},\"false_tiles\":{(x.falseTiles < 0 ? "null" : x.falseTiles.ToString(CultureInfo.InvariantCulture))},\"edge_recall\":{F(x.edgeRecall)},\"iou\":{F(x.iou)}}}";
    static string Arr(IEnumerable<string> l) => ExpJson.Arr(l);

    public static int Score(string inputFile, string answersFile, string truthFile, string outFile)
    {
        var a = ReadInput(inputFile);
        // 가상 벽 검수 중요 4 (HEAD 결정): the answers' map as their prompt was made — meta.json beside out.json (Prep writes map_ver;
        // a meta without it: 1, a prompt of before the gaps); the truth's map by its own map_ver (absent: 1 — every truth file of before)
        int ansVer = MetaMapVer(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outFile)) ?? ".", "meta.json"));
        var m = AIBaseAreaMap.Build(a, AIBaseAreaMap.GapsFor(ansVer));
        string hash = AIBaseAreaMap.MapHash(a);
        // the truth: ids and marked tiles → zones
        HashSet<int> truthZones = null; AreaRange truth = null; var notZones = new HashSet<int>(); string truthNote = "";
        if (truthFile != "-" && File.Exists(truthFile))
        {
            var t = ExpJson.Parse(File.ReadAllText(truthFile, Encoding.UTF8)) as Dictionary<string, object>;
            if (t == null) throw new InvalidDataException($"{truthFile}: not JSON");
            int truthVer = t.TryGetValue("map_ver", out var tvv) && tvv is double tvd ? (int)tvd : 1;
            var tm = truthVer == ansVer ? m : AIBaseAreaMap.Build(a, AIBaseAreaMap.GapsFor(truthVer));   // the truth's ids name its own map's zones
            string th = ExpJson.GetS(t, "map_hash");
            if (th != "" && th != hash) truthNote = $"truth map_hash {th} ≠ map {hash} (ids may not match)";
            var tz = new HashSet<int>(); var notT = new HashSet<int>();
            foreach (var id in ExpJson.GetSA(t, "base")) if (tm.ById.TryGetValue(id, out var z)) tz.Add(z.index); else truthNote += $" unknown truth id {id};";
            if (t.TryGetValue("tiles", out var tv) && tv is List<object> tl)
                foreach (var p in tl) if (p is List<object> xy && xy.Count == 2 && xy[0] is double px && xy[1] is double py) { var z = tm.ZoneAt((int)px, (int)py); if (z != null) tz.Add(z.index); else truthNote += $" tile ({px},{py}) in no zone;"; }
            foreach (var id in ExpJson.GetSA(t, "not")) if (tm.ById.TryGetValue(id, out var z)) notT.Add(z.index);
            var ids = new List<string>(); foreach (int zi in tz) ids.Add(tm.Zones[zi].id);
            truth = AIBaseAreaRules.Range(tm, ids.Where(i => i != "*"), "truth");
            foreach (int zi in tz) if (tm.Zones[zi].id == "*") foreach (var tt in tm.Zones[zi].tiles) truth.Inside.Add(tt);
            if (tm == m) { truthZones = tz; notZones = notT; }
            else
            {
                // the two maps' zones differ: the truth's tiles name the answers' map's zones (a zone more than half inside them)
                truthNote += $" truth on map_ver {truthVer}, answers on map_ver {ansVer}: truth zones taken by its tiles;";
                truthZones = ZonesByTiles(m, truth.Inside);
                var notTiles = new HashSet<(int x, int y)>(); foreach (int zi in notT) foreach (var tt in tm.Zones[zi].tiles) notTiles.Add(tt);
                notZones = ZonesByTiles(m, notTiles);
            }
        }
        var sb = new StringBuilder();
        sb.Append("{\"map_hash\":").Append(ExpJson.S(hash)).Append(",\"prompt_rev\":").Append(AIBaseAreaMap.PromptRev).Append(",\"map_ver\":").Append(ansVer).Append(",\"truth\":");
        if (truthZones == null) sb.Append("null");
        else sb.Append("{\"zones\":").Append(Arr(truthZones.Select(z => m.Zones[z].id))).Append(",\"inside\":").Append(truth.Inside.Count).Append(",\"edge\":").Append(truth.Edge.Count).Append(",\"note\":").Append(ExpJson.S(truthNote.Trim())).Append('}');
        var fb = BaseAreaV2Tests.OldFallback(m, out string fbWhy);
        sb.Append(",\"fallback\":{\"zones\":").Append(fb == null ? "null" : Arr(fb.Zones)).Append(",\"why\":").Append(ExpJson.S(fbWhy)).Append(",\"metrics\":").Append(MetricsJson(Measure(m, fb, truthZones ?? new HashSet<int>(), truth))).Append('}');
        sb.Append(",\"answers\":[");
        var per = new Dictionary<string, List<(bool called, bool usable, Metrics x, double ms, string choice, bool notHit)>>();
        int n = 0;
        foreach (var line in File.Exists(answersFile) ? File.ReadAllLines(answersFile, Encoding.UTF8) : new string[0])
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var d = ExpJson.Parse(line) as Dictionary<string, object>;
            if (d == null) continue;
            string member = ExpJson.GetS(d, "member"), raw = ExpJson.GetS(d, "raw"), callError = ExpJson.GetS(d, "error");
            int status = ExpJson.GetI(d, "status"); double ms = ExpJson.GetD(d, "ms", double.NaN);
            // 검수 S3 반영 낮음 3: an answer came back = 200 and no call error (the bridge's "parse" is only its own reading, raw is
            // there); a call error (timeout, interrupted, too_long, …) is a failed call even with some text left; a late answer too
            bool late = d.TryGetValue("late", out var lv) && lv is bool lb && lb;
            bool called = status == 200 && (callError == "" || callError == "parse") && !late;
            AreaVerdict v = called ? AIBaseAreaRules.Check(m, raw) : null;
            var next = called ? AIBaseAreaRules.Decide(v, 1, false).ToString() : late ? "Late" : "CallFailed";
            AreaRange r = v != null && v.Ok ? AIBaseAreaRules.Range(m, v.Base) : null;
            var x = Measure(m, r, truthZones ?? new HashSet<int>(), truth);
            bool notHit = r != null && r.Zones.Any(id => m.ById.TryGetValue(id, out var z) && notZones.Contains(z.index));
            string choice = r == null ? "" : string.Join(",", r.Zones.OrderBy(s => AIBaseAreaMap.Ids.IndexOf(s[0])));
            if (!per.TryGetValue(member, out var pl)) per[member] = pl = new List<(bool, bool, Metrics, double, string, bool)>();
            pl.Add((called, v != null && v.Ok, x, ms, choice, notHit));
            sb.Append(n++ > 0 ? ",\n" : "\n").Append("{\"case\":").Append(ExpJson.S(ExpJson.GetS(d, "case"))).Append(",\"member\":").Append(ExpJson.S(member)).Append(",\"rep\":").Append(ExpJson.GetI(d, "rep"))
              .Append(",\"status\":").Append(status).Append(",\"call_error\":").Append(ExpJson.S(callError)).Append(",\"ms\":").Append(F(ms))
              .Append(",\"json_ok\":").Append(v == null ? "null" : JsonOk(v) ? "true" : "false")
              .Append(",\"ok\":").Append(v != null && v.Ok ? "true" : "false").Append(",\"error\":").Append(ExpJson.S(v?.Error ?? callError)).Append(",\"next\":").Append(ExpJson.S(next))
              .Append(",\"chosen\":").Append(r == null ? "null" : Arr(r.Zones)).Append(",\"unsure\":").Append(v == null ? "[]" : Arr(v.Unsure)).Append(",\"warnings\":").Append(v == null ? "[]" : Arr(v.Warnings))
              .Append(",\"not_hit\":").Append(notHit ? "true" : "false").Append(",\"metrics\":").Append(MetricsJson(x)).Append('}');
        }
        sb.Append("\n],\"members\":{");
        int k = 0;
        foreach (var kv in per)
        {
            var l = kv.Value; var calls = l.Where(e => e.called).ToList(); var used = l.Where(e => e.usable).ToList();
            double Mean(Func<Metrics, double> f) { var vs = used.Select(e => f(e.x)).Where(q => !double.IsNaN(q)).ToList(); return vs.Count == 0 ? double.NaN : vs.Average(); }
            string mode = used.GroupBy(e => e.choice).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key).FirstOrDefault();
            double agree = used.Count == 0 ? double.NaN : (double)used.Count(e => e.choice == mode) / used.Count;
            var mss = l.Select(e => e.ms).Where(q => !double.IsNaN(q)).ToList();
            sb.Append(k++ > 0 ? "," : "").Append(ExpJson.S(kv.Key)).Append(":{\"n\":").Append(l.Count).Append(",\"call_failed\":").Append(l.Count - calls.Count)
              .Append(",\"bad\":").Append(calls.Count - used.Count).Append(",\"bad_rate\":").Append(F(calls.Count == 0 ? double.NaN : (double)(calls.Count - used.Count) / calls.Count))
              .Append(",\"zone_recall\":").Append(F(Mean(q => q.zoneRecall))).Append(",\"zone_precision\":").Append(F(Mean(q => q.zonePrecision)))
              .Append(",\"false_tiles\":").Append(F(Mean(q => q.falseTiles < 0 ? double.NaN : q.falseTiles))).Append(",\"edge_recall\":").Append(F(Mean(q => q.edgeRecall)))
              .Append(",\"iou\":").Append(F(Mean(q => q.iou))).Append(",\"not_hit\":").Append(used.Count(e => e.notHit)).Append(",\"ms_mean\":").Append(F(mss.Count == 0 ? double.NaN : mss.Average()))
              .Append(",\"agree\":").Append(F(agree)).Append(",\"mode\":").Append(ExpJson.S(mode ?? "")).Append('}');
        }
        sb.Append("}}\n");
        File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(false));
        Console.WriteLine($"BASEAREA SCORE OK: {outFile} ({n} answers, {per.Count} members{(truthZones == null ? ", no truth" : "")}{(truthNote != "" ? "; " + truthNote.Trim() : "")})");
        return 0;
    }

    // 기지범위 v2 (design-v2.md 7-2): the judge run's cases made from a saved area-input — a window of radius r cut round its base point
    // (the tiles past the source window '?'; the objects with a tile in it, the scenes near it, the tilesets and rails in it), and the
    // tiles past a list of Start circles masked as the game's read does (AIBaseAreaScan.MaskUnloaded). circles.json: [[x, y, start], …]
    //   --base-area-crop <in.json> <r> <out.json>   ·   --base-area-mask <in.json> <circles.json> <out.json>
    public static int Crop(string inFile, int r, string outFile)
    {
        var a = ReadInput(inFile);
        var c = AreaInput.Blank(a.world, a.baseX, a.baseY, r, '?');
        c.baseId = a.baseId; c.source = a.source; c.unix = a.unix; c.hasCore = a.hasCore; c.coreX = a.coreX; c.coreY = a.coreY; c.hasHost = a.hasHost; c.hostX = a.hostX; c.hostY = a.hostY;
        int q = 0;
        for (int y = c.loY; y < c.loY + c.n; y++) for (int x = c.loX; x < c.loX + c.n; x++) { char ch = a.In(x, y) ? a.At(x, y) : '?'; c.Set(x, y, ch); if (ch == '?') q++; }
        foreach (var kv in a.tilesets) { var p2 = kv.Key.Split(','); if (p2.Length == 2 && int.TryParse(p2[0], out int tx) && int.TryParse(p2[1], out int ty) && c.In(tx, ty)) c.tilesets[kv.Key] = kv.Value; }
        foreach (var o in a.objects) if (o.tiles.Exists(t => c.In(t.x, t.y))) c.objects.Add(o);
        foreach (var sc in a.scenes) if (Math.Abs(sc.x - c.baseX) <= r + AIBaseAreaMap.SceneNear && Math.Abs(sc.y - c.baseY) <= r + AIBaseAreaMap.SceneNear) c.scenes.Add(sc);
        foreach (var t in a.rails) if (c.In(t.x, t.y)) c.rails.Add(t);
        foreach (var t in a.placedWalls) if (c.In(t.x, t.y)) c.placedWalls.Add(t);   // 가상 벽 검수 중요 1
        c.unloaded = q;
        File.WriteAllText(outFile, AreaInput.Write(c), new UTF8Encoding(false));
        Console.WriteLine($"BASEAREA CROP OK: r={r} ({c.n}x{c.n}) objects {c.objects.Count}, unloaded {q} → {outFile}");
        return 0;
    }
    public static int Mask(string inFile, string circlesFile, string outFile)
    {
        var a = ReadInput(inFile);
        var cs = new List<LoadCircle>();
        if (ExpJson.Parse(File.ReadAllText(circlesFile, Encoding.UTF8)) is List<object> l)
            foreach (var e in l) if (e is List<object> v && v.Count >= 3 && v[0] is double x && v[1] is double y && v[2] is double st) cs.Add(new LoadCircle((int)x, (int)y, (float)st, (float)st, (float)st));
        int before = a.objects.Count, n = AIBaseAreaScan.MaskUnloaded(a, cs);
        File.WriteAllText(outFile, AreaInput.Write(a), new UTF8Encoding(false));
        Console.WriteLine($"BASEAREA MASK OK: {cs.Count} circle(s), {n} tile(s) masked, objects {before} → {a.objects.Count} → {outFile}");
        return 0;
    }
}
