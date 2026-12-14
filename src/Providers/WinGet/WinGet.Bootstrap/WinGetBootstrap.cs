// Parte do script de reparo derivada de UniGetUI.PackageEngine.Managers.WinGet/WinGetRepair.cs
// Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI/blob/main/LICENSE
// Adaptado para execução via -EncodedCommand e fluxo de re-verificação do WinProvision.Next.
using System.Text;
using WinProvision.Contracts.Bootstrap;
using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Elevation;
using WinProvision.Providers.WinGet.Interop;

namespace WinProvision.Providers.WinGet.Bootstrap;

/// <summary>
/// WinGet specialist: probes health for the current context (User / SYSTEM) and provisions or repairs WinGet when needed.
/// Only depends on its own Interop layer and shared Core/Contracts.
/// </summary>
public sealed class WinGetBootstrap : IEngineBootstrap
{
    private const string ProgressStage = "winget.bootstrap";
    private const string RepairScript = """
        $ErrorActionPreference = 'Continue'
        $errors = @()
        & "$env:LOCALAPPDATA\Microsoft\WindowsApps\winget.exe" source reset --force --disable-interactivity
        $sourceResetFailed = $LASTEXITCODE -ne 0
        Install-PackageProvider -Name NuGet -MinimumVersion 2.8.5.201 -Force -ErrorVariable +errors | Out-Null
        Install-Module Microsoft.WinGet.Client -Force -AllowClobber -ErrorVariable +errors
        Import-Module Microsoft.WinGet.Client -ErrorVariable +errors
        Repair-WinGetPackageManager -Force -Latest -ErrorVariable +errors
        Get-AppxPackage -Name 'Microsoft.DesktopAppInstaller' | Reset-AppxPackage -ErrorVariable +errors
        if ($sourceResetFailed -or $errors.Count -gt 0) { exit 1 }
        exit 0
        """;

    private readonly WinGetClient _client;
    private readonly IWinGetFileProbe _files;
    private readonly IExecutionEnvironment _environment;
    private readonly WinGetDirectBootstrap? _direct;

    /// <param name="direct">Primary WinRT bootstrap for user repairs. When null, repairs go straight to the PowerShell script.</param>
    public WinGetBootstrap(
        WinGetClient client,
        IWinGetFileProbe files,
        IExecutionEnvironment environment,
        WinGetDirectBootstrap? direct = null)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _direct = direct;
    }

    public string EngineId => "winget";

    /// <summary>Detects WinGet health for the current context without changing anything.</summary>
    public async Task<OperationResult<WinGetProbe>> ProbeAsync(CancellationToken cancellationToken = default)
    {
        var privilege = _environment.GetCurrent().Privilege;

        if (privilege == PrivilegeLevel.System)
        {
            var pinget = await _client.ResolvePingetAsync(cancellationToken).ConfigureAwait(false);
            return OperationResults.Ok(WinGetHealthEvaluator.Evaluate(privilege, wingetPresent: false, sourcesHealthy: false, pingetReady: pinget.IsSuccess));
        }

        if (_client.ResolveWinGetExecutable() is null)
            return OperationResults.Ok(WinGetHealthEvaluator.Evaluate(privilege, wingetPresent: false, sourcesHealthy: false, pingetReady: false));

        var sources = await _client.ListSourcesAsync(cancellationToken).ConfigureAwait(false);
        var sourcesHealthy = sources.Value is { Succeeded: true };
        return OperationResults.Ok(WinGetHealthEvaluator.Evaluate(privilege, wingetPresent: true, sourcesHealthy, pingetReady: false));
    }

    public async Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        var probe = await ProbeAsync(cancellationToken).ConfigureAwait(false);
        if (probe.Value is null)
            return OperationResults.Fail<bool>(probe.ErrorCode, probe.Message ?? "Falha ao sondar o WinGet.", probe.NativeExitCode);

        return OperationResults.Ok(probe.Value.IsUsable, probe.Value.Health.ToString());
    }

    public Task<OperationResult> ProvisionAsync(
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        EnsureReadyAsync(progress, cancellationToken);

    /// <summary>
    /// Makes WinGet usable in the current context. Healthy → no-op. SYSTEM → only validates <c>pinget.exe</c> (never repairs MSIX).
    /// MissingInUser / BrokenSources → clears the WinGet cache, resets sources and reinstalls via the official repair path, then re-probes.
    /// </summary>
    public async Task<OperationResult> EnsureReadyAsync(
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var probe = await ProbeAsync(cancellationToken).ConfigureAwait(false);
        if (probe.Value is null)
            return OperationResult.Fail(probe.ErrorCode, probe.Message ?? "Falha ao sondar o WinGet.", probe.NativeExitCode);

        var state = probe.Value;
        if (state.IsUsable)
            return OperationResult.Ok($"WinGet pronto ({state.Health}).");

        if (state.Privilege == PrivilegeLevel.System)
            return OperationResult.Fail(
                OperationErrorCode.ProviderUnavailable,
                "Em SYSTEM, o pinget.exe precisa estar em Tools/pinget com SHA-256 válido.");

        progress?.Report(new OperationProgress(ProgressStage, Message: $"Reparando WinGet ({state.Health})..."));
        ClearCache();

        if (_direct is not null)
        {
            var direct = await _direct.InstallAsync(progress, cancellationToken).ConfigureAwait(false);
            if (direct.IsSuccess)
            {
                var afterDirect = await ProbeAsync(cancellationToken).ConfigureAwait(false);
                if (afterDirect.Value is { IsUsable: true } directReady)
                    return OperationResult.Ok($"WinGet instalado pelo caminho WinRT direto ({directReady.Health}).");
            }

            progress?.Report(new OperationProgress(
                ProgressStage,
                Message: $"Caminho WinRT direto indisponível ({direct.Message}). Usando reparo PowerShell..."));
        }

        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(RepairScript));
        var run = await _client.RunProcessAsync(
            PowerShellPath,
            ["-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand", encoded],
            line => progress?.Report(new OperationProgress(ProgressStage, Message: line)),
            cancellationToken).ConfigureAwait(false);

        if (run.Value is null)
            return OperationResult.Fail(run.ErrorCode, run.Message ?? "Falha ao executar o reparo do WinGet.");

        if (!run.Value.Succeeded)
        {
            var name = run.Value.KnownCodeName is { } known ? $" ({known})" : string.Empty;
            return OperationResult.Fail(
                OperationErrorCode.ProcessNonZeroExit,
                $"Reparo do WinGet terminou com código {run.Value.ExitCode}{name}.",
                run.Value.ExitCode);
        }

        var after = await ProbeAsync(cancellationToken).ConfigureAwait(false);
        if (after.Value is { IsUsable: true } ready)
            return OperationResult.Ok($"WinGet reparado ({ready.Health}).");

        return OperationResult.Fail(
            OperationErrorCode.ProviderUnavailable,
            $"WinGet continua indisponível após o reparo ({after.Value?.Health.ToString() ?? "sondagem falhou"}).");
    }

    private static string PowerShellPath =>
        Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

    private void ClearCache()
    {
        try
        {
            _files.DeleteDirectoryIfExists(Path.Combine(_files.TempDirectory, "WinGet"));
        }
        catch (IOException)
        {
            // Best-effort: a locked cache does not block the repair; the repair script reports real failures.
        }
        catch (UnauthorizedAccessException)
        {
            // Same policy as above.
        }
    }
}
