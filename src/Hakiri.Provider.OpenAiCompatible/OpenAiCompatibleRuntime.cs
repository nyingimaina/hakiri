using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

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
        CanStream = true,
        SupportsJsonSchema = true,
        ReportsUsage = true,
        CanUseTools = false,
        ListsModels = true,
    };

    /// <summary>
    /// The model ids this endpoint offers (GET /models). OpenAI and Ollama both return the same shape; a provider
    /// that does not implement it answers 404, which is reported as a plain provider error. Nothing is cached, so a
    /// caller asking again sees a newly deployed model.
    /// </summary>
    public async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{_options.BaseUrl.TrimEnd('/')}/models");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey ?? string.Empty);
        if (!string.IsNullOrWhiteSpace(_options.Organization))
            request.Headers.Add("OpenAI-Organization", _options.Organization);
        foreach (var (name, value) in _options.Headers) request.Headers.TryAddWithoutValidation(name, value);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new AiException(AiErrorCode.Unavailable, "The model list could not be read. Check the network and the base URL.", ex);
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
                throw AiException.FromHttp((int)response.StatusCode,
                    $"The provider refused the model list ({(int)response.StatusCode}).");

            try
            {
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
                    return ReadIds(data, "id");
                if (root.TryGetProperty("models", out var models) && models.ValueKind == JsonValueKind.Array)
                    return ReadIds(models, "name");
                return [];
            }
            catch (JsonException ex)
            {
                throw new AiException(AiErrorCode.ProviderError, "The provider sent a model list Hakiri could not read.", ex);
            }
        }
    }

    private static IReadOnlyList<string> ReadIds(JsonElement array, string nameProperty) =>
        array.EnumerateArray()
            .Select(item => item.ValueKind == JsonValueKind.String
                ? item.GetString()
                : item.TryGetProperty(nameProperty, out var value) ? value.GetString() : null)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();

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
        var channel = Channel.CreateUnbounded<AiEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true,
        });
        _ = Task.Run(() => PumpAsync(task, channel.Writer, ct), CancellationToken.None);
        await foreach (var item in channel.Reader.ReadAllAsync(ct))
            yield return item;
    }

    private async Task PumpAsync(AiTask task, ChannelWriter<AiEvent> writer, CancellationToken ct)
    {
        var started = DateTime.UtcNow;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(task.Timeout);

        HttpResponseMessage? response = null;
        Stream? stream = null;
        StreamReader? reader = null;
        try
        {
            await writer.WriteAsync(new AiStarted(Id, task.Model ?? _options.Model), ct);

            using var request = new HttpRequestMessage(HttpMethod.Post, $"{_options.BaseUrl.TrimEnd('/')}/chat/completions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey ?? string.Empty);
            if (!string.IsNullOrWhiteSpace(_options.Organization))
                request.Headers.Add("OpenAI-Organization", _options.Organization);
            foreach (var (name, value) in _options.Headers) request.Headers.TryAddWithoutValidation(name, value);
            request.Content = new StringContent(BuildBody(task, stream: true), Encoding.UTF8, "application/json");

            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(timeout.Token);
                await writer.WriteAsync(new AiFailed(StatusToCode((int)response.StatusCode), DescribeError(body, (int)response.StatusCode)), ct);
                return;
            }

            stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            reader = new StreamReader(stream);
            var text = new StringBuilder();
            var usage = AiUsage.Empty;
            var model = task.Model ?? _options.Model;

            while (true)
            {
                var line = await reader.ReadLineAsync(timeout.Token);
                if (line is null) break;
                if (line.Length == 0 || !line.StartsWith("data:", StringComparison.Ordinal)) continue;

                var data = line["data:".Length..].Trim();
                if (data == "[DONE]") break;
                try
                {
                    using var doc = JsonDocument.Parse(data);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("model", out var modelNode) && modelNode.ValueKind == JsonValueKind.String)
                        model = modelNode.GetString();
                    if (root.TryGetProperty("usage", out var usageNode) && usageNode.ValueKind == JsonValueKind.Object)
                        usage = ReadUsage(root);
                    if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
                        continue;

                    var delta = choices[0].GetProperty("delta");
                    if (delta.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String
                        && content.GetString() is { Length: > 0 } piece)
                    {
                        text.Append(piece);
                        await writer.WriteAsync(new AiTextDelta(piece), ct);
                    }
                    else if (delta.TryGetProperty("reasoning_content", out var reasoning) && reasoning.ValueKind == JsonValueKind.String
                             && reasoning.GetString() is { Length: > 0 } thought)
                    {
                        await writer.WriteAsync(new AiThinking(thought), ct);
                    }
                }
                catch (JsonException) { /* a keep-alive or a partial event */ }
            }

            if (usage != AiUsage.Empty) await writer.WriteAsync(new AiUsageEvent(usage), ct);

            var final = text.ToString();
            await writer.WriteAsync(new AiCompleted(new AiResult
            {
                Success = true,
                Text = final,
                Structured = task.ResponseFormat.Kind == AiResponseKind.Json ? TryParseJson(final) : null,
                Usage = usage,
                Duration = DateTime.UtcNow - started,
                Models = string.IsNullOrWhiteSpace(model) ? [] : [model],
            }), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await TryWriteAsync(writer, new AiFailed(AiErrorCode.Cancelled, "The request was cancelled."));
        }
        catch (OperationCanceledException)
        {
            await TryWriteAsync(writer, new AiFailed(AiErrorCode.Timeout, $"The request timed out after {task.Timeout.TotalSeconds:0} seconds."));
        }
        catch (Exception ex)
        {
            await TryWriteAsync(writer, new AiFailed(AiErrorCode.ProviderError, ex.Message));
        }
        finally
        {
            reader?.Dispose();
            stream?.Dispose();
            response?.Dispose();
            writer.TryComplete();
        }
    }

    private static async Task TryWriteAsync(ChannelWriter<AiEvent> writer, AiEvent item)
    {
        try { await writer.WriteAsync(item, CancellationToken.None); }
        catch (ChannelClosedException) { /* the consumer stopped listening */ }
    }

    private static JsonElement? TryParseJson(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        try
        {
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }
        catch (JsonException) { return null; }
    }

    internal string BuildBody(AiTask task, bool stream = false)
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
        if (stream)
        {
            body["stream"] = true;
            body["stream_options"] = new JsonObject { ["include_usage"] = true };
        }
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
