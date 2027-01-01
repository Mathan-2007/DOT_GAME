import { Body, Controller, Get, Headers, Param, Post, Query } from '@nestjs/common';
import { z } from 'zod';
import { GameService } from './game.service';
import { AuthUser, CurrentUser } from '../auth/auth.guard';
import { ZodPipe } from '../common/zod.pipe';
import { IntegrityService } from '../auth/integrity.service';
import { LeaderboardService } from '../leaderboard/leaderboard.service';
import { VouchersService } from '../vouchers/vouchers.service';
import { Clock, istDay, istWeek } from '../common/time';
import { GAME_FEATURES } from './config.service';

const Pick = z.object({ i: z.number().int().min(0), tMs: z.number().min(0), lane: z.number().int().min(0).max(2) });
const EndRun = z.object({
  durationMs: z.number().positive().max(61 * 60 * 1000),
  pickups: z.array(Pick).max(1000),
  coins: z.array(Pick).max(20000),
  powers: z.array(Pick).max(2000).optional(),
  air: z.array(Pick).max(20000).optional(),
});

@Controller()
export class GameController {
  constructor(
    private game: GameService,
    private integrity: IntegrityService,
    private boards: LeaderboardService,
    private vouchers: VouchersService,
    private clock: Clock,
  ) {}

  @Get('me/today')
  today(@CurrentUser() u: AuthUser) {
    return this.game.today(u.id);
  }

  @Post('runs/start')
  async start(@CurrentUser() u: AuthUser, @Headers('x-integrity-token') it?: string, @Headers('x-game-features') features?: string) {
    await this.integrity.check(it);
    // trams + power-ups only for apps that know them (older apps get the same track without)
    return this.game.startRun(u.id, (features ?? '').split(',').map((f) => f.trim()).includes(GAME_FEATURES));
  }

  @Post('runs/:id/end')
  end(@CurrentUser() u: AuthUser, @Param('id') id: string, @Body(new ZodPipe(EndRun)) b: z.infer<typeof EndRun>) {
    return this.game.endRun(u.id, id, b);
  }

  @Post('day/lock')
  lock(@CurrentUser() u: AuthUser) {
    return this.game.lockDay(u.id);
  }

  @Get('leaderboard/shawarma')
  shawarma(@Query('day') day?: string) {
    return this.boards.shawarma(day ?? istDay(this.clock.now()));
  }

  @Get('leaderboard/coins')
  coins(@Query('week') week?: string) {
    return this.boards.coins(week ?? istWeek(this.clock.now()));
  }

  @Get('vouchers')
  wallet(@CurrentUser() u: AuthUser) {
    return this.vouchers.mine(u.id);
  }
}
