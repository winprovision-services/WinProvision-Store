// Comportamento adaptado de UniGetUI (MIT) — Copyright (c) 2025 Martí Climent. Ver THIRD-PARTY-NOTICES.md (BLOCO-46).
using WinProvision.Contracts.Operations;
using WinProvision.Core.Process;

namespace WinProvision.Core.Elevation;

/// <summary>Keeps one UAC consent alive for this process and its children.</summary>
public interface IElevationCache
{
    Task<OperationResult> EnsureAsync(string elevatorPath, ElevationCacheMode mode, CancellationToken cancellationToken = default);

    /// <summary>Drops the consent now; the next elevated operation asks again.</summary>
    Task<OperationResult> ReleaseAsync(CancellationToken cancellationToken = default);
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "SemaphoreSlim sem AvailableWaitHandle não aloca recurso nativo.")]
public sealed class ElevationCache(IProcessRunner processRunner, TimeProvider? clock = null) : IElevationCache
{
    private readonly IProcessRunner _runner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _elevatorPath;
    private ElevationCacheMode _mode;
    private DateTimeOffset _lastUse;

    public async Task<OperationResult> EnsureAsync(
        string elevatorPath, ElevationCacheMode mode, CancellationToken cancellationToken = default)
    {
        if (mode == ElevationCacheMode.PerOperation)
            return await ReleaseAsync(cancellationToken).ConfigureAwait(false);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = _clock.GetUtcNow();
            var active = _elevatorPath is not null && _mode == mode
                && (mode == ElevationCacheMode.Session || now - _lastUse < ElevatorCommandLine.BatchIdleWindow);
            if (!active)
            {
                var run = await RunAsync(elevatorPath, ElevatorCommandLine.CacheOn(Environment.ProcessId, mode), cancellationToken)
                    .ConfigureAwait(false);
                if (!run.IsSuccess)
                {
                    _elevatorPath = null;
                    return run;
                }
            }

            (_elevatorPath, _mode, _lastUse) = (elevatorPath, mode, now);
            return OperationResult.Ok();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult> ReleaseAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_elevatorPath is not { } path)
                return OperationResult.Ok();

            var run = await RunAsync(path, ElevatorCommandLine.CacheOff(Environment.ProcessId), cancellationToken)
                .ConfigureAwait(false);
            if (run.IsSuccess)
                _elevatorPath = null;
            return run;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<OperationResult> RunAsync(string path, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _runner.RunAsync(new ProcessRunOptions(path, arguments), cancellationToken).ConfigureAwait(false);
            return result is { ExitCode: 0, TimedOut: false }
                ? OperationResult.Ok()
                : OperationResult.ElevationRequired(
                    $"O WinProvision Elevator não obteve a permissão (código {result.ExitCode}).");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return OperationResult.ElevationRequired($"Não foi possível iniciar o WinProvision Elevator: {ex.Message}");
        }
    }
}
