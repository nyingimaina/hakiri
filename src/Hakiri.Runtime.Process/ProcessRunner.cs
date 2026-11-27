using System.Diagnostics;
using System.Threading.Channels;

namespace Hakiri.Ai.Process;

public sealed record ProcessRunResult(
    int ExitCode,
    string StdOut,
    string StdErr,
    TimeSpan Duration,
    bool TimedOut,
    bool Cancelled,
    string? StartError);

public sealed record ProcessStreamingLine(
    string? Line,
    bool IsFinal,
    int ExitCode,
    string StdErr,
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

    /// <summary>
    /// Runs a process and streams its standard output line by line, ending with one final line that carries the exit
    /// code and stderr. Cancellation and timeout kill the process tree.
    /// </summary>
    public async IAsyncEnumerable<ProcessStreamingLine> RunStreamingAsync(
        string command,
        IReadOnlyList<string> args,
        string? workingDirectory,
        string? stdin,
        IReadOnlyDictionary<string, string>? environment,
        TimeSpan timeout,
        int maxOutputChars,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var channel = Channel.CreateUnbounded<ProcessStreamingLine>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true,
        });
        _ = Task.Run(() => PumpStreamingAsync(command, args, workingDirectory, stdin, environment, timeout, maxOutputChars, channel.Writer, ct), CancellationToken.None);
        await foreach (var item in channel.Reader.ReadAllAsync(ct))
            yield return item;
    }

    private static async Task PumpStreamingAsync(
        string command,
        IReadOnlyList<string> args,
        string? workingDirectory,
        string? stdin,
        IReadOnlyDictionary<string, string>? environment,
        TimeSpan timeout,
        int maxOutputChars,
        ChannelWriter<ProcessStreamingLine> writer,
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
            {
                writer.TryWrite(new ProcessStreamingLine(null, true, -1, string.Empty, false, false, "The process did not start."));
                writer.TryComplete();
                return;
            }
        }
        catch (Exception ex)
        {
            writer.TryWrite(new ProcessStreamingLine(null, true, -1, string.Empty, false, false, ex.Message));
            writer.TryComplete();
            return;
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeout > TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan) timeoutCts.CancelAfter(timeout);

        var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);
        if (stdin is not null)
        {
            try
            {
                await process.StandardInput.WriteAsync(stdin);
                process.StandardInput.Close();
            }
            catch (Exception ex)
            {
                writer.TryWrite(new ProcessStreamingLine(null, true, -1, ex.Message, false, true, null));
                writer.TryComplete();
                try { process.Kill(entireProcessTree: true); } catch { }
                return;
            }
        }

        var timedOut = false;
        var cancelled = false;
        var tooMuchOutput = false;
        var total = 0;

        try
        {
            while (true)
            {
                string? line;
                try
                {
                    line = await process.StandardOutput.ReadLineAsync(timeoutCts.Token);
                }
                catch (OperationCanceledException)
                {
                    if (ct.IsCancellationRequested) cancelled = true;
                    else timedOut = true;
                    break;
                }

                if (line is null) break;
                total += line.Length + 1;
                if (total > maxOutputChars)
                {
                    tooMuchOutput = true;
                    try { process.Kill(entireProcessTree: true); } catch { }
                    break;
                }

                writer.TryWrite(new ProcessStreamingLine(line, false, 0, string.Empty, false, false, null));
            }

            if (!timedOut && !cancelled && !tooMuchOutput)
                await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException)
        {
            if (ct.IsCancellationRequested) cancelled = true;
            else timedOut = true;
            try { process.Kill(entireProcessTree: true); } catch { }
        }
        catch (Exception ex)
        {
            writer.TryWrite(new ProcessStreamingLine(null, true, -1, ex.Message, false, true, null));
            writer.TryComplete();
            return;
        }

        string stderr = string.Empty;
        try { stderr = await stderrTask; } catch { /* cancellation may cut the read short */ }

        var exitCode = timedOut || cancelled || tooMuchOutput ? -1 : process.ExitCode;
        if (tooMuchOutput) stderr = "The runtime produced more output than the configured limit.";
        writer.TryWrite(new ProcessStreamingLine(null, true, exitCode, Truncate(stderr, maxOutputChars), timedOut, cancelled, null));
        writer.TryComplete();
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max] + "\n…(output shortened)";
}
