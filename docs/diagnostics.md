# Diagnostics

Hakiri provides a redacted transcript model. It is optional; a consumer can ignore it.

## Transcript

```csharp
var redactor = new AiRedactor(["my-secret-value"]);
var recorder = new AiTranscriptRecorder(redactor);
var transcript = recorder.Record(task, "claude-code", result);
var text = AiTranscriptRenderer.Render(transcript);
```

The transcript contains:

- id, timestamp, runtime, model
- redacted system prompt
- redacted messages
- evidence labels, trust, source and a short redacted preview
- redacted output
- error code/message
- usage and cost
- duration

It never contains the original secret values, provider tokens or raw `.env` contents.

## Usage summary

```csharp
var summary = AiUsageSummary.From(transcripts.Select(t => t.Usage));
Console.WriteLine($"{summary.Calls} calls, {summary.TotalTokens} tokens, ${summary.CostUsd}");
```

`null` means the runtime did not report a value. It never means zero.

## Storage guidance

- Store transcripts only after redaction.
- Use a bounded retention, for example 90 days.
- Make transcripts company/project scoped in a multi-tenant app.
- Do not store provider tokens.
- Do not put transcripts in a public diagnostics bundle without a final redaction pass.

## Rendering

`AiTranscriptRenderer.Render` produces a plain-text document suitable for:

- a “Technical View” panel;
- a support ticket;
- a downloaded diagnostics file.

It is not a UI component. The consumer decides how to present it.
