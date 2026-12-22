using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using HoyoWidget.Core;
using HoyoWidget.HoyoLab;
using HoyoWidget.UI;

namespace HoyoWidget
{
    public partial class App : Application
    {
        private readonly Dictionary<GameKind, CardViewModel> _vms = new Dictionary<GameKind, CardViewModel>();
        private readonly Dictionary<GameKind, CardWindow> _cards = new Dictionary<GameKind, CardWindow>();
        private readonly Dictionary<GameKind, string> _appliedArt = new Dictionary<GameKind, string>();
        private StackWindow? _stack;
        private MinimalWindow? _minimal;
        private CardPopupWindow? _popup;     // minimal mode: a game's full card, opened from its bar
        private readonly Dictionary<GameKind, string> _iconUrls = new Dictionary<GameKind, string>();
        private bool _minimalHidden;   // hidden with the shortcut / tray double-click
        private HotkeyManager? _hotkey;
        private AppSettings _settings = new AppSettings();
        private DataService? _data;
        private NotificationService? _notifier;
        private TrayIcon? _tray;
        private DispatcherTimer? _updateTimer;
        private DispatcherTimer? _ticker;
        private SettingsWindow? _settingsWindow;
        private bool _loginOpen;
        private int _tickCount;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += (_, args) =>
            {
                // Keep the widget alive; a broken card is better than a vanished app.
                LogError(args.Exception);
                args.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (_, args) => LogError(args.ExceptionObject as Exception);

            _settings = SettingsStore.Load();
            if (!_settings.FirstRunDone)
            {
                _settings.FirstRunDone = true;
                StartupManager.SetEnabled(_settings.StartWithWindows);
                SettingsStore.Save(_settings);
            }
            else if (_settings.StartWithWindows)
            {
                StartupManager.SetEnabled(true); // refresh path after updates/moves
            }
            CardView.AnimationsEnabled = _settings.Animations;

            foreach (var g in GameInfo.All) _vms[g] = new CardViewModel(g);

            _data = new DataService(_settings);
            _data.Changed += OnDataChanged;
            _data.SetCookie(CredentialStore.Load());

            BuildWindows();

            var iconStream = GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))?.Stream;
            _tray = new TrayIcon(iconStream != null ? new System.Drawing.Icon(iconStream) : System.Drawing.SystemIcons.Application);
            _tray.SettingsRequested += ShowSettings;
            _tray.ShowCardsRequested += RaiseCards;
            // Clicking any other app sends raised cards back behind everything.
            Deactivated += (_, __) => LowerCards();
            _tray.ExitRequested += ExitApp;
            _tray.RestartToUpdateRequested += RestartToUpdate;
            UpdateService.UpdateReady += v =>
            {
                _tray?.ShowUpdateReady(v);
                _tray?.ShowNotification("HoyoWidget update ready",
                    "Version " + v + " is downloaded. Right-click the tray icon → Restart to update, or it installs the next time HoyoWidget closes.");
            };
            // Windows signing out / shutting down: install a downloaded update after we close.
            SessionEnding += (_, __) => UpdateService.ApplyOnExit();

            _hotkey = new HotkeyManager();
            _hotkey.Pressed += RaiseCards;
            ApplyHotkey();

            _notifier = new NotificationService(_settings, g => _data.State(g));
            _notifier.Notify += (title, msg) => _tray?.ShowNotification(title, msg);

            _ticker = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _ticker.Tick += (_, __) =>
            {
                var now = DateTimeOffset.Now;
                foreach (var vm in _vms.Values) vm.Tick(now);
                if (++_tickCount % 30 == 0) _notifier.Check(now);
                if (_tickCount % 60 == 0) UpdateTrayTooltip();
            };
            _ticker.Start();

            _data.Start();
            _ = UpdateService.CheckAndStageAsync();
            _updateTimer = new DispatcherTimer(UpdateService.CheckInterval, DispatcherPriority.Background,
                (_, __) => _ = UpdateService.CheckAndStageAsync(), Dispatcher);
            _updateTimer.Start();
        }

        // ================= windows =================

        private void BuildWindows()
        {
            foreach (var c in _cards.Values) c.Close();
            _cards.Clear();
            _stack?.Close();
            _stack = null;
            _popup?.Close();
            _minimal?.Close();
            _minimal = null;
            _minimalHidden = false;
            _iconUrls.Clear();

            bool glass = _settings.Glass;
            if (_settings.Layout == LayoutMode.Minimal)
            {
                var bars = new MinimalWindow(_settings, _vms);
                bars.RefreshRequested += () => _ = _data!.RefreshAllAsync();
                bars.SettingsRequested += ShowSettings;
                bars.LoginRequested += ShowLogin;
                bars.BarClicked += ShowPopupCard;
                bars.LayoutChanged += () => SettingsStore.Save(_settings);
                _minimal = bars;
            }
            else if (_settings.Layout == LayoutMode.Stack)
            {
                var stack = new StackWindow(_settings, _vms, glass);
                stack.LoginRequested += ShowLogin;
                stack.RefreshRequested += g => _ = _data!.RefreshGameAsync(g);
                stack.CheckInRequested += CheckIn;
                stack.VerifyRequested += ShowVerify;
                stack.MenuRequested += (w, v) => ShowCardMenu(v, w.Selected.Game, true);
                stack.LayoutChanged += () => SettingsStore.Save(_settings);
                var area = SystemParameters.WorkArea;
                stack.Widget.PlaceAt(area.Right - 340, area.Top + 16);
                _stack = stack;
            }
            else
            {
                var area = SystemParameters.WorkArea;
                int slot = 0;
                foreach (var game in GameInfo.All)
                {
                    var card = new CardWindow(_vms[game], _settings.Card(game), glass);
                    card.LoginRequested += ShowLogin;
                    card.RefreshRequested += g => _ = _data!.RefreshGameAsync(g);
                    card.CheckInRequested += CheckIn;
                    card.VerifyRequested += ShowVerify;
                    card.MenuRequested += (w, v) => ShowCardMenu(v, w.Game, false);
                    card.LayoutChanged += () => SettingsStore.Save(_settings);
                    card.Widget.PlaceAt(area.Right - 340, area.Top + 16 + slot * 270);
                    slot++;
                    _cards[game] = card;
                }
            }
            foreach (var g in GameInfo.All) _ = ApplyAppearanceAsync(g);
            RefreshAllCards();
            _ = LoadMinimalIconsAsync();
        }

        private bool IsCardShown(GameKind game)
        {
            var explicitChoice = _settings.Card(game).Visible;
            if (explicitChoice.HasValue) return explicitChoice.Value;
            if (_data == null || !_data.IsLoggedIn || !_data.AccountsKnown)
            {
                // Before we know the account: show one card so the login button is reachable.
                return game == GameInfo.All[0];
            }
            return _data.State(game).Account != null;
        }

        private void ApplyVisibility()
        {
            if (_minimal != null)
            {
                _minimal.SetGames(GameInfo.All.Where(IsCardShown));
                if (!_minimalHidden && !_minimal.IsVisible) _minimal.Show();
                return;
            }
            if (_stack != null)
            {
                _stack.SetTabs(GameInfo.All.Where(IsCardShown));
                if (!_stack.IsVisible) _stack.Show();
                return;
            }
            foreach (var kv in _cards)
            {
                bool show = IsCardShown(kv.Key);
                if (show && !kv.Value.IsVisible) kv.Value.Show();
                else if (!show && kv.Value.IsVisible) kv.Value.Hide();
            }
        }

        private void OnDataChanged(GameKind? game)
        {
            if (game.HasValue) RefreshCard(game.Value);
            else RefreshAllCards();
            UpdateTrayTooltip();

            WriteArtList();
            RememberArtUrls();
            _ = LoadMinimalIconsAsync();

            // New card art URL from HoYoLAB? Reload backgrounds that use it.
            foreach (var g in GameInfo.All)
            {
                if (_settings.Card(g).Background != BackgroundKind.HoyoLabArt) continue;
                var url = ArtUrlFor(_settings.Card(g).ArtFrom ?? g);
                if (!_appliedArt.TryGetValue(g, out var applied) || applied != url) _ = ApplyAppearanceAsync(g);
            }
        }

        private void RefreshAllCards()
        {
            foreach (var g in GameInfo.All) RefreshCard(g);
            ApplyVisibility();
        }

        private void RefreshCard(GameKind game)
        {
            if (_data == null || !_vms.ContainsKey(game)) return;
            _vms[game].Update(_data.State(game), _data.IsLoggedIn, _data.SessionExpired, _data.AccountsKnown,
                _settings.ClampedRefreshMinutes);
        }

        /// <summary>Art URL for a game: from the latest HoYoLAB data, or the last one we saw.</summary>
        private string ArtUrlFor(GameKind g)
        {
            var live = _vms[g].ArtUrl;
            if (!string.IsNullOrEmpty(live)) return live!;
            return _settings.ArtUrls.TryGetValue(g, out var saved) ? saved : string.Empty;
        }

        private void RememberArtUrls()
        {
            bool changed = false;
            foreach (var g in GameInfo.All)
            {
                var live = _vms[g].ArtUrl;
                if (string.IsNullOrEmpty(live)) continue;
                if (!_settings.ArtUrls.TryGetValue(g, out var old) || old != live)
                {
                    _settings.ArtUrls[g] = live!;
                    changed = true;
                }
            }
            if (changed) SettingsStore.Save(_settings);
        }

        /// <summary>Writes which games have card art (art-urls.txt in the data folder) to help diagnose art problems.</summary>
        private void WriteArtList()
        {
            if (_data?.AccountsKnown != true) return;
            try
            {
                var lines = GameInfo.All.Select(g => g + ": " + (_data.State(g).Account == null ? "(no character)"
                    : string.IsNullOrEmpty(_vms[g].ArtUrl) ? "(no art)" : _vms[g].ArtUrl));
                System.IO.File.WriteAllLines(System.IO.Path.Combine(AppPaths.DataDir, "art-urls.txt"), lines);
            }
            catch (Exception)
            {
                // diagnostics only
            }
        }

        // ================= appearance =================

        private async Task ApplyAppearanceAsync(GameKind game)
        {
            var cs = _settings.Card(game);
            var vm = _vms[game];
            ImageSource? img = null;
            if (cs.Background == BackgroundKind.CustomImage)
            {
                img = ImageLoader.LoadFile(cs.CustomImagePath);
            }
            else if (cs.Background == BackgroundKind.HoyoLabArt)
            {
                var url = ArtUrlFor(cs.ArtFrom ?? game);
                _appliedArt[game] = url;
                vm.ApplyAppearance(cs, null, _settings.Glass); // theme while downloading
                if (url.Length == 0)
                {
                    if (_data?.AccountsKnown == true)
                        vm.ShowActionMessage("HoYoLAB has no card art for " + GameInfo.DisplayName(cs.ArtFrom ?? game) +
                                             ". Pick another game's art in Customize.");
                    return;
                }
                img = await ImageLoader.LoadArtAsync(url);
                if (_settings.Card(game).Background != BackgroundKind.HoyoLabArt) return; // changed meanwhile
                if (img == null && url.Length > 0)
                    vm.ShowActionMessage("HoYoLAB art: " + (ImageLoader.LastError(url) ?? "couldn't load"));
            }
            vm.ApplyAppearance(cs, img, _settings.Glass);
            vm.Size = _stack != null ? _settings.Stack.Size
                    : _minimal != null && cs.Size == CardSize.Small ? CardSize.Medium   // the card opened from a bar is the "big" view
                    : cs.Size;
        }

        private void ShowAppearance(GameKind game, Window? owner)
        {
            bool stackMode = _stack != null;
            var sizeTarget = stackMode ? _settings.Stack : _settings.Card(game);
            var artUrls = GameInfo.All
                .Where(g => !string.IsNullOrEmpty(ArtUrlFor(g)))
                .ToDictionary(g => g, ArtUrlFor);
            var win = new AppearanceWindow(game, _settings.Card(game), sizeTarget, stackMode, artUrls, () =>
            {
                _ = ApplyAppearanceAsync(game);
                if (stackMode) _stack?.ApplySize();
                SettingsStore.Save(_settings);
            }, _settings.OpenCustomizeSections, () => SettingsStore.Save(_settings));
            if (owner != null && owner.IsVisible) win.Owner = owner;
            win.ShowDialog();
            SettingsStore.Save(_settings);
        }

        private void ShowCardMenu(FrameworkElement target, GameKind game, bool stackMode)
        {
            var sizeTarget = stackMode ? _settings.Stack : _settings.Card(game);
            var menu = new ContextMenu { PlacementTarget = target };

            var size = new MenuItem { Header = "Size" };
            foreach (CardSize s in Enum.GetValues(typeof(CardSize)))
            {
                var item = new MenuItem { Header = s.ToString(), IsCheckable = true, IsChecked = sizeTarget.Size == s };
                item.Click += (_, __) =>
                {
                    sizeTarget.Size = s;
                    if (stackMode) _stack?.ApplySize();
                    else _vms[game].Size = s;
                    SettingsStore.Save(_settings);
                };
                size.Items.Add(item);
            }
            menu.Items.Add(size);

            var appearance = new MenuItem { Header = "Customize look…" };
            appearance.Click += (_, __) => ShowAppearance(game, null);
            menu.Items.Add(appearance);

            var refresh = new MenuItem { Header = "Refresh now" };
            refresh.Click += (_, __) =>
            {
                if (stackMode) _stack?.OnRefresh();
                else if (_cards.TryGetValue(game, out var c)) c.OnRefresh();
            };
            menu.Items.Add(refresh);

            var pinned = stackMode ? _settings.Stack.Pinned : _settings.Card(game).Pinned;
            var pin = new MenuItem { Header = pinned ? "Unpin" : "Pin in place" };
            pin.Click += (_, __) =>
            {
                if (stackMode) _stack?.SetPinned(!pinned);
                else if (_cards.TryGetValue(game, out var c)) c.SetPinned(!pinned);
                SettingsStore.Save(_settings);
            };
            menu.Items.Add(pin);

            var hide = new MenuItem { Header = stackMode ? "Hide this game's tab" : "Hide this card" };
            hide.Click += (_, __) =>
            {
                _settings.Card(game).Visible = false;
                SettingsStore.Save(_settings);
                ApplyVisibility();
            };
            menu.Items.Add(hide);

            menu.Items.Add(new Separator());
            var settings = new MenuItem { Header = "Settings…" };
            settings.Click += (_, __) => ShowSettings();
            menu.Items.Add(settings);

            menu.IsOpen = true;
        }

        // ================= actions =================

        private async void CheckIn(GameKind g)
        {
            var err = await _data!.CheckInAsync(g);
            if (err != null) _vms[g].ShowActionMessage(err);
        }

        private void ShowLogin() => ShowLogin(null);

        private void ShowLogin(Window? owner)
        {
            if (_loginOpen || _data == null) return;
            _loginOpen = true;
            try
            {
                var login = new LoginWindow();
                if (owner != null) login.Owner = owner;
                if (login.ShowDialog() == true && login.CookieString != null)
                {
                    CredentialStore.Save(login.CookieString);
                    _data.SetCookie(login.CookieString);
                    _data.Start();
                }
            }
            finally
            {
                _loginOpen = false;
            }
        }

        private async void Logout()
        {
            CredentialStore.Clear();
            _data?.SetCookie(null);
            await LoginBrowserCleaner.ClearAsync(); // no copy of the session left in the login browser
        }

        private void ShowSettings()
        {
            if (_data == null) return;
            if (_settingsWindow != null)
            {
                DialogChrome.BringToFront(_settingsWindow);
                return;
            }

            var before = Snapshot();

            var win = new SettingsWindow(_settings, _data.IsLoggedIn && !_data.SessionExpired, _data.Ltuid, IsCardShown);
            win.AccountActionRequested += login =>
            {
                if (login) ShowLogin(win);
                else Logout();
                win.SetAccount(_data.IsLoggedIn && !_data.SessionExpired, _data.Ltuid);
            };
            win.CustomizeRequested += g => ShowAppearance(g, win);
            win.Applied += () =>
            {
                ApplySettingsChanges(before);
                before = Snapshot();
            };
            _settingsWindow = win;
            try
            {
                if (win.ShowDialog() == true) ApplySettingsChanges(before);
            }
            finally
            {
                _settingsWindow = null;
            }
        }

        private (int Minutes, bool Auto, LayoutMode Layout, bool Glass) Snapshot() =>
            (_settings.ClampedRefreshMinutes, _settings.AutoCheckIn, _settings.Layout, _settings.Glass);

        private void ApplySettingsChanges((int Minutes, bool Auto, LayoutMode Layout, bool Glass) before)
        {
            StartupManager.SetEnabled(_settings.StartWithWindows);
            CardView.AnimationsEnabled = _settings.Animations;
            SettingsStore.Save(_settings);
            if (before.Layout != _settings.Layout || before.Glass != _settings.Glass) BuildWindows();
            else ApplyVisibility();
            _minimal?.ApplySettings();
            ApplyHotkey();
            if (before.Minutes != _settings.ClampedRefreshMinutes || (!before.Auto && _settings.AutoCheckIn))
            {
                _data?.Start(); // restart loop with the new interval / run auto check-in now
            }
        }

        private IEnumerable<DesktopWidget> VisibleWidgets()
        {
            if (_stack != null)
            {
                if (_stack.IsVisible) yield return _stack.Widget;
                yield break;
            }
            foreach (var c in _cards.Values)
                if (c.IsVisible) yield return c.Widget;
        }

        /// <summary>
        /// Tray double-click: brings every visible card in front of all windows until the user
        /// clicks another app. With no cards showing, opens Settings instead.
        /// </summary>
        private void RaiseCards()
        {
            if (_minimal != null)
            {
                // Minimal bars are always on top already: the shortcut hides / shows them instead.
                _minimalHidden = _minimal.IsVisible;
                if (_minimalHidden)
                {
                    _popup?.Close();   // an open card goes away with the bars
                    _minimal.Hide();
                }
                else ApplyVisibility();
                return;
            }
            var widgets = VisibleWidgets().ToList();
            if (widgets.Count == 0)
            {
                ShowSettings();
                return;
            }
            foreach (var w in widgets) w.Raise();

            // Activate one card so a click anywhere else counts as "clicking away" (Deactivated).
            Window first = _stack != null ? _stack : _cards.Values.First(c => c.IsVisible);
            first.Activate();

            // Windows can refuse to give us focus. Then watch the foreground window instead:
            // as soon as the user switches to something else, lower the cards.
            _raisedOver = NativeMethods.GetForegroundWindow();
            _raiseWatch ??= new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Background, (_, __) => WatchRaised(), Dispatcher);
            _raiseWatch.Start();
        }

        private IntPtr _raisedOver;
        private DispatcherTimer? _raiseWatch;

        private void WatchRaised()
        {
            if (Windows.OfType<Window>().Any(w => w.IsActive))
            {
                _raiseWatch?.Stop(); // we have focus: Deactivated will lower the cards
                return;
            }
            if (NativeMethods.GetForegroundWindow() != _raisedOver) LowerCards();
        }

        private void LowerCards()
        {
            _raiseWatch?.Stop();
            foreach (var w in VisibleWidgets()) w.Lower();
        }

        private void ExitApp()
        {
            SettingsStore.Save(_settings);
            UpdateService.ApplyOnExit();
            _ticker?.Stop();
            _hotkey?.Dispose();
            _tray?.Dispose();
            _data?.Dispose();
            foreach (var c in _cards.Values.ToList()) c.Close();
            _stack?.Close();
            _popup?.Close();
            _minimal?.Close();
            Shutdown();
        }

        private void RestartToUpdate()
        {
            SettingsStore.Save(_settings);
            _hotkey?.Dispose();
            _tray?.Dispose();
            try
            {
                UpdateService.RestartToUpdate(); // closes this copy and starts the new version
            }
            catch (Exception ex)
            {
                LogError(ex);
                ExitApp();
            }
        }

        /// <summary>Registers the keyboard shortcut from Settings. Returns false if another app already uses it.</summary>
        private bool ApplyHotkey()
        {
            if (_hotkey == null) return false;
            if (!_settings.HotkeyEnabled)
            {
                _hotkey.Unregister();
                return true;
            }
            bool ok = _hotkey.Register(_settings.HotkeyModifiers, _settings.HotkeyKey);
            if (!ok)
                _tray?.ShowNotification("Shortcut unavailable",
                    HotkeyManager.Describe(_settings.HotkeyModifiers, _settings.HotkeyKey) + " is already used by another app. Pick another one in Settings.");
            return ok;
        }

        /// <summary>Hovering the tray icon shows each game's stamina.</summary>
        private void UpdateTrayTooltip()
        {
            if (_tray == null || _data == null) return;
            if (!_data.IsLoggedIn)
            {
                _tray.SetTooltip("HoyoWidget · not logged in");
                return;
            }
            var lines = new List<string> { "HoyoWidget" };
            foreach (var g in GameInfo.All.Where(GameInfo.HasNotes))
            {
                var vm = _vms[g];
                if (_data.State(g).Account == null || vm.StaminaMax <= 0) continue;
                string name = g switch { GameKind.Genshin => "Genshin", GameKind.StarRail => "Star Rail", GameKind.Zzz => "ZZZ", _ => GameInfo.DisplayName(g) };
                lines.Add(name + " " + vm.StaminaCurrent + "/" + vm.StaminaMax + (vm.IsFull ? " · FULL" : " · full " + vm.FullAtShort));
            }
            _tray.SetTooltip(string.Join("\n", lines));
        }

        /// <summary>Minimal mode: the game icons above the bars, from the account data HoYoLAB sends.</summary>
        private async Task LoadMinimalIconsAsync()
        {
            if (_minimal == null || _data == null) return;
            foreach (var g in GameInfo.All)
            {
                var url = _data.State(g).Account?.Logo;
                if (string.IsNullOrEmpty(url)) continue;
                if (_iconUrls.TryGetValue(g, out var had) && had == url) continue;
                _iconUrls[g] = url!;
                var icon = await ImageLoader.LoadArtAsync(url, decodeWidth: 64);
                _minimal?.SetIcon(g, icon);
            }
        }

        /// <summary>Minimal mode: clicking a game's box opens its full card beside the bars (again = close).</summary>
        private void ShowPopupCard(GameKind game)
        {
            if (_minimal == null || _data == null) return;
            var open = _popup;
            open?.Close();
            if (open != null && open.Game == game) return;

            var popup = new CardPopupWindow(_vms[game]);
            popup.View.RefreshClicked += () => _ = _data.RefreshGameAsync(game);
            popup.View.LoginClicked += ShowLogin;
            popup.View.CheckInClicked += () => CheckIn(game);
            popup.View.VerifyClicked += () => ShowVerify(game);
            popup.View.MenuRequested += v => ShowCardMenu(v, game, false);
            popup.Closed += (_, __) => { if (_popup == popup) _popup = null; };
            _popup = popup;
            popup.Show();

            var box = _minimal.BoxBounds(game) ?? new Rect(_minimal.Left, _minimal.Top, _minimal.ActualWidth, 0);
            popup.PlaceBeside(box, _minimal.Side, _minimal.CurrentWorkArea());
        }

        /// <summary>HoYoLAB asked for a captcha: open its page so the player can complete it, then refresh.</summary>
        private void ShowVerify(GameKind game)
        {
            var cookie = CredentialStore.Load();
            if (_data == null || string.IsNullOrEmpty(cookie)) return;
            var target = _data.State(game).Verify;
            if (target == VerifyTarget.None) target = VerifyTarget.BattleChronicle;
            var win = new VerifyWindow(game, target, cookie!);
            win.Closed += (_, __) => _ = _data.RefreshGameAsync(game);
            win.Show();
            win.Activate();
        }

        /// <summary>Appends to %AppData%\\HoyoWidget\\error.log (and next to the exe for dev builds).</summary>
        public static void LogError(Exception? ex)
        {
            if (ex == null) return;
            var text = "=== " + DateTimeOffset.Now.ToString("u") + " ===" + Environment.NewLine + ex + Environment.NewLine;
            foreach (var dir in new[] { AppPaths.DataDir, AppContext.BaseDirectory })
            {
                try
                {
                    System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "error.log"), text);
                }
                catch (Exception)
                {
                    // best effort
                }
            }
        }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            SettingsStore.Save(_settings);
            _tray?.Dispose();
            base.OnSessionEnding(e);
        }
    }
}
