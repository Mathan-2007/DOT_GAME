# Part 2 - The real game (Unity 6 LTS, C#, URP)

The web prototype only shows the flow. This part is the real game: 3D, 60 fps on
mid phones, 30 fps on 2 GB phones, Subway Surfers feel.

Already here
- `Assets/Scripts/Sim/DotSim.cs` - C# port of the server's level generator (RNG math
  checked against the TypeScript vectors).
- `Assets/Tests/EditMode/SimGoldenTests.cs` - proves the port matches the server.

## Build order (one step per Claude Code session)
Paste the step as your prompt; Claude reads CLAUDE.md first.

1. **Project setup.** Create a Unity 6 LTS URP (Mobile) project in this folder. Add packages:
   Input System, Cinemachine, TextMeshPro, Addressables, Newtonsoft JSON, Test Framework,
   Mobile Notifications. Android: IL2CPP, ARM64 + ARMv7, min API 26. Make the golden test pass.
2. **Runner core.** 3 lanes (x = -2.2, 0, 2.2). Swipe left/right/up/down + arrow keys.
   Position = `Curves.DistAt(runTime)` (never sum speed per frame). Jump 1.5 m, roll 0.7 s,
   lane change in 0.12 s with ease-out. Fixed timestep 1/60.
3. **Track streaming.** `Level.Ensure(distance + 120)`. Pool 20 track chunks, obstacles
   (Low barrier = jump, Bar sign = roll, Truck = change lane), coins, shawarmas. Nothing
   is Instantiate()d during a run.
4. **Collisions + pickups.** Hit Low without jumping, Bar without rolling, any Truck = crash.
   Log pickups as `{i, tMs, lane}` with `tMs` = run time in ms.
5. **Look and feel.** Night food-street: low-poly stalls with orange/white awnings, warm
   string lights, gold lane lines, Dot Board trucks. Runner = delivery boy, orange cap and
   tee, gold delivery bag with orange dot. Shawarma = gold line-art wrap with orange glow
   and steam. Baked lighting, blob shadows, light fog. Camera: Cinemachine follow, FOV
   60 -> 68 as speed rises, small shake on crash.
6. **Audio.** One AudioSource pool, these clips (short, punchy, mono 22 kHz OGG):
   `tap`, `lane_whoosh`, `jump`, `roll`, `coin` (pitch +5% per coin in a streak),
   `shawarma` (4-note chime), `crash`, `run_start`, `voucher_win`, `heart_lost`,
   plus 1 looping music track whose tempo follows speed. Mute toggle saved in PlayerPrefs.
7. **Screens (UI Toolkit).** Login (phone + name, no OTP), Home (3 hearts, today's best,
   shawarma rank, coins this week, coin rank, Sunday prize banner, PLAY), HUD (shawarma
   count, coin count, distance), Run over, Today's result, Wallet (active / redeemed /
   expired GPay-style), Rank with two tabs: Shawarma - today, Coins - this week.
   Colours: slate #1C2530, orange #F26A21, gold #C9A15A, Outfit font. Copy the prototype.
8. **API client.** `UnityWebRequest` + Newtonsoft. Device id = `SystemInfo.deviceUniqueIdentifier`.
   Store refresh token with Android Keystore (EncryptedSharedPreferences via a small
   Java plugin). Flow: register -> /me/today -> /runs/start (seed + config) ->
   play -> /runs/{id}/end -> show server score. Map error `code`s to friendly text.
9. **Low-end pass.** Quality tiers by RAM, 30 fps lock on low tier, texture atlases,
   ASTC, static batching, profile on a 2 GB phone.
10. **Polish.** Haptics, near-miss slow-mo 0.2 s, pickup "+1" pop, Tamil + English strings.

## Hearts, not dots
Lives are 3 hearts everywhere (home, run over). Full heart = orange with soft glow and a
heartbeat pulse; used heart = gold outline. Losing a life plays `heart_lost` and the
heart cracks.
