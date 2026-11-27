namespace Hakiri.Ai.Process;

public sealed record ProcessRuntimeOptions
{
    public required string Command { get; init; }
    /// <summary>Arguments template. <c>{prompt}</c> is replaced with the composed prompt; <c>{dir}</c> with the working directory.</summary>
    public IReadOnlyList<string> Args { get; init; } = [];
    public bool UseStandardInput { get; init; }
    public int MaxPromptChars { get; init; } = 120_000;
    public int MaxOutputChars { get; init; } = 2_000_000;
    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();
}
