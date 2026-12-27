/**
 * Writes packages/sim/vectors/golden.json.
 * The Unity C# port must reproduce these numbers exactly (rows, lanes,
 * shawarma and coin positions) - run its EditMode test against this file.
 */
import { writeFileSync, mkdirSync } from 'fs';
import { join } from 'path';
import { DEFAULT_CONFIG, Level, rng, timeAtDist, speedAt, distAt } from './index';

const out = {
  config: DEFAULT_CONFIG,
  rng: [1, 42, 123456789].map((s) => {
    const r = rng(s);
    return { seed: s, first10: Array.from({ length: 10 }, () => r()) };
  }),
  curves: [0, 10, 60, 120, 300].map((t) => ({ t, speed: speedAt(t), dist: distAt(t), back: timeAtDist(distAt(t)) })),
  levels: [1, 42, 987654].map((seed) => {
    const lv = new Level(seed).ensure(3000);
    return { seed, rows: lv.rows.slice(0, 60), shawarmas: lv.shawarmas.slice(0, 20), coins: lv.coins.slice(0, 40) };
  }),
};

const dir = join(__dirname, '..', 'vectors');
mkdirSync(dir, { recursive: true });
writeFileSync(join(dir, 'golden.json'), JSON.stringify(out, null, 1));
console.log('wrote', join(dir, 'golden.json'));
