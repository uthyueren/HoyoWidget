using System;
using System.Collections.Generic;

namespace HoyoWidget.HoyoLab
{
    public enum GameKind
    {
        Genshin,
        StarRail,
        Zzz,
        Honkai3
    }

    public static class GameInfo
    {
        public static readonly GameKind[] All = { GameKind.Genshin, GameKind.StarRail, GameKind.Zzz, GameKind.Honkai3 };

        public static string DisplayName(GameKind game)
        {
            switch (game)
            {
                case GameKind.Genshin: return "Genshin Impact";
                case GameKind.StarRail: return "Honkai: Star Rail";
                case GameKind.Zzz: return "Zenless Zone Zero";
                default: return "Honkai Impact 3rd";
            }
        }

        /// <summary>game_id values used by getGameRecordCard.</summary>
        public static int GameId(GameKind game)
        {
            switch (game)
            {
                case GameKind.Honkai3: return 1;
                case GameKind.Genshin: return 2;
                case GameKind.StarRail: return 6;
                default: return 8;
            }
        }

        public static GameKind? FromGameId(int id)
        {
            foreach (var g in All)
            {
                if (GameId(g) == id) return g;
            }
            return null;
        }

        /// <summary>All four games have real-time notes (stamina) on HoYoLAB.</summary>
        public static bool HasNotes(GameKind game) => true;
    }

    public sealed class StatItem
    {
        public StatItem(string name, string value)
        {
            Name = name;
            Value = value;
        }

        public string Name { get; }
        public string Value { get; }
    }

    public sealed class GameAccount
    {
        public GameAccount(GameKind game, string uid, string region, string nickname, int level,
            IReadOnlyList<StatItem> stats, string backgroundImage, string logo = "")
        {
            Game = game;
            Uid = uid;
            Region = region;
            Nickname = nickname;
            Level = level;
            Stats = stats;
            BackgroundImage = backgroundImage;
            Logo = logo;
        }

        public GameKind Game { get; }
        public string Uid { get; }
        public string Region { get; }
        public string Nickname { get; }
        public int Level { get; }
        public IReadOnlyList<StatItem> Stats { get; }

        /// <summary>URL of the user's own Battle Chronicle card art (served by HoYoLAB). May be empty.</summary>
        public string BackgroundImage { get; }

        /// <summary>URL of the game's icon, as HoYoLAB shows it on the account card. May be empty.</summary>
        public string Logo { get; }
    }

    /// <summary>Daily reset times. HoYoverse servers reset at 04:00 server time (fixed offsets, no DST).</summary>
    public static class ServerTime
    {
        public static TimeSpan Offset(string region)
        {
            var r = (region ?? string.Empty).ToLowerInvariant();
            if (r.Contains("usa") || r.Contains("_us")) return TimeSpan.FromHours(-5);
            if (r.Contains("eur") || r.Contains("_eu")) return TimeSpan.FromHours(1);
            return TimeSpan.FromHours(8); // Asia, TW/HK/MO, and unknown
        }

        public static DateTimeOffset NextReset(DateTimeOffset now, string region)
        {
            var offset = Offset(region);
            var local = now.ToOffset(offset);
            var reset = new DateTimeOffset(local.Year, local.Month, local.Day, 4, 0, 0, offset);
            if (reset <= local) reset = reset.AddDays(1);
            return reset;
        }
    }

    /// <summary>Stamina-like resource that regenerates over time (Resin, Trailblaze Power, Battery).</summary>
    public sealed class StaminaInfo
    {
        public StaminaInfo(string name, int current, int max, DateTimeOffset fullAt, TimeSpan period)
        {
            Name = name;
            Current = current;
            Max = max;
            FullAt = fullAt;
            Period = period;
        }

        public string Name { get; }
        public int Current { get; }
        public int Max { get; }
        public DateTimeOffset FullAt { get; }
        public TimeSpan Period { get; }

        /// <summary>Estimates the value now, counting regen locally since the last fetch.</summary>
        public int Estimate(DateTimeOffset now)
        {
            if (Current >= Max) return Current; // already full or overflowed (e.g. reserve)
            if (now >= FullAt) return Max;
            var remaining = FullAt - now;
            var missing = (int)Math.Ceiling(remaining.TotalSeconds / Period.TotalSeconds);
            return Math.Max(Current, Math.Min(Max, Max - missing));
        }
    }

    public sealed class NoteLine
    {
        public NoteLine(string label, string value, bool done, string icon, bool isDaily = false)
        {
            Label = label;
            Value = value;
            Done = done;
            Icon = icon;
            IsDaily = isDaily;
        }

        public string Label { get; }
        public string Value { get; }
        public bool Done { get; }

        /// <summary>Segoe Fluent Icons glyph.</summary>
        public string Icon { get; }

        /// <summary>True for the main daily task (used by "dailies not done" reminders).</summary>
        public bool IsDaily { get; }
    }

    /// <summary>Segoe Fluent Icons / MDL2 glyphs used on the cards.</summary>
    public static class Glyphs
    {
        public const string List = "";
        public const string MapPin = "";
        public const string Home = "";
        public const string Flag = "";
        public const string Library = "";
        public const string Tag = "";
        public const string Check = "";
        public const string Clock = "";
        public const string Calendar = "";
        public const string Trophy = "\uE7C1";
        public const string Sync = "\uE895";
        public const string Battery = "\uE83F";
        public const string Video = "\uE714";
        public const string Star = "\uE734";
    }

    public sealed class GameNotes
    {
        public GameNotes(StaminaInfo? stamina, IReadOnlyList<NoteLine> lines, DateTimeOffset fetchedAt)
        {
            Stamina = stamina;
            Lines = lines;
            FetchedAt = fetchedAt;
        }

        public StaminaInfo? Stamina { get; }
        public IReadOnlyList<NoteLine> Lines { get; }
        public DateTimeOffset FetchedAt { get; }
    }

    /// <summary>One endgame mode (Spiral Abyss, Memory of Chaos, Shiyu Defense, ...) for the current period.</summary>
    public sealed class EndgameInfo
    {
        public EndgameInfo(string name, string progress, DateTimeOffset? endsAt, bool complete, bool unlocked = true)
        {
            Name = name;
            Progress = progress;
            EndsAt = endsAt;
            Complete = complete;
            Unlocked = unlocked;
        }

        public string Name { get; }

        /// <summary>Short result for this period, e.g. "36★ · 12-3" or "Not attempted".</summary>
        public string Progress { get; }

        /// <summary>When this period ends and the mode resets (null if HoYoLAB didn't say).</summary>
        public DateTimeOffset? EndsAt { get; }

        /// <summary>All rewards for this period earned (full stars / top rating).</summary>
        public bool Complete { get; }

        public bool Unlocked { get; }
    }

    public sealed class CheckInStatus
    {
        public CheckInStatus(bool isSigned, int totalDays)
        {
            IsSigned = isSigned;
            TotalDays = totalDays;
        }

        public bool IsSigned { get; }
        public int TotalDays { get; }
    }

    public enum HoyoLabErrorKind
    {
        NotLoggedIn,
        VerificationRequired,
        PrivateData,
        Network,
        Other
    }

    public sealed class HoyoLabException : Exception
    {
        public HoyoLabException(HoyoLabErrorKind kind, int retCode, string message, Exception? inner = null)
            : base(message, inner)
        {
            Kind = kind;
            RetCode = retCode;
        }

        public HoyoLabErrorKind Kind { get; }
        public int RetCode { get; }

        public static HoyoLabErrorKind Classify(int retCode)
        {
            switch (retCode)
            {
                case -100:
                case 10001:
                case 10103:
                    return HoyoLabErrorKind.NotLoggedIn;
                case 1034:
                case 5003:
                case 10035:
                case 10041:
                    return HoyoLabErrorKind.VerificationRequired;
                case 10102:
                    return HoyoLabErrorKind.PrivateData;
                default:
                    return HoyoLabErrorKind.Other;
            }
        }
    }
}
