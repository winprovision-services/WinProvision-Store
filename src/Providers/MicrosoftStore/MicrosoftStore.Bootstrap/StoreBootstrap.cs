using WinProvision.Contracts.Bootstrap;
using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Elevation;
using WinProvision.Providers.MicrosoftStore.Interop;

namespace WinProvision.Providers.MicrosoftStore.Bootstrap;

/// <summary>
/// Microsoft Store specialist: probes whether <c>store.exe</c> is usable in the current context and restores it
/// with <c>wsreset.exe -i</c> in a user session. It never runs Store operations under SYSTEM (Session 0): it
/// reports them as deferred so the caller can run them at FirstLogon. Depends only on its Interop layer and shared Core/Contracts.
/// </summary>
public sealed class StoreBootstrap : IEngineBootstrap
{
    private const string ProgressStage = "store.bootstrap";
    private static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(2);
    private const int DefaultMaxProbeAttempts = 15;

    private readonly StoreClient _client;
    private readonly IStoreFileProbe _files;
    private readonly IExecutionEnvironment _environment;
    private readonly TimeSpan _pollInterval;
    private readonly int _maxProbeAttempts;

    public StoreBootstrap(
        StoreClient client,
        IStoreFileProbe files,
        IExecutionEnvironment environment,
        TimeSpan? pollInterval = null,
        int maxProbeAttempts = DefaultMaxProbeAttempts)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _pollInterval = pollInterval ?? DefaultPollInterval;
        _maxProbeAttempts = maxProbeAttempts >= 1 ? maxProbeAttempts : throw new ArgumentOutOfRangeException(nameof(maxProbeAttempts));
    }

    public string EngineId => StoreIdentity.ProviderId;

    /// <summary>Detects Store health for the current context without changing anything.</summary>
    public Task<OperationResult<StoreProbe>> ProbeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var privilege = _environment.GetCurrent().Privilege;
        var present = _client.ResolveStoreExecutable() is not null;
        return Task.FromResult(OperationResults.Ok(StoreHealthEvaluator.Evaluate(privilege, present)));
    }

    public async Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        var probe = await ProbeAsync(cancellationToken).ConfigureAwait(false);
        if (probe.Value is null)
            return OperationResults.Fail<bool>(probe.ErrorCode, probe.Message ?? "Falha ao sondar a Microsoft Store.", probe.NativeExitCode);

        return OperationResults.Ok(probe.Value.IsUsable, probe.Value.Health.ToString());
    }

    public Task<OperationResult> ProvisionAsync(
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        EnsureReadyAsync(progress, cancellationToken);

    /// <summary>
    /// Makes the Store usable in the current context. Available → no-op. SYSTEM → fails with <see cref="OperationErrorCode.SessionNotInteractive"/>
    /// so the caller defers the work to FirstLogon. MissingInUser → runs <c>wsreset.exe -i</c> and polls until <c>store.exe</c> appears.
    /// </summary>
    public async Task<OperationResult> EnsureReadyAsync(
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var probe = await ProbeAsync(cancellationToken).ConfigureAwait(false);
        if (probe.Value is null)
            return OperationResult.Fail(probe.ErrorCode, probe.Message ?? "Falha ao sondar a Microsoft Store.", probe.NativeExitCode);

        var state = probe.Value;
        if (state.IsUsable)
            return OperationResult.Ok("Microsoft Store pronta.");

        if (state.Privilege == PrivilegeLevel.System)
            return OperationResult.Fail(
                OperationErrorCode.SessionNotInteractive,
                "A Microsoft Store exige sessão de usuário (SYSTEM/Session 0 não licencia apps); a operação deve ser diferida para FirstLogon.");

        progress?.Report(new OperationProgress(ProgressStage, Message: "Restaurando a Microsoft Store (wsreset -i)..."));
        var run = await _client.RunProcessAsync(
            _client.ResolveWsResetExecutable(),
            ["-i"],
            line => progress?.Report(new OperationProgress(ProgressStage, Message: line)),
            timeout: TimeSpan.FromMinutes(5),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        // wsreset's exit code is not trusted; the Store's presence after the reset is the only proof that matters.
        if (run.Value is null)
            return OperationResult.Fail(run.ErrorCode, run.Message ?? "Falha ao executar wsreset.exe.");

        for (int attempt = 1; attempt <= _maxProbeAttempts; attempt++)
        {
            if (attempt > 1 && _pollInterval > TimeSpan.Zero)
                await Task.Delay(_pollInterval, cancellationToken).ConfigureAwait(false);

            var after = await ProbeAsync(cancellationToken).ConfigureAwait(false);
            if (after.Value is { IsUsable: true })
                return OperationResult.Ok("Microsoft Store restaurada.");
        }

        return OperationResult.Fail(
            OperationErrorCode.ProviderUnavailable,
            "A Microsoft Store continua indisponível após wsreset -i.");
    }
}
