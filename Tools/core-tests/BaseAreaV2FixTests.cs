// BaseAreaV2FixTests — 기지범위 v2 코드 검수 반영 (code-review-v2.md, 2026-11-26, HEAD 결정): each check fails on a48a3f8a.
//   중요 1  the read's mask uses the load circles taken when the objects were read (Read), not the end's; no circles → no judgement
//   중요 2  'the disk is the range' is one fact (AreaRecord.Disk): an empty answer with a host add pin not taken is still the disk; a
//           zone the host added lies over the disk; the file keeps the flag
//   중요 3  a new question takes the smallest number no open one has
//   중요 4  the answer's example says the opened question's own number
//   중요 5  the objects guard compares like with like (the same r and the same tiles not seen)
//   사소    the chooser's name in the endless lines, the p · q rejudge and the unseen question once an hour, Pick within two at a time
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class BaseAreaV2FixTests
{
    public static void Run() { Mask(); DiskOne(); Numbers(); Example(); Guard(); Small(); }

    static string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }
    static void Fill(AreaInput a, int x0, int y0, int x1, int y1, char c) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) a.Set(x, y, c); }
    static void Obj(AreaInput a, string id, string kind, int x, int y) { var o = new AreaObject { id = id, kind = kind }; o.tiles.Add((x, y)); a.objects.Add(o); a.Set(x, y, 'O'); }
    static List<LoadCircle> Circle(int x, int y, float keep, float start, float imm) => new List<LoadCircle> { new LoadCircle(x, y, keep, start, imm) };

    // ------------------------------------------------------------------ 중요 1

    static void Mask()
    {
        string rd = Src("AIBaseAreaRead.cs");
        Program.Check(rd.Contains("_run.circles = AIBaseStockReader.Circles(server);") && rd.Contains("AIBaseAreaScan.MaskUnloaded(a, run.circles)")
                      && !rd.Contains("AIBaseStockReader.Circles(run.server)") && rd.Contains("not judged on an unmasked map") && rd.Contains("Done(run, null);"),
            "BASEAREAV2FIX mask (검수 중요 1 · 사소 7): the circles taken in Read (the objects' frame) mask the read at its end; none or a failed mask → the read stops, no judgement on an unmasked map");
    }

    // ------------------------------------------------------------------ 중요 2

    // a room 7×7 round the base (the disk's inside), and east of it a big ground zone the host pinned a little of
    static AreaInput RoomAndField()
    {
        var a = AreaInput.Blank("w", 0, 0, 40);
        Fill(a, -3, -3, 3, 3, '.'); Obj(a, "InventoryChest", "chest", 2, 2);
        Fill(a, 10, -10, 30, 10, '.');
        Fill(a, 25, 25, 28, 28, '.');   // a small closed room NE (16 tiles), out of the disk
        return a;
    }

    static void DiskOne()
    {
        var a = RoomAndField(); var m = AIBaseAreaMap.Build(a);
        var field = m.ZoneAt(20, 0); var nest = m.ZoneAt(26, 26);
        var v = AIBaseAreaRules.Check(m, "{\"base\":[]}");
        var disk = AIBaseAreaRules.Disk(0, 0, AIBaseAreaMap.DiskR, "llm", m.Input.At);
        // the host pinned 4 tiles of the field (far from half of it): ApplyPins does not take it
        var pins = new AreaPins(); pins.PinZone(new[] { (20, 0), (21, 0), (20, 1), (21, 1) }, true, "호스트", 1);
        var warnings = new List<string>();
        var r = AIBaseAreaRules.ApplyPins(m, disk, pins, warnings);
        var rec = AIBaseAreaRules.Record(m, r, v, "claude", "", 1); rec.Pins = pins;
        var tr = rec.ToRange();
        Program.Check(field != null && r.IsDisk && warnings.Count == 1 && rec.Disk && rec.IsEmpty && pins.Add.Count > 0 && tr.IsDisk && tr.Inside.Count == 1257 && tr.Inside.Contains((0, 0)),
            $"BASEAREAV2FIX disk (검수 중요 2): an empty answer with a host add pin not taken is the disk ({tr.Inside.Count} tiles; was 0)");
        // a zone the host added lies over the disk: the disk and the zone, still the disk; the file keeps the flag and the zone's tiles
        var pins2 = new AreaPins(); pins2.PinZone(nest.tiles, true, "호스트", 1);
        var r2 = AIBaseAreaRules.ApplyPins(m, disk, pins2, null);
        var rec2 = AIBaseAreaRules.Record(m, r2, v, "claude", "", 1); rec2.Pins = pins2;
        var set = new AIBaseAreaSet(); set.Put(rec2);
        bool read = AIBaseAreaSet.TryRead(set.Write(), out var back);
        var rb = read ? back.Find(rec2.Id) : null; var tb = rb?.ToRange();
        Program.Check(nest != null && r2.IsDisk && r2.Zones.SequenceEqual(new[] { nest.id }) && r2.Inside.Contains((0, 0)) && r2.Inside.Contains((26, 26))
                      && set.Write().Contains("\"disk\":true") && rb != null && rb.Disk && rb.ZonesChosen.SequenceEqual(new[] { nest.id })
                      && tb.IsDisk && tb.Inside.Contains((0, 0)) && tb.Inside.Contains((26, 26)) && tb.Inside.Count == 1257 + nest.tiles.Count,
            $"BASEAREAV2FIX disk (검수 중요 2): a zone the host added lies over the disk (disk + {nest?.tiles.Count} tiles), \"disk\":true kept through the file ({tb?.Inside.Count})");
        // a file without the flag (the format of a48a3f8a): no zone and no inside is the disk
        var plain = new AreaRecord { Id = "base", X = 0, Y = 0, Source = "llm" };
        var s2 = new AIBaseAreaSet(); s2.Put(plain);
        string text = s2.Write().Replace(",\n \"disk\":true", "");
        Program.Check(AIBaseAreaSet.TryRead(text, out var b2) && b2.Find("base") is AreaRecord p2 && p2.Disk && p2.ToRange().Inside.Count == 1257,
            "BASEAREAV2FIX disk: a v2 record without the flag (no zone, no inside) reads as the disk");
        // the report says the host's zone over the disk
        string rep = AIBaseAreaReport.Area(rec2, 2, "");
        Program.Check(rep.Contains($"기준점 둘레 20칸({rec2.ToRange().Inside.Count}칸)으로 봐") && rep.Contains("호스트가 넣은 곳 1개"), $"BASEAREAV2FIX disk: the report (the disk's tiles in use) — {rep}");
    }

    // ------------------------------------------------------------------ 중요 3 · 4

    static AreaMap Cave128(out AreaVerdict v)
    {
        var c = AreaInput.Blank("w", 0, 0, 128, '.'); Obj(c, "InventoryChest", "chest", 2, 2);
        var m = AIBaseAreaMap.Build(c);
        v = AIBaseAreaRules.Check(m, "{\"base\":[\"" + m.Base.id + "\"]}");
        return m;
    }

    static void Numbers()
    {
        var m = Cave128(out var v);
        // ① answered (closed), ② open: the endless one is ①, not a second ②
        var rec = new AreaRecord();
        rec.Asks.Add(new AreaAsk { No = "①", State = AIBaseAreaAsk.StAnswered, Why = "unsure", X0 = 900, Y0 = 900, X1 = 901, Y1 = 901, N = 4, Key = AreaAsk.KeyOf(900, 900, 901, 901, 4), Unix = 1 });
        rec.Asks.Add(new AreaAsk { No = "②", State = AIBaseAreaAsk.StOpen, Why = "unsure", X0 = 950, Y0 = 950, X1 = 951, Y1 = 951, N = 4, Key = AreaAsk.KeyOf(950, 950, 951, 951, 4), Unix = 1 });
        var p = AIBaseAreaAsk.Pick(m, v, AIBaseAreaRules.Range(m, v.Base), null, rec.Asks);
        var o = AIBaseAreaAsk.Open(rec, m, p, "claude", 2);
        int twos = rec.Asks.Count(a => a.Open && a.No == "②");
        Program.Check(o.Count == 1 && o[0].Why == "endless" && o[0].No == "1번" && twos == 1,
            $"BASEAREAV2FIX numbers (검수 중요 3): ② open → the new endless question takes 1번 (no second 2번; the chat font has no ①) — got {(o.Count > 0 ? o[0].No : "none")}");
    }

    static void Example()
    {
        var m = Cave128(out var v);
        var rec = new AreaRecord();
        rec.Asks.Add(new AreaAsk { No = "①", State = AIBaseAreaAsk.StOpen, Why = "unsure", X0 = 900, Y0 = 900, X1 = 901, Y1 = 901, N = 4, Key = AreaAsk.KeyOf(900, 900, 901, 901, 4), Unix = 1 });
        var o = AIBaseAreaAsk.Open(rec, m, AIBaseAreaAsk.Pick(m, v, AIBaseAreaRules.Range(m, v.Base), null, rec.Asks), "claude", 2);
        var lines = AIBaseAreaAsk.Lines(o, "Claude", "gemini");
        string all = string.Join(" / ", lines);
        Program.Check(o.Count == 1 && o[0].No == "2번" && all.Contains("2번 넣어 / 2번 빼") && !all.Contains("1번 빼") && all.Contains("2번 어디?"),
            $"BASEAREAV2FIX example (검수 중요 4): the answer's example says the opened question's number — {all}");
        Program.Check(all.Contains("Gemini가 고른") && !all.Contains("Claude가 고른") && AIBaseAreaAsk.ChooserName("") == "AI" && AIBaseAreaAsk.ChooserName("gpt") == "GPT",
            "BASEAREAV2FIX example (검수 사소 2): the endless lines name the judging member (gemini → 'Gemini가 고른'), not always Claude");
    }

    // ------------------------------------------------------------------ 중요 5

    sealed class W
    {
        public readonly JudgeFlow F = new JudgeFlow();
        public readonly List<string> L = new List<string>();
        public long Now = 10_000_000;
        public IList<LoadCircle> C;
        public W(IList<LoadCircle> c) { C = c; F.Log = s => L.Add(s); }
        public JudgeDo Tick() => F.Tick(Now, () => C);
        public JudgeDo Until(long maxMs, long step = 1000) { for (long t = 0; t <= maxMs; t += step) { var d = Tick(); if (d.Act != JudgeAct.None) return d; Now += step; } return JudgeDo.Nothing; }
        public bool Logged(string part) => L.Exists(s => s.Contains(part));
    }

    static AreaInput Room20(int chests, int unseen)
    {
        var a = AreaInput.Blank("w", 0, 0, 20);
        Fill(a, -6, -6, 6, 6, '.');
        for (int i = 0; i < chests; i++) Obj(a, "InventoryChest", "chest", -5 + i, 5);
        if (unseen > 0) { Fill(a, 15, 15, 20, 20, '?'); a.unloaded = 36; }
        return a;
    }

    static void Guard()
    {
        var k = AIBaseAreaFlow.BaseArea();
        var w = new W(Circle(0, 0, 300f, 250f, 200f)); w.F.Register(k);
        w.F.Trigger(k, "base", 0, 0, JudgeWhy.First, w.Now, 0);
        var d1 = w.Until(30_000); var a1 = Room20(10, 0);
        w.F.MapRead(d1.Job, AIBaseAreaFlow.MapOf(a1, AIBaseAreaMap.Build(a1)), w.Now);
        var s1 = w.Tick();
        w.F.Replied(s1.Send, JudgeReply.Of(200, "{\"ok\":true,\"member\":\"claude\",\"kind\":\"base_area\",\"base\":{\"id\":\"base\",\"x\":0,\"y\":0},\"map_hash\":" + ExpJson.S(s1.Send.MapHash) + ",\"prompt_rev\":7,\"raw\":\"{\\\"base\\\":[]}\",\"error\":null}"), w.Now);
        var acc = w.Tick();
        // the next read at the same r but masked more (fewer objects seen): not compared with the whole one before — no defer
        w.F.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, w.Now);
        var d2 = w.Until(30_000); var a2 = Room20(4, 1);
        w.F.MapRead(d2.Job, AIBaseAreaFlow.MapOf(a2, AIBaseAreaMap.Build(a2)), w.Now);
        var s2 = w.Tick();
        Program.Check(acc.Act == JudgeAct.Accept && d2.Act == JudgeAct.Read && !w.Logged("deferred #") && !w.Logged("적음") && s2.Act == JudgeAct.Send,
            $"BASEAREAV2FIX guard (검수 중요 5): a read masked more than the one judged before (4 of 10 objects) is not held back as 'fewer objects' — {string.Join(" | ", w.L.Where(x => x.Contains("defer") || x.Contains("objects=")))}");
        // the same window again (same r, same tiles not seen) with fewer objects: still guarded
        var w2 = new W(Circle(0, 0, 300f, 250f, 200f)); w2.F.Register(k);
        w2.F.Trigger(k, "base", 0, 0, JudgeWhy.First, w2.Now, 0);
        var e1 = w2.Until(30_000);
        w2.F.MapRead(e1.Job, AIBaseAreaFlow.MapOf(a1, AIBaseAreaMap.Build(a1)), w2.Now);
        var t1 = w2.Tick();
        w2.F.Replied(t1.Send, JudgeReply.Of(200, "{\"ok\":true,\"member\":\"claude\",\"kind\":\"base_area\",\"base\":{\"id\":\"base\",\"x\":0,\"y\":0},\"map_hash\":" + ExpJson.S(t1.Send.MapHash) + ",\"prompt_rev\":7,\"raw\":\"{\\\"base\\\":[]}\",\"error\":null}"), w2.Now);
        w2.Tick();
        w2.F.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, w2.Now);
        var e2 = w2.Until(30_000); var a3 = Room20(4, 0);
        w2.F.MapRead(e2.Job, AIBaseAreaFlow.MapOf(a3, AIBaseAreaMap.Build(a3)), w2.Now);
        Program.Check(w2.Logged("deferred #"), "BASEAREAV2FIX guard: the same window (same r, nothing more masked) with fewer objects is still held back");
        string s = Src("AIBaseArea.cs");
        Program.Check(s.Contains("o.r == a.Radius && o.unl == a.unloaded ? o.n : -1") && s.Contains("o.r == m.Input.Radius && o.unl == m.Input.unloaded ? o.n : -1"),
            "BASEAREAV2FIX guard (검수 중요 5): the game's guard numbers (the judgement's read, the watch) only for the same r and the same tiles not seen");
    }

    // ------------------------------------------------------------------ 사소

    static void Small()
    {
        var w = new WatchVerdict { Rejudge = true }; w.Cases.Add("p");
        var w2 = new WatchVerdict { Rejudge = true }; w2.Cases.Add("p"); w2.Cases.Add("b");
        Program.Check(AIBaseAreaWatch.PqLimited(w, 1000, 1000 + 1800) && !AIBaseAreaWatch.PqLimited(w, 1000, 1000 + 3600) && !AIBaseAreaWatch.PqLimited(w2, 1000, 1000 + 60) && !AIBaseAreaWatch.PqLimited(w, 0, 5),
            "BASEAREAV2FIX hour (검수 사소 5): a rejudge by p · q alone within the hour is held; with an old case, after the hour or the first time it goes");
        // an 'unseen' endless question asked within the hour is not asked again under a new key
        var u = AreaInput.Blank("w", 0, 0, 40, '.'); Fill(u, 20, -40, 40, 40, '?'); Fill(u, -40, -40, -38, 40, '#'); Fill(u, -40, -40, 19, -38, '#'); Fill(u, -40, 38, 19, 40, '#');
        var mu = AIBaseAreaMap.Build(u); var vu = AIBaseAreaRules.Check(mu, "{\"base\":[\"" + mu.Base.id + "\"]}");
        var hist = new List<AreaAsk> { new AreaAsk { No = "①", State = AIBaseAreaAsk.StStale, Why = "endless", Kind = "unseen", X0 = 1, Y0 = 1, X1 = 2, Y1 = 2, N = 999, Key = AreaAsk.KeyOf(1, 1, 2, 2, 999), Unix = 10_000 } };
        var held = AIBaseAreaAsk.Pick(mu, vu, null, null, hist, null, 10_000 + 1200);
        var goes = AIBaseAreaAsk.Pick(mu, vu, null, null, hist, null, 10_000 + 3700);
        Program.Check(vu.Endless.Count == 1 && !held.Exists(p => p.Why == "endless") && goes.Exists(p => p.Why == "endless"),
            "BASEAREAV2FIX hour (검수 사소 3): an unseen endless question asked within the hour is not asked again (after the hour it is)");
        // Pick: two open → nothing picked (the endless one too)
        var m = Cave128(out var v);
        var two = new List<AreaAsk>
        {
            new AreaAsk { No = "①", State = AIBaseAreaAsk.StOpen, Why = "unsure", X0 = 900, Y0 = 900, X1 = 901, Y1 = 901, N = 4, Key = AreaAsk.KeyOf(900, 900, 901, 901, 4) },
            new AreaAsk { No = "②", State = AIBaseAreaAsk.StOpen, Why = "unsure", X0 = 950, Y0 = 950, X1 = 951, Y1 = 951, N = 4, Key = AreaAsk.KeyOf(950, 950, 951, 951, 4) },
        };
        Program.Check(AIBaseAreaAsk.Pick(m, v, AIBaseAreaRules.Range(m, v.Base), null, two).Count == 0, "BASEAREAV2FIX pick (검수 사소 4): two open → no pick (Open would open none)");
        // the empty answer is said once while the record before was the disk already
        Program.Check(Src("AIBaseArea.cs").Contains("(prev == null || !prev.Disk && !prev.EmptyCore)"), "BASEAREAV2FIX said once (검수 사소 6): the empty answer line not again over a disk record");
    }
}
