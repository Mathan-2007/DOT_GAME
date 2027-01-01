# Dot Board Runner - notes for Claude Code

Subway Surfers-style endless runner for the Dot Board shawarma shop (Tamil Nadu).
Customers scan a QR in the shop, install the APK, sign in with phone + name, and
play. Rare golden shawarmas = score. Coins = weekly ranking.

## Product rules (do not change without the owner)
- No OTP. Sign-in = Indian mobile (10 digits) + name + device id. One phone number per
  device and one device per number; an admin can reset a device. Typing another number on a phone
  that already has an account signs in to that account (never a staff account: refused). Never log out
  (365-day rotating refresh token).
- Roles: `customer` (default) and `admin` (set in DB, or phone listed in `ADMIN_PHONES`).
- Counter (no QR scanning): staff type the customer's phone number in the admin panel,
  check the 4-character voucher code matches the customer's app, and press Give.
  The app's voucher pass never shows the phone number: the customer must say the number they
  signed in with (a made-up number is useless to someone who cannot remember it).
  Staff sign in with their phone + their own Staff ID (`ADMIN_LOGINS=phone:StaffId,...` in
  apps/api/.env, never in code) - in the panel, or in the app by typing the Staff ID as
  the name (names with `@` are reserved for this). 12 h session; the app shows the panel in
  a full-screen WebView with "Back to game". `ADMIN_PASSWORD` = optional shared fallback.
  Admin API routes only accept that panel token (`adm` claim), never a game token.
  A staff number (ADMIN_LOGINS / ADMIN_PHONES / role admin) never opens with a normal name:
  register refuses it (`PHONE_SIGNED_IN`) unless `staffToken` = that staff member's panel token
  (the app sends it on "Play game"). Only an admin can reset a number (Players -> Reset device).
  Admins play unlimited PRACTICE runs (runs.practice): no life used, still validated, but no
  coins, no voucher, not on boards or shop stats. The panel (inside the app) has "Play game".
- 3 lives per IST day. A life is spent when a run STARTS on the server.
- Score = shawarmas collected in a run. Best of 3 runs counts for the day.
- Difficulty rises smoothly every second (no levels, no banners): speed climbs in a straight
  line (base 13 m/s + 0.1 m/s per second, gain 0). The run is endless (no
  shawarma cap; server limit 60 min per run): each shawarma comes a little later than the
  last, tuned so most players stop around 30. Admin panel: Settings -> "How hard is the game?"
  (saves the moment a choice is tapped; every player gets it from their next run).
  Road levels (owner, 2027-01-01): Very easy (= the old Normal), Medium (= the old Hard), Hard,
  Very hard (both new, much tougher). The old Very easy / Easy are gone. Each level is harder
  than the one before in every road number (`LEVEL_VALUES` in apps/admin/src/pages/Settings.tsx,
  mirrored in PowerUpTests.Preset), including moving vehicles (more trams coming at you, faster,
  more trucks driving away, fewer weave rows). `MOTION_DEFAULT` = the Very easy vehicle numbers.
  Built-in configs v1, v2, v3 (`LEGACY_CONFIG_V1..V3`) are kept so old runs still validate.
- Trams + power-ups (config v3 sections `trains` / `powerups`; app 1.0.15+):
  ramped street trams (run up the ramp, ride the roof, fall off the end),
  and power-ups on the road: Jetpack (fly above everything, collect the sky coin trail), Spring
  shoes (high jump over bar signs, onto truck / tram roofs), Coin magnet (coins of every lane),
  Shield (absorbs one crash). They help with dodging and coins; the only shawarma they bring is
  the one waiting at the end of every jetpack flight (owner, 2027-01-01; `motion.jetShawarma`).
  The server checks them too: power-up pickups are validated like shawarmas, a coin from another
  lane only counts inside a magnet window, sky coins only inside a jetpack window.
  Apps send `x-game-features: powerups` on every request; apps that do not get the same config
  without trams / power-ups, stored on the run as the NEGATIVE version (-31 = v31 stripped), so
  old phones still build the exact track the server validates. A saved config from before v3 is
  carried forward once with the new sections (`ConfigService.current`).
- Moving vehicles (config v4 section `motion`; app 1.0.16+, header `x-game-features: powerups,moving`):
  trams drive toward the runner (no ramp, headlights, horn), trucks drive away (slower than the
  runner); a jetpack flight ends over an empty landing strip with a shawarma at the end of its sky
  trail; weave rows of coins (middle, left, middle, right, middle). A moving row's z is where the
  runner MEETS it; world z at time t = z + u (timeAtDist(z) - t) (coins on a moving roof carry `u`),
  so the validator is unchanged. App 1.0.15 (`powerups` only) gets the config without `motion`,
  stored as version + 1000000 (`MOTIONLESS`). Vehicles have their real shape (low cab, tall cargo
  box); a jump that only just reaches a top climbs onto it; changing lane into a vehicle's side
  bounces you back (a stumble), head-on is still a crash. The runner's forward position is always
  the server's distance curve (never pushed by a vehicle).
- The score voucher is made by the server right after the first run that scores; it is valid
  12 h from then. A better later run raises it; the expiry never moves (30 now, 25 an hour
  later -> still 30, 11 h left). Given/expired vouchers never change. No "lock" button.
  Voucher amount:
  every shawarma in the best run = Rs 1 off the Rs 99 shawarma (10 -> pay Rs 89).
  99+ = 1 free shawarma (max 5 free per day shop-wide, then Rs 98 off). Cost Rs 35.
  Rules live in `REWARDS` / `scoreReward()` in apps/api/src/game/config.service.ts.
- Coins: daily cap 400. Weekly coin board (Monday-Sunday IST); everyone starts the week at 0.
  Monday 12:00 AM IST (hourly catch-up if the server slept): top 3 of the week that ended each
  get an "Any 1 item" voucher (shawarma, BBQ, loaded fries, juice or ice cream), valid 48 h.
  Admin picks the item at redeem. "End this week now" (Players page) gives this week's top 3
  their prize at once (round "YYYY-MM-DD#n") and sets every player's coins to 0. Past winners
  are listed on the Players page and each player's page (GET /admin/weekly/winners), not in Settings.
- In-app update: the app reads GET /download/latest.json (APP_VERSION, else latest GitHub release
  tag of APP_REPO) and offers Update -> downloads the APK -> Android installer (one tap, data kept).
  Release tags must be vX.Y.Z matching the APK's version.
- iPhone = web version (Unity WebGL, Dot Board > Build Web) at /play/ on the API. /download sends
  iPhones/iPads there; same sign-in and rules (browser device id = random, kept in site storage).
  Not in git: DotBoardWeb.tar on the GitHub release, unpacked by scripts/fetch-web.mjs at the end of
  `npm run build` on Render. Release order: upload the release (APK + tar) first, then push.
- Quality: the 3D street draws at a fixed pixel height (URP render scale, UI stays sharp); a phone
  under ~44 fps for 3 s in a run steps down a tier and remembers it (Feel/QualityTier.cs).
- Two leaderboards: Shawarma (today) and Coins (this week). Names show as
  "First ··47" (last two phone digits).
- Expired vouchers show greyed with an EXPIRED stamp, like GPay.
- Logo "Dot Board": the o is the font's own letter in orange (never a drawn ring: it misaligns).
- English only in the app and panel (Tamil strings kept unused in Loc.cs).
- Never trust the phone: lives, scores, vouchers and expiry are all decided server-side.

## Architecture
```
packages/sim    TypeScript. Deterministic level generator + run validator. SOURCE OF TRUTH.
apps/api        NestJS 10 + Drizzle ORM + PostgreSQL 16. Server-authoritative game rules.
apps/game-unity Unity 6 LTS (C#, URP). Part 2. Must port packages/sim exactly.
apps/admin      React + Vite counter/admin panel, served by the API at /admin/. Part 3.
```
- The server never trusts the phone. Client sends `{durationMs, pickups[], coins[]}`;
  the server rebuilds the level from the run's `seed` + config version and checks
  lane, timing (+-350 ms), order, and wall-clock time. Any failure = run rejected,
  score 0, user flagged.
- Everything in the generator is a function of distance and the speed curve, never of
  frame rate. Speed: `base + gain(1-e^(-t/tau)) + drift*t` m/s (v2: `13 + 0.1t`); distance is its exact integral.
- `packages/sim/vectors/golden.json` = numbers the Unity port must reproduce
  (`npm run vectors` regenerates it). If you change the generator, regenerate and
  update the C# port in the same change.
- Game config is versioned in table `game_configs`; runs store `config_version`.

## Commands
```
npm install
npm run db:up                 # Postgres in Docker (dotboard + dotboard_test)
cp apps/api/.env.example apps/api/.env
npm run dev                   # API on http://localhost:3000 (routes under /v1, panel at /admin/)
npm run build -w @dotboard/admin       # build the panel the API serves
npm run admin                 # panel dev server on :5173 (proxies /v1 to :3000)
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
2. DONE  Part 2 - Unity client: see `apps/game-unity/README.md`.
3. DONE  Part 3 - Admin panel (React): phone search + Give, today's stats, players, config.
4. NEXT  Part 4 - Production: Play Integrity, HTTPS deploy (Mumbai region), backups,
         Crashlytics. (Done early: printable QR poster at /poster, signed APK via
         Dot Board > Build APK, /download page, staff login in the app, render.yaml
         for a Render deploy with APK_URL -> GitHub release.)
Live: Render web service (free, Singapore) + Neon Postgres (free, no expiry, Singapore,
project shiny-bar-83155031). DATABASE_URL is a Render dashboard secret and a GitHub secret
(daily encrypted backup to the `backups` branch). Never commit connection strings.
Known gap: the server checks pickups, not obstacle hits. Part 4 option: send the
input log and replay collisions server-side.
