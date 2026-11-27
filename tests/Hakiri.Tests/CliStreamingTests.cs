using Hakiri.Ai;
using Hakiri.Ai.ClaudeCode;
using Hakiri.Ai.Codex;
using Hakiri.Ai.Gemini;
using Hakiri.Ai.OpenCode;
using Hakiri.Ai.Process;

namespace Hakiri.Tests;

public class CliStreamingTests
{
    [Fact]
    public async Task ProcessRunner_StreamsLinesAndReportsTheFinalExit()
    {
        var (shell, args, script) = Script("echo one", "echo two");
        try
        {
            var items = new List<ProcessStreamingLine>();
            await foreach (var item in new ProcessRunner().RunStreamingAsync(
                shell, args, null, null, null, TimeSpan.FromSeconds(20), 100_000))
                items.Add(item);

            Assert.Equal(["one", "two"], items.Where(i => !i.IsFinal).Select(i => i.Line));
            var final = items.Last();
            Assert.True(final.IsFinal);
            Assert.Equal(0, final.ExitCode);
        }
        finally { File.Delete(script); }
    }

    [Fact]
    public async Task ProcessRuntime_StreamsLineEventsThenUsageAndCompletion()
    {
        var (shell, args, script) = Script("echo one", "echo two");
        try
        {
            var runtime = new EchoRuntime(new ProcessRuntimeOptions { Command = shell, Args = args });
            var events = new List<AiEvent>();
            await foreach (var item in runtime.StreamAsync(new AiTask { SystemPrompt = "test" }))
                events.Add(item);

            Assert.Contains(events, e => e is AiStarted);
            Assert.Equal(["one", "two"], events.OfType<AiTextDelta>().Select(e => e.Text));
            Assert.Contains(events, e => e is AiUsageEvent { Usage.InputTokens: 1, Usage.OutputTokens: 2 });
            Assert.Contains(events, e => e is AiCompleted);
        }
        finally { File.Delete(script); }
    }

    [Fact]
    public void Claude_StreamEvents_CoverTextThinkingAndTools()
    {
        var runtime = new ClaudeCodeRuntime(new ProcessRuntimeOptions { Command = "claude" });
        const string line = """
            {"type":"assistant","message":{"content":[{"type":"text","text":"hi"},{"type":"thinking","thinking":"hmm"},{"type":"tool_use","id":"t1","name":"read","input":{"path":"a"}}]}}
            """;

        var events = runtime.EventsFromLine(line).ToList();

        Assert.Contains(events, e => e is AiTextDelta { Text: "hi" });
        Assert.Contains(events, e => e is AiThinking { Text: "hmm" });
        Assert.Contains(events, e => e is AiToolStarted { Id: "t1", Name: "read" });
    }

    [Fact]
    public void OpenCode_StreamEvents_CoverTextAndReasoning()
    {
        var runtime = new OpenCodeRuntime(new ProcessRuntimeOptions { Command = "opencode" });

        Assert.Contains(runtime.EventsFromLine("""{"type":"text","part":{"text":"hi"}}"""), e => e is AiTextDelta { Text: "hi" });
        Assert.Contains(runtime.EventsFromLine("""{"type":"reasoning","part":{"text":"hmm"}}"""), e => e is AiThinking { Text: "hmm" });
    }

    [Fact]
    public void Codex_StreamEvents_CoverAgentMessage()
    {
        var runtime = new CodexRuntime(new ProcessRuntimeOptions { Command = "codex" });

        var events = runtime.EventsFromLine("""{"type":"item.completed","item":{"type":"agent_message","text":"hi"}}""");

        Assert.Contains(events, e => e is AiTextDelta { Text: "hi" });
    }

    [Fact]
    public void Gemini_StreamEvents_CoverText()
    {
        var runtime = new GeminiRuntime(new ProcessRuntimeOptions { Command = "gemini" });

        var events = runtime.EventsFromLine("""{"type":"text","text":"hi"}""");

        Assert.Contains(events, e => e is AiTextDelta { Text: "hi" });
    }

    [Fact]
    public void Gemini_ParsesStreamJsonLines()
    {
        const string output =
            "{\"type\":\"step_start\"}\n" +
            "{\"type\":\"text\",\"text\":\"hello\"}\n" +
            "{\"type\":\"result\",\"response\":\"hello\",\"stats\":{\"input_tokens\":2,\"output_tokens\":3}}\n";

        var result = GeminiRuntime.ParseOutput(output, 0, TimeSpan.FromSeconds(1), AiResponseFormat.Text);

        Assert.Equal("hello", result.Text);
        Assert.Equal(2, result.Usage.InputTokens);
        Assert.Equal(3, result.Usage.OutputTokens);
    }

    private static (string Shell, string[] Args, string Script) Script(params string[] lines)
    {
        var windows = OperatingSystem.IsWindows();
        var path = Path.Combine(Path.GetTempPath(), "hakiri-stream-" + Guid.NewGuid().ToString("N") + (windows ? ".cmd" : ".sh"));
        File.WriteAllText(path, windows ? "@echo off\r\n" + string.Join("\r\n", lines) + "\r\n" : "#!/bin/sh\n" + string.Join("\n", lines) + "\n");
        return windows
            ? ("cmd.exe", ["/c", path], path)
            : ("/bin/sh", [path], path);
    }

    private sealed class EchoRuntime(ProcessRuntimeOptions options) : ProcessAiRuntime(options)
    {
        public override string Id => "echo";
        public override AiRuntimeCapabilities Capabilities { get; } = new() { CanStream = true, ReportsUsage = true };

        protected override IReadOnlyList<string> BuildArgs(AiTask task, string prompt, string workingDirectory) => Options.Args;

        public override IEnumerable<AiEvent> EventsFromLine(string line) => [new AiTextDelta(line)];

        protected override AiResult Parse(AiTask task, ProcessRunResult result, TimeSpan duration) =>
            AiResult.Ok(result.StdOut.Trim(), new AiUsage(1, 2));
    }

}
