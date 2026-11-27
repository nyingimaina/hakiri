namespace Hakiri.Ai;

/// <summary>Runtime-specific settings, kept out of <see cref="AiTask"/> so the contract stays product-agnostic.</summary>
public sealed record AiRuntimeOptions
{
    public string? Model { get; init; }
    public string? WorkingDirectory { get; init; }
    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>();

    public string? Get(string key) => Settings.TryGetValue(key, out var value) ? value : null;

    public string Get(string key, string fallback) => Get(key) ?? fallback;

    public int GetInt(string key, int fallback) =>
        int.TryParse(Get(key), out var value) ? value : fallback;

    public TimeSpan GetTimeSpan(string key, TimeSpan fallback) =>
        TimeSpan.TryParse(Get(key), out var value) ? value : fallback;
}
