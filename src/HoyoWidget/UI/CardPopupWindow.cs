using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using HoyoWidget.Core;
using HoyoWidget.HoyoLab;

namespace HoyoWidget.UI
{
    /// <summary>
    /// Minimal mode: a game's full card, opened by clicking its bar. It floats on top next to the
    /// bars; the minimize button (or clicking the same bar again) closes it.
    /// </summary>
    public sealed class CardPopupWindow : Window
    {
        public CardPopupWindow(CardViewModel vm)
        {
            ViewModel = vm;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            UseLayoutRounding = true;
            Title = "HoyoWidget card";

            View = new CardView { DataContext = vm, PopupMode = true };
            var shadow = new Border
            {
                Margin = new Thickness(2, 5, 2, -3),
                CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)),
                IsHitTestVisible = false,
                Effect = new BlurEffect { Radius = 14 }
            };
            Content = new Grid { Margin = new Thickness(12), Children = { shadow, View } };

            SourceInitialized += (_, __) => NativeMethods.MakeToolWindow(new WindowInteropHelper(this).Handle);
            View.MinimizeClicked += Close;
            View.DragRequested += e =>
            {
                try
                {
                    DragMove();
                }
                catch (InvalidOperationException)
                {
                    // mouse already released
                }
            };
        }

        public CardViewModel ViewModel { get; }
        public CardView View { get; }
        public GameKind Game => ViewModel.Game;

        /// <summary>Places the card beside the bars, lined up with the clicked box and kept on screen.</summary>
        public void PlaceBeside(Rect box, DockSide side, Rect workArea)
        {
            UpdateLayout();
            double w = ActualWidth, h = ActualHeight;
            double left = side == DockSide.Right ? box.Left - w + 4 : box.Right - 4;
            double top = Math.Clamp(box.Top - 12, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - h));
            Left = Math.Clamp(left, workArea.Left, Math.Max(workArea.Left, workArea.Right - w));
            Top = top;
        }
    }
}
