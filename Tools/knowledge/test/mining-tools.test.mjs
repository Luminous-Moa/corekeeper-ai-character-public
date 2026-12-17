// mining-tools.test.mjs — the mining tools of the derived 'mineable_by' (mining-tools.mjs): picks, sledges, drills and beam weapons that
// use no mana; not worn gear with a mining bonus (a ring, a necklace, a helm), not a mana beam weapon. No KG data needed.
// Run: node Tools/knowledge/test/mining-tools.test.mjs
import { isMiningToolNode } from '../mining-tools.mjs';

let fails = 0, n = 0;
const ok = (c, msg) => { n++; if (!c) fails++; console.log(`  [${c ? 'OK' : 'FAIL'}] ${msg}`); };
for (const [node, want, what] of [
  [{ type: 'Ring', name: 'RingOfStone' }, false, 'a ring with a mining bonus'],
  [{ type: 'Necklace', name: 'MinersNecklace' }, false, 'a necklace'],
  [{ type: 'Helm', name: 'MiningHelm' }, false, 'a helm'],
  [{ type: 'MiningPick', name: 'CopperMiningPick' }, true, 'a pick'],
  [{ type: 'Sledge', name: 'TinSledge' }, true, 'a sledge'],
  [{ type: 'DrillTool', name: 'Drill' }, true, 'a drill'],
  [{ type: 'BeamWeapon', name: 'MiningLaser', wMagic: false }, true, 'a beam weapon that uses no mana'],
  [{ type: 'BeamWeapon', name: 'MiningLaserNoMagicField' }, true, 'a beam weapon without the magic mark'],
  [{ type: 'BeamWeapon', name: 'ManaBeam', wMagic: true }, false, 'a mana beam weapon'],
  [undefined, false, 'no node'],
]) ok(isMiningToolNode(node) === want, `${what}: ${want ? 'a mining tool' : 'not a mining tool'}`);
console.log(fails ? `${fails}/${n} FAILED` : `ALL ${n} CHECKS OK`);
process.exit(fails ? 1 : 0);
