// 기지 비전 설계 시뮬: real game maps as vision-sim cases (Tools/vision-sim/cases/real-*/: area-input.json copied from the game or a
// live record, case.json, facts.md). The sources are read only. Run once:  node Tools/vision-sim/make-real-cases.mjs
// The range: the base's inside from the base-areas.json beside the source (runs [y, x0, x1]), less the dig add_tiles made after the
// cutoff (the judgement the case stands for). The facts the record does not keep (to_place, signal, the farm plan, the ledgers) are
// left out: a first main-base design with no signal and no host words, unless the case is a redesign (situation + previous zones).
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const OUT = path.join(HERE, 'cases');
const W1 = 'C:\\Users\\user\\AppData\\LocalLow\\Pugstorm\\Core Keeper\\AIPlayers\\326aa3c4b412a53b6e7b493b6ef24a94';
const S = 'C:\\Dev\\.head\\sessions\\코어키퍼-AI-캐릭터\\work\\2026-11';
const REDO = '호스트가 "기지 물건이 여기저기 흩어져 어지러우니 정리해서 기지를 다시 설계해 줘"라고 했다(설계 다시). 지금 놓인 물건은 [사실]의 번호로 남아 있고, 새 설계에 맞지 않는 것은 moves로 옮기자고 제안할 수 있다.';

const CASES = [
  {
    name: 'real-1122-first', area: path.join(W1, 'base-area-input-base.json'), areas: path.join(W1, 'base-areas.json'),
    cutoff: Date.parse('2026-11-22T04:03:12Z') / 1000, members: 4,
    about: '11-22 실플레이 월드 326aa3c4, 첫 본 기지 설계 상황. base-area-input-base.json(04:02:29Z, 첫 설계 43초 전·굴착 전 지형, 놓인 시설·상자 0개).',
  },
  {
    name: 'real-play-1116', area: path.join(S, '2026-11-15-기지설계-1단계', 'play-20261116', 'aiplayers-world', 'base-plan-input-base.json'),
    areas: path.join(S, '2026-11-15-기지설계-1단계', 'play-20261116', 'aiplayers-world', 'base-areas.json'), plan: 'base-plan.json', members: 4,
    about: '11-16 실플레이 월드 0a026471, 기지 지점 (-33,12). 이 지도로 claude가 gen 2 설계를 냈다(map_hash 8e8af3fdc6b7e5d0). 앞 설계(gen 1)는 남아 있지 않아 첫 설계처럼 둔다.',
  },
  {
    name: 'real-worldA-1121', area: path.join(S, '2026-11-21-리팩토링-실행', 'live', 'integrated', 'world-A-before', 'base-plan-input-base.json'),
    areas: path.join(S, '2026-11-21-리팩토링-실행', 'live', 'integrated', 'world-A-before', 'base-areas.json'), plan: 'base-plan.json', members: 4,
    about: '11-21 리팩토링 실기 월드 b39072f4, 기지 지점 (-81,32), 기지 구역 A. 이 지도로 gemini가 gen 1 설계를 냈다(map_hash f35800166bce8114).',
  },
  {
    name: 'real-structopt-1122', area: path.join(S, '2026-11-22-구조최적화', 'live', 'struct-opt-c243be0bcea5', 'base-before', 'base-plan-input-base.json'),
    areas: path.join(S, '2026-11-22-구조최적화', 'live', 'struct-opt-c243be0bcea5', 'base-before', 'base-areas.json'), plan: 'base-plan.json', members: 4,
    about: '11-22 구조최적화 실기, real-worldA-1121과 같은 월드 b39072f4·같은 기지 지점, 기지 구역 A+B(호스트가 정함). 이 지도로 gemini가 gen 1 설계를 냈다(map_hash 3060baea9069f669).',
  },
  {
    name: 'real-1122-scatter', area: path.join(W1, 'base-plan-input-base.json'), areas: path.join(W1, 'base-areas.json'), planPrev: path.join(W1, 'base-plan.json'),
    cutoff: Date.parse('2026-11-22T04:26:42Z') / 1000, members: 4, situation: REDO,
    about: '11-22 실플레이 월드 326aa3c4의 04:26 지도(그날 AI가 시설을 흩어 놓은 뒤). 기지 지점 (0,0)에서 32칸 안 시설·상자 7개: 서쪽 4~8칸에 6개가 몰렸고 화로 하나가 동쪽 16칸. 설계 다시 상황, 앞 설계 = 이 지도로 낸 지금의 base-plan.json(gen 1).',
  },
  {
    name: 'real-play-1116-redo', area: path.join(S, '2026-11-15-기지설계-1단계', 'play-20261116', 'aiplayers-world', 'base-plan-input-base.json'),
    areas: path.join(S, '2026-11-15-기지설계-1단계', 'play-20261116', 'aiplayers-world', 'base-areas.json'),
    planPrev: path.join(S, '2026-11-15-기지설계-1단계', 'play-20261116', 'aiplayers-world', 'base-plan.json'), members: 4, situation: REDO,
    about: 'real-play-1116과 같은 지도를 설계 다시 상황으로. 기지 지점 (-33,12)에서 32칸 안 시설·상자 14개가 16~31칸에 퍼져 있다(살펴본 실기 지도 중 가장 많고 가장 넓게 흩어짐). 앞 설계 = 이 지도로 낸 gen 2(base-plan.json).',
  },
];

function rangeRects(areasFile, cutoff) {
  const j = JSON.parse(fs.readFileSync(areasFile, 'utf8'));
  const b = j.bases.find((x) => x.id === 'base') || j.bases[0];
  const tiles = new Set();
  for (const [y, x0, x1] of b.inside) for (let x = x0; x <= x1; x++) tiles.add(`${x},${y}`);
  let dropped = 0;
  if (cutoff != null)
    for (const a of b.pins?.add_tiles || [])
      if (a.unix > cutoff) for (const [y, x0, x1] of a.add_tiles) for (let x = x0; x <= x1; x++) if (tiles.delete(`${x},${y}`)) dropped++;
  // back to row runs as rects
  const rows = new Map();
  for (const t of tiles) { const [x, y] = t.split(',').map(Number); if (!rows.has(y)) rows.set(y, []); rows.get(y).push(x); }
  const rects = [];
  for (const [y, xs] of rows) {
    xs.sort((p, q) => p - q);
    let s = xs[0], e = xs[0];
    for (const x of xs.slice(1)) { if (x === e + 1) e = x; else { rects.push([s, y, e, y]); s = e = x; } }
    rects.push([s, y, e, y]);
  }
  return { rects, tiles: tiles.size, dropped, zones: b.zones_chosen, areasUnix: b.unix };
}

fs.mkdirSync(OUT, { recursive: true });
for (const c of CASES) {
  const dir = path.join(OUT, c.name);
  fs.mkdirSync(dir, { recursive: true });
  fs.copyFileSync(c.area, path.join(dir, 'area-input.json'));
  const area = JSON.parse(fs.readFileSync(c.area, 'utf8'));
  const r = rangeRects(c.areas, c.cutoff);
  const cj = { kind: 'base_plan', area: 'area-input.json', members: c.members, near: true, move: true, now: area.unix || 1794800000, range: { rects: r.rects } };
  const filled = [`area-input.json: ${c.area} 복사(unix ${area.unix}, base (${area.base.x},${area.base.y}), lo (${area.lo.x},${area.lo.y}) n ${area.n}, objects ${area.objects.length})`,
    `range: ${c.areas}의 base inside ${r.tiles}칸(구역 ${JSON.stringify(r.zones)}, 판단 unix ${r.areasUnix})` + (c.cutoff != null ? `, 기준 시각 ${new Date(c.cutoff * 1000).toISOString()} 뒤의 캐기 add_tiles ${r.dropped}칸 뺌` : '')];
  const guessed = ['members 4: 월드 settings의 멤버 수(11-22·11-16) / 11-21·11-22 b39072f4는 기록에 없어 4로 둠',
    'near·move 켬: 지금 모드 기본값으로 추정(그때 스위치 상태는 기록에 없음)',
    'now = area-input의 unix',
    '캐기 사실: 픽스처와 같은 대역(모든 자연 벽 캘 수 있음, 벽 장부 없음) — 실제 벽 장부·재료 데이터는 넣지 않음',
    '밭 일군 칸·작물(타일 겹침 정보)은 파일에 없어 모두 맨땅으로 그려짐'];
  const empty = ['to_place(앞으로 놓을 시설)·signal·farm_total·호스트 말·물건 장부(ledger_objects, 누가 놓았는지): 기록에 없어 비움'];
  if (c.planPrev) {
    const pj = JSON.parse(fs.readFileSync(c.planPrev, 'utf8'));
    const pb = pj.bases.find((x) => x.base?.id === 'base') || pj.bases[0];
    cj.previous = { zones: pb.zones.map((z) => ({ id: z.id, kind: z.kind, rects: z.rects })) };
    filled.push(`previous: ${c.planPrev}의 gen ${pb.gen} 구역 ${pb.zones.length}개(by ${pb.by}, input map_hash ${pb.input?.map_hash}) — 설계 다시 전의 지금 설계`);
  }
  if (c.situation) {
    cj.situation = c.situation;
    filled.push('situation: 설계 다시 상황 한 줄(run.mjs가 1·2턴 프롬프트의 [그림 색] 앞에 넣음) — 사용자 요청으로 만든 상황, 실제 호스트 말 아님');
  }
  fs.writeFileSync(path.join(dir, 'case.json'), JSON.stringify(cj) + '\n');
  fs.writeFileSync(path.join(dir, 'facts.md'), `# ${c.name}\n\n${c.about}\n\n## 채운 것\n${filled.map((l) => `- ${l}`).join('\n')}\n\n## 추정한 것\n${guessed.map((l) => `- ${l}`).join('\n')}\n\n## 비운 것\n${empty.map((l) => `- ${l}`).join('\n')}\n`);
  console.log(`${c.name}: range ${r.tiles} tiles (${r.rects.length} rects, dropped ${r.dropped})${c.planPrev ? ' + previous' : ''}${c.situation ? ' + situation' : ''}`);
}
