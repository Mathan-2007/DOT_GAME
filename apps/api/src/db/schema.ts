import { pgTable, pgEnum, text, integer, boolean, timestamp, jsonb, uniqueIndex, index, serial } from 'drizzle-orm/pg-core';
import { randomUUID } from 'crypto';

const id = () => text('id').primaryKey().$defaultFn(() => randomUUID());
const created = () => timestamp('created_at', { withTimezone: true }).notNull().defaultNow();

export const roleEnum = pgEnum('role', ['customer', 'admin']);
export const runStatusEnum = pgEnum('run_status', ['active', 'valid', 'rejected']);
export const voucherKindEnum = pgEnum('voucher_kind', ['score', 'weekly']);

export const users = pgTable('users', {
  id: id(),
  phone: text('phone').notNull().unique(),
  name: text('name').notNull(),
  role: roleEnum('role').notNull().default('customer'),
  /** one phone number = one device; admin can reset */
  deviceId: text('device_id'),
  flagged: boolean('flagged').notNull().default(false),
  createdAt: created(),
}, (t) => [index('users_device_idx').on(t.deviceId)]);

export const refreshTokens = pgTable('refresh_tokens', {
  id: id(),
  userId: text('user_id').notNull().references(() => users.id, { onDelete: 'cascade' }),
  tokenHash: text('token_hash').notNull().unique(),
  deviceId: text('device_id').notNull(),
  expiresAt: timestamp('expires_at', { withTimezone: true }).notNull(),
  revokedAt: timestamp('revoked_at', { withTimezone: true }),
  createdAt: created(),
});

/** one row per user per IST day */
export const dailyEntries = pgTable('daily_entries', {
  id: id(),
  userId: text('user_id').notNull().references(() => users.id, { onDelete: 'cascade' }),
  day: text('day').notNull(), // YYYY-MM-DD in Asia/Kolkata
  livesUsed: integer('lives_used').notNull().default(0),
  bestScore: integer('best_score').notNull().default(0),
  bestAt: timestamp('best_at', { withTimezone: true }),
  coins: integer('coins').notNull().default(0), // counted toward the daily coin cap
  lockedAt: timestamp('locked_at', { withTimezone: true }),
}, (t) => [uniqueIndex('daily_user_day').on(t.userId, t.day), index('daily_rank_idx').on(t.day, t.bestScore)]);

/** coins per user per IST week (Monday to Sunday) */
export const weeklyCoins = pgTable('weekly_coins', {
  id: id(),
  userId: text('user_id').notNull().references(() => users.id, { onDelete: 'cascade' }),
  week: text('week').notNull(), // Monday date YYYY-MM-DD in Asia/Kolkata
  coins: integer('coins').notNull().default(0),
  updatedAt: timestamp('updated_at', { withTimezone: true }).notNull().defaultNow(),
}, (t) => [uniqueIndex('weekly_user_week').on(t.userId, t.week), index('weekly_rank_idx').on(t.week, t.coins)]);

export const runs = pgTable('runs', {
  id: id(),
  userId: text('user_id').notNull().references(() => users.id, { onDelete: 'cascade' }),
  day: text('day').notNull(),
  seed: integer('seed').notNull(),
  configVersion: integer('config_version').notNull(),
  startedAt: timestamp('started_at', { withTimezone: true }).notNull().defaultNow(),
  endedAt: timestamp('ended_at', { withTimezone: true }),
  durationMs: integer('duration_ms'),
  score: integer('score').notNull().default(0),
  coins: integer('coins').notNull().default(0),
  status: runStatusEnum('status').notNull().default('active'),
  rejectReason: text('reject_reason'),
  report: jsonb('report'),
  practice: boolean('practice').notNull().default(false), // admin run: no life used, no rewards, not on boards
}, (t) => [index('runs_user_day').on(t.userId, t.day)]);

export const vouchers = pgTable('vouchers', {
  id: id(),
  userId: text('user_id').notNull().references(() => users.id, { onDelete: 'cascade' }),
  kind: voucherKindEnum('kind').notNull(),
  day: text('day'),
  week: text('week'),
  score: integer('score').notNull(), // shawarma best, or weekly coin total
  rank: integer('rank'),
  reward: text('reward').notNull(),
  free: boolean('free').notNull().default(false),
  issuedAt: timestamp('issued_at', { withTimezone: true }).notNull().defaultNow(),
  expiresAt: timestamp('expires_at', { withTimezone: true }).notNull(),
  redeemedAt: timestamp('redeemed_at', { withTimezone: true }),
  redeemedBy: text('redeemed_by'),
  redeemedItem: text('redeemed_item'),
}, (t) => [index('vouchers_user').on(t.userId), uniqueIndex('voucher_score_day').on(t.userId, t.kind, t.day), uniqueIndex('voucher_week').on(t.userId, t.kind, t.week)]);

export const gameConfigs = pgTable('game_configs', {
  version: integer('version').primaryKey(),
  data: jsonb('data').notNull(),
  createdBy: text('created_by'),
  createdAt: created(),
});

export const auditLog = pgTable('audit_log', {
  id: serial('id').primaryKey(),
  actorId: text('actor_id'),
  action: text('action').notNull(),
  target: text('target'),
  details: jsonb('details'),
  createdAt: created(),
});
