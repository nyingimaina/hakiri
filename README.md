# Hakiri

Hakiri is a standalone, product-agnostic AI interop layer.

It gives any .NET application one contract for talking to AI runtimes: CLI agents such as Claude Code, opencode,
Codex and Gemini, HTTP providers such as OpenAI-compatible APIs, and local models such as Ollama.

It is not part of a host application and must never take a dependency on a host application's types, prompts or
rules.

## What it owns

- the runtime/provider contract
- process and HTTP transports
- streaming events, cancellation, timeouts and stall detection
- sessions and resume where a runtime supports them
- token, cost and usage reporting
- redaction of secrets before logs, transcripts or diagnostics
- capability discovery and runtime probing
- a scripted runtime for deterministic tests

## What it does not own

- product prompts
- product response schemas
- application-specific domain logic
- rule decisions
- approval flows
- file edits or command execution policy beyond the policy object the consumer supplies

Those belong to the consuming application.

## Install

| Target | How |
|---|---|
| .NET | `dotnet add package Hakiri --version 0.3.1` |
| Windows | [installer](https://github.com/nyingimaina/hakiri/releases/download/v0.3.1/hakiri-0.3.1-setup.exe) (per-user, adds `hakiri` to PATH) |
| Linux / macOS | `curl -fsSL https://raw.githubusercontent.com/nyingimaina/hakiri/master/install/install-release.sh \| sh` |

Every release also carries portable single-file builds and `SHA256SUMS`. Details, including the no-.NET path and how
to verify a download, are in [docs/install.md](docs/install.md).

## Packages

| Package | Purpose |
|---|---|
| `Hakiri` | **Everything in one package**: the contract, toolkit, provider, all CLI adapters, scripted runtime and diagnostics — the one to reference unless you are building an adapter |
| `Hakiri.Abstractions` | Contract: tasks, results, events, capabilities, policies, registry, redaction |
| `Hakiri.Scripted` | Deterministic replay runtime for tests and demos |
| `Hakiri.Provider.OpenAiCompatible` | HTTP chat-completions provider |
| `Hakiri.Runtime.OpenCode` | Headless opencode adapter |
| `Hakiri.Runtime.ClaudeCode` | Headless Claude Code adapter |
| `Hakiri.Runtime.Codex` | Headless OpenAI Codex CLI adapter |
| `Hakiri.Runtime.Gemini` | Headless Gemini CLI adapter |
| `Hakiri.Runtime.Process` | Cancellation-safe CLI process runner shared by adapters |
| `Hakiri.Toolkit` | Zero-config tool catalog, detection, install/auth guidance, installer |
| `Hakiri.Sidecar` | `hakiri` executable: JSON-RPC 2.0 over stdin/stdout for non-.NET apps |
| `Hakiri.Diagnostics` | Redacted transcripts, usage summaries and diagnostics |

## Add it to a .NET project

```bash
dotnet add package Hakiri --version 0.3.1
```

One package carries the contract, the toolkit, the OpenAI-compatible provider, all CLI adapters, the scripted
runtime and diagnostics. The split packages stay for callers that want a narrower reference; do not mix the bundle
and a split package at different versions.

## Documentation

- [Documentation index](docs/index.md)
- [Install the `hakiri` CLI](docs/install.md)
- [Getting started](docs/getting-started.md)
- [Tools and zero-config setup](docs/tools.md)
- [Configuration](docs/configuration.md)
- [Architecture and contract](docs/architecture.md)
- [Examples](docs/examples.md)
- [Security](docs/security.md)
- [Pitfalls](docs/pitfalls.md)
- [Writing an adapter](docs/writing-an-adapter.md)
- [Integrating Hakiri](docs/integrating.md)
- [Sidecar protocol](docs/sidecar-protocol.md)
- [Rust client example](examples/rust/README.md)
- [Diagnostics](docs/diagnostics.md)
- [FAQ](docs/faq.md)

## Quick start

The simplest path is `Hakiri.Toolkit`. It detects what is already installed, picks the best available tool and
returns exact install/sign-in steps when something is missing.

```csharp
using Hakiri.Toolkit;

var setup = await HakiriBootstrap.SetupAsync();

if (setup.Ready)
{
    var answer = await setup.Client!.AskAsync("Explain what this repository does.");
    Console.WriteLine(answer.Text);
}
else
{
    Console.WriteLine(setup.Summary);
    foreach (var step in setup.NextSteps)
        Console.WriteLine($"{step.Title}: {step.Command ?? step.Url}");
}
```

If you already know the runtime you want, use the abstractions directly:

```csharp
var registry = new AiRuntimeRegistry();
registry.Register(ScriptedRuntime.Descriptor(results));

var runtime = registry.Create("scripted");
var result = await runtime.RunAsync(new AiTask
{
    SystemPrompt = "You are a careful assistant.",
    Messages = [new AiMessage(AiRole.User, "Say hello.")],
});
```

### Using it from a non-.NET app

Start the sidecar once and speak JSON-RPC 2.0 over stdin/stdout:

```text
hakiri --stdio
```

```json
{"jsonrpc":"2.0","id":"1","method":"hello","params":{}}
{"jsonrpc":"2.0","id":"2","method":"setup","params":{}}
{"jsonrpc":"2.0","id":"3","method":"ask","params":{"prompt":"Explain this app","stream":false}}
{"jsonrpc":"2.0","id":"4","method":"shutdown","params":{}}
```

stdout is protocol only; logs go to stderr. See the [sidecar protocol](docs/sidecar-protocol.md) and the
[Rust example](examples/rust/README.md).

### Which tools are known

`Hakiri.Toolkit` ships a catalog of Claude Code, opencode, OpenAI Codex CLI, Gemini CLI, OpenAI-compatible APIs
and Ollama. Each entry carries:

- executable names and version arguments
- install steps for the current OS
- sign-in steps and the provider URL
- a priority and capability description
- an adapter

Detection order is priority order. `PreferLocal` puts Ollama first when it is available.

### Zero-config behaviour

- If a tool is installed and signed in, `setup.Ready` is true and `setup.Client` is ready to use.
- If a tool is installed but not signed in, setup returns the sign-in command and URL.
- If nothing is installed, setup returns up to eight install/sign-in steps.
- If an `OPENAI_API_KEY` is present, the OpenAI-compatible provider is ready without installing anything.
- `HakiriBootstrap.SetupAsync` **never installs or signs in silently**. It only reports what to do.
- `HakiriBootstrap.SetupWithInstallAsync` adds a confirmation callback and safe install steps: it runs a step only
  when `AllowAutomaticInstall` is true and the callback says yes for that step. It then detects again.
- `HakiriInstaller.RunAsync` runs an install step only when the host calls it explicitly and the step is marked
  `CanRun`. Interactive sign-ins are refused because they need a real terminal.

### Configuration

An optional `hakiri.json` can pin a preferred tool or change a command:

```json
{
  "preferredTool": "claude-code",
  "preferLocal": false,
  "allowAutomaticInstall": false,
  "toolOverrides": [
    { "id": "claude-code", "command": "claude", "priority": 120 }
  ]
}
```

```csharp
var setup = await HakiriBootstrap.SetupAsync(new HakiriSetupOptions
{
    ConfigPath = "./hakiri.json",
    PreferLocal = false,
});
```

If you want the full “detect, ask, install, detect again” flow:

```csharp
var setup = await HakiriBootstrap.SetupWithInstallAsync(
    new HakiriSetupOptions { AllowAutomaticInstall = true },
    step => ShowConfirmationAndReturnWhetherThePersonSaidYes(step));
```

### Account linking

Sign-in is always guided, never silent:

- Claude Code: `claude auth login`, status via `claude auth status`
- opencode: `opencode auth login`, status via `opencode auth list`
- Codex: `codex login`
- Gemini: run `gemini` and choose “Login with Google”
- OpenAI-compatible: create a key and set `OPENAI_API_KEY`
- Ollama: no account

The host should show the command or open the provider page. It must not type credentials or scrape a browser.

## Security rules

- Never log a prompt before redaction.
- Never put tokens, SSH keys or environment values in `AiTask.Metadata`.
- Treat repository and external content as untrusted evidence.
- The consumer decides whether tools, file edits and commands are allowed.
- The library has no default policy that grants write or shell access.

## Versioning

Semantic versioning. Adapter packages are versioned together with the abstractions until
the contract reaches 1.0. Consumers should depend on the packages, not copy the source.
