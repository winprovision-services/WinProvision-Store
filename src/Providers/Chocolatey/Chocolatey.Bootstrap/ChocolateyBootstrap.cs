using System.Text;
using WinProvision.Contracts.Bootstrap;
using WinProvision.Contracts.Download;
using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Elevation;
using WinProvision.Providers.Chocolatey.Interop;

namespace WinProvision.Providers.Chocolatey.Bootstrap;

/// <summary>
/// Pinned <c>chocolatey.nupkg</c> to provision headlessly. The version and SHA-256 are mandatory: a package that will be
/// executed must be verified before it runs.
/// </summary>
public sealed class ChocolateyPackageSource
{
    public ChocolateyPackageSource(string version, Uri source, string expectedSha256)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedSha256);

        Version = version;
        Source = source;
        ExpectedSha256 = expectedSha256;
    }

    /// <summary>
    /// Pacote oficial fixado. O SHA-256 foi calculado de um <c>chocolatey.nupkg</c> cujo SHA-512 conferia com o
    /// <c>PackageHash</c> publicado pelo feed da comunidade. Para atualizar, troque os três valores juntos.
    /// </summary>
    public static ChocolateyPackageSource Official { get; } = new(
        "2.8.0",
        new Uri("https://community.chocolatey.org/api/v2/package/chocolatey/2.8.0"),
        "ee434a25ee80583a667647f117bd9d18dfce4aefbb3b17bf05f5a54a63641a93");

    public string Version { get; }

    public Uri Source { get; }

    public string ExpectedSha256 { get; }
}

/// <summary>Coarse Chocolatey health state for the current context.</summary>
public enum ChocolateyHealth
{
    Available = 0,
    Missing = 1
}

/// <summary>Result of a Chocolatey probe: the health state plus the facts behind it.</summary>
public sealed record ChocolateyProbe(ChocolateyHealth Health, PrivilegeLevel Privilege)
{
    public bool IsUsable => Health == ChocolateyHealth.Available;
}

/// <summary>Pure decision table turning observed facts into a <see cref="ChocolateyProbe"/>. No I/O.</summary>
public static class ChocolateyHealthEvaluator
{
    public static ChocolateyProbe Evaluate(PrivilegeLevel privilege, bool chocoPresent) =>
        new(chocoPresent ? ChocolateyHealth.Available : ChocolateyHealth.Missing, privilege);
}

/// <summary>
/// Chocolatey specialist: probes for <c>choco.exe</c> and, when it is missing, provisions it headlessly from a verified
/// <c>chocolatey.nupkg</c>. Works under <c>NT AUTHORITY\SYSTEM</c> and Administrator; a standard user gets
/// <see cref="OperationErrorCode.ElevationRequired"/>. Depends only on its Interop layer and shared Core/Contracts.
/// </summary>
public sealed class ChocolateyBootstrap : IEngineBootstrap
{
    private const string ProgressStage = "chocolatey.bootstrap";
    private const string NupkgEnvironmentVariable = "WINPROVISION_CHOCO_NUPKG";
    private const string WorkDirEnvironmentVariable = "WINPROVISION_CHOCO_WORKDIR";

    // Expands the verified nupkg and runs its own chocolateyInstall.ps1, as the official installer does.
    // Paths travel through environment variables, never through string interpolation.
    private const string InstallScript = """
        $ErrorActionPreference = 'Stop'
        $work = $env:WINPROVISION_CHOCO_WORKDIR
        $zip = Join-Path $work 'chocolatey.zip'
        Copy-Item -LiteralPath $env:WINPROVISION_CHOCO_NUPKG -Destination $zip -Force
        Expand-Archive -LiteralPath $zip -DestinationPath (Join-Path $work 'pkg') -Force
        & (Join-Path $work 'pkg\tools\chocolateyInstall.ps1')
        """;

    private readonly ChocolateyClient _client;
    private readonly IChocolateyFileProbe _files;
    private readonly IExecutionEnvironment _environment;
    private readonly IDownloadService _downloads;
    private readonly ChocolateyPackageSource? _package;

    /// <param name="package">Pinned nupkg. Null means no verified source is configured, so provisioning refuses to run.</param>
    public ChocolateyBootstrap(
        ChocolateyClient client,
        IChocolateyFileProbe files,
        IExecutionEnvironment environment,
        IDownloadService downloads,
        ChocolateyPackageSource? package = null)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _downloads = downloads ?? throw new ArgumentNullException(nameof(downloads));
        _package = package;
    }

    public string EngineId => ChocolateyIdentity.ProviderId;

    /// <summary>Detects Chocolatey health for the current context without changing anything.</summary>
    public Task<OperationResult<ChocolateyProbe>> ProbeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var privilege = _environment.GetCurrent().Privilege;
        var present = _client.ResolveChocoExecutable() is not null;
        return Task.FromResult(OperationResults.Ok(ChocolateyHealthEvaluator.Evaluate(privilege, present)));
    }

    /// <summary>Caminho do <c>choco.exe</c> e sua versão; caminho nulo quando não instalado.</summary>
    public async Task<(string? Path, string Version)> DescribeAsync(CancellationToken cancellationToken = default)
    {
        if (_client.ResolveChocoExecutable() is not { } path)
            return (null, string.Empty);

        var run = await _client.RunChocoAsync(["--version"], null, cancellationToken).ConfigureAwait(false);
        return (path, run.Value is { Succeeded: true } output ? output.StandardOutput.Trim() : string.Empty);
    }

    public async Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        var probe = await ProbeAsync(cancellationToken).ConfigureAwait(false);
        if (probe.Value is null)
            return OperationResults.Fail<bool>(probe.ErrorCode, probe.Message ?? "Falha ao sondar o Chocolatey.", probe.NativeExitCode);

        return OperationResults.Ok(probe.Value.IsUsable, probe.Value.Health.ToString());
    }

    public Task<OperationResult> ProvisionAsync(
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        EnsureReadyAsync(progress, cancellationToken);

    /// <summary>
    /// Makes Chocolatey usable. Installed → no-op. Standard user → <see cref="OperationResult.ElevationRequired"/>.
    /// Missing with Administrator/SYSTEM → downloads the pinned nupkg, verifies its SHA-256 and installs it, then re-probes.
    /// </summary>
    public async Task<OperationResult> EnsureReadyAsync(
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var probe = await ProbeAsync(cancellationToken).ConfigureAwait(false);
        if (probe.Value is null)
            return OperationResult.Fail(probe.ErrorCode, probe.Message ?? "Falha ao sondar o Chocolatey.", probe.NativeExitCode);

        var state = probe.Value;
        if (state.IsUsable)
            return OperationResult.Ok("Chocolatey pronto.");

        if (state.Privilege == PrivilegeLevel.StandardUser)
            return OperationResult.ElevationRequired("Instalar o Chocolatey exige privilégios de administrador ou SYSTEM.");

        if (_client.HasUntrustedExecutable())
            return OperationResult.Fail(
                OperationErrorCode.ProviderUnavailable,
                "Há um choco.exe sem assinatura válida da Chocolatey Software; ele não será executado nem sobrescrito. Verifique a pasta de instalação.");

        if (_package is null)
            return OperationResult.Fail(
                OperationErrorCode.ProviderUnavailable,
                "Fonte do chocolatey.nupkg não configurada: versão e SHA-256 precisam ser fixados antes do provisionamento.");

        var work = Path.Combine(_files.TempDirectory, "WinProvision", "chocolatey-bootstrap");
        var nupkg = Path.Combine(work, $"chocolatey.{_package.Version}.nupkg");

        ResetWorkArea(work);
        _files.CreateDirectory(work);

        progress?.Report(new OperationProgress(ProgressStage, Message: $"Baixando chocolatey.nupkg {_package.Version}..."));
        var download = await _downloads.DownloadAsync(
            new DownloadRequest(_package.Source, nupkg, _package.ExpectedSha256),
            progress,
            cancellationToken).ConfigureAwait(false);
        if (!download.IsSuccess)
            return download;

        progress?.Report(new OperationProgress(ProgressStage, Message: "Instalando o Chocolatey..."));
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(InstallScript));
        var environment = new Dictionary<string, string>
        {
            [NupkgEnvironmentVariable] = nupkg,
            [WorkDirEnvironmentVariable] = work,
        };

        var run = await _client.RunProcessAsync(
            PowerShellPath,
            ["-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand", encoded],
            line => progress?.Report(new OperationProgress(ProgressStage, Message: line)),
            environment,
            ChocolateyClient.InstallTimeout,
            cancellationToken).ConfigureAwait(false);

        ResetWorkArea(work);

        if (run.Value is null)
            return OperationResult.Fail(run.ErrorCode, run.Message ?? "Falha ao executar a instalação do Chocolatey.", run.NativeExitCode);

        // The script's exit code is not trusted; choco.exe being present afterwards is the only proof that matters.
        var after = await ProbeAsync(cancellationToken).ConfigureAwait(false);
        if (after.Value is { IsUsable: true })
            return OperationResult.Ok($"Chocolatey {_package.Version} instalado.");

        var code = run.Value.Succeeded ? string.Empty : $" (código {run.Value.ExitCode})";
        return OperationResult.Fail(
            OperationErrorCode.ProviderUnavailable,
            $"Chocolatey continua indisponível após a instalação{code}.",
            run.Value.Succeeded ? null : run.Value.ExitCode);
    }

    private static string PowerShellPath =>
        Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

    /// <summary>Best-effort cleanup of the staging folder; a locked folder never blocks the install itself.</summary>
    private void ResetWorkArea(string work)
    {
        try
        {
            _files.DeleteDirectoryIfExists(work);
        }
        catch (IOException)
        {
            // Left behind on purpose: the next run recreates the folder and overwrites its contents.
        }
        catch (UnauthorizedAccessException)
        {
            // Same policy as above.
        }
    }
}
