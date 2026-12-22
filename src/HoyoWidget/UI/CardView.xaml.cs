using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace HoyoWidget.UI
{
    /// <summary>The visual card. Hosted by CardWindow (one game) or StackWindow (tabs).</summary>
    public partial class CardView : UserControl
    {
        /// <summary>Global switch from Settings.</summary>
        public static bool AnimationsEnabled { get; set; } = true;

        public static readonly DependencyProperty DisplayValueProperty = DependencyProperty.Register(
            nameof(DisplayValue), typeof(double), typeof(CardView), new PropertyMetadata(0.0));

        public static readonly DependencyProperty DisplayFractionProperty = DependencyProperty.Register(
            nameof(DisplayFraction), typeof(double), typeof(CardView), new PropertyMetadata(0.0));

        private CardViewModel? _vm;
        private readonly DispatcherTimer _collapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        private bool _pulsing;

        private bool _hostHooked;

        public CardView()
        {
            InitializeComponent();
            DataContextChanged += OnDataContextChanged;
            Root.SizeChanged += (_, __) =>
            {
                UpdateClip();
                UpdatePictureEffects();
            };
            TextPanel.SizeChanged += (_, __) => UpdateFrost();
            Root.MouseEnter += (_, __) => OnHover(true);
            Root.MouseLeave += (_, __) => OnHover(false);
            // The whole widget window counts as hover (tab strip, glass edges around a Small card).
            Loaded += (_, __) =>
            {
                ApplyRenderCaches();
                var host = Window.GetWindow(this);
                if (host == null || _hostHooked) return;
                _hostHooked = true;
                host.MouseEnter += (_, __) => OnHover(true);
                host.MouseLeave += (_, __) => OnHover(false);
            };
            Root.MouseRightButtonUp += (_, e) =>
            {
                MenuRequested?.Invoke(this);
                e.Handled = true;
            };
            _collapseTimer.Tick += (_, __) =>
            {
                _collapseTimer.Stop();
                var host = Window.GetWindow(this);
                if (_vm != null && !Root.IsMouseOver && (host == null || !host.IsMouseOver)) _vm.HoverExpanded = false;
            };
        }

        public double DisplayValue
        {
            get => (double)GetValue(DisplayValueProperty);
            set => SetValue(DisplayValueProperty, value);
        }

        public double DisplayFraction
        {
            get => (double)GetValue(DisplayFractionProperty);
            set => SetValue(DisplayFractionProperty, value);
        }

        public event Action? RefreshClicked;
        public event Action? PinClicked;
        public event Action? LoginClicked;
        public event Action? CheckInClicked;
        public event Action<CardView>? MenuRequested;

        /// <summary>Left-button press on the card background (used by the host to drag).</summary>
        public event Action<MouseButtonEventArgs>? DragRequested;

        public bool IsPinned
        {
            get => PinButton.IsChecked == true;
            set
            {
                PinButton.IsChecked = value;
                PinButton.Content = value ? (object)PinnedIcon() : "\uE718"; // filled + outlined pin when pinned
                PinButton.ToolTip = value ? "Pinned. Click to unlock dragging." : "Pin (lock position)";
                Root.Cursor = value ? Cursors.Arrow : Cursors.SizeAll;
            }
        }

        /// <summary>Pinned icon: amber filled pin with a white outline drawn on top.</summary>
        private static UIElement PinnedIcon()
        {
            var font = (FontFamily)Application.Current.FindResource("IconFont");
            var g = new Grid();
            g.Children.Add(new TextBlock
            {
                Text = "\uE842", // PinnedFill
                FontFamily = font,
                Foreground = (Brush)Application.Current.FindResource("AccentBrush")
            });
            g.Children.Add(new TextBlock
            {
                Text = "\uE840", // Pinned (outline)
                FontFamily = font,
                Foreground = Brushes.White
            });
            return g;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (!e.Handled) DragRequested?.Invoke(e);
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
            _vm = DataContext as CardViewModel;
            if (_vm == null) return;
            _vm.PropertyChanged += OnVmChanged;
            // Jump straight to the current values when switching cards/tabs.
            BeginAnimation(DisplayValueProperty, null);
            BeginAnimation(DisplayFractionProperty, null);
            DisplayValue = _vm.StaminaCurrent;
            DisplayFraction = _vm.StaminaFraction;
            UpdatePulse();
            UpdateClip();
        }

        private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (_vm == null) return;
            var all = string.IsNullOrEmpty(e.PropertyName);
            if (all || e.PropertyName == nameof(CardViewModel.StaminaCurrent)) AnimateTo(DisplayValueProperty, _vm.StaminaCurrent);
            if (all || e.PropertyName == nameof(CardViewModel.StaminaFraction)) AnimateTo(DisplayFractionProperty, _vm.StaminaFraction);
            if (all || e.PropertyName == nameof(CardViewModel.IsFull)) UpdatePulse();
            if (all)
            {
                UpdateClip();
                UpdatePictureEffects();
            }
        }

        private static readonly DropShadowEffect TextShadow = CreateTextShadow();

        private static DropShadowEffect CreateTextShadow()
        {
            var e = new DropShadowEffect { ShadowDepth = 0, BlurRadius = 7, Opacity = 0.85, Color = Colors.Black };
            e.Freeze();
            return e;
        }

        /// <summary>Text shadow over pictures; fade the bottom edge of a whole (letterboxed) picture.</summary>
        private void UpdatePictureEffects()
        {
            if (_vm == null) return;
            HeaderRow.Effect = _vm.HasImage ? TextShadow : null;
            Picture.Effect = _vm.HasImage && _vm.Blur > 0.5
                ? new BlurEffect { Radius = _vm.Blur, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance }
                : null;
            UpdateFrost();

            if (!_vm.HasImage || !_vm.FitWhole || Root.ActualHeight <= 0)
            {
                Picture.OpacityMask = null;
                return;
            }
            // Picture is drawn at the top, card-width wide: its bottom edge is at this fraction of the card height.
            double edge = Math.Min(1.0, Root.ActualWidth * _vm.ImageAspect / Root.ActualHeight);
            var mask = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            mask.GradientStops.Add(new GradientStop(Colors.Black, 0));
            mask.GradientStops.Add(new GradientStop(Colors.Black, edge * 0.55));
            mask.GradientStops.Add(new GradientStop(Colors.Transparent, edge * 0.98));
            mask.Freeze();
            Picture.OpacityMask = mask;
        }

        private void AnimateTo(DependencyProperty dp, double target)
        {
            double current = (double)GetValue(dp);
            if (!AnimationsEnabled || Math.Abs(current - target) < 0.0001)
            {
                BeginAnimation(dp, null);
                SetValue(dp, target);
                return;
            }
            var anim = new DoubleAnimation(current, target, TimeSpan.FromMilliseconds(700))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.HoldEnd
            };
            BeginAnimation(dp, anim);
        }

        private void UpdatePulse()
        {
            bool full = _vm?.IsFull == true;
            if (full == _pulsing) return;
            _pulsing = full;
            foreach (var glow in new[] { SmallGlow, DetailGlow })
            {
                if (full && AnimationsEnabled)
                {
                    // Pulse a few times to catch the eye, then stay lit: an endless animation
                    // would keep redrawing the card (and use CPU) for as long as stamina is full.
                    var pulse = new DoubleAnimation(0.15, 0.95, TimeSpan.FromSeconds(1.1))
                    {
                        AutoReverse = true,
                        RepeatBehavior = new RepeatBehavior(4),
                        EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                        FillBehavior = FillBehavior.Stop
                    };
                    var target = glow;
                    pulse.Completed += (_, __) => { if (_pulsing) target.Opacity = 0.7; };
                    glow.Opacity = 0.7;
                    glow.BeginAnimation(DropShadowEffect.OpacityProperty, pulse);
                }
                else
                {
                    glow.BeginAnimation(DropShadowEffect.OpacityProperty, null);
                    glow.Opacity = full ? 0.7 : 0;
                }
            }
        }

        /// <summary>
        /// The background (picture, blurs, tint) and the frosted panel only change when the look or
        /// size changes, so they're drawn once into a bitmap and reused. Without this, every text
        /// update on the card redraws the blurs too.
        /// </summary>
        private void ApplyRenderCaches()
        {
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            BgHost.CacheMode = new BitmapCache(scale) { SnapsToDevicePixels = true };
            Frost.CacheMode = new BitmapCache(scale) { SnapsToDevicePixels = true };
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            ApplyRenderCaches();
        }

        private void UpdateClip()
        {
            if (_vm == null || Root.ActualWidth <= 0) return;
            double r = _vm.Corner;
            BgHost.Clip = new RectangleGeometry(new Rect(0, 0, Root.ActualWidth, Root.ActualHeight), r, r);
        }

        /// <summary>
        /// Picture cards: the stats sit on a frosted panel (a blurred, tinted copy of the card background
        /// under the panel) so text stays readable on any picture. Theme cards: no panel, same layout as before.
        /// </summary>
        private void UpdateFrost()
        {
            if (_vm == null) return;
            bool on = _vm.HasImage;
            Frost.Visibility = Tint.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            Inner.Margin = on ? new Thickness(14, 12, 14, 12) : new Thickness(0);
            TextPanel.Margin = on ? new Thickness(-8, 12, -8, 0) : new Thickness(0);
            if (!on)
            {
                TextPanel.Clip = null;
                Frost.Fill = null;
                return;
            }
            if (TextPanel.ActualWidth <= 0) return;
            try
            {
                // The area of the card background that lies under the (enlarged) frost rectangle.
                var area = Frost.TransformToVisual(BgHost).TransformBounds(new Rect(0, 0, Frost.ActualWidth, Frost.ActualHeight));
                Frost.Fill = new VisualBrush(BgHost)
                {
                    ViewboxUnits = BrushMappingMode.Absolute,
                    Viewbox = area,
                    Stretch = Stretch.Fill
                };
                TextPanel.Clip = new RectangleGeometry(new Rect(0, 0, TextPanel.ActualWidth, TextPanel.ActualHeight), 12, 12);
            }
            catch (InvalidOperationException)
            {
                // not in the same visual tree yet; next layout pass will retry
            }
        }

        private void OnHover(bool inside)
        {
            var target = inside ? 1.0 : 0.0;
            if (AnimationsEnabled)
                HeaderButtons.BeginAnimation(OpacityProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(180)));
            else
            {
                HeaderButtons.BeginAnimation(OpacityProperty, null);
                HeaderButtons.Opacity = target;
            }

            if (_vm == null) return;
            if (inside)
            {
                _collapseTimer.Stop();
                _vm.HoverExpanded = true;
            }
            else
            {
                _collapseTimer.Start();
            }
        }

        private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshClicked?.Invoke();
        private void Pin_Click(object sender, RoutedEventArgs e) => PinClicked?.Invoke();
        private void Menu_Click(object sender, RoutedEventArgs e) => MenuRequested?.Invoke(this);
        private void Login_Click(object sender, RoutedEventArgs e) => LoginClicked?.Invoke();
        private void CheckIn_Click(object sender, RoutedEventArgs e) => CheckInClicked?.Invoke();

        private void Verify_Click(object sender, RoutedEventArgs e) => VerifyClicked?.Invoke();

        private void Minimize_Click(object sender, RoutedEventArgs e) => MinimizeClicked?.Invoke();

        public event Action? MinimizeClicked;

        /// <summary>
        /// Card opened from a minimal-mode bar: shows a minimize button (back to the bars)
        /// instead of the pin, since this card isn't placed on the desktop.
        /// </summary>
        public bool PopupMode
        {
            set
            {
                MinimizeButton.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                PinButton.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        public event Action? VerifyClicked;
    }

    public sealed class BoolToTextConverter : IValueConverter
    {
        public string TrueText { get; set; } = string.Empty;
        public string FalseText { get; set; } = string.Empty;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is bool b && b ? TrueText : FalseText;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            Binding.DoNothing;
    }
}
