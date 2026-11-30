using FitGirlLauncher.Services;
using Xunit;

namespace FitGirlLauncher.Tests;

/// <summary>Folder name → display title. Cases are taken from real library folders
/// plus the scene-style names the cleaner was written to handle.</summary>
public class TitleCleanerTests
{
    [Theory]
    // Plain names from the library
    [InlineData("Abiotic Factor [FitGirl Repack]", "Abiotic Factor")]
    [InlineData("Baldur's Gate 3 [FitGirl Repack]", "Baldur's Gate 3")]
    [InlineData("art of rally [FitGirl Repack]", "art of rally")]
    [InlineData("Age of Empires II - Definitive Edition [FitGirl Repack]", "Age of Empires II - Definitive Edition")]
    [InlineData("R-Type Dimensions III [FitGirl Repack]", "R-Type Dimensions III")]
    [InlineData("Grand Theft Auto V Enhanced [FitGirl Repack]", "Grand Theft Auto V Enhanced")]
    [InlineData("Volkolak - The Will of Gods [FitGirl Repack]", "Volkolak - The Will of Gods")]
    // Trailing dot is trimmed, but dotted abbreviations are kept
    [InlineData("Lost and Found Co. [FitGirl Repack]", "Lost and Found Co")]
    [InlineData("MOUSE - P.I. For Hire [FitGirl Repack]", "MOUSE - P.I. For Hire")]
    [InlineData("F.E.A.R. 3 [FitGirl Repack]", "F.E.A.R. 3")]
    // Years and bare numbers stay; dotted versions, date stamps and x64 go
    [InlineData("Cyberpunk 2077 v2.1 [FitGirl Repack]", "Cyberpunk 2077")]
    [InlineData("Some Game 1.20 [FitGirl Repack]", "Some Game")]
    [InlineData("Some Game 20250410 [FitGirl Repack]", "Some Game")]
    [InlineData("Some Game x64 [FitGirl Repack]", "Some Game")]
    [InlineData("Some Game v3 [FitGirl Repack]", "Some Game")]
    // Scene-style dots and underscores
    [InlineData("Some.Game.v1.2.3 [FitGirl Repack]", "Some Game")]
    [InlineData("Red.Dead.Redemption [FitGirl Repack]", "Red Dead Redemption")]
    [InlineData("Game_Name_[FitGirl_Repack]", "Game Name")]
    // Tag variants
    [InlineData("Some Game [fitgirl repack]", "Some Game")]
    [InlineData("Some Game [Fit-Girl.Repack]", "Some Game")]
    public void Clean_ProducesDisplayTitle(string folder, string expected)
    {
        Assert.Equal(expected, TitleCleaner.Clean(folder));
    }

    [Theory]
    // Variant tags from the real library
    [InlineData("Sonic Racing - CrossWorlds [FitGirl Switch Repack]", "Sonic Racing - CrossWorlds", "Switch")]
    [InlineData("STAR WARS - Galactic Racer [FitGirl HV Repack]", "STAR WARS - Galactic Racer", "HV")]
    [InlineData("STAR WARS - Galactic Racer [FitGirl Repack]", "STAR WARS - Galactic Racer", "")]
    [InlineData("Game_Name_[FitGirl_Repack]", "Game Name", "")]
    [InlineData("Some Game [fitgirl-switch-repack]", "Some Game", "switch")]
    public void VariantTags_AreRecognizedAndStripped(string folder, string title, string variant)
    {
        Assert.True(TitleCleaner.IsRepackFolder(folder));
        Assert.Equal(variant, TitleCleaner.GetVariant(folder));
        Assert.Equal(title, TitleCleaner.Clean(folder));
    }

    [Theory]
    [InlineData("Some Game")]
    [InlineData("Some Game [Repack]")]
    [InlineData("Some Game [FitGirl]")]
    [InlineData("FitGirl Repack notes")]
    public void NonRepackFolders_AreIgnored(string folder)
    {
        Assert.False(TitleCleaner.IsRepackFolder(folder));
        Assert.Null(TitleCleaner.GetVariant(folder));
    }

    [Fact]
    public void Clean_FallsBackToFolderName_WhenNothingIsLeft()
    {
        Assert.Equal("[FitGirl Repack]", TitleCleaner.Clean("[FitGirl Repack]"));
    }
}
