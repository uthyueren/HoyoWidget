using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using HoyoWidget.HoyoLab;

namespace HoyoWidget.UI
{
    /// <summary>Original colour themes and per-game accents (no game art involved).</summary>
    public static class ThemeCatalog
    {
        public const string Auto = "Auto";

        public static readonly string[] Names = { Auto, "Midnight", "Aurora", "Sakura", "Ember", "Ocean", "Forest", "Mono" };

        public static Color Accent(GameKind game)
        {
            switch (game)
            {
                case GameKind.Genshin: return Rgb(0x2E, 0xC4, 0xB6);   // teal
                case GameKind.StarRail: return Rgb(0x9D, 0x7B, 0xFF);  // violet
                case GameKind.Zzz: return Rgb(0xB8, 0xE6, 0x2E);       // lime
                default: return Rgb(0xFF, 0x6B, 0x9A);                 // pink
            }
        }

        public static string ShortName(GameKind game)
        {
            switch (game)
            {
                case GameKind.Genshin: return "Genshin";
                case GameKind.StarRail: return "Star Rail";
                case GameKind.Zzz: return "ZZZ";
                default: return "HI3";
            }
        }

        /// <summary>Background gradient for a theme. "Auto" tints a dark base with the game accent.</summary>
        public static Brush Background(string? name, GameKind game)
        {
            Color a, b;
            switch (name)
            {
                case "Midnight": a = Rgb(0x14, 0x17, 0x2B); b = Rgb(0x2A, 0x2F, 0x5A); break;
                case "Aurora": a = Rgb(0x0F, 0x20, 0x27); b = Rgb(0x1F, 0x5C, 0x5A); break;
                case "Sakura": a = Rgb(0x2B, 0x1B, 0x2E); b = Rgb(0x7A, 0x34, 0x5E); break;
                case "Ember": a = Rgb(0x1F, 0x16, 0x14); b = Rgb(0x7A, 0x33, 0x1A); break;
                case "Ocean": a = Rgb(0x0B, 0x1A, 0x33); b = Rgb(0x13, 0x4B, 0x7A); break;
                case "Forest": a = Rgb(0x10, 0x1C, 0x14); b = Rgb(0x2D, 0x5A, 0x34); break;
                case "Mono": a = Rgb(0x16, 0x17, 0x1B); b = Rgb(0x2C, 0x2E, 0x35); break;
                default:
                    a = Rgb(0x17, 0x19, 0x20);
                    b = Mix(Rgb(0x17, 0x19, 0x20), Accent(game), 0.38);
                    break;
            }
            var brush = new LinearGradientBrush(a, b, new Point(0, 1), new Point(1, 0));
            brush.Freeze();
            return brush;
        }

        /// <summary>Small swatch for the theme picker.</summary>
        public static IEnumerable<KeyValuePair<string, Brush>> Swatches(GameKind game)
        {
            foreach (var n in Names) yield return new KeyValuePair<string, Brush>(n, Background(n, game));
        }

        public static Color Amber => Rgb(0xF5, 0xB3, 0x42);
        public static Color Red => Rgb(0xFF, 0x5C, 0x5C);
        public static Color Good => Rgb(0x6E, 0xE7, 0xA8);

        public static SolidColorBrush Solid(Color c, double opacity = 1)
        {
            var b = new SolidColorBrush(Color.FromArgb((byte)(opacity * 255), c.R, c.G, c.B));
            b.Freeze();
            return b;
        }

        private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);

        private static Color Mix(Color x, Color y, double t) => Color.FromRgb(
            (byte)(x.R + (y.R - x.R) * t), (byte)(x.G + (y.G - x.G) * t), (byte)(x.B + (y.B - x.B) * t));
    }
}
