// test-inputs.mjs — shared test input builders for prompt-compare tests (prompts, first-report bodies, rebuild scenes).
import { vitalsFacts, worldFacts, makePlanBody } from '../../ai-bridge/test/report-fixture.mjs';

export function makePrompt(report, { brief = '안내', facts = '', lead = '', more = '', reportId = 1, goalRev = 2, tail = '' } = {}) {
  const leadPart = lead ? `${lead}\n\n` : '';
  const factsPart = facts ? `\n${facts}\n` : '';
  const morePart = more ? `\n${more}\n` : '';
  return `===== BRIEF =====\n${brief}\n===== TURN =====\n${leadPart}이번 구간 보고(JSON):\n${JSON.stringify(report)}\n${factsPart}${morePart}\n보고 번호 ${reportId}, 목표 수정 번호 ${goalRev}.\n${tail}`;
}

export function makeDumpPrompt(report, { header = '# member claude\n# select {"on":true}\n# brief fixed', ...promptOpts } = {}) {
  return `${header}\n${makePrompt(report, promptOpts)}`;
}

export function makeFirstReport(extra = {}) {
  return {
    trigger: 'auto_on',
    me: { hp: '100/100', gear: 'WoodMiningPick[슬롯 0] 쓸 만함(내구도 80/200)' },
    last_ended: { text: '나무(Wood) 5개 모으기', ago_s: 130 },
    experience: { recent: ['2분 전 gather:Wood×5(완료)'] },
    why_ended: '목표 끝남(오늘 13:05)',
    ...extra,
  };
}

export function makePlanRequest(report, { member = 'claude', world = 'w', report_id = 1, goal_rev = 1, ...extra } = {}) {
  return makePlanBody({ member, world, report_id, goal_rev, report, ...extra });
}

export function makeRebuildScene(opts = {}) {
  const {
    world = 'w',
    member = 'claude',
    name = 'Claude',
    report_id = 1,
    goal_rev = 1,
    report = {},
    body = {},
    select_in = {},
    blocks = {},
  } = opts;
  const vitals_facts = Object.hasOwn(opts, 'vitals_facts') ? opts.vitals_facts : vitalsFacts({ unix: 1, last_fight_downs: 0 });
  const world_facts = Object.hasOwn(opts, 'world_facts') ? opts.world_facts : worldFacts();
  const defaultReport = {
    trigger: 'periodic',
    me: { hp: '100/100', hunger: 68 },
    host_order: null,
    host_orders_open: [],
    goal_now: { text: '없음' },
    ...report,
  };
  return {
    world,
    member,
    name,
    report_id,
    goal_rev,
    select_in: {
      on: true,
      switches: { cut: true, facts: true, brief: true },
      recall: false,
      links: {},
      memoryIndex: false,
      memTime: false,
      hostName: '',
      ...select_in,
    },
    blocks: {
      index: '',
      searchNote: '',
      lasting: '',
      pf: '',
      front: '',
      failCarried: '',
      ...blocks,
    },
    body: {
      report: defaultReport,
      vitals_facts,
      world_facts,
      ...body,
    },
  };
}

export { vitalsFacts, worldFacts };
