using System;
using System.Drawing;
using Forms = System.Windows.Forms;

namespace HoyoWidget.UI
{
    /// <summary>Tray icon: shows the app is running. Menu = Settings, Exit. Double-click = show the cards in front.</summary>
    public sealed class TrayIcon : IDisposable
    {
        private readonly Forms.NotifyIcon _icon;
        private readonly Forms.ContextMenuStrip _menu;
        private Forms.ToolStripMenuItem? _updateItem;

        public TrayIcon(Icon icon)
        {
            var menu = _menu = new Forms.ContextMenuStrip();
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

        /// <summary>Text shown when hovering the tray icon (Windows allows up to 127 characters).</summary>
        public void SetTooltip(string text)
        {
            if (text.Length > 127) text = text.Substring(0, 126) + "…";
            if (_icon.Text != text) _icon.Text = text;
        }

        /// <summary>Adds "Restart to update" at the top of the menu once an update has downloaded.</summary>
        public void ShowUpdateReady(string version)
        {
            if (_updateItem == null)
            {
                _updateItem = new Forms.ToolStripMenuItem { Font = new Font(_menu.Font, FontStyle.Bold) };
                _updateItem.Click += (_, __) => RestartToUpdateRequested?.Invoke();
                _menu.Items.Insert(0, _updateItem);
                _menu.Items.Insert(1, new Forms.ToolStripSeparator());
            }
            _updateItem.Text = "Restart to update (" + version + ")";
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
        public event Action? RestartToUpdateRequested;

        public void Dispose()
        {
            _icon.Visible = false;
            _icon.ContextMenuStrip?.Dispose();
            _icon.Dispose();
        }
    }
}
