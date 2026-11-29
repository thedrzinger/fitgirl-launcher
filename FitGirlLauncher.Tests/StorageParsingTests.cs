using FitGirlLauncher.Services;
using Xunit;

namespace FitGirlLauncher.Tests;

/// <summary>Install size from Steam's PC requirements HTML.</summary>
public class StorageParsingTests
{
    [Theory]
    [InlineData("<ul><li><strong>Storage:</strong> 20 GB available space</li></ul>", 20480)]
    [InlineData("<li><strong>Hard Drive:</strong> 500 MB available space</li>", 500)]
    [InlineData("<li><strong>Hard Disk Space:</strong> 2.5 GB</li>", 2560)]
    [InlineData("<li><strong>Storage:</strong> 1,500 MB available space</li>", 1500)]
    [InlineData("<li><strong>Storage:</strong> 1,5 GB available space</li>", 1536)]
    [InlineData("<li><strong>Storage:</strong> 1 TB available space</li>", 1048576)]
    public void ParsesStorageLine(string html, long expectedMb)
    {
        Assert.Equal(expectedMb, SteamStoreClient.ParseStorageMb(html));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<li><strong>Memory:</strong> 8 GB RAM</li>")]
    public void ReturnsNull_WhenNoStorageLine(string? html)
    {
        Assert.Null(SteamStoreClient.ParseStorageMb(html));
    }
}
