import { Inject, Injectable } from '@nestjs/common';
import { and, asc, desc, eq, gt, sql } from 'drizzle-orm';
import { DB, DB_TOKEN } from '../db/db.module';
import { dailyEntries, users, weeklyCoins } from '../db/schema';

/** "Arun ··47" - first name + last 2 digits of the phone, nothing more. */
const display = (name: string, phone: string) => `${name.split(' ')[0]} ··${phone.slice(-2)}`;

@Injectable()
export class LeaderboardService {
  constructor(@Inject(DB_TOKEN) private db: DB) {}

  /** Today's best shawarma score. Ties: whoever reached it first. */
  async shawarma(day: string, limit = 20) {
    const rows = await this.db
      .select({ userId: users.id, name: users.name, phone: users.phone, score: dailyEntries.bestScore })
      .from(dailyEntries)
      .innerJoin(users, eq(users.id, dailyEntries.userId))
      .where(and(eq(dailyEntries.day, day), gt(dailyEntries.bestScore, 0), eq(users.flagged, false)))
      .orderBy(desc(dailyEntries.bestScore), asc(dailyEntries.bestAt))
      .limit(limit);
    const [{ total }] = await this.db
      .select({ total: sql<number>`count(*)::int` })
      .from(dailyEntries)
      .where(and(eq(dailyEntries.day, day), gt(dailyEntries.bestScore, 0)));
    return { day, total, rows: rows.map((r, i) => ({ rank: i + 1, userId: r.userId, name: display(r.name, r.phone), score: r.score })) };
  }

  /** This week's coins (Monday-Sunday IST). Top 3 win the Sunday prize. */
  async coins(week: string, limit = 20) {
    const rows = await this.db
      .select({ userId: users.id, name: users.name, phone: users.phone, coins: weeklyCoins.coins })
      .from(weeklyCoins)
      .innerJoin(users, eq(users.id, weeklyCoins.userId))
      .where(and(eq(weeklyCoins.week, week), gt(weeklyCoins.coins, 0), eq(users.flagged, false)))
      .orderBy(desc(weeklyCoins.coins), asc(weeklyCoins.updatedAt))
      .limit(limit);
    const [{ total }] = await this.db
      .select({ total: sql<number>`count(*)::int` })
      .from(weeklyCoins)
      .where(and(eq(weeklyCoins.week, week), gt(weeklyCoins.coins, 0)));
    return { week, total, rows: rows.map((r, i) => ({ rank: i + 1, userId: r.userId, name: display(r.name, r.phone), score: r.coins })) };
  }

  async myRanks(userId: string, day: string, week: string) {
    const s = await this.db.execute(sql`
      select 1 + count(*)::int as rank from daily_entries d join users u on u.id = d.user_id
      where d.day = ${day} and u.flagged = false and d.best_score > 0 and (
        d.best_score > (select best_score from daily_entries where user_id = ${userId} and day = ${day})
        or (d.best_score = (select best_score from daily_entries where user_id = ${userId} and day = ${day})
            and d.best_at < (select best_at from daily_entries where user_id = ${userId} and day = ${day})))`);
    const c = await this.db.execute(sql`
      select 1 + count(*)::int as rank from weekly_coins w join users u on u.id = w.user_id
      where w.week = ${week} and u.flagged = false and w.coins > 0 and (
        w.coins > (select coins from weekly_coins where user_id = ${userId} and week = ${week})
        or (w.coins = (select coins from weekly_coins where user_id = ${userId} and week = ${week})
            and w.updated_at < (select updated_at from weekly_coins where user_id = ${userId} and week = ${week})))`);
    const [me] = await this.db.select().from(dailyEntries).where(and(eq(dailyEntries.userId, userId), eq(dailyEntries.day, day)));
    const [mc] = await this.db.select().from(weeklyCoins).where(and(eq(weeklyCoins.userId, userId), eq(weeklyCoins.week, week)));
    return {
      shawarma: me && me.bestScore > 0 ? Number((s.rows[0] as any).rank) : null,
      coins: mc && mc.coins > 0 ? Number((c.rows[0] as any).rank) : null,
    };
  }
}
