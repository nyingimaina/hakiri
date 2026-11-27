using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hakiri.Ai;
using Hakiri.Toolkit;

namespace Hakiri.Sidecar;

internal sealed class SidecarException(int code, string message, JsonNode? data = null) : Exception(message)
{
    public int Code { get; } = code;
    public JsonNode? Payload { get; } = data;
}

/// <summary>
/// JSON-RPC 2.0 over newline-delimited JSON. stdout is protocol only; stderr is logs.
/// </summary>
public sealed class SidecarServer
{
    private readonly TextReader _input;
    private readonly TextWriter _output;
    private readonly SidecarOptions _options;
    private readonly Func<HakiriSetupOptions, CancellationToken, Task<HakiriSetupResult>> _setupFactory;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly SemaphoreSlim _setupGate = new(1, 1);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _asks = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _toolGates = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Task> _pending = [];
    private readonly object _pendingGate = new();
    private HakiriSetupResult? _setup;
    private bool _stopping;

    public SidecarServer(
        TextReader input,
        TextWriter output,
        SidecarOptions options,
        Func<HakiriSetupOptions, CancellationToken, Task<HakiriSetupResult>>? setupFactory = null)
    {
        _input = input;
        _output = output;
        _output.NewLine = "\n";
        _options = options;
        _setupFactory = setupFactory ?? HakiriBootstrap.SetupAsync;
    }

    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        SidecarLog.Info($"Hakiri sidecar started (protocol {SidecarProtocol.Version}).");
        while (!_stopping && !ct.IsCancellationRequested)
        {
            var line = await _input.ReadLineAsync(ct);
            if (line is null) break;
            if (string.IsNullOrWhiteSpace(line)) continue;
            await HandleLineAsync(line, ct);
        }

        _stopping = true;
        Task[] pending;
        lock (_pendingGate) pending = _pending.ToArray();
        try
        {
            await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        }
        catch (TimeoutException)
        {
            foreach (var cts in _asks.Values)
            {
                try { cts.Cancel(); } catch { /* already disposed */ }
            }
            try { await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(2), CancellationToken.None); }
            catch { /* the process is closing */ }
        }
        catch { /* the process is closing */ }

        SidecarLog.Info("Hakiri sidecar stopped.");
        return 0;
    }

    private async Task HandleLineAsync(string line, CancellationToken ct)
    {
        JsonDocument document;
        try { document = JsonDocument.Parse(line); }
        catch (JsonException ex)
        {
            await WriteErrorAsync(null, -32700, "Parse error.", ErrorData("ParseError", detail: ex.Message));
            return;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                await WriteErrorAsync(null, -32600, "A request must be a JSON object.");
                return;
            }

            var id = root.TryGetProperty("id", out var idNode) ? idNode.Clone() : (JsonElement?)null;
            var method = root.TryGetProperty("method", out var methodNode) && methodNode.ValueKind == JsonValueKind.String
                ? methodNode.GetString()
                : null;
            var parameters = root.TryGetProperty("params", out var paramsNode) ? paramsNode.Clone() : (JsonElement?)null;

            if (string.IsNullOrWhiteSpace(method))
            {
                await WriteErrorAsync(id, -32600, "A method is required.");
                return;
            }

            if (method == "ask")
            {
                StartAsk(id, parameters, ct);
                return;
            }

            if (method == "shutdown")
            {
                await WriteResultAsync(id, new JsonObject { ["ok"] = true });
                _stopping = true;
                return;
            }

            try
            {
                var result = await DispatchAsync(method, parameters, ct);
                await WriteResultAsync(id, result);
            }
            catch (SidecarException ex)
            {
                await WriteErrorAsync(id, ex.Code, ex.Message, ex.Payload);
            }
            catch (AiException ex)
            {
                await WriteErrorAsync(id, -32000, ex.Message, ErrorData(ex.Code.ToString()));
            }
            catch (OperationCanceledException)
            {
                await WriteErrorAsync(id, -32000, "The request was cancelled.", ErrorData("Cancelled"));
            }
            catch (Exception ex)
            {
                SidecarLog.Error(ex, "Unhandled request error");
                await WriteErrorAsync(id, -32603, "Internal error.");
            }
        }
    }

    private void StartAsk(JsonElement? id, JsonElement? parameters, CancellationToken ct)
    {
        if (id is null)
        {
            SidecarLog.Warn("Ignoring an ask notification: ask requires an id.");
            return;
        }

        var key = id.Value.GetRawText();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (!_asks.TryAdd(key, cts))
        {
            cts.Dispose();
            _ = WriteErrorAsync(id, -32600, "A request with that id is already running.", ErrorData("DuplicateRequestId"));
            return;
        }

        var task = Task.Run(() => HandleAskAsync(id.Value.Clone(), parameters, key, cts.Token), CancellationToken.None);
        lock (_pendingGate) _pending.Add(task);
        _ = task.ContinueWith(completed =>
        {
            _asks.TryRemove(key, out var ignored);
            cts.Dispose();
            lock (_pendingGate) _pending.Remove(task);
        }, TaskScheduler.Default);
    }

    private async Task<JsonNode> DispatchAsync(string method, JsonElement? parameters, CancellationToken ct) => method switch
    {
        "hello" => Hello(),
        "setup" => SetupJson(await EnsureSetupAsync(Refresh(parameters), PreferLocal(parameters), Model(parameters), ct)),
        "refresh" => SetupJson(await EnsureSetupAsync(true, PreferLocal(parameters), Model(parameters), ct)),
        "ping" => new JsonObject { ["pong"] = true, ["utc"] = DateTimeOffset.UtcNow.ToString("O") },
        "cancel" => await CancelAsync(parameters),
        "install" => await InstallAsync(parameters, ct),
        _ => throw new SidecarException(-32601, $"Unknown method '{method}'."),
    };

    private static JsonObject Hello()
    {
        var version = typeof(SidecarServer).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion?.Split('+')[0] ?? "0.0.0";

        return new JsonObject
        {
            ["protocolVersion"] = SidecarProtocol.Version,
            ["hakiriVersion"] = version,
            ["platform"] = Platform(),
            ["capabilities"] = new JsonArray("stdin-stdio", "streaming", "cancel", "install", "transcripts"),
            ["methods"] = new JsonArray(SidecarProtocol.Methods.Select(m => (JsonNode)JsonValue.Create(m)!).ToArray()),
            ["events"] = new JsonArray(SidecarProtocol.Events.Select(e => (JsonNode)JsonValue.Create(e)!).ToArray()),
        };
    }

    private async Task<HakiriSetupResult> EnsureSetupAsync(bool refresh, bool? preferLocal, string? model, CancellationToken ct)
    {
        if (_setup is not null && !refresh) return _setup;

        await _setupGate.WaitAsync(ct);
        try
        {
            if (_setup is not null && !refresh) return _setup;
            _setup = await _setupFactory(new HakiriSetupOptions
            {
                ConfigPath = string.IsNullOrWhiteSpace(_options.ConfigPath) ? null : _options.ConfigPath,
                PreferLocal = preferLocal ?? _options.PreferLocal,
                Model = string.IsNullOrWhiteSpace(model) ? _options.Model : model,
            }, ct);
            SidecarLog.Info($"Setup: {_setup.Summary}");
            return _setup;
        }
        finally
        {
            _setupGate.Release();
        }
    }

    private static JsonObject SetupJson(HakiriSetupResult setup) => new()
    {
        ["ready"] = setup.Ready,
        ["summary"] = setup.Summary,
        ["selectedTool"] = setup.Selected?.Descriptor.Id,
        ["nextSteps"] = new JsonArray(setup.NextSteps.Select(s => (JsonNode)StepJson(s)).ToArray()),
        ["tools"] = new JsonArray(setup.Tools.Select(t => (JsonNode)ToolJson(t)).ToArray()),
    };

    private static JsonObject ToolJson(ToolStatus status) => new()
    {
        ["id"] = status.Descriptor.Id,
        ["title"] = status.Descriptor.Title,
        ["found"] = status.Found,
        ["version"] = status.Version,
        ["command"] = status.Command,
        ["auth"] = status.Auth.ToString(),
        ["ready"] = status.Ready,
        ["nextSteps"] = new JsonArray(status.NextSteps.Select(s => (JsonNode)StepJson(s)).ToArray()),
    };

    private static JsonObject StepJson(ToolStep step) => new()
    {
        ["title"] = step.Title,
        ["description"] = step.Description,
        ["command"] = step.Command,
        ["url"] = step.Url,
        ["platform"] = step.Platform,
        ["canRun"] = step.CanRun,
    };

    private async Task<JsonNode> CancelAsync(JsonElement? parameters)
    {
        var requestId = parameters is { } p && p.ValueKind == JsonValueKind.Object && p.TryGetProperty("requestId", out var id)
            ? id.GetRawText()
            : null;
        if (requestId is null)
            throw new SidecarException(-32602, "cancel requires requestId.", ErrorData("InvalidParams"));

        var cancelled = false;
        if (_asks.TryGetValue(requestId, out var cts))
        {
            try { cts.Cancel(); cancelled = true; } catch { /* already finished */ }
        }
        return new JsonObject { ["cancelled"] = cancelled };
    }

    private async Task<JsonNode> InstallAsync(JsonElement? parameters, CancellationToken ct)
    {
        var toolId = Text(parameters, "toolId");
        var stepIndex = Integer(parameters, "stepIndex", -1);
        var confirm = Boolean(parameters, "confirm", false);

        if (string.IsNullOrWhiteSpace(toolId) || stepIndex < 0)
            throw new SidecarException(-32602, "install requires toolId and stepIndex.", ErrorData("InvalidParams"));
        if (!confirm)
            throw new SidecarException(-32000, "Installation requires confirm:true.", ErrorData("ConfirmationRequired"));

        var tool = ToolCatalog.Default.FirstOrDefault(t => t.Id.Equals(toolId, StringComparison.OrdinalIgnoreCase))
                   ?? throw new SidecarException(-32000, $"Unknown tool '{toolId}'.", ErrorData("UnknownTool"));

        var steps = tool.InstallSteps.Where(s => s.Matches(OperatingSystem.IsWindows())).ToList();
        if (stepIndex >= steps.Count)
            throw new SidecarException(-32000, $"There is no install step {stepIndex} for '{toolId}'.", ErrorData("UnknownStep"));
        var step = steps[stepIndex];
        if (!step.CanRun)
            throw new SidecarException(-32000, "That step needs a person in a terminal.", ErrorData("InteractiveStep"));

        var result = await new HakiriInstaller().RunAsync(step, null, ct);
        return new JsonObject
        {
            ["success"] = result.Success,
            ["command"] = result.Command,
            ["output"] = result.Output,
            ["error"] = result.Error,
        };
    }

    private async Task HandleAskAsync(JsonElement id, JsonElement? parameters, string key, CancellationToken ct)
    {
        try
        {
            var prompt = Text(parameters, "prompt");
            if (string.IsNullOrWhiteSpace(prompt))
                throw new SidecarException(-32602, "ask requires a prompt.", ErrorData("InvalidParams"));
            if (prompt.Length > 200_000)
                throw new SidecarException(-32602, "The prompt is too large.", ErrorData("PromptTooLarge"));

            var model = Text(parameters, "model");
            var setup = await EnsureSetupAsync(false, null, model, ct);
            var client = ResolveClient(setup, Text(parameters, "toolId"), model);
            if (client is null)
                throw new SidecarException(-32000, "No AI tool is ready. Follow the next steps, then try again.",
                    ErrorData("NoTool", setup.NextSteps));

            var gate = _toolGates.GetOrAdd(client.Tool.Id, _ => new SemaphoreSlim(_options.MaxConcurrentPerTool));
            await gate.WaitAsync(ct);
            try
            {
                var task = new AiTask
                {
                    SystemPrompt = Text(parameters, "system") ?? "You are a careful, helpful assistant. Say when you are not sure.",
                    Messages = [new AiMessage(AiRole.User, prompt)],
                    Model = model,
                    WorkingDirectory = Text(parameters, "workingDirectory"),
                    SessionId = Text(parameters, "sessionId"),
                    Timeout = TimeSpan.FromSeconds(Math.Clamp(Integer(parameters, "timeoutSeconds", 300), 1, 3600)),
                    Policy = AiPolicy.ReadOnly,
                    Budget = new AiBudget(
                        MaxOutputTokens: NullableInteger(parameters, "maxOutputTokens"),
                        MaxCostUsd: NullableDouble(parameters, "maxCostUsd")),
                    Metadata = Metadata(parameters) ?? new Dictionary<string, string>(),
                };

                if (!Boolean(parameters, "stream", true))
                {
                    var result = await client.Runtime.RunAsync(task, ct);
                    if (result.Success) await WriteResultAsync(id, ResultJson(result));
                    else await WriteErrorAsync(id, -32000, result.ErrorMessage ?? "The runtime failed.",
                        ErrorData(result.ErrorCode?.ToString() ?? "ProviderError"));
                    return;
                }

                var finalSent = false;
                await foreach (var item in client.Runtime.StreamAsync(task, ct))
                {
                    switch (item)
                    {
                        case AiStarted started:
                            await WriteEventAsync(id, "started", new JsonObject
                            {
                                ["runtime"] = started.Runtime,
                                ["model"] = started.Model,
                            });
                            break;
                        case AiTextDelta text:
                            await WriteEventAsync(id, "text", new JsonObject { ["text"] = text.Text });
                            break;
                        case AiThinking thinking:
                            await WriteEventAsync(id, "thinking", new JsonObject { ["text"] = thinking.Text });
                            break;
                        case AiToolStarted tool:
                            await WriteEventAsync(id, "tool-started", new JsonObject
                            {
                                ["id"] = tool.Id,
                                ["name"] = tool.Name,
                                ["arguments"] = tool.ArgumentsJson,
                            });
                            break;
                        case AiToolFinished tool:
                            await WriteEventAsync(id, "tool-finished", new JsonObject
                            {
                                ["id"] = tool.Id,
                                ["success"] = tool.Success,
                                ["summary"] = tool.Summary,
                            });
                            break;
                        case AiUsageEvent usage:
                            await WriteEventAsync(id, "usage", UsageJson(usage.Usage));
                            break;
                        case AiCompleted completed:
                            await WriteEventAsync(id, "completed", ResultJson(completed.Result));
                            await WriteResultAsync(id, ResultJson(completed.Result));
                            finalSent = true;
                            break;
                        case AiFailed failed:
                            await WriteEventAsync(id, "failed", new JsonObject
                            {
                                ["code"] = failed.Code.ToString(),
                                ["message"] = failed.Message,
                            });
                            await WriteErrorAsync(id, -32000, failed.Message, ErrorData(failed.Code.ToString()));
                            finalSent = true;
                            break;
                    }
                }

                if (!finalSent)
                    await WriteErrorAsync(id, -32000, "The runtime ended without a final result.",
                        ErrorData("UnsupportedOutput"));
            }
            finally
            {
                gate.Release();
            }
        }
        catch (OperationCanceledException)
        {
            await WriteErrorAsync(id, -32000, "The request was cancelled.", ErrorData("Cancelled"));
        }
        catch (SidecarException ex)
        {
            await WriteErrorAsync(id, ex.Code, ex.Message, ex.Payload);
        }
        catch (AiException ex)
        {
            await WriteErrorAsync(id, -32000, ex.Message, ErrorData(ex.Code.ToString()));
        }
        catch (Exception ex)
        {
            SidecarLog.Error(ex, $"Ask {key} failed");
            await WriteErrorAsync(id, -32603, "Internal error.");
        }
    }

    private HakiriClient? ResolveClient(HakiriSetupResult setup, string? toolId, string? model)
    {
        if (setup.Client is not null && (string.IsNullOrWhiteSpace(toolId)
            || string.Equals(toolId, setup.Selected?.Descriptor.Id, StringComparison.OrdinalIgnoreCase)))
            return setup.Client;

        if (string.IsNullOrWhiteSpace(toolId)) return setup.Client;

        var status = setup.Tools.FirstOrDefault(t => t.Descriptor.Id.Equals(toolId, StringComparison.OrdinalIgnoreCase));
        if (status is not { Ready: true, Descriptor.Create: not null }) return null;
        return new HakiriClient(status.Descriptor.Create(new AiRuntimeOptions
        {
            Model = string.IsNullOrWhiteSpace(model) ? _options.Model : model,
        }), status);
    }

    private static JsonObject ResultJson(AiResult result) => new()
    {
        ["text"] = result.Text,
        ["structured"] = result.Structured is { } structured ? JsonNode.Parse(structured.GetRawText()) : null,
        ["usage"] = UsageJson(result.Usage),
        ["sessionId"] = result.SessionId,
        ["durationMs"] = (long)result.Duration.TotalMilliseconds,
        ["models"] = new JsonArray(result.Models.Select(m => (JsonNode)JsonValue.Create(m)!).ToArray()),
    };

    private static JsonObject UsageJson(AiUsage usage) => new()
    {
        ["inputTokens"] = Number(usage.InputTokens),
        ["outputTokens"] = Number(usage.OutputTokens),
        ["cacheReadTokens"] = Number(usage.CacheReadTokens),
        ["cacheWriteTokens"] = Number(usage.CacheWriteTokens),
        ["requests"] = Number(usage.Requests),
        ["costUsd"] = Number(usage.CostUsd),
        ["totalTokens"] = Number(usage.TotalTokens),
    };

    private static JsonNode? Number(int? value) => value is { } number ? JsonValue.Create(number) : null;
    private static JsonNode? Number(double? value) => value is { } number ? JsonValue.Create(number) : null;

    private static JsonObject ErrorData(string code, IReadOnlyList<ToolStep>? nextSteps = null, string? detail = null)
    {
        var data = new JsonObject { ["code"] = code };
        if (!string.IsNullOrWhiteSpace(detail)) data["detail"] = detail;
        if (nextSteps is { Count: > 0 })
            data["nextSteps"] = new JsonArray(nextSteps.Select(s => (JsonNode)StepJson(s)).ToArray());
        return data;
    }

    private async Task WriteResultAsync(JsonElement? id, JsonNode result)
    {
        var message = Envelope(id);
        message["result"] = result;
        await WriteAsync(message);
    }

    private async Task WriteErrorAsync(JsonElement? id, int code, string message, JsonNode? data = null)
    {
        var error = new JsonObject { ["code"] = code, ["message"] = message };
        if (data is not null) error["data"] = data;
        var envelope = Envelope(id);
        envelope["error"] = error;
        await WriteAsync(envelope);
    }

    private async Task WriteEventAsync(JsonElement id, string eventName, JsonObject data)
    {
        await WriteAsync(new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["method"] = SidecarProtocol.EventMethod,
            ["params"] = new JsonObject
            {
                ["requestId"] = JsonNode.Parse(id.GetRawText()),
                ["event"] = eventName,
                ["data"] = data,
            },
        });
    }

    private static JsonObject Envelope(JsonElement? id) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id is null ? null : JsonNode.Parse(id.Value.GetRawText()),
    };

    private async Task WriteAsync(JsonNode message)
    {
        await _writeGate.WaitAsync();
        try
        {
            await _output.WriteLineAsync(message.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
            await _output.FlushAsync();
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private static string? Text(JsonElement? parameters, string name) =>
        parameters is { } p && p.ValueKind == JsonValueKind.Object
        && p.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool Boolean(JsonElement? parameters, string name, bool fallback) =>
        parameters is { } p && p.ValueKind == JsonValueKind.Object
        && p.TryGetProperty(name, out var value)
        && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : fallback;

    private static int Integer(JsonElement? parameters, string name, int fallback) =>
        parameters is { } p && p.ValueKind == JsonValueKind.Object
        && p.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : fallback;

    private static int? NullableInteger(JsonElement? parameters, string name) =>
        Integer(parameters, name, int.MinValue) is var value && value != int.MinValue ? value : null;

    private static double? NullableDouble(JsonElement? parameters, string name) =>
        parameters is { } p && p.ValueKind == JsonValueKind.Object
        && p.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)
            ? number
            : null;

    private static Dictionary<string, string>? Metadata(JsonElement? parameters)
    {
        if (parameters is not { } p || p.ValueKind != JsonValueKind.Object
            || !p.TryGetProperty("metadata", out var metadata) || metadata.ValueKind != JsonValueKind.Object)
            return null;

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in metadata.EnumerateObject())
            if (property.Value.ValueKind == JsonValueKind.String)
                result[property.Name] = property.Value.GetString() ?? string.Empty;
        return result;
    }

    private static bool Refresh(JsonElement? parameters) => Boolean(parameters, "refresh", false);
    private static bool? PreferLocal(JsonElement? parameters) =>
        parameters is { } p && p.ValueKind == JsonValueKind.Object && p.TryGetProperty("preferLocal", out var value)
        && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;
    private static string? Model(JsonElement? parameters) => Text(parameters, "model");

    private static string Platform() =>
        RuntimeInformation.OSDescription + " " + RuntimeInformation.OSArchitecture;
}
