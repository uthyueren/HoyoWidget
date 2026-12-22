using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HoyoWidget.Core;
using HoyoWidget.HoyoLab;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace HoyoWidget.UI
{
    /// <summary>
    /// Opens a HoYoLAB page (the game's check-in page, or Battle Chronicle) in the widget's own
    /// browser, signed in with the saved login, so the player can complete HoYoLAB's captcha
    /// themselves. HoyoWidget never solves or skips captchas; it only shows the page.
    /// </summary>
    public sealed class VerifyWindow : Window
    {
        private readonly WebView2 _web = new WebView2();
        private readonly string _url;
        private readonly string _cookie;

        public VerifyWindow(GameKind game, VerifyTarget target, string cookie)
        {
            _url = target == VerifyTarget.CheckIn ? Endpoints.CheckInPage(game) : Endpoints.BattleChroniclePage;
            _cookie = cookie;

            Title = "HoyoWidget · Verify on HoYoLAB";
            Width = 1000;
            Height = 760;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Style = (Style)Application.Current.FindResource("DialogWindow");
            DialogChrome.Apply(this);

            var header = new Border
            {
                Background = (Brush)Application.Current.FindResource("DlgSection"),
                BorderBrush = (Brush)Application.Current.FindResource("DlgSectionBorder"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(24, 14, 24, 14),
                Child = new TextBlock
                {
                    Style = (Style)Application.Current.FindResource("DlgSubtitle"),
                    FontSize = 13,
                    Text = target == VerifyTarget.CheckIn
                        ? "Check in on this page and complete HoYoLAB's check if it asks. Close this window when you're done; the widget refreshes."
                        : "Complete HoYoLAB's check on this page if it asks, then close this window; the widget refreshes."
                }
            };
            var dock = new DockPanel();
            DockPanel.SetDock(header, Dock.Top);
            dock.Children.Add(header);
            dock.Children.Add(_web);
            Content = dock;

            Loaded += async (_, __) => await InitAsync();
            Closed += (_, __) => _web.Dispose();
        }

        private async Task InitAsync()
        {
            try
            {
                var env = await CoreWebView2Environment.CreateAsync(null, AppPaths.WebView2Dir);
                await _web.EnsureCoreWebView2Async(env);
                var core = _web.CoreWebView2;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsPasswordAutosaveEnabled = false;
                core.Settings.IsGeneralAutofillEnabled = false;
                core.DownloadStarting += (_, a) => a.Cancel = true;
                core.NavigationStarting += (_, a) =>
                {
                    if (!a.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                        !a.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
                        a.Cancel = true;
                };
                core.NewWindowRequested += (_, a) =>
                {
                    a.Handled = true;
                    if (a.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) core.Navigate(a.Uri);
                };

                // Sign the page in with the widget's own login (works for cookie-paste logins too).
                foreach (var name in HoyoLabClient.NeededCookies)
                {
                    var value = HoyoLabClient.GetCookieValue(_cookie, name);
                    if (string.IsNullOrEmpty(value)) continue;
                    var c = core.CookieManager.CreateCookie(name, value, ".hoyolab.com", "/");
                    c.IsSecure = true;
                    core.CookieManager.AddOrUpdateCookie(c);
                }
                core.Navigate(_url);
            }
            catch (Exception ex) when (ex is WebView2RuntimeNotFoundException || ex is InvalidOperationException || ex is System.Runtime.InteropServices.COMException)
            {
                App.LogError(ex);
                MessageBox.Show(this, "The HoYoLAB page couldn't open here. Open HoYoLAB in your browser to complete the check, then refresh the widget.",
                    "HoyoWidget", MessageBoxButton.OK, MessageBoxImage.Information);
                Close();
            }
        }
    }
}
