import { ConflictException, ForbiddenException, Inject, Injectable, UnauthorizedException } from '@nestjs/common';
import { JwtService } from '@nestjs/jwt';
import { and, eq, isNull } from 'drizzle-orm';
import { createHash, randomBytes, timingSafeEqual } from 'crypto';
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
   * - New phone on a device that already has an account -> signed in to THAT account (its own
   *   number and name), not a new one: still one account per phone, so no farming numbers for the
   *   weekly coin prize. A staff account on the device is never opened this way (refused).
   */
  async register(phone: string, name: string, deviceId: string, staffToken?: string) {
    const [existing] = await this.db.select().from(users).where(eq(users.phone, phone));
    let user = existing;
    // Staff numbers only open with proof: the panel token from a Staff ID sign-in (phone + Staff ID).
    // Right number with a normal name = refused as "already signed in"; only an admin can reset it.
    const staff = this.isStaffPhone(phone) || existing?.role === 'admin';
    if (staff && !(await this.staffProof(phone, staffToken))) {
      await this.audit.log(existing?.id ?? null, 'auth.staff_phone_refused', phone.slice(-4));
      throw new ConflictException({ code: 'PHONE_SIGNED_IN', message: 'This number is already signed in. Ask the shop admin to reset it.' });
    }
    if (!user) {
      const [other] = await this.db.select().from(users).where(eq(users.deviceId, deviceId));
      if (other) {
        if (other.role === 'admin') throw new ConflictException({ code: 'DEVICE_HAS_ACCOUNT', message: 'This phone already has a Dot Board account.' });
        await this.audit.log(other.id, 'auth.device_account_signin', phone.slice(-4));
        return this.issue(other.id, other.role, deviceId, other.name, other.phone);
      }
      [user] = await this.db
        .insert(users)
        .values({ phone, name, deviceId, role: staff ? 'admin' : 'customer' })
        .returning();
      await this.audit.log(user.id, 'user.register', user.id);
    } else if (user.deviceId === null) {
      [user] = await this.db.update(users).set({ deviceId, name }).where(eq(users.id, user.id)).returning();
      await this.audit.log(user.id, 'user.device_bound', user.id);
    } else if (user.deviceId !== deviceId) {
      throw new ConflictException({ code: 'DEVICE_MISMATCH', message: 'This number is linked to another phone. Ask at the counter to move it.' });
    }
    // a staff number that first signed up as a customer becomes an admin once its Staff ID is proven
    // (practice runs + the Counter button in the app)
    if (staff && user.role !== 'admin') {
      [user] = await this.db.update(users).set({ role: 'admin' }).where(eq(users.id, user.id)).returning();
      await this.audit.log(user.id, 'user.staff_promoted', user.id);
    }
    return this.issue(user.id, user.role, deviceId, user.name, user.phone);
  }

  /** Phones listed as staff in .env (ADMIN_LOGINS or ADMIN_PHONES). */
  private isStaffPhone(phone: string) {
    const listed = [
      ...(process.env.ADMIN_LOGINS ?? '').split(',').map((p) => p.slice(0, p.indexOf(':'))),
      ...(process.env.ADMIN_PHONES ?? '').split(','),
    ].map((p) => p.trim());
    return listed.includes(phone);
  }

  /** True when token is a live admin-panel token (adm claim) issued to this same phone. */
  private async staffProof(phone: string, token?: string) {
    if (!token) return false;
    try {
      const p = await this.jwt.verifyAsync<{ sub: string; adm?: boolean }>(token);
      if (!p.adm) return false;
      const [u] = await this.db.select({ phone: users.phone, role: users.role }).from(users).where(eq(users.id, p.sub));
      return !!u && u.phone === phone && u.role === 'admin';
    } catch {
      return false;
    }
  }

  /**
   * Admin panel sign-in: admin phone + that admin's Staff ID (their password).
   * Staff IDs live in .env, ADMIN_LOGINS="phone:StaffId,phone:StaffId" (never in code).
   * Optional ADMIN_PASSWORD = one shared password for any other admin (role admin in the DB).
   * Separate from the game's no-OTP sign-in because the panel can give rewards away.
   * The session lasts 12 hours (one shop day); then it asks again.
   */
  async adminLogin(phone: string, password: string) {
    const logins = new Map(
      (process.env.ADMIN_LOGINS ?? '')
        .split(',')
        .map((p) => p.trim())
        .filter(Boolean)
        .map((p) => [p.slice(0, p.indexOf(':')).trim(), p.slice(p.indexOf(':') + 1)] as [string, string])
        .filter(([ph, pw]) => /^\d{10}$/.test(ph) && pw.length >= 8),
    );
    const shared = process.env.ADMIN_PASSWORD ?? '';
    const sharedOk = shared.length >= 8 && !shared.startsWith('change-me');
    if (!logins.size && !sharedOk) throw new ForbiddenException({ code: 'ADMIN_LOGIN_DISABLED' });

    const same = (a: string, b: string) => timingSafeEqual(Buffer.from(sha(a)), Buffer.from(sha(b)));
    let [user] = await this.db.select().from(users).where(eq(users.phone, phone));
    const own = logins.get(phone);
    // a phone with its own Staff ID must use it; others may use the shared password if they are admins
    const ok = own !== undefined ? same(password, own) : sharedOk && (user?.role === 'admin' || this.isStaffPhone(phone)) && same(password, shared);
    if (!ok) {
      await this.audit.log(user?.id ?? null, 'admin.login_failed', phone.slice(-4));
      throw new UnauthorizedException({ code: 'ADMIN_LOGIN_FAILED' });
    }
    // Staff ID phone that has not played yet: create the account (the device binds later in the game)
    if (!user) [user] = await this.db.insert(users).values({ phone, name: password.split('@')[0].slice(0, 20) || 'Admin', role: 'admin' }).returning();
    else if (user.role !== 'admin') [user] = await this.db.update(users).set({ role: 'admin' }).where(eq(users.id, user.id)).returning();
    await this.audit.log(user.id, 'admin.login', user.id);
    const accessToken = await this.jwt.signAsync({ sub: user.id, role: 'admin', adm: true }, { expiresIn: '12h' });
    return { accessToken, user: { id: user.id, name: user.name, phone: user.phone, role: 'admin' as const } };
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

  private async issue(userId: string, role: 'customer' | 'admin', deviceId: string, name: string, phone?: string) {
    const refreshToken = randomBytes(48).toString('base64url');
    await this.db.insert(refreshTokens).values({
      userId,
      deviceId,
      tokenHash: sha(refreshToken),
      expiresAt: new Date(this.clock.now().getTime() + REFRESH_DAYS * 864e5),
    });
    const accessToken = await this.jwt.signAsync({ sub: userId, role });
    return { accessToken, refreshToken, user: { id: userId, name, role, ...(phone ? { phone } : {}) } };
  }
}
