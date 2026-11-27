using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Hakiri.Ai.OpenAiCompatible;

public sealed record OpenAiCompatibleOptions
{
    public string BaseUrl { get; init; } = "https://api.openai.com/v1";
    public string? ApiKey { get; init; }
    public string? Model { get; init; }
    public string? Organization { get; init; }
    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// A small OpenAI-compatible chat-completions provider. It is deliberately non-agentic: one request, one answer,
/// no tool loop. The consumer owns prompts, schemas and tool handling.
/// </summary>
public sealed class OpenAiCompatibleRuntime : IAiRuntime
{
    public const string RuntimeId = "openai-compatible";

    private readonly OpenAiCompatibleOptions _options;
    private readonly HttpClient _http;

    public OpenAiCompatibleRuntime(OpenAiCompatibleOptions options, HttpClient? http = null)
    {
        _options = options;
        _http = http ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    }

    public string Id => RuntimeId;

    public AiRuntimeCapabilities Capabilities { get; } = new()
    {
        CanStream = false,
        SupportsJsonSchema = true,
        ReportsUsage = true,
        CanUseTools = false,
        ListsModels = false,
    };

    public async Task<AiResult> RunAsync(AiTask task, CancellationToken ct = default)
    {
        var started = DateTime.UtcNow;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(task.Timeout);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{_options.BaseUrl.TrimEnd('/')}/chat/completions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey ?? string.Empty);
            if (!string.IsNullOrWhiteSpace(_options.Organization))
                request.Headers.Add("OpenAI-Organization", _options.Organization);
            foreach (var (name, value) in _options.Headers) request.Headers.TryAddWithoutValidation(name, value);
            request.Content = new StringContent(BuildBody(task), Encoding.UTF8, "application/json");

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var text = await response.Content.ReadAsStringAsync(timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                var message = DescribeError(text, (int)response.StatusCode);
                return AiResult.Fail(StatusToCode((int)response.StatusCode), message);
            }

            return Parse(task, text, DateTime.UtcNow - started);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return AiResult.Fail(AiErrorCode.Cancelled, "The request was cancelled.");
        }
        catch (OperationCanceledException)
        {
            return AiResult.Fail(AiErrorCode.Timeout, $"The request timed out after {task.Timeout.TotalSeconds:0} seconds.");
        }
        catch (HttpRequestException ex)
        {
            return AiResult.Fail(AiErrorCode.Unavailable, $"The provider could not be reached: {ex.Message}");
        }
    }

    public async IAsyncEnumerable<AiEvent> StreamAsync(AiTask task, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        yield return new AiStarted(Id, task.Model ?? _options.Model);
        var result = await RunAsync(task, ct);
        if (result.Success && !string.IsNullOrEmpty(result.Text))
            yield return new AiTextDelta(result.Text);
        yield return result.Success
            ? new AiCompleted(result)
            : new AiFailed(result.ErrorCode ?? AiErrorCode.Unknown, result.ErrorMessage ?? "The provider failed.");
    }

    internal string BuildBody(AiTask task)
    {
        var system = AiPromptBuilder.BuildSystemPrompt(task);
        if (task.ResponseFormat.Kind == AiResponseKind.Json && !string.IsNullOrWhiteSpace(task.ResponseFormat.JsonSchema))
            system += "\n\nReturn only JSON matching this schema:\n" + task.ResponseFormat.JsonSchema;

        var messages = new JsonArray { new JsonObject { ["role"] = "system", ["content"] = system } };
        var hasUser = false;
        foreach (var message in task.Messages.Where(m => m.Role != AiRole.System))
        {
            hasUser |= message.Role == AiRole.User;
            messages.Add(new JsonObject
            {
                ["role"] = message.Role switch
                {
                    AiRole.Assistant => "assistant",
                    AiRole.Tool => "tool",
                    _ => "user",
                },
                ["content"] = message.Content,
            });
        }

        if (!hasUser)
            messages.Add(new JsonObject { ["role"] = "user", ["content"] = AiPromptBuilder.BuildUserText(task) is { Length: > 0 } text ? text : "Follow the system instructions." });

        var body = new JsonObject
        {
            ["model"] = task.Model ?? _options.Model ?? throw new AiException(AiErrorCode.InvalidRequest, "No model was chosen."),
            ["messages"] = messages,
        };
        if (task.Budget.MaxOutputTokens is { } max) body["max_tokens"] = max;
        if (task.ResponseFormat.Kind == AiResponseKind.Json) body["response_format"] = new JsonObject { ["type"] = "json_object" };
        return body.ToJsonString();
    }

    private static AiResult Parse(AiTask task, string json, TimeSpan duration)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
                return AiResult.Fail(AiErrorCode.UnsupportedOutput, "The provider returned no choices.");

            var message = choices[0].GetProperty("message");
            var text = ReadContent(message);
            var toolCalls = ReadToolCalls(message);
            var usage = ReadUsage(root);
            var model = root.TryGetProperty("model", out var m) && m.ValueKind == JsonValueKind.String
                ? m.GetString()
                : task.Model;

            JsonElement? structured = null;
            if (task.ResponseFormat.Kind == AiResponseKind.Json && !string.IsNullOrWhiteSpace(text))
            {
                try
                {
                    using var parsed = JsonDocument.Parse(text);
                    structured = parsed.RootElement.Clone();
                }
                catch (JsonException)
                {
                    return new AiResult
                    {
                        Success = false,
                        Text = text,
                        Usage = usage,
                        ErrorCode = AiErrorCode.UnsupportedOutput,
                        ErrorMessage = "The provider did not return valid JSON.",
                        Duration = duration,
                    };
                }
            }

            return new AiResult
            {
                Success = true,
                Text = text,
                Structured = structured,
                ToolCalls = toolCalls,
                Usage = usage,
                Duration = duration,
                Models = string.IsNullOrWhiteSpace(model) ? [] : [model],
            };
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return AiResult.Fail(AiErrorCode.UnsupportedOutput, $"The provider returned an unexpected response: {ex.Message}");
        }
    }

    private static string? ReadContent(JsonElement message)
    {
        if (!message.TryGetProperty("content", out var content)) return null;
        if (content.ValueKind == JsonValueKind.String) return content.GetString();
        if (content.ValueKind != JsonValueKind.Array) return null;
        var parts = new List<string>();
        foreach (var part in content.EnumerateArray())
            if (part.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
                parts.Add(text.GetString() ?? string.Empty);
        return string.Join(string.Empty, parts);
    }

    private static List<AiToolCall> ReadToolCalls(JsonElement message)
    {
        var calls = new List<AiToolCall>();
        if (!message.TryGetProperty("tool_calls", out var toolCalls) || toolCalls.ValueKind != JsonValueKind.Array)
            return calls;
        foreach (var call in toolCalls.EnumerateArray())
        {
            var id = call.TryGetProperty("id", out var i) ? i.GetString() : null;
            if (!call.TryGetProperty("function", out var function)) continue;
            var name = function.TryGetProperty("name", out var n) ? n.GetString() : null;
            var arguments = function.TryGetProperty("arguments", out var a) ? a.GetString() : null;
            if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name))
                calls.Add(new AiToolCall(id!, name!, arguments ?? "{}"));
        }
        return calls;
    }

    private static AiUsage ReadUsage(JsonElement root)
    {
        if (!root.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object)
            return AiUsage.Empty;
        return new AiUsage(
            ReadInt(usage, "prompt_tokens"),
            ReadInt(usage, "completion_tokens"),
            ReadInt(usage, "prompt_cache_hit_tokens"),
            null,
            1,
            null);
    }

    private static int? ReadInt(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n)
            ? n
            : null;

    private static AiErrorCode StatusToCode(int status) => status switch
    {
        400 => AiErrorCode.InvalidRequest,
        401 => AiErrorCode.Unauthorized,
        403 => AiErrorCode.Forbidden,
        404 => AiErrorCode.NotFound,
        429 => AiErrorCode.RateLimited,
        >= 500 => AiErrorCode.Unavailable,
        _ => AiErrorCode.ProviderError,
    };

    private static string DescribeError(string body, int status)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var error) && error.TryGetProperty("message", out var message))
                return $"{status}: {message.GetString()}";
        }
        catch (JsonException) { /* fall through */ }
        return $"{status}: The provider rejected the request.";
    }

    public static AiRuntimeDescriptor Descriptor() => new(
        RuntimeId,
        "OpenAI-compatible",
        "Any OpenAI-compatible chat-completions endpoint.",
        new AiRuntimeCapabilities
        {
            CanStream = false,
            SupportsJsonSchema = true,
            ReportsUsage = true,
            CanUseTools = false,
            ListsModels = false,
        },
        options => new OpenAiCompatibleRuntime(new OpenAiCompatibleOptions
        {
            BaseUrl = options.Get("baseUrl", "https://api.openai.com/v1"),
            ApiKey = options.Get("apiKey"),
            Model = options.Model ?? options.Get("model"),
            Organization = options.Get("organization"),
        }),
        (options, _) => Task.FromResult(new AiRuntimeProbe(
            !string.IsNullOrWhiteSpace(options.Get("apiKey")),
            string.IsNullOrWhiteSpace(options.Get("apiKey"))
                ? "No API key was configured."
                : "An API key is configured.")));
}
