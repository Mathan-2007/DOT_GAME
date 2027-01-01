/**
 * Writes packages/sim/vectors/golden.json.
 * The Unity C# port must reproduce these numbers exactly (rows, lanes,
 * shawarma and coin positions) - run its EditMode test against this file.
 */
import { writeFileSync, mkdirSync } from 'fs';
import { join } from 'path';
import { DEFAULT_CONFIG, LEGACY_CONFIG_V2, LEGACY_CONFIG_V3, Level, rng, timeAtDist, speedAt, distAt } from './index';

const out = {
  config: DEFAULT_CONFIG,
  rng: [1, 42, 123456789].map((s) => {
    const r = rng(s);
    return { seed: s, first10: Array.from({ length: 10 }, () => r()) };
  }),
  curves: [0, 10, 60, 120, 300].map((t) => ({ t, speed: speedAt(t), dist: distAt(t), back: timeAtDist(distAt(t)) })),
  levels: [1, 42, 987654].map((seed) => {
    const lv = new Level(seed).ensure(6000);
    return {
      seed,
      rows: lv.rows.slice(0, 160),
      shawarmas: lv.shawarmas.slice(0, 40),
      coins: lv.coins.slice(0, 200),
      powers: lv.powers.slice(0, 12),
      air: lv.air.slice(0, 80),
    };
  }),
  // config v3 (trams + power-ups, nothing moves): app 1.0.15 and its runs
  v3Config: LEGACY_CONFIG_V3,
  v3Levels: [1, 42].map((seed) => {
    const lv = new Level(seed, LEGACY_CONFIG_V3).ensure(6000);
    return { seed, rows: lv.rows.slice(0, 120), shawarmas: lv.shawarmas.slice(0, 30), coins: lv.coins.slice(0, 120), powers: lv.powers.slice(0, 12), air: lv.air.slice(0, 80) };
  }),
  // config v2 (no trams, no power-ups): old runs and old app versions still use it
  legacyConfig: LEGACY_CONFIG_V2,
  legacyLevels: [1, 42].map((seed) => {
    const lv = new Level(seed, LEGACY_CONFIG_V2).ensure(3000);
    return { seed, rows: lv.rows.slice(0, 60), shawarmas: lv.shawarmas.slice(0, 20), coins: lv.coins.slice(0, 40) };
  }),
};

const dir = join(__dirname, '..', 'vectors');
mkdirSync(dir, { recursive: true });
writeFileSync(join(dir, 'golden.json'), JSON.stringify(out, null, 1));
console.log('wrote', join(dir, 'golden.json'));
