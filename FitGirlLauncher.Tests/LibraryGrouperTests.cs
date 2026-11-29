using FitGirlLauncher.Services;
using Xunit;

namespace FitGirlLauncher.Tests;

/// <summary>Same title in several folders → one game with several versions.</summary>
public class LibraryGrouperTests
{
    private static RepackFolder Folder(string name, int daysAgo = 100) =>
        new(name, @"Z:\lib\" + name, TitleCleaner.Clean(name), TitleCleaner.GetVariant(name)!,
            DateTime.UtcNow.AddDays(-daysAgo));

    private static ScannedLibrary Library(string name, int index, params RepackFolder[] folders) =>
        new(name, index, folders);

    [Fact]
    public void VariantTags_InOneFolder_BecomeOneGame()
    {
        var games = LibraryGrouper.Group(new[]
        {
            Library("fitgirl-repacks", 0,
                Folder("STAR WARS - Galactic Racer [FitGirl HV Repack]"),
                Folder("STAR WARS - Galactic Racer [FitGirl Repack]"),
                Folder("Raft [FitGirl Repack]"))
        });

        Assert.Equal(2, games.Count);
        var racer = games.Single(g => g.CleanTitle == "STAR WARS - Galactic Racer");
        Assert.True(racer.HasMultipleVersions);
        // Plain repack is the default, whatever order the folders were listed in
        Assert.Equal(new[] { "Standard", "HV" }, racer.Versions.Select(v => v.Label));
        Assert.Equal("Standard", racer.SelectedVersion.Label);
        Assert.False(games.Single(g => g.CleanTitle == "Raft").HasMultipleVersions);
    }

    [Fact]
    public void SwitchVersion_SortsAfterPcVersions()
    {
        var game = LibraryGrouper.Group(new[]
        {
            Library("lib", 0,
                Folder("Some Game [FitGirl Switch Repack]"),
                Folder("Some Game [FitGirl HV Repack]"),
                Folder("Some Game [FitGirl Repack]"))
        }).Single();

        Assert.Equal(new[] { "Standard", "HV", "Switch" }, game.Versions.Select(v => v.Label));
        Assert.True(game.Versions[2].IsSwitch);
    }

    [Fact]
    public void SwitchOnly_IsStillListed()
    {
        var game = LibraryGrouper.Group(new[]
        {
            Library("lib", 0, Folder("Sonic Racing - CrossWorlds [FitGirl Switch Repack]"))
        }).Single();

        Assert.Equal("Sonic Racing - CrossWorlds", game.CleanTitle);
        Assert.False(game.HasMultipleVersions);
        Assert.Equal("Switch", game.SelectedVersion.Label);
    }

    [Fact]
    public void SameGame_InTwoLibraryFolders_BecomesOneGame_InTheFirstSection()
    {
        var games = LibraryGrouper.Group(new[]
        {
            Library("main", 1, Folder("Tiny Glade [FitGirl Repack]")),
            Library("kids", 0, Folder("Tiny Glade [FitGirl Repack]")),
        });

        var game = Assert.Single(games);
        Assert.Equal(2, game.Versions.Count);
        Assert.Equal("kids", game.LibraryFolderName);
        Assert.Equal(0, game.LibraryFolderIndex);
    }

    [Fact]
    public void Grouping_IgnoresCaseAndPunctuation()
    {
        var games = LibraryGrouper.Group(new[]
        {
            Library("lib", 0,
                Folder("Volkolak - The Will of Gods [FitGirl Repack]"),
                Folder("Volkolak The Will of Gods [FitGirl HV Repack]"))
        });

        var game = Assert.Single(games);
        // Display title comes from the plain repack
        Assert.Equal("Volkolak - The Will of Gods", game.CleanTitle);
    }

    [Fact]
    public void SelectingAVersion_MovesTheGameToThatSection()
    {
        var game = LibraryGrouper.Group(new[]
        {
            Library("kids", 0, Folder("Raft [FitGirl Repack]")),
            Library("main", 1, Folder("Raft [FitGirl HV Repack]")),
        }).Single();

        game.SelectedVersion = game.Versions.Single(v => v.Label == "HV");

        Assert.Equal("main", game.LibraryFolderName);
        Assert.EndsWith("Raft [FitGirl HV Repack]", game.FolderPath);
        // The persistence key stays on the default version, so Steam details aren't lost
        Assert.Equal("Raft [FitGirl Repack]", game.FolderName);
    }

    [Fact]
    public void RecentlyAdded_UsesTheNewestVersion()
    {
        var game = LibraryGrouper.Group(new[]
        {
            Library("lib", 0,
                Folder("Raft [FitGirl Repack]", daysAgo: 300),
                Folder("Raft [FitGirl HV Repack]", daysAgo: 3))
        }).Single();

        Assert.True(game.IsNew);
    }
}
