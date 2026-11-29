# Hakiri documentation

Hakiri is a standalone AI interop layer. It gives an application one contract for talking to AI runtimes:
CLI agents such as Claude Code, opencode, Codex and Gemini, HTTP providers such as OpenAI-compatible APIs, and
local models such as Ollama.

It is deliberately small at the boundary and strict about ownership:

- **Hakiri owns** transport, sessions, streaming, timeouts, retries, usage, redaction, capability discovery and
  a scripted runtime for tests.
- **The consumer owns** prompts, response schemas, tools, rules, approvals and domain logic.
- **Hakiri never** decides whether a deployment, file edit or command is allowed.

## Reading order

1. [Getting started](getting-started.md) — the one-call path.
2. [Install the CLI](install.md) — a `hakiri` on PATH for any project, and `--models`.
3. [Tools](tools.md) — the catalog, detection, install and sign-in guidance.
3. [Configuration](configuration.md) — `hakiri.json` and setup options.
4. [Architecture](architecture.md) — the contract and packages.
5. [Examples](examples.md) — complete recipes for every runtime and the sidecar.
6. [Security](security.md) — redaction, trust labels, policy and consent.
7. [Pitfalls](pitfalls.md) — the failures that cost the most time.
8. [Writing an adapter](writing-an-adapter.md) — add a new tool or provider.
9. [Integrating Hakiri](integrating.md) — how a host uses the library.
10. [Sidecar protocol](sidecar-protocol.md) — JSON-RPC for non-.NET apps.
11. [Rust client example](../examples/rust/README.md).
12. [Diagnostics](diagnostics.md) — redacted transcripts and usage.
13. [FAQ](faq.md).

## Package map

| Package | Use it when |
|---|---|
| `Hakiri.Abstractions` | You are writing a consumer or an adapter and need the contract |
| `Hakiri.Toolkit` | You want zero-config detection and setup |
| `Hakiri.Runtime.Process` | You are writing a CLI adapter |
| `Hakiri.Runtime.ClaudeCode` | You want Claude Code |
| `Hakiri.Runtime.Codex` | You want OpenAI Codex CLI |
| `Hakiri.Runtime.Gemini` | You want Gemini CLI |
| `Hakiri.Runtime.OpenCode` | You want opencode |
| `Hakiri.Provider.OpenAiCompatible` | You have an API key or an OpenAI-compatible endpoint |
| `Hakiri.Scripted` | You need deterministic tests |
| `Hakiri.Sidecar` | You are not on .NET and need the JSON-RPC sidecar |
| `Hakiri.Diagnostics` | You need redacted transcripts and usage summaries |

## Status

Version `0.3.0` is a working foundation, not a 1.0 contract. The package names and the main types are stable
enough to build against; expect additive changes and the occasional breaking change before 1.0. Every breaking
change will be called out in `CHANGELOG.md`.

## Ground rules

- No references to a host application's types.
- No application-specific prompts in the library.
- No default policy that grants file edits, shell commands or network access.
- No silent installs, sign-ins or credential entry.
- No secrets in logs, transcripts, diagnostics or metadata.
