# Architecture and contract

## Layers

```text
Hakiri.Abstractions
  contract, capabilities, policy, registry, redaction

Hakiri.Runtime.Process
  cancellation-safe process runner, prompt composition, limits

Hakiri.Runtime.OpenCode / ClaudeCode / Codex / Gemini
  CLI adapters with their own parsers

Hakiri.Provider.OpenAiCompatible
  HTTP chat-completions provider

Hakiri.Toolkit
  catalog, detection, setup, install/auth guidance

Hakiri.Sidecar
  JSON-RPC 2.0 over stdin/stdout for non-.NET hosts

Hakiri.Diagnostics
  redacted transcripts, usage summaries, rendering

Hakiri.Scripted
  deterministic test runtime
```

Dependencies point inward only. Adapters depend on `Abstractions` and `Runtime.Process`; the toolkit depends on
adapters; diagnostics depends on `Abstractions`.

## The contract

### `IAiRuntime`

```csharp
Task<AiResult> RunAsync(AiTask task, CancellationToken ct = default);
IAsyncEnumerable<AiEvent> StreamAsync(AiTask task, CancellationToken ct = default);
```

### `AiTask`

| Field | Meaning |
|---|---|
| `SystemPrompt` | The system instruction from the consumer |
| `Messages` | User/assistant/tool messages |
| `Evidence` | Labelled, trust-tagged context |
| `ResponseFormat` | Text or JSON schema |
| `Tools` | Tool definitions the consumer allows |
| `WorkingDirectory` | Folder hint |
| `Model` | Model override |
| `Budget` | Token, cost and wall-clock limits |
| `Timeout` | Per-call timeout |
| `Policy` | What the model may do |
| `Metadata` | Consumer correlation data; never secrets |

### `AiResult`

| Field | Meaning |
|---|---|
| `Success` | The call completed and the output is usable |
| `Text` | Plain text output |
| `Structured` | Parsed JSON, validated by the consumer |
| `ToolCalls` | Tool calls the consumer may execute |
| `Usage` | Tokens, requests and cost when reported |
| `SessionId` | Resume handle when supported |
| `ErrorCode` | Stable failure category |
| `ErrorMessage` | Plain message |
| `Duration` | Wall-clock time |
| `Models` | Models the runtime reported |

## Capabilities

Consumers must check capabilities before offering a feature:

- `CanStream`
- `CanResumeSession`
- `CanUseTools`
- `CanEditFiles`
- `CanRunCommands`
- `SupportsJsonSchema`
- `SupportsImages`
- `IsLocalOnly`
- `ReportsUsage`
- `ReportsCost`
- `ListsModels`

A text-only provider must never be offered an “edit files” feature.

## Events

```text
AiStarted
AiTextDelta
AiThinking
AiToolStarted
AiToolFinished
AiUsageEvent
AiCompleted
AiFailed
```

Consumers render these; the library does not assume a UI.

## Error model

Stable codes:

`InvalidRequest`, `Unauthorized`, `Forbidden`, `NotFound`, `RateLimited`, `Timeout`, `Cancelled`, `Unavailable`,
`Stalled`, `BudgetExceeded`, `UnsupportedOutput`, `ToolDenied`, `PolicyDenied`, `ProviderError`.

Rules:

- Authentication and policy failures are not retried.
- Rate limits surface as `RateLimited`.
- A CLI whose output shape changed surfaces as `UnsupportedOutput`, not a crash.
- Cancellation stops the process tree and returns `Cancelled`.

## Registry and descriptors

```csharp
var registry = new AiRuntimeRegistry();
registry.Register(ClaudeCodeRuntime.Descriptor());
registry.Register(OpenCodeRuntime.Descriptor());
registry.Register(OpenAiCompatibleRuntime.Descriptor());
registry.Register(ScriptedRuntime.ThatAnswers("hello"));

var runtime = registry.Create("claude-code", new AiRuntimeOptions { Model = "sonnet" });
```

A descriptor carries its id, title, summary, capabilities, factory, optional probe and optional model list.
The host decides which adapters it ships.

## Process vs HTTP

| | CLI adapter | HTTP provider |
|---|---|---|
| Tools | Provided by the CLI | Consumer must loop |
| File edits | Must be restricted by args/policy | Not possible |
| Streaming | Adapter-dependent | Currently final-only |
| Usage | Parsed from CLI output | Parsed from usage |
| Auth | The CLI's own store | API key/token |

## Budgets and limits

- `AiTask.Timeout` is enforced by the runtime.
- `AiBudget` carries token, cost and wall-clock intent.
- The HTTP provider sends `max_tokens` when set.
- A runtime that cannot enforce a budget must say so in its capabilities or fail closed.
- The process runner truncates oversized output.

## Consumer responsibilities

The consumer **must**:

- own prompts and response schemas;
- validate structured output;
- decide whether tools, edits and commands are allowed;
- keep secrets out of prompts and metadata;
- show consequences and get approval for irreversible actions;
- store transcripts only after redaction;
- handle `ErrorCode` explicitly.

The library **must not**:

- know about deployment, code review or terminal features;
- choose a tool based on product policy;
- approve its own actions;
- hide a cost or a failure.

## Non-goals

- A universal prompt format.
- A rule engine.
- A deployment engine.
- An agent orchestration framework.
- A credential vault.
- A UI.
