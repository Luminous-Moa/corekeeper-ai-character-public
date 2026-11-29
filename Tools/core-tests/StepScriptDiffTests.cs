// SSD: 실행층 정비 ① 커밋 1 — the common frame (Core/AIStepScript.cs) with the gather rules plugged in picks exactly what the
// gather script picked before it (설계 6장 "채집이 안 바뀌는지 확인" 2). The old script is a copy in OldGatherScript.cs.
// Every public call that changes a new state (Decide, NoteEnd, Leave, Away) is told to the watch here
// (StepScriptState.TestWatch): the same call goes to an old state of the same seed with the same rows, facts and numbers,
// and the pick (every field) and the state (every public field, the leave-outs, the counts) must be equal. Fields a test
// sets between calls are copied to the old state before the next call.
// Two parts:
//   SSD   random looks (seeded: rows of every kind, facts, skill ends, leave-outs, fights) with both choosing orders;
//         the watch then stays on for GS · GRO, so every existing gather scene runs through both
//   SSD2  the existing gather scenes compared
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

public static class StepScriptDiffTests
{
    sealed class Shadow { public OldGather.GatherScriptState Old; }
    static readonly ConditionalWeakTable<StepScriptState, Shadow> _shadow = new ConditionalWeakTable<StepScriptState, Shadow>();
    static int _ops, _decides, _diffs; static readonly List<string> _diffText = new List<string>();
    static bool _on;

    public static void Begin()
    {
        Program.Check(AIStepScripts.Rules.Count >= 1 && AIStepScripts.Rules[0] == GatherStepRules.It && AIStepScripts.For(GoalKind.Gather) == GatherStepRules.It && GatherStepRules.It.Area == "gather",
            "frame: the gather rules are the first area and own the gather steps");
        Program.Check(typeof(GatherScriptState).IsSubclassOf(typeof(StepScriptState)) && typeof(GatherScriptParams).IsSubclassOf(typeof(StepScriptParams))
            && typeof(GatherRow).IsSubclassOf(typeof(StepRow)) && typeof(GatherFacts).IsSubclassOf(typeof(StepFacts)) && typeof(GatherPick).IsSubclassOf(typeof(StepPick)),   // 이동탐험 커밋 2: an ancestor (the move side's class is between; its shape is MVD's)
            "frame: the gather state, numbers, rows, facts and picks are the frame's with the gather script's own fields added");
        Install();
        int before = _decides, diffs = _diffs;
        for (int seed = 1; seed <= 400; seed++) Random(seed, seed % 2 == 0);
        Program.Check(_diffs == diffs && _decides - before >= 400 * 60,
            $"differential: {(_decides - before)} random looks (400 runs, both choosing orders) pick and keep exactly what the old gather script did (differences {_diffs - diffs}){First()}");
        // the frame's interface gives the same pick as the direct call
        var rows = new List<GatherRow> { new GatherRow { Kind = "mine", Key = "mine:3,0", ExKey = "mine:3,0", Progress = true, Dist = 3f, X = 3, HasPos = true }, new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" } };
        var a = new GatherScriptState(7); var b = (GatherScriptState)GatherStepRules.It.NewState(7);
        var pa = a.Decide(rows, new GatherFacts { Now = 1f, Hp = 100, MaxHp = 100 }, GatherScriptParams.Default);
        var pb = GatherStepRules.It.Pick(rows, new GatherFacts { Now = 1f, Hp = 100, MaxHp = 100 }, b);
        Program.Check(pa.Index == pb.Index && pa.Rule == pb.Rule && pa.Why == pb.Why && GatherStepRules.It.BlockedWhy(b, pb) == null
            && GatherStepRules.It.Progress(b, new GatherFacts { GoalCount = 1 }, new GatherFacts { GoalCount = 2 }) && !GatherStepRules.It.Progress(b, new GatherFacts { GoalCount = 2 }, new GatherFacts { GoalCount = 2 }),
            "frame: IStepRules.Pick of the gather rules = GatherScriptState.Decide; its progress is a goal item, a new cell or a move");
    }

    public static void End()
    {
        if (!_on) { Program.Check(true, "differential of the existing scenes: run with all groups (SSD before GS) to compare them"); return; }
        Program.Check(_diffs == 0 && _decides > 400 * 60 + 300,
            $"differential: the existing gather scenes (GS · GRO) — {_ops} calls, {_decides} looks in all — pick and keep exactly what the old gather script did (differences {_diffs}){First()}");
        StepScriptState.TestWatch = null; _on = false;
    }

    static string First() => _diffText.Count == 0 ? "" : " — first: " + string.Join(" | ", _diffText.Take(3));

    static void Install() { StepScriptState.TestWatch = Watch; _on = true; }

    static void Watch(StepScriptState st, string op, object[] a, bool after, object res)
    {
        if (!(st is GatherScriptState g)) return;
        var sh = _shadow.GetValue(st, s => new Shadow { Old = new OldGather.GatherScriptState(((GatherScriptState)s).Seed) });
        if (!after) { Copy(g, sh.Old, settableOnly: true); return; }
        _ops++;
        float now = 0f;
        switch (op)
        {
            case "Decide":
            {
                _decides++;
                var rows = ((IList<GatherRow>)a[0]).Select(r => Conv<OldGather.GatherRow>(r)).ToList();
                var f = Conv<OldGather.GatherFacts>(a[1]); now = ((GatherFacts)a[1]).Now;
                var op2 = sh.Old.Decide(rows, f, Conv<OldGather.GatherScriptParams>(a[2]));
                Same("pick", res, op2);
                break;
            }
            case "NoteEnd": now = (float)a[3]; sh.Old.NoteEnd((string)a[0], (int)a[1], (string)a[2], now, Conv<OldGather.GatherScriptParams>(a[4])); break;
            case "Leave": now = (float)a[3]; sh.Old.Leave((string)a[0], (float)a[1], (string)a[2], now); break;
            case "Away": sh.Old.Away(); break;
        }
        Same("state after " + op, g, sh.Old);
        Eq("Seed", g.Seed, sh.Old.Seed); Eq("Draws", g.Draws, sh.Old.Draws);
        Eq("excluded", g.ExcludedCount(now) + " " + g.ExcludedText(now, 64), sh.Old.ExcludedCount(now) + " " + sh.Old.ExcludedText(now, 64));
        Eq("stats", g.StatsText(1f, 1), sh.Old.StatsText(1f, 1));
    }

    static void Eq(string what, object x, object y) { if (!Equals(x, y)) Diff($"{what}: new '{x}' old '{y}'"); }
    static void Diff(string s) { _diffs++; if (_diffText.Count < 10) _diffText.Add(s); }

    static readonly HashSet<string> NewDefaultOk = new HashSet<string> { "NDetonate", "Detonate", "DetonateNote", "DetonateOutNote" };
    static IEnumerable<FieldInfo> Fields(Type t) => t.GetFields(BindingFlags.Public | BindingFlags.Instance);

    // every public field of the new object against the old object's field of the same name
    static void Same(string what, object n, object o)
    {
        var ot = o.GetType();
        foreach (var fn in Fields(n.GetType()))
        {
            var fo = ot.GetField(fn.Name, BindingFlags.Public | BindingFlags.Instance);
            // 폭발 벽 2차 C5: the lighting's own fields (rows that may be lit never come in the old scenes) must stay at their default
            if (fo == null && NewDefaultOk.Contains(fn.Name)) { object v = fn.GetValue(n); if (!(v == null || Equals(v, false) || Equals(v, 0) || Equals(v, ""))) Diff($"{what}: new field {fn.Name} '{v}' is not its default"); continue; }
            if (fo == null) { Diff($"{what}: field {fn.Name} has no old counterpart"); continue; }
            object a = fn.GetValue(n), b = fo.GetValue(o);
            if (a is System.Collections.IEnumerable && !(a is string)) continue;   // the counts per rule are compared through StatsText
            if (!Equals(a, b)) Diff($"{what}: {fn.Name} new '{a}' old '{b}'");
        }
        foreach (var fo in Fields(ot)) if (n.GetType().GetField(fo.Name, BindingFlags.Public | BindingFlags.Instance) == null) Diff($"{what}: old field {fo.Name} missing in the new");
    }

    static T Conv<T>(object n) where T : new()
    {
        var o = new T(); Copy(n, o, settableOnly: false); return o;
    }
    static void Copy(object n, object o, bool settableOnly)
    {
        var ot = o.GetType();
        foreach (var fn in Fields(n.GetType()))
        {
            if (fn.IsInitOnly || fn.IsLiteral) continue;
            var fo = ot.GetField(fn.Name, BindingFlags.Public | BindingFlags.Instance);
            if (fo == null || fo.IsInitOnly) continue;
            fo.SetValue(o, fn.GetValue(n));
        }
    }

    // ---- random looks: a small key space so that keys come back (leave-outs, retries, a trip's head), every row kind, facts
    // that move, skill ends of what was picked (done / failed / cancelled, a tool-short and an explosive-wall reason), fights
    static void Random(int seed, bool routeOrder)
    {
        var rng = new System.Random(seed * 7919);
        var P = routeOrder ? GatherScriptParams.Default : new GatherScriptParams { RouteOrder = false };
        var st = new GatherScriptState((uint)seed * 2654435761u);
        float now = rng.Next(0, 5); int hp = 100, hunger = 80, have = 0, seen = 100; float x = 0, y = 0;
        string running = "";
        GatherRow F(string kind, string key, bool progress, float dist, int tx, int ty)
        {
            var r = new GatherRow { Kind = kind, Key = key, Progress = progress, Dist = dist, X = tx, Y = ty, HasPos = kind == "mine" || kind == "dig" || kind == "gather_group" || kind == "pickup" || kind == "break" || kind == "root",
                ExKey = GatherScriptState.ExKeyOf(kind, key, "CopperOre", tx, ty) };
            if (rng.NextDouble() < 0.3) r.EnemyDist = (float)(rng.NextDouble() * 20);
            if (rng.NextDouble() < 0.03) r.OneHitEnemy = true;
            if (rng.NextDouble() < 0.2) r.FightDist = (float)(rng.NextDouble() * 15);
            if (rng.NextDouble() < 0.05) r.Explosive = true;
            if (rng.NextDouble() < 0.4) { r.Walk = rng.Next(0, 40); r.Walls = rng.Next(0, 4); }
            return r;
        }
        for (int look = 0; look < 70; look++)
        {
            var rows = new List<GatherRow>();
            int n = rng.Next(0, 12);
            for (int i = 0; i < n; i++)
            {
                int tx = rng.Next(-6, 7), ty = rng.Next(-6, 7); float d = (float)Math.Sqrt(tx * tx + ty * ty) + (float)rng.NextDouble();
                switch (rng.Next(0, 17))
                {
                    case 0: case 1: rows.Add(F("mine", $"mine:{tx},{ty}", rng.NextDouble() < 0.85, d, tx, ty)); break;
                    case 2: { var r = F("gather_group", $"gather:mine:{tx},{ty}|mine:{tx + 1},{ty}", true, d, tx, ty); r.Group = rng.Next(2, 5); rows.Add(r); break; }
                    case 3: { var r = F("dig", $"dig:{tx * 5},{ty * 5}", true, d * 5, tx * 5, ty * 5); r.Remembered = true; rows.Add(r); break; }
                    case 4: { var r = F("pickup", $"pickup:{tx},{ty}", true, d, tx, ty); r.ComesByItself = rng.NextDouble() < 0.5; rows.Add(r); break; }
                    case 5: { var r = F(rng.NextDouble() < 0.5 ? "explore" : "travel_turn", $"travel:area:1:{tx},{ty}", false, 3f, tx, ty); r.ExitMark = rng.NextDouble() < 0.5 ? AIExploreJudge.ExitNew : AIExploreJudge.ExitKnown; r.Path = rng.Next(1, 30); r.Entrance = rng.NextDouble() < 0.1; r.DeadEnd = rng.NextDouble() < 0.08; rows.Add(r); break; }
                    case 6: { var r = F("dig", $"dig:{tx},{ty}", false, 6f, tx, ty); bool nw = rng.NextDouble() < 0.5; r.DigMark = nw ? AIExploreJudge.DigNew : AIExploreJudge.DigOut; r.DigOut = !nw; rows.Add(r); break; }
                    case 7: { var r = F("eat", "eat:" + rng.Next(0, 3), false, 0f, 0, 0); r.Heal = rng.NextDouble() < 0.5; if (r.Heal) { r.HealHp = 15 + 25 * (r.Key[r.Key.Length - 1] - '0'); r.HealsOverTime = r.Key.EndsWith("2"); } { int kd = r.Key[r.Key.Length - 1] - '0'; r.HungerAdd = kd == 1 && !r.Heal ? 0 : 5 + 10 * kd; r.EffectSeconds = kd == 2 ? 600 : kd == 1 ? 0 : -1; r.EffectSum = 10 * kd; r.Hurts = kd == 2 && !r.Heal; r.Medicine = kd == 0 && r.Heal; } rows.Add(r); break; }   // 체력 먹기: heals 15 / 40 / 65; 배고픔 순서: hunger / effects / hurts / medicine by key (no extra draw)
                    case 8: rows.Add(F("retreat", "retreat", false, 0f, 0, 0)); break;
                    case 9: rows.Add(F("away", "away", false, 0f, 0, 0)); break;
                    case 10: rows.Add(F("continue", running == "" ? "continue" : running, false, 0f, 0, 0)); break;
                    case 11: rows.Add(F("wait", "wait", false, 0f, 0, 0)); break;
                    case 12: { var r = F("expedition_resume", "resume:" + rng.Next(0, 2), true, 2f, tx, ty); rows.Add(r); break; }
                    case 13: rows.Add(F(rng.NextDouble() < 0.5 ? "craft" : "goto", "step:" + rng.Next(0, 3), rng.NextDouble() < 0.7, 4f, tx, ty)); break;
                    case 14: rows.Add(F("request_plan", "request_plan", false, 0f, 0, 0)); break;
                    case 15: rows.Add(F("break", $"break:{tx},{ty}", true, d, tx, ty)); break;
                    default: rows.Add(F("root", $"root:{tx},{ty}", rng.NextDouble() < 0.5, d, tx, ty)); break;
                }
            }
            now += rng.NextDouble() < 0.05 ? 20f + (float)rng.NextDouble() * 30f : 0.2f + (float)rng.NextDouble() * 9f;
            hp = Math.Max(5, Math.Min(100, hp + rng.Next(-25, 26))); hunger = Math.Max(0, Math.Min(100, hunger + rng.Next(-15, 12)));
            if (rng.NextDouble() < 0.2) have += rng.Next(1, 3);
            if (rng.NextDouble() < 0.3) seen += rng.Next(1, 20);
            x += rng.Next(-4, 5) * (rng.NextDouble() < 0.1 ? 4 : 1); y += rng.Next(-4, 5);
            if (rng.NextDouble() < 0.6 && st.CommitRunKey != "") running = st.CommitRunKey; else if (rng.NextDouble() < 0.5) running = ""; else running = "mine:" + rng.Next(-3, 4) + ",0";
            var f = new GatherFacts
            {
                Now = now, X = x, Y = y, Hp = hp, MaxHp = 100, Hunger = rng.NextDouble() < 0.1 ? -1 : hunger,
                EnemyDist = rng.NextDouble() < 0.35 ? (float)(rng.NextDouble() * 16) : -1f, OneHitNear = rng.NextDouble() < 0.04,
                GoalCount = have, SeenCells = rng.NextDouble() < 0.05 ? -1 : seen, RunningKey = running,
                WatchStalled = rng.NextDouble() < 0.1, WatchTravelLike = rng.NextDouble() < 0.1, ReplanPending = rng.NextDouble() < 0.1, BagFull = rng.NextDouble() < 0.03,
                HotPending = (int)now % 4 == 0 ? 12 : 0, HotLeft = (int)now % 4 == 0 ? 5f : 0f,   // 체력 먹기: a running heal over time now and then (no extra draw)
            };
            st.Decide(rows, f, P);
            double e = rng.NextDouble();
            if (e < 0.35)
            {
                string[] why = { "", "막힘", "도구 부족: 벽", AIExploreJudge.ExplosiveStopText + " · 벽 0개 뚫음", "길 없음" };
                st.NoteEnd(rng.NextDouble() < 0.8 ? st.CommitRunKey : "mine:1,1", rng.Next(0, 3), why[rng.Next(0, why.Length)], now + 0.1f, P);
            }
            else if (e < 0.40 && rows.Count > 0) st.Leave(rows[rng.Next(0, rows.Count)].ExKey, 5f, "고른 뒤 다시 보니 못 함", now + 0.1f);
            else if (e < 0.45) st.Away();
        }
    }
}
