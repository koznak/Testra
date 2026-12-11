using System.Diagnostics;
using System.Text.Json;

namespace Testra.App.Avalonia.Services;

/// <summary>Optional startup milestones for the local benchmark harness.</summary>
internal static class StartupTrace
{
    private static readonly long Started = Stopwatch.GetTimestamp();
    private static readonly string? Destination = Environment.GetEnvironmentVariable("TESTRA_STARTUP_TRACE");
    private static readonly object Gate = new();

    public static void Mark(string stage)
    {
        if (string.IsNullOrWhiteSpace(Destination))
        {
            return;
        }

        lock (Gate)
        {
            try
            {
                var measurement = new { stage, elapsedMs = Stopwatch.GetElapsedTime(Started).TotalMilliseconds };
                File.AppendAllText(Destination, JsonSerializer.Serialize(measurement) + Environment.NewLine);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // Measuring startup must never prevent startup.
            }
        }
    }
}
