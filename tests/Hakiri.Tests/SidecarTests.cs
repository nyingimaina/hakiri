using System.Text.Json;
using Hakiri.Ai;
using Hakiri.Ai.Scripted;
using Hakiri.Sidecar;
using Hakiri.Toolkit;

namespace Hakiri.Tests;

public class SidecarTests
{
    private static async Task<string[]> RunAsync(
        string input,
        Func<HakiriSetupOptions, CancellationToken, Task<HakiriSetupResult>>? setup = null)
    {
        var reader = new StringReader(input);
        var writer = new StringWriter { NewLine = "\n" };
        var server = new SidecarServer(reader, writer, new SidecarOptions(), setup);
        await server.RunAsync();
        return writer.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    private static JsonDocument Line(string[] lines, string idContains)
    {
        var line = lines.FirstOrDefault(l => l.Contains($"\"id\":\"{idContains}\"", StringComparison.Ordinal))
                   ?? throw new InvalidOperationException($"No response for id {idContains}. Output: {string.Join("\n", lines)}");
        return JsonDocument.Parse(line);
    }

    private static Func<HakiriSetupOptions, CancellationToken, Task<HakiriSetupResult>> ScriptedSetup(string text) =>
        (_, _) =>
        {
            var tool = new ToolDescriptor
            {
                Id = "scripted",
                Title = "Scripted",
                Summary = "A test runtime.",
                Create = _ => new ScriptedRuntime([AiResult.Ok(text)]),
            };
            var status = new ToolStatus(tool, true, "scripted", "1.0", ToolAuthState.SignedIn, "ready", []);
            var client = new HakiriClient(new ScriptedRuntime([AiResult.Ok(text)]), status);
            return Task.FromResult(new HakiriSetupResult([status], status, client, [], "ready"));
        };

    [Fact]
    public async Task Hello_ReturnsProtocolVersionAndCapabilities()
    {
        var lines = await RunAsync("""
            {"jsonrpc":"2.0","id":"1","method":"hello","params":{}}
            {"jsonrpc":"2.0","id":"2","method":"shutdown","params":{}}
            """);

        using var doc = Line(lines, "1");
        var result = doc.RootElement.GetProperty("result");
        Assert.Equal(SidecarProtocol.Version, result.GetProperty("protocolVersion").GetString());
        Assert.Contains("stdin-stdio", result.GetProperty("capabilities").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(SidecarProtocol.Methods.Count, result.GetProperty("methods").GetArrayLength());
    }

    [Fact]
    public async Task Ping_ReturnsPong()
    {
        var lines = await RunAsync("""
            {"jsonrpc":"2.0","id":"1","method":"ping","params":{}}
            {"jsonrpc":"2.0","id":"2","method":"shutdown","params":{}}
            """);

        using var doc = Line(lines, "1");
        Assert.True(doc.RootElement.GetProperty("result").GetProperty("pong").GetBoolean());
    }

    [Fact]
    public async Task UnknownMethod_ReturnsMethodNotFound()
    {
        var lines = await RunAsync("""
            {"jsonrpc":"2.0","id":"1","method":"nope","params":{}}
            {"jsonrpc":"2.0","id":"2","method":"shutdown","params":{}}
            """);

        using var doc = Line(lines, "1");
        Assert.Equal(-32601, doc.RootElement.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task MalformedLine_ReturnsParseError()
    {
        var lines = await RunAsync("""
            not json
            {"jsonrpc":"2.0","id":"2","method":"shutdown","params":{}}
            """);

        using var doc = JsonDocument.Parse(lines[0]);
        Assert.Equal(-32700, doc.RootElement.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task Ask_NonStreaming_ReturnsTheResult()
    {
        var lines = await RunAsync("""
            {"jsonrpc":"2.0","id":"1","method":"ask","params":{"prompt":"hi","stream":false}}
            {"jsonrpc":"2.0","id":"2","method":"shutdown","params":{}}
            """, ScriptedSetup("hello"));

        using var doc = Line(lines, "1");
        Assert.Equal("hello", doc.RootElement.GetProperty("result").GetProperty("text").GetString());
        Assert.True(doc.RootElement.GetProperty("result").TryGetProperty("durationMs", out _));
    }

    [Fact]
    public async Task Ask_Streaming_EmitsTextAndCompletedEvents()
    {
        var lines = await RunAsync("""
            {"jsonrpc":"2.0","id":"1","method":"ask","params":{"prompt":"hi","stream":true}}
            {"jsonrpc":"2.0","id":"2","method":"shutdown","params":{}}
            """, ScriptedSetup("hello"));

        var events = lines.Select(l => JsonDocument.Parse(l)).ToList();
        try
        {
            Assert.Contains(events, d => d.RootElement.TryGetProperty("method", out var m)
                && m.GetString() == "event"
                && d.RootElement.GetProperty("params").GetProperty("event").GetString() == "text");
            Assert.Contains(events, d => d.RootElement.TryGetProperty("method", out var m)
                && m.GetString() == "event"
                && d.RootElement.GetProperty("params").GetProperty("event").GetString() == "completed");
            using var response = Line(lines, "1");
            Assert.Equal("hello", response.RootElement.GetProperty("result").GetProperty("text").GetString());
        }
        finally
        {
            foreach (var doc in events) doc.Dispose();
        }
    }

    [Fact]
    public void ProtocolDocument_ListsEveryMethodEventAndVersion()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "docs", "sidecar-protocol.md")))
            dir = dir.Parent;
        Assert.NotNull(dir);

        var text = File.ReadAllText(Path.Combine(dir!.FullName, "docs", "sidecar-protocol.md"));

        Assert.Contains($"`{SidecarProtocol.Version}`", text);
        foreach (var method in SidecarProtocol.Methods) Assert.Contains($"`{method}`", text);
        foreach (var evt in SidecarProtocol.Events) Assert.Contains($"`{evt}`", text);
        Assert.Contains("JSON-RPC 2.0", text);
        Assert.Contains("stdout", text);
        Assert.Contains("stderr", text);
    }
}
