import assert from 'node:assert/strict';
import fs from 'node:fs';
import { test } from 'node:test';
import { applyNames } from '../kg.mjs';

const { build, names } = JSON.parse(fs.readFileSync(new URL('../names-extra.json', import.meta.url), 'utf8'));
const [first, second] = names;
for (const steamBuildId of [String(build), Number(build) + 1, undefined]) {
  test('names-extra with graph build ' + steamBuildId, (t) => {
    const warn = t.mock.method(console, 'warn', () => {});
    const nodes = { [first.k]: { name: first.name }, [second.k]: { name: second.name + 'Changed' } };
    assert.equal(applyNames({ game: { steamBuildId }, nodes }), 1);
    assert.equal(nodes[first.k].ko, first.ko);
    assert.equal(nodes[second.k].ko, undefined);
    const mismatch = steamBuildId != null && String(steamBuildId) !== String(build);
    assert.equal(warn.mock.callCount(), mismatch ? 1 : 0);
    if (mismatch) assert.match(warn.mock.calls[0].arguments[0], /^names-extra: build mismatch/);
  });
}
