// The app flow (README step 8): boot -> sign in -> home -> /runs/start -> play ->
// /runs/{id}/end -> show the SERVER's score -> run over / today's result. Plus wallet, rank,
// pause on interruption, and run reports that survive the app being killed.
//
// Rules this class enforces on the client side (the server enforces them for real):
//   a life is spent when /runs/start succeeds; the score shown is the server's verdict;
//   a run report is saved locally every few seconds and re-sent on the next launch.
using System;
using DotBoard.Game.Feel;
using DotBoard.Game.Net;
using DotBoard.Game.UI;
using DotBoard.Runner;
using DotBoard.Sim;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DotBoard.Game
{
    [DefaultExecutionOrder(-100)] // quality tier must be set before the track builds its pools
    public sealed class GameApp : MonoBehaviour
    {
        public RunnerController runner;
        public TrackStreamer track;
        public AppUI ui;
        public AudioManager sound;
        public Camera mainCamera;
        public Light sun;

        const string PendingKey = "pending_run";
        const float SaveEvery = 3f;

        GameSettings settings;
        ApiClient api;
        TodayDto today;
        StartRunDto run;
        float nextSave;
        bool sendingEnd, busy;
        int livesBeforeRun;

        // ------------------------------------------------------------------ startup

        void Awake()
        {
            QualityTier.Apply(QualityTier.Detect(), mainCamera != null ? mainCamera : Camera.main, sun, track);
            settings = GameSettings.Load();
            api = new ApiClient(settings.ApiUrl);
            api.SignedOut += e =>
            {
                // reset / removed at the counter: drop the run being sent and go to an empty sign-in page
                ClearPending(); run = null; sendingEnd = false;
                if (runner.Mode != RunMode.Idle) runner.ShowIdle();
                ui.Overlay.Hide(); ui.Login.Prefill(null, null); ShowLogin(); ui.Login.SetError(Loc.Error(e.Code));
            };
        }

        void Start()
        {
            ui.Build(settings.ApiUrl, settings.AllowOverride && !WebPage.IsWeb);
            Wire();
            runner.RunEnded += OnRunEnded;
            // admins (practice runs) can revive at the crash spot: 5 s to choose
            runner.OfferRevive = s => run != null && run.practice && s.Crash != CrashKind.None && s.Crash != CrashKind.TimeUp;
            runner.ReviveOffered += _ => AskRevive();
            runner.RunEvent += OnRunEvent;
            if (track != null) track.PickedUp += (_, shawarma) =>
            {
                if (runner.Mode != RunMode.Player || !shawarma) return;
                Haptics.Medium();
                ui.Hud.Flash();                                      // golden screen glow
                Rig()?.Kick();
            };
            runner.ShowIdle();
            sound.SetMusic(true);
            Boot();
        }

        void Wire()
        {
            ui.Login.Submit += (p, n) => SignIn(p, n);
            ui.Login.ServerChanged += url => { settings.SetOverride(url); api.BaseUrl = settings.ApiUrl; };

            ui.Home.Play += () => Play();
            ui.Home.ShowResult += () => ShowTodayResult();
            ui.Home.OpenWallet += () => OpenWallet();
            ui.Home.Nav += Navigate;
            ui.Home.OpenAdmin += () => AdminPanel.Open(api.BaseUrl, null, Loc.T("admin.back"), name, nameof(OnPanelPlay));
            ui.Wallet.Nav += Navigate;
            ui.Rank.Nav += Navigate;
            ui.Rank.Load += shaw => LoadBoard(shaw);

            ui.Hud.Pause += () => Pause(true);
            ui.RunOver.Again += () => Play();
            ui.RunOver.Home += () => GoHome();
            ui.RunOver.Result += () => ShowTodayResult();
            ui.Result.Close += () => GoHome();
        }

        async void Boot()
        {
            ui.Show(null);
            ui.Overlay.Loading();
            WebPage.Ready();                                    // web: hide the page's loading screen
            try
            {
                await settings.Resolve();
                api.BaseUrl = settings.ApiUrl;
                // web: the staff panel's "Play game" opened /play/#t=<panel token>
                if (WebPage.TakeStaffToken() is string staff) { OnPanelPlay("dotboard://play?t=" + Uri.EscapeDataString(staff)); return; }
                if (await OfferUpdate()) return;
                await FlushPending();
                if (!api.HasSession) { ui.Overlay.Hide(); ShowLogin(); return; }
                if (await api.Resume()) await GoHomeAsync();
                else { ui.Overlay.Hide(); ShowLogin(); }
            }
            catch (ApiException e) when (e.IsNetwork) { Offline(Boot); }
            catch (Exception e) { Debug.LogException(e); ui.Overlay.Message(Loc.Error("GENERIC"), Boot, Loc.T("common.retry")); }
        }

        // ------------------------------------------------------------------ in-app update

        AppUpdater.Latest update;

        /// <summary>Newer app on the server: ask once per launch. True while the update is running (boot waits).</summary>
        async Awaitable<bool> OfferUpdate()
        {
            if (update != null) return false;                   // already offered this launch
            var latest = await AppUpdater.Check(settings.ApiUrl);
            if (latest == null) return false;
            update = latest;
            bool? choice = null;
            ui.Overlay.Ask(Loc.F("update.ask", latest.version), Loc.T("update.yes"), Loc.T("update.later"),
                () => choice = true, () => choice = false);
            while (choice == null) await Awaitable.NextFrameAsync();
            if (choice == false) { ui.Overlay.Loading(); return false; }
            ui.Overlay.Loading(Loc.F("update.downloading", 0));
            AppUpdater.Install(latest.url, name, nameof(OnUpdateProgress));
            return true;
        }

        /// <summary>Android (DotUpdater.java) calls this by name: "p:0.42", "ok" or "fail:reason".</summary>
        public void OnUpdateProgress(string msg)
        {
            if (msg.StartsWith("p:") && float.TryParse(msg.Substring(2), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float p))
                ui.Overlay.SetText(Loc.F("update.downloading", Mathf.RoundToInt(p * 100)));
            else if (msg == "ok")
                AskInstall();
            else
                ui.Overlay.Ask(Loc.T("update.failed"), Loc.T("common.retry"), Loc.T("update.later"), () => { update = null; Boot(); }, () => Boot());
        }

        // after the download: the installer is open; if the customer backs out they can open it again or play on
        void AskInstall() => ui.Overlay.Ask(Loc.T("update.install"), Loc.T("update.again"), Loc.T("update.later"),
            () => { AppUpdater.OpenInstaller(); AskInstall(); }, () => Boot());

        void Offline(Action retry) => ui.Overlay.Message(Loc.T("common.offline") + "\n" + settings.ApiUrl, retry, Loc.T("common.retry"));

        void ShowLogin()
        {
            ui.Login.SetBusy(false);
            ui.Show(ui.Login);
        }

        async void SignIn(string phone, string name)
        {
            ui.Login.SetBusy(true);
            // Staff: typing your Staff ID (it contains @) as the name opens the counter panel.
            if (name.Contains("@")) { await StaffSignIn(phone, name); return; }
            try
            {
                await api.Register(phone, name);
                Me.Phone = TokenStore.Phone ?? phone;            // the account this phone already had, if any
                await GoHomeAsync();
            }
            catch (ApiException e) { ui.Login.SetError(Loc.Error(e.Code)); }
            catch (Exception e) { Debug.LogException(e); ui.Login.SetError(Loc.Error("GENERIC")); }
            finally { ui.Login.SetBusy(false); }
        }

        async Awaitable StaffSignIn(string phone, string staffId)
        {
            try
            {
                string token = await api.AdminLogin(phone, staffId);
                staffPhone = phone;
                staffName = staffId.Split('@')[0].Trim();
                staffToken = token; // proves the staff number when "Play game" makes the game session (kept in memory only)
                ui.Login.SetError("");
                AdminPanel.Open(api.BaseUrl, token, Loc.T("admin.back"), name, nameof(OnPanelPlay));
            }
            catch (ApiException e) { ui.Login.SetError(Loc.Error(e.Code)); }
            catch (Exception e) { Debug.LogException(e); ui.Login.SetError(Loc.Error("GENERIC")); }
            finally { ui.Login.SetBusy(false); }
        }

        string staffPhone, staffName, staffToken;
        int reviveAsk;

        async void AskRevive()
        {
            int my = ++reviveAsk;
            bool decided = false;
            await WaitReal(0.5f); // let the crash read
            if (my != reviveAsk || !runner.HoldingCrash) return;
            ui.Overlay.Ask(Loc.F("revive.ask", 5), Loc.T("revive.yes"), Loc.T("revive.no"),
                () => { decided = true; runner.Revive(); },
                () => { decided = true; runner.EndHeldRun(); });
            for (int left = 5; left > 0; left--)
            {
                ui.Overlay.SetText(Loc.F("revive.ask", left));
                await WaitReal(1f);
                if (decided || my != reviveAsk || !runner.HoldingCrash) return;
            }
            ui.Overlay.Hide();
            runner.EndHeldRun(); // no choice in 5 s: the run ends
        }

        /// <summary>"Play game" in the admin panel (Android calls this by name). Admins play unlimited practice runs.</summary>
        public async void OnPanelPlay(string link)
        {
            ui.Overlay.Loading();
            try
            {
                // dotboard://play?t=<panel token>: play as the staff member signed in to the panel,
                // even when they signed in inside the panel and not on the app's login page
                string t = PanelToken(link);
                if (!string.IsNullOrEmpty(t))
                {
                    var who = await api.PanelUser(t);
                    if (who != null && !string.IsNullOrEmpty(who.phone))
                    {
                        staffPhone = who.phone;
                        staffName = string.IsNullOrEmpty(who.name) ? "Admin" : who.name.Split('@')[0].Trim();
                        staffToken = t;
                    }
                }
                // signed in to the panel only: make the game session for the same phone (links this device)
                if (!string.IsNullOrEmpty(staffPhone) && (!api.HasSession || TokenStore.Phone != staffPhone))
                {
                    await api.Register(staffPhone, string.IsNullOrEmpty(staffName) ? "Admin" : staffName, staffToken);
                    Me.Phone = staffPhone;
                }
                await GoHomeAsync();
            }
            catch (ApiException e) { ui.Overlay.Hide(); ShowLogin(); ui.Login.SetError(Loc.Error(e.Code)); }
            catch (Exception e) { Debug.LogException(e); ui.Overlay.Hide(); ShowLogin(); ui.Login.SetError(Loc.Error("GENERIC")); }
        }

        static string PanelToken(string link)
        {
            if (string.IsNullOrEmpty(link)) return null;
            int i = link.IndexOf("t=", StringComparison.Ordinal);
            if (i < 0) return null;
            string t = link.Substring(i + 2);
            int amp = t.IndexOf('&');
            return Uri.UnescapeDataString(amp >= 0 ? t.Substring(0, amp) : t);
        }

        // ------------------------------------------------------------------ home / menus

        void GoHome() => _ = GoHomeAsync();

        async Awaitable GoHomeAsync()
        {
            if (runner.Mode != RunMode.Idle) runner.ShowIdle();
            sound.SetMusicRun(false);
            ui.Overlay.Loading();
            try
            {
                today = await api.Today();
                if (!string.IsNullOrEmpty(today?.user?.phone)) Game.UI.Me.Phone = today.user.phone;
                ui.Home.Bind(today);
                ui.Overlay.Hide();
                ui.Show(ui.Home);
            }
            catch (ApiException e) when (e.IsNetwork) { Offline(GoHome); }
            catch (ApiException e) when (e.Code == "NOT_SIGNED_IN") { ui.Overlay.Hide(); ShowLogin(); }
            catch (ApiException e) { ui.Overlay.Message(Loc.Error(e.Code), GoHome, Loc.T("common.retry")); }
        }

        void Navigate(int i)
        {
            if (i == 0) GoHome();
            else if (i == 1) { ui.Show(ui.Rank); LoadBoard(ui.Rank.ShawarmaTab); }
            else OpenWallet();
        }

        async void LoadBoard(bool shawarma)
        {
            try { ui.Rank.Bind(shawarma ? await api.ShawarmaBoard() : await api.CoinBoard(), api.User?.id); }
            catch (ApiException e) { ui.Rank.Bind(null, null); ui.Overlay.Message(Loc.Error(e.Code)); }
        }

        async void OpenWallet()
        {
            ui.Show(ui.Wallet);
            try { ui.Wallet.Bind(await api.Vouchers()); }
            catch (ApiException e) { ui.Overlay.Message(Loc.Error(e.Code)); }
        }

        /// <summary>Today's best and its voucher. Read-only: never ends the day.</summary>
        async void ShowTodayResult()
        {
            ui.Overlay.Loading();
            try
            {
                var t = await api.Today();
                var list = await api.Vouchers();
                var v = list?.Find(x => x.kind == "score" && x.day == t.day);
                ui.Overlay.Hide();
                ui.Result.Bind(t.bestToday, v);
                ui.Show(ui.Result);
            }
            catch (ApiException e) { ui.Overlay.Message(Loc.Error(e.Code)); }
        }

        // ------------------------------------------------------------------ a run

        async void Play()
        {
            if (busy) return;
            busy = true;
            ui.Overlay.Loading();
            try
            {
                await FlushPending();
                run = await api.StartRun();          // the life is spent here (server rule)
                livesBeforeRun = run.practice ? run.livesLeft : run.livesLeft + 1;
                if (today != null) today.livesLeft = run.livesLeft;
                SavePending(new RunReport { durationMs = 1 }, final: false);
                ui.Overlay.Hide();

                runner.BeginRun(run.seed, run.config ?? new GameConfig(), RunMode.Player);
                ui.Hud.ResetRun();
                ui.Show(ui.Hud);
                sound.SetMusicRun(true);
                await Countdown();
                nextSave = Time.unscaledTime + SaveEvery;
            }
            catch (ApiException e) when (e.IsNetwork) { Offline(() => { }); }
            catch (ApiException e) { ui.Overlay.Message(Loc.Error(e.Code), GoHome); }
            finally { busy = false; }
        }

        int countdownId;

        /// <summary>Wait in real time: Time.timeScale is 0 while the run is paused.</summary>
        static async Awaitable WaitReal(float seconds)
        {
            float until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until) await Awaitable.NextFrameAsync();
        }

        /// <summary>3-2-1 with the run frozen, then go. A pause during the countdown cancels it.</summary>
        async Awaitable Countdown()
        {
            int id = ++countdownId;
            runner.SetPaused(true);
            for (int i = 3; i >= 1; i--)
            {
                ui.Hud.SetCountdown(i.ToString());
                sound.Play(Sfx.Tap, 1f + (3 - i) * 0.12f);
                await WaitReal(0.6f);
                if (id != countdownId || runner.Session == null || runner.Session.Ended) { ui.Hud.SetCountdown(""); return; }
            }
            ui.Hud.SetCountdown("");
            ui.Hud.Toast(Loc.T("hud.go"), 0.6f);
            sound.Play(Sfx.RunStart);
            runner.SetPaused(false);
        }

        void OnRunEvent(RunEvent e)
        {
            if (runner.Mode != RunMode.Player) return;
            switch (e.Kind)
            {
                case RunEventKind.NearMiss: ui.Hud.Toast(Loc.T("hud.near")); break; // no vibration, no slow motion (owner)
                case RunEventKind.Crash: if (e.Crash != CrashKind.None) Haptics.Heavy(); break;
                case RunEventKind.PowerUp:
                    ui.Hud.Toast(Loc.T("hud.power." + e.Power), 1.1f);
                    Haptics.Medium();
                    Rig()?.Kick(e.Power == PowerKind.Jetpack ? 6f : 4f);
                    break;
                case RunEventKind.Stumble:
                    Haptics.Light();
                    Rig()?.Kick(3f);
                    break;
                case RunEventKind.ShieldSave:
                    ui.Hud.Toast(Loc.T("hud.shield.saved"), 1.1f);
                    Haptics.Heavy();
                    break;
            }
        }

        CameraRig rig;
        CameraRig Rig()
        {
            if (rig != null) return rig;
            rig = mainCamera != null ? mainCamera.GetComponentInParent<CameraRig>() : null;
            if (rig == null) rig = FindAnyObjectByType<CameraRig>();
            return rig;
        }

        RunSession watched;

        void Update()
        {
            var s = runner.Session;
            if (runner.Mode == RunMode.Player && s != null && !s.Ended)
            {
                if (s != watched) { watched = s; QualityTier.ResetWatch(); }
                if (!runner.Paused) QualityTier.Watch(Time.unscaledDeltaTime);   // slow phone: step quality down
                ui.Hud.Bind(s.Shawarmas, s.Coins, s.Motor.Z);
                ui.Hud.BindPowers(s);
                if (Time.unscaledTime >= nextSave && !runner.Paused) { SavePending(s.BuildReport(), final: false); nextSave = Time.unscaledTime + SaveEvery; }
            }
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Back(); // Android back button
        }

        // Phone back button: close the dialog (its "no" choice) -> pause a run -> back to home ->
        // on home / sign-in, ask before leaving (the app goes to the background, nothing is lost).
        void Back()
        {
            if (ui.Overlay.Visible) { ui.Overlay.Back(); return; }
            if (ui.Current == ui.Hud) { Pause(true); return; }
            if (ui.Current == ui.Wallet && ui.Wallet.CloseOverlay()) return;
            if (ui.Current == ui.Wallet || ui.Current == ui.Rank || ui.Current == ui.Result)
            {
                var prev = ui.PopBack();                 // the page you came from, else Home
                if (prev == null) GoHome();
                else { ui.Show(prev); ui.PopBack(); }   // Show() remembered the page we left: drop it
                return;
            }
            if (ui.Current == ui.RunOver) { GoHome(); return; }
            if ((ui.Current == ui.Home || ui.Current == ui.Login) && !WebPage.IsWeb)   // a web page cannot close itself
                ui.Overlay.Ask(Loc.T("app.leave"), Loc.T("app.leave.yes"), Loc.T("app.leave.no"), LeaveApp, null);
        }

        static void LeaveApp()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                activity.Call<bool>("moveTaskToBack", true);
                return;
            }
            catch (Exception e) { Debug.LogException(e); }
#endif
            Application.Quit();
        }

        void Pause(bool on)
        {
            if (runner.Mode != RunMode.Player || runner.Session == null || runner.Session.Ended) return;
            if (on)
            {
                if (ui.Overlay.Visible) return; // already showing the pause dialog
                countdownId++;                  // stop a running countdown
                runner.SetPaused(true);
                ui.Overlay.Message(Loc.T("hud.paused"), () => _ = Countdown(), Loc.T("hud.resume"));
            }
        }

        void OnApplicationPause(bool paused) { if (paused) Pause(true); }
        void OnApplicationFocus(bool focus) { if (!focus && !Application.isEditor) Pause(true); }

        async void OnRunEnded(RunSession s)
        {
            if (runner.Mode != RunMode.Player || run == null || sendingEnd) return;
            sendingEnd = true;
            var report = s.BuildReport();
            SavePending(report, final: true);
            sound.SetMusicRun(false);
            await WaitReal(0.9f); // let the crash read
            ui.RunOver.ShowPending(s.Crash, s.Shawarmas, s.Coins, livesBeforeRun, run.practice);
            ui.Show(ui.RunOver);

            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    var r = await api.EndRun(run.runId, report);
                    ClearPending();
                    if (today != null) { today.livesLeft = r.livesLeft; today.bestToday = r.bestToday; today.locked = today.locked || r.livesLeft == 0; }
                    ui.RunOver.ShowResult(r, s.Coins);
                    break;
                }
                catch (ApiException e) when (e.IsNetwork && attempt < 40)
                {
                    ui.RunOver.ShowRetrying();
                    await WaitReal(Mathf.Min(10f, 2f + attempt));
                }
                catch (ApiException e) when (e.Code == "RUN_ALREADY_ENDED")
                {
                    ClearPending();
                    await GoHomeAsync();
                    break;
                }
                catch (ApiException e)
                {
                    ui.RunOver.ShowOffline(Loc.Error(e.Code)); // report stays saved and is re-sent next launch
                    break;
                }
            }
            run = null;
            sendingEnd = false; // the crash stays on screen behind Run Over; Home shows the idle runner
        }

        // ------------------------------------------------------------------ pending run reports

        void SavePending(RunReport report, bool final)
        {
            if (run == null) return;
            var p = new PendingRun { runId = run.runId, report = report, final = final };
            PlayerPrefs.SetString(PendingKey, JsonConvert.SerializeObject(p));
            PlayerPrefs.Save();
        }

        static void ClearPending() { PlayerPrefs.DeleteKey(PendingKey); PlayerPrefs.Save(); }

        /// <summary>Send a run the app could not report last time (killed, offline). Network errors keep it for later.</summary>
        async Awaitable FlushPending()
        {
            var json = PlayerPrefs.GetString(PendingKey, "");
            if (json.Length == 0 || !api.HasSession) return;
            PendingRun p;
            try { p = JsonConvert.DeserializeObject<PendingRun>(json); }
            catch { ClearPending(); return; }
            if (p?.report == null || string.IsNullOrEmpty(p.runId)) { ClearPending(); return; }
            try
            {
                await api.EndRun(p.runId, p.report);
                ClearPending();
            }
            catch (ApiException e) when (!e.IsNetwork) { ClearPending(); } // already ended / unknown: nothing to resend
        }
    }
}
