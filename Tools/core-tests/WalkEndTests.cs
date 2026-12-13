using System;
using System.Collections.Generic;

// 이동 재구축 단계 2: the walk's stop or end as one value (Core/AIWalkEnd.cs WalkEnd) and the values it is made of — the kind
// table (WE1), the navigator's failure and a step's stop carried up (WE2), the far walk's three stops (WE3), the closed base walls
// (WE4), the exit record's outcome as a value (WE5), the memory's class of it (WE6), the closed base walls' value and words alike (WE7).
public static class WalkEndTests
{
    public static void Run()
    {
        Kinds(); Carried(); TripStops(); ExitValuesTable(); ExitClasses();
    }

    static WalkEnd E(WalkEndStatus s, MoveHalt h = MoveHalt.None, SkillEnd end = SkillEnd.None, NavFail nav = NavFail.None, WalkStop stop = WalkStop.None)
        => new WalkEnd { Status = s, Halt = h, End = end, NavFail = nav, Stop = stop };

    // WE1: KindOf over every value of every enum it reads, and its order (a halt, then the walk's stop, the end — down first —, the
    // navigator's failure, anything else; done and cancelled as they are)
    static void Kinds()
    {
        var halts = new List<string>(); int haltN = 0;
        foreach (MoveHalt h in Enum.GetValues(typeof(MoveHalt)))
        {
            if (h == MoveHalt.None) continue;
            haltN++;
            var k = E(WalkEndStatus.Halted, h).Kind;
            if (k.ToString() != "Halt" + h) halts.Add($"{h}→{k}");
        }
        Program.Check(haltN == 12 && halts.Count == 0 && E(WalkEndStatus.Halted, MoveHalt.None).Kind == WalkEndKind.None && !Enum.IsDefined(typeof(MoveHalt), "Blocked"),
            $"WE1. every halt (12, Blocked gone) has its own kind Halt<name>; a halted value with no halt is None: {string.Join(" ", halts)}");
        var ends = new List<string>();
        foreach (SkillEnd se in Enum.GetValues(typeof(SkillEnd)))
        {
            var k = E(WalkEndStatus.Failed, end: se).Kind;
            var want = se == SkillEnd.Down ? WalkEndKind.Down : se == SkillEnd.NoPath ? WalkEndKind.NoPath : se == SkillEnd.Stuck ? WalkEndKind.Stuck : se == SkillEnd.Timeout ? WalkEndKind.Timeout : WalkEndKind.FailedOther;
            if (k != want) ends.Add($"{se}→{k}");
        }
        var stops = new List<string>();
        foreach (WalkStop ws in Enum.GetValues(typeof(WalkStop)))
        {
            var k = E(WalkEndStatus.Failed, stop: ws).Kind;
            var want = ws == WalkStop.None ? WalkEndKind.FailedOther : (WalkEndKind)Enum.Parse(typeof(WalkEndKind), ws.ToString());
            if (k != want) stops.Add($"{ws}→{k}");
        }
        var navs = new List<string>();
        foreach (NavFail nf in Enum.GetValues(typeof(NavFail)))
        {
            var k = E(WalkEndStatus.Failed, nav: nf).Kind;
            if (k != (nf == NavFail.None ? WalkEndKind.FailedOther : WalkEndKind.NoPath)) navs.Add($"{nf}→{k}");
        }
        Program.Check(ends.Count == 0 && stops.Count == 0 && navs.Count == 0 && Enum.GetValues(typeof(SkillEnd)).Length == 6 && Enum.GetValues(typeof(WalkStop)).Length == 4 && Enum.GetValues(typeof(NavFail)).Length == 4,
            $"WE1. a failed end by its skill end (NoPath / Stuck / Timeout / Down their own, Killed / None other), its walk stop (3, each its kind) and the navigator's failure (3, all NoPath): {string.Join(" ", ends)} {string.Join(" ", stops)} {string.Join(" ", navs)}");
        bool order = E(WalkEndStatus.Halted, MoveHalt.DeadEnd, SkillEnd.Down, NavFail.NoWay, WalkStop.TripDrift).Kind == WalkEndKind.HaltDeadEnd
            && E(WalkEndStatus.Failed, MoveHalt.DeadEnd, SkillEnd.Down, NavFail.NoWay, WalkStop.TripDrift).Kind == WalkEndKind.TripDrift
            && E(WalkEndStatus.Failed, end: SkillEnd.Down, nav: NavFail.NoWay).Kind == WalkEndKind.Down
            && E(WalkEndStatus.Failed, end: SkillEnd.Timeout, nav: NavFail.DoorStep).Kind == WalkEndKind.Timeout
            && E(WalkEndStatus.Done, MoveHalt.DeadEnd, SkillEnd.Down, NavFail.NoWay, WalkStop.TripDrift).Kind == WalkEndKind.Done
            && E(WalkEndStatus.Cancelled, end: SkillEnd.NoPath, stop: WalkStop.TripDrift).Kind == WalkEndKind.Cancelled
            && WalkEnds.KindOf(null) == WalkEndKind.None;
        Program.Check(order, "WE1. the order: halted → the halt; failed → the walk's stop, then the end (down first), then the navigator; done / cancelled as they are");
        var e = new WalkEnd { Member = "claude", Run = 7, RunKey = "travel:area:3:4,5", ChoiceKey = "exit:4,5", Status = WalkEndStatus.Halted, Halt = MoveHalt.SideNone, At = (1, 2), Room = 9, InFight = true, HaltId = "7:seen:(1,2)",
            Place = new WalkPlace { Kind = WalkPlaceKind.Exit, X = 4, Y = 5, Dir = 2 } };
        Program.Check(WalkEnds.Line(e) == "WALK-END claude run=7 key=travel:area:3:4,5 choice=exit:4,5 status=Halted kind=HaltSideNone halt=SideNone end=None nav=None stop=None at=(1,2) place=exit(4,5,2) room=9 fight=1 id=7:seen:(1,2)",
            "WE1. the one log line of a stop: " + WalkEnds.Line(e));
    }

    sealed class Kid : SrcCut.AISkill { public override bool IsWalkSkill => true; }
    sealed class Parent : SrcCut.AISkill { }

    // WE2: the navigator's failure rides with the words (Of) and up into a parent's words (Carry) when they are the step's reason
    // (Owns — a key or not); a step's walk stop rides up with AISkill.Carry (the gather group's form: its TunnelSkill child refused
    // for the closed base walls)
    static void Carried()
    {
        var nw = new NoWayFacts { Start = (0, 0), Goal = (5, 5) };
        var w = WalkFailWords.Of("걷기 실패: ", "길 없음(벽)", "길 없음[벽]", "길 없음(벽)", " · 끝", NavFail.NoWay, nw);
        var up = WalkFailWords.Carry(w, w.Reason, "묶음 1번째 실패: ", ". 요약");
        var other = WalkFailWords.Carry(w, "다른 이유", "묶음: ");
        var noKey = WalkFailWords.Of("문 지나가기: ", "문 (1,1) 지나가기 실패: 닫힘", null, null, "", NavFail.DoorStep, null);
        var upNoKey = WalkFailWords.Carry(noKey, noKey.Reason + " · 지난 문 닫기 끊김", "부모: ");
        Program.Check(w.NavFail == NavFail.NoWay && w.NoWay == nw && w.Reason == "걷기 실패: 길 없음(벽) · 끝"
            && up.NavFail == NavFail.NoWay && up.NoWay == nw && up.Key == "묶음 1번째 실패: 걷기 실패: 길 없음[벽] · 끝. 요약"
            && other.NavFail == NavFail.None && other.NoWay == null && other.Key == null
            && noKey.Key == null && noKey.KeyFor(noKey.Reason) == noKey.Reason && noKey.Owns(noKey.Reason) && !noKey.Holds(noKey.Reason)
            && upNoKey.NavFail == NavFail.DoorStep && upNoKey.Key == null && upNoKey.KeyFor(upNoKey.Reason) == upNoKey.Reason
            && WalkFailWords.Of("a", "b", "k", "h").NavFail == NavFail.None,
            "WE2. WalkFailWords: Of keeps the navigator's failure and no-way facts; Carry carries them when the words are the step's reason (Owns, with or without a key) and not for another reason; no key: KeyFor gives the reason itself");
        Program.Check(SrcCut.AISkill.Missing == null, "WE2. the srccut of AISkill.Carry / CarryStop found its members: " + (SrcCut.AISkill.Missing ?? "yes"));
        if (SrcCut.AISkill.Missing != null) return;
        var facts = new WalkStopFacts { Kind = WalkStop.TripDrift, Best = 12 };
        var kid = new Kid { Stop = WalkStop.TripNoGain, Reason = "먼 목표 멈춤: 진전 없음" };
        var p = new Parent();
        string why = p.Carry(kid, "선택 묶음 1번째 채집 실패: ", ". 완료 대상 0/1");
        var kid2 = new Kid { Stop = WalkStop.TripDrift, StopFacts = facts, Reason = "먼 목표 멈춤" };
        var p2 = new Parent { Stop = WalkStop.TripNoGain };
        p2.Carry(kid2, "걷기 실패: ");
        var p3 = new Parent { Stop = WalkStop.TripNoGain, StopFacts = facts };
        p3.Carry(new Kid { Reason = "다른 실패" }, "걷기 실패: ");
        var p4 = new Parent { Stop = WalkStop.TripNoGain }; p4.Carry(null, "걷기 실패: ");
        Program.Check(p.Stop == WalkStop.TripNoGain && why.Contains("진전 없음") && p2.Stop == WalkStop.TripDrift && p2.StopFacts == facts
            && p3.Stop == WalkStop.None && p3.StopFacts == null && p4.Stop == WalkStop.None,
            "WE2. AISkill.Carry carries the step's walk stop and its facts with its reason; a step without one leaves none");
    }

    // WE3: the far walk's three stops (AITrip) as values beside their sentences
    static void TripStops()
    {
        var t = new AITrip((200, 0));
        t.Leg((0, 0), (40, 0), false); t.Moved((20, 0), true); t.Leg((20, 0), (44, 3), false); t.Moved((36, 0), true); t.Reached(); t.Leg((36, 0), (76, 0), false);
        var before = t.StopFacts();
        string drift = t.Moved((19, 0), true); var d = t.StopFacts();
        var u = new AITrip((200, 0)); u.Leg((0, 0), (40, 0), false);
        string noGain = null; var at = new[] { (0, 40), (0, -40), (5, 40), (5, -40) };
        for (int i = 0; i < at.Length && noGain == null; i++) { u.Moved(at[i], false); u.Leg(at[i], (at[i].Item1 + 1, at[i].Item2 + (i % 2 == 0 ? 40 : -40)), true); noGain = u.Stop; }
        var g = u.StopFacts();
        var c = new AITrip((100, 0)); string closer = c.NoCloser((3, 4), "벽뿐"); var n = c.StopFacts();
        string again = c.NoCloser((9, 9), "다른 말");
        Program.Check(before == null && t.StopWhy == AITrip.StopKind.Drift && d.Kind == WalkStop.TripDrift && d.Best == t.Best && d.BestAt == t.BestAt && d.At == (19, 0) && d.Legs == 2
            && drift == $"먼 목표 (200,0)까지 구간 2개를 갔으나 가장 가까웠던 직선 거리 164칸보다 17칸 멀어져 멈춤(헤맴 상한 +{AITrip.DriftTiles}칸); 마지막 관문 (76,0)"
            && u.StopWhy == AITrip.StopKind.NoGain && g.Kind == WalkStop.TripNoGain && g.Legs == u.Legs && noGain.Contains($"{AITrip.NoGainLegs}구간 동안 {AITrip.NoGainTiles}칸 넘게 가까워지지 않아 멈춤")
            && c.StopWhy == AITrip.StopKind.NoCloser && n.Kind == WalkStop.TripNoCloser && n.At == (3, 4) && n.Legs == 0 && again == closer
            && closer == "먼 목표 (100,0) 쪽으로 아는 땅에서 더 가까워질 길이 없어 멈춤(지금 직선 97칸·가장 가까웠던 97칸; 벽뿐)",
            $"WE3. the far walk's stops as values: drift / no gain / no closer, the closest and where, where it stood, the legs — the sentences as they were ({drift} / {noGain} / {closer}); no stop: none");
    }

    // the outcome words each kind is written with (AITravel's CloseBranch) — one for each kind; words not known for Unknown
    static readonly Dictionary<ExitOutcome, string> Words = new Dictionary<ExitOutcome, string>
    {
        [ExitOutcome.Unknown] = "낯선 옛 말", [ExitOutcome.Passed] = "공간 12로 이어짐", [ExitOutcome.Aborted] = "결과 전에 다른 출구를 고름", [ExitOutcome.Cut] = ExitOutcomes.CutWords,
        [ExitOutcome.Gone] = "고른 출구가 사라짐", [ExitOutcome.NavFail] = "이동 실패로 멈춤", [ExitOutcome.Relost] = AITravelRules.RelostHalt, [ExitOutcome.DarkEdge] = AITravelRules.DarkHalt,
        [ExitOutcome.SideNone] = "고른 쪽 끝에 이어지는 통로 없음", [ExitOutcome.SideMany] = "고른 쪽 끝에서 통로가 여럿", [ExitOutcome.ArrivedNothing] = "고른 출구가 사라짐",
        [ExitOutcome.Lost] = AITravelRules.LostHalt, [ExitOutcome.DarkWay] = AITravelRules.DarkHalt, [ExitOutcome.Fork] = "갈래에서 멈춤", [ExitOutcome.Loop] = AITravelRules.LoopHalt,
        [ExitOutcome.DeadEnd] = AITravelRules.DeadEndHalt, [ExitOutcome.OldBlocked] = "고른 출구가 막힘",
    };
    // the reading the exit values had: the times gone through from the record words ("N번 감")
    static int OldVisits(string desc)
    {
        if (string.IsNullOrEmpty(desc)) return 0;
        int at = desc.IndexOf("번 감", StringComparison.Ordinal);
        if (at <= 0) return 0;
        int b = at; while (b > 0 && char.IsDigit(desc[b - 1])) b--;
        return b < at && int.TryParse(desc.Substring(b, at - b), out int n) ? n : 0;
    }

    // WE5: ExitValues.Of against the words the choice text has in the same case (AITravel.ExitFacts / ExitText), read the way the
    // values were read from them ("N번 감", "미탐색", and ShapeDeadEnd); FromWords for a record saved without its kind
    static void ExitValuesTable()
    {
        int n = 0; var bad = new List<string>();
        foreach (bool cur in new[] { false, true })
            foreach (bool rec in new[] { false, true })
                foreach (ExitOutcome k in Enum.GetValues(typeof(ExitOutcome)))
                    foreach (int visits in new[] { 1, 3, 12 })
                        foreach (bool space in new[] { false, true })
                            foreach (bool dead in new[] { false, true })
                                foreach (bool loop in new[] { false, true })
                                    foreach (bool toArea in new[] { false, true })
                                        foreach (bool judged in new[] { false, true })
                                        {
                                            if (!space && (dead || loop || toArea || judged)) continue;   // a corridor way has no shape and no verdict text
                                            if (!rec && (k != ExitOutcome.Unknown || visits != 1)) continue;
                                            // the record words (FillExitValues read ExitFacts; current: none), and the text the choice showed (ExitText)
                                            string facts = cur ? "" : rec ? $"{visits}번 감, 마지막: {Words[k]}(4칸)." : !space ? "미확인."
                                                : dead ? "보이는 데까지 막다른 통로." : loop ? "이 공간으로 돌아오는 통로." : toArea ? "다른 공간으로 이어짐(미탐색)." : "미탐색.";
                                            string shown = cur ? "지금 가는 출구." : space && judged ? "가 보지 않은 새 땅으로 이어짐." : facts;
                                            var v = ExitValues.Of(cur, rec, k, visits, space, dead, loop, space && judged && !rec && !cur);
                                            n++;
                                            if (v.Visits != OldVisits(facts) || v.Unexplored != shown.Contains("미탐색") || v.ShapeDeadEnd != (!cur && !rec && space && dead))
                                                bad.Add($"cur={cur} rec={rec} {k} v={visits} space={space} dead={dead} loop={loop} judged={judged}: {v.ShapeDeadEnd}/{v.Visits}/{v.Unexplored}");
                                        }
        Program.Check(n > 300 && bad.Count == 0, $"WE5. the exit values = the record words read as before ('N번 감', '미탐색') and map-shape dead-end in every case ({n}): the record wins over the map's shape (ShapeDeadEnd: the shape alone, with no record — the move rules' dead-end corridor), the exit walked now says nothing, a corridor way's '미확인' none, a verdict text no '미탐색'{(bad.Count > 0 ? " BAD " + string.Join(" | ", bad.GetRange(0, Math.Min(5, bad.Count))) : "")}");
        var fw = new List<string>();
        foreach (var kv in Words)
        {
            var got = ExitOutcomes.FromWords(kv.Value);
            var want = kv.Key == ExitOutcome.ArrivedNothing ? ExitOutcome.Gone : kv.Key == ExitOutcome.DarkEdge ? ExitOutcome.DarkWay : kv.Key;
            if (got != want) fw.Add($"{kv.Value}→{got} (want {want})");
        }
        Program.Check(fw.Count == 0 && ExitOutcomes.FromWords("고른 쪽 끝이 막힘") == ExitOutcome.OldBlocked && ExitOutcomes.FromWords("결과 전에 다른 행동으로 바꿈") == ExitOutcome.Aborted
            && ExitOutcomes.FromWords("공간 3로 이어짐") == ExitOutcome.Passed && ExitOutcomes.FromWords("공간 x로 이어짐") == ExitOutcome.Unknown && ExitOutcomes.FromWords("") == ExitOutcome.Unknown && ExitOutcomes.FromWords(null) == ExitOutcome.Unknown
            && ExitOutcomes.FromWords(AITravelRules.DeadEndHalt + " ") == ExitOutcome.Unknown,
            $"WE5. FromWords (a record saved without its kind): every word the travel skill writes word for word; one word of two kinds gives one (Gone, DarkWay); the old blocked words OldBlocked; anything else Unknown {string.Join(" ", fw)}");
        var halts = new List<string>();
        foreach (MoveHalt h in Enum.GetValues(typeof(MoveHalt))) { var k = ExitOutcomes.OfHalt(h); if (h == MoveHalt.None ? k != ExitOutcome.Unknown : k.ToString() != h.ToString()) halts.Add($"{h}→{k}"); }
        Program.Check(halts.Count == 0, "WE5. a halt closes its exit record with the kind of the same name " + string.Join(" ", halts));
    }

    // WE6: the memory's class of an exit result from its kind = the table's class of every row (one word of several kinds, the old
    // words included), and from the words of a record saved without its kind (FromWords) the same
    static void ExitClasses()
    {
        string path = System.IO.Path.Combine(AppContext.BaseDirectory, "fixtures", "exit-class-table.json");
        var t = (Dictionary<string, object>)AIMemRules.Js.Parse(System.IO.File.ReadAllText(path));
        var bad = new List<string>(); int rows = 0; var kinds = new HashSet<ExitOutcome>(); var twice = new HashSet<string>(); var seen = new HashSet<string>();
        foreach (Dictionary<string, object> c in (List<object>)t["cases"])
        {
            string w = (string)c["outcome"], cls = (string)c["class"]; var k = (ExitOutcome)Enum.Parse(typeof(ExitOutcome), (string)c["kind"]);
            rows++; kinds.Add(k); if (!seen.Add(w)) twice.Add(w);
            if (AIMemRules.ExitClass(k) != cls || AIMemRules.ExitClass(ExitOutcomes.FromWords(w)) != cls) bad.Add($"{w} {k}: {AIMemRules.ExitClass(k)} / {AIMemRules.ExitClass(ExitOutcomes.FromWords(w))} (table {cls})");
        }
        Program.Check(bad.Count == 0 && kinds.Count == Enum.GetValues(typeof(ExitOutcome)).Length && twice.Contains("고른 출구가 사라짐") && twice.Contains(AITravelRules.DarkHalt) && kinds.Contains(ExitOutcome.OldBlocked),
            $"WE6. ExitClass of every row's kind = the table ({rows} rows, every kind, one word of two kinds twice, the old words) and of its words read back the same{(bad.Count > 0 ? " BAD " + string.Join(" | ", bad) : "")}");
    }

}

// the move rules' end as the older tests give it — a run's key, its status and its reason — made into the end value
// (AIWayLayer.Value's fields for these; no walk stop)
public static class MoveRunEndInput
{
    public static void NoteEnd(this MoveRunState st, string runKey, int status, string reason, float now, MoveRunParams P)
        => st.NoteEnd(new WalkEnd { RunKey = runKey ?? "", Status = status == 0 ? WalkEndStatus.Done : status == 1 ? WalkEndStatus.Failed : WalkEndStatus.Cancelled, Reason = reason ?? "" }, status, now, P);
}

// the move rules' halts as the older tests give them — the halt and its id on the look's facts, a run's end with its halt —
// made into what the way layer does: the halt handed to the rules once (Take) the first time a look's facts carry it, then the look.
// A halt may carry the exit's mouth it went out by (the way layer reads it from the space's exit)
public static class MoveHaltInput
{
    sealed class H { public MoveHalt Halt; public string Id; public (int x, int y, int dir)[] Mouth; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MoveRunFacts, H> _on = new System.Runtime.CompilerServices.ConditionalWeakTable<MoveRunFacts, H>();
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MoveRunState, HashSet<string>> _taken = new System.Runtime.CompilerServices.ConditionalWeakTable<MoveRunState, HashSet<string>>();
    public static MoveRunFacts Halted(this MoveRunFacts f, MoveHalt h, string id, (int x, int y, int dir)[] mouth = null)
    {
        if (h != MoveHalt.None) { _on.Remove(f); _on.Add(f, new H { Halt = h, Id = id ?? "", Mouth = mouth }); }
        return f;
    }
    public static WalkEnd End(MoveHalt h, string id, string runKey, float now, float x = 0f, float y = 0f, int room = 0, (int x, int y, int dir)[] mouth = null)
        => new WalkEnd { Status = WalkEndStatus.Halted, Halt = h, HaltId = id ?? "", RunKey = runKey ?? "", Time = now, At = ((int)Math.Round(x), (int)Math.Round(y)), Room = room, Mouth = mouth };
    public static MoveRunPick DecideH(this MoveRunState st, IList<MoveRow> rows, MoveRunFacts f, MoveRunParams P)
    {
        if (_on.TryGetValue(f, out var h) && _taken.GetOrCreateValue(st).Add(h.Id)) st.Take(End(h.Halt, h.Id, f.RunningKey, f.Now, f.X, f.Y, f.Room, h.Mouth), f.Now, P);
        return st.Decide(rows, f, P);
    }
    // a run that ended halted: its halt handed over when it halted (here: at now)
    public static void EndHalt(this MoveRunState st, MoveHalt h, string id, string runKey, float now, MoveRunParams P)
    {
        if (_taken.GetOrCreateValue(st).Add(id ?? "")) st.Take(End(h, id, runKey, now), now, P);
    }
}
