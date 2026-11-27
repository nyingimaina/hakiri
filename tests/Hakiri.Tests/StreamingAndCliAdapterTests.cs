using System.Net;
using System.Text;
using Hakiri.Ai;
using Hakiri.Ai.Codex;
using Hakiri.Ai.Gemini;
using Hakiri.Ai.OpenAiCompatible;

namespace Hakiri.Tests;

public class StreamingAndCliAdapterTests
{
    [Fact]
    public void Codex_ParsesAgentMessageAndUsage()
    {
        const string output =
            "{\"type\":\"item.completed\",\"item\":{\"type\":\"agent_message\",\"text\":\"hello\"}}\n" +
            "{\"usage\":{\"input_tokens\":3,\"output_tokens\":4}}\n";

        var result = CodexRuntime.ParseOutput(output, 0, TimeSpan.FromSeconds(1), AiResponseFormat.Text);

        Assert.True(result.Success);
        Assert.Equal("hello", result.Text);
        Assert.Equal(3, result.Usage.InputTokens);
        Assert.Equal(4, result.Usage.OutputTokens);
    }

    [Fact]
    public void Codex_NonZeroExit_IsAFailure()
    {
        var result = CodexRuntime.ParseOutput("boom", 2, TimeSpan.FromSeconds(1), AiResponseFormat.Text);

        Assert.False(result.Success);
        Assert.Equal(AiErrorCode.ProviderError, result.ErrorCode);
    }

    [Fact]
    public void Gemini_ParsesResponseAndUsage()
    {
        const string output = "{\"response\":\"hello\",\"stats\":{\"input_tokens\":2,\"output_tokens\":3}}";

        var result = GeminiRuntime.ParseOutput(output, 0, TimeSpan.FromSeconds(1), AiResponseFormat.Text);

        Assert.True(result.Success);
        Assert.Equal("hello", result.Text);
        Assert.Equal(2, result.Usage.InputTokens);
        Assert.Equal(3, result.Usage.OutputTokens);
    }

    [Fact]
    public async Task OpenAiCompatible_StreamsTextDeltasAndUsage()
    {
        const string sse =
            "data: {\"model\":\"test-model\",\"choices\":[{\"delta\":{\"content\":\"Hel\"}}]}\n\n" +
            "data: {\"choices\":[{\"delta\":{\"content\":\"lo\"}}]}\n\n" +
            "data: {\"choices\":[],\"usage\":{\"prompt_tokens\":1,\"completion_tokens\":2}}\n\n" +
            "data: [DONE]\n\n";

        var http = new HttpClient(new SseHandler(sse));
        var runtime = new OpenAiCompatibleRuntime(new OpenAiCompatibleOptions
        {
            ApiKey = "test",
            Model = "test-model",
        }, http);

        var events = new List<AiEvent>();
        await foreach (var item in runtime.StreamAsync(new AiTask
        {
            SystemPrompt = "system",
            Messages = [new AiMessage(AiRole.User, "hi")],
        }))
            events.Add(item);

        Assert.Contains(events, e => e is AiStarted);
        Assert.Equal(["Hel", "lo"], events.OfType<AiTextDelta>().Select(e => e.Text));
        Assert.Contains(events, e => e is AiUsageEvent { Usage.InputTokens: 1, Usage.OutputTokens: 2 });

        var completed = Assert.Single(events.OfType<AiCompleted>());
        Assert.Equal("Hello", completed.Result.Text);
        Assert.Equal("test-model", Assert.Single(completed.Result.Models));
    }

    [Fact]
    public void OpenAiCompatible_StreamingRequestAsksForUsage()
    {
        var runtime = new OpenAiCompatibleRuntime(new OpenAiCompatibleOptions { ApiKey = "k", Model = "m" });
        var body = runtime.BuildBody(new AiTask { SystemPrompt = "s" }, stream: true);

        Assert.Contains("\"stream\":true", body);
        Assert.Contains("include_usage", body);
    }

    private sealed class SseHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "text/event-stream"),
            });
    }
}
