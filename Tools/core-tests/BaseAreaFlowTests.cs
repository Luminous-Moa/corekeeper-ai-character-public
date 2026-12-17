// BaseAreaFlowTests — 기지범위LLM S4 C1 (Core/AIBaseAreaFlow.cs; design-s4.md 3 · 4 · 6.1~6.4 · 6.8 · 7장, 2026-11-15): the judge
// runner with a fake clock and made-up replies — the triggers, the generation and late answers, the load wait (LoadHold on the
// Immediate circles, the object-count guard), the replies sorted (the two 400s), the member order and passing on, the calls tried
// again (1 · 5 · 15 · 60 min), the stand-in rule, the rate limits, two kinds in one line (passOn on / off), and the wiring (nothing
// in the mod calls it yet).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class BaseAreaFlowTests
{
    public static void Run() { Happy(); LoadWait(); ReadEnd(); Guard(); Lates(); Sorting(); PassOn(); Retries(); BadOnes(); Wider(); Limits(); T1Waits(); OwnKindMoved(); Joined(); TwoKinds(); FirstAndStandIn(); Body(); RetryNoteFix(); Review(); Wiring(); HourR1(); }

    // ------------------------------------------------------------------ the harness: a world's flow on a fake clock

    sealed class W
    {
        public readonly JudgeFlow F = new JudgeFlow();
        public readonly List<string> L = new List<string>();
        public long Now = 10_000_000;
        public IList<LoadCircle> C = Here(0, 0);
        public int Looks;
        public W() { F.Log = s => L.Add(s); }
        public JudgeDo Tick() => F.Tick(Now, () => { Looks++; return C; });
        // C1 검수 L6: a kind is registered before it is triggered (the game registers its kinds once a flow)
        public JudgeTrig Trigger(JudgeKind k, string baseId, int x, int y, JudgeWhy why, long now, int minR = 0, string member = null, bool ownKind = false, bool bypassCap = false)
        {
            if (k != null && !F.Registered(k)) F.Register(k);
            return F.Trigger(k, baseId, x, y, why, now, minR, member, ownKind, bypassCap);
        }
        // a tick a step until something is to be done (the clock stays at that tick)
        public JudgeDo Until(long maxMs, long step = 1000)
        {
            for (long t = 0; t <= maxMs; t += step) { var d = Tick(); if (d.Act != JudgeAct.None) return d; Now += step; }
            return JudgeDo.Nothing;
        }
        public bool Logged(string part) => L.Exists(s => s.Contains(part));
        public int Count(string part) => L.FindAll(s => s.Contains(part)).Count;
    }
    static List<LoadCircle> Here(int x, int y) => new List<LoadCircle> { new LoadCircle(x, y, 300f, 250f, 200f) };

    // a kind with a made-up reader: "ok" accept, "wide" the wider window once, anything else a bad answer (asked again once)
    static JudgeKind Fake(string name, int order, bool passOn) => new JudgeKind
    {
        Name = name, LoadTag = name, Order = order, PassOn = passOn, PromptRev = 7, AutoGapMs = 30 * 60_000, HostGapMs = 60_000, Radius = 64, WideRadius = 96,
        Members = passOn ? new[] { "claude", "gpt", "gemini" } : new[] { "claude" },
        Read = a =>
        {
            string r = a.Failed ? "" : a.Raw;
            if (r == "ok") return new JudgeRead { Next = JudgeNext.Accept, Verdict = "v" + a.Asked };
            if (r == "wide") return new JudgeRead { Next = a.WiderTried ? JudgeNext.Accept : JudgeNext.AskWider, Verdict = "w" };
            return a.Asked < 2 ? new JudgeRead { Next = JudgeNext.AskAgain, Retry = "again:" + r } : new JudgeRead { Next = JudgeNext.Fallback, Why = "bad twice" };
        },
    };
    static JudgeMap M(int objects = 100, string hash = "h1") => new JudgeMap { Payload = "map:" + hash, Hash = hash, Objects = objects };

    // the window read (waiting for the load first) and the request sent
    static JudgeSend Send(W w, JudgeMap m = null)
    {
        var d = w.Until(30_000);
        if (d.Act != JudgeAct.Read) { Program.Check(false, "BASEAREAFLOW harness: a read was wanted, got " + d.Act); return null; }
        w.F.MapRead(d.Job, m ?? M(), w.Now);
        var s = w.Tick();
        if (s.Act != JudgeAct.Send) { Program.Check(false, "BASEAREAFLOW harness: a send was wanted, got " + s.Act); return null; }
        return s.Send;
    }
    static JudgeSend SendNow(W w) { var s = w.Until(2_000); return s.Act == JudgeAct.Send ? s.Send : null; }
    static string Q(string s) => ExpJson.S(s);
    static JudgeReply Ok(JudgeSend s, string raw, string error = null, string kind = null, string hash = null, int dx = 0, int rev = int.MinValue)
        => JudgeReply.Of(200, "{\"ok\":" + (error == null ? "true" : "false") + ",\"member\":" + Q(s.Member) + ",\"kind\":" + Q(kind ?? s.Kind) + ",\"world\":\"w\",\"base\":{\"id\":" + Q(s.BaseId)
            + ",\"x\":" + (s.X + dx) + ",\"y\":" + s.Y + "},\"map_hash\":" + Q(hash ?? s.MapHash) + ",\"prompt_rev\":" + (rev == int.MinValue ? s.PromptRev : rev)
            + ",\"answer\":null,\"raw\":" + Q(raw) + ",\"error\":" + (error == null ? "null" : Q(error)) + ",\"detail\":null}");
    static JudgeReply Err(int http, string error, string detail = "d") => JudgeReply.Of(http, "{\"ok\":false,\"error\":" + Q(error) + ",\"detail\":" + Q(detail) + "}");

    // a small real map: a 7×7 room round the base in rock (zone A, not at the window's edge)
    static AreaInput Room(int bx = 0, int by = 0, int r = AIBaseAreaMap.Radius)
    {
        var a = AreaInput.Blank("w", bx, by, r);
        for (int x = bx - 3; x <= bx + 3; x++) for (int y = by - 3; y <= by + 3; y++) a.Set(x, y, '.');
        var o = new AreaObject { id = "Chest", kind = "chest" }; o.tiles.Add((bx + 2, by + 2)); a.objects.Add(o); a.Set(bx + 2, by + 2, 'O');
        return a;
    }

    // ------------------------------------------------------------------ the paths

    static void Happy()
    {
        var w = new W();
        var kind = AIBaseAreaFlow.BaseArea();
        var t = w.Trigger(kind, "base", 0, 0, JudgeWhy.First, w.Now);
        var d = w.Until(30_000);
        long waited = d.Act == JudgeAct.Read ? d.Job.Id : -1;
        Program.Check(t == JudgeTrig.Queued && d.Act == JudgeAct.Read && d.Job.R == 20 && d.Job.LoadKey == "basearea:base:0,0:r20" && w.Logged("trigger T1 base_area base (0,0) #1 r=20")
                      && w.Logged("wait load key basearea:base:0,0:r20 held after 3초") && w.Looks == 4,
            "BASEAREAFLOW happy: T1 queued → the window r=20 (기지범위 v2: the first step) looked at once a second, held after 3 s (4 looks) → read (key basearea:base:0,0:r20)");
        var a = Room(r: 20); var m = AIBaseAreaMap.Build(a);
        w.F.MapRead(d.Job, AIBaseAreaFlow.MapOf(a, m), w.Now);
        var s = w.Tick();
        Program.Check(s.Act == JudgeAct.Send && s.Send.Member == "claude" && s.Send.PromptRev == 7 && s.Send.MapHash == AIBaseAreaMap.MapHash(a) && s.Send.What == "first" && s.Send.Map == m
                      && s.Send.Gen == 0 && w.F.InFlight == s.Send && w.Logged("send #1 member=claude hash=" + s.Send.MapHash + " rev=7 kind=first base_area base r=20"),
            "BASEAREAFLOW happy: the map read → sent to claude with rev 7 and the map's hash (the request kept on its way)");
        w.Now += 5600;
        w.F.Replied(s.Send, Ok(s.Send, "생각: {\"base\":[\"" + m.Base.id + "\"],\"why\":\"방\"}", "parse"), w.Now);
        var acc = w.Tick();
        var v = acc.Verdict as AreaVerdict;
        Program.Check(acc.Act == JudgeAct.Accept && acc.Final && acc.Map == m && v != null && v.Ok && v.Base.Contains(m.Base.id) && w.F.InFlight == null && w.F.Active == null && w.F.Jobs.Count == 0
                      && w.Logged("reply #1 ms=5600 http=200 error=parse next=Accept") && w.Tick().Act == JudgeAct.None,
            "BASEAREAFLOW happy: a 200 with error parse but a raw is read by C# Check → Accept with the verdict (the bridge's parse is advice); then nothing to do");
    }

    static void LoadWait()
    {
        var w = new W { C = new List<LoadCircle>() };
        w.Trigger(Fake("k", 0, true), "base", 0, 0, JudgeWhy.Test, w.Now);
        var none = w.Until(6 * 60_000, 500);
        Program.Check(none.Act == JudgeAct.None && w.Looks == 361 && w.Count("held=false since") == 1 && w.Logged("held=false since 5분"),
            $"BASEAREAFLOW wait: no one near → no read in 6 min; looked at once a second though ticked twice a second ({w.Looks}); one log line at 5 min");
        w.C = Here(300, 0);
        var far = w.Until(10_000);
        w.C = Here(10, -10);
        var d = w.Until(10_000);
        Program.Check(far.Act == JudgeAct.None && d.Act == JudgeAct.Read,
            "BASEAREAFLOW wait: someone 300 tiles off holds nothing; someone near → read after 3 s (the base tile need not be the circle's middle)");
    }

    static void ReadEnd()
    {
        var w = new W();
        var k = Fake("k", 0, true);
        w.Trigger(k, "base", 0, 0, JudgeWhy.Test, w.Now);
        var d = w.Until(30_000);
        w.Now += 3500;   // the read took 3.5 s and nobody looked meanwhile (the circle could have gone): not held at its end
        w.F.MapRead(d.Job, M(), w.Now);
        bool dropped = w.Logged("not held at the end") && d.Job.State == JudgeState.Waiting;
        var again = w.Until(30_000);
        w.F.MapRead(again.Job, new JudgeMap { Payload = "m", Hash = "h", Objects = 5, CanJudge = false, Why = "기지 지점 칸이 로드 안 됨" }, w.Now);
        long at = w.Now;
        var next = w.Until(30_000, 500);
        Program.Check(dropped && again.Act == JudgeAct.Read && w.Logged("cannot judge: 기지 지점 칸이 로드 안 됨") && next.Act == JudgeAct.Read && next.Job.LoadKey == "k:base:0,0:r64" && w.Now - at >= 13_000,
            $"BASEAREAFLOW read: a read whose window is not held at its end is dropped (wait again); one that cannot be judged waits 10 s and a new 3 s hold ({w.Now - at} ms)");
        // 검수 L3: cannot be judged again in a row → resting 1 · 5 · 15 · 60 min, the line let go (another kind runs meanwhile)
        w.F.MapRead(next.Job, new JudgeMap { Payload = "m", Hash = "h", Objects = 5, CanJudge = false, Why = "로드 안 된 칸" }, w.Now);
        bool rest1 = next.Job.State == JudgeState.Resting && next.Job.NotBefore == w.Now + 60_000 && w.F.Active == null && w.Logged("cannot judge 2 times: 로드 안 된 칸 — resting 1분");
        w.Trigger(Fake("other", 1, false), "base", 0, 0, JudgeWhy.Test, w.Now);
        var os = Send(w);
        w.F.Replied(os, Ok(os, "ok"), w.Now); w.Tick();
        var n3 = w.Until(2 * 60_000);
        w.F.MapRead(n3.Job, new JudgeMap { Payload = "m", Hash = "h", Objects = 5, CanJudge = false, Why = "로드 안 된 칸" }, w.Now);
        Program.Check(rest1 && os != null && os.Kind == "other" && n3.Act == JudgeAct.Read && n3.Job == next.Job && next.Job.NotBefore == w.Now + 5 * 60_000 && next.Job.NoJudge == 3,
            "BASEAREAFLOW read (검수 L3): cannot be judged in a row → resting 1 min, then 5 min (the steps of the retries); another kind is sent meanwhile");
        var n4 = w.Until(6 * 60_000);
        next = n4;
        w.F.MapRead(next.Job, new JudgeMap { Payload = "m", Hash = "h", Objects = 5, NeedsWider = true }, w.Now);
        var wide = w.Until(30_000);
        w.F.MapRead(wide.Job, new JudgeMap { Payload = "m96", Hash = "h96", Objects = 5, NeedsWider = true }, w.Now);
        var s = w.Tick();
        Program.Check(wide.Act == JudgeAct.Read && wide.Job.R == 96 && wide.Job.LoadKey == "k:base:0,0:r96" && w.Logged("needs_wider → r=96") && s.Act == JudgeAct.Send && s.Send.R == 96 && s.Send.MapHash == "h96",
            "BASEAREAFLOW read: NeedsWider → read once more at r=96 (its own load key); at 96 it is sent (no wider read past it)");
        w.F.MapRead(s.Job, M(), w.Now);
        Program.Check(w.Logged("read dropped #" + s.Job.Id + ": not reading (Sent)"), "BASEAREAFLOW read: a read handed back when the job is not reading (sent) is ignored");
    }

    static void Guard()
    {
        var w = new W();
        var k = Fake("k", 0, true);
        w.Trigger(k, "base", 0, 0, JudgeWhy.Test, w.Now);
        var d = w.Until(30_000);
        w.F.MapRead(d.Job, new JudgeMap { Payload = "m", Hash = "a", Objects = 850, PrevObjects = 1000 }, w.Now);
        var d2 = w.Until(30_000);
        bool fresh = w.Logged("deferred #1 objects 850<1000×0.9 (1/2)") && d2.Act == JudgeAct.Read;
        w.F.MapRead(d2.Job, new JudgeMap { Payload = "m", Hash = "a", Objects = 860, PrevObjects = 1000 }, w.Now);
        var d3 = w.Until(30_000);
        w.F.MapRead(d3.Job, new JudgeMap { Payload = "m", Hash = "a", Objects = 870, PrevObjects = 1000 }, w.Now);
        var s = w.Tick();
        Program.Check(fresh && w.Logged("(2/2)") && s.Act == JudgeAct.Send && s.Job.Warnings.Contains("물체 수가 앞 판단보다 13% 적음(870/1000)"),
            "BASEAREAFLOW guard: fewer than 90 % of the objects judged before → wait a fresh 3 s and read again, twice; the third read is judged with a warning in the record");
        w.F.Replied(s.Send, Ok(s.Send, "ok"), w.Now);
        w.Tick();
        // the flow's own memory: the map judged had 870; the next judgement of this base at r=64 compares with it
        w.Trigger(k, "base", 0, 0, JudgeWhy.Test, w.Now);
        var e = w.Until(30_000);
        w.F.MapRead(e.Job, new JudgeMap { Payload = "m", Hash = "b", Objects = 700 }, w.Now);
        var e2 = w.Until(30_000);
        w.F.MapRead(e2.Job, new JudgeMap { Payload = "m", Hash = "b", Objects = 800 }, w.Now);
        Program.Check(e.Act == JudgeAct.Read && w.Logged("objects 700<870×0.9") && e2.Act == JudgeAct.Read && w.Tick().Act == JudgeAct.Send && w.Logged("(앞 판단 870)"),
            "BASEAREAFLOW guard: no count given → the flow's memory of the map judged before at this r (870); 90 % or more goes on");
    }

    static void Lates()
    {
        // T2 while the answer is on its way: the old job ends, the request is not cut (answered late, dropped); the new base's read
        // goes on meanwhile, its send waits for the request on its way
        var w = new W();
        var k = AIBaseAreaFlow.BaseArea();
        var a = Room(); var m = AIBaseAreaMap.Build(a);
        w.Trigger(k, "base", 0, 0, JudgeWhy.Test, w.Now);
        var d = w.Until(30_000); w.F.MapRead(d.Job, AIBaseAreaFlow.MapOf(a, m), w.Now);
        var s1 = w.Tick().Send;
        var t = w.Trigger(k, "base", 40, 0, JudgeWhy.Moved, w.Now);
        var b = Room(40, 0); var mb = AIBaseAreaMap.Build(b);
        var d2 = w.Until(30_000); w.F.MapRead(d2.Job, AIBaseAreaFlow.MapOf(b, mb), w.Now);
        var blocked = w.Until(5_000);
        w.F.Replied(s1, Ok(s1, "{\"base\":[\"" + m.Base.id + "\"]}"), w.Now);
        var s2 = w.Tick();
        Program.Check(t == JudgeTrig.Restarted && d2.Act == JudgeAct.Read && d2.Job.LoadKey == "basearea:base:40,0:r20" && blocked.Act == JudgeAct.None && w.Logged("late #1 (세대 0≠1)")
                      && s2.Act == JudgeAct.Send && s2.Send.Gen == 1 && s2.Send.X == 40 && w.F.Jobs.Count == 1,
            "BASEAREAFLOW late: T2 while sent → generation 1, the old job ends; the new base waits and reads (key with x 40), its send waits for the one on its way; the old answer is dropped late (세대 0≠1), nothing accepted; then the new one is sent");
        // what came back is not what was sent (same generation): late, and the job tries the call again (not stuck)
        w.F.Replied(s2.Send, Ok(s2.Send, "{\"base\":[\"A\"]}", hash: "other"), w.Now);
        var si = w.Tick();
        Program.Check(w.Logged("late #2 (해시 other≠") && si.Act == JudgeAct.StandIn && !si.Final && s2.Job.State == JudgeState.Resting && w.Logged("retry #" + s2.Job.Id + " at +1분"),
            "BASEAREAFLOW late: a reply giving back another map_hash is late; the job is the same generation so it is a failed call (the stand-in meanwhile, tried again at +1 min)");
        foreach (var (what, rep) in new (string, Func<JudgeSend, JudgeReply>)[] { ("기지 (41,0)≠(40,0)", x => Ok(x, "ok", dx: 1)), ("rev 3≠4", x => Ok(x, "ok", rev: 3)), ("kind base_plan≠base_area", x => Ok(x, "ok", kind: "base_plan")) })
        {
            var ws = new JudgeSend { Kind = "base_area", BaseId = "base", X = 40, Y = 0, MapHash = "h", PromptRev = 4, Gen = 1 };
            Program.Check(JudgeFlow.Late(ws, rep(ws), 1) == what, $"BASEAREAFLOW late: {what} → late");
        }
        Program.Check(JudgeFlow.Late(new JudgeSend { Gen = 2 }, Err(409, "busy"), 2) == "" && JudgeFlow.Late(new JudgeSend { Gen = 1 }, Err(409, "busy"), 2) == "세대 1≠2",
            "BASEAREAFLOW late: an error envelope (no echo) is checked by the generation alone");
        // a host fix of the range (pins / set / reload) bumps the generation: the answer on its way does not cover it
        var h = new W();
        h.Trigger(k, "base", 0, 0, JudgeWhy.Test, h.Now);
        var hd = h.Until(30_000); h.F.MapRead(hd.Job, AIBaseAreaFlow.MapOf(a, m), h.Now);
        var hs = h.Tick().Send;
        int ended = h.F.Bump("base_area", "base", "host pins drop");
        h.F.Replied(hs, Ok(hs, "{\"base\":[\"" + m.Base.id + "\"]}"), h.Now);
        Program.Check(ended == 1 && h.Tick().Act == JudgeAct.None && h.Logged("cancel #1 base_area base (host pins drop)") && h.Logged("late #1 (세대 0≠1)") && h.F.Gen("base_area", "base") == 1,
            "BASEAREAFLOW late: a host fix while the answer is on its way (generation up) — the answer comes late and is dropped: the host's range stands (검수 M5)");
        h.F.Replied(hs, Ok(hs, "ok"), h.Now);
        Program.Check(h.Logged("reply #1 ignored: not the request on its way"), "BASEAREAFLOW late: a reply to a request no longer on its way is ignored");
        // lost: no reply in 180 s → a failed call
        var l = new W(); l.Trigger(Fake("k", 0, true), "base", 0, 0, JudgeWhy.Test, l.Now);
        var ls = Send(l);
        l.Now += 181_000;
        var li = l.Tick();
        Program.Check(l.Logged("lost #1: no reply in 180 s") && li.Act == JudgeAct.StandIn && l.F.InFlight == null && ls.Job.State == JudgeState.Resting,
            "BASEAREAFLOW late: no reply in 180 s (the mod waits 160) → the request is let go as a failed call");
    }

    static void Sorting()
    {
        var cases = new (JudgeReply r, JudgeReplyKind want, string what)[]
        {
            (new JudgeReply { Http = 0 }, JudgeReplyKind.CallFailed, "no connection"),
            (new JudgeReply { Http = 200, TimedOut = true }, JudgeReplyKind.CallFailed, "160 s ran out"),
            (Err(409, "busy"), JudgeReplyKind.CallFailed, "409 busy"),
            (Err(400, "unknown member"), JudgeReplyKind.PassOn, "400 unknown member"),
            (Err(400, "bad request", "map_text too long"), JudgeReplyKind.BadRequest, "400 bad request"),
            (Err(429, "limit"), JudgeReplyKind.PassOn, "429 limit"),
            (Err(503, "login"), JudgeReplyKind.PassOn, "503 login"),
            (Err(503, "auth"), JudgeReplyKind.PassOn, "503 auth"),
            (Err(503, "spawn"), JudgeReplyKind.PassOn, "503 spawn (CLI not found: 검수 L5)"),
            (Err(500, "bridge"), JudgeReplyKind.CallFailed, "500 bridge"),
            (JudgeReply.Of(200, "{\"raw\":\"x\",\"error\":\"timeout\"}"), JudgeReplyKind.CallFailed, "200 timeout (text kept)"),
            (JudgeReply.Of(200, "{\"raw\":\"\",\"error\":\"spawn\"}"), JudgeReplyKind.CallFailed, "200 spawn"),
            (JudgeReply.Of(200, "{\"raw\":\"x\",\"error\":\"interrupted\"}"), JudgeReplyKind.CallFailed, "200 interrupted"),
            (JudgeReply.Of(200, "{\"raw\":\"\",\"error\":\"too_long\"}"), JudgeReplyKind.BadAnswer, "200 too_long"),
            (JudgeReply.Of(200, "{\"raw\":\"\",\"error\":\"limit\"}"), JudgeReplyKind.PassOn, "200 limit (the CLI said it)"),
            (JudgeReply.Of(200, "{\"raw\":\"그냥\",\"error\":\"parse\"}"), JudgeReplyKind.Answer, "200 parse with raw"),
            (JudgeReply.Of(200, "{\"raw\":\"{}\",\"error\":null}"), JudgeReplyKind.Answer, "200 ok"),
        };
        var bad = new List<string>();
        foreach (var c in cases) if (JudgeFlow.Classify(c.r) != c.want) bad.Add(c.what + "→" + JudgeFlow.Classify(c.r));
        Program.Check(bad.Count == 0, $"BASEAREAFLOW sorting (6.3): {cases.Length} replies — failed calls, passing on, the two 400s, too_long a bad answer, a raw read ({string.Join(", ", bad)})");
        var p = JudgeReply.Of(200, "{\"ok\":true,\"member\":\"claude\",\"kind\":\"base_area\",\"base\":{\"id\":\"base\",\"x\":-80,\"y\":33},\"map_hash\":\"ab\",\"prompt_rev\":4,\"raw\":\"r\",\"error\":null}");
        Program.Check(p.Error == "" && p.HasBase && p.BaseX == -80 && p.BaseY == 33 && p.MapHash == "ab" && p.PromptRev == 4 && p.Kind == "base_area" && p.Raw == "r" && p.Member == "claude"
                      && JudgeReply.Of(502, "<html>").Error == "" && !JudgeReply.Of(502, null).HasBase,
            "BASEAREAFLOW sorting: the 200 envelope read (error null → \"\", the echo); a body that is not JSON reads as nothing");
    }

    static void PassOn()
    {
        var w = new W();
        w.Trigger(Fake("k", 0, true), "base", 0, 0, JudgeWhy.Test, w.Now);
        var s1 = Send(w);
        w.F.Replied(s1, Err(429, "limit"), w.Now); var s2 = SendNow(w);
        w.F.Replied(s2, Err(400, "unknown member"), w.Now); var s3 = SendNow(w);
        w.F.Replied(s3, Err(503, "login"), w.Now);
        var si = w.Tick();
        Program.Check(s1.Member == "claude" && s2.Member == "gpt" && s3.Member == "gemini" && w.Logged("next=PassOn → member=gpt") && si.Act == JudgeAct.StandIn && !si.Final
                      && s3.Job.State == JudgeState.Resting && s3.Job.Member == 0 && w.Logged("next=CallFailed (no member left)"),
            "BASEAREAFLOW members: 429 → gpt at once, 400 unknown member → gemini, 503 login with no one left → a failed call (stand-in meanwhile, tried again later from claude)");
        w.Now += 60_000;
        var s4 = SendNow(w);
        w.F.Replied(s4, Ok(s4, "ok"), w.Now);
        var acc = w.Tick();
        Program.Check(s4 != null && s4.Member == "claude" && s4.MapHash == "h1" && acc.Act == JudgeAct.Accept && (string)acc.Verdict == "v1",
            "BASEAREAFLOW members: the retry at +1 min asks claude again with the same map (not read again) → accepted");
        // passOn off (기지 설계's base_plan, 'claude 고정'): the same replies are failed calls
        var o = new W();
        o.Trigger(Fake("base_plan", 1, false), "base", 0, 0, JudgeWhy.Test, o.Now);
        var os = Send(o);
        o.F.Replied(os, Err(429, "limit"), o.Now);
        Program.Check(o.Tick().Act == JudgeAct.StandIn && os.Job.State == JudgeState.Resting && o.Logged("next=CallFailed (no passing on)") && o.F.InFlight == null,
            "BASEAREAFLOW members: a kind with passOn off → 429 is a failed call (tried again), no other member");
        // the test command's member: no passing on
        var t = new W();
        t.Trigger(AIBaseAreaFlow.BaseArea(), "base", 0, 0, JudgeWhy.Test, t.Now, 0, "gpt");
        var ts = Send(t, new JudgeMap { Payload = AIBaseAreaMap.Build(Room()), Hash = "x", Objects = 1 });
        t.F.Replied(ts, Err(429, "limit"), t.Now);
        Program.Check(ts.Member == "gpt" && t.Logged("next=CallFailed (no passing on)"), "BASEAREAFLOW members: '/ai basearea judge gpt' asks gpt alone (429: a failed call)");
    }

    static void Retries()
    {
        var w = new W();
        w.Trigger(Fake("k", 0, true), "base", 0, 0, JudgeWhy.Test, w.Now);
        var s = Send(w);
        long t0 = w.Now;
        var gaps = new List<long>(); var reads = new List<bool>(); int standIns = 0;
        for (int i = 0; i < 5; i++)
        {
            w.F.Replied(s, Err(409, "busy"), w.Now);
            var si = w.Tick(); if (si.Act == JudgeAct.StandIn) standIns++;
            if (i == 4) break;
            long at = w.Now;
            var d = w.Until(2 * 60 * 60_000);
            gaps.Add(w.Now - at);
            reads.Add(d.Act == JudgeAct.Read);
            if (d.Act == JudgeAct.Read) { w.F.MapRead(d.Job, M(), w.Now); d = w.Tick(); }
            s = d.Send;
        }
        Program.Check(gaps.Count == 4 && gaps[0] == 60_000 && gaps[1] == 300_000 && Math.Abs(gaps[2] - 900_000) <= 5_000 && Math.Abs(gaps[3] - 3_600_000) <= 5_000
                      && !reads[0] && !reads[1] && reads[2] && reads[3] && standIns == 1 && w.Logged("gave up #1 after 5 failed calls") && w.F.Jobs.Count == 0 && w.Tick().Act == JudgeAct.None,
            $"BASEAREAFLOW retries (6.4): failed calls tried again at +1 · 5 · 15 · 60 min ({string.Join(",", gaps)} ms), the 15 and 60 min ones read the map again; the stand-in handed out once; after the fifth it rests until the next trigger");
        // a host trigger while it rests wakes it now
        var h = new W();
        var k = Fake("k", 0, true);
        h.Trigger(k, "base", 0, 0, JudgeWhy.Test, h.Now);
        var hs = Send(h);
        h.F.Replied(hs, new JudgeReply { Http = 0 }, h.Now); h.Tick();
        h.Now += 10_000;
        var tr = h.Trigger(k, "base", 0, 0, JudgeWhy.HostAnswer, h.Now);
        var hd = h.Until(30_000);
        Program.Check(tr == JudgeTrig.Merged && h.Logged("wakes #1") && hd.Act == JudgeAct.Read && hd.Job.What == "notes" && h.Now - hs.SentAt < 60_000,
            "BASEAREAFLOW retries: the host's answer while the call rests → the job tries now (the map read again, kind notes), not after the minute");
    }

    static void BadOnes()
    {
        // 400 bad request: not again, no other member — the stand-in, the job ends
        var w = new W();
        w.Trigger(Fake("k", 0, true), "base", 0, 0, JudgeWhy.Test, w.Now);
        var s = Send(w);
        w.F.Replied(s, Err(400, "bad request", "map_text 130000 chars > 120000"), w.Now);
        var si = w.Tick();
        Program.Check(si.Act == JudgeAct.StandIn && si.Final && si.Why.Contains("bad request: map_text 130000") && w.Logged("bad-request #1 map_text 130000 chars > 120000 (다시 안 부름)")
                      && w.F.Jobs.Count == 0 && w.Until(3 * 60 * 60_000, 60_000).Act == JudgeAct.None,
            "BASEAREAFLOW bad request: 400 bad request → the stand-in (final), no retry, no other member, nothing sent in 3 hours");
        // two bad answers (the real base_area reader): asked again with the retry note, then the stand-in
        var b = new W();
        var a = Room(); var m = AIBaseAreaMap.Build(a);
        b.Trigger(AIBaseAreaFlow.BaseArea(), "base", 0, 0, JudgeWhy.Test, b.Now);
        var d = b.Until(30_000); b.F.MapRead(d.Job, AIBaseAreaFlow.MapOf(a, m), b.Now);
        var b1 = b.Tick().Send;
        b.F.Replied(b1, Ok(b1, "", "too_long"), b.Now);
        var b2 = SendNow(b);
        b.F.Replied(b2, Ok(b2, "그냥 A입니다", "parse"), b.Now);
        var fb = b.Tick();
        Program.Check(b2 != null && b2.What == "retry" && b2.Retry.Contains("답이 너무 김") && b2.Member == "claude" && fb.Act == JudgeAct.StandIn && fb.Final && fb.Why == "나쁜 답 2번: JSON 객체가 아님"
                      && fb.Map == m && b.Logged("next=AskAgain") && b.Logged("next=Fallback"),
            "BASEAREAFLOW bad answers: too_long → asked again with the note (답이 너무 김), a text with no JSON → the stand-in (final: 나쁜 답 2번)");
    }

    static void Wider()
    {
        // 7장: at most 4 calls — first + a bad one + the wider + its bad one
        var w = new W();
        w.Trigger(Fake("k", 0, true), "base", 0, 0, JudgeWhy.Test, w.Now);
        var s1 = Send(w);
        w.F.Replied(s1, Ok(s1, "bad"), w.Now); var s2 = SendNow(w);
        w.F.Replied(s2, Ok(s2, "wide"), w.Now);
        var d = w.Until(30_000);
        bool reread = d.Act == JudgeAct.Read && d.Job.R == 96;
        if (reread) w.F.MapRead(d.Job, M(100, "h96"), w.Now);
        var s3 = w.Tick().Send;
        w.F.Replied(s3, Ok(s3, "bad"), w.Now); var s4 = SendNow(w);
        w.F.Replied(s4, Ok(s4, "bad"), w.Now);
        var fb = w.Tick();
        Program.Check(s2.Retry == "again:bad" && reread && s3.What == "wider" && s3.R == 96 && s3.Retry == "" && s3.MapHash == "h96" && s4.What == "retry" && fb.Act == JudgeAct.StandIn && fb.Final
                      && w.F.CallsInHour(w.Now) == 4,
            "BASEAREAFLOW wider: bad → asked again; wide → the r=96 window read (waits for its load) and asked; bad, bad → the stand-in: 4 calls");
        // a window already at 96 (6.9 max(64, r)): AskWider is not asked
        var x = new W();
        x.Trigger(Fake("k", 0, true), "base", 0, 0, JudgeWhy.Test, x.Now, 96);
        var xs = Send(x);
        x.F.Replied(xs, Ok(xs, "wide"), x.Now);
        Program.Check(xs.R == 96 && x.Tick().Act == JudgeAct.Accept, "BASEAREAFLOW wider: read at r=96 from the start (minR) → a wide answer is accepted, not widened");
    }

    static void Limits()
    {
        var w = new W();
        var k = Fake("k", 0, true);
        long t0 = w.Now;
        w.Trigger(k, "base", 0, 0, JudgeWhy.First, w.Now);
        var s = Send(w); w.F.Replied(s, Ok(s, "ok"), w.Now); w.Tick();
        var t3 = w.Trigger(k, "base", 0, 0, JudgeWhy.Changed, w.Now + 10 * 60_000);
        long next = w.F.NextAllowed(k, "base", JudgeWhy.Changed, w.Now);
        var t3b = w.Trigger(k, "base", 0, 0, JudgeWhy.Changed, t0 + 30 * 60_000 + 1);
        Program.Check(t3 == JudgeTrig.Limited && w.Logged("rate-limited T3 k base next in") && next == t0 + 30 * 60_000 && t3b == JudgeTrig.Queued,
            "BASEAREAFLOW limits: an auto trigger (T3) within 30 min of the last judgement of the base is dropped (show: next in n min); after 30 min it runs");
        // host triggers: once in 60 s, those within it joined into one
        var h = new W();
        h.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, h.Now);
        var hs = Send(h); h.F.Replied(hs, Ok(hs, "ok"), h.Now); h.Tick();
        long hostAt = hs.SentAt - 3000;
        var h2 = h.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, h.Now);
        var h3 = h.Trigger(k, "base", 0, 0, JudgeWhy.HostAnswer, h.Now + 1000);
        var hd = h.Until(120_000);
        bool atGap = hd.Act == JudgeAct.Read && h.Now >= hostAt + 60_000 && h.Now < hostAt + 66_000 && h.F.Jobs.Count == 1 && hd.Job.What == "notes" && hd.Job.Why == JudgeWhy.HostAgain;
        int before = h.F.CallsInHour(h.Now);
        if (hd.Act == JudgeAct.Read) h.F.MapRead(hd.Job, M(), h.Now);
        var h2s = h.Tick();
        if (h2s.Act == JudgeAct.Send) h.F.Replied(h2s.Send, Ok(h2s.Send, "ok"), h.Now);
        var h2a = h.Tick();
        var after = h.Until(10 * 60_000, 1000);
        Program.Check(h2 == JudgeTrig.Later && h3 == JudgeTrig.Merged && atGap && h2s.Act == JudgeAct.Send && h2a.Act == JudgeAct.Accept && after.Act == JudgeAct.None
                      && h.F.Jobs.Count == 0 && h.F.CallsInHour(h.Now) - before == 1 && h.Logged("merged into #2 (Queued: not read yet)"),
            "BASEAREAFLOW limits (검수 M1): host triggers within 60 s of the last → one job at the end of the 60 s; the third (an answer) joined into it (notes) — one call, nothing after it");
        // a host answer while the job waits for the load: joined into it, one judgement
        var lw = new W { C = new List<LoadCircle>() };
        lw.Trigger(k, "base", 0, 0, JudgeWhy.First, lw.Now);
        lw.Until(10_000);
        var la = lw.Trigger(k, "base", 0, 0, JudgeWhy.HostAnswer, lw.Now);
        lw.C = Here(0, 0);
        var ls = Send(lw);
        lw.F.Replied(ls, Ok(ls, "ok"), lw.Now); lw.Tick();
        Program.Check(la == JudgeTrig.Merged && ls.What == "notes" && lw.Until(10 * 60_000).Act == JudgeAct.None && lw.F.Jobs.Count == 0 && lw.F.CallsInHour(lw.Now) == 1,
            "BASEAREAFLOW limits (검수 M1): a host answer while the job waits for the load is joined into it (kind notes) — one call");
        // read but not sent: only what it asks is fixed; sent: once more after it
        var rd = new W();
        rd.Trigger(k, "base", 0, 0, JudgeWhy.First, rd.Now);
        var rr = rd.Until(30_000); rd.F.MapRead(rr.Job, M(), rd.Now);
        var ra = rd.Trigger(k, "base", 0, 0, JudgeWhy.HostAnswer, rd.Now);
        var rs = rd.Tick().Send;
        bool notMore = !rs.Job.More;
        var rb = rd.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, rd.Now);
        rd.F.Replied(rs, Ok(rs, "ok"), rd.Now); rd.Tick();
        Program.Check(ra == JudgeTrig.Merged && rs.What == "notes" && notMore && rb == JudgeTrig.Merged && rd.F.Jobs.Count == 1 && rd.F.Jobs[0].Why == JudgeWhy.HostAgain,
            "BASEAREAFLOW limits (검수 M1): read but not sent → the answer only makes it ask with notes; after it was sent → 'one more'");
        // the hourly cap (50) holds non-bypass calls until the first is an hour old
        var c = new W();
        int sent = 0; long first = c.Now;
        for (int i = 0; i < JudgeFlow.HourCalls + 1; i++)
        {
            c.Trigger(k, "base" + i, 0, 0, JudgeWhy.HostAgain, c.Now);
            var d = c.Until(30_000);
            if (d.Act == JudgeAct.Read) { c.F.MapRead(d.Job, M(), c.Now); d = c.Tick(); }
            if (d.Act != JudgeAct.Send) break;
            sent++; c.F.Replied(d.Send, Ok(d.Send, "ok"), c.Now); c.Tick();
        }
        bool capped = sent == JudgeFlow.HourCalls && c.Logged($"calls {JudgeFlow.HourCalls}/h next in");
        var later = c.Until(2 * 60 * 60_000, 60_000);
        Program.Check(capped && later.Act == JudgeAct.Send && later.Send.SentAt - first >= 60 * 60_000,
            $"BASEAREAFLOW limits: non-bypass triggers hit the hourly cap ({JudgeFlow.HourCalls}), the next waits ({sent} sent) until the first is an hour old");
    }

    // 기지설계 review-b8a-fix 꼭 1: the game looks at T1 once (_t1Done) — a T1 within the 30 min gap waits for its end (not dropped); T3 is
    // still dropped; a T1 joined while a judgement was sent is still dropped after it (that judgement is the T1's); a record of another
    // point is judged as T2 (FirstAs), which waits for the host gap only
    static void T1Waits()
    {
        var k = Fake("k", 0, true);
        // ② T1 within 30 min of a judgement → Later, NotBefore = the gap's end, read and sent then (one call)
        var w = new W();
        w.Trigger(k, "base", 0, 0, JudgeWhy.First, w.Now);
        var s = Send(w); w.F.Replied(s, Ok(s, "ok"), w.Now); w.Tick();
        w.Now += 10 * 60_000;
        long nb = w.F.NextAllowed(k, "base", JudgeWhy.First, w.Now);
        int before = w.F.CallsInHour(w.Now);
        var t1 = w.Trigger(k, "base", 0, 0, JudgeWhy.First, w.Now);
        bool later = t1 == JudgeTrig.Later && nb > w.Now && w.F.Jobs.Count == 1 && w.F.Jobs[0].NotBefore == nb && w.F.Jobs[0].Why == JudgeWhy.First && !w.Logged("rate-limited T1")
                     && w.Logged("(auto gap)");
        var d = w.Until(25 * 60_000);
        bool atEnd = d.Act == JudgeAct.Read && w.Now >= nb && w.Now < nb + 6000;
        if (d.Act == JudgeAct.Read) w.F.MapRead(d.Job, M(), w.Now);
        var ds = w.Tick();
        if (ds.Act == JudgeAct.Send) { w.F.Replied(ds.Send, Ok(ds.Send, "ok"), w.Now); w.Tick(); }
        Program.Check(later && atEnd && ds.Act == JudgeAct.Send && w.F.CallsInHour(w.Now) - before == 1 && w.F.Jobs.Count == 0,
            $"BASEAREAFLOW T1 waits (review-b8a-fix 꼭 1): a T1 10 min after a judgement is kept (Later, NotBefore {nb - w.Now} ms from now at the end) and read at the 30 min gap's end — one call, not dropped");
        // ③ T3 in the same gap: dropped as before
        var c = new W();
        c.Trigger(k, "base", 0, 0, JudgeWhy.First, c.Now);
        var cs = Send(c); c.F.Replied(cs, Ok(cs, "ok"), c.Now); c.Tick();
        var t3 = c.Trigger(k, "base", 0, 0, JudgeWhy.Changed, c.Now + 10 * 60_000);
        Program.Check(t3 == JudgeTrig.Limited && c.F.Jobs.Count == 0 && c.Logged("rate-limited T3"), "BASEAREAFLOW T1 waits: T3 within the 30 min gap is still dropped (Limited, no job)");
        // a T1 joined while a judgement was sent: dropped after it (the judgement that ended is the T1's), not a second call 30 min later
        var j = new W();
        j.Trigger(k, "base", 0, 0, JudgeWhy.First, j.Now);
        var js = Send(j);
        var jt = j.Trigger(k, "base", 0, 0, JudgeWhy.First, j.Now);
        j.F.Replied(js, Ok(js, "ok"), j.Now); j.Tick();
        var jafter = j.Until(40 * 60_000, 60_000);
        Program.Check(jt == JudgeTrig.Merged && j.F.Jobs.Count == 0 && j.Logged("rate-limited T1 k base (one more)") && jafter.Act == JudgeAct.None && j.F.CallsInHour(j.Now) == 1,
            "BASEAREAFLOW T1 waits: a T1 joined while a judgement was sent is dropped after it ('one more' within the gap) — one call in 40 min");
        // a record of another point → T2 (FirstAs); T2 right after a judgement waits for the host gap only (not the 30 min)
        var llm = new AreaRecord { X = 0, Y = 0, Source = "llm" };
        var fb = new AreaRecord { X = 0, Y = 0, Source = "fallback" };
        bool fa = AIBaseAreaFlow.FirstAs(null, 0, 0) == JudgeWhy.First && AIBaseAreaFlow.FirstAs(llm, 5, 0) == JudgeWhy.Moved && AIBaseAreaFlow.FirstAs(llm, 0, 5) == JudgeWhy.Moved
                  && AIBaseAreaFlow.FirstAs(fb, 0, 0) == JudgeWhy.First && AIBaseAreaFlow.FirstAs(fb, 3, 3) == JudgeWhy.Moved && AIBaseAreaFlow.FirstAs(llm, 0, 0) == JudgeWhy.First;
        var m = new W();
        m.Trigger(k, "base", 0, 0, JudgeWhy.First, m.Now);
        var ms = Send(m); m.F.Replied(ms, Ok(ms, "ok"), m.Now); m.Tick();
        m.Now += 10 * 60_000;
        var t2 = m.Trigger(k, "base", 5, 0, AIBaseAreaFlow.FirstAs(llm, 5, 0), m.Now);
        var md = m.Until(30_000);
        Program.Check(fa && t2 == JudgeTrig.Queued && md.Act == JudgeAct.Read && md.Job.X == 5 && md.Job.Why == JudgeWhy.Moved,
            "BASEAREAFLOW T1 waits: FirstAs — a record of another point (llm or stand-in) → T2, no record / this point → T1; that T2 10 min after a judgement is read at once (the host gap, not the 30 min)");
    }

    // review-t1low L1 · M2: a T2 with ownKind (First's, the switch on again) ends this kind's job only — the base design's job at the new
    // point goes on; a plain T2 (BaseMoved with the switch on) ends every kind's; Bump(kind) alone ends a job left from an earlier move
    static void OwnKindMoved()
    {
        var area = Fake("base_area", 0, true); var plan = Fake("base_plan", 1, false);
        var w = new W();
        w.Trigger(area, "base", 5, 0, JudgeWhy.Test, w.Now); w.Trigger(plan, "base", 5, 0, JudgeWhy.Test, w.Now);
        int gp = w.F.Gen("base_plan", "base");
        w.Trigger(area, "base", 9, 0, JudgeWhy.Moved, w.Now, ownKind: true);
        bool own = w.F.Jobs.Any(j => j.Kind.Name == "base_plan") && w.F.Gen("base_plan", "base") == gp && w.F.Jobs.Any(j => j.Kind.Name == "base_area" && j.X == 9 && j.Why == JudgeWhy.Moved);
        var a = new W();
        a.Trigger(area, "base", 5, 0, JudgeWhy.Test, a.Now); a.Trigger(plan, "base", 5, 0, JudgeWhy.Test, a.Now);
        a.Trigger(area, "base", 9, 0, JudgeWhy.Moved, a.Now);
        bool all = !a.F.Jobs.Any(j => j.Kind.Name == "base_plan") && a.F.Gen("base_plan", "base") == 1;
        // M2: a base_area job of B left over; Bump(base_area) ends it and leaves base_plan's
        var m = new W();
        m.Trigger(area, "base", 5, 0, JudgeWhy.Moved, m.Now); m.Trigger(plan, "base", 5, 0, JudgeWhy.Test, m.Now);
        int ended = m.F.Bump("base_area", "base", "base moved (switch off)");
        bool m2 = ended == 1 && !m.F.Jobs.Any(j => j.Kind.Name == "base_area") && m.F.Jobs.Any(j => j.Kind.Name == "base_plan");
        Program.Check(own && all && m2, $"BASEAREAFLOW T2 own kind (review-t1low L1 · M2): First's T2 (ownKind) leaves base_plan's job and generation ({own}); a plain T2 ends it ({all}); Bump(base_area) ends only base_area's left job ({m2})");
    }

    static void Joined()
    {
        var w = new W();
        var k = Fake("k", 0, true);
        w.Trigger(k, "base", 0, 0, JudgeWhy.First, w.Now);
        var s = Send(w);
        var t3 = w.Trigger(k, "base", 0, 0, JudgeWhy.Changed, w.Now);
        var t4 = w.Trigger(k, "base", 0, 0, JudgeWhy.HostAgain, w.Now);
        w.F.Replied(s, Ok(s, "ok"), w.Now);
        var acc = w.Tick();
        Program.Check(t3 == JudgeTrig.Merged && t4 == JudgeTrig.Merged && acc.Act == JudgeAct.Accept && w.F.Jobs.Count == 1 && w.F.Jobs[0].Why == JudgeWhy.HostAgain && w.F.Jobs[0].NotBefore == w.Now
                      && w.Logged("joined: #1 was sent, once more after it"),
            "BASEAREAFLOW joined: triggers while one runs mark 'one more' (no queue); the host's kept over the auto one; once more after it (no host judgement yet: at once)");
        var x = new W();
        x.Trigger(k, "base", 0, 0, JudgeWhy.First, x.Now);
        var xs = Send(x);
        x.Trigger(k, "base", 0, 0, JudgeWhy.Changed, x.Now);
        x.F.Replied(xs, Ok(xs, "ok"), x.Now); x.Tick();
        Program.Check(x.F.Jobs.Count == 0 && x.Logged("rate-limited T3"), "BASEAREAFLOW joined: an auto 'one more' after a judgement that just ran is dropped by the 30 min gap");
    }

    static void TwoKinds()
    {
        var w = new W();
        var area = Fake("base_area", 0, true); var plan = Fake("base_plan", 1, false);
        w.Trigger(plan, "base", 0, 0, JudgeWhy.Test, w.Now);
        w.Trigger(area, "base", 0, 0, JudgeWhy.Test, w.Now);
        var s1 = Send(w);
        var idle = w.Until(10_000);
        w.F.Replied(s1, Ok(s1, "ok"), w.Now); w.Tick();
        var s2 = Send(w);
        Program.Check(s1.Kind == "base_area" && idle.Act == JudgeAct.None && s2.Kind == "base_plan" && s2.Member == "claude" && s2.PromptRev == 7,
            "BASEAREAFLOW kinds: one line a world — base_area before base_plan though queued later (the order), base_plan waits until base_area is done");
        // generations and late answers are per (kind, base); the echo's kind is compared
        int ended = w.F.Bump("base_area", "base", "clear");
        Program.Check(ended == 0 && w.F.Gen("base_area", "base") == 1 && w.F.Gen("base_plan", "base") == 0 && s2.Job.State == JudgeState.Sent,
            "BASEAREAFLOW kinds: base_area's generation up leaves base_plan's job and generation as they are");
        w.F.Replied(s2, Ok(s2, "ok", kind: "base_area"), w.Now);
        Program.Check(w.Logged("late #2 (kind base_area≠base_plan)"), "BASEAREAFLOW kinds: a reply giving back another kind is late");
        // a resting kind does not hold the line: the other kind runs meanwhile
        var r = new W();
        r.Trigger(area, "base", 0, 0, JudgeWhy.Test, r.Now);
        r.Trigger(plan, "base", 0, 0, JudgeWhy.Test, r.Now);
        var ra = Send(r);
        r.F.Replied(ra, Err(409, "busy"), r.Now); r.Tick();
        var rp = Send(r);
        Program.Check(rp != null && rp.Kind == "base_plan" && ra.Job.State == JudgeState.Resting, "BASEAREAFLOW kinds: base_area resting after a failed call → base_plan is sent meanwhile");
        r.F.Replied(rp, Ok(rp, "ok"), r.Now); r.Tick();
        r.Now += 60_000;
        var back = SendNow(r);
        Program.Check(back != null && back.Kind == "base_area", "BASEAREAFLOW kinds: … and base_area is tried again at its minute");
        // T2 ends the base's jobs of every kind (the base moved under them)
        var m = new W();
        m.Trigger(plan, "base", 0, 0, JudgeWhy.Test, m.Now);
        var ms = Send(m);
        m.Trigger(area, "base", 30, 0, JudgeWhy.Moved, m.Now);
        m.F.Replied(ms, Ok(ms, "ok"), m.Now);
        Program.Check(m.Tick().Act == JudgeAct.None && m.Logged("late #1 (세대 0≠1)") && m.F.Gen("base_plan", "base") == 1 && m.F.Jobs.Count == 1 && m.F.Jobs[0].Kind == area,
            "BASEAREAFLOW kinds: T2 ends every kind's job of that base (base_plan's answer late), and only base_area judges the moved base");
    }

    static void FirstAndStandIn()
    {
        var llm = new AreaRecord { X = 0, Y = 0, Source = "llm", PromptRev = AIBaseAreaMap.PromptRev };
        Program.Check(AIBaseAreaFlow.FirstWhy(null, 0, 0) == "기록 없음" && AIBaseAreaFlow.FirstWhy(llm, 5, 0).StartsWith("기록의 기지 지점 (0,0)")
                      && AIBaseAreaFlow.FirstWhy(new AreaRecord { Source = "fallback" }, 0, 0) == "임시 범위(fallback)" && AIBaseAreaFlow.FirstWhy(llm, 0, 0) == null
                      && AIBaseAreaFlow.FirstWhy(new AreaRecord { Source = "host" }, 0, 0) == null,
            "BASEAREAFLOW T1: entering judges with no record, another base point, or a stand-in record (검수 M4); an llm / host record of this point is not judged again");
        var a = Room(); var m = AIBaseAreaMap.Build(a);
        var keep = AIBaseAreaFlow.StandIn(llm, m, out var r1, out string w1);
        var save = AIBaseAreaFlow.StandIn(new AreaRecord { Source = "fallback" }, m, out var r2, out _);
        var other = AIBaseAreaFlow.StandIn(new AreaRecord { X = 9, Y = 9, Source = "llm" }, m, out var r3, out _);
        var none = AIBaseAreaFlow.StandIn(null, m, out var r4, out _);
        var wall = Room(); wall.Set(0, 0, '#');
        var inWall = AIBaseAreaFlow.StandIn(null, AIBaseAreaMap.Build(wall), out var r5, out string w5);
        // 기지범위 v2 (M7, D6): the record of this point is kept whatever its source (a stand-in too); none or another point's → an empty
        // stand-in (the disk of 20, source fallback); the base point's zone is no stand-in (a base in a wall: the disk as well)
        Program.Check(keep == AIBaseAreaFlow.StandInUse.Keep && r1 == null && w1 == "앞 범위 그대로(llm)" && save == AIBaseAreaFlow.StandInUse.Keep && r2 == null
                      && other == AIBaseAreaFlow.StandInUse.Save && r3.IsDisk && r3.Source == "fallback" && r3.Zones.Count == 0 && none == AIBaseAreaFlow.StandInUse.Save && r4.IsDisk && r4.Inside.Count == 1257
                      && inWall == AIBaseAreaFlow.StandInUse.Save && r5.IsDisk && w5.Contains("20칸")
                      && AIBaseAreaFlow.StandIn(llm, null, out _, out _) == AIBaseAreaFlow.StandInUse.Keep,
            "BASEAREAFLOW stand-in (6.4, 기지범위 v2): a record of this point is kept (llm, a stand-in); another point's or none → the empty stand-in saved (the disk of 20, source fallback); a base in a wall too");
        var j = AIBaseAreaFlow.MapOf(a, m, 7);
        var q = Room(); q.Set(0, 0, '?');
        var jq = AIBaseAreaFlow.MapOf(q, AIBaseAreaMap.Build(q));
        Program.Check(j.Payload == m && j.Hash == AIBaseAreaMap.MapHash(a) && j.Objects == 1 && j.CanJudge && !j.NeedsWider && j.PrevObjects == 7 && !jq.CanJudge && jq.Why == "기지 지점 칸이 로드 안 됨"
                      && !AIBaseAreaFlow.MapOf(null, null).CanJudge,
            "BASEAREAFLOW map: MapOf hands the runner the map, its hash, the objects, CanJudge (the base tile '?': not), NeedsWider");
        var k = AIBaseAreaFlow.BaseArea();
        Program.Check(k.Name == "base_area" && k.PassOn && string.Join(",", k.Members) == "claude,gpt,gemini,grok" && k.PromptRev == 7 && k.Radius == 20 && k.WideRadius == 128 && k.Staged && string.Join(",", k.Steps) == "20,40,64,96,128"
                      && k.AutoGapMs == 30 * 60_000 && k.HostGapMs == 60_000 && k.Order == 0 && k.Check() == "",
            "BASEAREAFLOW kind: base_area = claude → gpt → gemini → grok passing on (the members' table order; the world's members on in the game), rev 7, r 20 → 40 → 64 → 96 → 128 (기지범위 v2), auto 30 min, host 60 s, first in the line");
    }

    static void Body()
    {
        var s = new JudgeSend { Member = "claude", Kind = "base_area", BaseId = "base", X = -80, Y = 33, MapHash = "ab12", PromptRev = 4, Retry = "[앞 답을 쓰지 못함: x]" };
        var d = ExpJson.Parse(AIBaseAreaFlow.Body(s, "0123456789abcdef0123456789abcdef", "지도 \"글\"", new[] { "동쪽 창고도 기지" })) as Dictionary<string, object>;
        var b = ExpJson.GetO(d, "base");
        Program.Check(d != null && ExpJson.GetS(d, "member") == "claude" && ExpJson.GetS(d, "kind") == "base_area" && ExpJson.GetS(d, "world") == "0123456789abcdef0123456789abcdef"
                      && ExpJson.GetS(b, "id") == "base" && ExpJson.GetI(b, "x") == -80 && ExpJson.GetI(b, "y") == 33 && ExpJson.GetS(d, "map_text") == "지도 \"글\"\n[앞 답을 쓰지 못함: x]"
                      && ExpJson.GetS(d, "map_hash") == "ab12" && ExpJson.GetI(d, "prompt_rev") == 4 && d["images"] is List<object> im && im.Count == 0
                      && string.Join("|", ExpJson.GetSA(d, "host_notes")) == "동쪽 창고도 기지",
            "BASEAREAFLOW body (6.1): the S3 request — member, world, kind, base, map_text (+ the retry note on its own line), map_hash, prompt_rev, images [], host_notes");
    }

    static void RetryNoteFix()
    {
        var m = AIBaseAreaMap.Build(Room());
        var v = AIBaseAreaRules.Check(m, "{\"base\":[\"A\"],\"why\":\"\\u12\"}");
        Program.Check(!v.Ok && v.Error == "JSON을 읽지 못함" && AIBaseAreaRules.RetryNote(v).StartsWith("[앞 답을 쓰지 못함: JSON을 읽지 못함]"),
            "BASEAREAFLOW retry note: a text the shape check passes but ExpJson cannot read (\\u12) says why (S3 검수 낮음 2; the reason was empty)");
    }

    // ------------------------------------------------------------------ C1 검수 반영 (review-s4-c1.md)

    static void Review()
    {
        // M2: a result waiting to be handed out when the generation goes up is dropped; Current(d) for one already handed out
        var k = Fake("k", 0, true);
        var w = new W();
        w.Trigger(k, "base", 0, 0, JudgeWhy.Test, w.Now);
        var s = Send(w);
        w.F.Replied(s, Ok(s, "ok"), w.Now);
        w.F.Bump("k", "base", "host pins drop");
        Program.Check(w.Tick().Act == JudgeAct.None && w.Logged("result dropped: Accept #1 k base (host pins drop)"),
            "BASEAREAFLOW 검수 M2: an Accept waiting in the line when a host fix bumps the generation is not handed out");
        var t = new W();
        t.Trigger(k, "base", 0, 0, JudgeWhy.Test, t.Now);
        var ts = Send(t);
        t.F.Replied(ts, Ok(ts, "ok"), t.Now);
        t.Trigger(k, "base", 30, 0, JudgeWhy.Moved, t.Now);
        Program.Check(t.Tick().Act == JudgeAct.None && t.Logged("result dropped: Accept #1") && t.F.Jobs.Count == 1 && t.F.Jobs[0].X == 30,
            "BASEAREAFLOW 검수 M2: … nor when the base moves (T2) — the old point's range is not saved");
        var c = new W();
        c.Trigger(k, "base", 0, 0, JudgeWhy.Test, c.Now);
        var cs = Send(c);
        c.F.Replied(cs, Ok(cs, "ok"), c.Now);
        var acc = c.Tick();
        bool cur = c.F.Current(acc) && acc.Gen == 0;
        c.F.Bump(null, "base", "reload");
        Program.Check(cur && !c.F.Current(acc) && !c.F.Current(null) && !c.F.Current(JudgeDo.Nothing),
            "BASEAREAFLOW 검수 M2: Current(d) is true for a result of the generation now and false once it went up (the game checks it right before the save)");
        var f = new W();
        f.Trigger(k, "base", 0, 0, JudgeWhy.Test, f.Now);
        var fs = Send(f);
        f.F.Replied(fs, Err(409, "busy"), f.Now);
        f.F.Bump("other", "base", "set");
        var fi = f.Tick();
        Program.Check(fi.Act == JudgeAct.StandIn && !fi.Final && f.F.Current(fi), "BASEAREAFLOW 검수 M2: another kind's generation up leaves this kind's stand-in");

        // 2차 N1: Read and Send carry the generation too (after a generation up they are Current); N4: the wider r joined while reading
        var g = new W();
        g.F.Register(k);
        g.F.Bump("k", "base", "clear");
        g.Trigger(k, "base", 0, 0, JudgeWhy.Test, g.Now);
        var gr = g.Until(30_000);
        g.Trigger(k, "base", 0, 0, JudgeWhy.Test, g.Now, 96);
        g.F.MapRead(gr.Job, M(), g.Now);
        var gr2 = g.Until(30_000);
        g.F.MapRead(gr2.Job, M(), g.Now);
        var gs = g.Tick();
        Program.Check(gr.Act == JudgeAct.Read && gr.Gen == 1 && g.F.Current(gr) && gs.Act == JudgeAct.Send && gs.Gen == 1 && g.F.Current(gs) && gs.Send.R == 96
                      && g.Logged("read dropped #1: 작업이 남아 다시 읽는 중 (r=96)"),
            "BASEAREAFLOW 2차 N1·N4: Read and Send carry the generation (1 after a clear: Current); a read handed back after a wider r joined says the job reads again");

        // C5 검수 H1: a read that could not start goes back to waiting with the next look later — not handed out again at once
        var u = new W();
        u.Trigger(k, "base", 0, 0, JudgeWhy.Test, u.Now);
        var ur = u.Until(30_000);
        u.F.Unread(ur.Job, u.Now, "no member in the world to read with", JudgeFlow.UnreadLongMs);
        int looks = u.Looks;
        var same = u.Tick(); var soon = u.Until(29_000);
        int looksSoon = u.Looks;
        var later = u.Until(10_000);
        u.F.Unread(later.Job, u.Now, "no member in the world to read with", JudgeFlow.UnreadLongMs);
        var l2 = u.Until(40_000);
        u.F.Unread(l2.Job, u.Now, "a dump going on");
        long at5 = u.Now; var l3 = u.Until(20_000);
        Program.Check(ur.Act == JudgeAct.Read && same.Act == JudgeAct.None && soon.Act == JudgeAct.None && looksSoon == looks && later.Act == JudgeAct.Read && u.Count("not read: no member in the world") == 1
                      && l2.Act == JudgeAct.Read && u.Logged("not read: a dump going on — looking again in 5초") && l3.Act == JudgeAct.Read && u.Now - at5 >= 5_000 + 3_000,
            "BASEAREAFLOW 검수 H1: Unread — no look (no circles asked) for 30 s on a lasting why, 5 s otherwise, then the 3 s hold again; the log line once a why");

        // L1: the objects remembered by the base's point — a moved base is not held against the old point's count
        var o = new W();
        o.Trigger(k, "base", 0, 0, JudgeWhy.Test, o.Now);
        var os = Send(o, M(1000));
        o.F.Replied(os, Ok(os, "ok"), o.Now); o.Tick();
        o.Trigger(k, "base", 40, 0, JudgeWhy.Moved, o.Now);
        var od = o.Until(30_000);
        o.F.MapRead(od.Job, M(300), o.Now);
        var os2 = o.Tick();
        o.F.Replied(os2.Send, Ok(os2.Send, "ok"), o.Now); o.Tick();
        o.Trigger(k, "base", 40, 0, JudgeWhy.Test, o.Now);
        var od2 = o.Until(30_000);
        o.F.MapRead(od2.Job, M(200), o.Now);
        Program.Check(os2.Act == JudgeAct.Send && !o.Logged("deferred #2") && o.Logged("read #2 r=64 objects=300") && o.Logged("deferred #3 objects 200<300×0.9"),
            "BASEAREAFLOW 검수 L1: the moved base's first read (300) is not compared with the old point's 1000; its next read is compared with its own 300");

        // L4: the test command's member kept when it joins a job (waiting) and as 'one more' (after a send)
        var m = new W { C = new List<LoadCircle>() };
        m.Trigger(k, "base", 0, 0, JudgeWhy.First, m.Now);
        m.Until(5_000);
        m.Trigger(k, "base", 0, 0, JudgeWhy.Test, m.Now, 0, "gemini");
        m.C = Here(0, 0);
        var ms = Send(m);
        m.Trigger(k, "base", 0, 0, JudgeWhy.Test, m.Now, 96, "gpt");
        m.F.Replied(ms, Ok(ms, "ok"), m.Now); m.Tick();
        var ms2 = Send(m);
        Program.Check(ms.Member == "gemini" && ms.R == 64 && ms2 != null && ms2.Member == "gpt" && ms2.R == 96,
            "BASEAREAFLOW 검수 L4: '/ai basearea judge gemini' joined into a waiting job asks gemini; 'judge gpt' after the send asks gpt once more (with its r 96)");

        // L6: no defaults — a kind with a value missing, or not registered, is refused
        var r = new W();
        var bare = new JudgeKind { Name = "base_plan", Read = a => new JudgeRead() };
        var twin = Fake("k", 0, true);
        bool regK = r.F.Register(k), regBare = r.F.Register(bare), regTwin = r.F.Register(twin), again = r.F.Register(k);
        var tr = r.F.Trigger(Fake("nope", 0, true), "base", 0, 0, JudgeWhy.Test, r.Now);
        var tb = r.F.Trigger(bare, "base", 0, 0, JudgeWhy.Test, r.Now);
        Program.Check(regK && again && !regBare && !regTwin && tr == JudgeTrig.Refused && tb == JudgeTrig.Refused && r.F.Jobs.Count == 0
                      && r.Logged("kind refused: base_plan missing LoadTag,Members,PromptRev,AutoGapMs,HostGapMs,Radius/WideRadius") && r.Logged("kind refused: k is registered already")
                      && r.Logged("trigger T4c refused: kind nope not registered") && new JudgeKind().Check() == "Name,LoadTag,Members,PromptRev,AutoGapMs,HostGapMs,Radius/WideRadius,Read"
                      && AIBaseAreaFlow.BaseArea().Check() == "",
            "BASEAREAFLOW 검수 L6: JudgeKind has no defaults (an empty one lacks every value); a kind lacking any, a second one of a taken name, or one not registered is refused; base_area gives all");
        var p = new W();
        var fixedK = Fake("base_plan", 1, false);
        p.Trigger(fixedK, "base", 0, 0, JudgeWhy.Test, p.Now);
        var ps = Send(p);
        p.F.Replied(ps, Err(503, "spawn"), p.Now);
        Program.Check(p.Tick().Act == JudgeAct.StandIn && ps.Job.State == JudgeState.Resting && p.Logged("next=CallFailed (no passing on)"),
            "BASEAREAFLOW 검수 L5: 503 spawn (CLI not found) on a kind with a fixed member is a failed call, not passed on");
    }

    // B7 검수 G4: the base design's Core flow, by its path under Scripts (not its file name alone)
    static bool PlanFlowCore(string scripts, string f) =>
        string.Equals(Path.GetFullPath(f), Path.GetFullPath(Path.Combine(scripts, "Core", "AIBasePlanFlow.cs")), StringComparison.OrdinalIgnoreCase);
    // C8 + basestock: the base stock reader may use the load rules (AILoadArea is basestock's file) — the judge's names not
    static readonly string[] LoadNames = { "AILoadArea", "LoadHold", "LoadCircle", "LoadRing" };
    static bool StockReader(string scripts, string f) =>
        string.Equals(Path.GetFullPath(f), Path.GetFullPath(Path.Combine(scripts, "AIBaseStock.cs")), StringComparison.OrdinalIgnoreCase);
    // 기지 설계 B8a: the base design's game state, by its path (Scripts/AIBasePlan.cs)
    static bool PlanGame(string scripts, string f) =>
        BasePlanSources.IsFile(scripts, f, "AIBasePlan.cs", "AIBasePlan.Commands.cs", "AIBasePlan.Farm.cs", "AIBasePlan.Judge.cs", "AIBasePlan.Widen.cs");

    // nothing in the mod calls the C1 code yet (C5 wires it): the type names appear in the two Core files alone
    static void Wiring()
    {
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var users = new List<string>();
        var names = new[] { "AIBaseAreaFlow", "JudgeFlow", "JudgeKind", "JudgeJob", "JudgeSend", "JudgeReply", "JudgeMap", "JudgeDo", "JudgeRead", "JudgeAnswer", "JudgeWhy", "AILoadArea", "LoadHold", "LoadCircle", "LoadRing" };
        foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(f);
            if (name == "AIBaseAreaFlow.cs" || name == "AILoadArea.cs" || name == "AIBaseAreaWatch.cs" || name == "AIBaseAreaStop.cs" || name == "AIBaseAreaRecheck.cs") continue;   // the stop rules and the recheck (Core) name the triggers' whys   // C3: the watch (Core) uses the flow's guard value
            if (name == "AIBaseAreaScan.cs" && f.Contains(Path.Combine("Scripts", "Core"))) continue;   // 기지범위 v2 (B2): the read's mask (Core MaskUnloaded) asks the Start circles
            if (PlanFlowCore(dir, f)) continue;   // 기지 설계 B7 (6.8): the base_plan · farm_plan kinds (Core) on this runner — the game still drives it from AIBaseArea.cs alone
            if (PlanGame(dir, f)) continue;       // 기지 설계 B8a (6.8): the game state of base_plan · farm_plan (Scripts/AIBasePlan.cs, by its path) — handed their JudgeDo by AIBaseArea.Drive
            string s = Regex.Replace(File.ReadAllText(f), @"//[^\n]*", "");
            bool stock = StockReader(dir, f);   // 기지범위 C8 + basestock (2026-11-16): the load rules' first home — the base stock reader (Scripts/AIBaseStock.cs, by its path)
            foreach (var t in names) if (Regex.IsMatch(s, @"\b" + t + @"\b") && !(stock && Array.IndexOf(LoadNames, t) >= 0)) users.Add(name + ":" + t);
        }
        // B7 검수 G4: that one is the Core file alone (Scripts/Core/AIBasePlanFlow.cs) — a game file of the same name elsewhere is listed
        string core = Path.Combine(dir, "Core", "AIBasePlanFlow.cs");
        Program.Check(File.Exists(core) && PlanFlowCore(dir, core) && !PlanFlowCore(dir, Path.Combine(dir, "AIBasePlanFlow.cs")) && !PlanFlowCore(dir, Path.Combine(dir, "Game", "Core", "AIBasePlanFlow.cs")),
            "BASEAREAFLOW wiring (B7 검수 G4): the exception is Scripts/Core/AIBasePlanFlow.cs by its path, not any file of that name");
        Program.Check(File.Exists(Path.Combine(dir, "AIBasePlan.cs")) && PlanGame(dir, Path.Combine(dir, "AIBasePlan.cs")) && !PlanGame(dir, Path.Combine(dir, "Core", "AIBasePlan.cs")) && !PlanGame(dir, Path.Combine(dir, "Game", "AIBasePlan.cs")),
            "BASEAREAFLOW wiring (기지 설계 B8a): the game exception is Scripts/AIBasePlan.cs by its path, not any file of that name");
        // S4 C5: the callers list — the game state AIBaseArea.cs alone drives the flow (the frame, the commands, T1 · T2)
        // 기지범위 v2 검수 중요 1: the read keeps the circles of its start (AIBaseAreaRead.Run.circles, from AIBaseStockReader.Circles) — the type only
        users.Remove("AIBaseAreaRead.cs:LoadCircle");
        // 판단 멤버: the mod wires the world's members on (AIBaseAreaFlow.WorldMembers) and clears it — that alone
        string modSrc = Regex.Replace(File.ReadAllText(Path.Combine(dir, "AIPlayerSpikeMod.cs")), @"//[^\n]*", "");
        bool modWiresOnly = Regex.Matches(modSrc, @"\bAIBaseAreaFlow\b").Count == 2 && Regex.Matches(modSrc, @"\bAIBaseAreaFlow\.WorldMembers = ").Count == 2;
        if (modWiresOnly) users.Remove("AIPlayerSpikeMod.cs:AIBaseAreaFlow");
        Program.Check(users.Count > 0 && users.TrueForAll(u => u.StartsWith("AIBaseArea.cs:", StringComparison.Ordinal)) && users.Contains("AIBaseArea.cs:JudgeFlow") && users.Contains("AIBaseArea.cs:AIBaseAreaFlow") && users.Contains("AIBaseArea.cs:AILoadArea"),   // C8 + basestock: LoadCircle no longer here (one Circles: AIBaseStockReader.Circles)
            $"BASEAREAFLOW wiring (C5): the flow and AILoadArea are used by AIBaseArea.cs alone (the callers list) — {string.Join(",", users)}");
    }
}
