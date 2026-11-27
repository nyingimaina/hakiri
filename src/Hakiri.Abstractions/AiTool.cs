namespace Hakiri.Ai;

/// <summary>A tool the model may ask the host to run. The host decides whether it is allowed.</summary>
public sealed record AiTool(string Name, string Description, string JsonSchema);

public sealed record AiToolCall(string Id, string Name, string ArgumentsJson);
