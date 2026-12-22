using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using HoyoWidget.Core;

namespace HoyoWidget.UI
{
    /// <summary>
    /// Shared desktop-widget behaviour for CardWindow and StackWindow: no taskbar/Alt+Tab entry,
    /// stays at desktop level, optional glass, drag to move, pin, saved position, fade-in.
    /// </summary>
    public sealed class DesktopWidget
    {
        private readonly Window _w;
        private readonly CardSettings _pos;
        private readonly bool _glass;

        public DesktopWidget(Window window, CardSettings position, bool glass)
        {
            _w = window;
            _pos = position;
            _glass = glass;
            NativeMethods.PrepareWindow(window, glass);

            window.SourceInitialized += (_, __) =>
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                NativeMethods.MakeToolWindow(hwnd);
                if (_glass) NativeMethods.EnableGlass(hwnd);
                NativeMethods.SendToBottom(hwnd);
            };
            window.Activated += (_, __) =>
            {
                if (!IsRaised) NativeMethods.SendToBottom(new WindowInteropHelper(window).Handle);
            };
            window.IsVisibleChanged += (_, e) =>
            {
                if (!(bool)e.NewValue) return;
                if (CardView.AnimationsEnabled)
                {
                    window.Opacity = 0;
                    window.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(350)));
                }
            };
        }

        public event Action? LayoutChanged;

        /// <summary>True while the card is shown in front of everything (tray double-click).</summary>
        public bool IsRaised { get; private set; }

        /// <summary>Shows the card in front of every other window until <see cref="Lower"/>.</summary>
        public void Raise()
        {
            if (!_w.IsVisible) return;
            IsRaised = true;
            NativeMethods.BringToFront(new WindowInteropHelper(_w).Handle);
        }

        /// <summary>Sends the card back to desktop level.</summary>
        public void Lower()
        {
            if (!IsRaised) return;
            IsRaised = false;
            NativeMethods.ReturnToDesktop(new WindowInteropHelper(_w).Handle);
        }

        public bool Pinned
        {
            get => _pos.Pinned;
            set
            {
                _pos.Pinned = value;
                Save();
            }
        }

        /// <summary>Places the window at its saved position, or a default if that is off-screen.</summary>
        public void PlaceAt(double defaultLeft, double defaultTop)
        {
            double left = _pos.Left ?? defaultLeft;
            double top = _pos.Top ?? defaultTop;
            var vsLeft = SystemParameters.VirtualScreenLeft;
            var vsTop = SystemParameters.VirtualScreenTop;
            var vsRight = vsLeft + SystemParameters.VirtualScreenWidth;
            var vsBottom = vsTop + SystemParameters.VirtualScreenHeight;
            if (left < vsLeft - 120 || left > vsRight - 60 || top < vsTop - 10 || top > vsBottom - 40)
            {
                left = defaultLeft;
                top = defaultTop;
            }
            _w.Left = left;
            _w.Top = top;
        }

        public void BeginDrag(MouseButtonEventArgs e)
        {
            if (_pos.Pinned || e.ButtonState != MouseButtonState.Pressed) return;
            try
            {
                _w.DragMove();
            }
            catch (InvalidOperationException)
            {
                return;
            }
            Save();
            if (!IsRaised) NativeMethods.SendToBottom(new WindowInteropHelper(_w).Handle);
        }

        private void Save()
        {
            _pos.Left = _w.Left;
            _pos.Top = _w.Top;
            LayoutChanged?.Invoke();
        }
    }
}
