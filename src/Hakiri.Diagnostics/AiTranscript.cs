namespace Hakiri.Ai.Diagnostics;

public sealed record AiTranscriptMessage(string Role, string Content);

public sealed record AiTranscriptEvidence(string Label, string Trust, string? Source, string? Hash, string Preview);

public sealed record AiTranscript(
    string Id,
    DateTimeOffset CreatedAt,
    string RuntimeId,
    string? Model,
    string SystemPrompt,
    IReadOnlyList<AiTranscriptMessage> Messages,
    IReadOnlyList<AiTranscriptEvidence> Evidence,
    string? Output,
    AiErrorCode? ErrorCode,
    string? ErrorMessage,
    AiUsage Usage,
    TimeSpan Duration)
{
    public bool Success => ErrorCode is null;
}

/// <summary>Creates redacted transcripts. A transcript may be stored, attached to a ticket or shown in Technical View.</summary>
public sealed class AiTranscriptRecorder(IAiRedactor redactor)
{
    private const int MaxPreview = 2_000;

    public AiTranscript Record(AiTask task, string runtimeId, AiResult result) => new(
        Guid.NewGuid().ToString("N"),
        DateTimeOffset.UtcNow,
        runtimeId,
        task.Model,
        redactor.Redact(task.SystemPrompt),
        task.Messages.Select(m => new AiTranscriptMessage(m.Role.ToString(), redactor.Redact(m.Content))).ToList(),
        task.Evidence.Select(e => new AiTranscriptEvidence(
            e.Label,
            e.Trust.ToString(),
            e.Source,
            e.Hash,
            redactor.Redact(Preview(e.Content)))).ToList(),
        redactor.Redact(result.Text),
        result.ErrorCode,
        redactor.Redact(result.ErrorMessage),
        result.Usage,
        result.Duration);

    private static string Preview(string text) =>
        text.Length <= MaxPreview ? text : text[..MaxPreview] + "\n…(preview shortened)";
}

public sealed record AiUsageSummary(
    int Calls,
    int? InputTokens,
    int? OutputTokens,
    int? TotalTokens,
    double? CostUsd)
{
    public static AiUsageSummary From(IEnumerable<AiUsage> usage)
    {
        var all = usage.ToList();
        var combined = all.Aggregate(AiUsage.Empty, (current, item) => current.Add(item));
        return new AiUsageSummary(all.Count, combined.InputTokens, combined.OutputTokens, combined.TotalTokens, combined.CostUsd);
    }
}

public static class AiTranscriptRenderer
{
    public static string Render(AiTranscript transcript)
    {
        var lines = new List<string>
        {
            $"Transcript {transcript.Id}",
            $"Created: {transcript.CreatedAt:u}",
            $"Runtime: {transcript.RuntimeId}",
            $"Model: {transcript.Model ?? "(default)"}",
            $"Duration: {transcript.Duration.TotalSeconds:0.0}s",
            $"Tokens: {transcript.Usage.InputTokens?.ToString() ?? "?"} in / {transcript.Usage.OutputTokens?.ToString() ?? "?"} out",
            $"Cost: {(transcript.Usage.CostUsd is { } cost ? $"${cost:0.0000}" : "not reported")}",
            "",
            "── System ──",
            transcript.SystemPrompt,
            "",
        };

        if (transcript.Evidence.Count > 0)
        {
            lines.Add("── Evidence ──");
            foreach (var evidence in transcript.Evidence)
            {
                lines.Add($"[{evidence.Trust}] {evidence.Label}" + (evidence.Source is null ? "" : $" ({evidence.Source})"));
                lines.Add(evidence.Preview);
                lines.Add("");
            }
        }

        lines.Add("── Messages ──");
        foreach (var message in transcript.Messages)
        {
            lines.Add($"[{message.Role}]");
            lines.Add(message.Content);
            lines.Add("");
        }

        lines.Add("── Result ──");
        if (transcript.ErrorCode is { } code) lines.Add($"FAILED {code}: {transcript.ErrorMessage}");
        else lines.Add(transcript.Output ?? "(no text)");
        return string.Join('\n', lines);
    }
}
