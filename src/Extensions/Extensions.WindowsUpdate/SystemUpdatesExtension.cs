using WinProvision.Contracts.Extensions;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Elevation;
using WinProvision.Core.Process;
using WinProvision.Core.WindowsUpdate;

namespace WinProvision.Extensions.WindowsUpdate;

/// <summary>Extensão Windows Update: atualizações de software e do sistema (tudo que não é driver).</summary>
public sealed class SystemUpdatesExtension(IProcessRunner runner, IElevationService elevation) : ISystemUpdatesExtension
{
    public const string Criteria = "IsInstalled=0 and Type='Software' and IsHidden=0";

    private readonly WindowsUpdateAgent _agent = new(Criteria, runner, elevation);

    public Task<OperationResult<WindowsUpdateScan>> ScanAsync(CancellationToken cancellationToken = default) =>
        _agent.ScanAsync(cancellationToken);

    public Task<OperationResult<WindowsUpdateInstallReport>> InstallAsync(IReadOnlyCollection<string> updateIds) =>
        _agent.InstallAsync(updateIds);
}
