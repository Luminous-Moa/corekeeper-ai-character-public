// BASEAREARECHECK: a base range judged again (Core/AIBaseAreaRecheck.cs) — the change by the new map's zones (Diff: ids and tile counts
// not compared, the far tiles of a wide old record), a quiet judgement (Quiet: First, the judge's record of the point, an older prompt rev
// or a drop over the base point), the notice's words (Lines: 80 chars, two lines, two places named, the tail by the upper LLM, the head by
// why (the base point's room dropped, the map having it), the range commands in the tail when they fit), the redo's
// result said by the judgement that read the note (SaysNow), the redo note (RedoNote), the report's area_notice (Fields), and from the
// game's sources: no question after a quiet judgement, the notice state and its gate.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class BaseAreaRecheckTests
{
    public static void Run() { Same(); Wide(); Disk(); QuietWhy(); Words(); Heads(); Says(); Flow(); Note(); Notice(); Game(); }

    static void Check(bool ok, string what) => Program.Check(ok, "BASEAREARECHECK " + what);
    // the tail said when the upper LLM cannot take words: with the range commands, or without them when they do not fit
    static bool NoUpperEnd(string s) => s.EndsWith(AIBaseAreaRecheck.TailNoUpperCommand) || s.EndsWith(AIBaseAreaRecheck.TailNoUpper);
    static void Fill(AreaInput a, int x0, int y0, int x1, int y1, char c) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) a.Set(x, y, c); }
    static void Obj(AreaInput a, string id, string kind, int x, int y) { var o = new AreaObject { id = id, kind = kind }; o.tiles.Add((x, y)); a.objects.Add(o); }
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");

    // the core room A (±5), a corridor east, a room B with a chest
    static AreaInput Rooms()
    {
        var a = AreaInput.Blank("re", 0, 0, 40, '#');
        Fill(a, -5, -5, 5, 5, '.'); Fill(a, 6, 0, 11, 0, '.'); Fill(a, 12, -5, 22, 5, '.'); Obj(a, "WoodenChest", "chest", 12, 0);
        return a;
    }
    static AreaRecord RecOf(AreaMap m, AreaRange r, int rev = 0) { var rec = AIBaseAreaRules.Record(m, r, null, "claude", "", 1); rec.Source = "llm"; rec.PromptRev = rev == 0 ? AIBaseAreaMap.PromptRev : rev; return rec; }

    // 1. the same rooms judged on another map version (other ids, the neck cut now): no change
    static void Same()
    {
        var m3 = AIBaseAreaMap.Build(Rooms(), AIBaseAreaMap.MapVer); var m2 = AIBaseAreaMap.Build(Rooms(), 2);
        var A = m3.Base; var B = m3.ZoneAt(15, 1);
        if (A == null || B == null || A == B) { Check(false, "same: harness rooms not as meant"); return; }
        var prev = RecOf(m2, AIBaseAreaRules.Range(m2, m2.Zones.Where(z => z.id != "*").Select(z => z.id)), AIBaseAreaMap.PromptRev - 1);
        var d = AIBaseAreaRecheck.Diff(m3, prev, AIBaseAreaRules.Range(m3, m3.Zones.Where(z => z.id != "*").Select(z => z.id)));
        Check(!d.Changed && d.Lost.Count == 0 && d.Gained.Count == 0 && d.FarLost <= AIBaseAreaRecheck.FarTiles,
            $"same rooms on another map (ids, the neck): no change — lost {d.Lost.Count} gained {d.Gained.Count} far {d.FarLost}");
    }

    // 2. the record before: an endless cave over both rooms and far past the window; the new range the core room only
    static void Wide()
    {
        var m = AIBaseAreaMap.Build(Rooms(), AIBaseAreaMap.MapVer); var A = m.Base; var B = m.ZoneAt(15, 1);
        if (A == null || B == null) { Check(false, "wide: harness rooms not as meant"); return; }
        var prev = new AreaRecord { Source = "llm", X = 0, Y = 0, PromptRev = AIBaseAreaMap.PromptRev - 1, R = 128 };
        var big = new List<(int x, int y)>(); for (int x = -100; x <= 100; x++) for (int y = -100; y <= 100; y++) big.Add((x, y));
        prev.SetInside(big);
        var d = AIBaseAreaRecheck.Diff(m, prev, AIBaseAreaRules.Range(m, new[] { A.id }));
        Check(d.Changed && d.Lost.Contains(B) && !d.Lost.Contains(A) && d.FarLost > AIBaseAreaRecheck.FarTiles,
            $"wide record before (r 128): the room B lost, far tiles {d.FarLost} counted (more than {AIBaseAreaRecheck.FarTiles}) — changed");
    }

    // 3. the disk before: a core room inside it is no change; a zone mostly past the disk is gained
    static void Disk()
    {
        var a = AreaInput.Blank("re", 0, 0, 40, '#'); Fill(a, -5, -5, 5, 5, '.');
        var m = AIBaseAreaMap.Build(a, AIBaseAreaMap.MapVer);
        var disk = new AreaRecord { Source = "llm", X = 0, Y = 0, PromptRev = AIBaseAreaMap.PromptRev, Disk = true };
        var d = AIBaseAreaRecheck.Diff(m, disk, AIBaseAreaRules.Range(m, new[] { m.Base.id }));
        var l = AreaInput.Blank("re", 0, 0, 60, '#'); Fill(l, -5, -2, 55, 2, '.');
        var ml = AIBaseAreaMap.Build(l, 2);
        var dl = AIBaseAreaRecheck.Diff(ml, disk, AIBaseAreaRules.Range(ml, new[] { ml.Base.id }));
        Check(!d.Changed && dl.Changed && dl.Gained.Contains(ml.Base) && dl.Lost.Count == 0,
            $"the disk before: the core room inside it — no change; a long room mostly past it — gained ({dl.Gained.Count})");
    }

    static void QuietWhy()
    {
        AreaRecord R(string src = "llm", int rev = 0, int x = 0, bool drop = false)
        {
            var r = new AreaRecord { Source = src, X = x, Y = 0, PromptRev = rev == 0 ? AIBaseAreaMap.PromptRev : rev };
            if (drop) r.Pins.PinZone(new[] { (x, 0) }, false, "호스트", 1);
            return r;
        }
        int old = AIBaseAreaMap.PromptRev - 1;
        Check(AIBaseAreaRecheck.Quiet(R(rev: old), JudgeWhy.First, 0, 0) && AIBaseAreaRecheck.Quiet(R(drop: true), JudgeWhy.First, 0, 0)
              && !AIBaseAreaRecheck.Quiet(R(rev: old), JudgeWhy.HostAgain, 0, 0) && !AIBaseAreaRecheck.Quiet(R(rev: old), JudgeWhy.Changed, 0, 0)
              && !AIBaseAreaRecheck.Quiet(R("host", old), JudgeWhy.First, 0, 0) && !AIBaseAreaRecheck.Quiet(R(rev: old, x: 5), JudgeWhy.First, 0, 0)
              && !AIBaseAreaRecheck.Quiet(R(), JudgeWhy.First, 0, 0) && !AIBaseAreaRecheck.Quiet(null, JudgeWhy.First, 0, 0),
            "Quiet: entering (First) with the judge's record of the point — an older prompt rev or a drop over the base point; not a host's '다시', the watch, a host record, another point, a record of now");
    }

    // six small caves north of the base point (natural walls), sizes 25 … 40
    static AreaMap Caves()
    {
        var a = AreaInput.Blank("re", 0, 0, 40, '#');
        int i = 0;
        foreach (int x in new[] { -34, -22, -10, 2, 14, 26 }) { Fill(a, x, 10, x + 4, 14 + i % 4, '.'); i++; }
        return AIBaseAreaMap.Build(a, 2);
    }

    static void Words()
    {
        var m = Caves();
        var zs = m.Zones.Where(z => z.id != "*" && z.y0 >= 10).OrderByDescending(z => z.Area).ToList();
        if (zs.Count < 5) { Check(false, $"words: harness caves not as meant ({zs.Count})"); return; }
        var five = new RecheckDiff { Changed = true }; five.Lost.AddRange(zs.Take(5));
        var up = AIBaseAreaRecheck.Lines(five, m, false, true, 300); var cmd = AIBaseAreaRecheck.Lines(five, m, false, false, 300);
        string su = string.Join(" ", up), sc = string.Join(" ", cmd);
        Check(up.Count >= 1 && up.Count <= 2 && cmd.Count <= 2 && BaseAreaCoreTests.Glyphs(up) && BaseAreaCoreTests.Glyphs(cmd) && !su.Contains("뀌") && !sc.Contains("뀌")
              && su.StartsWith(AIBaseAreaRecheck.QuietHead) && su.Contains("그 밖 3곳을 범위에서 빼 두었어.") && su.EndsWith(AIBaseAreaRecheck.TailUpper) && NoUpperEnd(sc)
              && su.Contains($"({zs[0].Area}칸)") && su.Contains($"({zs[1].Area}칸)") && su.Split(new[] { "칸)" }, StringSplitOptions.None).Length == 3,
            $"Lines: five places lost — the two biggest named, '그 밖 3곳', 80 chars a line, two lines at most, the tail by the upper LLM — {string.Join(" / ", up)} | {string.Join(" / ", cmd)}");
        var both = new RecheckDiff { Changed = true }; both.Lost.Add(zs[0]); both.Gained.Add(zs[1]);
        var far = new RecheckDiff { Changed = true, FarLost = 7612 };
        string sb = string.Join(" ", AIBaseAreaRecheck.Lines(both, m, false, true, 300)), sf = string.Join(" ", AIBaseAreaRecheck.Lines(far, m, false, true, 300));
        var redoSame = AIBaseAreaRecheck.Lines(new RecheckDiff(), m, true, true, 1234);
        var quietSame = AIBaseAreaRecheck.Lines(new RecheckDiff(), m, false, true, 1234);
        string sr = string.Join(" ", AIBaseAreaRecheck.Lines(both, m, true, false, 300));
        Check(sb.Contains("빼 두었고") && sb.Contains("넣었어.") && sf.Contains("기지점에서 먼 곳(7,612칸)은 범위에서 빼 두었어.")
              && redoSame.Count == 1 && redoSame[0] == "다시 봤는데 기지 범위는 그대로야(1,234칸)." && quietSame.Count == 0 && sr.StartsWith(AIBaseAreaRecheck.RedoHead) && NoUpperEnd(sr)
              && BaseAreaCoreTests.Glyphs(redoSame),
            $"Lines: lost and gained in one sentence, the far tiles, a redo unchanged '그대로(n칸)' with no tail, a quiet one unchanged says nothing, a redo changed '다시 봤어.' — {sb} | {sf} | {redoSame.FirstOrDefault()}");
        // everything at once (lost, gained, far): still two lines at most, the tail kept whole
        var all = new RecheckDiff { Changed = true, FarLost = 7612 }; all.Lost.AddRange(zs.Take(3)); all.Gained.AddRange(zs.Skip(3));
        var la = AIBaseAreaRecheck.Lines(all, m, false, false, 300);
        Check(la.Count <= 2 && la.All(x => x.Length <= AIBaseAreaAsk.LineChars) && NoUpperEnd(string.Join(" ", la)),
            $"Lines: a long notice keeps the tail (two lines, 80 chars) — {string.Join(" / ", la)}");
    }

    // the head by why (the base point's room dropped before, a redo first) and the tail with no upper LLM (the range commands when they fit)
    static void Heads()
    {
        var m = Caves();
        var zs = m.Zones.Where(z => z.id != "*" && z.y0 >= 10).OrderByDescending(z => z.Area).ToList();
        if (zs.Count < 5) { Check(false, $"heads: harness caves not as meant ({zs.Count})"); return; }
        var both = new RecheckDiff { Changed = true }; both.Lost.Add(zs[0]); both.Gained.Add(zs[1]);
        // 1 · 2: the core room's head; the prompt's head without it
        string core = string.Join(" ", AIBaseAreaRecheck.Lines(both, m, false, true, 300, coreRoom: true));
        string plain = string.Join(" ", AIBaseAreaRecheck.Lines(both, m, false, true, 300));
        Check(core.StartsWith(AIBaseAreaRecheck.CoreRoomHead) && !core.Contains(AIBaseAreaRecheck.QuietHead) && core.EndsWith(AIBaseAreaRecheck.TailUpper)
              && plain.StartsWith(AIBaseAreaRecheck.QuietHead),
            $"Lines: a record that dropped the base point's room — its head says so; without it the new prompt's head — {core} | {plain}");
        // 3 · 4: a redo's head comes first; unchanged — a redo '그대로', a quiet one nothing
        string redo = string.Join(" ", AIBaseAreaRecheck.Lines(both, m, true, true, 300, coreRoom: true));
        var redoSame = AIBaseAreaRecheck.Lines(new RecheckDiff(), m, true, true, 1234, true);
        var quietSame = AIBaseAreaRecheck.Lines(new RecheckDiff(), m, false, true, 1234, true);
        Check(redo.StartsWith(AIBaseAreaRecheck.RedoHead) && !redo.Contains(AIBaseAreaRecheck.CoreRoomHead)
              && redoSame.Count == 1 && redoSame[0] == "다시 봤는데 기지 범위는 그대로야(1,234칸)." && quietSame.Count == 0,
            $"Lines: the core room's head — a redo's head first, a redo unchanged '그대로(n칸)', a quiet one unchanged nothing — {redo}");
        // 5: no upper LLM, a short body — the range commands in the tail
        var shortNo = AIBaseAreaRecheck.Lines(both, m, false, false, 300, coreRoom: true);
        string sn = string.Join(" ", shortNo);
        Check(shortNo.Count >= 1 && shortNo.Count <= 2 && BaseAreaCoreTests.Glyphs(shortNo) && sn.EndsWith(AIBaseAreaRecheck.TailNoUpperCommand) && !sn.Contains("다르면 말해 줘"),
            $"Lines: no upper LLM, a short notice — no LLM takes words now, the range commands said (two lines, 80 chars) — {string.Join(" / ", shortNo)}");
        // 6: no upper LLM, a long body — the commands left out before the body is cut
        var many = new RecheckDiff { Changed = true, FarLost = 7612 }; many.Lost.AddRange(zs.Take(5));
        var longNo = AIBaseAreaRecheck.Lines(many, m, false, false, 300, coreRoom: true);
        string ln = string.Join(" ", longNo);
        bool whole = ln.EndsWith(AIBaseAreaRecheck.TailNoUpperCommand)
                     || ln.EndsWith(AIBaseAreaRecheck.TailNoUpper) && ln.Substring(0, ln.Length - AIBaseAreaRecheck.TailNoUpper.Length).TrimEnd().EndsWith(".");
        Check(longNo.Count >= 1 && longNo.Count <= 2 && BaseAreaCoreTests.Glyphs(longNo) && NoUpperEnd(ln) && whole,
            $"Lines: no upper LLM, a long notice — the commands left out when they do not fit, the body not cut mid-sentence (two lines, 80 chars) — {string.Join(" / ", longNo)}");
        // 7: the words — the game font, a line's width, the core room's head no longer than the prompt's
        Check(BaseAreaCoreTests.Glyphs(new[] { AIBaseAreaRecheck.CoreRoomHead, AIBaseAreaRecheck.TailNoUpper, AIBaseAreaRecheck.TailNoUpperCommand })
              && AIBaseAreaRecheck.TailNoUpperCommand.Length <= AIBaseAreaAsk.LineChars && AIBaseAreaRecheck.CoreRoomHead.Length <= AIBaseAreaRecheck.QuietHead.Length,
            $"the words: no letter the game font lacks, the tail with the commands {AIBaseAreaRecheck.TailNoUpperCommand.Length} chars (one line), the core room's head {AIBaseAreaRecheck.CoreRoomHead.Length} ≤ {AIBaseAreaRecheck.QuietHead.Length}");
        // 9: a map with no core room (version 2), a drop pin over the base point — judged quietly, the prompt's head
        var m2 = AIBaseAreaMap.Build(Rooms(), 2); var m3 = AIBaseAreaMap.Build(Rooms(), AIBaseAreaMap.MapVer);
        var rec = new AreaRecord { Source = "llm", X = 0, Y = 0, PromptRev = AIBaseAreaMap.PromptRev };
        rec.Pins.PinZone(new[] { (0, 0) }, false, "호스트", 1);
        bool quiet = AIBaseAreaRecheck.Quiet(rec, JudgeWhy.First, 0, 0);
        bool core2 = quiet && AIBaseAreaRecheck.BaseDropped(rec) && AIBaseAreaMap.AlwaysBase(m2) != null;
        bool core3 = quiet && AIBaseAreaRecheck.BaseDropped(rec) && AIBaseAreaMap.AlwaysBase(m3) != null;
        var z2 = m2.Zones.FirstOrDefault(z => z.id != "*" && z.Area > 0);
        var d2 = new RecheckDiff { Changed = true }; if (z2 != null) d2.Lost.Add(z2);
        string s2 = z2 == null ? "" : string.Join(" ", AIBaseAreaRecheck.Lines(d2, m2, false, true, 300, coreRoom: core2));
        Check(quiet && AIBaseAreaRecheck.BaseDropped(rec) && AIBaseAreaMap.AlwaysBase(m2) == null && !core2 && core3 && z2 != null
              && s2.StartsWith(AIBaseAreaRecheck.QuietHead),
            $"a map with no core room: a drop over the base point is judged quietly with the prompt's head (the core room's head only with the room) — {s2}");
    }

    static void Says()
    {
        Check(AIBaseAreaRecheck.SaysNow(5, false, 5) && !AIBaseAreaRecheck.SaysNow(5, false, 6) && !AIBaseAreaRecheck.SaysNow(5, true, 5) && AIBaseAreaRecheck.SaysNow(5, true, 6),
            "SaysNow: a redo merged into a judgement not sent yet — that one says it; the one it reached was sent (once more after it) — not its answer (accept · failed · stand-in), only a later one");
    }

    // ---- the redo's judgement on the real runner (JudgeFlow.JobOf): a merge into a judgement not sent, one sent (once more after it),
    // a first failure's stand-in and the try again of the same number

    static JudgeKind Kind() => new JudgeKind
    {
        Name = "k", LoadTag = "k", Order = 0, PassOn = false, PromptRev = 7, AutoGapMs = 30 * 60_000, HostGapMs = 60_000, Radius = 64, WideRadius = 96, Members = new[] { "claude" },
        Read = a => !a.Failed && a.Raw == "ok" ? new JudgeRead { Next = JudgeNext.Accept, Verdict = "v" } : new JudgeRead { Next = JudgeNext.Fallback, Why = "bad" },
    };
    static JudgeReply Ok(JudgeSend s) => JudgeReply.Of(200, "{\"ok\":true,\"member\":" + ExpJson.S(s.Member) + ",\"kind\":" + ExpJson.S(s.Kind) + ",\"world\":\"w\",\"base\":{\"id\":" + ExpJson.S(s.BaseId)
        + ",\"x\":" + s.X + ",\"y\":" + s.Y + "},\"map_hash\":" + ExpJson.S(s.MapHash) + ",\"prompt_rev\":" + s.PromptRev + ",\"answer\":null,\"raw\":\"ok\",\"error\":null,\"detail\":null}");
    // the next thing the runner hands out within maxMs (a read is read at once with a made-up map; a send is answered by reply)
    static JudgeDo Next(JudgeFlow f, JudgeKind k, ref long now, long maxMs, Func<JudgeSend, JudgeReply> reply)
    {
        var circles = new List<LoadCircle> { new LoadCircle(0, 0, 300f, 250f, 200f) };
        for (long t = 0; t <= maxMs; t += 1000, now += 1000)
        {
            var d = f.Tick(now, () => circles);
            if (d.Act == JudgeAct.Read) { f.MapRead(d.Job, new JudgeMap { Payload = "m", Hash = "h", Objects = 10 }, now); t -= 1000; now -= 1000; continue; }
            if (d.Act == JudgeAct.Send) { if (reply == null) return d; f.Replied(d.Send, reply(d.Send), now); t -= 1000; now -= 1000; continue; }
            if (d.Act != JudgeAct.None) return d;
        }
        return JudgeDo.Nothing;
    }

    static void Flow()
    {
        var k = Kind();
        // not sent yet: a redo merged into it says at that number
        var f1 = new JudgeFlow(); f1.Register(k); long n1 = 10_000_000;
        f1.Trigger(k, "base", 0, 0, JudgeWhy.First, n1);
        f1.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, n1);
        var j1 = f1.JobOf(k, "base");
        var a1 = Next(f1, k, ref n1, 120_000, Ok);
        Check(j1.id > 0 && !j1.after && a1.Act == JudgeAct.Accept && a1.Job.Id == j1.id && AIBaseAreaRecheck.SaysNow(j1.id, j1.after, a1.Job.Id),
            $"JobOf: a redo merged into a judgement not sent — (#{j1.id}, after {j1.after}), its accept says the result");
        // sent: once more after it — the answer of that one says nothing, the next judgement (a higher number) says it
        var f2 = new JudgeFlow(); f2.Register(k); long n2 = 10_000_000;
        f2.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, n2);
        var s2 = Next(f2, k, ref n2, 120_000, null);
        f2.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, n2);
        var j2 = f2.JobOf(k, "base");
        f2.Replied(s2.Send, Ok(s2.Send), n2);
        var x2 = Next(f2, k, ref n2, 5_000, null);
        var y2 = Next(f2, k, ref n2, 180_000, Ok);
        Check(s2.Act == JudgeAct.Send && j2.id == s2.Job.Id && j2.after && x2.Act == JudgeAct.Accept && x2.Job.Id == j2.id && !AIBaseAreaRecheck.SaysNow(j2.id, j2.after, x2.Job.Id)
              && y2.Act == JudgeAct.Accept && y2.Job.Id > j2.id && AIBaseAreaRecheck.SaysNow(j2.id, j2.after, y2.Job.Id),
            $"JobOf: a redo while the judgement #{j2.id} was sent — after {j2.after}; that answer says nothing, the next one (#{y2.Job?.Id}) says it");
        // a first failure: the stand-in meanwhile (not final), the same number tried again — the redo kept says at its accept
        var f3 = new JudgeFlow(); f3.Register(k); long n3 = 10_000_000;
        f3.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, n3);
        var j3 = f3.JobOf(k, "base");
        var si = Next(f3, k, ref n3, 120_000, s => new JudgeReply { Http = 0 });
        var a3 = Next(f3, k, ref n3, 3 * 60_000, Ok);
        Check(si.Act == JudgeAct.StandIn && !si.Final && si.Job.Id == j3.id && a3.Act == JudgeAct.Accept && a3.Job.Id == j3.id && AIBaseAreaRecheck.SaysNow(j3.id, j3.after, a3.Job.Id),
            $"a first failed call: the stand-in meanwhile is not final (the redo kept), the try again of #{j3.id} says the result");
    }

    static void Note()
    {
        var from = new HostOrder { Id = 3, Text = "@Gemini 거기는 아니야", HasHostTile = true, HostX = 3, HostY = -20 };
        string n = AIBaseAreaAsk.RedoNote("Gemini", from, "남쪽 굴은 기지가 아니라고 함");
        var longFrom = new HostOrder { Id = 4, Text = new string('가', 200) };
        string ln = AIBaseAreaAsk.RedoNote("Gemini", longFrom, "요지 한 문장");
        string nn = AIBaseAreaAsk.RedoNote("Gemini", from, null);
        Check(n == "호스트(자리 3,-20)가 Gemini에게: \"@Gemini 거기는 아니야\" — 요지: 남쪽 굴은 기지가 아니라고 함" && ln.Length <= AIBaseAreaAsk.NoteChars && ln.EndsWith(" — 요지: 요지 한 문장") && ln.Contains("…\"")
              && !ln.Contains("자리") && nn == "호스트(자리 3,-20)가 Gemini에게: \"@Gemini 거기는 아니야\"",
            $"RedoNote: the host's line and the gist, 120 chars (the line cut first), the tile only when known, no gist no part — {n} | {ln}");
    }

    static void Notice()
    {
        var rec = new AreaRecord { Source = "llm", X = 0, Y = 0, PromptRev = AIBaseAreaMap.PromptRev, Unix = 1, Member = "claude" };
        rec.SetInside(new[] { (1, 1) }); rec.ZonesChosen.Add("A");
        string plain = AIBaseAreaReport.Fields(rec, 100, null, t => t), with = AIBaseAreaReport.Fields(rec, 100, null, t => t, null, ("판단 기준이 새로 나와 기지 범위를 다시 봤어.", 42));
        Check(!plain.Contains("area_notice") && plain == AIBaseAreaReport.Fields(rec, 100, null, t => t, null, null)
              && with == plain + ",\"area_notice\":{\"said\":\"판단 기준이 새로 나와 기지 범위를 다시 봤어.\",\"ago_s\":42}",
            $"Fields: area_notice with the open notice (what was said, seconds ago); none without it (the fields as before) — {with}");
    }

    // the game's side (Unity only): no question after a quiet judgement, the result told, the notice state, its gate
    static void Game()
    {
        string s = Src("AIBaseArea.cs"), pl = Src("AIPlanner.cs"), ap = Src("AIBaseAreaStopApply.cs");
        int ask = s.IndexOf("static void Ask(AreaRecord rec, AreaMap m, AreaVerdict v, AreaRange range, AreaRecord prev, JudgeJob job, bool quiet = false)", StringComparison.Ordinal);
        int q = ask < 0 ? -1 : s.IndexOf("if (quiet) { Log(\"ask: none opened — quiet rejudge\"); return; }", ask, StringComparison.Ordinal);
        int st = ask < 0 ? -1 : s.IndexOf("if (!AIBaseAreaStop.Asks(_set?.Stopped))", ask, StringComparison.Ordinal);
        int pick = ask < 0 ? -1 : s.IndexOf("AIBaseAreaAsk.Pick(", ask, StringComparison.Ordinal);
        Check(ask > 0 && q > ask && st > q && pick > st,
            "game: Ask returns before the stop's check and Pick when quiet — no 'changed' / unsure / dropped question after a quiet judgement");
        Check(s.Contains("bool quiet = d.Act == JudgeAct.Accept && AIBaseAreaRecheck.Quiet(prev, d.Job.Why, m.Input.baseX, m.Input.baseY);")
              && s.Contains("Ask(rec, m, v, range, prev, d.Job, quiet);") && s.Contains("bool told = Recheck(d.Job, m, before, _ranges[id], quiet, redo, tiles, coreRoom);") && s.Contains("if (!told && v != null && v.Empty")
              && s.Contains("if (redo && d.Final) RedoDropped(\"the last failure\");\n            redo = false;") && s.Contains("if (!_flow.Current(d)) { if (redo) RedoDropped(")
              && s.Contains("redo = redo && _redo.HasValue;"),
            "game: Apply — a quiet judgement or the redo's judgement told by Recheck (the empty answer's line not twice); a stand-in says no redo result and drops it only when final (a first failure keeps it for the try again), a generation up drops it; Recheck reads the redo only while it waits");
        int coreAt = s.IndexOf("bool coreRoom = quiet && AIBaseAreaRecheck.BaseDropped(prev) && AIBaseAreaMap.AlwaysBase(m) != null;", StringComparison.Ordinal);
        int unpinAt = s.IndexOf("pins.Unpin(core.tiles)", StringComparison.Ordinal);
        Check(coreAt > 0 && unpinAt > coreAt && s.Contains("Notify(who, upper => AIBaseAreaRecheck.Lines(diff, m, redo, upper, tiles, coreRoom));"),
            "game: Apply — the core room's head read before the core room leaves the drop pins (Unpin), only on a map with that room; the notice made with it when said");
        int enter = s.IndexOf("static void Enter(string w)", StringComparison.Ordinal), leave = s.IndexOf("static void Leave(string why)", StringComparison.Ordinal);
        int inEnter = enter < 0 ? -1 : s.IndexOf("_notice = null; _redo = null;", enter, StringComparison.Ordinal);
        int inLeave = leave < 0 ? -1 : s.IndexOf("_notice = null; _redo = null;", leave, StringComparison.Ordinal);
        Check(enter > 0 && leave > enter && inEnter > enter && inEnter < leave && inLeave > leave
              && s.Contains("public static bool NoticeOpen(string baseId, float at) => _notice.HasValue && _notice.Value.baseId == (baseId ?? Main) && _notice.Value.since <= at && at <= _notice.Value.until;")
              && s.Contains("const float NoticeOpenSec = 600f;") && s.Contains("NoticeNow());") && s.Contains("bool upper; using (AIAgent.Enter(who)) upper = AIPlanner.UpperUsable();"),
            "game: the notice — cleared on entering and leaving, open 10 min from when it was said (the host's line by its own time), the report's area_notice, the tail by the speaking member");
        Check(pl.Contains("&& AIBaseArea.NoticeOpen(AIWorldBaseSet.MainId, from.At);") && pl.Contains("AIWorldBaseRules.Gate(from, _baseOrdersApplied, noticeOpen);")
              && ap.Contains("reply = AIBaseArea.Redo(who?.Id, from, b?.Note);")
              && ap.Contains("evt?.Invoke(PolicyEventKind.BaseAreaRedo, orderId, reply);")
              && AIReportEvents.RenderEvent(EventRecord.PolicyBaseArea(PolicyEventKind.BaseAreaRedo, 3, new BaseAreaReply(AIBaseAreaStop.Redo, BaseAreaReplyKind.Judged, true, trig: JudgeTrig.Merged, waiting: true), 1, 100, 1), 0, 0) == "기지 범위 다시 봄(호스트 지시 #3)"
              && AIReportEvents.RenderEvent(EventRecord.PolicyBaseArea(PolicyEventKind.BaseAreaRedo, 3, new BaseAreaReply(AIBaseAreaStop.Redo, BaseAreaReplyKind.Judged, false, trig: JudgeTrig.Limited, waitSec: 0), 1, 100, 1), 0, 0) == "기지 범위 다시 보기 안 함: 기지 범위: 방금 다시 판단했음 — 1초 뒤 다시",
            "game: the answer's area_redo — the gate opened by the notice (area_redo only), applied through AIBaseArea.Redo with the note");
    }
}
