namespace Hakiri.Ai;

/// <summary>
/// What the model may do. The default is deliberately the most restrictive: no tools, no edits, no commands,
/// no network. A consumer must opt in explicitly.
/// </summary>
public sealed record AiPolicy
{
    public bool AllowTools { get; init; }
    public bool AllowFileEdits { get; init; }
    public bool AllowCommands { get; init; }
    public bool AllowNetwork { get; init; }

    public IReadOnlyList<string> AllowedTools { get; init; } = [];
    public IReadOnlyList<string> AllowedDirectories { get; init; } = [];
    public IReadOnlyList<string> RedactPatterns { get; init; } = [];
    public IReadOnlyList<string> SecretValues { get; init; } = [];

    public static AiPolicy ReadOnly { get; } = new();

    public bool IsToolAllowed(string name) =>
        AllowTools && (AllowedTools.Count == 0 || AllowedTools.Contains(name, StringComparer.OrdinalIgnoreCase));

    public bool IsDirectoryAllowed(string path)
    {
        if (AllowedDirectories.Count == 0) return false;
        var full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
        return AllowedDirectories.Any(d =>
        {
            var allowed = Path.GetFullPath(d).TrimEnd(Path.DirectorySeparatorChar);
            return full.Equals(allowed, StringComparison.OrdinalIgnoreCase)
                || full.StartsWith(allowed + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        });
    }
}
