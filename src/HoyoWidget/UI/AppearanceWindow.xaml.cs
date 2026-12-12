using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HoyoWidget.Core;
using HoyoWidget.HoyoLab;
using Microsoft.Win32;

namespace HoyoWidget.UI
{
    /// <summary>
    /// Per-card look. Edits a working copy; Apply copies it to the card, Save = Apply + close,
    /// Cancel closes and keeps whatever was last applied.
    /// </summary>
    public partial class AppearanceWindow : Window
    {
        private readonly GameKind _game;
        private readonly CardSettings _card;
        private readonly CardSettings _sizeTarget;
        private readonly bool _stackMode;
        private readonly Action _applied;
        private readonly CardSettings _work;
        private readonly List<SwatchChoice> _swatches;
        private readonly List<ArtChoice> _art;
        private bool _loading = true;

        /// <param name="card">The game's appearance settings.</param>
        /// <param name="sizeTarget">Where size lives: the card itself, or the stack's settings in stack mode.</param>
        /// <param name="artUrls">Battle Chronicle art URL for each linked game.</param>
        /// <param name="applied">Re-applies the appearance to the card(s) after Apply/Save.</param>
        public AppearanceWindow(GameKind game, CardSettings card, CardSettings sizeTarget, bool stackMode,
            IReadOnlyDictionary<GameKind, string> artUrls, Action applied,
            List<string> openSections, Action saveOpenSections)
        {
            InitializeComponent();
            _game = game;
            _card = card;
            _sizeTarget = sizeTarget;
            _stackMode = stackMode;
            _applied = applied;
            _work = card.CloneAppearance();
            _work.Size = sizeTarget.Size;

            DialogChrome.Apply(this);
            Header.Text = GameInfo.DisplayName(game);
            GameDot.Fill = new SolidColorBrush(ThemeCatalog.Accent(game));
            MaxHeight = SystemParameters.WorkArea.Height - 40;
            SizeLabel.Text = stackMode ? "Size (whole tabbed card)" : "Size";

            _swatches = ThemeCatalog.Names.Select(n => new SwatchChoice(n, ThemeCatalog.Background(n, game))).ToList();
            Swatches.ItemsSource = _swatches;

            _art = GameInfo.All
                .Where(g => artUrls.ContainsKey(g) && !string.IsNullOrEmpty(artUrls[g]))
                .Select(g => new ArtChoice(g, artUrls[g]))
                .ToList();
            ArtGallery.ItemsSource = _art;
            NoArtText.Visibility = _art.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Loaded += async (_, __) =>
            {
                foreach (var a in _art)
                {
                    a.Status = "Loading…";
                    var img = await ImageLoader.LoadArtAsync(a.Url);
                    a.Image = img;
                    a.Status = img != null ? string.Empty : "Couldn't load: " + (ImageLoader.LastError(a.Url) ?? "unknown error");
                }
            };

            LoadControls();
            _loading = false;

            // Sections start closed the first time, then open as they were left (saved right away).
            foreach (var ex in new[] { SizeSection, BackgroundSection, AdjustSection })
            {
                var tag = (string)ex.Tag;
                ex.IsExpanded = openSections.Contains(tag);
                ex.Expanded += (_, __) => { openSections.Remove(tag); openSections.Add(tag); saveOpenSections(); };
                ex.Collapsed += (_, __) => { openSections.Remove(tag); saveOpenSections(); };
            }
        }

        /// <summary>One-line summary next to each section title, so closed sections still say what they hold.</summary>
        private void UpdateHints()
        {
            SizeHint.Text = _work.Size + (_work.Size == CardSize.Small && _work.HoverExpand ? " · Expands on hover" : string.Empty);
            BackgroundHint.Text = _work.Background switch
            {
                BackgroundKind.HoyoLabArt => "HoYoLAB art · " + GameInfo.DisplayName(ArtGame),
                BackgroundKind.CustomImage => "My picture",
                _ => "Colour · " + _work.ThemeName
            };
            AdjustHint.Text = _work.Background == BackgroundKind.Theme
                ? "Opacity " + Math.Round(_work.Opacity * 100) + "%"
                : "Darken " + Math.Round(_work.Dim * 100) + "% · Blur " + Math.Round(_work.Blur) + " · Opacity " + Math.Round(_work.Opacity * 100) + "%";
        }

        private GameKind ArtGame => _work.ArtFrom ?? _game;

        private void LoadControls()
        {
            _loading = true;
            SizeSmall.IsChecked = _work.Size == CardSize.Small;
            SizeMedium.IsChecked = _work.Size == CardSize.Medium;
            SizeLarge.IsChecked = _work.Size == CardSize.Large;
            HoverBox.IsChecked = _work.HoverExpand;
            BgThemes.IsChecked = _work.Background != BackgroundKind.CustomImage;
            BgPicture.IsChecked = _work.Background == BackgroundKind.CustomImage;
            FitFill.IsChecked = _work.Fit == ImageFit.Fill;
            FitWhole.IsChecked = _work.Fit == ImageFit.Fit;
            FitBanner.IsChecked = _work.Fit == ImageFit.Banner;
            PosTop.IsChecked = _work.Position == ImagePosition.Top;
            PosCenter.IsChecked = _work.Position == ImagePosition.Center;
            PosBottom.IsChecked = _work.Position == ImagePosition.Bottom;
            DimSlider.Value = _work.Dim * 100;
            BlurSlider.Value = _work.Blur;
            OpacitySlider.Value = _work.Opacity * 100;
            RefreshPanels();
            _loading = false;
        }

        private void RefreshPanels()
        {
            bool art = _work.Background == BackgroundKind.HoyoLabArt;
            bool pic = _work.Background == BackgroundKind.CustomImage;
            ThemesPanel.Visibility = !pic ? Visibility.Visible : Visibility.Collapsed;
            PicturePanel.Visibility = pic ? Visibility.Visible : Visibility.Collapsed;
            PictureName.Text = string.IsNullOrEmpty(_work.CustomImagePath) ? "No picture chosen" : Path.GetFileName(_work.CustomImagePath);
            DimSlider.IsEnabled = BlurSlider.IsEnabled = art || pic;
            PositionPanel.Visibility = _work.Fit == ImageFit.Fill ? Visibility.Visible : Visibility.Collapsed;
            foreach (var s in _swatches) s.IsSelected = !art && !pic && s.Name == _work.ThemeName;
            foreach (var a in _art) a.IsSelected = art && a.Game == ArtGame;
            UpdateHints();
        }

        private void MarkDirty()
        {
            if (_loading) return;
            ApplyButton.IsEnabled = true;
        }

        private void Changed(object sender, RoutedEventArgs e) => ReadControls();

        private void SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => ReadControls();

        private void ReadControls()
        {
            if (_loading) return;
            _work.Size = SizeSmall.IsChecked == true ? CardSize.Small : SizeLarge.IsChecked == true ? CardSize.Large : CardSize.Medium;
            _work.HoverExpand = HoverBox.IsChecked == true;
            if (BgPicture.IsChecked == true)
            {
                if (_work.Background != BackgroundKind.CustomImage)
                {
                    // Coming from Themes: art used "whole picture at top"; start pictures on Fill.
                    _work.Background = BackgroundKind.CustomImage;
                    _work.Fit = ImageFit.Fill;
                    _loading = true;
                    FitFill.IsChecked = true;
                    _loading = false;
                }
                _work.Fit = FitBanner.IsChecked == true ? ImageFit.Banner : FitWhole.IsChecked == true ? ImageFit.Fit : ImageFit.Fill;
            }
            else if (_work.Background == BackgroundKind.CustomImage)
            {
                _work.Background = BackgroundKind.Theme; // back to Themes: start on the chosen colour
            }
            _work.Position = PosTop.IsChecked == true ? ImagePosition.Top : PosBottom.IsChecked == true ? ImagePosition.Bottom : ImagePosition.Center;
            _work.Dim = DimSlider.Value / 100.0;
            _work.Blur = BlurSlider.Value;
            _work.Opacity = OpacitySlider.Value / 100.0;
            RefreshPanels();
            MarkDirty();
        }

        private void Swatch_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Tag is string name)
            {
                _work.ThemeName = name;
                _work.Background = BackgroundKind.Theme;
                RefreshPanels();
                MarkDirty();
            }
        }

        private void Art_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Tag is GameKind g)
            {
                _work.ArtFrom = g == _game ? (GameKind?)null : g;
                _work.Background = BackgroundKind.HoyoLabArt;
                _work.Fit = ImageFit.Fit; // HoYoLAB art is always the whole picture at the top
                _work.Position = ImagePosition.Top;
                RefreshPanels();
                MarkDirty();
            }
        }

        private void Choose_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Choose a background picture",
                Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|All files|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            var copy = ImageLoader.ImportPicture(dlg.FileName);
            if (copy == null)
            {
                MessageBox.Show(this, "That picture couldn't be opened. Try a PNG or JPG.", "HoyoWidget",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _work.CustomImagePath = copy;
            RefreshPanels();
            MarkDirty();
        }

        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            var d = new CardSettings();
            _work.CopyAppearanceFrom(d);
            LoadControls();
            ApplyButton.IsEnabled = true;
        }

        private void Apply_Click(object sender, RoutedEventArgs e) => ApplyChanges();

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            ApplyChanges();
            DialogResult = true;
        }

        private void ApplyChanges()
        {
            var cardSize = _card.Size;
            _card.CopyAppearanceFrom(_work);
            if (_stackMode) _card.Size = cardSize; // in stack mode, size belongs to the stack
            _sizeTarget.Size = _work.Size;
            _applied();
            ApplyButton.IsEnabled = false;
        }

        // ---------------- item models ----------------

        public sealed class SwatchChoice : INotifyPropertyChanged
        {
            private bool _selected;

            public SwatchChoice(string name, Brush brush)
            {
                Name = name;
                Brush = brush;
            }

            public string Name { get; }
            public Brush Brush { get; }

            public bool IsSelected
            {
                get => _selected;
                set { _selected = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected))); }
            }

            public event PropertyChangedEventHandler? PropertyChanged;
        }

        public sealed class ArtChoice : INotifyPropertyChanged
        {
            private ImageSource? _image;
            private string _status = string.Empty;
            private bool _selected;

            public ArtChoice(GameKind game, string url)
            {
                Game = game;
                Url = url;
                Name = GameInfo.DisplayName(game);
            }

            public GameKind Game { get; }
            public string Url { get; }
            public string Name { get; }
            public bool IsAvailable => true;

            public ImageSource? Image
            {
                get => _image;
                set { _image = value; Raise(); }
            }

            public string Status
            {
                get => _status;
                set { _status = value; Raise(); }
            }

            public bool IsSelected
            {
                get => _selected;
                set { _selected = value; Raise(); }
            }

            public event PropertyChangedEventHandler? PropertyChanged;

            private void Raise([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
        }
    }
}
