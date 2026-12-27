# Part 3 - Counter / admin panel (React + Vite + TypeScript)

Runs on the shop phone or a laptop. The API serves the built panel at
`http://<server>:3000/admin/`, so there is nothing else to host.

```
npm run build -w @dotboard/admin   # build into apps/admin/dist (the API serves it)
npm run admin                      # dev server on :5173 with live reload, /v1 proxied to :3000
```

Sign in: staff phone + Staff ID from `ADMIN_LOGINS` in `apps/api/.env`
(`phone:StaffId,...`). The session lasts 12 hours. The Android app opens the same panel
when a staff member types their Staff ID as the name (token handed over as `#/auth/<token>`
and wiped from the URL).

Pages
1. **Counter**: type 4+ digits of the customer's phone. Their rewards show as cards:
   reward, the 4-character code (also on the customer's app), time left. **Give**
   asks once, then marks it used (one click can never give twice). Weekly prizes:
   pick the item first. Used / expired show greyed with GIVEN / EXPIRED stamps.
   "Given today" lists everything handed over.
2. **Today**: players, runs, rewards won and given, waiting rewards, free shawarmas
   used of 5, shawarma board (today) and coin board (this week).
3. **Players**: search by name or phone. Detail: lives, best, week coins, rewards,
   last runs. Actions: reset device (customer changed phone), flag / clear flag,
   make / remove admin.
4. **Suspicious**: runs the server rejected, with the reason.
5. **Settings**: reward tiers, "give last week's prizes now", difficulty numbers
   (published as a new config version), sign out.

Images in `public/` come from the shop banner: `apps/game-unity/Tools~/make_logo.py`.
