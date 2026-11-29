// CSB: 전투 스크립트 1b-2 — the fighting body (Core/AICombatBody.cs), design 8.1.
// The duel model here imitates the game with the numbers of the 1a / 1b-1 measure (the Caveling: wind-up 0.35 s, the hit
// judged 0.2 s after its end, start range 1.5, hit centre 0.30 + radius 0.60, lunge up to 1.48, cooldown 1.05~2.2 s, chase
// 5 tiles/s; me: walk 5.7, a swing 0.4 s, the walk while swinging, start delay 0.05 s, four swings kill). It is not the
// game. What it checks is the PRODUCT'S body: AICombatBody.Step is plugged in as the policy, tick by tick (0.05 s).
using System;
using System.Collections.Generic;

public static class CombatBodyTests
{
    static bool Near(float a, float b, float eps = 1e-3f) => Math.Abs(a - b) <= eps;

    public sealed class BodyDuel
    {
        // the enemy (model inputs)
        public float Tell = 0.35f, AttackLen = 0.35f, HitDelay = 0.2f, Cd = 1.05f, DataCdMin = 1f, StartRange = 1.5f, HitReach = 0.9f + 0.3f, LungeMax = 1.48f, Chase = 5f, CrowdTo = 1.0f;
        public int FoeHp = 510, PerSwing = 160; public bool FoeTargets = true;
        // me (model inputs); ModelSlow = the share of walking speed lost while a swing runs IN THE MODEL (the body's own K is P.K)
        public float Walk = 5.7f, SwingLen = 0.4f, ModelSlow = 0.6f, StartDelay = 0.05f, SwingReach = 1.3f; public int Hp = 163, HitFor = 76; public int ReactTicks;
        public float Zone = 2.90f; public float RetargetAt = -1f; public float Wall = float.NegativeInfinity;   // I cannot walk below this x (a wall behind me)
        public CombatScriptParams P = new CombatScriptParams();
        public CombatGround Ground;
        public bool NoStrike;   // 2c-p: the hold body (CHO)
        // the state
        public float MeX, FoeX = 6f, T; public int Phase; public float PhaseLeft, Cooldown, SwingLeft, MoveWait, TellEndAt = -99f, LastHitAt = -99f; public bool HitPending;
        public int Hits, Swings, SwingsUnderGate, SwingsBackingOff, Tells; public float BaitBack, MinX, MinDist = 99f, KilledAt = -1f; int _dir;
        public readonly CombatBodyMemory Mem = new CombatBodyMemory();
        public readonly List<CombatBodyState> States = new List<CombatBodyState>();
        readonly Queue<CombatBodyOut> _late = new Queue<CombatBodyOut>();
        public const float Dt = 0.05f;
        public float Dist => Math.Abs(FoeX - MeX);

        public CombatFoeRead Read() => new CombatFoeRead
        {
            Phase = Phase, PhaseLeft = Phase > 0 ? PhaseLeft : -1f, SinceTellEnd = TellEndAt > -90f ? T - TellEndAt : -1f,
            CooldownLeft = Phase == 0 ? Math.Max(0f, Cooldown) : -1f, Anticipation = Tell, CooldownMin = DataCdMin, Range = StartRange, BodyRadius = 0f, Dist = Dist,
            HitMeAgo = LastHitAt > -90f ? T - LastHitAt : -1f,
        };

        public CombatBodyOut Step()
        {
            if (RetargetAt >= 0f && T >= RetargetAt - 1e-4f) FoeTargets = true;   // it takes up its target again (and winds up at once when ready and in range)
            // the body reads this tick and decides; its output is applied ReactTicks later
            var bin = new CombatBodyIn { Now = T, MeX = MeX, MeY = 0f, HasTarget = FoeHp > 0, FoeX = FoeX, FoeY = 0f, Foe = Read(), Zone = Zone, TargetsMe = FoeTargets, SwingLeft = Math.Max(0f, SwingLeft), SwingLen = SwingLen, HandReady = true, Ground = Ground, NoStrike = NoStrike };
            var decided = AICombatBody.Step(bin, Mem, P);
            _late.Enqueue(decided);
            var o = _late.Count > ReactTicks ? _late.Dequeue() : new CombatBodyOut();
            if (States.Count == 0 || States[States.Count - 1] != decided.State) States.Add(decided.State);
            if (decided.State == CombatBodyState.Strike && decided.MoveX < -0.5f) SwingsBackingOff++;   // ticks of "give ground while striking"
            if (FoeHp > 0 && Dist < MinDist) MinDist = Dist;
            // me: the swing (a held primary starts the next swing the moment the last one is over)
            if (o.Primary && SwingLeft <= 1e-4f && FoeHp > 0)
            {
                SwingLeft = SwingLen; Swings++;
                if (!o.GateOpen) SwingsUnderGate++;
                if (Dist <= SwingReach) { FoeHp -= PerSwing; if (FoeHp <= 0 && KilledAt < 0f) KilledAt = T; }
            }
            int move = Math.Abs(o.MoveX) < 1e-4f ? 0 : o.MoveX > 0f ? 1 : -1;
            if (move != _dir) { _dir = move; MoveWait = move != 0 ? StartDelay : 0f; }
            if (move != 0)
            {
                float dt = Dt;
                if (MoveWait > 0f) { float w = Math.Min(MoveWait, dt); MoveWait -= w; dt -= w; }
                float step = move * Walk * (SwingLeft > 1e-4f ? 1f - ModelSlow : 1f) * dt;
                float nx = MeX + step;
                if (move > 0 && nx > FoeX - 0.3f) nx = Math.Max(MeX, FoeX - 0.3f);   // I do not walk through it
                if (nx < Wall) nx = Wall;
                if (decided.State == CombatBodyState.Bait && nx < MeX) BaitBack += MeX - nx;
                MeX = nx; if (MeX < MinX) MinX = MeX;
            }
            if (SwingLeft > 0f) SwingLeft -= Dt;
            // the enemy
            if (FoeHp > 0)
            {
                if (Phase == 0)
                {
                    if (Cooldown > 0f) Cooldown -= Dt;
                    if (FoeTargets && Dist <= StartRange && Cooldown <= 1e-4f) { Phase = 1; PhaseLeft = Tell; Tells++; }
                    else if (FoeTargets && Dist > CrowdTo) FoeX += Math.Sign(MeX - FoeX) * Math.Min(Chase * Dt, Dist - CrowdTo);   // it keeps coming during its cooldown
                }
                else if (Phase == 1)
                {
                    PhaseLeft -= Dt;
                    if (PhaseLeft <= 1e-4f)
                    {
                        Phase = 2; PhaseLeft = AttackLen; TellEndAt = T + Dt; HitPending = true;
                        FoeX += Math.Sign(MeX - FoeX) * Math.Min(LungeMax, Math.Max(0f, Dist - 0.5f));   // the lunge: toward where I am at the wind-up's end, smaller when I am near
                    }
                }
                else
                {
                    PhaseLeft -= Dt;
                    if (PhaseLeft <= 1e-4f) { Phase = 0; Cooldown = Cd; }
                }
            }
            T += Dt;
            if (HitPending && T - TellEndAt >= HitDelay - 1e-4f)
            {
                HitPending = false;
                if (FoeHp > 0 && Dist <= HitReach && T - LastHitAt >= 1f) { Hp -= HitFor; Hits++; LastHitAt = T; }
            }
            return decided;
        }
        public void Run(float seconds) { int n = (int)(seconds / Dt); for (int k = 0; k < n && FoeHp > 0 && Hp > 0; k++) Step(); }
    }

    static CombatBodyIn In(float dist, CombatFoeRead foe, float swingLeft = 0f, bool targets = true)
        => new CombatBodyIn { Now = 10f, MeX = 0f, MeY = 0f, HasTarget = true, FoeX = dist, FoeY = 0f, Foe = foe, Zone = 2.88f, TargetsMe = targets, SwingLeft = swingLeft, SwingLen = 0.4f, HandReady = true };
    static CombatFoeRead Foe(float dist, float cooldown = 0f) => new CombatFoeRead { Phase = 0, PhaseLeft = -1f, SinceTellEnd = -1f, CooldownLeft = cooldown, Anticipation = 0.35f, CooldownMin = 1f, Range = 1.5f, BodyRadius = 0f, Dist = dist, HitMeAgo = -1f };

    public static void Run()
    {
        var P = new CombatScriptParams();
        // ---- the numbers the measure fixed
        Program.Check(Near(P.K, 0.60f) && Near(P.VictimHitDelay, 0.2f) && Near(P.StartDelay, 0.05f) && Near(P.Walk, 5.7f) && Near(P.SwingSeconds, 0.4f),
            "numbers (measure-1b1-result): K 0.60 = the share of a swing's time lost for walking (speed ratio 0.45 over a duty of 0.92), the hit judged 0.2 s after the wind-up's end (a value of the one who is hit), start delay 0.05 s");
        Program.Check(Near(AICombatScript.ZoneRadius(0.30f, 0.60f, 1.48f, 1.5f, 0.3f, P), 2.88f), "numbers: the Caveling's zone 2.88 (my radius 0.30 still assumed)");

        // ---- the strike gate (design 2.3; 구현 검수 1b-2 B3). The body leaves when it SEES the wind-up, L into the swing:
        // 0.05 + (zone - dist) / walk + K × (0.4 - L) + 0.1 + one tick ≤ 0.35 + 0.2  →  L ≥ 0.4 - (0.55 - 0.05 - 1.58 / 5.7 - 0.15) / 0.6
        float g13 = AICombatBody.StrikeGate(1.3f, 2.88f, 0.4f, 0.35f, P);
        Program.Check(Near(g13, 0.4f - (0.55f - 0.05f - 1.58f / 5.7f - 0.15f) / 0.6f, 2e-3f) && g13 > 0.26f && g13 < 0.30f, $"gate at swing reach (1.3): the next wind-up must be {g13:F3} s or more away when a swing starts");
        {
            // what the gate promises: a wind-up that starts exactly gate seconds into a swing leaves Margin + GatePad (0.15 s) after the way out
            float left = 0.4f - g13, wayOut = AICombatScript.ExitSeconds(2.88f - 1.3f, left, P);
            Program.Check(Near(0.35f + P.VictimHitDelay - wayOut, P.Margin + P.GatePad, 2e-3f), $"gate (검수 B3): a wind-up seen {g13:F3} s into a swing leaves {0.35f + P.VictimHitDelay - wayOut:F3} s to spare after the way out (the sum's first form left 0.086 s where it said 0.15)");
        }
        Program.Check(AICombatBody.StrikeGate(0.6f, 2.88f, 0.4f, 0.35f, P) > g13 + 0.1f && AICombatBody.StrikeGate(3.5f, 2.88f, 0.4f, 0.35f, P) < g13, "gate: nearer to the enemy the way out is longer, so the gate is higher; outside its zone it is lowest");
        var k1 = new CombatScriptParams { K = 1f };
        Program.Check(AICombatBody.StrikeGate(1.3f, 2.88f, 0.4f, 0.35f, k1) > g13 + 0.03f && AICombatBody.StrikeGate(1.3f, 2.88f, 0.4f, 0.35f, new CombatScriptParams { K = 0f }) < 0f, "gate: with K = 1 (no walking while swinging) it closes earlier; with K = 0 (a swing costs no walking) it is open whenever the way out fits");

        // ---- one frame of the body
        var mem = new CombatBodyMemory();
        var o = AICombatBody.Step(In(1.2f, Foe(1.2f, 0.8f)), mem, P);
        Program.Check(o.State == CombatBodyState.Strike && o.Primary && o.GateOpen && Near(o.NextTell, 0.8f) && o.NextSrc == "timer" && o.MoveX == 0f && Near(o.FaceX, 1f), "strike: in reach and its cooldown has 0.8 s — face it, hold the primary, stand");
        mem = new CombatBodyMemory();
        o = AICombatBody.Step(In(2.4f, Foe(2.4f, 0.8f)), mem, P);
        Program.Check(o.State == CombatBodyState.Approach && !o.Primary && o.MoveX > 0.9f, "approach: the gate is open and it is out of reach — walk to it, no swing in the air");
        mem = new CombatBodyMemory();
        o = AICombatBody.Step(In(1.3f, Foe(1.3f, 0f)), mem, P);
        Program.Check(o.State == CombatBodyState.Bait && !o.Primary && !o.GateOpen && o.MoveX == 0f && o.NextSrc == "ready", "bait: it is ready — let go and STAND inside its start range (no step back: it would never reach me)");
        o = AICombatBody.Step(In(2.5f, Foe(2.5f, 0f)), new CombatBodyMemory(), P);
        Program.Check((o.State == CombatBodyState.Approach || o.State == CombatBodyState.Bait) && o.MoveX > 0.9f && !o.Primary, "it is ready and 2.5 tiles away — walk IN (never away from a ready enemy); no swing in the air");
        o = AICombatBody.Step(In(1.48f, Foe(1.48f, 0f)), new CombatBodyMemory(), P);
        Program.Check(o.State == CombatBodyState.Bait && o.MoveX > 0.9f && !o.Primary, "bait: just outside 1.45 — one step in, to stand inside its start range");
        o = AICombatBody.Step(In(0.5f, Foe(0.5f, 0f)), new CombatBodyMemory(), P);
        Program.Check(o.State == CombatBodyState.Bait && o.MoveX < -0.9f, "bait: it is so near (under 0.8) that the way out would be too long — one step back");
        o = AICombatBody.Step(In(0.7f, Foe(0.7f, 0.9f)), new CombatBodyMemory(), P);
        Program.Check(o.State == CombatBodyState.Strike && o.Primary && o.MoveX < -0.9f, "strike: it crowds me (under 1.0) — give ground while striking");
        // review 3 F2: the gate is looked at for the moment the NEXT swing would start
        o = AICombatBody.Step(In(1.3f, Foe(1.3f, 0.5f), 0.4f), new CombatBodyMemory(), P);
        Program.Check(!o.GateOpen && !o.Primary && Near(o.Lead, 0.1f) && o.State == CombatBodyState.Bait, "F2: its cooldown has 0.5 s but my swing has 0.4 s left — the next swing would start with 0.1 s: the primary is let go NOW (not when the cooldown reads under the gate)");
        o = AICombatBody.Step(In(1.3f, Foe(1.3f, 0.7f), 0.4f), new CombatBodyMemory(), P);
        Program.Check(o.GateOpen && o.Primary && Near(o.Lead, 0.3f), "F2: 0.7 s of cooldown with 0.4 s of swing left — the next swing may follow");
        // the wind-up is seen: that frame, away
        var tell = Foe(1.4f); tell.Phase = 1; tell.PhaseLeft = 0.35f; tell.CooldownLeft = -1f;
        mem = new CombatBodyMemory();
        o = AICombatBody.Step(In(1.4f, tell, 0.3f), mem, P);
        Program.Check(o.State == CombatBodyState.Dodge && !o.Primary && o.MoveX < -0.9f && o.DodgeAlt == 0, "dodge: the frame a wind-up is seen — let go (also mid swing) and walk straight away");
        var pend = Foe(1.4f); pend.Phase = 2; pend.PhaseLeft = 0.2f; pend.SinceTellEnd = 0.15f; pend.CooldownLeft = -1f;
        Program.Check(AICombatBody.Step(In(1.4f, pend), new CombatBodyMemory(), P).State == CombatBodyState.Dodge, "dodge: goes on until the hit's time is over (0.15 s after the wind-up's end the hit is still to come)");
        pend.SinceTellEnd = 0.26f; pend.PhaseLeft = 0.09f;
        o = AICombatBody.Step(In(3.2f, pend), new CombatBodyMemory(), P);
        Program.Check(o.State == CombatBodyState.Approach && o.NextSrc == "attack+data" && o.GateOpen, "after the hit's time (0.25 s): back to it at once — its cooldown has not even started (the estimate: the attack's rest + the data's lower cooldown)");
        var farTell = tell; farTell.Dist = 4.5f;
        Program.Check(AICombatBody.Step(In(4.5f, farTell), new CombatBodyMemory(), P).State != CombatBodyState.Dodge, "dodge: a wind-up with me well outside its zone (zone + 0.5) is not run from");
        {
            // 구현 검수 1b-2 B1: at the zone's edge (2.88 + 0.5 = 3.38) the body flipped between dodge and approach every frame
            var edge = tell; edge.Dist = 3.5f;
            o = AICombatBody.Step(In(3.5f, edge), new CombatBodyMemory(), P);
            Program.Check(o.State == CombatBodyState.Bait && o.MoveX == 0f && !o.Primary && !o.GateOpen, "edge (검수 B1): its wind-up runs and I am outside its zone + 0.5 — stand there (no step toward an enemy whose attack is on, no swing)");
            var em2 = new CombatBodyMemory(); int flips = 0, toward = 0, stops = 0; CombatBodyState last = CombatBodyState.Dodge;
            foreach (float dd in new[] { 3.30f, 3.37f, 3.40f, 3.36f, 3.42f, 3.39f, 3.45f, 3.37f, 3.50f, 3.60f })
            {
                var e1 = tell; e1.Dist = dd; var oo = AICombatBody.Step(In(dd, e1), em2, P);
                if (oo.State != last) { flips++; last = oo.State; }
                if (oo.MoveX > 0f) toward++; if (oo.MoveX == 0f) stops++;
            }
            Program.Check(flips == 0 && toward == 0 && stops == 0, $"edge (검수 B1): a dodge under way whose distance wavers around 3.38 stays one dodge and keeps walking out to 3.68 (state changes {flips}, steps toward it {toward}, stops {stops})");
            var far2 = tell; far2.Dist = 3.8f; o = AICombatBody.Step(In(3.8f, far2), em2, P);
            Program.Check(o.State == CombatBodyState.Dodge && o.MoveX == 0f && !o.Primary, "edge: beyond the outer threshold the dodge stands (still a dodge, not an approach) until the hit's time is over");
            var over = Foe(3.8f); over.Phase = 2; over.PhaseLeft = 0.05f; over.SinceTellEnd = 0.3f; over.CooldownLeft = -1f;
            o = AICombatBody.Step(In(3.8f, over), em2, P);
            Program.Check(o.State == CombatBodyState.Approach && o.MoveX > 0.9f, "edge: when the hit's time is over the body goes back in");
        }
        // 구현 검수 1b-2 A2-5: a swing "under the gate" by no more than the gate's tick of spare is the press-to-start delay, not a breach
        Program.Check(!AICombatBody.UnderGateOverTick(new CombatBodyOut { GateOpen = true, Gate = 0.28f, Lead = 0.1f, NextTell = 0.1f }, P) && !AICombatBody.UnderGateOverTick(new CombatBodyOut { GateOpen = false, Gate = 0.28f, Lead = 0.24f, NextTell = 0.24f }, P)
            && AICombatBody.UnderGateOverTick(new CombatBodyOut { GateOpen = false, Gate = 0.28f, Lead = 0.20f, NextTell = 0.20f }, P) && AICombatBody.UnderGateOverTick(new CombatBodyOut { GateOpen = false, Gate = 0.28f, Lead = -1f, NextTell = -1f }, P),
            "under the gate by more than one tick (gate − lead > 0.05, or the next wind-up unknown) is what the pass criterion counts; within the tick it is the delay between the press and the swing's start");
        // within a second of its hit on me its attack cannot land: no dodge, strike on (measured: never two hits in one attack)
        var hitMe = tell; hitMe.HitMeAgo = 0.2f; hitMe.PhaseLeft = 0.1f;
        o = AICombatBody.Step(In(1.2f, hitMe), new CombatBodyMemory(), P);
        Program.Check(o.State != CombatBodyState.Dodge, "just hit: a wind-up whose hit would land inside the second after its last hit on me is not dodged");
        hitMe.HitMeAgo = 0.9f; hitMe.PhaseLeft = 0.35f;
        Program.Check(AICombatBody.Step(In(1.2f, hitMe), new CombatBodyMemory(), P).State == CombatBodyState.Dodge, "just hit: … but one whose hit lands after that second is");
        // it does not target me: no wind-up comes at me — the gate is open (no stand-off with an enemy that looks elsewhere)
        mem = new CombatBodyMemory();
        var a = In(1.3f, Foe(1.3f, 0f), 0f, false); a.Now = 10f; var o1 = AICombatBody.Step(a, mem, P);
        a.Now = 10.6f; var o2 = AICombatBody.Step(a, mem, P);
        Program.Check(o1.State == CombatBodyState.Bait && o2.State == CombatBodyState.Strike && o2.NextSrc == "notTargetingMe", "no stand-off: a ready enemy that has not targeted me for 0.5 s is struck (bait waits only for one that will attack me)");
        o = AICombatBody.Step(new CombatBodyIn { Now = 1f, HasTarget = false }, new CombatBodyMemory(), P);
        Program.Check(o.State == CombatBodyState.Idle && !o.Primary && o.MoveX == 0f, "idle: no target — nothing");
        var unknown = Foe(1.3f); unknown.CooldownLeft = -1f;
        Program.Check(!AICombatBody.Step(In(1.3f, unknown), new CombatBodyMemory(), P).Primary, "a cooldown that cannot be read is no open gate (no swing on an unknown)");

        // ---- the dodge's direction on the walk map: I stand at (0,0), the enemy is at +x, so "away" is -x
        Func<Func<int, int, bool>, CombatGround> map = closed => { var g = new CombatGround(7); g.Build(0f, 0f, 0f, (x, y) => closed(x, y) ? CombatGround.Tile : CombatGround.Open); return g; };
        AICombatBody.PickDodge(map((x, y) => false), 0f, 0f, -1f, 0f, 1.9f, out float dx, out float dy, out int alt);
        Program.Check(alt == 0 && Near(dx, -1f) && Near(dy, 0f), "dodge direction: open ground — straight back");
        AICombatBody.PickDodge(map((x, y) => x <= -1), 0f, 0f, -1f, 0f, 1.9f, out dx, out dy, out alt);
        Program.Check(alt == 3 || alt == 4, "dodge direction: a wall right behind (straight and both diagonals shut) — a side");
        AICombatBody.PickDodge(map((x, y) => x <= -2 && y <= 0), 0f, 0f, -1f, 0f, 1.9f, out dx, out dy, out alt);
        Program.Check((alt == 1 || alt == 2) && dx < -0.5f && dy > 0.5f, "dodge direction: the way back and one diagonal are shut — the open diagonal (before a side)");
        AICombatBody.PickDodge(map((x, y) => Math.Abs(x) >= 2 || Math.Abs(y) >= 2), 0f, 0f, -1f, 0f, 1.9f, out dx, out dy, out alt);
        Program.Check(alt >= 0 && alt <= 4 && Math.Abs(dx) + Math.Abs(dy) > 0.9f, "dodge direction: a pocket with no free run of the asked length — the direction that runs farthest (never 'stand')");
        AICombatBody.PickDodge(null, 0f, 0f, -1f, 0f, 1.9f, out dx, out dy, out alt);
        Program.Check(alt == 0 && Near(dx, -1f), "dodge direction: no walk map — straight back");
        // the body takes that direction in the frame the wind-up is seen
        var wallBehind = In(1.4f, tell); wallBehind.Ground = map((x, y) => x <= -1);
        o = AICombatBody.Step(wallBehind, new CombatBodyMemory(), P);
        Program.Check(o.State == CombatBodyState.Dodge && (o.DodgeAlt == 3 || o.DodgeAlt == 4) && Math.Abs(o.MoveY) > 0.9f, "dodge with the way back shut: the side is taken in the same frame the wind-up is seen");

        // ---- the weapon
        var bar = new List<AICombatBody.HotbarItem> { new AICombatBody.HotbarItem { Melee = true, Damage = 33 }, new AICombatBody.HotbarItem(), new AICombatBody.HotbarItem { Melee = true, Damage = 132 }, new AICombatBody.HotbarItem { Melee = true, Damage = 200, Broken = true }, new AICombatBody.HotbarItem { Melee = false, Damage = 300 } };
        Program.Check(AICombatBody.PickMelee(bar) == 2, "weapon: the unbroken melee weapon of the hotbar with the highest damage (not a broken one, not a ranged one — the 1b-1 run held the model's ranged tome)");
        Program.Check(AICombatBody.PickMelee(new List<AICombatBody.HotbarItem> { new AICombatBody.HotbarItem { Melee = false, Damage = 9 }, new AICombatBody.HotbarItem { Melee = true, Broken = true } }) == -1 && AICombatBody.PickMelee(null) == -1, "weapon: none usable — -1 (the fight is not taken)");

        // ---- the interim rule moved to Core/AICombatDecide.cs (2a-1): its checks are CSF (CombatFactsTests.cs)

        // ---- the duel: the product's body against the measured Caveling
        foreach (float cd in new[] { 1.05f, 2.2f })
        {
            var d = new BodyDuel { Cd = cd };
            d.Run(20f);
            Program.Check(d.FoeHp <= 0 && d.Hits == 0 && d.KilledAt > 0f && d.KilledAt < 20f && d.Swings >= 4 && d.SwingsUnderGate == 0 && d.Tells >= 1,
                $"duel, cooldown {cd:F2}: an enemy that has not attacked yet, open ground — killed in {d.KilledAt:F1} s, hit {d.Hits} times in {d.Tells} wind-ups, {d.Swings} swings, none started with the gate shut");
            Program.Check(d.BaitBack <= 0.5f && d.States.Contains(CombatBodyState.Bait) && d.States.Contains(CombatBodyState.Dodge) && d.States.Contains(CombatBodyState.Strike),
                $"duel, cooldown {cd:F2}: baiting does not walk back ({d.BaitBack:F2} tiles in bait) — no stand-off; the body baited, dodged and struck");
        }
        {
            var d = new BodyDuel { ReactTicks = 1 };
            d.Run(25f);
            Program.Check(d.FoeHp <= 0 && d.Hits == 0, $"duel: the body's input lands one tick (0.05 s) late — still killed ({d.KilledAt:F1} s), hit {d.Hits} times");
            var late = new BodyDuel { ReactTicks = 4, MeX = 0f, FoeX = 1.3f, CrowdTo = 1.3f };
            late.Run(25f);
            Program.Check(late.Hits > 0 || late.FoeHp <= 0, $"duel: four ticks (0.2 s) late from 1.3 tiles — hits {late.Hits}, killed {(late.FoeHp <= 0 ? "yes" : "no")} (recorded, not asserted either way: the measure had 14 of 14 unhit when walking back 0.2 s late)");
        }
        {
            var d = new BodyDuel { ModelSlow = 1f, P = new CombatScriptParams { K = 1f } };
            d.Run(40f);
            Program.Check(d.FoeHp <= 0 && d.Hits == 0 && d.SwingsUnderGate == 0, $"duel, K = 1 (no walking while a swing runs, in the model and in the body's sum): the gate closes earlier — killed in {d.KilledAt:F1} s, hit {d.Hits} times");
            var wrong = new BodyDuel { ModelSlow = 1f };   // the game slower than the body believes (K 0.6)
            wrong.Run(40f);
            Program.Check(wrong.FoeHp <= 0, $"duel: the game slower while swinging than the body's K — still killed; hits {wrong.Hits} (the margin of the gate carries {(wrong.Hits == 0 ? "it" : "most of it")})");
        }
        {
            // a wall 1.2 tiles behind where the fight happens: the 1-D model cannot step aside, so only the body's choice is checked
            var d = new BodyDuel { Cd = 1.05f };
            d.Run(20f);
            Program.Check(d.MinX > -40f, $"duel: the fight drifts back {-d.MinX:F1} tiles in all on open ground (one dodge is about 3 tiles; the scene measures maxFromTake)");
        }
        {
            // the enemy stops targeting me for good: no eternal bait
            var d = new BodyDuel { FoeTargets = false, FoeX = 1.3f };
            d.Run(10f);
            Program.Check(d.FoeHp <= 0 && d.Hits == 0, $"duel: an enemy that does not target me (it never winds up) is not baited for ever — struck and killed in {d.KilledAt:F1} s");
        }
        {
            // 구현 검수 1b-2 B2 · 6-1: the enemy does not stop at 1.0 tiles — it comes on to 0.3 during its cooldown (the game: 0.12~1.5),
            // so "give ground while striking" runs and the fight is pushed back. RECORDED (the model's chase and my swinging walk are
            // the measure's numbers, but how the game's enemy closes in is not measured): asserted only that the walk-back ran.
            foreach (float cd in new[] { 1.05f, 2.2f })
            {
                var d = new BodyDuel { Cd = cd, CrowdTo = 0.3f };
                d.Run(30f);
                Program.Check(d.SwingsBackingOff > 0 && d.MinDist < 1.0f - 1e-3f,
                    $"duel RECORD, the enemy closes in to 0.3 (cooldown {cd:F2}): killed {(d.FoeHp <= 0 ? $"in {d.KilledAt:F1} s" : "NO")}, hit {d.Hits} times in {d.Tells} wind-ups, {d.Swings} swings ({d.SwingsUnderGate} with the gate shut), {d.SwingsBackingOff} ticks striking while giving ground, nearest {d.MinDist:F2}, pushed back {-d.MinX:F1} tiles, {d.BaitBack:F1} of them in bait");
            }
            // 구현 검수 1b-2 6-3 (the implementer's worry): it drops its target (the gate opens after 0.5 s), then takes it up again and
            // winds up at once — at every tick of a swing's cycle. RECORDED, not asserted either way: the sum says 0.567 s out
            // against 0.55 s, and there is no measured case of a wind-up that starts mid swing.
            int rHits = 0, rKilled = 0, rRuns = 0, rMidSwing = 0; string per = "";
            for (int k = 0; k <= 10; k++)
            {
                var d = new BodyDuel { FoeTargets = false, FoeX = 1.3f, RetargetAt = 0.5f + 0.05f * k };
                while (d.T < d.RetargetAt - 1e-4f) d.Step();
                bool mid = d.SwingLeft > 1e-4f;
                d.Run(25f);
                rRuns++; rHits += d.Hits; if (d.FoeHp <= 0) rKilled++; if (mid) rMidSwing++;
                per += $"{(k > 0 ? " " : "")}{d.RetargetAt:F2}:{(mid ? "swing" : "idle")}/{d.Hits}";
            }
            Program.Check(rRuns == 11 && rMidSwing > 0, $"duel RECORD, it takes its target up again and winds up at once (re-target time: my state then / hits in that fight): {per} — {rHits} hits in {rRuns} fights, {rKilled} killed, {rMidSwing} wind-ups began mid swing");
        }
        {
            // right after its hit on me (one second in which it cannot hit again): the body strikes through its wind-up
            var d = new BodyDuel(); d.LastHitAt = 0f; d.T = 0.05f; d.MeX = 0f; d.FoeX = 1.2f; d.Phase = 1; d.PhaseLeft = 0.35f;
            var first = d.Step();
            Program.Check(first.State != CombatBodyState.Dodge, "duel: hit a moment ago — its next wind-up's hit would land inside the second: not dodged (that second is struck)");
        }
    }
}
