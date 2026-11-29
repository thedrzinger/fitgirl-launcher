using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FitGirlLauncher.Models;
using FitGirlLauncher.Services;
using FitGirlLauncher.Views;

namespace FitGirlLauncher.ViewModels;

/// <summary>One entry in the screenshot strip — a small thumb URL for the strip and the
/// full-res URL for click-to-enlarge, plus the lazily-loaded thumbnail image.</summary>
public class ScreenshotItem : ObservableObject
{
    private ImageSource? _thumb;

    public ScreenshotItem(string thumbUrl, string fullUrl)
    {
        ThumbUrl = thumbUrl;
        FullUrl = fullUrl;
    }

    /// <summary>Small (600x338) URL used to fill the strip thumbnail.</summary>
    public string ThumbUrl { get; }

    /// <summary>Full-res (1920x1080) URL, opened when the thumbnail is clicked.</summary>
    public string FullUrl { get; }

    /// <summary>Null until the thumbnail has finished downloading (placeholder shows meanwhile).</summary>
    public ImageSource? Thumb
    {
        get => _thumb;
        set => SetProperty(ref _thumb, value);
    }
}

/// <summary>One choice in the game page's version picker (one repack folder).</summary>
public class VersionOption : ObservableObject
{
    private readonly GameDetailViewModel _owner;
    private bool _isSelected;
    private long? _bytes;

    public VersionOption(GameVersion version, GameDetailViewModel owner)
    {
        Version = version;
        _owner = owner;
    }

    public GameVersion Version { get; }
    public string Label => Version.Label;

    /// <summary>Plain-language note for unusual versions, shown under the label.</summary>
    public string Note => Version.IsSwitch
        ? "Made for Nintendo Switch emulation — may not install or run like a normal PC game."
        : "";

    public string FolderName => Version.FolderName;

    /// <summary>"kids · 4.9 GB" — which library folder it's in, and its installer size.</summary>
    public string Detail => _bytes is { } b
        ? $"{Version.LibraryFolderName} · {GameDetailViewModel.FormatSize(b)}"
        : $"{Version.LibraryFolderName} · measuring…";

    public long? Bytes
    {
        get => _bytes;
        set
        {
            if (SetProperty(ref _bytes, value))
                OnPropertyChanged(nameof(Detail));
        }
    }

    /// <summary>Bound two-way to the radio button; picking it switches the game's version.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (value && !_isSelected)
                _owner.SelectVersion(this);
        }
    }

    /// <summary>Sets the radio state without triggering a switch (used by the owner).</summary>
    internal bool IsSelectedSilently
    {
        set
        {
            if (_isSelected == value)
                return;
            _isSelected = value;
            OnPropertyChanged(nameof(IsSelected));
        }
    }
}

/// <summary>
/// The game detail page. Steam data is cache-first: only the first open of a game
/// (or an explicit Refresh) hits the network — see SteamDetailStore. NotOnSteam is
/// re-checked on open rather than served from cache, because the old literal search
/// produced false negatives for titles with punctuation ("Volkolak - The Will of Gods").
/// </summary>
public class GameDetailViewModel : ObservableObject
{
    private readonly GameEntry _game;
    private readonly SteamDetailStore _steamStore;
    private readonly SteamDetailsService _steamService;
    private readonly Action<GameEntry> _launch;
    private readonly Action _close;
    private bool _fetchInFlight;

    /// <summary>Session-wide thumbnail cache so going back and forth doesn't re-download.</summary>
    private static readonly ConcurrentDictionary<string, ImageSource> ThumbnailCache = new();

    private readonly Action<GameEntry>? _versionChosen;
    private readonly Action<IReadOnlyList<ScreenshotItem>, int, string>? _openViewer;

    public GameDetailViewModel(GameEntry game, SteamDetailStore steamStore, SteamDetailsService steamService,
        Action<GameEntry> launch, Action close, Action<GameEntry>? versionChosen = null,
        Action<IReadOnlyList<ScreenshotItem>, int, string>? openViewer = null)
    {
        _openViewer = openViewer;
        _game = game;
        _steamStore = steamStore;
        _steamService = steamService;
        _launch = launch;
        _close = close;
        _versionChosen = versionChosen;
        foreach (var version in game.Versions)
            VersionOptions.Add(new VersionOption(version, this) { IsSelectedSilently = version == game.SelectedVersion });

        BackCommand = new RelayCommand(_ => _close());
        LaunchCommand = new RelayCommand(_ => Launch());
        // Refresh keeps a good or hand-picked match (reloads that App ID); anything
        // else — not found, failed, doubtful — searches Steam again.
        RefreshCommand = new RelayCommand(_ => _ = FetchAsync(
            research: !(_game.ManualMatch || (_game.SteamLookupStatus == SteamLookupStatus.Found && !_game.MatchDoubtful))));
        ConfirmMatchCommand = new RelayCommand(_ =>
        {
            _game.ManualMatch = true;
            _steamStore.Save(_game.FolderName, SteamDetailStore.ToRecord(_game));
        });
        OpenScreenshotCommand = new RelayCommand(p => OpenScreenshot(p as ScreenshotItem));
        FixSteamMatchCommand = new RelayCommand(_ => _ = PickSteamMatchAsync());

        _game.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(GameEntry.ArtLoading):
                    OnPropertyChanged(nameof(ArtLoading));
                    break;
                case nameof(GameEntry.LastFetchedUtc):
                    OnPropertyChanged(nameof(FetchedLine));
                    break;
                case nameof(GameEntry.StoreName):
                case nameof(GameEntry.SteamAppId):
                    OnPropertyChanged(nameof(StoreLine));
                    OnPropertyChanged(nameof(DoubtfulText));
                    break;
                case nameof(GameEntry.MatchDoubtful):
                case nameof(GameEntry.ManualMatch):
                    OnPropertyChanged(nameof(ShowDoubtful));
                    OnPropertyChanged(nameof(DoubtfulText));
                    break;
                case nameof(GameEntry.StorageMb):
                    UpdateSpace();
                    break;
                case nameof(GameEntry.Genres):
                case nameof(GameEntry.ReleaseDate):
                case nameof(GameEntry.AgeRating):
                case nameof(GameEntry.AgeRatingNotes):
                    OnPropertyChanged(nameof(Genres));
                    OnPropertyChanged(nameof(ReleaseLine));
                    OnPropertyChanged(nameof(AgeRating));
                    OnPropertyChanged(nameof(AgeRatingTip));
                    OnPropertyChanged(nameof(AgeRatingBrush));
                    break;
                // A manual "Fix Steam match" swap changes these while the page is
                // open. The fetch path manages the strip/banners itself, so skip
                // it mid-fetch.
                case nameof(GameEntry.ScreenshotUrls):
                    if (!_fetchInFlight && !_pickerOpen)
                        _ = ReloadScreenshotsAsync();
                    break;
                case nameof(GameEntry.SteamLookupStatus):
                    if (!_fetchInFlight && !_pickerOpen)
                    {
                        ShowNotFound = _game.SteamLookupStatus == SteamLookupStatus.NotOnSteam;
                        ShowFailed = _game.SteamLookupStatus == SteamLookupStatus.Failed;
                    }
                    break;
            }
        };

        if (_game.SteamLookupStatus == SteamLookupStatus.Found)
        {
            // Cached — show it, no network.
            _ = LoadThumbnailsAsync();
            if (_game.MatchDoubtful && _game.MatcherVersion < SteamDetailStore.CurrentMatcherVersion)
            {
                // Matched by the old take-the-first-hit logic under a name that doesn't
                // fit: search again once with the smarter matcher.
                _ = FetchAsync(research: true);
            }
            else if (_game.Genres is null)
            {
                // Cached before genres/ratings/storage were stored: reload the same
                // App ID once to pick them up (the strip is rebuilt when it lands).
                _ = FetchAsync(research: false);
            }
        }
        else
        {
            // NotFetched (first open), Failed (retry), or NotOnSteam (re-check — see class note).
            _ = FetchAsync(research: true);
        }

        _ = MeasureRepackAsync();
    }

    public RelayCommand ConfirmMatchCommand { get; }

    private bool _pickerOpen;

    /// <summary>
    /// "Wrong game?" / "Pick the right game…": opens the picker, then refreshes the
    /// whole page in one go once it closes with a new pick — screenshots, backdrop,
    /// banners, space check. (Reacting to each field while the picker applied them
    /// one by one left the previous game's pictures on screen until Refresh.)
    /// </summary>
    private async Task PickSteamMatchAsync()
    {
        var fetchedBefore = _game.LastFetchedUtc;
        _pickerOpen = true;
        try
        {
            new SteamMatchWindow(_game, _steamStore)
            {
                Owner = Application.Current.MainWindow
            }.ShowDialog();
        }
        finally
        {
            _pickerOpen = false;
        }

        if (_game.LastFetchedUtc == fetchedBefore)
            return; // closed without picking anything

        ShowNotFound = _game.SteamLookupStatus == SteamLookupStatus.NotOnSteam;
        ShowFailed = false;
        UpdateSpace();
        OnPropertyChanged(nameof(ShowDoubtful));
        OnPropertyChanged(nameof(DoubtfulText));
        await ReloadScreenshotsAsync();
    }

    // ── Doubtful Steam match ──

    public bool ShowDoubtful => _game.MatchDoubtful || SizeMismatch;

    /// <summary>Steam's install size is far smaller than the (compressed!) installer
    /// files — e.g. a 132 MB free game matched to a 4.9 GB repack. Whatever the names
    /// say, that's almost certainly a different game.</summary>
    private bool SizeMismatch =>
        !_game.ManualMatch &&
        _game.SteamLookupStatus == SteamLookupStatus.Found &&
        _game.StorageMb is { } mb && SelectedRepackBytes is { } r &&
        mb * 1024L * 1024L < r / 2;

    public string DoubtfulText => SizeMismatch && !_game.MatchDoubtful
        ? $"Steam's “{_game.StoreName}” only needs about {FormatSize(_game.StorageMb!.Value * 1024L * 1024L)}, " +
          $"but this game's installer files are {FormatSize(SelectedRepackBytes!.Value)}. " +
          "The description, screenshots and age rating are probably for a different game."
        : $"Steam lists this as “{_game.StoreName}”, which doesn't look like “{_game.CleanTitle}”. " +
          "The description, screenshots and age rating might belong to a different game.";

    // ── Versions (same game in several folders) ──

    /// <summary>One radio option per folder; empty-looking (hidden) when there's only one.</summary>
    public ObservableCollection<VersionOption> VersionOptions { get; } = new();

    public bool HasMultipleVersions => _game.HasMultipleVersions;

    /// <summary>For a game whose only folder is a Switch repack (the version picker,
    /// which carries the same note, isn't shown then).</summary>
    public string SingleVersionNote =>
        !_game.HasMultipleVersions && _game.SelectedVersion.IsSwitch
            ? "This is a Nintendo Switch repack — made for Switch emulation, so it may not install or run like a normal PC game."
            : "";

    public string VersionsHeader => $"{_game.Versions.Count} versions of this game";

    /// <summary>Called by a VersionOption when the user picks it.</summary>
    internal void SelectVersion(VersionOption option)
    {
        foreach (var o in VersionOptions)
            o.IsSelectedSilently = ReferenceEquals(o, option);
        if (_game.SelectedVersion == option.Version)
            return;
        _game.SelectedVersion = option.Version;
        _versionChosen?.Invoke(_game);
        UpdateSpace();
    }

    // ── Disk space ──

    private bool _spaceKnown;

    /// <summary>Installer size of the selected version (null until measured).</summary>
    private long? SelectedRepackBytes =>
        VersionOptions.FirstOrDefault(o => o.Version == _game.SelectedVersion)?.Bytes;

    /// <summary>One row per local drive: its free space and whether the game should fit.</summary>
    public record DriveSpace(string Name, string FreeText, bool Enough);

    public ObservableCollection<DriveSpace> Drives { get; } = new();

    private string _spaceText = "";
    public string SpaceText
    {
        get => _spaceText;
        private set => SetProperty(ref _spaceText, value);
    }

    private bool _noDriveFits;
    /// <summary>No local drive has the space the installed game is expected to need.</summary>
    public bool NoDriveFits
    {
        get => _noDriveFits;
        private set => SetProperty(ref _noDriveFits, value);
    }

    public bool HasSpaceInfo => _spaceKnown;

    /// <summary>Expected installed size in bytes: Steam's "Storage:" requirement when we
    /// have it (never less than the installer files — an install can't be smaller than its
    /// compressed repack), otherwise a rough 2.5× the repack.</summary>
    private long? NeededBytes =>
        _game.StorageMb is { } mb ? Math.Max(mb * 1024L * 1024L, SelectedRepackBytes ?? 0)
        : SelectedRepackBytes is { } r ? (long)(r * 2.5)
        : null;

    private bool SteamSizeUsed =>
        _game.StorageMb is { } mb && mb * 1024L * 1024L >= (SelectedRepackBytes ?? 0);

    /// <summary>Sizes every version's folder (selected one first), one at a time so a
    /// network drive isn't hammered. Updates the space line as soon as the selected one lands.</summary>
    private async Task MeasureRepackAsync()
    {
        var ordered = VersionOptions
            .OrderByDescending(o => o.Version == _game.SelectedVersion)
            .ToList();
        foreach (var option in ordered)
        {
            var folder = option.Version.FolderPath;
            option.Bytes = await Task.Run(() =>
            {
                try
                {
                    return (long?)new DirectoryInfo(folder)
                        .EnumerateFiles("*", SearchOption.AllDirectories)
                        .Sum(f => f.Length);
                }
                catch
                {
                    return null;
                }
            });
            if (option.Version == _game.SelectedVersion)
                UpdateSpace();
        }
    }

    private void UpdateSpace()
    {
        var needed = NeededBytes;
        if (needed is null)
            return;

        var parts = new List<string>
        {
            SteamSizeUsed
                ? $"Needs about {FormatSize(needed.Value)} once installed (from Steam)"
                : $"Needs at least {FormatSize(needed.Value)} once installed (estimate)"
        };
        if (SelectedRepackBytes is { } r)
            parts.Add($"installer files: {FormatSize(r)}");
        SpaceText = string.Join(" · ", parts);

        Drives.Clear();
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (!drive.IsReady || drive.DriveType != DriveType.Fixed)
                    continue;
                var free = drive.AvailableFreeSpace;
                Drives.Add(new DriveSpace(drive.Name.TrimEnd('\\'), $"{FormatSize(free)} free", free >= needed.Value));
            }
        }
        catch
        {
            // Drive enumeration failed — show the size line without the drive list.
        }
        NoDriveFits = Drives.Count > 0 && Drives.All(d => !d.Enough);
        _spaceKnown = true;
        OnPropertyChanged(nameof(HasSpaceInfo));
        OnPropertyChanged(nameof(ShowDoubtful));
        OnPropertyChanged(nameof(DoubtfulText));
    }

    public static string FormatSize(long bytes)
    {
        const double gb = 1024d * 1024 * 1024;
        return bytes >= gb * 10 ? $"{bytes / gb:0} GB"
            : bytes >= gb ? $"{bytes / gb:0.0} GB"
            : $"{bytes / (1024d * 1024):0} MB";
    }

    private void Launch()
    {
        if (NoDriveFits && NeededBytes is { } needed &&
            !UiDialogs.Confirm(
                $"This game needs about {FormatSize(needed)} once it's installed, and none of your drives has that much free space.\n\n" +
                "The installer will probably fail partway through. Run it anyway?"))
            return;
        _launch(_game);
    }

    public GameEntry Game => _game;
    public string Title => _game.CleanTitle;
    public bool ArtLoading => _game.ArtLoading;
    public string LaunchText => "Run installer";

    public string FetchedLine => _game.LastFetchedUtc > DateTime.MinValue
        ? $"Steam details fetched {new DateTime(_game.LastFetchedUtc.Ticks, DateTimeKind.Utc).ToLocalTime():MMM d, yyyy HH:mm}"
        : "";

    /// <summary>"On Steam as "…" — doubles as a wrong-match tripwire (the folder title
    /// and the store title side by side).</summary>
    public string StoreLine
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_game.StoreName))
                return "";
            return _game.SteamAppId is { } id
                ? $"On Steam as “{_game.StoreName}” — App ID {id}"
                : $"On Steam as “{_game.StoreName}”";
        }
    }

    public IReadOnlyList<string> Genres => _game.Genres ?? (IReadOnlyList<string>)Array.Empty<string>();

    public string ReleaseLine => string.IsNullOrWhiteSpace(_game.ReleaseDate) ? "" : $"Released {_game.ReleaseDate}";

    public string AgeRating => _game.AgeRating ?? "";

    public string? AgeRatingTip => string.IsNullOrWhiteSpace(_game.AgeRatingNotes)
        ? "Age rating from the game's Steam store page"
        : $"Contains: {_game.AgeRatingNotes}";

    private static readonly Brush KidBrush = Frozen(0x4C, 0xC3, 0x8A);    // under 10
    private static readonly Brush TweenBrush = Frozen(0x4F, 0xA3, 0xFF);  // 10–12
    private static readonly Brush TeenBrush = Frozen(0xE0, 0xA1, 0x1B);   // 13–16
    private static readonly Brush MatureBrush = Frozen(0xE5, 0x48, 0x4D); // 17+

    /// <summary>Badge color by minimum age: green (everyone) → blue → amber → red (mature).</summary>
    public Brush AgeRatingBrush => MinimumAge(_game.AgeRating) switch
    {
        < 10 => KidBrush,
        < 13 => TweenBrush,
        < 17 => TeenBrush,
        _ => MatureBrush
    };

    private static int MinimumAge(string? label)
    {
        if (string.IsNullOrWhiteSpace(label))
            return 0;
        if (label.StartsWith("ESRB E10", StringComparison.Ordinal)) return 10;
        if (label.StartsWith("ESRB E", StringComparison.Ordinal)) return 0;
        if (label.StartsWith("ESRB T", StringComparison.Ordinal)) return 13;
        if (label.StartsWith("ESRB M", StringComparison.Ordinal)) return 17;
        if (label.StartsWith("ESRB AO", StringComparison.Ordinal)) return 18;
        // "PEGI 12" / "Ages 17+": first number in the label.
        var digits = new string(label.SkipWhile(c => !char.IsDigit(c)).TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(digits, out var age) ? age : 0;
    }

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private ImageSource? _backdropImage;
    /// <summary>First screenshot, shown blurred behind the page header.</summary>
    public ImageSource? BackdropImage
    {
        get => _backdropImage;
        private set => SetProperty(ref _backdropImage, value);
    }

    public RelayCommand BackCommand { get; }
    public RelayCommand LaunchCommand { get; }
    public RelayCommand RefreshCommand { get; }
    public RelayCommand OpenScreenshotCommand { get; }
    public RelayCommand FixSteamMatchCommand { get; }

    public ObservableCollection<ScreenshotItem> Screenshots { get; } = new();
    public bool HasScreenshots => Screenshots.Count > 0;

    private bool _isLoading;
    public bool IsLoading
    {
        get => _isLoading;
        set => SetProperty(ref _isLoading, value);
    }

    private bool _showNotFound;
    public bool ShowNotFound
    {
        get => _showNotFound;
        set => SetProperty(ref _showNotFound, value);
    }

    private bool _showFailed;
    public bool ShowFailed
    {
        get => _showFailed;
        set => SetProperty(ref _showFailed, value);
    }

    private string _failMessage = "";
    public string FailMessage
    {
        get => _failMessage;
        set => SetProperty(ref _failMessage, value);
    }

    /// <summary>Fetches from the network, persists the result, and updates the page state.</summary>
    private async Task FetchAsync(bool research)
    {
        if (_fetchInFlight)
            return;
        _fetchInFlight = true;
        IsLoading = true;
        ShowNotFound = false;
        ShowFailed = false;
        try
        {
            var title = _game.CleanTitle;
            var appId = _game.SteamAppId;
            var knownName = _game.StoreName;
            var manual = _game.ManualMatch;
            var result = !research && appId is { } id
                ? await Task.Run(() => _steamService.RefreshAppAsync(id, knownName, manual))
                : await Task.Run(() => _steamService.ResolveAsync(title));
            _steamStore.ApplyTo(_game, result);

            ShowNotFound = result.Status == SteamLookupStatus.NotOnSteam;

            // Rebuild (not append) — a Refresh on an already-loaded page used to
            // double up the strip.
            await ReloadScreenshotsAsync();
        }
        catch (Exception ex)
        {
            // Record the failure but keep any previously fetched data on the page.
            _game.SteamLookupStatus = SteamLookupStatus.Failed;
            _game.LastFetchedUtc = DateTime.UtcNow;
            _steamStore.Save(_game.FolderName, SteamDetailStore.ToRecord(_game));
            FailMessage = ex.Message;
            ShowFailed = true;
        }
        finally
        {
            _fetchInFlight = false;
            IsLoading = false;
        }
    }

    /// <summary>Rebuilds the screenshot strip from the game's current URLs — used when a
    /// manual "Fix Steam match" swap changes them while the page is open
    /// (LoadThumbnailsAsync only appends, so clear first).</summary>
    private async Task ReloadScreenshotsAsync()
    {
        Screenshots.Clear();
        OnPropertyChanged(nameof(HasScreenshots));
        if (_game.SteamLookupStatus == SteamLookupStatus.Found)
            await LoadThumbnailsAsync();
        else
            BackdropImage = null;
    }

    /// <summary>Adds all screenshots to the strip (as placeholders) and fills in thumbnails as they land.</summary>
    private async Task LoadThumbnailsAsync()
    {
        var urls = _game.ScreenshotUrls;
        if (urls.Count == 0)
            return;

        // Pair each full-res URL with its smaller thumbnail (falls back to full-res when
        // the cache predates thumb support).
        var thumbs = _game.ScreenshotThumbUrls;
        var items = urls.Select((full, i) => new ScreenshotItem(
            i < thumbs.Count ? thumbs[i] : full,
            full)).ToList();
        foreach (var item in items)
            Screenshots.Add(item);
        OnPropertyChanged(nameof(HasScreenshots));

        var loads = items.Select(async (item, i) =>
        {
            var thumb = await DownloadThumbnailAsync(item.ThumbUrl);
            if (thumb is not null)
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    item.Thumb = thumb;
                    // Only if this strip is still the live one (a reload may have replaced it).
                    if (i == 0 && Screenshots.Count > 0 && ReferenceEquals(Screenshots[0], item))
                        BackdropImage = thumb;
                });
        }).ToList();

        await Task.WhenAll(loads);
    }

    private static readonly HttpClient ThumbHttp = new()
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    /// <summary>
    /// Downloads the bytes and decodes them off the UI thread. A BitmapImage pointed
    /// straight at a web Uri cannot be Frozen ("This Freezable cannot be frozen") because
    /// its HTTP stream stays open — decoding from a MemoryStream is freezable, and
    /// freezing is required to hand the image to the UI thread.
    /// </summary>
    private static async Task<ImageSource?> DownloadThumbnailAsync(string url)
    {
        if (ThumbnailCache.TryGetValue(url, out var cached))
            return cached;
        try
        {
            var bytes = await ThumbHttp.GetByteArrayAsync(url);
            var image = await Task.Run(() => DecodeImage(bytes));
            ThumbnailCache[url] = image;
            return image;
        }
        catch
        {
            return null; // keep the placeholder rather than breaking the strip
        }
    }

    private static ImageSource DecodeImage(byte[] bytes)
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        // NOTE: do NOT set BitmapCreateOptions.IgnoreImageCache here — with a
        // StreamSource (no UriSource) WPF's FinalizeCreation tries to evict a
        // null Uri from the imaging cache and throws ArgumentNullException.
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        using var stream = new MemoryStream(bytes);
        bmp.StreamSource = stream;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private void OpenScreenshot(ScreenshotItem? item)
    {
        if (item is null)
            return;
        var items = Screenshots.ToList();
        var index = Math.Max(0, items.IndexOf(item));
        _openViewer?.Invoke(items, index, Title);
    }
}
