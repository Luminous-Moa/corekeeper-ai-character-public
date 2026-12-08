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
    public string stepText = "";     // a plan step's goal: the step's words with the code's mark, as plan.now shows it (AIPlanner.SetStepText); "" outside a plan
    public bool byCode;              // true when this goal came from a code-inserted plan step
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
    // the option's place; hasTile: a place was given (an option with none — continue, wait, a bag errand — has no tile, not (0,0))
    int2 _tile;
    public int2 tile { get => _tile; set { _tile = value; hasTile = true; } }
    public bool hasTile { get; private set; }
    public Entity entity = Entity.Null;
    // dig (TunnelSkill) parameters
    public bool digWall, digOpenEnough, digCombat;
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
    // came in; exploreVisits: the exit's own record (times gone through); exploreTo: the ids of
    // the rooms it leads into (null: not known); exploreUnexplored: no record of it yet, an exit of a space that is no dead end nor a
    // corridor back into it and is not walked now (the text says "미탐색"). The texts say the same; the scripts read these
    public bool exploreEntrance, exploreUnexplored; public int exploreVisits; public int[] exploreTo;
    // exploreDeadEndShape: the map's shape alone says dead-end corridor (no record: ExitValues.ShapeDeadEnd — the move rules read it);
    // exploreMouth: the exit's mouth cells and the way out at each, x · y · dir in threes (null: not known)
    public bool exploreDeadEndShape; public int[] exploreMouth;
    public string targetLabel = "";   // dig / craft / follow / retreat / step / combo: target description
    public WalkTargetKind walkTarget;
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
    public bool placePlanSlot, placeDebtFill;
    public int2 pickupStand; // edgepickup: required collection stand
    public bool pickupStandOnly, retreatInside; // separate from placing constraints
    internal (int2 from, IReadOnlyList<int2> path) retreatRoute;
    public int2 placeStand;  // place: the stand the option states (PlaceSkill walks there first, review F1)
    public bool digAvoidExplosive;   // 폭발 벽 2차 C4: offered on a way round the explosive walls (TunnelSkill.AvoidExplosive)
    public bool digExplosive;        // dig route crosses an explosive wall with no avoid route offered
    public string seenAgo = "";      // remembered ore: elapsed time since last observed
    public bool digWalkOnly;   // 기지 설계 review-b9-fix 꼭 2: offered on a walk-only way (no wall to break) — every plan of the walk keeps to one (TunnelSkill.WalkOnly)
    public bool digFillOnly;   // crossfill2 (사용자 결정 2026-11-25 "물러나기 할때도 … 메우면서 가는게 빠르면"): a walk that fills but never mines a wall (TunnelSkill.CloseWall = WallsClosed)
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
//   craftscript.off - the craft / give area runs as before: a plan that stops is held (AIPlanner.StepResult) and the
//                    give skill keeps no time limits, only its observation lines (InventorySkill). Default (no file): on.
//                    Read with or without testcmds.on.
public static class AITestSwitches
{
    public static bool CloseFightOff, DecisionLog, PinOff, WorldProbe, MinSet;
    public static bool TrimOff;   // 전투 판단지연 ①: combattrim.off — combat builds are never trimmed (AICombatMode.TrimForCombat), for the A/B comparison
    public static bool CraftScript = true;   // 실행층 정비 ①: false while AIPlayers/craftscript.off exists
    // the interaction record (AIActLog): false while AIPlayers/actlog.off exists — no act event, no mode / where / acts on the goal lines,
    // no ground on the farm skill's failure words (the records and the words as before)
    public static bool ActLog = true;
    private static bool _alLogged;
    private static bool _csLogged;
    // Retain the historical limited-edition slot in scene settings.
    public static readonly bool GatherMix = false;
    public static bool GoalCountChests;   // 목표 수 규칙 2단계: true while AIPlayers/goalcount-chests.on exists
    public static bool ChestSort;
    public static bool ChestSortActive => ChestSort && CraftScript;
    public const string ChestSortOffFile = "chestsort.off";
    private static string _chestSortSaid;
    // 상자분류정리 D-S1 (사용자 결정 C): true unless AIPlayers/chestsort-defer.off exists (기본 켬); read only with ChestSortActive
    // (AIShare.DeferActive) — a store with no where outside every base is carried until the main base (off: the K5 path, as before)
    public static bool ChestSortDefer = true;
    private static string _chestSortDeferSaid;
    // Summary string for the SWITCH-FILE chestsort log line.
    public const string ChestSortBuild = "K3~K7: 상자 늘리기·제작 막기 + 본 기지 상자 용도(chest-roles.json, 전초기지는 용도 없음) + 맡기기·store가 용도 상자로 + 보고 규칙 줄(빈 상자 수)·상자 용도 말 + 다시 정리(대기 작업·/ai <멤버> sort now|plan|off)";
    // AIWState.Init can run before the first Refresh, when ChestSort has not been read yet; active unless chestsort.off or craftscript.off exists.
    public static bool ChestSortActiveFromFiles()
    {
        bool Off(string f) { try { return File.Exists(Path.Combine(Dir, f)); } catch { return false; } }
        return !Off(ChestSortOffFile) && !Off("craftscript.off");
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
    // 분해대 되찾기 자동 (2026-11-25, 사용자 결정 "코드가 할 수 있는 간단한 일은 코드가 한다"; AIBrain.SalvTake.cs): an item put into
    // the salvage station and left there is taken back by the code at a step boundary (salvtake.on / salvtake.off, off wins); on by default
    public const bool SalvTakeDefaultOn = true;
    public static bool SalvTake = SalvTakeDefaultOn;
    private static bool _stLogged;
    // 시설 계획 겹침 (AIPlanner.StationIntent.cs): an answer's base station steps another member took first, or that came into the base
    // since its report, are taken out and told; on by default with craftscript, stationintent.off turns it off
    public static bool StationIntent = true;
    private static bool _siLogged;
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
        // crossfill: once a session, the game's wall blocks and bridges with their water / pit / lava flags (CROSSFILL-ITEMS); a plan batch
        // captures the bag's fill items and the bases' range (AITunnel.PlanBatch.FillCapsFor) and a dig walk fills the route's water / pit / lava tiles
        AIFillCrossGame.LogItemsOnce();
        if (AITunnel.PlanBatch.FillCapsFor == null) AITunnel.PlanBatch.FillCapsFor = AIFillCrossGame.Capture;
        // 분해대 되찾기 자동: salvtake.off / salvtake.on — off wins, then on, else SalvTakeDefaultOn. A line at the first state and every change
        bool stOnFile = false, stOffFile = false;
        try { stOnFile = File.Exists(Path.Combine(Dir, "salvtake.on")); stOffFile = File.Exists(Path.Combine(Dir, "salvtake.off")); } catch { }
        bool stOn = MoveStepRules.SwitchOn(SalvTakeDefaultOn, stOnFile, stOffFile);
        if (stOn != SalvTake || !_stLogged) { SalvTake = stOn; _stLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE salvage take: {(stOn ? $"ON (an item put into the salvage station and left there is taken back to the bag by the code at a step boundary, the station within {AIMaintenanceRules.AutoTakeNearTiles:F0} tiles and in view; AIPlayers/salvtake.off turns it off)" : $"OFF ({(stOffFile ? "salvtake.off" : "default; AIPlayers/salvtake.on turns it on")}: the decision model's '되찾기' choice only, as before)")}"); }
        // 목표 수 규칙 2단계: goalcount-chests.on adds the chests to a total step's count (AIGoalCount.Have). Read with or
        // without testcmds.on. Default (no file): 1단계, the bag only.
        bool gcChests = false;
        try { gcChests = File.Exists(Path.Combine(Dir, AIGoalCount.ChestSwitch)); } catch { }
        if (gcChests != GoalCountChests || !_gcLogged) { GoalCountChests = gcChests; _gcLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE goal count chests: {(gcChests ? "ON (goalcount-chests.on: a total step counts the bag and the chests)" : "OFF (a total step counts the bag only)")}"); }
        bool shareEmpty = false;
        try { shareEmpty = File.Exists(Path.Combine(Dir, AIShareRules.EmptySwitch)); } catch { }
        if (shareEmpty != ShareEmpty || !_seLogged) { ShareEmpty = shareEmpty; _seLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE share empty: {(shareEmpty ? "ON (share.empty.on: a smelt take with nothing for me and nothing received is Empty, not done)" : "OFF (a smelt take ends as before when nothing is left)")}"); }
        // 제련 겹침 3-6: smeltdefer.on (default off)
        // 시설 계획 겹침: stationintent.off; a line at the first state and every change
        bool siOff = false;
        try { siOff = File.Exists(Path.Combine(Dir, StationIntentParams.OffSwitch)); } catch { }
        if (!siOff != StationIntent || !_siLogged) { StationIntent = !siOff; _siLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE station intent: {(!siOff ? "ON (an answer's base station steps another member took first, or that came into the base since its report, are taken out and told — station_taken; craftscript on only; AIPlayers/stationintent.off turns it off)" : "OFF (stationintent.off: the answers' station steps as given, as before)")}"); }
        bool sdOn = false;
        try { sdOn = File.Exists(Path.Combine(Dir, "smeltdefer.on")); } catch { }
        bool soOn = false, soDry = false;
        try { soOn = File.Exists(Path.Combine(Dir, "smeltoverlap.on")); soDry = File.Exists(Path.Combine(Dir, "smeltoverlap.dry")); } catch { }
        if (soOn != SmeltOverlap || soDry != SmeltOverlapDry || !_soLogged) { SmeltOverlap = soOn; SmeltOverlapDry = soDry; _soLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE smelt overlap: {(soOn ? (soDry ? "DRY (smeltoverlap.on + smeltoverlap.dry: the plans' smelt steps on a board and the take's wait counted when a plan comes, logged only)" : "ON (smeltoverlap.on: a take's wait of 90 s or more calls the upper LLM once — smelt_overlap; craftscript on only)") : "OFF (default; AIPlayers/smeltoverlap.on turns it on, smeltoverlap.dry with it counts only)")}"); }
        if (sdOn != SmeltDefer || !_sdLogged) { SmeltDefer = sdOn; _sdLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE smelt defer: {(sdOn ? "ON (smeltdefer.on: a smelt take whose result no later step uses, 60 s or more left, is deferred — not stood beside; craftscript on only)" : "OFF (default; AIPlayers/smeltdefer.on turns it on)")}"); }
        bool chsOff = false;
        try { chsOff = File.Exists(Path.Combine(Dir, ChestSortOffFile)); } catch { }
        bool chsOn = !chsOff;
        ChestSort = chsOn;
        string chsSay = !chsOn ? (_chestSortSaid == null ? null : "OFF (chestsort.off: chests placed / crafted as before)")
            : ChestSortActive ? $"ON (default; with craftscript: {ChestSortBuild}; AIPlayers/chestsort.off turns it off)"
            : "ON but inactive (craftscript.off — 꺼진 것과 같음)";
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
        // hunting: nothing waits in the log queue when the process dies). Read with or without testcmds.on;
        // no line without the file. Read here, so a file put in before the start counts only from the first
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
        bool alOn = true;
        try { alOn = !File.Exists(Path.Combine(Dir, "actlog.off")); } catch { }
        if (alOn != ActLog || !_alLogged) { ActLog = alOn; _alLogged = true; AIPlayerSpikeMod.Log($"SWITCH-FILE act log: {(alOn ? "ON (an act event per failed farm tile / range and per ground fix; mode, where and acts on the goal lines; AIPlayers/actlog.off turns it off)" : "OFF (actlog.off: no act event, the goal lines and the farm failure words as before)")}"); }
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
