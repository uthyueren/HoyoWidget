using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HoyoWidget.Core;
using HoyoWidget.HoyoLab;

namespace HoyoWidget.UI
{
    /// <summary>
    /// Loads card background pictures. HoYoLAB card art is downloaded from the user's own account
    /// data at runtime and cached locally; nothing is bundled with the app.
    /// </summary>
    public static class ImageLoader
    {
        private static readonly HttpClient Http = CreateClient();
        private static readonly Dictionary<string, string> Errors = new Dictionary<string, string>();

        private static HttpClient CreateClient()
        {
            var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            // HoYoLAB's image CDN can refuse requests that don't look like they come from its site.
            http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", Endpoints.UserAgent);
            http.DefaultRequestHeaders.TryAddWithoutValidation("Referer", Endpoints.Referer);
            http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "image/png,image/jpeg,image/*;q=0.8");
            return http;
        }

        /// <summary>Why the last attempt for this URL failed, or null.</summary>
        public static string? LastError(string? url) =>
            url != null && Errors.TryGetValue(url, out var e) ? e : null;

        public static ImageSource? LoadFile(string? path) => LoadFile(path, out _);

        public static ImageSource? LoadFile(string? path, out string? error, int decodeWidth = 720)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                error = "file not found";
                return null;
            }
            try
            {
                // Load from bytes so the file is never locked and broken files fail here, not at render time.
                var bytes = File.ReadAllBytes(path);
                var img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.StreamSource = new MemoryStream(bytes);
                img.DecodePixelWidth = decodeWidth; // decode only as big as it is shown
                img.EndInit();
                img.Freeze();
                return img;
            }
            catch (Exception ex)
            {
                error = ex is NotSupportedException || ex is FileFormatException
                    ? "Windows can't read this picture format (" + Sniff(path) + ")."
                    : ex.Message;
                return null;
            }
        }

        /// <summary>
        /// Returns the cached art for a URL, downloading it once. If Windows can't decode the file
        /// (for example WebP without the codec), asks HoYoLAB's image CDN for a PNG copy instead.
        /// </summary>
        public static async Task<ImageSource?> LoadArtAsync(string? url, int decodeWidth = 720)
        {
            var img = await LoadArtCoreAsync(url, decodeWidth).ConfigureAwait(true);
            if (img != null || url == null || url.Contains('?')) return img;
            var png = await LoadArtCoreAsync(url + "?x-oss-process=image/format,png", decodeWidth).ConfigureAwait(true);
            if (png != null) Errors.Remove(url);
            else if (LastError(url + "?x-oss-process=image/format,png") is string e2) Errors[url] = LastError(url) + " PNG fallback: " + e2;
            return png;
        }

        private static async Task<ImageSource?> LoadArtCoreAsync(string? url, int decodeWidth)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return null;
            }
            if (!IsAllowedArtUrl(url))
            {
                Errors[url!] = "Not a HoYoLAB image address, so it wasn't downloaded.";
                return null;
            }

            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url))).Substring(0, 16);
            var file = Path.Combine(AppPaths.ArtCacheDir, hash + ".img");
            if (!File.Exists(file))
            {
                try
                {
                    using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(true);
                    if (!IsAllowedArtUrl(resp.RequestMessage?.RequestUri?.AbsoluteUri))
                    {
                        Errors[url!] = "The download was redirected away from HoYoLAB, so it was stopped.";
                        return null;
                    }
                    if (!resp.IsSuccessStatusCode)
                    {
                        Errors[url] = "HoYoLAB refused the download (HTTP " + (int)resp.StatusCode + ").";
                        App.LogError(new Exception("Art download failed " + (int)resp.StatusCode + ": " + url));
                        return null;
                    }
                    if (resp.Content.Headers.ContentLength > MaxArtBytes)
                    {
                        Errors[url!] = "The picture is too large.";
                        return null;
                    }
                    var bytes = await ReadCappedAsync(resp).ConfigureAwait(true);
                    if (bytes == null)
                    {
                        Errors[url!] = "The picture is too large.";
                        return null;
                    }
                    await File.WriteAllBytesAsync(file, bytes).ConfigureAwait(true);
                }
                catch (Exception ex)
                {
                    Errors[url] = "Couldn't download the art: " + ex.Message;
                    App.LogError(new Exception("Art download failed: " + url, ex));
                    return null;
                }
            }

            var img = LoadFile(file, out var error, decodeWidth);
            if (img == null)
            {
                Errors[url] = error ?? "Couldn't open the art.";
                App.LogError(new Exception("Art decode failed (" + error + "): " + url));
                try
                {
                    File.Delete(file); // don't keep a broken cache entry
                }
                catch (Exception)
                {
                    // ignore
                }
                return null;
            }
            Errors.Remove(url);
            return img;
        }

        private const long MaxArtBytes = 15 * 1024 * 1024;

        /// <summary>HoYoLAB's own image hosts only, over HTTPS.</summary>
        private static readonly string[] ArtHosts = { "hoyolab.com", "mihoyo.com", "hoyoverse.com" };

        public static bool IsAllowedArtUrl(string? url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps || !u.IsDefaultPort) return false;
            var host = u.IdnHost.ToLowerInvariant();
            foreach (var h in ArtHosts)
                if (host == h || host.EndsWith("." + h, StringComparison.Ordinal)) return true;
            return false;
        }

        private static async Task<byte[]?> ReadCappedAsync(HttpResponseMessage resp)
        {
            using var src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(true);
            using var ms = new MemoryStream();
            var buf = new byte[81920];
            int n;
            while ((n = await src.ReadAsync(buf, 0, buf.Length).ConfigureAwait(true)) > 0)
            {
                if (ms.Length + n > MaxArtBytes) return null;
                ms.Write(buf, 0, n);
            }
            return ms.ToArray();
        }

        /// <summary>Copies a user-picked picture into the app's data folder and returns the copy's path.</summary>
        public static string? ImportPicture(string source)
        {
            try
            {
                if (new FileInfo(source).Length > 50L * 1024 * 1024) return null; // 50 MB is plenty for a card
                var ext = Path.GetExtension(source).ToLowerInvariant();
                if (Array.IndexOf(new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" }, ext) < 0) ext = ".img";
                var name = "bg-" + DateTime.Now.ToString("yyyyMMddHHmmss") + ext;
                var dest = Path.Combine(AppPaths.BackgroundsDir, name);
                File.Copy(source, dest, overwrite: true);
                return LoadFile(dest) != null ? dest : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Names the image format from its first bytes, for error messages.</summary>
        private static string Sniff(string path)
        {
            try
            {
                var b = new byte[12];
                using (var fs = File.OpenRead(path)) fs.Read(b, 0, b.Length);
                if (b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E') return "WebP";
                if (b[4] == 'f' && b[5] == 't' && b[6] == 'y' && b[7] == 'p') return "AVIF/HEIF";
                if (b[0] == '<') return "a web page, not a picture";
                return "unknown";
            }
            catch (Exception)
            {
                return "unknown";
            }
        }
    }
}
