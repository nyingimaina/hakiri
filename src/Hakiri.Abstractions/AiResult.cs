using System.Text.Json;

namespace Hakiri.Ai;

/// <summary>What a finished call produced. Structured output is validated by the consumer, not the library.</summary>
public sealed record AiResult
{
    public bool Success { get; init; }
    public string? Text { get; init; }
    public JsonElement? Structured { get; init; }
    public IReadOnlyList<AiToolCall> ToolCalls { get; init; } = [];
    public AiUsage Usage { get; init; } = AiUsage.Empty;
    public string? SessionId { get; init; }
    public AiErrorCode? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }
    public TimeSpan Duration { get; init; }
    public IReadOnlyList<string> Models { get; init; } = [];

    public static AiResult Fail(AiErrorCode code, string message) => new()
    {
        Success = false,
        ErrorCode = code,
        ErrorMessage = message,
    };

    public static AiResult Ok(string text, AiUsage? usage = null, string? sessionId = null) => new()
    {
        Success = true,
        Text = text,
        Usage = usage ?? AiUsage.Empty,
        SessionId = sessionId,
    };
}
