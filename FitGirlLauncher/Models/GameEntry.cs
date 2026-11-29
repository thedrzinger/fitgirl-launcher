using System.Windows.Media;

namespace FitGirlLauncher.Models;

/// <summary>
/// One game in the library (one tile), plus its runtime state. Usually backed by a
/// single repack folder; when the same title exists in several folders (variant tags,
/// or a copy in more than one library folder) they're all <see cref="Versions"/> of
/// this one game and the user picks which to install.
/// </summary>
public class GameEntry : ObservableObject
{
    public GameEntry(string cleanTitle, IEnumerable<GameVersion> versions)
    {
        CleanTitle = cleanTitle;
        Versions = versions
            .OrderBy(v => v.SortRank)
            .ThenBy(v => v.LibraryFolderIndex)
            .ThenBy(v => v.FolderName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (Versions.Count == 0)
            throw new ArgumentException("A game needs at least one folder.", nameof(versions));
        _selectedVersion = Versions[0];
    }

    /// <summary>Single-folder convenience constructor.</summary>
    public GameEntry(string folderName, string folderPath, string cleanTitle)
        : this(cleanTitle, new[] { new GameVersion(folderName, folderPath, "", "Library", 0, DateTime.MinValue) })
    {
    }

    /// <summary>All folders for this game, default choice first (plain PC repack, then
    /// other PC variants, then Switch).</summary>
    public IReadOnlyList<GameVersion> Versions { get; }

    public bool HasMultipleVersions => Versions.Count > 1;

    public string VersionCountText => $"{Versions.Count} versions";

    private GameVersion _selectedVersion;
    /// <summary>The folder that Install runs and "Open containing folder" opens.</summary>
    public GameVersion SelectedVersion
    {
        get => _selectedVersion;
        set
        {
            if (value is null || !Versions.Contains(value))
                return;
            if (SetProperty(ref _selectedVersion, value))
            {
                OnPropertyChanged(nameof(FolderPath));
                OnPropertyChanged(nameof(LibraryFolderName));
                OnPropertyChanged(nameof(LibraryFolderIndex));
            }
        }
    }

    /// <summary>Folder name of the default version — the stable key for persisted
    /// per-game data (Steam details), so switching versions never loses it.</summary>
    public string FolderName => Versions[0].FolderName;

    /// <summary>Folder of the selected version.</summary>
    public string FolderPath => _selectedVersion.FolderPath;

    /// <summary>Tooltip text: every folder this game was found in.</summary>
    public string FoldersTip => string.Join(Environment.NewLine, Versions.Select(v => v.FolderName));

    /// <summary>Newest folder creation time across versions (UTC) — the "recently added"
    /// proxy for the library sort and the NEW badge. Read during the scan.</summary>
    public DateTime FolderCreatedUtc => Versions.Max(v => v.CreatedUtc);

    /// <summary>Title cleaned from folder cruft, used for display and art lookup.</summary>
    public string CleanTitle { get; }

    /// <summary>Library folder (section header) of the selected version.</summary>
    public string LibraryFolderName => _selectedVersion.LibraryFolderName;

    /// <summary>Settings position of the selected version's library folder — keeps
    /// sections in settings order whatever the tile sort.</summary>
    public int LibraryFolderIndex => _selectedVersion.LibraryFolderIndex;

    private ImageSource? _artImage;
    public ImageSource? ArtImage
    {
        get => _artImage;
        set
        {
            if (SetProperty(ref _artImage, value))
                OnPropertyChanged(nameof(HasArt));
        }
    }

    public bool HasArt => _artImage != null;

    private bool _artResolved;
    /// <summary>True once art was found+cached, or definitively not found (so we don't re-query).</summary>
    public bool ArtResolved
    {
        get => _artResolved;
        set => SetProperty(ref _artResolved, value);
    }

    private bool _artLoading;
    /// <summary>True while this tile's cover art is being looked up / downloaded.</summary>
    public bool ArtLoading
    {
        get => _artLoading;
        set => SetProperty(ref _artLoading, value);
    }

    // ── Steam store details (persisted per game; fetched lazily — see SteamDetailStore) ──

    private int? _steamAppId;
    public int? SteamAppId
    {
        get => _steamAppId;
        set => SetProperty(ref _steamAppId, value);
    }

    private string? _storeName;
    /// <summary>The matched Steam store game's name — handy for spotting wrong matches.</summary>
    public string? StoreName
    {
        get => _storeName;
        set
        {
            if (SetProperty(ref _storeName, value))
                OnPropertyChanged(nameof(MatchDoubtful));
        }
    }

    private string? _description;
    public string? Description
    {
        get => _description;
        set => SetProperty(ref _description, value);
    }

    private List<string> _screenshotUrls = new();
    public List<string> ScreenshotUrls
    {
        get => _screenshotUrls;
        set
        {
            if (SetProperty(ref _screenshotUrls, value))
                OnPropertyChanged(nameof(HasScreenshots));
        }
    }

    public bool HasScreenshots => _screenshotUrls.Count > 0;

    /// <summary>Smaller (600x338) screenshot URLs for the strip, aligned by index with
    /// <see cref="ScreenshotUrls"/> (the full-res ones used for click-to-enlarge).</summary>
    private List<string> _screenshotThumbUrls = new();
    public List<string> ScreenshotThumbUrls
    {
        get => _screenshotThumbUrls;
        set => SetProperty(ref _screenshotThumbUrls, value);
    }

    private List<string>? _genres;
    /// <summary>Steam genres. Null = cached before genres were fetched (old entry).</summary>
    public List<string>? Genres
    {
        get => _genres;
        set => SetProperty(ref _genres, value);
    }

    private string? _releaseDate;
    public string? ReleaseDate
    {
        get => _releaseDate;
        set => SetProperty(ref _releaseDate, value);
    }

    private string? _ageRating;
    /// <summary>Display label, e.g. "ESRB T · Teen", "PEGI 12" or "Ages 17+". Null = unrated.</summary>
    public string? AgeRating
    {
        get => _ageRating;
        set => SetProperty(ref _ageRating, value);
    }

    private string? _ageRatingNotes;
    /// <summary>Rating content descriptors ("Violence, Blood"), when Steam has them.</summary>
    public string? AgeRatingNotes
    {
        get => _ageRatingNotes;
        set => SetProperty(ref _ageRatingNotes, value);
    }

    private long? _storageMb;
    /// <summary>Install size from Steam's PC requirements ("Storage: 20 GB"), in MB.</summary>
    public long? StorageMb
    {
        get => _storageMb;
        set => SetProperty(ref _storageMb, value);
    }

    private bool _manualMatch;
    /// <summary>The Steam listing was picked (or confirmed) by hand — never flagged
    /// as doubtful and never replaced by an automatic re-lookup.</summary>
    public bool ManualMatch
    {
        get => _manualMatch;
        set
        {
            if (SetProperty(ref _manualMatch, value))
                OnPropertyChanged(nameof(MatchDoubtful));
        }
    }

    /// <summary>Which version of the automatic matcher produced this match (0 = the old
    /// first-search-result logic). Lets old doubtful matches be re-checked once.</summary>
    public int MatcherVersion { get; set; }

    /// <summary>Found on Steam, but under a name that doesn't clearly match the folder
    /// title — a parent should check it (it might be a different game entirely).</summary>
    public bool MatchDoubtful =>
        _steamLookupStatus == SteamLookupStatus.Found &&
        !_manualMatch &&
        !Services.TitleMatcher.IsConfident(CleanTitle, _storeName);

    /// <summary>Folder added in the last two weeks — shows a NEW badge on the tile.</summary>
    public bool IsNew => FolderCreatedUtc > DateTime.UtcNow.AddDays(-14);

    private SteamLookupStatus _steamLookupStatus;
    public SteamLookupStatus SteamLookupStatus
    {
        get => _steamLookupStatus;
        set
        {
            if (SetProperty(ref _steamLookupStatus, value))
                OnPropertyChanged(nameof(MatchDoubtful));
        }
    }

    private DateTime _lastFetchedUtc;
    public DateTime LastFetchedUtc
    {
        get => _lastFetchedUtc;
        set => SetProperty(ref _lastFetchedUtc, value);
    }
}
