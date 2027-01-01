// App text. English only (owner's rule); the Tamil column is kept unused for a possible later switch.
// Error codes from the API map to friendly text here (Loc.Error).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DotBoard.Game.UI
{
    public static class Loc
    {
        public static bool Tamil { get; private set; } = false;
        public static event Action Changed;

        public static void SetTamil(bool on)
        {
            on = false; // English only
            if (Tamil == on) return;
            Tamil = on;
            PlayerPrefs.SetString("lang", on ? "ta" : "en");
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static string T(string key)
        {
            if (!S.TryGetValue(key, out var p)) return key;
            return Tamil && !string.IsNullOrEmpty(p.ta) ? p.ta : p.en;
        }

        public static string F(string key, params object[] args) => string.Format(T(key), args);

        public static string Error(string code) => S.ContainsKey("err." + code) ? T("err." + code) : T("err.GENERIC");

        static readonly Dictionary<string, (string en, string ta)> S = new Dictionary<string, (string, string)>
        {
            // ---- login
            ["app.title"] = ("DOT BOARD", "டாட் போர்டு"),
            ["app.sub"] = ("Shawarma Runner", "ஷவர்மா ரன்னர்"),
            ["app.tagline"] = ("SHAWARMA <color=#F26A21>•</color> BBQ <color=#F26A21>•</color> LOADED FRIES <color=#F26A21>•</color> JUICE <color=#F26A21>•</color> ICE CREAM", "SHAWARMA <color=#F26A21>•</color> BBQ <color=#F26A21>•</color> LOADED FRIES <color=#F26A21>•</color> JUICE <color=#F26A21>•</color> ICE CREAM"),
            ["app.runner"] = ("RUNNER <color=#F26A21>•</color> SHAWARMA <color=#F26A21>•</color> BBQ <color=#F26A21>•</color> FRIES", "ரன்னர் <color=#F26A21>•</color> ஷவர்மா <color=#F26A21>•</color> BBQ"),
            ["login.phone"] = ("Your mobile number", "கைபேசி எண்"),
            ["login.name"] = ("Your name", "உங்கள் பெயர்"),
            ["login.namehint"] = ("e.g. Ravi", "எ.கா. ரவி"),
            ["login.namehelp"] = ("Your first name. It shows on the leaderboard.", "உங்கள் முதல் பெயர். தரவரிசையில் காட்டப்படும்."),
            ["login.go"] = ("Start playing", "விளையாடத் தொடங்கு"),
            ["login.note"] = ("One number per phone.", "OTP இல்லை. ஒரு கைபேசிக்கு ஒரு எண்."),
            ["login.badphone"] = ("Enter a 10-digit mobile number", "10 இலக்க கைபேசி எண்ணை உள்ளிடவும்"),
            ["login.badname"] = ("Enter your name", "உங்கள் பெயரை உள்ளிடவும்"),
            ["admin.open"] = ("Counter", "கவுண்டர்"),
            ["admin.back"] = ("Back to game", "விளையாட்டுக்குத் திரும்பு"),
            ["login.server"] = ("Server address (testing)", "சர்வர் முகவரி (சோதனை)"),

            // ---- home
            ["home.hi"] = ("Hi, {0}", "வணக்கம், {0}"),
            ["home.lives"] = ("Lives today", "இன்றைய உயிர்கள்"),
            ["revive.ask"] = ("Revive? {0}", "மீண்டும் தொடரவா? {0}"),
            ["revive.yes"] = ("Revive", "தொடர்"),
            ["revive.no"] = ("End run", "முடி"),
            ["home.practice"] = ("Admin: unlimited practice runs", "நிர்வாகி: வரம்பற்ற பயிற்சி"),
            ["over.practice"] = ("Practice run · no rewards for admins", "பயிற்சி ஓட்டம்"),
            ["over.againpractice"] = ("Play again", "மீண்டும் விளையாடு"),
            ["home.livesreset"] = ("New lives at midnight", "நள்ளிரவில் புதிய உயிர்கள்"),
            ["home.best"] = ("Today's best", "இன்றைய சிறந்தது"),
            ["home.srank"] = ("Shawarma rank", "ஷவர்மா தரம்"),
            ["home.coins"] = ("Coins this week", "இந்த வார நாணயங்கள்"),
            ["home.crank"] = ("Coin rank", "நாணய தரம்"),
            ["home.prize"] = ("Top 3 coin collectors win any 1 item!", "முதல் 3 நாணய சேகரிப்பாளர்களுக்கு ஏதேனும் 1 உணவு இலவசம்!"),
            ["home.prizeends"] = ("Ends Sunday 11:59 PM · {0}", "ஞாயிறு இரவு 11:59 க்கு முடிகிறது · {0}"),
            ["home.play"] = ("PLAY", "விளையாடு"),
            ["home.lock"] = ("Lock my score", "மதிப்பெண் பூட்டு"),
            ["home.lockask"] = ("Lock today's best ({0})? You cannot play again today.", "இன்றைய சிறந்ததை ({0}) உறுதிசெய்யவா? இன்று மீண்டும் விளையாட முடியாது."),
            ["home.locked"] = ("Done for today. New lives at midnight", "இன்று உறுதிசெய்யப்பட்டது"),
            ["home.result"] = ("See today's result", "இன்றைய முடிவைப் பார்"),
            ["home.vouchers"] = ("{0} active voucher(s)", "{0} செயலில் உள்ள வவுச்சர்(கள்)"),
            ["home.norank"] = ("—", "—"),
            ["home.tiers"] = ("Every shawarma you collect = ₹1 off your ₹99 shawarma · 99 = free", "ஒவ்வொரு ஷவர்மாவுக்கும் ₹99 ஷவர்மாவில் ₹1 தள்ளுபடி · 99 = இலவசம்"),

            // ---- nav
            ["nav.home"] = ("Home", "முகப்பு"),
            ["nav.rank"] = ("Rank", "தரவரிசை"),
            ["nav.wallet"] = ("Wallet", "பணப்பை"),

            // ---- hud / run
            ["hud.go"] = ("GO!", "போ!"),
            ["hud.near"] = ("Close one!", "நூலிழையில் தப்பினாய்!"),
            ["hud.power.Jetpack"] = ("JETPACK!", "ஜெட்பேக்!"),
            ["hud.power.Shoes"] = ("SPRING SHOES!", "ஸ்பிரிங் ஷூ!"),
            ["hud.power.Magnet"] = ("COIN MAGNET!", "நாணய காந்தம்!"),
            ["hud.power.Shield"] = ("SHIELD!", "கவசம்!"),
            ["hud.bar.Jetpack"] = ("Jetpack", "ஜெட்பேக்"),
            ["hud.bar.Shoes"] = ("Spring shoes", "ஸ்பிரிங் ஷூ"),
            ["hud.bar.Magnet"] = ("Magnet", "காந்தம்"),
            ["hud.bar.Shield"] = ("Shield", "கவசம்"),
            ["hud.shield.saved"] = ("Shield saved you!", "கவசம் காப்பாற்றியது!"),
            ["hud.paused"] = ("Paused", "இடைநிறுத்தம்"),
            ["hud.resume"] = ("Tap to continue", "தொடர தட்டவும்"),
            ["hud.m"] = ("{0} m", "{0} மீ"),

            // ---- run over
            ["over.title"] = ("Run over", "ஓட்டம் முடிந்தது"),
            ["over.Low"] = ("Tripped on a barrier!", "தடையில் தடுக்கி விழுந்தாய்!"),
            ["over.Bar"] = ("Hit a sign board!", "பலகையில் மோதினாய்!"),
            ["over.Truck"] = ("Crashed into a truck!", "லாரியில் மோதினாய்!"),
            ["over.Train"] = ("Crashed into a tram!", "டிராமில் மோதினாய்!"),
            ["over.TimeUp"] = ("Time's up!", "நேரம் முடிந்தது!"),
            ["over.None"] = ("Run ended", "ஓட்டம் நின்றது"),
            ["over.score"] = ("Shawarmas", "ஷவர்மாக்கள்"),
            ["over.coins"] = ("Coins +{0}", "நாணயங்கள் +{0}"),
            ["over.capped"] = ("(daily coin limit reached)", "(தினசரி நாணய வரம்பு முடிந்தது)"),
            ["over.best"] = ("Best today: {0} · shawarma for ₹{1}", "இன்றைய சிறந்தது: {0} · ஷவர்மா ₹{1}"),
            ["hud.save"] = ("₹{0} off", "₹{0} தள்ளுபடி"),
            ["hud.free"] = ("FREE shawarma!", "இலவச ஷவர்மா!"),
            ["pass.pay"] = ("Pay ₹{0} for your shawarma", "உங்கள் ஷவர்மாவுக்கு ₹{0} செலுத்துங்கள்"),
            ["over.again"] = ("Play again · {0} left", "மீண்டும் விளையாடு · {0} மீதம்"),
            ["over.home"] = ("Home", "முகப்பு"),
            ["over.sending"] = ("Checking your run…", "உங்கள் ஓட்டத்தைச் சரிபார்க்கிறது…"),
            ["over.rejected"] = ("This run could not be verified, so it scored 0.", "இந்த ஓட்டத்தைச் சரிபார்க்க முடியவில்லை, மதிப்பெண் 0."),
            ["over.retry"] = ("Couldn't reach the server. Retrying…", "சர்வரை அணுக முடியவில்லை. மீண்டும் முயல்கிறது…"),

            // ---- result / vouchers
            ["result.title"] = ("Today's result", "இன்றைய முடிவு"),
            ["result.best"] = ("Your best run today", "3 ஓட்டங்களில் சிறந்தது"),
            ["result.none"] = ("Collect shawarmas to get money off: each one is ₹1. See you tomorrow!", "ஒவ்வொரு ஷவர்மாவும் ₹1 தள்ளுபடி. நாளை சந்திப்போம்!"),
            ["result.show"] = ("Show this screen at the counter", "இந்தத் திரையை கவுண்டரில் காட்டவும்"),
            ["pass.hint"] = ("Tell the counter your phone number. They will see this code.", "உங்கள் போன் எண்ணை கவுண்டரில் சொல்லுங்கள். அவர்களுக்கு இந்தக் குறியீடு தெரியும்."),
            ["voucher.expiresin"] = ("Expires in {0}", "{0} இல் காலாவதி"),
            ["voucher.expired"] = ("EXPIRED", "காலாவதி"),
            ["voucher.redeemed"] = ("USED", "பயன்படுத்தப்பட்டது"),
            ["voucher.score"] = ("Score {0} · {1}", "மதிப்பெண் {0} · {1}"),
            ["voucher.weekly"] = ("Weekly prize · #{0}", "வாராந்திர பரிசு · #{0}"),
            ["voucher.pick"] = ("Choose at the counter: {0}", "கவுண்டரில் தேர்வு செய்யவும்: {0}"),
            ["voucher.usedon"] = ("Used {0}", "{0} அன்று பயன்படுத்தப்பட்டது"),
            ["wallet.today"] = ("Today", "இன்று"),
            ["wallet.yesterday"] = ("Yesterday", "நேற்று"),
            ["wallet.title"] = ("Wallet", "பணப்பை"),
            ["wallet.active"] = ("Active", "செயலில்"),
            ["wallet.used"] = ("Used", "பயன்படுத்தியவை"),
            ["wallet.expired"] = ("Expired", "காலாவதியானவை"),
            ["wallet.empty"] = ("Nothing here yet. Play to win vouchers!", "இன்னும் எதுவும் இல்லை. விளையாடி வவுச்சர் வெல்லுங்கள்!"),
            ["wallet.tap"] = ("Tap a voucher to show it at the counter", "கவுண்டரில் காட்ட வவுச்சரைத் தட்டவும்"),

            // ---- rank
            ["rank.title"] = ("Leaderboard", "தரவரிசை"),
            ["rank.shawarma"] = ("Shawarma · today", "ஷவர்மா · இன்று"),
            ["rank.coins"] = ("Coins · this week", "நாணயங்கள் · இந்த வாரம்"),
            ["rank.you"] = ("You", "நீங்கள்"),
            ["rank.empty"] = ("No scores yet. Be the first!", "இன்னும் மதிப்பெண்கள் இல்லை. முதலாவதாக இருங்கள்!"),
            ["rank.players"] = ("{0} players", "{0} வீரர்கள்"),
            ["rank.player1"] = ("1 player", "1 வீரர்"),

            // ---- common
            ["common.loading"] = ("Loading…", "ஏற்றுகிறது…"),
            ["common.retry"] = ("Retry", "மீண்டும் முயல்க"),
            ["app.leave"] = ("Close Dot Board?", "டாட் போர்டை மூடவா?"),
            ["app.leave.yes"] = ("Close", "மூடு"),
            ["app.leave.no"] = ("Stay", "இரு"),
            ["update.ask"] = ("A new version of Dot Board ({0}) is ready.\nYour account, coins and vouchers stay.", "டாட் போர்டு புதிய பதிப்பு ({0}) தயார்.\nஉங்கள் கணக்கு, நாணயங்கள், வவுச்சர்கள் அப்படியே இருக்கும்."),
            ["update.yes"] = ("Update", "புதுப்பி"),
            ["update.later"] = ("Later", "பிறகு"),
            ["update.downloading"] = ("Downloading the update… {0}%", "புதுப்பிப்பு பதிவிறக்கம்… {0}%"),
            ["update.install"] = ("Tap Install on the next screen.\nIf asked, allow Dot Board to install apps, then come back.", "அடுத்த திரையில் Install அழுத்தவும்."),
            ["update.again"] = ("Install again", "மீண்டும் நிறுவு"),
            ["update.failed"] = ("The update could not be downloaded. Check your internet.", "புதுப்பிப்பை பதிவிறக்க முடியவில்லை."),
            ["common.ok"] = ("OK", "சரி"),
            ["common.cancel"] = ("Cancel", "ரத்து"),
            ["common.close"] = ("Close", "மூடு"),
            ["common.offline"] = ("No connection to the Dot Board server.", "டாட் போர்டு சர்வருடன் இணைப்பு இல்லை."),
            ["common.sound"] = ("Sound", "ஒலி"),
            ["common.vibrate"] = ("Vibration", "அதிர்வு"),
            ["common.lang"] = ("தமிழ்", "English"),

            // ---- server error codes (apps/api)
            ["err.ADMIN_LOGIN_FAILED"] = ("Staff ID and phone number do not match.", "பணியாளர் ID மற்றும் கைபேசி எண் பொருந்தவில்லை."),
            ["err.ADMIN_LOGIN_DISABLED"] = ("Staff sign-in is off on the server.", "சர்வரில் பணியாளர் உள்நுழைவு முடக்கப்பட்டுள்ளது."),
            ["err.GENERIC"] = ("Something went wrong. Please try again.", "ஏதோ தவறு நடந்தது. மீண்டும் முயலவும்."),
            ["err.NETWORK"] = ("No internet connection. Check Wi-Fi or mobile data.", "இணைய இணைப்பு இல்லை. Wi-Fi அல்லது மொபைல் டேட்டாவைச் சரிபார்க்கவும்."),
            ["err.VALIDATION"] = ("Please check your details.", "உங்கள் விவரங்களைச் சரிபார்க்கவும்."),
            ["err.DEVICE_HAS_ACCOUNT"] = ("This phone already has a Dot Board account.", "இந்த கைபேசியில் ஏற்கனவே டாட் போர்டு கணக்கு உள்ளது."),
            ["err.ACCOUNT_REMOVED"] = ("Your account was reset at the shop counter. Please sign in again.", "உங்கள் கணக்கு கடையில் மீட்டமைக்கப்பட்டது. மீண்டும் உள்நுழையவும்."),
            ["err.ACCOUNT_RESET"] = ("Your account was reset at the shop counter. Please sign in again.", "உங்கள் கணக்கு கடையில் மீட்டமைக்கப்பட்டது. மீண்டும் உள்நுழையவும்."),
            ["err.PHONE_SIGNED_IN"] = ("This number is already signed in. Only the shop admin can reset it.", "இந்த எண் ஏற்கனவே உள்நுழைந்துள்ளது."),
            ["err.DEVICE_MISMATCH"] = ("This number is already signed in on another phone. Only the shop admin can reset it.", "இந்த எண் வேறு கைபேசியுடன் இணைக்கப்பட்டுள்ளது. மாற்ற கவுண்டரில் கேளுங்கள்."),
            ["err.NO_LIVES"] = ("No lives left today. New lives at midnight!", "இன்று உயிர்கள் இல்லை. நள்ளிரவில் புதிய உயிர்கள்!"),
            ["err.DAY_LOCKED"] = ("Today's score is locked. Come back tomorrow!", "இன்றைய மதிப்பெண் உறுதிசெய்யப்பட்டது. நாளை வாருங்கள்!"),
            ["err.RUN_NOT_FOUND"] = ("That run was not found.", "அந்த ஓட்டம் கிடைக்கவில்லை."),
            ["err.RUN_ALREADY_ENDED"] = ("That run was already saved.", "அந்த ஓட்டம் ஏற்கனவே சேமிக்கப்பட்டது."),
            ["err.INTEGRITY_REQUIRED"] = ("Please install the app from the official Dot Board link.", "அதிகாரப்பூர்வ டாட் போர்டு இணைப்பிலிருந்து செயலியை நிறுவவும்."),
            ["err.INTEGRITY_NOT_CONFIGURED"] = ("The server is not ready yet. Please try later.", "சர்வர் இன்னும் தயாராகவில்லை. பின்னர் முயலவும்."),
            ["err.REFRESH_INVALID"] = ("Please sign in again.", "மீண்டும் உள்நுழையவும்."),
            ["err.REFRESH_REUSED"] = ("Please sign in again.", "மீண்டும் உள்நுழையவும்."),
            ["err.REFRESH_EXPIRED"] = ("Please sign in again.", "மீண்டும் உள்நுழையவும்."),
            ["err.NOT_SIGNED_IN"] = ("Please sign in.", "உள்நுழையவும்."),
            ["err.HTTP_429"] = ("Too many tries. Wait a minute and try again.", "பல முயற்சிகள். ஒரு நிமிடம் காத்திருந்து மீண்டும் முயலவும்."),
            ["err.HTTP_500"] = ("The server had a problem. Please try again.", "சர்வரில் சிக்கல். மீண்டும் முயலவும்."),
        };

        /// <summary>"3h 12m" / "12m 05s" countdown text.</summary>
        public static string Countdown(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            if (t.TotalHours >= 24) return $"{(int)t.TotalDays}d {t.Hours}h";
            if (t.TotalHours >= 1) return $"{(int)t.TotalHours}h {t.Minutes:00}m";
            return $"{t.Minutes}m {t.Seconds:00}s";
        }
    }
}
