import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { TAR_BIN, verifyBridgeDir, verifyModDir } from '../pack.mjs';

const release = path.resolve(import.meta.dirname, '..');
const meta = JSON.parse(fs.readFileSync(path.join(release, 'release.json'), 'utf8'));
const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'ck pack test-'));
let checks = 0;
function check(value) { assert.ok(value); checks++; }
function rejects(fn, pattern) { assert.throws(fn, pattern); checks++; }
function put(dir, file, text) {
  const target = path.join(dir, file);
  fs.mkdirSync(path.dirname(target), { recursive: true });
  fs.writeFileSync(target, text);
  return target;
}
function run(out, ...args) {
  const log = execFileSync(process.execPath, [path.join(release, 'pack.mjs'), '--out', out, ...args], { encoding: 'utf8' });
  check(log.includes('setup.mjs help OK'));
  const lines = fs.readFileSync(path.join(out, 'SHA256SUMS.txt'), 'utf8').trim().split(/\r?\n/);
  check(lines.length === (args.includes('--bridge-only') ? 1 : 2));
  for (const line of lines) {
    const [hash, name] = line.split('  ');
    check(hash === createHash('sha256').update(fs.readFileSync(path.join(out, name))).digest('hex'));
  }
}
function extract(out, name, folder) {
  const dir = path.join(temp, folder);
  fs.mkdirSync(dir);
  execFileSync(TAR_BIN, ['-x', '-f', path.join(out, name), '-C', dir]);
  return dir;
}

try {
  const single = path.join(temp, 'single');
  run(single, '--bridge-only');
  const bridge = extract(single, meta.packagePrefix + '-bridge-' + meta.version + '-win-x64.zip', 'bridge');
  verifyBridgeDir(bridge);
  for (const file of ['LICENSE', 'Tools/knowledge/kg.mjs', 'Tools/ai-bridge/lastjoin.mjs', 'Tools/ai-bridge/llm/defaults.json',
    'Tools/ai-bridge/hub.mjs', 'Tools/ai-bridge/hub-store.mjs', 'Tools/ai-bridge/hub-brief.md',
    'Tools/ai-bridge-setup/setup/kg-build.mjs', 'Tools/ai-bridge-setup/setup/port-cmd.mjs'])
    check(fs.existsSync(path.join(bridge, file)));
  for (const excluded of ['Tools/knowledge/names-extra.json', 'Tools/knowledge/README.md', 'Tools/knowledge/gear-words.mjs',
    'Tools/ai-bridge/README.md', 'Tools/ai-bridge-setup/CLI-UPGRADE-CHECKLIST.md',
    'Tools/ai-bridge-setup/verify.mjs', 'Tools/ai-bridge-setup/setup/proxy.mjs'])
    check(!fs.existsSync(path.join(bridge, excluded)));
  for (const file of ['logs/a.log', 'Tools/ai-bridge/install-mark.json', 'secrets.dat', 'Tools/knowledge/data/a.json', 'Tools/knowledge/names-extra.json']) {
    const injected = put(bridge, file, '');
    rejects(() => verifyBridgeDir(bridge), /Forbidden path/);
    fs.unlinkSync(injected);
  }
  const doc = path.join(bridge, 'Tools/ai-bridge-setup/INSTALL.md');
  const original = fs.readFileSync(doc);
  for (const leak of ['C:/Users/alice', 'C:\\Users\\alice', 'https://github.com/wronguser/corekeeper-ai-companions',
    'git@github.com:wronguser/corekeeper-ai-companions.git', 'https://raw.githubusercontent.com/wronguser/corekeeper-ai-companions/main/README.md',
    'ai-chatroom', 'sk-ant-' + 'a'.repeat(20),
    'sk-proj-' + 'a'.repeat(20), 'sk-' + 'a'.repeat(20), 'AIza' + 'a'.repeat(20), 'Bearer ' + 'a'.repeat(20)]) {
    fs.writeFileSync(doc, leak);
    rejects(() => verifyBridgeDir(bridge), /Potential leak/);
  }
  fs.writeFileSync(doc, Buffer.from([0x61, 0x00, 0x62]));
  rejects(() => verifyBridgeDir(bridge), /Binary\/NUL/);
  fs.writeFileSync(doc, original);
  fs.unlinkSync(path.join(bridge, 'Tools/ai-bridge/lastjoin.mjs'));
  rejects(() => verifyBridgeDir(bridge), /Missing import.*lastjoin/);

  const built = path.join(temp, 'built');
  const manifest = {
    name: meta.modId, displayName: meta.displayName, skipSafetyChecks: true,
    files: [{ path: 'Scripts/Core/Fake.cs', guid: '' }, { path: 'Scripts/Generated/Gen.g.cs', guid: '' }],
  };
  put(built, 'ModManifest.json', JSON.stringify(manifest));
  put(built, 'Scripts/Core/Fake.cs', 'public class Fake {}');
  put(built, 'Scripts/Generated/Gen.g.cs', '#line 1 "C:/Dev/CoreKeeperModSDK/Temp/GeneratedCode/Gen.cs"\npublic class Gen {}');
  for (const file of ['install-mark.json', 'Scripts/a.meta', 'Scripts/a.pdb', 'Scripts/a.bak', 'Scripts/a.on', 'Scripts/a.off'])
    put(built, file, 'excluded');
  const both = path.join(temp, 'both');
  run(both, '--mod-dir', built);
  const mod = extract(both, meta.packagePrefix + '-mod-' + meta.version + '.zip', 'mod');
  verifyModDir(mod, meta);
  check(fs.existsSync(path.join(mod, 'LICENSE')));
  check(fs.existsSync(path.join(mod, 'Scripts/Core/Fake.cs')));
  check(fs.existsSync(path.join(mod, 'Tools/ai-bridge/bridge.mjs')));
  check(fs.existsSync(path.join(mod, 'Tools/ai-bridge-setup/setup.cmd')));
  check(fs.existsSync(path.join(mod, 'Tools/ai-bridge-setup/start-bridge.cmd')));
  check(fs.readFileSync(path.join(mod, 'Scripts/Generated/Gen.g.cs'), 'utf8').includes('#line 1 "Temp/GeneratedCode/Gen.cs"'));
  const mark = put(mod, 'install-mark.json', '{}');
  rejects(() => verifyModDir(mod, meta), /Forbidden path/);
  fs.unlinkSync(mark);
  // Extra unregistered .cs file fails bidirectional manifest.files check
  const extraCs = put(mod, 'Scripts/Core/Extra.cs', 'public class Extra {}');
  rejects(() => verifyModDir(mod, meta), /Unexpected file/);
  fs.unlinkSync(extraCs);
  // Missing file listed in manifest.files fails
  put(mod, 'ModManifest.json', JSON.stringify({ ...manifest, files: [...manifest.files, { path: 'Scripts/Core/Missing.cs', guid: '' }] }));
  rejects(() => verifyModDir(mod, meta), /Missing file/);
  // Empty / missing manifest.files fails
  put(mod, 'ModManifest.json', JSON.stringify({ ...manifest, files: [] }));
  rejects(() => verifyModDir(mod, meta), /Missing manifest files/);
  // Non-whitelisted entry in manifest.files fails
  put(mod, 'ModManifest.json', JSON.stringify({ ...manifest, files: [{ path: 'README.txt', guid: '' }] }));
  rejects(() => verifyModDir(mod, meta), /Invalid manifest file entry/);
  for (const [key, value, pattern] of [['displayName', 'wrong', /displayName/], ['name', 'wrong', /mod name/],
    ['skipSafetyChecks', false, /skipSafetyChecks/]]) {
    put(mod, 'ModManifest.json', JSON.stringify({ ...manifest, [key]: value }));
    rejects(() => verifyModDir(mod, meta), pattern);
  }
} finally {
  fs.rmSync(temp, { recursive: true, force: true });
}
console.log('RELEASE PACK: ALL ' + checks + ' CHECKS OK');
