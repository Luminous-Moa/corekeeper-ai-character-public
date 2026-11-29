// MVD: 이동탐험 커밋 2 (옮기기, 설계 3-4) — the gather script with its exploration rules moved into the move-side classes
// (StepRow ← MoveRow ← GatherRow …, MoveScriptState.ExploreStep / WanderWatch / the head, Core/AIMoveScript.cs) picks and
// keeps exactly what it did right before the move. The script as it was is a copy in PreMoveGather.cs (namespace PreMove:
// Core/AIGatherScript.cs + AIGatherHead.cs + AIGatherMix.cs at 8ad1b7f0, the limited edition in).
// Compare every pick and surviving state field with the earlier script after each decision, skill end,
// exclusion and reset. The historical copy retains the retired edition’s Mix field at its null default.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

public static class MoveDiffTests
{
    sealed class Shadow { public PreMove.GatherScriptState Old; public bool Own; }
    static readonly ConditionalWeakTable<StepScriptState, Shadow> _shadow = new ConditionalWeakTable<StepScriptState, Shadow>();
    static readonly ConditionalWeakTable<object, object> _twin = new ConditionalWeakTable<object, object>();   // a new DetonateLimits → its old counterpart
    static int _ops, _decides, _diffs; static readonly List<string> _diffText = new List<string>();
    static bool _on, _own;
    static readonly SortedDictionary<string, int> _saw = new SortedDictionary<string, int>(StringComparer.Ordinal);
    // private fields of the new state that the old one never had (커밋 2b: the running exploration's record for NewGroundNear) —
    // they change no pick; left out of the comparison (agreed with the gather side)
    // 커밋 4: _room / _prevRoom / _backOnly — M-포기한땅뿐's own (the room stood in before; off for the gather script: ExploreAsk.GivenUpOnly false)
    static readonly HashSet<string> NewOnly = new HashSet<string>(StringComparer.Ordinal) { "_run", "_room", "_prevRoom", "_backOnly", "_hand", "_goalHave", "_commitHave", "_wayIn", "_more", "_noWay", "_stallObjects", "_runObject" };   // _hand: 채집 손 규칙's own state (Core/AIGatherHand.cs), untouched while GatherFacts.Hand is off; _wayIn: 들어온 길 뒤 갈래's look-long hand-over, -1 while MoveFacts.WayInHead is off; _more: 채집 이어 캐기's (Core/AIGatherMore.Script.cs), untouched while GatherFacts.More is off; _stallObjects / _runObject: 버섯 부수기 검수 1 중1, read only with GatherFacts.StallObjects
    // _goalHave · _commitHave: 채집 얻음 셈 (have-fix) — the goal items item by item beside _goal · _commitGoal (compared as before);
    // without GatherFacts.GoalBag they are the one number, so the picks stay the old copy's
    // public fields added since the move — read only by rules that are off for the gather script; allowed in the shape check
    // when their default is what the rows had before (none). With the class, so the same name in another class is not allowed
    // by accident. 커밋 4: MoveRow.ToRooms (M-포기한땅뿐, read only with ExploreAsk.GivenUpOnly — the move area)
    // 채집 손 규칙 (handrule-design 1-3): public fields added to the gather numbers, rows and facts — read only with the hand rules on
    // (GatherFacts.Hand, gatherhand.on); allowed in the shape check when their default is what the rows and facts had before (none)
    // (검수: with the class, so the same name in another class is not allowed by accident)
    static readonly HashSet<string> NewPub = new HashSet<string>(StringComparer.Ordinal) {
        "GatherRow.ToRooms",
        "GatherFacts.WayInHead", "GatherRow.EntranceAhead",   // 들어온 길 뒤 갈래 (손규칙기본켬 2026-11-15): read only with gatherentrance.on (false: the head-keep as before)
        "GatherScriptParams.Q1NearCost", "GatherScriptParams.Q1NewTiles", "GatherScriptParams.Q1DigExtra", "GatherScriptParams.Q1Hp", "GatherScriptParams.Q1HpBack",
        "GatherScriptParams.Q1DeferYesSeconds", "GatherScriptParams.HandAskSeconds", "GatherScriptParams.Q1NoTargetSeconds",
        "GatherScriptParams.Q2Bag", "GatherScriptParams.Q2ManyOres", "GatherScriptParams.Q2EnemyTiles", "GatherScriptParams.Q2Hp", "GatherScriptParams.Q2WallTiles",
        "GatherScriptParams.Q2Limit", "GatherScriptParams.Q2LimitMany", "GatherScriptParams.Q2StartSeconds", "GatherScriptParams.Q2LeftTiles",
        "GatherRow.Hits", "GatherRow.OffOre", "GatherRow.Side", "GatherRow.Item", "GatherRow.OreSeen", "GatherRow.Rec", "GatherRow.Seen",
        "GatherRow.BaseWalls", "GatherRow.BaseAnyWalls", "GatherRow.BasePlanWalls", "GatherRow.BaseWallBy",   // 기지벽 (basewall-20261114): record only, -1 / "" not read
        "GatherFacts.Hand", "GatherFacts.HandQ2", "GatherFacts.FromAbove", "GatherFacts.PickDur", "GatherFacts.PickSpare", "GatherFacts.BagEmpty",
        "GatherFacts.GoalMissing", "GatherFacts.AimedEnemy", "GatherFacts.GoalLeft", "GatherFacts.Downs", "GatherFacts.HandMore",
        "GatherFacts.GoalBag", "GatherFacts.GoalItems",   // 채집 얻음 셈 (have-fix): the bag item by item (null: GoalCount as before)
        "GatherRow.More", "GatherRow.MoreOut", "GatherFacts.More",   // 채집 이어 캐기 (Core/AIGatherMore.cs): read only with GatherFacts.More (false / "": the script as before)
        "GatherFacts.RunAt", "GatherFacts.RunX", "GatherFacts.RunY",   // 뿌리 남은 결함 ③ (rootfix2): a root group's root now, read only by Detour with RunAt (false: the running key's tile as before; set only for the current root of an all-root group)
        "GatherRow.BaseCell", "GatherFacts.InBase", "GatherFacts.BaseTrapped", "GatherFacts.BaseWayOut",   // G-1 (채집이동합본실기 2026-11-16, 고침 3): read only with the hand rules on (GatherFacts.Hand; -1 / false / "": the script as before)
        "GatherFacts.NoWay",   // 채집 NoWay 읽기 (Core/AIGatherNoWay.cs): the build's move-common marks, null unless movecommon.on (the script as before)
        "GatherFacts.StallObjects", "GatherFacts.RunObject" };   // 버섯 부수기 무진척 (2026-11-22): read only with StallObjects (false / "": the stall step as before; on in the game)

    const BindingFlags Inst = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
    const BindingFlags Pub = BindingFlags.Public | BindingFlags.Instance;

    public static void Begin()
    {
        Shape();
        var saved = StepScriptState.TestWatch;
        StepScriptState.TestWatch = Watch; _own = true;   // the runs below are compared here only (SSD's old copy has no head: rows with the verdict's cell differ there on purpose)
        int before = _decides, diffs = _diffs;
        try { for (int seed = 1; seed <= 600; seed++) Random(seed); }
        finally { _own = false; StepScriptState.TestWatch = saved; StepScriptState.TestWatch += Watch; _on = true; }
        Program.Check(_diffs == diffs && _decides - before >= 600 * 80,
            $"differential: {_decides - before} random looks (600 runs: exits with the verdict's cell, digs, known exits, a body in place) pick and keep exactly what the gather script did before the move — every field of the state, public or not (differences {_diffs - diffs}){First()}");
        string[] rules = { "R6c-걸어서새곳", "R6c-갈래유지", "R6d-파서새곳", "R6e-파서나감", "R6f-가본출구", "R5-기다리며탐험", "R6-탐험계속", "R6b-기억한대상",
            "note:맴돎", "note:같은 출구를 되풀이", "out:막다른 길", "head:닿음", "head:못 닿음", "head:출구가 더 없음", "head:옮겨 가", "head:빠졌거나 없음", "head:전에도 같은 갈래", "head:탐험이 실패함",
            "score:다녀간", "score:가던 방향", "score:기억한 목표 대상 쪽", "score:방금 나온 출구", "score:포기한 갈래 근처" };
        var missing = rules.Where(r => !_saw.ContainsKey(r)).ToList();
        Program.Check(missing.Count == 0, $"differential: the random runs went through every moved rule and release ({string.Join(", ", rules.Select(r => r + " " + (_saw.TryGetValue(r, out int n) ? n : 0)))}){(missing.Count > 0 ? " — never: " + string.Join(", ", missing) : "")}");
    }

    // SSD2 takes every watch off (StepScriptState.TestWatch = null): put this one back for GSD · GHW
    public static void Rehook()
    {
        if (!_on) { Program.Check(true, "the watch of the existing scenes: run with all groups (MVD before GS) to compare them"); return; }
        StepScriptState.TestWatch -= Watch; StepScriptState.TestWatch += Watch;
        Program.Check(_diffs == 0 && _ops > 0, $"differential: the existing gather scenes so far (GS · DET · GRO) — {_ops} calls, {_decides} looks — as before the move (differences {_diffs}){First()}");
    }

    public static void End()
    {
        if (!_on) { Program.Check(true, "differential of the existing scenes: run with all groups (MVD before GS, MVD1 after SSD2) to compare them"); return; }
        Program.Check(_diffs == 0 && _sceneLooksWithCell > 100,
            $"differential: the existing gather scenes with the verdict's cell too (GSD · GHW: {_sceneLooksWithCell} looks with such rows) — {_ops} calls, {_decides} looks in all — pick and keep exactly what the gather script did before the move (differences {_diffs}){First()}");
        StepScriptState.TestWatch -= Watch; _on = false;
    }
    static int _sceneLooksWithCell;

    static string First() => _diffText.Count == 0 ? "" : " — first: " + string.Join(" | ", _diffText.Take(4));
    static void Diff(string s) { _diffs++; if (_diffText.Count < 12) _diffText.Add(s); }
    static void Saw(string what) { _saw[what] = _saw.TryGetValue(what, out int n) ? n + 1 : 1; }

    // ---- the shape: the chains of 설계 3-2, nothing hidden, no public field more or less than before the move
    static IEnumerable<Type> Chain(Type t) { for (; t != null && t != typeof(object); t = t.BaseType) yield return t; }
    static void Shape()
    {
        Program.Check(typeof(GatherScriptState).BaseType == typeof(MoveScriptState) && typeof(MoveScriptState).BaseType == typeof(StepScriptState)
            && typeof(GatherScriptParams).BaseType == typeof(MoveScriptParams) && typeof(MoveScriptParams).BaseType == typeof(StepScriptParams)
            && typeof(GatherRow).BaseType == typeof(MoveRow) && typeof(MoveRow).BaseType == typeof(StepRow)
            && typeof(GatherFacts).BaseType == typeof(MoveFacts) && typeof(MoveFacts).BaseType == typeof(StepFacts)
            && typeof(GatherPick).BaseType == typeof(MovePick) && typeof(MovePick).BaseType == typeof(StepPick),
            "shape: the chains are frame ← move ← gather for the state, the numbers, the rows, the facts and the picks (설계 3-2)");
        var twice = new List<string>(); var pubDiff = new List<string>();
        foreach (var (n, o) in new[] { (typeof(GatherScriptState), typeof(PreMove.GatherScriptState)), (typeof(GatherScriptParams), typeof(PreMove.GatherScriptParams)), (typeof(GatherRow), typeof(PreMove.GatherRow)),
            (typeof(GatherFacts), typeof(PreMove.GatherFacts)), (typeof(GatherPick), typeof(PreMove.GatherPick)) })
        {
            var seen = new HashSet<string>();
            foreach (var t in Chain(n)) foreach (var f in t.GetFields(Inst | BindingFlags.Static)) if (!seen.Add(f.Name)) twice.Add(n.Name + "." + f.Name);
            var a = new SortedSet<string>(n.GetFields(Pub).Select(f => f.Name + ":" + TypeName(f.FieldType)), StringComparer.Ordinal);
            var b = new SortedSet<string>(o.GetFields(Pub).Select(f => f.Name + ":" + TypeName(f.FieldType)), StringComparer.Ordinal);
            foreach (var x in a) if (!b.Contains(x) && !NewPub.Contains(n.Name + "." + x.Substring(0, x.IndexOf(':')))) pubDiff.Add("+" + n.Name + "." + x);
            foreach (var x in b) if (!a.Contains(x) && !(o == typeof(PreMove.GatherScriptState) && x == "Mix:GatherMixState")) pubDiff.Add("-" + n.Name + "." + x);
            // the defaults came along (-1 for SeenCells, HeadWalk, Visits, GateSteps, ToHead, ToHeadOut …)
            if (n != typeof(GatherScriptState)) { string da = DumpOld(Activator.CreateInstance(n)), db = Dump(Activator.CreateInstance(o)); if (da != db) pubDiff.Add("default of " + n.Name + ": new " + da + " old " + db); }
        }
        Program.Check(twice.Count == 0, "shape: no field of one name twice in a chain (a lower one would hide the upper one's value)" + (twice.Count > 0 ? ": " + string.Join(", ", twice) : ""));
        Program.Check(pubDiff.Count == 0, "shape: the move added and took no public field of the gather state, numbers, rows, facts, picks, and every default is the same" + (pubDiff.Count > 0 ? ": " + string.Join(", ", pubDiff.Take(8)) : ""));
    }
    // a default object's fields without the new ones (NewPub)
    static string DumpOld(object v) => "<" + string.Join(" ", AllFields(v.GetType()).Where(kv => !NewPub.Contains(v.GetType().Name + "." + kv.Key)).Select(kv => kv.Key + "=" + Dump(kv.Value.GetValue(v), 1))) + ">";
    static string TypeName(Type t) => t.Namespace == "PreMove" ? t.Name : t.IsGenericType ? t.Name + "<" + string.Join(",", t.GetGenericArguments().Select(TypeName)) + ">" : t.IsArray ? TypeName(t.GetElementType()) + "[]" : t.Name;

    // ---- the watch: the same call to the old state, then everything compared
    static void Watch(StepScriptState st, string op, object[] a, bool after, object res)
    {
        if (!(st is GatherScriptState g)) return;
        var sh = _shadow.GetValue(st, s => new Shadow { Old = new PreMove.GatherScriptState(((GatherScriptState)s).Seed), Own = _own });
        if (!after) { Sync(g, sh.Old); return; }
        _ops++;
        switch (op)
        {
            case "Decide":
            {
                _decides++;
                var nrows = (IList<GatherRow>)a[0];
                if (!sh.Own) foreach (var r in nrows) if (r.HasFrontier) { _sceneLooksWithCell++; break; }
                var rows = nrows.Select(r => Conv<PreMove.GatherRow>(r)).ToList();
                var op2 = sh.Old.Decide(rows, Conv<PreMove.GatherFacts>(a[1]), Conv<PreMove.GatherScriptParams>(a[2]));
                Same("pick", res, op2);
                break;
            }
            case "NoteEnd": sh.Old.NoteEnd((string)a[0], (int)a[1], (string)a[2], (float)a[3], Conv<PreMove.GatherScriptParams>(a[4])); break;
            case "Leave": sh.Old.Leave((string)a[0], (float)a[1], (string)a[2], (float)a[3]); break;
            case "Away": sh.Old.Away(); break;
        }
        State("state after " + op, g, sh.Old);
    }

    static void State(string what, GatherScriptState g, PreMove.GatherScriptState old)
    {
        Same(what, g, old);
        foreach (string p in new[] { "Seed", "Draws", "HeadOn", "HeadX", "HeadY", "HeadAt", "HeadTurns", "HeadDropWhy" })
        {
            var pn = g.GetType().GetProperty(p, Pub); var po = old.GetType().GetProperty(p, Pub);
            if (pn == null || po == null) { Diff($"{what}: property {p} missing ({(pn == null ? "new" : "old")})"); continue; }
            string x = Dump(pn.GetValue(g)), y = Dump(po.GetValue(old));
            if (x != y) Diff($"{what}: {p} new {x} old {y}");
        }
    }

    // every instance field (public or not) of the whole chain, by name
    static readonly Dictionary<Type, SortedDictionary<string, FieldInfo>> _fields = new Dictionary<Type, SortedDictionary<string, FieldInfo>>();
    static SortedDictionary<string, FieldInfo> AllFields(Type t)
    {
        if (_fields.TryGetValue(t, out var m)) return m;
        m = new SortedDictionary<string, FieldInfo>(StringComparer.Ordinal);
        foreach (var c in Chain(t)) foreach (var f in c.GetFields(Inst)) if (!m.ContainsKey(f.Name)) m[f.Name] = f;
        return _fields[t] = m;
    }
    static void Same(string what, object n, object o)
    {
        var fn = AllFields(n.GetType()); var fo = AllFields(o.GetType());
        foreach (var kv in fn)
        {
            if (NewOnly.Contains(kv.Key)) continue;
            if (!fo.TryGetValue(kv.Key, out var of)) { Diff($"{what}: field {kv.Key} has no old counterpart"); continue; }
            string x = Dump(kv.Value.GetValue(n)), y = Dump(of.GetValue(o));
            if (x != y) Diff($"{what}: {kv.Key} new {Short(x)} old {Short(y)}");
        }
        foreach (var kv in fo) if (!fn.ContainsKey(kv.Key) && !(o is PreMove.GatherScriptState && kv.Key == "Mix" && kv.Value.GetValue(o) == null)) Diff($"{what}: old field {kv.Key} missing in the new");
    }
    static string Short(string s) => s.Length <= 160 ? s : s.Substring(0, 160) + "…";

    // a value as text, whatever class holds it (the old and the new classes differ by namespace only)
    static string Dump(object v, int depth = 0)
    {
        if (v == null) return "null";
        if (depth > 6) return "…";
        switch (v)
        {
            case string s: return "\"" + s + "\"";
            case float f: return f.ToString("R", CultureInfo.InvariantCulture);
            case double d: return d.ToString("R", CultureInfo.InvariantCulture);
            case bool b: return b ? "true" : "false";
            case Delegate _: return "<fn>";
            case ITuple t: { var l = new List<string>(); for (int i = 0; i < t.Length; i++) l.Add(Dump(t[i], depth + 1)); return "(" + string.Join(",", l) + ")"; }
            case IDictionary dict: { var l = new List<string>(); foreach (DictionaryEntry e in dict) l.Add(Dump(e.Key, depth + 1) + "=" + Dump(e.Value, depth + 1)); l.Sort(StringComparer.Ordinal); return "{" + string.Join(",", l) + "}"; }
            case IEnumerable en: { var l = new List<string>(); foreach (var e in en) l.Add(Dump(e, depth + 1)); return "[" + string.Join(",", l) + "]"; }
        }
        var ty = v.GetType();
        if (ty.IsPrimitive || ty.IsEnum) return Convert.ToString(v, CultureInfo.InvariantCulture);
        return "<" + string.Join(" ", AllFields(ty).Select(kv => kv.Key + "=" + Dump(kv.Value.GetValue(v), depth + 1))) + ">";
    }

    // ---- new → old: a row, the facts, the numbers (public fields by name); what a test set on a state between two calls
    static readonly Dictionary<(Type, Type), (FieldInfo n, FieldInfo o)[]> _pairs = new Dictionary<(Type, Type), (FieldInfo, FieldInfo)[]>();
    static (FieldInfo n, FieldInfo o)[] Pairs(Type n, Type o)
    {
        if (_pairs.TryGetValue((n, o), out var p)) return p;
        var l = new List<(FieldInfo, FieldInfo)>();
        foreach (var fn in n.GetFields(Pub))
        {
            if (fn.IsInitOnly || fn.IsLiteral) continue;
            var fo = o.GetField(fn.Name, Pub);
            if (fo == null || fo.IsInitOnly || !fo.FieldType.IsAssignableFrom(fn.FieldType)) continue;
            l.Add((fn, fo));
        }
        return _pairs[(n, o)] = l.ToArray();
    }
    static T Conv<T>(object n) where T : new()
    {
        var o = new T();
        foreach (var (fn, fo) in Pairs(n.GetType(), typeof(T))) fo.SetValue(o, fn.GetValue(n));
        return o;
    }
    static readonly FieldInfo DetNew = typeof(GatherScriptState).GetField("_det", BindingFlags.NonPublic | BindingFlags.Instance);
    static void Sync(GatherScriptState g, PreMove.GatherScriptState old)
    {
        foreach (var (fn, fo) in Pairs(g.GetType(), old.GetType())) fo.SetValue(old, fn.GetValue(g));
        // the limits a test handed in (ShareLimits: one object for several states) or changed
        var nd = (DetonateLimits)DetNew.GetValue(g);
        var od = (PreMove.DetonateLimits)_twin.GetValue(nd, _ => new PreMove.DetonateLimits());
        od.Tries.Clear(); foreach (var kv in nd.Tries) od.Tries[kv.Key] = new List<float>(kv.Value);
        od.Out.Clear(); foreach (var kv in nd.Out) od.Out[kv.Key] = kv.Value;
        old.ShareLimits(od);
    }

    // ---- random runs made for the moved rules. A run has a few gates that stay (so an exit comes back look after look: the
    // head, the visits, the wander watches, the leave-outs), each with the new ground its verdict tells; the body mostly
    // stays near; targets come seldom in most runs (the exploration decides), often in some.
    static void Random(int seed)
    {
        var rng = new System.Random(seed * 104729);
        GatherScriptParams P;
        switch (seed % 6)
        {
            case 1: P = new GatherScriptParams { RouteOrder = false }; break;
            case 2: P = new GatherScriptParams { HeadKeep = false }; break;
            case 3: P = new GatherScriptParams { HeadAgainSeconds = 0f, HeadDetourTiles = 100000f }; break;
            case 4: P = new GatherScriptParams { HeadMaxSeconds = 8f, HeadDropSeconds = 15f, KnownExitTries = 6, LoopExcludeSeconds = 12f, StallExcludeSeconds = 9f }; break;
            default: P = GatherScriptParams.Default; break;
        }
        var st = new GatherScriptState((uint)seed * 2654435761u);
        double targetRate = seed % 5 == 0 ? 0.5 : seed % 5 == 1 ? 0.0 : 0.08;
        double dangerRate = seed % 7 == 0 ? 0.25 : 0.03;
        // the gates of this run: where, the new ground through it, how often it is a known exit / the way in / a dead end
        int ng = rng.Next(2, 6);
        var gate = new (int x, int y, int fx, int fy, bool turn)[ng];
        for (int i = 0; i < ng; i++) { int gx = rng.Next(-8, 9), gy = rng.Next(-8, 9); bool far = rng.NextDouble() < 0.5; gate[i] = (gx, gy, far ? rng.Next(-40, 41) : gx + rng.Next(-6, 7), far ? rng.Next(-40, 41) : gy + rng.Next(-6, 7), rng.NextDouble() < 0.6); }
        if (ng >= 2 && rng.NextDouble() < 0.5) gate[1] = (gate[1].x, gate[1].y, gate[0].fx + rng.Next(-2, 3), gate[0].fy + rng.Next(-2, 3), gate[1].turn);   // two gates telling the same ground (the to-and-fro scenes)
        float now = rng.Next(0, 5); int hp = 100, hunger = 80, have = 0, seen = 100; float x = rng.Next(-4, 5), y = rng.Next(-4, 5);
        string running = "";
        GatherRow F(string kind, string key, bool progress, float dist, int tx, int ty)
        {
            var r = new GatherRow { Kind = kind, Key = key, Progress = progress, Dist = dist, X = tx, Y = ty, HasPos = kind == "mine" || kind == "dig" || kind == "gather_group" || kind == "pickup" || kind == "break" || kind == "root",
                ExKey = GatherScriptState.ExKeyOf(kind, key, "CopperOre", tx, ty) };
            if (rng.NextDouble() < 0.12) r.EnemyDist = (float)(rng.NextDouble() * 20);
            if (rng.NextDouble() < 0.01) r.OneHitEnemy = true;
            if (rng.NextDouble() < 0.08) r.FightDist = (float)(rng.NextDouble() * 15);
            return r;
        }
        for (int look = 0; look < 90; look++)
        {
            var rows = new List<GatherRow>();
            bool turnLook = rng.NextDouble() < 0.45;   // a look that asks for an exit (travel_turn rows of the run)
            for (int i = 0; i < ng; i++)
            {
                if (rng.NextDouble() < 0.25) continue;
                var gt = gate[i];
                bool turn = gt.turn && turnLook;
                string key = turn ? $"travel:turn:9:1#{gt.x}#{gt.y}:{gt.x},{gt.y}" : $"travel:area:1:{gt.x},{gt.y}";
                float d = (float)Math.Sqrt((gt.x - x) * (gt.x - x) + (gt.y - y) * (gt.y - y));
                var r = F(turn ? "travel_turn" : "explore", key, false, d, gt.x, gt.y);
                double kind = rng.NextDouble();
                r.ExitMark = kind < 0.72 ? AIExploreJudge.ExitNew : AIExploreJudge.ExitKnown;
                r.Entrance = rng.NextDouble() < 0.06; r.DeadEnd = rng.NextDouble() < 0.02;
                r.Path = (int)d + rng.Next(1, 40);
                if (rng.NextDouble() < 0.9)
                {
                    r.GateSteps = (int)d + rng.Next(0, 4); r.Visits = rng.NextDouble() < 0.5 ? 0 : rng.Next(-1, 4);
                    if (r.ExitMark == AIExploreJudge.ExitNew && rng.NextDouble() < 0.93)
                    {
                        r.HasFrontier = true; r.FX = gt.fx + (rng.NextDouble() < 0.3 ? rng.Next(-5, 6) : 0); r.FY = gt.fy + (rng.NextDouble() < 0.3 ? rng.Next(-5, 6) : 0);
                        if (st.HeadOn && rng.NextDouble() < 0.7)
                        {
                            int line = (int)Math.Sqrt((gt.x - st.HeadX) * (gt.x - st.HeadX) + (gt.y - st.HeadY) * (gt.y - st.HeadY));
                            r.ToHead = line + rng.Next(0, 6);
                            double o = rng.NextDouble(); r.ToHeadOut = o < 0.15 ? -1 : o < 0.35 ? -2 : r.ToHead + (o < 0.6 ? 0 : rng.Next(0, 30));
                        }
                    }
                }
                rows.Add(r);
            }
            int extra = rng.Next(0, 5);
            for (int i = 0; i < extra; i++)
            {
                int tx = rng.Next(-6, 7), ty = rng.Next(-6, 7); float d = (float)Math.Sqrt(tx * tx + ty * ty) + (float)rng.NextDouble();
                double k = rng.NextDouble();
                if (k < targetRate) { if (rng.NextDouble() < 0.5) rows.Add(F("mine", $"mine:{tx},{ty}", true, d, tx, ty)); else { var r = F("dig", $"dig:{tx * 5},{ty * 5}", true, d * 5, tx * 5, ty * 5); r.Remembered = true; if (rng.NextDouble() < 0.4) { r.Walk = rng.Next(0, 40); r.Walls = rng.Next(0, 4); } rows.Add(r); } }
                else if (k < targetRate + 0.10) { var r = F("dig", $"dig:{tx * 4},{ty * 4}", true, d * 4, tx * 4, ty * 4); r.Remembered = true; r.Explosive = rng.NextDouble() < 0.15; rows.Add(r); }   // a remembered target far off: it pulls the exploration (not taken while targets rest / when explosive)
                else if (k < targetRate + 0.22) { var r = F("dig", $"dig:{tx},{ty}", false, 6f, tx, ty); bool nw = rng.NextDouble() < 0.5; r.DigMark = nw ? AIExploreJudge.DigNew : AIExploreJudge.DigOut; r.DigOut = !nw; rows.Add(r); }
                else if (k < targetRate + 0.27) { var r = F("eat", "eat:" + rng.Next(0, 3), false, 0f, 0, 0); r.Heal = rng.NextDouble() < 0.5; rows.Add(r); }
                else if (k < targetRate + 0.31) rows.Add(F(rng.NextDouble() < 0.5 ? "retreat" : "away", "retreat", false, 0f, 0, 0));
                else if (k < targetRate + 0.45) rows.Add(F("wait", "wait", false, 0f, 0, 0));
                else if (k < targetRate + 0.50) rows.Add(F("request_plan", "request_plan", false, 0f, 0, 0));
                else if (k < targetRate + 0.54) rows.Add(F(rng.NextDouble() < 0.5 ? "craft" : "goto", "step:" + rng.Next(0, 3), rng.NextDouble() < 0.5, 4f, tx, ty));
                else if (k < targetRate + 0.57) { var r = F("pickup", $"pickup:{tx},{ty}", rng.NextDouble() < 0.3, d, tx, ty); rows.Add(r); }
            }
            if (rng.NextDouble() < 0.7) rows.Add(F("continue", running == "" ? "continue" : running, false, 0f, 0, 0));
            double dt = rng.NextDouble();
            now += dt < 0.70 ? 0.3f + (float)rng.NextDouble() * 1.5f : dt < 0.95 ? 2f + (float)rng.NextDouble() * 8f : 20f + (float)rng.NextDouble() * 40f;
            hp = Math.Max(5, Math.Min(100, hp + rng.Next(-12, 14))); hunger = Math.Max(0, Math.Min(100, hunger + rng.Next(-6, 6)));
            if (rng.NextDouble() < 0.02) have += 1;
            if (rng.NextDouble() < 0.10) seen += rng.Next(1, 20);
            double mv = rng.NextDouble();
            if (mv < 0.75) { x += rng.Next(-1, 2); y += rng.Next(-1, 2); } else if (mv < 0.95) { x += rng.Next(-4, 5); y += rng.Next(-4, 5); } else { x += rng.Next(-20, 21); y += rng.Next(-20, 21); }
            if (rng.NextDouble() < 0.75 && st.CommitRunKey != "") running = st.CommitRunKey; else if (rng.NextDouble() < 0.6) running = ""; else running = "travel:run:" + rng.Next(0, 3);
            var f = new GatherFacts
            {
                Now = now, X = x, Y = y, Hp = hp, MaxHp = 100, Hunger = rng.NextDouble() < 0.1 ? -1 : hunger,
                EnemyDist = rng.NextDouble() < dangerRate ? (float)(rng.NextDouble() * 16) : -1f, OneHitNear = rng.NextDouble() < 0.01,
                GoalCount = have, SeenCells = rng.NextDouble() < 0.05 ? -1 : seen, RunningKey = running,
                WatchStalled = rng.NextDouble() < 0.05, WatchTravelLike = rng.NextDouble() < 0.1, ReplanPending = rng.NextDouble() < 0.1, BagFull = rng.NextDouble() < 0.01,
            };
            if (st.HeadOn && rng.NextDouble() < 0.7) f.HeadWalk = (int)Math.Sqrt((x - st.HeadX) * (x - st.HeadX) + (y - st.HeadY) * (y - st.HeadY)) + rng.Next(0, 8);
            string dropBefore = st.HeadDropWhy; bool headBefore = st.HeadOn;
            var p = st.Decide(rows, f, P);
            Saw(p.Rule);
            if (p.Why.Contains("맴돎")) Saw("note:맴돎");
            if (p.Why.Contains("잇달아 골랐는데")) Saw("note:같은 출구를 되풀이");
            if (st.ExcludedText(now, 64).Contains("막다른 길")) Saw("out:막다른 길");
            foreach (string w in new[] { "다녀간", "가던 방향", "기억한 목표 대상 쪽", "방금 나온 출구", "포기한 갈래 근처" }) if (p.Rule == "R6c-걸어서새곳" && p.Why.Contains(w)) Saw("score:" + w);
            if (headBefore && !st.HeadOn || st.HeadDropWhy != dropBefore)
                foreach (string w in new[] { "닿음", "못 닿음", "출구가 더 없음", "옮겨 가", "빠졌거나 없음", "전에도 같은 갈래" }) if (st.HeadDropWhy.Contains(w)) Saw("head:" + w);
            double e = rng.NextDouble();
            if (e < 0.18)
            {
                string[] why = { "", "막힘", "도구 부족: 벽", AIExploreJudge.ExplosiveStopText + " · 벽 0개 뚫음", "길 없음" };
                bool wasExplore = st.CommitCat == GatherScriptState.CatExplore, hadHead = st.HeadOn; int status = rng.Next(0, 3);
                string rk = rng.NextDouble() < 0.85 ? st.CommitRunKey : "mine:1,1";
                st.NoteEnd(rk, status, why[rng.Next(0, why.Length)], now + 0.1f, P);
                if (wasExplore && hadHead && !st.HeadOn && st.HeadDropWhy.Contains("탐험이 실패함")) Saw("head:탐험이 실패함");
            }
            else if (e < 0.21 && rows.Count > 0) st.Leave(rows[rng.Next(0, rows.Count)].ExKey, 5f, "고른 뒤 다시 보니 못 함", now + 0.1f);
            else if (e < 0.23) st.Away();
        }
    }
}
