# Hakiri

Hakiri is a standalone, product-agnostic AI interop layer.

It exists so one implementation can serve ShipRight, Tinkerdeck, DevTeam and any other
application that needs to talk to an AI runtime. It is not a ShipRight component and it
must never take a dependency on ShipRight, DevTeam or Tinkerdeck types, prompts or rules.

## What it owns

- the runtime/provider contract
- process and HTTP transports
- streaming events, cancellation, timeouts and stall detection
- sessions and resume where a runtime supports them
- token, cost and usage reporting
- redaction of secrets before logs, transcripts or diagnostics
- capability discovery and runtime probing
- a scripted runtime for deterministic tests

## What it does not own

- product prompts
- product response schemas
- deployment, code-review or terminal domain logic
- rule decisions
- approval flows
- file edits or command execution policy beyond the policy object the consumer supplies

Those belong to the consuming application.

## Packages

| Package | Purpose |
|---|---|
| `Hakiri.Abstractions` | Contract: tasks, results, events, capabilities, policies, registry, redaction |
| `Hakiri.Scripted` | Deterministic replay runtime for tests and demos |
| `Hakiri.Provider.OpenAiCompatible` | HTTP chat-completions provider |
| `Hakiri.Runtime.OpenCode` | Headless opencode adapter |
| `Hakiri.Runtime.ClaudeCode` | Headless Claude Code adapter |
| `Hakiri.Diagnostics` | Redacted transcripts, usage summaries and diagnostics |

## Quick start

```csharp
var registry = new AiRuntimeRegistry();
registry.Register(ScriptedRuntime.Descriptor(results));

var runtime = registry.Create("scripted");
var result = await runtime.RunAsync(new AiTask
{
    SystemPrompt = "You are a careful assistant.",
    Messages = [new AiMessage(AiRole.User, "Say hello.")],
});
```

## Security rules

- Never log a prompt before redaction.
- Never put tokens, SSH keys or environment values in `AiTask.Metadata`.
- Treat repository and external content as untrusted evidence.
- The consumer decides whether tools, file edits and commands are allowed.
- The library has no default policy that grants write or shell access.

## Versioning

Semantic versioning. Adapter packages are versioned together with the abstractions until
the contract reaches 1.0. Consumers should depend on the packages, not copy the source.
