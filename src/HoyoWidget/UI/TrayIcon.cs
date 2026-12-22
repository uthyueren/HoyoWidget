using System;
using System.Drawing;
using Forms = System.Windows.Forms;

namespace HoyoWidget.UI
{
    /// <summary>Tray icon: shows the app is running. Menu = Settings, Exit. Double-click = show the cards in front.</summary>
    public sealed class TrayIcon : IDisposable
    {
        private readonly Forms.NotifyIcon _icon;

        public TrayIcon(Icon icon)
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Settings", null, (_, __) => SettingsRequested?.Invoke());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Exit", null, (_, __) => ExitRequested?.Invoke());

            _icon = new Forms.NotifyIcon
            {
                Icon = icon,
                Text = "HoyoWidget",
                ContextMenuStrip = menu,
                Visible = true
            };
            _icon.DoubleClick += (_, __) => ShowCardsRequested?.Invoke();
        }

        /// <summary>Shows a Windows notification (appears as a toast on Windows 10/11).</summary>
        public void ShowNotification(string title, string message)
        {
            _icon.BalloonTipTitle = title;
            _icon.BalloonTipText = message;
            _icon.BalloonTipIcon = Forms.ToolTipIcon.None;
            _icon.ShowBalloonTip(8000);
        }

        public event Action? SettingsRequested;
        public event Action? ShowCardsRequested;
        public event Action? ExitRequested;

        public void Dispose()
        {
            _icon.Visible = false;
            _icon.ContextMenuStrip?.Dispose();
            _icon.Dispose();
        }
    }
}
