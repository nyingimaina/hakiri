using System.Text;
using System.Threading.Channels;

namespace Hakiri.Ai.Process;

/// <summary>
/// Shared plumbing for CLI-backed runtimes. Adapters provide arguments and parse their own output; this class
/// owns prompt composition, limits, cancellation, timeouts and error mapping.
/// </summary>
public abstract class ProcessAiRuntime : IAiRuntime
{
    private readonly ProcessRunner _runner;

    protected ProcessAiRuntime(ProcessRuntimeOptions options, ProcessRunner? runner = null)
    {
        Options = options;
        _runner = runner ?? new ProcessRunner();
    }

    protected ProcessRuntimeOptions Options { get; }

    public abstract string Id { get; }

    public virtual AiRuntimeCapabilities Capabilities { get; } = new()
    {
        CanUseTools = false,
        CanEditFiles = false,
        CanRunCommands = false,
        ReportsUsage = false,
    };

    protected abstract IReadOnlyList<string> BuildArgs(AiTask task, string prompt, string workingDirectory);

    protected abstract AiResult Parse(AiTask task, ProcessRunResult result, TimeSpan duration);

    public virtual async Task<AiResult> RunAsync(AiTask task, CancellationToken ct = default)
    {
        var prompt = ComposePrompt(task);
        if (prompt.Length > Options.MaxPromptChars)
            return AiResult.Fail(AiErrorCode.InvalidRequest, $"The prompt is {prompt.Length} characters; the limit is {Options.MaxPromptChars}.");

        var dir = task.WorkingDirectory ?? Options.Environment.GetValueOrDefault("HAKIRI_WORKING_DIR", Directory.GetCurrentDirectory());
        var args = BuildArgs(task, Options.UseStandardInput ? string.Empty : prompt, dir);
        var result = await _runner.RunAsync(
            Options.Command,
            args,
            dir,
            Options.UseStandardInput ? prompt : null,
            Options.Environment,
            task.Timeout,
            Options.MaxOutputChars,
            ct);

        if (result.Cancelled) return AiResult.Fail(AiErrorCode.Cancelled, "The request was cancelled.");
        if (result.TimedOut) return AiResult.Fail(AiErrorCode.Timeout, $"The runtime timed out after {task.Timeout.TotalSeconds:0} seconds.");
        if (result.StartError is not null) return AiResult.Fail(AiErrorCode.Unavailable, $"The runtime could not be started: {result.StartError}");

        try
        {
            return Parse(task, result, result.Duration);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return AiResult.Fail(AiErrorCode.UnsupportedOutput, $"The runtime returned an unexpected response: {ex.Message}");
        }
    }

    public async IAsyncEnumerable<AiEvent> StreamAsync(AiTask task, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var channel = Channel.CreateUnbounded<AiEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true,
        });
        _ = Task.Run(() => PumpStreamAsync(task, channel.Writer, ct), CancellationToken.None);
        await foreach (var item in channel.Reader.ReadAllAsync(ct))
            yield return item;
    }

    private async Task PumpStreamAsync(AiTask task, ChannelWriter<AiEvent> writer, CancellationToken ct)
    {
        var prompt = ComposePrompt(task);
        if (prompt.Length > Options.MaxPromptChars)
        {
            TryWrite(writer, new AiFailed(AiErrorCode.InvalidRequest, $"The prompt is {prompt.Length} characters; the limit is {Options.MaxPromptChars}."));
            writer.TryComplete();
            return;
        }

        var dir = task.WorkingDirectory ?? Options.Environment.GetValueOrDefault("HAKIRI_WORKING_DIR", Directory.GetCurrentDirectory());
        var args = BuildArgs(task, Options.UseStandardInput ? string.Empty : prompt, dir);
        var lines = new List<string>();
        var started = DateTime.UtcNow;

        TryWrite(writer, new AiStarted(Id, task.Model));

        try
        {
            await foreach (var item in _runner.RunStreamingAsync(
                Options.Command,
                args,
                dir,
                Options.UseStandardInput ? prompt : null,
                Options.Environment,
                task.Timeout,
                Options.MaxOutputChars,
                ct))
            {
                if (!item.IsFinal)
                {
                    if (item.Line is { } line)
                    {
                        lines.Add(line);
                        foreach (var aiEvent in EventsFromLine(line))
                            TryWrite(writer, aiEvent);
                    }
                    continue;
                }

                var result = MapFinal(task, item, string.Join('\n', lines), DateTime.UtcNow - started);
                if (result.Success)
                {
                    if (result.Usage != AiUsage.Empty) TryWrite(writer, new AiUsageEvent(result.Usage));
                    TryWrite(writer, new AiCompleted(result));
                }
                else
                {
                    TryWrite(writer, new AiFailed(result.ErrorCode ?? AiErrorCode.ProviderError, result.ErrorMessage ?? "The runtime failed."));
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            TryWrite(writer, new AiFailed(AiErrorCode.Cancelled, "The request was cancelled."));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            TryWrite(writer, new AiFailed(AiErrorCode.ProviderError, ex.Message));
        }
        finally
        {
            writer.TryComplete();
        }
    }

    private AiResult MapFinal(AiTask task, ProcessStreamingLine item, string stdout, TimeSpan duration)
    {
        if (item.StartError is not null) return AiResult.Fail(AiErrorCode.Unavailable, $"The runtime could not be started: {item.StartError}");
        if (item.Cancelled) return AiResult.Fail(AiErrorCode.Cancelled, "The request was cancelled.");
        if (item.TimedOut) return AiResult.Fail(AiErrorCode.Timeout, $"The runtime timed out after {task.Timeout.TotalSeconds:0} seconds.");

        var result = new ProcessRunResult(item.ExitCode, stdout, item.StdErr, duration, item.TimedOut, item.Cancelled, item.StartError);
        try
        {
            return Parse(task, result, duration);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return AiResult.Fail(AiErrorCode.UnsupportedOutput, $"The runtime returned an unexpected response: {ex.Message}");
        }
    }

    private static void TryWrite(ChannelWriter<AiEvent> writer, AiEvent item)
    {
        try { writer.TryWrite(item); }
        catch (ChannelClosedException) { /* the consumer stopped listening */ }
    }

    /// <summary>Turn one streamed output line into live events. The final result still comes from <see cref="Parse"/>.</summary>
    public virtual IEnumerable<AiEvent> EventsFromLine(string line) => [];

    protected virtual string ComposePrompt(AiTask task)
    {
        var system = AiPromptBuilder.BuildSystemPrompt(task);
        var user = AiPromptBuilder.BuildUserText(task);
        return string.IsNullOrWhiteSpace(user) ? system : system + "\n\n" + user;
    }

    protected static AiResult Failed(ProcessRunResult result) =>
        AiResult.Fail(AiErrorCode.ProviderError,
            string.IsNullOrWhiteSpace(result.StdErr)
                ? $"The runtime exited with code {result.ExitCode}."
                : $"The runtime exited with code {result.ExitCode}: {result.StdErr.Trim()}");
}
