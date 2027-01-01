import { BadRequestException, ForbiddenException, Inject, Injectable, NotFoundException } from '@nestjs/common';
import { and, count, eq, isNull, sql } from 'drizzle-orm';
import { randomInt } from 'crypto';
import { RunReport, validateRun } from '@dotboard/sim';
import { DB, DB_TOKEN } from '../db/db.module';
import { dailyEntries, runs, users, vouchers, weeklyCoins } from '../db/schema';
import { Clock, istDay, istWeek, nextIstMidnight, weekEndsAt } from '../common/time';
import { ConfigService, FeatureLevel, REWARDS, scoreReward } from './config.service';
import { VouchersService } from '../vouchers/vouchers.service';
import { LeaderboardService } from '../leaderboard/leaderboard.service';
import { AuditService } from '../common/audit.service';

const LIVES = 3;

@Injectable()
export class GameService {
  constructor(
    @Inject(DB_TOKEN) private db: DB,
    private clock: Clock,
    private config: ConfigService,
    private vouchers: VouchersService,
    private boards: LeaderboardService,
    private audit: AuditService,
  ) {}

  private async isAdmin(userId: string) {
    const [u] = await this.db.select({ role: users.role }).from(users).where(eq(users.id, userId));
    return u?.role === 'admin';
  }

  /** Spends a life immediately. Closing the app does not give it back. Admins play practice runs: no life used. */
  async startRun(userId: string, features: FeatureLevel = 0) {
    const now = this.clock.now();
    const day = istDay(now);
    const cfg = await this.config.forRun(features);
    if (await this.isAdmin(userId)) {
      const seed = randomInt(1, 2 ** 31 - 1);
      const [run] = await this.db.insert(runs).values({ userId, day, seed, configVersion: cfg.version, startedAt: now, practice: true }).returning();
      return { runId: run.id, seed, config: cfg, startedAt: run.startedAt, livesLeft: LIVES, practice: true };
    }
    return this.db.transaction(async (tx) => {
      await tx.insert(dailyEntries).values({ userId, day }).onConflictDoNothing();
      const [entry] = await tx
        .select()
        .from(dailyEntries)
        .where(and(eq(dailyEntries.userId, userId), eq(dailyEntries.day, day)))
        .for('update');
      if (entry.lockedAt) throw new ForbiddenException({ code: 'DAY_LOCKED' });
      if (entry.livesUsed >= LIVES) throw new ForbiddenException({ code: 'NO_LIVES', nextLivesAt: nextIstMidnight(now) });
      await tx.update(dailyEntries).set({ livesUsed: entry.livesUsed + 1 }).where(eq(dailyEntries.id, entry.id));
      const seed = randomInt(1, 2 ** 31 - 1);
      const [run] = await tx.insert(runs).values({ userId, day, seed, configVersion: cfg.version, startedAt: now }).returning();
      return { runId: run.id, seed, config: cfg, startedAt: run.startedAt, livesLeft: LIVES - entry.livesUsed - 1 };
    });
  }

  async endRun(userId: string, runId: string, report: RunReport) {
    const now = this.clock.now();
    const [run] = await this.db.select().from(runs).where(and(eq(runs.id, runId), eq(runs.userId, userId)));
    if (!run) throw new NotFoundException({ code: 'RUN_NOT_FOUND' });
    if (run.status !== 'active') throw new BadRequestException({ code: 'RUN_ALREADY_ENDED' });

    const cfg = await this.config.get(run.configVersion);
    const wall = now.getTime() - run.startedAt.getTime();
    const verdict = validateRun(run.seed, report, wall, cfg);

    if (run.practice) {
      // admin practice: still checked, but no coins, no best score, no voucher, never on the boards
      await this.db
        .update(runs)
        .set({ status: verdict.ok ? 'valid' : 'rejected', endedAt: now, durationMs: Math.round(report.durationMs), score: verdict.score, coins: 0, rejectReason: verdict.ok ? null : verdict.reasons.join(','), report: report as any })
        .where(eq(runs.id, run.id));
      return { status: verdict.ok ? 'valid' : 'rejected', score: verdict.score, coins: 0, reasons: verdict.ok ? undefined : verdict.reasons, bestToday: 0, livesLeft: LIVES, voucher: null, practice: true };
    }

    const result = await this.db.transaction(async (tx) => {
      const [entry] = await tx
        .select()
        .from(dailyEntries)
        .where(and(eq(dailyEntries.userId, userId), eq(dailyEntries.day, run.day)))
        .for('update');
      let coinsAdded = 0;
      if (verdict.ok) {
        coinsAdded = Math.max(0, Math.min(verdict.coins, cfg.coins.dailyCap - entry.coins));
        const better = verdict.score > entry.bestScore;
        await tx
          .update(dailyEntries)
          .set({ coins: entry.coins + coinsAdded, ...(better ? { bestScore: verdict.score, bestAt: now } : {}) })
          .where(eq(dailyEntries.id, entry.id));
        // the day's voucher: made after the first scoring run (12 h clock starts then),
        // raised when a later run beats it; the expiry never moves
        if (better) await this.syncScoreVoucher(tx, userId, run.day, verdict.score, now);
        if (coinsAdded > 0) {
          await tx
            .insert(weeklyCoins)
            .values({ userId, week: istWeek(run.startedAt), coins: coinsAdded, updatedAt: now })
            .onConflictDoUpdate({
              target: [weeklyCoins.userId, weeklyCoins.week],
              set: { coins: sql`${weeklyCoins.coins} + ${coinsAdded}`, updatedAt: now },
            });
        }
      } else {
        await tx.update(users).set({ flagged: true }).where(eq(users.id, userId));
      }
      await tx
        .update(runs)
        .set({
          status: verdict.ok ? 'valid' : 'rejected',
          endedAt: now,
          durationMs: Math.round(report.durationMs),
          score: verdict.score,
          coins: coinsAdded,
          rejectReason: verdict.ok ? null : verdict.reasons.join(','),
          report: report as any,
        })
        .where(eq(runs.id, run.id));
      return { livesUsed: entry.livesUsed, coinsAdded, best: Math.max(entry.bestScore, verdict.ok ? verdict.score : 0) };
    });

    if (!verdict.ok) await this.audit.log(userId, 'run.rejected', run.id, verdict.reasons);

    // all 3 lives used and this was the last active run -> the day is over
    if (result.livesUsed >= LIVES) {
      const [{ active }] = await this.db
        .select({ active: count() })
        .from(runs)
        .where(and(eq(runs.userId, userId), eq(runs.day, run.day), eq(runs.status, 'active')));
      if (Number(active) === 0) await this.lockDay(userId, run.day);
    }
    const voucher = await this.dayVoucher(userId, run.day);

    return {
      status: verdict.ok ? 'valid' : 'rejected',
      score: verdict.score,
      coins: result.coinsAdded,
      reasons: verdict.ok ? undefined : verdict.reasons,
      bestToday: result.best,
      livesLeft: Math.max(0, LIVES - result.livesUsed),
      voucher,
    };
  }

  /** Ends the day early (no more runs today). The voucher already exists from the runs. Safe to call twice. */
  async lockDay(userId: string, day = istDay(this.clock.now())) {
    const now = this.clock.now();
    await this.db.insert(dailyEntries).values({ userId, day }).onConflictDoNothing();
    const [entry] = await this.db
      .update(dailyEntries)
      .set({ lockedAt: now })
      .where(and(eq(dailyEntries.userId, userId), eq(dailyEntries.day, day), isNull(dailyEntries.lockedAt)))
      .returning();
    const best = entry?.bestScore ?? (await this.db.select().from(dailyEntries).where(and(eq(dailyEntries.userId, userId), eq(dailyEntries.day, day))))[0]?.bestScore ?? 0;
    return { bestToday: best, voucher: await this.dayVoucher(userId, day) };
  }

  /** The score voucher for that day (any status), as the app shows it. */
  private async dayVoucher(userId: string, day: string) {
    const [v] = await this.db.select().from(vouchers).where(and(eq(vouchers.userId, userId), eq(vouchers.kind, 'score'), eq(vouchers.day, day)));
    return v ? this.vouchers.view(v) : null;
  }

  /**
   * Called inside endRun's transaction (the day row is locked FOR UPDATE, so one user's runs never race).
   * No voucher yet -> create it, valid 12 h from now. Active voucher and a better score -> raise the reward,
   * keep the expiry. Given or expired -> leave it alone.
   */
  private async syncScoreVoucher(tx: any, userId: string, day: string, best: number, now: Date) {
    const [existing] = await tx
      .select()
      .from(vouchers)
      .where(and(eq(vouchers.userId, userId), eq(vouchers.kind, 'score'), eq(vouchers.day, day)))
      .for('update');
    if (existing && (existing.redeemedAt || existing.expiresAt <= now || best <= existing.score)) return;

    let reward = scoreReward(best, true);
    if (!reward) return;
    if (reward.free && !existing?.free) {
      // shop-wide daily cap on free shawarmas; serialise with an advisory lock per day
      await tx.execute(sql`select pg_advisory_xact_lock(hashtext(${'free:' + day}))`);
      const [{ n }] = await tx
        .select({ n: count() })
        .from(vouchers)
        .where(and(eq(vouchers.kind, 'score'), eq(vouchers.day, day), eq(vouchers.free, true)));
      if (Number(n) >= REWARDS.freeDailyCap) reward = scoreReward(best, false)!;
    }
    if (existing) {
      await tx.update(vouchers).set({ score: best, reward: reward.reward, free: reward.free }).where(eq(vouchers.id, existing.id));
    } else {
      await tx.insert(vouchers).values({
        userId,
        kind: 'score',
        day,
        score: best,
        reward: reward.reward,
        free: reward.free,
        issuedAt: now,
        expiresAt: new Date(now.getTime() + REWARDS.scoreVoucherHours * 36e5),
      });
    }
  }

  async today(userId: string) {
    const now = this.clock.now();
    const day = istDay(now);
    const week = istWeek(now);
    const [user] = await this.db.select({ name: users.name, role: users.role, phone: users.phone }).from(users).where(eq(users.id, userId));
    const [entry] = await this.db.select().from(dailyEntries).where(and(eq(dailyEntries.userId, userId), eq(dailyEntries.day, day)));
    const [wc] = await this.db.select().from(weeklyCoins).where(and(eq(weeklyCoins.userId, userId), eq(weeklyCoins.week, week)));
    const ranks = await this.boards.myRanks(userId, day, week);
    const wallet = await this.vouchers.mine(userId);
    const practice = user?.role === 'admin';
    return {
      user,
      day,
      practice, // admins: unlimited practice runs
      livesLeft: practice ? LIVES : entry ? Math.max(0, LIVES - entry.livesUsed) : LIVES,
      nextLivesAt: nextIstMidnight(now),
      bestToday: entry?.bestScore ?? 0,
      locked: !practice && !!entry?.lockedAt,
      shawarmaRank: ranks.shawarma,
      coinsThisWeek: wc?.coins ?? 0,
      coinRank: ranks.coins,
      weekEndsAt: weekEndsAt(week),
      activeVouchers: wallet.filter((v) => v.status === 'active'),
    };
  }
}
