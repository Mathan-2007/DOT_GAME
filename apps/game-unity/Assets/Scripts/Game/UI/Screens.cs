// The app's screens (README step 7), in the "brand board" look of the shop's sign: dark slate
// stone, white Outfit type, the o of "Dot" as an orange ring, gold hairlines, orange buttons.
// Each screen is a VisualElement that GameApp binds data to and listens to through C# events.
// Layout is code; styling is Resources/UI/DotBoard.uss.
using System;
using System.Collections.Generic;
using DotBoard.Game.Net;
using DotBoard.Runner;
using DotBoard.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotBoard.Game.UI
{
    public abstract class AppScreen : VisualElement
    {
        protected AppScreen() { AddToClassList("screen"); }
        public void SetShown(bool on) => EnableInClassList("shown", on);
        public bool Shown => ClassListContains("shown");
        /// <summary>Rebuild text after a language change.</summary>
        public virtual void Relabel() { }

        protected static VisualElement Rule() => Ui.Box("gold-rule");

        protected static HeartElement[] Hearts(VisualElement into, bool small)
        {
            var h = new HeartElement[3];
            for (int i = 0; i < 3; i++) into.Add(h[i] = new HeartElement(small));
            return h;
        }
    }

    // ================================================================== Login
    public sealed class LoginScreen : AppScreen
    {
        public event Action<string, string> Submit;     // phone, name
        public event Action<string> ServerChanged;

        readonly TextField phone, nameField, server;
        readonly Label error, sub, tagline, note, phoneLabel, nameLabel, serverLabel, nameHelp;
        readonly Button go;
        readonly VisualElement serverBox;
        int logoTaps;

        public LoginScreen(string serverUrl, bool allowServerEdit)
        {
            AddToClassList("stone");
            var page = Ui.Box("page", "fill");
            Add(page);
            page.Add(Ui.Box("spacer"));

            var hero = Ui.Box("col", "center");
            hero.Add(new ShawarmaIcon("shawarma-hero"));
            hero.Add(new BrandLogo(true));
            hero.RegisterCallback<ClickEvent>(_ => { if (allowServerEdit && ++logoTaps >= 5) serverBox.Show(true); });
            var rule = Rule(); rule.AddToClassList("rule-wide");
            hero.Add(rule, tagline = Ui.Text("", "tagline"), sub = Ui.Text("", "kicker"));
            page.Add(hero);
            page.Add(Ui.Box("spacer"));

            var form = Ui.Box("card", "form");
            page.Add(form);
            form.Add(phoneLabel = Ui.Text("", "field-label"));
            var phoneRow = Ui.Box("row");
            phoneRow.Add(Ui.Text("+91", "prefix"));
            phone = new TextField { maxLength = 10, keyboardType = TouchScreenKeyboardType.PhonePad };
            phone.AddToClassList("fill");
            phone.RegisterValueChangedCallback(e =>
            {
                var digits = new System.Text.StringBuilder();
                foreach (var ch in e.newValue) if (char.IsDigit(ch)) digits.Append(ch);
                if (digits.ToString() != e.newValue) phone.SetValueWithoutNotify(digits.ToString());
            });
            phoneRow.Add(phone);
            form.Add(phoneRow);
            form.Add(nameLabel = Ui.Text("", "field-label"));
            nameField = new TextField { maxLength = 20 };
            nameField.textEdition.hidePlaceholderOnFocus = true;
            form.Add(nameField);
            form.Add(nameHelp = Ui.Text("", "field-help"));
            form.Add(error = Ui.Text("", "error"));
            form.Add(go = Ui.Btn("", OnGo, "btn-play"));
            form.Add(note = Ui.Text("", "muted", "small", "center-text"));

            serverBox = Ui.Box("col");
            serverBox.Add(serverLabel = Ui.Text("", "field-label"));
            server = new TextField { value = serverUrl };
            server.RegisterValueChangedCallback(e => ServerChanged?.Invoke(e.newValue.Trim()));
            serverBox.Add(server);
            serverBox.Show(false);
            form.Add(serverBox);
            foreach (var f in new[] { phone, nameField, server }) NormalEditing(f);
            Relabel();

            // Phone keyboard: lift the form above it (and hide the logo to make room), so the
            // box being typed in is never behind the keyboard.
            this.page = page; this.hero = hero;
            schedule.Execute(FitKeyboard).Every(100);
        }

        /// <summary>Edit like a normal phone text box: tap puts the cursor where you tap (no select-all),
        /// and Android's own input line above the keyboard is shown, with its cursor and selection handles.</summary>
        static void NormalEditing(TextField f)
        {
            f.textSelection.selectAllOnFocus = false;
            f.textSelection.selectAllOnMouseUp = false;
            f.textSelection.doubleClickSelectsWord = true;
            // Android: show its own input line; web: Unity's extra input bar would stay stuck on screen
            f.textEdition.hideMobileInput = Net.WebPage.IsWeb;
            f.textEdition.autoCorrection = false;
        }

        readonly VisualElement page, hero;
        float lift = -1;

        void FitKeyboard()
        {
            float px = 0;
            if (Net.WebPage.IsWeb)
            {
                // web: the browser measures the keyboard exactly (a guess here would lift the form
                // twice when the browser also shrinks the page, throwing it to the top)
                float share = Net.WebPage.KeyboardShare;
                if (share > 0 && panel != null) px = share * panel.visualTree.layout.height + 12;
            }
            else if (TouchScreenKeyboard.isSupported && TouchScreenKeyboard.visible && panel != null)
            {
                float kb = TouchScreenKeyboard.area.height;
                if (kb <= 1) kb = Screen.height * 0.42f;           // some phones don't report the size
                px = kb * panel.visualTree.layout.height / Mathf.Max(1, Screen.height) + 12;
            }
            if (Mathf.Abs(px - lift) < 1) return;
            lift = px;
            page.style.paddingBottom = px > 0 ? new StyleLength(px) : new StyleLength(StyleKeyword.Null);
            hero.Show(px == 0);
        }

        public void Prefill(string p, string n) { phone.value = p ?? ""; nameField.value = n ?? ""; }

        /// <summary>While signing in: the keyboard goes down and the boxes are locked (no cursor), so the
        /// number or name can't be changed halfway; unlocked again if sign-in fails.</summary>
        public void SetBusy(bool busy)
        {
            go.SetEnabled(!busy);
            if (busy)
            {
                error.text = "";
                focusController?.focusedElement?.Blur();
                Net.WebPage.Keyboard(false);
            }
            else Net.WebPage.Keyboard(Shown);    // after a good sign-in the game is already showing
            foreach (var f in new[] { phone, nameField, server }) f.SetEnabled(!busy);
        }
        public void SetError(string text) => error.text = text ?? "";

        void OnGo()
        {
            string p = phone.value.Trim(), n = nameField.value.Trim();
            if (p.Length != 10 || p[0] < '6') { SetError(Loc.T("login.badphone")); return; }
            if (n.Length == 0) { SetError(Loc.T("login.badname")); return; }
            SetBusy(true);                                // close the keyboard, lock the boxes
            Submit?.Invoke(p, n);
        }

        public override void Relabel()
        {
            tagline.text = Loc.T("app.tagline"); sub.text = Loc.T("app.sub").ToUpperInvariant();
            phoneLabel.text = Loc.T("login.phone"); nameLabel.text = Loc.T("login.name");
            go.text = Loc.T("login.go"); note.text = Loc.T("login.note");
            serverLabel.text = Loc.T("login.server");
            nameField.textEdition.placeholder = Loc.T("login.namehint");
            nameHelp.text = Loc.T("login.namehelp");
        }
    }

    // ================================================================== Nav (Home / Rank / Wallet)
    public sealed class NavBar : VisualElement
    {
        public event Action<int> Selected;
        readonly Button[] items = new Button[3];
        static readonly string[] Keys = { "nav.home", "nav.rank", "nav.wallet" };

        public NavBar()
        {
            AddToClassList("nav");
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                items[i] = Ui.Btn("", () => Selected?.Invoke(k), "btn-ghost", "nav-item");
                Add(items[i]);
            }
            Relabel();
        }

        public void SetActive(int i) { for (int k = 0; k < 3; k++) items[k].EnableInClassList("active", k == i); }
        public void Relabel() { for (int k = 0; k < 3; k++) items[k].text = Loc.T(Keys[k]); }
    }

    // ================================================================== Home
    /// <summary>Stone board with a gold-framed window onto the 3D street, where the runner stands.</summary>
    public sealed class HomeScreen : AppScreen
    {
        public event Action Play, ShowResult, OpenWallet, OpenAdmin;
        public event Action<int> Nav;

        readonly Button adminBtn;
        readonly Label hello, livesNote, best, bestL, coins, coinsL, prize, prizeEnds, vouchers, tiers, tagline;
        readonly Button play, sound, rankBtn, walletBtn;
        readonly HeartElement[] hearts;
        readonly VisualElement voucherChip;
        TodayDto data;

        public HomeScreen()
        {
            pickingMode = PickingMode.Ignore;

            // ---- top board: lives, coins, best, logo
            var top = Ui.Box("stone", "board-top");
            var row = Ui.Box("row", "top-row");
            var left = Ui.Box("col");
            var hp = Ui.Box("pill-box", "row");
            hearts = Hearts(hp, true);
            left.Add(hp);
            var settings = Ui.Box("row");
            settings.Add(sound = Ui.Btn("", ToggleSound, "pill"));
            settings.Add(adminBtn = Ui.Btn("", () => OpenAdmin?.Invoke(), "pill", "pill-admin"));
            adminBtn.Show(false);
            left.Add(settings);
            var right = Ui.Box("col", "right");
            right.Add(Stat("coin-ring", out coins, out coinsL), Stat("best-dot", out best, out bestL));
            row.Add(left, Ui.Box("spacer"), right);
            top.Add(row);

            var lockup = Ui.Box("row", "lockup");
            lockup.Add(new ShawarmaIcon("shawarma-small"));
            var lcol = Ui.Box("col", "fill");
            lcol.Add(new BrandLogo(), Rule(), tagline = Ui.Text("", "tagline-small"));
            lockup.Add(lcol);
            top.Add(lockup);
            var hrow = Ui.Box("row");
            hrow.Add(hello = Ui.Text("", "hello"), Ui.Box("spacer"), livesNote = Ui.Text("", "note-right"));
            top.Add(hrow);
            Add(top);

            // ---- the window: the 3D street and the runner show through it
            var window = new StreetWindow();
            window.AddToClassList("fill");
            Add(window);

            // ---- bottom board: weekly prize, vouchers, PLAY, tiles
            var bottom = Ui.Box("stone", "board-bottom");
            var banner = Ui.Box("card", "row", "banner");
            var bcol = Ui.Box("col", "fill");
            bcol.Add(prize = Ui.Text("", "banner-title"), prizeEnds = Ui.Text("", "banner-sub"));
            banner.Add(bcol, Ui.Text("›", "chevron"));
            banner.RegisterCallback<ClickEvent>(_ => Nav?.Invoke(1));
            bottom.Add(banner);

            voucherChip = Ui.Box("ticket", "row");
            voucherChip.Add(new ShawarmaIcon("shawarma-tiny"), vouchers = Ui.Text("", "ticket-text"), Ui.Box("spacer"), Ui.Text("›", "chevron-dark"));
            voucherChip.RegisterCallback<ClickEvent>(_ => OpenWallet?.Invoke());
            bottom.Add(voucherChip);

            bottom.Add(play = Ui.Btn("", OnPlay, "btn-play"));
            var tiles = Ui.Box("row", "tiles");
            tiles.Add(rankBtn = Ui.Btn("", () => Nav?.Invoke(1), "btn-ghost", "tile"),
                      walletBtn = Ui.Btn("", () => OpenWallet?.Invoke(), "btn-ghost", "tile"));
            bottom.Add(tiles, tiers = Ui.Text("", "tiers"));
            Add(bottom);

            schedule.Execute(Tick).Every(1000);
            Relabel();
        }

        static VisualElement Stat(string icon, out Label value, out Label label)
        {
            var c = Ui.Box("pill-box", "row", "stat-pill");
            c.Add(Ui.Box(icon), value = Ui.Text("0", "stat-value"), label = Ui.Text("", "stat-label"));
            return c;
        }

        void ToggleSound() { Feel.AudioManager.Muted = !Feel.AudioManager.Muted; Relabel(); }

        void OnPlay()
        {
            if (data != null && data.locked) ShowResult?.Invoke();
            else Play?.Invoke();
        }

        public void Bind(TodayDto d)
        {
            data = d;
            if (d == null) return;
            adminBtn.Show(d.user?.role == "admin");
            int lives = Mathf.Clamp(d.livesLeft, 0, 3);
            for (int i = 0; i < 3; i++) hearts[i].Full = i < lives && !d.locked;
            best.text = d.bestToday.ToString();
            coins.text = d.coinsThisWeek.ToString();
            int active = d.activeVouchers?.Count ?? 0;
            voucherChip.Show(active > 0);
            vouchers.text = Loc.F("home.vouchers", active);
            Relabel();
        }

        void Tick()
        {
            if (data == null) return;
            prizeEnds.text = Loc.F("home.prizeends", Loc.Countdown(data.weekEndsAt.ToUniversalTime() - DateTime.UtcNow));
            if (data.livesLeft == 0 && !data.locked)
                livesNote.text = Loc.T("home.livesreset") + " · " + Loc.Countdown(data.nextLivesAt.ToUniversalTime() - DateTime.UtcNow);
        }

        public override void Relabel()
        {
            sound.text = Loc.T("common.sound") + (Feel.AudioManager.Muted ? ": off" : ": on");
            adminBtn.text = Loc.T("admin.open");
            var d = data;
            bestL.text = Loc.T("home.best") + (d?.shawarmaRank != null ? " · #" + d.shawarmaRank : "");
            coinsL.text = Loc.T("home.coins") + (d?.coinRank != null ? " · #" + d.coinRank : "");
            tagline.text = Loc.T("app.runner");
            prize.text = Loc.T("home.prize");
            tiers.text = Loc.T("home.tiers");
            rankBtn.text = Loc.T("nav.rank");
            walletBtn.text = Loc.T("nav.wallet");
            hello.text = Loc.F("home.hi", d?.user?.name ?? "");
            livesNote.text = d != null && d.practice ? Loc.T("home.practice") : d != null && d.livesLeft == 0 && !d.locked ? Loc.T("home.livesreset") : "";
            if (d != null && d.locked)
            {
                play.text = Loc.T("home.result");
                play.SetEnabled(true);
                livesNote.text = Loc.T("home.locked");
            }
            else
            {
                play.text = Loc.T("home.play");
                play.SetEnabled(d == null || d.livesLeft > 0);
            }
            play.EnableInClassList("long", play.text.Length > 6);
            Tick();
        }
    }

    // ================================================================== HUD
    public sealed class HudScreen : AppScreen
    {
        public event Action Pause;
        readonly Label shawarmas, coins, dist, save, toast, countdown;
        readonly VisualElement popLayer, flash;
        int lastShaw = -1, lastCoins = -1;
        float flashT = -1;
        static Texture2D vignette;
        float toastUntil;
        readonly VisualElement powersBox;
        readonly VisualElement[] powerRow = new VisualElement[4], powerFill = new VisualElement[4];
        readonly Label[] powerName = new Label[4];
        readonly bool[] powerShown = new bool[4];

        /// <summary>One row per active power-up: its colour, name and a bar that empties as it runs out
        /// (blinks in the last 2 s). The shield row stays full until it saves you or times out.</summary>
        public void BindPowers(RunSession s)
        {
            for (int k = 0; k < 4; k++)
            {
                var kind = (PowerKind)k;
                bool on = s != null && (kind == PowerKind.Shield ? s.ShieldUp : s.PowerActive(kind));
                if (on != powerShown[k])
                {
                    powerShown[k] = on;
                    powerRow[k].style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                    var row = powerRow[k];
                    if (on) row.experimental.animation.Scale(1.15f, 90).OnCompleted(() => row.experimental.animation.Scale(1f, 140));
                }
                if (!on) continue;
                float f = (float)s.PowerFraction(kind);
                powerFill[k].style.width = Length.Percent(f * 100f);
                bool blink = s.PowerLeft(kind) < 2.0 && Mathf.Repeat(Time.unscaledTime * 5f, 1f) < 0.45f;
                powerRow[k].style.opacity = blink ? 0.35f : 1f;
            }
        }

        public HudScreen()
        {
            pickingMode = PickingMode.Ignore;
            var top = Ui.Box("hud-top");
            top.pickingMode = PickingMode.Ignore;
            var s = Ui.Box("pill-box", "row", "hud-score");
            s.Add(new ShawarmaIcon("shawarma-hud"), shawarmas = Ui.Text("0", "hud-count"));
            var c = Ui.Box("pill-box", "row", "hud-coins");
            c.Add(Ui.Box("coin-ring"), coins = Ui.Text("0", "hud-count-small"));
            var stack = Ui.Box("col", "right");
            stack.pickingMode = PickingMode.Ignore;
            stack.Add(s, save = Ui.Text("", "hud-save"), c, dist = Ui.Text("0 m", "hud-dist"));
            top.Add(Ui.Btn("II", () => Pause?.Invoke(), "btn-ghost", "hud-pause"), Ui.Box("spacer"), stack);
            Add(top);
            Add(popLayer = Ui.Box());
            popLayer.pickingMode = PickingMode.Ignore;
            popLayer.style.position = Position.Absolute; popLayer.style.left = 0; popLayer.style.top = 0; popLayer.style.right = 0; popLayer.style.bottom = 0;
            Add(flash = new VisualElement());
            flash.pickingMode = PickingMode.Ignore;
            flash.style.position = Position.Absolute; flash.style.left = 0; flash.style.top = 0; flash.style.right = 0; flash.style.bottom = 0;
            flash.style.backgroundImage = new StyleBackground(Vignette());
            flash.style.opacity = 0;
            schedule.Execute(FadeFlash).Every(16);
            Add(powersBox = Ui.Box("hud-powers"));
            powersBox.pickingMode = PickingMode.Ignore;
            for (int k = 0; k < 4; k++)
            {
                var kind = (PowerKind)k;
                var pc = Art.StreetArt.PowerColor(kind);
                var row = Ui.Box("hud-power");
                row.pickingMode = PickingMode.Ignore;
                var dot = Ui.Box("hud-power-dot");
                dot.style.backgroundColor = pc;
                var col = Ui.Box("hud-power-col");
                powerName[k] = Ui.Text(Loc.T("hud.bar." + kind), "hud-power-name");
                var track = Ui.Box("hud-power-track");
                powerFill[k] = Ui.Box("hud-power-fill");
                powerFill[k].style.backgroundColor = pc;
                track.Add(powerFill[k]);
                col.Add(powerName[k]); col.Add(track);
                row.Add(dot); row.Add(col);
                row.style.display = DisplayStyle.None;
                powerRow[k] = row;
                powersBox.Add(row);
            }
            Add(toast = Ui.Text("", "toast"));
            toast.pickingMode = PickingMode.Ignore;
            Add(countdown = Ui.Text("", "countdown"));
            countdown.style.position = Position.Absolute; countdown.style.left = 0; countdown.style.right = 0; countdown.style.top = 660;
            countdown.pickingMode = PickingMode.Ignore;
        }

        /// <summary>Golden glow from the screen edges (shawarma caught).</summary>
        public void Flash() { flashT = 0; flash.style.opacity = 1; }

        void FadeFlash()
        {
            if (flashT < 0) return;
            flashT += 0.016f / 0.45f;
            if (flashT >= 1) { flashT = -1; flash.style.opacity = 0; return; }
            flash.style.opacity = (1 - flashT) * (1 - flashT);
        }

        /// <summary>Transparent centre, warm gold edges.</summary>
        static Texture2D Vignette()
        {
            if (vignette != null) return vignette;
            const int w = 64, h = 128;
            vignette = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "HudVignette" };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Abs((x + 0.5f) / w * 2 - 1), dy = Mathf.Abs((y + 0.5f) / h * 2 - 1);
                    float e = Mathf.Clamp01((Mathf.Max(dx, dy) - 0.55f) / 0.45f);
                    px[y * w + x] = new Color32(255, 196, 70, (byte)(e * e * 200));
                }
            vignette.SetPixels32(px);
            vignette.Apply(false, false);
            return vignette;
        }

        public void ResetRun() { lastShaw = lastCoins = -1; toast.text = ""; countdown.text = ""; popLayer.Clear(); Bind(0, 0, 0); BindPowers(null); }

        public void Bind(int shaw, int coinCount, double meters)
        {
            if (shaw != lastShaw)
            {
                if (lastShaw >= 0 && shaw > lastShaw) Bump(shawarmas, "+1", 760, 230);
                shawarmas.text = shaw.ToString(); lastShaw = shaw;
                save.text = shaw <= 0 ? "" : Price.Off(shaw) >= Price.Full ? Loc.T("hud.free") : Loc.F("hud.save", Price.Off(shaw));
            }
            if (coinCount != lastCoins) { coins.text = coinCount.ToString(); lastCoins = coinCount; }
            dist.text = Loc.F("hud.m", (int)meters);
            if (toastUntil > 0 && Time.unscaledTime > toastUntil) { toast.text = ""; toastUntil = 0; }
        }

        public void Toast(string text, float seconds = 0.8f) { toast.text = text; toastUntil = Time.unscaledTime + seconds; }
        public void SetCountdown(string text) => countdown.text = text ?? "";

        /// <summary>"+1" that floats up from the counter, and the counter itself pops.</summary>
        void Bump(Label counter, string text, float x, float y)
        {
            counter.experimental.animation.Scale(1.35f, 90).OnCompleted(() => counter.experimental.animation.Scale(1f, 160));
            var pop = Ui.Text(text, "pop");
            pop.style.left = x; pop.style.top = y;
            popLayer.Add(pop);
            pop.experimental.animation.Start(0f, 1f, 700, (e, k) =>
            {
                e.style.top = y + 40 - 140 * k;
                e.style.opacity = 1 - k * k;
            }).OnCompleted(() => pop.RemoveFromHierarchy());
        }
    }

    // ================================================================== Run over
    public sealed class RunOverScreen : AppScreen
    {
        public event Action Again, Home, Result;
        readonly Label title, score, scoreL, coins, best, status;
        readonly Button again, home, result;
        readonly HeartElement[] hearts;
        readonly VisualElement spinner;
        CrashKind crash;

        public RunOverScreen()
        {
            var tint = Ui.Box("dim", "fill", "center"); // the crash stays visible behind
            Add(tint);
            var p = Ui.Box("card", "stone", "center", "sheet");
            tint.Add(p);
            p.Add(title = Ui.Text("", "title", "center-text", "wrap"));
            var hrow = Ui.Box("hearts");
            hearts = Hearts(hrow, false);
            p.Add(hrow);
            p.Add(score = Ui.Text("0", "huge"), scoreL = Ui.Text("", "stat-label-big"));
            var r = Rule(); r.AddToClassList("rule-short");
            p.Add(r);
            p.Add(coins = Ui.Text("", "bold"), best = Ui.Text("", "muted"));
            p.Add(spinner = Ui.Box("spinner"));
            p.Add(status = Ui.Text("", "muted", "small", "center-text", "wrap"));
            p.Add(again = Ui.Btn("", () => Again?.Invoke(), "btn-play"));
            p.Add(result = Ui.Btn("", () => Result?.Invoke(), "btn-gold"));
            p.Add(home = Ui.Btn("", () => Home?.Invoke(), "btn-ghost"));
            schedule.Execute(() => spinner.style.rotate = new Rotate(new Angle(Time.realtimeSinceStartup * 360f % 360f))).Every(16);
        }

        /// <summary>Show the local result right away while the server checks the run.</summary>
        public void ShowPending(CrashKind kind, int shawarmas, int coinCount, int livesBefore, bool practice = false)
        {
            crash = kind;
            title.text = Loc.T("over." + kind);
            score.text = shawarmas.ToString();
            scoreL.text = Loc.T("over.score");
            coins.text = Loc.F("over.coins", coinCount);
            best.text = "";
            status.text = Loc.T("over.sending");
            spinner.Show(true);
            livesBefore = Mathf.Clamp(livesBefore, 0, 3);
            for (int i = 0; i < 3; i++) hearts[i].Full = i < livesBefore;
            if (livesBefore > 0 && !practice) hearts[livesBefore - 1].Crack(); // the life this run used (practice uses none)
            again.Show(false); home.Show(false); result.Show(false);
        }

        public void ShowRetrying() => status.text = Loc.T("over.retry");

        public void ShowResult(EndRunDto r, int localCoins)
        {
            spinner.Show(false);
            score.text = r.score.ToString();
            coins.text = Loc.F("over.coins", r.coins) + (r.coins < localCoins && r.status == "valid" ? " " + Loc.T("over.capped") : "");
            best.text = r.practice ? Loc.T("over.practice") : Loc.F("over.best", r.bestToday, Price.Pay(r.bestToday));
            status.text = r.status == "valid" ? "" : Loc.T("over.rejected");
            for (int i = 0; i < 3; i++) if (hearts[i].Full != (i < r.livesLeft)) hearts[i].Full = i < r.livesLeft;
            again.text = r.practice ? Loc.T("over.againpractice") : Loc.F("over.again", r.livesLeft);
            again.Show(r.livesLeft > 0);
            result.text = Loc.T("home.result");
            result.Show(!r.practice && (r.voucher != null || r.livesLeft == 0));
            home.text = Loc.T("over.home");
            home.Show(true);
        }

        public void ShowOffline(string message)
        {
            spinner.Show(false);
            status.text = message;
            home.text = Loc.T("over.home");
            home.Show(true);
        }

        public override void Relabel() { title.text = Loc.T("over." + crash); scoreL.text = Loc.T("over.score"); }
    }

    // ================================================================== Today's result
    public sealed class ResultScreen : AppScreen
    {
        public event Action Close;
        readonly Label title, bestL, best, hint;
        readonly CounterPass pass;
        readonly Button close;

        public ResultScreen()
        {
            AddToClassList("stone");
            var p = Ui.Box("page", "fill", "center");
            Add(p);
            p.Add(new BrandLogo());
            var r = Rule(); r.AddToClassList("rule-short");
            p.Add(r);
            p.Add(title = Ui.Text("", "title", "gold"));
            p.Add(best = Ui.Text("0", "huge"), bestL = Ui.Text("", "stat-label-big"));
            p.Add(pass = new CounterPass());
            p.Add(hint = Ui.Text("", "muted", "center-text", "wrap"));
            p.Add(close = Ui.Btn("", () => Close?.Invoke(), "btn-ghost", "wide"));
        }

        public void Bind(int bestToday, VoucherDto v)
        {
            title.text = Loc.T("result.title");
            best.text = bestToday.ToString();
            bestL.text = Loc.T("result.best");
            pass.Show(v != null);
            if (v != null)
            {
                pass.Bind(v);
                hint.text = Loc.T("result.show");
                Feel.AudioManager.Instance?.Play(Feel.Sfx.VoucherWin);
                Feel.Haptics.Medium();
            }
            else
            {
                hint.text = Loc.T("result.none");
            }
            close.text = Loc.T("common.close");
        }
    }

    // ================================================================== Wallet
    public sealed class WalletScreen : AppScreen
    {
        public event Action<int> Nav;
        readonly ScrollView list;
        readonly Label title, hint;
        readonly NavBar nav;
        readonly VisualElement qrOverlay;
        readonly CounterPass bigPass;
        readonly Button qrClose;
        List<VoucherDto> items = new List<VoucherDto>();
        static readonly TimeSpan Ist = new TimeSpan(5, 30, 0);

        public WalletScreen()
        {
            AddToClassList("stone");
            var top = Ui.Box("topbar"); top.Add(title = Ui.Text("", "topbar-title")); Add(top);
            var rule = Rule(); rule.AddToClassList("rule-page"); Add(rule);
            Add(hint = Ui.Text("", "tiny", "muted", "center-text"));
            Add(list = new ScrollView(ScrollViewMode.Vertical));
            list.AddToClassList("list");
            nav = new NavBar(); nav.SetActive(2); nav.Selected += i => Nav?.Invoke(i);
            Add(nav);

            qrOverlay = Ui.Box("overlay");
            var d = Ui.Box("dialog", "stone", "center");
            d.Add(bigPass = new CounterPass());
            d.Add(qrClose = Ui.Btn("", () => qrOverlay.Show(false), "btn-ghost", "wide"));
            qrOverlay.Add(d);
            qrOverlay.Show(false);
            Add(qrOverlay);
            Relabel();
        }

        public void Bind(List<VoucherDto> vouchers) { items = vouchers ?? new List<VoucherDto>(); Render(); }

        /// <summary>One list, newest first, under a heading for the day each reward was received (IST).
        /// Used and expired ones stay in place, greyed with their stamp.</summary>
        void Render()
        {
            list.Clear();
            var sorted = new List<VoucherDto>(items);
            sorted.Sort((a, b) => b.issuedAt.CompareTo(a.issuedAt));
            var today = (DateTime.UtcNow + Ist).Date;
            DateTime? current = null;
            bool anyActive = false;
            foreach (var v in sorted)
            {
                var day = (v.issuedAt.ToUniversalTime() + Ist).Date;
                if (current != day)
                {
                    current = day;
                    list.Add(Ui.Text(DayLabel(day, today), "day-head"));
                }
                list.Add(new VoucherCard(v, OpenQr));
                anyActive |= v.status == "active";
            }
            if (sorted.Count == 0) list.Add(Ui.Text(Loc.T("wallet.empty"), "empty"));
            hint.text = anyActive ? Loc.T("wallet.tap") : "";
        }

        static string DayLabel(DateTime day, DateTime today)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string date = day.ToString("ddd, d MMM", inv);
            if (day == today) return Loc.T("wallet.today") + " · " + date;
            if (day == today.AddDays(-1)) return Loc.T("wallet.yesterday") + " · " + date;
            return day.Year == today.Year ? date : day.ToString("ddd, d MMM yyyy", inv);
        }

        void OpenQr(VoucherDto v)
        {
            bigPass.Bind(v);
            qrOverlay.Show(true);
        }

        public bool CloseOverlay() { if (qrOverlay.ClassListContains("hidden")) return false; qrOverlay.Show(false); return true; }

        public override void Relabel()
        {
            title.text = Loc.T("wallet.title");
            qrClose.text = Loc.T("common.close");
            nav.Relabel();
            Render();
        }
    }

    // ================================================================== Rank
    public sealed class RankScreen : AppScreen
    {
        public event Action<int> Nav;
        public event Action<bool> Load; // true = shawarma board, false = coins
        readonly Button tShaw, tCoins;
        readonly ScrollView list;
        readonly Label title, total;
        readonly NavBar nav;
        bool shaw = true;

        public RankScreen()
        {
            AddToClassList("stone");
            var top = Ui.Box("topbar"); top.Add(title = Ui.Text("", "topbar-title"), Ui.Box("spacer"), total = Ui.Text("", "small", "muted")); Add(top);
            var rule = Rule(); rule.AddToClassList("rule-page"); Add(rule);
            var bar = Ui.Box("tabs");
            bar.Add(tShaw = Ui.Btn("", () => Select(true), "tab"), tCoins = Ui.Btn("", () => Select(false), "tab"));
            Add(bar);
            Add(list = new ScrollView(ScrollViewMode.Vertical));
            list.AddToClassList("list");
            nav = new NavBar(); nav.SetActive(1); nav.Selected += i => Nav?.Invoke(i);
            Add(nav);
            Relabel();
        }

        public bool ShawarmaTab => shaw;

        void Select(bool s) { shaw = s; Relabel(); list.Clear(); list.Add(Ui.Text(Loc.T("common.loading"), "empty")); Load?.Invoke(s); }

        public void Bind(BoardDto b, string myId)
        {
            list.Clear();
            total.text = b != null ? Loc.F(b.total == 1 ? "rank.player1" : "rank.players", b.total) : "";
            if (b == null || b.rows.Count == 0) { list.Add(Ui.Text(Loc.T("rank.empty"), "empty")); return; }
            foreach (var r in b.rows)
            {
                var row = Ui.Box("board-row");
                if (r.userId == myId) row.AddToClassList("me");
                var rank = Ui.Text("#" + r.rank, "board-rank");
                if (r.rank <= 3) rank.AddToClassList("top");
                row.Add(rank, Ui.Text(r.userId == myId ? r.name + " · " + Loc.T("rank.you") : r.name, "board-name"), Ui.Text(r.score.ToString(), "board-score"));
                list.Add(row);
            }
        }

        public override void Relabel()
        {
            title.text = Loc.T("rank.title");
            tShaw.text = Loc.T("rank.shawarma"); tCoins.text = Loc.T("rank.coins");
            tShaw.EnableInClassList("active", shaw); tCoins.EnableInClassList("active", !shaw);
            nav.Relabel();
        }
    }

    // ================================================================== Overlays
    /// <summary>Loading spinner, message and confirm dialogs on top of everything.</summary>
    public sealed class Overlay : VisualElement
    {
        readonly VisualElement dialog, spinner;
        readonly Label text;
        readonly Button ok, cancel;
        Action onOk, onCancel;

        public Overlay()
        {
            AddToClassList("overlay");
            dialog = Ui.Box("dialog", "stone", "center");
            dialog.Add(spinner = Ui.Box("spinner"), text = Ui.Text("", "dialog-text"));
            var row = Ui.Box("row", "dialog-buttons");
            row.Add(cancel = Ui.Btn("", () => { var c = onCancel; Hide(); c?.Invoke(); }, "btn-ghost", "fill"),
                    ok = Ui.Btn("", () => { var o = onOk; Hide(); o?.Invoke(); }, "fill"));
            dialog.Add(row);
            Add(dialog);
            schedule.Execute(() => spinner.style.rotate = new Rotate(new Angle(Time.realtimeSinceStartup * 360f % 360f))).Every(16);
            Hide();
        }

        public bool Visible => !ClassListContains("hidden");

        public void Loading(string message = null)
        {
            Prepare(message ?? Loc.T("common.loading"), true, null, null);
            ok.Show(false); cancel.Show(false);
        }

        public void Message(string message, Action then = null, string okText = null)
        {
            Prepare(message, false, then, null);
            ok.text = okText ?? Loc.T("common.ok");
            ok.Show(true); cancel.Show(false);
        }

        public void Confirm(string message, Action yes, Action no = null)
        {
            Prepare(message, false, yes, no);
            ok.text = Loc.T("common.ok"); cancel.text = Loc.T("common.cancel");
            ok.Show(true); cancel.Show(true);
        }

        void Prepare(string message, bool busy, Action yes, Action no)
        {
            text.text = message;
            spinner.Show(busy);
            onOk = yes; onCancel = no;
            this.Show(true);
        }

        /// <summary>Two choices with custom labels; <see cref="SetText"/> can update the message (countdowns).</summary>
        public void Ask(string message, string yesText, string noText, Action yes, Action no)
        {
            Prepare(message, false, yes, no);
            ok.text = yesText; cancel.text = noText;
            ok.Show(true); cancel.Show(true);
        }

        public void SetText(string message) => text.text = message;

        /// <summary>Phone back button on a dialog: the "no" choice if there is one, else OK. Ignored while loading.</summary>
        public void Back()
        {
            if (!Visible || !spinner.ClassListContains("hidden")) return;
            if (!cancel.ClassListContains("hidden")) { var c = onCancel; Hide(); c?.Invoke(); }
            else if (!ok.ClassListContains("hidden")) { var o = onOk; Hide(); o?.Invoke(); }
        }

        public void Hide() => this.Show(false);
    }
}
