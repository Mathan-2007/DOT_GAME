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
import { Level, distAt, perfectReport } from '@dotboard/sim';

const URL = process.env.TEST_DATABASE_URL ?? 'postgres://dotboard:dotboard@localhost:5432/dotboard_test';
process.env.DATABASE_URL = URL;
process.env.ADMIN_PHONES = '9000000001';
process.env.INTEGRITY_MODE = 'dev';
process.env.ADMIN_LOGIN_PER_MIN = '50';
process.env.ADMIN_LOGINS = ''; // never pick up the real staff IDs from .env

import { AppModule } from '../src/app.module';
import { Clock, nextIstMidnight } from '../src/common/time';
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
async function play(token: string, ms: number, tamper?: (rep: ReturnType<typeof perfectReport>) => void, features: boolean | string = false) {
  const header = features === true ? 'powerups' : features; // true = app 1.0.15 (trams + power-ups, nothing moves)
  const s = await http().post('/runs/start').set({ ...auth(token), ...(header ? { 'x-game-features': header } : {}) });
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
  let arun: string, admin: string, adminGame: string, arunRefresh: string;

  it('registers without OTP and binds the device', async () => {
    const r = await register('9876543210', 'Arun', 'device-arun-0001');
    expect(r.status).toBe(201);
    expect(r.body.user.role).toBe('customer');
    arun = r.body.accessToken;
    arunRefresh = r.body.refreshToken;
    // staff sign in to the panel first; the game session for a staff number needs that panel token
    process.env.ADMIN_PASSWORD = 'shop-password-123';
    admin = (await http().post('/auth/admin-login').send({ phone: '9000000001', password: 'shop-password-123' })).body.accessToken;
    expect(admin).toBeTruthy();
    const a = await http().post('/auth/register').send({ phone: '9000000001', name: 'Owner', deviceId: 'device-owner-001', staffToken: admin });
    expect(a.body.user.role).toBe('admin');
    adminGame = a.body.accessToken;
    expect((await http().get('/admin/stats/today').set(auth(adminGame))).body.code).toBe('ADMIN_LOGIN_NEEDED');
  });

  it('a staff number with a normal name is refused as already signed in (no admin by phone alone)', async () => {
    const plain = await register('9000000001', 'Owner', 'device-owner-001');
    expect(plain.status).toBe(409);
    expect(plain.body.code).toBe('PHONE_SIGNED_IN');
    // a game token (no adm claim) or a staff token for another phone is not proof
    const fake = await http().post('/auth/register').send({ phone: '9000000001', name: 'Owner', deviceId: 'device-owner-001', staffToken: arun });
    expect(fake.body.code).toBe('PHONE_SIGNED_IN');
    expect((await register('9000000001', 'Thief', 'device-thief-0001')).body.code).toBe('PHONE_SIGNED_IN');
  });

  it('blocks the same number on another phone; a 2nd number on the same phone opens its own account', async () => {
    expect((await register('9876543210', 'Arun', 'device-other-0001')).body.code).toBe('DEVICE_MISMATCH');
    const again = await register('9123456789', 'Fake', 'device-arun-0001');
    expect(again.status).toBe(201);
    expect(again.body.user).toMatchObject({ name: 'Arun', phone: '9876543210' });
    const c = new Client({ connectionString: URL });
    await c.connect();
    const { rows } = await c.query("select count(*)::int as n from users where phone = '9123456789'");
    await c.end();
    expect(rows[0].n).toBe(0); // no second account was made
    // a staff account is never opened by typing another number on the staff member's phone
    expect((await register('9123400000', 'Sneaky', 'device-owner-001')).body.code).toBe('DEVICE_HAS_ACCOUNT');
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
    // the admin keeps every week's winners: list on the Players page, and on each winner's page
    const hist = await http().get('/admin/weekly/winners').set(auth(admin));
    expect(hist.status).toBe(200);
    expect(hist.body[0].week).toBe('2026-12-28');
    expect(hist.body[0].winners.map((x: any) => x.rank)).toEqual([1, 2, 3]);
    expect(hist.body[0].winners[0].coins).toBe(coins.body.rows[0].score);
    const winnerPage = await http().get(`/admin/users/${hist.body[0].winners[0].userId}`).set(auth(admin));
    expect(winnerPage.body.weeklyWins[0]).toMatchObject({ week: '2026-12-28', rank: 1 });
    expect((await http().get('/admin/weekly/winners').set(auth(arun))).status).toBe(403);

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

    // "End this week now": this week's top 3 get a prize, then everyone's coins go back to 0
    expect((await http().post('/admin/weekly/end-now').set(auth(arun))).status).toBe(403);
    const end = await http().post('/admin/weekly/end-now').set(auth(admin));
    expect(end.status).toBe(201);
    expect(end.body).toMatchObject({ week: '2026-12-28#2', issued: 3 });
    expect(end.body.reset).toBeGreaterThanOrEqual(4);
    expect((await http().get('/leaderboard/coins?week=2026-12-28').set(auth(arun))).body.rows).toEqual([]);
    expect((await http().get('/me/today').set(auth(arun))).body.coinsThisWeek).toBe(0);
    const hist2 = await http().get('/admin/weekly/winners').set(auth(admin));
    expect(hist2.body[0].week).toBe('2026-12-28#2');                   // newest round first
    // the Monday prize for this week still comes later, from coins earned after the reset (none yet)
    expect((await http().post('/admin/weekly/award?week=2026-12-28').set(auth(admin))).body.issued).toBe(0);
  });

  it('admin can publish a new difficulty config; new runs use it', async () => {
    const c = await http().put('/admin/config').set(auth(admin)).send({ shawarma: { gapPerShawarma: 0.25 } });
    expect(c.body.version).toBe(5); // built-in default is version 4
    expect(c.body.shawarma.gapPerShawarma).toBe(0.25);
    expect(c.body.powerups).toBeDefined(); // trams + power-ups carried into the new version
    const t = (await register('9444444444', 'Meena', 'device-m-000001')).body.accessToken;
    const r = await play(t, 60_000);
    expect(r.start.body.config.version).toBe(-5); // an app without power-ups gets version 5 minus them
    expect(r.start.body.config.motion).toBeUndefined();
    expect(r.start.body.config.shawarma.gapPerShawarma).toBe(0.25);
    expect(r.end!.body.status).toBe('valid');
  });

  it('apps that know power-ups get trams + power-ups, and their runs (magnet, sky coins) validate', async () => {
    const t = (await register('9444444445', 'Kavya', 'device-pw-00001')).body.accessToken;
    const r = await play(t, 240_000, undefined, true);
    expect(r.start.body.config.version).toBe(1_000_005); // app 1.0.15: version 5 without moving vehicles
    expect(r.start.body.config.motion).toBeUndefined();
    expect(r.start.body.config.trains.rampLen).toBeGreaterThan(0);
    expect(r.start.body.config.powerups.jetpackS).toBeGreaterThan(0);
    expect(r.rep!.powers!.length).toBeGreaterThan(3);
    expect(r.rep!.air!.length).toBeGreaterThan(0);
    expect(r.end!.body.status).toBe('valid');
    expect(r.end!.body.coins).toBe(Math.min(400, r.rep!.coins.length + r.rep!.air!.length));
  });

  it('apps that know moving vehicles get them; their runs (with the flight-end shawarma) validate', async () => {
    const t = (await register('9444444448', 'Divya', 'device-pw-00004')).body.accessToken;
    const r = await play(t, 300_000, undefined, 'powerups,moving');
    expect(r.start.body.config.version).toBe(5);
    expect(r.start.body.config.motion.tramMove).toBeGreaterThan(0);
    const lv = new Level(r.start.body.seed, r.start.body.config).ensure(distAt(300, r.start.body.config));
    expect(lv.rows.some((row) => row.speeds)).toBe(true);
    expect(r.end!.body.status).toBe('valid');
    expect(r.end!.body.score).toBe(r.rep!.pickups.length);
  });

  it('sky coins claimed without the jetpack reject the run', async () => {
    const t = (await register('9444444446', 'Anu', 'device-pw-00002')).body.accessToken;
    const r = await play(t, 240_000, (rep) => { rep.powers = []; }, true);
    expect(r.end!.body.status).toBe('rejected');
    expect(r.end!.body.reasons.join(',')).toContain('air_not_allowed');
  });

  it('a saved config from before power-ups is carried forward once with them', async () => {
    const c = new Client({ connectionString: URL });
    await c.connect();
    const { rows } = await c.query('select data from game_configs order by version desc limit 1');
    const old = { ...rows[0].data, version: 10 };
    delete old.trains;
    delete old.powerups;
    delete old.motion;
    await c.query('insert into game_configs (version, data) values ($1, $2)', [10, old]);
    await c.end();
    const t = (await register('9444444447', 'Ravi', 'device-pw-00003')).body.accessToken;
    const a = await play(t, 30_000, undefined, true);
    expect(a.start.body.config.version).toBe(1_000_011);
    expect(a.start.body.config.powerups).toBeDefined();
    expect((await http().get('/admin/config').set(auth(admin))).body.motion).toBeDefined();
    expect(a.end!.body.status).toBe('valid');
    const b = await play(t, 30_000, undefined, true);
    expect(b.start.body.config.version).toBe(1_000_011); // only once
    const cur = await http().get('/admin/config').set(auth(admin));
    expect(cur.body.version).toBe(11);
  });

  it('stats for the counter dashboard', async () => {
    const s = await http().get('/admin/stats/today').set(auth(admin));
    expect(s.status).toBe(200);
    expect(s.body.freeShawarmas.cap).toBe(5);
    const sc = await http().get('/admin/stats/scores?days=30').set(auth(admin));
    expect(sc.status).toBe(200);
    expect(sc.body.runs).toBeGreaterThan(0);
    expect(sc.body.buckets).toHaveLength(7);
    expect(sc.body.buckets.reduce((a: number, b: any) => a + b.n, 0)).toBe(sc.body.runs);
  });

  describe('admin panel', () => {
    let panel: string;

    it('admin sign-in needs ADMIN_PASSWORD, an admin phone and the right password', async () => {
      delete process.env.ADMIN_PASSWORD;
      expect((await http().post('/auth/admin-login').send({ phone: '9000000001', password: 'whatever1' })).body.code).toBe('ADMIN_LOGIN_DISABLED');
      process.env.ADMIN_PASSWORD = 'change-me-shop-password';
      expect((await http().post('/auth/admin-login').send({ phone: '9000000001', password: 'change-me-shop-password' })).body.code).toBe('ADMIN_LOGIN_DISABLED');
      process.env.ADMIN_PASSWORD = 'shop-password-123';
      const wrong = await http().post('/auth/admin-login').send({ phone: '9000000001', password: 'nope-nope' });
      expect(wrong.status).toBe(401);
      expect(wrong.body.code).toBe('ADMIN_LOGIN_FAILED');
      const customer = await http().post('/auth/admin-login').send({ phone: '9876543210', password: 'shop-password-123' });
      expect(customer.body.code).toBe('ADMIN_LOGIN_FAILED');
      const ok = await http().post('/auth/admin-login').send({ phone: '9000000001', password: 'shop-password-123' });
      expect(ok.status).toBe(201);
      expect(ok.body.user.role).toBe('admin');
      panel = ok.body.accessToken;
      const me = await http().get('/admin/me').set(auth(panel));
      expect(me.body.phone).toBe('9000000001');
    });

    it('each staff member signs in with their own Staff ID + phone', async () => {
      process.env.ADMIN_LOGINS = '9111122222:Kumar@2001, 9111133333:Lata@1999';
      const ok = await http().post('/auth/admin-login').send({ phone: '9111122222', password: 'Kumar@2001' });
      expect(ok.status).toBe(201);
      expect(ok.body.user.name).toBe('Kumar');
      expect((await http().get('/admin/me').set(auth(ok.body.accessToken))).status).toBe(200);
      // someone else's ID, or the shared password, does not open this phone
      expect((await http().post('/auth/admin-login').send({ phone: '9111122222', password: 'Lata@1999' })).body.code).toBe('ADMIN_LOGIN_FAILED');
      expect((await http().post('/auth/admin-login').send({ phone: '9111122222', password: 'shop-password-123' })).body.code).toBe('ADMIN_LOGIN_FAILED');
      // the staff number only opens with the Staff ID sign-in: a normal name is refused
      expect((await register('9111122222', 'Kumar', 'device-kumar-001')).body.code).toBe('PHONE_SIGNED_IN');
      // "Play game" in the panel: the game session is made with the panel token (binds their phone)
      const game = await http().post('/auth/register').send({ phone: '9111122222', name: 'Kumar', deviceId: 'device-kumar-001', staffToken: ok.body.accessToken });
      expect(game.status).toBe(201);
      expect(game.body.user.role).toBe('admin');
      // names with @ are reserved for staff sign-in
      expect((await register('9111144444', 'Kumar@2001', 'device-x-0000001')).body.code).toBe('VALIDATION');
      process.env.ADMIN_LOGINS = '';
    });

    it('customers cannot search or give', async () => {
      expect((await http().get('/admin/customers?phone=43210').set(auth(arun))).status).toBe(403);
      expect((await http().get('/admin/vouchers/given').set(auth(arun))).status).toBe(403);
    });

    it('counter: search by phone digits, give once, shows in today\'s list', async () => {
      const t = (await register('9666612345', 'Ravi', 'device-ravi-0001')).body.accessToken;
      const r = await play(t, 420_000);
      expect(r.end!.body.score).toBeGreaterThanOrEqual(20);
      const lock = await http().post('/day/lock').set(auth(t));
      expect(lock.body.voucher.status).toBe('active');
      expect(lock.body.voucher.code).toMatch(/^[0-9A-F]{4}$/);
      // ₹1 off the ₹99 shawarma for every shawarma in the best run
      const best = lock.body.bestToday;
      expect(lock.body.voucher.reward).toBe(`₹${best} off`);
      expect(lock.body.voucher.pay).toBe(99 - best);

      expect((await http().get('/admin/customers?phone=12').set(auth(panel))).body.code).toBe('PHONE_TOO_SHORT');
      const found = await http().get('/admin/customers?phone=12345').set(auth(panel));
      expect(found.status).toBe(200);
      const ravi = found.body.find((c: any) => c.name === 'Ravi');
      expect(ravi.phone).toBe('9666612345');
      const v = ravi.vouchers[0];
      expect(v.status).toBe('active');
      expect(v.code).toBe(lock.body.voucher.code);

      expect((await http().post('/admin/vouchers/not-a-uuid/give').set(auth(panel)).send({})).body.code).toBe('VALIDATION');
      // the counter list shows Ravi's voucher without searching
      const ready = await http().get('/admin/vouchers/eligible').set(auth(panel));
      expect(ready.status).toBe(200);
      expect(ready.body.find((c: any) => c.phone === '9666612345').vouchers.map((x: any) => x.id)).toContain(v.id);
      expect(ready.body.every((c: any) => c.vouchers.every((x: any) => x.status === 'active'))).toBe(true);
      expect((await http().get('/admin/vouchers/eligible').set(auth(arun))).status).toBe(403);
      const give = await http().post(`/admin/vouchers/${v.id}/give`).set(auth(panel)).send({});
      expect(give.status).toBe(201);
      expect(give.body.status).toBe('redeemed');
      const again = await http().post(`/admin/vouchers/${v.id}/give`).set(auth(panel)).send({});
      expect(again.body.code).toBe('ALREADY_REDEEMED');

      // once given it leaves the list
      const after = await http().get('/admin/vouchers/eligible').set(auth(panel));
      expect(after.body.some((c: any) => c.vouchers.some((x: any) => x.id === v.id))).toBe(false);
      const given = await http().get('/admin/vouchers/given').set(auth(panel));
      const row = given.body.find((g: any) => g.id === v.id);
      expect(row.customer.name).toBe('Ravi');
      expect(row.givenBy).toBeTruthy();

      const wallet = await http().get('/vouchers').set(auth(t));
      expect(wallet.body[0].status).toBe('redeemed');
      const stats = await http().get('/admin/stats/today').set(auth(panel));
      expect(stats.body.vouchersRedeemed).toBeGreaterThanOrEqual(1);
      expect(stats.body.totalPlayers).toBeGreaterThanOrEqual(5);
    });

    it('admins play unlimited practice runs: no lives used, no rewards, not on the boards', async () => {
      const before = (await http().get('/admin/stats/today').set(auth(panel))).body.runs;
      for (let i = 0; i < 4; i++) {
        const r = await play(adminGame, 60_000);
        expect(r.start.status).toBe(201);
        expect(r.start.body.practice).toBe(true);
        expect(r.start.body.livesLeft).toBe(3);
        expect(r.end!.body.status).toBe('valid');
        expect(r.end!.body.score).toBeGreaterThan(0);
        expect(r.end!.body.practice).toBe(true);
        expect(r.end!.body.voucher).toBeNull();
        expect(r.end!.body.livesLeft).toBe(3);
      }
      const today = (await http().get('/me/today').set(auth(adminGame))).body;
      expect(today.practice).toBe(true);
      expect(today.livesLeft).toBe(3);
      expect(today.bestToday).toBe(0);
      expect(today.coinsThisWeek).toBe(0);
      expect(today.activeVouchers).toHaveLength(0);
      const board = await http().get('/leaderboard/shawarma').set(auth(adminGame));
      expect(board.body.rows.some((x: any) => x.name.startsWith('Owner'))).toBe(false);
      // shop stats only count customer runs
      expect((await http().get('/admin/stats/today').set(auth(panel))).body.runs).toBe(before);
    });

    it('player detail, name search, and no self-demotion', async () => {
      const list = await http().get('/admin/users?q=Ravi').set(auth(panel));
      expect(list.body[0].name).toBe('Ravi');
      const d = await http().get(`/admin/users/${list.body[0].id}`).set(auth(panel));
      expect(d.status).toBe(200);
      expect(d.body.runs.length).toBe(1);
      expect(d.body.vouchers[0].status).toBe('redeemed');
      expect(d.body.today.locked).toBe(true);
      const me = await http().get('/admin/me').set(auth(panel));
      expect((await http().patch(`/admin/users/${me.body.id}`).set(auth(panel)).send({ role: 'customer' })).body.code).toBe('CANNOT_DEMOTE_SELF');
      const rej = await http().get('/admin/runs/rejected').set(auth(panel));
      expect(rej.status).toBe(200);
      if (rej.body.length) expect(rej.body[0].phone).toMatch(/^\d{10}$/);
    });

    it('admin can remove a player and all their data; the number can sign up again fresh', async () => {
      const g = await register('9666666601', 'Gopi', 'device-gopi-0001');
      await play(g.body.accessToken, 60_000);
      const id = g.body.user.id;
      const me = await http().get('/admin/me').set(auth(panel));
      expect((await http().delete(`/admin/users/${me.body.id}`).set(auth(panel))).body.code).toBe('CANNOT_DELETE_SELF');
      expect((await http().delete(`/admin/users/${id}`).set(auth(g.body.accessToken))).status).toBe(403);
      const del = await http().delete(`/admin/users/${id}`).set(auth(panel));
      expect(del.body).toEqual({ id, deleted: true });
      expect((await http().get(`/admin/users/${id}`).set(auth(panel))).status).toBe(404);
      // the phone's saved session no longer works (the app then shows the sign-in page)
      expect((await http().post('/auth/refresh').send({ refreshToken: g.body.refreshToken })).body.code).toBe('REFRESH_INVALID');
      // a game screen still open on the phone gets "removed", not a server error
      const stale = await http().get('/me/today').set(auth(g.body.accessToken));
      expect(stale.status).toBe(401);
      expect(stale.body.code).toBe('ACCOUNT_REMOVED');
      // signing in again = a brand-new player with nothing from before
      const again = await register('9666666601', 'Gopi', 'device-gopi-0001');
      expect(again.status).toBe(201);
      expect(again.body.user.id).not.toBe(id);
      expect((await http().get('/me/today').set(auth(again.body.accessToken))).body.coinsThisWeek).toBe(0);
    });
  });
  // keep last: moves the clock 1 h forward
  it('voucher comes after the 1st run; better runs raise it, the 12 h clock never restarts', async () => {
    clock.t = nextIstMidnight(clock.now()).getTime() + 36e5; // 1 AM IST: the whole test is one day
    const k = await register('9555555566', 'Kavin', 'device-kavin-001');
    const t = k.body.accessToken;
    const r1 = await play(t, 200_000);
    const v1 = r1.end!.body.voucher;
    expect(v1.status).toBe('active');
    expect(v1.score).toBe(r1.end!.body.score);
    expect(new Date(v1.expiresAt).getTime() - new Date(v1.issuedAt).getTime()).toBe(12 * 36e5);
    // 1 hour later a worse run: same voucher, same reward, 11 h left
    clock.advance(36e5);
    const r2 = await play(t, 100_000);
    expect(r2.end!.body.score).toBeLessThan(v1.score);
    const v2 = r2.end!.body.voucher;
    expect(v2.id).toBe(v1.id);
    expect(v2.reward).toBe(v1.reward);
    expect(v2.expiresAt).toBe(v1.expiresAt);
    expect(new Date(v2.expiresAt).getTime() - clock.now().getTime()).toBeLessThan(11 * 36e5);
    // a better 3rd run raises the reward but keeps the expiry
    const r3 = await play(t, 300_000);
    const v3 = r3.end!.body.voucher;
    expect(r3.end!.body.score).toBeGreaterThan(v1.score);
    expect(v3.id).toBe(v1.id);
    expect(v3.score).toBe(r3.end!.body.score);
    expect(v3.reward).toBe(`₹${v3.score} off`);
    expect(v3.expiresAt).toBe(v1.expiresAt);
    expect(r3.end!.body.livesLeft).toBe(0);
    const w = await http().get('/vouchers').set(auth(t));
    expect(w.body.filter((v: any) => v.kind === 'score')).toHaveLength(1);
  });
});

