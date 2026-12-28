// CMT: 전투 스크립트 2d-1a (2026-11-19; design-2d.md 개정 2, 4.10) — the charge body (Core/AICombatCommit.cs) and its wiring.
// What is checked:
//   1 the safety valve: MushroomBrute 1:1 with CommitKnown passes; an unknown charge, other charging kinds,
//     a charging kind that also swings, a boss → refused; the category ⑦a; ScriptTakes(⑦a) only for the charge body's kind
//   2 the weapon branches (제안 2 — no answer, built as recommended): melee → the charge body, bow only → no-melee,
//     nothing → no-weapon (runs away, with the charge dodge on the way)
//   3 the charge duel model (the product's AICombatCommit.Step against a brute that follows the measured numbers): a walled
//     box at 2.0~6.0 tiles → no hit, every swing started in the window, killed; 0.9~2.5 at its anticipation → back first, no
//     hit; a wall on one side → the other side; a 1-tile corridor → forced; open ground → no swing; the 'short of me' filter
//   4 제안 5: while running away (DodgeOnly) the charges are dodged and nothing else is given
//   5 제안 6 (정함, 바뀜): ⑦a FleeRest → Hold (the rest: a window within 3 tiles is struck, a farther one is not),
//     NonHealthCannotFlee → FightOn, Stuck → LetGo
//   6 제안 7 (정함, 바뀜): forced twice → relocate to an open spot (a corridor's room), the charges dodged on the way, the count
//     starts over there; no open spot → NoPlace (the skill runs away); the ≤ 3 unavoidable leave is not used
//   7 제안 14: a capped charging kind's swing at its window value; the seen mean holds window hits only
//   8 the charge flags: the charge call raised while held is dropped at the hand-back
//   9 wiring: the Fight branch, the flight's dodge, the switch (default on), CommitKnown, the lines, the round line
using System;
using System.Collections.Generic;
using System.IO;

public static class CombatCommitTests
{
    static string Src(string name) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");

    static CombatThreatInfo T(string name, bool melee = false, bool jump = false, bool range = false, bool charge = true, bool touch = false, bool boss = false, string other = "charge", bool? commit = null)
        => new CombatThreatInfo { Name = name, Known = true, Melee = melee, Jump = jump, Range = range, Charge = charge, Touch = touch, Boss = boss, Facts = GameFactsHit.Found, OtherAttacks = other, CommitKnown = commit ?? AICombatCommit.Takes(name) };

    // ---- the charge duel model: a brute with the measured numbers (design 2.1), me walking at 5.7 on a tile grid
    public sealed class Duel
    {
        public readonly HashSet<(int, int)> Walls = new HashSet<(int, int)>();
        public V2 Me, B; public float Now;
        public ChargePhase Ph = ChargePhase.Ready; public float PhT, Cd = 1.0f; public V2 Dir = new V2(0f, -1f); public float Run0; public V2 ChargeFrom;
        public int N; public bool ChargeHitMe; public int Hits, Charges, Connected;
        public int Hp = 540; public float PerSwing = 160f; public int Swings, WindowSwings, OffSwings; public float SwingLeft, DmgAt = -1f; public bool KilledSeen; public float KilledAt = -1f;
        public readonly CommitBodyMemory M = new CommitBodyMemory();
        public CommitProfile P = new CommitProfile();
        public CommitMode Mode = CommitMode.Fight;
        public readonly List<CommitBodyOut> Outs = new List<CommitBodyOut>();
        public readonly List<CommitBodyState> States = new List<CommitBodyState>();
        public int Gos, Forced, Relocates, Arrived, NoPlace; public List<string> Picks = new List<string>(); public List<float> GoDirX = new List<float>();
        public bool HurtNow; float _moveSince = -1f; V2 _lastMove;
        public bool BruteWalks = true;
        CombatGround _g = new CombatGround(7); float _gAt = -9f;
        public bool Wall(int x, int y) => Walls.Contains((x, y));
        public CombatGround Ground()
        {
            if (_g.Stale(Me.x, Me.y, Now, 0.25f) || Now - _gAt >= 0.25f) { _g.Build(Me.x, Me.y, Now, (x, y) => Wall(x, y) ? CombatGround.Tile : CombatGround.Open); _gAt = Now; }
            return _g;
        }
        public ChargeView View()
        {
            var v = new ChargeView { phase = Ph, phaseElapsed = PhT, pos = B, dir = Dir, aimAtMe = Ph == ChargePhase.Anticipation || Ph == ChargePhase.Charging, targetKnown = true, capKnown = true, capOff = Ph == ChargePhase.Vulnerable };
            if (Ph == ChargePhase.Vulnerable) v.vulnLeft = Math.Max(0f, AIChargeMath.Vulnerable - PhT);
            if (Ph == ChargePhase.Recover) v.recoverLeft = Math.Max(0f, 1.6f - PhT);
            if (Ph == ChargePhase.Ready) v.cooldownLeft = Math.Max(0f, Cd);
            return v;
        }
        static bool Open(Duel d, V2 p) => !d.Wall(CombatGround.TileOf(p.x), CombatGround.TileOf(p.y));
        // the skill's walk: the straight step, else ±45°, ±90° on the walk map
        V2 WalkDir(V2 want, int alts = 5)
        {
            var g = Ground();
            for (int alt = 0; alt < alts; alt++)
            {
                AICombatScript.Turn(want.x, want.y, alt, out float x, out float y);
                if (g.StepOk(Me.x, Me.y, x, y, 0.7f, out _, out _, out _)) return new V2(x, y);
            }
            return new V2(0f, 0f);
        }
        public void Run(float seconds, float dt = 0.02f)
        {
            float end = Now + seconds;
            while (Now < end && Hp > 0)
            {
                // the body
                var view = View();
                var i = new CommitBodyIn { Now = Now, Me = Me, HasTarget = true, Foe = B, View = view, ChargeN = N, CapOff = view.capOff, Ground = Ground(), HandReady = true, HurtNow = HurtNow, Mode = Mode };
                HurtNow = false;
                var o = AICombatCommit.Step(i, M, P);
                Outs.Add(o); if (States.Count == 0 || States[States.Count - 1] != o.State) States.Add(o.State);
                if (o.ChargeGo) { Gos++; if (o.GoForced) Forced++; Picks.Add(o.GoPick); GoDirX.Add(M.SideDir.x); }
                if (o.RelocateStart || o.RelocateAgain) Relocates++;
                if (o.RelocateArrived) Arrived++;
                if (o.NoPlace) NoPlace++;
                // my swing
                if (SwingLeft > 0f) SwingLeft -= dt;
                if (o.Primary && SwingLeft <= 0f) { SwingLeft = 0.4f; Swings++; if (Ph == ChargePhase.Vulnerable) WindowSwings++; else OffSwings++; DmgAt = Now + 0.2f; }
                if (DmgAt >= 0f && Now >= DmgAt) { DmgAt = -1f; if ((B - Me).Len <= 1.6f) Hp -= Ph == ChargePhase.Vulnerable ? (int)PerSwing : 1; if (Hp <= 0 && KilledAt < 0f) KilledAt = Now; }
                // my walk (start delay 0.05 s; 40 % while a swing runs)
                var want = new V2(o.MoveX, o.MoveY);
                if (want.Len > 1e-3f)
                {
                    if (_lastMove.Len < 1e-3f) _moveSince = Now;
                    if (Now - _moveSince >= 0.05f)
                    {
                        var w = WalkDir(want.Norm, o.DodgeKind == "side" ? 3 : 5);   // as the skill: a side step never turns ±90°
                        float sp = AIChargeMath.Walk * (SwingLeft > 0f ? 0.4f : 1f);
                        var np = Me + w * (sp * dt);
                        if (Open(this, np)) Me = np;
                    }
                }
                _lastMove = want;
                // the brute
                PhT += dt;
                switch (Ph)
                {
                    case ChargePhase.Ready:
                        Cd -= dt;
                        if (BruteWalks && (Me - B).Len > 1.2f) { var nb = B + (Me - B).Norm * (0.5f * dt); if (Open(this, nb)) B = nb; }
                        if (Cd <= 0f) { Ph = ChargePhase.Anticipation; PhT = 0f; N++; Charges++; ChargeHitMe = false; Dir = (Me - B).Norm; }
                        break;
                    case ChargePhase.Anticipation:
                        if (PhT <= AIChargeMath.LockAt) Dir = (Me - B).Norm;
                        if (PhT >= AIChargeMath.Anticipation) { Ph = ChargePhase.Charging; PhT = 0f; Run0 = 0f; ChargeFrom = B; }
                        break;
                    case ChargePhase.Charging:
                        {
                            float r1 = AIChargeMath.Run(PhT);
                            var nb = ChargeFrom + Dir * r1;
                            if ((Me - nb).Len <= AIChargeMath.HitReach) { B = nb; ChargeHitMe = true; Hits++; HurtNow = true; Connected++; Ph = ChargePhase.Vulnerable; PhT = 0f; break; }
                            if (!Open(this, nb + Dir * AIChargeMath.BruteBody)) { Connected++; Ph = ChargePhase.Vulnerable; PhT = 0f; break; }
                            B = nb;
                            if (PhT >= AIChargeMath.MaxRun) { Ph = ChargePhase.Recover; PhT = 0f; }
                        }
                        break;
                    case ChargePhase.Vulnerable:
                        if (PhT >= AIChargeMath.Vulnerable) { Ph = ChargePhase.Ready; PhT = 0f; Cd = 1.0f; }
                        break;
                    case ChargePhase.Recover:
                        if (PhT >= 1.6f) { Ph = ChargePhase.Ready; PhT = 0f; Cd = 1.0f; }
                        break;
                }
                Now += dt;
            }
        }
        public static Duel Box(float meY, float bY = 3f, int half = 7)
        {
            var d = new Duel { Me = new V2(0f, meY), B = new V2(0f, bY) };
            for (int k = -half; k <= half; k++) { d.Walls.Add((k, -half)); d.Walls.Add((k, half)); d.Walls.Add((-half, k)); d.Walls.Add((half, k)); }
            return d;
        }
    }

    // ---- 16: a game whose armour rises at low health (live-4: hp 163 → armour 34, hp 35 → armour 41). The armour the rules
    // read follows the health after a lag (the game's condition sums) and is kept 0.5 s (AICombatRules.MyEffects' cache).
    // The host below does what AITestScript.Host.OneHit does (the wiring check ties the two).
    sealed class OneHitGame : ITestScriptHost
    {
        public int Max = 164, Hp = 164; public Func<int, int, int> ArmorAt; public float Lag = 0.2f;
        public float Now; float _changeAt = -99f; int _armorBefore = -1; int _readArmor = -1; float _readAt = -99f;
        float _ohChangeAt; int _ohLowers; public int Lowers => _ohLowers;
        public readonly List<string> Did = new List<string>();
        readonly CombatScriptParams P = CombatScriptParams.Default;
        int GameArmor() => Now - _changeAt >= Lag || _armorBefore < 0 ? ArmorAt(Hp, Max) : _armorBefore;
        int ReadArmor() { if (_readArmor >= 0 && Now - _readAt < 0.5f) return _readArmor; _readArmor = GameArmor(); _readAt = Now; return _readArmor; }
        CombatHitTaken At(int armor) => AICombatFacts.Taken(new CombatTakenIn { Field = -1, Data = 58, MyMaxHp = Max, Me = new CombatMyEffects { Armor = armor, Read = true } }, P);
        public CombatHitTaken Hit() => At(ReadArmor());
        public CombatHitTaken TrueHit() => At(ArmorAt(Hp, Max));
        public int Sets; void Set(int hp) { _armorBefore = GameArmor(); Hp = hp; _changeAt = Now; Sets++; }
        public bool Command(string text)
        {
            Did.Add(text);
            if (text == "/ai gemini hp onehit MushroomBrute") Set(AITestRules.OneHitHp(Hit(), Max));
            return true;
        }
        public void Mark(bool begin, string name) { }
        public TestWait TpArrived(string member, out string why) { why = null; return TestWait.Met; }
        public int Enemies() => 0;
        public TestWait HpFull(string member, out string why) { why = null; return TestWait.Met; }
        public TestWait OneHit(string member, string kind, bool first, float now, out string why)
        {
            why = null;
            if (first) { _ohChangeAt = now; _ohLowers = 0; }
            int target = AITestRules.OneHitHp(Hit(), Max);
            switch (AITestScriptRules.OneHitSettle(Hp, target, now - _ohChangeAt, _ohLowers))
            {
                case AITestScriptRules.OneHitStep.Met: Did.Add($"settled {Hp}"); return TestWait.Met;
                case AITestScriptRules.OneHitStep.Lower: Did.Add($"lower {Hp}->{target}"); Set(target); _ohLowers++; _ohChangeAt = now; return TestWait.NotYet;
                case AITestScriptRules.OneHitStep.Wait: return TestWait.NotYet;
                default: why = "give up"; return TestWait.Error;
            }
        }
        public void Log(string line) { }
        // the scene's lines, a mod frame every 0.05 s
        public AITestScriptRun Play(string script, float seconds = 20f)
        {
            Program.Check(AITestScriptRules.Parse(script, out var lines, out string err), "CMT 16 (setup) the script parses" + (err != null ? ": " + err : ""));
            var run = new AITestScriptRun("t", lines, 0f);
            for (int f = 0; f <= (int)(seconds / 0.05f) && !run.Done && run.Failed == null; f++) { Now = f * 0.05f; run.Tick(Now, this); }
            return run;
        }
    }

    static void OneHitSettleChecks(CombatScriptParams P)
    {
        // the rule
        var Met = AITestScriptRules.OneHitStep.Met; var Lower = AITestScriptRules.OneHitStep.Lower; var Wait = AITestScriptRules.OneHitStep.Wait; var GiveUp = AITestScriptRules.OneHitStep.GiveUp;
        Program.Check(AITestScriptRules.OneHitSettle(35, 29, 0.2f, 0) == Lower && AITestScriptRules.OneHitSettle(29, 29, 0.2f, 1) == Wait
            && AITestScriptRules.OneHitSettle(29, 29, AITestScriptRules.OneHitSettleSeconds, 1) == Met && AITestScriptRules.OneHitSettle(20, 29, 2f, 0) == Met
            && AITestScriptRules.OneHitSettle(35, 29, 0f, AITestScriptRules.OneHitMaxLowers) == GiveUp && AITestScriptRules.OneHitSettle(0, 29, 2f, 0) == GiveUp
            && AITestScriptRules.OneHitSettle(29, 0, 2f, 0) == GiveUp && AITestScriptRules.OneHitSettleSeconds > 0.5f + 0.2f,
            "CMT 16 (live-4): wait onehit — a health over the one hit read now is lowered to it (at most 4 times), one at or under it passes once 1.5 s have gone since the last change (the 0.5 s effects cache and the game's sums read again)");
        {
            bool ok = AITestScriptRules.Parse("wait onehit gemini MushroomBrute 10", out var l, out _);
            bool bad = !AITestScriptRules.Parse("wait onehit gemini 10", out _, out _) && !AITestScriptRules.Parse("wait onehit gemini MushroomBrute", out _, out _) && !AITestScriptRules.Parse("wait onehit gemini MushroomBrute 0", out _, out _);
            Program.Check(ok && l[0].Kind == TestLineKind.WaitOneHit && l[0].Member == "gemini" && l[0].Name == "MushroomBrute" && l[0].Seconds == 10f && bad,
                "CMT 16 (live-4): the line 'wait onehit <member> <kind> <limit>' parses (a missing kind or limit does not)");
        }
        // the live-4 game: armour 34 at full health, 41 at a quarter or less (the step the log showed: 163 → 34, 35 → 41)
        int Step(int hp, int max) => hp * 4 <= max ? 41 : 34;
        const string Scene = "/ai gemini hp onehit MushroomBrute\nwait onehit gemini MushroomBrute 10\n/ai gemini hold off\n";
        var g = new OneHitGame { ArmorAt = Step }; var run = g.Play(Scene);
        var old = new OneHitGame { ArmorAt = Step }; old.Play("/ai gemini hp onehit MushroomBrute\nwait 1\n/ai gemini hold off\n");
        Program.Check(run.Done && g.Hp == 29 && g.Lowers == 1 && AICombatFacts.HitsICanTake(g.Hp, g.TrueHit().OneHit) == 1 && g.Did.IndexOf("settled 29") >= 0 && g.Did.IndexOf("settled 29") < g.Did.IndexOf("/ai gemini hold off")
            && old.Hp == 35 && AICombatFacts.HitsICanTake(old.Hp, old.TrueHit().OneHit) == 2,
            $"CMT 16 (live-4): hp onehit at full health sets 35 (armour 34); at 35 the armour is 41 and that is two hits — wait onehit lowers it to {g.Hp} (one hit, armour 41) before the hold is let go [{string.Join(" | ", g.Did)}]");
        // armour that keeps rising as the health falls (a talent by missing health): still one hit, within the lowerings
        int Ramp(int hp, int max) => 34 + (max - hp) / 12;
        var gr = new OneHitGame { ArmorAt = Ramp }; var rr = gr.Play(Scene);
        Program.Check(rr.Done && gr.Lowers >= 1 && gr.Lowers <= AITestScriptRules.OneHitMaxLowers && AICombatFacts.HitsICanTake(gr.Hp, gr.TrueHit().OneHit) == 1,
            $"CMT 16 (live-4): armour rising with every point lost — wait onehit still ends at one hit ({gr.Hp}, {gr.Lowers} lowerings) [{string.Join(" | ", gr.Did)}]");
        // a game where the two keep moving apart (an effect that stacks with every change of health: +2 armour each): the script
        // stops at the wait after 4 lowerings, the hold kept (the round is not run on a health that is not one hit)
        var gn = new OneHitGame(); gn.ArmorAt = (hp, max) => 34 + 2 * gn.Sets; var rn = gn.Play(Scene);
        Program.Check(rn.Failed != null && rn.Failed.Contains("wait onehit") && !gn.Did.Contains("/ai gemini hold off"),
            $"CMT 16 (live-4): health and armour that never agree stop the script at the wait, before the hold is let go ({rn.Failed}) [{string.Join(" | ", gn.Did)}]");
        // wiring: the game host does what OneHitGame does
        string host = Src("AITestScript.cs"), cmds = Src("AIBody.Commands.cs"), rules = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AITestScriptRules.cs")).Replace("\r\n", "\n");
        int hOne = host.IndexOf("public TestWait OneHit("), hEnter = host.IndexOf("using (AIAgent.Enter(a))", hOne), hNow = host.IndexOf("AIBody.TestOneHitNow(Server, p, k, now, out int hp, out int target, out string note, out string owhy)"), hSettle = host.IndexOf("AITestScriptRules.OneHitSettle(hp, target, now - _ohChangeAt, _ohLowers)");
        int hLower = host.IndexOf("case AITestScriptRules.OneHitStep.Lower:"), hSet = host.IndexOf("AIBody.TestSetHp(Server, p, target);"), hReset = host.IndexOf("_ohLowers++; _ohChangeAt = now;"), hFirst = host.IndexOf("if (first) { _ohChangeAt = now; _ohLowers = 0; }");
        Program.Check(hOne > 0 && hEnter > hOne && hNow > hEnter && hSettle > hNow && hLower > hSettle && hSet > hLower && hReset > hSet && hFirst > hOne && hFirst < hEnter
            && cmds.Contains("if (!TestOneHit(server, player, kind, max, now, out CombatHitTaken t, out why)) return false;") && cmds.Contains("if ((target = AITestRules.OneHitHp(t, max)) <= 0)")
            && cmds.Contains("AICombatSense.NoteTestHp(hp);")
            && rules.Contains("case TestLineKind.WaitOneHit: r = host.OneHit(l.Member, l.Name, first, now, out why); break;") && rules.Contains("bool first = _waitSince < 0f;"),
            "CMT 16 wiring (live-4): the game's wait onehit reads the health and the hit in the member's scope with hp onehit's own reckoning, asks OneHitSettle, lowers with the test health setter (not a hit) and starts its clock again");
        // the scenes: the health is settled while held, then the hold is let go, then the brute
        string dir = Path.Combine(Repo.Root, "Tools", "test-scripts");
        foreach (string sc in new[] { "cs-brute-low", "cs-brute-rest" })
        {
            string t = File.ReadAllText(Path.Combine(dir, sc + ".txt")).Replace("\r\n", "\n");
            int hp = t.IndexOf("\n/ai gemini hp onehit MushroomBrute\n"), w = t.IndexOf("\nwait onehit gemini MushroomBrute "), off = t.IndexOf("\n/ai gemini hold off\n"), spawn = t.IndexOf("\n/ai gemini spawn MushroomBrute ");
            int held = hp > 0 ? t.LastIndexOf("\n/ai gemini hold on\n", hp) : -1;
            Program.Check(AITestScriptRules.Parse(t, out _, out string perr) && held > 0 && hp > held && w > hp && off > w && spawn > off,
                $"CMT 16 scene {sc} (live-4): hp onehit → wait onehit while held, then hold off, then the brute{(perr != null ? " — " + perr : "")}");
        }
    }

    public static void Run()
    {
        var P = new CombatScriptParams();
        var CP = new CommitProfile();

        // ---- 1. the safety valve and the category
        var brute = T("MushroomBrute");
        Program.Check(AICombatCommit.Takes("MushroomBrute") && AICombatCommit.Takes("MushroomEnemy") && AICombatCommit.Takes("Mimite")
            && AICombatCommit.HasCapWindow("MushroomBrute") && !AICombatCommit.HasCapWindow("MushroomEnemy") && !AICombatCommit.HasCapWindow("Mimite")
            && !AICombatCommit.Takes("Shrooman") && !AICombatCommit.Takes("NatureCicadaEnemy") && !AICombatCommit.Takes("Caveling"),
            "CMT 1: the charge body takes MushroomBrute/MushroomEnemy/Mimite (HasCapWindow on MushroomBrute only); mixed/other kinds not in Takes");
        Program.Check(AICombatScript.Safety(new[] { brute }, 0, true, P, out _) == CombatSafety.Ok
            && AICombatScript.Safety(new[] { T("MushroomEnemy") }, 0, true, P, out _) == CombatSafety.Ok
            && AICombatScript.Safety(new[] { T("Mimite") }, 0, true, P, out _) == CombatSafety.Ok,
            "CMT 1: pure chargers (MushroomBrute/MushroomEnemy/Mimite) 1:1 with CommitKnown pass the safety valve");
        Program.Check(AICombatScript.Safety(new[] { T("MushroomBrute", commit: false) }, 0, true, P, out string offWhy) == CombatSafety.Unsupported && offWhy.Contains("charge"),
            "CMT 1: a charge without CommitKnown is unsupported");
        Program.Check(AICombatScript.Safety(new[] { T("Shrooman") }, 0, true, P, out _) == CombatSafety.Unsupported
            && AICombatScript.Safety(new[] { T("GeobotMiner", other: "charge,range") }, 0, true, P, out _) == CombatSafety.Unsupported
            && AICombatScript.Safety(new[] { T("BombScarab", other: "explode,charge") }, 0, true, P, out _) == CombatSafety.Unsupported,
            "CMT 1: unknown/mixed charging kinds (Shrooman, GeobotMiner, BombScarab) are refused by 1:1 safety valve");
        Program.Check(AICombatScript.Safety(new[] { T("MushroomBrute", melee: true, commit: true) }, 0, true, P, out _) == CombatSafety.Unsupported && AICombatScript.Safety(new[] { T("MushroomBrute", boss: true, commit: true) }, 0, true, P, out _) == CombatSafety.Unsupported
            && AICombatScript.Safety(new[] { T("MushroomBrute", other: "charge,jump", commit: true) }, 0, true, P, out _) == CombatSafety.Unsupported,
            "CMT 1: a charging kind that also swings (3140 / Void Caveling Brute), a boss, a charge with another attack — refused even with CommitKnown");
        Program.Check(AICombatScript.Safety(new[] { brute, T("Caveling", melee: true, charge: false, other: "") }, 0, true, P, out _) == CombatSafety.ManyThreats, "CMT 1: the brute with a second enemy on me (⑥) — refused (held) as before");
        var bcat = AICombatHandoff.CategoryOf(new CombatCategoryIn { Mine = 1, Foe = brute, HasMelee = true });
        Program.Check(bcat == CombatFightCategory.Charge && AICombatHandoff.ScriptTakes(bcat, true) && !AICombatHandoff.ScriptTakes(bcat, false) && AICombatHandoff.ScriptTakes(CombatFightCategory.Jump, true),
            "CMT 1 (H13): ⑦a — ScriptTakes only for the charge body's kind (P2: ⑦b is taken by the jump body — CJT)");

        // ---- 2. the weapon branches (제안 2: no answer — built as recommended)
        {
            var melee = AICombatDecide.Engage(new CombatEngageFacts { HasWeapon = true, HitsToKill = 4, HitsICanTake = 3, Avoid = CombatAvoid.Unknown, HpRatio = 1f }, P);
            var bow = AICombatDecide.Engage(new CombatEngageFacts { HasWeapon = false, OtherArms = true, HitsToKill = int.MaxValue, HitsICanTake = 3, HpRatio = 1f }, P);
            var none = AICombatDecide.Engage(new CombatEngageFacts { HasWeapon = false, OtherArms = false, HitsToKill = int.MaxValue, HitsICanTake = 3, HpRatio = 1f }, P);
            Program.Check(melee.Decided && melee.Fight, "CMT 2 (제안 2, 추천대로): a melee weapon — the fight is taken (the charge body)");
            Program.Check(bow.Decided && !bow.Fight && bow.NoFlee && bow.Rule == "no-melee", "CMT 2 (제안 2, 추천대로): a bow only yields the no-melee rule with NoFlee set");
            Program.Check(none.Decided && !none.Fight && !none.NoFlee && none.Rule == "no-weapon", "CMT 2 (제안 2, 추천대로): nothing — no-weapon: the script runs away (the charge dodge on the way: CMT 4)");
        }

        // ---- 3. the charge duel
        {
            bool allNoHit = true, allWindow = true, allKilled = true; string bad = "";
            foreach (float dist in new[] { 2.0f, 3.0f, 4.0f, 5.0f, 6.0f })
            {
                var d = Duel.Box(3f - dist);
                d.Run(40f);
                if (d.Hits > 0) { allNoHit = false; bad += $" d{dist}:hits{d.Hits}/{d.Charges}"; }
                if (d.OffSwings > 0 || d.Swings == 0) { allWindow = false; bad += $" d{dist}:swings{d.Swings}/off{d.OffSwings}"; }
                if (d.Hp > 0) { allKilled = false; bad += $" d{dist}:hp{d.Hp}"; }
            }
            Program.Check(allNoHit, $"CMT 3 duel (iron, walled box 14×14, start 2.0~6.0 tiles): no charge hits me — the side step at its charge{bad}");
            Program.Check(allWindow, $"CMT 3 duel: every swing starts in its vulnerable window (capOff), none out of it (제안 3){bad}");
            Program.Check(allKilled, $"CMT 3 duel: the brute is killed (iron ~160 a swing: one window){bad}");
            // a wooden sword: several windows, several dodges
            var w = Duel.Box(-1f); w.PerSwing = 32f; w.Run(90f);
            Program.Check(w.Hp <= 0 && w.Hits == 0 && w.Gos >= 2 && w.OffSwings == 0, $"CMT 3 duel (wooden ~32): killed over several windows, {w.Gos} side steps, no hit, no swing out of the window (hp {w.Hp}, hits {w.Hits}, off {w.OffSwings})");
            // 0.9~2.5 tiles at its anticipation: back first
            bool backFirst = true, noHit = true; string bb = "";
            foreach (float dist in new[] { 0.9f, 1.5f, 2.4f })
            {
                var d = Duel.Box(-1f, -1f + dist); d.Ph = ChargePhase.Anticipation; d.PhT = 0f; d.N = 1; d.Charges = 1; d.Dir = (d.Me - d.B).Norm;
                d.Run(3f);
                if (d.States.Count == 0 || d.States[0] != CommitBodyState.Back) { backFirst = false; bb += $" d{dist}:first {(d.States.Count > 0 ? d.States[0].ToString() : "-")}"; }
                if (d.Hits > 0) { noHit = false; bb += $" d{dist}:hit"; }
            }
            Program.Check(backFirst && noHit, $"CMT 3 duel (제안 4): its anticipation nearer than 2.5 — back first, then the side step; no hit{bb}");
            {
                var d = Duel.Box(-1f, -1f + 3.5f); d.Ph = ChargePhase.Anticipation; d.PhT = 0f; d.N = 1; d.Charges = 1;
                d.Run(0.3f);
                Program.Check(d.States.Count > 0 && d.States[0] == CommitBodyState.Hold && d.Outs.TrueForAll(x => x.MoveX == 0f && x.MoveY == 0f), "CMT 3 (제안 4): its anticipation from 2.5 or farther — stand (the aim follows until 0.45 s)");
            }
            // a wall on one side: the other side
            {
                var d = Duel.Box(-1f, 4f);
                for (int y = -6; y <= 6; y++) d.Walls.Add((1, y));   // a wall column right beside me (east)
                d.Me = new V2(0f, -1f); d.B = new V2(0f, 4f);
                d.Run(6f);
                Program.Check(d.Gos >= 1 && d.GoDirX.TrueForAll(x => x < -0.3f) && d.Hits == 0, $"CMT 3 duel: a wall on the east side — the side step goes west ({string.Join(",", d.Picks)}), no hit");
            }
            // a 1-tile corridor: forced
            {
                var d = new Duel { Me = new V2(0f, -2f), B = new V2(0f, 4f) };
                for (int y = -30; y <= 30; y++) { d.Walls.Add((-1, y)); d.Walls.Add((1, y)); }
                d.Run(3f);
                Program.Check(d.Gos >= 1 && d.Forced >= 1, $"CMT 3 duel: a 1-tile corridor — no side passes: forced=1 ({d.Gos} go, {d.Forced} forced)");
            }
            // open ground: the charges never connect — no swing at all
            {
                var d = new Duel { Me = new V2(0f, -1f), B = new V2(0f, 3f) };
                d.Run(30f);
                Program.Check(d.Swings == 0 && d.Hits == 0 && d.Connected == 0 && d.Gos >= 2, $"CMT 3 duel (open ground): it never connects — no swing (no window), no hit, {d.Gos} side steps");
            }
            // design 4.3: a side whose prediction is 'short of me' with a hit if the stop does not happen is not taken
            var shortHit = new ChargePrediction { valid = true, hitsMe = false, shortOfMe = true, elseTHit = 0.5f, passGap = 0.4f };
            var shortSafe = new ChargePrediction { valid = true, hitsMe = false, shortOfMe = true, elseTHit = -1f, passGap = 0.4f };
            var clear = new ChargePrediction { valid = true, hitsMe = false, passGap = 1.6f };
            Program.Check(!AICombatCommit.SideOk(2f, shortHit, CP) && AICombatCommit.SideOk(2f, shortSafe, CP) && AICombatCommit.SideOk(2f, clear, CP) && !AICombatCommit.SideOk(1f, clear, CP)
                && !AICombatCommit.SideOk(2f, new ChargePrediction { valid = true, hitsMe = true }, CP),
                "CMT 3 (design 4.3): a side is taken only with 1.5 free run, no hit, and not 'short of me' with a hit if the stop does not happen");
        }

        // ---- 4. 제안 5: while running away only the dodges
        {
            var m = new CommitBodyMemory();
            var g = new CombatGround(7); g.Build(0f, 0f, 0f, (x, y) => CombatGround.Open);
            CommitBodyIn In(ChargePhase ph, float dist, float el = 0.1f) => new CommitBodyIn { Now = 1f, Me = new V2(0f, 0f), HasTarget = true, Foe = new V2(0f, dist), ChargeN = 3, Ground = g, Mode = CommitMode.DodgeOnly,
                View = new ChargeView { phase = ph, phaseElapsed = el, pos = new V2(0f, dist), dir = new V2(0f, -1f), aimAtMe = ph == ChargePhase.Anticipation || ph == ChargePhase.Charging, targetKnown = true, capKnown = true, capOff = ph == ChargePhase.Vulnerable, vulnLeft = ph == ChargePhase.Vulnerable ? 3f : 0f } };
            var ready = AICombatCommit.Step(In(ChargePhase.Ready, 1.5f), m, CP);
            var vuln = AICombatCommit.Step(In(ChargePhase.Vulnerable, 1.5f), m, CP);
            var antFar = AICombatCommit.Step(In(ChargePhase.Anticipation, 4f), m, CP);
            Program.Check(!ready.Dodge && !vuln.Dodge && !antFar.Dodge && !vuln.Primary && ready.MoveX == 0f && ready.MoveY == 0f, "CMT 4 (제안 5): running away — no strike, no keep, no move but the dodges (the flight walks on)");
            var antNear = AICombatCommit.Step(In(ChargePhase.Anticipation, 1.8f), m, CP);
            Program.Check(antNear.Dodge && antNear.DodgeKind == "back" && antNear.MoveY < -0.5f, "CMT 4 (제안 5): its anticipation aimed at me within 2.5 — back away from it");
            var chg = AICombatCommit.Step(In(ChargePhase.Charging, 3f, 0.02f), m, CP);
            Program.Check(chg.Dodge && chg.DodgeKind == "side" && chg.ChargeGo && Math.Abs(chg.MoveX) > 0.8f, "CMT 4 (제안 5): it charges at me — the side step (a charge go)");
        }

        // ---- 5. ⑦a answers and commit rest 3-tile window
        {
            var C = CombatFightCategory.Charge;
            Program.Check(AICombatHandoff.Answer(CombatHandBranch.NonHealthCannotFlee, C) == CombatHandAnswer.FightOn && AICombatHandoff.Answer(CombatHandBranch.Stuck, C) == CombatHandAnswer.Flee,
                "CMT 5 (C3): ⑦a — NonHealthCannotFlee → FightOn, Stuck → Flee (no decider hand-off)");
            var g = new CombatGround(7); g.Build(0f, 0f, 0f, (x, y) => CombatGround.Open);
            CommitBodyOut W(float dist, CommitMode mode, float vuln = 3.0f)
            {
                var m = new CommitBodyMemory();
                return AICombatCommit.Step(new CommitBodyIn { Now = 1f, Me = new V2(0f, 0f), HasTarget = true, Foe = new V2(0f, dist), ChargeN = 1, Ground = g, Mode = mode, CapOff = true, HandReady = true,
                    View = new ChargeView { phase = ChargePhase.Vulnerable, pos = new V2(0f, dist), dir = new V2(0f, -1f), targetKnown = true, capKnown = true, capOff = true, vulnLeft = vuln } }, m, CP);
            }
            var restFar = W(4.0f, CommitMode.Rest); var restNear = W(2.8f, CommitMode.Rest); var fightFar = W(4.0f, CommitMode.Fight); var restIn = W(1.0f, CommitMode.Rest);
            Program.Check(restFar.State != CommitBodyState.Close && restFar.State != CommitBodyState.Punish && !(restFar.MoveY > 0.5f), $"CMT 5 (제안 6): the rest — a window 4 tiles away is not gone for (state {restFar.State})");
            Program.Check(restNear.State == CommitBodyState.Close && restNear.MoveY > 0.9f, $"CMT 5 (제안 6): the rest — a window within 3 tiles that can be reached is struck (close, state {restNear.State})");
            Program.Check(restIn.State == CommitBodyState.Punish && restIn.Primary, "CMT 5 (제안 6): the rest — in swing reach in the window: swings");
            Program.Check(fightFar.State == CommitBodyState.Close, "CMT 5: the fighting body goes for a window 4 tiles away (no 3-tile limit out of the rest)");
            var restLate = W(2.8f, CommitMode.Rest, 0.9f);
            Program.Check(restLate.State != CommitBodyState.Close, "CMT 5 (제안 6): the rest — within 3 tiles but the window would be over before it is reached: not gone for");
            // in the duel: the rest at 4 tiles from a vulnerable brute never closes; at 2.6 it strikes
            var dfar = Duel.Box(-1f, 3f); dfar.Mode = CommitMode.Rest; dfar.Ph = ChargePhase.Vulnerable; dfar.PhT = 0f; dfar.Run(3.5f);
            var dnear = Duel.Box(-1f, 1.6f); dnear.Mode = CommitMode.Rest; dnear.Ph = ChargePhase.Vulnerable; dnear.PhT = 0f; dnear.Run(3.5f);
            Program.Check(dfar.Swings == 0 && dnear.WindowSwings >= 2, $"CMT 5 duel (제안 6): the rest — a window 4 tiles away: no swing ({dfar.Swings}); 2.6 tiles: struck ({dnear.WindowSwings} swings)");
        }

        // ---- 6. 제안 7 (정함, 바뀜): the place cannot be dodged in
        {
            // a 1-tile corridor (x = 0, y -4..8) with an open room to the south (y ≤ -5), the brute in the corridor to the north
            var d = new Duel { Me = new V2(0f, -1f), B = new V2(0f, 6f), PerSwing = 5f };   // a weak swing: the fight lasts (the iron sword kills in the first window)
            for (int y = -4; y <= 12; y++) { d.Walls.Add((-1, y)); d.Walls.Add((1, y)); }
            for (int x = -8; x <= 8; x++) { d.Walls.Add((x, -13)); if (Math.Abs(x) > 1) d.Walls.Add((x, -4)); }
            for (int y = -13; y <= -4; y++) { d.Walls.Add((-8, y)); d.Walls.Add((8, y)); }
            d.Walls.Add((0, 13));
            d.Run(40f);
            bool forcedTwiceFirst = d.Forced >= 2;
            int startIdx = d.Outs.FindIndex(x => x.RelocateStart), arriveIdx = d.Outs.FindIndex(x => x.RelocateArrived);
            int goAfter = arriveIdx >= 0 ? d.Outs.FindIndex(arriveIdx, x => x.ChargeGo && !x.GoForced) : -1;
            Program.Check(forcedTwiceFirst && startIdx >= 0, $"CMT 6 (제안 7 정함): two forced side steps in a corridor — the place cannot be dodged in: relocate (forced {d.Forced}, relocations {d.Relocates})");
            Program.Check(arriveIdx > startIdx && d.Outs[arriveIdx].RelY <= -5 && d.Outs[startIdx].RelY <= -5, $"CMT 6: the relocation reaches the open room south of the corridor (to {(startIdx >= 0 ? d.Outs[startIdx].RelX + "," + d.Outs[startIdx].RelY : "-")}, arrived {(arriveIdx >= 0 ? d.Outs[arriveIdx].RelX + "," + d.Outs[arriveIdx].RelY : "-")})");
            Program.Check(goAfter > arriveIdx, "CMT 6: in the room the next charge is side-stepped without force (좌우 회피 again)");
            Program.Check(d.OffSwings == 0 && d.NoPlace == 0, "CMT 6: no swing out of the window on the way, no 'no place'");
            var relocMid = new List<CommitBodyState>(); for (int k = Math.Max(0, startIdx); k < (arriveIdx >= 0 ? arriveIdx : 0); k++) if (!relocMid.Contains(d.Outs[k].State)) relocMid.Add(d.Outs[k].State);
            Program.Check(relocMid.Contains(CommitBodyState.Relocate), $"CMT 6: the relocation walks (states on the way: {string.Join(",", relocMid)})");
            // a charge during the relocation is still dodged (the step's dodge comes before the relocation)
            {
                var m = new CommitBodyMemory { Relocating = true, RelX = 0, RelY = -8, RelPath = new List<(int x, int y)> { (0, -2), (0, -3) }, RelAt = 0f };
                var g = new CombatGround(7); g.Build(0f, 0f, 0f, (x, y) => CombatGround.Open);
                var o = AICombatCommit.Step(new CommitBodyIn { Now = 1f, Me = new V2(0f, 0f), HasTarget = true, Foe = new V2(0f, 4f), ChargeN = 5, Ground = g, Mode = CommitMode.Fight,
                    View = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0.02f, pos = new V2(0f, 4f), dir = new V2(0f, -1f), aimAtMe = true, targetKnown = true } }, m, CP);
                Program.Check(o.State == CommitBodyState.Side && o.ChargeGo && m.Relocating, "CMT 6 (제안 7): while relocating a charge is side-stepped first; the relocation goes on after it");
            }
            // no open spot within the walk map: NoPlace (the skill runs away — a non-health leave, fights on with no way to run)
            var t = new Duel { Me = new V2(0f, -2f), B = new V2(0f, 5f), PerSwing = 5f };
            for (int y = -40; y <= 40; y++) { t.Walls.Add((-1, y)); t.Walls.Add((1, y)); }
            t.Run(20f);
            Program.Check(t.NoPlace >= 1 && t.Relocates == 0, $"CMT 6 (제안 7): a long corridor with no open spot within the walk map — no place (the fight is run away from) ({t.NoPlace}, forced {t.Forced})");
            Program.Check(AICombatCommit.FindOpen(null, new V2(0f, 0f), new V2(0f, 4f), CP, 10).Found == false, "CMT 6: no walk map — no spot");
            // the ≤ 3 unavoidable leave is not used: nothing of the charge body sets the enemy unavoidable
            string body = Src("Core/AICombatCommit.cs") + Src("AICombatScriptSkill.Commit.cs");
            Program.Check(!body.Contains("FoeAvoid") && !body.Contains("Unavoidable"), "CMT 6 (제안 7 정함): the place that cannot be dodged in is not the 'unavoidable enemy, leave at ≤ 3 hits' rule");
            // the skill's NoPlace: a non-health leave answered by 'fight on' when it cannot run
            string cm = Src("AICombatScriptSkill.Commit.cs");
            Program.Check(cm.Contains("var lv = Leave(server, player, sense, target, \"피할 수 없는 자리 — \" + o.RelWhy, now, false, true);"), "CMT 6 wiring: no place → Leave(non-health, fightOn): it runs away; with no way to run it fights on (제안 6 NonHealthCannotFlee)");
        }

        // ---- 7. 제안 14: a capped charging kind's swing
        {
            var capped = new CombatDealtIn { WeaponBase = 160, HasReduction = true, Reduction = 0, MaxPerHit = 1, MinPerHit = 0, CapWindow = true };
            var plain = new CombatDealtIn { WeaponBase = 160, HasReduction = true, Reduction = 0, MaxPerHit = 1, MinPerHit = 0 };
            var pc = AICombatFacts.PerSwing(capped); var pp = AICombatFacts.PerSwing(plain);
            Program.Check(pc.PerSwing == 160 && pc.Src == "calc-window" && pp.PerSwing == 1, $"CMT 7 (제안 14): the brute's swing is counted at its window value (160, not the cap's 1: {pc.PerSwing}/{pp.PerSwing})");
            Program.Check(AICombatFacts.HitsToKill(540, pc.PerSwingLow) <= 4 && AICombatFacts.HitsToKill(540, pp.PerSwingLow) >= 540, "CMT 7 (제안 14): hitsToKill 540 → a few swings (no 'one-hit-down' leave every time health is low)");
            var seen = new CombatDealtIn { SeenSum = 330, SeenN = 2, WeaponBase = 160, MaxPerHit = 1, HasReduction = true, CapWindow = true };
            Program.Check(AICombatFacts.PerSwing(seen).PerSwing == 165 && AICombatFacts.PerSwing(seen).Src == "seen", "CMT 7 (제안 14): a seen mean of window hits comes first");
            Program.Check(!AICombatCommit.CountsSeen(true, false) && AICombatCommit.CountsSeen(true, true) && AICombatCommit.CountsSeen(false, false), "CMT 7 (제안 14): the seen mean holds the window hits only (a capped hit of 1 is left out)");
            // the weapon pick reckons the brute the same way: the sword (160 in the window), not a pick whose seen mean of other targets beats the cap's 1
            var arms = new List<CombatArm> { new CombatArm { Slot = 0, Id = "IronSword", Type = "MeleeWeapon", Base = 160 }, new CombatArm { Slot = 1, Id = "CopperMiningPick", Type = "MiningPick", Base = 30, HasStats = true, StatsPerHit = 40f } };
            var red = new CombatDealtIn { HasReduction = true, MaxPerHit = 1, CapWindow = true };
            var redPlain = new CombatDealtIn { HasReduction = true, MaxPerHit = 1 };
            int pk = AICombatDecide.PickWeapon(arms, 540, default, red, P, out _), pkPlain = AICombatDecide.PickWeapon(arms, 540, default, redPlain, P, out _);
            Program.Check(pk == 0 && pkPlain == 1, $"CMT 7 (제안 14): the weapon pick against the brute takes the sword at its window value (picked {pk}; with the cap counted it would take the pick: {pkPlain})");
            Program.Check(Src("AICombatArms.cs").Contains("var di = new CombatDealtIn { CapWindow = foe != null && AICombatCommit.HasCapWindow(foe.Id.ToString()) };") && Src("Core/AICombatDecide.cs").Contains("MinPerHit = reduction.MinPerHit, CapWindow = reduction.CapWindow });"),
                "CMT 7 wiring: the weapon pick's reduction of a capped charger carries CapWindow via HasCapWindow");
            string sk = Src("AICombatScriptSkill.cs"), ru = Src("AICombatRules.cs");
            Program.Check(sk.Contains("bool capOk = AICombatCommit.CountsSeen(AICombatCommit.HasCapWindow(target.Id.ToString()), cview != null && cview.capOff);") && sk.Contains("TryAttributeMeleeDamage(server, player, target, dealt, capOk, now);") && ru.Contains("CapWindow = AICombatCommit.HasCapWindow(foe.Id.ToString())"),
                "CMT 7 wiring: the body counts window hits only for HasCapWindow kinds; the reckoning marks only HasCapWindow kinds CapWindow");
        }

        // ---- 8. Charge takeover and release.
        {
            string cs = Src("AIBrain.CombatScript.cs");
            int hb = cs.IndexOf("if (fx.HandBack) S._needEmergency = false;", StringComparison.Ordinal);
            Program.Check(hb > 0 && cs.IndexOf("CombatScriptDropWalkObservations(s, st);", hb, StringComparison.Ordinal) > hb,
                "CMT 8 wiring: hand-back clears the emergency flag and drops observations of the skill");
            var st = new CombatScriptState(3);
            var o = AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Candidate = true, Event = true, Now = 1f }, st, P,
                taking => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Charge }, () => true, () => false);
            Program.Check(o.Start && o.Handled && st.InCharge && st.Category == CombatFightCategory.Charge, "CMT 8: a ⑦a fight that passes the valve is taken");
        }

        // ---- 9. wiring
        {
            string sk = Src("AICombatScriptSkill.cs"), fl = Src("AICombatScriptSkill.Flee.cs"), cm = Src("AICombatScriptSkill.Commit.cs"), sw = Src("AICombatSwitch.cs"), se = Src("AICombatSense.cs"), cs = Src("AIBrain.CombatScript.cs"), cw = Src("AIChargeWatch.cs");
            int br = sk.IndexOf("if (commit) return CommitFight("), bin = sk.IndexOf("var bin = new CombatBodyIn"), eat = sk.IndexOf("var eat = EatStep(server, player, sense, target, now);"), esc = sk.IndexOf("var call = AICombatRules.Escape(");
            Program.Check(br > eat && eat > esc && br < bin && sk.Contains("bool commit = CommitKind(target); int chargeN = 0;"),
                "CMT 9 wiring: Fight branches to the charge body after the doors, the weapon, the escape rows and the eat, before the melee body (the melee body is unchanged for every other kind)");
            Program.Check(cm.Contains("internal static bool CommitKind(AICombatSense.Foe f)") && cm.Contains("AICombatCommit.PureCharge(") && cm.Contains("internal static bool HasChargeDodge(AICombatSense.Foe f)") && cm.Contains("Mode = (_st.HoldNoStrike || fleePending || safeCombat) ? CommitMode.Rest : CommitMode.Fight"),
                "CMT 9 wiring: the charge body runs for pure chargers (CommitKind) and dodges all non-boss chargers (HasChargeDodge); HoldNoStrike is its Rest mode");
            Program.Check(fl.Contains("if (!dodge && target != null && CommitDodge(server, player, now, sense, target, out float2 cm, out chargeDodge))")
                && fl.Contains("CommitDodge(server, player, now, sense, chaser, out float2 cm2, out chargeDodge)")
                && cm.Contains("Mode = CommitMode.DodgeOnly"),
                "CMT 9 wiring (제안 5): the running-away body dodges any non-boss charger (target or chaser) with CommitDodge (DodgeOnly)");
            Program.Check(!sw.Contains("combatcommit.off") && !sw.Contains("combatcommit.on"),
                "CMT 9: combatcommit switch removed (always enabled)");
            Program.Check(se.Contains("CommitKnown = AICombatCommit.Takes(id.ToString()) || AICombatCommit.PureCharge(") && cw.Contains("v.capKnown = b.maxDmg >= 0; v.capOff = b.maxDmg == 0;"),
                "CMT 9 wiring: CommitKnown from AICombatCommit.Takes / PureCharge; the window = maxDamagePerHit 0 (H3)");
            foreach (var line in new[] { "COMBAT-SCRIPT commit fight=#", "COMBAT-SCRIPT charge go fight=#", "COMBAT-SCRIPT charge end fight=#", "COMBAT-SCRIPT punish fight=#", "COMBAT-SCRIPT relocate fight=#" })
                Program.Check(cm.Contains(line), $"CMT 9 lines (design 4.9): {line}");
            int rd = cs.IndexOf("{CombatScriptCommitRound(st)} downByBoss={downBoss} downBy={downBy}");
            Program.Check(rd > 0 && cs.Contains("charges={c(st.CommitCharges)} chargesAfterTake=") && cs.Contains("chargeHits={m.ChargeHits} punishSwings={st.PunishSwings} offWindowSwings={st.OffWindowSwings} forced={m.ForcedTotal} relocations={m.Relocations}"),
                "CMT 9 (design 4.9): the round line carries charges / chargesAfterTake / chargeHits / punishSwings / offWindowSwings / forced / relocations before downByBoss= downBy=");
            var stt = new CombatScriptState(1); stt.BeginFight(1, 0f); stt.CommitBody.Forced = 2; stt.CommitBody.Relocations = 1; stt.PunishSwings = 3; stt.BeginFight(2, 1f);
            Program.Check(stt.CommitBody.Forced == 0 && stt.CommitBody.Relocations == 0 && stt.PunishSwings == 0 && stt.CommitCharges0 == -1, "CMT 9 (H15): the charge body's memory is the fight's (a new fight starts it over; a restarted skill keeps it)");
        }
        // ---- 10. the scenes (design 4.11, 개정 2: cs-brute-low for 제안 6, cs-brute-narrow / cs-brute-trap for 제안 7)
        {
            string dir = Path.Combine(Repo.Root, "Tools", "test-scripts");
            foreach (string sc in new[] { "cs-brute", "cs-brute-iron", "cs-brute-weak", "cs-brute-open", "cs-brute-low", "cs-brute-narrow", "cs-brute-trap" })
            {
                string path = Path.Combine(dir, sc + ".txt");
                string text = File.Exists(path) ? File.ReadAllText(path) : "";
                bool ok = AITestScriptRules.Parse(text, out var ls, out string er);
                int Ix(Predicate<TestLine> p) { if (ls == null) return -1; for (int q = 0; q < ls.Count; q++) if (p(ls[q])) return q; return -1; }
                int b = Ix(l => l.Kind == TestLineKind.Mark && l.Begin && l.Name == sc), e = Ix(l => l.Kind == TestLineKind.Mark && !l.Begin && l.Name == sc);
                int off = Ix(l => l.Text == "/ai gemini hold off"), spawn = Ix(l => l.Text.StartsWith("/ai gemini spawn MushroomBrute ")), w1 = off >= 0 ? ls.FindIndex(off, l => l.Kind == TestLineKind.WaitSeconds) : -1;
                bool shape = ok && b >= 0 && e > b && off > b && w1 > off && spawn > w1 && e > spawn && !ls.Exists(l => l.Text.Contains("nodeath")) && text.Contains("design-2d.md 개정 2, 4.11") && text.Contains("combat-script-tally.mjs");
                Program.Check(shape, $"CMT 10 scene {sc}: a valid command script — the brute made 1 s after the hold is let go (the first charge is watched), no no-death, and the tally named{(ok ? "" : ": " + er)}");
            }
            string narrow = File.ReadAllText(Path.Combine(dir, "cs-brute-narrow.txt")), trap = File.ReadAllText(Path.Combine(dir, "cs-brute-trap.txt")), low = File.ReadAllText(Path.Combine(dir, "cs-brute-low.txt")), readme = File.ReadAllText(Path.Combine(dir, "README.md"));
            Program.Check(narrow.Contains("placetilearea WallDirtBlock -20 86 -15 97") && narrow.Contains("placetilearea WallDirtBlock -13 86 -8 97") && narrow.Contains("/ai gemini tp -14 93") && narrow.Contains("relocate … arrived") && narrow.Contains("give WoodSword slot=0") && trap.Contains("give WoodSword slot=0") && !narrow.Contains("give IronSword") && !trap.Contains("give IronSword") && narrow.Contains("rule=unavoidable` 0"),
                "CMT 10 scene cs-brute-narrow (제안 7): a 1-tile corridor with a room south — two forced steps, relocate, arrived, side steps again; the ≤ 3 leave not used");
            {
                // live-2d1a 결함 5: walls first, then the AI into its place (the tile under a player is skipped); trap's walls do not
                // break; the brute within its notice range (5 tiles); weak strips the armour by take; cs-brute per round
                string bruteScene = File.ReadAllText(Path.Combine(dir, "cs-brute.txt")), weak = File.ReadAllText(Path.Combine(dir, "cs-brute-weak.txt"));
                bool WallsFirst(string t, string tp) { int w = t.LastIndexOf("placetilearea"), p = t.IndexOf(tp), st = t.IndexOf("/ai gemini tp -24 81"); return st > 0 && st < w && w < p; }
                Program.Check(WallsFirst(narrow, "/ai gemini tp -14 93") && WallsFirst(trap, "/ai gemini tp -14 86") && WallsFirst(bruteScene, "/ai gemini tp -14 88"),
                    "CMT 10 scenes (live 결함 5): staged outside (-24,81), walls placed, then the AI into its place (no wall skipped around it)");
                Program.Check(trap.Contains("placetilearea WallExcavationBorderBlock -21 79 -15 101") && !trap.Contains("WallDirtBlock") && trap.Contains("spawn MushroomBrute -14 91") && bruteScene.Contains("spawn MushroomBrute -14 93"),
                    "CMT 10 scenes (live 결함 5): trap walls that a charge does not break; the brute 5 tiles away (within its notice range)");
                Program.Check(weak.Contains("/ai gemini take IronHelm") && weak.Contains("/ai gemini take IronBreastArmor") && weak.Contains("/ai gemini take IronPantsArmor") && !weak.Contains("equip IronHelm")
                    && bruteScene.Contains("판당 평균 ≥ 2.5") && !bruteScene.Contains("chargesAfterTake), 합 ≥ 25"), "CMT 10 scenes (live 결함 5): weak takes the armour off; cs-brute's charge criterion per round");
            }
            Program.Check(trap.Contains("relocate … none") && trap.Contains("피할 수 없는 자리") && trap.Contains("cannotflee … answer=fightOn"), "CMT 10 scene cs-brute-trap (제안 7): no open spot — runs away; no way to run — fights on");
            Program.Check(low.Contains("/ai gemini hp onehit MushroomBrute") && !low.Contains("removetilearea wall -15 84 -13 84") && low.Contains("startDist ≤ 3.0") && !low.Contains("closeDist ≤ 3.0"), "CMT 10 scene cs-brute-low: health at the one hit, south gap shut, punish within 3 tiles");
            Program.Check(readme.Contains("`cs-brute.txt`") && readme.Contains("`cs-brute-narrow.txt`")
                && readme.Contains("combat-script-tally.mjs"), "CMT 10 README: the charge scenes and tally are documented");
        }
        // ---- 11. review-2d1a fixes (사용자 결정 A1, 꼭-2, HEAD C1·C3)
        {
            var g = new CombatGround(7); g.Build(0f, 0f, 0f, (x, y) => CombatGround.Open);
            ChargeView Vv(float dist, ChargePhase ph = ChargePhase.Vulnerable, float vuln = 3f) => new ChargeView { phase = ph, pos = new V2(0f, dist), dir = new V2(0f, -1f), targetKnown = true, capKnown = true, capOff = ph == ChargePhase.Vulnerable, vulnLeft = ph == ChargePhase.Vulnerable ? vuln : 0f, cooldownLeft = ph == ChargePhase.Ready ? 5f : -1f };
            CommitBodyIn In(float now, float dist, ChargeView v, CommitMode mode = CommitMode.Fight) => new CommitBodyIn { Now = now, Me = new V2(0f, 0f), HasTarget = true, Foe = new V2(0f, dist), View = v, ChargeN = 2, CapOff = v.capOff, Ground = g, HandReady = true, Mode = mode };
            // A1: a window while relocating — struck by the Close reckoning, no rest cap; the relocation goes on after it
            {
                var m = new CommitBodyMemory { Relocating = true, RelX = 0, RelY = -6, RelPath = new List<(int x, int y)> { (0, -1), (0, -2), (0, -3), (0, -4), (0, -5), (0, -6) }, RelAt = 0f, RelMoveAt = 0f };
                var w = AICombatCommit.Step(In(1f, 4.0f, Vv(4.0f), CommitMode.Rest), m, CP);
                Program.Check(w.State == CommitBodyState.Close && w.MoveY > 0.9f && m.Relocating && m.WindowOnRelocate && Math.Abs(m.StartDist - 4.0f) < 1e-3f,
                    $"CMT 11 (review A1, 사용자 결정): relocating, a window 4 tiles away that can be reached is struck (Close) — no 3-tile cap of the rest; the relocation is kept (state {w.State})");
                var far = AICombatCommit.Step(In(1.1f, 4.0f, Vv(4.0f, vuln: 0.9f)), new CommitBodyMemory { Relocating = true, RelX = 0, RelY = -6, RelPath = new List<(int x, int y)> { (0, -1), (0, -6) }, RelAt = 0f }, CP);
                Program.Check(far.State == CommitBodyState.Relocate, "CMT 11 (A1): relocating, a window it cannot reach in time is not gone for — the relocation goes on");
                var after = AICombatCommit.Step(In(5f, 4.0f, Vv(4.0f, ChargePhase.Ready)), m, CP);
                Program.Check(after.State == CommitBodyState.Relocate && after.PunishEnd && m.Relocating && m.RelPausedAt < 0f && m.RelAt >= 3.9f,
                    $"CMT 11 (A1): the window over — the relocation goes on (its 10 s clock moved on by the pause: {m.RelAt:F1}), one punish line ({after.State})");
            }
            // 꼭-2: the punish line's startDist is where the walk to the window started; the rest never starts one beyond 3 tiles
            {
                var m = new CommitBodyMemory();
                AICombatCommit.Step(In(1f, 2.8f, Vv(2.8f), CommitMode.Rest), m, CP);
                float sd = m.StartDist;
                var end = AICombatCommit.Step(In(1.5f, 1.2f, Vv(1.2f, ChargePhase.Ready)), m, CP);
                Program.Check(Math.Abs(sd - 2.8f) < 1e-3f && end.PunishEnd && !m.WindowOnRelocate, $"CMT 11 (review 꼭-2): the window's start distance is kept for its punish line (startDist {sd:F2}, not the end distance 1.2)");
                var mr = new CommitBodyMemory(); bool line = false;
                for (int k = 0; k < 10; k++) { var o = AICombatCommit.Step(In(1f + k * 0.1f, 4.0f, Vv(4.0f, vuln: 3f - k * 0.1f), CommitMode.Rest), mr, CP); line |= o.PunishEnd || mr.InWindow; }
                line |= AICombatCommit.Step(In(3f, 4.0f, Vv(4.0f, ChargePhase.Ready), CommitMode.Rest), mr, CP).PunishEnd;
                Program.Check(!line && mr.StartDist < 0f, "CMT 11 (꼭-2): the rest with the window 4 tiles away — no window stretch, so no punish line beyond 3 tiles");
                string cm = Src("AICombatScriptSkill.Commit.cs"), tally = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "combat-script-tally.mjs"));
                Program.Check(cm.Contains("startDist={m.StartDist:F2} closeDist={target.Dist:F2} mode={mode} relocating={(m.WindowOnRelocate ? 1 : 0)}") && tally.Contains("const sd = / startDist=([0-9.]+)/.exec(s); if (sd && +sd[1] > 3.0) c.restPunishFar++;") && tally.Contains("!/ relocating=1\\b/.test(s)"),
                    "CMT 11 (꼭-2): the punish line says startDist and relocating; the tally counts the rest's punish beyond 3 tiles by startDist (a relocation's window not)");
            }
            // HEAD C1: the brute's hit on me — its charge damage 58 through my armour, not half my max health
            {
                Program.Check(AICombatCommit.ChargeDataDamage(null) == 58 && AICombatCommit.ChargeDataDamage(60) == 60 && AICombatCommit.ChargeDataDamage(0) == 58, "CMT 11 (HEAD C1): the brute's data damage is the record's charge damage, else 58");
                var iron = AICombatFacts.Taken(new CombatTakenIn { Field = -1, Data = 58, MyMaxHp = 165, Me = new CombatMyEffects { Armor = 35, Read = true } }, P);
                var none = AICombatFacts.Taken(new CombatTakenIn { Field = -1, Data = 58, MyMaxHp = 110, Me = new CombatMyEffects { Armor = 0, Read = true } }, P);
                var old = new CombatHitTaken { OneHit = (int)Math.Ceiling(165 * 0.5) };   // P1a: 'half my max health' is no longer in Taken (3.5.1-2) — the before value as it was
                Program.Check(iron.Src == "calc" && iron.Min >= 27 && iron.Max <= 36 && none.Min >= 50 && none.Max <= 64 && old.OneHit == 83,
                    $"CMT 11 (HEAD C1): armour 35 → {iron.Min}~{iron.Max} (measured with iron armour 29~35), none → {none.Min}~{none.Max} (measured 40~76 / 44~61 weak); before: half max {old.OneHit}");
                Program.Check(AICombatFacts.HitsICanTake(150, iron.OneHit) >= 4 && AICombatFacts.HitsICanTake(80, old.OneHit) == 1, "CMT 11 (HEAD C1): at 150 of 165 with iron armour the brute takes 4+ hits (before: one-hit-down below 84)");
                string se = Src("AICombatSense.cs");
                Program.Check(se.Contains("else if (AICombatCommit.Takes(id.ToString()) || AICombatCommit.PureCharge(") && se.Contains("k.DataDamage = AICombatCommit.ChargeDataDamage(ca != null ? ca.damage : null);"), "CMT 11 wiring (HEAD C1): the kind's data damage is the charge's for pure-charge kinds");
            }
            // 좋음-1: the keep's open spot, the forced count at the arrival, the flight's attackOn
            {
                var ck = new CombatGround(7);
                ck.Build(0f, 0f, 0f, (x, y) => (Math.Abs(x) == 1 && y >= -3 && y <= 7) || (Math.Abs(x) <= 7 && y == -7) ? CombatGround.Tile : CombatGround.Open);
                var mk = new CommitBodyMemory();
                var ok = AICombatCommit.Step(new CommitBodyIn { Now = 1f, Me = new V2(0f, 0f), HasTarget = true, Foe = new V2(0f, 4f), View = Vv(4f, ChargePhase.Ready), ChargeN = 1, Ground = ck, HandReady = true, Mode = CommitMode.Fight }, mk, CP);
                Program.Check(ok.State == CommitBodyState.Keep && mk.Seeking && ok.MoveY < -0.9f && mk.SeekY <= -4, $"CMT 11 (review 좋음-1, design 4.2): keeping in a 1-tile stub, the keep walks to the open spot within 4 steps (to {mk.SeekX},{mk.SeekY})");
                var ma = new CommitBodyMemory { Relocating = true, RelX = 0, RelY = 0, RelPath = new List<(int x, int y)> { (0, 0) }, RelAt = 0f, Forced = 1 };
                var ar = AICombatCommit.Step(In(1f, 4f, Vv(4f, ChargePhase.Ready)), ma, CP);
                Program.Check(ar.RelocateArrived && ma.Forced == 0 && !ma.Relocating, "CMT 11 (좋음-1): a forced step on the way does not count at the new spot — the arrival starts the forced count over");
                Program.Check(AICombatCommit.FleeAttackOn(0, false, true) && AICombatCommit.FleeAttackOn(1, false, false) && AICombatCommit.FleeAttackOn(0, true, false) && !AICombatCommit.FleeAttackOn(0, false, false)
                    && Src("AICombatScriptSkill.Flee.cs").Contains("bool attackOn = dodgeFoe != null && AICombatCommit.FleeAttackOn(dodgeFoe.Phase, o.NextSrc == \"hitPending\", chargeDodge != \"\");"),
                    "CMT 11 (좋음-1): running away, the charge dodge counts as its attack on (the brute's melee phase is always 0) — the dodge's end waits for it");
            }
            // 좋음-3: a retake starts the moves over, the counts stay
            {
                var st = new CombatScriptState(5); st.BeginFight(1, 0f);
                var mb = st.CommitBody; mb.Relocating = true; mb.RelPath = new List<(int x, int y)> { (1, 1) }; mb.Seeking = true; mb.InWindow = true; mb.State = CommitBodyState.Close; mb.Forced = 1; mb.ForcedTotal = 3; mb.Relocations = 1; mb.ChargeHits = 2;
                st.Hold("x", CombatFightCategory.Many, 1f); st.TakeOver(2f);
                Program.Check(!mb.Relocating && mb.RelPath == null && !mb.Seeking && !mb.InWindow && mb.State == CommitBodyState.Idle && mb.Forced == 1 && mb.ForcedTotal == 3 && mb.Relocations == 1 && mb.ChargeHits == 2 && st.Retakes == 1,
                    "CMT 11 (review 좋음-3): a retake drops the old path / close / window of the charge body and keeps its counts (H15)");
            }
            // 좋음-4: the program line of a brute fight is the commit body's only, with the armour of the run
            {
                string sk = Src("AICombatScriptSkill.cs"), cm = Src("AICombatScriptSkill.Commit.cs");
                Program.Check(sk.Contains("            if (!commit && !_st.Ranged) AIPlayerSpikeMod.Log($\"COMBAT-SCRIPT program fight=#{_st.FightN} body=fight") && cm.Contains("body=commit kind=charge e={target.E.Index} {target.Id} weapon=slot{_st.MeleeSlot} myArmor={armor} hp={sense.Hp}")
                    && File.ReadAllText(Path.Combine(Repo.Root, "Tools", "test-scripts", "cs-brute-weak.txt")).Contains("myArmor="),
                    "CMT 11 (review 좋음-4): a brute fight writes only body=commit (with myArmor=); cs-brute-weak sorts its runs by it");
            }
        }
        // ---- 12. live-2d1a fixes (TPC 실기 c0b395a7)
        {
            // 결함 2: the live arena — the first charge from 6 tiles north, slightly east in its aim; something 1.3 tiles east of
            // me (the ground line: E 1.3, SE 0.5, W 6.5). The east side showed 1.5 free and passed; the walk covered ~0.8 and was hit.
            Duel Arena(bool mirror, float margin)
            {
                float sx = mirror ? -1f : 1f;
                var d = Duel.Box(0f, 6f); d.PerSwing = 32f; d.B = new V2(-0.45f * sx, 6f); d.Me = new V2(-0.03f * sx, 0f);   // live: a hair off the tile centre — the east cells showed 1.5 free
                foreach (var (x, y) in new[] { (2, 0), (2, 1), (1, -1), (2, -1), (3, 0), (3, 1) }) d.Walls.Add(((int)(x * sx), y));
                d.P.WalkLookMargin = margin;
                d.Run(2.5f);
                return d;
            }
            var now = Arena(false, CP.WalkLookMargin); var nowM = Arena(true, CP.WalkLookMargin);
            {
                // the live failure itself: the east cells show 1.5 free from a hair west of the tile centre, the walk covers ~1.05.
                // West shut beside me, so the body can only go east: without the look-ahead margin it is taken as a clean side
                // (pred miss, not forced; in the game the charge hit there — the hit width is wider than HitReach, live stops at 0.9~1.8); with it the side is known short (forced — the place cannot be dodged in)
                Duel EastOnly(float margin)
                {
                    var d = Duel.Box(0f, 6f); d.PerSwing = 32f; d.B = new V2(-0.45f, 6f); d.Me = new V2(-0.03f, 0f);
                    foreach (var (x, y) in new[] { (2, 0), (2, 1), (1, -1), (2, -1), (3, 0), (3, 1), (-1, -1), (-1, 0), (-1, 1) }) d.Walls.Add((x, y));
                    d.Ph = ChargePhase.Anticipation; d.PhT = 0f; d.N = 1; d.Charges = 1; d.Dir = (d.Me - d.B).Norm;   // its anticipation at once (no keep move first)
                    d.P.WalkLookMargin = margin; d.Run(2.5f); return d;
                }
                var g0 = new CombatGround(7); g0.Build(-0.03f, 0f, 0f, (x, y) => (x == 2 && y >= -1 && y <= 1) || (x == 1 && y == -1) ? CombatGround.Tile : CombatGround.Open);
                float cells = g0.FreeRun(-0.03f, 0f, 1f, 0.08f, 3f);
                var eb = EastOnly(0f); var en = EastOnly(CP.WalkLookMargin);
                Program.Check(cells >= 1.5f && AICombatCommit.Walkable(cells, CP) < CP.SideFreeNeed && eb.Gos >= 1 && !eb.Outs.Find(o => o.ChargeGo).GoForced && en.Gos >= 1 && en.Outs.Find(o => o.ChargeGo).GoForced,
                    $"CMT 12 (live 결함 2) reproduced: east cells free {cells:F2} (walkable {AICombatCommit.Walkable(cells, CP):F2}); without the margin taken as a clean side (pred miss, not forced — live: hit 7 of 9), with it known short (forced) [eb gos {eb.Gos} picks {string.Join(",", eb.Picks)} forced {eb.Forced}; en gos {en.Gos} picks {string.Join(",", en.Picks)} forced {en.Forced}]");
            }
            Program.Check(now.Gos >= 1 && now.GoDirX[0] < -0.5f && now.Hits == 0, $"CMT 12 (live 결함 2): the side is reckoned with the walkable distance — west (6.5 free), no hit (pick {(now.Picks.Count > 0 ? now.Picks[0] : "-")}, hits {now.Hits})");
            Program.Check(nowM.Gos >= 1 && nowM.GoDirX[0] > 0.5f && nowM.Hits == now.Hits && nowM.Picks[0] == (now.Picks[0].StartsWith("+") ? "-" + now.Picks[0].Substring(1) : "+" + now.Picks[0].TrimStart('-')),
                $"CMT 12 (live 결함 2): left-right mirrored — the mirrored pick ({nowM.Picks[0]} vs {now.Picks[0]}), the same hits");
            {
                // symmetry over places and walls: every mirrored case picks the mirrored side and gets the same hits
                bool sym = true; string bad = "";
                foreach (int wx in new[] { 1, 2, 3 })
                    foreach (float bx in new[] { -0.6f, -0.2f, 0.3f })
                    {
                        Duel One(bool m)
                        {
                            float sx = m ? -1f : 1f;
                            var d = Duel.Box(0f, 5f); d.PerSwing = 32f; d.B = new V2(bx * sx, 5f);
                            for (int y = -2; y <= 1; y++) d.Walls.Add((wx * (int)sx, y));
                            d.Run(2.2f); return d;
                        }
                        var a = One(false); var b = One(true);
                        bool okc = a.Gos == b.Gos && a.Hits == b.Hits && (a.Gos == 0 || Math.Abs(a.GoDirX[0] + b.GoDirX[0]) < 0.05f);
                        if (!okc) { sym = false; bad += $" w{wx}/b{bx}:{(a.Picks.Count > 0 ? a.Picks[0] : "-")}/{(b.Picks.Count > 0 ? b.Picks[0] : "-")} hits {a.Hits}/{b.Hits} dx {string.Join(",", a.GoDirX)}/{string.Join(",", b.GoDirX)} picks {string.Join(",", a.Picks)}/{string.Join(",", b.Picks)} gos {a.Gos}/{b.Gos}"; }
                    }
                Program.Check(sym, $"CMT 12 (live 결함 2): left-right symmetry of the side step over 9 places (a wall 1~3 tiles to one side, the aim skewed) — mirrored picks, equal hits{bad}");
            }
            Program.Check(AICombatCommit.Walkable(1.5f, CP) < CP.SideFreeNeed && AICombatCommit.Walkable(2.0f, CP) >= CP.SideFreeNeed, "CMT 12 (결함 2): a free run of 1.5 cells walks ~1.05 — not a side; 2.0 is");
            Program.Check(Src("AICombatScriptSkill.Commit.cs").Contains("Walk(server, player, sense, want, now, o.DodgeKind == \"side\" ? 3 : 5)") && Src("AICombatScriptSkill.cs").Contains("if (alt >= alts) continue;"),
                "CMT 12 wiring (결함 2): a side step's walk never turns ±90° (onto the charge's line)");

            // 결함 1: a hit on the very frame the run turns Vulnerable is the charge's hit
            {
                var g = new CombatGround(7); g.Build(0f, 0f, 0f, (x, y) => CombatGround.Open);
                var m = new CommitBodyMemory();
                CommitBodyIn F(float now, ChargePhase ph, bool hurt) => new CommitBodyIn { Now = now, Me = new V2(0f, 0f), HasTarget = true, Foe = new V2(0f, ph == ChargePhase.Charging ? 3f : 0.9f), ChargeN = 4, Ground = g, HurtNow = hurt, Mode = CommitMode.Fight,
                    View = new ChargeView { phase = ph, pos = new V2(0f, ph == ChargePhase.Charging ? 3f : 0.9f), dir = new V2(0f, -1f), aimAtMe = ph == ChargePhase.Charging, targetKnown = true, capKnown = true, capOff = ph == ChargePhase.Vulnerable, vulnLeft = ph == ChargePhase.Vulnerable ? 3.6f : 0f } };
                AICombatCommit.Step(F(1f, ChargePhase.Charging, false), m, CP);
                AICombatCommit.Step(F(1.02f, ChargePhase.Vulnerable, true), m, CP);   // the hit and the turn on one frame
                CommitBodyOut endO = default; for (int k = 1; k <= 20 && !endO.ChargeEnd; k++) endO = AICombatCommit.Step(F(1.02f + k * 0.02f, ChargePhase.Vulnerable, false), m, CP);
                Program.Check(endO.ChargeEnd && endO.EndHit && endO.EndConnected && m.ChargeHits == 1, "CMT 12 (live 결함 1): a hit on the frame the charge turns Vulnerable is counted (charge end hit=1, chargeHits 1)");
            }
            string cw = Src("AIChargeWatch.cs");
            Program.Check(cw.Contains("bool hit = b.hitSeen;") && AICombatCommit.WatchHit(26), "CMT 12 (live 결함 1; live-2 결함 B): the watch's end line counts a charge-sized hit (26 was 'not hit' at ≥ 30; hunger's 1~2 is not one)");

            // 결함 3: the held brute not targeting me between its charges keeps the held fight while alive and near
            Program.Check(AICombatCommit.KeepsHeld(true, true, 4f, 8f, 3.5f, false, CP) && !AICombatCommit.KeepsHeld(true, true, 15.5f, 8f, 1f, false, CP) && !AICombatCommit.KeepsHeld(true, true, 4f, 8f, 11f, false, CP)
                && !AICombatCommit.KeepsHeld(false, true, 4f, 8f, 1f, false, CP) && !AICombatCommit.KeepsHeld(true, false, 4f, 8f, 1f, false, CP),
                "CMT 12 (live 결함 3): held brute 4 tiles away, 3.5 s since it aimed at me — kept; 15.5 tiles away (it ran out), 11 s, not held, not the charge body's kind — not");
            Program.Check(Src("AIBrain.CombatScript.cs").Contains("if (AICombatCommit.KeepsHeld(true, true, f.Dist, P.LightTiles, now - Math.Max(f.TargetsMeAt, f.HitMeAt), cv0 != null && cv0.targetsOther, CombatScriptSkill.CommitProfileOf(f))) return true;"),
                "CMT 12 wiring (결함 3): the light keep's threat holds the pure-charger fight with per-kind CommitProfileOf");

            // 결함 4: a charge under way at the take is one of the charges after it
            Program.Check(AICombatCommit.Charges0(1, ChargePhase.Anticipation) == 0 && AICombatCommit.Charges0(1, ChargePhase.Charging) == 0 && AICombatCommit.Charges0(3, ChargePhase.Ready) == 3 && AICombatCommit.Charges0(2, ChargePhase.Vulnerable) == 2,
                "CMT 12 (live 결함 4): chargesAfterTake counts the charge whose anticipation brought the take");

            // re-review 좋음: after a window on the relocation the way is found again (said); none → no place, not the old cells
            {
                var gOpen = new CombatGround(7); gOpen.Build(0f, 0f, 0f, (x, y) => CombatGround.Open);
                var gShut = new CombatGround(7); gShut.Build(0f, 0f, 0f, (x, y) => Math.Abs(x) >= 1 ? CombatGround.Tile : CombatGround.Open);
                CommitBodyOut Resume(CombatGround g)
                {
                    var m = new CommitBodyMemory { Relocating = true, RelX = 0, RelY = -5, RelPath = new List<(int x, int y)> { (0, -5) }, RelAt = 0f, RelPausedAt = 1f };   // an old way that is still open
                    return AICombatCommit.Step(new CommitBodyIn { Now = 4f, Me = new V2(0f, 0f), HasTarget = true, Foe = new V2(0f, 4f), ChargeN = 2, Ground = g, Mode = CommitMode.Fight,
                        View = new ChargeView { phase = ChargePhase.Ready, pos = new V2(0f, 4f), dir = new V2(0f, -1f), targetKnown = true, capKnown = true, cooldownLeft = 3f } }, m, CP);
                }
                var ro = Resume(gOpen); var rs = Resume(gShut);
                Program.Check(ro.RelocateAgain && ro.RelWhy == "window" && !ro.NoPlace, "CMT 12 (re-review): the window over, the way is found again from here and said (relocate again why='window')");
                Program.Check(rs.NoPlace && !rs.RelocateAgain && rs.State != CommitBodyState.Relocate, "CMT 12 (re-review): found nothing — no place (run away), not the old path's cells from a new place");
                Program.Check(Src("AICombatScriptSkill.Commit.cs").Contains("again why='window'"), "CMT 12 wiring (re-review): the search after the window has its line");
            }
        }
        // ---- 13. review-2d1a-3 (확인 2·3·4)
        {
            // 확인 2: the hold between charges ends at once when the watch reads its target as another player
            Program.Check(!AICombatCommit.KeepsHeld(true, true, 4f, 8f, 1f, true, CP) && AICombatCommit.KeepsHeld(true, true, 4f, 8f, 1f, false, CP),
                "CMT 13 (확인 2): the held brute aimed at the host or a mate — no hold between its charges (the script takes only an enemy after me)");
            string cw = Src("AIChargeWatch.cs");
            Program.Check(cw.Contains("var curTgt = AIJumpRead.Resolve(em, c.targetEntity);")
                && cw.Contains("b.curTarget = curTgt; b.curTargetPlayer = curTgt != Entity.Null && em.Exists(curTgt) && em.HasComponent<PlayerGhost>(curTgt);")
                && cw.Contains("v.targetsOther = b.curTargetPlayer && b.curTarget != player;") && Src("AIBrain.CombatScript.cs").Contains("var cv0 = CombatScriptSkill.CommitView(f, player, out _);"),
                "CMT 13 wiring (확인 2): the watch resolves its target every frame; another player is targetsOther; the light keep asks it");

            // 확인 3: an open spot (Room) is one the side pick can step from — the same walkable distance (free run − 0.45)
            int checkedSpots = 0, cellsOnly = 0; bool same = true; string bad = "";
            foreach (int w in new[] { 2, 3 })
                foreach (var foe in new[] { new V2(-4f, 4f), new V2(-4f, 2f), new V2(4f, 3f), new V2(-3f, 4f), new V2(0f, 5f) })
                {
                    var g = new CombatGround(7); int ww = w;
                    g.Build(0f, 0f, 0f, (x, y) => Math.Abs(x) >= ww || Math.Abs(y) >= ww ? CombatGround.Tile : CombatGround.Open);
                    var me = new V2(0f, 0f);
                    float room = AICombatCommit.Room(g, me, foe, CP);
                    V2 l = (me - foe).Norm; float cells = Math.Max(g.FreeRun(0f, 0f, l.Left.x, l.Left.y, 3f), g.FreeRun(0f, 0f, -l.Left.x, -l.Left.y, 3f));
                    if (cells > CP.RoomNeed && room <= CP.RoomNeed) cellsOnly++;
                    var v = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0f, pos = foe, dir = l, aimAtMe = true, targetKnown = true };
                    AICombatCommit.PickSide(v, me, g, CP, out string pick, out _, out _, out bool forced);
                    checkedSpots++;
                    if (room > CP.RoomNeed + 1e-4f && forced) { same = false; bad += $" w{w} foe({foe.x},{foe.y}) room {room:F2} forced"; }
                }
            Program.Check(same && cellsOnly >= 1, $"CMT 13 (확인 3): over {checkedSpots} places (diagonal lines among them) a spot with room is one the side pick passes; {cellsOnly} looked open by the cells alone and are not taken{bad}");
            {
                // a diagonal case: the line from (-4,4), walls 2 tiles round — the cells show 2.0 free across, the walk covers 1.55
                var g = new CombatGround(7); g.Build(0f, 0f, 0f, (x, y) => Math.Abs(x) >= 2 || Math.Abs(y) >= 2 ? CombatGround.Tile : CombatGround.Open);
                float r = AICombatCommit.Room(g, new V2(0f, 0f), new V2(-4f, 3f), CP);
                var spot = AICombatCommit.FindOpen(g, new V2(0.9f, 0.9f), new V2(-4f, 3f), CP, CP.SearchSteps);
                Program.Check(r <= CP.RoomNeed && !(spot.Found && spot.X == 0 && spot.Y == 0), $"CMT 13 (확인 3): a diagonal line in a 3-tile room — no side room by the walkable distance ({r:F2}), so not an open spot");
            }

            // 확인 4: cs-brute-rest — the health flight's rest with a way out (제안 6)
            string rest = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "test-scripts", "cs-brute-rest.txt"));
            bool okR = AITestScriptRules.Parse(rest, out var rl, out string rer);
            Program.Check(okR && rest.Contains("/ai gemini hp onehit MushroomBrute") && rest.Contains("removetilearea wall -21 88 -21 92") && rest.Contains("placetilearea WallDirtBlock -29 83 -21 99 ring") && rest.Contains("startDist ≤ 3.0") && rest.Contains("answer=hold") && rest.Contains("mark begin cs-brute-rest")
                && File.ReadAllText(Path.Combine(Repo.Root, "Tools", "test-scripts", "cs-brute-low.txt")).Contains("남쪽 틈은 막았다"),
                $"CMT 13 (확인 4): cs-brute-rest — health at the one hit (live-3), a 5-tile way out in the west wall (off the charge's line), the rest's criteria (answer=hold, startDist ≤ 3.0); low as it was{(okR ? "" : ": " + rer)}");
        }
        // ---- 14. live-2d1a-2 (재실기 2) fixes
        {
            // 결함 A: the held brute's hold comes before the "nothing between" skip (a corridor's wall grazing the line closed it)
            string cs = Src("AIBrain.CombatScript.cs");
            int lt = cs.IndexOf("private static bool CombatScriptLightThreat("), keep = cs.IndexOf("AICombatCommit.KeepsHeld(true, true, f.Dist", lt), blk = cs.IndexOf("if (f.Blocked) continue;", lt);
            int endLt = cs.IndexOf("return false;", blk), again = cs.IndexOf("AICombatCommit.KeepsHeld(", blk);
            Program.Check(lt > 0 && keep > lt && blk > keep && (again < 0 || again > endLt),
                "CMT 14 (live-2 결함 A): the hold of the held brute is looked at before the blocked-line skip (narrow1: the line grazed the corridor's wall and the fight closed)");
            Program.Check(AICombatCommit.CarriesOver(7, 10f, 7, 15f, CP) && !AICombatCommit.CarriesOver(7, 10f, 8, 15f, CP) && !AICombatCommit.CarriesOver(7, 10f, 7, 25f, CP) && !AICombatCommit.CarriesOver(-1, 10f, -1, 10f, CP)
                && cs.Contains("st.CommitBody.Forced = run.CarryForced; st.CommitBody.ForcedTotal = run.CarryForcedTotal; st.CommitBody.Relocations = run.CarryRelocations;"),
                "CMT 14 (live-2 결함 A, 판단): the same brute taken again within 10 s of its fight closing keeps the place's forced count (another brute, later — not)");
            // 결함 B: the watch's HIT is a charge's size of drop in one frame, not hunger's 1~2
            Program.Check(!AICombatCommit.WatchHit(1) && !AICombatCommit.WatchHit(2) && AICombatCommit.WatchHit(26) && AICombatCommit.WatchHit(5)
                && Src("AIChargeWatch.cs").Contains("bool hit = b.hitSeen;") && Src("AIChargeWatch.cs").Contains("AICombatCommit.WatchHit(b.targetHpLast - th)"),
                "CMT 14 (live-2 결함 B): the watch counts a charge hit from one frame's drop of 5 or more during the charge (hunger's 1~2 was 46 of 58 HITs)");
            // 결함 C: the brute died on the frame it hit me — the tracked charge ends with that hit
            {
                var m = new CommitBodyMemory { TrackN = 3, TrackEndAt = -1f };
                bool f1 = AICombatCommit.FlushEnd(m, true, out var o);
                bool f2 = AICombatCommit.FlushEnd(m, true, out _);
                Program.Check(f1 && o.ChargeEnd && o.EndHit && o.EndN == 3 && m.ChargeHits == 1 && m.ChargeEnds == 1 && !f2, "CMT 14 (live-2 결함 C): a tracked charge whose brute is gone ends with this frame's hit (chargeHits 1), once");
                string sk = Src("AICombatScriptSkill.cs");
                Program.Check(sk.Contains("if (!commit && _st.CommitBody.TrackN >= 0) CommitFlush(") && sk.IndexOf("CommitFlush(now, false, \"the skill ends\")") < sk.IndexOf("AIBrain.CombatScriptSkillEnded(this, now);") && sk.IndexOf("CommitFlush(now, false, \"the skill ends\")") > 0,
                    "CMT 14 wiring (결함 C): the flush when the target is gone and at the skill's end, before the round line");
            }
            // 장면: narrow long, low/rest at the one-hit-down health, rest's pen
            string dir = Path.Combine(Repo.Root, "Tools", "test-scripts");
            string rest = File.ReadAllText(Path.Combine(dir, "cs-brute-rest.txt")), low = File.ReadAllText(Path.Combine(dir, "cs-brute-low.txt")), nar = File.ReadAllText(Path.Combine(dir, "cs-brute-narrow.txt"));
            int pen = rest.IndexOf("placetilearea WallDirtBlock -29 83 -21 99 ring"), gap = rest.IndexOf("removetilearea wall -21 88 -21 92");
            var hitCalc = AICombatFacts.Taken(new CombatTakenIn { Field = -1, Data = 58, MyMaxHp = 145, Me = new CombatMyEffects { Armor = 34, Read = true } }, P);
            Program.Check(pen > 0 && gap > pen && AICombatFacts.HitsICanTake(35, hitCalc.OneHit) <= P.OneHitDown && AICombatFacts.HitsICanTake(50, hitCalc.OneHit) > P.OneHitDown && low.Contains("/ai gemini hp onehit MushroomBrute") && rest.Contains("/ai gemini hp onehit MushroomBrute")
                && nar.Contains("/ai gemini spawn MushroomBrute -14 97") && nar.Contains("예상:") && low.Contains("예상:") && rest.Contains("예상:"),
                $"CMT 14 scenes (live-2; live-3: hp onehit) : low/rest start at the one-hit-down health — with iron armour 34 (one hit {hitCalc.OneHit}; at 50 it was not), rest's pen ring before its gap, narrow's corridor long (brute at its north end), times written");
        }
        // ---- 15. live-2d1a-3 (재실기 3) scenes: the start health follows the armour, the corridor holds two forced steps
        {
            // hp onehit: the brute's one hit as the rules reckon it with the armour of that round — one-hit-down at any armour
            // (live-3: armour 41 → one hit 29, so the fixed hp 35 left two hits to take and no health leave in 9 rounds)
            int OneHitAt(int armor, int max, out CombatHitTaken t)
            {
                t = AICombatFacts.Taken(new CombatTakenIn { Field = -1, Data = 58, MyMaxHp = max, Me = new CombatMyEffects { Armor = armor, Read = true } }, P);
                return AITestRules.OneHitHp(t, max);
            }
            bool every = true; string seen = "";
            foreach (int armor in new[] { 0, 20, 34, 41, 50, 58, 80 })
            {
                int hp = OneHitAt(armor, 163, out var t);
                // one hit can down me (the leave), and it is the highest such health: one more and it takes two (the fewest downs)
                every &= hp > 0 && hp == t.Max && AICombatFacts.HitsICanTake(hp, t.OneHit) <= P.OneHitDown && AICombatFacts.HitsICanTake(hp + 1, t.OneHit) > P.OneHitDown;
                seen += $" {armor}:{hp}";
            }
            int h34 = OneHitAt(34, 163, out _), h41 = OneHitAt(41, 163, out var t41);
            Program.Check(every && h34 == 35 && h41 == 29 && t41.Min == 25 && AICombatFacts.HitsICanTake(35, t41.OneHit) == 2,
                $"CMT 15 (live-3): hp onehit gives the one-hit-down health at any armour (armour:hp{seen}); at armour 41 the old hp 35 took two hits");
            var seenT = new CombatHitTaken { OneHit = 30, Src = "seen", Max = 30 }; var unkT = new CombatHitTaken { OneHit = 82, Src = "unknown(half max)" };
            Program.Check(OneHitAt(0, 40, out _) == 40 && AITestRules.OneHitHp(seenT, 163) == 0 && AITestRules.OneHitHp(unkT, 163) == 0 && AITestRules.IsOneHit("onehit") && AITestRules.IsOneHit("OneHit") && AITestRules.IsOneHit("한대") && !AITestRules.IsOneHit("35") && !AITestRules.IsOneHit(null)
                && AITestRules.FoeHp("1200", out int fh) && fh == 1200 && !AITestRules.FoeHp("0", out _) && !AITestRules.FoeHp("100001", out _) && !AITestRules.FoeHp("x", out _),
                "CMT 15 (live-3): hp onehit is capped at the max health and refuses a hit it did not reckon (seen / unknown); arena foehp takes 1..100000");
            string cmds = Src("AIBody.Commands.cs"), arena = Src("AICombat.cs");
            Program.Check(cmds.Contains("if (AITestRules.IsOneHit(parts[2]))") && cmds.Contains("(hpv = AITestRules.OneHitHp(ot, max)) <= 0") && cmds.Contains("ti.Me = AICombatRules.MyEffects(server, player, now); ti.MyMaxHp = maxHp;")
                && cmds.Contains("t = AICombatFacts.Taken(ti, CombatScriptParams.Default);")   // TPC 실기 결함 4: the script's own sources (AICombatFacts.TakenInFromFacts — the brute's charge damage there)
                && cmds.Contains("var ti = AICombatFacts.TakenInFromFacts(gm, kind.ToString());") && cmds.IndexOf("if (AITestRules.IsOneHit(parts[2]))") < cmds.IndexOf("AICombatSense.NoteTestHp(hpv);")
                && arena.Contains("else if (sub == \"foehp\") FoeHpCommand(server, parts);") && arena.Contains("h.maxHealth = Math.Max(h.maxHealth, hp); h.health = hp;"),
                "CMT 15 wiring (live-3): hp onehit reckons with the rules' own Taken and my effects now (the set health is still not a hit); arena foehp sets only the test's own living enemies");

            string dir = Path.Combine(Repo.Root, "Tools", "test-scripts");
            string low = File.ReadAllText(Path.Combine(dir, "cs-brute-low.txt")), rest = File.ReadAllText(Path.Combine(dir, "cs-brute-rest.txt")), nar = File.ReadAllText(Path.Combine(dir, "cs-brute-narrow.txt"));
            // (live-4: the health is set while still held — hold off comes after it and before the brute, CMT 16)
            bool OneHitScene(string t, string sc)
            {
                int off = t.IndexOf("\n/ai gemini hold off\n"), hp = t.IndexOf("\n/ai gemini hp onehit MushroomBrute\n"), spawn = t.IndexOf("\n/ai gemini spawn MushroomBrute "), b = t.IndexOf("\nmark begin " + sc + "\n");
                int ring = t.IndexOf("\n/ai gemini placetilearea WallDirtBlock -21 84 -7 98 ring\n"), south = t.IndexOf("\n/ai gemini placetilearea WallDirtBlock -21 83 -7 83\n"), tp = t.IndexOf("\n/ai gemini tp -14 88\n");
                return b > 0 && hp > b && off > hp && spawn > off && !t.Contains("\n/ai gemini hp 35\n") && ring > 0 && south > ring && tp > south;
            }
            bool Drops(string t) { int give = t.IndexOf("give WoodSword slot=0"); foreach (string it in new[] { "StoneskinPotion", "ShroomanBruteTrophy", "AncientGemstone", "MushroomHelm", "WitchDoctorHelm", "WitchDoctorPantsArmor" }) { int i = t.IndexOf("/ai gemini take " + it + "\n"); if (i < 0 || i > give) return false; } return true; }
            Program.Check(OneHitScene(low, "cs-brute-low") && OneHitScene(rest, "cs-brute-rest") && rest.IndexOf("placetilearea WallDirtBlock -28 87 -28 94") > rest.IndexOf("placetilearea WallDirtBlock -29 83 -21 99 ring") && rest.IndexOf("placetilearea WallDirtBlock -28 87 -28 94") > 0
                && Drops(low) && Drops(rest) && Drops(nar),
                "CMT 15 scenes (live-3, live-4): low/rest set the one-hit health (not hp 35) before the hold is let go and before the brute; the box's south wall two deep; rest's pen west wall two deep opposite the gap; the brute's drops taken out before the round");

            // narrow: where the second charge meets the AI. live-3: the AI keeps ~5.6 tiles south of the brute at the corridor's north
            // end (distAtGo 5.58) and each forced step moves it ~3.2 tiles further south (hit at 91.4, the next charge at ~88.2) —
            // that second spot must still be in the corridor (a tile to spare), with a room south of it; the brute outlives the
            // wood sword's two windows (≤ 10 swings × 45 each) so the relocation and a side step in the room are seen
            int Num(string t, string pre) { int i = t.IndexOf(pre); if (i < 0) return int.MinValue; i += pre.Length; int j = i; while (j < t.Length && (char.IsDigit(t[j]) || t[j] == '-')) j++; return int.TryParse(t.Substring(i, j - i), out int v) ? v : int.MinValue; }
            int corLo = Num(nar, "\n/ai gemini placetilearea WallDirtBlock -20 "), corLo2 = Num(nar, "\n/ai gemini placetilearea WallDirtBlock -13 "), boxLo = Num(nar, "\n/ai gemini placetilearea WallDirtBlock -21 "), spawnZ = Num(nar, "\n/ai gemini spawn MushroomBrute -14 "), foeHp = Num(nar, "\n/ai gemini arena foehp ");
            float second = spawnZ - 5.6f - 3.2f;
            int fhAt = nar.IndexOf("\n/ai gemini arena foehp "), we = nar.IndexOf("\nwait enemies>=1 5\n"), w60 = nar.IndexOf("\nwait 60\n");
            Program.Check(corLo == corLo2 && second >= corLo + 1 && corLo - 1 - boxLo >= 3 && foeHp > 2 * 10 * 45 && we > 0 && fhAt > we && w60 > fhAt && nar.Contains("z ≤ 85") && nar.Contains("/ai gemini tp -14 93"),
                $"CMT 15 scene cs-brute-narrow (live-3): the second charge's spot z≈{second:F1} is in the corridor z {corLo}~ with a room of {corLo - 1 - boxLo} rows south; the brute's health {foeHp} outlives two wood-sword windows (set once it is there)");
        }
        // ---- 16. live-2d1a-4 (재실기 4): the one-hit health is reckoned again at the armour of that health (wait onehit)
        OneHitSettleChecks(P);
        // ---- 17. 옮김 결함 고침 (2026-11-20, live-2d1a-4 narrow 'relocate … none' 3/3): the way away from it, the search again
        RelocateFixChecks(CP);
        // ---- 18. 재실기 5 후속 (live-2d1a-5): the test health set is no hurt in the vitals' history; the scenes fill hunger
        TestHpVitalsChecks();
        // ---- 22. 전투 후속 (2026-12-13): 종별 돌진 프로파일, 비-상한 순수 돌진종, 혼합 돌진 GuessCharge, BlindGuess, EatGap 무적/ChargeEatGap
        FollowupChargeAndBlindChecks(P);
    }

    // ---- 18: live-5 low·rest 9/9 'SELF-DEFENCE start: 체력이 줄어듦(-6)' at the hold off — wait onehit's second lowering
    // (35 -> 29, 0.5 s after hp onehit) was inside the vitals' 1.5 s look when the hold was let go 1.5 s later. The vitals'
    // history (a sample every 0.5 s, kept 12 s) is played here with the product's own look (AIBaseGuard.HurtWithin /
    // HpChangeWithin) and rebase (AITestRules.TestHpRebase).
    sealed class HpHist
    {
        public readonly List<(float t, int hp, int max)> S = new List<(float t, int hp, int max)>();
        public int Hp = 164, Max = 164; float _last = -999f;
        public void Tick(float now) { if (now - _last < 0.5f) return; _last = now; S.Add((now, Hp, Max)); while (S.Count > 0 && now - S[0].t > 12f) S.RemoveAt(0); }
        public void TestSet(int hp, bool rebase) { Hp = hp; if (rebase) AITestRules.TestHpRebase(S.Count, (i, v) => { var s = S[i]; s.hp = v; S[i] = s; }, hp); }
        public bool Hurt(float now) => AIBaseGuard.HurtWithin(S.Count, i => S[i].t, i => S[i].hp, i => S[i].max, AIBaseGuard.HurtSeconds, now);
        public int Change(float now) => AIBaseGuard.HpChangeWithin(S.Count, i => S[i].t, i => S[i].hp, 1.5f, now);
    }

    static void TestHpVitalsChecks()
    {
        // the live-5 timeline (low1 t=612.7 hp onehit 164 -> 35, t=613.2 lower #1 35 -> 29, t=614.7 settled, hold off at once),
        // frames every 0.02 s; self-defence looks every 0.5 s from the hold off (it does not look while held)
        string Run(bool rebase, float holdOff, out int firstChange, out bool realHit, out int sampleDrop)
        {
            var h = new HpHist(); firstChange = 0; realHit = false; sampleDrop = 0; var seen = new List<string>();
            bool held = true; float sdNext = holdOff; int prevHp = 164;
            for (int f = 0; f <= 1200; f++)
            {
                float now = f * 0.02f + 0.0001f;
                if (Math.Abs(now - 12.7f) < 0.01f) { h.TestSet(35, rebase); if (rebase) prevHp = 35; }
                if (Math.Abs(now - 13.2f) < 0.01f) { h.TestSet(29, rebase); if (rebase) prevHp = 29; }
                if (Math.Abs(now - 20.0f) < 0.01f) h.Hp = 4;   // a real charge hit (low2: 29 -> 4)
                int lost = AIBaseGuard.HurtAmount(prevHp, h.Hp, h.Max); if (lost > 0 && now < 20f) sampleDrop++; prevHp = h.Hp;   // the vitals tick's drop (prevHp moved with the set)
                h.Tick(now);
                if (held && now >= holdOff) held = false;
                if (!held && now >= sdNext)
                {
                    sdNext = now + 0.5f;
                    bool hurt = h.Hurt(now);
                    if (now < 20f && hurt) { seen.Add($"{now:F1}:{h.Change(now)}"); if (firstChange == 0) firstChange = h.Change(now); }
                    if (now >= 20f && now < 21.6f && hurt) realHit = true;
                }
            }
            return string.Join(",", seen);
        }
        string old = Run(false, 14.7f, out int oldChange, out bool oldReal, out int oldDrop);
        string now2 = Run(true, 14.7f, out int newChange, out bool newReal, out int newDrop);
        Program.Check(old != "" && oldChange == -6 && oldReal,
            $"CMT 18 (live-5, the bug as it was): without the rebase the hold off finds '체력이 줄어듦({oldChange})' — wait onehit's 35 -> 29 within the 1.5 s look (hurt at {old})");
        Program.Check(now2 == "" && newDrop == 0 && newReal,
            $"CMT 18 (재실기 5 후속): with the rebase no hurt at the hold off nor after it from hp onehit / wait onehit's lowering (hurt at '{now2}', tick drops {newDrop}), and the real hit 29 -> 4 after it is still a hurt ({newReal})");
        // a hold let go soon after a plain "hp N" (no 1.5 s settle): the look then reaches samples older than the last one before the set
        string early = Run(true, 13.3f, out _, out bool earlyReal, out _);
        Program.Check(early == "" && earlyReal, $"CMT 18 (재실기 5 후속): a hold off 0.1 s after the lowering — every older sample reads the set health too, no hurt (hurt at '{early}'); the real hit still is");

        // the look itself: the newest sample at least `seconds` old, else the oldest; none → no hurt / change 0
        var hh = new HpHist(); Program.Check(!hh.Hurt(1f) && hh.Change(1f) == 0 && AIBaseGuard.WindowStart(0, i => 0f, 1.5f, 1f) == -1, "CMT 18: an empty history — no hurt, no change");
        hh.Tick(0f); hh.Hp = 150; hh.Tick(0.5f); hh.Hp = 140; hh.Tick(1.0f);
        Program.Check(AIBaseGuard.WindowStart(3, i => hh.S[i].t, 1.5f, 1.0f) == 0 && hh.Change(1.0f) == -24 && hh.Hurt(1.0f) && AIBaseGuard.WindowStart(3, i => hh.S[i].t, 0.5f, 1.0f) == 1 && hh.Change(1.6f) == -24,
            "CMT 18: the look compares with the newest sample at least 1.5 s old (else the oldest) — 164 -> 140 is -24 and a hurt");
        // a lower max (hunger) is still no hurt; a raise by a test set (hp full) is none either
        var hm = new HpHist(); hm.Tick(0f); hm.Max = 125; hm.Hp = 125; hm.Tick(0.5f); hm.Tick(1.0f); hm.Tick(1.5f);
        var hf = new HpHist { Hp = 29 }; hf.Tick(0f); hf.TestSet(164, true); hf.Tick(0.5f);
        Program.Check(!hm.Hurt(1.6f) && !hf.Hurt(0.6f) && hf.S.TrueForAll(s => s.hp == 164), "CMT 18: a lower max (hunger 164 -> 125) is no hurt; hp full after a low health — no hurt, every sample reads the set health");

        // wiring: the vitals' looks are the core ones; both test health setters rebase the vitals' history (not hp down)
        string vit = Src("AICombat.cs"), cmds = Src("AIBody.Commands.cs");
        int tb = vit.IndexOf("public static void TestHpBaseline(int hp)"), tbEnd = tb >= 0 ? vit.IndexOf("\n    }", tb) : -1;
        int setHp = cmds.IndexOf("internal static void TestSetHp("), setEnd = setHp >= 0 ? cmds.IndexOf("\n    }", setHp) : -1;
        int hpCmd = cmds.IndexOf("                    h.health = hpv;\n");
        Program.Check(vit.Contains("public static bool HurtRecently(float seconds, float now) => AIBaseGuard.HurtWithin(_hist.Count, i => _hist[i].t, i => _hist[i].hp, i => _hist[i].maxHp, seconds, now);")
            && vit.Contains("public static int HpChange(float seconds, float now) => AIBaseGuard.HpChangeWithin(_hist.Count, i => _hist[i].t, i => _hist[i].hp, seconds, now);")
            && tb > 0 && vit.IndexOf("AITestRules.TestHpRebase(_hist.Count, (i, v) => { var s = _hist[i]; s.hp = v; _hist[i] = s; }, hp);", tb) is int r1 && r1 > tb && r1 < tbEnd
            && vit.IndexOf("if (_prevHp > 0) _prevHp = hp;", tb) is int r2 && r2 > tb && r2 < tbEnd
            && setHp > 0 && cmds.IndexOf("AIVitals.TestHpBaseline(hp);", setHp) is int v1 && v1 > setHp && v1 < setEnd
            && hpCmd > 0 && cmds.IndexOf("if (!down) AIVitals.TestHpBaseline(hpv);", hpCmd) is int v2 && v2 > hpCmd && v2 - hpCmd < 600,
            "CMT 18 wiring (재실기 5 후속): HurtRecently / HpChange are the core looks; hp N / hp full / hp onehit and wait onehit's lowering rebase the vitals' history and its last health (hp down does not)");

        // 일 4 (live-5: Gemini's max 164 -> 125 as hunger fell 45 -> 1 — the game's starving penalty below 25): every round fills hunger before hp full
        string dir = Path.Combine(Repo.Root, "Tools", "test-scripts"); var bad = new List<string>();
        foreach (string sc in new[] { "cs-brute-narrow", "cs-brute-low", "cs-brute-rest" })
        {
            string t = File.ReadAllText(Path.Combine(dir, sc + ".txt")).Replace("\r\n", "\n");
            int hu = t.IndexOf("\n/ai gemini hunger 100\n"), w1 = hu >= 0 ? t.IndexOf("\nwait 1\n", hu) : -1, full = t.IndexOf("\n/ai gemini hp full\n");
            if (!(hu > 0 && w1 > hu && full > w1 && t.IndexOf("\nmark begin " + sc + "\n") > full)) bad.Add(sc);
        }
        Program.Check(bad.Count == 0, $"CMT 18 (일 4): narrow / low / rest fill hunger (hunger 100) a second before hp full, before the round{(bad.Count > 0 ? ": not in " + string.Join(", ", bad) : "")}");
    }

    // ---- 17: the open-spot search begins where the second forced charge stopped — 0.2~0.8 tiles from me in a 1-tile corridor.
    // ① a step AWAY from it may pass within SearchPathFoeMin (never toward it, never past it); ② a first search shut only by
    // the cells beside it is made again while its charge gap lasts (one line at the end)
    static bool NarrowWall(int x, int y)
    {
        // cs-brute-narrow: ring (-21,80)~(-7,98); walls x -20..-15 and -13..-8 at z 86..97 — the corridor x = -14, z 86~97; the room z 81~85
        if (x < -21 || x > -7 || y < 80 || y > 98) return false;
        if (x == -21 || x == -7 || y == 80 || y == 98) return true;
        return y >= 86 && y <= 97 && x != -14;
    }
    static CombatGround GroundAt(V2 me, Func<int, int, bool> wall) { var g = new CombatGround(7); g.Build(me.x, me.y, 0f, (x, y) => wall(x, y) ? CombatGround.Tile : CombatGround.Open); return g; }
    // the path's rule (review-2d1a-4 중-1: from my BODY, as it walks): every step that starts or ends within SearchPathFoeMin
    // of it — the first from my body, the rest between cell centres — is a step away (the distance grows, the nearest point
    // of the step is where it starts)
    static bool PathAway(V2 me, V2 foe, List<(int x, int y)> path, CommitProfile CP, out string bad)
    {
        bad = "";
        var from = me; bool first = true;
        foreach (var c in path)
        {
            var to = new V2(c.x, c.y);
            bool near = (to - foe).Len <= CP.SearchPathFoeMin || first && (from - foe).Len <= CP.SearchPathFoeMin;
            if (near && !((to - foe).Len > (from - foe).Len && V2.Dot(to - from, from - foe) > 0f)) { bad = $"({c.x},{c.y})"; return false; }
            from = to; first = false;
        }
        return true;
    }
    // the nearest the walked line (my body → the cells) comes to it
    static float PathNear(V2 me, V2 foe, List<(int x, int y)> path)
    {
        float best = (me - foe).Len; var a = me;
        foreach (var c in path)
        {
            var b = new V2(c.x, c.y); var ab = b - a; float l2 = V2.Dot(ab, ab);
            float t = l2 < 1e-9f ? 0f : Math.Max(0f, Math.Min(1f, V2.Dot(foe - a, ab) / l2));
            best = Math.Min(best, (a + ab * t - foe).Len); a = b;
        }
        return best;
    }
    static CommitBodyOut StepAt(CommitBodyMemory m, CommitProfile CP, float now, V2 me, V2 foe, Func<int, int, bool> wall, int n, ChargePhase ph, float cd = -1f, bool capOff = false, float vuln = 0f)
        => AICombatCommit.Step(new CommitBodyIn { Now = now, Me = me, HasTarget = true, Foe = foe, ChargeN = n, Ground = GroundAt(me, wall), Mode = CommitMode.Fight, HandReady = true, CapOff = capOff,
            View = new ChargeView { phase = ph, pos = foe, dir = new V2(0f, -1f), aimAtMe = ph == ChargePhase.Anticipation || ph == ChargePhase.Charging, targetKnown = true, capKnown = true, capOff = capOff, vulnLeft = vuln, cooldownLeft = cd } }, m, CP);

    static void RelocateFixChecks(CommitProfile CP)
    {
        // (a) live-2d1a-4 narrow1~3: the AI and the brute on the frame the second forced charge ended (impl-2d1a.md 재실기 4, 일 2).
        // narrow1·2: my body south of it (the room's side) — the room. narrow3 (review-2d1a-4 중-1, HEAD (b)): my body 0.19 NORTH
        // of it — the way south passes it: not the south room (the search again / no place / the flight take it)
        var live = new[] { ("narrow1", new V2(-14.0f, 89.7f), new V2(-14.05f, 90.48f)), ("narrow2", new V2(-14.1f, 90.4f), new V2(-13.95f, 90.49f)), ("narrow3", new V2(-13.6f, 91.4f), new V2(-14.04f, 91.21f)) };
        string seen = ""; bool allIn = true;
        foreach (var (name, me, foe) in live)
        {
            var s = AICombatCommit.FindOpen(GroundAt(me, NarrowWall), me, foe, CP, CP.SearchSteps);
            bool south = name != "narrow3";
            bool inRoom = s.Found && s.Y >= 81 && s.Y <= 85 && s.X >= -20 && s.X <= -8;
            bool away = !s.Found || PathAway(me, foe, s.Path, CP, out _) && PathNear(me, foe, s.Path) >= (me - foe).Len - 1e-3f;
            allIn &= away && (south ? inRoom && s.Path.TrueForAll(c => c.y <= CombatGround.TileOf(me.y)) : !inRoom);
            seen += $" {name}: found={s.Found} at=({s.X},{s.Y}) steps={s.Steps} near={(s.Found ? PathNear(me, foe, s.Path) : -1f):F2}/{(me - foe).Len:F2}{(away ? "" : " NOT AWAY")}";
        }
        Program.Check(allIn, $"CMT 17 (옮김 결함 고침 ①, live-4 narrow; 중-1): body south of the brute (narrow1·2, 0.8 / 0.2 tiles) — the search walks away from it to the room z 81~85; body north of it (narrow3) — not the south room (never past it) —{seen}");

        // (b) the same three in the duel model. narrow1·2: the relocation starts on that frame, a window on the way is struck (A1),
        // the search after it finds the way again, the AI arrives in the room; no 'no place'. narrow3: one retry line, never a
        // relocation into the room, and its end ('no place') inside the gap — before its next anticipation
        string runs = ""; bool arrived = true;
        foreach (var (name, me, foe) in live)
        {
            var d = new Duel { Me = me, B = foe, PerSwing = 5f, Ph = ChargePhase.Vulnerable, PhT = 0.02f, N = 2 };
            for (int x = -22; x <= -6; x++) for (int y = 79; y <= 99; y++) if (NarrowWall(x, y)) d.Walls.Add((x, y));
            d.M.Forced = 2; d.M.ForcedTotal = 2; d.M.SideN = 2;
            d.Run(7f);
            int st = d.Outs.FindIndex(o => o.RelocateStart), ar = d.Outs.FindIndex(o => o.RelocateArrived), rt = d.Outs.FindIndex(o => o.RelocateRetry), np = d.Outs.FindIndex(o => o.NoPlace);
            bool ok;
            if (name != "narrow3") ok = st == 0 && ar > st && d.Outs[ar].RelY >= 81 && d.Outs[ar].RelY <= 85 && d.NoPlace == 0;
            else ok = rt == 0 && !d.Outs.Exists(o => (o.RelocateStart || o.RelocateAgain) && o.RelY <= 85) && np > rt && d.Outs[np].RelWhy.Contains("쿨다운") && d.Outs[np].State != CommitBodyState.Hold && d.Outs[np].State != CommitBodyState.Back;
            arrived &= ok;
            runs += $" {name}: retry@{rt} start@{st} arrived@{ar} to={(ar >= 0 ? d.Outs[ar].RelX + "," + d.Outs[ar].RelY : "-")} none@{np}{(np >= 0 ? " '" + d.Outs[np].RelWhy + "'" : "")}";
        }
        Program.Check(arrived, $"CMT 17 (①, live-4 narrow in the duel; 중-1·2): narrow1·2 relocate start on the frame after the second forced charge and arrive in the room z 81~85; narrow3 searches again and ends with 'no place' in its cooldown, never past it —{runs}");

        // (c) never toward it, never past it: a 1-tile corridor x = 0 with a room 4 steps north (beyond the brute, 0.45 north of
        // my cell) and a room 5 steps south — the farther south room, by a path that only moves away
        bool Cross(int x, int y) => !(x == 0 && y >= -4 && y <= 2 || y >= 3 && y <= 7 && Math.Abs(x) <= 4 || y >= -7 && y <= -5 && Math.Abs(x) <= 4);
        var cme = new V2(0f, 0f); var cfoe = new V2(0.05f, 0.45f);
        var cs = AICombatCommit.FindOpen(GroundAt(cme, Cross), cme, cfoe, CP, CP.SearchSteps);
        Program.Check(cs.Found && cs.Y <= -5 && cs.Path.TrueForAll(c => c.y < 0) && PathAway(cme, cfoe, cs.Path, CP, out _),
            $"CMT 17 (①): the brute 0.45 tiles north of my cell, a room 4 steps north past it and one 5 steps south — the south room, every step away (at=({cs.X},{cs.Y}) steps={cs.Steps}; the north room is past it)");
        Program.Check(!AICombatCommit.AwayStep(new V2(0f, 0f), new V2(0f, 1f), cfoe) && AICombatCommit.AwayStep(new V2(0f, 0f), new V2(0f, -1f), cfoe)
            && !AICombatCommit.AwayStep(new V2(0f, 0f), new V2(1f, 0f), new V2(0.3f, 0.6f)) && !AICombatCommit.AwayStep(new V2(0f, 0f), new V2(0f, 1f), new V2(0f, 2f)),
            "CMT 17 (①): AwayStep — past it (0.45 → 0.55, farther but across it) no; straight away yes; beside it with the nearest point inside the step no; toward it no");
        // (c2) review-2d1a-4 중-1: a 3-tile corridor (x -15~-13), my body (-14, 90.45) north-east of the brute (-14.3, 90.1) in the
        // same cell — straight south by the cell centre grazes it at 0.30; judged from the body the way goes round it (or none)
        bool Wide(int x, int y) => NarrowWall(x, y) && !(y >= 86 && y <= 97 && x >= -15 && x <= -13);
        var wme = new V2(-14f, 90.45f); var wfoe = new V2(-14.3f, 90.1f);
        var ws = AICombatCommit.FindOpen(GroundAt(wme, Wide), wme, wfoe, CP, CP.SearchSteps);
        float wnear = ws.Found ? PathNear(wme, wfoe, ws.Path) : -1f;
        Program.Check(!ws.Found || wnear >= (wme - wfoe).Len - 1e-3f && PathAway(wme, wfoe, ws.Path, CP, out _),
            $"CMT 17 (중-1): a 3-tile corridor, my body beside the brute in its cell — the walked line never comes nearer than where I stand ({(wme - wfoe).Len:F2}; nearest {wnear:F2}, found={ws.Found} at=({ws.X},{ws.Y}))");
        Program.Check(AICombatCommit.StepClear(new V2(-13.6f, 91.4f), new V2(-14f, 90f), new V2(-14.04f, 91.21f), true, CP) == false
            && AICombatCommit.StepClear(new V2(-14f, 91f), new V2(-14f, 90f), new V2(-14.04f, 91.21f), false, CP),
            "CMT 17 (중-1): narrow3's first step south — refused from the body (0.19 past it), the same step between cell centres passes (the body is what walks)");
        // out of its 1.5 tiles nothing changed: the keep's search (KeepSeekSteps, from 3~4.5 tiles) and the trap's corridor
        var tme = new V2(0f, -2f); var tfoe = new V2(0f, 5f);
        bool TrapWall(int x, int y) => x != 0;
        var ts = AICombatCommit.FindOpen(GroundAt(tme, TrapWall), tme, tfoe, CP, CP.SearchSteps);
        Program.Check(!ts.Found, "CMT 17 (①): a long 1-tile corridor (the trap) — still no open spot");

        // (d) ② the search again: an L corner — the corridor turns east under the brute (0.3, 0.6 from my cell): east passes
        // beside it (the nearest point inside the step), north is toward it; a room east (x 5~7). First frame: not 'no place'
        // but one retry line; 0.4 s later I have backed off east to (2.2, 0): found, relocate start (one of the fight's three)
        bool L(int x, int y) => !(x == 0 && y >= 0 && y <= 2 || y == 0 && x >= 0 && x <= 4 || x >= 5 && x <= 7 && Math.Abs(y) <= 3);
        var lfoe = new V2(0.3f, 0.6f);
        {
            var m = new CommitBodyMemory { Forced = 2, ForcedTotal = 2, SideN = 2 };
            var o1 = StepAt(m, CP, 1.0f, new V2(0f, 0f), lfoe, L, 2, ChargePhase.Vulnerable);
            bool retrying1 = m.Retrying; int rel1 = m.Relocations;
            var o2 = StepAt(m, CP, 1.1f, new V2(0.5f, 0f), lfoe, L, 2, ChargePhase.Vulnerable);
            int triesBefore = m.RetryTries;
            var o3 = StepAt(m, CP, 1.4f, new V2(2.2f, 0f), lfoe, L, 2, ChargePhase.Vulnerable);
            Program.Check(o1.RelocateRetry && !o1.NoPlace && !o1.RelocateStart && retrying1 && rel1 == 0 && o1.RelWhy.StartsWith("걷는 칸 지도 10걸음 안에 열린 자리 없음(")
                && !o2.RelocateRetry && !o2.NoPlace && triesBefore == 0
                && o3.RelocateStart && o3.RelX >= 5 && !m.Retrying && m.Relocating && m.Relocations == 1 && o3.RelWhy.Contains("다시 찾기 1번째"),
                $"CMT 17 (②): a first search shut by the cells beside it — no 'no place', one retry line ('{o1.RelWhy}'); not again within 0.25 s; found once I backed off (relocate start why='{o3.RelWhy}' to=({o3.RelX},{o3.RelY}))");
        }
        // (d2) review-2d1a-4 중-2: the gap closes in its cooldown — vulnerable 3.6 s, then Ready with the cooldown 1.05 s running
        // down: 'no place' once at cooldownLeft ≤ RetryEndCooldown (0.5), in Ready, before its anticipation; none at the anticipation
        {
            var m = new CommitBodyMemory { Forced = 2, ForcedTotal = 2, SideN = 2 };
            int nonesBefore = 0, retryLines = 0; float noneAt = -1f, noneCd = -9f; string noneWhy = ""; ChargePhase nonePh = ChargePhase.Other;
            for (int k = 0; k <= 46; k++)
            {
                float t = 1.0f + k * 0.1f; bool vul = t < 4.6f - 1e-4f; float cd = vul ? -1f : 1.05f - (t - 4.6f);
                var o = StepAt(m, CP, t, new V2(0f, 0f), lfoe, L, 2, vul ? ChargePhase.Vulnerable : ChargePhase.Ready, cd);
                if (o.RelocateRetry) retryLines++;
                if (o.NoPlace) { if (noneAt < 0f) { noneAt = t; noneCd = cd; noneWhy = o.RelWhy; nonePh = vul ? ChargePhase.Vulnerable : ChargePhase.Ready; } else nonesBefore++; }
            }
            var ant = StepAt(m, CP, 5.75f, new V2(0f, 0f), lfoe, L, 3, ChargePhase.Anticipation);
            Program.Check(retryLines == 1 && noneAt > 0f && nonesBefore == 0 && nonePh == ChargePhase.Ready && noneCd <= CP.RetryEndCooldown + 1e-3f && noneCd > CP.RetryEndCooldown - 0.1f - 1e-3f
                && noneWhy.StartsWith("걷는 칸 지도 10걸음 안에 열린 자리 없음(") && noneWhy.Contains("쿨다운") && !ant.NoPlace && !m.Retrying,
                $"CMT 17 (중-2): no way through the gap — one retry line, then 'no place' once in its cooldown (at {noneAt:F2}s, cooldown {noneCd:F2} ≤ {CP.RetryEndCooldown:F2} left, phase {nonePh}), nothing at its anticipation (why='{noneWhy}')");
            var mu = new CommitBodyMemory { Forced = 2, ForcedTotal = 2, SideN = 2 };
            StepAt(mu, CP, 1f, new V2(0f, 0f), lfoe, L, 2, ChargePhase.Vulnerable);
            var ou = StepAt(mu, CP, 1.1f, new V2(0f, 0f), lfoe, L, 2, ChargePhase.Ready, -1f);
            var mb = new CommitBodyMemory { Forced = 2, ForcedTotal = 2, SideN = 2 };
            var ob = StepAt(mb, CP, 1f, new V2(0f, 0f), lfoe, L, 2, ChargePhase.Ready, 0.3f);
            Program.Check(ou.NoPlace && ou.RelWhy.Contains("쿨다운 모름") && ob.NoPlace && !ob.RelocateRetry && !mb.Retrying,
                "CMT 17 (중-2): a cooldown not known ends the gap at once ('쿨다운 모름'); a first search already in the last 0.5 s is not made again (no place at once)");
        }
        // the fallback: its anticipation seen with no cooldown before it — 'no place' once there, with the tries
        {
            var m = new CommitBodyMemory { Forced = 2, ForcedTotal = 2, SideN = 2 };
            int nonesBefore = 0, retryLines = 0; CommitBodyOut last = default;
            for (float t = 1.0f; t < 2.9f; t += 0.1f) { var o = StepAt(m, CP, t, new V2(0f, 0f), lfoe, L, 2, ChargePhase.Vulnerable); if (o.NoPlace) nonesBefore++; if (o.RelocateRetry) retryLines++; }
            last = StepAt(m, CP, 3.0f, new V2(0f, 0f), lfoe, L, 3, ChargePhase.Anticipation);
            Program.Check(nonesBefore == 0 && retryLines == 1 && last.NoPlace && !m.Retrying && last.RelWhy.StartsWith("걷는 칸 지도 10걸음 안에 열린 자리 없음(") && last.RelWhy.Contains("다음 돌진") && m.RetryTries >= 5 && m.RetryTries <= 7,
                $"CMT 17 (②): its anticipation came with no cooldown seen — one retry line, then one 'no place' there with the tries ({m.RetryTries} tries every {CP.RetrySeconds:F2}s; why='{last.RelWhy}')");
        }
        // at most RetryMax: a gap that does not end (vulnerable on and on) — 'no place' on the RetryMax-th try, once
        {
            var m = new CommitBodyMemory { Forced = 2, ForcedTotal = 2, SideN = 2 };
            int nones = 0; float noneAt = -1f;
            for (int k = 0; k <= 40; k++) { float t = 1f + k * 0.25f; var o = StepAt(m, CP, t, new V2(0f, 0f), lfoe, L, 2, ChargePhase.Vulnerable); if (o.NoPlace) { nones++; if (noneAt < 0f) noneAt = t; } }
            Program.Check(nones == 1 && Math.Abs(noneAt - (1f + CP.RetryMax * CP.RetrySeconds)) < 0.01f && CP.RetryMax * CP.RetrySeconds >= AIChargeMath.Vulnerable + 1.0f,
                $"CMT 17 (②): at most {CP.RetryMax} tries ({CP.RetryMax * CP.RetrySeconds:F1}s ≥ the gap: vulnerable {AIChargeMath.Vulnerable:F1} + cooldown 1.0) — one 'no place' at {noneAt:F2}s ({nones})");
        }
        // (d3) review-2d1a-4 (HEAD): the search again → found while its window is open (the start; the window struck first, A1) →
        // the window over → the way found again from where the strike left me (again why='window')
        {
            var m = new CommitBodyMemory { Forced = 2, ForcedTotal = 2, SideN = 2 };
            var r1 = StepAt(m, CP, 1.0f, new V2(0f, 0f), lfoe, L, 2, ChargePhase.Vulnerable, -1f, true, 3.0f);
            var r2 = StepAt(m, CP, 1.3f, new V2(2.2f, 0f), lfoe, L, 2, ChargePhase.Vulnerable, -1f, true, 2.7f);
            bool paused = m.Relocating && m.RelPausedAt >= 0f;
            var r3 = StepAt(m, CP, 4.0f, new V2(1.2f, 0f), lfoe, L, 2, ChargePhase.Ready, 0.9f, false, 0f);
            Program.Check(r1.RelocateRetry && r2.RelocateStart && r2.RelWhy.Contains("다시 찾기") && (r2.State == CommitBodyState.Close || r2.State == CommitBodyState.Punish) && paused
                && r3.RelocateAgain && r3.RelWhy == "window" && r3.RelX >= 5 && !r3.NoPlace && m.Relocating && m.Relocations == 1,
                $"CMT 17 (HEAD): retry → found in the window (relocate start, the window struck first: {r2.State}) → the window over: again why='window' to=({r3.RelX},{r3.RelY}) from where the strike left me");
        }
        // not made again where no spot would be even with the cells beside it walkable (the trap): 'no place' at once, as before
        {
            var m = new CommitBodyMemory { Forced = 2, ForcedTotal = 2, SideN = 2 };
            var o = StepAt(m, CP, 1f, new V2(0f, 3.6f), new V2(0f, 4.3f), TrapWall, 2, ChargePhase.Vulnerable);
            Program.Check(o.NoPlace && !o.RelocateRetry && !m.Retrying && o.RelWhy == "걷는 칸 지도 10걸음 안에 열린 자리 없음",
                $"CMT 17 (②): the trap's long corridor (the brute beside me, no room anywhere) — no place at once, the old words ('{o.RelWhy}')");
            var mr = new CommitBodyMemory { Forced = 2, ForcedTotal = 2, Relocations = CP.MaxRelocations };
            var or = StepAt(mr, CP, 1f, new V2(0f, 0f), lfoe, L, 2, ChargePhase.Vulnerable);
            Program.Check(or.NoPlace && !or.RelocateRetry && or.RelWhy.StartsWith("옮김 3번 뒤"), "CMT 17 (②): the fight's relocations used up — no place at once, not searched again");
            // running away (DodgeOnly) drops it, said once (사-1); a retake (ClearTransient) drops it
            var md = new CommitBodyMemory { Forced = 2, ForcedTotal = 2, SideN = 2 };
            StepAt(md, CP, 1f, new V2(0f, 0f), lfoe, L, 2, ChargePhase.Vulnerable);
            bool was = md.Retrying;
            var od = AICombatCommit.Step(new CommitBodyIn { Now = 1.5f, Me = new V2(0f, 0f), HasTarget = true, Foe = lfoe, ChargeN = 3, Ground = GroundAt(new V2(0f, 0f), L), Mode = CommitMode.DodgeOnly,
                View = new ChargeView { phase = ChargePhase.Anticipation, pos = lfoe, dir = new V2(0f, -1f), aimAtMe = true, targetKnown = true } }, md, CP);
            var mc = new CommitBodyMemory { Forced = 2, SideN = 2 }; StepAt(mc, CP, 1f, new V2(0f, 0f), lfoe, L, 2, ChargePhase.Vulnerable); bool wasC = mc.Retrying; mc.ClearTransient();
            Program.Check(was && !md.Retrying && !od.NoPlace && od.RetryDropped && od.RelWhy.StartsWith("달아남으로 버림") && wasC && !mc.Retrying,
                $"CMT 17 (②, 사-1): running away (DodgeOnly) drops the search again with one line ('{od.RelWhy}'), a retake drops it — no late 'no place'");
        }
        // the wiring: the retry line, its dropped end, the tally counts retry apart from start / none
        string cm = Src("AICombatScriptSkill.Commit.cs"), tally = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "combat-script-tally.mjs"));
        Program.Check(cm.Contains("if (o.RelocateRetry)") && cm.Contains("} retry why='{o.RelWhy}'") && cm.Contains("if (o.RetryDropped) AIPlayerSpikeMod.Log(") && cm.Contains("} dropped why='{o.RelWhy}'")
            && tally.Contains("else if (/ retry /.test(s)) c.relocateRetry++;"),
            "CMT 17 wiring (②, 사-1): the skill says the search again once (relocate … retry), its end is the start / none / dropped line; cs-tally counts retry apart");

        // (e) review-2d1a-4 중-3 / 사-3: the test health setters move the watch's HP baseline too (no '체력 감소'
        // after hold off), and wait onehit is refused without testcmds.on
        string cmds = Src("AIBody.Commands.cs"), loop = Src("AIBrain.Loop.Motion.cs"), ts2 = Src("AITestScript.cs");
        int setHp = cmds.IndexOf("internal static void TestSetHp("), setEnd = setHp >= 0 ? cmds.IndexOf("\n    }", setHp) : -1;
        int hpCmd = cmds.IndexOf("                    h.health = hpv;\n");
        Program.Check(loop.Contains("internal static void TestHpBaseline(int hp) { if (_hpAtLastCall > 0) _hpAtLastCall = hp; }")
            && setHp > 0 && cmds.IndexOf("AIBrain.TestHpBaseline(hp);", setHp) is int b1 && b1 > setHp && b1 < setEnd
            && hpCmd > 0 && cmds.IndexOf("if (!down) AIBrain.TestHpBaseline(hpv);", hpCmd) is int b2 && b2 > hpCmd && b2 - hpCmd < 400,
            "CMT 17 (중-3): hp N / hp onehit and wait onehit's lowering update the watch baseline so releasing hold does not create an HP drop");
        int oh = ts2.IndexOf("public TestWait OneHit("), ohOn = ts2.IndexOf("if (!AIBody.TestCommandsOn) { why = \"testcmds.on 없음(시험 명령 꺼짐)\"; return TestWait.Error; }", Math.Max(0, oh)), ohSet = ts2.IndexOf("AIBody.TestSetHp(Server, p, target);", Math.Max(0, oh));
        Program.Check(oh > 0 && ohOn > oh && ohSet > ohOn, "CMT 17 (사-3): wait onehit checks testcmds.on before it may set the health (refused at once, as a test command)");
        RunFleeFix();
    }

    // ==== CMT 19 — flee 고침 (2026-11-20, live-2d1a-5 일 2·3; Core/AICombatFlee.cs AwayCap / OnArrival / NearerCharger)
    //   (a) the open tile away is scored up to max(FleeAwayTiles, FleeClearTiles) + 1 = 11: a re-plan at 9.x tiles in the rest
    //       scene's pen finds a tile past the escape line, and its arrival is Escaped
    //   (b) an arrival with no next leg and nobody within FleeClearTiles is Escaped whatever the leg (the Toward leg 11~13 tiles off);
    //       the Escaped goes on to the rest (제안 6: FleeRest → Hold for the charge category)
    //   (c) against a charging beast no leg comes nearer to it (low2: the re-target back to the south wall the brute stood at)
    static bool RestPen(int x, int y) => x >= -28 && x <= -22 && y >= 84 && y <= 98 || x == -21 && y >= 88 && y <= 92 || x >= -20 && x <= -8 && y >= 85 && y <= 97;
    static bool Low2Box(int x, int y) => x >= -20 && x <= -8 && y >= 84 && y <= 97;
    static float D(float ax, float ay, float bx, float by) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
    static CombatFlightIn FleeIn((int x, int y) start, float fx, float fy, Func<int, int, bool> open, bool charger)
        => new CombatFlightIn { Start = start, MeX = start.x, MeY = start.y, Foes = new List<KeepAwayFoe> { new KeepAwayFoe(fx, fy, 3f) }, Open = open,
            ChaserDist = D(start.x, start.y, fx, fy), ChaserZone = 2.5f, PreferRetreat = true, HasCharger = charger, ChargerX = fx, ChargerY = fy };

    public static void RunFleeFix()
    {
        var P = new CombatScriptParams();
        Program.Check(AICombatFlee.AwayCap(P) == 11f && P.FleeAwayTiles == 8f && P.FleeClearTiles == 10f && P.FleeChargerNearTol == 0.5f,
            "CMT 19 (a): the open tile away is scored up to max(8, 10) + 1 = 11 tiles from the nearest enemy (past the 10-tile escape); the charger tolerance is 0.5 tile");

        // ---- (a) live-5 rest: the brute stopped at (-14, 84.9), the AI stood in the pen at (-23, 84) 9.0 tiles off and re-planned
        {
            var fi = FleeIn((-23, 84), -14f, 84.9f, RestPen, true); fi.AwayOnly = true;
            var r = AICombatFlee.PlanFlight(fi, P);
            float dd = r.Ok ? D(r.Dest.x, r.Dest.y, -14f, 84.9f) : -1f;
            Program.Check(r.Ok && r.Kind == CombatFlightKind.Away && dd > P.FleeClearTiles && !AICombatFlee.NearerCharger(fi, r.Way, P),
                $"CMT 19 (a) live-5 rest: the re-plan at 9.0 tiles in the pen finds an open tile away past 10 tiles ({r.Dest} {dd:F1} tiles, ok={r.Ok} '{r.Why}')");
            // the flight as the body runs it: the Away leg arrives at 9.0 (still near) → re-planned → arrives past 10 → Escaped
            var first = AICombatFlee.OnArrival(true, 9.04f < P.FleeClearTiles, () => AICombatFlee.PlanFlight(fi, P).Ok);
            var then = AICombatFlee.OnArrival(true, dd < P.FleeClearTiles, () => false);
            Program.Check(first == AICombatFlee.Arrival.Replanned && then == AICombatFlee.Arrival.Escaped,
                $"CMT 19 (a) live-5 rest: arrived at 9.0 tiles → {first}, at the new tile {dd:F1} tiles → {then} (was: ① → FoughtOn)");
            // the other 9.x stands of live-5 (rest1 #7 9.0~9.7): each finds a tile past 10
            int bad = 0;
            foreach (var s in new[] { (-23, 85), (-23, 86), (-22, 88), (-23, 90) })
            {
                var f2 = FleeIn(s, -14f, 84.9f, RestPen, true); f2.AwayOnly = true;
                var r2 = AICombatFlee.PlanFlight(f2, P);
                if (!(r2.Ok && D(r2.Dest.x, r2.Dest.y, -14f, 84.9f) > P.FleeClearTiles)) bad++;
            }
            Program.Check(bad == 0, $"CMT 19 (a): from 9.0~9.9 tiles in the pen every re-plan finds a tile past 10 ({bad} not)");
        }

        // ---- (b) an arrival with no next leg and the chaser past FleeClearTiles: Escaped whatever the leg
        {
            Func<int, int, bool> pocket = (x, y) => x >= 0 && x <= 1 && y >= 0 && y <= 1;   // no tile nearer the retreat point, none farther from it
            bool Replan(float foeX) { var fi = FleeIn((0, 0), foeX, 0f, pocket, true); fi.HasRetreat = true; fi.RetreatTile = (-20, 0); fi.RetreatLabel = "물러날 곳"; fi.RetreatFail = "열린 길 없음"; return AICombatFlee.PlanFlight(fi, P).Ok; }
            var far = AICombatFlee.OnArrival(false, 12f < P.FleeClearTiles, () => Replan(12f));
            var far13 = AICombatFlee.OnArrival(false, 13.5f < P.FleeClearTiles, () => Replan(13.5f));
            var none = AICombatFlee.OnArrival(false, false, () => { var fi = FleeIn((0, 0), 12f, 0f, pocket, false); fi.Foes = new List<KeepAwayFoe>(); return AICombatFlee.PlanFlight(fi, P).Ok; });
            var near = AICombatFlee.OnArrival(false, 9f < P.FleeClearTiles, () => Replan(9f));
            Program.Check(!Replan(12f) && far == AICombatFlee.Arrival.Escaped && far13 == AICombatFlee.Arrival.Escaped && none == AICombatFlee.Arrival.Escaped,
                $"CMT 19 (b) live-5 rest1 #8 / rest4 #13: a Toward leg arrives, no next leg, the brute 12 / 13.5 tiles off or none in view → Escaped ({far} / {far13} / {none}; was ①)");
            Program.Check(near == AICombatFlee.Arrival.CannotFlee && AICombatFlee.OnArrival(true, false, () => throw new Exception("no re-plan")) == AICombatFlee.Arrival.Escaped
                && AICombatFlee.OnArrival(false, false, () => true) == AICombatFlee.Arrival.Replanned,
                "CMT 19 (b): still near with no next leg → ① as before; an open tile away reached with nobody near ends without a re-plan; a Toward leg with a next leg goes on");
            // Re-entry after health escape uses RecoveryWait set only on accepted health-flee start or GuardHelpStop (never re-set on flee end).
            string hk = Src("AIBrain.CombatScript.cs"), sk = Src("AICombatScriptSkill.cs"), fc = Src("AICombatScriptSkill.Flee.cs");
            var rwFlee = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsToKill = 4, HitsICanTake = 3, MaxHpHitsICanTake = 4, HpRatio = 0.8f, RecoveryWait = true }, P);
            Program.Check(!rwFlee.Fight && rwFlee.Health && rwFlee.Rule == "recovery-wait-flee"
                && AICombatDecide.RecoveryAllows(4, 4, 0.8f, P) && AICombatDecide.RecoveryAllows(3, 3, 0.95f, P)
                && !hk.Contains("health-escaped")
                && hk.Contains("SetCombatRecoveryWait(true, \"engage-health-flee\")")
                && sk.Contains("AIBrain.SetCombatRecoveryWait(true, \"health-flee-start\")")
                && sk.Contains("AIBrain.SetCombatRecoveryWait(true, \"guard-help-stop\")")
                && fc.Contains("AIBrain.CombatScriptFlightEnd(CombatFlightEnd.Escaped, why, now, sense.Me.x, sense.Me.z, \"self\");"),
                "CMT 19 (b): RecoveryWait is set only on accepted health-flee start and GuardHelpStop (never re-set on flee end) and re-entry is gated by 4-hit / strong-foe 95% recovery");
            int iArr = fc.IndexOf("var arr = AICombatFlee.OnArrival(_fAway, stillNear, () => FleeReplan(server, player, sense, chaser, now, _fAway, false, out why));", StringComparison.Ordinal);
            int iEsc = fc.IndexOf("if (arr == AICombatFlee.Arrival.Escaped) return FleeEnd(server, player, now,", StringComparison.Ordinal), iCan = fc.IndexOf("if (arr == AICombatFlee.Arrival.CannotFlee) return FleeCannot(server, player, now, \"① \" + why);", StringComparison.Ordinal);
            Program.Check(iArr > 0 && iEsc > iArr && iCan > iEsc && !fc.Contains("else if (_fAway && !stillNear) return FleeEnd("),
                "CMT 19 (b) wiring: the body's arrival goes through AICombatFlee.OnArrival — Escaped → FleeEnd, CannotFlee → FleeCannot ①");
        }

        // ---- (c) live-5 low2: at (-15, 94) 9.2 tiles from the brute stopped at the south wall (-16.2, 84.9); the re-target to the
        // retreat point (south, beyond the wall) walked 13 tiles back toward it and was hit there
        {
            var fi = FleeIn((-15, 94), -16.2f, 84.9f, Low2Box, true); fi.RetreatOnly = true; fi.HasRetreat = true; fi.RetreatTile = (-13, 80); fi.RetreatLabel = "물러날 곳"; fi.RetreatFail = "열린 아는 길 없음(아직 못 본 곳을 지나야 함)";
            var plain = fi; plain.HasCharger = false;
            var old = AICombatFlee.PlanFlight(plain, P);
            var r = AICombatFlee.PlanFlight(fi, P);
            Program.Check(old.Ok && old.Kind == CombatFlightKind.Toward && old.Dest.y <= 86,
                $"CMT 19 (c) low2 as it was (any other enemy: unchanged): the re-target is a leg toward the retreat point, back to the south wall {old.Dest}");
            float d0 = D(-15f, 94f, -16.2f, 84.9f);
            bool notNearer = !r.Ok || r.Dest != old.Dest && !AICombatFlee.NearerCharger(fi, r.Way, P) && D(r.Dest.x, r.Dest.y, -16.2f, 84.9f) >= d0 - P.FleeChargerNearTol;
            Program.Check(notNearer && (r.Ok ? r.Dest != old.Dest : r.Why.Contains("돌진하는 적에게 다가감")),
                $"CMT 19 (c) low2: against the charging brute that leg is not taken — a leg that never comes nearer ({(r.Ok ? r.Kind + " " + r.Dest + " " + D(r.Dest.x, r.Dest.y, -16.2f, 84.9f).ToString("F1") + " tiles" : "none: " + r.Why)}; from {d0:F1})");
            // a pen with the brute's side shut too (only the north half known): no leg left — ① → the fight goes on, as before
            Func<int, int, bool> north = (x, y) => x >= -20 && x <= -8 && y >= 92 && y <= 97;
            var fn = FleeIn((-15, 94), -16.2f, 84.9f, north, true); fn.RetreatOnly = true; fn.HasRetreat = true; fn.RetreatTile = (-13, 80); fn.RetreatLabel = "물러날 곳"; fn.RetreatFail = "열린 아는 길 없음";
            var pn = fn; pn.HasCharger = false;
            var rn = AICombatFlee.PlanFlight(fn, P);
            Program.Check(AICombatFlee.PlanFlight(pn, P).Ok && !rn.Ok && rn.Why.Contains("모두 돌진하는 적에게 다가감"),
                $"CMT 19 (c): no leg that does not come nearer — no plan ('{rn.Why}'), the cannot-flee row as before; another enemy still gets its leg");
            var way = new List<(int x, int y)>(); for (int x = -14; x <= -11; x++) way.Add((x, 94)); for (int y = 93; y >= 80; y--) way.Add((-11, y));   // round the brute's zone, down its east side
            var rw = fi; rw.RetreatFail = null; rw.RetreatWay = way;
            var plainW = rw; plainW.HasCharger = false;
            var rwr = AICombatFlee.PlanFlight(rw, P);
            Program.Check(rwr.Kind != CombatFlightKind.Retreat && rwr.Tried.Contains("물러날 곳 가는 길이 돌진하는 적에게 다가감") && AICombatFlee.PlanFlight(plainW, P).Kind == CombatFlightKind.Retreat,
                "CMT 19 (c): a known retreat way past the brute is refused too (another enemy: taken as before)");
            // the open tile away from there still runs (with (a) the first choice at 9.2 tiles): never nearer, past 10 tiles
            var ai = FleeIn((-15, 94), -16.2f, 84.9f, Low2Box, true); ai.AwayOnly = true;
            var ra = AICombatFlee.PlanFlight(ai, P);
            Program.Check(ra.Ok && ra.Kind == CombatFlightKind.Away && D(ra.Dest.x, ra.Dest.y, -16.2f, 84.9f) > P.FleeClearTiles && !AICombatFlee.NearerCharger(ai, ra.Way, P),
                $"CMT 19 (c) low2: the open tile away from 9.2 tiles goes on away from the brute, past 10 tiles {ra.Dest}");
            // the measure: the way's nearest point from my body (a step sideways within the tolerance is not 'nearer')
            var m = FleeIn((0, 0), 0f, -9f, (x, y) => true, true);
            Program.Check(!AICombatFlee.NearerCharger(m, new List<(int x, int y)> { (0, 0), (1, 0), (2, 0) }, P) && AICombatFlee.NearerCharger(m, new List<(int x, int y)> { (0, 0), (0, -1) }, P)
                && AICombatFlee.NearerCharger(m, new List<(int x, int y)> { (0, 0), (5, -2), (5, 3) }, P) && !AICombatFlee.NearerCharger(FleeIn((0, 0), 0f, -9f, (x, y) => true, false), new List<(int x, int y)> { (0, 0), (0, -5) }, P),
                "CMT 19 (c): nearer = the way (from my body) comes more than 0.5 tile nearer to it — sideways is not, a step toward it is, a dip on the way is; no charger: never");
            string fc = Src("AICombatScriptSkill.Flee.cs");
            Program.Check(fc.Contains("if (chaser != null && CommitKind(chaser)) { fi.HasCharger = true; fi.ChargerX = chaser.Pos.x; fi.ChargerY = chaser.Pos.z; }") && fc.IndexOf("fi.HasCharger = true", StringComparison.Ordinal) < fc.IndexOf("r = AICombatFlee.PlanFlightHome(fi, P,", StringComparison.Ordinal) && fc.IndexOf("fi.HasCharger = true", StringComparison.Ordinal) < fc.IndexOf("if (r == null) r = AICombatFlee.PlanFlight(fi, P);", StringComparison.Ordinal),
                "CMT 19 (c) wiring: the flight's one planner marks the chaser a charger only for the charge body's kind (CommitKind)");
        }
        RunFleeFix5();
    }

    // ==== CMT 20 — 검수 5 고침 (review-2d1a-5.md 중-1·2·3)
    //   중-1 the way left is measured again against where the charging beast stands NOW — at the dodge's end (Rebuild) and every
    //        RuleSeconds between dodges (ChargerRecheck): a charge dodged to the side on a leg away from it, stopped on the way ahead
    //   중-2 a re-plan that failed after a navigator failure / a dodge's rebuild / the look again is Escaped when nobody is within
    //        FleeClearTiles (OnReplanFail; past 11 tiles the open tile away always fails)
    //   중-3 the open tile away's charger filter: a map whose farthest tile is reached only by a way that dips toward the brute
    static bool OpenField(int x, int y) => x >= -8 && x <= 8 && y >= -10 && y <= 14;
    public static void RunFleeFix5()
    {
        var P = new CombatScriptParams();
        // ---- 중-1: an Away leg north (0,0) → (0,8); the brute charged north from (0,-5), dodged to the side — me at (1, 2), it stopped at (0.2, 4.5)
        {
            var path = new List<(int x, int y)>(); for (int y = 0; y <= 8; y++) path.Add((0, y));
            float off = AICombatFlee.OffPath(1f, 2f, path, 0, out int seg);
            bool nearer = AICombatFlee.WayNearerCharger(1f, 2f, path, seg, 0.2f, 4.5f, P);
            Program.Check(off <= P.FleeOffPathTiles && !AICombatFlee.Rebuild(true, false, off, P) && nearer && AICombatFlee.Rebuild(true, false, off, P, nearer),
                $"CMT 20 (중-1): a side dodge {off:F2} tiles off the way (≤ 1.5: no rebuild by itself), the brute stopped on the way ahead — the way left comes nearer to it → planned again at the dodge's end");
            var fi = FleeIn((1, 2), 0.2f, 4.5f, OpenField, true); fi.MeX = 1f; fi.MeY = 2f; fi.AwayOnly = true;
            var r = AICombatFlee.PlanFlight(fi, P);
            Program.Check(r.Ok && !AICombatFlee.NearerCharger(fi, r.Way, P) && D(r.Dest.x, r.Dest.y, 0.2f, 4.5f) > D(1f, 2f, 0.2f, 4.5f) + 1f,
                $"CMT 20 (중-1): the plan made again from there runs away from where it stands now {r.Dest}, never toward it");
            Program.Check(AICombatFlee.ChargerRecheck(true, false, 1f, 2f, path, seg, 0.2f, 4.5f, P) && !AICombatFlee.ChargerRecheck(true, true, 1f, 2f, path, seg, 0.2f, 4.5f, P)
                && !AICombatFlee.ChargerRecheck(false, false, 1f, 2f, path, seg, 0.2f, 4.5f, P) && !AICombatFlee.ChargerRecheck(true, false, 0f, 2f, path, 2, 0f, -3f, P),
                "CMT 20 (중-1): the RuleSeconds look — a charger ahead on the way left: planned again; not while a dodge runs (its end looks), not for another enemy, not with it behind me");
            // a way already walked past it does not count: only path[seg + 1 ..] from my body
            Program.Check(!AICombatFlee.WayNearerCharger(0f, 6f, path, 6, 0f, 2.5f, P), "CMT 20 (중-1): the part of the way behind me (walked) is not measured");
            string fc = Src("AICombatScriptSkill.Flee.cs");
            Program.Check(fc.Contains("bool nearer = charger && AICombatFlee.WayNearerCharger(sense.Me.x, sense.Me.z, _fPath, offSeg, chaser.Pos.x, chaser.Pos.z, P);") && fc.Contains("if (AICombatFlee.Rebuild(true, _fDodgedInDoor, off, P, nearer))")
                && fc.Contains("if (charger && AICombatFlee.ChargerRecheck(true, _fDodging, sense.Me.x, sense.Me.z, _fPath, _fSeg, chaser.Pos.x, chaser.Pos.z, P))") && fc.Contains("bool charger = chaser != null && CommitKind(chaser);"),
                "CMT 20 (중-1) wiring: the dodge's end and the RuleSeconds look measure the way left against the charging beast now (CommitKind only)");
        }
        // ---- 중-2: past 11 tiles the open tile away always fails; a failed re-plan with nobody within 10 tiles is Escaped wherever it failed
        {
            var fi = FleeIn((0, 0), 11.5f, 0f, OpenField, true); fi.AwayOnly = true;
            var r = AICombatFlee.PlanFlight(fi, P);
            Program.Check(!r.Ok && AICombatFlee.OnReplanFail(11.5f < P.FleeClearTiles) == AICombatFlee.Arrival.Escaped && AICombatFlee.OnReplanFail(9f < P.FleeClearTiles) == AICombatFlee.Arrival.CannotFlee,
                $"CMT 20 (중-2): an Away re-plan 11.5 tiles off fails ('{r.Why}') — after a navigator failure / a rebuild that is Escaped (9 tiles: ① as before)");
            string fc = Src("AICombatScriptSkill.Flee.cs");
            Program.Check(fc.Contains("if (!FleeReplan(server, player, sense, chaser, now, _fAway, true, out string why)) return FleeNoLeg(server, player, now, sense, chaser, stillNear, why, \"길찾기 실패 뒤\");")
                && fc.Contains("if (!FleeReplan(server, player, sense, chaser, now, _fAway, false, out string why)) return FleeNoLeg(server, player, now, sense, chaser, stillNear, why, \"회피 뒤\");")
                && fc.Contains("=> AICombatFlee.OnReplanFail(stillNear) == AICombatFlee.Arrival.Escaped") && Count(fc, "return FleeCannot(server, player, now, \"① \" + why);") == 2,
                "CMT 20 (중-2) wiring: the navigator failure, the rebuild and the look again end through FleeNoLeg (OnReplanFail: Escaped / ①); only the flight's first plan and the arrival's own CannotFlee go to ① directly");
        }
        // ---- 중-3: the farthest open tile (6,-1) is reached only through (0,-1), a step toward the brute at (0,-7); the west tiles stay off it
        {
            var east = new HashSet<(int, int)> { (0, 0), (0, -1), (1, -1), (2, -1), (3, -1), (4, -1), (5, -1), (6, -1) };
            var both = new HashSet<(int, int)>(east) { (-1, 0), (-2, 0), (-3, 0) };
            var fi = FleeIn((0, 0), 0f, -7f, (x, y) => both.Contains((x, y)), true); fi.AwayOnly = true;
            var plain = fi; plain.HasCharger = false;
            var rp = AICombatFlee.PlanFlight(plain, P);
            var rc = AICombatFlee.PlanFlight(fi, P);
            Program.Check(rp.Ok && rp.Dest == (6, -1) && AICombatFlee.NearerCharger(fi, rp.Way, P) && rc.Ok && rc.Dest.x < 0 && !AICombatFlee.NearerCharger(fi, rc.Way, P),
                $"CMT 20 (중-3): another enemy takes the farthest tile {rp.Dest} (its way dips toward it); the charging brute's flight takes {rc.Dest}, a way that never comes nearer");
            var fe = FleeIn((0, 0), 0f, -7f, (x, y) => east.Contains((x, y)), true); fe.AwayOnly = true;
            var re = AICombatFlee.PlanFlight(fe, P);
            Program.Check(!re.Ok && re.Why.Contains("돌진하는 적에게 다가가는 길") && re.Why.Contains("개 뺌"),
                $"CMT 20 (중-3): only ways that dip toward it — no open tile away, the why says how many were left out ('{re.Why}')");
        }
        RunFleeHitFix();
    }

    // ==== CMT 21 — 달아남 중 맞음 고침 (2026-11-20, live-2d1a-6 rest1 #7: the body in the box's north corner (-16.5, 96.9), the
    // brute 6.1 tiles south (-16.74, 90.77), `flee start … kind=Toward (-13,95)`, `charge go … pick=+90 free=1.80 pred=miss2.1
    // fleeing=1`, hit 29→4 at passGap 0.39). The side walk goes on to the run's end; shut on the way, the side was picked again from
    // there and that pick pointed back across its line. Running away, a walk shut after its predicted step now stands there.
    //   The box's cells beside the leg are not in the logs: (-11,97) is the live `ground` line's E 5.0 at z 97; the other four are
    //   [짐작] cells that make the planner give the live leg (Toward (-13,95), 7 tiles) — the body's walk is shut by them east of it.
    static readonly HashSet<(int, int)> Rest1Shut = new HashSet<(int, int)> { (-11, 97), (-12, 94), (-11, 94), (-11, 95), (-11, 96) };
    static bool Rest1Box(int x, int y) => x >= -20 && x <= -8 && y >= 85 && y <= 97 && !Rest1Shut.Contains((x, y));

    sealed class FleeDuelRun
    {
        public int Hits, Gos, GoStill, Stands, Said, Repicks, RepickBack, Ends; public float HitGap = -1f, HitRun = -1f, GoFree, GoDist, StandGap = float.MaxValue;
        public string GoPick = "", GoPred = "", RepickPick = ""; public bool GoForced;
        public readonly List<string> Picks = new List<string>();
    }

    // a running-away body against `charges` charges in a row (the product's AICombatCommit.Step in `mode`): each anticipation aims
    // at me until 0.45 s (measured), the run stops at me / a wall / 3 s, then vulnerable 3.6 s and the cooldown 1.0 s. Without a
    // dodge the body walks straight to the leg's end (the navigator's string-pulled walk) after `delay`; the side dodge walks its
    // direction on the walk map (the skill's Walk: straight, else ±45°, ±90°); a side dodge with no move stands
    // (AICombatCommit.FleeSideStand — the flight's own rule)
    static FleeDuelRun FleeDuel(Func<int, int, bool> open, V2 me, V2 b, (int x, int y) dest, float delay, CommitMode mode, int charges = 1)
    {
        var r = new FleeDuelRun();
        var g = new CombatGround(7); float gAt = -9f;
        var M = new CommitBodyMemory(); var CP = new CommitProfile();
        var ph = ChargePhase.Anticipation; float phT = 0f; V2 dir = (me - b).Norm, from = b; int n = 1; bool hurt = false;
        float now = 0f, moveSince = -1f; const float dt = 0.02f; V2 lastWant = new V2(0f, 0f);
        bool Open(V2 p) => open(CombatGround.TileOf(p.x), CombatGround.TileOf(p.y));
        while (now < 12f * charges && r.Ends < charges)
        {
            if (g.Stale(me.x, me.y, now, 0.25f) || now - gAt >= 0.25f) { g.Build(me.x, me.y, now, (x, y) => open(x, y) ? CombatGround.Open : CombatGround.Tile); gAt = now; }
            var v = new ChargeView { phase = ph, phaseElapsed = phT, pos = b, dir = dir, aimAtMe = ph == ChargePhase.Anticipation || ph == ChargePhase.Charging, targetKnown = true, capKnown = true };
            if (ph == ChargePhase.Vulnerable) v.vulnLeft = Math.Max(0f, AIChargeMath.Vulnerable - phT);
            int sideBefore = AICombatCommit.LineSide(v, me), countBefore = M.SideRepicks;
            var o = AICombatCommit.Step(new CommitBodyIn { Now = now, Me = me, HasTarget = true, Foe = b, View = v, ChargeN = n, Ground = g, HandReady = true, HurtNow = hurt, Mode = mode, FoeId = 7 }, M, CP);
            hurt = false;
            bool moving = o.Dodge && (o.MoveX * o.MoveX + o.MoveY * o.MoveY) > 1e-6f;
            if (o.ChargeGo) { r.Gos++; if (!moving) r.GoStill++; r.GoPick = o.GoPick; r.GoPred = o.GoPred; r.GoFree = o.GoFree; r.GoForced = o.GoForced; r.GoDist = o.GoDist; r.Picks.Add(o.GoPick); }
            if (M.SideRepicks > countBefore && M.SideN == n && r.RepickPick == "" && sideBefore != 0)
            { var ps = M.SidePick.Trim('|').Split('|'); r.RepickPick = ps[ps.Length - 1]; if (V2.Dot(M.SideDir, dir.Left) * sideBefore < -1e-3f) r.RepickBack++; }
            if (o.SideRepick) r.Said++;
            if (o.SideStandStart) { r.Stands++; r.StandGap = Math.Min(r.StandGap, o.StandGap); }
            if (o.ChargeEnd) { r.Ends++; r.Repicks += o.EndRepicks; }
            V2 want;
            if (moving) want = new V2(o.MoveX, o.MoveY);
            else if (o.Dodge && AICombatCommit.FleeSideStand(o.DodgeKind, false)) want = new V2(0f, 0f);
            else { var to = new V2(dest.x, dest.y) - me; want = to.Len > 0.1f ? to.Norm : new V2(0f, 0f); }
            if (want.Len > 1e-3f)
            {
                if (lastWant.Len < 1e-3f) moveSince = now;
                if (now - moveSince >= delay)
                {
                    var w = new V2(0f, 0f);
                    for (int alt = 0; alt < 5; alt++) { AICombatScript.Turn(want.x, want.y, alt, out float x, out float y); if (g.StepOk(me.x, me.y, x, y, 0.7f, out _, out _, out _)) { w = new V2(x, y); break; } }
                    var np = me + w * (AIChargeMath.Walk * dt);
                    if (Open(np)) me = np;
                }
            }
            lastWant = want;
            phT += dt;
            switch (ph)
            {
                case ChargePhase.Anticipation:
                    if (phT <= AIChargeMath.LockAt) dir = (me - b).Norm;
                    if (phT >= AIChargeMath.Anticipation) { ph = ChargePhase.Charging; phT = 0f; from = b; }
                    break;
                case ChargePhase.Charging:
                    {
                        var nb = from + dir * AIChargeMath.Run(phT);
                        if ((me - nb).Len <= AIChargeMath.HitReach) { b = nb; r.Hits++; hurt = true; if (r.HitGap < 0f) { r.HitGap = Math.Abs(V2.Cross(dir, me - from)); r.HitRun = (nb - from).Len; } ph = ChargePhase.Vulnerable; phT = 0f; break; }
                        if (!Open(nb + dir * AIChargeMath.BruteBody) || phT >= AIChargeMath.MaxRun) { ph = ChargePhase.Vulnerable; phT = 0f; break; }
                        b = nb;
                    }
                    break;
                case ChargePhase.Vulnerable: if (phT >= AIChargeMath.Vulnerable) { ph = ChargePhase.Ready; phT = 0f; } break;
                case ChargePhase.Ready: if (phT >= 1.0f) { ph = ChargePhase.Anticipation; phT = 0f; n++; dir = (me - b).Norm; } break;
            }
            now += dt;
        }
        return r;
    }

    // a north-south corridor of the tiles x lo .. hi, z -2 .. 30
    static Func<int, int, bool> Corridor(int lo, int hi) => (x, y) => x >= lo && x <= hi && y >= -2 && y <= 30;

    public static void RunFleeHitFix()
    {
        var P = new CombatScriptParams(); var CP = new CommitProfile();
        float need = AICombatCommit.StandGapNeed(CP);
        V2 me0 = new V2(-16.52f, 96.90f), b0 = new V2(-16.74f, 90.77f);
        // the leg: the planner gives the live one, and it never comes nearer to the brute (flee 고침 (c) — the leg is not the cause)
        var fi = FleeIn((-17, 97), b0.x, b0.y, Rest1Box, true); fi.MeX = me0.x; fi.MeY = me0.y;
        fi.HasRetreat = true; fi.RetreatTile = (-13, 80); fi.RetreatLabel = "코어 스폰 받침 옆"; fi.RetreatFail = "열린 아는 길 없음";
        var plan = AICombatFlee.PlanFlight(fi, P);
        Program.Check(plan.Ok && plan.Kind == CombatFlightKind.Toward && plan.Dest == (-13, 95) && plan.Way.Count == 7 && !AICombatFlee.NearerCharger(fi, plan.Way, P),
            $"CMT 21 (rest1 #7 setup): the corner start plans the live leg — Toward {plan.Dest} way={plan.Way?.Count} tiles, not nearer to the brute");

        // the old walk (the duel's Side branch, unchanged — the flight's was the same before this fix): shut on the way, the side
        // picked again points back across its line (검수 6 사소-3: that is the check; the hit is told only)
        var old = FleeDuel(Rest1Box, me0, b0, plan.Dest, 0.13f, CommitMode.Fight);
        Program.Check(old.Gos == 1 && old.GoPick == "+90" && !old.GoForced && Math.Abs(old.GoFree - 1.80f) < 0.01f && old.GoPred.StartsWith("miss") && Math.Abs(old.GoDist - 5.5f) < 0.2f
                && old.Repicks >= 1 && old.RepickBack == 1,
            $"CMT 21 (rest1 #7 as it was): charge go pick={old.GoPick} free={old.GoFree:F2} pred={old.GoPred} distAtGo={old.GoDist:F2} (live: +90 1.80 miss2.1 5.50) — the walk shut, picked again '{old.RepickPick}' back across its line (hits {old.Hits} at line gap {old.HitGap:F2}, run {old.HitRun:F1}; live: 0.39, 4.8)");

        // running away now: the walk shut 1.65+ off its line stands there; no hit (the navigator's start delay 0.05~0.2)
        string bad = ""; int stands = 0, said = 0; float minGap = float.MaxValue;
        foreach (float delay in new[] { 0.05f, 0.13f, 0.2f })
        {
            var f = FleeDuel(Rest1Box, me0, b0, plan.Dest, delay, CommitMode.DodgeOnly);
            if (f.Hits > 0 || f.Gos != 1 || f.GoPick != "+90" || f.Repicks > 0) bad += $" d{delay}:hits={f.Hits} pick={f.GoPick} repicks={f.Repicks}";
            stands += f.Stands; said += f.Said; minGap = Math.Min(minGap, f.StandGap);
        }
        Program.Check(bad == "" && stands == 3 && said == 0 && minGap >= need,
            $"CMT 21 (rest1 #7 fixed): running away, the +90 walk shut stands (3 of 3, no pick again) and the charge passes — stand line gap ≥ {(stands > 0 ? minGap.ToString("F2") : "-")} (need {need:F2}){bad}");

        // 검수 6 중-3 ①: two charges in one flight — the stand of the first does not leak into the second (its go walks)
        {
            var two = FleeDuel(Rest1Box, me0, b0, plan.Dest, 0.13f, CommitMode.DodgeOnly, 2);
            Program.Check(two.Gos == 2 && two.GoStill == 0 && two.Ends == 2 && two.Stands >= 1 && two.Hits == 0,
                $"CMT 21 (검수 6 중-3 ①): two charges in a row — {two.Gos} goes, every go walks (still {two.GoStill}), stands {two.Stands}, hits {two.Hits}, picks [{string.Join(" ", two.Picks)}]");
        }
        // 검수 6 중-3 ② and 중-1 (a): a short pick (walkable < 1.5) stands when its line is far enough; a forced pick shut nearer than
        // that does not stand (the 3-tile corridor: before, it stood at line gap 0.99 and was hit there)
        {
            // the short pick as Step sees it: picked at (0,6) with 1.0 walkable east (the cells from x 2 shut), walked 1.0; its line
            // runs north from (-0.8, 0) — 1.8 off: stands; picked 0.3 tiles nearer the line (1.5 off): picked again
            var gs2 = new CombatGround(7); gs2.Build(0f, 6f, 0f, (x, y) => x <= 1 ? CombatGround.Open : CombatGround.Tile);
            CommitBodyOut Short(float lineX, out CommitBodyMemory ms)
            {
                ms = new CommitBodyMemory { SideN = 2, SideDir = new V2(1f, 0f), SideFrom = new V2(0f, 6f), SideFoe = 7 };
                var vv = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0.3f, pos = new V2(lineX, 1f), dir = new V2(0f, 1f), aimAtMe = true };
                return AICombatCommit.Step(new CommitBodyIn { Now = 1f, Me = new V2(1f, 6f), HasTarget = true, Foe = vv.pos, View = vv, ChargeN = 2, Ground = gs2, HandReady = true, Mode = CommitMode.DodgeOnly, FoeId = 7 }, ms, CP);
            }
            var sf = Short(-0.8f, out var msf); var sn = Short(-0.5f, out var msn);
            Program.Check(sf.SideStandStart && msf.SideStand && Math.Abs(sf.StandWalked - 1f) < 1e-3f && sf.StandGap >= need && sf.MoveX == 0f && !sn.SideStandStart && !msn.SideStand && msn.SideRepicks == 1,
                $"CMT 21 (검수 6 중-3 ②): a short pick (1.0 walkable, walked {sf.StandWalked:F2}) shut 1.8 off its line stands (gap {sf.StandGap:F2}); 1.5 off — picked again ({msn.SideRepicks})");
            var c3 = FleeDuel(Corridor(-1, 1), new V2(0f, 12f), new V2(0f, 5f), (0, 12), 0.13f, CommitMode.DodgeOnly);
            Program.Check(c3.GoForced && (c3.Stands == 0 || c3.StandGap >= need),
                $"CMT 21 (검수 6 중-1 a): the 3-tile corridor's forced pick ({c3.GoPick} free {c3.GoFree:F2} {c3.GoPred}) shut near its line does not stand there (stands {c3.Stands}, gap {(c3.Stands > 0 ? c3.StandGap.ToString("F2") : "-")}; was: stood at 0.99)");
            // 검수 6 중-2: a 1-tile corridor picks again every frame — counted in the charge end, said only when the side changes
            var c1 = FleeDuel(Corridor(0, 0), new V2(0f, 12f), new V2(0f, 5f), (0, 12), 0.13f, CommitMode.DodgeOnly);
            Program.Check(c1.Repicks >= 20 && c1.Said <= 6 && c1.Ends == 1,
                $"CMT 21 (검수 6 중-2): the 1-tile corridor picks again {c1.Repicks} times in one charge (charge end repicks=) and says it {c1.Said} times (a side not yet said in the charge only — at most the six sides)");
        }

        // the rule: running away only, the walk shut, the line gap ≥ HitReach + LineNear; the duel (Fight / Rest) never
        {
            Program.Check(Math.Abs(need - 1.65f) < 1e-4f && AICombatCommit.SideStands(CommitMode.DodgeOnly, true, 1.65f, CP) && !AICombatCommit.SideStands(CommitMode.DodgeOnly, true, 1.6f, CP)
                    && !AICombatCommit.SideStands(CommitMode.DodgeOnly, false, 3f, CP) && !AICombatCommit.SideStands(CommitMode.Fight, true, 3f, CP) && !AICombatCommit.SideStands(CommitMode.Rest, true, 3f, CP),
                "CMT 21 (검수 6 중-1): stands = running away, the walk shut, its line ≥ 1.65 off (HitReach 1.05 + LineNear 0.6) whatever was walked; Fight / Rest — never");
            var mw = new CommitBodyMemory { SideFrom = new V2(0f, 0f), SideDir = new V2(1f, 0f) };
            var vl = new ChargeView { phase = ChargePhase.Charging, pos = new V2(0f, 0f), dir = new V2(0f, 1f) };
            Program.Check(Math.Abs(AICombatCommit.SideWalked(new V2(0.3f, 1.4f), mw) - 0.3f) < 1e-4f && AICombatCommit.LineSide(vl, new V2(-1f, 4f)) == 1 && AICombatCommit.LineSide(vl, new V2(1f, 4f)) == -1 && AICombatCommit.LineSide(vl, new V2(0.05f, 4f)) == 0,
                "CMT 21 (검수 6 중-1 b): the walk is measured along the side (a turned walk does not count); the side of the line by its cross");
            // a pick again keeps to the body's side of the line: open ground, the body 1 tile right of a northward charge — the kept
            // pick goes right (or along); the right shut — nothing passes on the kept side: forced, the only way back across
            var vk = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0.1f, pos = new V2(0f, 0f), dir = new V2(0f, 1f), aimAtMe = true };
            var gk = new CombatGround(7); gk.Build(1f, 6f, 0f, (x, y) => CombatGround.Open);
            var dk = AICombatCommit.PickSide(vk, new V2(1f, 6f), gk, CP, out string pk, out _, out _, out bool fk, AICombatCommit.LineSide(vk, new V2(1f, 6f)));
            var gw = new CombatGround(7); gw.Build(3.4f, 6f, 0f, (x, y) => x <= 3 ? CombatGround.Open : CombatGround.Tile);   // 3.4 off its line, the right shut
            var dw = AICombatCommit.PickSide(vk, new V2(3.4f, 6f), gw, CP, out string pw, out _, out _, out bool fw, AICombatCommit.LineSide(vk, new V2(3.4f, 6f)));
            var dn = AICombatCommit.PickSide(vk, new V2(3.4f, 6f), gw, CP, out string pn, out _, out _, out bool fn);
            Program.Check(!fk && dk.x >= -1e-3f && fw && !fn && dn.x < 0f,
                $"CMT 21 (검수 6 의견 2): a pick again keeps to the body's side of its line ({pk}, x {dk.x:F2}); that side shut — forced ({pw}), where with no side kept it crosses ({pn})");
        }
        // 검수 6 사소-1·2: the stand is the running-away body's for its own brute — the duel taking over, or another brute, walks
        {
            var gs = new CombatGround(7); gs.Build(0f, 6f, 0f, (x, y) => CombatGround.Open);
            var vs = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0.2f, pos = new V2(0f, 1f), dir = new V2(0f, 1f), aimAtMe = true };
            CommitBodyOut StepWith(CommitMode mode, int foe)
            {
                var ms = new CommitBodyMemory { SideN = 3, SideDir = new V2(1f, 0f), SideStand = true, SideFoe = 7, SideFrom = new V2(-2f, 6f) };
                return AICombatCommit.Step(new CommitBodyIn { Now = 1f, Me = new V2(0f, 6f), HasTarget = true, Foe = vs.pos, View = vs, ChargeN = 3, Ground = gs, HandReady = true, Mode = mode, FoeId = foe }, ms, CP);
            }
            var same = StepWith(CommitMode.DodgeOnly, 7); var fight = StepWith(CommitMode.Fight, 7); var other = StepWith(CommitMode.DodgeOnly, 8);
            Program.Check(same.Dodge && same.MoveX == 0f && same.MoveY == 0f && fight.MoveX > 0.9f && other.MoveX > 0.9f,
                $"CMT 21 (검수 6 사소-1·2): a stand stays for the running-away body and its brute (move {same.MoveX:F1}); the duel taking over walks ({fight.MoveX:F1}), another brute's charge walks ({other.MoveX:F1})");
        }
        Program.Check(AICombatCommit.FleeSideStand("side", false) && !AICombatCommit.FleeSideStand("side", true) && !AICombatCommit.FleeSideStand("back", false) && !AICombatCommit.FleeSideStand("", false),
            "CMT 21: the flight stands for a side dodge with no move only (a back-off with no move goes on as before)");

        // wiring: the flight stands (no walk, no dodge end), passes its brute, says the stand / the side change, counts the picks again
        string fc = Src("AICombatScriptSkill.Flee.cs"), cc = Src("AICombatScriptSkill.Commit.cs"), core = Src(Path.Combine("Core", "AICombatCommit.cs"));
        Program.Check(core.Contains("int keep = !first && fleeing ? LineSide(v, i.Me) : 0;") && core.Contains("out string pick, out float free, out string pred, out bool forced, keep);"),
            "CMT 21 (검수 6 의견 2) wiring: running away, a pick again (not the first) keeps the side of the line the body is on");
        int iStand = fc.IndexOf("bool sideStand = AICombatCommit.FleeSideStand(chargeDodge, dodge);", StringComparison.Ordinal), iIf = fc.IndexOf("if (dodge || sideStand)", StringComparison.Ordinal);
        int iRet = fc.IndexOf("if (sideStand) { if (dodgeFoe != null) bi.face = new float2(dodgeFoe.Pos.x - sense.Me.x, dodgeFoe.Pos.z - sense.Me.z); return WithFleeEat(server, player, sense, now, bi); }", StringComparison.Ordinal), iEnds = fc.IndexOf("if (AICombatFlee.DodgeEnds(dodge, attackOn, _fDodging))", StringComparison.Ordinal);
        Program.Check(iStand > 0 && iIf > iStand && iRet > iIf && iEnds > iRet && cc.Contains("Mode = CommitMode.DodgeOnly, FoeId = target.E.Index,")
                && cc.Contains("if (o.SideRepick) AIPlayerSpikeMod.Log($\"COMBAT-SCRIPT charge repick fight=#") && cc.Contains("if (o.SideStandStart) AIPlayerSpikeMod.Log($\"COMBAT-SCRIPT charge stand fight=#")
                && cc.Contains("chargeHits={m.ChargeHits}/{m.ChargeEnds} repicks={o.EndRepicks} fleeing=1"),
            "CMT 21 wiring: the flight's side stand returns before its walk and its dodge end; it passes its brute; the lines 'charge stand' / 'charge repick' and the charge end's repicks= (fleeing=1)");
    }

    static void FollowupChargeAndBlindChecks(CombatScriptParams P)
    {
        bool Near(float a, float b) => Math.Abs(a - b) < 1e-3f;

        // 1. CommitProfile.FromFacts (3009 MushroomEnemy, 3152 Mimite, 3180 MushroomBrute, 3140 active=0, null) and PredictWith
        {
            AIGameFacts.Monster(3009, 0, out var g3009);
            AIGameFacts.Monster(3152, 0, out var g3152);
            AIGameFacts.Monster(3180, 0, out var g3180);
            AIGameFacts.Monster(3140, 0, out var g3140);
            var p3009 = CommitProfile.FromFacts(g3009);
            var p3152 = CommitProfile.FromFacts(g3152);
            var p3180 = CommitProfile.FromFacts(g3180);
            var p3140 = CommitProfile.FromFacts(g3140);
            var pNull = CommitProfile.FromFacts(null);
            Program.Check(
                Near(p3009.Anticipation, 1.0f) && Near(p3009.LockAt, 0.95f) && Near(p3009.ChargeSpeed, 4.0f) && Near(p3009.MaxRun, 3.0f) && Near(p3009.HitReach, 0.80f) && Near(p3009.Vulnerable, 0f) && Near(p3009.CollidePause, 1.0f) && Near(p3009.CooldownAfter, 1.0f) && !p3009.NeedsCapOff && p3009.Source == "facts:3009",
                $"CMT 22.1 CommitProfile.FromFacts(3009 MushroomEnemy): {p3009.Text()}");
            Program.Check(
                Near(p3152.Anticipation, 1.0f) && Near(p3152.LockAt, 0.95f) && Near(p3152.ChargeSpeed, 8.0f) && Near(p3152.MaxRun, 3.0f) && Near(p3152.HitReach, 0.80f) && Near(p3152.Vulnerable, 0f) && Near(p3152.CollidePause, 1.0f) && Near(p3152.CooldownAfter, 1.0f) && !p3152.NeedsCapOff && p3152.Source == "facts:3152",
                $"CMT 22.1 CommitProfile.FromFacts(3152 Mimite): {p3152.Text()}");
            Program.Check(
                Near(p3180.Anticipation, 0.50f) && Near(p3180.LockAt, 0.45f) && Near(p3180.ChargeSpeed, 6.0f) && Near(p3180.MaxRun, 3.0f) && Near(p3180.HitReach, 1.05f) && Near(p3180.Vulnerable, 3.6f) && Near(p3180.CollidePause, 0.8f) && Near(p3180.CooldownAfter, 1.05f) && Near(p3180.SafeStart, 2.5f) && Near(p3180.SideStep, 1.5f) && p3180.NeedsCapOff && p3180.Source == "facts:3180",
                $"CMT 22.1 CommitProfile.FromFacts(3180 MushroomBrute): {p3180.Text()} safe={p3180.SafeStart:F2} step={p3180.SideStep:F2}");
            Program.Check(
                Near(p3140.ChargeSpeed, 12.0f) && Near(p3140.MaxRun, 0f) && Near(p3140.HitReach, 2.3f) && !p3140.NeedsCapOff
                && Near(pNull.ChargeSpeed, AIChargeMath.Speed) && pNull.NeedsCapOff && !pNull.SpeedRead && p3009.SpeedRead && p3152.SpeedRead && p3180.SpeedRead && p3140.SpeedRead
                && Near(AIChargeMath.RunLeft(new ChargeView { phase = ChargePhase.Anticipation }, p3009.ChargeSpeed, p3009.MaxRun), 11.4f),
                $"CMT 22.1 CommitProfile.FromFacts(3140 active=0 & null): 3140={p3140.Text()}, null={pNull.Text()}");
            // AIChargeMath.PredictWith uses per-kind speed, maxRun (0 preserved vs negative fallback), and hitReach
            var vFast = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0.02f, pos = new V2(0f, 4f), dir = new V2(0f, -1f), aimAtMe = true };
            var prBrute = AIChargeMath.Predict(vFast, new V2(0f, 0f), new V2(0f, 0f), 0f, null);
            var prSlow = AIChargeMath.PredictWith(vFast, new V2(0f, 0f), new V2(0f, 0f), 0f, null, p3009.Anticipation, p3009.LockAt, p3009.ChargeSpeed, p3009.MaxRun, p3009.HitReach);
            var prFast = AIChargeMath.PredictWith(vFast, new V2(0f, 0f), new V2(0f, 0f), 0f, null, p3152.Anticipation, p3152.LockAt, p3152.ChargeSpeed, p3152.MaxRun, p3152.HitReach);
            var vZeroFar = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0f, pos = new V2(0f, 3.0f), dir = new V2(0f, -1f), aimAtMe = true };
            var vZeroNear = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0f, pos = new V2(0f, 1.5f), dir = new V2(0f, -1f), aimAtMe = true };
            var pr3140Far = AIChargeMath.PredictWith(vZeroFar, new V2(0f, 0f), new V2(0f, 0f), 0f, null, p3140.Anticipation, p3140.LockAt, p3140.ChargeSpeed, p3140.MaxRun, p3140.HitReach);
            var pr3140Near = AIChargeMath.PredictWith(vZeroNear, new V2(0f, 0f), new V2(0f, 0f), 0f, null, p3140.Anticipation, p3140.LockAt, p3140.ChargeSpeed, p3140.MaxRun, p3140.HitReach);
            var prMissingMaxRun = AIChargeMath.PredictWith(vZeroFar, new V2(0f, 0f), new V2(0f, 0f), 0f, null, p3140.Anticipation, p3140.LockAt, p3140.ChargeSpeed, -1f, p3140.HitReach);
            string cmMath = Src(Path.Combine("Core", "AIChargeMath.cs"));
            Program.Check(prSlow.hitsMe && prBrute.hitsMe && prFast.hitsMe && prFast.tHit < prBrute.tHit && prBrute.tHit < prSlow.tHit
                && !pr3140Far.hitsMe && Near(pr3140Far.runTiles, 0f) && pr3140Near.hitsMe && prMissingMaxRun.hitsMe
                && Count(cmMath, "public static ChargePrediction Predict(") == 1 && cmMath.Contains("public static ChargePrediction PredictWith("),
                $"CMT 22.1 AIChargeMath.PredictWith & single Predict anchor: {prFast.tHit:F2} < {prBrute.tHit:F2} < {prSlow.tHit:F2}; active=0 far={pr3140Far.hitsMe}/near={pr3140Near.hitsMe}/missing={prMissingMaxRun.hitsMe}");
        }

        // 2. AICombatCommit.Step non-capped charger (MushroomEnemy) vs capped MushroomBrute regression (using FromFacts(3180))
        {
            AIGameFacts.Monster(3009, 0, out var g3009);
            AIGameFacts.Monster(3180, 0, out var g3180);
            var cpShroom = CommitProfile.FromFacts(g3009);
            var cpBrute = CommitProfile.FromFacts(g3180);
            var g = new CombatGround(7); g.Build(0f, 0f, 0f, (x, y) => CombatGround.Open);

            CommitBodyOut StepOne(CommitProfile cp, ChargePhase ph, float dist, bool capOff, CommitBodyMemory m = null, CommitMode mode = CommitMode.Fight, float vuln = 1.0f, float now = 1f)
            {
                m ??= new CommitBodyMemory();
                var v = new ChargeView { phase = ph, phaseElapsed = 0.05f, pos = new V2(0f, dist), dir = new V2(0f, -1f), aimAtMe = ph == ChargePhase.Anticipation || ph == ChargePhase.Charging, targetKnown = true, capKnown = cp.NeedsCapOff, capOff = capOff, vulnLeft = ph == ChargePhase.Vulnerable ? vuln : 0f, recoverLeft = ph == ChargePhase.Recover ? 1.0f : 0f, cooldownLeft = ph == ChargePhase.Ready ? 0.8f : -1f };
                return AICombatCommit.Step(new CommitBodyIn { Now = now, Me = new V2(0f, 0f), HasTarget = true, Foe = new V2(0f, dist), View = v, ChargeN = 2, CapOff = capOff, Ground = g, HandReady = true, Mode = mode }, m, cp);
            }

            var sChg = StepOne(cpShroom, ChargePhase.Charging, 4f, false);
            var sAntNear = StepOne(cpShroom, ChargePhase.Anticipation, 1.5f, false);
            var sAntFar = StepOne(cpShroom, ChargePhase.Anticipation, 3.5f, false);
            var sReadyClose = StepOne(cpShroom, ChargePhase.Ready, 3.5f, false);
            var sReadyPunish = StepOne(cpShroom, ChargePhase.Ready, 1.1f, false);
            var sVulnPunish = StepOne(cpShroom, ChargePhase.Vulnerable, 1.1f, false, vuln: 0.8f);
            var sRecPunish = StepOne(cpShroom, ChargePhase.Recover, 1.1f, false);
            var sRestFar = StepOne(cpShroom, ChargePhase.Ready, 4.0f, false, mode: CommitMode.Rest);
            var sRestNear = StepOne(cpShroom, ChargePhase.Ready, 2.0f, false, mode: CommitMode.Rest);
            // Punish -> Anticipation emits PunishEnd once, not repeated on following anticipation frames
            var mSeq = new CommitBodyMemory();
            var p1 = StepOne(cpShroom, ChargePhase.Ready, 1.1f, false, mSeq, now: 1.0f);
            var p2 = StepOne(cpShroom, ChargePhase.Anticipation, 1.1f, false, mSeq, now: 1.1f);
            var p3 = StepOne(cpShroom, ChargePhase.Anticipation, 1.5f, false, mSeq, now: 1.2f);
            // Brute regression with FromFacts(3180): CapOff=false must NOT close or strike, and 1.05s cooldown preserves GapClosing at 0.50s elapsed (0.55s left)
            var bReady = StepOne(cpBrute, ChargePhase.Ready, 1.1f, false);
            var bVulnNoCap = StepOne(cpBrute, ChargePhase.Vulnerable, 1.1f, false, vuln: 2.5f);
            var bRec = StepOne(cpBrute, ChargePhase.Recover, 1.1f, false);
            bool gapStillOpen = !AICombatCommit.GapClosing(new ChargeView { phase = ChargePhase.Ready, cooldownLeft = cpBrute.CooldownAfter - 0.50f }, cpBrute);

            Program.Check(
                sChg.State == CommitBodyState.Side && sChg.ChargeGo && Math.Abs(sChg.MoveX) > 0.8f
                && sAntNear.State == CommitBodyState.Back && sAntNear.MoveY < -0.8f
                && sAntFar.State == CommitBodyState.Hold && sAntFar.MoveX == 0f && sAntFar.MoveY == 0f,
                $"CMT 22.2 MushroomEnemy dodge: Charging->Side, Ant near->Back, Ant far->Hold ({sChg.State}/{sAntNear.State}/{sAntFar.State})");
            Program.Check(
                sReadyClose.State == CommitBodyState.Close && sReadyClose.MoveY > 0.8f && !sReadyClose.Primary
                && sReadyPunish.State == CommitBodyState.Punish && sReadyPunish.Primary
                && sVulnPunish.State == CommitBodyState.Punish && sVulnPunish.Primary
                && sRecPunish.State == CommitBodyState.Punish && sRecPunish.Primary
                && sRestFar.State == CommitBodyState.Keep && !sRestFar.Primary
                && sRestNear.State == CommitBodyState.Close
                && p1.State == CommitBodyState.Punish && p2.State == CommitBodyState.Back && p2.PunishEnd && p2.PunishEndBy == "charge" && !p3.PunishEnd,
                $"CMT 22.2 MushroomEnemy non-cap strike: Close/Punish in Ready/Vuln/Recover with CapOff=false; Rest honors 3-tile cap; PunishEnd fires once on charge ({sReadyClose.State}/{sReadyPunish.State}/{sVulnPunish.State}/{sRecPunish.State})");
            Program.Check(
                cpBrute.NeedsCapOff && Near(cpBrute.CooldownAfter, 1.05f) && gapStillOpen
                && bReady.State != CommitBodyState.Punish && bReady.State != CommitBodyState.Close && !bReady.Primary
                && bVulnNoCap.State != CommitBodyState.Punish && bVulnNoCap.State != CommitBodyState.Close && !bVulnNoCap.Primary
                && bRec.State != CommitBodyState.Punish && bRec.State != CommitBodyState.Close && !bRec.Primary,
                $"CMT 22.2 MushroomBrute(FromFacts 3180) regression: CooldownAfter={cpBrute.CooldownAfter:F2}, NeedsCapOff=true, CapOff=false never closes or strikes ({bReady.State}/{bVulnNoCap.State}/{bRec.State})");
        }

        // 3. AICombatMany.GuessCharge: 5 mixed chargers positive; pure chargers & bosses & plain kinds negative
        {
            CombatThreatInfo FromId(int id, string name)
            {
                var hit = AIGameFacts.Monster(id, 0, out var gm);
                var ks = gm != null ? gm.attacks.ConvertAll(a => a.kind) : new List<string>();
                bool boss = (gm != null && gm.isBoss == true) || AICombatHandoff.IsBossName(name);
                string other = AICombatScript.OtherAttacks(ks);
                return new CombatThreatInfo
                {
                    Name = name, Known = true, Melee = ks.Contains("melee"), Jump = ks.Contains("jump") || ks.Contains("bossJump"),
                    Range = ks.Contains("range"), Charge = ks.Contains("charge"), Touch = ks.Contains("touch"), Boss = boss,
                    Facts = hit, OtherAttacks = other,
                    CommitKnown = AICombatCommit.Takes(name) || AICombatCommit.PureCharge(ks.Contains("charge"), ks.Contains("melee"), ks.Contains("jump") || ks.Contains("bossJump"), ks.Contains("range"), ks.Contains("touch"), boss, hit, other),
                    JumpTell = gm != null && ks.Contains("jump") ? JumpProfile.FromFacts(gm).Tell : 0f,
                    RangeKnown = gm != null && RangeProfile.FromFacts(gm) != null && RangeProfile.FromFacts(gm).Straight,
                };
            }
            var pos5 = new[] { (3130, "BombScarab"), (3188, "GoldenBombScarab"), (3140, "DesertBrute"), (3553, "VoidCavelingBrute"), (3191, "RobotMiner") };
            var negs = new[] { (3180, "MushroomBrute"), (3009, "MushroomEnemy"), (3152, "Mimite"), (3131, "ScarabBoss"), (3090, "BirdBoss"), (3183, "GiantCicadaBoss"), (3050, "Caveling"), (3008, "RedSlime"), (3051, "CavelingShaman"), (3061, "CavelingSkirmisher") };
            bool posOk = true, negOk = true; string bad = "";
            foreach (var x in pos5) { var t = FromId(x.Item1, x.Item2); if (!AICombatMany.GuessCharge(t)) { posOk = false; bad += $" +{x.Item1}:{x.Item2}"; } }
            foreach (var x in negs) { var t = FromId(x.Item1, x.Item2); if (AICombatMany.GuessCharge(t)) { negOk = false; bad += $" -{x.Item1}:{x.Item2}"; } }
            Program.Check(posOk && negOk, $"CMT 22.3 AICombatMany.GuessCharge: 5 mixed chargers positive, pure chargers/bosses/non-chargers negative{bad}");
        }

        // 4. AICombatBody.Step BlindGuess=true opens strike gate; BlindGuess=false keeps Bait
        {
            var blindFoe = new CombatFoeRead { Phase = 0, PhaseLeft = -1f, SinceTellEnd = -1f, CooldownLeft = -1f, Anticipation = -1f, CooldownMin = -1f, Range = -1f, BodyRadius = 0.3f, Dist = 1.1f, HitMeAgo = -1f };
            CombatBodyOut StepBody(float dist, bool blind, bool noStrike = false)
            {
                var f = blindFoe; f.Dist = dist;
                var bi = new CombatBodyIn { Now = 10f, MeX = 0f, MeY = 0f, HasTarget = true, FoeX = dist, FoeY = 0f, Foe = f, Zone = 2.3f, TargetsMe = true, SwingLen = P.SwingSeconds, HandReady = true, NoStrike = noStrike, BlindGuess = blind };
                return AICombatBody.Step(bi, new CombatBodyMemory(), P);
            }
            var oStrike = StepBody(1.1f, blind: true);
            var oApp = StepBody(3.0f, blind: true);
            var oNoStrike = StepBody(1.1f, blind: true, noStrike: true);
            var oPlain = StepBody(1.1f, blind: false);
            Program.Check(
                oStrike.GateOpen && oStrike.NextSrc == "blindGuess" && oStrike.State == CombatBodyState.Strike && oStrike.Primary
                && oApp.GateOpen && oApp.NextSrc == "blindGuess" && oApp.State == CombatBodyState.Approach && oApp.MoveX > 0.9f && !oApp.Primary
                && !oNoStrike.GateOpen && !oNoStrike.Primary && oNoStrike.State == CombatBodyState.Bait
                && !oPlain.GateOpen && !oPlain.Primary && oPlain.State == CombatBodyState.Bait,
                $"CMT 22.4 AICombatBody BlindGuess: true opens Approach/Strike (blindGuess), NoStrike blocks, false stays Bait ({oStrike.State}/{oApp.State}/{oNoStrike.State}/{oPlain.State})");
        }

        // 5. AICombatDecide.EatGap post-hit immunity & ChargeEatGap + wiring
        {
            var rImm = new CombatFoeRead { Phase = 0, CooldownLeft = -1f, SinceTellEnd = -1f, Dist = 1.2f, HitMeAgo = 0.2f };
            var rExp = rImm; rExp.HitMeAgo = 0.8f;
            var rNone = rImm; rNone.HitMeAgo = -1f;
            var rTell = rImm; rTell.Phase = 1; rTell.PhaseLeft = 0.3f;
            Program.Check(
                AICombatDecide.EatGap(rImm, 2.5f, P, out string wImm) && wImm.Contains("피격 무적")
                && !AICombatDecide.EatGap(rExp, 2.5f, P, out _)
                && !AICombatDecide.EatGap(rNone, 2.5f, P, out _)
                && !AICombatDecide.EatGap(rTell, 2.5f, P, out _),
                $"CMT 22.5 EatGap immunity: hitAgo=0.2 opens ('{wImm}'), expired/none/windup stay closed");

            AIGameFacts.Monster(3009, 0, out var g3009c);
            var cp3009 = CommitProfile.FromFacts(g3009c);
            bool gNull = AICombatDecide.ChargeEatGap(null, 4f, cp3009, P, out _);
            bool gChg = AICombatDecide.ChargeEatGap(new ChargeView { phase = ChargePhase.Charging }, 4f, cp3009, P, out _);
            bool gAnt = AICombatDecide.ChargeEatGap(new ChargeView { phase = ChargePhase.Anticipation }, 4f, cp3009, P, out _);
            bool gVuln = AICombatDecide.ChargeEatGap(new ChargeView { phase = ChargePhase.Vulnerable, vulnLeft = 0.8f }, 1.2f, cp3009, P, out _);
            bool gRec = AICombatDecide.ChargeEatGap(new ChargeView { phase = ChargePhase.Recover, recoverLeft = 1.0f }, 1.2f, cp3009, P, out _);
            bool gReadyFarUnk = AICombatDecide.ChargeEatGap(new ChargeView { phase = ChargePhase.Ready, cooldownLeft = -1f }, 3.2f, cp3009, P, out _);
            bool gReadyFarSoon = AICombatDecide.ChargeEatGap(new ChargeView { phase = ChargePhase.Ready, cooldownLeft = 0.1f }, 3.2f, cp3009, P, out _);
            bool gReadyCd = AICombatDecide.ChargeEatGap(new ChargeView { phase = ChargePhase.Ready, cooldownLeft = 0.6f }, 1.2f, cp3009, P, out _);
            bool gReadySoon = AICombatDecide.ChargeEatGap(new ChargeView { phase = ChargePhase.Ready, cooldownLeft = 0.1f }, 1.2f, cp3009, P, out _);
            bool gReadyUnk = AICombatDecide.ChargeEatGap(new ChargeView { phase = ChargePhase.Ready, cooldownLeft = -1f }, 1.2f, cp3009, P, out _);
            Program.Check(!gNull && !gChg && !gAnt && gVuln && gRec && !gReadyFarUnk && !gReadyFarSoon && gReadyCd && !gReadySoon && !gReadyUnk,
                "CMT 22.5 ChargeEatGap(3009 FromFacts): null/Charging/Anticipation/Ready-soon/Ready-unknown closed at any dist; Vulnerable/Recover/Ready-cd>=0.35 open");

            // Wiring checks across Watch, Sense, Many, Kit, Commit
            string cw = Src("AIChargeWatch.cs"), se = Src("AICombatSense.cs"), mn = Src("AICombatScriptSkill.Many.cs"), kt = Src("AICombatScriptSkill.Kit.cs"), cm = Src("AICombatScriptSkill.Commit.cs");
            Program.Check(
                cw.Contains("AICombatSense.IsBossEntity(em, e, id)") && cw.Contains("CommitProfile.FromFacts(gm)")
                && cw.Contains("ChargeAttackInternalState.EndOfChargeAnticipation") && cw.Contains("ChargeAttackInternalState.EndOfChargeAttack")
                && cw.Contains("if (ph == ChargePhase.Anticipation || ph == ChargePhase.Charging) BeginCharge(em, b, c, now);")
                && cw.Contains("private static readonly List<Entity> _gone = new List<Entity>();")
                && cw.IndexOf("AIChargeMath.Watched(new V2(pos.x, pos.z), _ais)", StringComparison.Ordinal) < cw.IndexOf("if (!IsCharger(em, e, od.objectID)) continue;", StringComparison.Ordinal)
                && se.Contains("k.CommitP = CommitProfile.FromFacts(gm);")
                && cm.Contains("if (!CP.NeedsCapOff || ci.CapOff)") && cm.Contains("Mode = (_st.HoldNoStrike || fleePending || safeCombat) ? CommitMode.Rest : CommitMode.Fight, SafeRetreat = safeCombat, FoeId = target.E.Index,")
                && mn.Contains("EatLock(server, player, new CombatBodyOut { Primary = bi.primary }, handReady, swingLeft, swingLen, now);")
                && mn.Contains("AICombatMany.GuessCharge(th)") && mn.Contains("_mGuessCharge.Contains(f.E)") && mn.Contains("AICombatMany.BlindGuessAllowed(") && mn.Contains("AICombatMany.GuessBlindStep(") && mn.Contains("BlindGuess = blind") && mn.Contains("AICombatBody.PickDodge(") && mn.Contains("_mGuessSwingSeq")
                && mn.Contains("t.StandClear = co.State == CommitBodyState.Side && co.MoveX == 0f && co.MoveY == 0f;")
                && mn.Contains("t.Window = AICombatMany.ChargeWindow(v, cp);") && mn.Contains("t.ShotGateOk = AICombatMany.ChargeShotGateOk(")
                && kt.Contains("AICombatDecide.EatStage2Done(_ceHealthNoted, _ceLockDone, now - _ceEatenAt, P)")
                && kt.Contains("f.ChargeDanger = true;")
                && kt.Contains("AICombatDecide.ChargeEatGap(cv, target.Dist, CommitProfileOf(target), P, out string chargeWhy)")
                && kt.Contains("AICombatDecide.CombineChargeEatGap(CommitKind(target), chargeGap, chargeWhy, meleeGap, meleeWhy, out f.GapWhy)"),
                "CMT 22.5 wiring: Watch(EndOfCharge/BeginCharge/Watched-before-IsCharger/_gone), Sense(CommitP), Commit(FoeId), Many(EatLock/BlindGuessAllowed/GuessBlindStep/StandClear/ChargeWindow/ShotGate), Kit(EatStage2Done/ChargeDanger/CombineChargeEatGap)");
        }

        // 6. Post-eat stage 2 recovery (melee / ranged / no-swing timeout), explosive BlindGuess & mixed eat-gap blocking, EatRule ChargeDanger
        {
            // Stage 2 recovery allows 2nd eat across melee swing, ranged non-swing, and no-swing timeout
            bool CanEatSecond(bool meleeSwing, bool rangedNonSwing)
            {
                int stage = 2; bool healthNoted = false, lockDone = false;
                int seq0 = 10, seq = 10; float eatenAt = 10f;
                for (float now = 10.05f; now <= 14.0f; now += 0.1f)
                {
                    if (meleeSwing && now >= 10.3f && seq == seq0) seq++;
                    if (rangedNonSwing && now >= 10.3f && seq == seq0) seq++;
                    bool swung = seq != seq0;
                    bool counts = meleeSwing ? AICombatDecide.CountsAsSwing(0, 0, false) : AICombatDecide.CountsAsSwing(2, 0, false);
                    if (swung && !counts) seq0 = seq;
                    else if (swung && counts) lockDone = true;
                    if (!healthNoted && now - eatenAt >= 1f) healthNoted = true;
                    if (AICombatDecide.EatStage2Done(healthNoted, lockDone, now - eatenAt, P)) { stage = 0; break; }
                }
                if (stage != 0) return false;
                var c2 = AICombatDecide.EatRule(new CombatEatFacts { HasFood = true, Missing = 60, FoodHeal = 50, SmallestHeal = 50, Attached = false }, P);
                return c2.Eat;
            }
            Program.Check(CanEatSecond(true, false) && CanEatSecond(false, true) && CanEatSecond(false, false)
                && !AICombatDecide.EatStage2Done(true, false, 1.5f, P) && AICombatDecide.EatStage2Done(true, false, P.EatLockWatchSeconds + 0.1f, P),
                "CMT 22.6 stage 2 eat recovery: melee swing, ranged non-swing, and no-swing timeout all return to stage 0 for 2nd eat");

            // Explosive mixed chargers (3130/3188) excluded from BlindGuess; 3130/3188/3191 blocked from chargeGap-only eat
            string OtherOf(int id) { AIGameFacts.Monster(id, 0, out var gm); return AICombatScript.OtherAttacks(gm.attacks.ConvertAll(a => a.kind)); }
            string o3130 = OtherOf(3130), o3188 = OtherOf(3188), o3191 = OtherOf(3191), o3009 = OtherOf(3009);
            bool bg3130 = AICombatMany.BlindGuessAllowed(ManyKind.Guess, true, false, false, o3130);
            bool bg3188 = AICombatMany.BlindGuessAllowed(ManyKind.Guess, true, false, false, o3188);
            bool bgPlain = AICombatMany.BlindGuessAllowed(ManyKind.Guess, true, false, false, "");
            bool gap3130 = AICombatDecide.CombineChargeEatGap(false, true, "돌진 쿨다운 0.60초", false, "다음 전조를 모름", out _);
            bool gap3188 = AICombatDecide.CombineChargeEatGap(false, true, "돌진 취약 0.80초", false, "다음 전조를 모름", out _);
            bool gap3191 = AICombatDecide.CombineChargeEatGap(false, true, "돌진 쿨다운 0.60초", false, "다음 전조를 모름", out _);
            bool gap3009 = AICombatDecide.CombineChargeEatGap(true, true, "돌진 쿨다운 0.60초", false, "다음 전조를 모름", out _);
            Program.Check(!bg3130 && !bg3188 && bgPlain && !gap3130 && !gap3188 && !gap3191 && gap3009 && o3009 == "charge" && o3191.Contains("charge"),
                $"CMT 22.6 explosive/mixed guards: BlindGuess 3130={bg3130}/3188={bg3188}/plain={bgPlain}, mixed eat gap 3130/3188/3191 blocked while pure 3009 opens");

            // EatRule blocks eating under ChargeDanger even when !Attached (4-tile anticipation, other foe charging), and when view is null
            var rAnt4 = AICombatDecide.EatRule(new CombatEatFacts { HasFood = true, Missing = 80, FoodHeal = 50, SmallestHeal = 50, Attached = false, ChargeDanger = true, ChargeDangerWhy = "돌진 전조 중", Gap = false, GapWhy = "돌진 전조 중" }, P);
            var rOtherChg = AICombatDecide.EatRule(new CombatEatFacts { HasFood = true, Missing = 80, FoodHeal = 50, SmallestHeal = 50, Attached = false, ChargeDanger = true, ChargeDangerWhy = "다른 적 돌진 중", Gap = true, GapWhy = "쿨다운" }, P);
            bool nullGap = AICombatDecide.ChargeEatGap(null, 2.0f, CommitProfile.Brute, P, out string nullWhy);
            var rNullView = AICombatDecide.EatRule(new CombatEatFacts { HasFood = true, Missing = 80, FoodHeal = 50, SmallestHeal = 50, Attached = true, Gap = nullGap, GapWhy = nullWhy }, P);
            Program.Check(!rAnt4.Eat && rAnt4.Wait && rAnt4.Rule == "no-waste-wait"
                && !rOtherChg.Eat && rOtherChg.Wait && rOtherChg.Rule == "no-waste-wait"
                && !nullGap && !rNullView.Eat && rNullView.Wait && rNullView.Rule == "no-waste-wait",
                $"CMT 22.6 EatRule ChargeDanger & null view: 4-tile ant={rAnt4.Rule}, other charging={rOtherChg.Rule}, null view={rNullView.Rule}");
        }

        // 7. Derived SafeStart & SideStep for 3553 / 3130 / 3140 and EndOfCharge state sequence
        {
            var gOpen = new CombatGround(7); gOpen.Build(0f, 0f, 0f, (x, y) => CombatGround.Open);
            bool CheckDerived(int id, out float safeStart, out float sideStep, out bool backOk, out bool sideOk)
            {
                AIGameFacts.Monster(id, 0, out var gm);
                var cp = CommitProfile.FromFacts(gm);
                safeStart = cp.SafeStart; sideStep = cp.SideStep;
                float dNear = cp.SafeStart - 0.1f;
                var vAnt = new ChargeView { phase = ChargePhase.Anticipation, phaseElapsed = 0.1f, pos = new V2(0f, dNear), dir = new V2(0f, -1f), aimAtMe = true, targetKnown = true };
                var oBack = AICombatCommit.Step(new CommitBodyIn { Now = 1f, Me = new V2(0f, 0f), HasTarget = true, Foe = new V2(0f, dNear), View = vAnt, ChargeN = 1, Ground = gOpen, Mode = CommitMode.DodgeOnly, FoeId = id }, new CommitBodyMemory(), cp);
                backOk = oBack.State == CommitBodyState.Back && oBack.Dodge && oBack.MoveY < -0.8f;
                var vGo = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0.02f, pos = new V2(0f, cp.SafeStart), dir = new V2(0f, -1f), aimAtMe = true, targetKnown = true };
                AICombatCommit.PickSide(vGo, new V2(0f, 0f), gOpen, cp, out _, out _, out _, out bool forced);
                sideOk = !forced;
                return backOk && sideOk;
            }
            bool ok3553 = CheckDerived(3553, out float ss3553, out float st3553, out bool b3553, out bool s3553);
            bool ok3130 = CheckDerived(3130, out float ss3130, out float st3130, out bool b3130, out bool s3130);
            bool ok3140 = CheckDerived(3140, out float ss3140, out float st3140, out bool b3140, out bool s3140);
            Program.Check(ok3553 && ss3553 > 2.5f && st3553 > 2.5f && ok3130 && ss3130 > 2.5f && ok3140 && ss3140 > 2.5f,
                $"CMT 22.7 derived SafeStart/SideStep: 3553({ss3553:F2}/{st3553:F2} back={b3553} side={s3553}), 3130({ss3130:F2}/{st3130:F2} back={b3130} side={s3130}), 3140({ss3140:F2}/{st3140:F2} back={b3140} side={s3140})");

            // 3140/3553 EndOfCharge sequence mapped to Charging keeps DodgeOnly active and blocks eating until Recover/Ready
            AIGameFacts.Monster(3553, 0, out var g3553); var cp3553 = CommitProfile.FromFacts(g3553);
            var mEnd = new CommitBodyMemory();
            var vRun = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0.1f, pos = new V2(0f, cp3553.SafeStart), dir = new V2(0f, -1f), aimAtMe = true, targetKnown = true };
            var vEndAtk = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 1.2f, pos = new V2(0f, 1.5f), dir = new V2(0f, -1f), aimAtMe = true, targetKnown = true };
            var vRec = new ChargeView { phase = ChargePhase.Recover, phaseElapsed = 0.1f, pos = new V2(0f, 1.5f), dir = new V2(0f, -1f), recoverLeft = 0.5f };
            var e1 = AICombatCommit.Step(new CommitBodyIn { Now = 1.0f, Me = new V2(0f, 0f), HasTarget = true, Foe = vRun.pos, View = vRun, ChargeN = 1, Ground = gOpen, Mode = CommitMode.DodgeOnly, FoeId = 3553 }, mEnd, cp3553);
            var e2 = AICombatCommit.Step(new CommitBodyIn { Now = 2.1f, Me = new V2(2.5f, 0f), HasTarget = true, Foe = vEndAtk.pos, View = vEndAtk, ChargeN = 1, Ground = gOpen, Mode = CommitMode.DodgeOnly, FoeId = 3553 }, mEnd, cp3553);
            bool eatEndAtk = AICombatDecide.ChargeEatGap(vEndAtk, 3.0f, cp3553, P, out _);
            var e3 = AICombatCommit.Step(new CommitBodyIn { Now = 2.6f, Me = new V2(3.5f, 0f), HasTarget = true, Foe = vRec.pos, View = vRec, ChargeN = 1, Ground = gOpen, Mode = CommitMode.DodgeOnly, FoeId = 3553 }, mEnd, cp3553);
            Program.Check(e1.State == CommitBodyState.Side && e1.Dodge && e2.State == CommitBodyState.Side && e2.Dodge && !eatEndAtk && e3.State == CommitBodyState.Idle && !e3.Dodge,
                $"CMT 22.7 EndOfCharge sequence(3553): run={e1.State}, endAttack={e2.State}/eat={eatEndAtk}, recover={e3.State}");
        }

        // 8. Many SideStand preservation, ChargeWindow/ChargeShotGateOk guards, Flee jumpOrCharge arbitration, and CommitBodyMemory FoeId separation
        {
            var gOpen = new CombatGround(7); gOpen.Build(0f, 0f, 0f, (x, y) => CombatGround.Open);
            var ts = new List<ManyThreat>
            {
                new ManyThreat { Id = 10, Name = "Brute", Kind = ManyKind.Charge, X = 0f, Y = 4f, Dist = 4f, Hazard = true, StandClear = true, HitIn = 0f, PreferX = 0f, PreferY = 0f, Need = 1.5f, Band = 4f, LineOpen = true, ShotGateOk = false, MeleeQuiet = false },
            };
            AICombatMany.DodgePick(0f, 0f, ts, 0, gOpen, P, out float ddx, out float ddy, out bool dforced, out string dpick);
            var fo = AICombatMany.Frame(new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = P.Walk, T = ts, G = gOpen, CanShoot = false, ShootMax = 10f }, new ManyMemory(), P);
            Program.Check(ddx == 0f && ddy == 0f && !dforced && dpick == "stand" && fo.Dodging && fo.MoveX == 0f && fo.MoveY == 0f && !fo.Forced && fo.Pick == "stand",
                $"CMT 22.8 Many SideStand: DodgePick & Frame preserve stationary stand ({dpick}, move={fo.MoveX:F1},{fo.MoveY:F1}, forced={fo.Forced})");

            // ChargeWindow & ChargeShotGateOk block null view and Brute capOff=false bypass
            AIGameFacts.Monster(3009, 0, out var g3009w); var cp3009w = CommitProfile.FromFacts(g3009w);
            AIGameFacts.Monster(3180, 0, out var g3180w); var cp3180w = CommitProfile.FromFacts(g3180w);
            var vBruteCapOn = new ChargeView { phase = ChargePhase.Vulnerable, vulnLeft = 2.0f, capKnown = true, capOff = false };
            var vBruteWinEnd = new ChargeView { phase = ChargePhase.Vulnerable, vulnLeft = 0.05f, capKnown = true, capOff = true };
            var v3009Ready = new ChargeView { phase = ChargePhase.Ready, cooldownLeft = 0.8f, capKnown = false, capOff = false };
            var v3009Ant = new ChargeView { phase = ChargePhase.Anticipation, phaseElapsed = 0.2f };
            bool wNull = AICombatMany.ChargeWindow(null, cp3009w);
            bool sgNull = AICombatMany.ChargeShotGateOk(CommitBodyState.Idle, null, cp3009w, 5f, true, 10f, P);
            bool wBruteOff = AICombatMany.ChargeWindow(vBruteCapOn, cp3180w);
            bool sgBruteOff = AICombatMany.ChargeShotGateOk(CommitBodyState.Keep, vBruteCapOn, cp3180w, 5f, true, 10f, P);
            bool sgBruteEnd = AICombatMany.ChargeShotGateOk(CommitBodyState.Keep, vBruteWinEnd, cp3180w, 5f, true, 10f, P);
            bool sg3009Open = AICombatMany.ChargeShotGateOk(CommitBodyState.Idle, v3009Ready, cp3009w, 5f, true, 10f, P);
            bool sg3009Ant = AICombatMany.ChargeShotGateOk(CommitBodyState.Hold, v3009Ant, cp3009w, 5f, true, 10f, P);
            Program.Check(!wNull && !sgNull && !wBruteOff && !sgBruteOff && !sgBruteEnd && sg3009Open && !sg3009Ant,
                $"CMT 22.8 Many ChargeWindow/ShotGate: null={sgNull}, bruteCapOn={sgBruteOff}, bruteWinEnd={sgBruteEnd}, 3009Ready={sg3009Open}, 3009Ant={sg3009Ant}");

            // Flee jumpOrCharge blocks Slide/WaitShot overwrite when dodging a mixed charger
            var mR = new RangeDodgeMemory { From = new V2(0f, 0f), Dir = new V2(1f, 0f) };
            var rH = new RangeDodgeOut { Dodging = true, Hold = true, Need = 1.1f, ImpactIn = 0.3f };
            var pSlide = AICombatRange.Arbitrate(rH, mR, new V2(6f, 1.5f), 5.7f, true, new V2(-0.6f, -0.8f), false, true, new V2(6.9f, 2.7f), out _, out _, 0.45f, 1.8f, null);
            var pChargeDodge = AICombatRange.Arbitrate(rH, mR, new V2(6f, 1.5f), 5.7f, true, new V2(-0.6f, -0.8f), false, true, new V2(6.9f, 2.7f), out _, out _, -1f, 0f, null);
            Program.Check(pSlide == AICombatRange.OverPick.Slide && pChargeDodge == AICombatRange.OverPick.MeleeFirst,
                $"CMT 22.8 Flee jumpOrCharge arbitration: melee allows {pSlide}, active chargeDodge forces {pChargeDodge}");

            // CommitBodyMemory separates SideN and BackN by FoeId when ChargeN collides across chargers
            var mf = new CommitBodyMemory();
            var vFoeA = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0.05f, pos = new V2(0f, 4f), dir = new V2(0f, -1f), aimAtMe = true, targetKnown = true };
            var vFoeB = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0.05f, pos = new V2(4f, 0f), dir = new V2(-1f, 0f), aimAtMe = true, targetKnown = true };
            var oA = AICombatCommit.Step(new CommitBodyIn { Now = 1.0f, Me = new V2(0f, 0f), HasTarget = true, Foe = vFoeA.pos, View = vFoeA, ChargeN = 2, Ground = gOpen, Mode = CommitMode.DodgeOnly, FoeId = 7 }, mf, cp3180w);
            var oB = AICombatCommit.Step(new CommitBodyIn { Now = 1.05f, Me = new V2(0f, 0f), HasTarget = true, Foe = vFoeB.pos, View = vFoeB, ChargeN = 2, Ground = gOpen, Mode = CommitMode.DodgeOnly, FoeId = 8 }, mf, cp3180w);
            var mb = new CommitBodyMemory();
            var vAntA = new ChargeView { phase = ChargePhase.Anticipation, phaseElapsed = 0.1f, pos = new V2(0f, 1.5f), dir = new V2(0f, -1f), aimAtMe = true, targetKnown = true };
            var vAntB = new ChargeView { phase = ChargePhase.Anticipation, phaseElapsed = 0.1f, pos = new V2(0f, 4.0f), dir = new V2(0f, -1f), aimAtMe = true, targetKnown = true };
            var obA = AICombatCommit.Step(new CommitBodyIn { Now = 1.0f, Me = new V2(0f, 0f), HasTarget = true, Foe = vAntA.pos, View = vAntA, ChargeN = 3, Ground = gOpen, Mode = CommitMode.Fight, FoeId = 7 }, mb, cp3180w);
            var obB = AICombatCommit.Step(new CommitBodyIn { Now = 1.05f, Me = new V2(0f, 0f), HasTarget = true, Foe = vAntB.pos, View = vAntB, ChargeN = 3, Ground = gOpen, Mode = CommitMode.Fight, FoeId = 8 }, mb, cp3180w);
            Program.Check(oA.ChargeGo && Math.Abs(oA.MoveX) > 0.8f && oB.ChargeGo && Math.Abs(oB.MoveY) > 0.8f && mf.SideFoe == 8
                && obA.State == CommitBodyState.Back && mb.BackFoe == 7 && obB.State == CommitBodyState.Hold,
                $"CMT 22.8 CommitBodyMemory FoeId separation: Side A({oA.MoveX:F1},{oA.MoveY:F1}) -> B({oB.MoveX:F1},{oB.MoveY:F1}) go={oB.ChargeGo}; Back A={obA.State} -> B={obB.State}");
        }

        // 9. GuessBlindStep multi-tick behavior (delayed swing, re-approach after back-off, transition sync, non-swing eat seq)
        {
            int lastSeq = 5; float pressAt = -99f, backUntil = -1f;
            // (1) press -> 2-tick delay with intermediate !primaryWanted -> swing starts -> back-off once
            bool p1 = AICombatMany.GuessBlindStep(10.00f, 5, ref lastSeq, ref pressAt, ref backUntil, true, true, true, P);
            bool p2 = AICombatMany.GuessBlindStep(10.05f, 5, ref lastSeq, ref pressAt, ref backUntil, false, true, true, P);
            bool p3 = AICombatMany.GuessBlindStep(10.10f, 6, ref lastSeq, ref pressAt, ref backUntil, true, true, true, P);
            bool ok1 = p1 && !p2 && !p3 && Near(backUntil, 10.10f + P.GuessBackSeconds) && pressAt < 0f;
            // (2) after back-off expires -> re-press -> second swing triggers second back-off
            float t2 = backUntil + 0.05f;
            bool p4 = AICombatMany.GuessBlindStep(t2, 6, ref lastSeq, ref pressAt, ref backUntil, true, true, true, P);
            bool p5 = AICombatMany.GuessBlindStep(t2 + 0.05f, 7, ref lastSeq, ref pressAt, ref backUntil, true, true, true, P);
            bool ok2 = p4 && !p5 && Near(backUntil, t2 + 0.05f + P.GuessBackSeconds);
            // (3) jump/charge path syncs lastSeq & clears pressAt -> entering blind causes no false back-off
            int seq3 = 12; float press3 = -99f, back3 = -1f;
            bool p6 = AICombatMany.GuessBlindStep(20.00f, 12, ref seq3, ref press3, ref back3, true, true, true, P);
            // even if seq jumped right before sync cleared pressAt, no false back-off
            int seq3b = 11; float press3b = -99f, back3b = -1f;
            bool p6b = AICombatMany.GuessBlindStep(20.00f, 12, ref seq3b, ref press3b, ref back3b, true, true, true, P);
            bool ok3 = p6 && back3 < 0f && p6b && back3b < 0f;
            // (4) countsAsSwing=false (e.g., eating changed seq) does not trigger back-off
            int seq4 = 20; float press4 = 30.00f, back4 = -1f;
            bool p7 = AICombatMany.GuessBlindStep(30.10f, 21, ref seq4, ref press4, ref back4, false, false, false, P);
            bool ok4 = !p7 && back4 < 0f && seq4 == 21;
            Program.Check(ok1 && ok2 && ok3 && ok4,
                $"CMT 22.9 GuessBlindStep multi-tick: delaySwing={ok1}, reSwing={ok2}, syncNoFalseBack={ok3}, nonSwingIgnored={ok4}");
        }

        // 10. C21: ChargePassed early pursuit, Forced>=ForcedLimit no-flee during Charging, EndOfCharge preservation, KeepsHeldPursuit (18 tiles & cd > 0)
        {
            AIGameFacts.Monster(3009, 0, out var g3009p);
            var cp3009 = CommitProfile.FromFacts(g3009p);
            var gOpen = new CombatGround(7); gOpen.Build(0f, 0f, 0f, (x, y) => CombatGround.Open);
            var gTight = new CombatGround(7); gTight.Build(0f, 0f, 0f, (x, y) => Math.Abs(x) >= 1 ? CombatGround.Tile : CombatGround.Open);

            // C21-1: passed behind me beyond HitReach + 0.5 -> early Keep pursuit in Fight, Idle in DodgeOnly
            var vPassed = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 1.0f, pos = new V2(0f, -5.5f), dir = new V2(0f, -1f), aimAtMe = true, targetKnown = true };
            bool passed = AICombatCommit.ChargePassed(vPassed, new V2(0f, 0f), cp3009);
            var mFight = new CommitBodyMemory { SideN = 1, SideFoe = 3009, SideDir = new V2(1f, 0f) };
            var oFight = AICombatCommit.Step(new CommitBodyIn { Now = 2f, Me = new V2(0f, 0f), HasTarget = true, Foe = vPassed.pos, View = vPassed, ChargeN = 1, Ground = gOpen, Mode = CommitMode.Fight, FoeId = 3009 }, mFight, cp3009);
            var mDodge = new CommitBodyMemory { SideN = 1, SideFoe = 3009, SideDir = new V2(1f, 0f) };
            var oDodge = AICombatCommit.Step(new CommitBodyIn { Now = 2f, Me = new V2(0f, 0f), HasTarget = true, Foe = vPassed.pos, View = vPassed, ChargeN = 1, Ground = gOpen, Mode = CommitMode.DodgeOnly, FoeId = 3009 }, mDodge, cp3009);
            Program.Check(passed && oFight.State == CommitBodyState.Keep && !oFight.Dodge && oFight.MoveY < -0.5f && oDodge.State == CommitBodyState.Idle && !oDodge.Dodge,
                $"CMT 22.10 C21-1 ChargePassed: passed={passed}, fight={oFight.State}(my={oFight.MoveY:F2}), dodgeOnly={oDodge.State}(dodge={oDodge.Dodge})");

            // C21-2: Forced >= ForcedLimit and active Relocating failure while Charging defer NoPlace and keep pursuing
            var mForced = new CommitBodyMemory { SideN = 1, SideFoe = 3009, SideDir = new V2(1f, 0f), Forced = cp3009.ForcedLimit };
            var oForced = AICombatCommit.Step(new CommitBodyIn { Now = 2f, Me = new V2(0f, 0f), HasTarget = true, Foe = vPassed.pos, View = vPassed, ChargeN = 1, Ground = gTight, Mode = CommitMode.Fight, FoeId = 3009 }, mForced, cp3009);
            var mReloc = new CommitBodyMemory { SideN = 1, SideFoe = 3009, SideDir = new V2(1f, 0f), Relocating = true, RelX = 0, RelY = 5, RelAt = -99f, RelPath = new List<(int x, int y)> { (0, 5) } };
            var oReloc = AICombatCommit.Step(new CommitBodyIn { Now = 2f, Me = new V2(0f, 0f), HasTarget = true, Foe = vPassed.pos, View = vPassed, ChargeN = 1, Ground = gTight, Mode = CommitMode.Fight, FoeId = 3009 }, mReloc, cp3009);
            Program.Check(!oForced.NoPlace && oForced.State == CommitBodyState.Keep && mForced.Forced == cp3009.ForcedLimit
                && !oReloc.NoPlace && oReloc.State == CommitBodyState.Keep && mReloc.Relocating,
                $"CMT 22.10 C21-2 Forced/Relocating during Charging: forcedNoPlace={oForced.NoPlace}/{oForced.State}, relocNoPlace={oReloc.NoPlace}/{oReloc.State}");

            // C21-3: ahead (Dot > 0) or within clear distance stays in Side (EndOfCharge preserved)
            var vAhead = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0.8f, pos = new V2(0f, 2.0f), dir = new V2(0f, -1f), aimAtMe = true, targetKnown = true };
            var vTooClose = new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 0.8f, pos = new V2(0f, -1.0f), dir = new V2(0f, -1f), aimAtMe = true, targetKnown = true };
            var oAhead = AICombatCommit.Step(new CommitBodyIn { Now = 2f, Me = new V2(0f, 0f), HasTarget = true, Foe = vAhead.pos, View = vAhead, ChargeN = 1, Ground = gOpen, Mode = CommitMode.Fight, FoeId = 3009 }, new CommitBodyMemory(), cp3009);
            Program.Check(!AICombatCommit.ChargePassed(vAhead, new V2(0f, 0f), cp3009) && !AICombatCommit.ChargePassed(vTooClose, new V2(0f, 0f), cp3009) && oAhead.State == CommitBodyState.Side && oAhead.Dodge,
                $"CMT 22.10 C21-3 EndOfCharge/ahead preserved: aheadState={oAhead.State}");

            // C21-4: KeepsHeldPursuit extends to RangedSenseTiles (18f) during Charging/Recover/Vulnerable/active Ready cooldown and rejects cd==0 / >18 / targetsOther
            var vChg = new ChargeView { phase = ChargePhase.Charging };
            var vRec = new ChargeView { phase = ChargePhase.Recover, recoverLeft = 0.5f };
            var vVul = new ChargeView { phase = ChargePhase.Vulnerable, vulnLeft = 1.0f };
            var vCdOn = new ChargeView { phase = ChargePhase.Ready, cooldownLeft = 0.8f };
            var vCdZero = new ChargeView { phase = ChargePhase.Ready, cooldownLeft = 0f };
            var vOther = new ChargeView { phase = ChargePhase.Charging, targetsOther = true };
            bool pChg = AICombatCommit.KeepsHeldPursuit(true, true, 13.5f, P.RangedSenseTiles, 2f, vChg, cp3009);
            bool pRec = AICombatCommit.KeepsHeldPursuit(true, true, 17.5f, P.RangedSenseTiles, 2f, vRec, cp3009);
            bool pVul = AICombatCommit.KeepsHeldPursuit(true, true, 13.5f, P.RangedSenseTiles, 2f, vVul, cp3009);
            bool pCdOn = AICombatCommit.KeepsHeldPursuit(true, true, 13.5f, P.RangedSenseTiles, 2f, vCdOn, cp3009);
            bool pCdZero = AICombatCommit.KeepsHeldPursuit(true, true, 13.5f, P.RangedSenseTiles, 2f, vCdZero, cp3009);
            bool pFar = AICombatCommit.KeepsHeldPursuit(true, true, 18.5f, P.RangedSenseTiles, 2f, vChg, cp3009);
            bool pOther = AICombatCommit.KeepsHeldPursuit(true, true, 10f, P.RangedSenseTiles, 2f, vOther, cp3009);
            bool baseKeepsHeld = !AICombatCommit.KeepsHeld(true, true, 15.5f, 8f, 1f, false, cp3009);
            Program.Check(pChg && pRec && pVul && pCdOn && !pCdZero && !pFar && !pOther && baseKeepsHeld,
                $"CMT 22.10 C21-4 KeepsHeldPursuit: chg={pChg}, rec={pRec}, vul={pVul}, cdOn={pCdOn}, cdZero={pCdZero}, far={pFar}, other={pOther}, base8={baseKeepsHeld}");

            string se = Src("AICombatSense.cs"), cb = Src("AIBrain.CombatScript.cs"), mn = Src("AICombatScriptSkill.Many.cs");
            Program.Check(se.Contains("bool keepCommitPursuit = d <= P.RangedSenseTiles && AIBrain.CombatScriptIsHeldCommit(ents[i], player, d, now);")
                && cb.Contains("internal static bool CombatScriptIsHeldCommit(Entity e, Entity player, float dist, float now)")
                && cb.Contains("AICombatCommit.KeepsHeldPursuit(true, true, f.Dist, P.RangedSenseTiles")
                && mn.Contains("bool heldCommitPursuit = f.E == AIBrain.CombatScriptHeld && CommitKind(f) && AICombatCommit.KeepsHeldPursuit("),
                "CMT 22.10 C21 wiring: Sense, CombatScriptLightThreat, and Many.cs preserve held charger pursuit up to RangedSenseTiles");
        }
    }
    static int Count(string s, string sub) { int n = 0, i = 0; while ((i = s.IndexOf(sub, i, StringComparison.Ordinal)) >= 0) { n++; i += sub.Length; } return n; }
}
