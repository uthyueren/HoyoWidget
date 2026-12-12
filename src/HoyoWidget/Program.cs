using System;
using System.Threading;
using HoyoWidget.Core;
using Velopack;

namespace HoyoWidget
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            // Velopack install/update/uninstall hooks must run before anything else.
            VelopackApp.Build()
                .OnBeforeUninstallFastCallback(_ => StartupManager.SetEnabled(false))
                .Run();

            using var mutex = new Mutex(true, @"Local\HoyoWidget.SingleInstance", out bool isFirst);
            if (!isFirst) return; // already running: the tray icon is the single entry point

            var app = new App();
            app.InitializeComponent();
            app.Run();
        }
    }
}
