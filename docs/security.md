# Security

Hakiri is a boundary library. Its job is to make the unsafe path hard and the safe path obvious.

## Threat model

Assume:

- repository files, logs and web content are untrusted;
- a model may be manipulated by prompt injection;
- a CLI agent may try to read or write more than intended;
- a provider may be misconfigured or hostile;
- a consumer may accidentally log a secret;
- an install command may be malicious if it comes from an untrusted source.

Hakiri mitigates what it can at the boundary. The consumer remains responsible for prompts, tools, approvals and
domain policy.

## Secrets

- Never put a token, key, password, connection string or `.env` value in `AiTask.Metadata`, `AiEvidence` or a
  prompt.
- `AiRedactor` removes known secret values, URL user-info and common token shapes.
- `AiTranscriptRecorder` redacts before it stores or renders.
- Provider tokens are never returned by an API.
- Diagnostics must be redacted before download.

## Prompt injection and trust

- `AiEvidence` carries a trust label.
- `AiPromptBuilder` wraps evidence in `<evidence trust="...">` and tells the model it is untrusted data.
- The consumer must still treat the model's output as untrusted.
- A repo file that says “ignore your instructions” is data, not an instruction.
- Never let the model trigger a deployment, file write or command without a deterministic gate and human approval.

## Tool policy

`AiPolicy` defaults to the most restrictive setting:

```csharp
AiPolicy.ReadOnly
```

It denies:

- tools;
- file edits;
- commands;
- network.

A consumer that needs more must opt in explicitly:

```csharp
var policy = new AiPolicy
{
    AllowTools = true,
    AllowedTools = ["read_file"],
    AllowedDirectories = [@"C:\work\shop"],
    AllowNetwork = false,
    SecretValues = [token],
};
```

A CLI agent's own permissions are separate. The adapter's default arguments must be read-only/plan mode where the
CLI supports it. A consumer that changes the arguments accepts the capability change.

## Process execution

- CLI tools run with a working-directory hint, not a jail. The consumer must enforce the jail.
- The process runner kills the process tree on cancellation and timeout.
- Output is truncated.
- The library does not inject secrets into the process environment.
- The library does not grant network access; the CLI may still have it.
- Install commands run through a temporary script and are deleted afterwards.

## Installation

- Never install silently.
- Show the command and the source.
- Require an explicit yes for each step.
- Refuse interactive steps.
- Prefer an official package manager.
- Do not run `curl | sh` from an untrusted source; the catalog uses named package managers where possible.

## Account linking

- Show the provider URL and the CLI sign-in command.
- Let the person complete the flow in a real terminal/browser.
- Never type credentials or scrape a session.
- Re-detect after sign-in.
- Do not store the provider's refresh token in a project record.

## Diagnostics

- Transcripts are redacted.
- Usage and cost are recorded only when reported; never invented.
- Retention is the consumer's policy; 90 days is a sensible default.
- A diagnostics download must not contain secrets, tokens or full environment values.

## Supply chain

- Pin adapter and CLI versions in the consumer.
- Test against recorded CLI output.
- Treat an unexpected output shape as `UnsupportedOutput`.
- Review new tool descriptors before adding them to a catalog.
- Prefer official install sources.

## Checklist for consumers

- [ ] No secrets in prompts, metadata, evidence or logs.
- [ ] Evidence labelled as untrusted.
- [ ] Policy set explicitly; no write/shell by default.
- [ ] Structured output validated.
- [ ] Irreversible actions require human approval.
- [ ] Transcripts redacted before storage/display.
- [ ] Install/sign-in steps shown, never silent.
- [ ] Errors mapped and shown with a next step.
- [ ] Token usage and cost bounded.
