// GCH: 채집 전투 사건 등록 2026-11-14 (전투 impl-2a2 6절; 제작 쪽 CCH와 같은 꼴) — the gather script's time away and the place of a
// fight while the combat script holds a member's fight, by the combat script's events (Core/AIGatherScript.cs GatherCombatHold)
// instead of the combat side's per-frame call (CombatScriptAway: its gather part removed in 985a94c5, the whole function and its
// call in the 검수 반영 — the old wiring is a copy in this file, RunScene Way.Old).
//   1. the events: Taken → Released one pair, a Released alone, two Takens then one Released, register twice = once, members
//      apart, a null member, another listener; the place keeps the later note.
//      Scenes N (a down, then taken again) and O (two members in the same frames) since the 검수 반영 (review L3).
//   2. the same scene frames run through the old wiring (the per-frame call on every held frame: Away, FightAt / X / Y at a
//      gather step) and the registered one (Taken / Released through the real CombatEpisode and AICombatEvents): at every pick
//      the Away flag, FightAt / X / Y and "counted as the place of a fight" (the pick's 15 s window and its comparison with the
//      combat mode's all-killed time, AIBrain.GatherScript.cs) are the same, and the state at the end too. Two variants show the
//      comparison can see a difference: a place that is overwritten instead of kept when later, and a rule on Why == AllKilled
//      in place of the all-killed time (6절's "can": it differs when the held enemy died but another foe got away, and when the
//      body ran off while the others were killed — so the comparison stays and Why is not read).
//   3. the wiring in the Unity sources (registration, member- and step-scoped handlers, no per-frame call left on the combat side, the
//      Note on every held frame kept, the craft side's own registration kept).
using System;
using System.Collections.Generic;
using System.IO;

public static class GatherCombatHoldTests
{
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run()
    {
        AICombatEvents.ClearForTests();
        try { Events(); Scenes(); Wiring(); }
        finally { AICombatEvents.ClearForTests(); }
    }

    static CombatTaken T(string m, float at = 1f) => new CombatTaken { Member = m, At = at, CutKey = "" };
    static CombatReleased Rl(string m, float at = 2f, float x = 0f, float y = 0f, CombatReleaseWhy why = CombatReleaseWhy.AllKilled) => new CombatReleased { Member = m, At = at, X = x, Y = y, Why = why };

    // ---- 1. the events ------------------------------------------------------------------------------------------------------
    static void Events()
    {
        var aways = new List<string>(); var places = new List<string>();
        var h = new GatherCombatHold(m => aways.Add(m), (m, at, x, y) => places.Add($"{m}@{at:F1}({x:F1},{y:F1})"));
        h.Listen(); h.Listen();   // the registration called twice: one handler on each event
        AICombatEvents.RaiseTaken(T("a"), out string e1);
        Program.Check(e1 == "" && h.Takes == 1 && aways.Count == 1 && aways[0] == "a" && h.Held("a") && places.Count == 0,
            "register twice = once: one Taken reaches the handler once (held, Away once, no place yet)");
        AICombatEvents.RaiseReleased(Rl("a", 7.5f, 3f, 4f), out string e2);
        Program.Check(e2 == "" && h.Releases == 1 && aways.Count == 2 && !h.Held("a") && string.Join(";", places) == "a@7.5(3.0,4.0)",
            "Taken → Released: the hold ends, Away once more, the place = Released's At / X / Y: " + string.Join(";", places));

        aways.Clear(); places.Clear();
        AICombatEvents.RaiseReleased(Rl("b"), out _);
        Program.Check(aways.Count == 0 && places.Count == 0 && h.Ignored == 1 && !h.Held("b"), "Released alone: ignored — no Away, no place");
        AICombatEvents.RaiseReleased(Rl("a"), out _);
        Program.Check(aways.Count == 0 && places.Count == 0 && h.Ignored == 2, "a second Released of an ended hold: ignored");

        aways.Clear(); places.Clear();
        AICombatEvents.RaiseTaken(T("c", 5f), out _); AICombatEvents.RaiseTaken(T("c", 6f), out _);
        Program.Check(h.Held("c") && aways.Count == 1 && h.Takes == 3, "two Takens: one hold, one Away (the second Taken of a held member changes nothing)");
        AICombatEvents.RaiseReleased(Rl("c", 9f), out _); AICombatEvents.RaiseReleased(Rl("c", 10f), out _);
        Program.Check(!h.Held("c") && aways.Count == 2 && places.Count == 1 && places[0].StartsWith("c@9.0") && h.Ignored == 3,
            "… then one Released ends the hold (one place, At 9), a later Released of it is ignored");

        aways.Clear(); places.Clear();
        AICombatEvents.RaiseTaken(T("x"), out _); AICombatEvents.RaiseTaken(T("y"), out _); AICombatEvents.RaiseReleased(Rl("x"), out _);
        Program.Check(!h.Held("x") && h.Held("y") && string.Join(",", aways) == "x,y,x" && places.Count == 1 && places[0].StartsWith("x@"),
            "members apart: x released, y still held: " + string.Join(",", aways));
        AICombatEvents.RaiseReleased(Rl("y"), out _);

        var bare = new GatherCombatHold(null, null);
        bare.OnTaken(new CombatTaken { Member = null }); bare.OnReleased(new CombatReleased { Member = null });
        Program.Check(bare.Takes == 1 && bare.Releases == 1 && !bare.Held(null) && !bare.Held(""), "a null member counts as \"\"; no actions: nothing thrown");

        var aways2 = new List<string>(); var h2 = new GatherCombatHold(m => aways2.Add(m), null); h2.Listen();
        AICombatEvents.RaiseTaken(T("z"), out _);
        Program.Check(h.Held("z") && h2.Held("z") && aways2.Count == 1, "another listener's registration does not take this one off");
        AICombatEvents.RaiseReleased(Rl("z"), out _);
        AICombatEvents.ClearForTests();

        // the place kept by the brain: the later note wins, an earlier or equal one changes nothing
        float at = 10f, x = 1f, y = 2f;
        bool early = GatherCombatHold.Later(ref at, ref x, ref y, 9f, 7f, 7f), same = GatherCombatHold.Later(ref at, ref x, ref y, 10f, 8f, 8f);
        Program.Check(!early && !same && at == 10f && x == 1f && y == 2f, "place: an earlier or equal At changes nothing (FightAt never moves back)");
        Program.Check(GatherCombatHold.Later(ref at, ref x, ref y, 12f, 5f, 6f) && at == 12f && x == 5f && y == 6f, "place: a later At replaces At / X / Y");
        float none = -999f, nx = 0f, ny = 0f;
        Program.Check(GatherCombatHold.Later(ref none, ref nx, ref ny, 3f, 4f, 5f) && none == 3f, "place: the first one (FightAt -999) is taken");
    }

    // ---- 2. old wiring vs the events on the same scene frames ---------------------------------------------------------------
    // Each frame is one brain tick of one member (Who). The old wiring is a copy here of the combat side's removed per-frame
    // call (CombatScriptAway, gone whole from AIBrain.CombatScript.cs since the 검수 반영), so the comparison stays.
    sealed class Frame
    {
        public string Who = "m";
        public float T; public bool CmOn, Held, Gather = true, Take, AllKilledExit, Pick;
        public CombatReleaseWhy? Release;      // the combat side's one Released at the start of this frame (its At / X / Y: the episode)
        public bool RawRelease;                // a Released with no Taken sent before it (another member's leftovers, a bug elsewhere)
        public float X, Y;
    }
    // one member: the gather run's fields (AIBrain.GatherScriptRun), its brain's all-killed time, its combat episode
    sealed class G
    {
        public float FightAt = -999f, FightX, FightY; public bool Away; public bool HasSt = true;
        public float CmAllKilledAt = -99f; public readonly CombatEpisode Ep = new CombatEpisode(); public int FightN;
        public CombatReleaseWhy LastWhy = CombatReleaseWhy.Dropped; public float PlaceFromRelease = -1f;   // only for the Why-rule variant
        public readonly List<string> Picks = new List<string>();
    }
    enum Way { Old, Events, EventsOverwrite, EventsWhyRule }

    // the scene's frames: 0.1 s apart; f(t) fills each
    static List<Frame> Scene(float from, float to, Action<Frame> f, string who = "m")
    {
        var l = new List<Frame>();
        for (int i = (int)Math.Round(from * 10f); i <= (int)Math.Round(to * 10f); i++)
        {
            var fr = new Frame { Who = who, T = i / 10f }; fr.X = (who == "m" ? 100f : 300f) + fr.T * 0.7f; fr.Y = 50f - fr.T * 0.3f;   // the character moves a little every frame
            f(fr); l.Add(fr);
        }
        return l;
    }
    // two members' ticks in one frame order (each 0.1 s: m first, then o)
    static List<Frame> Both(List<Frame> m, List<Frame> o)
    {
        var l = new List<Frame>(m); l.AddRange(o);
        var order = new List<(int k, Frame f)>(); for (int k = 0; k < l.Count; k++) order.Add((k, l[k]));
        order.Sort((a, b) => a.f.T != b.f.T ? a.f.T.CompareTo(b.f.T) : a.k.CompareTo(b.k));
        return order.ConvertAll(x => x.f);
    }
    static bool At(Frame f, float t) => Math.Abs(f.T - t) < 0.01f;
    static bool In(Frame f, float a, float b) => f.T > a - 0.01f && f.T < b + 0.01f;

    // runs one scene: every pick's (t, Away seen, FightAt, X, Y, counted) and the end state, member m first (its picks with no
    // name, so the scene checks read them as before), then any other member as "<who>|…"
    static string RunScene(List<Frame> frames, Way way)
    {
        AICombatEvents.ClearForTests();
        var runs = new Dictionary<string, G> { ["m"] = new G() };
        foreach (var f in frames) if (!runs.ContainsKey(f.Who)) runs[f.Who] = new G();
        bool gather = true;
        if (way != Way.Old)
        {
            // AIBrain.GatherScript.cs GatherScriptCombatAway / GatherScriptCombatPlace (Wiring below checks the text). The events
            // come inside the ticking member's brain tick, so `gather` is that member's step, as Goal is in the brain
            GatherCombatHold.Listening(
                m => { if (runs.TryGetValue(m ?? "", out var r) && r.HasSt) r.Away = true; },
                (m, at, x, y) =>
                {
                    if (!(gather && runs.TryGetValue(m ?? "", out var r))) return;
                    if (way == Way.EventsOverwrite) { r.FightAt = at; r.FightX = x; r.FightY = y; }
                    else if (GatherCombatHold.Later(ref r.FightAt, ref r.FightX, ref r.FightY, at, x, y)) r.PlaceFromRelease = at;
                });
            AICombatEvents.Released += r => { if (runs.TryGetValue(r.Member ?? "", out var g0)) g0.LastWhy = r.Why; };
        }
        foreach (var f in frames)
        {
            var g = runs[f.Who]; var ep = g.Ep; string M = f.Who;
            gather = f.Gather;
            if (f.AllKilledExit) g.CmAllKilledAt = f.T;   // the combat mode's exit on 모두 처치 (AIBrain.CombatChoices.cs)
            if (f.RawRelease) AICombatEvents.RaiseReleased(new CombatReleased { Member = M, At = f.T + 50f, X = -1f, Y = -1f, Why = CombatReleaseWhy.Dropped }, out _);
            if (f.Release.HasValue && ep.Release(M, f.Release.Value, out var rev)) AICombatEvents.RaiseReleased(rev, out _);   // CombatScriptReleased
            if (f.Held)
            {
                // the combat hook holds this frame: the takeover (CombatScriptTaken), the Note, then (old) the per-frame call
                if (f.Take) { if (ep.Open) { if (ep.Release(M, CombatReleaseWhy.ModeEnded, out var sv)) AICombatEvents.RaiseReleased(sv, out _); } g.FightN++; if (ep.Take(g.FightN, 1, f.T, f.X, f.Y)) AICombatEvents.RaiseTaken(new CombatTaken { Member = M, At = f.T, CutKey = "", X = f.X, Y = f.Y }, out _); }
                ep.Note(f.T, f.X, f.Y);
                if (way == Way.Old)   // the removed gather part of CombatScriptAway, as it was (copy; AIAgent.Cur.Id = the ticking member)
                {
                    if (g.HasSt) g.Away = true;
                    if (gather) { g.FightAt = f.T; g.FightX = f.X; g.FightY = f.Y; }
                }
                continue;   // the brain tick ends here: no frame hook, no pick
            }
            bool inCharge = gather && !f.CmOn;   // GatherScriptInCharge (_inCombat goes with the mode here; the menus, Held and minset left out)
            if (!inCharge)
            {
                // GatherScriptFrame (unchanged): time outside the script, where the fight was
                if (g.HasSt) g.Away = true;
                if (gather && f.CmOn) { g.FightAt = f.T; g.FightX = f.X; g.FightY = f.Y; g.PlaceFromRelease = -1f; }
                continue;
            }
            if (!f.Pick) continue;
            // the pick (AIBrain.GatherScript.cs: "15 s: the 방금까지 싸운 적 window") and the Decide that reads the Away flag
            bool counted = way == Way.EventsWhyRule && g.PlaceFromRelease >= 0f && g.PlaceFromRelease == g.FightAt
                ? f.T - g.FightAt < 15f && g.LastWhy != CombatReleaseWhy.AllKilled
                : f.T - g.FightAt < 15f && g.CmAllKilledAt < g.FightAt - 1f;
            g.Picks.Add($"{(M == "m" ? "" : M + "|")}{f.T:F1}:away={(g.Away ? 1 : 0)},at={g.FightAt:F1},({g.FightX:F1},{g.FightY:F1}),counted={(counted ? 1 : 0)}");
            g.Away = false;
        }
        AICombatEvents.ClearForTests();
        var outp = new List<string>();
        foreach (var who in new List<string>(runs.Keys))
        {
            var g = runs[who];
            outp.Add(string.Join(" ", g.Picks) + $" | {(who == "m" ? "" : who + " ")}end at={g.FightAt:F1} ({g.FightX:F1},{g.FightY:F1}) away={(g.Away ? 1 : 0)} open={(g.Ep.Open ? 1 : 0)}");
        }
        return string.Join(" || ", outp);
    }

    // picks every 0.5 s while the gather script is in charge
    static void Picks(Frame f, float from) { if (f.T >= from - 0.01f && Math.Abs(f.T * 2f - Math.Round(f.T * 2f)) < 0.01f) f.Pick = true; }

    static readonly List<(string name, List<Frame> frames, string expect)> _scenes = new List<(string, List<Frame>, string)>();

    static void Scenes()
    {
        _scenes.Clear();
        // A 모두 처치: the mode is on at 10, the script takes at 10.2 and holds to 14.0; 14.1 the mode ends on 모두 처치 and the
        //   skill's end sends Released(AllKilled). The place is not counted (the mode's all-killed time is after it).
        Add("A 모두 처치", Scene(0f, 40f, f => { f.CmOn = In(f, 10f, 14f); f.Held = In(f, 10.2f, 14f); f.Take = At(f, 10.2f); if (At(f, 14.1f)) { f.AllKilledExit = true; f.Release = CombatReleaseWhy.AllKilled; } Picks(f, 0f); }), "counted=0");
        // B 조용히 끝남: no 모두 처치 (the enemy left), the mode ends at 17.0 → Released(ModeEnded). Counted for 15 s after 16.9.
        Add("B 모드 끝(조용히)", Scene(0f, 40f, f => { f.CmOn = In(f, 10f, 16.9f); f.Held = In(f, 10.2f, 16.9f); f.Take = At(f, 10.2f); if (At(f, 17f)) f.Release = CombatReleaseWhy.ModeEnded; Picks(f, 0f); }), "counted=1");
        // C 내려놓음: the script lets go at 12.1 (Dropped), the decision model fights on to 16.0, the mode ends on 모두 처치 at 16.1
        Add("C 내려놓음 → 판단모델, 모두 처치", Scene(0f, 40f, f => { f.CmOn = In(f, 10f, 16f); f.Held = In(f, 10.2f, 12f); f.Take = At(f, 10.2f); if (At(f, 12.1f)) f.Release = CombatReleaseWhy.Dropped; f.AllKilledExit = At(f, 16.1f); Picks(f, 0f); }), "counted=0");
        Add("C2 내려놓음 → 판단모델, 조용히 끝남", Scene(0f, 40f, f => { f.CmOn = In(f, 10f, 16f); f.Held = In(f, 10.2f, 12f); f.Take = At(f, 10.2f); if (At(f, 12.1f)) f.Release = CombatReleaseWhy.Dropped; Picks(f, 0f); }), "counted=1");
        // D 달아남: held 10.2..13.0 (moving), Released(Escaped) at 13.1, the mode stays on to 15.0 (the frame notes), then ends
        Add("D 달아남", Scene(0f, 40f, f => { f.CmOn = In(f, 10f, 15f); f.Held = In(f, 10.2f, 13f); f.Take = At(f, 10.2f); if (At(f, 13.1f)) f.Release = CombatReleaseWhy.Escaped; Picks(f, 0f); }), "counted=1");
        // E 늦게 온 Released: held to 12.0, then frames the hook does not hold with the mode on (the frame notes 12.1..14.0), the
        //   Released (Dropped: a replaced brain state) comes only at 14.1 with At 12.0 — the later place (14.0) stays
        Add("E 늦은 Released", Scene(0f, 40f, f => { f.CmOn = In(f, 10f, 14f); f.Held = In(f, 10.2f, 12f); f.Take = At(f, 10.2f); if (At(f, 14.1f)) f.Release = CombatReleaseWhy.Dropped; Picks(f, 0f); }), "at=14.0");
        // F 묵은 판: fight 1 held 10.2..12.0, not held 12.1..14.0 (the mode on), a new takeover at 14.1 first releases the stale
        //   stretch (At 12.0), then holds to 16.0; the mode ends at 16.1 → Released(ModeEnded)
        Add("F 묵은 판을 새 맡음에서 놓음", Scene(0f, 40f, f => { f.CmOn = In(f, 10f, 16f); f.Held = In(f, 10.2f, 12f) || In(f, 14.1f, 16f); f.Take = At(f, 10.2f) || At(f, 14.1f); if (At(f, 16.1f)) f.Release = CombatReleaseWhy.ModeEnded; Picks(f, 0f); }), "at=16.0");
        // G Released만: a Released with no Taken (At 50 later, another place) — ignored, nothing changes
        Add("G Taken 없는 Released", Scene(0f, 30f, f => { f.RawRelease = At(f, 5f) || At(f, 20f); Picks(f, 0f); }), "at=-999.0");
        // H 채집 단계가 아님: the fight happens at another step; the gather step comes back at 15 — no place, as before
        Add("H 다른 단계에서 싸움", Scene(0f, 40f, f => { f.Gather = f.T >= 15f; f.CmOn = In(f, 10f, 14f); f.Held = In(f, 10.2f, 14f); f.Take = At(f, 10.2f); if (At(f, 14.1f)) f.Release = CombatReleaseWhy.ModeEnded; Picks(f, 15f); }), "at=-999.0");
        // I 단계가 싸움 중에 바뀜: a gather step until 12, another one after — the old call noted up to 11.9 only; the events note
        //   nothing at Released (another step) → the place differs (old 11.9, events 10.1: the frame's own note before the
        //   takeover); a pick only at a gather step again (from 30): both outside the 15 s window by then (below, after the loop)
        // K 달아나는 중 모두 처치: the body runs off (held to 13.0), the others are killed, the mode ends on 모두 처치 at 13.1 and
        //   the end is Escaped (the flight comes first) — not counted (the all-killed time); a rule on Why would count it
        Add("K 달아나는 중 모두 처치", Scene(0f, 40f, f => { f.CmOn = In(f, 10f, 13f); f.Held = In(f, 10.2f, 13f); f.Take = At(f, 10.2f); if (At(f, 13.1f)) { f.AllKilledExit = true; f.Release = CombatReleaseWhy.Escaped; } Picks(f, 0f); }), "counted=0");
        // L 붙든 적만 죽음: the held enemy died (Why AllKilled, CombatScriptAllKilled: st.KilledAt) but another foe went away —
        //   the mode ends without 모두 처치 at 17.0: counted (as before); a rule on Why would not count it
        Add("L 붙든 적만 죽고 다른 적은 감", Scene(0f, 40f, f => { f.CmOn = In(f, 10f, 16.9f); f.Held = In(f, 10.2f, 16.9f); f.Take = At(f, 10.2f); if (At(f, 17f)) f.Release = CombatReleaseWhy.AllKilled; Picks(f, 0f); }), "counted=1");
        // N 쓰러짐 (검수 L3): held 10.2..12.0, down → Released(Down) at 12.1; lying / standing up 12.1..14.0 with the mode on (the
        //   frame notes); the hook takes it again at 14.1 (AICombatScript: a down ends InCharge, the next look is a new takeover →
        //   a new Taken), holds to 16.0, the mode ends on 모두 처치 at 16.1 → Released(AllKilled)
        Add("N 쓰러짐 뒤 다시 맡음", Scene(0f, 40f, f => { f.CmOn = In(f, 10f, 16f); f.Held = In(f, 10.2f, 12f) || In(f, 14.1f, 16f); f.Take = At(f, 10.2f) || At(f, 14.1f); if (At(f, 12.1f)) f.Release = CombatReleaseWhy.Down; if (At(f, 16.1f)) { f.AllKilledExit = true; f.Release = CombatReleaseWhy.AllKilled; } Picks(f, 0f); }), "at=16.0");
        // O 두 멤버 (검수 L3): m fights 10..14 and ends on 모두 처치 (as A); o, ticking in the same frames, fights 12..16.9 and ends
        //   quietly (as B). Each member's Away and place are its own (Member) — m not counted, o counted
        Add("O 두 멤버", Both(
            Scene(0f, 40f, f => { f.CmOn = In(f, 10f, 14f); f.Held = In(f, 10.2f, 14f); f.Take = At(f, 10.2f); if (At(f, 14.1f)) { f.AllKilledExit = true; f.Release = CombatReleaseWhy.AllKilled; } Picks(f, 0f); }),
            Scene(0f, 40f, f => { f.CmOn = In(f, 12f, 16.9f); f.Held = In(f, 12.2f, 16.9f); f.Take = At(f, 12.2f); if (At(f, 17f)) f.Release = CombatReleaseWhy.ModeEnded; Picks(f, 0f); }, "o")), "o|17.0:away=1,at=16.9,(311.8,44.9),counted=1");

        foreach (var (name, frames, expect) in _scenes)
        {
            string old = RunScene(frames, Way.Old), ev = RunScene(frames, Way.Events);
            Program.Check(old == ev && old.Contains(expect), $"scene {name}: the events = the old per-frame call ({expect}) — {Short(ev)}");
        }
        {
            var o2 = RunScene(_scenes.Find(s => s.name.StartsWith("O ")).frames, Way.Events);
            Program.Check(o2.Contains("14.5:away=1,at=14.0,(109.8,45.8),counted=0") && o2.Contains("o|17.0:away=1,at=16.9,(311.8,44.9),counted=1") && o2.Contains("| o end at=16.9 (311.8,44.9)"),
                "scene O: m's fight (모두 처치, not counted) and o's (quiet, counted) stay each its own — no Away or place crosses members");
        }
        // what the comparison can see: overwriting the place (no 'later') differs where a Released comes late (E)
        string oE = RunScene(_scenes.Find(s => s.name.StartsWith("E ")).frames, Way.Old), wE = RunScene(_scenes.Find(s => s.name.StartsWith("E ")).frames, Way.EventsOverwrite);
        Program.Check(oE != wE && wE.Contains("end at=12.0"), $"sensitivity: a place overwritten by a late Released moves FightAt back (E: old {Tail(oE)}, overwrite {Tail(wE)}) — so the brain keeps the later");
        // 6절's "can": a rule on Why == AllKilled in place of the all-killed time differs in K and L, equals in A..F
        foreach (var (name, frames, _) in _scenes)
        {
            if (name.StartsWith("G ") || name.StartsWith("H ")) continue;
            string old = RunScene(frames, Way.Old), why = RunScene(frames, Way.EventsWhyRule);
            bool differs = name.StartsWith("K ") || name.StartsWith("L ");
            Program.Check(differs ? old != why : old == why, $"Why rule (not used): scene {name} {(differs ? "differs from" : "equals")} the old result{(differs ? $" — old {Short(old)} / Why {Short(why)}" : "")}");
        }
        // I: the step changes during the fight — the one place the events and the old call differ (the place of a fight at a
        // step that is no longer the gather step); neither is read by a pick within the 15 s window
        var sI = Scene(0f, 40f, f => { f.Gather = f.T < 12f || f.T >= 30f; f.CmOn = In(f, 10f, 14f); f.Held = In(f, 10.2f, 14f); f.Take = At(f, 10.2f); if (At(f, 14.1f)) f.Release = CombatReleaseWhy.ModeEnded; Picks(f, 30f); });
        string oI = RunScene(sI, Way.Old), eI = RunScene(sI, Way.Events);
        Program.Check(oI.Contains("end at=11.9") && eI.Contains("end at=10.1") && !oI.Contains("counted=1") && !eI.Contains("counted=1"),
            $"scene I 단계가 싸움 중에 바뀜: the place differs (old 11.9 = the last held frame at the gather step, events 10.1 = the frame's note before the takeover), no pick counts it either way (gather step again at 30, > 15 s) — old {Short(oI)} / events {Short(eI)}");
    }
    static void Add(string name, List<Frame> frames, string expect) => _scenes.Add((name, frames, expect));
    static string Tail(string s) { int i = s.IndexOf("| end", StringComparison.Ordinal); return i >= 0 ? s.Substring(i + 2) : s; }
    // the picks right after the fight (the first three after 14) and the end
    static string Short(string s)
    {
        var parts = s.Split(' '); var l = new List<string>();
        foreach (var p in parts) { int c = p.IndexOf(':'); if (c > 0 && float.TryParse(p.Substring(0, c), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float t) && t >= 13f && l.Count < 3) l.Add(p); }
        return string.Join(" ", l) + " " + Tail(s);
    }

    // ---- 3. the wiring ------------------------------------------------------------------------------------------------------
    static void Wiring()
    {
        string gs = Src("AIBrain.GatherScript.cs");
        Program.Check(gs.Contains("private static readonly GatherCombatHold _gsCombat = GatherCombatHold.Listening(GatherScriptCombatAway, GatherScriptCombatPlace);"),
            "wiring: the gather script registers on the combat script's events once, when AIBrain's statics are made (before any brain tick, so before any Taken)");
        Program.Check(gs.Contains("private static void GatherScriptCombatAway(string member) { if (_gsRuns.TryGetValue(member ?? \"\", out var g) && g.St != null) g.St.Away(); }"),
            "wiring: Away — that member's gather state, as the removed per-frame part (St != null); no skill started");
        Program.Check(gs.Contains("private static void GatherScriptCombatPlace(string member, float at, float x, float y) { if (GatherScriptGoal && _gsRuns.TryGetValue(member ?? \"\", out var g)) GatherCombatHold.Later(ref g.FightAt, ref g.FightX, ref g.FightY, at, x, y); }"),
            "wiring: the place — at a gather step only (as the removed part), the later of it and the frame's note");
        Program.Check(gs.Contains("if (now - run.FightAt < 15f && AICombatChoices.AllKilledAt < run.FightAt - 1f) r.FightDist ="),
            "wiring: the pick's window and its all-killed comparison are unchanged (the events feed the same FightAt)");
        string core = Src("Core/AIGatherScript.cs");
        Program.Check(core.Contains("AICombatEvents.Taken -= OnTaken; AICombatEvents.Taken += OnTaken;") && core.Contains("AICombatEvents.Released -= OnReleased; AICombatEvents.Released += OnReleased;"),
            "wiring: the registration is -= then += (called again, still once)");
        string hook = Src("AIBrain.CombatScript.cs");
        string hookCode = System.Text.RegularExpressions.Regex.Replace(hook, @"//[^\n]*", "");
        Program.Check(!hookCode.Contains("CombatScriptAway") && !hookCode.Contains("_gsRuns") && !hookCode.Contains("_csRuns"),
            "combat side: no per-frame Away call any more (CombatScriptAway removed whole, 검수 반영) — nothing of the gather or craft runs in AIBrain.CombatScript.cs (outside comments)");
        Program.Check(System.Text.RegularExpressions.Regex.IsMatch(hookCode, @"CombatTrack\(now, _inCombat, ""적이 범위 밖""\);\s*run\.Ep\.Note\(now, sense\.Me\.x, sense\.Me\.z\);\s*return true;"),
            "combat side: the Note (Released's At / X / Y) stays on every held frame, the held frame's last line before return true");
        string cs = Src("AIBrain.CraftScript.cs");
        Program.Check(cs.Contains("private static readonly CraftCombatHold _csCombat = CraftCombatHold.Listening(CraftScriptCombatAway);"),
            "craft side: its own registration stays (with the per-frame call gone, the events alone tell the ① rules: CCH)");
    }
}
