// A stand-in for the codex CLI (test/llm-cli.test.mjs, test/llm-index.test.mjs), run as node <this> <codex args>.
// exec: reads stdin, writes what it got (argv, sha256 of stdin, its environment's names and CODEX_HOME) to the -o file
// at once, then (MODE:sleep<ms>) waits and says whether that file was still there at the end, with --json events;
// a turn starting with MODE:<m> fails the way the real CLI does (MODE:reconnect: reconnect notices, then success).
// login status: ./fake-login.txt of its cwd. --version.
import fs from 'node:fs';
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
const chunks = []; process.stdin.on('data', (d) => chunks.push(d));
process.stdin.on('end', async () => {
  const input = Buffer.concat(chunks), s = input.toString('utf8');
  const turn = s.slice(s.indexOf('\n\n=====\n\n') + 9), mode = (turn.match(/^MODE:(\w+?)(\d*)\b/) || [])[1] || 'ok';
  ev({ type: 'thread.started', thread_id: 't1' }); ev({ type: 'turn.started' });
  const failWith = (msg, code = 1) => { ev({ type: 'error', message: msg }); ev({ type: 'turn.failed', error: { message: msg } }); process.exit(code); };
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
  const report = { argv, cwd: process.cwd(), stdin: sha(input), names: Object.keys(process.env).sort(), CODEX_HOME: process.env.CODEX_HOME };
  if (mode !== 'noout') fs.writeFileSync(out, JSON.stringify(report));
  if (mode === 'sleep') await new Promise((r) => setTimeout(r, Number((turn.match(/^MODE:sleep(\d+)/) || [])[1]) || 60000));
  if (mode === 'sleep' && fs.existsSync(out)) fs.writeFileSync(out, JSON.stringify({ ...report, keptToEnd: true }));
  ev({ type: 'item.completed', item: { type: 'agent_message', text: 'x' } });
  ev({ type: 'turn.completed', usage: { input_tokens: 48659, cached_input_tokens: 8960, output_tokens: 96, reasoning_output_tokens: 30 } });
});
