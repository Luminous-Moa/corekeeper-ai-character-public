// CMY — the melee many body's live defects (근접여러마리 실기, 2026-11-28; session 코어키퍼-AI-캐릭터
// work/2026-11/2026-11-28-근접여러마리-실기결함.md): the Electro-Pest's jump read by the jump body in the many body (결함 1 1안), a
// jump kind's hit counted by the damage record (결함 1 덧붙임), the threat words without a dead enemy (결함 2 1안).
using System;
using System.Collections.Generic;

public static partial class CombatManyTests
{
    static void LiveFix()
    {
        // 결함 1 1안: AFPestElectric 6839 — a jump only, its wind-up 0.40 under the strike gate (StopBeforeAir 0.45): a guessed kind for the
        // strike, its jump the jump body's to read; a jump kind the body strikes, another refused kind and an unread one are not GuessJump
        var pest = Kind("AFPestElectric", melee: false, other: "jump", jump: true, jumpTell: 0.40f);
        var red = Kind("AggressiveSlimeBlob", melee: false, other: "jump", jump: true, jumpTell: 0.55f);
        var mortar = Kind("Mortar", melee: false, other: "mortar"); var unread = Kind("X", known: false);
        var bossJump = Kind("Glurch", melee: false, other: "jump", jump: true, boss: true, jumpTell: 0.55f);
        Program.Check(AICombatMany.KindOf(pest) == ManyKind.Guess && AICombatMany.GuessJump(pest)
            && AICombatMany.KindOf(red) == ManyKind.Jump && !AICombatMany.GuessJump(red)
            && !AICombatMany.GuessJump(mortar) && !AICombatMany.GuessJump(unread) && !AICombatMany.GuessJump(bossJump),
            "CMY 결함 1: the Electro-Pest (jump only, wind-up 0.40) is guessed for the strike and GuessJump for the read; a struck jump kind, another refused kind, an unread kind and a boss are not");
        Program.Check(AICombatKind.JumpRead(pest) && !AICombatKind.JumpOk(pest) && AICombatKind.JumpRead(red) && AICombatKind.JumpOk(red),
            "CMY 결함 1: JumpRead (the record's only attack a jump) holds for both; JumpOk adds the wind-up gate");
        // the hit-and-run's back-off (a guessed kind with no attack to read; the GuessJump kind is struck between its jumps, PestFix): its guessed zone + DodgeEdgeHold
        float gz = P.FoeReachFallback + 0.3f + P.GuessReachPad;
        float plain = AICombatMany.GuessBackTiles(gz, P);
        Program.Check(Math.Abs(plain - (gz + P.DodgeEdgeHold)) < 1e-4f,
            $"CMY 결함 1: the back-off after a swing at a guessed kind with nothing read is its guessed zone + DodgeEdgeHold ({plain:F2})");

        // 결함 1 덧붙임: a jump kind's hit (no wind-up followed: Phase 0) is counted by its damage record — one hit, placed on it, no 'src=none'
        {
            var m = new CombatMeasure();
            var s = new CombatFoeSample { Id = 7, Name = "AFPestElectric", Phase = 0, PhaseLeft = -1f, Anticipation = -1f, AttackLen = -1f, X = 1.5f, Y = 0f, Zone = 2.3f, RecTick = -1 };
            m.Frame(new CombatMeSample { T = 1.0, Tick = 20, TickRate = 20f, Hp = 178, HpIsHit = true }, new List<CombatFoeSample> { s });
            s.RecTick = 21;
            m.Frame(new CombatMeSample { T = 1.05, Tick = 21, TickRate = 20f, Hp = 85, HpIsHit = true }, new List<CombatFoeSample> { s });
            Program.Check(m.HitsCounted == 1 && m.HitsUnplaced == 0 && m.LastHitFoe == 7 && m.Lines.Exists(l => l.StartsWith("hit ") && l.Contains("src=rec")) && !m.Lines.Exists(l => l.Contains("src=none")),
                $"CMY 결함 1 덧붙임: a jump kind's record and my health drop in one frame are one hit on it (counted {m.HitsCounted}, unplaced {m.HitsUnplaced}, lastHitFoe {m.LastHitFoe})");
        }
        // … also while a melee kind's attack is open: the drop is the record's hit, not put on the melee attack as well (no double count)
        {
            var m = new CombatMeasure();
            var cav = new CombatFoeSample { Id = 42, Name = "Caveling", Phase = 0, PhaseLeft = -1f, Anticipation = 0.35f, AttackLen = 0.6f, X = 1.2f, Y = 0f, Zone = 2.3f, RecTick = -1 };
            var pj = new CombatFoeSample { Id = 7, Name = "AFPestElectric", Phase = 0, PhaseLeft = -1f, Anticipation = -1f, AttackLen = -1f, X = -1.5f, Y = 0f, Zone = 2.3f, RecTick = -1 };
            void F(double t, int hp) => m.Frame(new CombatMeSample { T = t, Tick = (long)Math.Round(t * 20.0), TickRate = 20f, Hp = hp, HpIsHit = true }, new List<CombatFoeSample> { cav, pj });
            F(0.95, 178);
            cav.Phase = 1; cav.PhaseLeft = 0.35f; F(1.0, 178);
            cav.Phase = 2; cav.PhaseLeft = 0.6f; F(1.35, 178);
            pj.RecTick = 30; F(1.5, 85);
            Program.Check(m.HitsCounted == 1 && m.LastHitFoe == 7 && !m.Lines.Exists(l => l.StartsWith("hit ") && l.Contains("e=42")),
                $"CMY 결함 1 덧붙임: a drop in the frame the record names the jump kind is its hit, not the open melee attack's too (counted {m.HitsCounted}, lastHitFoe {m.LastHitFoe})");
        }

        // 결함 2 1안: the threat words leave out an enemy dead or gone since its reading (the slime killed 0.1 s before the new mode)
        {
            var r = new List<(string why, float at, bool live)>
            {
                ("AFPestElectric 3.2칸: 나를 노림, 아는 길로 올 수 있음", 99.9f, true),
                ("AggressiveSlimeBlob 1.9칸: 나를 노림, 아는 길로 올 수 있음", 99.95f, false),
                ("Larva 2.0칸: 나를 노림", 97.0f, true),
            };
            string w = AICombatMode.ThreatWords(r, 100f, 2f);
            var many = new List<(string why, float at, bool live)> { ("a", 99.1f, true), ("b", 99.4f, true), ("c", 99.2f, true), ("d", 99.3f, true) };
            Program.Check(w == "AFPestElectric 3.2칸: 나를 노림, 아는 길로 올 수 있음" && AICombatMode.ThreatWords(many, 100f, 2f) == "b; d; c" && AICombatMode.ThreatWords(r, 100f, 0.05f) == "",
                $"CMY 결함 2: the threat words name only live enemies read within the window, nearest-in-time first, at most three ('{w}')");
        }
    }
}
