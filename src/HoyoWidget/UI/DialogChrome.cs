using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace HoyoWidget.UI
{
    /// <summary>Gives a normal window a dark title bar so it matches the dark dialog style (Windows 10 2004+ / 11).</summary>
    public static class DialogChrome
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19; // Windows 10 before 20H1

        public static void Apply(Window w)
        {
            w.SourceInitialized += (_, __) =>
            {
                var hwnd = new WindowInteropHelper(w).Handle;
                int on = 1;
                try
                {
                    if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int)) != 0)
                        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref on, sizeof(int));
                }
                catch (Exception)
                {
                    // older Windows: light title bar
                }
            };
        }
    }
}
