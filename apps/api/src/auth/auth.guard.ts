import { CanActivate, ExecutionContext, ForbiddenException, Inject, Injectable, SetMetadata, UnauthorizedException, createParamDecorator } from '@nestjs/common';
import { Reflector } from '@nestjs/core';
import { JwtService } from '@nestjs/jwt';
import { eq } from 'drizzle-orm';
import { DB, DB_TOKEN } from '../db/db.module';
import { users } from '../db/schema';

export interface AuthUser {
  id: string;
  role: 'customer' | 'admin';
}

export const PUBLIC = 'isPublic';
export const Public = () => SetMetadata(PUBLIC, true);
export const ADMIN = 'isAdmin';
/** Admin-only route. Role is re-read from the database on every call. */
export const AdminOnly = () => SetMetadata(ADMIN, true);

export const CurrentUser = createParamDecorator((_: unknown, ctx: ExecutionContext): AuthUser => ctx.switchToHttp().getRequest().user);

@Injectable()
export class AuthGuard implements CanActivate {
  constructor(private jwt: JwtService, private reflector: Reflector, @Inject(DB_TOKEN) private db: DB) {}

  async canActivate(ctx: ExecutionContext): Promise<boolean> {
    const targets = [ctx.getHandler(), ctx.getClass()];
    if (this.reflector.getAllAndOverride<boolean>(PUBLIC, targets)) return true;

    const req = ctx.switchToHttp().getRequest();
    const header: string = req.headers.authorization ?? '';
    const token = header.startsWith('Bearer ') ? header.slice(7) : '';
    if (!token) throw new UnauthorizedException({ code: 'NO_TOKEN' });
    let payload: { sub: string; role: AuthUser['role']; adm?: boolean };
    try {
      payload = await this.jwt.verifyAsync(token);
    } catch {
      throw new UnauthorizedException({ code: 'TOKEN_EXPIRED' });
    }
    req.user = { id: payload.sub, role: payload.role } satisfies AuthUser;

    // the player may have been removed at the counter since this token was made: the app then
    // goes back to its sign-in page (its refresh token is gone too)
    const [u] = await this.db.select({ role: users.role }).from(users).where(eq(users.id, payload.sub));
    if (!u) throw new UnauthorizedException({ code: 'ACCOUNT_REMOVED' });

    if (this.reflector.getAllAndOverride<boolean>(ADMIN, targets)) {
      // only a panel sign-in (phone + Staff ID) opens admin routes; a game sign-in has no OTP
      if (!payload.adm) throw new ForbiddenException({ code: 'ADMIN_LOGIN_NEEDED' });
      if (u.role !== 'admin') throw new ForbiddenException({ code: 'ADMIN_ONLY' });
      req.user.role = 'admin';
    }
    return true;
  }
}
