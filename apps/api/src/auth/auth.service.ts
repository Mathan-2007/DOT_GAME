import { ConflictException, Inject, Injectable, UnauthorizedException } from '@nestjs/common';
import { JwtService } from '@nestjs/jwt';
import { and, eq, isNull } from 'drizzle-orm';
import { createHash, randomBytes } from 'crypto';
import { DB, DB_TOKEN } from '../db/db.module';
import { refreshTokens, users } from '../db/schema';
import { Clock } from '../common/time';
import { AuditService } from '../common/audit.service';

const REFRESH_DAYS = 365;
const sha = (s: string) => createHash('sha256').update(s).digest('hex');

@Injectable()
export class AuthService {
  constructor(@Inject(DB_TOKEN) private db: DB, private jwt: JwtService, private clock: Clock, private audit: AuditService) {}

  /**
   * No OTP. Phone + name + device id.
   * - New phone, new device  -> account created
   * - Same phone, same device -> signed in again (reinstall keeps Android ID)
   * - Same phone, other device -> refused until an admin resets the device
   * - New phone on a device that already has an account -> refused
   *   (stops one phone farming many numbers for the weekly coin prize)
   */
  async register(phone: string, name: string, deviceId: string) {
    const [existing] = await this.db.select().from(users).where(eq(users.phone, phone));
    let user = existing;
    if (!user) {
      const [other] = await this.db.select({ id: users.id }).from(users).where(eq(users.deviceId, deviceId));
      if (other) throw new ConflictException({ code: 'DEVICE_HAS_ACCOUNT', message: 'This phone already has a Dot Board account.' });
      const admins = (process.env.ADMIN_PHONES ?? '').split(',').map((s) => s.trim()).filter(Boolean);
      [user] = await this.db
        .insert(users)
        .values({ phone, name, deviceId, role: admins.includes(phone) ? 'admin' : 'customer' })
        .returning();
      await this.audit.log(user.id, 'user.register', user.id);
    } else if (user.deviceId === null) {
      [user] = await this.db.update(users).set({ deviceId, name }).where(eq(users.id, user.id)).returning();
      await this.audit.log(user.id, 'user.device_bound', user.id);
    } else if (user.deviceId !== deviceId) {
      throw new ConflictException({ code: 'DEVICE_MISMATCH', message: 'This number is linked to another phone. Ask at the counter to move it.' });
    }
    return this.issue(user.id, user.role, deviceId, user.name);
  }

  async refresh(token: string) {
    const hash = sha(token);
    const [row] = await this.db.select().from(refreshTokens).where(eq(refreshTokens.tokenHash, hash));
    if (!row) throw new UnauthorizedException({ code: 'REFRESH_INVALID' });
    if (row.revokedAt) {
      // reuse of an old token = likely stolen: log out every session of this user
      await this.db.update(refreshTokens).set({ revokedAt: this.clock.now() }).where(and(eq(refreshTokens.userId, row.userId), isNull(refreshTokens.revokedAt)));
      await this.audit.log(row.userId, 'auth.refresh_reuse', row.userId);
      throw new UnauthorizedException({ code: 'REFRESH_REUSED' });
    }
    if (row.expiresAt < this.clock.now()) throw new UnauthorizedException({ code: 'REFRESH_EXPIRED' });
    const [user] = await this.db.select().from(users).where(eq(users.id, row.userId));
    if (!user || user.deviceId !== row.deviceId) throw new UnauthorizedException({ code: 'REFRESH_INVALID' });
    await this.db.update(refreshTokens).set({ revokedAt: this.clock.now() }).where(eq(refreshTokens.id, row.id));
    return this.issue(user.id, user.role, row.deviceId, user.name);
  }

  private async issue(userId: string, role: 'customer' | 'admin', deviceId: string, name: string) {
    const refreshToken = randomBytes(48).toString('base64url');
    await this.db.insert(refreshTokens).values({
      userId,
      deviceId,
      tokenHash: sha(refreshToken),
      expiresAt: new Date(this.clock.now().getTime() + REFRESH_DAYS * 864e5),
    });
    const accessToken = await this.jwt.signAsync({ sub: userId, role });
    return { accessToken, refreshToken, user: { id: userId, name, role } };
  }
}
