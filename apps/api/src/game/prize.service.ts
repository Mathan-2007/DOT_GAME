import { Inject, Injectable, Logger } from '@nestjs/common';
import { Cron } from '@nestjs/schedule';
import { and, asc, desc, eq, gt } from 'drizzle-orm';
import { DB, DB_TOKEN } from '../db/db.module';
import { users, vouchers, weeklyCoins } from '../db/schema';
import { Clock, istWeek, previousWeek } from '../common/time';
import { REWARDS } from './config.service';
import { AuditService } from '../common/audit.service';

/**
 * Weekly coin prize: when the week ends (Sunday 11:59 PM IST) the top 3 coin
 * collectors each get an "Any 1 item" voucher (shawarma, BBQ, loaded fries,
 * juice or ice cream). Runs at exactly 12:00 AM IST every Monday, when every player's
 * weekly coins start again from 0 (coins are kept per week). Safe to run twice.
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

  async award(week: string, actorId: string | null = null) {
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
          week,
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
    await this.audit.log(actorId, 'prize.weekly', week, { issued, winners: top });
    return issued;
  }
}
