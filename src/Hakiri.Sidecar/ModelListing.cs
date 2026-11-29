using System.Text.Json;
using Hakiri.Ai;
using Hakiri.Toolkit;

namespace Hakiri.Sidecar;

/// <summary>
/// Lists the models each available tool can run, so a consumer can pick one with <c>--model</c>. One JSON object
/// goes to stdout; a tool that cannot answer carries an error beside its empty list instead of failing the run.
/// </summary>
public static class ModelListing
{
    public static async Task<int> WriteAsync(
        SidecarOptions options,
        TextWriter output,
        Func<HakiriSetupOptions, CancellationToken, Task<HakiriSetupResult>>? setupFactory = null,
        CancellationToken ct = default)
    {
        var setup = await (setupFactory ?? HakiriBootstrap.SetupAsync)(
            new HakiriSetupOptions
            {
                ConfigPath = options.ConfigPath,
                Model = options.Model,
                PreferLocal = options.PreferLocal,
            }, ct);

        var tools = new List<object>();
        foreach (var status in setup.Tools)
        {
            var tool = status.Descriptor;
            var canList = tool.ListModels is not null;
            IReadOnlyList<string> models = [];
            string? error = null;

            // Only ask a tool that is actually present: a provider with no key would answer 401, which is noise.
            if (canList && status.Found)
            {
                try
                {
                    models = await tool.ListModels!(new AiRuntimeOptions { Model = options.Model }, ct);
                }
                catch (AiException ex)
                {
                    error = ex.Message;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    error = "The tool could not be reached. Check that it is running and the base URL is right.";
                }
            }

            tools.Add(new
            {
                id = tool.Id,
                title = tool.Title,
                found = status.Found,
                ready = status.Ready,
                listsModels = canList,
                models,
                error,
            });
        }

        await output.WriteLineAsync(JsonSerializer.Serialize(new
        {
            version = SidecarOptions.Version,
            model = options.Model,
            tools,
        }));
        return 0;
    }
}
