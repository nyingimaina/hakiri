using System.Text.Json;
using Hakiri.Ai.Process;

namespace Hakiri.Ai.ClaudeCode;

/// <summary>
/// Headless Claude Code adapter. Defaults to plan mode: it may read and explain, but it is not given edit or shell
/// permission. A consumer that needs more must supply explicit arguments and accept the capability change.
/// </summary>
public sealed class ClaudeCodeRuntime : ProcessAiRuntime
{
    public const string RuntimeId = "claude-code";

    public ClaudeCodeRuntime(ProcessRuntimeOptions options) : base(options) { }

    public override string Id => RuntimeId;

    public override AiRuntimeCapabilities Capabilities { get; } = new()
    {
        CanUseTools = true,
        CanEditFiles = false,
        CanRunCommands = false,
        CanResumeSession = true,
        ReportsUsage = true,
        ReportsCost = true,
        CanStream = false,
        ListsModels = true,
    };

    protected override IReadOnlyList<string> BuildArgs(AiTask task, string prompt, string workingDirectory)
    {
        var args = Options.Args
            .Select(a => a.Replace("{prompt}", prompt, StringComparison.Ordinal)
                          .Replace("{dir}", workingDirectory, StringComparison.Ordinal))
            .ToList();
        var model = task.Model ?? task.Metadata.GetValueOrDefault("model");
        if (!string.IsNullOrWhiteSpace(model) && !args.Contains("--model")) args.AddRange(["--model", model]);
        return args;
    }

    protected override AiResult Parse(AiTask task, ProcessRunResult result, TimeSpan duration)
    {
        foreach (var raw in result.StdOut.Split('\n').Reverse())
        {
            var line = raw.Trim();
            if (!line.StartsWith('{')) continue;
            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                if (!root.TryGetProperty("result", out var resultNode)) continue;

                var text = resultNode.ValueKind == JsonValueKind.String ? resultNode.GetString() : null;
                var isError = root.TryGetProperty("is_error", out var e) && e.ValueKind == JsonValueKind.True;
                var cost = root.TryGetProperty("total_cost_usd", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetDouble() : (double?)null;
                var session = root.TryGetProperty("session_id", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
                var usage = ReadUsage(root);
                var models = root.TryGetProperty("model", out var m) && m.ValueKind == JsonValueKind.String ? new[] { m.GetString()! } : [];

                return new AiResult
                {
                    Success = !isError && result.ExitCode == 0,
                    Text = text ?? result.StdOut,
                    Structured = task.ResponseFormat.Kind == AiResponseKind.Json && !string.IsNullOrWhiteSpace(text) ? TryJson(text) : null,
                    Usage = usage with { CostUsd = cost },
                    SessionId = session,
                    ErrorCode = isError ? AiErrorCode.ProviderError : null,
                    ErrorMessage = isError ? "Claude Code reported an error." : null,
                    Duration = duration,
                    Models = models,
                };
            }
            catch (JsonException) { /* a log line or a partial event */ }
        }

        return result.ExitCode == 0
            ? new AiResult { Success = true, Text = result.StdOut.Trim(), Duration = duration }
            : Failed(result) with { Duration = duration };
    }

    private static AiUsage ReadUsage(JsonElement root)
    {
        if (!root.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object) return AiUsage.Empty;
        return new AiUsage(
            ReadInt(usage, "input_tokens"),
            ReadInt(usage, "output_tokens"),
            ReadInt(usage, "cache_read_input_tokens"),
            ReadInt(usage, "cache_creation_input_tokens"),
            1);
    }

    private static int? ReadInt(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n)
            ? n
            : null;

    private static JsonElement? TryJson(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }
        catch (JsonException) { return null; }
    }

    public static AiRuntimeDescriptor Descriptor() => new(
        RuntimeId,
        "Claude Code",
        "Anthropic's Claude through the headless claude program.",
        new AiRuntimeCapabilities
        {
            CanUseTools = true,
            CanEditFiles = false,
            CanRunCommands = false,
            CanResumeSession = true,
            ReportsUsage = true,
            ReportsCost = true,
            CanStream = false,
            ListsModels = true,
        },
        options => new ClaudeCodeRuntime(FromOptions(options)),
        async (options, ct) =>
        {
            var runner = new ProcessRunner();
            var command = options.Get("command", "claude");
            var probe = await runner.RunAsync(command, ["--version"], null, null, null, TimeSpan.FromSeconds(20), 4096, ct);
            return probe.StartError is not null
                ? new AiRuntimeProbe(false, $"Claude Code is not available: {probe.StartError}")
                : new AiRuntimeProbe(true, probe.StdOut.Trim() + " is installed.");
        },
        (_, _) => Task.FromResult<IReadOnlyList<string>>(["sonnet", "opus", "haiku"]));

    private static ProcessRuntimeOptions FromOptions(AiRuntimeOptions options) => new()
    {
        Command = options.Get("command", "claude"),
        Args = ParseArgs(options.Get("args"), ["-p", "{prompt}", "--output-format", "json", "--permission-mode", "plan"]),
        UseStandardInput = bool.TryParse(options.Get("useStdin"), out var stdin) && stdin,
        MaxPromptChars = options.GetInt("maxPromptChars", 120_000),
        MaxOutputChars = options.GetInt("maxOutputChars", 2_000_000),
    };

    internal static IReadOnlyList<string> ParseArgs(string? json, IReadOnlyList<string> fallback)
    {
        if (string.IsNullOrWhiteSpace(json)) return fallback;
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) is { Count: > 0 } parsed ? parsed : fallback;
        }
        catch (JsonException) { return fallback; }
    }
}
