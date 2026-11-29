using Hakiri.Ai;

namespace Hakiri.Toolkit;

public enum ToolKind
{
    AgentCli,
    LocalModel,
    HttpProvider,
}

public enum ToolAuthState
{
    Unknown,
    SignedIn,
    SignInRequired,
}

/// <summary>One plain-language step a person can follow, or the host can offer to run when <see cref="CanRun"/> is true.</summary>
public sealed record ToolStep(
    string Title,
    string Description,
    string? Command = null,
    string? Url = null,
    string? Platform = null,
    bool CanRun = false)
{
    /// <summary>Whether this step applies to the current OS. "any" and null apply everywhere.</summary>
    public bool Matches(bool windows)
    {
        if (string.IsNullOrWhiteSpace(Platform) || Platform.Equals("any", StringComparison.OrdinalIgnoreCase)) return true;
        if (Platform.Equals("windows", StringComparison.OrdinalIgnoreCase)) return windows;
        if (Platform.Equals("macos/linux", StringComparison.OrdinalIgnoreCase)) return !windows;
        if (Platform.Equals("macos", StringComparison.OrdinalIgnoreCase)) return OperatingSystem.IsMacOS();
        if (Platform.Equals("linux", StringComparison.OrdinalIgnoreCase)) return OperatingSystem.IsLinux();
        return true;
    }
}

/// <summary>
/// A known AI tool. The catalog is data: a host can override commands, arguments and priorities without forking the library.
/// </summary>
public sealed record ToolDescriptor
{
    /// <summary>Lists the models this tool can run, when the tool can enumerate them.</summary>
    public Func<AiRuntimeOptions, CancellationToken, Task<IReadOnlyList<string>>>? ListModels { get; init; }

    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Summary { get; init; }
    public ToolKind Kind { get; init; } = ToolKind.AgentCli;

    /// <summary>Executable names to try, in order.</summary>
    public IReadOnlyList<string> Commands { get; init; } = [];
    public IReadOnlyList<string> VersionArgs { get; init; } = ["--version"];

    /// <summary>Arguments that report sign-in status. An empty list means the tool cannot be probed safely.</summary>
    public IReadOnlyList<string> AuthStatusArgs { get; init; } = [];

    /// <summary>Outputs that mean “not signed in” even when the command exits zero.</summary>
    public IReadOnlyList<string> AuthEmptyOutputs { get; init; } = ["[]"];

    public IReadOnlyList<ToolStep> InstallSteps { get; init; } = [];
    public IReadOnlyList<ToolStep> SignInSteps { get; init; } = [];
    public string? SetupUrl { get; init; }

    /// <summary>For an HTTP provider, the environment variable that holds the API key.</summary>
    public string? EnvKey { get; init; }

    /// <summary>Higher wins when several tools are available.</summary>
    public int Priority { get; init; }

    public AiRuntimeCapabilities Capabilities { get; init; } = new();

    /// <summary>Creates the runtime. Null means the tool can be detected but has no adapter yet.</summary>
    public Func<AiRuntimeOptions, IAiRuntime>? Create { get; init; }

    public bool IsLocalOnly => Kind == ToolKind.LocalModel;
}

/// <summary>What detection found for one tool.</summary>
public sealed record ToolStatus(
    ToolDescriptor Descriptor,
    bool Found,
    string? Command,
    string? Version,
    ToolAuthState Auth,
    string Message,
    IReadOnlyList<ToolStep> NextSteps)
{
    public bool Ready => Found && Descriptor.Create is not null && Auth != ToolAuthState.SignInRequired;
}
