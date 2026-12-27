import { Body, Controller, Get, Inject, NotFoundException, Param, Patch, Post, Put, Query } from '@nestjs/common';
import { z } from 'zod';
import { and, count, desc, eq, ilike, isNotNull, sql } from 'drizzle-orm';
import { AdminOnly, AuthUser, CurrentUser } from '../auth/auth.guard';
import { ZodPipe } from '../common/zod.pipe';
import { VouchersService } from '../vouchers/vouchers.service';
import { ConfigService, REWARDS } from '../game/config.service';
import { PrizeService } from '../game/prize.service';
import { DB, DB_TOKEN } from '../db/db.module';
import { dailyEntries, refreshTokens, runs, users, vouchers } from '../db/schema';
import { Clock, istDay, istWeek, previousWeek } from '../common/time';
import { AuditService } from '../common/audit.service';

const Token = z.object({ token: z.string().min(10).max(200), item: z.string().optional() });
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

  @Get('stats/today')
  async stats() {
    const day = istDay(this.clock.now());
    const one = async (q: Promise<{ n: number }[]>) => Number((await q)[0].n);
    return {
      day,
      players: await one(this.db.select({ n: count() }).from(dailyEntries).where(eq(dailyEntries.day, day))),
      runs: await one(this.db.select({ n: count() }).from(runs).where(eq(runs.day, day))),
      rejectedRuns: await one(this.db.select({ n: count() }).from(runs).where(and(eq(runs.day, day), eq(runs.status, 'rejected')))),
      vouchersIssued: await one(this.db.select({ n: count() }).from(vouchers).where(eq(vouchers.day, day))),
      vouchersRedeemed: await one(
        this.db.select({ n: count() }).from(vouchers).where(and(isNotNull(vouchers.redeemedAt), sql`${vouchers.redeemedAt} >= now() - interval '1 day'`)),
      ),
      freeShawarmas: {
        used: await one(this.db.select({ n: count() }).from(vouchers).where(and(eq(vouchers.day, day), eq(vouchers.free, true)))),
        cap: REWARDS.freeDailyCap,
      },
    };
  }

  @Get('users')
  async users(@Query('phone') phone?: string) {
    return this.db
      .select({ id: users.id, phone: users.phone, name: users.name, role: users.role, flagged: users.flagged, hasDevice: isNotNull(users.deviceId), createdAt: users.createdAt })
      .from(users)
      .where(phone ? ilike(users.phone, `%${phone.replace(/\D/g, '')}%`) : undefined)
      .orderBy(desc(users.createdAt))
      .limit(50);
  }

  @Patch('users/:id')
  async patchUser(@CurrentUser() u: AuthUser, @Param('id') id: string, @Body(new ZodPipe(UserPatch)) b: z.infer<typeof UserPatch>) {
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

  @Get('runs/rejected')
  rejected() {
    return this.db.select().from(runs).where(eq(runs.status, 'rejected')).orderBy(desc(runs.endedAt)).limit(50);
  }

  @Get('config')
  getConfig() {
    return this.config.current();
  }

  @Put('config')
  putConfig(@CurrentUser() u: AuthUser, @Body() patch: unknown) {
    return this.config.publish(patch, u.id);
  }

  /** Run the weekly prize by hand (default: last week). Safe to repeat. */
  @Post('weekly/award')
  async award(@CurrentUser() u: AuthUser, @Query('week') week?: string) {
    const w = week ?? previousWeek(istWeek(this.clock.now()));
    return { week: w, issued: await this.prize.award(w, u.id) };
  }
}
