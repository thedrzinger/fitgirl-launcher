using System.IO;
using System.Net.Http;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FitGirlLauncher.Models;

namespace FitGirlLauncher.ViewModels;

/// <summary>
/// The in-app screenshot popup (an overlay on the main window, background blurred).
/// Pages through a game's screenshots; the strip thumbnail shows instantly while the
/// full-resolution image downloads. Close with the ×, a click on the backdrop, or Esc.
/// </summary>
public class ScreenshotViewerViewModel : ObservableObject
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    private readonly IReadOnlyList<ScreenshotItem> _items;
    /// <summary>Full-res images decoded while this popup is open, so paging back is instant.</summary>
    private readonly Dictionary<int, ImageSource> _full = new();
    private int _index;

    public ScreenshotViewerViewModel(IReadOnlyList<ScreenshotItem> items, int startIndex, string gameTitle, Action close)
    {
        _items = items;
        GameTitle = gameTitle;
        _index = Math.Clamp(startIndex, 0, Math.Max(0, items.Count - 1));
        CloseCommand = new RelayCommand(_ => close());
        NextCommand = new RelayCommand(_ => Step(+1));
        PreviousCommand = new RelayCommand(_ => Step(-1));
        _ = ShowAsync(_index);
    }

    public string GameTitle { get; }
    public RelayCommand CloseCommand { get; }
    public RelayCommand NextCommand { get; }
    public RelayCommand PreviousCommand { get; }

    public bool HasMany => _items.Count > 1;

    public string Counter => $"{_index + 1} / {_items.Count}";

    private ImageSource? _image;
    public ImageSource? Image
    {
        get => _image;
        private set => SetProperty(ref _image, value);
    }

    private bool _isLoading;
    /// <summary>Full-res image still downloading (the thumbnail may already be showing).</summary>
    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    private bool _failed;
    public bool Failed
    {
        get => _failed;
        private set => SetProperty(ref _failed, value);
    }

    /// <summary>Wraps around, so kids can keep pressing "next".</summary>
    public void Step(int direction)
    {
        if (_items.Count < 2)
            return;
        _ = ShowAsync((_index + direction + _items.Count) % _items.Count);
    }

    private async Task ShowAsync(int index)
    {
        if (_items.Count == 0)
            return;
        _index = index;
        OnPropertyChanged(nameof(Counter));
        Failed = false;

        if (_full.TryGetValue(index, out var cached))
        {
            Image = cached;
            IsLoading = false;
            return;
        }

        Image = _items[index].Thumb; // instant low-res preview
        IsLoading = true;
        var full = await LoadAsync(_items[index].FullUrl);
        if (_index != index)
            return; // moved on while this was loading
        IsLoading = false;
        if (full is null)
        {
            Failed = Image is null;
            return;
        }
        _full[index] = full;
        Image = full;
    }

    // A BitmapImage pointed at a web Uri can't be frozen (its stream stays open), so
    // download the bytes and decode from memory instead.
    private static async Task<ImageSource?> LoadAsync(string url)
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
                return (ImageSource)image;
            });
        }
        catch
        {
            return null;
        }
    }
}
