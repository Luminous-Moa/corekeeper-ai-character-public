// select-retrieve.mjs — the condition search of prompt selection (2026-11-10 프롬프트선별-구현; no model call).
// 1. what is wanted: only from structure — the running goal's item (experience.running / the goal text the mod
//    writes), the plan's craft/smelt/gather steps, and in an open host order the object of a verb of obtaining
//    (만들·제작·제련·가공 / 캐·모아·구해·가져). A name used as a place or a means ("상자에 든", "용광로에 넣어"), a
//    part of another name and anything unclear give nothing: no fact line is better than a wrong one.
// 2. conditions: the wanted object's recipe (materials, amounts, where) from the game knowledge graph, as far as it is
//    open to this character (kg.mjs recipeOf with the character's view: known.json + what this report shows it has).
//    Every material is checked against this report's bag and the sum of every known chest; only what is still
//    lacking after both is opened further. Stops: met / met with the chests / nothing known.
// 3. situations: the bridge table (select-bridge.json) turns a trigger or a state of the report into goal kinds.
// 4. open host orders: what an order led to (the answer that took it up, the goals it set, their results) is read
//    from the character's memory graph (orderInGraph; memgraph.mjs), not guessed from the report's text. The record
//    lines of the same item in experience.recent are only kept in the cut list, wherever they are.
// Out: goal kinds (-> brief sections), list lines to keep when a list is cut, and short fact lines. A fact line says
// which of these it means: 없음 / 아직 모름 / 이번 입력에서 생략됨(이번 입력에 없음) / 조회하지 않음.
// Not here on purpose (not shown to help in the 2026-11-10 tests): embeddings, the behaviour graph's texts.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import * as kg from '../knowledge/kg.mjs';
import { listItems } from './select-report.mjs';
import { withMemoryStore, orderLinker, runLine, atTime } from './memory.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
export const loadTable = (f = path.join(HERE, 'select-bridge.json')) => {
  const t = JSON.parse(fs.readFileSync(f, 'utf8').replace(/^\uFEFF/, ''));
  t.templateRe = t.templates.map(([re, g]) => [new RegExp(re), g]);
  return t;
};

export const MAX_DEPTH = 6, FACT_LINES = 6, SHOW_STATIONS = 2, SHOW_RECORDS = 4, SHOW_CHESTS = 3, DOWN_RADIUS = 6, DOWN_RECENT_H = 24;
const CAP = { chests: 6, places: 8, 'exp.recent': 8, exp_field: 6, events: 4, 'exp.by_goal': 4, recent_downs: 6 };
const OPEN_STATES = new Set(['받음', '따름', '미룸', '막힘']);
const EMPTY_KNOWN = { seenId: [], heldId: [], tiles: [], dropSrc: [], dropItem: [] };
const J = (v) => (v == null ? '' : typeof v === 'string' ? v : JSON.stringify(v));
const filled = (v) => !(v === undefined || v === null || v === '' || (Array.isArray(v) && !v.length) || (typeof v === 'object' && !Array.isArray(v) && !Object.keys(v).length));
const esc = (s) => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

// ---------------------------------------------------------------- names
const NI = new WeakMap();
export function nameIndex(game) {
  if (NI.has(game)) return NI.get(game);
  const en = new Map(), ko = [];
  for (const [k, n] of Object.entries(game.nodes)) {
    if (!k.startsWith('o:') || !n.name || !(n.id > 0)) continue;   // (o:0 is the value None — "farm.hoe": "None" —, not a thing)
    if (!en.has(n.name)) en.set(n.name, k);
    if (n.ko && n.ko.length >= 2) ko.push([n.ko, k]);
    for (const a of n.alias || []) if (a.length >= 2) ko.push([a, k]);   // rules.json aliases ("수리대", "고철")
  }
  ko.sort((a, b) => b[0].length - a[0].length);
  // a Korean name or alias that more than one object answers to names none of them (hostMentions)
  const cnt = new Map();
  for (const [w, k] of ko) cnt.set(w, (cnt.get(w) || new Set()).add(k));
  const x = { en, ko, one: (w) => cnt.get(w)?.size === 1 };
  NI.set(game, x);
  return x;
}
const label = (game, k) => { const n = game.nodes[k]; return n ? (n.ko ? `${n.ko}(${n.name})` : n.name) : k; };
const idsIn = (game, txt) => (String(txt).match(/[A-Z][A-Za-z0-9]{2,}/g) || []).map((m) => nameIndex(game).en.get(m)).filter(Boolean);

// Object names in a text with where they stand: ObjectID spelling, then Korean names (the longest first; a shorter
// name inside a found one is not taken; a name glued to letters before it is not a name). {k, w, at, end}
export function findMentions(game, text) {
  const ni = nameIndex(game), out = [];
  const t = String(text);
  for (const m of t.matchAll(/[A-Z][A-Za-z0-9]{2,}/g)) { const k = ni.en.get(m[0]); if (k) out.push({ k, w: m[0], at: m.index, end: m.index + m[0].length }); }
  if (/[가-힣]/.test(t)) {
    let rest = t;
    for (const [name, k] of ni.ko) {
      for (let i = rest.indexOf(name); i >= 0; i = rest.indexOf(name, i + 1)) {
        if (i > 0 && /[가-힣A-Za-z0-9]/.test(rest[i - 1])) continue;
        out.push({ k, w: name, at: i, end: i + name.length });
        rest = rest.slice(0, i) + ' '.repeat(name.length) + rest.slice(i + name.length);
      }
    }
  }
  return out.sort((a, b) => a.at - b.at);
}

// ---------------------------------------------------------------- what the host said
// The host's words of this report: the order it carries (host_order: on host_said the new words), the orders still
// open, and on host_said the newest host line of the chat. Not a teammate's words, not the character's own.
// fresh: the words this call is about — on host_said, the order the report carries and the newest host line. An order
// that stays open is in every later report: its words are no longer fresh (hostKnowledge says them once).
export function hostWords(r) {
  const out = [], said = r.trigger === 'host_said';
  const add = (t, fresh) => { t = String(t || '').trim(); if (!t) return; const o = out.find((x) => x.text === t); if (o) o.fresh ||= fresh; else out.push({ text: t, fresh }); };
  if (r.host_order?.text) add(r.host_order.text, said);
  for (const o of Array.isArray(r.host_orders_open) ? r.host_orders_open : []) if (o?.text && OPEN_STATES.has(o.state)) add(o.text, false);
  if (said && Array.isArray(r.chat)) { const c = [...r.chat].reverse().find((x) => x?.host === true && x.text); if (c) add(c.text, true); }
  return out;
}
export const hostTexts = (r) => hostWords(r).map((x) => x.text);
// What must follow a Korean name in the host's sentence for it to be taken as that thing: a particle and then a
// non-letter ("수리대는", "고철이 나와", "상자들을"), the end or a punctuation mark, an amount or a bracket ("상자 15개",
// "용광로(39,-13)"), or a verb said of a thing ("수리대 놓아 줘", "고철 있어?"; a verb of obtaining only as an order to
// obtain it — orderVerb — so "구리 곡괭이 만들지 마" names nothing). Anything else is part of another word or of a
// longer name the game does not have ("나무꾼", "고치고", "버섯 야수": the host's word for a monster).
const NAME_END = /^(?:(?:들)?(?:은|는|이|가|을|를|에|에서|에다|에는|에도|으로|로|도|만|의|와|과|랑|이랑|하고|부터|까지|처럼|보다|마다|요|이요)(?![가-힣A-Za-z0-9])|\s*$|\s*[.,!?~…)\]"'(]|\s*\d|\s+(?:(?:좀|먼저|하나|지금)\s+)*(?:놓|설치|써|쓰|사용|있|없|필요|어디|몇|얼마|수리|분해|고쳐))/;
// Game names that are everyday words of another meaning ("전선에서 물러나", "그림을 그려"): taken as the thing only when
// the sentence handles a thing — an amount right after the name, or a verb of making, getting, storing, repairing, using.
const EVERYDAY = new Set(['그림', '표지', '곡물', '도도', '고치', '랩', '수건', '하프', '촉수', '자석', '등불', '전선', '폭탄', '보트', '레버', '드릴', '수프', '치즈', '케이크', '커리', '샐러드', '푸딩']);
const HANDLES = /만들|제작|제련|가공|캐(?=[\s서줘와고러]|$)|모아|모으|구해|가져|놓아|놓고|놓을|설치|보관|넣|꺼내|챙겨|수리|분해|고쳐|장착|착용|사용|먹어|먹고|심어|버려|버리/;
const AMOUNT = /^\s*\d+\s*(?:개|자루|벌|장)/;
// A name that is also (a word of) a monster's name ("슬라임", "폭탄" of 폭탄 딱정벌레) in a sentence about fighting or
// danger is the monster, and a monster is never taken (nor opened) by its name (user decision 2026-11-10).
const FIGHTS = /잡|죽|처치|싸우|싸워|공격|때려|때리|사냥|조심|피해|도망|몰려|나타|쫓|막아|물리|물러|터지|덤벼|위험/;
const MW = new WeakMap();
const monsterWords = (game) => {
  if (MW.has(game)) return MW.get(game);
  const s = new Set();
  for (const [k, n] of Object.entries(game.nodes)) if (k.startsWith('o:') && isMonster(n) && n.ko) { s.add(n.ko); for (const t of n.ko.split(' ')) if (t.length >= 2) s.add(t); }
  MW.set(game, s);
  return s;
};
const isMonster = (n) => n?.type === 'Creature' || (n?.role || []).includes('creature');
// The name stands for a place or a means, not for the thing wanted or asked about: "상자에 넣어", "용광로에서 꺼내",
// "포털로 와", "수리대 옆에 서", "상자에 든 광석".
const AS_PLACE = /^(?:들)?(?:에|에서|에다|에는|에도|으로|로)(?![가-힣A-Za-z0-9])|^\s*(?:옆|근처|앞|뒤|안|위|밑|쪽|주변)/;
// The sentence forbids, refuses or only asks back about it: "수리대는 만들지 마", "수리대 필요 없어", "수리대로 가지 말고",
// and a question with a verb of obtaining that orderVerb (review 2) does not take as an order ("만들었어?", "제련했어?").
// A statement about the thing is not denied ("수리대를 만들면 수리돼").
const DENIED = /지\s*(?:마|말|않|못)|안\s*해도|필요\s*없|그만|금지|하지\s*마/;
// The game things the host's words name, each resolved to one object: ObjectID spelling (of a thing that has a game
// name: not None, Player, Water, Lava and other bare values), the game's Korean name, an alias — as a whole word. A name
// several objects share, an everyday or monster word used otherwise, and a monster give nothing. In the order they
// are said, each object once: {k, w, fresh (said in this call's new words), place, denied}.
export function hostMentions(game, r) {
  const ni = nameIndex(game), mw = monsterWords(game), out = new Map();
  for (const { text, fresh } of hostWords(r)) {
    for (const m of findMentions(game, text)) {
      const n = game.nodes[m.k];
      if (!n || !(n.id > 0) || m.k === 'o:6000' || !n.ko || isMonster(n)) continue;
      const from = Math.max(text.lastIndexOf('.', m.at), text.lastIndexOf('!', m.at), text.lastIndexOf('?', m.at), text.lastIndexOf('\n', m.at)) + 1;
      const rest = text.slice(m.end), stop = rest.search(/[.!?\n]/), tail = stop < 0 ? rest : rest.slice(0, stop), sent = text.slice(from, m.at) + m.w + tail;
      const ko = /[가-힣]/.test(m.w), asked = orderVerb(text, m);
      if (ko) {
        if (!ni.one(m.w) || !(NAME_END.test(rest) || asked)) continue;
        if (mw.has(m.w) && FIGHTS.test(sent)) continue;
        if (EVERYDAY.has(m.w) && !(AMOUNT.test(rest) || HANDLES.test(tail))) continue;
      }
      const o = { k: m.k, w: m.w, around: `${text.slice(from, m.at)} ${tail}`, fresh, cmd: text.startsWith('/ai '), place: AS_PLACE.test(rest), denied: DENIED.test(tail) || (!asked && AFTER.test(rest) && stop >= 0 && rest[stop] === '?') };
      const had = out.get(m.k);
      // said twice: the fresh saying counts, and among equals the one that is not a ban
      if (!had || (o.fresh && !had.fresh) || (o.fresh === had.fresh && had.denied && !o.denied)) out.set(m.k, o);
    }
  }
  return [...out.values()];
}

// The mod's own wording in a report — only the fields the mod writes from what it observed or the game returned
// (read in Assets/AIPlayerSpike/Scripts, 2026-11-11): what it can do now (can_do: open names, recipes and their
// materials, stations), the maintenance text (AIMaintenance.Report: "…실제 비용 ScrapPart 1(main 0)"), the gear and smelt
// alerts, the gear line, craft_needed (checked against a known recipe), and the state of cooking, farming, food and
// storable things. A thing named there by its ObjectID spelling is a thing the game told this character about.
// Left out on purpose, because they carry words the model or the host chose (a goal's item is only parsed, never
// checked against what the character knows — AIGoals.TryItem; reasons are quoted whole):
//   events (goal texts, plan steps, the model's why/say in "미룸(…)", dropped extra goals, avoid reasons),
//   why_ended, execution_observation, goal_observation (they quote the goal text), life_observation / goal_now.life
//   (the goal's mode/second/where), plan.stopped.why and plan.paused (raw step texts, "hold: <why>"), the goal texts,
//   expedition_observation (the host's request and the model's why), last_decision, plan steps, extra, and the chat.
// Only ObjectID spellings are read here: the mod names things that way, and its fixed guidance sentences ("시설 근처
// 상자", "요리 솥 입력 칸", "물뿌리개는 …") are Korean prose that would open the same things in every call.
const modTexts = (r) => [r.can_do, r.maintenance_observation, r.gear_alert, r.smelt_alert, r.me?.gear, r.craft_needed, r.cook, r.farm, r.food, r.food_sources, r.bag_storable];

// What this report adds to the character's view (one rule for the fact lines and for recall's game queries):
//   seen: what it holds (bag, hand, worn) and has in sight or memory (stations, chests and their contents, the grave,
//         the stations whose recipes can_do.craft lists) — opened as known.json's seen/held are (a station with its list)
//   named: what the mod's wording names and what the host said — the object itself only (kg.widenView named)
export function reportKeys(game, r) {
  const craft = r.can_do?.craft && typeof r.can_do.craft === 'object' && !Array.isArray(r.can_do.craft) ? Object.keys(r.can_do.craft) : [];
  const seen = [...idsIn(game, J([r.me?.bag, r.me?.hand, r.inventory_actions])), ...idsIn(game, J([r.places, r.smelt_stations, r.chests, r.can_do?.stations_in_view, r.can_do?.smelt, r.lost_on_down, craft]))];
  // (a monster is never opened by its name: what the character saw of it is in known.json)
  const notMonster = (k) => game.nodes[k]?.type !== 'Creature' && !(game.nodes[k]?.role || []).includes('creature');
  const named = [...idsIn(game, modTexts(r).filter(filled).map(J).join('\n')).filter(notMonster), ...hostMentions(game, r).map((m) => m.k)];
  return { seen, named };
}
// The character's view for this call: known.json's view plus what this report shows (reportKeys). plan.mjs gives the
// same view to recall (memgraph ctx.view) and to the fact lines; applying it twice changes nothing.
export function viewForCall(game, view, r) {
  const { seen, named } = reportKeys(game, r);
  return kg.widenView(game, view || kg.openView(game, EMPTY_KNOWN), seen, named);
}

// ---------------------------------------------------------------- this report's state
// 기지 자원 원칙 ② (basestock.on, 2026-11-15, 기지자원동기화 live-k5/principle-gap.md 2-3 1): the base stock table's chest rows of
// team.base (Core/AIShareBoard.BaseBody with Table; the head is Core/AIBaseStock.Head):
//   "공용 상자 3개(12초 전 읽음): chest:InventoryChest@-80,37 빈 칸 14/18 CopperBar 3·Wood 40 · chest:CopperChest@-92,32 빈 칸 27/27 비어 있음"
//   over the budget (FitTeam): "공용 상자 18개(3초 전 읽음): 든 것 합 CopperBar 6·Wood 44 · chest:InventoryChest@-80,37 빈 칸 14/18 · …"
//   an outpost's row has "[전초기지 tile:x,y] " ahead; a chest not read yet is "chest:…@x,y 못 봄".
// The mod leaves the chests of these rows out of chests (AIBase.ReportFields: shown), so they are counted from here. Only a
// row whose head carries the table's "(…)" is read: with the switch off the row is "공용 상자 3개: …" and nothing changes.
// -> [{at: "x,y", base, unseen, items}] per chest, and {sum: true, base, items} for a row's "든 것 합"
const TABLE_ROW = /^(?:\[([^\]]+)\] )?공용 상자 \d+개\([^)]*\): (.*)$/;
const tableItems = (t) => { const o = {}; for (const x of t.split('·')) { const m = x.match(/^([A-Za-z0-9_]+) (\d+)$/); if (m) o[m[1]] = (o[m[1]] || 0) + +m[2]; } return o; };
export function tableChests(r) {
  const out = [];
  for (const line of Array.isArray(r.team?.base) ? r.team.base : []) {
    const row = String(line).match(TABLE_ROW);
    if (!row) continue;
    const base = row[1] || '';
    for (const part of row[2].split(' · ')) {
      const sum = part.match(/^든 것 합 (.*)$/);
      if (sum) { out.push({ sum: true, base, items: tableItems(sum[1]) }); continue; }
      // 상자분류정리 K6 (chestsort.on only): a role chest's part has its role tag ahead ("[광물] chest:…"); without it as before
      const c = part.match(/^(?:\[[^\]]+\] )?chest:[A-Za-z0-9_]+@(-?\d+),(-?\d+) (.*)$/);
      if (c) out.push({ at: `${c[1]},${c[2]}`, base, unseen: c[3] === '못 봄', items: tableItems(c[3].replace(/^빈 칸 \d+\/\d+ ?/, '')) });
    }
  }
  return out;
}

export function stateOf(r, game) {
  const ni = nameIndex(game);
  const bag = { ...(r.me?.bag && typeof r.me.bag === 'object' ? r.me.bag : {}) };
  // the hand and what is worn, nothing else of inventory_actions: its chest_ids name chest kinds ("InventoryChest, 안
  // 열어 봄") that are placed in the world, not held
  const worn = J([r.me?.hand, r.inventory_actions?.equipment]), wornOnly = new Set();
  for (const m of worn.match(/[A-Z][A-Za-z0-9]{2,}/g) || []) if (!(m in bag) && ni.en.has(m)) { bag[m] = 1; wornOnly.add(m); }   // worn or in the hand: it has it
  const chests = (Array.isArray(r.chests) ? r.chests : []).map(String);
  const world = J([r.places, r.smelt_stations, Object.keys(r.can_do?.smelt && typeof r.can_do.smelt === 'object' ? r.can_do.smelt : {})]);
  const inView = new Set(Array.isArray(r.can_do?.stations_in_view) ? r.can_do.stations_in_view : []);
  // the mod groups many chests by area and then sends no contents ("… 상자별 내용은 그 구역에 가서 봄")
  const isGroup = (l) => /^area:/.test(l) || /그 구역에 가서 봄/.test(l);
  const table = tableChests(r), tableN = table.filter((t) => !t.sum).length;
  const S = { bag, chests, hasChests: 'chests' in r, grouped: chests.some(isGroup), unseen: chests.filter((l) => !isGroup(l) && /못 봄|안 열어/.test(l)).length + table.filter((t) => t.unseen).length, cut: chests.some((l) => /외\s*$/.test(l)), placesShort: filled(r.places_more) };
  S.have = (nm) => +bag[nm] || 0;
  // goalcount-fix 3 (2026-11-12): what the automatic stations hold of a result, read from the report's smelt_stations lines
  // (Core/AISmeltRules.StateText: "입력 CopperOre 25개(CopperBar 12개분), 출력 CopperBar 1개(기지 공용), 예상 남은 약 40초").
  // pending: the input's share still to come out; out: already in the output slot (to be taken); secs: the longest
  // "예상 남은 약 T초" of a station with pending (0 when "예상상 다 됨"); stalled: a station with pending that is not counting
  // down (stopped, blocked, no timer, or out of view without a time).
  S.smelting = (nm) => {
    const res = { pending: 0, out: 0, secs: null, stalled: false };
    for (const line of Array.isArray(r.smelt_stations) ? r.smelt_stations : []) {
      const t = String(line);
      const pm = t.match(new RegExp('입력 [A-Za-z0-9_]+ \\d+개\\(' + nm + ' (\\d+)개분\\)'));
      const om = t.match(new RegExp('출력 ' + nm + ' (\\d+)개'));
      if (om) res.out += +om[1];
      if (!pm || +pm[1] <= 0) continue;
      res.pending += +pm[1];
      const tm = t.match(/예상 남은 약 (\d+)초/);
      if (tm) res.secs = Math.max(res.secs ?? 0, +tm[1]);
      else if (/예상상 다 됨/.test(t)) res.secs = Math.max(res.secs ?? 0, 0);
      else res.stalled = true;
    }
    return res;
  };
  S.wornOnly = (nm) => wornOnly.has(nm);   // not in the bag's counts: read from the hand or the worn gear
  const opened = chests.filter((l) => !isGroup(l)).length + tableN - S.unseen;
  // every known chest that holds it: {total, parts: [{i, n, at}]} (amounts as of when each chest was last opened); the
  // table's chests and sums of team.base after them ({i: null, n, at, table: true} / {i: null, n, sum: true, base, table: true})
  S.inChests = (nm) => {
    const parts = [], re = new RegExp(`(?:^|[ ,])${esc(nm)} (\\d+)`);
    chests.forEach((line, i) => { if (isGroup(line)) return; const c = line.indexOf('든 것'), m = (c < 0 ? line : line.slice(c)).match(re); if (m && +m[1] > 0) parts.push({ i, n: +m[1], at: (line.match(/\((-?\d+,-?\d+)\)/) || [])[1] || '?' }); });
    for (const t of table) if (t.items[nm] > 0) parts.push({ i: null, n: t.items[nm], at: t.at, sum: !!t.sum, base: t.base, table: true });
    return { total: parts.reduce((a, p) => a + p.n, 0), parts };
  };
  S.stations = (nm) => [...new Set(world.match(new RegExp(`(?:station|pot):${esc(nm)}@-?\\d+,-?\\d+`, 'g')) || [])].concat(inView.has(nm) && !world.includes(`:${nm}@`) ? ['화면에 보임'] : []);
  // why the chests do not cover it: 없음 / 아직 모름 / 이번 입력에 없음 / 조회하지 않음
  // (the table's chests count as known chests; with none of them the words are as before)
  const notIn = tableN ? '열어 본 상자·기지 상자 표에는 없음' : '열어 본 상자에는 없음';
  S.chestNote = () => (!S.hasChests && !tableN ? '상자 칸이 이번 보고에 없음(조회하지 않음)' : !chests.length && !tableN ? '아는 상자 없음'
    : S.grouped ? '상자 내용이 이번 입력에 없음(구역으로 묶여 옴 — 그 구역에 가서 봄)'
      : S.cut ? '열어 본 상자 목록에 없음 — 내용이 "외"로 잘린 상자가 있어 확실하지 않음(이번 입력에서 생략됨)'
        : S.unseen ? (opened > 0 ? `${notIn} — 안을 못 본 상자 ${S.unseen}개는 아직 모름` : `아는 상자 ${S.unseen}개는 모두 안을 아직 못 봄(아직 모름)`) : notIn);
  S.chestCaveat = () => (S.grouped ? ' · 구역으로 묶인 상자의 내용은 이번 입력에 없음' : S.cut ? ' · 내용이 "외"로 잘린 상자가 있음(이번 입력에서 생략됨)' : S.unseen ? ` · 안을 못 본 상자 ${S.unseen}개는 아직 모름` : '');
  return S;
}
// a part of the base stock table: its chest by its tile as a chest line's, a row's sum as "기지 상자 합"; the amounts are the
// table's (a chest line's are as of when it was opened)
const spot = (p) => (p.sum ? `기지 상자 합${p.base ? `(${p.base})` : ''}` : `(${p.at})`);
const asOf = (c) => (!c.parts.some((p) => p.table) ? '(열어 본 때 기준)' : c.parts.every((p) => p.table) ? '(기지 상자 표)' : '(열어 본 때·기지 상자 표 기준)');
const chestText = (c) => (c.parts.length === 1 ? `${c.parts[0].sum ? '' : '상자 '}${spot(c.parts[0])}에 ${c.total}${asOf(c)}`
  : `상자 ${c.parts.slice(0, SHOW_CHESTS).map((p) => `${spot(p)}에 ${p.n}`).join(', ')}${c.parts.length > SHOW_CHESTS ? ` 외 ${c.parts.length - SHOW_CHESTS}곳` : ''} — 합 ${c.total}${asOf(c)}`);

// The downs around the latest one (recent_downs lines: "<date> <time> (x,y) …", oldest first): in the whole record
// and in the DOWN_RECENT_H hours before the latest.
export function downsNear(r, radius = DOWN_RADIUS) {
  const lines = Array.isArray(r.recent_downs) ? r.recent_downs.map(String) : [];
  const pts = lines.map((l, i) => { const m = l.match(/^(\S+ \S+) \((-?[\d.]+),(-?[\d.]+)\)/); return m ? { i, t: m[1], ms: Date.parse(m[1].replace(' ', 'T')), x: +m[2], y: +m[3] } : null; }).filter(Boolean);
  if (!pts.length) return { n: 0, recent: 0, total: lines.length, idx: [], tied: false };
  const last = pts[pts.length - 1], near = pts.filter((p) => Math.hypot(p.x - last.x, p.y - last.y) <= radius);
  const recent = near.filter((p) => Number.isFinite(p.ms) && Number.isFinite(last.ms) && last.ms - p.ms <= DOWN_RECENT_H * 3600000);
  // tied: the latest down belongs to now — the character just got up, or went down in the fight that just ended, or
  // stands within the radius of that place. A fight elsewhere with no down of its own is not about those downs.
  const fights = Array.isArray(r.recent_fights) ? r.recent_fights : [], lf = String(fights[fights.length - 1] || '').match(/나 쓰러짐 (\d+)번/);
  const me = String(r.me?.tile || '').match(/^\s*(-?[\d.]+)\s*,\s*(-?[\d.]+)\s*$/);
  const tied = r.trigger === 'back_up' || !!(lf && +lf[1] > 0) || !!(me && Math.hypot(+me[1] - last.x, +me[2] - last.y) <= radius);
  return { n: near.length, recent: recent.length, total: lines.length, at: `${Math.round(last.x)},${Math.round(last.y)}`, radius, first: near[0].t, last: last.t, tied, idx: (recent.length >= 2 ? recent : near).map((p) => p.i) };
}

// State predicates the bridge table names (select-bridge.json situations.when.state).
export const STATES = {
  lost_items: (r) => filled(r.lost_on_down),
  low_hp: (r) => { const [hp, mx] = String(r.me?.hp || '1/1').split('/').map(Number); return hp / mx < 0.6; },
  tools_scarce: (r) => { const g = String(r.me?.gear || ''), m = g.match(/곡괭이 \d+자루 중 쓸 수 있는 것 (\d+)자루/); return (m && +m[1] <= 1) || /쓸 수 있는 곡괭이 없음/.test(g); },
  gear_alert: (r) => filled(r.gear_alert),
  smelt_alert: (r) => filled(r.smelt_alert),
  // 제련 겹침 (design 5-1 #22, N6): by the fields, not the trigger — a smelt_overlap merged into another trigger still carries them
  smelt_overlap: (r) => filled(r.smelt_overlap),
  smelt_deferred: (r) => filled(r.smelt_deferred),
  downs_repeat: (r) => ['back_up', 'fight_end'].includes(r.trigger) && downsNear(r).recent >= 2,
};

// The goal kinds (-> brief sections) of this report: what the goal, the plan, the last decision, the reject reason and
// the last answers name, and the situations of the bridge table. No game graph needed.
export function situationsOf(r, table, lastKinds = []) {
  const goals = new Map(), situations = [];
  const goal = (g, why) => { if (table.goals[g] && !goals.has(g)) goals.set(g, why); };
  const said = J([r.goal?.text, r.goal_now?.text, r.last_ended?.text, r.plan, r.last_decision?.what, r.last_answer_rejected, r.experience?.running]);
  for (const [re, g] of table.templateRe) if (re.test(said)) goal(g, '목표·계획·지난 답의 문구');
  for (const g of lastKinds) goal(g, '지난 답의 goal.do');
  for (const [id, s] of Object.entries(table.situations)) {
    const on = s.when?.trigger ? s.when.trigger.includes(r.trigger) : s.when?.state ? !!STATES[s.when.state]?.(r) : false;
    if (!on) continue;
    situations.push(id);
    for (const g of s.to || []) goal(g, `상황: ${s.ko}`);
  }
  return { goals, situations };
}

// ---------------------------------------------------------------- what is wanted, and how many
const UNIT = '(?:개|자루|벌|장)';
// after a name in an order: an optional amount, a particle, a few adverbs, then the verb of obtaining — nothing else
const AFTER = new RegExp(`^(?:\\([A-Za-z0-9]+\\))?\\s*(?:(\\d+)\\s*${UNIT})?\\s*(?:을|를|도|만|이나|씩)?\\s*((?:(?:좀|더|새로|다시|얼른|빨리|먼저)\\s*)*)(만들|제작|제련|가공|캐(?=[\\s서줘와고러]|$)|모아|모으|구해|가져)`);
const VERB_KIND = { 만들: 'make', 제작: 'make', 제련: 'process', 가공: 'process', 캐: 'gather', 모아: 'gather', 모으: 'gather', 구해: 'gather', 가져: 'gather' };
// What may follow the verb stem for the sentence to ask this character to do it now. Everything else gives nothing:
// a ban ("만들지 마"), the past or a question ("만들었어?", "만들 수 있어?"), a condition or a permission ("만들면",
// "가져가도 돼"), a verb that only describes another noun ("상자 만들 나무") — except "… 제련할 재료", which is about
// the thing itself — and a sentence whose doer is someone else ("내가 … 만들 테니").
const HA = /^\s*(?:좀\s*)?(?:해(?!도)|하고|하자|하기|부탁|할\s*재료|$|,)/;
const FORM = { 만들: /^(?:어(?!도)|자|고|기|래|라)|^\s+재료/, 제작: HA, 제련: HA, 가공: HA, 캐: /^/, 모아: /^(?!도)/, 모으: /^(?:고|자|기|러)/, 구해: /^(?!도|야)/, 가져: /^(?:와|오|다)/ };
const NOT_ASKED = /지\s*(?:마|말|않|못)|안\s*해도|필요\s*없|그만|^(?:하)?고\s*있/, REQUEST = /^\s*(?:어|해|와|다|오)?\s*(?:서\s*)?(?:줄|주|줘)/, OTHER_DOER = /(?:^|\s)(?:내가|제가|나는|난|저는|우리가)(?=\s)/;
// The verb of obtaining that an order says of the name m: {n, vk, more ("N개 더": N more, whatever is held)} or null.
export function orderVerb(text, m) {
  const a = text.slice(m.end).match(AFTER);
  if (!a) return null;
  const from = Math.max(text.lastIndexOf('.', m.at), text.lastIndexOf('!', m.at), text.lastIndexOf('?', m.at), text.lastIndexOf('\n', m.at)) + 1;
  const rest = text.slice(m.end + a[0].length), end = rest.search(/[.!?\n]/), tail = end < 0 ? rest : rest.slice(0, end);
  if (!FORM[a[3]].test(tail) || NOT_ASKED.test(tail) || OTHER_DOER.test(text.slice(from, m.at))) return null;
  if (end >= 0 && rest[end] === '?' && !REQUEST.test(tail)) return null;
  return { n: a[1] ? +a[1] : null, vk: VERB_KIND[a[3]], more: /더/.test(a[2]) };
}
const amountAfter = (text, m) => { const x = text.slice(m.end, m.end + 24).match(new RegExp(`^(?:\\([A-Za-z0-9]+\\))?\\s*(\\d+)\\s*${UNIT}`)); return x ? +x[1] : null; };
// -> [{k, n (null: no amount read), kind ('make' | 'gather'), from}], and the orders
export function wants(r, game, view) {
  const ni = nameIndex(game), out = new Map();
  let closed = 0;
  const put = (k, o) => { if (!k || out.has(k)) return; if (view && !view.open.has(k)) { closed++; return; } out.set(k, { k, ...o }); };
  const isProcess = (k) => kg.recipeOf(game, k, view).at.some((a) => a.kind === 'process');
  // the running goal (the mod's own words: "craft:CopperMiningPick×1(호스트) 0초째", "X(X) 1개 만들기")
  const run = String(r.experience?.running || '').match(/^(craft|smelt|gather):([A-Za-z0-9]+)(?:×(\d+))?/);
  const gt = String(r.goal_now?.text || ''), txt = gt.match(/\(([A-Za-z0-9]+)\) (\d+)개 (만들기|모으기)/);
  const g = run ? { kind: run[1], item: run[2], n: run[3] ? +run[3] : null } : txt ? { kind: txt[3] === '만들기' ? 'craft' : 'gather', item: txt[1], n: +txt[2] } : null;
  if (g && !(g.kind === 'smelt' && /꺼내기/.test(gt) && !/넣기/.test(gt))) {
    const left = r.step && typeof r.step.left === 'number' ? r.step.left : g.n ?? (r.goal_now?.count > 0 ? r.goal_now.count : null);
    if (left !== 0) put(ni.en.get(g.item), { n: left, kind: g.kind === 'gather' ? 'gather' : 'make', from: '지금 목표', goal: true });
  }
  // the plan's steps still to do ("smelt CopperBar 5 station:Furnace@39,-13 mode=put")
  const steps = [...(Array.isArray(r.plan?.next) ? r.plan.next : []).map((s) => [s, '계획 단계']), ...(Array.isArray(r.plan?.stopped?.left) ? r.plan.stopped.left : []).map((s) => [s, '멈춘 계획의 남은 단계'])];
  // 목표 수 규칙 (2026-11-12, 검수 1 반영 확인 N1): a gather / craft step counts by its count_is — left out it is total, so
  // only what the bag lacks is still to be made or gathered (the mod's AIGoalCount.NeedToAdd, 1단계: the bag); a step whose
  // text says count_is=more needs its whole count. A total step the bag already covers needs nothing.
  const bagNow = r.me?.bag && typeof r.me.bag === 'object' ? r.me.bag : {};
  for (const [s, from] of steps) {
    const m = typeof s === 'string' && s.match(/^(craft|smelt|gather) ([A-Za-z0-9]+)(?: (\d+))?/);
    if (!m || /mode=take/.test(s)) continue;
    let n = m[3] ? +m[3] : null;
    if (m[1] !== 'smelt' && n != null && !/ count_is=more\b/.test(s)) { n = Math.max(0, n - (+bagNow[m[2]] || 0)); if (n === 0) continue; }
    put(ni.en.get(m[2]), { n, kind: m[1] === 'gather' ? 'gather' : 'make', from, goal: true });
  }
  // open host orders: the object of a verb of obtaining
  const orders = [r.host_order, ...(Array.isArray(r.host_orders_open) ? r.host_orders_open : [])].filter((o) => o?.text);
  for (const o of orders) {
    if (!OPEN_STATES.has(o.state)) continue;
    const text = String(o.text), from = `지시 ${o.id}`;
    const cmd = text.match(/^\/ai goal .*?\(([A-Za-z0-9]+)\) (\d+)개 (만들기|모으기)/);
    if (cmd) { put(ni.en.get(cmd[1]), { n: +cmd[2], kind: cmd[3] === '만들기' ? 'make' : 'gather', from, order: o }); continue; }
    if (text.startsWith('/ai ')) continue;
    for (const m of findMentions(game, text)) {
      const v = orderVerb(text, m);
      if (!v) continue;
      if (v.vk === 'process' && !isProcess(m.k)) continue;   // "광석을 … 제련": the material, not what is wanted
      put(m.k, { n: v.n, kind: v.vk === 'gather' ? 'gather' : 'make', from, more: v.more, order: o });
    }
  }
  return { list: [...out.values()], orders, closed };
}

// ---------------------------------------------------------------- open host orders <-> goal records
// A record line starts with how long ago it ended ("방금", "9분 전", "1.2시간 전"): minutes, or null when unreadable.
const agoMin = (line) => { const t = String(line); if (t.startsWith('방금')) return 0; const m = t.match(/^(\d+(?:\.\d+)?)(초|분|시간) 전/); return m ? +m[1] * (m[2] === '초' ? 1 / 60 : m[2] === '분' ? 1 : 60) : null; };
// The record kinds that carry out what an order says of a name: making -> craft, or smelt for what an automatic
// station makes; gathering -> gather.
const actsOf = (game, view, k, vk) => (vk === 'gather' ? ['gather'] : vk === 'process' || kg.recipeOf(game, k, view).at.some((a) => a.kind === 'process') ? ['smelt'] : ['craft']);
// The report's record lines carry no order id: these links are by item and by the written time, and they only keep
// record lines in a cut list (a wide net on purpose). numHit: the amount the order gives right after that name is the
// record's. What a fact line states about an order and its goals is read from the memory graph instead (orderInGraph).
export function linkOrderRecords(r, game, orders) {
  const rec = Array.isArray(r.experience?.recent) ? r.experience.recent : [], ni = nameIndex(game), out = [];
  for (const o of orders) {
    const text = String(o.text), ent = findMentions(game, text).map((m) => ({ k: m.k, n: amountAfter(text, m) }));
    if (!ent.length) continue;
    const since = typeof o.ago_s === 'number' ? o.ago_s / 60 + 1.5 : Infinity;   // "9분 전" is rounded
    rec.forEach((line, i) => {
      const m = String(line).match(/(\w+):([A-Za-z0-9]+)(?:×(\d+))?/);
      const k = m && ni.en.get(m[2]);
      if (!k) return;
      const ago = agoMin(line);
      if (ago != null && ago > since) return;   // ended before the order was given
      const es = ent.filter((x) => x.k === k);
      if (!es.length) return;
      out.push({ order: o.id, open: OPEN_STATES.has(o.state), i, key: m[0], numHit: !!(m[3] && es.some((e) => e.n === +m[3])), done: /완료/.test(line) });
    });
  }
  return out;
}

// ---------------------------------------------------------------- a host order in the memory graph
// What a host order led to is not guessed from the report's text (item names and "N분 전"): it is read from the
// character's memory graph (memgraph.mjs MemIndex over the mod's events.jsonl), where the mod wrote it:
//   order event {text, was -> now, report}  ->  the answer that made it 따름 (sess#report)
//   -> the goal runs that answer set (goal_end source_raw "llm:<member>#<report>"), each with its result.
// The link itself is memgraph's (orderLinker: the rule of the about-player query "부탁받은 일").
// Which order events are this report's order: the events carry no order id (AIExperience.Order writes text, was, now,
// report), so they are matched by
//   - the same words (the mod writes the text whole),
//   - the time: an order's first event is the answer that changes it, never before the order was given. Given =
//     nowSec - ago_s (the bridge's clock when the report came in; the event's t is the same machine's clock), with
//     GIVEN_SLACK seconds for rounding. So the events of an earlier order with the same words are not taken;
//   - the shape: the first event leaves 받음 (a /ai goal order starts as 따름) and the last one's state is the state the
//     report gives — else the file is behind the report or these are another order's (an order that took over 따름 from
//     the same words said before has no such first event: unknown).
// null = the graph cannot say (no memory, no time, no events yet, a mismatch): the caller then states nothing about
// the order's goals and gives the recipe line as it would without a graph.
// The mod posts every event when it happens, before the report that follows is built (AIExpCore.Event; a goal's end is
// posted in AIGoals.ClearGoal before AIPlanner.OnGoalEnded asks for the report). Since 2026-11-13 (기록쓰기분리) the
// file is written by the mod's record writer thread (Core/AIRecordWriter.cs, one FIFO), and AIPlanner.Report holds the
// built report unsent until that writer has written everything posted before it (AIRecordGate; after 5 s it goes
// anyway with a RECWRITE line in Player.log). The bridge reads the file again for every call (memgraph context ->
// refresh), so the goal that just ended is in the graph: nothing of the report's goal / why_ended / last_decision is
// used to fill in.
export const GIVEN_SLACK = 3;
const linkers = new WeakMap();
function linkerOf(store) {
  const rows = store.rows(), cached = linkers.get(rows);
  if (cached?.count === rows.length) return cached.linker;
  const linker = orderLinker(store);
  linkers.set(rows, { count: rows.length, linker });
  return linker;
}
export function orderInGraph(o, ctx, nowSec) {
  const mem = withMemoryStore(ctx);
  if (!mem?.store || !o?.text || typeof o.ago_s !== 'number' || !Number.isFinite(nowSec)) return null;
  const store = mem.store, text = String(o.text), given = nowSec - o.ago_s, cmd = /^\/ai goal\b/.test(text);
  const all = store.rows({ kinds: ['order'], utcFrom: given - GIVEN_SLACK }).filter((e) => e.text === text);
  if (!all.length) return null;
  const sess = all[all.length - 1].sess, same = all.filter((e) => e.sess === sess);
  // one order's events are a chain: each one leaves the state the one before it made. Read from the last event back,
  // the chain ends where that does not hold — there another order of the same words begins (review4 F3: a /ai goal
  // set again seconds after the same one ended; the earlier one's closing event is not this order's)
  let from = same.length - 1;
  while (from > 0 && same[from - 1].now === same[from].was) from--;
  const E = same.slice(from);
  if (E[0].was !== (cmd ? '따름' : '받음') || E[E.length - 1].now !== o.state) return null;
  const L = linkerOf(store), of = L.of({ text, orders: E, cmd });
  // a goal of this order started after the order was given (a run whose start is not written is kept)
  const rs = of.rs.filter((u) => !u.t0 || u.t0 >= given - GIVEN_SLACK);
  // a plan of which no step was taken is in the record too (AIPlanner.cs: result accepted, decision set-refused): it
  // set no goal
  const plans = of.plans.filter((p) => p.decision !== 'set-refused');
  return { sess, events: E, reports: [...of.took].map((k) => +k.split('#')[1]), plans, rs, runs: L.runs };
}
// The runs by which the goals the order's answers set made the item for the whole amount asked (the newest that reach
// it), or null:
// - craft: completed craft runs of the item; their counted amount ("완료 a/b": a) reaches need;
// - what an automatic station makes: every smelt step of the item in the plans (put and take) has a completed run, one
//   of them is a take, and the take steps' amounts reach need (a put alone is not the thing in the bag).
// Anything else (no run, a run that ended another way, a hand-over only) is not "made".
export function madeInGraph(G, nm, acts, need) {
  const done = G.rs.filter((u) => u.outcome === 'completed' && acts.some((a) => u.key === `${a}:${nm}`));
  if (!done.length) return null;
  if (acts.includes('smelt')) {
    const steps = G.plans.flatMap((p) => String(p.goal).split(' → ')).filter((s) => new RegExp(`^smelt ${esc(nm)}(?: |$)`).test(s));
    const takes = steps.filter((s) => /mode=take/.test(s)).map((s) => +(s.match(/^smelt \S+ (\d+)(?: |$)/) || [])[1] || 0);
    return takes.length > 0 && done.length >= steps.length && takes.reduce((a, n) => a + n, 0) >= need ? done.slice(-Math.max(1, steps.length)) : null;
  }
  // the newest completed runs that reach the amount (the line names these, not every run of a long history)
  const amt = (u) => (u.got >= 0 ? u.got : u.count || 0), pick = [];
  let sum = 0;
  for (const u of [...done].reverse()) { if (sum >= need) break; if (amt(u) > 0) { pick.unshift(u); sum += amt(u); } }
  return sum >= need ? pick : null;
}
// Whether the report shows the item was lost at a down after it was made (lost_on_down: items that left the bag, ago_s
// on the mod's real-time clock; a run's end t1 and nowSec are wall-clock seconds). A loss whose time cannot be set
// against the making counts as after it: the recipe line is then given (the unsure side).
export function lostAfterMade(r, nm, made, nowSec) {
  const madeAgo = Math.min(...made.map((u) => (u.t1 ? nowSec - u.t1 : Infinity)));   // the latest of the makes
  return (Array.isArray(r.lost_on_down) ? r.lost_on_down : []).some((d) => d && typeof d === 'object' && d.items && +d.items[nm] > 0 && !(typeof d.ago_s === 'number' && Number.isFinite(madeAgo) && d.ago_s > madeAgo + GIVEN_SLACK));
}
// The words of a fact line for what the graph holds of an order: the answer(s), their plan, then goals with their
// results, in the form the memory queries use (memgraph runLine; "N분 전" is play time, as in experience.recent — while memTime
// is on the real time, as the memory results).
// must: the runs a statement of the line rests on (the makes, when the recipe is left out) — always written, first.
// The other runs of the order follow, the newest first, SHOW_RECORDS in all at most (never fewer than must).
// later: goals of the same item that ended after the order's, set by other answers — stated apart, not as this order's.
// One line is at most WORDS_CAP characters (about the length of a recipe line with two materials; the live r14 line is
// 470): past it the other runs go first, then the later ones, then the earlier of two plans, then the plan's text is
// cut. Whatever is left out is marked "이번 입력에서 생략됨"; must is never left out.
export const WORDS_CAP = 600, SHOW_PLANS = 2;
function graphWords(mem, G, nm, must = []) {
  const run = (u) => `${atTime(mem, u.t1, u.play1)} ${runLine(mem, u, true)}`;   // 기억고침묶음 1: memTime on — the end's real time once (off: the play time, as before)
  const others = G.rs.filter((u) => !must.includes(u)).sort((a, b) => b.play1 - a.play1);
  const lastEnd = G.rs.length ? G.rs[G.rs.length - 1].play1 : Infinity;
  const later = nm ? G.runs.filter((u) => u.sess === G.sess && u.item === nm && u.play1 > lastEnd && !G.rs.includes(u)).sort((a, b) => b.play1 - a.play1) : [];
  const goals = [...new Set(G.plans.map((p) => String(p.goal)))];   // the same plan given again is written once
  const by = G.reports.length ? `이 지시를 따름으로 바꾼 답(보고 #${G.reports.join(', #')})이 세운 목표` : '이 지시로 건 목표';
  const build = (nOther, nLater, nPlan, planCut) => {
    const shown = goals.slice(-nPlan).map((g) => (planCut && g.length > planCut ? `${g.slice(0, planCut)}…(줄임)` : g));
    const plan = shown.length ? ` "${shown.join(' / ')}"${goals.length > nPlan ? `(앞의 계획 ${goals.length - nPlan}개는 이번 입력에서 생략됨)` : ''}` : '';
    const rs = [...must, ...others.slice(0, nOther)], left = others.length - nOther;
    const list = rs.length ? `${rs.map(run).join('; ')}${left > 0 ? ` 외 ${left}건(이번 입력에서 생략됨)` : ''}` : '끝난 목표 기록 없음';
    const lat = later.length ? ` · 그 뒤에 끝난 이 품목의 다른 목표 — ${nLater ? later.slice(0, nLater).map(run).join('; ') : ''}${later.length > nLater ? `${nLater ? ' 외 ' : ''}${later.length - nLater}건${nLater ? '' : ' 있음'}(이번 입력에서 생략됨)` : ''}` : '';
    return `기억 기록: ${by}${plan}의 결과 — ${list}${lat}`;
  };
  let nOther = Math.min(others.length, Math.max(0, SHOW_RECORDS - must.length)), nLater = Math.min(later.length, 2), nPlan = Math.min(goals.length, SHOW_PLANS), planCut = 0;
  let s = build(nOther, nLater, nPlan, planCut);
  while (s.length > WORDS_CAP) {
    if (nOther > 0) nOther--; else if (nLater > 0) nLater--; else if (nPlan > 1) nPlan--; else if (planCut !== 60 && goals.length) planCut = planCut === 0 ? 160 : 60; else break;
    s = build(nOther, nLater, nPlan, planCut);
  }
  return s;
}

// ---------------------------------------------------------------- the search
// view: the character's view (null = the developer's whole graph; the bridge never passes null). lastKinds: goal
// kinds of this member's last answers (select.mjs keeps them), so their usage sections come with the next report.
// conditions false: only the goal kinds and situations (the facts switch is off).
// mem: this character's memory context (memgraph context(): store, play, cond — null when the memory cannot be read);
// nowSec: the clock when the report came in (epoch seconds). With both, what a host order led to is read from the
// memory graph (orderInGraph); without, nothing is said about it.
export function retrieve(r, { game, view, table, lastKinds = [], conditions = true, mem = null, nowSec = null }) {
  const { goals, situations } = situationsOf(r, table, lastKinds);
  const R = { seeds: [], trees: [], holds: [], names: new Set(), goals, situations, closed: 0, stops: { met: 0, chest: 0, unknown: 0, depth: 0 }, facts: [], forced: new Map(), orderRecords: [], orderGraph: { asked: 0, found: 0 }, orderNotes: [] };
  if (!conditions) return R;
  const goal = (g, why) => { if (table.goals[g] && !R.goals.has(g)) R.goals.set(g, why); };
  const force = (id, idx) => { if (idx.length) R.forced.set(id, new Set([...(R.forced.get(id) || []), ...idx])); };
  const dn = situations.includes('downs_repeat') ? downsNear(r) : null;
  if (dn) {
    const { idx: indexes } = dn;
    force('recent_downs', indexes.slice(-CAP.recent_downs));
  }
  if (!game) { R.facts = factLines(null, R, null, dn); return R; }   // no game graph: the table and the report's own state only
  const S = stateOf(r, game);
  const W = wants(r, game, view); R.closed += W.closed;
  const chestIdx = new Set();
  // one material (or the wanted thing itself): need q, the bag, every chest; what is still lacking is opened
  const expand = (k, q, d, top = null) => {
    const nm = game.nodes[k].name, have = S.have(nm), c = S.inChests(nm);
    const node = { k, q, have, chest: c, d, top };
    R.names.add(nm);
    // a goal counts what is made from now on, so nothing held counts; an order and a material count what is held
    // the wanted thing of an order that is not covered: the recipe is for the whole amount asked (what is held is stated)
    // "N개 더" in an order: N more are to be made whatever is held, as with a goal
    const fresh = !!(top?.goal || top?.more);
    const held = fresh ? 0 : have + c.total, lack = top && held < q ? q : Math.max(0, q - held);
    node.lack = lack;
    if (!fresh && have >= q) { node.state = 'met'; R.stops.met++; return node; }
    if (!fresh && c.total > 0) { for (const p of c.parts) if (p.i != null) chestIdx.add(p.i); goal('take', `${label(game, k)}: 상자에 ${c.total}`); }
    if (lack === 0) { node.state = 'chest'; R.stops.chest++; return node; }
    if (d >= MAX_DEPTH) { node.state = 'depth'; R.stops.depth++; return node; }
    const rc = kg.recipeOf(game, k, view); R.closed += rc.closed;
    const at = rc.at.filter((a) => a.kind !== 'other');
    if (!at.length) { node.state = 'unknown'; R.stops.unknown++; return node; }
    const kind = at.some((a) => a.kind === 'process') ? 'process' : 'craft';
    goal(kind === 'process' ? 'smelt' : 'craft', `${label(game, k)}은(는) ${kind === 'process' ? '자동 가공 시설' : '제작대·손'}에서 나옴`);
    node.state = 'make';
    const times = Math.max(1, Math.ceil(lack / (at[0].out || 1)));
    node.make = { kind, all: [], any: at.map((a) => { const sn = game.nodes[a.k]?.name; if (a.kind !== 'hand' && sn) R.names.add(sn); return { k: a.k, hand: a.kind === 'hand', places: a.kind === 'hand' ? ['손'] : S.stations(sn), inBag: a.kind === 'hand' ? 0 : S.have(sn) }; }) };
    for (const m of rc.mats) node.make.all.push(expand(m.k, m.n * times, d + 1));
    return node;
  };
  const graphs = new Map(), told = new Set(), musts = new Map();   // order id -> what the memory graph holds of it (null: it cannot say)
  const graphOf = (o) => { if (!graphs.has(o.id)) { const G = orderInGraph(o, mem, nowSec); graphs.set(o.id, G); R.orderGraph.asked++; if (G) R.orderGraph.found++; } return graphs.get(o.id); };
  for (const w of W.list) {
    const n = game.nodes[w.k];
    if (w.order) graphOf(w.order);
    R.seeds.push({ k: w.k, name: n.name, n: w.n, kind: w.kind, from: w.from });
    R.names.add(n.name);
    if (w.kind === 'gather') { const c = S.inChests(n.name); if (c.total > 0) { for (const p of c.parts) if (p.i != null) chestIdx.add(p.i); R.holds.push({ ...w, have: S.have(n.name), chest: c }); } continue; }
    const tree = expand(w.k, w.n ?? 1, 0, { from: w.from, goal: !!w.goal, n: w.n, more: !!w.more });
    // the goals this order's answers set made the item, by the memory graph: the fact line says what the graph holds
    // and carries no recipe (the search above still ran, so the goal kinds and the kept list lines are as before)
    const G = w.order ? graphOf(w.order) : null;
    const made = tree.state === 'make' && G ? madeInGraph(G, n.name, actsOf(game, view, w.k, 'make'), w.n ?? 1) : null;
    // made, and the report does not show it lost at a down since: no recipe. Lost: the recipe line stays, and the line of
    // the order's goals below names the makes
    if (made && !lostAfterMade(r, n.name, made, nowSec)) { tree.carried = graphWords(mem, G, n.name, made); told.add(w.order.id); }
    else if (made) musts.set(w.order.id, [...(musts.get(w.order.id) || []), ...made]);
    R.trees.push(tree);
  }
  // an order with a wanted thing whose answers' goals have ended in the graph, and no line above says them: one line of them
  for (const [id, G] of graphs) if (G && !told.has(id) && G.rs.length) R.orderNotes.push(`지시 ${id} — ${graphWords(mem, G, null, musts.get(id) || [])}`);
  R.orderRecords = linkOrderRecords(r, game, W.orders);
  // list lines to keep when the list is cut
  const names = [...R.names];
  force('chests', [...chestIdx].slice(0, CAP.chests));
  force('exp.recent', [...R.orderRecords].sort((a, b) => (b.numHit - a.numHit) || (a.i - b.i)).slice(0, CAP['exp.recent']).map((x) => x.i));
  if (names.length) for (const id of Object.keys(CAP)) {
    if (id === 'recent_downs' || id === 'chests') continue;
    let hit = listItems(r, id).map((t, i) => ({ t, i })).filter((x) => names.some((nm) => x.t.includes(nm)));
    if (id === 'places') { const dist = (t) => { const m = t.match(/, (\d+)칸/); return m ? +m[1] : 1e9; }; const st = (t) => (/^(station|pot):/.test(t) ? 0 : 1); hit = hit.sort((a, b) => st(a.t) - st(b.t) || dist(a.t) - dist(b.t)); }   // the stations of the conditions first, then the nearest
    force(id, hit.slice(0, Math.max(0, CAP[id] - (R.forced.get(id)?.size || 0))).map((x) => x.i));
  }
  R.hostKnow = view ? hostKnowledge(r, game, view, S, R) : [];
  if (R.lack?.length) goal('maintain', '모드가 정비 재료가 모자란다고 보고함');   // the maintain section (repair, salvage) goes with those lines
  R.facts = factLines(game, R, S, dn);
  return R;
}

// ---------------------------------------------------------------- what the host named: short knowledge lines
// The host says "수리대는 주괴 5개" or "분해하면 고철이 나와": the things named (hostMentions: one object each, whole
// words, no monsters, everyday and monster words only when the sentence is about the thing) get a line of what the
// open game knowledge holds of them, whether or not the sentence asks to make anything — what the character has of it
// (the bag, or where a placed one is known; first, so a cut line keeps it), what it is (the game's description), how
// it is made (where and from what, with what the bag holds now), what is done there (a station: how many recipes and
// the first few; a facility without recipes: said so), and the hand-written rules about it.
// Facts only, never worded as something to do. When a line is given:
//   - once: for the words that are new in this call (host_said: the order the report carries, the newest host line).
//     An order that stays open is in every later report; its things are not said again unless that order asks to
//     obtain them (then the making line is there too). They stay open, so recall still answers about them.
//   - not for a /ai command (the mod's own goal wording, not a sentence about the thing).
//   - not for a sentence that forbids or refuses it, or only asks back ("수리대는 만들지 마", "수리대 필요 없어",
//     "만들었어?": hostMentions denied — the same judgement as for what an order wants, review 2).
//   - not for a thing with no rule that the character already has (in the bag; a placed facility it knows — for a
//     chest, any chest it knows), that a line above is about, or that the host named as a place or a means ("상자에
//     넣어", "포털로 와"): the report and that line show it.
// What a line leaves out: how it is made, when the character has one or the host named it as a place or a means
// (review 2026-11-10 c051: "상자에 든 … 용광로에 넣어" must not read as a reason to craft a chest); for a thing it has
// not seen itself, whether a recipe exists at all (one wording, as the making lines: "아직 모름").
// Caps (each a number of this file):
//   HOST_THINGS 2 — the things given a line per call. In the 103 recorded calls the host's words name 0 to 4 game
//     things, nearly all of them things the character has or a line above is about. Those with a rule come first,
//     then facilities, then the rest in the order said.
//   HOST_LINE 360 — one thing's line (a recipe fact line with two materials is about 300).
//   HOST_RULES 2 / HOST_RULE 420 — the rule lines per call, each rule once (the two repair rules are 300–390
//     characters). A cut rule says how to read it whole.
//   LACK_THINGS 2 / one salvage candidate line (below) — the lines of what the mod reports lacking, each HOST_LINE at most,
//     and the bag's salvage candidates once a call (none when the report carries the mod's own maintain_options).
// So at most 2×360 (host things) + 2×360 (lacking things) + 360 (salvage candidates) + 2×420 (rules) + the one line of
// rules left out (about 100) = about 2,740 characters a call (lackfix 2026-11-15, review L2: the 1,560 said before left out
// the lacking lines); 1,560 when nothing is lacking. Under 12% of the average report turn (23,400) at the worst.
export const HOST_THINGS = 2, HOST_LINE = 360, HOST_RULES = 2, HOST_RULE = 420;
const clip = (s, max, tail = '…') => (s.length > max ? `${s.slice(0, max - tail.length)}${tail}` : s);
// What the mod itself reports as lacking for the work at hand: "ScrapPart 1개 부족(main 0/1)" (AIMaintenance.Missing —
// main is the bag's count against the need) in the fields the mod writes from what it observed (modTexts).
// -> [{k, name, lack, have, need}], each thing once.
const LACK = /([A-Z][A-Za-z0-9]{2,}) (\d+)개 부족\(main (\d+)\/(\d+)\)/g;
export function modShortages(game, r) {
  const ni = nameIndex(game), out = new Map();
  for (const m of modTexts(r).filter(filled).map(J).join('\n').matchAll(LACK)) { const k = ni.en.get(m[1]); if (k && !out.has(k)) out.set(k, { k, name: m[1], lack: +m[2], have: +m[3], need: +m[4] }); }
  return [...out.values()];
}
// lackfix 2026-11-15 (review-kg 0dc98345 M1: the line kept going out for six calls after the goal had changed, said "가방 0"
// with 11 in the bag, and listed the slot being repaired as a salvage candidate). The mod writes the shortage into
// AIMaintenance.LastResult only while a maintenance goal runs (AIGoalFeatures: ExactCandidate under GoalKind.Maintenance;
// AIMaintenance.cs:465), and Report carries LastResult as it is — after the goal changes the text stays until the next
// maintenance judgement. So a shortage is taken as the one of now only when all three hold:
//   1. the goal of the shortage is a maintenance repair / upgrade (the only modes that read a cost: "장비 정비 repair 1회
//      · item=… · slot=…") — not a salvage / recover maintenance goal. It is the goal running now (goal_now), or, when no
//      goal runs (goal_now "없음"), the latest goal (goal, with or without now). lackfix N1 (반영 확인 2026-11-15, live
//      2026-11-11 r3·r4): the mod reports the shortage and the running goal is gone in the same report — goal_now 없음,
//      goal the same repair without now, the bag 0 — which is the shortage of now. Another goal running now, or a
//      latest goal of another kind, means the text is from before (the live 2026-11-12 gemini calls: wood, bow, follow);
//      no goal at all (goal null): nothing ties the text to now;
//   2. when both name an item, the goal's item= is the item the shortage text is about ("… 장비 CopperMiningPick(…): 실제
//      비용"): a new maintenance goal on another piece before the mod judged it again;
//   3. the report's bag now (me.bag: the main inventory only) holds fewer than the need. The mod's own count is the main
//      inventory and the worn pouches together (AIMaintenance.Main); the report carries no pouch contents, so main alone at
//      or above the need means the shortage is gone, and below it the mod's count stands (the pouches may hold some) —
//      the line then says both counts, each by what it counts.
// -> {goal: {mode, item, slot} | null, list: modShortages entries that hold now, each with bagNow}
const MAINT_GOAL = /^장비 정비 (repair|upgrade) 1회/;
export function maintainGoal(r) {
  const running = r.goal_now?.text && r.goal_now.text !== '없음';
  const t = String(running ? r.goal_now.text : r.goal?.text || '');   // nothing runs: the latest goal (now or the last ended)
  const m = t.match(MAINT_GOAL);
  return m ? { mode: m[1], item: (t.match(/ · item=([A-Za-z0-9]+)/) || [])[1] || '', slot: (t.match(/ · slot=(\d+)/) || [])[1] ?? '' } : null;
}
export function currentShortages(game, r) {
  const goal = maintainGoal(r), all = modShortages(game, r);
  if (!goal || !all.length) return { goal, list: [] };
  const about = (J(r.maintenance_observation).match(/장비 ([A-Z][A-Za-z0-9]{2,})\(.*?\): 실제 비용/) || [])[1];
  if (goal.item && about && goal.item !== about) return { goal, list: [] };
  const bag = r.me?.bag && typeof r.me.bag === 'object' ? r.me.bag : {};
  return { goal, list: all.map((x) => ({ ...x, bagNow: +bag[x.name] || 0 })).filter((x) => x.bagNow < x.need) };
}
// The bag's things that the salvage rule's conditions seem to cover (r:salvage-scrap: not stacking, with an item level,
// not legendary), from inventory_actions.bag_slots — broken ones first, then kinds held more than once, then the rest.
// Not the slot the running repair / upgrade goal is about. Facts for the reader; which of them the mod takes is the mod's.
const LEGENDARY = 4;   // Rarity.Legendary (the highest rarity value in the game data)
export function salvageable(game, r) {
  const ni = nameIndex(game), slots = Array.isArray(r.inventory_actions?.bag_slots) ? r.inventory_actions.bag_slots : [];
  const target = maintainGoal(r)?.slot ?? '';   // the slot of the running repair / upgrade goal (lackfix: maintainGoal)
  const list = slots.filter((s) => { const n = game.nodes[ni.en.get(s?.item)]; return n && n.stack === false && n.lv >= 0 && !(n.rarity >= LEGENDARY) && String(s.slot) !== target; });
  const count = (it) => list.filter((s) => s.item === it).length, broken = (s) => /^부서짐/.test(String(s.state || ''));
  return list.map((s, i) => ({ s, i })).sort((a, b) => broken(b.s) - broken(a.s) || (count(b.s.item) > 1) - (count(a.s.item) > 1) || a.i - b.i).map((x) => x.s);
}
export const LACK_THINGS = 2, SALVAGE_SHOW = 4;

// The bag's salvage candidates as one line of at most HOST_LINE characters. The fixed part — what the mod refuses and
// that a salvaged thing is gone for good — is always whole at the end (lackfix 2026-11-15, review L1: the line was cut at
// 360 and lost "분해한 물건은 사라짐(되돌릴 수 없음)"): candidates that do not fit are left out whole, and the count says
// how many are shown. -> '' when there are none.
export const SALVAGE_TAIL = ' · 모드가 분해를 거절하는 것: 착용 중인 장비, 손에 든 물건, 지금 주 도구로 쓰는 곡괭이·무기, 하나뿐인 쓸 수 있는 곡괭이·무기 · 분해한 물건은 사라짐(되돌릴 수 없음)';
export function salvageLine(can, max = HOST_LINE) {
  if (!can.length) return '';
  const st = (s) => { const t = String(s.state || ''), i = t.indexOf(')'); return i > 0 ? t.slice(0, i + 1) : t; };
  const head = (k) => `가방의 장비·도구 칸(쌓이지 않고 아이템 레벨이 있어 분해 규칙의 대상 조건에 맞아 보이는 것) ${can.length}개${can.length > k ? ` 중 ${k}개` : ''}: `;
  const items = can.slice(0, SALVAGE_SHOW).map((s) => `slot ${s.slot} ${s.item} ${st(s)}`);
  for (let k = items.length; k >= 1; k--) { const l = `${head(k)}${items.slice(0, k).join(', ')}${SALVAGE_TAIL}`; if (l.length <= max) return l; }
  return `${clip(`${head(1)}${items[0]}`, Math.max(1, max - SALVAGE_TAIL.length))}${SALVAGE_TAIL}`;   // one candidate alone too long: it is cut, the tail is not
}

// The knowledge lines after the making lines: of what the mod reports lacking now (currentShortages: under the running
// repair / upgrade goal and not yet in the bag — whatever the trigger and whoever asked for the work), then of what the
// host named.
//   - a lacking thing: how many the mod says are lacking with its own count (본 가방+파우치, at its judgement), the bag of
//     this report (본 가방), the known chests, the game's description, and the rules that say how it is obtained (topic
//     "얻는 법": r:salvage-scrap for scrap parts)
//   - when that thing is what a facility works with (scrap parts of the repair station), once a call: when the report
//     carries the mod's maintain_options (since 1e64d399: its salvage candidates, the slots the mod refuses already left
//     out, with the scrap each gives), a pointer to that list and no list of the bridge's own (review M2: two different
//     lists of what may be salvaged, which cannot be undone); without that field, the bag's things the salvage rule seems
//     to cover, SALVAGE_SHOW of them by slot and state, and what the mod refuses to take (salvageLine) — as facts; no
//     line says to salvage anything.
// LACK_THINGS lacking things a call; the lines and the rule lines keep the caps below.
export function hostKnowledge(r, game, view, S, R) {
  const L = [], rules = [];
  R.lack = [];
  const lacking = currentShortages(game, r).list.filter((x) => view.open.has(x.k)).slice(0, LACK_THINGS);
  const modList = Array.isArray(r.maintain_options) && r.maintain_options.some(filled);
  let salvageSaid = false;
  for (const x of lacking) {
    const n = game.nodes[x.k], c = S.inChests(n.name);
    const works = (game.in[x.k]?.uses_item || []).length > 0 || n.name === 'ScrapPart';   // what a facility works with
    R.lack.push(n.name);
    L.push(clip(`모드가 모자란다고 본 재료 ${label(game, x.k)} [${x.k}]: ${x.lack}개 부족(모드가 정비 판단 때 센 본 가방+파우치 ${x.have}/필요 ${x.need}) · 이번 보고의 본 가방에 ${x.bagNow}개 · ${c.total > 0 ? `${chestText(c)}${S.chestCaveat()}` : S.chestNote()}${works && modList ? ' · 분해해서 채우는 후보는 보고의 maintain_options ②(모드가 거절할 칸은 뺀 목록)' : ''}${n.desc ? ` · 게임 설명 "${clip(n.desc, 90)}"` : ''}`, HOST_LINE));
    for (const q of (game.in[x.k]?.rule_about || []).map((e) => e[1])) if (!game.nodes[q]?.facts && (game.nodes[q]?.topics || []).includes('얻는 법') && !rules.includes(q)) rules.push(q);
    if (works && !modList && !salvageSaid) {
      salvageSaid = true;
      const l = salvageLine(salvageable(game, r));
      if (l) L.push(l);
    }
  }
  const lineOf = new Set([...(R.trees || []), ...(R.holds || [])].map((t) => t.k));   // a line above is already about it (its recipe, or what is held)
  const ordered = new Set((R.seeds || []).filter((s) => /^지시 /.test(s.from || '')).map((s) => s.k));   // what an open order asks to obtain
  const rulesOf = (k) => (game.in[k]?.rule_about || []).map((e) => e[1]).filter((x) => !game.nodes[x]?.facts);   // the hand-written rules (open to everyone)
  const isFac = (k) => (game.in[k]?.crafted_at || []).length > 0 || kg.isFacility(game, k);
  // the things with a rule first, then facilities, then the rest; in each the order they were said
  const rank = (k) => (rulesOf(k).length ? 0 : isFac(k) ? 1 : 2);
  const said = hostMentions(game, r).filter((m) => !m.denied && !m.cmd && (m.fresh || ordered.has(m.k))).map((m, i) => ({ ...m, i })).sort((a, b) => rank(a.k) - rank(b.k) || a.i - b.i);
  // where it knows a placed one: a place line of that object (station:, pot:, chest: …), a chest line, the screen.
  // A chest is any chest: "상자" is said of every kind (구리 상자 …), and the report lists them all as chests.
  const world = J([r.places, r.smelt_stations]), isChest = (nm) => /Chest$/.test(nm);
  const placed = (nm) => [...new Set([...(world.match(new RegExp(`[a-z_]+:${isChest(nm) ? '[A-Za-z0-9]*Chest' : esc(nm)}@-?\\d+,-?\\d+`, 'g')) || []),
    // 상자분류정리 K6 검수 L3: a chest line with its role word ahead ("[광물] InventoryChest (2,-2) …", chestsort.on) read as without it
    ...S.chests.map((l) => l.replace(/^\[[^\]]+\] /, '')).filter((l) => (isChest(nm) ? /^[A-Za-z0-9]*Chest \(/.test(l) : l.startsWith(`${nm} (`))).map((l) => `chest:${l.split(' ')[0]}@${(l.match(/\((-?\d+,-?\d+)\)/) || [])[1] || '?'}`), ...S.stations(nm)])];
  let things = 0;
  for (const m of said) {
    const k = m.k, n = game.nodes[k];
    if (!view.open.has(k)) continue;
    const rs = rulesOf(k);
    if (lacking.some((x) => x.k === k)) { for (const x of rs) if (!rules.includes(x)) rules.push(x); continue; }   // said above, as the lacking thing
    const station =(game.in[k]?.crafted_at || []).length > 0, facility = station || kg.isFacility(game, k), have = S.have(n.name);
    const at = facility ? placed(n.name) : [];
    const got = have > 0 || at.length > 0;   // it has one (in the bag, or a placed one it knows)
    if ((got || m.place || lineOf.has(k)) && !rs.length) continue;
    if (things >= HOST_THINGS) break;
    things++;
    const p = [];
    if (facility) p.push(at.length ? `아는 곳 ${at.slice(0, 2).join(', ')}` : have > 0 ? `가방에 ${have}개(놓아야 쓸 수 있음)` : '아는 곳 없음(아직 모름)');
    // the host speaks of repairing at it: what the character holds now of the thing the facility works with (the
    // repair cost material; how many a repair takes is the mod's to say — it reads the real cost at the station)
    if (facility && /수리|고쳐|고치/.test(m.around || '')) for (const e of game.out[k]?.uses_item || []) {
      if (!view.open.has(e[2]) || lacking.some((x) => x.k === e[2])) continue;
      const mn = game.nodes[e[2]], c = S.inChests(mn.name);
      p.push(`수리 비용 재료 ${label(game, e[2])}: 가방에 지금 ${S.have(mn.name)}개${c.total > 0 ? `, ${chestText(c)}` : ''}`);
    }
    if (!facility) p.push(`가방에 지금 ${have}개`);
    if (n.desc) p.push(`게임 설명 "${clip(n.desc, 90)}"`);
    const rc = kg.recipeOf(game, k, view);
    if (got || m.place) { /* it has one, or it was named as a place or a means: how it is made is not said */ }
    else if ((R.trees || []).some((t) => t.k === k && (t.state === 'make' || t.carried))) p.push('만드는 법은 위의 만들기 줄');
    else if (rc.at.length) p.push(`만드는 곳(하나면 됨) ${rc.at.slice(0, 2).map((a) => (a.kind === 'hand' ? '손' : label(game, a.k))).join(' 또는 ')}${rc.at.length > 2 ? ` 등 ${rc.at.length}곳` : ''}, 재료(모두 필요) ${rc.mats.map((x) => `${label(game, x.k)} ×${x.n}(가방 ${S.have(game.nodes[x.k].name)})`).join(', ') || '없음'}`);
    // (a thing it saw itself: the game data's "no recipe" may be said; a thing only named: one wording for both)
    else p.push(!rc.exists && view.seen?.has(k) ? '만드는 레시피 없음(게임 자료)' : '만드는 법은 아직 모름');
    if (station) {
      const rec = view.stations.has(k) ? (game.in[k].crafted_at || []).map((e) => e[1]) : null;
      p.push(rec ? `여기서 만드는 것 ${rec.length}가지(${rec.slice(0, 3).map((x) => game.nodes[x]?.ko || game.nodes[x]?.name).join(', ')}${rec.length > 3 ? ' 등' : ''})` : '제작대(레시피 목록은 아직 못 봄)');
    } else if (facility) p.push('여기서 만드는 레시피 목록은 없는 시설');
    L.push(clip(`호스트 말의 "${m.w}" = ${label(game, k)} [${k}]: ${p.join(' · ')}`, HOST_LINE));
    for (const x of rs) if (!rules.includes(x)) rules.push(x);
  }
  for (const x of rules.slice(0, HOST_RULES)) L.push(clip(`게임 규칙 ${x}: ${kg.ruleLine(game, x, view)}`, HOST_RULE, `… (전체: recall {"q":"game","op":"rule","target":"${x.slice(2)}"})`));
  if (rules.length > HOST_RULES) L.push(`(위 물건의 게임 규칙 ${rules.length - HOST_RULES}개 더: ${rules.slice(HOST_RULES).join(', ')} — recall game rule로 봄, 이번 입력에서 생략됨)`);
  return L;
}

// ---------------------------------------------------------------- fact lines
const UNKNOWN = '만드는 법은 아직 모름 · 얻는 곳은 조회하지 않음';
export function factLines(game, R, S, dn) {
  const L = [], seen = new Set();
  let n = 0, over = false;
  const L_ = (k) => label(game, k);
  const topMade = new Map((R.trees || []).filter((t) => t.state === 'make' && !t.carried).map((t) => [t.k, t]));
  const cond = (nd) => {
    const base = `${L_(nd.k)} ×${nd.q} [가방 ${nd.have}/${nd.q}`;
    if (nd.state === 'met') return `${base} → 충족]`;
    const ch = nd.chest.total > 0 ? `, ${chestText(nd.chest)}` : `, ${S.chestNote()}`;
    if (nd.state === 'chest') return `${base}${ch} → 꺼내면 충족]`;
    // stated as facts, not as something to do: where the way to make it is written, and whether a line above already
    // makes this very thing (then that line's amount may be this material)
    const above = topMade.get(nd.k);
    const tail = nd.state === 'unknown' ? ` · ${UNKNOWN}` : nd.state !== 'make' ? ' · 더 펼치지 않음(조회하지 않음)'
      : !seen.has(nd.k) ? ' · 만드는 법은 아래 줄'
        : above ? ` · 위의 ${L_(nd.k)} ×${above.lack} 만들기 줄이 같은 물건을 만듦(그 줄 몫은 이 "가방" 수량에 아직 없음)`
          : ` · 만드는 법은 위의 ${L_(nd.k)} 줄과 같음(그 줄의 수량과는 따로 셈)`;
    return `${base}${ch}${nd.chest.total > 0 ? S.chestCaveat() : ''} → ${nd.lack}개 모자람${tail}]`;
  };
  const stationText = (st) => {
    const known = st.filter((s) => s.places.length), inBag = st.filter((s) => !s.places.length && s.inBag > 0);
    if (known.length) {
      let left = SHOW_STATIONS, more = 0;
      const parts = [];
      for (const s of known) {
        if (s.hand) { if (left > 0) { parts.push('손'); left--; } else more++; continue; }
        const show = s.places.slice(0, left); left -= show.length; more += s.places.length - show.length;
        if (show.length) parts.push(`${L_(s.k)} — 아는 곳 ${show.join(', ')}`);
      }
      return `${parts.join(' 또는 ')}${more ? ` 외 ${more}곳` : ''}`;
    }
    if (inBag.length) return inBag.slice(0, 2).map((s) => `${L_(s.k)} — 가방에 ${s.inBag}개 있음(놓아야 쓸 수 있음)`).join(' 또는 ');
    return `${st.slice(0, 3).map((s) => L_(s.k)).join(' 또는 ')}${st.length > 3 ? ` 등 ${st.length}곳 중 하나` : ''} — ${S.placesShort ? '이번 입력의 places에 없음(places가 줄어서 옴 — 이번 입력에서 생략됐을 수 있음)' : '아는 곳 없음(아직 모름: 못 봤을 뿐 없다는 뜻이 아님)'}`;
  };
  const walk = (nd) => {
    if (!nd.make || seen.has(nd.k)) return;
    seen.add(nd.k);
    if (n >= FACT_LINES) { over = true; return; }
    n++;
    const t = nd.top;
    const head = !t ? `${L_(nd.k)} ×${nd.lack} 만들기(위 재료의 모자란 양)`
      : t.goal ? `${L_(nd.k)} ×${nd.lack} 만들기(${t.from}; 가방에 지금 ${nd.have}개)`
        : t.n == null ? `${L_(nd.k)}${t.more ? ' 더' : ''} 만들기(${t.from}; 수량 없음: 1개분${t.more ? `; 가방에 지금 ${nd.have}개` : ''})`
          : `${L_(nd.k)} ×${nd.lack}${t.more ? ' 더' : ''} 만들기(${t.from}; 가방에 지금 ${nd.have}개${nd.chest.total ? `, ${chestText(nd.chest)}` : ''})`;
    L.push(`${head} — ${nd.make.kind === 'process' ? '자동 가공(smelt)' : '제작(craft)'}: 시설(하나면 됨) ${stationText(nd.make.any)} / 재료(모두 필요) ${nd.make.all.map(cond).join(', ') || '없음'}`);
    for (const c of nd.make.all) walk(c);
  };
  const line = (s) => { if (n >= FACT_LINES) { over = true; return; } n++; L.push(s); };
  for (const t of R.trees) {
    if (seen.has(t.k)) continue;
    const amt = `${t.top.n == null ? '' : ` ×${t.top.n}`}${t.top.more ? ' 더' : ''}`;
    if (t.carried) { line(`${t.top.from}의 ${L_(t.k)}${amt} — ${t.carried} · 가방에 지금 ${t.have}개 · 만드는 법은 이번 입력에 싣지 않음`); continue; }
    if (t.state === 'met') { seen.add(t.k); line(`${t.top.from}의 ${L_(t.k)}${amt} — ${S.wornOnly(game.nodes[t.k].name) ? '손에 들었거나 착용 중(가방 수량에는 없음)' : `가방에 이미 ${t.have}개 있음`}${t.top.n == null ? '(지시에 수량 없음)' : ''}`); }
    else if (t.state === 'chest') { seen.add(t.k); line(`${t.top.from}의 ${L_(t.k)}${amt} — 가방에 ${t.have}개, ${chestText(t.chest)}`); }
    else if (t.state === 'unknown') { seen.add(t.k); line(`${t.top.from}의 ${L_(t.k)}${amt} — 가방에 ${t.have}개, ${t.chest.total > 0 ? chestText(t.chest) : S.chestNote()} · ${UNKNOWN}`); }
    else walk(t);
  }
  for (const h of R.holds) line(`모으는 것(${h.from}) ${L_(h.k)} — ${h.n == null ? '수량 없음' : `${h.from === '지금 목표' ? '남은 양' : '수량'} ${h.n}${h.more ? ' 더' : ''}`}, 가방에 ${h.have}개, ${chestText(h.chest)}`);
  // one material in several lines: each line counted it against the same bag and chests on its own
  const uses = new Map();
  // (not below a material that a line above makes as a wanted thing: that line's amount may be this very material)
  const collect = (nd) => { if (!uses.has(nd.k)) uses.set(nd.k, []); uses.get(nd.k).push(nd); if (nd.top || !topMade.has(nd.k)) for (const c of nd.make?.all || []) collect(c); };
  for (const t of R.trees) if (!t.carried) collect(t);
  for (const [k, all] of uses) {
    // a line above that makes this very thing as a wanted thing (topMade): what it makes is where the other lines' amounts
    // may come from — supply, not one more use (user play 2 r#16: 27 bars to smelt were added to the 26 the four pieces
    // need, "×53"). It is not in the sum; what it makes counts against the combined shortage like the bag and the chests,
  // and the shortage stated is after it ("위 줄에서 만드는 N개를 뺀 값").
    const ns = all.filter((x) => topMade.get(x.k) !== x), made = all.filter((x) => topMade.get(x.k) === x).reduce((a, x) => a + x.lack, 0);
    if (ns.length < 2 || ns.every((x) => x.top)) continue;
    const need = ns.reduce((a, x) => a + x.q, 0), said = ns.reduce((a, x) => a + x.lack, 0), have = ns[0].have, inCh = ns[0].chest.total;
    const short = need - have - inCh - said - made, bagShort = need - have;
    // goalcount-fix 3: what the stations still give of it (smelting, or out and to be taken) is said and counted with the
    // bag — the shortage is after it, and the words say it is in a station, not in the bag
    const sm = S?.smelting ? S.smelting(game.nodes[k].name) : { pending: 0, out: 0, secs: null, stalled: false }, inSt = sm.pending + sm.out;
    const smText = (sm.pending ? `, 제련 중 ${sm.pending}(${sm.stalled ? '멈췄을 수 있음' : sm.secs ? `약 ${sm.secs}초 뒤` : '예상상 다 됨'})` : '') + (sm.out ? `, 시설 출력 ${sm.out}(꺼내면 됨)` : '');
    const sum = `같은 재료가 여러 줄에 있음(줄마다 같은 가방·상자로 따로 셈): ${L_(k)} — 합치면 ×${need} 필요, 가방 ${have}${inCh ? `, 상자 합 ${inCh}` : ''}${smText}`;
    const gap = need - have - inCh - made;
    if (inSt > 0 && gap > 0) L.push(`${sum} → 모자람 ${Math.max(0, gap - inSt)}(시설 안 몫까지 합친 값, 가방에 들어온 것 아님)${made ? `(위 줄에서 만드는 ${made}개를 뺀 값)` : ''}`);
    else if (short > 0) L.push(`${sum} → 합쳐서는 ${need - have - inCh - made}개 모자람${made ? `(위 줄에서 만드는 ${made}개를 뺀 값)` : ''}${said ? `(줄마다 적힌 모자람의 합은 ${said}개)` : ''}`);
    else if (!said && bagShort > 0 && ns.every((x) => x.state === 'met')) L.push(`${sum} → 합치면 가방만으로는 ${bagShort}개 모자람`);
  }
  if (over) L.push('(그 밖의 물건은 줄임 — 이번 입력에서 생략됨)');
  for (const s of R.orderNotes || []) L.push(s);
  for (const s of R.hostKnow || []) L.push(s);
  if (dn && dn.recent >= 2 && dn.tied) L.push(`가장 최근에 쓰러진 곳 (${dn.at}; ${dn.last}에 쓰러짐) 둘레 ${dn.radius}칸 안의 쓰러짐: 마지막 쓰러짐 앞 ${DOWN_RECENT_H}시간에 ${dn.recent}번, recent_downs 전체(${dn.first} ~ ${dn.last})로는 ${dn.n}번`);
  return L;
}
