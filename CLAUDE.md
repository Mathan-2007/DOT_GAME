# Dot Board Runner - notes for Claude Code

Subway Surfers-style endless runner for the Dot Board shawarma shop (Tamil Nadu).
Customers scan a QR in the shop, install the APK, sign in with phone + name, and
play. Rare golden shawarmas = score. Coins = weekly ranking.

## Product rules (do not change without the owner)
- No OTP. Sign-in = Indian mobile (10 digits) + name + device id. One phone number per
  device and one device per number; an admin can reset a device. Never log out
  (365-day rotating refresh token).
- Roles: `customer` (default) and `admin` (set in DB, or phone listed in `ADMIN_PHONES`).
- 3 lives per IST day. A life is spent when a run STARTS on the server.
- Score = shawarmas collected in a run. Best of 3 runs counts for the day.
- Difficulty rises smoothly every second (no levels, no banners). Max 56 shawarmas in
  any run; target: about 1 in 100 players passes 54.
- Day lock (after the 3rd run, or "Lock my score") issues a score voucher, valid 12 h:
  20-29 = Rs 10 off, 30-39 = Rs 20 off, 40-49 = Rs 30 off, 50+ = 1 free shawarma
  (max 5 free per day shop-wide, then Rs 30 off). Price Rs 99, cost Rs 35.
- Coins: daily cap 400. Weekly coin board (Monday-Sunday IST). Sunday 11:59 PM:
  top 3 each get an "Any 1 item" voucher (shawarma, BBQ, loaded fries, juice or
  ice cream), valid 48 h. Admin picks the item at redeem.
- Two leaderboards: Shawarma (today) and Coins (this week). Names show as
  "First ··47" (last two phone digits).
- Expired vouchers show greyed with an EXPIRED stamp, like GPay.

## Architecture
```
packages/sim    TypeScript. Deterministic level generator + run validator. SOURCE OF TRUTH.
apps/api        NestJS 10 + Drizzle ORM + PostgreSQL 16. Server-authoritative game rules.
apps/game-unity Unity 6 LTS (C#, URP). Part 2. Must port packages/sim exactly.
apps/admin      React + Vite admin panel. Part 3.
```
- The server never trusts the phone. Client sends `{durationMs, pickups[], coins[]}`;
  the server rebuilds the level from the run's `seed` + config version and checks
  lane, timing (+-350 ms), order, and wall-clock time. Any failure = run rejected,
  score 0, user flagged.
- Everything in the generator is a function of distance and the speed curve, never of
  frame rate. Speed: `12 + 15(1-e^(-t/80)) + 0.006t` m/s; distance is its exact integral.
- `packages/sim/vectors/golden.json` = numbers the Unity port must reproduce
  (`npm run vectors` regenerates it). If you change the generator, regenerate and
  update the C# port in the same change.
- Game config is versioned in table `game_configs`; runs store `config_version`.

## Commands
```
npm install
npm run db:up                 # Postgres in Docker (dotboard + dotboard_test)
cp apps/api/.env.example apps/api/.env
npm run dev                   # API on http://localhost:3000 (routes under /v1)
npm test                      # sim unit tests + API e2e tests (wipes dotboard_test)
npm run db:generate -w @dotboard/api   # after editing apps/api/src/db/schema.ts
```

## Conventions
- TypeScript strict. Validate every request body with zod (`ZodPipe`).
- Errors: throw Nest exceptions with `{ code: 'UPPER_SNAKE' }` - the app shows text by code.
- Time: always use the injected `Clock` and `istDay()` / `istWeek()`; never `new Date()` in services.
- Money/limits live in `apps/api/src/game/config.service.ts` (`REWARDS`).
- Every new endpoint gets an e2e test in `apps/api/test`.

## Roadmap
1. DONE  Part 1 - sim package + API (auth, runs, lives, vouchers, boards, weekly prize, admin).
2. NEXT  Part 2 - Unity client: see `apps/game-unity/README.md`.
3.       Part 3 - Admin panel (React): scanner, today's stats, users, config.
4.       Part 4 - Production: Play Integrity, HTTPS deploy (Mumbai region), backups,
         Crashlytics, APK signing, download page + counter QR.
Known gap: the server checks pickups, not obstacle hits. Part 4 option: send the
input log and replay collisions server-side.
