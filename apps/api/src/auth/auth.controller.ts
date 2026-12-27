import { Body, Controller, Post, Headers } from '@nestjs/common';
import { z } from 'zod';
import { AuthService } from './auth.service';
import { Public } from './auth.guard';
import { ZodPipe } from '../common/zod.pipe';
import { IntegrityService } from './integrity.service';

const Register = z.object({
  phone: z.string().regex(/^[6-9]\d{9}$/, 'Indian mobile number, 10 digits'),
  name: z.string().trim().min(1).max(20),
  deviceId: z.string().min(8).max(128),
});
const Refresh = z.object({ refreshToken: z.string().min(20) });

@Controller('auth')
export class AuthController {
  constructor(private auth: AuthService, private integrity: IntegrityService) {}

  @Public()
  @Post('register')
  async register(@Body(new ZodPipe(Register)) b: z.infer<typeof Register>, @Headers('x-integrity-token') it?: string) {
    await this.integrity.check(it);
    return this.auth.register(b.phone, b.name, b.deviceId);
  }

  @Public()
  @Post('refresh')
  refresh(@Body(new ZodPipe(Refresh)) b: z.infer<typeof Refresh>) {
    return this.auth.refresh(b.refreshToken);
  }
}
