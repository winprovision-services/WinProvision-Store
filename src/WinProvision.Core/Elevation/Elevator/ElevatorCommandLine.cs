// Comportamento adaptado de UniGetUI (MIT) — Copyright (c) 2025 Martí Climent. Ver THIRD-PARTY-NOTICES.md (BLOCO-46).
using System.Globalization;

namespace WinProvision.Core.Elevation;

/// <summary>Argument vectors understood by the WinProvision Elevator (downstream of gsudo, MIT).</summary>
public static class ElevatorCommandLine
{
    /// <summary>Tool name in <c>Tools/</c>.</summary>
    public const string ToolName = "gsudo";

    public const string ExecutableName = "WinProvision Elevator.exe";

    /// <summary>Idle time after which a per-batch consent expires.</summary>
    public static readonly TimeSpan BatchIdleWindow = TimeSpan.FromMinutes(5);

    public static bool IsElevator(string fileName) =>
        string.Equals(Path.GetFileName(fileName), ExecutableName, StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<string> Wrap(string fileName, IReadOnlyList<string> arguments) => [fileName, .. arguments];

    /// <summary><c>-d 1</c> is one day (gsudo parses a TimeSpan); the cache also ends with <paramref name="processId"/>.</summary>
    public static IReadOnlyList<string> CacheOn(int processId, ElevationCacheMode mode) =>
    [
        "cache", "on", "--pid", processId.ToString(CultureInfo.InvariantCulture),
        "-d", mode == ElevationCacheMode.Session ? "1" : BatchIdleWindow.ToString("c", CultureInfo.InvariantCulture)
    ];

    public static IReadOnlyList<string> CacheOff(int processId) =>
        ["cache", "off", "--pid", processId.ToString(CultureInfo.InvariantCulture)];

    /// <summary>Piped mode, for Windows builds that refuse the elevator's process token switch.</summary>
    public static IReadOnlyList<string> Piped(IReadOnlyList<string> arguments) => ["--piped", "--wait", .. arguments];
}
