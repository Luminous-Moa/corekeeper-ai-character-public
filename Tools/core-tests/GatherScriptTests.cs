// GS: the gather script's rules (채집 스크립트 2026-11-11, Core/AIGatherScript.cs) — one block per rule, the self-recovery
// ladder, the hysteresis, the seeded weighted pick, and dispatch while the gather rules are in charge.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class GatherScriptTests
{
    static string Src(string f) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f));
    static readonly GatherScriptParams P = GatherScriptParams.Default;
    // 채집 동선 2026-11-11: the choosing as it was before the route order (weighted draw within SimilarTiles, a failed or
    // gainless target left out at once) — the blocks below that check exactly that run with it; the route order is GRO
    static readonly GatherScriptParams PO = new GatherScriptParams { RouteOrder = false };

    static GatherRow Row(string kind, string key, bool progress = false, float dist = 1f, int tx = 0, int ty = 0, string item = "CopperOre")
        => new GatherRow { Kind = kind, Key = key, Progress = progress, Dist = dist, ExKey = GatherScriptState.ExKeyOf(kind, key, item, tx, ty), X = tx, Y = ty, HasPos = kind == "mine" || kind == "dig" || kind == "gather_group" || kind == "pickup" };
    static GatherRow Mine(int x, int y, float dist) => Row("mine", $"mine:{x},{y}", true, dist, x, y);
    static GatherRow Group(int x, int y, float dist, int n) { var r = Row("gather_group", $"gather:mine:{x},{y}|mine:{x + 1},{y}", true, dist, x, y); r.Group = n; return r; }
    static GatherRow Remembered(int x, int y, float dist) { var r = Row("dig", $"dig:{x},{y}", true, dist, x, y); r.Remembered = true; return r; }
    static GatherRow Exit(int x, int y, bool isNew, int path = 5, string kind = "explore")
    { var r = Row(kind, $"travel:area:1:{x},{y}", false, 3f, x, y); r.ExitMark = isNew ? AIExploreJudge.ExitNew : AIExploreJudge.ExitKnown; r.Path = path; return r; }
    static GatherRow Dig(int x, int y, bool isNew) { var r = Row("dig", $"dig:{x},{y}", false, 6f, x, y); r.DigMark = isNew ? AIExploreJudge.DigNew : AIExploreJudge.DigOut; r.DigOut = !isNew; return r; }
    static GatherRow Eat(string id, bool heal) { var r = Row("eat", "eat:" + id); r.Heal = heal; return r; }
    static GatherRow Cont(string key) => Row("continue", key);
    static GatherFacts F(float now, int hp = 100, int hunger = 80, float enemy = -1f, int have = 0, int seen = 100, string running = "", float x = 0f, float y = 0f)
        => new GatherFacts { Now = now, Hp = hp, MaxHp = 100, Hunger = hunger, EnemyDist = enemy, GoalCount = have, SeenCells = seen, RunningKey = running, X = x, Y = y };
    static string K(List<GatherRow> rows, GatherPick p) => p.Index < 0 ? "none" : rows[p.Index].Key;

    public static void Run()
    {
        Order(); Weighted(); Danger(); Eating(); Hold(); Failures(); Stall(); Replan(); Keys(); Wiring(); Review1(); Live1(); Live2(); Live3Loop(); Live3Fight(); Play2Explosive();
        HaveDrop();   // 채집 얻음 셈 (have-fix, 2026-11-13)
        Stage2BlindAndPreferDig();
        ToolShortBlock();   // R5t
        TripStopZoneRestAndFogHint();
    }

    // R5t: the step ends blocked when no goal target is left to take and the main goal's targets left are ones the tool cannot break
    static void ToolShortBlock()
    {
        GatherFacts T(bool toolShort) { var f = F(0f); f.ToolShort = toolShort; return f; }
        var vis = new List<GatherRow> { Mine(1, 0, 1f) };
        var p9 = new GatherScriptState(1).Decide(vis, T(true), P);
        Program.Check(!p9.Blocked && p9.Rule == "R6a-보이는대상", $"GS-R5t-9: a visible goal target is taken with the tool short ({p9.Rule})");
        var exits = new List<GatherRow> { Exit(5, 5, true) };
        var p10 = new GatherScriptState(1).Decide(exits, T(true), P);
        Program.Check(p10.Blocked && p10.Rule == "R5t-도구부족막힘" && !p10.Replan && p10.Index < 0,
            $"GS-R5t-10: no goal target and the tool short — the step ends blocked before exploring, no request upward ({p10.Rule}, replan={p10.Replan})");
        var p11 = new GatherScriptState(1).Decide(exits, T(false), P);
        Program.Check(!p11.Blocked && p11.Rule != "R5t-도구부족막힘", $"GS-R5t-11: no goal target, the tool not short — explores as before ({p11.Rule})");
        // 12. goal targets only resting are targets: going on past the count, near an enemy, left out after a failure, a resume row
        var fMore = T(true); fMore.More = true;
        var pMore = new GatherScriptState(1).Decide(exits, fMore, P);
        var near = Mine(1, 0, 1f); near.EnemyDist = 1f; near.OneHitEnemy = true;
        var pNear = new GatherScriptState(1).Decide(new List<GatherRow> { near, Exit(5, 5, true) }, T(true), P);
        var stOut = new GatherScriptState(1); var left = Mine(2, 0, 2f); stOut.Leave(left.ExKey, 60f, "failed", 0f);
        var pOut = stOut.Decide(new List<GatherRow> { left, Exit(5, 5, true) }, T(true), P);
        var pResume = new GatherScriptState(1).Decide(new List<GatherRow> { Row("expedition_resume", "resume:1", true), Exit(5, 5, true) }, T(true), P);
        Program.Check(!pMore.Blocked && !pNear.Blocked && !pOut.Blocked && !pResume.Blocked,
            $"GS-R5t-12: not blocked while going on past the count ({pMore.Rule}), with a goal target near an enemy ({pNear.Rule}), left out for a while ({pOut.Rule}), or a resume row ({pResume.Rule})");
        // a remembered goal target the hand rules' Q1 puts off (line 1: the tool's durability 20 < the 60 hits of its way) is still a target:
        // not blocked; with the durability for it (400) it is taken (R6b); with no such target the same look ends blocked
        GatherRow Far() => new GatherRow { Kind = "dig", Key = "dig:0,90", ExKey = "dig:0,90", Progress = true, Remembered = true, HasPos = true, X = 0, Y = 90, Walk = 100, Walls = 10, Hits = 60, Dist = 100f, Seen = "1분_전" };
        GatherFacts D(int dur) { var f = T(true); f.PickDur = dur; f.PickSpare = 0; f.BagEmpty = 20; f.GoalLeft = 5; f.HandQ2 = true; return f; }
        var pNo = new GatherScriptState(1).Decide(new List<GatherRow> { Far(), Row("wait", "wait") }, D(20), P);
        var pYes = new GatherScriptState(1).Decide(new List<GatherRow> { Far(), Row("wait", "wait") }, D(400), P);
        var pNone = new GatherScriptState(1).Decide(new List<GatherRow> { Row("wait", "wait") }, D(20), P);
        Program.Check(!pNo.Blocked && pNo.Rule != "R6b-기억한대상" && pNo.Why.Contains("캐는 도구 내구로 뺀 대상 1개") && pYes.Rule == "R6b-기억한대상" && pNone.Blocked,
            $"GS-R5t-12c: Q1 line 1 'no' (durability 20 < 60 hits) leaves the target out but not blocked ({pNo.Rule}: {pNo.Why}); durability 400 takes it ({pYes.Rule}); none: blocked ({pNone.Rule})");
        // a goal step to prepare while the targets rest (targetsOk false: R6p is not taken then) is not a block either
        var stRest = new GatherScriptState(1); stRest.SkipTargetsUntil = 100f;
        var pPrep = stRest.Decide(new List<GatherRow> { Row("craft", "craft:CopperMiningPick", true), Exit(5, 5, true) }, T(true), P);
        var stRest2 = new GatherScriptState(1); stRest2.SkipTargetsUntil = 100f;
        var pNoPrep = stRest2.Decide(new List<GatherRow> { Exit(5, 5, true) }, T(true), P);
        Program.Check(!pPrep.Blocked && pNoPrep.Blocked, $"GS-R5t-12d: a goal step to prepare keeps R5t off while the targets rest ({pPrep.Rule}); without one, blocked ({pNoPrep.Rule})");
        string core = Src(Path.Combine("Core", "AIGatherScript.cs"));
        int count = core.IndexOf("int progressTargets = 0;", StringComparison.Ordinal), q1 = core.IndexOf("stepNote += HandQ1(", StringComparison.Ordinal);
        int usableLoop = core.IndexOf("if (!r.Progress || !Usable(r) || r.DigMark != 0 || r.ExitMark != 0) continue;", StringComparison.Ordinal);
        Program.Check(count > 0 && count < usableLoop && count < q1 && core.Contains("if (pick.Blocked) return pick;"),
            "GS-R5t-12b: the goal targets are counted before the leave-outs and Q1; a blocked pick skips the request upward");
    }

    // 채집 얻음 셈 (have-fix 2026-11-13; have-drop.md): the goal count is the sum of the step's item and the materials the
    // build wants now — a material no longer short leaves it (live14 N1: copper 0 + wood 4 = 4 → 0 with more wood in the
    // bag). The look's 'gain' and a target end's 'gained' read the items one by one (GoalHave): leaving is no loss, coming
    // in is no gain, a rise is a gain also at the look its item leaves.
    const int Cu = 101, Wd = 202;   // CopperOre, Wood (any two item ids)
    static GatherFacts Bag(GatherFacts f, int cu, int wood, bool woodCounted)
    {
        f.GoalBag = new Dictionary<int, int> { { Cu, cu }, { Wd, wood } };
        f.GoalItems = woodCounted ? new[] { Cu, Wd } : new[] { Cu };
        f.GoalCount = cu + (woodCounted ? wood : 0);   // the sum as the wiring writes it (have=); not read for 'gained'
        return f;
    }
    static void HaveDrop()
    {
        var rows = new List<GatherRow> { Mine(1, 0, 1f), Mine(2, 0, 1.5f) };
        // 1. the wood stops being short (leaves the set, sum 4 → 1) while a copper ore comes in: the mine that ended 'done' gained
        var st = new GatherScriptState(1);
        var p = st.Decide(rows, Bag(F(0), 0, 4, true), PO); string first = K(rows, p);
        st.NoteEnd(first, 0, "", 3, PO); st.FailsInRow = 2;
        p = st.Decide(rows, Bag(F(3.1f), 1, 4, false), PO);
        Program.Check(first == "mine:1,0" && !st.Excluded(first, 3.1f) && st.DoneNoGain == 0 && st.FailsInRow == 0 && K(rows, p) == first,
            $"GS-have: the wood leaves the counted set and a copper ore is got — the target that ended 'done' gained (not left out as '끝났지만 얻은 것 없음', the look's gain clears the failures): excluded={st.ExcludedCount(3.1f)} {st.ExcludedText(3.1f, 64)} fails={st.FailsInRow} pick={K(rows, p)}");
        // 2. a root bundle: the wood rises 4 → 8 and stops being short at the look after its end — gained (the sum fell 4 → 0)
        var root = new List<GatherRow> { Row("root", "root:1,0", true, 1f, 1, 0, "Wood"), Mine(5, 0, 5f) };
        st = new GatherScriptState(1);
        p = st.Decide(root, Bag(F(0), 0, 4, true), PO); first = K(root, p);
        st.NoteEnd(first, 0, "", 3, PO);
        p = st.Decide(root, Bag(F(3.1f), 0, 8, false), PO);
        Program.Check(first == "root:1,0" && !st.Excluded(first, 3.1f) && st.DoneNoGain == 0,
            $"GS-have: a root bundle that took the wood 4 → 8, the wood no longer short at the next look — gained, not left out: excluded={st.ExcludedCount(3.1f)} {st.ExcludedText(3.1f, 64)}");
        // 3. a material only leaving (no end): no gain and nothing left out; one coming in with some in the bag: no gain
        st = new GatherScriptState(1);
        p = st.Decide(rows, Bag(F(0), 0, 4, true), PO); first = K(rows, p);
        st.FailsInRow = 2;
        p = st.Decide(rows, Bag(F(0.6f), 0, 4, false), PO);
        bool leave = st.FailsInRow == 2 && st.ExcludedCount(0.6f) == 0 && K(rows, p) == first;
        p = st.Decide(rows, Bag(F(1.2f), 0, 6, true), PO);
        bool come = st.FailsInRow == 2 && st.ExcludedCount(1.2f) == 0;
        Program.Check(leave && come, $"GS-have: the wood only leaving the set is no gain (failures {st.FailsInRow} kept) and leaves nothing out; wood counted again with 6 in the bag is no gain either (the sum 0 → 6 was one): leave={leave} come={come}");
        // … and a target that ends with no item risen, the wood only having left, is left out as before (leaving made it neither better nor worse)
        st = new GatherScriptState(1);
        p = st.Decide(rows, Bag(F(0), 0, 4, true), PO); first = K(rows, p);
        p = st.Decide(rows, Bag(F(0.6f), 0, 4, false), PO);
        st.NoteEnd(first, 0, "", 2f, PO);
        p = st.Decide(rows, Bag(F(2.1f), 0, 4, false), PO);
        Program.Check(st.Excluded(first, 2.1f) && st.ExcludedText(2.1f, 64).Contains("끝났지만 얻은 것 없음"),
            $"GS-have: a target that ends with no item risen is '끝났지만 얻은 것 없음' as before, whatever left the set: {st.ExcludedText(2.1f, 64)}");
        // 4. without the table (GatherFacts.GoalBag null) the one number is read as before
        Program.Check(GoalHave.OfCount(4).RiseTo(new GatherFacts { GoalCount = 5 }) == 1 && GoalHave.OfCount(4).RiseTo(new GatherFacts { GoalCount = 3 }) == 0
            && GoalHave.Of(Bag(new GatherFacts(), 0, 4, true)).RiseTo(Bag(new GatherFacts(), 1, 4, false)) == 1
            && GoalHave.Of(Bag(new GatherFacts(), 0, 4, true)).RiseTo(Bag(new GatherFacts(), 0, 9, true)) == 5
            && GoalHave.Of(Bag(new GatherFacts(), 0, 4, false)).RiseTo(Bag(new GatherFacts(), 0, 9, true)) == 0,
            "GS-have: GoalHave — the one number as before; an item that left is read from the bag; a rise of a counted item counts; an item counted only later does not");
        // 검수 review-have 고치면 좋음 3: a look without the table (a failed bag read) and one with it — the sums, not 0
        var mixMax = GoalHave.Of(new GatherFacts { GoalCount = 2 }); int mx1 = mixMax.RiseOverMost(Bag(new GatherFacts(), 3, 0, true)), mx2 = mixMax.RiseOverMost(Bag(new GatherFacts(), 4, 0, true));
        Program.Check(GoalHave.OfCount(0).RiseTo(Bag(new GatherFacts(), 3, 0, true)) == 3 && GoalHave.Of(Bag(new GatherFacts(), 3, 0, true)).RiseTo(new GatherFacts { GoalCount = 5 }) == 2
            && GoalHave.Of(Bag(new GatherFacts(), 3, 0, true)).RiseTo(new GatherFacts { GoalCount = 2 }) == 0 && mx1 == 1 && mx2 == 1,
            $"GS-have: facts with and without the table mixed — compared by their sums (0 → 3: 3, 3 → 5: 2, 3 → 2: 0), the most then goes on item by item ({mx1}, {mx2})");
        // 5. the state's look reads the same: a gain clears the failures in a row, a look without one keeps them
        var stGain = new GatherScriptState(1); stGain.Decide(rows, Bag(F(0), 0, 4, true), PO); stGain.FailsInRow = 2; stGain.Decide(rows, Bag(F(0.6f), 1, 4, false), PO);
        var stNone = new GatherScriptState(1); stNone.Decide(rows, Bag(F(0), 0, 4, false), PO); stNone.FailsInRow = 2; stNone.Decide(rows, Bag(F(0.6f), 0, 9, true), PO);
        Program.Check(stGain.FailsInRow == 0 && stNone.FailsInRow == 2,
            $"GS-have: the state's look — a copper ore after the wood left is a gain, wood coming into the set is not (failures {stGain.FailsInRow}, {stNone.FailsInRow})");
        string src = Src("AIBrain.GatherScript.cs");
        Program.Check(src.Contains("f.GoalBag = goalBag; f.GoalItems = goalItems;") && src.Contains("foreach (var kv in inv) goalBag[(int)kv.Key] = kv.Value;"),
            "GS-have wiring: the facts carry the whole bag and the counted items (the step's item and the wanted materials)");
    }

    // 사용자 플레이 2 (down-cause-investigation.md 3절, 쓰러짐 2·3): R6a picked a dig to a visible copper ore whose way was
    // [WallDirtBlock 2, WallNaturalExplosiveBlock 1], broke the explosive wall and walked into it — down 0.4 s later
    static void Play2Explosive()
    {
        GatherRow Boom(GatherRow r) { r.Explosive = true; return r; }
        var viaBoom = Boom(Row("dig", "dig:-19,61", true, 2f, -19, 61)); viaBoom.Walk = 3; viaBoom.Walls = 3;
        var rows = new List<GatherRow> { viaBoom, Mine(-25, 58, 9f), Remembered(-60, 40, 45f), Row("wait", "wait") };
        var st = new GatherScriptState(1);
        var p = st.Decide(rows, F(0, x: -19, y: 59), P);
        Program.Check(K(rows, p) == "mine:-25,58" && p.Rule == "R6a-보이는대상" && p.Why.Contains("폭발성 벽을 부수는 길·벽이라 뺀 선택지 1개"),
            "play 2: a visible ore whose way breaks an explosive wall is not picked although it is the nearest — the next visible one is: " + K(rows, p) + " / " + p.Why);
        rows = new List<GatherRow> { viaBoom, Boom(Mine(-20, 63, 3f)), Remembered(-60, 40, 45f), Row("wait", "wait") };
        p = new GatherScriptState(1).Decide(rows, F(0, x: -19, y: 59), P);
        Program.Check(K(rows, p) == "dig:-60,40" && p.Rule == "R6b-기억한대상", "play 2: with every visible target behind / on an explosive wall the remembered one is taken: " + K(rows, p));
        rows = new List<GatherRow> { viaBoom, Exit(-30, 60, true, 4), Row("wait", "wait") };
        p = new GatherScriptState(1).Decide(rows, F(0, x: -19, y: 59), P);
        Program.Check(p.Rule == "R6c-걸어서새곳", "play 2: with only such a target, the script looks for new ground (as with nothing to mine): " + p.Rule);
        // the dig whose way, planned again at its start, breaks an explosive wall is refused (TunnelSkill.NoExplosive): left out at once
        st = new GatherScriptState(1);
        var plain = Row("dig", "dig:-19,61", true, 2f, -19, 61);
        rows = new List<GatherRow> { plain, Mine(-25, 58, 6f), Row("wait", "wait") };
        p = st.Decide(rows, F(0, x: -19, y: 59), P);
        bool first = K(rows, p) == "dig:-19,61";
        st.NoteEnd("dig:-19,61", 1, AIExploreJudge.ExplosiveStopText + " · 벽 0개 뚫음 · 가방 변화 없음", 0.3f, P);
        p = st.Decide(rows, F(0.5f, x: -19, y: 59), P);
        Program.Check(first && K(rows, p) == "mine:-25,58" && st.Excluded("dig:-19,61", 30f) && st.Retries == 0, "play 2: a dig refused for an explosive wall on its way is left out at once, not tried again: " + K(rows, p));
        string gsrc = Src("AIBrain.GatherScript.cs"), act = Src("AIActions.cs"), cand = Src("AIBrain.Candidates.cs"), tun = Src("AITunnelSkill.cs");
        Program.Check(gsrc.Contains("if (t.kind == \"dig\" && t.exploreDig == 0 && t.digExplosive || (t.kind == \"mine\" || t.kind == \"gather_group\") && t.explosiveWall) r.Explosive = true;") && !gsrc.Contains("AIWallRisk.Note")
            && cand.Contains("string risk = AIWallRisk.RouteText(plan, p => p.RiskText(server));") && cand.Contains("c.digExplosive = risk != \"\";")   /* 폭발 벽 2차 C4: a way round explosive walls first (risk "" then) */ && AIWallRisk.Text(true) == " " + AIWallRisk.Note,
            "play 2 wiring: a dig / mine / gather group choice whose explosive field the build set is marked for the script (검수 1 S2: the group too), never from its words");
        Program.Check(act.Contains("NoExplosive = c.exploreDig != 0 || AIBrain.GatherScriptGoal, MaxFills = c.digMaxFills }")
            && tun.Contains("if (NoExplosive && AIExploreJudge.RouteRefused(plan.RiskText(server)))"),
            "play 2 wiring: under a gather step a dig refuses a route through an explosive wall at its start and each replan");
        // 검수 1 S3: the request upward says why the visible targets were not taken
        rows = new List<GatherRow> { viaBoom, Boom(Mine(-20, 63, 3f)), Row("wait", "wait") };
        p = new GatherScriptState(1).Decide(rows, F(0, x: -19, y: 59), P);
        Program.Check(p.Replan && p.Nothing && p.ReplanReason.Contains("목표 대상 2개는 가는 길이나 그 벽에 폭발성 벽이 있어 고르지 않음."),
            "play 2: with only targets behind / on an explosive wall the request upward says so: " + p.ReplanReason);
        p = new GatherScriptState(1).Decide(new List<GatherRow> { Row("wait", "wait") }, F(0), P);
        Program.Check(p.Replan && !p.ReplanReason.Contains("폭발성 벽"), "play 2: without such targets the request upward has no explosive-wall sentence");
    }

    // 실기 3 (live-result-3.md 고칠 것 4): C2 t=2564~2566 — after a fight at health 26/109 the copper 3-8 tiles away was left out
    // 60 s as "방금 싸운 자리 근처" and a remembered ore 90 tiles away was taken (DECISION #1139)
    static void Live3Fight()
    {
        List<GatherRow> Field(bool fight, bool food = true)
        {
            var l = new List<GatherRow>();
            foreach (var (x, y, d) in new[] { (-36, 31, 3f), (-39, 35, 5f), (-36, 39, 8f), (-44, 37, 7f) }) { var m = Mine(x, y, d); m.FightDist = fight ? d : -1f; l.Add(m); }
            var far = Remembered(-90, 105, 90f); far.FightDist = fight ? 90f : -1f; l.Add(far);
            if (food) l.Add(Eat("Mushroom", true)); l.Add(Row("wait", "wait"));
            return l;
        }
        var st = new GatherScriptState(1);
        var rows = Field(true);
        var p = st.Decide(rows, F(0, hp: 26), P);   // eats first; the fight place's targets are left out meanwhile
        bool outAtLow = st.Excluded("mine:-36,31", 1f) && st.ExcludedText(1f).Contains("방금 싸운 자리 근처");
        p = st.Decide(rows, F(1.5f, hp: 31), P);
        string atLow = K(rows, p);
        rows = Field(false, false);   // 15 s on the fight window is over; health back above the danger state (50 %), no food left
        p = st.Decide(rows, F(20f, hp: 55), P);
        Program.Check(outAtLow && atLow == "wait" && p.Rule == "R6a-보이는대상" && K(rows, p) == "mine:-36,31" && !st.Excluded("mine:-36,31", 20.1f),
            $"live 3: the fight place's leave-outs end with the danger state — at health 55/100 the copper 3 tiles away is mined (in the danger state: {atLow}; after: {K(rows, p)} by {p.Rule})");
        // still in the danger state (health between the start 30 % and the end 50 %): kept out as before
        st = new GatherScriptState(1);
        rows = Field(true);
        st.Decide(rows, F(0, hp: 26), P);
        p = st.Decide(Field(false, false), F(20f, hp: 45), P);
        Program.Check(K(rows, p) == "dig:-90,105" && st.Excluded("mine:-36,31", 20.1f), "live 3: while the danger state lasts (health 45 %) the fight place stays left out: " + K(rows, p));
        // another leave-out of the same target (a failure) is not lifted with it
        st = new GatherScriptState(1);
        var one = new List<GatherRow> { Mine(3, 0, 3f), Remembered(60, 0, 60f), Row("wait", "wait") };
        st.Decide(one, F(0), P); st.NoteEnd("mine:3,0", 1, "도구 부족", 0.5f, P);
        one[0].FightDist = 2f; st.Decide(one, F(1f, hp: 20), P);
        one[0].FightDist = -1f; st.Decide(one, F(10f, hp: 60), P);
        Program.Check(st.Excluded("mine:3,0", 11f) && st.ExcludedText(11f).Contains("실패"), "live 3: a target left out for its own failure stays out when the danger state ends: " + st.ExcludedText(11f));
        string gsrc = Src("AIBrain.GatherScript.cs");
        Program.Check(gsrc.Contains("if (now - run.FightAt < 15f && AICombatChoices.AllKilledAt < run.FightAt - 1f) r.FightDist ="),
            "live 3 wiring: a fight that ended on '모두 처치' (every foe of it seen dead) leaves no fight place (C2 #22 ended so)");
    }

    // 실기 3 (live-result-3.md 고칠 것 1): B3 t=689~750 — the exits (-45,124) (-46,123) (-46,124) (-45,123) of three small spaces
    // side by side picked in turn every 0.4 s (DECISION #200…#309), the body within 2 tiles, a dig to new ground on offer
    static void Live3Loop()
    {
        var ex = new[] { (-45, 123), (-45, 124), (-46, 123), (-46, 124) };
        var st = new GatherScriptState(1); int picks = 0; float leftAt = -1; GatherPick p = null; string after = "";
        for (int i = 0; i < 150 && leftAt < 0; i++)
        {
            float t = 700f + i * 0.4f; var e = ex[i % 4];
            var rows = new List<GatherRow> { Cont("travel:area:1"), Exit(e.Item1, e.Item2, true, 3, "travel_turn"), Dig(-40, 139, true) };
            rows[1].Key = $"travel:turn:101:146#101#{i}:{e.Item1},{e.Item2}";
            p = st.Decide(rows, F(t, running: i == 0 ? "" : "travel:area:1", x: -45.5f + (i % 2), y: 123.5f + (i % 3) * 0.5f, seen: 100), P);
            if (rows[p.Index].Kind == "travel_turn") picks++; else { leftAt = t - 700f; after = p.Rule; }
            if (i == 0) st.CommitRunKey = "travel:area:1";
        }
        bool allOut = ex.All(e => st.Excluded($"exit:{e.Item1},{e.Item2}", 700f + leftAt + 100f));
        Program.Check(leftAt >= 0 && picks <= 2 * ex.Length && after == "R6d-파서새곳" && allOut && st.StallSteps == 1 && st.PreferDig && p.Why.Contains("번갈아 골랐는데") && p.Why.Contains("출구 4곳"),
            $"live 3: four exits picked in turn are a wander too (left after {picks} picks / {leftAt:F1} s, was 134 picks in 61 s): all four left out {P.LoopExcludeSeconds} s, digging next ({after}) / " + (p?.Why ?? ""));
        // not a wander: eight different exits of one small place, each picked once (nothing gone back to)
        st = new GatherScriptState(1);
        for (int i = 0; i < 8; i++) { var rows = new List<GatherRow> { Exit(-50 + i, 120 + (i % 2), true, 3, "travel_turn"), Dig(-40, 139, true) }; p = st.Decide(rows, F(i * 0.5f, x: -47 + (i % 3), y: 121, seen: 100), P); }
        Program.Check(st.StallSteps == 0 && p.Rule == "R6c-걸어서새곳", "live 3: eight different exits in a small place, each once, are no wander: " + p.Rule);
        // not a wander: the four exits in turn while the body goes on (13 tiles a pick)
        st = new GatherScriptState(1);
        for (int i = 0; i < 12; i++) { var e = ex[i % 4]; var rows = new List<GatherRow> { Exit(e.Item1, e.Item2, true, 3, "travel_turn"), Dig(-40, 139, true) }; p = st.Decide(rows, F(i * 0.5f, x: i * 13f, seen: 100), P); }
        Program.Check(st.StallSteps == 0 && p.Rule == "R6c-걸어서새곳", "live 3: exits in turn while the body moves far along are no wander");
    }

    // R6a → R6b → R6p → R6c → R6d → R6e → R6f: the first that has something wins
    static void Order()
    {
        var all = new List<GatherRow> { Row("stop_action", "control:stop"), Row("wait", "wait", true), Exit(9, 0, false), Dig(4, 4, false), Dig(5, 5, true), Exit(8, 0, true, 9), Exit(7, 0, true, 4),
            Row("craft", "craft:CopperPickaxe", true), Remembered(30, 0, 30f), Mine(2, 0, 2f) };
        var st = new GatherScriptState(7);
        var p = st.Decide(all, F(0), P);
        Program.Check(p.Rule == "R6a-보이는대상" && K(all, p) == "mine:2,0" && st.CommitCat == GatherScriptState.CatTarget, "R6a: a visible goal target wins over a remembered one, a preparation step, exits and digs: " + p.Rule + " " + K(all, p));
        all.RemoveAt(all.Count - 1);
        p = new GatherScriptState(7).Decide(all, F(0), P);
        Program.Check(p.Rule == "R6b-기억한대상" && K(all, p) == "dig:30,0" && p.Tier == "remembered", "R6b: no visible target → the remembered one: " + p.Rule);
        all.RemoveAt(all.Count - 1);
        p = new GatherScriptState(7).Decide(all, F(0), P);
        Program.Check(p.Rule == "R6p-목표준비" && K(all, p) == "craft:CopperPickaxe", "R6p: no target → the goal step of another kind the build offers (never a control entry, though marked progress): " + p.Rule + " " + K(all, p));
        all.RemoveAt(all.Count - 1);
        p = new GatherScriptState(7).Decide(all, F(0), P);
        Program.Check(p.Rule == "R6c-걸어서새곳" && K(all, p) == "travel:area:1:7,0" && st.CommitCat != "", "R6c: no target → the walking exit to new ground, the one with the shortest way (4 < 9): " + p.Rule + " " + K(all, p));
        all.RemoveAll(r => r.ExitMark == AIExploreJudge.ExitNew);
        p = new GatherScriptState(7).Decide(all, F(0), P);
        Program.Check(p.Rule == "R6d-파서새곳" && K(all, p) == "dig:5,5", "R6d: no new ground on foot → dig to new ground (before the way out to known ground): " + p.Rule + " " + K(all, p));
        all.RemoveAll(r => r.DigMark == AIExploreJudge.DigNew);
        p = new GatherScriptState(7).Decide(all, F(0), P);
        Program.Check(p.Rule == "R6e-파서나감" && K(all, p) == "dig:4,4", "R6e: no new ground at all → the way out through walls: " + p.Rule);
        all.RemoveAll(r => r.DigMark != 0);
        var st2 = new GatherScriptState(7);
        p = st2.Decide(all, F(0), P);
        Program.Check(p.Rule == "R6f-가본출구" && K(all, p) == "travel:area:1:9,0" && !p.Replan && !p.Nothing, "R6f: only a known exit left → walked (not yet a request upward): " + p.Rule);
        // a pickup the game pulls in by itself is taken only when nothing else is a target
        var by = Row("pickup", "goto:1,1", true, 1f, 1, 1); by.ComesByItself = true;
        var rows = new List<GatherRow> { by, Mine(6, 0, 6f) };
        p = new GatherScriptState(7).Decide(rows, F(0), P);
        Program.Check(K(rows, p) == "mine:6,0", "R6a: an item that comes in by itself is not walked to while another target is there");
        rows.RemoveAt(1);
        p = new GatherScriptState(7).Decide(rows, F(0), P);
        Program.Check(p.Rule == "R6a-저절로들어올것" && K(rows, p) == "goto:1,1", "R6a: … and taken when it is the only one: " + p.Rule);
        // a control entry is never picked, even alone
        rows = new List<GatherRow> { Row("finish_goal", "finish_goal", true), Row("request_plan", "request_plan", true), Row("stop_action", "control:stop:3") };
        p = new GatherScriptState(7).Decide(rows, F(0), P);
        Program.Check(p.Index < 0 && p.Rule == "R5-할일없음" && p.Nothing && p.Replan, "R5: with only control entries nothing is picked and the upper LLM is asked: " + p.Rule);
    }

    // the seeded weighted pick among targets about as near as the nearest
    static void Weighted()
    {
        var rows = new List<GatherRow> { Mine(1, 0, 4f), Mine(2, 0, 5f), Mine(3, 0, 6.9f), Mine(40, 0, 7.1f) };
        var count = new int[4];
        for (uint seed = 1; seed <= 400; seed++) { var p = new GatherScriptState(seed).Decide(rows, F(0), PO); count[p.Index]++; }
        Program.Check(count[3] == 0 && count[0] > count[1] && count[1] > count[2] && count[2] > 0, $"R6a: among targets within {P.SimilarTiles} tiles of the nearest the nearer weighs more, a farther one is never taken: {string.Join("/", count)}");
        var a = new GatherScriptState(12345); var b = new GatherScriptState(12345); var seqA = new List<int>(); var seqB = new List<int>();
        for (int i = 0; i < 20; i++) { seqA.Add(a.Decide(rows, F(i * 100f), PO).Index); seqB.Add(b.Decide(rows, F(i * 100f), PO).Index); }
        Program.Check(seqA.SequenceEqual(seqB) && seqA.Distinct().Count() > 1, "R6a: the same seed gives the same picks again (and they are not all one target): " + string.Join("", seqA));
        var p1 = new GatherScriptState(99).Decide(rows, F(0), PO);
        Program.Check(p1.Seed == 99 && p1.Draw == 1 && p1.Similar == 3, $"R6a: the pick says its seed, its draw number and how many it chose among: seed {p1.Seed} draw {p1.Draw} similar {p1.Similar}");
        var one = new List<GatherRow> { Mine(1, 0, 4f), Mine(40, 0, 20f) };
        var p2 = new GatherScriptState(99).Decide(one, F(0), PO);
        Program.Check(p2.Index == 0 && p2.Draw == -1 && p2.Similar == 1, "R6a: one target clearly nearest → no draw");
        var grp = new List<GatherRow> { Mine(1, 0, 4f), Group(5, 0, 4f, 6) }; int g = 0;
        for (uint seed = 1; seed <= 300; seed++) if (new GatherScriptState(seed).Decide(grp, F(0), PO).Index == 1) g++;
        Program.Check(g > 170 && g < 230, $"R6a: a group of the same kind weighs {P.GroupWeight} against a single target at the same distance ({g}/300, 200 expected)");
    }

    // R1: retreat from FleeHpStart, the careful state ends at FleeHpEnd; an enemy must be near and a retreat offered
    static void Danger()
    {
        var rows = new List<GatherRow> { Row("retreat", "retreat:0,0"), Row("away", "away:near"), Eat("HeartBerry", true), Mine(2, 0, 2f) };
        var st = new GatherScriptState(1);
        var p = st.Decide(rows, F(0, hp: 30, enemy: 5f), P);
        Program.Check(p.Rule == "R1-위급물러남" && K(rows, p) == "retreat:0,0" && st.Careful, "R1: health 30 % with an enemy 5 tiles away → retreat (before eating and mining): " + p.Rule);
        p = st.Decide(rows, F(10, hp: 45, enemy: 5f), P);
        Program.Check(p.Rule == "R1-위급물러남", "R1 hysteresis: at 45 % (above the start 30 %, below the return 50 %) still retreating: " + p.Rule);
        p = st.Decide(rows, F(20, hp: 50, enemy: 13f), P);
        Program.Check(p.Rule == "R6a-보이는대상" && !st.Careful && !st.Fleeing, "R1 hysteresis: at 50 % with the enemy beyond 12 tiles back to work: " + p.Rule);
        p = new GatherScriptState(1).Decide(rows, F(0, hp: 45, enemy: 5f), P);
        Program.Check(p.Rule == "R6a-보이는대상", "R1: 45 % without having been at 30 % is not danger: " + p.Rule);
        p = new GatherScriptState(1).Decide(rows, F(0, hp: 20, enemy: 12f), P);
        Program.Check(p.Rule == "R3-체력낮아먹음", $"R1: an enemy beyond {P.DangerTiles} tiles is no danger — low health then eats (R3): " + p.Rule);
        var f = F(0, hp: 100, enemy: 4f); f.OneHitNear = true;
        p = new GatherScriptState(1).Decide(rows, f, P);
        Program.Check(p.Rule == "R1-위급물러남" && p.Why.Contains("한 번 맞으면"), "R1: an enemy kind that downed the character in one hit, near → retreat at any health: " + p.Why);
        var noRetreat = new List<GatherRow> { Row("away", "away:near"), Mine(2, 0, 2f) };
        p = new GatherScriptState(1).Decide(noRetreat, F(0, hp: 20, enemy: 3f), P);
        Program.Check(K(noRetreat, p) == "away:near", "R1: no retreat offered → keep away");
        var none = new List<GatherRow> { Mine(2, 0, 2f) };
        p = new GatherScriptState(1).Decide(none, F(0, hp: 20, enemy: 3f), P);
        Program.Check(p.Rule == "R6a-보이는대상", "R1: neither offered → the next rule decides (the fight itself is the combat mode's, not the script's)");
        // a started retreat is kept while the danger lasts, and at least RetreatHoldSeconds
        st = new GatherScriptState(1);
        st.Decide(rows, F(0, hp: 30, enemy: 5f), P);
        var running = new List<GatherRow> { Cont("retreat:0,0"), Row("away", "away:near"), Mine(2, 0, 2f) };
        p = st.Decide(running, F(1, hp: 30, enemy: 5f, running: "retreat:0,0"), P);
        Program.Check(p.Rule == "R1-물러남유지" && running[p.Index].Kind == "continue", "R1: the running retreat goes on while the danger lasts: " + p.Rule);
        p = st.Decide(running, F(2, hp: 30, enemy: -1f, running: "retreat:0,0"), P);
        Program.Check(p.Rule == "R1-물러남유지", $"R1: … and for {P.RetreatHoldSeconds} s after it started, the enemy out of view: " + p.Rule);
        p = st.Decide(running, F(4, hp: 30, enemy: -1f, running: "retreat:0,0"), P);
        Program.Check(p.Rule != "R1-물러남유지", "R1: after that the next rule decides: " + p.Rule);
    }

    // R3 / R4 with their start and stop values
    static void Eating()
    {
        var rows = new List<GatherRow> { Eat("Mushroom", false), Eat("HeartBerry", true), Mine(2, 0, 2f) };
        var st = new GatherScriptState(1);
        var p = st.Decide(rows, F(0, hp: 30), P);
        Program.Check(p.Rule == "R3-체력낮아먹음" && K(rows, p) == "eat:HeartBerry", "R3: health 30 %, no enemy near, a healing food → eat it: " + p.Rule + " " + K(rows, p));
        Program.Check(p.Why.Contains("35% 이하라 위급") && p.Why.Contains("음식 회복 모름") && p.Why.Contains("85% 이상일 때만") && p.Why.Contains("8칸 안 적 없음"), "R3: the emergency's reason says the thresholds (35 %, 85 %, 8 tiles) and the unknown heal: " + p.Why);
        p = st.Decide(rows, F(9, hp: 55), P);
        Program.Check(p.Rule == "R6a-보이는대상", "체력 먹기: no hysteresis any more — at 55 % a food of unknown heal is not eaten (only the emergency eats it): " + p.Rule);
        p = new GatherScriptState(1).Decide(rows, F(0, hp: 36), P);
        Program.Check(p.Rule == "R6a-보이는대상", "R3: 36 % does not start eating (the line is 35 %)");
        p = new GatherScriptState(1).Decide(rows, F(0, hp: 20, enemy: 6f), P);
        Program.Check(p.Rule != "R3-체력낮아먹음", "R3: not with an enemy near (no retreat offered here: the next rule): " + p.Rule);
        st = new GatherScriptState(1);
        p = st.Decide(rows, F(0, hunger: 26), P);
        Program.Check(p.Rule == "R6a-보이는대상", "R4: hunger 26 does not eat");
        p = st.Decide(rows, F(1, hunger: 25), P);
        Program.Check(p.Rule == "R4-배고파먹음" && K(rows, p) == "eat:Mushroom", "R4: hunger 25 → eat (a plain food before a healing one): " + p.Rule + " " + K(rows, p));
        p = st.Decide(rows, F(5, hunger: 29), P);
        Program.Check(p.Rule == "R4-배고파먹음", "R4 hysteresis: goes on at 29 (stop at 30)");
        p = st.Decide(rows, F(9, hunger: 30), P);
        Program.Check(p.Rule == "R6a-보이는대상", "R4 hysteresis: at 30 back to work");
        var noFood = new List<GatherRow> { Mine(2, 0, 2f) };
        p = new GatherScriptState(1).Decide(noFood, F(0, hunger: 5), P);
        Program.Check(p.Rule == "R6a-보이는대상", "R4: hungry with nothing to eat → the work goes on (no standing)");
        // eating is not cut short
        st = new GatherScriptState(1);
        st.Decide(rows, F(0, hunger: 10), P);
        var eating = new List<GatherRow> { Cont("eat:Mushroom"), Eat("HeartBerry", true), Mine(2, 0, 2f) };
        p = st.Decide(eating, F(0.3f, hunger: 10, running: "eat:Mushroom"), P);
        Program.Check(p.Rule == "G-먹는중" && eating[p.Index].Kind == "continue", "G: the running eat is finished: " + p.Rule);
    }

    // G: the minimum hold and the keep rules (no flapping)
    static void Hold()
    {
        var st = new GatherScriptState(1);
        var explore = new List<GatherRow> { Exit(7, 0, true) };
        var p = st.Decide(explore, F(0), P);
        Program.Check(p.Rule == "R6c-걸어서새곳", "hold: start exploring");
        var seeTarget = new List<GatherRow> { Cont("travel:area:1:7,0"), Mine(2, 0, 2f), Exit(9, 0, true) };
        p = st.Decide(seeTarget, F(1, running: "travel:area:1:7,0"), P);
        Program.Check(p.Rule == "G-최소유지" && seeTarget[p.Index].Kind == "continue", $"G: a started exploration is kept {P.MinHoldSeconds} s even with a target in view: " + p.Rule);
        p = st.Decide(seeTarget, F(2.5f, running: "travel:area:1:7,0"), P);
        Program.Check(p.Rule == "R6a-보이는대상" && K(seeTarget, p) == "mine:2,0", "G: after the hold the target in view is taken: " + p.Rule);
        // exploring with nothing to mine: the run goes on, another exit is not started
        st = new GatherScriptState(1);
        st.Decide(explore, F(0), P);
        var noTarget = new List<GatherRow> { Cont("travel:area:1:7,0"), Exit(9, 0, true, 1) };
        p = st.Decide(noTarget, F(8, running: "travel:area:1:7,0", seen: 140), P);
        Program.Check(p.Rule == "R6-탐험계속", "G: an exploration that still has no target goes on (no jump to another exit): " + p.Rule);
        // a gather run goes on whatever else shows
        st = new GatherScriptState(1);
        var two = new List<GatherRow> { Mine(2, 0, 2f) };
        st.Decide(two, F(0), P);
        var mining = new List<GatherRow> { Cont("mine:2,0"), Mine(1, 0, 1f), Exit(7, 0, true) };
        p = st.Decide(mining, F(6, running: "mine:2,0", have: 1), P);
        Program.Check(p.Rule == "R6-하던채집계속", "G: the running gather goes on although a nearer target showed: " + p.Rule);
        // … except a walk to a remembered target when a target comes into view
        st = new GatherScriptState(1);
        var rem = new List<GatherRow> { Remembered(30, 0, 30f) };
        st.Decide(rem, F(0), P);
        var onTheWay = new List<GatherRow> { Cont("dig:30,0"), Mine(3, 0, 3f) };
        p = st.Decide(onTheWay, F(5, running: "dig:30,0", seen: 130), P);
        Program.Check(p.Rule == "R6a-가는길에들름" && K(onTheWay, p) == "mine:3,0", "G: on the way to a remembered target, one in view that is clearly nearer (3 of 30 tiles left) is taken first: " + p.Rule);
        st = new GatherScriptState(1);
        st.Decide(rem, F(0), P);
        var notNear = new List<GatherRow> { Cont("dig:30,0"), Mine(20, 9, 22f) };
        p = st.Decide(notNear, F(5, running: "dig:30,0", seen: 130), P);
        Program.Check(p.Rule == "R6-하던채집계속", "G: … one that is not clearly nearer (22 of 30 tiles left) is not: the trip goes on: " + p.Rule);
        st = new GatherScriptState(1);
        st.Decide(rem, F(0), PO);
        p = st.Decide(notNear, F(5, running: "dig:30,0", seen: 130), PO);
        Program.Check(p.Rule == "R6a-보이는대상", "G: (as it was, RouteOrder off) any target in view ended the trip: " + p.Rule);
        // a running action the script did not start is not held
        p = new GatherScriptState(1).Decide(new List<GatherRow> { Cont("away:12"), Mine(2, 0, 2f) }, F(0, running: "away:12"), P);
        Program.Check(p.Rule == "R6a-보이는대상", "G: an action left by the fight is not held (the script takes the step up again): " + p.Rule);
        // the script was away for a fight: its old commit is not held, the stall clock starts over
        st = new GatherScriptState(1);
        st.Decide(two, F(0), P);
        p = st.Decide(new List<GatherRow> { Cont("away:12"), Mine(2, 0, 2f) }, F(100, running: "away:12"), P);
        Program.Check(p.Rule == "R6a-보이는대상" && st.StallSteps == 0 && !p.Replan, "away: after 100 s without a script look (a fight) no stall is counted: steps " + st.StallSteps);
    }

    // a failed choice is left out and the next tried; MaxTargetTries in a row rest the targets
    static void Failures()
    {
        var rows = new List<GatherRow> { Mine(1, 0, 1f), Mine(20, 0, 9f), Mine(30, 0, 14f), Mine(40, 0, 19f), Exit(7, 0, true) };
        var st = new GatherScriptState(1);
        var p = st.Decide(rows, F(0), PO);
        Program.Check(K(rows, p) == "mine:1,0", "fail: first the nearest");
        st.NoteEnd("mine:1,0", 1, "길 없음", 2, PO);
        p = st.Decide(rows, F(2.1f), PO);
        Program.Check(K(rows, p) == "mine:20,0" && st.Excluded("mine:1,0", 2.1f) && st.FailsInRow == 1 && !p.Replan, "fail: the failed target is left out and the next one tried — no request upward: " + K(rows, p));
        Program.Check(st.Excluded("mine:1,0", 2 + P.FailExcludeSeconds - 1) && !st.Excluded("mine:1,0", 2 + P.FailExcludeSeconds + 1), $"fail: left out for {P.FailExcludeSeconds} s, then offered again");
        st.NoteEnd("mine:20,0", 1, "막힘", 5, PO);
        p = st.Decide(rows, F(5.1f), PO);
        Program.Check(K(rows, p) == "mine:30,0" && st.FailsInRow == 2, "fail: the third target");
        st.NoteEnd("mine:30,0", 1, "막힘", 8, PO);
        p = st.Decide(rows, F(8.1f), PO);
        Program.Check(p.Rule == "R6c-걸어서새곳" && st.StallSteps == 1 && !p.Replan && st.SkipTargetsUntil > 8.1f,
            $"fail: {P.MaxTargetTries} failed targets in a row rest the targets ({P.TargetCoolSeconds} s) and the exploration takes over — still no request upward: " + p.Rule);
        // the script's own failure of a skill it did not start is ignored
        st.NoteEnd("mine:40,0", 1, "x", 9, P);
        Program.Check(!st.Excluded("mine:40,0", 9.1f), "fail: the end of an action the script did not start says nothing");
        // "done" without a gain: not taken again at once; with a gain: nothing left out
        st = new GatherScriptState(1);
        var one = new List<GatherRow> { Mine(1, 0, 1f), Mine(2, 0, 1.5f) };
        p = st.Decide(one, F(0), PO); string first = K(one, p);
        st.NoteEnd(first, 0, "", 3, PO);
        p = st.Decide(one, F(3.1f), PO);
        Program.Check(K(one, p) != first && st.Excluded(first, 3.1f) && !st.Excluded(first, 3.1f + P.DoneExcludeSeconds + 0.1f), $"done without a gain: left out {P.DoneExcludeSeconds} s (the other target is taken)");
        st = new GatherScriptState(1);
        p = st.Decide(one, F(0), P); first = K(one, p);
        st.NoteEnd(first, 0, "", 3, P);
        st.Decide(one, F(3.1f, have: 2), P);
        Program.Check(!st.Excluded(first, 3.1f), "done with a gain: nothing left out");
    }

    // no progress: another target → the targets rest (another exit) → digging → upward
    static void Stall()
    {
        var rows = new List<GatherRow> { Mine(1, 0, 1f), Mine(20, 0, 9f), Exit(7, 0, true, 3), Exit(8, 0, true, 6), Dig(5, 5, true) };
        var st = new GatherScriptState(1);
        var p = st.Decide(rows, F(0), P);
        var run = new List<GatherRow> { Cont("mine:1,0"), Mine(20, 0, 9f), Exit(7, 0, true, 3), Exit(8, 0, true, 6), Dig(5, 5, true) };
        p = st.Decide(run, F(P.StallSeconds - 1, running: "mine:1,0"), P);
        Program.Check(p.Rule == "R6-하던채집계속" && st.StallSteps == 0, $"stall: under {P.StallSeconds} s without progress the run goes on");
        p = st.Decide(run, F(P.StallSeconds + 1, running: "mine:1,0"), P);
        Program.Check(st.StallSteps == 1 && K(run, p) == "mine:20,0" && st.Excluded("mine:1,0", P.StallSeconds + 2) && p.Why.Contains("자체 복구 1단계") && !p.Replan,
            "stall step 1: the choice that brought nothing is left out and another target taken: " + K(run, p) + " / " + p.Why);
        float t = P.StallSeconds * 2 + 5;
        run = new List<GatherRow> { Cont("mine:20,0"), Mine(21, 0, 9f), Exit(7, 0, true, 3), Exit(8, 0, true, 6), Dig(5, 5, true) };
        p = st.Decide(run, F(t, running: "mine:20,0"), P);
        Program.Check(st.StallSteps == 2 && p.Rule == "R6c-걸어서새곳" && K(run, p) == "travel:area:1:7,0" && !p.Replan, "stall step 2: the targets rest and an exit is taken (a target was still offered): " + p.Rule);
        t += P.StallSeconds + 5;
        run = new List<GatherRow> { Cont("travel:area:1:7,0"), Exit(8, 0, true, 6), Dig(5, 5, true) };
        p = st.Decide(run, F(t, running: "travel:area:1:7,0"), P);
        Program.Check(st.StallSteps == 3 && st.PreferDig && p.Rule == "R6d-파서새곳" && !p.Replan, "stall step 3: digging comes before another walking exit: " + p.Rule);
        t += P.StallSeconds + 5;
        run = new List<GatherRow> { Cont("dig:5,5"), Exit(8, 0, true, 6) };
        p = st.Decide(run, F(t, running: "dig:5,5"), P);
        Program.Check(st.StallSteps == 4 && p.Replan && p.Index >= 0 && p.ReplanReason.Contains("스스로 바꿔 본 횟수 4") && p.ReplanReason.Contains("계속 움직임"),
            $"stall: after {P.MaxSelfSteps} steps the upper LLM is asked — with the facts, and the body goes on meanwhile ({p.Rule}): " + p.ReplanReason);
        // progress ends the ladder
        p = st.Decide(run, F(t + 3, running: "travel:area:1:8,0", have: 1), P);
        Program.Check(st.StallSteps == 0 && !st.PreferDig, "stall: a goal item gained → the ladder starts over");
        // the no-progress watch steps the same way (at most one step per StallStepGapSeconds)
        st = new GatherScriptState(1);
        var ex = new List<GatherRow> { Exit(7, 0, false), Exit(8, 0, false), Dig(5, 5, true) };
        st.KnownExitPicks = 0;
        var onlyKnown = new List<GatherRow> { Exit(7, 0, false) };
        st.Decide(onlyKnown, F(0), P);
        var f = F(4, running: "travel:area:1:7,0"); f.WatchStalled = true; f.WatchTravelLike = true;
        p = st.Decide(new List<GatherRow> { Cont("travel:area:1:7,0"), Exit(8, 0, true), Dig(5, 5, true) }, f, P);
        Program.Check(st.StallSteps == 1 && st.PreferDig && p.Rule == "R6d-파서새곳", "watch: exploration moves repeated without progress → dig first: " + p.Rule);
        f = F(6, running: "dig:5,5"); f.WatchStalled = true;
        st.Decide(new List<GatherRow> { Cont("dig:5,5"), Exit(8, 0, true) }, f, P);
        Program.Check(st.StallSteps == 1, $"watch: no second step within {P.StallStepGapSeconds} s");
        // new cells seen is progress for a search; moving alone only restarts the choice's clock
        st = new GatherScriptState(1);
        st.Decide(new List<GatherRow> { Exit(7, 0, true) }, F(0), P);
        for (int i = 1; i <= 6; i++) p = st.Decide(new List<GatherRow> { Cont("travel:area:1:7,0") }, F(i * 10, running: "travel:area:1:7,0", seen: 100 + i * 5), P);
        Program.Check(st.StallSteps == 0 && p.Rule == "R6-탐험계속" && st.WastedSeconds == 0f, "progress: 60 s of walking that keeps showing new cells is no stall and no wasted time");
        // nothing gained and nothing new for GlobalStallSeconds, although choices alternate: used up → upward
        st = new GatherScriptState(1);
        var ab = new List<GatherRow> { Mine(1, 0, 1f), Mine(2, 0, 1.2f) }; GatherPick last = null; bool asked = false; float askedAt = 0; int waits = 0;
        for (int i = 0; i < 60 && !asked; i++)
        {
            last = st.Decide(ab, F(i * 4f), P);
            if (last.Replan) { asked = true; askedAt = i * 4f; }
            if (last.Index >= 0) st.NoteEnd(ab[last.Index].Key, 0, "", i * 4f + 3f, P); else if (!last.Replan) waits++;
        }
        Program.Check(asked && askedAt >= 60 && askedAt < P.GlobalStallSeconds + 10 && waits > 0, $"global: targets that end done in turn without a gain are waited for while left out ({waits} looks, no request), then asked upward — after the steps for done-without-a-gain or {P.GlobalStallSeconds} s at the latest (at {askedAt})");
    }

    // R5: nothing to do → upward once per gap, not while an answer is on the way; the body does not stand when it can walk
    static void Replan()
    {
        var st = new GatherScriptState(1);
        var known = new List<GatherRow> { Exit(7, 0, false), Exit(8, 0, false), Row("wait", "wait") };
        GatherPick p = null;
        for (int i = 0; i < P.KnownExitTries; i++) { p = st.Decide(known, F(i), P); Program.Check(p.Rule == "R6f-가본출구" && !p.Replan, $"R6f: known exit {i + 1} of {P.KnownExitTries} without a request upward"); st.NoteEnd(known[p.Index].Key, 2, "", i + 0.5f, P); }
        p = st.Decide(known, F(50), P);
        Program.Check(p.Nothing && p.Replan && p.Rule == "R5-기다리며탐험" && p.Index >= 0 && p.ReplanReason.Contains("가 본 출구 2개") && p.ReplanReason.Contains("걸어서 갈 새 곳 없음"),
            "R5: known exits walked without anything new → asked upward with the facts, and it keeps walking: " + p.Rule + " / " + p.ReplanReason);
        var p2 = st.Decide(known, F(60), P);
        Program.Check(!p2.Replan && p2.Index >= 0, $"R5: not asked again within {P.ReplanGapSeconds} s");
        var p3 = st.Decide(known, F(50 + P.ReplanGapSeconds + 1), P);
        Program.Check(p3.Replan && st.Replans == 2, "R5: asked again after the gap");
        st = new GatherScriptState(1);
        var f = F(0); f.ReplanPending = true;
        p = st.Decide(new List<GatherRow> { Row("wait", "wait") }, f, P);
        Program.Check(!p.Replan && p.Rule == "R5-기다림" && p.Index == 0, "R5: an answer already on the way → not asked again; nothing to walk to → wait: " + p.Rule);
        p = new GatherScriptState(1).Decide(new List<GatherRow> { Cont("goto:1,1"), Row("wait", "wait") }, F(0, running: "goto:1,1"), P);
        Program.Check(p.Rule == "R5-하던일유지", "R5: a running action is kept rather than standing: " + p.Rule);
        // while waiting for the answer a target that shows is taken at once
        st = new GatherScriptState(1);
        st.Decide(new List<GatherRow> { Row("wait", "wait") }, F(0), P);
        f = F(1); f.ReplanPending = true;
        p = st.Decide(new List<GatherRow> { Row("wait", "wait"), Mine(3, 0, 3f) }, f, P);
        Program.Check(p.Rule == "R6a-보이는대상" && !p.Nothing, "R5: while the answer is on the way a reachable target is gathered");
        // danger without a way to retreat: the body does not wander into known ground
        st = new GatherScriptState(1);
        p = st.Decide(new List<GatherRow> { Exit(7, 0, false), Row("wait", "wait") }, F(0, hp: 20, enemy: 4f), P);
        st.KnownExitPicks = P.KnownExitTries;
        p = st.Decide(new List<GatherRow> { Exit(8, 0, false), Row("wait", "wait") }, F(1, hp: 20, enemy: 4f), P);
        Program.Check(p.Rule == "R5-기다림" && p.ReplanReason.Contains("물러날 선택지가 없음"), "R5: in danger with no retreat it waits and says so upward: " + p.Rule + " / " + p.ReplanReason);
    }

    // 검수 1 (review-1.md 2~6): the reviewer's rule scenes as tests
    static void Review1()
    {
        // 2. a corridor run that asks for an exit is answered at once (was: R6-탐험계속 four times, the exit only after the body stood)
        var st = new GatherScriptState(1);
        st.Decide(new List<GatherRow> { Exit(7, 0, true) }, F(0), P);
        var ask = new List<GatherRow> { Cont("travel:area:1:7,0"), Exit(20, 0, false, 9, "travel_turn"), Exit(21, 0, true, 6, "travel_turn"), Exit(3, 0, true, 1) };
        ask[1].Key = "travel:turn:5:20,0"; ask[2].Key = "travel:turn:5:21,0"; ask[3].Key = "travel:restart:5:3,0";
        var p = st.Decide(ask, F(1, running: "travel:area:1:7,0", seen: 120), P);
        Program.Check(p.Rule == "R6c-걸어서새곳" && ask[p.Index].Key == "travel:turn:5:21,0" && st.CommitRunKey == "travel:area:1:7,0",
            "2: the run asks for an exit → the turn to new ground is picked at once (inside the minimum hold too; a restart is not taken instead): " + p.Rule + " " + K(ask, p));
        var asked1 = new List<GatherRow> { Cont("travel:area:1:7,0"), Exit(21, 0, true, 6, "travel_turn"), Exit(3, 0, true, 1) };
        p = st.Decide(asked1, F(3, running: "travel:area:1:7,0", seen: 125), P);
        Program.Check(p.Rule == "R6-탐험계속" && asked1[p.Index].Kind == "continue", "2: the turn already answered is not answered again — the run goes on: " + p.Rule);
        var askKnown = new List<GatherRow> { Cont("travel:area:1:7,0"), Exit(30, 0, false, 9, "travel_turn") };
        p = st.Decide(askKnown, F(9, running: "travel:area:1:7,0", seen: 130), P);
        Program.Check(askKnown[p.Index].Kind == "travel_turn", "2: with only an exit back to known ground asked, that turn is answered (no standing in the middle): " + p.Rule);

        // 3. low health, no healing food, an enemy beside the target (was: retreat and gather in turn every 12 s)
        st = new GatherScriptState(1); st.Careful = true;
        GatherRow NearEnemy(GatherRow r, float d) { r.EnemyDist = d; return r; }
        int retreats = 0, toEnemyTarget = 0; string lastRule = "";
        for (int i = 0; i < 20; i++)
        {
            bool enemySeen = i % 2 == 0;   // the body comes near (the enemy in view at 6 tiles), retreats (out of view), and would come back
            var rows = new List<GatherRow> { Row("retreat", "retreat:0,0"), NearEnemy(Mine(10, 0, 6f), enemySeen ? 2f : -1f), Mine(-15, 0, 15f) };
            p = st.Decide(rows, F(i * 6f, hp: 40, enemy: enemySeen ? 6f : -1f), P);
            if (p.Rule == "R1-위급물러남") retreats++;
            if (p.Index >= 0 && rows[p.Index].Key == "mine:10,0") toEnemyTarget++;
            lastRule = p.Rule + " " + K(rows, p);
            if (p.Index >= 0) st.NoteEnd(rows[p.Index].Key, 2, "", i * 6f + 5f, P);
        }
        Program.Check(toEnemyTarget == 0, $"3: in the danger state the target beside the enemy is left out ({P.AvoidSeconds} s, also while the enemy is out of view) and never walked to: retreats {retreats}, walks to that target {toEnemyTarget}, last {lastRule}");
        st = new GatherScriptState(1);
        var far = new List<GatherRow> { Row("retreat", "retreat:0,0"), Mine(-15, 0, 15f) };
        st.Decide(far, F(0, hp: 30, enemy: 7f), P);
        st.NoteEnd("retreat:0,0", 0, "", 4, P);
        p = st.Decide(far, F(5, hp: 30, enemy: 11f), P);
        Program.Check(p.Rule == "R1-위급물러남" && st.Fleeing, $"3: once fleeing the enemy counts as near until {P.DangerEndTiles} tiles (start {P.DangerTiles}): at 11 still retreating: " + p.Rule);
        st.NoteEnd("retreat:0,0", 0, "", 9, P);
        p = st.Decide(far, F(10, hp: 30, enemy: 12.5f), P);
        Program.Check(p.Rule == "R6a-보이는대상" && !st.Fleeing, "3: beyond that back to work: " + p.Rule);
        p = new GatherScriptState(1).Decide(far, F(0, hp: 30, enemy: 11f), P);
        Program.Check(p.Rule != "R1-위급물러남", "3: an enemy at 11 tiles does not start a retreat");
        var oneHit = new List<GatherRow> { Mine(10, 0, 9f), Mine(-15, 0, 15f) }; oneHit[0].EnemyDist = 3f; oneHit[0].OneHitEnemy = true;
        p = new GatherScriptState(1).Decide(oneHit, F(0, hp: 100, enemy: 10f), P);
        Program.Check(K(oneHit, p) == "mine:-15,0", "3: a target beside a one-hit enemy is left out at any health");
        var only = new List<GatherRow> { NearEnemy(Mine(10, 0, 9f), 2f), Row("wait", "wait") };
        st = new GatherScriptState(1); st.Careful = true;
        p = st.Decide(only, F(0, hp: 40, enemy: 10f), P);
        Program.Check(p.Rule == "R5-기다림" && p.Replan && p.ReplanReason.Contains("적 근처 1곳"), "3: only the target beside the enemy left → not walked to; it waits and says so upward: " + p.Rule + " / " + p.Why);

        // 4. healing food: one, then the healing is waited for (was: 11 eaten at 3 % per look)
        st = new GatherScriptState(1); int eaten = 0; int hp = 20;
        var food = new List<GatherRow> { Eat("HeartBerry", true), Mine(2, 0, 2f) }; food[0].HealHp = 10;   // 체력 먹기 2026-11-25: a known heal — the emergency at 20 %, then the fit rule (missing ≥ 8.5)
        for (int i = 0; i < 12; i++) { p = st.Decide(food, F(i * 2f, hp: hp), P); if (p.Rule.StartsWith("R3", StringComparison.Ordinal)) eaten++; hp += 3; }
        Program.Check(eaten == 3, $"4: 24 s at +3 % per look: a healing food every {P.HealEatGapSeconds} s at most ({eaten} eaten, was 11), the work goes on in between");

        // 5a. gathering a preparation material is progress (the wiring counts every wanted item into GoalCount)
        st = new GatherScriptState(1); bool asked = false;
        var root = new List<GatherRow> { Row("root", "root:1,0", true, 1f, 1, 0, "Wood") };
        for (int i = 0; i < 50; i++)
        {
            p = st.Decide(i % 2 == 0 ? root : new List<GatherRow> { Cont("root:1,0") }, F(i * 4f, have: i / 2, running: i % 2 == 0 ? "" : "root:1,0"), P);
            asked |= p.Replan;
            if (i % 2 == 1) st.NoteEnd("root:1,0", 0, "", i * 4f + 3f, P);
        }
        Program.Check(!asked && st.StallSteps == 0, "5: 200 s of gathering that keeps gaining a wanted material (no new cell) asks nothing upward (was: asked at 152 s)");
        string gsrc = Src("AIBrain.GatherScript.cs");
        Program.Check(gsrc.Contains("foreach (var w in S._wantedNow) if (w != ObjectID.None && counted.Add(w) && inv.TryGetValue(w, out int hw)) f.GoalCount += hw;")
            && gsrc.Contains("f.BagFull = Goal.item != ObjectID.None && !AIBody.BagHasRoomFor(server, player, Goal.item);"), "5 wiring: the count is the step's item and its wanted materials; the full bag is read as its own fact");
        // 5b. the bag is full: said upward at once as a fact, the mining stops
        st = new GatherScriptState(1);
        var full = new List<GatherRow> { Cont("mine:2,0"), Mine(3, 0, 3f), Exit(7, 0, true), Row("wait", "wait") };
        var ff = F(0, running: "mine:2,0"); ff.BagFull = true;
        p = st.Decide(full, ff, P);
        Program.Check(p.Rule == "R5-가방가득" && full[p.Index].Kind == "wait" && p.Replan && p.ReplanReason.Contains("가방이 가득 차 목표 물건이 더 들어오지 않음") && !p.ReplanReason.Contains("보관"), "5: a full bag → no more mining, the fact goes upward: " + p.Rule + " / " + p.ReplanReason);
        ff = F(10); ff.BagFull = true;
        p = st.Decide(full, ff, P);
        Program.Check(p.Rule == "R5-가방가득" && !p.Replan, $"5: … once per {P.ReplanGapSeconds} s");
        // 5c. targets that end "done" without a gain while new cells keep showing (was: 400 s, 101 mined, never asked)
        st = new GatherScriptState(1); asked = false; float askedAt = -1;
        for (int i = 0; i < 100 && !asked; i++)
        {
            var walls = new List<GatherRow> { Mine(i, 0, 1f), Mine(i, 1, 1.4f), Mine(i, 2, 2f), Exit(7, 0, true) };
            p = st.Decide(walls, F(i * 4f, seen: 100 + i * 3), P);
            if (p.Replan) { asked = true; askedAt = i * 4f; }
            if (p.Index >= 0) st.NoteEnd(walls[p.Index].Key, 0, "", i * 4f + 3f, P);
        }
        Program.Check(asked && askedAt <= P.GlobalStallSeconds + 60, $"5: mined walls that give nothing are asked about upward although new cells keep showing (at {askedAt} s, was never)");

        // 6. the watch stays on after a step (same shape): each step still gets StallSeconds (was: asked upward at 50 s)
        st = new GatherScriptState(1); askedAt = -1; var stepsAt = new List<float>();
        string runKey = "";
        for (int i = 0; i <= 80 && askedAt < 0; i++)
        {
            float t = i * 2f;
            var rows = new List<GatherRow> { Mine(1, 0, 1f), Mine(2, 0, 1.2f), Mine(3, 0, 1.4f), Mine(4, 0, 1.6f), Mine(5, 0, 1.8f), Exit(7, 0, true), Exit(8, 0, true), Dig(5, 5, true) };
            if (runKey != "") rows.Insert(0, Cont(runKey));
            var f6 = F(t, running: runKey); f6.WatchStalled = t >= 20;
            int before = st.StallSteps;
            p = st.Decide(rows, f6, P);
            if (st.StallSteps > before) stepsAt.Add(t);
            if (p.Replan) askedAt = t;
            if (p.Index >= 0 && rows[p.Index].Kind != "continue") runKey = rows[p.Index].Key;
        }
        bool spaced = true; for (int i = 1; i < stepsAt.Count; i++) if (stepsAt[i] - stepsAt[i - 1] < P.StallSeconds) spaced = false;
        Program.Check(spaced && stepsAt.Count >= 4 && askedAt >= 20 + 3 * P.StallSeconds, $"6: with the watch on from 20 s the steps are {P.StallSeconds} s apart ({string.Join(", ", stepsAt)}) and the upper LLM is asked at {askedAt} s (was 50 s)");
    }

    // 실기 1 (live-result-1.md): B3 the threshold, D2 eating, C after the fight, the small ones
    static void Live1()
    {
        // 1. B3: the run asks for an exit; the way in read "new, 1 step" and was picked 38 times
        GatherRow Turn(int x, int y, bool isNew, int path, bool entrance, string key) { var r = Exit(x, y, isNew, path, "travel_turn"); r.Key = key; r.Entrance = entrance; return r; }
        var st = new GatherScriptState(1);
        st.Decide(new List<GatherRow> { Exit(-43, 31, true, 2) }, F(0, x: -41, y: 31), P);
        var ask = new List<GatherRow> { Cont("travel:area:1:-43,31"), Turn(-43, 31, true, 1, true, "travel:turn:200:a"), Turn(-50, 31, true, 8, false, "travel:turn:200:b"), Turn(-44, 36, false, 5, false, "travel:turn:200:c") };
        var p = st.Decide(ask, F(0.7f, running: "travel:area:1:-43,31", x: -42, y: 31), P);
        Program.Check(K(ask, p) == "travel:turn:200:b" && p.Rule == "R6c-걸어서새곳", "live 1: the way in is not new ground although its look says so and it is nearest — the other new exit is taken: " + K(ask, p));
        var onlyIn = new List<GatherRow> { Cont("travel:area:1:-43,31"), Turn(-43, 31, true, 1, true, "travel:turn:200:a") };
        p = new GatherScriptState(1).Decide(onlyIn, F(0, x: -42, y: 31), P);
        Program.Check(K(onlyIn, p) == "travel:turn:200:a" && p.Rule == "R6f-가본출구", "live 1: with no other exit the way in is walked as a known exit: " + p.Rule);
        // the same exit again and again without getting anywhere: left out after RepeatPicks, not after StallSeconds
        st = new GatherScriptState(1); int same = 0; string lastKey = ""; float leftAt = -1;
        for (int i = 0; i < 6; i++)
        {
            float t = i * 0.5f;
            var rows = new List<GatherRow> { Exit(-43, 31, true, 1), Exit(-60, 31, true, 20) };
            p = st.Decide(rows, F(t, x: -42 + (i % 2), y: 31), P);
            lastKey = K(rows, p);
            if (lastKey == "travel:area:1:-43,31") same++; else if (leftAt < 0) leftAt = t;
            st.NoteEnd(lastKey, 2, "", t + 0.4f, P);
        }
        Program.Check(same == P.RepeatPicks && leftAt == P.RepeatPicks * 0.5f && st.StallSteps == 1 && st.Excluded("exit:-43,31", 6f) && lastKey == "travel:area:1:-60,31",
            $"live 1: one exit picked {P.RepeatPicks} times while the body stays within {P.RepeatTiles} tiles is left out at once (picked {same} times, another exit from {leftAt} s, steps {st.StallSteps}; was 38 picks in 19 s)");
        st = new GatherScriptState(1); same = 0;
        for (int i = 0; i < 6; i++) { var rows = new List<GatherRow> { Exit(-43, 31, true, 1), Exit(-60, 31, true, 20) }; p = st.Decide(rows, F(i * 3f, x: i * 6f, seen: 100 + i), P); if (K(rows, p) == "travel:area:1:-43,31") same++; st.NoteEnd(K(rows, p), 2, "", i * 3f + 1f, P); }
        Program.Check(same == 6 && st.StallSteps == 0, "live 1: the same exit picked while the body moves on (6 tiles each time) is no repeat");
        // picked again and again, the stall step still comes of age (the start time is the first pick's)
        st = new GatherScriptState(1);
        var two = new List<GatherRow> { Mine(1, 0, 1f) };
        for (int i = 0; i < 80; i++) { p = st.Decide(two, F(i * 0.5f), P); }
        Program.Check(st.StallSteps >= 1, "live 1: a choice picked every 0.5 s without progress still takes the stall step after StallSeconds (was: never, its start time moved with every pick)");

        // 3. D2: hunger 10, health low, mushrooms that also heal
        st = new GatherScriptState(1); int hunger = 10, hp = 20, eats = 0; var at = new List<float>();
        var food = new List<GatherRow> { Eat("Mushroom", true), Mine(2, 0, 2f) };
        for (int i = 0; i < 11; i++)
        {
            float t = i * 1.6f;
            p = st.Decide(food, F(t, hp: hp, hunger: hunger), P);
            if (food[p.Index].Kind == "eat") { eats++; at.Add(t); hunger += 12; hp += 4; }
        }
        bool gaps = true; for (int i = 1; i < at.Count; i++) if (at[i] - at[i - 1] < P.HealEatGapSeconds) gaps = false;
        Program.Check(eats <= 3 && gaps, $"live 1: 17 s at hunger 10 and health 20 % with a food that heals: {eats} eaten at {string.Join(", ", at)} — every eat of a healing food waits {P.HealEatGapSeconds} s whichever rule ate it (was 7 in 17 s)");
        st = new GatherScriptState(1); eats = 0; hunger = 10;
        var plain = new List<GatherRow> { Eat("Bread", false), Mine(2, 0, 2f) };
        for (int i = 0; i < 10; i++) { p = st.Decide(plain, F(i * 1.6f, hunger: hunger), P); if (plain[p.Index].Kind == "eat") { eats++; hunger += 8; } }
        Program.Check(eats == 3, $"live 1: a plain food from hunger 10 at +8 each: eaten until out of the band (30) and no faster than every {P.EatGapSeconds} s: {eats} (10 → 34)");

        // 4. C: the fight just ended, health 20/107, no food, the enemy out of view
        st = new GatherScriptState(1);
        var near = Mine(-39, 28, 2f); near.FightDist = 2f; var farT = Mine(-10, 28, 30f); farT.FightDist = 30f;
        var after = new List<GatherRow> { near, farT, Row("wait", "wait") };
        p = st.Decide(after, F(0, hp: 20), P);
        Program.Check(K(after, p) == "mine:-10,28" && st.Excluded("mine:-39,28", 30f) && st.ExcludedText(1f).Contains("방금 싸운 자리 근처"), "live 1: at low health the target beside the fight that just ended is left out, a far one is taken: " + K(after, p) + " / " + st.ExcludedText(1f));
        var onlyNear = new List<GatherRow> { Mine(-39, 28, 2f), Row("wait", "wait") }; onlyNear[0].FightDist = 2f;
        p = new GatherScriptState(1).Decide(onlyNear, F(0, hp: 20), P);
        Program.Check(p.Rule == "R5-기다림" && p.Replan, "live 1: only targets beside the fight → it stays away, waits and says so upward (no walk back in): " + p.Rule);
        p = new GatherScriptState(1).Decide(onlyNear, F(0, hp: 90), P);
        Program.Check(p.Rule == "R6a-보이는대상", "live 1: with health above the danger state the target beside the fight is mined as before");
        var withFood = new List<GatherRow> { Eat("HeartBerry", true), Mine(-39, 28, 2f) }; withFood[1].FightDist = 2f;
        p = new GatherScriptState(1).Decide(withFood, F(0, hp: 20), P);
        Program.Check(p.Rule == "R3-체력낮아먹음", "live 1: with a healing food it eats first");

        // 5. small: the full-bag reason says the bag; time away is not wasted time
        st = new GatherScriptState(1);
        var ff = F(0); ff.BagFull = true;
        p = st.Decide(new List<GatherRow> { Mine(3, 0, 3f), Row("wait", "wait") }, ff, P);
        Program.Check(p.ReplanReason.StartsWith("채집 스크립트가 스스로 풀지 못함: 가방이 가득 차 더 캘 수 없음") && !p.ReplanReason.Contains("지금 할 수 있는 채집·탐험이 없음"), "live 1: the full-bag request starts with the bag: " + p.ReplanReason);
        st = new GatherScriptState(1);
        st.Decide(two, F(0), P);
        st.Away();
        st.Decide(two, F(12, have: 0), P);
        st.Decide(two, F(13, have: 1), P);
        Program.Check(st.WastedSeconds == 0f, "live 1: 12 s outside the script (a fight or another step) are not counted as wasted: " + st.WastedSeconds);
        string gsrc = Src("AIBrain.GatherScript.cs"), gat = Src("AIBrain.Candidates.Gather.cs");
        Program.Check(gsrc.Contains("if (run.St != null) run.St.Away();") && gsrc.Contains("run.IdleSince = -1f;   // 실기 1") && gsrc.Contains("if (run.GoalRev == AIGoals.GoalRevision && now - run.LastStats >= 60f)")
            && gsrc.Contains("&& c.exploreEntrance) r.Entrance = true;") && gsrc.Contains("if (now - run.FightAt < 15f && AICombatChoices.AllKilledAt < run.FightAt - 1f) r.FightDist ="),
            "live 1 wiring: away time, the first pick's stood, one stats line at a goal change, the way-in mark, the fight place");
        Program.Check(gat.Contains("int moreAttempts = AIBrain.GatherScriptInCharge ? DirectGoalOres * 2 : 0;") && gat.Contains("attempts < DirectGoalOres * 2 + moreAttempts && !(AIBrain.GatherScriptInCharge && AIWayLayer.Memory.PlanNoneOut(r.p, alsoTrip: true)))")
            && gat.Contains("var says = AIWayLayer.Memory.PlanResult(r.p, p, k, ref pwhy);") && gat.Contains("AIWayLayer.Memory.Planned(r.p, says, pwhy, k);") && !gat.Contains("Memory.FoundWay(") && !gsrc.Contains("DeadOre"),
            "live 1 wiring (B1): under the script more remembered goal ores get a direct route try and one without a way from about here is not tried again (the member's failure memory: PlanNone, noted by what the plan said — a pocket's first leg too; only a whole way lets it go); ordinary builds keep their usual number of tries");
    }

    // 실기 2 (live-result-2.md): exits picked in turn, the chest walk, time outside the script
    static void Live2()
    {
        // B3: (-22,-14) and (-19,-17) in turn every 1.1 s (DECISION #345…), the body 3-6 tiles each way; a dig is on offer
        var st = new GatherScriptState(1); int picks = 0; float leftAt = -1; GatherPick p = null; string after = "";
        for (int i = 0; i < 30 && leftAt < 0; i++)
        {
            float t = i * 1.1f; bool a = i % 2 == 0;
            var rows = new List<GatherRow> { Cont("travel:area:1:0,0"), Exit(a ? -19 : -22, a ? -17 : -14, true, 4, "travel_turn"), Dig(-30, -20, true) };
            rows[1].Key = "travel:turn:104:" + i;
            p = st.Decide(rows, F(t, running: i == 0 ? "" : "travel:area:1:0,0", x: a ? -21 : -19, y: a ? -14 : -16, seen: 100), P);
            if (rows[p.Index].Kind == "travel_turn") picks++; else { leftAt = t; after = p.Rule; }
            if (i == 0) st.CommitRunKey = "travel:area:1:0,0";
        }
        Program.Check(picks == P.LoopPicks && leftAt >= 0 && leftAt <= P.LoopWindowSeconds && after == "R6d-파서새곳" && st.StallSteps == 1 && st.PreferDig && st.WastedSeconds > 5f
            && st.Excluded("exit:-19,-17", leftAt + 100f) && st.Excluded("exit:-22,-14", leftAt + 100f) && p.Why.Contains("번갈아 골랐는데"),
            $"live 2: two exits picked in turn are a wander after {P.LoopPicks} picks ({leftAt:F1} s, was 65 picks in 71 s with steps 0): both left out {P.LoopExcludeSeconds} s, digging next ({after}), wasted {st.WastedSeconds:F1}s / " + p.Why);
        // three exits in turn, nothing else on offer: left out, then upward (and the body does not go on round)
        st = new GatherScriptState(1); picks = 0; bool asked = false; int roundAfter = 0; var ex = new[] { (-8, 39), (-4, 36), (-3, 36) };
        for (int i = 0; i < 40; i++)
        {
            float t = i * 1.0f;
            var rows = new List<GatherRow> { Exit(ex[i % 3].Item1, ex[i % 3].Item2, true, 3, "travel_turn"), Exit(ex[(i + 1) % 3].Item1, ex[(i + 1) % 3].Item2, true, 5, "travel_turn"), Exit(ex[(i + 2) % 3].Item1, ex[(i + 2) % 3].Item2, true, 6, "travel_turn"), Row("wait", "wait") };
            p = st.Decide(rows, F(t, x: -5 + i % 3, y: 37, seen: 100), P);
            if (p.Replan) asked = true;
            if (rows[p.Index].Kind == "travel_turn") { picks++; if (asked) roundAfter++; }
        }
        Program.Check(asked && picks == P.LoopPicks && roundAfter == 0, $"live 2: three exits in turn → left out after {P.LoopPicks} picks, then the upper LLM is asked and the body waits instead of going round (picks {picks}, after the request {roundAfter}; was 261 s)");
        // an exit whose record says dead end is not taken (and stays out)
        st = new GatherScriptState(1);
        var dead = Exit(-3, 36, true, 1, "travel_turn"); dead.DeadEnd = true;
        var withDead = new List<GatherRow> { dead, Exit(-8, 39, true, 9, "travel_turn") };
        p = st.Decide(withDead, F(0), P);
        Program.Check(K(withDead, p) == withDead[1].Key && st.Excluded("exit:-3,36", 100f), "live 2: a dead-end exit is left out at once although it reads nearest and new");
        // moving on through new exits is no wander (different exits, the body far along)
        st = new GatherScriptState(1);
        for (int i = 0; i < 12; i++) { var rows = new List<GatherRow> { Exit(i * 5, 0, true, 3, "travel_turn") }; p = st.Decide(rows, F(i * 1.5f, x: i * 5 - 2, seen: 100 + i * 9), P); }
        Program.Check(st.StallSteps == 0 && p.Rule == "R6c-걸어서새곳", "live 2: twelve different exits along a corridor are no wander");
        // the chest walk: the wiring takes it out of the targets; a target that ended without a gain is not taken again soon
        string gsrc = Src("AIBrain.GatherScript.cs");
        Program.Check(gsrc.Contains("if (t.kind == \"dig\" && r.Progress && t.exploreDig == 0 && !r.Remembered && (t.gives == null || t.gives.Count == 0)") && gsrc.Contains("StartsWith(\"보이는 채집 대상 \", StringComparison.Ordinal)") && gsrc.Contains("r.Progress = false;")
            && gsrc.Contains("{ r.DeadEnd = c.exploreDeadEndShape; r.Mouth = MoveMouth(c.exploreMouth); }"), "live 2 wiring: a walk that goes to nothing gathered (a chest, a station) is no gather target; the dead-end mark is the map's shape (the record is the failure memory's)");
        st = new GatherScriptState(1);
        var chest = Row("dig", "dig:-31,29", false, 26f, -31, 29);   // as the wiring hands it over: not a goal step
        var ore = Remembered(56, 10, 60f);
        var both = new List<GatherRow> { chest, ore };
        p = st.Decide(both, F(0), PO);
        Program.Check(K(both, p) == "dig:56,10", "live 2: with the chest walk no target, the remembered ore is kept to");
        st.NoteEnd("dig:56,10", 0, "", 20, PO);
        p = st.Decide(both, F(20.1f), PO);
        Program.Check(P.DoneExcludeSeconds >= 30 && st.Excluded("dig:56,10", 20 + P.DoneExcludeSeconds - 1) && p.Index < 0, $"live 2: a target that ended without a gain is left out {P.DoneExcludeSeconds} s (was 8: taken again 13 s later)");
        // time outside the script while its own action still runs
        st = new GatherScriptState(1);
        var one = new List<GatherRow> { Mine(1, 0, 1f) };
        st.Decide(one, F(0), P);
        st.Away();
        p = st.Decide(new List<GatherRow> { Cont("mine:1,0") }, F(24, running: "mine:1,0"), P);
        st.Decide(new List<GatherRow> { Cont("mine:1,0") }, F(25, running: "mine:1,0", have: 1), P);
        Program.Check(st.WastedSeconds == 0f && st.StallSteps == 0, "live 2: 24 s outside the script (a fight) with its own action still running are not wasted time and no stall: " + st.WastedSeconds);
        // the 150 s rule says its own words (no "2초 진척 없어" step in the same look)
        st = new GatherScriptState(1); string why = "";
        for (int i = 0; i < 80; i++) { var rows = new List<GatherRow> { Mine(i, 0, 1f) }; p = st.Decide(rows, F(i * 2f), P); if (p.Why.Contains("자체 복구 한도로 봄")) { why = p.Why; break; } st.NoteEnd(rows[p.Index >= 0 ? p.Index : 0].Key, 2, "", i * 2f + 1f, P); }
        Program.Check(why != "" && !why.Contains("초 진척 없어"), "live 2: when the 150 s rule fires the line says only that: " + why);
    }

    static void Keys()
    {
        Program.Check(GatherScriptState.ExKeyOf("gather_group", "gather:mine:1,2|mine:2,2", "CopperOre", 1, 2) == GatherScriptState.ExKeyOf("gather_group", "gather:mine:1,2", "CopperOre", 1, 2),
            "keys: a group is the same choice when its member list shrinks");
        Program.Check(GatherScriptState.ExKeyOf("explore", "travel:area:3:7,0", "", 7, 0) == GatherScriptState.ExKeyOf("travel_turn", "travel:turn:9:7,0", "", 7, 0)
            && GatherScriptState.ExKeyOf("explore", "travel:restart:4:7,0", "", 7, 0) == "exit:7,0", "keys: a start, a restart and a turn through one gate are one exit");
        Program.Check(GatherScriptState.ExKeyOf("mine", "mine:1,2", "CopperOre", 1, 2) == "mine:1,2", "keys: a single target is its key");
        Program.Check(ReferenceEquals(GatherScriptParams.For("ai1"), GatherScriptParams.Default) && ReferenceEquals(GatherScriptParams.For("ai2"), GatherScriptParams.Default), "params: one default for every character (For(member) is where it differs later)");
        Program.Check(P.MoveTiles == AINoProgress.BoxTiles && P.ReplanGapSeconds == 120f && P.FleeHpStart < P.FleeHpEnd && P.EatHpStart == P.FleeHpStart && P.EatFitShare == 0.85f && P.HotWaitSeconds == 0f && P.HungerEatStart < P.HungerEatEnd,
            "params: start and stop values differ; the stall box and two-minute report gap are preserved");
        var st = new GatherScriptState(5);
        st.Decide(new List<GatherRow> { Mine(1, 0, 1f) }, F(0), P);
        Program.Check(st.StatsText(1.5f, 0).Contains("decisions 1") && st.StatsText(1.5f, 0).Contains("standing 1.5s") && st.StatsText(1.5f, 2).Contains("upper replans 2") && st.StatsText(0, 0).Contains("R6a-보이는대상 1"),
            "stats: picks per rule, seconds standing, seconds without progress, requests upward: " + st.StatsText(1.5f, 2));
    }

    // The step's ownership, dispatch and record boundaries.
    static void Wiring()
    {
        string loop = Src("AIBrain.Loop.cs"), brain = Src("AIBrain.cs"), exp = Src("AIExpedition.cs"), explore = Src("AIBrain.Candidates.Explore.cs"), gs = Src("AIBrain.GatherScript.cs");
        Program.Check(gs.Contains("internal static bool GatherScriptGoal => Goal.kind == GoalKind.Gather;")
            && gs.Contains("internal static bool GatherScriptInCharge => GatherScriptGoal && !AICombatChoices.On && !S._inCombat && !AITestControl.Held;"),
            "scope: a gather goal with no combat or test hold");
        string ss = Src("AIBrain.StepScript.cs");
        Program.Check(loop.Contains("if (!StepScriptPickSafe(server, player, now, prepared, o, cands))")
            && ss.Contains("PickSafe = GatherScriptPickSafe, Apply = GatherScriptApply, Frame = GatherScriptFrame, Ended = GatherScriptEnded,")
            && ss.Contains("InCharge = () => GatherScriptInCharge,")
            && ss.Contains("foreach (var a in _stepAreas) if (a.InCharge()) return a;")
            && ss.Contains("return owner.PickSafe(server, player, now, prepared, o, cands);")
            && loop.Contains("StepScriptApply(server, player, now);") && ss.Contains("a.Apply(server, player, now);")
            && loop.Contains("StepScriptFrame(server, player, now, running);") && ss.Contains("a.Frame(server, player, now, running);")
            && brain.Contains("StepScriptEnded(s, now);") && ss.Contains("a.Ended(s, now);"),
            "wiring: the first owner picks, the loop delivers application, frame and skill-end events");
        var safe = RoslynRules.FindMethod(RoslynRules.Parse("AIBrain.GatherScript.cs"), "GatherScriptPickSafe", "AIBrain");
        var cleanup = safe.DescendantNodes().OfType<CatchClauseSyntax>().Single();
        Program.Check(!RoslynRules.HasMemberAccess(safe, "AIExpedition.Active")
            && cleanup.Block.Statements.Any(st => st is ExpressionStatementSyntax es && RoslynRules.HasCall(es, "CheckGoalAfterGatherPickFailure"))
            && RoslynRules.OrderOk(cleanup, n => RoslynRules.CallSpan(n, "ClearGatherPick"),
                n => RoslynRules.CallSpan(n, "DropHeld"), n => RoslynRules.CallSpan(n, "CheckGoalAfterGatherPickFailure"))
            && cleanup.DescendantNodes().OfType<ThrowStatementSyntax>().Any(t => t.Expression == null),
            "gather selection exceptions clear the unapplied pick and hold before checking the observation (always) and rethrowing");
        AIBrain.CheckScriptPicks("gather");
        Program.Check(gs.Contains("RecordScriptDecision(now, prepared, o, cands);") && !gs.Contains("AIExpedition.Active") && !gs.Contains("AIExpedition.CloseList") && gs.Contains("EventRecord.ReplanGatherScriptStall("),
            "gather records the script selection (no partial list observation) and uses its own stall event");
        Program.Check(gs.Contains("AIPlayerSpikeMod.Log($\"DECISION #{_reqId} SCRIPT rule={d.Rule}") && gs.Contains("SCRIPT-REPLAN #") && gs.Contains("SCRIPT-STATS (")
            && gs.Contains("seed={d.Seed} draw={d.Draw}"),
            "record: one line per pick beside the decision lines (rule, why, seed, draw), the requests upward and the per-minute counts");
        Program.Check(exp.Contains("public static bool KeepGoalDirect;") && exp.Contains("!goalDirect.Contains(c) && !(KeepGoalDirect && c.progress) && !c.pathBlocker")
            && loop.Contains("AIExpedition.KeepGoalDirect = StepScriptKeepGoalDirect();") && ss.Contains("KeepGoalDirect = () => GatherScriptInCharge,")
            && ss.Contains("foreach (var a in _stepAreas) if (a.KeepGoalDirect != null && a.KeepGoalDirect()) return true;") && loop.Contains("finally { AIExpedition.KeepGoalDirect = false; }") && explore.Contains("else if (AIBrain.GatherScriptInCharge &&") && !explore.Contains("AIBrain.GatherScriptGoal")
            && loop.Split(new[] { "AIExpedition.KeepGoalDirect = false;" }, StringSplitOptions.None).Length == 2,
            "build: the goal's targets stay direct only for the script's own Compose call (cleared right after Compose)");
        Program.Check(explore.Contains("if (AIExploreJudge.DigsOffered(Goal.kind == GoalKind.Explore, digOutWhy != null))") && explore.IndexOf("else if (AIBrain.GatherScriptInCharge &&") > explore.IndexOf("if (AIExploreJudge.DigsOffered(Goal.kind == GoalKind.Explore, digOutWhy != null))"),
            "build: the map verdict's dig choices under a gather step only while the gather script is in charge");
        Program.Check(gs.Contains("look = AITravel.Judge(at);") && !gs.Contains("AITileReader") && !gs.Contains("GetComponentData"),
            "sight: the script reads the built choices and the observed-map look only (no tile or entity read of its own)");
    }

    static void Stage2BlindAndPreferDig()
    {
        GatherRow BlindDig(int x, int y)
        {
            var r = Dig(x, y, false);
            r.Blind = true;
            return r;
        }

        // Gain + WatchStalled + WatchTravelLike with WanderWatch primed at LoopPicks (6 alternating exit picks):
        // WanderWatch fires ("자체 복구"), suppressPreferDig keeps PreferDig false, Decide picks new walk exit instead of DigOut, and next JudgeDigs wayOut stays false.
        var sg = new GatherScriptState(901);
        var exA = Exit(10, 0, true, 5);
        var exB = Exit(-10, 0, true, 5);
        var exC = Exit(0, 10, true, 5);
        var dg = Dig(5, 0, false);
        for (int i = 0; i < P.LoopPicks; i++)
        {
            var curEx = (i & 1) == 0 ? exA : exB;
            sg.Decide(new List<GatherRow> { curEx, Row("wait", "wait") }, F(1f + i, have: 1, seen: 100), P);
        }
        sg.PreferDig = true;
        var fg = F(1f + P.LoopPicks, have: 2, seen: 100);
        fg.WatchStalled = true; fg.WatchTravelLike = true;
        var rowsG = new List<GatherRow> { exC, dg, Row("wait", "wait") };
        var pg = sg.Decide(rowsG, fg, P);
        Program.Check(pg.Why.Contains("자체 복구") && !sg.PreferDig
            && K(rowsG, pg) == exC.Key && (pg.Rule == "R6c-걸어서새곳" || pg.Rule == "R6c-갈래유지"),
            $"GS stage2 PreferDig (WanderWatch 6-pick trigger + gain): fired={pg.Why.Contains("자체 복구")}, PreferDig={sg.PreferDig}, pick={K(rowsG, pg)} ({pg.Rule})");

        // GatherRow.Blind failure symmetry: first fail -> BlindDigNear (held 90s), retry after expiry -> BlindDigFail -> WayAsk skips even at t=500
        var way = new AIWayMemory();
        var sb = new GatherScriptState(902) { Way = way };
        var b1 = BlindDig(10, 0);
        var b2 = BlindDig(11, 0);
        var b3 = BlindDig(12, 0);
        var fb1 = F(0f, seen: 100); fb1.Way = way;
        var p1 = sb.Decide(new List<GatherRow> { b1, Row("wait", "wait") }, fb1, P);
        sb.NoteEnd(b1.Key, 1, "길 없음", 2f, P, end: SkillEnd.NoPath);
        bool firstNear = way.Live.Any(r => r.Reason == WayReason.BlindDigNear) && !way.Live.Any(r => r.Reason == WayReason.BlindDigFail);
        var fbHold = F(10f, seen: 100); fbHold.Way = way;
        var pHold = sb.Decide(new List<GatherRow> { b2, Row("wait", "wait") }, fbHold, P);
        bool heldDuringNear = K(new List<GatherRow> { b2, Row("wait", "wait") }, pHold) == "wait" && pHold.MemSkips.Any(s => s.key == b2.ExKey);
        var fb2 = F(100f, seen: 100); fb2.Way = way;
        var p2 = sb.Decide(new List<GatherRow> { b2, Row("wait", "wait") }, fb2, P);
        sb.NoteEnd(b2.Key, 1, "길 없음", 102f, P, end: SkillEnd.NoPath);
        bool secondFail = way.Live.Any(r => r.Reason == WayReason.BlindDigFail);
        var fb3 = F(500f, seen: 100); fb3.Way = way;
        var p3 = sb.Decide(new List<GatherRow> { b3, Row("wait", "wait") }, fb3, P);
        bool thirdSkipped = K(new List<GatherRow> { b3, Row("wait", "wait") }, p3) == "wait" && p3.MemSkips.Any(s => s.key == b3.ExKey);
        Program.Check(p1.Index == 0 && firstNear && heldDuringNear && p2.Index == 0 && secondFail && thirdSkipped,
            $"GS stage2 Blind fail symmetry: first->BlindDigNear({firstNear}), held({heldDuringNear}), second->BlindDigFail({secondFail}), third skipped({thirdSkipped})");

        // Non-recording cases: status=0 (done), status=2 (cancelled), SkillEnd.Down, and Blind=false fail leave no blind failure record
        var wNo = new AIWayMemory();
        var sn = new GatherScriptState(903) { Way = wNo };
        var dDone = BlindDig(30, 0);
        var dCancel = BlindDig(40, 0);
        var dDown = BlindDig(50, 0);
        var dNonBlind = Dig(60, 0, false);
        var fn = F(0f, seen: 100); fn.Way = wNo;
        sn.Decide(new List<GatherRow> { dDone, Row("wait", "wait") }, fn, P);
        sn.NoteEnd(dDone.Key, 0, "", 1f, P, end: SkillEnd.None);
        fn = F(2f, seen: 100); fn.Way = wNo;
        sn.Decide(new List<GatherRow> { dCancel, Row("wait", "wait") }, fn, P);
        sn.NoteEnd(dCancel.Key, 2, "취소", 3f, P, end: SkillEnd.None);
        fn = F(4f, seen: 100); fn.Way = wNo;
        sn.Decide(new List<GatherRow> { dDown, Row("wait", "wait") }, fn, P);
        sn.NoteEnd(dDown.Key, 1, "쓰러짐", 5f, P, end: SkillEnd.Down);
        fn = F(6f, seen: 100); fn.Way = wNo;
        sn.Decide(new List<GatherRow> { dNonBlind, Row("wait", "wait") }, fn, P);
        sn.NoteEnd(dNonBlind.Key, 1, "길 없음", 7f, P, end: SkillEnd.NoPath);
        bool noBlindRec = !wNo.Live.Any(r => r.Reason == WayReason.BlindDigNear || r.Reason == WayReason.BlindDigFail);
        Program.Check(noBlindRec, "GS stage2 Blind non-record: done, cancel, SkillEnd.Down, and non-blind fail leave no BlindDigNear/BlindDigFail");

        // Wiring and blind-row cost isolation in AIBrain.GatherScript.cs
        string gs = Src("AIBrain.GatherScript.cs");
        var gsTree = RoslynRules.Parse("AIBrain.GatherScript.cs");
        var gsPick = RoslynRules.FindMethod(gsTree, "GatherScriptPick", "AIBrain");
        var digCostIf = gsPick.DescendantNodes().OfType<IfStatementSyntax>().FirstOrDefault(i =>
            RoslynRules.Compact(i.Condition) == "t.kind==\"dig\""
            && i.Statement.DescendantNodes().OfType<IfStatementSyntax>().Any(inner =>
                RoslynRules.Compact(inner.Condition) == "t.digBlind" && inner.Else != null));
        bool blindIsolatedAst = digCostIf != null && digCostIf.Statement.DescendantNodes().OfType<IfStatementSyntax>()
            .Any(inner => RoslynRules.Compact(inner.Condition) == "t.digBlind"
                && RoslynRules.HasCall(inner.Statement, "TryBlindCachedPlan")
                && !RoslynRules.HasCall(inner.Statement, "NoExplosiveKey")
                && !RoslynRules.HasMemberAccess(inner.Statement, "prepared.Context.Plans.TryGetValue")
                && inner.Else != null
                && RoslynRules.HasCall(inner.Else.Statement, "NoExplosiveKey")
                && RoslynRules.HasCall(inner.Else.Statement, "prepared.Context.Plans.TryGetValue"));

        // Execute the exact production dig-cost block from AIBrain.GatherScript.cs with plain=(5,1) + noExplosive=(7,2) + blind=null
        bool blindCostZero = false;
        if (digCostIf != null)
        {
            string digCostSrc = digCostIf.ToFullString();
            string sceneDriver = @"
using System.Collections.Generic;
namespace GatherBlindCostNS
{
    public struct int2 { public int x, y; public int2(int x, int y) { this.x = x; this.y = y; } }
    public sealed class TunnelPlan { public List<int2> path = new List<int2>(); public List<int2> walls = new List<int2>(); }
    public sealed class Cand { public string kind; public int2 tile; public bool digBlind, digAvoidExplosive; public int digMaxFills = -1; }
    public sealed class Row { public int Walk, Walls; public IReadOnlyList<int2> Route; }
    public sealed class Ctx { public bool Trapped; public Dictionary<long, (float at, int2 from, TunnelPlan plan, string why)> Plans = new Dictionary<long, (float, int2, TunnelPlan, string)>(); }
    public sealed class Prep { public Ctx Context = new Ctx(); }
    public static class Harness
    {
        static long NoExplosiveKey(long k) => k ^ unchecked((long)0x2000000000000000L);
        static long BlindNormalKey(long k) => k ^ unchecked((long)0x0800000000000000L);
        static bool TryBlindCachedPlan(Dictionary<long, (float at, int2 from, TunnelPlan plan, string why)> plans, int2 target, bool trapped, out TunnelPlan plan, int maxFills = -1)
        {
            plan = null;
            long k = BlindNormalKey(((long)target.x << 32) ^ (uint)target.y);
            if (!plans.TryGetValue(k, out var c) || c.plan == null) return false;
            plan = c.plan;
            return true;
        }
        static Row Eval(Prep prepared, Cand t)
        {
            var r = new Row();
            " + digCostSrc + @"
            return r;
        }
        public static bool Run()
        {
            var prep = new Prep();
            var tile = new int2(4, 2);
            long bk = ((long)tile.x << 32) ^ (uint)tile.y;
            var plain = new TunnelPlan(); for (int i = 0; i < 5; i++) plain.path.Add(tile); plain.walls.Add(tile);
            var round = new TunnelPlan(); for (int i = 0; i < 7; i++) round.path.Add(tile); round.walls.Add(tile); round.walls.Add(tile);
            prep.Context.Plans[bk] = (0f, tile, plain, """");
            prep.Context.Plans[NoExplosiveKey(bk)] = (0f, tile, round, """");
            prep.Context.Plans[BlindNormalKey(bk)] = (0f, tile, null, ""blocked"");
            var rBlind = Eval(prep, new Cand { kind = ""dig"", tile = tile, digBlind = true, digAvoidExplosive = true });
            var rRound = Eval(prep, new Cand { kind = ""dig"", tile = tile, digBlind = false, digAvoidExplosive = true });
            var rPlain = Eval(prep, new Cand { kind = ""dig"", tile = tile, digBlind = false, digAvoidExplosive = false });
            return rBlind.Walk == 0 && rBlind.Walls == 0
                && rRound.Walk == 7 && rRound.Walls == 2
                && rPlain.Walk == 5 && rPlain.Walls == 1;
        }
    }
}";
            var asm = RoslynScene.Compile("GatherBlindCostScene", sceneDriver);
            blindCostZero = (bool)asm.GetType("GatherBlindCostNS.Harness").GetMethod("Run", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
        }
        Program.Check(gs.Contains("Blind = t.digBlind") && gs.Contains("TryBlindCachedPlan") && gs.Contains("s.End")
            && blindIsolatedAst && blindCostZero,
            $"GS stage2 wiring & blind cost isolation: ast={blindIsolatedAst}, blindNullLeavesZeroCost={blindCostZero}");
    }

    static void TripStopZoneRestAndFogHint()
    {
        GatherFacts FObs(float now, int seenBucket, int observedCells, AIWayMemory way = null, float x = 0f, float y = 0f)
        {
            var f = F(now, seen: seenBucket, x: x, y: y);
            f.ObservedCells = observedCells;
            f.Way = way;
            return f;
        }

        var mem = new AIWayMemory();
        var st = new GatherScriptState(1) { Way = mem };
        var ore1 = Remembered(30, 0, 30f);            // far (> 14), within Q1NearCost (40)
        var ore2 = Remembered(33, 2, 33f);            // same vein / within Chebyshev 8, far (> 14)
        var oreFarOther = Remembered(50, 0, 50f);     // outside Chebyshev 8
        var oreNear = Remembered(10, 2, 10f);         // within 14 tiles (not far)
        var exitEast = Exit(4, 0, true, path: 12); exitEast.HasFrontier = true; exitEast.FX = 25f; exitEast.FY = 0f;
        var exitWest = Exit(-4, 0, true, path: 10); exitWest.HasFrontier = true; exitWest.FX = -25f; exitWest.FY = 0f;
        var wait = Row("wait", "wait");

        // 1. Pick ore1 with AIWayMemory connected beforehand, then TripStop with fog ahead and real-time observedCells=160 (prior Decide had 150)
        var rows1 = new List<GatherRow> { ore1, ore2, exitEast, exitWest, wait };
        var p1 = st.Decide(rows1, FObs(10f, 10, 150, mem), P);
        bool pickedOre1 = K(rows1, p1) == "dig:30,0";
        st.NoteEnd("dig:30,0", 1, "먼 목표 (30,0) 쪽으로 아는 땅에서 더 가까워질 길이 없어 멈춤(지금 직선 30칸·가장 가까웠던 30칸; 목표 쪽은 아직 못 본 땅(경계 6칸))", 12f, P, failedUnseen: true, observedCells: 160);
        var hint0 = st.FogHint(12.5f, 0f, 0f, 160);
        bool hintSet = hint0.HasValue && hint0.Value == (30, 0) && mem.Live.Count == 0;

        // 2. Adjacent far ore2 deferred in StepDefer (not AIWayMemory); exploration picked toward (30,0) even with NO remembered ores at all
        var rows2 = new List<GatherRow> { ore2, exitEast, exitWest, wait };
        var p2 = st.Decide(rows2, FObs(13f, 10, 160, mem), P);
        bool ore2Deferred = st.Excluded("dig:33,2", 13f) && mem.Live.Count == 0;
        bool exploresTowardHint = K(rows2, p2) == exitEast.Key && p2.Rule == "R6c-걸어서새곳";

        var stSoloHint = new GatherScriptState(10) { Way = mem };
        stSoloHint.Decide(new List<GatherRow> { ore1, wait }, FObs(0f, 10, 160, mem), P);
        stSoloHint.NoteEnd("dig:30,0", 1, "먼 목표 (30,0) 쪽으로 아는 땅에서 더 가까워질 길이 없어 멈춤(지금 직선 30칸·가장 가까웠던 30칸; 목표 쪽은 아직 못 본 땅(경계 6칸))", 1f, P, failedUnseen: true, observedCells: 160);
        var rowsNoRem = new List<GatherRow> { exitEast, exitWest, wait };
        var pSolo = stSoloHint.Decide(rowsNoRem, FObs(2f, 10, 160, mem), P);
        bool soloHintToward = K(rowsNoRem, pSolo) == exitEast.Key && pSolo.Rule == "R6c-걸어서새곳";

        // 3. 1-tile ObservedCells boundaries (SeenCells bucket stays constant at 10 throughout):
        //    - < 6s (t=17.9s, elapsed 5.9s) with +8 tiles (168) -> still held
        //    - >= 6s (t=18.1s, elapsed 6.1s) with +7 tiles (167) -> still held (also verifies NoteEnd used 160, not stale 150)
        //    - >= 6s (t=18.2s) with +8 tiles (168) -> released and ore2 selected
        var pBeforeMin = st.Decide(rows2, FObs(17.9f, 10, 168, mem), P);
        bool heldBefore6s = st.Excluded("dig:33,2", 17.9f) && K(rows2, pBeforeMin) != "dig:33,2";
        var pPlus7 = st.Decide(rows2, FObs(18.1f, 10, 167, mem), P);
        bool heldAtPlus7 = st.Excluded("dig:33,2", 18.1f) && K(rows2, pPlus7) != "dig:33,2";
        var pPlus8 = st.Decide(rows2, FObs(18.2f, 10, 168, mem), P);
        bool releasedAtPlus8 = !st.Excluded("dig:33,2", 18.2f) && K(rows2, pPlus8) == "dig:33,2" && mem.Live.Count == 0;

        // 4. Radius/distance boundaries and unified FogHint immediate invalidation (arrival and +24 observed tiles)
        var st2 = new GatherScriptState(2);
        st2.Decide(new List<GatherRow> { ore1, wait }, FObs(0f, 3, 50), P);
        st2.NoteEnd("dig:30,0", 1, "먼 목표 (30,0) 쪽으로 아는 땅에서 더 가까워질 길이 없어 멈춤(지금 직선 30칸·가장 가까웠던 30칸; 목표 쪽은 아직 못 본 땅(경계 4칸))", 1f, P, failedUnseen: true, observedCells: 50);
        st2.Decide(new List<GatherRow> { ore2, oreFarOther, oreNear, wait }, FObs(2f, 3, 50), P);
        bool scopeOk = st2.Excluded("dig:33,2", 2f) && !st2.Excluded("dig:50,0", 2f) && !st2.Excluded("dig:10,2", 2f);
        bool hintKeptAtPlus23 = st2.FogHint(10f, 0f, 0f, 50 + GatherScriptState.FogHintSeenGain - 1).HasValue;
        bool hintClearedByPlus24 = !st2.FogHint(10f, 0f, 0f, 50 + GatherScriptState.FogHintSeenGain).HasValue;

        var stArrive = new GatherScriptState(3);
        stArrive.Decide(new List<GatherRow> { ore1, wait }, FObs(0f, 3, 50), P);
        stArrive.NoteEnd("dig:30,0", 1, "먼 목표 (30,0) 쪽으로 아는 땅에서 더 가까워질 길이 없어 멈춤(지금 직선 30칸·가장 가까웠던 30칸; 목표 쪽은 아직 못 본 땅(경계 4칸))", 1f, P, failedUnseen: true, observedCells: 50);
        bool hintClearedOnArriveDirect = !stArrive.FogHint(2f, 25f, 0f, 50).HasValue;   // dist 5 <= 8 clears immediately before Decide

        // 5. Proximity release: far ore (33,2) deferred via TripZoneRest at (0,0) releases immediately when player approaches (25,2) (dist 8 <= 14),
        //    while HardFail on the same ore stays deferred on proximity
        var stProx = new GatherScriptState(4);
        stProx.Decide(new List<GatherRow> { ore1, wait }, FObs(0f, 5, 100), P);
        stProx.NoteEnd("dig:30,0", 1, "먼 목표 (30,0) 쪽으로 아는 땅에서 더 가까워질 길이 없어 멈춤(지금 직선 30칸·가장 가까웠던 30칸; 목표 쪽은 아직 못 본 땅(경계 4칸))", 1f, P, failedUnseen: true, observedCells: 100);
        stProx.Decide(new List<GatherRow> { ore2, exitEast, wait }, FObs(2f, 5, 100), P);
        bool farDeferred = stProx.Excluded("dig:33,2", 2f) && stProx.IsRememberedResting("dig:33,2", 33, 2, 33f, 2f);
        bool notRestingNear = !stProx.IsRememberedResting("dig:33,2", 33, 2, 8f, 3f);
        var ore2Near = Remembered(33, 2, 8f);
        var rowsNear = new List<GatherRow> { ore2Near, exitEast, wait };
        var pNear = stProx.Decide(rowsNear, FObs(3f, 5, 100, x: 25f, y: 2f), P);
        bool releasedOnApproach = !stProx.Excluded("dig:33,2", 3f) && K(rowsNear, pNear) == "dig:33,2";

        var stHard = new GatherScriptState(5);
        stHard.Decide(new List<GatherRow> { ore2, wait }, FObs(0f, 5, 100), P);
        stHard.NoteEnd("dig:33,2", 1, "도구 부족", 1f, P, observedCells: 100);
        stHard.Decide(new List<GatherRow> { ore2Near, wait }, FObs(3f, 5, 100, x: 25f, y: 2f), P);
        bool hardKeptNear = stHard.Excluded("dig:33,2", 3f) && stHard.IsRememberedResting("dig:33,2", 33, 2, 8f, 3f);

        // 6. Zone center update prunes previously deferred keys now outside the shifted radius
        var stShift = new GatherScriptState(6);
        var oreLeft = Remembered(23, 0, 23f);   // within 8 of (30,0), outside 8 of (36,0)
        var oreRight = Remembered(36, 0, 36f);  // within 8 of (30,0) -> updates zone center to (36,0)
        stShift.Decide(new List<GatherRow> { ore1, wait }, FObs(0f, 5, 100), P);
        stShift.NoteEnd("dig:30,0", 1, "먼 목표 (30,0) 쪽으로 아는 땅에서 더 가까워질 길이 없어 멈춤(지금 직선 30칸·가장 가까웠던 30칸; 목표 쪽은 아직 못 본 땅(경계 4칸))", 1f, P, failedUnseen: true, observedCells: 100);
        stShift.Decide(new List<GatherRow> { oreLeft, wait }, FObs(2f, 5, 100), P);
        bool leftDeferredBeforeShift = stShift.Excluded("dig:23,0", 2f);
        stShift.Decide(new List<GatherRow> { oreRight, wait }, FObs(3f, 5, 100), P);
        stShift.CommitKey = "dig:36,0"; stShift.CommitRunKey = "dig:36,0"; stShift.CommitCat = GatherScriptState.CatTarget;
        stShift.NoteEnd("dig:36,0", 1, "먼 목표 (36,0) 쪽으로 아는 땅에서 더 가까워질 길이 없어 멈춤(지금 직선 36칸·가장 가까웠던 36칸; 목표 쪽은 아직 못 본 땅(경계 4칸))", 4f, P, failedUnseen: true, observedCells: 100);
        bool leftReleasedAfterShift = !stShift.Excluded("dig:23,0", 4f);

        // 7. Wiring check in AIBrain.GatherScript.cs and AIBrain.Candidates.Explore.cs
        string gs = Src("AIBrain.GatherScript.cs"), ex = Src("AIBrain.Candidates.Explore.cs");
        bool wired = gs.Contains("s.FailedUnseen") && gs.Contains("AITravel.ObservedCount")
            && gs.Contains("f.ObservedCells = AITravel.ObservedCount;")
            && gs.Contains("IsRememberedResting(c.key, c.tile.x, c.tile.y, dist, now)")
            && gs.Contains("st.FogHint(now, mePos.x, mePos.y, obsNow)")
            && gs.Contains("GatherRememberedAllResting") && gs.Contains("GatherExploreToward")
            && ex.Contains("AIBrain.GatherExploreToward(lRemember, o.pos.xz, Time.realtimeSinceStartup)")
            && ex.Contains("AIBrain.GatherRememberedAllResting(lRemember, o.pos.xz, Time.realtimeSinceStartup)");

        Program.Check(pickedOre1 && hintSet && ore2Deferred && exploresTowardHint && soloHintToward
            && heldBefore6s && heldAtPlus7 && releasedAtPlus8
            && scopeOk && hintKeptAtPlus23 && hintClearedByPlus24 && hintClearedOnArriveDirect
            && farDeferred && notRestingNear && releasedOnApproach && hardKeptNear
            && leftDeferredBeforeShift && leftReleasedAfterShift && wired,
            $"GS trip-stop zone rest & fog hint: picked={pickedOre1} hint={hintSet} deferNoWayMem={ore2Deferred} exploreToward={exploresTowardHint} soloHint={soloHintToward} 6s={heldBefore6s} +7={heldAtPlus7} +8={releasedAtPlus8} scope={scopeOk} hint23={hintKeptAtPlus23} hint24={hintClearedByPlus24} arriveClear={hintClearedOnArriveDirect} prox=({farDeferred},{notRestingNear},{releasedOnApproach}) hard={hardKeptNear} shift=({leftDeferredBeforeShift},{leftReleasedAfterShift}) wired={wired}");
    }
}
