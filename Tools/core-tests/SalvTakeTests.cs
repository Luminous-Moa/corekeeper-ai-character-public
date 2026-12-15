// SALVTAKE: 분해대 되찾기 자동 (2026-11-25, 사용자 결정 "코드가 할 수 있는 간단한 일은 코드가 한다"; Core/AIMaintenanceRules.AutoTake,
// AIMaintenance.AutoTake, AIBrain.SalvTake.cs). An item put into the salvage station and left there is taken back by the code at a
// step boundary under any goal that does not take that salvage up, when the station is near and in view; a full bag / a far station
// leave it there with the words the report carries; failures wait and stop after three. The step-boundary loop below plays the
// hook's part (start once, the skill's end, the record settled on a take) over the real rule.
using System;
using System.IO;

public static class SalvTakeTests
{
    // One member's world as the hook sees it at each step boundary.
    sealed class World
    {
        public bool Record = true, PutSeen = true, SalvagePosted, InFlight;
        public bool SalvageGoal; public AIMaintenanceRules.SalvageResumeFacts Resume;
        public bool StationSeen = true, ItemThere = true, BagRoom = true, Busy, On = true;
        public float Dist = 3f;
        public int Fails, FailsAll, LetGos; public float FailAt, LetGoAt;   // per goal / every goal (재검수 하-R2), let-gos per goal (하-R1)
        public bool Danger;   // AIBaseTidyRun.Danger, read only when the rest says go (재검수 하-R3)
        public string TakeEnds = "done";   // how the started take ends: done (the item back) / failed / cancelled (a goal change, /ai stop) / letgo (danger or a fight while it ran)
        public void NewGoal() { Fails = 0; LetGos = 0; }   // AIMaintenanceRules.AutoTakeFailsNow: the per-goal counts start again
        public bool HostStopped;
        public int Started;
        public string Last = "", Note = "";

        // one boundary: the verdict; on go the take runs to its end (taken back: the record is settled; else one failure)
        public string Boundary(float now)
        {
            if (!Record) { Last = AIMaintenanceRules.AutoTakeNone; Note = ""; return Last; }
            var f = new AIMaintenanceRules.AutoTakeFacts
            {
                On = On, HostStopped = HostStopped, PutSeen = PutSeen, SalvagePosted = SalvagePosted, InFlight = InFlight,
                GoalResumes = SalvageGoal && AIMaintenanceRules.SalvageResumeWhy(Resume) == null,   // AIMaintenance.ResumesIt: the goal is a salvage goal and the resume rule allows it
                StationSeen = StationSeen, ItemThere = ItemThere, BagRoom = BagRoom, Dist = Dist, Busy = Busy,
                Fails = Fails, FailsAll = FailsAll, SinceFail = FailsAll > 0 ? now - FailAt : 0f, LetGos = LetGos, SinceLetGo = LetGos > 0 ? now - LetGoAt : 0f,
            };
            Last = AIMaintenanceRules.AutoTake(f);
            if (Last == AIMaintenanceRules.AutoTakeGo && Danger) { f.Danger = true; Last = AIMaintenanceRules.AutoTake(f); }   // as AIMaintenance.AutoTake
            Note = AIMaintenanceRules.AutoTakeNote(Last, Dist, StationSeen, "정비 시설 접근 실패");
            if (Last == AIMaintenanceRules.AutoTakeGo)
            {
                Started++;
                if (TakeEnds == "done") Record = false;
                else if (TakeEnds == "letgo") { LetGos++; LetGoAt = now; }   // AIMaintenance.AutoTakeLetGo
                else if (AIMaintenanceRules.AutoTakeEndCounts(TakeEnds == "failed", false)) { Fails++; FailsAll++; FailAt = now; }
            }
            return Last;
        }
    }

    static AIMaintenanceRules.SalvageResumeFacts SameItem() => new AIMaintenanceRules.SalvageResumeFacts { PutSeenIdle = true, NamesPutItemAndSlot = true };

    public static void Run()
    {
        // ---- the salvage goal of that item and slot goes on: never taken back, at any boundary
        var w = new World { SalvageGoal = true, Resume = SameItem() };
        for (int i = 0; i < 10; i++) w.Boundary(i);
        Program.Check(w.Started == 0 && w.Last == AIMaintenanceRules.AutoTakeContinuing && w.Note == "",
            "SALVTAKE 1: while the salvage goal of that item and slot goes on (not closed) the code does not take the put item back: " + w.Last);

        // ---- the goal changes away (a gather goal: no salvage goal) — taken back at the next boundary, once
        w.SalvageGoal = false; w.Resume = default;
        string first = w.Boundary(10);
        for (int i = 11; i < 20; i++) w.Boundary(i);
        Program.Check(first == AIMaintenanceRules.AutoTakeGo && w.Started == 1 && !w.Record && w.Last == AIMaintenanceRules.AutoTakeNone,
            "SALVTAKE 2: the goal changed to one the scripts own (no salvage goal) — the code takes it back at the next boundary, once (the record settled, nothing more)");

        // ---- other ways the goal does not take it up: a closed salvage goal, a salvage goal of another item, the pin of another item
        var closed = SameItem(); closed.Closed = true;
        var other = SameItem(); other.NamesPutItemAndSlot = false;
        var pinOther = SameItem(); pinOther.PinKnown = true; pinOther.PinIsThePutItem = false;
        var lastTool = SameItem(); lastTool.LastTool = "하나뿐인 쓸 수 있는 곡괭이";
        bool allGo = true;
        foreach (var r in new[] { closed, other, pinOther, lastTool })
            allGo &= new World { SalvageGoal = true, Resume = r }.Boundary(0) == AIMaintenanceRules.AutoTakeGo;
        Program.Check(allGo, "SALVTAKE 3: a closed salvage goal, a salvage goal of another item / slot, a goal pinned on another item and a refused resume (the last pick) do not take the item up — the code takes it back (the same rule as the model's '되찾기' offer, SalvageOfferReturn)");

        // ---- nothing to take: no idle put (a request out / in flight, the put not seen)
        Program.Check(new World { SalvagePosted = true }.Boundary(0) == AIMaintenanceRules.AutoTakeNone && new World { InFlight = true }.Boundary(0) == AIMaintenanceRules.AutoTakeNone
            && new World { PutSeen = false }.Boundary(0) == AIMaintenanceRules.AutoTakeNone && new World { InFlight = true, SalvageGoal = true, Resume = SameItem() }.Boundary(0) == AIMaintenanceRules.AutoTakeNone,
            "SALVTAKE 4: a salvage request out, a request in flight or a put not seen on both sides — nothing taken (the observer settles them)");

        // ---- the bag full: never started, at no boundary (no loop), the report says so; an empty slot later — taken back
        var full = new World { BagRoom = false };
        for (int i = 0; i < 50; i++) full.Boundary(i);
        bool fullHeld = full.Started == 0 && full.Last == AIMaintenanceRules.AutoTakeBagFull && full.Note.Contains("가방에 빈칸이 없어") && full.Record;
        full.BagRoom = true; full.Boundary(50);
        Program.Check(fullHeld && full.Started == 1 && !full.Record,
            "SALVTAKE 5: a bag with no empty slot — 50 boundaries, nothing started, the report's words '가방에 빈칸이 없어 …' (the upper LLM reads why); a slot freed — taken back once");

        // ---- far station: not walked to across the map; taken when near again (in view)
        var far = new World { Dist = 40f };
        for (int i = 0; i < 20; i++) far.Boundary(i);
        bool farHeld = far.Started == 0 && far.Last == AIMaintenanceRules.AutoTakeFar && far.Note.Contains("40칸") && far.Note.Contains($"{AIMaintenanceRules.AutoTakeNearTiles:F0}칸 안");
        far.Dist = AIMaintenanceRules.AutoTakeNearTiles + 0.5f; string edge = far.Boundary(20);
        far.Dist = 8f; far.StationSeen = false; string unseen = far.Boundary(21);
        far.StationSeen = true; string near = far.Boundary(22);
        Program.Check(farHeld && edge == AIMaintenanceRules.AutoTakeFar && unseen == AIMaintenanceRules.AutoTakeFar && near == AIMaintenanceRules.AutoTakeGo && far.Started == 1,
            $"SALVTAKE 6: the station 40 tiles away — 20 boundaries, nothing started, the words say how far and that within {AIMaintenanceRules.AutoTakeNearTiles:F0} tiles the code takes it; just past the limit or out of view still waits; near and in view — taken back");

        // ---- busy now (a skill runs, a fight, a menu): waits for the boundary
        var busy = new World { Busy = true };
        string b1 = busy.Boundary(0); int startedBusy = busy.Started; busy.Busy = false; string b2 = busy.Boundary(1);
        Program.Check(b1 == AIMaintenanceRules.AutoTakeBusy && startedBusy == 0 && b2 == AIMaintenanceRules.AutoTakeGo && busy.Started == 1,
            "SALVTAKE 7: while something runs (or a fight, an open menu) nothing is started; at the next free boundary — taken back");

        // ---- failures: wait between tries, stop after three, the words say so
        var fail = new World { TakeEnds = "failed" };
        fail.Boundary(0);                                   // try 1 fails
        string waiting = fail.Boundary(10);                 // inside the wait
        string noteWait = fail.Note;
        fail.Boundary(31);                                  // try 2 fails
        fail.Boundary(62);                                  // try 3 fails
        string after = fail.Boundary(200);
        for (int i = 201; i < 260; i++) fail.Boundary(i);
        Program.Check(waiting == AIMaintenanceRules.AutoTakeWait && noteWait.Contains("다시 시도") && fail.Started == AIMaintenanceRules.AutoTakeMaxFails
            && after == AIMaintenanceRules.AutoTakeGaveUp && fail.Note.Contains("더 시도하지 않음") && fail.Note.Contains("정비 시설 접근 실패"),
            $"SALVTAKE 8: a failed take waits {AIMaintenanceRules.AutoTakeRetrySeconds:F0} s, stops after {AIMaintenanceRules.AutoTakeMaxFails} (no loop); the report says the last reason: {fail.Note}");

        // ---- the switch off: nothing started, the words say it is off; a salvage goal of that item still 'continuing' (the switch does not matter then)
        var off = new World { On = false };
        for (int i = 0; i < 5; i++) off.Boundary(i);
        Program.Check(off.Started == 0 && off.Last == AIMaintenanceRules.AutoTakeOff && off.Note.Contains("salvtake.off")
            && new World { On = false, SalvageGoal = true, Resume = SameItem() }.Boundary(0) == AIMaintenanceRules.AutoTakeContinuing,
            "SALVTAKE 9: salvtake.off — nothing started, the words say the switch is off (the model's '되찾기' choice stays)");

        // ---- the item not in the slot as put: not taken (the observer ends the record)
        Program.Check(new World { ItemThere = false }.Boundary(0) == AIMaintenanceRules.AutoTakeNone, "SALVTAKE 10: the station slot no longer holds the put item exactly — nothing taken");

        // ---- the wiring (read from the sources): the hook in the brain tick after the base-design moves and before the scripts'
        // apply; the take is the return candidate's (ReturnCandidate → SalvageReturnSkill); the switch default on; the report line
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string loop = Repo.Read(Path.Combine(scripts, "AIBrain.Loop.cs"));
        int widen = loop.IndexOf("AIBaseWidenRun.Owns(server, player, now)) return;", StringComparison.Ordinal), hook = loop.IndexOf("if (SalvTakeOwns(server, player, now)) return;", StringComparison.Ordinal),
            apply = loop.IndexOf("StepScriptApply(server, player, now);", StringComparison.Ordinal);
        string maint = File.ReadAllText(Path.Combine(scripts, "AIMaintenance.Salvage.cs"));
        int at = maint.IndexOf("public static AICandidate AutoTake(", StringComparison.Ordinal), atEnd = at < 0 ? -1 : maint.IndexOf("public static void AutoTakeFailed(", at, StringComparison.Ordinal);
        string body = at >= 0 && atEnd > at ? maint.Substring(at, atEnd - at) : "";
        string hookSrc = File.ReadAllText(Path.Combine(scripts, "AIBrain.SalvTake.cs"));
        string dec = File.ReadAllText(Path.Combine(scripts, "AIDecisions.cs"));
        Program.Check(widen > 0 && hook > widen && apply > hook && loop.IndexOf("TryApplyHeld(server, player, now);", StringComparison.Ordinal) < widen
            && body.Contains("AIMaintenanceRules.AutoTake(f)") && body.Contains("ReturnCandidate(world, player, null)") && body.Contains("GoalResumes = ResumesIt(world, player, s, p, SalvageGoal())")
            && maint.Contains("p.AutoNote") && hookSrc.Contains("AIActions.Make(c)") && hookSrc.Contains("CancelPendingChoices(why)") && hookSrc.Contains("AITestSwitches.SalvTake")
            && hookSrc.Contains("AIMaintenance.AutoTakeFailed(") && dec.Contains("public const bool SalvTakeDefaultOn = true;") && dec.Contains("\"salvtake.off\""),
            "SALVTAKE 11: wiring — the hook after the base-design moves and before script application, after held work; AutoTake judges by the rule and starts ReturnCandidate's take (the '되찾기' request); the switch salvtake.off, on by default; the verdict's words on the report line");

        // ---- 검수 중-2: after the host's /ai stop nothing is started until a new goal; a goal that salvages it is still 'continuing'
        var stop = new World { HostStopped = true };
        for (int i = 0; i < 20; i++) stop.Boundary(i);
        bool stopHeld = stop.Started == 0 && stop.Last == AIMaintenanceRules.AutoTakeHostStop && stop.Note.Contains("/ai stop") && stop.Note.Contains("새 목표");
        stop.HostStopped = false; string afterGoal = stop.Boundary(20);   // a new goal (the revision moved on)
        Program.Check(stopHeld && afterGoal == AIMaintenanceRules.AutoTakeGo && stop.Started == 1
            && new World { HostStopped = true, SalvageGoal = true, Resume = SameItem() }.Boundary(0) == AIMaintenanceRules.AutoTakeContinuing,
            "SALVTAKE 13 (검수 중-2): after /ai stop — 20 boundaries, nothing started, the words say the host stopped; a new goal — taken back");

        // ---- 검수 중-1 · 하-5: a running take — a fight or danger lets it go, over the limit it is stopped, else it keeps running
        Program.Check(AIMaintenanceRules.AutoTakeRunning(true, false, 1f) == AIMaintenanceRules.RunLetGo && AIMaintenanceRules.AutoTakeRunning(false, true, 1f) == AIMaintenanceRules.RunLetGo
            && AIMaintenanceRules.AutoTakeRunning(true, false, 99f) == AIMaintenanceRules.RunLetGo
            && AIMaintenanceRules.AutoTakeRunning(false, false, AIMaintenanceRules.AutoTakeLimitSeconds + 0.1f) == AIMaintenanceRules.RunLimit
            && AIMaintenanceRules.AutoTakeRunning(false, false, AIMaintenanceRules.AutoTakeLimitSeconds - 0.1f) == AIMaintenanceRules.RunKeep,
            "SALVTAKE 14 (검수 중-1): while the code's take runs — a fight or danger (enemy near, hit lately, health under half) lets it go first, over the limit it is stopped, else it keeps running");

        // ---- 검수 하-4: a cancel (goal change, /ai stop, reconnect, a fight's let-go) is no failure; the limit counted once; a new goal counts again
        var cancel = new World { TakeEnds = "cancelled" };
        for (int i = 0; i < 10; i++) cancel.Boundary(i * 40f);
        Program.Check(cancel.Started == 10 && cancel.Fails == 0 && cancel.Last == AIMaintenanceRules.AutoTakeGo
            && AIMaintenanceRules.AutoTakeEndCounts(true, false) && !AIMaintenanceRules.AutoTakeEndCounts(false, false) && !AIMaintenanceRules.AutoTakeEndCounts(true, true)
            && AIMaintenanceRules.AutoTakeFailsNow(3, 7, 7) == 3 && AIMaintenanceRules.AutoTakeFailsNow(3, 7, 8) == 0 && AIMaintenanceRules.AutoTakeFailsNow(0, 1, 8) == 0,
            "SALVTAKE 15 (검수 하-4): ten cancelled takes count no failure (never 'gave up'); a failure counts, the limit's stop is counted once; the count starts again under a new goal");

        // ---- 검수 하-3: far and out of view said apart
        string farWords = AIMaintenanceRules.AutoTakeNote(AIMaintenanceRules.AutoTakeFar, 40f, false, "");
        string hidWords = AIMaintenanceRules.AutoTakeNote(AIMaintenanceRules.AutoTakeFar, 5f, false, "");
        Program.Check(farWords.Contains("40칸 떨어져") && !farWords.Contains("보이지 않음") && hidWords.Contains("5칸 안에 있지만 지금 보이지 않음") && !hidWords.Contains("떨어져"),
            $"SALVTAKE 16 (검수 하-3): a far station and a near one out of view (behind a wall, or gone) get their own words: '{farWords}' / '{hidWords}'");

        // ---- 검수 중-1 · 중-2 · 하-4 · 하-5 wiring (the hook is not compiled here: its source)
        string cmds = File.ReadAllText(Path.Combine(scripts, "AIBody.Commands.cs"));
        int clear = cmds.IndexOf("AIBrain.ClearGoal(new GoalEnd(\"/ai stop\", \"cancelled\") { By = EndBy.Host, Orders = stopOrders, CauseSeq = stopCauseSeq });", StringComparison.Ordinal), hs = cmds.IndexOf("AIBrain.SalvTakeHostStop();", StringComparison.Ordinal),
            hardStop = cmds.IndexOf("Stop(server, player, now, \"/ai stop\", hard: true);", StringComparison.Ordinal);
        Program.Check(hookSrc.Contains("AIMaintenanceRules.AutoTakeRunning(fight, !fight && AIBaseTidyRun.Danger(server, player, now), now - run.StartAt)")
            && hookSrc.Contains("() => AIBaseTidyRun.Danger(server, player, now), out string verdict") && hookSrc.Contains("AIMaintenance.AutoTakeLetGo(run.Run, now);")
            && maint.Contains("if (verdict == AIMaintenanceRules.AutoTakeGo && danger != null && danger()) { f.Danger = true; verdict = AIMaintenanceRules.AutoTake(f); }")
            && hookSrc.Contains("AIBody.Stop(server, player, now, \"분해대 되찾기 잠시 멈춤(\"")
            && hookSrc.Contains("if (AIMaintenanceRules.AutoTakeEndCounts(ended.Status == SkillStatus.Failed, counted))") && hookSrc.Contains("if (!run.StopSent)")
            && hookSrc.Contains("bool hostStopped = run.HostStopRev == AIGoals.GoalRevision;") && hookSrc.Contains("run.HostStopRev = AIGoals.GoalRevision;")
            && clear > 0 && hs > clear && hardStop > hs && maint.Contains("AIMaintenanceRules.AutoTakeFailsNow(p.AutoFails, p.AutoFailRev, AIGoals.GoalRevision)"),
            "SALVTAKE 17 (검수 wiring): the hook reads AIBaseTidyRun.Danger at the start and every frame of the take and stops the skill when it lets go; only Failed counts, the limit's stop once; /ai stop calls SalvTakeHostStop after the goal is cleared and before the hard stop; the fails count per goal revision");

        // ---- 재검수 하-R1: a take let go for danger / a fight — no start for 10 s, at most 3 under one goal (an enemy that never comes)
        var lg = new World { TakeEnds = "letgo" };
        lg.Boundary(0);                                   // let go 1
        string lgWait = lg.Boundary(5f); string lgWaitNote = lg.Note;
        lg.Boundary(11f);                                 // let go 2 (10 s passed)
        lg.Boundary(22f);                                 // let go 3
        string lgOut = lg.Boundary(40f); string lgOutNote = lg.Note;
        for (int i = 41; i < 100; i++) lg.Boundary(i);
        int lgStarted = lg.Started;
        lg.NewGoal(); lg.TakeEnds = "done"; string lgNewGoal = lg.Boundary(100f);
        Program.Check(lgWait == AIMaintenanceRules.AutoTakeLetGoWait && lgWaitNote.Contains("위험") && lgWaitNote.Contains("10초 뒤")
            && lgOut == AIMaintenanceRules.AutoTakeLetGoOut && lgOutNote.Contains("3번 멈춤") && lgStarted == AIMaintenanceRules.AutoTakeMaxLetGos
            && lgNewGoal == AIMaintenanceRules.AutoTakeGo && !lg.Record && lg.Fails == 0,
            "SALVTAKE 18 (재검수 하-R1): a let-go is no failure but waits 10 s; three under one goal stop it for that goal (60 boundaries, nothing more started); a new goal tries again");

        // ---- 재검수 하-R2: the 30 s wait is kept across a goal change (from the last failure), and a put has 6 failures over every goal
        var r2 = new World { TakeEnds = "failed" };
        r2.Boundary(0); r2.NewGoal();
        string waitAcross = r2.Boundary(5f);
        float t2 = 0f;
        for (int k = 0; k < 10; k++) { t2 += 31f; r2.NewGoal(); r2.Boundary(t2); }
        string allOut = r2.Last; string allNote = r2.Note;
        Program.Check(waitAcross == AIMaintenanceRules.AutoTakeWait && r2.FailsAll == AIMaintenanceRules.AutoTakeMaxFailsAll && r2.Started == AIMaintenanceRules.AutoTakeMaxFailsAll
            && allOut == AIMaintenanceRules.AutoTakeGaveUpAll && allNote.Contains($"모두 {AIMaintenanceRules.AutoTakeMaxFailsAll}번 실패") && !allNote.Contains("이 목표 동안"),
            $"SALVTAKE 19 (재검수 하-R2): a failure then a new goal still waits {AIMaintenanceRules.AutoTakeRetrySeconds:F0} s; a new goal every time — {AIMaintenanceRules.AutoTakeMaxFailsAll} failures of the put in all, then no more (any goal): {allNote}");

        // ---- 재검수 하-R3: danger at the start — its own verdict and words (not "when the action ends"); gone — taken back
        var dg = new World { Danger = true };
        for (int i = 0; i < 10; i++) dg.Boundary(i);
        bool dgHeld = dg.Started == 0 && dg.Last == AIMaintenanceRules.AutoTakeDanger && dg.Note.Contains("위험(적 근처/최근 맞음/체력 절반 미만)이라") && !dg.Note.Contains("하던 행동이 끝나면");
        dg.Danger = false; string dgGo = dg.Boundary(10f);
        Program.Check(dgHeld && dgGo == AIMaintenanceRules.AutoTakeGo && dg.Started == 1
            && new World { Danger = true, BagRoom = false }.Boundary(0) == AIMaintenanceRules.AutoTakeBagFull,
            "SALVTAKE 20 (재검수 하-R3): danger (enemy near / hit lately / health under half) — 10 boundaries, nothing started, the words say why; gone — taken back; danger is read after the bag / far / busy facts (go only)");

        // ---- 정보-R1: the refused-for-room words do not promise the original slot
        Program.Check(maint.Contains("다른 목표로 가방을 비우는 동안 프로그램이 물건을 가방 빈칸으로 되찾음") && !maint.Contains("가방(원래 칸)으로 되찾음"),
            "SALVTAKE 21 (재검수 정보-R1): the room refusal says the item comes back to an empty bag slot (RecoverySlot uses the original slot only when it is free)");

        // ---- 실기 결함 후보 1 (2026-11-26, PL:2478): the put processed, then the bag slot filled by something else at once — the item is
        // in the station, so the record stays "put" and the code takes it back under another goal (before: the record ended, no take, no report)
        bool seenBoth = AIMaintenanceRules.SalvagePutSeen(true, true, false);
        bool seenRefilled = AIMaintenanceRules.SalvagePutSeen(false, true, false);    // PL:2478: the bag slot changed, the station slot holds exactly the item
        bool notMoved = AIMaintenanceRules.SalvagePutSeen(false, false, true);        // the item still in the bag slot (no move): failed as before
        bool otherThere = AIMaintenanceRules.SalvagePutSeen(false, false, false);     // the bag slot changed but the station slot does not hold it: failed as before
        bool twoCopies = AIMaintenanceRules.SalvagePutSeen(false, true, true);        // the bag slot still holds the exact item: not counted from the station alone
        var refilled = new World { PutSeen = seenRefilled };                          // the record kept as "put"; the next goal is a gather goal
        string afterRefill = refilled.Boundary(0);
        var before = new World { PutSeen = false };                                   // the old rule: no record → nothing
        Program.Check(seenBoth && seenRefilled && !notMoved && !otherThere && !twoCopies && afterRefill == AIMaintenanceRules.AutoTakeGo && refilled.Started == 1 && before.Boundary(0) == AIMaintenanceRules.AutoTakeNone,
            "SALVTAKE 22 (실기 결함 후보 1): a processed put whose bag slot was filled by something else right after is seen from the station slot alone (it holds exactly the item, the bag slot no longer does) — the record stays and the code takes the item back; no move / not in the station / still in the bag: failed as before");
        Program.Check(maint.Contains("if (AIMaintenanceRules.SalvagePutSeen(both, inStation, stillInBag))") && maint.Contains("bool stillInBag = AIInventory.Read(world, player, p.Request.SourceSlot, out var from) && from.EqualsExact(p.Request.BeforeItem);")
            && maint.Contains("p.PutMove.MatchesEquipmentReceipt(put)"),
            "SALVTAKE 22b: ObserveSalvagePut (the skill's step and the observer both) asks SalvagePutSeen with the two-sided count, the station slot's exact receipt and the bag slot");

        // ---- 실기 결함 후보 4: the maintenance line with nothing pending has one full stop ("자기 pending 없음. 일반 수리…")
        string idle = AIMaintenanceRules.ReportText(null, null, null, "") + AIMaintenanceRules.ReportTail;   // the action model's line
        string withLast = AIMaintenanceRules.ReportText(null, null, null, "수리 끝.") + AIMaintenanceRules.ReportTail;
        Program.Check(idle == "장비 정비: 자기 pending 없음. 일반 수리/단일 레벨 업그레이드/물건 하나 분해(salvage)만 지원; 임시 pending은 월드 재입장 뒤 복원되지 않음"
            && withLast.StartsWith("장비 정비: 자기 pending 없음. 수리 끝. 일반 수리", StringComparison.Ordinal) && !withLast.Contains(".."),
            $"SALVTAKE 23 (실기 결함 후보 4): no '. .' in the maintenance line: '{idle}' / '{withLast}'");

        // ---- the TEST ONLY scene command /ai <member> salvput <slot>: behind testcmds.on, the same put as a salvage run, no salvage request
        string testPut = File.ReadAllText(Path.Combine(scripts, "AIMaintenance.TestPut.cs"));
        string bodyCs = File.ReadAllText(Path.Combine(scripts, "AIBody.cs"));
        Program.Check(testPut.Contains("Create.MoveAmount(player, slot, station, input, start + size, 1, false)") && testPut.Contains("p.RecordPost(tick, change, \"put\");")
            && !testPut.Contains("PostSalvage(") && !testPut.Contains("RecordPost(tick, change, \"salvage\")")
            && testPut.Contains("if (best > AICraft.StationRange)") && cmds.Contains("new SalvagePutTestSkill(ss)") && cmds.Contains("case \"maintcost\": case \"salvput\":")
            && bodyCs.Contains("\"salvput\","),
            "SALVTAKE 24: /ai <member> salvput <slot> — a test command (testcmds.on), the salvage put's MoveAmount and a 'put' record, no salvage request, no walk (within reach)");

        // ---- the brief tells the upper LLM the code takes it back (not a choice it has to make)
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        Program.Check(brief.Contains("프로그램이 그 물건을 가방으로 자동으로 되찾는다") && !brief.Contains("행동 판단기가 그 물건을 가방으로 되찾을 수 있다"),
            "SALVTAKE 12: brief.md says the program takes the put item back by itself (the old 'the decision model may take it back' sentence is gone)");
    }
}
