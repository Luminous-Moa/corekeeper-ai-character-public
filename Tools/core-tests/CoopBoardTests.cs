// CoopBoardTests — unit checks for AICoopBoard, AICoopApply bidirectional atomicity, Escort join wait,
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
        EscortJoinWaitProgress();
        CoalesceWindowVsImmediate();
        WaitActorReplyAndTimeout();
        SafeguardsExpiryAndMemberLeft();
        ProtocolCoopAndFollowWhere();
        RenderingTeamStockAndFourZone();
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

        // accept on Escort: promotes Propose -> Ready and accepts fresh Ready; start before Ready rejected for non-ready
        var startNotReady = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Start, RequestId = "c1" }, online3, 13f);
        var accBob = board.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = "c1", Note = "준비 끝" }, online3, 14f);
        var accCarol = board.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = "c1" }, online3, 15f);
        bool acceptEscortOk = !startNotReady.Ok && accBob.Ok && accCarol.Ok
            && req.State == CoopState.Open
            && req.Responses[Bob.Id].State == CoopPeerState.Ready
            && req.Responses[Carol.Id].State == CoopPeerState.Ready
            && req.Partners().Count == 0;

        // start Escort: explicit offline peer fails; auto-select promotes both Ready peers to Partner -> Active
        var startOffline = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest
        {
            Op = CoopOpKind.Start,
            RequestId = "c1",
            ToIds = new List<string> { Dave.Id },
        }, online3, 16f);
        board.DrainReadyAlerts(Bob.Id, 16f);
        board.DrainReadyAlerts(Carol.Id, 16f);
        var startOk = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Start, RequestId = "c1" }, online3, 16f);
        var partnersAfterStart = req.Partners();
        bool startedOk = !startOffline.Ok && startOk.Ok && req.State == CoopState.Active
            && !req.EscortJoined && Math.Abs(req.EscortJoinStartedAt - 16f) < 1e-3f
            && partnersAfterStart.Count == 2 && partnersAfterStart.Contains(Bob.Id) && partnersAfterStart.Contains(Carol.Id)
            && board.DrainReadyAlerts(Bob.Id, 16f).Count == 1
            && board.DrainReadyAlerts(Carol.Id, 16f).Count == 1;

        // cancel by 1 of 2 partners: Partners() computed dynamically from Responses -> stays Active with remaining partner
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

        Program.Check(openedOk && proposeOk && acceptEscortOk && startedOk && partialCancelOk && doneOk && soleCancelOk && reqCancelOk,
            $"COOP-1 7 ops & Responses single source: open={openedOk} prop={proposeOk} accEsc={acceptEscortOk} start={startedOk} partCancel={partialCancelOk} done={doneOk} soleCancel={soleCancelOk} reqCancel={reqCancelOk}");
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
        var startDeclined = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Start, RequestId = open1.RequestId, ToIds = new List<string> { Bob.Id } }, online3, 16f);
        bool permExcluded = decBob.Ok && !accAfterDec.Ok && !propAfterDec.Ok && !counterAfterDec.Ok && !startDeclined.Ok;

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

        // Forward capacity-full co-rejection: Carol races with accept + dependent give(where="codex") -> alias matches Bob -> set co-rejected, 0 extra alerts
        var rejects = new List<string>();
        var raceInput = new List<CoopInput> { new CoopInput { Op = "accept", Id = openHelp.RequestId } };
        var depSteps = new List<PlanStep> { new PlanStep("give", "CopperOre", 2, "codex") };
        AICoopApply.ApplyBatch(
            board, Carol.Id, Carol.Name, raceInput, "set", depSteps, -1,
            talkOnly: false, refusedAll: false, online3, 12f,
            ResolveAlias, s => s, null, () => 100,
            r => rejects.Add(r), null,
            out bool coRefused, out string coWhy);
        bool forwardDepRejected = accAlice.Ok && coRefused && coWhy == AICoopApply.CoRejectSetWhy
            && board.DrainReadyAlerts(Bob.Id, 12f).Count == 0
            && !board.FindRequest(openHelp.RequestId).IsPartner(Carol.Id);

        // Confirmed partner sending duplicate accept + dependent set(give/follow) is NOT treated as capacityFull and preserves own set
        var dupHelpAccept = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = openHelp.RequestId }, online3, 12.2f);
        AICoopApply.ApplyBatch(
            board, Alice.Id, Alice.Name, raceInput, "set", depSteps, -1,
            talkOnly: false, refusedAll: false, online3, 12.3f,
            ResolveAlias, s => s, null, () => 102,
            r => rejects.Add(r), null,
            out bool dupHelpPartnerRefused, out _);

        var boardEscDup = new AICoopBoard();
        var escDup = boardEscDup.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤 동행" }, online3, 10f);
        boardEscDup.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = escDup.RequestId }, online3, 11f);
        boardEscDup.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Start, RequestId = escDup.RequestId }, online3, 12f);
        var dupEscAccept = boardEscDup.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = escDup.RequestId }, online3, 13f);
        AICoopApply.ApplyBatch(
            boardEscDup, Alice.Id, Alice.Name,
            new List<CoopInput> { new CoopInput { Op = "accept", Id = escDup.RequestId } },
            "set", new List<PlanStep> { new PlanStep("follow", null, 0, "ChatGPT") }, -1,
            talkOnly: false, refusedAll: false, online3, 13.1f,
            ResolveAlias, s => s, null, () => 103,
            r => rejects.Add(r), null,
            out bool dupEscPartnerRefused, out _);
        bool confirmedPartnerDupKept = !dupHelpAccept.Ok && !dupHelpAccept.CapacityFull && !dupHelpPartnerRefused
            && !dupEscAccept.Ok && !dupEscAccept.CapacityFull && !dupEscPartnerRefused;

        // Pruned past request accept still returns capacityFull=true and co-rejects dependent give; failed start co-rejects dependent recover_grave
        var boardPruned = new AICoopBoard();
        var pReq = boardPruned.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "구리 1개", Item = "CopperOre", Count = 1 }, online3, 10f);
        boardPruned.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = pReq.RequestId }, online3, 11f);
        boardPruned.TickExpire(75f);
        var prunedAcc = boardPruned.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = pReq.RequestId }, online3, 76f);
        AICoopApply.ApplyBatch(
            boardPruned, Carol.Id, Carol.Name,
            new List<CoopInput> { new CoopInput { Op = "accept", Id = pReq.RequestId } },
            "set", new List<PlanStep> { new PlanStep("give", "CopperOre", 1, "ChatGPT") }, -1,
            talkOnly: false, refusedAll: false, online3, 76.5f,
            ResolveAlias, s => s, null, () => 104,
            r => rejects.Add(r), null,
            out bool prunedCoRefused, out _);
        var escFailStart = boardPruned.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤 동행" }, online3, 80f);
        AICoopApply.ApplyBatch(
            boardPruned, Alice.Id, Alice.Name,
            new List<CoopInput> { new CoopInput { Op = "start", Id = escFailStart.RequestId } },
            "set", new List<PlanStep> { new PlanStep("recover_grave", null, 0, "tile:10,10") }, -1,
            talkOnly: false, refusedAll: false, online3, 81f,
            ResolveAlias, s => s, null, () => 105,
            r => rejects.Add(r), null,
            out bool startFailCoRefused, out string startFailWhy);
        bool prunedAndStartCoRejectOk = !prunedAcc.Ok && prunedAcc.CapacityFull && prunedCoRefused
            && startFailCoRefused && startFailWhy == AICoopApply.CoRejectStartWhy;

        // Forward: unrelated set (explore) when accept hits CapacityFull -> NOT co-rejected
        var unrelatedSteps = new List<PlanStep> { new PlanStep("explore", null, 0) };
        AICoopApply.ApplyBatch(
            board, Carol.Id, Carol.Name, raceInput, "set", unrelatedSteps, -1,
            talkOnly: false, refusedAll: false, online3, 12.5f,
            ResolveAlias, s => s, null, () => 101,
            r => rejects.Add(r), null,
            out bool unrelatedRefused, out _);
        bool forwardUnrelatedKept = !unrelatedRefused;

        // Reverse check (CheckReason refusedAll=true): accept(Help) blocked, non-commitment op (decline) still applied, snapshot skipped
        var board2 = new AICoopBoard();
        var h1 = board2.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "나무" }, online3, 20f);
        var h2 = board2.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "돌" }, online3, 20f);
        board2.DrainReadyAlerts(Alice.Id, 20f);
        board2.DrainReadyAlerts(Bob.Id, 20f);
        var revRejects = new List<string>();
        var mixedInputs = new List<CoopInput>
        {
            new CoopInput { Op = "accept", Id = h1.RequestId },
            new CoopInput { Op = "decline", Id = h2.RequestId, Note = "돌 없음" },
        };
        var refusedTxn = AICoopApply.ApplyBatch(
            board2, Carol.Id, Carol.Name, mixedInputs, "set",
            new List<PlanStep> { new PlanStep("give", "Wood", 5, "Claude") }, 0,
            talkOnly: false, refusedAll: true, online3, 21f,
            ResolveAlias, s => s, null, () => 200,
            r => revRejects.Add(r), null,
            out _, out _);
        bool reverseCheckReasonOk = !board2.FindRequest(h1.RequestId).IsPartner(Carol.Id)
            && board2.FindRequest(h1.RequestId).State == CoopState.Open
            && board2.FindRequest(h2.RequestId).IsDeclined(Carol.Id)
            && revRejects.Exists(x => x == AICoopApply.RollbackCommitWhy)
            && refusedTxn != null && refusedTxn.SnapBefore == null;

        // Reverse rollback (BindPlanLimits RollbackCommit): start(Escort) + non-commit propose(Help) -> rollback restores Escort to Open & replays propose
        var board3 = new AICoopBoard();
        var esc = board3.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤 동행" }, online3, 30f);
        board3.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = esc.RequestId }, online3, 31f);
        var h3 = board3.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "횃불" }, online3, 32f);
        board3.DrainReadyAlerts(Bob.Id, 32f);
        board3.DrainReadyAlerts(Carol.Id, 32f);
        var rbRejects = new List<string>();
        var txn = AICoopApply.ApplyBatch(
            board3, Alice.Id, Alice.Name,
            new List<CoopInput>
            {
                new CoopInput { Op = "propose", Id = h3.RequestId, Note = "무덤 다녀와서 줄게" },
                new CoopInput { Op = "start", Id = esc.RequestId },
            },
            "set", new List<PlanStep> { new PlanStep("goto", null, 0, "tile:10,10") }, -1,
            talkOnly: false, refusedAll: false, online3, 33f,
            ResolveAlias, s => s, null, () => 300,
            r => rbRejects.Add(r), null,
            out _, out _);
        bool committedBeforeRollback = txn != null && txn.HasCommittedOp && txn.SnapBefore != null
            && board3.FindRequest(esc.RequestId).State == CoopState.Active;
        AICoopApply.RollbackCommit(board3, txn, 33f, r => rbRejects.Add(r));
        var escAfter = board3.FindRequest(esc.RequestId);
        var h3After = board3.FindRequest(h3.RequestId);
        bool rollbackOk = committedBeforeRollback
            && escAfter.State == CoopState.Open && escAfter.Partners().Count == 0
            && board3.DrainReadyAlerts(Bob.Id, 33f).Count == 0
            && h3After.Responses.TryGetValue(Alice.Id, out var ap) && ap.State == CoopPeerState.Propose
            && rbRejects.Exists(x => x == AICoopApply.RollbackCommitWhy);

        Program.Check(forwardDepRejected && confirmedPartnerDupKept && prunedAndStartCoRejectOk && forwardUnrelatedKept && reverseCheckReasonOk && rollbackOk,
            $"COOP-3 capacity race & bidirectional atomic apply: fwdDep={forwardDepRejected} dupPartner={confirmedPartnerDupKept} prunedStart={prunedAndStartCoRejectOk} fwdUnrel={forwardUnrelatedKept} revCheck={reverseCheckReasonOk} revRollback={rollbackOk}");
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

    static void EscortJoinWaitProgress()
    {
        var P = MoveRunParams.Default;
        var destRow = new MoveRunRow { Kind = "dig", Key = "dig:80,0", ExKey = "dig:80,0", X = 80, Y = 0, Dest = true, Progress = true };
        var waitRow = new MoveRunRow { Kind = "wait", Key = "wait", ExKey = "wait" };
        var stopRow = new MoveRunRow { Kind = "stop_action", Key = "control:stop:1", ExKey = "control:stop:1" };
        var contRow = new MoveRunRow { Kind = "continue", Key = "dig:80,0", ExKey = "dig:80,0", Progress = true };

        MoveRunFacts EscortFacts(float now, bool following, bool joined, float maxDist, bool busy = false, bool lost = false, string running = "")
            => new MoveRunFacts
            {
                Step = GoalKind.Grave,
                HasDest = true,
                DestX = 80f,
                DestY = 0f,
                Now = now,
                X = 0f,
                Y = 0f,
                Hp = 100,
                MaxHp = 100,
                Hunger = 80,
                SeenCells = 100,
                RunningKey = running,
                EscortWaitActive = !joined,
                EscortRequestId = "c1",
                EscortAllPartnersFollowing = following,
                EscortAllPartnersJoined = joined,
                EscortMaxPartnerDist = maxDist,
                EscortAnyPartnerBusy = busy,
                EscortPartnerLost = lost,
                EscortPartnerSummary = "Claude, Gemini",
            };

        // 1) Unstarted partner: waits up to 20s (30s if busy), reports 1-shot Replan after grace; interrupts running walk
        var stUnstarted = new MoveRunState(701);
        var pRunStop = stUnstarted.Decide(new List<MoveRow> { contRow, stopRow, waitRow }, EscortFacts(0f, false, false, 15f, running: "dig:80,0"), P);
        var pAt19 = stUnstarted.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(19f, false, false, 15f), P);
        var pAt21 = stUnstarted.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(21f, false, false, 15f), P);
        stUnstarted.MarkEscortReported(pAt21.EscortReportKey);
        var pAt25 = stUnstarted.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(25f, false, false, 15f), P);
        bool unstartedOk = pRunStop.Rule == "M-호위합류대기" && pRunStop.Index == 1
            && pAt19.Rule == "M-호위합류대기" && pAt19.EscortWait && !pAt19.Replan
            && pAt21.Rule == "M-호위합류대기" && pAt21.Replan && pAt21.EscortReportKey == "c1|unstarted"
            && pAt25.Rule == "M-호위합류대기" && !pAt25.Replan;

        var stBusy = new MoveRunState(702);
        stBusy.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(0f, false, false, 15f, busy: true), P);
        var pBusy25 = stBusy.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(25f, false, false, 15f, busy: true), P);
        var pBusy31 = stBusy.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(31f, false, false, 15f, busy: true), P);
        bool busyGraceOk = !pBusy25.Replan && pBusy31.Replan && pBusy31.EscortReportKey == "c1|unstarted";

        // 2) Following partner 150 tiles away making >= 2 tiles progress within 20s continues waiting past 30s up to 120s cap
        var stProg = new MoveRunState(703);
        bool waitedPast30 = true;
        float dist = 150f;
        for (int t = 0; t <= 105; t += 15)
        {
            var pk = stProg.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(t, true, false, dist), P);
            if (pk.Rule != "M-호위합류대기" || pk.Replan) waitedPast30 = false;
            dist -= 5f;
        }
        var pCap121 = stProg.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(121f, true, false, dist), P);
        bool cap120Ok = waitedPast30 && pCap121.Rule == "M-호위합류대기" && pCap121.Replan && pCap121.EscortReportKey == "c1|timeout";

        // 3) 20s no-progress (< 2 tiles gain) fires 1-shot Replan; partner lost fires 1-shot Replan
        var stNoProg = new MoveRunState(704);
        stNoProg.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(0f, true, false, 40f), P);
        var pStall15 = stNoProg.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(15f, true, false, 39f), P);
        var pStall21 = stNoProg.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(21f, true, false, 39f), P);
        stNoProg.MarkEscortReported(pStall21.EscortReportKey);
        var pStall25 = stNoProg.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(25f, true, false, 39f), P);
        bool noProgOk = !pStall15.Replan && pStall21.Replan && pStall21.EscortReportKey == "c1|timeout" && !pStall25.Replan;

        var stLost = new MoveRunState(705);
        var pLost = stLost.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(5f, false, false, 20f, lost: true), P);
        stLost.MarkEscortReported(pLost.EscortReportKey);
        var pLost2 = stLost.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(8f, false, false, 20f, lost: true), P);
        bool lostOk = pLost.Rule == "M-호위합류대기" && pLost.Replan && pLost.EscortReportKey == "c1|lost" && !pLost2.Replan;

        // 4) Multi-partner Escort: waits until all partners join, departs immediately once EscortAllPartnersJoined == true
        var stMulti = new MoveRunState(706);
        var pWaitMulti = stMulti.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(10f, true, false, 18f), P);
        var pDepart = stMulti.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(14f, true, true, 4.5f), P);
        bool multiJoinDepartOk = pWaitMulti.Rule == "M-호위합류대기" && pWaitMulti.EscortWait
            && pDepart.Rule == "M-목적지로" && pDepart.Index == 0 && !pDepart.EscortWait;

        // 5) Board: last partner cancel/leave before join keeps requester in PartnerLost hold; unselected peers cleared on ApplyStart
        var bEsc = new AICoopBoard();
        var online4 = Online(Alice, Bob, Carol, Dave);
        var escOpen = bEsc.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤 동행", Need = 1 }, online4, 10f);
        bEsc.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = escOpen.RequestId }, online4, 11f);
        bEsc.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = escOpen.RequestId }, online4, 12f);
        bEsc.TryApply(Dave.Id, Dave.Name, new CoopOpRequest { Op = CoopOpKind.Propose, RequestId = escOpen.RequestId, Note = "잠시만" }, online4, 12.5f);
        bEsc.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Start, RequestId = escOpen.RequestId, ToIds = new List<string> { Bob.Id } }, online4, 13f);
        bEsc.DrainReadyAlerts(Alice.Id, 13f);
        // Unselected Carol (was Ready) & Dave (was Propose) cannot cancel or emit spurious peer_left
        var carolCancel = bEsc.TryApply(Carol.Id, Carol.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = escOpen.RequestId }, online4, 14f);
        bEsc.OnMemberLeft(Dave.Id, 14.5f);
        bool unselectedClean = !carolCancel.Ok && bEsc.DrainReadyAlerts(Alice.Id, 14.5f).Count == 0;
        // Last partner Bob cancels before join -> GetActiveEscortForRequester reports PartnerLost so requester holds instead of departing solo
        bEsc.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = escOpen.RequestId, Note = "위험함" }, online4, 15f);
        var lostInfo = bEsc.GetActiveEscortForRequester(Alice.Id, NameOf);
        var stAbandon = new MoveRunState(707);
        var pAbandon = stAbandon.Decide(new List<MoveRow> { destRow, waitRow }, EscortFacts(16f, false, false, 0f, lost: lostInfo != null && lostInfo.PartnerLost), P);
        bEsc.ClearEscortAbandon(Alice.Id);
        bool abandonCleared = bEsc.GetActiveEscortForRequester(Alice.Id, NameOf) == null;
        // Same for OnMemberLeft before join; requester's own cancel does NOT trigger PartnerLost hold
        var escLeave = bEsc.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "재도전", Need = 1 }, online4, 50f);
        bEsc.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = escLeave.RequestId }, online4, 51f);
        bEsc.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Start, RequestId = escLeave.RequestId }, online4, 52f);
        bEsc.OnMemberLeft(Bob.Id, 53f);
        var leftLostInfo = bEsc.GetActiveEscortForRequester(Alice.Id, NameOf);
        bool abandonHoldOk = unselectedClean
            && lostInfo != null && lostInfo.PartnerLost && lostInfo.PartnerIds.Count == 0 && Math.Abs(lostInfo.JoinStartedAt - 13f) < 1e-3f
            && pAbandon.Rule == "M-호위합류대기" && pAbandon.Replan && pAbandon.EscortReportKey == "c1|lost"
            && abandonCleared
            && leftLostInfo != null && leftLostInfo.PartnerLost;

        Program.Check(unstartedOk && busyGraceOk && cap120Ok && noProgOk && lostOk && multiJoinDepartOk && abandonHoldOk,
            $"COOP-5 Escort join wait: unstarted={unstartedOk} busy30={busyGraceOk} prog120={cap120Ok} noProg20={noProgOk} lost={lostOk} multiDepart={multiJoinDepartOk} abandonHold={abandonHoldOk}");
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

        // Multi-peer Escort accept -> 0s immediate; duplicate Ready accept rejected with 0 extra alerts
        var board2 = new AICoopBoard();
        var r2 = board2.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤" }, online3, 20f);
        board2.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = r2.RequestId }, online3, 21f);
        bool escortAcceptImmediate = board2.DrainReadyAlerts(Alice.Id, 21f).Count == 1;
        var dupReady = board2.TryApply(Bob.Id, Bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = r2.RequestId }, online3, 21.5f);
        bool dupReadyNoWake = !dupReady.Ok && !dupReady.CapacityFull && board2.DrainReadyAlerts(Alice.Id, 21.5f).Count == 0;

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

        // start / done / cancel are 0s immediate
        board2.DrainReadyAlerts(Bob.Id, 22f);
        board2.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Start, RequestId = r2.RequestId }, online3, 22f);
        bool startImmediate = board2.DrainReadyAlerts(Bob.Id, 22f).Count == 1;
        board2.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Done, RequestId = r2.RequestId }, online3, 23f);
        bool doneImmediate = board2.DrainReadyAlerts(Bob.Id, 23f).Count == 1;

        Program.Check(allRespondedAdvances && sharedWindowOk && escortAcceptImmediate && dupReadyNoWake && inboxLowPrioOk && oneToOneImmediate && startImmediate && doneImmediate,
            $"COOP-6 coalesce 3.5s vs 0s immediate: allResp={allRespondedAdvances} sharedWin={sharedWindowOk} escAcc={escortAcceptImmediate} dupReady={dupReadyNoWake} prio1={inboxLowPrioOk} oneToOne={oneToOneImmediate} start={startImmediate} done={doneImmediate}");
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
        board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Start, RequestId = openEsc.RequestId }, online2, 12f);
        board.DrainReadyAlerts(Bob.Id, 12f);

        int doneCount = board.OnGraveOpened(Alice.Id, 21, -4, 20f, doneSeq: 50);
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
        var cStart = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Start, RequestId = r1.RequestId }, online3, 25f);
        var cDone = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Done, RequestId = r1.RequestId }, online3, 25f);
        var cCancel = board.TryApply(Alice.Id, Alice.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = r1.RequestId }, online3, 25f);
        bool closedZeroWakes = !cAcc.Ok && !cProp.Ok && !cDec.Ok && !cStart.Ok && !cDone.Ok && !cCancel.Ok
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
        bAct.TickExpire(599.9f);
        bool notYetAct = bAct.FindRequest(eAct.RequestId).State == CoopState.Active;
        bAct.TickExpire(600f);
        bool activeExpired = notYetAct && bAct.FindRequest(eAct.RequestId).State == CoopState.Expired
            && bAct.DrainReadyAlerts(Alice.Id, 600f).Count == 1 && bAct.DrainReadyAlerts(Bob.Id, 600f).Count == 1;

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
            + "\"coop\":[{\"op\":\"start\",\"id\":\"c1\",\"to\":[\"Claude\",\"Grok\"]},{\"op\":\"decline\",\"id\":\"c2\",\"note\":\"바쁨\"},{\"op\":\"done\",\"id\":\"c3\"}]}}");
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
}
