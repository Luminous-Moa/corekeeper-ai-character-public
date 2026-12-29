// unusedfix-8 (2026-11-20, 합본 ⑧ 실기 90018423 cause-8.md 문제 2 · 덤): two defects found live, each reproduced here first.
//   결함 A  a give after smelting blocked: the giver put the bars down beside another AI that stood within its pickup reach, that AI
//           took them ('지정 수령자 이외의 플레이어가 가져감'), the failed give row was left out and the step ended '건네기 줄 없음'.
//           A1 the ① rules give the give again (bounded) after that failure while the bag still holds it (Core/AICraftScript.cs)
//           A2 the give skill stands where only the recipient is in pickup reach before it puts down (Core/AIGiveSpot.cs, AIInventory.cs)
//           A3 the failure says who took it (AIInventory.cs CaptureDelivery)
//   결함 B  a tidy store pinned to bag slot 18 moved hotbar slot 9 of the same item first (Player-M1.log 6588, t=724.2), which
//           cleared that slot's unused mark: the goal chest errand (AIInventoryMenu.ChestErrand) took the first carried slot of the
//           item and never read the goal's slot (cut from the brain file by srccut/SrcCut.cs, run on SrcCutStubs.cs)
using System;
using System.Collections.Generic;
using System.Linq;

public static class UnusedFix8Tests
{
    static void Check(bool ok, string what) => Program.Check(ok, "UF8 " + what);

    // ---- 결함 B: the slot a pinned store moves
    public static void RunB()
    {
        Check(SrcCut.ChestErrandCut.Missing == null, "B cut: ChestErrand's carried pick is cut from AIInventoryMenu.cs: " + SrcCut.ChestErrandCut.Missing);
        if (SrcCut.ChestErrandCut.Missing != null) return;
        // the live bag (t=721.8, ChatGPT): WoodMiningPick in hotbar 9 (the unused piece) and bag 18 (the 나눔 piece); Items lists the hotbar first
        var bag = new List<SrcCut.MenuItem>
        {
            new SrcCut.MenuItem { slot = 9, value = new SrcCut.ContainedObjectsBuffer { objectID = SrcCut.ObjectID.WoodMiningPick, amount = 40 } },
            new SrcCut.MenuItem { slot = 18, value = new SrcCut.ContainedObjectsBuffer { objectID = SrcCut.ObjectID.WoodMiningPick, amount = 12 } },
        };
        var w = new SrcCut.World(); var p = new SrcCut.Entity();
        SrcCut.MenuItem Pick(int goalSlot) => bag.Find(i => SrcCut.ChestErrandCut.StoreCarried(w, p, new SrcCut.AIGoal { slot = goalSlot }, SrcCut.ObjectID.WoodMiningPick, i));
        var pinned = Pick(18);
        Check(pinned != null && pinned.slot == 18, $"B store slot=18 (tidy ① 'store WoodMiningPick 1 chest:-79,35 slot=18'): the errand moves bag slot 18, not hotbar 9 first (live: errand_store:…:9:1 at t=724.2) — moved {(pinned == null ? "none" : pinned.slot.ToString())}");
        var free = Pick(-1);
        Check(free != null && free.slot == 9, "B store with no slot: the first carried slot of the item, as before (9)");
        bag.RemoveAt(1);
        Check(Pick(18) == null, "B store slot=18 whose piece is gone from 18: no errand from another slot (the step's own check says why; the unused mark of 9 stays)");
    }

    // ---- 결함 A1: the give again after another player took the put-down item
    static int Retries => CraftScriptParams.Default.GiveOtherTakenRetries;   // the gives after the first such failure
    const string OtherTaken = "내려놓은 물건을 지정 수령자 이외의 플레이어가 가져감(재전송 없음)";
    static CraftFacts GiveFacts(float now) => new CraftFacts { Step = GoalKind.Give, Now = now, StepKey = "give CopperBar 8 Luminous", Hp = 100, MaxHp = 100, Hunger = 80 };
    public static void RunA1()
    {
        var P = CraftScriptParams.Default;
        const string key = "inventory:give:5:8:83956";
        var rows = new List<CraftRow> { new CraftRow { Kind = "inventory", Key = key, ExKey = key, Role = CraftRole.Give } };
        var st = new CraftScriptState(1);
        var p = st.Decide(rows, GiveFacts(0f), P);
        Check(p.Index == 0 && p.Rule == "C7-건네기", "A1 the give row is picked (C7-건네기): " + p.Rule);
        // the live failure (Player-M1.log 18678, t=1772.8): the bag still holds 12 of 20 → the give is tried again, not '건네기 줄 없음'
        st.NoteEnd(key, 1, OtherTaken, false, 0.4f, P);
        p = st.Decide(rows, GiveFacts(1.5f), P);
        Check(p.Index == 0 && !p.Blocked, $"A1 after '{OtherTaken}' with the item still in the bag: the give again (live: excluded=1 → C-막힘 '건네기 줄 없음' → goal_stalled) — {(p.Blocked ? "blocked: " + p.BlockedWhy : p.Rule)}");
        // bounded: after the retries the row is left out as any failure is (then blocked)
        int tries = 1;
        for (int n = 0; n < 6 && p.Index == 0 && !p.Blocked; n++) { st.NoteEnd(key, 1, OtherTaken, false, 2f + n, P); tries++; p = st.Decide(rows, GiveFacts(2.5f + n), P); }
        Check(p.Blocked && p.BlockedWhy == "건네기 줄 없음 — " + OtherTaken && tries == 1 + Retries, $"A1 bounded: {Retries} more gives after the first such failure, then left out and blocked with reason ({tries} gives, {(p.Blocked ? p.BlockedWhy : p.Rule)})");
        // a new step (after the left-out time) starts the count over
        float later = 10f + P.FailExcludeSeconds;
        var f2 = GiveFacts(later); f2.StepKey = "give CopperBar 8 Luminous #2";
        bool first = st.Decide(rows, f2, P).Index == 0;
        st.NoteEnd(key, 1, OtherTaken, false, later + 0.4f, P);
        f2 = GiveFacts(later + 1.5f); f2.StepKey = "give CopperBar 8 Luminous #2";
        Check(first && st.Decide(rows, f2, P).Index == 0, "A1 a new give step: the count starts over (the give again after its first such failure)");
        // any other failure: left out at once, as before
        st = new CraftScriptState(1); st.Decide(rows, GiveFacts(0f), P);
        st.NoteEnd(key, 1, "수령자가 현재 보이지 않아 내려놓지 않음", false, 0.4f, P);
        p = st.Decide(rows, GiveFacts(1.5f), P);
        Check(p.Blocked && p.BlockedWhy == "건네기 줄 없음 — 수령자가 현재 보이지 않아 내려놓지 않음", "A1 another failure (recipient out of view): left out and blocked with reason: " + p.BlockedWhy);
        // the item gone from the bag: the bag rule first, as before (the C5 recheck puts a take in)
        st = new CraftScriptState(1); st.Decide(rows, GiveFacts(0f), P);
        st.NoteEnd(key, 1, OtherTaken, false, 0.4f, P);
        var f3 = GiveFacts(1.5f); f3.InBag = false;
        p = st.Decide(rows, f3, P);
        Check(p.Blocked && p.BlockedWhy == "가방에 그 물품이 없음", "A1 the item no longer in the bag: '가방에 그 물품이 없음' as before (the recheck takes from the chest, SM-6)");
        Check(AIGiveSpot.OtherTaken(OtherTaken) && !AIGiveSpot.OtherTaken("수령자가 현재 보이지 않아 내려놓지 않음") && !AIGiveSpot.OtherTaken(null), "A1 the words: the give skill's failure is read by AIGiveSpot.OtherTaken");
    }

    // ---- 결함 A2: where the giver puts the item down
    static float D(float ax, float ay, float bx, float by) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
    public static void RunA2()
    {
        // the live scene (Player-M1.log 18676~18686, t=1772.4~1772.8): the giver ChatGPT ended its approach at (-81.33, 31.33), within a
        // tile of the host; Claude waited beside the furnace at (-81.67, 30.28) (C2-곁에서기다림), its pickup reach 1.4 (AutoPickUpItemCD base).
        // The host's spot is not in the log: here (-80.60, 31.90), 0.93 from the giver (the approach stops within 1.0).
        float sx = -81.33f, sy = 31.33f, rx = -80.60f, ry = 31.90f;
        var claude = new AIGiveSpot.Other { Name = "Claude", X = -81.67f, Y = 30.28f, Reach = 1.4f };
        var others = new List<AIGiveSpot.Other> { claude };
        Check(D(sx, sy, claude.X, claude.Y) < claude.Reach && D(sx, sy, rx, ry) <= 1.0f, $"A2 the live scene: the put-down spot (the giver's feet) is {D(sx, sy, claude.X, claude.Y):F2} from Claude, inside its reach 1.4 (why Claude took the bars)");
        var v = AIGiveSpot.Spot(sx, sy, rx, ry, others);
        Check(v.Act == AIGiveSpot.Act.Move, $"A2 the live scene: not put down there — the giver steps aside first ({v.Act}; near {AIGiveSpot.NearWords(v)})");
        Check(v.Act == AIGiveSpot.Act.Move && D(v.X, v.Y, claude.X, claude.Y) > claude.Reach + AIGiveSpot.Margin && D(v.X, v.Y, rx, ry) <= 1.0f && D(v.X, v.Y, rx, ry) < 1.4f,
            $"A2 the stand point ({v.X:F2}, {v.Y:F2}): out of Claude's reach + margin ({D(v.X, v.Y, claude.X, claude.Y):F2}), still within the give's tile of the host ({D(v.X, v.Y, rx, ry):F2}) and the host's reach");
        Check(v.Who == "Claude" && AIGiveSpot.NearWords(v).StartsWith("Claude("), "A2 who stood near is told: " + AIGiveSpot.NearWords(v));
        // the nearest such point to the giver (a short step)
        Check(v.Act == AIGiveSpot.Act.Move && D(sx, sy, v.X, v.Y) < 1.6f, $"A2 the step aside is short ({D(sx, sy, v.X, v.Y):F2} tiles)");
        // nobody near (the successful gives from the chest side, 18835: the furnace waiters 2+ tiles off): put down here, as before
        var far = new List<AIGiveSpot.Other> { new AIGiveSpot.Other { Name = "Claude", X = -81.67f, Y = 30.28f, Reach = 1.4f } };
        var h = AIGiveSpot.Spot(-80.25f, 32.34f, -79.6f, 32.9f, far);
        Check(h.Act == AIGiveSpot.Act.Here && h.X == -80.25f, $"A2 nobody within reach: put down here, as before ({h.Act})");
        Check(AIGiveSpot.Spot(sx, sy, rx, ry, new List<AIGiveSpot.Other>()).Act == AIGiveSpot.Act.Here && AIGiveSpot.Spot(sx, sy, rx, ry, null).Act == AIGiveSpot.Act.Here, "A2 no other player: here");
        // the recipient crowded on every side: no point → Crowded (the skill waits MoveSeconds at most, then puts down as before)
        var ring = new List<AIGiveSpot.Other>();
        for (int k = 0; k < 4; k++) ring.Add(new AIGiveSpot.Other { Name = "M" + k, X = rx + 0.7f * (float)Math.Cos(k * Math.PI / 2), Y = ry + 0.7f * (float)Math.Sin(k * Math.PI / 2), Reach = 1.4f });
        var c = AIGiveSpot.Spot(sx, sy, rx, ry, ring);
        Check(c.Act == AIGiveSpot.Act.Crowded && c.X == sx && c.Y == sy, $"A2 others all around the recipient: no stand point → Crowded ({c.Act})");
        Check(AIGiveSpot.MoveSeconds > 0f && AIGiveSpot.MoveSeconds < AIGiveLimits.ApproachSeconds, "A2 the step aside is bounded well inside the 20 s approach limit");
        // the wiring (game files, read as text: no game here)
        string inv = BagTidyTests.Src("AIInventory.cs"), part = BagTidyTests.Src("AIInventory.GiveSpot.cs");
        int see = inv.IndexOf("return Finish(SkillStatus.Failed, \"수령자가 현재 보이지 않아 내려놓지 않음\");", StringComparison.Ordinal);
        int hook = inv.IndexOf("var aside = GiveSpotTick(world, player, targetPosition, now); if (aside.HasValue) return aside.Value;", StringComparison.Ordinal);
        int before = inv.IndexOf("_recipientBefore = AIInventory.MatchingCount(world, _move.recipient, _move.beforeFrom);", StringComparison.Ordinal);
        int drop = inv.IndexOf("Create.DropItem(player, _move.from, _move.count, _dropPosition, player)", StringComparison.Ordinal);
        Check(see > 0 && hook > see && before > hook && drop > before, "A2 wiring: DropTick asks GiveSpotTick after the approach and the in-view check, before the counts and the put-down");
        Check(part.Contains("ComponentType.ReadOnly<AutoPickUpItemCD>()") && part.Contains("_spot.Tick(now, self.x, self.z, recipientPosition.x, recipientPosition.z, others, (x, y) => StraightClear(tiles, blocked, doors, self, x, y), memo.Avoid(now), memo)")
            && part.Contains("e == player || e == _move.recipient") && part.Contains("if (!string.IsNullOrEmpty(st.Fact)) Facts.Add(st.Fact);") && part.Contains("if (st.Do == AIGiveSpot.Do.Drop) return null;"),
            "A2 wiring: every other auto-pickup entity's spot and reach (not the giver, not the recipient) → the Stepper with the way check and the member's failed spots; its fact is always written; Drop → put down");
        Check(part.Split(new[] { "new AITileReader(world)" }, StringSplitOptions.None).Length == 2 && part.IndexOf("new AITileReader(world)", StringComparison.Ordinal) > part.IndexOf("private BodyInput? GiveSpotTick(", StringComparison.Ordinal) && part.Contains("if (!tiles.Walkable(c) || blocked.Contains(c)) return false;") && part.Contains("AIObjects.BlockedInView(world, player, out _)") && part.Contains("AIDoorFacts.InWindowFactsLastByTile") && part.Contains("if (doors.TryGetValue(c, out var dv) && !dv.IsOpen) return false;"),
            "A2 wiring (code-review-8 중-2 · 재검수 신-하-1): the way to a stand point — every tile on the line walkable (AITileReader), no object in view (AIObjects.BlockedInView), no shut door");
        Check(inv.Contains("now - StartTime - GiveSpotSpent(now), 0f) != null) return Finish(SkillStatus.Failed, $\"수령자 1칸 안으로") && part.Contains("private float GiveSpotSpent(float now) => _spot.Spent(now);"),
            "하-1 wiring: the 20 s approach limit leaves out the seconds spent stepping aside beside the recipient");
        Check(inv.Contains("AIInventoryRules.ObservedOtherIntercept(_otherPickupReceipt, fr, otherGain, _move.count)")
            && inv.Contains("Finish(SkillStatus.Failed, AIGiveSpot.OtherTakenWords + \"(재전송 없음)\" + OtherTakenTail(world, now))")
            && inv.Contains("_otherTaker = pickup.targetEntity;") && part.Contains("가져간 쪽 {AITeammates.PlayerName(em, _otherTaker)}") && part.Contains("SpotMemo.Fail(_dropPosition.x, _dropPosition.z, now);"),
            "A3 wiring: the failure confirms third-party intercept via ObservedOtherIntercept, keeps the words the ① rules read (AIGiveSpot.OtherTakenWords), says who took it (the pickup's target entity, its name), and keeps its spot as failed for the retry");
        Check(part.Contains("string k = AIAgent.Cur?.Id; if (string.IsNullOrEmpty(k)) return new AIGiveSpot.Memo();") && !part.Contains("AIAgent.Cur?.Name") && inv.Contains("InventorySkill.ClearSpotMemo(); }"), "재검수 신-하-3 wiring: the failed spots by member Id (none without a member, no shared empty key); AIInventory.Reset (the character / world reset) clears them");
    }

    // ---- code-review-8 중-1 · 중-2 · 하-1: the step aside over time (AIGiveSpot.Stepper, the logic GiveSpotTick runs each tick)
    // a walk simulated: each tick the giver moves 4 tiles/s along the step's direction unless 'stuck'
    static (List<AIGiveSpot.Step> steps, float x, float y, float at) Walk(AIGiveSpot.Stepper s, float x, float y, float rx, float ry, List<AIGiveSpot.Other> others,
        Func<float, float, bool> ok, AIGiveSpot.Memo memo, bool stuck, float until = 6f)
    {
        var steps = new List<AIGiveSpot.Step>();
        for (float t = 0f; t <= until; t += 0.1f)
        {
            var st = s.Tick(t, x, y, rx, ry, others, ok, memo?.Avoid(t), memo); steps.Add(st);
            if (st.Do == AIGiveSpot.Do.Drop) return (steps, x, y, t);
            if (st.Do == AIGiveSpot.Do.Walk && !stuck) { x += st.DirX * 0.4f; y += st.DirY * 0.4f; }
        }
        return (steps, x, y, -1f);
    }
    public static void RunA2b()
    {
        float sx = -81.33f, sy = 31.33f, rx = -80.60f, ry = 31.90f;
        var claude = new AIGiveSpot.Other { Name = "Claude", X = -81.67f, Y = 30.28f, Reach = 1.4f };
        var others = new List<AIGiveSpot.Other> { claude };
        int Facts(List<AIGiveSpot.Step> l, string w) => l.Count(st => st.Fact != null && st.Fact.Contains(w));
        // 1. the live scene, the way clear: walks, puts down as soon as nobody else reaches the feet (not at a 0.2 distance to the point)
        var s = new AIGiveSpot.Stepper();
        var (steps, x, y, at) = Walk(s, sx, sy, rx, ry, others, null, new AIGiveSpot.Memo(), false);
        Check(at >= 0f && at < 1f && AIGiveSpot.Safe(x, y, others) && D(x, y, rx, ry) <= 1.0f && !steps.Last().TimedOut && Facts(steps, "로 비켜 섬") == 1 && Facts(steps, "비켜 선 자리") == 1,
            $"중-2 the live scene: stepped aside and put down at ({x:F2},{y:F2}) after {at:F1}s — out of Claude's reach + margin ({D(x, y, claude.X, claude.Y):F2}), within the give's tile ({D(x, y, rx, ry):F2}); one 'aside' fact, one 'put down' fact");
        Check(steps.Count(st => st.Do == AIGiveSpot.Do.Walk) < 4, $"중-2 the arrival is 'nobody else reaches': the put-down comes on the first safe tick ({steps.Count(st => st.Do == AIGiveSpot.Do.Walk)} walk ticks), no waiting at the point");
        // 2. the way to the nearest points blocked (a furnace / wall on that side: north of the recipient here): another point, still dropped
        Func<float, float, bool> southOnly = (px, py) => py <= ry;
        s = new AIGiveSpot.Stepper();
        var w = Walk(s, sx, sy, rx, ry, others, southOnly, new AIGiveSpot.Memo(), false);
        Check(s.HasTarget || w.at >= 0f, "중-2 (a target was picked)");
        Check(w.at >= 0f && !w.steps.Last().TimedOut && s.TY <= ry + 1e-4f && AIGiveSpot.Safe(w.x, w.y, others), $"중-2 a blocked way: only a point whose way is clear is picked ({s.TX:F2},{s.TY:F2}); put down there after {w.at:F1}s");
        var none = AIGiveSpot.Spot(sx, sy, rx, ry, others, (px, py) => false);
        Check(none.Act == AIGiveSpot.Act.Crowded, "중-2 every way blocked: no stand point (Crowded: wait, then the put-down as before)");
        // 3. stuck (the straight walk does not move): no put-down before MoveSeconds; then put down with the timeout fact once, the point kept failed
        var memo = new AIGiveSpot.Memo();
        s = new AIGiveSpot.Stepper();
        var stuck = Walk(s, sx, sy, rx, ry, others, null, memo, true);
        float tx = s.TX, ty = s.TY;
        Check(stuck.at > AIGiveSpot.MoveSeconds && stuck.at < AIGiveSpot.MoveSeconds + 0.2f && stuck.steps.Last().TimedOut && Facts(stuck.steps, "초 안에 비켜 서지 못해 그대로 내려놓음") == 1 && stuck.steps.Last().Fact.Contains("Claude("),
            $"중-1 stuck: the put-down at {stuck.at:F1}s (after {AIGiveSpot.MoveSeconds:F0}s), as before, and the timeout fact is written — once, naming who is near: {stuck.steps.Last().Fact}");
        Check(memo.Avoid(5f).Count == 1 && D(memo.Avoid(5f)[0].X, memo.Avoid(5f)[0].Y, tx, ty) < 1e-4f, "중-2 the point it could not reach is kept as failed (the member's memo)");
        // 4. the retry (a new give skill, the same member): not the failed point
        var s2 = new AIGiveSpot.Stepper();
        s2.Tick(10f, sx, sy, rx, ry, others, null, memo.Avoid(10f), memo);
        Check(s2.HasTarget && D(s2.TX, s2.TY, tx, ty) > AIGiveSpot.AvoidRadius, $"중-2 the retry picks another point ({s2.TX:F2},{s2.TY:F2}), not the failed one ({tx:F2},{ty:F2})");
        Check(memo.Avoid(10f + AIGiveSpot.MemoSeconds).Count == 0, "중-2 a failed spot is forgotten after MemoSeconds");
        // 5. crowded: waits (no walk), then the put-down at MoveSeconds with the fact
        var ring = new List<AIGiveSpot.Other>();
        for (int k = 0; k < 4; k++) ring.Add(new AIGiveSpot.Other { Name = "M" + k, X = rx + 0.7f * (float)Math.Cos(k * Math.PI / 2), Y = ry + 0.7f * (float)Math.Sin(k * Math.PI / 2), Reach = 1.4f });
        s = new AIGiveSpot.Stepper();
        var c = Walk(s, sx, sy, rx, ry, ring, null, null, false);
        Check(c.steps.Take(c.steps.Count - 1).All(st => st.Do == AIGiveSpot.Do.Wait) && c.at > AIGiveSpot.MoveSeconds && Facts(c.steps, "비켜 설 자리가 없어") == 1 && Facts(c.steps, "초 안에 비켜 서지 못해 그대로 내려놓음") == 1 && c.steps.Last().TimedOut,
            $"중-1 crowded: waits, then the put-down after {AIGiveSpot.MoveSeconds:F0}s with its fact ({c.at:F1}s)");
        // 6. nobody near: put down at once, no fact, nothing spent
        s = new AIGiveSpot.Stepper();
        var h = s.Tick(0f, -80.25f, 32.34f, -79.6f, 32.9f, others, null, null, null);
        Check(h.Do == AIGiveSpot.Do.Drop && h.Fact == null && s.Spent(1f) == 0f, "nobody within reach: put down at once, as before (no fact, no seconds spent)");
        // 하-1: the seconds spent stepping aside are not the approach's (the limit's clock leaves them out)
        s = new AIGiveSpot.Stepper();
        s.Tick(17.5f, sx, sy, rx, ry, others, null, null, null);
        float approach = 19.9f - s.Spent(19.9f);
        Check(Math.Abs(s.Spent(19.9f) - 2.4f) < 1e-3f && AIGiveLimits.Over(true, false, approach, 0f) == null && AIGiveLimits.Over(true, false, 20.5f, 0f) == "approach",
            $"하-1 an approach of 17.5 s then 2.4 s aside: the limit sees {approach:F1} s, not 19.9+ (no '20초 안에 닿지 못해' while beside the recipient)");
        // 재검수 신-중-1: the seconds left out are MoveSeconds at most — the approach limit fires again afterwards.
        // (a) the step aside timed out (stuck, then — say — the put-down did not happen and the skill still walks): 17.5 s + 3 s aside, at 23.6 s
        s = new AIGiveSpot.Stepper();
        var (stSteps, _, _, stAt) = Walk(s, sx, sy, rx, ry, others, null, null, true, 6f);   // stuck from t=0: timed out at ~3.1 s
        Check(stAt > AIGiveSpot.MoveSeconds && Math.Abs(s.Spent(stAt + 30f) - AIGiveSpot.MoveSeconds) < 1e-4f, $"신-중-1 after the step-aside timeout the seconds left out stay {AIGiveSpot.MoveSeconds:F0} (Spent at +30 s: {s.Spent(stAt + 30f):F1})");
        s = new AIGiveSpot.Stepper();
        s.Tick(17.5f, sx, sy, rx, ry, others, null, null, null);
        float t1 = 23.6f;
        Check(AIGiveLimits.Over(true, false, t1 - s.Spent(t1), 0f) == "approach", $"신-중-1 an approach of 17.5 s, a step aside, then still not put down at {t1} s: the limit sees {t1 - s.Spent(t1):F1} s and fires");
        // (b) the recipient walked off right after the step aside began (5 s): GiveSpotTick is no longer called (Navigate runs first); the approach runs again
        s = new AIGiveSpot.Stepper();
        s.Tick(5f, sx, sy, rx, ry, others, null, null, null);
        float early = 22f, late = 23.5f;
        Check(AIGiveLimits.Over(true, false, early - s.Spent(early), 0f) == null && AIGiveLimits.Over(true, false, late - s.Spent(late), 0f) == "approach",
            $"신-중-1 the recipient walked off after a step aside at 5 s: no limit at {early} s ({early - s.Spent(early):F1} s seen), the limit at {late} s ({late - s.Spent(late):F1} s seen) — before the cap the seen time stuck at {5f - 0f:F1} s and the give never failed");
    }
}
