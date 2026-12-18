// BASEPLANFLOW: 기지 설계 ①단계 B7 (design.md 2026-11-15-기지설계-1단계 3.1 · 3.5 · 4.1 · 4.3 · 6A.6, 9장 B7 줄; Core/AIBasePlanFlow.cs
// on S4's runner Core/AIBaseAreaFlow.cs). A fake clock and made-up bridge replies: the kinds registered by name, P1 on a stand-in
// range (fallback) and with basearea off, P2 · P4 · P5, a late answer, the failed call tried again at 1 · 5 · 15 · 60 min (claude
// down: placing stops — 사용자 결정 1, only 'stop'), the queue order base_area > base_plan > farm_plan, the widen signals (S-slot at
// once, S-farm twice and only with a waiting farm worker), tries · stuck · the notice, the five stuck releases, digs 0 after the
// check → stuck at once (the words of 사용자 결정 4), paused · stopped for no worker counting no try, the hourly cap, Apply (the
// dig job and keep_user_walls), the farm_plan reader, and the wiring (nothing in the mod calls it yet). B7 검수 꼭 1~5 (review-b7.md
// 시험 A~E · G): the record's range is the read's (AreaAtRead), the Rev across a restart (RevRestart), claude down until an answer
// comes — after giving up too (DownStays), S-slot with no 20 min auto gap (SignalsCall · TriesStuck · NoTry: no 21 min skips),
// the old point's signals after a move (MovedSignals). B7 재검수 꼭 1~4 + HEAD 결정 5 (review-b7-2.md 시험 H1 · H2 · I · J · K): P4 on
// the tiles inside at the read (ZoneInside), the first look before S4 is ready (FirstLookReady), claude down retried by the brain
// (DownRetry), the Rev release once with no dig job open and the stuck notice once (RevOnce), a dig-off stuck released when digging
// is on again (DigBack).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class BasePlanFlowTests
{
    public static void Run() { Kinds(); First(); Happy(); Late(); OnlyClaude(Retries); OnlyClaude(DownStays); Queue(); SignalsCall(); TriesStuck(); NoTry(); Releases(); RevRestart(); OnlyClaude(AreaAtRead); ZoneInside(); FirstLookReady(); DownRetry(); RevOnce(); DigBack(); MovedUnseen(); DigOffTries(); DigOffRev(); NoDig(); NoUpperWords(); NoSlot(); OnlyClaude(SlotNote); OnlyClaude(SlotOnly); RecordedP3(); ResolvedSlotSignalsTest(); OnlyClaude(HourCap); OnlyClaude(NoSlotStatusTest); ApplyDig(); FarmReader(); MovedOnly(); MovedSignals(); Members(); OnlyClaude(PlanPrefRedesign); Wired(); }

    // a case on the world's members on (AIBaseAreaFlow.WorldMembers), put back after it. OnlyClaude: one member — a pass-on reply
    // (429 · 503 login …) has no next member and is a failed call (the cases of the failed-call retries, the down spell, the cap)
    internal static void WithMembers(IList<(string, string)> members, Action a)
    {
        var keep = AIBaseAreaFlow.WorldMembers;
        AIBaseAreaFlow.WorldMembers = () => members;
        try { a(); } finally { AIBaseAreaFlow.WorldMembers = keep; }
    }
    internal static void OnlyClaude(Action a) => WithMembers(new List<(string, string)> { ("claude", "Claude") }, a);

    // ------------------------------------------------------------------ the harness: a world's runner and brain on a fake clock

    internal sealed class W
    {
        public readonly JudgeFlow F = new JudgeFlow();
        public readonly BasePlanBrain B;
        public readonly List<string> L = new List<string>();
        public readonly AIBasePlanSet Set = new AIBasePlanSet();
        public BasePlanInput In = BasePlanMapTests.Room();
        public BasePlanAsk Ask = new BasePlanAsk();
        public long Now = 50_000_000, Unix = 1_794_700_000;
        public BasePlanLook Look;
        public W(string source = "fallback")
        {
            F.Log = s => L.Add(s);
            F.Register(AIBaseAreaFlow.BaseArea());
            B = new BasePlanBrain(F) { Log = s => L.Add(s) };
            var range = In.Range;
            Look = new BasePlanLook { On = true, BaseId = "base", X = 0, Y = 0, AreaOn = true, AreaSource = source, AreaRev = 1, InRange = (x, y) => range.Contains((x, y)) };
        }
        public BasePlanRecord Rec => Set.Find("base");
        public JudgeDo Tick() => F.Tick(Now, () => new List<LoadCircle> { new LoadCircle(0, 0, 300f, 250f, 200f) });
        public JudgeDo Until(long maxMs, long step = 1000)
        {
            for (long t = 0; t <= maxMs; t += step) { var d = Tick(); if (d.Act != JudgeAct.None) return d; Now += step; }
            return JudgeDo.Nothing;
        }
        public bool Logged(string part) => L.Exists(s => s.Contains(part));
        public void Pass(long ms) => Now += ms;
    }

    internal static string Q(string s) => ExpJson.S(s);
    internal static JudgeReply Ok(JudgeSend s, string raw, string hash = null, int rev = int.MinValue, string kind = null) =>
        JudgeReply.Of(200, "{\"ok\":true,\"member\":" + Q(s.Member) + ",\"kind\":" + Q(kind ?? s.Kind) + ",\"world\":\"w\",\"base\":{\"id\":" + Q(s.BaseId) + ",\"x\":" + s.X + ",\"y\":" + s.Y
            + "},\"map_hash\":" + Q(hash ?? s.MapHash) + ",\"prompt_rev\":" + (rev == int.MinValue ? s.PromptRev : rev) + ",\"answer\":null,\"raw\":" + Q(raw) + ",\"error\":null,\"detail\":null}");
    internal static JudgeReply Err(int http, string error) => JudgeReply.Of(http, "{\"ok\":false,\"error\":" + Q(error) + ",\"detail\":\"d\"}");

    // the room's answer: craft · store · farm · path, digs given
    // 3판 T8 · 2.5: the east dig is in the craft zone's rects (the dug tiles are a zone's by its rects); the default zones lay a make
    // and a chest row
    internal static string Answer(string craft = "[[-9,2,-2,7]]", string digs = "[]", string farm = "[[-9,-7,9,-3]]", string rows = null) =>
        "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":" + (digs == EastDig ? craft.Substring(0, craft.Length - 1) + ",[11,-2,12,2]]" : craft) + "},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[2,2,9,7]]}," +
        "{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":" + farm + "},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[-10,0,10,1],[0,-2,0,8]]}],\"rows\":" + (rows ?? (craft == "[[-9,2,-2,7]]" ? BasePlanMapTests.StdRows : "[]")) + ",\"slots\":[],\"digs\":" + digs + ",\"keep\":false,\"why\":\"t\"}";
    const string EastDig = "[{\"for\":\"craft\",\"rects\":[[11,-2,12,2]]}]";

    // read (after the load wait) → send → reply raw (asked again: raw2) → the result handed out
    internal static JudgeSend ReadSend(W w)
    {
        var d = w.Until(30_000);
        if (d.Act != JudgeAct.Read) { Program.Check(false, "BASEPLANFLOW harness: a read was wanted, got " + d.Act); return null; }
        w.In.Signal = w.B.SignalOf(d.Job.BaseId);
        w.F.MapRead(d.Job, d.Job.Kind == AIBasePlanFlow.FarmPlan ? AIBasePlanFlow.MapOf(Farm()) : AIBasePlanFlow.MapOf(w.In, w.Look, w.Ask), w.Now);
        var s = w.Tick();
        if (s.Act != JudgeAct.Send) { Program.Check(false, "BASEPLANFLOW harness: a send was wanted, got " + s.Act); return null; }
        return s.Send;
    }
    // 3판 2.2: a turn 1 taken in part (warnings of its own) is applied (Done) and turn 2 answered with turn2 (confirm: Close)
    internal static JudgeDo Judge(W w, string raw, string raw2 = null, string turn2 = "{\"confirm\":true}")
    {
        var s = ReadSend(w);
        if (s == null) return JudgeDo.Nothing;
        w.Pass(5000); w.F.Replied(s, Ok(s, raw), w.Now);
        var d = w.Tick();
        if (d.Act == JudgeAct.Send) { w.Pass(5000); w.F.Replied(d.Send, Ok(d.Send, raw2 ?? raw), w.Now); d = w.Tick(); }
        if (d.Act == JudgeAct.Accept && d.Partial)
        {
            w.B.Done(w.Set, d, w.Look, w.Unix);
            var t2 = w.Tick();
            if (t2.Act == JudgeAct.Send) { w.Pass(5000); w.F.Replied(t2.Send, Ok(t2.Send, turn2), w.Now); d = w.Tick(); }
            else if (t2.Act == JudgeAct.Close) d = t2;   // turn 2 not sent (the cap): the judgement ends with turn 1
        }
        return d;
    }
    static BasePlanRecord Done(W w, JudgeDo d) => w.B.Done(w.Set, d, w.Look, w.Unix);

    static FarmPlanInput Farm()
    {
        var f = new FarmPlanInput { FarmRoom = 40, Members = 3 };
        f.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 9, Chest = 5 });
        f.Seeds.Add(new FarmSeedFact { Seed = "CarrockSeed", Crop = "Carrock", Bag = 4 });
        return f;
    }

    // ------------------------------------------------------------------ cases

    static void Kinds()
    {
        var w = new W();
        var bp = AIBasePlanFlow.BasePlan; var fp = AIBasePlanFlow.FarmPlan;
        Program.Check(w.B.Registered && w.F.Registered(bp) && w.F.Registered(fp) && bp.Check() == "" && fp.Check() == "" && AIBasePlanFlow.Register(w.F)
                      && bp.Name == "base_plan" && fp.Name == "farm_plan" && bp.PassOn && fp.PassOn && bp.Members[0] == "claude" && bp.Members.Length == 4 && fp.Members.SequenceEqual(bp.Members)
                      && bp.Order == 1 && fp.Order == 2 && AIBaseAreaFlow.BaseArea().Order == 0 && bp.PromptRev == AIBasePlanMap.PromptRev && fp.PromptRev == AIFarmPlanRules.PromptRev
                      && bp.AutoGapMs == 20 * 60_000 && bp.HostGapMs == 60_000 && bp.LoadTag != fp.LoadTag,
            "BASEPLANFLOW kinds (S4 6.8, C1 검수 L6): base_plan · farm_plan registered by name with every value — the members' table order (claude first, 4 members; the world's members on in the game), passing on, after base_area (0 < 1 < 2), their own rev, base_plan's auto gap 20 min and host gap 60 s; registering again is fine");
        var other = new JudgeFlow(); var l = new List<string>(); other.Log = s => l.Add(s);
        var copy = new JudgeKind { Name = "base_plan", LoadTag = "x", Members = new[] { "gpt" }, PromptRev = 1, AutoGapMs = 1, HostGapMs = 1, Radius = 1, WideRadius = 1, Read = a => null };
        other.Register(copy);
        Program.Check(!AIBasePlanFlow.Register(other) && l.Exists(s => s.Contains("kind refused: base_plan is registered already")) && other.Trigger(AIBasePlanFlow.BasePlan, "base", 0, 0, JudgeWhy.First, 0) == JudgeTrig.Refused,
            "BASEPLANFLOW kinds: another kind of the same name registered first → refused and said; the runner refuses a trigger of a kind not registered");
    }

    static void First()
    {
        var w = new W();
        var noRange = new BasePlanLook { On = true, AreaOn = true, AreaSource = null };
        var off = new BasePlanLook { On = false, AreaOn = true, AreaSource = "llm" };
        var s1 = new BasePlanLook { On = true, AreaOn = false, S1Zone = true };
        var s1none = new BasePlanLook { On = true, AreaOn = false, S1Zone = false };
        var same = new BasePlanRecord { BaseX = 0, BaseY = 0 }; var other = new BasePlanRecord { BaseX = 5, BaseY = 5 };
        Program.Check(AIBasePlanFlow.FirstWhy(null, w.Look) == "설계 없음" && AIBasePlanFlow.FirstWhy(null, noRange) == null && AIBasePlanFlow.FirstWhy(null, off) == null
                      && AIBasePlanFlow.FirstWhy(null, s1) == "설계 없음" && AIBasePlanFlow.FirstWhy(null, s1none) == null && AIBasePlanFlow.FirstWhy(same, w.Look) == null
                      && AIBasePlanFlow.FirstWhy(other, w.Look).Contains("(5,5)이 지금 (0,0)와 다름") && AIBasePlanFlow.AreaReady(noRange).Contains("S4 판단 전"),
            "BASEPLANFLOW P1 (4.1, 고침 2 G4): a stand-in range (fallback) is ready too; no S4 record → not yet; switch off → never; basearea off → the S1 base-point zone; a design of this point → none, of another point → P1");
        var tr = w.B.Look(null, w.Look, w.Now);
        var again = w.B.Look(null, w.Look, w.Now + 1000);
        Program.Check(tr == JudgeTrig.Queued && again == null && w.B.Pending(AIBasePlanFlow.BasePlan, "base") && w.F.Jobs.Count == 1 && w.F.Jobs[0].Why == JudgeWhy.First && w.Logged("P1 설계 없음"),
            "BASEPLANFLOW P1: the look on a fallback range queues one base_plan judgement (T1 why First); the next look adds none while it is open");
    }

    static void Happy()
    {
        var w = new W();
        w.B.Look(null, w.Look, w.Now);
        var d = Judge(w, Answer());
        var r = Done(w, d);
        Program.Check(d.Act == JudgeAct.Accept && d.Final && r != null && w.Rec == r && r.Zones.Count == 4 && r.Slots.Count > 0 && r.Source == "llm" && r.By == "claude" && r.Gen == 1
                      && r.AreaSource == "fallback" && r.AreaRev == 1 && r.PromptRev == AIBasePlanMap.PromptRev && r.MapHash != "" && r.Digs.Count == 0 && !w.B.Pending(AIBasePlanFlow.BasePlan, "base"),
            "BASEPLANFLOW accept: a good answer → the base's record (zones, slots, source llm by claude, gen 1, the range's source and Rev it stood on, the prompt rev, the input hash)");
        // P4: the S4 range changes from the stand-in to the judge's — within the 20 min auto gap quiet, after it a new design
        w.Look.AreaSource = "llm"; w.Look.AreaRev = 2;
        var early = w.B.Look(r, w.Look, w.Now + 60_000);
        int lines = w.L.Count;
        var early2 = w.B.Look(r, w.Look, w.Now + 61_000);
        int quiet = w.L.Count - lines;
        var later = w.B.Look(r, w.Look, w.Now + 21 * 60_000);
        Program.Check(early == JudgeTrig.Limited && early2 == JudgeTrig.Limited && quiet == 0 && later == JudgeTrig.Queued && w.Logged("P4 기지 범위가 임시(fallback)에서 llm로 바뀜"),
            $"BASEPLANFLOW P4: the range fallback → llm — quiet while the auto gap of 20 min holds (no log line a look), then a new design");
        // P4 the other ways: a zone over 20 % out of the range, a slot not placed out of it; a Rev change that moves nothing only takes the Rev
        var rec = new BasePlanRecord { BaseX = 0, BaseY = 0, AreaRev = 1, AreaSource = "llm" };
        var z = new BasePlanZone { Id = "farm1", Kind = "farm" }; z.Rects.Add((5, 0, 14, 0)); rec.Zones.Add(z);
        var look = new BasePlanLook { On = true, AreaOn = true, AreaSource = "llm", AreaRev = 2, InRange = (x, y) => x <= 11 };
        string zoneOut = AIBasePlanFlow.AreaWhy(rec, look);
        look.InRange = (x, y) => x <= 13;
        string fine = AIBasePlanFlow.AreaWhy(rec, look);
        rec.Slots.Add(new BasePlanSlot { Id = "s1", Item = "station", X = 13, Y = 0, W = 2, H = 1 });
        string slotOut = AIBasePlanFlow.AreaWhy(rec, look);
        rec.Slots[0].State = BasePlanSlot.Placed;
        var w2 = new W("llm");
        var none = w2.B.Look(rec, look, w2.Now);
        Program.Check(zoneOut == "구역 farm1의 30%가 기지 범위 밖" && fine == null && slotOut == "자리 s1(station)가 기지 범위 밖" && none == null && rec.AreaRev == 2,
            $"BASEPLANFLOW P4: 30 % of a zone out → '{zoneOut}'; 10 % → none; a free slot out → '{slotOut}'; a placed one out and nothing else → no call, the record takes the Rev");
    }

    static void Late()
    {
        // the base moves while the answer is on its way: the generation up, the answer dropped late, nothing applied
        var w = new W();
        w.B.Look(null, w.Look, w.Now);
        var s = ReadSend(w);
        int ended = w.B.Moved(null, "base", w.Unix);
        w.Pass(5000); w.F.Replied(s, Ok(s, Answer()), w.Now);
        var d = w.Tick();
        Program.Check(ended == 1 && d.Act == JudgeAct.None && w.Logged("late #") && w.Logged("세대") && w.Rec == null,
            "BASEPLANFLOW late (3.5): the base moved while the base_plan answer was on its way — generation up, the answer dropped as late, no design written");
        // an answer to another map (hash) or another prompt rev: dropped as late — a failed call, tried again later
        foreach (var bad in new[] { "hash", "rev", "kind" })
        {
            var v = new W();
            v.B.Look(null, v.Look, v.Now);
            var s2 = ReadSend(v);
            v.Pass(5000);
            v.F.Replied(s2, bad == "hash" ? Ok(s2, Answer(), hash: "other") : bad == "rev" ? Ok(s2, Answer(), rev: 1) : Ok(s2, Answer(), kind: "farm_plan"), v.Now);
            var d2 = v.Tick();
            Program.Check(d2.Act == JudgeAct.StandIn && !d2.Final && v.Logged("late #") && v.Logged("retry #") && v.Rec == null && v.F.Jobs.Count == 1 && v.F.Jobs[0].State == JudgeState.Resting,
                $"BASEPLANFLOW late: an answer with another {bad} than sent is dropped (late) — a failed call: the stand-in once (not final), tried again later");
        }
        // a stale result already handed out (Accept waiting): Done drops it after the generation went up
        var x = new W();
        x.B.Look(null, x.Look, x.Now);
        var s3 = ReadSend(x);
        x.Pass(5000); x.F.Replied(s3, Ok(s3, Answer()), x.Now);
        var d3 = x.Tick();
        x.F.Bump("base_plan", "base", "test");
        Program.Check(d3.Act == JudgeAct.Accept && Done(x, d3) == null && x.Rec == null && x.Logged("dropped: its generation went up"),
            "BASEPLANFLOW late (C1 검수 M2): an Accept handed out, then the generation up — Done writes nothing");
    }

    static void Retries()
    {
        // 3판 2.1 · 2.4-6 (사용자 결정): a failed base_plan call — the why said at once by a member (one reason once until an answer),
        // tried again every minute, never given up; base_plan's sends (retries too) 4 an hour, the 5th waits for the hour
        var w = new W();
        w.B.Look(null, w.Look, w.Now);
        var s = ReadSend(w);
        var times = new List<long>(); var members = new List<string>(); var downs = new List<bool>(); var holds = new List<string>();
        string[] errs = { "limit", "login", "limit", "busy", "busy" };
        int[] https = { 429, 503, 429, 409, 409 };
        for (int i = 0; i < 5 && s != null; i++)
        {
            members.Add(s.Member);
            w.F.Replied(s, JudgeReply.Of(https[i], "{\"ok\":false,\"error\":" + Q(errs[i]) + ",\"detail\":\"d\"" + (https[i] == 429 ? ",\"retry_after_s\":1800" : "") + "}"), w.Now);
            var sd = w.Tick();                                   // each failure handed out (not final): its why told
            if (i == 0) Program.Check(sd.Act == JudgeAct.StandIn && !sd.Final && Done(w, sd) == null && w.Rec == null, "BASEPLANFLOW retries (3.5): a failed call hands the stand-in out (not final) — no design, the plan before (none) used");
            else Done(w, sd);
            downs.Add(w.B.JudgeDown("base"));
            holds.Add(w.B.Hold(w.Rec ?? new BasePlanRecord(), w.Look, "slot:station1x1", "Workbench").Why);
            long t0 = w.Now;
            var d = w.Until(10 * 60_000);
            if (d.Act == JudgeAct.Read) { w.F.MapRead(d.Job, AIBasePlanFlow.MapOf(w.In, w.Look, w.Ask), w.Now); d = w.Tick(); }
            times.Add(w.Now - t0);
            s = d.Act == JudgeAct.Send ? d.Send : null;
        }
        var said = w.B.Notices.FindAll(n => n.Key.StartsWith("judgefail:"));
        long[] wantMs = { 60_000L, 60_000L, 120_000L, 300_000L, 300_000L };
        bool steps = times.Count == 5 && Enumerable.Range(0, 5).All(i => Math.Abs(times[i] - wantMs[i]) <= 5_000);
        Program.Check(steps && members.All(m => m == "claude") && w.B.Pending(AIBasePlanFlow.BasePlan, "base") && !w.Logged("gave up #") && s != null,
            $"BASEPLANFLOW retries: 429 · 503 login · 409 are failed calls for base_plan (no passing on: claude each time), backed off 1 → 1 → 2 → 5 → 5 min, never given up — {string.Join(",", times.Select(t => t / 1000))} s");
        Program.Check(said.Count == 3 && said[0].Key == "judgefail:limit" && said[0].Text == "Claude 사용 한도에 걸려 기지 설계가 늦어져요(약 30분)." && said[1].Text == "Claude 로그인이 필요해서 기지 설계를 못 하고 있어요." && said[2].Key == "judgefail:bridge"
                      && downs.All(x => x) && holds.All(h => h == "기지 설계 판단(Claude) 기다림 — Workbench 놓기 멈춤"),
            $"BASEPLANFLOW failure notice (3판 2.4-6): each failure's why said at once — limit (about n min), login, the same limit again not said, busy as a bridge error; claude down meanwhile ({string.Join(" / ", said.Select(n => n.Key + " " + n.Text))})");
        // an answer → the reasons cleared and retry backoff resets to 1 min on the next failure
        w.Pass(5000); w.F.Replied(s, Ok(s, Answer()), w.Now);
        var acc = w.Tick(); Done(w, acc);
        w.B.Notices.Clear();
        w.Pass(61_000); w.B.Host(w.Rec, w.Look, w.Now);
        var s2 = ReadSend(w);
        long resetRetryMs = -1;
        if (s2 != null) { w.F.Replied(s2, Err(429, "limit"), w.Now); Done(w, w.Tick()); resetRetryMs = s2.Job.NotBefore - w.Now; }
        Program.Check(acc.Act == JudgeAct.Accept && w.B.JudgeDown("base") && w.B.Notices.Count(n => n.Key == "judgefail:limit") == 1 && resetRetryMs == 60_000L,
            $"BASEPLANFLOW failure notice: after an answer the same reason is said again and retry backoff resets to 1 min ({resetRetryMs} ms)");
        // the why words: by the runner's code, the reply's HTTP status · error · retry_after_s, and the member asked then
        JudgeDo F(JudgeReply r) => new JudgeDo { Act = JudgeAct.StandIn, Reply = r, MemberName = "ChatGPT" };
        var words = new[]
        {
            F(Err(503, "spawn")), F(JudgeReply.Of(200, "{\"raw\":\"\",\"error\":\"spawn\"}")), F(Err(503, "login")), F(Err(503, "auth")),
            F(JudgeReply.Of(429, "{\"ok\":false,\"error\":\"limit\",\"retry_after_s\":1800}")), F(JudgeReply.Of(200, "{\"raw\":\"\",\"error\":\"timeout\"}")),
            F(new JudgeReply { Http = 0 }), F(Err(400, "bad request")), F(Err(500, "bridge")), new JudgeDo { Act = JudgeAct.StandIn, Code = "nomember" },
        }.Select(AIBasePlanFlow.FailReason).ToList();
        Program.Check(words.Select(x => x.code).SequenceEqual(new[] { "spawn", "spawn", "login", "auth", "limit", "timeout", "timeout", "bridge", "bridge", "nomember" })
                      && words[0].text == "ChatGPT 실행 파일을 찾지 못해 기지 설계를 못 하고 있어요." && words[1].text == "ChatGPT 호출이 실패해 기지 설계를 못 하고 있어요."
                      && words[2].text == "ChatGPT 로그인이 필요해서 기지 설계를 못 하고 있어요." && words[3].text == "ChatGPT가 구독 인증이 아니라 기지 설계를 못 하고 있어요."
                      && words[4].text == "ChatGPT 사용 한도에 걸려 기지 설계가 늦어져요(약 30분)." && words[5].text == AIBasePlanFlow.TimeoutText && words[6].text == AIBasePlanFlow.TimeoutText
                      && words[7].text == AIBasePlanFlow.BridgeText && words[8].text == AIBasePlanFlow.BridgeText
                      && words[9].text == "이 월드에 켜진 판단 멤버가 없어 기지 설계를 기다리고 있어요." && !words[9].text.Contains("()")
                      && AIBasePlanFlow.FailReason(new JudgeDo { Reply = Err(503, "login") }).text.StartsWith("멤버 ", StringComparison.Ordinal)
                      && words.TrueForAll(x => x.text.Length <= 80) && AIBasePlanFlow.UnreadableText.Length <= 80 && AIBasePlanFlow.AreaNeverText.Length <= 80,
            "BASEPLANFLOW failure notice (3판 2.4-6, H1): 503 spawn · 200 spawn · login · auth · 429 limit (about n min) · timeout · no connection · 400 · a server error · no member on — each its words by the error code with the member asked then (none: '멤버'), within 80 chars");
    }

    // B7 검수 꼭 3 (HEAD): claude stays down until a real call works — after the runner gave up too: Hold stops, Stopped keeps the key,
    // the auto calls wait 60 min after the last failure and then try again; the notice once a down spell; an answer → up; down again
    // → the notice once more
    static void DownStays()
    {
        // 3판 2.1: claude down while the calls fail (each retried a minute later, 4 sends an hour) — Hold stops, Stopped keeps the key;
        // an answer that comes → up, placing goes on
        var w = new W("llm");
        w.B.Look(null, w.Look, w.Now); Done(w, Judge(w, Answer()));
        w.Pass(2 * 60_000);
        var slot = new[] { SignalNow.Slot("Workbench", 1, 1, true) };
        w.B.Signals(w.Rec, w.Look, slot, w.Now, w.Unix);
        var s = ReadSend(w);
        w.F.Replied(s, Err(429, "limit"), w.Now); Done(w, w.Tick());
        var hold = w.B.Hold(w.Rec, w.Look, "slot:station1x1", "Workbench");
        var stopped = w.B.Stopped(w.Rec, w.Look);
        Program.Check(w.B.Pending(AIBasePlanFlow.BasePlan, "base") && w.B.JudgeDown("base") && hold.Stop && hold.Why == "기지 설계 판단(Claude) 기다림 — Workbench 놓기 멈춤" && stopped.SequenceEqual(new[] { "slot:station1x1" }),
            $"BASEPLANFLOW claude down (꼭 3): a failed call — still down: Hold stops, can_do.place leaves the item out (Stopped {string.Join(",", stopped)})");
        var d3 = w.Until(2 * 60_000);
        if (d3.Act == JudgeAct.Read) { w.F.MapRead(d3.Job, AIBasePlanFlow.MapOf(w.In, w.Look, w.Ask), w.Now); d3 = w.Tick(); }
        for (int k = 0; k < 2 && d3.Act == JudgeAct.Send; k++) { w.Pass(5000); w.F.Replied(d3.Send, Ok(d3.Send, Answer()), w.Now); d3 = w.Tick(); }
        Done(w, d3);
        var hold3 = w.B.Hold(w.Rec, w.Look, "slot:station1x1", "Workbench");
        Program.Check(d3.Act == JudgeAct.Accept && !w.B.JudgeDown("base") && !hold3.Stop && w.B.Stopped(w.Rec, w.Look).Count == 0 && w.Logged("judge back for base"),
            "BASEPLANFLOW claude down (꼭 3): the 1 min retry answered → claude up, placing goes on (Go), the item back in can_do.place");
        var x = new W("llm");
        x.B.Look(null, x.Look, x.Now);
        var xs = ReadSend(x);
        x.F.Replied(xs, Err(429, "limit"), x.Now); Done(x, x.Tick());
        bool down1 = x.B.Hold(new BasePlanRecord(), x.Look, "slot:station1x1", "Workbench").Stop;
        int said1 = x.B.Notices.Count(n => n.Text.Contains("Claude 판단을 기다리는 중이라"));
        x.B.Notices.Clear();
        var xd = x.Until(2 * 60_000);
        if (xd.Act == JudgeAct.Send) { x.Pass(5000); x.F.Replied(xd.Send, Ok(xd.Send, "말만 있음"), x.Now); }
        bool upAfterAsk = !x.B.JudgeDown("base") && x.Logged("next=AskAgain");
        var xd2 = x.Tick();
        if (xd2.Act == JudgeAct.Send) { x.Pass(5000); x.F.Replied(xd2.Send, Err(0, "timeout"), x.Now); x.Tick(); }
        bool down2 = x.B.Hold(new BasePlanRecord(), x.Look, "slot:station1x1", "Workbench").Stop;
        Program.Check(down1 && said1 == 1 && upAfterAsk && down2 && x.B.Notices.Count(n => n.Text.Contains("Claude 판단을 기다리는 중이라")) == 1,
            "BASEPLANFLOW claude down (꼭 3): an answer asked again is a call that worked (up); the next call failing is a new down spell — its notice once more");
    }

    static void Queue()
    {
        var w = new W();
        w.B.Farm(w.Look, JudgeWhy.First, w.Now, "F1 test");
        w.B.Look(null, w.Look, w.Now);
        w.F.Trigger(FindArea(w), "base", 0, 0, JudgeWhy.First, w.Now);
        var order = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            var d = w.Until(30_000);
            if (d.Job == null) break;
            order.Add(d.Job.Kind.Name);
            w.F.Bump(d.Job.Kind.Name, "base", "next");
        }
        Program.Check(order.SequenceEqual(new[] { "base_area", "base_plan", "farm_plan" }),
            $"BASEPLANFLOW queue (S4 6.8): one line a world, by kind — base_area > base_plan > farm_plan, whatever the trigger order ({string.Join(" > ", order)})");
    }
    // the base_area kind registered in the harness (BaseArea() makes a new instance each call)
    internal static JudgeKind FindArea(W w)
    {
        var f = typeof(JudgeFlow).GetField("_kinds", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        return ((Dictionary<string, JudgeKind>)f.GetValue(w.F))["base_area"];
    }

    static void SignalsCall()
    {
        // S-slot: at once — B7 검수 꼭 4 (HEAD (가)): 2 min after the first design too, no 20 min auto gap
        var w = new W("llm");
        w.B.Look(null, w.Look, w.Now); Done(w, Judge(w, Answer()));
        w.Pass(2 * 60_000);
        var c1 = w.B.Signals(w.Rec, w.Look, new[] { SignalNow.Slot("Workbench", 1, 1, true) }, w.Now, w.Unix);
        Program.Check(c1.SequenceEqual(new[] { "slot:station1x1" }) && w.B.Pending(AIBasePlanFlow.BasePlan, "base") && w.B.SignalOf("base") == "slot:station1x1" && w.Rec.Signal("slot:station1x1")?.N == 1 && SignalNow.SlotKey("WoodenChest", 1, 1) == "slot:chest1x1",
            "BASEPLANFLOW S-slot (4.3, 확정 Q3′, 꼭 4): a slot key standing → P3 at once, 2 min after the first design too (no 20 min auto gap; the judgement's signal kept for the read)");
        var sr = ReadSend(w);
        Program.Check(sr != null && w.In.Signal == "slot:station1x1", "BASEPLANFLOW S-slot (꼭 4): that P3 is read and sent at once, with its signal");
        // S-farm: twice in a row, and only with a waiting farm worker
        var f = new W("llm");
        f.B.Look(null, f.Look, f.Now); Done(f, Judge(f, Answer()));
        f.Pass(21 * 60_000);
        var farm = SignalNow.Farm(40, 30, false);
        var a1 = f.B.Signals(f.Rec, f.Look, new[] { farm }, f.Now, f.Unix);
        f.Pass(60_000);
        var a2 = f.B.Signals(f.Rec, f.Look, new[] { farm }, f.Now, f.Unix);
        f.Pass(60_000);
        var a3 = f.B.Signals(f.Rec, f.Look, new[] { SignalNow.Farm(40, 30, true) }, f.Now, f.Unix);
        var small = SignalNow.Farm(40, 37, true);
        Program.Check(farm.Stands && farm.Short == 10 && !small.Stands && !SignalNow.Farm(5, 4, true).Stands && SignalNow.Farm(5, 3, true).Stands
                      && a1.Count == 0 && a2.Count == 0 && f.Logged("no waiting farm worker, not called") && a3.SequenceEqual(new[] { "farm" }) && f.Rec.Signal("farm").Tries == 0,
            "BASEPLANFLOW S-farm (4.3, 고침 3 N3): short by more than max(1, 10 %) — once: not yet; twice with no waiting farm worker: recorded, not called, no try; with one: P3");
        // a key that no longer stands is dropped (its tries with it)
        f.Rec.Signal("farm").Tries = 1;
        f.B.Signals(f.Rec, f.Look, new[] { SignalNow.Farm(40, 40, true) }, f.Now, f.Unix);
        Program.Check(f.Rec.Signal("farm") == null && f.Logged("signal farm cleared"), "BASEPLANFLOW signals: a key no longer standing is dropped with its tries");
    }

    // P3 → widen with a dig job → the job done → the key still stands → tries 1 → P3 again → no dig → still stands → tries 2 → stuck
    static void TriesStuck()
    {
        var w = new W("llm");
        w.B.Look(null, w.Look, w.Now); Done(w, Judge(w, Answer()));
        w.Pass(60_000);                                                    // 꼭 4: no 20 min wait before an S-slot P3
        var slot = new[] { SignalNow.Slot("Workbench", 1, 1, true) };
        w.B.Signals(w.Rec, w.Look, slot, w.Now, w.Unix);
        var r1 = Done(w, Judge(w, Answer(digs: EastDig)));
        var sig = r1.Signal("slot:station1x1"); var job = r1.Digs.LastOrDefault();
        Program.Check(job != null && job.State == BasePlanDig.Planned && sig.Wait == job.Id && sig.Judged && sig.Tries == 0,
            "BASEPLANFLOW tries: the widen answer applied — its dig job planned, the signal waits on it (the try not counted yet)");
        var calls = new List<int>();
        foreach (var st in new[] { BasePlanDig.Planned, BasePlanDig.Doing, BasePlanDig.Paused })
        {
            job.State = st; w.Pass(60_000);
            calls.Add(w.B.Signals(w.Rec, w.Look, slot, w.Now, w.Unix).Count);
        }
        Program.Check(calls.All(n => n == 0) && sig.Tries == 0 && sig.Wait == job.Id,
            "BASEPLANFLOW tries (4.3, N3): while its dig job is planned · doing · paused — no call again, no try");
        job.State = BasePlanDig.Done; w.Pass(60_000);
        var again = w.B.Signals(w.Rec, w.Look, slot, w.Now, w.Unix);
        Program.Check(sig.Tries == 1 && !sig.Stuck && sig.Wait == "" && again.SequenceEqual(new[] { "slot:station1x1" }),
            "BASEPLANFLOW tries: the job done and the key still standing → tries 1, and a widen judgement again");
        Done(w, Judge(w, Answer()));
        Program.Check(sig.Judged && sig.Wait == "" && sig.Tries == 1, "BASEPLANFLOW tries: a widen answer with no dig job — its try is counted at the next count");
        w.Pass(60_000);
        var third = w.B.Signals(w.Rec, w.Look, slot, w.Now, w.Unix);
        var hold = w.B.Hold(w.Rec, w.Look, "slot:station1x1", "Workbench");
        Program.Check(sig.Tries == 2 && sig.Stuck && third.Count == 0 && w.B.Notices.Exists(n => n.Key == "slot:station1x1" && n.Text.Contains("시설 1x1 자리를 더 낼 수 없어") && n.Text.Contains("`/ai base 설계 다시`")
                          && n.NoUpper == AIBasePlanFlow.StuckText("slot:station1x1", false) && n.NoUpper.Contains(AIBaseAreaRecheck.TailNoUpper))
                      && hold.Stop && hold.Why == "호스트가 풀기 전엔 Workbench 놓기 불가" && w.B.Stopped(w.Rec, w.Look).SequenceEqual(new[] { "slot:station1x1" }),
            "BASEPLANFLOW stuck (4.3): the same signal after two widenings → stuck, no auto call, one host notice; placing that size stops (Block words, can_do.place leaves it out)");
        w.Pass(60_000);
        Program.Check(w.B.Signals(w.Rec, w.Look, slot, w.Now, w.Unix).Count == 0 && w.B.Notices.Count(n => n.Key == "slot:station1x1") == 1, "BASEPLANFLOW stuck: later counts call nothing and say nothing again");
        // an answer that does not solve its signal: one try at once (3.4 12) — no second count for it
        var u = new W("llm");
        u.B.Look(null, u.Look, u.Now); Done(u, Judge(u, Answer()));
        u.Pass(60_000);
        u.B.Signals(u.Rec, u.Look, slot, u.Now, u.Unix);
        var ru = Done(u, Judge(u, Answer(craft: "[[-9,7,-8,7]]", digs: EastDig), Answer(craft: "[[-9,7,-8,7]]", digs: EastDig)));
        var su = ru?.Signal("slot:station1x1");
        Program.Check(su != null && su.Tries == 1 && !su.Judged && su.Wait == ru.Digs.Last().Id && u.Logged("답이 신호를 풀지 못함"),
            "BASEPLANFLOW tries (3.4 12): asked again and still not solving its signal → accepted, one try at once, its dig job still waited for");
        ru.Digs.Last().State = BasePlanDig.Done; u.Pass(60_000);
        u.B.Signals(u.Rec, u.Look, slot, u.Now, u.Unix);
        Program.Check(su.Tries == 1 && !su.Stuck, "BASEPLANFLOW tries: that judgement's try is not counted twice (the job done, the key standing: P3 again)");
    }

    // paused and stopped for no worker (or the host, a move) are no try; stopped after trying is
    static void NoTry()
    {
        var results = new Dictionary<string, (int tries, bool called)>();
        foreach (var why in new[] { BasePlanDig.NoWorker, BasePlanDig.ByHost, BasePlanDig.Moved, BasePlanDig.Tools, BasePlanDig.AllSkipped, BasePlanDig.Breach })
        {
            var w = new W("llm");
            w.B.Look(null, w.Look, w.Now); Done(w, Judge(w, Answer()));
            w.Pass(60_000);                                                // 꼭 4: S-slot P3 with no 20 min wait
            var slot = new[] { SignalNow.Slot("Workbench", 1, 1, true) };
            w.B.Signals(w.Rec, w.Look, slot, w.Now, w.Unix);
            var r = Done(w, Judge(w, Answer(digs: EastDig)));
            var job = r.Digs.Last(); job.State = BasePlanDig.Stopped; job.StopWhy = why;
            w.Pass(60_000);
            var c = w.B.Signals(w.Rec, w.Look, slot, w.Now, w.Unix);
            results[why] = (r.Signal("slot:station1x1").Tries, c.Count == 1);
        }
        Program.Check(results[BasePlanDig.NoWorker] == (0, true) && results[BasePlanDig.ByHost] == (0, true) && results[BasePlanDig.Moved] == (0, true)
                      && results[BasePlanDig.Tools] == (1, true) && results[BasePlanDig.AllSkipped] == (1, true) && results[BasePlanDig.Breach] == (1, true),
            "BASEPLANFLOW tries (고침 3 N3): a dig job stopped for no worker · by the host · by a move counts no try (called again with tries 0); stopped for tools · all skipped · a breach counts one — " + string.Join(", ", results.Select(p => $"{p.Key} {p.Value.tries}")));
        Program.Check(!new BasePlanDig { State = BasePlanDig.Paused }.Tried && new BasePlanDig { State = BasePlanDig.Paused }.Open && new BasePlanDig { State = BasePlanDig.Done }.Tried,
            "BASEPLANFLOW tries: paused is open (waited for, never a try); done is a try");
    }

    static BasePlanRecord Stuck2()
    {
        var r = new BasePlanRecord { BaseX = 0, BaseY = 0 };
        r.Signals.Add(new BasePlanSignal { Key = "farm", Tries = 2, Stuck = true });
        r.Signals.Add(new BasePlanSignal { Key = "slot:station1x1", Tries = 2, Stuck = true });
        return r;
    }
    static void Releases()
    {
        var got = new Dictionary<string, string>();
        foreach (var why in new[] { AIBasePlanFlow.ByHostAgain, AIBasePlanFlow.ByGear, AIBasePlanFlow.ByArea, AIBasePlanFlow.ByFarmPlan, AIBasePlanFlow.ByGround })
        {
            var r = Stuck2();
            AIBasePlanFlow.Unstick(r, why);
            got[why] = string.Join(",", r.Signals.Where(s => !s.Stuck && s.Tries == 0).Select(s => s.Key));
        }
        Program.Check(got["host"] == "farm,slot:station1x1" && got["gear"] == "farm,slot:station1x1" && got["area"] == "farm,slot:station1x1" && got["farm_plan"] == "farm" && got["ground"] == "farm",
            "BASEPLANFLOW stuck released (4.3): the host, a gear change, the S4 Rev — every key; the farm plan changed, ground blocks came — the farm key (tries back to 0)");
        // the same through the brain: P5 (and its call), the look on a new Rev, an accepted farm plan
        var w = new W("llm");
        var rec = Stuck2(); rec.AreaRev = 1; rec.AreaSource = "llm"; w.Set.Put(rec);
        var p5 = w.B.Host(rec, w.Look, w.Now);
        Program.Check(p5 == JudgeTrig.Queued && rec.Signals.All(s => !s.Stuck) && w.Logged("stuck released (host)") && w.F.Jobs[0].Why == JudgeWhy.HostAgain,
            "BASEPLANFLOW P5: '/ai base 설계 다시' releases every stuck key and judges again (host gap)");
        var w2 = new W("llm"); var rec2 = Stuck2(); rec2.AreaRev = 1; rec2.AreaSource = "llm";
        w2.B.Look(rec2, w2.Look, w2.Now);                                   // the session's first look: Rev 1 taken
        bool firstKept = rec2.Signals.All(s => s.Stuck);
        w2.Look.AreaRev = 2;
        w2.B.Look(rec2, w2.Look, w2.Now + 1000);
        Program.Check(firstKept && rec2.Signals.All(s => !s.Stuck) && w2.Logged("stuck released (S4 Rev 1→2)"), "BASEPLANFLOW stuck released: the look on a new S4 Rev (one the brain saw change in this session)");
        var w3 = new W("llm"); var rec3 = Stuck2(); w3.Set.Put(rec3);
        w3.B.Farm(w3.Look, JudgeWhy.HostAgain, w3.Now, "F5 test");
        var d = Judge(w3, "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":12,\"why\":\"체력\"}],\"keep_seeds\":[\"CarrockSeed\"],\"why\":\"t\"}");
        var fr = w3.B.Done(w3.Set, d, w3.Look, w3.Unix);
        Program.Check(fr == rec3 && rec3.Farm?.Total == 12 && rec3.Farm.KeepSeeds.SequenceEqual(new[] { "CarrockSeed" }) && !rec3.Signal("farm").Stuck && rec3.Signal("slot:station1x1").Stuck,
            "BASEPLANFLOW stuck released: an accepted farm plan (its crops, keep_seeds, total written) frees the farm key only");
    }

    // B7 검수 꼭 2: S4's Rev counts from 0 at every start — a new session (a new brain) on a saved area_rev of another count, the range
    // the same: the stuck keys stay (no release at each start), no P4, the record takes the session's Rev; a Rev change seen after
    // that releases them
    static void RevRestart()
    {
        var w = new W("llm");
        var rec = new BasePlanRecord { BaseX = 0, BaseY = 0, AreaRev = 12, AreaSource = "llm" };
        var z = new BasePlanZone { Id = "farm1", Kind = "farm" }; z.Rects.Add((-9, -7, 9, -3)); rec.Zones.Add(z);
        rec.Signals.Add(new BasePlanSignal { Key = "farm", Tries = 2, Stuck = true });
        w.Set.Put(rec);
        w.Look.AreaRev = 0;                                                 // AIBaseArea.Rev after a restart, nothing changed in the range
        var first = w.B.Look(rec, w.Look, w.Now);
        Program.Check(first == null && rec.Signal("farm").Stuck && rec.Signal("farm").Tries == 2 && rec.AreaRev == 0 && w.F.Jobs.Count == 0 && !w.Logged("stuck released"),
            $"BASEPLANFLOW Rev across a restart (꼭 2): saved area_rev 12, the session's Rev 0, the range the same — stuck kept (tries {rec.Signal("farm").Tries}), no P4, the record takes Rev 0");
        w.Look.AreaRev = 1;
        w.B.Look(rec, w.Look, w.Now + 1000);
        Program.Check(!rec.Signal("farm").Stuck && w.Logged("stuck released (S4 Rev 0→1)"), "BASEPLANFLOW Rev (꼭 2): a Rev change seen in this session releases them (4.3)");
        // a restart with the range changed meanwhile: the first look compares the shapes — P4 (the stuck keys still kept)
        var v = new W("llm");
        var rec2 = new BasePlanRecord { BaseX = 0, BaseY = 0, AreaRev = 12, AreaSource = "llm" }; rec2.Zones.Add(z);
        rec2.Signals.Add(new BasePlanSignal { Key = "farm", Tries = 2, Stuck = true });
        v.Look.AreaRev = 0; v.Look.InRange = (x, y) => y >= -2;
        var p4 = v.B.Look(rec2, v.Look, v.Now);
        Program.Check(p4 == JudgeTrig.Queued && v.Logged("P4 구역 farm1의 100%가 기지 범위 밖") && rec2.Signal("farm").Stuck,
            "BASEPLANFLOW Rev (꼭 2): a restart on a range that did change — the first look still finds P4 by the shapes, no stuck release");
    }

    // B7 검수 꼭 1: the record's area_rev · area_source are those of the read the design was made on — A: P1 on a fallback range fails,
    // S4 turns llm meanwhile, the 1 min retry sends the map read before → the record says fallback rev 1 → P4 on the next looks;
    // E: a host fix of the range (Rev up) while the answer is on its way → the record says the read's Rev → P4 (the zone out)
    static void AreaAtRead()
    {
        var w = new W("fallback");
        w.B.Look(null, w.Look, w.Now);
        var s = ReadSend(w);
        w.F.Replied(s, Err(429, "limit"), w.Now);
        Done(w, w.Tick());
        w.Look.AreaSource = "llm"; w.Look.AreaRev = 2;                       // S4 accepted its own retry while base_plan rested
        w.B.Look(null, w.Look, w.Now);
        var d = w.Until(2 * 60_000);
        bool sentOld = d.Act == JudgeAct.Send;
        JudgeDo acc = JudgeDo.Nothing;
        if (sentOld) { w.Pass(5000); w.F.Replied(d.Send, Ok(d.Send, Answer()), w.Now); acc = w.Tick(); }
        var r = Done(w, acc);
        var p4 = r == null ? null : w.B.Look(r, w.Look, w.Now + 25 * 60_000);
        Program.Check(sentOld && r != null && r.AreaSource == "fallback" && r.AreaRev == 1 && p4 == JudgeTrig.Queued && w.Logged("P4 기지 범위가 임시(fallback)에서 llm로 바뀜"),
            $"BASEPLANFLOW range at the read (꼭 1, A): the 1 min retry sent the fallback map — the record says area_source {r?.AreaSource} area_rev {r?.AreaRev}, the look after the gap → P4 ({p4})");
        var e = new W("llm");
        e.B.Look(null, e.Look, e.Now);
        var es = ReadSend(e);
        e.Look.AreaRev = 2; e.Look.InRange = (x, y) => y >= -2;            // '/ai base 범위 여기 빼기': the farm rows y -7..-3 out, Rev up
        e.B.Look(null, e.Look, e.Now);
        e.Pass(5000); e.F.Replied(es, Ok(es, Answer()), e.Now);
        var er = Done(e, e.Tick());
        string why = AIBasePlanFlow.AreaWhy(er, e.Look);
        var ep4 = er == null ? null : e.B.Look(er, e.Look, e.Now + 25 * 60_000);
        Program.Check(er != null && er.AreaRev == 1 && er.AreaSource == "llm" && why == "구역 farm1의 100%가 기지 범위 밖" && ep4 == JudgeTrig.Queued,
            $"BASEPLANFLOW range at the read (꼭 1, E): the range cut while the answer was on its way — the record says the read's Rev {er?.AreaRev}, P4 '{why}' ({ep4})");
        var noLook = AIBasePlanFlow.MapOf(w.In, null, w.Ask);
        Program.Check(!noLook.CanJudge && noLook.Why == "읽은 때의 기지 범위 모름", "BASEPLANFLOW range at the read (꼭 1): a read with no look of its range cannot be judged (the record would not know what it stands on)");
    }

    // B7 재검수 꼭 1 (review-b7-2 H1 · H2): P4 compares only the tiles of a zone that were inside when the design was read (the read's
    // range ∪ its dig tiles ∪ the dug ones), and an open dig job's tiles count as inside; an older record (no "inside") takes them
    // from the range at the first ready look
    static void ZoneInside()
    {
        // H1: the farm rect over the range (Check cut 114 tiles with a warning) — the same session no P4; a restart (the file written
        // and read back, a new brain, S4 Rev 0, the range the same) no P4 either; a restart on a range cut → P4
        var w = new W("llm");
        w.B.Look(null, w.Look, w.Now);
        var r = Done(w, Judge(w, Answer(farm: "[[-9,-14,9,-3]]")));
        bool cut = r != null && r.Warnings.Exists(x => x.Contains("farm1: 창·기지 범위 밖 114칸 자름"));
        var same = r == null ? null : w.B.Look(r, w.Look, w.Now + 25 * 60_000);
        string text = w.Set.Write();
        AIBasePlanSet.TryRead(text, out var back);
        var r2 = back?.Find("base");
        var w2 = new W("llm"); w2.Look.AreaRev = 0;
        var p4 = r2 == null ? null : w2.B.Look(r2, w2.Look, w2.Now);
        Program.Check(cut && same == null && text.Contains("\"inside\":[") && r2 != null && p4 == null && r2.AreaRev == 0 && !w2.Logged("P4"),
            $"BASEPLANFLOW P4 on the inside at the read (재검수 꼭 1, H1): a farm rect cut by the range at the read — the same session no P4 ({same}), a restart on the same range no P4 ({p4}) — {w2.L.LastOrDefault(x => x.Contains("P4"))}");
        AIBasePlanSet.TryRead(text, out var back3);
        var w3 = new W("llm"); w3.Look.AreaRev = 0; w3.Look.InRange = (x, y) => y >= -2;
        var p4cut = w3.B.Look(back3.Find("base"), w3.Look, w3.Now);
        Program.Check(p4cut == JudgeTrig.Queued && w3.Logged("P4 구역 farm1의 100%가 기지 범위 밖"),
            "BASEPLANFLOW P4 on the inside at the read (꼭 1): a restart on a range that lost the farm rows → P4 (the inside tiles are in the file)");
        // H2: a widen answer whose farm zone lies on its own planned dig tiles — the first tile dug and pinned (Rev up) → no P4 while the
        // job is open; the job stopped after trying with its tiles not dug → P4 (the widening failed)
        var h = new W("llm");
        h.B.Look(null, h.Look, h.Now);
        var hr = Done(h, Judge(h, Answer(digs: "[{\"for\":\"farm1\",\"rects\":[[-9,-11,9,-9]]}]", farm: "[[-9,-11,9,-3]]")));
        var job = hr?.Digs.LastOrDefault();
        var range = new HashSet<(int x, int y)>(h.In.Range) { (-9, -9) };
        h.Look.AreaRev = 2; h.Look.InRange = (x, y) => range.Contains((x, y));
        var digging = hr == null ? null : h.B.Look(hr, h.Look, h.Now + 21 * 60_000);
        bool synced = hr != null && hr.AreaRev == 2;
        if (job != null) { job.State = BasePlanDig.Stopped; job.StopWhy = BasePlanDig.Tools; }
        h.Look.AreaRev = 3;
        var failed = hr == null ? null : h.B.Look(hr, h.Look, h.Now + 45 * 60_000);
        Program.Check(job != null && job.Todo.Count == 3 && digging == null && synced && failed == JudgeTrig.Queued && h.Logged("P4 구역 farm1의 33%가 기지 범위 밖"),
            $"BASEPLANFLOW P4 on the inside at the read (꼭 1, H2): a zone on its own planned dig tiles — a tile pinned while the job is open: no P4 ({digging}), the record takes the Rev; the job stopped with the rest not dug → P4 ({failed})");
        // an older record (no "inside"): the first ready look takes them from the range now — no P4 at a restart; cut later → P4
        var o = new W("llm");
        var old = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0, AreaRev = 7, AreaSource = "llm" };
        var oz = new BasePlanZone { Id = "farm1", Kind = "farm" }; oz.Rects.Add((-9, -14, 9, -3)); old.Zones.Add(oz);
        var os = new AIBasePlanSet(); os.Put(old);
        string otext = os.Write();
        AIBasePlanSet.TryRead(otext, out var oback);
        var orec = oback.Find("base");
        o.Look.AreaRev = 0;
        var ofirst = o.B.Look(orec, o.Look, o.Now);
        o.Look.AreaRev = 1; o.Look.InRange = (x, y) => y >= -2;
        var olater = o.B.Look(orec, o.Look, o.Now + 1000);
        Program.Check(!otext.Contains("\"inside\"") && orec.Zone("farm1").Inside != null && ofirst == null && orec.AreaRev == 0 && o.Logged("inside tiles taken from the range now") && olater == JudgeTrig.Queued && o.Logged("P4 구역 farm1의 100%가 기지 범위 밖"),
            $"BASEPLANFLOW P4 on the inside (꼭 1, an older file): a zone with no inside — taken from the range at the first ready look (no P4 at the restart: {ofirst}); a range cut later in the session → P4 ({olater})");
    }

    // 재검수 꼭 2 (I): a restart whose first looks come before S4 has its record or its inside — nothing compared, the record's area_rev
    // kept; when S4's saved range is there (its Rev unchanged by the load) the shapes are compared → P4
    static void FirstLookReady()
    {
        var a = new W("llm"); a.Look.AreaRev = 5;
        a.B.Look(null, a.Look, a.Now); Done(a, Judge(a, Answer()));
        AIBasePlanSet.TryRead(a.Set.Write(), out var back);
        var rec = back.Find("base");
        var w = new W("llm"); w.Set.Put(rec);
        w.Look.AreaRev = 0; w.Look.AreaSource = null; w.Look.InRange = null;          // S4 still reading its file
        var t1 = w.B.Look(rec, w.Look, w.Now);
        int kept1 = rec.AreaRev;
        w.Look.AreaSource = "llm";                                                     // its record, no inside yet
        var t2 = w.B.Look(rec, w.Look, w.Now + 500);
        int kept2 = rec.AreaRev;
        w.Look.InRange = (x, y) => y >= -2;                                            // the saved range (the farm rows out), Rev 0 still
        var t3 = w.B.Look(rec, w.Look, w.Now + 1000);
        Program.Check(t1 == null && t2 == null && kept1 == 5 && kept2 == 5 && t3 == JudgeTrig.Queued && w.Logged("P4 구역 farm1의 100%가 기지 범위 밖"),
            $"BASEPLANFLOW first look (재검수 꼭 2, I): before S4 is ready (no source / no inside) the record's area_rev is kept ({kept1}, {kept2}); S4's saved range loaded with its Rev unchanged → P4 ({t3})");
    }

    // 재검수 꼭 3 (J): claude down after a P3 gave up; the item is out of can_do.place, so nobody places it and no S-slot count comes —
    // the brain itself starts P3 of a stopped key 60 min after the last failure with no judgement open; it counts in the 4 an hour
    static void DownRetry()
    {
        // 3판 2.1 (DownRetryMs 1 min): claude down and no judgement of the base open (it was ended) — the brain starts P3 of the stopped key
        // a minute after the last failure, in the base_plan sends of the hour
        var w = new W("llm");
        w.B.SlotP3 = true;
        w.B.Look(null, w.Look, w.Now); Done(w, Judge(w, Answer()));
        w.Pass(2 * 60_000);
        w.B.Signals(w.Rec, w.Look, new[] { SignalNow.Slot("Workbench", 1, 1, true) }, w.Now, w.Unix);
        var s = ReadSend(w);
        w.F.Replied(s, Err(503, "busy"), w.Now); Done(w, w.Tick());
        w.F.Bump("base_plan", "base", "test");                                     // the job ended (a move, a reload): no runner retry
        long failedAt = w.Now;
        bool down = w.B.JudgeDown("base") && w.B.Stopped(w.Rec, w.Look).SequenceEqual(new[] { "slot:station1x1" });
        var marked = w.Rec.Signal("slot:station1x1"); if (marked != null) marked.Recorded = true;
        int at = -1; JudgeTrig? retry = null;
        for (int sec = 5; sec <= 180 && retry == null; sec += 5)
        {
            w.Now = failedAt + sec * 1000L;
            var t = w.B.Look(w.Rec, w.Look, w.Now);
            if (t == JudgeTrig.Queued || t == JudgeTrig.Later) { retry = t; at = sec; }
        }
        bool unmarked = marked != null && !marked.Recorded;
        var rs = retry == null ? null : ReadSend(w);
        bool carried = rs != null && w.In.Signal == "slot:station1x1";
        if (rs != null) { w.Pass(5000); w.F.Replied(rs, Ok(rs, Answer()), w.Now); Done(w, w.Tick()); }
        Program.Check(down && retry == JudgeTrig.Queued && at >= 60 && at <= 65 && carried && unmarked && w.Logged("P3 slot:station1x1 (judge down") && !w.B.JudgeDown("base") && w.B.Stopped(w.Rec, w.Look).Count == 0,
            $"BASEPLANFLOW claude down retried (3판 2.1, 재검수 꼭 3): no judgement open — the brain starts P3 of the stopped key {at} s after the last failure ({retry}, the read carries the key; a recorded mark cleared {unmarked}); the answer → up");
    }

    // 재검수 꼭 4 (K; G3 kept): another key's dig job pins a tile every look (S4 Rev up each time) — the stuck key is not released while a
    // dig job is open; once none is open the Rev change releases it once; stuck again → no second notice (a log line) until the host
    static void RevOnce()
    {
        var w = new W("llm");
        w.B.Look(null, w.Look, w.Now); Done(w, Judge(w, Answer()));
        var big = new[] { SignalNow.Slot("Workbench", 9, 9, true) };
        w.Pass(2 * 60_000);
        w.B.Signals(w.Rec, w.Look, big, w.Now, w.Unix);
        Done(w, Judge(w, Answer()));                                                  // no slot of 9×9, no dig tile → stuck at once, the notice
        var sig = w.Rec.Signal("slot:station9x9");
        int said0 = w.B.Notices.Count(n => n.Key == "slot:station9x9"); w.B.Notices.Clear();
        var d9 = new BasePlanDig { Id = "d9", State = BasePlanDig.Doing, For = "craft" }; w.Rec.Digs.Add(d9);
        w.Pass(2 * 60_000);
        int p3 = 0, notices = 0, rev = 1;
        long end = w.Now + 60 * 60_000;
        while (w.Now < end)
        {
            rev++; w.Look.AreaRev = rev;                                                  // a tile of d9 dug and pinned
            w.B.Look(w.Rec, w.Look, w.Now);
            if (w.B.Signals(w.Rec, w.Look, big, w.Now, w.Unix).Count > 0) { p3++; Done(w, Judge(w, Answer())); }
            notices += w.B.Notices.Count; w.B.Notices.Clear();
            w.Pass(2 * 60_000);
        }
        bool held = p3 == 0 && notices == 0 && sig != null && sig.Stuck;
        d9.State = BasePlanDig.Done;                                                      // the widening over: the last tile pinned
        rev++; w.Look.AreaRev = rev;
        w.B.Look(w.Rec, w.Look, w.Now);
        bool freed = !sig.Stuck && w.Logged("stuck released (S4 Rev");
        int after = 0;
        for (int k = 0; k < 10; k++)
        {
            w.B.Look(w.Rec, w.Look, w.Now);
            if (w.B.Signals(w.Rec, w.Look, big, w.Now, w.Unix).Count > 0) { after++; Done(w, Judge(w, Answer())); }
            w.Pass(2 * 60_000);
        }
        int notices2 = w.B.Notices.Count(n => n.Key == "slot:station9x9");
        AIBasePlanSet.TryRead(w.Set.Write(), out var back);
        bool kept = back.Find("base").Signal("slot:station9x9")?.Said == true;
        Program.Check(said0 == 1 && held && freed && after == 1 && sig.Stuck && notices2 == 0 && w.Logged("stuck again") && kept,
            $"BASEPLANFLOW Rev release once (재검수 꼭 4, K): an hour of another key's digging (Rev up a tile) — P3 of the stuck key {p3}, notices {notices}; the jobs over → released once, P3 {after}, stuck again with no second notice ({notices2}); 'said' kept in the file");
        // the host releases it: its notice may be said again
        w.Pass(61_000);
        w.B.Host(w.Rec, w.Look, w.Now);
        Done(w, Judge(w, Answer()));
        w.Pass(61_000);
        var c = w.B.Signals(w.Rec, w.Look, big, w.Now, w.Unix);
        if (c.Count > 0) Done(w, Judge(w, Answer()));
        Program.Check(c.Count == 1 && sig.Stuck && w.B.Notices.Count(n => n.Key == "slot:station9x9") == 1,
            $"BASEPLANFLOW Rev release once (꼭 4): after the host's '/ai base 설계 다시' the key stuck again says its notice once more ({c.Count} {sig.Stuck} {w.B.Notices.Count(n => n.Key == "slot:station9x9")} {string.Join(" | ", w.L.Skip(w.L.Count - 12))})");
    }

    // 재검수 HEAD 결정 5: a key stuck because digging was off (the B8a NoDig branch: the widen answer could not dig) is released when
    // digging is on again (baseplan-dig.off gone); a key stuck for another reason stays; not known (DigOn null) releases nothing
    static void DigBack()
    {
        const string key = "slot:station1x1";
        var inW = BasePlanMapTests.Room(); inW.NoDig = true; inW.Signal = key;
        var v = AIBasePlanRules.Check(AIBasePlanMap.Build(inW), Answer(craft: "[[-9,2,-9,2]]", digs: EastDig), new BasePlanAsk { Asked = AIBasePlanRules.AskMax });
        var w = new W("llm"); w.Look.DigOn = false;
        var rec = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0, AreaRev = 1, AreaSource = "llm" }; w.Set.Put(rec);
        rec.Signals.Add(new BasePlanSignal { Key = "farm", Tries = 2, Stuck = true, Said = true });   // stuck after two widenings
        w.B.Judged(rec, key, v, "");
        var sig = rec.Signal(key);
        bool stuck0 = v.DigOff && sig.Stuck && w.B.Notices.Exists(n => n.Text.Contains("벽 캐기가 꺼져 있어(baseplan-dig.off)"));
        w.B.Look(rec, w.Look, w.Now);
        bool offKept = sig.Stuck && w.B.Hold(rec, w.Look, key, "Workbench").Stop;
        w.Look.DigOn = null;
        w.B.Look(rec, w.Look, w.Now + 500);
        bool unknownKept = sig.Stuck;
        AIBasePlanSet.TryRead(w.Set.Write(), out var back);                           // the why is in the file
        var rec2 = back.Find("base"); var sig2 = rec2.Signal(key);
        w.Look.DigOn = true;
        w.B.Look(rec2, w.Look, w.Now + 1000);
        var hold = w.B.Hold(rec2, w.Look, key, "Workbench");
        var c = w.B.Signals(rec2, w.Look, new[] { SignalNow.Slot("Workbench", 1, 1, true) }, w.Now + 1000, w.Unix);
        Program.Check(stuck0 && offKept && unknownKept && !sig2.Stuck && sig2.Tries == 0 && !hold.Stop && rec2.Signal("farm").Stuck && w.Logged("stuck released (digging on)") && c.SequenceEqual(new[] { key }),
            $"BASEPLANFLOW dig back on (재검수 HEAD 결정 5): stuck by baseplan-dig.off — kept while off or not known, released when digging is on (placing goes on, P3 again: {c.Count}); the farm key stuck for another reason stays");
    }

    // review-b8a 꼭 1: the base moved and brain.Moved did not see it (baseplan.off, the file not read yet, the brain made after) — the
    // next look stops the old point's open dig job (moved) and asks for a save; Apply never carries an open job to another point's
    // record (its dug tiles kept), so the new point's Rev release is not held by it
    static void MovedUnseen()
    {
        var w = new W("llm");
        w.B.Look(null, w.Look, w.Now);
        var r = Done(w, Judge(w, Answer(digs: EastDig)));
        var d1 = r?.Digs.FirstOrDefault();
        bool open0 = d1 != null && d1.Open && !w.B.TakeChanged();
        w.Pass(21 * 60_000);
        var b2 = new BasePlanBrain(w.F) { Log = s => w.L.Add(s) };                  // on again: a new brain, no Moved seen
        w.Look.X = 30; w.Look.Y = 5; w.Look.AreaRev = 2;
        var p1 = b2.Look(r, w.Look, w.Now);
        bool stopped = d1 != null && d1.State == BasePlanDig.Stopped && d1.StopWhy == BasePlanDig.Moved && b2.TakeChanged() && !b2.TakeChanged() && w.Logged("is not the base point (30,5)");
        var r2 = b2.Done(w.Set, Judge(w, Answer()), w.Look, w.Unix);
        var sig = new BasePlanSignal { Key = "slot:station9x9", Tries = 2, Stuck = true, Said = true };
        r2?.Signals.Add(sig);
        b2.Look(r2, w.Look, w.Now + 1000);
        w.Look.AreaRev = 3;                                                             // the new point's range widened
        b2.Look(r2, w.Look, w.Now + 2000);
        Program.Check(open0 && p1 == JudgeTrig.Queued && stopped && r2 != null && r2.BaseX == 30 && !r2.Digs.Exists(d => d.Open) && r2.Digs.Exists(d => d.Id == d1.Id) && !sig.Stuck && w.Logged("stuck released (S4 Rev 2→3)"),
            $"BASEPLANFLOW moved unseen (review-b8a 꼭 1): the next look stops the old point's open dig job (moved) and asks for a save; the new point designed ({p1}), no open job in its record, its Rev release not held");
        // Apply alone: an open job of another point's record comes over stopped (its dug tiles kept); the same point keeps it open
        var v = AIBasePlanRules.Check(AIBasePlanMap.Build(BasePlanMapTests.Room()), Answer(), new BasePlanAsk());
        BasePlanRecord Prev()
        {
            var p = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0, Gen = 3 };
            var od = new BasePlanDig { Id = "d1", State = BasePlanDig.Paused }; od.Dug.Add((0, 11, 12)); p.Digs.Add(od);
            p.Digs.Add(new BasePlanDig { Id = "d2", State = BasePlanDig.Done });
            return p;
        }
        var far = AIBasePlanFlow.Apply(Prev(), new JudgeJob { Kind = AIBasePlanFlow.BasePlan, BaseId = "base", X = 30, Y = 5 }, v, null, w.Unix, "", out _);
        var near = AIBasePlanFlow.Apply(Prev(), new JudgeJob { Kind = AIBasePlanFlow.BasePlan, BaseId = "base", X = 0, Y = 0 }, v, null, w.Unix, "", out _);
        var fd = far.Digs.Find(d => d.Id == "d1");
        Program.Check(far.Digs.Count == 2 && fd.State == BasePlanDig.Stopped && fd.StopWhy == BasePlanDig.Moved && fd.Dug.Count == 1 && far.Digs[1].State == BasePlanDig.Done && near.Digs.Find(d => d.Id == "d1").Open,
            "BASEPLANFLOW moved unseen (review-b8a 꼭 1): Apply at another point carries the old jobs stopped (moved) with their dug tiles (S4 FillExempt); at the same point an open job stays open");
    }

    // review-b8a 확인 2 (HEAD): a widening judged with digging off 'solves' its signal on paper — the key still stands twice → stuck by its
    // tries with dig_off as its why → kept while off, released when digging is on again (before: why "", only the host released it);
    // digging on again before the count: the try of that answer is still a dig_off one
    static void DigOffTries()
    {
        const string key = "slot:station1x1";
        var inW = BasePlanMapTests.Room(); inW.NoDig = true; inW.Signal = key;
        var v = AIBasePlanRules.Check(AIBasePlanMap.Build(inW), Answer(), new BasePlanAsk { Asked = AIBasePlanRules.AskMax });
        var stands = new[] { SignalNow.Slot("Workbench", 1, 1, true) };
        foreach (bool onAtCount in new[] { false, true })
        {
            var w = new W("llm"); w.Look.DigOn = onAtCount;
            var rec = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0, AreaRev = 1, AreaSource = "llm" }; w.Set.Put(rec);
            for (int k = 0; k < 2; k++) { w.B.Judged(rec, key, v, ""); w.B.Signals(rec, w.Look, stands, w.Now, w.Unix); w.Pass(60_000); }
            var sig = rec.Signal(key);
            bool stuck = sig != null && sig.Stuck && sig.Tries == 2 && sig.StuckWhy == BasePlanSignal.DigOff;
            bool kept = true;
            if (!onAtCount) { w.B.Look(rec, w.Look, w.Now); kept = sig.Stuck; w.Look.DigOn = true; }
            w.B.Look(rec, w.Look, w.Now + 1000);
            Program.Check(v.DigOff && v.SignalSolved && stuck && kept && !sig.Stuck && sig.Tries == 0 && w.Logged("stuck released (digging on)"),
                $"BASEPLANFLOW dig off tries (review-b8a 확인 2) digging {(onAtCount ? "on" : "off")} at the count: a dig-off widening that still stands twice → stuck with why dig_off ({sig?.StuckWhy}), released when digging is on");
        }
    }

    // review-b8a G3: the S4 Rev (and a gear change) releases every stuck key but one stuck because digging is off while it still is — no
    // P3 for nothing; digging on (or the host) releases it
    static void DigOffRev()
    {
        var w = new W("llm"); w.Look.DigOn = false;
        var rec = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0, AreaRev = 1, AreaSource = "llm" }; w.Set.Put(rec);
        var off = new BasePlanSignal { Key = "slot:station1x1", Tries = 1, Stuck = true, StuckWhy = BasePlanSignal.DigOff, Said = true };
        var other = new BasePlanSignal { Key = "slot:station9x9", Tries = 2, Stuck = true, Said = true };
        rec.Signals.Add(off); rec.Signals.Add(other);
        w.B.Look(rec, w.Look, w.Now);                                                  // Rev 1 seen
        w.Look.AreaRev = 2;
        w.B.Look(rec, w.Look, w.Now + 1000);                                           // Rev 1→2, no dig job open: the release once
        bool areaKept = off.Stuck && !other.Stuck && w.Logged("stuck released (S4 Rev 1→2): slot:station9x9") && !w.Logged("stuck released (S4 Rev 1→2): slot:station1x1");
        var gear = AIBasePlanFlow.Unstick(rec, AIBasePlanFlow.ByGear);
        w.Look.DigOn = true;
        w.B.Look(rec, w.Look, w.Now + 2000);
        bool onFreed = !off.Stuck && w.Logged("stuck released (digging on): slot:station1x1");
        off.Stuck = true; off.StuckWhy = BasePlanSignal.DigOff;
        var host = AIBasePlanFlow.Unstick(rec, AIBasePlanFlow.ByHostAgain);
        Program.Check(areaKept && gear.Count == 0 && onFreed && host.Contains("slot:station1x1"),
            "BASEPLANFLOW dig off Rev (review-b8a G3): with digging off the S4 Rev and a gear change leave the dig-off stuck key (no P3 for nothing), another stuck key released; digging on releases it, the host always");
    }

    // 4.3 '캘 자연 벽 0칸': the answer's digs leave no tile and do not solve the signal → stuck at once, the notice with the reasons
    static void NoDig()
    {
        foreach (bool userOff in new[] { false, true })
        {
            var w = new W("llm");
            var a = w.In.Area;
            BasePlanMapTests.Fill(a, 12, -8, 20, 8, '.');                       // a cave east behind one wall row (x = 11, a ledger wall at (11,0)): on, the one layer keeps it all; off, a person's wall (the partition, the ledger)
            w.In.DigFacts.Ledger.Note(11, 0, "WallDirtBlock", "Gemini", 1, new[] { (0, 0) });
            w.Ask.FarmTotal = 999;
            w.B.Look(null, w.Look, w.Now); Done(w, Judge(w, Answer()));
            w.Pass(21 * 60_000);
            w.Rec.Farm = new BasePlanFarm { Total = 999 };
            w.B.Signals(w.Rec, w.Look, new[] { SignalNow.Farm(999, 80, true) }, w.Now, w.Unix);
            w.Pass(60_000);
            var called = w.B.Signals(w.Rec, w.Look, new[] { SignalNow.Farm(999, 80, true) }, w.Now, w.Unix);
            string dig = "[{\"for\":\"farm1\",\"rects\":[[11,-2,11,2]]" + (userOff ? ",\"user_walls\":false" : "") + "}]";
            var r = Done(w, Judge(w, Answer(digs: dig)));
            var s = r?.Signal("farm");
            var n = w.B.Notices.Find(x => x.Key == "farm");
            bool words = n != null && n.Text.StartsWith("[기지 설계] 밭을 넓힐 곳이 없어: 기지 둘레에 캐낼 수 있는 벽이 없어(") && !n.Text.Contains("사용자 벽·애매한 벽뿐")
                         && (userOff ? n.Text.Contains("(사람이 놓았을 수 있는 벽(남기기로 함) 5칸; 사람 벽은 남기기로 함(user_walls 끔))") : n.Text.Contains("(바깥과 맞닿은 한 겹 5칸)"));
            int ask = n == null ? -1 : n.Text.IndexOf("넓힐 쪽을 알려 주거나", StringComparison.Ordinal);
            bool noUpper = ask > 0 && !n.NoUpper.Contains("알려 주거나")
                           && n.NoUpper == n.Text.Substring(0, ask) + AIBaseAreaRecheck.TailNoUpper + " " + AIBasePlanFlow.NoUpperWiden;
            Program.Check(called.SequenceEqual(new[] { "farm" }) && s != null && s.Stuck && r.Digs.Count == 0 && words && noUpper,
                $"BASEPLANFLOW digs 0 (4.3, 사용자 결정 4) user_walls {(userOff ? "false" : "absent")}: the answer's digs keep no tile and the farm stays short → stuck at once, notice '{n?.Text}'");
        }
        Program.Check(AIBasePlanFlow.NoDigText("slot:station1x1", new BasePlanVerdict()).StartsWith("[기지 설계] 시설 1x1 자리를 더 낼 곳이 없어: ") && AIBasePlanFlow.NoDigText("farm", new BasePlanVerdict()).Contains("답이 캐낼 곳을 고르지 않음"),
            "BASEPLANFLOW digs 0: an answer with no digs at all says so; a slot key in its words");
    }

    // the widening notices with no upper LLM to take words: what cannot be done in words, then the walls opened by hand and the command;
    // the first farm and digging off say the same either way
    static void NoUpperWords()
    {
        string tail = AIBaseAreaRecheck.TailNoUpper + " " + AIBasePlanFlow.NoUpperWiden;
        var texts = new[]
        {
            (AIBasePlanFlow.StuckText("farm"), AIBasePlanFlow.StuckText("farm", false)),
            (AIBasePlanFlow.StuckText("slot:station1x1"), AIBasePlanFlow.StuckText("slot:station1x1", false)),
            (AIBasePlanFlow.NoDigText("farm", new BasePlanVerdict()), AIBasePlanFlow.NoDigText("farm", new BasePlanVerdict(), false)),
        };
        bool tails = texts.All(t => t.Item2.EndsWith(tail) && !t.Item2.Contains("알려 주거나") && !t.Item2.Contains("그쪽을") && !t.Item2.Contains(AIBaseAreaRecheck.TailNoUpperCommand)
                                    && t.Item1.Contains("알려 주거나") && t.Item1.Substring(0, t.Item1.IndexOf("넓힐 쪽을", StringComparison.Ordinal)) == t.Item2.Substring(0, t.Item2.Length - tail.Length));
        var off = new BasePlanVerdict { DigOff = true };
        bool same = AIBasePlanFlow.StuckText("farm:first", false) == AIBasePlanFlow.StuckText("farm:first")
                    && AIBasePlanFlow.NoDigText("farm:first", new BasePlanVerdict(), false) == AIBasePlanFlow.NoDigText("farm:first", new BasePlanVerdict())
                    && AIBasePlanFlow.NoDigText("farm:first", off, false) == AIBasePlanFlow.NoDigText("farm:first", off)
                    && AIBasePlanFlow.NoDigText("farm", off, false) == AIBasePlanFlow.NoDigText("farm", off);
        var words = texts.Select(t => t.Item2).Append(AIBasePlanFlow.NoUpperWiden).ToList();
        bool glyphs = words.All(s => !BaseAreaCoreTests.Missing.Any(s.Contains));
        Program.Check(tails && same && glyphs,
            $"BASEPLANFLOW no upper LLM: a widening notice's tail says no LLM takes words now, then the walls opened by hand and '/ai base 설계 다시' (no LLM needed); its head as with the upper LLM; the first farm and digging off the same either way; no letter the game font lacks — {texts[0].Item2}");
    }

    // 사용자 결정 1: only 'stop' — no setting file (baseplan-noslot.txt) is read anywhere; the two cases stop, nothing else does
    static void NoSlot()
    {
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var readers = new List<string>();
        foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            string s = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(f), @"//[^\n]*", "");
            if (s.Contains("baseplan-noslot") || s.Contains("NoJudgeSlot")) readers.Add(Path.GetFileName(f));
        }
        var hold = typeof(BasePlanBrain).GetMethod("Hold");
        var w = new W("llm");
        var rec = new BasePlanRecord(); rec.Signals.Add(new BasePlanSignal { Key = "slot:station1x1", Tries = 1 });
        var go = w.B.Hold(rec, w.Look, "slot:station1x1", "Furnace");
        rec.Signals[0].Stuck = true;
        var stuck = w.B.Hold(rec, w.Look, "slot:station1x1", "Furnace");
        Program.Check(readers.Count == 0 && hold.GetParameters().Length == 4 && !go.Stop && go.Why == "" && stuck.Stop && stuck.Why == "호스트가 풀기 전엔 Furnace 놓기 불가",
            "BASEPLANFLOW no slot (사용자 결정 1): no file or option chooses it (baseplan-noslot.txt is read nowhere, a value left in it changes nothing) — stuck → stop; claude down → stop (BASEPLANFLOW retries); else go on waiting for the widening — " + string.Join(", ", readers));
    }

    // review-b9 꼭 1 (H6) · 꼭 4: the S-slot written in the record (recorded only) — Stopped leaves its items out while claude is down,
    // not while it is up; a slot of the size again drops a recorded-only key (a stuck one stays); the first design is 'coming' only
    // while claude is not down (a failed job resting is not waited for)
    static void SlotNote()
    {
        var w = new W("llm");
        w.B.Look(null, w.Look, w.Now);
        var rec = new BasePlanRecord { BaseX = w.Look.X, BaseY = w.Look.Y };
        bool comingFirst = w.B.FirstComing("base");
        bool add = w.B.NoteSlot(rec, w.Look, "slot:station1x1", true, w.Unix);
        bool again = w.B.NoteSlot(rec, w.Look, "slot:station1x1", true, w.Unix);
        var sig = rec.Signal("slot:station1x1");
        bool upNone = w.B.Stopped(rec, w.Look).Count == 0;
        var s = ReadSend(w);
        if (s != null) { w.F.Replied(s, Err(429, "limit"), w.Now); w.Tick(); }
        bool down = w.B.JudgeDown("base") && w.B.Pending(AIBasePlanFlow.BasePlan, "base");
        bool comingDown = w.B.FirstComing("base");
        var stopped = w.B.Stopped(rec, w.Look);
        bool other = !w.B.NoteSlot(new BasePlanRecord { BaseX = 99, BaseY = 0 }, w.Look, "slot:chest1x1", true, w.Unix) && !w.B.NoteSlot(rec, w.Look, "farm", true, w.Unix);
        rec.Signals.Add(new BasePlanSignal { Key = "slot:chest1x1", Tries = 2, Stuck = true });
        bool keepStuck = !w.B.NoteSlot(rec, w.Look, "slot:chest1x1", false, w.Unix) && rec.Signal("slot:chest1x1") != null;
        bool drop = w.B.NoteSlot(rec, w.Look, "slot:station1x1", false, w.Unix) && rec.Signal("slot:station1x1") == null;
        Program.Check(comingFirst && add && !again && sig != null && sig.N == 1 && sig.Unix == w.Unix && !sig.Stuck && sig.Tries == 0 && upNone && down && !comingDown && stopped.SequenceEqual(new[] { "slot:station1x1" }) && other && keepStuck && drop,
            $"BASEPLANFLOW S-slot note (review-b9 꼭 1 H6 · 꼭 4): no slot of the size → the key in the record once (recorded only, no try); claude up → nothing stopped; claude down → Stopped {string.Join(",", stopped)} (can_do.place leaves the item out); another point's record or a non-slot key → nothing; a slot again → a recorded-only key dropped, a stuck one kept; the first design 'coming' while queued ({comingFirst}), not while its failed job rests with claude down ({comingDown})");
    }

    // review-b9-fix 확인 A · C (HEAD): before B13 (SlotP3 off, the game's default) an S-slot key the B9 hook recorded starts no P3 — not
    // the claude-down retry either, however long claude is down; a new design of the same point drops the recorded-only keys (its slots
    // are asked again) and keeps a key with a try
    static void SlotOnly()
    {
        // 기지 넓히기 W3 (B13): the game wires the S-slot count and turns SlotP3 on (AIBasePlan.Enter) — the key's P3 is tried again 60 min
        // after claude's last failure like any key stopped (before W3 this checked the opposite: no P3 at all while off)
        var x = new W("llm");
        x.B.SlotP3 = true;
        x.B.Look(null, x.Look, x.Now); Done(x, Judge(x, Answer()));
        bool noted = x.B.NoteSlot(x.Rec, x.Look, "slot:station1x1", true, x.Unix);
        x.Pass(2 * 60_000);
        x.B.Host(x.Rec, x.Look, x.Now);
        var xs = ReadSend(x);
        x.F.Replied(xs, Err(429, "limit"), x.Now); Done(x, x.Tick()); x.B.Look(x.Rec, x.Look, x.Now);
        x.F.Bump("base_plan", "base", "test");
        long failedAt = x.Now; int starts = 0, firstAt = -1;
        bool down = x.B.JudgeDown("base") && x.B.Stopped(x.Rec, x.Look).SequenceEqual(new[] { "slot:station1x1" });
        for (int m = 1; m <= 180; m++) { x.Now = failedAt + m * 60_000; if (x.B.Look(x.Rec, x.Look, x.Now) != null) { starts++; if (firstAt < 0) firstAt = m; } }
        Program.Check(x.B.SlotP3 && noted && down && starts >= 1 && firstAt == 1 && x.Logged("P3 slot:station1x1"),
            $"BASEPLANFLOW S-slot with SlotP3 on (기지 넓히기 W3, B13; review-b9-fix 확인 A flipped): a recorded S-slot key, claude down — its P3 tried again 1 min after the last failure (3판 2.1; first at {firstAt} min, {starts} start(s)); the item out of can_do.place meanwhile (Stopped)");
        var off = new W("llm");
        Program.Check(!off.B.SlotP3, "BASEPLANFLOW SlotP3: the Core default stays off — the game turns it on where it wires the count (AIBasePlan.Enter)");
        var w = new W("llm");
        w.B.Look(null, w.Look, w.Now); Done(w, Judge(w, Answer()));
        int gen = w.Rec.Gen;
        w.B.NoteSlot(w.Rec, w.Look, "slot:station1x1", true, w.Unix);
        w.Rec.Signals.Add(new BasePlanSignal { Key = "slot:chest1x1", N = 2, Tries = 1 });
        w.Pass(2 * 60_000);
        w.B.Host(w.Rec, w.Look, w.Now);
        var s = ReadSend(w);
        if (s != null) { w.Pass(5000); w.F.Replied(s, Ok(s, Answer()), w.Now); Done(w, w.Tick()); }
        bool fresh = s != null && w.Rec.Gen == gen && w.Rec.Signal("slot:station1x1") == null && w.Rec.Signal("slot:chest1x1")?.Tries == 1;
        // the mark survives the file (recorded, only when set): a restarted game still tells a recorded-only key from a released one
        var set = new AIBasePlanSet(); set.Put(new BasePlanRecord { BaseId = "base", Signals = { new BasePlanSignal { Key = "slot:station1x1", N = 1, Recorded = true }, new BasePlanSignal { Key = "slot:chest1x1", N = 3 } } });
        string text = set.Write();
        bool round = AIBasePlanSet.TryRead(text, out var back) == AIBasePlanSet.ReadResult.Ok && back.Find("base").Signal("slot:station1x1")?.Recorded == true && back.Find("base").Signal("slot:chest1x1")?.Recorded == false
                     && System.Text.RegularExpressions.Regex.Matches(text, "\"recorded\":true").Count == 1;
        Program.Check(fresh && round && AIBasePlanFlow.RecordedOnly(new BasePlanSignal { Key = "slot:x1x1", N = 1, Recorded = true }) && !AIBasePlanFlow.RecordedOnly(new BasePlanSignal { Key = "slot:x1x1", N = 1 }) && !AIBasePlanFlow.RecordedOnly(new BasePlanSignal { Key = "slot:x1x1", Recorded = true, Judged = true }) && !AIBasePlanFlow.RecordedOnly(new BasePlanSignal { Key = "farm", Recorded = true }),
            $"BASEPLANFLOW S-slot recorded only (review-b9-fix 확인 C): a new design of the same point drops the recorded-only key (its slots asked again) and keeps a key with a try (sent {s != null}, gen {w.Rec.Gen}/{gen}, kept {w.Rec.Signal("slot:station1x1") != null}); recorded only = a slot: key with no try, judgement, wait or stuck");
    }

    // review-b9-fix2 좋음 4 · 6 (HEAD): the S-slot count (B13) takes over a key the hook only recorded — its count from 1, the mark gone;
    // a key P3 judged is no longer recorded only either (a released stuck key is kept by a new design, not dropped as recorded only)
    static void RecordedP3()
    {
        var w = new W("llm");
        w.B.SlotP3 = true;
        w.B.Look(null, w.Look, w.Now); Done(w, Judge(w, Answer()));
        w.B.NoteSlot(w.Rec, w.Look, "slot:station1x1", true, w.Unix);
        w.Pass(2 * 60_000);
        w.B.Signals(w.Rec, w.Look, new[] { SignalNow.Slot("Workbench", 1, 1, true) }, w.Now, w.Unix);
        var sg = w.Rec.Signal("slot:station1x1");
        bool counted = sg != null && !sg.Recorded && sg.N == 1;
        var j = new W("llm");
        j.B.Look(null, j.Look, j.Now); Done(j, Judge(j, Answer()));
        j.B.NoteSlot(j.Rec, j.Look, "slot:chest1x1", true, j.Unix);
        j.B.Judged(j.Rec, "slot:chest1x1", new BasePlanVerdict { SignalSolved = false }, null);   // no dig tile, not solved: stuck at once
        var js = j.Rec.Signal("slot:chest1x1");
        bool judged = js != null && !js.Recorded && js.Stuck;
        if (js != null) { js.Stuck = false; js.Tries = 0; js.Judged = false; js.Wait = ""; }     // as Unstick leaves a released key
        bool keptAfter = js != null && !AIBasePlanFlow.RecordedOnly(js);
        Program.Check(counted && judged && keptAfter,
            $"BASEPLANFLOW S-slot recorded mark (review-b9-fix2 좋음 4 · 6): the S-slot count takes over a recorded key (n {sg?.N}, mark {sg?.Recorded}); a key P3 judged loses the mark (stuck {js?.Stuck}), so released later it is not 'recorded only' (a new design keeps it)");
    }

    static void HourCap()
    {
        var w = new W("llm");
        for (int i = 0; i < AIBasePlanFlow.HourJudges; i++)
        {
            w.B.Host(w.Rec, w.Look, w.Now, test: true, member: "claude");
            var s = ReadSend(w);
            if (s != null) { w.Pass(1000); w.F.Replied(s, Ok(s, Answer()), w.Now); Done(w, w.Tick()); }
            w.Pass(1000);
        }
        var rec = w.Rec;
        w.Pass(61_000);
        var autoSlot = w.B.Signals(rec, w.Look, new[] { SignalNow.Slot("Workbench", 1, 1, true) }, w.Now, w.Unix);
        var host = w.B.Host(rec, w.Look, w.Now);
        var hostSend = ReadSend(w);
        if (hostSend != null) { w.Pass(1000); w.F.Replied(hostSend, Ok(hostSend, Answer()), w.Now); Done(w, w.Tick()); }
        var test = w.B.Host(w.Rec, w.Look, w.Now, test: true, member: "claude");
        Program.Check(w.F.SendsInHour("base_plan", w.Now) == AIBasePlanFlow.HourJudges + 1 && autoSlot.Count == 0
                      && w.Logged($"base_plan {AIBasePlanFlow.HourJudges} sends this hour")
                      && host == JudgeTrig.Queued && hostSend != null && test == JudgeTrig.Queued,
            $"BASEPLANFLOW cap: base_plan {AIBasePlanFlow.HourJudges} sends/h caps auto/S-slot, while host manual and test commands bypass the cap");
        w.Pass(60 * 60_000);
        w.F.Bump("base_plan", "base", "next");
        var afterHour = w.B.Signals(w.Rec, w.Look, new[] { SignalNow.Slot("Workbench", 1, 1, true) }, w.Now, w.Unix);
        Program.Check(afterHour.Count == 1, "BASEPLANFLOW cap: an hour later non-host S-slot runs again");
    }

    static void NoSlotStatusTest()
    {
        // 1. NotRequested (no job, not capped) -> Requested (pending non-capped job)
        var w = new W("llm");
        var st0 = w.B.NoSlotStatus("base", w.Now, out int w0);
        w.B.Look(null, w.Look, w.Now);
        var st1 = w.B.NoSlotStatus("base", w.Now, out int w1);
        Program.Check(st0 == PlanNoSlotState.NotRequested && w0 == 0 && st1 == PlanNoSlotState.Requested && w1 == 0,
            $"BASEPLANFLOW NoSlotStatus: idle={st0}({w0}m) pending={st1}({w1}m)");

        // 2. InFlight on 50th send -> Requested; after completion at 50/50 -> Capped; host BypassCap job -> Requested
        var sFirst = ReadSend(w);
        if (sFirst != null) { w.Pass(1000); w.F.Replied(sFirst, Ok(sFirst, Answer()), w.Now); Done(w, w.Tick()); }
        for (int i = 1; i < AIBasePlanFlow.HourJudges - 1; i++)
        {
            w.B.Host(w.Rec, w.Look, w.Now, test: true, member: "claude");
            var s = ReadSend(w);
            if (s != null) { w.Pass(1000); w.F.Replied(s, Ok(s, Answer()), w.Now); Done(w, w.Tick()); }
            w.Pass(1000);
        }
        w.Pass(61_000);
        w.B.Signals(w.Rec, w.Look, new[] { SignalNow.Slot("Workbench", 1, 1, true) }, w.Now, w.Unix);
        var s50 = ReadSend(w);   // 50th send, currently InFlight
        var stInFlight = w.B.NoSlotStatus("base", w.Now, out int wInFlight);
        if (s50 != null) { w.Pass(1000); w.F.Replied(s50, Ok(s50, Answer()), w.Now); Done(w, w.Tick()); }
        var stCap = w.B.NoSlotStatus("base", w.Now, out int wCap);
        w.Pass(61_000);
        w.B.Host(w.Rec, w.Look, w.Now);   // BypassCap job queued under 50/50
        var stHost = w.B.NoSlotStatus("base", w.Now, out int wHost);
        Program.Check(s50 != null && stInFlight == PlanNoSlotState.Requested && wInFlight == 0
                      && stCap == PlanNoSlotState.Capped && wCap >= 1 && wCap <= 60
                      && stHost == PlanNoSlotState.Requested && wHost == 0,
            $"BASEPLANFLOW NoSlotStatus cap: inflight={stInFlight} cap={stCap}({wCap}m) hostBypass={stHost}");

        // 3. Global HourCalls cap (from base_area calls, 0 base_plan sends) -> Capped
        AreaInput SmallArea(int bx = 0, int by = 0, int r = 20)
        {
            var a = AreaInput.Blank("w", bx, by, r);
            for (int x = bx - 3; x <= bx + 3; x++) for (int y = by - 3; y <= by + 3; y++) a.Set(x, y, '.');
            var o = new AreaObject { id = "Chest", kind = "chest" }; o.tiles.Add((bx + 2, by + 2)); a.objects.Add(o); a.Set(bx + 2, by + 2, 'O');
            return a;
        }
        var g = new W("llm");
        var area = FindArea(g);
        var aIn = SmallArea(); var aMap = AIBaseAreaMap.Build(aIn);
        for (int i = 0; i < JudgeFlow.HourCalls; i++)
        {
            g.F.Trigger(area, "base", 0, 0, JudgeWhy.Test, g.Now);
            var d = g.Until(30_000);
            if (d.Act == JudgeAct.Read) { g.F.MapRead(d.Job, AIBaseAreaFlow.MapOf(aIn, aMap), g.Now); d = g.Tick(); }
            if (d.Act == JudgeAct.Send) { g.F.Replied(d.Send, Ok(d.Send, "{\"base\":[\"" + aMap.Base.id + "\"],\"why\":\"방\"}", kind: "base_area"), g.Now); g.Tick(); }
            g.Pass(1000);
        }
        var stGlobal = g.B.NoSlotStatus("base", g.Now, out int wGlobal);
        Program.Check(g.F.SendsInHour("base_plan", g.Now) == 0 && g.F.CallsInHour(g.Now) == JudgeFlow.HourCalls
                      && stGlobal == PlanNoSlotState.Capped && wGlobal >= 1 && wGlobal <= 60,
            $"BASEPLANFLOW NoSlotStatus global cap: status={stGlobal}({wGlobal}m)");

        // 4. FirstFarmHost wakes an existing FirstFarmKey base_plan job resting under cap
        var f = new W("llm");
        var starter = new BasePlanRecord { BaseId = "base", Source = "code" };
        starter.Zones.Add(new BasePlanZone { Id = "craft", Kind = "craft", Rects = { (-9, 2, -2, 7) } });
        f.Set.Put(starter); f.In.Previous = starter; f.In.ForMainBase = true;
        var fArea = FindArea(f);
        var fIn = SmallArea(); var fMap = AIBaseAreaMap.Build(fIn);
        for (int i = 0; i < JudgeFlow.HourCalls; i++)
        {
            f.F.Trigger(fArea, "base", 0, 0, JudgeWhy.Test, f.Now);
            var d = f.Until(30_000);
            if (d.Act == JudgeAct.Read) { f.F.MapRead(d.Job, AIBaseAreaFlow.MapOf(fIn, fMap), f.Now); d = f.Tick(); }
            if (d.Act == JudgeAct.Send) { f.F.Replied(d.Send, Ok(d.Send, "{\"base\":[\"" + fMap.Base.id + "\"],\"why\":\"방\"}", kind: "base_area"), f.Now); f.Tick(); }
            f.Pass(1000);
        }
        var autoFirst = f.B.FarmLook(starter, f.Look, new FarmSeen { WantsField = true }, f.Now);
        var fRead = f.Until(30_000);
        if (fRead.Act == JudgeAct.Read) { f.In.Signal = f.B.SignalOf("base"); f.F.MapRead(fRead.Job, AIBasePlanFlow.MapOf(f.In, f.Look, f.Ask), f.Now); }
        var cappedTick = f.Tick();   // capped at global 50/h
        f.Pass(61_000);
        var wake = f.B.FirstFarmHost(starter, f.Look, f.Now, f.Unix);
        var wokenSend = f.Tick();
        Program.Check(autoFirst == JudgeTrig.Queued && cappedTick.Act == JudgeAct.None && wake == JudgeTrig.Merged
                      && wokenSend.Act == JudgeAct.Send && wokenSend.Job.BypassCap && f.B.SignalOf("base") == SignalNow.FirstFarmKey,
            $"BASEPLANFLOW FirstFarmHost wake: auto={autoFirst} capped={cappedTick.Act} wake={wake} send={wokenSend.Act} bypass={wokenSend.Job?.BypassCap}");
    }

    static void ApplyDig()
    {
        var w = new W("llm");
        w.In.DigFacts.Ledger.Note(11, 0, "WallDirtBlock", "Gemini", 1, new[] { (0, 0) });
        w.B.Look(null, w.Look, w.Now);
        // 3판 T8: the dug tiles in the craft zone's rects
        var r = Done(w, Judge(w, Answer(craft: "[[-9,2,-2,7],[11,-2,12,2]]", digs: "[{\"for\":\"craft\",\"rects\":[[11,-2,12,0]],\"user_walls\":false},{\"for\":\"craft\",\"rects\":[[11,1,12,2]]}]")));
        var d = r?.Digs.SingleOrDefault();
        Program.Check(d != null && d.Id == "d1" && d.For == "craft" && d.State == BasePlanDig.Planned && d.Gen == r.Gen && d.Todo.Sum(t => t.x1 - t.x0 + 1) == 9
                      && d.KeepUserWalls.Sum(t => t.x1 - t.x0 + 1) == 5 && !d.Todo.Exists(t => t.y == 0 && t.x0 <= 11 && t.x1 >= 11),
            "BASEPLANFLOW apply: the answer's dig tiles → one planned job (one widen judgement, one job: todo runs, its zone, the gen) with keep_user_walls = the dug tiles of the item that said user_walls false; that item's ledger wall not in todo");
        r.Farm = new BasePlanFarm { Total = 7 }; r.Signals.Add(new BasePlanSignal { Key = "farm" }); d.State = BasePlanDig.Done;
        w.Pass(21 * 60_000);
        w.B.Host(r, w.Look, w.Now);
        var r2 = Done(w, Judge(w, Answer(digs: EastDig)));
        Program.Check(r2 != null && r2.Digs.Count == 2 && r2.Digs[1].Id == "d2" && r2.Farm?.Total == 7 && r2.Signal("farm") != null && r2.Gen == r.Gen,
            "BASEPLANFLOW apply: a new design of the same point keeps the dig jobs (the next id d2), the farm plan and the signals; the gen stays");
    }

    static void FarmReader()
    {
        var w = new W("llm");
        w.Set.Put(new BasePlanRecord { BaseX = 0, BaseY = 0 });
        w.B.Farm(w.Look, JudgeWhy.First, w.Now, "F1 test");
        var d = Judge(w, "말만 있음", "{\"crops\":[{\"seed\":\"HeartBerrySeed\",\"tiles\":20,\"why\":\"체력\"},{\"seed\":\"CarrockSeed\",\"tiles\":10,\"why\":\"방어\"}],\"keep_seeds\":[],\"why\":\"t\"}");
        var r = w.B.Done(w.Set, d, w.Look, w.Unix);
        Program.Check(d.Act == JudgeAct.Accept && w.Logged("next=AskAgain") && r?.Farm?.Total == 30 && r.Farm.Crops.Count == 2 && r.Farm.By == "claude" && r.Farm.InputHash == AIFarmPlanRules.InputHash(Farm()),
            "BASEPLANFLOW farm_plan: the same runner — a bad answer asked again once, then the crops written to the farm plan (by claude, the facts' hash)");
        var w2 = new W("llm");
        w2.B.Farm(w2.Look, JudgeWhy.First, w2.Now, "F1 test");
        var d2 = Judge(w2, "{}", "{}");
        Program.Check(d2.Act == JudgeAct.StandIn && d2.Final && w2.B.Done(w2.Set, d2, w2.Look, w2.Unix) == null, "BASEPLANFLOW farm_plan: two bad answers → the stand-in (the plan before kept), nothing written");
    }

    // P2: only base_plan · farm_plan's generation goes up (S4's own Moved trigger bumps base_area); open dig jobs stop (moved);
    // the next P1 takes the host gap once
    static void MovedOnly()
    {
        var w = new W("llm");
        var area = FindArea(w);
        w.F.Trigger(area, "base", 0, 0, JudgeWhy.First, w.Now);
        var rec = new BasePlanRecord { BaseX = 0, BaseY = 0 };
        rec.Digs.Add(new BasePlanDig { Id = "d1", State = BasePlanDig.Doing }); rec.Digs.Add(new BasePlanDig { Id = "d2", State = BasePlanDig.Done });
        w.Set.Put(rec);
        w.B.Moved(rec, "base", w.Unix);
        Program.Check(w.F.Jobs.Count == 1 && w.F.Jobs[0].Kind == area && rec.Digs[0].State == BasePlanDig.Stopped && rec.Digs[0].StopWhy == BasePlanDig.Moved && rec.Digs[1].State == BasePlanDig.Done,
            "BASEPLANFLOW P2: the base moved — base_area's job left alone, the open dig job stopped (moved: no try), a done one as it was");
        w.Look.X = 30; w.Look.Y = 5;
        var p2 = w.B.Look(rec, w.Look, w.Now);
        Program.Check(p2 == JudgeTrig.Queued && w.F.Jobs.Any(j => j.Kind == AIBasePlanFlow.BasePlan && j.Why == JudgeWhy.HostAgain && j.X == 30) && w.Logged("P2 설계의 기지 지점 (0,0)이 지금 (30,5)와 다름"),
            "BASEPLANFLOW P2: the next look designs the new point at once (the host gap, not the old point's 20 min auto gap)");
    }

    // B7 검수 꼭 5: the base moved, S4 has no record of the new point yet — the old record's signals call no P3 there, its stuck slot key
    // stops nothing there; once the new range is ready P1 (P2's host gap) designs it
    static void MovedSignals()
    {
        var w = new W("llm");
        w.B.Look(null, w.Look, w.Now); Done(w, Judge(w, Answer()));
        var rec = w.Rec;
        rec.Signals.Add(new BasePlanSignal { Key = "slot:chest1x1", Tries = 2, Stuck = true });
        w.Pass(21 * 60_000);
        w.B.Moved(rec, "base", w.Unix);
        w.Look.X = 30; w.Look.Y = 5; w.Look.AreaSource = null;              // S4 has no record of the new point yet
        var p1 = w.B.Look(rec, w.Look, w.Now);
        var c = w.B.Signals(rec, w.Look, new[] { SignalNow.Slot("Workbench", 1, 1, true) }, w.Now, w.Unix);
        var stop = w.B.Hold(rec, w.Look, "slot:chest1x1", "WoodenChest");
        var stopped = w.B.Stopped(rec, w.Look);
        Program.Check(p1 == null && c.Count == 0 && !w.B.Pending(AIBasePlanFlow.BasePlan, "base") && !stop.Stop && stopped.Count == 0 && rec.Signal("slot:station1x1") == null,
            $"BASEPLANFLOW moved (꼭 5): at the new point before its range — P1 waits ({p1}), the old record's S-slot calls no P3 ({c.Count}), its stuck chest key stops nothing (Hold.Stop {stop.Stop}, Stopped {stopped.Count})");
        w.Look.AreaSource = "llm"; w.Look.AreaRev = 2;
        var p2 = w.B.Look(rec, w.Look, w.Now + 1000);
        Program.Check(p2 == JudgeTrig.Queued && w.F.Jobs.Any(j => j.Kind == AIBasePlanFlow.BasePlan && j.Why == JudgeWhy.HostAgain && j.X == 30) && w.Logged("P2 설계의 기지 지점 (0,0)이 지금 (30,5)와 다름"),
            "BASEPLANFLOW moved (꼭 5): the new range ready → P1 of the new point with P2's host gap (kept for it)");
        var back = new BasePlanLook { On = true, BaseId = "base", X = 0, Y = 0, AreaOn = true, AreaSource = "llm", AreaRev = 2 };
        Program.Check(w.B.Hold(rec, back, "slot:chest1x1", "WoodenChest").Stop, "BASEPLANFLOW moved (꼭 5): on its own point the record's stuck key still stops placing");
    }

    // 기지 설계 B8a: the brain's shapes are used by one game file, the game state AIBasePlan.cs (S4's AIBaseArea.cs hands it the JudgeDo)
    // H1 (목표 9): the judge members — the world's members on (AIBaseAreaFlow.WorldMembers) in their order, passing on; a failed
    // call names the member asked then and its reply's code; the members read again when they start over; none on: not sent
    static void Members()
    {
        var on = new List<(string, string)> { ("gpt", "ChatGPT"), ("gemini", "Gemini") };
        WithMembers(on, () =>
        {
            var w = new W("llm");
            w.B.Look(null, w.Look, w.Now);
            var s1 = ReadSend(w);
            if (s1 != null) w.F.Replied(s1, Err(503, "login"), w.Now);
            var t = w.Tick();
            var s2 = t.Act == JudgeAct.Send ? t.Send : null;
            if (s2 != null) w.F.Replied(s2, Err(503, "login"), w.Now);
            var sd = w.Tick();
            Done(w, sd);
            var job = w.F.Jobs.FirstOrDefault(j => j.Kind == AIBasePlanFlow.BasePlan);
            var note = w.B.Notices.FirstOrDefault(n => n.Key == "judgefail:login");
            bool rested = job != null && job.State == JudgeState.Resting && job.Member == 0;
            on.Add(("grok", "Grok"));                                          // turned on while the failed call rests: read when the members start over
            var again = NextAct(w);
            Program.Check(s1?.Member == "gpt" && s2?.Member == "gemini" && sd.Act == JudgeAct.StandIn && !sd.Final && sd.MemberName == "Gemini" && sd.Reply?.Error == "login"
                          && rested && again.Act == JudgeAct.Send && again.Send.Member == "gpt" && job.Live.Count == 3 && job.Members[2] == "grok"
                          && note != null && note.Text == "Gemini 로그인이 필요해서 기지 설계를 못 하고 있어요.",
                $"BASEPLANFLOW members (H1 ⑤-2): gpt · gemini on — gpt 503 login → gemini; gemini too → a failed call, retried from the first member ({again.Act} {again.Send?.Member}) with the members read again (now {job?.Live.Count}); the notice names gemini ({note?.Text})");
        });
        WithMembers(new List<(string, string)> { ("gpt", "ChatGPT"), ("gemini", "Gemini") }, () =>
        {
            var w = new W("llm");
            w.B.Look(null, w.Look, w.Now);
            var s1 = ReadSend(w);
            if (s1 != null) w.F.Replied(s1, Err(429, "limit"), w.Now);
            var t = w.Tick();
            var s2 = t.Act == JudgeAct.Send ? t.Send : null;
            if (s2 != null) w.F.Replied(s2, Err(0, "timeout"), w.Now);
            var sd = w.Tick();
            Done(w, sd);
            Program.Check(s2?.Member == "gemini" && sd.MemberName == "Gemini" && AIBasePlanFlow.FailReason(sd).code == "timeout"
                          && w.B.Notices.Exists(n => n.Key == "judgefail:timeout") && !w.B.Notices.Exists(n => n.Key == "judgefail:limit"),
                "BASEPLANFLOW members (H1 ⑤-7): gpt 429 → gemini, gemini no connection → the failure is gemini's timeout (gpt's limit not carried over)");
        });
        WithMembers(new List<(string, string)>(), () =>
        {
            var w = new W("llm");
            w.B.Look(null, w.Look, w.Now);
            var d = w.Until(30_000);
            if (d.Act == JudgeAct.Read) { w.F.MapRead(d.Job, AIBasePlanFlow.MapOf(w.In, w.Look, w.Ask), w.Now); d = w.Tick(); }
            Done(w, d);
            var note = w.B.Notices.FirstOrDefault(n => n.Key == "judgefail:nomember");
            var hold = w.B.Hold(w.Rec ?? new BasePlanRecord(), w.Look, "slot:station1x1", "Workbench");
            Program.Check(d.Act == JudgeAct.StandIn && d.Code == "nomember" && w.F.InFlight == null && !w.Logged("send #") && AIBasePlanFlow.FailReason(d).code == "nomember"
                          && note != null && !note.Text.Contains("()") && hold.Why == "기지 설계 판단(멤버) 기다림 — Workbench 놓기 멈춤",
                $"BASEPLANFLOW members (H1 ⑤-3): no member on — nothing sent, the failure coded nomember, no empty name in the words ({note?.Text} / {hold.Why})");
        });
        WithMembers(new List<(string, string)>(), () =>
        {
            var w = new W("llm");
            var test = w.B.Host(null, w.Look, w.Now, test: true, member: "gpt");
            var s = ReadSend(w);
            Program.Check(test == JudgeTrig.Queued && s?.Member == "gpt" && s.Job.MemberName("gpt") == "gpt",
                "BASEPLANFLOW members (H1 ⑤-4): the test command's member is asked with no member on (no 0-member check), its name the id when not on");
            var made = new JudgeJob { Kind = AIBasePlanFlow.BasePlan };
            Program.Check(made.Members.Count == 0 && AIBasePlanFlow.MemberOf(made) == "" && made.MemberName("") == "멤버",
                "BASEPLANFLOW members (H1 ⑤-5): a job made by hand with members wired — Live empty, no NRE, the record's by \"\"");
        });
        // the members read again at every send: turned off while a failed call rested — not sent (nomember); swapped for another — that
        // one is asked; turned off between passing on and the send — the next one on
        JudgeDo NextAct(W w)
        {
            var d = w.Until(2 * 60 * 60_000, 5_000);
            if (d.Act == JudgeAct.Read) { w.F.MapRead(d.Job, AIBasePlanFlow.MapOf(w.In, w.Look, w.Ask), w.Now); d = w.Tick(); }
            return d;
        }
        var offR = new List<(string, string)> { ("gpt", "ChatGPT") };
        WithMembers(offR, () =>
        {
            var w = new W("llm");
            w.B.Look(null, w.Look, w.Now);
            var s1 = ReadSend(w);
            if (s1 != null) w.F.Replied(s1, Err(0, "timeout"), w.Now);
            var stand = w.Tick();
            offR.Clear();
            var d2 = NextAct(w);
            Program.Check(s1?.Member == "gpt" && stand.Act == JudgeAct.StandIn && d2.Act == JudgeAct.StandIn && d2.Code == "nomember" && w.F.InFlight == null,
                $"BASEPLANFLOW members: every member turned off while the failed call rested — the retry sends nothing, coded nomember ({d2.Act}/{d2.Code})");
        });
        var swapR = new List<(string, string)> { ("gpt", "ChatGPT") };
        WithMembers(swapR, () =>
        {
            var w = new W("llm");
            w.B.Look(null, w.Look, w.Now);
            var s1 = ReadSend(w);
            if (s1 != null) w.F.Replied(s1, Err(0, "timeout"), w.Now);
            w.Tick();
            swapR[0] = ("gemini", "Gemini");
            var d2 = NextAct(w);
            Program.Check(s1?.Member == "gpt" && d2.Act == JudgeAct.Send && d2.Send.Member == "gemini",
                $"BASEPLANFLOW members: gpt turned off and gemini on while the failed call rested — the retry asks gemini ({d2.Act} {d2.Send?.Member})");
        });
        var passR = new List<(string, string)> { ("gpt", "ChatGPT"), ("gemini", "Gemini"), ("grok", "Grok") };
        WithMembers(passR, () =>
        {
            var w = new W("llm");
            w.B.Look(null, w.Look, w.Now);
            var s1 = ReadSend(w);
            if (s1 != null) w.F.Replied(s1, Err(503, "login"), w.Now);
            passR.RemoveAt(1);   // gemini turned off before the pass-on is sent
            var t = w.Tick();
            Program.Check(s1?.Member == "gpt" && t.Act == JudgeAct.Send && t.Send.Member == "grok",
                $"BASEPLANFLOW members: passing on after gpt with gemini turned off meanwhile — grok is asked ({t.Act} {t.Send?.Member})");
        });
        var plain = new JudgeJob { Kind = AIBasePlanFlow.BasePlan };
        string area = Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBaseArea.cs"));
        string mod = Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIPlayerSpikeMod.cs"));
        Program.Check(AIBaseAreaFlow.WorldMembers == null && AIBasePlanFlow.MemberOf(plain) == "claude" && plain.MemberName("claude") == "claude"
                      && area.Contains("d.Job.Members.Count > 0 ? d.Job.Members[mi] : \"\"")
                      && mod.Contains("AIBaseAreaFlow.WorldMembers = () => { var on = AIWorldSettings.Members(AIPlayerSpikeMod.WorldId);") && mod.Contains("foreach (var a in AIAgent.All) if (on.Contains(a.Id)) l.Add((a.Id, a.Name));")
                      && mod.Contains("AIBaseAreaFlow.WorldMembers = null;"),
            "BASEPLANFLOW members (H1 ⑤-5): no members wired — the kind's (claude first); the base_area record's by is \"\" with no member; the game wires this world's members on in the table order and clears them");
    }

    static void ResolvedSlotSignalsTest()
    {
        var rec = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0 };
        rec.Signals.Add(new BasePlanSignal { Key = "slot:station1x1", N = 41 });
        rec.Signals.Add(new BasePlanSignal { Key = "slot:chest1x1", N = 5 });
        rec.Signals.Add(new BasePlanSignal { Key = SignalNow.FarmKey, N = 3 });
        // No free slots yet -> nothing resolved
        Program.Check(AIBasePlanFlow.ResolvedSlotSignals(rec).Count == 0,
            "BASEPLANFLOW ResolvedSlotSignals: no free slots keeps slot:* signals");
        // Free station slot on open dig tile -> still digging, not resolved
        var dig = new BasePlanDig { Id = "d1", For = "craft", State = BasePlanDig.Planned };
        dig.Todo.Add((-4, -4, -4));
        rec.Digs.Add(dig);
        rec.Slots.Add(new BasePlanSlot { Id = "s13", Item = "TinWorkbench", X = -4, Y = -4, W = 1, H = 1, State = BasePlanSlot.Free });
        Program.Check(AIBasePlanFlow.ResolvedSlotSignals(rec).Count == 0,
            "BASEPLANFLOW ResolvedSlotSignals: free slot still on open dig tile does not resolve signal");
        // Dig finishes -> usable free slot resolves slot:station1x1 (while slot:chest1x1 and farm stay untouched)
        dig.State = BasePlanDig.Done;
        var res = AIBasePlanFlow.ResolvedSlotSignals(rec);
        var skipped = AIBasePlanFlow.ResolvedSlotSignals(rec, new HashSet<string> { "slot:station1x1" });
        // Signal waiting on a matching open dig job is not pruned while dig is open; unrelated open farm dig does not block pruning
        var openDig = new BasePlanDig { Id = "d2", For = "craft", State = BasePlanDig.Doing };
        openDig.Todo.Add((0, 9, 9));
        var farmDig = new BasePlanDig { Id = "d3", For = "farm", State = BasePlanDig.Doing };
        farmDig.Todo.Add((0, 8, 8));
        rec.Digs.Add(openDig); rec.Digs.Add(farmDig);
        rec.Signal("slot:station1x1").Wait = "d2";
        var waitingOpen = AIBasePlanFlow.ResolvedSlotSignals(rec);
        rec.Signal("slot:station1x1").Wait = "d3";
        var unrelatedOpen = AIBasePlanFlow.ResolvedSlotSignals(rec);
        Program.Check(res.Count == 1 && res[0].Key == "slot:station1x1" && !res[0].Stands && skipped.Count == 0 && waitingOpen.Count == 0 && unrelatedOpen.Count == 1,
            "BASEPLANFLOW ResolvedSlotSignals: free non-digging slot emits Stands=false; active skipKeys and matching open dig wait are preserved, unrelated farm dig does not block");
    }

    static void PlanPrefRedesign()
    {
        // 1. PlanPrefBase / PlanPrefFarm use host: false (BypassCap false, no Unstick, respects HourJudges)
        var w = new W("llm");
        var rec = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0 };
        rec.Signals.Add(new BasePlanSignal { Key = "slot:station2x2", Tries = 2, Stuck = true });
        w.Set.Put(rec);
        var trBase = w.B.PlanPrefBase(w.Look, w.Now, reread: true);
        var baseJob = w.F.Jobs.FirstOrDefault(j => j.Kind == AIBasePlanFlow.BasePlan);
        Program.Check(trBase == JudgeTrig.Queued && baseJob != null && !baseJob.BypassCap && baseJob.Why == JudgeWhy.HostAgain
            && rec.Signal("slot:station2x2").Stuck,
            "BASEPLANFLOW PlanPrefBase: uses host:false (no BypassCap, does not unstick stuck signals)");

        // 2. Ready 1-turn job + reread:true resets Map=null, State=Waiting so fresh prefs are re-read
        var dRead = w.Until(30_000);
        w.In.HostNotes.Add("기존 선호");
        w.F.MapRead(dRead.Job, AIBasePlanFlow.MapOf(w.In, w.Look, w.Ask), w.Now);
        string oldHash = dRead.Job.MapHash;
        bool wasReady = dRead.Job.State == JudgeState.Ready;
        w.In.HostNotes[0] = "새 선호";
        var trReread = w.B.PlanPrefBase(w.Look, w.Now, reread: true);
        bool resetToWait = dRead.Job.State == JudgeState.Waiting && dRead.Job.Map == null && dRead.Job.LastLook == -1 && dRead.Job.WaitSince == -1;
        var dRead2 = w.Until(30_000);
        w.F.MapRead(dRead2.Job, AIBasePlanFlow.MapOf(w.In, w.Look, w.Ask), w.Now);
        Program.Check(wasReady && trReread == JudgeTrig.Merged && resetToWait && dRead2.Act == JudgeAct.Read
            && dRead2.Job == dRead.Job && dRead2.Job.State == JudgeState.Ready && dRead2.Job.MapHash != oldHash,
            "BASEPLANFLOW PlanPrefBase reread: 1-turn Ready job resets to Waiting and re-reads with updated prefs");

        // 3. Review (turn 2) or Asked > 0 + reread:true keeps current map/state and schedules More with MoreWhy set before More=true
        dRead2.Job.Review = true;
        var trReview = w.B.PlanPrefBase(w.Look, w.Now, reread: true);
        Program.Check(trReview == JudgeTrig.Merged && dRead2.Job.State == JudgeState.Ready && dRead2.Job.Map != null
            && dRead2.Job.More && dRead2.Job.MoreWhy == JudgeWhy.HostAgain && !dRead2.Job.MoreBypassCap,
            "BASEPLANFLOW PlanPrefBase reread: Review job preserves turn 2 and schedules More with MoreWhy=HostAgain");

        var wAsk = new W("llm");
        wAsk.B.PlanPrefFarm(wAsk.Look, wAsk.Now, reread: false);
        var fRead = wAsk.Until(30_000);
        wAsk.F.MapRead(fRead.Job, AIBasePlanFlow.MapOf(Farm()), wAsk.Now);
        fRead.Job.Asked = 1;
        var trFarmAsked = wAsk.B.PlanPrefFarm(wAsk.Look, wAsk.Now, reread: true);
        Program.Check(trFarmAsked == JudgeTrig.Merged && fRead.Job.State == JudgeState.Ready && fRead.Job.Map != null
            && fRead.Job.More && fRead.Job.MoreWhy == JudgeWhy.HostAgain && !fRead.Job.BypassCap && !fRead.Job.MoreBypassCap,
            "BASEPLANFLOW PlanPrefFarm reread: Asked>0 Ready job preserves retry and schedules More with host:false");

        // 4. PlanPrefBase respects HourJudges cap (host:false)
        var wCap = new W("llm");
        for (int i = 0; i < AIBasePlanFlow.HourJudges; i++)
        {
            wCap.B.Host(wCap.Rec, wCap.Look, wCap.Now, test: true, member: "claude");
            var s = ReadSend(wCap);
            if (s != null) { wCap.Pass(1000); wCap.F.Replied(s, Ok(s, Answer()), wCap.Now); Done(wCap, wCap.Tick()); }
            wCap.Pass(1000);
        }
        wCap.Pass(61_000);
        var trLimited = wCap.B.PlanPrefBase(wCap.Look, wCap.Now, reread: false);
        Program.Check(trLimited == JudgeTrig.Limited,
            $"BASEPLANFLOW PlanPrefBase cap: limited at {AIBasePlanFlow.HourJudges} sends/hour (got {trLimited})");

        // 5. Reading async race: stale ReadSeq result dropped when reread starts a newer read; auto Why promoted on 1-turn reread
        var wRace = new W("llm");
        wRace.In.HostNotes.Add("옛 선호");
        wRace.F.Trigger(AIBasePlanFlow.BasePlan, "base", 0, 0, JudgeWhy.Changed, wRace.Now);
        var r1 = wRace.Until(30_000);
        int seq1 = r1.Job.ReadSeq;
        var staleMap = AIBasePlanFlow.MapOf(wRace.In, wRace.Look, wRace.Ask);
        wRace.In.HostNotes[0] = "새 선호";
        var trPromoted = wRace.B.PlanPrefBase(wRace.Look, wRace.Now, reread: true);
        bool promotedWhy = r1.Job.Why == JudgeWhy.HostAgain && r1.Job.State == JudgeState.Waiting && r1.Job.ReadSeq > seq1;
        var r2 = wRace.Until(30_000);
        int seq2 = r2.Job.ReadSeq;
        // Stale async result from read #1 arrives while read #2 is Reading -> must be dropped
        wRace.F.MapRead(r1.Job, staleMap, wRace.Now, seq1);
        bool stayedReading = r2.Job.State == JudgeState.Reading && r2.Job.Map == null;
        var freshMap = AIBasePlanFlow.MapOf(wRace.In, wRace.Look, wRace.Ask);
        wRace.F.MapRead(r2.Job, freshMap, wRace.Now, seq2);
        Program.Check(r1.Act == JudgeAct.Read && trPromoted == JudgeTrig.Merged && promotedWhy
            && r2.Act == JudgeAct.Read && r2.Job == r1.Job && seq2 > seq1 && stayedReading
            && r2.Job.State == JudgeState.Ready && r2.Job.MapHash == freshMap.Hash && freshMap.Hash != staleMap.Hash,
            "BASEPLANFLOW PlanPrefBase Reading race: stale ReadSeq dropped, 1-turn auto Why promoted to HostAgain, newer read accepted");

        // 6. Ready auto Changed job + separate-turn explicit redesign (reread:true) promotes Why and rereads latest prefs
        var wAutoReady = new W("llm");
        wAutoReady.In.HostNotes.Add("첫 턴 선호");
        wAutoReady.F.Trigger(AIBasePlanFlow.BasePlan, "base", 0, 0, JudgeWhy.Changed, wAutoReady.Now);
        var ar1 = wAutoReady.Until(30_000);
        wAutoReady.F.MapRead(ar1.Job, AIBasePlanFlow.MapOf(wAutoReady.In, wAutoReady.Look, wAutoReady.Ask), wAutoReady.Now, ar1.Job.ReadSeq);
        string autoOldHash = ar1.Job.MapHash;
        wAutoReady.In.HostNotes[0] = "둘째 턴 선호";
        var trAutoReady = wAutoReady.B.PlanPrefBase(wAutoReady.Look, wAutoReady.Now, reread: true);
        bool autoReadyPromoted = trAutoReady == JudgeTrig.Merged && ar1.Job.Why == JudgeWhy.HostAgain && ar1.Job.State == JudgeState.Waiting;
        var ar2 = wAutoReady.Until(30_000);
        wAutoReady.F.MapRead(ar2.Job, AIBasePlanFlow.MapOf(wAutoReady.In, wAutoReady.Look, wAutoReady.Ask), wAutoReady.Now, ar2.Job.ReadSeq);
        Program.Check(autoReadyPromoted && ar2.Act == JudgeAct.Read && ar2.Job.State == JudgeState.Ready && ar2.Job.MapHash != autoOldHash,
            "BASEPLANFLOW PlanPrefBase Ready auto reread: promotes Changed to HostAgain and re-reads fresh prefs");
    }

    static void Wired()
    {
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var users = new List<string>();
        foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            if (f.Contains(Path.DirectorySeparatorChar + "Core" + Path.DirectorySeparatorChar)) continue;
            string s = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(f), @"//[^\n]*", "");
            if (System.Text.RegularExpressions.Regex.IsMatch(s, @"\b(AIBasePlanFlow|BasePlanBrain|BasePlanLook|SignalNow|BasePlanJudgeMap|PlanPlaceHold)\b")) users.Add(f);
        }
        Program.Check(BasePlanSources.OnlyFiles(dir, users, "AIBasePlan.cs", "AIBasePlan.Commands.cs", "AIBasePlan.Farm.cs", "AIBasePlan.Judge.cs", "AIBasePlan.Placement.cs", "AIBasePlan.Widen.cs", "AIBaseWidenRun.cs"),
            "Base plan flow wiring: staging the game state only in the owning source files — " + string.Join(", ", users));
    }
}
