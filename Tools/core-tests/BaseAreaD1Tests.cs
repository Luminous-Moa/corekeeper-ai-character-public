// BaseAreaD1Tests — 기지범위LLM s4r 1116 실기 결함 D1 (2026-11-17, s4r-1116-defects-investigate.md, HEAD 결정 F1~F3 · D4 · D5):
// the base point's wide zone not asked (F1), a big / the base point's zone placed by its nearest tile (F2), the result line as the
// host said it (F3), a second '/ai base 범위 다시' told it waits (D4), an ask-back's 120-char 'more' in two lines at a ", " (D5). The
// TPC shape: the base point inside a ~10000-tile cave at the window's edge whose middle is 35 tiles south-east.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class BaseAreaD1Tests
{
    public static void Run() { F1(); F2(); F3(); D4(); D5(); Off(); Low1(); Low2(); Low4(); Low3Line(); SplitLong(); KnownLimit1119(); }

    static void Fill(AreaInput a, int x0, int y0, int x1, int y1, char c) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) a.Set(x, y, c); }
    static void Ring(AreaInput a, int x0, int y0, int x1, int y1, char c) { Fill(a, x0, y0, x1, y0, c); Fill(a, x0, y1, x1, y1, c); Fill(a, x0, y0, x0, y1, c); Fill(a, x1, y0, x1, y1, c); }
    static void Obj(AreaInput a, string id, string kind, int x, int y) { var o = new AreaObject { id = id, kind = kind }; o.tiles.Add((x, y)); a.objects.Add(o); a.Set(x, y, 'O'); }
    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    // the TPC shape (live-s4r-1116 L3: wide:x-172~7 y-37~155 n10126, the base (-89,59)): a host's base (no core) at (0,0) inside an open
    // cave x -25..75 · y -75..25 (10201 tiles, its middle (25,-25): 35 tiles south-east) that reaches the window's edge (r 75), a chest
    // in it; with room: also a closed room (made walls, a bed) 40 tiles west with a door to nowhere
    static AreaInput Tpc(bool room = false)
    {
        var a = AreaInput.Blank("w", 0, 0, 75); a.hasCore = false;   // a base the host set (TPC: "기지에서")
        Fill(a, -25, -75, 75, 25, '.');
        Obj(a, "InventoryChest", "chest", 30, -30);
        if (room) { Ring(a, -50, -5, -40, 5, 'B'); Fill(a, -49, -4, -41, 4, '.'); Obj(a, "Bed", "bed", -45, 0); }
        return a;
    }
    // a base room round the base (made walls) and, behind rock, a big cave east x 20..60 · y -20..20 (1681 tiles, its middle 40 east,
    // its nearest tile 20 east), and a small room north (its middle 25 north)
    static AreaInput Apart()
    {
        var a = AreaInput.Blank("w", 0, 0, 96); a.hasCore = false;
        Ring(a, -5, -5, 5, 5, 'B'); Fill(a, -4, -4, 4, 4, '.'); Obj(a, "Bed", "bed", -2, 2);
        Fill(a, 20, -20, 60, 20, '.');
        Ring(a, -3, 22, 3, 28, 'B'); Fill(a, -2, 23, 2, 27, '.'); Obj(a, "InventoryChest", "chest", 0, 25);
        return a;
    }
    static string Raw(params string[] ids) => "{\"base\":[" + string.Join(",", ids.Select(i => "\"" + i + "\"")) + "],\"unsure\":[],\"why\":\"…\"}";
    static AreaAsk AskOn(AreaZone z, string why, string took, string shortName)
        => new AreaAsk { No = "①", State = AIBaseAreaAsk.StOpen, By = "claude", Why = why, Heard = true, Took = took, Short = shortName, X0 = z.x0, Y0 = z.y0, X1 = z.x1, Y1 = z.y1, N = z.Area, Key = AreaAsk.KeyOf(z.x0, z.y0, z.x1, z.y1, z.Area) };

    // ------------------------------------------------------------------ F1

    static void F1()
    {
        var m = AIBaseAreaMap.Build(Tpc(room: true)); var bz = m.Base;
        var v = AIBaseAreaRules.Check(m, Raw(bz?.id ?? "?"));
        var picks = AIBaseAreaAsk.Pick(m, v, AIBaseAreaRules.Range(m, v.Base), null, null);
        Program.Check(bz != null && bz.Wide && bz.Area > 10000 && v.Ok && v.Wide.Contains(bz.id) && picks.Count == 1 && picks[0].Zone == bz && picks[0].Why == "wide",   // 검수 v2: r96 (not the last window), no unseen tile — wide, not endless
            $"BASEAREAD1 F1 (TPC shape, 기지범위 v2): the base point's zone is wide ({bz?.Area} tiles) and chosen — kept with the 넓음 warning and asked now (it can go out: a '빼' takes it out); picks [{string.Join(",", picks.Select(p => p.Why + ":" + p.Zone?.id))}]");
        // the LLM leaving it out: 기지범위 v2 — not put back (the base point is the scan's start), not asked
        var room = m.ZoneAt(-45, 1);
        var v2 = AIBaseAreaRules.Check(m, Raw(room?.id ?? "?"));
        var p2 = AIBaseAreaAsk.Pick(m, v2, AIBaseAreaRules.Range(m, v2.Base), null, null);
        Program.Check(room != null && !v2.AddedBase && !v2.Base.Contains(bz.id) && !p2.Exists(p => p.Zone == bz),
            "BASEAREAD1 F1 (기지범위 v2): the base point's wide zone left out by the LLM stays out (Check puts nothing back) and is not asked");
        // a wide zone that is not the base point's is still asked (차례 1)
        var n = AIBaseAreaMap.Build(Apart()); var cave = n.ZoneAt(40, 0);
        var v3 = AIBaseAreaRules.Check(n, Raw(n.Base.id, cave.id));
        var p3 = AIBaseAreaAsk.Pick(n, v3, AIBaseAreaRules.Range(n, v3.Base), null, null);
        Program.Check(cave.Wide && !cave.hasBase && p3.Count == 1 && p3[0].Zone == cave && p3[0].Why == "wide" && p3[0].Order == 1,
            $"BASEAREAD1 F1: a wide zone other than the base point's is asked as before (차례 1) — [{string.Join(",", p3.Select(p => p.Why + ":" + p.Zone?.id))}]");
    }

    // ------------------------------------------------------------------ F2

    static void F2()
    {
        var m = AIBaseAreaMap.Build(Tpc());
        string place = AIBaseAreaAsk.Place(m, m.Base); var w = AIBaseAreaAsk.Words(m, m.Base);
        Program.Check(place == "스캔을 시작한 곳, 상자 있는 큰 굴" && w.Short == "스캔 시작한 상자 굴" && !place.Contains("남동") && !place.Contains("35") && !place.Contains("기지가 있는"),
            $"BASEAREAD1 F2 (TPC shape, 기지범위 v2): the base point's 10000-tile cave is '스캔을 시작한 곳' (not 'the base': it may not be chosen), not '남동쪽으로 35칸쯤' (its middle) — \"{place}\" / \"{w.Short}\"");
        var n = AIBaseAreaMap.Build(Apart());
        string big = AIBaseAreaAsk.Place(n, n.ZoneAt(40, 0)), small = AIBaseAreaAsk.Place(n, n.ZoneAt(0, 25));
        Program.Check(big == "기지에서 동쪽으로 20칸쯤, 빈 큰 굴" && small == "기지에서 북쪽으로 25칸쯤, 상자 있는 작은 방",
            $"BASEAREAD1 F2: a big zone (past 400) from its nearest tile (20, not its middle's 40); a small one from its middle as before — \"{big}\" · \"{small}\"");
        // the cues of the base point's zone carry no direction
        var opened = AIBaseAreaAsk.Open(new AreaRecord(), m, new List<AskPick> { new AskPick { Order = 1, Why = "wide", Zone = m.Base, X0 = m.Base.x0, Y0 = m.Base.y0, X1 = m.Base.x1, Y1 = m.Base.y1, N = m.Base.Area } }, "claude", 1);
        Program.Check(opened.Count == 1 && !opened[0].Cue.Exists(c => c.Contains("쪽")),
            $"BASEAREAD1 F2: the base point's zone has no direction cue ({string.Join("|", opened.FirstOrDefault()?.Cue ?? new List<string>())})");
    }

    // ------------------------------------------------------------------ F3

    static void F3()
    {
        // the TPC case kept: a wide question on the base point's zone saved before F1, answered '빼'
        var m = AIBaseAreaMap.Build(Tpc()); var bz = m.Base;
        var rec = new AreaRecord(); rec.Asks.Add(AskOn(bz, "wide", "out", "기지 남동쪽 상자 굴"));
        var v = AIBaseAreaRules.Check(m, Raw(bz.id));
        var closed = AIBaseAreaAsk.Settle(rec, m, v, AIBaseAreaRules.Range(m, v.Base), null);
        string fx = J(AIBaseAreaAsk.Fixed(closed, m, v));
        Program.Check(closed.Count == 1 && fx.StartsWith("기지 범위: 기지 남동쪽 상자 굴은 판단에 남았어") && fx.Contains("(빼려면 거기 서서 /ai base 범위 여기 빼기)") && !fx.Contains("뺄 수 없어") && !fx.Contains("넣었어") && !fx.Contains("고쳤어"),
            $"BASEAREAD1 F3 (TPC shape, 기지범위 v2): '빼' to the base point's zone the judge kept → '판단에 남았어' with the way to drop it (no 'cannot go out') — not '넣었어' ({fx?.Replace("\n", " / ")})");
        // '넣어' to it: in, as said
        var rec2 = new AreaRecord(); rec2.Asks.Add(AskOn(bz, "wide", "in", "기지 있는 상자 굴"));
        string f2 = J(AIBaseAreaAsk.Fixed(AIBaseAreaAsk.Settle(rec2, m, v, AIBaseAreaRules.Range(m, v.Base), null), m, v));
        Program.Check(f2 == "기지 범위를 고쳤어: 기지 있는 상자 굴은 넣었어", $"BASEAREAD1 F3: '넣어' and in → 넣었어 ({f2})");

        // another zone: '빼' but the judge kept it, '넣어' but the judge left it out, and the ones that agree
        var n = AIBaseAreaMap.Build(Apart()); var cave = n.ZoneAt(40, 0); var north = n.ZoneAt(0, 25);
        AreaAsk R(AreaZone z, string took, string sh) { var a = AskOn(z, "unsure", took, sh); a.State = AIBaseAreaAsk.StResolved; a.Heard = false; return a; }
        var vIn = new AreaVerdict { Ok = true }; vIn.Base.Add(n.Base.id); vIn.Base.Add(north.id); vIn.Base.Add(cave.id);
        var vOut = new AreaVerdict { Ok = true }; vOut.Base.Add(n.Base.id);
        string kept = J(AIBaseAreaAsk.Fixed(new List<AreaAsk> { R(north, "out", "기지 북쪽 상자 방") }, n, vIn));
        string left = J(AIBaseAreaAsk.Fixed(new List<AreaAsk> { R(north, "in", "기지 북쪽 상자 방") }, n, vOut));
        string leftWide = J(AIBaseAreaAsk.Fixed(new List<AreaAsk> { R(cave, "in", "기지 동쪽 굴") }, n, vOut));
        string agreeOut = J(AIBaseAreaAsk.Fixed(new List<AreaAsk> { R(north, "out", "기지 북쪽 상자 방") }, n, vOut));
        string neither = J(AIBaseAreaAsk.Fixed(new List<AreaAsk> { R(north, "", "기지 북쪽 상자 방") }, n, vIn));
        // (사용자 결정 2026-11-19 '늘 나눔': a notice's bracket always in a line of its own)
        Program.Check(kept == "기지 범위: 기지 북쪽 상자 방은 판단에 남았어\n(빼려면 거기 서서 /ai base 범위 여기 빼기)"
                      && left == "기지 범위: 기지 북쪽 상자 방은 판단에서 빠졌어\n(넣으려면 거기 서서 /ai base 범위 여기 넣기)"
                      && leftWide == "기지 범위: 기지 동쪽 굴은 넓은 곳이라 판단에서 빠졌어\n(벽을 막은 뒤 다시)"
                      && agreeOut == "기지 범위를 고쳤어: 기지 북쪽 상자 방은 빼 두었어" && neither == "기지 범위를 고쳤어: 기지 북쪽 상자 방은 넣었어",
            $"BASEAREAD1 F3: '넣었어 / 빼 두었어' only when the result is the answer (or the answer said neither: as before); else what came of it and how to fix it — {string.Join(" | ", new[] { kept, left, leftWide, agreeOut, neither }.Select(x => x?.Replace("\n", " / ")))}");
        // two that do not agree (D1 하2, 2026-11-17): lines of their own (2026-11-19: each its bracket a line apart), the fixing command
        // whole — no "…" (it was one line cut at 80)
        var two = AIBaseAreaAsk.Fixed(new List<AreaAsk> { R(north, "out", "기지 북쪽 상자 방"), R(cave, "in", "기지 동쪽 굴") }, n, vIn.Base.Contains(cave.id) ? Without(vIn, cave.id) : vIn);
        Program.Check(two != null && two.Count == 4 && two[0] == "기지 범위: 기지 북쪽 상자 방은 판단에 남았어" && two[1] == "(빼려면 거기 서서 /ai base 범위 여기 빼기)"
                      && two[2] == "기지 범위: 기지 동쪽 굴은 넓은 곳이라 판단에서 빠졌어" && two[3] == "(벽을 막은 뒤 다시)" && two.All(l => l.Length <= 80 && !l.Contains("…")),
            $"BASEAREAD1 F3 (하2): two notices not as said — a line each, the command not cut: {J(two)?.Replace("\n", " / ")}");
    }
    static AreaVerdict Without(AreaVerdict v, string id) { var o = new AreaVerdict { Ok = true }; foreach (var b in v.Base) if (b != id) o.Base.Add(b); return o; }

    // ------------------------------------------------------------------ D4

    static JudgeKind Kind() => new JudgeKind
    {
        Name = "base_area", LoadTag = "base_area", Order = 0, PassOn = false, PromptRev = 4, AutoGapMs = 30 * 60_000, HostGapMs = 60_000, Radius = 64, WideRadius = 96,
        Members = new[] { "claude" }, Read = a => new JudgeRead { Next = JudgeNext.Accept, Verdict = "v" },
    };
    static List<LoadCircle> Here() => new List<LoadCircle> { new LoadCircle(0, 0, 300f, 250f, 200f) };
    static JudgeDo Until(JudgeFlow f, ref long now, JudgeAct want, long maxMs = 120_000)
    {
        for (long t = 0; t <= maxMs; t += 1000) { var d = f.Tick(now, Here); if (d.Act == want) return d; now += 1000; }
        return JudgeDo.Nothing;
    }

    static void D4()
    {
        var k = Kind();
        // no job: the first '다시' queues one ("다시 판단할게"), the second joins it ("이미 판단을 기다리는 중")
        var f = new JudgeFlow(); f.Register(k); long now = 10_000_000;
        bool w1 = f.Waiting(k, "base", JudgeWhy.HostAgain, now); var t1 = f.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, now);
        bool w2 = f.Waiting(k, "base", JudgeWhy.HostAgain, now + 2000); var t2 = f.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, now + 2000);
        string a1 = AIBaseAreaReport.Again(t1, w1, 0), a2 = AIBaseAreaReport.Again(t2, w2, 0);
        Program.Check(!w1 && t1 == JudgeTrig.Queued && a1 == "기지 범위: 다시 판단할게(전에 남긴 말도 함께 봐)" && w2 && t2 == JudgeTrig.Merged && a2 == "기지 범위: 이미 판단을 기다리는 중 — 그 판단에 합쳤어",
            $"BASEAREAD1 D4: '다시' twice — first queued ({a1}), second merged into it ({a2})");

        // the live case (H1 ⑤): a call failed and rests; the first '다시' wakes it (said as before), the second joins the woken one
        var g = new JudgeFlow(); g.Register(k); long t = 10_000_000;
        g.Trigger(k, "base", 0, 0, JudgeWhy.Test, t);
        var rd = Until(g, ref t, JudgeAct.Read); g.MapRead(rd.Job, new JudgeMap { Payload = "m", Hash = "h", Objects = 10 }, t);
        var sd = Until(g, ref t, JudgeAct.Send);
        g.Replied(sd.Send, new JudgeReply { Http = 0 }, t); g.Tick(t, Here);
        bool resting = sd.Job != null && sd.Job.State == JudgeState.Resting && sd.Job.NotBefore > t + 30_000;
        t += 5_000;
        bool r1 = g.Waiting(k, "base", JudgeWhy.HostAgain, t); var u1 = g.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, t);
        t += 3_000;
        bool r2 = g.Waiting(k, "base", JudgeWhy.HostAgain, t); var u2 = g.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, t);
        string b1 = AIBaseAreaReport.Again(u1, r1, 0), b2 = AIBaseAreaReport.Again(u2, r2, 0);
        Program.Check(resting && u1 == JudgeTrig.Merged && !r1 && b1.Contains("다시 판단할게") && u2 == JudgeTrig.Merged && r2 && b2.Contains("이미 판단을 기다리는 중"),
            $"BASEAREAD1 D4 (live H1 ⑤): resting after a failed call — the first '다시' wakes it ({b1}), the second is told it waits ({b2})");

        // sent: the first '다시' asks once more after it, the second joins that
        var s = new JudgeFlow(); s.Register(k); long q = 10_000_000;
        s.Trigger(k, "base", 0, 0, JudgeWhy.Test, q);
        var rq = Until(s, ref q, JudgeAct.Read); s.MapRead(rq.Job, new JudgeMap { Payload = "m", Hash = "h", Objects = 10 }, q); Until(s, ref q, JudgeAct.Send);
        bool s1 = s.Waiting(k, "base", JudgeWhy.HostAgain, q); s.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, q);
        bool s2 = s.Waiting(k, "base", JudgeWhy.HostAgain, q + 1000);
        // the other answers as before
        string lim = AIBaseAreaReport.Again(JudgeTrig.Limited, false, 42), refd = AIBaseAreaReport.Again(JudgeTrig.Refused, false, 0), later = AIBaseAreaReport.Again(JudgeTrig.Later, false, 0);
        Program.Check(!s1 && s2 && lim == "기지 범위: 방금 다시 판단했음 — 42초 뒤 다시" && refd == "기지 범위: 판단을 받지 못함" && later == "기지 범위: 다시 판단할게(전에 남긴 말도 함께 봐)"
                      && !f.Waiting(null, "base", JudgeWhy.HostAgain, now) && !new JudgeFlow().Waiting(k, "base", JudgeWhy.HostAgain, now),
            $"BASEAREAD1 D4: sent — the first '다시' adds 'once more' (not waiting), the second waits; Limited · Refused · Later say what they said before ({lim} · {refd} · {later})");

        // the game side: Waiting looked at before Trigger, the words from Core
        string src = Src("AIBaseArea.cs");
        int at = src.IndexOf("public static BaseAreaReply Redo(", StringComparison.Ordinal);   // '/ai base 범위 다시' and the answer's area_redo both
        string body = at < 0 ? "" : src.Substring(at, Math.Min(3000, src.Length - at));
        int wi = body.IndexOf("_flow.Waiting(Kind, Main, JudgeWhy.HostAgain, NowMs)", StringComparison.Ordinal), ti = body.IndexOf("_flow.Trigger(Kind, Main, p.x, p.y, JudgeWhy.HostAgain", StringComparison.Ordinal);
        Program.Check(wi > 0 && ti > wi && body.Contains("new BaseAreaReply(AIBaseAreaStop.Redo, BaseAreaReplyKind.Judged, applied, trig: tr, waiting: waiting,") && !body.Contains("\"기지 범위: 다시 판단할게(전에 남긴 말도 함께 봐)\""),
            "BASEAREAD1 D4 wiring: '/ai base 범위 다시' (AIBaseArea.Redo) looks at Waiting before Trigger and says AIBaseAreaReport.Again");
    }

    // ------------------------------------------------------------------ D5

    static void D5()
    {
        // the live line (seg-L3): a 'more' past 80 that was cut in a word
        string more = "문으로 기지 지점 구역·기지 북쪽 상자 방과 이어짐, 벽 하나 너머 기지 동쪽 굴·기지 서쪽 침대 방, InventoryChest 3 · Torch 2 · WoodenWorkBench 1, 자연 벽 412";
        var a = new AreaAsk { No = "①", Place = "기지에서 동쪽으로 20칸쯤, 빈 큰 굴", More = more };
        var ex = AIBaseAreaAsk.Explain(a);
        Program.Check(more.Length > 80 && more.Length <= 120 && ex.Count == 3 && ex.All(l => l.Length <= 80) && ex[1].EndsWith(",") && string.Join(" ", ex.Skip(1)) == more,
            $"BASEAREAD1 D5: an ask-back's 'more' ({more.Length} chars) in two lines split after a ', ' — nothing lost, nothing cut in a word: {string.Join(" / ", ex)}");
        string nosep = string.Join(" ", Enumerable.Repeat("가나다라마", 20));   // 119 chars, spaces only
        var sp = AIBaseAreaAsk.Split(nosep);
        Program.Check(sp.Count == 2 && sp.All(l => l.Length <= 80 && !l.StartsWith(" ") && !l.EndsWith(" ")) && string.Join(" ", sp) == nosep && sp.All(l => l.Split(' ').All(x => x == "가나다라마")),
            "BASEAREAD1 D5: without a ', ' the split falls on a space, no word cut");
        var shortOne = AIBaseAreaAsk.Explain(new AreaAsk { No = "②", Place = "기지 바로 옆, 빈 작은 공간", More = "문 없음, 자연 벽 12" });
        Program.Check(shortOne.Count == 2 && shortOne[1] == "문 없음, 자연 벽 12" && AIBaseAreaAsk.Split("").Count == 0,
            "BASEAREAD1 D5: a 'more' within 80 is one line as before");
    }

    // ------------------------------------------------------------------ the switch off: as before

    static void Off()
    {
        string s = Src("AIBaseArea.cs"), b = Src("AIBase.cs");
        Program.Check(b.Contains("if (a == \"범위\" && AIBaseArea.On) { AIBaseArea.HostCommand(server, player, parts); return; }")
                      && s.Contains("if (!On || all || _set == null || _world == null || a == null) return text;")
                      && s.Contains("if (v != null && !v.Local && On) Ask(rec, m, v, range, prev, d.Job, quiet);"),
            "BASEAREAD1 off: with basearea.off the command ('/ai base 범위' the list as before), the @line (handed on as it is) and the asking (no Fixed, no Pick) are not reached — the D1 changes are behind the switch");
        // the shapes not touched: a small zone's words from its middle (BASEAREAASK Places), Took "" said by the result (BASEAREAGAME C6 Fixed)
        var n = AIBaseAreaMap.Build(Apart()); var north = n.ZoneAt(0, 25);
        var ask = new AreaAsk { State = AIBaseAreaAsk.StResolved, Short = "북쪽 밭 공간", No = "①", X0 = north.x0, Y0 = north.y0, X1 = north.x1, Y1 = north.y1, N = north.Area };
        var vOut = new AreaVerdict { Ok = true }; vOut.Base.Add(n.Base.id);
        Program.Check(J(AIBaseAreaAsk.Fixed(new List<AreaAsk> { ask }, n, vOut)) == "기지 범위를 고쳤어: 북쪽 밭 공간은 빼 두었어",
            "BASEAREAD1 off: an old question with no answer kept (Took \"\") is said by the result as before");
    }

    // ------------------------------------------------------------------ D1 하1 · 하2 · 하4 (d1-fix-review.md, 2026-11-17)

    public static string J(List<string> l) => l == null ? null : string.Join("\n", l);

    // 하1: the answer before is not kept — '1번 빼' then '1번 그대로 둬' (says neither), the judge keeping it: '넣었어', not "판단에 남았어"
    static void Low1()
    {
        var n = AIBaseAreaMap.Build(Apart()); var north = n.ZoneAt(0, 25);
        var v = AIBaseAreaRules.Check(n, Raw(n.Base.id, north.id)); var range = AIBaseAreaRules.Range(n, v.Base);
        var rec = new AreaRecord();
        var pick = new AskPick { Order = 2, Why = "unsure", Zone = north, X0 = north.x0, Y0 = north.y0, X1 = north.x1, Y1 = north.y1, N = north.Area };
        var a = AIBaseAreaAsk.Open(rec, n, new List<AskPick> { pick }, "claude", 1)[0];
        var h1 = AIBaseAreaAsk.Heard(rec, "claude", "@claude 1번 빼", 0, 0, 2); string took1 = a.Took;
        var h2 = AIBaseAreaAsk.Heard(rec, "claude", "@claude 1번 그대로 둬", 0, 0, 3); string took2 = a.Took;
        var closed = AIBaseAreaAsk.Settle(rec, n, v, range, null);
        string fx = J(AIBaseAreaAsk.Fixed(closed, n, v));
        Program.Check(h1.Kind == AskHeardKind.Answer && took1 == "out" && h2.Kind == AskHeardKind.Answer && took2 == "" && closed.Count == 1
                      && fx != null && fx.StartsWith("기지 범위를 고쳤어: ") && fx.EndsWith("넣었어") && !fx.Contains("판단에 남았어"),
            $"BASEAREAD1 하1: '1번 빼' then '1번 그대로 둬' — the last answer says neither, so the '빼' is not kept (took {took1} → \"{took2}\"); the judge keeping it is '넣었어' ({fx})");
        // asked again (the question closed, then opened anew): the old answer goes
        a.State = AIBaseAreaAsk.StStale; a.Took = "in";
        var again = AIBaseAreaAsk.Open(rec, n, new List<AskPick> { pick }, "claude", 4);
        Program.Check(again.Count == 1 && ReferenceEquals(again[0], a) && a.Open && a.Took == "",
            $"BASEAREAD1 하1: a question opened again forgets the answer to the one before (took \"{a.Took}\")");
    }

    // 하2: two notices that did not come out as said — each its own line, the fixing command whole (not cut with …)
    static void Low2()
    {
        var n = AIBaseAreaMap.Build(Apart()); var cave = n.ZoneAt(40, 0); var north = n.ZoneAt(0, 25);
        AreaAsk R(AreaZone z, string took, string sh) { var a = AskOn(z, "unsure", took, sh); a.State = AIBaseAreaAsk.StResolved; a.Heard = false; return a; }
        var v = new AreaVerdict { Ok = true }; v.Base.Add(n.Base.id); v.Base.Add(north.id);
        // (two not as said: F3's last check) with one as said: that one in the '고쳤어' line as before, the other after it in its own line
        var mixed = AIBaseAreaAsk.Fixed(new List<AreaAsk> { R(north, "out", "기지 북쪽 상자 방"), R(cave, "", "기지 동쪽 굴") }, n, v);
        Program.Check(mixed != null && mixed.Count == 3 && mixed[0] == "기지 범위를 고쳤어: 기지 동쪽 굴은 빼 두었어" && mixed[1] == "기지 범위: 기지 북쪽 상자 방은 판단에 남았어" && mixed[2] == "(빼려면 거기 서서 /ai base 범위 여기 빼기)",
            $"BASEAREAD1 하2: one as said and one not — the '고쳤어' line, then the notice in its own: {J(mixed)?.Replace("\n", " / ")}");
        // the game side says every line
        string body = Src("AIBaseArea.cs"); int at = body.IndexOf("AIBaseAreaAsk.Fixed(closed, m, v)", StringComparison.Ordinal);
        string near = at < 0 ? "" : body.Substring(at, Math.Min(300, body.Length - at));
        Program.Check(near.Contains("foreach (var line in fixedLines) SayOrHold(who, line);"),
            "BASEAREAD1 하2 wiring: Ask says each line of Fixed (a line at a time; held while no member is in the world)");
    }

    // 하4: the base point's wide zone chosen (never asked, F1) is told in the host's '/ai base 범위' and the upper report's area line
    static void Low4()
    {
        var m = AIBaseAreaMap.Build(Tpc()); var bz = m.Base;
        var v = AIBaseAreaRules.Check(m, Raw(bz.id)); var r = AIBaseAreaRules.Range(m, v.Base);
        var rec = AIBaseAreaRules.Record(m, r, v, "claude", "x", 1000);
        string with = AIBaseAreaReport.Area(rec, 1000 + 600, null, m), without = AIBaseAreaReport.Area(rec, 1000 + 600, null);
        string f = AIBaseAreaReport.Fields(rec, 1600, null, t => t, m);
        string want = $" · 기지가 넓은 굴 안({bz.Area}칸) — 굴 전체가 기지(판단·기지 상자 모두)";
        Program.Check(bz.Wide && with.EndsWith(want) && with == without + want && f.Contains(want) && !without.Contains("넓은 굴"),
            $"BASEAREAD1 하4: the base point's wide zone in the range is told (기지범위-판정-통일: the whole cave is the base, the base chest too) — {with}");
        // not told: a small base zone, another base point's map, a host range
        var n = AIBaseAreaMap.Build(Apart()); var vn = AIBaseAreaRules.Check(n, Raw(n.Base.id));
        var small = AIBaseAreaRules.Record(n, AIBaseAreaRules.Range(n, vn.Base), vn, "claude", "x", 1000);
        var host = AIBaseAreaRules.Record(m, r, v, "claude", "x", 1000); host.Source = "host";
        var moved = AIBaseAreaRules.Record(m, r, v, "claude", "x", 1000); moved.X = 5;
        Program.Check(!AIBaseAreaReport.Area(small, 1600, null, n).Contains("넓은 굴") && !AIBaseAreaReport.Area(host, 1600, null, m).Contains("넓은 굴") && !AIBaseAreaReport.Area(moved, 1600, null, m).Contains("넓은 굴"),
            "BASEAREAD1 하4: not told for a small base zone, a host range, or a map of another base point");
        string s = Src("AIBaseArea.cs");
        Program.Check(s.Contains("BaseAreaFact.Of(rec, UnixSec, WallAndStop(), _maps.TryGetValue(Main, out var m) ? m : null, NoticeNow())")
                      && s.Contains("AIBaseAreaReport.Area(rec, UnixSec, WallAndStop(), _maps.TryGetValue(Main, out var bm) ? bm : null)"),
            "BASEAREAD1 하4 wiring: the report part and '/ai base 범위' give the judged map (and the a · d′ note with the stop line, 묶음 4)");
    }

    // 하3 · 하4 (d1-low-fix-review.md 하-나): a wide base point zone answered '넣어' before F1 (Took "in") — the base chest takes the
    // whole cave and the area line says so
    static void Low3Line()
    {
        var m = AIBaseAreaMap.Build(Tpc()); var bz = m.Base;
        var v = AIBaseAreaRules.Check(m, Raw(bz.id)); var r = AIBaseAreaRules.Range(m, v.Base);
        var rec = AIBaseAreaRules.Record(m, r, v, "claude", "x", 1000);
        var old = AskOn(bz, "wide", "in", "기지 있는 상자 굴"); old.State = AIBaseAreaAsk.StResolved; old.Heard = false; rec.Asks.Add(old);
        string line = AIBaseAreaReport.Area(rec, 1600, null, m);
        Program.Check(line.EndsWith($" · 기지가 넓은 굴 안({bz.Area}칸) — 굴 전체가 기지(판단·기지 상자 모두)"),
            $"BASEAREAD1 하3·하4: an old '넣어' to the wide base point zone — the line says the base chest takes the whole cave: {line}");
    }

    // ------------------------------------------------------------------ 사용자 결정 2026-11-19 (d1-split, d1-low-fix-review.md 하-나)

    // '늘 나눔': a notice past 80 chars as one line (d1-low-fix-impl.md 덧붙임: the 38-char name) — its bracket in a line of its own, so
    // the command '/ai base 범위 여기 빼기 | 넣기' is whole in one line; every line 80 at most
    static void SplitLong()
    {
        var n = AIBaseAreaMap.Build(Apart()); var north = n.ZoneAt(0, 25);
        AreaAsk R(string took, string sh) { var a = AskOn(north, "unsure", took, sh); a.State = AIBaseAreaAsk.StResolved; a.Heard = false; return a; }
        var vIn = new AreaVerdict { Ok = true }; vIn.Base.Add(n.Base.id); vIn.Base.Add(north.id);
        var vOut = new AreaVerdict { Ok = true }; vOut.Base.Add(n.Base.id);
        const string name = "기지 북쪽 아주 긴 이름의 상자와 화분과 침대가 함께 있는 큰 방 옆 작은 공간";   // ('38자' in the doc) 44 chars: one line was 89
        const string outCmd = "/ai base 범위 여기 빼기", inCmd = "/ai base 범위 여기 넣기";
        bool Whole(List<string> l, string cmd) => l != null && l.All(x => x.Length <= 80 && x.Length > 0) && l.Count(x => x.Contains(cmd)) == 1
                                                  && l.Count(x => x.Contains("/ai")) == 1;
        string Show(List<string> l) => l == null ? "null" : string.Join(" / ", l.Select(x => $"\"{x}\"({x.Length})"));
        var kept = AIBaseAreaAsk.Fixed(new List<AreaAsk> { R("out", name) }, n, vIn);
        var left = AIBaseAreaAsk.Fixed(new List<AreaAsk> { R("in", name) }, n, vOut);
        Program.Check(name.Length == 44 &&("기지 범위: " + name + "은 판단에 남았어(빼려면 거기 서서 " + outCmd + ")").Length > 80
                      && kept != null && kept.Count == 2 && kept[0] == $"기지 범위: {name}은 판단에 남았어" && kept[1] == $"(빼려면 거기 서서 {outCmd})" && Whole(kept, outCmd)
                      && left != null && left.Count == 2 && left[0] == $"기지 범위: {name}은 판단에서 빠졌어" && left[1] == $"(넣으려면 거기 서서 {inCmd})" && Whole(left, inCmd),
            $"BASEAREAD1 split (사용자 결정 2026-11-19 '늘 나눔'): a 44-char name's notice ('38자' in d1-low-fix-impl.md) — the bracket a line apart, the command whole in one line, every line 80 at most: {Show(kept)} | {Show(left)}");
        // a name so long the first line is past 80 itself: that line split (Split) as before, the bracket line still whole and not split
        string huge = string.Join(" ", Enumerable.Repeat("아주 긴 이름의 방", 8));   // 87 chars
        var big = AIBaseAreaAsk.Fixed(new List<AreaAsk> { R("out", huge) }, n, vIn);
        Program.Check(big != null && big.Count == 3 && big[2] == $"(빼려면 거기 서서 {outCmd})" && Whole(big, outCmd) && string.Join(" ", big.Take(2)) == $"기지 범위: {huge}은 판단에 남았어",
            $"BASEAREAD1 split: a first line past 80 split by Split, the bracket line whole after it: {Show(big)}");
        // a notice without a bracket: one line
        var m = AIBaseAreaMap.Build(Apart()); var bz = m.Base;
        var small = new AreaAsk { State = AIBaseAreaAsk.StResolved, Took = "out", Short = "기지 방", No = "①", X0 = bz.x0, Y0 = bz.y0, X1 = bz.x1, Y1 = bz.y1, N = bz.Area };
        var vb = new AreaVerdict { Ok = true }; vb.Base.Add(bz.id);
        var one = AIBaseAreaAsk.Fixed(new List<AreaAsk> { small }, m, vb);
        Program.Check(!bz.Wide && one != null && one.Count == 2 && one[0] == "기지 범위: 기지 방은 판단에 남았어" && one[1] == "(빼려면 거기 서서 /ai base 범위 여기 빼기)",
            $"BASEAREAD1 split (기지범위 v2): a small base point zone '빼' the judge kept — '판단에 남았어' and its bracket a line apart, as any zone: {Show(one)}");
    }

    // 알려진 한계, 사용자 결정 2026-11-19 '그대로 둠' (d1-low-fix-review.md 2절 경로 ①②): D1 하1 clears Took, so ShareUses goes to
    // the base chest's 20-tile radius (not the whole cave) though the host said '넣어' to the wide cave — kept as it is; this test pins it
    // 기지범위-판정-통일 (2026-11-26): ShareUses is gone — the base chest takes the range either way, so the limit no longer bites; the
    // test keeps what D1 하1 does to Took
    static void KnownLimit1119()
    {
        var m = AIBaseAreaMap.Build(BaseAreaAskTests.Base(rails: false, cave: true));
        var A = m.ZoneAt(0, 0); var B = m.ZoneAt(8, 1); var C = m.ZoneAt(30, 0);
        string raw = "{\"base\":[\"" + A.id + "\",\"" + B.id + "\",\"" + C.id + "\"]}";
        long unix = 1000;
        AreaRecord Judge(AIBaseAreaSet set, AreaRecord prev)   // as BaseAreaShareTests.Wide (AIBaseArea.Apply → Ask → OpenAsks)
        {
            var v = AIBaseAreaRules.Check(m, raw); var rg = AIBaseAreaRules.Range(m, v.Base);
            var rec = AIBaseAreaRules.Record(m, rg, v, "claude", "fake", unix++);
            set.Put(rec);
            AIBaseAreaAsk.Settle(rec, m, v, rg, prev);
            AIBaseAreaAsk.Open(rec, m, AIBaseAreaAsk.Pick(m, v, rg, prev, rec.Asks, rec.Pins), "claude", unix++);
            return rec;
        }

        // 경로 ①: '넣어' to the wide cave, the question closed before a judgement (a day: stale), asked again — Took "", the radius
        var s1 = new AIBaseAreaSet(); var r1 = Judge(s1, null);
        var q = r1.Asks.Find(a => a.Why == "wide");
        AIBaseAreaAsk.Heard(r1, "claude", "@Claude ①은 넣어", 0, 0, unix++);
        bool usedIn = q != null && q.Took == "in";
        int expired = AIBaseAreaAsk.Expire(r1, (q?.Unix ?? 0) + AIBaseAreaAsk.OpenSec);
        bool stillAfterClose = q != null && q.State == AIBaseAreaAsk.StStale && q.Took == "in";
        var r1b = Judge(s1, r1);
        var q1 = r1b.Asks.Find(a => a.Why == "wide");
        bool reopened = q1 != null && q1.Open && q1.Times == 2 && q1.Took == "";
        Program.Check(C.Wide && usedIn && expired > 0 && stillAfterClose && reopened,
            $"BASEAREAD1 알려진 한계 (사용자 결정 2026-11-19 '그대로 둠', 경로 ①): '넣어' to a wide cave (whole cave {usedIn}), closed before a judgement (stale, still whole cave {stillAfterClose}), asked again: Took \"{q1?.Took}\" {reopened} (기지범위-판정-통일: the range is used either way)");

        // 경로 ②: '1번 넣어', then before a judgement '1번 넣고 2번 빼' or '1번 그대로 둬' — Took "", the radius
        foreach (var second in new[] { "@Claude 1번 넣고 2번 빼", "@Claude 1번 그대로 둬" })
        {
            var s2 = new AIBaseAreaSet(); var r2 = Judge(s2, null);
            var w = r2.Asks.Find(a => a.Why == "wide");
            var h1 = AIBaseAreaAsk.Heard(r2, "claude", "@Claude 1번 넣어", 0, 0, unix++);
            bool inFirst = w != null && w.Took == "in";
            var h2 = AIBaseAreaAsk.Heard(r2, "claude", second, 0, 0, unix++);
            bool cleared = h2.Kind == AskHeardKind.Answer && h2.Refs.Contains(w) && w.Took == "" && w.Open;
            Program.Check(h1.Kind == AskHeardKind.Answer && inFirst && cleared,
                $"BASEAREAD1 알려진 한계 (사용자 결정 2026-11-19 '그대로 둠', 경로 ②): '1번 넣어' (whole cave {inFirst}) then \"{second.Substring(8)}\" before a judgement: Took \"{w?.Took}\" (기지범위-판정-통일: the range is used either way)");
        }
    }

}
