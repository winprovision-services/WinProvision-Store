using System.Runtime.InteropServices;
using WinProvision.Contracts.Bootstrap;
using WinProvision.Contracts.Download;
using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Elevation;
using WinProvision.Engine.Base.PowerShell;
using WinProvision.Providers.PowerShell7.Interop;

namespace WinProvision.Providers.PowerShell7.Bootstrap;

/// <summary>Pinned official MSI; the SHA-256 is the asset digest GitHub publishes for the release.</summary>
public sealed record PowerShell7Package(string Version, Uri Source, string ExpectedSha256)
{
    private const string OfficialVersion = "7.6.11";

    /// <summary>LTS release. To update, change version and both hashes together. Null on unsupported architectures.</summary>
    public static PowerShell7Package? Official => RuntimeInformation.OSArchitecture switch
    {
        Architecture.X64 => Msi("x64", "630c66f5d33cc658b30a3d1df597da9a02324a8704f4a912d20a99a09ab9db87"),
        Architecture.Arm64 => Msi("arm64", "acb5b9c62d4ee060a62421e6fb1e862707a34ae1e850f989691f0fc3477aa72b"),
        _ => null,
    };

    private static PowerShell7Package Msi(string architecture, string sha256) => new(
        OfficialVersion,
        new Uri($"https://github.com/PowerShell/PowerShell/releases/download/v{OfficialVersion}/PowerShell-{OfficialVersion}-win-{architecture}.msi"),
        sha256);
}

/// <summary>
/// Probes for <c>pwsh.exe</c> and, when missing, installs the pinned MSI silently. Requires Administrator or SYSTEM.
/// </summary>
public sealed class PowerShell7Bootstrap : IEngineBootstrap
{
    private const int RebootRequiredExitCode = 3010;

    private readonly PowerShell7Host _host;
    private readonly IExecutionEnvironment _environment;
    private readonly IDownloadService _downloads;
    private readonly PowerShell7Package? _package;

    public PowerShell7Bootstrap(PowerShell7Host host, IExecutionEnvironment environment, IDownloadService downloads,
        PowerShell7Package? package)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _downloads = downloads ?? throw new ArgumentNullException(nameof(downloads));
        _package = package;
    }

    public string EngineId => PowerShell7Identity.ProviderId;

    public Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var present = _host.ResolveExecutable() is not null;
        return Task.FromResult(OperationResults.Ok(present, present ? "Available" : "Missing"));
    }

    public async Task<OperationResult> ProvisionAsync(IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (_host.ResolveExecutable() is not null)
            return OperationResult.Ok("PowerShell 7 pronto.");
        if (_environment.GetCurrent().Privilege == PrivilegeLevel.StandardUser)
            return OperationResult.ElevationRequired("Instalar o PowerShell 7 exige privilégios de administrador ou SYSTEM.");
        if (_package is null)
            return OperationResult.Fail(OperationErrorCode.NotSupported, "Não há instalador fixado do PowerShell 7 para esta arquitetura.");

        var folder = Path.Combine(Path.GetTempPath(), "WinProvision");
        Directory.CreateDirectory(folder);
        var msi = Path.Combine(folder, $"PowerShell-{_package.Version}.msi");

        var download = await _downloads.DownloadAsync(
            new DownloadRequest(_package.Source, msi, _package.ExpectedSha256), progress, cancellationToken).ConfigureAwait(false);
        if (!download.IsSuccess)
            return download;

        progress?.Report(new OperationProgress("pwsh.bootstrap", Message: "Instalando o PowerShell 7..."));
        var run = await _host.RunProcessAsync(Path.Combine(Environment.SystemDirectory, "msiexec.exe"),
            ["/i", msi, "/qn", "/norestart"], null, PowerShellHost.InstallTimeout, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResult.Fail(run.ErrorCode, run.Message ?? "Falha ao executar o instalador do PowerShell 7.");

        if (_host.ResolveExecutable() is not null)
            return run.Value.ExitCode == RebootRequiredExitCode
                ? OperationResult.RebootRequired($"PowerShell {_package.Version} instalado. Reinicialização necessária.")
                : OperationResult.Ok($"PowerShell {_package.Version} instalado.");

        return OperationResult.Fail(OperationErrorCode.ProviderUnavailable,
            $"O PowerShell 7 continua indisponível após a instalação (msiexec {run.Value.ExitCode}).", run.Value.ExitCode);
    }
}
