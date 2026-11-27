# Changelog

All notable changes to Hakiri are recorded here. The format follows Keep a Changelog and the project uses
semantic versioning.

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
