// Where the API lives. Asset: Resources/GameSettings.asset (created by Dot Board > Build Game Scene).
// Phones try every address in order (last one that worked first) and keep the first that answers /health.
// Override at runtime: tap the DOT BOARD logo 5 times on the login screen and type the server address.
using System.Collections.Generic;
using UnityEngine;

namespace DotBoard.Game
{
    [CreateAssetMenu(menuName = "Dot Board/Game Settings")]
    public sealed class GameSettings : ScriptableObject
    {
        [Tooltip("API used in the Unity editor.")]
        public string editorApiUrl = "http://localhost:3000";
        [Tooltip("API used on phones. Your PC's Wi-Fi address while testing, the HTTPS domain when live (Part 4).")]
        public string deviceApiUrl = "http://192.168.1.10:3000";
        [Tooltip("More addresses to try on phones (e.g. the PC's USB-tethering or second Wi-Fi address).")]
        public string[] extraApiUrls = new string[0];
        [Tooltip("Show the hidden server field on the login screen (5 taps on the logo).")]
        public bool allowServerOverride = true;

        const string OverrideKey = "api_url";
        const string LastGoodKey = "api_last_good";
        string resolved;

        public static GameSettings Load()
        {
            var s = Resources.Load<GameSettings>("GameSettings");
            return s != null ? s : CreateInstance<GameSettings>();
        }

        public string ApiUrl
        {
            get
            {
                if (Net.WebPage.Origin is string web) return web;   // web build: the API serves the game
                var o = PlayerPrefs.GetString(OverrideKey, "");
                if (AllowOverride && o.StartsWith("http")) return o;
                if (Application.isEditor) return editorApiUrl;
                return resolved ?? PlayerPrefs.GetString(LastGoodKey, deviceApiUrl);
            }
        }

        public bool AllowOverride => allowServerOverride;

        /// <summary>Every address worth trying, best guess first.</summary>
        public List<string> Candidates()
        {
            var list = new List<string>();
            if (Net.WebPage.Origin is string web) { list.Add(web); return list; }
            void Add(string u) { if (!string.IsNullOrWhiteSpace(u) && u.StartsWith("http") && !list.Contains(u.TrimEnd('/'))) list.Add(u.TrimEnd('/')); }
            if (AllowOverride) Add(PlayerPrefs.GetString(OverrideKey, ""));
            if (Application.isEditor) Add(editorApiUrl);
            Add(PlayerPrefs.GetString(LastGoodKey, ""));
            Add(deviceApiUrl);
            if (extraApiUrls != null) foreach (var u in extraApiUrls) Add(u);
            return list;
        }

        /// <summary>Finds the first server that answers. Returns false (keeping the old address) when none do.</summary>
        public async Awaitable<bool> Resolve()
        {
            var all = Candidates();
            foreach (var url in all)
                if (await Net.ApiClient.Healthy(url)) return Keep(url);
            // a sleeping cloud server (Render free plan) takes up to ~50 s to wake: wait longer for https ones
            foreach (var url in all)
                if (url.StartsWith("https://") && await Net.ApiClient.Healthy(url, 70)) return Keep(url);
            return false;
        }

        bool Keep(string url)
        {
            resolved = url;
            PlayerPrefs.SetString(LastGoodKey, url);
            PlayerPrefs.Save();
            return true;
        }

        public void SetOverride(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) PlayerPrefs.DeleteKey(OverrideKey);
            else PlayerPrefs.SetString(OverrideKey, url.Trim().TrimEnd('/'));
            resolved = null;
            PlayerPrefs.Save();
        }
    }
}
