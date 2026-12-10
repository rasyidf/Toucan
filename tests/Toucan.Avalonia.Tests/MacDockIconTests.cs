using Toucan.Avalonia.Services;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>The Dock icon is set only for a bare executable; a packaged .app keeps its bundle icon.</summary>
public sealed class MacDockIconTests
{
    [Theory]
    [InlineData("/Applications/Toucan.app/Contents/MacOS/Toucan", true)]
    [InlineData("/Users/me/dist/Toucan.APP/Contents/MacOS/Toucan", true)]
    [InlineData("/Users/me/toucan/build/Toucan.Avalonia/Debug/net10.0/Toucan", false)]
    [InlineData("/Users/me/Toucan.app.backup/Toucan", false)]
    [InlineData(null, false)]
    public void DetectsWhetherTheExecutableIsInsideAnAppBundle(string? path, bool expected) =>
        Assert.Equal(expected, MacDockIcon.IsInsideAppBundle(path));
}
