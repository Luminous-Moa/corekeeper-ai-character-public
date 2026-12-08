// CSM · CSW: 전투 스크립트 1a · 1b-1 (2026-11-13, work/2026-11/2026-11-13-전투스크립트-설계/design.md 개정 2.1, 8.1).
//   CSM  Core/AICombatScript: the T(e) case table ("the hit is over" by time), the zone, the safety valve (who targets me,
//        the game facts' attack kinds), the release doors, why a skill ended, the measure plan; Core/AICombatGround: the walk
//        map; Core/AICombatMeasure: the measure lines on made-up frames; the duel model's frame with k = 0 and k = 1.
//   CSW  the brain hook's decision (AICombatScript.Hook): the switch off (combatscript.off; 기본 켬) changes nothing, the heavy observation only at an
//        event, "not yet", the light keep, the state outliving a restart, the tail; and the wiring in the Unity sources
//        (read as text).
// The duel model imitates the game; it is not the game. Its body assertions (bait: no standoff, kill, hits taken) are 1b-2,
// when the product's own body machine is plugged in; here it only checks that the model's frame runs and agrees with the
// Core's own exit-time formula for both values of k.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class CombatScriptTests
{
    static string Src(string name) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static bool Near(float a, float b, float eps = 1e-4f) => Math.Abs(a - b) <= eps;
    static readonly CombatScriptParams P = new CombatScriptParams();

    // a ready melee enemy (the Caveling's numbers: range 1.5, wind-up 0.35, the data's cooldown 1~3) with me at `dist`
    static CombatFoeRead Foe(float dist = 1.6f) => new CombatFoeRead { Phase = 0, PhaseLeft = -1f, SinceTellEnd = -1f, CooldownLeft = 0f, Anticipation = 0.35f, CooldownMin = 1f, Range = 1.5f, BodyRadius = 0.3f, Dist = dist, HitMeAgo = -1f };

    public static void RunMachine()
    {
        // ---- T(e): one check per case of design 2.3's table. The hit lands HitDelay (0.2 s, measured) after the wind-up's end.
        Program.Check(Near(P.VictimHitDelay, 0.2f) && Near(P.HitWindowPad, 0.05f), "numbers: the hit is judged 0.2 s after the wind-up's end (measured: health drops and the game's damage records, all 4 ticks — a value of the one who is hit); it counts as still to come one tick longer");
        var r = Foe(); r.Phase = 1; r.PhaseLeft = 0.2f;
        var h = AICombatScript.TimeToHit(r, P);
        Program.Check(h.Case == CombatHitCase.Tell && Near(h.T, 0.4f), "T(e) 전조: the wind-up's rest + the hit delay");
        r.PhaseLeft = -1f;
        Program.Check(AICombatScript.TimeToHit(r, P).Case == CombatHitCase.Unknown && AICombatScript.TimeToHit(r, P).T < 0f, "T(e) 전조인데 남은 시간을 못 읽음: 모름");
        r = Foe(); r.Phase = 2; r.PhaseLeft = 0.25f; r.SinceTellEnd = 0.1f; r.HitDone = true;
        h = AICombatScript.TimeToHit(r, P);
        Program.Check(h.Case == CombatHitCase.Striking && h.T == 0f, "T(e) 타격 중: within 0.25 s of the wind-up's end the hit is still to come — also when the game's hitDone flag is already set (it comes before my health drops)");
        r.SinceTellEnd = 0.24f;
        Program.Check(AICombatScript.TimeToHit(r, P).Case == CombatHitCase.Striking, "T(e) 타격 중: 0.24 s after the wind-up's end is inside the window");
        r.SinceTellEnd = 0.3f; r.PhaseLeft = 0.05f;
        h = AICombatScript.TimeToHit(r, P);
        Program.Check(h.Case == CombatHitCase.StrikeDone && Near(h.T, 0.05f + 1f + 0.35f + 0.2f), "T(e) 판정 끝 (by time: 0.25 s after the wind-up's end): the attack's rest + the data's lower cooldown + the wind-up + the hit delay");
        r.CooldownMin = -1f;
        Program.Check(Near(AICombatScript.TimeToHit(r, P).T, 0.05f + 0.35f + 0.2f), "T(e) 판정 끝, cooldown not in the data: counted as 0");
        r.Anticipation = -1f;
        Program.Check(AICombatScript.TimeToHit(r, P).Case == CombatHitCase.Unknown, "T(e) 판정 끝, wind-up unknown: 모름");
        r = Foe(); r.Phase = 0; r.CooldownLeft = 1.2f; r.SinceTellEnd = 0.2f;
        Program.Check(AICombatScript.TimeToHit(r, P).Case == CombatHitCase.Striking && AICombatScript.TimeToHit(r, P).T == 0f, "T(e): a kind whose attack state ends before the hit window does — the hit is still to come although the game shows the cooldown");
        r.SinceTellEnd = 0.26f;
        Program.Check(AICombatScript.TimeToHit(r, P).Case == CombatHitCase.InRange, "T(e): … and after the window it is the cooldown case again");
        r = Foe(); r.Phase = 2; r.PhaseLeft = 0.3f; r.SinceTellEnd = -1f; r.HitDone = false;
        Program.Check(AICombatScript.TimeToHit(r, P).Case == CombatHitCase.Striking, "T(e) 타격 중, the wind-up's end not seen (first read inside the attack): the game's flag decides — not set = to come");
        r.HitDone = true;
        Program.Check(AICombatScript.TimeToHit(r, P).Case == CombatHitCase.StrikeDone, "T(e) … flag set = over (the weaker reading)");
        h = AICombatScript.TimeToHit(Foe(1.6f), P);
        Program.Check(h.Case == CombatHitCase.InRange && h.Ready && Near(h.T, 0.55f), "T(e) 준비됨(사거리 안, 쿨다운 0): the wind-up + the hit delay (0.55 s for the Caveling)");
        r = Foe(1.6f); r.CooldownLeft = 0.8f;
        h = AICombatScript.TimeToHit(r, P);
        Program.Check(h.Case == CombatHitCase.InRange && !h.Ready && Near(h.T, 1.35f), "T(e) 사거리 안, 쿨다운 중: cooldown left + wind-up + hit delay");
        r = Foe(3f); r.CooldownLeft = 0.8f;
        h = AICombatScript.TimeToHit(r, P);
        Program.Check(h.Case == CombatHitCase.CannotNow && float.IsPositiveInfinity(h.T) && Near(h.IfEntering, 1.35f), "T(e) 사거리 밖: cannot now (no danger); for a place inside its range max(cooldown, 0) + wind-up + hit delay");
        Program.Check(AICombatScript.TimeToHit(Foe(1.79f), P).Case == CombatHitCase.InRange && AICombatScript.TimeToHit(Foe(1.81f), P).Case == CombatHitCase.CannotNow,
            "T(e): in range = centre distance - my radius under its range (the game's test, as AIAttackTell.InRange)");
        r = Foe(1.2f); r.Blocked = true;
        Program.Check(AICombatScript.TimeToHit(r, P).Case == CombatHitCase.CannotNow, "T(e) 사이 막힘: cannot now, also inside its range");
        r = Foe(); r.CooldownLeft = -1f;
        Program.Check(AICombatScript.TimeToHit(r, P).Case == CombatHitCase.Unknown, "T(e) 쿨다운 모름: 모름");
        r = Foe(); r.Range = -1f;
        Program.Check(AICombatScript.TimeToHit(r, P).Case == CombatHitCase.Unknown, "T(e) 사거리 모름: 모름");
        r = Foe(); r.Phase = 1; r.PhaseLeft = 0.2f; r.HitMeAgo = 0.3f;
        h = AICombatScript.TimeToHit(r, P);
        Program.Check(h.JustHit && Near(h.T, 0.7f) && Near(h.Floor, 0.7f), "T(e) 방금 맞음: the larger of the case's value and 1 - s (the same attacker cannot hit again within 1 s)");
        r.HitMeAgo = 1.2f;
        Program.Check(!AICombatScript.TimeToHit(r, P).JustHit && Near(AICombatScript.TimeToHit(r, P).T, 0.4f), "T(e) 방금 맞음: over after 1 s");
        r = Foe(); r.Phase = 2; r.SinceTellEnd = 0.1f; r.HitMeAgo = 0.05f;
        Program.Check(Near(AICombatScript.TimeToHit(r, P).T, 0.95f), "T(e) 방금 맞음 in the attack: this attack cannot land on me again");
        r = Foe(); r.CooldownLeft = -1f; r.HitMeAgo = 0.3f;
        h = AICombatScript.TimeToHit(r, P);
        Program.Check(h.Case == CombatHitCase.Unknown && h.T < 0f && Near(h.Floor, 0.7f), "T(e) 모름 + 방금 맞음: still unknown; the floor 1 - s is given apart");
        r = Foe(3f); r.HitMeAgo = 0.2f;
        Program.Check(Near(AICombatScript.TimeToHit(r, P).IfEntering, 0.8f), "T(e) 사거리 밖 + 방금 맞음: entering its range is safe for the rest of the second");

        // ---- when its next wind-up can start, and where the number comes from (a swing's line names the source)
        r = Foe(); r.CooldownLeft = 0.7f;
        Program.Check(Near(AICombatScript.NextTellIn(r, out string src), 0.7f) && src == "timer", "next wind-up: the cooldown timer's rest (src=timer)");
        Program.Check(AICombatScript.NextTellIn(Foe(), out src) == 0f && src == "ready", "next wind-up: the timer is over (src=ready)");
        r = Foe(); r.Phase = 2; r.PhaseLeft = 0.15f;
        Program.Check(Near(AICombatScript.NextTellIn(r, out src), 1.15f) && src == "attack+data", "next wind-up while it attacks: the attack's rest + the data's lower cooldown — an estimate, and the source says so");
        r.CooldownMin = -1f;
        Program.Check(Near(AICombatScript.NextTellIn(r, out src), 0.15f) && src.StartsWith("attack(no cooldown"), "next wind-up while it attacks, no cooldown in the data: the attack's rest only, said");
        r = Foe(); r.Phase = 1; r.PhaseLeft = 0.2f;
        Program.Check(AICombatScript.NextTellIn(r, out src) == 0f && src == "windup", "next wind-up: one runs now");
        r = Foe(); r.CooldownLeft = -1f;
        Program.Check(AICombatScript.NextTellIn(r, out src) < 0f && src == "unknown", "next wind-up: not read = unknown");

        // ---- exit time and danger (design 2.3), k = 0 and k = 1
        var k0 = new CombatScriptParams { K = 0f }; var k1 = new CombatScriptParams { K = 1f };
        Program.Check(Near(AICombatScript.ExitSeconds(1.14f, 0.3f, k0), 0.05f + 0.2f) && Near(AICombatScript.ExitSeconds(1.14f, 0.3f, k1), 0.05f + 0.2f + 0.3f),
            "exit time = start delay 0.05 + tiles / 5.7 + k × the swing's rest");
        var tell = new CombatFoeRead { Phase = 1, PhaseLeft = 0.3f, SinceTellEnd = -1f, Anticipation = 0.35f, Range = 1.5f, Dist = 1.5f, HitMeAgo = -1f };
        var ht = AICombatScript.TimeToHit(tell, P);
        Program.Check(!AICombatScript.Danger(ht, true, AICombatScript.ExitSeconds(1.14f, 0.3f, k0), k0) && AICombatScript.Danger(ht, true, AICombatScript.ExitSeconds(1.14f, 0.3f, k1), k1),
            "danger: the same wind-up (hit in 0.5 s) is escaped with k = 0 and not with k = 1 while a swing has 0.3 s left");
        Program.Check(!AICombatScript.Danger(ht, false, 9f, k0), "danger: not inside the hit's zone is no danger");
        Program.Check(!AICombatScript.Danger(AICombatScript.TimeToHit(Foe(3f), P), true, 9f, k0), "danger: an enemy that cannot attack now is none");

        // ---- the zone (design 2.3): hit centre + hit radius + lunge + my radius + 0.2
        Program.Check(Near(AICombatScript.ZoneRadius(0.30f, 0.60f, 1.48f, 1.5f, 0.3f, P), 2.88f) && Near(AICombatScript.ZoneRadius(0.30f, 0.60f, 0f, 1.5f, 0f, P), 1.10f),
            "zone: the Caveling's 0.30 + 0.60 + lunge 1.48 + my radius 0.3 + 0.2 = 2.88 (the 1a lines' 0.90 had no lunge, a radius of 0 and no pad)");
        Program.Check(Near(AICombatScript.ZoneRadius(-1f, -1f, 1.48f, 1.5f, 0.3f, P), 2.3f), "zone: a shape that was not read = range + my radius + 0.5");
        Program.Check(Near(AICombatScript.BodyRadius(0f, P, out bool assumed), 0.3f) && assumed && Near(AICombatScript.BodyRadius(0.4f, P, out assumed), 0.4f) && !assumed,
            "zone: my radius is the game's value; when it gives 0 (it did in the 1a measure) 0.3 is assumed — and flagged as assumed");
        // 구현 검수 1b-2 A1: the lunge is the LARGER of the longest one seen and the guess (speed × 0.1) — a seen value alone made the zone shrink
        bool lg1 = Near(AICombatScript.Lunge(1.48f, 15f, P, out string lsrc), 1.5f) && lsrc.Contains("guess") && lsrc.Contains("seen1.48");
        bool lg2 = Near(AICombatScript.Lunge(1.8f, 15f, P, out lsrc), 1.8f) && lsrc == "seen";
        bool lg3 = Near(AICombatScript.Lunge(0f, 15f, P, out lsrc), 1.5f) && lsrc.Contains("guess") && !lsrc.Contains("seen");
        bool lg4 = AICombatScript.Lunge(0f, -1f, P, out lsrc) == 0f && lsrc == "none" && Near(AICombatScript.Lunge(0.4f, -1f, P, out lsrc), 0.4f) && lsrc == "seen";
        Program.Check(lg1 && lg2 && lg3 && lg4,
            "zone (검수 1b-2 A1): the lunge is the larger of the longest one seen of the kind and its lunge speed × 0.1 s (the line says which, and the seen value beside a guess); no speed: the seen one; neither: none");
        Program.Check(Near(AICombatScript.LungeTiles(1.48f, 15f, P), 1.5f) && Near(AICombatScript.LungeTiles(1.8f, 15f, P), 1.8f) && Near(AICombatScript.LungeTiles(0f, 15f, P), 1.5f) && AICombatScript.LungeTiles(0f, -1f, P) == 0f && AICombatScript.LungeTiles(-1f, -1f, P) == 0f, "zone: the same lunge as a number only (the per-frame read makes no text)");
        Program.Check(Near(AICombatScript.LungeTiles(0.25f, 15f, P), 1.5f) && AICombatScript.ZoneRadius(0.30f, 0.60f, AICombatScript.LungeTiles(0.25f, 15f, P), 1.5f, 0.3f, P) >= 2.9f - 1e-3f
            && AICombatScript.ZoneRadius(0.30f, 0.60f, AICombatScript.LungeTiles(0f, 15f, P), 1.5f, 0.3f, P) >= 2.9f - 1e-3f && AICombatScript.ZoneRadius(0.30f, 0.60f, AICombatScript.LungeTiles(0.48f, 15f, P), 1.5f, 0.3f, P) >= 2.9f - 1e-3f,
            "zone (검수 1b-2 A1): a lunge seen as 0.25 tiles (the attack's first frame) or 0.00~0.48 (an attack at one standing near) does not shrink the Caveling's zone under 2.90 (it was 1.65 that way)");
        Program.Check(Near(P.K, 0.6f) && CombatScriptParams.Default.StuckReleaseSeconds == 15f && P.ObserveSeconds == 0.2f && P.HeavyObserveSeconds == 1f && P.TailCutTiles == 6f && P.MaxRestarts == 3 && P.TargetHoldSeconds == 3f,
            "numbers: K 0.60 (measured 1b-1), the stuck door 15 s, one enemy that targets me, light keep 0.2 s, heavy observation at most 1 / s without an event, tail cut 6 tiles, three restarts, the held enemy kept 3 s after it last targeted me");

        // ---- the safety valve (design 2.7): mine = the threats that target me (read at the observation), others = the rest
        var melee = new CombatThreatInfo { Name = "Caveling", Known = true, Melee = true, Facts = GameFactsHit.Found, OtherAttacks = "" };
        Func<CombatThreatInfo[], int, bool, CombatSafety> S = (t, others, taking) => AICombatScript.Safety(t, others, taking, P, out _);
        var none = new CombatThreatInfo[0];
        Program.Check(S(new[] { melee }, 0, true) == CombatSafety.Ok && S(new[] { melee }, 0, false) == CombatSafety.Ok, "safety: one enemy that targets me and attacks by melee alone is taken");
        Program.Check(S(none, 0, true) == CombatSafety.NotYet, "safety: no threat enemy at all (a fight that began with a hit) — NOT YET: not taken, not released");
        Program.Check(S(none, 2, true) == CombatSafety.NotYet, "safety: threats that do not target me (after the host or a mate, or not turned to me yet) — not yet");
        Program.Check(S(none, 0, false) == CombatSafety.Ok && S(none, 1, false) == CombatSafety.Ok, "safety: while in charge, no enemy that targets me is fine (the fight's tail)");
        Program.Check(S(new[] { melee }, 3, true) == CombatSafety.Ok, "safety: enemies after the host or a mate are not counted — one that targets me beside them is taken (1a counted them together)");
        Program.Check(S(new[] { melee, melee }, 0, true) == CombatSafety.ManyThreats && S(new[] { melee, melee }, 0, false) == CombatSafety.ManyThreats, "safety: two enemies that target me are not this stage's (taking or in charge)");
        var noData = melee; noData.Facts = GameFactsHit.None; var manyData = melee; manyData.Facts = GameFactsHit.Ambiguous; var mortar = melee; mortar.OtherAttacks = "mortar,explode";
        Program.Check(S(new[] { noData }, 0, true) == CombatSafety.Unsupported && S(new[] { manyData }, 0, true) == CombatSafety.Unsupported, "safety: a kind the game facts do not know (none, or several source objects) is not taken — unknown = not taken");
        Program.Check(S(new[] { mortar }, 0, true) == CombatSafety.Unsupported, "safety: a kind whose record has another attack (mortar, explode, beam …) is not taken — the five components alone missed these");
        Program.Check(AICombatScript.OtherAttacks(new[] { "melee", "damageObject" }) == "" && AICombatScript.OtherAttacks(new[] { "melee", "mortar", "range", "mortar" }) == "mortar,range" && AICombatScript.OtherAttacks(null) == "",
            "safety: melee and damageObject (it does not hit players) are this stage's kinds; the Caveling's record [melee, damageObject] passes");
        var both = melee; both.Range = true; var jump = melee; jump.Melee = false; jump.Jump = true;
        var touch = melee; touch.Touch = true; var charge = melee; charge.Charge = true; var boss = melee; boss.Boss = true; var off = melee; off.MeleeDisabled = true; var nothing = melee; nothing.Melee = false;
        Program.Check(S(new[] { both }, 0, true) == CombatSafety.Unsupported && S(new[] { jump }, 0, true) == CombatSafety.Unsupported && S(new[] { touch }, 0, true) == CombatSafety.Unsupported
            && S(new[] { charge }, 0, true) == CombatSafety.Unsupported && S(new[] { boss }, 0, true) == CombatSafety.Unsupported && S(new[] { nothing }, 0, true) == CombatSafety.Unsupported,
            "safety: the components still count — a ranged, jump, charge or touch attack, a boss, or no attack at all is not taken");
        Program.Check(S(new[] { off }, 0, true) == CombatSafety.Unsupported, "safety: an enemy whose own melee attack is switched off is not taken (read per enemy, not once per kind)");
        var unread = melee; unread.Known = false;
        Program.Check(S(new[] { unread }, 0, true) == CombatSafety.UnknownKind, "safety: a kind whose components could not be read is not taken");
        AICombatScript.Safety(new[] { both }, 0, true, P, out string swhy);
        Program.Check(swhy.Contains("Caveling") && swhy.Contains("원거리"), "safety: the reason names the enemy and the attack kind");
        AICombatScript.Safety(none, 2, true, P, out swhy);
        Program.Check(swhy.Contains("나를 노리는 위협 0") && swhy.Contains("2"), "safety: 'not yet' says how many threats there are that do not target me");

        // ---- the release doors
        var st = new CombatScriptState(7); st.BeginFight(1, 0f); st.TakeOver(10f);
        st.Progress(5, 100, false, 10f);
        for (float t = 10f; t < 24.95f; t += 0.5f) st.Progress(5, 100, false, t);
        Program.Check(!st.Stuck(24.9f, P) && st.Stuck(25f, P), "door: the target's health unchanged and no hit for 15 s → stuck");
        st.Progress(5, 80, false, 26f);
        Program.Check(!st.Stuck(40.9f, P) && st.Stuck(41f, P), "door: a change of the target's health starts the 15 s over");
        st.Progress(5, 80, true, 41f);
        Program.Check(!st.Stuck(55.9f, P) && st.Stuck(56f, P), "door: a hit on me starts the 15 s over (being hit is not 'nothing happens')");
        st.Progress(9, 80, false, 56f);
        Program.Check(!st.Stuck(70.9f, P) && st.Stuck(71f, P), "door: another target starts the 15 s over");
        Program.Check(!st.Stuck(100f, P, 60f) && st.Stuck(116f, P, 60f), "door: a measuring run may set its own seconds (door=60)");
        var idle = new CombatScriptState(7); idle.BeginFight(1, 0f);
        Program.Check(!idle.Stuck(999f, P), "door: a script that did not take the fight has no door");
        var nt = new CombatScriptState(7);
        Program.Check(!nt.NoThreatHurt(true, true, 0f, P) && !nt.NoThreatHurt(true, true, 1.9f, P) && nt.NoThreatHurt(true, true, 2f, P), "door: no threat enemy but hurt for 2 s → release");
        nt = new CombatScriptState(7);
        nt.NoThreatHurt(true, true, 0f, P); nt.NoThreatHurt(false, true, 1f, P);
        Program.Check(!nt.NoThreatHurt(true, true, 2.5f, P) && !nt.NoThreatHurt(true, false, 5f, P), "door: a threat in between, or no hurt, starts it over");
        st = new CombatScriptState(7); st.BeginFight(1, 0f); st.TakeOver(0f);
        var fx = st.ApplyEnd(CombatEndCause.Exception, P, 1f);
        Program.Check(fx.CountedException && !fx.HandBack && !st.Released && st.InCharge && st.Exceptions == 1, "door: the first exception of a fight — the hook starts the skill again");
        fx = st.ApplyEnd(CombatEndCause.Exception, P, 2f);
        Program.Check(fx.HandBack && st.Released && !st.InCharge && st.ReleaseWhy.Contains("2"), "door: the second exception of the same fight → release");
        st.Release("다른 까닭", 3f);
        Program.Check(st.ReleaseWhy.Contains("2") && st.ReleasedAt == 2f, "release: the first reason stays");

        // ---- why the skill ended (Cleanup is called for all of these)
        Program.Check(AICombatScript.EndCause(true, false, false, false, CombatSelfEnd.ModeEnded) == CombatEndCause.ModeEnded
            && AICombatScript.EndCause(true, false, false, false, CombatSelfEnd.Released) == CombatEndCause.Released
            && AICombatScript.EndCause(true, false, false, false, CombatSelfEnd.SwitchOff) == CombatEndCause.SwitchOff, "end: done by itself — the fight ended / released / the switch went off");
        Program.Check(AICombatScript.EndCause(false, false, false, true, CombatSelfEnd.None) == CombatEndCause.HookRestart
            && AICombatScript.EndCause(false, true, false, true, CombatSelfEnd.None) == CombatEndCause.HookRestart
            && AICombatScript.EndCause(true, false, false, true, CombatSelfEnd.ModeEnded) == CombatEndCause.HookRestart, "end: the hook's own restart, whatever status a cut tail put back");
        Program.Check(AICombatScript.EndCause(false, false, false, false, CombatSelfEnd.None) == CombatEndCause.OutsideStop, "end: cancelled from outside (a stop, another skill)");
        Program.Check(AICombatScript.EndCause(false, true, true, false, CombatSelfEnd.None) == CombatEndCause.Down && AICombatScript.EndCause(false, true, false, false, CombatSelfEnd.None) == CombatEndCause.Exception,
            "end: failed — down (health 0) or an exception");
        foreach (var cause in new[] { CombatEndCause.HookRestart, CombatEndCause.OutsideStop })
        {
            var s2 = new CombatScriptState(7); s2.BeginFight(1, 0f); s2.TakeOver(0f);
            var f2 = s2.ApplyEnd(cause, P, 1f);
            Program.Check(!f2.HandBack && !f2.CountedException && s2.InCharge && !s2.Released, $"end {cause}: nothing is cleaned and the script stays in charge (the hook starts the next skill)");
        }
        foreach (var cause in new[] { CombatEndCause.ModeEnded, CombatEndCause.SwitchOff })
        {
            var s2 = new CombatScriptState(7); s2.BeginFight(1, 0f); s2.TakeOver(0f);
            var f2 = s2.ApplyEnd(cause, P, 1f);
            Program.Check(f2.HandBack && !s2.InCharge && !s2.Released, $"end {cause}: handed back, no longer in charge");
        }
        {
            var s2 = new CombatScriptState(7); s2.BeginFight(1, 0f); s2.TakeOver(0f); s2.ObserveOwed = false;
            var f2 = s2.ApplyEnd(CombatEndCause.Down, P, 1f);
            Program.Check(!f2.HandBack && !s2.InCharge && !s2.Released && s2.ObserveOwed, "end Down: not in charge any more and an observation is owed (after standing up the hook observes before it takes anything); no hand-back cleaning (the brain's own down handling)");
            s2.TakeOver(5f); s2.Release("x", 6f);
            Program.Check(s2.ApplyEnd(CombatEndCause.Released, P, 6f).HandBack && s2.Released, "end Released: handed back; the fight stays released");
        }

        // ---- the measure plan (combatmeasure.on's first line)
        var pl = CombatMeasurePlan.Parse("");
        Program.Check(pl.Mode == CombatMeasurePlan.Stand && pl.Arg < 0f && pl.Door < 0f && pl.Note == "", "plan: an empty file is 'stand'");
        pl = CombatMeasurePlan.Parse("back 0.1 door=60\r\nsecond line ignored");
        Program.Check(pl.Mode == CombatMeasurePlan.Back && Near(pl.Arg, 0.1f) && Near(pl.Door, 60f) && pl.Text == "back 0.1 door=60", "plan: 'back 0.1 door=60' (the first line only)");
        Program.Check(CombatMeasurePlan.Parse("SWING").Mode == CombatMeasurePlan.Swing && CombatMeasurePlan.Parse(" once ").Mode == CombatMeasurePlan.Once && CombatMeasurePlan.Parse("eat").Mode == CombatMeasurePlan.Eat, "plan: swing / once / eat");
        pl = CombatMeasurePlan.Parse("side 0.05 door=60");
        Program.Check(pl.Mode == CombatMeasurePlan.Side && Near(pl.Arg, 0.05f) && Near(pl.Door, 60f) && CombatMeasurePlan.Parse("side").Arg < 0f, "plan (1b-1): 'side [seconds]' — walk sideways from that long before the wind-up's end");
        pl = CombatMeasurePlan.Parse("dodge");
        Program.Check(pl.Mode == CombatMeasurePlan.Stand && pl.Note.Contains("dodge"), "plan: an unknown word is 'stand' with a note (no fighting behaviour hides behind a word)");
        AICombatScript.Turn(1f, 0f, 3, out float tx, out float ty); AICombatScript.Turn(1f, 0f, 1, out float ux, out float uy); AICombatScript.Turn(0f, 2f, 5, out float vx, out float vy);
        Program.Check(Near(tx, 0f) && Near(ty, 1f) && Near(ux, 0.7071f) && Near(uy, 0.7071f) && Near(vx, 0f) && Near(vy, 2f) && AICombatScript.AltTurnsDeg.SequenceEqual(new[] { 0f, 45f, -45f, 90f, -90f }), "walk: the alternates of a walk that does not move are ±45° then ±90° (review 2, 2.1-4)");

        RunGround();
        RunMeasure();
        RunDuel();
    }

    // ---- the walk map (design 2.2): a room x -3..3, y -3..3 with a rock at (2,0), a shut door at (0,3), walls around
    static void RunGround()
    {
        Func<int, int, byte> room = (x, y) =>
        {
            if (Math.Abs(x) > 3 || Math.Abs(y) > 3) return CombatGround.Tile;
            if (x == 2 && y == 0) return CombatGround.Object;
            if (x == 0 && y == 3) return CombatGround.Door;
            return CombatGround.Open;
        };
        var g = new CombatGround(7);
        Program.Check(!g.Built && g.Stale(0f, 0f, 0f, 0.25f) && g.Cell(0, 0) == CombatGround.Outside && g.FreeRun(0, 0, 1, 0, 5) == 0f, "ground: nothing read yet — stale, every cell outside");
        int reads = 0;
        g.Build(0.2f, -0.3f, 10f, (x, y) => { reads++; return room(x, y); });
        Program.Check(g.Built && reads == 225 && g.Cx == 0 && g.Cy == 0 && g.OpenCount == 47, "ground: one read of the 15 × 15 cells around my tile (47 open of the 7 × 7 room: a rock and a shut door are not)");
        Program.Check(!g.Stale(0.4f, 0.4f, 10.2f, 0.25f) && g.Stale(0.4f, 0.4f, 10.25f, 0.25f) && g.Stale(0.6f, 0f, 10.1f, 0.25f), "ground: read again after 0.25 s or when my tile changes — not every frame");
        Program.Check(g.IsOpen(1, 0) && g.Cell(2, 0) == CombatGround.Object && g.Cell(0, 3) == CombatGround.Door && g.Cell(4, 0) == CombatGround.Tile && g.Cell(8, 0) == CombatGround.Outside, "ground: open / object / door / tile / outside the map");
        Program.Check(g.StepOk(0f, 0f, 1f, 0f, 0.7f, out _, out _, out _), "step: the cell 0.7 ahead is open");
        Program.Check(!g.StepOk(1f, 0f, 1f, 0f, 0.7f, out int bx, out int by, out byte why) && bx == 2 && by == 0 && why == CombatGround.Object && CombatGround.WhyWord(why) == "object",
            "step: refused by the rock — the refusing cell and why are given (what the 1a walk could not say)");
        Program.Check(!g.StepOk(0f, 2f, 0f, 1f, 0.7f, out bx, out by, out why) && bx == 0 && by == 3 && why == CombatGround.Door, "step: refused by a shut door");
        Program.Check(!g.StepOk(3f, 1f, 1f, 0f, 0.7f, out bx, out by, out why) && bx == 4 && by == 1 && why == CombatGround.Tile, "step: refused by a tile that cannot be walked (a wall)");
        Program.Check(g.StepOk(1.6f, 0.1f, -1f, 0f, 0.3f, out _, out _, out _) && g.StepOk(2.2f, 0f, 1f, 0f, 0.2f, out _, out _, out _), "step: a step that stays on my own tile is always fine (also on a cell that is not open — as AIEdge.DirectStepOk)");
        Program.Check(!g.StepOk(0f, 0f, 0f, 0f, 0.7f, out _, out _, out _), "step: no direction is no step");
        Program.Check(Near(g.FreeRun(0f, 0f, -1f, 0f, 7f), 3.25f) && Near(g.FreeRun(0f, 0f, 1f, 0f, 7f), 1.25f) && Near(g.FreeRun(0f, 0f, 0f, -1f, 2f), 2f),
            "free run: how far a straight walk stays on open cells (to the wall 3.25, to the rock 1.25, capped at the asked length)");
        string runs = g.RunsText(0f, 0f, 7f);
        Program.Check(runs.StartsWith("E 1.3") && runs.Contains("W 3.3") && runs.Contains("N 2.5") && runs.Contains("S 3.3"), "free run: the eight directions as one text for the log (is the place open enough to measure in): " + runs);
        // a read that throws: the last good map stays whole, and it is not read again on every frame
        var gf = new CombatGround(7); gf.Build(0f, 0f, 1f, room);
        bool threw = false; int nCalls = 0;
        try { gf.Build(5f, 0f, 2f, (x, y) => { if (++nCalls > 40) throw new InvalidOperationException("x"); return CombatGround.Tile; }); } catch (InvalidOperationException) { threw = true; gf.Failed(2f); }
        Program.Check(threw && gf.Cx == 0 && gf.OpenCount == 47 && gf.IsOpen(1, 0) && gf.Fails == 1 && gf.LastFailed, "ground (검수 B5): a read that throws leaves the last good map whole (no half-filled map)");
        Program.Check(!gf.ReadDue(5f, 0f, 2.1f, 0.25f) && gf.ReadDue(5f, 0f, 2.25f, 0.25f), "ground: after a failed read the next try waits for the period — not every frame, though my tile differs from the map's");
        gf.Build(5f, 0f, 2.3f, room);
        Program.Check(!gf.LastFailed && gf.Cx == 5 && gf.ReadDue(6f, 0f, 2.31f, 0.25f) && !gf.ReadDue(5.2f, 0f, 2.4f, 0.25f), "ground: a good read ends that; a new tile is read at once again");
        Program.Check(CombatGround.TileOf(0.4f) == 0 && CombatGround.TileOf(0.6f) == 1 && CombatGround.TileOf(-0.6f) == -1 && CombatGround.TileOf(-32.2f) == -32, "ground: a position's tile is its rounded coordinates (AIBody.TileOf)");
    }

    // ---- the measure on made-up frames: 60 frames a second, the server's clock in 20 ticks a second
    sealed class Sim
    {
        public readonly CombatMeasure M = new CombatMeasure();
        public double T; public int Hp = 100; public float MeX, MeY, FoeX = 1.6f, FoeY;
        public float Anticipation = 0.35f, AttackLen = 0.6f, Zone = 2.3f;
        public List<string> All = new List<string>();
        // 구현 검수 A1: > 0 = the read is made against a clock this far ahead of the game's timer clock (what reading
        // World.Time outside the simulation group does): my time is the game's + this, a timer's rest is this much shorter
        public double ReadClockAhead; public bool State0;
        public long RecTick = -1;   // the game's damage record of this enemy on me (its latest tick)
#pragma warning disable CS0649
        public string ZoneOf;
#pragma warning restore CS0649
        // one frame; the phase and what is left of it are what the game's timers would say at this server time
        public void Frame(int phase, float left, bool hitDone = false, bool foe = true)
        {
            var foes = new List<CombatFoeSample>();
            if (ReadClockAhead > 0 && left >= 0f) left = (float)Math.Max(0.0, left - ReadClockAhead);
            if (foe) foes.Add(new CombatFoeSample { Id = 42, Name = "Caveling", Phase = phase, PhaseLeft = left, Anticipation = Anticipation, AttackLen = AttackLen, HitDone = hitDone, State0 = State0 && phase == 1, X = FoeX, Y = FoeY, Zone = Zone, ZoneOf = ZoneOf, RecTick = RecTick });
            M.Frame(new CombatMeSample { T = Math.Floor(T * 20.0 + 1e-6) / 20.0 + ReadClockAhead, Tick = (long)Math.Floor(T * 20.0 + 1e-6), TickRate = 20f, Hp = Hp, HpIsHit = true, X = MeX, Y = MeY }, foes);
            All.AddRange(M.Lines); M.Lines.Clear();
            T += 1.0 / 60.0;
        }
        // an attack whose wind-up starts at tell0 (server seconds): frames from `from` until 0.4 s after its end
        public void Attack(double tell0, double from, Action<double> each = null, float realTell = -1f)
        {
            float tellLen = realTell > 0f ? realTell : Anticipation;
            double strike0 = tell0 + tellLen, end = strike0 + AttackLen;
            for (T = from; T < end + 0.4; )
            {
                double st = Math.Floor(T * 20.0 + 1e-6) / 20.0;
                each?.Invoke(st);
                if (st < tell0) Frame(0, -1f);
                else if (st < tell0 + Anticipation && st < strike0) Frame(1, (float)(tell0 + Anticipation - st));
                else if (st < strike0) Frame(1, 0f);   // the timer ran out but the state has not moved on (a longer real wind-up)
                else if (st < end) Frame(2, (float)(end - st), st >= strike0 + 0.2);
                else Frame(0, -1f);
            }
        }
        public string Line(string head) => All.FirstOrDefault(l => l.StartsWith(head + " "));
        public int Count(string head) => All.Count(l => l.StartsWith(head + " "));
    }
    static string Val(string line, string key)
    {
        if (line == null) return null;
        foreach (var w in line.Split(' ')) if (w.StartsWith(key + "=", StringComparison.Ordinal)) return w.Substring(key.Length + 1);
        return null;
    }
    static float Num(string line, string key) { string v = Val(line, key); if (v == null) return float.NaN; v = v.TrimEnd('s').TrimStart('@', '+'); return float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) ? f : float.NaN; }

    static void RunMeasure()
    {
        // stand and be hit 0.2 s (4 ticks) after the wind-up's end — what the game showed
        var s = new Sim { ZoneOf = "0.30+0.60+lunge1.48(measured)+body0.30(assumed,read0)+0.20" };
        s.Attack(1.0, 0.5, st => { if (st >= 1.35 + 0.2 - 1e-9 && s.Hp == 100) s.Hp = 82; });
        string tell = s.Line("tell"), tend = s.Line("tellend"), hit = s.Line("hit"), aend = s.Line("attackend");
        Program.Check(tell != null && Near(Num(tell, "predEnd"), 1.35f, 1e-3f) && Near(Num(tell, "seenLate"), 0f, 1e-3f) && Near(Num(tell, "dist"), 1.6f, 1e-2f),
            "measure tell: the predicted end is made in the frame the wind-up is first seen (the timer's rest then)");
        Program.Check(Val(tell, "zoneOf") == "0.30+0.60+lunge1.48(measured)+body0.30(assumed,read0)+0.20", "measure tell (1b-1): the line says what the zone is made of — the lunge and my radius with where each comes from");
        Program.Check(tend != null && Near(Num(tend, "actual"), 1.35f, 1e-3f) && Near(Num(tend, "err"), 0f, 1e-3f) && Val(tend, "by") == "timer",
            "measure tellend: the transition's own time from the attack timer, against the prediction (0 here)");
        Program.Check(hit != null && Near(Num(hit, "after"), 0.2f, 1e-3f) && Near(Num(hit, "ticks"), 4f, 1e-2f) && Val(hit, "hitNo") == "1" && Val(hit, "hp") == "100->82" && Val(hit, "e") == "42" && Val(hit, "tellEndTick") == "27" && Val(hit, "tick") == "31",
            "measure hit: my health drop is put on the attack — seconds and server ticks after the wind-up's end, with both ticks");
        Program.Check(aend != null && Val(aend, "hits") == "1" && Val(aend, "hpHits") == "1" && Val(aend, "recHits") == "0" && Num(aend, "len") >= 0.6f - 1e-3f && Num(aend, "len") <= 0.65f + 1e-3f && Near(Num(aend, "firstHit"), 0.2f, 1e-3f) && Val(aend, "exit") == "-s" && Val(aend, "move") == "-s",
            "measure attackend: hits in the attack, its length (seen at the first frame out of the attack: up to a tick late); no move and no exit while standing");
        Program.Check(Near(Num(aend, "distAtHit"), 1.6f, 1e-2f) && Near(Num(aend, "distAtTellEnd"), 1.6f, 1e-2f), "measure attackend (1b-1): my distance at the wind-up's end and 0.2 s after it (where the hit is seen)");
        Program.Check(s.Count("tell") == 1 && s.Count("tellend") == 1 && s.Count("hit") == 1 && s.Count("attackend") == 1 && s.M.LastHitFoe == -1, "measure: one line of each per attack");
        string sum = s.M.Summary();
        Program.Check(sum.Contains("tells=1 attacks=1 (hit0=0 hit1=1 hit2+=0)") && sum.Contains("hitAfterTellEnd_ticks=4.0/4.0/4.0") && sum.Contains("predErr_s=0.000/0.000/0.000"), "measure summary: counts and p50/p90/max");

        // ---- 1b-1: the game's own damage record. My health does not drop (a test's no-death put it back, or a refill came in
        // the same tick), but the record names the enemy: the attack counts as a hit, and the record's tick is set against
        // the wind-up's end tick — 1 tick here: the hit itself was early, only the health showed it late (or not at all).
        var rec = new Sim();
        rec.Attack(1.0, 0.5, st => { if (st >= 1.35 + 0.05 - 1e-9) rec.RecTick = 28; });
        string hr = rec.Line("hitrec"); aend = rec.Line("attackend");
        Program.Check(hr != null && Val(hr, "recTick") == "28" && Val(hr, "tellEndTick") == "27" && Val(hr, "afterTellEnd_ticks") == "1" && Val(hr, "e") == "42" && rec.Count("hit") == 0,
            "measure hitrec: the damage record moved on with no health drop — its tick against the wind-up's end tick (is the hit late, or only the health?)");
        Program.Check(Val(aend, "hits") == "1" && Val(aend, "hpHits") == "0" && Val(aend, "recHits") == "1" && rec.M.AttacksHit1 == 1 && rec.M.AttacksHit0 == 0 && rec.M.Summary().Contains("hitRecAfterTellEnd_ticks=1.0/1.0/1.0 n=1"),
            "measure: a hit the health did not show still counts (the 1a no-death runs lost these)");
        var both = new Sim();
        both.Attack(1.0, 0.5, st => { if (st >= 1.35 + 0.2 - 1e-9) { both.RecTick = 31; if (both.Hp == 100) both.Hp = 80; } });
        Program.Check(both.Count("hit") == 1 && both.Count("hitrec") == 1 && Val(both.Line("hitrec"), "afterTellEnd_ticks") == "4" && Val(both.Line("attackend"), "hits") == "1" && both.M.AttacksHit1 == 1,
            "measure: the health drop and the record of the same hit are one hit (hits = the larger of the two counts)");
        var old = new Sim { RecTick = 5 };
        old.Attack(1.0, 0.5);
        Program.Check(old.Count("hitrec") == 0 && Val(old.Line("attackend"), "hits") == "0", "measure: a record that was already there when the enemy was first read is no new hit");

        // the wind-up first seen late (the enemy came into the sense's range mid wind-up): the prediction is still the timer's
        s = new Sim();
        s.Attack(1.0, 1.2);
        Program.Check(Near(Num(s.Line("tell"), "seenLate"), 0.2f, 1e-3f) && Near(Num(s.Line("tellend"), "err"), 0f, 1e-3f) && Val(s.Line("attackend"), "hits") == "0",
            "measure: a wind-up first seen 0.2 s late — seenLate says so, the prediction holds; an attack that did not hit me has hits=0");

        // the real transition comes later than the timer said (what the measuring is for): the error shows
        s = new Sim();
        s.Attack(1.0, 0.5, null, 0.45f);
        Program.Check(Near(Num(s.Line("tellend"), "err"), 0.1f, 1e-3f) && s.M.PredErr.Count == 1 && Near(s.M.PredErr[0], 0.1f, 1e-3f), "measure: a transition 0.1 s after the predicted end is an error of +0.100 s");

        // two hits in one attack (the 1 s rule would not hold), and a hit nobody's attack explains
        s = new Sim();
        s.Attack(1.0, 0.5, st => { if (st >= 1.4 - 1e-9 && s.Hp == 100) s.Hp = 80; if (st >= 1.6 - 1e-9 && s.Hp == 80) s.Hp = 60; });
        Program.Check(s.Count("hit") == 2 && Val(s.All.Last(l => l.StartsWith("hit ")), "hitNo") == "2" && Val(s.Line("attackend"), "hits") == "2" && s.M.AttacksHit2 == 1,
            "measure: a second drop in the same attack is hitNo=2 (the one-hit-per-second rule is checked by the hits= of each attack)");
        s = new Sim();
        s.T = 0; s.Frame(0, -1f); s.Hp = 90; s.Frame(0, -1f);
        Program.Check(s.Line("hit") != null && s.Line("hit").Contains("src=none") && s.M.HitsUnplaced == 1, "measure: a drop with no attack's wind-up ended in the last 1.5 s is 'src=none'");
        s = new Sim();
        s.T = 0; s.Frame(0, -1f); s.Hp = 90;
        s.M.Frame(new CombatMeSample { T = 0.05, Tick = 1, TickRate = 20f, Hp = 90, HpIsHit = false, X = 0, Y = 0 }, new List<CombatFoeSample>());
        Program.Check(s.M.Lines.Count == 0 && s.M.HitsUnplaced == 0, "measure: a lower health that is no hit (the max came down) is not a hit line");

        // walking back on the wind-up: when I started to move, when I was out of the zone; the enemy's lunge
        s = new Sim { Zone = 2.3f };
        s.Attack(1.0, 0.5, st =>
        {
            if (st >= 1.0 + 0.15 - 1e-9) s.MeX = (float)(-(st - 1.15) * 5.7);                 // away from the enemy at x = 1.6
            if (st >= 1.35 - 1e-9) s.FoeX = Math.Max(0.8f, 1.6f - (float)((st - 1.35) * 8.0));   // it lunges 0.8 tiles
        });
        aend = s.Line("attackend");
        Program.Check(Near(Num(aend, "move"), 0.2f, 0.051f) && !float.IsNaN(Num(aend, "exit")) && Num(aend, "exit") > Num(aend, "move") && Near(Num(aend, "lunge"), 0.8f, 0.05f) && Val(aend, "hits") == "0",
            "measure attackend: the seconds from the wind-up first seen to my first move and to leaving its zone, and how far it lunged");
        Program.Check(Num(aend, "distAtHit") > Num(aend, "distAtTellEnd") + 0.2f, "measure attackend: walking away, my distance where the hit would be seen is larger than at the wind-up's end");
        Program.Check(s.M.Exits.Count == 1 && s.M.MoveDelays.Count == 1 && s.M.Lunges.Count == 1, "measure summary: exit, move delay and lunge samples are kept");

        // the enemy disappears mid attack: the attack is closed with a note
        s = new Sim();
        for (s.T = 0.9; s.T < 1.2; ) { double stt = Math.Floor(s.T * 20.0 + 1e-6) / 20.0; if (stt < 1.0) s.Frame(0, -1f); else s.Frame(1, (float)(1.35 - stt)); }
        s.Frame(0, -1f, false, false);
        Program.Check(s.Line("attackend") != null && s.Line("attackend").Contains("note=적이_사라짐"), "measure: an enemy gone mid attack closes it with a note");

        // ---- 구현 검수 A1: the clock. The same attack and the same hit read against a clock 0.1 s ahead of the game's timer
        // clock: the hit's delay comes out 0.1 s (2 ticks) too long and the wind-up seems seen 0.1 s late.
        var ahead = new Sim { ReadClockAhead = 0.1 };
        ahead.Attack(1.0, 0.5, st => { if (st >= 1.35 + 0.05 - 1e-9 && ahead.Hp == 100) ahead.Hp = 82; });
        Program.Check(Near(Num(ahead.Line("hit"), "ticks"), 3f, 1e-2f) && Near(Num(ahead.Line("hit"), "after"), 0.15f, 1e-3f) && Near(Num(ahead.Line("tell"), "seenLate"), 0.1f, 1e-3f),
            "clock: read against a clock 0.1 s ahead of the timers, a hit one tick after the wind-up's end reads as 3 ticks and the wind-up as seen 0.1 s late (why the measure uses the game's timer clock)");
        var far = new Sim { ReadClockAhead = 0.4 };
        far.Attack(1.0, 0.5);
        Program.Check(Near(Num(far.Line("tell"), "left"), 0f, 1e-3f) && Num(far.Line("tellend"), "err") < -0.01f,
            "clock: an offset larger than the wind-up cuts its rest to 0 — the prediction is then the frame time, not the timer (the error no longer says anything about the game)");
        var clk = new CombatClock();
        double tsel = clk.Pick(100.00, 100.35, 2000, 0.05);
        Program.Check(clk.Game && tsel == 100.00 && Near((float)clk.Offset, 0.35f, 1e-4f) && clk.Text().Contains("clock=game") && clk.Text().Contains("clockOffset=0.350s"),
            "clock: with ElapsedNetworkTime read, the measure's time is that value (not the frame clock); the offset between the two is kept for the log");
        clk.Pick(100.05, 100.52, 2001, 0.05); clk.Pick(100.10, 100.50, 2002, 0.05);
        Program.Check(Near((float)clk.OffsetMin, 0.35f, 1e-4f) && Near((float)clk.OffsetMax, 0.47f, 1e-4f) && clk.TickDriftMax < 1e-9 && clk.Fallbacks == 0,
            "clock: the offset's range is kept; ElapsedNetworkTime that advances one step per tick has no drift against tick / rate");
        clk.Pick(100.30, 100.60, 2003, 0.05);
        Program.Check(Near((float)clk.TickDriftMax, 0.15f, 1e-4f), "clock: a jump of ElapsedNetworkTime against the tick count shows as tickClockDrift (then tick / rate would not be the timer clock)");
        var fb = new CombatClock();
        Program.Check(fb.Pick(double.NaN, 55.5, 10, 0.05) == 55.5 && !fb.Game && fb.Fallbacks == 1 && fb.Text().Contains("clock=FRAME"), "clock: when ElapsedNetworkTime cannot be read the frame clock is used and the log says so");

        // inner state 0 (the timer has not started): marked on the lines and kept out of the prediction error
        var s0 = new Sim { State0 = true };
        s0.Attack(1.0, 0.5, null, 0.40f);
        Program.Check(Val(s0.Line("tell"), "state0") == "1" && Val(s0.Line("tellend"), "state0") == "1" && Near(Num(s0.Line("tellend"), "err"), 0.05f, 1e-3f) && s0.M.PredErr.Count == 0 && s0.M.State0Tells == 1 && s0.M.Summary().Contains("state0Tells=1"),
            "state0: a wind-up first seen before its timer started is marked (the prediction can be a tick early) and not counted in predErr");

        // ---- 1b-2: a small health drop (the measure saw stray -1 ~ -2, four of them put on the attack before) is the enemy's
        // hit only with a damage record of it
        var sm = new Sim { Hp = 166 };
        sm.Attack(1.0, 0.5, st => { if (st >= 1.35 + 0.2 - 1e-9 && sm.Hp == 166) sm.Hp = 164; });
        Program.Check(sm.Count("hit") == 1 && sm.Line("hit").Contains("src=small") && Val(sm.Line("attackend"), "hits") == "0" && sm.M.HitsCounted == 0 && sm.M.SmallDrops == 1 && sm.M.AttacksHit0 == 1,
            "hit counting: a drop of 2 right after an attack with no damage record is not that attack's hit (src=small)");
        var sr = new Sim { Hp = 166 };
        sr.Attack(1.0, 0.5, st => { if (st >= 1.35 + 0.2 - 1e-9) { sr.RecTick = 31; if (sr.Hp == 166) sr.Hp = 164; } });
        Program.Check(Val(sr.Line("attackend"), "hits") == "1" && sr.M.HitsCounted == 1 && sr.M.SmallDrops == 0, "hit counting: the same small drop WITH the game's damage record of that enemy is its hit");
        Program.Check(both.M.HitsCounted == 1 && rec.M.HitsCounted == 1 && s.M.HitsCounted >= 0, "hit counting: a health drop and the record of the same hit count once; a record alone counts");

        // ---- 구현 검수 A2: the summary is of one stretch (a fight); the attack being followed and its number stay
        var two = new Sim();
        two.Attack(1.0, 0.5, st => { if (st >= 1.4 - 1e-9 && two.Hp == 100) two.Hp = 82; });
        Program.Check(two.M.Attacks == 1 && two.M.HitAfter.Count == 1 && two.M.AttackNo(42) == 1 && two.M.AttackNo(7) == 0, "summary: one attack, one hit; the attack number of an enemy");
        two.M.ResetSamples();
        Program.Check(two.M.Summary().Contains("tells=0 attacks=0 (hit0=0 hit1=0 hit2+=0)") && two.M.HitAfter.Count == 0 && two.M.PredErr.Count == 0 && two.M.Lunges.Count == 0 && two.M.MoveDelays.Count == 0 && two.M.RecTicks.Count == 0,
            "summary: a new fight starts from nothing (the last fight's samples do not mix in)");
        two.Attack(3.0, 2.6);
        Program.Check(two.M.Attacks == 1 && two.M.AttacksHit0 == 1 && two.M.AttacksHit1 == 0 && two.M.HitAfter.Count == 0 && two.M.AttackNo(42) == 2 && Val(two.All.Last(l => l.StartsWith("attackend ")), "n") == "2",
            "summary: the next fight's summary has only its own attack; the attack numbers (n=) go on, so lines can be matched across the log");

        // the walk while swinging
        var w = new CombatWalkRatio();
        string wk = w.Segment(false, 5.7f * 0.7f, 0.7f, false, false, 0, 0f, 0.4f);
        string wl = w.Segment(true, 2.85f * 0.7f, 0.7f, false, false, 2, 0.35f, 0.4f);
        Program.Check(w.WalkSegs == 1 && wk.Contains("counted=1") && Near(w.WalkSpeed, 5.7f, 1e-3f), "walk ratio (1b-1): a walk-only segment of the 0.7 s window that was not blocked IS counted (the 1a run lost every one of them to blocked=1)");
        Program.Check(Near(w.Ratio, 0.5f) && Near(w.K, 0.5f) && wl.StartsWith("walk seg=swing") && wl.Contains("ratio=0.50") && wl.Contains("k=0.50"), "walk ratio: swinging speed / walking speed; k = 1 - ratio (the loss averaged over the held primary)");
        Program.Check(Near(w.Duty, 0.5f) && Near(w.KDuty, 1f) && wl.Contains("duty=0.50") && wl.Contains("kDuty=1.00") && wl.Contains("swingSeconds=0.35"),
            "walk ratio (A4): a swing running half of the window — the loss while a swing runs (kDuty = k / duty) is 1.0 though the averaged k is 0.5");
        w.Segment(true, 0.2f, 0.7f, true, false, 2, 0.5f, 0.4f); w.Segment(true, 5f, 0.7f, false, false, 0, 0f, 0.4f); w.Segment(false, 1f, 0.3f, false, false, 0, 0f, 0.4f);
        Program.Check(Near(w.Ratio, 0.5f) && w.Dropped == 3, "walk ratio: a segment in which I was hit, a 'swing' segment without a swing and one under 0.5 s are not counted");
        string bl = w.Segment(false, 1f, 0.7f, false, true, 0, 0f, 0.4f); w.Segment(true, 0.5f, 0.7f, false, true, 2, 0.5f, 0.4f);
        Program.Check(Near(w.Ratio, 0.5f) && w.Dropped == 5 && bl.Contains("blocked=1") && bl.Contains("counted=0"), "walk ratio (A4): a segment whose walk was blocked, turned aside, or held back near the enemy is not counted, walking or swinging");
        Program.Check(float.IsNaN(new CombatWalkRatio().K) && float.IsNaN(new CombatWalkRatio().KDuty), "walk ratio: no value before both kinds of segment were walked");
        // the 1a run's own numbers through the same sums: walking 5.85 and swinging 3.3 tiles/s, the swing running all the time
        var d1 = new CombatWalkRatio();
        d1.Segment(false, 5.85f * 1.09f, 1.09f, false, false, 0, 0f, 0.4f); d1.Segment(true, 3.30f * 1.08f, 1.08f, false, false, 3, 1.08f, 0.4f);
        Program.Check(Near(d1.Ratio, 0.564f, 2e-3f) && Near(d1.K, 0.436f, 2e-3f) && Near(d1.KDuty, 0.436f, 2e-3f), "walk ratio: the 1a run's speeds (5.85 walking, 3.30 swinging, duty 1) give k ≈ 0.44 once the walking segments count — the hand count of the design (0.43); the value itself is measured again");

        // the cost sampler
        var c = new CombatCost(100);
        for (int n = 1; n <= 100; n++) c.Add(n * 0.01);
        Program.Check(Near(c.Mean, 0.505f, 1e-3f) && Near(c.Pct(0.99f), 0.99f, 1e-3f) && Near(c.Pct(0.5f), 0.5f, 1e-3f) && Near(c.Max, 1f, 1e-3f) && c.Text("step").Contains("p99=0.990ms"), "cost: mean, p50, p99, max in milliseconds");
        for (int n = 0; n < 100; n++) c.Add(2.0);
        Program.Check(c.Calls == 200 && Near(c.Pct(0.5f), 2f) && Near(c.Mean, 1.2525f, 1e-3f), "cost: the percentiles are over the last kept samples, the mean over all");
        c.Reset(); c.Add(0.3);
        Program.Check(c.Calls == 1 && Near(c.Mean, 0.3f) && Near(c.Max, 0.3f) && Near(c.Pct(0.99f), 0.3f), "cost (A5): a new fight starts the cost over (frames before the fight do not thin it)");
    }

    // ---- the duel model's frame (design 8.1): one enemy and me on a line, 0.05 s steps. The enemy's numbers are inputs of
    // the model (the tests give them), not claims about the game. Its hit lands HitDelay after the wind-up's end (measured).
    public sealed class Duel
    {
        public float Tell = 0.35f, AttackLen = 0.6f, HitDelay = 0.2f, CdMin = 1f, Range = 1.5f, Reach = 2.3f, Lunge = 0f, Chase = 5f; public int FoeHp = 100;
        public float Walk = 5.7f, StartDelay = 0.05f, SwingLen = 0.4f, K = 0f, Body = 0.3f, SwingReach = 1.3f; public int Hp = 100, Damage = 25, HitFor = 20;
        public float FoeX, MeX, T; public int Phase; public float PhaseLeft, Cooldown, SwingLeft, MoveWait, LastHitAt = -99f, BackSum, TellEndAt = -99f; public bool HitPending; public int Hits, Swings, AttackHits; int _dir;
        public const float Dt = 0.05f;
        public float Dist => Math.Abs(FoeX - MeX);
        // cmd: move -1 (away from the enemy, which is at larger x) / 0 / +1 (toward it), swing
        public void Step(int move, bool swing)
        {
            // me
            if (swing && SwingLeft <= 0f) { SwingLeft = SwingLen; Swings++; if (Dist <= SwingReach && FoeHp > 0) FoeHp -= Damage; }
            if (move != _dir) { _dir = move; MoveWait = move != 0 ? StartDelay : 0f; }
            if (move != 0)
            {
                float dt = Dt;
                if (MoveWait > 0f) { float w = Math.Min(MoveWait, dt); MoveWait -= w; dt -= w; }
                float speed = Walk * (SwingLeft > 0f ? 1f - K : 1f);
                MeX += move * speed * dt; if (move < 0) BackSum += speed * dt;
            }
            if (SwingLeft > 0f) SwingLeft -= Dt;
            // the enemy
            if (FoeHp > 0)
            {
                if (Phase == 0)
                {
                    if (Cooldown > 0f) Cooldown -= Dt;
                    if (Dist - Body <= Range && Cooldown <= 0f) { Phase = 1; PhaseLeft = Tell; AttackHits = 0; }
                    else if (Dist - Body > Range) FoeX += Math.Sign(MeX - FoeX) * Math.Min(Chase * Dt, Dist - Body - Range + 0.01f);
                }
                else if (Phase == 1)
                {
                    PhaseLeft -= Dt;
                    if (PhaseLeft <= 1e-6f)
                    {
                        Phase = 2; PhaseLeft = AttackLen; HitPending = true; TellEndAt = T + Dt;
                        if (Dist - Body > 0.5f) FoeX += Math.Sign(MeX - FoeX) * Math.Min(Lunge, Dist);
                    }
                }
                else
                {
                    PhaseLeft -= Dt;
                    if (PhaseLeft <= 1e-6f) { Phase = 0; Cooldown = CdMin; }
                }
            }
            T += Dt;
            if (HitPending && T - TellEndAt >= HitDelay - 1e-4f)
            {
                HitPending = false;
                if (Dist <= Reach && T - LastHitAt >= 1f) { Hp -= HitFor; Hits++; AttackHits++; LastHitAt = T; }
            }
        }
        public CombatFoeRead Read() => new CombatFoeRead { Phase = Phase, PhaseLeft = Phase > 0 ? PhaseLeft : -1f, SinceTellEnd = TellEndAt > -90f ? T - TellEndAt : -1f, CooldownLeft = Math.Max(0f, Cooldown), Anticipation = Tell, CooldownMin = CdMin, Range = Range, BodyRadius = Body, Dist = Dist, HitMeAgo = LastHitAt > -90f ? T - LastHitAt : -1f };
    }

    static void RunDuel()
    {
        foreach (float k in new[] { 0f, 1f })
        {
            var PK = new CombatScriptParams { K = k };
            // (1) standing: one hit per attack, 0.2 s after the wind-up's end; never two in one attack (the 1 s rule)
            var d = new Duel { K = k, FoeX = 6f, HitFor = 1 };
            int maxPerAttack = 0; float firstHitT = -1f, firstTellEnd = -1f; int lastPhase = 0;
            for (int n = 0; n < 400; n++) { d.Step(0, false); if (lastPhase == 1 && d.Phase == 2 && firstTellEnd < 0f) firstTellEnd = d.T; lastPhase = d.Phase; if (d.Hits == 1 && firstHitT < 0f) firstHitT = d.T; maxPerAttack = Math.Max(maxPerAttack, d.AttackHits); }
            Program.Check(d.Hits >= 5 && maxPerAttack == 1 && Near(firstHitT, firstTellEnd + 0.2f, 1e-3f), $"duel k={k}: standing — hit once per attack, 0.2 s after the wind-up's end, never twice in one attack ({d.Hits} hits in 20 s)");
            // (2) standing and swinging at reach: the enemy dies after ceil(hp / damage) swings, well inside 60 s
            d = new Duel { K = k, FoeX = 6f, HitFor = 1 };
            int steps = 0; while (d.FoeHp > 0 && steps < 1200) { d.Step(d.Dist > d.SwingReach ? 1 : 0, d.Dist <= d.SwingReach); steps++; }
            Program.Check(d.FoeHp <= 0 && d.T < 60f && d.Swings == 4, $"duel k={k}: walking up and swinging kills in 4 swings ({d.T:F2} s)");
            // (3) the measure mode's 'back': walk away when the wind-up starts. The model's outcome is the Core's own
            // danger test (the time to the hit against the exit time), with and without a swing running at that moment.
            // A case within 0.1 s of the boundary is not asserted (the model overlaps the start delay with the swing, the
            // formula adds them).
            foreach (bool swinging in new[] { false, true })
                foreach (float reach in new[] { 1.9f, 3.3f, 4.6f, 6.0f })
                {
                    d = new Duel { K = k, FoeX = 6f, Reach = reach, SwingLen = 0.4f, HitFor = 1 };
                    bool predicted = false, said = false, near = false; int guard = 0;
                    while (d.Hits == 0 && guard++ < 400)
                    {
                        if (d.Phase == 1 && !said)
                        {
                            said = true;
                            float swingLeft = swinging ? d.SwingLen : 0f;
                            var ht = AICombatScript.TimeToHit(d.Read(), PK);
                            float exit = AICombatScript.ExitSeconds(reach - d.Dist, swingLeft, PK);
                            near = Math.Abs(ht.T - exit) < 0.1f;
                            predicted = AICombatScript.Danger(ht, d.Dist <= reach, exit, new CombatScriptParams { K = k, Margin = 0f });
                            d.Step(-1, swinging);
                            continue;
                        }
                        if (said && d.Phase == 0) break;   // the attack is over
                        d.Step(said ? -1 : 0, false);
                    }
                    bool wasHit = d.Hits > 0;
                    Program.Check(said && (near || wasHit == predicted), $"duel k={k}: 'back' from a wind-up, reach {reach:F1}, {(swinging ? "a swing just started" : "no swing")} — hit {wasHit}{(near ? " (within 0.1 s of the boundary: not asserted)" : $" as the exit-time formula says ({predicted})")}");
                }
        }
        // k decides: the same wind-up with a swing running is escaped with k = 0 and not with k = 1 (why k is measured first)
        Func<float, bool> hitWith = k =>
        {
            var d = new Duel { K = k, FoeX = 6f, Reach = 3.3f, HitFor = 1 };
            bool said = false; int guard = 0;
            while (guard++ < 400) { if (d.Phase == 1 && !said) { said = true; d.Step(-1, true); continue; } if (said && d.Phase == 0) break; d.Step(said ? -1 : 0, false); }
            return d.Hits > 0;
        };
        Program.Check(!hitWith(0f) && hitWith(1f), "duel: with a swing just started, the model's body gets out at k = 0 and is hit at k = 1 (reach 3.3) — the body's exit depends on the measured k");
    }

    // ---------------------------------------------------------------- CSW: the hook
    sealed class Fake
    {
        public readonly CombatScriptState St = new CombatScriptState(11);
        public bool FightOn = true; public int FightN = 1; public CombatSafety Safety = CombatSafety.Ok; public int Threats = 1, Mine = 1;
        public int Observes, Keeps, TailAsks; public bool LastTaking, TailDanger, ObserveEndsFight, KeepEndsFight, NoMelee;
        public CombatScriptParams Pm = P;   // 2c-p: the old (2b) safety release is Pm.SafetyRetakeOn = false
        public CombatHookOut Run(CombatHookIn i)
        {
            return AICombatScript.Hook(i, St, Pm, taking =>
            {
                Observes++; LastTaking = taking;
                if (ObserveEndsFight) FightOn = false;
                return new CombatObserved { FightOn = FightOn, FightN = FightN, Threats = Threats, Mine = Mine, Safety = Safety, SafetyWhy = "why", NoMelee = NoMelee };
            }, () => { Keeps++; if (KeepEndsFight) FightOn = false; return FightOn; }, () => { TailAsks++; return TailDanger; });
        }
        public CombatHookIn In(float now, bool mine = false, bool tail = false, bool ev = false, bool light = true, bool cand = true)
            => new CombatHookIn { SwitchOn = true, Supported = true, FightOn = FightOn, FightN = FightN, SkillMine = mine, TailRunning = tail, Event = ev, LightThreat = light, Candidate = cand, Now = now };
    }
    static string Snap(CombatScriptState s) => $"{s.FightN}|{s.FightSeenAt}|{s.InCharge}|{s.Waiting}|{s.Released}|{s.ReleaseWhy}|{s.TookAt}|{s.LastHeavyAt}|{s.LastLightAt}|{s.ObserveOwed}|{s.EventPending}|{s.Threats}|{s.Mine}|{s.Heavies}|{s.Lights}|{s.Starts}|{s.Restarts}|{s.TailCuts}|{s.Exceptions}|{s.TargetId}|{s.TargetHp}|{s.TargetHpAt}|{s.LastHurtAt}|{s.Decisions}|{s.Draws}";

    public static void RunWiring()
    {
        // ---- the switch off (AIPlayers/combatscript.off; 기본 켬 since 2026-11-15): the hook reads nothing and changes nothing, whatever else is true
        {
            var f = new Fake(); string before = Snap(f.St); int n = 0; bool any = false;
            for (int bits = 0; bits < 2048; bits++)
            {
                var i = new CombatHookIn { SwitchOn = false, Supported = (bits & 1) != 0, FightOn = (bits & 2) != 0, FightN = 1 + (bits & 3), Held = (bits & 4) != 0, MinSet = (bits & 8) != 0, Locked = (bits & 16) != 0, Down = (bits & 32) != 0, SkillMine = (bits & 64) != 0, TailRunning = (bits & 128) != 0, Event = (bits & 256) != 0, Candidate = (bits & 512) != 0, LightThreat = (bits & 1024) != 0, Now = bits };
                var o = f.Run(i); n++;
                if (o.Handled || o.Start || o.Observed || o.Kept || o.Waiting || o.ReleasedNow || o.StartWhy != "" || o.Note != "") any = true;
            }
            Program.Check(n == 2048 && !any && f.Observes == 0 && f.Keeps == 0 && f.TailAsks == 0 && Snap(f.St) == before, "switch off (combatscript.off): over every combination of the other inputs the hook observes nothing, keeps nothing, starts nothing and the state is untouched");
            // a state that was in charge when the switch went off is not touched either
            f.Run(f.In(1f)); string charged = Snap(f.St); int obs = f.Observes;
            var offIn = f.In(2f, true, true, true); offIn.SwitchOn = false;
            var oo = f.Run(offIn);
            Program.Check(!oo.Handled && !oo.Start && f.Observes == obs && f.Keeps == 0 && f.TailAsks == 0 && Snap(f.St) == charged, "switch off mid-fight: the hook does nothing (the combat skill ends itself on its next tick)");
        }
        // ---- no fight: nothing; the hook never observes while no fight is on (it must not be the one that turns it on)
        {
            var f = new Fake { FightOn = false }; string before = Snap(f.St);
            var o = f.Run(f.In(1f, false, false, true));
            Program.Check(!o.Handled && !o.Observed && f.Observes == 0 && Snap(f.St) == before, "no fight: no observation, also at an event — nothing changes (the entry rule stays the brain's own watches')");
        }
        // ---- stages 1a · 1b-1 without the measure mode: the fight is noted, nothing is observed or taken
        {
            var f = new Fake(); var i = f.In(1f, false, false, true); i.Supported = false;
            var o = f.Run(i);
            Program.Check(!o.Handled && !o.Start && f.Observes == 0 && f.St.FightN == 1 && !f.St.InCharge && !f.St.Released, "without the measure mode: no observation and no takeover (the model fights; the sense only reads)");
        }
        // ---- taking over: observe first; then the heavy observation only at an event or once a second, the light keep between
        {
            var f = new Fake();
            var o = f.Run(f.In(10f, false, false, false, false, false));
            Program.Check(o.Handled && o.Start && o.StartWhy == "takeover" && o.Observed && f.Observes == 1 && f.LastTaking && f.St.InCharge && f.St.Starts == 1 && f.St.TookAt == 10f && f.St.FightSeenAt == 10f && f.St.Mine == 1,
                "takeover: at the first frame of a fight the threat is read once (no event needed), then the combat skill starts and the brain tick returns");
            o = f.Run(f.In(10.1f, true));
            Program.Check(o.Handled && !o.Start && !o.Observed && !o.Kept && f.Observes == 1 && f.Keeps == 0, "in charge: nothing is read before 0.2 s are over");
            o = f.Run(f.In(10.25f, true));
            Program.Check(o.Handled && !o.Observed && o.Kept && f.Observes == 1 && f.Keeps == 1, "in charge: the LIGHT keep every 0.2 s while the sense says the threat is there (no way-to-me reading; _inCombat follows it)");
            o = f.Run(f.In(10.3f, true, false, false, false));
            var o2 = f.Run(f.In(10.5f, true, false, false, false));
            Program.Check(!o.Kept && !o2.Kept && !o2.Observed && o2.Handled && f.Keeps == 1, "in charge, the sense does not say 'threat there' (it stopped targeting me, a wall between): no light keep — the heavy observation decides, within a second");
            o = f.Run(f.In(10.55f, true, false, true));
            Program.Check(o.Observed && f.Observes == 2 && !f.LastTaking && o.Handled, "in charge: an EVENT of the sense (an enemy came or went, one turned to me, a hit) brings the heavy observation at once");
            o = f.Run(f.In(11.5f, true)); o2 = f.Run(f.In(11.56f, true));
            Program.Check(!o.Observed && o2.Observed && f.Observes == 3, "in charge: without an event the heavy observation runs at most once a second");
            // events in a row (a line of sight flickering): kept, and looked at no more often than every 0.2 s
            var ev = new Fake(); ev.Run(ev.In(0f));
            for (int fr = 1; fr <= 60; fr++) ev.Run(ev.In(fr / 60f, true, false, true));
            Program.Check(ev.Observes >= 5 && ev.Observes <= 6, $"events on every frame for a second: the heavy observation runs at most every 0.2 s ({ev.Observes} in 1 s, not 60)");
            var late = new Fake(); late.Run(late.In(0f)); late.Run(late.In(0.05f, true, false, true));
            int before = late.Observes; late.Run(late.In(0.1f, true)); late.Run(late.In(0.22f, true));
            Program.Check(before == 1 && late.Observes == 2, "an event that came right after an observation is not lost: it is looked at 0.2 s after that observation");
            // over ten quiet seconds in charge: about one heavy observation a second (the 1a hook made five), the light keep at 5 / s
            var q = new Fake(); q.Run(q.In(0f));
            for (int fr = 1; fr <= 600; fr++) q.Run(q.In(fr / 60f, true));
            Program.Check(q.Observes >= 10 && q.Observes <= 11 && q.Keeps >= 38 && q.Keeps <= 41 && q.St.Heavies == q.Observes && q.St.Lights == q.Keeps,
                $"in charge, 10 quiet seconds at 60 frames a second: heavy observations {q.Observes} (≤ 1 / s; 1a: 50), light keeps {q.Keeps}");
            // 검수 1b-1 B1: the enemy dies. The threat that vanished from the sense is looked at in the same frame (no 0.2 s floor);
            // while that look saw no threat left (a hit of the last 1.5 s keeps the fight on), the cheap observation runs every
            // 0.2 s — "every foe killed" ends the fight as fast as the 1a hook did, not up to a second later
            var k = new Fake(); k.Run(k.In(0f)); k.Run(k.In(0.05f, true, false, true));   // a hit: an observation is not due for 0.2 s …
            int kObs = k.Observes;
            var ui = k.In(0.1f, true, false, true, false); ui.Urgent = true; ui.NoFoe = true; k.Threats = 0; k.Mine = 0;
            var uo = k.Run(ui);
            Program.Check(kObs == 1 && uo.Observed && k.Observes == 2 && uo.Handled, "the watched enemy is gone from the sense (it died): the heavy observation runs in that frame, also 0.05 s after the last one");
            int k0 = k.Observes; for (int fr = 1; fr <= 60; fr++) { var qi = k.In(0.1f + fr / 60f, true, false, false, false); qi.NoFoe = true; k.Run(qi); }
            Program.Check(k.Observes - k0 >= 4 && k.Observes - k0 <= 5, $"no threat left AND no enemy read at all, but the fight still on (hurt lately): the observation — cheap now — runs every 0.2 s ({k.Observes - k0} in 1 s), so the fight ends within 0.2 s of the rule allowing it");
            // 1b-2 (measured: 'timer' 77~95 in 63 s): the enemy is alive beside me and has only dropped its target — the last heavy
            // look saw no threat, but that is NOT the cheap case: once a second, as ever
            var fl = new Fake(); fl.Run(fl.In(0f)); fl.Threats = 0; fl.Mine = 0; fl.Run(fl.In(1.05f, true));
            int f0 = fl.Observes; for (int fr = 1; fr <= 300; fr++) fl.Run(fl.In(1.05f + fr / 60f, true));
            Program.Check(fl.Observes - f0 >= 4 && fl.Observes - f0 <= 5 && fl.Keeps > 15, $"the held enemy stopped targeting me (threats 0 at the last look) but is still read: the heavy observation stays at one a second ({fl.Observes - f0} in 5 s, not 25) and the light keep goes on");
            var kw = new Fake { Safety = CombatSafety.NotYet, Mine = 0 }; kw.Run(kw.In(0f, false, false, false, false, false));
            var wi = kw.In(0.05f, false, false, false, false, false); wi.Urgent = true; kw.Run(wi);
            Program.Check(kw.Observes == 1, "… only while the script holds the fight: waiting ('not yet'), a vanished enemy is an ordinary event");
            // the skill no longer runs (an outside stop, an exception): started again, the state kept
            f.St.Progress(5, 100, false, 11.6f);
            o = f.Run(f.In(11.65f, false));
            Program.Check(o.Handled && o.Start && o.StartWhy == "restart" && !o.Observed && f.St.Restarts == 1 && f.St.Starts == 1 && f.St.TookAt == 10f,
                "restart: a combat skill that no longer runs is started again while the fight is on");
            Program.Check(f.St.TargetId == 5 && f.St.TargetHp == 100 && !f.St.Stuck(26.5f, P) && f.St.Stuck(26.7f, P),
                "the state outlives the restart: the target, the take-over time and the stuck door's clock are the member's, not the skill's");
            // the tail
            o = f.Run(f.In(11.7f, true, true));
            Program.Check(o.Handled && !o.Start && f.TailAsks == 1 && f.St.TailCuts == 0, "tail: a closing tail with no danger is left to finish (the door gets closed)");
            f.TailDanger = true;
            o = f.Run(f.In(11.75f, true, true));
            Program.Check(o.Handled && o.Start && o.StartWhy == "tail cut" && f.St.TailCuts == 1, "tail: a hit coming or a threat that targets me within 6 tiles cuts it with a new combat skill");
            int asks = f.TailAsks;
            f.Run(f.In(11.76f, true, false));
            Program.Check(f.TailAsks == asks, "tail: the danger is asked only while a tail runs");
            // the fight ends at the light keep / at an observation
            var e1 = new Fake(); e1.Run(e1.In(0f)); e1.KeepEndsFight = true;
            o = e1.Run(e1.In(0.3f, true));
            Program.Check(o.Kept && !o.Handled && !o.Start && !e1.St.Released, "fight ended at the light keep: not handled any more (the skill ends itself; the brain's flow goes on this frame)");
            f.ObserveEndsFight = true;
            o = f.Run(f.In(12.9f, true));
            Program.Check(!o.Handled && !o.Start && o.Observed && !f.St.Released, "fight ended at the observation: not handled any more");
        }
        // ---- "not yet" (design 2.7, review 3 F1 · 2-5): no enemy targets me — nothing taken, nothing released, and NO observation
        // on a frame without an event
        {
            var f = new Fake { Safety = CombatSafety.NotYet, Mine = 0, Threats = 1 };
            var o = f.Run(f.In(1f, false, false, false, false, false));
            Program.Check(o.Observed && o.Waiting && !o.Handled && !o.Start && !o.ReleasedNow && f.St.Waiting && !f.St.Released && !f.St.InCharge && f.Observes == 1,
                "not yet: only an enemy that does not target me (it is after the host, or has not turned yet) — the fight is not taken and NOT released");
            for (int fr = 1; fr <= 300; fr++) o = f.Run(f.In(1f + fr / 60f, false, false, false, false, false));
            Program.Check(f.Observes == 1 && o.Waiting && !o.Handled, "not yet: five seconds of frames with no event — not one more observation (1a's hook would have observed on every frame: 300 × 4~5 ms)");
            o = f.Run(f.In(6.1f, false, false, true, false, false));
            Program.Check(f.Observes == 2 && o.Observed && o.Waiting, "not yet: an event of the sense brings one observation");
            f.Safety = CombatSafety.Ok; f.Mine = 1;
            o = f.Run(f.In(6.4f, false, false, true, false, true));
            Program.Check(o.Observed && o.Start && o.StartWhy == "takeover" && o.Handled && f.St.InCharge && !f.St.Waiting && f.LastTaking, "not yet → taken: when the enemy turns to me (an event) the observation reads it afresh and the script takes the fight");
            // while an enemy targets me (or I was hit lately) but the valve still says 'not yet', at most one look a second
            var c2 = new Fake { Safety = CombatSafety.NotYet, Mine = 0 };
            for (int fr = 0; fr <= 300; fr++) c2.Run(c2.In(fr / 60f, false, false, false, false, true));
            Program.Check(c2.Observes >= 5 && c2.Observes <= 6, $"not yet with a candidate (the sense says an enemy targets me, or I was hit lately): looked at once a second at most ({c2.Observes} in 5 s), never every frame");
            // a fight that began with a hit and no enemy read: the same path
            var hf = new Fake { Safety = CombatSafety.NotYet, Mine = 0, Threats = 0 };
            o = hf.Run(hf.In(1f, false, false, true, false, true));
            Program.Check(o.Waiting && !hf.St.Released && hf.Observes == 1, "a fight started by a hit (no threat enemy read yet): not yet — 1a released it for the whole fight");
            hf.Safety = CombatSafety.Ok; hf.Mine = 1; hf.Threats = 1;
            o = hf.Run(hf.In(1.25f, false, false, true, false, true));
            Program.Check(o.Start && hf.St.InCharge, "… and taken when the enemy is read as a threat that targets me (cs-hitfirst: within a second)");
        }
        // ---- a stale fight (stood up after a down: nobody observed while down)
        {
            var f = new Fake { ObserveEndsFight = true };
            var o = f.Run(f.In(5f));
            Program.Check(!o.Handled && !o.Start && f.Observes == 1 && !f.St.InCharge && !f.St.Released && f.St.Starts == 0, "stale fight: the observation before the takeover ends it and nothing is taken");
            var g = new Fake();
            g.Run(g.In(1f)); g.St.ApplyEnd(CombatEndCause.Down, P, 2f);
            g.ObserveEndsFight = true;
            o = g.Run(g.In(9f, false, false, false, false, false));
            Program.Check(!o.Handled && !o.Start && g.LastTaking && g.Observes == 2, "after a down: the hook observes before it takes the fight again, with no event needed — a fight left on is ended there, no skill starts");
        }
        // ---- the safety valve at the takeover: this fight is the model's, decided once (2b; 2c-p: SafetyRetakeOn = false —
        // with it on, the fight is held and taken again: CombatHandoffTests, CHO)
        {
            var f = new Fake { Safety = CombatSafety.ManyThreats, Threats = 2, Mine = 2, Pm = new CombatScriptParams { SafetyRetakeOn = false } };
            var o = f.Run(f.In(1f));
            Program.Check(!o.Handled && !o.Start && o.ReleasedNow && f.St.Released && f.St.ReleaseWhy.StartsWith("안 맡음") && !f.St.InCharge, "safety at the takeover: the fight is not taken");
            f.Safety = CombatSafety.Ok; f.Threats = 1; f.Mine = 1;
            o = f.Run(f.In(2f, false, false, true)); var o2 = f.Run(f.In(9f, false, false, true));
            Program.Check(!o.Handled && !o2.Handled && f.Observes == 1, "not taken: no further observation by the hook in this fight, also at events (the model's own watches read it), and it is not taken later in the same fight");
            f.FightN = 2;
            o = f.Run(f.In(20f));
            Program.Check(o.Handled && o.Start && f.St.FightN == 2 && !f.St.Released && f.St.Starts == 1, "a new fight is a new decision");
            // … and while in charge
            f.Safety = CombatSafety.Unsupported;
            o = f.Run(f.In(20.3f, true, false, true));
            Program.Check(!o.Handled && o.ReleasedNow && f.St.Released && f.St.ReleaseWhy.StartsWith("안전판") && !f.St.InCharge, "safety while in charge (a second enemy turns to me — an event; an unsupported kind): released");
            f.Safety = CombatSafety.Ok;
            o = f.Run(f.In(21f, false, false, true));
            Program.Check(!o.Handled && !o.Start, "released: not taken again in the same fight, also when no skill runs");
        }
        // ---- what blocks the script: test hold, minset.on, the detonation lock, down
        {
            foreach (string what in new[] { "Held", "MinSet", "Locked", "Down" })
            {
                var f = new Fake(); var i = f.In(1f, false, false, true);
                if (what == "Held") i.Held = true; else if (what == "MinSet") i.MinSet = true; else if (what == "Locked") i.Locked = true; else i.Down = true;
                var o = f.Run(i);
                Program.Check(!o.Handled && !o.Start && f.Observes == 0 && !f.St.InCharge, $"{what}: the script does not take the fight and does not observe");
            }
        }
        // ---- 1b-2: no melee weapon, the restart limit, the host's stop
        {
            var f = new Fake { NoMelee = true };
            var o = f.Run(f.In(1f));
            Program.Check(!o.Handled && !o.Start && o.ReleasedNow && f.St.Released && f.St.ReleaseWhy.Contains("근접 무기"), "no usable melee weapon in the hotbar: the fight is not taken, and the line says why");
            var g = new Fake(); g.Run(g.In(0f));
            var r1 = g.Run(g.In(0.1f, false)); var r2 = g.Run(g.In(0.2f, false)); var r3 = g.Run(g.In(0.3f, false)); var r4 = g.Run(g.In(0.4f, false));
            Program.Check(r1.Start && r2.Start && r3.Start && !r4.Start && !r4.Handled && r4.ReleasedNow && g.St.Released && g.St.Restarts == 3 && g.St.ReleaseWhy.Contains("한도"), "restart limit (design 2.1): stopped from outside for the fourth time in one fight — released, no fourth restart");
            var h = new Fake(); h.Run(h.In(0f));
            var hx = h.St.ApplyEnd(CombatEndCause.OutsideStop, P, 1f, CombatScriptParams.HostStopReason);
            Program.Check(hx.HandBack && h.St.Released && h.St.ReleaseWhy.Contains("호스트") && !h.Run(h.In(1.1f, false)).Start, "the host's /ai stop: released at once (no restart against the host's will)");
            var h2 = new Fake(); h2.Run(h2.In(0f));
            Program.Check(h2.St.ApplyEnd(CombatEndCause.OutsideStop, P, 1f, "지난 문 닫기 끊김(" + CombatScriptParams.HostStopReason + ")").HandBack && h2.St.Released, "검수 1b-2 B10: the host's stop that came while the skill was closing its door (the reason inside a longer sentence) releases too");
            var dn = new Fake(); dn.Run(dn.In(0f));
            bool wasDowned = dn.St.Downed; dn.St.ApplyEnd(CombatEndCause.Down, P, 1f);
            Program.Check(!wasDowned && dn.St.Downed && !dn.St.Released && !dn.St.InCharge, "1b-2: going down while the script holds the fight is recorded (the round line's downed) — it is no release");
            var s9 = new Fake(); s9.Run(s9.In(0f));
            Program.Check(!s9.St.ApplyEnd(CombatEndCause.OutsideStop, P, 1f, "목표 바뀜").HandBack && !s9.St.Released && s9.Run(s9.In(1.1f, false)).StartWhy == "restart", "another outside stop (a goal change): started again as before");
        }
        // ---- the second exception releases through the hook's eyes
        {
            var f = new Fake();
            f.Run(f.In(1f));
            f.St.ApplyEnd(CombatEndCause.Exception, P, 1.1f);
            var o = f.Run(f.In(1.15f, false));
            Program.Check(o.Start && o.StartWhy == "restart", "exception: the skill is started once more");
            f.St.ApplyEnd(CombatEndCause.Exception, P, 1.2f);
            o = f.Run(f.In(1.25f, false));
            Program.Check(!o.Handled && !o.Start && f.St.Released, "second exception: released, the model's flow");
        }
        // ---- the bundle is a fight; a new one resets what belonged to the last
        {
            var st = new CombatScriptState(3);
            Program.Check(st.BeginFight(4, 1f) && !st.BeginFight(4, 2f) && st.FightSeenAt == 1f && st.ObserveOwed, "state: a fight begins once (fight number = the brain's mode number until stage 3) and owes its first observation");
            st.TakeOver(2f); st.Heavies = 7; st.Lights = 9; st.Waiting = true;
            Program.Check(st.BeginFight(5, 9f) && !st.InCharge && !st.Waiting && st.Heavies == 0 && st.Lights == 0 && st.Starts == 0 && st.TookAt < 0f, "state: the next fight starts from nothing");
        }

        // ---- the wiring in the Unity sources
        string loop = Src("AIBrain.Loop.cs"), dec = Src("AIDecisions.cs"), sw = Src("AICombatSwitch.cs"), hook = Src("AIBrain.CombatScript.cs"), skill = Src("AICombatScriptSkill.cs"), sense = Src("AICombatSense.cs");
        const string call = "if (AITestSwitches.CombatScript && CombatScriptTick(server, player, now)) return;";
        int at = loop.IndexOf(call, StringComparison.Ordinal);
        Program.Check(at > 0 && loop.IndexOf("CombatScriptTick", at + call.Length, StringComparison.Ordinal) < 0 && loop.IndexOf("CombatScriptTick", StringComparison.Ordinal) == at + "if (AITestSwitches.CombatScript && ".Length,
            "wiring: AIBrain.Loop.cs calls the hook in one place and its first condition is the switch");
        int stopAt = loop.IndexOf("if (AIPlanner.TickPendingStop(server, player, now)) return;", StringComparison.Ordinal), reqAt = loop.IndexOf("        if (_req != null)\n        {\n            if (_req.isDone)", StringComparison.Ordinal), nextHit = loop.IndexOf("if (S._nextHitNow)", StringComparison.Ordinal);
        Program.Check(stopAt > 0 && reqAt > at && at > stopAt && at < nextHit, "wiring: the hook sits right after the goal-done / upper-stop checks and before the request handling");
        // 기본 켬 (2026-11-15, 사용자 결정 "기본으로 켬"): on unless AIPlayers/combatscript.off exists;
        // the field stays false until AICombatSwitch's first refresh (which runs before the hook in the same brain tick), so
        // combatscript.off holds from the first frame; combatscript.on (the switch before) is not read any more
        Program.Check(dec.Contains("public static bool CombatScript;") && !dec.Contains("CombatScript = true") && dec.Contains("AICombatSwitch.Refresh(Dir, test);")
            && loop.IndexOf("AITestSwitches.Refresh(now);", StringComparison.Ordinal) is int refAt && refAt > 0 && refAt < at,
            "wiring: the switch field is false until AICombatSwitch reads the files, which it does in AITestSwitches.Refresh — before the hook in the same tick");
        Program.Check(sw.Contains("bool on = true;") && sw.Contains("try { on = !AIFileFlags.Exists(Path.Combine(dir, \"combatscript.off\")); } catch { }") && !sw.Contains("\"combatscript.on\""),
            "switch (기본 켬): no file = on, AIPlayers/combatscript.off = off (an error reading it = on); combatscript.on is not read");
        foreach (string other in new[] { "AIBrain.cs", "AIBrain.StepScript.cs", "AIBody.cs", "AIAgents.cs", "AIPlanner.cs", "AIFightSkill.cs", "AIBrain.GatherScript.cs", "AIBrain.CraftScript.cs", "AINavigator.cs", "AIEdge.Reach.cs", "AIEdge.Guard.cs" })
            Program.Check(!Src(other).Contains("CombatScript") && !Src(other).Contains("AICombatSense") && !Src(other).Contains("AICombatSwitch") && !Src(other).Contains("CombatGround"), $"wiring: {other} knows nothing of the combat script");
        int onIf = sw.IndexOf("if (on != AITestSwitches.CombatScript || !_logged)", StringComparison.Ordinal), logAt = sw.IndexOf("SWITCH-FILE combat script", StringComparison.Ordinal), warmAt = sw.IndexOf("AIGameFacts.Warm()", StringComparison.Ordinal), rawIf = sw.IndexOf("if (raw != _raw)", StringComparison.Ordinal), measLog = sw.IndexOf("TEST-ONLY combat measure", StringComparison.Ordinal);
        Program.Check(onIf > 0 && logAt > onIf && warmAt > logAt && sw.Contains("if (on && !_warmed)") && rawIf > warmAt && measLog > rawIf && sw.Contains("if (on && test)"),
            "기본 켬: the SWITCH-FILE line for the first state and every change, AIGameFacts.Warm only when the switch is on; the measure file only with testcmds.on and the switch on, its line only on a change");
        Program.Check(sw.Contains("AITestSwitches.CombatScript = on; _logged = true;") && sw.Contains("\"ON (default; AIPlayers/combatscript.off turns it off") && sw.Contains("\"OFF (combatscript.off: the decision model fights as before)\""),
            "기본 켬: the SWITCH-FILE line says which state and why — ON (default; combatscript.off turns it off) or OFF (combatscript.off)");
        Program.Check(sw.IndexOf("AIPlayerSpikeMod.Log", StringComparison.Ordinal) > onIf && Count(sw, "AIPlayerSpikeMod.Log(") == 11 && sw.IndexOf("SWITCH-FILE retreat loop", StringComparison.Ordinal) > sw.IndexOf("if (rloop != RetreatLoop || !_loopLogged)", StringComparison.Ordinal) && sw.IndexOf("SWITCH-FILE combat orbit", StringComparison.Ordinal) > sw.IndexOf("if (orbit != Orbit || !_orbitLogged)", StringComparison.Ordinal) && sw.IndexOf("SWITCH-FILE combat many ranged", StringComparison.Ordinal) > sw.IndexOf("if (many != ManyRanged || !_manyLogged)", StringComparison.Ordinal) && sw.IndexOf("SWITCH-FILE combat ranged", StringComparison.Ordinal) > sw.IndexOf("if (ranged != Ranged || !_rangedLogged)", StringComparison.Ordinal) && sw.IndexOf("SWITCH-FILE combat range", StringComparison.Ordinal) > sw.IndexOf("if (range != Range || !_rangeLogged)", StringComparison.Ordinal) && sw.IndexOf("SWITCH-FILE combat watch", StringComparison.Ordinal) > sw.IndexOf("if (watch != Watch)", StringComparison.Ordinal) && sw.Contains("if (on) { try { watch = AIFileFlags.Exists(")
            && sw.IndexOf("SWITCH-FILE combat commit", StringComparison.Ordinal) > sw.IndexOf("if (commit != Commit || !_commitLogged)", StringComparison.Ordinal), "combatscript.off = one line only: AICombatSwitch has eleven log calls (늦은감지·낮은체력: + passby.off, prestrike.off; 물러나기 3회: + retreatloop.off; 결함 1 실기 비교: + combatorbit.on; ⑥r: + combatmanyranged.off; 2d-1a: + combatcommit.off; R 몸: + combatrange.off; 원거리 R1: + combatranged.off), each inside a change (combatwatch.on is read only while the switch is on)");
        string senseCode = System.Text.RegularExpressions.Regex.Replace(sense, @"//[^\n]*", ""), skillCode = System.Text.RegularExpressions.Regex.Replace(skill, @"//[^\n]*", ""), hookCode = System.Text.RegularExpressions.Regex.Replace(hook, @"//[^\n]*", "");
        Program.Check(!senseCode.Contains("AIEnemyTell"), "the sense does not call AIEnemyTell (its reads are its own; AIEnemyTell.Read is untouched)");
        Program.Check(hook.Contains("_applying = true;") && hook.Contains("finally { _applying = false; run.Restarting = false; }") && hook.Contains("CancelPendingChoices(\"전투 스크립트가 맡음\")"),
            "takeover: the waiting choices and the request are dropped, the skill starts under _applying (the cut skill's end asks nothing)");
        Program.Check(hook.Contains("_inCombat = AICombatChoices.Observe(server, run.Threats.Count > 0, now, \"script\");") && hook.Contains("AIEdge.ObserveThreat(") && !hookCode.Contains("AIObservation.Take"),
            "heavy observation: through the combat mode, _inCombat follows it; no AIObservation.Take");
        Program.Check(hook.Contains("() => { _inCombat = AICombatChoices.Observe(server, true, now, \"script\"); if (_sd) _sdLastThreat = now; return AICombatChoices.On; }"), "light keep: the combat mode is told the threat is there without the way-to-me reading (design 2.2); 1b-2: the no-goal self-defence episode is held with it (its own 3 s rule cancelled the skill — 11 of 14 ends in the measure)");
        Program.Check(hookCode.Contains("if (holding && (name == \"targetsMe\" || name == \"targetsMeOff\")) continue;") && hookCode.Contains("if (f.E == run.Held && f.Dist <= f.Zone + P.TargetHoldPad && (now - f.TargetsMeAt <= P.TargetHoldSeconds || now - f.HitMeAt <= P.TargetHoldSeconds)) return true;") && hookCode.Contains("NoFoe = sense.Foes.Count == 0"),
            "1b-2 target flicker: while the script holds the fight the enemy dropping / taking up its target is no event, and the held enemy is kept while it is near and targeted me within 3 s");
        Program.Check(hookCode.Contains("Supported = !AICombatSwitch.Watch") && hookCode.Contains("run.St.MeleeSlot = AICombatArms.PickAtTake(server, player, run.Held, run.St, now, out run.WeaponName);") && hookCode.Contains("bool fightOver = cause == CombatEndCause.OutsideStop && !AICombatChoices.On;") && hook.Contains("COMBAT-SCRIPT round fight=#"),
            "1b-2 wiring: the switch alone takes the fight (combatwatch.on = watch only); the melee weapon / tool is picked when the fight is taken (2b: AICombatDecide.PickWeapon, hotbar and bag); a stop after the fight's own end is its end; one round line per fight");
        Program.Check(skillCode.Contains("if (!AICombatSwitch.Measure) return Fight(server, player, now);") && skillCode.Contains("var o = AICombatBody.Step(bin, _body, P);") && skillCode.Contains("var call = AICombatRules.Escape(server, player, target, sense, _st, now);") && skillCode.Contains("if (AICombatDecide.Acts(call, P)) return Leave(") && !skillCode.Contains("WeaponSlotForAttack") && !skillCode.Contains("AIHandLease"),
            "1b-2 wiring: the skill runs the Core body (the measure programs only in the measure mode), checks the interim rule, and holds the picked melee slot — not the weapon the model chose");
        Program.Check(senseCode.Contains("objects.Remove(AIBody.TileOf(cr[c].Position));") && senseCode.Contains("ComponentType.ReadOnly<CritterCD>()"), "1b-2 walk map: a critter's tile (worms — the measure's refused=(x,y):object on bare ground) is not a closed cell");
        int mineAt = hookCode.IndexOf("targetsMe = AIEdge.TargetsMe(server, enemy.e, player);", StringComparison.Ordinal);
        Program.Check(mineAt > 0 && hookCode.IndexOf("if (targetsMe || pre) { run.Mine.Add(AICombatSense.ThreatOf(em, enemy.e, enemy.id)); run.MineEntity = enemy.e; run.MineFoes.Add(enemy.e); } else run.Others++;", StringComparison.Ordinal) > mineAt && hookCode.Contains("AICombatScript.Safety(run.Mine, run.Others, taking,"),
            "safety (review 3 F1): whether a threat targets me is read afresh at the observation (AIEdge.TargetsMe), not from the sense's 0.2 s value; the valve gets those that do, the others apart");
        Program.Check(hookCode.Contains("Event = anyEvent") && hookCode.Contains("LightThreat = CombatScriptLightThreat(sense, run, now, P, player)") && hookCode.Contains("Candidate = CombatScriptCandidate(sense, now, P)"),
            "the hook's event door: the sense's events, the candidate and the light threat of this frame go into the decision");
        Program.Check(senseCode.Contains("st.AddEvent(\"new:\" + id)") && senseCode.Contains("st.AddEvent(\"gone\")") && senseCode.Contains("st.AddEvent(f.TargetsMe ? \"targetsMe\" : \"targetsMeOff\")") && senseCode.Contains("st.AddEvent(f.Blocked ? \"blocked\" : \"unblocked\")") && senseCode.Contains("st.AddEvent(\"hurt\")") && senseCode.Contains("st.AddEvent(\"hitrec\")") && senseCode.Contains("st.Event = \"\";"),
            "the sense's events: an enemy came / went, one began or stopped targeting me, the line to one closed or opened, a hit (my health or the game's damage record) — cleared every frame");
        Program.Check(hook.Contains("_cbRuns") && hook.Contains("Dictionary<string, CombatScriptRun>") && !Src("AIAgents.cs").Contains("Combat"), "the state is in a member id table (AISlot is not touched)");
        Program.Check(skill.Contains("AIBrain.CombatScriptSkillEnded(this, now);") && skill.Contains("public override void Cleanup(World server)") && hook.Contains("AICombatScript.EndCause(") && hook.Contains("if (fx.HandBack)"),
            "the end is handled from the skill's Cleanup, by its cause");
        Program.Check(skill.Contains("if (!AITestSwitches.CombatScript) return EndSelf(CombatSelfEnd.SwitchOff") && skill.Contains("if (_st.Stuck(now, P, _plan.Door))") && skill.Contains("_st.NoThreatHurt("),
            "the skill ends itself when the switch goes off, and checks the two release doors every frame");
        string scene = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "test-scripts", "cs-measure.txt"));
        bool sceneOk = AITestScriptRules.Parse(scene, out var sceneLines, out string sceneErr);
        Program.Check(sceneOk && sceneLines.Exists(l => l.Kind == TestLineKind.Mark && l.Begin && l.Name == "cs-measure") && sceneLines.Exists(l => l.Text.Contains("arena spawn 1 Caveling")),
            $"the measure scene Tools/test-scripts/cs-measure.txt is a valid command script{(sceneOk ? "" : ": " + sceneErr)}");
        Program.Check(sceneOk && !sceneLines.Exists(l => l.Kind == TestLineKind.Command && l.Text.Contains("nodeath on")) && sceneLines.Count(l => l.Kind == TestLineKind.Command && l.Text.EndsWith("hp full")) >= 60,
            "the measure scene (1b-1): no no-death (it hid the hits: a lethal hit was put back to 20 %) — the health is refilled every second instead, as the measurer's cs-m2 did");
        string waitScene = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "test-scripts", "cs-wait.txt"));
        bool waitOk = AITestScriptRules.Parse(waitScene, out var waitLines, out string waitErr);
        int hostAt = waitLines == null ? -1 : waitLines.FindIndex(l => l.Text.StartsWith("/ai hostto ")), spawnAt = waitLines == null ? -1 : waitLines.FindIndex(l => l.Text.Contains("arena spawn 1 Caveling")), offAt = waitLines == null ? -1 : waitLines.FindIndex(l => l.Text.EndsWith("hold off")), awayAt = waitLines == null ? -1 : waitLines.FindLastIndex(l => l.Text.StartsWith("/ai hostto "));
        Program.Check(waitOk && hostAt >= 0 && spawnAt > hostAt && offAt > spawnAt && awayAt > offAt && !waitLines.Exists(l => l.Text.Contains("nodeath")),
            $"the 'not yet' scene Tools/test-scripts/cs-wait.txt is a valid command script: the host beside the enemy's spot, the enemy, the AI let go, the host away{(waitOk ? "" : ": " + waitErr)}");
        foreach (string sc in new[] { "cs-fight", "cs-ground", "cs-measure", "cs-wait" })
        {
            string text = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "test-scripts", sc + ".txt"));
            bool ok = AITestScriptRules.Parse(text, out var ls, out string er);
            int go = ok ? ls.FindAll(l => l.Kind == TestLineKind.Command && l.Text.Contains(" arena go ")).Count : -1;
            Program.Check(ok && go == 1 && !text.Contains("arena go -32 32") && !text.Contains("nodeath on"), $"scene {sc}: a valid command script whose place is one 'arena go' line (not the facility spot -32,32), no no-death{(ok ? "" : ": " + er)}");
            if (sc == "cs-fight" || sc == "cs-measure")
            {
                int sp = ls.FindIndex(l => l.Text.Contains("arena spawn 1 Caveling")), off = ls.FindIndex(l => l.Text.EndsWith("hold off"));
                float waited = 0f; int fills = 0; for (int k = sp + 2; k < off; k++) { if (ls[k].Kind == TestLineKind.WaitSeconds) waited += ls[k].Seconds; if (ls[k].Text.EndsWith("hp full")) fills++; }
                Program.Check(sp > 0 && off > sp && Near(waited, 4f) && fills == 2, $"scene {sc}: 4 s (two health refills) between the enemy's spawn and letting the AI go — in this world the Caveling takes 2~4 s to target it (measure-1b1-result)");
            }
        }
        string fightScene = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "test-scripts", "cs-fight.txt"));
        AITestScriptRules.Parse(fightScene, out var fl2, out _);
        int offAt2 = fl2.FindIndex(l => l.Text.EndsWith("hold off"));
        Program.Check(fl2.FindLastIndex(l => l.Kind == TestLineKind.Command && l.Text.EndsWith("hp full")) < offAt2 && fl2.Exists(l => l.Text.Contains("give IronSword slot=0")) && fl2.Exists(l => l.Kind == TestLineKind.Mark && l.Begin && l.Name == "cs-fight"),
            "scene cs-fight: full health and the same weapon at the start of every round, no refill during the fight (the pass criteria count the hits)");
        {
            // 구현 검수 1b-2 A2-1: a round whose enemy was not killed ends after 'arena clear' (the 3 s rule) — its round line must be inside the marks
            int clearAt = fl2.FindIndex(l => l.Text.EndsWith("arena clear")), endAt = fl2.FindIndex(l => l.Kind == TestLineKind.Mark && !l.Begin && l.Name == "cs-fight");
            float gap = 0f; for (int k = clearAt + 1; k > 0 && k < endAt; k++) if (fl2[k].Kind == TestLineKind.WaitSeconds) gap += fl2[k].Seconds;
            Program.Check(clearAt > offAt2 && endAt > clearAt && gap >= 5f && fl2.FindLastIndex(l => l.Text.EndsWith("hold on")) > endAt,
                $"scene cs-fight: the enemy is cleared BEFORE the round's end mark and {gap:F0} s pass in between (a round that did not kill gets its round line inside the marks); the AI is held again after the mark");
        }
        {
            // 2026-11-15 InterimReleaseOn 켬: the health-leave scene — round A lets the AI go at hp 80 (the engage point's
            // one-hit-down), round B lets it go at full health and drops it to 80 three seconds into the fight (the escape point);
            // no food in the bag (an eat would heal it out of the rule), no no-death, each round's enemy cleared inside its marks
            string hl = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "test-scripts", "cs-hpleave.txt"));
            bool hok = AITestScriptRules.Parse(hl, out var hls, out string herr);
            int Mk(string n, bool b) => hls == null ? -1 : hls.FindIndex(l => l.Kind == TestLineKind.Mark && l.Begin == b && l.Name == n);
            int aB = Mk("cs-hpleave-engage", true), aE = Mk("cs-hpleave-engage", false), bB = Mk("cs-hpleave-escape", true), bE = Mk("cs-hpleave-escape", false);
            int Find(Predicate<TestLine> p, int from, int to) { if (hls == null) return -1; for (int k = Math.Max(0, from); k < to && k < hls.Count; k++) if (p(hls[k])) return k; return -1; }
            int aHp = Find(l => l.Text.EndsWith(" hp 80"), aB, aE), aOff = Find(l => l.Text.EndsWith("hold off"), aB, aE), aClr = Find(l => l.Text.EndsWith("arena clear 100"), aB, aE);
            int bOff = Find(l => l.Text.EndsWith("hold off"), bB, bE), bHp = Find(l => l.Text.EndsWith(" hp 80"), bB, bE), bClr = Find(l => l.Text.EndsWith("arena clear 100"), bB, bE);
            bool noFood = hls != null && new[] { "LarvaMeat", "HeartBerry", "Mushroom", "Meat", "FoodRation", "HealingPotion" }.All(f => hls.FindIndex(l => l.Text.EndsWith(" take " + f)) is int ti && ti >= 0 && ti < aB) && !hls.Exists(l => l.Text.Contains(" give ") && !l.Text.Contains("give IronSword slot=0") && !l.Text.Contains("give CopperSword slot=0"));
            // 검수 상-1: round B swings a weaker sword (more than two swings left for a while) and drops the health one second after
            // letting go (the take is 0.1~0.3 s in; with the iron sword the Caveling was dead in 1.95 s at the median of 1b-2)
            int bCu = hls == null ? -1 : hls.FindIndex(l => l.Text.EndsWith("give CopperSword slot=0"));
            bool bWeak = bCu > aE && bCu < bB && bHp == bOff + 2 && hls[bOff + 1].Kind == TestLineKind.WaitSeconds && hls[bOff + 1].Seconds <= 1f;
            Program.Check(hok && aB >= 0 && aE > aB && bB > aE && bE > bB && aHp > 0 && aOff == aHp + 1 && aClr > aOff && bOff > bB && bHp > bOff && bClr > bHp && noFood && bWeak && !hls.Exists(l => l.Kind == TestLineKind.Command && l.Text.Contains("nodeath")) && hls.Count(l => l.Text.Contains(" arena go ")) == 2,
                $"scene cs-hpleave: round A lets the AI go at hp 80 (engage one-hit-down), round B (copper sword) drops it to 80 one second after letting go (escape one-hit-down); no food, no no-death, the enemy cleared inside each round's marks{(hok ? "" : ": " + herr)}");
        }
        string groundScene = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "test-scripts", "cs-ground.txt"));
        Program.Check(!groundScene.Contains("arena spawn") && CombatMeasurePlan.Parse("ground").Mode == CombatMeasurePlan.Ground && hook.Contains("COMBAT-SCRIPT ground probe at") && hook.Contains("now - run.ProbeAt < 5f"), "scene cs-ground (a second run on the same tile logs again): no enemy — the AI is put on a candidate place and the hook logs the walk map there (measure line 'ground')");
        // 구현 검수 A1~A5 and 1b-1 in the Unity sources
        Program.Check(senseCode.Contains("st.T = st.Clock.Pick(net, server.Time.ElapsedTime, st.Tick,") && !senseCode.Contains("st.T = server.Time.ElapsedTime") && senseCode.Contains("GetField(\"ElapsedNetworkTime\"") && Count(senseCode, "Left(m.internalTimer, st.T)") == 1 && senseCode.Contains("Left(cd, st.T)"),
            "A1: the sense's time and every timer's rest use the game's timer clock (NetworkTime.ElapsedNetworkTime), not the frame clock");
        Program.Check(senseCode.Contains("f.State0 = f.Phase == 1 && m.internalState == 0 && !m.internalTimer.isRunning;") && senseCode.Contains("State0 = f.State0"), "A1: inner state 0 is passed to the measure");
        Program.Check(hook.Contains("if (newFight) { AICombatSense.NewStretch(sense, now);") && sense.Contains("st.Measure.ResetSamples();") && sense.Contains("st.SenseCost.Reset(); st.StepCost.Reset(); st.ObserveCost.Reset();"),
            "A2 · A5: a new fight starts the summary and the cost over");
        Program.Check(hook.Contains("AICombatSense.Cur.ObserveCost.Add(") && skill.Contains("cost.SenseCost.Sum + cost.GroundCost.Sum - other0") && sense.Contains("{st.Clock.Text()}"), "A5: the hook's observation has its own cost; the step's cost leaves the read and the walk map out; the cost line carries the clock");
        Program.Check(skill.Contains("_backHomingAtTell = _backHoming; _backHoming = false; _turn = 0; StopWalk(); ClearWalkFlags();") && skill.Contains("COMBAT-MEASURE backwalk e={_backE} n={_backN} clean=") && skill.Contains("_backN = sense.Measure.AttackNo(_backE);"),
            "A3: every attack's back walk starts straight again, and one backwalk line per attack (its n = the attackend line's) says whether it was clean");
        Program.Check(!skillCode.Contains("DirectStepOk") && skillCode.Contains("g.StepOk(me.x, me.z, x, y, P.StepLook, out int bx, out int by, out byte why)") && skillCode.Contains("_wkRefused = AICombatSense.CellText(server, bx, by, why);") && senseCode.Contains("g.ReadDue(st.Me.x, st.Me.z, now, P.GroundSeconds)") && senseCode.Contains("AIObjects.BlockedInViewAt(server, player, st.Me)"),
            "walk map (1b-1): the walk checks its step on the map (no AIEdge.DirectStepOk per direction per frame), the map is read again only when stale, and a refused straight step names its cell and why");
        Program.Check(skill.Contains("bi.primary = swinging && !aimed;") && skill.Contains("if (AIMotion.SwingLeft > 0f) _segSwingT += dt;") && skill.Contains("bool bad = _wkTurned || _wkBlocked || _wkNoMove;") && skill.Contains("if (heldBack) { _segHeldBackT += frame; _segHas = false; }") && skill.Contains("heldBack={_segHeldBackT:F2}s") && skill.Contains("_lineDir = FreestDir(g, sense.Me, out _);"),
            "A4 · 1b-1 (검수 A1): the swing walk goes along the freest line of the walk map and does not swing at the enemy; the frames in which the primary was let go are left out of the measured window (the rest of the leg counts), their time is on the line; a blocked or turned leg is dropped");
        Program.Check(skill.Contains("case CombatMeasurePlan.Side: return Side(server, player, now, sense, target);") && skill.Contains("COMBAT-MEASURE sidewalk e={_backE} n={_backN} clean=") && skill.Contains("COMBAT-SCRIPT swing start=@") && skill.Contains("AICombatScript.NextTellIn(r, out string src)"),
            "1b-1: the 'side' program with its line per attack; every swing's start has a line with the enemy's next wind-up and the source of that number");
        Program.Check(senseCode.Contains("f.TellEndAt = k.AttackLen > 0f && f.PhaseLeft >= 0f ? st.T + f.PhaseLeft - k.AttackLen : st.T;") && senseCode.Contains("SinceTellEnd = double.IsNaN(f.TellEndAt) ? -1f : (float)(st.T - f.TellEndAt)") && senseCode.Contains("PlayerRecentAttackersBuffer") && senseCode.Contains("RecTick = f.RecTick"),
            "1b-1: the sense keeps each enemy's wind-up end as a time (\"the hit is over\" is a time after it) and reads the game's damage record per enemy");
        Program.Check(senseCode.Contains("AICombatScript.ZoneRadius(k.Centre, k.Radius, AICombatScript.LungeTiles(k.LungeMax, k.LungeSpeed, P), k.Reach, st.BodyRadius, P)") && senseCode.Contains("ZoneOf = f.TellStarts ? ZoneOf(f, st) : null") && senseCode.Contains("Name = f.Name,") && senseCode.Contains("AICombatScript.BodyRadius(st.BodyRadiusRead, P, out st.BodyAssumed)") && senseCode.Contains("AICombatScript.Lunge(k.LungeMax, k.LungeSpeed, P, out string lsrc)"),
            "1b-1: the zone is the hit range + the lunge + my radius; its text (with each source) is made only on the frame a tell line is written, the name once per enemy (검수 B3)");
        Program.Check(hookCode.Contains("Urgent = urgent,") && hookCode.Contains("foreach (var e in sense.Gone) if (run.Threats.Contains(e)) { urgent = true; break; }") && hook.Contains("heavyBy=[{CombatScriptHeavyBy(run)}]") && hook.Contains("groundReads={gc.Calls}"),
            "검수 B1 · B2 · B4: a threat gone from the sense is urgent; the end line names what brought the heavy observations and the walk map's reads (count, mean, max)");
        Program.Check(senseCode.Contains("_kindFailed[id] = (k, nowK);") && senseCode.Contains("if (!f.Kind.Known) f.Kind = KindOf(em, e, f.Id);") && senseCode.Contains("g.Failed(now);") && senseCode.Contains("if (now - _groundErrAt >= 30f)"),
            "검수 B5 · B7: a kind whose read threw is read again later (not unknown for good); a failed walk map read is logged at most every 30 s and tried again after the period");
        Program.Check(Near(P.SwingReach, 1.3f) && Src("AIShortSkills.cs").Contains("public const float Reach = 1.3f;"), "numbers: the swing reach equals HitOnceSkill.Reach");
    }
    static int Count(string s, string what) { int n = 0, i = 0; while ((i = s.IndexOf(what, i, StringComparison.Ordinal)) >= 0) { n++; i += what.Length; } return n; }
}
