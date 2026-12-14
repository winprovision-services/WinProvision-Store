using System.IO.Compression;
using System.Security.Cryptography;
using WinProvision.Contracts.Download;
using WinProvision.Contracts.Operations;
using WinProvision.Providers.WinGet.Interop;
using WinProvision.Providers.WinGet.Interop.WinRt;

namespace WinProvision.Providers.WinGet.Bootstrap;

/// <summary>
/// Primary bootstrap path for clean or LTSC machines: downloads the pinned official dependency archive and the pinned
/// App Installer bundle, verifies every file's SHA-256, then registers the dependencies and the bundle through WinRT
/// <c>PackageManager</c>. It never uses PowerShell; <see cref="WinGetBootstrap"/> falls back to the repair script when this fails.
/// </summary>
public sealed class WinGetDirectBootstrap
{
    private const string ProgressStage = "winget.bootstrap.direct";
    private const string AppInstallerFileName = "Microsoft.DesktopAppInstaller.msixbundle";
    private const string DependenciesArchiveFileName = "dependencies.zip";

    private readonly IDownloadService _downloads;
    private readonly IWinGetPackageRegistrar _registrar;
    private readonly IWinGetFileProbe _files;
    private readonly WinGetReleasePins _pins;
    private readonly string _architecture;

    public WinGetDirectBootstrap(
        IDownloadService downloads,
        IWinGetPackageRegistrar registrar,
        IWinGetFileProbe files,
        WinGetReleasePins pins,
        string architecture)
    {
        _downloads = downloads ?? throw new ArgumentNullException(nameof(downloads));
        _registrar = registrar ?? throw new ArgumentNullException(nameof(registrar));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _pins = pins ?? throw new ArgumentNullException(nameof(pins));
        ArgumentException.ThrowIfNullOrWhiteSpace(architecture);
        _architecture = architecture;
    }

    /// <summary>Downloads, verifies and registers the pinned WinGet release for the current user.</summary>
    public async Task<OperationResult> InstallAsync(
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!_pins.DependenciesByArchitecture.TryGetValue(_architecture, out var dependencies))
            return OperationResult.Fail(
                OperationErrorCode.ProviderUnavailable,
                $"Não há dependências fixadas para a arquitetura '{_architecture}'.");

        var workDirectory = Path.Combine(_files.TempDirectory, "WinProvision", "winget-" + _pins.ReleaseTag);
        try
        {
            _files.DeleteDirectoryIfExists(workDirectory);
            Directory.CreateDirectory(workDirectory);

            var archivePath = Path.Combine(workDirectory, DependenciesArchiveFileName);
            progress?.Report(new OperationProgress(ProgressStage, Message: "Baixando dependências oficiais do WinGet..."));
            var archive = await _downloads.DownloadAsync(
                new DownloadRequest(_pins.DependenciesArchive, archivePath, _pins.DependenciesArchiveSha256),
                progress,
                cancellationToken).ConfigureAwait(false);
            if (!archive.IsSuccess)
                return archive;

            var extracted = ExtractDependencies(archivePath, workDirectory, dependencies);
            if (extracted.Value is null)
                return OperationResult.Fail(extracted.ErrorCode, extracted.Message ?? "Falha ao extrair dependências.");

            var bundlePath = Path.Combine(workDirectory, AppInstallerFileName);
            progress?.Report(new OperationProgress(ProgressStage, Message: "Baixando o App Installer oficial..."));
            var bundle = await _downloads.DownloadAsync(
                new DownloadRequest(_pins.AppInstallerBundle, bundlePath, _pins.AppInstallerBundleSha256),
                progress,
                cancellationToken).ConfigureAwait(false);
            if (!bundle.IsSuccess)
                return bundle;

            foreach (var dependencyPath in extracted.Value)
            {
                progress?.Report(new OperationProgress(ProgressStage, Message: $"Registrando {Path.GetFileName(dependencyPath)}..."));
                var registered = await _registrar.RegisterAsync(dependencyPath, [], cancellationToken).ConfigureAwait(false);
                if (!registered.IsSuccess)
                    return registered;
            }

            progress?.Report(new OperationProgress(ProgressStage, Message: "Registrando o App Installer..."));
            var appInstaller = await _registrar.RegisterAsync(bundlePath, extracted.Value, cancellationToken).ConfigureAwait(false);
            return appInstaller.IsSuccess
                ? OperationResult.Ok($"App Installer {_pins.ReleaseTag} registrado pelo caminho WinRT direto.")
                : appInstaller;
        }
        catch (IOException ex)
        {
            return OperationResult.Fail(OperationErrorCode.ProviderUnavailable, $"Falha de E/S no bootstrap direto do WinGet: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            return OperationResult.ElevationRequired($"Sem permissão no bootstrap direto do WinGet: {ex.Message}");
        }
        finally
        {
            TryDeleteWorkDirectory(workDirectory);
        }
    }

    /// <summary>
    /// Extracts the pinned dependency entries in order and verifies each extracted file's SHA-256 before any registration.
    /// </summary>
    private static OperationResult<IReadOnlyList<string>> ExtractDependencies(
        string archivePath,
        string workDirectory,
        IReadOnlyList<PinnedDependency> pinned)
    {
        var paths = new List<string>(pinned.Count);
        try
        {
            using var archive = ZipFile.OpenRead(archivePath);
            foreach (var dependency in pinned)
            {
                var entry = archive.GetEntry(dependency.ArchiveEntry);
                if (entry is null)
                    return OperationResults.Fail<IReadOnlyList<string>>(
                        OperationErrorCode.ProviderUnavailable,
                        $"Entrada ausente no pacote oficial de dependências: {dependency.ArchiveEntry}.");

                var target = Path.Combine(workDirectory, Path.GetFileName(dependency.ArchiveEntry));
                using (var source = entry.Open())
                using (var destination = File.Create(target))
                {
                    source.CopyTo(destination);
                }

                string actual;
                using (var file = File.OpenRead(target))
                {
                    actual = Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
                }

                if (!string.Equals(actual, dependency.Sha256.ToLowerInvariant(), StringComparison.Ordinal))
                    return OperationResults.Fail<IReadOnlyList<string>>(
                        OperationErrorCode.HashMismatch,
                        $"SHA-256 divergente em '{dependency.ArchiveEntry}'. Esperado {dependency.Sha256}, obtido {actual}.");

                paths.Add(target);
            }
        }
        catch (InvalidDataException ex)
        {
            return OperationResults.Fail<IReadOnlyList<string>>(
                OperationErrorCode.ProviderUnavailable,
                $"Arquivo de dependências corrompido: {ex.Message}");
        }

        return OperationResults.Ok<IReadOnlyList<string>>(paths);
    }

    private void TryDeleteWorkDirectory(string workDirectory)
    {
        try
        {
            _files.DeleteDirectoryIfExists(workDirectory);
        }
        catch (IOException)
        {
            // Best-effort cleanup: a locked temp file does not change the installation result.
        }
        catch (UnauthorizedAccessException)
        {
            // Same policy as above.
        }
    }
}
