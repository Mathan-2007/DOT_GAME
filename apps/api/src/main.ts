import 'dotenv/config';
import 'reflect-metadata';
import { NestFactory } from '@nestjs/core';
import { NestExpressApplication } from '@nestjs/platform-express';
import { existsSync } from 'fs';
import { join } from 'path';
import { AppModule } from './app.module';
import { runMigrations } from './db/migrate';
import { mountDownload } from './download/download';

async function bootstrap() {
  for (const k of ['JWT_SECRET', 'VOUCHER_SECRET']) {
    if (process.env.NODE_ENV === 'production' && (!process.env[k] || process.env[k]!.startsWith('change-me'))) {
      throw new Error(`${k} must be set to a long random value in production`);
    }
  }
  await runMigrations();
  const app = await NestFactory.create<NestExpressApplication>(AppModule);
  // a long run sends every coin it picked up: allow bigger bodies than the 100 kb default
  app.useBodyParser('json', { limit: '2mb' });
  // behind a cloud load balancer (Render): use the real client IP for rate limits
  if (process.env.TRUST_PROXY) app.set('trust proxy', Number(process.env.TRUST_PROXY) || 1);
  app.setGlobalPrefix('v1', { exclude: ['health'] });
  app.enableCors({ origin: (process.env.ADMIN_ORIGIN ?? 'http://localhost:5173').split(',') });
  // the admin panel (apps/admin, after `npm run build -w @dotboard/admin`) is served at /admin
  const adminDist = process.env.ADMIN_DIST ?? join(__dirname, '..', '..', 'admin', 'dist');
  if (existsSync(join(adminDist, 'index.html'))) app.useStaticAssets(adminDist, { prefix: '/admin/', index: 'index.html' });
  // install page for the Android app: /download, and the web game for iPhones: /play/
  mountDownload(app.getHttpAdapter().getInstance(), __dirname);   // also /play/ (web game, iPhone)
  app.enableShutdownHooks();
  const port = Number(process.env.PORT ?? 3000);
  await app.listen(port);
  console.log(`Dot Board API on http://localhost:${port}` + (existsSync(join(adminDist, 'index.html')) ? `  (admin panel: http://localhost:${port}/admin/)` : ''));
}
bootstrap();
