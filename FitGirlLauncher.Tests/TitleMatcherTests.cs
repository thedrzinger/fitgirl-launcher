using FitGirlLauncher.Services;
using Xunit;

namespace FitGirlLauncher.Tests;

public class TitleMatcherTests
{
    [Theory]
    [InlineData("Curiosity", "Curiosity")]
    [InlineData("Volkolak - The Will of Gods", "Volkolak: The Will of Gods")]
    [InlineData("Red Dead Redemption 2", "Red Dead Redemption II")]
    [InlineData("Baldur's Gate 3", "Baldurs Gate 3")]
    [InlineData("Lost and Found Co", "Lost & Found Co.")]
    [InlineData("LEGO Party", "LEGO® Party!")]
    [InlineData("Critter Cafe", "Critter Café")]
    public void Score_IsExact_WhenOnlyPunctuationOrNumeralsDiffer(string title, string candidate)
    {
        Assert.Equal(100, TitleMatcher.Score(title, candidate));
    }

    [Theory]
    [InlineData("Volkolak", "Volkolak: The Will of Gods")]
    [InlineData("Hollow Knight Silksong Deluxe", "Hollow Knight Silksong")]
    [InlineData("A Rat's Quest - Season 1", "A Rat's Quest - The Way Back Home | Season 1")]
    public void Score_TrustsSubtitles(string title, string candidate)
    {
        Assert.True(TitleMatcher.IsConfident(title, candidate));
    }

    [Theory]
    // The real wrong match that started this
    [InlineData("Curiosity", "Touhou: Scarlet Curiosity")]
    // A trailing number is a different game in the series
    [InlineData("Hades", "Hades II")]
    [InlineData("Unrailed 2", "Unrailed!")]
    // Unrelated
    [InlineData("Tiny Glade", "Mini Cozy Room")]
    public void Score_FlagsDoubtfulMatches(string title, string candidate)
    {
        Assert.False(TitleMatcher.IsConfident(title, candidate));
    }

    [Theory]
    [InlineData("", "Anything")]
    [InlineData("Something", null)]
    [InlineData("Tiny Glade", "Raft")]
    public void Score_IsZero_WhenNothingInCommon(string title, string? candidate)
    {
        Assert.Equal(0, TitleMatcher.Score(title, candidate));
    }

    [Fact]
    public void PickBest_PrefersExactName_OverSteamsFirstResult()
    {
        // Steam's actual result order for "Curiosity"
        var hits = new List<SteamSearchHit>
        {
            new(845880, "Touhou: Scarlet Curiosity"),
            new(579840, "Bloody Trapland 2: Curiosity"),
            new(5464850, "Curiosity Kills"),
            new(2984970, "Curiosity: A Cat Climbing Game"),
            new(918170, "Curiosity"),
        };
        Assert.Equal(918170, SteamStoreClient.PickBest("Curiosity", hits)!.AppId);
    }

    [Fact]
    public void PickBest_SkipsSoundtracks()
    {
        var hits = new List<SteamSearchHit>
        {
            new(1, "Hollow Knight: Silksong Soundtrack"),
            new(2, "Hollow Knight: Silksong"),
        };
        Assert.Equal(2, SteamStoreClient.PickBest("Hollow Knight - Silksong", hits)!.AppId);
    }

    [Fact]
    public void PickBest_KeepsSteamOrder_OnTies()
    {
        var hits = new List<SteamSearchHit> { new(10, "Raft"), new(20, "Raft") };
        Assert.Equal(10, SteamStoreClient.PickBest("Raft", hits)!.AppId);
    }

    [Fact]
    public void PickBest_ReturnsNull_ForNoHits()
    {
        Assert.Null(SteamStoreClient.PickBest("Raft", new List<SteamSearchHit>()));
    }
}
