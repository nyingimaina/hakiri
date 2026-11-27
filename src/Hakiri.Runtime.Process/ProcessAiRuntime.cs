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
        yield return new AiStarted(Id, task.Model);
        var result = await RunAsync(task, ct);
        if (result.Success && !string.IsNullOrEmpty(result.Text))
            yield return new AiTextDelta(result.Text);
        yield return result.Success
            ? new AiCompleted(result)
            : new AiFailed(result.ErrorCode ?? AiErrorCode.Unknown, result.ErrorMessage ?? "The runtime failed.");
    }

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
