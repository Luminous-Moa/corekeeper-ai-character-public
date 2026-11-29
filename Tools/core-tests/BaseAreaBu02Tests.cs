// BaseAreaBu02Tests — 기지범위 v2 TPC 실기 bu02 결함 고침 A (2026-11-27, bu02-defects.md 2 · 4): each check fails on ea67da96.
//   결함 2  a judgement the host's answer drove asks no 'the range changed much' (a '빼' turning the endless cave into the disk asked
//           "크게 바뀜, 넣어/빼?" right after "고쳤어")
//   곁 4    the watch's p wants 8 tiles at least (a partial record with one unseen tile set it off on 1/1)
//   곁 3    '/ai base 범위 다시' says what it does (the notes left before go with it), not '(노트 없이)'
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class BaseAreaBu02Tests
{
    public static void Run() { Answered(); WatchP(); AgainWords(); }

    static string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }
    static void Fill(AreaInput a, int x0, int y0, int x1, int y1, char c) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) a.Set(x, y, c); }
    static void Obj(AreaInput a, string id, string kind, int x, int y) { var o = new AreaObject { id = id, kind = kind }; o.tiles.Add((x, y)); a.objects.Add(o); a.Set(x, y, 'O'); }

    // ------------------------------------------------------------------ 결함 2

    static void Answered()
    {
        // an open cave round the base: the llm record chose it all; the host said '빼' → the judgement answers {"base":[]} → the disk
        var c = AreaInput.Blank("w", 0, 0, 64, '.'); Obj(c, "InventoryChest", "chest", 2, 2);
        var m = AIBaseAreaMap.Build(c);
        var vAll = AIBaseAreaRules.Check(m, "{\"base\":[\"" + m.Base.id + "\"]}");
        var prev = AIBaseAreaRules.Record(m, AIBaseAreaRules.Range(m, vAll.Base), vAll, "claude", "", 1);
        prev.MapVer = AIBaseAreaMap.MapVer; prev.PromptRev = AIBaseAreaMap.PromptRev;
        var vNone = AIBaseAreaRules.Check(m, "{\"base\":[]}");
        var disk = AIBaseAreaRules.Disk(0, 0, AIBaseAreaMap.DiskR, "llm", m.Input.At);
        // the record as the game holds it while the answer's judgement comes back: the endless question open and heard
        var rec = new AreaRecord();
        rec.Asks.Add(new AreaAsk { No = "①", State = AIBaseAreaAsk.StOpen, Why = "endless", Kind = "edge", Heard = true, Took = "out", X0 = 900, Y0 = 900, X1 = 901, Y1 = 901, N = 4, Key = AreaAsk.KeyOf(900, 900, 901, 901, 4), Unix = 1 });
        bool heard = AIBaseAreaAsk.HostAnswered(rec);
        AIBaseAreaAsk.Settle(rec, m, vNone, disk, prev);   // the heard endless question resolved
        bool closed = rec.Asks.All(a => !a.Open);
        var plain = AIBaseAreaAsk.Pick(m, vNone, disk, prev, rec.Asks);
        var byHost = AIBaseAreaAsk.Pick(m, vNone, disk, prev, rec.Asks, null, 0, heard);
        bool notHeardAfter = !AIBaseAreaAsk.HostAnswered(rec);
        Program.Check(heard && closed && notHeardAfter && plain.Exists(p => p.Why == "changed") && !byHost.Exists(p => p.Why == "changed"),
            $"BASEAREABU02 answered (bu02 결함 2): a judgement the host's answer drove asks no 'the range changed much' (without the host: {plain.Count(p => p.Why == "changed")}, with: {byHost.Count(p => p.Why == "changed")})");
        // a judgement with no answer heard still asks it (the old rule)
        var rec2 = new AreaRecord();
        Program.Check(!AIBaseAreaAsk.HostAnswered(rec2) && AIBaseAreaAsk.Pick(m, vNone, disk, prev, rec2.Asks, null, 0, AIBaseAreaAsk.HostAnswered(rec2)).Exists(p => p.Why == "changed"),
            "BASEAREABU02 answered: no host answer → 'changed' asked as before");
        // the game: HostAnswered read before Settle (it clears Heard), handed to Pick
        string s = Src("AIBaseArea.cs");
        int ih = s.IndexOf("bool hostAnswered = AIBaseAreaAsk.HostAnswered(rec);", StringComparison.Ordinal), ist = s.IndexOf("var closed = AIBaseAreaAsk.Settle(rec, m, v, range, prev);", StringComparison.Ordinal);
        Program.Check(ih > 0 && ist > ih && s.Contains("AIBaseAreaAsk.Pick(m, v, range, prev, rec.Asks, rec.Pins, UnixSec, hostAnswered)"),
            "BASEAREABU02 answered: the game reads HostAnswered before Settle and gives it to Pick");
    }

    // ------------------------------------------------------------------ 곁 4

    static AreaInput Room(int r)
    {
        var a = AreaInput.Blank("w", 0, 0, r);
        Fill(a, -3, -3, 3, 3, '.');
        Obj(a, "InventoryChest", "chest", 2, 2);
        return a;
    }

    static void WatchP()
    {
        // one unseen tile next to the chosen room, seen now: 1/1 — not p any more
        var one = Room(20); one.Set(4, 0, '?');
        var m1 = AIBaseAreaMap.Build(one);
        var rec1 = AIBaseAreaRules.Record(m1, AIBaseAreaRules.Range(m1, new[] { m1.Base.id }), AIBaseAreaRules.Check(m1, "{\"base\":[\"" + m1.Base.id + "\"]}"), "claude", "", 1);
        var w1 = AIBaseAreaWatch.Changed(rec1, AIBaseAreaMap.Build(Room(20)));
        // 9 unseen tiles (a taller room's east side), seen now: p
        var nine = Room(20); Fill(nine, -3, 4, 3, 5, '.'); Fill(nine, 4, -3, 4, 5, '?');
        var m9 = AIBaseAreaMap.Build(nine);
        var rec9 = AIBaseAreaRules.Record(m9, AIBaseAreaRules.Range(m9, new[] { m9.Base.id }), AIBaseAreaRules.Check(m9, "{\"base\":[\"" + m9.Base.id + "\"]}"), "claude", "", 1);
        var seen9 = Room(20); Fill(seen9, -3, 4, 3, 5, '.');
        var w9 = AIBaseAreaWatch.Changed(rec9, AIBaseAreaMap.Build(seen9));
        int u1 = AreaTileRuns.Tiles(rec1.Unseen).Count, u9 = AreaTileRuns.Tiles(rec9.Unseen).Count;
        Program.Check(rec1.Partial && u1 == 1 && !w1.Cases.Contains("p") && rec9.Partial && u9 == 9 && w9.Cases.Contains("p") && w9.Rejudge,
            $"BASEAREABU02 watch p (bu02 곁 결함): one unseen tile seen (1/1) is no rejudge; 9 of 9 is (8 at least) — unseen {u1} / {u9}, {string.Join(" / ", w1.Why.Concat(w9.Why))}");
    }

    // ------------------------------------------------------------------ 곁 3

    static void AgainWords()
    {
        string later = AIBaseAreaReport.Again(JudgeTrig.Later, false, 0);
        Program.Check(later == "기지 범위: 다시 판단할게(전에 남긴 말도 함께 봐)" && !later.Contains("노트 없이"),
            $"BASEAREABU02 again (bu02 곁): '/ai base 범위 다시' says the notes left before go with it — {later}");
    }
}
