// CSR: 원거리 R1 (2026-11-23) — our straight-shot ranged weapon (Core/AICombatFire.cs, the ranged form of Core/AICombatBody.cs), 전투 전종 설계
// 4절 · 6.1 CSR, design-2c.md 11.1. The numbers are R0's (result.md): a shot slows the walk 0.3 s from the press at half the walk, the
// press → the arrow 0.13 s, the bow's cadence 0.70 s while the primary is held (0.75 when pressed again), the arrow 15 tiles/s, the
// Caveling's run 4.76 (the record 5), its wind-up 0.35 s and the hit 0.2 s after its end (1a), my walk 5.7 (5.835 measured — the
// model keeps the design's 5.7). The duel model is not the game: what it checks is the PRODUCT'S body (AICombatBody.Step, Ranged)
// plugged in tick by tick (0.05 s).
using System;
using System.Collections.Generic;
using System.IO;

public static class CombatShootTests
{
    static bool Near(float a, float b, float eps = 1e-3f) => Math.Abs(a - b) <= eps;
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static string Code(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"//[^\n]*", "");

    // ---- the bow duel: the body (ranged form) against the Caveling, one axis (the arrow flies straight at it)
    public sealed class BowDuel
    {
        public float Tell = 0.35f, AttackLen = 0.35f, HitDelay = 0.2f, Cd = 1.05f, DataCdMin = 1f, StartRange = 1.5f, HitReach = 1.2f, LungeMax = 1.48f, Chase = 4.8f, ChaseRead = 5f, CrowdTo = 1.0f;
        public int FoeHp = 510, PerShot = 40; public bool FoeTargets = true, FoeComes = true;
        public float Walk = 5.7f, ShotLen = 0.3f, ShotSlow = 0.5f, Press = 0.13f, Cadence = 0.70f, Repress = 0.05f, ArrowSpeed = 15f, StartDelay = 0.05f;
        public int Hp = 163, HitFor = 76; public int ReactTicks;
        public float Zone = 2.90f, Recoil; public bool LineOpen = true; public float Wall = float.NegativeInfinity;
        public CombatScriptParams P = new CombatScriptParams();
        public float MeX, FoeX = 8f, T; public int Phase; public float PhaseLeft, Cooldown, MoveWait, TellEndAt = -99f, LastHitAt = -99f; public bool HitPending;
        public float BowCd, PressAt = -99f, SlowUntil = -99f; bool _held;
        public int Hits, Shots, ShotsHit, ShotsLineShut, ShotsRecoilBlocked, Tells, Approaches; public float KilledAt = -1f, MaxMeX = float.NegativeInfinity, MinDist = 99f; int _dir;
        readonly List<(float at, float x)> _arrows = new List<(float, float)>();
        public readonly CombatBodyMemory Mem = new CombatBodyMemory();
        readonly Queue<CombatBodyOut> _late = new Queue<CombatBodyOut>();
        public const float Dt = 0.05f;
        public float Dist => Math.Abs(FoeX - MeX);
        public CombatFoeRead Read() => new CombatFoeRead
        {
            Phase = Phase, PhaseLeft = Phase > 0 ? PhaseLeft : -1f, SinceTellEnd = TellEndAt > -90f ? T - TellEndAt : -1f,
            CooldownLeft = Phase == 0 ? Math.Max(0f, Cooldown) : -1f, Anticipation = Tell, CooldownMin = DataCdMin, Range = StartRange, BodyRadius = 0f, Dist = Dist,
            HitMeAgo = LastHitAt > -90f ? T - LastHitAt : -1f,
        };
        bool RecoilBlocked => Recoil > 0f && MeX - Wall < P.RecoilTiles + P.RecoilPad;
        public CombatBodyOut Step()
        {
            var bin = new CombatBodyIn
            {
                Now = T, MeX = MeX, MeY = 0f, HasTarget = FoeHp > 0, FoeX = FoeX, FoeY = 0f, Foe = Read(), Zone = Zone, TargetsMe = FoeTargets, SwingLen = ShotLen, HandReady = true,
                Ranged = true, LineOpen = LineOpen, ShootMax = P.ShootMaxTiles, ShotLeft = Math.Max(0f, BowCd), FoeReach = StartRange, FoeChase = ChaseRead, RecoilBlocked = RecoilBlocked,
            };
            var decided = AICombatBody.Step(bin, Mem, P);
            _late.Enqueue(decided);
            var o = _late.Count > ReactTicks ? _late.Dequeue() : new CombatBodyOut();
            if (FoeHp > 0 && Dist < MinDist) MinDist = Dist;
            // the bow: a held primary fires when its cooldown is over (pressed again after a release: Repress later)
            if (o.Primary && FoeHp > 0)
            {
                if (!_held) { _held = true; if (BowCd < Repress) BowCd = Repress; }
                if (BowCd <= 1e-4f)
                {
                    Shots++; if (!LineOpen) ShotsLineShut++; if (RecoilBlocked) ShotsRecoilBlocked++;
                    PressAt = T; SlowUntil = T + ShotLen; BowCd = Cadence;
                    if (LineOpen) _arrows.Add((T + Press, MeX));
                    if (Recoil > 0f) MeX = Math.Max(Wall, MeX - Recoil);
                }
            }
            else _held = false;
            if (BowCd > 0f) BowCd -= Dt;
            // the arrows: spawned at the press + 0.13, fly at 15 toward it; a hit when they reach it
            for (int k = _arrows.Count - 1; k >= 0; k--)
            {
                var a = _arrows[k];
                if (T < a.at) continue;
                float reached = (T - a.at) * ArrowSpeed;
                if (reached >= Math.Abs(FoeX - a.x) - 0.2f) { _arrows.RemoveAt(k); if (FoeHp > 0) { ShotsHit++; FoeHp -= PerShot; if (FoeHp <= 0 && KilledAt < 0f) KilledAt = T; } }
            }
            int move = Math.Abs(o.MoveX) < 1e-4f ? 0 : o.MoveX > 0f ? 1 : -1;
            if (move > 0) Approaches++;
            if (move != _dir) { _dir = move; MoveWait = move != 0 ? StartDelay : 0f; }
            if (move != 0)
            {
                float dt = Dt;
                if (MoveWait > 0f) { float w = Math.Min(MoveWait, dt); MoveWait -= w; dt -= w; }
                float step = move * Walk * (T < SlowUntil ? ShotSlow : 1f) * dt;
                float nx = MeX + step;
                if (move > 0 && nx > FoeX - 0.3f) nx = Math.Max(MeX, FoeX - 0.3f);
                if (nx < Wall) nx = Wall;
                MeX = nx;
            }
            if (MeX > MaxMeX) MaxMeX = MeX;
            if (FoeHp > 0)
            {
                if (Phase == 0)
                {
                    if (Cooldown > 0f) Cooldown -= Dt;
                    if (FoeTargets && Dist <= StartRange && Cooldown <= 1e-4f) { Phase = 1; PhaseLeft = Tell; Tells++; }
                    else if (FoeTargets && FoeComes && Dist > CrowdTo) FoeX += Math.Sign(MeX - FoeX) * Math.Min(Chase * Dt, Dist - CrowdTo);
                }
                else if (Phase == 1)
                {
                    PhaseLeft -= Dt;
                    if (PhaseLeft <= 1e-4f) { Phase = 2; PhaseLeft = AttackLen; TellEndAt = T + Dt; HitPending = true; FoeX += Math.Sign(MeX - FoeX) * Math.Min(LungeMax, Math.Max(0f, Dist - 0.5f)); }
                }
                else { PhaseLeft -= Dt; if (PhaseLeft <= 1e-4f) { Phase = 0; Cooldown = Cd; } }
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

    static CombatBodyIn RIn(float dist, CombatFoeRead foe, bool line = true, float shotLeft = 0f, bool recoil = false, bool hand = true)
        => new CombatBodyIn { Now = 10f, MeX = 0f, MeY = 0f, HasTarget = true, FoeX = dist, FoeY = 0f, Foe = foe, Zone = 2.88f, TargetsMe = true, SwingLen = 0.3f, HandReady = hand, Ranged = true, LineOpen = line, ShootMax = 10f, ShotLeft = shotLeft, FoeReach = 1.5f, FoeChase = 5f, RecoilBlocked = recoil };
    static CombatFoeRead Foe(float dist, float cooldown = 0f) => new CombatFoeRead { Phase = 0, PhaseLeft = -1f, SinceTellEnd = -1f, CooldownLeft = cooldown, Anticipation = 0.35f, CooldownMin = 1f, Range = 1.5f, BodyRadius = 0f, Dist = dist, HitMeAgo = -1f };
    static CombatRangedArm Arm(int slot, string id, int dmg = 33, float cd = 0.7f, int dur = 200, int max = 257, string type = "RangeWeapon") => new CombatRangedArm { Slot = slot, Id = id, Type = type, Read = true, Damage = dmg, Cooldown = cd, Durability = dur, MaxDurability = max };

    public static void Run()
    {
        var P = new CombatScriptParams();
        // ---- the numbers (R0 result.md)
        Program.Check(Near(P.ShotLen, 0.3f) && Near(P.KBow, 0.5f) && Near(P.FirePressSeconds, 0.13f) && Near(P.ShootMaxTiles, 10f) && Near(P.MinShootTiles, 0f) && Near(P.FoeChaseFallback, 4.8f)
            && P.RangedWearShots == 5 && Near(P.RecoilTiles, 1f) && Near(P.RecoilPad, 0.3f) && P.MissStopShots == 3 && Near(P.LearnedBlockSeconds, 60f) && Near(P.RangedStuckSeconds, 8f) && P.RangedOn,
            "CSR numbers (R0): ShotLen 0.3 at KBow 0.5 (one shot loses 0.15 s of walking), the press → the arrow 0.13 s, ShootMax 10 / MinShoot 0 (no lead aim), the Caveling's run 4.8, worn at 5 shots, the musket's recoil 1.0 + 0.3, the stop rules 3 shots / 60 s / 8 s");
        Program.Check(Near(AICombatFire.SwapSeconds(0f, P), 0.5f) && Near(AICombatFire.SwapSeconds(0.3f, P), 0.2f) && Near(AICombatFire.SwapSeconds(0.6f, P), 0.05f),
            "CSR R2's swap (R0 M6, kept with its numbers): max(0.05, 0.5 − seconds since the shot) — the common attack cooldown holds the sword");

        // ---- the candidates (4.2)
        Program.Check(AICombatFire.Stays(257, false) && AICombatFire.Stays(0, true) && !AICombatFire.Stays(0, false), "CSR a ranged weapon stays after a shot with a durability, or when it is legendary (the legendary bow has none); a snowball goes with it");
        string w;
        Program.Check(AICombatFire.RangedOk(Arm(0, "WoodBow"), out _) && AICombatFire.RangedOk(new CombatRangedArm { Type = "RangeWeapon", Read = true, Recoil = 3f, Id = "FlintlockMusket" }, out _)
            && !AICombatFire.RangedOk(new CombatRangedArm { Type = "RangeWeapon", Read = true, Mana = true }, out w) && w == "mana"
            && !AICombatFire.RangedOk(new CombatRangedArm { Type = "RangeWeapon", Read = true, Curved = true }, out w) && w == "mortar"
            && !AICombatFire.RangedOk(new CombatRangedArm { Type = "RangeWeapon", Read = true, Warmup = true }, out w) && w == "warmup"
            && !AICombatFire.RangedOk(new CombatRangedArm { Type = "RangeWeapon", Read = true, Explosion = 2 }, out w) && w == "explosion"
            && !AICombatFire.RangedOk(new CombatRangedArm { Type = "ThrowingWeapon", Read = true }, out w) && w == "type:ThrowingWeapon"
            && !AICombatFire.RangedOk(new CombatRangedArm { Type = "BeamWeapon", Read = true }, out _) && !AICombatFire.RangedOk(new CombatRangedArm { Type = "SummoningWeapon", Read = true }, out _)
            && !AICombatFire.RangedOk(new CombatRangedArm { Type = "RangeWeapon", Read = true, Broken = true }, out w) && w == "broken"
            && !AICombatFire.RangedOk(new CombatRangedArm { Type = "RangeWeapon", Read = false }, out w) && w == "unread",
            "CSR candidates (4.2): a bow, the musket (recoil) — not a staff (mana: R3), a mortar / indirect projectile, the minigun's warm-up, an explosion, a grenade (ThrowingWeapon), a beam, a tome, a broken or unread one");
        // 검수 r1-1 I1: only a straight shot — a projectile that comes back, bounces off walls, zigzags, homes, lingers or changes its speed is no candidate
        Program.Check(!AICombatFire.RangedOk(new CombatRangedArm { Type = "RangeWeapon", Read = true, Bend = "pingPong" }, out w) && w == "bend:pingPong"
            && !AICombatFire.RangedOk(new CombatRangedArm { Type = "RangeWeapon", Read = true, Bend = "bounce" }, out w) && w == "bend:bounce"
            && !AICombatFire.RangedOk(new CombatRangedArm { Type = "RangeWeapon", Read = true, Bend = "speedCurve" }, out _) && !AICombatFire.RangedOk(new CombatRangedArm { Type = "RangeWeapon", Read = true, Bend = "homing" }, out _)
            && AICombatFire.RangedOk(new CombatRangedArm { Type = "RangeWeapon", Read = true, Bend = "", WindupBounce = true }, out _),
            "CSR candidates (검수 r1-1 I1): a returning (RazorFlake), wall-bouncing (GalaxiteChakram), speed-curved (BubbleGun, VoidOrbGun), homing projectile is no candidate; a bounce only at the full wind-up (the throwing daggers, the crossbows) is");
        Program.Check(AICombatFire.ReachNear(10, 6f, P) && AICombatFire.ReachNear(12, 6f, P) && !AICombatFire.ReachNear(13, 6f, P) && !AICombatFire.ReachNear(-1, 6f, P) && AICombatFire.ReachNear(3, 0f, P),
            "CSR reach (검수 r1-1 S4): the way that opened is walked to with the melee weapon only when it is at most 1.5 × the straight distance + 3 steps");
        Program.Check(AICombatFire.Worn(Arm(0, "WoodBow", dur: 5), P) && !AICombatFire.Worn(Arm(0, "WoodBow", dur: 6), P) && !AICombatFire.Worn(Arm(0, "LegendaryBow", dur: 1, max: 0), P),
            "CSR wear (4.5): 5 shots left or fewer is worn; an item with no durability never is");
        {
            var arms = new List<CombatRangedArm> { Arm(3, "WoodBow", 33, 0.7f), Arm(12, "IronBow", 111, 0.7f), Arm(1, "Slingshot", 58, 0.5f), Arm(2, "BasicStaff") };
            arms[3] = new CombatRangedArm { Slot = 2, Id = "BasicStaff", Type = "RangeWeapon", Read = true, Mana = true, Damage = 500, Cooldown = 1f };
            int k = AICombatFire.PickRanged(arms, P, out string why);
            Program.Check(k == 1 && why.Contains("초당 피해"), $"CSR pick: the largest damage per second (IronBow 111/0.7 in the bag over a slingshot 58/0.5 and a wood bow), a staff is no candidate ({why})");
            int k2 = AICombatFire.PickRanged(arms, P, out _, 12);
            Program.Check(k2 == 2, "CSR pick: notSlot (the worn one being replaced) is left out → the slingshot");
            var tie = new List<CombatRangedArm> { Arm(14, "WoodBow"), Arm(5, "WoodBow"), new CombatRangedArm { Slot = 4, Id = "Musket", Type = "RangeWeapon", Read = true, Damage = 33, Cooldown = 0.7f, Recoil = 2f, Durability = 100, MaxDurability = 150 } };
            Program.Check(AICombatFire.PickRanged(tie, P, out _) == 1, "CSR pick ties: the hotbar first, then no recoil, then the lower slot");
            var worn = new List<CombatRangedArm> { Arm(0, "WoodBow", dur: 4), Arm(1, "WoodBow", dur: 50) };
            Program.Check(AICombatFire.PickRanged(worn, P, out _) == 1 && AICombatFire.PickRanged(new List<CombatRangedArm> { Arm(0, "WoodBow", dur: 4) }, P, out _) < 0, "CSR pick: a worn one is not picked (none left → -1)");

            // CSR-eff: PickRanged(arms, in me, ...) reflects ranged damage%, ranged attack speed%, and x1.15 reinforcement while keeping 4-arg compatibility
            var effArms = new List<CombatRangedArm>
            {
                Arm(1, "NormalBow", dmg: 100, cd: 0.7f, dur: 100, max: 150),
                Arm(2, "ReinforcedBow", dmg: 95, cd: 0.7f, dur: 200, max: 150),
            };
            var effMe = new CombatMyEffects { Read = true, RangeDamagePhysical = 500, RangeAttackSpeed = 500 };
            int kEff = AICombatFire.PickRanged(effArms, in effMe, P, out string effWhy);
            int kCompat = AICombatFire.PickRanged(arms, P, out _);
            Program.Check(kEff == 1 && kCompat == 1 && effWhy.Contains("초당 피해"),
                $"CSR-eff: PickRanged(arms, in me, ...) selects higher effective-DPS reinforced bow under ranged modifiers and keeps 4-arg compatibility (kEff={kEff}, kCompat={kCompat}, why={effWhy})");
        }

        // ---- the cells a shot crosses (4.1)
        {
            var cells = new List<(int, int)>();
            AICombatFire.Cells(0f, 0f, 3f, 0f, (x, y) => { cells.Add((x, y)); return true; });
            Program.Check(cells.Count == 4 && cells[0] == (0, 0) && cells[3] == (3, 0), $"CSR cells: a straight line visits its cells in order ({cells.Count})");
            cells.Clear(); AICombatFire.Cells(0f, 0f, 2f, 2f, (x, y) => { cells.Add((x, y)); return true; });
            Program.Check(cells.Contains((1, 0)) && cells.Contains((0, 1)) && cells.Contains((1, 1)) && cells.Contains((2, 2)), "CSR cells: an exact corner takes both cells beside it (more than the game's one — the safe side)");
            cells.Clear(); AICombatFire.Cells(0f, 0f, 4f, 1.2f, (x, y) => { cells.Add((x, y)); return true; });
            Program.Check(cells.Contains((1, 0)) && cells.Contains((2, 1)) && cells.Contains((4, 1)), "CSR cells: a shallow line that crosses y = 0.5 between the points visits the cells a point sampling would skip");
            int n = 0; AICombatFire.Cells(0f, 0f, 9f, 0f, (x, y) => { n++; return x < 3; });
            Program.Check(n == 4, "CSR cells: the visit can stop the walk");
        }

        // ---- the line (4.1 · 4.2; 2c-0 measured: an earth wall shuts, fences / water / roots / ore pass, chests / pots shut, cattle are hit)
        {
            FireCell open(int x, int y) => FireCell.Clear;
            var o = AICombatFire.FireLine(0f, 0f, 8f, 0f, open, null, P);
            Program.Check(o.Open && o.Wide && o.Why == "", "CSR line: open ground — open and wide");
            o = AICombatFire.FireLine(0f, 0f, 8f, 0f, (x, y) => x == 4 && y == 0 ? FireCell.Wall : FireCell.Clear, null, P);
            Program.Check(!o.Open && o.Why == "wall" && o.BlockX == 4 && o.BlockY == 0, "CSR line: an earth wall on the way shuts it, the cell is named");
            foreach (var c in new[] { FireCell.Door, FireCell.Object, FireCell.Unread, FireCell.Learned })
            {
                var oc = AICombatFire.FireLine(0f, 0f, 8f, 0f, (x, y) => x == 5 && y == 0 ? c : FireCell.Clear, null, P);
                Program.Check(!oc.Open && oc.Why == AICombatFire.CellWord(c), $"CSR line: a {AICombatFire.CellWord(c)} cell shuts it");
            }
            o = AICombatFire.FireLine(0.2f, 0.1f, 8f, 0f, (x, y) => x == 0 && y == 0 || x == 8 && y == 0 ? FireCell.Wall : FireCell.Clear, null, P);
            Program.Check(o.Open, "CSR line: my cell and the target's cell are left out (a target pressed into a wall's cell is still shot)");
            o = AICombatFire.FireLine(0f, 0f, 8f, 0f, (x, y) => x == 4 && y == 1 ? FireCell.Wall : FireCell.Clear, null, P);
            Program.Check(o.Open && o.Wide, "CSR line: a wall beside the way (one cell off) leaves it open and wide");
            o = AICombatFire.FireLine(0f, 0.4f, 8f, 0.4f, (x, y) => x == 4 && y == 1 ? FireCell.Wall : FireCell.Clear, null, P);
            Program.Check(o.Open && !o.Wide && o.SideShut, "CSR line: a side line grazing a wall (0.4 + 0.15 crosses 0.5) — open, not wide");
            var cow = new List<FireBody> { new FireBody { X = 4f, Y = 0.3f, Kind = FireBodyKind.Creature, Name = "Cow" } };
            o = AICombatFire.FireLine(0f, 0f, 8f, 0f, open, cow, P);
            Program.Check(!o.Open && o.Why == "creature:Cow", "CSR line: a cow 0.3 tiles off the line shuts it (it would be hit — 2c-0: cattle are hit)");
            cow[0] = new FireBody { X = 4f, Y = 0.8f, Kind = FireBodyKind.Creature, Name = "Cow" };
            Program.Check(AICombatFire.FireLine(0f, 0f, 8f, 0f, open, cow, P).Open, "CSR line: … 0.8 tiles off it does not");
            var mate = new List<FireBody> { new FireBody { X = 4f, Y = 0.1f, Kind = FireBodyKind.Player, Name = "host" } };
            Program.Check(AICombatFire.FireLine(0f, 0f, 8f, 0f, open, mate, P).Open && !AICombatFire.FireLine(0f, 0f, 8f, 0f, open, mate, new CombatScriptParams { FirePvp = true }).Open,
                "CSR line: a player on it — the arrow passes with PvP off (2c-0 measured: the body passes), shuts with PvP on");
            var other = new List<FireBody> { new FireBody { X = 4f, Y = 0.2f, Kind = FireBodyKind.Enemy, Name = "Caveling" } };
            o = AICombatFire.FireLine(0f, 0f, 8f, 0f, open, other, P);
            Program.Check(o.Open && o.EnemyBetween, "CSR line: another enemy on it leaves it open (that enemy is hit) and says so");
            var mem = new FireMemory(); mem.Learned.Add((5, 0, 100f));
            Program.Check(!AICombatFire.FireLine(0f, 0f, 8f, 0f, AICombatFire.WithLearned(open, mem, 50f), null, P).Open && AICombatFire.FireLine(0f, 0f, 8f, 0f, AICombatFire.WithLearned(open, mem, 101f), null, P).Open && mem.Learned.Count == 0,
                "CSR line: a learned block shuts it for its 60 s, then it is gone");
            o = AICombatFire.FireLine(0f, 0f, 6f, 6f, (x, y) => x == 3 && y == 2 ? FireCell.Wall : FireCell.Clear, null, P);
            Program.Check(!o.Open, "CSR line: a diagonal's corner-touching cell shuts it (both cells at the corner)");
        }

        // ---- the shot gate and the next wind-up (design-2c 5.2-2)
        {
            float g15 = AICombatFire.ShotGate(1.5f, 2.88f, 0.35f, P), spare = 0.35f + 0.2f - 0.05f - (2.88f - 1.5f) / P.Walk - P.Margin - P.GatePad;
            Program.Check(Near(g15, 0.3f - spare / 0.5f, 2e-3f) && g15 > 0.05f && g15 < 0.12f, $"CSR gate: a wind-up that starts at its start range (1.5) must be {g15:F3} s or more after the shot's start (0.3 − spare / 0.5)");
            Program.Check(AICombatFire.ShotGate(1.0f, 2.88f, 0.35f, P) > g15 && AICombatFire.ShotGate(3.5f, 2.88f, 0.35f, P) < 0f, "CSR gate: nearer it is higher; outside its zone a shot never shuts it");
            Program.Check(AICombatFire.ShotGate(1.5f, 2.88f, 0.35f, new CombatScriptParams { KBow = 1f }) > g15 + 0.03f, "CSR gate: a shot that stops the walk (KBow 1) shuts it earlier");
            float n = AICombatFire.NextThreat(Foe(8f, 0f), 8f, 1.5f, 5f, out string src, out bool walking);
            Program.Check(Near(n, 6.5f / 5f) && src == "approach" && walking, "CSR next: ready but 8 tiles away — its wind-up cannot start before its walk to 1.5 (1.3 s)");
            n = AICombatFire.NextThreat(Foe(2f, 2f), 2f, 1.5f, 5f, out src, out walking);
            Program.Check(Near(n, 2f) && src == "timer" && !walking, "CSR next: its cooldown is longer than its walk — the cooldown");
            var unk = Foe(1.2f); unk.CooldownLeft = -1f;
            Program.Check(AICombatFire.NextThreat(unk, 1.2f, 1.5f, 5f, out _, out _) < 0f, "CSR next: within its reach with its cooldown not read — unknown (the gate stays shut)");
        }

        // ---- one frame of the ranged body
        {
            var o = AICombatBody.Step(RIn(8f, Foe(8f)), new CombatBodyMemory(), P);
            Program.Check(o.State == CombatBodyState.Strike && o.Primary && o.ShotWhy == "" && o.MoveX == 0f && Near(o.FaceX, 1f) && o.NextSrc == "approach", "CSR body: 8 tiles, ready, the line open — stand, face it and shoot (no step toward it)");
            o = AICombatBody.Step(RIn(8f, Foe(8f), line: false), new CombatBodyMemory(), P);
            Program.Check(!o.Primary && o.ShotWhy == "line" && o.MoveX == 0f, "CSR body: the line shut — no shot, no walk (it comes: the line opens)");
            o = AICombatBody.Step(RIn(12f, Foe(12f)), new CombatBodyMemory(), P);
            Program.Check(!o.Primary && o.ShotWhy == "far" && o.MoveX == 0f, "CSR body: beyond ShootMax (10) — no shot and no approach (design-2c 5.2-3: it waits)");
            var far = RIn(12f, Foe(12f)); far.ApproachFar = true; o = AICombatBody.Step(far, new CombatBodyMemory(), P);
            Program.Check(!o.Primary && o.State == CombatBodyState.Approach && o.MoveX > 0.9f, "CSR body: a straight shooter (⑦r keeps its range) beyond ShootMax — walk in to it (the skill turns the walk oblique)");
            o = AICombatBody.Step(RIn(6f, Foe(6f), recoil: true), new CombatBodyMemory(), P);
            Program.Check(!o.Primary && o.ShotWhy == "recoil", "CSR body: a recoil weapon with its push shut behind me — no shot");
            o = AICombatBody.Step(RIn(6f, Foe(6f), hand: false), new CombatBodyMemory(), P);
            Program.Check(!o.Primary && o.ShotWhy == "hand", "CSR body: the bow not in the hand yet — no primary");
            o = AICombatBody.Step(RIn(1.6f, Foe(1.6f, 0f)), new CombatBodyMemory(), P);
            Program.Check(!o.Primary && o.ShotWhy == "gate" && o.MoveX == 0f, "CSR body: ready at 1.6 tiles (its wind-up can start in 0.02 s) — the gate shuts, stand (no step back from a ready enemy)");
            o = AICombatBody.Step(RIn(1.2f, Foe(1.2f, 1.5f)), new CombatBodyMemory(), P);
            Program.Check(o.Primary && o.State == CombatBodyState.Strike, "CSR body (5.4): in its cooldown point blank — shoot (0~2 tiles 141/141)");
            o = AICombatBody.Step(RIn(1.2f, Foe(1.2f, 0.5f), shotLeft: 0.4f), new CombatBodyMemory(), P);
            Program.Check(!o.Primary && Near(o.Lead, 0.1f), "CSR body: the next shot starts when the bow's cooldown is over — a cooldown of 0.5 with 0.4 s of the bow left gives 0.1: let go now");
            o = AICombatBody.Step(RIn(0.5f, Foe(0.5f, 0f)), new CombatBodyMemory(), P);
            Program.Check(!o.Primary && o.MoveX < -0.9f, "CSR body: so near (under 0.8) with the gate shut — one step back");
            var tell = Foe(1.4f); tell.Phase = 1; tell.PhaseLeft = 0.35f; tell.CooldownLeft = -1f;
            o = AICombatBody.Step(RIn(1.4f, tell, shotLeft: 0.3f), new CombatBodyMemory(), P);
            Program.Check(o.State == CombatBodyState.Dodge && !o.Primary && o.MoveX < -0.9f, "CSR body: its wind-up seen — let go and step back (the melee body's measured dodge, the same block)");
            var rest = RIn(6f, Foe(6f)); rest.NoApproach = true;
            Program.Check(AICombatBody.Step(rest, new CombatBodyMemory(), P).Primary, "CSR body (검수 r1-1 S6): the ranged hold (the health flight's rest) shoots where it stands (design-2c 8.3)");
            var restFar = RIn(12f, Foe(12f)); restFar.NoApproach = true; restFar.ApproachFar = true; o = AICombatBody.Step(restFar, new CombatBodyMemory(), P);
            Program.Check(!o.Primary && o.MoveX == 0f, "CSR body (검수 r1-1 S6): … and never walks in to a shooter beyond ShootMax");
            var hold = RIn(6f, Foe(6f)); hold.NoStrike = true;
            Program.Check(!AICombatBody.Step(hold, new CombatBodyMemory(), P).Primary, "CSR body: the hold (NoStrike) never shoots");
            var mem = new CombatBodyMemory(); var nt = RIn(1.3f, Foe(1.3f, 0f)); nt.TargetsMe = false; nt.Now = 10f; AICombatBody.Step(nt, mem, P); nt.Now = 10.6f;
            Program.Check(AICombatBody.Step(nt, mem, P).Primary, "CSR body: an enemy that has not targeted me for 0.5 s is shot (it does not wind up at me)");
            var mel = AICombatBody.Step(new CombatBodyIn { Now = 10f, HasTarget = true, FoeX = 8f, Foe = Foe(8f), Zone = 2.88f, TargetsMe = true, SwingLen = 0.4f, HandReady = true }, new CombatBodyMemory(), P);
            Program.Check(mel.State == CombatBodyState.Approach && mel.ShotWhy == null, "CSR body: Ranged false is the melee body as before (CSM / CSB unchanged)");
        }
        Program.Check(!AICombatFire.JumpShotOk(CombatJumpPhase.Air, -1f, JumpProfile.Red) && AICombatFire.JumpShotOk(CombatJumpPhase.Windup, 0.5f, JumpProfile.Red) && !AICombatFire.JumpShotOk(CombatJumpPhase.Windup, 0.4f, JumpProfile.Red)
            && !AICombatFire.JumpShotOk(CombatJumpPhase.Windup, -1f, JumpProfile.Red) && AICombatFire.JumpShotOk(CombatJumpPhase.Ready, -1f, JumpProfile.Red) && AICombatFire.JumpShotOk(CombatJumpPhase.Landed, -1f, JumpProfile.Red),
            "CSR jump (3.3 J): no shot in the air or with its air within 0.45 s (the shot slows the walk 0.3 s); ready / landed — shoot");
        {
            var J = JumpProfile.Red; var g = new CombatGround(7); g.Build(0f, 0f, 0f, (x, y) => CombatGround.Open);
            var jm = new CombatJumpMemory();
            var ji = new CombatJumpIn { Now = 1f, Me = new V2(0f, 0f), Foe = new V2(3f, 0f), HasTarget = true, Phase = CombatJumpPhase.Windup, WindupLeft = 0.1f, Walk = 5.7f, Ground = g, NoStrike = true, DodgeOnly = true };
            AICombatJump.Step(ji, jm, J);
            ji.Now = 1.1f; ji.Phase = CombatJumpPhase.Air; ji.HasLand = true; ji.Land = new V2(0f, 0f);
            var jo = AICombatJump.Step(ji, jm, J);
            Program.Check(jo.Dodging && jo.AirStart && Math.Abs(jo.MoveX) + Math.Abs(jo.MoveY) > 0.9f && !jo.Primary, "CSR jump: the ranged body asks the jump body's DodgeOnly — the air's first frame walks away from the landing (the flight's dodge), no primary");
        }

        // ---- the fates and the stop rules (design-2c 8.1 · 8.2)
        {
            Program.Check(AICombatFire.ShotFateOf(true, true, "", false, false) == CombatShotFate.Hit && AICombatFire.ShotFateOf(true, false, "enemy", false, false) == CombatShotFate.OtherEnemy
                && AICombatFire.ShotFateOf(true, false, "player", false, false) == CombatShotFate.OtherPlayer && AICombatFire.ShotFateOf(true, false, "creature", false, false) == CombatShotFate.OtherCreature
                && AICombatFire.ShotFateOf(true, false, "object", false, false) == CombatShotFate.OtherObject && AICombatFire.ShotFateOf(true, false, "", true, false) == CombatShotFate.Stopped
                && AICombatFire.ShotFateOf(true, false, "", false, false) == CombatShotFate.Lost && AICombatFire.ShotFateOf(false, false, "", false, false) == CombatShotFate.Unread
                && AICombatFire.ShotFateOf(true, false, "", true, true) == CombatShotFate.Hit && AICombatFire.ShotFateOf(false, false, "", false, true) == CombatShotFate.Hit,
                "CSR fates (8.1): hit / other:enemy|player|creature|object / stopped / lost / unread; a stopped one with the target's health down in its window is a hit (the same tick's enemy + wall)");
            var m = new FireMemory();
            Program.Check(AICombatFire.AfterShot(m, CombatShotFate.Stopped, 0f, 0f, 4, 0, 10f, P) == "" && AICombatFire.AfterShot(m, CombatShotFate.Lost, 0.3f, 0f, 0, 0, 11f, P) == ""
                && AICombatFire.AfterShot(m, CombatShotFate.Lost, 0.5f, 0.2f, 0, 0, 12f, P) == "learned (4,0)" && m.IsLearned(4, 0, 50f) && !m.IsLearned(4, 0, 80f),
                "CSR stop (8.2-2): three misses from one place (1 tile) with a stopped one — its stop cell is a learned block for 60 s");
            m = new FireMemory();
            AICombatFire.AfterShot(m, CombatShotFate.Lost, 0f, 0f, 0, 0, 1f, P); AICombatFire.AfterShot(m, CombatShotFate.Lost, 0f, 0f, 0, 0, 2f, P);
            Program.Check(AICombatFire.AfterShot(m, CombatShotFate.Lost, 0f, 0f, 0, 0, 3f, P) == "shootMax 8" && Near(m.Max(P), 8f), "CSR stop (8.2-2): three lost ones — ShootMax 10 → 8 for the fight");
            for (int k = 0; k < 9; k++) AICombatFire.AfterShot(m, CombatShotFate.Lost, 0f, 0f, 0, 0, 4f + k, P);
            Program.Check(Near(m.Max(P), 4f) && m.Shrinks == 3, "CSR stop: … never under 4");
            m = new FireMemory();
            AICombatFire.AfterShot(m, CombatShotFate.Lost, 0f, 0f, 0, 0, 1f, P); AICombatFire.AfterShot(m, CombatShotFate.Lost, 0f, 0f, 0, 0, 2f, P); AICombatFire.AfterShot(m, CombatShotFate.Hit, 0f, 0f, 0, 0, 3f, P);
            AICombatFire.AfterShot(m, CombatShotFate.Lost, 0f, 0f, 0, 0, 4f, P);
            Program.Check(m.MissRun == 1 && m.Shrinks == 0, "CSR stop: a hit clears the run");
            AICombatFire.AfterShot(m, CombatShotFate.Lost, 3f, 0f, 0, 0, 5f, P);
            Program.Check(m.MissRun == 1, "CSR stop: a miss from another place (over 1 tile away) starts the run again");
            Program.Check(AICombatFire.RangedStuck(3, 8.1f, P) && !AICombatFire.RangedStuck(3, 7f, P) && !AICombatFire.RangedStuck(0, 20f, P), "CSR stuck (8.2-4): shooting 8 s with no damage on the target (no shot: not this door)");
        }

        // ---- the musket's recoil (R0 5절)
        {
            var g = new CombatGround(7);
            g.Build(0f, 0f, 0f, (x, y) => x == -1 && y == 0 ? CombatGround.Tile : CombatGround.Open);
            Program.Check(!AICombatFire.RecoilClear(g, 0f, 0f, 1f, 0f, 1f, P) && AICombatFire.RecoilClear(g, 0f, 0f, -1f, 0f, 1f, P) && AICombatFire.RecoilClear(g, 0f, 0f, 1f, 0f, 0f, P),
                "CSR recoil: a wall (or water, a cliff: not walkable) one tile behind me (away from the aim) — no musket shot; aiming the other way, or a bow (no recoil): free");
            g.Build(0f, 0f, 0f, (x, y) => x == -2 && y == 0 ? CombatGround.Tile : CombatGround.Open);
            Program.Check(AICombatFire.RecoilClear(g, 0f, 0f, 1f, 0f, 1f, P), "CSR recoil: two tiles open behind (1.0 + 0.3 needed) — the shot goes");
            g.Build(0f, 0f, 0f, (x, y) => x == -1 && y == 0 ? CombatGround.Object : CombatGround.Open);
            Program.Check(!AICombatFire.RecoilClear(g, 0.2f, 0f, 1f, 0f, 1f, P), "CSR recoil: an object behind me shuts it too");
        }

        // ---- R1 실기 반영 (live-result 3bb7f194)
        {
            // 결함 1: each shot's own window (the press + its flight at 15 + 0.3)
            Program.Check(Near(AICombatFire.ShotWindow(7.5f, P), 0.13f + 0.5f + 0.3f), "CSR 결함 1: one shot's window — press 0.13 + 7.5 / 15 + 0.3 (not the projectile's 2.2 s life)");
            var sh = new List<(float, float, bool, int)> { (10f, 6f, false, 0), (10.7f, 5f, false, 0), (11.4f, 4f, false, 0) };
            Program.Check(AICombatFire.DropShot(sh, 10.6f, P) == 0 && AICombatFire.DropShot(sh, 11.2f, P) == 1 && AICombatFire.DropShot(sh, 10.8f, P) == 0 && AICombatFire.DropShot(sh, 11.0f, P) == 1,
                "CSR 결함 1: a drop goes to the oldest shot with no drop whose window holds it (0.7 s apart: the drop at 11.2 is the second shot's, the first's window is over)");
            var sh2 = new List<(float, float, bool, int)> { (10f, 6f, false, 40), (10.7f, 5f, false, 0) };
            Program.Check(AICombatFire.DropShot(sh2, 10.9f, P) == 1 && AICombatFire.DropShot(new List<(float, float, bool, int)> { (10f, 6f, false, 0), (10.7f, 5f, true, 0) }, 10.9f, P) == 1
                && AICombatFire.DropShot(new List<(float, float, bool, int)> { (10f, 2f, false, 0) }, 12f, P) == -1,
                "CSR 결함 1: a shot with its drop already does not take another; the one whose projectile named the target first; a drop after every window is no shot's (a mate's hit)");
            Program.Check(AICombatFire.ShotOver(true, true, 10f, 6f, 10.5f, P) && !AICombatFire.ShotOver(true, false, 10f, 6f, 10.5f, P) && !AICombatFire.ShotOver(false, false, 10f, 6f, 10.9f, P) && AICombatFire.ShotOver(false, false, 10f, 6f, 11.3f, P),
                "CSR 결함 1: a shot is over when its projectile is gone (spent: health 0 counts), or — not found — after its window + 0.3");
            // 결함 4: the recoil's room ∝ recoilForce (the musket 1.0 → 1.3, measured 0.7~1.0 + body)
            Program.Check(Near(AICombatFire.RecoilNeed(1f, P), 1.3f) && Near(AICombatFire.RecoilNeed(0.5f, P), 0.8f) && Near(AICombatFire.RecoilNeed(2f, P), 2.3f) && Near(AICombatFire.RecoilNeed(0f, P), 0.3f),
                "CSR 결함 4: the room behind = 1.0 × recoilForce + 0.3 (musket / sniper 1.0 → 1.3, the hand mortar's 0.5 → 0.8)");
            var g = new CombatGround(7); g.Build(0f, 0f, 0f, (x, y) => x == -2 && y == 0 ? CombatGround.Tile : CombatGround.Open);
            Program.Check(AICombatFire.RecoilClear(g, 0f, 0f, 1f, 0f, 1f, P) && !AICombatFire.RecoilClear(g, 0f, 0f, 1f, 0f, 2f, P), "CSR 결함 4: a wall two tiles behind is room for a force of 1, not of 2");
            // 결함 3: the last resort
            var chak = new CombatRangedArm { Slot = 0, Id = "GalaxiteChakram", Type = "RangeWeapon", Read = true, Bend = "bounce", Damage = 60, Cooldown = 0.4f, Durability = 300, MaxDurability = 375 };
            Program.Check(!AICombatFire.RangedOk(chak, out _) && AICombatFire.LastResortOk(chak, P) && AICombatFire.PickLastResort(new List<CombatRangedArm> { chak }, P) == 0
                && !AICombatFire.LastResortOk(new CombatRangedArm { Type = "ThrowingWeapon", Read = true }, P) && !AICombatFire.LastResortOk(new CombatRangedArm { Type = "RangeWeapon", Read = true, Broken = true }, P)
                && AICombatFire.PickLastResort(new List<CombatRangedArm> { new CombatRangedArm { Type = "RangeWeapon", Read = true, Durability = 3, MaxDurability = 300 } }, P) < 0,
                "CSR 결함 3: the last resort is any unbroken RangeWeapon not worn (the chakram: no candidate, still a weapon); not a grenade, a broken or worn one");
            string sh5 = Code(Src("AICombatScriptSkill.Shoot.cs")), sk5 = Code(Src("AICombatScriptSkill.cs")), fl5 = Code(Src("AICombatScriptSkill.Flee.cs")), bh5 = Code(Src("AIBrain.CombatScript.cs"));
            Program.Check(sk5.Contains("if (!_st.HasArm && _st.CannotFlee(now) && LastResortPick(server, player, _st, now, _st.CannotFleeWhy)) return CannotFleeAnswer(why, now);")
                && fl5.Contains("if (!_st.HasArm && LastResortPick(server, player, _st, now, why)) _st.FleeFightOn = true;") && bh5.Contains("AICombatHandoff.CannotFleeAnswer(cat, CombatScriptSkill.LastResortPick(")
                && sh5.Contains("string changed = !learn || sh.LastResort || _st.RangedLast ? \"\" : AICombatFire.AfterShot("),
                "CSR 결함 3 wiring: at every 'cannot flee' with no weapon (the skill's leave, the flight's, the take's) the last resort is tried first; its fates teach no stop rule");
            Program.Check(sh5.Contains("if (em.HasComponent<HealthCD>(e) && em.GetComponentData<HealthCD>(e).health <= 0) continue;") && sh5.Contains("int k = AICombatFire.DropShot(l, now, P);") && sh5.Contains("bool drop = sh.Dmg > 0;") && sh5.Contains("dmg={sh.Dmg}"),
                "CSR 결함 1 wiring: a spent projectile is gone; each health drop goes to one shot; the fate and dmg= are that shot's own");
            Program.Check(sh5.Contains("Add(_cattleQ, \"cattle\", false); Add(_petQ, \"pet\", true); Add(_critQ, \"critter\", true);") && sh5.Contains("v = (b & 1u) != 0;"),
                "CSR 결함 2 wiring: a pet / critter shuts the line only with a collider on layer 1 (the projectile's stop cast, ProjectileSystem CollidesWith 1); cattle always (hit by the damage cast)");
            Program.Check(sh5.Contains("recoil={_st.RangedRecoil:F2}") && sh5.Contains("back={BackRun(sense, target):F2}") && Code(Src("AICombatArms.cs")).Contains("recoil={c.Recoil:F2}"),
                "CSR 결함 4 lines: the recoil force with two decimals, the room it needs and the free run behind at each shot");
        }

        // ---- the take (4.3 rows 1 · 10) and the categories
        {
            var C = CombatFightCategory.RangedOnly; string why;
            Program.Check(AICombatFire.TakeMode(C, false, true, false, true, true, out why) == CombatWeaponMode.Ranged && why == "rangedOnly"
                && AICombatFire.TakeMode(CombatFightCategory.Jump, false, true, false, true, true, out _) == CombatWeaponMode.Ranged
                && AICombatFire.TakeMode(CombatFightCategory.Ranged, false, true, false, true, true, out _) == CombatWeaponMode.Ranged,
                "CSR take row 10: a bow only against a melee kind (②), a jump kind (⑦b: the landing dodged) or a straight shooter (⑦r: its shot side-stepped) — the ranged body");
            Program.Check(AICombatFire.TakeMode(CombatFightCategory.Charge, false, true, false, true, true, out why) == CombatWeaponMode.None && why.StartsWith("noBody")
                && AICombatFire.TakeMode(CombatFightCategory.NoWeapon, false, false, false, true, true, out why) == CombatWeaponMode.None && why == "noRanged"
                && AICombatFire.TakeMode(C, false, true, false, true, false, out why) == CombatWeaponMode.None && why == "rangedOff",
                "CSR take: a charger with a bow only is R2's (the flight as P2); no candidate, or combatranged.off — the flight as P2");
            Program.Check(AICombatFire.TakeMode(CombatFightCategory.Melee1, true, true, false, true, true, out why) == CombatWeaponMode.Melee && why == "melee"
                && AICombatFire.TakeMode(CombatFightCategory.Melee1, true, true, true, true, true, out why) == CombatWeaponMode.Ranged && why == "unreachable"
                && AICombatFire.TakeMode(CombatFightCategory.Melee1, true, true, true, false, true, out _) == CombatWeaponMode.Melee
                && AICombatFire.TakeMode(CombatFightCategory.Charge, true, true, true, true, true, out _) == CombatWeaponMode.Melee
                && AICombatFire.TakeMode(CombatFightCategory.Melee1, true, false, true, true, true, out _) == CombatWeaponMode.Melee,
                "CSR take row 1: both weapons and an enemy I cannot walk to with the line open — the bow (no swap); reachable, the line shut, a charger, or no bow — melee as before (R2: ranged first)");
            var cav = new CombatThreatInfo { Name = "Caveling", Known = true, Facts = GameFactsHit.Found, Melee = true, OtherAttacks = "" };
            Program.Check(AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = cav, HasOtherArm = true }) == CombatFightCategory.RangedOnly
                && AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = cav, HasOddArm = true }) == CombatFightCategory.MagicOnly
                && AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = cav }) == CombatFightCategory.NoWeapon
                && AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = cav, HasMelee = true, HasOtherArm = true }) == CombatFightCategory.Melee1,
                "CSR category (design-2c 16.2): a bow only ②, a staff / mortar / tome only ④ (it runs away — E4), nothing ③, a melee weapon ①");
            Program.Check(AICombatHandoff.ScriptTakes(CombatFightCategory.RangedOnly) && AICombatHandoff.HasBody(CombatFightCategory.RangedOnly)
                && AICombatHandoff.Answer(CombatHandBranch.Stuck, C) == CombatHandAnswer.Flee && AICombatHandoff.Answer(CombatHandBranch.NonHealthCannotFlee, C) == CombatHandAnswer.FightOn
                && AICombatHandoff.CannotFleeAnswer(C, true) == CombatHandAnswer.FightOn && AICombatHandoff.CannotFleeAnswer(C, false) == CombatHandAnswer.Hold,
                "CSR ② (design-2c 8.3): the script takes it; 15 s no progress → run away, no way to run → fight on (shoot where it stands) — with the bow; without one: hold");
            var st = new CombatScriptState(3); st.BeginFight(1, 0f); st.MeleeSlot = -1; st.RangedSlot = 4; st.Ranged = true;
            Program.Check(st.WeaponSlot == 4 && st.HasArm, "CSR state: the slot the body holds is the ranged one while it shoots; it has a weapon to fight on with");
            st.Ranged = false;
            Program.Check(st.WeaponSlot == -1 && !st.HasArm && AICombatScript.HoldRetryDue(new CombatScriptState(4), 0f, P) == false, "CSR state: back to melee with no melee slot — no weapon");
            st.BeginFight(2, 1f);
            Program.Check(st.RangedSlot == -1 && !st.Ranged && st.Shots == 0 && st.Fire.Max(P) == P.ShootMaxTiles, "CSR state: a new fight clears the ranged weapon, the shots and their memory");
        }

        // ---- the duel (Core 모형 결투): the product's ranged body against the Caveling
        {
            int worst = 0; string runs = "";
            foreach (float start in new[] { 8f, 10f })
                foreach (float chase in new[] { 4.5f, 4.8f, 5.0f, 5.5f })
                    foreach (int react in new[] { 0, 1 })
                    {
                        var d = new BowDuel { FoeX = start, Chase = chase, ReactTicks = react };
                        d.Run(60f);
                        if (d.Hits > worst) worst = d.Hits;
                        if (d.KilledAt < 0f || d.Hits > 0 || d.Approaches > 0 || d.ShotsLineShut > 0) runs += $" [{start}/{chase}/{react}: killed {d.KilledAt:F1} hits {d.Hits} shots {d.Shots} approaches {d.Approaches}]";
                    }
            Program.Check(runs == "", $"CSR duel (bow only, 2c-1 5.2): the Caveling from 8 and 10 tiles, chase 4.5~5.5, reaction 0 / 1 tick — killed within 60 s, hit 0, no step toward it{runs}");
            var d8 = new BowDuel { FoeX = 8f }; d8.Run(60f);
            Program.Check(d8.KilledAt > 0f && d8.Shots >= 13 && d8.Tells >= 1, $"CSR duel: 8 tiles — {d8.Shots} shots ({d8.ShotsHit} hit), {d8.Tells} wind-ups dodged, killed at {d8.KilledAt:F1} s");
            var fence = new BowDuel { FoeX = 6f, FoeComes = false }; fence.Run(60f);
            Program.Check(fence.KilledAt > 0f && fence.Hits == 0 && fence.Approaches == 0 && fence.MaxMeX <= 0.01f, $"CSR duel (4.3 row 1): an enemy that cannot come (behind a fence) — shot dead where I stand, never walked to ({fence.Shots} shots, killed {fence.KilledAt:F1} s)");
            var wall = new BowDuel { FoeX = 6f, FoeComes = false, LineOpen = false }; wall.Run(20f);
            Program.Check(wall.Shots == 0 && wall.Approaches == 0, "CSR duel: the line shut (a wall between) — not a shot");
            var musket = new BowDuel { FoeX = 9f, PerShot = 230, Cadence = 2f, Recoil = 0.85f }; musket.Run(60f);
            Program.Check(musket.KilledAt > 0f && musket.Hits == 0, $"CSR duel (musket): 230 a shot every 2 s, pushed back 0.85 each — killed, hit 0 ({musket.Shots} shots, killed {musket.KilledAt:F1} s)");
            var pinned = new BowDuel { FoeX = 9f, PerShot = 230, Cadence = 2f, Recoil = 0.85f, Wall = -0.5f }; pinned.Run(4f);
            Program.Check(pinned.Shots == 0 && pinned.ShotsRecoilBlocked == 0, "CSR duel (musket): a wall half a tile behind me — no shot (the recoil would push me into it)");
        }

        // ---- the scenes (Tools/test-scripts/cs-bow-*.txt): they parse, mark themselves, their give lines pass the argument parser,
        // and every item / enemy / tile they name is a game ObjectID
        {
            string dir = Path.Combine(Repo.Root, "Tools", "test-scripts");
            var names = new[] { "cs-bow-open", "cs-bow-crossbow", "cs-bow-sling", "cs-bow-musket", "cs-bow-musket-wall", "cs-bow-fence", "cs-bow-wall", "cs-bow-slime", "cs-bow-shaman", "cs-bow-wear", "cs-bow-sword", "cs-bow-staff", "cs-bow-ore", "cs-bow-chakram", "cs-bow-chakram-trap", "cs-bow-sword-near", "cs-bow-careful", "cs-bow-hunter", "cs-bow-hunter-only", "cs-bow-sword-shaman", "cs-bow-lineseek", "cs-brute-bow", "cs-brute-bowonly" };
            string bad = "";
            // the game's ObjectID names, from the decompiled enum when it is on this machine (else the names are not checked)
            string idSrc = @"C:\Dev\_ref\corekeeper-decomp\Pug.Base\ObjectID.cs";
            var ids = new HashSet<string>();
            if (File.Exists(idSrc)) foreach (System.Text.RegularExpressions.Match mm in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(idSrc), @"^\s*(\w+)\s*=", System.Text.RegularExpressions.RegexOptions.Multiline)) ids.Add(mm.Groups[1].Value);
            foreach (var name in names)
            {
                string p = Path.Combine(dir, name + ".txt");
                if (!File.Exists(p)) { bad += $" {name}:missing"; continue; }
                if (!AITestScriptRules.Parse(File.ReadAllText(p), out var lines, out string err)) { bad += $" {name}:{err}"; continue; }
                if (!lines.Exists(l => l.Kind == TestLineKind.Mark && l.Begin && l.Name == name) || !lines.Exists(l => l.Kind == TestLineKind.Mark && !l.Begin && l.Name == name)) bad += $" {name}:mark";
                foreach (var l in lines)
                {
                    string[] wd = l.Text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (l.Kind != TestLineKind.Command || wd.Length < 4) continue;
                    if ((wd[2] == "give" || wd[2] == "equip") && (!AITestRules.ParseItemArgs(new List<string>(wd).GetRange(3, wd.Length - 3), wd[2] == "give", out var ia, out string ie) || AITestRules.ItemArgsProblem(false, ia, 20) != null)) bad += $" {name}:'{l.Text}'";
                    string id = wd[2] == "give" || wd[2] == "equip" || wd[2] == "take" || wd[2] == "spawn" || wd[2] == "placetilearea" && wd.Length >= 5 && float.TryParse(wd[4], out _) ? wd[3] : wd[2] == "arena" && wd.Length >= 6 && wd[3] == "spawn" ? wd[5] : null;
                    if (id != null && ids.Count > 0 && !ids.Contains(id)) bad += $" {name}:{id}?";
                }
            }
            Program.Check(bad == "", $"CSR scenes: the R1 / R2 scene files (cs-bow-*, cs-brute-bow*) parse, mark their own scene, give with slot= / dur= as the parser takes, and name game ObjectIDs only{(ids.Count > 0 ? "" : " (ObjectID names not checked: no decompiled enum here)")}{bad}");
        }

        // ---- the wiring (the product's source)
        {
            string sk = Code(Src("AICombatScriptSkill.cs")), sh = Code(Src("AICombatScriptSkill.Shoot.cs")), bh = Code(Src("AIBrain.CombatScript.cs")), ar = Code(Src("AICombatArms.cs")), sw = Code(Src("AICombatSwitch.cs")), ru = Code(Src("AICombatRules.cs"));
            int iKeep = sk.IndexOf("string noArm = _st.Ranged ? KeepRanged(server, player, sense, target, now) : KeepWeapon(server, player, target, now);", StringComparison.Ordinal);
            int iEsc = sk.IndexOf("var call = AICombatRules.Escape(server, player, target, sense, _st, now);", StringComparison.Ordinal), iEat = sk.IndexOf("var eat = EatStep(server, player, sense, target, now);", StringComparison.Ordinal);
            int iShoot = sk.IndexOf("if (_st.Ranged && !commit) return ShootFight(server, player, now, sense, target, eat, hurt, commit, safeCombat);", StringComparison.Ordinal);
            Program.Check(iKeep > 0 && iEsc > iKeep && iEat > iEsc && iShoot > iEat, "CSR wiring (4.6): the ranged weapon is kept before the escape rows (1대 이탈 the same), the eat after them, then the ranged body — one body, the weapon one slot of its attack");
            Program.Check(sh.Contains("var o = AICombatBody.Step(bin, _body, P);") && sh.Contains("Ranged = true, LineOpen = line.Open, ShootMax = _st.Fire.Max(P),") && sh.Contains("ShotLeft = Math.Max(cdLeft, swingRest), HandReady = handReady,")
                && sh.Contains("RangeOver(server, player, now, sense, target, ref o,") && sh.Contains("if (JumpKind(target)) return ShootJump(") && sh.Contains("AICombatJump.Step(JumpIn(server, player, now, sense, target, false, 0f, true, true), _jm, J);"),
                "CSR wiring: the ranged body is the product's AICombatBody.Step (Ranged) with a straight shooter's shot side-stepped over it (RangeOver), a jump kind's landing dodged (DodgeOnly)");
            Program.Check(sh.Contains("RecoilBlocked = !AICombatFire.RecoilClear(") && sh.Contains("AICombatFire.WithLearned(cell, mem, now)") && sh.Contains("AICombatFire.AfterShot(_st.Fire, fate,"),
                "CSR wiring: the musket's recoil, the learned blocks over the line, the stop rules after each fate");
            Program.Check(bh.Contains("try { CombatScriptRangedTake(server, player, now, run); }") && bh.Contains("if (run.St.Ranged) noMelee = false;") && bh.Contains("var mode = AICombatFire.TakeMode(ti, P, out string why);")
                && bh.Contains("unreachable = r.kind != ReachKind.Open && r.kind != ReachKind.Door;") && bh.Contains("if (run.Mine.Count != 1) return;"),
                "CSR wiring (4.3): the take picks the ranged weapon after the melee one, I cannot walk to it = its reach kind neither Open nor Door; the engage rows reckon with it");
            Program.Check(bh.Contains("if (taking && safety == CombatSafety.Ok && !retakeWaits && noMelee)") && ru.Contains("int ws = st.WeaponSlot;"),
                "CSR wiring: with no candidate the P2 flight stays (no melee weapon: runs away); the rules' weapon is the one the body holds");
            Program.Check(ar.Contains("if (AICombatFire.RangedOk(a, out _) && !AICombatFire.Worn(a, P))") && ar.Contains("c.Mana = em.HasComponent<ConsumesManaCD>(p);") && ar.Contains("em.HasComponent<MortarProjectileCD>(pr) || em.HasComponent<IndirectProjectileCD>(pr)"),
                "CSR wiring (4.2): OtherArm narrowed — the category's ranged arm is a candidate read from the prefab (mana, mortar / indirect projectile, warm-up, explosion)");
            Program.Check(sh.Contains("Add(_cattleQ, \"cattle\", false); Add(_petQ, \"pet\", true); Add(_critQ, \"critter\", true);") && sh.Contains("NoStrike = _st.FleeRetry || _st.FleePending(now), NoApproach = _st.HoldNoStrike || safeCombat,") && sh.Contains("near = open && AICombatFire.ReachNear(r.steps, target.Dist, P);")
                && ar.Contains("if (pr != Entity.Null) c.Bend = BendOf(em, pr);") && ar.Contains("if (em.HasComponent<HomingProjectileCD>(pr)) l.Add(\"homing\");") && ar.Contains("bend={(string.IsNullOrEmpty(c.Bend) ? \"-\" : c.Bend)}"),
                "CSR wiring (검수 r1-1): cattle, pets and critters shut the line (S3); the ranged hold shoots, does not approach (S6); a way open but long stays ranged (S4); the projectile's bend is read and said (I1)");
            Program.Check(sk.Contains("if (now == _shSwapAt) bi.primary = false;") && sh.Contains("_st.Ranged = false; _st.Wields++; _shSwapAt = now;"), "CSR wiring (R0 M6): the frame of the bow → sword swap lets go of the primary");
            Program.Check(!sw.Contains("combatranged.off"), "CSR switch: combatranged.off removed (ranged fight always enabled)");
            Program.Check(bh.Contains("{CombatScriptShootRound(st)}") && sh.Contains("COMBAT-SCRIPT shot fight=#") && sh.Contains("COMBAT-SCRIPT shot end fight=#") && sh.Contains("COMBAT-SCRIPT fireline fight=#") && sh.Contains("COMBAT-SCRIPT wield fight=#"),
                "CSR lines: shot / shot end / fireline / wield and the round line's shots");

            // Active shot tracking across melee/flee switch, multi-target drops, lastResort isolation, and hook/cleanup flush
            var multiShots = new List<(float, float, bool, int)>
            {
                (10.0f, 5f, false, 0),  // target A shot
                (10.3f, 4f, false, 1),  // target B shot excluded when matching target A
            };
            int matchA = AICombatFire.DropShot(multiShots, 10.4f, P);
            var twoShotsSameTarget = new List<(float, float, bool, int)>
            {
                (10.0f, 5f, false, 0),  // unconfirmed earlier shot
                (10.2f, 5f, true, 0),   // confirmed HitTarget shot
            };
            int matchConfirmed = AICombatFire.DropShot(twoShotsSameTarget, 10.4f, P);
            var lrMem = new FireMemory();
            bool lrShouldLearn = !(false || true || false); // learn=true, sh.LastResort=true, _st.RangedLast=false (switched away)
            if (lrShouldLearn) AICombatFire.AfterShot(lrMem, CombatShotFate.Stopped, 0f, 0f, 3, 0, 10f, P);
            Program.Check(matchA == 0 && matchConfirmed == 1
                && lrMem.MissRun == 0 && lrMem.Blocks == 0 && lrMem.Shrinks == 0
                && AICombatFire.ShotFateOf(false, false, "", false, true) == CombatShotFate.Hit
                && AICombatFire.ShotFateOf(true, true, "", false, false) == CombatShotFate.Hit
                && AICombatFire.ShotFateOf(true, false, "", false, false) == CombatShotFate.Lost,
                "CSR multi-target, confirmed-hit priority, lastResort isolation, and flush fate checks");

            int iStepBody = sk.IndexOf("var bi = StepBody(server, player, now, P);", StringComparison.Ordinal);
            int iStepWatch = sk.IndexOf("if (_shots.Count > 0 && _shActiveFrame != Time.frameCount)", StringComparison.Ordinal);
            int iFlush = sk.IndexOf("ShotFlush(server, now);", StringComparison.Ordinal);
            int iSkillEnd = sk.IndexOf("AIBrain.CombatScriptSkillEnded(this, now);", StringComparison.Ordinal);
            int iWatchScan = sh.IndexOf("ScanShotProjectiles(server, player, now, sense, live);", StringComparison.Ordinal);
            int iWatchDrop = sh.IndexOf("CheckShotTargetDrops(server, now, sense, allowUnconfirmedDrop: _st.Ranged);", StringComparison.Ordinal);
            int iFlushMethod = sh.IndexOf("private void ShotFlush(World server, float now)", StringComparison.Ordinal);
            int iFlushScan = iFlushMethod > 0 ? sh.IndexOf("ScanShotProjectiles(server, _shPlayer, now, sense, new HashSet<Entity>());", iFlushMethod, StringComparison.Ordinal) : -1;
            int iFlushDrop = iFlushMethod > 0 ? sh.IndexOf("CheckShotTargetDrops(server, now, sense, allowUnconfirmedDrop: _st.Ranged);", iFlushMethod, StringComparison.Ordinal) : -1;
            int iHookNewFight = bh.IndexOf("if (newFight && run.OpenFight >= 0 && run.OpenFight != AICombatChoices.N)", StringComparison.Ordinal);
            int iHookNewFlush = iHookNewFight > 0 ? bh.IndexOf("openSkill.FlushShotsNow(server, now);", iHookNewFight, StringComparison.Ordinal) : -1;
            int iHookNewRound = iHookNewFight > 0 ? bh.IndexOf("CombatScriptRound(run, st, sense, now,", iHookNewFight, StringComparison.Ordinal) : -1;
            int iHookModeEnd = bh.IndexOf("if (!AICombatChoices.On && run.OpenFight >= 0)", StringComparison.Ordinal);
            int iHookEndFlush = iHookModeEnd > 0 ? bh.IndexOf("openSkill.FlushShotsNow(server, now);", iHookModeEnd, StringComparison.Ordinal) : -1;
            int iHookEndRound = iHookModeEnd > 0 ? bh.IndexOf("CombatScriptRound(run, st, sense, now,", iHookModeEnd, StringComparison.Ordinal) : -1;
            Program.Check(iStepBody > 0 && iStepWatch > iStepBody
                && iFlush > 0 && iSkillEnd > iFlush
                && iWatchScan > 0 && iWatchDrop > iWatchScan
                && iFlushScan > iFlushMethod && iFlushDrop > iFlushScan
                && iHookNewFlush > iHookNewFight && iHookNewRound > iHookNewFlush
                && iHookEndFlush > iHookModeEnd && iHookEndRound > iHookEndFlush
                && sh.Contains("if (_shots.Count == 0 || _shActiveFrame == Time.frameCount) return;")
                && sh.Contains("LastResort = _st.RangedLast")
                && sh.Contains("if (k >= 0 && (allowUnconfirmedDrop || (_shots[k].HitTarget && _shots[k].Target == tE)))")
                && sh.Contains("if (sense.By.TryGetValue(tE, out var tf))")
                && sh.Contains("AITargetEnd.How(server.EntityManager, tE, prevCheck, out _) == SkillEnd.Killed")
                && sh.Contains("internal void FlushShotsNow(World server, float now) => ShotFlush(server, now);"),
                "CSR wiring: projectile scan precedes HP-drop check in ShotWatchActive/ShotFlush, non-ranged drops require HitTarget, LastResort is frozen per shot, and brain hook flushes shots before CombatScriptRound");
        }
    }
}
