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

export type ObstacleKind = 'low' | 'bar' | 'truck' | 'train';

/** Power-ups (config v3+). Order matters: it is the C# enum order too. */
export type PowerKind = 'jetpack' | 'shoes' | 'magnet' | 'shield';
export const POWER_KINDS: PowerKind[] = ['jetpack', 'shoes', 'magnet', 'shield'];

/** Long street trams with a ramp in front: run up the ramp and ride on the roof (v3+). */
export interface TrainsConfig {
  /** share of truck picks that become a ramped tram */
  chance: number;
  /** ramp length in front of the tram (m) */
  rampLen: number;
  /** tram body length (m) */
  len: number;
  /** chance a tram row (with no shawarma / ground coins) gets a coin line on the roof */
  coinChance: number;
}

/** Collectible power-ups (v3+). Durations in seconds, weights = relative chance of each kind. */
export interface PowerupsConfig {
  firstAt: number;
  gapBase: number;
  gapJitter: number;
  lead: number;
  jetpackS: number;
  shoesS: number;
  magnetS: number;
  shieldS: number;
  wJetpack: number;
  wShoes: number;
  wMagnet: number;
  wShield: number;
  /** metres between coins of the jetpack's sky trail */
  trailSpacing: number;
}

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
  /** v3+: missing = no trams (older configs keep their exact tracks) */
  trains?: TrainsConfig;
  /** v3+: missing = no power-ups */
  powerups?: PowerupsConfig;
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

/** Version 2: straight-line speed, no trams, no power-ups. Kept so old runs still validate. */
export const LEGACY_CONFIG_V2: GameConfig = {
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

export const TRAINS_DEFAULT: TrainsConfig = { chance: 0.45, rampLen: 5, len: 14, coinChance: 0.7 };

export const POWERUPS_DEFAULT: PowerupsConfig = {
  firstAt: 8,
  gapBase: 14,
  gapJitter: 6,
  lead: 0.45,
  jetpackS: 7,
  shoesS: 10,
  magnetS: 10,
  shieldS: 20,
  wJetpack: 1,
  wShoes: 1,
  wMagnet: 1.2,
  wShield: 1,
  trailSpacing: 3.2,
};

/** Version 3 = version 2 + ramped trams to ride on + power-ups (jetpack, spring shoes, magnet, shield). */
export const DEFAULT_CONFIG: GameConfig = {
  ...LEGACY_CONFIG_V2,
  version: 3,
  trains: { ...TRAINS_DEFAULT },
  powerups: { ...POWERUPS_DEFAULT },
};

/** Add the v3 sections an older config lacks (used when a saved config is carried forward). */
export function upgradeConfig(c: GameConfig): GameConfig {
  const out: GameConfig = JSON.parse(JSON.stringify(c));
  if (!out.trains) out.trains = { ...TRAINS_DEFAULT };
  if (!out.powerups) out.powerups = { ...POWERUPS_DEFAULT };
  return out;
}

/** The same config without trams and power-ups (for app versions that do not know them). */
export function stripFeatures(c: GameConfig): GameConfig {
  const out: GameConfig = JSON.parse(JSON.stringify(c));
  delete out.trains;
  delete out.powerups;
  return out;
}

/** Seconds a power-up lasts. */
export function powerSeconds(k: PowerKind, c: GameConfig): number {
  const p = c.powerups;
  if (!p) return 0;
  return k === 'jetpack' ? p.jetpackS : k === 'shoes' ? p.shoesS : k === 'magnet' ? p.magnetS : p.shieldS;
}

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
export interface PowerItem extends Item {
  kind: PowerKind;
}

/** Seed of the second random stream (trams + power-ups), so the main stream stays as in v2. */
export const FEATURE_SEED_SALT = 0x5bd1e995;

/** How far past its row's z an obstacle reaches (m). */
export function obstacleLength(k: ObstacleKind | null, c: GameConfig): number {
  if (k === 'truck') return c.density.truckLen;
  if (k === 'train') return c.trains ? c.trains.rampLen + c.trains.len : c.density.truckLen;
  return 0.4;
}

/** Longest obstacle in this config (for despawn / collision look-behind). */
export function longestObstacle(c: GameConfig): number {
  return c.trains ? Math.max(c.density.truckLen, c.trains.rampLen + c.trains.len) : c.density.truckLen;
}

export class Level {
  readonly rows: Row[] = [];
  readonly shawarmas: Item[] = [];
  readonly coins: Item[] = [];
  /** power-ups on the road (v3+) */
  readonly powers: PowerItem[] = [];
  /** the jetpack's sky coin trail (v3+): only reachable while flying */
  readonly air: Item[] = [];
  private r: () => number;
  private r2: () => number;
  private z: number;
  private nextShawT: number;
  private nextPowT: number;

  constructor(readonly seed: number, readonly cfg: GameConfig = DEFAULT_CONFIG) {
    this.r = rng(seed);
    this.r2 = rng((seed ^ FEATURE_SEED_SALT) | 0);
    this.z = cfg.startZ;
    this.nextShawT = cfg.shawarma.firstAt;
    this.nextPowT = cfg.powerups ? cfg.powerups.firstAt : Infinity;
  }

  /** Generate rows until the track reaches distance `zMax`. */
  ensure(zMax: number): this {
    while (this.z < zMax) this.step();
    return this;
  }

  private pick(): ObstacleKind {
    const v = this.r();
    const k: ObstacleKind = v < 0.38 ? 'low' : v < 0.66 ? 'bar' : 'truck';
    if (k === 'truck' && this.cfg.trains && this.r2() < this.cfg.trains.chance) return 'train';
    return k;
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
    let taken = -1; // lane used by this row's shawarma or coin line
    if (t >= this.nextShawT && this.shawarmas.length < c.shawarma.max && free.length) {
      const lane = free[Math.floor(this.r() * free.length)];
      this.shawarmas.push({ i: this.shawarmas.length, z: Z + sp * c.shawarma.leadFraction, lane });
      this.nextShawT = t + c.shawarma.gapBase + c.shawarma.gapPerShawarma * this.shawarmas.length;
      taken = lane;
    } else if (free.length && this.r() < c.coins.chance) {
      const lane = free[Math.floor(this.r() * free.length)];
      for (let j = 0; j < c.coins.perRow; j++) {
        this.coins.push({ i: this.coins.length, z: Z + 3 + j * c.coins.spacing, lane });
      }
      taken = lane;
    }

    const tr = c.trains;
    if (tr && taken === -1) {
      // a coin line along a tram roof: only reachable by riding it
      const trainLanes = [0, 1, 2].filter((i) => lanes[i] === 'train');
      if (trainLanes.length && this.r2() < tr.coinChance) {
        const lane = trainLanes[Math.floor(this.r2() * trainLanes.length)];
        for (let j = 0; j < c.coins.perRow; j++) {
          this.coins.push({ i: this.coins.length, z: Z + tr.rampLen + 1.5 + j * c.coins.spacing, lane });
        }
      }
    }

    const pw = c.powerups;
    if (pw && t >= this.nextPowT) {
      const cand = free.filter((l) => l !== taken);
      if (cand.length) {
        const lane = cand[Math.floor(this.r2() * cand.length)];
        const total = pw.wJetpack + pw.wShoes + pw.wMagnet + pw.wShield;
        const x = this.r2() * total;
        const kind: PowerKind =
          x < pw.wJetpack ? 'jetpack' : x < pw.wJetpack + pw.wShoes ? 'shoes' : x < pw.wJetpack + pw.wShoes + pw.wMagnet ? 'magnet' : 'shield';
        const pz = Z + sp * pw.lead;
        this.powers.push({ i: this.powers.length, z: pz, lane, kind });
        this.nextPowT = t + pw.gapBase + this.r2() * pw.gapJitter;
        if (kind === 'jetpack') {
          // sky coin trail over the flight: from 1 s after pickup to 1 s before the jetpack runs out
          const tp = timeAtDist(pz, c);
          const zs = distAt(tp + 1, c);
          const ze = distAt(tp + pw.jetpackS - 1, c);
          let al = lane;
          let nextSwitch = zs + 30;
          for (let az = zs; az <= ze; az += pw.trailSpacing) {
            if (az >= nextSwitch) {
              al = al !== 1 ? 1 : this.r2() < 0.5 ? 0 : 2;
              nextSwitch = az + 20 + this.r2() * 20;
            }
            this.air.push({ i: this.air.length, z: az, lane: al });
          }
          // never a second power-up before this flight (and its trail) is over
          this.nextPowT = Math.max(this.nextPowT, tp + pw.jetpackS + 2);
        }
      }
    }

    let adv = sp * (c.density.rowGapBase - c.density.rowGapGain * d) + (lanes.includes('truck') ? c.density.truckExtra : 0);
    if (tr && lanes.includes('train')) adv = Math.max(adv + c.density.truckExtra, tr.rampLen + tr.len + 4);
    this.z += adv;
  }
}

/* ------------------------------------------------------------ validator */

export interface Pickup {
  /** index of the shawarma / coin / power-up in the generated level */
  i: number;
  /** ms since run start when it was picked up */
  tMs: number;
  lane: number;
}

export interface RunReport {
  durationMs: number;
  pickups: Pickup[];
  coins: Pickup[];
  /** power-ups collected (v3+) */
  powers?: Pickup[];
  /** sky-trail coins collected while flying (v3+) */
  air?: Pickup[];
}

export interface Verdict {
  ok: boolean;
  score: number;
  coins: number;
  reasons: string[];
}

/** Time windows (ms) during which each power-up was active, from a validated power-up log. */
export function powerWindows(level: Level, powers: Pickup[], cfg: GameConfig): Record<PowerKind, [number, number][]> {
  const out: Record<PowerKind, [number, number][]> = { jetpack: [], shoes: [], magnet: [], shield: [] };
  for (const p of powers) {
    const it = level.powers[p.i];
    if (!it) continue;
    const list = out[it.kind];
    const end = p.tMs + powerSeconds(it.kind, cfg) * 1000;
    const last = list[list.length - 1];
    if (last && p.tMs <= last[1]) last[1] = Math.max(last[1], end); // picked again while active: runs longer
    else list.push([p.tMs, end]);
  }
  return out;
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
  const powers = report.powers ?? [];
  const air = report.air ?? [];

  if (!Number.isFinite(durationMs) || durationMs <= 0) reasons.push('bad_duration');
  if (durationMs > v.maxRunMs) reasons.push('run_too_long');
  if (durationMs > wallClockMs + v.durationSlackMs) reasons.push('duration_exceeds_wall_clock');
  if (pickups.length > cfg.shawarma.max) reasons.push('too_many_shawarmas');

  const level = new Level(seed, cfg).ensure(distAt(Math.max(0, durationMs) / 1000, cfg) + 60);

  const check = (list: Pickup[], items: Item[], tag: string, anyLane?: (tMs: number) => boolean, allowed?: (tMs: number) => boolean) => {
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
      if (it.lane !== p.lane && !(anyLane && anyLane(p.tMs))) {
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
      if (allowed && !allowed(p.tMs)) {
        reasons.push(`${tag}_not_allowed`);
        return;
      }
    }
  };
  check(pickups, level.shawarmas, 'shawarma');
  check(powers, level.powers, 'power');
  // power-up effects only count from a power-up log that passed its own checks
  const win = powerWindows(level, reasons.some((r) => r.startsWith('power_')) ? [] : powers, cfg);
  const tol = v.timeTolMs;
  const active = (k: PowerKind) => (tMs: number) => win[k].some(([a, b]) => tMs >= a - tol && tMs <= b + tol);
  // coin magnet: coins of every lane come to you
  check(coins, level.coins, 'coin', active('magnet'));
  // sky coins: only while the jetpack is flying
  check(air, level.air, 'air', active('magnet'), active('jetpack'));

  const ok = reasons.length === 0;
  return { ok, score: ok ? pickups.length : 0, coins: ok ? coins.length + air.length : 0, reasons };
}

/**
 * Build the pickup log a perfect player would send for a run that ends at
 * `durationMs`. Used by tests and by the client-side self-check.
 */
export function perfectReport(seed: number, durationMs: number, cfg: GameConfig = DEFAULT_CONFIG): RunReport {
  const level = new Level(seed, cfg).ensure(distAt(durationMs / 1000, cfg) + 60);
  const toPickup = (it: Item): Pickup => ({ i: it.i, lane: it.lane, tMs: Math.round(timeAtDist(it.z, cfg) * 1000) });
  const rep: RunReport = {
    durationMs,
    pickups: level.shawarmas.map(toPickup).filter((p) => p.tMs <= durationMs),
    coins: level.coins.map(toPickup).filter((p) => p.tMs <= durationMs),
  };
  if (cfg.powerups) {
    rep.powers = level.powers.map(toPickup).filter((p) => p.tMs <= durationMs);
    rep.air = level.air.map(toPickup).filter((p) => p.tMs <= durationMs);
  }
  return rep;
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
