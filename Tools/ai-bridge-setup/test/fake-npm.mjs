// A stand-in for npm (test/init.test.mjs), run as node <this> ci …: records its arguments and PATH in ./fake-npm.json
// and lays out node_modules like the pinned packages, by ./fake-npm-mode.txt: ok (a real-sized claude.exe), shell
// (npm's small placeholder; install.cjs links the real one), noinstall (placeholder, install.cjs does nothing), fail.
import fs from 'node:fs';
import path from 'node:path';
const mode = fs.existsSync('fake-npm-mode.txt') ? fs.readFileSync('fake-npm-mode.txt', 'utf8').trim() : 'ok';
fs.writeFileSync('fake-npm.json', JSON.stringify({ argv: process.argv.slice(2), PATH: process.env.PATH, npm_config: Object.keys(process.env).filter((k) => /^npm_config/i.test(k)) }));
if (mode === 'fail') { process.stderr.write('npm error code E404\nnpm error 404 Not Found\n'); process.exit(1); }
const big = (f) => { fs.mkdirSync(path.dirname(f), { recursive: true }); try { fs.linkSync(process.execPath, f); } catch { fs.copyFileSync(process.execPath, f); } };
const cc = path.join('node_modules', '@anthropic-ai', 'claude-code');
fs.mkdirSync(path.join(cc, 'bin'), { recursive: true });
if (mode === 'ok') big(path.join(cc, 'bin', 'claude.exe'));
else fs.writeFileSync(path.join(cc, 'bin', 'claude.exe'), 'echo claude native binary not installed'.padEnd(500));
fs.writeFileSync(path.join(cc, 'install.cjs'), mode === 'shell'
  ? `const fs = require('fs'), path = require('path'); const f = path.join(__dirname, 'bin', 'claude.exe'); fs.rmSync(f); fs.linkSync(process.execPath, f); fs.writeFileSync(path.join(__dirname, 'install-path.txt'), process.env.PATH);`
  : '');
big(path.join('node_modules', '@openai', 'codex-win32-x64', 'vendor', 'x86_64-pc-windows-msvc', 'bin', 'codex.exe'));
for (const p of ['@anthropic-ai/sdk', 'openai']) {
  const d = path.join('node_modules', ...p.split('/')); fs.mkdirSync(d, { recursive: true });
  fs.writeFileSync(path.join(d, 'package.json'), JSON.stringify({ name: p, version: '0.0.0-fake', main: 'index.js' }));
  fs.writeFileSync(path.join(d, 'index.js'), 'class C { static APIError = class extends Error {} } module.exports = C; module.exports.default = C;');
}
process.stderr.write('npm warn install-scripts 1 package has install scripts not yet covered by allowScripts\n');
