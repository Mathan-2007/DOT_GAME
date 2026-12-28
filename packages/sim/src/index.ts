/**
 * @dotboard/sim
 *
 * The single source of truth for how a run is built. The server uses it to
 * validate runs; the Unity client must produce the SAME track from the same
 * seed (see vectors/golden.json and apps/game-unity/README.md).
 *
 * Everything is a pure function of (seed, config). Nothing depends on frame
 * rate or wall-clock time, so phone and server always agree.
 */

export type ObstacleKind = 'low' | 'bar' | 'truck';

export interface GameConfig {
  version: number;
  lanes: 3;
  startZ: number;
  speed: { base: number; gain: number; tau: number; drift: number };
  density: {
    tau: number;
    twoLaneBase: number;
    twoLaneGain: number;
    tripleGain: number;
    rowGapBase: number;
    rowGapGain: number;
    truckExtra: number;
    truckLen: number;
  };
  shawarma: { firstAt: number; gapBase: number; gapPerShawarma: number; max: number; leadFraction: number };
  coins: { chance: number; perRow: number; spacing: number; dailyCap: number };
  validation: { timeTolMs: number; durationSlackMs: number; maxRunMs: number };
}

/** The first tuning (version 1): fast early rise, then nearly flat. Kept so old runs still validate. */
export const LEGACY_CONFIG_V1: GameConfig = {
  version: 1,
  lanes: 3,
  startZ: 40,
  speed: { base: 12, gain: 15, tau: 80, drift: 0.006 },
  density: {
    tau: 80,
    twoLaneBase: 0.1,
    twoLaneGain: 0.5,
    tripleGain: 0.35,
    rowGapBase: 1.25,
    rowGapGain: 0.5,
    truckExtra: 6,
    truckLen: 9,
  },
  // no real cap: the run is endless, shawarmas just get rarer (each gap is gapPerShawarma s longer)
  shawarma: { firstAt: 0, gapBase: 4.6, gapPerShawarma: 0.21, max: 1000, leadFraction: 0.45 },
  coins: { chance: 0.55, perRow: 5, spacing: 2.4, dailyCap: 400 },
  validation: { timeTolMs: 350, durationSlackMs: 2000, maxRunMs: 60 * 60 * 1000 },
};

export const DEFAULT_CONFIG: GameConfig = {
  version: 2,
  lanes: 3,
  startZ: 40,
  // speed rises in a straight line (no early jump, no plateau): 13 m/s + 0.1 m/s every second
  speed: { base: 13, gain: 0, tau: 80, drift: 0.1 },
  density: {
    tau: 70,
    twoLaneBase: 0.1,
    twoLaneGain: 0.5,
    tripleGain: 0.35,
    rowGapBase: 1.25,
    rowGapGain: 0.5,
    truckExtra: 6,
    truckLen: 9,
  },
  // no real cap: the run is endless, shawarmas just get rarer (each gap is gapPerShawarma s longer).
  // Tuned so most players stop around 30 (reached after ~2.5 min, at ~100 km/h and climbing).
  shawarma: { firstAt: 0, gapBase: 3.6, gapPerShawarma: 0.1, max: 1000, leadFraction: 0.45 },
  coins: { chance: 0.55, perRow: 5, spacing: 2.4, dailyCap: 400 },
  validation: { timeTolMs: 350, durationSlackMs: 2000, maxRunMs: 60 * 60 * 1000 },
};

/* ------------------------------------------------------------------ RNG */

/** mulberry32: tiny, fast, and easy to port to C# (see Unity README). */
export function rng(seed: number): () => number {
  let a = seed | 0;
  return () => {
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/* --------------------------------------------------------------- curves */

/** Smooth 0 -> 1 difficulty. No steps, no levels. */
export function difficulty(t: number, c: GameConfig = DEFAULT_CONFIG): number {
  return 1 - Math.exp(-t / c.density.tau);
}

/** Speed in m/s at t seconds into the run. */
export function speedAt(t: number, c: GameConfig = DEFAULT_CONFIG): number {
  const s = c.speed;
  return s.base + s.gain * (1 - Math.exp(-t / s.tau)) + s.drift * t;
}

/** Distance in metres at t seconds (exact integral of speedAt). */
export function distAt(t: number, c: GameConfig = DEFAULT_CONFIG): number {
  const s = c.speed;
  return s.base * t + s.gain * (t - s.tau * (1 - Math.exp(-t / s.tau))) + (s.drift * t * t) / 2;
}

/** Inverse of distAt: seconds needed to reach distance z. */
export function timeAtDist(z: number, c: GameConfig = DEFAULT_CONFIG): number {
  if (z <= 0) return 0;
  let t = z / c.speed.base; // upper bound (speed only increases)
  let lo = 0;
  let hi = t;
  for (let i = 0; i < 40; i++) {
    const f = distAt(t, c) - z;
    if (Math.abs(f) < 1e-7) break;
    if (f > 0) hi = t;
    else lo = t;
    const nt = t - f / speedAt(t, c);
    t = nt > lo && nt < hi ? nt : (lo + hi) / 2;
  }
  return t;
}

/* ------------------------------------------------------------ generator */

export interface Row {
  z: number;
  lanes: (ObstacleKind | null)[];
}
export interface Item {
  i: number;
  z: number;
  lane: number;
}

export class Level {
  readonly rows: Row[] = [];
  readonly shawarmas: Item[] = [];
  readonly coins: Item[] = [];
  private r: () => number;
  private z: number;
  private nextShawT: number;

  constructor(readonly seed: number, readonly cfg: GameConfig = DEFAULT_CONFIG) {
    this.r = rng(seed);
    this.z = cfg.startZ;
    this.nextShawT = cfg.shawarma.firstAt;
  }

  /** Generate rows until the track reaches distance `zMax`. */
  ensure(zMax: number): this {
    while (this.z < zMax) this.step();
    return this;
  }

  private pick(): ObstacleKind {
    const v = this.r();
    return v < 0.38 ? 'low' : v < 0.66 ? 'bar' : 'truck';
  }

  private step() {
    const c = this.cfg;
    const Z = this.z;
    const t = timeAtDist(Z, c);
    const d = difficulty(t, c);
    const sp = speedAt(t, c);
    const lanes: (ObstacleKind | null)[] = [null, null, null];

    if (this.r() < c.density.twoLaneBase + c.density.twoLaneGain * d) {
      const free = Math.floor(this.r() * 3);
      for (let i = 0; i < 3; i++) if (i !== free) lanes[i] = this.pick();
      if (this.r() < c.density.tripleGain * d) lanes[free] = this.r() < 0.5 ? 'low' : 'bar';
    } else {
      lanes[Math.floor(this.r() * 3)] = this.pick();
    }
    this.rows.push({ z: Z, lanes });

    const free = [0, 1, 2].filter((i) => lanes[i] === null);
    if (t >= this.nextShawT && this.shawarmas.length < c.shawarma.max && free.length) {
      const lane = free[Math.floor(this.r() * free.length)];
      this.shawarmas.push({ i: this.shawarmas.length, z: Z + sp * c.shawarma.leadFraction, lane });
      this.nextShawT = t + c.shawarma.gapBase + c.shawarma.gapPerShawarma * this.shawarmas.length;
    } else if (free.length && this.r() < c.coins.chance) {
      const lane = free[Math.floor(this.r() * free.length)];
      for (let j = 0; j < c.coins.perRow; j++) {
        this.coins.push({ i: this.coins.length, z: Z + 3 + j * c.coins.spacing, lane });
      }
    }
    this.z += sp * (c.density.rowGapBase - c.density.rowGapGain * d) + (lanes.includes('truck') ? c.density.truckExtra : 0);
  }
}

/* ------------------------------------------------------------ validator */

export interface Pickup {
  /** index of the shawarma / coin in the generated level */
  i: number;
  /** ms since run start when it was picked up */
  tMs: number;
  lane: number;
}

export interface RunReport {
  durationMs: number;
  pickups: Pickup[];
  coins: Pickup[];
}

export interface Verdict {
  ok: boolean;
  score: number;
  coins: number;
  reasons: string[];
}

/**
 * Check a finished run against the level the server generated from `seed`.
 * `wallClockMs` = server time between /runs/start and /runs/:id/end.
 * Any failed check rejects the whole run (score 0).
 */
export function validateRun(seed: number, report: RunReport, wallClockMs: number, cfg: GameConfig = DEFAULT_CONFIG): Verdict {
  const v = cfg.validation;
  const reasons: string[] = [];
  const { durationMs, pickups, coins } = report;

  if (!Number.isFinite(durationMs) || durationMs <= 0) reasons.push('bad_duration');
  if (durationMs > v.maxRunMs) reasons.push('run_too_long');
  if (durationMs > wallClockMs + v.durationSlackMs) reasons.push('duration_exceeds_wall_clock');
  if (pickups.length > cfg.shawarma.max) reasons.push('too_many_shawarmas');

  const level = new Level(seed, cfg).ensure(distAt(Math.max(0, durationMs) / 1000, cfg) + 60);

  const check = (list: Pickup[], items: Item[], tag: string) => {
    let last = -1;
    for (const p of list) {
      if (!Number.isInteger(p.i) || p.i <= last) {
        reasons.push(`${tag}_order`);
        return;
      }
      last = p.i;
      const it = items[p.i];
      if (!it) {
        reasons.push(`${tag}_unknown_index`);
        return;
      }
      if (it.lane !== p.lane) {
        reasons.push(`${tag}_wrong_lane`);
        return;
      }
      const expected = timeAtDist(it.z, cfg) * 1000;
      if (Math.abs(p.tMs - expected) > v.timeTolMs) {
        reasons.push(`${tag}_bad_timing`);
        return;
      }
      if (p.tMs > durationMs + v.timeTolMs) {
        reasons.push(`${tag}_after_end`);
        return;
      }
    }
  };
  check(pickups, level.shawarmas, 'shawarma');
  check(coins, level.coins, 'coin');

  const ok = reasons.length === 0;
  return { ok, score: ok ? pickups.length : 0, coins: ok ? coins.length : 0, reasons };
}

/**
 * Build the pickup log a perfect player would send for a run that ends at
 * `durationMs`. Used by tests and by the client-side self-check.
 */
export function perfectReport(seed: number, durationMs: number, cfg: GameConfig = DEFAULT_CONFIG): RunReport {
  const level = new Level(seed, cfg).ensure(distAt(durationMs / 1000, cfg) + 60);
  const toPickup = (it: Item): Pickup => ({ i: it.i, lane: it.lane, tMs: Math.round(timeAtDist(it.z, cfg) * 1000) });
  return {
    durationMs,
    pickups: level.shawarmas.map(toPickup).filter((p) => p.tMs <= durationMs),
    coins: level.coins.map(toPickup).filter((p) => p.tMs <= durationMs),
  };
}

/** Deep-merge a partial config over the defaults (used by admin config edits). */
export function mergeConfig(base: GameConfig, patch: unknown): GameConfig {
  const out: any = JSON.parse(JSON.stringify(base));
  const walk = (o: any, p: any) => {
    if (!p || typeof p !== 'object') return;
    for (const k of Object.keys(p)) {
      if (!(k in o)) continue;
      if (typeof o[k] === 'object' && o[k] !== null) walk(o[k], p[k]);
      else if (typeof o[k] === typeof p[k]) o[k] = p[k];
    }
  };
  walk(out, patch);
  return out;
}
