import { Module } from '@nestjs/common';
import { APP_GUARD } from '@nestjs/core';
import { JwtModule } from '@nestjs/jwt';
import { ScheduleModule } from '@nestjs/schedule';
import { ThrottlerGuard, ThrottlerModule } from '@nestjs/throttler';
import { DbModule } from './db/db.module';
import { AuthController } from './auth/auth.controller';
import { AuthService } from './auth/auth.service';
import { AuthGuard } from './auth/auth.guard';
import { IntegrityService } from './auth/integrity.service';
import { GameController } from './game/game.controller';
import { GameService } from './game/game.service';
import { ConfigService } from './game/config.service';
import { PrizeService } from './game/prize.service';
import { LeaderboardService } from './leaderboard/leaderboard.service';
import { VouchersService } from './vouchers/vouchers.service';
import { AdminController } from './admin/admin.controller';
import { Clock } from './common/time';
import { AuditService } from './common/audit.service';
import { HealthController } from './health.controller';

@Module({
  imports: [
    DbModule,
    JwtModule.register({ global: true, secret: process.env.JWT_SECRET ?? 'dev-jwt-secret', signOptions: { expiresIn: '15m' } }),
    ScheduleModule.forRoot(),
    ThrottlerModule.forRoot([{ ttl: 60_000, limit: 120 }]),
  ],
  controllers: [HealthController, AuthController, GameController, AdminController],
  providers: [
    Clock,
    AuditService,
    AuthService,
    IntegrityService,
    ConfigService,
    VouchersService,
    LeaderboardService,
    GameService,
    PrizeService,
    { provide: APP_GUARD, useClass: ThrottlerGuard },
    { provide: APP_GUARD, useClass: AuthGuard },
  ],
})
export class AppModule {}
