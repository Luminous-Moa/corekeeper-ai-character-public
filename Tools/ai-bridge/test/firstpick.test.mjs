// 첫채집 (2026-11-27, work/2026-11/2026-11-27-첫채집-설계.md 3·4): the bridge side of the rare finds the host keeps to break himself —
// the TellOnly split (same as the mod's Core AIRareFinds, core-tests FP1), the rare_find trigger's line, the find_alert field (carried
// only when the report has it, facts only: no way of saying it), and the near / about tail. Pure functions only (no CLI, no game).
// Run: node test/firstpick.test.mjs
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { RARE_FIND_IDS, TELL_ONLY_FIND_IDS } from '../memderive.mjs';
import { triggerKo, situationState } from '../front.mjs';
import { splitBrief } from '../select-brief.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

console.log('the split (the mod: AIRareFinds.TellOnlyNames / PickFarmNames)');
const pick = [...RARE_FIND_IDS].filter((id) => !TELL_ONLY_FIND_IDS.has(id)).sort((a, b) => a - b);
ok(TELL_ONLY_FIND_IDS.size === 10 && [...TELL_ONLY_FIND_IDS].every((id) => RARE_FIND_IDS.has(id)), 'FPB1 ten host-kept kinds, all of them rare finds');
ok(JSON.stringify(pick) === '[5616,5837,5878]', 'FPB1 the other three are the grind materials: ancient feather, sea shell, scarab wingcover', JSON.stringify(pick));

console.log('the trigger and the field');
const FACT = '호박 애벌레 바위 o:5606 tile:-45,23, 기지(0,0)에서 서쪽 51칸 — 처음 봄';
ok(!triggerKo('rare_find').startsWith('계기 '), 'FPB2 rare_find has its Korean line', triggerKo('rare_find'));
const st = situationState({ wake: { trigger: 'rare_find' }, timeline: [{ kind: 'find_alert', ago_s: 1, text: FACT }], state: { work: {}, body: {}, world: {} }, recent: {} });
ok(st.includes(`희귀 채집물 알림: ${FACT}`), 'FPB2 the situation carries the find_alert words whole', st);
ok(!situationState({ wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: {}, world: {} }, recent: {} }).includes('희귀 채집물 알림'), 'FPB2 no line without the field');

console.log('the brief (brief.md, brief-sections.json)');
const S = splitBrief(fs.readFileSync(path.join(HERE, '..', 'brief.md'), 'utf8'));
const fa = S.chunks.find((c) => c.id === 'b.f.find_alert'), wake = S.chunks.find((c) => c.id === 'b.f.wake');
ok(S.ok && S.notes.length === 0, `FPB3 the brief splits as its table says (${S.why || ''}${S.notes.join('; ')})`);
ok(fa && fa.kind === 'field' && fa.follows.includes('timeline:find_alert') && fa.text.startsWith('- timeline(find_alert):') && !S.always.includes('- timeline(find_alert):'), 'FPB3 the field line is carried only when the report has the field');
ok(wake && wake.text.includes('rare_find'), 'FPB3 the trigger list names rare_find');
// user 2026-11-27: "말투나 그런거 강제하지 말고" — the field says what the words are and to tell the host, never how
ok(fa && !/버렸|아쉽|예:|처럼 말|말투|감탄/.test(fa.text), 'FPB4 the field line has no way of saying it (no example line, no tone)', fa && fa.text);

console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
