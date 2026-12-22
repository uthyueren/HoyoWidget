namespace HoyoWidget.HoyoLab
{
    /// <summary>
    /// Every unofficial HoYoLAB URL, act id and salt lives here so a HoYoLAB change
    /// only needs edits in one file. These are NOT a public API and can change without notice.
    /// </summary>
    public static class Endpoints
    {
        // Dynamic-secret salt used by HoYoLAB (overseas) web pages for Battle Chronicle calls.
        public const string DsSalt = "6s25p5ox5y14umn1p61aqyyvbvvl3lrt";

        public const string AppVersion = "1.5.0";
        public const string ClientType = "5";
        public const string Language = "en-us";
        public const string Referer = "https://act.hoyolab.com/";
        public const string Origin = "https://act.hoyolab.com";
        public const string UserAgent =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

        public const string LoginPage = "https://www.hoyolab.com/home";
        public const string CookieDomain = "https://www.hoyolab.com";

        // Profile card for every linked game (uid, region, level, stats).
        public const string GameRecordCard =
            "https://bbs-api-os.hoyolab.com/game_record/card/wapi/getGameRecordCard?uid={0}";

        // Real-time notes. {0} = server/region, {1} = role id.
        public const string GenshinNotes =
            "https://bbs-api-os.hoyolab.com/game_record/genshin/api/dailyNote?server={0}&role_id={1}";
        public const string StarRailNotes =
            "https://bbs-api-os.hoyolab.com/game_record/hkrpg/api/note?server={0}&role_id={1}";
        public const string Honkai3Notes =
            "https://bbs-api-os.hoyolab.com/game_record/honkai3rd/api/note?server={0}&role_id={1}";
        public const string ZzzNotes =
            "https://sg-act-nap-api.hoyolab.com/event/game_record_zzz/api/zzz/note?server={0}&role_id={1}";

        // Battle Chronicle bases for the endgame modes. Query: server + role_id (ZZZ Deadly Assault: region + uid).
        public const string GenshinRecord = "https://bbs-api-os.hoyolab.com/game_record/genshin/api/";
        public const string StarRailRecord = "https://bbs-api-os.hoyolab.com/game_record/hkrpg/api/";
        public const string ZzzRecord = "https://sg-act-nap-api.hoyolab.com/event/game_record_zzz/api/zzz/";

        // HoYoLAB pages a player opens to complete a verification (captcha) themselves.
        public const string BattleChroniclePage = "https://act.hoyolab.com/app/community-game-records-sea/index.html";

        public static string CheckInPage(GameKind game) => game switch
        {
            GameKind.Genshin => "https://act.hoyolab.com/ys/event/signin-sea-v3/index.html?act_id=e202102251931481",
            GameKind.StarRail => "https://act.hoyolab.com/bbs/event/signin/hkrpg/index.html?act_id=e202303301540311",
            GameKind.Zzz => "https://act.hoyolab.com/bbs/event/signin/zzz/e202406031448091.html?act_id=e202406031448091",
            _ => "https://act.hoyolab.com/bbs/event/signin-bh3/index.html?act_id=e202110291205111",
        };

        public static CheckInEndpoint CheckIn(GameKind game)
        {
            switch (game)
            {
                case GameKind.Genshin:
                    return new CheckInEndpoint("https://sg-hk4e-api.hoyolab.com/event/sol", "e202102251931481", "hk4e");
                case GameKind.StarRail:
                    return new CheckInEndpoint("https://sg-public-api.hoyolab.com/event/luna/os", "e202303301540311", "hkrpg");
                case GameKind.Zzz:
                    return new CheckInEndpoint("https://sg-act-nap-api.hoyolab.com/event/luna/zzz/os", "e202406031448091", "zzz");
                default:
                    return new CheckInEndpoint("https://sg-public-api.hoyolab.com/event/mani", "e202110291205111", null);
            }
        }
    }

    public sealed class CheckInEndpoint
    {
        public CheckInEndpoint(string baseUrl, string actId, string? signGame)
        {
            BaseUrl = baseUrl;
            ActId = actId;
            SignGame = signGame;
        }

        public string BaseUrl { get; }
        public string ActId { get; }
        public string? SignGame { get; }

        public string InfoUrl => BaseUrl + "/info?lang=" + Endpoints.Language + "&act_id=" + ActId;
        public string SignUrl => BaseUrl + "/sign?lang=" + Endpoints.Language;
    }
}
