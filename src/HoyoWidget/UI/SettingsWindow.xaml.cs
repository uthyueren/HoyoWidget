using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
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
                     { LayoutSeparate, LayoutStack, GlassBox, AnimBox, AutoCheckInBox, StartupBox, NotifyStaminaBox, NotifyDailiesBox })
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

        /// <summary>One-line summary next to each section title, so closed sections still say what they hold.</summary>
        private void UpdateHints()
        {
            int shown = _gameBoxes.Values.Count(b => b.IsChecked == true);
            CardsHint.Text = shown + " of " + _gameBoxes.Count + " shown";
            LookHint.Text = (LayoutStack.IsChecked == true ? "Tabbed card" : "Separate cards")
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
            _settings.Layout = LayoutStack.IsChecked == true ? LayoutMode.Stack : LayoutMode.Separate;
            _settings.Glass = GlassBox.IsChecked == true;
            _settings.Animations = AnimBox.IsChecked == true;
            _settings.AutoCheckIn = AutoCheckInBox.IsChecked == true;
            _settings.StartWithWindows = StartupBox.IsChecked == true;
            _settings.NotifyStamina = NotifyStaminaBox.IsChecked == true;
            _settings.NotifyDailies = NotifyDailiesBox.IsChecked == true;
        }
    }
}
