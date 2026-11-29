// K3: 제작 쪽 K3 '재료가 모자라 막혀 위쪽 답을 기다리는 동안 모자란 원료를 직접 캐러 갈까' by hand rules (Core/AICraftK3.cs) — the Core
// run: the shortage as raw material from the plan walk, the screens in their order, the remembered way read over ticks and the
// gather side's Q1, the gather step in the plan queue (its words in the report, the stop, the set, the retry with C5), the record.
using System;
using System.Collections.Generic;

public static class CraftK3Tests
{
    const string Anvil = "station:Anvil@1,0", Furnace = "station:Furnace@0,-2";
    static PlanStep S(string d, string item, int n = 0, string where = null, string mode = null) => new PlanStep(d, item, n, where, mode: mode);
    static PlanWorld World(Dictionary<string, int> bag)
    {
        var w = new PlanWorld();
        foreach (var kv in bag) { w.BagMaterial[kv.Key] = kv.Value; w.BagTotal[kv.Key] = kv.Value; }
        w.Craft = (item, where) => item == "CopperHelm" ? new PlanCraftCost { Costs = new List<(string, int)> { ("CopperBar", 6) } }
            : item == "WoodTable" ? new PlanCraftCost { Costs = new List<(string, int)> { ("Wood", 10), ("CopperBar", 1) } } : null;
        w.Smelt = (output, where) => output == "CopperBar" ? new PlanSmeltCost { Station = Furnace, Input = "CopperOre", Per = 1, Seconds = 7f } : null;
        return w;
    }
    static K3Facts Base(List<K3ShortRow> shortRows) => new K3Facts
    {
        Step = "craft CopperHelm 1 " + Anvil, StepNo = 1, PlanCount = 2, Why = "실행기 막힘: 재료 부족", Source = "llm:a#1", Short = shortRows,
        Hp = 100, HpMax = 100, Enemies = 0, Pick = "CopperMiningPick", SharedItem = 0, SharedRaw = 0,
    };
    static List<K3ShortRow> OreShort() => new List<K3ShortRow> { new K3ShortRow { Item = "CopperBar", Missing = 3, Raw = "CopperOre", Per = 1, RawNeed = 3, Smelted = true } };
    static GatherWayFact Way(bool found, float cost, int walls = 2, int hits = 4, int dur = 300) => new GatherWayFact { Found = found, TileX = -41, TileY = 12, Walk = (int)cost - walls, Walls = walls, Hits = hits, Cost = cost, SeenAgo = "9분 전", Tried = 1, Why = found ? "" : "(-41,12) 길 없음", Durability = dur };

    public static void Run()
    {
        // ---- the shortage as raw material (the plan walk after P2, as C5 sees it)
        var craft = S("craft", "CopperHelm", 1, Anvil); var give = S("give", "CopperHelm", 1, "host");
        var plan = new List<PlanStep> { craft, give };
        var w = World(new Dictionary<string, int> { ["CopperBar"] = 2, ["CopperOre"] = 1 });
        var f = AIPlanMaterials.Fill(plan, w);
        var rows = K3Short.Of(f, craft, it => w.Smelt(it, null), it => w.BagMaterial.TryGetValue(it, out int n) ? n : 0);
        Program.Check(rows.Count == 1 && rows[0].Item == "CopperBar" && rows[0].Missing == 3 && rows[0].Raw == "CopperOre" && rows[0].Smelted && rows[0].RawNeed == 3 && rows[0].Ore,
            $"K3 short: bars 2 + 1 smelted from the one ore P2 put in, 6 needed → CopperBar 3 short, raw CopperOre 3 to mine (the ore in the bag is used by the put) ({rows.Count}: {(rows.Count > 0 ? rows[0].Item + " " + rows[0].Missing + " → " + rows[0].Raw + " " + rows[0].RawNeed : "")})");
        Program.Check(AIPlanReceive.C5Inserts(f, craft, out bool filled0).Count == 0 && !filled0, "K3 short: C5 alone cannot fill this step (the step would stop: K3 is asked)");
        var w2 = World(new Dictionary<string, int> { ["CopperBar"] = 1 });
        var table = S("craft", "WoodTable", 1, Anvil);
        var rows2 = K3Short.Of(AIPlanMaterials.Fill(new List<PlanStep> { table }, w2), table, it => w2.Smelt(it, null));
        Program.Check(rows2.Count == 1 && rows2[0].Item == "Wood" && rows2[0].Raw == "Wood" && !rows2[0].Smelted && rows2[0].RawNeed == 10 && !rows2[0].Ore,
            "K3 short: Wood short (not smelted) → its own raw, not an ore");
        var none = K3Short.Of(AIPlanMaterials.Fill(plan, World(new Dictionary<string, int> { ["CopperBar"] = 6 })), craft, it => w.Smelt(it, null));
        Program.Check(none.Count == 0, "K3 short: nothing short → no rows (the block was not for materials)");

        // ---- the screens, in order (no = the stop as before)
        string L(K3Facts x) => K3Rule.Pre(x).Line;
        var b = Base(OreShort());
        Program.Check(K3Rule.Pre(b).Verdict == K3Verdict.Read, "K3 screen: all clear, no ore in view → read the remembered way");
        var cap = Base(OreShort()); cap.Round = K3Params.MaxPerBlock; Program.Check(L(cap) == "cap", "K3 screen: MaxPerBlock gathers before this blocked step → no (cap first)");
        var ns = Base(new List<K3ShortRow>()); Program.Check(L(ns) == "short" && L(Base(null)) == "short", "K3 screen: no shortage of this step (or not walked) → no");
        var raw = Base(new List<K3ShortRow> { OreShort()[0], rows2[0] }); Program.Check(L(raw) == "raw" && K3Rule.Pre(raw).Why.Contains("Wood"), "K3 screen: one short item cannot be mined (Wood) → no, even with an ore short too");
        var en = Base(OreShort()); en.Enemies = 1; Program.Check(L(en) == "enemy", "K3 screen: an enemy in view → no");
        var hp = Base(OreShort()); hp.Hp = 49; Program.Check(L(hp) == "hp" && K3Params.MinHpFrac == K1Params.MinHpFrac, "K3 screen: health 49 % < 50 % (K1's constant) → no");
        var hp50 = Base(OreShort()); hp50.Hp = 50; Program.Check(L(hp50) == "read", "K3 screen: health 50 % → not screened");
        var pk = Base(OreShort()); pk.Pick = null; Program.Check(L(pk) == "pick", "K3 screen: no pickaxe in the bag → no");
        var sh = Base(OreShort()); sh.SharedItem = 3; Program.Check(L(sh) == "share" && K3Rule.Pre(sh).Why.Contains("CopperBar"), "K3 screen: the shared stock holds the 3 bars → no (the upper side can take it)");
        var sh2 = Base(OreShort()); sh2.SharedItem = 2; sh2.SharedRaw = 3; Program.Check(L(sh2) == "share" && K3Rule.Pre(sh2).Why.Contains("CopperOre"), "K3 screen: shared ore enough for the raw need → no");
        var sh3 = Base(OreShort()); sh3.SharedItem = 2; sh3.SharedRaw = 2; Program.Check(L(sh3) == "read", "K3 screen: shared stock short of both → not screened");
        var st = Base(OreShort()); st.StartBad = "아직 알게 되지 않은 품목 'CopperOre'"; Program.Check(L(st) == "start", "K3 screen: the gather step could not start → no (never a step that stops the plan)");
        var seen = Base(OreShort()); seen.SeenDist = 7.2; seen.SeenX = 3; seen.SeenY = 4;
        var ss = K3Rule.Pre(seen);
        Program.Check(ss.Verdict == K3Verdict.Yes && ss.Line == "Q1:2" && ss.Place == "보임" && ss.X == 3, $"K3 screen: an ore in view 7.2 tiles → decided at once, Q1 line 2 (no way read) ({ss.Why})");

        // ---- after the read: the way's cost, the cap of 60, the gather side's Q1 (fromAbove)
        K3Screen Fin(GatherWayFact way, Action<K3Facts> more = null) { var x = Base(OreShort()); x.Way = way; more?.Invoke(x); return K3Rule.Final(x); }
        var y2 = Fin(Way(true, 34)); Program.Check(y2.Verdict == K3Verdict.Yes && y2.Line == "Q1:2" && y2.Place == "기억" && y2.X == -41 && y2.Cost == 34, $"K3 final: remembered way cost 34 ≤ 40 → yes, Q1 line 2 ({y2.Why})");
        var yc = Fin(Way(true, 55)); Program.Check(yc.Verdict == K3Verdict.Yes && yc.Line == "Q1:C", "K3 final: cost 55 (> 40, ≤ 60) → yes by line C (a step the upper side's wait put in)");
        var far = Fin(Way(true, 61)); Program.Check(far.Verdict == K3Verdict.No && far.Line == "far", "K3 final: cost 61 > MaxCost 60 → no");
        var l1 = Fin(Way(true, 30, walls: 8, hits: 20, dur: 10)); Program.Check(l1.Verdict == K3Verdict.No && l1.Line == "Q1:1" && l1.Why.Contains("곡괭이 내구 10 < 칠 횟수 20"), "K3 final: pickaxe durability 10 < 20 hits → no (Q1 line 1)");
        var l4 = Fin(Way(true, 50), x => x.Hp = 30); Program.Check(l4.Verdict == K3Verdict.No && l4.Line == "Q1:4", "K3 final: (health below 50 % is screened before; read alone) 30 % at cost 50 → Q1 line 4");
        // K3 실기 k3n-noore: a remembered way that breaks the base's own walls → no (the gather side's BaseWalls); 0 → as before
        var bw = Fin(Way(true, 45, walls: 17), x => x.Way.BaseWalls = 1); Program.Check(bw.Verdict == K3Verdict.No && bw.Line == "basewall" && bw.Why.Contains("기지 벽 1개"), $"K3 final: the way breaks 1 base wall → no ({bw.Why})");
        var bw0 = Fin(Way(true, 45, walls: 17)); Program.Check(bw0.Verdict == K3Verdict.Yes && bw0.Line == "Q1:C", "K3 final: no base wall on the way (cost 45, walls 17) → as before, yes by line C");
        var bws = Fin(Way(true, 45), x => { x.Way.BaseWalls = 2; x.SeenDist = 6; x.SeenX = 1; x.SeenY = 1; }); Program.Check(bws.Place == "보임" && bws.Line != "basewall", "K3 final: an ore in view nearer is not held back by the remembered way's base walls");
        var nw = Fin(Way(false, 0)); Program.Check(nw.Verdict == K3Verdict.No && nw.Line == "way" && nw.Why.Contains("길 없음"), $"K3 final: no way found → no ({nw.Why})");
        var nr = Fin(null); Program.Check(nr.Verdict == K3Verdict.No && nr.Line == "way", "K3 final: nothing read, nothing in view → no");
        var both = Fin(Way(true, 34), x => { x.SeenDist = 12; x.SeenX = 1; x.SeenY = 1; }); Program.Check(both.Place == "보임" && both.Cost == 12, "K3 final: the ore in view nearer than the way → that one");
        var both2 = Fin(Way(true, 10), x => { x.SeenDist = 12; }); Program.Check(both2.Place == "기억" && both2.Cost == 10, "K3 final: the way cheaper → the remembered one");
        Program.Check(K3Params.NearCost == GatherScriptParams.Default.Q1NearCost && K3Params.Q1 == GatherScriptParams.Default, "K3 params: the distance of Q1 is the gather side's as it is (40)");

        // ---- the read over ticks (one plan per tick), the decision at its end
        RememberedWayJob Job(int n) { var c = new List<RememberedWayJob.Cand>(); for (int i = 0; i < n; i++) c.Add(new RememberedWayJob.Cand { X = 10 + i, Y = 0, Vein = i, Seen = "1분 전" }); return new RememberedWayJob(c, 200, 1f); }
        var p = new K3Pending { Facts = Base(OreShort()), Job = Job(3) };
        int plans = 0;
        bool Step(RememberedWayJob j) { if (j.Next(out var c)) { plans++; bool ok = c.X == 11; j.Feed(c, ok, ok ? 20 : -1, ok ? 3 : 0, ok ? 6 : -1, ok ? "" : "길 없음"); } return j.Done; }
        var t1 = K3Flow.Tick(p, Step); var t2 = K3Flow.Tick(p, Step); var t3 = K3Flow.Tick(p, Step);
        Program.Check(t1 == null && t2 == null && t3 != null && plans == 3 && t3.Verdict == K3Verdict.Yes && t3.X == 11 && t3.Cost == 23 && p.Facts.Way.Found && !p.Facts.WayUnfinished,
            $"K3 read: one plan a tick — 3 ticks, the 2nd ore found (walk 20 + walls 3 = 23) → yes ({t3?.Why})");
        var lag = new K3Pending { Facts = Base(OreShort()), Job = Job(3) };
        K3Screen lt = null; int ticks = 0; while (lt == null && ticks < 20) { ticks++; lt = K3Flow.Tick(lag, j => false); }
        Program.Check(ticks == K3Params.MaxReadTicks && lt.Verdict == K3Verdict.No && lag.Facts.WayUnfinished && lt.Why.Contains("읽기가 끝나지 않음"), "K3 read: a read that never gets its plan (lag) is decided after MaxReadTicks with what it has (no)");
        var empty = new RememberedWayJob(new List<RememberedWayJob.Cand>(), -1);
        var s0 = K3Flow.Start(Base(OreShort()), empty);
        Program.Check(s0.Verdict == K3Verdict.No && s0.Line == "way" && s0.Why.Contains("기억한 광석 없음"), "K3 read: no ore remembered → decided at once in the blocked tick (no)");
        var cached = new RememberedWayJob(Way(true, 25));
        Program.Check(K3Flow.Start(Base(OreShort()), cached).Verdict == K3Verdict.Yes && K3Flow.Start(Base(OreShort()), Job(2)).Verdict == K3Verdict.Read, "K3 read: a cached read decides at once; a fresh one waits for the ticks");
        var pend = new K3Pending { Step = craft, Source = "llm:a#1" };
        Program.Check(K3Flow.Same(pend, true, "llm:a#1", craft, false, false) && !K3Flow.Same(pend, true, "llm:a#2", craft, false, false) && !K3Flow.Same(pend, false, "llm:a#1", craft, false, false)
            && !K3Flow.Same(pend, true, "llm:a#1", give, false, false) && !K3Flow.Same(pend, true, "llm:a#1", craft, true, false), "K3 read: dropped when the plan was set / stopped, the step moved or a goal came meanwhile");

        // ---- the plan queue: the gather step in front of the blocked step, its words, the end, the stop, the set
        var q = new AIPlanQueue();
        var c1 = S("craft", "CopperHelm", 1, Anvil); var g1 = S("give", "CopperHelm", 1, "host");
        q.Set("llm:a#1", new List<PlanStep> { c1, g1 });
        var gather = K3Rule.Gather("CopperOre", 3);
        Program.Check(gather.Text == "gather CopperOre 3 count_is=more max_s=240 by=craft-K3 위에서정함" && gather.By == AIGatherHand.ByCraftK3 && gather.FromAbove && gather.MaxSeconds == 240,
            $"K3 step: the gather side's contract — more 3, max_s 240, by craft-K3, 위에서정함 ({gather.Text})");
        Program.Check(!q.InsertK3(g1, gather) && q.Count == 2, "K3 queue: refused when the blocked step is not the step now");
        Program.Check(q.InsertK3(c1, gather) && ReferenceEquals(q.Current, gather) && q.Index == 0 && q.Count == 3 && q.IsK3(gather) && q.ByCode.Contains(gather) && q.KindOf(gather) == AIPlanCode.K3,
            "K3 queue: put in front of the blocked step; it is the step now, a code step of kind k3");
        string rj = q.ReportJson(s => s);
        Program.Check(rj.Contains("\"now\":\"gather CopperOre 3 count_is=more max_s=240 by=craft-K3 위에서정함 (코드: 재료가 모자라 막힌 동안 원료 캐기") && rj.Contains("\"next\":[\"craft CopperHelm 1 station:Anvil@1,0\""),
            "K3 report: the upper LLM sees the gather step (by=craft-K3, its mark) and the blocked step next: " + rj);
        Program.Check(!AIPlanCode.Soft(AIPlanCode.K3) && AIPlanCode.ReportMark(AIPlanCode.Prep) == "" && AIPlanCode.ReportMark(AIPlanCode.Deposit) == " (코드: 맡기기)", "K3 report: k3 is not soft; the other marks as before");
        var cand = K1Flow.Candidate(new K1Facts { Output = "CopperBar", Later = new List<K1Row> { new K1Row { Kind = "gather", Item = "CopperOre", CanNow = true, Ref = gather } } }, q, c1, new K1State(), null);
        Program.Check(cand == null, "K3 queue: K1 never moves the K3 step (a code step)");
        var nx = q.Advance();
        Program.Check(ReferenceEquals(nx, c1) && ReferenceEquals(q.Current, c1), "K3 queue: the gather step ended → the blocked step is the step again (Advance)");
        var gather2 = K3Rule.Gather("CopperOre", 1);
        Program.Check(q.InsertK3(c1, gather2) && ReferenceEquals(q.Current, gather2) && q.Index == 1, "K3 queue: blocked again → a second gather in front of it");
        q.Stop("hold");
        Program.Check(ReferenceEquals(q.StoppedAt, c1) && q.StoppedRest.Count == 1 && ReferenceEquals(q.StoppedRest[0], g1) && !q.Active && !q.ByCode.Contains(gather2),
            "K3 queue: a hold (stop) while gathering takes the gather step out first — stopped at the blocked step, left as the upper LLM gave it");
        var q2 = new AIPlanQueue(); var c2 = S("craft", "CopperHelm", 1, Anvil);
        q2.Set("llm:a#1", new List<PlanStep> { c2 }); q2.InsertK3(c2, K3Rule.Gather("CopperOre", 2));
        var nc = S("gather", "TinOre", 5); q2.Set("llm:a#2", new List<PlanStep> { nc });
        Program.Check(ReferenceEquals(q2.Current, nc) && q2.Count == 1 && !q2.IsK3(q2.Current), "K3 queue: a set answer replaces the plan with the gather step in it");
        var q3 = new AIPlanQueue(); var c3 = S("craft", "CopperHelm", 1, Anvil); q3.Set("llm:a#1", new List<PlanStep> { c3, S("give", "CopperHelm", 1, "host") });
        q3.Pause("x");
        Program.Check(!q3.InsertK3(c3, K3Rule.Gather("CopperOre", 1)), "K3 queue: not while the plan waits after a step");

        // ---- the retry: after the gather (the ore in the bag), C5 fills the blocked step with smelt put + take
        var wAfter = World(new Dictionary<string, int> { ["CopperBar"] = 2, ["CopperOre"] = 4 });
        var fAfter = AIPlanMaterials.Fill(new List<PlanStep> { craft, give }, wAfter);
        var ins = AIPlanReceive.C5Inserts(fAfter, craft, out bool filled);
        Program.Check(filled && ins.Exists(x => x.Do == "smelt" && x.Mode == "put" && x.Count == 4) && ins.Exists(x => x.Do == "smelt" && x.Mode == "take"),
            $"K3 retry: with the ore gathered C5 puts smelt put + take before the blocked step (the planner lets C5 run again for it): {string.Join(" → ", ins.ConvertAll(x => x.Text))}");
        var wWalk = World(new Dictionary<string, int> { ["CopperBar"] = 2, ["CopperOre"] = 1 });
        var withGather = new List<PlanStep> { K3Rule.Gather("CopperOre", 3), craft, give };
        var fw = AIPlanMaterials.Fill(withGather, wWalk);
        Program.Check(AIPlanReceive.C5Inserts(fw, craft, out bool fill2).Count == 0 && !fill2,
            "K3 retry: P2 counts the bag of now, not the gather step's ore to come — so C5 is let run again for the blocked step once the gather has ended (the retry above)");

        // ---- the cap of one blocked step, the key, the ends, the record
        var ks = new K3State();
        Program.Check(ks.Round(craft) == 0, "K3 state: no gather before this step yet");
        ks.Put(craft); ks.Put(craft);
        var capped = Base(OreShort()); capped.Round = ks.Round(craft);
        Program.Check(ks.Round(craft) == 2 && K3Rule.Pre(capped).Line == "cap" && ks.Round(give) == 0, "K3 state: blocked again after two gathers → no (then the stop as before)");
        ks.Clear(); Program.Check(ks.Round(craft) == 0 && ks.Pending == null, "K3 state: cleared");
        Program.Check(K3Rule.Key("llm:a#1", craft.Text, 1, "CopperOre", 0) == "K3|llm:a#1|craft CopperHelm 1 station:Anvil@1,0#1|CopperOre#0", "K3 key: plan | step#no | raw#round");
        Program.Check(K3Rule.EndOf(true, AIGatherHand.MaxSecondsText(240, 2, 3)) == "timeout" && K3Rule.EndOf(true, "채집 손 규칙(위에서 정한 단계): 기억한 목표 대상 1곳: 곡괭이 내구 3 < 칠 횟수 9 …") == "hand"
            && K3Rule.EndOf(true, "CopperOre 3/3") == "enough" && K3Rule.EndOf(false, "goal_stalled: …") == "fail", "K3 end: 240 s (K4) · the gather side's lines 1 · 4 (K5) · the count · not done");
        var rf = Base(OreShort()); rf.Way = Way(true, 34); var rs = K3Rule.Final(rf);
        string js = K3Json.Facts(rf, rs, "\"멤버\":\"m1\",\"t\":12.5");
        Program.Check(js.StartsWith("{\"q\":\"K3\",\"계기\":\"계획 1/2단계 'craft CopperHelm 1 station:Anvil@1,0'이(가) 재료가 모자라 막힘") && js.Contains("\"원료\":\"CopperOre\",\"캘수\":3")
            && js.Contains("\"길\":{\"찾음\":true,\"x\":-41,\"y\":12,\"걸음\":32,\"벽\":2,\"칠횟수\":4,\"비용\":34") && js.Contains("\"공용\":{\"물건\":\"CopperBar\",\"쓸수있음\":0,\"원료쓸수있음\":0,\"공용전체\":0,\"원료공용전체\":0}")
            && js.Contains("\"나\":{\"체력\":100,\"최대체력\":100,\"보이는적\":0,\"곡괭이\":\"CopperMiningPick\"}") && js.Contains("\"답\":true,\"줄\":\"Q1:2\"") && js.EndsWith("\"출처\":{\"판\":\"game\",\"거름\":\"code_yes\",\"멤버\":\"m1\",\"t\":12.5}}") && Balanced(js),
            "K3 record: the facts — blocked step, shortage, raw and count, the way, the shared share, health, enemies, answer and line: " + js);
        string oc = K3Json.Outcome(gather.Text, "기억 -41,12", 2, 3, 240.04f, "timeout", AIGatherHand.MaxSecondsText(240, 2, 3), null);
        Program.Check(oc == "{\"고른것\":\"예\",\"끼운단계\":\"gather CopperOre 3 count_is=more max_s=240 by=craft-K3 위에서정함\",\"간곳\":\"기억 -41,12\",\"캔수\":2,\"캘수\":3,\"걸린초\":240,\"끝\":\"timeout\",\"까닭\":\"최대 240초가 지나 이 단계를 끝냄(확보 2/3, 모자람 1)\",\"위쪽답\":null}",
            "K3 record: the outcome — gained, end, why, seconds: " + oc);
    }

    // the planner's sequence (AIPlanner.CraftK3.cs) on the Core pieces it calls: the blocked end asked, the decision waiting for its
    // read (the plan not orphaned meanwhile), the gather put in and noted, its end, the blocked step again, the cap, the stop
    public static void RunFlow()
    {
        var q = new AIPlanQueue(); var st = new K3State();
        var craft = S("craft", "CopperHelm", 1, Anvil); var give = S("give", "CopperHelm", 1, "host");
        q.Set("llm:a#1", new List<PlanStep> { craft, give });
        Program.Check(K3Flow.Asks(true, "goal_stalled", q, st) && !K3Flow.Asks(false, "goal_stalled", q, st) && !K3Flow.Asks(true, "plan_step_failed", q, st),
            "K3 flow: a goal_stalled end of the plan's craft step is K3's (craftscript on); not with it off, not another trigger");
        var q0 = new AIPlanQueue(); var g0 = S("give", "CopperHelm", 1, "host"); q0.Set("llm:a#1", new List<PlanStep> { g0 });
        Program.Check(!K3Flow.Asks(true, "goal_stalled", q0, st), "K3 flow: not a craft step → not K3's");
        var qc = new AIPlanQueue(); var cc = S("craft", "CopperHelm", 1, Anvil); qc.Set("llm:a#1", new List<PlanStep> { S("give", "X", 1), cc }); qc.InsertBefore(0, new List<PlanStep> { S("craft", "CopperBar", 1) });
        Program.Check(!K3Flow.Asks(true, "goal_stalled", qc, st), "K3 flow: a craft step code put in (P2 · C5) → not K3's");

        // the decision waits for the read: the plan has no goal meanwhile and is not orphaned
        var f = Base(OreShort());
        var job = new RememberedWayJob(new List<RememberedWayJob.Cand> { new RememberedWayJob.Cand { X = 5, Y = 5, Vein = 0, Seen = "1분 전" } }, 200, 1f);
        var s0 = K3Flow.Start(f, job);
        Program.Check(s0.Verdict == K3Verdict.Read, "K3 flow: the read is not done at the blocked end → the decision waits");
        st.Pending = new K3Pending { Facts = f, Job = job, Step = craft, Source = "llm:a#1", Trigger = "goal_stalled", Key = "k" };
        Program.Check(!AIPlanRules.PlanOrphaned(true, false || st.Pending != null, false, null, "llm:a#1") && AIPlanRules.PlanOrphaned(true, false, false, null, "llm:a#1"),
            "K3 flow: while the decision waits the goal-less plan is not stopped as orphaned (it would be without the wait)");
        Program.Check(!K3Flow.Asks(true, "goal_stalled", q, st), "K3 flow: no second decision while one waits");
        int plans = 0;
        Func<RememberedWayJob, bool> step = j => { if (j.Next(out var c)) { plans++; j.Feed(c, true, 18, 2, 4, ""); } return j.Done; };
        var sc1 = K3Flow.Tick(st.Pending, step); var sc = K3Flow.Tick(st.Pending, step);
        Program.Check(sc1 == null && sc != null && plans == 1 && sc.Verdict == K3Verdict.Yes && sc.Cost == 20, "K3 flow: the one remembered ore planned on the 1st tick (found, cost 20), the read ends on the 2nd → yes");
        st.Pending = null;

        // yes: the gather step in front, counted, running
        var g = K3Flow.Put(q, st, craft, f.Target, "K3|k#0", "llm:a#1", "기억 5,5", 10f, 1);
        Program.Check(g != null && ReferenceEquals(q.Current, g) && st.Round(craft) == 1 && st.Running != null && ReferenceEquals(st.Running.Gather, g) && st.Running.BagAt == 1 && st.Running.Need == 3,
            "K3 flow: put in front of the blocked step, counted for it, running (bag 1 at the start, 3 to mine)");
        Program.Check(K3Flow.Ends(st, q) && K3Flow.Gone(st.Running, true, "llm:a#1", q.IndexOf(g)) == null, "K3 flow: the plan's goal now is the gather step's; it is still in the plan");
        Program.Check(!K3Flow.Asks(true, "goal_stalled", q, st), "K3 flow: the gather step itself is no craft step (its own end is noted, never judged)");
        // its end: done by max_s → the blocked step is the step again and is asked again when blocked again
        Program.Check(K3Rule.EndOf(true, AIGatherHand.MaxSecondsText(240, 2, 3)) == "timeout", "K3 flow: 240 s → done (timeout)");
        st.Running = null; q.Advance();
        Program.Check(ReferenceEquals(q.Current, craft) && K3Flow.Asks(true, "goal_stalled", q, st), "K3 flow: the blocked step again; blocked again → asked again");
        var f2 = Base(OreShort()); f2.Round = st.Round(craft); f2.Way = Way(true, 20);
        var g2 = K3Rule.Pre(f2).Verdict == K3Verdict.Read ? K3Flow.Put(q, st, craft, f2.Target, "K3|k#1", "llm:a#1", "기억 5,5", 300f, 3) : null;
        Program.Check(g2 != null && st.Round(craft) == 2 && q.Index == 1, "K3 flow: a second gather (round 1 < 2)");
        st.Running = null; q.Advance();
        var f3 = Base(OreShort()); f3.Round = st.Round(craft);
        Program.Check(K3Rule.Pre(f3).Line == "cap", "K3 flow: blocked a third time → no (cap): the stop as before");
        st.Resolving = craft;
        Program.Check(!K3Flow.Asks(true, "goal_stalled", q, st), "K3 flow: the no's stop (OnGoalEnded again) is not judged twice");
        st.Resolving = null;

        // the plan goes while the gather runs: set / stop noted once
        var q2 = new AIPlanQueue(); var st2 = new K3State(); var c2 = S("craft", "CopperHelm", 1, Anvil);
        q2.Set("llm:a#1", new List<PlanStep> { c2, S("give", "CopperHelm", 1, "host") });
        var gg = K3Flow.Put(q2, st2, c2, OreShort()[0], "K3|k2#0", "llm:a#1", "보임 1,1", 0f, 0);
        q2.Set("llm:a#2", new List<PlanStep> { S("gather", "TinOre", 4) });
        Program.Check(K3Flow.Gone(st2.Running, q2.Active, q2.Source, q2.IndexOf(gg)) == "set", "K3 flow: a set answer while gathering → noted 'set'");
        var q3 = new AIPlanQueue(); var st3 = new K3State(); var c3 = S("craft", "CopperHelm", 1, Anvil);
        q3.Set("llm:a#1", new List<PlanStep> { c3 });
        var g3 = K3Flow.Put(q3, st3, c3, OreShort()[0], "K3|k3#0", "llm:a#1", "보임 1,1", 0f, 0);
        q3.Stop("hold");
        Program.Check(K3Flow.Gone(st3.Running, q3.Active, q3.Source, q3.IndexOf(g3)) == "stop" && ReferenceEquals(q3.StoppedAt, c3), "K3 flow: a hold while gathering → noted 'stop', stopped at the blocked step");
        Program.Check(K3Flow.Gone(null, false, null, -1) == null, "K3 flow: nothing running → nothing to note");
        // the decision waiting is dropped when the plan changes under it
        var pend = new K3Pending { Step = c3, Source = "llm:a#1" };
        Program.Check(!K3Flow.Same(pend, q3.Active, q3.Source, q3.Current, false, q3.Salvaging), "K3 flow: a waiting decision is dropped once the plan stopped");
    }

    // K1 채집 어림 (2026-11-13): a later gather's round trip from the gather side's way cost (GatherWayFact: walk + walls) instead of the
    // straight line; the read one plan per K1 tick (K1Ways); reading → wait; no way → wait; an ore in view → its straight tiles; not read
    // at all (no reader) → the straight guess as before
    public static void RunK1Way()
    {
        K1Way way = null;
        var w = new K1LaterWorld
        {
            Bag = new Dictionary<string, int> { { "CopperMiningPick", 1 } }, Output = "CopperBar", Station = "station:Furnace@0,0", MeX = 0, MeY = 0,
            NearestSource = item => item == "CopperOre" ? ((double, string)?)(20.0, "기억한 CopperOre 광맥(보고 0초 전 기준)") : null,
            Way = item => item == "CopperOre" ? way : null,
        };
        var later = new List<PlanStep> { new PlanStep("gather", "CopperOre", 5) };
        way = new K1Way { State = K1Way.Found, Cost = 34, Label = "기억한 CopperOre 광맥 (-41,12) 길 30칸·벽 4" };
        var r = K1Later.Rows(later, w)[0];
        Program.Check(r.Dist == 20 && r.Way == K1Way.Found && r.WayCost == 34 && r.Guess == 18, $"K1 어림: the remembered way's cost 34 (walk + walls) → 2×34÷4+1 = 18 s, not the straight 20 tiles' 11 s (guess {r.Guess})");
        var f = new K1Facts { Left = 40, Output = "CopperBar", Enemies = 0, Hp = 100, HpMax = 100, Later = new List<K1Row> { r } };
        var sc = K1Rule.Screen(f, K1Rule.Pick(f));
        Program.Check(sc.Verdict == K1Verdict.Do && sc.Why.Contains("왕복 어림 18초") && sc.Why.Contains("길 비용 34"), $"K1 어림: 40 s ≥ 2 × 18 → do it first ({sc.Why})");
        var f30 = new K1Facts { Left = 35, Output = "CopperBar", Enemies = 0, Hp = 100, HpMax = 100, Later = new List<K1Row> { r } };
        Program.Check(K1Rule.Screen(f30, K1Rule.Pick(f30)).Verdict == K1Verdict.Wait, "K1 어림: 35 s < 2 × 18 → wait (with the straight line it was 35 ≥ 22: do)");
        way = new K1Way { State = K1Way.Reading };
        var rr = K1Later.Rows(later, w)[0]; var fr = new K1Facts { Left = 60, Output = "CopperBar", Enemies = 0, Hp = 100, HpMax = 100, Later = new List<K1Row> { rr } };
        var scr = K1Rule.Screen(fr, K1Rule.Pick(fr));
        Program.Check(rr.Guess == null && scr.Verdict == K1Verdict.Wait && scr.Why.Contains("길 읽는 중"), $"K1 어림: the way still read → no guess, wait this tick ({scr.Why})");
        way = new K1Way { State = K1Way.None, Label = "(-41,12) 길 없음" };
        var rn = K1Later.Rows(later, w)[0]; var fn = new K1Facts { Left = 60, Output = "CopperBar", Enemies = 0, Hp = 100, HpMax = 100, Later = new List<K1Row> { rn } };
        Program.Check(rn.Guess == null && K1Rule.Screen(fn, K1Rule.Pick(fn)).Why.Contains("가는 길 없음"), "K1 어림: no way to any remembered ore (none in view) → wait (the straight line would have guessed 11 s)");
        way = new K1Way { State = K1Way.Seen, Cost = 6.5, Label = "보이는 CopperOre 광맥" };
        Program.Check(K1Later.Rows(later, w)[0].Guess == 4.3, "K1 어림: an ore in view → its straight 6.5 tiles (2×6.5÷4+1 = 4.25 → 4.3)");
        way = null;
        Program.Check(K1Later.Rows(later, w)[0].Guess == 11, "K1 어림: not read (no reader) → the straight guess as before (11 s)");
        Program.Check(K1Later.Rows(new List<PlanStep> { new PlanStep("gather", "Wood", 5) }, w)[0].Guess == null, "K1 어림: Wood (no way read, no source) → no guess as before");
        way = new K1Way { State = K1Way.Found, Cost = 34 };
        var sb = new System.Text.StringBuilder(); K1Json.Row(sb, K1Later.Rows(later, w)[0]);
        Program.Check(sb.ToString().Contains("\"어림초\":18") && sb.ToString().Contains("\"길\":\"found\",\"길비용\":34"), "K1 어림: the record row says the way and its cost: " + sb);

        // the read: one plan per K1 tick, the next item only after, a fresh result kept WayFreshSeconds, the version for the cache
        var ways = new K1Ways(); int plans = 0, begins = 0;
        RememberedWayJob Begin(string it)
        {
            begins++;
            if (it == "TinOre") return new RememberedWayJob(new List<RememberedWayJob.Cand>(), 100);   // nothing remembered: done at once, no plan
            var c = new List<RememberedWayJob.Cand>(); for (int i = 0; i < 2; i++) c.Add(new RememberedWayJob.Cand { X = i, Y = 9, Vein = i, Seen = "" });
            return new RememberedWayJob(c, 100, 1f);
        }
        bool Step(RememberedWayJob j) { if (j.Next(out var c)) { plans++; j.Feed(c, c.X == 1, 10 + c.X, 1, 2, "길 없음"); } return j.Done; }
        var items = new List<string> { "CopperOre", "TinOre" };
        ways.Tick(items, 0f, Begin, Step);
        Program.Check(plans == 1 && ways.Reading("CopperOre") && ways.Last("CopperOre") == null && ways.Version == 0, "K1 ways: tick 1 — CopperOre begun, one plan, still reading");
        ways.Tick(items, 2f, Begin, Step); ways.Tick(items, 4f, Begin, Step);
        var cu = ways.Last("CopperOre");
        Program.Check(plans == 2 && cu != null && cu.Found && cu.TileX == 1 && cu.Cost == 12 && ways.Version == 1 && !ways.Reading("CopperOre"), $"K1 ways: one plan a tick — the 2nd ore found (cost 12), the read ends on the 3rd tick (plans {plans})");
        Program.Check(ways.Last("TinOre") == null, "K1 ways: TinOre not begun while CopperOre was read");
        ways.Tick(items, 6f, Begin, Step);
        Program.Check(ways.Last("TinOre") != null && !ways.Last("TinOre").Found && ways.Version == 2 && plans == 2, "K1 ways: TinOre (nothing remembered) done at once, no plan");
        int b0 = begins; ways.Tick(items, 8f, Begin, Step);
        Program.Check(begins == b0 && plans == 2, "K1 ways: both fresh → nothing read");
        ways.Tick(items, 4f + K1Params.WayFreshSeconds + 1f, Begin, Step);
        Program.Check(begins == b0 + 1 && ways.Last("CopperOre") != null && ways.Reading("CopperOre"), "K1 ways: after WayFreshSeconds read again; the last result is kept meanwhile");
        Program.Check(K1Cache.Signature("T", 0, later, 0, new Dictionary<string, int>(), 1, 2, "s", 1) != K1Cache.Signature("T", 0, later, 0, new Dictionary<string, int>(), 1, 2, "s", 2),
            "K1 ways: a finished read changes the cache signature (the rows are counted again with it)");
    }

    // 공용 답 (dev-54) A1: before the K3 gather the share rules run as for a K1 step done first — the owed deposit only, no tidy, once
    // per step object; its own turn after that deposit puts nothing more in. A2: what I hold of others' shares is not mine to count.
    public static void RunShare()
    {
        var q = new AIPlanQueue(); var st = new K3State();
        var craft = S("craft", "CopperHelm", 1, Anvil); var give = S("give", "CopperHelm", 1, "host");
        q.Set("llm:a#1", new List<PlanStep> { craft, give });
        var g = K3Flow.Put(q, st, craft, OreShort()[0], "K3|k#0", "llm:a#1", "기억 5,5", 0f, 0);
        var seen = new HashSet<PlanStep>(); var seenFirst = new HashSet<PlanStep>();
        K3Flow.ShareSeen(g, seen);
        bool first = AIPlanShare.BeforeStep(g, q.KindOf(g), false, AIPlanShare.SeenFor(true, seen, seenFirst));
        // share de40ee29 (공용 5-2 '잠깐 나감'): doneFirst only picks the once-per-step set; the T2 tidy is the two facts' — a base step
        // left after the trip (the blocked craft at the anvil) and the trip's guess ≤ ShortLeaveSeconds (the ore's distance + 10 s an ore)
        K1LaterWorld W(double? oreTiles) => new K1LaterWorld { Bag = new Dictionary<string, int>(), MeX = 0, MeY = 0,
            NearestSource = it => oreTiles.HasValue ? ((double, string)?)(oreTiles.Value, "기억한 광맥") : null };
        AIPlanShare.LeaveFacts Facts(double? oreTiles) => AIPlanShare.Leave(g, new List<PlanStep> { craft, give }, q.KindOf, 0f, 0f, AIShareRules.TidyRadius, x => AIPlanShare.TripGuess(x, W(oreTiles)));
        var near = Facts(20); var far = Facts(700); var none = Facts(null);
        var put = AIPlanShare.Before(true, true, near.Short); var putFar = AIPlanShare.Before(true, true, far.Short); var putNone = AIPlanShare.Before(true, true, none.Short);
        Program.Check(first && near.BaseAfter >= 1 && near.Seconds == 41 && put.deposit && !put.tidy,
            $"K3 share A1: the K3 gather to an ore 20 tiles off (2×20÷4+1 + 3 ore × 10 = {near.Seconds} s ≤ 300) with the blocked craft after it in the base → the owed deposit, no T2 tidy");
        Program.Check(far.Seconds > AIPlanShare.ShortLeaveSeconds && putFar.deposit && putFar.tidy && none.Seconds == null && putNone.deposit && putNone.tidy,
            $"K3 share A1: an ore 700 tiles off ({far.Seconds} s > 300) or no source known → a long leave: the deposit and the T2 tidy");
        Program.Check(!AIPlanShare.BeforeStep(g, q.KindOf(g), false, AIPlanShare.SeenFor(true, seen, seenFirst)), "K3 share A1: once per step object");
        var dep = S("store", "CopperBar", 2, "chest:1,1");
        q.InsertBefore(q.Index, new List<PlanStep> { dep }, AIPlanCode.Deposit);
        Program.Check(ReferenceEquals(q.Current, dep) && q.Steps()[q.Index + 1] == g && q.Steps()[q.Index + 2] == craft && !q.Steps().Exists(x => q.KindOf(x) == AIPlanCode.Tidy),
            "K3 share A1: (a short leave) the plan is deposit → gather (k3) → the blocked craft; no tidy step");
        q.Advance();
        Program.Check(ReferenceEquals(q.Current, g) && !AIPlanShare.BeforeStep(g, q.KindOf(g), false, AIPlanShare.SeenFor(false, seen, seenFirst)),
            "K3 share A1: the gather's own turn after the deposit (StartNextStep, not done first) puts nothing more in (no tidy then either)");
        var q2 = new AIPlanQueue(); var c2 = S("craft", "CopperHelm", 1, Anvil); q2.Set("llm:a#1", new List<PlanStep> { c2 });
        var g2 = K3Flow.Put(q2, new K3State(), c2, OreShort()[0], "K3|k2#0", "llm:a#1", "", 0f, 0);
        var d2 = S("store", "CopperBar", 1, "chest:1,1"); q2.InsertBefore(q2.Index, new List<PlanStep> { d2 }, AIPlanCode.Deposit);
        q2.Stop("hold");
        Program.Check(!q2.StoppedRest.Contains(g2) && q2.StoppedRest.Contains(c2) && ReferenceEquals(q2.StoppedAt, d2), "K3 share A1: a hold while the deposit before it runs still takes the K3 gather out of the stopped plan");
    }

    // 공용 답 (dev-54) A2: what I hold of others' shares in the bag is not mine to count as at hand
    public static void RunOwed()
    {
        // A2: the raw material in the bag that I owe others is not mine — the need to mine is counted without it
        var craftH = S("craft", "CopperHelm", 1, Anvil);
        var w = World(new Dictionary<string, int> { ["CopperBar"] = 2, ["CopperOre"] = 3 });
        w.Owed["CopperOre"] = 3;   // all three ore are another's share I carry
        var f = AIPlanMaterials.Fill(new List<PlanStep> { craftH }, w);
        var rows = K3Short.Of(f, craftH, it => w.Smelt(it, null), it => w.BagMaterial.TryGetValue(it, out int n) ? n : 0, it => w.Owed.TryGetValue(it, out int o) ? o : 0);
        var rowsOld = K3Short.Of(f, craftH, it => w.Smelt(it, null), it => w.BagMaterial.TryGetValue(it, out int n) ? n : 0);
        Program.Check(rows.Count == 1 && rows[0].Missing == 4 && rows[0].RawNeed == 4 && rowsOld[0].RawNeed == 1,
            $"K3 share A2: bars 2 of 6, the 3 ore in the bag are owed to others → mine 4 (not 1: the owed ore is not mine to smelt) ({rows[0].RawNeed} / without owed {rowsOld[0].RawNeed})");
        w.Owed["CopperOre"] = 1;
        var f2 = AIPlanMaterials.Fill(new List<PlanStep> { craftH }, w);
        var rows2 = K3Short.Of(f2, craftH, it => w.Smelt(it, null), it => w.BagMaterial.TryGetValue(it, out int n) ? n : 0, it => w.Owed.TryGetValue(it, out int o) ? o : 0);
        Program.Check(rows2[0].Missing == 2 && rows2[0].RawNeed == 2, $"K3 share A2: 1 of the 3 owed → P2 smelts the 2 that are mine, 2 bars short → mine 2 ({rows2[0].Missing} / {rows2[0].RawNeed})");
    }

    // 검수 review-k3 S1: the '공용으로 충분' screen counted again the shared chests the plan walk already counted
    public static void RunS1()
    {
        var craft = S("craft", "CopperHelm", 1, Anvil);
        var w = World(new Dictionary<string, int>());
        w.NearStation[Anvil + "|CopperBar"] = 4;                                   // the shared chest beside the anvil: 4 bars
        w.Chests.Add(new PlanChest { Key = "2,1", X = 2, Y = 1, Items = { ["CopperBar"] = 4 } });   // the same chest, known (beside the anvil: P2 takes no more from it)
        var f = AIPlanMaterials.Fill(new List<PlanStep> { craft }, w);
        var rows = K3Short.Of(f, craft, it => w.Smelt(it, null), it => 0);
        var x = Base(rows); x.SharedItemAll = 4; x.SharedItem = K3Share.Extra(w, "CopperBar", 4);
        var sc = K3Rule.Pre(x);
        Program.Check(rows.Count == 1 && rows[0].Missing == 2 && K3Share.WalkKnown(w, "CopperBar") == 4 && x.SharedItem == 0 && sc.Verdict == K3Verdict.Read,
            $"K3 S1: the anvil's shared chest 4 bars, 6 needed → 2 short after the walk; the shared stock is those same 4 → not 'share', read the way ({sc.Line}: {sc.Why})");
        var y = Base(rows); y.SharedItemAll = 6; y.SharedItem = K3Share.Extra(w, "CopperBar", 6);   // 2 more in a shared chest this member does not know
        Program.Check(y.SharedItem == 2 && K3Rule.Pre(y).Line == "share", "K3 S1: 2 more bars in a shared chest the walk could not count → 'share' (the upper side can take them)");
        var w2 = World(new Dictionary<string, int>());
        w2.StationShare["station:Furnace@0,-2|CopperBar"] = 1; w2.NearStation["station:Furnace@0,-2|CopperOre"] = 3;
        Program.Check(K3Share.WalkKnown(w2, "CopperBar") == 1 && K3Share.WalkKnown(w2, "CopperOre") == 3 && K3Share.Extra(w2, "CopperOre", 2) == 0 && K3Share.Extra(null, "X", 3) == 3,
            "K3 S1: station outputs and the near ore count as known to the walk; no world → all of the usable stock");
    }

    // 검수 review-k3 G4: a K3 gather step whose goal was cleared outside the plan is passed over (never the plan's stop)
    public static void RunG4()
    {
        var q = new AIPlanQueue(); var st = new K3State();
        var craft = S("craft", "CopperHelm", 1, Anvil); var give = S("give", "CopperHelm", 1, "host");
        q.Set("llm:a#1", new List<PlanStep> { craft, give });
        Program.Check(!K3Flow.PassOver(q), "K3 G4: the craft step itself is not passed over (its lost goal stops the plan as before)");
        var g = K3Flow.Put(q, st, craft, OreShort()[0], "K3|k#0", "llm:a#1", "기억 5,5", 0f, 0);
        bool pass = K3Flow.PassOver(q);
        Program.Check(pass && K3Flow.Ends(st, q) && !AIPlanRules.StepDone("goal_lost"), "K3 G4: the K3 gather step now → passed over, its end noted as not done (fail)");
        Program.Check(K3Rule.EndOf(false, "goal_lost: 목표가 계획 밖에서 지워짐") == "fail", "K3 G4: the record's end is 'fail'");
        st.Running = null; q.Advance();
        Program.Check(ReferenceEquals(q.Current, craft) && q.Active && q.StoppedAt == null, "K3 G4: the blocked craft step is next, the plan still running (no stopped plan, no give-first)");
        Program.Check(!K3Flow.PassOver(null) && !K3Flow.PassOver(new AIPlanQueue()), "K3 G4: no plan → nothing");
    }

    // 검수 참고 R7 · R8: two ores short — the second round goes for the ore not gathered yet; a step.stop end is written 'upper_stop'
    public static void RunR78()
    {
        var two = new List<K3ShortRow> { new K3ShortRow { Item = "CopperBar", Missing = 2, Raw = "CopperOre", Per = 1, RawNeed = 2, Smelted = true },
                                         new K3ShortRow { Item = "TinBar", Missing = 1, Raw = "TinOre", Per = 1, RawNeed = 1, Smelted = true } };
        var st = new K3State(); var q = new AIPlanQueue(); var craft = S("craft", "BronzeHelm", 1, Anvil);
        q.Set("llm:a#1", new List<PlanStep> { craft });
        var f0 = Base(two); f0.Gathered = st.Gathered(craft);
        var g = K3Flow.Put(q, st, craft, f0.Target, "K3|k#0", "llm:a#1", "", 0f, 0);
        st.Running = null; q.Advance();
        var f1 = Base(two); f1.Round = st.Round(craft); f1.Gathered = st.Gathered(craft);
        Program.Check(f0.Target.Raw == "CopperOre" && g.Item == "CopperOre" && f1.Target.Raw == "TinOre" && K3Rule.Pre(f1).Verdict == K3Verdict.Read,
            "K3 R7: copper and tin short — round 0 gathers CopperOre, blocked again round 1 goes for TinOre (not copper again)");
        var f2 = Base(new List<K3ShortRow> { two[0] }); f2.Gathered = st.Gathered(craft);
        Program.Check(f2.Target.Raw == "CopperOre", "K3 R7: only copper still short → copper again (all ores gathered once: the first)");
        Program.Check(K3Rule.EndOf(true, "위쪽 LLM이 이 단계를 끝냄(step.stop)") == "upper_stop" && K3Rule.EndOf(true, AIGatherHand.MaxSecondsText(240, 1, 2)) == "timeout",
            "K3 R8: a gather the upper LLM ended with step.stop is written 'upper_stop' (not 'enough')");
    }

    static bool Balanced(string s)
    {
        int d = 0; bool str = false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (str) { if (c == '\\') i++; else if (c == '"') str = false; continue; }
            if (c == '"') str = true; else if (c == '{' || c == '[') d++; else if (c == '}' || c == ']') { d--; if (d < 0) return false; }
        }
        return d == 0 && !str;
    }
}
