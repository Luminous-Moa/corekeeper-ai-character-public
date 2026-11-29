// VisionSim — 기지 비전 설계 시뮬 (2026-11-22 줄설계 재설계서 3절, offline):
//   VisionSim prep  <case-dir> <out-dir>                      turn1.png · space.txt · space.json · turn1-prompt.txt
//   VisionSim apply <case-dir> <answer.txt> <out-dir> <turn>   turn<N>-result.png · turn<N>-summary.txt · turn<N>-result.json,
//                                                               and for turn 1 turn2-prompt.txt
//   VisionSim game  <case-dir> <answer.txt> <out-dir> <turn>   3판 7절 증명 1 (--engine game): the answer read by the mod's own code —
//                                                               AIBasePlanRules.Check (rows laid as slots, 4.0 cuts, warnings with whose),
//                                                               AIBasePlanMap.ResultMap · Applied · Turn2Text — as BasePlanTool --base-plan-check:
//                                                               turn<N>-game.json · turn<N>-game-summary.txt · turn<N>-game-result-map.txt ·
//                                                               turn<N>-game-result.png, and turn2-game-prompt.txt when turn 2 is asked
// The case is a Tools/core-tests base_plan case (case.json + area-input.json), read as BasePlanTool reads it (base_plan only).
// The apply is plain (the Filler is not reworked yet): zones painted, each row laid from→to with no gap (a tile of the row's zone,
// free ground · floor, not path, not another row's aisle, not taken, its front tile walkable), the rest cut; the fronts are aisles;
// N2 (a chest within 10 tiles of each station) and the needs warned.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

public static class VisionSim
{
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
    static string I(int v) => v.ToString(CultureInfo.InvariantCulture);

    public static int Main(string[] args)
    {
        try
        {
            if (args.Length == 3 && args[0] == "prep") return Prep(args[1], args[2]);
            if (args.Length == 5 && args[0] == "apply") return Apply(args[1], args[2], args[3], int.Parse(args[4], CultureInfo.InvariantCulture));
            if (args.Length == 5 && args[0] == "game") return Game(args[1], args[2], args[3], int.Parse(args[4], CultureInfo.InvariantCulture));
            Console.Error.WriteLine("usage: VisionSim prep <case-dir> <out-dir> | apply|game <case-dir> <answer.txt> <out-dir> <turn>");
            return 2;
        }
        catch (Exception e) { Console.Error.WriteLine("VisionSim: " + e); return 1; }
    }

    // ------------------------------------------------------------------ the case (BasePlanTool.Load, base_plan part)

    sealed class Case { public string Name = ""; public BasePlanInput In; public int FarmTotal; public Dictionary<string, object> J; }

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
        var c = new Case { Name = Path.GetFileName(Path.GetFullPath(dir).TrimEnd('\\', '/')) };
        c.J = ExpJson.Parse(File.ReadAllText(Path.Combine(dir, "case.json"), Encoding.UTF8)) as Dictionary<string, object>;
        if (c.J == null || ExpJson.GetS(c.J, "kind") != "base_plan") throw new InvalidDataException($"{dir}/case.json: not a base_plan case");
        string areaFile = Path.GetFullPath(Path.Combine(dir, ExpJson.GetS(c.J, "area") is string af && af != "" ? af : "area-input.json"));
        string text = File.ReadAllText(areaFile, Encoding.UTF8);
        if (!AreaInput.TryRead(text, out var a, out string why)) throw new InvalidDataException($"{areaFile}: not area-input v1 ({why})");
        var input = new BasePlanInput { Area = a, Members = ExpJson.GetI(c.J, "members", 3), Signal = ExpJson.GetS(c.J, "signal") };
        input.DigFacts = ExpJson.GetS(c.J, "dig_facts") == "none" ? null
            : new BaseDigFacts { Ledger = new AIPlacedWalls(), MadeTileset = ts => false, WallData = ts => ((int, int)?)(50, 0), Explosive = ts => false, BestDamage = 25 };
        if (c.J.TryGetValue("ledger", out var lv) && lv is List<object> ll && input.DigFacts != null)
            foreach (var p in ll.OfType<List<object>>()) if (p.Count == 2) input.DigFacts.Ledger.Note((int)(double)p[0], (int)(double)p[1], "WallDirtBlock", "Gemini", 1, new[] { (a.baseX, a.baseY) });
        var dump = ExpJson.GetO(ExpJson.Parse(text) as Dictionary<string, object>, "dump");
        input.CraftableCatalog = ExpJson.GetI(c.J, "craftable_catalog", dump != null ? ExpJson.GetI(dump, "craftable_catalog", -1) : 543);
        var range = ExpJson.GetO(c.J, "range");
        if (range != null)
        {
            input.Range = new HashSet<(int x, int y)>();
            var zones = ExpJson.GetSA(range, "zones");
            if (zones.Count > 0) foreach (var t in AIBaseAreaRules.Range(AIBaseAreaMap.Build(a), zones).Inside) input.Range.Add(t);
            foreach (var r in Rects(range.TryGetValue("rects", out var rr) ? rr : null))
                for (int x = r.x1; x <= r.x2; x++) for (int y = r.y1; y <= r.y2; y++) input.Range.Add((x, y));
        }
        if (c.J.TryGetValue("to_place", out var tp) && tp is List<object> tl)
            foreach (var p in tl.OfType<List<object>>()) if (p.Count == 3 && p[0] is string s) input.ToPlace.Add((s, (int)(double)p[1], (int)(double)p[2]));
        input.FarmLines.AddRange(ExpJson.GetSA(c.J, "farm_lines"));
        input.HostNotes.AddRange(ExpJson.GetSA(c.J, "notes"));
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
        c.FarmTotal = ExpJson.GetI(c.J, "farm_total", 0);
        input.Move = c.J.TryGetValue("move", out var mvv) && mvv is bool mvb && mvb;   // 3판: "near" is gone (the near fill removed)
        // 3판 2.3 · 3.1-2 (as BasePlanTool.Load): the main base's own judgement unless "for_main_base": false; "situation" or "redesign": true
        // is the host's '설계 다시'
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
        c.In = input;
        return c;
    }

    // ------------------------------------------------------------------ turn 1

    const string Intro =
        "너는 Core Keeper 월드에서 AI 멤버들이 같이 쓰는 본 기지를, 사람이 짓듯 반듯하고 쓰기 편하게 설계한다.\n" +
        "첨부한 그림 photo1은 기지 범위 둘레를 위에서 본 지도다. 작은 사각형 한 칸이 월드 한 칸이고, 위쪽이 큰 y(북), 오른쪽이 큰 x(동)다. " +
        "그림 가장자리 숫자는 5칸마다의 월드 좌표다. 그림으로 전체 모양·넓이·동선·균형을 보고, 정확한 좌표는 아래 [공간 표]에서 가져온다(그림에서 칸을 세지 않는다).\n";

    const string Colors1 =
        "[그림 색] 진갈색 자연 벽(캘 수 있음) · 짙은 회색 캐지 않는 벽 · 연베이지 땅 · 갈색 일군 땅 · 연회색 깐 바닥 · 파랑 물 · 주황 용암 · 보라 문(D) · 빗금 회색 기지 범위 밖 · 검정 안 보이는 곳\n" +
        "         물건: 갈색 W 시설 · 초록 C 상자 · 빨강 K 솥 · 노랑 T 조명 · 회색 그 밖의 물체 · 청록 CORE 코어 · 하늘색 WP 웨이포인트 · 분홍 B 기지 지점\n" +
        "[그림 라벨] 파란 테두리 R* 열린 공간(가장 큰 빈 직사각) · 자홍 칠 L* 벽면 줄(자홍 막대가 벽 쪽) · 초록 테두리 F* 밭 후보\n";

    const string Principles =
        "[사람식 설계 원칙]\n" +
        "- 기지 지점·코어·웨이포인트를 기준으로 곧은 주 통로(path, 폭 2칸 정도)를 두고, 작업실(craft)·창고(store)·밭(farm)을 그 통로에 맞붙은 반듯한 직사각으로 둔다.\n" +
        "- 같은 종류 시설은 빈칸 없이 한 줄로 붙인다(작업대끼리, 화로끼리, 상자끼리). 줄 앞(front)에는 1칸 이상 통로를 남긴다. 벽면 줄(L*)에 등을 대면 가장 깔끔하다.\n" +
        "- 상자는 작업대마다 짝으로 끼워 넣지 않는다. 창고(store)에 상자 줄로 따로 모으거나, 시설 줄 끝에 바로 이어 붙인다. 제작 시설에서 10칸 안에 상자 자리가 있어야 그 상자의 재료를 쓴다.\n" +
        "- 두 줄을 마주 보게 놓을 때는 사이에 1~2칸 통로를 둔다. 한 칸짜리 막다른 틈을 만들지 않는다.\n" +
        "- 밭은 반듯한 직사각 블록(가능하면 5×5 단위)으로, 음식 상자·솥 가까이 둔다.\n" +
        "- 지금 놓인 물건은 되도록 그대로 두고 그 둘레로 짠다. 꼭 옮길 것만 moves에 넣는다.\n";

    const string RowsSpec =
        "[rows — 배치 줄]\n" +
        "rows는 시설·상자를 빈칸 없이 놓을 곧은 줄이다. 스크립트가 from부터 to까지 한 칸에 하나씩 놓고, 각 칸의 front 쪽 한 칸은 통로로 비워 둔다.\n" +
        "- zone: 그 줄이 속한 구역 id(craft 또는 store 종류). 줄의 모든 칸은 그 구역 rects 안에 있어야 한다.\n" +
        "- kind: craft 구역은 \"make\"(작업대·모루·수리대) · \"smelt\"(화로) · \"cook\"(요리솥) · \"station\"(그 밖의 시설), store 구역은 \"chest\"(상자).\n" +
        "- from, to: [x, y] 월드 칸 좌표. 가로 한 줄(같은 y) 또는 세로 한 줄(같은 x)만. 대각선은 버려진다.\n" +
        "- front: \"N\"(y+1) · \"S\"(y-1) · \"E\"(x+1) · \"W\"(x-1). 사람이 서서 쓰는 앞 방향. 가로 줄은 N/S, 세로 줄은 E/W. 앞 칸은 걸을 수 있는 칸이어야 한다.\n" +
        "- [사실]의 '앞으로 놓을 시설'이 들어갈 줄과, 상자 줄을 꼭 둔다. 놓을 것보다 1~3칸 넉넉하게 잡는다.\n";

    const string Answer1 =
        "답은 JSON 하나만:\n" +
        "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[x1,y1,x2,y2]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[x1,y1,x2,y2]]},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[x1,y1,x2,y2]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[x1,y1,x2,y2]]}],\n" +
        " \"rows\":[{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[x,y],\"to\":[x,y],\"front\":\"S\"},{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[x,y],\"to\":[x,y],\"front\":\"S\"}],\n" +
        " \"slots\":[],\"digs\":[{\"for\":\"farm1\",\"rects\":[[x1,y1,x2,y2]],\"user_walls\":true}],\"moves\":[{\"n\":1,\"to\":\"craft\",\"why\":\"한 문장\"}],\"keep\":false,\"why\":\"한두 문장\"}\n" +
        "예: {\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-5,-5,-1,-2]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[2,-4,6,-2]]},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-3,-9,2,-7]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[0,-6,1,-2]]}]," +
        "\"rows\":[{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[-5,-2],\"to\":[-2,-2],\"front\":\"S\"},{\"zone\":\"craft\",\"kind\":\"smelt\",\"from\":[-5,-5],\"to\":[-3,-5],\"front\":\"N\"},{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[2,-2],\"to\":[6,-2],\"front\":\"S\"}]," +
        "\"slots\":[],\"digs\":[],\"moves\":[],\"keep\":false,\"why\":\"중앙 2칸 통로 서쪽에 작업실(북벽 제작대 줄·남벽 화로 줄), 동쪽에 창고(북벽 상자 줄), 남쪽에 밭.\"}\n";

    // the existing prompt's rules that still hold (rev 3), and its [사실]
    static (string rules, string facts) FromPrompt(string p)
    {
        var lines = p.Replace("\r", "").Split('\n');
        var rules = new StringBuilder("[규칙]\n");
        int i = 0;
        for (; i < lines.Length; i++)
        {
            string l = lines[i];
            if (l.StartsWith("답은 JSON")) break;
            if (i < 2) continue;   // the intro and the [지도] counting lines
            if (l.StartsWith("- 쓰기 편하게") || l.StartsWith("- 작업대·상자·화로와") || l.StartsWith("- 시설·상자 자리는")) continue;
            if (l.StartsWith("구역은 직사각형")) l = "구역은 직사각형 [x1,y1,x2,y2](양끝 포함, 월드 칸 좌표)로 준다. 한 구역에 직사각형 4개까지.";
            rules.Append(l).Append('\n');
        }
        var facts = new StringBuilder();
        bool on = false;
        foreach (var l in lines)
        {
            if (l.StartsWith("[사실]")) on = true;
            else if (l.StartsWith("[범례]") || l.StartsWith("[지도]")) on = false;
            if (on) facts.Append(l).Append('\n');
        }
        return (rules.ToString(), facts.ToString().TrimEnd() + "\n");
    }

    static string Turn1Prompt(BasePlanGrid g, PlanSpace s)
    {
        var (rules, facts) = FromPrompt(AIBasePlanMap.Prompt(g));
        return Intro + Colors1 + "\n" + Principles + "\n" + rules + "\n" + RowsSpec + "\n" + Answer1 + "\n" + facts + "\n" + s.Table();
    }

    // --input text (the contrast run): the same prompt with the game's text map (AIBasePlanMap.MapText, the base_plan map of today)
    // in place of the picture
    const string IntroText =
        "너는 Core Keeper 월드에서 AI 멤버들이 같이 쓰는 본 기지를, 사람이 짓듯 반듯하고 쓰기 편하게 설계한다.\n" +
        "아래 [지도]는 기지 범위 둘레를 위에서 본 글 지도다. 줄 앞 숫자가 그 줄의 y(위 줄이 큰 y, 북), 맨 윗줄 숫자는 x의 끝자리다. x는 [지도] 줄의 첫 x부터 한 칸에 1씩 센다(오른쪽이 큰 x, 동). " +
        "지도로 전체 모양·넓이·동선·균형을 보고, 정확한 좌표는 아래 [공간 표]에서 가져온다(지도에서 칸을 세지 않는다).\n";

    static string TableText(PlanSpace s) => s.Table().Replace("좌표는 월드 칸 좌표이고 그림의 라벨과 같다. 줄·구역 좌표는 그림에서 세지 말고 이 표에서 가져온다.", "좌표는 월드 칸 좌표다. 줄·구역 좌표는 지도에서 칸을 세지 말고 이 표에서 가져온다.");

    static string Turn1Text(BasePlanGrid g, PlanSpace s)
    {
        var (rules, facts) = FromPrompt(AIBasePlanMap.Prompt(g));
        return IntroText + "\n" + Principles + "\n" + rules + "\n" + RowsSpec + "\n" + Answer1 + "\n" + facts + "\n" + AIBasePlanMap.MapText(g) + "\n" + TableText(s);
    }

    // --prompt min (사용자 결정 2026-11-22: "금지 규칙 같은 건 전부 빼고, 배치는 llm 지능에 맡긴다. 배치할 때 필요한 정보만 준다"):
    // no principles and no must/must-not lines — the map and how to read it, the game's facts, the answer's form, [사실], the table
    const string MinIntro =
        "AI 멤버들과 호스트가 같이 쓰는 본 기지를 설계한다.\n" +
        "아래 [지도]는 기지 범위 둘레를 위에서 본 글 지도다. 줄 앞 숫자가 그 줄의 y(위 줄이 큰 y, 북), 맨 윗줄 숫자는 x의 끝자리다. x는 [지도] 줄의 첫 x부터 한 칸에 1씩 센다(오른쪽이 큰 x, 동). " +
        "[공간 표]에 열린 공간(R)·벽면 줄(L)·밭 후보(F)의 월드 좌표가 있다.\n";

    const string MinFacts =
        "[게임 사실]\n" +
        "- 작업대·화로 같은 제작 시설은 10칸 안에 있는 상자의 재료를 쓸 수 있다.\n" +
        "- 밭은 땅(. , d p g) 칸에 괭이질해서 만든다. 레일(r)·깐 바닥(=)·문(D)에서 2칸 안 칸과 물체가 있는 칸은 밭이 되지 않는다.\n" +
        "- 시설·상자 자리는 땅·깐 바닥 칸에 생긴다. 기지 지점과 그 4방, 문 둘레 1칸, 물·레일·스폰 받침(N) 칸에는 생기지 않는다.\n" +
        "- 기지 범위 밖(x) 칸에 준 구역·줄은 잘린다.\n" +
        "- 문(D, [사실]의 문 줄)은 누가 달았든 지나갈 수 있다.\n" +
        "- 숫자·소문자 벽(자연 재료)은 캘 수 있다. U·B 벽(사람이 놓았을 수 있는 벽)은 digs의 user_walls가 true일 때 캐진다. H·S·f는 캐지지 않는다. " +
        "캘 칸은 기지 안 열린 칸에서 4방으로 이어질 때 캐진다. ?·지도 끝, 기지 밖 바닥·물건·밭과 맞닿은 한 겹, 레일 옆·물·용암 옆 벽, 문·레일·깐 바닥·물체는 캐지지 않는다. 다 캔 뒤 넓힌 범위 둘레는 스크립트가 막는다.\n" +
        "- 이미 있는 물건(W C K T *)은 [사실]의 번호로 가리킨다. '사람 또는 모름' 물건은 옮기기 전에 스크립트가 호스트에게 묻는다. '옮길 수 없음'이 붙은 물건은 옮겨지지 않는다.\n";

    const string MinAnswer =
        "[답 형식] JSON 하나로 쓴다.\n" +
        "- zones: 구역 목록. 구역마다 id, kind, rects. kind는 craft(작업대·화로 같은 시설을 둘 곳) · store(상자를 둘 곳) · farm(밭) · path(비워 둘 길). rects는 직사각형 [x1,y1,x2,y2](양끝 포함, 월드 칸 좌표) 목록이고, 한 구역에 4개까지 읽는다.\n" +
        "- rows: 시설·상자를 놓을 곧은 줄 목록. 스크립트가 from부터 to까지 한 칸에 하나씩 놓고, 각 칸의 front 쪽 한 칸을 통로로 비워 둔다. " +
        "zone은 줄이 속한 구역 id(craft 또는 store 종류)이고, 줄의 칸은 그 구역 rects 안 칸일 때 놓인다. kind는 craft 구역에서 \"make\"(작업대·모루·수리대) · \"smelt\"(화로) · \"cook\"(요리솥) · \"station\"(그 밖의 시설), store 구역에서 \"chest\"(상자). " +
        "from·to는 [x, y]이고 가로 한 줄(같은 y)이나 세로 한 줄(같은 x)로 쓴다. front는 \"N\"(y+1) · \"S\"(y-1) · \"E\"(x+1) · \"W\"(x-1)이고 가로 줄은 N/S, 세로 줄은 E/W로 쓴다. front 칸이 걸을 수 있는 칸일 때 놓인다. [사실]의 '앞으로 놓을 시설'은 kind가 맞는 줄에 놓인다.\n" +
        "- slots: 특정 칸에 특정 시설을 둘 때 {\"item\":\"Workbench\",\"x\":0,\"y\":0}(앵커 = 왼쪽 아래 칸). 없으면 [].\n" +
        "- digs: 캘 곳 {\"for\":구역 id,\"rects\":[[x1,y1,x2,y2]],\"user_walls\":true|false}. 한 답에서 80칸까지 캔다. 캔 칸을 구역으로 쓸 때는 그 구역 rects에도 같은 칸을 넣는다.\n" +
        "- moves: 옮길 물건 {\"n\":[사실]의 번호,\"to\":구역 id,\"why\":\"한 문장\"}. 한 답에 3개까지 읽는다.\n" +
        "- keep: 앞 설계를 그대로 둘 때 true. why: 한두 문장.\n" +
        "예: {\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-5,-5,-1,-2]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[2,-4,6,-2]]},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-3,-9,2,-7]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[0,-6,1,-2]]}]," +
        "\"rows\":[{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[-5,-2],\"to\":[-2,-2],\"front\":\"S\"},{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[2,-2],\"to\":[6,-2],\"front\":\"S\"}]," +
        "\"slots\":[],\"digs\":[],\"moves\":[],\"keep\":false,\"why\":\"한두 문장\"}\n";

    static string TableMin(PlanSpace s) => s.Table()
        .Replace("좌표는 월드 칸 좌표이고 그림의 라벨과 같다. 줄·구역 좌표는 그림에서 세지 말고 이 표에서 가져온다.", "좌표는 월드 칸 좌표다.")
        .Replace("벽면 줄(L, 등 뒤가 벽이고 앞이 열린 곧은 칸 줄 — 시설·상자를 빈칸 없이 한 줄로 놓기 좋은 곳):", "벽면 줄(L, 등 뒤가 벽이고 앞이 열린 곧은 칸 줄):");

    static string Turn1TextMin(BasePlanGrid g, PlanSpace s)
    {
        var (_, facts) = FromPrompt(AIBasePlanMap.Prompt(g));
        return MinIntro + "\n" + MinFacts + "\n" + MinAnswer + "\n" + facts + "\n" + AIBasePlanMap.MapText(g) + "\n" + TableMin(s);
    }

    const string ResultLegend =
        "[결과 지도 범례] 1턴 [지도]의 기호 위에 네 초안을 얹었다: M 작업대류 · F 화로 · Q 솥 · Z 그 밖의 시설 · V 상자 (줄에서 실제로 놓인 자리) · : 줄 앞 통로 · X 잘린 칸(놓이지 못한 줄 칸) · g 캘 칸\n" +
        "               빈 땅·바닥 위 구역: + craft · & store · \" farm · _ path (다른 기호는 1턴 [지도]와 같다)\n";

    static string ResultMap(BasePlanGrid g, PlanOverlay ov)
    {
        var rg = new BasePlanGrid { In = g.In, Sym = (char[])g.Sym.Clone(), Main = g.Main, HasBand = g.HasBand, Band = g.Band, BandWhy = g.BandWhy };
        void Put(int x, int y, char c) { if (g.A.In(x, y)) rg.Sym[g.Idx(x, y)] = c; }
        foreach (var z in ov.ZoneTiles)
        {
            char c = g.At(z.x, z.y);
            if (AIBasePlanSpace.Floor(c)) Put(z.x, z.y, z.kind == "craft" ? '+' : z.kind == "store" ? '&' : z.kind == "farm" ? '"' : z.kind == "path" ? '_' : c);
        }
        foreach (var t in ov.Digs) Put(t.x, t.y, 'g');
        foreach (var t in ov.Aisles) Put(t.x, t.y, ':');
        foreach (var sl in ov.Slots) Put(sl.x, sl.y, sl.mark == 'W' ? 'M' : sl.mark == 'F' ? 'F' : sl.mark == 'K' ? 'Q' : sl.mark == 'C' ? 'V' : 'Z');
        foreach (var t in ov.Cuts) Put(t.x, t.y, 'X');
        var sb = new StringBuilder();
        var m = g.Main;
        sb.Append($"[결과 지도] x={m.x0}..{m.x1}, y={m.y0}..{m.y1} (윗줄이 큰 y, 줄 앞 숫자 = y, 맨 윗줄 숫자 = x의 끝자리)\n");
        sb.Append(AIBasePlanMap.Rows(rg, m));
        if (g.HasBand) { var b = g.Band; sb.Append($"[넓힐 쪽 띠] x={b.x0}..{b.x1}, y={b.y0}..{b.y1}\n").Append(AIBasePlanMap.Rows(rg, b)); }
        return sb.ToString();
    }

    static int Prep(string caseDir, string outDir)
    {
        var c = Load(caseDir);
        var g = AIBasePlanMap.Build(c.In);
        var s = AIBasePlanSpace.Read(g);
        Directory.CreateDirectory(outDir);
        File.WriteAllBytes(Path.Combine(outDir, "turn1.png"), AIBasePlanPng.Turn1(g, s));
        File.WriteAllText(Path.Combine(outDir, "space.txt"), s.Table(), Utf8);
        File.WriteAllText(Path.Combine(outDir, "space.json"), s.Json(), Utf8);
        File.WriteAllText(Path.Combine(outDir, "turn1-prompt.txt"), Turn1Prompt(g, s), Utf8);
        File.WriteAllText(Path.Combine(outDir, "turn1-prompt-text.txt"), Turn1Text(g, s), Utf8);
        File.WriteAllText(Path.Combine(outDir, "turn1-prompt-text-min.txt"), Turn1TextMin(g, s), Utf8);
        Console.WriteLine($"VISION PREP OK: {c.Name} rooms {s.Rooms.Count} lines {s.Lines.Count} farms {s.Farms.Count} box [{I(s.Box.x0)},{I(s.Box.y0)},{I(s.Box.x1)},{I(s.Box.y1)}]");
        return 0;
    }

    // ------------------------------------------------------------------ the plain apply

    static readonly int[] DX = { 0, 0, 1, -1 }, DY = { 1, -1, 0, 0 };
    static int FrontK(string f) => f == "N" ? 0 : f == "S" ? 1 : f == "E" ? 2 : f == "W" ? 3 : -1;
    static char MarkOf(string kind) => kind == "make" ? 'W' : kind == "smelt" ? 'F' : kind == "cook" ? 'K' : kind == "station" ? 'S' : kind == "chest" ? 'C' : '\0';
    static string RowKindOf(string item)
    {
        string i = item ?? "";
        if (i.IndexOf("Chest", StringComparison.OrdinalIgnoreCase) >= 0) return "chest";
        if (i.IndexOf("Furnace", StringComparison.OrdinalIgnoreCase) >= 0 || i.IndexOf("Smelter", StringComparison.OrdinalIgnoreCase) >= 0) return "smelt";
        if (i.IndexOf("CookingPot", StringComparison.OrdinalIgnoreCase) >= 0) return "cook";
        if (i.IndexOf("WorkBench", StringComparison.OrdinalIgnoreCase) >= 0 || i.IndexOf("Anvil", StringComparison.OrdinalIgnoreCase) >= 0 || i.IndexOf("Repair", StringComparison.OrdinalIgnoreCase) >= 0) return "make";
        return "station";
    }

    static Dictionary<string, object> ParseAnswer(string raw, out string error)
    {
        error = "";
        string t = raw ?? "";
        int a = t.IndexOf('{'), b = t.LastIndexOf('}');
        if (a < 0 || b < a) { error = "JSON 없음"; return null; }
        var j = ExpJson.Parse(t.Substring(a, b - a + 1)) as Dictionary<string, object>;
        if (j == null) error = "JSON을 읽지 못함";
        return j;
    }

    static (int x, int y)? Pt(object o) => o is List<object> p && p.Count == 2 && p[0] is double a && p[1] is double b ? ((int)a, (int)b) : ((int, int)?)null;

    static int Apply(string caseDir, string answerFile, string outDir, int turn)
    {
        var c = Load(caseDir);
        var g = AIBasePlanMap.Build(c.In);
        var s = AIBasePlanSpace.Read(g);
        var a = g.A;
        Directory.CreateDirectory(outDir);
        string raw = File.Exists(answerFile) ? File.ReadAllText(answerFile, Encoding.UTF8) : "";
        var j = ParseAnswer(raw, out string err);
        var ov = new PlanOverlay();
        var sum = new List<string>(); var warn = new List<string>();
        int placed = 0, cut = 0;
        if (j == null) { warn.Add("답을 읽지 못함: " + err); goto Done; }
        if (j.TryGetValue("confirm", out var cf) && cf is bool cb && cb && !j.ContainsKey("zones")) { sum.Add("confirm: 1턴 초안을 그대로 확정"); goto Done; }
        {
            var b = s.Box;
            bool InBox(int x, int y) => x >= b.x0 && x <= b.x1 && y >= b.y0 && y <= b.y1;
            // digs (natural walls; U when user_walls is not false), at most 80
            var dug = new HashSet<(int x, int y)>();
            if (j.TryGetValue("digs", out var dv) && dv is List<object> dl)
                foreach (var d in dl.OfType<Dictionary<string, object>>())
                {
                    bool user = !(d.TryGetValue("user_walls", out var uw) && uw is bool ub && !ub);
                    foreach (var r in Rects(d.TryGetValue("rects", out var dr) ? dr : null))
                        for (int x = r.x1; x <= r.x2; x++) for (int y = r.y1; y <= r.y2; y++)
                        {
                            char ch = g.At(x, y);
                            if ((AIBasePlanMap.IsMaterial(ch) || user && ch == 'U') && g.InPlan(x, y) && dug.Count < 80) dug.Add((x, y));
                        }
                }
            foreach (var t in dug) ov.Digs.Add(t);
            char E(int x, int y) => dug.Contains((x, y)) ? 'g' : g.At(x, y);
            bool Free(int x, int y)
            {
                char ch = E(x, y);
                if (!AIBasePlanSpace.Floor(ch) || !g.InPlan(x, y) || !(g.InRange(x, y) || dug.Contains((x, y)))) return false;
                if (Math.Abs(x - a.baseX) + Math.Abs(y - a.baseY) <= 1) return false;
                for (int ddx = -1; ddx <= 1; ddx++) for (int ddy = -1; ddy <= 1; ddy++) if (g.At(x + ddx, y + ddy) == 'D') return false;
                return true;
            }
            bool WalkBase(int x, int y) => dug.Contains((x, y)) || AIBasePlanSpace.Walkable(g, x, y);

            // zones
            var zoneKind = new Dictionary<string, string>(StringComparer.Ordinal);
            var zoneTiles = new Dictionary<string, HashSet<(int x, int y)>>(StringComparer.Ordinal);
            var pathTiles = new HashSet<(int x, int y)>();
            int farmOk = 0;
            if (j.TryGetValue("zones", out var zv) && zv is List<object> zl)
                foreach (var z in zl.OfType<Dictionary<string, object>>())
                {
                    string id = ExpJson.GetS(z, "id"), kind = ExpJson.GetS(z, "kind");
                    if (id == "" || zoneKind.ContainsKey(id)) { warn.Add($"구역 id '{id}' 비었거나 겹침 — 버림"); continue; }
                    zoneKind[id] = kind; var set = new HashSet<(int x, int y)>(); zoneTiles[id] = set;
                    var rects = Rects(z.TryGetValue("rects", out var zr) ? zr : null);
                    if (rects.Count > 4) warn.Add($"구역 {id}: 직사각형 {rects.Count}개(4개까지)");
                    int bad = 0;
                    foreach (var r in rects)
                        for (int x = r.x1; x <= r.x2; x++) for (int y = r.y1; y <= r.y2; y++)
                        {
                            if (!InBox(x, y)) { bad++; continue; }
                            set.Add((x, y)); ov.ZoneTiles.Add((x, y, kind, id));
                            char ch = E(x, y);
                            bool ok = kind == "farm" ? AIBasePlanSpace.HoeGround(ch) && (g.InRange(x, y) || dug.Contains((x, y)))
                                : kind == "path" ? WalkBase(x, y) : Free(x, y) || AIBasePlanMap.IsObject(ch);
                            if (!ok) bad++;
                            if (kind == "path") pathTiles.Add((x, y));
                            if (kind == "farm" && ok) farmOk++;
                        }
                    if (rects.Count > 0) { var r0 = rects[0]; ov.Labels.Add(((r0.x1 + r0.x2) / 2, (r0.y1 + r0.y2) / 2, id.ToUpperInvariant())); }
                    sum.Add($"구역 {id}({kind}): 칸 {set.Count}개" + (bad > 0 ? $", 그 구역에 맞지 않는 칸 {bad}개(벽·물·범위 밖 등)" : ""));
                }
            foreach (var need in new[] { "craft", "store", "farm", "path" })
                if (!zoneKind.Values.Contains(need)) warn.Add($"{need} 구역이 없음(꼭 하나 이상)");
            if (c.FarmTotal > 0) { sum.Add($"밭으로 쓸 수 있는 칸 {farmOk}개 / 밭 계획 {c.FarmTotal}칸"); if (farmOk < c.FarmTotal) warn.Add($"밭 칸 부족: {farmOk} < {c.FarmTotal}"); }

            // rows: the aisles first (every valid row's fronts), then each row laid from → to
            var rows = new List<(string zone, string kind, int x0, int y0, int x1, int y1, int fk, int n)>();
            if (j.TryGetValue("rows", out var rv) && rv is List<object> rl)
                for (int n = 0; n < rl.Count; n++)
                {
                    if (!(rl[n] is Dictionary<string, object> r)) continue;
                    string zone = ExpJson.GetS(r, "zone"), kind = ExpJson.GetS(r, "kind"); int fk = FrontK(ExpJson.GetS(r, "front"));
                    var f = Pt(r.TryGetValue("from", out var fo) ? fo : null); var t = Pt(r.TryGetValue("to", out var to) ? to : null);
                    string tag = $"줄 {n + 1}({zone} {kind})";
                    if (f == null || t == null) { warn.Add(tag + ": from·to 없음 — 버림"); continue; }
                    if (f.Value.x != t.Value.x && f.Value.y != t.Value.y) { warn.Add(tag + ": 대각선 — 버림"); continue; }
                    if (fk < 0) { warn.Add(tag + ": front 없음 — 버림"); continue; }
                    bool horiz = f.Value.y == t.Value.y && f.Value.x != t.Value.x;
                    if (horiz && fk >= 2 || !horiz && f.Value.x == t.Value.x && f.Value.y != t.Value.y && fk < 2) warn.Add(tag + ": front가 줄 방향과 나란함(가로 줄은 N/S, 세로 줄은 E/W)");
                    if (!zoneKind.TryGetValue(zone, out var zk)) { warn.Add(tag + ": 없는 구역 — 버림"); continue; }
                    if (MarkOf(kind) == '\0' || (kind == "chest") != (zk == "store")) warn.Add(tag + $": kind '{kind}'가 {zk} 구역에 맞지 않음");
                    if (MarkOf(kind) == '\0') continue;
                    rows.Add((zone, kind, f.Value.x, f.Value.y, t.Value.x, t.Value.y, fk, n));
                }
            IEnumerable<(int x, int y)> Tiles((string zone, string kind, int x0, int y0, int x1, int y1, int fk, int n) r)
            {
                int len = Math.Max(Math.Abs(r.x1 - r.x0), Math.Abs(r.y1 - r.y0)) + 1;
                int sx = Math.Sign(r.x1 - r.x0), sy = Math.Sign(r.y1 - r.y0);
                for (int i = 0; i < len; i++) yield return (r.x0 + sx * i, r.y0 + sy * i);
            }
            var aisleOf = new Dictionary<(int x, int y), int>();
            foreach (var r in rows) foreach (var t in Tiles(r)) { var ft = (t.x + DX[r.fk], t.y + DY[r.fk]); if (!aisleOf.ContainsKey(ft)) aisleOf[ft] = r.n; ov.Aisles.Add(ft); }
            var taken = new HashSet<(int x, int y)>();
            var slots = new List<(int x, int y, string kind, int fx, int fy)>();
            foreach (var r in rows)
            {
                int ok = 0; var why = new Dictionary<string, int>();
                void Cut((int x, int y) t, string w) { cut++; ov.Cuts.Add(t); why[w] = why.TryGetValue(w, out int v) ? v + 1 : 1; }
                foreach (var t in Tiles(r))
                {
                    var ft = (x: t.x + DX[r.fk], y: t.y + DY[r.fk]);
                    char ch = E(t.x, t.y);
                    if (!zoneTiles[r.zone].Contains(t)) Cut(t, "구역 밖");
                    else if (AIBasePlanMap.IsObject(ch)) Cut(t, "이미 물건");
                    else if (!Free(t.x, t.y)) Cut(t, "놓을 수 없는 칸(벽·물·문 둘레·기지 지점 곁·범위 밖)");
                    else if (pathTiles.Contains(t)) Cut(t, "path 위");
                    else if (aisleOf.TryGetValue(t, out int other) && other != r.n) Cut(t, "다른 줄의 앞 통로");
                    else if (taken.Contains(t)) Cut(t, "다른 줄과 겹침");
                    else if (!WalkBase(ft.x, ft.y) || AIBasePlanMap.IsObject(E(ft.x, ft.y)) || taken.Contains(ft)) Cut(t, "앞 칸이 막힘");
                    else { taken.Add(t); slots.Add((t.x, t.y, r.kind, ft.x, ft.y)); ov.Slots.Add((t.x, t.y, MarkOf(r.kind))); ok++; placed++; }
                }
                int total = Tiles(r).Count();
                sum.Add($"줄 {r.n + 1} {r.zone} {r.kind} [{I(r.x0)},{I(r.y0)}]→[{I(r.x1)},{I(r.y1)}] front {"NSEW"[r.fk]}: {ok}/{total}칸 놓임" + (why.Count > 0 ? " · 잘림 " + string.Join(", ", why.Select(kv => $"{kv.Key} {kv.Value}")) : ""));
            }
            if (rows.Count == 0) warn.Add("rows가 없음 — 시설·상자 자리가 하나도 없다");

            // reach: each slot's front from the base point (slots and objects block)
            var reach = AIBasePlanSpace.Steps(g, (x, y) => WalkBase(x, y) && !taken.Contains((x, y)) && !AIBasePlanMap.IsObject(E(x, y)) || (x, y) == (a.baseX, a.baseY));
            int unreach = slots.Count(t => !reach.ContainsKey((t.fx, t.fy)));
            if (unreach > 0) warn.Add($"기지 지점에서 앞 칸에 걸어갈 수 없는 자리 {unreach}개");

            // N2: a chest (placed or there) within 10 tiles of each station (placed or there)
            var chests = slots.Where(t => t.kind == "chest").Select(t => (t.x, t.y)).ToList();
            var stations = slots.Where(t => t.kind != "chest").Select(t => (t.x, t.y, t.kind)).ToList();
            for (int y = s.Box.y0; y <= s.Box.y1; y++) for (int x = s.Box.x0; x <= s.Box.x1; x++)
                { char ch = g.At(x, y); if (ch == 'C') chests.Add((x, y)); else if (ch == 'W' || ch == 'K') stations.Add((x, y, ch == 'K' ? "cook" : "station(있던 것)")); }
            int far = 0;
            foreach (var st in stations)
            {
                double best = chests.Count == 0 ? double.MaxValue : chests.Min(ch => Math.Sqrt((ch.x - st.x) * (ch.x - st.x) + (ch.y - st.y) * (ch.y - st.y)));
                if (best > AIBasePlanNear.CraftRange) { far++; if (far <= 5) warn.Add($"N2: ({I(st.x)},{I(st.y)}) {st.kind}에서 10칸 안에 상자 자리 없음" + (best < 1e9 ? $"({best:0.0}칸)" : "")); }
            }
            // needs: the facilities to place later
            foreach (var grp in c.In.ToPlace.GroupBy(p => RowKindOf(p.item)))
            {
                int have = slots.Count(t => t.kind == grp.Key || grp.Key == "station" && t.kind != "chest");
                if (have < grp.Count()) warn.Add($"앞으로 놓을 {string.Join("·", grp.Select(p => p.item))}: {grp.Key} 자리 {have}개 < {grp.Count()}");
            }
            if (!slots.Any(t => t.kind == "chest") && !chests.Any()) warn.Add("상자 자리가 없음");
            sum.Insert(0, $"놓인 자리 {placed}개(시설 {slots.Count(t => t.kind != "chest")} · 상자 {slots.Count(t => t.kind == "chest")}) · 잘린 칸 {cut}개 · 캘 칸 {dug.Count}개");
            if (j.TryGetValue("moves", out var mv) && mv is List<object> ml && ml.Count > 0) sum.Add($"moves {ml.Count}개(시뮬은 옮기지 않음)");
        }
    Done:
        string tag2 = I(turn);
        File.WriteAllBytes(Path.Combine(outDir, $"turn{tag2}-result.png"), AIBasePlanPng.Result(g, s, ov));
        var text = new StringBuilder();
        text.Append("[적용 결과]\n"); foreach (var l in sum) text.Append("- ").Append(l).Append('\n');
        text.Append("[경고]\n"); if (warn.Count == 0) text.Append("- 없음\n"); foreach (var l in warn) text.Append("- ").Append(l).Append('\n');
        File.WriteAllText(Path.Combine(outDir, $"turn{tag2}-summary.txt"), text.ToString(), Utf8);
        File.WriteAllText(Path.Combine(outDir, $"turn{tag2}-result.json"),
            $"{{\"turn\":{tag2},\"parsed\":{(j != null ? "true" : "false")},\"placed\":{I(placed)},\"cut\":{I(cut)},\"warnings\":{I(warn.Count)}}}\n", Utf8);
        if (turn == 1)
        {
            var t2 = new StringBuilder();
            t2.Append(Turn1Prompt(g, s)).Append("\n=====\n");
            t2.Append("[2턴] 위는 1턴에 받은 글이다. 첨부 그림 photo1은 1턴의 원래 지도이고, photo2는 네가 1턴에 낸 초안을 실제 지도에 얹은 결과다.\n");
            t2.Append("[photo2 색] 주황 칠 craft · 초록 칠 store · 연두 칠 farm · 하늘 칠 path · 칸 위 글자: W 작업대류 · F 화로 · K 솥 · S 그 밖의 시설 · C 상자(줄에서 실제로 놓인 자리) · 파란 점 줄 앞 통로 · 노란 테두리 캘 칸 · 분홍 X 잘린 칸(놓이지 못한 줄 칸) · 회색 이름표 구역 id\n");
            t2.Append(text);
            t2.Append("[1턴에 네가 낸 답]\n").Append(raw.Trim()).Append('\n');
            t2.Append("사람이 쓰기에 ① 통로가 자연스럽고 좁지 않은지 ② 작업실·창고·밭이 깔끔한 줄과 직사각으로 정돈됐는지 ③ 잘린 칸이나 10칸 반경·부족 경고가 없는지 photo2를 눈으로 확인하라.\n");
            t2.Append("그대로 좋으면 {\"confirm\":true} 만, 고칠 곳이 있으면 고친 전체 답 JSON(1턴과 같은 꼴) 하나만 쓴다.\n");
            File.WriteAllText(Path.Combine(outDir, "turn2-prompt.txt"), t2.ToString(), Utf8);
            var t2t = new StringBuilder();
            t2t.Append(Turn1Text(g, s)).Append("\n=====\n");
            t2t.Append("[2턴] 위는 1턴에 받은 글이다. 아래 [결과 지도]는 네가 1턴에 낸 초안을 실제 지도에 얹은 결과다.\n");
            t2t.Append(ResultLegend).Append(ResultMap(g, ov));
            t2t.Append(text);
            t2t.Append("[1턴에 네가 낸 답]\n").Append(raw.Trim()).Append('\n');
            t2t.Append("사람이 쓰기에 ① 통로가 자연스럽고 좁지 않은지 ② 작업실·창고·밭이 깔끔한 줄과 직사각으로 정돈됐는지 ③ 잘린 칸이나 10칸 반경·부족 경고가 없는지 [결과 지도]로 확인하라.\n");
            t2t.Append("그대로 좋으면 {\"confirm\":true} 만, 고칠 곳이 있으면 고친 전체 답 JSON(1턴과 같은 꼴) 하나만 쓴다.\n");
            File.WriteAllText(Path.Combine(outDir, "turn2-prompt-text.txt"), t2t.ToString(), Utf8);
            var t2m = new StringBuilder();
            t2m.Append(Turn1TextMin(g, s)).Append("\n=====\n");
            t2m.Append("[2턴] 위는 1턴에 받은 글이다. 아래 [결과 지도]는 네가 1턴에 낸 답을 실제 지도에 얹은 결과다.\n");
            t2m.Append(ResultLegend).Append(ResultMap(g, ov));
            t2m.Append(text);
            t2m.Append("[1턴에 네가 낸 답]\n").Append(raw.Trim()).Append('\n');
            t2m.Append("그대로면 {\"confirm\":true}, 고칠 곳이 있으면 수정한 전체 답 JSON(1턴과 같은 꼴) 하나를 쓴다.\n");
            File.WriteAllText(Path.Combine(outDir, "turn2-prompt-text-min.txt"), t2m.ToString(), Utf8);
        }
        File.WriteAllText(Path.Combine(outDir, $"turn{tag2}-result-map.txt"), ResultLegend + ResultMap(g, ov), Utf8);
        Console.WriteLine($"VISION APPLY {c.Name} turn {tag2}: placed {placed} cut {cut} warnings {warn.Count}");
        return 0;
    }

    // ------------------------------------------------------------------ 3판 7절 증명 1: the game's own apply (--engine game)

    // the check's ask as BasePlanTool.Load makes it: the footprints (to_place, case "sizes", the objects there), the farm room marks
    static BasePlanAsk AskOf(Case c, BasePlanGrid g, int turn)
    {
        var sizes = new Dictionary<string, (int w, int h)>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in c.In.ToPlace) sizes[p.item] = (p.w, p.h);
        var sz = ExpJson.GetO(c.J, "sizes");
        if (sz != null) foreach (var kv in sz) if (kv.Value is List<object> wh && wh.Count == 2) sizes[kv.Key] = ((int)(double)wh[0], (int)(double)wh[1]);
        foreach (var o in c.In.Area.objects) if ((o.kind == "station" || o.kind == "chest" || o.kind == "pot") && !sizes.ContainsKey(o.id) && o.tiles.Count > 0) { var b = AIBasePlanMap.Box(o.tiles); sizes[o.id] = (b.x1 - b.x0 + 1, b.y1 - b.y0 + 1); }
        string marks = ExpJson.GetS(c.J, "farm_room_ok"); if (marks == "") marks = ".dg";   // BasePlanTool.FarmRoomMarks
        return new BasePlanAsk
        {
            FarmTotal = c.FarmTotal, Asked = turn == 2 ? AIBasePlanRules.AskMax : 1,
            SizeOf = item => sizes.TryGetValue(item ?? "", out var s) ? s : ((int, int)?)null,
            FarmRoomOk = (x, y) => marks.IndexOf(g.At(x, y)) >= 0,
        };
    }

    // the verdict drawn as the sim's result picture (the same colours as the plain apply)
    static PlanOverlay OverlayOf(BasePlanVerdict v)
    {
        var ov = new PlanOverlay();
        foreach (var z in v.Zones)
        {
            if (!v.ZoneTiles.TryGetValue(z.Id, out var tiles)) continue;
            foreach (var t in tiles) ov.ZoneTiles.Add((t.x, t.y, z.Kind, z.Id));
            var r0 = z.Rects.Count > 0 ? z.Rects[0] : default;
            if (z.Rects.Count > 0) ov.Labels.Add(((r0.x1 + r0.x2) / 2, (r0.y1 + r0.y2) / 2, z.Id.ToUpperInvariant()));
        }
        foreach (var d in v.Digs) foreach (var t in d.tiles) ov.Digs.Add(t);
        var slotTiles = new HashSet<(int x, int y)>();
        foreach (var s in v.Slots)
        {
            if (s.By == "seen") continue;
            string k = AIBasePlanRules.KindOf(s.Item) == "store" ? "chest" : s.Use != "" ? s.Use : AIBasePlanRules.RowKindByName(s.Item);
            for (int x = s.X; x < s.X + s.W; x++) for (int y = s.Y; y < s.Y + s.H; y++) { slotTiles.Add((x, y)); ov.Slots.Add((x, y, MarkOf(k) == '\0' ? 'S' : MarkOf(k))); }
        }
        foreach (var r in v.Rows)
            foreach (var t in r.Tiles())
                if (slotTiles.Contains(t)) { var f = (t.x + BasePlanRow.Dx(r.Front), t.y + BasePlanRow.Dy(r.Front)); if (!slotTiles.Contains(f)) ov.Aisles.Add(f); }
        foreach (var cu in v.Cuts) ov.Cuts.Add((cu.x, cu.y));
        return ov;
    }

    static int Game(string caseDir, string answerFile, string outDir, int turn)
    {
        var c = Load(caseDir);
        var g = AIBasePlanMap.Build(c.In);
        Directory.CreateDirectory(outDir);
        string raw = File.Exists(answerFile) ? File.ReadAllText(answerFile, Encoding.UTF8) : "";
        string tag = I(turn);
        // 3판 2.2-5: turn 2's {"confirm":true} is taken before the check (Close: the turn-1 design stays)
        if (turn == 2 && AIBasePlanRules.Confirm(raw))
        {
            File.WriteAllText(Path.Combine(outDir, "turn2-game.json"), "{\"turn\":2,\"result\":\"Close\",\"next\":\"Close\",\"confirm\":true}\n", Utf8);
            File.WriteAllText(Path.Combine(outDir, "turn2-game-summary.txt"), "[판정] confirm → Close (1턴 설계 그대로)\n", Utf8);
            Console.WriteLine($"VISION GAME {c.Name} turn 2: Close (confirm)");
            return 0;
        }
        var v = AIBasePlanRules.Check(g, raw, AskOf(c, g, turn));
        string next = turn == 2 ? (v.Result == BasePlanVerdict.Kind.Accept ? "Accept" : "Close") : v.Result == BasePlanVerdict.Kind.Accept && v.NeedsTurn2 ? "AcceptThenAsk" : v.Result.ToString();
        int fresh = v.Slots.Count(s => s.By != "seen"), chests = v.Slots.Count(s => s.By != "seen" && AIBasePlanRules.KindOf(s.Item) == "store");
        int own = v.Warnings.Count(v.Mine);
        var cutWhy = v.Cuts.GroupBy(x => x.why).Select(gr => $"{gr.Key} {gr.Count()}").ToList();
        var sb = new StringBuilder();
        sb.Append($"[판정] {v.Result} → {next}{(v.Error != "" ? " — " + v.Error : "")}\n");
        sb.Append(AIBasePlanMap.Applied(v));
        if (cutWhy.Count > 0) sb.Append("[잘림 까닭] ").Append(string.Join(", ", cutWhy)).Append('\n');
        if (v.Unplaced.Count > 0) sb.Append("[자리 없는 시설] ").Append(string.Join(", ", v.Unplaced)).Append('\n');
        if (v.NearUnmet.Count > 0) sb.Append("[N2 상자 10칸 밖] ").Append(string.Join(", ", v.NearUnmet)).Append('\n');
        if (!v.SignalSolved) sb.Append("[신호 못 풂] ").Append(v.SignalWhy).Append('\n');
        File.WriteAllText(Path.Combine(outDir, $"turn{tag}-game-summary.txt"), sb.ToString(), Utf8);
        File.WriteAllText(Path.Combine(outDir, $"turn{tag}-game-result-map.txt"), AIBasePlanMap.ResultLegend + AIBasePlanMap.ResultMap(g, v), Utf8);
        File.WriteAllBytes(Path.Combine(outDir, $"turn{tag}-game-result.png"), AIBasePlanPng.Result(g, AIBasePlanSpace.Read(g), OverlayOf(v)));
        if (next == "AcceptThenAsk") File.WriteAllText(Path.Combine(outDir, "turn2-game-prompt.txt"), AIBasePlanMap.Prompt(g) + "\n" + AIBasePlanMap.Turn2Text(g, v, raw), Utf8);
        File.WriteAllText(Path.Combine(outDir, $"turn{tag}-game.json"),
            $"{{\"turn\":{tag},\"result\":{ExpJson.S(v.Result.ToString())},\"next\":{ExpJson.S(next)},\"error\":{ExpJson.S(v.Error)},\"slots\":{I(fresh)},\"stations\":{I(fresh - chests)},\"chests\":{I(chests)}," +
            $"\"rows\":{I(v.Rows.Count)},\"cuts\":{I(v.Cuts.Count)},\"cut_why\":{ExpJson.Arr(cutWhy)},\"warnings\":{I(v.Warnings.Count)},\"own_warnings\":{I(own)},\"zones\":{I(v.Zones.Count)},\"digs\":{I(v.DigTiles)}," +
            $"\"moves\":{I(v.Moves.Count)},\"unplaced\":{ExpJson.Arr(v.Unplaced)},\"warning_list\":{ExpJson.Arr(v.Warnings.Select(w => (v.Mine(w) ? "[답] " : "[있던] ") + w).ToList())}}}\n", Utf8);
        Console.WriteLine($"VISION GAME {c.Name} turn {tag}: {next} slots {fresh} cuts {v.Cuts.Count} warnings {v.Warnings.Count} (own {own})");
        return 0;
    }
}
