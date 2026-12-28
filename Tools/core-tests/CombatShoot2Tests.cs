// CSR (원거리 R2, 2026-11-23): ranged first → melee at SwitchTiles, back to the bow (E1), the band of a slow enemy and the corner, the line
// seek, the charge body's Keep shots (4.6), ranged against a straight shooter (4.3 row 8), careful (row 5) — 전투 전종 설계 4.3 · 4.4 · 4.6,
// 6절 단계 10 = design-2c 5.3 · 5.5 · 6. Numbers: R0 (result.md) — the bow → sword swap waits the common attack cooldown 0.5 s after a shot,
// the sword → bow 0.3 s; the Caveling's run 4.76 (the record 5). The duel models plug the PRODUCT'S pure functions (AICombatBody.Step,
// AICombatFire.ToMeleeWhy / SwitchBack / CommitShot, AICombatCommit.Step, AICombatRange.Step) tick by tick. They are not the game.
using System;
using System.Collections.Generic;
using System.IO;

public static class CombatShoot2Tests
{
    static bool Near(float a, float b, float eps = 1e-3f) => Math.Abs(a - b) <= eps;
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static string Code(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"//[^\n]*", "");

    // ---- the bow + sword duel against the Caveling (one axis): ranged first, the change at SwitchTiles, back at 5 tiles for 1 s
    sealed class HybridDuel
    {
        public float Tell = 0.35f, AttackLen = 0.35f, HitDelay = 0.2f, Cd = 1.05f, DataCdMin = 1f, StartRange = 1.5f, HitReach = 1.2f, LungeMax = 1.48f, Chase = 4.8f, ChaseRead = 5f, CrowdTo = 1.0f;
        public int FoeHp = 510, PerShot = 40, PerSwing = 160; public bool FoeTargets = true;
        public float Walk = 5.7f, ShotLen = 0.3f, ShotSlow = 0.5f, Press = 0.13f, Cadence = 0.7f, ArrowSpeed = 15f, StartDelay = 0.05f, SwingLen = 0.4f, SwingSlow = 0.6f, SwingReach = 1.3f;
        public int Hp = 163, HitFor = 76, ReactTicks;
        public float Zone = 2.90f; public CombatScriptParams P = new CombatScriptParams();
        public float MeX, FoeX = 8f, T; int _phase; float _phaseLeft, _cooldown, _moveWait, _tellEndAt = -99f, _lastHitAt = -99f; bool _hitPending;
        float _bowCd, _common, _swingLeft, _slowUntil = -99f, _lastShotAt = -99f, _farSince = -1f; bool _held; int _dir;
        public bool Ranged = true; public int Hits, Shots, ShotsBelowMin, Swings, Switches, Backs, Tells, TellsRanged; public float KilledAt = -1f, FirstSwitchAt = -1f, FirstTellAt = -1f;
        readonly List<(float at, float x)> _arrows = new List<(float, float)>();
        readonly CombatBodyMemory _mem = new CombatBodyMemory(); readonly Queue<CombatBodyOut> _late = new Queue<CombatBodyOut>();
        const float Dt = 0.05f;
        float Dist => Math.Abs(FoeX - MeX);
        CombatFoeRead Read() => new CombatFoeRead { Phase = _phase, PhaseLeft = _phase > 0 ? _phaseLeft : -1f, SinceTellEnd = _tellEndAt > -90f ? T - _tellEndAt : -1f, CooldownLeft = _phase == 0 ? Math.Max(0f, _cooldown) : -1f, Anticipation = Tell, CooldownMin = DataCdMin, Range = StartRange, BodyRadius = 0f, Dist = Dist, HitMeAgo = _lastHitAt > -90f ? T - _lastHitAt : -1f };
        public void Run(float seconds)
        {
            int n = (int)(seconds / Dt);
            for (int k = 0; k < n && FoeHp > 0 && Hp > 0; k++) Step();
        }
        void Step()
        {
            // the mode (the product's Core functions)
            bool swapped = false;
            float since = T - _lastShotAt;
            if (Ranged)
            {
                string w = AICombatFire.ToMeleeWhy(Dist, Math.Max(0f, ShotLen - since), since, ChaseRead, StartRange, true, false, P);
                if (w != "") { Ranged = false; Switches++; swapped = true; if (FirstSwitchAt < 0f) FirstSwitchAt = T; _mem.Reset(); }
            }
            else
            {
                if (Dist > P.SwitchBackTiles) { if (_farSince < 0f) _farSince = T; } else _farSince = -1f;
                if (AICombatFire.SwitchBack(Dist, _farSince >= 0f ? T - _farSince : 0f, Backs, FoeTargets, ChaseRead, StartRange, P)) { Ranged = true; Backs++; swapped = true; _farSince = -1f; _mem.Reset(); }
            }
            var bin = new CombatBodyIn { Now = T, MeX = MeX, HasTarget = FoeHp > 0, FoeX = FoeX, Foe = Read(), Zone = Zone, TargetsMe = FoeTargets, HandReady = true };
            if (Ranged) { bin.Ranged = true; bin.LineOpen = true; bin.ShootMax = P.ShootMaxTiles; bin.SwingLen = ShotLen; bin.ShotLeft = Math.Max(_bowCd, _common); bin.FoeReach = StartRange; bin.FoeChase = ChaseRead; bin.MinShotTiles = AICombatFire.FirstShotMin(ChaseRead, StartRange, P); }
            else { bin.SwingLen = SwingLen; bin.SwingLeft = Math.Max(_swingLeft, _common); }
            var decided = AICombatBody.Step(bin, _mem, P);
            _late.Enqueue(decided);
            var o = _late.Count > ReactTicks ? _late.Dequeue() : new CombatBodyOut();
            bool prim = o.Primary && !swapped;   // R0 M6: the swap's frame lets go
            if (Ranged && prim && FoeHp > 0)
            {
                if (!_held) _held = true;
                if (_bowCd <= 1e-4f && _common <= 1e-4f)
                {
                    Shots++; if (Dist < AICombatFire.FirstShotMin(ChaseRead, StartRange, P) - Chase * Dt * (ReactTicks + 1) - 1e-3f) ShotsBelowMin++;   // the reaction lag of the model: a tick or two of its walk
                    _bowCd = Cadence; _common = 0.5f; _slowUntil = T + ShotLen; _lastShotAt = T; _arrows.Add((T + Press, MeX));
                }
            }
            else _held = false;
            if (!Ranged && prim && FoeHp > 0 && _swingLeft <= 1e-4f && _common <= 1e-4f)
            {
                _swingLeft = SwingLen; _common = 0.4f; Swings++;
                if (Dist <= SwingReach) { FoeHp -= PerSwing; if (FoeHp <= 0 && KilledAt < 0f) KilledAt = T; }
            }
            if (_bowCd > 0f) _bowCd -= Dt; if (_common > 0f) _common -= Dt; if (_swingLeft > 0f) _swingLeft -= Dt;
            for (int k = _arrows.Count - 1; k >= 0; k--)
            {
                var a = _arrows[k]; if (T < a.at) continue;
                if ((T - a.at) * ArrowSpeed >= Math.Abs(FoeX - a.x) - 0.2f) { _arrows.RemoveAt(k); if (FoeHp > 0) { FoeHp -= PerShot; if (FoeHp <= 0 && KilledAt < 0f) KilledAt = T; } }
            }
            int move = Math.Abs(o.MoveX) < 1e-4f ? 0 : o.MoveX > 0f ? 1 : -1;
            if (move != _dir) { _dir = move; _moveWait = move != 0 ? StartDelay : 0f; }
            if (move != 0)
            {
                float dt = Dt; if (_moveWait > 0f) { float w = Math.Min(_moveWait, dt); _moveWait -= w; dt -= w; }
                float slow = T < _slowUntil ? ShotSlow : _swingLeft > 1e-4f ? 1f - SwingSlow : 1f;
                float nx = MeX + move * Walk * slow * dt;
                if (move > 0 && nx > FoeX - 0.3f) nx = Math.Max(MeX, FoeX - 0.3f);
                MeX = nx;
            }
            if (FoeHp > 0)
            {
                if (_phase == 0)
                {
                    if (_cooldown > 0f) _cooldown -= Dt;
                    if (FoeTargets && Dist <= StartRange && _cooldown <= 1e-4f) { _phase = 1; _phaseLeft = Tell; Tells++; if (Ranged) TellsRanged++; if (FirstTellAt < 0f) FirstTellAt = T; }
                    else if (FoeTargets && Dist > CrowdTo) FoeX += Math.Sign(MeX - FoeX) * Math.Min(Chase * Dt, Dist - CrowdTo);
                }
                else if (_phase == 1) { _phaseLeft -= Dt; if (_phaseLeft <= 1e-4f) { _phase = 2; _phaseLeft = AttackLen; _tellEndAt = T + Dt; _hitPending = true; FoeX += Math.Sign(MeX - FoeX) * Math.Min(LungeMax, Math.Max(0f, Dist - 0.5f)); } }
                else { _phaseLeft -= Dt; if (_phaseLeft <= 1e-4f) { _phase = 0; _cooldown = Cd; } }
            }
            T += Dt;
            if (_hitPending && T - _tellEndAt >= HitDelay - 1e-4f) { _hitPending = false; if (FoeHp > 0 && Dist <= HitReach && T - _lastHitAt >= 1f) { Hp -= HitFor; Hits++; _lastHitAt = T; } }
        }
    }

    // ---- the bow-only member against MushroomBrute (the CMT duel's brute, copied): the charge body dodges, its window is shot standing
    sealed class BruteBowDuel
    {
        public V2 Me = new V2(0f, -2f), B = new V2(0f, 3f); public float Now; public int Hp = 540, PerShot = 42; public int Hits, Charges, Shots, WindowShots, KeepShots; public float KilledAt = -1f;
        ChargePhase _ph = ChargePhase.Ready; float _phT, _cd = 1.0f; V2 _dir = new V2(0f, -1f); V2 _from; bool _hurt; int _n;
        readonly CommitBodyMemory _m = new CommitBodyMemory(); readonly CommitProfile _cp = new CommitProfile(); readonly CombatScriptParams _p = new CombatScriptParams();
        readonly CombatGround _g = new CombatGround(7); float _gAt = -9f, _bow; V2 _lastMove; float _moveSince;
        static bool Open(V2 p) => Math.Abs(p.x) < 6.5f && Math.Abs(p.y) < 6.5f;   // the CMT box (walls at ±7): its charges end at a wall — the window
        ChargeView View()
        {
            var v = new ChargeView { phase = _ph, phaseElapsed = _phT, pos = B, dir = _dir, aimAtMe = _ph == ChargePhase.Anticipation || _ph == ChargePhase.Charging, targetKnown = true, capKnown = true, capOff = _ph == ChargePhase.Vulnerable };
            if (_ph == ChargePhase.Vulnerable) v.vulnLeft = Math.Max(0f, AIChargeMath.Vulnerable - _phT);
            if (_ph == ChargePhase.Recover) v.recoverLeft = Math.Max(0f, 1.6f - _phT);
            if (_ph == ChargePhase.Ready) v.cooldownLeft = Math.Max(0f, _cd);
            return v;
        }
        public void Run(float seconds, float dt = 0.02f)
        {
            float end = Now + seconds;
            while (Now < end && Hp > 0)
            {
                if (Now - _gAt >= 0.25f || _g.Stale(Me.x, Me.y, Now, 0.25f)) { _g.Build(Me.x, Me.y, Now, (x, y) => Open(new V2(x, y)) ? CombatGround.Open : CombatGround.Tile); _gAt = Now; }
                var view = View();
                var o = AICombatCommit.Step(new CommitBodyIn { Now = Now, Me = Me, HasTarget = true, Foe = B, View = view, ChargeN = _n, CapOff = view.capOff, Ground = _g, HandReady = false, HurtNow = _hurt, Mode = CommitMode.Fight }, _m, _cp);
                _hurt = false;
                bool shoot = AICombatFire.CommitShot(o.State, view, (B - Me).Len, false, true, _p.ShootMaxTiles, _p, out bool stand, out _);
                if (_bow > 0f) _bow -= dt;
                if (shoot && _bow <= 0f) { _bow = 0.7f; Shots++; if (view.capOff) WindowShots++; else KeepShots++; Hp -= view.capOff ? PerShot : 1; if (Hp <= 0 && KilledAt < 0f) KilledAt = Now; }
                var want = stand ? new V2(0f, 0f) : new V2(o.MoveX, o.MoveY);
                if (want.Len > 1e-3f)
                {
                    if (_lastMove.Len < 1e-3f) _moveSince = Now;
                    if (Now - _moveSince >= 0.05f) { var np = Me + want.Norm * (AIChargeMath.Walk * dt); if (Open(np)) Me = np; }
                }
                _lastMove = want;
                _phT += dt;
                switch (_ph)
                {
                    case ChargePhase.Ready:
                        _cd -= dt;
                        if ((Me - B).Len > 1.2f) { var nb = B + (Me - B).Norm * (0.5f * dt); if (Open(nb)) B = nb; }
                        if (_cd <= 0f) { _ph = ChargePhase.Anticipation; _phT = 0f; _n++; Charges++; _dir = (Me - B).Norm; }
                        break;
                    case ChargePhase.Anticipation:
                        if (_phT <= AIChargeMath.LockAt) _dir = (Me - B).Norm;
                        if (_phT >= AIChargeMath.Anticipation) { _ph = ChargePhase.Charging; _phT = 0f; _from = B; }
                        break;
                    case ChargePhase.Charging:
                        {
                            var nb = _from + _dir * AIChargeMath.Run(_phT);
                            if ((Me - nb).Len <= AIChargeMath.HitReach) { B = nb; Hits++; _hurt = true; _ph = ChargePhase.Vulnerable; _phT = 0f; break; }
                            if (!Open(nb + _dir * AIChargeMath.BruteBody)) { _ph = ChargePhase.Vulnerable; _phT = 0f; break; }
                            B = nb;
                            if (_phT >= AIChargeMath.MaxRun) { _ph = ChargePhase.Recover; _phT = 0f; }
                        }
                        break;
                    case ChargePhase.Vulnerable: if (_phT >= AIChargeMath.Vulnerable) { _ph = ChargePhase.Ready; _phT = 0f; _cd = 1.0f; } break;
                    case ChargePhase.Recover: if (_phT >= 1.6f) { _ph = ChargePhase.Ready; _phT = 0f; _cd = 1.0f; } break;
                }
                Now += dt;
            }
        }
    }

    public static void Run()
    {
        var P = new CombatScriptParams();
        // ---- the numbers (R0 M6; design-2c 5.5)
        Program.Check(Near(AICombatFire.SwitchTiles(0f, 0f, 4.8f, 1.5f, P), 4.2f, 1e-3f) && Near(AICombatFire.SwitchTiles(0f, 0f, 5f, 1.5f, P), 4.3f, 1e-3f)
            && Near(AICombatFire.FirstShotMin(5f, 1.5f, P), 5.8f, 1e-3f) && Near(AICombatFire.SwitchTiles(0f, 0.6f, 5f, 1.5f, P), 1.5f + 5f * 0.05f + 0.3f, 1e-3f)
            && Near(AICombatFire.SwitchTiles(0.2f, 0.1f, 5f, 1.5f, P), 1.5f + 5f * (0.4f + 0.2f) + 0.3f, 1e-3f),
            "CSR R2 numbers (R0 M6): SwitchTiles(0) = 1.5 + 4.8 × 0.5 + 0.3 = 4.2 (the record's chase 5: 4.3); a new shot only from 5.8 (4.3 + 5 × 0.3); 0.6 s after the shot the swap waits 0.05 only; a running shot adds its rest");
        Program.Check(AICombatFire.ToMeleeWhy(4.2f, 0f, 0f, 5f, 1.5f, true, false, P).StartsWith("close:") && AICombatFire.ToMeleeWhy(2.0f, 0f, 9f, 5f, 1.5f, true, false, P).StartsWith("close:") && AICombatFire.ToMeleeWhy(3f, 0f, 9f, 5f, 1.5f, true, false, P) == "" && AICombatFire.ToMeleeWhy(6f, 0f, 9f, 5f, 1.5f, true, false, P) == ""
            && AICombatFire.ToMeleeWhy(2.8f, 0f, 9f, 0f, 1.5f, false, false, P) == "lineShut" && AICombatFire.ToMeleeWhy(4f, 0f, 9f, 0f, 1.5f, false, false, P) == "" && AICombatFire.ToMeleeWhy(8f, 0f, 9f, 5f, 1.5f, true, true, P) == "cornered",
            "CSR R2 change to melee (design-2c 5.5): within SwitchTiles (4.3 right after a shot, 2.05 long after one: the swap then waits 0.05 s); the line shut with it within 3 tiles; cornered");
        Program.Check(AICombatFire.SwitchBack(6.5f, 1.1f, 0, true, 5f, 1.5f, P) && !AICombatFire.SwitchBack(6.5f, 0.8f, 0, true, 5f, 1.5f, P) && !AICombatFire.SwitchBack(6.5f, 1.1f, 3, true, 5f, 1.5f, P)
            && !AICombatFire.SwitchBack(6.5f, 1.1f, 0, false, 5f, 1.5f, P) && !AICombatFire.SwitchBack(5.2f, 2f, 0, true, 5f, 1.5f, P),
            "CSR R2 back to the bow (E1): over 5 tiles (and the first shot's 5.8 − 0.5) for 1 s while it comes, 3 times a fight — one dodge's 3.3~3.5 tiles is not enough");
        Program.Check(AICombatFire.Careful(2, P) && AICombatFire.Careful(1, P) && !AICombatFire.Careful(3, P) && !AICombatFire.Careful(int.MaxValue, P), "CSR R2 careful (4.3 row 5): the hits I can take ≤ 2 (one more than the leave's 1)");
        Program.Check(Near(AICombatFire.KeepMin(false, false, 2.88f, 0f, P), 3.38f) && Near(AICombatFire.KeepMin(true, false, 0f, 1.7321f, P), 2.7321f) && Near(AICombatFire.KeepMin(false, true, 0f, 0f, P), 3f)
            && AICombatFire.KeepsOff(1.5f, 5.7f, false, P) && !AICombatFire.KeepsOff(5f, 5.7f, false, P) && !AICombatFire.KeepsOff(3f, 5.7f, true, P),
            "CSR R2 band (4.4): KeepMin = Z + 0.5 / the jump's range + 1 / 3.0; kept off a slow enemy (≤ 0.8 × my walk, not a ranged kind) — a slime 1.5 yes, the Caveling 5 no (5.2), a shooter no");

        // ---- the take (4.3, the whole table)
        {
            AICombatFire.TakeIn T(CombatFightCategory c, bool melee, bool ranged = true, float d = 8f) => new AICombatFire.TakeIn { Cat = c, HasMelee = melee, HasRanged = ranged, LineOpen = true, RangedOn = true, Dist = d, Chase = 5f, Reach = 1.5f };
            string w;
            var t = T(CombatFightCategory.Melee1, true);
            Program.Check(AICombatFire.TakeMode(t, P, out w) == CombatWeaponMode.Ranged && w == "first", "CSR R2 take row 9: both weapons, a Caveling 8 tiles off — the bow first");
            t.Dist = 4f; Program.Check(AICombatFire.TakeMode(t, P, out w) == CombatWeaponMode.Melee && w == "first:near", "CSR R2 take row 9: … within the first shot's 5.8 — the sword at once (the bow later when far)");
            t = T(CombatFightCategory.Melee1, true); t.LineOpen = false; Program.Check(AICombatFire.TakeMode(t, P, out w) == CombatWeaponMode.Melee, "CSR R2 take: the line shut — the sword");
            t = T(CombatFightCategory.Melee1, true); t.OneSwing = true; Program.Check(AICombatFire.TakeMode(t, P, out w) == CombatWeaponMode.Melee && w == "oneSwing", "CSR R2 take row 2: one swing kills — the sword");
            t = T(CombatFightCategory.Melee1, true); t.Careful = true; Program.Check(AICombatFire.TakeMode(t, P, out w) == CombatWeaponMode.Ranged && w == "careful", "CSR R2 take row 5: careful — the bow, no change to the sword by distance");
            t = T(CombatFightCategory.Melee1, true); t.Slow = true; Program.Check(AICombatFire.TakeMode(t, P, out w) == CombatWeaponMode.Ranged && w == "keep", "CSR R2 take (5.3): a slow melee kind — the bow and the band");
            Program.Check(AICombatFire.TakeMode(T(CombatFightCategory.Ranged, true), P, out w) == CombatWeaponMode.Ranged && w == "vsRanged", "CSR R2 take row 8: a straight shooter with both weapons — ranged against ranged (its shots side-stepped)");
            Program.Check(AICombatFire.TakeMode(T(CombatFightCategory.Charge, true), P, out w) == CombatWeaponMode.Melee && w == "charge" && AICombatFire.TakeMode(T(CombatFightCategory.Charge, false), P, out w) == CombatWeaponMode.Ranged && w == "charge",
                "CSR R2 take row 6: a charger — the charge body (with both: the window with the sword, Keep shots; the bow only: its window shot standing)");
            Program.Check(AICombatFire.TakeMode(T(CombatFightCategory.Jump, true), P, out w) == CombatWeaponMode.Melee && AICombatFire.TakeMode(T(CombatFightCategory.Jump, false), P, out w) == CombatWeaponMode.Ranged,
                "CSR R2 take row 7: a jump slime — the sword (E5); the bow only: the bow with the landing dodged");
            t = T(CombatFightCategory.Melee1, true); t.Unreachable = true; t.Dist = 3f; Program.Check(AICombatFire.TakeMode(t, P, out w) == CombatWeaponMode.Ranged && w == "unreachable", "CSR R2 take row 1 first: an enemy I cannot walk to — the bow, however near");
            Program.Check(AICombatFire.TakeMode(T(CombatFightCategory.RangedOnly, false), P, out w) == CombatWeaponMode.Ranged && w == "rangedOnly" && AICombatFire.TakeMode(T(CombatFightCategory.NoWeapon, false, false), P, out w) == CombatWeaponMode.None,
                "CSR R2 take rows 10 · 11: the bow only — ranged; nothing — the flight");
        }

        // ---- the body: no new shot under FirstShotMin, the band, the corner
        {
            CombatFoeRead F(float d, float cd = 0f) => new CombatFoeRead { Phase = 0, PhaseLeft = -1f, SinceTellEnd = -1f, CooldownLeft = cd, Anticipation = 0.35f, CooldownMin = 1f, Range = 1.5f, Dist = d, HitMeAgo = -1f };
            CombatBodyIn I(float d) => new CombatBodyIn { Now = 10f, HasTarget = true, FoeX = d, Foe = F(d), Zone = 2.88f, TargetsMe = true, SwingLen = 0.3f, HandReady = true, Ranged = true, LineOpen = true, ShootMax = 10f, FoeReach = 1.5f, FoeChase = 5f };
            var i = I(5.5f); i.MinShotTiles = 5.8f;
            var o = AICombatBody.Step(i, new CombatBodyMemory(), P);
            Program.Check(!o.Primary && o.ShotWhy == "switch" && o.MoveX == 0f, "CSR R2 body: ranged first at 5.5 tiles (under 5.8) — no new shot; stand for the change at SwitchTiles");
            i = I(7f); i.MinShotTiles = 5.8f; Program.Check(AICombatBody.Step(i, new CombatBodyMemory(), P).Primary, "CSR R2 body: … at 7 tiles — shoot");
            var g = new CombatGround(7); g.Build(0f, 0f, 0f, (x, y) => CombatGround.Open);
            i = I(2f); i.KeepMin = 3.38f; i.Ground = g; i.Foe = F(2f, 1.5f); o = AICombatBody.Step(i, new CombatBodyMemory(), P);
            Program.Check(!o.Primary && o.ShotWhy == "keep" && o.MoveX < -0.9f && !o.Cornered, "CSR R2 body (5.3): inside KeepMin of a slow enemy — walk away, no shot while walking (KBow 0.5 is not > 0.5)");
            i = I(4f); i.KeepMin = 3.38f; i.Ground = g; i.Foe = F(4f, 1.5f); Program.Check(AICombatBody.Step(i, new CombatBodyMemory(), P).Primary, "CSR R2 body (5.3): in the band — shoot standing");
            var box = new CombatGround(7); box.Build(0f, 0f, 0f, (x, y) => x == 0 && y == 0 || x == 1 && y == 0 ? CombatGround.Open : CombatGround.Tile);
            i = I(1.8f); i.KeepMin = 3.38f; i.Ground = box; i.Foe = F(1.8f, 1.5f); o = AICombatBody.Step(i, new CombatBodyMemory(), P);
            Program.Check(o.Cornered, "CSR R2 body (5.3): no way runs 1.5 tiles — cornered (the skill takes the sword)");
        }

        // ---- the charge body's shots (4.6)
        {
            var ready = new ChargeView { phase = ChargePhase.Ready, cooldownLeft = 1.0f, capKnown = true, capOff = false };
            var unknown = new ChargeView { phase = ChargePhase.Ready, cooldownLeft = 1.0f, capKnown = false };
            var vuln = new ChargeView { phase = ChargePhase.Vulnerable, vulnLeft = 2f, capKnown = true, capOff = true };
            string w; bool stand;
            Program.Check(!AICombatFire.CommitShot(CommitBodyState.Keep, ready, 4f, true, true, 10f, P, out stand, out w) && w == "capOn",
                "CSR R2 Keep shot (4.6): MushroomBrute out of its window has its cap on (a shot deals 1) — no shot (the durability not spent for 1)");
            Program.Check(AICombatFire.CommitShot(CommitBodyState.Keep, unknown, 4f, true, true, 10f, P, out stand, out w) && !stand,
                "CSR R2 Keep shot: a charger with no cap read, its next charge 1.0 s off (≥ 0.3 + 0.23 + 0.1) and 4 tiles away — shoot, walking on");
            var soon = new ChargeView { phase = ChargePhase.Ready, cooldownLeft = 0.5f, capKnown = false };
            Program.Check(!AICombatFire.CommitShot(CommitBodyState.Keep, soon, 4f, true, true, 10f, P, out _, out w) && w == "soon" && !AICombatFire.CommitShot(CommitBodyState.Keep, unknown, 2.2f, true, true, 10f, P, out _, out w) && w == "near",
                "CSR R2 Keep shot: its next charge within 0.63 s, or within 2.5 tiles — no shot");
            Program.Check(!AICombatFire.CommitShot(CommitBodyState.Side, unknown, 4f, true, true, 10f, P, out _, out w) && w == "dodge" && !AICombatFire.CommitShot(CommitBodyState.Keep, new ChargeView { phase = ChargePhase.Anticipation }, 4f, true, true, 10f, P, out _, out w) && w == "dodge",
                "CSR R2 Keep shot: never in a side step / back-off / its wind-up or charge");
            Program.Check(!AICombatFire.CommitShot(CommitBodyState.Punish, vuln, 1.2f, true, true, 10f, P, out _, out w) && w == "melee" && AICombatFire.CommitShot(CommitBodyState.Close, vuln, 3f, false, true, 10f, P, out stand, out _) && stand,
                "CSR R2 the window: with the sword it is struck (Close / Punish); the bow only — shot standing (no walk in)");
            var recClose = new ChargeView { phase = ChargePhase.Recover, recoverLeft = 1.0f, capKnown = false };
            Program.Check(AICombatFire.CommitShot(CommitBodyState.Close, recClose, 4.5f, true, true, 10f, P, out stand, out w) && !stand
                && !AICombatFire.CommitShot(CommitBodyState.Close, vuln, 4.5f, true, true, 10f, P, out _, out w) && w == "melee"
                && !AICombatFire.CommitShot(CommitBodyState.Punish, recClose, 1.2f, true, true, 10f, P, out _, out w) && w == "melee",
                "CSR C21-5 CommitShot pursuit: non-vulnerable Close with melee allows walking bow shot; vulnerable Close and Punish stay melee");
            int worst = 0; string runs = "";
            foreach (float y in new[] { -2f, -4f })
            {
                var d = new BruteBowDuel { Me = new V2(0f, y) }; d.Run(180f);
                if (d.KilledAt < 0f || d.Hits * 5 > d.Charges || d.KeepShots > 0) runs += $" [y{y}: killed {d.KilledAt:F1} hits {d.Hits}/{d.Charges} shots {d.Shots} window {d.WindowShots} keep {d.KeepShots}]";
                worst = Math.Max(worst, d.Hits);
            }
            var d0 = new BruteBowDuel(); d0.Run(180f);
            Program.Check(runs == "", $"CSR R2 duel (the bow only vs MushroomBrute): the charge body dodges, its window shot standing — killed within 180 s, hit ≤ 20 % of its charges, no shot with its cap on{runs} (5 tiles: killed {d0.KilledAt:F1} s, charges {d0.Charges} hit {d0.Hits}, shots {d0.Shots})");
        }

        // ---- the bow + sword duel against the Caveling (design-2c 11.2 2c-2 pass: hit ÷ wind-up ≤ 10 %, the change before its first wind-up ≥ 9/10, no shot under the threshold)
        {
            int runs = 0, before = 0, below = 0, hits = 0, tells = 0, killed = 0, shots = 0; string bad = "";
            foreach (float start in new[] { 8f, 10f, 12f })
                foreach (float chase in new[] { 4.5f, 4.8f, 5.0f, 5.5f })
                    foreach (int react in new[] { 0, 1 })
                    {
                        var d = new HybridDuel { FoeX = start, Chase = chase, ReactTicks = react }; d.Run(60f);
                        runs++; if (d.FirstSwitchAt >= 0f && (d.FirstTellAt < 0f || d.FirstSwitchAt < d.FirstTellAt)) before++;
                        below += d.ShotsBelowMin; hits += d.Hits; tells += d.Tells; shots += d.Shots; if (d.KilledAt > 0f) killed++;
                        if (d.KilledAt < 0f || d.Hits > 0 || d.Shots < 1 || d.TellsRanged > 0) bad += $" [{start}/{chase}/{react}: killed {d.KilledAt:F1} hits {d.Hits} shots {d.Shots} swings {d.Swings} switch {d.FirstSwitchAt:F2} tell {d.FirstTellAt:F2} tellsRanged {d.TellsRanged}]";
                    }
            Program.Check(bad == "" && before == runs && below == 0, $"CSR R2 duel (bow + sword vs the Caveling, 8~12 tiles, chase 4.5~5.5, reaction 0 / 1): killed {killed}/{runs}, hit {hits} in {tells} wind-ups, shots {shots}, the change before its first wind-up {before}/{runs}, shots under 5.8 tiles {below}{bad}");
            var b = new HybridDuel { FoeX = 8f, Cd = 3.5f }; b.Run(60f);
            Program.Check(b.KilledAt > 0f && b.Hits == 0, $"CSR R2 duel: a long cooldown (3.5 s) — killed, hit 0 (switches {b.Switches}, backs {b.Backs})");
        }

        // ---- the bow against a straight shooter (4.3 row 8): standing between the side steps (the CRT model, the product's AICombatRange.Step)
        {
            AIGameFacts.Monster(3053, 0, out var gh); var RH = RangeProfile.FromFacts(gh);
            string bad = "";
            foreach (var (name, R) in new[] { ("Shaman", RangeProfile.Shaman), ("Hunter", RH) })
                foreach (float d0 in new[] { 7f, 9f })
                {
                    var r = CombatRangeTests.Run(R, (x, y) => true, new V2(0f, 0f), new V2(d0, 0f), 30f);
                    if (r.Hits > 0 || r.Shots < 3) bad += $" [{name} {d0}: {r}]";
                }
            Program.Check(bad == "", $"CSR R2 (4.3 row 8): the bow standing at 7 / 9 tiles from the Shaman and the Hunter (25 tiles/s, wind-up 1.95) — their shots side-stepped, hit 0 in 30 s{bad}");
        }

        // ---- the line seek (design-2c 6)
        {
            var g = new CombatGround(7); g.Build(0f, 0f, 0f, (x, y) => x == 3 && y == 0 ? CombatGround.Tile : CombatGround.Open);
            bool lineFrom(float x, float y) => AICombatFire.FireLine(x, y, 6f, 0f, (cx, cy) => cx == 3 && cy == 0 ? FireCell.Wall : FireCell.Clear, null, P).Open;
            bool ok = AICombatFire.FindLineSpot(g, 0f, 0f, 6f, 0f, 2.88f, 3.38f, 10f, lineFrom, P, out int sx, out int sy, out int steps);
            Program.Check(ok && steps >= 1 && steps <= 2 && sy != 0 && lineFrom(sx, sy), $"CSR R2 line seek: a pillar on the line — a cell 1~2 steps aside the line opens from ({sx},{sy}, {steps} steps)");
            var shut = new CombatGround(7); shut.Build(0f, 0f, 0f, (x, y) => x == 0 && y == 0 ? CombatGround.Open : CombatGround.Tile);
            Program.Check(!AICombatFire.FindLineSpot(shut, 0f, 0f, 6f, 0f, 2.88f, 3.38f, 10f, lineFrom, P, out _, out _, out _), "CSR R2 line seek: no open cell within 4 steps — given up");
            Program.Check(!AICombatFire.FindLineSpot(g, 0f, 0f, 2f, 0f, 2.88f, 3.38f, 10f, (x, y) => true, P, out _, out _, out int s2) || s2 >= 1, "CSR R2 line seek: no cell within its zone + 1");
        }

        // ---- R2 실기·검수 반영 (live-result 3b0b9309, code-review-r2-1)
        {
            // B1: the careful / E1 way back — never after a change that stays, the weapon usable, MaxSwitchBacks, 1 s since the last change
            Program.Check(AICombatFire.NoBackAfter("cornered") && AICombatFire.NoBackAfter("durability:5") && AICombatFire.NoBackAfter("gone:broken") && AICombatFire.NoBackAfter("noProgress:8s/3shots")
                && AICombatFire.NoBackAfter("lineShut") && AICombatFire.NoBackAfter("stall:5.5") && !AICombatFire.NoBackAfter("close:4.3 switchTiles=4.30") && !AICombatFire.NoBackAfter(""),
                "CSR B1: a change to melee for the corner, a worn / gone bow, no progress, the line, a stall is not undone in the fight; one at SwitchTiles is (E1)");
            Program.Check(AICombatFire.BackOk(true, true, "close:4.2", 0, 1.2f, P) && !AICombatFire.BackOk(true, false, "close:4.2", 0, 1.2f, P) && !AICombatFire.BackOk(true, true, "cornered", 0, 9f, P)
                && !AICombatFire.BackOk(true, true, "close:4.2", 3, 9f, P) && !AICombatFire.BackOk(true, true, "close:4.2", 0, 0.5f, P) && !AICombatFire.BackOk(false, true, "", 0, 9f, P),
                "CSR B1: back to the bow only with the bow usable, the change not one that stays, under 3 backs, 1 s since the hand last changed");
            // the flip loop of the review: careful + cornered (every frame) / careful + a worn bow (every RuleSeconds) — 10 s at 60 frames a second
            foreach (var (name, meleeEvery, armOk, why) in new[] { ("cornered", 1, true, "cornered"), ("worn", 15, false, "durability:5"), ("noProgress", 480, true, "noProgress:8s") })
            {
                bool ranged = true; int wields = 0; string meleeWhy = ""; float swapAt = -99f; int backs = 0;
                for (int k = 0; k < 600; k++)
                {
                    float t = k / 60f;
                    if (ranged && k % meleeEvery == 0) { ranged = false; wields++; meleeWhy = why; swapAt = t; continue; }
                    if (!ranged && AICombatFire.BackOk(AICombatFire.Careful(2, P), armOk, meleeWhy, backs, t - swapAt, P)) { ranged = true; wields++; backs++; swapAt = t; }
                }
                Program.Check(wields <= 2, $"CSR B1 (code-review-r2-1): careful + {name} — {wields} weapon changes in 10 s (≤ 2; the old rule flipped every frame)");
            }
            // 결함 2: a shooter with both weapons is vsRanged even when careful (the same body; the line says so)
            var tc = new AICombatFire.TakeIn { Cat = CombatFightCategory.Ranged, HasMelee = true, HasRanged = true, LineOpen = true, RangedOn = true, Dist = 8f, Chase = 3f, Reach = 1.5f, Careful = true };
            Program.Check(AICombatFire.TakeMode(tc, P, out string tw) == CombatWeaponMode.Ranged && tw == "vsRanged", "CSR 결함 2: the Hunter / Shaman with a sword, careful — vsRanged (row 8 before 5: careful changed nothing against a shooter)");
            tc.Cat = CombatFightCategory.Melee1; Program.Check(AICombatFire.TakeMode(tc, P, out tw) == CombatWeaponMode.Ranged && tw == "careful", "CSR 결함 2: … a Caveling careful stays careful");
            // S2: first mode, under 5.8 and it does not come on
            Program.Check(AICombatFire.Stalled(10f, 11.6f, 5.6f, 5.5f, P) && !AICombatFire.Stalled(10f, 11.0f, 5.6f, 5.5f, P) && !AICombatFire.Stalled(10f, 11.6f, 5.6f, 4.9f, P) && !AICombatFire.Stalled(-1f, 20f, 5.6f, 5.6f, P),
                "CSR S2: 1.5 s under the first shot's distance with the enemy not 0.5 nearer — it stopped there: the sword (not stuck between 5.3 and 5.8)");
            // 결함 1: the window's last shot
            var vEnd = new ChargeView { phase = ChargePhase.Vulnerable, vulnLeft = 0.3f, capKnown = true, capOff = true };
            var vMid = new ChargeView { phase = ChargePhase.Vulnerable, vulnLeft = 2.0f, capKnown = true, capOff = true };
            Program.Check(!AICombatFire.CommitShot(CommitBodyState.Close, vEnd, 4f, false, true, 10f, P, out _, out string cw) && cw == "windowEnd" && AICombatFire.CommitShot(CommitBodyState.Close, vMid, 4f, false, true, 10f, P, out _, out _)
                && !AICombatFire.WindowLeftOk(0.4f, 4f, P) && AICombatFire.WindowLeftOk(0.5f, 4f, P),
                "CSR 결함 1: a window shot only when the window outlasts the press + its flight (0.13 + 4 / 15 + a tick ≈ 0.45 s at 4 tiles) — the last arrow of a window landed after it (dmg=1)");
            // 결함 4: the stop cell on the shot's own line
            Program.Check(AICombatFire.StopOnLine(-24f, 81f, -16f, 81f, -20, 81, P) && AICombatFire.StopOnLine(-24f, 81f, -16f, 81f, -19, 82, P) && !AICombatFire.StopOnLine(-24f, 81f, -16f, 81f, 2, 82, P) && !AICombatFire.StopOnLine(-24f, 81f, -16f, 81f, -20, 84, P),
                "CSR 결함 4: a stop cell is learned only on the shot's line (within 1.5, between me and it) — (2,82) of a fight at x −24…−16 is not");
            // S3: cornered with no sword — shoot where it stands
            var box = new CombatGround(7); box.Build(0f, 0f, 0f, (x, y) => x == 0 && y == 0 || x == 1 && y == 0 ? CombatGround.Open : CombatGround.Tile);
            var ci = new CombatBodyIn { Now = 10f, HasTarget = true, FoeX = 1.8f, Foe = new CombatFoeRead { Phase = 0, PhaseLeft = -1f, SinceTellEnd = -1f, CooldownLeft = 1.5f, Anticipation = 0.35f, CooldownMin = 1f, Range = 1.5f, Dist = 1.8f, HitMeAgo = -1f }, Zone = 2.88f, TargetsMe = true, SwingLen = 0.3f, HandReady = true, Ranged = true, LineOpen = true, ShootMax = 10f, FoeReach = 1.5f, FoeChase = 1.5f, KeepMin = 3.38f, Ground = box };
            var co = AICombatBody.Step(ci, new CombatBodyMemory(), P);
            Program.Check(co.Cornered && co.Primary && co.MoveX == 0f, "CSR S3: cornered inside the band — no walk away, the shot from where it stands (the sword if any: the skill)");
            string sh2 = Code(Src("AICombatScriptSkill.Shoot.cs"));
            Program.Check(sh2.Contains("if (!AICombatFire.BackOk(true, armOk, _st.MeleeWhy, _st.SwitchBacks, now - _st.SwapAt, P)) return false;") && sh2.Contains("_st.SwapAt = now; _st.MeleeWhy = why ?? \"\";")
                && sh2.Contains("if (now == _shSwapAt) bi.primary = false;") && sh2.Contains("AICombatFire.Stalled(_shUnderSince, now, _shUnderDist, target.Dist, P)") && sh2.Contains("switchTiles={AICombatFire.SwitchTiles(")
                && sh2.Contains("if (sh.Found && math.distance(lp, sh.Last) > 3f && math.lengthsq(sh.Last) > 0f) { live.Remove(e); continue; }") && sh2.Contains("AICombatFire.StopOnLine(sh.MeX, sh.MeY, tf.Pos.x, tf.Pos.z, cx, cy, P)")
                && sh2.Contains("why=lastResortOver") && sh2.Contains("if (target == null || _st.RangedSlot < 0) return false;"),
                "CSR R2 실기·검수 wiring: the way back checked (B1), the swap frame lets go (S1), the stall (S2), the switch's threshold on its line (결함 3), a jumped projectile ends and an off-line stop is not learned (결함 4), the last resort asks the flight again (S4), no dead condition (S6)");
        }

        // ---- the wiring
        {
            string sh = Code(Src("AICombatScriptSkill.Shoot.cs")), sk = Code(Src("AICombatScriptSkill.cs")), cm = Code(Src("AICombatScriptSkill.Commit.cs")), bh = Code(Src("AIBrain.CombatScript.cs")), ru = Code(Src("AICombatRules.cs"));
            Program.Check(sh.Contains("string mw = AICombatFire.ToMeleeWhy(target.Dist, Math.Max(0f, P.ShotLen - sinceShot), sinceShot, chase, reach, line.Open, false, P);") && sh.Contains("MinShotTiles = first ? AICombatFire.FirstShotMin(chase, reach, P) : 0f, KeepMin = keepMin,")
                && sh.Contains("ShotLeft = Math.Max(cdLeft, swingRest), HandReady = handReady,") && sk.Contains("if (!_st.Ranged && !commit && ToRangedMaybe(server, player, sense, target, now)) { }"),
                "CSR R2 wiring (design-2c 5.5): the change to melee at ToMeleeWhy, no new shot under FirstShotMin, the next shot waits the common cooldown, back to the bow (E1, careful) from the melee body");
            Program.Check(cm.Contains("bool shoot = AICombatFire.CommitShot(o.State, v, target.Dist, !_st.RangedKiteOnly && _st.MeleeSlot >= 0, line.Open, _st.Fire.Max(P), P, out bool stand, out string cwhy);") && cm.Contains("if (bi.slot != _cmHand) { if (_cmHand != -2) bi.primary = false; _cmHand = bi.slot; }")
                && sk.Contains("if (_st.Ranged && !commit) return ShootFight("),
                "CSR R2 wiring (4.6): the charge body shoots in its Keep (or its window with the bow only); the hand's change lets go of the primary; a charger is never the plain ranged body");
            Program.Check(sh.Contains("var seek = safeCombat ? false : LineSeek(server, player, sense, target, line, keepMin, now);") && sh.Contains("if (o.Cornered)") && sh.Contains("ToMelee(server, player, target, now, \"cornered\")"),
                "CSR R2 wiring (design-2c 5.3 · 6): the line seek, the corner → the sword");
            Program.Check(bh.Contains("var mode = AICombatFire.TakeMode(ti, P, out string why);") && bh.Contains("ti.Careful = f.Ok && AICombatFire.Careful(f.HitsICanTake, P);") && ru.Contains("st.HitsICanTakeNow = f.HitsICanTake;")
                && ru.Contains("if (!odl.NoDamage) f.HitsToKill = Math.Min(f.HitsToKill, AICombatFacts.HitsToKill(f.FoeHp, odl.PerSwingLow));"),
                "CSR R2 wiring (4.3 · 4.6): the take's whole table (one swing, careful, slow, the first shot's distance); the escape rows' swings left the smaller of the two weapons");
        }
    }
}
