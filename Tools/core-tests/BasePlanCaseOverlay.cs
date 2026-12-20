// Shared case.json reader for BasePlanTool and VisionSim. The wall data and damage are offline estimates.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

internal static class BasePlanCaseOverlay
{
    public const string FarmRoomMarks = ".dg";

    static BaseDigFacts Facts() => new BaseDigFacts { Ledger = new AIPlacedWalls(), MadeTileset = ts => false, WallData = ts => ((int, int)?)(50, 0), Explosive = ts => false, BestDamage = 25 };

    public static List<(int x1, int y1, int x2, int y2)> Rects(object o)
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

    public static BasePlanInput ReadInput(string dir, Dictionary<string, object> j)
    {
        string areaFile = Path.GetFullPath(Path.Combine(dir, ExpJson.GetS(j, "area") is string af && af != "" ? af : "area-input.json"));
        string text = File.ReadAllText(areaFile, Encoding.UTF8);
        if (!AreaInput.TryRead(text, out var a, out string why)) throw new InvalidDataException($"{areaFile}: not area-input v1 ({why})");
        var input = new BasePlanInput { Area = a, Members = ExpJson.GetI(j, "members", 3), Signal = ExpJson.GetS(j, "signal") };
        input.DigFacts = ExpJson.GetS(j, "dig_facts") == "none" ? null : Facts();
        if (j.TryGetValue("ledger", out var lv) && lv is List<object> ll && input.DigFacts != null)
            foreach (var p in ll.OfType<List<object>>()) if (p.Count == 2) input.DigFacts.Ledger.Note((int)(double)p[0], (int)(double)p[1], "WallDirtBlock", "Gemini", 1, new[] { (a.baseX, a.baseY) });
        var dump = ExpJson.GetO(ExpJson.Parse(text) as Dictionary<string, object>, "dump");
        input.CraftableCatalog = ExpJson.GetI(j, "craftable_catalog", dump != null ? ExpJson.GetI(dump, "craftable_catalog", -1) : 543);
        var range = ExpJson.GetO(j, "range");
        if (range != null)
        {
            input.Range = new HashSet<(int x, int y)>();
            var zones = ExpJson.GetSA(range, "zones");
            if (zones.Count > 0) foreach (var t in AIBaseAreaRules.Range(AIBaseAreaMap.Build(a, ExpJson.GetI(range, "map_ver", 1)), zones).Inside) input.Range.Add(t);   // 가상 벽 검수 중요 4: the zones name the map of the range's map_ver (absent 1, no gaps — the cases of before)
            foreach (var r in Rects(range.TryGetValue("rects", out var rr) ? rr : null))
                for (int x = r.x1; x <= r.x2; x++) for (int y = r.y1; y <= r.y2; y++) input.Range.Add((x, y));
        }
        if (j.TryGetValue("to_place", out var tp) && tp is List<object> tl)
            foreach (var p in tl.OfType<List<object>>()) if (p.Count == 3 && p[0] is string s) input.ToPlace.Add((s, (int)(double)p[1], (int)(double)p[2]));
        input.FarmLines.AddRange(ExpJson.GetSA(j, "farm_lines"));
        input.HostNotes.AddRange(ExpJson.GetSA(j, "notes"));
        var prev = ExpJson.GetO(j, "previous");
        if (prev != null)
        {
            input.Previous = new BasePlanRecord();
            if (prev.TryGetValue("zones", out var pz) && pz is List<object> pzl)
                foreach (var z in pzl.OfType<Dictionary<string, object>>())
                {
                    var bz = new BasePlanZone { Id = ExpJson.GetS(z, "id"), Kind = ExpJson.GetS(z, "kind") };
                    bz.Rects.AddRange(Rects(z.TryGetValue("rects", out var zr) ? zr : null));
                    input.Previous.Zones.Add(bz);
                }
            ReadPrevRows(prev.TryGetValue("rows", out var pr) ? pr : null, input.Previous.Rows);
            ReadPrevSlots(prev.TryGetValue("slots", out var ps) ? ps : null, input.Previous.Slots);
        }
        if (j.TryGetValue("previous_rows", out var prows))
        {
            if (input.Previous == null) input.Previous = new BasePlanRecord();
            ReadPrevRows(prows, input.Previous.Rows);
        }
        if (j.TryGetValue("previous_slots", out var pslots))
        {
            if (input.Previous == null) input.Previous = new BasePlanRecord();
            ReadPrevSlots(pslots, input.Previous.Slots);
        }
        input.PreviousIssues.AddRange(ExpJson.GetSA(j, "previous_issues"));
        // ②단계 N4: "near" · "move" (the two switches, both off when absent: as ①), "now", "ledger_objects" [[x,y,item,by,origin,unix,moved]],
        // "inner" [[x,y,items]] (a chest's inside read), "asked_objects" [[x,y,item]]; a workbench's chest group 블록 (Q3-1, the game reads the recipe)
        input.Move = j.TryGetValue("move", out var mvv) && mvv is bool mvb && mvb;   // 3판: "near" is gone (the near fill removed)
        if (j.TryGetValue("full_moves", out var fmv) && fmv is bool fmb2 && fmb2) { input.MaxMoveObjects = 40; input.OfflineAllMoves = true; }
        // 3판 2.3 · 3.1-2: the main base's own judgement unless "for_main_base": false; a case with a "situation" (the vision sim's
        // redesign cases) or "redesign": true is the host's '설계 다시'
        input.ForMainBase = !(j.TryGetValue("for_main_base", out var fmb) && fmb is bool fmbb && !fmbb);
        input.Redesign = j.ContainsKey("situation") || j.TryGetValue("redesign", out var rdv) && rdv is bool rdb && rdb;
        input.FirstDesign = j.TryGetValue("first_design", out var fdv) && fdv is bool fdb
            ? fdb
            : (!NeedDigs(j) && !input.Redesign && AIBasePlanFlow.FirstDesign(input));
        input.Now = j.TryGetValue("now", out var nw) && nw is double nwd ? (long)nwd : 1794800000;
        if (input.Move)
        {
            input.Ledger = new AIPlacedObjects();
            if (j.TryGetValue("ledger_objects", out var lo) && lo is List<object> lol)
                foreach (var p in lol.OfType<List<object>>()) if (p.Count == 7) input.Ledger.Note((int)(double)p[0], (int)(double)p[1], (string)p[2], (string)p[3], (string)p[4], (long)(double)p[5], (long)(double)p[6], new[] { (a.baseX, a.baseY) });
        }
        if (j.TryGetValue("inner", out var iv) && iv is List<object> il)
            foreach (var p in il.OfType<List<object>>()) if (p.Count == 3) input.ObjFacts[((int)(double)p[0], (int)(double)p[1])] = new PlanObjectFact { InnerKnown = true, Inner = (int)(double)p[2] };
        if (j.TryGetValue("asked_objects", out var ao) && ao is List<object> aol)
        {
            if (input.Previous == null) input.Previous = new BasePlanRecord();
            foreach (var p in aol.OfType<List<object>>()) if (p.Count == 3) input.Previous.AskedObjects.Add(new AskedObject { X = (int)(double)p[0], Y = (int)(double)p[1], Item = (string)p[2], Answer = AskedObject.No, Unix = input.Now - 100 });
        }
        ReadRichCaseFields(j, input);
        Apply(j, input);
        return input;
    }

    public static bool NeedDigs(Dictionary<string, object> j) =>
        j.TryGetValue("need_digs", out var value) && value is bool required && required;

    public static bool FarmTotalKnown(Dictionary<string, object> j) =>
        j.TryGetValue("farm_total", out var total) && AIBasePlanSet.Num(total, out int n) && n >= 0;

    public static string RoomMarks(Dictionary<string, object> j)
    {
        string marks = ExpJson.GetS(j, "farm_room_ok");
        return marks.Length == 0 ? FarmRoomMarks : marks;
    }

    public static BasePlanAsk AskOf(BasePlanGrid g, Dictionary<string, object> j, int asked)
    {
        var sizes = new Dictionary<string, (int w, int h)>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in g.In.ToPlace) sizes[p.item] = (p.w, p.h);
        var sz = ExpJson.GetO(j, "sizes");
        if (sz != null) foreach (var kv in sz) if (kv.Value is List<object> wh && wh.Count == 2) sizes[kv.Key] = ((int)(double)wh[0], (int)(double)wh[1]);
        foreach (var o in g.A.objects) if ((o.kind == "station" || o.kind == "chest" || o.kind == "pot") && !sizes.ContainsKey(o.id) && o.tiles.Count > 0) { var b = AIBasePlanMap.Box(o.tiles); sizes[o.id] = (b.x1 - b.x0 + 1, b.y1 - b.y0 + 1); }
        string marks = RoomMarks(j);
        return new BasePlanAsk
        {
            Asked = asked,
            FarmTotal = ExpJson.GetI(j, "farm_total", 0),
            SizeOf = item => sizes.TryGetValue(item ?? "", out var s) ? s : ((int, int)?)null,
            FarmRoomOk = (x, y) => marks.IndexOf(g.At(x, y)) >= 0,
        };
    }

    static IEnumerable<(int x, int y)> Coordinates(Dictionary<string, object> j, string key)
    {
        if (!j.TryGetValue(key, out var raw)) yield break;
        if (!(raw is List<object> entries))
            throw new InvalidDataException($"case.json 비교 불가 — {key}는 [x,y] 좌표 목록이어야 합니다.");
        for (int i = 0; i < entries.Count; i++)
        {
            if (!(entries[i] is List<object> p) || p.Count != 2 || !AIBasePlanSet.Num(p[0], out int x) || !AIBasePlanSet.Num(p[1], out int y))
                throw new InvalidDataException($"case.json 비교 불가 — {key}[{i}]에 정수 좌표 [x,y]가 필요합니다.");
            yield return (x, y);
        }
    }

    internal static void Apply(Dictionary<string, object> j, BasePlanInput input)
    {
        input.Dug.UnionWith(Coordinates(j, "dug_tiles"));
        if (!j.ContainsKey("crop_tiles")) return;
        var windows = AIBasePlanMap.WindowBoxes(input);
        var crops = AIBasePlanFacts.CropTiles(input.Area);
        foreach (var t in Coordinates(j, "crop_tiles").Distinct())
        {
            if (!windows.Exists(r => BasePlanGrid.InRect(r, t.x, t.y)))
                throw new InvalidDataException($"case.json 비교 불가 — crop_tiles [{t.x},{t.y}]가 설계 창 밖입니다.");
            if (!crops.Contains(t))
                throw new InvalidDataException($"case.json 비교 불가 — crop_tiles [{t.x},{t.y}]와 일치하는 식물 기록과 O 칸이 필요합니다.");
            if (!input.Tiles.TryGetValue(t, out var tile) || tile == null) input.Tiles[t] = tile = new PlanTile();
            tile.Crop = true;
            tile.Tilled = true;
        }
    }

    static PowerRole ParsePowerRole(string s)
    {
        switch ((s ?? "").Trim().ToLowerInvariant())
        {
            case "source": return PowerRole.Source;
            case "consumer": return PowerRole.Consumer;
            case "none": return PowerRole.None;
            default: return PowerRole.Unknown;
        }
    }

    static void ReadPrevRows(object raw, List<BasePlanRow> target)
    {
        if (!(raw is List<object> rl)) return;
        foreach (var o in rl.OfType<Dictionary<string, object>>())
        {
            if (!(o.TryGetValue("from", out var fv) && fv is List<object> fl && fl.Count == 2
                  && o.TryGetValue("to", out var tv) && tv is List<object> tl && tl.Count == 2)) continue;
            string front = ExpJson.GetS(o, "front");
            target.Add(new BasePlanRow
            {
                Zone = ExpJson.GetS(o, "zone"),
                Kind = ExpJson.GetS(o, "kind"),
                X0 = (int)(double)fl[0], Y0 = (int)(double)fl[1],
                X1 = (int)(double)tl[0], Y1 = (int)(double)tl[1],
                Front = front.Length > 0 ? front[0] : 'S',
            });
        }
    }

    static void ReadPrevSlots(object raw, List<BasePlanSlot> target)
    {
        if (!(raw is List<object> sl)) return;
        foreach (var o in sl.OfType<Dictionary<string, object>>())
        {
            target.Add(new BasePlanSlot
            {
                Id = ExpJson.GetS(o, "id"),
                Zone = ExpJson.GetS(o, "zone"),
                Item = ExpJson.GetS(o, "item"),
                Use = ExpJson.GetS(o, "use"),
                State = ExpJson.GetS(o, "state") is string st && st != "" ? st : BasePlanSlot.Free,
                By = ExpJson.GetS(o, "by") is string by && by != "" ? by : "llm",
                X = ExpJson.GetI(o, "x"), Y = ExpJson.GetI(o, "y"),
                W = ExpJson.GetI(o, "w", 1), H = ExpJson.GetI(o, "h", 1),
            });
        }
    }

    static void ReadRichCaseFields(Dictionary<string, object> j, BasePlanInput input)
    {
        if (j == null || input == null) return;
        if (j.TryGetValue("power_roles", out var prv) && prv is Dictionary<string, object> prd)
            foreach (var kv in prd) if (kv.Value is string rs) input.PowerRoles[kv.Key] = ParsePowerRole(rs);
        if (j.TryGetValue("wires", out var wv) && wv is List<object> wl)
            foreach (var p in wl.OfType<List<object>>()) if (p.Count == 2) input.Wires.Add(((int)(double)p[0], (int)(double)p[1]));
        if (j.TryGetValue("ancient_wires", out var awv) && awv is List<object> awl)
            foreach (var p in awl.OfType<List<object>>()) if (p.Count == 2) input.AncientWires.Add(((int)(double)p[0], (int)(double)p[1]));
        if (j.TryGetValue("walkable_power", out var wpv) && wpv is List<object> wpl)
            foreach (var p in wpl.OfType<List<object>>()) if (p.Count == 2) input.WalkablePowerTiles.Add(((int)(double)p[0], (int)(double)p[1]));
        if (j.TryGetValue("chest_contents", out var ccv) && ccv is List<object> ccl)
        {
            foreach (var o in ccl.OfType<Dictionary<string, object>>())
            {
                var cs = new ChestStockFact
                {
                    X = ExpJson.GetI(o, "x"), Y = ExpJson.GetI(o, "y"),
                    Total = ExpJson.GetI(o, "total"), AgeSec = ExpJson.GetI(o, "age_sec"),
                    Group = ExpJson.GetS(o, "group"), Label = ExpJson.GetS(o, "label"),
                    Opened = !(o.TryGetValue("opened", out var ov) && ov is bool ob && !ob),
                    EmptyMovable60s = o.TryGetValue("empty_movable_60s", out var emv) && emv is bool emb && emb,
                };
                if (o.TryGetValue("items", out var itv) && itv is Dictionary<string, object> itd)
                {
                    int sum = 0;
                    var bag = new List<(string item, int count)>();
                    foreach (var kv in itd)
                        if (kv.Value is double d && d > 0)
                        { int cnt = (int)d; cs.Items[kv.Key] = cnt; sum += cnt; bag.Add((kv.Key, cnt)); }
                    if (cs.Total <= 0) cs.Total = sum;
                    bag.Sort((p, q) => q.count != p.count ? q.count.CompareTo(p.count) : string.CompareOrdinal(p.item, q.item));
                    for (int i = 0; i < bag.Count && i < 6; i++) cs.TopItems.Add(bag[i]);
                    if (string.IsNullOrEmpty(cs.Group) && bag.Count > 0) cs.Group = AIBasePlanGroups.Majority(bag) ?? "";
                }
                input.ChestStocks.Add(cs);
                if (cs.EmptyMovable60s && !input.ObjFacts.ContainsKey((cs.X, cs.Y)))
                    input.ObjFacts[(cs.X, cs.Y)] = new PlanObjectFact { InnerKnown = true, Inner = 0 };
            }
        }
        if (j.TryGetValue("automation_facts", out var afv) && afv is List<object> afl)
        {
            foreach (var o in afl.OfType<Dictionary<string, object>>())
            {
                input.Devices.Add(new DeviceFact
                {
                    X = ExpJson.GetI(o, "x"), Y = ExpJson.GetI(o, "y"),
                    Id = ExpJson.GetS(o, "id"),
                    Category = ExpJson.GetS(o, "category") is string cat && cat != "" ? cat : "automation",
                    Detail = ExpJson.GetS(o, "detail"),
                    PowerRole = o.ContainsKey("power_role") ? ParsePowerRole(ExpJson.GetS(o, "power_role")) : AIFacilityRules.PowerRoleByName(ExpJson.GetS(o, "id")),
                    WalkablePower = o.TryGetValue("walkable_power", out var wpb) && wpb is bool wb && wb,
                    Active = !(o.TryGetValue("active", out var av) && av is bool ab && !ab),
                });
            }
        }
    }
}
