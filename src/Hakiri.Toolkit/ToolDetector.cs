using Hakiri.Ai.Process;

namespace Hakiri.Toolkit;

public sealed record HakiriEnvironment(
    IReadOnlyDictionary<string, string>? Variables = null,
    string? WorkingDirectory = null,
    bool? IsWindows = null)
{
    public bool Windows => IsWindows ?? OperatingSystem.IsWindows();

    public string? Get(string key) =>
        Variables is not null && Variables.TryGetValue(key, out var value) ? value : Environment.GetEnvironmentVariable(key);
}

/// <summary>Detects installed tools, their versions and (where the CLI supports it) whether they are signed in.</summary>
public sealed class ToolDetector(ProcessRunner? runner = null)
{
    private readonly ProcessRunner _runner = runner ?? new ProcessRunner();

    public async Task<ToolStatus> DetectAsync(ToolDescriptor tool, HakiriEnvironment environment, CancellationToken ct = default)
    {
        if (tool.Kind == ToolKind.HttpProvider)
        {
            var key = string.IsNullOrWhiteSpace(tool.EnvKey) ? null : environment.Get(tool.EnvKey);
            if (!string.IsNullOrWhiteSpace(key))
                return new ToolStatus(tool, true, null, "API key", ToolAuthState.SignedIn,
                    $"{tool.Title} is configured through {tool.EnvKey}.", []);

            var steps = new List<ToolStep>();
            steps.AddRange(tool.SignInSteps.Where(s => s.Matches(environment.Windows)));
            steps.AddRange(tool.InstallSteps.Where(s => s.Matches(environment.Windows)));
            return new ToolStatus(tool, false, null, null, ToolAuthState.Unknown,
                $"{tool.Title} needs {tool.EnvKey ?? "an API key"}.", steps);
        }

        foreach (var command in tool.Commands)
        {
            var version = await _runner.RunAsync(command, tool.VersionArgs.ToList(), environment.WorkingDirectory, null, null,
                TimeSpan.FromSeconds(15), 8192, ct);
            if (version.StartError is not null) continue;

            var auth = await ProbeAuthAsync(tool, command, environment, ct);
            var next = auth == ToolAuthState.SignInRequired
                ? tool.SignInSteps.Where(s => s.Matches(environment.Windows)).ToList()
                : [];
            var message = auth switch
            {
                ToolAuthState.SignedIn => $"{tool.Title} is installed and signed in.",
                ToolAuthState.SignInRequired => $"{tool.Title} is installed but needs a sign-in.",
                _ => $"{tool.Title} is installed.",
            };
            return new ToolStatus(tool, true, command, FirstLine(version.StdOut), auth, message, next);
        }

        return new ToolStatus(tool, false, null, null, ToolAuthState.Unknown,
            $"{tool.Title} was not found on this machine.", tool.InstallSteps.Where(s => s.Matches(environment.Windows)).ToList());
    }

    private async Task<ToolAuthState> ProbeAuthAsync(ToolDescriptor tool, string command, HakiriEnvironment environment, CancellationToken ct)
    {
        if (tool.AuthStatusArgs.Count == 0) return ToolAuthState.Unknown;

        var probe = await _runner.RunAsync(command, tool.AuthStatusArgs.ToList(), environment.WorkingDirectory, null, null,
            TimeSpan.FromSeconds(15), 8192, ct);
        if (probe.StartError is not null) return ToolAuthState.Unknown;

        var output = (probe.StdOut + "\n" + probe.StdErr).Trim();
        if (tool.AuthEmptyOutputs.Any(marker => output.Equals(marker, StringComparison.OrdinalIgnoreCase)
                                                || output.Contains(marker, StringComparison.OrdinalIgnoreCase)))
            return ToolAuthState.SignInRequired;

        return probe.ExitCode == 0 ? ToolAuthState.SignedIn : ToolAuthState.SignInRequired;
    }

    private static string FirstLine(string text) =>
        text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "installed";
}
