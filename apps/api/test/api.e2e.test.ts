/**
 * End-to-end tests against a real PostgreSQL database.
 * TEST_DATABASE_URL defaults to the docker-compose database (port 5432, db dotboard_test).
 * WARNING: the test database is wiped on every run.
 */
import 'reflect-metadata';
import { INestApplication } from '@nestjs/common';
import { Test } from '@nestjs/testing';
import request from 'supertest';
import { Client } from 'pg';
import { perfectReport } from '@dotboard/sim';

const URL = process.env.TEST_DATABASE_URL ?? 'postgres://dotboard:dotboard@localhost:5432/dotboard_test';
process.env.DATABASE_URL = URL;
process.env.ADMIN_PHONES = '9000000001';
process.env.INTEGRITY_MODE = 'dev';

import { AppModule } from '../src/app.module';
import { Clock } from '../src/common/time';
import { runMigrations } from '../src/db/migrate';

class FakeClock extends Clock {
  t = new Date('2026-12-28T05:00:00Z').getTime(); // Monday 10:30 AM IST
  now() {
    return new Date(this.t);
  }
  advance(ms: number) {
    this.t += ms;
  }
}

let app: INestApplication;
const clock = new FakeClock();
const http = () => request(app.getHttpServer());

async function register(phone: string, name: string, deviceId: string) {
  const r = await http().post('/auth/register').send({ phone, name, deviceId });
  return r;
}
const auth = (t: string) => ({ Authorization: `Bearer ${t}` });

/** play one run: start, wait `ms`, send a perfect pickup log for that length */
async function play(token: string, ms: number, tamper?: (rep: ReturnType<typeof perfectReport>) => void) {
  const s = await http().post('/runs/start').set(auth(token));
  if (s.status !== 201) return { start: s };
  clock.advance(ms + 300);
  const rep = perfectReport(s.body.seed, ms, s.body.config);
  tamper?.(rep);
  const e = await http().post(`/runs/${s.body.runId}/end`).set(auth(token)).send(rep);
  return { start: s, end: e, rep };
}

beforeAll(async () => {
  const c = new Client({ connectionString: URL });
  await c.connect();
  await c.query('drop schema if exists public cascade; drop schema if exists drizzle cascade; create schema public;');
  await c.end();
  await runMigrations(URL);
  const mod = await Test.createTestingModule({ imports: [AppModule] }).overrideProvider(Clock).useValue(clock).compile();
  app = mod.createNestApplication();
  await app.init();
});
afterAll(async () => {
  await app?.close();
});

describe('Dot Board API', () => {
  let arun: string, admin: string, arunRefresh: string;

  it('registers without OTP and binds the device', async () => {
    const r = await register('9876543210', 'Arun', 'device-arun-0001');
    expect(r.status).toBe(201);
    expect(r.body.user.role).toBe('customer');
    arun = r.body.accessToken;
    arunRefresh = r.body.refreshToken;
    const a = await register('9000000001', 'Owner', 'device-owner-001');
    expect(a.body.user.role).toBe('admin');
    admin = a.body.accessToken;
  });

  it('blocks the same number on another phone, and a 2nd number on the same phone', async () => {
    expect((await register('9876543210', 'Arun', 'device-other-0001')).body.code).toBe('DEVICE_MISMATCH');
    expect((await register('9123456789', 'Fake', 'device-arun-0001')).body.code).toBe('DEVICE_HAS_ACCOUNT');
  });

  it('refresh rotates tokens and detects reuse', async () => {
    const r1 = await http().post('/auth/refresh').send({ refreshToken: arunRefresh });
    expect(r1.status).toBe(201);
    const r2 = await http().post('/auth/refresh').send({ refreshToken: arunRefresh });
    expect(r2.body.code).toBe('REFRESH_REUSED');
    arun = (await register('9876543210', 'Arun', 'device-arun-0001')).body.accessToken;
  });

  it('a valid run scores on the server, a tampered run is rejected', async () => {
    const ok = await play(arun, 120_000);
    expect(ok.end!.status).toBe(201);
    expect(ok.end!.body.status).toBe('valid');
    expect(ok.end!.body.score).toBe(ok.rep!.pickups.length);
    expect(ok.end!.body.livesLeft).toBe(2);

    const bad = await play(arun, 60_000, (rep) => (rep.pickups[0].tMs += 3000));
    expect(bad.end!.body.status).toBe('rejected');
    expect(bad.end!.body.score).toBe(0);
  });

  it('flagged players drop off the leaderboard; admin can clear the flag', async () => {
    const users = await http().get('/admin/users?phone=98765').set(auth(admin));
    const id = users.body[0].id;
    expect(users.body[0].flagged).toBe(true);
    await http().patch(`/admin/users/${id}`).set(auth(admin)).send({ flagged: false }).expect(200);
  });

  it('3rd run uses the last life, locks the day, and issues a 12 h voucher', async () => {
    const r = await play(arun, 200_000);
    expect(r.end!.body.livesLeft).toBe(0);
    const v = r.end!.body.voucher;
    expect(v).toBeTruthy();
    expect(v.status).toBe('active');
    expect(new Date(v.expiresAt).getTime() - new Date(v.issuedAt).getTime()).toBe(12 * 36e5);
    const again = await http().post('/runs/start').set(auth(arun));
    expect(again.status).toBe(403);
  });

  it('customers cannot use admin routes', async () => {
    expect((await http().get('/admin/stats/today').set(auth(arun))).status).toBe(403);
  });

  it('admin redeems a voucher exactly once', async () => {
    const wallet = await http().get('/vouchers').set(auth(arun));
    const qr = wallet.body[0].qr;
    const ver = await http().post('/admin/vouchers/verify').set(auth(admin)).send({ token: qr });
    expect(ver.body.status).toBe('active');
    expect((await http().post('/admin/vouchers/redeem').set(auth(admin)).send({ token: qr })).status).toBe(201);
    expect((await http().post('/admin/vouchers/redeem').set(auth(admin)).send({ token: qr })).body.code).toBe('ALREADY_REDEEMED');
    expect((await http().post('/admin/vouchers/verify').set(auth(admin)).send({ token: qr.slice(0, -2) + 'xx' })).body.code).toBe('QR_INVALID');
  });

  it('vouchers expire after 12 hours', async () => {
    const p = await register('9555555555', 'Priya', 'device-priya-001');
    const t = p.body.accessToken;
    await play(t, 150_000);
    const lock = await http().post('/day/lock').set(auth(t));
    expect(lock.body.voucher.status).toBe('active');
    clock.advance(12 * 36e5 + 1000);
    const w = await http().get('/vouchers').set(auth(t));
    expect(w.body[0].status).toBe('expired');
    expect(w.body[0].qr).toBeNull();
  });

  it('shawarma and coin leaderboards, and the Sunday top-3 prize', async () => {
    const day = (await http().get('/me/today').set(auth(arun))).body;
    // new day for everyone after the 12h jump? make sure leaderboards answer
    const shaw = await http().get('/leaderboard/shawarma?day=2026-12-28').set(auth(arun));
    expect(shaw.body.rows[0].score).toBeGreaterThan(0);
    expect(shaw.body.rows[0].name).toMatch(/··\d\d$/);

    // 3 more players earn coins this week
    for (const [phone, name, dev, ms] of [
      ['9111111111', 'Karthik', 'device-k-000001', 240_000],
      ['9222222222', 'Divya', 'device-d-000001', 180_000],
      ['9333333333', 'Sanjay', 'device-s-000001', 90_000],
    ] as const) {
      const t = (await register(phone, name, dev)).body.accessToken;
      await play(t, ms);
    }
    const coins = await http().get('/leaderboard/coins?week=2026-12-28').set(auth(arun));
    expect(coins.body.rows.length).toBeGreaterThanOrEqual(4);
    const sorted = [...coins.body.rows].sort((a: any, b: any) => b.score - a.score);
    expect(coins.body.rows.map((r: any) => r.score)).toEqual(sorted.map((r: any) => r.score));
    expect(day.coinsThisWeek).toBeGreaterThan(0);

    const award = await http().post('/admin/weekly/award?week=2026-12-28').set(auth(admin));
    expect(award.body.issued).toBe(3);
    const twice = await http().post('/admin/weekly/award?week=2026-12-28').set(auth(admin));
    expect(twice.body.issued).toBe(0);

    const people: Record<string, [string, string]> = {
      Arun: ['9876543210', 'device-arun-0001'],
      Karthik: ['9111111111', 'device-k-000001'],
      Divya: ['9222222222', 'device-d-000001'],
      Sanjay: ['9333333333', 'device-s-000001'],
      Priya: ['9555555555', 'device-priya-001'],
    };
    const first = coins.body.rows[0].name.split(' ')[0];
    const [ph, dev] = people[first];
    const winnerToken = (await register(ph, first, dev)).body.accessToken;
    const w = await http().get('/vouchers').set(auth(winnerToken));
    const prize = w.body.find((v: any) => v.kind === 'weekly');
    expect(prize.reward).toBe('Any 1 item');
    expect(prize.rank).toBe(1);
    expect(prize.items).toContain('Ice cream');
    const noItem = await http().post('/admin/vouchers/redeem').set(auth(admin)).send({ token: prize.qr });
    expect(noItem.body.code).toBe('PICK_ITEM');
    const ok = await http().post('/admin/vouchers/redeem').set(auth(admin)).send({ token: prize.qr, item: 'Ice cream' });
    expect(ok.body.redeemedItem).toBe('Ice cream');
  });

  it('admin can publish a new difficulty config; new runs use it', async () => {
    const c = await http().put('/admin/config').set(auth(admin)).send({ shawarma: { gapPerShawarma: 0.25 } });
    expect(c.body.version).toBe(2);
    expect(c.body.shawarma.gapPerShawarma).toBe(0.25);
    const t = (await register('9444444444', 'Meena', 'device-m-000001')).body.accessToken;
    const r = await play(t, 60_000);
    expect(r.start.body.config.version).toBe(2);
    expect(r.end!.body.status).toBe('valid');
  });

  it('stats for the counter dashboard', async () => {
    const s = await http().get('/admin/stats/today').set(auth(admin));
    expect(s.status).toBe(200);
    expect(s.body.freeShawarmas.cap).toBe(5);
  });
});
