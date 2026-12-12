using System;
using System.Collections.Generic;
using System.Linq;
using HoyoWidget.HoyoLab;

namespace HoyoWidget.Core
{
    /// <summary>
    /// Decides when to show reminders: stamina almost full / full, and dailies not done before reset.
    /// Each reminder fires once per stamina cycle or per day.
    /// </summary>
    public sealed class NotificationService
    {
        private readonly AppSettings _settings;
        private readonly Func<GameKind, GameState> _state;
        private readonly HashSet<string> _fired = new HashSet<string>();

        public NotificationService(AppSettings settings, Func<GameKind, GameState> state)
        {
            _settings = settings;
            _state = state;
        }

        /// <summary>(title, message)</summary>
        public event Action<string, string>? Notify;

        /// <summary>Call about every 30 seconds.</summary>
        public void Check(DateTimeOffset now)
        {
            foreach (var game in GameInfo.All)
            {
                var s = _state(game);
                if (s.Account == null) continue;
                var name = GameInfo.DisplayName(game);

                var st = s.Notes?.Stamina;
                if (_settings.NotifyStamina && st != null && st.Current < st.Max)
                {
                    // Key on the predicted full time (rounded) so each cycle notifies once.
                    var cycle = game + ":" + st.FullAt.ToUnixTimeSeconds() / 600;
                    var left = st.FullAt - now;
                    if (left <= TimeSpan.Zero)
                    {
                        if (_fired.Add(cycle + ":full"))
                            Notify?.Invoke(name, st.Name + " is full (" + st.Max + "). Spend it so none is wasted.");
                    }
                    else if (left <= TimeSpan.FromMinutes(Math.Max(5, _settings.NotifyStaminaMinutes)))
                    {
                        if (_fired.Add(cycle + ":soon"))
                            Notify?.Invoke(name, st.Name + " will be full in " + (int)Math.Ceiling(left.TotalMinutes) +
                                                 " min (at " + st.FullAt.ToLocalTime().ToString("t") + ").");
                    }
                }

                if (_settings.NotifyDailies)
                {
                    var reset = ServerTime.NextReset(now, s.Account.Region);
                    var left = reset - now;
                    if (left <= TimeSpan.FromHours(Math.Max(1, _settings.NotifyDailiesHours)))
                    {
                        var todo = new List<string>();
                        var daily = s.Notes?.Lines.FirstOrDefault(l => l.IsDaily);
                        if (daily != null && !daily.Done) todo.Add(daily.Label + " " + daily.Value);
                        if (s.CheckIn != null && !s.CheckIn.IsSigned) todo.Add("HoYoLAB check-in");
                        if (todo.Count > 0 && _fired.Add(game + ":daily:" + reset.ToUnixTimeSeconds()))
                        {
                            Notify?.Invoke(name, "Daily reset in " + (int)left.TotalHours + "h " + left.Minutes + "m. Not done yet: " +
                                                 string.Join(", ", todo) + ".");
                        }
                    }
                }
            }
        }
    }
}
