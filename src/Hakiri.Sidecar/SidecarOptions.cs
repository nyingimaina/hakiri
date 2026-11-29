using System.Reflection;

namespace Hakiri.Sidecar;

public sealed record SidecarOptions
{
    public string? ConfigPath { get; init; }
    public string? Model { get; init; }
    public bool PreferLocal { get; init; }
    public int MaxConcurrentPerTool { get; init; } = 1;
    public string LogLevel { get; init; } = "info";
    public bool ShowHelp { get; init; }
    public bool ShowVersion { get; init; }
    public bool ShowModels { get; init; }

    /// <summary>The package version, so a consumer can log what it is talking to.</summary>
    public static string Version =>
        typeof(SidecarOptions).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            .Split('+')[0] ?? "0.0.0";

    public static SidecarOptions Parse(string[] args)
    {
        var options = new SidecarOptions();
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--config":
                    options = options with { ConfigPath = Next(args, ref i) };
                    break;
                case "--model":
                    options = options with { Model = Next(args, ref i) };
                    break;
                case "--prefer-local":
                    options = options with { PreferLocal = true };
                    break;
                case "--max-concurrent":
                    options = options with
                    {
                        MaxConcurrentPerTool = int.TryParse(Next(args, ref i), out var max) && max > 0 ? max : 1,
                    };
                    break;
                case "--log-level":
                    options = options with { LogLevel = Next(args, ref i) ?? "info" };
                    break;
                case "--help" or "-h" or "/?":
                    options = options with { ShowHelp = true };
                    break;
                case "--version":
                    options = options with { ShowVersion = true };
                    break;
                case "--models":
                    options = options with { ShowModels = true };
                    break;
                case "--stdio":
                    break;
                default:
                    SidecarLog.Warn($"Unknown argument '{arg}'. Use --help for the supported arguments.");
                    break;
            }
        }
        return options;
    }

    public static string Help => """
        hakiri --stdio

        A JSON-RPC 2.0 sidecar for the Hakiri toolkit.

        Options:
          --stdio                 Use stdin/stdout (the default; accepted for clarity)
          --config <path>         Path to hakiri.json
          --model <name>          Default model
          --prefer-local          Prefer a local model when available
          --max-concurrent <n>    Maximum concurrent requests per tool (default 1)
          --log-level <level>     trace, debug, info, warn, error (default info)
          --models                List the models each available tool offers, as JSON, then exit
          --version               Print the version, then exit
          --help                  Show this help

        Protocol: JSON-RPC 2.0, one JSON object per line.
        stdout is protocol only; all logs go to stderr.
        """;

    private static string? Next(string[] args, ref int index)
    {
        if (index + 1 >= args.Length) return null;
        return args[++index];
    }
}
