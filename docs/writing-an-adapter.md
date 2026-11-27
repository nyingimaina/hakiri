# Writing an adapter

There are two ways to add a tool.

## 1. A CLI adapter (recommended for agents)

Derive from `ProcessAiRuntime`:

```csharp
using Hakiri.Ai;
using Hakiri.Ai.Process;

public sealed class MyToolRuntime : ProcessAiRuntime
{
    public MyToolRuntime(ProcessRuntimeOptions options) : base(options) { }

    public override string Id => "my-tool";

    public override AiRuntimeCapabilities Capabilities { get; } = new()
    {
        CanUseTools = true,
        CanEditFiles = false,
        CanRunCommands = false,
        ReportsUsage = true,
        CanStream = false,
    };

    protected override IReadOnlyList<string> BuildArgs(AiTask task, string prompt, string workingDirectory) =>
        Options.Args
            .Select(a => a.Replace("{prompt}", prompt).Replace("{dir}", workingDirectory))
            .ToList();

    protected override AiResult Parse(AiTask task, ProcessRunResult result, TimeSpan duration)
    {
        if (result.ExitCode != 0) return Failed(result) with { Duration = duration };
        return new AiResult { Success = true, Text = result.StdOut.Trim(), Duration = duration };
    }
}
```

Then add a descriptor:

```csharp
public static AiRuntimeDescriptor Descriptor() => new(
    "my-tool",
    "My tool",
    "A short description.",
    new AiRuntimeCapabilities { CanUseTools = true, ReportsUsage = true },
    options => new MyToolRuntime(new ProcessRuntimeOptions
    {
        Command = options.Get("command", "my-tool"),
        Args = ["run", "{prompt}"],
    }),
    (options, ct) => Task.FromResult(new AiRuntimeProbe(true, "Ready.")));
```

Register it:

```csharp
registry.Register(MyToolRuntime.Descriptor());
```

## 2. A direct provider

Implement `IAiRuntime` yourself. Use this for an HTTP API, a local model or a test double.

Requirements:

- `RunAsync` must honour cancellation, timeout and budget.
- `StreamAsync` must emit `AiStarted` and either `AiCompleted` or `AiFailed`.
- Errors must map to `AiErrorCode`.
- Usage must be null when unknown, never zero.
- Structured output is returned as `JsonElement`; the consumer validates it.
- No secrets in logs.

## Capabilities

Be honest. If the tool cannot stream, set `CanStream = false`. If it cannot report cost, set `ReportsCost = false`.
A consumer uses these to decide what to offer.

## Prompt composition

`ProcessAiRuntime.ComposePrompt` uses:

- the system prompt;
- the trust-wrapped evidence;
- the user messages.

Override it if your tool needs a different shape.

## Output parsing

- Parse per line where the CLI streams JSON.
- Tolerate log lines before/after the JSON.
- Tolerate missing optional fields.
- If the shape is unrecognisable, return `UnsupportedOutput`.
- Never throw out of `Parse`; the base class catches and maps.

## Conformance tests

Every adapter must pass:

- starts and returns a result;
- streams `Started` and `Completed`/`Failed`;
- honours cancellation;
- honours timeout;
- maps an auth failure to `Unauthorized`;
- maps a rate limit to `RateLimited`;
- maps an unexpected output to `UnsupportedOutput`;
- reports usage or leaves it null;
- redacts a known secret in diagnostics;
- does not leak a token in logs or transcripts.

Use recorded CLI output as fixtures. Do not depend on a live model in unit tests.

## Packaging

- One package per adapter, e.g. `Hakiri.Runtime.MyTool`.
- Depend on `Hakiri.Abstractions` and, for CLI tools, `Hakiri.Runtime.Process`.
- Version with the rest of the Hakiri packages until 1.0.
- Add a README and a descriptor.
- Do not add product prompts or domain types.

## Checklist

- [ ] `Id` is stable and lower-case.
- [ ] Capabilities are accurate.
- [ ] Cancellation, timeout and budget are honoured.
- [ ] Errors use `AiErrorCode`.
- [ ] Output parsing is defensive.
- [ ] Usage is null when unknown.
- [ ] No secrets in logs.
- [ ] Fixture tests.
- [ ] Package and README.
