import { Inject, Injectable, Logger } from '@nestjs/common';
import { Cron } from '@nestjs/schedule';
import { and, asc, desc, eq, gt, like, or } from 'drizzle-orm';
import { DB, DB_TOKEN } from '../db/db.module';
import { users, vouchers, weeklyCoins } from '../db/schema';
import { Clock, istWeek, previousWeek } from '../common/time';
import { REWARDS } from './config.service';
import { AuditService } from '../common/audit.service';

/**
 * Weekly coin prize: when the week ends (Sunday 11:59 PM IST) the top 3 coin
 * collectors each get an "Any 1 item" voucher (shawarma, BBQ, loaded fries,
 * juice or ice cream). Runs at exactly 12:00 AM IST every Monday, when every player's
 * weekly coins start again from 0 (coins are kept per week). An hourly catch-up covers a
 * server that was asleep at midnight. Each prize round is given once only.
 *
 * The admin can also end the current week early ("End this week now"): this week's top 3
 * get their prize now (round label "YYYY-MM-DD#n") and everyone's coins go back to 0; the
 * Monday prize then counts only coins earned after that.
 */
@Injectable()
export class PrizeService {
  private log = new Logger('WeeklyPrize');
  constructor(@Inject(DB_TOKEN) private db: DB, private clock: Clock, private audit: AuditService) {}

  @Cron('0 0 * * 1', { timeZone: 'Asia/Kolkata' })
  async weeklyJob() {
    const week = previousWeek(istWeek(this.clock.now()));
    const n = await this.award(week);
    this.log.log(`week ${week}: ${n} prize vouchers`);
  }

  /** Catch-up: if the server slept through Monday midnight, give last week's prize now. */
  @Cron('5 * * * *', { timeZone: 'Asia/Kolkata' })
  async catchUp() {
    const week = previousWeek(istWeek(this.clock.now()));
    if (await this.given(week)) return;
    const n = await this.award(week);
    if (n) this.log.log(`week ${week} (catch-up): ${n} prize vouchers`);
  }

  private async given(label: string) {
    const [v] = await this.db.select({ id: vouchers.id }).from(vouchers)
      .where(and(eq(vouchers.kind, 'weekly'), eq(vouchers.week, label))).limit(1);
    return !!v;
  }

  /** Gives the prize for a week's coins. label = the voucher round (default: the week itself). */
  async award(week: string, actorId: string | null = null, label = week) {
    if (await this.given(label)) return 0; // each round once: a later flag must not hand a 4th person a prize
    const top = await this.db
      .select({ userId: weeklyCoins.userId, coins: weeklyCoins.coins })
      .from(weeklyCoins)
      .innerJoin(users, eq(users.id, weeklyCoins.userId))
      .where(and(eq(weeklyCoins.week, week), gt(weeklyCoins.coins, 0), eq(users.flagged, false)))
      .orderBy(desc(weeklyCoins.coins), asc(weeklyCoins.updatedAt))
      .limit(REWARDS.weekly.top);
    const now = this.clock.now();
    let issued = 0;
    for (const [i, row] of top.entries()) {
      const res = await this.db
        .insert(vouchers)
        .values({
          userId: row.userId,
          kind: 'weekly',
          week: label,
          rank: i + 1,
          score: row.coins,
          reward: REWARDS.weekly.reward,
          issuedAt: now,
          expiresAt: new Date(now.getTime() + REWARDS.weekly.validHours * 36e5),
        })
        .onConflictDoNothing()
        .returning();
      issued += res.length;
    }
    if (top.length) await this.audit.log(actorId, 'prize.weekly', label, { issued, winners: top });
    return issued;
  }

  /** Admin: end the current week now. Top 3 get their prize, then every player's weekly coins go to 0. */
  async endWeekNow(actorId: string) {
    const week = istWeek(this.clock.now());
    const earlier = await this.db.select({ week: vouchers.week }).from(vouchers)
      .where(and(eq(vouchers.kind, 'weekly'), or(eq(vouchers.week, week), like(vouchers.week, `${week}#%`))));
    const label = `${week}#${new Set(earlier.map((e) => e.week)).size + 1}`;
    const issued = await this.award(week, actorId, label);
    const reset = await this.db.update(weeklyCoins).set({ coins: 0, updatedAt: this.clock.now() })
      .where(and(eq(weeklyCoins.week, week), gt(weeklyCoins.coins, 0))).returning({ id: weeklyCoins.id });
    await this.audit.log(actorId, 'prize.week_ended_early', label, { issued, reset: reset.length });
    return { week: label, issued, reset: reset.length };
  }
}
