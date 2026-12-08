// stock-fixture.mjs — the mod's body.stock v2 for a test report made of chest/place lines (tests only): the know scope the mod would count
// for these chests (Scripts/Core/AIReportStock.cs: every known chest, a chest no one read inside listed by place), with each chest line's
// number and what that chest holds in outside_lines, plus stations[] and chests[]. The bridge never reads chest/place text for counts or
// stations (stock.mjs); legacy test reports carry text lines, and this helper synthesizes the v2 stock payload beside such a report.
export function stockFrom(r, more = {}) {
  const items = {}, unseen = [], lines = [];
  const chestMap = new Map(), stationMap = new Map();
  const addChest = (key, id, x, y, base = '') => { if (key && !chestMap.has(key)) chestMap.set(key, { key, id, x, y, base }); };
  const addStation = (key, kind, id, x, y, in_view = false) => {
    if (key && stationMap.has(key)) { if (in_view) stationMap.get(key).in_view = true; return; }
    const row = { key, kind, id, x, y, in_view };
    if (key) stationMap.set(key, row);
    else stationMap.set(`__view__:${id}`, row);
  };
  (Array.isArray(r?.chests) ? r.chests : []).forEach((line, i) => {
    const t = String(line), clean = t.replace(/^\[[^\]]+\] /, '');
    const at = (clean.match(/\((-?\d+),(-?\d+)\)/) || []).slice(1).map(Number);
    if (/^area:/.test(clean)) return;
    const cm = clean.match(/^([A-Za-z0-9_]*Chest) \((-?\d+),(-?\d+)\)/);
    if (cm) addChest(`chest:${cm[1]}@${cm[2]},${cm[3]}`, cm[1], +cm[2], +cm[3], '');
    if (/안을 아직 못 봄|못 봄$/.test(clean)) { unseen.push({ at, base: '' }); return; }
    const c = clean.indexOf('든 것 ');
    if (c < 0) return;
    const own = {};
    for (const x of clean.slice(c + 4).replace(/ 외$/, '').split(', ')) {
      const m = x.match(/^([A-Za-z0-9_]+) (\d+)$/);
      if (m) { items[m[1]] = (items[m[1]] || 0) + +m[2]; own[m[1]] = (own[m[1]] || 0) + +m[2]; }
    }
    if (at.length === 2) lines.push({ at, line: i, items: own });
  });
  const worldSources = [
    ...(Array.isArray(r?.places) ? r.places : []),
    ...(Array.isArray(r?.smelt_stations) ? r.smelt_stations : []),
    ...Object.keys(r?.can_do?.smelt && typeof r.can_do.smelt === 'object' ? r.can_do.smelt : {}),
  ];
  for (const s of worldSources) {
    const text = String(s);
    for (const m of text.matchAll(/(station|pot):([A-Za-z0-9_]+)@(-?\d+),(-?\d+)/g)) {
      addStation(m[0], m[1], m[2], +m[3], +m[4], false);
    }
    for (const m of text.matchAll(/chest:([A-Za-z0-9_]*Chest)@(-?\d+),(-?\d+)/g)) {
      addChest(m[0], m[1], +m[2], +m[3], '');
    }
  }
  for (const id of Array.isArray(r?.can_do?.stations_in_view) ? r.can_do.stations_in_view : []) {
    let hit = false;
    for (const row of stationMap.values()) if (row.id === id) { row.in_view = true; hit = true; }
    if (!hit && id) addStation('', 'station', String(id), 0, 0, true);
  }
  for (const st of more.stations || []) addStation(st.key || '', st.kind || 'station', st.id, st.x || 0, st.y || 0, !!st.in_view);
  for (const ch of more.chests || []) {
    if (ch.key) chestMap.set(ch.key, { key: ch.key, id: ch.id || 'InventoryChest', x: ch.x, y: ch.y, base: ch.base || '' });
  }
  for (const [k, n] of Object.entries(more.items || {})) items[k] = (items[k] || 0) + n;
  return {
    v: 2,
    scopes: { know: { label: '아는 상자 합(남의 몫 포함)', summed: lines.length, items, unseen, noway: more.noway || [] } },
    outside_lines: lines,
    stations: [...stationMap.values()],
    chests: [...chestMap.values()],
  };
}
