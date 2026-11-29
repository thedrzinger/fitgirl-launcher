using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FitGirlLauncher.Services;
using FitGirlLauncher.ViewModels;

namespace FitGirlLauncher.Views;

/// <summary>
/// Full-size screenshot gallery on a black backdrop. Left/Right arrows (keys, on-screen
/// buttons or the mouse wheel) page through the game's screenshots, Esc closes. The
/// already-downloaded strip thumbnail shows instantly while the full-res image loads.
/// </summary>
public class ScreenshotWindow : Window
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    private readonly IReadOnlyList<ScreenshotItem> _items;
    private readonly string _gameTitle;
    /// <summary>Full-res images decoded in this window, so paging back is instant.</summary>
    private readonly Dictionary<int, ImageSource> _full = new();
    private readonly Image _image;
    private readonly ProgressBar _spinner;
    private readonly TextBlock _error;
    private readonly TextBlock _counter;
    private readonly Button _prev;
    private readonly Button _next;
    private int _index;

    public ScreenshotWindow(IReadOnlyList<ScreenshotItem> items, int startIndex, string gameTitle)
    {
        _items = items;
        _gameTitle = gameTitle;
        _index = Math.Clamp(startIndex, 0, Math.Max(0, items.Count - 1));

        Width = 1120;
        Height = 700;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowTheme.ApplyDark(this);
        Background = Brushes.Black;

        _image = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(8) };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        _image.MouseLeftButtonUp += (_, _) => Step(+1);

        _spinner = new ProgressBar
        {
            IsIndeterminate = true,
            Width = 160,
            Height = 6,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 40)
        };
        _error = new TextBlock
        {
            Text = "Couldn't load this screenshot.",
            Foreground = Brushes.Gray,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed
        };
        _counter = new TextBlock
        {
            Foreground = Brushes.White,
            FontSize = 13,
            Opacity = 0.8,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 12)
        };
        _prev = MakeArrow("‹", HorizontalAlignment.Left, -1);
        _next = MakeArrow("›", HorizontalAlignment.Right, +1);

        var host = new Grid();
        host.Children.Add(_image);
        host.Children.Add(_spinner);
        host.Children.Add(_error);
        host.Children.Add(_counter);
        host.Children.Add(_prev);
        host.Children.Add(_next);
        Content = host;

        PreviewKeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Left:
                    Step(-1);
                    e.Handled = true;
                    break;
                case Key.Right:
                case Key.Space:
                    Step(+1);
                    e.Handled = true;
                    break;
                case Key.Escape:
                    Close();
                    e.Handled = true;
                    break;
            }
        };
        MouseWheel += (_, e) => Step(e.Delta > 0 ? -1 : +1);

        Loaded += (_, _) => Show(_index);
    }

    private Button MakeArrow(string glyph, HorizontalAlignment side, int direction)
    {
        var button = new Button
        {
            Content = new TextBlock
            {
                Text = glyph,
                FontSize = 44,
                Foreground = Brushes.White,
                Margin = new Thickness(0, -10, 0, 0)
            },
            Width = 56,
            Height = 96,
            Padding = new Thickness(0),
            Margin = new Thickness(12),
            HorizontalAlignment = side,
            VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(0x66, 0x20, 0x20, 0x20)),
            BorderThickness = new Thickness(0),
            Focusable = false, // keep the arrow keys going to the window
            ToolTip = direction < 0 ? "Previous (←)" : "Next (→)"
        };
        button.Click += (_, _) => Step(direction);
        return button;
    }

    private void Step(int direction)
    {
        if (_items.Count < 2)
            return;
        // Wrap around so kids can keep clicking "next" forever.
        Show((_index + direction + _items.Count) % _items.Count);
    }

    private async void Show(int index)
    {
        if (_items.Count == 0)
            return;
        _index = index;
        var item = _items[index];

        Title = $"{_gameTitle} — screenshot {index + 1} of {_items.Count}";
        _counter.Text = _items.Count > 1 ? $"{index + 1} / {_items.Count}" : "";
        var arrows = _items.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        _prev.Visibility = arrows;
        _next.Visibility = arrows;
        _error.Visibility = Visibility.Collapsed;

        if (_full.TryGetValue(index, out var cached))
        {
            _image.Source = cached;
            _spinner.Visibility = Visibility.Collapsed;
            return;
        }

        // Instant preview from the strip thumbnail, then swap in the full-res one.
        _image.Source = item.Thumb;
        _spinner.Visibility = Visibility.Visible;

        var full = await LoadAsync(item.FullUrl);
        if (_index != index)
            return; // the user moved on while this was loading
        _spinner.Visibility = Visibility.Collapsed;
        if (full is null)
        {
            if (_image.Source is null)
                _error.Visibility = Visibility.Visible;
            return;
        }
        _full[index] = full;
        _image.Source = full;
    }

    // A BitmapImage pointed at a web Uri cannot be Frozen (its HTTP stream stays
    // open) — download the bytes and decode from a stream instead.
    private static async Task<BitmapImage?> LoadAsync(string url)
    {
        try
        {
            var bytes = await Http.GetByteArrayAsync(url);
            return await Task.Run(() =>
            {
                var image = new BitmapImage();
                image.BeginInit();
                // (No IgnoreImageCache — see DecodeImage note in GameDetailViewModel.)
                image.CacheOption = BitmapCacheOption.OnLoad;
                using var stream = new MemoryStream(bytes);
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            });
        }
        catch
        {
            return null;
        }
    }
}
