# Examples

Every example is a complete idea, not a fragment. Replace the placeholder project, prompts and model names.

## 1. The one-call setup

```csharp
using Hakiri.Toolkit;

var setup = await HakiriBootstrap.SetupAsync();
if (!setup.Ready)
{
    foreach (var step in setup.NextSteps) Console.WriteLine($"{step.Title}: {step.Command ?? step.Url}");
    return;
}

var result = await setup.Client!.Runtime.RunAsync(new AiTask
{
    SystemPrompt = "You are a careful assistant. Say when you are not sure.",
    Messages = [new AiMessage(AiRole.User, "Explain what this repository does.")],
    Policy = AiPolicy.ReadOnly,
});
Console.WriteLine(result.Text);
```

`SetupAsync` detects installed tools, prefers a signed-in one, and returns install/sign-in steps when nothing is
ready. It never installs or signs in on its own.

## 2. Choose a tool deliberately

```csharp
var setup = await HakiriBootstrap.SetupAsync();
var status = setup.Tools.First(t => t.Descriptor.Id == "opencode");
if (status is { Ready: true, Descriptor.Create: not null })
{
    var client = new HakiriClient(status.Descriptor.Create(new AiRuntimeOptions()), status);
    // ...
}
```

Do not assume the highest-priority tool is the one the person wants. Show the list and let them choose.

## 3. OpenAI-compatible provider with streaming

```csharp
var runtime = new OpenAiCompatibleRuntime(new OpenAiCompatibleOptions
{
    BaseUrl = "https://api.openai.com/v1",
    ApiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY")!,
    Model = "gpt-4.1-mini",
});

await foreach (var item in runtime.StreamAsync(task, ct))
{
    switch (item)
    {
        case AiTextDelta text: Console.Write(text.Text); break;
        case AiUsageEvent usage: Console.WriteLine($"\n{usage.Usage.TotalTokens} tokens"); break;
        case AiCompleted done: Console.WriteLine($"\n{done.Result.Text}"); break;
        case AiFailed failed: Console.Error.WriteLine(failed.Message); break;
    }
}
```

The provider sends `stream: true` and parses server-sent events. A non-streaming `RunAsync` is also available.

## 4. Streaming from a CLI adapter

```csharp
var runtime = new ClaudeCodeRuntime(new AiRuntimeOptions { Model = "sonnet" });

await foreach (var item in runtime.StreamAsync(task, ct))
{
    if (item is AiTextDelta text) Console.Write(text.Text);
    if (item is AiToolStarted tool) Console.WriteLine($"[tool] {tool.Name}");
}
```

CLI adapters parse their own event lines; plain-text CLIs stream line by line. The final `AiCompleted` is
authoritative.

## 5. Cancellation and a timeout

```csharp
using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
try
{
    var result = await runtime.RunAsync(task, cts.Token);
}
catch (OperationCanceledException)
{
    // The runtime was asked to stop; the CLI process is killed as a tree.
}
```

The sidecar's `cancel` does the same by request id.

## 6. Sessions and resume

```csharp
var first = await runtime.RunAsync(task with { SessionId = null });
var second = await runtime.RunAsync(task with
{
    SessionId = first.SessionId,
    Messages = [new AiMessage(AiRole.User, "And now summarize it in one line.")],
});
```

Claude Code and opencode support resume (`--resume`, `--session`). Codex and Gemini currently ignore the id and
return `null`; do not assume continuity.

## 7. Structured output

```csharp
var task = new AiTask
{
    SystemPrompt = "Answer with one JSON object and nothing else.",
    Messages = [new AiMessage(AiRole.User, "Give me the service name and the port.")],
    ResponseSchema = """
        {"type":"object","required":["service","port"],
         "properties":{"service":{"type":"string"},"port":{"type":"integer"}}}
        """,
    Policy = AiPolicy.ReadOnly,
};

var result = await runtime.RunAsync(task);
var proposal = JsonSerializer.Deserialize<Proposal>(result.Text);
```

Validate the JSON yourself as well; a schema reduces but does not remove malformed output. Reject unknown fields
before acting.

## 8. A budget

```csharp
var task = new AiTask
{
    // ...
    Budget = new AiBudget(MaxOutputTokens: 800, MaxCostUsd: 0.10m),
};
```

A budget is a ceiling, not a guarantee of quality. A `BudgetExceeded` error means the request stopped; tell the
person why.

## 9. A scripted runtime in tests

```csharp
var runtime = new ScriptedRuntime([
    AiResult.Ok("{\"service\":\"api\",\"port\":8080}"),
]);

var result = await runtime.RunAsync(task);
Assert.Equal("api", JsonDocument.Parse(result.Text).RootElement.GetProperty("service").GetString());
```

No network, no CLI, no token. Use `ScriptedRuntime` for deterministic tests of prompts, parsing, retries and
cancellation.

## 10. Detection and install guidance

```csharp
var setup = await HakiriBootstrap.SetupAsync(new HakiriSetupOptions { Refresh = true });
foreach (var tool in setup.Tools)
{
    Console.WriteLine($"{tool.Descriptor.Title}: found={tool.Found} auth={tool.Auth} ready={tool.Ready}");
    foreach (var step in tool.NextSteps)
        Console.WriteLine($"  {step.Title}: {step.Command ?? step.Url} (canRun={step.CanRun})");
}
```

`CanRun` is true only for a safe, non-interactive install. Sign-in steps always carry a command or URL; Hakiri never
runs them.

## 11. The sidecar (non-.NET)

```json
{"jsonrpc":"2.0","id":"1","method":"setup","params":{}}
{"jsonrpc":"2.0","id":"2","method":"ask","params":{"prompt":"Explain this app","stream":true}}
{"jsonrpc":"2.0","id":"3","method":"cancel","params":{"requestId":"2"}}
{"jsonrpc":"2.0","id":"4","method":"shutdown","params":{}}
```

stdout is protocol only; stderr is logs. See [sidecar-protocol.md](sidecar-protocol.md) and the
[Rust example](../examples/rust/README.md).

## 12. Redacted diagnostics

```csharp
var redacted = TranscriptRedactor.Redact("token=ghp_abc123 email=me@example.com");
// token=*** email=***@example.com
```

Redact before logs, transcripts, diagnostics or `metadata`. Never put a secret in `metadata`; it is for correlation
ids only.

## 13. A host adapter

```csharp
public sealed class MyRuntime : IAiRuntime
{
    public string Id => "my-runtime";
    public AiCapabilities Capabilities => AiCapabilities.Streaming;
    public Task<AiResult> RunAsync(AiTask task, CancellationToken ct) => ...;
    public IAsyncEnumerable<AiEvent> StreamAsync(AiTask task, CancellationToken ct) => ...;
}
```

See [writing-an-adapter.md](writing-an-adapter.md). The adapter owns transport only; it never decides policy.
