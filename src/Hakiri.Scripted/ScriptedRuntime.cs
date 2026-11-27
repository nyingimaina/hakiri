namespace Hakiri.Ai.Scripted;

public sealed record ScriptedTurn(AiResult Result, IReadOnlyList<AiEvent>? Events = null);

/// <summary>
/// Deterministic runtime for tests and demos. It replays prepared results and never touches the network.
/// </summary>
public sealed class ScriptedRuntime : IAiRuntime
{
    public const string RuntimeId = "scripted";

    private readonly Queue<ScriptedTurn> _turns;

    public ScriptedRuntime(IEnumerable<ScriptedTurn> turns) => _turns = new Queue<ScriptedTurn>(turns);

    public ScriptedRuntime(IEnumerable<AiResult> results)
        : this(results.Select(r => new ScriptedTurn(r)))
    {
    }

    public string Id => RuntimeId;

    public AiRuntimeCapabilities Capabilities { get; } = new()
    {
        CanStream = true,
        SupportsJsonSchema = true,
        ReportsUsage = true,
        ListsModels = true,
        IsLocalOnly = true,
    };

    public Task<AiResult> RunAsync(AiTask task, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Next().Result);
    }

    public async IAsyncEnumerable<AiEvent> StreamAsync(AiTask task, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        await Task.CompletedTask;
        var turn = Next();
        yield return new AiStarted(Id, task.Model);
        if (turn.Events is { Count: > 0 })
            foreach (var item in turn.Events)
                yield return item;
        else if (!string.IsNullOrEmpty(turn.Result.Text))
            yield return new AiTextDelta(turn.Result.Text);
        yield return new AiCompleted(turn.Result);
    }

    private ScriptedTurn Next() => _turns.Count > 0
        ? _turns.Dequeue()
        : new ScriptedTurn(AiResult.Fail(AiErrorCode.Unavailable, "The scripted runtime has no more prepared turns."));

    public static AiRuntimeDescriptor Descriptor(IEnumerable<ScriptedTurn> turns)
    {
        var queue = turns.ToList();
        return new AiRuntimeDescriptor(
            RuntimeId,
            "Scripted",
            "Replays prepared results. Used for tests and demos.",
            new AiRuntimeCapabilities
            {
                CanStream = true,
                SupportsJsonSchema = true,
                ReportsUsage = true,
                ListsModels = true,
                IsLocalOnly = true,
            },
            _ => new ScriptedRuntime(queue),
            (_, _) => Task.FromResult(new AiRuntimeProbe(true, "Scripted runtime is always available.")),
            (_, _) => Task.FromResult<IReadOnlyList<string>>(["scripted"]));
    }

    public static AiRuntimeDescriptor Descriptor(IEnumerable<AiResult> results) =>
        Descriptor(results.Select(r => new ScriptedTurn(r)));

    public static AiRuntimeDescriptor ThatAnswers(string text) =>
        Descriptor([AiResult.Ok(text)]);
}
