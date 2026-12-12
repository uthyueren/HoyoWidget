using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using HoyoWidget.Core;
using HoyoWidget.HoyoLab;
using Microsoft.Web.WebView2.Core;

namespace HoyoWidget.UI
{
    /// <summary>
    /// HoYoLAB login. Mode 1: embedded WebView2 login (cookies are HttpOnly, so we read them through the
    /// WebView2 cookie manager). Mode 2: the user pastes ltoken_v2 / ltuid_v2 from a normal browser,
    /// for when HoYoLAB's risk check blocks the embedded browser.
    /// </summary>
    public partial class LoginWindow : Window
    {
        private readonly DispatcherTimer _poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private bool _pasteMode;

        public LoginWindow()
        {
            InitializeComponent();
            DialogChrome.Apply(this);
            Loaded += OnLoaded;
            Closed += (_, __) => _poll.Stop();
            _poll.Tick += async (_, __) => await PollCookiesAsync();
        }

        /// <summary>The cookie string, set when login succeeded.</summary>
        public string? CookieString { get; private set; }

        // ---------------- Mode 1: embedded login ----------------

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.WebView2Dir);
                var env = await CoreWebView2Environment.CreateAsync(null, AppPaths.WebView2Dir);
                await Web.EnsureCoreWebView2Async(env);

                // Clear only the auth cookies, so an expired session can't be captured again.
                // Device-identity cookies (_HYVUUID, DEVICEFP, ...) are kept: wiping them makes every
                // attempt look like a new device and triggers HoYoverse's "Too many requests" risk check.
                await ClearAuthCookiesAsync();
                Web.CoreWebView2.Settings.AreDevToolsEnabled = false;
                Web.CoreWebView2.Settings.IsPasswordAutosaveEnabled = false;
                Web.CoreWebView2.Settings.IsGeneralAutofillEnabled = false;
                // This window is only for signing in: no downloads, no plain-http pages,
                // and pop-ups (e.g. "Log in with Google") open here instead of in a separate window.
                Web.CoreWebView2.DownloadStarting += (_, a) => a.Cancel = true;
                Web.CoreWebView2.NavigationStarting += (_, a) =>
                {
                    if (!a.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                        !a.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
                        a.Cancel = true;
                };
                Web.CoreWebView2.NewWindowRequested += (_, a) =>
                {
                    a.Handled = true;
                    if (a.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) Web.CoreWebView2.Navigate(a.Uri);
                };
                Web.CoreWebView2.Navigate(Endpoints.LoginPage);
                _poll.Start();
            }
            catch (Exception ex) when (ex is WebView2RuntimeNotFoundException || ex is InvalidOperationException || ex is IOException)
            {
                Web.Visibility = Visibility.Collapsed;
                ErrorText.Visibility = Visibility.Visible;
                ErrorText.Text = "The Microsoft Edge WebView2 Runtime is needed for the built-in HoYoLAB login.\n" +
                                 "You can still log in with cookies from your browser (button at the top right).\n\n" + ex.Message;
                SetPasteMode(true);
            }
        }

        private Task ClearAuthCookiesAsync() => LoginBrowserCleaner.ClearAuthCookiesAsync(Web.CoreWebView2.CookieManager);

        private async Task PollCookiesAsync()
        {
            if (_pasteMode || Web.CoreWebView2 == null) return;
            List<CoreWebView2Cookie> cookies;
            try
            {
                cookies = await Web.CoreWebView2.CookieManager.GetCookiesAsync(Endpoints.CookieDomain);
            }
            catch (Exception)
            {
                return;
            }

            var found = cookies
                .Where(c => HoyoLabClient.NeededCookies.Contains(c.Name) && !string.IsNullOrEmpty(c.Value))
                .GroupBy(c => c.Name)
                .ToDictionary(g => g.Key, g => g.First().Value);

            if (!found.ContainsKey("ltoken_v2") || !found.ContainsKey("ltuid_v2")) return;

            _poll.Stop();
            var sb = new StringBuilder();
            foreach (var name in HoyoLabClient.NeededCookies)
            {
                if (found.TryGetValue(name, out var v)) sb.Append(name).Append('=').Append(v).Append("; ");
            }
            CookieString = HoyoLabClient.Minimize(sb.ToString());
            DialogResult = true;
        }

        // ---------------- Mode 2: paste cookies ----------------

        private void Mode_Click(object sender, RoutedEventArgs e) => SetPasteMode(!_pasteMode);

        private void SetPasteMode(bool paste)
        {
            _pasteMode = paste;
            PastePanel.Visibility = paste ? Visibility.Visible : Visibility.Collapsed;
            WebPanel.Visibility = paste ? Visibility.Collapsed : Visibility.Visible;
            ModeButton.Content = paste ? "Back to HoYoLAB login" : "Login blocked? Use cookies from your browser";
            HeaderText.Text = paste
                ? "Paste your HoYoLAB login cookies below."
                : "Log in to HoYoLAB below. This window closes by itself once you're signed in.";
            if (paste) LtokenBox.Focus();
        }

        private async void SaveCookies_Click(object sender, RoutedEventArgs e)
        {
            var ltoken = Clean(LtokenBox.Text);
            var ltuid = Clean(LtuidBox.Text);
            var ltmid = Clean(LtmidBox.Text);

            if (!ltoken.StartsWith("v2_", StringComparison.Ordinal))
            {
                ShowPasteStatus("ltoken_v2 should start with v2_. Copy the Value column, not the Name.", false);
                return;
            }
            if (!HoyoLabClient.IsSafeCookieValue(ltoken) || (ltmid.Length > 0 && !HoyoLabClient.IsSafeCookieValue(ltmid)))
            {
                ShowPasteStatus("That value has characters a HoYoLAB cookie can't contain. Copy only the Value column.", false);
                return;
            }
            if (ltuid.Length == 0 || ltuid.Length > 20 || !ltuid.All(c => c >= '0' && c <= '9'))
            {
                ShowPasteStatus("ltuid_v2 should be a number (your HoYoLAB ID).", false);
                return;
            }

            var cookie = "ltoken_v2=" + ltoken + "; ltuid_v2=" + ltuid + (ltmid.Length > 0 ? "; ltmid_v2=" + ltmid : "");

            SaveCookiesButton.IsEnabled = false;
            ShowPasteStatus("Checking with HoYoLAB…", true);
            try
            {
                using var client = new HoyoLabClient(cookie);
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                var accounts = await client.GetGameAccountsAsync(cts.Token);
                CookieString = cookie;
                ShowPasteStatus("Works. Found " + accounts.Count + " game account(s).", true);
                DialogResult = true;
            }
            catch (HoyoLabException ex) when (ex.Kind == HoyoLabErrorKind.NotLoggedIn)
            {
                ShowPasteStatus("HoYoLAB didn't accept these cookies. Copy them again from a logged-in browser tab.", false);
            }
            catch (HoyoLabException ex)
            {
                ShowPasteStatus("Couldn't check them: " + ex.Message, false);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is System.Net.Http.HttpRequestException)
            {
                ShowPasteStatus("Couldn't check them: " + ex.Message, false);
            }
            finally
            {
                SaveCookiesButton.IsEnabled = true;
            }
        }

        private void ShowPasteStatus(string text, bool ok)
        {
            PasteStatus.Text = text;
            PasteStatus.Foreground = new SolidColorBrush(ok ? Color.FromRgb(0x6E, 0xE7, 0xA8) : Color.FromRgb(0xFF, 0x7A, 0x7A));
        }

        /// <summary>Trims whitespace and quotes, and accepts "name=value" if pasted that way.</summary>
        private static string Clean(string raw)
        {
            var s = (raw ?? string.Empty).Trim().Trim('"', '\'', ';').Trim();
            var eq = s.IndexOf('=');
            // Values can contain '=' (base64 padding), so only strip a known cookie-name prefix.
            if (eq > 0 && LoginBrowserCleaner.AuthCookies.Contains(s.Substring(0, eq).Trim())) s = s.Substring(eq + 1).Trim();
            return s;
        }
    }
}
