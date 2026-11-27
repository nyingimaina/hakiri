namespace Hakiri.Sidecar;

/// <summary>The single source of truth for the sidecar protocol. The docs test keeps the protocol document in step.</summary>
public static class SidecarProtocol
{
    public const string Version = "1.0";
    public const string EventMethod = "event";

    public static IReadOnlyList<string> Methods { get; } =
        ["hello", "setup", "refresh", "ask", "cancel", "install", "shutdown", "ping"];

    public static IReadOnlyList<string> Events { get; } =
        ["started", "text", "thinking", "tool-started", "tool-finished", "usage", "completed", "failed"];
}
