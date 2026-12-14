namespace WinProvision.Core.Process;

public sealed record ProcessRunOptions(
    string FileName,
    IReadOnlyList<string> Arguments,
    string? WorkingDirectory = null,
    TimeSpan? Timeout = null,
    IReadOnlyDictionary<string, string>? EnvironmentVariables = null,
    Action<string>? OnStandardOutput = null,
    Action<string>? OnStandardError = null);

public sealed record ProcessRunResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool TimedOut);

/// <summary>
/// Shared process execution service used by all provider modules instead of spawning raw Process instances.
/// </summary>
public interface IProcessRunner
{
    Task<ProcessRunResult> RunAsync(ProcessRunOptions options, CancellationToken cancellationToken = default);
}
