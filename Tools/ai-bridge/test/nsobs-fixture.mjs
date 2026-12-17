// nsobs-fixture.mjs — fixed inputs of the 비발화 근거 관측 tests (nonspeech-observe.test.mjs, nsobs-wiring.test.mjs).
// s015Report: 4-zone shape of measure sample s015 (gemini #25, action_replan, a worn CopperMiningPick in the hand, a usable
// WoodMiningPick in the bag; no repair station in places / team.base / maintain_options / goal_now.where; the station's
// name only in can_do.gather).
export const NOW_UNIX = 1794711000;

const isObj = (x) => !!x && typeof x === 'object' && !Array.isArray(x);

export function s015Report(extra = {}) {
  const base = {
    wake: { trigger: 'action_replan' },
    timeline: [
      {
        kind: 'my_decision',
        report: 24,
        ago_s: 9,
        decision: 'keep',
        what: 'keep',
        why: '손에 든 구리 곡괭이가 닳았지만 가방에 여분 나무 곡괭이가 있어 채집을 마친 뒤 기지에서 수리하기로 함',
      },
    ],
    state: {
      work: {
        goal_now: { text: 'CopperOre(CopperOre) 15개 모으기', by: 'me', for_s: 56, mode: '', second: '', where: '', count: 15 },
        plan: { step: 1, of: 2, now: 'gather CopperOre 15 count_is=total', next: ['gather Wood 10 count_is=total'] },
      },
      body: {
        me: {
          hp: '124/124', hunger: 33, hand: 'CopperMiningPick — 닳음(내구도 81/400, 20%) — 곧 부서짐', core_dist: 52, tile: '1,52',
          bag: { WallDirtBlock: 31, CopperOre: 14, WoodSword: 1, WoodMiningPick: 1, CopperMiningPick: 1, Wood: 3 },
          gear: '캐는 도구 2개 중 쓸 수 있는 것 2개: WoodMiningPick[슬롯 5] 쓸 만함(내구도 82/200, 41%) · 캐기 피해 37(추정), CopperMiningPick[슬롯 6, 손] 닳음(내구도 81/400, 20%) — 곧 부서짐 · 캐기 피해 69(추정) / 근접 무기 1개 중 쓸 수 있는 것 1개: WoodSword[슬롯 3] 쓸 만함(내구도 68/88, 77%) · 무기 피해 33',
        },
        inventory_actions: {
          bag_slots: [
            { slot: 0, item: 'WallDirtBlock', variation: 0, count: 31 },
            { slot: 2, item: 'CopperOre', variation: 0, count: 14 },
            { slot: 3, item: 'WoodSword', variation: 0, state: '쓸 만함(내구도 68/88, 77%)', count: 1 },
            { slot: 5, item: 'WoodMiningPick', variation: 0, state: '쓸 만함(내구도 82/200, 41%)', count: 1 },
            { slot: 6, item: 'CopperMiningPick', variation: 0, state: '닳음(내구도 81/400, 20%)', count: 1 },
            { slot: 7, item: 'Wood', variation: 0, count: 3 },
          ],
          equipment: '착용: head[51]=WoodHelm(변형 0, 쓸 만함(내구도 43/45, 95%), 개수 1), chest[53]=CopperBreastArmor(변형 0, 새것(내구도 100/100), 개수 1). 착용 프리셋 1/3. 가방 조작 가능',
        },
      },
      world: {
        memory: '본 구역 544칸(4x4), 서 본 구역 117칸, 기억한 광석 1곳, 기억한 제작대 12곳',
        can_do: { gather: ['CopperMiningPick', 'WoodMiningPick', 'SalvageAndRepairStation', 'CopperWorkbench', 'Wood', 'CopperOre'], stations_in_view: [] },
        team: {
          members: [{ name: 'ChatGPT', goal: 'explore', now: '2/2 explore', where: '기지 밖 34칸' }],
          base: ['CopperWorkbench 1개 바로 씀: station:CopperWorkbench@-1,-2', '공용 상자 1개: chest:InventoryChest@-2,0 빈 칸 2/18 CopperBar 4·Wood 70(1분 전 Gemini 엶)'],
          shared: [],
        },
        base: { where: '(0,0) 코어(정하지 않아 기본값)', distance: 52 },
        chests: [],
        places: ['base 본 기지 (0,0) 코어(정하지 않아 기본값), 5칸', 'station:CopperWorkbench@-1,-2 제작대, 54칸, 0초 전에 봄'],
      },
    },
    recent: {
      experience: { play_hours: 0.3, recent: ['3분 전 store:Fiber(LLM) → 막힘, 3초, Slime에서'] },
    },
  };
  if (!isObj(extra)) return base;
  const exState = isObj(extra.state) ? extra.state : {};
  return {
    ...base,
    ...extra,
    wake: isObj(extra.wake) ? { ...base.wake, ...extra.wake } : base.wake,
    timeline: Array.isArray(extra.timeline) ? extra.timeline : base.timeline,
    state: {
      work: isObj(exState.work) ? { ...base.state.work, ...exState.work } : base.state.work,
      body: isObj(exState.body) ? { ...base.state.body, ...exState.body } : base.state.body,
      world: isObj(exState.world) ? { ...base.state.world, ...exState.world } : base.state.world,
    },
    recent: isObj(extra.recent) ? { ...base.recent, ...extra.recent } : base.recent,
  };
}

// memory.json with the repair station at (-1,-4), seen, placed by another member (stationPlaced 0)
export function s015Memory(repairId, extra = {}) {
  return { stationId: [repairId], stationXY: [-1, -4], stationSeen: [NOW_UNIX - 400], stationPlaced: [0], chestId: [], chestXY: [], chestOpened: [], chestItems: [], ...extra };
}

// one events.jsonl line
export const ev = (id, kind, play, d = {}, { sess = 's1', t = NOW_UNIX - 1000 + play, run = null, src = 'game', ents = [] } = {}) => JSON.stringify({ id, sess, t, play, world: 'w', char: 'm', kind, run, ents, src, d });
