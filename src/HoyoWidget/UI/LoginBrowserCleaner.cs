using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using HoyoWidget.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace HoyoWidget.UI
{
    /// <summary>
    /// On logout, removes the HoYoLAB login cookies from the built-in login browser's profile, so no
    /// copy of the session is left on this PC. Device cookies are kept (deleting them triggers
    /// HoYoverse's "Too many requests" check on the next login).
    /// </summary>
    public static class LoginBrowserCleaner
    {
        /// <summary>Every HoYoLAB / HoYoverse login cookie.</summary>
        public static readonly string[] AuthCookies =
        {
            "ltoken_v2", "ltuid_v2", "ltmid_v2", "account_id_v2", "account_mid_v2", "cookie_token_v2",
            "ltoken", "ltuid", "account_id", "cookie_token"
        };

        public static readonly string[] Sites =
        {
            "https://www.hoyolab.com", "https://hoyolab.com", "https://account.hoyolab.com",
            "https://act.hoyolab.com", "https://www.hoyoverse.com", "https://account.hoyoverse.com"
        };

        public static async Task ClearAuthCookiesAsync(CoreWebView2CookieManager mgr)
        {
            foreach (var site in Sites)
            {
                List<CoreWebView2Cookie> cookies;
                try
                {
                    cookies = await mgr.GetCookiesAsync(site);
                }
                catch (Exception)
                {
                    continue;
                }
                foreach (var c in cookies.Where(c => AuthCookies.Contains(c.Name)))
                {
                    try
                    {
                        mgr.DeleteCookie(c);
                    }
                    catch (Exception)
                    {
                        // already gone
                    }
                }
            }
        }

        /// <summary>Opens the login browser's profile off-screen just long enough to delete the cookies.</summary>
        public static async Task ClearAsync()
        {
            if (!Directory.Exists(AppPaths.WebView2Dir)) return;

            var web = new WebView2();
            var host = new Window
            {
                Width = 1, Height = 1, Left = -32000, Top = -32000,
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, ShowActivated = false, Content = web
            };
            try
            {
                host.Show();
                var env = await CoreWebView2Environment.CreateAsync(null, AppPaths.WebView2Dir);
                await web.EnsureCoreWebView2Async(env);
                await ClearAuthCookiesAsync(web.CoreWebView2.CookieManager);
            }
            catch (Exception ex)
            {
                App.LogError(new Exception("Couldn't clear the login browser's cookies on logout.", ex));
            }
            finally
            {
                web.Dispose();
                host.Close();
            }
        }
    }
}
