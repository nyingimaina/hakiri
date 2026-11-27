namespace Hakiri.Ai;

public abstract record AiEvent;

public sealed record AiStarted(string Runtime, string? Model) : AiEvent;

public sealed record AiTextDelta(string Text) : AiEvent;

public sealed record AiThinking(string Text) : AiEvent;

public sealed record AiToolStarted(string Id, string Name, string ArgumentsJson) : AiEvent;

public sealed record AiToolFinished(string Id, bool Success, string? Summary) : AiEvent;

public sealed record AiUsageEvent(AiUsage Usage) : AiEvent;

public sealed record AiCompleted(AiResult Result) : AiEvent;

public sealed record AiFailed(AiErrorCode Code, string Message) : AiEvent;
