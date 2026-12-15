using WinProvision.Contracts.Operations;
using WinProvision.Engine.Base.Bundles;
using WinProvision.Orchestration;
using WinProvision.Platform.CloudBackup;

namespace WinProvision.Cli.Runtime;

/// <summary>
/// Ponte entre o módulo de backup e os provedores: a raiz de composição é a única que conhece ambos. Entradas dos
/// provedores indisponíveis são omitidas, como no <c>export</c> da CLI.
/// </summary>
internal sealed class CliPackageBackupSource(MultiProviderOrchestrator packages) : IBackupPackageSource
{
    public async Task<OperationResult<PackageBundle>> SnapshotPackagesAsync(CancellationToken cancellationToken)
    {
        var snapshot = await packages.SnapshotBundleAsync(null, cancellationToken).ConfigureAwait(false);
        return OperationResults.Ok(new PackageBundle(snapshot.Items));
    }
}
