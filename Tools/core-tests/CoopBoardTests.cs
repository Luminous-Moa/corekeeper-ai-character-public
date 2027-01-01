// CoopBoardTests — unit checks for AICoopBoard, AICoopApply bidirectional atomicity, CoopNoticeTracker rules,
// AIPlanProtocol coop/follow.where parsing, and AIShareBoard/AIReportStock/AIReportFourZone coop rendering.
using System;
using System.Collections.Generic;

public static class CoopBoardTests
{
    static readonly CoopMemberInfo Alice = new CoopMemberInfo("claude", "Claude");
    static readonly CoopMemberInfo Bob = new CoopMemberInfo("gpt", "ChatGPT");
    static readonly CoopMemberInfo Carol = new CoopMemberInfo("gemini", "Gemini");
    static readonly CoopMemberInfo Dave = new CoopMemberInfo("grok", "Grok");

    static List<CoopMemberInfo> Online(params CoopMemberInfo[] members) => new List<CoopMemberInfo>(members);

    static string ResolveAlias(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string s = raw.Trim().ToLowerInvariant();
        if (s == "claude" || s == "클로드") return "claude";
        if (s == "gpt" || s == "chatgpt" || s == "codex") return "gpt";
        if (s == "gemini" || s == "제미나이") return "gemini";
        if (s == "grok" || s == "그록") return "grok";
        return null;
    }

    static string NameOf(string id)
    {
        if (id == "claude") return "Claude";
        if (id == "gpt") return "ChatGPT";
        if (id == "gemini") return "Gemini";
        if (id == "grok") return "Grok";
        return id ?? "";
    }

    public static void Run()
    {
        SevenOpsAndSingleSource();
        DeclineExclusionCooldownAndAllDeclined();
        HelpCapacityRaceAndAtomicApply();
        HelpEarlyDeliveryAccumulation();
        DynamicNeedAndAloneGuards();
        ActiveNotifyOpRules();
        SmartNotifyRoutingFilterEchoCoalesceRules();
        CoopNoticeTrackerRules();
        CoopParticipantViews();
        CoalesceWindowVsImmediate();
        WaitActorReplyAndTimeout();
        SafeguardsExpiryAndMemberLeft();
        ProtocolCoopAndFollowWhere();
        RenderingTeamStockAndFourZone();
        EscortImmediateStartMidJoinAndCanAcceptMore();
        OpenIdleExpiryAndStartedAtActiveExpiry();
        RefusalSingleChannelW59();
        EscortPartnerGraveReviveAndChatWakeE8();
        DirectMentionAndSharesActiveRequestE18();
    }

    static void SevenOpsAndSingleSource()
    {
        var board = new AICoopBoard();
        var online3 = Online(Alice, Bob, Carol);

        // open validation
        var badWhat = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "   " }, online3, 10f);
        var badNeed = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤 동행", Need = 4 }, online3, 10f);
        var noPeers = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤 동행" }, Online(Alice), 10f);

        // open Escort
        var openRes = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open,
            Kind = CoopKind.Escort,
            What = "동쪽 무덤 회수 동행",
            Where = "tile:40,-10",
            Need = 2,
        }, online3, 10f);
        var req = board.FindRequest(openRes.RequestId);
        bool openedOk = !badWhat.Ok && !badNeed.Ok && !noPeers.Ok
            && openRes.Ok && openRes.RequestId == "c1" && req != null && req.State == CoopState.Open
            && board.DrainReadyAlerts(Bob.Id, 10f).Count == 1
            && board.DrainReadyAlerts(Carol.Id, 10f).Count == 1
            && board.DrainReadyAlerts(Alice.Id, 10f).Count == 0;

        // propose (peer -> requester counter-propose)
        var propPeer = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Propose,
            RequestId = "c1",
            Note = "회복 음식 챙기고 갈게",
        }, online3, 11f);
        var propReqNoTo = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Propose,
            RequestId = "c1",
            Note = "그래 기다릴게",
        }, online3, 12f);
        var propReqOk = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Propose,
            RequestId = "c1",
            ToIds = new List<string> { Bob.Id },
            Note = "그래 기지에서 기다릴게",
        }, online3, 12f);
        bool proposeOk = propPeer.Ok && !propReqNoTo.Ok && propReqOk.Ok
            && req.Responses.TryGetValue(Bob.Id, out var bobResp)
            && bobResp.State == CoopPeerState.Propose && bobResp.Rounds == 2
            && board.DrainReadyAlerts(Bob.Id, 12f).Count == 1;

        // accept on Escort: first accept promotes Propose -> Partner and starts Active immediately; second accept mid-joins
        board.DrainReadyAlerts(Alice.Id, 15f);
        board.DrainReadyAlerts(Bob.Id, 15f);
        board.DrainReadyAlerts(Carol.Id, 15f);
        var accBob = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = "c1", Note = "준비 끝" }, online3, 15f);
        bool firstAcceptActive = accBob.Ok && req.State == CoopState.Active && Math.Abs(req.StartedAt - 15f) < 1e-3f
            && req.Responses[Bob.Id].State == CoopPeerState.Partner
            && req.Partners().Count == 1 && req.CanAcceptMore()
            && board.DrainReadyAlerts(Alice.Id, 15f).Count == 1;

        var accCarol = board.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = "c1" }, online3, 16f);
        var partnersAfterMidJoin = req.Partners();
        bool midJoinOk = accCarol.Ok && req.State == CoopState.Active && !req.CanAcceptMore()
            && req.Responses[Carol.Id].State == CoopPeerState.Partner
            && partnersAfterMidJoin.Count == 2 && partnersAfterMidJoin.Contains(Bob.Id) && partnersAfterMidJoin.Contains(Carol.Id)
            && board.DrainReadyAlerts(Alice.Id, 16f).Count == 1
            && board.DrainReadyAlerts(Bob.Id, 16f).Count == 1;

        // One partner leaving when another remains keeps the escort active.
        board.DrainReadyAlerts(Alice.Id, 17f);
        var cancelBob = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = "c1", Note = "가방 가득" }, online3, 17f);
        var partnersAfterLeave = req.Partners();
        bool partialCancelOk = cancelBob.Ok && req.State == CoopState.Active
            && req.Responses[Bob.Id].State == CoopPeerState.Left
            && partnersAfterLeave.Count == 1 && partnersAfterLeave[0] == Carol.Id
            && board.DrainReadyAlerts(Alice.Id, 17f).Count == 1
            && board.DrainReadyAlerts(Carol.Id, 17f).Count == 1;

        // done by remaining Partner: non-partner rejected, partner closes Active -> Done with DoneSeq
        var doneByLeft = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Done, RequestId = "c1" }, online3, 18f, doneSeq: 90);
        var doneByCarol = board.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Done, RequestId = "c1", Note = "무덤 회수 완료" }, online3, 19f, doneSeq: 91);
        var aliceDoneAlerts = board.DrainReadyAlerts(Alice.Id, 19f);
        bool doneOk = !doneByLeft.Ok && doneByCarol.Ok && req.State == CoopState.Done && req.DoneSeq == 91
            && aliceDoneAlerts.Count == 1 && aliceDoneAlerts[0].EventKind == "done";

        // Requester cancel & sole-partner cancel on Help
        var open2 = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "구리 5개" }, online3, 60f);
        board.DrainReadyAlerts(Alice.Id, 60f);
        board.DrainReadyAlerts(Carol.Id, 60f);
        board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = open2.RequestId }, online3, 61f);
        var req2 = board.FindRequest(open2.RequestId);
        board.DrainReadyAlerts(Bob.Id, 61f);
        var soleCancel = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = open2.RequestId, Note = "구리 없음" }, online3, 62f);
        bool soleCancelOk = soleCancel.Ok && req2.State == CoopState.Cancelled
            && req2.Partners().Count == 0 && board.DrainReadyAlerts(Bob.Id, 62f).Count == 1;

        var open3 = board.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "보스 동행" }, online3, 100f);
        board.DrainReadyAlerts(Alice.Id, 100f);
        board.DrainReadyAlerts(Bob.Id, 100f);
        board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = open3.RequestId, Note = "잠시만" }, online3, 101f);
        board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Decline, RequestId = open3.RequestId, Note = "바쁨" }, online3, 102f);
        var reqCancel = board.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = open3.RequestId, Note = "직접 갈게" }, online3, 103f);
        bool reqCancelOk = reqCancel.Ok && board.FindRequest(open3.RequestId).State == CoopState.Cancelled
            && board.DrainReadyAlerts(Alice.Id, 103f).Count == 1
            && board.DrainReadyAlerts(Bob.Id, 103f).Count == 0;

        Program.Check(openedOk && proposeOk && firstAcceptActive && midJoinOk && partialCancelOk && doneOk && soleCancelOk && reqCancelOk,
            $"COOP-1 7 ops & Responses single source: open={openedOk} prop={proposeOk} firstAct={firstAcceptActive} midJoin={midJoinOk} partCancel={partialCancelOk} done={doneOk} soleCancel={soleCancelOk} reqCancel={reqCancelOk}");
    }

    static void DeclineExclusionCooldownAndAllDeclined()
    {
        var board = new AICoopBoard();
        var online3 = Online(Alice, Bob, Carol);

        var open1 = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤 동행" }, online3, 10f);
        board.DrainReadyAlerts(Bob.Id, 10f);
        board.DrainReadyAlerts(Carol.Id, 10f);

        // Bob declines -> permanently excluded from c1
        var decBob = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Decline, RequestId = open1.RequestId, Note = "지금 바빠" }, online3, 15f);
        var accAfterDec = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = open1.RequestId }, online3, 16f);
        var propAfterDec = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = open1.RequestId, Note = "다시" }, online3, 16f);
        var counterAfterDec = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = open1.RequestId, ToIds = new List<string> { Bob.Id }, Note = "부탁" }, online3, 16f);
        bool permExcluded = decBob.Ok && !accAfterDec.Ok && !propAfterDec.Ok && !counterAfterDec.Ok;

        // Carol also declines -> all invited online peers declined -> immediate Expired
        var decCarol = board.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Decline, RequestId = open1.RequestId, Note = "나도 바빠" }, online3, 17f);
        var req1 = board.FindRequest(open1.RequestId);
        var aliceExp = board.DrainReadyAlerts(Alice.Id, 17f);
        bool allDeclinedExp = decCarol.Ok && req1.State == CoopState.Expired && req1.CloseReason == "전원 거절"
            && aliceExp.Count == 2 && aliceExp[1].EventKind == "expired";

        // Within 180s decline cooldown (t=60, post-close 30s passed, decline cooldown until 195s/197s):
        // Targeted open to Bob (Escort) rejected; broadcast open (Escort) with only Bob+Carol rejected;
        // broadcast open with Dave online excludes Bob & Carol and notifies only Dave;
        // different Kind (Help) to Bob is NOT blocked.
        var targetedBlocked = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open,
            Kind = CoopKind.Escort,
            What = "다시 동행",
            ToIds = new List<string> { Bob.Id },
        }, online3, 60f);
        var broadcastAllBlocked = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open,
            Kind = CoopKind.Escort,
            What = "다시 동행",
        }, online3, 60f);

        var online4 = Online(Alice, Bob, Carol, Dave);
        var broadcastPartial = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open,
            Kind = CoopKind.Escort,
            What = "동행 구함",
        }, online4, 60f);
        var reqPartial = board.FindRequest(broadcastPartial.RequestId);
        bool cooldownEnforced = !targetedBlocked.Ok && !broadcastAllBlocked.Ok
            && broadcastPartial.Ok
            && reqPartial.ExcludedIds.Contains(Bob.Id) && reqPartial.ExcludedIds.Contains(Carol.Id)
            && !reqPartial.IsInvited(Bob.Id) && reqPartial.IsInvited(Dave.Id)
            && board.DrainReadyAlerts(Bob.Id, 60f).Count == 0
            && board.DrainReadyAlerts(Dave.Id, 60f).Count == 1;

        // Close reqPartial so Alice can open Help (different Kind -> allowed within 180s) and later Escort after 180s
        board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = broadcastPartial.RequestId }, online4, 61f);
        var diffKindOk = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open,
            Kind = CoopKind.Help,
            What = "수프 1개만",
            ToIds = new List<string> { Bob.Id },
        }, online3, 100f);
        board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = diffKindOk.RequestId }, online3, 101f);

        // After 180s (Bob declined at 15f -> cooldown ends at 195f)
        var afterCooldown = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open,
            Kind = CoopKind.Escort,
            What = "쿨타임 지난 동행",
            ToIds = new List<string> { Bob.Id },
        }, online3, 195f);
        bool diffKindAndExpiryOk = diffKindOk.Ok && afterCooldown.Ok && board.DrainReadyAlerts(Bob.Id, 195f).Count >= 1;

        Program.Check(permExcluded && allDeclinedExp && cooldownEnforced && diffKindAndExpiryOk,
            $"COOP-2 decline permanent exclusion, 180s cooldown & all-declined expire: perm={permExcluded} allDec={allDeclinedExp} cd={cooldownEnforced} diffExp={diffKindAndExpiryOk}");
    }

    static void HelpCapacityRaceAndAtomicApply()
    {
        var board = new AICoopBoard();
        var online3 = Online(Bob, Alice, Carol);

        // Bob (ChatGPT, alias "codex") opens Help(need=1)
        var openHelp = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open,
            Kind = CoopKind.Help,
            What = "구리 광석 2개",
            Item = "CopperOre",
            Count = 2,
            Need = 1,
        }, online3, 10f);
        board.DrainReadyAlerts(Alice.Id, 10f);
        board.DrainReadyAlerts(Carol.Id, 10f);

        // Alice wins the race
        var accAlice = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = openHelp.RequestId }, online3, 11f);
        board.DrainReadyAlerts(Bob.Id, 11f);

        // Carol loses the race: the refusal is told to her once via coop_event (W59: not duplicated to onReject when told)
        var rejects = new List<string>();
        var refusedLogs = new List<string>();
        void Apply(AICoopBoard bd, CoopMemberInfo who, string op, string id, string decision, float t)
            => AICoopApply.ApplyBatch(bd, who.Id, who.Name, new List<CoopInput> { new CoopInput { Op = op, Id = id } }, decision,
                talkOnly: false, refusedAll: false, online3, t, ResolveAlias, s => s, null, () => 100, r => rejects.Add(r), null, r => refusedLogs.Add(r));
        Apply(board, Carol, "accept", openHelp.RequestId, "set", 12f);
        var told = board.DrainReadyAlerts(Carol.Id, 12f);
        bool lateToldOnce = accAlice.Ok && told.Count == 1 && told[0].EventKind == "refused" && told[0].RequestId == openHelp.RequestId
            && told[0].Text.Contains("모집이 마감된") && told[0].Text.Contains("더 신청할 수 없음")
            && rejects.Count == 0 && refusedLogs.Count == 1
            && board.DrainReadyAlerts(Bob.Id, 12f).Count == 0 && !board.FindRequest(openHelp.RequestId).IsPartner(Carol.Id);
        Apply(board, Carol, "accept", openHelp.RequestId, "set", 13f);
        Apply(board, Carol, "ACCEPT", openHelp.RequestId.ToUpperInvariant(), "keep", 14f);
        bool repeatSilent = board.DrainReadyAlerts(Carol.Id, 14f).Count == 0 && rejects.Count == 2 && refusedLogs.Count == 1;

        // Already a confirmed partner -> no refused alert; requester accepting own open request -> told once (stillOpen)
        Apply(board, Alice, "accept", openHelp.RequestId, "set", 14.5f);
        bool helpHeldSilent = board.DrainReadyAlerts(Alice.Id, 14.6f).Count == 0;
        var boardEsc = new AICoopBoard();
        var escDup = boardEsc.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤 동행", Need = 1 }, online3, 10f);
        Apply(boardEsc, Bob, "accept", escDup.RequestId, "set", 10.5f);
        var selfAcc = boardEsc.DrainReadyAlerts(Bob.Id, 10.5f);
        bool selfAccToldOpen = selfAcc.Count == 1 && selfAcc[0].EventKind == "refused" && !selfAcc[0].Text.Contains("더 신청할 수 없음");
        boardEsc.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = escDup.RequestId }, online3, 11f);
        boardEsc.DrainReadyAlerts(Alice.Id, 12f);
        boardEsc.DrainReadyAlerts(Bob.Id, 12f);
        Apply(boardEsc, Alice, "accept", escDup.RequestId, "set", 13f);
        bool heldSilent = helpHeldSilent && boardEsc.DrainReadyAlerts(Alice.Id, 13f).Count == 0;

        // Another member blocked by full Need=1 escort + pruned request each told once
        Apply(boardEsc, Carol, "accept", escDup.RequestId, "set", 14f);
        var pReq = boardEsc.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "구리 1개" }, online3, 15f);
        boardEsc.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = pReq.RequestId }, online3, 16f);
        boardEsc.DrainReadyAlerts(Carol.Id, 13f);
        boardEsc.TickExpire(80f);
        Apply(boardEsc, Carol, "accept", pReq.RequestId, "set", 81f);
        var carolTold = boardEsc.DrainReadyAlerts(Carol.Id, 81f).FindAll(a => a.EventKind == "refused");
        bool perRequest = boardEsc.FindRequest(pReq.RequestId) == null && carolTold.Count == 2
            && carolTold[0].RequestId == escDup.RequestId && carolTold[1].RequestId == pReq.RequestId;

        // Rollback of another commitment in the same answer keeps the refusal's news, still once
        var boardMix = new AICoopBoard();
        var m1 = boardMix.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "나무" }, online3, 20f);
        var m2 = boardMix.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "돌" }, online3, 20f);
        boardMix.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = m2.RequestId }, online3, 20.5f);
        boardMix.DrainReadyAlerts(Carol.Id, 20.5f);
        var mixTxn = AICoopApply.ApplyBatch(boardMix, Carol.Id, Carol.Name,
            new List<CoopInput> { new CoopInput { Op = "accept", Id = m1.RequestId }, new CoopInput { Op = "accept", Id = m2.RequestId } }, "set",
            talkOnly: false, refusedAll: false, online3, 21f, ResolveAlias, s => s, null, () => 100, r => rejects.Add(r), null, r => refusedLogs.Add(r));
        bool mixCommitted = boardMix.FindRequest(m1.RequestId).IsPartner(Carol.Id);
        AICoopApply.RollbackCommit(boardMix, mixTxn, 21f, r => rejects.Add(r), r => refusedLogs.Add(r));
        var mixTold = boardMix.DrainReadyAlerts(Carol.Id, 21f);
        Apply(boardMix, Carol, "accept", m2.RequestId, "set", 22f);
        bool rollbackKeepsNews = mixCommitted && !boardMix.FindRequest(m1.RequestId).IsPartner(Carol.Id)
            && mixTold.Count == 2 && mixTold.Exists(a => a.RequestId == m1.RequestId && a.Text.Contains(AICoopApply.RollbackCommitWhy))
            && mixTold.Exists(a => a.RequestId == m2.RequestId && a.Text.Contains("마감")) && boardMix.DrainReadyAlerts(Carol.Id, 22f).Count == 0;

        // Reverse check (CheckReason refusedAll=true): accept(Help) blocked, non-commitment op (decline) still applied, snapshot skipped
        var board2 = new AICoopBoard();
        var h1 = board2.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "나무" }, online3, 20f);
        var h2 = board2.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "돌" }, online3, 20f);
        board2.DrainReadyAlerts(Alice.Id, 20f);
        board2.DrainReadyAlerts(Bob.Id, 20f);
        var revRejects = new List<string>();
        var revLogs = new List<string>();
        var mixedInputs = new List<CoopInput>
        {
            new CoopInput { Op = "accept", Id = h1.RequestId },
            new CoopInput { Op = "decline", Id = h2.RequestId, Note = "돌 없음" },
        };
        var refusedTxn = AICoopApply.ApplyBatch(
            board2, Carol.Id, Carol.Name, mixedInputs, "set",
            talkOnly: false, refusedAll: true, online3, 21f,
            ResolveAlias, s => s, null, () => 200,
            r => revRejects.Add(r), null, r => revLogs.Add(r));
        bool reverseCheckReasonOk = !board2.FindRequest(h1.RequestId).IsPartner(Carol.Id)
            && board2.FindRequest(h1.RequestId).State == CoopState.Open
            && board2.FindRequest(h2.RequestId).IsDeclined(Carol.Id)
            && revRejects.Count == 0 && revLogs.Exists(x => x == AICoopApply.RollbackCommitWhy)
            && board2.DrainReadyAlerts(Carol.Id, 21f).Exists(a => a.EventKind == "refused" && a.RequestId == h1.RequestId)
            && refusedTxn != null && refusedTxn.SnapBefore == null;

        // Reverse rollback (BindPlanLimits RollbackCommit): accept(Escort) + non-commit propose(Help) -> rollback restores Escort to Open & replays propose
        var board3 = new AICoopBoard();
        var esc = board3.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤 동행" }, online3, 30f);
        var h3 = board3.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "횃불" }, online3, 32f);
        board3.DrainReadyAlerts(Alice.Id, 32f);
        board3.DrainReadyAlerts(Bob.Id, 32f);
        board3.DrainReadyAlerts(Carol.Id, 32f);
        var rbRejects = new List<string>();
        var rbLogs = new List<string>();
        var txn = AICoopApply.ApplyBatch(
            board3, Bob.Id, Bob.Name,
            new List<CoopInput>
            {
                new CoopInput { Op = "propose", Id = h3.RequestId, Note = "무덤 다녀와서 줄게" },
                new CoopInput { Op = "accept", Id = esc.RequestId },
            },
            "set",
            talkOnly: false, refusedAll: false, online3, 33f,
            ResolveAlias, s => s, null, () => 300,
            r => rbRejects.Add(r), null, r => rbLogs.Add(r));
        bool committedBeforeRollback = txn != null && txn.HasCommittedOp && txn.SnapBefore != null
            && board3.FindRequest(esc.RequestId).State == CoopState.Active;
        AICoopApply.RollbackCommit(board3, txn, 33f, r => rbRejects.Add(r), r => rbLogs.Add(r));
        var escAfter = board3.FindRequest(esc.RequestId);
        var h3After = board3.FindRequest(h3.RequestId);
        bool rollbackOk = committedBeforeRollback
            && escAfter.State == CoopState.Open && escAfter.Partners().Count == 0
            && board3.DrainReadyAlerts(Alice.Id, 33f).Count == 0
            && h3After.Responses.TryGetValue(Bob.Id, out var bp) && bp.State == CoopPeerState.Propose
            && rbRejects.Count == 0 && rbLogs.Exists(x => x == AICoopApply.RollbackCommitWhy)
            && board3.DrainReadyAlerts(Bob.Id, 33f).Exists(a => a.EventKind == "refused" && a.RequestId == esc.RequestId);

        Program.Check(lateToldOnce && repeatSilent && selfAccToldOpen && heldSilent && perRequest && rollbackKeepsNews,
            $"COOP-3 a refused accept is told to its member once a request: late={lateToldOnce} repeat={repeatSilent} selfAcc={selfAccToldOpen} held={heldSilent} perRequest={perRequest} rollback={rollbackKeepsNews}");
        Program.Check(reverseCheckReasonOk && rollbackOk,
            $"COOP-3 a commitment falls with its refused plan: revCheck={reverseCheckReasonOk} revRollback={rollbackOk}");
    }

    static void HelpEarlyDeliveryAccumulation()
    {
        var board = new AICoopBoard();
        var online3 = Online(Alice, Bob, Carol);

        // 2-person Help(count=2): Partner 1 delivers 1 while Open, Partner 2 delivers 1 after Active -> 2/2 auto-complete
        var openRes = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open,
            Kind = CoopKind.Help,
            What = "수프 2개 필요",
            Item = "CookedSoup",
            Count = 2,
            Need = 2,
        }, online3, 10f);
        var req = board.FindRequest(openRes.RequestId);
        board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = req.Id }, online3, 11f);
        int nonPartner = board.OnItemDelivered(Carol.Id, Carol.Name, Alice.Id, "CookedSoup", 1, 12f, 10);
        int wrongItem = board.OnItemDelivered(Bob.Id, Bob.Name, Alice.Id, "Wood", 2, 12f, 11);
        int earlyOne = board.OnItemDelivered(Bob.Id, Bob.Name, Alice.Id, "CookedSoup", 1, 13f, 12);
        bool openAccumOk = nonPartner == 0 && wrongItem == 0 && earlyOne == 0
            && req.State == CoopState.Open && req.DeliveredCount == 1;

        board.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = req.Id }, online3, 14f);
        bool activeAfterSecondAccept = req.State == CoopState.Active;
        board.DrainReadyAlerts(Alice.Id, 14f);
        board.DrainReadyAlerts(Bob.Id, 14f);
        int secondOne = board.OnItemDelivered(Carol.Id, Carol.Name, Alice.Id, "CookedSoup", 1, 15f, 20);
        bool activeDoneOk = activeAfterSecondAccept && secondOne == 1 && req.State == CoopState.Done
            && req.DeliveredCount == 2 && req.DoneSeq == 20
            && !board.HasReadyAlerts(Alice.Id, 20f)
            && board.DrainReadyAlerts(Alice.Id, 25f).Count == 1
            && board.DrainReadyAlerts(Bob.Id, 25f).Count == 1;

        // Open delivery reaching full Count immediately closes as Done
        var open2 = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open,
            Kind = CoopKind.Help,
            What = "구리 주괴 2개",
            Item = "CopperBar",
            Count = 2,
            Need = 2,
        }, online3, 50f);
        var req2 = board.FindRequest(open2.RequestId);
        board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = req2.Id }, online3, 51f);
        int openFull = board.OnItemDelivered(Alice.Id, Alice.Name, Bob.Id, "CopperBar", 2, 52f, 30);
        bool openFullDone = openFull == 1 && req2.State == CoopState.Done && req2.DeliveredCount == 2 && req2.DoneSeq == 30;

        Program.Check(openAccumOk && activeDoneOk && openFullDone,
            $"COOP-4 Help Open||Active delivery accumulation: openAccum={openAccumOk} activeDone={activeDoneOk} openFull={openFullDone}");
    }

    static void DynamicNeedAndAloneGuards()
    {
        var board = new AICoopBoard();
        var eve = new CoopMemberInfo("eve", "Eve");
        var online5 = Online(Alice, Bob, Carol, Dave, eve);

        // Alone (1 online member): open is rejected
        var aloneOpen = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "혼자 테스트", Need = 1,
        }, Online(Alice), 1f);

        // 5 online (4 peers): need=4 allowed (exceeds old fixed MaxNeed=3!), need=5 rejected; all 4 accept -> Partner
        var need5 = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "초과 모집", Need = 5,
        }, online5, 2f);
        var need4 = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "4인 동행", Need = 4,
        }, online5, 3f);
        foreach (var peer in new[] { Bob, Carol, Dave, eve })
            board.TryApply(peer.Id, peer.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = need4.RequestId }, online5, 4f);
        var req = board.FindRequest(need4.RequestId);

        // Need=1 escort: first accept starts Active and fills capacity; second accept rejected; non-partner cancel rejected; last partner leaving cancels Active
        var board2 = new AICoopBoard();
        var online4 = Online(Alice, Bob, Carol, Dave);
        var r2 = board2.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "1인 선발", Need = 1,
        }, online4, 10f);
        var bobJoin = board2.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = r2.RequestId }, online4, 11f);
        var carolFull = board2.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = r2.RequestId }, online4, 12f);
        board2.DrainReadyAlerts(Alice.Id, 13f);
        var carolCancel = board2.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = r2.RequestId }, online4, 14f);
        bool fullClean = bobJoin.Ok && !carolFull.Ok && !carolCancel.Ok && board2.DrainReadyAlerts(Alice.Id, 14f).Count == 0;
        board2.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = r2.RequestId }, online4, 15f);
        bool lastPartnerCancels = board2.FindRequest(r2.RequestId).State == CoopState.Cancelled
            && board2.DrainReadyAlerts(Alice.Id, 15f).Count == 1;

        Program.Check(!aloneOpen.Ok && !need5.Ok && need4.Ok && req.State == CoopState.Active && req.Partners().Count == 4
            && fullClean && lastPartnerCancels,
            $"COOP-5 dynamic need & alone guards: alone={(!aloneOpen.Ok)} need5={(!need5.Ok)} need4={need4.Ok} partners={req.Partners().Count} fullClean={fullClean} lastLeave={lastPartnerCancels}");
    }

    static void ActiveNotifyOpRules()
    {
        var board = new AICoopBoard();
        var online4 = Online(Alice, Bob, Carol, Dave);

        // Escort: open state rejects notify (0 alerts)
        var escOpen = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤 동행", Need = 2,
        }, online4, 10f);
        board.DrainReadyAlerts(Alice.Id, 11f);
        board.DrainReadyAlerts(Bob.Id, 11f);
        board.DrainReadyAlerts(Carol.Id, 11f);
        board.DrainReadyAlerts(Dave.Id, 11f);

        var openRejected = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Notify, RequestId = escOpen.RequestId, Note = "아직 열림 상태",
        }, online4, 12f);
        bool openNoWake = !openRejected.Ok && !board.HasReadyAlerts(Bob.Id, 12f) && !board.HasReadyAlerts(Carol.Id, 12f);

        // Bob accepts (immediately Active) & Carol mid-joins -> both are Active partners
        board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = escOpen.RequestId }, online4, 12.5f);
        board.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = escOpen.RequestId }, online4, 13f);
        board.DrainReadyAlerts(Alice.Id, 13f);
        board.DrainReadyAlerts(Bob.Id, 13f);
        board.DrainReadyAlerts(Carol.Id, 13f);

        // 1) Requester broadcast notify (to omitted) -> both online partners immediately receive notified alert
        var reqBroadcast = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Notify, RequestId = escOpen.RequestId, Note = "북쪽으로 우회하자",
        }, online4, 14f);
        var bobA1 = board.DrainReadyAlerts(Bob.Id, 14f);
        var carolA1 = board.DrainReadyAlerts(Carol.Id, 14f);
        bool broadcastOk = reqBroadcast.Ok && reqBroadcast.DeliveredCount == 2 && bobA1.Count == 1 && bobA1[0].EventKind == "notified"
            && bobA1[0].Text == $"[{escOpen.RequestId}] Claude의 알림: 북쪽으로 우회하자"
            && carolA1.Count == 1 && carolA1[0].EventKind == "notified"
            && !board.HasReadyAlerts(Alice.Id, 14f) && !board.HasReadyAlerts(Dave.Id, 14f);

        // 2) Partner targeted notify (to=[Alice]) -> only Alice receives; no cooldown back-to-back allowed
        var pTarget1 = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Notify, RequestId = escOpen.RequestId, Note = "음식 챙겼어", ToIds = new List<string> { Alice.Id },
        }, online4, 14.1f);
        var pTarget2 = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Notify, RequestId = escOpen.RequestId, Note = "바로 갈게", ToIds = new List<string> { Alice.Id },
        }, online4, 14.2f);
        var aliceA = board.DrainReadyAlerts(Alice.Id, 14.2f);
        bool targetedNoCooldownOk = pTarget1.Ok && pTarget2.Ok && aliceA.Count == 2
            && aliceA[0].NotifyAt == 14.1f && aliceA[1].NotifyAt == 14.2f
            && !board.HasReadyAlerts(Carol.Id, 14.2f) && !board.HasReadyAlerts(Bob.Id, 14.2f);

        // 3) Rejections: non-participant, empty note, self in to, non-participant in to, offline in to, 0 online recipients
        var nonPart = board.TryApply(Dave.Id, Dave.Name, new CoopOpRequest { Op = CoopOpKind.Notify, RequestId = escOpen.RequestId, Note = "안녕" }, online4, 15f);
        var emptyNote = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Notify, RequestId = escOpen.RequestId, Note = "   " }, online4, 15f);
        var selfTo = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Notify, RequestId = escOpen.RequestId, Note = "나", ToIds = new List<string> { Alice.Id } }, online4, 15f);
        var badPeerTo = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Notify, RequestId = escOpen.RequestId, Note = "누구", ToIds = new List<string> { Dave.Id } }, online4, 15f);
        var offlineTo = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Notify, RequestId = escOpen.RequestId, Note = "오프", ToIds = new List<string> { Bob.Id } }, Online(Alice, Carol), 15f);
        var zeroOnline = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Notify, RequestId = escOpen.RequestId, Note = "혼자" }, Online(Alice), 15f);
        bool rejectsOk = !nonPart.Ok && !emptyNote.Ok && !selfTo.Ok && !badPeerTo.Ok && !offlineTo.Ok && !zeroOnline.Ok
            && !board.HasReadyAlerts(Alice.Id, 15f) && !board.HasReadyAlerts(Bob.Id, 15f) && !board.HasReadyAlerts(Carol.Id, 15f);

        var omitted = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest
            { Op = CoopOpKind.Notify, RequestId = escOpen.RequestId, Note = "도착" }, online4, 16f);
        Program.Check(omitted.Ok && omitted.DeliveredCount == 1 && !board.HasPendingAlertsFor(Carol.Id, escOpen.RequestId)
            && !board.HasReadyAlerts(Alice.Id, 19.49f) && board.DrainReadyAlerts(Alice.Id, 19.5f).Count == 1,
            "Partner notify without to waits 3.5 seconds for the requester alone");
        foreach (var op in new[] { "open", "propose", "notify" })
        {
            var errors = new List<string>();
            var to = op == "notify" ? new List<string> { "all", "Claude" } : new List<string> { "all" };
            var ci = new CoopInput { Op = op, Kind = "escort", What = "동행", Id = escOpen.RequestId, Note = "같이", To = to };
            AICoopApply.ApplyBatch(board, Bob.Id, Bob.Name, new[] { ci }, "keep", false, false, online4, 20f,
                ResolveAlias, null, null, null, errors.Add, null);
            Program.Check(errors.Count == 1 && errors[0].Contains(op == "notify" ? "'all'은 단독" : "동료 AI가 아님"),
                op + " rejects invalid use of all before applying");
        }

        // 4) Active Help notify + 100 code-point surrogate-safe truncation + AICoopApply non-commit (no rollback on set refusal)
        var helpOpen = board.TryApply(Dave.Id, Dave.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "구리 2개", Need = 1 }, online4, 20f);
        board.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = helpOpen.RequestId }, online4, 21f);
        board.DrainReadyAlerts(Dave.Id, 21f);
        string longNote = new string('a', 99) + "😀😀";
        var helpRejects = new List<string>();
        var helpTxn = AICoopApply.ApplyBatch(
            board, Carol.Id, Carol.Name,
            new List<CoopInput> { new CoopInput { Op = "notify", Id = helpOpen.RequestId, Note = longNote } },
            "set", talkOnly: false, refusedAll: true,
            online4, 22f, ResolveAlias, null, null, null, r => helpRejects.Add(r), null);
        var daveA = board.DrainReadyAlerts(Dave.Id, 22f);
        bool helpNonCommitOk = helpRejects.Count == 0 && helpTxn != null && !helpTxn.HasCommittedOp
            && daveA.Count == 1 && daveA[0].EventKind == "notified"
            && daveA[0].Text.EndsWith("😀", StringComparison.Ordinal) && !daveA[0].Text.EndsWith("😀😀", StringComparison.Ordinal);

        Program.Check(openNoWake && broadcastOk && targetedNoCooldownOk && rejectsOk && helpNonCommitOk,
            $"COOP-5a active notify op: openNoWake={openNoWake} broadcast={broadcastOk} targetedNoCd={targetedNoCooldownOk} rejects={rejectsOk} helpNonCommit={helpNonCommitOk}");
    }

    static void SmartNotifyRoutingFilterEchoCoalesceRules()
    {
        var board = new AICoopBoard();
        var online = Online(Alice, Bob, Carol, Dave);
        var id = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
            { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "합류", Need = 3 }, online, 1f).RequestId;
        foreach (var member in new[] { Bob, Carol, Dave })
            board.TryApply(member.Id, member.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = id }, online, 2f);
        foreach (var member in online) board.DrainReadyAlerts(member.Id, 5f);
        var req = board.FindRequest(id);
        CoopInput Notify(params string[] to) => new CoopInput { Op = "notify", Id = id, Note = "합류",
            To = to.Length == 0 ? null : new List<string>(to) };
        List<CoopOpResult> Send(CoopMemberInfo from, float now, CoopNotifyContext ctx, params CoopInput[] ops)
        {
            var results = new List<CoopOpResult>();
            AICoopApply.ApplyBatch(board, from.Id, from.Name, ops, "keep", false, false, online, now, ResolveAlias,
                null, null, null, why => Program.Check(false, why), (op, res) => results.Add(res), notifyCtx: ctx);
            return results;
        }
        CoopProgressView Follow() => new CoopProgressView { GoalVerb = "follow", FollowingId = Bob.Id, Dist = 8 };
        CoopNotifyContext Following(CoopProgressView peer) => new CoopNotifyContext
            { Peers = new Dictionary<string, CoopProgressView> { [Alice.Id] = peer } };
        CoopNotifyContext Woken() => new CoopNotifyContext { InFlightNotifiedSenders =
            new Dictionary<string, HashSet<string>> { [id] = new HashSet<string> { Alice.Id } } };

        float before = req.LastActivityAt, updated = req.UpdatedAt;
        var quiet = Send(Bob, 6f, Following(Follow()), Notify())[0];
        Program.Check(quiet.Ok && quiet.DeliveredCount == 0 && quiet.FilteredFollowCount == 1
            && req.LastActivityAt == before && req.UpdatedAt == updated && !board.HasPendingAlertsFor(Alice.Id, id),
            "Smooth follow absorbs a partner report without extending escort activity");
        var all = Send(Bob, 7f, Following(Follow()), Notify(" ALL "))[0];
        Program.Check(all.DeliveredCount == 3 && board.DrainReadyAlerts(Alice.Id, 7f).Count == 1
            && board.DrainReadyAlerts(Carol.Id, 7f).Count == 1 && board.DrainReadyAlerts(Dave.Id, 7f).Count == 1
            && !board.HasPendingAlertsFor(Bob.Id, id), "All reaches every other participant immediately, including followers");
        var urgent = Following(Follow());
        urgent.UrgentTransition = true;
        Send(Bob, 8f, urgent, Notify());
        var alert = board.DrainReadyAlerts(Alice.Id, 8f);
        Send(Bob, 9f, Following(Follow()), Notify(Alice.Name));
        Program.Check(alert.Count == 1 && alert[0].Clone().Urgent && board.DrainReadyAlerts(Alice.Id, 9f).Count == 1,
            "Retreat and a single named recipient bypass follow and coalescing");
        foreach (var change in new Action<CoopProgressView>[] {
            p => p.Blocked = true, p => p.FollowBlocked = true, p => p.Wait = "hold", p => p.Wait = "held",
            p => p.Wait = "blocked", p => p.Wait = "paused", p => p.Wait = "down", p => p.Down = true,
            p => p.Dist = 41, p => { p.Wait = "combat"; p.Dist = 29; }, p => p.Dist = null, p => p.Unknown = true })
        {
            var peer = Follow();
            change(peer);
            Program.Check(!AICoopBoard.IsSmoothlyFollowing(peer, Bob.Id),
                $"Follow exception passes: {peer.Wait} dist={peer.Dist} blocked={peer.Blocked}/{peer.FollowBlocked} unknown={peer.Unknown}");
        }
        var boundary = Follow();
        boundary.Dist = 40;
        bool near = AICoopBoard.IsSmoothlyFollowing(boundary, Bob.Id);
        boundary.Wait = "combat";
        boundary.Dist = 28;
        Program.Check(near && AICoopBoard.IsSmoothlyFollowing(boundary, Bob.Id), "Follow distance boundaries are inclusive");

        Send(Bob, 10f, null, Notify(Carol.Name));
        Send(Carol, 10f, null, Notify());
        Send(Dave, 10f, null, Notify());
        Program.Check(board.DrainReadyAlerts(Carol.Id, 10f).Count == 1 && !board.HasReadyAlerts(Alice.Id, 10f)
            && board.DrainReadyAlerts(Alice.Id, 13.5f).Count == 2 && !board.HasPendingAlertsFor(Bob.Id, id)
            && !board.HasPendingAlertsFor(Dave.Id, id), "A third-party target does not count towards requester coalescing");
        foreach (var op in new[] { Notify(), Notify("all"), Notify(Alice.Name) })
        {
            var echo = Send(Bob, 14f, Woken(), op)[0];
            Program.Check(echo.Ok && echo.DeliveredCount == 0 && echo.SuppressedEchoCount > 0
                && req.LastActivityAt == 10f, "Unchanged reply to a notification is quietly absorbed");
        }
        Send(Bob, 15f, Woken(), Notify(Carol.Name));
        Send(Bob, 16f, null, Notify(Alice.Name));
        var late = Send(Bob, 90f, Woken(), Notify())[0];
        Program.Check(board.DrainReadyAlerts(Carol.Id, 15f).Count == 1 && board.DrainReadyAlerts(Alice.Id, 16f).Count == 1
            && late.SuppressedEchoCount == 1 && req.UpdatedAt == 16f, "Third-party and independent calls pass, late echo stays tied to its report");
        var changed = Woken();
        changed.GoalChanged = true;
        var pair = Send(Bob, 91f, changed, Notify(Carol.Name), Notify("all"));
        Program.Check(pair[0].DeliveredCount == 1 && pair[1].SuppressedEchoCount == 3
            && board.DrainReadyAlerts(Carol.Id, 91f).Count == 1 && !board.HasPendingAlertsFor(Alice.Id, id),
            "The first actual delivery consumes the transition for this request");
        changed = Woken();
        changed.GoalChanged = true;
        changed.Peers = Following(Follow()).Peers;
        pair = Send(Bob, 91.5f, changed, Notify(), Notify(Alice.Name));
        Program.Check(pair[0].FilteredFollowCount == 1 && pair[1].DeliveredCount == 1
            && board.DrainReadyAlerts(Alice.Id, 91.5f).Count == 1, "Filtering the first call leaves the transition for the named recipient");
        pair = Send(Alice, 92f, null, Notify(Bob.Name), Notify());
        Program.Check(pair[1].DeliveredCount == 2 && pair[1].SuppressedEchoCount == 1
            && board.DrainReadyAlerts(Bob.Id, 92f).Count == 1, "An overlapping second call queues only new recipients");
        board.DrainReadyAlerts(Carol.Id, 92f);
        board.DrainReadyAlerts(Dave.Id, 92f);

        var mixed = Send(Bob, 93f, Woken(), Notify(Alice.Name, Dave.Name))[0];
        Program.Check(mixed.SuppressedEchoCount == 1 && mixed.DeliveredCount == 1 && !board.HasPendingAlertsFor(Alice.Id, id)
            && board.DrainReadyAlerts(Dave.Id, 93f).Count == 1,
            "A named list drops only the original sender and reaches the third party immediately");
        var named = Send(Bob, 94f, null, Notify(Alice.Name, Carol.Name))[0];
        Program.Check(named.DeliveredCount == 2 && board.DrainReadyAlerts(Alice.Id, 94f).Count == 1
            && board.DrainReadyAlerts(Carol.Id, 94f).Count == 1, "Explicit multi-target calls never wait for other reports");

        online = Online(Alice, Bob, Carol);
        Send(Bob, 100f, null, Notify());
        bool waiting = !board.HasReadyAlerts(Alice.Id, 100f);
        Send(Carol, 101f, null, Notify());
        var ready = board.DrainReadyAlerts(Alice.Id, 101f);
        Program.Check(waiting && ready.Count == 2 && ready.TrueForAll(e => e.NotifyAt == 101f),
            "All online partners reported, releasing the group without waiting for an offline partner");
        foreach (bool retreat in new[] { false, true })
        {
            var ctx = Woken();
            ctx.GoalChanged = !retreat;
            ctx.UrgentTransition = retreat;
            Send(Bob, 110f, null, Notify());
            Send(Bob, 111f, ctx, Notify());
            Program.Check(board.DrainReadyAlerts(Alice.Id, 111f).Count == 2,
                "An actual transition releases earlier reports even with one sender");
        }
        online = Online(Alice, Bob);
        Send(Bob, 120f, null, Notify());
        Program.Check(board.DrainReadyAlerts(Alice.Id, 120f).Count == 1, "Two online participants deliver immediately");

        online = Online(Alice, Bob, Carol, Dave);
        Send(Bob, 130f, null, Notify());
        var window = board.CaptureSnapshot();
        foreach (var remaining in new[] { new[] { Alice.Id, Bob.Id }, new[] { Alice.Id } })
        {
            board.OnMemberLeft(Dave.Id, 131f, remaining);
            var released = board.DrainReadyAlerts(Alice.Id, 131f);
            Program.Check(released.Count == 2 && released.Exists(e => e.EventKind == "peer_left")
                && released.Exists(e => e.EventKind == "notified" && e.NotifyAt == 131f)
                && !board.HasPendingAlertsFor(Alice.Id, id), "Disconnect releases reports when no online partner still owes one");
            board.RestoreSnapshot(window);
        }
        board.OnMemberLeft(Dave.Id, 131f, new[] { Alice.Id, Bob.Id, Carol.Id });
        var firstLeave = board.DrainReadyAlerts(Alice.Id, 131f);
        Program.Check(firstLeave.Count == 1 && firstLeave[0].EventKind == "peer_left"
            && board.HasPendingAlertsFor(Alice.Id, id), "An outstanding online partner keeps the report window open");
        online = Online(Alice, Bob, Carol);
        board.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = id }, online, 132f);
        var lastLeave = board.DrainReadyAlerts(Alice.Id, 132f);
        Program.Check(lastLeave.Count == 2 && lastLeave.Exists(e => e.EventKind == "peer_left" && e.ActorId == Carol.Id)
            && lastLeave.Exists(e => e.EventKind == "notified" && e.ActorId == Bob.Id && e.NotifyAt == 132f)
            && !board.HasPendingAlertsFor(Alice.Id, id), "The final missing partner cancelling releases the report with peer_left");

        bool ChangedItem(string verb, string item, string nextItem) =>
            AICoopBoard.IsSetStepGoalChanged(verb, item, null, null, new PlanStep(verb, nextItem, 1), ResolveAlias);
        Program.Check(!ChangedItem("recover_grave", null, null) && !ChangedItem("hunt", "Slime", "Slime")
            && !ChangedItem("place", "Furnace", "Furnace"), "Reissuing an original step with no destination preserves its goal");
        Program.Check(ChangedItem("hunt", "Slime", "Caveling") && ChangedItem("clear_floor", "Wood", "CopperOre"),
            "Hunt and clear_floor distinguish item targets");

        bool Changed(string verb, string where, string next, string target) =>
            AICoopBoard.IsSetStepGoalChanged(verb, null, where, null, new PlanStep(next, null, 1, target), ResolveAlias);
        Program.Check(Changed("", "", "follow", "Gemini") && !Changed("follow", "Gemini", "follow", "제미나이")
            && Changed("follow", "Gemini", "follow", "Claude") && !Changed("goto", "tile:1,2", "goto", "tile:1,2")
            && Changed("goto", "tile:1,2", "goto", "tile:9,9") && Changed("goto", "tile:1,2", "home", null),
            "Set compares the actual verb, resolved follow target and destination");
    }

    static void CoopNoticeTrackerRules()
    {
        CoopView EscortView(string state, string myRole, CoopProgressView me, CoopProgressView peer)
        {
            var v = new CoopView { Id = "c1", Kind = "escort", State = state, ById = Alice.Id, ByName = Alice.Name, Role = myRole, What = "무덤 동행" };
            v.Progress.Add(me);
            v.Progress.Add(peer);
            return v;
        }
        CoopProgressView Row(string id, string who, string verb, string now, int? dist = null,
            string wait = "", string followingId = "", bool blocked = false, bool down = false, bool inBase = false)
            => new CoopProgressView
            {
                MemberId = id, Who = who, GoalVerb = verb, Now = now, Dist = dist,
                Wait = wait, FollowingId = followingId, Blocked = blocked, Down = down, InBase = inBase,
            };

        // 1) Action switches & blocked state produce 0 automatic notices (AI-driven notify handles these)
        var tr = new CoopNoticeTracker();
        var meHold = Row(Alice.Id, Alice.Name, "hold", "hold", wait: "hold");
        var b0 = tr.Refresh(Alice.Id, new List<CoopView> { EscortView("open", "requester", meHold, Row(Bob.Id, Bob.Name, "use", "use Potion", dist: 30)) });
        CoopNoticeTracker.Accept(b0);
        var bPrep = tr.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "maintain", "maintain repair", dist: 30)) });
        var bMove = tr.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "goto", "goto tile:50,-20", dist: 28)) });
        var bHome = tr.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "home", "home", dist: 25)) });
        var bBlocked = tr.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "goto", "goto tile:50,-20", dist: 25, wait: "held", blocked: true)) });
        var bHold = tr.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "hold", "hold", dist: 25, wait: "hold")) });
        bool noAutoProgressOrBlocked = b0.Count == 0 && bPrep.Count == 0 && bMove.Count == 0 && bHome.Count == 0 && bBlocked.Count == 0 && bHold.Count == 0;

        // 2) Proximity hysteresis (<=8 enter, >28 re-arm), already-near seed = 0
        var bNear1 = tr.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "hold", "hold", dist: 8, wait: "hold")) });
        bool nearEntered = bNear1.Count == 1 && bNear1.Notices[0].Kind == "near_arrival";
        CoopNoticeTracker.Accept(bNear1);
        var bMid20 = tr.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "hold", "hold", dist: 20, wait: "hold")) });
        var bMidBack = tr.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "hold", "hold", dist: 6, wait: "hold")) });
        var bBand = tr.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "hold", "hold", dist: 28, wait: "hold")) });
        var bReenterNoRearm = tr.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "hold", "hold", dist: 6, wait: "hold")) });
        var bExit = tr.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "hold", "hold", dist: 29, wait: "hold")) });
        var bReenterRearmed = tr.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "hold", "hold", dist: 7, wait: "hold")) });
        bool midBand20NoRearm = bMid20.Count == 0 && bMidBack.Count == 0;
        bool hystOk = nearEntered && midBand20NoRearm && bBand.Count == 0 && bReenterNoRearm.Count == 0 && bExit.Count == 0
            && bReenterRearmed.Count == 1 && bReenterRearmed.Notices[0].Kind == "near_arrival";

        var trSeedNear = new CoopNoticeTracker();
        var sn0 = trSeedNear.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "hold", "hold", dist: 4, wait: "hold")) });
        CoopNoticeTracker.Accept(sn0);
        var sn1 = trSeedNear.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "hold", "hold", dist: 5, wait: "hold")) });
        bool alreadyNearZero = sn0.Count == 0 && sn1.Count == 0;

        // 3) Near-arrival suppressors & precise waiting checks:
        bool CheckArrival(CoopProgressView meRow, CoopProgressView peerFar, CoopProgressView peerNear, int expectCount)
        {
            var t = new CoopNoticeTracker();
            CoopNoticeTracker.Accept(t.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meRow, peerFar) }));
            var res = t.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meRow, peerNear) });
            return res.Count == expectCount && (expectCount == 0 || res.Notices[0].Kind == "near_arrival");
        }
        bool followSupOk = CheckArrival(
            Row(Alice.Id, Alice.Name, "follow", "follow ChatGPT", followingId: Bob.Id),
            Row(Bob.Id, Bob.Name, "hold", "hold", dist: 30, wait: "hold"),
            Row(Bob.Id, Bob.Name, "recover_grave", "recover_grave tile:50,-20", dist: 6), 0);
        bool movingFollowerSupOk = CheckArrival(
            Row(Alice.Id, Alice.Name, "recover_grave", "recover_grave tile:50,-20"),
            Row(Bob.Id, Bob.Name, "follow", "follow Claude", dist: 30, followingId: Alice.Id),
            Row(Bob.Id, Bob.Name, "follow", "follow Claude", dist: 5, followingId: Alice.Id), 0);
        bool selfHoldItemSup = CheckArrival(
            Row(Alice.Id, Alice.Name, "hold", "hold Wood", wait: ""),
            Row(Bob.Id, Bob.Name, "goto", "goto tile:1,1", dist: 30),
            Row(Bob.Id, Bob.Name, "goto", "goto tile:1,1", dist: 5), 0);
        bool selfHeldPlanSup = CheckArrival(
            Row(Alice.Id, Alice.Name, "", "", wait: "held"),
            Row(Bob.Id, Bob.Name, "goto", "goto tile:1,1", dist: 30),
            Row(Bob.Id, Bob.Name, "goto", "goto tile:1,1", dist: 5), 0);
        bool selfHoldWaitOk = CheckArrival(
            Row(Alice.Id, Alice.Name, "hold", "hold", wait: "hold"),
            Row(Bob.Id, Bob.Name, "goto", "goto tile:1,1", dist: 30),
            Row(Bob.Id, Bob.Name, "goto", "goto tile:1,1", dist: 5), 1);
        bool selfIdleOk = CheckArrival(
            Row(Alice.Id, Alice.Name, "", "", wait: ""),
            Row(Bob.Id, Bob.Name, "follow", "follow Claude", dist: 30, followingId: Alice.Id),
            Row(Bob.Id, Bob.Name, "follow", "follow Claude", dist: 5, followingId: Alice.Id), 1);
        bool selfWorkSup = true;
        foreach (var v in new[] { "store", "farm", "craft", "maintain", "take", "cook" })
            selfWorkSup &= CheckArrival(
                Row(Alice.Id, Alice.Name, v, v),
                Row(Bob.Id, Bob.Name, "goto", "goto tile:1,1", dist: 30),
                Row(Bob.Id, Bob.Name, "goto", "goto tile:1,1", dist: 5), 0);
        bool selfWaitStateSup = true;
        foreach (var w in new[] { "combat", "paused", "blocked" })
            selfWaitStateSup &= CheckArrival(
                Row(Alice.Id, Alice.Name, "", "", wait: w),
                Row(Bob.Id, Bob.Name, "goto", "goto tile:1,1", dist: 30),
                Row(Bob.Id, Bob.Name, "goto", "goto tile:1,1", dist: 5), 0);
        bool peerPrepSup = true;
        foreach (var pv in new[] { "store", "take", "maintain", "craft", "cook", "farm" })
        {
            var tp = new CoopNoticeTracker();
            CoopNoticeTracker.Accept(tp.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, pv, pv, dist: 30)) }));
            var rEnter = tp.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, pv, pv, dist: 5)) });
            // Switching peer verb to hold while still near (dist 5) must not fire because IsNear is already true.
            var rSwitch = tp.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "hold", "hold", dist: 5, wait: "hold")) });
            peerPrepSup &= rEnter.Count == 0 && rSwitch.Count == 0;
        }

        // 4) Open -> Active race: accepted delivered with dist=30, peer arrives while still open, then becomes active -> near_arrival fires!
        var trRace = new CoopNoticeTracker();
        var r0 = trRace.Refresh(Alice.Id, new List<CoopView> { EscortView("open", "requester", meHold, Row(Bob.Id, Bob.Name, "maintain", "maintain repair", dist: 30)) });
        CoopNoticeTracker.Accept(r0);
        var rOpenMove = trRace.Refresh(Alice.Id, new List<CoopView> { EscortView("open", "requester", meHold, Row(Bob.Id, Bob.Name, "goto", "goto tile:50,-20", dist: 5)) });
        var rActive = trRace.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "goto", "goto tile:50,-20", dist: 5)) });
        bool openRaceOk = rOpenMove.Count == 0 && rActive.Count == 1 && rActive.Notices[0].Kind == "near_arrival";

        // 4b) Stale Accept race: in-flight report built at dist=30 must NOT roll back IsNear=true set while peer prepped inside <=8 tiles.
        var trStale = new CoopNoticeTracker();
        var sFar = trStale.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "goto", "goto tile:50,-20", dist: 30)) });
        // Before sFar is accepted, peer enters <=8 tiles while prepping (maintain) -> IsNear flips true, Version increments, suppressed.
        var sPrepIn = trStale.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "maintain", "maintain repair", dist: 5)) });
        // Stale sFar reply arrives now -> must not overwrite IsNear back to false.
        CoopNoticeTracker.Accept(sFar);
        // Peer switches to hold while still at dist=5 -> must NOT fire a spurious near_arrival.
        var sHoldStillNear = trStale.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "hold", "hold", dist: 5, wait: "hold")) });
        bool staleAcceptProtected = sFar.Count == 0 && sPrepIn.Count == 0 && sHoldStillNear.Count == 0;

        // 5) Down notice fires once and clears when alive again
        var trDown = new CoopNoticeTracker();
        CoopNoticeTracker.Accept(trDown.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "goto", "goto tile:50,-20", dist: 15)) }));
        var d1 = trDown.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "", "", dist: 15, wait: "down", down: true)) });
        CoopNoticeTracker.Accept(d1);
        var d2 = trDown.Refresh(Alice.Id, new List<CoopView> { EscortView("active", "requester", meHold, Row(Bob.Id, Bob.Name, "", "", dist: 15, wait: "down", down: true)) });
        bool downOk = d1.Count == 1 && d1.Notices[0].Kind == "down" && d2.Count == 0;

        // 6) Q1: partner-to-partner near_arrival is suppressed (0), while requester-partner near_arrival and partner-partner down still fire.
        var trQ1 = new CoopNoticeTracker();
        CoopView Partner3View(int distToReq, int distToPeer, bool peerDown = false)
        {
            var v = new CoopView { Id = "c1", Kind = "escort", State = "active", ById = Alice.Id, ByName = Alice.Name, Role = "partner", What = "3인 동행" };
            v.Progress.Add(Row(Alice.Id, Alice.Name, "goto", "goto tile:50,0", dist: distToReq));
            v.Progress.Add(Row(Bob.Id, Bob.Name, "hold", "hold", wait: "hold"));
            v.Progress.Add(Row(Carol.Id, Carol.Name, peerDown ? "" : "goto", peerDown ? "" : "goto tile:50,0", dist: distToPeer, wait: peerDown ? "down" : "", down: peerDown));
            return v;
        }
        CoopNoticeTracker.Accept(trQ1.Refresh(Bob.Id, new List<CoopView> { Partner3View(35, 35) }));
        var q1PeerNear = trQ1.Refresh(Bob.Id, new List<CoopView> { Partner3View(35, 4) });
        var q1PeerDown = trQ1.Refresh(Bob.Id, new List<CoopView> { Partner3View(35, 4, peerDown: true) });
        CoopNoticeTracker.Accept(q1PeerDown);
        var q1ReqNear = trQ1.Refresh(Bob.Id, new List<CoopView> { Partner3View(5, 4) });
        bool q1Ok = q1PeerNear.Count == 0
            && q1PeerDown.Count == 1 && q1PeerDown.Notices[0].Kind == "down" && q1PeerDown.Notices[0].ActorId == Carol.Id
            && q1ReqNear.Count == 1 && q1ReqNear.Notices[0].Kind == "near_arrival" && q1ReqNear.Notices[0].ActorId == Alice.Id;

        // 7) Straggle 10 cases: in-base proximity does not group, out-of-base <=20 groups, in-base/down resets,
        //    >28 non-troubled = 0, >28 troubled = 1 with Detail, recovery while undelivered clears Notice (keeps Grouped) so later >40 still fires,
        //    Accept settles 1x, <=20 re-arms, undelivered 409 retries, and Shown(..., deliveredAlerts) settles 1:1.
        var trStr = new CoopNoticeTracker();
        CoopView StrView(bool selfBase, bool peerBase, int dist, string peerWait = "", bool selfDown = false, bool peerDown = false)
            => EscortView("active", "requester",
                Row(Alice.Id, Alice.Name, "goto", "goto tile:90,0", down: selfDown, inBase: selfBase),
                Row(Bob.Id, Bob.Name, "follow", "follow Claude", dist: dist, wait: peerWait, down: peerDown, inBase: peerBase));
        // 7a) In-base <=20 does not earn Grouped; departing to 45 outside base -> 0
        CoopNoticeTracker.Accept(trStr.Refresh(Alice.Id, new List<CoopView> { StrView(true, true, 5) }));
        var stNoBaseGroup = trStr.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 45) });
        // 7b) Out-of-base <=20 earns Grouped; entering base resets Grouped -> later 45 outside base = 0
        CoopNoticeTracker.Accept(trStr.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 18) }));
        CoopNoticeTracker.Accept(trStr.Refresh(Alice.Id, new List<CoopView> { StrView(true, false, 18) }));
        var stAfterBaseReset = trStr.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 45) });
        // 7c) Out-of-base <=20 then Down resets Grouped -> later 45 = 0
        CoopNoticeTracker.Accept(trStr.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 18) }));
        CoopNoticeTracker.Accept(trStr.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 18, peerDown: true) }));
        var stAfterDownReset = trStr.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 45) });
        // 7d) Out-of-base <=20 -> dist 30 non-troubled = 0 -> dist 30 combat = 1 ("전투 중")
        CoopNoticeTracker.Accept(trStr.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 18) }));
        var st30Quiet = trStr.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 30) });
        var st30Combat = trStr.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 30, "combat") });
        // 7e) Undelivered combat ends at dist 30 -> Notice cleared, Grouped stays true -> later >40 still fires!
        var st30Recovered = trStr.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 30) });
        var st42First = trStr.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 42) });
        // 7f) Undelivered (409) retries on next tick; Accept settles 1x (no repeat at 48); <=20 re-arms for next >40 (or troubled >28)
        var st42Retry = trStr.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 44) });
        CoopNoticeTracker.Accept(st42Retry);
        var st48Settled = trStr.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 48) });
        CoopNoticeTracker.Accept(trStr.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 20) }));
        var stRearmedBlocked = trStr.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 31, "blocked") });
        // 7h) Transient recovery while in-flight before Accept: Accept must still settle the occurrence so re-drifting without <=20 rejoin does NOT repeat.
        var trInFlight = new CoopNoticeTracker();
        CoopNoticeTracker.Accept(trInFlight.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 18) }));
        var stSentCombat = trInFlight.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 30, "combat") });
        var stMidRecover = trInFlight.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 30) });
        CoopNoticeTracker.Accept(stSentCombat);
        var stNoRepeatCombat = trInFlight.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 30, "combat") });
        var stNoRepeatFar = trInFlight.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 45) });
        CoopNoticeTracker.Accept(trInFlight.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 19) }));
        var stAfterRejoin = trInFlight.Refresh(Alice.Id, new List<CoopView> { StrView(false, false, 45) });
        bool transientRecoverSettledOk = stSentCombat.Count == 1 && stMidRecover.Count == 0
            && stNoRepeatCombat.Count == 0 && stNoRepeatFar.Count == 0 && stAfterRejoin.Count == 1;
        // 7g) Shown(..., deliveredAlerts) 1:1 filter: only notices matching delivered progress alerts are settled
        var vTwo = new CoopView { Id = "c1", Kind = "escort", State = "active", ById = Alice.Id, ByName = Alice.Name, Role = "requester", What = "동행" };
        vTwo.Progress.Add(Row(Alice.Id, Alice.Name, "goto", "goto tile:90,0"));
        vTwo.Progress.Add(Row(Bob.Id, Bob.Name, "", "", dist: 15, wait: "down", down: true));
        vTwo.Progress.Add(Row(Carol.Id, Carol.Name, "follow", "follow Claude", dist: 15));
        var trShown = new CoopNoticeTracker();
        CoopNoticeTracker.Accept(trShown.Refresh(Alice.Id, new List<CoopView>
        {
            new CoopView { Id = "c1", Kind = "escort", State = "active", ById = Alice.Id, ByName = Alice.Name, Role = "requester", What = "동행",
                Progress = { Row(Alice.Id, Alice.Name, "goto", "goto tile:90,0"), Row(Bob.Id, Bob.Name, "follow", "follow Claude", dist: 15), Row(Carol.Id, Carol.Name, "follow", "follow Claude", dist: 15) } }
        }));
        vTwo.Progress[2] = Row(Carol.Id, Carol.Name, "follow", "follow Claude", dist: 45);
        var bTwo = trShown.Refresh(Alice.Id, new List<CoopView> { vTwo });
        var deliveredOnlyDown = new List<CoopAlertEvent>
        {
            new CoopAlertEvent { RequestId = "c1", EventKind = "progress", NoticeKind = "down", ActorId = Bob.Id }
        };
        var filtered = CoopNoticeTracker.Shown(bTwo, new HashSet<string> { "c1" }, deliveredOnlyDown);
        CoopNoticeTracker.Accept(filtered);
        var bRemain = trShown.Refresh(Alice.Id, new List<CoopView> { vTwo });
        bool shownFilterOk = bTwo.Count == 2 && bTwo.Notices[0].Kind == "down" && bTwo.Notices[1].Kind == "straggle"
            && filtered.Count == 1 && filtered.Notices[0].Kind == "down"
            && bRemain.Count == 1 && bRemain.Notices[0].Kind == "straggle" && bRemain.Notices[0].ActorId == Carol.Id;
        bool straggleOk = stNoBaseGroup.Count == 0 && stAfterBaseReset.Count == 0 && stAfterDownReset.Count == 0
            && st30Quiet.Count == 0
            && st30Combat.Count == 1 && st30Combat.Notices[0].Kind == "straggle" && st30Combat.Notices[0].Dist == 30 && st30Combat.Notices[0].Detail == "전투 중"
            && st30Recovered.Count == 0
            && st42First.Count == 1 && st42First.Notices[0].Kind == "straggle" && st42First.Notices[0].Dist == 42 && st42First.Notices[0].Detail == ""
            && st42Retry.Count == 1 && st42Retry.Notices[0].Dist == 44
            && st48Settled.Count == 0
            && stRearmedBlocked.Count == 1 && stRearmedBlocked.Notices[0].Detail == "막힘"
            && transientRecoverSettledOk
            && shownFilterOk;

        Program.Check(noAutoProgressOrBlocked && hystOk && alreadyNearZero && followSupOk && movingFollowerSupOk
            && selfHoldItemSup && selfHeldPlanSup && selfHoldWaitOk && selfIdleOk && selfWorkSup && selfWaitStateSup && peerPrepSup
            && openRaceOk && staleAcceptProtected && downOk && q1Ok && straggleOk,
            $"COOP-5b CoopNoticeTracker rules: noAuto={noAutoProgressOrBlocked} hyst={hystOk} nearSeed={alreadyNearZero} followSup={followSupOk} moveSup={movingFollowerSupOk} holdItem={selfHoldItemSup} heldPlan={selfHeldPlanSup} holdWait={selfHoldWaitOk} idle={selfIdleOk} work={selfWorkSup} waitSt={selfWaitStateSup} peerPrep={peerPrepSup} race={openRaceOk} staleAccept={staleAcceptProtected} down={downOk} q1={q1Ok} straggle={straggleOk}");
    }

    static void CoalesceWindowVsImmediate()
    {
        var board = new AICoopBoard();
        var online3 = Online(Alice, Bob, Carol);

        // Multi-peer broadcast: Bob proposes at t=10 -> NotifyAt = 13.5f (coalesced)
        var r1 = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "탐험" }, online3, 10f);
        board.DrainReadyAlerts(Bob.Id, 10f);
        board.DrainReadyAlerts(Carol.Id, 10f);
        board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = r1.RequestId, Note = "잠시 뒤" }, online3, 10f);
        bool delayedBefore35 = !board.HasReadyAlerts(Alice.Id, 13.4f) && board.HasReadyAlerts(Alice.Id, 13.5f);

        // Carol also responds at t=11 (all invited online responded) -> BOTH coalesced alerts advance to immediate t=11!
        board.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Decline, RequestId = r1.RequestId, Note = "패스" }, online3, 11f);
        var allRespImmediate = board.DrainReadyAlerts(Alice.Id, 11f);
        bool allRespondedAdvances = delayedBefore35 && allRespImmediate.Count == 2;

        // Multi-peer broadcast (3 invited peers): Bob at t=10 -> 13.5f; Carol at t=12 REUSES 13.5f (no window push-back!)
        var boardShare = new AICoopBoard();
        var online4 = Online(Alice, Bob, Carol, Dave);
        var rShare = boardShare.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "합치기 창 공유" }, online4, 10f);
        boardShare.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = rShare.RequestId, Note = "잠시만" }, online4, 10f);
        boardShare.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Decline, RequestId = rShare.RequestId, Note = "바쁨" }, online4, 12f);
        bool sharedWindowOk = !boardShare.HasReadyAlerts(Alice.Id, 13.4f)
            && boardShare.DrainReadyAlerts(Alice.Id, 13.5f).Count == 2;

        // Multi-peer Escort accept -> 0s immediate Active; duplicate Partner accept rejected with 0 extra alerts
        var board2 = new AICoopBoard();
        var r2 = board2.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤" }, online3, 20f);
        board2.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = r2.RequestId }, online3, 21f);
        bool escortAcceptImmediate = board2.DrainReadyAlerts(Alice.Id, 21f).Count == 1
            && board2.FindRequest(r2.RequestId).State == CoopState.Active;
        var dupPartner = board2.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = r2.RequestId }, online3, 21.5f);
        bool dupPartnerNoWake = !dupPartner.Ok && board2.DrainReadyAlerts(Alice.Id, 21.5f).Count == 0;

        // PlanInbox priority: coop_update is priority 1 and never overwrites goal_done / plan_done / retry
        var inbox = new PlanInbox();
        inbox.Put(new PlanTrigger("goal_done"));
        inbox.Put(new PlanTrigger("coop_update"));
        bool inboxLowPrioOk = PlanInbox.Priority("coop_update") == 1 && inbox.Pending.Kind == "goal_done";

        // 1:1 targeted open -> propose/decline is 0s immediate
        var board3 = new AICoopBoard();
        var r3 = board3.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open,
            Kind = CoopKind.Help,
            What = "구리 1개",
            ToIds = new List<string> { Bob.Id },
        }, online3, 30f);
        board3.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = r3.RequestId, Note = "잠시만" }, online3, 31f);
        bool oneToOneImmediate = board3.DrainReadyAlerts(Alice.Id, 31f).Count == 1;

        // mid-join accept & done are 0s immediate
        board2.DrainReadyAlerts(Bob.Id, 22f);
        board2.DrainReadyAlerts(Carol.Id, 22f);
        board2.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = r2.RequestId }, online3, 22f);
        bool midJoinImmediate = board2.DrainReadyAlerts(Alice.Id, 22f).Count == 1 && board2.DrainReadyAlerts(Bob.Id, 22f).Count == 1;
        board2.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Done, RequestId = r2.RequestId }, online3, 23f);
        bool doneImmediate = board2.DrainReadyAlerts(Bob.Id, 23f).Count == 1 && board2.DrainReadyAlerts(Carol.Id, 23f).Count == 1;

        Program.Check(allRespondedAdvances && sharedWindowOk && escortAcceptImmediate && dupPartnerNoWake && inboxLowPrioOk && oneToOneImmediate && midJoinImmediate && doneImmediate,
            $"COOP-6 coalesce 3.5s vs 0s immediate: allResp={allRespondedAdvances} sharedWin={sharedWindowOk} escAcc={escortAcceptImmediate} dupPartner={dupPartnerNoWake} prio1={inboxLowPrioOk} oneToOne={oneToOneImmediate} midJoin={midJoinImmediate} done={doneImmediate}");
    }

    static void WaitActorReplyAndTimeout()
    {
        var board = new AICoopBoard();
        var online2 = Online(Alice, Bob);

        // Escort grave auto-complete -> 10s WaitActorReply released only when timelineSeqAtGather >= DoneSeq
        var openEsc = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open,
            Kind = CoopKind.Escort,
            What = "무덤 회수",
            HasGraveLink = true,
            GraveX = 20,
            GraveY = -5,
        }, online2, 10f);
        board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = openEsc.RequestId }, online2, 11f);
        board.DrainReadyAlerts(Bob.Id, 12f);

        Program.Check(board.IsActiveEscortGrave(Alice.Id, 21, -4) && !board.IsActiveEscortGrave(Alice.Id, 40, -4) && !board.IsActiveEscortGrave(Bob.Id, 21, -4),
            "escort grave: only the requester's linked grave of an active escort");
        int doneCount = board.OnGraveOpened(Alice.Id, 21, -4, 20f, doneSeq: 50);
        Program.Check(!board.IsActiveEscortGrave(Alice.Id, 21, -4), "escort grave: a finished escort links no grave");
        bool heldBeforeSeq = doneCount == 1 && board.FindRequest(openEsc.RequestId).State == CoopState.Done
            && !board.HasReadyAlerts(Bob.Id, 22f);
        int tooEarly = board.ReleaseWaitingReply(Alice.Id, timelineSeqAtGather: 49, now: 22f);
        bool stillHeld = tooEarly == 0 && !board.HasReadyAlerts(Bob.Id, 22f);
        int released = board.ReleaseWaitingReply(Alice.Id, timelineSeqAtGather: 50, now: 23f);
        var bobAlerts = board.DrainReadyAlerts(Bob.Id, 23f);
        bool releasedOk = released == 1 && bobAlerts.Count == 1 && bobAlerts[0].EventKind == "done";

        // 10s timeout fallback when actor never replies (Help item delivery)
        var board2 = new AICoopBoard();
        var openHelp = board2.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open,
            Kind = CoopKind.Help,
            What = "구리 1개",
            Item = "CopperOre",
            Count = 1,
        }, online2, 10f);
        board2.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = openHelp.RequestId }, online2, 11f);
        board2.DrainReadyAlerts(Alice.Id, 11f);
        int delDone = board2.OnItemDelivered(Bob.Id, Bob.Name, Alice.Id, "CopperOre", 1, 20f, doneSeq: 60);
        bool timeoutFallbackOk = delDone == 1
            && !board2.HasReadyAlerts(Alice.Id, 29.9f)
            && board2.DrainReadyAlerts(Alice.Id, 30f).Count == 1;

        Program.Check(heldBeforeSeq && stillHeld && releasedOk && timeoutFallbackOk,
            $"COOP-7 WaitActorReply & 10s fallback: held={heldBeforeSeq} seqGuard={stillHeld} released={releasedOk} fallback10s={timeoutFallbackOk}");
    }

    static void SafeguardsExpiryAndMemberLeft()
    {
        var online3 = Online(Alice, Bob, Carol);

        // 1) 2-round negotiate cap, 1 open/active per requester, 30s post-close cooldown, closed rejects all ops with 0 extra alerts
        var board = new AICoopBoard();
        var r1 = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "첫 요청" }, online3, 10f);
        var secondOpenBlocked = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "중복" }, online3, 11f);
        var p1 = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = r1.RequestId, Note = "1차" }, online3, 12f);
        var p2 = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = r1.RequestId, ToIds = new List<string> { Bob.Id }, Note = "2차" }, online3, 13f);
        var p3 = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = r1.RequestId, Note = "3차 초과" }, online3, 14f);
        board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = r1.RequestId }, online3, 20f);
        board.DrainReadyAlerts(Alice.Id, 25f);
        board.DrainReadyAlerts(Bob.Id, 25f);
        board.DrainReadyAlerts(Carol.Id, 25f);

        // Closed request rejects all ops with 0 alerts
        var cAcc = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = r1.RequestId }, online3, 25f);
        var cProp = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = r1.RequestId, Note = "x" }, online3, 25f);
        var cDec = board.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Decline, RequestId = r1.RequestId }, online3, 25f);
        var cDone = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Done, RequestId = r1.RequestId }, online3, 25f);
        var cCancel = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = r1.RequestId }, online3, 25f);
        var cNotify = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Notify, RequestId = r1.RequestId, Note = "닫힘" }, online3, 25f);
        bool closedZeroWakes = !cAcc.Ok && !cProp.Ok && !cDec.Ok && !cDone.Ok && !cCancel.Ok && !cNotify.Ok
            && !board.HasReadyAlerts(Alice.Id, 100f) && !board.HasReadyAlerts(Bob.Id, 100f) && !board.HasReadyAlerts(Carol.Id, 100f);

        // 30s post-close cooldown (closed at 20f -> blocked at 49.9f, allowed at 50f)
        var cdBlocked = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "이른 재요청" }, online3, 49.9f);
        var cdAllowed = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "쿨타임 후" }, online3, 50f);
        bool capsAndCooldownOk = r1.Ok && !secondOpenBlocked.Ok && p1.Ok && p2.Ok && !p3.Ok && !cdBlocked.Ok && cdAllowed.Ok;

        // 2) Expiry: 180s idle Open, 300s total Open, 600s Active, 60s closed display pruning (alerts preserved!)
        var bExp = new AICoopBoard();
        var eIdle = bExp.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "유휴 만료" }, online3, 0f);
        bExp.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = eIdle.RequestId, Note = "대기" }, online3, 10f);
        bExp.DrainReadyAlerts(Alice.Id, 20f);
        bExp.DrainReadyAlerts(Bob.Id, 20f);
        bExp.TickExpire(189.9f);
        bool notYetIdle = bExp.FindRequest(eIdle.RequestId).State == CoopState.Open;
        bExp.TickExpire(190f);
        bool idleExpired = notYetIdle && bExp.FindRequest(eIdle.RequestId).State == CoopState.Expired
            && bExp.HasReadyAlerts(Alice.Id, 190f) && bExp.HasReadyAlerts(Bob.Id, 190f);

        // Closed display pruned after 60s, while pending alerts survive undrained
        bExp.TickExpire(251f);
        bool prunedDisplayKeptAlert = bExp.FindRequest(eIdle.RequestId) == null
            && bExp.SnapshotFor(Alice.Id, 251f).Count == 0
            && bExp.DrainReadyAlerts(Alice.Id, 251f).Count == 1;

        var bTot = new AICoopBoard();
        var eTot = bTot.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "총 300초 만료" }, online3, 0f);
        bTot.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = eTot.RequestId, Note = "1" }, online3, 150f);
        bTot.TickExpire(299.9f);
        bool notYetTot = bTot.FindRequest(eTot.RequestId).State == CoopState.Open;
        bTot.TickExpire(300f);
        bool totalExpired = notYetTot && bTot.FindRequest(eTot.RequestId).State == CoopState.Expired
            && bTot.FindRequest(eTot.RequestId).CloseReason == "모집 시간 만료";

        var bAct = new AICoopBoard();
        var eAct = bAct.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "10분 만료" }, online3, 0f);
        bAct.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = eAct.RequestId }, online3, 10f);
        bAct.DrainReadyAlerts(Alice.Id, 20f);
        bAct.DrainReadyAlerts(Bob.Id, 20f);
        bAct.TickExpire(609.9f);
        bool notYetAct = bAct.FindRequest(eAct.RequestId).State == CoopState.Active;
        bAct.TickExpire(610f);
        bool activeExpired = notYetAct && bAct.FindRequest(eAct.RequestId).State == CoopState.Expired
            && bAct.DrainReadyAlerts(Alice.Id, 610f).Count == 1 && bAct.DrainReadyAlerts(Bob.Id, 610f).Count == 1;

        // 3) ID-based OnMemberLeft & Clear()
        var bLeft = new AICoopBoard();
        var l1 = bLeft.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "요청자 퇴장" }, online3, 0f);
        bLeft.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = l1.RequestId }, online3, 1f);
        var l2 = bLeft.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "파트너 퇴장" }, online3, 2f);
        bLeft.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = l2.RequestId }, online3, 3f);
        bLeft.DrainReadyAlerts(Bob.Id, 5f);
        bLeft.DrainReadyAlerts(Carol.Id, 5f);
        bLeft.OnMemberLeft(Alice.Id, 10f);
        bool memberLeftOk = bLeft.FindRequest(l1.RequestId).State == CoopState.Cancelled
            && bLeft.FindRequest(l2.RequestId).State == CoopState.Cancelled
            && bLeft.DrainReadyAlerts(Bob.Id, 10f).Count == 1
            && bLeft.DrainReadyAlerts(Carol.Id, 10f).Count == 1
            && !bLeft.HasReadyAlerts(Alice.Id, 10f);

        bLeft.Clear();
        var afterClear = bLeft.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = new string('a', 99) + "😀😀" }, online3, 0f);
        var clearedReq = bLeft.FindRequest(afterClear.RequestId);
        bool surrogateCapOk = clearedReq != null && clearedReq.What.Length == 101 && clearedReq.What.EndsWith("😀", StringComparison.Ordinal);
        bool clearOk = afterClear.Ok && afterClear.RequestId == "c1" && bLeft.Requests.Count == 1 && surrogateCapOk;

        Program.Check(capsAndCooldownOk && closedZeroWakes && idleExpired && prunedDisplayKeptAlert && totalExpired && activeExpired && memberLeftOk && clearOk,
            $"COOP-8 safeguards, expiry & memberLeft: caps={capsAndCooldownOk} closed0={closedZeroWakes} idle={idleExpired} prune={prunedDisplayKeptAlert} tot300={totalExpired} act600={activeExpired} left={memberLeftOk} clear={clearOk}");
    }

    static void ProtocolCoopAndFollowWhere()
    {
        // Single coop object + follow.where
        var r1 = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"set\",\"for\":{\"report\":1,\"goal_rev\":0},"
            + "\"goal\":{\"do\":\"follow\",\"where\":\"Claude\"},"
            + "\"coop\":{\"op\":\"open\",\"kind\":\"escort\",\"what\":\"무덤 동행\",\"to\":\"Claude\",\"need\":2},"
            + "\"say\":\"같이 가자\",\"why\":\"동행\"}}");
        bool singleOk = r1.Parsed && r1.Answer != null && r1.Answer.HasGoal
            && r1.Answer.GoalDo == "follow" && r1.Answer.GoalWhere == "Claude"
            && r1.Answer.Coop != null && r1.Answer.Coop.Count == 1
            && !r1.Answer.Coop[0].Invalid
            && r1.Answer.Coop[0].Op == "open" && r1.Answer.Coop[0].Kind == "escort"
            && r1.Answer.Coop[0].Need == 2
            && r1.Answer.Coop[0].To != null && r1.Answer.Coop[0].To.Count == 1 && r1.Answer.Coop[0].To[0] == "Claude";

        // 2-item array with string vs array `to`, plus 3rd overflow marked Invalid, plus plan follow.where
        var r2 = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"set\",\"for\":{\"report\":2,\"goal_rev\":1},"
            + "\"plan\":[{\"do\":\"follow\",\"where\":\"ChatGPT\"}],"
            + "\"coop\":[{\"op\":\"notify\",\"id\":\"c1\",\"note\":\"출발\",\"to\":[\"Claude\",\"Grok\"]},{\"op\":\"decline\",\"id\":\"c2\",\"note\":\"바쁨\"},{\"op\":\"done\",\"id\":\"c3\"}]}}");
        bool arrayOk = r2.Parsed && r2.Answer != null
            && r2.Answer.Plan != null && r2.Answer.Plan.Count == 1 && r2.Answer.Plan[0].Do == "follow" && r2.Answer.Plan[0].Where == "ChatGPT"
            && r2.Answer.Coop != null && r2.Answer.Coop.Count == 3
            && !r2.Answer.Coop[0].Invalid && r2.Answer.Coop[0].To != null && r2.Answer.Coop[0].To.Count == 2
            && r2.Answer.Coop[0].To[0] == "Claude" && r2.Answer.Coop[0].To[1] == "Grok"
            && !r2.Answer.Coop[1].Invalid && r2.Answer.Coop[1].Op == "decline" && r2.Answer.Coop[1].Note == "바쁨"
            && r2.Answer.Coop[2].Invalid;

        // Invalid entries: empty to array, non-positive count
        var rBad = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"keep\",\"for\":{\"report\":3,\"goal_rev\":1},"
            + "\"coop\":[{\"op\":\"open\",\"kind\":\"help\",\"what\":\"x\",\"to\":[]},{\"op\":\"open\",\"kind\":\"help\",\"what\":\"y\",\"count\":0}]}}");
        bool badOk = rBad.Answer != null && rBad.Answer.Coop != null && rBad.Answer.Coop.Count == 2
            && rBad.Answer.Coop[0].Invalid
            && rBad.Answer.Coop[1].Count == -2;

        Program.Check(singleOk && arrayOk && badOk,
            $"COOP-9 AIPlanProtocol coop & follow.where: single={singleOk} array={arrayOk} bad={badOk}");
    }

    static void CoopParticipantViews()
    {
        var board = new AICoopBoard();
        var online = Online(Alice, Bob, Carol, Dave);
        string id = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
            { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "탐험", Need = 1 }, online, 0f).RequestId;
        board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = id }, online, 1f);
        board.DrainReadyAlerts(Carol.Id, 2f);
        var carolView = board.SnapshotFor(Carol.Id, 4f)[0];
        var observer = board.SnapshotFor(Dave.Id, 4f)[0];
        bool roles = board.SnapshotFor(Bob.Id, 2f)[0].Role == "partner"
            && board.SnapshotFor(Alice.Id, 4f)[0].Role == "requester"
            && carolView.Role == "" && observer.Role == "" && !board.HasReadyAlerts(Carol.Id, 4f)
            && carolView.Progress.Count == 0 && observer.Progress.Count == 0;
        for (int i = 0; i < 5; i++)
        {
            var extra = new CoopMemberInfo("extra" + i, "Helper" + i);
            online.Add(extra);
            board.TryApply(extra.Id, extra.Name, new CoopOpRequest
                { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "도움" }, online, 5f + i);
        }
        var views = board.SnapshotFor(Bob.Id, 10f);
        var first = views[0];
        bool priority = views.Count == 4 && first.Id == id && first.Role == "partner";
        const string name = "Bob\"\\";
        first.Priority = true;
        first.Progress.Add(new CoopProgressView { Who = Alice.Name, At = "tile:10,-5", Dist = 14, Now = "hold", Wait = "hold", Next = new List<string>() });
        first.Progress.Add(new CoopProgressView
        {
            MemberId = "secret-id", Who = name, Now = "goto tile:50,-20", Next = new List<string> { "수리", "follow \"Claude\"" },
            Blocked = true, MoreSteps = true,
        });
        first.Progress.Add(new CoopProgressView { Who = "확인 중", Unknown = true });
        first.What = new string('가', AIReportStock.CoopBudgetChars);
        var facts = new ReportStockFacts { Team = new TeamFacts(coop: views) };
        var result = AIReportStock.RenderTeam(facts, AIReportStock.Esc, out var error);
        var root = (Dictionary<string, object>)ExpJson.Parse("{" + result.Json + "}");
        var team = (Dictionary<string, object>)root["team"];
        var array = (List<object>)team["coop"];
        var row = (Dictionary<string, object>)array[0];
        var progress = (List<object>)row["progress"];
        var owner = (Dictionary<string, object>)progress[0];
        var peerRow = (Dictionary<string, object>)progress[1];
        var unknown = (Dictionary<string, object>)progress[2];
        bool wire = error == null && array.Count == 1 && result.CoopShown.Count == 1 && result.CoopShown.Contains(id)
            && (string)row["role"] == "partner" && !row.ContainsKey("joined") && !row.ContainsKey("waiting_for")
            && (string)owner["at"] == "tile:10,-5" && Convert.ToInt32(owner["dist"]) == 14
            && (string)owner["wait"] == "hold" && ((List<object>)owner["next"]).Count == 0 && !owner.ContainsKey("follow")
            && (string)peerRow["who"] == name && (string)peerRow["now"] == "goto tile:50,-20"
            && (string)((List<object>)peerRow["next"])[1] == "follow \"Claude\"" && !peerRow.ContainsKey("joined") && !peerRow.ContainsKey("follow")
            && (bool)peerRow["blocked"] && (bool)peerRow["more"] && !unknown.ContainsKey("next")
            && !result.Json.Contains("secret-id") && !result.Json.Contains("priority");
        var failed = AIReportStock.RenderTeam(facts, s => s == views[1].Id ? throw new InvalidOperationException() : s, out error);
        bool failedSafe = error != null && !failed.Succeeded && failed.CoopShown == null;
        Program.Check(roles && priority && wire && failedSafe,
            $"COOP views roles={roles} priority={priority} progress={wire} renderFailure={failedSafe}");

        var two = new List<CoopView>();
        for (int i = 0; i < 2; i++)
        {
            var v = new CoopView { Id="c"+i, ByName="Gemini", Role="partner", Kind="escort", State="active", What="동행" };
            v.Progress.Add(new CoopProgressView { Who="Claude", Now=new string('a',450) });
            two.Add(v);
        }
        var compact = AIReportStock.RenderCoopWithIds(two, AIReportStock.Esc);
        Program.Check(compact.Json.Length <= AIReportStock.CoopBudgetChars && compact.Json.Contains("\"id\":\"c1\"")
            && compact.Json.Contains("\"summary\":true") && compact.Ids.Count==1 && compact.Ids[0]=="c0",
            "COOP second assignment fits as summary without acknowledging its details");

        // 4-member full escort + 2nd assignment summary fit within CoopBudgetChars = 1000
        var fourFull = new CoopView { Id = "c1", Kind = "escort", State = "active", ById = Alice.Id, ByName = Alice.Name, Role = "partner", What = "보스 동행" };
        fourFull.Progress.Add(new CoopProgressView { Who = "Claude", At = "tile:50,-20", Dist = 12, Now = "goto tile:80,-20", Next = new List<string> { "hunt SlimeBoss" } });
        fourFull.Progress.Add(new CoopProgressView { Who = "ChatGPT", Now = "follow Claude" });
        fourFull.Progress.Add(new CoopProgressView { Who = "Gemini", At = "tile:48,-18", Dist = 4, Now = "follow Claude", Wait = "combat" });
        fourFull.Progress.Add(new CoopProgressView { Who = "Grok", At = "tile:45,-15", Dist = 8, Now = "follow Claude" });
        var secondReq = new CoopView { Id = "c2", Kind = "help", State = "open", ById = Dave.Id, ByName = Dave.Name, Role = "", What = "구리 5개", Item = "CopperOre", Count = 5, Need = 1 };
        var fourFit = AIReportStock.RenderCoopWithIds(new List<CoopView> { fourFull, secondReq }, AIReportStock.Esc);
        Program.Check(AIReportStock.CoopBudgetChars == 1000 && fourFit.Json.Length <= AIReportStock.CoopBudgetChars
            && fourFit.Ids.Count == 2 && fourFit.Json.Contains("Grok") && fourFit.Json.Contains("c2"),
            "COOP budget 1000 fits 4-member full escort progress plus second request");
    }

    static void RenderingTeamStockAndFourZone()
    {
        var board = new AICoopBoard();
        var online4 = Online(Alice, Bob, Carol, Dave);
        board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "동쪽 무덤 동행", Where = "tile:10,20" }, online4, 10f);
        board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "수프 2개", Item = "CookedSoup", Count = 2 }, online4, 11f);
        var snap = board.SnapshotFor(Carol.Id, 20f, NameOf);

        // AIShareBoard.HasTeam & RenderTeamJson
        var emptyTeam = new TeamFacts();
        var coopOnlyTeam = new TeamFacts(coop: snap);
        string emptyJson = AIShareBoard.RenderTeamJson(emptyTeam, AIReportStock.Esc);
        string coopTeamJson = AIShareBoard.RenderTeamJson(coopOnlyTeam, AIReportStock.Esc);
        bool teamOk = !AIShareBoard.HasTeam(emptyTeam)
            && AIShareBoard.HasTeam(coopOnlyTeam)
            && !emptyJson.Contains("\"coop\"")
            && coopTeamJson.Contains("\"coop\":[") && coopTeamJson.Contains("동쪽 무덤 동행");

        // AIReportStock.RenderCoopArrayJson: null when empty; respects 4-item & ~600-char budget
        string nullEmpty = AIReportStock.RenderCoopArrayJson(new List<CoopView>(), AIReportStock.Esc);
        var many = new List<CoopView>();
        for (int i = 1; i <= 6; i++)
        {
            many.Add(new CoopView
            {
                Id = "c" + i,
                Kind = "help",
                State = "open",
                ByName = "Claude",
                What = new string('가', 80),
                Item = "CookedSoup",
                Count = 2,
                Need = 1,
                AgeSeconds = i,
            });
        }
        string budgetedJson = AIReportStock.RenderCoopArrayJson(many, AIReportStock.Esc);
        var parsedArr = ExpJson.Parse(budgetedJson) as List<object>;
        string fourItemJson = AIReportStock.RenderCoopArrayJson(many, AIReportStock.Esc, maxItems: 4, maxChars: 5000);
        var parsedFour = ExpJson.Parse(fourItemJson) as List<object>;
        bool stockOk = nullEmpty == null
            && parsedArr != null && parsedArr.Count >= 1 && parsedArr.Count < 6 && budgetedJson.Length <= AIReportStock.CoopBudgetChars
            && parsedFour != null && parsedFour.Count == 4;

        // AIReportFourZone timeline coop_event sorted by seq
        var res = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "coop_update",
            Unix = 1000,
            NowT = 50f,
            Stock = new ReportStockFacts { Team = coopOnlyTeam },
            Events = new ReportEventsFacts(
                new[]
                {
                    new EventRecord(EventKind.CombatEvent, unix: 995, seq: 2, subKind: (int)CombatEventKind.BossFled, payload: new BossFledPayload("SlimeBoss"), timelineSeq: 20),
                },
                0, 0),
            CoopAlerts = new List<CoopAlertEvent>
            {
                new CoopAlertEvent { RequestId = "c2", Text = "나중 협력 이벤트", CreatedAt = 48f, TimelineSeq = 30 },
                new CoopAlertEvent { RequestId = "c1", Text = "먼저 협력 이벤트", CreatedAt = 40f, TimelineSeq = 10 },
            },
        });
        var root = ExpJson.Parse(res.ReportJson) as Dictionary<string, object>;
        var tl = root != null && root.TryGetValue("timeline", out var tlv) ? tlv as List<object> : null;
        bool fourZoneOk = tl != null && tl.Count == 3
            && ExpJson.GetS(tl[0] as Dictionary<string, object>, "kind") == "coop_event"
            && ExpJson.GetS(tl[0] as Dictionary<string, object>, "id") == "c1"
            && ExpJson.GetS(tl[1] as Dictionary<string, object>, "kind") == "event"
            && ExpJson.GetS(tl[2] as Dictionary<string, object>, "kind") == "coop_event"
            && ExpJson.GetS(tl[2] as Dictionary<string, object>, "id") == "c2"
            && res.ReportJson.Contains("\"trigger\":\"coop_update\"")
            && res.ReportJson.Contains("\"coop\":[");

        Program.Check(teamOk && stockOk && fourZoneOk,
            $"COOP-10 rendering team/stock/fourZone: team={teamOk} stock={stockOk} fourZone={fourZoneOk}");
    }

    static void EscortImmediateStartMidJoinAndCanAcceptMore()
    {
        var board = new AICoopBoard();
        var online4 = Online(Alice, Bob, Carol, Dave);

        // Escort with omitted need -> Need=0 (unlimited online invited peers); first accept -> Active + StartedAt; Carol & Dave mid-join
        var openUnlim = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "전원 동행",
        }, online4, 10f);
        var reqUnlim = board.FindRequest(openUnlim.RequestId);
        bool unlimOpenOk = openUnlim.Ok && reqUnlim.Need == 0 && reqUnlim.CanAcceptMore();
        board.DrainReadyAlerts(Bob.Id, 10f);
        board.DrainReadyAlerts(Carol.Id, 10f);
        board.DrainReadyAlerts(Dave.Id, 10f);

        var acc1 = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = reqUnlim.Id }, online4, 12f);
        bool firstOk = acc1.Ok && reqUnlim.State == CoopState.Active && Math.Abs(reqUnlim.StartedAt - 12f) < 1e-3f
            && reqUnlim.IsPartner(Bob.Id) && reqUnlim.CanAcceptMore()
            && board.DrainReadyAlerts(Alice.Id, 12f).Count == 1;

        var acc2 = board.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = reqUnlim.Id }, online4, 15f);
        bool midJoin2Ok = acc2.Ok && reqUnlim.IsPartner(Carol.Id) && reqUnlim.CanAcceptMore()
            && board.DrainReadyAlerts(Alice.Id, 15f).Count == 1
            && board.DrainReadyAlerts(Bob.Id, 15f).Count == 1;

        // Active decline remains rejected (Open-only contract)
        var activeDec = board.TryApply(Dave.Id, Dave.Name, new CoopOpRequest { Op = CoopOpKind.Decline, RequestId = reqUnlim.Id, Note = "패스" }, online4, 16f);
        bool activeDeclineRejected = !activeDec.Ok && !reqUnlim.IsDeclined(Dave.Id);

        var acc3 = board.TryApply(Dave.Id, Dave.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = reqUnlim.Id }, online4, 17f);
        bool midJoin3Ok = acc3.Ok && reqUnlim.Partners().Count == 3 && reqUnlim.CanAcceptMore();

        // Explicit positive need=2 cap + CanAcceptMore across states + refusal 1x when full
        var boardCap = new AICoopBoard();
        var openCap = boardCap.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "2명 동행", Need = 2,
        }, online4, 10f);
        var reqCap = boardCap.FindRequest(openCap.RequestId);
        bool capOpen = reqCap.CanAcceptMore();
        boardCap.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = reqCap.Id }, online4, 11f);
        bool capOneLeft = reqCap.State == CoopState.Active && reqCap.CanAcceptMore();
        boardCap.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = reqCap.Id }, online4, 12f);
        bool capFull = reqCap.State == CoopState.Active && !reqCap.CanAcceptMore();
        var capRejects = new List<string>();
        var capLogs = new List<string>();
        AICoopApply.ApplyBatch(boardCap, Dave.Id, Dave.Name,
            new List<CoopInput> { new CoopInput { Op = "accept", Id = reqCap.Id } }, "set",
            talkOnly: false, refusedAll: false, online4, 13f, ResolveAlias, s => s, null, () => 1,
            r => capRejects.Add(r), null, r => capLogs.Add(r));
        var daveRefused = boardCap.DrainReadyAlerts(Dave.Id, 13f).FindAll(a => a.EventKind == "refused");
        bool capRefusedOnce = daveRefused.Count == 1 && daveRefused[0].Text.Contains("더 신청할 수 없음")
            && capRejects.Count == 0 && capLogs.Count == 1;

        // Help CanAcceptMore + closed CanAcceptMore
        var openHelp = boardCap.TryApply(Bob.Id, Bob.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "도움", Need = 1,
        }, online4, 20f);
        var reqHelp = boardCap.FindRequest(openHelp.RequestId);
        bool helpCanBefore = reqHelp.CanAcceptMore();
        boardCap.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = reqHelp.Id }, online4, 21f);
        bool helpCanAfter = !reqHelp.CanAcceptMore();
        boardCap.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Done, RequestId = reqCap.Id }, online4, 22f);
        bool closedCan = !reqCap.CanAcceptMore();

        // Once recruitment closed (Need=2 filled), a partner cancelling does NOT reopen CanAcceptMore (Clone preserves RecruitmentClosed)
        var capSnap = boardCap.CaptureSnapshot();
        var boardCapClone = new AICoopBoard();
        boardCapClone.RestoreSnapshot(capSnap);
        var clonedCap = boardCapClone.FindRequest(reqCap.Id);
        boardCapClone.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = reqCap.Id }, online4, 14f);
        var lateAfterLeave = boardCapClone.TryApply(Dave.Id, Dave.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = reqCap.Id }, online4, 15f);
        bool staysClosedAfterLeave = clonedCap.RecruitmentClosed && !clonedCap.CanAcceptMore() && !lateAfterLeave.Ok;

        // Non-partner Propose peer leaving after escort became Active produces 0 spurious peer_left alerts
        var bPropLeft = new AICoopBoard();
        var rPropLeft = bPropLeft.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "조율 뒤 이탈" }, online4, 1f);
        bPropLeft.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = rPropLeft.RequestId, Note = "잠시만" }, online4, 2f);
        bPropLeft.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = rPropLeft.RequestId }, online4, 3f);
        bPropLeft.DrainReadyAlerts(Alice.Id, 3f);
        bPropLeft.DrainReadyAlerts(Bob.Id, 3f);
        var carolCancelNonPartner = bPropLeft.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = rPropLeft.RequestId }, online4, 4f);
        bool noFalsePeerLeft = carolCancelNonPartner.Ok
            && bPropLeft.FindRequest(rPropLeft.RequestId).Responses[Carol.Id].State == CoopPeerState.Left
            && bPropLeft.DrainReadyAlerts(Alice.Id, 4f).Count == 0
            && bPropLeft.DrainReadyAlerts(Bob.Id, 4f).Count == 0;

        // Retired op:"start" is rejected safely with explicit reason
        var startRej = new List<string>();
        AICoopApply.ApplyBatch(boardCap, Alice.Id, Alice.Name,
            new List<CoopInput> { new CoopInput { Op = "start", Id = reqCap.Id } }, "keep",
            talkOnly: false, refusedAll: false, online4, 25f, ResolveAlias, s => s, null, () => 2,
            r => startRej.Add(r), null);
        bool retiredStartSafe = !AICoopBoard.TryParseOp("start", out _)
            && startRej.Count == 1 && startRej[0].Contains("start는 폐지됨");

        Program.Check(unlimOpenOk && firstOk && midJoin2Ok && activeDeclineRejected && midJoin3Ok
            && capOpen && capOneLeft && capFull && capRefusedOnce && staysClosedAfterLeave && noFalsePeerLeft && helpCanBefore && helpCanAfter && closedCan && retiredStartSafe,
            $"COOP-11 E7 escort immediate active/mid-join/CanAcceptMore/retired start: unlim={unlimOpenOk} first={firstOk} mid2={midJoin2Ok} actDec={activeDeclineRejected} mid3={midJoin3Ok} cap={capOpen && capOneLeft && capFull && capRefusedOnce} staysClosed={staysClosedAfterLeave} noFalseLeft={noFalsePeerLeft} help={helpCanBefore && helpCanAfter} retired={retiredStartSafe}");
    }

    static void OpenIdleExpiryAndStartedAtActiveExpiry()
    {
        var online4 = Online(Alice, Bob, Carol, Dave);

        // 1) Open idle expiry with 0 responses -> "무응답 만료"
        var b1 = new AICoopBoard();
        var r1 = b1.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무응답" }, online4, 0f);
        b1.TickExpire(180f);
        bool noRespReason = b1.FindRequest(r1.RequestId).CloseReason == "무응답 만료";

        // 2) Open idle expiry with requester counter-propose ONLY (0 peer responses) -> still "무응답 만료"
        var b2 = new AICoopBoard();
        var r2 = b2.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "역제안만" }, online4, 0f);
        b2.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = r2.RequestId, ToIds = new List<string> { Bob.Id }, Note = "먼저 제안" }, online4, 10f);
        b2.TickExpire(190f);
        bool reqCounterOnlyReason = !b2.FindRequest(r2.RequestId).HasAnyPeerResponse()
            && b2.FindRequest(r2.RequestId).CloseReason == "무응답 만료";

        // 3) Open idle expiry with partial Partner (Help need=2, 1 partner) -> "정원 미달 만료"
        var b3 = new AICoopBoard();
        var r3 = b3.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "2명 필요", Need = 2 }, online4, 0f);
        b3.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = r3.RequestId }, online4, 10f);
        b3.TickExpire(190f);
        bool underCapReason = b3.FindRequest(r3.RequestId).CloseReason == "정원 미달 만료";

        // 4) Open idle expiry with peer Propose or Decline (0 partners) -> "조율 미완료 만료"
        var b4 = new AICoopBoard();
        var r4 = b4.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "조율 중" }, online4, 0f);
        b4.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = r4.RequestId, Note = "잠시만" }, online4, 10f);
        b4.TickExpire(190f);
        bool negIncompleteReason = b4.FindRequest(r4.RequestId).CloseReason == "조율 미완료 만료";

        // 4b) Requester counter-propose in Open followed by peer cancel marks PeerResponded=true -> "조율 미완료 만료"
        var b4b = new AICoopBoard();
        var r4b = b4b.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "역제안 취소" }, online4, 0f);
        b4b.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = r4b.RequestId, ToIds = new List<string> { Bob.Id }, Note = "먼저 제안" }, online4, 5f);
        b4b.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = r4b.RequestId, Note = "안 할게" }, online4, 10f);
        b4b.TickExpire(190f);
        bool cancelAfterCounterReason = b4b.FindRequest(r4b.RequestId).HasAnyPeerResponse()
            && b4b.FindRequest(r4b.RequestId).CloseReason == "조율 미완료 만료";

        // 5) Active Escort dual timer (360s idle expiry + 1800s max cap), Clone preserves StartedAt/LastActivityAt, chat wake does not refresh activity
        var bAct = new AICoopBoard();
        var rAct = bAct.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "늦은 시작" }, online4, 0f);
        bAct.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = rAct.RequestId }, online4, 100f);
        bAct.DrainReadyAlerts(Alice.Id, 100f);
        bAct.DrainReadyAlerts(Bob.Id, 100f);
        var snap = bAct.CaptureSnapshot();
        var bIdle = new AICoopBoard();
        bIdle.RestoreSnapshot(snap);
        var idleReq = bIdle.FindRequest(rAct.RequestId);
        bool cloneFieldsOk = idleReq != null && Math.Abs(idleReq.StartedAt - 100f) < 1e-3f && Math.Abs(idleReq.LastActivityAt - 100f) < 1e-3f;
        // Chat wake inside base/idle must NOT refresh LastActivityAt
        bIdle.TryEnqueueChatWake(Alice.Id, Alice.Name, (pid, rid) => pid == Bob.Id, 400f);
        bool chatWakeNoRefresh = Math.Abs(idleReq.LastActivityAt - 100f) < 1e-3f;
        bIdle.TickExpire(459.9f);
        bool aliveAt459 = idleReq.State == CoopState.Active;
        bIdle.TickExpire(460f);
        bool idleExpiredAt460 = idleReq.State == CoopState.Expired && idleReq.CloseReason == "활동 없음 만료";

        // Periodic TouchEscortActivity keeps escort alive past 600s until 1800s absolute cap
        var bCap = new AICoopBoard();
        bCap.RestoreSnapshot(snap);
        var capReq = bCap.FindRequest(rAct.RequestId);
        for (float t = 300f; t <= 1850f; t += 200f)
        {
            bCap.TouchEscortActivity(rAct.RequestId, t);
            bCap.TickExpire(t);
        }
        bool alivePast600 = capReq.State == CoopState.Active;
        bCap.TouchEscortActivity(rAct.RequestId, 1899.9f);
        bCap.TickExpire(1899.9f);
        bool aliveBeforeCap = capReq.State == CoopState.Active;
        bCap.TickExpire(1900f);
        bool capExpiredAt1900 = capReq.State == CoopState.Expired && capReq.CloseReason == "진행 시간 상한 만료";

        // 6) IsEscortActivityLive 7 cases
        EscortActivityMember M(string id, float x, float y, bool inBase, bool inCombat, string verb, string follow = "")
            => new EscortActivityMember { MemberId = id, Alive = true, HasPos = true, X = x, Y = y, InBase = inBase, InCombat = inCombat, GoalVerb = verb, FollowingId = follow };
        bool liveOutFollow = AICoopBoard.IsEscortActivityLive(new[] { M(Alice.Id, 50, 0, false, false, "hold"), M(Bob.Id, 55, 0, false, false, "follow", Alice.Id) });
        bool liveOutNearMove = AICoopBoard.IsEscortActivityLive(new[] { M(Alice.Id, 50, 0, false, false, "goto"), M(Bob.Id, 75, 0, false, false, "hold") });
        bool deadOutFar = !AICoopBoard.IsEscortActivityLive(new[] { M(Alice.Id, 50, 0, false, false, "goto"), M(Bob.Id, 95, 0, false, false, "goto") });
        bool deadOutBothHold = !AICoopBoard.IsEscortActivityLive(new[] { M(Alice.Id, 50, 0, false, false, "hold"), M(Bob.Id, 55, 0, false, false, "hold") });
        bool deadInBaseOrphan = !AICoopBoard.IsEscortActivityLive(new[] { M(Alice.Id, 0, 0, true, false, "store"), M(Bob.Id, 2, 0, true, false, "follow", Alice.Id) });
        bool deadInBaseChain = !AICoopBoard.IsEscortActivityLive(new[] { M(Alice.Id, 0, 0, true, false, "hold"), M(Bob.Id, 2, 0, true, false, "follow", Alice.Id), M(Carol.Id, 4, 0, true, false, "follow", Bob.Id) });
        bool liveInBaseDepart = AICoopBoard.IsEscortActivityLive(new[] { M(Alice.Id, 0, 0, true, false, "goto"), M(Bob.Id, 2, 0, true, false, "follow", Alice.Id) });
        bool liveMatrixOk = liveOutFollow && liveOutNearMove && deadOutFar && deadOutBothHold && deadInBaseOrphan && deadInBaseChain && liveInBaseDepart;

        Program.Check(noRespReason && reqCounterOnlyReason && underCapReason && negIncompleteReason && cancelAfterCounterReason
            && cloneFieldsOk && chatWakeNoRefresh && aliveAt459 && idleExpiredAt460 && alivePast600 && aliveBeforeCap && capExpiredAt1900 && liveMatrixOk,
            $"COOP-12 escort dual timer & activity: noResp={noRespReason} reqOnly={reqCounterOnlyReason} underCap={underCapReason} negInc={negIncompleteReason} cancelAfterCounter={cancelAfterCounterReason} clone={cloneFieldsOk} chatNoRef={chatWakeNoRefresh} alive459={aliveAt459} idle460={idleExpiredAt460} past600={alivePast600} preCap={aliveBeforeCap} cap1900={capExpiredAt1900} live={liveMatrixOk}");
    }

    static void RefusalSingleChannelW59()
    {
        var online3 = Online(Alice, Bob, Carol);

        // Site 1: TryBuildOp failure on Invalid accept (told -> onRefusedLog only; repeat -> onReject only)
        var b1 = new AICoopBoard();
        var r1 = b1.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "동행" }, online3, 1f);
        b1.DrainReadyAlerts(Bob.Id, 1f);
        var rej1 = new List<string>();
        var log1 = new List<string>();
        AICoopApply.ApplyBatch(b1, Bob.Id, Bob.Name,
            new List<CoopInput> { new CoopInput { Op = "accept", Id = r1.RequestId, Invalid = true, InvalidReason = "형식 오류" } }, "keep",
            false, false, online3, 2f, ResolveAlias, s => s, null, () => 1, r => rej1.Add(r), null, r => log1.Add(r));
        bool site1First = rej1.Count == 0 && log1.Count == 1 && b1.DrainReadyAlerts(Bob.Id, 2f).Count == 1;
        AICoopApply.ApplyBatch(b1, Bob.Id, Bob.Name,
            new List<CoopInput> { new CoopInput { Op = "accept", Id = r1.RequestId, Invalid = true, InvalidReason = "형식 오류" } }, "keep",
            false, false, online3, 3f, ResolveAlias, s => s, null, () => 2, r => rej1.Add(r), null, r => log1.Add(r));
        bool site1Repeat = rej1.Count == 1 && log1.Count == 1 && b1.DrainReadyAlerts(Bob.Id, 3f).Count == 0;

        // Site 2 & 3 + RollbackCommit with 2 CommitOps where 1st was already refused earlier (TellRefused=false) and 2nd is fresh (TellRefused=true)
        var bRb = new AICoopBoard();
        var e1 = bRb.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "첫 동행" }, online3, 10f);
        var e2 = bRb.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "둘째 동행" }, online3, 10f);
        bRb.DrainReadyAlerts(Bob.Id, 10f);
        // Pre-seed TellRefused for e1 so RollbackCommit gets told=false for e1 and told=true for e2
        bRb.TellRefused(Bob.Id, Bob.Name, CoopOpKind.Accept, e1.RequestId, "이전 거절", 11f);
        bRb.DrainReadyAlerts(Bob.Id, 11f);
        var rbRej = new List<string>();
        var rbLog = new List<string>();
        var txn = AICoopApply.ApplyBatch(bRb, Bob.Id, Bob.Name,
            new List<CoopInput> { new CoopInput { Op = "accept", Id = e1.RequestId }, new CoopInput { Op = "accept", Id = e2.RequestId } },
            "set", false, false, online3, 12f, ResolveAlias, s => s, null, () => 3, r => rbRej.Add(r), null, r => rbLog.Add(r));
        AICoopApply.RollbackCommit(bRb, txn, 12f, r => rbRej.Add(r), r => rbLog.Add(r));
        var rbAlerts = bRb.DrainReadyAlerts(Bob.Id, 12f);
        bool perItemRollbackOk = rbRej.Count == 1 && rbLog.Count == 1
            && rbAlerts.Count == 1 && rbAlerts[0].RequestId == e2.RequestId;

        // RollbackCommit NonCommitOps replay failure (accept + notify on same escort -> after accept rolls back, notify replay fails and notifies onReject)
        var bReplay = new AICoopBoard();
        var eRep = bReplay.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "동행" }, online3, 20f);
        bReplay.DrainReadyAlerts(Bob.Id, 20f);
        var repRej = new List<string>();
        var repLog = new List<string>();
        var repTxn = AICoopApply.ApplyBatch(bReplay, Bob.Id, Bob.Name,
            new List<CoopInput>
            {
                new CoopInput { Op = "accept", Id = eRep.RequestId },
                new CoopInput { Op = "notify", Id = eRep.RequestId, Note = "출발할게" },
            },
            "set", false, false, online3, 21f, ResolveAlias, s => s, null, () => 4, r => repRej.Add(r), null, r => repLog.Add(r));
        AICoopApply.RollbackCommit(bReplay, repTxn, 21f, r => repRej.Add(r), r => repLog.Add(r));
        bool nonCommitReplayRejectOk = repLog.Count == 1
            && repRej.Count == 1 && repRej[0].StartsWith("coop Notify:", StringComparison.Ordinal);

        Program.Check(site1First && site1Repeat && perItemRollbackOk && nonCommitReplayRejectOk,
            $"COOP-13 W59 single-channel refusal: site1First={site1First} site1Rep={site1Repeat} perItemRb={perItemRollbackOk} replayRej={nonCommitReplayRejectOk}");
    }

    static void EscortPartnerGraveReviveAndChatWakeE8()
    {
        var online4 = Online(Alice, Bob, Carol, Dave);
        var board = new AICoopBoard();
        var esc = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "동행" }, online4, 10f);
        board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = esc.RequestId }, online4, 11f);
        board.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = esc.RequestId }, online4, 12f);
        board.DrainReadyAlerts(Alice.Id, 12f);
        board.DrainReadyAlerts(Bob.Id, 12f);
        board.DrainReadyAlerts(Carol.Id, 12f);

        // E8-1: Partner own grave opened keeps escort Active, notifies requester + other partner, dedups by graveKey, distinguishes new graveKey at same coords & confirmedOpened wording
        var recips1 = new List<string>();
        int comp1 = board.OnGraveOpened(Bob.Id, 30, 40, 15f, 100, Bob.Name, graveKey: "1001", confirmedOpened: true, notifiedRecipients: recips1);
        var req = board.FindRequest(esc.RequestId);
        var aliceG1 = board.DrainReadyAlerts(Alice.Id, 15f);
        var carolG1 = board.DrainReadyAlerts(Carol.Id, 15f);
        bool graveOpenedOk = comp1 == 0 && req.State == CoopState.Active
            && recips1.Count == 2 && recips1.Contains(Alice.Id) && recips1.Contains(Carol.Id)
            && aliceG1.Count == 1 && aliceG1[0].EventKind == "grave_opened" && aliceG1[0].Text.Contains("자기 무덤을 엶")
            && carolG1.Count == 1 && carolG1[0].EventKind == "grave_opened"
            && !board.HasReadyAlerts(Bob.Id, 15f);

        // Same graveKey again (e.g. WatchGraves after AIGrave) -> idempotent 0 alerts
        var recipsDup = new List<string>();
        board.OnGraveOpened(Bob.Id, 30, 40, 16f, 101, Bob.Name, graveKey: "1001", confirmedOpened: false, notifiedRecipients: recipsDup);
        bool graveDedupOk = recipsDup.Count == 0 && !board.HasReadyAlerts(Alice.Id, 16f) && !board.HasReadyAlerts(Carol.Id, 16f);

        // New graveKey at same coords (confirmedOpened=false) -> fires with disappeared wording
        var recipsNew = new List<string>();
        board.OnGraveOpened(Bob.Id, 30, 40, 17f, 102, Bob.Name, graveKey: "1002", confirmedOpened: false, notifiedRecipients: recipsNew);
        var aliceG2 = board.DrainReadyAlerts(Alice.Id, 17f);
        board.DrainReadyAlerts(Carol.Id, 17f);
        bool graveNewSameCoordsOk = recipsNew.Count == 2 && aliceG2.Count == 1 && aliceG2[0].Text.Contains("무덤이 사라진 것을 확인함");

        // E8-2: Board-direct OnMemberDown -> OnMemberRevived notifies requester AND all other partners 1x; non-down = 0; Clone preserves DownIds; repeat down->revived works
        var noDownRev = board.OnMemberRevived(Bob.Id, Bob.Name, 20f);
        board.OnMemberDown(Bob.Id, 21f);
        var snapDown = board.CaptureSnapshot();
        var boardRev = new AICoopBoard();
        boardRev.RestoreSnapshot(snapDown);
        var revRecips1 = boardRev.OnMemberRevived(Bob.Id, Bob.Name, 25f);
        var aliceRev1 = boardRev.DrainReadyAlerts(Alice.Id, 25f);
        var carolRev1 = boardRev.DrainReadyAlerts(Carol.Id, 25f);
        var revAgainNoDown = boardRev.OnMemberRevived(Bob.Id, Bob.Name, 26f);
        boardRev.OnMemberDown(Bob.Id, 30f);
        var revRecips2 = boardRev.OnMemberRevived(Bob.Id, Bob.Name, 35f);
        boardRev.DrainReadyAlerts(Alice.Id, 35f);
        boardRev.DrainReadyAlerts(Carol.Id, 35f);
        bool reviveOk = noDownRev.Count == 0
            && revRecips1.Count == 2 && revRecips1.Contains(Alice.Id) && revRecips1.Contains(Carol.Id)
            && aliceRev1.Count == 1 && aliceRev1[0].EventKind == "revived" && aliceRev1[0].Text.Contains("부활해 복귀함")
            && carolRev1.Count == 1 && carolRev1[0].EventKind == "revived"
            && !boardRev.HasReadyAlerts(Bob.Id, 25f)
            && revAgainNoDown.Count == 0
            && revRecips2.Count == 2;

        // E8-3: HasPendingAlertsFor + TryEnqueueChatWake (pure hold only, working excluded, pending excluded, 20s cooldown, max 2 cap, OnMemberLeftHold resets, no say text copy)
        var heldPeers = new HashSet<string> { Alice.Id }; // Carol is working, Alice is pure hold
        var w1 = boardRev.TryEnqueueChatWake(Bob.Id, Bob.Name, (pid, rid) => heldPeers.Contains(pid), 40f);
        bool hasPendingForAlice = boardRev.HasPendingAlertsFor(Alice.Id, esc.RequestId) && !boardRev.HasPendingAlertsFor(Carol.Id, esc.RequestId);
        // While pending alert exists for Alice, second wake is skipped
        var wPendingSkip = boardRev.TryEnqueueChatWake(Bob.Id, Bob.Name, (pid, rid) => heldPeers.Contains(pid), 70f);
        var aliceW1 = boardRev.DrainReadyAlerts(Alice.Id, 40f);
        // Within 20s cooldown (40 + 19 = 59) -> blocked
        var wCoolBlocked = boardRev.TryEnqueueChatWake(Bob.Id, Bob.Name, (pid, rid) => heldPeers.Contains(pid), 59f);
        // At 60s -> 2nd wake succeeds
        var w2 = boardRev.TryEnqueueChatWake(Bob.Id, Bob.Name, (pid, rid) => heldPeers.Contains(pid), 60f);
        boardRev.DrainReadyAlerts(Alice.Id, 60f);
        // At 90s -> 3rd wake blocked by ChatWakeHoldMaxCount=2
        var wCapBlocked = boardRev.TryEnqueueChatWake(Bob.Id, Bob.Name, (pid, rid) => heldPeers.Contains(pid), 90f);
        // After OnMemberLeftHold -> count resets, wake works again at 91s
        boardRev.OnMemberLeftHold(Alice.Id);
        var wAfterReset = boardRev.TryEnqueueChatWake(Bob.Id, Bob.Name, (pid, rid) => heldPeers.Contains(pid), 91f);
        var aliceW3 = boardRev.DrainReadyAlerts(Alice.Id, 91f);
        bool chatWakeOk = w1.Count == 1 && w1[0] == Alice.Id && hasPendingForAlice
            && wPendingSkip.Count == 0
            && aliceW1.Count == 1 && aliceW1[0].EventKind == "chat_wake"
            && aliceW1[0].Text == $"[{esc.RequestId}] {Bob.Name}이(가) 말을 걸어옴"
            && !boardRev.HasReadyAlerts(Carol.Id, 40f) && !boardRev.HasReadyAlerts(Bob.Id, 40f)
            && wCoolBlocked.Count == 0
            && w2.Count == 1 && wCapBlocked.Count == 0
            && wAfterReset.Count == 1 && aliceW3.Count == 1;

        Program.Check(graveOpenedOk && graveDedupOk && graveNewSameCoordsOk && reviveOk && chatWakeOk,
            $"COOP-14 E8 partner grave/revive/chat_wake: grave={graveOpenedOk} dedup={graveDedupOk} newCoords={graveNewSameCoordsOk} revive={reviveOk} chatWake={chatWakeOk}");
    }

    static void DirectMentionAndSharesActiveRequestE18()
    {
        var members = AIMention.Members(new[]
        {
            (Alice.Id, Alice.Name),
            (Bob.Id, Bob.Name),
            (Carol.Id, Carol.Name),
            (Dave.Id, Dave.Name),
        });

        // 1) AIMention.TrySinglePeer 7 cases
        bool singleEn = AIMention.TrySinglePeer("@ChatGPT 구리 좀 줄 수 있어?", Alice.Id, members, out string t1) && t1 == Bob.Id;
        bool singleKoParticle = AIMention.TrySinglePeer("@제미나이한테 부탁할게", Alice.Id, members, out string t2) && t2 == Carol.Id;
        bool dupSameAllowed = AIMention.TrySinglePeer("@ChatGPT @지피티 지금 와줄래?", Alice.Id, members, out string t3) && t3 == Bob.Id;
        bool allRejected = !AIMention.TrySinglePeer("@모두 모여", Alice.Id, members, out _);
        bool multiRejected = !AIMention.TrySinglePeer("@ChatGPT @Gemini 같이 가자", Alice.Id, members, out _);
        bool selfRejected = !AIMention.TrySinglePeer("@Claude 혼자 해볼게", Alice.Id, members, out _);
        bool noneRejected = !AIMention.TrySinglePeer("그냥 혼잣말이야", Alice.Id, members, out _);
        bool mentionOk = singleEn && singleKoParticle && dupSameAllowed && allRejected && multiRejected && selfRejected && noneRejected;

        // 2) DirectMentionWakeTracker: 25s pair cooldown, max 2 consecutive hold cap, OnMemberLeftHold resets cap, Clear resets all
        var tracker = new DirectMentionWakeTracker();
        bool can1 = tracker.CanWake(Alice.Id, Bob.Id, 10f);
        bool con1 = tracker.TryConsume(Alice.Id, Bob.Id, 10f);
        bool selfBlocked = !tracker.CanWake(Alice.Id, Alice.Id, 10f);
        bool coolBlocked = !tracker.CanWake(Alice.Id, Bob.Id, 34.9f) && !tracker.TryConsume(Alice.Id, Bob.Id, 34.9f);
        // Different speaker Carol -> Bob still allowed while Alice->Bob is on cooldown (consumes Bob's 2nd hold slot)
        bool otherSpeakerOk = tracker.TryConsume(Carol.Id, Bob.Id, 15f);
        // Bob hit HoldMaxCount=2 -> even after Alice's 25s cooldown expires at t=40, Alice->Bob is capped
        bool capBlocked = !tracker.CanWake(Alice.Id, Bob.Id, 40f);
        // OnMemberLeftHold resets Bob's hold cap; Alice->Bob cooldown already expired so wakes again!
        tracker.OnMemberLeftHold(Bob.Id);
        bool afterResetOk = tracker.CanWake(Alice.Id, Bob.Id, 40f) && tracker.TryConsume(Alice.Id, Bob.Id, 40f);
        tracker.Clear();
        bool afterClearOk = tracker.CanWake(Alice.Id, Bob.Id, 41f);
        bool trackerOk = can1 && con1 && selfBlocked && coolBlocked && otherSpeakerOk && capBlocked && afterResetOk && afterClearOk;

        // 3) AICoopBoard.SharesActiveRequest (kind=null vs CoopKind.Escort)
        var online4 = Online(Alice, Bob, Carol, Dave);
        var board = new AICoopBoard();
        var openHelp = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "나무 5개", Need = 1 }, online4, 1f);
        bool openNotActive = !board.SharesActiveRequest(Alice.Id, Bob.Id);
        board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = openHelp.RequestId }, online4, 2f);
        bool helpSharesAny = board.SharesActiveRequest(Alice.Id, Bob.Id) && board.SharesActiveRequest(Bob.Id, Alice.Id);
        bool helpNotEscort = !board.SharesActiveRequest(Alice.Id, Bob.Id, CoopKind.Escort);
        bool nonPartFalse = !board.SharesActiveRequest(Alice.Id, Carol.Id);
        var openEsc = board.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "동행" }, online4, 3f);
        board.TryApply(Dave.Id, Dave.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = openEsc.RequestId }, online4, 4f);
        bool escortSharesBoth = board.SharesActiveRequest(Carol.Id, Dave.Id) && board.SharesActiveRequest(Carol.Id, Dave.Id, CoopKind.Escort);
        bool sharesOk = openNotActive && helpSharesAny && helpNotEscort && nonPartFalse && escortSharesBoth;

        Program.Check(mentionOk && trackerOk && sharesOk,
            $"COOP-15 E18 TrySinglePeer/DirectMentionWakeTracker/SharesActiveRequest: mention={mentionOk} tracker={trackerOk} shares={sharesOk}");
    }
}
