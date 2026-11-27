using System.Text;
using System.Text.Json;
using Hakiri.Ai.Process;

namespace Hakiri.Ai.OpenCode;

/// <summary>
/// Headless opencode adapter. Defaults to the plan agent: it may read and explain, but is not given edit or shell
/// permission. A consumer that needs more must supply explicit arguments and accept the capability change.
/// </summary>
public sealed class OpenCodeRuntime : ProcessAiRuntime
{
    public const string RuntimeId = "opencode";

    public OpenCodeRuntime(ProcessRuntimeOptions options) : base(options) { }

    public override string Id => RuntimeId;

    public override AiRuntimeCapabilities Capabilities { get; } = new()
    {
        CanUseTools = true,
        CanEditFiles = false,
        CanRunCommands = false,
        CanResumeSession = true,
        ReportsUsage = true,
        ReportsCost = true,
        CanStream = true,
        ListsModels = true,
    };

    protected override IReadOnlyList<string> BuildArgs(AiTask task, string prompt, string workingDirectory)
    {
        var args = Options.Args
            .Select(a => a.Replace("{prompt}", prompt, StringComparison.Ordinal)
                          .Replace("{dir}", workingDirectory, StringComparison.Ordinal))
            .ToList();
        var model = task.Model ?? task.Metadata.GetValueOrDefault("model");
        if (!string.IsNullOrWhiteSpace(model) && !args.Contains("-m")) args.AddRange(["-m", model]);
        if (!string.IsNullOrWhiteSpace(task.SessionId) && !args.Contains("--session")) args.AddRange(["--session", task.SessionId]);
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
            var type = root.TryGetProperty("type", out var typeNode) ? typeNode.GetString() : null;
            if (!root.TryGetProperty("part", out var part) || part.ValueKind != JsonValueKind.Object) return events;

            switch (type)
            {
                case "text" when part.TryGetProperty("text", out var text) && text.GetString() is { Length: > 0 } said:
                    events.Add(new AiTextDelta(said));
                    break;
                case "reasoning" when part.TryGetProperty("text", out var reasoning) && reasoning.GetString() is { Length: > 0 } thought:
                    events.Add(new AiThinking(thought));
                    break;
                case "tool_use" when part.TryGetProperty("tool", out var tool):
                    var id = part.TryGetProperty("callID", out var call) ? call.GetString() ?? string.Empty
                        : part.TryGetProperty("id", out var idNode) ? idNode.GetString() ?? string.Empty : string.Empty;
                    var input = part.TryGetProperty("state", out var state) && state.TryGetProperty("input", out var inputNode)
                        ? inputNode.GetRawText()
                        : "{}";
                    events.Add(new AiToolStarted(id, tool.GetString() ?? "tool", input));
                    break;
                case "tool_result":
                    var resultId = part.TryGetProperty("callID", out var resultCall) ? resultCall.GetString() ?? string.Empty : string.Empty;
                    var failed = part.TryGetProperty("isError", out var isError) && isError.ValueKind == JsonValueKind.True;
                    events.Add(new AiToolFinished(resultId, !failed, null));
                    break;
            }
        }
        catch (JsonException) { /* a log line or a partial event */ }
        return events;
    }

    protected override AiResult Parse(AiTask task, ProcessRunResult result, TimeSpan duration)
    {
        var text = new StringBuilder();
        var input = 0;
        var output = 0;
        double cost = 0;
        string? session = null;
        string? error = null;
        var finished = false;

        foreach (var raw in result.StdOut.Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith('{')) continue;
            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type)) continue;
                if (root.TryGetProperty("sessionID", out var s) && s.ValueKind == JsonValueKind.String) session ??= s.GetString();

                switch (type.GetString())
                {
                    case "text" when root.TryGetProperty("part", out var part) && part.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String:
                        text.Clear();
                        text.Append(t.GetString());
                        break;
                    case "step_finish" when root.TryGetProperty("part", out var done):
                        finished = true;
                        if (done.TryGetProperty("cost", out var c) && c.ValueKind == JsonValueKind.Number) cost += c.GetDouble();
                        if (done.TryGetProperty("tokens", out var tokens))
                        {
                            if (tokens.TryGetProperty("input", out var i) && i.ValueKind == JsonValueKind.Number) input += i.GetInt32();
                            if (tokens.TryGetProperty("output", out var o) && o.ValueKind == JsonValueKind.Number) output += o.GetInt32();
                        }
                        break;
                    case "error" when root.TryGetProperty("error", out var e):
                        error = ReadError(e);
                        break;
                }
            }
            catch (JsonException) { /* a log line or a partial event */ }
        }

        var finalText = text.ToString();
        if (!finished && string.IsNullOrWhiteSpace(finalText) && result.ExitCode == 0)
            finalText = result.StdOut.Trim();

        return new AiResult
        {
            Success = result.ExitCode == 0 && error is null,
            Text = finalText,
            Structured = task.ResponseFormat.Kind == AiResponseKind.Json && !string.IsNullOrWhiteSpace(finalText) ? TryJson(finalText) : null,
            Usage = new AiUsage(input, output, null, null, 1, cost),
            SessionId = session,
            ErrorCode = error is not null ? AiErrorCode.ProviderError : null,
            ErrorMessage = error,
            Duration = duration,
        };
    }

    private static string ReadError(JsonElement error)
    {
        var name = error.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : "Error";
        if (!error.TryGetProperty("data", out var data)) return name ?? "Error";
        var message = data.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
        return message ?? name ?? "Error";
    }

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
        "opencode",
        "Many model providers through the headless opencode program.",
        new AiRuntimeCapabilities
        {
            CanUseTools = true,
            CanEditFiles = false,
            CanRunCommands = false,
            CanResumeSession = true,
            ReportsUsage = true,
            ReportsCost = true,
            CanStream = true,
            ListsModels = true,
        },
        options => new OpenCodeRuntime(FromOptions(options)),
        async (options, ct) =>
        {
            var runner = new ProcessRunner();
            var command = options.Get("command", "opencode");
            var probe = await runner.RunAsync(command, ["--version"], null, null, null, TimeSpan.FromSeconds(20), 4096, ct);
            return probe.StartError is not null
                ? new AiRuntimeProbe(false, $"opencode is not available: {probe.StartError}")
                : new AiRuntimeProbe(true, probe.StdOut.Trim() + " is installed.");
        },
        async (options, ct) =>
        {
            var runner = new ProcessRunner();
            var probe = await runner.RunAsync(options.Get("command", "opencode"), ["models"], null, null, null, TimeSpan.FromSeconds(30), 200_000, ct);
            return probe.ExitCode == 0
                ? probe.StdOut.Split('\n').Select(l => l.Trim()).Where(l => l.Contains('/') && !l.Contains(' ')).Distinct().Order().ToList()
                : [];
        });

    private static ProcessRuntimeOptions FromOptions(AiRuntimeOptions options) => new()
    {
        Command = options.Get("command", "opencode"),
        Args = ParseArgs(options.Get("args"), ["run", "--format", "json", "--agent", "plan", "--dir", "{dir}", "{prompt}"]),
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
