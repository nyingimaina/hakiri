using System.Text;
using System.Text.Json;
using Hakiri.Ai.Process;

namespace Hakiri.Ai.Codex;

/// <summary>
/// Headless OpenAI Codex CLI adapter (<c>codex exec --json</c>). Defaults to a read-only sandbox: it may read and
/// explain, but it is not given workspace write access. A consumer that needs more must supply explicit arguments.
/// </summary>
public sealed class CodexRuntime : ProcessAiRuntime
{
    public const string RuntimeId = "codex";

    public CodexRuntime(ProcessRuntimeOptions options) : base(options) { }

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
        if (!string.IsNullOrWhiteSpace(task.Model) && !args.Contains("-m"))
            args.AddRange(["-m", task.Model]);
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

            if (root.TryGetProperty("item", out var item) && item.ValueKind == JsonValueKind.Object)
            {
                var itemType = item.TryGetProperty("type", out var itemTypeNode) ? itemTypeNode.GetString() ?? string.Empty : string.Empty;
                var itemText = ReadString(item, "text") ?? ReadString(item, "content");
                if (itemText is { Length: > 0 } && itemType is "agent_message" or "message" or "assistant_message")
                    events.Add(new AiTextDelta(itemText));
                else if (itemText is { Length: > 0 } && itemType is "reasoning" or "thought")
                    events.Add(new AiThinking(itemText));
                else if (itemType is "tool_call" or "function_call" or "tool_use")
                {
                    var id = ReadString(item, "id") ?? ReadString(item, "call_id") ?? string.Empty;
                    var name = ReadString(item, "name") ?? "tool";
                    var input = item.TryGetProperty("arguments", out var args) ? args.GetRawText() : "{}";
                    events.Add(new AiToolStarted(id, name, input));
                }
            }
            else if (type is "agent_message" or "message")
            {
                var said = ReadString(root, "text") ?? ReadString(root, "content");
                if (said is { Length: > 0 }) events.Add(new AiTextDelta(said));
            }
            else if (type is "reasoning" or "thought")
            {
                var thought = ReadString(root, "text") ?? ReadString(root, "content");
                if (thought is { Length: > 0 }) events.Add(new AiThinking(thought));
            }
        }
        catch (JsonException) { /* a log line or a partial event */ }
        return events;
    }

    protected override AiResult Parse(AiTask task, ProcessRunResult result, TimeSpan duration) =>
        ParseOutput(result.StdOut, result.ExitCode, duration, task.ResponseFormat);

    internal static AiResult ParseOutput(string stdout, int exitCode, TimeSpan duration, AiResponseFormat format)
    {
        var text = new StringBuilder();
        string? lastText = null;
        AiUsage usage = AiUsage.Empty;
        string? session = null;
        string? model = null;

        foreach (var raw in stdout.Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith('{')) continue;
            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) continue;

                if (root.TryGetProperty("session_id", out var s) && s.ValueKind == JsonValueKind.String) session ??= s.GetString();
                if (root.TryGetProperty("thread_id", out var thread) && thread.ValueKind == JsonValueKind.String) session ??= thread.GetString();
                if (root.TryGetProperty("model", out var m) && m.ValueKind == JsonValueKind.String) model = m.GetString();

                if (root.TryGetProperty("usage", out var usageNode) && usageNode.ValueKind == JsonValueKind.Object)
                    usage = ReadUsage(usageNode);
                else if (root.TryGetProperty("total_token_usage", out var total) && total.ValueKind == JsonValueKind.Object)
                    usage = ReadUsage(total);

                if (root.TryGetProperty("item", out var item) && item.ValueKind == JsonValueKind.Object)
                {
                    var type = item.TryGetProperty("type", out var t) ? t.GetString() : null;
                    if (type is "agent_message" or "message" or "assistant_message")
                        lastText = ReadString(item, "text") ?? ReadString(item, "content") ?? lastText;
                }

                lastText = ReadString(root, "text") ?? lastText;
                var kind = ReadString(root, "type");
                if (kind is "agent_message" or "message")
                    lastText = ReadString(root, "content") ?? lastText;
            }
            catch (JsonException) { /* a log line or a partial event */ }
        }

        if (lastText is { Length: > 0 }) text.Append(lastText);
        var final = text.ToString();
        if (string.IsNullOrWhiteSpace(final)) final = stdout.Trim();

        if (exitCode != 0)
            return AiResult.Fail(AiErrorCode.ProviderError, $"Codex exited with code {exitCode}.");

        return new AiResult
        {
            Success = true,
            Text = final,
            Structured = format.Kind == AiResponseKind.Json ? TryJson(final) : null,
            Usage = usage,
            SessionId = session,
            Duration = duration,
            Models = string.IsNullOrWhiteSpace(model) ? [] : [model],
        };
    }

    private static string? ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static AiUsage ReadUsage(JsonElement usage) => new(
        ReadInt(usage, "input_tokens") ?? ReadInt(usage, "prompt_tokens"),
        ReadInt(usage, "output_tokens") ?? ReadInt(usage, "completion_tokens"),
        ReadInt(usage, "cached_input_tokens"),
        null,
        1,
        null);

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
        "OpenAI Codex CLI",
        "OpenAI's coding agent, run headless with codex exec.",
        new AiRuntimeCapabilities
        {
            CanUseTools = true,
            CanEditFiles = false,
            CanRunCommands = false,
            ReportsUsage = true,
            CanStream = true,
        },
        options => new CodexRuntime(new ProcessRuntimeOptions
        {
            Command = options.Get("command", "codex"),
            Args = ParseArgs(options.Get("args"), ["exec", "--sandbox", "read-only", "--json", "{prompt}"]),
            MaxPromptChars = options.GetInt("maxPromptChars", 120_000),
            MaxOutputChars = options.GetInt("maxOutputChars", 2_000_000),
        }),
        async (options, ct) =>
        {
            var runner = new ProcessRunner();
            var probe = await runner.RunAsync(options.Get("command", "codex"), ["--version"], null, null, null, TimeSpan.FromSeconds(20), 4096, ct);
            return probe.StartError is not null
                ? new AiRuntimeProbe(false, $"Codex is not available: {probe.StartError}")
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
