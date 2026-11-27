using System.Text.Json;
using Hakiri.Ai.Process;

namespace Hakiri.Ai.Gemini;

/// <summary>
/// Headless Gemini CLI adapter (<c>gemini --prompt ... --output-format json</c>). Defaults to plan approval so it
/// may read and explain without editing the workspace.
/// </summary>
public sealed class GeminiRuntime : ProcessAiRuntime
{
    public const string RuntimeId = "gemini";

    public GeminiRuntime(ProcessRuntimeOptions options) : base(options) { }

    public override string Id => RuntimeId;

    public override AiRuntimeCapabilities Capabilities { get; } = new()
    {
        CanUseTools = true,
        CanEditFiles = false,
        CanRunCommands = false,
        ReportsUsage = true,
        CanStream = true,
    };

    protected override IReadOnlyList<string> BuildArgs(AiTask task, string prompt, string workingDirectory)
    {
        var args = Options.Args
            .Select(a => a.Replace("{prompt}", prompt, StringComparison.Ordinal)
                          .Replace("{dir}", workingDirectory, StringComparison.Ordinal))
            .ToList();
        if (!string.IsNullOrWhiteSpace(task.Model) && !args.Contains("--model"))
            args.AddRange(["--model", task.Model]);
        return args;
    }

    public override IEnumerable<AiEvent> EventsFromLine(string line)
    {
        var events = new List<AiEvent>();
        line = line.Trim();
        if (!line.StartsWith('{')) return events;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            var type = root.TryGetProperty("type", out var typeNode) ? typeNode.GetString() ?? string.Empty : string.Empty;

            if (type is "text" or "content" or "message")
            {
                var said = ReadString(root, "text") ?? ReadString(root, "content") ?? ReadString(root, "response");
                if (said is { Length: > 0 }) events.Add(new AiTextDelta(said));
            }
            else if (type is "thought" or "reasoning")
            {
                var thought = ReadString(root, "text") ?? ReadString(root, "content");
                if (thought is { Length: > 0 }) events.Add(new AiThinking(thought));
            }
            else if (type is "tool_call" or "function_call" or "tool_use")
            {
                var id = ReadString(root, "id") ?? ReadString(root, "call_id") ?? string.Empty;
                var name = ReadString(root, "name") ?? "tool";
                var input = root.TryGetProperty("args", out var args) ? args.GetRawText()
                    : root.TryGetProperty("arguments", out var arguments) ? arguments.GetRawText()
                    : "{}";
                events.Add(new AiToolStarted(id, name, input));
            }
        }
        catch (JsonException) { /* a log line or a partial event */ }
        return events;
    }

    protected override AiResult Parse(AiTask task, ProcessRunResult result, TimeSpan duration) =>
        ParseOutput(result.StdOut, result.ExitCode, duration, task.ResponseFormat);

    internal static AiResult ParseOutput(string stdout, int exitCode, TimeSpan duration, AiResponseFormat format)
    {
        if (exitCode != 0)
            return AiResult.Fail(AiErrorCode.ProviderError, $"Gemini exited with code {exitCode}.");

        var text = stdout.Trim();
        var usage = AiUsage.Empty;
        string? session = null;
        string? model = null;

        var parsed = false;
        if (TryParseObject(stdout, out var single))
        {
            parsed = true;
            Apply(single, ref text, ref usage, ref session, ref model);
        }
        else
        {
            var lastText = string.Empty;
            foreach (var raw in stdout.Split('\n'))
            {
                if (!TryParseObject(raw, out var line)) continue;
                parsed = true;
                var candidate = string.Empty;
                Apply(line, ref candidate, ref usage, ref session, ref model);
                if (candidate.Length > 0) lastText = candidate;
            }
            if (lastText.Length > 0) text = lastText;
        }

        if (!parsed) text = stdout.Trim();

        return new AiResult
        {
            Success = true,
            Text = text,
            Structured = format.Kind == AiResponseKind.Json ? TryJson(text) : null,
            Usage = usage,
            SessionId = session,
            Duration = duration,
            Models = string.IsNullOrWhiteSpace(model) ? [] : [model],
        };
    }

    private static void Apply(JsonElement root, ref string text, ref AiUsage usage, ref string? session, ref string? model)
    {
        if (root.ValueKind != JsonValueKind.Object) return;

        var candidate = ReadString(root, "response") ?? ReadString(root, "text") ?? ReadString(root, "content");
        if (candidate is { Length: > 0 }) text = candidate;

        session ??= ReadString(root, "session_id") ?? ReadString(root, "sessionId");
        model ??= ReadString(root, "model");

        if (root.TryGetProperty("stats", out var stats) && stats.ValueKind == JsonValueKind.Object)
            usage = ReadUsage(stats);
        else if (root.TryGetProperty("usageMetadata", out var metadata) && metadata.ValueKind == JsonValueKind.Object)
            usage = new AiUsage(
                ReadInt(metadata, "promptTokenCount"),
                ReadInt(metadata, "candidatesTokenCount"),
                ReadInt(metadata, "cachedContentTokenCount"),
                null,
                1);
    }

    private static bool TryParseObject(string value, out JsonElement root)
    {
        root = default;
        var trimmed = value.Trim();
        if (!trimmed.StartsWith('{')) return false;
        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            root = doc.RootElement.Clone();
            return true;
        }
        catch (JsonException) { return false; }
    }

    private static string? ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static AiUsage ReadUsage(JsonElement usage) => new(
        ReadInt(usage, "input_tokens") ?? ReadInt(usage, "prompt_tokens"),
        ReadInt(usage, "output_tokens") ?? ReadInt(usage, "completion_tokens"),
        ReadInt(usage, "cached_tokens"),
        null,
        1);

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
        "Gemini CLI",
        "Google's Gemini agent, run headless with JSON output.",
        new AiRuntimeCapabilities
        {
            CanUseTools = true,
            CanEditFiles = false,
            CanRunCommands = false,
            ReportsUsage = true,
            CanStream = true,
        },
        options => new GeminiRuntime(new ProcessRuntimeOptions
        {
            Command = options.Get("command", "gemini"),
            Args = ParseArgs(options.Get("args"), ["--prompt", "{prompt}", "--output-format", "stream-json", "--approval-mode", "plan"]),
            MaxPromptChars = options.GetInt("maxPromptChars", 120_000),
            MaxOutputChars = options.GetInt("maxOutputChars", 2_000_000),
        }),
        async (options, ct) =>
        {
            var runner = new ProcessRunner();
            var probe = await runner.RunAsync(options.Get("command", "gemini"), ["--version"], null, null, null, TimeSpan.FromSeconds(20), 4096, ct);
            return probe.StartError is not null
                ? new AiRuntimeProbe(false, $"Gemini CLI is not available: {probe.StartError}")
                : new AiRuntimeProbe(true, probe.StdOut.Trim() + " is installed.");
        });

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
