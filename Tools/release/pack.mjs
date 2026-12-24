import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { parseArgs } from 'node:util';
import { pathToFileURL } from 'node:url';

export const TAR_BIN = process.platform === 'win32' ? path.join(process.env.SystemRoot || 'C:\\Windows', 'System32', 'tar.exe') : 'tar';
const root = path.resolve(import.meta.dirname, '../..');
const read = file => fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, '');
const meta = JSON.parse(read(path.join(import.meta.dirname, 'release.json')));
const bridge = 'Tools/ai-bridge';
const setup = 'Tools/ai-bridge-setup';
const knowledge = 'Tools/knowledge';
const entries = [bridge + '/bridge.mjs', setup + '/setup.mjs', setup + '/verify.mjs',
  knowledge + '/build.mjs', knowledge + '/memcatalog.mjs', knowledge + '/names-extra.mjs'];
const forbidden = /(?:^|\/)(?:logs|test|node_modules|knowledge\/data|\.git|\.head)\/|(?:^|\/)names-extra\.json$|(?:secrets\.dat|auth\.json|config\.json|install-mark\.json|\.(?:on|off)|\.test\.mjs)$/i;
const leak = /C:[\\/]+Users[\\/]+[^\\/\s"'<>|]+|github\.com[:/]+(?!Luminous-Moa[\\/])[^\\/\s"'<>|]+[\\/]+corekeeper-ai-(?:companions|character-public)|raw\.githubusercontent\.com[\\/]+(?!Luminous-Moa[\\/])[^\\/\s"'<>|]+[\\/]+corekeeper-ai-(?:companions|character-public)|ai-chatroom|sk-(?:ant-|proj-)?[A-Za-z0-9_-]{20,}|AIza[0-9A-Za-z_-]{20,}|Bearer\s+[A-Za-z0-9._-]{20,}/i;

function checkPath(file) {
  if (forbidden.test(file)) throw Error('Forbidden path: ' + file);
}

// Follow literal relative imports, including re-exports and lazy module loads.
function dependencies(dir) {
  const files = new Set(entries);
  const imports = /\b(?:from\s*|import\s*(?:\(\s*)?|new\s+URL\(\s*)['"](\.\.?\/[^'"]+\.(?:mjs|json))['"]/g;
  for (const file of files) {
    checkPath(file);
    const full = path.join(dir, file);
    if (!fs.existsSync(full)) throw Error('Missing import: ' + file);
    if (!file.endsWith('.mjs')) continue;
    for (const [, spec] of read(full).matchAll(imports)) {
      const target = path.posix.join(path.posix.dirname(file), spec);
      if (![bridge, setup, knowledge].some(base => target.startsWith(base + '/')) || target.includes('\\'))
        throw Error('Outside package: ' + spec);
      files.add(target);
    }
  }
  return files;
}

export function collectBridgeFiles(dir) {
  const files = dependencies(dir);
  function include(base, names) {
    for (const name of names.split(/\s+/)) files.add(base + '/' + name);
  }
  include(bridge, 'brief.md brief-select.md brief-slim.md brief-sections.json biome-ko.json role-check-list.md select-bridge.json strategy-brief.md llm/defaults.json');
  include(setup, 'INSTALL.md package.json package-lock.json setup.cmd setup.mjs start-bridge.cmd tested-versions.json verify.mjs');
  for (const name of fs.readdirSync(path.join(dir, setup, 'setup')))
    if (name.endsWith('.mjs')) files.add(setup + '/setup/' + name);
  include(knowledge, 'build.mjs assets.mjs facts-lines.mjs facts-rules.mjs facts-source.mjs kg.mjs memcatalog.mjs rules.json');
  files.add('Tools/release/release.json');
  files.add('LICENSE');
  return [...files].sort();
}

function walk(dir, prefix = '') {
  const files = [];
  for (const entry of fs.readdirSync(path.join(dir, prefix), { withFileTypes: true })) {
    const file = prefix + entry.name;
    if (entry.isDirectory()) files.push(...walk(dir, file + '/'));
    else if (entry.isFile()) files.push(file);
    else throw Error('Unexpected link: ' + file);
  }
  return files;
}

export function collectModFiles(dir) {
  const scripts = walk(dir, 'Scripts/').filter(file => file.endsWith('.cs') && !forbidden.test(file));
  if (!scripts.length) throw Error('Missing Scripts/*.cs');
  return ['LICENSE', 'ModManifest.json', ...scripts].sort();
}

function scan(dir) {
  const files = walk(dir);
  for (const file of files) {
    checkPath(file);
    const buf = fs.readFileSync(path.join(dir, file));
    if (buf.includes(0)) throw Error('Binary/NUL file not allowed: ' + file);
    if (leak.test(buf.toString('utf8').replace(/^\uFEFF/, ''))) throw Error('Potential leak: ' + file);
  }
  return files.sort();
}

function checkFiles(actual, expected) {
  const allowed = new Set(expected);
  for (const file of actual) if (!allowed.delete(file)) throw Error('Unexpected file: ' + file);
  if (allowed.size) throw Error('Missing file: ' + [...allowed][0]);
}

export function verifyBridgeDir(dir) {
  const files = scan(dir);
  checkFiles(files, collectBridgeFiles(dir));
}

export function verifyModDir(dir, release = meta) {
  const files = scan(dir);
  const manifest = JSON.parse(read(path.join(dir, 'ModManifest.json')));
  if (manifest.skipSafetyChecks !== true) throw Error('Invalid skipSafetyChecks');
  if (manifest.displayName !== release.displayName) throw Error('Invalid displayName');
  if (manifest.name !== release.modId) throw Error('Invalid mod name');
  if (!Array.isArray(manifest.files) || !manifest.files.length) throw Error('Missing manifest files');
  const expected = new Set(['LICENSE', 'ModManifest.json']);
  for (const entry of manifest.files) {
    const p = typeof entry?.path === 'string' ? entry.path.replace(/\\/g, '/') : '';
    if (!p || !p.startsWith('Scripts/') || !p.endsWith('.cs') || p.includes('..') || expected.has(p))
      throw Error('Invalid manifest file entry: ' + p);
    checkPath(p);
    expected.add(p);
  }
  for (const bf of collectBridgeFiles(dir)) expected.add(bf);
  checkFiles(files, [...expected].sort());
}

const licenseFile = path.join(import.meta.dirname, 'LICENSE');

function stageFile(kind, source, file, dest, bridgeRoot = null) {
  fs.mkdirSync(path.dirname(dest), { recursive: true });
  if (file === 'LICENSE') {
    fs.copyFileSync(licenseFile, dest);
    return;
  }
  const base = kind === 'mod' && file.startsWith('Tools/') && bridgeRoot ? bridgeRoot : source;
  const srcPath = path.join(base, file);
  if (kind === 'mod' && file.startsWith('Scripts/Generated/') && file.endsWith('.g.cs')) {
    const text = fs.readFileSync(srcPath, 'utf8').replace(/(#line\s+\d+\s+")[A-Za-z]:[\\/][^"]*[\\/](Temp[\\/][^"]+")/g, '$1$2');
    fs.writeFileSync(dest, text, 'utf8');
    return;
  }
  fs.copyFileSync(srcPath, dest);
}

function pack(temp, kind, source, files, verify, bridgeRoot = null) {
  const stage = path.join(temp, kind);
  const unpacked = stage + '-unpacked';
  for (const file of files) {
    checkPath(file);
    stageFile(kind, source, file, path.join(stage, file), bridgeRoot);
  }
  verify(stage);
  const name = [meta.packagePrefix, kind, meta.version, ...(kind === 'bridge' ? ['win-x64'] : [])].join('-') + '.zip';
  const zip = path.join(temp, name);
  execFileSync(TAR_BIN, ['-a', '-c', '-f', zip, '-C', stage, '.']);
  fs.mkdirSync(unpacked);
  execFileSync(TAR_BIN, ['-x', '-f', zip, '-C', unpacked]);
  verify(unpacked);
  checkFiles(walk(unpacked), files);
  if (kind === 'bridge' || kind === 'mod') {
    const help = execFileSync(process.execPath, [path.join(unpacked, setup, 'setup.mjs'), 'help'], { cwd: unpacked, encoding: 'utf8' });
    if (!help.includes('setup.cmd port') || !help.includes('setup.cmd kg-build')) throw Error('Incomplete setup help');
    console.log(kind, 'setup.mjs help OK');
  }
  console.log(name, fs.statSync(zip).size, 'bytes,', files.length, 'files verified');
  return name;
}

function main() {
  const { values } = parseArgs({ options: {
    out: { type: 'string' }, 'mod-dir': { type: 'string' },
    'bridge-only': { type: 'boolean' }, 'check-only': { type: 'boolean' },
  } });
  const out = path.resolve(values.out ?? path.join(root, 'dist/release'));
  const game = process.env.CORE_KEEPER_DIR || 'C:/Program Files (x86)/Steam/steamapps/common/Core Keeper';
  const mod = values['mod-dir'] ?? path.join(game, 'CoreKeeper_Data/StreamingAssets/Mods', meta.modId);
  const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'ck-release-'));
  try {
    const bridgeFiles = collectBridgeFiles(root);
    const names = [pack(temp, 'bridge', root, bridgeFiles, verifyBridgeDir)];
    if (!values['bridge-only']) {
      const modFiles = [...new Set([...collectModFiles(mod), ...bridgeFiles])].sort();
      names.push(pack(temp, 'mod', mod, modFiles, verifyModDir, root));
    }
    if (values['check-only']) return;
    fs.mkdirSync(out, { recursive: true });
    const sums = names.map(name => {
      const dest = path.join(out, name);
      fs.copyFileSync(path.join(temp, name), dest);
      return createHash('sha256').update(fs.readFileSync(dest)).digest('hex') + '  ' + name;
    });
    fs.writeFileSync(path.join(out, 'SHA256SUMS.txt'), sums.join('\n') + '\n');
    console.log('SHA256SUMS.txt written in', out);
  } finally {
    fs.rmSync(temp, { recursive: true, force: true });
  }
}

if (process.argv[1] && pathToFileURL(process.argv[1]).href === import.meta.url) main();
