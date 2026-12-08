// AIBrain decision prompt input construction, fight/heading notes, JSON serialization and text helpers.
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

public static partial class AIBrain
{
    // ------------------------------------------------------------------ candidates and input

    private static string _blockNote { get => S._blockNote; set => S._blockNote = value; }

    // The block note and whether it holds a tool-short block, always written together (refactor S2, review F5).
    internal static void SetBlockNote(string note, bool toolShort) { S._blockNote = note; S._blockToolShort = toolShort; }
    internal static string BlockNoteNow => S._blockNote ?? "";   // 3차 실기 (C, D): the "갈 수 없는 대상" facts for the upper LLM

    // refactor S2b: the flag decides; with the test switch, the sentence is compared (TOOLSHORT-MISMATCH)
    private static bool ToolShortRule(string note, bool flag, string where)
    {
        if (AITestSwitches.Test)
        {
            string mm = AIOutcomes.Mismatch("toolshort-" + where, AIOutcomes.ToolShortText(note), flag, $"note='{Trim(note, 120)}'");
            if (mm != null) AIPlayerSpikeMod.Log("TOOLSHORT-MISMATCH " + mm);
        }
        return flag;
    }

    internal static bool _inCombat { get => S._inCombat; set => S._inCombat = value; }
    private static World _server { get => BC._server; set => BC._server = value; }

    // Observed (not game-data) estimate of hits and seconds to kill with this weapon, or "unknown".
    private static bool _weaponBroken { get => BC._weaponBroken; set => BC._weaponBroken = value; }   // set by BuildCandidates: the weapon the attack skill will use is broken (durability 0)
    private static string KillEstimate(ObjectID weapon, int enemyHp)
    {
        if (weapon == ObjectID.None) return "처치 시간 모름(무기 없음).";
        if (AIVitals.HitStats(AIVitals.HitKey(weapon, _weaponBroken), out float per, out float sec))
        {
            int hits = (int)math.ceil(enemyHp / math.max(1f, per));
            // 전투-근접결함 F3 / D3: the observed gap is between landed hits (misses and walking up within 2 s in it); the game's
            // swing interval is said apart (melee live run: CopperSword "타격 간격 약 0.9초" while its cooldown is 0.4 s)
            float swingCd = 0f;
            if (_server != null && AIVitals.WeaponData(_server, weapon, out _, out float wcd)) swingCd = wcd;
            return AIWeaponWords.KillEstimate(weapon.ToString(), _weaponBroken, per, sec, swingCd, hits);
        }
        if (_server != null && AIVitals.WeaponData(_server, weapon, out int dmg, out float cd))
        {
            int hits = (int)math.ceil(enemyHp / (float)dmg);
            return $"{weapon} 게임 자료 기본 피해 {dmg}{(cd > 0 ? $", 쿨다운 {cd:F2}초" : "")} → 대략 {hits}타(스킬·방어{(_weaponBroken ? "·부서진 상태" : "")} 반영 안 됨, 실제는 다를 수 있음).";
        }
        return $"처치 시간 모름({weapon} 피해를 아직 못 봄).";
    }

    // detour (검수 H1): with the detour check (plan.alt) — a cached plan made without it does not serve such a call; one
    // made with it serves every call (its first way is the same). The cache's `seen` field holds the flag (1 = checked).
    // Seconds to kill an enemy with this much health (observed weapon stats), -1 if unknown.
    private static float KillSeconds(ObjectID weapon, int enemyHp)
    {
        if (weapon == ObjectID.None || !AIVitals.HitStats(AIVitals.HitKey(weapon, _weaponBroken), out float per, out float sec)) return -1f;
        return (int)math.ceil(enemyHp / math.max(1f, per)) * sec;
    }

    // What a fight with this enemy looks like from this character's own experience: time to kill it (observed damage
    // per hit and hit interval), the damage this kind did to it and how often, hence how many hits and seconds until it
    // would be down at its health now, and how often it went down near this kind. Unknowns are said to be unknown.
    // Facts only; the decision model weighs them (no program rule like "do not attack a strong enemy").
    private static string FightNote(ObjectID weapon, SeenEnemy e, int myHp, int defNow = -1, int maxNow = 0)
    {
        // 전투-동료보호: few observations or a one-hit down from this kind do not give "N번 맞으면 쓰러짐" (AITakenFacts;
        // live run 3 down #1, review G1). 전투-근접결함: the one-hit down inside the words (F3), whole sentences (review fix 6).
        bool has = AIVitals.TakenStats(e.id, out float per, out int n);
        float gap = AIVitals.TakenGap(e.id, out float g) ? g : -1f;
        return KillEstimate(weapon, e.health) + AITakenFacts.FightTail(has, n, per, AIVitals.LethalHit(e.id), myHp, gap, AIVitals.DownsNear(e.id), KillSeconds(weapon, e.health), LethalCtxOf(e.id, defNow, maxNow));
    }

    private static string TakenNote(ObjectID enemy, int defNow = -1, int maxNow = 0)
    {
        int lethal = AIVitals.LethalHit(enemy), downs = AIVitals.DownsNear(enemy);
        string extra = downs > 0 ? $" 이 종류 근처에서 쓰러진 기록 {downs}번." : "";
        bool known = AIVitals.TakenStats(enemy, out float per, out int n);
        return AITakenFacts.Short(known, n, per, lethal, LethalCtxOf(enemy, defNow, maxNow)) + extra;   // 전투-근접결함 F3: the one-hit down is one sentence inside Short
    }
    // 전투-근접결함 re-review 3: the one-hit record's defense / max health and the AI's now
    private static LethalCtx LethalCtxOf(ObjectID enemy, int defNow, int maxNow)
    {
        AIVitals.LethalContext(enemy, out int def, out int max);
        return new LethalCtx(def, max, defNow, maxNow);
    }
    private static readonly Dictionary<string, float> _fullLog = new Dictionary<string, float>();
    // An enemy within 4.5 tiles (keep away is offered) or two within 6 (the multi-enemy line): a close fight.
    // 단계 3: an enemy that cannot come (behind walls / a closed door, judged in this build: AIEdge.ObserveThreat) is not in the close fight
    private static bool CloseFight(AIObservation o) => o.enemies.Exists(x => x.dist <= 4.5f && !AIEdge.LastAssessedCannotCome(x.entity)) || o.enemies.FindAll(x => x.dist <= 6f && !AIEdge.LastAssessedCannotCome(x.entity)).Count >= 2;
    private static bool _closeSet { get => BC._closeSet; set => BC._closeSet = value; }   // the last candidate build used the close-fight set
    private static string _setLog { get => BC._setLog; set => BC._setLog = value; }   // for the SEND log: " set=close-fight", " set=all(close-fight off)" or ""
    private static string _swarmLog { get => BC._swarmLog; set => BC._swarmLog = value; }   // the last input's swarm line, for the SEND log (per call, so not per character state)
    private static string DirName(float2 v) => math.abs(v.x) >= math.abs(v.y) ? (v.x >= 0 ? "동" : "서") : (v.y >= 0 ? "북" : "남");

    // Where a movement option goes relative to the enemies in the fight (within combatRange), so that moves that look
    // alike (keep away, retreat, an explore walk, following someone) can be told apart by the decision model: toward
    // them, away from them, or sideways. Empty when no enemy is in combat range. A fact, not advice.
    // The running movement (keep away, retreat, an explore walk or dig, following) and the tile its next steps go to;
    // set by BuildCandidates. A movement option whose first steps go the same way gets a note: switching would not
    // change where the character goes now, only restart the action (keep away <-> retreat every 0.3-0.7 s at 1-2 tiles
    // from 2-3 enemies, Gemini, ai2 swarm3).
    private static string _curMoveName { get => BC._curMoveName; set => BC._curMoveName = value; }
    private static int2? _curMoveTo { get => BC._curMoveTo; set => BC._curMoveTo = value; }
    private static string SameWay(AIObservation o, int2 target)
    {
        if (!_curMoveTo.HasValue) return "";
        float2 me = o.pos.xz, a = (float2)_curMoveTo.Value - me, b = (float2)target - me;
        if (math.length(a) < 0.5f || math.length(b) < 0.5f) return "";
        return math.dot(math.normalize(a), math.normalize(b)) > 0.7f ? $" 지금 하는 {_curMoveName}과(와) 처음 가는 쪽이 같음({DirName(b)}쪽): 바꿔도 당장 움직이는 쪽은 거의 같고, 지금 행동은 멈추고 이 행동이 처음부터 시작됨." : "";
    }

    private static string Toward(AIObservation o, int2 target)
    {
        string h = Heading(o, (float2)target);
        return h == "" ? "" : h + SameWay(o, target);
    }
    // 전투-근접결함 review 고칠 것 3: the one heading phrase (AIHeading.Toward) for the options and the running walks' text
    internal static string Heading(AIObservation o, float2 target)
    {
        var fight = new List<(float x, float y)>();
        foreach (var e in o.enemies) if (e.dist <= Settings().combatRange) fight.Add((e.pos.x, e.pos.z));
        return AIHeading.Toward(o.pos.x, o.pos.z, target.x, target.y, fight);
    }

    // One line about the fight as a whole when several enemies are close (the per-enemy facts are on the attack options):
    // how many within 3 and 6 tiles, of which kinds and sides, the damage taken in the last 5 s and what that rate means
    // for this health. Facts only.
    private static string SwarmNote(AIObservation o)
    {
        var near = o.enemies.FindAll(x => x.dist <= 6f);
        if (near.Count < 2) return "";
        int c3 = near.FindAll(x => x.dist <= 3f).Count;
        var kinds = new Dictionary<ObjectID, int>(); var sides = new Dictionary<string, int>();
        foreach (var e in near)
        {
            kinds.TryGetValue(e.id, out int k); kinds[e.id] = k + 1;
            string s = DirName(e.pos.xz - o.pos.xz); sides.TryGetValue(s, out int n); sides[s] = n + 1;
        }
        var ks = new List<string>(); foreach (var kv in kinds) ks.Add($"{kv.Key} {kv.Value}");
        var ss = new List<string>(); foreach (var kv in sides) ss.Add($"{kv.Key} {kv.Value}");
        int lost = -AIVitals.HpChange(5f, Time.realtimeSinceStartup);
        string rate = lost > 0 ? $", 최근 5초에 받은 피해 {lost}(초당 약 {lost / 5f:F0}) → 이 속도면 체력 {o.health}이 약 {o.health / math.max(0.1f, lost / 5f):F0}초에 0" : ", 최근 5초에 받은 피해 없음";
        return $"여러 적과 싸우는 중: 6칸 안 적 {near.Count}마리({string.Join(", ", ks)}), 그중 3칸 안 {c3}마리; 방향 {string.Join(", ", ss)}{rate}.";
    }

    private static string BuildInput(World server, Entity player, AIObservation o, string trigger, List<AICandidate> cands)
    {
        var sb = new StringBuilder();
        sb.Append($"너는 Core Keeper(2D 탑뷰 채굴·생존 게임) 속 캐릭터 '{AIAgent.Cur.Name}'의 다음 행동 하나를 고른다. 목표를 이루는 데 지금 가장 알맞은 행동을 고르고, 적과 체력 같은 위험도 고려한다.\n");
        string prog = "";
        if (Goal.kind == GoalKind.Gather || Goal.kind == GoalKind.Craft)
        {
            // 선택지 사실 결함 ③ (2026-11-10): say what the count counts (since this step started), with the count then and now
            // 목표 수 규칙: a total step says the bag total (AIGoalCount.TotalLine), a more step the gain since it started
            AIGoals.StepProgress(server, player, out var gcHave, out long got, out int c, out _);
            prog = " — " + (Goal.countIs == AIGoalCount.Total ? AIGoalCount.TotalLine(Goal.itemName, Goal.count, gcHave)
                : ExpeditionReportText.Progress(got, Goal.count, Goal.startCount, c, Goal.kind == GoalKind.Gather && AIExpedition.RestartedSameGoal(Goal)));
            // S2: a gather goal counts the whole carried buffer (worn gear too) while the 가방 line counts the main inventory
            if (Goal.kind == GoalKind.Gather) { AIBody.MainCounts(server, player).TryGetValue(Goal.item, out int m); prog += AIBagText.GoalCountNote(c, m); }
        }
        sb.Append($"목표: {Goal.Text}{prog}.\n");
        // 전투 판단지연 ① 검수 F4·F5 (user: "전투에 필요지 않은 정보는 다 연산에서 빼"): a trimmed combat build's input leaves out
        // the lines no combat choice uses — neither made nor sent: the life list, the gather/move report, the work observation,
        // the bag / outside / old-grave / bag-menu / maintenance lines (the worn gear stays), the search memory, the base, farm
        // and cook lines. The goal, the own state, gear trouble, view, the running action, results, players, the fight and the
        // blocked combat facts stay.
        bool cmTrim = S._cmTrimmed;
        if (!cmTrim)
        {
        // stage 3 T (AIInputTrim): a closed life list says nothing for a goal that never uses it
        if (AILife.Cursor.Open || !AIInputTrim.MenuFree(Goal.kind)) sb.Append(AILife.Report()).Append('\n');
        sb.Append(AIInputTrim.ExpeditionLine(AIExpedition.PromptReport())).Append('\n');   // 토큰 절감 ①: the action model's compact report
        }
        if (Goal.kind == GoalKind.None) sb.Append($"자기 방어 중: 목표는 없지만 {_sdWhy}. 싸우기·피하기·물러나기·먹기·기다리기 가운데 고른다. 위협이 보이지 않으면 자기 방어는 저절로 끝나고, 목표가 없으면 새 적·피해 같은 일이 생길 때까지 다시 묻지 않는다.\n");
        sb.Append($"최근 실행 관측: {ExecutionObservation}.\n");
        string workObs = cmTrim ? "" : AIInputTrim.WorkObservation(AIGoals.Observation, ExecutionObservation);   // stage 3 T
        if (!cmTrim) sb.Append($"작업 관측: {(workObs == "" ? "" : workObs + ". ")}{(AIGoals.MeasuredStep(Goal) ? "이 단계는 완료 조건(수량·도착·결과)이 충족되면 프로그램이 완료함" : "이 단계는 측정 완료 조건이 없어 위쪽 LLM이 끝낼 때를 정함")}. 지금 동작은 stop_action으로 중단하고 목표는 유지할 수 있음. 큰 계획 변경은 request_plan으로 요청.\n");
        sb.Append($"내 상태: 위치 ({o.pos.x:F0},{o.pos.z:F0}), 체력 {o.health}/{o.maxHealth}, 배고픔 {o.hunger}({AIFood.Meaning(o.hunger)}), 손에 든 것 {AIPlanReport.HandText(server, player, o)}.{RunningStateSafe(server, player)}\n");   // 사실 수정 2026-11-09: a running food effect (also on its eat option)
        // 2026-11-08 장비 상태: the same words as the upper LLM's report (Core/AIGearWear), only when a tool / weapon is worn or broken
        { string gearTrouble = ""; try { gearTrouble = AIGearWear.TroubleSummary(AIGearState.Read(server, player)); } catch { } if (gearTrouble != "") sb.Append($"장비 상태: {gearTrouble}.\n"); }
        sb.Append($"보이는 범위(사람 화면 크기 {o.half.x * 2:F0}x{o.half.y * 2:F0}칸, 어둠 미반영): 걸을 수 있는 칸 {o.walkable}, 벽 {o.walls}(광석 {o.ores}), 적 {o.enemies.Count}, 떨어진 아이템 {o.items.Count}.\n");
        if (cmTrim) sb.Append(AIInventory.WornText(server, player)).Append(".\n");   // 검수 F5: of the bag lines only the worn gear
        else
        {
        // N8: the main inventory only (the slots every bag action uses); other slots that are not worn / pouch apart
        var invs = new List<(string, int)>();
        foreach (var kv in AIBody.MainCounts(server, player)) invs.Add((kv.Key.ToString(), kv.Value));
        sb.Append(AIBagText.BagLine(invs)).Append('\n');
        string outside = AIBagText.OutsideLine(AIBody.OutsideMain(server, player), AIInventory.MainStart(server, player), AIInventory.MainEnd(server, player));
        if (outside != "") sb.Append(outside).Append('\n');
        string oldGraves = AIGrave.OldGravesLine();   // N9: own graves in view not offered (loss unknown), one fact line
        if (oldGraves != "") sb.Append(oldGraves).Append('\n');
        sb.Append(AIInventory.PromptLine(server, player)).Append('\n');
        if (AIInventoryMenu.Active || !AIInputTrim.MenuFree(Goal.kind)) sb.Append(AIInventoryMenu.PromptLine()).Append('\n');   // stage 3 T
        string maint = AIMaintenance.Report(server, player) + AIMaintenanceRules.ReportTail;
        if (!AIInputTrim.DropMaintenanceLine(maint, Goal.kind)) sb.Append(maint).Append('\n');   // stage 3 T
        }
        var cur = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current : null;
        sb.Append($"지금 하는 일: {(cur == null ? "없음(서 있음)" : $"{cur.Name} {cur.Key} {Time.realtimeSinceStartup - cur.StartTime:F0}초째")}.{(cur != null ? AIBody.DoorStepNote : "")}\n");   // 검수 F7
        if (cur != null && cur.ExecutionObservations.Count > 0) sb.Append($"{AIExecLabel.RunLine(cur.ObservationGoalText, cur.ObservationGoalRevision, cur.Run, AIGoals.GoalRevision, Goal.Text)}에서 관측한 조건: {string.Join(" / ", cur.ExecutionObservations)}.\n");
        if (cur != null) sb.Append($"지금 동작: {(AIMotion.AtBoundary ? "끊기 좋은 때(휘두르기·한 칸 걸음 사이)" : AIMotion.Mid)}. 다른 행동을 고르면 프로그램은 지금 동작이 끝나는 때(게임의 휘두르기 쿨다운·한 칸 걸음·먹기 끝)에 바꾸고, 크게 맞거나 적이 바로 옆에 붙으면 바로 바꾼다.\n");
        if (_held != null)
        {
            HeadFields(_held, out string hMode, out string hItem);
            sb.Append(AIHeldLine.Text(_held.kind, _held.key, _held.actionMode, _held.desc, hItem, _held.targetLabel, _held.hasTile, _held.tile.x, _held.tile.y, cands.ConvertAll(c => (c.value, c.kind, c.key, c.actionMode)), hMode)).Append('\n');
        }
        // combat stage 2 (step-1 part, 3-판단시험.md T4/T6): in a close fight with a charging enemy the history lines (downs this
        // session, damage per hit of this kind, the last four results) pulled the choice toward leaving the fight; there
        // the input says what matters now (the charge facts below, the damage of one charge) and only the latest result.
        // The memory itself is unchanged.
        bool bruteFight = !string.IsNullOrEmpty(BC._bruteObs);
        string swh = SwitchHistory(Time.realtimeSinceStartup, bruteFight);
        if (swh != "") sb.Append(swh + "\n");
        if (bruteFight) sb.Append($"직전 행동 결과: {_recent.Last ?? "없음"}.\n");
        else sb.Append($"최근 결과: {_recent.Text()}.\n");   // 토큰 절감 ④: last 20 in full, earlier ones counted per kind
        sb.Append($"화면에 보이는 다른 플레이어: {AITeammates.Summary(AITeammates.Last)}. 다른 플레이어는 같은 편이라 공격 대상이 아니다.\n");
        if (o.enemies.Count > 0) sb.Append($"전투 상황: 보이는 적 {o.enemies.Count}, 가장 가까운 적 {o.enemies[0].id} {o.enemies[0].dist:F1}칸, 최근 5초 내 체력 변화 {AIVitals.HpChange(5f, Time.realtimeSinceStartup):+0;-0;0}{(bruteFight ? "" : $", 이번 접속 쓰러짐 {AIVitals.Downs}번")}. 프로그램은 스스로 피하거나 물러나지 않는다(고른 행동만 함).\n");
        if (!string.IsNullOrEmpty(BC._postExitLine) && !AICombatChoices.On) sb.Append(BC._postExitLine).Append('\n');   // 전투-근접결함 F7: right after "전투 상황:"
        string swarm = SwarmNote(o); _swarmLog = swarm;
        if (swarm != "") sb.Append(swarm + "\n");
        if (bruteFight) sb.Append(BC._bruteObs);
        if (!string.IsNullOrEmpty(_skippedNote)) sb.Append($"지난 실패로 잠시 후보에서 뺀 대상: {_skippedNote}.\n");
        if (!cmTrim) sb.Append($"탐색 기억(이 월드): {AIMemory.Summary()}{(Goal.kind == GoalKind.Gather ? $", 그중 목표 품목 광석 {AIMemory.CountOres(Goal.item)}곳" : "")}. 기억은 마지막으로 본 때의 정보다.\n");
        if (cmTrim) { if (!string.IsNullOrEmpty(S._cmBlockNote)) sb.Append($"갈 수 없는 대상: {S._cmBlockNote}.\n"); }   // 검수 F5: its combat facts
        else if (!string.IsNullOrEmpty(_blockNote)) sb.Append($"갈 수 없는 대상: {_blockNote}.\n");
        if (!string.IsNullOrEmpty(S._heldNote)) sb.Append(S._heldNote).Append('\n');   // D2 / 검수 작은 것 8: "선제공격 안 하는 적: …"
        if (AICombatChoices.On && !string.IsNullOrEmpty(AICombatChoices.Input)) sb.Append(AICombatChoices.Input).Append('\n');   // 전투 선택지정비: the mode, the held weapon, the attack tells
        // 검수 고칠 것 3: a hit with no enemy that could be hitting does not enter the combat mode; it is a fact in the usual set
        else if (!AICombatChoices.On && AIVitals.HurtRecently(AIBaseGuard.HurtSeconds, Time.realtimeSinceStartup))
        { string hc = AIVitals.RecentHurtCause(Time.realtimeSinceStartup); sb.Append(AICombatMode.HurtNoFoe(AIVitals.HpChange(AIBaseGuard.HurtSeconds, Time.realtimeSinceStartup), hc)).Append('\n'); }
        if (!string.IsNullOrEmpty(_edgeMoreNote)) sb.Append(_edgeMoreNote + ".\n");   // recheck N4
        if (!S._cmPrepSkipped && !string.IsNullOrEmpty(_prepNote)) sb.Append($"준비 길(제작): {_prepNote}.\n");   // 7-실기2분석 4번: not in a combat build (no stale line)
        if (!cmTrim)
        {
        string baseLine = AIBase.PromptLine(server, player, o);
        if (baseLine != "") sb.Append(baseLine + "\n");
        string farmLine = AIFarm.PromptLine(server, player, o);
        if (farmLine != "") sb.Append(farmLine + "\n");
        string cookLine = AICook.PromptLine(server, player, o);
        if (cookLine != "") sb.Append(cookLine + "\n");
        }
        sb.Append($"지금 다시 판단하는 이유: {AIInputTrim.Reason(TravelSightingText.Note(trigger, (x, y) => AIVision.CanSee(o.pos, new float2(x, y))), ExecutionObservation)}.");   // 선택지 사실 결함 ④   // stage 3 T
        return sb.ToString();
    }

    // 검수 작은 것 7: the running food effect part never fails the whole decision input
    private static string RunningStateSafe(World server, Entity player)
    {
        try { return AIItems.RunningStateLine(server, player); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("brain: running food effect line failed", e); return ""; }
    }

    private static string BuildJson(string input, List<AICandidate> cands)
    {
        string result = null;
        foreach (var step in BuildJsonSteps(input, cands, value => result = value)) { }
        return result;
    }

    private static IEnumerable<int> BuildJsonSteps(string input, List<AICandidate> cands, Action<string> complete)
    {
        // 할당줄이기 alloc1 A6 (impl-5.md): the builder sized for the whole body at once (it no longer grows chunk by chunk)
        int size = 2048 + (input?.Length ?? 0); foreach (var c in cands) size += 40 + (c.value?.Length ?? 0) + (c.desc?.Length ?? 0);
        var sb = new StringBuilder(size);
        sb.Append("{\"model\":").Append(Q(Settings().model));
        sb.Append(",\"input\":").Append(Q(input));
        sb.Append(",\"questions\":[{\"type\":\"choice\",\"name\":\"action\",\"instructions\":");
        sb.Append(Q($"목표와 지금 상황에서 {AIAgent.Cur.Name}가 다음에 할 선택 하나를 고르시오. 생활 목록 조회는 현재 몸 행동·대기 선택·목표를 유지한다. 몸 동작과 가방 메뉴 선택은 다르다. 인벤토리 진입·분류·물품·인자 선택·뒤로·선택 전체 취소는 선택 단계만 바꾸고 현재 몸 동작과 원래 부탁을 유지한다. 물품 조작은 필요한 인자를 고른 뒤 최종 실행 항목을 골랐을 때만 한다. 현재 상황과 위험을 함께 보고, 지금 하는 행동(계속하기)이 여전히 알맞으면 이어 간다. 새로운 몸 동작을 고르면 그 동작은 처음부터 시작한다. 몇 번 맞으면 쓰러지는지와 가는 쪽이 적 쪽인지를 보고, 쓰러질 위험이 크면 적에게서 멀어지는 행동을 앞에 둔다."));
        sb.Append(",\"choices\":[");
        for (int i = 0; i < cands.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append("{\"value\":").Append(Q(cands[i].value)).Append(",\"description\":").Append(Q(cands[i].desc)).Append('}');
            yield return 0;
        }
        sb.Append("]}]}");
        complete(sb.ToString());
    }

    private static string Q(string s)
    {
        // alloc1 A6: the thread's builder again (cleared), not a new one grown from 16 characters for every text: the same text
        var sb = _qsb ?? (_qsb = new StringBuilder(1024));
        sb.Clear().Append('"');
        foreach (char ch in s)
        {
            switch (ch)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (ch < 0x20) sb.Append($"\\u{(int)ch:x4}"); else sb.Append(ch);
                    break;
            }
        }
        string q = sb.Append('"').ToString();
        if (sb.Capacity > QKeepChars) _qsb = null;   // a very long text's builder is not kept
        return q;
    }
    [ThreadStatic] private static StringBuilder _qsb;
    private const int QKeepChars = 1 << 16;

    internal static string Trim(string s, int n) => string.IsNullOrEmpty(s) || s.Length <= n ? s : s.Substring(0, n) + "…";

    // Ore overlay tile -> dropped object, via the same tile→object map the game uses (null when unknown).
    internal static bool TryOreObject(World server, int tileset, out ObjectID obj)
    {
        obj = ObjectID.None;
        try
        {
            var em = server.EntityManager;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<TileWithTilesetToObjectDataMapCD>()))
            {
                if (q.CalculateEntityCount() != 1) return false;
                var lookup = q.GetSingleton<TileWithTilesetToObjectDataMapCD>().lookup;
                if (lookup.TryGetValue((TileType.ore, (Tileset)tileset), out ObjectDataCD od)) { obj = od.objectID; return true; }
            }
        }
        catch { }
        return false;
    }
}
