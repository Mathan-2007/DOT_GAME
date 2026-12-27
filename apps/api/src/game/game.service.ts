import { BadRequestException, ForbiddenException, Inject, Injectable, NotFoundException } from '@nestjs/common';
import { and, count, eq, sql } from 'drizzle-orm';
import { randomInt } from 'crypto';
import { RunReport, validateRun } from '@dotboard/sim';
import { DB, DB_TOKEN } from '../db/db.module';
import { dailyEntries, runs, users, vouchers, weeklyCoins } from '../db/schema';
import { Clock, istDay, istWeek, nextIstMidnight, weekEndsAt } from '../common/time';
import { ConfigService, REWARDS } from './config.service';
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

  /** Spends a life immediately. Closing the app does not give it back. */
  async startRun(userId: string) {
    const now = this.clock.now();
    const day = istDay(now);
    const cfg = await this.config.current();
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

    // all 3 lives used and this was the last active run -> lock the day automatically
    let voucher = null;
    if (result.livesUsed >= LIVES) {
      const [{ active }] = await this.db
        .select({ active: count() })
        .from(runs)
        .where(and(eq(runs.userId, userId), eq(runs.day, run.day), eq(runs.status, 'active')));
      if (Number(active) === 0) voucher = (await this.lockDay(userId, run.day)).voucher;
    }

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

  /** Finalise best-of-3 and issue the reward voucher (12 h). Safe to call twice. */
  async lockDay(userId: string, day = istDay(this.clock.now())) {
    const now = this.clock.now();
    const out = await this.db.transaction(async (tx) => {
      await tx.insert(dailyEntries).values({ userId, day }).onConflictDoNothing();
      const [entry] = await tx
        .select()
        .from(dailyEntries)
        .where(and(eq(dailyEntries.userId, userId), eq(dailyEntries.day, day)))
        .for('update');
      if (!entry.lockedAt) await tx.update(dailyEntries).set({ lockedAt: now }).where(eq(dailyEntries.id, entry.id));

      const [existing] = await tx
        .select()
        .from(vouchers)
        .where(and(eq(vouchers.userId, userId), eq(vouchers.kind, 'score'), eq(vouchers.day, day)));
      if (existing) return { best: entry.bestScore, voucher: existing };

      let tier = REWARDS.tiers.find((t) => entry.bestScore >= t.min);
      if (!tier) return { best: entry.bestScore, voucher: null };
      if (tier.free) {
        // shop-wide daily cap on free shawarmas; serialise with an advisory lock per day
        await tx.execute(sql`select pg_advisory_xact_lock(hashtext(${'free:' + day}))`);
        const [{ n }] = await tx
          .select({ n: count() })
          .from(vouchers)
          .where(and(eq(vouchers.kind, 'score'), eq(vouchers.day, day), eq(vouchers.free, true)));
        if (Number(n) >= REWARDS.freeDailyCap) tier = REWARDS.tiers.find((t) => !t.free)!;
      }
      const [v] = await tx
        .insert(vouchers)
        .values({
          userId,
          kind: 'score',
          day,
          score: entry.bestScore,
          reward: tier.reward,
          free: tier.free,
          issuedAt: now,
          expiresAt: new Date(now.getTime() + REWARDS.scoreVoucherHours * 36e5),
        })
        .returning();
      return { best: entry.bestScore, voucher: v };
    });
    return { bestToday: out.best, voucher: out.voucher ? this.vouchers.view(out.voucher) : null };
  }

  async today(userId: string) {
    const now = this.clock.now();
    const day = istDay(now);
    const week = istWeek(now);
    const [user] = await this.db.select({ name: users.name, role: users.role }).from(users).where(eq(users.id, userId));
    const [entry] = await this.db.select().from(dailyEntries).where(and(eq(dailyEntries.userId, userId), eq(dailyEntries.day, day)));
    const [wc] = await this.db.select().from(weeklyCoins).where(and(eq(weeklyCoins.userId, userId), eq(weeklyCoins.week, week)));
    const ranks = await this.boards.myRanks(userId, day, week);
    const wallet = await this.vouchers.mine(userId);
    return {
      user,
      day,
      livesLeft: entry ? Math.max(0, LIVES - entry.livesUsed) : LIVES,
      nextLivesAt: nextIstMidnight(now),
      bestToday: entry?.bestScore ?? 0,
      locked: !!entry?.lockedAt,
      shawarmaRank: ranks.shawarma,
      coinsThisWeek: wc?.coins ?? 0,
      coinRank: ranks.coins,
      weekEndsAt: weekEndsAt(week),
      activeVouchers: wallet.filter((v) => v.status === 'active'),
    };
  }
}
