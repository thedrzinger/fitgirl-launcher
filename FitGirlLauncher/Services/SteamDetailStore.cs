using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using FitGirlLauncher.Models;

namespace FitGirlLauncher.Services;

/// <summary>Persisted Steam detail for one game (keyed by game folder name).</summary>
public class SteamDetailRecord
{
    public int? SteamAppId { get; set; }
    public string? StoreName { get; set; }
    public string? Description { get; set; }
    public List<string> ScreenshotUrls { get; set; } = new();
    public List<string> ScreenshotThumbUrls { get; set; } = new();

    /// <summary>Null in records saved before genres/ratings existed — the detail page
    /// treats that as "fetch once more" so old caches pick up the new fields.</summary>
    public List<string>? Genres { get; set; }
    public string? ReleaseDate { get; set; }
    public string? AgeRating { get; set; }
    public string? AgeRatingNotes { get; set; }
    public long? StorageMb { get; set; }

    /// <summary>Picked or confirmed by hand in "Wrong game?" — never auto-replaced.</summary>
    public bool ManualMatch { get; set; }

    /// <summary>0 = matched by the old take-the-first-search-hit logic.</summary>
    public int MatcherVersion { get; set; }
    public SteamLookupStatus SteamLookupStatus { get; set; } = SteamLookupStatus.NotFetched;
    public DateTime LastFetchedUtc { get; set; }
}

/// <summary>
/// Persists Steam store lookups in %AppData%\FitGirlLauncher\steam-details.json,
/// keyed by game folder name. Store data barely changes, so a game is only
/// fetched from the network the first time its detail page is opened (or on an
/// explicit refresh) — never on app launch.
/// </summary>
public class SteamDetailStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private Dictionary<string, SteamDetailRecord> _records =
        new(StringComparer.Ordinal);

    public SteamDetailStore()
    {
        Load();
    }

    /// <summary>Bumped when the automatic matcher changes. v2 = score all hits (TitleMatcher).</summary>
    public const int CurrentMatcherVersion = 2;

    public SteamDetailRecord? Get(string folderName) =>
        _records.TryGetValue(folderName, out var record) ? record : null;

    public void Save(string folderName, SteamDetailRecord record)
    {
        _records[folderName] = record;
        Persist();
    }

    /// <summary>Applies a lookup result to the game and persists it. Single source of
    /// truth for the record shape — used by the game detail page (and any future
    /// bulk-prefetch feature).</summary>
    public void ApplyTo(GameEntry game, SteamDetailResult result)
    {
        game.SteamAppId = result.AppId;
        game.StoreName = result.StoreName;
        game.Description = result.Description;
        // Thumbs before full URLs: an open game page rebuilds its screenshot strip as soon
        // as ScreenshotUrls changes, and it pairs them with ScreenshotThumbUrls — set in
        // the other order, the strip showed the previous game's thumbnails.
        game.ScreenshotThumbUrls = new List<string>(result.ScreenshotThumbUrls);
        game.ScreenshotUrls = new List<string>(result.ScreenshotUrls);
        // A completed lookup always records extras (empty list, not null) so the
        // "old cache entry — fetch again" check doesn't loop on games with no genres.
        game.Genres = result.Extras?.Genres.ToList() ?? new List<string>();
        game.ReleaseDate = result.Extras?.ReleaseDate;
        game.AgeRating = result.Extras?.AgeRating;
        game.AgeRatingNotes = result.Extras?.AgeRatingNotes;
        game.StorageMb = result.Extras?.StorageMb;
        game.ManualMatch = result.Manual;
        game.MatcherVersion = CurrentMatcherVersion;
        game.SteamLookupStatus = result.Status;
        game.LastFetchedUtc = DateTime.UtcNow;

        Save(game.FolderName, ToRecord(game));
    }

    /// <summary>Snapshot of a game's current Steam fields, for persisting.</summary>
    public static SteamDetailRecord ToRecord(GameEntry game) => new()
    {
        SteamAppId = game.SteamAppId,
        StoreName = game.StoreName,
        Description = game.Description,
        ScreenshotUrls = new List<string>(game.ScreenshotUrls),
        ScreenshotThumbUrls = new List<string>(game.ScreenshotThumbUrls),
        Genres = game.Genres is null ? null : new List<string>(game.Genres),
        ReleaseDate = game.ReleaseDate,
        AgeRating = game.AgeRating,
        AgeRatingNotes = game.AgeRatingNotes,
        StorageMb = game.StorageMb,
        ManualMatch = game.ManualMatch,
        MatcherVersion = game.MatcherVersion,
        SteamLookupStatus = game.SteamLookupStatus,
        LastFetchedUtc = game.LastFetchedUtc
    };

    /// <summary>Copies a persisted record onto a freshly scanned game.</summary>
    public static void Restore(GameEntry game, SteamDetailRecord record)
    {
        game.SteamAppId = record.SteamAppId;
        game.StoreName = record.StoreName;
        game.Description = record.Description;
        game.ScreenshotThumbUrls = new List<string>(record.ScreenshotThumbUrls);
        game.ScreenshotUrls = new List<string>(record.ScreenshotUrls);
        game.Genres = record.Genres is null ? null : new List<string>(record.Genres);
        game.ReleaseDate = record.ReleaseDate;
        game.AgeRating = record.AgeRating;
        game.AgeRatingNotes = record.AgeRatingNotes;
        game.StorageMb = record.StorageMb;
        game.ManualMatch = record.ManualMatch;
        game.MatcherVersion = record.MatcherVersion;
        game.SteamLookupStatus = record.SteamLookupStatus;
        game.LastFetchedUtc = record.LastFetchedUtc;
    }

    private void Load()
    {
        try
        {
            if (File.Exists(SettingsStore.SteamDetailFilePath))
            {
                var json = File.ReadAllText(SettingsStore.SteamDetailFilePath);
                _records = JsonSerializer.Deserialize<Dictionary<string, SteamDetailRecord>>(json, JsonOptions)
                           ?? new Dictionary<string, SteamDetailRecord>(StringComparer.Ordinal);
            }
        }
        catch
        {
            // Corrupt or unreadable file — start fresh rather than crash the app.
        }
    }

    private void Persist()
    {
        Directory.CreateDirectory(SettingsStore.AppDataDir);
        File.WriteAllText(SettingsStore.SteamDetailFilePath, JsonSerializer.Serialize(_records, JsonOptions));
    }
}
