// assemble.test.mjs — the one assembly of the first input (assemble.mjs), no CLI, no LLM:
//  1. plan.mjs decisions (assemble-drive.mjs: host_said, goal_done, back_up, periodic; no side block / every prefetched block
//     and the lasting block) send the same brief and turn as the bridge of e56cf7005 did with this brief.md (GOLDEN: their hashes there, its brief.md replaced by this one);
//  2. assemble() = the assembly plan.mjs did inline before it (ref below, those lines as they were), byte for byte, on the
//     live reports with their memory, every order of present blocks, the selection on / brief whole / off;
//  3. a selection that throws: the whole brief and the report as they are, sel null, selErr, the error;
//  4. Tools/prompt-compare/rebuild.mjs loads this assemble.mjs from the tree and its scene rebuild goes through it, giving
//     what its lines for a tree without it give.
// Run: node test/assemble.test.mjs   (needs the game graph: KG_DATA or Tools/knowledge/data)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { findGame, createMemoryOpener, memoryIndex } from '../memory.mjs';
import { viewForCall } from '../select-retrieve.mjs';
import { createSelector } from '../select.mjs';
import { reportTurn } from '../recall-loop.mjs';
import { assemble, BLOCK_ORDER } from '../assemble.mjs';
import { drive, liveWorld, liveReports, briefRawOf, SCENES, W, NOW } from './assemble-drive.mjs';
import { makePlanBody, makeSideBundle, goalFrom, eventsFrom } from './report-fixture.mjs';
import { loadTree, rebuildScene } from '../../prompt-compare/rebuild.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const { game } = findGame();
if (!game) { console.log('assemble: needs the game graph (KG_DATA)'); process.exit(2); }

// ---- 1. the decisions against the golden hashes on assemble-drive.mjs (body.stock v2; structured expedition_observation.near list)
const GOLDEN = {
  'host_said/none': '2e378a1668fb9b5f', 'goal_done/none': '38645994475e7718', 'back_up/none': '7a9c978bfb630106', 'periodic/none': '19db8c5f5dd2f456',
  'host_said/all': '2fcc903458ffe80f', 'goal_done/all': 'd3c6634c4b9d5737', 'back_up/all': '8e244bd1970b5a22', 'periodic/all': 'd3d0644a4a308082',
};
const OLD_GOLDEN_F0F4DEAE2 = {
  'host_said/none': '089e505ce7764a1f', 'goal_done/none': '95e9a3224340fde9', 'back_up/none': '0800b95e38499885', 'periodic/none': 'b86080f13ab9e0f0',
  'host_said/all': 'f942b019ebaf6322', 'goal_done/all': '6aedb70a807f5f7a', 'back_up/all': '851c00642436af5b', 'periodic/all': 'd9e1bbc0567b80c8',
};
const OLD_GOLDEN_5DFAECAA9 = {
  'host_said/none': 'a3bf4f52758ecc48', 'goal_done/none': 'cdc586e5a6e2e8a3', 'back_up/none': 'fe8dd9de586639bb', 'periodic/none': 'fbaec974029e34dd',
  'host_said/all': '832f12d4a522bc3b', 'goal_done/all': '1edc2a26e1af0eb7', 'back_up/all': 'e51dd440647a4492', 'periodic/all': 'dfb26921fa78960f',
};
const OLD_GOLDEN_44EBA6C4B = {
  'host_said/none': '68a1a7ff1c8ac43e', 'goal_done/none': '6260e4945f7665d9', 'back_up/none': 'a89163d468f8d824', 'periodic/none': '1bd7022cbd22904a',
  'host_said/all': 'd1d459aa29c1cace', 'goal_done/all': 'c18545ed6e6a9099', 'back_up/all': '546967e9e6d744a6', 'periodic/all': 'c3d37c82d010cabd',
};
const OLD_GOLDEN_0C6D7AE5F = {
  'host_said/none': 'dd0bd0408831be03', 'goal_done/none': '4a981ebafd54316e', 'back_up/none': 'c1dcd7e55b04f2a9', 'periodic/none': '12d5cbbe39d4fea1',
  'host_said/all': '02181ad2ce710a27', 'goal_done/all': '212217dddfe699e6', 'back_up/all': '0633f82e12426ea3', 'periodic/all': '6c577603604a5c19',
};
const OLD_GOLDEN_8D54D826B = {
  'host_said/none': 'd8f1bfce034ef944', 'goal_done/none': '393d357aa26b45d1',
  'host_said/all': 'cade5d5207cfe6c2', 'goal_done/all': '1e6688fa3caecff2',
};
const BRIEF_STAGE6_REVERT_PAIRS = [
  // line 3
  [
    '(채집·제작·이동·농사·정비·전투 규칙. 위험할 때 물러나기와 가방 음식 먹기도 규칙이 한다). 따라가기는 이동 규칙, 해제·잠자기·물품 사용은 제작 규칙이 맡는다. 목표가 없으면 대기 작업·정리 또는 사건에 필요한 반응을 하고 평소에는 선다. 들고 다니는 칸이 모두 차면 프로그램이 안전할 때 한 번 가방을 정렬한다. 가득 참에 따른 자동 정렬은 빈칸이 생겼다가 다시 차야 반복한다.',
    '(채집·제작·이동·농사·정비·전투 규칙. 위험할 때 물러나기와 가방 음식 먹기도 규칙이 한다). 규칙이 맡지 않는 follow·unequip과 목표 없음(계획이 빈 동안의 대기 작업·정리 대기는 제작 규칙)은 행동 판단기(따로 도는 아래층 판단 모델)가 고른다.',
  ],
  // line 5
  [
    '지금 싸움(치기·피하기·물러나기·먹기)은 전투 규칙이 전담한다(싸움 끝이나 반복 정체·도주 차단·비상 정지 같은 이상 상황만 위쪽 보고로 올라온다).',
    '지금 싸움(치기·피하기·물러나기·먹기)은 전투 규칙이 전담한다(행동 판단기로 넘기지 않고, 싸움 끝이나 반복 정체·도주 차단·비상 정지 같은 이상 상황만 위쪽 보고로 올라온다).',
  ],
  // line 10 (goal_stalled)
  [
    'goal_stalled 진행 불가(사용 입력 뒤 결과를 확인하지 못한 경우도 why_ended에서 구별), fight_end',
    'goal_stalled 진행 불가, fight_end',
  ],
  // line 10 (action_replan)
  [
    '진척 없이 같은 자리에서 같은 선택만 되풀이함, 자리를 떠나기 전',
    '진척 없이 같은 자리에서 같은 선택만 되풀이함, 행동 판단기의 재계획 요청, 자리를 떠나기 전',
  ],
  // line 27
  [
    '저절로 차는 것 말고 체력을 채우는 길은 회복 효과가 있는 음식·물약을 먹는 것(가방의 것, 기지 상자에서 꺼낸 것, 요리; 지정한 음식·물약 한 회는 use)과 보이는 내 침대·빈 침대에서 자는 것(sleep)이다. 누가 언제 먹나: ① gather·craft·smelt·cook·place·store·take·give·drop·equip·unequip·hold(손에 들기)·explore·goto·home·follow·recover_grave·farm·maintain 단계는 채집·제작·이동·농사·정비 규칙이 올 수 있는 공격 적 가운데 8칸 안에서 나를 노리는 적이나 4칸 안의 적이 없을 때(4칸 초과 8칸 이하에서 나를 노리지 않는 적은 먹는 것을 막지 않음) 잃은 체력이 가방 회복 음식 하나의 회복량의 85% 이상이면 그 음식을 먹고(맞는 것 가운데 덜 낭비되는 것, 회복 음식은 8초에 하나, 지속 회복이 도는 동안 오는 회복은 빼고 세며 지속 회복 음식은 지속 회복이 끝날 때까지 먹지 않음 — 즉시 회복 음식은 먹을 수 있음), 체력이 35% 이하면 낭비와 상관없이 먹음(이때도 지속 회복이 도는 동안 지속 회복 음식은 먹지 않음). 규칙 단계는 음식만 먹고 물약(배고픔이 안 차는 회복 음료 포함)은 쓰지 않으며, 먹으면 체력이 깎이는 음식은 먹지 않음(sleep·use 중에는 위험 바닥 비킴 중에도 비전투 자동 식사를 하지 않으며, 지정한 한 회 use나 전투 식사와 구별한다). ② 싸우는 중에는 전투 규칙이 잃은 체력이 회복량 이상일 때(낭비 없음) 먹음. 물약은 아껴 두었다가 체력이 그 물약의 마실 선(마신 뒤 체력이 최대의 80% 이하가 되는 체력: 최대 체력 30% 물약은 체력 50% 이하, 40% 물약은 40% 이하) 아래로 내려가면 음식과 상관없이 바로 마시고, 그 위에서는 물약 없이 맞는 음식만 먹음(배고픔이 안 차는 회복 음료도 물약으로 셈) ③ 답 decision hold(손에 들기 goal.do hold와 다름)로 목표 없이 서 있는 평시에는 스스로 먹지 않으며, 맞아서 체력이 줄거나 새 적이 보이는 등 무목표 사건이 생기면 무목표 규칙이 가방 회복 음식 먹기를 검토한다.',
    '저절로 차는 것 말고 체력을 채우는 길은 회복 효과가 있는 음식·물약을 먹는 것이다(가방의 것, 기지 상자에서 꺼낸 것, 요리). 누가 언제 먹나: ① gather·craft·smelt·cook·place·store·take·give·drop·equip·hold(손에 들기)·explore·goto·home·recover_grave·farm·maintain 단계는 채집·제작·이동·농사·정비 규칙이 올 수 있는 공격 적 가운데 8칸 안에서 나를 노리는 적이나 4칸 안의 적이 없을 때(4칸 초과 8칸 이하에서 나를 노리지 않는 적은 먹는 것을 막지 않음) 잃은 체력이 가방 회복 음식 하나의 회복량의 85% 이상이면 그 음식을 먹고(맞는 것 가운데 덜 낭비되는 것, 회복 음식은 8초에 하나, 지속 회복이 도는 동안 오는 회복은 빼고 세며 지속 회복 음식은 지속 회복이 끝날 때까지 먹지 않음 — 즉시 회복 음식은 먹을 수 있음), 체력이 35% 이하면 낭비와 상관없이 먹음(이때도 지속 회복이 도는 동안 지속 회복 음식은 먹지 않음). 규칙 단계는 음식만 먹고 물약(배고픔이 안 차는 회복 음료 포함)은 쓰지 않으며, 먹으면 체력이 깎이는 음식은 먹지 않음. ② 싸우는 중에는 전투 규칙이 잃은 체력이 회복량 이상일 때(낭비 없음) 먹음. 물약은 아껴 두었다가 체력이 그 물약의 마실 선(마신 뒤 체력이 최대의 80% 이하가 되는 체력: 최대 체력 30% 물약은 체력 50% 이하, 40% 물약은 40% 이하) 아래로 내려가면 음식과 상관없이 바로 마시고, 그 위에서는 물약 없이 맞는 음식만 먹음(배고픔이 안 차는 회복 음료도 물약으로 셈) ③ follow·unequip처럼 행동 판단기가 고르는 목표에서는 체력이 가득이 아니면 행동 판단기가 먹기를 고를 수 있음 ④ 답 decision hold로 목표 없이 서 있는 동안은 스스로 먹지 않음(맞아서 체력이 줄거나 새 적이 보여 행동 판단기가 불리면 그때 먹기를 고를 수 있음).',
  ],
  // line 34
  [
    '배고프면 먹기: 채집·제작·이동·농사·정비 규칙이 맡는 단계(gather·craft·explore·goto·follow·unequip·farm·maintain 등; sleep·use 중에는 위험 바닥 비킴 중에도 비전투 자동 식사를 하지 않으며, 지정한 한 회는 use로 한다)에서는 규칙이 배고픔 25 이하에서 가방의 음식을 먹고 30에서 멈춘다. 이 단계에서 규칙은 배고픔 외 효과가 없는 음식(배고픔이 적게 차는 것부터) → 효과가 작은 음식(버프 지속 시간과 체력 회복을 함께 셈: 회복 1을 버프 10초로 — 흔한 날 작물이 좋은 요리보다 먼저) 차례로 고르고, 먹으면 체력이 깎이는 음식과 물약은 먹지 않으며, 가방에 음식이 없으면 먹지 못한다(상자에서 꺼내 오거나 식물을 부숴 얻지 않는다 — 상자 음식은 take 단계로 꺼내야 한다). 목표 없이 서 있는 평시에는 스스로 먹지 않으며, 무목표 사건이 생겼을 때만 같은 가방 음식 규칙을 검토한다',
    '배고프면 먹기: 채집·제작·이동·농사·정비 규칙이 맡는 단계(gather·craft·explore·goto·farm·maintain 등)에서는 규칙이 배고픔 25 이하에서 가방의 음식을 먹고 30에서 멈춘다. 이 단계에서 규칙은 배고픔 외 효과가 없는 음식(배고픔이 적게 차는 것부터) → 효과가 작은 음식(버프 지속 시간과 체력 회복을 함께 셈: 회복 1을 버프 10초로 — 흔한 날 작물이 좋은 요리보다 먼저) 차례로 고르고, 먹으면 체력이 깎이는 음식과 물약은 먹지 않으며, 가방에 음식이 없으면 먹지 못한다(상자에서 꺼내 오거나 식물을 부숴 얻지 않는다 — 상자 음식은 take 단계로 꺼내야 한다). 그 밖의 목표(follow 등)·목표 없음에서는 행동 판단기가 가방의 음식 먹기를 고를 수 있다. 행동 판단기가 고르는 목표·목표 없음일 때는 행동 판단기가 음식이 든 것으로 기억한 상자(모두 공용)에서 꺼내 오거나, 가방에 음식이 없고 배고픔 50 미만이면 화면에 보이는 다 자란 식물·땅에 난 음식을 부숴 얻기도 한다',
  ],
  // line 52
  [
    'recover_grave: lost_on_down에 남아 있는 내 무덤이 있으면 true. sleep: 지금 시야 안에 내 침대나 빈 침대가 있으면 true(실제 도달·잠듦 여부는 실행 시 확인)',
    'recover_grave: lost_on_down에 남아 있는 내 무덤이 있으면 true',
  ],
  // line 77 (head)
  [
    '- inventory_actions: 직접 관측한 내 개별 가방/착용 슬롯과 goal.do로 줄 수 있는 장비·보관·사용 조작(operations; use 포함). bag_slots의 state는 내구도가 있는 물건의 상태 말(부서짐·닳음·쓸 만함·새것·보강됨, 내구도 n/최대)이나 물뿌리개의 채움이며, 그 밖의 물건은 개수(count)를 보인다. bag_slots의 usable:true는 use로 입력을 시도할 수 있는 물건(음식·물약·악기·사용 가능한 소모품 등)을 뜻하며, 실제 효과나 성공 보장은 아니다. state의 부서짐(내구도 0)은 그 물건의 효과가 없다는 뜻이다(곡괭이는 들고 쳐도 도구 효과 없음(캐기는 맨손 수준), 근접 무기는 들고 쳐도 무기 효과 없음(맨손 공격 수준), 캐는 무기는 들고 써도 무기·캐기 효과 없음, 그 밖의 것은 장비 효과 없음). 닳음(30% 아래)은 곧 부서진다는 뜻이다. 같은 품목도 슬롯·변형·내구도가 다를 수 있다. 그중 특정 물건을 가리키려면 item(품목 이름)에 그 물건의 slot을 덧붙인다(품목은 item이 정한다: equip·hold·take·drop·give·use는 item이 꼭 있어야 한다).',
    '- inventory_actions: 직접 관측한 내 개별 가방/착용 슬롯과 goal.do로 줄 수 있는 장비·보관 조작(operations). bag_slots의 state는 내구도가 있는 물건의 상태 말(부서짐·닳음·쓸 만함·새것·보강됨, 내구도 n/최대)이나 물뿌리개의 채움이며, 그 밖의 물건은 개수(count)를 보인다. state의 부서짐(내구도 0)은 그 물건의 효과가 없다는 뜻이다(곡괭이는 들고 쳐도 도구 효과 없음(캐기는 맨손 수준), 근접 무기는 들고 쳐도 무기 효과 없음(맨손 공격 수준), 캐는 무기는 들고 써도 무기·캐기 효과 없음, 그 밖의 것은 장비 효과 없음). 닳음(30% 아래)은 곧 부서진다는 뜻이다. 같은 품목도 슬롯·변형·내구도가 다를 수 있다. 그중 특정 물건을 가리키려면 item(품목 이름)에 그 물건의 slot을 덧붙인다(품목은 item이 정한다: equip·hold·take·drop·give는 item이 꼭 있어야 한다).',
  ],
  // line 77 (tail: auto-sort and unsupported actions)
  [
    '보관·꺼내기는 모든 상자(공용)를 쓸 수 있다. 가방이 가득 차면 프로그램이 한 번 정렬한다. 칸을 지정한 가방 작업이 있으면 먼저 마친다. 무덤 회수 때는 회수 절차에 따라 정렬하고, 이때 가득 찬 가방을 정렬했다면 자동 정렬을 덧붙이지 않는다. 정렬 뒤에는 핫바에서 빠진 물건을 되돌리되 복구를 확인하지 못한 칸은 건너뛴다. 정렬 뒤에는 최신 슬롯을 확인해라. 빠른 쌓기, 상자 내용만 확인하기, 상자 안 정렬, 가방 안에서 원하는 칸으로 옮기기는 지시할 수 없다. 보관·꺼내기에 필요한 상자 확인과 들기·착용에 필요한 자리 이동은 프로그램이 한다.',
    '보관·꺼내기는 모든 상자(공용)를 쓸 수 있다.',
  ],
  // line 92
  [
    'step.stop을 함께 쓰면 그 단계의 결과(막힘 또는 결과 모름)를 받아들이고 다음 단계부터 잇는다',
    'step.stop을 함께 쓰면 그 단계의 결과(막힘)를 받아들이고 다음 단계부터 잇는다',
  ],
  // line 96 (sel: b.valuable)
  [
    '실행 규칙은 알리기만 하고 이것을 캐러 가지 않으니, 캐 오게 하려면 네가 gather·goto 단계를 준다) {"CopperOre": false, "TinOre": true}',
    '실행 규칙은 알리기만 하고 이것을 캐러 가지 않으니, 캐 오게 하려면 네가 gather·goto 단계를 준다. follow처럼 행동 판단기가 고르는 목표 중이면 행동 판단기가 그 자리에서 캘 수도 있다) {"CopperOre": false, "TinOre": true}',
  ],
  // line 97 (sel: b.avoid)
  [
    '프로그램은 실행 규칙이 고르는 이동·목표 선택지(기억한 광석·상자·제작대로 가기, 탐험, goto 길, 보이는 채집 대상, 내 무덤 열기)',
    '프로그램은 실행 쪽(채집·제작·이동 규칙과 행동 판단기)이 고르는 이동·목표 선택지(기억한 광석·상자·제작대로 가기, 탐험, goto 길, 보이는 채집 대상, 내 무덤 열기)',
  ],
  // line 99
  [
    '{"stop": true}는 지금 단계를 지금 끝내고 계획의 다음 단계로 넘긴다(plan.stopped가 \'붙잡힘 —\'이면 그 붙잡힌 단계의 결과를 받아들이고 다음 단계로; 그때 step.count는 쓰지 않는다 — 수를 바꿔 다시 하려면 그 단계로 시작하는 set. 파밍 멈춤. explore·follow처럼 끝을 네가 정하는 단계는 이것이나 새 set으로 끝낸다(cook·farm은 프로그램이 끝냄 — farm에서 안 된 칸이 남거나 처음부터 0칸·수량 미충족이면 막힘). 진행 중인 sleep·use에 쓴 stop은 완료 조건을 대신하지 않으며 확인 전 중단(막힘)이나 입력 후 미확인(결과 모름)이면 다음 단계로 자동 전진하지 않고 goal_stalled로 묻는다. 근접전 중이면 싸움이 끝난 뒤 적용된다. 마지막 단계를 완료하면 계획이면 plan_done, 단독 목표면 goal_done으로 다시 묻는다(붙잡힌 마지막 단계를 받아들인 것이면 묻지 않는다)).',
    '{"stop": true}는 지금 단계를 지금 끝내고 계획의 다음 단계로 넘긴다(plan.stopped가 \'붙잡힘 —\'이면 그 막힌 단계를 받아들이고 다음 단계로; 그때 step.count는 쓰지 않는다 — 수를 바꿔 다시 하려면 그 단계로 시작하는 set. 파밍 멈춤. explore·follow처럼 끝을 네가 정하는 단계는 이것이나 새 set으로 끝낸다(cook·farm은 프로그램이 끝냄 — farm에서 안 된 칸이 남거나 처음부터 0칸·수량 미충족이면 막힘). 근접전 중이면 싸움이 끝난 뒤 적용된다. 마지막 단계면 goal_done으로 다시 묻는다(붙잡힌 마지막 단계를 받아들인 것이면 묻지 않는다)).',
  ],
  // line 102
  [
    '- goal.do: gather(item·count 필요, 양의 정수) / craft(item·count 필요, 양의 정수) / explore / follow / store / home / farm / cook / maintain / smelt / recover_grave / goto / place / equip / unequip / hold / take / drop / give / sleep(인자 없음) / use(item 필수, slot 선택, 한 번)(goto·place는 아래 줄, 가방·장비 목표와 use는 규칙의 \'가방·장비 목표\' 줄). 생활 목표(제작·요리·농사·상자(모두 공용: 호스트·다른 AI 상자 포함)의 보관/꺼내기·장비 정비·잠자기·물품 사용)에서 네가 생략한 칸(시설·재료·상자·칸 번호 등)은 실행 쪽이 골라 채운다: craft·smelt·place·store·take·cook·give·drop·equip·unequip·hold·sleep·use는 프로그램(제작 규칙)이, farm은 프로그램(농사 규칙)이, maintain은 프로그램(정비 규칙)이 불러온 후보 줄에서 바로 고른다. sleep은 시야 안 내 침대나 빈 침대에 누워 실제 수면 상태가 확인된 뒤 일어나거나 전투 등으로 중단될 때까지를 한 회 완료로 보고, 미확인·부재면 막힘이다. 진행 중인 sleep 또는 같은 물품·요청 칸의 use를 set이나 새 계획 첫 단계로 다시 주면 하던 한 회를 이어 가며, 깨우거나 다시 쓰지 않는다. 네가 칸을 다 정한 목표는 그 목표 그대로 바로 실행된다.',
    '- goal.do: gather(item·count 필요, 양의 정수) / craft(item·count 필요, 양의 정수) / explore / follow / store / home / farm / cook / maintain / smelt / recover_grave / goto / place / equip / unequip / hold / take / drop / give(goto·place는 아래 줄, 가방·장비 목표는 규칙의 \'가방·장비 목표\' 줄). 생활 목표(제작·요리·농사·상자(모두 공용: 호스트·다른 AI 상자 포함)의 보관/꺼내기·장비 정비)에서 네가 생략한 칸(시설·재료·상자·칸 번호 등)은 실행 쪽이 골라 채운다: craft·smelt·place·store·take·cook·give·drop·equip·hold는 프로그램(제작 규칙)이, farm은 프로그램(농사 규칙)이, maintain은 프로그램(정비 규칙)이 불러온 후보 줄에서 바로 고르고, unequip은 행동 판단기가 생활 선택지 목록을 차례로 좁혀 고른다(목록을 둘러보는 동안에도 하던 몸 행동과 목표는 그대로다). 네가 칸을 다 정한 목표는 그 목표 그대로 바로 실행된다.',
  ],
  // line 111
  [
    '요청량을 그대로 하기 어려울 때: 제작 규칙이 맡는 단계(craft·smelt·place·store·take·cook·give·drop·equip·unequip·hold·sleep·use)는 지정하지 않은 범위 안에서 대안을 시도해 보고(좌표·대상을 직접 지정한 지시는 다른 대상으로 바꾸지 않고 그대로 시도), 안 되거나 결과를 확인하지 못하면 막힘 또는 결과 모름으로 끝나 goal_stalled로 온다(결과는 why_ended에 \'막힘(처리 낱말이 있으면 \'막힘 · 처리 낱말\') · 때 — 까닭\' 또는 \'결과 모름 · 때 — 까닭\'). gather·explore·goto·home·follow·recover_grave는 채집·이동 규칙이 스스로 풀지 못하면 재계획을 청하고, 그 보고는 trigger action_replan으로 오며 events에 지금 관측과 막힌 까닭이 실린다. farm은 농사 규칙이, maintain은 정비 규칙이 맡아 할 수 없을 때 막힘으로 끝나 goal_stalled로 온다. 현재 단계와 다른 별도 행동의 결과는 원래 목표 진척과 따로 센다.',
    '요청량을 그대로 하기 어려울 때: 제작 규칙이 맡는 단계(craft·smelt·place·store·take·cook·give·drop·equip·hold)는 지정하지 않은 범위 안에서 대안을 시도해 보고(좌표·대상을 직접 지정한 지시는 다른 대상으로 바꾸지 않고 그대로 시도), 안 되면 막힘으로 끝나 goal_stalled로 온다(결과는 why_ended에 \'막힘(처리 낱말이 있으면 \'막힘 · 처리 낱말\') · 때 — 까닭\'). gather·explore·goto·home·recover_grave는 채집·이동 규칙이 스스로 풀지 못하면 재계획을 청하고, 그 보고는 trigger action_replan으로 오며 events에 지금 관측과 막힌 까닭이 실린다. farm은 농사 규칙이, maintain은 정비 규칙이 맡아 할 수 없을 때 막힘으로 끝나 goal_stalled로 온다. unequip처럼 행동 판단기가 고르는 목표는 행동 판단기가 재계획을 청하면 action_replan으로 온다(\'행동 판단기가 재계획 요청: …\'). 현재 단계와 다른 별도 행동의 결과는 원래 목표 진척과 따로 센다.',
  ],
  // line 112 (sel: b.do.grave)
  [
    '채집·제작·이동·농사·정비 규칙은 무덤을 recover_grave 단계에서만 연다: 다른 단계 중에 내 무덤이 화면에 보여도 지나가며 열지 않으니, 열게 하려면 recover_grave를 계획에 넣는다. 예: {"do": "recover_grave", "where": "tile:36,-12"}',
    '채집·제작·이동·농사·정비 규칙은 무덤을 recover_grave 단계에서만 연다: 다른 단계 중에 내 무덤이 화면에 보여도 지나가며 열지 않으니, 열게 하려면 recover_grave를 계획에 넣는다. follow처럼 행동 판단기가 고르는 목표나 목표 없음일 때는 화면에 보이는 내 무덤을 행동 판단기가 열 수도 있다(\'내 무덤 열기(잃은 물건: …)\' 선택지. 목록이 열려 있을 때와 싸움 중에는 그때의 선택지 규칙을 따른다). 예: {"do": "recover_grave", "where": "tile:36,-12"}',
  ],
  // line 123
  [
    '막힘 또는 결과 모름으로 붙잡힌 계획(plan.stopped, why \'붙잡힘 —\'; 형식 거절로 빠진 단계의 last_answer_rejected나 시작 불가의 plan_step_failed와 구별)은 keep으로 그 단계부터 다시, keep과 step.stop으로 그 결과를 받아들이고 다음 단계부터 잇는다.',
    '막혀 붙잡힌 계획(plan.stopped, why \'붙잡힘 —\')은 keep으로 그 단계부터 다시, keep과 step.stop으로 받아들이고 다음 단계부터 잇는다.',
  ],
  // line 128 (sel: b.r.stalled)
  [
    '- goal_stalled는 목표가 막혔거나 실행 결과를 확인하지 못해 끝났다는 뜻이다. why_ended에서 결과와 까닭을 확인한다(막힘이면 재료 부족의 품목·합한 수/필요한 수와 가방·제작대 10칸 안 상자 몫, 그 제작대가 붙은 기지의 상자 합과 가는 길 없는 상자, 받는 사람이 안 보임, 놓을 칸 실패 등, 다른 계획에서 같은 단계·같은 부족이 30분 안에 되풀이되면 그 횟수 — 붙잡힌 단계를 다시 해 또 막힌 횟수는 plan.stopped.why의 n번째; 범위 단계면 된 칸 n/m과 안 된 칸; 결과 모름이면 사용 입력 뒤 미확인 등 확인되지 않은 사실). 계획 단계였으면 계획은 그 단계에 붙잡혀 plan.stopped(why \'붙잡힘 —\', 남은 단계)로 보인다.',
    '- goal_stalled는 목표가 진행할 길이 막혀 끝났다는 사실이다. 막힌 단계의 결과와 까닭은 why_ended에 실린다(재료 부족이면 품목·합한 수/필요한 수와 가방·제작대 10칸 안 상자 몫, 그 제작대가 붙은 기지의 상자 합과 가는 길 없는 상자, 받는 사람이 안 보임, 놓을 칸 실패 등; 다른 계획에서 같은 단계·같은 부족이 30분 안에 되풀이되면 그 횟수 — 붙잡힌 단계를 다시 해 또 막힌 횟수는 plan.stopped.why의 n번째; 범위 단계면 된 칸 n/m과 안 된 칸). 계획 단계였으면 계획은 그 단계에 붙잡혀 plan.stopped(why \'붙잡힘 —\', 남은 단계)로 보인다.',
  ],
  // line 132
  [
    '- 가방·장비 목표는 inventory_actions에 있는 실제 물건과 가능한 조작을 보고 고른다: equip(가진 방어구·장신구 장착/교체), unequip(착용 장비를 가방으로), hold(가방에 있는 손에 들 수 있는 물건을 골라 들기), take(상자에서 item을 count개 꺼내기, 상자는 모두 공용), drop(자기 물건 item을 count개 바닥에 내려놓기), give(item을 count개 where의 보이는 수령자에게 건네기), use(가방의 사용 가능한 물건 item을 한 번 직접 쓰기; 상자에서 자동으로 꺼내 오지 않으므로 상자 물건은 먼저 take). 장비 선택·use의 count는 1(생략 가능), 이동 count는 생략하면 1이다. equip·hold·take·drop·give·use는 item(ObjectID 이름)이 꼭 있어야 한다: item을 빼고 slot만 준 답은 형식 오류로 통째로 거절된다(item 없이 되는 것은 unequip과 store뿐이다: unequip은 where(착용 슬롯 이름)나 slot(착용 슬롯 번호)으로 가리킨다). where는 장착/해제의 실제 착용 슬롯 이름, 상자의 식별자, give의 수령자 이름이다. slot은 같은 품목이 여럿일 때 그중 어느 것인지를 item에 덧붙여 가리키는 출발 칸 번호(inventory_actions.bag_slots의 번호이고 그 칸에 그 item이 있어야 한다. unequip에서만 착용 슬롯 번호다)이며, 생략하면 프로그램이 그 품목 가운데 하나를 고른다. 예: {"do": "hold", "item": "CopperMiningPick", "slot": 11}(같은 곡괭이가 여러 자루일 때 11번 칸의 것을 든다. item을 뺀 {"do": "hold", "slot": 11}은 거절된다). use는 가방에서 직접 쓰며(상자에서 자동 take 없음), slot을 주면 그 칸의 물건만 쓰고 생략하면 보유 칸 순으로 골라 자기 핫바→빈 핫바→앞 핫바 칸 순으로 쓴다. 입력이 확인되지 않으면 막힘이고, 소비 감소가 확인돼야 완료다. 핫바 자리가 없으면 들던 장비도 가방으로 옮겨질 수 있고 자동 복원하지 않는다. 악기·비소모 시전은 입력을 보내도 결과 모름이다. store는 item으로 장비도 지정할 수 있고',
    '- 가방·장비 목표는 inventory_actions에 있는 실제 물건과 가능한 조작을 보고 고른다: equip(가진 방어구·장신구 장착/교체), unequip(착용 장비를 가방으로), hold(가방에 있는 손에 들 수 있는 물건을 골라 들기), take(상자에서 item을 count개 꺼내기, 상자는 모두 공용), drop(자기 물건 item을 count개 바닥에 내려놓기), give(item을 count개 where의 보이는 수령자에게 건네기). 장비 선택 count는 1, 이동 count는 생략하면 1이다. equip·hold·take·drop·give는 item(ObjectID 이름)이 꼭 있어야 한다: item을 빼고 slot만 준 답은 형식 오류로 통째로 거절된다(item 없이 되는 것은 unequip과 store뿐이다: unequip은 where(착용 슬롯 이름)나 slot(착용 슬롯 번호)으로 가리킨다). where는 장착/해제의 실제 착용 슬롯 이름, 상자의 식별자, give의 수령자 이름이다. slot은 같은 품목이 여럿일 때 그중 어느 것인지를 item에 덧붙여 가리키는 출발 칸 번호(inventory_actions.bag_slots의 번호이고 그 칸에 그 item이 있어야 한다. unequip에서만 착용 슬롯 번호다)이며, 생략하면 프로그램이 그 품목 가운데 하나를 고른다. 예: {"do": "hold", "item": "CopperMiningPick", "slot": 11}(같은 곡괭이가 여러 자루일 때 11번 칸의 것을 든다. item을 뺀 {"do": "hold", "slot": 11}은 거절된다). store는 item으로 장비도 지정할 수 있고',
  ],
  // line 133
  [
    '- 체력이 낮고 위험해 보이면 무리한 목표 대신 가까운 일(기지로·요리·보관·보이는 침대에서 자기 sleep·지정 음식·물약 한 회 use 등)을 고르거나, 서서 기다려야 하면 decision hold(손에 들기 goal.do hold와 다름). decision hold해도 호스트 지시는 미룬 지시로 남으니, 나아지면 돌아가서 한다(order follow, 앞 지시면 orders). hp_note에 자연 회복이 없다고 나오면 서서 기다리는(decision hold) 동안 체력은 그대로다.',
    '- 체력이 낮고 위험해 보이면 무리한 목표 대신 가까운 일(기지로·요리·보관 등)을 고르거나, 서서 기다려야 하면 hold. hold해도 호스트 지시는 미룬 지시로 남으니, 나아지면 돌아가서 한다(order follow, 앞 지시면 orders). hp_note에 자연 회복이 없다고 나오면 서서 기다리는(hold) 동안 체력은 그대로다.',
  ],
  // line 150
  [
    '동사: gather·craft·smelt·store·take·give·drop·place·equip·unequip·hold·use·farm·cook·goto·home·maintain·explore·follow·recover_grave·sleep(explore·follow·recover_grave·sleep은 물건 없음)',
    '동사: gather·craft·smelt·store·take·give·drop·place·equip·unequip·hold·farm·cook·goto·home·maintain·explore·follow·recover_grave(뒤 셋은 물건 없음)',
  ],
  // brief-select.md: sleep & use lines
  [
    '\n- 잠자기(sleep): 보이는 내 침대나 빈 침대에 누워 잠(인자 없음, 실제 수면 확인 뒤 완료) · 얻는 것: 수면 휴식과 체력 회복 · 필요한 것: 시야 안의 내 침대나 빈 침대(can_do.sleep)\n- 사용(use): 가방의 물건을 한 번 직접 씀(자동 꺼내기 없음, 입력만 확인되면 결과 모름) · 얻는 것: 음식·물약 소비 효과 또는 악기·비소모 시전 입력 · 필요한 것: inventory_actions의 가방 item(선택 slot)',
    '',
  ],
  // line 4 (JD6-3: unconfirmed hold)
  [
    '한 단계가 막히거나 결과를 확인하지 못하면(범위 단계에 안 된 칸이 남은 것 포함)',
    '한 단계가 막히면(범위 단계에 안 된 칸이 남은 것 포함)',
  ],
  // line 15 (JD6-3: unconfirmed hold & n-th block only when blocked)
  [
    'why가 \'붙잡힘 —\'이면 막힘 또는 결과 모름으로 그 단계에 붙잡힌 계획(at 그 단계, why 결과 말과 막힘일 때 같은 단계 n번째 막힘, left 남은 단계)으로',
    'why가 \'붙잡힘 —\'이면 막혀 그 단계에 붙잡힌 계획(at 그 단계, why 결과 말과 같은 단계 n번째 막힘, left 남은 단계)으로',
  ],
];
const BRIEF_MAINT_REVERT_PAIRS = [
  [
    '(채집·제작·이동·농사·정비·전투 규칙. 위험할 때 물러나기와 가방 음식 먹기도 규칙이 한다). 규칙이 맡지 않는 follow·unequip과 목표 없음(계획이 빈 동안의 대기 작업·정리 대기는 제작 규칙)은 행동 판단기(따로 도는 아래층 판단 모델)가 고른다.',
    '(채집·제작·이동·농사·전투 규칙. 위험할 때 물러나기와 가방 음식 먹기도 규칙이 한다). 규칙이 맡지 않는 follow·maintain·unequip과 목표 없음(계획이 빈 동안의 대기 작업·정리 대기는 제작 규칙)은 행동 판단기(따로 도는 아래층 판단 모델)가 고른다.',
  ],
  [
    'recover_grave·farm·maintain 단계는 채집·제작·이동·농사·정비 규칙이 올 수 있는',
    'recover_grave·farm 단계는 채집·제작·이동·농사 규칙이 올 수 있는',
  ],
  [
    '③ follow·unequip처럼 행동 판단기가 고르는 목표에서는 체력이 가득이 아니면',
    '③ follow·maintain·unequip처럼 행동 판단기가 고르는 목표에서는 체력이 가득이 아니면',
  ],
  [
    '채집·제작·이동·농사·정비 규칙이 맡는 단계(gather·craft·explore·goto·farm·maintain 등)에서는 규칙이 배고픔 25 이하에서',
    '채집·제작·이동·농사 규칙이 맡는 단계(gather·craft·explore·goto·farm 등)에서는 규칙이 배고픔 25 이하에서',
  ],
  [
    '그 밖의 목표(follow 등)·목표 없음에서는',
    '그 밖의 목표(follow·maintain 등)·목표 없음에서는',
  ],
  [
    'craft·smelt·place·store·take·cook·give·drop·equip·hold는 프로그램(제작 규칙)이, farm은 프로그램(농사 규칙)이, maintain은 프로그램(정비 규칙)이 불러온 후보 줄에서 바로 고르고, unequip은 행동 판단기가 생활 선택지 목록을 차례로 좁혀 고른다',
    'craft·smelt·place·store·take·cook·give·drop·equip·hold는 프로그램(제작 규칙)이, farm은 프로그램(농사 규칙)이 불러온 후보 줄에서 바로 고르고, maintain·unequip은 행동 판단기가 생활 선택지 목록을 차례로 좁혀 고른다',
  ],
  [
    '  - maintain: mode는 repair(일반 수리)/upgrade(레벨 한 단계)/recover(이번 월드에서 내가 정상 투입했다고 확인한 pending 회수)/salvage(분해: 가방의 물건 하나를 없애고 폐품 조각 ScrapPart와 재료 일부를 받음). count는 단일 정비에서 1이다(생략해도 1; repair의 slots·all:true에는 생략). maintain이 받는 칸은 mode·count·item·slot·slots·all·where다. item은 repair·recover 선택 필터이고 upgrade·salvage에는 필수다. slot은 main 가방/현재 활성 장비의 정확한 절대 슬롯이다. repair는 slots([slot1, slot2, ...], 1~64개, 중복 없음; slot·item·all:true·count와 배타)로 지정 순서대로 여러 장비를 이어 수리하거나 all:true(slot·slots·count와 배타, item 필터 허용)로 잔여 내구도 60% 미만 장비를 1순위 아이템 레벨 높은 순(레벨→희귀도→부서짐·내구 비율→슬롯)으로 모두 수리할 수 있다(상위 장비 폐품이 모자라면 하위 장비로 건너뛰지 않고 즉시 멈춤). slot·slots·all·item을 모두 생략한 단일 repair는 잔여 내구도 60% 미만 장비 중 1순위를 정비 규칙이 자동 선택한다(내구도 60% 이상 장비는 slot·slots·item으로 직접 지정). upgrade는 item과 slot을 둘 다 필수로 지정한다. where는 repair/salvage에 station:SalvageAndRepairStation@x,y, upgrade/recover에 station:UpgradeForge@x,y(can_do.stations_in_view·places·team.base의 식별자). 기지 안 정비 시설은 항시 동기화되어 자동 인식되며, where를 생략하거나 좌표를 뺀 station:SalvageAndRepairStation·station:UpgradeForge로 주면 정비 규칙이 가까운 아는 시설을 골라(화면 밖이면 이동·접근까지) 실행하고 특정 시설만 쓰려면 좌표를 준다. slot만 주면 목표를 정할 때 그 칸의 물품이 정비 대상으로 고정된다(칸의 물품이 바뀌면 정비를 멈추고 그 사실을 알린다). 네가 정한 것과 다른 장비·시설을 다룬 행동은 그 단계 진척과 따로 센다. 예: {"do":"maintain","mode":"repair","all":true}, {"do":"maintain","mode":"repair","slots":[4,51]}, {"do":"maintain","mode":"upgrade","item":"CopperMiningPick","slot":12,"where":"station:UpgradeForge@3,4"}. 비용은 프로그램이 지금 게임에서 읽는다. 수리(repair)는 가방에 폐품 조각(ScrapPart)이 모자라면 쓸 수 있는 공용 상자에서 먼저 꺼내 온 뒤 수리하고, 업그레이드(upgrade)는 상자에서 꺼내 오지 않아 비용 재료가 가방에 갖춰진 뒤 한 번 나간다. repair는 실제 내구도 변화가 완료이고, upgrade는 장비를 플레이어 자신의 업그레이드 칸에 넣고 대장간에서 강화 요청→실제 다음 레벨 확인→main 가방 회수까지 확인해야 완료다(물품이 머무는 곳은 플레이어의 업그레이드 칸이다). 요청 게시·처리 확인·장비 변화·재료 감소·미회수는 서로 다른 사실이다. 중단 뒤 미처리 요청은 처리 확인을 기다린다. recover가 회수하는 것은 이번 월드에서 내가 정상 투입했다고 확인한 pending이다. upgrade 단계는 같은 upgrade 목표 안에서 강화된 그 물건을 업그레이드 칸에서 되찾을 때 끝난다. 강화 전 물건을 되찾은 것과 목표가 바뀐 뒤 되찾은 것은 그 upgrade 진척과 따로 센다. 업그레이드 칸 분실 자동 포기나 분해대 소실 통보는 지금 목표와 무관한 사실 알림일 수 있다. salvage는 수리 비용 재료인 폐품 조각(ScrapPart)을 얻는 방법이다: 물건이 사라지고 ScrapPart(물건 레벨에 따라 정해지고 내구도와 무관; 예상 수는 프로그램이 계산함)와 그 물건 레시피 재료의 약 30~49%(내구도가 많이 남을수록 많음)를 가방으로 받는다. 분해는 영구적이므로 item과 slot을 둘 다 준다: slot은 이번 보고의 bag_slots에서 본 칸 번호이고 item은 그 칸의 물건 이름이다. 분해 대상은 목표가 설 때 그 칸에 있던 바로 그 물건이다(그 뒤 칸의 물건이 바뀌면, 같은 이름의 다른 물건이어도 분해를 멈춘다). 분해할 수 있는 것은 가방·파우치 칸의 레벨 있는 장비·도구다: 착용 중인 장비는 먼저 unequip, 손에 든 물건과 지금 주 도구로 쓰는 곡괭이·무기는 먼저 다른 것을 hold한다. 분해 대상 밖은 하나뿐인 쓸 수 있는 곡괭이나 무기·쌓이는 물품·전설 등급이다(부서진 것은 분해된다). 넣기를 시작하는 것은 결과물이 가방에 들어갈 자리(ScrapPart와 반환 재료마다 기존 묶음 또는 빈칸)가 있을 때이니 가방을 먼저 비운다. 물건을 분해대 빈칸에 넣기→그 칸만 분해 요청→물건 사라짐과 가방의 ScrapPart 증가 확인이 완료다. 분해 요청은 목표 하나에 한 번 나간다: 요청은 처리됐는데 결과 확인이 일부에 그치면(예: 조각이 발밑에 떨어짐) 그 목표는 goal_stalled로 닫히고 그 사실이 보고된다 — 그 뒤에는 가방과 발밑을 보고 새로 판단한다. 넣기까지 하고 멈추면 물건은 분해대 칸에 남는다(maintenance_observation에 보임). 같은 item·slot의 salvage를 다시 낼 때, 그 칸이 비어 있거나 다른 이름의 물건이 있으면 넣어 둔 물건을 이어서 분해한다(이때도 그 물건이 지금 하나뿐인 쓸 수 있는 곡괭이·무기가 됐으면 거절한다). 그 칸에 같은 이름의 다른 물건이 들어와 있으면 대상은 그 칸의 물건이다: 새로 낸 분해와 똑같이 검사하고(목표가 설 때의 그 정확한 물건만, 하나뿐인 쓸 수 있는 곡괭이·무기 거절 등), 넣어 둔 물건은 먼저 가방으로 되찾은 뒤 그 칸의 물건을 분해한다. 넣어 둔 물건을 분해하려면 그것을 되찾은 뒤 그때 bag_slots에서 본 칸 번호로 새로 낸다. 다른 목표로 넘어가거나 이어서 분해가 거절되면(그 물건이 하나뿐인 쓸 수 있는 곡괭이·무기가 됨, 목표가 그 칸의 다른 물건을 가리킴) 분해대가 12칸 안에 보일 때 어느 목표에서든 프로그램이 그 물건을 가방으로 자동으로 되찾는다(이를 시키는 mode는 없다; 가방에 빈칸이 없거나 멀면 그 사실이 maintenance_observation에 보인다; 가방 자리가 모자라 거절된 것은 목표가 그대로라 되찾지 않고, 가방을 비우는 다른 목표로 넘어가면 그때 되찾는다; 다른 물건의 분해는 되찾은 뒤에 시작한다). take는 상자에서만 꺼내고, 분해대에 남은 물건을 분해하려면 같은 item·slot의 salvage를 다시 준다. 분해 요청이 처리됐는데 물건이 분해대 칸에 그대로 남아 있으면 그 목표는 goal_stalled로 닫히고, 물건은 프로그램이 같은 방식으로 되찾는다. 예: {"do":"maintain","mode":"salvage","item":"CopperMiningPick","slot":12,"where":"station:SalvageAndRepairStation@-1,-2"}. repair는 slots나 all:true로 한 목표에 여러 장비를 이어 수리할 수 있고, upgrade·recover·salvage는 한 목표에 물건 하나·한 단계씩 한다.',
    '  - maintain: mode는 repair(일반 수리)/upgrade(레벨 한 단계)/recover(이번 월드에서 내가 정상 투입했다고 확인한 pending 회수)/salvage(분해: 가방의 물건 하나를 없애고 폐품 조각 ScrapPart와 재료 일부를 받음). count는 1이다(생략해도 1). maintain이 받는 칸은 mode·count·item·slot·where다. item은 선택 필터, slot은 main 가방/현재 활성 장비의 정확한 절대 슬롯이다. where는 repair/salvage에 station:SalvageAndRepairStation@x,y, upgrade/recover에 station:UpgradeForge@x,y(can_do.stations_in_view·places의 식별자). 그 종류 시설을 하나 알면 좌표를 뺀 station:UpgradeForge처럼 주거나 생략해도 그 시설로 정하고, 여럿이면 좌표를 준다. slot만 주면 목표를 정할 때 그 칸의 물품이 정비 대상으로 고정된다(칸의 물품이 바뀌면 정비를 멈추고 그 사실을 알린다). 생략한 장비·시설은 행동 판단기가 고른다. 네가 정한 것과 다른 장비·시설을 다룬 행동은 그 단계 진척과 따로 센다. 예: {"do":"maintain","mode":"repair","slot":12,"where":"station:SalvageAndRepairStation@3,4"}. 비용은 프로그램이 지금 게임에서 읽는다. 수리(repair)는 가방에 폐품 조각(ScrapPart)이 모자라면 쓸 수 있는 공용 상자에서 먼저 꺼내 온 뒤 수리하고, 업그레이드(upgrade)는 상자에서 꺼내 오지 않아 비용 재료가 가방에 갖춰진 뒤 한 번 나간다. repair는 실제 내구도 변화가 완료이고, upgrade는 장비를 플레이어 자신의 업그레이드 칸에 넣고 대장간에서 강화 요청→실제 다음 레벨 확인→main 가방 회수까지 확인해야 완료다(물품이 머무는 곳은 플레이어의 업그레이드 칸이다). 요청 게시·처리 확인·장비 변화·재료 감소·미회수는 서로 다른 사실이다. 중단 뒤 미처리 요청은 처리 확인을 기다린다. recover가 회수하는 것은 이번 월드에서 내가 정상 투입했다고 확인한 pending이다. upgrade 단계는 같은 upgrade 목표 안에서 강화된 그 물건을 업그레이드 칸에서 되찾을 때 끝난다. 강화 전 물건을 되찾은 것과 목표가 바뀐 뒤 되찾은 것은 그 upgrade 진척과 따로 센다. salvage는 수리 비용 재료인 폐품 조각(ScrapPart)을 얻는 방법이다: 물건이 사라지고 ScrapPart(물건 레벨에 따라 정해지고 내구도와 무관; 예상 수는 행동 판단기의 선택지에 나옴)와 그 물건 레시피 재료의 약 30~49%(내구도가 많이 남을수록 많음)를 가방으로 받는다. 분해는 영구적이므로 item과 slot을 둘 다 준다: slot은 이번 보고의 bag_slots에서 본 칸 번호이고 item은 그 칸의 물건 이름이다. 분해 대상은 목표가 설 때 그 칸에 있던 바로 그 물건이다(그 뒤 칸의 물건이 바뀌면, 같은 이름의 다른 물건이어도 분해를 멈춘다). 분해할 수 있는 것은 가방·파우치 칸의 레벨 있는 장비·도구다: 착용 중인 장비는 먼저 unequip, 손에 든 물건과 지금 주 도구로 쓰는 곡괭이·무기는 먼저 다른 것을 hold한다. 분해 대상 밖은 하나뿐인 쓸 수 있는 곡괭이나 무기·쌓이는 물품·전설 등급이다(부서진 것은 분해된다). 넣기를 시작하는 것은 결과물이 가방에 들어갈 자리(ScrapPart와 반환 재료마다 기존 묶음 또는 빈칸)가 있을 때이니 가방을 먼저 비운다. 물건을 분해대 빈칸에 넣기→그 칸만 분해 요청→물건 사라짐과 가방의 ScrapPart 증가 확인이 완료다. 분해 요청은 목표 하나에 한 번 나간다: 요청은 처리됐는데 결과 확인이 일부에 그치면(예: 조각이 발밑에 떨어짐) 그 목표는 goal_stalled로 닫히고 그 사실이 보고된다 — 그 뒤에는 가방과 발밑을 보고 새로 판단한다. 넣기까지 하고 멈추면 물건은 분해대 칸에 남는다(maintenance_observation에 보임). 같은 item·slot의 salvage를 다시 낼 때, 그 칸이 비어 있거나 다른 이름의 물건이 있으면 넣어 둔 물건을 이어서 분해한다(이때도 그 물건이 지금 하나뿐인 쓸 수 있는 곡괭이·무기가 됐으면 거절한다). 그 칸에 같은 이름의 다른 물건이 들어와 있으면 대상은 그 칸의 물건이다: 새로 낸 분해와 똑같이 검사하고(목표가 설 때의 그 정확한 물건만, 하나뿐인 쓸 수 있는 곡괭이·무기 거절 등), 넣어 둔 물건은 먼저 가방으로 되찾은 뒤 그 칸의 물건을 분해한다. 넣어 둔 물건을 분해하려면 그것을 되찾은 뒤 그때 bag_slots에서 본 칸 번호로 새로 낸다. 다른 목표로 넘어가거나 이어서 분해가 거절되면(그 물건이 하나뿐인 쓸 수 있는 곡괭이·무기가 됨, 목표가 그 칸의 다른 물건을 가리킴) 분해대가 12칸 안에 보일 때 어느 목표에서든 프로그램이 그 물건을 가방으로 자동으로 되찾는다(이를 시키는 mode는 없다; 가방에 빈칸이 없거나 멀면 그 사실이 maintenance_observation에 보인다; 가방 자리가 모자라 거절된 것은 목표가 그대로라 되찾지 않고, 가방을 비우는 다른 목표로 넘어가면 그때 되찾는다; 다른 물건의 분해는 되찾은 뒤에 시작한다). take는 상자에서만 꺼내고, 분해대에 남은 물건을 분해하려면 같은 item·slot의 salvage를 다시 준다. 분해 요청이 처리됐는데 물건이 분해대 칸에 그대로 남아 있으면 그 목표는 goal_stalled로 닫히고, 물건은 프로그램이 같은 방식으로 되찾는다. 예: {"do":"maintain","mode":"salvage","item":"CopperMiningPick","slot":12,"where":"station:SalvageAndRepairStation@-1,-2"}. 정비는 한 목표에 물건 하나·한 단계씩 한다.',
  ],
  [
    'farm은 농사 규칙이, maintain은 정비 규칙이 맡아 할 수 없을 때 막힘으로 끝나 goal_stalled로 온다. unequip처럼 행동 판단기가 고르는 목표는',
    'farm은 농사 규칙이 맡아 할 수 없을 때 막힘으로 끝나 goal_stalled로 온다. maintain·unequip처럼 행동 판단기가 고르는 목표는',
  ],
  [
    '채집·제작·이동·농사·정비 규칙은 무덤을 recover_grave 단계에서만 연다: 다른 단계 중에 내 무덤이 화면에 보여도 지나가며 열지 않으니, 열게 하려면 recover_grave를 계획에 넣는다. follow처럼 행동 판단기가 고르는 목표나 목표 없음일 때는',
    '채집·제작·이동·농사 규칙은 무덤을 recover_grave 단계에서만 연다: 다른 단계 중에 내 무덤이 화면에 보여도 지나가며 열지 않으니, 열게 하려면 recover_grave를 계획에 넣는다. follow·maintain처럼 행동 판단기가 고르는 목표나 목표 없음일 때는',
  ],
  [
    '- 정비(maintain): 장비를 수리하거나(repair; slots·all로 복수 수리 가능) 한 단계 업그레이드하거나(upgrade) 내가 넣어 둔 장비를 회수하거나(recover) 가방의 물건 하나를 분해함(salvage) · 얻는 것: 내구도가 오른 장비, 레벨이 한 단계 오른 장비, 회수한 장비, 분해로 폐품 조각(ScrapPart; 수리 비용 재료)과 재료 일부 · 필요한 것: 수리·분해는 SalvageAndRepairStation, 업그레이드·회수는 UpgradeForge, 수리·업그레이드에는 가방의 비용 재료, 업그레이드·분해에는 item과 slot 둘 다',
    '- 정비(maintain): 장비를 수리하거나(repair) 한 단계 업그레이드하거나(upgrade) 내가 넣어 둔 장비를 회수하거나(recover) 가방의 물건 하나를 분해함(salvage) · 얻는 것: 내구도가 오른 장비, 레벨이 한 단계 오른 장비, 회수한 장비, 분해로 폐품 조각(ScrapPart; 수리 비용 재료)과 재료 일부 · 필요한 것: 수리·분해는 SalvageAndRepairStation, 업그레이드·회수는 UpgradeForge, 수리·업그레이드에는 가방의 비용 재료, 분해에는 item과 slot 둘 다',
  ],
];
const BRIEF_FARM_REVERT_PAIRS = [
  [
    '(채집·제작·이동·농사·전투 규칙. 위험할 때 물러나기와 가방 음식 먹기도 규칙이 한다). 규칙이 맡지 않는 follow·maintain·unequip과 목표 없음(계획이 빈 동안의 대기 작업·정리 대기는 제작 규칙)은 행동 판단기(따로 도는 아래층 판단 모델)가 고른다. 프로그램은 실제 결과를 관측하고, 수량·도착·결과처럼 측정되는 단계는 조건이 채워지면 프로그램이 완료한다. 끝을 네가 정하는 단계(explore·follow)는 step.stop이나 새 set으로 끝낸다. farm 단계는 농사 규칙이 맡아 할 칸이 0칸이 되면 프로그램이 끝낸다(남김없이 끝나면 goal_done, 안 된 칸이 남거나 처음부터 0칸·수량 미충족이면 막힘으로 끝낸다).',
    '(채집·제작·이동·전투 규칙. 위험할 때 물러나기와 가방 음식 먹기도 규칙이 한다). 규칙이 맡지 않는 follow·farm·maintain·unequip과 목표 없음(계획이 빈 동안의 대기 작업·정리 대기는 제작 규칙), 전투 규칙이 넘긴 싸움은 행동 판단기(따로 도는 아래층 판단 모델)가 고른다. 프로그램은 실제 결과를 관측하고, 수량·도착·결과처럼 측정되는 단계는 조건이 채워지면 프로그램이 완료한다. 끝을 네가 정하는 단계(explore·follow, 그리고 count를 생략하고 mode만 준 farm 단계)는 step.stop이나 새 set으로 끝낸다(where가 rect·tile이고 count를 생략한 farm hoe·plant·water·harvest 단계(fill 제외)는 예외로, 그 범위의 할 칸이 0칸이 되면 프로그램이 끝낸다 — 안 된 칸이 남았으면 막힘으로 끝낸다).',
  ],
  [
    '지금 싸움(치기·피하기·물러나기·먹기)은 전투 규칙이 전담한다(행동 판단기로 넘기지 않고, 싸움 끝이나 반복 정체·도주 차단·비상 정지 같은 이상 상황만 위쪽 보고로 올라온다).',
    '지금 싸움(치기·피하기·물러나기·먹기)은 전투 규칙이 맡는다(전투 규칙이 넘긴 싸움은 행동 판단기).',
  ],
  [
    'recover_grave·farm 단계는 채집·제작·이동·농사 규칙이 올 수 있는',
    'recover_grave 단계는 채집·제작·이동 규칙이 올 수 있는',
  ],
  [
    '③ follow·maintain·unequip처럼 행동 판단기가 고르는 목표에서는 체력이 가득이 아니면',
    '③ follow·farm·maintain·unequip처럼 행동 판단기가 고르는 목표에서는 체력이 가득이 아니면',
  ],
  [
    '채집·제작·이동·농사 규칙이 맡는 단계(gather·craft·explore·goto·farm 등)에서는 규칙이 배고픔 25 이하에서',
    '채집·제작·이동 규칙이 맡는 단계(gather·craft·explore·goto 등)에서는 규칙이 배고픔 25 이하에서',
  ],
  [
    '그 밖의 목표(follow·maintain 등)·목표 없음에서는',
    '그 밖의 목표(follow·farm·maintain 등)·목표 없음과 전투 규칙이 넘긴 싸움에서는',
  ],
  [
    'explore·follow처럼 끝을 네가 정하는 단계는 이것이나 새 set으로 끝낸다(cook·farm은 프로그램이 끝냄 — farm에서 안 된 칸이 남거나 처음부터 0칸·수량 미충족이면 막힘).',
    'explore·follow나 count를 생략한 farm mode 단계처럼 끝을 네가 정하는 단계는 이것이나 새 set으로 끝낸다(cook은 프로그램이 끝냄. where가 rect·tile이고 count를 생략한 farm hoe·plant·water·harvest 단계(fill 제외)도 범위의 할 칸이 0칸이 되면 프로그램이 끝냄 — 안 된 칸이 남으면 막힘).',
  ],
  [
    'craft·smelt·place·store·take·cook·give·drop·equip·hold는 프로그램(제작 규칙)이, farm은 프로그램(농사 규칙)이 불러온 후보 줄에서 바로 고르고, maintain·unequip은 행동 판단기가 생활 선택지 목록을 차례로 좁혀 고른다',
    'craft·smelt·place·store·take·cook·give·drop·equip·hold는 프로그램(제작 규칙)이 불러온 후보 줄에서 바로 고르고, farm·maintain·unequip은 행동 판단기가 생활 선택지 목록을 차례로 좁혀 고른다',
  ],
  [
    'mode를 준 farm 단계(count 생략·count>0·fill 포함)는 농사 규칙이 바로 실행하며, 미확인 밭이 없고 60초 안 대기할 작물도 없이 더 할 칸이 0칸이면 프로그램이 즉시 끝낸다: count 생략 단계에서 안 된 칸(씨앗이 자라지 않는 땅의 빈 밭, 실패해 잠시 빼 둔 칸, 못 캔 큰 뿌리)이 1칸이라도 남았으면 막힘(된 칸 n/m: 이번 단계에서 된 칸 / 된 칸+안 된 칸)으로 끝나 goal_stalled로 묻고(이미 된 칸·일굴 수 없는 땅·아직 자라는 칸은 세지 않음), 안 된 칸이 0칸이고 확인 작업이 1칸 이상(또는 count 생략 fill이 이미 가득 참)이면 goal_done으로 끝낸다. 처음부터 할 칸이 0칸이거나 진행 불가, 또는 count>0인데 남은 칸이 0칸(fill count:1이 이미 가득 찬 경우 포함)이면 막힘(goal_stalled)으로 끝낸다. mode까지 생략한 {"do":"farm"}은 공용 밭이 다 보이고 거둘·물 줄·씨앗을 심을·새로 일굴 칸이 0칸이며 자라는 칸이나 이번 접속에 거둔 것이 있으면 프로그램이 끝낸다(goal_done). harvest는 지금 다 자란 칸이 0칸이면 바로 끝난다(범위 안 다음 다 자람이 60초 안이면 곁에서 기다렸다 거둠).',
    'mode를 주고 count를 생략하고 where가 farm이거나 생략이면 유지관리 질의다(네가 step.stop이나 새 set으로 끝냄). count를 생략하고 where가 rect·tile인 hoe·plant·water·harvest 단계는 그 범위가 다 보이고 할 칸이 0칸일 때 프로그램이 끝낸다. 그때 범위 안에 안 된 칸(씨앗이 자라지 않는 땅의 빈 밭, 실패해 잠시 빼 둔 칸)이 1칸이라도 남았으면 그 단계는 막힘(된 칸 n/m: 이번 단계에서 된 칸 / 된 칸+안 된 칸)으로 끝나 goal_stalled로 묻는다(이미 된 칸·일굴 수 없는 땅·아직 자라는 칸은 세지 않음). mode까지 생략한 {"do":"farm"}은 공용 밭이 다 보이고 거둘·물 줄·씨앗을 심을·새로 일굴 칸이 0칸이며 자라는 칸이나 이번 접속에 거둔 것이 있으면 프로그램이 끝낸다(goal_done). harvest는 지금 다 자란 칸이 0칸이면 바로 끝난다(범위 안 다음 다 자람이 60초 안이면 곁에서 기다렸다 거둠) — 더 오래 기다려 거두려면 count나 where farm을 쓴다.',
  ],
  [
    'farm은 농사 규칙이 맡아 할 수 없을 때 막힘으로 끝나 goal_stalled로 온다. maintain·unequip처럼 행동 판단기가 고르는 목표는',
    'farm·maintain·unequip처럼 행동 판단기가 고르는 목표는',
  ],
  [
    '채집·제작·이동·농사 규칙은 무덤을 recover_grave 단계에서만 연다: 다른 단계 중에 내 무덤이 화면에 보여도 지나가며 열지 않으니, 열게 하려면 recover_grave를 계획에 넣는다. follow·maintain처럼 행동 판단기가 고르는 목표나 목표 없음일 때는',
    '채집·제작·이동 규칙은 무덤을 recover_grave 단계에서만 연다: 다른 단계 중에 내 무덤이 화면에 보여도 지나가며 열지 않으니, 열게 하려면 recover_grave를 계획에 넣는다. follow·farm·maintain처럼 행동 판단기가 고르는 목표나 목표 없음일 때는',
  ],
];
const BRIEF_DIG_REVERT_PAIRS = [
  ['\n  - explore: 평소 탐험(mode 생략) 또는 채굴 탐험(mode "dig": 안쪽이 안 보이는 벽 덩어리를 열린 길보다 먼저 파고 듦, 벽 수 제한 없음, 끝은 step.stop·set). 두꺼운 벽을 뚫어 자원을 찾거나 벽 한도 초과로 막힐 때 쓴다.', ''],
  [
    'mode/second를 쓰는 것은 생활 목표와 explore(mode: "dig"만)이고 각 줄의 칸 목록을 따른다(생활 목표·explore 밖의 새 selector와 craft/store/take의 mode/second는 거절된다).',
    'mode/second를 쓰는 것은 생활 목표이고 각 줄의 칸 목록을 따른다(생활 외 목표의 새 selector와 craft/store/take의 mode/second는 거절된다).',
  ],
  [
    '- 탐험(explore): 처음 보는 곳을 돌아다님(mode "dig"를 주면 안쪽이 안 보이는 벽 덩어리를 열린 길보다 먼저 파고 들어감; 끝은 직접 멈춤)',
    '- 탐험(explore): 처음 보는 곳을 돌아다님',
  ],
  [
    'life_observation은 마지막 생활 실행 결과(목표 요청·일이 된 것으로 확인한 양·목표에 남은 양, 실패 이유)가 있을 때 실린다.',
    'life_observation은 생활 목록이 열렸거나 프로그램이 강제 닫힘을 알렸거나 마지막 생활 실행 결과·생활 관측 사실(목표 요청·일이 된 것으로 확인한 양·목표에 남은 양, 실패 이유)이 있을 때 실린다.',
  ],
];
const BRIEF_REVERT_PAIRS = [
  ['report 그 답이 응답한 보고 번호, ', ''],
  [
    'expedition_observation에는 마지막 위치의 주변 자원 요약(near)과 필요 시 원부탁의 명시 확보 상한(limits)이 온다.',
    'expedition_observation에는 현장 곁일/재개·관측 확보량·귀환/후속 맥락이 온다.',
  ],
  [
    'life_observation은 생활 목록이 열렸거나 프로그램이 강제 닫힘을 알렸거나 마지막 생활 실행 결과·생활 관측 사실(목표 요청·일이 된 것으로 확인한 양·목표에 남은 양, 실패 이유)이 있을 때 실린다. goal_observation은 목표 조건을 프로그램이 관측한 글이고(관측한 것이 있을 때 실림), execution_observation은 마지막 실행 결과(앞 목표 실행 포함, 방금 life_observation에 실린 생활 결과 제외)와 실행 중 관측이다(매 보고, 둘 다 없으면 "없음").',
    "life_observation은 생활 목록의 자리('닫힘'이면 목록을 보고 있지 않음. 목록을 둘러보는 것은 farm·maintain·unequip처럼 행동 판단기가 고르는 목표일 때다)와 마지막 생활 실행의 결과(목표 요청·일이 된 것으로 확인한 양·목표에 남은 양, 실패 이유)다(생활 목표이거나 생활 목록·생활 실행 결과가 있을 때 실림). goal_observation은 목표 조건을 프로그램이 관측한 글이고(관측한 것이 있을 때 실림), execution_observation은 지금 몸 동작을 프로그램이 관측한 글이다(매 보고).",
  ],
  [
    '- expedition_observation: 마지막 관측 위치의 주변 자원 요약과 명시 확보 상한을 객체로 싣는다(매 보고). at(마지막 관측 좌표, 관측이 있을 때만), near(주변 자원을 종류별 관측 좌표 수("N곳")와 최소 거리로 묶은 배열 — 목표·계획·보조 목표·값진 자원은 대표 좌표와 함께 앞에 실리고, report_slim이면 그 밖의 일반 자원은 가까운 상위 6종(지형 벽은 후순위)만 실리고 나머지 대상 수는 건수로 표시된다; 관측이 없으면 []), limits(원부탁의 명시 확보 상한이 있을 때만: order 원부탁 번호(-1이면 원부탁 미확정이나 상한은 적용됨)·item·acquired·max), limit_error(상한 원부탁 미확정 등 오류가 있을 때만)가 온다. limits가 걸린 품목은 상한을 넘겨 채집하지 않으며, 상한 초과를 막을 수 없으면 프로그램이 실행을 보류한다. 판단: 확보량과 주변 자원을 보고 곁일·귀환·연장·재개를 계획으로 정한다. 도착은 보관·제작·부탁의 완료와 별개다. 가는 길 가까이의 다른 광석 챙기기도 프로그램 규칙이 한다.',
    '- expedition_observation: 지금 원정 작업의 사실을 프로그램이 한 줄 글로 싣는다(매 보고). 차례로 원래 부탁(열린 호스트 지시의 글), 현재 작업(지금 목표), 곁일 누적 초, 재개 대상(곁일 뒤 돌아갈 원작업, 설명은 그것을 고를 때 기준), 이번 접속 관측 채집 확보(지금 목표 품목의 수), 마지막 결과(마지막으로 끝난 몸 동작의 결과), 귀환 맥락, 다음 작업(남은 계획 단계), 탐색 목록 대상 수, 상위 판단·재량 조건(네가 전에 준 판단과 그때의 단계), 원정 채집 작업 기록(지금 단계와 지난 단계마다 확보/count), 명시 수량 조건(max_count: 원부탁마다 최대/실제 확보), 실행 경계, 조건 소유 확인(max_order 관련 문제), 마지막 현장 관측(그때 위치와 보인 자원 기회들, " / "로 이음; 그 뒤 상태는 재확인)이 온다. 판단: 원래 부탁과 현재 작업이 맞는지, 확보량이 다음 단계에 충분한지 보고 곁일·귀환·연장·재개를 계획으로 정한다. 도착은 보관·제작·부탁의 완료와 별개다. 가는 길 가까이의 다른 광석 챙기기도 프로그램 규칙이 한다. 현장 관측이 길면 지시·목표에 나온 이름·좌표와 맞는 것과 앞쪽 것이 실리고 잘린 수가 표시된다. report_slim이면 현장 관측은 가까운 것과 목표·계획·보조 목표 품목의 대상으로, 작업 기록은 지금 단계와 최근 지난 단계로 줄고 줄인 수가 표시된다',
  ],
  [
    '- craft_needed: 지금 목표의 제작 준비 사실(제작대 미관측·상위 제작대 place 필요·기억 제작대 이동·도구/상자 준비·실행 후보 실패 이유·plan.short에 없는 재료 부족 등). 비어 있으면 0개다',
    '- craft_needed: 지금 목표를 위해 만들어야 하거나 모자란 것(게임 쪽 준비 메모). 비어 있으면 그런 것이 0개다',
  ],
  [
    'chests, expedition_observation.near)은',
    'chests, expedition_observation의 현장 관측)은',
  ],
];
const revertStage6Brief = (b) => BRIEF_STAGE6_REVERT_PAIRS.reduce((s, [cur, prev]) => s.replace(cur, prev), b);
const revertMaintainBrief = (b) => BRIEF_MAINT_REVERT_PAIRS.reduce((s, [cur, prev]) => s.replace(cur, prev), revertStage6Brief(b));
const revertFarmBrief = (b) => BRIEF_FARM_REVERT_PAIRS.reduce((s, [cur, prev]) => s.replace(cur, prev), revertMaintainBrief(b));
const revertDigBrief = (b) => BRIEF_DIG_REVERT_PAIRS.reduce((s, [cur, prev]) => s.replace(cur, prev), revertFarmBrief(b));
const revertBrief = (b) => BRIEF_REVERT_PAIRS.reduce((s, [cur, prev]) => s.replace(cur, prev), revertDigBrief(b));
const hash = (x) => crypto.createHash('sha256').update(`${x.brief}\n===== TURN =====\n${x.turn}`).digest('hex').slice(0, 16);
const hashText = (s) => crypto.createHash('sha256').update(s).digest('hex').slice(0, 16);
const LIVE_FIXTURES = liveReports();
const D = await drive();
const briefHashes = new Set(D.map((x) => hashText(x.brief)));
const revertedBriefHashes = new Set(D.map((x) => hashText(revertBrief(x.brief))));
const STAGE6_SEL_IDX = new Set([10, 11, 15, 17]);
const STAGE6_ALWAYS_PAIRS = BRIEF_STAGE6_REVERT_PAIRS.filter((_, i) => !STAGE6_SEL_IDX.has(i));
const STAGE6_BACKUP_PAIRS = [BRIEF_STAGE6_REVERT_PAIRS[11], BRIEF_STAGE6_REVERT_PAIRS[15]];
const MAINT_ALWAYS_PAIRS = BRIEF_MAINT_REVERT_PAIRS.filter((_, i) => i !== 6 && i !== 8);
const FARM_ALWAYS_PAIRS = BRIEF_FARM_REVERT_PAIRS.filter((_, i) => i !== 8 && i !== 10);
for (const x of D) {
  const k = `${x.label}/${x.blocks ? 'all' : 'none'}`;
  ok(hash(x) === GOLDEN[k], `plan.mjs ${k}: brief + turn matches golden (${hash(x)})`);
  const stage6Found = STAGE6_ALWAYS_PAIRS.every(([cur]) => x.brief.includes(cur))
    && (x.label !== 'back_up' || STAGE6_BACKUP_PAIRS.every(([cur]) => x.turn.includes(cur)));
  const revertedF0 = { ...x, brief: revertStage6Brief(x.brief), turn: revertStage6Brief(x.turn) };
  ok(stage6Found && hash(revertedF0) === OLD_GOLDEN_F0F4DEAE2[k],
    `plan.mjs ${k}: reverting stage-6 brief changes restores f0f4deae2 golden (${hash(revertedF0)})`);
  const maintFound = MAINT_ALWAYS_PAIRS.every(([cur]) => revertedF0.brief.includes(cur));
  const reverted5d = { ...x, brief: revertMaintainBrief(x.brief), turn: revertMaintainBrief(x.turn) };
  ok(maintFound && hash(reverted5d) === OLD_GOLDEN_5DFAECAA9[k],
    `plan.mjs ${k}: reverting maintain-script brief changes restores 5dfaecaa9 golden (${hash(reverted5d)})`);
  const farmFound = FARM_ALWAYS_PAIRS.every(([cur]) => reverted5d.brief.includes(cur));
  const reverted44 = { ...x, brief: revertFarmBrief(x.brief), turn: revertFarmBrief(x.turn) };
  ok(farmFound && hash(reverted44) === OLD_GOLDEN_44EBA6C4B[k],
    `plan.mjs ${k}: reverting farm-script brief changes restores 44eba6c4b golden (${hash(reverted44)})`);
  const digFound = BRIEF_DIG_REVERT_PAIRS.every(([cur]) => reverted44.brief.includes(cur));
  const reverted0c = { ...reverted44, brief: revertDigBrief(x.brief) };
  ok(digFound && hash(reverted0c) === OLD_GOLDEN_0C6D7AE5F[k],
    `plan.mjs ${k}: reverting dig-explore brief changes restores 0c6d7ae5f golden (${hash(reverted0c)})`);
  const allFound = BRIEF_REVERT_PAIRS.every(([cur]) => reverted0c.brief.includes(cur));
  const revertedBrief = revertBrief(x.brief);
  if (OLD_GOLDEN_8D54D826B[k]) {
    const reverted = { ...reverted0c, brief: revertedBrief };
    ok(allFound && hash(reverted) === OLD_GOLDEN_8D54D826B[k],
      `plan.mjs ${k}: reverting brief lines restores baseline golden (${hash(reverted)})`);
  } else {
    const rep = JSON.parse(x.turn.split('이번 구간 보고(JSON):\n')[1].split('\n')[0]);
    const r13Exp = LIVE_FIXTURES.r13.report.expedition_observation;
    ok(allFound && briefHashes.size === 1 && revertedBriefHashes.size === 1 && rep.expedition_observation === r13Exp,
      `plan.mjs ${k}: reverted brief matches baseline across all scenes (${hashText(revertedBrief)}); legacy string expedition_observation matches r13 raw string (${r13Exp.length} chars)`);
  }
}
{
  const fullCombined = `${briefRawOf().split('{{name}}').join('Claude')}\n\n${fs.readFileSync(path.join(HERE, '..', 'brief-select.md'), 'utf8').replace(/^\uFEFF/, '').replace(/\r\n/g, '\n')}`;
  const everyFound = BRIEF_STAGE6_REVERT_PAIRS.every(([cur]) => fullCombined.includes(cur));
  const fullReverted = revertStage6Brief(fullCombined);
  const everyReverted = BRIEF_STAGE6_REVERT_PAIRS.every(([cur, prev]) => !fullReverted.includes(cur) && (!prev || fullReverted.includes(prev)));
  ok(everyFound && everyReverted && D.length === 8,
    `stage-6 full brief + brief-select revert covers all ${BRIEF_STAGE6_REVERT_PAIRS.length} pairs (fixed 8 scenes preserved)`);
}
{ const t = D.find((x) => x.label === 'goal_done' && x.blocks).turn;
  const at = ['prefetched (지난 판단', 'memory front block (goal_done)', `carried failures of ${W}/claude`, '이번 판단의 기억 찾아보기', 'lasting block of claude'].map((s) => t.indexOf(s));
  ok(at.every((i, k) => i > 0 && (k === 0 || i > at[k - 1])), `the blocks in the turn, in order: prefetch, front, carried failures, search note, lasting (${at.join(',')})`); }

// ---- 2. assemble() = the inline assembly of plan.mjs before it (plan.mjs of 6e676b5c5 and e56cf7005, the selection to reportTurn, with the
// prefetched string grown as it was: pf, front, then after the selection lastjoin and the carried failures)
function ref({ selector, body, briefOf, pk, report, ctx, name, index, noSearch, recvAt, blocks, searchNote, lastingBlock }) {
  let brief = briefOf(), prefetched = '';
  if (blocks.pf) prefetched = blocks.pf;
  if (blocks.front) prefetched = prefetched ? `${prefetched}\n\n${blocks.front}` : blocks.front;
  let sel = null, selErr = '', turnBody = body, facts = '', lead = '', numberLast = false;
  if (selector?.on()) {
    try {
      sel = selector.select({ pk, report, view: ctx?.view || null, name, hostName: ctx?.store.meta().hostName || '', prefetched: !!prefetched, recall: !!index || !noSearch, mem: ctx, nowSec: recvAt / 1000, stock: body.stock, goalFacts: body.goal_facts, eventsFacts: body.events_facts, gearFacts: body.gear_facts, vitalsFacts: body.vitals_facts, worldFacts: body.world_facts, obsFacts: body.obs_facts });
      turnBody = { ...body, report: sel.report }; facts = sel.facts;
      if (sel.brief) brief = sel.brief;
      if (sel.split) { lead = sel.varying || ''; numberLast = true; }
    } catch (e) { sel = null; turnBody = body; facts = ''; lead = ''; numberLast = false; brief = briefOf(); selErr = String(e?.stack || e).slice(0, 300); }
  }
  if (blocks.lastjoin) prefetched = prefetched ? `${prefetched}\n\n${blocks.lastjoin}` : blocks.lastjoin;
  const carried = blocks.failCarried; if (carried) prefetched = prefetched ? `${prefetched}\n\n${carried}` : carried;
  const baseTurn = reportTurn(turnBody, { index, prefetched, searchNote, facts, lead, numberLast, lasting: lastingBlock });
  return { brief, turn: baseTurn, prefetched, sel, selErr, turnBody, facts };
}
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'assemble-test-'));
const root = liveWorld(path.join(T, 'AIPlayers'), game);
const LIVE = liveReports(), briefRaw = briefRawOf(), whole = briefRaw.split('{{name}}').join('Claude');
const openMemory = createMemoryOpener(viewForCall);
const noMs = (l) => (l ? { ...l, ms: 0 } : l);
const sameOut = (a, b) => a.brief === b.brief && a.turn === b.turn && a.prefetched === b.prefetched && a.selErr === b.selErr && a.facts === b.facts
  && JSON.stringify(a.turnBody) === JSON.stringify(b.turnBody) && !!a.sel === !!b.sel && JSON.stringify(noMs(a.sel?.log)) === JSON.stringify(noMs(b.sel?.log));
// every subset of the four blocks (each block's text names it)
const SUBSETS = Array.from({ length: 16 }, (_, m) => Object.fromEntries(BLOCK_ORDER.filter((_, i) => m & (1 << i)).map((k) => [k, `${k} block\n두 줄`])));
const CFGS = [['selection on', {}], ['brief whole', { selectBrief: false }], ['selection off', { selectCut: false, selectFacts: false, selectBrief: false }]];
let n = 0, bad = [];
for (const [label, rid, trigger] of SCENES) {
  const report = { ...structuredClone(LIVE[rid].report), trigger };
  const body = makePlanBody({ member: 'claude', world: W, report_id: +rid.slice(1), goal_rev: 22, report, sides: makeSideBundle(report, {}, { include: ['goal_facts', 'events_facts'] }) });
  const ctx = openMemory({ root, world: W, member: 'claude', game, report, goalFacts: body.goal_facts, eventsFacts: body.events_facts, recvAt: NOW * 1000, joinEnd: false, includeReportView: true, reportId: body.report_id });
  ctx.memTime = true;
  const index = memoryIndex(ctx), pk = `${W}/claude`;
  for (const [cl, cfg] of CFGS) {
    for (const blocks of SUBSETS) for (const lastingBlock of ['', 'lasting block']) for (const noSearch of [false, true]) {
      const searchNote = noSearch ? '이번 판단에는 기억 찾아보기(recall)를 쓸 수 없다(x).' : '이번 판단의 기억 찾아보기(recall): 최대 2번.';
      const s1 = createSelector({ game, briefRaw, cfg, logsDir: null }), s2 = createSelector({ game, briefRaw, cfg, logsDir: null });
      for (const s of [s1, s2]) s.note(pk, { goal: { do: 'craft' } });
      const o = ref({ selector: s1, body, briefOf: () => whole, pk, report, ctx, name: 'Claude', index, noSearch, recvAt: NOW * 1000, blocks, searchNote, lastingBlock });
      const a = assemble({ selector: s2, body, brief: whole, index, searchNote, lasting: lastingBlock, blocks },
        { pk, report, view: ctx.view || null, name: 'Claude', hostName: ctx.store.meta().hostName || '', recall: !!index || !noSearch, mem: ctx, nowSec: NOW, stock: body.stock, goalFacts: body.goal_facts, eventsFacts: body.events_facts });
      n++; if (!sameOut(a, o) || a.error) bad.push(`${label} ${cl} ${Object.keys(blocks).join('+') || '-'} ${lastingBlock ? 'lasting' : ''} ${noSearch ? 'nosearch' : ''}`);
    }
  }
}
ok(!bad.length && n === SCENES.length * CFGS.length * 16 * 4, `assemble = the inline assembly before it: ${n} cases (4 triggers × selection on / brief whole / off × 16 block sets × lasting × search), brief, turn, prefetched, sent report, facts, selection log`, bad.slice(0, 5).join(' | '));
{ const report = LIVE.r12.report, body = { report_id: 12, goal_rev: 22, report };
  const flag = (blocks) => { let f; assemble({ selector: { on: () => true, select: (x) => { f = x.prefetched; return { report, facts: '', brief: '', varying: '', split: false, log: {} }; } }, body, brief: whole, blocks }, { report }); return f; };
  ok(flag({ pf: 'p' }) === true && flag({ front: 'f' }) === true && flag({ lastjoin: 'l', failCarried: 'c' }) === false && flag({}) === false, 'the selection\'s prefetched flag: the prefetch or the front only (not the join-end block, not the carried failures)'); }

// ---- 3. a selection that throws: as with the selection off (the old fallback), and the log's selErr
{ const report = LIVE.r14.report, body = { report_id: 14, goal_rev: 22, report };
  const boom = { on: () => true, select: () => { throw new Error('boom in select'); } };
  const blocks = { pf: 'pf', lastjoin: 'lj' };
  const a = assemble({ selector: boom, body, brief: whole, index: 'idx', searchNote: 'note', lasting: 'L', blocks }, { report });
  const o = ref({ selector: boom, body, briefOf: () => whole, pk: '', report, ctx: null, name: 'Claude', index: 'idx', noSearch: true, recvAt: NOW * 1000, blocks, searchNote: 'note', lastingBlock: 'L' });
  ok(a.sel === null && a.brief === whole && a.turn === reportTurn(body, { index: 'idx', prefetched: 'pf\n\nlj', searchNote: 'note', lasting: 'L' }) && a.turnBody === body && a.facts === '',
    'a selection that throws: sel null, the whole brief, the report as it is in the turn');
  ok(/boom in select/.test(a.selErr) && a.selErr.length <= 300 && a.error?.message === 'boom in select' && a.selErr.split('\n')[0] === o.selErr.split('\n')[0] && sameOut({ ...a, selErr: '' }, { ...o, selErr: '' }), `selErr (the stack's head, ≤ 300) and the error; the rest as the old fallback (${a.selErr.split('\n')[0]})`);
  const s = createSelector({ game, briefRaw, cfg: {}, logsDir: null });
  const b2 = { report_id: 3, goal_rev: 1, report: 'not an object' };
  const x = assemble({ selector: s, body: b2, brief: whole }, { report: b2.report });
  ok(x.sel === null && /the report is not an object/.test(x.selErr) && x.brief === whole && x.turn === reportTurn(b2, {}), 'select.mjs\'s own throw (a report that is not an object): the same fallback'); }

// ---- 4. rebuild.mjs: single assembly path through the tree's assemble.mjs
{ const REPO = path.resolve(HERE, '..', '..', '..');
  const t = await loadTree(REPO, null);
  ok(t.asm && t.asm.assemble === assemble, 'rebuild.mjs loadTree: the tree\'s assemble.mjs, the very function plan.mjs calls');
  let calls = 0; const spy = { ...t, asm: { assemble: (o, si) => { calls++; return t.asm.assemble(o, si); } } };
  const report = structuredClone(LIVE.r12.report);
  const sc = { world: W, member: 'claude', name: 'Claude', report_id: 12, goal_rev: 22, recvAt: NOW * 1000, mem_state: null,
    select_in: { on: true, switches: { cut: true, facts: true, brief: true }, memoryIndex: true, memTime: true, joinEnd: false, view0: null, hostName: '', lastKinds: ['craft'], prefetchedFlag: true, recall: true, nowSec: NOW },
    blocks: { index: 'index', pf: 'pf block', front: '', failCarried: 'carried', searchNote: 'note', lasting: 'lasting' }, body: { report } };
  const r1 = await rebuildScene(spy, T, 'x', sc);
  const directSel = createSelector({ game: null, briefRaw, cfg: { promptSelect: true, selectCut: true, selectFacts: true, selectBrief: true }, logsDir: null });
  directSel.note(`${W}/claude`, { plan: [{ do: 'craft' }] });
  const d1 = assemble({ selector: directSel, body: { report_id: 12, goal_rev: 22, report }, brief: whole, index: 'index', searchNote: 'note', lasting: 'lasting', blocks: { pf: 'pf block', front: '', lastjoin: '', failCarried: 'carried' } },
    { pk: `${W}/claude`, report, view: null, name: 'Claude', hostName: '', recall: true, mem: null, nowSec: NOW, stock: undefined, goalFacts: undefined });
  ok(calls === 1 && r1.brief === d1.brief && r1.turn === d1.turn && JSON.stringify(r1.chunks) === JSON.stringify(d1.sel?.log?.varying_ids || d1.sel?.log?.sections || null) && r1.turn.includes('pf block\n\ncarried'), `rebuildScene goes through assemble once and matches direct assemble (${r1.turn.length} chars)`);
  let threw = false; try { await rebuildScene({ ...t, asm: null }, T, 'x', sc); } catch { threw = true; }
  ok(threw, 'rebuildScene rejects a tree without assemble.mjs');
  const off = { ...sc, select_in: { ...sc.select_in, on: false } };
  const r2 = await rebuildScene(spy, T, 'x', off);
  const d2 = assemble({ selector: null, body: { report_id: 12, goal_rev: 22, report }, brief: whole, index: 'index', searchNote: 'note', lasting: 'lasting', blocks: { pf: 'pf block', front: '', lastjoin: '', failCarried: 'carried' } },
    { pk: `${W}/claude`, report, view: null, name: 'Claude', hostName: '', recall: true, mem: null, nowSec: NOW, stock: undefined, goalFacts: undefined });
  ok(calls === 2 && r2.brief === d2.brief && r2.turn === d2.turn && r2.chunks === null, 'and with the selection off'); }

// ---- 5. stage-6 selected goal_stalled (ExecBlocked / Unconfirmed), valuable selection, and new report fields
{
  const sel = createSelector({ game, briefRaw, cfg: {}, logsDir: null });
  const stalledCases = [
    {
      name: 'ExecBlocked',
      whyEnded: '막힘 · 방금 — 재료 부족(CopperBar 0/2)',
      stopped: { at: 'craft CopperMiningPick 1', why: '붙잡힘 — 막힘(같은 단계 1번째)', left: ['give CopperMiningPick 1 host'] },
    },
    {
      name: 'Unconfirmed',
      whyEnded: '결과 모름 · 방금 — 사용 입력 뒤 결과 미확인',
      stopped: { at: 'use HealingPotion 1', why: '붙잡힘 — 결과 모름', left: ['home'] },
    },
  ];
  const [stalledCur, stalledPrev] = BRIEF_STAGE6_REVERT_PAIRS[17];
  const [valCur, valPrev] = BRIEF_STAGE6_REVERT_PAIRS[10];
  for (const sc of stalledCases) {
    const report = { ...structuredClone(LIVE.r12.report), trigger: 'goal_stalled', why_ended: sc.whyEnded, plan: { stopped: sc.stopped } };
    const body = { member: 'claude', world: W, report_id: 91, goal_rev: 23, report, goal_facts: goalFrom(report), events_facts: eventsFrom(report) };
    const a = assemble({ selector: sel, body, brief: whole, index: '', searchNote: '', lasting: '', blocks: {} },
      { pk: `${W}/claude`, report, view: null, name: 'Claude', hostName: 'Luminous', recall: true, mem: null, nowSec: NOW, goalFacts: body.goal_facts, eventsFacts: body.events_facts });
    const revBrief = revertStage6Brief(a.brief), revTurn = revertStage6Brief(a.turn);
    ok(a.sel?.split === true && a.sel.log.varying_ids.includes('b.r.stalled')
      && a.turn.includes(stalledCur) && !a.brief.includes(stalledCur)
      && a.brief.includes('step.stop을 함께 쓰면 그 단계의 결과(막힘 또는 결과 모름)를 받아들이고 다음 단계부터 잇는다')
      && revTurn.includes(stalledPrev) && !revTurn.includes(stalledCur)
      && revBrief.includes('step.stop을 함께 쓰면 그 단계의 결과(막힘)를 받아들이고 다음 단계부터 잇는다'),
      `goal_stalled (${sc.name}): selected brief exposes updated line 128 in varying and reverts cleanly via Stage6`);
  }
  const rv = { ...structuredClone(LIVE.r12.report), trigger: 'host_said', host_order: { id: 99, text: '@Claude 값진 광석 보이면 알려 줘', ago_s: 2, state: '받음', note: '' } };
  const av = assemble({ selector: sel, body: { member: 'claude', world: W, report_id: 92, goal_rev: 24, report: rv }, brief: whole, blocks: {} },
    { pk: `${W}/claude`, report: rv, view: null, name: 'Claude', hostName: 'Luminous', recall: true, mem: null, nowSec: NOW, goalFacts: goalFrom(rv), eventsFacts: eventsFrom(rv) });
  ok(av.sel?.split === true && av.sel.log.varying_ids.includes('b.valuable') && av.turn.includes(valCur) && !av.sel.varying.includes('행동 판단기')
    && revertStage6Brief(av.turn).includes(valPrev),
    'valuable selected scene exposes updated line 96 without legacy judge wording and reverts cleanly via Stage6');

  const rNew = structuredClone(LIVE.r12.report);
  rNew.can_do = { ...(rNew.can_do || {}), sleep: true };
  rNew.inventory_actions = {
    ...(rNew.inventory_actions || {}),
    bag_slots: [{ slot: 0, item: 'HealingPotion', count: 2, usable: true }, { slot: 1, item: 'WoodMiningPick', count: 1 }],
    operations: ['equip', 'unequip', 'hold', 'store', 'take', 'drop', 'give', 'use'],
  };
  const aNew = assemble({ selector: sel, body: { member: 'claude', world: W, report_id: 93, goal_rev: 25, report: rNew }, brief: whole, blocks: {} },
    { pk: `${W}/claude`, report: rNew, view: null, name: 'Claude', hostName: 'Luminous', recall: true, mem: null, nowSec: NOW, goalFacts: goalFrom(rNew), eventsFacts: eventsFrom(rNew) });
  const sentRep = JSON.parse(aNew.turn.split('이번 구간 보고(JSON):\n')[1].split('\n')[0]);
  ok(aNew.sel?.split === true
    && sentRep.can_do?.sleep === true
    && sentRep.inventory_actions?.bag_slots?.[0]?.usable === true
    && sentRep.inventory_actions?.operations?.includes('use')
    && aNew.brief.includes('sleep: 지금 시야 안에 내 침대나 빈 침대가 있으면 true')
    && aNew.brief.includes('bag_slots의 usable:true는 use로 입력을 시도할 수 있는 물건')
    && aNew.brief.includes('장비·보관·사용 조작(operations; use 포함)')
    && !('sleep' in (LIVE.r12.report.can_do || {})),
    'separate input test carries can_do.sleep, bag_slots[].usable, and operations use while keeping past fixtures intact');
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
