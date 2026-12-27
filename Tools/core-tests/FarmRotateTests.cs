using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using Random = System.Random;

// farmflow C3-0 (2026-11-15, work/2026-11/2026-11-14-밭일구기멈춤/farmrange-design-34.md 1절 / 2절 / 6.2, farmflow-c1-review.md
// T3): the fake game's equipment rules and the input sender's model, before the rotate goes into the mod.
// - FF33: the rules on the fake server (FakeFarmGame.ServerStep), each by the decompile's numbers: ChangeSize and the tile
//   size (254, x 1, a whole turn), the cooldown drops a rotate (N1), a state that takes no interaction drops it (N2), the
//   hand of the same tick turns (N3), a press on the rotate's tick works with the new size, the first size on equipping.
// - FF34: InputSenderModel — a bit asked once reaches exactly one server tick at 144 / 60 / 20 fps and uneven frames, on
//   route A with delays up to its lead and on route B; a late entry loses it; without the two ticks ahead (or with the bit
//   copied into them) a frame over three ticks repeats it.
// farmflow C3 (2026-11-15, farmrange-design-34.md 2절 / 7절 C3; farmflow-c3-impl.md): the rotate press in the mod — the
// mod's Core (AIToolSize, AIRotateGate, PressQueue, AIFarmFlow) on the fake game's rules and the sender's model.
// - FF35 AIToolSize (Size, Next = ChangeSize, RotationsTo, Check, the Turner); FF36 the body's gate (CanRotate, one tick,
//   the drop, the shield); FF9 a rotate in the cooldown -> lost -> sent again, one turn; FF10 none on the hand's frame;
//   FF11 the seeds in the hand -> never sent, dropped at 2.5 s; FF37 without a rotate the input path is the base's text;
//   FF38 the flow's size stage (review S2) and Out's Rotate.
public static class FarmRotateTests
{
    public static void Run()
    {
        FF33(); FF34();
        FF35(); FF36(); FF9(); FF10(); FF11(); FF37(); FF38();
        FF41();   // farmflow C4-0: the fake's cooldown per type, the slot reset on a changed hand (review R4)
    }

    // FF41 (farmflow C4-0, farmflow-c3-review.md R4): the fake game's equipment as the game has it — (a) a swing's cooldown
    // (MeleeWeaponSlot's timer) does not drop a rotate of the hoe held on the next tick, the hoe's own cooldown does;
    // (b) a changed hand resets the slot's state, "changed" by the item's value: the hoe worn by its press is another value
    // on the same slot (a reset on the next tick), an unchanged hand none
    static void FF41()
    {
        var g = new FakeFarmGame { Act = "hoe", ToolMax = 2, Body = new float2(0f, 1f) };
        g.Crop(new int2(0, 0), true, hp: 3);
        g.ServerStep(1, new FakeFarmGame.Input { slot = 1 });                                       // the sword in hand
        g.ServerStep(2, new FakeFarmGame.Input { slot = 1, primary = true, tile = new int2(0, 0) });   // a swing: the melee cooldown 0.35 s
        bool swung = g.OnCooldown(FakeFarmGame.SlotType.Melee, 3 / g.TickRate) && !g.OnCooldown(FakeFarmGame.SlotType.Hoe, 3 / g.TickRate);
        g.ServerStep(3, new FakeFarmGame.Input { slot = 0 });                                       // the hoe in hand (254 -> 1)
        g.ServerStep(4, new FakeFarmGame.Input { slot = 0, rot = true });                           // within the swing's cooldown
        bool a1 = swung && g.Turned.Count == 1 && g.RotDropped.Count == 0;
        int resetsBefore = g.SlotResets.Count;
        g.ServerStep(40, new FakeFarmGame.Input { slot = 0, secondary = true, point = new float2(2f, 2f) });   // a hoe press (ground): the hoe's cooldown, worn
        bool pressed = g.GameEvents.Exists(e => e.Contains(" hoe ")) && g.RunTool.Wear == 1;
        g.ServerStep(41, new FakeFarmGame.Input { slot = 0, rot = true });                          // the hoe's own cooldown drops it
        bool a2 = pressed && g.Turned.Count == 1 && g.RotDropped.Exists(d => d == "41 cooldown");
        g.ServerStep(70, new FakeFarmGame.Input { slot = 0 });
        bool b = g.SlotResets.Contains(1) && g.SlotResets.Contains(3) && !g.SlotResets.Contains(2) && !g.SlotResets.Contains(4)
            && g.SlotResets.Contains(41) && !g.SlotResets.Contains(70) && resetsBefore == 2 && g.EquipTicks.Count == 2;
        Program.Check(a1 && a2 && b, $"FF41. R4: a swing's cooldown leaves the hoe's rotate (turned {g.Turned.Count}, dropped [{string.Join(", ", g.RotDropped)}]) {a1}, the hoe's own drops it {a2}; slot resets on a changed hand by value (ticks {string.Join(",", g.SlotResets)}: the worn hoe on the same slot too) {b}");
    }

    // ---- farmflow C3 ----

    // ToolSizeSkill.Tick (the test command /ai farm size) on the fake: the hand held (nohold: kept), a use press first
    // (press), then the Turner's steps on the body's reads; null = ended (End, Why)
    sealed class SizeDriver
    {
        readonly FakeFarmGame g; readonly FakeFarmGame.Item tool; readonly int slot; readonly string mode;
        public readonly AIToolSize.Turner Turn;
        int phase, asked; float phaseAt = -1f;
        public AIToolSize.Turner.Kind End = AIToolSize.Turner.Kind.Wait; public string Why = ""; public float EndAt = -1f;
        static readonly float2 Point = new float2(0f, -1f);
        public SizeDriver(FakeFarmGame g, int slot, int k, string mode = "")
        {
            this.g = g; this.slot = slot; this.mode = mode; tool = g.ItemAt(slot);
            Turn = new AIToolSize.Turner(k, tool.SizeX); phase = mode == "press" ? 0 : 2;
        }
        public FakeFarmGame.BodyIn? Step(float now)
        {
            int hold = mode == "nohold" ? -1 : slot;
            if (phaseAt < 0f) phaseAt = now;
            if (phase == 0) { if (now - phaseAt < 0.3f) return new FakeFarmGame.BodyIn { slot = hold, point = Point }; phase = 1; phaseAt = now; }
            if (phase == 1) { if (now - phaseAt < AIFarmFlow.Press) return new FakeFarmGame.BodyIn { slot = hold, point = Point, secondary = true }; phase = 2; }
            var item = g.ItemAt(slot);
            var st = Turn.Next(g.SizeObs(item.Id == tool.Id ? item : null, asked, now, -1f));
            if (!string.IsNullOrEmpty(st.Log)) g.Log.Add(st.Log);
            if (st.Drop) { string dl = g.Gate.Drop("크기가 이미 맞음", now); if (dl != null) g.Log.Add(dl); }
            if (st.Kind == AIToolSize.Turner.Kind.Ask) { asked = st.Id; return new FakeFarmGame.BodyIn { slot = hold, rotatePress = st.Id, rotateTool = tool.Id }; }
            if (st.Kind == AIToolSize.Turner.Kind.Reached || st.Kind == AIToolSize.Turner.Kind.Failed) { End = st.Kind; Why = st.Why ?? ""; EndAt = now; return null; }
            return new FakeFarmGame.BodyIn { slot = hold };
        }
    }
    static FakeFarmGame.Item Seeds() => new FakeFarmGame.Item { Id = 3001, Name = "CarrotSeed", Type = FakeFarmGame.SlotType.PlaceObject };
    static bool Has(List<string> l, string part) => l.Exists(s => s.Contains(part));

    // FF35: Core AIToolSize — Size (moved), Next = the game's ChangeSize (the fake's copy of the decompile), RotationsTo
    // reaches k, Check's four answers (and a wrapped tick), the Turner's steps
    static void FF35()
    {
        bool next = true, rots = true;
        for (int x = 1; x <= 5; x++)
            foreach (int v in new[] { 0, 1, 2, 3, 4, 6, 254 })
            {
                if (v < 254) next &= AIToolSize.Next(v, x) == FakeFarmGame.ChangeSize(v, x);
                else next &= x == 1 ? AIToolSize.Next(v, x) == v : AIToolSize.Next(v, x) == FakeFarmGame.ChangeSize(v, x);
                for (int k = 1; k <= x; k++)
                {
                    int n = AIToolSize.RotationsTo(v, k, x), w = v;
                    for (int i = 0; i < n; i++) w = AIToolSize.Next(w, x);
                    rots &= n >= 0 && n < x && AIToolSize.Size(x, true, w) == k && FakeFarmGame.TileSize(w, x) == k;
                }
            }
        bool check = AIToolSize.Check(1, 0, 100, 101, 2) == AIToolSize.Turn.Applied && AIToolSize.Check(1, 1, 100, 100, 2) == AIToolSize.Turn.Pending
            && AIToolSize.Check(1, 1, 100, 101, 2) == AIToolSize.Turn.Lost && AIToolSize.Check(0, 2, 100, 101, 3) == AIToolSize.Turn.Odd
            && AIToolSize.Check(254, 0, 100, 101, 3) == AIToolSize.Turn.Applied && AIToolSize.Check(1, 1, uint.MaxValue - 1, 1, 2) == AIToolSize.Turn.Lost
            && AIToolSize.Check(0, 0, 100, 101, 1) == AIToolSize.Turn.Lost
            // not past the bit's tick: whatever the buffer shows is no answer yet (an earlier turn, the first size on holding)
            && AIToolSize.Check(1, 0, 100, 100, 2) == AIToolSize.Turn.Pending && AIToolSize.Check(254, 1, 100, 99, 2) == AIToolSize.Turn.Pending;
        // a turn asked while the gate waits: the buffer before it is the last one read before the bit goes (the 254 a tool
        // never held has gets its first size meanwhile); that size already the target: Reached, the asked turn dropped
        var wt = new AIToolSize.Turner(1, 2);
        AIToolSize.Turner.Step W(float now, int v, bool sent = false, uint sentTick = 0, uint tick = 0) =>
            wt.Next(new AIToolSize.Turner.Obs { now = now, read = true, var = v, resizable = true, tickRead = true, serverTick = tick, nextId = 1, sent = sent, sentTick = sentTick });
        var w1 = W(1f, 254); var w2 = W(1.1f, 1); var w3 = W(1.12f, 0, true, 50, 51);
        var xt = new AIToolSize.Turner(1, 2);
        var x1 = xt.Next(new AIToolSize.Turner.Obs { now = 1f, read = true, var = 254, resizable = true, nextId = 1 });
        var x2 = xt.Next(new AIToolSize.Turner.Obs { now = 1.1f, read = true, var = 0, resizable = true, nextId = 1 });   // StartOnSmallestSize: 1x1 on holding
        check &= w1.Kind == AIToolSize.Turner.Kind.Ask && w2.Kind == AIToolSize.Turner.Kind.Ask && w3.Kind == AIToolSize.Turner.Kind.Reached && w3.Log.Contains("var 1 -> 0") && wt.Odd == 0
            && x1.Kind == AIToolSize.Turner.Kind.Ask && x2.Kind == AIToolSize.Turner.Kind.Reached && x2.Drop;
        // the Turner: 2x2 hoe at var 1 to size 1
        var t = new AIToolSize.Turner(1, 2);
        AIToolSize.Turner.Obs O(float now, int v, bool sent = false, uint sentTick = 0, uint tick = 0, string dropped = "", int nextId = 5, float press = -1f)
            => new AIToolSize.Turner.Obs { now = now, read = true, var = v, resizable = true, tickRead = true, serverTick = tick, nextId = nextId, sent = sent, sentTick = sentTick, dropped = dropped, lastPressAt = press };
        var s1 = t.Next(O(1f, 1)); var s2 = t.Next(O(1.02f, 1)); var s3 = t.Next(O(1.04f, 1, true, 100, 99)); var s4 = t.Next(O(1.06f, 0, true, 100, 101));
        bool applied = s1.Kind == AIToolSize.Turner.Kind.Ask && s1.Id == 5 && s2.Kind == AIToolSize.Turner.Kind.Ask && s2.Id == 5 && s3.Kind == AIToolSize.Turner.Kind.Wait
            && s4.Kind == AIToolSize.Turner.Kind.Reached && s4.Log == "FARM TOOL: size 2 → 1 after 1 ticks (rotate #5 on server tick 100, var 1 -> 0)" && t.Applied == 1 && t.Asked == 1;
        // lost: the next one only after CooldownGuard; a pending one not seen in 0.5 s is lost
        var l = new AIToolSize.Turner(1, 2);
        l.Next(O(1f, 1)); var l2 = l.Next(O(1.02f, 1, true, 100, 101)); var l3 = l.Next(O(1.03f, 1, nextId: 6)); var l4 = l.Next(O(1.02f + AIToolSize.CooldownGuard + 0.01f, 1, nextId: 6));
        var l5 = l.Next(O(1.6f, 1, true, 200, 150, nextId: 7)); var l6 = l.Next(O(1.6f + AIToolSize.PendingMax + 0.01f, 1, true, 200, 150, nextId: 7));
        bool lost = l2.Kind == AIToolSize.Turner.Kind.Wait && l2.Log.StartsWith("FARM TOOL: rotate #5 lost (server tick 101, sent on 100", StringComparison.Ordinal) && l3.Kind == AIToolSize.Turner.Kind.Wait
            && l4.Kind == AIToolSize.Turner.Kind.Ask && l4.Id == 6 && l5.Kind == AIToolSize.Turner.Kind.Wait && l6.Kind == AIToolSize.Turner.Kind.Wait && l.Lost == 2;
        // the cap: lost LostMax + 1 times -> failed (size not reached); dropped unsent -> failed; the asker's last press holds it
        var c = new AIToolSize.Turner(1, 2); AIToolSize.Turner.Step cs = default; float now = 0f; int id = 1;
        for (int i = 0; i < 12 && cs.Kind != AIToolSize.Turner.Kind.Failed; i++)
        {
            now += 1f; cs = c.Next(O(now, 1, nextId: id));
            if (cs.Kind == AIToolSize.Turner.Kind.Ask) { cs = c.Next(O(now + 0.01f, 1, true, (uint)(10 * i), (uint)(10 * i + 1), nextId: id + 1)); id++; }
        }
        var d = new AIToolSize.Turner(1, 2); d.Next(O(1f, 1)); var d2 = d.Next(O(3.6f, 1, dropped: "회전 #5을 보내지 못하고 버림(x)"));
        var p = new AIToolSize.Turner(1, 2); var p1 = p.Next(O(1f, 1, press: 0.8f)); var p2 = p.Next(O(1.26f, 1, press: 0.8f));
        var o = new AIToolSize.Turner(1, 3); o.Next(O(1f, 1)); var o2 = o.Next(O(1.05f, 0, true, 100, 101));   // 3x3 hoe at var 1 (2x2): one turn is 2, it reads 0
        bool ends = cs.Kind == AIToolSize.Turner.Kind.Failed && c.Lost == AIToolSize.LostMax + 1 && cs.Log.Contains("FARM TOOL: size not reached 2 → 1")
            && d2.Kind == AIToolSize.Turner.Kind.Failed && d2.Log.Contains("dropped unsent by the body") && p1.Kind == AIToolSize.Turner.Kind.Wait && p2.Kind == AIToolSize.Turner.Kind.Ask
            && o2.Kind == AIToolSize.Turner.Kind.Reached && o.Odd == 1 && o2.Log.StartsWith("FARM TOOL: size odd after rotate #5: var 1 -> 0 (one turn is 2)", StringComparison.Ordinal)
            && new AIToolSize.Turner(1, 1).Next(O(1f, 0)).Kind == AIToolSize.Turner.Kind.Reached && new AIToolSize.Turner(2, 1).Next(O(1f, 0)).Kind == AIToolSize.Turner.Kind.Failed;
        Program.Check(next && rots && check && applied && lost && ends, $"FF35. AIToolSize: Next = the game's ChangeSize {next}, RotationsTo reaches k {rots}, Check Applied / Pending / Lost / Odd / wrap {check}; Turner applied {applied}, lost and pending limit {lost}, cap / drop / last press / odd {ends}");
    }

    // FF36: the body's gate — CanRotate's five rules; AIRotateGate = PressQueue's rules (one id in flight, one tick, sent
    // tick kept, a drop only before it goes, the 2.5 s limit) and its shield (no use press while out, no hand change while
    // its tick is sent)
    static void FF36()
    {
        bool can = AIToolSize.CanRotate(1001, 3, 3, -1, 1001, true, true) == null && AIToolSize.CanRotate(1001, 3, 3, 3, 1001, true, true) == null
            && AIToolSize.CanRotate(1001, 3, 3, 0, 1001, true, true).StartsWith("the hand changes", StringComparison.Ordinal)
            && AIToolSize.CanRotate(1001, 0, 3, -1, 1001, true, true).StartsWith("the server holds slot 0", StringComparison.Ordinal)
            && AIToolSize.CanRotate(3001, 3, 3, -1, 1001, true, true) == "the server holds 3001, not the tool 1001"
            && AIToolSize.CanRotate(1001, 3, 3, -1, 1001, false, true) != null && AIToolSize.CanRotate(1001, 3, 3, -1, 1001, true, false) != null;
        var g = new AIRotateGate();
        g.Ask(1, 1001, 0f); g.Ask(2, 1001, 0.1f);
        bool b0 = g.Bit(10, out _);   // the gate not open yet
        g.Gate(null);
        bool b1 = g.Bit(10, out bool f1), b2 = g.Bit(10, out bool f2), b3 = g.Bit(11, out _);
        bool sent = g.Sent(1, out uint st);
        string dropSending = null; g.Ask(2, 1001, 0.2f);
        bool p = true, s = true; int slot = 5; g.Shield(ref p, ref s, ref slot, 3);
        bool shieldWait = !p && !s && slot == 5;   // waiting: the hand may change (the gate then waits a frame)
        g.Gate(null); g.Bit(20, out _); p = true; s = true; slot = 5; g.Shield(ref p, ref s, ref slot, 3);
        bool shieldSend = !p && !s && slot == -1; dropSending = g.Drop("x", 0.3f);
        g.Bit(21, out _); p = true; s = true; slot = 5; g.Shield(ref p, ref s, ref slot, 3);
        bool shieldOff = p && s && slot == 5 && !g.Flying;
        g.Ask(3, 1001, 1f); string early = g.CheckWait(3.4f), limit = g.CheckWait(3.6f);
        bool gate = !b0 && b1 && f1 && b2 && !f2 && !b3 && sent && st == 10 && g.q.asked == 3 && shieldWait && shieldSend && dropSending == null && shieldOff
            && early == null && limit != null && limit.StartsWith("BODY: rotate press #3 dropped unsent: 2.5초 동안 게임이 돌릴 상태가 아님", StringComparison.Ordinal)
            && g.DroppedWhy(3).StartsWith("회전 #3을 보내지 못하고 버림", StringComparison.Ordinal) && g.Drop("again", 4f) == null;
        Program.Check(can && gate, $"FF36. the body's rotate gate: CanRotate's rules {can}; one id in flight, one tick, its sent tick, drop only unsent, the 2.5 s limit, the shield {gate} ({limit})");
    }

    // FF9 (the design's C3 row): a rotate right after a press — the hoe's cooldown drops it (N1) -> Lost, sent again after
    // the guard -> Applied; one turn only (at 20 / 60 / 144 fps, route A delays 0-2, route B)
    static void FF9()
    {
        bool ok = true; string info = "";
        foreach (float fps in new[] { 20f, 60f, 144f })
            foreach (int d in new[] { 0, 1, 2, -1 })
            {
                var g = new FakeFarmGame { Act = "hoe", ToolMax = 2, Body = new float2(0f, 0f), Sender = d < 0 ? new InputSenderModel { RouteB = true } : new InputSenderModel { Lead = 2, Delay = d } };
                var drv = new SizeDriver(g, 0, 1, "press");
                g.RunBody(drv.Step, fps, 4f);
                bool r = drv.End == AIToolSize.Turner.Kind.Reached && g.Turned.Count == 1 && g.Turned[0].EndsWith("Hoe var 1 -> 0", StringComparison.Ordinal)
                    && g.RotDropped.Exists(x => x.EndsWith("cooldown", StringComparison.Ordinal)) && drv.Turn.Lost == 1 && drv.Turn.Applied == 1 && g.RotSent.Count == 2
                    && Has(g.Log, "FARM TOOL: rotate #1 lost") && Has(g.Log, "FARM TOOL: size 2 → 1 after") && Has(g.GameEvents, "hoe ") && g.K == 1;
                ok &= r;
                if (!r || fps == 60f && d == 0) info += $" {fps}fps {(d < 0 ? "B" : "delay " + d)}: {drv.End} turns {g.Turned.Count} lost {drv.Turn.Lost} sent {g.RotSent.Count} at {drv.EndAt:0.00}s;";
            }
        // every entry late (route A delay 3 > lead 2): each rotate is lost, never one turn too many; the asker gives up
        var late = new FakeFarmGame { Act = "hoe", ToolMax = 2, Sender = new InputSenderModel { Lead = 2, Delay = 3 } };
        var ld = new SizeDriver(late, 0, 1);
        late.RunBody(ld.Step, 60f, 6f);
        bool lateOk = ld.End == AIToolSize.Turner.Kind.Failed && late.Turned.Count == 0 && ld.Turn.Lost == AIToolSize.LostMax + 1 && Has(late.Log, "FARM TOOL: size not reached");
        Program.Check(ok && lateOk, $"FF9. a rotate in the cooldown: dropped by the game, Lost, sent again after {AIToolSize.CooldownGuard}s, Applied; one turn at 20/60/144 fps, route A delay 0-2, route B —{info} every entry late: {ld.End} after {ld.Turn.Lost} lost, {late.Turned.Count} turns");
    }

    // FF10 (the design's C3 row): no rotate on the frame that changes the hand. (a) the hoe in slot 3, seeds in the hand:
    // the asker holds slot 3 and asks on the same frame — sent only once the server holds the hoe, the hoe turns once, the
    // seeds not. (b) the harm the rule keeps off: the rotate for the hoe asked on the frame the hand goes to the seeds —
    // never sent (dropped at 2.5 s); without the rule the seeds' rotation turns (the gate saw last tick's hand)
    static void FF10()
    {
        bool ok = true; string info = "";
        foreach (float fps in new[] { 20f, 60f, 144f })
        {
            var g = new FakeFarmGame { Act = "hoe", ToolMax = 2, ToolSlot = 3, Sender = new InputSenderModel { Lead = 2 } };
            g.Hotbar[0] = Seeds();
            var drv = new SizeDriver(g, 3, 1);
            float firstAt = -1f;
            // the seeds held first (0.3 s), then the asker: its first frame holds slot 3 and asks the rotate
            g.RunBody(now => { if (now < 0.3f) return new FakeFarmGame.BodyIn { slot = 0 }; if (firstAt < 0f) firstAt = now; return drv.Step(now); }, fps, 3f);
            int equip3 = g.EquipTicks.Count >= 2 ? g.EquipTicks[g.EquipTicks.Count - 1] : -1;   // -1 -> 0 (the seeds), 0 -> 3 (the hoe)
            bool a = drv.End == AIToolSize.Turner.Kind.Reached && g.Turned.Count == 1 && g.RotationVar == 0 && g.RotSent.Count == 1 && g.RotSent[0].at > firstAt
                && g.RotSent[0].frameSlot == 3 && g.ServerHeldSlot == 3 && equip3 >= 0 && g.RotSent[0].tick > equip3 && g.VarOf(FakeFarmGame.SlotType.Hoe) == 0;
            ok &= a; if (!a || fps == 60f) info += $" (a) {fps}fps {drv.End} turned [{string.Join(",", g.Turned)}] rotation {g.RotationVar} sent {g.RotSent.Count} held {g.ServerHeldSlot} var {g.VarOf(FakeFarmGame.SlotType.Hoe)}: sent at {(g.RotSent.Count > 0 ? g.RotSent[0].at : -1):0.000}s (asked {firstAt:0.000}s) tick {(g.RotSent.Count > 0 ? g.RotSent[0].tick : -1)} > equip {equip3};";
        }
        FakeFarmGame Harm(bool noRule)
        {
            var g = new FakeFarmGame { Act = "hoe", ToolMax = 2, ToolSlot = 3, Sender = new InputSenderModel { Lead = 2 }, GateNoHandRule = noRule };
            g.Hotbar[0] = Seeds();
            g.RunBody(now => now < 0.5f ? new FakeFarmGame.BodyIn { slot = 3 }
                : now < 0.5f + 1f / 60f + 1e-4f ? new FakeFarmGame.BodyIn { slot = 0, rotatePress = 1, rotateTool = 1001 } : new FakeFarmGame.BodyIn { slot = -1 }, 60f, 3.5f);
            return g;
        }
        var kept = Harm(false); var bad = Harm(true);
        bool b = kept.RotSent.Count == 0 && kept.RotationVar == 0 && kept.VarOf(FakeFarmGame.SlotType.Hoe) == 1 && Has(kept.Log, "BODY: rotate press #1 dropped unsent")
            && bad.RotSent.Count == 1 && bad.RotationVar == 1 && bad.VarOf(FakeFarmGame.SlotType.Hoe) == 1;
        Program.Check(ok && b, $"FF10. no rotate on the hand's frame:{info} (b) asked on the frame the hand goes to the seeds: not sent, dropped (seeds rotation {kept.RotationVar}); without the rule the seeds turned ({bad.RotationVar})");
    }

    // FF11 (the design's C3 row): asked with the seeds in the hand (nohold: the hand kept) — the body never sends it (the
    // server holds the seeds), drops it after 2.5 s, the asker fails with that; nothing turned
    static void FF11()
    {
        var g = new FakeFarmGame { Act = "hoe", ToolMax = 2, ToolSlot = 3, Sender = new InputSenderModel { Lead = 2 } };
        g.Hotbar[0] = Seeds();
        var drv = new SizeDriver(g, 3, 1, "nohold");
        g.RunBody(drv.Step, 60f, 5f);
        string drop = g.Log.Find(x => x.StartsWith("BODY: rotate press #1 dropped unsent", StringComparison.Ordinal)) ?? "";
        bool ok = drv.End == AIToolSize.Turner.Kind.Failed && drv.EndAt > PressQueue.WaitMax && drv.EndAt < PressQueue.WaitMax + 0.2f && g.RotSent.Count == 0 && g.Turned.Count == 0
            && g.RotDropped.Count == 0 && g.RotationVar == 0 && g.ServerHeldSlot == 0 && drop.Contains("the server holds 3001, not the tool 1001") && drv.Why.Contains("dropped unsent by the body");
        Program.Check(ok, $"FF11. the seeds in the hand: not sent, dropped after {drv.EndAt:0.00}s ('{drop}'), the asker {drv.End}; nothing turned");
    }

    // FF37: without a rotate the input is the base's — the input path's text (route A, route B, AIBody.Emit, DropPress)
    // without the rotate's lines is the base's (f1e55448; Emit's first read of the worn preset goes through AIInventory.Slots.cs, no input asks for another preset)
    // byte for byte (as code lines); the rotate's lines where the design
    // puts them (the bit after ciOff's copy, route B's on i == 0, DropRotate with the five drops); an idle gate changes no
    // input and sets no bit
    static void FF37()
    {
        var p = InputPath();
        bool same = Hash(NoRotate(p.a)) == "6d6716b71b035811" && Hash(NoRotate(p.b)) == "182c2fbcfec6bbf5" && Hash(NoRotate(NoRail(p.emit))) == "6cbe0026ac162ba2" && Hash(NoRotate(p.drop)) == "1482df6e9021809e";
        string body = Src("AIBody.cs");
        int copy = p.a.IndexOf("var ciOff = ci;", StringComparison.Ordinal), bit = p.a.IndexOf("if (rot) ci.SetButtonState(CommandInputButtonStateNames.Rotate_Pressed, true);", StringComparison.Ordinal);
        int drops = 0; for (int i = body.IndexOf("DropPress(", StringComparison.Ordinal); i >= 0; i = body.IndexOf("DropPress(", i + 1, StringComparison.Ordinal)) drops++;
        bool placed = copy > 0 && bit > copy && p.a.Contains("bool rot = AIBody.RotateBitFor(nt.ServerTick.TickIndexForValidTick);") && p.a.Contains("if (press || nudgeAhead || rot)")
            && p.b.Contains("if (rotB && i == 0) ciB.SetButtonState(CommandInputButtonStateNames.Rotate_Pressed, true);") && p.drop.Contains("DropRotate(why, now);")
            && drops == 6 && p.emit.Contains("S.rot.Shield(ref bi.primary, ref bi.secondary, ref bi.slot, _slot);");
        var g = new AIRotateGate(); var r = new Random(37); bool idle = true;
        for (int i = 0; i < 2000; i++)
        {
            bool pr = r.Next(2) == 0, se = r.Next(2) == 0; int sl = r.Next(12) - 1; bool p0 = pr, s0 = se; int sl0 = sl;
            g.Shield(ref pr, ref se, ref sl, r.Next(10));
            idle &= pr == p0 && se == s0 && sl == sl0 && !g.Bit((uint)i, out _) && g.Drop("x", i) == null && g.CheckWait(i) == null;
        }
        Program.Check(same && placed && idle, $"FF37. no rotate asked = the base's input: route A / route B / Emit / DropPress without the rotate's lines are the base's text {same}; the rotate's lines in place (the bit after ciOff, B on i == 0, DropRotate in DropPress, 5 callers) {placed}; an idle gate changes nothing {idle}");
    }

    // FF38 (review S2): the flow's size stage — a run whose game side wants size 1 of a 2x2 hoe turns it first (Rotate
    // acts through Out, the body's gate, the sender), holds the aim 0.25 s after the turn and presses 1x1; without it the
    // press is 2x2. Out's Rotate is the hand, the face and the press id (id 0 fails); FarmSkill answers Ready (C3: no turn)
    static void FF38()
    {
        FakeFarmGame Run(int want)
        {
            var g = new FakeFarmGame { Act = "hoe", ToolMax = 2, Body = new float2(1f, 0f), Sender = new InputSenderModel { Lead = 2 }, WantK = want };
            g.Tiles.Add(new int2(0, 0)); g.Run(new FlowView(1), 60f, 10f); return g;
        }
        var s = Run(1); var n = Run(0);
        int dug(FakeFarmGame g) { int c = 0; for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) if (g.At(new int2(x, y)).Top == FakeFarmGame.Top.Dug) c++; return c; }
        bool flow = s.Turned.Count == 1 && Has(s.GameEvents, "hoe (0,0) k1 Hoe") && dug(s) == 1 && s.PressTimes.Count == 1 && s.RotSent.Count == 1 && s.PressTimes[0] >= s.RotSent[0].at + AIFarmFlow.AimHold
            && Has(s.Trace, "Size Ask") && Has(s.Trace, "Rotate#1") && s.HeldTimes.TrueForAll(h => h > s.RotSent[0].at)
            && n.Turned.Count == 0 && Has(n.GameEvents, "hoe (0,0) k2 Hoe") && dug(n) == 4;
        var me = new float2(1f, 0f); var t = new int2(0, 0);
        var o = AIFarmFlow.Out(FarmAct.Rotate(4, 1001), 3, me, t, false, 0, null);
        var z = AIFarmFlow.Out(FarmAct.Rotate(0, 1001), 3, me, t, false, 0, null);
        bool outOk = !o.Finish && o.Input.slot == 3 && o.Input.rotatePress == 4 && o.Input.rotateTool == 1001 && o.Input.face.Equals(new float2(-1f, 0f)) && !o.Input.secondary && !o.Input.primary
            && !o.Input.aim && z.Finish && !z.Done && z.Unknown;
        string src = Src("AIFarm.Skills.cs"), fl = Src("Core/AIFarmFlow.cs");
        // farmflow C4: FarmSkill's size stage is AIFarmSizer now (FF43 pins it); the act's rotate still goes into BodyInput
        bool wire = src.Contains("FarmSize IFarmGame.Size(float now, out int rotateId, out int tool)") && src.Contains("if (st.Size == FarmSize.Turn) { rotateId = st.RotateId; tool = (int)id; }")
            && src.Contains("rotatePress = o.Input.rotatePress, rotateTool = o.Input.rotateTool };")
            && fl.Contains("if (slot != Slot) { Slot = slot; TileAt = now; return FarmAct.Select(); }   // select first\n        // farmflow C3")
            && fl.Contains("var size = g.Size(now, out int rotateId, out int rotateTool);");
        if (!flow) Console.WriteLine($"  FF38 debug: turned [{string.Join(",", s.Turned)}] events [{string.Join(" | ", s.GameEvents)}] dug {dug(s)} presses {s.PressTimes.Count} sent {s.RotSent.Count} n events [{string.Join(" | ", n.GameEvents)}] dug {dug(n)} log [{string.Join(" | ", s.Log)}] trace tail [{string.Join(" | ", s.Trace.GetRange(Math.Max(0, s.Trace.Count - 12), Math.Min(12, s.Trace.Count)))}]");
        Program.Check(flow && outOk && wire, $"FF38. the flow's size stage: wanted 1x1 -> one turn, the press {AIFarmFlow.AimHold}s after it digs 1 tile (without: 2x2, {dug(n)} tiles) {flow}; Out(Rotate) {outOk}; FarmSkill's Size gives the turn to the body {wire}");
    }

    static FakeFarmGame.Input In(int slot, bool rot = false, bool secondary = false, float2 point = default) =>
        new FakeFarmGame.Input { slot = slot, rot = rot, secondary = secondary, point = point };

    // FF33: the fake server's equipment rules
    static void FF33()
    {
        // ChangeSize 161-168 / GetTileSizeFromVariation 176-178 written out: x 3 turns 0 -> 1 -> 2 -> 0, 254 turns to 0 (N5:
        // 1x1), a var past x - 1 is clamped first, x 1 never turns; a whole turn of x presses comes back and visits each size once
        bool table = FakeFarmGame.ChangeSize(0, 3) == 1 && FakeFarmGame.ChangeSize(1, 3) == 2 && FakeFarmGame.ChangeSize(2, 3) == 0
            && FakeFarmGame.ChangeSize(254, 3) == 0 && FakeFarmGame.TileSize(254, 3) == 3 && FakeFarmGame.ChangeSize(7, 3) == 0
            && FakeFarmGame.ChangeSize(0, 1) == 0 && FakeFarmGame.ChangeSize(254, 1) == 254 && FakeFarmGame.TileSize(254, 1) == 1;
        for (int x = 2; x <= 5; x++)
        {
            int v = 0; var seen = new HashSet<int>();
            for (int i = 0; i < x; i++) { seen.Add(FakeFarmGame.TileSize(v, x)); v = FakeFarmGame.ChangeSize(v, x); }
            table &= v == 0 && seen.Count == x;
        }
        // N1 / N2: a CopperHoe (x 2) in slot 0; equipping it sets the 254 buffer to x - 1 (2x2); a press at tick 10 starts the
        // 0.4 s cooldown (24 ticks): the rotate at 20 is dropped, the one at 40 turns; a state without interaction at 50
        // drops it, at 51 it turns
        var g = new FakeFarmGame { Act = "hoe", ToolMax = 2, Body = new float2(0f, 0f) };
        g.ServerStep(1, In(0));
        bool equip = g.VarOf(FakeFarmGame.SlotType.Hoe) == 1 && g.K == 2;
        g.ServerStep(10, In(0, secondary: true, point: new float2(0f, 0f)));
        g.ServerStep(20, In(0, rot: true));
        bool n1 = g.VarOf(FakeFarmGame.SlotType.Hoe) == 1 && g.RotDropped.Contains("20 cooldown");
        g.ServerStep(40, In(0, rot: true));
        n1 &= g.VarOf(FakeFarmGame.SlotType.Hoe) == 0 && g.K == 1;
        g.StateOk = t => t < 50f / 60f - 1e-4f || t > 50f / 60f + 1e-4f;
        g.ServerStep(50, In(0, rot: true));
        bool n2 = g.VarOf(FakeFarmGame.SlotType.Hoe) == 0 && g.RotDropped.Contains("50 state");
        g.ServerStep(51, In(0, rot: true));
        n2 &= g.VarOf(FakeFarmGame.SlotType.Hoe) == 1;
        // N3: seeds in slot 2; the input that changes the hand to 2 with the rotate turns the seeds (their rotation), not the
        // hoe; back to 0 with a rotate: the hoe turns
        g.Hotbar[2] = new FakeFarmGame.Item { Id = 3001, Name = "CarrotSeed", Type = FakeFarmGame.SlotType.PlaceObject };
        g.ServerStep(60, In(2, rot: true));
        bool n3 = g.RotationVar == 1 && g.VarOf(FakeFarmGame.SlotType.Hoe) == 1 && g.Turned.Contains("60 CarrotSeed rotation 0 -> 1");
        g.ServerStep(61, In(0, rot: true));
        n3 &= g.RotationVar == 1 && g.VarOf(FakeFarmGame.SlotType.Hoe) == 0;
        // the press on the rotate's tick: a TinHoe (x 3) at 3x3 turned to 1x1 by the same tick's rotate digs one tile (HoeSlot
        // 29-35: ChangeSize before the placement); StartOnSmallestSize equips at 0
        var h = new FakeFarmGame { Act = "hoe", ToolMax = 3, Body = new float2(0f, 0f) };
        h.ServerStep(1, In(0));
        bool same = h.K == 3;
        h.ServerStep(2, In(0, rot: true, secondary: true, point: new float2(0f, 0f)));
        int dug = 0; for (int x = -2; x <= 2; x++) for (int y = -2; y <= 2; y++) if (h.At(new int2(x, y)).Top == FakeFarmGame.Top.Dug) dug++;
        same &= h.K == 1 && dug == 1 && h.At(new int2(0, 0)).Top == FakeFarmGame.Top.Dug;
        var s = new FakeFarmGame { Act = "water", ToolMax = 2, ToolStartSmallest = true };
        s.ServerStep(1, In(0));
        bool smallest = s.VarOf(FakeFarmGame.SlotType.WaterCan) == 0 && s.K == 1 && s.VarOf(FakeFarmGame.SlotType.Hoe) == 254;
        Program.Check(table && equip && n1 && n2 && n3 && same && smallest,
            $"FF33. fake game: ChangeSize / tile size (254 -> 1x1, x 1 none, a whole turn) {table}; equip 254 -> x-1 {equip}, smallest -> 0 {smallest}; N1 cooldown drops the rotate {n1}; N2 state drops it {n2}; N3 the new hand turns {n3}; a press on the rotate's tick uses the new size {same} (dropped: {string.Join(", ", g.RotDropped)})");
    }

    // a sender run: frames at fps (uneven with jitter) for secs; a rotate asked at rotAt and an interact press at useAt
    // (PressQueue, the mod's class); returns the server ticks whose input carried each bit
    static (List<int> rot, List<int> use, int frames) Send(InputSenderModel m, float fps, float secs, Random jitter, float rotAt = 0.1f, float useAt = 0.5f)
    {
        var rq = new PressQueue(); var uq = new PressQueue();
        m.RotBit = t => rq.Bit(t, true, out _); m.UseBit = t => uq.Bit(t, true, out _);
        var rot = new List<int>(); var use = new List<int>();
        float now = 0f; int last = -1;
        while (now < secs)
        {
            float dt = 1f / fps; if (jitter != null) dt *= 0.5f + (float)jitter.NextDouble();
            now += dt;
            int upTo = (int)math.floor(now * 60f);
            for (int n = last + 1; n <= upTo; n++) if (m.At(n, out var inp)) { if (inp.rot) rot.Add(n); if (inp.use) use.Add(n); }
            last = upTo;
            if (now >= rotAt) rq.Ask(1, now);
            if (now >= useAt) uq.Ask(1, now);
            m.Frame(new InputSenderModel.Ci { slot = 0 }, last);
        }
        return (rot, use, m.Frames);
    }

    // ---- the source pins (short): the input path without the rotate's lines is the base's text ----
    static string Src(string file) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", file); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }
    static string Between(string s, string from, string to)
    {
        int a = s.IndexOf(from, StringComparison.Ordinal); if (a < 0) return "";
        int b = s.IndexOf(to, a + from.Length, StringComparison.Ordinal); return b < 0 ? "" : s.Substring(a, b - a);
    }
    static readonly System.Text.RegularExpressions.Regex RotLine = new System.Text.RegularExpressions.Regex(@"\brot\b|\brotB\b|\.rot\b|Rotate|rotate");
    // a block as code lines (comments, blank lines and spacing out) without the lines of the rotate (each names it) and
    // with the prefill's '|| rot' taken out
    static string NoRotate(string block)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var raw in block.Split('\n'))
        {
            string l = raw; int c = l.IndexOf("//", StringComparison.Ordinal); if (c >= 0) l = l.Substring(0, c);
            l = System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ").Replace(" || rot)", ")");
            if (l.Length == 0 || RotLine.IsMatch(l)) continue;
            sb.Append(l).Append('\n');
        }
        return sb.ToString();
    }
    // 레일 보호 R (rail-20261115 e3c32979, 합본 rail-merge-20261121): its one line in Emit (a swing that can land on a rail
    // cell is held back, 'if (bi.primary && !AIRailRead.SwingOk(...)) bi.primary = false;') is not the rotate's and not the
    // base's — another branch's, pinned by RailTests 'R wiring'; read as absent so the rest is still the base's text
    static string NoRail(string block)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var l in block.Split('\n')) if (!l.Contains("AIRailRead.SwingOk(")) sb.Append(l).Append('\n');
        return sb.ToString();
    }
    static string Hash(string s)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
        {
            var h = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(s)); var sb = new System.Text.StringBuilder();
            for (int i = 0; i < 8; i++) sb.Append(h[i].ToString("x2"));
            return sb.ToString();
        }
    }
    // the blocks of the input path (route A, route B, AIBody.Emit, DropPress) as they are now
    internal static (string a, string b, string emit, string drop) InputPath()
    {
        string mod = Src("AIPlayerSpikeMod.cs"), body = Src("AIBody.cs");
        return (Between(mod, "if (!_serverSideInputFallback)", "traceTick = nt.ServerTick.TickIndexForValidTick;"),
            Between(mod, "var buf = sem.GetBuffer<InputBufferData<ClientInputData>>(_serverPlayer);", "if (AIAgent.Cur.Index == 0) AIMoveTrace.Frame("),
            Between(body, "private static ClientInput Emit(", "public static void StartSkill("),
            Between(body, "internal static void DropPress(string why, float now)", "// Records active door-step observation state"));
    }

    // FF34: the input sender's model
    static void FF34()
    {
        bool ok = true; string info = "";
        foreach (float fps in new[] { 144f, 60f, 20f, 0f })
        {
            var jit = fps == 0f ? new Random(34) : null; float f = fps == 0f ? 50f : fps;
            for (int d = 0; d <= 4; d++)
            {
                var a = Send(new InputSenderModel { Lead = 2, Delay = d }, f, 1f, jit == null ? null : new Random(34 + d));
                bool want = d <= 2;   // within the lead the entry is there by its tick; past it the tick took an older one
                bool r = want ? a.rot.Count == 1 && a.use.Count == 1 : a.rot.Count == 0 && a.use.Count == 0;
                ok &= r; if (!r || d == 0) info += $" A {(fps == 0f ? "uneven" : fps + "fps")} delay {d}: rot {a.rot.Count} use {a.use.Count};";
            }
            var b = Send(new InputSenderModel { RouteB = true }, f, 1f, jit == null ? null : new Random(99));
            bool rb = b.rot.Count == 1 && b.use.Count == 1;
            ok &= rb; if (!rb) info += $" B {fps}fps rot {b.rot.Count} use {b.use.Count};";
        }
        // the sensitivity: at 20 fps one frame covers three ticks; without the two ticks ahead, or with the bit copied into
        // them, the rotate goes on three ticks (three turns); at 144 fps each tick has its own frame
        var noPre = Send(new InputSenderModel { Lead = 2, NoPrefill = true }, 20f, 1f, null);
        var after = Send(new InputSenderModel { Lead = 2, PrefillAfterBit = true }, 20f, 1f, null);
        var fast = Send(new InputSenderModel { Lead = 2, NoPrefill = true }, 144f, 1f, null);
        bool sens = noPre.rot.Count == 3 && after.rot.Count == 3 && fast.rot.Count == 1;
        Program.Check(ok && sens, $"FF34. sender model: one tick per bit at 144 / 60 / 20 fps and uneven frames (route A delay <= lead 2, route B); a late entry loses it;{info} without the ticks ahead / bit copied into them at 20 fps: {noPre.rot.Count} / {after.rot.Count} ticks (144 fps {fast.rot.Count})");
    }
}
