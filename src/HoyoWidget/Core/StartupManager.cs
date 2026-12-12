using System;
using Microsoft.Win32;

namespace HoyoWidget.Core
{
    /// <summary>"Start with Windows" via HKCU\...\Run (no admin rights needed).</summary>
    public static class StartupManager
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string StartupArg = "--startup";

        public static void SetEnabled(bool enabled)
        {
            if (!OperatingSystem.IsWindows()) return;
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
                                ?? Registry.CurrentUser.CreateSubKey(RunKey);
                if (enabled)
                {
                    var exe = Environment.ProcessPath;
                    if (string.IsNullOrEmpty(exe)) return;
                    key.SetValue(AppPaths.AppName, "\"" + exe + "\" " + StartupArg);
                }
                else
                {
                    key.DeleteValue(AppPaths.AppName, throwOnMissingValue: false);
                }
            }
            catch (Exception)
            {
                // Policy may block the Run key; the setting simply won't stick.
            }
        }
    }
}
