// setup.mjs verify with stand-in CLIs that send their request through the proxy to a local stand-in service (no real
// service, no model): without --yes nothing runs; with it each CLI way is called once through the bridge's own layer,
// the proxy forwards the request (login header included) and keeps only the body, the report says brief and turn
// arrived byte for byte and how many chunks the CLI added, and verified-versions.json is written; a failing call
// writes nothing; the token never shows. The body readers are also checked on made-up bodies (e-mail, codex markers).
// Run: node test/verify.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import http from 'node:http';
import net from 'node:net';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url)), SETUP = path.join(HERE, '..');
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'setup-verify-test-'));
// the temporary folder goes even when the run stops early (a failed check that throws, Ctrl+C)
process.on('exit', () => { try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* */ } });
process.once('SIGINT', () => process.exit(130));
delete process.env.AI_BRIDGE_CONFIG;   // a developer shell's real config is never written by these tests
process.env.AI_BRIDGE_HOME = T;
const { makeCtx } = await import('../setup/common.mjs');
const { main } = await import('../setup.mjs');
const { claudeReport, codexReport, SAMPLE } = await import('../verify.mjs');
const { startProxy } = await import('../setup/proxy.mjs');
const { putSecret } = await import('../../ai-bridge/llm/secrets.mjs');
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const FAKE = path.join(SETUP, '..', 'ai-bridge', 'test', 'fake-cli');
const bins = { claude: [process.execPath, path.join(FAKE, 'claude.mjs')], codex: [process.execPath, path.join(FAKE, 'codex.mjs')] };
const TOKEN = 'sk-ant-oat01-FAKEverify_token_0123456789abcdef';

// the stand-in service: what reached it (path, whether a login header came along)
const got = [];
const svc = http.createServer((req, res) => { req.resume(); req.on('end', () => { got.push({ path: req.url, auth: req.headers.authorization || '', noProxy: req.headers['x-fake-no-proxy'] || '' }); res.writeHead(200, { 'content-type': 'application/json' }); res.end('{}'); }); });
await new Promise((r) => svc.listen(0, '127.0.0.1', r));
const upstream = { claude: `http://127.0.0.1:${svc.address().port}`, codex: `http://127.0.0.1:${svc.address().port}` };
await putSecret(T, 'claude_token', TOKEN, { saved: '2026-12-04' });
fs.writeFileSync(path.join(T, 'config.json'), '{}');
const run = async (args) => { const lines = []; const code = await main(['verify', ...args], makeCtx({ env: { ...process.env, AI_BRIDGE_HOME: T }, home: T, bins, upstream, out: (l) => lines.push(l) })); return { code, lines, text: lines.join('\n') }; };

{
  const r = await run([]);
  ok(r.code === 2 && got.length === 0 && /--yes/.test(r.text), 'verify without --yes: says what it would do, calls nothing');
  const v = await run(['--yes']);
  ok(v.code === 0, 'verify --yes: passes', v.text);
  ok(/^claude-cli 2\.1\.335: 답 받음, 요청 1건, brief·turn 바이트 같음, 끼운 글 3덩어리 \d+자, 이메일 없음, cache read 40789, \d+ms → 통과$/m.test(v.text), 'claude line: one request, brief and turn the same, 3 added chunks, no e-mail, cache read and time');
  ok(/^codex-cli 0\.167\.0-alpha\.4\.1: 답 받음, 요청 1건, brief·turn 바이트 같음, 끼운 글 1덩어리 \d+자, 이메일 없음, skills·환경·협업·권한 없음, cache read 8960, \d+ms → 통과$/m.test(v.text), 'codex line: brief + separator + turn as one chunk, no skills / environment / collaboration / permission parts');
  ok(got.length >= 2 && got.every((g) => g.noProxy.split(',').includes('127.0.0.1')), 'the CLIs sent to the local proxy have 127.0.0.1 in NO_PROXY (a company proxy is not asked for it)', JSON.stringify(got.map((g) => g.noProxy)));
  ok(!SAMPLE.turn.endsWith('\n'), 'the sample turn ends without a line break, as the bridge turns do');
  ok(got.some((g) => g.path === '/v1/messages' && g.auth === `Bearer ${TOKEN}`) && got.some((g) => g.path === '/backend-api/codex/responses'), 'the proxy forwarded both requests, the login header with them');
  const vv = JSON.parse(fs.readFileSync(path.join(T, 'verified-versions.json'), 'utf8'));
  ok(vv['claude-cli'] === '2.1.335' && vv['codex-cli'] === '0.167.0-alpha.4.1' && /^\d{4}-\d{2}-\d{2}$/.test(vv.date), 'verified-versions.json written');
  ok(!v.text.includes(TOKEN), 'the token is not in verify\'s output');
  fs.rmSync(path.join(T, 'verified-versions.json'));
  const turnFile = path.join(T, 'turn.txt'); fs.writeFileSync(turnFile, 'MODE:expired\n');
  const f = await run(['--yes', '--turn', turnFile]);
  ok(f.code === 1 && /claude-cli .*호출 실패\(not logged in: claude 토큰이 만료됨/.test(f.text) && !fs.existsSync(path.join(T, 'verified-versions.json')), 'a failing claude call: exit 1, nothing written', f.text);
  // a table that uses only claude-cli: codex is neither called nor required
  fs.writeFileSync(path.join(T, 'config.json'), JSON.stringify({ characters: Object.fromEntries(['gpt', 'gemini', 'grok'].map((id) => [id, { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'low' }])) }));
  const n0 = got.length;
  const c = await run(['--yes']);
  const vc = JSON.parse(fs.readFileSync(path.join(T, 'verified-versions.json'), 'utf8'));
  ok(c.code === 0 && c.lines.includes('codex-cli: 표에서 안 씀') && !got.slice(n0).some((g) => /codex/.test(g.path)) && Object.keys(vc).join() === 'claude-cli,date', 'a claude-only table: codex not called, passes, only claude-cli written', c.text);
  fs.writeFileSync(path.join(T, 'config.json'), '{}');
}
{
  const c = claudeReport({ system: [{ text: 'billing' }, { text: SAMPLE.brief }], messages: [{ role: 'user', content: [{ type: 'text', text: SAMPLE.turn }, { type: 'text', text: 'userEmail: a.b@example.com' }] }] }, SAMPLE.brief, SAMPLE.turn);
  ok(c.same && c.email && c.extra.length === 2, 'claude body reader: same, an e-mail outside brief / turn found');
  const x = codexReport({ input: [{ content: [{ text: '<skills_instructions> …' }] }, { content: [{ text: `${SAMPLE.brief}\n\n=====\n\n${SAMPLE.turn}` }] }] }, SAMPLE.brief, SAMPLE.turn);
  ok(x.same && x.markers.join() === '<skills_instructions>', 'codex body reader: a skills chunk found');
  ok(!codexReport({ input: [{ content: [{ text: SAMPLE.brief }] }] }, SAMPLE.brief, SAMPLE.turn).same, 'codex body reader: brief without the separator and turn is not "same"');
}
{
  // WebSocket upgrade refused with 404 followed by an abrupt TCP RST (codex on Windows): proxy must not crash
  const px = await startProxy({ upstream: upstream.codex });
  const port = Number(new URL(px.url).port);
  const head = await new Promise((resolve, reject) => {
    const s = net.connect(port, '127.0.0.1', () => {
      s.write('GET /backend-api/codex/responses HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: Upgrade\r\nUpgrade: websocket\r\n\r\n');
    });
    s.once('data', (d) => {
      s.resetAndDestroy();
      resolve(String(d));
    });
    s.on('error', reject);
  });
  await new Promise((r) => setTimeout(r, 80));
  const after = await fetch(`${px.url}/after-rst`, { method: 'POST', headers: { 'content-type': 'application/json' }, body: '{}' });
  ok(head.startsWith('HTTP/1.1 404') && px.upgrades === 1 && after.status === 200, 'proxy upgrade 404 + TCP RST: survives without unhandled error and still forwards', `${head.split('\r\n')[0]} upgrades=${px.upgrades} after=${after.status}`);
  await px.close();
}

svc.close();
fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `SETUP VERIFY: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
