# Pitfalls

The failures that cost the most time, and how to avoid them.

## Detection and setup

### A tool is installed but not detected

`SetupAsync` looks on `PATH` and in the usual install folders. A tool installed in a custom location, a shell alias
or a version manager shim may not be found.

Fix: put the executable on `PATH`, or set the tool's path in `hakiri.json`. Run with `Refresh = true` after a change.

### A tool is found but not ready

`Found: true` with `Auth: Unknown` or `Ready: false` usually means "not signed in". The next steps carry the
sign-in command or URL.

Fix: show the steps; do not run them silently. A sign-in is always a person's action.

### The wrong tool is selected

The bootstrap picks by priority (local, then signed-in CLI, then API). A tool with a higher priority may be the one
the person does not want.

Fix: list the tools and let the person choose; `SetupWithInstallAsync` only runs confirmed `CanRun` steps.

### A silent install

`CanRun` is true only for a safe, non-interactive install. Never run a step with `CanRun: false`, and never run a
sign-in.

### Version drift

A CLI adapter may require a minimum version. An old tool can fail in a confusing way.

Fix: the status includes the version; show it and the minimum when a runtime refuses.

## CLI adapters

### The adapter edited files or ran commands

The default policy is read-only/plan. A CLI's own defaults may still allow edits; the adapter passes the policy.
Treat a runtime as untrusted and sandbox the working directory.

Fix: pass `AiPolicy.ReadOnly`; opt into edits or commands deliberately. Do not grant a working directory you would
not let a person write to.

### Nothing streams

A CLI may buffer when its output is not a terminal. The adapters request their machine-readable/streaming mode, and
plain-text CLIs stream line by line.

Fix: check the adapter's event format; a final `AiCompleted` still arrives even if no deltas appeared.

### Partial lines or interleaved stderr

CLIs can write progress to stderr and the answer to stdout. The adapter sends stderr to logs, not to the answer.

Fix: do not parse stderr as the result. The final result is `AiCompleted`/`AiResult.Text`.

### The process is left behind

A timeout or cancellation must kill the process tree, not only the parent.

Fix: the runner kills the tree; on a host-managed process, do the same. Reap the child.

### A CLI waits for input

A CLI that prompts (a login, a confirmation) hangs a non-interactive run.

Fix: use a non-interactive/read-only mode; never pipe an answer. A sign-in is a separate, visible step.

## Streaming

### SSE frames split across reads

A network read can end in the middle of an event. Parse on blank-line boundaries, buffer the remainder.

Fix: use the provider's parser; do not assume one read is one event.

### `[DONE]` is not JSON

The OpenAI-compatible stream ends with a sentinel, not a JSON object.

Fix: recognise it and stop; do not try to deserialize it.

### Events arrive after the final result

A late delta after `AiCompleted` is a bug or a buffered write. The final result is authoritative; ignore late text
for display or dedupe it.

## Sessions

### A persistent process is not a persistent session

A long-lived sidecar does not preserve model state. The host must store and resend `sessionId`.

### A session id is ignored

Codex and Gemini accept the field but currently ignore it; the result's `sessionId` is `null`. Do not assume
continuity.

### A stale session id

A resumed id can expire or belong to a deleted conversation. Treat "session not found" as a normal failure and
start a new one.

## Sidecar

### Logs on stdout

stdout is protocol only. A banner, a warning or a `Console.WriteLine` in the server breaks every client.

Fix: logs go to stderr. The docs test and the stdout-purity test guard this.

### Two readers, or a non-reading client

The host must read stdout continuously, on a dedicated task. If it stops, the sidecar blocks on writes
(backpressure).

### Correlation by arrival order

Events and responses can interleave. Correlate by `id`/`requestId`; never by arrival order.

### Duplicate request ids

`ask` requires an id and rejects a duplicate while the first is running. Use a counter or UUID.

### Shutdown with work in flight

`shutdown`/EOF cancels in-flight asks, waits briefly, then exits. A host must expect a `Cancelled` error or a
partial result.

### Version mismatch

Compare `protocolVersion` on `hello`. A major mismatch is a hard stop; a minor mismatch is a warning.

### Secrets in metadata

`metadata` is string-to-string correlation data, not a secret store. It may be logged. Never put a token there.

## Security

### Prompt injection

A repository's README, a file or a tool result can contain instructions. The model may follow them.

Fix: the model has no target access by default; a human approves any action. Treat model output as a proposal.

### Secrets in prompts

A prompt is sent to a CLI or a provider and may be logged by that tool.

Fix: redact before sending; never include keys, tokens or `.env` values.

### Trusting a transcript

A transcript is data, not an instruction. Do not execute a command because a transcript shows one.

### Logging the environment

A host may log its whole environment. That can include tokens.

Fix: redact known secret names and values; never log the environment wholesale.

## Cost and rate limits

### A retry doubles the bill

A timeout after the provider accepted the request can cost twice.

Fix: bound retries; prefer a request id/dedupe where the provider supports it.

### A budget is not enforced by the model

`MaxOutputTokens`/`MaxCostUsd` are honoured by the adapter; a provider may still charge for tokens it generated.

Fix: treat a budget as a guard, not a guarantee; show usage after the call.

### A model name changes

Provider model names change and are region/account dependent.

Fix: keep the model in configuration, surface a clear error, and let the person choose.

## Testing

### Real calls in unit tests

They need a token, are slow, cost money and are non-deterministic.

Fix: `ScriptedRuntime`; fake the HTTP handler or the process runner; assert the request shape.

### A test that waits on a real timer

Retries and timeouts make a suite slow.

Fix: inject a clock/delay; the adapters and the sidecar accept one.

### A test that depends on a tool being installed

It fails on CI.

Fix: test detection with a fake probe; keep one optional smoke test that skips when the tool is absent.

## Cross-platform

### Windows paths in a Linux-side command

A path like `C:\work` inside a WSL/SSH command is not the same file.

Fix: resolve the path for the target; the adapters do this, but a host can get it wrong.

### Line endings

A CLI that writes CRLF and a parser that splits on `\n` leaves `\r` in values (tokens, branch names, session ids).

Fix: trim `\r`; the parsers do, but a custom adapter must.

### Shell quoting

A prompt with quotes, `$`, backticks or newlines must be passed as an argument or stdin, never interpolated into a
shell string.

Fix: use argument lists; the sidecar sends prompts over JSON, not a shell.

## Troubleshooting

| Symptom | Likely cause | First check |
|---|---|---|
| `NoTool` | Nothing ready | `setup.Tools`, `NextSteps` |
| `InvalidToken` | Bad/expired API key | The provider's key; `check` |
| `Timeout` | Slow model or network | Increase the timeout; check the network |
| `Cancelled` | Host or sidecar cancelled | Who called cancel? |
| `BudgetExceeded` | Output/cost ceiling | Raise the budget or shorten the prompt |
| Empty text | CLI printed to stderr, or a tool-only turn | The transcript; the final result |
| Garbled stream | Wrong event format | The adapter's parser; plain-text mode |
| Sidecar exits immediately | Bad args, missing runtime | stderr; `--help` |
| Sidecar hangs on first write | Host is not reading stdout | Read continuously |
