namespace FitGirlLauncher.Models;

/// <summary>
/// One repack folder of a game. A game usually has one; it has several when the same
/// title exists more than once (e.g. "[FitGirl Repack]" and "[FitGirl HV Repack]", or a
/// copy in each library folder). The game page lets the user pick which one to install.
/// </summary>
public class GameVersion
{
    public GameVersion(string folderName, string folderPath, string variant,
        string libraryFolderName, int libraryFolderIndex, DateTime createdUtc)
    {
        FolderName = folderName;
        FolderPath = folderPath;
        Variant = variant;
        LibraryFolderName = libraryFolderName;
        LibraryFolderIndex = libraryFolderIndex;
        CreatedUtc = createdUtc;
    }

    public string FolderName { get; }
    public string FolderPath { get; }

    /// <summary>Words between "FitGirl" and "Repack" in the tag ("" = plain repack).</summary>
    public string Variant { get; }

    /// <summary>Library folder (section) this copy lives in, and its position in settings.</summary>
    public string LibraryFolderName { get; }
    public int LibraryFolderIndex { get; }

    /// <summary>Folder creation time (UTC); DateTime.MinValue when unreadable.</summary>
    public DateTime CreatedUtc { get; }

    /// <summary>Repacks made for Nintendo Switch emulation rather than PC.</summary>
    public bool IsSwitch => Variant.Contains("switch", StringComparison.OrdinalIgnoreCase);

    /// <summary>"Standard" for a plain repack, otherwise the tag's variant words.</summary>
    public string Label => Variant.Length == 0 ? "Standard" : Variant;

    /// <summary>Default ordering: plain PC repack, then other PC variants, then Switch.</summary>
    public int SortRank => Variant.Length == 0 ? 0 : IsSwitch ? 2 : 1;
}
