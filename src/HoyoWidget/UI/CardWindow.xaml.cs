using System;
using System.Windows;
using HoyoWidget.Core;
using HoyoWidget.HoyoLab;

namespace HoyoWidget.UI
{
    /// <summary>One game's card on the desktop.</summary>
    public partial class CardWindow : Window
    {
        private readonly CardSettings _card;
        private DateTimeOffset _lastManualRefresh = DateTimeOffset.MinValue;

        public CardWindow(CardViewModel vm, CardSettings card, bool glass)
        {
            InitializeComponent();
            _card = card;
            ViewModel = vm;
            Widget = new DesktopWidget(this, card, glass);
            if (glass)
            {
                Frame.Margin = new Thickness(0);
                Shadow.Visibility = Visibility.Collapsed;
            }

            vm.Size = card.Size;
            View.DataContext = vm;
            View.IsPinned = card.Pinned;
            View.DragRequested += e => Widget.BeginDrag(e);
            View.PinClicked += () =>
            {
                Widget.Pinned = View.IsPinned;
                View.IsPinned = Widget.Pinned; // refresh icon
            };
            View.RefreshClicked += OnRefresh;
            View.LoginClicked += () => LoginRequested?.Invoke();
            View.CheckInClicked += () => CheckInRequested?.Invoke(Game);
            View.VerifyClicked += () => VerifyRequested?.Invoke(Game);
            View.MenuRequested += v => MenuRequested?.Invoke(this, v);
            Widget.LayoutChanged += () => LayoutChanged?.Invoke();
        }

        public CardViewModel ViewModel { get; }
        public DesktopWidget Widget { get; }
        public GameKind Game => ViewModel.Game;

        public event Action? LoginRequested;
        public event Action<GameKind>? RefreshRequested;
        public event Action<GameKind>? CheckInRequested;
        public event Action<GameKind>? VerifyRequested;
        public event Action<CardWindow, CardView>? MenuRequested;
        public event Action? LayoutChanged;

        public void SetPinned(bool pinned)
        {
            Widget.Pinned = pinned;
            View.IsPinned = pinned;
        }

        public void ApplySize() => ViewModel.Size = _card.Size;

        public void OnRefresh()
        {
            var now = DateTimeOffset.Now;
            if (now - _lastManualRefresh < TimeSpan.FromSeconds(60))
            {
                ViewModel.ShowActionMessage("Please wait a minute between refreshes.");
                return;
            }
            _lastManualRefresh = now;
            RefreshRequested?.Invoke(Game);
        }
    }
}
