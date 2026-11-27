namespace Hakiri.Ai;

public enum AiRole
{
    System,
    User,
    Assistant,
    Tool,
}

public sealed record AiMessage(
    AiRole Role,
    string Content,
    string? Name = null,
    string? ToolCallId = null);
