using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using HoyoWidget.Core;
using HoyoWidget.HoyoLab;

namespace HoyoWidget.UI
{
    public sealed class CardViewModel : INotifyPropertyChanged
    {
        private GameState? _state;
        private bool _loggedIn, _sessionExpired, _accountsKnown;
        private int _refreshMinutes = 20;
        private string? _actionMessage;
        private CardSize _size = CardSize.Medium;
        private bool _hoverExpanded;

        public CardViewModel(GameKind game)
        {
            Game = game;
            Title = GameInfo.DisplayName(game);
            ShortTitle = ThemeCatalog.ShortName(game);
            AccentColor = ThemeCatalog.Accent(game);
            AccentBrush = ThemeCatalog.Solid(AccentColor);
            AccentSoftBrush = ThemeCatalog.Solid(AccentColor, 0.22);
            var glow = new RadialGradientBrush(Color.FromArgb(0x55, AccentColor.R, AccentColor.G, AccentColor.B),
                Color.FromArgb(0x00, AccentColor.R, AccentColor.G, AccentColor.B));
            glow.Freeze();
            AccentGlowBrush = glow;
            BackgroundBrush = ThemeCatalog.Background(ThemeCatalog.Auto, game);
            RingBrush = AccentBrush;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public GameKind Game { get; }
        public string Title { get; }
        public string ShortTitle { get; }
        public Color AccentColor { get; }
        public Brush AccentBrush { get; }
        public Brush AccentSoftBrush { get; }
        public Brush AccentGlowBrush { get; }

        public ObservableCollection<NoteLine> PendingLines { get; } = new ObservableCollection<NoteLine>();
        public ObservableCollection<NoteLine> DoneLines { get; } = new ObservableCollection<NoteLine>();

        /// <summary>Endgame modes (Spiral Abyss, Memory of Chaos, Shiyu Defense, ...) with reset countdowns.</summary>
        public ObservableCollection<EndgameRow> EndgameRows { get; } = new ObservableCollection<EndgameRow>();
        public ObservableCollection<StatItem> Stats { get; } = new ObservableCollection<StatItem>();

        // ================= size =================

        /// <summary>Size chosen by the host window (card settings or stack settings).</summary>
        public CardSize Size
        {
            get => _size;
            set { _size = value; RaiseSize(); }
        }

        public bool HoverExpandEnabled { get; set; } = true;

        public bool HoverExpanded
        {
            get => _hoverExpanded;
            set
            {
                bool v = value && _size == CardSize.Small && HoverExpandEnabled;
                if (v == _hoverExpanded) return;
                _hoverExpanded = v;
                RaiseSize();
            }
        }

        public CardSize EffectiveSize => _hoverExpanded ? CardSize.Large : _size;
        public bool IsSmall => EffectiveSize == CardSize.Small;
        public bool ShowDetails => EffectiveSize != CardSize.Small;
        public bool ShowProfile => EffectiveSize == CardSize.Large;
        public double CardWidth => EffectiveSize == CardSize.Small ? 190 : EffectiveSize == CardSize.Medium ? 310 : 330;
        public double RingSize => EffectiveSize == CardSize.Small ? 104 : 88;

        private void RaiseSize()
        {
            Raise(nameof(EffectiveSize));
            Raise(nameof(IsSmall));
            Raise(nameof(ShowDetails));
            Raise(nameof(ShowProfile));
            Raise(nameof(CardWidth));
            Raise(nameof(RingSize));
            Raise(nameof(ShowSmallStamina));
            Raise(nameof(ShowDetailStamina));
            Raise(nameof(ShowLines));
            Raise(nameof(ShowEndgame));
            Raise(nameof(ShowCheckInRow));
            Raise(nameof(ShowVerifyRow));
            Raise(nameof(ShowProfileSection));
            Raise(nameof(ShowSmallCheckIn));
            Raise(nameof(ShowFooter));
            Raise(nameof(ShowProfileLine));
        }

        // ================= appearance =================

        public Brush BackgroundBrush { get; private set; }
        /// <summary>
        /// The picture as a brush: brushes never affect layout, so a tall picture can't stretch the card
        /// (an Image element would, because cards size to their content).
        /// </summary>
        public Brush? BackgroundImageBrush { get; private set; }
        public bool HasImage => BackgroundImageBrush != null;
        /// <summary>True when the whole picture is shown (it then fades into the theme at its bottom edge).</summary>
        public bool FitWhole { get; private set; }
        /// <summary>Banner mode: blurred, card-filling copy of the picture behind it.</summary>
        public Brush? BackdropBrush { get; private set; }
        public bool HasBackdrop => BackdropBrush != null;
        /// <summary>Picture height / width, for the fade.</summary>
        public double ImageAspect { get; private set; } = 0.5;
        public double Dim { get; private set; } = 0.45;
        public double Blur { get; private set; }
        public double CardOpacity { get; private set; } = 0.96;
        public bool IsGlass { get; private set; }
        public double Corner => IsGlass ? 8 : 16;
        /// <summary>Theme layer opacity: lower with glass so the blurred desktop shows through.</summary>
        public double ThemeLayerOpacity => IsGlass ? 0.55 : 1.0;

        public void ApplyAppearance(CardSettings cs, ImageSource? image, bool glass)
        {
            BackgroundBrush = ThemeCatalog.Background(cs.ThemeName, Game);
            BackgroundImageBrush = null;
            BackdropBrush = null;
            FitWhole = false;
            if (cs.Background != BackgroundKind.Theme && image != null)
            {
                bool isArt = cs.Background == BackgroundKind.HoyoLabArt;
                bool whole = isArt || cs.Fit != ImageFit.Fill; // HoYoLAB art: always the whole picture at the top
                FitWhole = whole;
                ImageAspect = image.Width > 0 ? image.Height / image.Width : 0.5;
                var y = cs.Position == ImagePosition.Top ? AlignmentY.Top
                      : cs.Position == ImagePosition.Bottom ? AlignmentY.Bottom
                      : AlignmentY.Center;
                var brush = new ImageBrush(image)
                {
                    Stretch = whole ? Stretch.Uniform : Stretch.UniformToFill,
                    AlignmentX = AlignmentX.Center,
                    AlignmentY = whole ? AlignmentY.Top : y
                };
                brush.Freeze();
                BackgroundImageBrush = brush;

                if (!isArt && cs.Fit == ImageFit.Banner)
                {
                    var backdrop = new ImageBrush(image) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Center };
                    backdrop.Freeze();
                    BackdropBrush = backdrop;
                }
            }
            Dim = Math.Clamp(cs.Dim, 0, 0.85);
            Blur = Math.Clamp(cs.Blur, 0, 30);
            CardOpacity = Math.Clamp(cs.Opacity, 0.4, 1);
            IsGlass = glass;
            HoverExpandEnabled = cs.HoverExpand;
            RaiseAll();
        }

        // ================= content visibility =================

        public bool NeedsLogin => !_loggedIn || _sessionExpired;
        public string LoginPrompt => _sessionExpired ? "Your HoYoLAB session expired." : "Log in to HoYoLAB to see your stats.";
        public string LoginButtonText => _sessionExpired ? "Log in again" : "Log in to HoYoLAB";
        public bool NoCharacter => !NeedsLogin && _accountsKnown && _state?.Account == null;
        public bool HasContent => !NeedsLogin && _state?.Account != null;
        public bool HasStamina => HasContent && _state?.Notes?.Stamina != null;
        public bool ShowSmallStamina => HasStamina && IsSmall;
        public bool ShowDetailStamina => HasStamina && ShowDetails;
        public bool ShowLines => HasContent && ShowDetails && (PendingLines.Count + DoneLines.Count) > 0;
        public bool ShowEndgame => HasContent && ShowDetails && EndgameRows.Count > 0;
        public bool ShowCheckInRow => HasContent && ShowDetails && _state?.CheckIn != null && !_state.CheckIn.IsSigned
                                      && _state.Verify != VerifyTarget.CheckIn;
        public bool ShowSmallCheckIn => HasContent && IsSmall && _state?.CheckIn != null;
        public bool ShowProfileSection => HasContent && ShowProfile && Stats.Count > 0;
        public bool IsBusy => _state?.Busy == true;

        // ================= stamina =================

        public string StaminaName => _state?.Notes?.Stamina?.Name ?? string.Empty;
        public int StaminaCurrent { get; private set; }
        public int StaminaMax { get; private set; }
        public double StaminaFraction { get; private set; }
        public bool IsFull { get; private set; }
        public Brush RingBrush { get; private set; }
        public string FullAtText { get; private set; } = string.Empty;
        /// <summary>Second line under the stamina name, e.g. "in 19h 46m".</summary>
        public string FullInText { get; private set; } = string.Empty;
        public string FullAtShort { get; private set; } = string.Empty;
        public string ResetText { get; private set; } = string.Empty;

        // Last values the card was told about, so the per-second tick only notifies real changes.
        private string? _lastFullAt, _lastFullIn, _lastFullShort;

        // ================= profile =================

        public string ProfileHeader
        {
            get
            {
                var a = _state?.Account;
                return a == null ? string.Empty : a.Nickname + "  ·  Lv " + a.Level + "  ·  UID " + a.Uid;
            }
        }

        /// <summary>Card art URL from the user's account (used when the HoYoLAB art background is chosen).</summary>
        public string? ArtUrl => _state?.Account?.BackgroundImage;

        // ================= check-in =================

        public bool IsCheckedIn => _state?.CheckIn?.IsSigned == true;

        // ================= verification (captcha) =================

        public bool NeedsVerification => !NeedsLogin && _state != null && _state.Verify != VerifyTarget.None;
        public bool ShowVerifyRow => HasContent && ShowDetails && NeedsVerification;
        public string VerifyText => _state?.Verify == VerifyTarget.CheckIn
            ? "HoYoLAB wants a captcha to check in"
            : "HoYoLAB wants a quick verification";
        public bool CanCheckIn => HasContent && _state?.CheckIn != null && !_state.CheckIn.IsSigned && !IsBusy;
        public string CheckInText
        {
            get
            {
                var c = _state?.CheckIn;
                if (c == null) return string.Empty;
                return c.IsSigned ? "Checked in · day " + c.TotalDays : "Not checked in today";
            }
        }

        // ================= footer =================

        public string StatusText { get; private set; } = string.Empty;
        public bool IsWarning { get; private set; }
        /// <summary>Status shown in the footer when nothing is wrong ("Updated 1 min ago", "Refreshing…").</summary>
        public string QuietStatus => IsWarning ? string.Empty : StatusText;
        public bool ShowFooter => HasContent && ShowDetails;
        public bool ShowProfileLine => HasContent && ShowDetails;

        public GameState? State => _state;

        public void Update(GameState state, bool loggedIn, bool sessionExpired, bool accountsKnown, int refreshMinutes)
        {
            _state = state;
            _loggedIn = loggedIn;
            _sessionExpired = sessionExpired;
            _accountsKnown = accountsKnown;
            _refreshMinutes = refreshMinutes;

            PendingLines.Clear();
            DoneLines.Clear();
            if (state.Notes != null)
            {
                foreach (var l in state.Notes.Lines)
                {
                    if (l.Done) DoneLines.Add(l);
                    else PendingLines.Add(l);
                }
            }
            if (state.CheckIn != null && state.CheckIn.IsSigned)
                DoneLines.Add(new NoteLine("Checked in · day " + state.CheckIn.TotalDays, string.Empty, true, Glyphs.Calendar));
            EndgameRows.Clear();
            if (state.Endgame != null)
            {
                var good = (Brush)Application.Current.FindResource("GoodBrush");
                foreach (var e in state.Endgame)
                {
                    if (!e.Unlocked) continue;
                    EndgameRows.Add(new EndgameRow(e, e.Complete ? good : AccentBrush));
                }
            }
            Stats.Clear();
            if (state.Account != null)
            {
                foreach (var s in state.Account.Stats) Stats.Add(s);
            }
            if (state.Error == null) _actionMessage = null;
            Tick(DateTimeOffset.Now);
            RaiseAll();
        }

        public void ShowActionMessage(string? message)
        {
            _actionMessage = message;
            Tick(DateTimeOffset.Now);
        }

        /// <summary>Called every second: local stamina countdown, reset timer, "updated x ago".</summary>
        public void Tick(DateTimeOffset now)
        {
            var st = _state?.Notes?.Stamina;
            if (st != null)
            {
                var value = st.Estimate(now);
                bool full = value >= st.Max;
                double frac = st.Max > 0 ? Math.Min(1.0, (double)value / st.Max) : 0;
                if (value != StaminaCurrent || st.Max != StaminaMax || full != IsFull)
                {
                    StaminaCurrent = value;
                    StaminaMax = st.Max;
                    StaminaFraction = frac;
                    IsFull = full;
                    RingBrush = frac >= 0.95 ? ThemeCatalog.Solid(ThemeCatalog.Red)
                              : frac >= 0.75 ? ThemeCatalog.Solid(ThemeCatalog.Amber)
                              : AccentBrush;
                    Raise(nameof(StaminaCurrent));
                    Raise(nameof(StaminaMax));
                    Raise(nameof(StaminaFraction));
                    Raise(nameof(IsFull));
                    Raise(nameof(RingBrush));
                }

                if (full)
                {
                    FullAtText = "Full!";
                    FullInText = "Spend it before it's wasted";
                    FullAtShort = "FULL";
                }
                else
                {
                    var local = st.FullAt.ToLocalTime();
                    var day = local.Date == now.ToLocalTime().Date ? "" : local.ToString("ddd ", CultureInfo.CurrentCulture);
                    FullAtShort = day + local.ToString("t", CultureInfo.CurrentCulture);
                    FullAtText = "Full at " + FullAtShort;
                    FullInText = "in " + Duration(st.FullAt - now);
                }
                if (FullAtText != _lastFullAt || FullInText != _lastFullIn || FullAtShort != _lastFullShort)
                {
                    _lastFullAt = FullAtText;
                    _lastFullIn = FullInText;
                    _lastFullShort = FullAtShort;
                    Raise(nameof(FullAtText));
                    Raise(nameof(FullInText));
                    Raise(nameof(FullAtShort));
                }
            }

            var acct = _state?.Account;
            if (acct != null)
            {
                var reset = "Daily reset in " + Duration(ServerTime.NextReset(now, acct.Region) - now);
                if (reset != ResetText)
                {
                    ResetText = reset;
                    Raise(nameof(ResetText));
                }
            }
            foreach (var row in EndgameRows) row.Tick(now);

            UpdateStatus(now);
        }

        private void UpdateStatus(DateTimeOffset now)
        {
            var s = _state;
            string status;
            bool warn = false;
            if (_actionMessage != null)
            {
                status = _actionMessage;
                warn = true;
            }
            else if (s == null || NeedsLogin)
            {
                status = string.Empty;
            }
            else if (s.Busy)
            {
                status = "Refreshing…";
            }
            else if (s.Error != null)
            {
                status = s.Error + (s.LastSuccess != null ? "  (showing data from " + Ago(now - s.LastSuccess.Value) + ")" : "");
                warn = true;
            }
            else if (s.LastSuccess != null)
            {
                var age = now - s.LastSuccess.Value;
                bool stale = age > TimeSpan.FromMinutes(_refreshMinutes * 2 + 1);
                status = (stale ? "Stale · updated " : "Updated ") + Ago(age);
                warn = stale;
            }
            else
            {
                status = string.Empty;
            }
            if (status != StatusText || warn != IsWarning)
            {
                StatusText = status;
                IsWarning = warn;
                Raise(nameof(StatusText));
                Raise(nameof(IsWarning));
                Raise(nameof(QuietStatus));
            }
        }

        public static string Duration(TimeSpan t)
        {
            if (t.TotalMinutes < 1) return "<1m";
            if (t.TotalHours < 1) return (int)t.TotalMinutes + "m";
            return (int)t.TotalHours + "h " + t.Minutes + "m";
        }

        private static string Ago(TimeSpan t)
        {
            if (t.TotalMinutes < 1) return "just now";
            if (t.TotalHours < 1) return (int)t.TotalMinutes + " min ago";
            return (int)t.TotalHours + " h ago";
        }

        private void RaiseAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

        private void Raise([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>One endgame line on a card; its "resets in" text counts down every tick.</summary>
    public sealed class EndgameRow : INotifyPropertyChanged
    {
        private readonly DateTimeOffset? _endsAt;

        public EndgameRow(EndgameInfo info, Brush iconBrush)
        {
            Name = info.Name;
            Progress = info.Progress;
            Complete = info.Complete;
            Icon = info.Complete ? "\uE73E" : Glyphs.Trophy;
            IconBrush = iconBrush;
            _endsAt = info.EndsAt;
            Tick(DateTimeOffset.Now);
        }

        public string Name { get; }
        public string Progress { get; }
        public bool Complete { get; }
        public string Icon { get; }
        public Brush IconBrush { get; }

        /// <summary>"· 12d" until this mode resets, empty when unknown.</summary>
        public string LeftText { get; private set; } = string.Empty;

        public string ToolTip => Name + ": " + Progress + (_endsAt.HasValue ? "\nResets " + _endsAt.Value.ToLocalTime().ToString("ddd d MMM, HH:mm", CultureInfo.CurrentCulture) : string.Empty);

        public void Tick(DateTimeOffset now)
        {
            string text = string.Empty;
            if (_endsAt.HasValue)
            {
                var left = _endsAt.Value - now;
                text = left <= TimeSpan.Zero ? "· resetting"
                     : left.TotalDays >= 1 ? "· " + (int)left.TotalDays + "d"
                     : left.TotalHours >= 1 ? "· " + (int)left.TotalHours + "h"
                     : "· <1h";
            }
            if (text != LeftText)
            {
                LeftText = text;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LeftText)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
