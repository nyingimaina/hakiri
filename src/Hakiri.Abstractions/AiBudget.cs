namespace Hakiri.Ai;

public sealed record AiBudget(
    int? MaxInputTokens = null,
    int? MaxOutputTokens = null,
    double? MaxCostUsd = null,
    TimeSpan? MaxWallClock = null)
{
    public static AiBudget Unbounded { get; } = new();
}
