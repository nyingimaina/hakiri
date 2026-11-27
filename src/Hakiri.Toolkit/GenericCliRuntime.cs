using Hakiri.Ai;
using Hakiri.Ai.Process;

namespace Hakiri.Toolkit;

/// <summary>
/// A thin CLI adapter for tools whose output is plain text. It gives Codex, Gemini and similar programs a working
/// baseline; a dedicated adapter can replace it later without changing the catalog contract.
/// </summary>
internal sealed class GenericCliRuntime : ProcessAiRuntime
{
    private readonly string _id;

    public GenericCliRuntime(string id, ProcessRuntimeOptions options) : base(options) => _id = id;

    public override string Id => _id;

    public override AiRuntimeCapabilities Capabilities { get; } = new()
    {
        CanUseTools = true,
        CanEditFiles = false,
        CanRunCommands = false,
    };

    protected override IReadOnlyList<string> BuildArgs(AiTask task, string prompt, string workingDirectory) =>
        Options.Args
            .Select(a => a.Replace("{prompt}", prompt, StringComparison.Ordinal)
                          .Replace("{dir}", workingDirectory, StringComparison.Ordinal))
            .ToList();

    protected override AiResult Parse(AiTask task, ProcessRunResult result, TimeSpan duration) =>
        result.ExitCode == 0
            ? new AiResult { Success = true, Text = result.StdOut.Trim(), Duration = duration }
            : Failed(result) with { Duration = duration };
}
