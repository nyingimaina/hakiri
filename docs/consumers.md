# Consumers: ShipRight, Tinkerdeck and DevTeam

Hakiri is one implementation used by several applications. Each consumer keeps its own prompts, schemas and
policy.

## ShipRight

**Use:** deployment advisor and guided setup.

- Evidence pack: repository tree, manifests, compose, Dockerfiles, env **names**, server facts.
- Response: strict JSON `DeploymentProposal` with options, questions and file diffs.
- The AI proposes; ShipRight judges and proves; a person approves.
- The AI never gets SSH keys, provider tokens, env values or production write access.
- Use `Hakiri.Scripted` for wizard tests.

Example:

```csharp
var setup = await HakiriBootstrap.SetupAsync(new HakiriSetupOptions
{
    WorkingDirectory = projectFolder,
    PreferLocal = false,
});

var result = await setup.Client!.RunAsync(new AiTask
{
    SystemPrompt = DeploymentAdvisorPrompt.System,
    Evidence = evidencePack,
    Messages = [new AiMessage(AiRole.User, "Propose a build-on-server deployment.")],
    ResponseFormat = AiResponseFormat.Json(DeploymentProposalSchema.Json),
    Policy = AiPolicy.ReadOnly,
});
```

ShipRight owns `DeploymentAdvisorPrompt`, `DeploymentProposalSchema` and every gate.

## Tinkerdeck

**Use:** explain what a local app is doing, summarise logs, suggest a command.

- Evidence: app name, terminal names, recent log lines, git state.
- Response: plain text or a small JSON suggestion.
- Tools: only if the host opts in.
- No automatic command execution; the host shows the command.

Tinkerdeck owns its prompts and tool policy.

## DevTeam

**Use:** the engine's agent calls.

- DevTeam owns the pipeline, roles, stages, artifacts and decisions.
- Hakiri replaces the inbuilt `DevTeam.Agents*` adapters over time.
- Start with a compatibility shim: `DevTeam.Agents.IAgentRuntime` implemented by a Hakiri adapter.
- Keep `ScriptedRuntime` for scenario tests.
- Delete the duplicate OpenCode/Claude Code implementations once parity is proven.

See [Migrating from DevTeam](migration-from-devteam.md).

## General consumer checklist

- [ ] Install `Hakiri.Toolkit` and call `SetupAsync`.
- [ ] Show the summary and next steps.
- [ ] Never install or sign in without consent.
- [ ] Set `AiPolicy` explicitly.
- [ ] Keep prompts and schemas in your app.
- [ ] Validate structured output.
- [ ] Redact before storing transcripts.
- [ ] Handle `AiErrorCode` with a next step.
- [ ] Bound tokens, cost and time.
- [ ] Add a scripted test.
