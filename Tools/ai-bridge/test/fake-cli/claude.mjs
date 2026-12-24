// A stand-in for the claude CLI (test/llm-cli.test.mjs, test/llm-index.test.mjs), run as node <this> <claude args>.
// -p: reads the --system-prompt-file and stdin and answers what it got (argv, sha256 of both, its environment's
// names and the values the layer sets, a sha256 of the token) as the json result; a turn starting with MODE:<m>
// fails or waits the way the real CLI would (leaktail / leaksleep: the token on stderr where the layer cuts).
// auth status: the answer in ./fake-auth.json of its cwd. --version.
import fs from 'node:fs';
import crypto from 'node:crypto';
const argv = process.argv.slice(2);
const sha = (s) => crypto.createHash('sha256').update(s).digest('hex');
if (argv[0] === '--version') { console.log('2.1.335 (Claude Code)'); process.exit(0); }
if (argv[0] === 'auth') { process.stdout.write(fs.existsSync('fake-auth.json') ? fs.readFileSync('fake-auth.json', 'utf8') : '{"loggedIn":true,"authMethod":"oauth_token"}'); process.exit(0); }
const sys = fs.readFileSync(argv[argv.indexOf('--system-prompt-file') + 1]);
const chunks = []; process.stdin.on('data', (d) => chunks.push(d));
process.stdin.on('end', async () => {
  const turn = Buffer.concat(chunks), mode = (turn.toString('utf8').match(/^MODE:(\w+?)(\d*)\b/) || [])[1] || 'ok';
  const e = process.env;
  const fail = (result, code = 1) => { process.stdout.write(JSON.stringify({ type: 'result', subtype: 'success', is_error: true, result })); process.exit(code); };
  if (mode === 'sleep') { const t = Number((turn.toString().match(/^MODE:sleep(\d+)/) || [])[1]) || 60000; await new Promise((r) => setTimeout(r, t)); }
  if (mode === 'expired') fail('Failed to authenticate. API Error: 401 {"error":{"message":"OAuth token has expired."}}');
  if (mode === 'limit') fail('Claude AI usage limit reached|1733300000');
  if (mode === 'overloaded') fail('API Error: 529 {"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}');
  if (mode === 'leak') fail(`API Error: 400 bad request for token ${e.CLAUDE_CODE_OAUTH_TOKEN}`);
  if (mode === 'nojson') { process.stdout.write('boom'); process.exit(2); }
  // the token on stderr where the layer cuts its tail (290 of a failure, 600 of a time-out)
  if (mode === 'leaktail') { process.stderr.write('x'.repeat(500) + ' token=' + e.CLAUDE_CODE_OAUTH_TOKEN + ' ' + 'y'.repeat(260)); process.exit(1); }
  if (mode === 'leaksleep') { process.stderr.write('x'.repeat(500) + ' token=' + e.CLAUDE_CODE_OAUTH_TOKEN + ' ' + 'y'.repeat(580)); await new Promise((r) => setTimeout(r, 60000)); }
  // with ANTHROPIC_BASE_URL (setup's verify proxy): one request body shaped like the real CLI's
  if (e.ANTHROPIC_BASE_URL) {
    await fetch(`${e.ANTHROPIC_BASE_URL}/v1/messages`, { method: 'POST', headers: { 'content-type': 'application/json', authorization: `Bearer ${e.CLAUDE_CODE_OAUTH_TOKEN}`, 'x-fake-no-proxy': e.NO_PROXY || '' },
      body: JSON.stringify({ model: argv[argv.indexOf('--model') + 1], metadata: { user_id: '{}' },
        system: [{ type: 'text', text: 'x-anthropic-billing-header: cc_version=fake' }, { type: 'text', text: 'You are a Claude agent (fake).' }, { type: 'text', text: sys.toString('utf8') }],
        messages: [{ role: 'user', content: [{ type: 'text', text: turn.toString('utf8') }, { type: 'text', text: '# Environment\nfake' }] }] }) });
  }
  const report = {
    argv, cwd: process.cwd(), sys: sha(sys), turn: sha(turn), names: Object.keys(e).sort(),
    CLAUDE_CONFIG_DIR: e.CLAUDE_CONFIG_DIR, TTL: e.CLAUDE_CODE_PROMPT_CACHE_TTL, DISABLE_UPDATES: e.DISABLE_UPDATES,
    token: e.CLAUDE_CODE_OAUTH_TOKEN ? sha(e.CLAUDE_CODE_OAUTH_TOKEN) : null,
  };
  const resumeIdx = argv.indexOf('--resume');
  const sid = !argv.includes('--no-session-persistence')
    ? { session_id: resumeIdx >= 0 && argv[resumeIdx + 1] ? argv[resumeIdx + 1] : 'fake-sess-1' }
    : {};
  process.stdout.write(JSON.stringify({ type: 'result', subtype: 'success', is_error: false, result: mode === 'empty' ? '' : JSON.stringify(report),
    ...sid,
    usage: { input_tokens: 12, cache_read_input_tokens: 40789, cache_creation_input_tokens: 25824, output_tokens: 80 }, total_cost_usd: 0.059, duration_api_ms: 2918 }));
});
