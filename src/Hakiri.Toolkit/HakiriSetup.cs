using Hakiri.Ai;

namespace Hakiri.Toolkit;

public sealed record HakiriSetupOptions
{
    /// <summary>Tool ids in preference order. Empty means the catalog order, or the configuration file's order.</summary>
    public IReadOnlyList<string> PreferredTools { get; init; } = [];
    public bool PreferLocal { get; init; }
    /// <summary>A hint for the host. Setup never installs anything without an explicit call to <see cref="HakiriInstaller"/>.</summary>
    public bool AllowAutomaticInstall { get; init; }
    public string? ConfigPath { get; init; }
    public string? WorkingDirectory { get; init; }
    public IReadOnlyDictionary<string, string>? Environment { get; init; }
    public IReadOnlyList<ToolDescriptor>? Tools { get; init; }
    public string? Model { get; init; }
}

public sealed record HakiriSetupResult(
    IReadOnlyList<ToolStatus> Tools,
    ToolStatus? Selected,
    HakiriClient? Client,
    IReadOnlyList<ToolStep> NextSteps,
    string Summary)
{
    public bool Ready => Client is not null;
}

/// <summary>The tiny facade most consumers need: ask a question and get an answer.</summary>
public sealed class HakiriClient
{
    public HakiriClient(IAiRuntime runtime, ToolStatus status)
    {
        Runtime = runtime;
        Status = status;
    }

    public IAiRuntime Runtime { get; }
    public ToolStatus Status { get; }
    public ToolDescriptor Tool => Status.Descriptor;

    public Task<AiResult> AskAsync(string prompt, string? systemPrompt = null, CancellationToken ct = default) =>
        Runtime.RunAsync(new AiTask
        {
            SystemPrompt = systemPrompt ?? "You are a helpful, careful assistant. Say when you are not sure.",
            Messages = [new AiMessage(AiRole.User, prompt)],
        }, ct);

    public Task<AiResult> RunAsync(AiTask task, CancellationToken ct = default) => Runtime.RunAsync(task, ct);

    public IAsyncEnumerable<AiEvent> StreamAsync(AiTask task, CancellationToken ct = default) => Runtime.StreamAsync(task, ct);
}

public sealed class HakiriBuilder
{
    private readonly HakiriSetupOptions _options;

    private HakiriBuilder(HakiriSetupOptions options) => _options = options;

    public static HakiriBuilder Create() => new(new HakiriSetupOptions());

    public HakiriBuilder WithConfig(string path) => new(_options with { ConfigPath = path });

    public HakiriBuilder Prefer(params string[] ids) => new(_options with { PreferredTools = ids });

    public HakiriBuilder PreferLocal(bool value = true) => new(_options with { PreferLocal = value });

    public HakiriBuilder WithModel(string model) => new(_options with { Model = model });

    public HakiriBuilder WithWorkingDirectory(string path) => new(_options with { WorkingDirectory = path });

    public HakiriBuilder WithEnvironment(IReadOnlyDictionary<string, string> variables) => new(_options with { Environment = variables });

    public HakiriBuilder WithTools(IReadOnlyList<ToolDescriptor> tools) => new(_options with { Tools = tools });

    public HakiriBuilder AllowAutomaticInstall(bool value = true) => new(_options with { AllowAutomaticInstall = value });

    public Task<HakiriSetupResult> BuildAsync(CancellationToken ct = default) => HakiriBootstrap.SetupAsync(_options, ct);
}

public static class HakiriBootstrap
{
    /// <summary>
    /// Finds the best available tool with almost no configuration. It never installs or signs in by itself; it returns
    /// the exact next steps when something is missing.
    /// </summary>
    public static async Task<HakiriSetupResult> SetupAsync(HakiriSetupOptions? options = null, CancellationToken ct = default)
    {
        options ??= new HakiriSetupOptions();
        var configuration = LoadConfiguration(options.ConfigPath);
        var tools = configuration.Apply((options.Tools ?? ToolCatalog.Default).ToList());

        var preferred = ResolvePreferred(options, configuration);
        var ordered = preferred
            .Select(id => tools.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
            .Where(t => t is not null)
            .Select(t => t!)
            .Concat(tools.Where(t => !preferred.Contains(t.Id, StringComparer.OrdinalIgnoreCase)))
            .DistinctBy(t => t.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var environment = new HakiriEnvironment(options.Environment, options.WorkingDirectory);
        var detector = new ToolDetector();
        var statuses = new List<ToolStatus>();
        foreach (var tool in ordered)
            statuses.Add(await detector.DetectAsync(tool, environment, ct));

        var ready = statuses.Where(s => s.Ready)
            .OrderByDescending(s => options.PreferLocal || configuration.PreferLocal ? s.Descriptor.IsLocalOnly : false)
            .ThenByDescending(s => s.Descriptor.Priority)
            .ToList();
        var selected = ready.FirstOrDefault() ?? statuses.FirstOrDefault(s => s.Found);

        HakiriClient? client = null;
        if (selected is { Ready: true, Descriptor.Create: not null })
            client = new HakiriClient(selected.Descriptor.Create(new AiRuntimeOptions
            {
                Model = options.Model,
                WorkingDirectory = options.WorkingDirectory,
            }), selected);

        var nextSteps = selected is null
            ? statuses.Where(s => !s.Found).SelectMany(s => s.NextSteps).Take(8).ToList()
            : selected.NextSteps;

        var summary = BuildSummary(selected, client, statuses, options, configuration);
        return new HakiriSetupResult(statuses, selected, client, nextSteps, summary);
    }

    private static HakiriConfiguration LoadConfiguration(string? path) =>
        string.IsNullOrWhiteSpace(path) ? new HakiriConfiguration() : HakiriConfiguration.Load(path);

    /// <summary>
    /// The full novice path: detect, ask for confirmation, run safe install steps, then detect again. It never installs
    /// unless <see cref="HakiriSetupOptions.AllowAutomaticInstall"/> is true and the caller's <paramref name="confirm"/>
    /// callback says yes for that step.
    /// </summary>
    public static async Task<HakiriSetupResult> SetupWithInstallAsync(
        HakiriSetupOptions? options = null,
        Func<ToolStep, Task<bool>>? confirm = null,
        HakiriInstaller? installer = null,
        CancellationToken ct = default)
    {
        options ??= new HakiriSetupOptions();
        var result = await SetupAsync(options, ct);
        if (result.Ready || !options.AllowAutomaticInstall) return result;

        confirm ??= _ => Task.FromResult(false);
        installer ??= new HakiriInstaller();

        foreach (var step in result.NextSteps.Where(s => s.CanRun).Take(4))
        {
            if (!await confirm(step)) continue;
            var run = await installer.RunAsync(step, options.WorkingDirectory, ct);
            if (!run.Success)
                return result with { Summary = $"{result.Summary} Installation failed: {run.Error}" };
        }

        return await SetupAsync(options, ct);
    }

    private static List<string> ResolvePreferred(HakiriSetupOptions options, HakiriConfiguration configuration)
    {
        var preferred = options.PreferredTools.Count > 0
            ? options.PreferredTools.ToList()
            : configuration.PreferredTools.Count > 0
                ? configuration.PreferredTools.ToList()
                : ToolCatalog.DefaultIds.ToList();

        if (!string.IsNullOrWhiteSpace(configuration.PreferredTool))
        {
            preferred.RemoveAll(id => id.Equals(configuration.PreferredTool, StringComparison.OrdinalIgnoreCase));
            preferred.Insert(0, configuration.PreferredTool);
        }

        return preferred;
    }

    private static string BuildSummary(ToolStatus? selected, HakiriClient? client, IReadOnlyList<ToolStatus> statuses,
        HakiriSetupOptions options, HakiriConfiguration configuration)
    {
        if (client is not null)
        {
            var tool = selected!.Descriptor;
            return $"Using {tool.Title} ({selected.Version ?? "installed"}){(selected.Auth == ToolAuthState.SignedIn ? ", signed in." : ".")}";
        }

        if (selected is { Found: true } found)
        {
            if (found.Auth == ToolAuthState.SignInRequired)
                return $"{found.Descriptor.Title} is installed but needs a sign-in. {FirstCommand(found.NextSteps) ?? "Open a terminal and sign in."}";
            if (found.Descriptor.Create is null)
                return $"{found.Descriptor.Title} is installed, but this Hakiri version has no adapter for it yet.";
        }

        var available = statuses.Where(s => s.Found).Select(s => s.Descriptor.Title).ToList();
        if (available.Count > 0)
            return $"Found {string.Join(", ", available)}, but none is ready. Follow the next steps to finish setup.";

        var installable = statuses.Where(s => !s.Found).Select(s => s.Descriptor.Title).Take(3).ToList();
        var auto = options.AllowAutomaticInstall || configuration.AllowAutomaticInstall
            ? " Automatic installation is allowed, but the host must ask before running it."
            : "";
        return installable.Count == 0
            ? "No AI tool was found. Install one to continue." + auto
            : $"No AI tool was found. Install one of: {string.Join(", ", installable)}." + auto;
    }

    private static string? FirstCommand(IReadOnlyList<ToolStep> steps) =>
        steps.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s.Command))?.Command;
}
