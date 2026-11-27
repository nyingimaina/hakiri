namespace Hakiri.Ai;

/// <summary>What a runtime can do. Consumers must check this before offering a feature.</summary>
public sealed record AiRuntimeCapabilities
{
    public bool CanStream { get; init; }
    public bool CanResumeSession { get; init; }
    public bool CanUseTools { get; init; }
    public bool CanEditFiles { get; init; }
    public bool CanRunCommands { get; init; }
    public bool SupportsJsonSchema { get; init; }
    public bool SupportsImages { get; init; }
    public bool IsLocalOnly { get; init; }
    public bool ReportsUsage { get; init; }
    public bool ReportsCost { get; init; }
    public bool ListsModels { get; init; }

    public static AiRuntimeCapabilities TextOnly { get; } = new();
}
