import 'dotenv/config';
import 'reflect-metadata';
import { NestFactory } from '@nestjs/core';
import { AppModule } from './app.module';
import { runMigrations } from './db/migrate';

async function bootstrap() {
  for (const k of ['JWT_SECRET', 'VOUCHER_SECRET']) {
    if (process.env.NODE_ENV === 'production' && (!process.env[k] || process.env[k]!.startsWith('change-me'))) {
      throw new Error(`${k} must be set to a long random value in production`);
    }
  }
  await runMigrations();
  const app = await NestFactory.create(AppModule);
  app.setGlobalPrefix('v1', { exclude: ['health'] });
  app.enableCors({ origin: (process.env.ADMIN_ORIGIN ?? 'http://localhost:5173').split(',') });
  app.enableShutdownHooks();
  const port = Number(process.env.PORT ?? 3000);
  await app.listen(port);
  console.log(`Dot Board API on http://localhost:${port}`);
}
bootstrap();
