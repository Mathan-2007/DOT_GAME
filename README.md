# Dot Board Runner

Shawarma endless-runner reward game for the Dot Board shop. This folder holds the
whole project; you build it part by part in VS Code with Claude Code.

| Part | What | Status |
| --- | --- | --- |
| 1 | `packages/sim` level generator + validator, `apps/api` backend | done, tested |
| 2 | `apps/game-unity` the real 3D game (Unity) | next |
| 3 | `apps/admin` counter scanner + dashboard (React) | later |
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
npm test                                   # 27 tests should pass
npm run dev                                # http://localhost:3000/health
```
Open `apps/api/requests.http` and click **Send Request** to try the API.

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
| GET | /me/today | customer | lives, best, ranks, coins this week, active vouchers |
| POST | /runs/start | customer | spend a life, get seed + config |
| POST | /runs/:id/end | customer | send pickups, get verified score |
| POST | /day/lock | customer | finalise best of 3, get voucher |
| GET | /leaderboard/shawarma | customer | today's shawarma board |
| GET | /leaderboard/coins | customer | this week's coin board |
| GET | /vouchers | customer | wallet |
| POST | /admin/vouchers/verify | admin | check a scanned QR |
| POST | /admin/vouchers/redeem | admin | mark used (weekly prize needs `item`) |
| GET | /admin/stats/today | admin | players, runs, vouchers, free cap |
| GET / PATCH | /admin/users | admin | search, role, flag, reset device |
| GET / PUT | /admin/config | admin | difficulty config (new version) |
| POST | /admin/weekly/award | admin | run the Sunday prize by hand |
