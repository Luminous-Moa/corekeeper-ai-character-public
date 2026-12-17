// A stand-in for the codex CLI (test/llm-cli.test.mjs, test/llm-index.test.mjs), run as node <this> <codex args>.
// exec: reads stdin, writes what it got (argv, sha256 of stdin, its environment's names and CODEX_HOME) to the -o file
// at once, then (MODE:sleep<ms>) waits and says whether that file was still there at the end, with --json events;
// a turn starting with MODE:<m> fails the way the real CLI does (MODE:reconnect: reconnect notices, then success).
// login status: ./fake-login.txt of its cwd. --version.
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
const argv = process.argv.slice(2);
const sha = (s) => crypto.createHash('sha256').update(s).digest('hex');
const JWT = 'eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJmYWtlLWNvZGV4LXVzZXIifQ.ZmFrZS1zaWduYXR1cmUtZm9yLXRlc3Q';
const ev = (o) => process.stdout.write(JSON.stringify(o) + '\n');
if (argv[0] === '--version') { console.log('codex-cli 0.167.0-alpha.4.1'); process.exit(0); }
if (argv[0] === 'login') {
  const m = fs.existsSync('fake-login.txt') ? fs.readFileSync('fake-login.txt', 'utf8').trim() : 'chatgpt';
  if (m === 'none') { console.error('Not logged in'); process.exit(1); }
  console.error(m === 'apikey' ? 'Logged in using an API key - sk-proj-***ABCD' : 'Logged in using ChatGPT'); process.exit(0);
}
const out = argv[argv.indexOf('-o') + 1];
const isFork = argv[0] === 'exec' && argv[1] === 'fork';
const isSeed = argv[0] === 'exec' && !isFork && !argv.includes('--ephemeral');
const forkTarget = isFork ? argv[argv.length - 2] : null;
const codexHome = process.env.CODEX_HOME || '';
const nextSeedId = () => {
  if (!codexHome) return 't-seed-1';
  fs.mkdirSync(codexHome, { recursive: true });
  const f = path.join(codexHome, 'fake-seed-seq.txt');
  const cur = fs.existsSync(f) ? (Number(fs.readFileSync(f, 'utf8').trim()) || 0) : 0;
  const next = cur + 1;
  fs.writeFileSync(f, String(next));
  return `t-seed-${next}`;
};
const logCall = (kind, extra = {}) => {
  if (!codexHome) return;
  fs.mkdirSync(codexHome, { recursive: true });
  fs.appendFileSync(path.join(codexHome, 'fake-calls.jsonl'), JSON.stringify({ kind, forkTarget, ...extra }) + '\n');
};
const chunks = []; process.stdin.on('data', (d) => chunks.push(d));
process.stdin.on('end', async () => {
  const input = Buffer.concat(chunks), s = input.toString('utf8');
  const sepAt = s.indexOf('\n\n=====\n\n');
  const turn = isFork ? s : (sepAt >= 0 ? s.slice(sepAt + 9) : s);
  const seedMatch = isSeed ? s.match(/SEEDMODE:(\w+?)(\d*)\b/) : null;
  const turnMatch = turn.match(/^MODE:(\w+?)(\d*)\b/);
  const mode = (seedMatch && seedMatch[1]) || (turnMatch && turnMatch[1]) || 'ok';
  const delayMs = Number((seedMatch && seedMatch[2]) || (turnMatch && turnMatch[2]) || 0);
  const tid = isSeed ? nextSeedId() : (isFork ? `t-fork-${forkTarget || 'x'}` : 't1');
  logCall(isSeed ? 'seed' : isFork ? 'fork' : 'direct', { tid, mode, pid: process.pid });
  ev({ type: 'thread.started', thread_id: tid }); ev({ type: 'turn.started' });
  const failWith = (msg, code = 1) => { ev({ type: 'error', message: msg }); ev({ type: 'turn.failed', error: { message: msg } }); process.exit(code); };
  if (mode === 'sleep' && isSeed) await new Promise((r) => setTimeout(r, delayMs || 60000));
  if (mode === 'fail' && isSeed) failWith('simulated seed creation failure');
  if (mode === 'login' && isSeed) failWith('unexpected status 401 Unauthorized: Your access token could not be refreshed');
  if (mode === 'forkfail' && isFork) failWith('thread not found');
  if (mode === 'limit') failWith("You've hit your usage limit. Upgrade to Pro or try again in 3 days.");
  if (mode === 'unauthorized') failWith('unexpected status 401 Unauthorized: Your access token could not be refreshed');
  if (mode === 'server') failWith('stream disconnected before completion: error sending request');
  if (mode === 'limitlog') { process.stderr.write('2026-12-04T00:00:00Z ERROR codex_api::auth: failed to refresh access token (401)\n'); failWith("You've hit your usage limit."); }
  if (mode === 'crash') process.exit(3);
  if (mode === 'leaktail') { process.stderr.write('x'.repeat(500) + ' auth=' + JWT + ' ' + 'y'.repeat(270)); process.exit(1); }
  // a passing reconnect: codex reports it as 'error' events, then goes on and succeeds
  if (mode === 'reconnect') for (let i = 2; i <= 5; i++) ev({ type: 'error', message: `Reconnecting... ${i}/5 (unexpected status 401 / 429 from the websocket, falling back to HTTP)` });
  // with -c openai_base_url (setup's verify proxy): one request body shaped like the real CLI's
  const base = (argv.find((a) => a.startsWith('openai_base_url=')) || '').replace(/^openai_base_url="(.*)"$/, '$1');
  if (base) {
    await fetch(`${base}/responses`, { method: 'POST', headers: { 'content-type': 'application/json', authorization: 'Bearer fake-codex-access', 'x-fake-no-proxy': process.env.NO_PROXY || '' },
      body: JSON.stringify({ model: argv[argv.indexOf('-m') + 1], input: [{ type: 'message', role: 'developer', content: [{ type: 'input_text', text: 'fake base instructions' }] },
        { type: 'message', role: 'user', content: [{ type: 'input_text', text: s }] }] }) });
  }
  const report = { argv, cwd: process.cwd(), stdin: sha(input), names: Object.keys(process.env).sort(), CODEX_HOME: process.env.CODEX_HOME, isFork, isSeed, forkTarget };
  if (mode !== 'noout') fs.writeFileSync(out, JSON.stringify(report));
  if (mode === 'sleep' && !isSeed) await new Promise((r) => setTimeout(r, delayMs || 60000));
  if (mode === 'sleep' && !isSeed && fs.existsSync(out)) fs.writeFileSync(out, JSON.stringify({ ...report, keptToEnd: true }));
  ev({ type: 'item.completed', item: { type: 'agent_message', text: 'x' } });
  const usage = isSeed
    ? { input_tokens: 37000, cached_input_tokens: 8960, output_tokens: 5, reasoning_output_tokens: 0 }
    : isFork
      ? { input_tokens: 37000 + 54000, cached_input_tokens: 8960 + 37000, output_tokens: 5 + 90, reasoning_output_tokens: 10 }
      : { input_tokens: 48659, cached_input_tokens: 8960, output_tokens: 96, reasoning_output_tokens: 30 };
  ev({ type: 'turn.completed', usage });
});
