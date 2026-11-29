// RF: rootfast 2026-11-15 (work/2026-11/2026-11-15-나무채집느림/impl.md; investigate-2.md 5장 (가)·(나), 사용자 결정 "가나만") —
// Core/AIRootFast.cs and its wiring in RootSkill (AIBreakSkills.cs) and the gather group (AIGathering.cs).
//   RF1-RF6  root-only groups, cut and pickup timing, next target, joining roots and group descriptions.
//   RF7      the timing records (the line 'SKILL 뿌리 캐기 TIME:'), the claim of a drop once, the late note of what arrived.
//   RF8      root group timing scenes (a small world: walk 5.7 tiles/s, reach 1.4, the game's
//            swing cooldown 0.4 s, gone 0.1 s after the hit, a drop's pull 0.3 s + 8τ², investigate-2 2.2): the time a
//            root, what was learned of each root, and how many more roots a goal count cuts while the wood flies in.
//   RF9      the wiring read from the sources.
//   RF11     고침 (impl-fix.md): the hold of the next root while the bag + the wood flying in reach the goal (the goal still
//            completed by the bag only); RF7 고침: a landed drop is in by the bag's room just before, the rest lost.
//   RF13     뿌리 남은 결함 (rootfix2-20261115, work/2026-11/2026-11-15-뿌리남은결함/impl.md): ② the room by units (Wood 9999 is
//            no room: the old stand, not nodrops), ③ R6a's detour measured from a root group's root now, review-fix.md 하1
//            (the flying wood read from the drops), 하2 (the resume words), 하6 (AIRootTimes.Frame / RoomUnits run), and the
//            root group's current location. RF12 is GatherMoreTests' RootPull.Goal check.
//            rootfix3 (impl-fix.md, review.md 하1-하4): the room rule of RootPull.Room / WoodRoom (Core DropsRoom / UnitsRoom), the
//            forced drops left alone pulled, the gather script's bag full by units, the hand rules' Q2 from the root now.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class RootFastTests
{
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run()
    {
        Rules(); Times(); BaseRefusal(); Scenes(); Wiring(); Rootfix2();
    }

    // ---------------------------------------------------------------- RF1-RF6 the rules
    static void Rules()
    {
        Program.Check(AIRootFast.AllRoots(new[] { "root", "root" }) && !AIRootFast.AllRoots(new[] { "root", "mine" }) && !AIRootFast.AllRoots(new[] { "mine" })
            && !AIRootFast.AllRoots(new string[0]),
            "RF1. a group takes the new ways only when every target is a big root (walls, ores, objects, drops as before)");
        Program.Check(AIRootFast.OldStand(false, 2.99f) && !AIRootFast.OldStand(false, 3f) && !AIRootFast.OldStand(true, 0.1f),
            "RF2. no room for the cut root: wait until the bag changes or 3 s elapse");
        Program.Check(AIRootFast.AfterGone(0f, 2, 0, true, true) == AIRootFast.Gone.Pulled && AIRootFast.AfterGone(0.05f, 1, 0, false, true) == AIRootFast.Gone.Old
            && AIRootFast.AfterGone(0f, 0, 0, true, true) == AIRootFast.Gone.Wait && AIRootFast.AfterGone(0.19f, 0, 0, true, true) == AIRootFast.Gone.Wait
            && AIRootFast.AfterGone(0.2f, 0, 0, true, true) == AIRootFast.Gone.NoDrops && AIRootFast.AfterGone(0.2f, 0, 0, true, false) == AIRootFast.Gone.Old,
            "RF2. on: its drops flying in with room → done now; no room → the old stand; none seen yet → wait (0.2 s); none then → done (room for wood) or the old stand");
        // 검수 F2: a drop the game has not checked yet (ForcePickUp) is no promise: wait for it; only IsBeingPickedUp toward me flies
        var P = AIRootFast.Pull.Flying; var F = AIRootFast.Pull.Forced; var O = AIRootFast.Pull.Other;
        Program.Check(AIRootFast.PullOf(true, false, true) == P && AIRootFast.PullOf(true, true, false) == F && AIRootFast.PullOf(true, false, false) == O && AIRootFast.PullOf(false, false, true) == O && AIRootFast.PullOf(false, true, false) == O
            && !AIRootFast.LeftForRecovery(false, P) && AIRootFast.LeftForRecovery(false, F) && AIRootFast.LeftForRecovery(false, O) && !AIRootFast.LeftForRecovery(true, O),
            "RF2 검수 F2. the pull: IsBeingPickedUp toward me flies (not walked to); ForcePickUp toward me, a lying one (None) or another's is left for the group's recovery; a picked-up one is not");
        // the sequence 'ForcePickUp → None' (the bag or the sight said no). 재검수 N3: the pickup system runs every second server
        // tick (VariableSystemUpdate 2 of 20 Hz: 10 Hz), so ForcePickUp is decided 0-0.1 s after the drop is made — not one frame.
        // 0 s forced → wait; 0.1 s dropped to None → still wait to 0.2 s; then done without learning (room) and the group walks to
        // the lying drop; with a full bag the old stand
        var seq = new[] { AIRootFast.AfterGone(0f, 0, 1, true, true), AIRootFast.AfterGone(0.1f, 0, 0, true, true), AIRootFast.AfterGone(0.2f, 0, 0, true, true), AIRootFast.AfterGone(0.2f, 0, 0, true, false) };
        var acc = new[] { AIRootFast.AfterGone(0f, 0, 2, true, true), AIRootFast.AfterGone(0.1f, 2, 0, true, true), AIRootFast.AfterGone(0.1f, 1, 1, true, true), AIRootFast.AfterGone(0.2f, 1, 1, true, true) };
        Program.Check(seq.SequenceEqual(new[] { AIRootFast.Gone.Wait, AIRootFast.Gone.Wait, AIRootFast.Gone.NoDrops, AIRootFast.Gone.Old }) && AIRootFast.LeftForRecovery(false, O)
            && acc.SequenceEqual(new[] { AIRootFast.Gone.Wait, AIRootFast.Gone.Pulled, AIRootFast.Gone.Wait, AIRootFast.Gone.Pulled }),
            $"RF2 검수 F2. ForcePickUp → None: wait, wait, then done unlearned (the group's recovery takes the lying drop) / the old stand with no room; ForcePickUp → IsBeingPickedUp: wait to the pickup system's next run (≤0.1 s), then done; one still forced is waited for up to 0.2 s ({string.Join(",", seq)} | {string.Join(",", acc)})");
        Program.Check(AIRootFast.SettleOver(true, 3f, 3f) && AIRootFast.SettleOver(false, 1f, 3f) && !AIRootFast.SettleOver(true, 1f, 3f),
            "RF3. the group's settle: until the timeout or until no drop remains");
        var left = new List<(int x, int y)> { (5, 0), (1, 0), (-1, 1), (1, 1) };
        int a = AIRootFast.Next(left, (0, 0), (100f, 100f));
        int b = AIRootFast.Next(left, (0, 0), (5f, 1f));
        int c = AIRootFast.Next(new List<(int x, int y)> { (2, 0), (0, 2) }, (1, 1), (0f, 4f));
        int d = AIRootFast.Next(new List<(int x, int y)> { (2, 0), (0, 2) }, (1, 1), (50f, 50f));
        Program.Check(a == 1 && b == 0 && c == 1 && d == 0 && AIRootFast.Next(new List<(int x, int y)>(), (0, 0), (0f, 0f)) == -1,
            $"RF4. the next root: the nearest to the root just cut ({a}); one in reach of the body first ({b}); a tie by the body ({c}), then the order given ({d})");
        var g = new List<(int x, int y)> { (0, 0), (1, 0) };
        Program.Check(AIRootFast.Joins(2, 1, 3, 3, g, 0) && AIRootFast.Joins(-1, -1, 3, 3, g, 0) && !AIRootFast.Joins(3, 0, 3, 3, g, 0) && !AIRootFast.Joins(2, 0, 4, 3, g, 0)
            && !AIRootFast.Joins(1, 0, 3, 3, g, 0) && !AIRootFast.Joins(2, 0, 3, 3, g, AIRootFast.AppendMax) && AIRootFast.Joins(2, 0, 3, 3, g, AIRootFast.AppendMax - 1),
            "RF5. a root joins when of the group's kind and touching a target (diagonals too, as AIGatheringRules.Components), not a target already, under AppendMax");
        const string oldWords = "아래에 지정한 대상에 접근·채집·회수를 이어감. 새 대상은 포함하지 않음. 대상 수와 실제 확보량은 다름. 다른 행동으로 전환 가능.";
        Program.Check(AIRootFast.GroupWords(false) == oldWords && AIRootFast.OldGroupWords == oldWords && AIRootFast.GroupWords(true) != oldWords
            && !AIRootFast.GroupWords(true).Contains("새 대상은 포함하지 않음") && AIRootFast.GroupWords(true).Contains("최대 " + AIRootFast.AppendMax + "개"),
            "RF6. the group's words: fixed selection for other kinds; roots can take in new targets (no '새 대상은 포함하지 않음'; the taking-in and its limit)");
        string sw = AIRootFast.SummaryWords(5, 7, 2, 1, "Wood+8", "Wood+2"), sw0 = AIRootFast.SummaryWords(3, 3, 0, 0, "Wood+4", "");
        Program.Check(sw.StartsWith("완료 대상 5/7(새로 보여 덧붙인 뿌리 2 포함), 사라짐/변경 1, 관측 가방 증가 [Wood+8], 끌려오는 중 [Wood+2].") && !sw0.Contains("끌려오는 중")
            && AIRootFast.StartWords(4).StartsWith("선택 당시 대상 4개(뿌리:") && AIRootFast.Items(new[] { new KeyValuePair<string, int>("Wood", 2), new KeyValuePair<string, int>("Moss", 0) }) == "Wood+2",
            "RF6. the summary says the wood still flying in apart from the bag's gain: " + sw);
        // RF11 고침 목표 넘침 (impl-fix.md): the start of the next root is held — never the goal completed — while the bag (the
        // step's progress) + the wood flying in reach the count
        float G = AIRootFast.GoalGraceSeconds, L = AIRootFast.LandSettleSeconds, M = AIRootFast.HoldMaxSeconds;
        var holdCases = new (long count, long progress, long flying, bool holding, float sinceHold, float sinceNoFly, float sinceFull, bool want, string what)[]
        {
            (20, 19, 2, false, 0f, 0f, 0f, true, "19 in the bag + 2 flying for 20: no new root"),
            (20, 18, 1, false, 0f, 0f, 0f, false, "18 + 1 flying for 20: the next root is needed"),
            (20, 18, 2, false, 0f, 0f, 0f, true, "18 + 2 flying reaches 20"),
            (0, 19, 2, false, 0f, 0f, 0f, false, "no measured wood step: never held"),
            (20, 19, 0, false, 0f, 0f, 0f, false, "nothing flying and short: cut"),
            (20, 19, 0, true, 0.9f, 0.1f, 0f, true, "the last wood landed a moment ago: the bag shows it in a moment"),
            (20, 19, 0, true, 0.9f, L, 0f, false, "it did not come in (a full bag, another took it, it went): cut again"),
            (20, 20, 0, true, 0.9f, 0.1f, 0.2f, true, "the count in the bag: a moment for the goal check to end the step"),
            (20, 20, 0, true, 1.5f, 0.7f, G, false, "the goal check did not end it (a fight): go on as before"),
            (20, 21, 0, false, 0f, 0f, G + 1f, false, "already over the count for long (not ended): as before"),
            (20, 19, 2, true, M, 0f, 0f, false, "never for good: " + M + " s at most"),
        };
        var holdBad = holdCases.Where(c => AIRootFast.HoldNext(c.count, c.progress, c.flying, c.holding, c.sinceHold, c.sinceNoFly, c.sinceFull) != c.want).Select(c => c.what).ToList();
        Program.Check(holdBad.Count == 0, $"RF11 고침 목표 넘침. the hold of the next root ({holdCases.Length} cases){(holdBad.Count == 0 ? "" : ": wrong — " + string.Join("; ", holdBad))}");
        Program.Check(AIRootFast.HoldLine("hold", "Wood", 20, 19, 2, -1f) == "SKILL 묶음 채집 HOLD: state=hold item=Wood goal=20 have=19 flying=2"
            && AIRootFast.HoldLine("go", "Wood", 20, 19, 0, 0.62f) == "SKILL 묶음 채집 HOLD: state=go item=Wood goal=20 have=19 flying=0 waited=0.62"
            && AIRootFast.ResumeWords("Wood", 20, 19, 0, 0.62f).Contains("끌려오던 나무가 다 들어오지 않음") && AIRootFast.HoldWords("Wood", 20, 19, 2).Contains("목표 완료는 가방에 들어온 수로만 정함"),
            "RF11 고침. the hold's line (both ends) and words: " + AIRootFast.HoldLine("go", "Wood", 20, 19, 0, 0.62f));
    }

    // ---------------------------------------------------------------- RF7 the timing records
    static void Times()
    {
        var t = new AIRootTimes();
        t.SourceNext("group#3", 100f);
        var r = t.Begin(3, -4, 100f, 2.1f, 7, t.TakeSource(100f) ?? "single");
        AIRootTimes.Track(r, false, 7, 0.3f, 100.05f); AIRootTimes.Track(r, true, 7, 0.05f, 100.1f); AIRootTimes.Track(r, true, 8, 0.4f, 100.15f); AIRootTimes.Track(r, true, 8, 0.35f, 100.2f);
        AIRootTimes.WentAt(r, 100.25f); AIRootTimes.Track(r, true, 9, 0.4f, 100.3f); AIRootTimes.WentAt(r, 100.4f);
        bool srcOnce = t.TakeSource(100f) == null && t.TakeSource(101f) == null;
        var drops = new List<AIRootTimes.Drop> { new AIRootTimes.Drop { Id = 11, Item = 5, Name = "Wood", Amount = 1 }, new AIRootTimes.Drop { Id = 12, Item = 5, Name = "Wood", Amount = 1 } };
        t.Claim(r, drops);
        AIRootTimes.Ended(r, 100.26f, "pulled", -1f, "Wood+2");
        var r2 = t.Begin(4, -4, 100.26f, 1.0f, 8);
        t.Claim(r2, new List<AIRootTimes.Drop> { new AIRootTimes.Drop { Id = 12, Item = 5, Name = "Wood", Amount = 1 } });
        t.NextStart(100.26f, "뿌리 캐기");
        bool notYet = t.Close(100.5f).Count == 0 && r.Next == 100.26f && r2.Next < 0f && r2.Flying.Count == 0 && !r2.NotePending;
        string flying = AIRootFast.Items(t.FlyingItems());
        bool last1 = AIRootTimes.Landed(r, 1, false, 100.8f), last2 = AIRootTimes.Landed(r, 0, true, 100.86f);
        var counts = AIRootTimes.ArrivedCounts(r);
        var due = t.Close(100.9f);
        string line = due.Count == 1 ? AIRootTimes.Line(due[0]) : "";
        Program.Check(notYet && flying == "Wood+2" && !last1 && last2 && r.Bag == 100.86f && counts.Count == 1 && counts[5] == 1 && srcOnce,
            "RF7. a cut's drops are claimed once (the second cut gets none of them), fly until they land (one arrived, one fell out of the pull), then the bag time and the late note's counts (what arrived: Wood 1); a group's src is taken once, the same tick");
        Program.Check(line == "SKILL 뿌리 캐기 TIME: (3,-4) t=100.00 src=group#3 mode=fast d0=2.10 reach=+0.10 cd=0.05 swing=+0.15 swings=1 gone=+0.25 done=+0.26 bag=+0.86 next=+0.26(뿌리 캐기) got=Wood+2 in=1 lost=1 end=pulled",
            "RF7. the line: src, reach and the cooldown left then (cd), the first swing (the counter's first change before the root went; swings counted until then), gone, end, bag, next, what arrived (in) and fell out of the pull (lost): " + line);
        // the old stand: bag at the end; no next for 3 s: next=-; never ended: written after OpenSeconds; flying never landing: bag=- after 3 s
        var t2 = new AIRootTimes();
        var o = t2.Begin(0, 0, 200f, 0.9f, 0); AIRootTimes.Ended(o, 201f, "bag", 201f, "Wood+1");
        var o2 = t2.Begin(1, 0, 201f, 1.2f, 0);
        var f = t2.Begin(2, 0, 202f, 1.1f, 0); t2.Claim(f, new List<AIRootTimes.Drop> { new AIRootTimes.Drop { Id = 99, Item = 5, Name = "Wood", Amount = 1 } }); AIRootTimes.Ended(f, 202.3f, "pulled", -1f, "Wood+1");
        var at2 = t2.Close(203.9f).Select(x => x.X).ToList(); var at3 = t2.Close(204.1f).Select(x => x.X).ToList(); var at5 = t2.Close(205.4f).Select(x => x.X).ToList();
        var at41 = t2.Close(241.5f).Select(x => x.X).ToList(); var at44 = t2.Close(244.6f).Select(x => x.X).ToList();
        Program.Check(at2.Count == 0 && at3.SequenceEqual(new[] { 0 }) && at5.SequenceEqual(new[] { 2 }) && f.NotePending && f.Bag < 0f && at41.Count == 0 && at44.SequenceEqual(new[] { 1 }) && o2.End == "open" && t2.Open.Count == 0,
            $"RF7. the old stand's line with its bag, written 3 s after its end when no next came (next=-); flying drops let go 3 s after the end (bag=-, the note of what arrived still due); one never ended marked open after {AIRootFast.OpenSeconds:0} s");
        Program.Check(AIRootTimes.Line(o).Contains(" mode=fast ") && AIRootTimes.Line(o).Contains(" src=- ") && AIRootTimes.Line(o).Contains(" cd=- ") && AIRootTimes.Line(o).Contains(" bag=+1.00 next=- got=Wood+1 in=- lost=- end=bag")
            && AIRootTimes.Line(f).Contains(" in=0 lost=1 end=pulled"), "RF7. a bag-change line with nothing claimed: " + AIRootTimes.Line(o) + "; a pulled drop not in the bag after 3 s is lost: " + AIRootTimes.Line(f));
        // RF7 고침 결함 ① (live-result.md 6절 1: Wood 9998, 1 unit of room, a drop of 2 → in=2 lost=0 while the bag got 1 and 1 lay
        // on the ground): what of a landed drop went in is the room the bag had just before; the rest is lost (left lying)
        Program.Check(AIRootTimes.InOf(2, 1) == 1 && AIRootTimes.InOf(2, 0) == 0 && AIRootTimes.InOf(2, 5) == 2 && AIRootTimes.InOf(2, -1) == 2,
            "RF7 고침 결함 ①. in of a landed drop: room 1 → 1 of 2, room 0 → 0, room 5 → 2, room not read → the whole drop (as before)");
        var t3 = new AIRootTimes();
        var p = t3.Begin(-32, 31, 300f, 1.2f, 0, "tunnel");
        t3.Claim(p, new List<AIRootTimes.Drop> { new AIRootTimes.Drop { Id = 501, Item = 5, Name = "Wood", Amount = 2, Room = 1 } });
        AIRootTimes.Ended(p, 300.3f, "pulled", -1f, "Wood+2");
        bool lastP = AIRootTimes.Landed(p, 0, true, 300.9f, p.Flying.Count > 0 ? p.Flying[0].Room : -1, out int inP);
        t3.NextStart(300.3f, "뿌리 캐기");
        var dueP = t3.Close(301f); string lineP = dueP.Count == 1 ? AIRootTimes.Line(dueP[0]) : "";
        var noteP = AIRootTimes.ArrivedCounts(p);
        Program.Check(lastP && inP == 1 && lineP.EndsWith(" bag=+0.90 next=+0.30(뿌리 캐기) got=Wood+2 in=1 lost=1 end=pulled") && noteP.Count == 1 && noteP[5] == 1,
            "RF7 고침 결함 ①. a drop of 2 landing with room for 1: in=1 lost=1, the late note learns +1 (not +2): " + lineP);
        // two drops landing in the same frame share the room read the frame before, in turn (RootPull.Frame 'used'): room 3 for
        // 2 + 2 → 2 in, then 1 in and 1 lost; a drop the pull dropped (None) is lost whole whatever the room
        var t4 = new AIRootTimes();
        var q = t4.Begin(0, 0, 400f, 1f, 0, "group#1");
        t4.Claim(q, new List<AIRootTimes.Drop> { new AIRootTimes.Drop { Id = 601, Item = 5, Name = "Wood", Amount = 2, Room = 3 }, new AIRootTimes.Drop { Id = 602, Item = 5, Name = "Wood", Amount = 2, Room = 3 }, new AIRootTimes.Drop { Id = 603, Item = 5, Name = "Wood", Amount = 1, Room = 3 } });
        AIRootTimes.Ended(q, 400.3f, "pulled", -1f, "Wood+5");
        int took = 0;
        AIRootTimes.Landed(q, 2, false, 400.8f, 3, out int g3);
        AIRootTimes.Landed(q, 1, true, 401f, 3 - took, out int g2); took += g2;
        bool lastQ = AIRootTimes.Landed(q, 0, true, 401f, 3 - took, out int g1); took += g1;
        int sumIn = q.Arrived.Sum(x => x.Amount), sumLost = q.Lost.Sum(x => x.Amount);
        Program.Check(lastQ && g3 == 0 && g2 == 2 && g1 == 1 && sumIn == 3 && sumLost == 2 && AIRootTimes.ArrivedCounts(q)[5] == 3,
            $"RF7 고침 결함 ①. drops landing in one frame share the room in turn (2 + 1 in of room 3, 1 lost), one dropped from the pull is lost whole: in={sumIn} lost={sumLost}");
    }

    // ---------------------------------------------------------------- RF10 검수 F1: no root taken in inside the base or on its edge
    // AIBaseGuard.RootJoinRefusal on real shapes (AIBaseGuard.Shape, as AIEdge.ShapeNow builds it): the reading of the
    // candidate's words (EdgeTileNote) plus the inside. The old MayJoin read only IsEdgeTile, whose natural-tile rule is "not
    // inside, a 4-neighbour inside" — false for every inside tile, so a group outside following roots diagonally past the
    // base's corner took the inside roots in.
    static void BaseRefusal()
    {
        var inside = new List<(int x, int y)>(); for (int x = 0; x < 3; x++) for (int y = 0; y < 3; y++) inside.Add((x, y));
        var shape = AIBaseGuard.Shape(inside, null);
        bool OldEdge((int x, int y) t) => !shape.Inside(t.x, t.y) && (shape.Inside(t.x + 1, t.y) || shape.Inside(t.x - 1, t.y) || shape.Inside(t.x, t.y + 1) || shape.Inside(t.x, t.y - 1));
        // the diagonal past the corner: (4,4) outside → (3,3) outside the corner → (2,2) inside → (1,1) inside
        var path = new[] { (4, 4), (3, 3), (2, 2), (1, 1) };
        var now = path.Select(t => AIBaseGuard.RootJoinRefusal(shape, t)).ToList();
        var old = path.Select(t => OldEdge(t) ? "edge" : null).ToList();
        Program.Check(now[0] == null && now[1] == null && now[2] == "기지 안 칸" && now[3] == "기지 안 칸" && old.All(x => x == null),
            "RF10 검수 F1. past the base's corner: the outside roots (4,4), (3,3) may join, the inside ones (2,2), (1,1) may not — the old reading let all four in");
        string edge = AIBaseGuard.RootJoinRefusal(shape, (2, 3)), side = AIBaseGuard.RootJoinRefusal(shape, (3, 1));
        Program.Check(edge != null && edge == AIBaseGuard.EdgeTileNote(shape, (2, 3), "큰 뿌리") && side != null && OldEdge((2, 3)),
            "RF10 검수 F1. an edge tile is refused with the candidate's own words: " + edge);
        // a hung door's side (live-run fix 5): the candidate's words say the door falls — not taken in
        var door = AIBaseGuard.Shape(inside, null, null, (1, 3), true);
        string ds = AIBaseGuard.RootJoinRefusal(door, (2, 3)), ds2 = AIBaseGuard.RootJoinRefusal(door, (0, 3));
        Program.Check(ds != null && ds.Contains("기지 문 (1,3) 옆 큰 뿌리") && ds2 != null && AIBaseGuard.RootJoinRefusal(null, (2, 2)) == null,
            "RF10 검수 F1. a root beside the hung door is refused (" + ds + "); no shape: nothing refused by the shape");
        // 재검수 N1: a member with no base plan of its own does not know the edge of the shared base (only one member may have
        // picked it) — it takes no root in within a shared base's radius (AIShare.InSharedBase = AIShareBases.InAny round the main
        // base and the outposts). A root group just outside the core base (0,0), radius 20: (19,0) / (14,14) in, (21,0) / (15,15) out
        var bases = new List<ShareBase> { AIShareBases.Core };
        string Join(bool plan, (int x, int y) t) => AIRootFast.JoinRefusal(plan, plan ? AIBaseGuard.RootJoinRefusal(shape, t) : null, !plan && AIShareBases.InAny(bases, t.x, t.y));
        var noPlan = new[] { (21, 0), (19, 0), (15, 15), (14, 14) }.Select(t => Join(false, t)).ToList();
        Program.Check(noPlan[0] == null && noPlan[1] == AIRootFast.NoPlanSharedBase && noPlan[2] == null && noPlan[3] == AIRootFast.NoPlanSharedBase
            && Join(true, (2, 2)) == "기지 안 칸" && Join(true, (3, 3)) == null && Join(true, (19, 0)) == null
            && AIRootFast.JoinRefusal(false, "x", false) == null && AIRootFast.JoinRefusal(true, null, true) == null,
            "RF10 재검수 N1. no base plan: no root taken in within a shared base's radius ((19,0), (14,14) refused; (21,0), (15,15) may); with a plan the shape decides (inside refused, outside the edge may, even in the radius)");
    }

    // ---------------------------------------------------------------- RF8 root group timing scenes
    // A small world, one root group (the selection's order by distance from where it was chosen): the body walks straight at
    // 5.7 tiles/s and swings once in reach (1.4) when the game's cooldown (0.4 s) allows; the root (one hit) goes 0.1 s after
    // the hit; its wood drops within 0.3 of its tile, pulled to the body. 재검수 N3: the pickup system runs at 10 Hz (every
    // second tick of the 20 Hz server: VariableSystemUpdate.ShouldUpdate(…, 2, 10f)) — the drop is ForcePickUp until its next
    // run, IsBeingPickedUp from then (Start), and lands at a run once 8τ² + 0.3 reaches its distance (τ after a 0.3 s wait;
    // PickUpItemSystem / PickUpSystemHelpers). The body ticks at 60 Hz.
    sealed class Sim
    {
        public int Goal = int.MaxValue;
        // 고침 목표 넘침 (impl-fix.md): the group holds the next root while the bag + the wood flying in reach the goal (AIRootFast.HoldNext)
        public bool Hold;
        // 검수 F3: the goal is checked by the brain every AIRunGate.GoalCheckSeconds (AIGoals.CheckDone), first at Phase; with
        // Soon the wood landing asks for the check at the next tick (RootPull.Frame → AIGoals.CheckSoon)
        public bool Soon; public float Phase; float _lastCheck;
        const float Dt = 1f / 60f, Speed = 5.7f;
        public readonly List<(int x, int y)> Roots = new List<(int x, int y)>();
        public readonly Dictionary<int, int> Gives = new Dictionary<int, int>();
        public readonly HashSet<int> Split = new HashSet<int>();   // its two drops land apart
        public float T, Px, Py; float _cd = -1f; int _seq; public int Bag; public bool Stopped; public int Cut; public readonly List<int> CutOrder = new List<int>();
        sealed class D { public long Id; public int Root; public float X, Y, Start = float.PositiveInfinity; public bool Landed; public bool Pulling => !float.IsPositiveInfinity(Start); }
        const float PickDt = 0.1f; float _nextPick;   // the pickup system's runs (10 Hz)
        readonly List<D> _drops = new List<D>(); long _ids;
        public readonly AIRootTimes Times = new AIRootTimes(); public readonly List<string> Lines = new List<string>();
        public readonly Dictionary<int, int> Learned = new Dictionary<int, int>(); public int Notes;
        readonly Dictionary<AIRootTimes.Rec, int> _recRoot = new Dictionary<AIRootTimes.Rec, int>();
        public float RootsDoneAt;

        static float Dist(float ax, float ay, float bx, float by) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
        void Step()
        {
            T += Dt;
            // the game's pickup system (10 Hz): a ForcePickUp drop starts its pull at the run after it was made; a pulling one lands
            if (T + 1e-4f >= _nextPick)
            {
                _nextPick += PickDt;
                foreach (var d in _drops)
                {
                    if (d.Landed) continue;
                    if (!d.Pulling) { d.Start = T; continue; }
                    if (T < d.Start + 0.3f) continue;
                    float tau = T - d.Start - 0.3f;
                    if (8f * tau * tau + 0.3f >= Dist(d.X, d.Y, Px, Py)) { d.Landed = true; Bag++; }
                }
            }
            // the brain tick: the goal check (AIGoals.CheckDone behind AIRunGate.GoalCheckDue)
            if (AIRunGate.GoalCheckDue(T, _lastCheck)) { _lastCheck = T; if (Bag >= Goal) Stopped = true; }
            // the body tick, RootPull.Frame: the claimed drops that landed (CheckSoon), the late note, the lines
            foreach (var r in Times.Open)
                for (int i = r.Flying.Count - 1; i >= 0; i--)
                {
                    var d = _drops.First(x => x.Id == r.Flying[i].Id);
                    if (!d.Landed) continue;
                    if (Soon) _lastCheck = AIRunGate.GoalCheckNow;
                    if (AIRootTimes.Landed(r, i, true, T)) Note(r);
                }
            foreach (var r in Times.Close(T)) { if (r.NotePending) Note(r); Lines.Add(AIRootTimes.Line(r)); }
        }
        void Note(AIRootTimes.Rec r)
        {
            if (!r.NotePending) return; r.NotePending = false; Notes++;
            int root = _recRoot[r]; Learned.TryGetValue(root, out int n); Learned[root] = n + AIRootTimes.ArrivedCounts(r).Values.Sum();
        }
        void Toward(float x, float y, float stop)
        {
            float d = Dist(Px, Py, x, y); if (d <= stop) return;
            float s = Math.Min(Speed * Dt, d - stop); Px += (x - Px) / d * s; Py += (y - Py) / d * s;
        }
        // RootSkill: walk, swing and track the cut root's own drops
        void CutRoot(int i)
        {
            var (x, y) = Roots[i];
            var rec = Times.Begin(x, y, T, Dist(Px, Py, x, y), _seq); _recRoot[rec] = i;
            float hit = -1f, gone = -1f;
            float t0 = T;
            while (!Stopped)
            {
                Step();
                if (Stopped || T - t0 > 30f)
                {
                    if (Stopped && hit >= 0f && gone < 0f) { Cut++; CutOrder.Add(i); }   // a swing already made lands: the root goes
                    AIRootTimes.Ended(rec, T, "cut", -1f, ""); return;
                }
                float d = Dist(Px, Py, x, y); bool inReach = d <= AIRootFast.Reach;
                AIRootTimes.Track(rec, inReach, _seq, Math.Max(0f, _cd - T), T);
                if (gone < 0f)
                {
                    if (hit >= 0f && T >= hit + 0.1f)
                    {
                        gone = T; Cut++; CutOrder.Add(i);
                        int n = Gives[i];
                        for (int k = 0; k < n; k++)
                        {
                            float off = Split.Contains(i) ? (k == 0 ? 0.28f : -0.28f) : 0f;
                            // the drop lies on the root's side away from the body by `off` (the split pair lands apart)
                            float dx = x - Px, dy = y - Py, dl = Math.Max(1e-3f, Dist(0, 0, dx, dy));
                            _drops.Add(new D { Id = ++_ids, Root = i, X = x + dx / dl * off, Y = y + dy / dl * off });   // ForcePickUp until the next pickup run
                        }
                        continue;
                    }
                    if (hit < 0f) { if (!inReach) Toward(x, y, AIRootFast.Reach - 0.05f); else if (T >= _cd) { _seq++; _cd = T + 0.4f; hit = T; } }
                    continue;
                }
                AIRootTimes.WentAt(rec, gone);
                var mine = _drops.Where(q => q.Root == i && !q.Landed && q.Pulling && !Times.Claimed(q.Id)).Select(q => new AIRootTimes.Drop { Id = q.Id, Item = 1, Name = "Wood", Amount = 1 }).ToList();
                int forced = _drops.Count(q => q.Root == i && !q.Pulling);
                var step = AIRootFast.AfterGone(T - gone, mine.Count, forced, true, true);
                if (step == AIRootFast.Gone.Wait) continue;
                if (step == AIRootFast.Gone.Pulled) { Times.Claim(rec, mine); AIRootTimes.Ended(rec, T, "pulled", -1f, "Wood+" + mine.Count); return; }
                AIRootTimes.Ended(rec, T, "nodrops", -1f, ""); return;
            }
        }
        // 고침 목표 넘침: AIGatherSkill.HoldRoot before a root starts — the step's count, the bag, the claimed wood still flying.
        // False when the goal check stopped the run meanwhile
        public int Holds; public float HeldSeconds;
        bool HoldNext()
        {
            long count = Goal == int.MaxValue ? 0 : Goal;
            float holdAt = -1f, noFly = -1f, full = -1f;
            while (!Stopped)
            {
                long flying = Times.FlyingAmount(1);
                if (count > 0 && Bag >= count) { if (full < 0f) full = T; } else full = -1f;
                if (holdAt < 0f || flying > 0) noFly = -1f; else if (noFly < 0f) noFly = T;
                if (!AIRootFast.HoldNext(count, Bag, flying, holdAt >= 0f, holdAt < 0f ? 0f : T - holdAt, noFly < 0f ? 0f : T - noFly, full < 0f ? 0f : T - full)) break;
                if (holdAt < 0f) { holdAt = T; Holds++; }
                Step();
            }
            if (holdAt >= 0f) HeldSeconds += T - holdAt;
            return !Stopped;
        }
        // the group (AIGatherSkill): the selection's order, or the next root from the one just cut; the recovery walk and settle
        public void Run(float sx, float sy)
        {
            Px = sx; Py = sy; _lastCheck = Phase - AIRunGate.GoalCheckSeconds; _nextPick = 0f;
            var order = Enumerable.Range(0, Roots.Count).OrderBy(i => Dist(sx, sy, Roots[i].x, Roots[i].y)).ThenBy(i => i).ToList();
            bool hasCut = false; (int x, int y) last = (0, 0);
            for (int idx = 0; idx < order.Count && !Stopped; idx++)
            {
                if (hasCut)
                {
                    var left = order.Skip(idx).Select(i => Roots[i]).ToList();
                    int k = AIRootFast.Next(left, last, (Px, Py));
                    if (k > 0) { int tmp = order[idx]; order[idx] = order[idx + k]; order[idx + k] = tmp; }
                }
                int r = order[idx];
                if (Hold && !HoldNext()) break;
                Times.NextStart(T, "묶음 " + (idx + 1) + "번째");
                CutRoot(r);
                if (Stopped) break;
                last = Roots[r]; hasCut = true;
                // All drops in this scene are pulled to the body.
            }
            RootsDoneAt = T;
            for (int i = 0; i < 400; i++) Step();   // the wood lands, the lines are written
        }
        public int Dropped(int i) => Gives[i];
    }

    static float P(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
    static Sim Scene(string name, int goal = int.MaxValue, bool soon = true, float phase = 0f, bool hold = false)
    {
        var s = new Sim { Goal = goal, Soon = soon, Phase = phase, Hold = hold };
        if (name == "line")
            for (int i = 0; i < 12; i++) s.Roots.Add((i, i % 2));            // 12 roots in a zigzag line, every one touching the next
        else
            for (int y = 0; y < 3; y++) for (int x = 0; x < 4; x++) s.Roots.Add((x, y));   // a 4×3 patch
        for (int i = 0; i < s.Roots.Count; i++) { s.Gives[i] = i % 3 == 0 ? 2 : 1; if (i % 8 == 5) { s.Gives[i] = 2; s.Split.Add(i); } }
        s.Run(name == "line" ? -1.3f : 5.2f, name == "line" ? -0.4f : 2.6f);
        return s;
    }

    static void Scenes()
    {
        foreach (var name in new[] { "line", "patch" })
        {
            var n = Scene(name);
            int roots = n.Roots.Count, wood = n.Gives.Values.Sum();
            float perRoot = n.RootsDoneAt / roots;
            Program.Check(n.Cut == roots && n.Bag == wood, $"RF8 {name}. the group cuts all {roots} roots and receives {wood} wood");
            Program.Check(perRoot <= 0.55f, $"RF8 {name}. a root takes {AIFmt.F(perRoot, 2)} s (swing cooldown 0.4 s)");
            bool exact = Enumerable.Range(0, roots).All(i => n.Learned.TryGetValue(i, out int learned) && learned == n.Dropped(i));
            Program.Check(exact && n.Notes == roots, $"RF8 {name}. every root's own drops were learned on arrival ({roots} notes)");
            var nl = n.Lines.Where(l => l.Contains(" mode=fast ")).ToList();
            bool shapes = nl.Count == roots && nl.All(l => !l.Contains("bag=- ") && l.Contains(" end=pulled"));
            var g = new Regex(@"gone=\+([\d.]+) done=\+([\d.]+) bag=\+([\d.]+) next=\+([\d.]+)");
            var parts = nl.Select(l => g.Match(l)).Where(m => m.Success).Select(m => (gone: P(m.Groups[1].Value), done: P(m.Groups[2].Value), bag: P(m.Groups[3].Value), next: P(m.Groups[4].Value))).ToList();
            bool phases = parts.Count == roots - 1 && parts.All(p => p.done - p.gone <= 0.15f && p.bag - p.gone >= 0.35f && p.bag - p.gone <= 1.0f && p.next - p.done <= 0.02f);
            float Med(IEnumerable<float> v) { var l = v.OrderBy(x => x).ToList(); return l.Count == 0 ? -1f : l[l.Count / 2]; }
            string meds = parts.Count == 0 ? "" : $"median done−gone {AIFmt.F(Med(parts.Select(p => p.done - p.gone)), 2)} s, bag−gone {AIFmt.F(Med(parts.Select(p => p.bag - p.gone)), 2)} s";
            Program.Check(shapes && phases,
                $"RF8 {name}. the timing lines: one per root; end ≤0.15 s after gone (재검수 N3: the 10 Hz pickup system decides ForcePickUp), the wood lands 0.35-1.0 s after, the next root starts at the end ({meds}) — e.g. {nl.FirstOrDefault()}");
        }
        // 검수 F3: a goal count reached while the wood is still flying. The brain checks the goal every 0.5 s (AIRunGate), so the
        // stop comes up to 0.5 s after the last wood lands; the new way asks for the check when wood lands (CheckSoon). Every
        // goal of both scenes at five phases of the 0.5 s check: the roots cut beyond the ones needed, and the wood beyond the goal
        var rows = new List<string>(); var stat = new Dictionary<string, (int worst, int sum, int n, int woodWorst)>();
        foreach (var way in new[] { "new-0.5s", "new+soon", "new+hold" })
        {
            int worst = 0, sum = 0, n = 0, woodWorst = 0;
            foreach (var name in new[] { "line", "patch" })
                foreach (int goal in new[] { 3, 5, 8, 11 })
                    foreach (float phase in new[] { 0f, 0.1f, 0.2f, 0.3f, 0.4f })
                    {
                        var sim = Scene(name, goal, way != "new-0.5s", phase, way == "new+hold");
                        int extra = sim.Cut - Need(sim, goal), wood = sim.CutOrder.Sum(i => sim.Dropped(i)) - goal;
                        worst = Math.Max(worst, extra); sum += extra; n++; woodWorst = Math.Max(woodWorst, wood);
                    }
            stat[way] = (worst, sum, n, woodWorst);
            rows.Add($"{way}: roots +{worst} at most (mean +{AIFmt.F(sum / (double)n, 2)}), wood +{woodWorst} at most over the goal");
        }
        Last = stat;
        Program.Check(stat["new+soon"].worst <= 1 && stat["new+soon"].worst <= stat["new-0.5s"].worst && stat["new+soon"].sum < stat["new-0.5s"].sum,
            $"RF8 검수 F3. a goal count ({stat["new+soon"].n} stops: 2 scenes × goals 3/5/8/11 × 5 phases of the 0.5 s check) — {string.Join("; ", rows)}");
        // 고침 목표 넘침 (impl-fix.md; live-result.md 3절: +2 roots 3 times in 9): with the hold no root starts while the bag +
        // the wood flying in reach the goal — at most the one the goal needs; the wood over the goal is only what the last
        // needed root gave beyond it
        Program.Check(stat["new+hold"].worst == 0 && stat["new+hold"].woodWorst <= 1 && stat["new+hold"].sum < stat["new+soon"].sum,
            $"RF8 고침 목표 넘침. the hold: roots +{stat["new+hold"].worst} at most (mean +{AIFmt.F(stat["new+hold"].sum / (double)stat["new+hold"].n, 2)}), wood +{stat["new+hold"].woodWorst} at most, against new+soon roots +{stat["new+soon"].worst} (mean +{AIFmt.F(stat["new+soon"].sum / (double)stat["new+soon"].n, 2)})");
        // the hold costs nothing without a goal (the same time a root as new) and the scene's wood is all in
        foreach (var name in new[] { "line", "patch" })
        {
            var a = Scene(name); var h = Scene(name, int.MaxValue, true, 0f, true);
            Program.Check(h.Holds == 0 && Math.Abs(h.RootsDoneAt - a.RootsDoneAt) < 1e-3f && h.Bag == a.Bag, $"RF8 고침 {name}. without a goal the hold never holds (the same {AIFmt.F(h.RootsDoneAt, 2)} s, the same wood)");
        }
    }
    // the last goal-count table (RF8), for the report
    public static Dictionary<string, (int worst, int sum, int n, int woodWorst)> Last;
    // the roots the cut order needed: the roots in the order they went until their wood reaches the goal
    static int Need(Sim s, int goal)
    {
        int sum = 0, n = 0;
        foreach (int i in s.CutOrder) { if (sum >= goal) break; sum += s.Dropped(i); n++; }
        return n;
    }

    // ---------------------------------------------------------------- RF9 the wiring
    static void Wiring()
    {
        string br = Src("AIBreakSkills.cs"), ga = Src("AIGathering.cs"), body = Src("AIBody.cs");
        Program.Check(br.Contains("_pre = RootPull.Near(server, _t);")
            && br.Contains("var pulled = RootPull.NewPulled(server, player, _t, _pre, out int forced, out var held);")
            && br.Contains("if (AIRootFast.OldStand(since != \"변화 없음\", now - _goneAt)) return BodyInput.Idle;")
            && br.Contains("AIDrops.Note(AIDrops.RootSource, _atGone, after);"),
            "RF9. RootSkill tracks drops present before the cut; a full bag waits and learns from the change since the root disappeared");
        Program.Check(br.Contains("internal static AIRootFast.Pull PullOf(PickUpItemCD p, Entity player) => AIRootFast.PullOf(p.targetEntity == player, p.state == PickUpItemState.ForcePickUp, p.state == PickUpItemState.IsBeingPickedUp);")
            && br.Contains("if (pull == AIRootFast.Pull.Forced) forced++;") && br.Contains("(pull == AIRootFast.Pull.Forced ? held : l).Add(new AIRootTimes.Drop {") && !br.Contains("PulledTo(")
            && br.Contains("if (pre != null && pre.Contains(id) || Times.Claimed(id)) continue;") && br.Contains("> AIRootFast.DropRadius) continue;")
            && br.Contains("!AIRootFast.LeftForRecovery(pick.state == PickUpItemState.HasBeenPickedUp, PullOf(pick, player))")
            && br.Contains("AIDrops.Note(AIDrops.RootSource, new Dictionary<ObjectID, int>(), got);") && br.Contains("AIPlayerSpikeMod.Log(AIRootTimes.Line(r));"),
            "RF9 검수 F2. RootPull: a root's drops are the new ones near it the game already pulls to this player (IsBeingPickedUp), a ForcePickUp one counted apart and waited for; the group's recovery skips only those flying in; each claimed once; the late note; the line");
        // 하6 (rootfix2): the frame's rule is Core's AIRootTimes.Frame (run by RF13); RootPull.Frame only reads the entities (Look) and the bag (RoomUnits)
        Program.Check(br.Contains("var landed = times.Frame(d => Look(em, player, d), (item, variation) => RoomUnits(server, player, (ObjectID)item, variation), now, out bool arrived);")
            && br.Contains("if (arrived) AIGoals.CheckSoon();") && br.Contains("foreach (var r in landed) Note(r);"),
            "RF9 검수 F3. wood of a cut landing in the bag asks for the goal check at the next brain tick (AIGoals.CheckSoon); the late note of the records whose last drop landed");
        // 고침 결함 ①: the room read while the drop flies (and at its claim), shared in turn by the drops landing in one frame
        Program.Check(br.Contains("Room = RoomUnits(server, player, c[0].objectID, c[0].variation) });") && br.Contains("int end = AIBody.MainEnd(em, player, buf.Length);")
            && br.Contains("slots[i] = new AIRootFast.Slot { Empty = buf[i].objectID == ObjectID.None, Id = (int)buf[i].objectID, Variation = buf[i].variation, Amount = buf[i].amount };")
            && br.Contains("return AIRootFast.RoomUnits(slots, (int)id, variation, info != null && info.isStackable);")
            && br.Contains("if (!em.Exists(e) || !em.HasComponent<PickUpItemCD>(e)) return AIRootTimes.Seen.Arrived;") && br.Contains("if (PullOf(pick, player) != AIRootFast.Pull.Other) return AIRootTimes.Seen.Flying;")
            && br.Contains("return pick.state == PickUpItemState.HasBeenPickedUp ? AIRootTimes.Seen.Arrived : AIRootTimes.Seen.Dropped;"),
            "RF9 고침 결함 ①. RootPull: the bag's slots (hotbar + bag) to Core's RoomUnits (stacks to 9999), a drop's place from its entity (Look: gone / picked up in, pulled to me flying, else out of the pull) — the rule is AIRootTimes.Frame (RF13)");
        // 검수 하1 (rootfix3, work/2026-11/2026-11-15-뿌리남은결함/impl-fix.md): the bodies ② · 하4 changed — the room by units is Core's
        // DropsRoom / UnitsRoom (run by RF13), the forced drops claimed with the flying ones (the review's M6-M8 put each back)
        int nr = br.IndexOf("internal static bool Room(World server, Entity player, List<AIRootTimes.Drop> drops)", StringComparison.Ordinal), nw = br.IndexOf("internal static bool WoodRoom(World server, Entity player)", StringComparison.Ordinal);
        int c3 = br.IndexOf("internal static string Claim(AIRootTimes.Rec r, List<AIRootTimes.Drop> drops, List<AIRootTimes.Drop> held)", StringComparison.Ordinal);
        string Line(int at) => at < 0 ? "" : br.Substring(at, br.IndexOf('\n', at) - at);
        string Body(int at) { if (at < 0) return ""; int e = br.IndexOf("\n    }\n", at, StringComparison.Ordinal); return e < 0 ? "" : br.Substring(at, e - at); }
        Program.Check(Line(nr) == "internal static bool Room(World server, Entity player, List<AIRootTimes.Drop> drops) => AIRootFast.DropsRoom(drops, item => AIBody.BagHasRoomFor(server, player, (ObjectID)item));"
            && Line(nw) == "internal static bool WoodRoom(World server, Entity player) => AIRootFast.UnitsRoom(RoomUnits(server, player, ObjectID.Wood, 0), () => AIBody.BagHasRoomFor(server, player, ObjectID.Wood));"
            && Regex.Matches(br, @"\bstring got = RootPull\.Claim\(").Count == 1 && br.Contains("string got = RootPull.Claim(_rec, pulled, held);")
            && Body(c3).Contains("if (held != null) drops.AddRange(held);") && Body(c3).Contains("return Claim(r, drops);")
            && br.Contains("internal static bool GoalBagFull(World server, Entity player, ObjectID item) => item != ObjectID.None && AIRootFast.BagFullByUnits(RoomUnits(server, player, item, 0));")
            && Src("AIBrain.GatherScript.cs").Contains("try { if (!f.BagFull && RootPull.GoalBagFull(server, player, Goal.item)) f.BagFull = true; } catch { }"),
            "RF9 검수 하1 (rootfix3). RootPull.Room / WoodRoom are Core's DropsRoom / UnitsRoom (units first, the slot rule only when not read), the cut's end claims the forced drops too (Claim(_rec, pulled, held)); 하3: the gather script's bag full by the goal item's units (GoalBagFull), set true only");
        // 고침 목표 넘침: the group holds the start of the next root by the measured wood step and the wood flying in; the step
        // is read where AIGoals.CheckDone reads it (StepProgress), the goal itself is not touched
        Program.Check(ga.Contains("if (_allRoots && HoldRoot(server, player, now)) return BodyInput.Idle;") && ga.IndexOf("if (_allRoots && HoldRoot(server, player, now))", StringComparison.Ordinal) < ga.IndexOf("RootPull.NextStart(now, \"묶음 \"", StringComparison.Ordinal)
            && ga.IndexOf("string limited = AIGathering.LimitTarget(server, player, _targets[_index], LocalAcquired);", StringComparison.Ordinal) < ga.IndexOf("if (_allRoots && HoldRoot(server, player, now))", StringComparison.Ordinal)
            && ga.Contains("bool hold = AIRootFast.HoldNext(count, progress, flying, _holdAt >= 0f,") && ga.Contains("public bool RootGoal(World server, Entity player, out long count, out long progress, out long flying) => RootPull.Goal(server, player, out count, out progress, out flying);")
            && br.Contains("if (g == null || !g.IsReal || g.item != ObjectID.Wood || g.count <= 0 || !AIGoals.MeasuredStep(g)) return false;")
            && br.Contains("if (!AIGoals.StepProgress(server, player, out _, out _, out _, out progress)) return false;") && br.Contains("count = g.count; flying = Times.FlyingAmount((int)ObjectID.Wood, d => Look(em, player, d) == AIRootTimes.Seen.Flying);")
            && !Regex.IsMatch(ga + br, @"AIGoals\.(EndGoal|CheckDone|ClearGoal)\s*\(|AIGoals\.Goal\s*=[^=]"),
            "RF9 고침 목표 넘침. the group's hold: behind _allRoots, after the target's check and the user ceiling, before the next root starts; the step read as CheckDone reads it (StepProgress), wood only; the goal never ended or changed here");
        int b0 = br.IndexOf("internal static AIRootTimes.Rec Begin(World server, Entity player, int2 t, float now)"), b1 = b0 < 0 ? -1 : br.IndexOf("\n    }\n", b0);
        string begin = b0 < 0 || b1 < 0 ? "" : br.Substring(b0, b1 - b0);
        Program.Check(begin.Contains("try") && begin.Contains("catch (Exception e) { AIPlayerSpikeMod.LogError(\"root pull: timing record start failed\", e); return null; }")
            && begin.Contains("math.distance(AIBody.Pos(server, player).xz, (float2)t)") && br.Contains("_rec = RootPull.Begin(server, player, _t, now);"),
            "RF9 검수 F9. RootPull.Begin catches what it throws: the cut starts unrecorded instead of failing");
        Program.Check(br.Contains("AIBody.Current is TunnelSkill ? \"tunnel\" : AIBody.Current is AIGatherSkill ? \"group\" : \"single\"")
            && Src("AIGathering.cs").Contains("_targets[_index].Kind == \"root\" ? \"group#\" + (_index + 1) + (_joinedKeys.Contains(_targets[_index].Key) ? \"+join\" : \"\") : null")
            && br.Contains("AIRootTimes.Track(_rec, inReach, AIMotion.SwingSeq, AIMotion.SwingLeft, now);"),
            "RF9 검수 F5. the line's src (the group's number and taken-in mark, a dig's way, single) and cd (the swing cooldown left when in reach)");
        Program.Check(body.Contains("try { RootPull.Frame(server, player, now); } catch (Exception e)") && body.Contains("RootPull.NextStart(now, s.Name);"),
            "RF9. AIBody: the frame of the cut roots' drops and lines once a frame; every new skill is the 'next' of a cut that ended");
        Program.Check(ga.Contains("_allRoots = AIRootFast.AllRoots(Array.ConvertAll(_targets, t => t.Kind));   // rootfast")
            && ga.Contains("if (_allRoots && recovery != null && !_world.DropLeft(server, player, _targets[_index])) recovery = null;")
            && ga.Contains("if (_allRoots && AIRootFast.SettleOver(_world.DropLeft(server, player, _targets[_index]), now, _settleUntil)) _settleUntil = now;")
            && ga.Contains("if (_allRoots && _hasCut) PickNext(server, player);") && ga.Contains("if (_allRoots && report) Joinable(observation);")
            && ga.Contains("public bool MayJoin(World server, Entity player, AIGatherTarget target) => target.Kind == \"root\" && Check(server, player, target) == null && AIEdge.RootJoinRefusal(target.Tile) == null && !AIEdge.IsEdgeTile(target.Tile) && AIExpedition.ActiveLimits().Count == 0;")
            && Src("AIEdge.Guard.cs").Contains("public static string RootJoinRefusal(int2 t) => AIRootFast.JoinRefusal(PlanActive, PlanActive ? AIBaseGuard.RootJoinRefusal(ShapeCached(), (t.x, t.y)) : null, !PlanActive && AIShare.InSharedBase(t.x, t.y));")
            && !ga.Contains("_picked") && ga.Contains("if (_allRoots && _joinedKeys.Contains(_targets[_index].Key)) { _skipped++;") && ga.Contains("if (_allRoots && !success && _joinedKeys.Contains(_targets[_index].Key)) { _skipped++;")
            && ga.Contains("(_joinedKeys.Contains(_targets[_index].Key) ? \"+join\" : \"\")") && ga.Contains("_taken++; _joinedKeys.Add(t.Key);"),
            "RF9. the group: an all-roots group; no walk to drops flying in; the settle ends when none is left; the next root picked; touching roots taken in (검수 F1: not inside the base, not an edge tile in the candidate's words — the same shape as EdgeTileNote —, no user ceiling)");
    }

    // ---------------------------------------------------------------- RF13 뿌리 남은 결함 (rootfix2-20261115)
    // work/2026-11/2026-11-15-뿌리남은결함/impl.md: ② a Wood stack full at 9999 is no room (live-result.md 6절 2), ③ R6a-가는길에들름
    // measured from the root group's root now (live-result.md 4절), review-fix.md 하1 · 하2 · 하4 · 하6 (the frame's rule run)
    static AIRootFast.Slot Sl(int id, int amount, int variation = 0) => new AIRootFast.Slot { Id = id, Variation = variation, Amount = amount };
    static readonly AIRootFast.Slot EmptySl = new AIRootFast.Slot { Empty = true };
    static AIRootTimes.Drop Wd(long id, int amount) => new AIRootTimes.Drop { Id = id, Item = 5, Name = "Wood", Amount = amount };
    static void Rootfix2()
    {
        const int W = 5;   // the item id the drops above stand for Wood with
        // ② the room by units (Core RoomUnits, RootPull.RoomUnits gives it the slots 0 .. MainEnd): Wood 9999 and no empty slot
        // takes none (the slot rule, AIBody.BagHasRoomFor, said yes: a stack of the item), 9998 takes 1, an empty slot a stack,
        // an unstackable thing 1 a slot, another variation's stack nothing
        int uFull = AIRootFast.RoomUnits(new[] { Sl(W, 9999), Sl(7, 3) }, W, 0, true), uOne = AIRootFast.RoomUnits(new[] { Sl(W, 9998), Sl(7, 3) }, W, 0, true);
        int uEmpty = AIRootFast.RoomUnits(new[] { Sl(W, 9999), EmptySl }, W, 0, true), uTool = AIRootFast.RoomUnits(new[] { EmptySl, EmptySl, Sl(9, 1) }, 9, 0, false), uVar = AIRootFast.RoomUnits(new[] { Sl(W, 10, 1) }, W, 0, true);
        const bool slotRule = true;   // BagHasRoomFor at Wood 9999 + no empty slot
        Program.Check(uFull == 0 && uOne == 1 && uEmpty == 9999 && uTool == 2 && uVar == 0
            && !AIRootFast.HasRoom(uFull, slotRule) && AIRootFast.HasRoom(uOne, false) && AIRootFast.HasRoom(-1, true) && !AIRootFast.HasRoom(-1, false),
            $"RF13 ②. the bag's room by units: Wood 9999 + no empty slot {uFull}, 9998 {uOne}, an empty slot {uEmpty}, two empty slots for an unstackable thing {uTool}, another variation's stack {uVar}; HasRoom by the units (the slot rule only when they were not read)");
        // a root cut at Wood 9999, no empty slot: its drop flying in (the game pulls it anyway: live-result-fix 3절) or none seen
        // after 0.2 s → the old stand to 3 s (end=wait3), not end=nodrops; room for 1 (9998) is still pulled
        var flyFull = AIRootFast.AfterGone(0.1f, 1, 0, AIRootFast.HasRoom(uFull, slotRule), AIRootFast.HasRoom(uFull, slotRule));
        var noneFull = AIRootFast.AfterGone(0.25f, 0, 0, true, AIRootFast.HasRoom(uFull, slotRule));
        var noneWas = AIRootFast.AfterGone(0.25f, 0, 0, true, slotRule);
        Program.Check(flyFull == AIRootFast.Gone.Old && noneFull == AIRootFast.Gone.Old && noneWas == AIRootFast.Gone.NoDrops && AIRootFast.OldStand(false, 2.9f) && !AIRootFast.OldStand(false, 3f)
            && AIRootFast.AfterGone(0.1f, 1, 0, AIRootFast.HasRoom(uOne, false), true) == AIRootFast.Gone.Pulled,
            $"RF13 ②. Wood 9999, no empty slot: a drop flying in → {flyFull}, none seen after 0.2 s → {noneFull} (by the slot rule: {noneWas}, the live end=nodrops) — the old stand to 3 s; room for 1 is still pulled");
        // 하1: the frame a drop lands, the group ticks before RootPull.Frame — the bag already has its 2 (19 of 20) while the record
        // still says 2 flying: 19 + 2 reached 20, a hold of one frame (then state=go waited≈0.02). Read from the drop: 0 flying,
        // the root still needed is cut at once
        var t = new AIRootTimes();
        var r = t.Begin(0, 0, 10f, 1f, 0, "group#1");
        t.Claim(r, new List<AIRootTimes.Drop> { Wd(71, 2) });
        AIRootTimes.Ended(r, 10.3f, "pulled", -1f, "Wood+2");
        var landedNow = new Dictionary<long, AIRootTimes.Seen> { [71] = AIRootTimes.Seen.Arrived };
        long stale = t.FlyingAmount(W), seen = t.FlyingAmount(W, d => landedNow[d.Id] == AIRootTimes.Seen.Flying);
        bool heldBefore = AIRootFast.HoldNext(20, 19, stale, false, 0f, 0f, 0f), heldNow = AIRootFast.HoldNext(20, 19, seen, false, 0f, 0f, 0f);
        Program.Check(stale == 2 && seen == 0 && heldBefore && !heldNow,
            $"RF13 하1. the frame wood lands: the record alone says {stale} flying beside the bag's 19 of 20 (held: {heldBefore}); read from the drop {seen} (held: {heldNow}) — no hold of one frame");
        // 하2: the words of a cut again
        string capped = AIRootFast.ResumeWords("Wood", 20, 14, 6, AIRootFast.HoldMaxSeconds + 0.05f), part = AIRootFast.ResumeWords("Wood", 20, 17, 1, 0.4f), none = AIRootFast.ResumeWords("Wood", 20, 19, 0, 0.62f);
        Program.Check(capped.Contains("4초 넘게 기다림") && !part.Contains("초 넘게 기다림") && part.Contains("일부가 들어오지 않아") && none.Contains("끌려오던 나무가 다 들어오지 않음") && !none.Contains("초 넘게"),
            "RF13 하2. the 4 s cap is said only when it was reached; wood still flying under it — some of it fell out: " + part);
        // 하6 (결함 ① · 하4): AIRootTimes.Frame, the rule RootPull.Frame runs. Two cuts: A 2 + B 1 Wood, C 1 + D 1 Wood (D stands for
        // a drop that was still ForcePickUp at its claim, 하4). Frame 1 all flying, the room read once for Wood (5); frame 2 the room
        // read again (2: the bag filled meanwhile) and kept on every drop; frame 3 A and B land together — in turn B 1 of 2, A 1
        // of the 1 left (1 lost) —, D falls out of the pull (lost whole), C still flies (the room now 0); frame 4 C lands: in 0, lost 1
        var tf = new AIRootTimes();
        var ra = tf.Begin(1, 0, 20f, 1f, 0, "group#1"); var rb = tf.Begin(2, 0, 20f, 1f, 0, "group#2");
        tf.Claim(ra, new List<AIRootTimes.Drop> { Wd(81, 2), Wd(82, 1) }); tf.Claim(rb, new List<AIRootTimes.Drop> { Wd(83, 1), Wd(84, 1) });
        AIRootTimes.Ended(ra, 20.05f, "pulled", -1f, "Wood+3"); AIRootTimes.Ended(rb, 20.05f, "pulled", -1f, "Wood+2");
        var at = new Dictionary<long, AIRootTimes.Seen>(); int reads = 0, roomIs = 5;
        Func<AIRootTimes.Drop, AIRootTimes.Seen> look = d => at.TryGetValue(d.Id, out var s) ? s : AIRootTimes.Seen.Flying;
        Func<int, int, int> room = (item, v) => { reads++; return item == W && v == 0 ? roomIs : -1; };
        var f1 = tf.Frame(look, room, 20.1f, out bool a1);
        roomIs = 2; var f2 = tf.Frame(look, room, 20.2f, out bool a2);
        bool roomKept = ra.Flying.All(d => d.Room == 2) && rb.Flying.All(d => d.Room == 2);
        long flying2 = tf.FlyingAmount(W, d => look(d) == AIRootTimes.Seen.Flying);
        at[81] = AIRootTimes.Seen.Arrived; at[82] = AIRootTimes.Seen.Arrived; at[84] = AIRootTimes.Seen.Dropped; roomIs = 0;
        var f3 = tf.Frame(look, room, 20.3f, out bool a3);
        long flying3 = tf.FlyingAmount(W, d => look(d) == AIRootTimes.Seen.Flying);
        at[83] = AIRootTimes.Seen.Arrived;
        var f4 = tf.Frame(look, room, 20.4f, out bool a4);
        string la = AIRootTimes.Line(ra), lb = AIRootTimes.Line(rb);
        Program.Check(f1.Count == 0 && !a1 && f2.Count == 0 && !a2 && roomKept && flying2 == 5 && reads == 3 && a3 && f3.Count == 1 && f3[0] == ra && flying3 == 1 && a4 && f4.Count == 1 && f4[0] == rb
            && la.Contains(" in=2 lost=1 ") && lb.Contains(" in=0 lost=2 ") && AIRootTimes.ArrivedCounts(ra)[W] == 2 && AIRootTimes.ArrivedCounts(rb).Count == 0 && ra.Bag == 20.3f && rb.Bag < 0f,
            $"RF13 하6. AIRootTimes.Frame: the room read once an item a frame and kept on the flying drops (5, then 2, then 0: {reads} reads); drops landing in one frame share the room read the frame before, in turn (1 + 1 of 2); one out of the pull lost whole; one landing with no room left lost — {la} | {lb}");
        // ③ (live-result.md 4절, rf-chain: '하던 채집(group:Wood@-68,-10)까지 7.9칸 남았는데 …'): a root group along a line, its first
        // member 8 tiles behind the body, its root now 1 tile ahead, a visible ore 3 tiles off on the way. Measured from the key
        // (RunAt false: not a root group) the ore is taken first; from the root now nothing is (what is left is
        // within DetourMinLeftTiles) and the group goes on to the roots taken in
        const string gkey = "gather:root:-68,-10|root:-67,-10|root:-66,-10";
        GatherFacts Facts(float lookAt, string running, float bodyX, bool rootNow) => new GatherFacts { Now = lookAt, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, RunningKey = running, X = bodyX, Y = -10f, RunAt = rootNow, RunX = -59f, RunY = -10f };
        var picks = new List<string>(); string why = "";
        foreach (bool runAt in new[] { false, true })
        {
            var st = new GatherScriptState(7);
            var group = new GatherRow { Kind = "gather_group", Key = gkey, Progress = true, Dist = 1f, X = -68, Y = -10, HasPos = true, Group = 3, ExKey = GatherScriptState.ExKeyOf("gather_group", gkey, "Wood", -68, -10) };
            var p0 = st.Decide(new List<GatherRow> { group }, Facts(0f, "", -69f, false), GatherScriptParams.Default);
            var rows = new List<GatherRow> { new GatherRow { Kind = "continue", Key = gkey, ExKey = gkey }, new GatherRow { Kind = "mine", Key = "mine:-63,-11", Progress = true, Dist = 3.2f, X = -63, Y = -11, HasPos = true, ExKey = "mine:-63,-11" } };
            var p1 = st.Decide(rows, Facts(5f, gkey, -60f, runAt), GatherScriptParams.Default);
            picks.Add(p0.Rule + " → " + p1.Rule); if (!runAt) why = p1.Why;
        }
        Program.Check(picks.Count == 2 && picks[0] == "R6a-보이는대상 → R6a-가는길에들름" && picks[1] == "R6a-보이는대상 → R6-하던채집계속",
            $"RF13 ③. a root group along a line: from its first member ({picks[0]}: {why}); from its root now ({picks[1]})");
        // ③ wiring: the root now only from an all-roots group (RootNow: false for other groups — the script
        // measures from the key as before), read right after the running key
        string ga = Src("AIGathering.cs"), gs = Src("AIBrain.GatherScript.cs"), sc = Src(Path.Combine("Core", "AIGatherScript.cs"));
        int rk = gs.IndexOf("f.RunningKey = cur?.Key ?? \"\";", StringComparison.Ordinal), rn = gs.IndexOf("rootGroup.RootNow(out int2 rootAt)", StringComparison.Ordinal);
        Program.Check(ga.Contains("public bool RootNow(out int2 tile)   // rootfast") && ga.Contains("return _allRoots && _index < _targets.Length;")
            && gs.Contains("if (cur is AIGatherSkill rootGroup && rootGroup.RootNow(out int2 rootAt)) { f.RunAt = true; f.RunX = rootAt.x; f.RunY = rootAt.y; }") && rk > 0 && rn > rk
            && sc.Contains("if (f.RunAt) { tx = f.RunX; ty = f.RunY; }") && !Regex.IsMatch(sc, @"RunAt\s*=[^=]"),
            "RF13 ③ wiring. AIGatherSkill.RootNow (false unless _allRoots) → GatherFacts.RunAt after the running key → Detour only; Core never sets it");
        // ---- rootfix3 (2026-11-16, work/2026-11/2026-11-15-뿌리남은결함/impl-fix.md: review.md 하1 · 하2 · 하3 · 하4)
        // 하1: RootPull.Room / WoodRoom's rule (RF9 reads that they are these): a drop by the units read at its claim — Wood 9999 and
        // no empty slot (0) is no room though the slot rule says yes; the slot rule only for a drop whose units were not read (-1)
        int asked = 0;
        Func<int, bool> slotYes = item => { asked++; return true; }, slotNo = item => { asked++; return false; };
        var full = new List<AIRootTimes.Drop> { new AIRootTimes.Drop { Id = 1, Item = W, Amount = 2, Room = 0 } };
        var one = new List<AIRootTimes.Drop> { new AIRootTimes.Drop { Id = 2, Item = W, Amount = 2, Room = 1 } };
        var unread = new List<AIRootTimes.Drop> { new AIRootTimes.Drop { Id = 3, Item = W, Amount = 1 } };
        bool dFull = AIRootFast.DropsRoom(full, slotYes), dOne = AIRootFast.DropsRoom(one, slotNo); int askedRead = asked;
        bool dUnreadYes = AIRootFast.DropsRoom(unread, slotYes), dUnreadNo = AIRootFast.DropsRoom(unread, slotNo), dMix = AIRootFast.DropsRoom(one.Concat(full).ToList(), slotYes);
        int wAsked = 0;
        bool wFull = AIRootFast.UnitsRoom(0, () => { wAsked++; return true; }), wOne = AIRootFast.UnitsRoom(1, () => { wAsked++; return false; }); int wAskedRead = wAsked;
        bool wUnread = AIRootFast.UnitsRoom(-1, () => { wAsked++; return true; }), wUnreadNo = AIRootFast.UnitsRoom(-1, () => { wAsked++; return false; });
        Program.Check(!dFull && dOne && askedRead == 0 && dUnreadYes && !dUnreadNo && !dMix && AIRootFast.DropsRoom(new List<AIRootTimes.Drop>(), slotNo)
            && !wFull && wOne && wAskedRead == 0 && wUnread && !wUnreadNo && wAsked == 2,
            $"RF13 하1 (rootfix3). DropsRoom: a drop read at 0 units no room ({dFull}, the slot rule said yes), 1 room ({dOne}, the slot rule said no); not read: the slot rule ({dUnreadYes}/{dUnreadNo}); one full of two: none ({dMix}). UnitsRoom: 0 {wFull}, 1 {wOne}, -1 by the slot rule ({wUnread}/{wUnreadNo}); the slot rule asked only when not read");
        // 하4: only drops still ForcePickUp toward me after 0.2 s — pulled (claimed with the flying, by their room), not nodrops;
        // under 0.2 s still a wait; no room for them the old stand; none at all as before
        var g4 = new[] { AIRootFast.AfterGone(0.19f, 0, 1, true, true), AIRootFast.AfterGone(0.2f, 0, 1, true, true), AIRootFast.AfterGone(0.25f, 0, 2, false, true), AIRootFast.AfterGone(0.25f, 0, 0, true, true) };
        Program.Check(g4.SequenceEqual(new[] { AIRootFast.Gone.Wait, AIRootFast.Gone.Pulled, AIRootFast.Gone.Old, AIRootFast.Gone.NoDrops }),
            "RF13 하4 (rootfix3). only forced drops left after 0.2 s: wait under it, then pulled (no room: the old stand), none: nodrops — " + string.Join(",", g4));
        // 하3: the gather script's bag full by the goal item's units (RootPull.GoalBagFull, with rootfast on): 0 full, unread or any room not
        Program.Check(AIRootFast.BagFullByUnits(uFull) && !AIRootFast.BagFullByUnits(uOne) && !AIRootFast.BagFullByUnits(uEmpty) && !AIRootFast.BagFullByUnits(-1),
            $"RF13 하3 (rootfix3). the goal item's units none (Wood 9999 + no empty slot: {uFull}) is a full bag; 9998 ({uOne}), an empty slot, unread (-1) are not");
        // 하3 in the script: the full bag goes the old way — R5-가방가득 (said upward), and while keeping on past the count the
        // keep-going's bag end (gathermore; the script's own rows of a root group running)
        {
            var st = new GatherScriptState(7);
            var group = new GatherRow { Kind = "gather_group", Key = gkey, Progress = true, Dist = 1f, X = -68, Y = -10, HasPos = true, Group = 3, ExKey = GatherScriptState.ExKeyOf("gather_group", gkey, "Wood", -68, -10) };
            st.Decide(new List<GatherRow> { group }, Facts(0f, "", -69f, false), GatherScriptParams.Default);
            var ff = Facts(5f, gkey, -60f, true); ff.BagFull = true;
            var pf = st.Decide(new List<GatherRow> { new GatherRow { Kind = "continue", Key = gkey, ExKey = gkey }, group }, ff, GatherScriptParams.Default);
            Program.Check(pf.Rule == "R5-가방가득", "RF13 하3 (rootfix3). a root group running with the bag full (the goal item's units none) → " + pf.Rule + " (R5-가방가득: the body stops, said upward)");
        }
        // 하2: the hand rules' Q2 (R6o-목표밖광석) on the same line — the ore beside the way, 2 tiles off the body. From the group's
        // first member (8 tiles back: more than Q2LeftTiles) the group is cut for the ore; from its root now (1 tile) it goes on to the
        // roots taken in (사용자 결정 '있는 거 다 캐'). RunAt false falls back to the running key
        var hand = new List<string>(); string handWhy = "";
        foreach (bool runAt in new[] { false, true })
        {
            var st = new GatherScriptState(7);
            var group = new GatherRow { Kind = "gather_group", Key = gkey, Progress = true, Dist = 1f, X = -68, Y = -10, HasPos = true, Group = 3, ExKey = GatherScriptState.ExKeyOf("gather_group", gkey, "Wood", -68, -10) };
            GatherFacts HF(float tm, string running, float bx, bool rn) { var hf = Facts(tm, running, bx, rn); hf.Hand = true; hf.HandQ2 = true; hf.PickDur = 400; hf.BagEmpty = 20; hf.GoalLeft = 5; return hf; }
            var h0 = st.Decide(new List<GatherRow> { group }, HF(0f, "", -69f, false), GatherScriptParams.Default);
            var ore = new GatherRow { Kind = "mine", Key = "mine:-61,-12", ExKey = "mine:-61,-12", OffOre = true, Item = "TinOre", OreSeen = 1, HasPos = true, X = -61, Y = -12, Dist = 2.24f };
            var h1 = st.Decide(new List<GatherRow> { new GatherRow { Kind = "continue", Key = gkey, ExKey = gkey }, ore }, HF(5f, gkey, -60f, runAt), GatherScriptParams.Default);
            hand.Add(h0.Rule + " → " + h1.Rule); if (!runAt) handWhy = h1.Why;
        }
        Program.Check(hand.Count == 2 && hand[0].EndsWith(" → R6o-목표밖광석", StringComparison.Ordinal) && hand[1].EndsWith(" → R6-하던채집계속", StringComparison.Ordinal),
            $"RF13 하2 (rootfix3). the hand rules' Q2 on a root group along a line: from its first member ({hand[0]}: {handWhy}); from its root now ({hand[1]})");
        string hd = Src(Path.Combine("Core", "AIGatherHand.cs"));
        Program.Check(hd.Contains("if (targetRuns && KeyTile(f.RunningKey, out dx, out dy)) { if (f.RunAt) { dx = f.RunX; dy = f.RunY; } kind = \"target\"; return true; }")
            && hd.Contains("if (now - CommitAt < P.Q2StartSeconds || !KeyTile(f.RunningKey, out float tx, out float ty)) return null;\n            if (f.RunAt) { tx = f.RunX; ty = f.RunY; }")
            && Regex.Matches(hd, @"\bf\.RunAt\b").Count == 2 && !Regex.IsMatch(hd, @"RunAt\s*=[^=]"),
            "RF13 하2 wiring (rootfix3). Q2's 'left to the running target' and its next place read the root now only with RunAt (only available for groups of roots), as R6a's Detour; the hand rules never set it");
    }
}
