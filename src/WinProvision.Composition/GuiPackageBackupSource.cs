using WinProvision.Contracts.Operations;
using WinProvision.Engine.Base.Bundles;
using WinProvision.Orchestration;
using WinProvision.Platform.CloudBackup;

namespace WinProvision.Composition;

/// <summary>
/// Ponte entre o backup em nuvem e os provedores para a GUI (BLOCO-36). Espelha <c>CliPackageBackupSource</c>: a raiz de
/// composição é a única que conhece o orquestrador e o módulo de backup ao mesmo tempo.
/// </summary>
internal sealed class GuiPackageBackupSource(MultiProviderOrchestrator packages) : IBackupPackageSource
{
    public async Task<OperationResult<PackageBundle>> SnapshotPackagesAsync(CancellationToken cancellationToken)
    {
        var snapshot = await packages.SnapshotBundleAsync(null, cancellationToken).ConfigureAwait(false);
        return OperationResults.Ok(new PackageBundle(snapshot.Items));
    }
}
