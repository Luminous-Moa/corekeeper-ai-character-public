using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// mapwhy (work/2026-11/2026-11-25-막힘까닭-설계/design.md 6-1; 사용자 결정 Q1·Q2 (나), Q3~Q6 as recommended): Core/AIMapWhy.cs — why a tile of the
// walk map was last seen blocked: the reasons (Classify), the file letters, the file's "why" read back (old and cut files: Unknown), the saved
// string, the look's rule (Note), what opens out of view (OpensStale), the size; and the wiring (AITravel keeps and saves the reasons with or
// without the switch, the planner reads them with mapwhy on only, the switch on by default since W5, 2026-11-26). The real plans: merge-search crossfill C11.
public static class MapWhyTests
{
    static string S(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static readonly byte[] Blocked = { AIMapWhy.Object, AIMapWhy.Critter, AIMapWhy.Wall, AIMapWhy.Root, AIMapWhy.Lava, AIMapWhy.Water, AIMapWhy.Pit, AIMapWhy.Other };

    public static void Run()
    {
        // MW1 the reasons, in the design's order (1-2): walk, an object before the layers, critters, wall, big root, lava, water, pit, another layer
        Program.Check(AIMapWhy.Classify(true, true, false, true, true, true, 0, true) == AIMapWhy.Walk
            && AIMapWhy.Classify(false, true, false, false, false, true, 0, false) == AIMapWhy.Object        // an object over water: Object (the shut side)
            && AIMapWhy.Classify(false, true, true, false, false, false, 0, false) == AIMapWhy.Critter
            && AIMapWhy.Classify(false, true, true, true, false, false, 0, false) == AIMapWhy.Critter        // critters first, as objects
            && AIMapWhy.Classify(false, false, false, true, false, true, 0, false) == AIMapWhy.Wall          // a wall over water: Wall
            && AIMapWhy.Classify(false, false, false, false, true, true, 0, false) == AIMapWhy.Root
            && AIMapWhy.Classify(false, false, false, false, false, true, 3, false) == AIMapWhy.Lava
            && AIMapWhy.Classify(false, false, false, false, false, true, 1, false) == AIMapWhy.Water
            && AIMapWhy.Classify(false, false, false, false, false, false, 0, true) == AIMapWhy.Pit
            && AIMapWhy.Classify(false, false, false, false, false, false, 0, false) == AIMapWhy.Other
            && AIMapWhy.LavaTileset == AIFillCross.LavaTileset,
            "MW1. the reason of a blocked tile: an object first (critters only: Critter), then the planner's order — wall, big root, lava (water of tileset 3), water, pit, another layer; walkable: Walk");

        // MW2 the letters
        bool round = true, plain = true;
        for (byte k = 0; k <= AIMapWhy.Walk; k++)
        {
            char c = AIMapWhy.Letter(k);
            if (AIMapWhy.Code(c) != k) round = false;
            if (c == '"' || c == '\\' || c < ' ' || c > '~') plain = false;
        }
        Program.Check(round && plain && AIMapWhy.Code('Z') == AIMapWhy.Unknown && AIMapWhy.Code('w') == AIMapWhy.Unknown && AIMapWhy.Letter(200) == '?'
            && AIMapWhy.Letter(AIMapWhy.Water) == 'W' && AIMapWhy.Letter(AIMapWhy.Object) == 'O' && AIMapWhy.Letter(AIMapWhy.Unknown) == '?' && AIMapWhy.Letter(AIMapWhy.Walk) == '.',
            "MW2. every code → letter → code the same; a letter not known (and a code past the table) is Unknown / '?'; no letter JSON escapes");

        // MW3 the file's "why" read back
        var walk = new[] { true, false, false, false, true };
        Program.Check(AIMapWhy.WhyAt(null, walk, 1) == AIMapWhy.Unknown && AIMapWhy.WhyAt("", walk, 2) == AIMapWhy.Unknown,
            "MW3a. an old file (no \"why\": null, or the default \"\"): every blocked tile Unknown — as before");
        Program.Check(AIMapWhy.WhyAt(".XW", walk, 1) == AIMapWhy.Unknown && AIMapWhy.WhyAt(".XWOP.", walk, 1) == AIMapWhy.Unknown,
            "MW3b. a \"why\" of another length (a cut file): every tile Unknown");
        Program.Check(AIMapWhy.WhyAt("WXW?W", walk, 0) == AIMapWhy.Unknown && AIMapWhy.WhyAt("WXW?W", walk, 4) == AIMapWhy.Unknown
            && AIMapWhy.WhyAt(".X.Z.", walk, 2) == AIMapWhy.Unknown && AIMapWhy.WhyAt(".X?Z.", walk, 2) == AIMapWhy.Unknown && AIMapWhy.WhyAt(".X?Z.", walk, 3) == AIMapWhy.Unknown,
            "MW3c. a walkable tile has no reason whatever its letter; a blocked tile's '.', '?' or unknown letter is Unknown");
        Program.Check(AIMapWhy.WhyAt(".XW?.", walk, 1) == AIMapWhy.Wall && AIMapWhy.WhyAt(".XW?.", walk, 2) == AIMapWhy.Water && AIMapWhy.WhyAt(".XWC.", walk, 3) == AIMapWhy.Critter
            && AIMapWhy.WhyAt(".XW?.", walk, 9) == AIMapWhy.Unknown && AIMapWhy.WhyAt(".XW?.", null, 1) == AIMapWhy.Unknown,
            "MW3d. a \"why\" of the walk's length: each blocked tile its letter's reason (out of range / no walk: Unknown)");

        // MW4 the saved string (SaveImpl's loop) and back (Fill's loop)
        var map = new Dictionary<(int, int), bool> { [(0, 0)] = true, [(1, 0)] = false, [(2, 0)] = false, [(3, 0)] = false, [(4, 0)] = true, [(5, 0)] = false };
        var why = new Dictionary<(int, int), byte> { [(1, 0)] = AIMapWhy.Water, [(2, 0)] = AIMapWhy.Object, [(5, 0)] = AIMapWhy.Root };
        var order = new List<(int, int)>(); var wv = new List<bool>(); var sb = new StringBuilder();
        foreach (var kv in map) { order.Add(kv.Key); wv.Add(kv.Value); sb.Append(AIMapWhy.WriteChar(kv.Value, kv.Value || !why.TryGetValue(kv.Key, out byte k) ? AIMapWhy.Unknown : k)); }
        string text = sb.ToString();
        var back = new Dictionary<(int, int), byte>(); var wa = wv.ToArray();
        for (int i = 0; i < wa.Length; i++) AIMapWhy.Note(back, order[i], wa[i], AIMapWhy.WhyAt(text, wa, i));
        bool same = back.Count == why.Count; foreach (var kv in why) if (!back.TryGetValue(kv.Key, out byte b) || b != kv.Value) same = false;
        Program.Check(text == ".WO?.R" && same && AIMapWhy.WriteChar(false, AIMapWhy.Walk) == '?' && AIMapWhy.WriteChar(true, AIMapWhy.Water) == '.',
            $"MW4. the saved \"why\" ('{text}'): '.' walkable, the reason's letter, '?' a blocked tile with none, in the map's order (= xy / walk); read back: the same reasons");

        // MW5 the look's rule (3-1): the last look wins; the map's own change is the caller's (AITravel), the reason alone says Dirty
        var d = new Dictionary<int, byte>();
        bool r1 = AIMapWhy.Note(d, 1, false, AIMapWhy.Water) && d[1] == AIMapWhy.Water;                    // none → blocked (W)
        bool r2 = !AIMapWhy.Note(d, 1, false, AIMapWhy.Water) && d[1] == AIMapWhy.Water;                   // blocked (W) → blocked (W): nothing
        bool r3 = AIMapWhy.Note(d, 1, false, AIMapWhy.Object) && d[1] == AIMapWhy.Object;                  // blocked (W) → blocked (O): the reason alone
        bool r4 = AIMapWhy.Note(d, 1, true, AIMapWhy.Walk) && !d.ContainsKey(1);                           // blocked → walkable: the reason goes
        bool r5 = !AIMapWhy.Note(d, 1, true, AIMapWhy.Walk) && !AIMapWhy.Note(d, 2, false, AIMapWhy.Unknown) && d.Count == 0;   // walkable again / Unknown: nothing kept
        bool r6 = AIMapWhy.Note(d, 3, false, AIMapWhy.Critter) && AIMapWhy.Note(d, 3, false, AIMapWhy.Unknown) && !d.ContainsKey(3);   // an old memory's tile: Unknown again drops it
        Program.Check(r1 && r2 && r3 && r4 && r5 && r6,
            $"MW5. the look's rule: a new blocked reason kept (changed: true), the same one nothing, another one replaces it (true: Dirty only — the walk value is the same), walkable drops it ({r1} {r2} {r3} {r4} {r5} {r6})");

        // MW6 what opens out of view (사용자 결정 Q1·Q2 (나))
        bool opens = AIMapWhy.OpensStale(AIMapWhy.Water) && AIMapWhy.OpensStale(AIMapWhy.Pit) && AIMapWhy.OpensStale(AIMapWhy.Lava)
            && AIMapWhy.OpensStale(AIMapWhy.Wall) && AIMapWhy.OpensStale(AIMapWhy.Root) && AIMapWhy.OpensStale(AIMapWhy.Critter);
        bool shut = !AIMapWhy.OpensStale(AIMapWhy.Object) && !AIMapWhy.OpensStale(AIMapWhy.Other) && !AIMapWhy.OpensStale(AIMapWhy.Unknown) && !AIMapWhy.OpensStale(AIMapWhy.Walk) && !AIMapWhy.OpensStale(77);
        Program.Check(opens && shut && AIFillCross.StaleCost == AIFillCross.FillCost && AIFillCross.StaleCost == 4,
            "MW6. out of view, remembered blocked, the layers walkable now: water · pit · lava · wall · big root (Q1 (나): 'it was no block, it can be dug') · critters (Q2 (나)) open at StaleCost = FillCost 4; an object, another layer, Unknown (an old memory) stay shut");

        // MW7 the size: one byte a tile
        var big = new bool[46000]; var bs = new StringBuilder(big.Length);
        for (int i = 0; i < big.Length; i++) { big[i] = i % 3 == 0; bs.Append(AIMapWhy.WriteChar(big[i], (byte)(i % 9))); }
        string bigWhy = bs.ToString();
        Program.Check(bigWhy.Length == big.Length && Encoding.UTF8.GetByteCount(bigWhy) == big.Length && AIMapWhy.Usable(bigWhy, big.Length) && !AIMapWhy.Usable(bigWhy, big.Length + 1),
            "MW7. a 46,000-tile map's \"why\" is 46,000 bytes (one ASCII letter a tile, about +7.5% on the file)");

        Wiring();
    }

    static void Wiring()
    {
        string tv = S("AITravel.cs"), tn = S("AITunnel.cs"), dec = S("AIDecisions.cs"), g = S("AIFillCrossGame.cs"), fc = S("Core/AIFillCross.cs"), ga = S("AIBrain.Candidates.Gather.cs");
        // 검수 중요 1·사소 1·2 (review.md): the pickup's dig plan over tiles only guessed open — the open way round (OpenOrStale with OpenPlanC, measured
        // ahead), else the words of what the walk does (merge-search crossfill C11h runs both on the real plans); walk-only says such a tile shut; a
        // leg's rest with one is planned again
        int sa = ga.IndexOf("if (plan != null && plan.StaleOnly)", StringComparison.Ordinal), mr = ga.IndexOf("if (AIBrain.MoveRulesGather && plan != null && plan.Open) {", StringComparison.Ordinal);
        Program.Check(sa > 0 && mr > sa && ga.Contains("foreach (var step in AheadOpen(t)) yield return step;   // (OpenPlanC's walk-only search, measured ahead)")
            && ga.Contains("plan = TunnelPlan.OpenOrStale(plan, () => OpenPlanC(server, player, t, out _));")
            && ga.Contains("desc = $\"걸어서 가 보기 — 떨어진 {it.id} x{it.amount} ({t.x},{t.y}) {it.dist:F1}칸. {plan.StaleWalkWords()}. 닿으면 주움")
            && tn.Contains("public bool StaleOnly => staleOpen > 0 && walls.Count == 0 && fills.Count == 0;")
            && tn.Contains("if (vf.StaleBlocked || walkOnly && vf.StaleOpen) hits.Add(vt);") && tn.Contains("if (f.StaleBlocked || walkOnly && f.StaleOpen) (frontStale")
            && tn.Contains("foreach (var st in _plan.StaleTiles) if (left.Contains(st)) return false;"),
            "MW9. 검수 중요 1: a pickup over tiles only guessed open is no '파 들어가기 … 열린 길 없음. 벽 0개' — the open way round (off's answer), else '걸어서 가 보기 … 아는 열린 길은 없음 …'; 사소 1·2: walk-only notes say such a tile shut, a leg's rest with one plans again (no 'blocked now')");
        Program.Check(tv.Contains("public int version = 5;") && tv.Contains("public string why = \"\";")
            && tv.Contains("public readonly Dictionary<AITravelRules.Cell, byte> Why = new Dictionary<AITravelRules.Cell, byte>();")
            && tv.Contains("s.Map.Clear(); s.Why.Clear();")
            && tv.Contains("AIMapWhy.Note(s.Why, c, d.walk[i], AIMapWhy.WhyAt(d.why, d.walk, i));")
            && tv.Contains("why.Append(AIMapWhy.WriteChar(kv.Value, kv.Value || !s.Why.TryGetValue(kv.Key, out byte k) ? AIMapWhy.Unknown : k)); }") && tv.Contains("d.why = why.ToString();")
            && tv.Contains("internal static byte MapWhy(int2 p)"),
            "MW8a. AITravel: the reasons beside the map (cleared with it on another world), read from the file (Fill: an old / cut file none), saved as \"why\" (version 5), MapWhy for the planner");
        int obs = tv.IndexOf("internal static void ObserveView(", StringComparison.Ordinal), obsEnd = tv.IndexOf("private static void Save(State s)", StringComparison.Ordinal);
        string ov = obs >= 0 && obsEnd > obs ? tv.Substring(obs, obsEnd - obs) : "";
        Program.Check(ov.Contains("tr.Read(p, out var cell);") && !ov.Contains("tr.Walkable(p)") && !ov.Contains("OverGroundAt(")
            && ov.Contains("bool objHere = !walk && objects.Contains(p) && !AIEdge.IsWalkDoorTile(p);")
            && ov.Contains("AIMapWhy.Classify(false, objHere, objHere && AIObjects.CritterOnly(player, p), cell.HasWall, cell.HasRoot, cell.Top.tileType == PugTilemap.TileType.water, cell.Top.tileset, cell.Top.tileType == PugTilemap.TileType.pit)")
            && ov.Contains("if (AIMapWhy.Note(s.Why, key, walk, why)) s.Dirty = true;") && !ov.Contains("AIFillCrossGame.WhyOn"),
            "MW8b. ObserveView: one read of the tile gives the walk, water over ground and the reason; the reason is kept with or without the switch (Q4) — a reason alone changed marks the file dirty, nothing else");
        Program.Check(tn.Contains("if (FillCaps.StaleWhy)") && tn.Contains("f.StaleWhy = mappedWhy ?? AITravel.MapWhy(t);")
            && tn.Contains("if (AIMapWhy.OpensStale(f.StaleWhy) && !(FillCaps.InBase != null && FillCaps.InBase(t.x, t.y))) { f.StaleOpen = true; f.Cost = AIFillCross.StaleCost; }")
            && tn.Contains("StaleWhy == other.StaleWhy && StaleOpen == other.StaleOpen")
            && tn.Contains("var current = ReadFact(t, objBlocked, true, original.Mapped, original.StaleWhy);"),
            "MW8c. ReadFact: with crossfill and mapwhy on, a tile remembered blocked out of view, its layers walkable now, opens at StaleCost when its reason opens and no base covers it; the validation reads it with the reason the plan read (as Mapped)");
        Program.Check(tn.Contains("public bool Open => walls.Count == 0 && fills.Count == 0 && staleOpen == 0;")
            && tn.Contains("if (walkOnly) { fact.Unknown = !f.Known; return f.Solid || f.StaleOpen ? -1 : f.Cost; }")
            && tn.Contains("if (walkOnly) { if (visited.Add(t) && !f.Known) unknown++; return f.Solid || f.StaleOpen ? -1 : f.Cost; }")
            && tn.Contains("if (known && f.StaleOpen) to.AddStale(t);")
            && tn.Contains("if (_openIsEnough && !plan.partial && plan.staleOpen == 0) {"),
            "MW8d. 검수 I2: a plan over a stale-open tile is no open way (Open false), walk-only searches never pass one, FillNext keeps them in route order, a way-opens walk does not end on one");
        Program.Check(tn.Contains("{(plan.staleOpen > 0 ? $\", stale-open tiles {plan.staleOpen}\" : \"\")}") && tn.Contains("stale={n}{(why ? $\" open={opened}\" : \"\")} at=")
            && tn.Contains("{(why ? $\" why={AIMapWhy.Letter(") && tn.Contains("bool why = batch.FillCaps.StaleWhy;")
            && tn.Contains("StaleSeen(server, player, plan);") && tn.Contains("TUNNEL-STALE-SEEN to=(") && tn.Contains("if (last == null || last.staleOpen == 0 || ReferenceEquals(last, next)) return;"),
            "MW8e. the lines: the plan line's stale-open tiles, TUNNEL-STALE's open= and why= with the switch on only (off: the line as before), TUNNEL-STALE-SEEN when a stale-open tile of the last plan was seen (none off)");
        { int mwOb = tn.IndexOf("if (last == null || last.staleOpen == 0 || ReferenceEquals(last, next)) return;"); int mwOv = mwOb < 0 ? -1 : tn.IndexOf("AITravel.ObserveView(server, player, true);", mwOb); int mwMs = mwOb < 0 ? -1 : tn.IndexOf("byte m = AITravel.MapState(t);", mwOb);
          Program.Check(mwOb >= 0 && mwOv > mwOb && mwMs > mwOv, "MW8g. 실기 조사 1″ (review-3 사소): StaleSeen records the view from where the body stands before it counts opened / missed (a tile walkable now is never counted missed)"); }
        Program.Check(dec.Contains("public const bool MapWhyDefaultOn = true;") && dec.Contains("bool mwOn = MoveStepRules.SwitchOn(MapWhyDefaultOn, mwOnFile, mwOldFile);")
            && dec.Contains("File.Exists(Path.Combine(Dir, \"mapwhy.on\"))") && dec.Contains("File.Exists(Path.Combine(Dir, \"mapwhy.old\"))") && dec.Contains("SWITCH-FILE map why: ")
            && g.Contains("caps.StaleWhy = WhyOn;") && fc.Contains("public bool StaleWhy;")
            && !MoveStepRules.SwitchOn(false, false, false) && MoveStepRules.SwitchOn(false, true, false) && !MoveStepRules.SwitchOn(false, true, true),
            "MW8f. the switch: mapwhy.on / mapwhy.old (old wins), on by default since W5 (사용자 결정 2026-11-26); it reaches the planner only through the batch's caps (crossfill off: no caps, every tile as before)");
    }
}
