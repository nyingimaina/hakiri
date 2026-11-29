using Hakiri.Ai;
using Hakiri.Ai.ClaudeCode;
using Hakiri.Ai.Codex;
using Hakiri.Ai.Gemini;
using Hakiri.Ai.OpenAiCompatible;
using Hakiri.Ai.OpenCode;

namespace Hakiri.Toolkit;

/// <summary>
/// The tools Hakiri knows out of the box. Each entry carries its install and sign-in instructions, its detection
/// commands and its adapter. A host may override any of it through <see cref="HakiriConfiguration"/>.
/// </summary>
public static class ToolCatalog
{
    public static IReadOnlyList<string> DefaultIds { get; } =
        ["claude-code", "opencode", "codex", "gemini", "openai-compatible", "ollama"];

    public static IReadOnlyList<ToolDescriptor> Default { get; } = Build();

    public static ToolDescriptor? Find(string id) =>
        Default.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<ToolDescriptor> Build()
    {
        var npm = "npm install -g ";
        var setupDocs = new ToolStep("Read the setup guide", "The official installation and sign-in guide.", Url: "https://docs.claude.com/en/docs/claude-code/setup");

        return
        [
            new ToolDescriptor
            {
                Id = "claude-code",
                Title = "Claude Code",
                Summary = "Anthropic's coding agent, run headless through the claude program.",
                Kind = ToolKind.AgentCli,
                Commands = ["claude"],
                VersionArgs = ["--version"],
                AuthStatusArgs = ["auth", "status"],
                InstallSteps =
                [
                    new ToolStep("Install Claude Code", "Requires Node.js 18 or newer.", npm + "@anthropic-ai/claude-code", Platform: "any", CanRun: true),
                    setupDocs,
                ],
                SignInSteps =
                [
                    new ToolStep("Sign in to Claude", "Run this in a terminal and complete the browser sign-in.", "claude auth login", Url: "https://docs.claude.com/en/docs/claude-code/authentication"),
                ],
                SetupUrl = "https://docs.claude.com/en/docs/claude-code/setup",
                Priority = 100,
                Capabilities = new AiRuntimeCapabilities { CanUseTools = true, CanResumeSession = true, ReportsUsage = true, ReportsCost = true },
                Create = options => ClaudeCodeRuntime.Descriptor().Create(options),
            },
            new ToolDescriptor
            {
                Id = "opencode",
                Title = "opencode",
                Summary = "Many model providers through the opencode program.",
                Kind = ToolKind.AgentCli,
                Commands = ["opencode"],
                VersionArgs = ["--version"],
                AuthStatusArgs = ["auth", "list"],
                AuthEmptyOutputs = ["[]", "No providers"],
                InstallSteps =
                [
                    new ToolStep("Install opencode", "Requires Node.js 18 or newer.", npm + "opencode-ai", Platform: "any", CanRun: true),
                    new ToolStep("Or install with winget", "Windows package manager.", "winget install SST.opencode", Platform: "windows", CanRun: true),
                ],
                SignInSteps =
                [
                    new ToolStep("Sign in to a provider", "Pick the provider you already use.", "opencode auth login", Url: "https://opencode.ai/docs/cli/providers"),
                ],
                SetupUrl = "https://opencode.ai/docs/",
                Priority = 90,
                Capabilities = new AiRuntimeCapabilities
                {
                    CanUseTools = true,
                    CanResumeSession = true,
                    ReportsUsage = true,
                    ReportsCost = true,
                    ListsModels = true,
                },
                Create = options => OpenCodeRuntime.Descriptor().Create(options),
                ListModels = OpenCodeRuntime.Descriptor().ListModels,
            },
            new ToolDescriptor
            {
                Id = "codex",
                Title = "OpenAI Codex CLI",
                Summary = "OpenAI's coding agent for the terminal.",
                Kind = ToolKind.AgentCli,
                Commands = ["codex"],
                VersionArgs = ["--version"],
                InstallSteps =
                [
                    new ToolStep("Install Codex CLI", "Requires Node.js.", npm + "@openai/codex", Platform: "any", CanRun: true),
                    new ToolStep("Or install with Homebrew", "macOS or Linux.", "brew install codex", Platform: "macos/linux", CanRun: true),
                ],
                SignInSteps =
                [
                    new ToolStep("Sign in with ChatGPT", "Run this in a terminal and choose “Sign in with ChatGPT”.", "codex login", Url: "https://github.com/openai/codex"),
                ],
                SetupUrl = "https://github.com/openai/codex",
                Priority = 85,
                Capabilities = new AiRuntimeCapabilities
                {
                    CanUseTools = true,
                    CanEditFiles = false,
                    CanRunCommands = false,
                },
                Create = options => CodexRuntime.Descriptor().Create(options),
            },
            new ToolDescriptor
            {
                Id = "gemini",
                Title = "Gemini CLI",
                Summary = "Google's Gemini agent for the terminal.",
                Kind = ToolKind.AgentCli,
                Commands = ["gemini"],
                VersionArgs = ["--version"],
                InstallSteps =
                [
                    new ToolStep("Install Gemini CLI", "Requires Node.js 20 or newer.", npm + "@google/gemini-cli", Platform: "any", CanRun: true),
                    new ToolStep("Or install with Homebrew", "macOS or Linux.", "brew install gemini-cli", Platform: "macos/linux", CanRun: true),
                ],
                SignInSteps =
                [
                    new ToolStep("Sign in with Google", "Run gemini, then choose “Login with Google”.", "gemini", Url: "https://geminicli.com/docs/get-started/authentication/"),
                ],
                SetupUrl = "https://geminicli.com/docs/get-started/",
                Priority = 80,
                Capabilities = new AiRuntimeCapabilities { CanUseTools = true },
                Create = options => GeminiRuntime.Descriptor().Create(options),
            },
            new ToolDescriptor
            {
                Id = "openai-compatible",
                Title = "OpenAI-compatible API",
                Summary = "An API key for OpenAI or any OpenAI-compatible endpoint.",
                Kind = ToolKind.HttpProvider,
                EnvKey = "OPENAI_API_KEY",
                SignInSteps =
                [
                    new ToolStep("Create an API key", "Paste it into your environment as OPENAI_API_KEY.", Url: "https://platform.openai.com/api-keys"),
                ],
                SetupUrl = "https://platform.openai.com/api-keys",
                Priority = 70,
                Capabilities = new AiRuntimeCapabilities { SupportsJsonSchema = true, ReportsUsage = true },
                Create = options => new OpenAiCompatibleRuntime(new OpenAiCompatibleOptions
                {
                    BaseUrl = options.Get("baseUrl", "https://api.openai.com/v1"),
                    ApiKey = options.Get("apiKey") ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY"),
                    Model = options.Model ?? options.Get("model") ?? "gpt-4o-mini",
                }),
                ListModels = (options, ct) => new OpenAiCompatibleRuntime(new OpenAiCompatibleOptions
                {
                    BaseUrl = options.Get("baseUrl", "https://api.openai.com/v1"),
                    ApiKey = options.Get("apiKey") ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY"),
                }).ListModelsAsync(ct),
            },
            new ToolDescriptor
            {
                Id = "ollama",
                Title = "Ollama",
                Summary = "Run a model locally, with no account and no cloud calls.",
                Kind = ToolKind.LocalModel,
                Commands = ["ollama"],
                VersionArgs = ["--version"],
                InstallSteps =
                [
                    new ToolStep("Install Ollama", "Windows package manager.", "winget install Ollama.Ollama", Platform: "windows", CanRun: true),
                    new ToolStep("Install Ollama", "macOS or Linux.", "brew install ollama", Platform: "macos/linux", CanRun: true),
                    new ToolStep("Pull a small model", "A good first model for a modest machine.", "ollama pull llama3.2", Platform: "any", CanRun: true),
                ],
                SetupUrl = "https://ollama.com/download",
                Priority = 60,
                Capabilities = new AiRuntimeCapabilities
                {
                    IsLocalOnly = true,
                    SupportsJsonSchema = false,
                    ReportsUsage = false,
                },
                Create = options => new OpenAiCompatibleRuntime(new OpenAiCompatibleOptions
                {
                    BaseUrl = options.Get("baseUrl", "http://localhost:11434/v1"),
                    ApiKey = "ollama",
                    Model = options.Model ?? options.Get("model") ?? "llama3.2",
                }),
                ListModels = (options, ct) => new OpenAiCompatibleRuntime(new OpenAiCompatibleOptions
                {
                    BaseUrl = options.Get("baseUrl", "http://localhost:11434/v1"),
                    ApiKey = "ollama",
                }).ListModelsAsync(ct),
            },
        ];
    }
}
