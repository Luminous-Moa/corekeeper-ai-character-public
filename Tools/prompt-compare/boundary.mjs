// boundary.mjs — checks consecutive four-zone timeline/recent boundary invariants across a recorded run
// using Player.log to identify accepted vs lost deliveries, session resets, and host refusedAll rewinds.
import fs from 'node:fs';
import { sceneIds, loadScene } from './scene.mjs';
import { detectShape, checkTimelineBoundary } from './report-shape.mjs';

const MEMBER_ALIAS = {
  claude: 'claude',
  chatgpt: 'gpt',
  gpt: 'gpt',
  gemini: 'gemini',
  grok: 'grok',
};

function normMember(raw) {
  const s = String(raw || '').trim().toLowerCase();
  return MEMBER_ALIAS[s] || s;
}

function memberFromLogLine(line) {
  // Format: "[AIPlayerSpike] t=12.3 @Claude PLANNER: ..." or "[Claude] ..." or "PLAN Claude: ..."
  const tagAfterTime = line.match(/\bt=\d+(?:\.\d+)?\s+(?:\[([A-Za-z0-9_-]+)\]|@([A-Za-z0-9_-]+))/);
  if (tagAfterTime) return normMember(tagAfterTime[1] || tagAfterTime[2]);
  const planWho = line.match(/\bPLAN\s+([A-Za-z0-9_-]+):/);
  if (planWho) return normMember(planWho[1]);
  const joinedWho = line.match(/\bPLANNER:\s+([A-Za-z0-9_-]+)\s+joined;/);
  if (joinedWho) return normMember(joinedWho[1]);
  const leadTag = line.match(/^\[([A-Za-z0-9_-]+)\]\s+(?:PLANNER:|PLAN\s)/);
  if (leadTag && leadTag[1].toLowerCase() !== 'aiplayerspike') return normMember(leadTag[1]);
  return '*';
}

// Parses Player.log into per-member session segments tracking accepted, lost, refusedAll, and upper-off breaks.
export function parsePlayerLogBoundary(text) {
  const byMember = new Map();
  const makeSeg = () => ({
    accepted: new Set(),
    lost: new Set(),
    refusedAll: new Set(),
    breaksAfter: new Set(),
    maxReportId: 0,
    lastSent: 0,
    lastAnswered: 0,
  });
  const segOf = (m, startNew = false) => {
    let list = byMember.get(m);
    if (!list) {
      list = [makeSeg()];
      byMember.set(m, list);
      return list[0];
    }
    const cur = list[list.length - 1];
    if (startNew && (cur.maxReportId > 0 || cur.accepted.size > 0 || cur.lost.size > 0)) {
      const next = makeSeg();
      list.push(next);
      return next;
    }
    return cur;
  };

  const lines = String(text || '').replace(/\r\n/g, '\n').split('\n');
  for (const line of lines) {
    if (!line) continue;
    if (/ECSManager unloading worlds|Connected to server/.test(line)) {
      for (const list of byMember.values()) {
        const cur = list[list.length - 1];
        if (cur && cur.maxReportId > 0) cur.breaksAfter.add(cur.maxReportId);
      }
      continue;
    }
    const m = memberFromLogLine(line);
    if (/\bPLANNER:\s+[A-Za-z0-9_-]+\s+joined;/.test(line)) {
      segOf(m, true);
      continue;
    }
    const sentM = line.match(/\bPLANNER:\s*report\s+#(\d+)\s+sent\b/);
    if (sentM) {
      const rid = Number(sentM[1]);
      const cur = segOf(m, false);
      const seg = rid <= cur.maxReportId && cur.maxReportId > 0 ? segOf(m, true) : cur;
      seg.lastSent = rid;
      if (rid > seg.maxReportId) seg.maxReportId = rid;
      continue;
    }
    const ansM = line.match(/\bPLANNER:\s*report\s+#(\d+)\s+answer\s+after\b.*?\bcode=(\d+)\b.*?\berror=(\S+)/);
    if (ansM) {
      const rid = Number(ansM[1]);
      const code = Number(ansM[2]);
      const err = ansM[3];
      const cur = segOf(m, false);
      const seg = rid < cur.maxReportId && !cur.accepted.has(rid) && !cur.lost.has(rid) && cur.lastSent !== rid
        ? segOf(m, true)
        : cur;
      seg.lastAnswered = rid;
      if (rid > seg.maxReportId) seg.maxReportId = rid;
      if (code === 200 && (err === 'none' || err === 'null')) {
        seg.accepted.add(rid);
        seg.lost.delete(rid);
      } else {
        seg.lost.add(rid);
        seg.accepted.delete(rid);
      }
      continue;
    }
    const dropAnsM = line.match(/\bPLANNER:\s*report\s+#(\d+)\s+answer\s+DROPPED:/);
    if (dropAnsM) {
      const rid = Number(dropAnsM[1]);
      const seg = segOf(m, false);
      seg.lost.add(rid);
      seg.accepted.delete(rid);
      continue;
    }
    const heldCancelM = line.match(/\bPLANNER:\s*held\s+report\s+#(\d+)\s+(?:cancelled|invalidated)\s+before\s+send\b/);
    if (heldCancelM) {
      const rid = Number(heldCancelM[1]);
      const seg = segOf(m, false);
      seg.lost.add(rid);
      seg.accepted.delete(rid);
      continue;
    }
    if (/\bPLANNER:\s*request\s+dropped\b/.test(line)) {
      const seg = segOf(m, false);
      if (seg.lastSent > 0) {
        seg.lost.add(seg.lastSent);
        seg.accepted.delete(seg.lastSent);
      }
      if (/TEST-ONLY upper off/i.test(line) && seg.maxReportId > 0) {
        seg.breaksAfter.add(seg.maxReportId);
      }
      continue;
    }
    if (/\bPLANNER:\s*auto\s+off\b/.test(line)) {
      const seg = segOf(m, false);
      if (seg.maxReportId > 0) seg.breaksAfter.add(seg.maxReportId);
      continue;
    }
    if (/\bPLAN\s+[A-Za-z0-9_-]+:\s*no step was taken\b/.test(line) && /asked again now \(host_said\)/.test(line)) {
      const seg = segOf(m, false);
      const rid = seg.lastAnswered || seg.lastSent;
      if (rid > 0) seg.refusedAll.add(rid);
    }
  }
  return byMember;
}

function splitSceneSessions(list) {
  const sessions = [];
  let cur = [];
  for (const sc of list) {
    const prev = cur.length ? cur[cur.length - 1] : null;
    const isNewSession = prev != null && (sc.report_id <= prev.report_id || sc.trigger === 'join_start');
    if (isNewSession) {
      sessions.push(cur);
      cur = [sc];
    } else {
      cur.push(sc);
    }
  }
  if (cur.length) sessions.push(cur);
  return sessions;
}

function matchLogSegment(segments, sceneSession) {
  if (!segments || !segments.length) return null;
  if (segments.length === 1) return segments[0];
  let best = null;
  let bestScore = -1;
  for (const seg of segments) {
    let score = 0;
    for (const sc of sceneSession) {
      if (seg.accepted.has(sc.report_id) || seg.lost.has(sc.report_id)) score++;
    }
    if (score > bestScore) {
      bestScore = score;
      best = seg;
    }
  }
  return bestScore > 0 ? best : segments[0];
}

export function checkRunBoundary({ run, playerLog }) {
  if (!run || !fs.existsSync(run)) {
    return { ok: false, error: `run directory not found: ${run ?? 'none'}`, pairs_checked: 0, violations_total: 0, pairs: [], skipped: [] };
  }
  if (!playerLog || !fs.existsSync(playerLog)) {
    return { ok: false, error: `player-log not found: ${playerLog ?? 'none'}`, pairs_checked: 0, violations_total: 0, pairs: [], skipped: [] };
  }
  const logByMember = parsePlayerLogBoundary(fs.readFileSync(playerLog, 'utf8'));
  const ids = sceneIds(run);
  const groups = new Map();
  const skipped = [];

  for (const id of ids) {
    const sc = loadScene(run, id);
    if (detectShape(sc?.body?.report) !== 'four_zone') {
      skipped.push({ id, reason: 'not_four_zone' });
      continue;
    }
    const gk = `${sc.world}|${normMember(sc.member || sc.name)}`;
    if (!groups.has(gk)) groups.set(gk, []);
    groups.get(gk).push({ id, sc });
  }

  const pairs = [];
  let violationsTotal = 0;

  for (const [gk, entries] of [...groups.entries()].sort((a, b) => a[0].localeCompare(b[0]))) {
    entries.sort((a, b) => (
      (Number(a.sc.recvAt) || Number(a.sc.body?.report_unix) || 0)
      - (Number(b.sc.recvAt) || Number(b.sc.body?.report_unix) || 0)
      || (Number(a.sc.report_id) || 0) - (Number(b.sc.report_id) || 0)
      || a.id.localeCompare(b.id)
    ));
    const sessions = splitSceneSessions(entries.map((e) => ({ ...e.sc, _sceneId: e.id })));
    const [world, memberKey] = gk.split('|');
    const segs = logByMember.get(memberKey) || logByMember.get('*') || [];

    for (const sess of sessions) {
      const seg = matchLogSegment(segs, sess);
      if (!seg) {
        for (const sc of sess) skipped.push({ id: sc._sceneId, reason: 'no_player_log_segment' });
        continue;
      }
      let lastAccepted = null;
      for (const sc of sess) {
        const rid = Number(sc.report_id);
        const isAccepted = seg.accepted.has(rid) && !seg.lost.has(rid);
        if (lastAccepted) {
          const prevRid = Number(lastAccepted.report_id);
          const hasBreak = [...seg.breaksAfter].some((b) => b >= prevRid && b < rid);
          if (!hasBreak) {
            const refusedAll = seg.refusedAll.has(prevRid);
            const res = checkTimelineBoundary(lastAccepted.body.report, sc.body.report, { refusedAll });
            violationsTotal += res.violations.length;
            pairs.push({
              world,
              member: memberKey,
              prev: lastAccepted._sceneId,
              prev_report_id: prevRid,
              next: sc._sceneId,
              next_report_id: rid,
              refused_all: refusedAll,
              ok: res.ok,
              checked: res.checked,
              violations: res.violations,
            });
          } else {
            skipped.push({ id: sc._sceneId, reason: 'upper_off_break' });
          }
        }
        if (isAccepted) {
          lastAccepted = sc;
        } else {
          skipped.push({ id: sc._sceneId, reason: seg.lost.has(rid) ? 'prev_lost_not_accepted' : 'not_confirmed_accepted' });
        }
        if (seg.breaksAfter.has(rid)) {
          lastAccepted = null;
        }
      }
    }
  }

  if (pairs.length === 0) {
    return {
      ok: false,
      error: '0 consecutive accepted four-zone pairs checked',
      pairs_checked: 0,
      violations_total: 0,
      pairs: [],
      skipped,
    };
  }
  return {
    ok: violationsTotal === 0,
    pairs_checked: pairs.length,
    violations_total: violationsTotal,
    pairs,
    skipped,
  };
}
