using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Windows.Management.Deployment;
using WinProvision.Contracts.Operations;

namespace WinProvision.Providers.WinGet.Interop.WinRt;

/// <summary>Registers a local MSIX/AppX package for the current user, with explicit dependency packages.</summary>
public interface IWinGetPackageRegistrar
{
    Task<OperationResult> RegisterAsync(
        string packagePath,
        IReadOnlyList<string> dependencyPaths,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Registers packages through the WinRT <c>PackageManager.AddPackageByUriAsync</c> API, in process.
/// It must run in an interactive user session: the package is registered for the current user only.
/// </summary>
public sealed class WinRtPackageRegistrar : IWinGetPackageRegistrar
{
    // AddPackageOptions.DependencyPackageUris and AddPackageByUriAsync(Uri, AddPackageOptions) need Windows 10 2004 (19041).
    [SupportedOSPlatform("windows10.0.19041.0")]
    public async Task<OperationResult> RegisterAsync(
        string packagePath,
        IReadOnlyList<string> dependencyPaths,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packagePath);
        ArgumentNullException.ThrowIfNull(dependencyPaths);
        cancellationToken.ThrowIfCancellationRequested();

        var name = Path.GetFileName(packagePath);
        try
        {
            var manager = new PackageManager();
            var options = new AddPackageOptions();
            foreach (var dependency in dependencyPaths)
                options.DependencyPackageUris.Add(new Uri(dependency));

            DeploymentResult result = await manager
                .AddPackageByUriAsync(new Uri(packagePath), options)
                .AsTask(cancellationToken)
                .ConfigureAwait(false);

            // The projection maps the HRESULT to an Exception: null or HResult 0 both mean the registration succeeded.
            int hresult = result.ExtendedErrorCode?.HResult ?? 0;
            if (hresult == 0)
                return OperationResult.Ok($"Pacote registrado: {name}.");

            return OperationResult.Fail(
                OperationErrorCode.ProviderUnavailable,
                $"Falha ao registrar '{name}': {result.ErrorText}",
                hresult);
        }
        catch (COMException ex)
        {
            return OperationResult.Fail(
                OperationErrorCode.ProviderUnavailable,
                $"O gerenciador de pacotes do Windows falhou ao registrar '{name}': {ex.Message}",
                ex.HResult);
        }
        catch (UnauthorizedAccessException ex)
        {
            return OperationResult.ElevationRequired($"Sem permissão para registrar '{name}': {ex.Message}");
        }
    }
}
