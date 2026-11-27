# Integrating Hakiri

Hakiri is a library, not an application. A host decides what to ask, what the model may do, and what happens with
the answer.

## 1. Choose a runtime

The zero-config path:

```csharp
using Hakiri.Toolkit;

var setup = await HakiriBootstrap.SetupAsync();
```

If `setup.Ready` is true, `setup.Client` is ready. Otherwise show `setup.Summary` and `setup.NextSteps`.

The explicit path:

```csharp
using Hakiri.Ai;
using Hakiri.Ai.ClaudeCode;

var runtime = ClaudeCodeRuntime.Descriptor().Create(new AiRuntimeOptions
{
    Model = "sonnet",
    WorkingDirectory = workspace,
});
```

## 2. Own the prompt and the schema

Hakiri does not know your domain. The host provides:

- the system prompt;
- the user messages;
- the evidence;
- the response schema;
- the tool definitions, if any.

Keep these in the host application. Do not add them to the library.

## 3. Set the policy

The default is read-only:

```csharp
var task = new AiTask
{
    SystemPrompt = systemPrompt,
    Messages = [new AiMessage(AiRole.User, userText)],
    Evidence = evidence,
    ResponseFormat = AiResponseFormat.Json(schema),
    Policy = AiPolicy.ReadOnly,
};
```

If the host needs more, it opts in explicitly and enforces its own sandbox:

```csharp
var policy = new AiPolicy
{
    AllowTools = true,
    AllowedTools = ["read_file"],
    AllowedDirectories = [workspace],
    AllowNetwork = false,
    SecretValues = [token],
};
```

## 4. Validate the answer

- Parse `AiResult.Structured` against your own schema.
- Reject unknown option ids, rule ids, file paths or commands.
- Never act on free text without a deterministic check.
- Treat a missing field as a failure, not as a default.

## 5. Ask before doing anything irreversible

The library never approves an action. The host must:

- show what will change;
- show the cost, downtime or risk;
- get a human approval;
- keep a rollback path.

## 6. Record a redacted transcript

```csharp
var recorder = new AiTranscriptRecorder(new AiRedactor(policy.SecretValues));
var transcript = recorder.Record(task, runtime.Id, result);
```

Store it only after redaction. Bound the retention. Never store provider tokens.

## 7. Handle errors explicitly

Map `AiErrorCode` to a next step:

| Code | Host action |
|---|---|
| `Unauthorized` | Ask the person to sign in or fix the key |
| `Forbidden` | Explain the permission and stop |
| `RateLimited` | Wait and retry, or choose another tool |
| `Timeout` | Offer retry or a larger timeout |
| `Unavailable` | Check the install/network and retry |
| `UnsupportedOutput` | Show a safe failure and a diagnostics link |
| `PolicyDenied` | Explain what the model tried and why it was refused |

## 8. Test without a model

Use `Hakiri.Scripted`:

```csharp
var runtime = new ScriptedRuntime([AiResult.Ok("hello")]);
```

Add a scripted case for every prompt, schema and policy path. Keep live-model tests out of CI.

## 9. Bound the cost and time

- Set `AiTask.Timeout`.
- Set `AiBudget.MaxOutputTokens` and `MaxCostUsd` where the runtime supports it.
- Cap the number of calls in a workflow.
- Show cost when the runtime reports it.

## Checklist

- [ ] Runtime selected deliberately.
- [ ] Prompt and schema live in the host.
- [ ] Policy set explicitly.
- [ ] Structured output validated.
- [ ] Human approval for irreversible actions.
- [ ] Transcripts redacted and retained briefly.
- [ ] Errors have a next step.
- [ ] Scripted tests cover the flow.
- [ ] Cost and time bounded.
