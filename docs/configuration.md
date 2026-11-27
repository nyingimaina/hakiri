# Configuration

Everything has a safe default. Configuration exists to prefer a tool, change a command, choose a model or set a
working directory.

## `HakiriSetupOptions`

| Property | Default | Purpose |
|---|---|---|
| `PreferredTools` | catalog order | Tool ids in preference order |
| `PreferLocal` | `false` | Put a ready local model first |
| `AllowAutomaticInstall` | `false` | A hint that the host may run safe install steps after confirmation |
| `ConfigPath` | `null` | Path to `hakiri.json` |
| `WorkingDirectory` | `null` | Folder the CLI tools may use |
| `Environment` | process environment | Extra/overriding environment variables |
| `Tools` | catalog | Custom descriptors, replacing the catalog |
| `Model` | tool default | Model name passed to the runtime |

Example:

```csharp
var setup = await HakiriBootstrap.SetupAsync(new HakiriSetupOptions
{
    PreferredTools = ["opencode", "claude-code"],
    PreferLocal = false,
    ConfigPath = "./hakiri.json",
    WorkingDirectory = @"C:\work\shop",
    Model = "opencode-go/deepseek-v4-pro",
});
```

## `hakiri.json`

```json
{
  "preferredTool": "claude-code",
  "preferredTools": ["claude-code", "opencode"],
  "preferLocal": false,
  "allowAutomaticInstall": false,
  "toolOverrides": [
    {
      "id": "claude-code",
      "command": "claude",
      "versionArgs": ["--version"],
      "authStatusArgs": ["auth", "status"],
      "priority": 120
    }
  ]
}
```

All fields are optional. An empty object is valid.

## Precedence

1. `HakiriSetupOptions.PreferredTools` (highest)
2. `hakiri.json` `preferredTool`
3. `hakiri.json` `preferredTools`
4. catalog order

`PreferredTool` is moved to the front even when `PreferredTools` is supplied.

## Environment variables

| Tool | Variable |
|---|---|
| OpenAI-compatible | `OPENAI_API_KEY` |
| Claude Code | its own sign-in store |
| opencode | its own auth store |
| Codex | its own ChatGPT sign-in |
| Gemini | its own Google sign-in |
| Ollama | none |

`HakiriSetupOptions.Environment` overlays the process environment for detection. Do not put secrets in
`AiTask.Metadata`.

## Model selection

- For HTTP providers, pass `Model` in `AiRuntimeOptions` or `AiTask.Model`.
- For CLI tools, pass `Model`; the adapter adds the tool's model flag when supported.
- If no model is supplied, the CLI's own default is used.
- For the OpenAI-compatible provider, the default is `gpt-4o-mini`; override it in config or code.

## Working directory

- CLI tools run in `AiTask.WorkingDirectory` or `HakiriSetupOptions.WorkingDirectory`.
- The value is a convenience, not a security boundary.
- A consumer that allows tools must also set `AiPolicy.AllowedDirectories` and enforce its own sandbox.

## Configuration errors

An invalid JSON file throws `InvalidOperationException` with the file path and the JSON error. Hakiri does not
silently ignore a broken config.

## Examples

Prefer a local model:

```csharp
var setup = await HakiriBootstrap.SetupAsync(new HakiriSetupOptions { PreferLocal = true });
```

Pin opencode:

```csharp
var setup = await HakiriBootstrap.SetupAsync(new HakiriSetupOptions
{
    PreferredTools = ["opencode"],
});
```

Use an HTTP provider with a custom endpoint:

```csharp
var runtime = OpenAiCompatibleRuntime.Descriptor().Create(new AiRuntimeOptions
{
    Model = "my-model",
    Settings = new Dictionary<string, string>
    {
        ["baseUrl"] = "https://my-gateway.example/v1",
        ["apiKey"] = Environment.GetEnvironmentVariable("MY_API_KEY") ?? "",
    },
});
```
