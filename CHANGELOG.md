# Changelog

All notable changes to Hakiri are recorded here. The format follows Keep a Changelog and the project uses
semantic versioning.

## [0.3.0] - 2026-11-27

### Added

- `Hakiri.Sidecar`: a `hakiri` executable that speaks JSON-RPC 2.0 over stdin/stdout for non-.NET hosts.
- Methods: `hello`, `setup`, `refresh`, `ask`, `cancel`, `install`, `shutdown`, `ping`.
- Streaming events: `started`, `text`, `thinking`, `tool-started`, `tool-finished`, `usage`, `completed`, `failed`.
- Session IDs on `AiTask`; Claude Code and opencode resume them.
- A complete [sidecar protocol](../docs/sidecar-protocol.md) document and a [Rust example](../examples/rust/README.md).
- A docs-freshness test: protocol version, method names and event names must appear in the protocol document.
- A repository `AGENTS.md` rule for keeping docs and the Rust example in step.

### Changed

- Version `0.3.0`.
- CLI adapters stream line-level text, reasoning and tool events.
- The sidecar waits briefly for in-flight asks on shutdown before cancelling them.

### Known limits

- Codex and Gemini accept a `sessionId` but currently ignore it.
- CLI streaming depends on the CLI's own event format; plain-text CLIs yield line events.
- Ollama uses its OpenAI-compatible endpoint.
- The packages are not yet published to NuGet.

## [0.2.0] - 2026-11-27

### Added

- True SSE streaming for `Hakiri.Provider.OpenAiCompatible`, including text deltas, reasoning deltas and the final
  usage chunk.
- `Hakiri.Runtime.Codex`: dedicated headless OpenAI Codex CLI adapter, read-only sandbox by default.
- `Hakiri.Runtime.Gemini`: dedicated headless Gemini CLI adapter, plan approval by default.
- Line-level streaming for CLI adapters: text, reasoning and tool events where the CLI emits structured events.
- The toolkit now uses the dedicated Codex and Gemini adapters.
- 30 contract, toolkit and adapter tests.
- Standalone, application-agnostic documentation; no host application names or assumptions.

### Known limits

- CLI streaming depends on the CLI's own event format; a plain-text CLI yields line events.
- Ollama uses its OpenAI-compatible endpoint.
- The packages are not yet published to NuGet.

## [0.1.0] - 2026-11-27

### Added

- `Hakiri.Abstractions`: `IAiRuntime`, `AiTask`, `AiResult`, `AiEvent`, capabilities, policy, budget, usage,
  registry, descriptors, error codes and redaction.
- `Hakiri.Scripted`: deterministic replay runtime for tests and demos.
- `Hakiri.Provider.OpenAiCompatible`: one-shot HTTP chat-completions provider.
- `Hakiri.Runtime.Process`: cancellation-safe CLI process runner and shared `ProcessAiRuntime`.
- `Hakiri.Runtime.ClaudeCode`: headless Claude Code adapter (plan/read-only by default).
- `Hakiri.Runtime.OpenCode`: headless opencode adapter (plan/read-only by default).
- `Hakiri.Diagnostics`: redacted transcripts, usage summary and plain-text rendering.
- `Hakiri.Toolkit`: catalog, detection, setup facade, install/sign-in guidance, consent-based installer and
  `hakiri.json` overrides.
- 25 contract and toolkit tests.
- Documentation for getting started, tools, configuration, architecture, security, adapters, integration,
  diagnostics and FAQ.

### Known limits

- OpenAI-compatible was non-streaming.
- Codex and Gemini used a generic plain-text CLI adapter.
- Ollama was implemented through its OpenAI-compatible endpoint.
- Stall detection and process-tree parity with earlier adapters were not complete.
- The packages were not published to NuGet.
