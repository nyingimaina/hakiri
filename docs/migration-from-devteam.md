# Migrating from DevTeam

DevTeam already has a clean port (`DevTeam.Agents.IAgentRuntime`) and adapters for Claude Code, opencode and a
scripted runtime. Hakiri extracts the reusable parts and removes the engine concepts.

## What moves

| DevTeam | Hakiri |
|---|---|
| `IAgentRuntime` | `IAiRuntime` |
| `AgentRequest` | `AiTask` (minus `Role`, `Stage`, `Round`, `ArtifactPath`) |
| `AgentResult` | `AiResult` |
| `AgentConfig` | `AiRuntimeOptions` + consumer settings |
| `ClaudeCodeRuntime` | `Hakiri.Runtime.ClaudeCode` |
| `OpenCodeRuntime` | `Hakiri.Runtime.OpenCode` |
| `ScriptedRuntime` | `Hakiri.Scripted` |
| `ProcessRunner` | `Hakiri.Runtime.Process` |
| token/cost parsing | adapter internals |
| stall detection | `AiTask.Timeout` + adapter watchdog (roadmap) |
| retries/backoff | consumer or adapter policy |

## What stays in DevTeam

- roles, stages, rounds
- artifacts and validation
- findings, decisions and cards
- rule engine
- prompts
- pipeline orchestration
- `.devteam` data

Hakiri must not learn any of these.

## Migration phases

### Phase 1 — Compatibility shim

Implement `DevTeam.Agents.IAgentRuntime` with a Hakiri adapter:

```csharp
public sealed class HakiriAgentRuntime(IAiRuntime inner) : IAgentRuntime
{
    public string Name => inner.Id;

    public async Task<AgentResult> RunAsync(AgentRequest request, CancellationToken ct)
    {
        var result = await inner.RunAsync(new AiTask
        {
            SystemPrompt = request.Prompt,
            WorkingDirectory = request.WorkingDirectory,
            Timeout = request.Timeout,
            Metadata = new Dictionary<string, string>
            {
                ["stage"] = request.Stage,
                ["role"] = request.Role,
            },
        }, ct);

        return new AgentResult
        {
            Success = result.Success,
            Output = result.Text ?? "",
            Error = result.ErrorMessage,
            CostUsd = result.Usage.CostUsd ?? 0,
            Duration = result.Duration,
            SessionId = result.SessionId,
            InputTokens = result.Usage.InputTokens,
            OutputTokens = result.Usage.OutputTokens,
        };
    }
}
```

### Phase 2 — Parity tests

- Replay DevTeam scenarios through the shim.
- Compare outputs, cost, session IDs and failure codes.
- Keep the old adapter behind a setting until parity is proven.

### Phase 3 — Delete duplicates

- Remove the inbuilt OpenCode/Claude Code implementations.
- Keep only the shim and the engine.
- Update DevTeam's packaging to reference the Hakiri packages.

## Rules

- Do not fork the adapters.
- Do not move engine concepts into Hakiri.
- Do not change DevTeam behaviour in the same change that extracts the adapter.
- Keep the scripted scenarios working.

## Open work

- Stall detection parity: DevTeam's watchdog is more detailed than the current Hakiri adapters.
- Process-tree kill parity.
- DevTeam's `PromptDelivery` (stdin vs file pointer) needs a generic equivalent.
- DevTeam's `CapacityRetryRuntime` and provider-failure classification should move to shared consumers or
  adapters.
- The `AgentConfig.LeanStart` and `AllowedDirs` concepts need a Hakiri mapping.
