using Hakiri.Ai;
using Hakiri.Ai.Scripted;
using Hakiri.Toolkit;


namespace Hakiri.Tests;

public class ToolkitTests
{
    private static ToolDescriptor Fake(string id, int priority, string command, string[] versionArgs, string[] authArgs) => new()
    {
        Id = id,
        Title = id,
        Summary = "A fake tool for tests.",
        Commands = [command],
        VersionArgs = versionArgs,
        AuthStatusArgs = authArgs,
        Priority = priority,
        Create = _ => new ScriptedRuntime([AiResult.Ok("ok")]),
    };

    private static (string Command, string[] VersionArgs, string[] AuthArgs) ShellEcho()
    {
        var command = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh";
        return OperatingSystem.IsWindows()
            ? (command, ["/c", "echo", "9.9.9"], ["/c", "exit", "0"])
            : (command, ["-c", "echo 9.9.9"], ["-c", "exit 0"]);
    }

    [Fact]
    public void Catalog_ContainsTheExpectedTools()
    {
        var ids = ToolCatalog.Default.Select(t => t.Id).ToList();

        Assert.Contains("claude-code", ids);
        Assert.Contains("opencode", ids);
        Assert.Contains("codex", ids);
        Assert.Contains("gemini", ids);
        Assert.Contains("openai-compatible", ids);
        Assert.Contains("ollama", ids);
        Assert.All(ToolCatalog.Default, tool => Assert.False(string.IsNullOrWhiteSpace(tool.Summary)));
    }

    [Fact]
    public async Task Detector_DetectsACommandAndItsVersion()
    {
        var (command, versionArgs, authArgs) = ShellEcho();
        var tool = Fake("fake", 1, command, versionArgs, authArgs);

        var status = await new ToolDetector().DetectAsync(tool, new HakiriEnvironment());

        Assert.True(status.Found);
        Assert.Equal(command, status.Command);
        Assert.Contains("9.9.9", status.Version);
        Assert.Equal(ToolAuthState.SignedIn, status.Auth);
    }

    [Fact]
    public async Task Detector_HttpProvider_UsesTheEnvironmentKey()
    {
        var tool = ToolCatalog.Default.Single(t => t.Id == "openai-compatible");
        var environment = new HakiriEnvironment(new Dictionary<string, string> { ["OPENAI_API_KEY"] = "test-key" });

        var status = await new ToolDetector().DetectAsync(tool, environment);

        Assert.True(status.Found);
        Assert.Equal(ToolAuthState.SignedIn, status.Auth);
        Assert.Contains("OPENAI_API_KEY", status.Message);
    }

    [Fact]
    public async Task Setup_PrefersTheHigherPriorityReadyTool()
    {
        var (command, versionArgs, authArgs) = ShellEcho();
        var low = Fake("low", 10, command, versionArgs, authArgs);
        var high = Fake("high", 20, command, versionArgs, authArgs);

        var result = await HakiriBootstrap.SetupAsync(new HakiriSetupOptions
        {
            Tools = [low, high],
            PreferredTools = ["low", "high"],
        });

        Assert.True(result.Ready);
        Assert.Equal("high", result.Selected!.Descriptor.Id);
        Assert.NotNull(result.Client);
        Assert.Empty(result.NextSteps);
    }

    [Fact]
    public async Task Setup_WithNoTools_ReturnsInstallGuidance()
    {
        var missing = new ToolDescriptor
        {
            Id = "missing",
            Title = "Missing tool",
            Summary = "Not installed.",
            Commands = ["hakiri-missing-" + Guid.NewGuid().ToString("N")],
            InstallSteps = [new ToolStep("Install the missing tool", "Run the installer.", "echo install")],
        };

        var result = await HakiriBootstrap.SetupAsync(new HakiriSetupOptions
        {
            Tools = [missing],
            PreferredTools = ["missing"],
        });

        Assert.False(result.Ready);
        Assert.Null(result.Client);
        Assert.Contains(result.NextSteps, step => step.Title == "Install the missing tool");
        Assert.Contains("No AI tool", result.Summary);
    }

    [Fact]
    public void Configuration_RoundTripsAndOverridesACommand()
    {
        var path = Path.Combine(Path.GetTempPath(), "hakiri-config-" + Guid.NewGuid().ToString("N"), "hakiri.json");
        var configuration = new HakiriConfiguration
        {
            PreferredTool = "claude-code",
            ToolOverrides = [new ToolOverride("claude-code", Command: "my-claude")],
        };

        configuration.Save(path);
        var loaded = HakiriConfiguration.Load(path);
        var tool = loaded.Apply(ToolCatalog.Default).Single(t => t.Id == "claude-code");

        Assert.Equal("claude-code", loaded.PreferredTool);
        Assert.Equal(["my-claude"], tool.Commands);
    }

    [Fact]
    public async Task Installer_RefusesAnInteractiveStep()
    {
        var result = await new HakiriInstaller().RunAsync(new ToolStep("Sign in", "Interactive.", "echo hi", CanRun: false));

        Assert.False(result.Success);
        Assert.Contains("terminal", result.Error);
    }

    [Fact]
    public async Task Installer_RunsASafeStep()
    {
        var marker = Path.Combine(Path.GetTempPath(), "hakiri-installer-" + Guid.NewGuid().ToString("N") + ".txt");
        var command = OperatingSystem.IsWindows()
            ? $"echo installed> \"{marker}\""
            : $"echo installed > \"{marker}\"";

        var result = await new HakiriInstaller().RunAsync(new ToolStep("Install", "Safe.", command, CanRun: true));

        Assert.True(result.Success, result.Error);
        Assert.True(File.Exists(marker));
    }

    [Fact]
    public async Task SetupWithInstall_DoesNotInstallWhenConfirmationIsRefused()
    {
        var marker = Path.Combine(Path.GetTempPath(), "hakiri-install-" + Guid.NewGuid().ToString("N") + ".txt");
        var tool = MissingToolWithInstall(marker);
        var asked = 0;

        var result = await HakiriBootstrap.SetupWithInstallAsync(new HakiriSetupOptions
        {
            Tools = [tool],
            PreferredTools = [tool.Id],
            AllowAutomaticInstall = true,
        }, _ => { asked++; return Task.FromResult(false); });

        Assert.False(result.Ready);
        Assert.True(asked > 0);
        Assert.False(File.Exists(marker));
    }

    [Fact]
    public async Task SetupWithInstall_RunsASafeStepAfterConfirmation()
    {
        var marker = Path.Combine(Path.GetTempPath(), "hakiri-install-" + Guid.NewGuid().ToString("N") + ".txt");
        var tool = MissingToolWithInstall(marker);

        var result = await HakiriBootstrap.SetupWithInstallAsync(new HakiriSetupOptions
        {
            Tools = [tool],
            PreferredTools = [tool.Id],
            AllowAutomaticInstall = true,
        }, _ => Task.FromResult(true));

        Assert.False(result.Ready);
        Assert.True(File.Exists(marker));
    }

    private static ToolDescriptor MissingToolWithInstall(string marker)
    {
        var command = OperatingSystem.IsWindows()
            ? $"echo installed> \"{marker}\""
            : $"echo installed > \"{marker}\"";
        return new ToolDescriptor
        {
            Id = "missing",
            Title = "Missing tool",
            Summary = "Not installed.",
            Commands = ["hakiri-missing-" + Guid.NewGuid().ToString("N")],
            InstallSteps = [new ToolStep("Install the missing tool", "Run the installer.", command, CanRun: true)],
        };
    }

    [Fact]
    public void ToolStep_MatchesTheCurrentPlatform()
    {
        var windowsOnly = new ToolStep("Windows", "Only Windows.", Platform: "windows");
        var any = new ToolStep("Any", "Any platform.", Platform: "any");

        Assert.Equal(OperatingSystem.IsWindows(), windowsOnly.Matches(OperatingSystem.IsWindows()));
        Assert.True(any.Matches(OperatingSystem.IsWindows()));
    }

    [Fact]
    public async Task Client_AskAsync_UsesTheRuntime()
    {
        var tool = new ToolDescriptor { Id = "scripted", Title = "Scripted", Summary = "Test" };
        var status = new ToolStatus(tool, true, "scripted", "1.0", ToolAuthState.SignedIn, "ready", []);
        var client = new HakiriClient(new ScriptedRuntime([AiResult.Ok("hello")]), status);

        var result = await client.AskAsync("hi");

        Assert.True(result.Success);
        Assert.Equal("hello", result.Text);
    }
}
