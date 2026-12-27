// JSON shapes of the Dot Board API (apps/api). Field names match the server exactly.
using System;
using System.Collections.Generic;
using DotBoard.Sim;

namespace DotBoard.Game.Net
{
    [Serializable] public class UserDto { public string id; public string name; public string role; public string phone; }

    [Serializable] public class AuthDto { public string accessToken; public string refreshToken; public UserDto user; }

    [Serializable]
    public class VoucherDto
    {
        public string id;
        public string code;          // 4 characters, also shown in the admin panel
        public bool free;
        public int? pay;             // ₹ left to pay for a shawarma (score vouchers)
        public string kind;          // "score" | "weekly"
        public string reward;        // "₹10 off", "1 free shawarma", "Any 1 item"
        public int? score;
        public int? rank;
        public string day;
        public string week;
        public DateTime issuedAt;
        public DateTime expiresAt;
        public DateTime? redeemedAt;
        public string redeemedItem;
        public string status;        // "active" | "redeemed" | "expired"
        public List<string> items;   // weekly prize choices
    }

    [Serializable]
    public class TodayDto
    {
        public UserDto user;
        public string day;
        public int livesLeft;
        public DateTime nextLivesAt;
        public bool practice;        // admin: unlimited practice runs
        public int bestToday;
        public bool locked;
        public int? shawarmaRank;
        public int coinsThisWeek;
        public int? coinRank;
        public DateTime weekEndsAt;
        public List<VoucherDto> activeVouchers = new List<VoucherDto>();
    }

    [Serializable]
    public class StartRunDto
    {
        public string runId;
        public int seed;
        public GameConfig config;
        public DateTime startedAt;
        public int livesLeft;
        public bool practice;        // admin: no life used, no rewards
    }

    [Serializable]
    public class EndRunDto
    {
        public string status;        // "valid" | "rejected"
        public int score;
        public int coins;            // coins actually added (after the 400/day cap)
        public List<string> reasons;
        public int bestToday;
        public int livesLeft;
        public VoucherDto voucher;   // today's score voucher (made after the first scoring run)
        public bool practice;        // admin practice run
    }

    [Serializable] public class LockDto { public int bestToday; public VoucherDto voucher; }

    [Serializable] public class BoardRowDto { public int rank; public string userId; public string name; public int score; }

    [Serializable]
    public class BoardDto
    {
        public string day;
        public string week;
        public int total;
        public List<BoardRowDto> rows = new List<BoardRowDto>();
    }

    [Serializable]
    public class ErrorDto
    {
        public string code;
        public string message;
        public DateTime? nextLivesAt;
    }

    /// <summary>A run report waiting to be sent (saved so a killed app still reports its run).</summary>
    [Serializable]
    public class PendingRun
    {
        public string runId;
        public RunReport report;
        public bool final;
    }
}
