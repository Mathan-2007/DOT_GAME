import { BadRequestException, Inject, Injectable, NotFoundException } from '@nestjs/common';
import { and, desc, eq, gt, gte, inArray, isNull, like } from 'drizzle-orm';
import { createHmac, timingSafeEqual } from 'crypto';
import { DB, DB_TOKEN } from '../db/db.module';
import { users, vouchers } from '../db/schema';
import { Clock } from '../common/time';
import { AuditService } from '../common/audit.service';
import { REWARDS, payFor } from '../game/config.service';

type VoucherRow = typeof vouchers.$inferSelect;

@Injectable()
export class VouchersService {
  constructor(@Inject(DB_TOKEN) private db: DB, private clock: Clock, private audit: AuditService) {}

  private sig(id: string) {
    return createHmac('sha256', process.env.VOUCHER_SECRET ?? 'dev-voucher-secret').update(id).digest('base64url').slice(0, 22);
  }

  /** What goes inside the QR code. */
  token(id: string) {
    return `DB1.${id}.${this.sig(id)}`;
  }

  private parse(token: string): string {
    const [ver, id, sig] = token.split('.');
    if (ver !== 'DB1' || !id || !sig) throw new BadRequestException({ code: 'QR_INVALID' });
    const a = Buffer.from(sig);
    const b = Buffer.from(this.sig(id));
    if (a.length !== b.length || !timingSafeEqual(a, b)) throw new BadRequestException({ code: 'QR_INVALID' });
    return id;
  }

  /** 4-character code shown in the app and in the admin panel, so the counter can match them. */
  code(id: string) {
    return id.replace(/-/g, '').slice(0, 4).toUpperCase();
  }

  status(v: VoucherRow): 'active' | 'redeemed' | 'expired' {
    if (v.redeemedAt) return 'redeemed';
    return v.expiresAt <= this.clock.now() ? 'expired' : 'active';
  }

  view(v: VoucherRow) {
    const status = this.status(v);
    return {
      id: v.id,
      code: this.code(v.id),
      kind: v.kind,
      reward: v.reward,
      score: v.score,
      rank: v.rank,
      day: v.day,
      week: v.week,
      issuedAt: v.issuedAt,
      expiresAt: v.expiresAt,
      redeemedAt: v.redeemedAt,
      redeemedItem: v.redeemedItem,
      free: v.free,
      /** ₹ the customer still pays for a shawarma (score vouchers) */
      pay: payFor(v.kind, v.reward, v.free),
      status,
      qr: status === 'active' ? this.token(v.id) : null,
      items: v.kind === 'weekly' ? REWARDS.weekly.items : undefined,
    };
  }

  async mine(userId: string) {
    const rows = await this.db.select().from(vouchers).where(eq(vouchers.userId, userId)).orderBy(desc(vouchers.issuedAt)).limit(50);
    return rows.map((v) => this.view(v));
  }

  async verify(token: string) {
    const id = this.parse(token);
    const [row] = await this.db
      .select({ v: vouchers, name: users.name, phone: users.phone })
      .from(vouchers)
      .innerJoin(users, eq(users.id, vouchers.userId))
      .where(eq(vouchers.id, id));
    if (!row) throw new NotFoundException({ code: 'VOUCHER_NOT_FOUND' });
    return { ...this.view(row.v), customer: { name: row.name, phoneLast4: row.phone.slice(-4) } };
  }

  /** Old QR flow: the token carries the voucher id. */
  async redeem(token: string, adminId: string, item?: string) {
    return this.redeemById(this.parse(token), adminId, item);
  }

  /**
   * Counter: hand the reward over and mark the voucher used. One UPDATE with the
   * "not used, not expired" check in its WHERE, so two clicks can never both succeed.
   */
  async redeemById(id: string, adminId: string, item?: string) {
    const now = this.clock.now();
    const [row] = await this.db.select().from(vouchers).where(eq(vouchers.id, id));
    if (!row) throw new NotFoundException({ code: 'VOUCHER_NOT_FOUND' });
    if (row.kind === 'weekly' && (!item || !REWARDS.weekly.items.includes(item))) {
      throw new BadRequestException({ code: 'PICK_ITEM', items: REWARDS.weekly.items });
    }
    const updated = await this.db
      .update(vouchers)
      .set({ redeemedAt: now, redeemedBy: adminId, redeemedItem: row.kind === 'weekly' ? item! : null })
      .where(and(eq(vouchers.id, id), isNull(vouchers.redeemedAt), gt(vouchers.expiresAt, now)))
      .returning();
    if (!updated.length) throw new BadRequestException({ code: this.status(row) === 'redeemed' ? 'ALREADY_REDEEMED' : 'EXPIRED' });
    await this.audit.log(adminId, 'voucher.redeem', id, { item });
    return this.view(updated[0]);
  }

  /**
   * Counter search: customers whose phone contains these digits (4+ digits), each with
   * their vouchers, usable ones first.
   */
  async findByPhone(digits: string) {
    const q = digits.replace(/\D/g, '');
    if (q.length < 4) throw new BadRequestException({ code: 'PHONE_TOO_SHORT' });
    const people = await this.db
      .select({ id: users.id, name: users.name, phone: users.phone, flagged: users.flagged })
      .from(users)
      .where(like(users.phone, `%${q}%`))
      .orderBy(users.phone)
      .limit(10);
    if (!people.length) return [];
    const rows = await this.db
      .select()
      .from(vouchers)
      .where(inArray(vouchers.userId, people.map((p) => p.id)))
      .orderBy(desc(vouchers.issuedAt));
    const order = { active: 0, redeemed: 1, expired: 2 } as const;
    return people.map((p) => ({
      ...p,
      vouchers: rows
        .filter((v) => v.userId === p.id)
        .slice(0, 20)
        .map((v) => this.view(v))
        .sort((a, b) => order[a.status] - order[b.status]),
    }));
  }

  /**
   * Counter list: every customer holding a voucher that can be given right now
   * (not given, not expired), the one expiring soonest first.
   */
  async eligible() {
    const now = this.clock.now();
    const rows = await this.db
      .select({ v: vouchers, id: users.id, name: users.name, phone: users.phone, flagged: users.flagged })
      .from(vouchers)
      .innerJoin(users, eq(users.id, vouchers.userId))
      .where(and(isNull(vouchers.redeemedAt), gt(vouchers.expiresAt, now)))
      .orderBy(vouchers.expiresAt)
      .limit(300);
    const people = new Map<string, { id: string; name: string; phone: string; flagged: boolean; vouchers: ReturnType<VouchersService['view']>[] }>();
    for (const r of rows) {
      let p = people.get(r.id);
      if (!p) people.set(r.id, (p = { id: r.id, name: r.name, phone: r.phone, flagged: r.flagged, vouchers: [] }));
      p.vouchers.push(this.view(r.v));
    }
    return [...people.values()];
  }

  /** Everything handed over since `since`, newest first. */
  async given(since: Date) {
    const rows = await this.db
      .select({ v: vouchers, name: users.name, phone: users.phone })
      .from(vouchers)
      .innerJoin(users, eq(users.id, vouchers.userId))
      .where(gte(vouchers.redeemedAt, since))
      .orderBy(desc(vouchers.redeemedAt))
      .limit(100);
    const adminIds = [...new Set(rows.map((r) => r.v.redeemedBy).filter((x): x is string => !!x))];
    const admins = adminIds.length
      ? await this.db.select({ id: users.id, name: users.name }).from(users).where(inArray(users.id, adminIds))
      : [];
    return rows.map((r) => ({
      ...this.view(r.v),
      customer: { name: r.name, phone: r.phone },
      givenBy: admins.find((a) => a.id === r.v.redeemedBy)?.name ?? null,
    }));
  }
}
