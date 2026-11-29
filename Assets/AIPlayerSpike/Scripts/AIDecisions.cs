// AIDecisions — action selection by a Decisions service (POST /v1/decisions; Celeris celeris-1.1-decision by default,
// OpenAI gpt-6-luna selectable in decisions-settings.json "provider") on top of the body
// skills. Design: work/2026-11/2026-11-03-행동판단-연결-설계.md (session 코어키퍼-AI-캐릭터).
//
// - The host gives a goal in chat (/ai goal 흙 5 · 탐험 · 따라와 · 없음). With no goal: no calls, the AI stands.
// - Candidates are built only from what the AI can see (AIObservation / AIVision) plus the goal. Decisions picks one
//   ("choice" question); the brain starts the matching skill. Input is still produced only by AIBody.Tick.
// - One request in flight. Calls happen when no skill is running (right after one ends) or when a judgement premise
//   changes while a skill runs (new enemy in view, own health dropped), with a minimum gap.
// - Stale responses (goal revision changed, target gone, too old) are discarded and a new call is made.
// - Reflex (user decision: only while the response is late, off as soon as it arrives): minimal set — keep the
//   running skill if it is still valid, otherwise stand still. Tactical reflexes are a pending user decision.
// - Cost guard: tokens from each response's usage; monthly cap (AIPlayers/decisions-settings.json); usage in
//   AIPlayers/decisions-usage.json. The API key comes from CELERIS_API_KEY (or OPENAI_API_KEY for provider openai) and
//   is never logged or written.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PugTilemap;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Networking;

[Serializable]
public class DecisionsSettings
{
    // Which decisions service answers (user decision 2026-11-08: Celeris celeris-1.1-decision; OpenAI gpt-6-luna kept for
    // switching back). Both speak the OpenAI Decisions request/answer format; each has its own address, key variable,
    // model id and input price. A settings file written before this field existed is moved over once
    // (AIDecisionsApi.Settings: its old model/price become the openai pair, provider becomes celeris).
    public string provider = ProviderCeleris;  // "celeris" | "openai"
    public string celerisModel = "celeris-1.1-decision";
    public float celerisUsdPerMillionInputTokens = 0.004f;   // input and cached input; output free (docs.celeris.ai/pricing)
    public string openaiModel = "gpt-6-luna";
    public float openaiUsdPerMillionInputTokens = 0.10f;
    public float monthlyCapUsd = 70f;          // ~100,000 KRW/month at ~1,430 KRW per USD (assumption)

    public const string ProviderCeleris = "celeris", ProviderOpenAI = "openai";
    public const string CelerisUrl = "https://inference.celeris.ai/celeris-1-decision/v1/decisions";
    public const string OpenAIUrl = "https://api.openai.com/v1/decisions";
    public bool IsOpenAI => string.Equals((provider ?? "").Trim(), ProviderOpenAI, StringComparison.OrdinalIgnoreCase);
    public string ProviderName => IsOpenAI ? ProviderOpenAI : ProviderCeleris;   // anything unknown falls back to celeris
    public bool ProviderKnown => IsOpenAI || string.Equals((provider ?? "").Trim(), ProviderCeleris, StringComparison.OrdinalIgnoreCase);
    public string model => IsOpenAI ? openaiModel : celerisModel;
    public float usdPerMillionInputTokens => IsOpenAI ? openaiUsdPerMillionInputTokens : celerisUsdPerMillionInputTokens;
    public string Url => IsOpenAI ? OpenAIUrl : CelerisUrl;
    public string KeyVariable => IsOpenAI ? "OPENAI_API_KEY" : "CELERIS_API_KEY";
    public float minGapSeconds = 2.5f;         // min gap between calls while a skill is running
    public float idleGapSeconds = 0.3f;        // min gap between calls when nothing is running
    public float lateAfterSeconds = 1.5f;      // reflex turns on after this without a response
    public float timeoutSeconds = 10f;
    public float maxResponseAgeSeconds = 8f;
    public int maxCallsPerMinute = 30;         // no effect since 2026-11-08 (per-minute caps removed); kept so old settings files read
    public int hpDropTrigger = 15;
    public float waitSeconds = 2f;
    // combat (an enemy within combatRange tiles): faster re-decision, smaller health-drop trigger, higher per-minute cap
    public float combatRange = 8f;
    public float combatMinGapSeconds = 0.25f;  // no effect since 2026-11-08 (no combat floor); kept so old settings files read
    public int combatMaxCallsPerMinute = 240;  // no effect since 2026-11-08 (per-minute caps removed)
    public bool combatContinuous = true;       // in combat, re-ask as soon as the previous answer arrived (one in flight)
    public int combatHpDropTrigger = 5;
    // Historical compatibility field. The 2026-11-07 user decision removed candidate count cuts in every mode.
    // Values saved by older builds are retained when reading settings but no longer truncate choices.
    public int combatMaxCandidates = 0;
    // 자연어 명령 (user decisions 2026-11-05): the upper LLM looks at the situation every this many seconds while a goal runs
    // or auto is on (the clock restarts at every report), besides the host speaking, fight ends, downs and goal ends. 0 = off.
    public float upperPeriodSeconds = 120f;
    // 합의 3e: how many goal steps one upper-LLM answer may give (a plan); steps after this are not taken. 1 = no plans.
    public int upperPlanMaxSteps = 0; // legacy compatibility; plan lists are not truncated
}

[Serializable]
public class DecisionsUsage
{
    public string month = "";
    public int calls;
    public long inputTokens;
    public double usd;
    // per AI character (member id) this month, parallel arrays (JsonUtility keeps primitive arrays in mod code)
    public string[] who = new string[0];
    public int[] whoCalls = new int[0];
    public long[] whoTokens = new long[0];
    public double[] whoUsd = new double[0];
}

[Serializable] public class DProb { public string value; public float probability; }
[Serializable] public class DAnswer { public string type; public string name; public string choice; public float confidence; public DProb[] probabilities; }
[Serializable] public class DInDetails { public int cached_tokens; }
[Serializable] public class DUsage { public int input_tokens; public int total_tokens; public DInDetails input_tokens_details; }
[Serializable] public class DResp { public string model; public DAnswer[] answers; public DUsage usage; }
[Serializable] public class DErr { public string message; public string type; public string code; }
[Serializable] public class DErrWrap { public DErr error; }

public class AIGoal
{
    public GoalKind kind = GoalKind.None;
    public ObjectID item = ObjectID.None;
    public string itemName = "";
    public int count;
    public int startCount;
    public int maxCount = -1;        // gather: explicit ceiling, independent from the desired count
    public int maxOrder = -1;        // originating HostOrder id, resolved explicitly or from a unique carried order
    public int keep = -1;            // store: leave this many in the main inventory; -1 = no reserve
    public int slot = -1;            // a selected main/gear slot, -1 = let Decisions compare actual slots
    public float startTime;
    public string source = "host";   // "host" or "llm:<member>#<report>"
    public string where = "";        // 제작대-놓기: goto / place — the place identifier (Core/AIPlaces)
    public string mode = "", second = ""; // explicit life selectors; independent of the read-only cursor
    public string note = "";         // 검수 F3/F4: the facts a place goal was taken with (a short bag, tiles left out); in the report's goal_now
    public bool groundVisit;         // 여러 번 회수: a recover_grave step back at ground-left items (AIGrave.OnGoalSet; the goal text)
    public string countIs = "";      // 목표 수 규칙: gather / craft "total" or "more" (AIGoalCount.Resolve); "" for other goals
    public int[] hostOrders = new int[0];   // 목표 수 규칙 R2: the host orders the goal followed when it was set (recent_ended.orders)
    public int maxSeconds = -1; public string by = ""; public bool fromAbove; public string endWhy = "";   // 채집 손 규칙 K1·K5: a K3 step's extras (PlanStep MaxSeconds / By / FromAbove; set by AIPlanner.ApplyStepExtras only) and why the hand rules ended it
    public string Text => AIGoalText.Format(this);
    // a goal someone chose (host or upper LLM)
    public bool IsReal => kind != GoalKind.None;
}

public class AICandidate
{
    public string value;     // c1..cN
    public string kind;      // mine | attack | pickup | explore | follow | wait | continue
    public string key;       // target key, compared with the running skill's key
    public string[] resources;   // 검수 F4: the resources a gather group covers, as "<item>@x,y" (one report fact each)
    public string desc;
    // FINAL2 (AIChoiceTails): the eat option's running-effect sentence, appended last by AIBrain.ChoiceTails after the
    // health / enemy facts (the build ends with it; "" for every other option)
    public string factTail = "";
    public int2 tile;
    public Entity entity = Entity.Null;
    // dig (TunnelSkill) parameters
    public bool digWall, digOpenEnough;
    // 반복오류 2026-11-11: digArrive — a walk to a stand tile ends this near the tile (0 = TunnelSkill's own 1.2), the same
    // distance its option was offered by (C); digOut — the way out through walls to a remembered exploration end (A, the
    // no-progress watch brings it to the front)
    public float digArrive;
    public bool digOut;
    public bool digBlind;   // 못 본 곳 파기 (사용자 결정 2026-11-15): a way out offered as a dig into ground not seen yet for the move rules (AIBrain.DigOutSteps blind)
    // 탐험 지도 판정 2026-11-11 (AIExploreJudge): exploreExit — a walking exit with its verdict (ExitNew: leads to new ground
    // on foot, ExitKnown: back to known ground; 0: not such a choice); exploreDig — a dig choice made from the map verdict
    // (DigNew: to new ground not reached on foot, DigOut: a way out to ground already stood on; 0: not such a choice)
    public int exploreExit, exploreDig;
    // 채집 출구 판정 2026-11-12 (gatherdir-review-1 고치면 좋을 것 1): exploreArea — the id (AITravel.AreaId) of the space a
    // walking exit was offered for (its start, its restart, a turn of the asked space); 0 for a corridor way. The gather
    // script's verdict of the exit forbids that whole space, as the exploration goal's own verdict (AITravel.ExitVerdict) does.
    public int exploreArea;
    // 이동탐험 커밋 4 (설계 4-2): a walking exit's facts as values (AITravel.FillExitValues) — exploreEntrance: the way the run
    // came in; exploreDeadEnd / exploreVisits: the exit's own record (a dead end, times gone through); exploreTo: the ids of
    // the rooms it leads into (null: not known). The texts say the same; the move rules read these
    public bool exploreEntrance, exploreDeadEnd; public int exploreVisits; public int[] exploreTo;
    public string targetLabel = "";   // dig / craft / follow / retreat / step / combo: target description
    public string actionMode = "";    // farm / cook: execution mode
    public string exploreDirection = ""; // explore: skill Tag direction
    public bool progress;    // a candidate that can move a gather goal forward (used for the stall check)
    public bool comesByItself; // pickup of an item the game already pulls in (flying to this AI or another player, or inside the auto-pickup radius)
    public ObjectID itemId = ObjectID.None;
    // review 막음-2 (2026-11-08): what the builder knows this choice yields (learned drops, the wood of a woody object or a
    // root, the food of a food source); the goal refinement judges gathering by these, not by the object's own id
    public List<ObjectID> gives;
    public bool hungerFood;   // offered as food while hunger is low and the bag has none (never left out by the refinement)
    public bool pickHand;     // 첫채집 (2026-11-27): a break hit with a pick or bare hands (a rare grind material a melee weapon passes over)
    public bool treeEntry;    // 2026-11-08 tree-only: a leaf of the open gather/move list (AIExpedition), kept while the tree is open
    public bool pathBlocker;  // D16 (2026-11-09): it mines / breaks a cell blocking the current goal's failed way (kept direct, never left out)
    public bool offScreen;    // N2 (재실기 2026-11-09): follow toward the host off this AI's screen (FollowSkill keeps walking; lastKnown when not live)
    public float3? lastKnown; // N2: the host's last seen position when the game value could not be read
    public bool heldOpen, listFitsGoal;   // F1 (검수 2026-11-09): a list's "open" its look memory holds; the list holds a way that fits the goal (ListBrowseMemory.Apply)
    public bool combatHeal;   // 2026-11-08 검수 F2: eating a healing item, made by the combat options (kept in combat while a tree is open)
    public int itemVariation; // eat: item variant
    public int itemCount;     // craft / take / cook: amount
    public AIInventoryMove inventory; // exact observed inventory action, checked again before applying
    public LifeNav lifeNav;
    public ExpeditionNav expeditionNav;
    public AICandidate resume;
    public AIGatherSelection gather;
    public LifeSelection life;
    public AIFarm.Selection farm;
    public AICook.Selection cook;
    public AISmelt.Selection smelt;   // smelt / smeltwait (AISmelt, 자동 가공)
    public AICraftSelection craft;
    public AIInventoryMenuChoice inventoryMenu; // immutable menu node/revision and selected observed item; no body action for navigation
    public MaintenanceRequest maintenance;
    public int edgeGap;       // edgefill / edgerepair: gap index
    public int waitSeconds;   // cookwait: duration
    public EdgeCandidateRole edgeRole; // meaning independent of desc
    public List<int2> tiles;   // farm (FarmSkill): the tiles of one farm action, in visiting order
    public ObjectID secondItemId = ObjectID.None;   // cook (CookSkill): the second ingredient
    public int run;          // continue: the run number of the action it continues (AIRunGate)
    public float2 dest;      // step (StepSkill): the point it walks to
    public string pred = ""; // combat stage 2 close-fight options: the predicted charge outcome code (AIChargeMath.Code), for the logs
    public string combo = "";  // combat stage 2 composite action: hit-move | approach-hit | move-hit
    public float obsAt;      // combat stage 2: when the observation the option was built from was taken (realtime)
    public bool placeAt;     // place (코어-안전지대 단계 1): the option places on `tile` (one option per spot, AIPlaceSpot.Candidates)
    public bool placePlanSlot;
    public int2 pickupStand; // edgepickup: required collection stand
    public bool pickupStandOnly, retreatInside; // separate from placing constraints
    internal (int2 from, IReadOnlyList<int2> path) retreatRoute;
    public int2 placeStand;  // place: the stand the option states (PlaceSkill walks there first, review F1)
    public bool digAvoidExplosive;   // 폭발 벽 2차 C4: offered on a way round the explosive walls (TunnelSkill.AvoidExplosive)
    public bool digWalkOnly;   // 기지 설계 review-b9-fix 꼭 2: offered on a walk-only way (no wall to break) — every plan of the walk keeps to one (TunnelSkill.WalkOnly)
    public bool digFillOnly;   // crossfill2 (사용자 결정 2026-11-25 "물러나기 할때도 … 메우면서 가는게 빠르면"): a walk that fills but never mines a wall (TunnelSkill.CloseWall = WallsClosed)
    public bool digAllowEdge, digDetour;   // 우회 사실: the dig plans with the edge open (TunnelSkill.AllowEdge); offered beside a long door way (AsmCand.detour)
    public List<int2> digEdgeOk;   // 제작대-놓기 실게임 D1: a goto / place / home walk or an enemy dig: the edge walls its option stated (null: no edge check)
    public bool placeStandOnly;   // place (단계 2 review G3): only from placeStand (the base door goes in from inside)
    public List<int2> group;      // edgerepair (단계 3): every tile of the broken opening (the closing check)
    // 전투 선택지정비 (2026-11-09): the one goal walk kept in combat mode as "목표 쪽으로 빠져나가기"; the build's combat-mode
    // category of the option and the attack-tell summary of its request (the COMBAT-CHOICE log line)
    public bool escape;
    public string combatCat = "", tellNote = "";
}

// Stands still for a fixed time (the "wait" choice).
public class WaitSkill : AISkill
{
    private readonly float _seconds;
    public WaitSkill(float seconds) { Name = "기다리기"; _seconds = seconds; Key = "wait"; }
    public override bool Start(World server, Entity player, float now) => true;
    public override BodyInput Tick(World server, Entity player, float now)
    {
        if (now - StartTime >= _seconds) return Finish(SkillStatus.Done, $"{_seconds:F0}초 기다림");
        return BodyInput.Idle;
    }
}

// D11: "wait" under a follow goal with the host near — stand by the host until it moves (AIRunGate.HostWatchEnd)
public class HostWatchSkill : AISkill
{
    private readonly Entity _host;
    private Unity.Mathematics.float3 _start;
    private bool _started;
    public HostWatchSkill(Entity host) { Name = "기다리기(호스트 곁)"; _host = host; Key = "wait"; }
    private bool HostPos(World server, out Unity.Mathematics.float3 p)
    {
        p = default;
        var em = server.EntityManager;
        if (!em.Exists(_host) || !em.HasComponent<Unity.Transforms.LocalTransform>(_host)) return false;
        p = em.GetComponentData<Unity.Transforms.LocalTransform>(_host).Position; return true;
    }
    public override bool Start(World server, Entity player, float now) { _started = HostPos(server, out _start); return true; }
    public override BodyInput Tick(World server, Entity player, float now)
    {
        bool there = HostPos(server, out var p);
        string end = AIRunGate.HostWatchEnd(there && _started, p.x - _start.x, p.z - _start.z, now - StartTime);
        return end == null ? BodyInput.Idle : Finish(SkillStatus.Done, end);
    }
}

// TEST ONLY switches for arena comparisons on one build (2026-11-04, combat polish 1). Files in AIPlayers/, read once
// a second, honoured only while AIPlayers/testcmds.on exists (so a forgotten file does nothing in normal play):
//   combattrim.off - a combat build is never trimmed (전투 판단지연 ①, AICombatMode.TrimForCombat): the full build as
//                    before, for comparing the preparation time and the choices. Default (no file): trimmed.
//   closefight.off - the close-fight candidate set (AIBrain.CloseFight) is not used: every candidate as before.
//                    Default (no file): used. The SEND line says set=close-fight, or set=all(close-fight off) when the
//                    close-fight condition held but the set was switched off.
//   decisionlog.on - every request's whole input and every option text, and every answer with all probabilities, plus
//                    the DECISION / SWITCH / SKILL lines, go to AIPlayers/decisions-<HHmmss>.log. Own file, the lines
//                    kept in memory and handed to its own writer thread once a second (logbg 2026-11-14: no file access
//                    on the main thread; Player.log too is written off the main thread now, Core/AILogQueue.cs).
//                    Never the API key or the request JSON.
// logbg (2026-11-14, log-stall.md 6절 1c): every switch file below is looked at by the poll thread of Core/AIFileWatch.cs
// (AIFileFlags); Refresh reads its snapshot (the nested File class below), so a file put in or taken away is seen at most
// one poll round (0.5 s + the round's own time) later than before. File present = on, absent = off: unchanged.
//   logsync.on   - (logbg 구현 2) the mod's Player.log lines are written on the main thread at once, as before logbg —
//                    for hunting a crash (no line waits in the queue when the process dies); the frame waits for the disk
//                    again. Read with or without testcmds.on. Default (no file): the log writer thread.
// 실행층 정비 ① 2026-11-11 (work/2026-11/2026-11-11-실행층정비/1-제작건네기-설계.md 8장):
//   craftscript.off - the craft / give area runs as before: a plan that stops does not give first (AIPlanner P3) and the
//                    give skill keeps no time limits, only its observation lines (InventorySkill). Default (no file): on.
//                    Read with or without testcmds.on.
public static class AITestSwitches
{
    public static bool CloseFightOff, DecisionLog, PinOff, WorldProbe, MinSet;
    public static bool TrimOff;   // 전투 판단지연 ①: combattrim.off — combat builds are never trimmed (AICombatMode.TrimForCombat), for the A/B comparison
    public static bool CraftScript = true;   // 실행층 정비 ①: false while AIPlayers/craftscript.off exists
    private static bool _csLogged;
    // 이동탐험 스크립트 (2026-11-13-이동탐험-설계 4-3, 커밋 1). 커밋 4: the move rules (AIBrain.MoveScript.cs, Core/AIMoveRun.cs)
    // pick the exploration step while it is true; while it is false nothing of them runs. MoveScriptDefaultOn is the one place
    // that turns it on by default — on since 실기 2 (2026-11-14: new cells 16954 against 10572 off, no SEND outside the combat
    // mode; 사용자 결정 기본 켬, after the stops' chain fix); movescript.off turns it off (off wins), movescript.on turns it on.
    // Read with or without testcmds.on (the form of detonate.off, the latest default switched on)
    public const bool MoveScriptDefaultOn = true;
    public static bool MoveScript;
    private static bool _msLogged;
    // 이동 공용화 (2026-11-15, HEAD·채집 대화·사용자 결정): while the gather script moves the body, the move rules' walking fixes apply
    // too (AIBrain.MoveRulesWalk — with MoveScript on: the step back / the corner dip are no new visits, the ways in as values,
    // someone else's walls kept closed by the walk and the map verdict, a gather dig with no way but through one left out).
    // MoveCommonDefaultOn is the one place that turns it on by default — off until a live comparison; movecommon.off turns it
    // off (off wins), movecommon.on turns it on. Read with or without testcmds.on (the form of movescript.off)
    public const bool MoveCommonDefaultOn = false;
    public static bool MoveCommon;
    private static bool _mcLogged;
    // 방 모델 (이동탐험-설계 1-4 · 4-3, 커밋 3): the area analysis with the room model (AIAreaRules: 섬 무시 9 + 크기 상한 묶기 300).
    // True while AIPlayers/roommodel.on exists (검수 3 반영: its own switch, apart from movescript.on — the room model alone
    // can be compared on the gather / decision-model ways after the move rules are in too). Default (no file): off, the
    // analysis as before; it becomes the default only after the live comparison (설계 요약 5). Read by AITravel.Areas only.
    public static bool RoomModel;
    // 분석 시간 요약 (이동탐험 실기 2026-11-13): true while AIPlayers/analysisms.on or roommodel.on exists or the move script is
    // on — the area analysis's times are said as one summary line every 30 s (AITravel.Areas: "ANALYSIS 30s: n= avg= max= …").
    // Since the move script is on by default (실기 2 뒤) a default install writes that line too; with movescript.off and neither
    // file nothing is counted and no line is written. analysisms.on alone is for timing a run with both other switches off.
    // Read with or without testcmds.on.
    public static bool AnalysisMs;
    private static bool _amFile;
    // 채집 손 규칙 (handrule-design.md 개정 3, H2): the gather script answers Q1 (a trip to a remembered goal target) and Q2 (an
    // ore outside the goal on the way) by hand rules (Core/AIGatherHand.cs). GatherHandDefaultOn is the one place that turns it
    // on by default — on since 2026-11-15 (사용자 결정 손 규칙 기본 켬, 손규칙기본켬 impl.md; 실기 16 판 C H1~H4·H6·H7 통과, H8의
    // 맴돎은 들어온 길 쪽: pingpong-gd1-h.md); gatherhand.off turns it off (off wins: nothing of it runs — no fact filled, no
    // SCRIPT-HAND line, the script as before), gatherhand.on turns it on (an old gatherhand.on file is the default's state).
    // Read with or without testcmds.on
    public const bool GatherHandDefaultOn = true;
    public static bool GatherHand;
    private static bool _ghLogged;
    // 출구 '들어온 길' (pingpong-h1.md 4·7절, 원인 가; 2026-11-13): true while AIPlayers/gatherentrance.on exists — the gather
    // rows mark the asked-ahead area's exit the body is walking in through as the way in (AIBrain.GatherScript.cs). Without
    // the file nothing changes (no line, no mark)
    public static bool GatherEntrance;
    // Retain the historical limited-edition slot in scene settings.
    public static readonly bool GatherMix = false;
    public static bool GoalCountChests;   // 목표 수 규칙 2단계: true while AIPlayers/goalcount-chests.on exists
    // 기지 자원 동기화 K2b (design.md 개정 1 6장): the base chests' contents are one table read from the server (AIBaseStockReader).
    // 2026-11-17 사용자 결정(합본 기본 켬, dev-14 경유): on unless AIPlayers/basestock.off exists (was: basestock.on, default off).
    // Read with or without testcmds.on, like movescript.off; with basestock.off nothing of the table runs (every call site is behind this)
    public static bool BaseStock;
    // 상자분류정리 K3 (design.md 3-3 · 7-1, 사용자 결정 N1): 2026-11-17 사용자 결정(합본 기본 켬): on unless AIPlayers/chestsort.off exists
    // (was: chestsort.on, default off). Every branch reads ChestSortActive only — chestsort with basestock (the table: InBase, rows, Live) and craftscript (the place
    // check, the plan queue): without them it is off as a whole (검수 A5), with one SWITCH-FILE line saying so. Off (chestsort.off): as before, byte for byte
    public static bool ChestSort;
    public static bool ChestSortActive => ChestSort && BaseStock && CraftScript;
    public const string BaseStockOffFile = "basestock.off", ChestSortOffFile = "chestsort.off";   // 2026-11-17 기본 켬: the off switches
    private static string _chestSortSaid;
    // 상자분류정리 D-S1 (사용자 결정 C): true unless AIPlayers/chestsort-defer.off exists (기본 켬); read only with ChestSortActive
    // (AIShare.DeferActive) — a store with no where outside every base is carried until the main base (off: the K5 path, as before)
    public static bool ChestSortDefer = true;
    private static string _chestSortDeferSaid;
    // what this build's chestsort does (the SWITCH-FILE line; 7-2: K3 · K4 — the place / craft check on the main base's roles; deposits not yet)
    public const string ChestSortBuild = "K3~K7: 상자 늘리기·제작 막기 + 본 기지 상자 용도(chest-roles.json, 전초기지는 용도 없음) + 맡기기·store가 용도 상자로 + 보고 규칙 줄(빈 상자 수)·상자 용도 말 + 다시 정리(대기 작업·/ai <멤버> sort now|plan|off)";
    // AIWState.Init can run before the first Refresh, when ChestSort and BaseStock have not been read yet.
    public static bool ChestSortActiveFromFiles()
    {
        bool Off(string f) { try { return File.Exists(Path.Combine(Dir, f)); } catch { return false; } }
        return !Off(ChestSortOffFile) && !Off(BaseStockOffFile) && !Off("craftscript.off");
    }
    public static bool ShareEmpty;   // 공용생활 (design.md 2-5, R9): true while AIPlayers/share.empty.on exists — a smelt take with nothing for me and nothing received is not done (default off; dev-3a R5 turns it on)
    private static bool _seLogged;
    // 제련 겹침 (2026-11-15 제련겹침계획 design.md 3-6, 사용자 결정: 처음엔 끔): smeltdefer.on — 안전망 A (a smelt take whose result no later
    // step uses, 60 s or more left, is deferred instead of stood beside; AIPlanner.SmeltOverlap.cs). Only with craftscript on. Read with
    // or without testcmds.on; no file: nothing of it runs
    public static bool SmeltDefer;
    private static bool _sdLogged;
    // 제련 겹침 3-6: smeltoverlap.on — the plan board, the wait count when a plan is received and the upper LLM call (smelt_overlap);
    // smeltoverlap.dry with it — the board and the count, logged only (no call, no event). Only with craftscript on
    public static bool SmeltOverlap, SmeltOverlapDry;
    private static bool _soLogged;
    private static bool _gcLogged;
    private static bool _winLogged;   // 모드성능 S4: window.off
    // farleg F1: the new far-leg rule (farleg.on / farleg.old, old wins); on by default since crossfill2 기본 켬 (사용자 결정 2026-11-25 "세 스위치는 오류 고친다음 기본으로 켜기")
    public const bool FarLegDefaultOn = true;
    private static bool _flLogged;
    // crossfill X3 (2026-11-24 물건너기 설계 3-5): water / pits / lava filled with a block on the way (crossfill.on / crossfill.old, old wins); on by default
    // since X8 (사용자 결정 2026-11-25: 기본 켬, 메우며 물러나기는 실기 확인 없이 켬)
    public const bool CrossFillDefaultOn = true;
    private static bool _cfLogged;
    // crossfill X5 (2026-11-24 물건너기 설계 4-5): 200 fill blocks carried (blockkeep.on / blockkeep.off, off wins); on by default since X8
    public const bool BlockKeepDefaultOn = true;
    private static bool _bkLogged;
    // mapwhy (2026-11-25 막힘까닭 설계 5절): an out-of-view tile remembered blocked by water / a pit / lava / a wall / a big root / critters whose layers
    // read walkable now is priced as a fill (mapwhy.on / mapwhy.old, old wins; with crossfill on). On by default since W5 (사용자 결정 2026-11-26 "켠다", TPC
    // 재실기 live-result-2 통과); AIPlayers/mapwhy.old turns it off
    public const bool MapWhyDefaultOn = true;
    private static bool _mwLogged;
    // fardest (2026-11-26 범위도착, Core/AIFarDest): a far goto tile's range, a walk segment's end in range, an object on the walk planned again
    // (fardest.on / fardest.old, old wins; default AIFarDest.DefaultOn)
    private static bool _fdLogged;
    // 분해대 되찾기 자동 (2026-11-25, 사용자 결정 "코드가 할 수 있는 간단한 일은 코드가 한다"; AIBrain.SalvTake.cs): an item put into
    // the salvage station and left there is taken back by the code at a step boundary (salvtake.on / salvtake.off, off wins); on by default
    public const bool SalvTakeDefaultOn = true;
    public static bool SalvTake = SalvTakeDefaultOn;
    private static bool _stLogged;
    // 폭발 벽 2차 C5 (detonate2-design 3절, 사용자 결정 11-13 "켜": 시험장 통과 뒤 기본 켬): the gather script may light an
    // explosive wall on a dig's way. DetonateDefaultOn is the one place that turns it on by default — on since 실기 12판
    // (2026-11-13: dodge 29/29, blast damage 0, no wrong hit; 사용자 결정 "켜"); detonate.off turns it off (off wins),
    // detonate.on turns it on. Read with or without testcmds.on.
    public const bool DetonateDefaultOn = true;
    public static bool DetonateAuto;
    private static bool _detLogged;
    // 보고 줄이기 M1 (2026-11-16, design 2026-11-15-기억앞단-전호출 4절): the upper LLM's report keeps the state now and a short
    // recent part of each piling record (Core/AIReportSlim; the field "report_slim":true tells the bridge, which then does not
    // cut the lists — the 2,500-char cut is off for it). 기본 켬 (2026-11-17 사용자 결정 "보고줄이기 자르기 해제 켜"):
    // ReportSlimDefaultOn; reportslim.off turns it off (off wins), reportslim.on turns it on. Read with or without testcmds.on;
    // reportslim.off: every report as before
    public const bool ReportSlimDefaultOn = true;
    public static bool ReportSlim;
    private static bool _rsLogged;
    public static bool DodgeOff;   // 폭발 벽 2차 (detonate2-design 2-8): true while AIPlayers/dodge.off exists — no watch of lit walls, no dodge, no watch move filter (TEST ONLY; the dodge is on by default)
    private static bool _dodgeLogged;
    public static bool CombatScript;   // 전투 스크립트 1a, 기본 켬 (2026-11-15): true unless AIPlayers/combatscript.off exists (AICombatSwitch reads it at the first refresh: false until then; a line for the first state and every change)
    public static bool Test;   // testcmds.on (refactor S2b: the OUTCOME-/EMERGENCY-/REJECT-/TOOLSHORT-MISMATCH comparisons log only then)
    private static float _last = -10f;
    private static string Dir => Path.Combine(Application.persistentDataPath, "AIPlayers");

    // logbg (log-stall.md 6절 1c): inside this class "File.Exists(p)" is the switch snapshot of Core/AIFileWatch.cs — the
    // poll thread looks at the file, the main thread reads what it saw (the first look at a path is made at once, so the
    // first answer is what File.Exists(p) itself says). This class uses no other File member; the switch lines below (and the ones other
    // branches add in the same form) read the snapshot without being rewritten.
    private static class File
    {
        public static bool Exists(string path) => AIFileFlags.Exists(path);
    }

    // the decision log: the lines are kept here and posted once a second (and at a scene mark) to its own writer thread,
    // which appends them (Core/AIRecordWriter.cs: retries, failures handed back at Pump); the main thread never opens it
    private static string _dlPath;
    private static readonly StringBuilder _dlBuf = new StringBuilder();
    private static AIRecordWriter _dlWriter;
    private static AIRecordWriter DlWriter => _dlWriter ?? (_dlWriter = new AIRecordWriter(false));
    private const int DlBufMax = 1 << 20;   // posted before the second is over when this much is waiting

    public static void Refresh(float now)
    {
        if (now - _last < 1f) return;
        _last = now;
        bool test = false, cfOff = false, dl = false, pinOff = false, probe = false, minSet = false, trimOff = false;
        try
        {
            test = File.Exists(AIBody.TestSwitchPath);
            if (test)
            {
                cfOff = File.Exists(Path.Combine(Dir, "closefight.off")); dl = File.Exists(Path.Combine(Dir, "decisionlog.on"));
                pinOff = File.Exists(Path.Combine(Dir, "pin.off")); probe = File.Exists(Path.Combine(Dir, "worldprobe.on"));
                minSet = File.Exists(Path.Combine(Dir, "minset.on"));
                trimOff = File.Exists(Path.Combine(Dir, "combattrim.off"));
            }
        }
        catch { }
        Test = test;
        bool csOn = true;
        try { csOn = !File.Exists(Path.Combine(Dir, "craftscript.off")); } catch { }
        if (csOn != CraftScript || !_csLogged) { CraftScript = csOn; _csLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE craft script: {(csOn ? "ON (a plan that stops gives what it can first; the give skill has time limits; AIPlayers/craftscript.off turns it off)" : "OFF (craftscript.off: the craft / give area runs as before)")}"); }
        // 모드성능 S4 (설계 2-A "지금 쓰는 무한 탐색은 시험 스위치(window.off)로 남긴다"): AIPlayers/window.off — every route search
        // unbounded as before S4 (the A/B comparison and the way back); read with or without testcmds.on, a line at the first state and
        // every change. A batch reads it when it is made (AITunnel.PlanBatch.WindowRadius)
        bool winOff = false;
        try { winOff = File.Exists(Path.Combine(Dir, "window.off")); } catch { }
        if (winOff != AITunnel.PlanBatch.WindowOff || !_winLogged) { AITunnel.PlanBatch.WindowOff = winOff; _winLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE decision window: {(winOff ? "OFF (window.off: every route search unbounded, as before 모드성능 S4)" : $"ON (route searches within {AIWindowLeg.Radius} tiles of the member; a far target gets a first leg; AIPlayers/window.off turns it off)")}"); }
        // farleg F1 (design-3-farleg (c), 사용자 결정 D1~D6; 기본값은 HEAD가 실기 뒤 정함): farleg.old / farleg.on, read with or without testcmds.on
        // like movescript.off — old wins, then on, else FarLegDefaultOn. On: a far target's first leg goes to the known ground's end on its
        // side (AIWindowLeg.FrontJob), no closer tile stops the walk at once with the facts, the reason says the target's side first, an
        // inside target with unseen ground on its side gets that leg too. Off: the old edge gate (the front gate only logged, F0).
        // A batch reads it when it is made (AITunnel.PlanBatch.FarLeg); a line for the first state and at every change
        bool flOn = FarLegDefaultOn, flOnFile = false, flOldFile = false;
        try { flOnFile = File.Exists(Path.Combine(Dir, "farleg.on")); flOldFile = File.Exists(Path.Combine(Dir, "farleg.old")); } catch { }
        flOn = MoveStepRules.SwitchOn(FarLegDefaultOn, flOnFile, flOldFile);
        if (flOn != AITunnel.PlanBatch.FarLegNew || !_flLogged) { AITunnel.PlanBatch.FarLegNew = flOn; _flLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE far leg: {(flOn ? "NEW (farleg.on: a far target's first leg to the known ground's end on its side; no closer tile: stop at once with the facts; AIPlayers/farleg.old turns it back)" : $"OLD ({(flOldFile ? "farleg.old" : "default; AIPlayers/farleg.on turns the new rule on")}: the old edge gate, the front gate logged only)")}"); }
        // crossfill X2 (2026-11-24 물건너기 설계 S11): once a session, the game's wall blocks and bridges with their water / pit / lava flags (CROSSFILL-ITEMS)
        // (검수 S10: only with crossfill on — below)
        // crossfill X3 (3-5): crossfill.old / crossfill.on, read with or without testcmds.on like farleg — old wins, then on, else CrossFillDefaultOn.
        // On: a plan batch captures the bag's fill items and the bases' range (AITunnel.PlanBatch.FillCapsFor) and a dig walk fills the route's
        // water / pit / lava tiles; off: no hook — every plan, walk and sentence as before. A line for the first state and at every change
        bool cfOnFile = false, cfOldFile = false;
        try { cfOnFile = File.Exists(Path.Combine(Dir, "crossfill.on")); cfOldFile = File.Exists(Path.Combine(Dir, "crossfill.old")); } catch { }
        bool cfOn = MoveStepRules.SwitchOn(CrossFillDefaultOn, cfOnFile, cfOldFile);
        if (cfOn) AIFillCrossGame.LogItemsOnce();   // crossfill X2 S11 · 검수 S10: the block list once a session, with the switch on only
        // crossfill X5 (4-5): blockkeep.off / blockkeep.on — off wins, then on, else BlockKeepDefaultOn. On: the tidies keep 200 fill blocks and a leave
        // below 150 takes them from the base chests (X6 · X7); the tidy words say so (AIBagTidy.HowFor / StashHintFor). A line at the first state and every change
        bool bkOnFile = false, bkOffFile = false;
        try { bkOnFile = File.Exists(Path.Combine(Dir, "blockkeep.on")); bkOffFile = File.Exists(Path.Combine(Dir, "blockkeep.off")); } catch { }
        bool bkOn = MoveStepRules.SwitchOn(BlockKeepDefaultOn, bkOnFile, bkOffFile);
        if (bkOn != AIFillCrossGame.KeepOn || !_bkLogged) { AIFillCrossGame.KeepOn = bkOn; _bkLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE block keep: {(bkOn ? $"ON (blockkeep.on: the tidies keep {AIBlockCarry.Keep} fill blocks, a leave below {AIBlockCarry.RefillBelow} takes them from the base chests; AIPlayers/blockkeep.off turns it off)" : $"OFF ({(bkOffFile ? "blockkeep.off" : "default; AIPlayers/blockkeep.on turns it on")}: blocks tidied as before)")}"); }
        // mapwhy (설계 5절): mapwhy.old / mapwhy.on, read like crossfill — old wins, then on, else MapWhyDefaultOn. On (with crossfill on): Capture marks the
        // batch's caps (FillCaps.StaleWhy) and the planner opens an out-of-view tile remembered blocked by a reason the layers show (or critters) whose
        // layers read walkable now, at StaleCost. Off: every plan, walk, sentence and line as before (the reasons are still kept: Q4). A line for the
        // first state and at every change
        bool mwOnFile = false, mwOldFile = false;
        try { mwOnFile = File.Exists(Path.Combine(Dir, "mapwhy.on")); mwOldFile = File.Exists(Path.Combine(Dir, "mapwhy.old")); } catch { }
        bool mwOn = MoveStepRules.SwitchOn(MapWhyDefaultOn, mwOnFile, mwOldFile);
        if (mwOn != AIFillCrossGame.WhyOn || !_mwLogged) { AIFillCrossGame.WhyOn = mwOn; _mwLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE map why: {(mwOn ? "ON (mapwhy.on: with cross fill on, a tile out of view, last seen blocked by water / pit / lava / wall / big root / critters, walkable now → priced as a fill; AIPlayers/mapwhy.old turns it off)" : $"OFF ({(mwOldFile ? "mapwhy.old" : "default; AIPlayers/mapwhy.on turns it on")}: a tile out of view last seen blocked stays shut until seen, as before)")}"); }
        // fardest: fardest.old / fardest.on, read like mapwhy — old wins, then on, else AIFarDest.DefaultOn. Off: every goto, walk segment and dig's
        // walk failure as before. A line for the first state and at every change
        bool fdOnFile = false, fdOldFile = false;
        try { fdOnFile = File.Exists(Path.Combine(Dir, "fardest.on")); fdOldFile = File.Exists(Path.Combine(Dir, "fardest.old")); } catch { }
        bool fdOn = MoveStepRules.SwitchOn(AIFarDest.DefaultOn, fdOnFile, fdOldFile);
        if (fdOn != AIFarDest.On || !_fdLogged) { AIFarDest.On = fdOn; _fdLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE far destination: {(fdOn ? $"ON (fardest.on: a goto tile with no walk to it or its sides goes into the {AIFarDest.Radius}-tile range around it; a walk segment's end an object holds moves to a standable tile within {AIFarDest.Radius}; a dig's walk stopped by an object plans again, at most {AIFarDest.MaxRetries}; AIPlayers/fardest.old turns it off)" : $"OFF ({(fdOldFile ? "fardest.old" : "default; AIPlayers/fardest.on turns it on")}: one tile as before)")}"); }
        // 분해대 되찾기 자동: salvtake.off / salvtake.on — off wins, then on, else SalvTakeDefaultOn. A line at the first state and every change
        bool stOnFile = false, stOffFile = false;
        try { stOnFile = File.Exists(Path.Combine(Dir, "salvtake.on")); stOffFile = File.Exists(Path.Combine(Dir, "salvtake.off")); } catch { }
        bool stOn = MoveStepRules.SwitchOn(SalvTakeDefaultOn, stOnFile, stOffFile);
        if (stOn != SalvTake || !_stLogged) { SalvTake = stOn; _stLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE salvage take: {(stOn ? $"ON (an item put into the salvage station and left there is taken back to the bag by the code at a step boundary, the station within {AIMaintenanceRules.AutoTakeNearTiles:F0} tiles and in view; AIPlayers/salvtake.off turns it off)" : $"OFF ({(stOffFile ? "salvtake.off" : "default; AIPlayers/salvtake.on turns it on")}: the decision model's '되찾기' choice only, as before)")}"); }
        if (cfOn != AIFillCrossGame.On || !_cfLogged) { AIFillCrossGame.On = cfOn; AIHomeCost.OverGroundBlocked = cfOn; AITunnel.PlanBatch.FillCapsFor = cfOn ? AIFillCrossGame.Capture : (Func<World, Entity, float3, FillCaps>)null; _cfLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE cross fill: {(cfOn ? "ON (crossfill.on: a dig walk fills water, pits and lava outside the bases with a block or a bridge from the bag; AIPlayers/crossfill.old turns it off)" : $"OFF ({(cfOldFile ? "crossfill.old" : "default; AIPlayers/crossfill.on turns it on")}: water and pits block the way as before)")}"); }
        // 이동탐험 스크립트 (설계 4-3; 실기 2 뒤 기본 켬): movescript.off / movescript.on, read with or without testcmds.on like
        // detonate.off — off wins, then on, else MoveScriptDefaultOn. A line for the first state and at every change (as detonate auto)
        bool msOn = MoveScriptDefaultOn, msOnFile = false, msOffFile = false;
        try { msOnFile = File.Exists(Path.Combine(Dir, "movescript.on")); msOffFile = File.Exists(Path.Combine(Dir, "movescript.off")); } catch { }
        msOn = MoveStepRules.SwitchOn(MoveScriptDefaultOn, msOnFile, msOffFile);
        if (msOn != MoveScript || !_msLogged) { MoveScript = msOn; _msLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE move script: {(msOn ? "ON (the move rules pick the exploration, goto, home and grave steps; AIPlayers/movescript.off turns it off)" : $"OFF ({(msOffFile ? "movescript.off" : "default; AIPlayers/movescript.on turns it on")}: the decision model picks the exploration, goto, home and grave steps as before)")}"); }
        // 이동 공용화: movecommon.off / movecommon.on, read like movescript.off — off wins, then on, else MoveCommonDefaultOn. A line for the first state and at every change
        bool mcOn = MoveCommonDefaultOn, mcOnFile = false, mcOffFile = false;
        try { mcOnFile = File.Exists(Path.Combine(Dir, "movecommon.on")); mcOffFile = File.Exists(Path.Combine(Dir, "movecommon.off")); } catch { }
        mcOn = MoveStepRules.SwitchOn(MoveCommonDefaultOn, mcOnFile, mcOffFile);
        if (mcOn != MoveCommon || !_mcLogged) { MoveCommon = mcOn; _mcLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE move common: {(mcOn ? "ON (the move rules' walking also while the gather script is in charge, with the move script on; AIPlayers/movecommon.off turns it off)" : $"OFF ({(mcOffFile ? "movecommon.off" : "default; AIPlayers/movecommon.on turns it on")}: the gather script's walking as before)")}"); }
        // 방 모델 (설계 4-3, 검수 3 반영): roommodel.on, read with or without testcmds.on. Unlike the move script and move common lines above: nothing is written for the first state
        bool rmOn = false;
        try { rmOn = File.Exists(Path.Combine(Dir, "roommodel.on")); } catch { }
        if (rmOn != RoomModel) { RoomModel = rmOn; AIPlayerSpikeMod.Log($"SWITCH-FILE room model: {(rmOn ? "ON (roommodel.on: the area analysis ignores small islands and joins touching rooms)" : "OFF")}"); }
        // 분석 시간 요약: analysisms.on (a diagnostic file; a line only when it appears or goes, none without it), or either switch above (the move script: on by default)
        bool amOn = false;
        try { amOn = File.Exists(Path.Combine(Dir, "analysisms.on")); } catch { }
        if (amOn != _amFile) { _amFile = amOn; AIPlayerSpikeMod.Log($"SWITCH-FILE analysis ms: {(amOn ? "ON (analysisms.on: the area analysis times are summed up in a line every 30 s)" : "OFF")}"); }
        AnalysisMs = amOn || msOn || rmOn;
        // 채집 손 규칙: gatherhand.off / gatherhand.on (off wins, then on, else GatherHandDefaultOn); a line for the first state and at every change
        bool ghOn = GatherHandDefaultOn, ghOnFile = false, ghOffFile = false;
        try { ghOnFile = File.Exists(Path.Combine(Dir, "gatherhand.on")); ghOffFile = File.Exists(Path.Combine(Dir, "gatherhand.off")); } catch { }
        ghOn = AIGatherHand.SwitchOn(GatherHandDefaultOn, ghOnFile, ghOffFile);
        if (ghOn != GatherHand || !_ghLogged) { GatherHand = ghOn; _ghLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE gather hand rules: {(ghOn ? "ON (the gather script's trips to remembered targets and ores outside the goal by hand rules; AIPlayers/gatherhand.off turns it off)" : $"OFF ({(ghOffFile ? "gatherhand.off" : "default; AIPlayers/gatherhand.on turns it on")}: the gather script as before the hand rules)")}"); }
        // 출구 '들어온 길': gatherentrance.on, read like analysisms.on (no line without the file)
        bool geOn = false;
        try { geOn = File.Exists(Path.Combine(Dir, "gatherentrance.on")); } catch { }
        if (geOn != GatherEntrance) { GatherEntrance = geOn; AIPlayerSpikeMod.Log($"SWITCH-FILE gather entrance: {(geOn ? "ON (gatherentrance.on: an exit of the area asked ahead that the body walks in through is the way in)" : "OFF")}"); }
        // 목표 수 규칙 2단계: goalcount-chests.on adds the chests to a total step's count (AIGoalCount.Have). Read with or
        // without testcmds.on. Default (no file): 1단계, the bag only.
        bool gcChests = false;
        try { gcChests = File.Exists(Path.Combine(Dir, AIGoalCount.ChestSwitch)); } catch { }
        if (gcChests != GoalCountChests || !_gcLogged) { GoalCountChests = gcChests; _gcLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE goal count chests: {(gcChests ? "ON (goalcount-chests.on: a total step counts the bag and the chests)" : "OFF (a total step counts the bag only)")}"); }
        bool shareEmpty = false;
        try { shareEmpty = File.Exists(Path.Combine(Dir, AIShareRules.EmptySwitch)); } catch { }
        if (shareEmpty != ShareEmpty || !_seLogged) { ShareEmpty = shareEmpty; _seLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE share empty: {(shareEmpty ? "ON (share.empty.on: a smelt take with nothing for me and nothing received is Empty, not done)" : "OFF (a smelt take ends as before when nothing is left)")}"); }
        // 제련 겹침 3-6: smeltdefer.on (default off)
        bool sdOn = false;
        try { sdOn = File.Exists(Path.Combine(Dir, "smeltdefer.on")); } catch { }
        bool soOn = false, soDry = false;
        try { soOn = File.Exists(Path.Combine(Dir, "smeltoverlap.on")); soDry = File.Exists(Path.Combine(Dir, "smeltoverlap.dry")); } catch { }
        if (soOn != SmeltOverlap || soDry != SmeltOverlapDry || !_soLogged) { SmeltOverlap = soOn; SmeltOverlapDry = soDry; _soLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE smelt overlap: {(soOn ? (soDry ? "DRY (smeltoverlap.on + smeltoverlap.dry: the plans' smelt steps on a board and the take's wait counted when a plan comes, logged only)" : "ON (smeltoverlap.on: a take's wait of 90 s or more calls the upper LLM once — smelt_overlap; craftscript on only)") : "OFF (default; AIPlayers/smeltoverlap.on turns it on, smeltoverlap.dry with it counts only)")}"); }
        if (sdOn != SmeltDefer || !_sdLogged) { SmeltDefer = sdOn; _sdLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE smelt defer: {(sdOn ? "ON (smeltdefer.on: a smelt take whose result no later step uses, 60 s or more left, is deferred — not stood beside; craftscript on only)" : "OFF (default; AIPlayers/smeltdefer.on turns it on)")}"); }
        // 기지 자원 동기화 K2b: basestock.off (기본 켬, 2026-11-17); off from the start: no line (as before); turned off, the table's rows leave the board
        bool bsOff = false;
        try { bsOff = File.Exists(Path.Combine(Dir, BaseStockOffFile)); } catch { }
        bool bsOn = !bsOff;
        if (bsOn != BaseStock) { BaseStock = bsOn; AIPlayerSpikeMod.Log($"SWITCH-FILE basestock: {(bsOn ? "ON (default; the base chests are read from the server into one table every member plans with; AIPlayers/basestock.off turns it off)" : "OFF (basestock.off: the board's chest rows come from the members' memories again)")}"); if (!bsOn) AIBaseStockReader.SwitchedOff(); }
        // 상자분류정리 K3: chestsort.off (기본 켬, 2026-11-17); off from the start: no line (as before)
        bool chsOff = false;
        try { chsOff = File.Exists(Path.Combine(Dir, ChestSortOffFile)); } catch { }
        bool chsOn = !chsOff;
        ChestSort = chsOn;
        string chsSay = !chsOn ? (_chestSortSaid == null ? null : "OFF (chestsort.off: chests placed / crafted as before)")
            : ChestSortActive ? $"ON (default; with basestock + craftscript: {ChestSortBuild}; AIPlayers/chestsort.off turns it off)"
            : $"ON but inactive ({(!BaseStock ? "basestock.off" : "craftscript.off")} — 꺼진 것과 같음)";
        if (chsSay != null && chsSay != _chestSortSaid) { _chestSortSaid = chsSay; AIPlayerSpikeMod.Log($"SWITCH-FILE chestsort: {chsSay}"); }
        ChestRoleTable.UnusedOn = ChestSortActive;
        // 상자분류정리 D-S1: chestsort-defer.off (기본 켬) — a line only while chestsort is active (off: no line, as before)
        bool cdOff = false;
        try { cdOff = File.Exists(Path.Combine(Dir, AIChestSortDefer.SwitchOffFile)); } catch { }
        ChestSortDefer = !cdOff;
        string cdSay = !ChestSortActive ? null : cdOff ? "OFF (chestsort-defer.off: a store with no where outside every base goes to the main base's role chests at once, as before)"
            : "ON (a store with no where outside every base is carried and put into the role chests in the main base, or at once when the bag is full; AIPlayers/chestsort-defer.off turns it off)";
        if (cdSay != null && cdSay != _chestSortDeferSaid) { _chestSortDeferSaid = cdSay; AIPlayerSpikeMod.Log($"SWITCH-FILE chestsort defer: {cdSay}"); }
        // 폭발 벽 2차 2-8: dodge.off (TEST ONLY: D0 probe, X9) turns the lit-wall watch and the dodge off; read with or without testcmds.on
        bool dodgeOff = false;
        try { dodgeOff = File.Exists(Path.Combine(Dir, "dodge.off")); } catch { }
        if (dodgeOff != DodgeOff || !_dodgeLogged) { DodgeOff = dodgeOff; _dodgeLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE blast dodge: {(dodgeOff ? "OFF (dodge.off: no lit-wall watch, no dodge)" : "ON (every AI backs off a lit explosive wall; AIPlayers/dodge.off turns it off)")}"); }
        bool detOn = DetonateDefaultOn, detOnFile = false, detOffFile = false;
        try { detOnFile = File.Exists(Path.Combine(Dir, "detonate.on")); detOffFile = File.Exists(Path.Combine(Dir, "detonate.off")); } catch { }
        detOn = AIDetonateRules.AutoOn(DetonateDefaultOn, detOnFile, detOffFile);
        if (detOn != DetonateAuto || !_detLogged) { DetonateAuto = detOn; _detLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE detonate auto: {(detOn ? "ON (the gather script may light an explosive wall on a dig's way; AIPlayers/detonate.off turns it off)" : $"OFF ({(detOffFile ? "detonate.off" : "default; AIPlayers/detonate.on turns it on")})")}"); }
        AICombatSwitch.Refresh(Dir, test);   // 전투 스크립트 1a: combatscript.off (기본 켬) / combatwatch.on / combatmeasure.on
        if (cfOff != CloseFightOff) { CloseFightOff = cfOff; AIPlayerSpikeMod.Log($"TEST-ONLY close-fight candidate set: {(cfOff ? "OFF (closefight.off)" : "ON")}"); }
        // scene replay S0b (설계 3판 2.4, 7.2): pin.off reads the window live (the old behaviour, for the comparison);
        // worldprobe.on times the window's bookkeeping for the path search's tile facts (behaviour unchanged)
        if (pinOff != PinOff) { PinOff = pinOff; AIPlayerSpikeMod.Log($"TEST-ONLY value pinning: {(pinOff ? "OFF (pin.off: reads are live)" : "ON")}"); }
        if (probe != WorldProbe) { WorldProbe = probe; AIPlayerSpikeMod.Log($"TEST-ONLY world probe: {(probe ? "ON (worldprobe.on)" : "OFF")}"); }
        // scene replay S0 code review M2: minset.on builds only the minimal set (MinimalCandidates), so a short play gives
        // the common.minContinue / common.minWait shadow its 30 comparisons
        if (minSet != MinSet) { MinSet = minSet; AIPlayerSpikeMod.Log($"TEST-ONLY minimal choice set: {(minSet ? "ON (minset.on: every build is the minimal set)" : "OFF")}"); }
        if (trimOff != TrimOff) { TrimOff = trimOff; AIPlayerSpikeMod.Log($"TEST-ONLY combat build trim: {(trimOff ? "OFF (combattrim.off: every combat build is the full one)" : "ON")}"); }
        // logbg 구현 2 (review 6): logsync.on — the mod's Player.log lines written on the main thread at once again (for crash
        // hunting: nothing waits in the log queue when the process dies). Read with or without testcmds.on, like
        // analysisms.on: no line without the file. Read here, so a file put in before the start counts only from the first
        // Refresh (a brain tick in a world): the lines before it (EarlyInit, the join) still go through the writer thread
        bool logSync = false;
        try { logSync = File.Exists(Path.Combine(Dir, "logsync.on")); } catch { }
        if (logSync != _logSync) { _logSync = logSync; AIPlayerSpikeMod.SetLogSync(logSync); AIPlayerSpikeMod.Log($"SWITCH-FILE log sync: {(logSync ? "ON (logsync.on: every mod line goes to Player.log on the main thread at once, as before logbg; the frame waits for the disk again)" : "OFF (the mod's lines go to Player.log from the log writer thread)")}"); }
        // 보고 줄이기 M1: reportslim.off / reportslim.on (off wins, then on, else ReportSlimDefaultOn = on);
        // a line for the first state and at every change
        bool rsOn = ReportSlimDefaultOn, rsOnFile = false, rsOffFile = false;
        try { rsOnFile = File.Exists(Path.Combine(Dir, "reportslim.on")); rsOffFile = File.Exists(Path.Combine(Dir, "reportslim.off")); } catch { }
        rsOn = AIReportSlim.SwitchOn(ReportSlimDefaultOn, rsOnFile, rsOffFile);
        if (rsOn != ReportSlim || !_rsLogged) { ReportSlim = rsOn; _rsLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE report slim: {(rsOn ? "ON (the upper LLM's report keeps the state now and the recent part of each record, the rest as count lines; the bridge does not cut it; AIPlayers/reportslim.off turns it off)" : $"OFF ({(rsOffFile ? "reportslim.off" : "default; AIPlayers/reportslim.on turns it on")}: the report as before)")}"); }
        if (dl != DecisionLog) ToggleLog(dl);
        Flush();
    }
    private static bool _logSync;

    private static void ToggleLog(bool on)
    {
        if (on)
        {
            try
            {
                string path = Path.Combine(Dir, $"decisions-{DateTime.Now:HHmmss}.log");
                // the file is created (emptied, as the StreamWriter's create did) on the writer thread
                _dlBuf.Clear();
                _dlPath = path;
                DlWriter.Replace(path, "", AIRecordWriter.Utf8, null, DlFailed);
                DecisionLog = true;
                AIPlayerSpikeMod.Log($"TEST-ONLY decisionlog: ON -> {path}");
            }
            catch (Exception e) { AIPlayerSpikeMod.LogError("decisionlog: open failed", e); DecisionLog = false; _dlPath = null; }
        }
        else
        {
            Flush();
            DecisionLog = false;
            _dlPath = null;
            AIPlayerSpikeMod.Log("TEST-ONLY decisionlog: OFF");
        }
    }

    // the writer could not create / append the file (after its retries; on the main thread at Pump): off, as a failed
    // write turned it off before
    private static void DlFailed(string path)
    {
        if (_dlPath == null || !string.Equals(path, _dlPath, StringComparison.OrdinalIgnoreCase)) return;
        AIPlayerSpikeMod.LogError($"decisionlog: writing {path} failed (see the RECWRITE line); turning off");
        _dlBuf.Clear();
        ToggleLog(false);
    }

    // 실기 1판 D6: the file was flushed only by Refresh, and Refresh is called only from a brain tick that is not blocked
    // (AIBrain.Tick after AITestControl.BlocksBrain) — with every member held, or after the last decision of a run, what
    // was written stayed in the 64 KB buffer and the last "scene end" never reached the file. Flush is also called for
    // every scene mark (AIPlayerSpikeMod.Log), once a second from the mod frame (AITestControl.Frame) and at the
    // shutdown / world leave (Close).
    // logbg: Flush posts what is kept to the decision log's writer thread (the append happens there, normally within
    // milliseconds) and hands that writer's notes (a failed write) to the log; no file access here.
    public static void Flush()
    {
        if (_dlWriter != null) _dlWriter.Pump(m => AIPlayerSpikeMod.Log(m));
        if (_dlPath == null || _dlBuf.Length == 0) return;
        try { DlWriter.Append(_dlPath, _dlBuf.ToString(), AIRecordWriter.Utf8, 0, null, null, DlFailed); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("decisionlog: post failed; turning off", e); _dlBuf.Clear(); ToggleLog(false); return; }
        _dlBuf.Clear();
    }
    // The mod shuts down: what is kept is posted and written (1 s at most + 1 s join; no log line: the game is going away).
    public static void Close()
    {
        if (_dlWriter == null && _dlPath == null) return;
        if (_dlPath != null && _dlBuf.Length > 0) { try { DlWriter.Append(_dlPath, _dlBuf.ToString(), AIRecordWriter.Utf8); } catch { } }
        _dlBuf.Clear();
        _dlPath = null; DecisionLog = false;
        try { _dlWriter?.Stop(1000); } catch { }
    }

    public static void Write(string line)
    {
        if (_dlPath == null) return;
        // the bytes the StreamWriter wrote: "t=<s> [@Name ]" + line + Environment.NewLine (UTF-8 without BOM)
        _dlBuf.Append($"t={Time.realtimeSinceStartup:F2} {(AIAgent.InScope != null ? "@" + AIAgent.InScope.Name + " " : "")}").Append(line).Append(Environment.NewLine);
        if (_dlBuf.Length >= DlBufMax) Flush();
    }
}
