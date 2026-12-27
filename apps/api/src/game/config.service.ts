import { Inject, Injectable } from '@nestjs/common';
import { desc, eq } from 'drizzle-orm';
import { DEFAULT_CONFIG, GameConfig, mergeConfig } from '@dotboard/sim';
import { DB, DB_TOKEN } from '../db/db.module';
import { gameConfigs } from '../db/schema';

/** Reward rules. Edit here (or move into the DB config later). */
export const REWARDS = {
  tiers: [
    { min: 50, reward: '1 free shawarma', free: true },
    { min: 40, reward: '₹30 off', free: false },
    { min: 30, reward: '₹20 off', free: false },
    { min: 20, reward: '₹10 off', free: false },
  ],
  /** free shawarmas per day, shop-wide; after that a 50+ score gets the next tier */
  freeDailyCap: 5,
  scoreVoucherHours: 12,
  weekly: { top: 3, reward: 'Any 1 item', validHours: 48, items: ['Shawarma', 'BBQ', 'Loaded fries', 'Juice', 'Ice cream'] },
};

@Injectable()
export class ConfigService {
  private cache = new Map<number, GameConfig>();
  constructor(@Inject(DB_TOKEN) private db: DB) {}

  async current(): Promise<GameConfig> {
    const [row] = await this.db.select().from(gameConfigs).orderBy(desc(gameConfigs.version)).limit(1);
    if (!row) return DEFAULT_CONFIG;
    const cfg = row.data as GameConfig;
    this.cache.set(cfg.version, cfg);
    return cfg;
  }

  async get(version: number): Promise<GameConfig> {
    const hit = this.cache.get(version);
    if (hit) return hit;
    const [row] = await this.db.select().from(gameConfigs).where(eq(gameConfigs.version, version));
    if (row) {
      this.cache.set(version, row.data as GameConfig);
      return row.data as GameConfig;
    }
    if (version === DEFAULT_CONFIG.version) return DEFAULT_CONFIG;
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
