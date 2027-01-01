// HTTP client for the Dot Board API (UnityWebRequest + Newtonsoft JSON).
// - Access token (15 min) is kept in memory and refreshed automatically on 401.
// - Refresh token (365 days, rotates on every use) lives in TokenStore.
// - "Never log out": if the refresh token is lost or rejected, the client signs in again
//   silently with the saved phone + name + this device's id (no OTP by design).
using System;
using System.Text;
using DotBoard.Sim;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using UnityEngine;
using UnityEngine.Networking;

namespace DotBoard.Game.Net
{
    public sealed class ApiException : Exception
    {
        public readonly string Code;
        public readonly long Status;
        public readonly ErrorDto Body;
        public ApiException(string code, long status, ErrorDto body, string message) : base(message) { Code = code; Status = status; Body = body; }
        public bool IsNetwork => Code == "NETWORK";
    }

    public sealed class ApiClient
    {
        public string BaseUrl { get; set; }
        public UserDto User { get; private set; }
        public bool HasSession => !string.IsNullOrEmpty(TokenStore.Refresh) || !string.IsNullOrEmpty(TokenStore.Phone);
        public static string DeviceId => WebPage.IsWeb ? WebPage.DeviceId : SystemInfo.deviceUniqueIdentifier;

        /// <summary>Raised when the account can no longer sign in silently (e.g. DEVICE_MISMATCH).</summary>
        public event Action<ApiException> SignedOut;

        string access;
        bool refreshing;

        static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            NullValueHandling = NullValueHandling.Ignore,
            DateTimeZoneHandling = DateTimeZoneHandling.Utc,
            ContractResolver = new DefaultContractResolver(),
        };

        public ApiClient(string baseUrl) { BaseUrl = baseUrl.TrimEnd('/'); }

        // ------------------------------------------------------------- endpoints

        /// <summary>staffToken: the admin-panel token, needed for a staff number (the server refuses it otherwise).</summary>
        public async Awaitable<AuthDto> Register(string phone, string name, string staffToken = null)
        {
            object body = staffToken == null ? new { phone, name, deviceId = DeviceId } : (object)new { phone, name, deviceId = DeviceId, staffToken };
            var auth = await Send<AuthDto>("POST", "/v1/auth/register", body, authorise: false);
            // this phone may already have an account: the server signs in to that one (its own number + name)
            TokenStore.Phone = string.IsNullOrEmpty(auth?.user?.phone) ? phone : auth.user.phone;
            TokenStore.Name = string.IsNullOrEmpty(auth?.user?.name) ? name : auth.user.name;
            Accept(auth);
            return auth;
        }

        /// <summary>Staff sign-in (phone + Staff ID). Returns a 12 h admin-panel token; the game session is untouched.</summary>
        public async Awaitable<string> AdminLogin(string phone, string staffId)
        {
            var r = await Send<AuthDto>("POST", "/v1/auth/admin-login", new { phone, password = staffId }, authorise: false);
            return r?.accessToken;
        }

        /// <summary>Who a panel token belongs to (GET /v1/admin/me with that token). Null if it is not valid.</summary>
        public async Awaitable<UserDto> PanelUser(string panelToken)
        {
            using var req = UnityWebRequest.Get(BaseUrl + "/v1/admin/me");
            req.SetRequestHeader("Authorization", "Bearer " + panelToken);
            req.timeout = 15;
            await req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.ConnectionError) throw new ApiException("NETWORK", 0, null, req.error);
            return req.responseCode == 200 ? JsonConvert.DeserializeObject<UserDto>(req.downloadHandler.text, Json) : null;
        }

        /// <summary>True when GET {url}/health answers within the timeout.</summary>
        public static async Awaitable<bool> Healthy(string url, int timeoutSeconds = 3)
        {
            using var req = UnityWebRequest.Get(url.TrimEnd('/') + "/health");
            req.timeout = timeoutSeconds;
            await req.SendWebRequest();
            return req.result == UnityWebRequest.Result.Success;
        }

        public Awaitable<TodayDto> Today() => Send<TodayDto>("GET", "/v1/me/today");
        /// <summary>What this app can play: the server sends trams + power-ups only to apps that say so
        /// (older apps get the same track without them, so their runs still validate).</summary>
        public const string GameFeatures = "powerups,moving"; // trams + power-ups (1.0.15), moving vehicles (1.0.16)

        public Awaitable<StartRunDto> StartRun() => Send<StartRunDto>("POST", "/v1/runs/start", new { });
        public Awaitable<EndRunDto> EndRun(string runId, RunReport report) => Send<EndRunDto>("POST", $"/v1/runs/{runId}/end", report);
        public Awaitable<LockDto> LockDay() => Send<LockDto>("POST", "/v1/day/lock", new { });
        public Awaitable<BoardDto> ShawarmaBoard() => Send<BoardDto>("GET", "/v1/leaderboard/shawarma");
        public Awaitable<BoardDto> CoinBoard() => Send<BoardDto>("GET", "/v1/leaderboard/coins");
        public Awaitable<System.Collections.Generic.List<VoucherDto>> Vouchers() => Send<System.Collections.Generic.List<VoucherDto>>("GET", "/v1/vouchers");

        // ------------------------------------------------------------- session

        void Accept(AuthDto auth)
        {
            access = auth.accessToken;
            User = auth.user;
            TokenStore.Refresh = auth.refreshToken; // rotated: save before anything else uses it
        }

        /// <summary>Get a fresh access token: refresh token first, then silent re-sign-in.</summary>
        public async Awaitable<bool> Resume()
        {
            while (refreshing) await Awaitable.NextFrameAsync();
            refreshing = true;
            try
            {
                var rt = TokenStore.Refresh;
                if (!string.IsNullOrEmpty(rt))
                {
                    try { Accept(await Send<AuthDto>("POST", "/v1/auth/refresh", new { refreshToken = rt }, authorise: false)); return true; }
                    catch (ApiException e) when (!e.IsNetwork && e.Code != "REFRESH_EXPIRED")
                    {
                        // the counter reset or removed this account: back to an empty sign-in page,
                        // never a quiet sign-in again with the saved number (that would undo the reset)
                        ForgetAccount();
                        SignedOut?.Invoke(new ApiException("ACCOUNT_RESET", 401, null, "Account reset"));
                        return false;
                    }
                    catch (ApiException e) when (!e.IsNetwork) { TokenStore.ClearSession(); }
                }
                if (!string.IsNullOrEmpty(TokenStore.Phone) && !string.IsNullOrEmpty(TokenStore.Name))
                {
                    try { await Register(TokenStore.Phone, TokenStore.Name); return true; }
                    catch (ApiException e) when (!e.IsNetwork) { SignedOut?.Invoke(e); }
                }
                return false;
            }
            finally { refreshing = false; }
        }

        public void ForgetAccount()
        {
            access = null; User = null;
            TokenStore.ClearSession();
            TokenStore.Phone = null;
            TokenStore.Name = null;
        }

        // ------------------------------------------------------------- transport

        public async Awaitable<T> Send<T>(string method, string path, object body = null, bool authorise = true, bool retried = false)
        {
            if (authorise && string.IsNullOrEmpty(access) && !retried)
            {
                if (!await Resume()) throw new ApiException("NOT_SIGNED_IN", 401, null, "Not signed in");
            }

            using var req = new UnityWebRequest(BaseUrl + path, method);
            req.downloadHandler = new DownloadHandlerBuffer();
            if (body != null)
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(body, Json)));
                req.SetRequestHeader("Content-Type", "application/json");
            }
            if (authorise && !string.IsNullOrEmpty(access)) req.SetRequestHeader("Authorization", "Bearer " + access);
            var integrity = Integrity.Token;
            if (!string.IsNullOrEmpty(integrity)) req.SetRequestHeader("x-integrity-token", integrity);
            req.SetRequestHeader("x-game-features", GameFeatures);
            req.timeout = 15;

            await req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.ConnectionError || req.result == UnityWebRequest.Result.DataProcessingError)
                throw new ApiException("NETWORK", 0, null, req.error);

            string text = req.downloadHandler.text;
            if (req.responseCode >= 200 && req.responseCode < 300)
                return string.IsNullOrEmpty(text) ? default : JsonConvert.DeserializeObject<T>(text, Json);

            ErrorDto err = null;
            try { err = JsonConvert.DeserializeObject<ErrorDto>(text, Json); } catch { /* not JSON */ }
            string code = err?.code ?? ("HTTP_" + req.responseCode);

            if (req.responseCode == 401 && authorise && !retried)
            {
                access = null;
                if (await Resume()) return await Send<T>(method, path, body, authorise, retried: true);
            }
            throw new ApiException(code, req.responseCode, err, err?.message ?? code);
        }
    }

    /// <summary>Play Integrity token for the x-integrity-token header. Part 4 fills this in;
    /// the server's INTEGRITY_MODE=dev accepts requests without it.</summary>
    public static class Integrity
    {
        public static string Token;
    }
}
