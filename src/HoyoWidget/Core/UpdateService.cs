using System;
using System.Threading.Tasks;
using Velopack;
using Velopack.Sources;

namespace HoyoWidget.Core
{
    /// <summary>
    /// Silent auto-update from GitHub Releases: checked at startup and every 12 hours,
    /// downloaded in the background, installed when the app next exits.
    /// </summary>
    public static class UpdateService
    {
        public const string RepoUrl = "https://github.com/uthyueren/HoyoWidget";

        /// <summary>How often a running app looks for a new release.</summary>
        public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(12);

        private static UpdateManager? _mgr;
        private static VelopackAsset? _pending;
        private static bool _checking;

        /// <summary>Raised (on the UI thread) when an update has been downloaded; gives its version.</summary>
        public static event Action<string>? UpdateReady;

        public static string? PendingVersion => _pending?.Version.ToString();

        /// <summary>Looks for a new release and downloads it in the background. Installing waits for exit or "Restart to update".</summary>
        public static async Task CheckAndStageAsync()
        {
            if (_checking) return;
            _checking = true;
            try
            {
                // Until the real repository is set, never ask GitHub for updates: anyone who
                // registered the placeholder account could otherwise push an update to every install.
                if (RepoUrl.Contains("YOUR-GITHUB-NAME", StringComparison.OrdinalIgnoreCase)) return;
                _mgr ??= new UpdateManager(new GithubSource(RepoUrl, null, false));
                if (!_mgr.IsInstalled) return; // running from IDE / portable copy

                var info = await _mgr.CheckForUpdatesAsync().ConfigureAwait(true);
                if (info == null) return;

                var target = info.TargetFullRelease;
                if (_pending != null && _pending.Version == target.Version) return; // already downloaded

                await _mgr.DownloadUpdatesAsync(info).ConfigureAwait(true);
                _pending = target;
                UpdateReady?.Invoke(target.Version.ToString());
            }
            catch (Exception)
            {
                // Updates are best-effort; never break the widget over them.
            }
            finally
            {
                _checking = false;
            }
        }

        /// <summary>Call while exiting: installs a downloaded update quietly once the app has closed.</summary>
        public static void ApplyOnExit()
        {
            if (_mgr == null || _pending == null) return;
            try
            {
                _mgr.WaitExitThenApplyUpdates(_pending, silent: true, restart: false);
            }
            catch (Exception)
            {
                // best-effort
            }
        }

        /// <summary>Installs the downloaded update now and starts the new version.</summary>
        public static void RestartToUpdate()
        {
            if (_mgr == null || _pending == null) return;
            _mgr.ApplyUpdatesAndRestart(_pending);
        }
    }
}
