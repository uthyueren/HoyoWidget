using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HoyoWidget.Core;
using HoyoWidget.HoyoLab;

namespace HoyoWidget.UI
{
    /// <summary>All games in one card, switched with tabs.</summary>
    public partial class StackWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly Dictionary<GameKind, CardViewModel> _vms;
        private DateTimeOffset _lastManualRefresh = DateTimeOffset.MinValue;

        public StackWindow(AppSettings settings, Dictionary<GameKind, CardViewModel> vms, bool glass)
        {
            InitializeComponent();
            _settings = settings;
            _vms = vms;
            Widget = new DesktopWidget(this, settings.Stack, glass);
            if (glass)
            {
                Frame.Margin = new Thickness(0);
                // Keep the tab pills clear of the window's rounded glass corners/edges.
                Tabs.Margin = new Thickness(10, 9, 10, 6);
                Shadow.Visibility = Visibility.Collapsed;
            }

            View.IsPinned = settings.Stack.Pinned;
            View.DragRequested += e => Widget.BeginDrag(e);
            View.PinClicked += () =>
            {
                Widget.Pinned = View.IsPinned;
                View.IsPinned = Widget.Pinned;
            };
            View.RefreshClicked += OnRefresh;
            View.LoginClicked += () => LoginRequested?.Invoke();
            View.CheckInClicked += () => CheckInRequested?.Invoke(Selected.Game);
            View.VerifyClicked += () => VerifyRequested?.Invoke(Selected.Game);
            View.MenuRequested += v => MenuRequested?.Invoke(this, v);
            Widget.LayoutChanged += () => LayoutChanged?.Invoke();
            Tabs.MouseLeftButtonDown += (_, e) => Widget.BeginDrag(e);
        }

        public DesktopWidget Widget { get; }
        public CardViewModel Selected { get; private set; } = null!;

        public event Action? LoginRequested;
        public event Action<GameKind>? RefreshRequested;
        public event Action<GameKind>? CheckInRequested;
        public event Action<GameKind>? VerifyRequested;
        public event Action<StackWindow, CardView>? MenuRequested;
        public event Action? LayoutChanged;

        /// <summary>Rebuilds the tab list from the games that should be shown.</summary>
        public void SetTabs(IEnumerable<GameKind> games)
        {
            var wanted = games.ToList();
            if (Tabs.ItemsSource is List<TabItemModel> current && current.Select(t => t.Game).SequenceEqual(wanted)
                && Selected != null)
            {
                return; // unchanged: keep the current tab and its animations
            }
            var list = wanted.Select(g => new TabItemModel(_vms[g])).ToList();
            if (list.Count == 0) list.Add(new TabItemModel(_vms[GameInfo.All[0]]));
            var pick = list.FirstOrDefault(t => t.Game == _settings.StackTab) ?? list[0];
            foreach (var t in list) t.IsSelectedTab = t.Game == pick.Game;
            Tabs.ItemsSource = list;
            Tabs.Visibility = list.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            Select(pick.Game);
        }

        public void Select(GameKind game)
        {
            Selected = _vms[game];
            Selected.Size = _settings.Stack.Size;
            View.DataContext = Selected;
            _settings.StackTab = game;
            if (Tabs.ItemsSource is List<TabItemModel> tabs)
            {
                foreach (var t in tabs) t.IsSelectedTab = t.Game == game;
                Tabs.Items.Refresh();
            }
        }

        public void SetPinned(bool pinned)
        {
            Widget.Pinned = pinned;
            View.IsPinned = pinned;
        }

        public void ApplySize()
        {
            foreach (var vm in _vms.Values) vm.Size = _settings.Stack.Size;
        }

        public void OnRefresh()
        {
            var now = DateTimeOffset.Now;
            if (now - _lastManualRefresh < TimeSpan.FromSeconds(60))
            {
                Selected.ShowActionMessage("Please wait a minute between refreshes.");
                return;
            }
            _lastManualRefresh = now;
            RefreshRequested?.Invoke(Selected.Game);
        }

        private void Tab_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Tag is GameKind g)
            {
                Select(g);
                LayoutChanged?.Invoke();
            }
        }

        /// <summary>Tab data: the card's view model plus selection state.</summary>
        public sealed class TabItemModel
        {
            public TabItemModel(CardViewModel vm) => Vm = vm;

            public CardViewModel Vm { get; }
            public GameKind Game => Vm.Game;
            public string ShortTitle => Vm.ShortTitle;
            public System.Windows.Media.Brush AccentBrush => Vm.AccentBrush;
            public System.Windows.Media.Brush AccentSoftBrush => Vm.AccentSoftBrush;
            public bool IsSelectedTab { get; set; }
        }
    }
}
