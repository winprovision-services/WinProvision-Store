// Dados do dispositivo portados de UniGetUI.Extensions.Drivers/DriverScripts.cs — Copyright (c) 2025 Martí Climent — MIT License.
using WinProvision.Contracts.Extensions;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Elevation;
using WinProvision.Core.Process;
using WinProvision.Core.WindowsUpdate;

namespace WinProvision.Extensions.Drivers;

/// <summary>Extensão Drivers: drivers oferecidos pelo Windows Update, com o dispositivo e a versão instalada.</summary>
public sealed class DriverUpdatesExtension(IProcessRunner runner, IElevationService elevation) : IDriverUpdatesExtension
{
    public const string Criteria = "IsInstalled=0 and Type='Driver' and IsHidden=0";

    // Os dispositivos só são enumerados quando há ao menos um driver oferecido.
    private const string DeviceDetails = """
        $script:devices = $null
        function Add-Details($update, $item) {
            $item.driverClass = [string]$update.DriverClass
            $item.manufacturer = [string]$update.DriverManufacturer
            if ($update.DriverVerDate -is [datetime]) { $item.driverDate = $update.DriverVerDate.ToString('yyyy-MM-dd') }
            try {
                if ($null -eq $script:devices) {
                    $script:devices = @{}
                    foreach ($entity in @(Get-PnpDevice -PresentOnly)) {
                        foreach ($hardwareId in @($entity.HardwareID) + @($entity.CompatibleID)) {
                            if ($hardwareId -and -not $script:devices.ContainsKey($hardwareId)) { $script:devices[$hardwareId] = $entity }
                        }
                    }
                }
                $device = $script:devices[[string]$update.DriverHardwareID]
                if ($device) {
                    $item.deviceName = [string]$device.Name
                    $item.installedVersion = [string](Get-PnpDeviceProperty -InstanceId $device.InstanceId -KeyName DEVPKEY_Device_DriverVersion).Data
                }
            } catch { }
        }
        """;

    private readonly WindowsUpdateAgent _agent = new(Criteria, runner, elevation, DeviceDetails);

    public Task<OperationResult<WindowsUpdateScan>> ScanAsync(CancellationToken cancellationToken = default) =>
        _agent.ScanAsync(cancellationToken);

    public Task<OperationResult<WindowsUpdateInstallReport>> InstallAsync(IReadOnlyCollection<string> updateIds) =>
        _agent.InstallAsync(updateIds);
}
