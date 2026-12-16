// Comportamento adaptado de UniGetUI (MIT) — Copyright (c) 2025 Martí Climent. Ver THIRD-PARTY-NOTICES.md (BLOCO-46).
using WinProvision.Core.Process;

namespace WinProvision.Core.Elevation;

/// <summary>
/// Some Windows builds refuse the elevator's process token switch ("Setting token failed", exit 999). This decorator
/// retries that elevated command once in piped mode and keeps using it afterwards. Other commands pass through.
/// </summary>
public sealed class TokenSwitchFallbackProcessRunner(IProcessRunner inner) : IProcessRunner
{
    private const string DenialMarker = "Setting token failed";
    private const int ElevatorErrorExitCode = 999;

    private readonly IProcessRunner _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    private volatile bool _denied;

    public async Task<ProcessRunResult> RunAsync(ProcessRunOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!ElevatorCommandLine.IsElevator(options.FileName) || options.Arguments is ["cache", ..])
            return await _inner.RunAsync(options, cancellationToken).ConfigureAwait(false);

        var piped = options with { Arguments = ElevatorCommandLine.Piped(options.Arguments) };
        if (_denied)
            return await _inner.RunAsync(piped, cancellationToken).ConfigureAwait(false);

        var result = await _inner.RunAsync(options, cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != ElevatorErrorExitCode || !IsDenial(result))
            return result;

        _denied = true;
        return await _inner.RunAsync(piped, cancellationToken).ConfigureAwait(false);
    }

    private static bool IsDenial(ProcessRunResult result) =>
        result.StandardOutput.Contains(DenialMarker, StringComparison.Ordinal)
        || result.StandardError.Contains(DenialMarker, StringComparison.Ordinal);
}
