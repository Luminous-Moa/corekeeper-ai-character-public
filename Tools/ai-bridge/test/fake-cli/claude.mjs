// A stand-in for the claude CLI (test/llm-cli.test.mjs, test/llm-index.test.mjs), run as node <this> <claude args>.
// -p: reads the --system-prompt-file and stdin and answers what it got (argv, sha256 of both, its environment's
// names and the values the layer sets) as the json result; a turn starting with MODE:<m> fails or waits the way
// the real CLI would (leaktail / leaksleep: an sk-ant-shaped token on stderr where the layer cuts).
// auth status: the answer in ./fake-auth.json of its cwd. auth logout: records run in ./fake-logout-ran.json. --version.
import fs from 'node:fs';
import crypto from 'node:crypto';
const argv = process.argv.slice(2);
const sha = (s) => crypto.createHash('sha256').update(s).digest('hex');
const FAKE_LEAK = 'sk-ant-oat01-FAKEcli_test_token_0123456789abcdefABCDEF';
if (argv[0] === '--version') { console.log('2.1.335 (Claude Code)'); process.exit(0); }
if (argv[0] === 'auth' && argv[1] === 'logout') {
  if (fs.existsSync('fake-logout-fail.txt')) {
    process.stderr.write(fs.readFileSync('fake-logout-fail.txt', 'utf8'));
    process.exit(1);
  }
  fs.writeFileSync('fake-logout-ran.json', JSON.stringify({
    CLAUDE_CONFIG_DIR: process.env.CLAUDE_CONFIG_DIR,
    DISABLE_UPDATES: process.env.DISABLE_UPDATES,
    names: Object.keys(process.env).sort(),
  }));
  process.stdout.write('Successfully logged out from your Anthropic account.\n');
  process.exit(0);
}
if (argv[0] === 'auth') {
  const raw = fs.existsSync('fake-auth.json') ? fs.readFileSync('fake-auth.json', 'utf8') : '{"loggedIn":true,"authMethod":"claude.ai"}';
  process.stdout.write(raw);
  let j = null; try { j = JSON.parse(raw); } catch { /* */ }
  process.exit(j?.loggedIn === true ? 0 : 1);
}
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
  if (mode === 'leak') fail(`API Error: 400 bad request for token ${FAKE_LEAK}`);
  if (mode === 'nojson') { process.stdout.write('boom'); process.exit(2); }
  // a token-shaped string on stderr where the layer cuts its tail (290 of a failure, 600 of a time-out)
  if (mode === 'leaktail') { process.stderr.write('x'.repeat(500) + ' token=' + FAKE_LEAK + ' ' + 'y'.repeat(260)); process.exit(1); }
  if (mode === 'leaksleep') { process.stderr.write('x'.repeat(500) + ' token=' + FAKE_LEAK + ' ' + 'y'.repeat(580)); await new Promise((r) => setTimeout(r, 60000)); }
  const report = {
    argv, cwd: process.cwd(), sys: sha(sys), turn: sha(turn), names: Object.keys(e).sort(),
    CLAUDE_CONFIG_DIR: e.CLAUDE_CONFIG_DIR, TTL: e.CLAUDE_CODE_PROMPT_CACHE_TTL, DISABLE_UPDATES: e.DISABLE_UPDATES,
  };
  const resumeIdx = argv.indexOf('--resume');
  const sid = !argv.includes('--no-session-persistence')
    ? { session_id: resumeIdx >= 0 && argv[resumeIdx + 1] ? argv[resumeIdx + 1] : 'fake-sess-1' }
    : {};
  process.stdout.write(JSON.stringify({ type: 'result', subtype: 'success', is_error: false, result: mode === 'empty' ? '' : JSON.stringify(report),
    ...sid,
    usage: { input_tokens: 12, cache_read_input_tokens: 40789, cache_creation_input_tokens: 25824, output_tokens: 80 }, total_cost_usd: 0.059, duration_api_ms: 2918 }));
});
