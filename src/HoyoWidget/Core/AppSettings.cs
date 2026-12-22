using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using HoyoWidget.HoyoLab;

namespace HoyoWidget.Core
{
    public static class AppPaths
    {
        public const string AppName = "HoyoWidget";

        public static string DataDir
        {
            get
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string WebView2Dir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName, "WebView2");

        public static string SettingsFile => Path.Combine(DataDir, "settings.json");
        public static string AccountFile => Path.Combine(DataDir, "account.bin");

        /// <summary>User-chosen pictures, copied here so moving the original doesn't break the card.</summary>
        public static string BackgroundsDir
        {
            get
            {
                var dir = Path.Combine(DataDir, "backgrounds");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        /// <summary>Downloaded HoYoLAB card art (cache, safe to delete).</summary>
        public static string ArtCacheDir
        {
            get
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName, "art");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }
    }

    public enum CardSize { Small, Medium, Large }

    public enum BackgroundKind { Theme, HoyoLabArt, CustomImage }

    public enum LayoutMode { Separate, Stack, Minimal }

    public enum DockSide { Left, Right }

    /// <summary>
    /// Fill = cover the whole card (crops); Fit = show the whole picture at the top;
    /// Banner = whole picture at the top over a blurred, card-filling copy of it.
    /// </summary>
    public enum ImageFit { Fill, Fit, Banner }

    /// <summary>Which part of a picture stays visible when it is cropped (Fill).</summary>
    public enum ImagePosition { Top, Center, Bottom }

    public sealed class CardSettings
    {
        /// <summary>null = automatic (show when the account has a character in this game).</summary>
        public bool? Visible { get; set; }
        public double? Left { get; set; }
        public double? Top { get; set; }
        public bool Pinned { get; set; }

        // ---- appearance ----
        public CardSize Size { get; set; } = CardSize.Medium;
        /// <summary>Small cards grow to Large while the mouse is over them.</summary>
        public bool HoverExpand { get; set; } = true;
        public BackgroundKind Background { get; set; } = BackgroundKind.Theme;
        /// <summary>Theme name from ThemeCatalog; "Auto" = the game's accent colour.</summary>
        public string ThemeName { get; set; } = "Auto";
        /// <summary>Which game's HoYoLAB Battle Chronicle art to use (null = this card's own game).</summary>
        public GameKind? ArtFrom { get; set; }
        /// <summary>Copy of the user's picture inside %AppData%\HoyoWidget\backgrounds.</summary>
        public string? CustomImagePath { get; set; }
        public ImageFit Fit { get; set; } = ImageFit.Fill;
        public ImagePosition Position { get; set; } = ImagePosition.Center;
        /// <summary>Darkening over images, 0..0.85.</summary>
        public double Dim { get; set; } = 0.45;
        /// <summary>Blur radius over images, 0..30.</summary>
        public double Blur { get; set; } = 0;
        /// <summary>Whole-card opacity, 0.4..1.</summary>
        public double Opacity { get; set; } = 0.96;

        public CardSettings CloneAppearance() => new CardSettings
        {
            Size = Size,
            HoverExpand = HoverExpand,
            Background = Background,
            ThemeName = ThemeName,
            ArtFrom = ArtFrom,
            CustomImagePath = CustomImagePath,
            Fit = Fit,
            Position = Position,
            Dim = Dim,
            Blur = Blur,
            Opacity = Opacity
        };

        public void CopyAppearanceFrom(CardSettings o)
        {
            Size = o.Size;
            HoverExpand = o.HoverExpand;
            Background = o.Background;
            ThemeName = o.ThemeName;
            ArtFrom = o.ArtFrom;
            CustomImagePath = o.CustomImagePath;
            Fit = o.Fit;
            Position = o.Position;
            Dim = o.Dim;
            Blur = o.Blur;
            Opacity = o.Opacity;
        }
    }

    public sealed class AppSettings
    {
        public const int MinRefreshMinutes = 15;
        public const int MaxRefreshMinutes = 60;

        public int RefreshMinutes { get; set; } = 20;
        public bool AutoCheckIn { get; set; }
        public bool StartWithWindows { get; set; } = true;
        public bool FirstRunDone { get; set; }
        public Dictionary<GameKind, CardSettings> Cards { get; set; } = new Dictionary<GameKind, CardSettings>();

        // ---- layout & look ----
        public LayoutMode Layout { get; set; } = LayoutMode.Separate;
        /// <summary>Position, pin and size of the single stacked card (Layout = Stack).</summary>
        public CardSettings Stack { get; set; } = new CardSettings();
        public GameKind StackTab { get; set; } = GameKind.Genshin;
        /// <summary>Last known Battle Chronicle art URL per game, so art shows even when HoYoLAB is unreachable.</summary>
        public Dictionary<GameKind, string> ArtUrls { get; set; } = new Dictionary<GameKind, string>();
        /// <summary>Windows blur-behind ("glass") cards.</summary>
        public bool Glass { get; set; }
        public bool Animations { get; set; } = true;

        // ---- minimal mode (Layout = Minimal): slim stamina bars, always on top, docked to a screen edge ----
        public DockSide MinimalSide { get; set; } = DockSide.Right;
        /// <summary>Saved position of the bar strip (DIPs); its X only picks the monitor, it always snaps to the edge.</summary>
        public double? MinimalLeft { get; set; }
        public double? MinimalTop { get; set; }
        /// <summary>Bar colour per game as "#RRGGBB"; missing = the game's accent colour.</summary>
        public Dictionary<GameKind, string> MinimalColors { get; set; } = new Dictionary<GameKind, string>();

        // ---- keyboard shortcut (same as double-clicking the tray icon) ----
        public bool HotkeyEnabled { get; set; } = true;
        /// <summary>Modifier flags as used by RegisterHotKey: Alt=1, Ctrl=2, Shift=4, Win=8.</summary>
        public int HotkeyModifiers { get; set; } = 2 | 1;   // Ctrl+Alt
        /// <summary>Virtual-key code (0x48 = H).</summary>
        public int HotkeyKey { get; set; } = 0x48;

        // ---- reminders (Windows notifications) ----
        public bool NotifyStamina { get; set; } = true;
        public int NotifyStaminaMinutes { get; set; } = 30;
        public bool NotifyDailies { get; set; } = true;
        public int NotifyDailiesHours { get; set; } = 2;

        /// <summary>HoYoLAB day (UTC+8, yyyy-MM-dd) of the last successful auto check-in per game.</summary>
        public Dictionary<GameKind, string> LastCheckInDay { get; set; } = new Dictionary<GameKind, string>();

        /// <summary>Settings window sections left open last time (all closed on first start).</summary>
        public List<string> OpenSettingsSections { get; set; } = new List<string>();

        /// <summary>Customize-card sections left open last time (shared by every game; all closed on first start).</summary>
        public List<string> OpenCustomizeSections { get; set; } = new List<string>();

        public CardSettings Card(GameKind game)
        {
            if (!Cards.TryGetValue(game, out var c))
            {
                c = new CardSettings();
                Cards[game] = c;
            }
            return c;
        }

        public int ClampedRefreshMinutes => Math.Clamp(RefreshMinutes, MinRefreshMinutes, MaxRefreshMinutes);

        /// <summary>HoYoLAB daily reset is 00:00 UTC+8.</summary>
        public static string HoyoLabToday(DateTimeOffset now) =>
            now.ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    }

    public static class SettingsStore
    {
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(AppPaths.SettingsFile))
                {
                    var json = File.ReadAllText(AppPaths.SettingsFile);
                    return JsonSerializer.Deserialize<AppSettings>(json, Options) ?? new AppSettings();
                }
            }
            catch (Exception)
            {
                // Corrupt file: fall back to defaults rather than refusing to start.
            }
            return new AppSettings();
        }

        public static void Save(AppSettings settings)
        {
            try
            {
                var tmp = AppPaths.SettingsFile + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Options));
                File.Move(tmp, AppPaths.SettingsFile, overwrite: true);
            }
            catch (Exception)
            {
                // Non-fatal: next save will try again.
            }
        }
    }
}
