# Part 2 - The real game (Unity 6 LTS, C#, URP)

The web prototype only shows the flow. This part is the real game: 3D, 60 fps on
mid phones, 30 fps on 2 GB phones, Subway Surfers feel.

## Status: steps 1-10 done
Run it: start the API (`npm run db:up`, `npm run dev`), open this project, click
**Dot Board > Build Game Scene**, press Play.

APK ("Dot Board", `com.dotboard.runner`, icon `Assets/Art/AppIcon.png`): **Dot Board > Build APK**
-> `Builds/DotBoard.apk`, which the API serves at `/download`. Batch:
`Unity -batchmode -projectPath apps/game-unity -buildTarget Android -executeMethod DotBoard.EditorTools.ApkBuilder.Build`
(env `DOTBOARD_API_URLS`, `DOTBOARD_VERSION`, `DOTBOARD_VERSION_CODE` - raise the code for every update).
- Signing: `Signing/dotboard.keystore` + `Signing/signing.json` (gitignored). **Back up that
  folder**: a lost key means phones cannot update the app, only uninstall + reinstall.
  New key: `keytool -genkeypair -keystore Signing/dotboard.keystore -alias dotboard -keyalg RSA -keysize 2048 -validity 10000`
  then `{"keystore":"dotboard.keystore","alias":"dotboard","storePass":"..","keyPass":".."}`.
- Servers: the APK holds this PC's LAN addresses and uses the first one that answers
  `/health` (last good first). If the PC's IP changes, tap the DOT BOARD logo 5 times on
  the login screen and type the new address (or rebuild).
- Staff: typing your Staff ID (from `ADMIN_LOGINS`) as the name opens the counter panel
  in a full-screen WebView (`Plugins/Android/DotWebView.java`, "Back to game" bar).
  Admins also see a **Counter** pill on the home screen.

Where things are
- `Scripts/Sim` - C# port of `packages/sim` (golden vectors in `Tests/EditMode`).
- `Scripts/Runner` - engine-free rules: `RunnerMotor` (movement), `RunSession`
  (collisions, pickups, run report), `TrackWindow` (what to spawn), `Autopilot` (demo bot).
- `Scripts/Game` - Unity side: `GameApp` (app flow), `RunnerController`, `TrackStreamer`,
  `CameraRig`, `Art/` (procedural street + delivery boy), `Feel/` (audio, haptics,
  quality tiers), `Net/` (API client, secure token store), `UI/` (UI Toolkit screens,
  English strings in `Loc.cs`; English only).
- `Editor/GameSceneBuilder` - builds the scene and its assets; `ProjectSetup` - player
  settings; `AudioImportRules` - mono 22 kHz Vorbis.
- `Plugins/Android` - Keystore-encrypted token storage, haptics, admin-panel WebView.
- `Tools~/make_audio.py` - regenerates the placeholder sounds in `Resources/Audio`.

Moving vehicles and movement feel (config v4, `Tests/EditMode/MovementTests`):
- `Motion.WorldZ` puts a moving vehicle where the rules say it is at the (interpolated) run time;
  TrackStreamer moves trams (drawn from `Motion.OncomingView`, horn ~1.6 s out) and trucks (turned
  round, tail lights toward you) every frame. Rows show `TrackWindow.RowLead` earlier when vehicles move.
- RunSession: body-footprint floor probe, real vehicle shapes (`CabTop` / `RoofHeight`), face met
  below its top = crash, just below = climb (`LedgeAssist`, `AutoStep`), side entry = bounce back
  (`Stumble`). Pickups reach `PickReach` sideways (logged in the item's lane).
- RunnerMotor: `JumpBuffer` (a press just before landing jumps on landing), `CoyoteTime`, `ClimbTo`,
  `BounceBack`. RunnerInput chains swipes in one touch (left-right-left).
- Tests: every jump timing at 13 / 22 / 32 m/s onto parked, departing and oncoming vehicles never dies
  at the top; zigzags collect every coin at 38 m/s; the jetpack lands on clear road and catches its
  shawarma; `new Level(cfg, rows, coins)` builds a fixed track for exact scenarios.

Trams and power-ups (config v3, `Tests/EditMode/PowerUpTests`):
- `RunSession.FloorAt` gives the height under the runner (road 0, tram ramp, truck / tram roof
  at `RoofHeight` 3.1 m); `RunnerMotor` climbs it, lands on it and falls off its end. Below a
  roof inside a truck / tram = crash (`CrashKind.Train` for trams).
- Power-ups come from the level (`Level.Powers`, `Level.Air` = the jetpack's sky coins) and last
  `config.powerups.*S` seconds: jetpack (`Motor.Flying`, invulnerable, sky coins only), spring
  shoes (`Motor.HighJump`, apex 3.9 m), coin magnet (coins of every lane, logged with the
  runner's lane), shield (one crash absorbed, then a short pass-through).
- Art: `StreetArt.Train` / `StreetArt.Power`, gear on `RunnerAvatar`, bursts in `PickupFx`,
  timer bars in the HUD (`HudScreen.BindPowers`), sounds from `Tools~/make_audio.py`.

Client-side safety nets: a run report is saved every 3 s and re-sent on the next launch
if the app is killed; the score shown is always the server's verdict.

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
10. **Polish.** Haptics on crash, pickup "+1" pop, "Close one!" text on near misses (no slow motion, no vibration).

## Hearts, not dots
Lives are 3 hearts everywhere (home, run over). Full heart = orange with soft glow and a
heartbeat pulse; used heart = gold outline. Losing a life plays `heart_lost` and the
heart cracks.
