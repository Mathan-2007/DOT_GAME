import { Inject, Injectable } from '@nestjs/common';
import { desc, eq } from 'drizzle-orm';
import { DEFAULT_CONFIG, GameConfig, LEGACY_CONFIG_V1, LEGACY_CONFIG_V2, LEGACY_CONFIG_V3, mergeConfig, stripFeatures, stripMotion, upgradeConfig } from '@dotboard/sim';
import { DB, DB_TOKEN } from '../db/db.module';
import { gameConfigs } from '../db/schema';

/** Reward rules. Edit here (or move into the DB config later). */
export const REWARDS = {
  /** shawarma price in ₹ */
  price: 99,
  /** what one shawarma costs the shop to make, ₹ (shown in the admin panel) */
  cost: 35,
  /** ₹ off the price for every shawarma in the day's best run: 10 shawarmas = pay ₹89 */
  perShawarma: 1,
  /** best run worth the full price = 1 free shawarma; at most this many a day, shop-wide */
  freeDailyCap: 5,
  scoreVoucherHours: 12,
  weekly: { top: 3, reward: 'Any 1 item', validHours: 48, items: ['Shawarma', 'BBQ', 'Loaded fries', 'Juice', 'Ice cream'] },
};

/** The day's reward for a best score. `freeLeft` = free shawarmas still allowed today. */
export function scoreReward(score: number, freeLeft: boolean): { reward: string; free: boolean; off: number } | null {
  if (score <= 0) return null;
  const off = Math.min(score * REWARDS.perShawarma, REWARDS.price);
  if (off >= REWARDS.price) {
    // free shawarma, or (daily free limit reached) everything but ₹1
    return freeLeft ? { reward: '1 free shawarma', free: true, off } : { reward: `₹${REWARDS.price - 1} off`, free: false, off: REWARDS.price - 1 };
  }
  return { reward: `₹${off} off`, free: false, off };
}

/** What the customer still pays for a shawarma with this voucher (null for weekly prizes). */
export function payFor(kind: string, reward: string, free: boolean): number | null {
  if (kind !== 'score') return null;
  if (free) return 0;
  const m = /₹(\d+) off/.exec(reward);
  return m ? Math.max(0, REWARDS.price - Number(m[1])) : null;
}

/**
 * Game configs are versioned (table game_configs; runs store config_version).
 *
 * Trams + power-ups (config v3 sections `trains` / `powerups`) need app 1.0.15+. Apps that do
 * not send `x-game-features: powerups` get the same config WITHOUT those sections, stored on the
 * run as the NEGATIVE version (-31 = version 31 stripped), so old phones build exactly the
 * track the server validates.
 *
 * Moving vehicles, landing strips and weaves (config v4 section `motion`) need the app after 1.0.15,
 * which sends `x-game-features: powerups,moving`. App 1.0.15 (`powerups` only) gets trams + power-ups
 * without `motion`, stored as version + MOTIONLESS (1000032 = version 32 without motion).
 */
export const GAME_FEATURES = 'powerups';
export const GAME_FEATURES_MOVING = 'moving';
export const MOTIONLESS = 1_000_000;

/** What an app can play: 0 = neither (before 1.0.15), 1 = trams + power-ups (1.0.15), 2 = everything. */
export type FeatureLevel = 0 | 1 | 2;
export function featureLevel(header: string | undefined): FeatureLevel {
  const list = (header ?? '').split(',').map((f) => f.trim());
  return list.includes(GAME_FEATURES_MOVING) ? 2 : list.includes(GAME_FEATURES) ? 1 : 0;
}

const hasFeatures = (c: GameConfig) => !!c.trains && !!c.powerups && !!c.motion;

@Injectable()
export class ConfigService {
  private cache = new Map<number, GameConfig>();
  constructor(@Inject(DB_TOKEN) private db: DB) {}

  /** The live config. A saved config from before trams / power-ups is carried forward once as a new version with them. */
  async current(): Promise<GameConfig> {
    const [row] = await this.db.select().from(gameConfigs).orderBy(desc(gameConfigs.version)).limit(1);
    if (!row) return DEFAULT_CONFIG;
    let cfg = row.data as GameConfig;
    if (!hasFeatures(cfg)) {
      const next = upgradeConfig(cfg);
      next.version = cfg.version + 1;
      await this.db.insert(gameConfigs).values({ version: next.version, data: next as any, createdBy: 'upgrade:v4' }).onConflictDoNothing();
      const [again] = await this.db.select().from(gameConfigs).orderBy(desc(gameConfigs.version)).limit(1);
      cfg = again.data as GameConfig;
    }
    this.cache.set(cfg.version, cfg);
    return cfg;
  }

  /** The config a new run plays: the live one, minus what the app does not know. */
  async forRun(level: FeatureLevel): Promise<GameConfig> {
    const cfg = await this.current();
    if (level === 2) return cfg;
    if (level === 1) {
      const still = stripMotion(cfg);
      still.version = cfg.version + MOTIONLESS;
      return still;
    }
    const plain = stripFeatures(cfg);
    plain.version = -cfg.version;
    return plain;
  }

  async get(version: number): Promise<GameConfig> {
    if (version >= MOTIONLESS) {
      const still = stripMotion(await this.get(version - MOTIONLESS));
      still.version = version;
      return still;
    }
    if (version < 0) {
      const plain = stripFeatures(await this.get(-version));
      plain.version = version;
      return plain;
    }
    const hit = this.cache.get(version);
    if (hit) return hit;
    const [row] = await this.db.select().from(gameConfigs).where(eq(gameConfigs.version, version));
    if (row) {
      this.cache.set(version, row.data as GameConfig);
      return row.data as GameConfig;
    }
    if (version === DEFAULT_CONFIG.version) return DEFAULT_CONFIG;
    if (version === 3) return LEGACY_CONFIG_V3;
    if (version === 2) return LEGACY_CONFIG_V2;
    if (version === 1) return LEGACY_CONFIG_V1;
    throw new Error('unknown config version ' + version);
  }

  /** Publish a new version. Old runs keep validating against their own version. */
  async publish(patch: unknown, actorId: string): Promise<GameConfig> {
    const cur = await this.current();
    const next = mergeConfig(cur, patch);
    next.version = cur.version + 1;
    await this.db.insert(gameConfigs).values({ version: next.version, data: next as any, createdBy: actorId });
    this.cache.set(next.version, next);
    return next;
  }
}
