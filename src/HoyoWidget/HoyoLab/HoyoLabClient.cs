using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace HoyoWidget.HoyoLab
{
    /// <summary>Thin client for HoYoLAB's unofficial web endpoints. One instance per logged-in account.</summary>
    public sealed class HoyoLabClient : IDisposable
    {
        private readonly HttpClient _http;
        private readonly string _cookie;

        /// <summary>The only cookies HoyoWidget needs (read notes, profile, daily check-in).</summary>
        public static readonly string[] NeededCookies = { "ltoken_v2", "ltuid_v2", "ltmid_v2" };

        /// <summary>
        /// Drops every cookie except <see cref="NeededCookies"/>, and any value with characters a
        /// cookie can't hold. Account-level tokens (cookie_token_v2, account_id_v2, ...) can do more
        /// than read stats, so they are never kept or sent.
        /// </summary>
        public static string Minimize(string cookie)
        {
            var parts = new List<string>();
            foreach (var name in NeededCookies)
            {
                var v = GetCookieValue(cookie, name);
                if (!string.IsNullOrEmpty(v) && IsSafeCookieValue(v!)) parts.Add(name + "=" + v);
            }
            return string.Join("; ", parts);
        }

        public static bool IsSafeCookieValue(string v)
        {
            if (v.Length == 0 || v.Length > 512) return false;
            foreach (var ch in v)
            {
                bool ok = (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9')
                          || ch == '_' || ch == '-' || ch == '.' || ch == '=' || ch == '+' || ch == '/' || ch == '%';
                if (!ok) return false;
            }
            return true;
        }

        public HoyoLabClient(string cookie)
        {
            _cookie = Minimize(cookie);
            _http = new HttpClient(new HttpClientHandler { UseCookies = false })
            {
                Timeout = TimeSpan.FromSeconds(20)
            };
        }

        public string? Ltuid => GetCookieValue(_cookie, "ltuid_v2") ?? GetCookieValue(_cookie, "ltuid");

        public void Dispose() => _http.Dispose();

        // ---------------- Accounts + profile ----------------

        public async Task<IReadOnlyList<GameAccount>> GetGameAccountsAsync(CancellationToken ct)
        {
            var ltuid = Ltuid ?? throw new HoyoLabException(HoyoLabErrorKind.NotLoggedIn, -100, "Missing ltuid_v2 cookie.");
            var data = await SendAsync(HttpMethod.Get, string.Format(CultureInfo.InvariantCulture, Endpoints.GameRecordCard, ltuid),
                useDs: true, signGame: null, jsonBody: null, ct).ConfigureAwait(true);

            var result = new List<GameAccount>();
            if (!data.TryGetProperty("list", out var list) || list.ValueKind != JsonValueKind.Array) return result;

            foreach (var item in list.EnumerateArray())
            {
                var game = GameInfo.FromGameId(Int(item, "game_id"));
                if (game == null) continue;
                // Keep the first character per game (v1 = one account, first linked role).
                if (result.Exists(a => a.Game == game.Value)) continue;

                var stats = new List<StatItem>();
                if (item.TryGetProperty("data", out var arr) && arr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var s in arr.EnumerateArray())
                    {
                        stats.Add(new StatItem(Str(s, "name"), Str(s, "value")));
                    }
                }

                result.Add(new GameAccount(game.Value, Str(item, "game_role_id"), Str(item, "region"),
                    Str(item, "nickname"), Int(item, "level"), stats, Str(item, "background_image")));
            }
            return result;
        }

        // ---------------- Real-time notes ----------------

        public async Task<GameNotes?> GetNotesAsync(GameAccount account, CancellationToken ct)
        {
            string template;
            switch (account.Game)
            {
                case GameKind.Genshin: template = Endpoints.GenshinNotes; break;
                case GameKind.StarRail: template = Endpoints.StarRailNotes; break;
                case GameKind.Zzz: template = Endpoints.ZzzNotes; break;
                default: return null;
            }

            var url = string.Format(CultureInfo.InvariantCulture, template, account.Region, account.Uid);
            var data = await SendAsync(HttpMethod.Get, url, useDs: true, signGame: null, jsonBody: null, ct).ConfigureAwait(true);
            var now = DateTimeOffset.Now;

            switch (account.Game)
            {
                case GameKind.Genshin: return ParseGenshin(data, now);
                case GameKind.StarRail: return ParseStarRail(data, now);
                default: return ParseZzz(data, now);
            }
        }

        internal static GameNotes ParseGenshin(JsonElement d, DateTimeOffset now)
        {
            var stamina = new StaminaInfo("Original Resin", Int(d, "current_resin"), Int(d, "max_resin"),
                now.AddSeconds(Int(d, "resin_recovery_time")), TimeSpan.FromMinutes(8));

            int done = Int(d, "finished_task_num"), total = Int(d, "total_task_num");
            int expCur = Int(d, "current_expedition_num"), expMax = Int(d, "max_expedition_num");
            int expFinished = 0;
            if (d.TryGetProperty("expeditions", out var exps) && exps.ValueKind == JsonValueKind.Array)
            {
                foreach (var e in exps.EnumerateArray())
                {
                    if (string.Equals(Str(e, "status"), "Finished", StringComparison.OrdinalIgnoreCase)) expFinished++;
                }
            }
            int coin = Int(d, "current_home_coin"), coinMax = Int(d, "max_home_coin");
            int bossLeft = Int(d, "remain_resin_discount_num"), bossMax = Int(d, "resin_discount_num_limit");

            var lines = new List<NoteLine>
            {
                new NoteLine("Commissions", done + "/" + total, total > 0 && done >= total, Glyphs.List, isDaily: true),
                new NoteLine("Expeditions", expCur == 0 ? "none sent" : expFinished + "/" + expCur + " back", expCur > 0 && expFinished == expCur, Glyphs.MapPin),
                // Realm Currency "done" = nothing to do; full = go collect it (not done).
                new NoteLine("Realm Currency", coin + "/" + coinMax, coinMax > 0 && coin < coinMax * 0.9, Glyphs.Home),
                new NoteLine("Weekly bosses", bossLeft + "/" + bossMax + " left", bossLeft == 0, Glyphs.Flag),
            };
            if (expMax > 0 && expCur < expMax)
            {
                lines[1] = new NoteLine("Expeditions", expFinished + "/" + expCur + " back (" + (expMax - expCur) + " free)", false, Glyphs.MapPin);
            }
            return new GameNotes(stamina, lines, now);
        }

        internal static GameNotes ParseStarRail(JsonElement d, DateTimeOffset now)
        {
            var stamina = new StaminaInfo("Trailblaze Power", Int(d, "current_stamina"), Int(d, "max_stamina"),
                now.AddSeconds(Int(d, "stamina_recover_time")), TimeSpan.FromMinutes(6));

            int train = Int(d, "current_train_score"), trainMax = Int(d, "max_train_score");
            int asg = Int(d, "accepted_epedition_num"), asgMax = Int(d, "total_expedition_num");
            int cocoonLeft = Int(d, "weekly_cocoon_cnt"), cocoonMax = Int(d, "weekly_cocoon_limit");

            var lines = new List<NoteLine>();
            // HoYoLAB sometimes reports 0/0 for Daily Training (e.g. right after reset); skip it then.
            if (trainMax > 0)
                lines.Add(new NoteLine("Daily Training", train + "/" + trainMax, train >= trainMax, Glyphs.List, isDaily: true));
            lines.AddRange(new[]
            {
                new NoteLine("Assignments", asg + "/" + asgMax + " running", asgMax > 0 && asg >= asgMax, Glyphs.Library),
                new NoteLine("Echo of War", cocoonLeft + "/" + cocoonMax + " left", cocoonLeft == 0, Glyphs.Flag),
            });
            return new GameNotes(stamina, lines, now);
        }

        internal static GameNotes ParseZzz(JsonElement d, DateTimeOffset now)
        {
            StaminaInfo? stamina = null;
            if (d.TryGetProperty("energy", out var energy))
            {
                int cur = 0, max = 0;
                if (energy.TryGetProperty("progress", out var p))
                {
                    cur = Int(p, "current");
                    max = Int(p, "max");
                }
                stamina = new StaminaInfo("Battery Charge", cur, max, now.AddSeconds(Int(energy, "restore")), TimeSpan.FromMinutes(6));
            }

            var lines = new List<NoteLine>();
            if (d.TryGetProperty("vitality", out var v))
            {
                int cur = Int(v, "current"), max = Int(v, "max");
                lines.Add(new NoteLine("Daily Engagement", cur + "/" + max, max > 0 && cur >= max, Glyphs.List, isDaily: true));
            }
            var card = Str(d, "card_sign");
            if (card.Length > 0)
            {
                bool signed = string.Equals(card, "CardSignDone", StringComparison.OrdinalIgnoreCase);
                lines.Add(new NoteLine("Scratch Card", signed ? "Done" : "Not done", signed, Glyphs.Tag));
            }
            return new GameNotes(stamina, lines, now);
        }

        // ---------------- Daily check-in ----------------

        public async Task<CheckInStatus> GetCheckInAsync(GameKind game, CancellationToken ct)
        {
            var ep = Endpoints.CheckIn(game);
            var data = await SendAsync(HttpMethod.Get, ep.InfoUrl, useDs: false, signGame: ep.SignGame, jsonBody: null, ct).ConfigureAwait(true);
            return new CheckInStatus(Bool(data, "is_sign"), Int(data, "total_sign_day"));
        }

        /// <summary>Claims today's reward. Returns true when signed (now or already).</summary>
        public async Task<bool> CheckInAsync(GameKind game, CancellationToken ct)
        {
            var ep = Endpoints.CheckIn(game);
            var body = "{\"act_id\":\"" + ep.ActId + "\"}";
            try
            {
                var data = await SendAsync(HttpMethod.Post, ep.SignUrl, useDs: false, signGame: ep.SignGame, jsonBody: body, ct).ConfigureAwait(true);

                // A captcha challenge comes back as success with a risk flag.
                if (data.ValueKind == JsonValueKind.Object)
                {
                    bool risky = Int(data, "risk_code") != 0 && Int(data, "risk_code") != 200;
                    if (data.TryGetProperty("gt_result", out var gt) && gt.ValueKind == JsonValueKind.Object && Bool(gt, "is_risk"))
                    {
                        risky = true;
                    }
                    if (risky)
                    {
                        throw new HoyoLabException(HoyoLabErrorKind.VerificationRequired, 0,
                            "HoYoLAB wants a captcha. Check in on the website today.");
                    }
                }
                return true;
            }
            catch (HoyoLabException ex) when (ex.RetCode == -5003)
            {
                return true; // already checked in
            }
        }

        // ---------------- Plumbing ----------------

        private async Task<JsonElement> SendAsync(HttpMethod method, string url, bool useDs, string? signGame,
            string? jsonBody, CancellationToken ct)
        {
            using var req = new HttpRequestMessage(method, url);
            req.Headers.TryAddWithoutValidation("Cookie", _cookie);
            req.Headers.TryAddWithoutValidation("User-Agent", Endpoints.UserAgent);
            req.Headers.TryAddWithoutValidation("Referer", Endpoints.Referer);
            req.Headers.TryAddWithoutValidation("Origin", Endpoints.Origin);
            req.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
            req.Headers.TryAddWithoutValidation("x-rpc-app_version", Endpoints.AppVersion);
            req.Headers.TryAddWithoutValidation("x-rpc-client_type", Endpoints.ClientType);
            req.Headers.TryAddWithoutValidation("x-rpc-language", Endpoints.Language);
            if (useDs) req.Headers.TryAddWithoutValidation("DS", CreateDs());
            if (signGame != null) req.Headers.TryAddWithoutValidation("x-rpc-signgame", signGame);
            if (jsonBody != null) req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            HttpResponseMessage resp;
            string text;
            try
            {
                resp = await _http.SendAsync(req, ct).ConfigureAwait(true);
                text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(true);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new HoyoLabException(HoyoLabErrorKind.Network, 0, "HoYoLAB did not answer in time.");
            }
            catch (HttpRequestException ex)
            {
                throw new HoyoLabException(HoyoLabErrorKind.Network, 0, "Can't reach HoYoLAB. Check your connection.", ex);
            }

            using (resp)
            {
                JsonDocument doc;
                try
                {
                    doc = JsonDocument.Parse(text);
                }
                catch (JsonException ex)
                {
                    throw new HoyoLabException(HoyoLabErrorKind.Other, (int)resp.StatusCode,
                        "HoYoLAB sent an unexpected reply (HTTP " + (int)resp.StatusCode + ").", ex);
                }

                using (doc)
                {
                    var root = doc.RootElement;
                    int retcode = Int(root, "retcode");
                    if (retcode != 0)
                    {
                        var msg = Str(root, "message");
                        throw new HoyoLabException(HoyoLabException.Classify(retcode), retcode,
                            string.IsNullOrEmpty(msg) ? "HoYoLAB error " + retcode : msg + " (" + retcode + ")");
                    }
                    return root.TryGetProperty("data", out var data) ? data.Clone() : default;
                }
            }
        }

        internal static string CreateDs()
        {
            long t = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            const string chars = "abcdefghijklmnopqrstuvwxyz0123456789";
            var r = new char[6];
            for (int i = 0; i < r.Length; i++) r[i] = chars[RandomNumberGenerator.GetInt32(chars.Length)];
            var rs = new string(r);
            var raw = "salt=" + Endpoints.DsSalt + "&t=" + t + "&r=" + rs;
            var hash = MD5.HashData(Encoding.UTF8.GetBytes(raw));
            return t + "," + rs + "," + Convert.ToHexString(hash).ToLowerInvariant();
        }

        public static string? GetCookieValue(string cookie, string name)
        {
            foreach (var part in cookie.Split(';'))
            {
                var kv = part.Trim();
                var eq = kv.IndexOf('=');
                if (eq > 0 && kv.Substring(0, eq) == name) return kv.Substring(eq + 1);
            }
            return null;
        }

        // Tolerant JSON readers: HoYoLAB mixes numbers and numeric strings.
        internal static int Int(JsonElement e, string name)
        {
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v)) return 0;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n)) return (int)Math.Clamp(n, int.MinValue, int.MaxValue);
            if (v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s))
                return (int)Math.Clamp(s, int.MinValue, int.MaxValue);
            return 0;
        }

        internal static string Str(JsonElement e, string name)
        {
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v)) return string.Empty;
            return v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : v.ToString();
        }

        internal static bool Bool(JsonElement e, string name)
        {
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v)) return false;
            return v.ValueKind == JsonValueKind.True ||
                   (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) && i != 0);
        }
    }
}
