using System.Net;
using System.Text;
using System.Text.Json;
using Hakiri.Ai;
using Hakiri.Ai.OpenAiCompatible;
using Hakiri.Sidecar;
using Hakiri.Toolkit;

namespace Hakiri.Tests;

// Consumers must be able to ask what they can pick before sending a task.
public class ModelListingTests
{
    private sealed class Stub(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public Uri? Seen { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });
        }
    }

    [Fact]
    public async Task Provider_ReadsTheModelsEndpoint_SortedAndDeduplicated()
    {
        var stub = new Stub(HttpStatusCode.OK, """{"data":[{"id":"gpt-b"},{"id":"gpt-a"},{"id":"gpt-a"}]}""");
        var runtime = new OpenAiCompatibleRuntime(
            new OpenAiCompatibleOptions { BaseUrl = "https://api.test/v1", ApiKey = "secret" },
            new HttpClient(stub));

        var models = await runtime.ListModelsAsync();

        Assert.Equal(["gpt-a", "gpt-b"], models);
        Assert.Equal("https://api.test/v1/models", stub.Seen!.ToString());
        Assert.True(runtime.Capabilities.ListsModels);
    }

    [Fact]
    public async Task Provider_Refusal_IsAPlainAiException()
    {
        var runtime = new OpenAiCompatibleRuntime(
            new OpenAiCompatibleOptions { BaseUrl = "https://api.test/v1", ApiKey = "secret" },
            new HttpClient(new Stub(HttpStatusCode.Unauthorized, "{}")));

        var error = await Assert.ThrowsAsync<AiException>(() => runtime.ListModelsAsync());

        Assert.Equal(AiErrorCode.Unauthorized, error.Code);
        Assert.DoesNotContain("secret", error.Message);
    }

    [Fact]
    public async Task Listing_ReportsEveryTool_AndKeepsOneFailureFromSpoilingTheRest()
    {
        var setup = new HakiriSetupResult(
            Tools:
            [
                Status("openai-compatible", "OpenAI-compatible API", found: true,
                    list: (_, _) => Task.FromResult<IReadOnlyList<string>>(["gpt-a", "gpt-b"])),
                Status("ollama", "Ollama", found: true, list: (_, _) => throw new AiException(AiErrorCode.Unavailable, "Ollama is not running.")),
                Status("claude-code", "Claude Code", found: false, list: null),
            ],
            Selected: null,
            Client: null,
            NextSteps: [],
            Summary: "test");
        var output = new StringWriter { NewLine = "\n" };

        await ModelListing.WriteAsync(new SidecarOptions(), output, (_, _) => Task.FromResult(setup));

        using var document = JsonDocument.Parse(output.ToString());
        var tools = document.RootElement.GetProperty("tools");
        Assert.Equal(3, tools.GetArrayLength());
        Assert.Equal("gpt-a", tools[0].GetProperty("models")[0].GetString());
        Assert.Equal("Ollama is not running.", tools[1].GetProperty("error").GetString());
        Assert.False(tools[2].GetProperty("listsModels").GetBoolean());
        Assert.Matches(@"^\d+\.\d+\.\d+", document.RootElement.GetProperty("version").GetString()!);
    }

    [Fact]
    public void Catalog_WiresModelListing_WhereTheToolSupportsIt()
    {
        Assert.NotNull(ToolCatalog.Find("opencode")!.ListModels);
        Assert.NotNull(ToolCatalog.Find("openai-compatible")!.ListModels);
        Assert.NotNull(ToolCatalog.Find("ollama")!.ListModels);
        Assert.Null(ToolCatalog.Find("claude-code")!.ListModels);
    }

    private static ToolStatus Status(string id, string title, bool found,
        Func<AiRuntimeOptions, CancellationToken, Task<IReadOnlyList<string>>>? list) =>
        new(new ToolDescriptor { Id = id, Title = title, Summary = "test", ListModels = list },
            found, found ? "command" : null, null,
            found ? ToolAuthState.SignedIn : ToolAuthState.Unknown, "test", []);
}
