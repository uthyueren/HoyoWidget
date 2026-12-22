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
                    Str(item, "nickname"), Int(item, "level"), stats, Str(item, "background_image"), Str(item, "logo")));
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
                case GameKind.Honkai3: template = Endpoints.Honkai3Notes; break;
                default: return null;
            }

            var url = string.Format(CultureInfo.InvariantCulture, template, account.Region, account.Uid);
            var data = await SendAsync(HttpMethod.Get, url, useDs: true, signGame: null, jsonBody: null, ct).ConfigureAwait(true);
            var now = DateTimeOffset.Now;

            switch (account.Game)
            {
                case GameKind.Genshin: return ParseGenshin(data, now);
                case GameKind.StarRail: return ParseStarRail(data, now);
                case GameKind.Honkai3: return ParseHonkai3(data, now);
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

            // Parametric Transformer (only once the player has it).
            if (d.TryGetProperty("transformer", out var tf) && Bool(tf, "obtained"))
            {
                bool ready = false;
                TimeSpan left = TimeSpan.Zero;
                if (tf.TryGetProperty("recovery_time", out var rt))
                {
                    ready = Bool(rt, "reached");
                    left = new TimeSpan(Int(rt, "Day"), Int(rt, "Hour"), Int(rt, "Minute"), Int(rt, "Second"));
                }
                lines.Add(ready
                    ? new NoteLine("Parametric Transformer", "Ready", false, Glyphs.Sync)
                    : new NoteLine("Transformer in " + ShortSpan(left), string.Empty, true, Glyphs.Sync)); // pills show the label only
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

            // Simulated Universe weekly points (rewards Stellar Jade every week).
            int su = Int(d, "current_rogue_score"), suMax = Int(d, "max_rogue_score");
            if (suMax > 0)
                lines.Add(new NoteLine("Simulated Universe", su.ToString("N0", CultureInfo.InvariantCulture) + "/" + suMax.ToString("N0", CultureInfo.InvariantCulture),
                    su >= suMax, Glyphs.Star));

            // Reserved Trailblaze Power: only worth a line when it's full (overflow is being wasted).
            // Divergent Universe weekly points (once unlocked).
            if (Bool(d, "rogue_tourn_weekly_unlocked"))
            {
                int du = Int(d, "rogue_tourn_weekly_cur"), duMax = Int(d, "rogue_tourn_weekly_max");
                if (duMax > 0)
                    lines.Add(new NoteLine("Divergent Universe", du.ToString("N0", CultureInfo.InvariantCulture) + "/" + duMax.ToString("N0", CultureInfo.InvariantCulture),
                        du >= duMax, Glyphs.Star));
            }

            if (Int(d, "current_reserve_stamina") > 0)
            {
                int reserve = Int(d, "current_reserve_stamina");
                bool full = Bool(d, "is_reserve_stamina_full");
                var amount = reserve.ToString("N0", CultureInfo.InvariantCulture);
                lines.Add(full
                    ? new NoteLine("Reserved Power full", amount, false, Glyphs.Battery)
                    : new NoteLine("Reserved Power " + amount, string.Empty, true, Glyphs.Battery));
            }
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

            // Random Play video store.
            if (d.TryGetProperty("vhs_sale", out var vhs))
            {
                var state = Str(vhs, "sale_state");
                if (state.Length > 0)
                {
                    if (state.EndsWith("Done", StringComparison.OrdinalIgnoreCase))
                        lines.Add(new NoteLine("Video Store", "Collect revenue", false, Glyphs.Video));
                    else if (state.EndsWith("Doing", StringComparison.OrdinalIgnoreCase))
                        lines.Add(new NoteLine("Video Store open", string.Empty, true, Glyphs.Video));
                    // "SaleStateNo" is also what locked accounts get, so it isn't shown.
                }
            }

            // Ridu Weekly points.
            if (d.TryGetProperty("weekly_task", out var wk) && wk.ValueKind == JsonValueKind.Object)
            {
                int cur = Int(wk, "cur_point"), max = Int(wk, "max_point");
                if (max > 0) lines.Add(new NoteLine("Ridu Weekly", cur + "/" + max, cur >= max, Glyphs.Star));
            }

            // Hollow Zero bounty commissions.
            if (d.TryGetProperty("bounty_commission", out var bc) && bc.ValueKind == JsonValueKind.Object)
            {
                int cur = Int(bc, "num"), max = Int(bc, "total");
                if (max > 0) lines.Add(new NoteLine("Bounty Commission", cur + "/" + max, cur >= max, Glyphs.Flag));
            }

            // Investigation points (Hollow Zero weekly).
            if (d.TryGetProperty("survey_points", out var sp) && sp.ValueKind == JsonValueKind.Object && !Bool(sp, "is_max_level"))
            {
                int cur = Int(sp, "num"), max = Int(sp, "total");
                if (max > 0) lines.Add(new NoteLine("Investigation Points", cur.ToString("N0", CultureInfo.InvariantCulture) + "/" + max.ToString("N0", CultureInfo.InvariantCulture),
                    cur >= max, Glyphs.MapPin));
            }
            return new GameNotes(stamina, lines, now);
        }

        // ---------------- Endgame modes ----------------

        /// <summary>
        /// Current-period results for each endgame mode. A mode that fails to load is skipped so the
        /// others still show; returns an empty list for games without endgame data here.
        /// </summary>
        public async Task<IReadOnlyList<EndgameInfo>> GetEndgameAsync(GameAccount account, CancellationToken ct)
        {
            var list = new List<EndgameInfo>();
            var offset = ServerTime.Offset(account.Region);
            string q = "server=" + Uri.EscapeDataString(account.Region) + "&role_id=" + Uri.EscapeDataString(account.Uid);

            async Task Try(string url, Func<JsonElement, EndgameInfo?> parse)
            {
                try
                {
                    var data = await SendAsync(HttpMethod.Get, url, useDs: true, signGame: null, jsonBody: null, ct).ConfigureAwait(true);
                    var info = parse(data);
                    if (info != null) list.Add(info);
                }
                catch (HoyoLabException ex) when (ex.Kind != HoyoLabErrorKind.NotLoggedIn)
                {
                    // That mode isn't available (locked, changed or rate limited): show the rest.
                }
                catch (InvalidOperationException)
                {
                    // Unexpected shape (e.g. no data): skip this mode.
                }
            }

            switch (account.Game)
            {
                case GameKind.Genshin:
                    await Try(Endpoints.GenshinRecord + "spiralAbyss?schedule_type=1&" + q, d => ParseSpiralAbyss(d, offset)).ConfigureAwait(true);
                    await Try(Endpoints.GenshinRecord + "role_combat?need_detail=false&" + q, d => ParseTheater(d, offset)).ConfigureAwait(true);
                    await Try(Endpoints.GenshinRecord + "hard_challenge?need_detail=false&" + q, d => ParseStygian(d, offset)).ConfigureAwait(true);
                    break;
                case GameKind.StarRail:
                    await Try(Endpoints.StarRailRecord + "challenge?schedule_type=1&need_all=false&" + q, d => ParseHsrChallenge(d, "Memory of Chaos", 36, offset)).ConfigureAwait(true);
                    await Try(Endpoints.StarRailRecord + "challenge_story?schedule_type=1&need_all=false&" + q, d => ParseHsrChallenge(d, "Pure Fiction", 12, offset)).ConfigureAwait(true);
                    await Try(Endpoints.StarRailRecord + "challenge_boss?schedule_type=1&need_all=false&" + q, d => ParseHsrChallenge(d, "Apocalyptic Shadow", 12, offset)).ConfigureAwait(true);
                    break;
                case GameKind.Zzz:
                    await Try(Endpoints.ZzzRecord + "hadal_info_v2?schedule_type=1&" + q, d => ParseShiyu(d, offset)).ConfigureAwait(true);
                    await Try(Endpoints.ZzzRecord + "hadal_mem_detail_v2?schedule_type=1&region=" + Uri.EscapeDataString(account.Region)
                              + "&uid=" + Uri.EscapeDataString(account.Uid), d => ParseDeadlyAssault(d, offset)).ConfigureAwait(true);
                    break;
                case GameKind.Honkai3:
                    // HI3's notes carry the endgame progress too, with each mode's end time.
                    await Try(string.Format(CultureInfo.InvariantCulture, Endpoints.Honkai3Notes, account.Region, account.Uid),
                        d => { list.AddRange(ParseHonkai3Endgame(d)); return null; }).ConfigureAwait(true);
                    break;
            }
            return list;
        }

        internal static GameNotes ParseHonkai3(JsonElement d, DateTimeOffset now)
        {
            // HI3 stamina comes back 1 every 6 minutes.
            var stamina = new StaminaInfo("Stamina", Int(d, "current_stamina"), Int(d, "max_stamina"),
                now.AddSeconds(Int(d, "stamina_recover_time")), TimeSpan.FromMinutes(6));
            var lines = new List<NoteLine>();
            int train = Int(d, "current_train_score"), trainMax = Int(d, "max_train_score");
            if (trainMax > 0)
                lines.Add(new NoteLine("Daily Training", train + "/" + trainMax, train >= trainMax, Glyphs.List, isDaily: true));
            return new GameNotes(stamina, lines, now);
        }

        internal static List<EndgameInfo> ParseHonkai3Endgame(JsonElement d)
        {
            var list = new List<EndgameInfo>();
            static DateTimeOffset? EndOf(JsonElement e)
            {
                var s = Str(e, "schedule_end");
                return long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var t) && t > 0
                    ? DateTimeOffset.FromUnixTimeSeconds(t) : (DateTimeOffset?)null;
            }

            // Abyss: Superstring Dimension when it's open, otherwise the lower-level Abyss (reward count).
            if (d.TryGetProperty("ultra_endless", out var ue) && Bool(ue, "is_open"))
            {
                int score = Int(ue, "challenge_score");
                list.Add(new EndgameInfo("Superstring Dimension", score > 0 ? "Score " + score.ToString("N0", CultureInfo.InvariantCulture) : "Not attempted",
                    EndOf(ue), false));
            }
            else if (d.TryGetProperty("greedy_endless", out var ge) && Bool(ge, "is_open"))
            {
                int cur = Int(ge, "cur_reward"), max = Int(ge, "max_reward");
                list.Add(new EndgameInfo("Abyss", cur + "/" + max + " rewards", EndOf(ge), max > 0 && cur >= max));
            }

            if (d.TryGetProperty("battle_field", out var bf) && Bool(bf, "is_open"))
            {
                int cur = Int(bf, "cur_reward"), max = Int(bf, "max_reward");
                int sss = Int(bf, "cur_sss_reward"), sssMax = Int(bf, "max_sss_reward");
                var text = cur + "/" + max + " rewards" + (sssMax > 0 ? " · SSS " + sss + "/" + sssMax : string.Empty);
                list.Add(new EndgameInfo("Memorial Arena", text, EndOf(bf), max > 0 && cur >= max));
            }

            if (d.TryGetProperty("god_war", out var gw) && Bool(gw, "is_open"))
            {
                int cur = Int(gw, "cur_reward"), max = Int(gw, "max_reward");
                list.Add(new EndgameInfo("Elysian Realm",
                    cur.ToString("N0", CultureInfo.InvariantCulture) + "/" + max.ToString("N0", CultureInfo.InvariantCulture) + " points",
                    EndOf(gw), max > 0 && cur >= max));
            }
            return list;
        }

        internal static EndgameInfo? ParseSpiralAbyss(JsonElement d, TimeSpan offset)
        {
            var ends = FindTime(d, offset, "end_time");
            if (d.TryGetProperty("is_unlock", out _) && !Bool(d, "is_unlock")) return new EndgameInfo("Spiral Abyss", "Locked", ends, false, unlocked: false);
            int stars = Int(d, "total_star");
            var floor = Str(d, "max_floor");
            bool tried = Int(d, "total_battle_times") > 0 || stars > 0;
            return new EndgameInfo("Spiral Abyss", tried ? stars + "/36★" + (floor.Length > 0 && floor != "0-0" ? " · " + floor : string.Empty) : "Not attempted",
                ends, stars >= 36);
        }

        internal static EndgameInfo? ParseTheater(JsonElement d, TimeSpan offset)
        {
            if (d.TryGetProperty("is_unlock", out _) && !Bool(d, "is_unlock")) return new EndgameInfo("Imaginarium Theater", "Locked", null, false, unlocked: false);
            var cur = CurrentSeason(d, "data", offset, out var opensAt);
            if (cur.ValueKind != JsonValueKind.Object)
                return opensAt.HasValue ? new EndgameInfo("Imaginarium Theater", "Opens " + opensAt.Value.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture), null, false) : null;
            var ends = FindTime(cur, offset, "end_time", "end_date_time");
            if (cur.TryGetProperty("has_data", out _) && !Bool(cur, "has_data"))
                return new EndgameInfo("Imaginarium Theater", "Not attempted", ends, false);
            var stat = cur.TryGetProperty("stat", out var st) ? st : default;
            int act = Int(stat, "max_round_id"), medals = Int(stat, "medal_num");
            return new EndgameInfo("Imaginarium Theater", "Act " + act + (medals > 0 ? " · " + medals + "★" : string.Empty), ends, false);
        }

        internal static EndgameInfo? ParseStygian(JsonElement d, TimeSpan offset)
        {
            if (d.TryGetProperty("is_unlock", out _) && !Bool(d, "is_unlock")) return new EndgameInfo("Stygian Onslaught", "Locked", null, false, unlocked: false);
            var cur = CurrentSeason(d, "data", offset, out var opensAt);
            if (cur.ValueKind != JsonValueKind.Object)
                return opensAt.HasValue ? new EndgameInfo("Stygian Onslaught", "Opens " + opensAt.Value.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture), null, false) : null;
            var ends = FindTime(cur, offset, "end_time", "end_date_time");
            var best = cur.TryGetProperty("single", out var single) ? FindFirst(single, "best") : FindFirst(cur, "best");
            int diff = Int(best, "difficulty"), secs = Int(best, "second");
            if (diff <= 0) return new EndgameInfo("Stygian Onslaught", "Not attempted", ends, false);
            return new EndgameInfo("Stygian Onslaught", "Difficulty " + diff + (secs > 0 ? " · " + secs + "s" : string.Empty), ends, false);
        }

        internal static EndgameInfo? ParseHsrChallenge(JsonElement d, string name, int maxStars, TimeSpan offset)
        {
            var ends = FindTime(FirstOfArray(d, "groups"), offset, "end_time") ?? FindTime(d, offset, "end_time");
            if (d.TryGetProperty("has_data", out _) && !Bool(d, "has_data")) return new EndgameInfo(name, "Not attempted", ends, false);
            int stars = Int(d, "star_num");
            return new EndgameInfo(name, stars + "/" + maxStars + "★", ends, stars >= maxStars);
        }

        internal static EndgameInfo? ParseShiyu(JsonElement d, TimeSpan offset)
        {
            var info = d.TryGetProperty("hadal_info_v2", out var v2) ? v2 : d;
            if (info.ValueKind != JsonValueKind.Object || Int(info, "zone_id") == 0)
                return new EndgameInfo("Shiyu Defense", "Locked", null, false, unlocked: false);
            var ends = FindTime(info, offset, "hadal_end_time", "end_time");
            var brief = FindFirst(info, "brief");
            var rating = Str(brief, "rating");
            int score = Int(brief, "score");
            if (rating.Length == 0 && score == 0) return new EndgameInfo("Shiyu Defense", "Not attempted", ends, false);
            return new EndgameInfo("Shiyu Defense", (rating.Length > 0 ? "Rank " + rating : string.Empty)
                + (score > 0 ? (rating.Length > 0 ? " · " : string.Empty) + score.ToString("N0", CultureInfo.InvariantCulture) : string.Empty),
                ends, string.Equals(rating, "S+", StringComparison.OrdinalIgnoreCase));
        }

        internal static EndgameInfo? ParseDeadlyAssault(JsonElement d, TimeSpan offset)
        {
            var ends = FindTime(d, offset, "end_time");
            if (d.TryGetProperty("has_data", out _) && !Bool(d, "has_data")) return new EndgameInfo("Deadly Assault", "Not attempted", ends, false);
            int stars = Int(d, "total_star"), score = Int(d, "total_score");
            return new EndgameInfo("Deadly Assault", stars + "/9★" + (score > 0 ? " · " + score.ToString("N0", CultureInfo.InvariantCulture) : string.Empty),
                ends, stars >= 9);
        }

        // ---- helpers for nested / differently-shaped HoYoLAB answers

        /// <summary>
        /// HoYoLAB lists seasons newest first, which can be one that hasn't started yet. Returns the
        /// season running now (or default), and when the next one opens if none is running.
        /// </summary>
        private static JsonElement CurrentSeason(JsonElement e, string name, TimeSpan offset, out DateTimeOffset? opensAt)
        {
            opensAt = null;
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var a) || a.ValueKind != JsonValueKind.Array) return default;
            var now = DateTimeOffset.Now;
            foreach (var x in a.EnumerateArray())
            {
                var start = FindTime(x, offset, "start_time", "start_date_time");
                var end = FindTime(x, offset, "end_time", "end_date_time");
                if (start.HasValue && start.Value > now)
                {
                    if (!opensAt.HasValue || start.Value < opensAt.Value) opensAt = start;
                    continue;
                }
                if (end.HasValue && end.Value <= now) continue;
                return x;
            }
            return default;
        }

        private static JsonElement FirstOfArray(JsonElement e, string name)
        {
            if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array)
                foreach (var x in a.EnumerateArray()) return x;
            return default;
        }

        /// <summary>Depth-first search for the first property with this name.</summary>
        internal static JsonElement FindFirst(JsonElement e, string name, int depth = 0)
        {
            if (depth > 6) return default;
            if (e.ValueKind == JsonValueKind.Object)
            {
                if (e.TryGetProperty(name, out var v)) return v;
                foreach (var p in e.EnumerateObject())
                {
                    var r = FindFirst(p.Value, name, depth + 1);
                    if (r.ValueKind != JsonValueKind.Undefined) return r;
                }
            }
            else if (e.ValueKind == JsonValueKind.Array)
            {
                foreach (var x in e.EnumerateArray())
                {
                    var r = FindFirst(x, name, depth + 1);
                    if (r.ValueKind != JsonValueKind.Undefined) return r;
                }
            }
            return default;
        }

        /// <summary>
        /// Reads a time HoYoLAB gives either as unix seconds (number or string) or as
        /// {year, month, day, hour, minute, second} in server time.
        /// </summary>
        internal static DateTimeOffset? FindTime(JsonElement e, TimeSpan serverOffset, params string[] names)
        {
            foreach (var n in names)
            {
                var v = FindFirst(e, n);
                if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var secs) && secs > 1_000_000_000)
                    return DateTimeOffset.FromUnixTimeSeconds(secs);
                if (v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s2) && s2 > 1_000_000_000)
                    return DateTimeOffset.FromUnixTimeSeconds(s2);
                if (v.ValueKind == JsonValueKind.Object && Int(v, "year") > 2000)
                {
                    try
                    {
                        return new DateTimeOffset(Int(v, "year"), Int(v, "month"), Int(v, "day"),
                            Int(v, "hour"), Int(v, "minute"), Int(v, "second"), serverOffset);
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                        // malformed date
                    }
                }
            }
            return null;
        }

        internal static string ShortSpan(TimeSpan t)
        {
            if (t.TotalDays >= 1) return (int)t.TotalDays + "d " + t.Hours + "h";
            if (t.TotalHours >= 1) return (int)t.TotalHours + "h " + t.Minutes + "m";
            return Math.Max(1, (int)Math.Ceiling(t.TotalMinutes)) + "m";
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
                    var result = root.TryGetProperty("data", out var data) ? data.Clone() : default;
#if DEBUG
                    DebugDump(url, root);
#endif
                    return result;
                }
            }
        }

#if DEBUG
        /// <summary>
        /// Development builds only: saves each HoYoLAB answer to %AppData%\HoyoWidget\debug so new
        /// fields can be checked against real data. Release builds never write these.
        /// </summary>
        private static void DebugDump(string url, JsonElement root)
        {
            try
            {
                var u = new Uri(url);
                var name = u.AbsolutePath.Trim('/').Replace('/', '_');
                if (name.Length > 80) name = name.Substring(name.Length - 80);
                var dir = System.IO.Path.Combine(HoyoWidget.Core.AppPaths.DataDir, "debug");
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, name + ".json"),
                    JsonSerializer.Serialize(root, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception)
            {
                // debugging aid only
            }
        }
#endif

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
