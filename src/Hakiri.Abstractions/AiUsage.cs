namespace Hakiri.Ai;

/// <summary>What one call used. Null means the runtime does not report it; it never means zero.</summary>
public sealed record AiUsage(
    int? InputTokens = null,
    int? OutputTokens = null,
    int? CacheReadTokens = null,
    int? CacheWriteTokens = null,
    int? Requests = null,
    double? CostUsd = null)
{
    public static AiUsage Empty { get; } = new();

    public int? TotalTokens => InputTokens is null && OutputTokens is null
        ? null
        : (InputTokens ?? 0) + (OutputTokens ?? 0);

    public AiUsage Add(AiUsage? other)
    {
        if (other is null) return this;
        return new AiUsage(
            Add(InputTokens, other.InputTokens),
            Add(OutputTokens, other.OutputTokens),
            Add(CacheReadTokens, other.CacheReadTokens),
            Add(CacheWriteTokens, other.CacheWriteTokens),
            Add(Requests, other.Requests),
            CostUsd is null && other.CostUsd is null ? null : (CostUsd ?? 0) + (other.CostUsd ?? 0));
    }

    private static int? Add(int? a, int? b) => a is null && b is null ? null : (a ?? 0) + (b ?? 0);
}
