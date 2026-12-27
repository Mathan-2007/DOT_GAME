import { BadRequestException, Inject, Injectable, NotFoundException } from '@nestjs/common';
import { and, desc, eq, gt, isNull } from 'drizzle-orm';
import { createHmac, timingSafeEqual } from 'crypto';
import { DB, DB_TOKEN } from '../db/db.module';
import { users, vouchers } from '../db/schema';
import { Clock } from '../common/time';
import { AuditService } from '../common/audit.service';
import { REWARDS } from '../game/config.service';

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

  status(v: VoucherRow): 'active' | 'redeemed' | 'expired' {
    if (v.redeemedAt) return 'redeemed';
    return v.expiresAt <= this.clock.now() ? 'expired' : 'active';
  }

  view(v: VoucherRow) {
    const status = this.status(v);
    return {
      id: v.id,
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

  /** Single transaction: only one scan can ever redeem a voucher. */
  async redeem(token: string, adminId: string, item?: string) {
    const id = this.parse(token);
    const now = this.clock.now();
    const [row] = await this.db.select().from(vouchers).where(eq(vouchers.id, id));
    if (!row) throw new NotFoundException({ code: 'VOUCHER_NOT_FOUND' });
    if (row.kind === 'weekly' && (!item || !REWARDS.weekly.items.includes(item))) {
      throw new BadRequestException({ code: 'PICK_ITEM', items: REWARDS.weekly.items });
    }
    const updated = await this.db
      .update(vouchers)
      .set({ redeemedAt: now, redeemedBy: adminId, redeemedItem: item ?? null })
      .where(and(eq(vouchers.id, id), isNull(vouchers.redeemedAt), gt(vouchers.expiresAt, now)))
      .returning();
    if (!updated.length) throw new BadRequestException({ code: this.status(row) === 'redeemed' ? 'ALREADY_REDEEMED' : 'EXPIRED' });
    await this.audit.log(adminId, 'voucher.redeem', id, { item });
    return this.view(updated[0]);
  }
}
