import { BadRequestException, Body, Controller, Delete, Get, Inject, NotFoundException, Param, Patch, Post, Put, Query } from '@nestjs/common';
import { z } from 'zod';
import { and, count, desc, eq, gte, ilike, isNotNull, isNull, gt, sql } from 'drizzle-orm';
import { AdminOnly, AuthUser, CurrentUser } from '../auth/auth.guard';
import { ZodPipe } from '../common/zod.pipe';
import { VouchersService } from '../vouchers/vouchers.service';
import { ConfigService, REWARDS } from '../game/config.service';
import { PrizeService } from '../game/prize.service';
import { DB, DB_TOKEN } from '../db/db.module';
import { dailyEntries, refreshTokens, runs, users, vouchers, weeklyCoins } from '../db/schema';
import { Clock, istDay, istDayStart, istWeek, previousWeek } from '../common/time';
import { AuditService } from '../common/audit.service';

const Token = z.object({ token: z.string().min(10).max(200), item: z.string().optional() });
const Give = z.object({ item: z.string().max(40).optional() });
const Uuid = z.string().uuid();
const UserPatch = z.object({
  role: z.enum(['customer', 'admin']).optional(),
  resetDevice: z.boolean().optional(),
  flagged: z.boolean().optional(),
});

@AdminOnly()
@Controller('admin')
export class AdminController {
  constructor(
    @Inject(DB_TOKEN) private db: DB,
    private vouchers: VouchersService,
    private config: ConfigService,
    private prize: PrizeService,
    private clock: Clock,
    private audit: AuditService,
  ) {}

  /** Counter scanner step 1: show what the QR is worth. */
  @Post('vouchers/verify')
  verify(@Body(new ZodPipe(Token)) b: z.infer<typeof Token>) {
    return this.vouchers.verify(b.token);
  }

  /** Counter scanner step 2: hand over and mark used. Weekly prizes need `item`. */
  @Post('vouchers/redeem')
  redeem(@CurrentUser() u: AuthUser, @Body(new ZodPipe(Token)) b: z.infer<typeof Token>) {
    return this.vouchers.redeem(b.token, u.id, b.item);
  }

  /** Who is signed in to the admin panel. */
  @Get('me')
  async me(@CurrentUser() u: AuthUser) {
    const [row] = await this.db.select({ id: users.id, name: users.name, phone: users.phone }).from(users).where(eq(users.id, u.id));
    return { ...row, role: 'admin' };
  }

  /** Counter: type 4+ digits of the customer's phone, see their vouchers. */
  @Get('customers')
  customers(@Query('phone') phone = '') {
    return this.vouchers.findByPhone(phone);
  }

  /** Counter: everyone with a voucher ready to give now (soonest expiry first). */
  @Get('vouchers/eligible')
  eligible() {
    return this.vouchers.eligible();
  }

  /** Counter: give the reward. Weekly prizes need `item` (what the customer picked). */
  @Post('vouchers/:id/give')
  give(@CurrentUser() u: AuthUser, @Param('id', new ZodPipe(Uuid)) id: string, @Body(new ZodPipe(Give)) b: z.infer<typeof Give>) {
    return this.vouchers.redeemById(id, u.id, b.item);
  }

  /** Counter: everything handed over today (IST). */
  @Get('vouchers/given')
  given() {
    return this.vouchers.given(istDayStart(istDay(this.clock.now())));
  }

  @Get('stats/today')
  async stats() {
    const day = istDay(this.clock.now());
    const one = async (q: Promise<{ n: number }[]>) => Number((await q)[0].n);
    return {
      day,
      players: await one(this.db.select({ n: count() }).from(dailyEntries).where(eq(dailyEntries.day, day))),
      runs: await one(this.db.select({ n: count() }).from(runs).where(and(eq(runs.day, day), eq(runs.practice, false)))),
      rejectedRuns: await one(this.db.select({ n: count() }).from(runs).where(and(eq(runs.day, day), eq(runs.status, 'rejected'), eq(runs.practice, false)))),
      vouchersIssued: await one(this.db.select({ n: count() }).from(vouchers).where(eq(vouchers.day, day))),
      vouchersRedeemed: await one(this.db.select({ n: count() }).from(vouchers).where(gte(vouchers.redeemedAt, istDayStart(day)))),
      vouchersActive: await one(
        this.db.select({ n: count() }).from(vouchers).where(and(isNull(vouchers.redeemedAt), gt(vouchers.expiresAt, this.clock.now()))),
      ),
      newPlayers: await one(this.db.select({ n: count() }).from(users).where(gte(users.createdAt, istDayStart(day)))),
      totalPlayers: await one(this.db.select({ n: count() }).from(users)),
      freeShawarmas: {
        used: await one(this.db.select({ n: count() }).from(vouchers).where(and(eq(vouchers.day, day), eq(vouchers.free, true)))),
        cap: REWARDS.freeDailyCap,
      },
    };
  }

  @Get('users')
  async users(@Query('phone') phone?: string, @Query('q') q?: string) {
    const text = (q ?? phone ?? '').trim().slice(0, 40);
    const digits = text.replace(/\D/g, '');
    return this.db
      .select({ id: users.id, phone: users.phone, name: users.name, role: users.role, flagged: users.flagged, hasDevice: isNotNull(users.deviceId), createdAt: users.createdAt })
      .from(users)
      .where(!text ? undefined : digits.length >= 3 ? ilike(users.phone, `%${digits}%`) : ilike(users.name, `%${text.replace(/[%_\\]/g, '')}%`))
      .orderBy(desc(users.createdAt))
      .limit(50);
  }

  /** One player: today, this week, vouchers, last runs. */
  @Get('users/:id')
  async user(@Param('id', new ZodPipe(Uuid)) id: string) {
    const [u] = await this.db.select().from(users).where(eq(users.id, id));
    if (!u) throw new NotFoundException({ code: 'USER_NOT_FOUND' });
    const now = this.clock.now();
    const day = istDay(now);
    const week = istWeek(now);
    const [entry] = await this.db.select().from(dailyEntries).where(and(eq(dailyEntries.userId, id), eq(dailyEntries.day, day)));
    const [wc] = await this.db.select().from(weeklyCoins).where(and(eq(weeklyCoins.userId, id), eq(weeklyCoins.week, week)));
    const lastRuns = await this.db
      .select({ id: runs.id, day: runs.day, startedAt: runs.startedAt, durationMs: runs.durationMs, score: runs.score, coins: runs.coins, status: runs.status, rejectReason: runs.rejectReason })
      .from(runs)
      .where(eq(runs.userId, id))
      .orderBy(desc(runs.startedAt))
      .limit(15);
    const found = await this.vouchers.findByPhone(u.phone);
    return {
      id: u.id,
      phone: u.phone,
      name: u.name,
      role: u.role,
      flagged: u.flagged,
      hasDevice: u.deviceId !== null,
      createdAt: u.createdAt,
      today: { livesUsed: entry?.livesUsed ?? 0, best: entry?.bestScore ?? 0, locked: !!entry?.lockedAt, coins: entry?.coins ?? 0 },
      weekCoins: wc?.coins ?? 0,
      weeklyWins: await this.db
        .select({ week: vouchers.week, rank: vouchers.rank, coins: vouchers.score, redeemedAt: vouchers.redeemedAt, redeemedItem: vouchers.redeemedItem, expiresAt: vouchers.expiresAt })
        .from(vouchers)
        .where(and(eq(vouchers.userId, id), eq(vouchers.kind, 'weekly')))
        .orderBy(desc(vouchers.week)),
      runs: lastRuns,
      vouchers: found.find((f) => f.id === u.id)?.vouchers ?? [],
    };
  }

  @Patch('users/:id')
  async patchUser(@CurrentUser() u: AuthUser, @Param('id', new ZodPipe(Uuid)) id: string, @Body(new ZodPipe(UserPatch)) b: z.infer<typeof UserPatch>) {
    if (b.role === 'customer' && id === u.id) throw new BadRequestException({ code: 'CANNOT_DEMOTE_SELF' });
    const set: Partial<typeof users.$inferInsert> = {};
    if (b.role) set.role = b.role;
    if (b.flagged !== undefined) set.flagged = b.flagged;
    if (b.resetDevice) set.deviceId = null;
    const [row] = await this.db.update(users).set(set).where(eq(users.id, id)).returning();
    if (!row) throw new NotFoundException({ code: 'USER_NOT_FOUND' });
    if (b.resetDevice || b.role) await this.db.update(refreshTokens).set({ revokedAt: this.clock.now() }).where(eq(refreshTokens.userId, id));
    await this.audit.log(u.id, 'user.patch', id, b);
    return { id: row.id, role: row.role, flagged: row.flagged, hasDevice: row.deviceId !== null };
  }

  /** Remove a player and all their data (runs, coins, vouchers, sessions). Their phone goes back
   *  to the sign-in page; the number can then sign up again as a new player. */
  @Delete('users/:id')
  async deleteUser(@CurrentUser() u: AuthUser, @Param('id', new ZodPipe(Uuid)) id: string) {
    if (id === u.id) throw new BadRequestException({ code: 'CANNOT_DELETE_SELF' });
    const [row] = await this.db.delete(users).where(eq(users.id, id)).returning({ id: users.id, phone: users.phone, name: users.name });
    if (!row) throw new NotFoundException({ code: 'USER_NOT_FOUND' });
    await this.audit.log(u.id, 'user.delete', id, { name: row.name, phone: '··' + row.phone.slice(-2) });
    return { id: row.id, deleted: true };
  }

  @Get('runs/rejected')
  rejected() {
    return this.db
      .select({
        id: runs.id, day: runs.day, endedAt: runs.endedAt, durationMs: runs.durationMs, rejectReason: runs.rejectReason,
        userId: users.id, name: users.name, phone: users.phone, flagged: users.flagged,
      })
      .from(runs)
      .innerJoin(users, eq(users.id, runs.userId))
      .where(and(eq(runs.status, 'rejected'), eq(runs.practice, false)))
      .orderBy(desc(runs.endedAt))
      .limit(50);
  }

  /**
   * How far players get: scores of valid runs in the last `days` days (default 7).
   * Used to tune difficulty so most players stop by 53.
   */
  @Get('stats/scores')
  async scores(@Query('days') daysQ?: string) {
    const days = Math.min(Math.max(Number(daysQ) || 7, 1), 90);
    const since = new Date(this.clock.now().getTime() - days * 864e5);
    const res = await this.db.execute(sql`
      select count(*)::int as runs,
             coalesce(percentile_cont(0.5) within group (order by score), 0)::float as median,
             coalesce(percentile_cont(0.9) within group (order by score), 0)::float as p90,
             coalesce(max(score), 0)::int as best,
             coalesce(avg(score), 0)::float as average,
             count(*) filter (where score > 53)::int as over53,
             coalesce(avg(least(score, ${REWARDS.price})), 0)::float as "avgOff"
      from runs where status = 'valid' and not practice and ended_at >= ${since}`);
    const buckets = await this.db.execute(sql`
      select least(score / 10, 6)::int as b, count(*)::int as n
      from runs where status = 'valid' and not practice and ended_at >= ${since} group by 1 order by 1`);
    const row = res.rows[0] as any;
    const counts = Array(7).fill(0);
    for (const r of buckets.rows as any[]) counts[r.b] = r.n;
    return {
      days,
      runs: row.runs,
      median: Math.round(row.median),
      p90: Math.round(row.p90),
      best: row.best,
      average: Math.round(row.average * 10) / 10,
      over53: row.over53,
      avgOff: Math.round(row.avgOff),
      buckets: counts.map((n, i) => ({ label: i < 6 ? `${i * 10}-${i * 10 + 9}` : '60+', n })),
    };
  }

  /** Reward rules and weekly prize items, for the counter screen. */
  @Get('rewards')
  rewards() {
    return REWARDS;
  }

  @Get('config')
  getConfig() {
    return this.config.current();
  }

  @Put('config')
  putConfig(@CurrentUser() u: AuthUser, @Body() patch: unknown) {
    return this.config.publish(patch, u.id);
  }

  /** Every week's coin prize winners (newest week first), for the Players page. */
  @Get('weekly/winners')
  async winners() {
    const rows = await this.db
      .select({
        week: vouchers.week, rank: vouchers.rank, coins: vouchers.score, userId: users.id, name: users.name, phone: users.phone,
        redeemedAt: vouchers.redeemedAt, redeemedItem: vouchers.redeemedItem, expiresAt: vouchers.expiresAt,
      })
      .from(vouchers)
      .innerJoin(users, eq(users.id, vouchers.userId))
      .where(eq(vouchers.kind, 'weekly'))
      .orderBy(desc(vouchers.issuedAt), desc(vouchers.week), vouchers.rank)
      .limit(3 * 104); // two years of weeks
    const weeks: { week: string; winners: typeof rows }[] = [];
    for (const r of rows) {
      const last = weeks[weeks.length - 1];
      if (last?.week === r.week) last.winners.push(r);
      else weeks.push({ week: r.week!, winners: [r] });
    }
    return weeks;
  }

  /** End the current week now: this week's top 3 get their prize and every player's coins go to 0. */
  @Post('weekly/end-now')
  endNow(@CurrentUser() u: AuthUser) {
    return this.prize.endWeekNow(u.id);
  }

  /** Run the weekly prize by hand (default: last week). Safe to repeat. */
  @Post('weekly/award')
  async award(@CurrentUser() u: AuthUser, @Query('week') week?: string) {
    const w = week ?? previousWeek(istWeek(this.clock.now()));
    return { week: w, issued: await this.prize.award(w, u.id) };
  }
}
