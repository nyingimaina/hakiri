# FAQ

### Is Hakiri tied to ShipRight?

No. It is a standalone layer. It must never reference ShipRight, DevTeam or Tinkerdeck types.

### Does Hakiri store my prompts or code?

No. It sends what the consumer passes and returns a result. The consumer decides whether to store a transcript.

### Does it install tools automatically?

No. `SetupAsync` only reports steps. `SetupWithInstallAsync` runs a step only when the caller allows installation
and confirms that step. Interactive sign-ins are never run.

### Can I use a local model?

Yes. Install Ollama, pull a model, and run `SetupAsync` with `PreferLocal = true`. Hakiri uses Ollama's
OpenAI-compatible endpoint.

### Can I use an API key without installing a CLI?

Yes. Set `OPENAI_API_KEY` or configure `Hakiri.Provider.OpenAiCompatible` with a base URL and key.

### Does it support streaming?

The contract does. The OpenAI-compatible provider currently returns the final text in one event. CLI adapters
return the final result; token-level streaming is a roadmap item.

### Can I add a tool?

Yes. Pass a `ToolDescriptor` through `HakiriSetupOptions.Tools`, or write an adapter package. See
[Writing an adapter](writing-an-adapter.md).

### Can I change a command or arguments without a rebuild?

Yes. Use `hakiri.json` `toolOverrides` for command, version args, auth args, env key and priority.

### Does it manage accounts?

No. It detects sign-in state where the CLI documents a safe status command and guides the person through the
sign-in. It never types credentials or scrapes a browser.

### Is it safe to give it file-edit access?

Not by default. `AiPolicy.ReadOnly` denies tools, edits, commands and network. A consumer must opt in and enforce
its own sandbox and approvals.

### What happens if the CLI changes its output?

The adapter returns `UnsupportedOutput` instead of crashing. Add a fixture test and update the parser.

### What is the versioning policy?

Semantic versioning. Until 1.0, all packages are versioned together and breaking changes are called out in
`CHANGELOG.md`.

### Which tools are known?

Claude Code, opencode, OpenAI Codex CLI, Gemini CLI, OpenAI-compatible APIs and Ollama.

### Why is Codex using a generic adapter?

Its headless output is not yet parsed into structured events. The generic plain-text adapter works for simple
prompts; a dedicated adapter is planned.

### Does it work on Windows, macOS and Linux?

The process runner and installer are cross-platform. Install steps are filtered by OS.
