# Getting started

## Requirements

- .NET 10 SDK or runtime.
- For CLI tools: the tool itself, installed and signed in. `Hakiri.Toolkit` can guide you.
- For HTTP providers: an API key or an OpenAI-compatible endpoint.
- For local models: Ollama and a pulled model.

## Add the packages

The packages are not on NuGet yet. Add a project reference for now:

```xml
<ItemGroup>
  <ProjectReference Include="..\..\hakiri\src\Hakiri.Toolkit\Hakiri.Toolkit.csproj" />
</ItemGroup>
```

When the packages are published, use:

```xml
<PackageReference Include="Hakiri.Toolkit" Version="0.1.0" />
```

`Hakiri.Toolkit` brings the abstractions, the process runner and the built-in adapters. If you only need the
contract, reference `Hakiri.Abstractions`.

## The one-call path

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

What happens:

1. Hakiri loads an optional config file.
2. It detects the known tools in priority order.
3. It checks versions and, where supported, sign-in state.
4. It picks the highest-priority ready tool.
5. If nothing is ready, it returns plain-language install and sign-in steps.

It does **not** install, sign in, or change the machine.

## The install path

If you want the full detect → ask → install → detect flow:

```csharp
var setup = await HakiriBootstrap.SetupWithInstallAsync(
    new HakiriSetupOptions { AllowAutomaticInstall = true },
    async step =>
    {
        Console.WriteLine($"{step.Title}\n{step.Description}\n{step.Command ?? step.Url}");
        return await AskThePersonYesOrNo();
    });
```

A step runs only when:

- `AllowAutomaticInstall` is true, and
- the step is marked `CanRun`, and
- your callback returns `true` for that step.

Interactive sign-ins are never run. They need a real terminal.

## A runtime without the toolkit

```csharp
using Hakiri.Ai;
using Hakiri.Ai.ClaudeCode;

var runtime = ClaudeCodeRuntime.Descriptor().Create(new AiRuntimeOptions
{
    Model = "sonnet",
    WorkingDirectory = @"C:\work\shop",
});

var result = await runtime.RunAsync(new AiTask
{
    SystemPrompt = "You are a careful assistant.",
    Messages = [new AiMessage(AiRole.User, "Summarise this project.")],
    Timeout = TimeSpan.FromMinutes(2),
});

Console.WriteLine(result.Text);
```

## Tests without a model

```csharp
using Hakiri.Ai;
using Hakiri.Ai.Scripted;

var runtime = new ScriptedRuntime([AiResult.Ok("hello")]);
var result = await runtime.RunAsync(new AiTask { SystemPrompt = "test" });
Assert.Equal("hello", result.Text);
```

Use the scripted runtime for unit tests, demos and CI. It is deterministic, offline and free.

## Troubleshooting

| Symptom | Meaning | Next step |
|---|---|---|
| `No AI tool was found` | Nothing in the catalog is installed and no API key is set | Follow `NextSteps`, or set `OPENAI_API_KEY` |
| `installed but needs a sign-in` | The CLI is present but not authenticated | Run the sign-in command in a terminal |
| `The runtime could not be started` | The executable is not on PATH | Install it or override `command` in `hakiri.json` |
| `Unknown AI runtime` | The registry has no adapter with that id | Register the adapter or check the id |
| `No model was chosen` | The HTTP provider has no model | Pass `Model` in `AiRuntimeOptions` or set `model` in config |
| `Timed out` | The task exceeded its timeout | Raise `AiTask.Timeout` or choose a faster model |
| `RateLimited` | The provider refused the request | Wait and retry; check the provider account |
| `UnsupportedOutput` | The CLI changed its output shape | Check the adapter and its fixture tests |

## Next

- [Tools](tools.md)
- [Configuration](configuration.md)
- [Security](security.md)
