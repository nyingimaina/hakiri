# Tools and zero-config setup

`Hakiri.Toolkit` is the “make it almost invisible” layer. It knows a small, curated set of tools and how to
detect, install, sign in and talk to them.

## The catalog

| Tool | Command | Sign-in | Status command | Notes |
|---|---|---|---|---|
| **Claude Code** | `claude` | `claude auth login` | `claude auth status` | Anthropic's coding agent |
| **opencode** | `opencode` | `opencode auth login` | `opencode auth list` | Many providers |
| **OpenAI Codex CLI** | `codex` | `codex login` | — | Dedicated adapter, read-only sandbox by default |
| **Gemini CLI** | `gemini` | run `gemini`, choose “Login with Google” | — | Dedicated adapter, plan approval by default |
| **OpenAI-compatible** | — | create a key, set `OPENAI_API_KEY` | — | HTTP, no install |
| **Ollama** | `ollama` | none | — | Local models |

Each descriptor also carries:

- install steps for Windows, macOS and Linux;
- a setup URL;
- a priority;
- capability flags;
- an adapter factory.

## Detection order

Default order:

1. Claude Code
2. opencode
3. Codex
4. Gemini
5. OpenAI-compatible (if `OPENAI_API_KEY` is present)
6. Ollama

`PreferLocal = true` puts Ollama ahead of the cloud tools when it is ready.

A tool is **ready** when:

- it was found, and
- it has an adapter, and
- it is not known to require a sign-in.

## The two setup calls

### Read-only setup

```csharp
var setup = await HakiriBootstrap.SetupAsync();
```

Returns:

- every tool it checked, with version and auth state;
- the selected tool;
- a ready client, or `null`;
- next steps;
- a plain-language summary.

It never installs or signs in.

### Consent-based install

```csharp
var setup = await HakiriBootstrap.SetupWithInstallAsync(
    new HakiriSetupOptions { AllowAutomaticInstall = true },
    step => AskThePerson(step));
```

It:

1. runs `SetupAsync`;
2. if nothing is ready, offers the safe `CanRun` steps, up to four;
3. runs a step only when your callback returns `true`;
4. detects again.

It never runs an interactive sign-in.

## Custom tools

Pass your own descriptors:

```csharp
var myTool = new ToolDescriptor
{
    Id = "my-tool",
    Title = "My tool",
    Summary = "An internal agent.",
    Commands = ["my-tool"],
    VersionArgs = ["--version"],
    InstallSteps =
    [
        new ToolStep("Install", "Internal package.", "internal-install my-tool", CanRun: true)
    ],
    Create = options => new MyRuntime(options),
};

var setup = await HakiriBootstrap.SetupAsync(new HakiriSetupOptions
{
    Tools = [myTool],
    PreferredTools = ["my-tool"],
});
```

## Overrides

You do not need a custom descriptor just to change a command or priority. Use `hakiri.json`:

```json
{
  "toolOverrides": [
    { "id": "claude-code", "command": "C:\\tools\\claude.exe", "priority": 120 },
    { "id": "opencode", "versionArgs": ["--version"], "authStatusArgs": ["auth", "list"] }
  ]
}
```

Supported override fields:

- `command`
- `versionArgs`
- `authStatusArgs`
- `envKey`
- `priority`

## Account linking

Sign-in is always guided:

1. Show the sign-in command and URL.
2. Let the person complete it in a real terminal/browser.
3. Re-detect.

Never:

- type credentials;
- scrape a browser session;
- run an interactive CLI from a background service;
- store a provider token in a project record.

## Platform steps

`ToolStep.Platform` values:

- `any`
- `windows`
- `macos`
- `linux`
- `macos/linux`

A step that does not match the current OS is filtered out before it reaches the person.

## Security

- Installation is never silent.
- `HakiriInstaller` refuses steps that are not `CanRun`.
- Sign-in steps are `CanRun = false`.
- The installer writes a temporary script, runs it, and deletes it.
- Tool output is not trusted; adapters parse it defensively.

## Current v1 limits

- Claude Code, opencode, Codex and Gemini have dedicated adapters and stream line-level text, reasoning and tool
  events where their CLI emits structured events.
- OpenAI-compatible streams SSE text deltas and the final usage chunk.
- A CLI that emits plain text still streams line-by-line, but cannot provide reasoning or tool events.
- Ollama uses its OpenAI-compatible endpoint.
