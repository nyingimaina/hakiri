namespace Hakiri.Ai;

/// <summary>One bounded request. The consumer owns the prompts and schemas; the runtime owns transport and limits.</summary>
public sealed record AiTask
{
    public required string SystemPrompt { get; init; }
    public IReadOnlyList<AiMessage> Messages { get; init; } = [];
    public IReadOnlyList<AiEvidence> Evidence { get; init; } = [];
    public AiResponseFormat ResponseFormat { get; init; } = AiResponseFormat.Text;
    public IReadOnlyList<AiTool> Tools { get; init; } = [];
    public string? WorkingDirectory { get; init; }
    public string? Model { get; init; }
    /// <summary>Continue an earlier session when the runtime supports it. The result returns the id to reuse.</summary>
    public string? SessionId { get; init; }
    public AiBudget Budget { get; init; } = AiBudget.Unbounded;
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(5);
    public AiPolicy Policy { get; init; } = AiPolicy.ReadOnly;
    /// <summary>Consumer correlation data. Never put secrets here.</summary>
    public IReadOnlyDictionary<string, string> Metadata { get; init; } = new Dictionary<string, string>();
}
