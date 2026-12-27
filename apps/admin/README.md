# Part 3 - Admin panel (React + Vite + TypeScript)

Web app for the shop phone or laptop. Talks to `/v1/admin/*`.

Screens
1. **Scan** - camera QR scanner (`@zxing/browser`). Calls `/admin/vouchers/verify`,
   shows a big green card (reward, customer name, last 4 digits) or red reason
   (EXPIRED, ALREADY_REDEEMED, QR_INVALID). Button **Hand over** calls `/redeem`.
   For weekly prizes show 5 item buttons (Shawarma, BBQ, Loaded fries, Juice, Ice cream).
2. **Today** - `/admin/stats/today`: players, runs, vouchers issued/redeemed, free shawarmas used / 5.
3. **Boards** - shawarma today, coins this week, "award last week" button.
4. **Users** - search by phone, reset device (customer changed phone), flag/unflag, make admin.
5. **Config** - edit the difficulty numbers, publish as a new version.

Style: same Dot Board tokens as the game (slate #1C2530, orange #F26A21, gold #C9A15A, Outfit font).

Prompt for Claude Code:
> Build apps/admin as described in apps/admin/README.md. Use Vite + React + TypeScript,
> login with the same /auth/register flow (admin phone), store tokens in localStorage.
