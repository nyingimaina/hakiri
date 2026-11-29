using Hakiri.Sidecar;

namespace Hakiri.Tests;

// The installer registers `hakiri` on PATH and then proves it works by calling --version, so the sidecar has to
// answer that without waiting for JSON-RPC input on stdin.
public class SidecarOptionsTests
{
    [Fact]
    public void Version_IsRecognised_OnItsOwn()
    {
        var options = SidecarOptions.Parse(["--version"]);

        Assert.True(options.ShowVersion);
        Assert.False(options.ShowHelp);
    }

    [Fact]
    public void Version_HasAReadableString()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+", SidecarOptions.Version);
    }

    [Fact]
    public void Help_StillWinsOverVersion_WhenBothArePresent()
    {
        var options = SidecarOptions.Parse(["--version", "--help"]);

        Assert.True(options.ShowHelp);
    }

    [Fact]
    public void UnknownArguments_AreStillIgnored()
    {
        var options = SidecarOptions.Parse(["--nonsense", "--stdio"]);

        Assert.False(options.ShowVersion);
        Assert.False(options.ShowHelp);
    }
}
