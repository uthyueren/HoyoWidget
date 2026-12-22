using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using HoyoWidget.Core;
using HoyoWidget.HoyoLab;

namespace HoyoWidget.UI
{
    public partial class SettingsWindow : Window
    {
        private static readonly int[] RefreshChoices = { 15, 20, 30, 45, 60 };
        private static readonly int[] StaminaChoices = { 10, 15, 30, 60, 120 };
        private static readonly int[] DailyChoices = { 1, 2, 3, 4, 6 };

        private readonly AppSettings _settings;
        private readonly Func<GameKind, bool> _isCardShown;
        private readonly Dictionary<GameKind, CheckBox> _gameBoxes = new Dictionary<GameKind, CheckBox>();
        private bool _loggedIn;

        // Working copies, written to settings on Apply / Save.
        private readonly Dictionary<GameKind, string> _colors;
        private int _hkMods, _hkKey;

        /// <summary>Colours offered for the minimal-mode bars.</summary>
        private static readonly string[] Palette =
        {
            "#2DD4BF", "#A78BFA", "#C6F432", "#F472B6", "#F5B342", "#FF5C5C",
            "#60A5FA", "#34D399", "#FB923C", "#E879F9", "#F1F2F6", "#94A3B8"
        };

        public SettingsWindow(AppSettings settings, bool loggedIn, string? ltuid, Func<GameKind, bool> isCardShown)
        {
            InitializeComponent();
            _settings = settings;
            _isCardShown = isCardShown;
            SetAccount(loggedIn, ltuid);

            DialogChrome.Apply(this);
            int i = 0;
            foreach (var game in GameInfo.All)
            {
                if (i++ > 0) GamesPanel.Children.Add(new Border { Style = (Style)FindResource("RowDivider") });

                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                name.Children.Add(new System.Windows.Shapes.Ellipse
                {
                    Width = 9, Height = 9, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
                    Fill = new System.Windows.Media.SolidColorBrush(ThemeCatalog.Accent(game))
                });
                name.Children.Add(new TextBlock { Text = GameInfo.DisplayName(game), Style = (Style)FindResource("RowTitle") });

                var customize = new Button { Content = "Customize", Style = (Style)FindResource("DlgButton"), Margin = new Thickness(8, 0, 14, 0) };
                customize.Click += (_, __) => CustomizeRequested?.Invoke(game);
                var box = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = isCardShown(game), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Show this card" };

                Grid.SetColumn(customize, 1);
                Grid.SetColumn(box, 2);
                row.Children.Add(name);
                row.Children.Add(customize);
                row.Children.Add(box);
                _gameBoxes[game] = box;
                GamesPanel.Children.Add(row);
            }
            MaxHeight = SystemParameters.WorkArea.Height - 40;

            Fill(RefreshCombo, RefreshChoices, settings.RefreshMinutes, 20);
            Fill(StaminaMinutesCombo, StaminaChoices, settings.NotifyStaminaMinutes, 30);
            Fill(DailiesHoursCombo, DailyChoices, settings.NotifyDailiesHours, 2);

            LayoutSeparate.IsChecked = settings.Layout == LayoutMode.Separate;
            LayoutStack.IsChecked = settings.Layout == LayoutMode.Stack;
            LayoutMinimal.IsChecked = settings.Layout == LayoutMode.Minimal;
            DockLeft.IsChecked = settings.MinimalSide == DockSide.Left;
            DockRight.IsChecked = settings.MinimalSide == DockSide.Right;
            _colors = new Dictionary<GameKind, string>(settings.MinimalColors);
            BuildColorRows();
            MinimalPanel.Visibility = LayoutMinimal.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            LayoutMinimal.Checked += (_, __) => MinimalPanel.Visibility = Visibility.Visible;
            SetUpLayoutPreview();
            LayoutMinimal.Unchecked += (_, __) => MinimalPanel.Visibility = Visibility.Collapsed;

            HotkeyBox.IsChecked = settings.HotkeyEnabled;
            _hkMods = settings.HotkeyModifiers;
            _hkKey = settings.HotkeyKey;
            ShortcutBox.Text = HotkeyManager.Describe(_hkMods, _hkKey);
            ShortcutBox.PreviewKeyDown += Shortcut_KeyDown;
            ShortcutBox.GotKeyboardFocus += (_, __) => ShortcutHint.Text = "Press the keys now";
            ShortcutBox.LostKeyboardFocus += (_, __) => ShortcutHint.Text = "Click the box, then press keys";
            ShortcutBox.IsEnabled = HotkeyBox.IsChecked == true;
            HotkeyBox.Checked += (_, __) => ShortcutBox.IsEnabled = true;
            HotkeyBox.Unchecked += (_, __) => ShortcutBox.IsEnabled = false;
            GlassBox.IsChecked = settings.Glass;
            AnimBox.IsChecked = settings.Animations;
            AutoCheckInBox.IsChecked = settings.AutoCheckIn;
            StartupBox.IsChecked = settings.StartWithWindows;
            NotifyStaminaBox.IsChecked = settings.NotifyStamina;
            NotifyDailiesBox.IsChecked = settings.NotifyDailies;

            var v = Assembly.GetExecutingAssembly().GetName().Version;
            VersionText.Text = "Version " + (v == null ? "dev" : v.ToString(3));

            // Apply stays greyed out until something actually changes.
            foreach (var box in _gameBoxes.Values) Watch(box);
            foreach (var t in new System.Windows.Controls.Primitives.ToggleButton[]
                     { LayoutSeparate, LayoutStack, LayoutMinimal, DockLeft, DockRight, GlassBox, AnimBox, AutoCheckInBox, StartupBox,
                       NotifyStaminaBox, NotifyDailiesBox, HotkeyBox })
                Watch(t);
            foreach (var c in new[] { RefreshCombo, StaminaMinutesCombo, DailiesHoursCombo })
                c.SelectionChanged += (_, __) => { ApplyButton.IsEnabled = true; UpdateHints(); };
            UpdateHints();
            SetUpSections();
        }

        private void Watch(System.Windows.Controls.Primitives.ToggleButton t)
        {
            t.Checked += (_, __) => { ApplyButton.IsEnabled = true; UpdateHints(); };
            t.Unchecked += (_, __) => { ApplyButton.IsEnabled = true; UpdateHints(); };
        }

        /// <summary>true = log in, false = log out.</summary>
        public event Action<bool>? AccountActionRequested;

        public event Action<GameKind>? CustomizeRequested;

        public void SetAccount(bool loggedIn, string? ltuid)
        {
            _loggedIn = loggedIn;
            AccountText.Text = loggedIn ? "Logged in · HoYoLAB ID " + (ltuid ?? "?") : "Not logged in";
            AccountButton.Content = loggedIn ? "Log out" : "Log in";
            AccountHint.Text = loggedIn ? "Logged in" : "Not logged in";
        }

        /// <summary>Opens the sections that were open last time and remembers every open/close right away.</summary>
        private void SetUpSections()
        {
            foreach (var ex in new[] { AccountSection, CardsSection, LookSection, BehaviourSection, RemindersSection })
            {
                var tag = (string)ex.Tag;
                ex.IsExpanded = _settings.OpenSettingsSections.Contains(tag);
                ex.Expanded += (_, __) => RememberSection(tag, true);
                ex.Collapsed += (_, __) => RememberSection(tag, false);
            }
        }

        private void RememberSection(string tag, bool open)
        {
            _settings.OpenSettingsSections.Remove(tag);
            if (open) _settings.OpenSettingsSections.Add(tag);
            SettingsStore.Save(_settings); // only stores what's already committed, plus this open/closed state
        }

        // ---------------- layout preview ----------------

        private void SetUpLayoutPreview()
        {
            foreach (var rb in new[] { LayoutSeparate, LayoutStack, LayoutMinimal })
            {
                var me = rb;
                rb.Checked += (_, __) => ShowPreview(me);
                rb.MouseEnter += (_, __) => ShowPreview(me);
                rb.MouseLeave += (_, __) => ShowPreview(CheckedLayout());
            }
            ShowPreview(CheckedLayout());
        }

        private RadioButton CheckedLayout() =>
            LayoutMinimal.IsChecked == true ? LayoutMinimal : LayoutStack.IsChecked == true ? LayoutStack : LayoutSeparate;

        private void ShowPreview(RadioButton layout)
        {
            string file = layout == LayoutMinimal ? "preview-minimal.png" : layout == LayoutStack ? "preview-stack.png" : "preview-separate.png";
            try
            {
                var img = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/" + file));
                img.Freeze();
                LayoutPreview.Source = img;
            }
            catch (Exception)
            {
                LayoutPreview.Source = null;
            }
            LayoutPreviewLabel.Text = layout == CheckedLayout() ? string.Empty : "Preview";
        }

        // ---------------- minimal-mode bar colours ----------------

        private void BuildColorRows()
        {
            BarColorsPanel.Children.Clear();
            foreach (var game in GameInfo.All.Where(GameInfo.HasNotes))
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new TextBlock { Text = GameInfo.DisplayName(game), Style = (Style)FindResource("RowTitle") });

                var swatch = new Border
                {
                    Width = 46, Height = 24, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
                    BorderBrush = (Brush)FindResource("DlgSectionBorder"),
                    Background = new SolidColorBrush(CurrentColor(game))
                };
                var pick = new Button { Style = (Style)FindResource("DlgButton"), MinWidth = 0, Padding = new Thickness(6, 4, 6, 4), Content = swatch, ToolTip = "Change colour" };
                Grid.SetColumn(pick, 1);
                pick.Click += (_, __) => OpenPalette(pick, game, swatch);
                row.Children.Add(pick);
                BarColorsPanel.Children.Add(row);
            }
        }

        private Color CurrentColor(GameKind game)
        {
            if (_colors.TryGetValue(game, out var hex))
            {
                try
                {
                    return (Color)ColorConverter.ConvertFromString(hex);
                }
                catch (FormatException)
                {
                    // fall through to the default
                }
            }
            return ThemeCatalog.Accent(game);
        }

        private void OpenPalette(Button anchor, GameKind game, Border swatch)
        {
            var grid = new WrapPanel { Width = 6 * 30 };
            var popup = new Popup
            {
                PlacementTarget = anchor, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true,
                Child = new Border
                {
                    Background = (Brush)FindResource("DlgSection"), BorderBrush = (Brush)FindResource("DlgSectionBorder"),
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(8), Margin = new Thickness(0, 4, 0, 0),
                    Child = new StackPanel { Children = { grid } }
                }
            };

            void Choose(string? hex)
            {
                if (hex == null) _colors.Remove(game);
                else _colors[game] = hex;
                swatch.Background = new SolidColorBrush(CurrentColor(game));
                ApplyButton.IsEnabled = true;
                popup.IsOpen = false;
            }

            foreach (var hex in Palette)
            {
                var c = (Color)ColorConverter.ConvertFromString(hex);
                var b = new Button
                {
                    Width = 24, Height = 24, Margin = new Thickness(3), Cursor = Cursors.Hand, ToolTip = hex,
                    Template = SwatchTemplate(c)
                };
                b.Click += (_, __) => Choose(hex);
                grid.Children.Add(b);
            }
            var reset = new Button { Content = "Game colour", Style = (Style)FindResource("DlgButton"), Margin = new Thickness(3, 8, 3, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
            reset.Click += (_, __) => Choose(null);
            ((StackPanel)((Border)popup.Child).Child).Children.Add(reset);
            popup.IsOpen = true;
        }

        private static ControlTemplate SwatchTemplate(Color c)
        {
            var t = new ControlTemplate(typeof(Button));
            var dot = new FrameworkElementFactory(typeof(Border));
            dot.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
            dot.SetValue(Border.BackgroundProperty, new SolidColorBrush(c));
            dot.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)));
            dot.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            t.VisualTree = dot;
            return t;
        }

        // ---------------- keyboard shortcut ----------------

        private void Shortcut_KeyDown(object sender, KeyEventArgs e)
        {
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            int mods = 0;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) mods |= HotkeyManager.ModCtrl;
            if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) mods |= HotkeyManager.ModAlt;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) mods |= HotkeyManager.ModShift;
            if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) mods |= HotkeyManager.ModWin;

            bool modifierOnly = key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
                or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;
            if (modifierOnly)
            {
                ShortcutBox.Text = HotkeyManager.Describe(mods, 0) + " + …";
                return;
            }
            if (mods == 0 || mods == HotkeyManager.ModShift)
            {
                ShortcutHint.Text = "Add Ctrl, Alt or Win";
                return;
            }
            _hkMods = mods;
            _hkKey = KeyInterop.VirtualKeyFromKey(key);
            ShortcutBox.Text = HotkeyManager.Describe(_hkMods, _hkKey);
            ShortcutHint.Text = "Saved when you press Apply or Save";
            ApplyButton.IsEnabled = true;
        }

        /// <summary>One-line summary next to each section title, so closed sections still say what they hold.</summary>
        private void UpdateHints()
        {
            int shown = _gameBoxes.Values.Count(b => b.IsChecked == true);
            CardsHint.Text = shown + " of " + _gameBoxes.Count + " shown";
            LookHint.Text = LayoutMinimal.IsChecked == true
                ? "Minimal bars · " + (DockLeft.IsChecked == true ? "left" : "right")
                : (LayoutStack.IsChecked == true ? "Tabbed card" : "Separate cards")
                  + (GlassBox.IsChecked == true ? " · Glass" : string.Empty);
            BehaviourHint.Text = "Every " + RefreshCombo.SelectedItem + " min"
                                 + (AutoCheckInBox.IsChecked == true ? " · Auto check-in" : string.Empty);
            int reminders = (NotifyStaminaBox.IsChecked == true ? 1 : 0) + (NotifyDailiesBox.IsChecked == true ? 1 : 0);
            RemindersHint.Text = reminders == 0 ? "Off" : reminders + " on";
        }

        private static void Fill(ComboBox combo, int[] choices, int current, int fallback)
        {
            foreach (var c in choices) combo.Items.Add(c);
            combo.SelectedItem = Array.IndexOf(choices, current) >= 0 ? current : fallback;
        }

        private void Account_Click(object sender, RoutedEventArgs e)
        {
            if (_loggedIn)
            {
                var answer = MessageBox.Show(this,
                    "Log out? Your HoYoLAB login will be deleted from this PC, including the login window's browser.\n\n" +
                    "This doesn't sign you out on HoYoLAB's servers. To end the session there too (for example if you think " +
                    "someone copied it), log out on hoyolab.com or change your HoYoverse password.",
                    "HoyoWidget", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer != MessageBoxResult.Yes) return;
            }
            AccountActionRequested?.Invoke(!_loggedIn);
        }

        /// <summary>Raised when Apply is clicked (settings already written to AppSettings).</summary>
        public event Action? Applied;

        private void Apply_Click(object sender, RoutedEventArgs e)
        {
            Commit();
            Applied?.Invoke();
            ApplyButton.IsEnabled = false;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            Commit();
            DialogResult = true;
        }

        private void Commit()
        {
            foreach (var kv in _gameBoxes)
            {
                bool want = kv.Value.IsChecked == true;
                if (want != _isCardShown(kv.Key)) _settings.Card(kv.Key).Visible = want;
            }
            if (RefreshCombo.SelectedItem is int minutes) _settings.RefreshMinutes = minutes;
            if (StaminaMinutesCombo.SelectedItem is int sm) _settings.NotifyStaminaMinutes = sm;
            if (DailiesHoursCombo.SelectedItem is int dh) _settings.NotifyDailiesHours = dh;
            _settings.Layout = LayoutMinimal.IsChecked == true ? LayoutMode.Minimal
                             : LayoutStack.IsChecked == true ? LayoutMode.Stack
                             : LayoutMode.Separate;
            _settings.MinimalSide = DockLeft.IsChecked == true ? DockSide.Left : DockSide.Right;
            _settings.MinimalColors = new Dictionary<GameKind, string>(_colors);
            _settings.HotkeyEnabled = HotkeyBox.IsChecked == true;
            _settings.HotkeyModifiers = _hkMods;
            _settings.HotkeyKey = _hkKey;
            _settings.Glass = GlassBox.IsChecked == true;
            _settings.Animations = AnimBox.IsChecked == true;
            _settings.AutoCheckIn = AutoCheckInBox.IsChecked == true;
            _settings.StartWithWindows = StartupBox.IsChecked == true;
            _settings.NotifyStamina = NotifyStaminaBox.IsChecked == true;
            _settings.NotifyDailies = NotifyDailiesBox.IsChecked == true;
        }
    }
}
