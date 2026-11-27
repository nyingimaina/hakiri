namespace Hakiri.Ai;

public sealed record AiRuntimeProbe(bool Ok, string Message);

/// <summary>How a host lists and creates runtimes without naming an adapter itself.</summary>
public sealed record AiRuntimeDescriptor(
    string Id,
    string Title,
    string Summary,
    AiRuntimeCapabilities Capabilities,
    Func<AiRuntimeOptions, IAiRuntime> Create,
    Func<AiRuntimeOptions, CancellationToken, Task<AiRuntimeProbe>>? Probe = null,
    Func<AiRuntimeOptions, CancellationToken, Task<IReadOnlyList<string>>>? ListModels = null);
