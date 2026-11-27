using Hakiri.Ai.Process;

namespace Hakiri.Toolkit;

public sealed record HakiriInstallResult(bool Success, string Command, string Output, string Error);

/// <summary>
/// Runs an install step the host has already shown and the person has approved. It refuses interactive steps
/// (sign-ins) because those need a real terminal. Nothing here runs automatically.
/// </summary>
public sealed class HakiriInstaller(ProcessRunner? runner = null)
{
    private readonly ProcessRunner _runner = runner ?? new ProcessRunner();

    public async Task<HakiriInstallResult> RunAsync(ToolStep step, string? workingDirectory = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(step.Command))
            return new(false, string.Empty, string.Empty, "That step has no command to run.");
        if (!step.CanRun)
            return new(false, step.Command, string.Empty, "That step needs a person in a terminal. Show the command instead of running it.");

        var (shell, args) = OperatingSystem.IsWindows()
            ? ("cmd.exe", new[] { "/c", step.Command })
            : ("/bin/sh", new[] { "-c", step.Command });

        var result = await _runner.RunAsync(shell, args, workingDirectory, null, null, TimeSpan.FromMinutes(20), 200_000, ct);
        return new(result.ExitCode == 0 && result.StartError is null, step.Command, result.StdOut, result.StartError ?? result.StdErr);
    }
}
