// llm/secrets.mjs with fake secrets in a temporary AI_BRIDGE_HOME (the user's %LOCALAPPDATA%\CoreKeeperAIBridge is never
// read or written; the test checks it is unchanged): the DPAPI round trip through PowerShell (Windows only; a Korean
// field included), no plain text in secrets.dat, putSecret / dropSecret keep the others, secretStatus shows no value,
// error texts (broken file, bad name, missing PowerShell) carry no value, redact() masks stored values and key shapes,
// and the fake values appear 0 times in everything this test printed.
// Run: node test/llm-secrets.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'llm-secrets-test-'));
// the temporary folder goes even when the run stops early (a failed check that throws, Ctrl+C)
process.on('exit', () => { try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* */ } });
process.once('SIGINT', () => process.exit(130));
process.env.AI_BRIDGE_HOME = T;
const S = await import('../llm/secrets.mjs');
const H = await import('../llm/home.mjs');

const printed = [];
const write0 = process.stdout.write.bind(process.stdout);
process.stdout.write = (chunk, ...rest) => { printed.push(String(chunk)); return write0(chunk, ...rest); };
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const caught = async (f) => { try { await f(); return null; } catch (e) { return e; } };

const TOKEN = 'sk-ant-oat01-FAKEtoken_secrets_test_0123456789abcdefABCDEF';
const AKEY = 'sk-ant-api03-FAKEkey-한글칸-secrets-test-9876543210';
const OKEY = 'sk-proj-FAKEopenai_secrets_test_00000000000000000000';
const CELERIS = 'celeris-FAKE-한글-값-31337';
const FAKES = [TOKEN, AKEY, OKEY, CELERIS];

// the user's real store, to check it is untouched
const realHome = path.join(process.env.LOCALAPPDATA || path.join(os.homedir(), 'AppData', 'Local'), 'CoreKeeperAIBridge');
const snap = (d) => (fs.existsSync(d) ? fs.readdirSync(d).map((f) => { const s = fs.statSync(path.join(d, f)); return `${f}:${s.size}:${s.mtimeMs}`; }).sort().join('|') : 'absent');
const realBefore = snap(realHome);

// ---------------------------------------------------------------- home
ok(H.bridgeHome() === T, 'bridgeHome() = AI_BRIDGE_HOME (the temporary folder)');
ok(H.bridgeHome({ LOCALAPPDATA: 'C:\\L' }) === path.join('C:\\L', 'CoreKeeperAIBridge'), 'bridgeHome without AI_BRIDGE_HOME = %LOCALAPPDATA%\\CoreKeeperAIBridge');
ok(S.secretsFile(T) === path.join(T, 'secrets.dat'), 'secretsFile = <home>\\secrets.dat');

// ---------------------------------------------------------------- redact (no DPAPI)
{
  const r = S.redact(`token ${TOKEN} and ${AKEY} / ${CELERIS}`, [TOKEN, AKEY, CELERIS]);
  ok(!FAKES.some((v) => r.includes(v)) && (r.match(/\[redacted\]/g) || []).length === 3, 'redact: stored values masked', r);
  const shapes = S.redact('a sk-ant-api03-abcdefghijklmnop b sk-proj-abcdefghijklmnopqrstuvwx c sk-abcdefghijklmnopqrstuvwxyz d Authorization: Bearer eyJhbGciOi.xyz', []);
  ok(!/sk-ant-api03-abc|sk-proj-abc|sk-abcdef|eyJhbG/.test(shapes) && shapes.includes('Bearer [redacted]'), 'redact: key shapes and Bearer tokens masked without stored values', shapes);
  ok(S.redact('짧은 sk-ant- 글 sk-12', []) === '짧은 sk-ant- 글 sk-12', 'redact: text that only looks a little like a key is kept');
  ok(S.redact('auth=eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJmYWtlLXVzZXIifQ.ZmFrZS1zaWduYXR1cmU y', []) === 'auth=[redacted] y', 'redact: a JWT without Bearer masked');
  ok(S.redact(undefined) === undefined && S.redact(null) === null && S.redact(5) === 5, 'redact: non-strings come back as they are');
  const rd = S.redactorOf({ claude_token: { value: TOKEN, saved: '2026-12-04' }, celeris_key: { value: CELERIS } });
  ok(rd(`x ${CELERIS} y ${TOKEN}`) === 'x [redacted] y [redacted]', 'redactorOf: masks the values of a store object');
  const st = S.secretStatus({ claude_token: { value: TOKEN, saved: '2026-12-04' }, openai_key: { value: OKEY, saved: '2026-12-01' } });
  const sts = JSON.stringify(st);
  ok(!FAKES.some((v) => sts.includes(v)) && st.claude_token.has && st.claude_token.saved === '2026-12-04' && !st.anthropic_key.has && !st.celeris_key.has, 'secretStatus: has / saved only, never a value', sts);
}

// ---------------------------------------------------------------- the store (Windows: DPAPI through PowerShell)
if (process.platform !== 'win32') {
  console.log('  SKIPPED: DPAPI round trip (not Windows)');
} else {
  ok(JSON.stringify(await S.readSecrets(T)) === '{}', 'no secrets.dat: {}');
  const t0 = Date.now();
  await S.putSecret(T, 'claude_token', TOKEN, { saved: '2026-12-04' });
  await S.putSecret(T, 'anthropic_key', AKEY, { saved: '2026-12-03' });
  await S.putSecret(T, 'celeris_key', CELERIS);
  const data = await S.readSecrets(T);
  ok(S.secretValue(data, 'claude_token') === TOKEN && S.secretValue(data, 'anthropic_key') === AKEY && S.secretValue(data, 'celeris_key') === CELERIS,
    `DPAPI round trip: three values back as they were, Korean included (${Date.now() - t0} ms for 3 writes + reads)`);
  ok(data.claude_token.saved === '2026-12-04' && /^\d{4}-\d{2}-\d{2}$/.test(data.celeris_key.saved), 'saved days kept / today by default');
  const raw = fs.readFileSync(S.secretsFile(T));
  const plainHits = [...FAKES, 'claude_token', 'anthropic_key', '한글', 'FAKE'].filter((v) => raw.includes(Buffer.from(v, 'utf8')) || raw.toString('latin1').includes(Buffer.from(v, 'utf8').toString('base64').slice(0, 16)));
  ok(plainHits.length === 0, 'secrets.dat: no value, name or base64 of one in the file', plainHits.join(','));
  ok(/^[A-Za-z0-9+/]+={0,2}$/.test(raw.toString('ascii')), 'secrets.dat: one base64 line');
  ok(fs.readdirSync(T).filter((f) => f.endsWith('.tmp')).length === 0, 'no side file left');

  ok(await S.dropSecret(T, 'anthropic_key') === true && await S.dropSecret(T, 'anthropic_key') === false, 'dropSecret: true once, then false');
  const after = await S.readSecrets(T);
  ok(!after.anthropic_key && S.secretValue(after, 'claude_token') === TOKEN && S.secretValue(after, 'celeris_key') === CELERIS, 'dropSecret keeps the others');

  const errs = [];
  errs.push(await caught(() => S.putSecret(T, 'bad_name', TOKEN)));
  errs.push(await caught(() => S.putSecret(T, 'openai_key', '')));
  const T2 = fs.mkdtempSync(path.join(os.tmpdir(), 'llm-secrets-broken-'));
  fs.writeFileSync(S.secretsFile(T2), Buffer.from(`not dpapi ${TOKEN}`).toString('base64'));
  errs.push(await caught(() => S.readSecrets(T2)));
  errs.push(await caught(() => S.writeSecrets(T2, { claude_token: { value: TOKEN } }, { exe: path.join(T2, 'no-powershell.exe') })));
  const protectedOther = await S.dpapi('Protect', Buffer.from('[1,2]', 'utf8'));
  fs.writeFileSync(S.secretsFile(T2), protectedOther.toString('base64'));
  errs.push(await caught(() => S.readSecrets(T2)));
  fs.rmSync(T2, { recursive: true, force: true });
  ok(errs.every((e) => e instanceof Error), 'bad name, empty value, broken file, missing PowerShell, non-object content: all throw', errs.map((e) => e && e.message).join(' | '));
  const texts = errs.map((e) => `${e?.message} ${e?.stack}`).join('\n');
  ok(!FAKES.some((v) => texts.includes(v)) && !texts.includes(Buffer.from(TOKEN).toString('base64').slice(0, 20)), 'error texts and stacks: no value, no base64 of one');
  ok(/CryptographicException/.test(errs[2]?.message || ''), 'broken file: the error names the exception type', errs[2]?.message);
  console.log(`  errors: ${errs.map((e) => e.message).join(' | ')}`);
}

ok(snap(realHome) === realBefore, `the user's ${realHome} is unchanged (${realBefore === 'absent' ? 'absent' : 'same files, sizes, times'})`);
fs.rmSync(T, { recursive: true, force: true });
const out = printed.join('');
ok(!FAKES.some((v) => out.includes(v)), 'all printed output: the fake secrets 0 times');
process.stdout.write = write0;
console.log(fails ? `${fails}/${checks} FAILED` : `LLM SECRETS: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
