using System.Diagnostics;

namespace Hakiri.Ai.Process;

public sealed record ProcessRunResult(
    int ExitCode,
    string StdOut,
    string StdErr,
    TimeSpan Duration,
    bool TimedOut,
    bool Cancelled,
    string? StartError);

/// <summary>A small, cancellation-safe process runner used by CLI-backed AI runtimes.</summary>
public sealed class ProcessRunner
{
    public async Task<ProcessRunResult> RunAsync(
        string command,
        IReadOnlyList<string> args,
        string? workingDirectory,
        string? stdin,
        IReadOnlyDictionary<string, string>? environment,
        TimeSpan timeout,
        int maxOutputChars,
        CancellationToken ct)
    {
        var started = Stopwatch.StartNew();
        var info = new ProcessStartInfo
        {
            FileName = command,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = stdin is not null,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        if (!string.IsNullOrWhiteSpace(workingDirectory)) info.WorkingDirectory = workingDirectory;
        foreach (var arg in args) info.ArgumentList.Add(arg);
        if (environment is not null)
            foreach (var (name, value) in environment)
                info.Environment[name] = value;

        using var process = new global::System.Diagnostics.Process { StartInfo = info, EnableRaisingEvents = true };
        try
        {
            if (!process.Start())
                return new ProcessRunResult(-1, string.Empty, string.Empty, started.Elapsed, false, false, "The process did not start.");
        }
        catch (Exception ex)
        {
            return new ProcessRunResult(-1, string.Empty, string.Empty, started.Elapsed, false, false, ex.Message);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeout > TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan) timeoutCts.CancelAfter(timeout);

        var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
        var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);

        if (stdin is not null)
        {
            await process.StandardInput.WriteAsync(stdin);
            process.StandardInput.Close();
        }

        var timedOut = false;
        var cancelled = false;
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* the process may already be gone */ }
            if (ct.IsCancellationRequested) cancelled = true;
            else timedOut = true;
        }

        string stdout = string.Empty;
        string stderr = string.Empty;
        try { stdout = await stdoutTask; } catch { /* cancellation may cut the read short */ }
        try { stderr = await stderrTask; } catch { /* cancellation may cut the read short */ }

        return new ProcessRunResult(
            timedOut || cancelled ? -1 : process.ExitCode,
            Truncate(stdout, maxOutputChars),
            Truncate(stderr, maxOutputChars),
            started.Elapsed,
            timedOut,
            cancelled,
            null);
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max] + "\n…(output shortened)";
}
