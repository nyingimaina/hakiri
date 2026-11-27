namespace Hakiri.Ai;

/// <summary>The only thing a consumer knows about an AI runtime.</summary>
public interface IAiRuntime
{
    string Id { get; }
    AiRuntimeCapabilities Capabilities { get; }

    Task<AiResult> RunAsync(AiTask task, CancellationToken ct = default);

    IAsyncEnumerable<AiEvent> StreamAsync(AiTask task, CancellationToken ct = default);
}
