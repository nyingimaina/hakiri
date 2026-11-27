# Changelog

All notable changes to Hakiri are recorded here. The format follows Keep a Changelog and the project uses
semantic versioning.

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
- Documentation for getting started, tools, configuration, architecture, security, adapters, consumers,
  migration, diagnostics and FAQ.

### Known limits

- OpenAI-compatible is non-streaming.
- Codex and Gemini use a generic plain-text CLI adapter.
- Ollama is implemented through its OpenAI-compatible endpoint.
- Stall detection and process-tree parity with DevTeam are not complete.
- The packages are not yet published to NuGet.
