using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using HoyoWidget.Core;
using HoyoWidget.HoyoLab;
using Forms = System.Windows.Forms;

namespace HoyoWidget.UI
{
    /// <summary>
    /// Minimal mode: one slim stamina bar per game with the number under it, always on top and
    /// snapped to the left or right edge of a screen, so stamina can be read at a glance.
    /// </summary>
    public partial class MinimalWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly IReadOnlyDictionary<GameKind, CardViewModel> _vms;
        private readonly ObservableCollection<MinimalBar> _bars = new ObservableCollection<MinimalBar>();

        public MinimalWindow(AppSettings settings, IReadOnlyDictionary<GameKind, CardViewModel> vms)
        {
            InitializeComponent();
            _settings = settings;
            _vms = vms;
            Bars.ItemsSource = _bars;

            SourceInitialized += (_, __) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                NativeMethods.MakeToolWindow(hwnd);   // no taskbar / Alt+Tab entry
                NativeMethods.MakeNoActivate(hwnd);   // clicking it never takes focus away from a game
            };
            SizeChanged += (_, __) => Snap();
            Loaded += (_, __) => Snap();
            BuildMenu();
        }

        public event Action? RefreshRequested;
        public event Action? SettingsRequested;
        public event Action? LoginRequested;

        /// <summary>A game's box was clicked (not dragged): open its full card.</summary>
        public event Action<GameKind>? BarClicked;
        public event Action? LayoutChanged;

        /// <summary>Shows a bar for each of these games (games without stamina are skipped).</summary>
        public void SetGames(IEnumerable<GameKind> games)
        {
            foreach (var b in _bars) b.Detach();
            _bars.Clear();
            foreach (var g in games.Where(GameInfo.HasNotes))
                _bars.Add(new MinimalBar(_vms[g], BarColor(g), _icons.TryGetValue(g, out var ic) ? ic : null));
            if (_bars.Count == 0 && _vms.Count > 0)
            {
                // Not logged in yet (or no game linked): one empty bar that opens the login.
                _bars.Add(new MinimalBar(_vms[GameInfo.All[0]], BarColor(GameInfo.All[0])));
            }
        }

        /// <summary>Sets a game's icon (downloaded from HoYoLAB by the app).</summary>
        public void SetIcon(GameKind game, ImageSource? icon)
        {
            _icons[game] = icon;
            foreach (var b in _bars) if (b.Game == game) b.SetIcon(icon);
        }

        private readonly Dictionary<GameKind, ImageSource?> _icons = new Dictionary<GameKind, ImageSource?>();

        /// <summary>Where a game's box is on screen (DIPs), to place its card next to it.</summary>
        public Rect? BoxBounds(GameKind game)
        {
            foreach (var b in _bars)
            {
                if (b.Game != game) continue;
                if (Bars.ItemContainerGenerator.ContainerFromItem(b) is not FrameworkElement el || !el.IsLoaded) return null;
                var r = el.TransformToAncestor(this).TransformBounds(new Rect(0, 0, el.ActualWidth, el.ActualHeight));
                r.Offset(Left, Top);
                return r;
            }
            return null;
        }

        public DockSide Side => _settings.MinimalSide;

        /// <summary>The work area (DIPs) of the screen the bars are on.</summary>
        public Rect CurrentWorkArea()
        {
            var source = PresentationSource.FromVisual(this);
            if (source?.CompositionTarget == null) return SystemParameters.WorkArea;
            var toPx = source.CompositionTarget.TransformToDevice;
            var toDip = source.CompositionTarget.TransformFromDevice;
            var px = toPx.Transform(new Point(Left + ActualWidth / 2, Top + ActualHeight / 2));
            var wa = Forms.Screen.FromPoint(new System.Drawing.Point((int)px.X, (int)px.Y)).WorkingArea;
            return new Rect(toDip.Transform(new Point(wa.Left, wa.Top)), toDip.Transform(new Point(wa.Right, wa.Bottom)));
        }

        /// <summary>Re-reads colours and dock side after Settings changed.</summary>
        public void ApplySettings()
        {
            foreach (var b in _bars) b.SetColor(BarColor(b.Game));
            Snap();
        }

        public Color BarColor(GameKind game) => BarColor(_settings, game);

        public static Color BarColor(AppSettings settings, GameKind game)
        {
            if (settings.MinimalColors.TryGetValue(game, out var hex))
            {
                try
                {
                    return (Color)ColorConverter.ConvertFromString(hex);
                }
                catch (FormatException)
                {
                    // fall back to the game colour
                }
            }
            return ThemeCatalog.Accent(game);
        }

        // ---------------- docking ----------------

        /// <summary>Snaps the strip to the chosen edge of the screen it's on, and keeps it on that screen.</summary>
        private void Snap()
        {
            if (!IsLoaded || ActualWidth <= 0) return;
            var source = PresentationSource.FromVisual(this);
            if (source?.CompositionTarget == null) return;
            var toDip = source.CompositionTarget.TransformFromDevice;
            var toPx = source.CompositionTarget.TransformToDevice;

            // Which monitor: the one under the saved position (or the primary one the first time).
            double anchorX = _settings.MinimalLeft ?? SystemParameters.WorkArea.Right - 1;
            double anchorY = _settings.MinimalTop ?? SystemParameters.WorkArea.Top + SystemParameters.WorkArea.Height / 3;
            var px = toPx.Transform(new Point(anchorX + ActualWidth / 2, anchorY + ActualHeight / 2));
            var screen = Forms.Screen.FromPoint(new System.Drawing.Point((int)px.X, (int)px.Y));
            var wa = screen.WorkingArea;
            var topLeft = toDip.Transform(new Point(wa.Left, wa.Top));
            var bottomRight = toDip.Transform(new Point(wa.Right, wa.Bottom));

            // Windows' minimum window width is wider than one box, so line the boxes up against the
            // docked edge; the rest of the window is transparent and clicks pass through it.
            Bars.HorizontalAlignment = _settings.MinimalSide == DockSide.Right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            Left = _settings.MinimalSide == DockSide.Right ? bottomRight.X - ActualWidth : topLeft.X;
            Top = Math.Clamp(anchorY, topLeft.Y, Math.Max(topLeft.Y, bottomRight.Y - ActualHeight));
        }

        /// <summary>Press and drag moves the strip; press and release without moving is a click on that game's box.</summary>
        private void Frame_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState != MouseButtonState.Pressed) return;
            var clicked = (e.OriginalSource as FrameworkElement)?.DataContext as MinimalBar;
            double startLeft = Left, startTop = Top;
            try
            {
                DragMove(); // drag up/down along the edge, or across to another screen
            }
            catch (InvalidOperationException)
            {
                return;
            }

            bool moved = Math.Abs(Left - startLeft) > 3 || Math.Abs(Top - startTop) > 3;
            if (!moved)
            {
                Left = startLeft;
                Top = startTop;
                if (clicked == null) return;
                if (clicked.Vm.NeedsLogin) LoginRequested?.Invoke();
                else BarClicked?.Invoke(clicked.Game);
                return;
            }
            _settings.MinimalLeft = Left;
            _settings.MinimalTop = Top;
            Snap();
            _settings.MinimalLeft = Left;
            _settings.MinimalTop = Top;
            LayoutChanged?.Invoke();
        }

        private void BuildMenu()
        {
            MenuItem Item(string header, Action click)
            {
                var m = new MenuItem { Header = header };
                m.Click += (_, __) => click();
                return m;
            }
            BarMenu.Items.Add(Item("Refresh", () => RefreshRequested?.Invoke()));
            var left = Item("Dock left", () => SetSide(DockSide.Left));
            var right = Item("Dock right", () => SetSide(DockSide.Right));
            BarMenu.Items.Add(left);
            BarMenu.Items.Add(right);
            BarMenu.Items.Add(new Separator());
            BarMenu.Items.Add(Item("Settings…", () => SettingsRequested?.Invoke()));
            BarMenu.Opened += (_, __) =>
            {
                left.IsChecked = _settings.MinimalSide == DockSide.Left;
                right.IsChecked = _settings.MinimalSide == DockSide.Right;
            };
        }

        private void SetSide(DockSide side)
        {
            _settings.MinimalSide = side;
            Snap();
            _settings.MinimalLeft = Left;
            _settings.MinimalTop = Top;
            LayoutChanged?.Invoke();
        }

        protected override void OnClosed(EventArgs e)
        {
            foreach (var b in _bars) b.Detach();
            base.OnClosed(e);
        }
    }

    /// <summary>One game's bar in minimal mode, following that game's card data.</summary>
    public sealed class MinimalBar : INotifyPropertyChanged
    {
        public const double Height = 80;
        private static readonly Brush Normal = Freeze(new SolidColorBrush(Color.FromRgb(0xF1, 0xF2, 0xF6)));
        private static readonly Brush Warn = Freeze(new SolidColorBrush(ThemeCatalog.Amber));

        public MinimalBar(CardViewModel vm, Color color, ImageSource? icon = null)
        {
            Vm = vm;
            SetColor(color);
            Icon = icon;
            Vm.PropertyChanged += OnVmChanged;
        }

        public CardViewModel Vm { get; }
        public GameKind Game => Vm.Game;
        public double BarHeight => Height;

        public ImageSource? Icon { get; private set; }
        public bool HasIcon => Icon != null;
        public bool ShowBadge => Icon == null;

        /// <summary>Short label shown until the game icon has loaded.</summary>
        public string Badge => Game switch
        {
            GameKind.Genshin => "GI",
            GameKind.StarRail => "SR",
            GameKind.Zzz => "ZZZ",
            _ => "HI3"
        };

        public void SetIcon(ImageSource? icon)
        {
            Icon = icon;
            Raise(nameof(Icon));
            Raise(nameof(HasIcon));
            Raise(nameof(ShowBadge));
        }
        public Brush BarBrush { get; private set; } = Brushes.White;

        public double FillHeight => HasStamina ? Math.Max(Vm.StaminaFraction * Height, Vm.StaminaFraction > 0 ? 4 : 0) : 0;

        private bool HasStamina => Vm.StaminaMax > 0;

        public string Number =>
            Vm.NeedsLogin ? "Log in"
            : Vm.NeedsVerification ? "!"
            : HasStamina ? Vm.StaminaCurrent.ToString(CultureInfo.CurrentCulture)
            : "–";

        public Brush NumberBrush => Vm.NeedsVerification || Vm.IsFull ? Warn : Normal;

        public string ToolTip
        {
            get
            {
                var name = GameInfo.DisplayName(Game);
                if (Vm.NeedsLogin) return name + "\nClick to log in to HoYoLAB";
                if (Vm.NeedsVerification) return name + "\nHoYoLAB wants a quick verification. Click to open the card.";
                if (!HasStamina) return name + "\nNo data yet";
                return name + "\n" + Vm.StaminaCurrent + " / " + Vm.StaminaMax + "  ·  " + Vm.FullAtText
                       + (Vm.IsFull ? string.Empty : " (" + Vm.FullInText + ")") + "\nClick for the full card";
            }
        }

        public void SetColor(Color color)
        {
            BarBrush = Freeze(new SolidColorBrush(color));
            Raise(nameof(BarBrush));
        }

        public void Detach() => Vm.PropertyChanged -= OnVmChanged;

        private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
        {
            var p = e.PropertyName;
            if (string.IsNullOrEmpty(p) || p == nameof(CardViewModel.StaminaCurrent) || p == nameof(CardViewModel.StaminaFraction)
                || p == nameof(CardViewModel.IsFull) || p == nameof(CardViewModel.FullAtText) || p == nameof(CardViewModel.FullInText))
            {
                Raise(nameof(FillHeight));
                Raise(nameof(Number));
                Raise(nameof(NumberBrush));
                Raise(nameof(ToolTip));
            }
        }

        private static Brush Freeze(SolidColorBrush b)
        {
            b.Freeze();
            return b;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
