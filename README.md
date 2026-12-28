# Dot Board Runner

Shawarma endless-runner reward game for the Dot Board shop. This folder holds the
whole project; you build it part by part in VS Code with Claude Code.

| Part | What | Status |
| --- | --- | --- |
| 1 | `packages/sim` level generator + validator, `apps/api` backend | done, tested |
| 2 | `apps/game-unity` the real 3D game (Unity) | done, tested |
| 3 | `apps/admin` counter panel: search phone, give reward, stats, players (React) | done, tested |
| 4 | Go live: Play Integrity, hosting, APK signing, QR standee | later |

## 1. Install once (Windows, macOS or Linux)
1. [Node.js 22 LTS](https://nodejs.org)
2. [Docker Desktop](https://www.docker.com/products/docker-desktop/) (for the database)
3. [VS Code](https://code.visualstudio.com) and the **Claude Code** extension
   (VS Code will suggest it, with the other extensions, when you open this folder)
4. For Part 2: [Unity Hub](https://unity.com/download) + Unity 6 LTS with Android Build Support

## 2. Run the backend
```bash
npm install
npm run db:up
cp apps/api/.env.example apps/api/.env     # put your own phone in ADMIN_PHONES
npm test                                   # sim + API tests should all pass
npm run build -w @dotboard/admin           # build the counter panel once
npm run dev                                # http://localhost:3000/health
```
Counter panel: **http://localhost:3000/admin/** (on the shop phone use the PC's Wi-Fi IP,
e.g. `http://192.168.1.20:3000/admin/`). Sign in with a staff phone + Staff ID from
`ADMIN_LOGINS` in `apps/api/.env` - or, in the Android app, type the Staff ID in the name
box. App install page: **http://<PC IP>:3000/download** (serves `apps/game-unity/Builds/DotBoard.apk`). Working on the panel itself: `npm run admin`
(Vite on :5173, live reload).
Open `apps/api/requests.http` and click **Send Request** to try the API.

## Cloud server (Render)
So the app works outside the shop Wi-Fi. `render.yaml` sets up the API, the admin panel and Postgres.
1. render.com -> **New -> Blueprint** -> pick this GitHub repo -> **Apply**.
2. When asked, fill `ADMIN_PHONES` and `ADMIN_LOGINS` (same values as your local `apps/api/.env`).
3. When it is live you get a URL like `https://dotboard-api.onrender.com`:
   panel at `/admin/`, install page at `/download`, printable QR poster at `/poster`, health at `/health`.
4. Build the APK with that URL first: `DOTBOARD_API_URLS="https://dotboard-api.onrender.com,http://<wifi-ip>:3000"`.
5. Upload the APK as a GitHub release asset named `DotBoard.apk`; `/download` on Render links to the latest one.

Free plan: the server sleeps after 15 min without players (the app then waits up to ~50 s on the
first open) and the free database expires after 30 days. For the shop use Starter web + Basic DB.

## 3. Continue with Claude Code
Open this folder in VS Code, open the Claude Code panel, and start with:
> Read CLAUDE.md and apps/game-unity/README.md, then set up Part 2 step 1.

`CLAUDE.md` tells Claude the rules of the game, the architecture and the commands,
so every session starts with the full picture.

## API (all under /v1, Bearer token except auth)
| Method | Path | Who | Does |
| --- | --- | --- | --- |
| POST | /auth/register | anyone | phone + name + deviceId -> tokens (no OTP) |
| POST | /auth/refresh | anyone | rotate refresh token |
| POST | /auth/admin-login | admin | staff phone + Staff ID (ADMIN_LOGINS) -> 12 h panel token (5 tries/min) |
| GET | /me/today | customer | lives, best, ranks, coins this week, active vouchers |
| POST | /runs/start | customer | spend a life, get seed + config |
| POST | /runs/:id/end | customer | send pickups, get verified score |
| POST | /day/lock | customer | finalise best of 3, get voucher |
| GET | /leaderboard/shawarma | customer | today's shawarma board |
| GET | /leaderboard/coins | customer | this week's coin board |
| GET | /vouchers | customer | wallet |
| GET | /admin/me | admin | who is signed in |
| GET | /admin/customers?phone= | admin | 4+ phone digits -> customers with their vouchers |
| POST | /admin/vouchers/:id/give | admin | hand over, mark used once (weekly prize needs `item`) |
| GET | /admin/vouchers/given | admin | everything given today (IST) |
| GET | /admin/rewards | admin | reward tiers and weekly items |
| GET | /admin/users/:id | admin | one player: today, week coins, vouchers, last runs |
| GET | /admin/runs/rejected | admin | rejected runs with player |
| POST | /admin/vouchers/verify, /redeem | admin | old QR-token flow (kept for compatibility) |
| GET | /admin/stats/today | admin | players, runs, vouchers, free cap |
| GET / PATCH | /admin/users | admin | search name/phone (`q`), role, flag, reset device |
| GET / PUT | /admin/config | admin | difficulty config (new version) |
| POST | /admin/weekly/award | admin | run the Sunday prize by hand |
