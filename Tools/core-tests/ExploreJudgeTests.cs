// 탐험 지도 판정 2026-11-11 (Core/AIExploreJudge.cs): the verdicts over the observed map, on the scenes of the 07:19 live
// run (fixtures/noprogress/explore-scenes-0719.tsv: the twelve scenes of the decision-model simulation sim-1) and on
// small made maps. `--explore-judge <fixture>` prints, per scene, what the Core rules say and the choice list they give
// (the decision-model simulation sim-2 sends exactly these texts).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

static class ExploreJudgeTests
{
    public sealed class Scene
    {
        public int N; public double T; public AITravelRules.Cell At; public int Ox, TopY;
        public readonly List<(string kind, string key, string desc)> Choices = new List<(string, string, string)>();
        public readonly HashSet<(int, int)> Visited = new HashSet<(int, int)>();
        public readonly List<string> Rows = new List<string>();
        public char CharAt(AITravelRules.Cell c) { int r = TopY - c.Y, x = c.X - Ox; return r < 0 || r >= Rows.Count || x < 0 || x >= Rows[r].Length ? '?' : Rows[r][x]; }
        public ObservedGrid Grid()
        {
            var g = new ObservedGrid();
            for (int r = 0; r < Rows.Count; r++) for (int x = 0; x < Rows[r].Length; x++) { char ch = Rows[r][x]; if (ch != '?') g.Set(new AITravelRules.Cell(Ox + x, TopY - r), ch == '.'); }
            return g;
        }
        public AIExploreJudge.Look Look() => AIExploreJudge.LookFrom(At, Grid());
        public int WallHits(AITravelRules.Cell c) => CharAt(c) == 'W' ? 1 : CharAt(c) == 'R' ? -1 : 0;   // the record's walls (dirt, turf, sand, clay) all break with the run's wood pick; 'R' a big root the walk cuts
    }
    public static List<Scene> Load(string path)
    {
        var res = new List<Scene>(); Scene s = null;
        foreach (var line in File.ReadLines(path, Encoding.UTF8))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var f = line.Split('\t');
            switch (f[0])
            {
                case "scene": s = new Scene { N = int.Parse(f[1]), T = double.Parse(f[2], System.Globalization.CultureInfo.InvariantCulture), At = new AITravelRules.Cell(int.Parse(f[3]), int.Parse(f[4])), Ox = int.Parse(f[5]), TopY = int.Parse(f[6]) }; break;
                case "choice": s.Choices.Add((f[1], f[2], f.Length > 3 ? f[3] : "")); break;
                case "visited": foreach (var z in f[1].Split(' ', StringSplitOptions.RemoveEmptyEntries)) { var p = z.Split(','); s.Visited.Add((int.Parse(p[0]), int.Parse(p[1]))); } break;
                case "row": s.Rows.Add(f[1]); break;
                case "end": res.Add(s); s = null; break;
            }
        }
        return res;
    }
    static string FixturePath()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fixtures", "noprogress", "explore-scenes-0719.tsv");
        return File.Exists(path) ? path : Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "noprogress", "explore-scenes-0719.tsv");
    }

    // ---- one recorded scene under the Core rules
    public sealed class Item { public string Kind, Key, Desc, Tag = "other"; public int ExitMark, DigMark; public AIExploreJudge.ExitVerdict V; public int Path; public AIExploreJudge.Dig Dig; public bool Entrance; }
    public sealed class Replay { public string Head = ""; public AIExploreJudge.Look Look; public List<AIExploreJudge.Dig> Digs; public List<Item> List = new List<Item>(); public List<Item> Exits = new List<Item>(); public double Ms; public AIAreaRules.Area Area; }
    static bool IsTravel(string kind, string key) => (kind == "travel_turn" || kind == "explore") && key.StartsWith("travel:", StringComparison.Ordinal);
    static AITravelRules.Cell GateOf(string key) { var p = key.Substring(key.LastIndexOf(':') + 1).Split(','); return new AITravelRules.Cell(int.Parse(p[0]), int.Parse(p[1])); }
    static readonly string[] Prefixes = { "탐험 출발 — ", "멈춘 곳에서 다시 출발 — " };
    static readonly System.Text.RegularExpressions.Regex Head = new System.Text.RegularExpressions.Regex(@"^((질문한|지금) 공간 \d+\([^)]*\), 출구 \d+개\. )");
    // the space the recorded exits belong to: the analysed area most of whose exits hold the recorded gates
    static AIAreaRules.Area AskedArea(AIAreaRules.Map map, List<AITravelRules.Cell> gates)
    {
        AIAreaRules.Area best = null; int bs = 0;
        foreach (var a in map.Areas) { int n = gates.Count(g => a.Exits.Exists(e => e.Has(g) || AIAreaRules.Dist(e.Gate, g) <= 1)); if (n > bs) { bs = n; best = a; } }
        return best;
    }
    public static Replay Run(Scene s, bool canMine = true, bool stalled = false)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = new Replay { Look = s.Look() };
        r.Digs = r.Look.Digs(s.WallHits);
        r.Ms = sw.Elapsed.TotalMilliseconds;
        var travel = new List<int>();
        for (int i = 0; i < s.Choices.Count; i++) if (IsTravel(s.Choices[i].kind, s.Choices[i].key)) travel.Add(i);
        var gates = travel.ConvertAll(i => GateOf(s.Choices[i].key));
        var grid = s.Grid();
        var map = AIAreaRules.Analyze(s.At, grid);   // 이동탐험 커밋 3: these scenes were written on the analysis without the room model (no roommodel.on)
        bool corridor = travel.Count > 0 && s.Choices[travel[0]].key.StartsWith("travel:explore:", StringComparison.Ordinal);
        r.Area = corridor ? null : AskedArea(map, gates);
        string head = "";
        var exits = new List<Item>();
        foreach (int i in travel)
        {
            var (kind, key, desc) = s.Choices[i]; var gate = GateOf(key);
            string prefix = "", suffix = "", body = desc;
            foreach (var p in Prefixes) if (body.StartsWith(p, StringComparison.Ordinal)) { prefix = p; body = body.Substring(p.Length); }
            var hm = Head.Match(body); if (hm.Success) { head = hm.Groups[1].Value; body = body.Substring(head.Length); }
            if (prefix != "" && body.EndsWith(" 원래 목적 유지.", StringComparison.Ordinal)) { suffix = " 원래 목적 유지."; body = body.Substring(0, body.Length - suffix.Length); }
            bool areaExit = body.StartsWith("출구 ", StringComparison.Ordinal);
            string lead = areaExit ? body.Substring(0, body.IndexOf(". ", StringComparison.Ordinal) + 2)
                : System.Text.RegularExpressions.Regex.Replace(body, @" (미확인|미탐색|\d+번 감, 마지막: .*)\.?$", "").TrimEnd() + " ";
            var area = r.Area;
            var v = areaExit && area != null ? r.Look.Exit(gate, c => area.Contains(c), area.Index + 1) : r.Look.Exit(gate, c => c.Equals(s.At));
            int walk = r.Look.WalkSteps(gate);
            var it = new Item { Kind = kind, Key = key, V = v, Path = (walk >= 0 ? walk : AIAreaRules.Dist(s.At, gate)), Entrance = body.Contains("(들어온 길)"),
                ExitMark = !v.Judged ? 0 : v.New ? AIExploreJudge.ExitNew : AIExploreJudge.ExitKnown };
            it.Tag = v.New ? "walk_new" : "walk_known";
            it.Desc = prefix + "\u0001" + lead + (body.Contains("지금 가는 출구.") ? "지금 가는 출구. " : "") + AIExploreJudge.ExitText(v, it.Path) + suffix;   // \u0001: where the space line goes for the first exit
            exits.Add(it);
        }
        var order = AIExploreJudge.ExitOrder(exits.ConvertAll(e => (e.V.New, e.Path + e.V.Steps, e.Entrance)));
        var ordered = new List<Item>(); foreach (int k in order) ordered.Add(exits[k]);
        for (int k = 0; k < ordered.Count; k++) ordered[k].Desc = ordered[k].Desc.Replace("\u0001", k == 0 ? head : "");
        r.Exits = ordered; r.Head = head;
        int slot = 0;
        for (int i = 0; i < s.Choices.Count; i++)
        {
            if (travel.Contains(i)) { r.List.Add(ordered[slot++]); continue; }
            r.List.Add(new Item { Kind = s.Choices[i].kind, Key = s.Choices[i].key, Desc = s.Choices[i].desc, Tag = s.Choices[i].kind == "continue" ? "continue" : "other" });
        }
        if (canMine)
        {
            var picked = AIExploreJudge.Pick(r.Digs, stalled, r.Look.Walk.New); int fewest = AIExploreJudge.FewestIndex(picked);
            for (int pi = 0; pi < picked.Count; pi++)
            {
                var d = picked[pi];
                var ch = AIExploreJudge.ChoiceOf(d, s.At, stalled, true);   // the values the brain copies into its candidate
                r.List.Add(new Item { Kind = "dig", Key = ch.Key, Desc = AIExploreJudge.DigText(d, s.At, pi == fewest), Tag = d.New ? "dig_new" : "dig_known", DigMark = ch.Mark, Dig = d });   // Desc: the replay's own words of the way (the candidate carries none)
            }
        }
        AIExploreJudge.Arrange(r.List, c => c.ExitMark, c => c.DigMark);
        // the no-progress watch's own step after it (AIBrain.NoProgressSurface): the exits chosen again and again go to the
        // end, the way out comes to the front (after combat choices and eating)
        if (stalled)
        {
            var v = new NoProgressVerdict { Stalled = true, Seconds = 21f, Decisions = 14, MinX = s.At.X - 4, MaxX = s.At.X + 4, MinY = s.At.Y - 3, MaxY = s.At.Y + 3 };
            var shapes = new Dictionary<string, int>();
            foreach (var c in r.List) if (c.ExitMark != 0) shapes[AINoProgress.Shape(c.Kind, c.Key)] = 7;
            foreach (var kv in shapes) v.Shapes.Add(kv);
            AINoProgress.Surface(r.List, v, true, c => c.Kind, c => c.Key, c => c.DigMark != 0, c => AIFieldChoices.IsCombat(c.Kind, c.Key) || c.Kind == "eat");
        }
        return r;
    }

    // --explore-judge <fixture>: one JSON line per scene
    public static int Dump(string path, bool stalled = false)
    {
        var o = new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        foreach (var s in Load(path))
        {
            Run(s);   // warm (JIT) before the timed one
            var r = Run(s, true, stalled);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                n = s.N, t = s.T, head = r.Head, at = new[] { s.At.X, s.At.Y }, ms = Math.Round(r.Ms, 3), work = r.Look.Work, reached = r.Look.Reached, complete = r.Look.WalkComplete,
                walkNew = r.Look.Walk.New, walkNewSteps = r.Look.Walk.Steps,
                exits = r.Exits.ConvertAll(e => new { key = e.Key, isNew = e.V.New, capped = e.V.Capped, steps = e.V.Steps, path = e.Path + e.V.Steps, entrance = e.Entrance }),
                digs = r.Digs.ConvertAll(d => new { target = new[] { d.Target.X, d.Target.Y }, walls = d.Walls, roots = d.Roots, steps = d.Steps, cells = d.Cells, isNew = d.New, unsure = d.WalkUnsure, walk = r.Look.WalkSteps(d.Target) }),
                list = r.List.ConvertAll(c => new { kind = c.Kind, key = c.Key, tag = c.Tag, desc = c.Desc }),
            }, o));
        }
        return 0;
    }

    // ---- small made maps. Rows, top row first; (0,0) is the bottom-left cell. '@' the character (walkable), '.' (or ',')
    // walkable, 'W' a wall the pick breaks (1 hit), 'S' a wall the tool is short for, 'o' blocked without a wall (water, an
    // object), '?' and everything outside the rows never observed.
    sealed class Made
    {
        public string[] Rows; public AITravelRules.Cell At;
        public Made(params string[] rows) { Rows = rows; for (int r = 0; r < rows.Length; r++) { int x = rows[r].IndexOf('@'); if (x >= 0) At = new AITravelRules.Cell(x, rows.Length - 1 - r); } }
        public char At2(AITravelRules.Cell c) { int r = Rows.Length - 1 - c.Y; return r < 0 || r >= Rows.Length || c.X < 0 || c.X >= Rows[r].Length ? '?' : Rows[r][c.X]; }
        public AIExploreJudge.Look Look(int radius = AIExploreJudge.Radius)
            => AIExploreJudge.LookFrom(At, c => { char ch = At2(c); return ch == '?' ? -1 : ch == '.' || ch == ',' || ch == '@' ? 1 : 0; }, radius);
        public int Hits(AITravelRules.Cell c) => At2(c) == 'W' ? 1 : At2(c) == 'R' ? -1 : 0;
    }
    static AITravelRules.Cell C(int x, int y) => new AITravelRules.Cell(x, y);
    static string Tags(Replay r) => string.Join(" ", r.List.FindAll(c => c.Tag != "other").ConvertAll(c => c.Tag == "continue" ? "continue" : c.Tag + ":" + c.Key.Substring(c.Key.LastIndexOf(':') + 1)));

    public static void Run()
    {
        Program.Check(File.Exists(FixturePath()), "EXJ: the fixture is there");
        var scenes = Load(FixturePath()).ToDictionary(s => s.N);
        Program.Check(scenes.Count == 12, $"EXJ: the twelve scenes of the simulation ({scenes.Count})");
        string Digs(Replay r) => string.Join(" | ", r.Digs.ConvertAll(d => $"{d.Target} w{d.Walls} r{d.Roots} s{d.Steps} c{d.Cells} {(d.New ? "new" : "seen")}"));

        // ---- 1. the closed base (07:19 run, t 377-425: every exit leads back, the host had to break a wall)
        var r179 = Run(scenes[179]);
        Program.Check(!r179.Look.Walk.New && r179.Look.Reached == 119 && r179.Look.WalkComplete, $"EXJ closed base #179: on foot there is no new ground (119 cells reached, every one of them next to seen cells only; got {r179.Look.Reached}, new {r179.Look.Walk.New})");
        Program.Check(r179.Exits.Count == 4 && r179.Exits.TrueForAll(e => e.ExitMark == AIExploreJudge.ExitKnown && !e.V.Capped), "EXJ closed base #179: all four walking exits lead back to known ground");
        Program.Check(Digs(r179) == "-7,2 w0 r1 s13 c13 seen | 0,-7 w3 r0 s13 c17 seen | -6,-6 w4 r0 s18 c23 new",
            "EXJ closed base #179 (sight): behind what the dig walk breaks lie two pockets seen to their end (known ground, though never stood on; one behind a single big root) and one ground that runs on into what was not seen: " + Digs(r179));
        Program.Check(Tags(r179) == "dig_new:-6,-6 walk_known:5,2 walk_known:2,1 walk_known:4,-1 walk_known:7,0", "EXJ closed base #179: with no new ground on foot the dig to new ground leads the exits; the seen pockets are not offered: " + Tags(r179));
        Program.Check(r179.List[0].Desc == "벽을 파서 새 곳으로 나아가기 — 남서쪽 벽 4칸 뒤 안 본 영역으로 이어지는 땅 (-6,-6), 여기서 18칸.", "EXJ closed base #179: the dig way's words: " + r179.List[0].Desc);
        Program.Check(r179.List[1].Desc == "질문한 공간 8(약 10칸, 24번째 방문), 출구 4개. 출구 북 이웃 공간 쪽 (5,2) 1칸. 가 본 곳으로 돌아감 — 이 길로 걸어서 닿는 새 곳은 없음.", "EXJ closed base #179: the exit's words (the space line stays with the first exit): " + r179.List[1].Desc);
        // the walls only: counting every blocked cell as a wall (water, an object's cell) the way to that ground is shorter
        // 검수 2 고칠 것 1: the big root at (-6,2) is crossed like the dig walk crosses it; water and objects' cells are not
        var wallsOnly = scenes[179].Look().Digs(c => scenes[179].CharAt(c) == 'W' ? 1 : 0);
        Program.Check(scenes[179].CharAt(C(-6, 2)) == 'R' && r179.Digs[0].Roots == 1 && r179.Digs[0].Walls == 0 && wallsOnly[0].Target.Equals(C(-10, 1)) && wallsOnly[0].Steps == 19 && wallsOnly[0].Walls == 1,
            $"EXJ closed base #179 (검수 2): the pocket west of the base is 13 steps through one big root; through walls only it was 19 steps through one wall ({wallsOnly[0].Target})");
        // the stood-on 4x4 memory is not read: the same verdicts whatever the character stood on
        var blank = new Scene { N = 179, At = scenes[179].At, Ox = scenes[179].Ox, TopY = scenes[179].TopY }; blank.Rows.AddRange(scenes[179].Rows); blank.Choices.AddRange(scenes[179].Choices);
        Program.Check(scenes[179].Visited.Count > 0 && blank.Visited.Count == 0 && Tags(Run(blank)) == Tags(r179) && Run(blank).List[0].Desc == r179.List[0].Desc, "EXJ sight: with the stood-on zones emptied the choices are the same (the judge reads the observed map alone)");
        foreach (int n in new[] { 181, 197, 163 })
        {
            var r = Run(scenes[n]); string tags = Tags(r);
            int firstDig = r.List.FindIndex(c => c.DigMark != 0), firstExit = r.List.FindIndex(c => c.ExitMark != 0);
            Program.Check(!r.Look.Walk.New && r.Exits.TrueForAll(e => e.ExitMark == AIExploreJudge.ExitKnown) && firstDig >= 0 && firstDig < firstExit && r.List[firstDig].Key == "dig:-6,-6" && r.List[firstDig].DigMark == AIExploreJudge.DigNew,
                $"EXJ closed base #{n}: every exit back to known ground, the dig to new ground in front of them: {tags}");
        }
        var r163 = Run(scenes[163]);
        Program.Check(r163.List[0].Kind == "continue" && r163.List[1].DigMark == AIExploreJudge.DigNew, "EXJ closed base #163: 'continue' keeps the first place (the build's order), the dig choice comes where the exits are");
        var r197 = Run(scenes[197]);
        Program.Check(r197.List.FindAll(c => c.ExitMark != 0).TrueForAll(c => c.Desc.StartsWith("탐험 출발 — ") && c.Desc.EndsWith("가 본 곳으로 돌아감 — 이 길로 걸어서 닿는 새 곳은 없음.")) && string.Join(" ", r197.List.ConvertAll(c => c.Kind)) == "follow eat request_plan dig explore explore explore expedition_nav",
            "EXJ #197: the start choices after a stop ('탐험 출발') carry the same verdict, the dig choice stands in front of them: " + string.Join(" ", r197.List.ConvertAll(c => c.Kind)));
        Program.Check(r197.List[3].DigMark == AIExploreJudge.DigNew && r197.List[3].Key == "dig:-6,-6" && r197.List[3].Desc == "벽을 파서 새 곳으로 나아가기 — 남서쪽 벽 4칸 뒤 안 본 영역으로 이어지는 땅 (-6,-6), 여기서 21칸.",
            "EXJ #197: among start choices the dig to new ground stands in front of the exits: " + r197.List[3].Desc);
        // the watch stalled (실기 1판 A: 'dig-out 0 in front' on all 50 ordered builds): the same dig choices are its way out,
        // and a seen pocket behind one wall is a way out too
        var s197 = Run(scenes[197], stalled: true);
        Program.Check(s197.List[0].DigMark == AIExploreJudge.DigNew && s197.List[0].Key == "dig:-6,-6"
            && s197.List[1].DigMark == AIExploreJudge.DigOut && s197.List[1].Desc == "막힌 곳을 파서 이곳에서 나가기 — 서쪽으로 큰 뿌리 1칸만 베면 닿는, 이미 본 땅 (-7,2), 여기서 16칸. 부술 칸이 가장 적은 길. 걸어서는 못 감." && !s197.List[0].Desc.Contains("부술 칸이 가장 적은 길")
            && s197.List.GetRange(s197.List.Count - 3, 3).TrueForAll(c => c.ExitMark != 0),
            "EXJ watch stalled #197: the dig to new ground and then the way out to seen ground are in front, the exits chosen again and again go to the end: " + string.Join(" ", s197.List.ConvertAll(c => c.Kind)) + " / " + s197.List[1].Desc);
        Program.Check(Run(scenes[179], canMine: false).List.TrueForAll(c => c.DigMark == 0), "EXJ: without a pick there is no dig choice (the exits keep their verdicts)");

        // ---- 2. a walking exit to new ground leads; nothing reached on foot is a dig target; seen caves are known ground
        int walkable = 0, digsSeen = 0;
        foreach (var s in scenes.Values)
        {
            var r = Run(s);
            foreach (var d in r.Digs) { digsSeen++; if (r.Look.WalkSteps(d.Target) >= 0) walkable++; }
        }
        Program.Check(digsSeen >= 20 && walkable == 0, $"EXJ: no dig target of the twelve scenes is ground the character can walk to ({walkable} of {digsSeen})");
        foreach (int n in new[] { 307, 311 })
        {
            var r = Run(scenes[n]);
            int firstExit = r.List.FindIndex(c => c.ExitMark != 0), lastNew = r.List.FindLastIndex(c => c.ExitMark == AIExploreJudge.ExitNew), firstDig = r.List.FindIndex(c => c.DigMark != 0), firstKnown = r.List.FindIndex(c => c.ExitMark == AIExploreJudge.ExitKnown);
            Program.Check(r.Look.Walk.New && firstExit >= 0 && r.List[firstExit].ExitMark == AIExploreJudge.ExitNew && firstDig == lastNew + 1 && (firstKnown < 0 || firstKnown > firstDig),
                $"EXJ walking exit to new ground #{n}: that exit first, the dig choices behind the new exits and before the exits back: {Tags(r)}");
        }
        var r311 = Run(scenes[311]);
        Program.Check(Tags(r311) == "walk_new:27,8 walk_new:29,3 walk_new:29,1 dig_new:35,-7 walk_known:24,3" && r311.Exits[3].Entrance
            && r311.List[0].Desc == "질문한 공간 11(통로 갈림길, 1번째 방문), 출구 4개. 출구 북 통로 (27,8) 4칸. 걸어서 갈 수 있는 새 곳 — 안 본 영역까지 경로 15칸.",
            "EXJ #311 (just outside the base): three exits lead on to cells never seen, the nearer first; the way the character came in leads back: " + Tags(r311) + " / " + r311.List[0].Desc);
        foreach (int n in new[] { 315, 333, 317, 394, 404 })
        {
            var r = Run(scenes[n]);
            int firstDig = r.List.FindIndex(c => c.DigMark != 0), firstExit = r.List.FindIndex(c => c.ExitMark != 0);
            Program.Check(!r.Look.Walk.New && r.Look.Reached >= 445 && r.Exits.TrueForAll(e => e.ExitMark == AIExploreJudge.ExitKnown && !e.V.Capped) && firstDig >= 0 && firstDig < firstExit && r.List[firstDig].DigMark == AIExploreJudge.DigNew,
                $"EXJ seen caves #{n} (sight): {r.Look.Reached} cells on foot, all seen with their walls — caves seen but never entered are known ground, every exit leads back and the dig to new ground leads them: {Tags(r)}");
        }

        // ---- 3. the host's corridor out of the base: a seen dead end while it was being dug (#281), new ground once it ran out of view (#307)
        var r281 = Run(scenes[281]);
        Program.Check(!r281.Look.Walk.New && Tags(r281) == "dig_new:24,5 dig_new:-6,-6 walk_known:7,4 walk_known:8,2 walk_known:11,3",
            "EXJ #281 (sight): the corridor the host was digging is seen to its end — known ground; the dig choices lead (2 walls to ground that runs out of view, then 4): " + Tags(r281));
        var r307 = Run(scenes[307]);
        Program.Check(r307.Look.Walk.New && r307.Look.Walk.Steps == 16 && Tags(r307) == "walk_new:11,3 dig_new:24,5 dig_new:-6,-6 walk_known:7,4 walk_known:8,2"
            && r307.List[0].Desc == "질문한 공간 3(통로 갈림길, 18번째 방문), 출구 3개. 출구 남동 통로 (11,3) 3칸. 걸어서 갈 수 있는 새 곳 — 안 본 영역까지 경로 16칸."
            && r307.List[1].Desc == "벽을 파서 새 곳으로 나아가기 — 동쪽 벽 2칸 뒤 안 본 영역으로 이어지는 땅 (24,5), 여기서 18칸. 부술 칸이 가장 적은 길.",
            "EXJ #307: 34 s later the corridor runs on past what was seen — the walking exit is first, the dig choices behind it: " + Tags(r307) + " / " + r307.List[0].Desc);

        // ---- 4. cost: the look and the dig search stay inside the window
        int worst = 0; foreach (var s in scenes.Values) worst = Math.Max(worst, Run(s).Look.Work);
        Program.Check(worst > 0 && worst <= 4000, $"EXJ cost: cells looked at per scene (look + exits + dig search) at most {worst} (window {(AIExploreJudge.Radius * 2 + 1) * (AIExploreJudge.Radius * 2 + 1)} cells)");

        // ---- 5. made maps (cells outside the rows were never observed)
        // a walled room inside seen country: nothing new anywhere — the seen ground behind its walls is the way out
        var room = new Made(
            "WWWWWWWWWWWWW",
            "W...........W",
            "W.WWWWWWWWW.W",
            "W.WWWWWWWWW.W",
            "W.WW.....WW.W",
            "W.WW..@..WW.W",
            "W.WW.....WW.W",
            "W.WWWWWWWWW.W",
            "W.WWWWWWWWW.W",
            "W...........W",
            "WWWWWWWWWWWWW");
        var lr = room.Look(); var dr = lr.Digs(room.Hits);
        Program.Check(!lr.Walk.New && lr.Reached == 15 && dr.Count == 1 && !dr[0].New && dr[0].Walls == 2 && dr[0].Cells == 36, $"EXJ room in seen country: one way out, 2 walls, to ground seen to its end ({dr.Count}: {string.Join(" | ", dr.ConvertAll(d => $"{d.Target} w{d.Walls} new {d.New} cells {d.Cells}"))})");
        Program.Check(AIExploreJudge.Pick(dr, false, false).Count == 1 && AIExploreJudge.Pick(dr, true, false).Count == 1 && AIExploreJudge.Pick(dr, false, true).Count == 0,
            "EXJ room in seen country: with no new ground at all (none on foot, none behind walls) the way out is offered at once; not while new ground is reached on foot, unless the watch asks");
        Program.Check(AIExploreJudge.DigText(dr[0], room.At).StartsWith("벽을 파서 이곳에서 나가기 — ") && AIExploreJudge.DigText(dr[0], room.At).EndsWith("이미 본 땅 (" + dr[0].Target + "), 여기서 " + dr[0].Steps + "칸. 걸어서는 못 감."), "EXJ room in seen country: the way out's words: " + AIExploreJudge.DigText(dr[0], room.At));
        // the same room where the ground outside runs on into what was not seen: new ground behind the walls
        var roomOpen = new Made(
            "WWWWWWWWWWWWW",
            "W............",
            "W.WWWWWWWWW.W",
            "W.WWWWWWWWW.W",
            "W.WW.....WW.W",
            "W.WW..@..WW.W",
            "W.WW.....WW.W",
            "W.WWWWWWWWW.W",
            "W.WWWWWWWWW.W",
            "W...........W",
            "WWWWWWWWWWWWW");
        var dro = roomOpen.Look().Digs(roomOpen.Hits);
        Program.Check(dro.Count == 1 && dro[0].New && dro[0].Walls == 2 && AIExploreJudge.Pick(dro, false, false).Count == 1 && AIExploreJudge.DigText(dro[0], roomOpen.At).StartsWith("벽을 파서 새 곳으로 나아가기 — ") && AIExploreJudge.DigText(dro[0], roomOpen.At).Contains(" 벽 2칸 뒤 안 본 영역으로 이어지는 땅 ("),
            "EXJ room: when the ground behind the walls touches cells never seen it is new ground: " + (dro.Count > 0 ? AIExploreJudge.DigText(dro[0], roomOpen.At) : ""));
        var both = new List<AIExploreJudge.Dig> { dr[0], dro[0] };
        Program.Check(AIExploreJudge.Pick(both, false, false).Count == 1 && AIExploreJudge.Pick(both, false, false)[0].New && AIExploreJudge.Pick(both, true, false).Count == 2 && AIExploreJudge.Pick(both, true, false)[0].New,
            "EXJ pick: new ground behind walls is offered alone; ground seen to its end joins it only when the watch asks for the way out (new ground first)");
        Program.Check(AIExploreJudge.DigsOffered(true, false) && AIExploreJudge.DigsOffered(false, true) && !AIExploreJudge.DigsOffered(false, false), "EXJ: dig choices in every exploration build, under other goals only while the watch asks for the way out");
        // the live run's room (실기 1판 A): walls the tool is short for on one side, walls it breaks on the other
        var temple = new Made(
            "..........SSSS",
            ".WWWWWWWWWSSSS",
            ".WWW.....SSSS.",
            ".WWW..@..SSSS.",
            ".WWW.....SSSS.",
            ".WWWWWWWWWSSSS",
            "..........SSSS");
        var dt = temple.Look().Digs(temple.Hits);
        Program.Check(dt.Count == 1 && dt[0].New && dt[0].Walls == 1 && (dt[0].Target.Y == 0 || dt[0].Target.Y == 6), $"EXJ tool-short walls: the way goes through the wall the pick breaks ({string.Join(" | ", dt.ConvertAll(d => $"{d.Target} w{d.Walls} s{d.Steps}"))})");
        Program.Check(dt.Count == 1 && temple.At2(dt[0].Target) == '.' && dt[0].Target.X < 10, "EXJ tool-short walls: the ground behind the walls the tool is short for is not a target");
        Program.Check(temple.Look().Digs(c => 0).Count == 0, "EXJ tool-short walls: with no wall the tool breaks there is no dig choice");
        var water = new Made(
            ".....",
            ".ooo.",
            ".o@o.",
            ".ooo.",
            ".....");
        Program.Check(water.Look().Digs(water.Hits).Count == 0, "EXJ: a cell blocked without a wall (water, an object) is not dug through");
        var thick = new Made("@WWWWW....", "?????????.");
        Program.Check(thick.Look().Digs(thick.Hits).Count == 0, $"EXJ: ground behind more than {AIExploreJudge.DigMaxWalls} walls is not offered");
        var thin = new Made("@WWWW.....", "?????????.");
        var dthin = thin.Look().Digs(thin.Hits);
        Program.Check(dthin.Count == 1 && dthin[0].Walls == 4 && dthin[0].Steps == 5 && dthin[0].Target.Equals(C(5, 1)), "EXJ: … behind exactly that many it is, the first cell behind them the target");
        var far = new Made("..............................@W.....");
        Program.Check(far.Look().Digs(far.Hits).Count == 1 && new Made("@" + new string('.', 29) + "W.....").Look().Digs(c => c.X == 30 ? 1 : 0).Count == 0, $"EXJ: a way longer than {AIExploreJudge.DigMaxSteps} steps is not offered");
        // a pocket seen to its end and smaller than WayOutCells leads nowhere; the same pocket open to cells never seen is new ground
        var pocket = new Made("WWWWWW", "W@W..W", "WWWWWW");
        var pocketOpen = new Made("WWWWWW", "W@W..", "WWWWWW");
        var dpo = pocketOpen.Look().Digs(pocketOpen.Hits);
        Program.Check(pocket.Look().Digs(pocket.Hits).Count == 0 && dpo.Count == 1 && dpo[0].New && dpo[0].Cells == 2 && dpo[0].Target.Equals(C(3, 1)), $"EXJ: a walled pocket seen to its end (smaller than {AIExploreJudge.WayOutCells} cells) is no dig target; one that touches cells never seen is, whatever its size");
        // new ground on foot: a walkable cell next to cells never observed — seen ground never stood on is known ground
        string wall = new string('W', 70);   // rows of wall above and below: a cell beside nothing but walls is not next to the unknown
        var seenHall = new Made(wall, "W@" + new string('.', 30) + "W", wall);
        Program.Check(!seenHall.Look().Walk.New && seenHall.Look().Reached == 31 && !seenHall.Look().Walk.Capped, "EXJ new ground (sight): 30 cells never stood on but seen to their end are known ground");
        var edge = new Made(wall, "W@.....?", wall);
        var ve = edge.Look().Walk;
        Program.Check(ve.New && ve.Steps == 5 && AIExploreJudge.ExitText(ve, 0) == "걸어서 갈 수 있는 새 곳 — 안 본 영역까지 경로 5칸.", "EXJ new ground: a walkable cell next to cells never observed: " + AIExploreJudge.ExitText(ve, 0));
        // an exit: only what the walk through it reaches without coming back through the asked space
        var fork = new Made(
            "WWWWWWWWWWWWWWWWWWWWWWW",
            "W......@..............",
            "WWWWWWWWWWWWWWWWWWWWWWW");
        var lf = fork.Look();
        Func<AITravelRules.Cell, bool> space = c => c.X >= 6 && c.X <= 8;   // the asked space: three cells around the character
        var east = lf.Exit(C(9, 1), space, 1); var west = lf.Exit(C(5, 1), space, 1);
        Program.Check(east.Judged && east.New && east.Steps == 12 && west.Judged && !west.New && !west.Capped, $"EXJ exit: the east way runs on to cells never seen, the west way does not come back through the space to reach them (east {east.New}/{east.Steps}, west {west.New})");
        Program.Check(AIExploreJudge.ExitText(east, 2) == "걸어서 갈 수 있는 새 곳 — 안 본 영역까지 경로 14칸." && AIExploreJudge.ExitText(west, 2) == "가 본 곳으로 돌아감 — 이 길로 걸어서 닿는 새 곳은 없음.", "EXJ exit: the two verdicts' words");
        Program.Check(!lf.Exit(C(9, 0), space, 1).Judged && AIExploreJudge.ExitText(lf.Exit(C(9, 0), space, 1), 2) == "", "EXJ exit: a gate that is not a walkable cell of the map gets no verdict (the exit keeps its own record)");
        // 검수 2 고칠 것 2: an exit is followed as far as the window — new ground 59 steps along it is new ground (cut at 40
        // steps it read "가 본 곳으로 돌아감" and a dig choice went in front of it with "출구로 … 없음")
        var longWay = new Made(wall, "W@" + new string('.', 59), wall);
        var farNew = longWay.Look().Exit(C(2, 1), c => c.X == 1);
        Program.Check(farNew.Judged && farNew.New && farNew.Steps == 58 && !farNew.Capped && AIExploreJudge.ExitText(farNew, 1) == "걸어서 갈 수 있는 새 곳 — 안 본 영역까지 경로 59칸.", "EXJ exit (검수 2): new ground 59 steps along the exit is this exit's new ground: " + AIExploreJudge.ExitText(farNew, 1));
        var farList = new List<string> { "known_back", "new_far", "dig1" };
        AIExploreJudge.Arrange(farList, c => c.StartsWith("new") && farNew.New ? AIExploreJudge.ExitNew : c.StartsWith("known") || c.StartsWith("new") ? AIExploreJudge.ExitKnown : 0, c => c.StartsWith("dig") ? AIExploreJudge.DigNew : 0);
        Program.Check(string.Join(" ", farList) == "known_back new_far dig1", "EXJ exit (검수 2): the dig choice stands behind that exit: " + string.Join(" ", farList));
        var outOfWindow = new Made(wall, "W@" + new string('.', 59), wall).Look(8);
        var cappedW = outOfWindow.Exit(C(2, 1), c => c.X == 1);
        Program.Check(cappedW.Judged && !cappedW.New && cappedW.Capped && AIExploreJudge.ExitText(cappedW, 1) == "가 본 곳으로 돌아감 — 이 길로 둘레 64칸 안에는 걸어서 닿는 새 곳 없음.", "EXJ exit: a walk that leaves the judged window without finding new ground says so: " + AIExploreJudge.ExitText(cappedW, 1));
        var longSeen = new Made(wall, "W@" + new string('.', 59) + "W", wall);
        var seenOut = longSeen.Look().Exit(C(2, 1), c => c.X == 1);
        Program.Check(seenOut.Judged && !seenOut.New && !seenOut.Capped && AIExploreJudge.ExitText(seenOut, 1) == "가 본 곳으로 돌아감 — 이 길로 걸어서 닿는 새 곳은 없음.", "EXJ exit: when the whole walk from the character finds nothing new, an exit says plainly that there is none");
        // the window edge: a walk that leaves it is not complete, and ground that leaves it too is 'not on foot' inside it only
        var wide = new Made(new string('W', 41), new string('.', 20) + "@" + new string('.', 20), new string('W', 41), new string('.', 41));
        var lw = wide.Look(8); var dw = lw.Digs(wide.Hits);
        Program.Check(!lw.WalkComplete && dw.Count == 1 && dw[0].New && dw[0].WalkUnsure && AIExploreJudge.DigText(dw[0], wide.At).EndsWith("(걸어서 가는 길은 둘레 64칸 안에 없음)") && !wide.Look().Digs(wide.Hits)[0].WalkUnsure, "EXJ window: when both the walk and the ground behind the wall leave the window the choice says so");

        // 검수 2 고칠 것 1: a cave behind one big root is a target, and the choice says what is broken
        var rootCave = new Made(
            "WWWWWWWWW",
            "W@..R....",
            "WWWWWWWWW");
        var drc = rootCave.Look().Digs(rootCave.Hits);
        Program.Check(drc.Count == 1 && drc[0].New && drc[0].Roots == 1 && drc[0].Walls == 0 && drc[0].Target.Equals(C(5, 1)) && drc[0].Steps == 4
            && AIExploreJudge.DigText(drc[0], rootCave.At) == "막힌 곳을 파서 새 곳으로 나아가기 — 동쪽으로 큰 뿌리 1칸만 베면 닿는, 안 본 영역으로 이어지는 땅 (5,1), 여기서 4칸." && AIExploreJudge.DigLabel(drc[0], rootCave.At) == "동쪽 큰 뿌리 뒤 안 본 영역으로 이어지는 땅",
            "EXJ root (검수 2): the cave behind one big root is new ground behind what the walk breaks, said as a root: " + (drc.Count > 0 ? AIExploreJudge.DigText(drc[0], rootCave.At) : "none"));
        var noRoot = rootCave.Look().Digs(c => rootCave.At2(c) == 'W' ? 1 : 0);
        Program.Check(noRoot.Count == 1 && noRoot[0].Walls == 3 && noRoot[0].Roots == 0 && !rootCave.Look().Walk.New, "EXJ root (검수 2): with the root not crossed the same cave is three walls away (round the root), and it is not reached on foot");
        var rootWall = new Made(
            "WWWWWWWWW",
            "W@.RW....",
            "WWWWWWWWW");
        var drw = rootWall.Look().Digs(rootWall.Hits);
        Program.Check(drw.Count == 1 && drw[0].Roots == 1 && drw[0].Walls == 1 && AIExploreJudge.DigText(drw[0], rootWall.At) == "벽을 파서 새 곳으로 나아가기 — 동쪽 벽 1칸·큰 뿌리 1칸 뒤 안 본 영역으로 이어지는 땅 (5,1), 여기서 4칸.", "EXJ root (검수 2): a way through a root and a wall says both: " + (drw.Count > 0 ? AIExploreJudge.DigText(drw[0], rootWall.At) : "none"));
        var fiveBroken = new Made("WWWWWWWWWW", "W@WWRWW...", "WWWWWWWWWW");
        Program.Check(fiveBroken.Look().Digs(fiveBroken.Hits).Count == 0, $"EXJ root: walls and roots together count against the limit of {AIExploreJudge.DigMaxWalls} broken cells");
        // 검수 2 고칠 것 3: ground behind a wall that runs out of the judged window but touches no cell never seen is not "new"
        string w41 = new string('W', 41);
        var seenStrip = new Made(w41, "W" + new string('.', 19) + "@" + new string('.', 19) + "W", w41, new string('.', 41), w41);
        var dss = seenStrip.Look(8).Digs(seenStrip.Hits);
        Program.Check(dss.Count == 1 && !dss[0].New && AIExploreJudge.DigText(dss[0], seenStrip.At).StartsWith("벽을 파서 이곳에서 나가기 — ") && AIExploreJudge.DigText(dss[0], seenStrip.At).Contains("이미 본 땅"),
            "EXJ window (검수 2): seen ground that only leaves the window is a way out, not '안 본 영역으로 이어지는 땅' (the walk's verdict does not count the window edge either): " + (dss.Count > 0 ? AIExploreJudge.DigText(dss[0], seenStrip.At) : "none"));
        // a cell that touches a never-seen cell only at a corner is not new ground (the walk goes on through sides)
        var corner4 = new Made(
            "WWW?",
            "W@.W",
            "WWWW");
        var side4 = new Made(
            "WWWW",
            "W@.?",
            "WWWW");
        Program.Check(!corner4.Look().Walk.New && side4.Look().Walk.New && side4.Look().Walk.Steps == 1, "EXJ new ground: a never-seen cell at a corner only does not make a cell new ground; one at its side does");

        // sim-5: the root way said as what it takes, and of two dig choices the one that breaks the fewest cells says so
        var r333 = Run(scenes[333]); var d333 = r333.List.FindAll(c => c.DigMark != 0);
        Program.Check(d333.Count == 2 && d333[0].Desc == "막힌 곳을 파서 새 곳으로 나아가기 — 동쪽으로 큰 뿌리 1칸만 베면 닿는, 안 본 영역으로 이어지는 땅 (45,15), 여기서 9칸. 부술 칸이 가장 적은 길."
            && d333[1].Desc == "벽을 파서 새 곳으로 나아가기 — 북서쪽 벽 2칸 뒤 안 본 영역으로 이어지는 땅 (28,28), 여기서 23칸.",
            "EXJ sim-5 #333: the way through one big root, first, says what it takes and that it breaks the fewest cells; the wall way is as it was: " + (d333.Count > 0 ? d333[0].Desc : ""));
        var d179 = r179.List.FindAll(c => c.DigMark != 0); var d281 = Run(scenes[281]).List.FindAll(c => c.DigMark != 0);
        Program.Check(d179.Count == 1 && !d179[0].Desc.Contains("부술 칸이 가장 적은 길") && d281.Count == 2 && d281[0].Desc.Contains("동쪽 벽 2칸 뒤") && d281[0].Desc.EndsWith("여기서 18칸. 부술 칸이 가장 적은 길.") && !d281[1].Desc.Contains("부술 칸이 가장 적은 길"),
            "EXJ sim-5: a single dig choice does not say it (#179); of two wall ways the one with fewer walls does (#281)");
        AIExploreJudge.Dig DG(int walls, int roots, bool isNew = true) => new AIExploreJudge.Dig { Target = C(3, 0), Walls = walls, Roots = roots, Steps = 5, New = isNew };
        Program.Check(AIExploreJudge.FewestIndex(new List<AIExploreJudge.Dig> { DG(0, 1), DG(2, 0) }) == 0 && AIExploreJudge.FewestIndex(new List<AIExploreJudge.Dig> { DG(2, 0), DG(1, 1) }) == -1
            && AIExploreJudge.FewestIndex(new List<AIExploreJudge.Dig> { DG(1, 0) }) == -1 && AIExploreJudge.FewestIndex(new List<AIExploreJudge.Dig> { DG(4, 0), DG(1, 0, false) }) == 1,
            "EXJ sim-5: 'the fewest cells to break' only when it is a fact — not with one choice, not when two break as many (2 walls / 1 wall + 1 root); it goes with whichever choice breaks fewer");
        Program.Check(AIExploreJudge.DigText(DG(1, 1), C(0, 0), true) == "벽을 파서 새 곳으로 나아가기 — 동쪽 벽 1칸·큰 뿌리 1칸 뒤 안 본 영역으로 이어지는 땅 (3,0), 여기서 5칸. 부술 칸이 가장 적은 길."
            && AIExploreJudge.DigText(DG(0, 2, false), C(0, 0)) == "막힌 곳을 파서 이곳에서 나가기 — 동쪽으로 큰 뿌리 2칸만 베면 닿는, 이미 본 땅 (3,0), 여기서 5칸. 걸어서는 못 감."
            && AIExploreJudge.DigText(DG(2, 0, false), C(0, 0), true) == "벽을 파서 이곳에서 나가기 — 동쪽 벽 2칸 뒤 이미 본 땅 (3,0), 여기서 5칸. 부술 칸이 가장 적은 길. 걸어서는 못 감.",
            "EXJ sim-5: a way through walls and roots keeps '… 뒤 …'; a way out through roots only is said the same way as new ground; the fact stands before '걸어서는 못 감'");

        // ---- 6. the order rules
        var rows = new List<(bool, int, bool)> { (false, 3, false), (true, 9, true), (true, 12, false), (false, 1, true), (true, 5, false) };
        Program.Check(string.Join(",", AIExploreJudge.ExitOrder(rows)) == "4,2,1,0,3", "EXJ order: exits to new ground first — the shorter way first, the way in last among them — then the others as they came: " + string.Join(",", AIExploreJudge.ExitOrder(rows)));
        List<string> L(params string[] a) => new List<string>(a);
        int Ex(string c) => c.StartsWith("new") ? AIExploreJudge.ExitNew : c.StartsWith("known") ? AIExploreJudge.ExitKnown : 0;
        int Dg(string c) => c.StartsWith("dig") ? AIExploreJudge.DigNew : c.StartsWith("out") ? AIExploreJudge.DigOut : 0;
        var l1 = L("attack", "continue", "new1", "new2", "known1", "eat", "dig1", "dig2", "stop");
        int n1 = AIExploreJudge.Arrange(l1, Ex, Dg);
        Program.Check(n1 == 2 && string.Join(" ", l1) == "attack continue new1 new2 dig1 dig2 known1 eat stop", "EXJ order: [combat, continue, exits to new ground, dig, exits back, the rest]: " + string.Join(" ", l1));
        var l2 = L("continue", "known1", "known2", "eat", "out1", "dig1");
        AIExploreJudge.Arrange(l2, Ex, Dg);
        Program.Check(string.Join(" ", l2) == "continue dig1 out1 known1 known2 eat", "EXJ order: with no exit to new ground the dig choices lead the exits (new ground before a way out): " + string.Join(" ", l2));
        var l3 = L("continue", "eat", "dig1", "stop");
        AIExploreJudge.Arrange(l3, Ex, Dg);
        Program.Check(string.Join(" ", l3) == "continue eat dig1 stop", "EXJ order: with no exit choice in the list the dig choices stay where the build put them");
        var lwNo = new Made(new string('W', 41), new string('.', 20) + "@" + new string('.', 20), new string('W', 41)).Look(8);
        Program.Check(!lwNo.Walk.New && lwNo.Walk.Capped && !lr.Walk.Capped, "EXJ window: a walk that leaves the window without finding new ground is 'capped' (a closed room is not)");
        // 검수 1 고칠 것 1 / r: the choice's values — the key's cell is the cell walked to, and the walk ends only on that ground
        int choices = 0, sameCell = 0;
        foreach (var s in scenes.Values)
            foreach (var d in s.Look().Digs(s.WallHits))
            {
                var ch = AIExploreJudge.ChoiceOf(d, s.At, false, true); choices++;
                if (ch.Key == $"dig:{ch.X},{ch.Y}" && ch.X == d.Target.X && ch.Y == d.Target.Y && ch.Arrive == AIExploreJudge.DigArrive && ch.Mark == (d.New ? AIExploreJudge.DigNew : AIExploreJudge.DigOut) && ch.Progress && !ch.Front && ch.Label == AIExploreJudge.DigLabel(d, s.At)) sameCell++;
            }
        Program.Check(choices >= 20 && sameCell == choices, $"EXJ choice (검수 1): every dig choice's key names the cell its walk goes to ({sameCell} of {choices})");
        var corner = new Made(
            "W..W",
            "W..W",
            "@WWW");   // the pocket runs on above the rows: new ground
        var dc = corner.Look().Digs(corner.Hits);
        double diag = dc.Count == 1 ? Math.Sqrt(Math.Pow(dc[0].Target.X - corner.At.X, 2) + Math.Pow(dc[0].Target.Y - corner.At.Y, 2)) : 0;
        Program.Check(dc.Count == 1 && dc[0].Target.Equals(C(1, 1)) && diag > 1.4 && diag < 1.42 && dc[0].Walls == 1, $"EXJ choice (검수 1): across an inner corner the target is the diagonal cell, {diag:F2} tiles away ({(dc.Count > 0 ? dc[0].Target.ToString() : "none")})");
        Program.Check(AIPlaces.WalkArrive(AIExploreJudge.ChoiceOf(dc[0], corner.At, false, true).Arrive) == 0.7f && AIExploreJudge.DigArrive == AIPlaces.StandArrive && AIExploreJudge.DigArrive < 1f && 1.41f - 0.3f * 1.4142f < AIPlaces.TunnelArrive && 1.41f - 0.3f * 1.4142f > AIExploreJudge.DigArrive,
            "EXJ choice (검수 1): its walk ends within 0.7 tiles of the target — not from the corner the body leans into (about 0.99 tiles, inside the dig walk's own 1.2), nor from the dug wall's cell beside it (1.0)");
        Program.Check(NoProgressTests.Src("AIBrain.Candidates.Explore.cs").Contains("lDigExplore.Add(new AICandidate { kind = \"dig\", key = ch.Key, tile = new int2(ch.X, ch.Y), digWall = false, digOut = ch.Front, digEdgeOk = new List<int2>(), digArrive = ch.Arrive,")
            && NoProgressTests.Src("AIActions.cs").Contains("Arrive = c.digArrive, AvoidExplosive = c.digAvoidExplosive, WalkOnly = c.digWalkOnly, NoExplosive = c.exploreDig != 0 || AIBrain.GatherScriptGoal, MaxFills = c.digMaxFills }"), "EXJ wiring (검수 1): the candidate's tile is the choice's cell, its arrival distance, 'no explosive wall' and fill cap reach the dig walk");
        // 검수 1 고칠 것 3: the dig walk refuses a planned route with an explosive wall
        string tunnel = NoProgressTests.Src("AITunnelSkill.cs");
        int ne = tunnel.IndexOf("if (NoExplosive && AIExploreJudge.RouteRefused(plan.RiskText(server)))", StringComparison.Ordinal), eg = tunnel.IndexOf("if (EdgeOk != null && AIEdge.AnyPlanActive)", StringComparison.Ordinal), st = tunnel.IndexOf("        _steps++;", StringComparison.Ordinal);
        Program.Check(AIExploreJudge.RouteRefused(" " + AIWallRisk.Note) && !AIExploreJudge.RouteRefused("") && !AIExploreJudge.RouteRefused(AIWallRisk.Text(false)) && AIExploreJudge.RouteRefused(AIWallRisk.Text(true))
            && ne > 0 && ne < eg && eg < st && tunnel.Substring(ne, eg - ne).Contains("Finish(SkillStatus.Failed, Summary(server, player, stop));") && tunnel.Substring(ne, eg - ne).Contains("return false;"),
            "EXJ wiring (검수 1): a map-verdict dig whose planned route crosses an explosive wall fails before its first step (beside the base-edge stop), with the fact");
        var l4 = L("continue", "known1", "eat");
        Program.Check(AIExploreJudge.Arrange(l4, Ex, Dg) == 0 && string.Join(" ", l4) == "continue known1 eat", "EXJ order: without a dig choice nothing moves");

        // ---- 7. wiring (the brain's steps are not built here: Tools/compile-check compiles them)
        string explore = NoProgressTests.Src("AIBrain.Candidates.Explore.cs"), loop = NoProgressTests.Src("AIBrain.Loop.cs"), travel = NoProgressTests.Src("AITravel.cs"), np = NoProgressTests.Src("AIBrain.NoProgress.cs");
        int j0 = explore.IndexOf("private void JudgeDigs(bool wayOut)", StringComparison.Ordinal), j1 = explore.IndexOf("public IEnumerable<int> ExploreSteps()", StringComparison.Ordinal);
        string judge = j0 > 0 && j1 > j0 ? explore.Substring(j0, j1 - j0) : "";
        Program.Check(judge.Contains("var look = AITravel.Judge(at);") && judge.Contains("int digKey = unchecked((dmg * 4096 + rootDmg) * 397 ^ fillSig);") && judge.Contains("var digs = look.Digs(stepOf, fillCaps, digKey);") && judge.Contains("AIExploreJudge.Pick(digs, wayOut, look.Walk.New,") && judge.Contains("var ch = AIExploreJudge.ChoiceOf(d, at, wayOut, Goal.kind == GoalKind.Explore);") && judge.Contains("JudgeWalk = look.Walk;") && judge.Contains("exploreDig = ch.Mark") && judge.Contains("digOut = ch.Front") && judge.Contains("targetLabel = ch.Label"),
            "EXJ wiring: the build's dig choices are the judge's (label, marks, the watch's 'in front' flag, fill-aware stepOf)");
        Program.Check(judge.Contains("h = AIPathBreak.Hits(AIWallData.TryGet(server, ts, out int hp, out int red, out ObjectID wallObj), hp, red, dmg);")
            && judge.Contains("int rootDmg = canRoot ? AITunnel.PlannedDamage(server, player, out _, out _, wall: false) : 0;")
            && judge.Contains("if (AIVision.CanSee(o.pos, t))")
            && judge.Contains("if (!AITravel.TryGetObservedTile(t, out var obs)) return default;")
            && judge.Contains("if (cell.HasWall) return cell.HasImmune ? default : WallStep(t, cell.Wall.tileset);")
            && judge.Contains("if (cell.HasRoot) return RootStep(cell.Root.tileset);")
            && judge.Contains("rh = AIPathBreak.Hits(AIWallData.TryGetTile(server, TileType.bigRoot, ts, out int rhp, out int rred, out _), rhp, rred, rootDmg);")
            && judge.Contains("return rh > 0 ? new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.Root, rh) : default;")
            && judge.Contains("if (rootDmg <= 0 || ts == AIMapWhy.UnknownTileset) return default;")
            && judge.Contains("AIPlaceSpot.FillKindOf(cell)") && judge.Contains("AIMapWhy.FillKindFromWhy(obs.Why)")
            && judge.Contains("AIFillCross.Fillable(fillCaps, fk, t.x, t.y)")
            && NoProgressTests.Src("AITunnel.Batch.cs").Contains("int d = AIPathBreak.TileDamage(f.Break, damage, Damage, RootDamage, BreakDamage);"),
            "EXJ wiring: a blocked cell is crossed only as a wall, big root, or fillable water/pit/lava tile (in-view live read, out-of-view AITravel memory)");
        Program.Check(!judge.Contains("PlanC(") && !judge.Contains("FrontierJob") && !judge.Contains("AITunnel.Plan("), "EXJ wiring: no route plan and no search job in the judge step");
        string cands = NoProgressTests.Src("AIBrain.Candidates.cs");
        Program.Check(cands.Contains("if (candidate.kind == \"dig\" && candidate.exploreDig == 0 && !candidate.digBlind)") && cands.Contains("if (c.kind == \"dig\" && c.digEdgeOk == null && c.exploreDig == 0) PlanC(server, player, c.tile, out _);") && cands.Contains("if (c.kind == \"dig\" && c.exploreDig == 0 && !c.digBlind)")
            && !cands.Contains("if (candidate.kind == \"dig\")\n") && !cands.Contains("if (candidate.kind == \"dig\")\r\n"), "EXJ wiring: the build makes no route plan for the map verdict's dig choices (every other dig choice keeps its plan, edge fact and hazard fact)");
        Program.Check(judge.Contains("if (edgeRule && AIEdge.AnyPlanActive && AIEdge.OpensEdge(t)) return default;") && judge.Contains("bool edgeRule = true;") && judge.Contains("edgeRule = false;") && judge.Contains("if (h > 0 && AIWallData.RiskText(server, wallObj) != \"\") h = 0;") && judge.Contains("digEdgeOk = new List<int2>()"), "EXJ wiring: with no plan in the build, the way never crosses a wall of the base's edge or an explosive wall, and the dig walk stops at an edge wall");
        Program.Check(judge.Contains("return AIWayLayer.Choices.SkipSource(k, d.Target.X, d.Target.Y, AIBrain.MoveScriptInCharge);") && judge.Contains("if (!wantExplore || (cur is TunnelSkill ts && !ts.IsFastWalk) || !canMine) return;"), "EXJ wiring: a dig the failure memory leaves out gives its place to the next; none without a pick or while a dig runs (검수 1 고칠 것 6)");
        Program.Check(explore.Contains("if (AIExploreJudge.DigsOffered(Goal.kind == GoalKind.Explore, digOutWhy != null))") && explore.IndexOf("JudgeDigs(digOutWhy != null || AIBrain.MoveScriptWayOut);", StringComparison.Ordinal) < explore.IndexOf("foreach (var step in DigOutSteps(digOutTargetWhy, digOutWhy != null)) yield return step;", StringComparison.Ordinal)
            && !explore.Contains("if (lDigExplore.Exists(c => c.exploreDig != 0)) yield break;")
            && explore.Contains("foreach (var c in lDigExplore) if (c.exploreDig != 0) tried.Add((c.tile.x, c.tile.y, MoveBlindRules.ClusterTiles));"),
            "EXJ wiring: the judge runs before DigOutSteps, which coexists with judge digs while seeding tried clusters to avoid duplicates");
        Program.Check(loop.IndexOf("ExploreArrange(candidates);", StringComparison.Ordinal) > loop.IndexOf("AIFieldChoices.ExitsFirst(candidates,", StringComparison.Ordinal) && loop.IndexOf("ExploreArrange(candidates);", StringComparison.Ordinal) < loop.IndexOf("NoProgressSurface(candidates);", StringComparison.Ordinal)
            && np.Contains("AIExploreJudge.Arrange(candidates, c => c.exploreExit, c => c.exploreDig);"), "EXJ wiring: the order step runs after the exits were brought forward and before the watch's own ordering");
        Program.Check(travel.Contains("internal static bool JudgeExits => AIBrain.Goal.kind == GoalKind.Explore || AIBrain.MoveScriptInCharge;") && travel.Contains("if (v.Judged) facts = (current ? \"지금 가는 출구. \" : \"\") + AIExploreJudge.ExitText(v, gateSteps);")
            && travel.Contains("return look.Exit(e.Gate, c => area.Contains(c), area.Index + 1);") && travel.Contains("Judge(at).Exit(next, c => c.Equals(at))"), "EXJ wiring: the exit texts of an exploration goal carry the verdict (a space's exit: not back through that space; a corridor way: not back over the character's cell)");
        Program.Check(travel.Contains("if (j.Look != null && j.Rev == s.MapRev && j.EdgeVer == edgeVer && j.NoNewGen == nonewGen && j.At.Equals(at)) return j.Look;") && travel.Contains("slot.Look = AIExploreJudge.LookFrom(at, s.Grid, AIExploreJudge.Radius, TestOnlyNothingNew);") && !travel.Contains("StoodZone") && !travel.Contains("VisitedCount") && !NoProgressTests.Src("AIMemory.cs").Contains("StoodZone") && !File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIExploreJudge.cs")).Contains("stood(") && System.Text.RegularExpressions.Regex.Matches(travel, @"s\.MapRev\+\+").Count == 3, "EXJ wiring: the look is made again only when the map or the cell changed (the map's three write places count); it reads the observed map alone — no stood-on memory");
        Program.Check(NoProgressTests.Src("AIActions.cs").Contains("[\"dig\"] = new AIAction { Make = c => new TunnelSkill(c.tile, c.digWall, c.digOpenEnough, c.targetLabel)"), "EXJ wiring: a dig choice starts the dig walk to its tile");

        // EXJ-DEST-1: opposite-side 1-tile dig (-1,0) from (0,0) toward (20,0) loses to forward 3-wall dig (10,0).
        var destDigs1 = new List<AIExploreJudge.Dig>
        {
            new AIExploreJudge.Dig { Target = C(-1, 0), Walls = 1, Steps = 2, TotalHits = 2, New = true },
            new AIExploreJudge.Dig { Target = C(10, 0), Walls = 3, Steps = 10, TotalHits = 18, New = true },
        };
        var pickedDest1 = AIExploreJudge.Pick(destDigs1, wayOut: false, walkNew: false, toward: (20, 0), from: (0, 0));
        Program.Check(AIExploreJudge.IsOppositeDig(-1, 0, 20, 0, 0, 0) && !AIExploreJudge.IsOppositeDig(10, 0, 20, 0, 0, 0)
            && pickedDest1.Count == 2 && pickedDest1[0].Target.Equals(C(10, 0)),
            $"EXJ-DEST-1: 1-tile opposite dig loses to forward wall dig: first={pickedDest1[0].Target}");

        // EXJ-DEST-2: both forward from (0,0) toward (22,0): cheap 1-wall (3,0, 1.5s -> 20.125) beats expensive 4-wall (4,0, 10s -> 25.5).
        int cmp2 = AIExploreJudge.CompareDigToward(3f, 0f, 1.5f, 1, 3, 4f, 0f, 10f, 4, 4, 22f, 0f, 0f, 0f, hasFrom: true);
        Program.Check(cmp2 < 0, $"EXJ-DEST-2: balanced distance+cost prefers cheap forward wall over 1-tile nearer heavy wall: cmp={cmp2}");

        // EXJ-DEST-3: ExploreStep direction tier beats DigNew/DigOut vs Blind; same tier keeps DigNew > DigOut > Blind and compares DigOut by CompareDigToward.
        var P3 = MoveRunParams.Default;
        var stDirBlind = new MoveRunState(611);
        var rDirBlind = new List<MoveRow>
        {
            new MoveRunRow { Kind = "dig", Key = "dig:-2,0", ExKey = "dig:-2,0", X = -2, Y = 0, DigMark = AIExploreJudge.DigNew, EstSeconds = 1.5f },
            new MoveRunRow { Kind = "dig", Key = "dig:-3,0", ExKey = "dig:-3,0", X = -3, Y = 0, DigMark = AIExploreJudge.DigOut, EstSeconds = 1.5f },
            new MoveRunRow { Kind = "dig", Key = "dig:8,0", ExKey = "dig:8,0", X = 8, Y = 0, Blind = true, EstSeconds = 5f },
            new MoveRunRow { Kind = "wait", Key = "wait", ExKey = "wait" },
        };
        var pDirBlind = stDirBlind.Decide(rDirBlind, new MoveRunFacts { Step = GoalKind.Goto, Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100, HasDest = true, DestX = 20f, DestY = 0f }, P3);
        var stSameTier = new MoveRunState(612);
        var rSameTier = new List<MoveRow>
        {
            new MoveRunRow { Kind = "dig", Key = "dig:12,0", ExKey = "dig:12,0", X = 12, Y = 0, Blind = true, EstSeconds = 2f },
            new MoveRunRow { Kind = "dig", Key = "dig:6,0", ExKey = "dig:6,0", X = 6, Y = 0, DigMark = AIExploreJudge.DigOut, EstSeconds = 2f },
            new MoveRunRow { Kind = "dig", Key = "dig:4,0", ExKey = "dig:4,0", X = 4, Y = 0, DigMark = AIExploreJudge.DigNew, EstSeconds = 2f },
            new MoveRunRow { Kind = "wait", Key = "wait", ExKey = "wait" },
        };
        var pSameTier1 = stSameTier.Decide(rSameTier, new MoveRunFacts { Step = GoalKind.Goto, Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100, HasDest = true, DestX = 20f, DestY = 0f }, P3);
        var stSameTierOut = new MoveRunState(613);
        var rSameTierOut = new List<MoveRow>
        {
            new MoveRunRow { Kind = "dig", Key = "dig:12,0", ExKey = "dig:12,0", X = 12, Y = 0, Blind = true, EstSeconds = 2f },
            new MoveRunRow { Kind = "dig", Key = "dig:4,0", ExKey = "dig:4,0", X = 4, Y = 0, DigMark = AIExploreJudge.DigOut, EstSeconds = 12f },
            new MoveRunRow { Kind = "dig", Key = "dig:3,0", ExKey = "dig:3,0", X = 3, Y = 0, DigMark = AIExploreJudge.DigOut, EstSeconds = 1.5f },
            new MoveRunRow { Kind = "wait", Key = "wait", ExKey = "wait" },
        };
        var pSameTier2 = stSameTierOut.Decide(rSameTierOut, new MoveRunFacts { Step = GoalKind.Goto, Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100, HasDest = true, DestX = 22f, DestY = 0f }, P3);
        Program.Check(pDirBlind.Index == 2 && pDirBlind.Rule == "M-못본곳파기"
            && pSameTier1.Index == 2 && pSameTier1.Rule == "M-목적지쪽파기"
            && pSameTier2.Index == 2 && pSameTier2.Rule == "M-목적지쪽파기",
            $"EXJ-DEST-3: forward Blind beats opposite DigNew/DigOut; same tier preserves DigNew > DigOut > Blind and compares DigOut by cost: p1={pDirBlind.Index}/{pDirBlind.Rule} p2={pSameTier1.Index}/{pSameTier1.Rule} p3={pSameTier2.Index}/{pSameTier2.Rule}");

        // EXJ-DEST-4 (Gather invariance): from == null preserves pure squared-distance ordering regardless of dig cost.
        var gatherDigs = new List<AIExploreJudge.Dig>
        {
            new AIExploreJudge.Dig { Target = C(3, 0), Walls = 1, Steps = 3, TotalHits = 2, New = true },
            new AIExploreJudge.Dig { Target = C(4, 0), Walls = 4, Steps = 4, TotalHits = 40, New = true },
        };
        var pickedGather = AIExploreJudge.Pick(gatherDigs, wayOut: false, walkNew: false, toward: (22, 0), from: null);
        Program.Check(pickedGather.Count == 2 && pickedGather[0].Target.Equals(C(4, 0)),
            $"EXJ-DEST-4 (Gather invariance): from=null keeps pure squared distance order: first={pickedGather[0].Target}");

        // EXJ-DEST-5: with toward+from, forward DigOut is not crowded out by two opposite DigNew candidates before DigChoices cap.
        var mixDirDigs = new List<AIExploreJudge.Dig>
        {
            new AIExploreJudge.Dig { Target = C(-2, 0), Walls = 1, Steps = 2, TotalHits = 2, New = true },
            new AIExploreJudge.Dig { Target = C(-3, 0), Walls = 1, Steps = 3, TotalHits = 2, New = true },
            new AIExploreJudge.Dig { Target = C(8, 0), Walls = 2, Steps = 8, TotalHits = 6, New = false },
        };
        var pickedDirOut = AIExploreJudge.Pick(mixDirDigs, wayOut: true, walkNew: false, toward: (20, 0), from: (0, 0));
        var pickedDirOutNoWayOut = AIExploreJudge.Pick(mixDirDigs, wayOut: false, walkNew: false, toward: (20, 0), from: (0, 0));
        Program.Check(pickedDirOut.Count == 2 && pickedDirOut[0].Target.Equals(C(8, 0))
            && pickedDirOutNoWayOut.Count == 2 && pickedDirOutNoWayOut[0].Target.Equals(C(8, 0)),
            $"EXJ-DEST-5: forward DigOut beats opposite DigNew before DigChoices cap: wayOutFirst={pickedDirOut[0].Target} noWayOutFirst={pickedDirOutNoWayOut[0].Target}");
    }
}
