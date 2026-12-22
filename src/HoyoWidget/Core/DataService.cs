using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HoyoWidget.HoyoLab;

namespace HoyoWidget.Core
{
    /// <summary>Where HoYoLAB wants the player to complete a verification (captcha).</summary>
    public enum VerifyTarget { None, CheckIn, BattleChronicle }

    public sealed class GameState
    {
        public GameState(GameKind game) => Game = game;

        public GameKind Game { get; }
        public GameAccount? Account { get; set; }
        public GameNotes? Notes { get; set; }

        /// <summary>Endgame modes for the current period (fetched at most every few hours).</summary>
        public IReadOnlyList<EndgameInfo>? Endgame { get; set; }
        public DateTimeOffset? EndgameFetchedAt { get; set; }
        public CheckInStatus? CheckIn { get; set; }
        public string? Error { get; set; }
        public HoyoLabErrorKind? ErrorKind { get; set; }
        public DateTimeOffset? LastSuccess { get; set; }
        public bool Busy { get; set; }

        /// <summary>HoYoLAB asked for a captcha; the player completes it on the HoYoLAB page itself.</summary>
        public VerifyTarget Verify { get; set; }
    }

    /// <summary>
    /// Owns the HoYoLAB client, polls gently, and raises <see cref="Changed"/> on the thread that
    /// called <see cref="Start"/> (the UI thread), so views can bind directly.
    /// </summary>
    public sealed class DataService : IDisposable
    {
        private readonly AppSettings _settings;
        private readonly Dictionary<GameKind, GameState> _states = new Dictionary<GameKind, GameState>();
        private HoyoLabClient? _client;
        private CancellationTokenSource? _loopCts;
        private bool _refreshing;

        public DataService(AppSettings settings)
        {
            _settings = settings;
            foreach (var g in GameInfo.All) _states[g] = new GameState(g);
        }

        /// <summary>Raised after any state change. Argument null = all games / global state.</summary>
        public event Action<GameKind?>? Changed;

        public bool IsLoggedIn => _client != null;
        public bool SessionExpired { get; private set; }
        public bool AccountsKnown { get; private set; }
        public string? Ltuid => _client?.Ltuid;

        public GameState State(GameKind game) => _states[game];

        public void SetCookie(string? cookie)
        {
            _client?.Dispose();
            _client = string.IsNullOrWhiteSpace(cookie) ? null : new HoyoLabClient(cookie!);
            SessionExpired = false;
            AccountsKnown = false;
            foreach (var s in _states.Values)
            {
                s.Account = null;
                s.Notes = null;
                s.Endgame = null;
                s.EndgameFetchedAt = null;
                s.CheckIn = null;
                s.Error = null;
                s.ErrorKind = null;
                s.LastSuccess = null;
            }
            Changed?.Invoke(null);
        }

        /// <summary>Starts (or restarts) the polling loop with the current refresh interval.</summary>
        public void Start()
        {
            _loopCts?.Cancel();
            _loopCts = new CancellationTokenSource();
            _ = LoopAsync(_loopCts.Token);
        }

        private async Task LoopAsync(CancellationToken ct)
        {
            try
            {
                await RefreshAllAsync(ct).ConfigureAwait(true);
                using var timer = new PeriodicTimer(TimeSpan.FromMinutes(_settings.ClampedRefreshMinutes));
                while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(true))
                {
                    await RefreshAllAsync(ct).ConfigureAwait(true);
                }
            }
            catch (OperationCanceledException)
            {
                // restarted or exiting
            }
        }

        public async Task RefreshAllAsync(CancellationToken ct = default)
        {
            var client = _client;
            if (client == null || _refreshing) return;
            _refreshing = true;
            foreach (var s in _states.Values) s.Busy = true;
            Changed?.Invoke(null);

            try
            {
                IReadOnlyList<GameAccount> accounts;
                try
                {
                    accounts = await client.GetGameAccountsAsync(ct).ConfigureAwait(true);
                }
                catch (HoyoLabException ex)
                {
                    ApplyGlobalError(ex);
                    return;
                }

                SessionExpired = false;
                AccountsKnown = true;
                foreach (var s in _states.Values) s.Account = null;
                foreach (var a in accounts) _states[a.Game].Account = a;

                foreach (var game in GameInfo.All)
                {
                    ct.ThrowIfCancellationRequested();
                    await RefreshGameCoreAsync(client, _states[game], manual: false, ct).ConfigureAwait(true);
                }

                if (_settings.AutoCheckIn) await AutoCheckInAsync(client, ct).ConfigureAwait(true);
            }
            finally
            {
                foreach (var s in _states.Values) s.Busy = false;
                _refreshing = false;
                Changed?.Invoke(null);
            }
        }

        public async Task RefreshGameAsync(GameKind game, CancellationToken ct = default)
        {
            var client = _client;
            if (client == null || _refreshing) return;
            if (!AccountsKnown)
            {
                await RefreshAllAsync(ct).ConfigureAwait(true);
                return;
            }

            var state = _states[game];
            state.Busy = true;
            Changed?.Invoke(game);
            try
            {
                await RefreshGameCoreAsync(client, state, manual: true, ct).ConfigureAwait(true);
            }
            finally
            {
                state.Busy = false;
                Changed?.Invoke(game);
            }
        }

        /// <summary>Endgame results change slowly: refresh them every 3 hours, or after 10 minutes on a manual refresh.</summary>
        private static readonly TimeSpan EndgameInterval = TimeSpan.FromHours(3);
        private static readonly TimeSpan EndgameManualInterval = TimeSpan.FromMinutes(10);

        private async Task RefreshGameCoreAsync(HoyoLabClient client, GameState state, bool manual, CancellationToken ct)
        {
            if (state.Account == null) return;
            try
            {
                if (GameInfo.HasNotes(state.Game))
                {
                    state.Notes = await client.GetNotesAsync(state.Account, ct).ConfigureAwait(true);
                }
                state.CheckIn = await client.GetCheckInAsync(state.Game, ct).ConfigureAwait(true);

                var age = DateTimeOffset.Now - (state.EndgameFetchedAt ?? DateTimeOffset.MinValue);
                if (GameInfo.HasNotes(state.Game) && (state.Endgame == null || age > (manual ? EndgameManualInterval : EndgameInterval)))
                {
                    state.Endgame = await client.GetEndgameAsync(state.Account, ct).ConfigureAwait(true);
                    state.EndgameFetchedAt = DateTimeOffset.Now;
                }
                state.Error = null;
                state.ErrorKind = null;
                state.LastSuccess = DateTimeOffset.Now;
                // Notes loaded again, so any records check is done; a check-in one lasts until checked in.
                if (state.Verify == VerifyTarget.BattleChronicle || state.CheckIn?.IsSigned == true) state.Verify = VerifyTarget.None;
            }
            catch (HoyoLabException ex)
            {
                state.Error = FriendlyMessage(ex);
                state.ErrorKind = ex.Kind;
                if (ex.Kind == HoyoLabErrorKind.NotLoggedIn) SessionExpired = true;
                if (ex.Kind == HoyoLabErrorKind.VerificationRequired) state.Verify = VerifyTarget.BattleChronicle;
            }
        }

        /// <summary>Manual check-in from a card button. Returns an error message or null.</summary>
        public async Task<string?> CheckInAsync(GameKind game, CancellationToken ct = default)
        {
            var client = _client;
            var state = _states[game];
            if (client == null || state.Account == null) return "Not logged in.";

            state.Busy = true;
            Changed?.Invoke(game);
            try
            {
                await client.CheckInAsync(game, ct).ConfigureAwait(true);
                state.CheckIn = await client.GetCheckInAsync(game, ct).ConfigureAwait(true);
                _settings.LastCheckInDay[game] = AppSettings.HoyoLabToday(DateTimeOffset.Now);
                SettingsStore.Save(_settings);
                return null;
            }
            catch (HoyoLabException ex)
            {
                if (ex.Kind == HoyoLabErrorKind.NotLoggedIn) SessionExpired = true;
                if (ex.Kind == HoyoLabErrorKind.VerificationRequired)
                {
                    state.Verify = VerifyTarget.CheckIn;
                    return null; // the card shows the Verify button instead of an error
                }
                return FriendlyMessage(ex);
            }
            finally
            {
                state.Busy = false;
                Changed?.Invoke(game);
            }
        }

        private async Task AutoCheckInAsync(HoyoLabClient client, CancellationToken ct)
        {
            var today = AppSettings.HoyoLabToday(DateTimeOffset.Now);
            foreach (var state in _states.Values)
            {
                if (state.Account == null) continue;
                if (_settings.LastCheckInDay.TryGetValue(state.Game, out var last) && last == today) continue;

                if (state.CheckIn?.IsSigned == true)
                {
                    _settings.LastCheckInDay[state.Game] = today;
                    continue;
                }

                try
                {
                    await client.CheckInAsync(state.Game, ct).ConfigureAwait(true);
                    state.CheckIn = await client.GetCheckInAsync(state.Game, ct).ConfigureAwait(true);
                    _settings.LastCheckInDay[state.Game] = today;
                }
                catch (HoyoLabException ex)
                {
                    state.Error = FriendlyMessage(ex);
                    state.ErrorKind = ex.Kind;
                    // Captcha: mark the day as attempted so we don't hammer HoYoLAB, and let the
                    // player check in on the HoYoLAB page (where they can complete the captcha).
                    if (ex.Kind == HoyoLabErrorKind.VerificationRequired)
                    {
                        _settings.LastCheckInDay[state.Game] = today;
                        state.Verify = VerifyTarget.CheckIn;
                        state.Error = null;
                        state.ErrorKind = null;
                    }
                }
            }
            SettingsStore.Save(_settings);
        }

        private void ApplyGlobalError(HoyoLabException ex)
        {
            if (ex.Kind == HoyoLabErrorKind.NotLoggedIn) SessionExpired = true;
            foreach (var s in _states.Values)
            {
                s.Error = FriendlyMessage(ex);
                s.ErrorKind = ex.Kind;
            }
        }

        private static string FriendlyMessage(HoyoLabException ex)
        {
            switch (ex.Kind)
            {
                case HoyoLabErrorKind.NotLoggedIn: return "HoYoLAB session expired. Log in again.";
                case HoyoLabErrorKind.VerificationRequired: return "HoYoLAB wants a quick verification. Click Verify.";
                case HoyoLabErrorKind.PrivateData: return "Battle Chronicle is private. Turn on Real-Time Notes in HoYoLAB privacy settings.";
                case HoyoLabErrorKind.Network: return ex.Message;
                default: return "HoYoLAB changed something: " + ex.Message;
            }
        }

        public void Dispose()
        {
            _loopCts?.Cancel();
            _client?.Dispose();
        }
    }
}
