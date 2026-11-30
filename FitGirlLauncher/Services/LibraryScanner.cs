using System.IO;
using FitGirlLauncher.Models;

namespace FitGirlLauncher.Services;

/// <summary>One repack folder found on disk (before same-title folders are merged into a game).</summary>
public record RepackFolder(string FolderName, string FolderPath, string CleanTitle, string Variant, DateTime CreatedUtc);

public record ScanResult(IReadOnlyList<RepackFolder> Folders, string? Error);

/// <summary>
/// Scans a library folder for subfolders tagged as FitGirl repacks — "[FitGirl Repack]"
/// and variants like "[FitGirl Switch Repack]" / "[FitGirl HV Repack]".
/// Everything else in the folder is ignored.
/// </summary>
public static class LibraryScanner
{
    public static ScanResult Scan(string libraryPath)
    {
        try
        {
            if (!Directory.Exists(libraryPath))
                return new ScanResult(Array.Empty<RepackFolder>(), $"Folder not found: {libraryPath}");

            var folders = new List<RepackFolder>();
            foreach (var dir in Directory.EnumerateDirectories(libraryPath))
            {
                var name = Path.GetFileName(dir);
                var variant = TitleCleaner.GetVariant(name);
                if (variant is null)
                    continue;

                // Read the folder date here, on the scan's background thread, so the
                // NEW badge and the "recent" sort never hit a slow drive from the UI.
                DateTime created;
                try
                {
                    created = Directory.GetCreationTimeUtc(dir);
                }
                catch
                {
                    created = DateTime.MinValue;
                }
                folders.Add(new RepackFolder(name, dir, TitleCleaner.Clean(name), variant, created));
            }
            return new ScanResult(folders, null);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or NotSupportedException)
        {
            return new ScanResult(Array.Empty<RepackFolder>(), ex.Message);
        }
    }
}

/// <summary>A library folder's scan output, tagged with where it sits in the settings.</summary>
public record ScannedLibrary(string LibraryFolderName, int LibraryFolderIndex, IReadOnlyList<RepackFolder> Folders);

/// <summary>
/// Merges folders that are the same game into one <see cref="GameEntry"/> with several
/// versions — across variant tags and across library folders. "Same game" = the cleaned
/// titles normalize to the same text (case, punctuation and accents ignored).
/// </summary>
public static class LibraryGrouper
{
    public static List<GameEntry> Group(IEnumerable<ScannedLibrary> libraries)
    {
        var groups = new Dictionary<string, (string Title, List<GameVersion> Versions)>(StringComparer.Ordinal);
        var order = new List<string>();

        foreach (var library in libraries.OrderBy(l => l.LibraryFolderIndex))
        {
            foreach (var folder in library.Folders)
            {
                var key = TitleMatcher.Normalize(folder.CleanTitle);
                if (key.Length == 0)
                    key = folder.FolderName;
                var version = new GameVersion(folder.FolderName, folder.FolderPath, folder.Variant,
                    library.LibraryFolderName, library.LibraryFolderIndex, folder.CreatedUtc);

                if (groups.TryGetValue(key, out var group))
                {
                    group.Versions.Add(version);
                    // Prefer the plain repack's spelling of the title for display.
                    if (folder.Variant.Length == 0 && group.Versions.All(v => v == version || v.Variant.Length > 0))
                        groups[key] = (folder.CleanTitle, group.Versions);
                }
                else
                {
                    groups[key] = (folder.CleanTitle, new List<GameVersion> { version });
                    order.Add(key);
                }
            }
        }

        return order.Select(k => new GameEntry(groups[k].Title, groups[k].Versions)).ToList();
    }
}
