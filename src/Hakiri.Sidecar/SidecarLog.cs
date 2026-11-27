namespace Hakiri.Sidecar;

/// <summary>stderr-only logging. No protocol message ever goes here, and no secret should ever be passed in.</summary>
internal static class SidecarLog
{
    private static readonly string[] Order = ["trace", "debug", "info", "warn", "error"];
    private static string _level = "info";

    public static string Level
    {
        get => _level;
        set => _level = Order.Contains(value, StringComparer.OrdinalIgnoreCase) ? value.ToLowerInvariant() : "info";
    }

    public static void Trace(string message) => Write("trace", message);
    public static void Debug(string message) => Write("debug", message);
    public static void Info(string message) => Write("info", message);
    public static void Warn(string message) => Write("warn", message);
    public static void Error(string message) => Write("error", message);
    public static void Error(Exception ex, string message) => Write("error", $"{message}: {ex.Message}");

    private static void Write(string level, string message)
    {
        if (Array.IndexOf(Order, level) < Array.IndexOf(Order, _level)) return;
        Console.Error.WriteLine($"{DateTimeOffset.UtcNow:O} {level} {message}");
    }
}
