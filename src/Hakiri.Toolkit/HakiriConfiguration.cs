using System.Text.Json;

namespace Hakiri.Toolkit;

/// <summary>A per-tool override so a host can point at a different executable or arguments without forking the catalog.</summary>
public sealed record ToolOverride(
    string Id,
    string? Command = null,
    IReadOnlyList<string>? VersionArgs = null,
    IReadOnlyList<string>? AuthStatusArgs = null,
    string? EnvKey = null,
    int? Priority = null);

/// <summary>Optional `hakiri.json` configuration. Everything has a sensible default; an empty file is valid.</summary>
public sealed record HakiriConfiguration
{
    public string? PreferredTool { get; init; }
    public IReadOnlyList<string> PreferredTools { get; init; } = [];
    public bool PreferLocal { get; init; }
    public bool AllowAutomaticInstall { get; init; }
    public IReadOnlyList<ToolOverride> ToolOverrides { get; init; } = [];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static HakiriConfiguration Load(string path)
    {
        if (!File.Exists(path)) return new HakiriConfiguration();
        try
        {
            return JsonSerializer.Deserialize<HakiriConfiguration>(File.ReadAllText(path), Json)
                   ?? new HakiriConfiguration();
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"The Hakiri configuration file '{path}' is not valid JSON: {ex.Message}", ex);
        }
    }

    public void Save(string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
    }

    public IReadOnlyList<ToolDescriptor> Apply(IReadOnlyList<ToolDescriptor> tools) =>
        tools.Select(tool =>
        {
            var change = ToolOverrides.FirstOrDefault(o => o.Id.Equals(tool.Id, StringComparison.OrdinalIgnoreCase));
            if (change is null) return tool;
            return tool with
            {
                Commands = string.IsNullOrWhiteSpace(change.Command) ? tool.Commands : [change.Command],
                VersionArgs = change.VersionArgs ?? tool.VersionArgs,
                AuthStatusArgs = change.AuthStatusArgs ?? tool.AuthStatusArgs,
                EnvKey = change.EnvKey ?? tool.EnvKey,
                Priority = change.Priority ?? tool.Priority,
            };
        }).ToList();
}
