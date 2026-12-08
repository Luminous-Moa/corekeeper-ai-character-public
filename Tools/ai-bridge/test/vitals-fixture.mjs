// vitals-fixture.mjs — builds a valid body.vitals_facts v1 side value from a fixture report (for tests only).

export function vitalsFrom(r = {}, overrides = {}) {
  const rep = r && typeof r === 'object' ? r : {};
  const hpM = String(rep.me?.hp || '100/100').match(/^\s*(-?\d+)\s*\/\s*(-?\d+)\s*$/);
  const hpNow = hpM ? +hpM[1] : 100;
  const hpMax = hpM ? +hpM[2] : 100;
  const tileM = String(rep.me?.tile || '').match(/^\s*(-?\d+)\s*,\s*(-?\d+)\s*$/);
  const tile = tileM ? [+tileM[1], +tileM[2]] : null;

  const fights = (Array.isArray(rep.recent_fights) ? rep.recent_fights : []).map((line) => {
    const s = String(line || '');
    const em = /초:\s*([A-Za-z][A-Za-z0-9_]*)/.exec(s);
    const dm = /나 쓰러짐 (\d+)번/.exec(s);
    const top = em ? em[1] : '';
    const downs = dm ? +dm[1] : 0;
    return {
      unix: 1796484398,
      ago_s: 0,
      secs: 5,
      top_enemy: top,
      enemies: top ? { [top]: 1 } : {},
      fell: {},
      downs,
      damage: 0,
      end_hp: hpNow,
      max_hp: hpMax,
    };
  });

  const downs = (Array.isArray(rep.recent_downs) ? rep.recent_downs : []).map((line) => {
    const s = String(line || '');
    const m = /^(\S+ \S+) \((-?[\d.]+),(-?[\d.]+)\)/.exec(s);
    const wall = m ? m[1] : '';
    const ms = wall ? Date.parse(wall) : NaN;
    const unix = Number.isFinite(ms) ? Math.floor(ms / 1000) : 0;
    const spot = m ? [+m[2], +m[3]] : null;
    const km = /적 ([A-Za-z][A-Za-z0-9_]*)의 공격/.exec(s);
    const killer = km ? km[1] : '';
    return {
      unix,
      wall,
      spot,
      killer,
      enemies: killer ? [killer] : [],
    };
  });

  const parseTileId = (v) => {
    const m = /^tile:(-?\d+),(-?\d+)$/.exec(String(v || ''));
    return m ? [+m[1], +m[2]] : null;
  };

  const losses = (Array.isArray(rep.lost_on_down) ? rep.lost_on_down : []).map((l, idx) => {
    const fell = parseTileId(l?.fell_at);
    const itemsCount = l?.items && typeof l.items === 'object' ? Object.keys(l.items).length : 0;
    const g = l?.grave;
    const grave = g ? {
      found: true,
      gone: /없어짐/.test(String(g.state || '')),
      state: String(g.state || ''),
      at: parseTileId(g.at),
      recover_downs: Number.isInteger(g.recover_downs) ? g.recover_downs : 0,
    } : { found: false, gone: false, state: '', at: null, recover_downs: 0 };
    return {
      down: Number.isInteger(l?.down) ? l.down : idx + 1,
      ago_s: Number.isInteger(l?.ago_s) ? l.ago_s : 0,
      fell,
      items_count: itemsCount,
      grave,
      ground_left: !!l?.missing_on_ground_near,
      ground_near: String(l?.missing_on_ground_near || ''),
    };
  });

  const openRequests = (Array.isArray(rep.open_requests) ? rep.open_requests : []).map((o) => ({
    grave: String(o?.grave || ''),
    asked_unix: 1796483600,
    times: Number.isInteger(o?.times) ? o.times : 1,
    downs: Number.isInteger(o?.downs) ? o.downs : 3,
    heard: o?.reply != null,
  }));

  const base = {
    v: 1,
    unix: 1796484400,
    hp: {
      now: hpNow,
      max: hpMax,
      tile,
      has_regen_cd: false,
      regen_delay_s: 0,
      regen_pct_5s: 0,
      steady_regen: 0,
      still_s: 0,
      heal_foods: [],
    },
    can_recover_grave: rep.can_do?.recover_grave === true,
    fights,
    fights_more: Number.isInteger(rep.recent_fights_more) ? rep.recent_fights_more : 0,
    last_fight_downs: fights.length ? fights[fights.length - 1].downs : 0,
    downs,
    downs_more: Number.isInteger(rep.recent_downs_more) ? rep.recent_downs_more : 0,
    losses,
    open_requests: openRequests,
  };

  if (!overrides || typeof overrides !== 'object') return base;
  const merged = { ...base, ...overrides };
  if (overrides.hp && typeof overrides.hp === 'object' && !Array.isArray(overrides.hp)) {
    merged.hp = { ...base.hp, ...overrides.hp };
  }
  return merged;
}
