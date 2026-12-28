import { Body, Controller, Post, Headers } from '@nestjs/common';
import { Throttle } from '@nestjs/throttler';
import { z } from 'zod';
import { AuthService } from './auth.service';
import { Public } from './auth.guard';
import { ZodPipe } from '../common/zod.pipe';
import { IntegrityService } from './integrity.service';

const Register = z.object({
  phone: z.string().regex(/^[6-9]\d{9}$/, 'Indian mobile number, 10 digits'),
  // '@' is reserved: in the app, Name@year + phone is the staff sign-in
  name: z.string().trim().min(1).max(20).refine((n) => !n.includes('@'), 'no @ in names'),
  deviceId: z.string().min(8).max(128),
  // staff only: the admin-panel token from a Staff ID sign-in (proves the staff number)
  staffToken: z.string().min(20).max(2000).optional(),
});
const Refresh = z.object({ refreshToken: z.string().min(20) });
const AdminLogin = z.object({ phone: z.string().regex(/^[6-9]\d{9}$/), password: z.string().min(1).max(200) });

@Controller('auth')
export class AuthController {
  constructor(private auth: AuthService, private integrity: IntegrityService) {}

  @Public()
  @Post('register')
  async register(@Body(new ZodPipe(Register)) b: z.infer<typeof Register>, @Headers('x-integrity-token') it?: string) {
    await this.integrity.check(it);
    return this.auth.register(b.phone, b.name, b.deviceId, b.staffToken);
  }

  @Public()
  @Post('refresh')
  refresh(@Body(new ZodPipe(Refresh)) b: z.infer<typeof Refresh>) {
    return this.auth.refresh(b.refreshToken);
  }

  /** Admin panel sign-in. 5 tries a minute per IP (ADMIN_LOGIN_PER_MIN to change). */
  @Public()
  @Throttle({ default: { limit: Number(process.env.ADMIN_LOGIN_PER_MIN ?? 5), ttl: 60_000 } })
  @Post('admin-login')
  adminLogin(@Body(new ZodPipe(AdminLogin)) b: z.infer<typeof AdminLogin>) {
    return this.auth.adminLogin(b.phone, b.password);
  }
}
