using System;
using System.Threading.Tasks;
using Velopack;
using Velopack.Sources;

namespace HoyoWidget.Core
{
    /// <summary>Silent auto-update from GitHub Releases. Applies on next exit.</summary>
    public static class UpdateService
    {
        // TODO: set to your public repository before the first release.
        public const string RepoUrl = "https://github.com/uthyueren/HoyoWidget";

        public static async Task CheckAndStageAsync()
        {
            try
            {
                // Until the real repository is set, never ask GitHub for updates: anyone who
                // registered the placeholder account could otherwise push an update to every install.
                if (RepoUrl.Contains("YOUR-GITHUB-NAME", StringComparison.OrdinalIgnoreCase)) return;
                var mgr = new UpdateManager(new GithubSource(RepoUrl, null, false));
                if (!mgr.IsInstalled) return; // running from IDE / portable copy

                var info = await mgr.CheckForUpdatesAsync().ConfigureAwait(true);
                if (info == null) return;

                await mgr.DownloadUpdatesAsync(info).ConfigureAwait(true);
                mgr.WaitExitThenApplyUpdates(info.TargetFullRelease, silent: true, restart: false);
            }
            catch (Exception)
            {
                // Updates are best-effort; never break the widget over them.
            }
        }
    }
}
