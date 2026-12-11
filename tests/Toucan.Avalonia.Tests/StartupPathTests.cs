using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>A project path given at launch also arrives as a macOS file-open event; the app must open it once.</summary>
public sealed class StartupPathTests
{
    [Fact]
    public void TheLaunchPathMatchesItsFileOpenEvent()
    {
        var folder = Directory.CreateTempSubdirectory("toucan-startup-").FullName;
        try
        {
            Assert.True(App.IsSamePath(folder, folder));
            Assert.True(App.IsSamePath(folder + Path.DirectorySeparatorChar, folder));
            Assert.True(App.IsSamePath(Path.Combine(folder, "sub", ".."), folder));
            Assert.False(App.IsSamePath(Path.Combine(folder, "other"), folder));
            Assert.False(App.IsSamePath(folder, null));
            Assert.False(App.IsSamePath(null, null));
        }
        finally
        {
            Directory.Delete(folder);
        }
    }
}
